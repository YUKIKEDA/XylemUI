using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The commands that try values on the running app (design §12.6, "動いているアプリの値を変えて試す"), and the values that are tried now. They
/// run on the UI thread.
/// </summary>
/// <param name="windows">The open windows.</param>
internal sealed class TriedValues(Func<IReadOnlyList<InspectedWindow>> windows)
{
    private readonly TriedParts _parts = new(windows);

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
    public int CountIn(InspectedWindow window) => _parts.Values().Count(value => value.Window == window);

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
            if (_parts.Find(window, node, state, value) is { } tried)
            {
                json.WriteString("tried", tried.Text);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>
    /// Writes the values that are tried now, with what it takes to move them to the code: a part after another, in the order they were
    /// first changed; then those that the tools took away by themselves, and why.
    /// </summary>
    /// <param name="json">Where the result goes.</param>
    public void WriteChanges(Utf8JsonWriter json)
    {
        json.WriteStartObject();
        json.WriteStartArray("parts");
        var left = new List<TriedValue>(_parts.Values());
        while (left.Count > 0)
        {
            TriedValue first = left[0];
            json.WriteStartObject();
            WritePart(first, json);
            if (first.ForAll)
            {
                json.WriteBoolean("all", true);
                json.WriteNumber("nodes", first.Nodes.Count);
            }

            if (first.Nodes.Count == 0)
            {
                json.WriteBoolean("shown", false);
            }

            json.WriteStartArray("values");
            foreach (TriedValue value in left.FindAll(first.HasPartOf))
            {
                json.WriteStartObject();
                WriteValue(value, value.AppValue(), json);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
            _ = left.RemoveAll(first.HasPartOf);
        }

        json.WriteEndArray();
        json.WriteStartArray("droppedValues");
        foreach (DroppedValue dropped in _parts.Dropped)
        {
            json.WriteStartObject();
            WritePart(dropped.Value, json);
            WriteValue(dropped.Value, dropped.App, json);
            json.WriteString("reason", dropped.Reason);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WritePart(TriedValue value, Utf8JsonWriter json)
    {
        json.WriteNumber("window", value.Window.Id);
        json.WriteString("id", value.Id);
        if (value.TestId is { } testId)
        {
            json.WriteString("testId", testId);
        }

        if (value.Place is { } place)
        {
            json.WriteStartObject("madeAt");
            NodeWriter.WritePlace(place, json);
            json.WriteEndObject();
        }
    }

    private static void WriteValue(TriedValue value, string? app, Utf8JsonWriter json)
    {
        json.WriteString("name", value.Value.Name);
        if (value.State != PseudoState.None)
        {
            json.WriteString("state", value.State.ToString());
        }

        json.WriteString("app", app);
        json.WriteString("tried", value.Text);
        json.WriteString("code", value.Value.CodeOf(value.Text));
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
        if (request.All && tree.PlaceOf(node)?.Id is null)
        {
            throw new DevToolsException(
                DevToolsError.Failed,
                "The line that made the node " + request.Node + " is not known, so neither are the other parts it made: no value was changed."
            );
        }

        string? app = value.AppValueOf(tree, node);
        var tried = new TriedValue(window, state, value, wanted, node, request.All);
        _parts.Add(tried, node);
        int count = tried.Nodes.Count;
        return json =>
        {
            json.WriteNumber("nodes", count);
            json.WriteString("app", app);
            json.WriteString("tried", tried.Text);
        };
    }

    private Action<Utf8JsonWriter> Unset(InspectedWindow window, DevToolsRequest request)
    {
        PseudoState? state = request.State is null ? null : StateOf(request);
        if (request.Name is { } name)
        {
            // A name of no value is an error, not "nothing was tried".
            _ = ValueOf(name, state ?? PseudoState.None);
        }

        List<TriedValue> asked =
        [
            .. _parts
                .Values()
                .Where(value =>
                    (state is null || value.State == state)
                    && (request.Name is null || string.Equals(value.Value.Name, request.Name, StringComparison.OrdinalIgnoreCase))
                ),
        ];
        if (request.Node is { } id)
        {
            asked = OfNode(asked.FindAll(value => value.Window == window), window, id);
        }
        else if (request.Window is not null)
        {
            _ = asked.RemoveAll(value => value.Window != window);
        }
        else if (request.Name is null && state is null)
        {
            _parts.ForgetDropped();
        }

        for (int i = asked.Count - 1; i >= 0; i--)
        {
            _parts.Remove(asked[i]);
        }

        return json => json.WriteNumber("unsetValues", asked.Count);
    }

    // What the node shows: under its own value, the one for all the parts of its line stays. A part that is not in the tree now goes by its
    // last number.
    private static List<TriedValue> OfNode(List<TriedValue> values, InspectedWindow window, string id)
    {
        List<TriedValue> own = values.FindAll(value => !value.ForAll && value.Id == id);
        NodeHandle node = default;
        if (own.Count == 0 || values.Exists(static value => value.ForAll))
        {
            try
            {
                node = NodeWriter.Parse(window.Core.Tree, id);
            }
            catch (DevToolsException) when (own.Count > 0)
            {
                return own;
            }
        }

        own.AddRange(
            values.FindAll(value =>
                value.ForAll && value.Nodes.Contains(node) && !own.Exists(single => single.State == value.State && single.Value == value.Value)
            )
        );
        return own;
    }
}
