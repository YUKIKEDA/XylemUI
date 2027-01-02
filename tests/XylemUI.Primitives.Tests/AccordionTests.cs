using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The accordion (row B3, design §13.1, "The container group", "Accordion") in a headless window: one section open with keys of a
// value type and of a reference type, several open, the open section that cannot close, keys that no item has, the items' changes,
// the headers' accessibility, and the switch that allocates nothing. Each header is a box of 100 × 20, each content a box of
// 100 × 50.
public sealed class AccordionTests
{
    private static readonly string[] Abc = ["a", "b", "c"];

    private static readonly ExpandMotion Linear = new(TimeSpan.FromMilliseconds(100), Curve.Linear, TimeSpan.FromMilliseconds(100), Curve.Linear);

    /// <summary>
    /// With one section open, a click on a closed header opens it and closes the one open before; a click on the open header
    /// closes it, and every section is closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sections "a" to "c" with string keys, none open.
    ///
    /// Steps:
    /// - Click "a", "b", "b", reading the signal and the open sections after each.
    ///
    /// Expected:
    /// - "a" with "a" open; "b" with "b" open; null with none open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OneOpen_AClickOpensOne_AndClosesTheOpenOne()
    {
        await using Scene scene = await Scene.StartAsync();
        var seen = new List<string>();

        foreach (string k in (string[])["a", "b", "b"])
        {
            scene.App.Pointer.Click(scene.Headers[k]);
            _ = scene.App.PumpAndSettle();
            seen.Add($"{scene.Expanded.Get() ?? "null"}:{scene.Open()}");
        }

        Assert.Equal(["a:a", "b:b", "null:"], seen);
    }

    /// <summary>
    /// With keys of a value type, Enter and Space on a header open and close as a click does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sections 1 to 3 with int keys, none open; the header of 2 focused.
    ///
    /// Steps:
    /// - Enter; Space; reading the signal after each.
    ///
    /// Expected:
    /// - 2, then null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OneOpen_ValueKeys_EnterAndSpaceToggle()
    {
        var items = Signal.Create<IReadOnlyList<int>>([1, 2, 3]);
        var expanded = Signal.Create<int?>(null);
        var headers = new Dictionary<int, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Accordion(items, i => i, expanded, i => headers[i] = Box().Width(100).Height(20), _ => Box().Width(100).Height(50))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, app.Tree.Nodes.GetRef(headers[2].Node).Parent));

        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        int? afterEnter = expanded.Get();
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();

        Assert.Equal((2, (int?)null), (afterEnter, expanded.Get()));
    }

    /// <summary>
    /// When the open section cannot close, a click on its header leaves it open; its header is disabled to assistive technology
    /// and keeps the focus, and is enabled again once another section opens (design §13.1, round 1's question 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sections "a" to "c" not collapsible, "a" open; "a"'s header focused.
    ///
    /// Steps:
    /// - Read "a"'s header's disabled state. Click "a"; Enter; read the signal and whether "a"'s header has the focus. Click "b";
    ///   read "a"'s and "b"'s disabled states.
    ///
    /// Expected:
    /// - Disabled; "a" and focused; "a" enabled and "b" disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NotCollapsible_TheOpenSectionStays_DisabledButFocused()
    {
        await using Scene scene = await Scene.StartAsync("a", new AccordionOptions { Collapsible = false });
        _ = scene.App.Focus(scene.Button("a"));
        bool disabled = scene.App.AccessibilityOf(scene.Button("a")).IsDisabled;

        scene.App.Pointer.Click(scene.Headers["a"]);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (string? Key, bool Focused) stays = (scene.Expanded.Get(), scene.App.Tree.MainWindow.Focus.Focused == scene.Button("a").Node);
        scene.App.Pointer.Click(scene.Headers["b"]);
        _ = scene.App.PumpAndSettle();

        Assert.True(disabled);
        Assert.Equal(("a", true), stays);
        Assert.Equal(
            (false, true),
            (scene.App.AccessibilityOf(scene.Button("a")).IsDisabled, scene.App.AccessibilityOf(scene.Button("b")).IsDisabled)
        );
    }

    /// <summary>
    /// With several open, a click on a header adds its key to the set or takes it out, and the other sections stay as they are;
    /// the collapsible option does not apply.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sections "a" to "c" with a set of keys, not collapsible, none open.
    ///
    /// Steps:
    /// - Click "a", "c", "a", reading the open sections after each.
    ///
    /// Expected:
    /// - "a"; "a c"; "c".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ManyOpen_AClickTurnsItsOwnSection()
    {
        var items = Signal.Create<IReadOnlyList<string>>(Abc);
        var expanded = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        var headers = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Accordion(
                items,
                s => s,
                expanded,
                s => headers[s] = Box().Width(100).Height(20),
                _ => Box().Width(100).Height(50),
                new AccordionOptions { Collapsible = false }
            )
        );
        _ = app.PumpAndSettle();
        var seen = new List<string>();

        foreach (string k in (string[])["a", "c", "a"])
        {
            app.Pointer.Click(headers[k]);
            _ = app.PumpAndSettle();
            seen.Add(string.Join(' ', expanded.Get().Order(StringComparer.Ordinal)));
        }

        Assert.Equal(["a", "a c", "c"], seen);
    }

    /// <summary>
    /// A key that no item has opens nothing and is not written; when an item with that key comes, its section opens. With no items,
    /// the accordion shows nothing and the signal is not written (design §13.1, round 1's question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sections "a" to "c", "x" open.
    ///
    /// Steps:
    /// - Read the open sections. Set the items to "a" and "x"; read them. Set the items to none; read the signal and the accordion's
    ///   height.
    ///
    /// Expected:
    /// - None open; "x" open; "x" and a height of 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MissingKey_OpensNothing_AndIsNotWritten()
    {
        await using Scene scene = await Scene.StartAsync("x");
        string first = scene.Open();

        scene.Items.Set(["a", "x"]);
        _ = scene.App.PumpAndSettle();
        string later = scene.Open();
        scene.Items.Set([]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((string.Empty, "x"), (first, later));
        Assert.Equal(("x", 0f), (scene.Expanded.Get(), scene.App.Tree.GetRect(scene.Root.Node).Height));
    }

    /// <summary>
    /// When the items change, the sections follow their order; a section whose key leaves is freed with its content; a kept section
    /// keeps its content and its header's button, and makes its header again when its item is another.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Items of a key and a text: ("a", "1"), ("b", "1"), ("c", "1"); "b" open.
    ///
    /// Steps:
    /// - Set the items to ("c", "1"), ("b", "2"); read the sections' order by the key and the text of the item each header was last
    ///   made from, whether "a"'s header is alive,
    ///   the headers made, the contents made, and whether "b" is open with its button the same node.
    ///
    /// Expected:
    /// - "c1 b2"; "a"'s header freed; 4 headers made; 1 content made; "b" open, its button kept.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ItemsChange_SectionsFollow_AndHeadersAreMadeAgain()
    {
        var items = Signal.Create<IReadOnlyList<(string Key, string Text)>>([("a", "1"), ("b", "1"), ("c", "1")]);
        var expanded = Signal.Create<string?>("b");
        var headers = new Dictionary<string, Element>();
        var texts = new Dictionary<string, string>();
        int headersMade = 0;
        int contentsMade = 0;
        Element root = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            root = Accordion(
                items,
                item => item.Key,
                expanded,
                item =>
                {
                    headersMade++;
                    texts[item.Key] = item.Key + item.Text;
                    return headers[item.Key] = Box().Width(100).Height(20);
                },
                _ =>
                {
                    contentsMade++;
                    return Box().Width(100).Height(50);
                }
            )
        );
        _ = app.PumpAndSettle();
        NodeHandle button = app.Tree.Nodes.GetRef(headers["b"].Node).Parent;
        Element a = headers["a"];

        items.Set([("c", "1"), ("b", "2")]);
        _ = app.PumpAndSettle();
        var order = new List<string>();
        for (NodeHandle section = app.Tree.Nodes.GetRef(root.Node).FirstChild; !section.IsNone; section = app.Tree.Nodes.GetRef(section).NextSibling)
        {
            NodeHandle header = app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(section).FirstChild).FirstChild;
            order.Add(texts[headers.Single(pair => pair.Value.Node == header).Key]);
        }

        Assert.Equal(["c1", "b2"], order);
        Assert.False(app.Tree.Nodes.IsAlive(a.Node));
        Assert.Equal((4, 1), (headersMade, contentsMade));
        Assert.Equal(button, app.Tree.Nodes.GetRef(headers["b"].Node).Parent);
        Assert.Equal(true, app.AccessibilityOf(new Element(app.Tree, button)).IsExpanded);
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// A focus-out handler of a header that goes with every other section moves the focus to none of them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sections "a" to "c", none open. The focused header's focus-out focuses another header, which counts its focus events.
    ///
    /// Steps:
    /// - Empty the items, with "a" focused and "b" the other one, and then in a new window the reverse.
    ///
    /// Expected:
    /// - No node has the focus, and the other header got no focus event.
    /// </remarks>
    /// <param name="focused">The section whose header has the focus.</param>
    /// <param name="other">The section whose header its focus-out focuses.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("a", "b")]
    [InlineData("b", "a")]
    public async Task ItemsEmptied_AFocusOutHandlerFocusesAnotherHeader_MovesNowhere(string focused, string other)
    {
        await using Scene scene = await Scene.StartAsync();
        int events = 0;
        (Element from, Element to) = (scene.Button(focused), scene.Button(other));
        _ = scene.App.Focus(from);
        UiTree tree = scene.App.Tree;
        tree.AddFocusHandler(from.Node, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => tree.MainWindow.Focus.Focus(to.Node));
        tree.AddFocusHandler(to.Node, FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => events++);

        scene.Items.Set([]);
        _ = scene.App.PumpAndSettle();

        Assert.True(scene.App.Tree.MainWindow.Focus.Focused.IsNone);
        Assert.Equal(0, events);
    }

    /// <summary>
    /// Each header is a disclosure with its open state, inside a heading of the options' level; the accordion has no role.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sections "a" to "c" with a heading level of 2, "b" open.
    ///
    /// Steps:
    /// - Read each header's role and open state, the role and level of its parent, and the accordion's role.
    ///
    /// Expected:
    /// - Disclosure, closed, open, closed; Heading of level 2 each; the accordion not in the accessibility tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Headers_AreDisclosures_InHeadings()
    {
        await using Scene scene = await Scene.StartAsync("b", new AccordionOptions { HeadingLevel = 2 });

        string[] headers =
        [
            .. Abc.Select(k =>
            {
                AccessibilityNodeInfo button = scene.App.AccessibilityOf(scene.Button(k));
                AccessibilityNodeInfo heading = scene.App.AccessibilityOf(
                    new Element(scene.App.Tree, scene.App.Tree.Nodes.GetRef(scene.Button(k).Node).Parent)
                );
                return $"{button.Role} {button.IsExpanded} {heading.Role} {heading.Level}";
            }),
        ];

        Assert.Equal(["Disclosure False Heading 2", "Disclosure True Heading 2", "Disclosure False Heading 2"], headers);
        _ = Assert.Throws<InvalidOperationException>(() => scene.App.AccessibilityOf(scene.Root));
    }

    /// <summary>
    /// Switching the open section, with a motion in which one section closes while another opens, allocates nothing in the steady
    /// state (design §13.1, "What the implementation PRs measure" 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 20 sections with int keys and a linear motion of 100 ms each way, each content made, "0" open; warmed up with the
    ///   iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: open the section of the iteration's number,
    ///   modulo 20; 3 frames of 1/60 s, while two sections move; settle.
    ///
    /// Expected:
    /// - Two sections moving at the second frame of the first iteration; no allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Switching_AllocatesNothing()
    {
        int[] keys = [.. Enumerable.Range(0, 20)];
        var items = Signal.Create<IReadOnlyList<int>>(keys);
        var expanded = Signal.Create<int?>(0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Accordion(
                items,
                i => i,
                expanded,
                _ => Box().Width(100).Height(20),
                _ => Column(Box().Width(100).Height(30), Box().Width(100).Height(30)),
                new AccordionOptions { Motion = Linear }
            )
        );
        _ = app.PumpAndSettle();
        foreach (int k in keys)
        {
            expanded.Set(k);
            _ = app.PumpAndSettle();
        }

        int moving = -1;
        void Step(int i)
        {
            expanded.Set(i % 20);
            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
            if (moving < 0)
            {
                moving = app.Tree.MainWindow.Animations.Count;
            }

            app.Pump(TimeSpan.FromSeconds(1.0 / 60));
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        moving = -1;
        Step(1);
        int overlap = moving;
        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

        Assert.Equal(2, overlap);
    }

    /// <summary>
    /// The arguments are checked when the accordion is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make an accordion with each argument null in turn, and with a heading level of 0.
    ///
    /// Expected:
    /// - ArgumentNullException naming expanded, items, key, header, and content; ArgumentOutOfRangeException naming options.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        var items = Signal.Create<IReadOnlyList<string>>(Abc);
        var expanded = Signal.Create<string?>(null);
        var names = new List<string?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Exception?[] errors =
            [
                Record.Exception(() => Accordion(items, s => s, (Signal<string?>)null!, _ => Box(), _ => Box())),
                Record.Exception(() => Accordion<string, string>(null!, s => s, expanded, _ => Box(), _ => Box())),
                Record.Exception(() => Accordion<string, string>(items, null!, expanded, _ => Box(), _ => Box())),
                Record.Exception(() => Accordion(items, s => s, expanded, null!, _ => Box())),
                Record.Exception(() => Accordion(items, s => s, expanded, _ => Box(), null!)),
                Record.Exception(() => Accordion(items, s => s, expanded, _ => Box(), _ => Box(), new AccordionOptions { HeadingLevel = 0 })),
            ];
            names.AddRange(errors.Select(e => Assert.IsAssignableFrom<ArgumentException>(e).ParamName));
            return Box();
        });

        Assert.Equal(["expanded", "items", "key", "header", "content", "options"], names);
    }

    private sealed class Scene : IAsyncDisposable
    {
        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; } = Signal.Create<IReadOnlyList<string>>(Abc);

        public Signal<string?> Expanded { get; private set; } = null!;

        public Dictionary<string, Element> Headers { get; } = [];

        public Element Root { get; private set; }

        // The scene: string keys, the header and the content of each a box.
        public static async Task<Scene> StartAsync(string? expanded = null, AccordionOptions? options = null)
        {
            var scene = new Scene { Expanded = Signal.Create(expanded) };
            scene.App = await HeadlessApp.StartAsync(() =>
                scene.Root = Accordion(
                    scene.Items,
                    s => s,
                    scene.Expanded,
                    s => scene.Headers[s] = Box().Width(100).Height(20),
                    _ => Box().Width(100).Height(50),
                    options
                )
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        // A header's button: the parent of the header.
        public Element Button(string k) => new(App.Tree, App.Tree.Nodes.GetRef(Headers[k].Node).Parent);

        // The keys of the sections whose content shows, in the order of the items.
        public string Open() =>
            string.Join(
                ' ',
                Items
                    .Peek()
                    .Where(k =>
                    {
                        NodeHandle section = App.Tree.Nodes.GetRef(Button(k).Node).Parent;
                        NodeHandle clip = App.Tree.Nodes.GetRef(section).LastChild;
                        return !App.Tree.Nodes.GetRef(clip).Layout.Style.Hidden;
                    })
            );

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
