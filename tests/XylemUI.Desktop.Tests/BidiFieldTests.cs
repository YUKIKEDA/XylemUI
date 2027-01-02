using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using XylemUI.Text.LineBreak;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The keys, the caret, and the reading order of a text field whose text has parts read right to left (row P03a, design §4.2, "キャレット")
// in a headless app. In the texts below, A, B, and G are the Hebrew letters alef, bet, and gimel, and "n" is 8.54 px wide at 14 px.
public sealed class BidiFieldTests
{
    private const float N = 0.61f * 14;
    private static readonly Color Red = Color.FromRgb(0xFF0000);

    /// <summary>
    /// The left and the right arrows, alone, with Shift, and with Control, go on in the text on the side the paragraph is read to,
    /// and Home and End go to where the reading of the line starts and ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of several lines with the text of the case and the focus, in a window of the locale "en". The paragraph is read as
    ///   its first letter is; a field of the reading order Layout, and a password field, are read left to right.
    ///
    /// Steps:
    /// - Press Control+Home, then each key of the case: L and R the left and the right arrow, l and r with Shift, &lt; and &gt; with
    ///   Control, H and E Home and End, D the down arrow. Read the caret after each.
    ///
    /// Expected:
    /// - The carets of the case.
    /// </remarks>
    /// <param name="kind">The field: "content", "layout", or "password", which is of one line.</param>
    /// <param name="text">The text.</param>
    /// <param name="keys">The keys.</param>
    /// <param name="carets">The caret after each key.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("content", "ABG", "LLRLEH", "121230")]
    [InlineData("content", "ABG", "llrR", "1210")]
    [InlineData("content", "AB nn", "LLLLLL", "123455")]
    [InlineData("content", "nn AB", "RRRRRL", "123454")]
    [InlineData("content", "AB GA", "<<>", "253")]
    [InlineData("content", "nn AB", ">><", "253")]
    [InlineData("content", "nn\nAB", "DHLER", "53454")]
    [InlineData("layout", "ABG", "RRLEH", "12130")]
    [InlineData("password", "ABG", "RRLEH", "12130")]
    public async Task Keys_FollowTheParagraph(string kind, string text, string keys, string carets)
    {
        var selection = Signal.Create(default(TextSelection));
        await using HeadlessApp app = await Start(
            text,
            new TextFieldOptions
            {
                Multiline = kind != "password",
                Password = kind == "password",
                ReadingOrder = kind == "layout" ? TextReadingOrder.Layout : null,
                Selection = selection,
            }
        );
        Press(app, Key.Home, KeyModifiers.Control);

        string read = string.Empty;
        foreach (char key in keys)
        {
            (Key pressed, KeyModifiers modifiers) = key switch
            {
                'L' => (Key.Left, KeyModifiers.None),
                'R' => (Key.Right, KeyModifiers.None),
                'l' => (Key.Left, KeyModifiers.Shift),
                'r' => (Key.Right, KeyModifiers.Shift),
                '<' => (Key.Left, KeyModifiers.Control),
                '>' => (Key.Right, KeyModifiers.Control),
                'H' => (Key.Home, KeyModifiers.None),
                'E' => (Key.End, KeyModifiers.None),
                _ => (Key.Down, KeyModifiers.None),
            };
            Press(app, pressed, modifiers);
            read += selection.Get().Caret;
        }

        Assert.Equal(carets, read);
    }

    /// <summary>
    /// Where the direction changes, the one caret is beside the character it passed last, or the one that was typed or pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with the text "nnAB" and the focus, drawn "nnBA".
    ///
    /// Steps:
    /// - Read the caret's x at the end; then between "n" and A, reached with the left arrow, with the right arrow, by a press on the right
    ///   half of the second "n", and by one on the right half of A; then after "n" was typed there.
    ///
    /// Expected:
    /// - The end is right of A. From A and pressed on A the caret is there too; from "n", pressed on "n", and after typing, it is right of
    ///   the last "n". The caret is at 2 each time, and at 3 after typing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Caret_WhereTheDirectionChanges_IsBesideTheCharacterPassed()
    {
        var selection = Signal.Create(default(TextSelection));
        await using HeadlessApp app = await Start("nnAB", new TextFieldOptions { CaretColor = Red, Selection = selection });
        var xs = new List<float>();
        var carets = new List<int>();
        void Read()
        {
            xs.Add(CaretX(app));
            carets.Add(selection.Get().Caret);
        }

        Press(app, Key.End);
        Read();
        float end = xs[0];
        Press(app, Key.Left);
        Press(app, Key.Left);
        Read();
        Press(app, Key.Home);
        Press(app, Key.Right);
        Press(app, Key.Right);
        Read();
        Click(app, 1.8f * N);
        Read();
        Click(app, end - 2);
        Read();
        Press(app, Key.Home);
        Press(app, Key.Right);
        Press(app, Key.Right);
        _ = app.Keyboard.Type("n");
        _ = app.PumpAndSettle();
        Read();

        Assert.True(end > (2 * N) + 4);
        Assert.Equal([4, 2, 2, 2, 2, 3], carets);
        Assert.Equal(end, xs[1]);
        Assert.Equal(2 * N, xs[2], 1f);
        Assert.Equal(xs[2], xs[3]);
        Assert.Equal(end, xs[4]);
        Assert.Equal(3 * N, xs[5], 1f);
    }

    /// <summary>
    /// A password's paragraph has the layout's direction when it is shown too, whatever the field's options say.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A password field with the text "ABG" and the options' reading order Content, in a window of the locale "en".
    ///
    /// Steps:
    /// - Read the reading order of the field's text.
    ///
    /// Expected:
    /// - Layout.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Password_FollowsTheLayout()
    {
        await using HeadlessApp app = await Start("ABG", new TextFieldOptions { Password = true, ReadingOrder = TextReadingOrder.Content });
        NodeHandle content = app.Tree.Nodes.GetRef(app.Tree.MainWindow.Focus.Focused).FirstChild;

        Assert.Equal(TextReadingOrder.Layout, app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(content).FirstChild).Text!.ReadingOrder);
    }

    /// <summary>
    /// The caret's moves allocate nothing once they have run, over a change of the direction as in a text read left to right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with the text of the case and the focus; 200 runs of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, press one of Home, Right, Right, Right, Left, End, and Shift+Left in turn, and settle.
    ///
    /// Expected:
    /// - No allocation, and the selection is another one after each key.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("nnnnnn")]
    [InlineData("nnABnn")]
    public async Task SteadyState_Moves_AllocateNothing(string text)
    {
        var selection = Signal.Create(default(TextSelection));
        await using HeadlessApp app = await Start(text, new TextFieldOptions { CaretColor = Red, Selection = selection });
        Key[] keys = [Key.Home, Key.Right, Key.Right, Key.Right, Key.Left, Key.End, Key.Left];
        int changed = 0;
        int next = 0;
        void Move(int run)
        {
            TextSelection before = selection.Peek();
            int key = next++ % keys.Length;
            _ = app.Keyboard.Press(keys[key], key == keys.Length - 1 ? KeyModifiers.Shift : KeyModifiers.None);
            _ = app.PumpAndSettle();
            changed += selection.Peek() != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        changed = 0;
        int moves = PerformanceAssert.DoesNotAllocate(1_000, Move);
        Assert.Equal(moves, changed);
    }

    /// <summary>
    /// A line of a code field and one of a block of code in a document run left to right, whatever they hold and in a window whose
    /// language is read right to left (the owner's decision on Issue #2131): the indentation and the comment mark stay at the left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A code field, and a document of a block of code, both of the line "  // AB"; the window's locale is "ar".
    ///
    /// Steps:
    /// - Settle; read the lines' glyphs from left to right.
    ///
    /// Expected:
    /// - In both, the leaf's direction is left to right, and the glyphs are the spaces, the slashes, the space, bet, and alef.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ALineOfCode_RunsLeftToRight()
    {
        const string Line = "  // \u05D0\u05D1";
        Element block = default;
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    field = CodeField(new TextBuffer(Line)).Width(300).Height(60),
                    block = DocumentView(new Document(new CodeBlock("cs", Line))).Width(300).Height(100)
                ),
            new HeadlessOptions
            {
                SupportedLocales = [CldrLocales.Ar],
                Width = 400,
                Height = 200,
            }
        );
        _ = app.PumpAndSettle();

        ITextInputClient client = app.Tree.TextInputClientOf(field.Node)!;
        float[] lefts = [.. Enumerable.Range(0, Line.Length).Select(i => client.BoundsOf(i, i + 1, out Rect box) ? box.X : float.NaN)];
        Assert.Equal([0, 1, 2, 3, 4, 6, 5], Enumerable.Range(0, Line.Length).OrderBy(i => lefts[i]));

        TextLeaf leaf = LeafUnder(app.Tree, block.Node)!;
        Assert.Equal(Line, leaf.Text.ToString());
        Assert.False(leaf.RightToLeft);
        LineLayoutResult layout = TextCaret.CommittedLayout(leaf)!;
        Assert.Equal([0, 1, 2, 3, 4, 6, 5], layout.Glyphs.ToArray().Select(g => g.Cluster));

        static TextLeaf? LeafUnder(UiTree tree, Handle<UiNode> node)
        {
            ref UiNode here = ref tree.Nodes.GetRef(node);
            TextLeaf? found = here.Text;
            for (Handle<UiNode> child = here.FirstChild; found is null && child != default; child = tree.Nodes.GetRef(child).NextSibling)
            {
                found = LeafUnder(tree, child);
            }

            return found;
        }
    }

    /// <summary>
    /// A field of one line that holds a text longer than itself opens at the start of the text: the right end when the text is read
    /// from right to left, whatever its alignment (the owner's decision on Issue #2131).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field 100 wide without the focus, holding 60 letters of the case, in a window of the locale of the case.
    ///
    /// Steps:
    /// - Settle. Make the field 60 wide, then 140; put a text of 40 letters into its signal, then one of 3, then the first again; make
    ///   the text one of 60 Latin letters, then the first again. Settle after each.
    ///
    /// Expected:
    /// - Every time the field shows the start of the text it holds: its position is the largest one for a text read from right to left,
    ///   and 0 for one read from left to right. In the case "content", the Latin letters are read from left to right.
    /// </remarks>
    /// <param name="kind">The field: "content", "layout", or "password".</param>
    /// <param name="arabic">Whether the window's locale is "ar", or "en".</param>
    /// <param name="letter">The letter.</param>
    /// <param name="alignment">The alignment.</param>
    /// <param name="right">Whether the text starts at the right.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("content", false, 'A', TextAlignment.Start, true)]
    [InlineData("content", false, 'A', TextAlignment.Center, true)]
    [InlineData("content", false, 'A', TextAlignment.End, true)]
    [InlineData("content", true, 'A', TextAlignment.Start, true)]
    [InlineData("content", true, 'A', TextAlignment.End, true)]
    [InlineData("content", true, 'n', TextAlignment.Start, false)]
    [InlineData("content", false, 'n', TextAlignment.End, false)]
    [InlineData("layout", false, 'A', TextAlignment.Start, false)]
    [InlineData("layout", true, 'n', TextAlignment.Start, true)]
    [InlineData("password", false, 'A', TextAlignment.Start, false)]
    [InlineData("password", true, 'n', TextAlignment.Start, true)]
    public async Task ALongLine_OpensAtItsStart(string kind, bool arabic, char letter, TextAlignment alignment, bool right)
    {
        string text = new(letter == 'A' ? '\u05D0' : letter, 60);
        var signal = Signal.Create(text);
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Row(
                    field = TextField(
                            signal,
                            new TextFieldOptions { Password = kind == "password", ReadingOrder = kind == "layout" ? TextReadingOrder.Layout : null }
                        )
                        .Width(100)
                        .TextAlignment(alignment)
                ),
            new HeadlessOptions
            {
                SupportedLocales = [arabic ? CldrLocales.Ar : CldrLocales.En],
                Width = 400,
                Height = 200,
            }
        );
        ShowsTheStart(right, true);

        Widen(60);
        ShowsTheStart(right, true);
        Widen(140);
        ShowsTheStart(right, true);
        signal.Set(text[..40]);
        ShowsTheStart(right, true);
        signal.Set(text[..3]);
        ShowsTheStart(right, false);
        signal.Set(text);
        ShowsTheStart(right, true);
        signal.Set(new string('n', 60));
        ShowsTheStart(kind == "content" ? false : arabic, true);
        signal.Set(text);
        ShowsTheStart(right, true);

        void Widen(float width) => app.Tree.SetStyle(field.Node, app.Tree.WrittenStyleOf(field.Node) with { Width = Length.Px(width) });

        void ShowsTheStart(bool atRight, bool longer)
        {
            _ = app.PumpAndSettle();
            ScrollState scroll = app.Tree.ScrollStateOf(field.Node)!;
            Assert.Equal(longer, scroll.MaxOffsetValue.X > 0);
            Assert.Equal(atRight ? scroll.MaxOffsetValue.X : 0, scroll.OffsetValue.X);
        }
    }

    /// <summary>
    /// The caret stays in view while a line read from right to left grows at its end past the field and shrinks again, and a place the
    /// field was scrolled to stays as far from the start of the text when the field changes its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field 300 wide with the focus and no text, in a window of the locale "en".
    ///
    /// Steps:
    /// - Type 60 Hebrew letters one by one, then delete 20 with Backspace, and read the caret after each. Scroll the field 30 from the
    ///   right end, and make it 50 narrower.
    ///
    /// Expected:
    /// - After each key the caret is inside the field. After the last step the field is 30 from the right end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ALineReadRightToLeft_KeepsTheCaretInView()
    {
        await using HeadlessApp app = await Start(string.Empty, new TextFieldOptions());
        NodeHandle field = app.Tree.MainWindow.Focus.Focused;
        ITextInputClient client = app.Tree.TextInputClientOf(field)!;
        ScrollState scroll = app.Tree.ScrollStateOf(field)!;
        for (int i = 0; i < 60; i++)
        {
            _ = app.Keyboard.Type("\u05D0");
            _ = app.PumpAndSettle();
            InView();
        }

        Assert.True(scroll.MaxOffsetValue.X > 0);
        for (int i = 0; i < 20; i++)
        {
            Press(app, Key.Back);
            InView();
        }

        scroll.ScrollTo(scroll.MaxOffsetValue with { X = scroll.MaxOffsetValue.X - 30 });
        _ = app.PumpAndSettle();
        app.Tree.SetStyle(field, app.Tree.WrittenStyleOf(field) with { Width = Length.Px(250) });
        _ = app.PumpAndSettle();
        Assert.Equal(30, scroll.MaxOffsetValue.X - scroll.OffsetValue.X, 0.01f);

        void InView()
        {
            int caret = client.Selection.Caret;
            Assert.True(client.BoundsOf(caret, caret, out Rect box));
            Assert.InRange(box.X, 0, 300);
        }
    }

    /// <summary>
    /// A field with no reading order of its own has that of the nodes around it, and the content's with none there; its own wins.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with the text and the reading order of the case and the focus, in a box with the reading order of the case, in a window
    ///   of the locale "ar" or "en".
    ///
    /// Steps:
    /// - Press Home, then Left; read the caret.
    ///
    /// Expected:
    /// - 1 when the text is read right to left, where Left goes on; else 0.
    /// </remarks>
    /// <param name="around">The reading order of the box; <see langword="null"/> for none.</param>
    /// <param name="own">The field's reading order; <see langword="null"/> for none.</param>
    /// <param name="arabic">Whether the locale is "ar", whose layout goes right to left.</param>
    /// <param name="text">The text, A and B the Hebrew letters.</param>
    /// <param name="rightToLeft">Whether the text is read right to left.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(null, null, false, "AB", true)]
    [InlineData(null, null, true, "nn", false)]
    [InlineData(TextReadingOrder.Content, null, true, "nn", false)]
    [InlineData(TextReadingOrder.Layout, null, false, "AB", false)]
    [InlineData(TextReadingOrder.Layout, null, true, "nn", true)]
    [InlineData(TextReadingOrder.Layout, TextReadingOrder.Content, false, "AB", true)]
    [InlineData(TextReadingOrder.Layout, TextReadingOrder.Content, true, "nn", false)]
    [InlineData(TextReadingOrder.Content, TextReadingOrder.Layout, false, "AB", false)]
    [InlineData(TextReadingOrder.Content, TextReadingOrder.Layout, true, "nn", true)]
    public async Task ReadingOrder_IsThatAroundTheField_UnlessItHasItsOwn(
        TextReadingOrder? around,
        TextReadingOrder? own,
        bool arabic,
        string text,
        bool rightToLeft
    )
    {
        var selection = Signal.Create(default(TextSelection));
        await using HeadlessApp app = await Start(
            text,
            new TextFieldOptions { ReadingOrder = own, Selection = selection },
            around,
            arabic ? CldrLocales.Ar : CldrLocales.En
        );

        Press(app, Key.Home);
        Press(app, Key.Left);

        Assert.Equal(TextSelection.Collapsed(rightToLeft ? 1 : 0), selection.Get());
    }

    private static async Task<HeadlessApp> Start(string text, TextFieldOptions options, TextReadingOrder? around = null, LocaleData? locale = null)
    {
        Element field = default;
        string written = text.Replace('A', '\u05D0').Replace('B', '\u05D1').Replace('G', '\u05D2');
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element row = Row(field = TextField(Signal.Create(written), options).Width(300));
                return around is { } order ? row.ReadingOrder(order) : row;
            },
            new HeadlessOptions
            {
                SupportedLocales = [locale ?? CldrLocales.En],
                Width = 400,
                Height = 200,
                CaretBlink = false,
            }
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(field));
        _ = app.PumpAndSettle();
        return app;
    }

    private static void Press(HeadlessApp app, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        _ = app.Keyboard.Press(key, modifiers);
        _ = app.PumpAndSettle();
    }

    private static void Click(HeadlessApp app, float x)
    {
        app.Pointer.Move((int)x, 8);
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.PumpAndSettle();
    }

    // The left edge of the caret the last frame drew.
    private static float CaretX(HeadlessApp app)
    {
        float? x = null;
        DisplayListReader reader = app.Frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    FillRectCommand fill = reader.ReadFillRect();
                    x = fill.Color == Red ? fill.X : x;
                    break;
                case CommandTag.GlyphRun:
                    _ = reader.ReadGlyphRun();
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                default:
                    Assert.Fail($"The field draws a {tag}.");
                    break;
            }
        }

        return x ?? throw new InvalidOperationException("No caret is drawn.");
    }
}
