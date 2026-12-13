using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The expander (row B3, design §13.1, "The container group", "Expander") in a headless window: the header's click and keys, the
// content made once and kept, hidden and paused once closed, the height factor's motion and less motion, the direction, the header's
// accessibility, a content that throws, and the arguments. The header is a box of 100 × 20, the content a box of 100 × 50 whose
// effect counts its runs of a signal of the scene.
public sealed class ExpanderTests
{
    private static readonly ExpandMotion Linear = new(TimeSpan.FromMilliseconds(100), Curve.Linear, TimeSpan.FromMilliseconds(100), Curve.Linear);

    /// <summary>
    /// A click on the header, Enter, and Space write the opposite of the signal, and the content opens and closes with it; Enter and
    /// Space with a modifier do nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed expander, its header focused.
    ///
    /// Steps:
    /// - Click the header; Enter; Space; Ctrl+Enter; Shift+Space; reading the signal and the expander's height after each.
    ///
    /// Expected:
    /// - Open at 70, closed at 20, open at 70, then open at 70 twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Header_ClickEnterAndSpace_Toggle()
    {
        await using Scene scene = await Scene.StartAsync(false);
        var seen = new List<string>();
        void Read() => seen.Add($"{scene.IsExpanded.Get()} {scene.Height()}");

        scene.App.Pointer.Click(scene.Header);
        _ = scene.App.PumpAndSettle();
        Read();
        _ = scene.App.Focus(scene.Button);
        (Key, KeyModifiers)[] presses =
        [
            (Key.Enter, KeyModifiers.None),
            (Key.Space, KeyModifiers.None),
            (Key.Enter, KeyModifiers.Control),
            (Key.Space, KeyModifiers.Shift),
        ];
        foreach ((Key key, KeyModifiers modifiers) in presses)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            Read();
        }

        Assert.Equal(["True 70", "False 20", "True 70", "True 70", "True 70"], seen);
    }

    /// <summary>
    /// The access key of an access text in the header opens and closes the expander, as a button's clicks it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; a closed expander whose header is "_Details".
    ///
    /// Steps:
    /// - Alt+D twice, reading the signal after each.
    ///
    /// Expected:
    /// - Open, then closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Header_AccessKey_Toggles()
    {
        var open = Signal.Create(false);
        Element start = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(start = Box().Width(50).Height(20).Focusable(), Expander(open, AccessText("_Details"), () => Box().Height(10)))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        _ = app.Keyboard.Press(Key.D, KeyModifiers.Alt);
        bool first = open.Get();
        _ = app.Keyboard.Press(Key.D, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), (first, open.Get()));
    }

    /// <summary>
    /// The content is made the first time it opens and kept after; once closed, its box is hidden and its scope paused, so that its
    /// effects run when it opens again (design §13.1, "Expander", "The closed content").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed expander.
    ///
    /// Steps:
    /// - Read whether the content is made and the clip box hidden. Open; close; set the signal the content's effect reads; read the
    ///   runs and whether the box is hidden. Open; read the runs and the makes.
    ///
    /// Expected:
    /// - Not made and hidden at first; 1 run and hidden while closed; 2 runs once open, made once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Content_IsMadeOnce_HiddenAndPausedOnceClosed()
    {
        await using Scene scene = await Scene.StartAsync(false);
        (int Made, bool Hidden) start = (scene.Made, scene.ClipHidden());

        scene.IsExpanded.Set(true);
        _ = scene.App.PumpAndSettle();
        scene.IsExpanded.Set(false);
        _ = scene.App.PumpAndSettle();
        scene.Tick.Set(1);
        _ = scene.App.PumpAndSettle();
        (int Runs, bool Hidden) closed = (scene.Runs, scene.ClipHidden());
        scene.IsExpanded.Set(true);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, true), start);
        Assert.Equal((1, true), closed);
        Assert.Equal((2, 1, false), (scene.Runs, scene.Made, scene.ClipHidden()));
    }

    /// <summary>
    /// A focused node in the content loses the focus when the content has closed, not while it closes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open expander whose content is focusable, a linear motion of 100 ms; the content focused.
    ///
    /// Steps:
    /// - Close; 3 frames of 1/60 s; read whether the content has the focus. Settle; read again.
    ///
    /// Expected:
    /// - Focused while closing; not once closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_InTheContent_IsLostOnceClosed()
    {
        await using Scene scene = await Scene.StartAsync(true, new ExpanderOptions { Motion = Linear }, focusableContent: true);
        _ = scene.App.Focus(scene.Content);

        scene.IsExpanded.Set(false);
        scene.Frames(3);
        bool closing = scene.App.Tree.Focus.Focused == scene.Content.Node;
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, false), (closing, scene.App.Tree.Focus.Focused == scene.Content.Node));
    }

    /// <summary>
    /// With a motion, the height factor of the clip box moves from 0 to 1 on the opening's duration and curve, and back on the
    /// closing's; the box shows while it moves, and a change in the middle turns back from where it is. The first state is at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open expander with a linear motion of 100 ms each way.
    ///
    /// Steps:
    /// - Read the factor. Close; 3 frames of 1/60 s; read the factor, whether the box is hidden, and the expander's height. Open;
    ///   3 frames; read the factor. Settle; read the factor and the height. Close; settle; read whether the box is hidden.
    ///
    /// Expected:
    /// - 1 at first; between 0.3 and 0.7 and shown, the height between 20 and 70, while closing; above the factor read while
    ///   closing, after turning back; 1 and 70 at the end; hidden once closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Motion_MovesTheHeightFactor_AndTurnsBack()
    {
        await using Scene scene = await Scene.StartAsync(true, new ExpanderOptions { Motion = Linear });
        float start = scene.Factor();

        scene.IsExpanded.Set(false);
        scene.Frames(3);
        (float Factor, bool Hidden, float Height) closing = (scene.Factor(), scene.ClipHidden(), scene.Height());
        scene.IsExpanded.Set(true);
        scene.Frames(3);
        float back = scene.Factor();
        _ = scene.App.PumpAndSettle();
        (float Factor, float Height) open = (scene.Factor(), scene.Height());
        scene.IsExpanded.Set(false);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1f, start);
        Assert.InRange(closing.Factor, 0.3f, 0.7f);
        Assert.False(closing.Hidden);
        Assert.InRange(closing.Height, 21f, 69f);
        Assert.True(back > closing.Factor);
        Assert.Equal((1f, 70f), open);
        Assert.True(scene.ClipHidden());
    }

    /// <summary>
    /// With less motion, the content opens and closes at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed expander with a motion of 100 ms, the window with less motion.
    ///
    /// Steps:
    /// - Open; one frame; read the factor. Close; one frame; read whether the box is hidden.
    ///
    /// Expected:
    /// - 1; hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Motion_IsAtOnce_WithLessMotion()
    {
        await using Scene scene = await Scene.StartAsync(false, new ExpanderOptions { Motion = Linear }, new HeadlessOptions { ReduceMotion = true });

        scene.IsExpanded.Set(true);
        scene.Frames(1);
        float open = scene.Factor();
        scene.IsExpanded.Set(false);
        scene.Frames(1);

        Assert.Equal((1f, true), (open, scene.ClipHidden()));
    }

    /// <summary>
    /// Opening up puts the content above the header; while it moves, the content stays at the clip box's top, which the header's
    /// top follows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed expander that opens up, with a linear motion of 100 ms.
    ///
    /// Steps:
    /// - Open; 3 frames of 1/60 s; read the tops of the content and the clip box, the clip box's bottom, and the header's top.
    ///   Settle; read the content's top and the header's top.
    ///
    /// Expected:
    /// - The clip box between 0 and 50 high, the content's top at its top, and the header's top at its bottom; at the end, the
    ///   content at 0 and the header at 50.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Up_OpensAboveTheHeader_FromTheClipBoxsTop()
    {
        await using Scene scene = await Scene.StartAsync(false, new ExpanderOptions { Direction = ExpandDirection.Up, Motion = Linear });

        scene.IsExpanded.Set(true);
        scene.Frames(3);
        Rect content = scene.Bounds(scene.Content);
        Rect clip = scene.Bounds(scene.Clip);
        Rect header = scene.Bounds(scene.Header);
        _ = scene.App.PumpAndSettle();

        Assert.True(clip.Height is > 0 and < 50);
        Assert.Equal(clip.Y, content.Y, 3);
        Assert.Equal(clip.Y + clip.Height, header.Y, 3);
        Assert.Equal((0f, 50f), (scene.Bounds(scene.Content).Y, scene.Bounds(scene.Header).Y));
    }

    /// <summary>
    /// The header is a disclosure with its open state; with a heading level, it is inside a heading of that level, and with none,
    /// in no heading (design §13.1, "a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed expander with a heading of level 3, and another with no level.
    ///
    /// Steps:
    /// - Read the first header's role and open state, and its parent's role and level; open it; read the open state. Read the second
    ///   header's parent's role.
    ///
    /// Expected:
    /// - Disclosure, closed; Heading of level 3; open; the second's parent is no heading.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Header_IsADisclosure_InAHeading()
    {
        var first = Signal.Create(false);
        var second = Signal.Create(false);
        Element one = default;
        Element two = default;
        Element oneRoot = default;
        Element twoRoot = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                oneRoot = Expander(first, one = Elements.Text("One"), () => Box().Height(10), new ExpanderOptions { HeadingLevel = 3 }),
                twoRoot = Expander(second, two = Elements.Text("Two"), () => Box().Height(10))
            )
        );
        _ = app.PumpAndSettle();
        var button = new Element(app.Tree, ParentOf(app, one.Node));
        var headingNode = new Element(app.Tree, ParentOf(app, button.Node));
        AccessibilityNodeInfo closed = app.AccessibilityOf(button);
        AccessibilityNodeInfo heading = app.AccessibilityOf(headingNode);
        first.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal((SemanticsRole.Disclosure, (bool?)false, "One"), (closed.Role, closed.IsExpanded, closed.Name));
        Assert.Equal((SemanticsRole.Heading, 3), (heading.Role, heading.Level));
        Assert.Equal(true, app.AccessibilityOf(button).IsExpanded);
        Assert.Equal(oneRoot.Node, ParentOf(app, headingNode.Node));
        Assert.Equal(twoRoot.Node, ParentOf(app, ParentOf(app, two.Node)));
    }

    /// <summary>
    /// A content whose function throws is reported, and the error node stands in for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed expander whose content's function throws.
    ///
    /// Steps:
    /// - Open; take the reports; read the clip box's content box's children.
    ///
    /// Expected:
    /// - One report with the source Build; one node in the content's box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Content_ThatThrows_IsReported()
    {
        var open = Signal.Create(false);
        Element root = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            root = Expander(open, Elements.Text("Header"), () => throw new InvalidOperationException("A content that throws."))
        );
        _ = app.PumpAndSettle();

        open.Set(true);
        _ = app.PumpAndSettle();
        ErrorReport report = Assert.Single(app.TakeExceptions());
        NodeHandle clip = app.Tree.Nodes.GetRef(root.Node).LastChild;
        NodeHandle panel = app.Tree.Nodes.GetRef(clip).FirstChild;

        Assert.Equal(ExceptionSource.Build, report.Source);
        Assert.False(app.Tree.Nodes.GetRef(panel).FirstChild.IsNone);
    }

    /// <summary>
    /// The arguments are checked when the expander is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make an expander with each reference argument null in turn, with a heading level of 0, and with a direction of 2.
    ///
    /// Expected:
    /// - ArgumentNullException naming isExpanded and content; ArgumentOutOfRangeException naming options twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        var open = Signal.Create(false);
        var names = new List<string?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            names.Add(Assert.Throws<ArgumentNullException>(() => Expander(null!, Box(), Box)).ParamName);
            names.Add(Assert.Throws<ArgumentNullException>(() => Expander(open, Box(), null!)).ParamName);
            names.Add(
                Assert.Throws<ArgumentOutOfRangeException>(() => Expander(open, Box(), Box, new ExpanderOptions { HeadingLevel = 0 })).ParamName
            );
            names.Add(
                Assert
                    .Throws<ArgumentOutOfRangeException>(() => Expander(open, Box(), Box, new ExpanderOptions { Direction = (ExpandDirection)2 }))
                    .ParamName
            );
            return Box();
        });

        Assert.Equal(["isExpanded", "content", "options", "options"], names);
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExpandMotion(TimeSpan.Zero, Curve.Linear, TimeSpan.FromSeconds(1), Curve.Linear));
    }

    private static NodeHandle ParentOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Parent;

    private sealed class Scene : IAsyncDisposable
    {
        public HeadlessApp App { get; private set; } = null!;

        public Signal<bool> IsExpanded { get; private set; } = null!;

        public Signal<int> Tick { get; } = Signal.Create(0);

        public Element Root { get; private set; }

        public Element Header { get; private set; }

        public Element Content { get; private set; }

        public int Made { get; private set; }

        public int Runs { get; private set; }

        // The header's button: the parent of the header's content.
        public Element Button => new(App.Tree, App.Tree.Nodes.GetRef(Header.Node).Parent);

        // The clip box: the expander's last child, or its first when it opens up.
        public Element Clip
        {
            get
            {
                ref UiNode root = ref App.Tree.Nodes.GetRef(Root.Node);
                NodeHandle last = root.LastChild;
                return new(App.Tree, last == Button.Node ? root.FirstChild : last);
            }
        }

        // The scene: the expander at the start of a column, so that it takes its content's height.
        public static async Task<Scene> StartAsync(
            bool open,
            ExpanderOptions? options = null,
            HeadlessOptions? headless = null,
            bool focusableContent = false
        )
        {
            var scene = new Scene { IsExpanded = Signal.Create(open) };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                    Column(
                            scene.Root = Expander(
                                scene.IsExpanded,
                                scene.Header = Box().Width(100).Height(20),
                                () =>
                                {
                                    scene.Made++;
                                    _ = Effect.Create(() =>
                                    {
                                        _ = scene.Tick.Get();
                                        scene.Runs++;
                                    });
                                    return scene.Content = Box().Width(100).Height(50).Focusable(focusableContent);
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

        public bool ClipHidden() => App.Tree.Nodes.GetRef(Clip.Node).Layout.Style.Hidden;

        public float Factor() => App.Tree.Nodes.GetRef(Clip.Node).Layout.Style.HeightFactor;

        public float Height() => App.Tree.Nodes.GetRef(Root.Node).Layout.Rect.Height;

        // A node's layout box in the window: its rectangle moved by those of the boxes it is in.
        public Rect Bounds(Element element)
        {
            Rect rect = App.Tree.GetRect(element.Node);
            for (NodeHandle at = App.Tree.Nodes.GetRef(element.Node).Parent; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                Rect box = App.Tree.GetRect(at);
                rect = rect with { X = rect.X + box.X, Y = rect.Y + box.Y };
            }

            return rect;
        }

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
