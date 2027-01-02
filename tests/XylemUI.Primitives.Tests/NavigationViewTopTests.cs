using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The navigation view's top form and its overflow (row B5's fifth PR, design §13.1, "The navigation group", "NavigationView", "上の形
// であふれた時" and "上の形の置き方") in a headless window of 1,200 × 600. Unless a test says otherwise, the main list holds home, docs,
// a line, a heading, music, video, and photos; docs has d1 and d2; the foot's list holds settings. Each entry is a box of 100 × 40, the
// "More" button's content a box of 40 × 40, and each content a box of 10 × 10. The view sits in a box 500 high, below a focusable box
// of 50 × 20; the test sets the box's width, 1,100 at first, where every entry fits.
public sealed class NavigationViewTopTests
{
    private const string Menu = "Navigation menu";
    private const string More = "More";

    /// <summary>
    /// The band lies over the content and holds, from the left, Leading, PaneHeader, the main list, a space, PaneSearch, PaneFooter,
    /// the list of the foot, and Trailing (#1352's question 5-1), in the pane's look; the look reads the top form.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Leading 30 wide, PaneHeader 20, PaneSearch 50, PaneFooter 60, and Trailing 70, each 40 high; a pane's look that notes the
    ///   form it gets and returns the band as it is.
    ///
    /// Steps:
    /// - Read the left of each part, of home and photos, of settings, and the top of the content; the forms the pane's look got; and
    ///   the form the item's look reads.
    ///
    /// Expected:
    /// - Leading 0, PaneHeader 30, home 50, photos 650, PaneSearch 820, PaneFooter 870, settings 930, Trailing 1,030; the content's
    ///   top 60, under the band; the pane's look called once, with Top; the form Top.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Band_PlacesItsPartsInOrder()
    {
        Element leading = default;
        Element header = default;
        Element search = default;
        Element footer = default;
        Element trailing = default;
        var panes = new List<NavigationViewMode>();
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string>
            {
                Leading = () => leading = Box().Width(30).Height(40),
                PaneHeader = () => header = Box().Width(20).Height(40),
                PaneSearch = () => search = Box().Width(50).Height(40),
                PaneFooter = () => footer = Box().Width(60).Height(40),
                Trailing = () => trailing = Box().Width(70).Height(40),
                Pane = (mode, band) =>
                {
                    panes.Add(mode.Get());
                    return band;
                },
            },
            select: "home"
        );
        int Left(Element e) => (int)scene.App.Frames.WindowBox(e.Node).X;

        int[] lefts = [Left(leading), Left(header), Left(scene.Item("home")), Left(scene.Item("photos"))];
        int[] ends = [Left(search), Left(footer), Left(scene.Item("settings")), Left(trailing)];

        Assert.Equal([0, 30, 50, 650], lefts);
        Assert.Equal([820, 870, 930, 1030], ends);
        Assert.Equal(60, (int)scene.App.Frames.WindowBox(scene.Content("home").Node).Y);
        Assert.Equal([NavigationViewMode.Top], panes);
        Assert.Equal(NavigationViewMode.Top, scene.Mode);
    }

    /// <summary>
    /// The band hides, from its end, the entries that do not fit, headings and lines among them, and shows the "More" button only
    /// while it hides one; the menu holds the hidden entries in their order, and the list of the foot hides nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, nothing selected.
    ///
    /// Steps:
    /// - Read the entries shown and whether the "More" button is. Set the width 500 and read again. Press the button, and read the
    ///   entries made in the menu and whether settings is shown. Press Esc, set the width 1,100, and read.
    ///
    /// Expected:
    /// - Every entry and settings, no button; home, docs, line, and settings, with the button; the menu holds head, music, video,
    ///   and photos; again every entry, no button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_HidesFromTheEnd_IntoTheMenu()
    {
        await using Scene scene = await Scene.StartAsync();
        var seen = new List<string> { scene.ShownText() };

        scene.Resize(500);
        seen.Add(scene.ShownText());
        scene.PressMore();
        seen.Add(scene.MenuText());
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        scene.Resize(1100);
        seen.Add(scene.ShownText());

        Assert.Equal(
            [
                "home docs line head music video photos settings",
                "home docs line settings +more",
                "head music video photos",
                "home docs line head music video photos settings",
            ],
            seen
        );
    }

    /// <summary>
    /// An item selected in the menu is selected, closes the menu, and is kept in the band at its place, and the band's last entry
    /// goes to the menu in its stead; an item selected in the band stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 500, nothing selected.
    ///
    /// Steps:
    /// - Press the "More" button and video in the menu. Read the selection, the dialogs, the band, and, with the menu opened again,
    ///   the menu. Press Esc, press home in the band, and read the band.
    ///
    /// Expected:
    /// - video, no dialog, home, docs, video, and settings with the button; the menu holds line, head, music, and photos; after home,
    ///   the band holds home, docs, and line with settings and the button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Menu_Selection_KeepsTheItemInTheBand()
    {
        await using Scene scene = await Scene.StartAsync(width: 500);

        scene.PressMore();
        scene.Click("video");
        string selected = scene.Selected.Get()!;
        int dialogs = scene.Dialogs();
        string band = scene.ShownText();
        scene.PressMore();
        string menu = scene.MenuText();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        scene.Click("home");

        Assert.Equal(("video", 0), (selected, dialogs));
        Assert.Equal("home docs video settings +more", band);
        Assert.Equal("line head music photos", menu);
        Assert.Equal("home docs line settings +more", scene.ShownText());
    }

    /// <summary>
    /// At least one entry stays in the band: the selected item, or the item over the selected one, else the first entry.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 150, nothing selected.
    ///
    /// Steps:
    /// - Read the band. Set the width 50 and read. Select music, then d1, and read after each.
    ///
    /// Expected:
    /// - home with the button; home with the button; music with the button; docs with the button; settings in each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_KeepsOneEntry()
    {
        await using Scene scene = await Scene.StartAsync(width: 150);
        var seen = new List<string> { scene.ShownText() };

        scene.Resize(50);
        seen.Add(scene.ShownText());
        scene.Selected.Set("music");
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.ShownText());
        scene.Selected.Set("d1");
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.ShownText());

        Assert.Equal(["home settings +more", "home settings +more", "music settings +more", "docs settings +more"], seen);
    }

    /// <summary>
    /// The top form has no pane: it makes no pane's button and no drawer, and it neither writes nor follows the app's open state
    /// (PR #1262's question 1, P12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with the open state false, which an effect counts the changes of.
    ///
    /// Steps:
    /// - Set the width 500 and 1,100; write true, then false. Read the changes, the pane's buttons, and the dialogs after each.
    ///
    /// Expected:
    /// - The two writes of the test alone; no pane's button and no dialog.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PaneOpen_IsNeitherReadNorWritten()
    {
        var open = Signal.Create(false);
        int changes = -1;
        await using Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { PaneOpen = open }, watch: () =>
            Effect.Create(() => (_, changes) = (open.Get(), changes + 1))
        );
        var seen = new List<string>();
        void Read() => seen.Add($"{scene.App.FindByRole(SemanticsRole.Button, Menu).Count} {scene.Dialogs()}");

        scene.Resize(500);
        Read();
        scene.Resize(1100);
        Read();
        open.Set(true);
        _ = scene.App.PumpAndSettle();
        Read();
        open.Set(false);
        _ = scene.App.PumpAndSettle();
        Read();

        Assert.Equal(2, changes);
        Assert.Equal(["0 0", "0 0", "0 0", "0 0"], seen);
    }

    /// <summary>
    /// The children of an item of the band show in a flyout below it, which an item with no children selected in it closes; the item
    /// then shows the selection of its child (design §13.1, Q8 and P14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100.
    ///
    /// Steps:
    /// - Press docs; read the dialogs, the top of the flyout's d1 against the band's bottom, and whether docs reads as expanded. Press
    ///   d1; read the selection, the dialogs, and the item that shows the selection.
    ///
    /// Expected:
    /// - One dialog, d1 at 60 or below, docs expanded; d1 selected, no dialog, docs showing the selection and read as the current page.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Item_ShowsItsChildren_InAFlyoutBelow()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Click("docs");
        int dialogs = scene.Dialogs();
        float top = scene.App.Frames.WindowBox(scene.Item("d1").Node).Y;
        bool? expanded = scene.App.AccessibilityOf(scene.Item("docs")).IsExpanded;
        scene.Click("d1");

        Assert.Equal((1, true), (dialogs, expanded));
        Assert.True(top >= 60, $"The flyout's first item is at {top}.");
        Assert.Equal(("d1", 0), (scene.Selected.Get(), scene.Dialogs()));
        Assert.True(scene.Look("docs").IsChildSelected.Get());
        Assert.Equal(SemanticsCurrent.Page, scene.App.AccessibilityOf(scene.Item("docs")).Current);
    }

    /// <summary>
    /// In the band the left and the right arrows move the focus alone among the items shown, past headings and lines, and stop at
    /// the ends; Home and End go to the ends, the up and the down arrows do nothing there, and Enter selects; Tab enters at the
    /// selected item and stops once in the band.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100 with music selected; the focus on the box above the view.
    ///
    /// Steps:
    /// - Press Tab, Right, Right, Right, Left, Home, Left, End, Right, Down, Up, Tab. Then select none, set the width 500, focus
    ///   home, and press End, Home, and Enter.
    ///
    /// Expected:
    /// - music, video, photos, photos, video, home, home, photos, photos, photos, photos, and settings (the hidden "More" button
    ///   takes no stop); at 500 docs, the last item shown, then home, which Enter selects.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheFocusAcross_AndStopAtTheEnds()
    {
        await using Scene scene = await Scene.StartAsync(select: "music");
        _ = scene.App.Focus(scene.Before);

        string[] keys = scene.Keys(
            (Key.Tab, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Left, KeyModifiers.None),
            (Key.Home, KeyModifiers.None),
            (Key.Left, KeyModifiers.None),
            (Key.End, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Up, KeyModifiers.None),
            (Key.Tab, KeyModifiers.None)
        );
        scene.Selected.Set(null);
        scene.Resize(500);
        _ = scene.App.Focus(scene.Item("home"));
        string[] narrow = scene.Keys((Key.End, KeyModifiers.None), (Key.Home, KeyModifiers.None), (Key.Enter, KeyModifiers.None));

        Assert.Equal(["music", "video", "photos", "photos", "video", "home", "home", "photos", "photos", "photos", "photos", "settings"], keys);
        Assert.Equal(["docs", "home", "home"], narrow);
        Assert.Equal("home", scene.Selected.Get());
    }

    /// <summary>
    /// A focused entry that the band hides gives the focus to the "More" button (design §13.1, "Overflow の仕組み", PR #1262's
    /// question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, photos focused.
    ///
    /// Steps:
    /// - Set the width 500 and read the focused node.
    ///
    /// Expected:
    /// - The "More" button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenFocusedItem_GivesTheFocusToTheMoreButton()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Item("photos"));
        _ = scene.App.PumpAndSettle();

        scene.Resize(500);

        Assert.Equal(["more"], scene.Keys());
    }

    /// <summary>
    /// Assistive technology reads the band as navigation named "Navigation menu", each of its lists as a set of tabs across that
    /// counts the items it shows, each item as a tab with its place among them, a heading as a heading of level 3, no line, and
    /// the "More" button as a button named "More" that opens and closes; the menu's entries as a list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 500, docs selected.
    ///
    /// Steps:
    /// - Read the navigation's name, the sets of tabs, the tabs, home's and docs's values, and the "More" button. Set the width 1,100
    ///   and read the heading and photos. Set the width 500, press the "More" button, and read the lists and the list items.
    ///
    /// Expected:
    /// - "Navigation menu"; the sets 2 and 1 across; 3 tabs; home at 1 and docs at 2, selected and the current page, with children
    ///   and closed; the button closed. At 1,100 a heading of level 3, photos at 5, no separator. The menu: a list of 0 and a group
    ///   of 3 (music, video, and photos), and 3 list items.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsTheBand()
    {
        await using Scene scene = await Scene.StartAsync(width: 500, select: "docs");
        HeadlessApp app = scene.App;

        string navigation = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Navigation))).Name!;
        (int, SemanticsOrientation?)[] sets =
        [
            .. app.FindByRole(SemanticsRole.Tab).Select(t => (app.AccessibilityOf(t).SizeOfSet, app.AccessibilityOf(t).Orientation)),
        ];
        int tabs = app.FindByRole(SemanticsRole.TabItem).Count;
        AccessibilityNodeInfo home = app.AccessibilityOf(scene.Item("home"));
        AccessibilityNodeInfo docs = app.AccessibilityOf(scene.Item("docs"));
        AccessibilityNodeInfo more = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Button, More)));
        scene.Resize(1100);
        AccessibilityNodeInfo heading = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Heading)));
        int photos = app.AccessibilityOf(scene.Item("photos")).PositionInSet;
        int separators = app.FindByRole(SemanticsRole.Separator).Count;
        scene.Resize(500);
        scene.PressMore();
        int[] lists = [.. app.FindByRole(SemanticsRole.List).Select(l => app.AccessibilityOf(l).SizeOfSet)];
        int[] groups = [.. app.FindByRole(SemanticsRole.Group).Where(g => g.Node != scene.Before.Node).Select(g => app.AccessibilityOf(g).SizeOfSet)];
        int items = app.FindByRole(SemanticsRole.ListItem).Count;

        Assert.Equal(Menu, navigation);
        Assert.Equal([(2, SemanticsOrientation.Horizontal), (1, SemanticsOrientation.Horizontal)], sets);
        Assert.Equal(3, tabs);
        Assert.Equal((1, SemanticsStates.Selectable), (home.PositionInSet, home.States));
        Assert.Equal(
            (2, SemanticsStates.Selectable | SemanticsStates.Selected, SemanticsCurrent.Page, (bool?)false),
            (docs.PositionInSet, docs.States, docs.Current, docs.IsExpanded)
        );
        Assert.Equal((bool?)false, more.IsExpanded);
        Assert.Equal((3, 5, 0), (heading.Level, photos, separators));
        Assert.Equal([0], lists);
        Assert.Equal([3], groups);
        Assert.Equal(3, items);
    }

    /// <summary>
    /// The frames of a resize that hides and shows entries of the band, and of one that keeps them, allocate nothing in the steady
    /// state (design §13.1, "測ること", item 5, "上の形のあふれ"), with no accessibility tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, home selected; warmed up with 100 rounds of the steps.
    ///
    /// Steps:
    /// - In the windows of <c>PerformanceAssert.DoesNotAllocate</c>: 1,000 widths of 1,100 and 500 in turn (four entries hidden and
    ///   shown); 1,000 widths of 500 and 510 in turn (none); each settled.
    ///
    /// Expected:
    /// - No allocation; four entries hidden after a frame at 500.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Overflow_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(select: "home");

        void HideShow(int i) => scene.Resize((i & 1) == 0 ? 500 : 1100);
        void Keep(int i) => scene.Resize((i & 1) == 0 ? 500 : 510);

        for (int i = 0; i < 100; i++)
        {
            HideShow(i);
            Keep(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, HideShow);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Keep);
        Assert.Equal("home docs line settings +more", scene.ShownText());
    }

    /// <summary>
    /// The look of an item is told whether the item lies in the band or in the "More" menu, and the app's look of the flyouts wraps
    /// the menu's list (the owner's answers to questions 4 and 5, Issue #1258, comment 7947844816).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 500, where the band hides four entries, with a flyout's look that wraps the list in a box.
    ///
    /// Steps:
    /// - Read home's place and the line's; press "More"; read music's place and how often the look was asked.
    ///
    /// Expected:
    /// - The band, twice; the "More" menu, wrapped once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placement_TellsBandAndMenu()
    {
        int wrapped = 0;
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string>
            {
                FlyoutPanel = list =>
                {
                    wrapped++;
                    return Box(list).Padding(4);
                },
            },
            width: 500
        );
        (NavigationItemPlacement, NavigationItemPlacement) band = (scene.Look("home").Placement.Get(), scene.Look("line").Placement.Get());

        scene.PressMore();

        Assert.Equal((NavigationItemPlacement.TopBand, NavigationItemPlacement.TopBand), band);
        Assert.Equal((NavigationItemPlacement.MoreMenu, 1), (scene.Look("music").Placement.Get(), wrapped));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly List<(string Key, Element Node, NavigationItemLook<string> Look)> _items = [];
        private readonly List<(string Key, Element Node)> _contents = [];
        private IReadOnlySignal<NavigationViewMode>? _mode;
        private Element _host;
        private Element _more;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Roots { get; } =
            Signal.Create<IReadOnlyList<string>>(["home", "docs", "line", "head", "music", "video", "photos"]);

        public Signal<IReadOnlyList<string>> Footer { get; } = Signal.Create<IReadOnlyList<string>>(["settings"]);

        public Dictionary<string, Signal<IReadOnlyList<string>>> Children { get; } =
            new() { ["docs"] = Signal.Create<IReadOnlyList<string>>(["d1", "d2"]) };

        public Signal<string?> Selected { get; } = Signal.Create<string?>(null);

        public Element Before { get; private set; }

        public NavigationViewMode Mode => _mode!.Get();

        public static async Task<Scene> StartAsync(
            NavigationViewOptions<string, string>? options = null,
            float width = 1100,
            string? select = null,
            Action? watch = null
        )
        {
            var scene = new Scene();
            scene.Selected.Set(select);
            options = (options ?? new NavigationViewOptions<string, string>()) with
            {
                Mode = NavigationViewMode.Top,
                KindOf = static s =>
                    s.StartsWith("line", StringComparison.Ordinal) ? NavigationItemKind.Separator
                    : s.StartsWith("head", StringComparison.Ordinal) ? NavigationItemKind.Header
                    : NavigationItemKind.Item,
                FooterItems = scene.Footer,
                MoreIcon = () => scene._more = Box().Width(40).Height(40),
            };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    watch?.Invoke();
                    scene.Before = Box().Width(50).Height(20).Focusable();
                    Element view = NavigationView(
                        scene.Roots,
                        static s => s,
                        s => scene.Children[s],
                        scene.Children.ContainsKey,
                        scene.Selected,
                        scene.MakeItem,
                        scene.MakeContent,
                        options
                    );
                    scene._host = Box(view).Width(width).Height(500);
                    return Column(scene.Before, scene._host);
                },
                new HeadlessOptions { Width = 1200, Height = 600 }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public void Resize(float width)
        {
            UiTree tree = App.Tree;
            LayoutStyle style = tree.Nodes.GetRef(_host.Node).Layout.Style;
            tree.SetStyle(_host.Node, style with { Width = Length.Px(width) });
            _ = App.PumpAndSettle();
        }

        // The live entry of a key made last: a menu's or a flyout's over the band's.
        public Element Item(string key) => _items.Last(i => i.Key == key && App.Tree.Nodes.IsAlive(i.Node.Node)).Node;

        public NavigationItemLook<string> Look(string key) => _items.Last(i => i.Key == key && App.Tree.Nodes.IsAlive(i.Node.Node)).Look;

        public Element Content(string key) => _contents.Last(c => c.Key == key).Node;

        public void Click(string key)
        {
            App.Pointer.Click(Item(key));
            _ = App.PumpAndSettle();
        }

        public void PressMore()
        {
            App.Pointer.Click(_more);
            _ = App.PumpAndSettle();
        }

        public int Dialogs() => App.FindByRole(SemanticsRole.Dialog).Count;

        // The entries shown in the band, in their order, and "+more" while the "More" button is shown.
        public string ShownText()
        {
            IEnumerable<string> shown = _items.Where(i => IsLive(i.Node) && !InPopup(i.Node) && IsShown(i.Node)).Select(i => i.Key);
            return string.Join(' ', IsShown(_more) ? shown.Append("+more") : shown);
        }

        // The entries made in the open menu, from its top.
        public string MenuText() =>
            string.Join(
                ' ',
                _items.Where(i => IsLive(i.Node) && InPopup(i.Node)).OrderBy(i => App.Frames.WindowBox(i.Node.Node).Y).Select(i => i.Key)
            );

        // The key of the focused node after each key: "before" for the box above the view, "more" for the "More" button.
        public string[] Keys(params (Key Key, KeyModifiers Modifiers)[] keys)
        {
            var seen = new List<string>();
            foreach ((Key key, KeyModifiers modifiers) in keys)
            {
                _ = App.Keyboard.Press(key, modifiers);
                _ = App.PumpAndSettle();
                seen.Add(Focused());
            }

            return keys.Length == 0 ? [Focused()] : [.. seen];
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private string Focused()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return focused == Before.Node ? "before"
                : App.Tree.Nodes.IsAlive(_more.Node) && App.Tree.Nodes.GetRef(_more.Node).Parent == focused ? "more"
                : _items.LastOrDefault(it => it.Node.Node == focused).Key ?? "other";
        }

        private bool IsLive(Element element) => App.Tree.Nodes.IsAlive(element.Node);

        // Whether a node lies in a popup's root rather than under the view's host.
        private bool InPopup(Element element) => !App.Tree.IsInSubtree(element.Node, _host.Node);

        private bool IsShown(Element element)
        {
            for (NodeHandle at = element.Node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.Tree.Nodes.GetRef(at).HidesSubtree)
                {
                    return false;
                }
            }

            return true;
        }

        private Element MakeItem(NavigationItemLook<string> look)
        {
            _mode ??= look.Mode;
            Element node = Box().Width(100).Height(40);
            _items.Add((look.Item.Get(), node, look));
            return node;
        }

        private Element MakeContent(IReadOnlySignal<string> item)
        {
            Element node = Box().Width(10).Height(10);
            _contents.Add((item.Get(), node));
            return node;
        }
    }
}
