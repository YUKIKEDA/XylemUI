using System.Globalization;
using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The commands of the developer tools (design §12.6): each looks into a window's tree and writes what it found. They run on the UI
/// thread, between frames.
/// </summary>
/// <param name="windows">Returns the app's open windows.</param>
internal sealed class DevToolsCommands(Func<IReadOnlyList<InspectedWindow>> windows)
{
    /// <summary>
    /// Gets the names of the commands, which the app tells a program that connects.
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = ["tree", "find", "find_all", "find_by_role"];

    /// <summary>
    /// Runs a request's command and writes its result, one JSON value.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="json">Where the result goes.</param>
    /// <exception cref="DevToolsException">The app does not have the command, a field is missing, or no node matches.</exception>
    public void Run(DevToolsRequest request, Utf8JsonWriter json)
    {
        switch (Check(request).Command)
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
            default:
                WriteNodes(WindowOf(request), window => FindByRole(window, request), json);
                break;
        }
    }

    private static DevToolsRequest Check(DevToolsRequest request)
    {
        if (!Names.Contains(request.Command))
        {
            throw new DevToolsException(DevToolsError.UnknownCommand, "The app has no command \"" + request.Command + "\".");
        }

        return request.UnknownField is { } field
            ? throw new DevToolsException(DevToolsError.BadRequest, "No command has the field \"" + field + "\".")
            : request;
    }

    private static string Required(string? value, string field, DevToolsRequest request) =>
        value ?? throw new DevToolsException(DevToolsError.BadRequest, "The command \"" + request.Command + "\" wants the field \"" + field + "\".");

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

        // The writer has made the accessibility tree.
        return TreeSearch.FindByRole(window.Core.Tree, role, request.Name);
    }

    private static void WriteNodes(InspectedWindow window, Func<InspectedWindow, List<Element>> search, Utf8JsonWriter json)
    {
        var nodes = new NodeWriter(window.Core.Tree, json);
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

    private InspectedWindow WindowOf(DevToolsRequest request)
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

    private void Find(DevToolsRequest request, Utf8JsonWriter json)
    {
        InspectedWindow window = WindowOf(request);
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
                    $"{found.Count} nodes have the test ID or the text \"{request.Key}\"; find wants one, and find_all lists them."
                )
            );
        }

        json.WriteStartObject();
        json.WriteNumber("window", window.Id);
        json.WritePropertyName("node");
        new NodeWriter(window.Core.Tree, json).Write(found[0].Node);
        json.WriteEndObject();
    }

    // The window's tree in preorder, then each open popup's, back to front, as the search goes; or one node's subtree, that node with
    // the values of its layout and its look.
    private void Tree(DevToolsRequest request, Utf8JsonWriter json)
    {
        InspectedWindow window = WindowOf(request);
        UiTree tree = window.Core.Tree;
        NodeHandle start = request.Node is { } id ? NodeWriter.Parse(tree, id) : window.Core.RootNode;
        var nodes = new NodeWriter(tree, json);
        int depth = request.Depth ?? int.MaxValue;
        json.WriteStartObject();
        json.WriteNumber("window", window.Id);
        json.WriteStartArray("nodes");
        nodes.WriteSubtree(start, depth, details: request.Node is not null);
        if (request.Node is null)
        {
            foreach (PopupHandle popup in tree.Popups.Opened)
            {
                nodes.WriteSubtree(popup.Root, depth, details: false);
            }
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }
}
