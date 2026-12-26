namespace XylemUI.DevToolsCli;

/// <summary>
/// A command that a running app answers (design §12.6): the one table that the command line, its help, and the MCP tools are made from.
/// </summary>
/// <param name="Name">The name, in the terminal, in MCP, and in the request.</param>
/// <param name="Usage">Its arguments, for the help.</param>
/// <param name="Description">What it does, for the help and for an AI agent.</param>
/// <param name="IsReadOnly">Whether it changes nothing in the app.</param>
/// <param name="Fields">The fields of its request.</param>
internal sealed record AppCommand(string Name, string Usage, string Description, bool IsReadOnly, IReadOnlyList<CommandField> Fields)
{
    // The two fields come before the table, whose initializer reads them.
    private static readonly CommandField Window = new(
        "window",
        FieldKind.Count,
        FieldPlace.Option,
        "The number of the window, as the command apps lists it; the first open window when not given."
    );

    private static readonly CommandField Key = new("key", FieldKind.Text, FieldPlace.Argument, "The test ID or the text of the node.", true);

    /// <summary>
    /// Gets the commands, in the order of the help.
    /// </summary>
    public static IReadOnlyList<AppCommand> All { get; } =
    [
        new(
            "tree",
            "[--node <number>] [--depth <levels>]",
            "Lists the nodes of a window, parents before children: number, box in the window, text, test ID, role, and name. With a node, starts there and adds its layout and look.",
            true,
            [
                new CommandField("node", FieldKind.Text, FieldPlace.Option, "The number of the node to start at, as 42.7."),
                new CommandField("depth", FieldKind.Count, FieldPlace.Option, "How many levels below the start to list; all when not given."),
                Window,
            ]
        ),
        new("find", "<test ID or text>", "Finds the one node that has a test ID or a text; fails when none or several have it.", true, [Key, Window]),
        new("find_all", "<test ID or text>", "Finds every node that has a test ID or a text.", true, [Key, Window]),
        new(
            "find_by_role",
            "<role> [--name <name>]",
            "Finds the nodes that have a role to assistive technology, such as Button, and a name when one is given.",
            true,
            [
                new CommandField("role", FieldKind.Text, FieldPlace.Argument, "The role, such as Button or CheckBox.", true),
                new CommandField("name", FieldKind.Text, FieldPlace.Option, "The name that assistive technology reads."),
                Window,
            ]
        ),
        new(
            "click",
            "<number | test ID or text> | --at <x>,<y>",
            "Presses the center of a node, or a point of the window, with the left mouse button. A node scrolled out of view is scrolled into view first. Fails without pressing when another node is in front or the node does not show. Give one of node, key, and x with y.",
            false,
            [
                new CommandField("node", FieldKind.Text, FieldPlace.Special, "The number of the node, as 42.7."),
                new CommandField("key", FieldKind.Text, FieldPlace.Argument, "The test ID or the text of the node."),
                new CommandField("x", FieldKind.Coordinate, FieldPlace.Special, "The x of the point, in logical pixels, as the boxes are."),
                new CommandField("y", FieldKind.Coordinate, FieldPlace.Special, "The y of the point."),
                Window,
            ]
        ),
        new(
            "press",
            "<key>",
            "Presses a key with its modifiers and releases it, in the node that has the focus.",
            false,
            [new CommandField("stroke", FieldKind.Text, FieldPlace.Argument, "The key, as Ctrl+S, ctrl-s, enter, or f5.", true), Window]
        ),
        new(
            "type",
            "<text>",
            "Types a text into the node that has the focus.",
            false,
            [new CommandField("text", FieldKind.Text, FieldPlace.Argument, "The text.", true), Window]
        ),
        new("screenshot", "[--out <file>]", "Takes a picture of a window, as a PNG, also of one that is hidden or minimized.", true, [Window]),
        new(
            "frames",
            "[--last <number>] | --details --for <seconds> [--top <number>]",
            "Tells where the time of a window's last 600 frames went, in milliseconds: the median, the 95th percentile, and the maximum of each stage and of the app's code between frames, the five slowest frames, and the longest runs of the app's code outside frames. A frame is slow when it and the longest run before it took more than one refresh of the screen. The time that the OS and other components took on the UI thread is not in it. With details, measures the layout and the drawing of each node, and the GPU, for some seconds, in which the app is slower.",
            true,
            [
                new CommandField(
                    "last",
                    FieldKind.Count,
                    FieldPlace.Option,
                    "Lists this many of the last frames, the newest last, instead of the slowest."
                ),
                new CommandField("details", FieldKind.Flag, FieldPlace.Option, "Measures each node; wants seconds."),
                new CommandField("seconds", FieldKind.Count, FieldPlace.Special, "How many seconds to measure the nodes, from 1 to 60."),
                new CommandField("top", FieldKind.Count, FieldPlace.Option, "How many nodes to list, the longest first; 20 when not given."),
                Window,
            ]
        ),
    ];

    /// <summary>
    /// Returns the command of a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The command; <see langword="null"/> when there is none.</returns>
    public static AppCommand? Find(string name) => All.FirstOrDefault(command => command.Name == name);
}
