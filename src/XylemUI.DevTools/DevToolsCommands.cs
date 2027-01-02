using System.Globalization;
using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The commands of the developer tools (design §12.6) that look into a window's tree, and write what they found; and which fields each
/// command has. They run on the UI thread, between frames. <see cref="DevToolsInput"/> has those that press and type.
/// </summary>
/// <param name="windows">Returns the app's open windows.</param>
/// <param name="tried">The values that are tried on the app, which the tools' window changes too; <see langword="null"/> for the commands
/// alone.</param>
internal sealed class DevToolsCommands(Func<IReadOnlyList<InspectedWindow>> windows, TriedParts? tried = null)
{
    /// <summary>
    /// The commands with their fields; "window" chooses the window in all of them. The tool xylemui-devtools states the same.
    /// </summary>
    internal static readonly (string Name, string[] Fields)[] Table =
    [
        ("tree", ["window", "node", "depth"]),
        ("find", ["window", "key"]),
        ("find_all", ["window", "key"]),
        ("find_by_role", ["window", "role", "name"]),
        ("click", ["window", "node", "key", "x", "y"]),
        ("press", ["window", "stroke"]),
        ("type", ["window", "text"]),
        ("screenshot", ["window"]),
        ("frames", ["window", "last", "details", "seconds", "top"]),
        ("invalidations_start", ["window"]),
        ("invalidations_stop", []),
        ("styles", ["window", "node", "state"]),
        ("set_style", ["window", "node", "name", "value", "state", "all"]),
        ("unset_style", ["window", "node", "name", "state"]),
        ("style_changes", []),
    ];

    /// <summary>
    /// Gets the names of the commands, which the app tells a program that connects.
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = [.. Table.Select(command => command.Name)];

    /// <summary>
    /// Gets what holds the accessibility trees that the commands read. The caller stops it when no more commands come.
    /// </summary>
    public AccessibilityReader Accessibility { get; } = new();

    /// <summary>
    /// Gets the values that are tried on the app.
    /// </summary>
    public TriedValues Tried { get; } = new(tried ?? new TriedParts(windows));

    /// <summary>
    /// Checks that the app has a request's command, and the command its fields: a field written wrongly would otherwise give the answer
    /// to another question.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <exception cref="DevToolsException">It does not.</exception>
    public static void Check(DevToolsRequest request)
    {
        int index = Array.FindIndex(Table, command => command.Name == request.Command);
        if (index < 0)
        {
            throw new DevToolsException(DevToolsError.UnknownCommand, "The app has no command \"" + request.Command + "\".");
        }

        foreach (string field in request.Fields)
        {
            if (!Table[index].Fields.Contains(field))
            {
                throw new DevToolsException(
                    DevToolsError.BadRequest,
                    "The command \"" + request.Command + "\" has no field \"" + field + "\"; it has " + string.Join(", ", Table[index].Fields) + "."
                );
            }
        }
    }

    /// <summary>
    /// Returns a field that a command cannot do without.
    /// </summary>
    /// <param name="value">The field's value.</param>
    /// <param name="field">Its name.</param>
    /// <param name="request">The request.</param>
    /// <returns>The value.</returns>
    /// <exception cref="DevToolsException">The request does not have the field.</exception>
    public static string Required(string? value, string field, DevToolsRequest request) =>
        value ?? throw new DevToolsException(DevToolsError.BadRequest, "The command \"" + request.Command + "\" wants the field \"" + field + "\".");

    /// <summary>
    /// Runs a command that looks into the tree and writes its result, one JSON value.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="json">Where the result goes.</param>
    /// <exception cref="DevToolsException">The app does not have the command, a field is missing, or no node matches.</exception>
    public void Run(DevToolsRequest request, Utf8JsonWriter json)
    {
        Check(request);
        switch (request.Command)
        {
            case "tree":
                Tree(request, json);
                break;
            case "find":
                Find(request, json);
                break;
            case "find_all":
                WriteNodes(WindowOf(request), window => FindAll(window, request), json);
                break;
            case "styles":
                Tried.WriteStyles(WindowOf(request), request, json);
                break;
            case "style_changes":
                Tried.WriteChanges(json);
                break;
            default:
                WriteNodes(WindowOf(request), window => FindByRole(window, request), json);
                break;
        }
    }

    /// <summary>
    /// Writes how many values are tried in a window, so that they are not taken for the app's; nothing when there are none.
    /// </summary>
    /// <param name="count">The number.</param>
    /// <param name="json">Where it goes.</param>
    public static void WriteTried(int count, Utf8JsonWriter json)
    {
        if (count > 0)
        {
            json.WriteNumber("triedValues", count);
        }
    }

    private static List<Element> FindAll(InspectedWindow window, DevToolsRequest request) =>
        TreeSearch.FindAll(window.Core.Tree, window.Core.RootNode, Required(request.Key, "key", request));

    private static List<Element> FindByRole(InspectedWindow window, DevToolsRequest request)
    {
        string name = Required(request.Role, "role", request);

        // Enum.TryParse also takes a number and a list of names, which are no role's name.
        if (
            !Enum.TryParse(name, ignoreCase: true, out SemanticsRole role)
            || !string.Equals(role.ToString(), name, StringComparison.OrdinalIgnoreCase)
        )
        {
            throw new DevToolsException(
                DevToolsError.BadRequest,
                "\"" + name + "\" is no role. The roles are " + string.Join(", ", Enum.GetNames<SemanticsRole>()) + "."
            );
        }

        // The accessibility tree was made for the writer.
        return TreeSearch.FindByRole(window.Core.UiWindow, role, request.Name);
    }

    private NodeWriter Writer(InspectedWindow window, Utf8JsonWriter json)
    {
        Accessibility.Read(window);
        return new NodeWriter(window.Core.UiWindow, json);
    }

    private void WriteNodes(InspectedWindow window, Func<InspectedWindow, List<Element>> search, Utf8JsonWriter json)
    {
        NodeWriter nodes = Writer(window, json);
        List<Element> found = search(window);
        json.WriteStartObject();
        json.WriteNumber("window", window.Id);
        json.WriteStartArray("nodes");
        foreach (Element element in found)
        {
            nodes.Write(element.Node);
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>
    /// Returns the window a request is about: the one it names, or the first that is open.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The window.</returns>
    /// <exception cref="DevToolsException">There is none.</exception>
    public InspectedWindow WindowOf(DevToolsRequest request)
    {
        foreach (InspectedWindow window in windows())
        {
            if (request.Window is null || window.Id == request.Window)
            {
                return window;
            }
        }

        string message = request.Window is { } id
            ? string.Create(CultureInfo.InvariantCulture, $"The app has no open window {id}.")
            : "The app has no open window.";
        throw new DevToolsException(DevToolsError.NotFound, message);
    }

    /// <summary>
    /// Returns the one node that has a request's test ID or text.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="request">The request.</param>
    /// <returns>The node.</returns>
    /// <exception cref="DevToolsException">None has it, or more than one.</exception>
    public static NodeHandle FindOne(InspectedWindow window, DevToolsRequest request)
    {
        List<Element> found = FindAll(window, request);
        if (found.Count == 0)
        {
            throw new DevToolsException(DevToolsError.NotFound, "No node has the test ID or the text \"" + request.Key + "\".");
        }

        if (found.Count > 1)
        {
            throw new DevToolsException(
                DevToolsError.Ambiguous,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{found.Count} nodes have the test ID or the text \"{request.Key}\"; {request.Command} wants one, and find_all lists them."
                )
            );
        }

        return found[0].Node;
    }

    private void Find(DevToolsRequest request, Utf8JsonWriter json)
    {
        InspectedWindow window = WindowOf(request);
        NodeHandle node = FindOne(window, request);
        json.WriteStartObject();
        json.WriteNumber("window", window.Id);
        json.WritePropertyName("node");
        Writer(window, json).Write(node);
        json.WriteEndObject();
    }

    // The window's tree in preorder, then each open popup's, back to front, as the search goes; or one node's subtree, that node with
    // the values of its layout and its look.
    private void Tree(DevToolsRequest request, Utf8JsonWriter json)
    {
        InspectedWindow window = WindowOf(request);
        UiTree tree = window.Core.Tree;
        NodeHandle start = request.Node is { } id ? NodeWriter.Parse(window.Core.UiWindow, id) : window.Core.RootNode;
        NodeWriter nodes = Writer(window, json);
        int depth = request.Depth ?? int.MaxValue;
        json.WriteStartObject();
        json.WriteNumber("window", window.Id);
        WriteTried(Tried.CountIn(window), json);
        json.WriteStartArray("nodes");
        nodes.WriteSubtree(start, depth, details: request.Node is not null);
        if (request.Node is null)
        {
            foreach (PopupHandle popup in window.Core.UiWindow.Popups.Opened)
            {
                nodes.WriteSubtree(popup.Root, depth, details: false);
            }
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }
}
