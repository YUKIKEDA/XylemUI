using System.Collections;
using System.Reflection;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The app's one tree (design §2.7, "アプリで 1 つの木", Issue #1897): every window's nodes are in it, a window's frame and its parts go by
// that window alone, and a window that closes gives back its nodes, its rows, and its number.
public sealed class OneTreeTests
{
    private static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// Windows that open and close leave nothing in the tree: no node, no row of a table, no slot, and no memory that grows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with one window. Each other window holds a virtualized list, texts, an access key, a tooltip, a scroll state, a size
    ///   state, a test ID, and an accessible name.
    ///
    /// Steps:
    /// - Open and close such a window twice; read the tree. Open and close it 98 times more; read again.
    ///
    /// Expected:
    /// - The live nodes, the slots of the arena, the window numbers, and the rows of each table are the same.
    /// - The heap after a full collection grew by less than 64 KB, where one window's tree holds more than that.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpeningAndClosing_LeavesNothingInTheTree()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10));

        // The headless app keeps every window it made until it ends, which a real app does not: the test takes them out of its list.
        var made = (List<HeadlessWindow>)typeof(HeadlessApp).GetField("_made", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
        OpenAndClose();
        OpenAndClose();
        string before = Describe(app.Tree);
        long heap = GC.GetTotalMemory(forceFullCollection: true);

        for (int i = 0; i < 98; i++)
        {
            OpenAndClose();
        }

        long grown = GC.GetTotalMemory(forceFullCollection: true) - heap;
        Assert.Equal(before, Describe(app.Tree));
        Assert.True(grown < 64 * 1024, $"The heap grew by {grown} bytes.");
        app.AssertNoLeakedScopes();

        void OpenAndClose()
        {
            HeadlessWindow window = app.OpenWindow(Content);
            _ = app.PumpAndSettle();
            window.Pointer.Move(20, 10);
            app.Pump(500 * Ms);
            _ = window.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            window.Close();
            _ = app.PumpAndSettle();
            _ = made.Remove(window);
            window.FreeRenderer();
        }

        static Element Content() =>
            Column(
                Button(AccessText("_Save"), static () => { }).Width(100).Height(30).Tooltip(() => Elements.Text("tip")),
                Elements.Text("text").TestId("text").Accessible(new AccessibilityInfo { Name = "name" }).LayoutSize(new LayoutSizeState()),
                Box()
                    .Height(100)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]),
                        static i => i,
                        static _ => Box().Height(20),
                        new VirtualListState(),
                        new VirtualOptions()
                    )
            );
    }

    /// <summary>
    /// An element of one window is no child of a part in another.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with a box that its first window's root made and did not put anywhere.
    ///
    /// Steps:
    /// - Open a second window whose root puts the box into a column.
    ///
    /// Expected:
    /// - The root's exception is reported as an <see cref="ArgumentException"/>, and the box has no parent.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ElementOfAnotherWindow_IsRefusedAsAChild()
    {
        Element stray = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            stray = Box();
            return Box();
        });

        _ = app.OpenWindow(() => Column(stray));

        _ = Assert.IsType<ArgumentException>(Assert.Single(app.TakeExceptions()).Exception);
        Assert.True(app.Tree.Nodes.GetRef(stray.Node).Parent.IsNone);
    }

    /// <summary>
    /// A part of one window cannot relate a field to an element of another.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with a box that its first window's root made.
    ///
    /// Steps:
    /// - Open a second window whose root makes a field. The field's control attaches the box of the first window to the field.
    ///
    /// Expected:
    /// - The root's exception is reported as an <see cref="ArgumentException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ElementOfAnotherWindow_IsRefusedByAField()
    {
        Element stray = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => stray = Box());

        _ = app.OpenWindow(() => Primitive.Field(default, () =>
            {
                FieldContext.Current.Use()!.Attach(stray);
                return Box();
            }));

        _ = Assert.IsType<ArgumentException>(Assert.Single(app.TakeExceptions()).Exception);
    }

    /// <summary>
    /// A form whose fields are in two windows runs each window's fields in the order of its tree, the window whose fields registered
    /// first before the other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One form state, given to a form in each of two windows. The first window's form holds the fields "a" and "b" in this order,
    ///   made the other way round; the second one's the fields "c" and "d", made the other way round too. Every rule fails.
    ///
    /// Steps:
    /// - Validate the form; read the order the rules ran in, and the focus of both windows.
    ///
    /// Expected:
    /// - "a", "b", "c", "d"; the focus is on "a" in the first window, and on no node in the second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OneFormInTwoWindows_RunsEachWindowsFieldsInTreeOrder()
    {
        var form = new FormState();
        List<string> ran = [];
        Element first = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Form(form, () =>
            {
                Element b = Checked("b");
                return Column(first = Checked("a"), b);
            }));
        HeadlessWindow second = app.OpenWindow(() => Form(form, () =>
            {
                Element d = Checked("d");
                return Column(Checked("c"), d);
            }));

        bool valid = form.Validate();
        _ = app.PumpAndSettle();

        Assert.False(valid);
        Assert.Equal(["a", "b", "c", "d"], ran);
        NodeHandle focused = app.Windows[0].Core.UiWindow.Focus.Focused;
        Assert.True(!focused.IsNone && app.Tree.IsInSubtree(focused, first.Node));
        Assert.True(second.Core.UiWindow.Focus.Focused.IsNone);

        Element Checked(string name)
        {
            var validation = new FieldValidation<string>(Signal.Create(name), Fail);
            return Field(default, static () => Box().Width(10).Height(10).Focusable(), new FieldOptions { Validation = validation });
        }

        string? Fail(string value)
        {
            ran.Add(value);
            return "Bad";
        }
    }

    /// <summary>
    /// Toasts, tooltips, and hover cards are each window's own: one of each shows in two windows at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a toast host, a box with a tooltip, and a box with a hover card.
    ///
    /// Steps:
    /// - Show a toast in each; read. Point at each window's tooltip box, for a second; read. Point at each one's card box; read.
    ///
    /// Expected:
    /// - Each window shows its own toast, then its own tooltip, then its own card.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToastsTooltipsAndCards_ShowInTwoWindowsAtOnce()
    {
        var hosts = new ToastHost[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Content(0));
        HeadlessWindow second = app.OpenWindow(() => Content(1));
        HeadlessWindow first = app.Windows[0];
        _ = app.PumpAndSettle();

        _ = hosts[0].Show(new ToastRequest("toast 0"));
        _ = hosts[1].Show(new ToastRequest("toast 1"));
        app.Pump(10 * Ms);
        string toasts = Shown("toast");
        PointAtBoth(15);
        string tips = Shown("tip");

        // Away first: the tooltip covers the box below it.
        PointAtBoth(250);
        PointAtBoth(45);
        string cards = Shown("card");
        _ = app.PumpAndSettle();

        Assert.Equal(("0|1", "0|1", "0|1"), (toasts, tips, cards));

        Element Content(int window)
        {
            hosts[window] = Toasts.Use(new ToastHostOptions { Panel = static parts => Row(parts.Title) });
            return Column(
                Box().Width(100).Height(30).Tooltip(() => Elements.Text($"tip {window}")),
                Box().Width(100).Height(30).HoverCard(() => Elements.Text($"card {window}"))
            );
        }

        void PointAtBoth(int y)
        {
            first.Pointer.Move(50, y);
            second.Pointer.Move(50, y);
            app.Pump(1_000 * Ms);
        }

        string Shown(string what) =>
            string.Join(
                '|',
                new[] { first, second }.Select(window => string.Concat(Enumerable.Range(0, 2).Where(i => window.FindAll($"{what} {i}").Count > 0)))
            );
    }

    /// <summary>
    /// A dialog's backdrop and a selected menu bar of one window leave the other window's alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a dialog that has a backdrop, and a button "_Save" that counts.
    ///
    /// Steps:
    /// - Open the first window's dialog, then the second's; read the fills of the backdrops. Close the second's. Press Alt+S in each.
    ///
    /// Expected:
    /// - Both backdrops paint: each is the lowest of its window.
    /// - Alt+S in the first window does nothing behind its dialog; in the second it presses the second's button alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DialogAndAccessKeys_AreEachWindowsOwn()
    {
        Signal<bool>[] open = [Signal.Create(false), Signal.Create(false)];
        var saves = new int[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Content(0),
            new HeadlessOptions { Renderer = static () => new WarpRenderer() }
        );
        HeadlessWindow second = app.OpenWindow(() => Content(1));
        _ = app.PumpAndSettle();

        open[0].Set(true);
        _ = app.PumpAndSettle();
        open[1].Set(true);
        _ = app.PumpAndSettle();
        int[] lowest = [BackdropsPainted(app.Windows[0]), BackdropsPainted(second)];
        open[1].Set(false);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.S, KeyModifiers.Alt);
        _ = second.Keyboard.Press(Key.S, KeyModifiers.Alt);

        Assert.Equal([1, 1], lowest);
        Assert.Equal([0, 1], saves);

        Element Content(int window) =>
            Column(
                Button(AccessText("_Save"), () => saves[window]++),
                Dialog(open[window], static () => Box().Width(50).Height(50).Focusable(), new DialogOptions { Backdrop = Color.FromRgb(0x123456) })
            );

        static int BackdropsPainted(HeadlessWindow window)
        {
            Color[] pixels = window.Capture(out _, out _);
            return pixels[^1] == Color.FromRgb(0x123456) ? 1 : 0;
        }
    }

    /// <summary>
    /// A menu bar selected with Alt in one window stops that window's access keys alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a menu bar and a button "_Save" that counts.
    ///
    /// Steps:
    /// - Press and release Alt in the first window; press Alt+S in the second.
    ///
    /// Expected:
    /// - The focus of the first window is in its bar, and the second window's button alone was pressed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectedMenuBar_LeavesTheOtherWindowsKeys()
    {
        var saves = new int[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Content(0));
        HeadlessWindow second = app.OpenWindow(() => Content(1));
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.LeftAlt);
        _ = app.PumpAndSettle();
        bool selected = !app.Windows[0].Core.UiWindow.Focus.Focused.IsNone;
        _ = second.Keyboard.Press(Key.S, KeyModifiers.Alt);

        Assert.True(selected);
        Assert.Equal([0, 1], saves);

        Element Content(int window) =>
            Column(
                MenuBar(MenuBarItem(AccessText("_File"), static () => Column(MenuItem(Box().Width(80).Height(20), static () => { })))),
                Button(AccessText("_Save"), () => saves[window]++)
            );
    }

    /// <summary>
    /// After a window closes, the others take input, move the focus, run animations, and tell the screen reader, and so does a window
    /// that gets the closed one's number.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with two focusable boxes, of which the first counts clicks, and an
    ///   animation of 100 ms.
    ///
    /// Steps:
    /// - Close the first window, in the middle of its animation. Use the second. Open a third; use it, and the second again.
    ///
    /// Expected:
    /// - The third window has the first one's number.
    /// - Each time, the click counts, Tab moves the focus to the second box, the animation is in between after 50 ms and then at its end, and the
    ///   accessibility tree has the box's name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AfterAWindowCloses_TheOthersWork()
    {
        var log = new List<string>();
        var moves = new Animation[3];
        var clicks = new int[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Content(0));
        HeadlessWindow first = app.Windows[0];
        HeadlessWindow second = app.OpenWindow(() => Content(1));
        _ = app.PumpAndSettle();
        int number = first.Core.UiWindow.Number;

        moves[0].Forward();
        app.Pump(50 * Ms);
        first.Close();
        _ = app.PumpAndSettle();
        Use(second, 1);
        HeadlessWindow third = app.OpenWindow(() => Content(2));
        _ = app.PumpAndSettle();
        int reused = third.Core.UiWindow.Number;
        Use(third, 2);
        Use(second, 1);

        Assert.Equal(number, reused);
        Assert.Equal(["ok", "ok", "ok"], log);

        void Use(HeadlessWindow window, int index)
        {
            moves[index].Set(0);
            _ = app.PumpAndSettle();
            int before = clicks[index];
            window.Pointer.Click(20, 10);
            _ = window.Keyboard.Press(Key.Tab);
            bool focused = window.Core.UiWindow.Focus.Focused == window.Find("second").Node;
            moves[index].Forward();
            app.Pump(10 * Ms);
            app.Pump(50 * Ms);
            float between = moves[index].Value.Get();
            _ = app.PumpAndSettle();
            float after = moves[index].Value.Get();
            string? name = window.AccessibilityOf(window.Find("second")).Name;
            log.Add(
                clicks[index] == before + 1 && focused && between is > 0 and < 1 && after == 1 && name == $"box {index}"
                    ? "ok"
                    : $"window {index}: clicks {clicks[index] - before}, focused {focused}, value {between} then {after}, name {name}"
            );
        }

        Element Content(int index)
        {
            moves[index] = Animation.Create(100 * Ms, Curve.Linear);
            return Column(
                Box().Width(100).Height(20).Focusable().OnClick(() => clicks[index]++),
                Box()
                    .Width(100)
                    .Height(20)
                    .Focusable()
                    .TestId("second")
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = $"box {index}" })
            );
        }
    }

    /// <summary>
    /// An owned window that is open while its owner closes goes with it, and both give back their nodes and their numbers.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose first window stays, and a second window with an owned window, open from the start.
    ///
    /// Steps:
    /// - Read the nodes and the numbers before; open the second window; close it.
    ///
    /// Expected:
    /// - Open, the tree has three windows. Closed, the nodes are as many as before, and both windows are released with no node.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerThatCloses_GivesBackTheOwnedWindowToo()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(10).Height(10));
        _ = app.PumpAndSettle();
        int nodes = app.Tree.Nodes.Count;

        HeadlessWindow owner = app.OpenWindow(() =>
            Column(Elements.Text("owner"), Window(Signal.Create(true), static () => Column(Elements.Text("owned")), new OwnedWindowOptions("owned")))
        );
        _ = app.PumpAndSettle();
        UiWindow[] closing = [owner.Core.UiWindow, app.Windows[2].Core.UiWindow];
        int[] numbers = [.. closing.Select(window => (int)window.Number)];
        owner.Close();
        _ = app.PumpAndSettle();

        Assert.Equal(2, numbers.Distinct().Count());
        Assert.Equal(nodes, app.Tree.Nodes.Count);
        Assert.All(closing, window => Assert.Equal((true, 0), (window.IsReleased, window.NodeCount)));
        Assert.All(numbers, number => Assert.Throws<InvalidOperationException>(() => OpenNumbers(app.Tree).First(open => open == number)));
    }

    /// <summary>
    /// A window shown again after it opened later than the setting was made has its access keys underlined as Windows' setting says.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app on a PC that underlines access keys at all times; its second window opens later.
    ///
    /// Steps:
    /// - Read each window's cues.
    ///
    /// Expected:
    /// - Both show them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LaterWindow_ShowsTheAccessKeys_AsTheSettingSays()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box, new HeadlessOptions { KeyboardCues = true });
        HeadlessWindow second = app.OpenWindow(Box);
        _ = app.PumpAndSettle();

        Assert.Equal((true, true), (app.Windows[0].Core.UiWindow.AccessKeyCues.Get(), second.Core.UiWindow.AccessKeyCues.Get()));
    }

    /// <summary>
    /// A minimized window hides its own app-drawn surfaces alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a surface of its own.
    ///
    /// Steps:
    /// - Hide the first window; show it again.
    ///
    /// Expected:
    /// - Its surface is not shown, then shown; the second window's is shown all along.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenWindow_LeavesTheOtherWindowsSurfacesShown()
    {
        ExternalSurface[] surfaces = new ExternalSurface[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Content(0));
        _ = app.OpenWindow(() => Content(1));
        _ = app.PumpAndSettle();
        var seen = new List<(bool, bool)>();
        Read();

        app.Windows[0].SetVisible(false);
        Read();
        app.Windows[0].SetVisible(true);
        Read();

        Assert.Equal([(true, true), (false, true), (true, true)], seen);

        void Read() => seen.Add((surfaces[0].IsShownNow, surfaces[1].IsShownNow));

        Element Content(int window)
        {
            ExternalSurface surface = surfaces[window] = new ExternalSurface();
            Scope.OnCleanup(surface.Dispose);
            return ExternalSurfaceView(surface).Width(50).Height(50);
        }
    }

    // The numbers of the windows the tree has.
    private static IEnumerable<int> OpenNumbers(UiTree tree) =>
        ((UiWindow?[])typeof(UiTree).GetField("_windows", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tree)!)
            .Where(static window => window is not null)
            .Select(static window => (int)window!.Number);

    // What a tree holds: its live nodes, its slots, its windows, and the rows of each collection among its fields.
    private static string Describe(UiTree tree)
    {
        var lines = new List<string>
        {
            $"nodes {tree.Nodes.Count} of {tree.Nodes.SlotCount}, windows {string.Join(',', OpenNumbers(tree))} of {tree.WindowNumbers}",
        };
        Add(tree, nameof(UiTree), 0);
        return string.Join('\n', lines);

        void Add(object owner, string path, int depth)
        {
            foreach (FieldInfo field in owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                object? value = field.GetValue(owner);
                string at = $"{path}.{field.Name}";
                if (value is ICollection rows and not Array)
                {
                    lines.Add($"{at}: {rows.Count}");
                }
                else if (value?.GetType().GetProperty("Count") is { } count && count.PropertyType == typeof(int) && value is IEnumerable)
                {
                    lines.Add($"{at}: {count.GetValue(value)}");
                }
                else if (depth == 0 && value is not null && value.GetType().DeclaringType == typeof(UiTree) && value.GetType().IsClass)
                {
                    Add(value, at, depth + 1);
                }
            }
        }
    }
}
