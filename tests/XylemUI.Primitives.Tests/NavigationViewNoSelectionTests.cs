using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The content of a navigation view with no item selected (Issue #1976, design §13.1, "NavigationView", "何も選ばない時の中身"; the
// design is PR #1977). Unless a test says otherwise, the view is in the left form at 1,100 × 500, in a window of 1,200 × 600, below a
// focusable box of 50 × 20; the main list holds home, docs (with d1, closed), and music, and the foot's list settings. Each item is a
// box of 200 × 40, and each item's content a box of 300 × 200. The content for no selection is a scroll view of 300 × 200 over a box
// 400 high, with an effect that reads the app's signal Query and counts its runs.
public sealed class NavigationViewNoSelectionTests
{
    /// <summary>
    /// The content for no selection is made the first time the selection is null, and at once when it is null from the start; it
    /// is made again neither when the selection goes back to null nor ever while the selection never is null.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three views: home selected; nothing selected; home selected.
    ///
    /// Steps:
    /// - First view: read the count of makes; write null and read it, with whether the content shows; select home and read whether
    ///   it shows; write null and read the count, whether it shows, and whether its node is the one made first.
    /// - Second view: read the count and whether it shows.
    /// - Third view: select docs, then music, and read the count.
    ///
    /// Expected:
    /// - 0; 1, shown; hidden; 1, shown, the same node. 1, shown. 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoSelectionContent_IsMadeTheFirstTimeTheSelectionIsNull_AndOnlyThen()
    {
        var seen = new List<string>();
        await using (Scene scene = await Scene.StartAsync(select: "home"))
        {
            seen.Add($"{scene.NoneMade}");
            scene.Select(null);
            Element first = scene.None;
            seen.Add($"{scene.NoneMade} {scene.IsShown(scene.None)}");
            scene.Select("home");
            seen.Add($"{scene.IsShown(scene.None)}");
            scene.Select(null);
            seen.Add($"{scene.NoneMade} {scene.IsShown(scene.None)} {scene.None.Node == first.Node && scene.IsLive(first)}");
        }

        await using (Scene scene = await Scene.StartAsync())
        {
            seen.Add($"{scene.NoneMade} {scene.IsShown(scene.None)}");
        }

        await using (Scene scene = await Scene.StartAsync(select: "home"))
        {
            scene.Select("docs");
            scene.Select("music");
            seen.Add($"{scene.NoneMade}");
        }

        Assert.Equal(["0", "1 True", "False", "1 True True", "1 True", "0"], seen);
    }

    /// <summary>
    /// A change of the items never takes the content for no selection out: neither while it shows nor while an item is selected,
    /// whose key the change keeps.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with nothing selected.
    ///
    /// Steps:
    /// - Set the main list to home, music, and video; read the count of makes, whether the content is the node made first and is
    ///   live, and whether it shows. Select home; set the main list to home and photos; write null; read the same.
    ///
    /// Expected:
    /// - 1, the same live node, shown; 1, the same live node, shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoSelectionContent_ItemsChange_KeepTheContent()
    {
        await using Scene scene = await Scene.StartAsync();
        Element first = scene.Made();
        string Read() => $"{scene.NoneMade} {scene.None.Node == first.Node && scene.IsLive(first)} {scene.IsShown(scene.None)}";

        scene.Roots.Set(["home", "music", "video"]);
        _ = scene.App.PumpAndSettle();
        string shown = Read();
        scene.Select("home");
        scene.Roots.Set(["home", "photos"]);
        _ = scene.App.PumpAndSettle();
        scene.Select(null);

        Assert.Equal(["1 True True", "1 True True"], [shown, Read()]);
    }

    /// <summary>
    /// While an item is selected, the content for no selection is hidden and its scope paused: its effect does not run when the
    /// app's signal it reads changes. When the selection is null again, it shows, the effect runs the change it missed, and its
    /// scroll position is kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with nothing selected.
    ///
    /// Steps:
    /// - Scroll the content to 100 and pump. Select home; set Query to "x"; read the effect's runs and whether the content is shown.
    ///   Write null; read the runs, the last value the effect read, and the scroll position.
    ///
    /// Expected:
    /// - 1 run and hidden; 2 runs, "x", and (0, 100).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoSelectionContent_WhileAnItemIsSelected_IsPausedAndKeepsItsState()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Scroll.ScrollTo(new Vector2(0, 100));
        _ = scene.App.PumpAndSettle();

        scene.Select("home");
        scene.Query.Set("x");
        _ = scene.App.PumpAndSettle();
        (int Runs, bool Shown) hidden = (scene.QueryRuns, scene.IsShown(scene.None));
        scene.Select(null);

        Assert.Equal((1, false), hidden);
        Assert.Equal((2, "x", new Vector2(0, 100)), (scene.QueryRuns, scene.QueryRead, scene.Scroll.Offset.Get()));
    }

    /// <summary>
    /// While the content for no selection shows, no item shows the selection: none is selected, none shows the selection of a child,
    /// and assistive technology reads none as selected or as the current page. The content's place takes no role, and Tab stops at
    /// the first item of each list, after the pane's button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with d1 selected and docs closed, so that docs shows the selection.
    ///
    /// Steps:
    /// - Read the items whose look is selected or shows the selection, and the list items read as selected or as the current page.
    ///   Write null and read the same, and whether the accessibility tree holds the panel the content lies in. Focus the box above the
    ///   view and press Tab three times, reading the focused node after each.
    ///
    /// Expected:
    /// - d1 (made in the closed list), docs, and docs; then no item, no list item, and not held; the pane's button, home, then settings.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoSelection_NoItemShowsTheSelection()
    {
        await using Scene scene = await Scene.StartAsync(select: "d1");
        string before = scene.MarkText();
        scene.Select(null);
        string after = scene.MarkText();
        Element panel = new(scene.App.Tree, scene.PanelOf(scene.Made()));
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("d1 / docs / docs", before);
        Assert.Equal(" /  / ", after);
        _ = Assert.Throws<InvalidOperationException>(() => scene.App.AccessibilityOf(panel));
        Assert.Equal(["button", "home", "settings"], scene.Keys(Key.Tab, Key.Tab, Key.Tab));
    }

    /// <summary>
    /// Without <see cref="NavigationViewOptions{T, TKey}.NoSelectionContent"/>, the view shows nothing with no selection, as before:
    /// the stack holds only the item's content made before, hidden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with no content for no selection, home selected.
    ///
    /// Steps:
    /// - Write null. Read the contents shown and the number of panels in the stack.
    ///
    /// Expected:
    /// - None shown; one panel, home's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoSelectionContent_Null_ShowsNothing()
    {
        await using Scene scene = await Scene.StartAsync(select: "home", none: false);
        NodeHandle panel = scene.App.Tree.Nodes.GetRef(scene.Content("home").Node).Parent;
        NodeHandle stack = scene.App.Tree.Nodes.GetRef(panel).Parent;

        scene.Select(null);

        Assert.Equal(string.Empty, scene.ShownContent());
        Assert.Equal([panel], scene.ChildrenOf(stack));
    }

    /// <summary>
    /// Back navigation is the app writing a key: writing the item's key again shows the item's kept content and its mark, and
    /// writing null again shows the kept content for no selection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with home selected.
    ///
    /// Steps:
    /// - Write null, then home, and read the content shown, the count of home's makes, and the marks. Write null and read the
    ///   content shown and the count of makes of the content for no selection.
    ///
    /// Expected:
    /// - home, 1, and home selected and read as selected and the current page; none, 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Back_WritingAKeyAgain_ShowsTheKeptContents()
    {
        await using Scene scene = await Scene.StartAsync(select: "home");
        scene.Select(null);
        scene.Select("home");
        string back = $"{scene.ShownContent()} {scene.ContentMade["home"]} {scene.MarkText()}";
        scene.Select(null);

        Assert.Equal("home 1 home /  / home", back);
        Assert.Equal(("none", 1), (scene.ShownContent(), scene.NoneMade));
    }

    /// <summary>
    /// With the stack's motion, the change between an item's content and the content for no selection moves as a change between
    /// two items' contents does: the one shown leaves, the other waits out of the layout and enters when it has left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with home selected and a linear fade of 100 ms.
    ///
    /// Steps:
    /// - Write null; 3 frames of 1/60 s; read home's presence, and the presence of the content for no selection, whether it is out of
    ///   the layout, and whether it is hidden. Settle; read its presence and whether home is hidden. Select home; 3 frames; read the
    ///   presence of the content for no selection. Settle; read whether it is hidden.
    ///
    /// Expected:
    /// - home half out; the content at 0, out of the layout, not hidden. 1, home hidden. Half out. Hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Switch_WithMotion_MovesAsBetweenItems()
    {
        await using Scene scene = await Scene.StartAsync(
            select: "home",
            stack: new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
        );
        Element home = scene.Content("home");

        scene.Selected.Set(null);
        scene.Frames(3);
        float homeLeaving = scene.PresenceOf(home);
        NodeHandle panel = scene.PanelOf(scene.Made());
        (float, Position, bool) waiting = (
            scene.PresenceOf(scene.None),
            scene.App.Tree.Nodes.GetRef(panel).Layout.Style.Position,
            scene.IsHidden(panel)
        );
        _ = scene.App.PumpAndSettle();
        (float, bool) entered = (scene.PresenceOf(scene.None), scene.IsHidden(scene.PanelOf(home)));
        scene.Selected.Set("home");
        scene.Frames(3);
        float noneLeaving = scene.PresenceOf(scene.None);
        _ = scene.App.PumpAndSettle();

        Assert.InRange(homeLeaving, 0.3f, 0.7f);
        Assert.Equal((0f, Position.Absolute, false), waiting);
        Assert.Equal((1f, true), entered);
        Assert.InRange(noneLeaving, 0.3f, 0.7f);
        Assert.True(scene.IsHidden(panel));
    }

    /// <summary>
    /// The view does not move the focus into the content when the selection changes: when the Enter of the pane's search field
    /// writes null, the focus stays in the field while the content for no selection shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with home selected and a focusable search field whose Enter writes null.
    ///
    /// Steps:
    /// - Focus the field and press Enter. Read the selection, the content shown, and whether the field has the focus.
    ///
    /// Expected:
    /// - null, the content for no selection, and the field focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_StaysInTheSearchField_WhenItsEnterWritesNull()
    {
        Element field = default;
        Signal<string?>? selected = null;
        var options = new NavigationViewOptions<string, string>
        {
            PaneSearch = () =>
                field = Box()
                    .Width(200)
                    .Height(30)
                    .Focusable()
                    .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) =>
                    {
                        if (e.Key == Key.Enter)
                        {
                            selected!.Set(null);
                        }
                    }),
        };
        await using Scene scene = await Scene.StartAsync(select: "home", options: options);
        selected = scene.Selected;
        _ = scene.App.Focus(field);
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.Enter, KeyModifiers.None);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            ((string?)null, "none", true),
            (scene.Selected.Peek(), scene.ShownContent(), scene.App.Tree.MainWindow.Focus.Focused == field.Node)
        );
    }

    /// <summary>
    /// The content for no selection has no place in the tree's order of the swipe: a swipe neither leaves it for an item nor comes
    /// to it from an item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view with nothing selected, the stack swiping.
    ///
    /// Steps:
    /// - A fast drag to the left over the content, then one to the right, reading the selection after each. Select home; a drag to
    ///   the right, then one to the left, reading after each.
    ///
    /// Expected:
    /// - null, null; home, docs.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Swipe_NeitherLeavesNorReachesTheNoSelectionContent()
    {
        await using Scene scene = await Scene.StartAsync(stack: new StackOptions { Swipe = true });
        var seen = new List<string?>();

        scene.Fling(-10);
        seen.Add(scene.Selected.Peek());
        scene.Fling(10);
        seen.Add(scene.Selected.Peek());
        scene.Select("home");
        scene.Fling(10);
        seen.Add(scene.Selected.Peek());
        scene.Fling(-10);
        seen.Add(scene.Selected.Peek());

        Assert.Equal([null, null, "home", "docs"], seen);
    }

    /// <summary>
    /// The top form shows the content for no selection as the left form does, with no item marked, and its band keeps its first
    /// entry when it hides the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view in the top form with nothing selected.
    ///
    /// Steps:
    /// - Read the content shown and the count of makes. Select music, then write null; read the same and the marks. Set the width
    ///   150 and read whether home and music show in the band.
    ///
    /// Expected:
    /// - none, 1; none, 1, and no mark; home shown, music not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Top_ShowsTheNoSelectionContent_AndKeepsTheFirstEntry()
    {
        await using Scene scene = await Scene.StartAsync(
            options: new NavigationViewOptions<string, string> { Mode = NavigationViewMode.Top, MoreIcon = static () => Box().Width(40).Height(40) }
        );
        string first = $"{scene.ShownContent()} {scene.NoneMade}";
        scene.Select("music");
        scene.Select(null);
        string again = $"{scene.ShownContent()} {scene.NoneMade} {scene.MarkText()}";
        scene.Resize(150);

        Assert.Equal("none 1", first);
        Assert.Equal("none 1  /  / ", again);
        Assert.Equal((true, false), (scene.IsShown(scene.Item("home")), scene.IsShown(scene.Item("music"))));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly List<(string Key, Element Node, NavigationItemLook<string> Look)> _items = [];
        private readonly List<(string Key, Element Node)> _contents = [];
        private Element _host;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Roots { get; } = Signal.Create<IReadOnlyList<string>>(["home", "docs", "music"]);

        public Signal<string?> Selected { get; } = Signal.Create<string?>(null);

        public Signal<string> Query { get; } = Signal.Create(string.Empty);

        public ScrollState Scroll { get; } = new();

        public Dictionary<string, int> ContentMade { get; } = [];

        public int NoneMade { get; private set; }

        public int QueryRuns { get; private set; }

        public string QueryRead { get; private set; } = string.Empty;

        public Element None { get; private set; }

        public Element Before { get; private set; }

        public static async Task<Scene> StartAsync(
            string? select = null,
            bool none = true,
            StackOptions? stack = null,
            NavigationViewOptions<string, string>? options = null
        )
        {
            var scene = new Scene();
            scene.Selected.Set(select);
            options ??= new NavigationViewOptions<string, string>();
            options = options with
            {
                Mode = options.Mode == NavigationViewMode.Auto ? NavigationViewMode.Left : options.Mode,
                FooterItems = Signal.Create<IReadOnlyList<string>>(["settings"]),
                NoSelectionContent = none ? scene.MakeNone : null,
            };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    scene.Before = Box().Width(50).Height(20).Focusable();
                    Element view = NavigationView(
                        scene.Roots,
                        static s => s,
                        static s => Signal.Create<IReadOnlyList<string>>(s == "docs" ? ["d1"] : []),
                        static s => s == "docs",
                        scene.Selected,
                        scene.MakeItem,
                        scene.MakeContent,
                        options,
                        stack
                    );
                    scene._host = Box(view).Width(1100).Height(500);
                    return Column(scene.Before, scene._host);
                },
                new HeadlessOptions { Width = 1200, Height = 600 }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public void Select(string? key)
        {
            Selected.Set(key);
            _ = App.PumpAndSettle();
        }

        public void Resize(float width)
        {
            UiTree tree = App.Tree;
            LayoutStyle style = tree.Nodes.GetRef(_host.Node).Layout.Style;
            tree.SetStyle(_host.Node, style with { Width = Length.Px(width) });
            _ = App.PumpAndSettle();
        }

        public void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                App.Pump(TimeSpan.FromSeconds(1.0 / 60));
            }
        }

        // The live item of a key made last.
        public Element Item(string key) => _items.Last(i => i.Key == key && IsLive(i.Node)).Node;

        public Element Content(string key) => _contents.Last(c => c.Key == key).Node;

        // The keys of the contents shown, "none" for the content for no selection.
        public string ShownContent()
        {
            IEnumerable<string> shown = _contents.Where(c => IsLive(c.Node) && IsShown(c.Node)).Select(c => c.Key);
            return string.Join(' ', IsLive(None) && IsShown(None) ? shown.Append("none") : shown);
        }

        // The live items whose look is selected, those whose look shows the selection of a child, and the list items and the top
        // form's tabs read as the current page or as selected.
        public string MarkText()
        {
            IEnumerable<(string Key, Element Node, NavigationItemLook<string> Look)> live = _items.Where(i => IsLive(i.Node));
            IEnumerable<string> selected = live.Where(i => i.Look.IsSelected.Get()).Select(i => i.Key).Distinct();
            IEnumerable<string> child = live.Where(i => i.Look.IsChildSelected.Get()).Select(i => i.Key).Distinct();
            IEnumerable<string> read = App.FindByRole(SemanticsRole.ListItem)
                .Concat(App.FindByRole(SemanticsRole.Tab))
                .Where(e =>
                {
                    AccessibilityNodeInfo info = App.AccessibilityOf(e);
                    return info.Current == SemanticsCurrent.Page || info.States.HasFlag(SemanticsStates.Selected);
                })
                .Select(e => _items.Last(i => i.Node.Node == e.Node).Key);
            return $"{string.Join(' ', selected)} / {string.Join(' ', child)} / {string.Join(' ', read)}";
        }

        // The key of the focused item after each key: "button" for the pane's button.
        public string[] Keys(params Key[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i], KeyModifiers.None);
                _ = App.PumpAndSettle();
                NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
                seen[i] = App.FindByRole(SemanticsRole.Button, "Navigation menu").Any(b => b.Node == focused)
                    ? "button"
                    : _items.LastOrDefault(it => it.Node.Node == focused).Key ?? "other";
            }

            return seen;
        }

        // The content for no selection, which the test needs made.
        public Element Made()
        {
            Assert.True(IsLive(None), "The content for no selection was not made.");
            return None;
        }

        public NodeHandle PanelOf(Element content) => App.Tree.Nodes.GetRef(content.Node).Parent;

        public float PresenceOf(Element content) => App.Tree.Nodes.GetRef(PanelOf(content)).Visual?.Presence ?? 1;

        public bool IsHidden(NodeHandle node) => App.Tree.Nodes.GetRef(node).Layout.Style.Hidden;

        public NodeHandle[] ChildrenOf(NodeHandle node)
        {
            var children = new List<NodeHandle>();
            for (NodeHandle at = App.Tree.Nodes.GetRef(node).FirstChild; !at.IsNone; at = App.Tree.Nodes.GetRef(at).NextSibling)
            {
                children.Add(at);
            }

            return [.. children];
        }

        // A fast drag of a touch across the content shown, as StackSwipeTests' NavigationView_SwipesThroughTheTreeDepthFirst makes.
        public void Fling(int step)
        {
            Element shown = Selected.Peek() is { } key ? Content(key) : Made();
            Rect box = App.Frames.WindowBox(shown.Node);
            int x = (int)box.X + (step < 0 ? 250 : 50);
            int y = (int)box.Y + 100;
            App.Time.Advance(TimeSpan.FromSeconds(1));
            Touch(PointerInputKind.Down, x, y);
            for (int i = 0; i < 8; i++)
            {
                App.Time.Advance(TimeSpan.FromMilliseconds(5));
                x += step;
                Touch(PointerInputKind.Move, x, y);
            }

            Touch(PointerInputKind.Up, x, y);
            _ = App.PumpAndSettle();
        }

        public bool IsLive(Element element) => !element.Node.IsNone && App.Tree.Nodes.IsAlive(element.Node);

        // Whether a node is live and no node up to the root hides it.
        public bool IsShown(Element element)
        {
            if (!IsLive(element))
            {
                return false;
            }

            for (NodeHandle at = element.Node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.Tree.Nodes.GetRef(at).HidesSubtree)
                {
                    return false;
                }
            }

            return true;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private void Touch(PointerInputKind kind, int x, int y)
        {
            bool contact = kind is PointerInputKind.Down or PointerInputKind.Move;
            App.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                    contact ? PointerButtons.Left : PointerButtons.None,
                    KeyModifiers.None,
                    kind is PointerInputKind.Down or PointerInputKind.Up ? 1 : 0,
                    App.Time.Elapsed,
                    PointerType.Touch,
                    PointerId: 1,
                    IsPrimary: true,
                    Pressure: contact ? 0.5f : 0
                )
            );
        }

        private Element MakeItem(NavigationItemLook<string> look)
        {
            Element node = Box().Width(200).Height(40);
            _items.Add((look.Item.Get(), node, look));
            return node;
        }

        private Element MakeContent(IReadOnlySignal<string> item)
        {
            string key = item.Get();
            ContentMade[key] = ContentMade.GetValueOrDefault(key) + 1;
            Element node = Box().Width(300).Height(200);
            _contents.Add((key, node));
            return node;
        }

        private Element MakeNone()
        {
            NoneMade++;
            _ = Effect.Create(() =>
            {
                QueryRead = Query.Get();
                QueryRuns++;
            });
            None = ScrollView(Box().Width(300).Height(400), Scroll).Width(300).Height(200);
            return None;
        }
    }
}
