using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The commands that try values on the running app (design §12.6, "動いているアプリの値を変えて試す"), and the values that are tried now. They
/// run on the UI thread.
/// </summary>
/// <param name="windows">The open windows.</param>
internal sealed class TriedValues(Func<IReadOnlyList<InspectedWindow>> windows)
{
    private readonly List<Entry> _entries = [];

    /// <summary>
    /// Returns whether a command changes values, so that its reply waits for the frame that shows them.
    /// </summary>
    /// <param name="command">The command's name.</param>
    /// <returns>Whether <see cref="Change"/> runs it.</returns>
    public static bool Changes(string? command) => command is "set_style" or "unset_style";

    /// <summary>
    /// Returns the number of values tried in a window.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>The number.</returns>
    public int CountIn(InspectedWindow window)
    {
        Forget();
        return _entries.Count(entry => entry.Window == window);
    }

    /// <summary>
    /// Runs <c>set_style</c> or <c>unset_style</c>.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="request">The request.</param>
    /// <returns>What writes the fields of its result.</returns>
    /// <exception cref="DevToolsException">A field is missing or wrong, or the node is gone; no value was changed.</exception>
    public Action<Utf8JsonWriter> Change(InspectedWindow window, DevToolsRequest request) =>
        request.Command == "set_style" ? Set(window, request) : Unset(window, request);

    /// <summary>
    /// Writes the values of a node: what the app gave each, and what is tried in its place.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="request">The request.</param>
    /// <param name="json">Where the result goes.</param>
    /// <exception cref="DevToolsException">A field is missing or wrong, or the node is gone.</exception>
    public void WriteStyles(InspectedWindow window, DevToolsRequest request, Utf8JsonWriter json)
    {
        UiTree tree = window.Core.Tree;
        NodeHandle node = NodeWriter.Parse(tree, DevToolsCommands.Required(request.Node, "node", request));
        PseudoState state = StateOf(request);
        json.WriteStartObject();
        json.WriteNumber("window", window.Id);
        json.WriteString("id", NodeWriter.IdOf(node));
        if (state != PseudoState.None)
        {
            json.WriteString("state", state.ToString());
        }

        json.WriteStartArray("values");
        foreach (StyleValue value in ValuesOf(state))
        {
            json.WriteStartObject();
            json.WriteString("name", value.Name);
            json.WriteString("app", value.AppValueOf(tree, node));
            if (Find(window, node, state, value) is { } entry)
            {
                json.WriteString("tried", entry.Text);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>
    /// Writes the values that are tried now, with what it takes to move them to the code: a node after another, in the order they were
    /// first changed.
    /// </summary>
    /// <param name="json">Where the result goes.</param>
    public void WriteChanges(Utf8JsonWriter json)
    {
        Forget();
        json.WriteStartObject();
        json.WriteStartArray("changes");
        foreach (IGrouping<(InspectedWindow Window, NodeHandle Node), Entry> changed in _entries.GroupBy(entry => (entry.Window, entry.Node)))
        {
            UiTree tree = changed.Key.Window.Core.Tree;
            NodeHandle node = changed.Key.Node;
            json.WriteStartObject();
            json.WriteNumber("window", changed.Key.Window.Id);
            json.WriteString("id", NodeWriter.IdOf(node));
            if (tree.TestIdOf(node) is { } testId)
            {
                json.WriteString("testId", testId);
            }

            if (tree.PlaceOf(node) is { } place)
            {
                json.WriteStartObject("madeAt");
                NodeWriter.WritePlace(place, json);
                json.WriteEndObject();
            }

            json.WriteStartArray("values");
            foreach (Entry entry in changed)
            {
                json.WriteStartObject();
                json.WriteString("name", entry.Value.Name);
                if (entry.State != PseudoState.None)
                {
                    json.WriteString("state", entry.State.ToString());
                }

                json.WriteString("app", entry.Value.AppValueOf(tree, node));
                json.WriteString("tried", entry.Text);
                json.WriteString("code", entry.Value.CodeOf(entry.Text));
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static PseudoState StateOf(DevToolsRequest request)
    {
        if (request.State is not { } name)
        {
            return PseudoState.None;
        }

        foreach ((PseudoState state, _) in StyleValues.OfStates)
        {
            if (string.Equals(state.ToString(), name, StringComparison.OrdinalIgnoreCase))
            {
                return state;
            }
        }

        string states = string.Join(", ", StyleValues.OfStates.Select(look => look.State));
        throw new DevToolsException(DevToolsError.BadRequest, "\"" + name + "\" is no state whose look can be tried; they are " + states + ".");
    }

    private static IReadOnlyList<StyleValue> ValuesOf(PseudoState state) =>
        state == PseudoState.None ? StyleValues.All : StyleValues.OfStates.First(look => look.State == state).Values;

    private static StyleValue ValueOf(string name, PseudoState state)
    {
        IReadOnlyList<StyleValue> values = ValuesOf(state);
        return values.FirstOrDefault(value => string.Equals(value.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new DevToolsException(
                DevToolsError.BadRequest,
                "\"" + name + "\" is no value that can be tried; they are " + string.Join(", ", values.Select(value => value.Name)) + "."
            );
    }

    private Action<Utf8JsonWriter> Set(InspectedWindow window, DevToolsRequest request)
    {
        UiTree tree = window.Core.Tree;
        NodeHandle node = NodeWriter.Parse(tree, DevToolsCommands.Required(request.Node, "node", request));
        PseudoState state = StateOf(request);
        StyleValue value = ValueOf(DevToolsCommands.Required(request.Name, "name", request), state);
        string wanted = DevToolsCommands.Required(request.Value, "value", request);

        // From the first tried value on: until then each write in the app reads one flag, as with no tools.
        TriedStyles.SetActive(true);
        string? app = value.AppValueOf(tree, node);
        string text = value.Try(tree, node, wanted);
        if (Find(window, node, state, value) is { } entry)
        {
            entry.Text = text;
        }
        else
        {
            if (state != PseudoState.None && !TriesLookOf(window, node, state))
            {
                tree.ShowLookOf(node, state, on: true);
            }

            _entries.Add(new Entry(window, node, state, value, text));
        }

        return json =>
        {
            json.WriteNumber("nodes", 1);
            json.WriteString("app", app);
            json.WriteString("tried", text);
        };
    }

    private Action<Utf8JsonWriter> Unset(InspectedWindow window, DevToolsRequest request)
    {
        UiTree tree = window.Core.Tree;
        NodeHandle? node = request.Node is { } id ? NodeWriter.Parse(tree, id) : null;
        PseudoState? state = request.State is null ? null : StateOf(request);
        if (request.Name is { } name)
        {
            // A name of no value is an error, not "nothing was tried".
            _ = ValueOf(name, state ?? PseudoState.None);
        }

        Forget();
        int undone = 0;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            Entry entry = _entries[i];
            if (
                (node is null || (entry.Window == window && entry.Node == node))
                && (request.Window is null || entry.Window == window)
                && (state is null || entry.State == state)
                && (request.Name is null || string.Equals(entry.Value.Name, request.Name, StringComparison.OrdinalIgnoreCase))
            )
            {
                _ = entry.Value.Undo(entry.Window.Core.Tree, entry.Node);
                _entries.RemoveAt(i);
                undone++;
                if (entry.State != PseudoState.None && !TriesLookOf(entry.Window, entry.Node, entry.State))
                {
                    entry.Window.Core.Tree.ShowLookOf(entry.Node, entry.State, on: false);
                }
            }
        }

        return json => json.WriteNumber("values", undone);
    }

    private Entry? Find(InspectedWindow window, NodeHandle node, PseudoState state, StyleValue value) =>
        _entries.Find(entry => entry.Window == window && entry.Node == node && entry.State == state && entry.Value == value);

    // The tree has forgotten the values of a node that was freed.
    private void Forget() => _entries.RemoveAll(entry => !windows().Contains(entry.Window) || !entry.Window.Core.Tree.Nodes.IsAlive(entry.Node));

    // A node shows the look of a state as long as a value of that look is tried.
    private bool TriesLookOf(InspectedWindow window, NodeHandle node, PseudoState state) =>
        _entries.Exists(entry => entry.Window == window && entry.Node == node && entry.State == state);

    private sealed class Entry(InspectedWindow window, NodeHandle node, PseudoState state, StyleValue value, string text)
    {
        public InspectedWindow Window { get; } = window;

        public NodeHandle Node { get; } = node;

        public PseudoState State { get; } = state;

        public StyleValue Value { get; } = value;

        public string Text { get; set; } = text;
    }
}
