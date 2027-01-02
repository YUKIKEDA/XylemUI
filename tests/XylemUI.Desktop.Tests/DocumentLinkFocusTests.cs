using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The links of a document view in the order of Tab (design §13.1, "文書の表示", "キーボード"; §4.8, "文書の表示だけの例外"; §3.4.2,
// "作った行の先の止まり所").
public sealed class DocumentLinkFocusTests
{
    private static readonly Color Blue = Color.FromRgb(0x0000FF);

    /// <summary>
    /// Tab stops at each link of the document in the document's order, the links of one text first, and Shift+Tab goes back (design
    /// §13.1, "文書の表示", "キーボード").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a paragraph "aa bb cc" whose "aa" and "cc" are links, a paragraph "dd" with none, and a paragraph "ee" that is
    ///   one link; its view 400 × 300, nothing focused.
    ///
    /// Steps:
    /// - Press Tab 3 times, then Shift+Tab twice; after each, read the focused text and its focused link.
    ///
    /// Expected:
    /// - ("aa bb cc", 0), ("aa bb cc", 1), ("ee", 0), ("aa bb cc", 1), ("aa bb cc", 0).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsAtEachLinkInTheDocumentsOrder()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DocumentView(ThreeParagraphs()).Width(400).Height(300));
        _ = app.PumpAndSettle();
        var stops = new List<(string, int)>();

        KeyModifiers[] presses = [KeyModifiers.None, KeyModifiers.None, KeyModifiers.None, KeyModifiers.Shift, KeyModifiers.Shift];
        foreach (KeyModifiers modifiers in presses)
        {
            _ = app.Keyboard.Press(Key.Tab, modifiers);
            _ = app.PumpAndSettle();
            stops.Add(FocusedLink(app));
        }

        Assert.Equal([("aa bb cc", 0), ("aa bb cc", 1), ("ee", 0), ("aa bb cc", 1), ("aa bb cc", 0)], stops);
    }

    /// <summary>
    /// Enter opens the link that has the focus, as a click on it does (design §13.1, "文書の表示", "キーボード"; the key table's
    /// <c>document::OpenLink</c>).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The document of the test above; its view 400 × 300.
    ///
    /// Steps:
    /// - Press Tab, Enter, Tab, Enter; settle; read the launched addresses.
    ///
    /// Expected:
    /// - "https://example.com/a", then "https://example.com/c".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_OpensTheLinkThatHasTheFocus()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DocumentView(ThreeParagraphs()).Width(400).Height(300));
        _ = app.PumpAndSettle();

        Key[] keys = [Key.Tab, Key.Enter, Key.Tab, Key.Enter];
        foreach (Key key in keys)
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
        }

        Assert.Equal(["https://example.com/a", "https://example.com/c"], app.Launcher.Launched.Select(uri => uri.OriginalString));
    }

    /// <summary>
    /// A document with no link takes no stop of Tab: Tab passes it (design §13.1, "文書の表示", "キーボード").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "before", a document view of a paragraph "plain" with no link, and a button "after"; "before" focused.
    ///
    /// Steps:
    /// - Press Tab; settle; read the focused node.
    ///
    /// Expected:
    /// - "after" has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentWithoutLinks_TakesNoStopOfTab()
    {
        Element before = default;
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                before = Button("before", static () => { }),
                DocumentView(new Document(new ParagraphBlock(new InlineText("plain")))).Width(400).Height(100),
                after = Button("after", static () => { })
            )
        );
        _ = app.PumpAndSettle();
        _ = before.Focus();
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        Assert.Equal(after.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A press on a link focuses it, with no ring, as a browser focuses a link that is clicked; a press on the text around it takes no
    /// focus (design §4.8, "文書の表示だけの例外"; §7, "Focus on a press").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The document of the first test, its view 400 × 300 with its links' text blue; nothing focused.
    ///
    /// Steps:
    /// - Press and release the middle of "bb"; read the focus. Press and release the middle of the link "cc"; read the focus, its link,
    ///   and the rings the frame drew.
    ///
    /// Expected:
    /// - After "bb", no node has the focus; after "cc", the first paragraph's text has it at its link 1, and no blue ring is drawn.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressOnALink_FocusesIt_AndNotTheTextAround()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(ThreeParagraphs(), new DocumentViewOptions { Look = BlueLinks() }).Width(400).Height(300)
        );
        _ = app.PumpAndSettle();
        NodeHandle text = Leaves(app)[0];
        _ = app.AccessibilityTree();
        Rect box = app.Tree.WindowBoxOf(text);
        Rect cc = app.Tree.MainWindow.Accessibility.Find(text)!.Links[1].Bounds;
        Rect aa = app.Tree.MainWindow.Accessibility.Find(text)!.Links[0].Bounds;

        // "bb" lies between the two links' boxes.
        Click(app, box.X + ((aa.X + aa.Width + cc.X) / 2), box.Y + cc.Y + (cc.Height / 2));
        NodeHandle afterText = app.Tree.MainWindow.Focus.Focused;
        Click(app, box.X + cc.X + (cc.Width / 2), box.Y + cc.Y + (cc.Height / 2));

        Assert.True(afterText.IsNone);
        Assert.Equal((text, 1), (app.Tree.MainWindow.Focus.Focused, app.Tree.MainWindow.Focus.FocusedLink));
        Assert.Empty(Rings(app, Blue));
    }

    /// <summary>
    /// A link that wraps has its ring drawn around each piece of a line it is on, in the link's color 2 wide by default and in
    /// <see cref="DocumentLook.LinkFocus"/> when the look gives one; the text has no ring of its own (design §13.1, "文書の表示",
    /// "フォーカスの輪").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A paragraph "aaaa bbbb cccc dddd" whose "bbbb cccc" is a link, in a view 80 wide so that it wraps after "bbbb" (in 100,
    ///   "aaaa bbbb cccc" fits on one line); its links' text blue; a second view the same with a look whose LinkFocus is a red ring
    ///   1 wide.
    ///
    /// Steps:
    /// - In each, press Tab; settle; read the rings the frame drew.
    ///
    /// Expected:
    /// - The first: 2 blue rings 2 wide, one on each line (the second below the first). The second: 2 red rings 1 wide, and no blue
    ///   one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WrappedLink_HasARingOnEachLine()
    {
        Color red = Color.FromRgb(0xFF0000);
        List<ShapeCommand> plain = await RingsAfterTab(BlueLinks(), Blue);
        List<ShapeCommand> given = await RingsAfterTab(BlueLinks() with { LinkFocus = new InnerRing(red, 1) }, red);

        Assert.Equal(2, plain.Count);
        Assert.All(plain, ring => Assert.Equal(new BorderWidths(2, 2, 2, 2), ring.BorderWidths));
        Assert.True(plain[1].Y > plain[0].Y);
        Assert.Equal(2, given.Count);
        Assert.All(given, ring => Assert.Equal(new BorderWidths(1, 1, 1, 1), ring.BorderWidths));

        static async Task<List<ShapeCommand>> RingsAfterTab(DocumentLook look, Color color)
        {
            var text = new InlineText("aaaa bbbb cccc dddd", new InlineRun(5, 9, InlineMarks.None, "https://example.com/b"));
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
                DocumentView(new Document(new ParagraphBlock(text)), new DocumentViewOptions { Look = look }).Width(80).Height(200)
            );
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            if (color != Blue)
            {
                Assert.Empty(Rings(app, Blue));
            }

            return Rings(app, color);
        }
    }

    /// <summary>
    /// While a link has the focus, the focus of assistive technology is on its Hyperlink node, and not on its text's node (design
    /// §13.1, "文書の表示", "読み上げのフォーカス").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The document of the first test; its view 400 × 300.
    ///
    /// Steps:
    /// - Press Tab twice; settle; read the accessibility tree's focus, and the states of the text's node and of its link nodes.
    ///
    /// Expected:
    /// - The focus is the Hyperlink "cc", focused and focusable; "aa" is focusable and not focused; the text's node is not focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusedLink_HoldsTheFocusOfAssistiveTechnology()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DocumentView(ThreeParagraphs()).Width(400).Height(300));
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.Tab);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityNode text = app.Tree.MainWindow.Accessibility.Find(Leaves(app)[0])!;
        AccessibilityNode? focus = app.Tree.MainWindow.Accessibility.FocusNode();

        Assert.Same(text.Links[1], focus);
        Assert.Equal((SemanticsRole.Hyperlink, "cc"), (focus!.Role, focus.Name));
        Assert.Equal(
            AccessibilityStates.Focused | AccessibilityStates.Focusable,
            focus.States & (AccessibilityStates.Focused | AccessibilityStates.Focusable)
        );
        Assert.Equal(AccessibilityStates.Focusable, text.Links[0].States & (AccessibilityStates.Focused | AccessibilityStates.Focusable));
        Assert.Equal(AccessibilityStates.None, text.States & AccessibilityStates.Focused);
    }

    /// <summary>
    /// Tab reaches the link of a block far past the blocks made, past a long run of blocks with no link, and shows it; past the last
    /// link Tab leaves the document; Shift+Tab comes back to the first link (design §13.1, "作っていないブロックのリンク", "テスト";
    /// §3.4.2, "作った行の先の止まり所").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of 10,000 paragraphs where only the 1st is the link "near" and only the 9,000th is the link "far"; its view
    ///   400 × 200, in a column with a button "after" under it.
    ///
    /// Steps:
    /// - Press Tab; settle; read the focused text. Press Tab; settle; read it and the window box of its text. Press Tab; settle; read
    ///   the focused node. Press Shift+Tab twice, settling after each; read the focused text after each.
    ///
    /// Expected:
    /// - "near", then "far" with its box inside the view (0 to 200 down), then the button "after", then "far" and "near", each at its
    ///   link 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_ReachesALinkFarPastTheBlocksMade()
    {
        Block[] blocks =
        [
            .. Enumerable
                .Range(0, 10_000)
                .Select(i =>
                    i switch
                    {
                        0 => Link("near"),
                        8_999 => Link("far"),
                        _ => Plain($"p{i}"),
                    }
                ),
        ];
        Element after = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(DocumentView(new Document(blocks)).Width(400).Height(200), after = Button("after", static () => { }))
        );
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        (string, int) first = FocusedLink(app);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        (string, int) far = FocusedLink(app);
        Rect farBox = app.Tree.WindowBoxOf(app.Tree.MainWindow.Focus.Focused);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        NodeHandle left = app.Tree.MainWindow.Focus.Focused;
        var back = new List<(string, int)>();
        for (int i = 0; i < 2; i++)
        {
            _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
            _ = app.PumpAndSettle();
            back.Add(FocusedLink(app));
        }

        Assert.Equal(("near", 0), first);
        Assert.Equal(("far", 0), far);
        Assert.True(farBox.Y >= 0 && farBox.Y + farBox.Height <= 200, $"far at {farBox}");
        Assert.Equal(after.Node, left);
        Assert.Equal([("far", 0), ("near", 0)], back);
    }

    /// <summary>
    /// After the focused link is scrolled far away, Tab goes to the next link in the document's order, between it and the blocks that
    /// show, and not to a link that shows; Shift+Tab goes to the one before (design §13.1, "作っていないブロックのリンク", "呼ぶ時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of the links "first", "middle", and "last", with 150 paragraphs with no link between each two; its view
    ///   400 × 200, with the list's state.
    ///
    /// Steps:
    /// - Press Tab; settle. Scroll to the end; settle. Press Tab; settle; read the focused text. Press Shift+Tab; settle; read it.
    ///
    /// Expected:
    /// - "middle", then "first".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_AfterAScrollAway_GoesToTheNextLinkInOrder()
    {
        Block[] blocks =
        [
            Link("first"),
            .. Enumerable.Range(0, 150).Select(i => Plain($"a{i}")),
            Link("middle"),
            .. Enumerable.Range(0, 150).Select(i => Plain($"b{i}")),
            Link("last"),
        ];
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DocumentView(new Document(blocks), DocumentLook.Plain, null, state).Width(400).Height(200)
        );
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        state.Scroll.ScrollTo(new Vector2(0, 1_000_000));
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        (string, int) next = FocusedLink(app);
        _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = app.PumpAndSettle();
        (string, int) back = FocusedLink(app);

        Assert.Equal(("middle", 0), next);
        Assert.Equal(("first", 0), back);
    }

    /// <summary>
    /// The document names the next top block that holds a link, before or after an index, and names them again after an edit
    /// (design §13.1, "作っていないブロックのリンク", "文書の側の費用").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of 5 blocks: a link, a paragraph, a quote of a link, a paragraph, and a list whose item holds a link.
    ///
    /// Steps:
    /// - Ask after 0, 2, and 4, and before 4, 2, and 0. Replace block 1 by a link; ask after 0 and before 2.
    ///
    /// Expected:
    /// - 2, 4, -1; 2, 0, -1. After the edit, 1 and 1.
    /// </remarks>
    [UiFact]
    public void NextLinkBlock_NamesTheBlocksWithLinks_AndAgainAfterAnEdit()
    {
        var document = new Document(
            Link("a"),
            Plain("b"),
            new QuoteBlock(Link("c")),
            Plain("d"),
            new ListBlock(null, new ListItemBlock(null, Link("e")))
        );

        int[] found =
        [
            document.NextLinkBlock(0, false),
            document.NextLinkBlock(2, false),
            document.NextLinkBlock(4, false),
            document.NextLinkBlock(4, true),
            document.NextLinkBlock(2, true),
            document.NextLinkBlock(0, true),
        ];
        document.Replace(1, Link("f"));

        Assert.Equal([2, 4, -1, 2, 0, -1], found);
        Assert.Equal((1, 1), (document.NextLinkBlock(0, false), document.NextLinkBlock(2, true)));
    }

    /// <summary>
    /// Assistive technology's Focus on the node of a link gives the focus to that link, and moves it from one link of the text to
    /// another (design §13.1, "文書の表示", "読み上げのフォーカス").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The document of the first test; its view 400 × 300, nothing focused; the Windows provider started.
    ///
    /// Steps:
    /// - Give the provider AccessKit's request Focus for the link node "cc"; settle; read the focused text and link, and the
    ///   accessibility tree's focus. Give it Focus for the link node "aa"; settle; read them again.
    ///
    /// Expected:
    /// - ("aa bb cc", 1) with the focus of assistive technology on "cc"; then ("aa bb cc", 0) with it on "aa".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusFromAssistiveTechnology_GoesToTheLink()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DocumentView(ThreeParagraphs()).Width(400).Height(300));
        _ = app.PumpAndSettle();
        using var provider = new Win32Accessibility(app.Tree.MainWindow, AccessKit.TreeUpdateFree);
        provider.StartIfAsked();
        _ = app.PumpAndSettle();
        AccessibilityNode text = app.Tree.MainWindow.Accessibility.Find(Leaves(app)[0])!;
        var read = new List<((string Text, int Link) Focused, string? Reader)>();

        foreach (int link in (int[])[1, 0])
        {
            Ask(app, provider, text.Links[link], AccessKit.ActionFocus);
            _ = app.AccessibilityTree();
            read.Add((FocusedLink(app), app.Tree.MainWindow.Accessibility.FocusNode()?.Name));
        }

        Assert.Equal([(("aa bb cc", 1), "cc"), (("aa bb cc", 0), "aa")], read);
    }

    /// <summary>
    /// Assistive technology's ScrollIntoView on the node of a link far down a paragraph taller than the view shows the link, not the
    /// paragraph's start (design §13.1, "文書の表示"; §4.4.1, "States and actions").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of one paragraph of 80 words "word" and, at its end, the link "end"; its view 200 × 100, at its start; the
    ///   Windows provider started.
    ///
    /// Steps:
    /// - Read the window box of the link. Give the provider AccessKit's request ScrollIntoView for the link's node; settle; read the
    ///   window box of the link again.
    ///
    /// Expected:
    /// - The link is below the view before, and inside it (0 to 100 down) after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollIntoView_OfALink_ShowsTheLink()
    {
        string words = string.Join(' ', Enumerable.Repeat("word", 80)) + " ";
        var document = new Document(
            new ParagraphBlock(new InlineText(words + "end", new InlineRun(words.Length, 3, InlineMarks.None, "https://example.com/end")))
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DocumentView(document).Width(200).Height(100));
        _ = app.PumpAndSettle();
        using var provider = new Win32Accessibility(app.Tree.MainWindow, AccessKit.TreeUpdateFree);
        provider.StartIfAsked();
        _ = app.PumpAndSettle();
        NodeHandle leaf = Leaves(app)[0];
        AccessibilityNode link = app.Tree.MainWindow.Accessibility.Find(leaf)!.Links[0];
        Rect before = LinkBox(app, leaf);

        Ask(app, provider, link, AccessKit.ActionScrollIntoView);
        Rect after = LinkBox(app, leaf);

        Assert.True(before.Y >= 100, $"The link was at {before} before.");
        Assert.True(after.Y >= 0 && after.Y + after.Height <= 100, $"The link is at {after} after.");
    }

    /// <summary>
    /// The frames of Tab between the links of a document allocate nothing, with the accessibility tree made: between two links of one
    /// text, and from a text to a link of two lines and back, whose ring is drawn on each line (design §13.1, "文書の表示", "測ること";
    /// perf.mdc, zero allocation on the frame path).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of "aa bb cc" with "aa" and "cc" links and the link "aaaa bbbb cccc dddd"; its view 80 × 300, so that the
    ///   second link takes two lines; Tab pressed once, onto "aa"; the tree made; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: press Tab, Tab, Shift+Tab, and Shift+Tab,
    ///   settling after each, from "aa" to "cc", to the second text, to "cc", and back to "aa".
    ///
    /// Expected:
    /// - 0 bytes in every window; each iteration ends on "aa", after passing the second text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_TabBetweenLinks_AllocatesNothing()
    {
        var document = new Document(FirstOfThree(), Link("aaaa bbbb cccc dddd"));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => DocumentView(document).Width(80).Height(300));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        NodeHandle first = Leaves(app)[0];
        NodeHandle second = Leaves(app)[1];
        LineBreakCache lines = app.Tree.Nodes.GetRef(second).Text!.LineBreaks!;
        Assert.Equal(2, lines[lines.Committed].Layout.Lines.Length);
        int passed = 0;
        int back = 0;
        void Step(int index)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
            passed += app.Tree.MainWindow.Focus.Focused == second ? 1 : 0;
            _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
            _ = app.PumpAndSettle();
            back += app.Tree.MainWindow.Focus.Focused == first && app.Tree.MainWindow.Focus.FocusedLink == 0 ? 1 : 0;
        }

        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        (passed, back) = (0, 0);
        int runs = PerformanceAssert.DoesNotAllocate(1_000, Step);

        // The helper runs unmeasured iterations before the 1,000, and a window again when a background GC overlapped it.
        Assert.Equal((runs, runs), (passed, back));
    }

    // "aa bb cc" with "aa" and "cc" links, "dd" with none, and "ee" a link.
    private static Document ThreeParagraphs() => new(FirstOfThree(), Plain("dd"), Link("ee"));

    // The first paragraph of ThreeParagraphs, made anew: a block is in one document at most.
    private static ParagraphBlock FirstOfThree() =>
        new(
            new InlineText(
                "aa bb cc",
                new InlineRun(0, 2, InlineMarks.None, "https://example.com/a"),
                new InlineRun(6, 2, InlineMarks.None, "https://example.com/c")
            )
        );

    private static ParagraphBlock Plain(string text) => new(new InlineText(text));

    // A paragraph that is one link to an address of its text.
    private static ParagraphBlock Link(string text) =>
        new(new InlineText(text, new InlineRun(0, text.Length, InlineMarks.None, $"https://example.com/{text}")));

    // The plain look with the links' text blue, so that their default ring is blue.
    private static DocumentLook BlueLinks() =>
        DocumentLook.Plain with
        {
            Link = new SpanStyle(Color: Blue, Decoration: new TextDecoration(DecorationLines.Underline)),
        };

    // Gives the provider AccessKit's request of an action for a node, and runs the frames after it.
    private static unsafe void Ask(HeadlessApp app, Win32Accessibility provider, AccessibilityNode node, byte action)
    {
        var request = new AccessKit.ActionRequest { Action = action, TargetNode = node.Id.Value };
        provider.Perform(&request);
        _ = app.PumpAndSettle();
    }

    // The window box of a text's first link.
    private static Rect LinkBox(HeadlessApp app, NodeHandle leaf)
    {
        Rect box = app.Tree.WindowBoxOf(leaf);
        Rect link = AccessibilityTree.LinkBoxOf(app.Tree, leaf, 0);
        return new Rect(box.X + link.X, box.Y + link.Y, link.Width, link.Height);
    }

    private static void Click(HeadlessApp app, float x, float y)
    {
        app.Pointer.Move((int)MathF.Round(x), (int)MathF.Round(y));
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.PumpAndSettle();
    }

    // The focused text and its focused link.
    private static (string Text, int Link) FocusedLink(HeadlessApp app)
    {
        NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
        string text = app.Tree.Nodes.IsAlive(focused) && app.Tree.Nodes.GetRef(focused).Text is { } leaf ? leaf.Text.ToString() : string.Empty;
        return (text, app.Tree.MainWindow.Focus.FocusedLink);
    }

    // The text leaves of the paragraphs made, in order.
    private static NodeHandle[] Leaves(HeadlessApp app) =>
        [.. app.FindByRole(SemanticsRole.Paragraph).Select(paragraph => FirstLeaf(app, paragraph.Node))];

    private static NodeHandle FirstLeaf(HeadlessApp app, NodeHandle node)
    {
        if (app.Tree.Nodes.GetRef(node).Text is not null)
        {
            return node;
        }

        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (FirstLeaf(app, child) is { IsNone: false } found)
            {
                return found;
            }
        }

        return default;
    }

    // The shapes of the last frame with a border of a color and no fill: the rings.
    private static List<ShapeCommand> Rings(HeadlessApp app, Color color)
    {
        var rings = new List<ShapeCommand>();
        DisplayListReader reader = app.Frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.Shape:
                    ShapeCommand shape = reader.ReadShape();
                    if (shape.BorderColor == color && shape.Fill.A == 0)
                    {
                        rings.Add(shape);
                    }

                    break;
                case CommandTag.FillRect:
                    _ = reader.ReadFillRect();
                    break;
                case CommandTag.GlyphRun:
                    _ = reader.ReadGlyphRun();
                    break;
                case CommandTag.Shadow:
                    _ = reader.ReadShadow();
                    break;
                case CommandTag.PushOpacity:
                    _ = reader.ReadGroup();
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                default:
                    _ = reader.ReadCurve();
                    break;
            }
        }

        return rings;
    }
}
