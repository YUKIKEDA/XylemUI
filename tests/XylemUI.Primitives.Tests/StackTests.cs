using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The stack (row B3, design §13.1, "The container group", "Stack") in a headless window: a child made once and kept, the child
// hidden and its scope paused, the content an outer scope owns, the stack's size, a key no item has, the motion, a child that
// throws, and the arguments. Child "a" is a box of 40 × 20, "b" of 80 × 60, and "c" of 60 × 40; each child's content counts the
// runs of an effect that reads a signal of the scene.
public sealed class StackTests
{
    private static readonly string[] Abc = ["a", "b", "c"];

    /// <summary>
    /// A child is made the first time its key is selected and kept after: the stack shows the selected child alone, hides the
    /// others, and takes the size of the child it shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected.
    ///
    /// Steps:
    /// - Read the stack's size. Select "b", "a", "b", "c", "a"; read the children made, the hidden ones, and the stack's size after
    ///   "b" and at the end.
    ///
    /// Expected:
    /// - 40 × 20; each child made once; "b" and "c" hidden at the end; 80 × 60 with "b", 40 × 20 at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Child_IsMadeOnce_AndKept_HiddenWhileAnotherShows()
    {
        await using Scene scene = await Scene.StartAsync("a");
        Size first = scene.Size();
        var sizes = new List<Size>();

        foreach (string k in (string[])["b", "a", "b", "c", "a"])
        {
            scene.Selected.Set(k);
            _ = scene.App.PumpAndSettle();
            sizes.Add(scene.Size());
        }

        Assert.Equal(new Size(40, 20), first);
        Assert.Equal([new Size(80, 60), new Size(40, 20), new Size(80, 60), new Size(60, 40), new Size(40, 20)], sizes);
        Assert.Equal("a1 b1 c1", scene.Made());
        Assert.Equal("bc", string.Concat(Abc.Where(k => scene.IsHidden(scene.PanelOf(k)))));
    }

    /// <summary>
    /// The scope a hidden child was made in is paused: its effects do not run while another child shows, and run once when it shows
    /// again (design §13.1, "Stack"; the owner's decision in Issue #1089).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected; each content's effect ran once.
    ///
    /// Steps:
    /// - Select "b"; set the signal the effects read; read the runs. Select "a"; read the runs.
    ///
    /// Expected:
    /// - a1 b2 while "b" shows; a2 b2 once "a" shows again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HiddenChild_ItsOwnScopeIsPaused()
    {
        await using Scene scene = await Scene.StartAsync("a");

        scene.Selected.Set("b");
        _ = scene.App.PumpAndSettle();
        scene.Tick.Set(1);
        _ = scene.App.PumpAndSettle();
        string hidden = scene.Runs("a", "b");
        scene.Selected.Set("a");
        _ = scene.App.PumpAndSettle();
        string shown = scene.Runs("a", "b");

        Assert.Equal(("a1 b2", "a2 b2"), (hidden, shown));
    }

    /// <summary>
    /// Content an outer scope owns is only hidden with its child, not paused, and when its key leaves the items it is taken out of
    /// the tree alive; the stack's own content is freed (design §13.1, "Stack"; the owner's decision in Issue #1089).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" and "o", "o" selected: "o" is a box made by the root function, with an effect of the root's scope that counts
    ///   its runs; "a" is made by the stack.
    ///
    /// Steps:
    /// - Select "a"; set the signal; read the outer box's runs and whether its panel is hidden. Remove "o", then "a", from the items;
    ///   set the signal; read whether each box is alive, the outer box's parent, and the runs.
    ///
    /// Expected:
    /// - The outer effect ran while hidden (2), its panel hidden. After the removals: the outer box alive with no parent and its effect
    ///   at 3; "a"'s box freed and its effect not run again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OuterContent_IsNotPaused_AndLeavesAlive()
    {
        var items = Signal.Create<IReadOnlyList<string>>(["a", "o"]);
        var selected = Signal.Create("o");
        var tick = Signal.Create(0);
        int outerRuns = 0;
        int ownRuns = 0;
        Element outer = default;
        Element own = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            outer = Box().Width(30).Height(30);
            _ = Effect.Create(() =>
            {
                _ = tick.Get();
                outerRuns++;
            });
            return Stack(
                items,
                s => s,
                selected,
                item =>
                {
                    if (item.Get() == "o")
                    {
                        return outer;
                    }

                    _ = Effect.Create(() =>
                    {
                        _ = tick.Get();
                        ownRuns++;
                    });
                    return own = Box().Width(40).Height(20);
                }
            );
        });
        _ = app.PumpAndSettle();
        Element PanelOf(Element content) => new(app.Tree, app.Tree.Nodes.GetRef(content.Node).Parent);

        selected.Set("a");
        _ = app.PumpAndSettle();
        tick.Set(1);
        _ = app.PumpAndSettle();
        (int Runs, bool Hidden) whileHidden = (outerRuns, app.Tree.Nodes.GetRef(PanelOf(outer).Node).Layout.Style.Hidden);
        items.Set(["a"]);
        _ = app.PumpAndSettle();
        items.Set([]);
        _ = app.PumpAndSettle();
        tick.Set(2);
        _ = app.PumpAndSettle();

        Assert.Equal((2, true), whileHidden);
        Assert.True(app.Tree.Nodes.IsAlive(outer.Node));
        Assert.True(app.Tree.Nodes.GetRef(outer.Node).Parent.IsNone);
        Assert.Equal(3, outerRuns);
        Assert.False(app.Tree.Nodes.IsAlive(own.Node));
        Assert.Equal(2, ownRuns);
    }

    /// <summary>
    /// A selected key that no item has shows nothing; the child shown whose key leaves the items is freed, and nothing shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected.
    ///
    /// Steps:
    /// - Select "zz"; read the hidden panels and the stack's size. Select "b"; remove "b" from the items; read whether "b"'s box is
    ///   alive, the hidden panels, and the size.
    ///
    /// Expected:
    /// - "a" hidden, 0 × 0. "b"'s box freed; "a" hidden; 0 × 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MissingKey_ShowsNothing()
    {
        await using Scene scene = await Scene.StartAsync("a");

        scene.Selected.Set("zz");
        _ = scene.App.PumpAndSettle();
        (bool, Size) missing = (scene.IsHidden(scene.PanelOf("a")), scene.Size());
        scene.Selected.Set("b");
        _ = scene.App.PumpAndSettle();
        Element b = scene.Contents["b"];
        scene.Items.Set(["a", "c"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, new Size(0, 0)), missing);
        Assert.False(scene.App.Tree.Nodes.IsAlive(b.Node));
        Assert.Equal((true, new Size(0, 0)), (scene.IsHidden(scene.PanelOf("a")), scene.Size()));
    }

    /// <summary>
    /// The stack has no role of its own: neither it nor a panel is in the accessibility tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected.
    ///
    /// Steps:
    /// - Read the accessibility of the stack and of "a"'s panel.
    ///
    /// Expected:
    /// - Both are not in the accessibility tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stack_HasNoRole()
    {
        await using Scene scene = await Scene.StartAsync("a");

        _ = Assert.Throws<InvalidOperationException>(() => scene.App.AccessibilityOf(scene.Root));
        _ = Assert.Throws<InvalidOperationException>(() => scene.App.AccessibilityOf(scene.PanelOf("a")));
    }

    /// <summary>
    /// With a motion, the child shown leaves first and the next one enters after it. The next one is made at once and waits wholly
    /// out while the other leaves (Issue #1428); a key selected meanwhile hides the child waiting as a child shown is hidden, and a
    /// key that comes back while its child leaves brings it in again from where it is. The first child shows at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected, a linear fade of 100 ms.
    ///
    /// Steps:
    /// - Read "a"'s presence. Select "b"; 3 frames of 1/60 s; read "a"'s and "b"'s presences and whether "b" is hidden. Settle;
    ///   read "b"'s presence and whether "a" is hidden. Select "c"; 3 frames; select "b"; 3 frames; read whether "c" is hidden.
    ///   Settle; read "b"'s presence and whether "c" is hidden.
    ///
    /// Expected:
    /// - 1. "a" half out, "b" made at 0 and not hidden. "b" at 1, "a" hidden. "c" hidden while "b" leaves again and comes back;
    ///   "b" at 1, "c" hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Motion_LeavesThenEnters()
    {
        await using Scene scene = await Scene.StartAsync(
            "a",
            new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
        );
        float start = scene.PresenceOf("a");

        scene.Selected.Set("b");
        scene.Frames(3);
        (float A, float B, bool BHidden) leaving = (scene.PresenceOf("a"), scene.PresenceOf("b"), scene.IsHidden(scene.PanelOf("b")));
        _ = scene.App.PumpAndSettle();
        (float B, bool AHidden) entered = (scene.PresenceOf("b"), scene.IsHidden(scene.PanelOf("a")));
        scene.Selected.Set("c");
        scene.Frames(3);
        scene.Selected.Set("b");
        scene.Frames(3);
        bool cHiddenWhileBack = scene.IsHidden(scene.PanelOf("c"));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1f, start);
        Assert.InRange(leaving.A, 0.3f, 0.7f);
        Assert.Equal((0f, false), (leaving.B, leaving.BHidden));
        Assert.Equal((1f, true), entered);
        Assert.True(cHiddenWhileBack);
        Assert.Equal((1f, true), (scene.PresenceOf("b"), scene.IsHidden(scene.PanelOf("c"))));
    }

    /// <summary>
    /// While a child leaves, the stack keeps its size, the child waiting is out of the layout at the stack's top, and the child that
    /// leaves takes neither the pointer nor the focus and is out of the accessibility tree; when it has left, the stack takes the
    /// size of the next child, which is in the layout, and the one that left gives back what it had (Issue #1428).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected, a linear fade of 100 ms.
    ///
    /// Steps:
    /// - Select "b"; 3 frames of 1/60 s; read the stack's size, "b"'s place and whether it is placed out of the layout, and whether
    ///   "a"'s panel is inert and left out of the accessibility tree. Settle; read the same.
    ///
    /// Expected:
    /// - 40 × 20; "b" over the stack (40 × 20), out of the layout; "a" inert and left out. 80 × 60; "b" in the layout; "a" neither.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Motion_NextChildWaits_OutOfTheLayout_WhileTheOtherLeaves()
    {
        await using Scene scene = await Scene.StartAsync(
            "a",
            new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
        );
        UiTree tree = scene.App.Tree;
        NodeHandle a = scene.PanelOf("a").Node;

        scene.Selected.Set("b");
        scene.Frames(3);
        NodeHandle b = scene.PanelOf("b").Node;
        var during = (
            scene.Size(),
            tree.Nodes.GetRef(b).Layout.Rect,
            tree.Nodes.GetRef(b).Layout.Style.Position,
            tree.Nodes.GetRef(a).IsInert,
            tree.IsAccessibilityExcluded(a)
        );
        _ = scene.App.PumpAndSettle();
        var after = (scene.Size(), tree.Nodes.GetRef(b).Layout.Style.Position, tree.Nodes.GetRef(a).IsInert, tree.IsAccessibilityExcluded(a));

        Assert.Equal((new Size(40, 20), new Rect(0, 0, 40, 20), Position.Absolute, true, true), during);
        Assert.Equal((new Size(80, 60), Position.Relative, false, false), after);
    }

    /// <summary>
    /// The child shown fills the stack's height where the stack has one, so that a list in it scrolls; a child that waits is as tall;
    /// where the stack has no height, it is as tall as the child (design §13.1, "Stack"; the owner's decision in Issue #2003).
    /// </summary>
    /// <param name="height">The height of the column the stack fills; 0 for none.</param>
    /// <param name="expected">The height of the list shown, and that of the one waiting.</param>
    /// <param name="scrolls">How far the list scrolls.</param>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 wide, 300 high or as tall as its content, with a stack that grows in it. Two children, each a list of 100
    ///   rows of 20 with no size of its own; a fade of 100 ms.
    ///
    /// Steps:
    /// - Read the first list's size and how far it scrolls. Select the second; 3 frames of 1/60 s; read the waiting list's size.
    ///   Settle; read the second list's size.
    ///
    /// Expected:
    /// - 100 x 300 at each step, scrolling 1,700, in the column of 300. 100 x 2,000, scrolling 0, in the other.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(300, 300, 1_700)]
    [InlineData(0, 2_000, 0)]
    public async Task Child_FillsTheStacksHeight_WhereItHasOne(float height, float expected, float scrolls)
    {
        Signal<string> selected = Signal.Create("a");
        var lists = new Dictionary<string, Element>();
        IReadOnlySignal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element column = Column(
                    Stack(
                            Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                            static s => s,
                            selected,
                            item =>
                                lists[item.Get()] = ListBox(
                                    rows,
                                    static i => i,
                                    new SelectionModel<int>(SelectionMode.Single),
                                    static _ => Box().Height(20)
                                ),
                            new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
                        )
                        .FlexGrow(1)
                        .MinHeight(0)
                )
                .Width(100);
            return Row(height > 0 ? column.Height(height) : column).AlignItems(AlignItems.Start);
        });
        _ = app.PumpAndSettle();
        Size SizeOf(string key) => app.Tree.GetRect(lists[key].Node) is var rect ? new Size(rect.Width, rect.Height) : default;
        (Size first, float max) = (SizeOf("a"), app.Tree.ScrollStateOf(lists["a"].Node)!.MaxOffset.Get().Y);

        selected.Set("b");
        app.Pump(TimeSpan.FromSeconds(3.0 / 60));
        app.Pump(TimeSpan.FromSeconds(1.0 / 60));
        Size waiting = SizeOf("b");
        _ = app.PumpAndSettle();

        var full = new Size(100, expected);
        Assert.Equal((full, scrolls, full, full), (first, max, waiting, SizeOf("b")));
    }

    /// <summary>
    /// When the key of the child that leaves goes out of the items, the child is freed at once, its motion stopped, and the child of
    /// the key selected enters from nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected, a linear fade of 100 ms.
    ///
    /// Steps:
    /// - Select "b"; 3 frames of 1/60 s; remove "a" from the items; 1 frame; read whether "a"'s box is alive. 1 frame, while "a"
    ///   would still be leaving; read "b"'s presence (-1 when "b" is not made). Settle; read "b"'s presence and the reports.
    ///
    /// Expected:
    /// - "a"'s box freed; "b" made and partly in; "b" at 1, and no report.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Motion_KeyOfTheLeavingChildLeaves_TheNextEnters()
    {
        await using Scene scene = await Scene.StartAsync(
            "a",
            new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) }
        );
        Element a = scene.Contents["a"];

        scene.Selected.Set("b");
        scene.Frames(3);
        scene.Items.Set(["b", "c"]);
        scene.Frames(1);
        bool alive = scene.App.Tree.Nodes.IsAlive(a.Node);
        scene.Frames(1);
        float entering = scene.Contents.ContainsKey("b") ? scene.PresenceOf("b") : -1;
        _ = scene.App.PumpAndSettle();

        Assert.False(alive);
        Assert.InRange(entering, 0.05f, 0.95f);
        Assert.Equal(1f, scene.PresenceOf("b"));
        Assert.Empty(scene.App.TakeExceptions());
    }

    /// <summary>
    /// With less motion, a motion's change of child is at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected, a fade of 100 ms, the window with less motion.
    ///
    /// Steps:
    /// - Select "b"; one frame; read.
    ///
    /// Expected:
    /// - "b" at 1, "a" hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Motion_IsAtOnce_WithLessMotion()
    {
        await using Scene scene = await Scene.StartAsync(
            "a",
            new StackOptions { Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100), Curve.Linear) },
            new HeadlessOptions { ReduceMotion = true }
        );

        scene.Selected.Set("b");
        scene.Frames(1);

        Assert.Equal((1f, true), (scene.PresenceOf("b"), scene.IsHidden(scene.PanelOf("a"))));
    }

    /// <summary>
    /// A child whose function throws is reported, and the error node stands in for it; the other children go on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Children "a" to "c", "a" selected; "b"'s function throws.
    ///
    /// Steps:
    /// - Select "b"; take the reports; read the panel's child. Select "c"; read the stack's size.
    ///
    /// Expected:
    /// - One report with the source Build; a node in "b"'s panel; 60 × 40.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Child_ThatThrows_IsReported()
    {
        await using Scene scene = await Scene.StartAsync("a", throwing: "b");

        scene.Selected.Set("b");
        _ = scene.App.PumpAndSettle();
        ErrorReport report = Assert.Single(scene.App.TakeExceptions());
        NodeHandle panel = scene.LastPanel();
        bool one =
            !scene.App.Tree.Nodes.GetRef(panel).FirstChild.IsNone
            && scene.App.Tree.Nodes.GetRef(panel).FirstChild == scene.App.Tree.Nodes.GetRef(panel).LastChild;
        scene.Selected.Set("c");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(ExceptionSource.Build, report.Source);
        Assert.True(one);
        Assert.Equal(new Size(60, 40), scene.Size());
    }

    /// <summary>
    /// The arguments are checked when the stack is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a stack with each argument null in turn.
    ///
    /// Expected:
    /// - ArgumentNullException naming items, key, selected, and content.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        var items = Signal.Create<IReadOnlyList<string>>(Abc);
        var selected = Signal.Create("a");
        var names = new List<string?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Exception?[] errors =
            [
                Record.Exception(() => Stack<string, string>(null!, s => s, selected, _ => Box())),
                Record.Exception(() => Stack<string, string>(items, null!, selected, _ => Box())),
                Record.Exception(() => Stack(items, s => s, null!, _ => Box())),
                Record.Exception(() => Stack(items, s => s, selected, null!)),
            ];
            names.AddRange(errors.Select(e => Assert.IsType<ArgumentNullException>(e).ParamName));
            return Box();
        });

        Assert.Equal(["items", "key", "selected", "content"], names);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, int> _made = [];
        private readonly Dictionary<string, int> _runs = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; } = Signal.Create<IReadOnlyList<string>>(Abc);

        public Signal<string> Selected { get; private set; } = null!;

        public Signal<int> Tick { get; } = Signal.Create(0);

        public Dictionary<string, Element> Contents { get; } = [];

        public Element Root { get; private set; }

        // The scene: the stack at the start of a column, so that it takes its child's size; the child of the key throwing throws.
        public static async Task<Scene> StartAsync(
            string selected,
            StackOptions? options = null,
            HeadlessOptions? headless = null,
            string? throwing = null
        )
        {
            var scene = new Scene { Selected = Signal.Create(selected) };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                    Column(
                            scene.Root = Stack(
                                scene.Items,
                                s => s,
                                scene.Selected,
                                item =>
                                {
                                    string k = item.Get();
                                    scene._made[k] = scene._made.GetValueOrDefault(k) + 1;
                                    if (k == throwing)
                                    {
                                        throw new InvalidOperationException("A child that throws.");
                                    }

                                    _ = Effect.Create(() =>
                                    {
                                        _ = scene.Tick.Get();
                                        scene._runs[k] = scene._runs.GetValueOrDefault(k) + 1;
                                    });
                                    (float width, float height) = k switch
                                    {
                                        "a" => (40f, 20f),
                                        "b" => (80f, 60f),
                                        _ => (60f, 40f),
                                    };
                                    return scene.Contents[k] = Box().Width(width).Height(height);
                                },
                                options
                            )
                        )
                        .AlignItems(AlignItems.Start),
                headless
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // A child's panel: the parent of its content.
        public Element PanelOf(string k) => new(App.Tree, App.Tree.Nodes.GetRef(Contents[k].Node).Parent);

        // The stack's last panel.
        public NodeHandle LastPanel() => App.Tree.Nodes.GetRef(Root.Node).LastChild;

        public bool IsHidden(Element element) => App.Tree.Nodes.GetRef(element.Node).Layout.Style.Hidden;

        public float PresenceOf(string k) => App.Tree.Nodes.GetRef(PanelOf(k).Node).Visual?.Presence ?? 1;

        public Size Size()
        {
            Rect rect = App.Tree.Nodes.GetRef(Root.Node).Layout.Rect;
            return new Size(rect.Width, rect.Height);
        }

        // The number of times each child was made, by key.
        public string Made() => string.Join(" ", _made.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}{p.Value}"));

        // The runs of the effects of the keys.
        public string Runs(params string[] keys) => string.Join(" ", keys.Select(k => $"{k}{_runs.GetValueOrDefault(k)}"));

        public void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                App.Pump(TimeSpan.FromSeconds(1.0 / 60));
            }
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
