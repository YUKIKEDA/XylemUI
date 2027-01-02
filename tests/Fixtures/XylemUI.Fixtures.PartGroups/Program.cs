using System.Diagnostics;
using XylemUI;
using XylemUI.Primitives;
using XylemUI.Primitives.Tests;
using XylemUI.Testing;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

// One run checks one part (its name in the table below); a run with no argument runs itself once for each part, so that each
// part comes into a process where no part was made before it. The exit code is 0 when every check holds.
if (args.Length == 0)
{
    int failed = 0;
    foreach (string part in Probe.Parts.Keys)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, RedirectStandardError = true };
        if (Probe.IsDotnetHost())
        {
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "XylemUI.Fixtures.PartGroups.dll"));
        }

        start.ArgumentList.Add(part);
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Console.Write(output + error.Result);
        failed += process.ExitCode == 0 ? 0 : 1;
    }

    Console.WriteLine($"parts: {Probe.Parts.Count}, failed: {failed}");
    return failed == 0 ? 0 : 1;
}

return await Probe.RunAsync(args[0]);

/// <summary>
/// The parts, each with the prefix of its group's action names, and the checks of one run.
/// </summary>
internal static class Probe
{
    // A signal is made on the UI thread, so the parts' signals are made when a part is.
    private static Signal<IReadOnlyList<string>> Items() => Signal.Create<IReadOnlyList<string>>(["a", "b"]);

    private static Signal<IReadOnlyList<string>> NoChildren() => Signal.Create<IReadOnlyList<string>>([]);

    /// <summary>
    /// Gets the parts: the prefix of the names of the actions the part's group registers, and what makes the part.
    /// </summary>
    public static Dictionary<string, (string Prefix, Func<Element> Make)> Parts { get; } =
        new()
        {
            ["TextField"] = ("text", static () => TextField(Signal.Create(string.Empty))),

            // An app's node that takes a part's action: the action type derives from the base that implements RegisterGroup.
            ["OnAction<TextActions.Copy>"] = ("text", static () => Box().Focusable().OnAction(static (in ActionEvent<TextActions.Copy> _) => { })),
            ["CodeField"] = ("code", static () => CodeField(new XylemUI.Text.TextBuffer("a"))),
            ["CodeField with a find bar"] = ("find", static () =>
                CodeField(new XylemUI.Text.TextBuffer("a"), new CodeFieldOptions { FindBar = static _ => Box() })
            ),
            ["AutoComplete"] = ("candidates", static () => AutoComplete(Signal.Create(string.Empty), Items(), static _ => Box(), static s => s)),
            ["Menu"] = ("menu", static () => Box().Menu(Signal.Create(true), static () => Column(MenuItem(Box(), static () => { })))),
            ["Select"] = ("select", static () => Select(Signal.Create("a"), ["a", "b"], static _ => Box())),
            ["TreeSelect"] = ("select", static () =>
                TreeSelect(Items(), static s => s, static _ => NoChildren(), static _ => false, Signal.Create("a"), static s => s, static _ => Box())
            ),
            ["MenuBar"] = ("menubar", static () => MenuBar(MenuBarItem(Box(), static () => Column()))),
            ["SearchField"] = ("search", static () => SearchField(Signal.Create(string.Empty))),
            ["EditableLabel"] = ("editablelabel", static () => EditableLabel(Signal.Create(string.Empty))),
            ["PasswordField"] = ("password", static () => PasswordField(Signal.Create(string.Empty))),
            ["TokenField"] = ("tokenfield", static () =>
                TokenField(
                    Signal.Create<IReadOnlyList<string>>([]),
                    Items(),
                    static _ => Box(),
                    static s => s,
                    new TokenFieldOptions<string> { NameOf = static s => s }
                )
            ),
            ["NumberBox"] = ("numberbox", static () => NumberBox(Signal.Create<double?>(0))),
            ["Slider"] = ("slider", static () => Slider(Signal.Create(0.0))),
            ["ColorArea"] = ("colorarea", static () => ColorArea(Signal.Create(default(HsvColor)))),
            ["RadioGroup"] = ("radio", static () => RadioGroup(Signal.Create<string?>(null), static () => Box())),
            ["SwatchPicker"] = ("swatch", static () => SwatchPicker(Signal.Create<string?>(null), ["a", "b"], static _ => Box())),
            ["DropDownButton"] = ("dropdown", static () => DropDownButton(Box(), Signal.Create(false), static () => Box())),
            ["SplitButton"] = ("splitbutton", static () => SplitButton(Box(), static () => { }, Signal.Create(false), static () => Box())),
            ["SegmentedButton"] = ("segmented", static () =>
                SegmentedButton(Signal.Create<IReadOnlySet<string>>(new HashSet<string>()), ["a", "b"], static _ => Box())
            ),
            ["CommandBar"] = ("commandbar", static () => CommandBar([new CommandBarButton(static () => "a", static () => { })])),
            ["CommandBarFlyout"] = ("commandbarflyout", static () =>
                Box().CommandBarFlyout(Signal.Create(true), [new CommandBarButton(static () => "a", static () => { })])
            ),
            ["Dialog"] = ("dialog", static () => Dialog(Signal.Create(true), static () => Box())),
            ["Calendar"] = ("calendar", static () => Calendar(Signal.Create<DateOnly?>(null))),
            ["ListBox"] = ("list", static () => ListBox(Items(), static s => s, new SelectionModel<string>(), static _ => Box())),
            ["Tree"] = ("tree", static () =>
                Tree(
                    Items(),
                    static s => s,
                    static _ => NoChildren(),
                    static _ => false,
                    Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                    new SelectionModel<string>(),
                    static s => s,
                    static _ => Box()
                )
            ),
            ["ColumnView"] = ("columnview", static () =>
                ColumnView(
                    Items(),
                    static s => s,
                    static _ => NoChildren(),
                    static _ => false,
                    Signal.Create<IReadOnlyList<string>>([]),
                    static s => s,
                    static _ => Box()
                )
            ),
            ["Table"] = ("table", static () =>
                Table(
                    Items(),
                    static s => s,
                    Signal.Create<IReadOnlyList<TableColumn<string, string>>>([
                        new TableColumn<string, string>("a", static () => Box(), static _ => Box(), Signal.Create(ColumnWidth.Fit)),
                    ]),
                    new SelectionModel<string>()
                )
            ),
            ["Schedule"] = ("schedule", static () => Schedule<int>(static _ => [])),
            ["Dock"] = ("dock", static () => Dock(Signal.Create(DockLayout.Create(static _ => null)))),
            ["DataGrid"] = ("datagrid", static () =>
                DataGrid(
                    Items(),
                    static s => s,
                    Signal.Create<IReadOnlyList<TableColumn<string, string>>>([
                        new TableColumn<string, string>("a", static () => Box(), static _ => Box(), Signal.Create(ColumnWidth.Fit)),
                    ]),
                    new SelectionModel<string>()
                )
            ),
            ["TabStrip"] = ("tabstrip", static () => TabStrip(Items(), static s => s, Signal.Create("a"), static _ => Box())),
            ["Tabs"] = ("tabs", static () => Tabs(Items(), static s => s, Signal.Create("a"), static _ => Box(), static _ => Box())),
            ["SplitView"] = ("splitter", static () =>
                SplitView(Items(), static s => s, static _ => new SplitPane(Signal.Create(0.5)), static _ => Box())
            ),
            ["PageStack"] = ("pagestack", static () => PageStack(Signal.Create<IReadOnlyList<string>>(["a", "b"]), static s => s, static _ => Box())),
            ["NavigationView"] = ("navigationview", static () =>
                NavigationView(
                    Items(),
                    static s => s,
                    static _ => NoChildren(),
                    static _ => false,
                    Signal.Create<string?>(null),
                    static _ => Box(),
                    static _ => Box()
                )
            ),
            ["OverflowList"] = ("overflowlist", static () => Box().OverflowList(Signal.Create(true), static () => Column(Box()))),
            ["BreadcrumbBar"] = ("breadcrumbbar", static () => BreadcrumbBar(Items(), static _ => Box(), static (_, _) => { })),
            ["PipsPager"] = ("pager", static () => PipsPager(Signal.Create(5), Signal.Create(0), static _ => Box())),
            ["FlipView"] = ("flipview", static () => FlipView(Items(), static s => s, Signal.Create("a"), static _ => Box())),
            ["TabOverview"] = ("taboverview", static () =>
                TabOverview(Items(), static s => s, Signal.Create("a"), Signal.Create(true), static s => s, static _ => Box(), Box())
            ),
            ["ShortcutInput"] = ("shortcut_input", static () => ShortcutInput(Signal.Create<IReadOnlyList<Keystroke>>([]))),
        };

    /// <summary>
    /// Gets the contexts of the rows that name a part's actions but come with another part's group, and not with the part's: the
    /// candidates of a text field, the list of a select, the columns of a rolling picker, a number box, a swatch picker, the
    /// open tree of a tree select, a data grid's rows, and a date and time field (its keys of a slider's, and the keys that open
    /// its calendar, of a select's).
    /// </summary>
    public static Dictionary<string, string[]> Elsewhere { get; } =
        new()
        {
            ["TextField"] = ["ListBox && datagrid"],
            ["OnAction<TextActions.Copy>"] = ["ListBox && datagrid"],
            ["Menu"] = ["TextField && candidates", "SelectList", "PickerColumn"],
            ["Select"] = ["TextField && candidates", "DateTimeField"],
            ["TreeSelect"] = ["TextField && candidates", "DateTimeField"],
            ["ListBox"] = ["TreeSelectSearch && TreeSelectOpen", "ListBox && datagrid"],
            ["Tree"] = ["TreeSelectSearch && TreeSelectOpen"],
            ["MenuBar"] = ["PickerColumn"],
            ["Slider"] = ["NumberBox", "DateTimeField"],
            ["RadioGroup"] = ["SwatchPicker"],
        };

    /// <summary>
    /// Returns whether the process runs on the dotnet host, as under the JIT, and not as its own executable.
    /// </summary>
    /// <returns>Whether it does.</returns>
    public static bool IsDotnetHost() =>
        Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Checks one part: before it, no action of its group can be made and no row names one; after it, every one can, and the
    /// rows that name them are those of <c>DefaultKeyRows.txt</c>, in its order.
    /// </summary>
    /// <param name="part">The part's name in <see cref="Parts"/>.</param>
    /// <returns>0 when the checks hold, else 1.</returns>
    public static async Task<int> RunAsync(string part)
    {
        (string prefix, Func<Element> make) = Parts[part];
        string start = prefix + "::";
        string[] elsewhere = Elsewhere.GetValueOrDefault(part, []);
        string[] names = [.. ActionRegistry.Names.Where(n => n.StartsWith(start, StringComparison.Ordinal))];
        string[] expected =
        [
            .. DefaultKeyRows
                .Read()
                .Select(static line => Row(line))
                .Where(row => row.Name.StartsWith(start, StringComparison.Ordinal) && !elsewhere.Contains(row.Context))
                .Select(static row => row.Text),
        ];
        var errors = new List<string>();
        await HeadlessSession.Run(async () =>
        {
            Check(errors, names.Length > 0, $"no action is named {start}*");
            Check(errors, names.All(static n => !Made(n)), "an action could be made before the part");
            Check(errors, !Rows(start).Any(), "a row named an action before the part");

            await using HeadlessApp app = await HeadlessApp.StartAsync(make, new HeadlessOptions { Width = 400, Height = 300 });
            _ = app.PumpAndSettle();

            string[] notMade = [.. names.Where(static n => !Made(n))];
            Check(errors, notMade.Length == 0, "not made after the part: " + string.Join(", ", notMade));
            string[] rows = [.. Rows(start)];
            Check(
                errors,
                rows.SequenceEqual(expected),
                $"rows {rows.Length}, expected {expected.Length}: " + string.Join("; ", rows.Except(expected).Concat(expected.Except(rows)))
            );
        });

        Console.WriteLine(
            errors.Count == 0 ? $"{part}: ok ({names.Length} actions, {expected.Length} rows)" : $"{part}: " + string.Join(" / ", errors)
        );
        return errors.Count == 0 ? 0 : 1;
    }

    // Whether the action of the name can be made: a name that needs no argument is made, and one that is not registered fails
    // with the error of a part not made yet.
    private static bool Made(string name) =>
        ActionRegistry.TryCreate(name, [], out _, out string? error) || !error.Contains("not been made yet", StringComparison.Ordinal);

    // The rows of the default keymap that name an action with the prefix, as "keys | context | name".
    private static IEnumerable<string> Rows(string start) =>
        Keymap
            .Default.Bindings.Where(row => row.ActionName?.StartsWith(start, StringComparison.Ordinal) == true)
            .Select(static row => $"{row} | {row.Context} | {row.ActionName}");

    // A line of the file without the action's arguments, the action's name, and the row's context.
    private static (string Text, string Name, string Context) Row(string line)
    {
        string[] parts = line.Split(" | ");
        string name = parts[2].Split(' ')[0];
        return ($"{parts[0]} | {parts[1]} | {name}", name, parts[1]);
    }

    private static void Check(List<string> errors, bool holds, string what)
    {
        if (!holds)
        {
            errors.Add(what);
        }
    }
}
