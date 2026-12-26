namespace XylemUI.DevToolsCli;

/// <summary>
/// A command (design §12.6): the one table that the command line, its help, and the MCP tools are made from.
/// </summary>
/// <param name="Name">The name, in the terminal, in MCP, and in the request.</param>
/// <param name="Usage">Its arguments, for the help.</param>
/// <param name="Description">What it does, for the help and for an AI agent.</param>
/// <param name="IsReadOnly">Whether it changes nothing in the app.</param>
/// <param name="Fields">The fields of its request.</param>
internal sealed record AppCommand(string Name, string Usage, string Description, bool IsReadOnly, IReadOnlyList<CommandField> Fields)
{
    /// <summary>
    /// The command that begins a recording of the reasons; for an agent, whose connection stays open until <see cref="StopInvalidations"/>.
    /// </summary>
    public const string StartInvalidations = "invalidations_start";

    /// <summary>
    /// The command that ends the recording and gives what it has.
    /// </summary>
    public const string StopInvalidations = "invalidations_stop";

    // The shared fields come before the table, whose initializer reads them.
    private static readonly CommandField Window = new(
        "window",
        FieldKind.Count,
        FieldPlace.Option,
        "The number of the window, as the command apps lists it; the first open window when not given."
    );

    private static readonly CommandField Key = new("key", FieldKind.Text, FieldPlace.Argument, "The test ID or the text of the node.", true);

    private static readonly CommandField StyleNode = new(
        "node",
        FieldKind.Text,
        FieldPlace.Argument,
        "The number of the node, as 42.7; tree and find give it.",
        true
    );

    private static readonly CommandField State = new(
        "state",
        FieldKind.Text,
        FieldPlace.Option,
        "The state whose look is meant, Hovered or Pressed; the node shows that look while a value of it is tried. The plain look when not given."
    );

    /// <summary>
    /// Gets the commands that a running app answers, each of which is a tool of an agent.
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
        new(
            StartInvalidations,
            string.Empty,
            "Starts to record why the nodes of a window are drawn again. The recording goes on until invalidations_stop, for 5 minutes at most, and the app is slower. Starting again throws away what was recorded.",
            true,
            [Window]
        ),
        new(
            StopInvalidations,
            string.Empty,
            "Ends the recording of invalidations_start and tells why nodes were drawn again: one entry for each line of the app's code that wrote a signal or a node, with how often it wrote, how many nodes and frames that led to, the kinds of change, and a few of the nodes; a change that no code of the app made has a source, such as animation or scroll. Only the last 4,096 changes are kept, and dropped counts the others.",
            true,
            []
        ),
        new(
            "styles",
            "<number> [--state <state>]",
            "Lists the values of a node's layout and look that set_style can change: the value the app gave each, none when it gave none, and the tried one.",
            true,
            [StyleNode, State, Window]
        ),
        new(
            "set_style",
            "<number> <name> <value> [--state <state>] [--all]",
            "Tries a value on one node of the running app, in place of the app's, without a change of its code. The node keeps showing it, also when the app writes the value or makes the part again, until unset_style takes it away or the app ends.",
            false,
            [
                StyleNode,
                new CommandField(
                    "name",
                    FieldKind.Text,
                    FieldPlace.Argument,
                    "The name of the value, which is the name of the method that writes it in the app's code, as Padding or Background; styles lists them.",
                    true
                ),
                new CommandField(
                    "value",
                    FieldKind.Text,
                    FieldPlace.Argument,
                    "The value, written as the arguments of that method: 12, 8 for Padding, #RRGGBB or #RRGGBBAA for a color, Center for an alignment.",
                    true
                ),
                State,
                new CommandField(
                    "all",
                    FieldKind.Flag,
                    FieldPlace.Option,
                    "Tries it on all the parts of the window that the same line of the app's code makes, also those it makes later, as the rows of a list."
                ),
                Window,
            ]
        ),
        new(
            "unset_style",
            "[<number>] [<name>] [--state <state>]",
            "Takes tried values away, so that the node shows the app's again: one, those of a node, or all of the app when neither is given.",
            false,
            [
                new CommandField("node", FieldKind.Text, FieldPlace.Argument, "The number of the node, as 42.7; all nodes when not given."),
                new CommandField("name", FieldKind.Text, FieldPlace.Argument, "The name of the value; all values when not given."),
                State,
                Window,
            ]
        ),
        new(
            "style_changes",
            string.Empty,
            "Lists the values that are tried now, to move them to the app's code: the line that made the node, the app's value, the tried one, and the call that writes it. Then those that were taken away because the code changed, or the part or its item is gone.",
            true,
            []
        ),
    ];

    /// <summary>
    /// Gets the command that records for some seconds: what a terminal has in place of the two of an agent, as each of its commands ends
    /// its connection.
    /// </summary>
    public static AppCommand Invalidations { get; } =
        new(
            "invalidations",
            "--for <seconds>",
            "Records for some seconds why the nodes of a window are drawn again, in which the app is slower, and lists the lines of the app's code that led to it, with the number of the nodes and a few of them.",
            true,
            [new CommandField("seconds", FieldKind.Count, FieldPlace.Special, "How many seconds to record, from 1 to 60.", true), Window]
        );

    /// <summary>
    /// Gets the commands of a terminal, in the order of the help.
    /// </summary>
    public static IReadOnlyList<AppCommand> Terminal { get; } =
    [.. All.Where(static command => command.Name is not (StartInvalidations or StopInvalidations)), Invalidations];

    /// <summary>
    /// Returns the command of a terminal that has a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The command; <see langword="null"/> when there is none.</returns>
    public static AppCommand? Find(string name) => Terminal.FirstOrDefault(command => command.Name == name);
}
