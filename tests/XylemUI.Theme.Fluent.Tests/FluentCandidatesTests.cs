using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The search field, the auto-complete field, the @ field, the token field, and their candidate list of row B9 in the Fluent theme
// (design §13.1, "文字の入力の組", "テーマ", questions 60, 65, 66, 67, and 74, and the decisions of Issue #1524): the search icon and
// the dismiss, the list's surface, rows, ring, and height, the open button, the mentions' color, the chips, and the goldens. The
// expected values are Fluent v9's at microsoft/fluentui f9720c35, read through the theme's tokens.
public sealed class FluentCandidatesTests
{
    private static readonly string[] Fruits = ["apple", "apricot", "banana", "cherry"];

    private static readonly Func<string, string, bool> ByStart = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal);

    // Windows' black high-contrast theme, for the golden images, as the text inputs' goldens take it.
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// A search field is at most 468 wide, with the search icon before the text and the dismiss after it, both of the size's icon
    /// size in colorNeutralForeground3; the dismiss shows while the field has the focus and text, spacingHorizontalM (12) from the
    /// text, and clears it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a small, a medium, and a large search field, 600 wide.
    ///
    /// Steps:
    /// - Read each box's width, its icon's width, and its icon's start in the box; focus the medium field and type "a"; read the dismiss's width and color, the
    ///   box's color, and the room from the end of the text's content to the dismiss; click the dismiss and read the text.
    ///
    /// Expected:
    /// - 468 each; icons of 16, 20, and 24, at 7, 9, and 11 (the border of 1 and B's room of 6, 8, and 10); the dismiss 20 in colorNeutralForeground3, the box colorNeutralForeground3; 12 and 6; the
    ///   text "".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SearchField_TakesTheSearchBoxIcons_AndItsMostWidth()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var fields = new Element[3];
        Signal<string> text = Signal.Create(string.Empty);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    fields[0] = Fluent.SearchField(Signal.Create(string.Empty), size: InputSize.Small).Width(600),
                    fields[1] = Fluent.SearchField(text).Width(600),
                    fields[2] = Fluent.SearchField(Signal.Create(string.Empty), size: InputSize.Large).Width(600)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        float[] widths = [.. fields.Select(f => app.Tree.GetRect(f.Node).Width)];
        float[] icons = [.. fields.Select(f => app.Tree.GetRect(First(app, f.Node)).Width)];
        float[] starts = [.. fields.Select(f => app.Tree.GetRect(First(app, f.Node)).X)];

        Element input = app.FindByRole(SemanticsRole.SearchBox)[1];
        _ = app.Focus(input);
        _ = app.Keyboard.Type("a");
        _ = app.PumpAndSettle();
        NodeHandle dismiss = app.Tree.Nodes.GetRef(fields[1].Node).LastChild;
        (float, Color?, Color?) shown = (app.Tree.GetRect(dismiss).Width, VisualOf(app, dismiss).Foreground, Visual(app, fields[1]).Foreground);
        Rect content = app.Tree.GetRect(input.Node);
        float room = app.Tree.GetRect(dismiss).X - (content.X + content.Width - PaddingOf(app, input.Node).Right);
        float afterIcon = content.X + PaddingOf(app, input.Node).Left - (starts[1] + icons[1]);
        app.Pointer.Click(new Element(app.Tree, dismiss));
        _ = app.PumpAndSettle();

        Assert.Equal([468f, 468f, 468f], widths);
        Assert.Equal([16f, 20f, 24f], icons);
        Assert.Equal([7f, 9f, 11f], starts);
        Assert.Equal((20f, (Color?)c.ColorNeutralForeground3, (Color?)c.ColorNeutralForeground3), shown);
        Assert.Equal((12f, 6f), (room, afterIcon));
        Assert.Equal(string.Empty, text.Peek());
    }

    /// <summary>
    /// The list opened by typing is Fluent's listbox: a surface of colorNeutralBackground1 with corners of 4, at least 160 wide and at
    /// most 374 high, its options 2 apart with a padding of 8 and 6, Body1 in colorNeutralForeground1, colorNeutralBackground1Hover and
    /// Pressed. The selected option shows the ring of 2 in colorStrokeFocus2 while the field's focus shows its ring: after a key, not
    /// after a press of the pointer on the field, and again after the next key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent auto-complete field of four fruits filtered by their start, 120 wide.
    ///
    /// Steps:
    /// - Focus the field, press Shift, and type "ap"; read the surface, the list's most height, the rows' and options' looks, and the selected
    ///   row's ring. Click the field; read the ring. Press Down, which the keymap takes; read the ring. Click the field again; press
    ///   Shift and type "r"; read the ring.
    ///
    /// Expected:
    /// - colorNeutralBackground1, corners 4, width 160; 374; each row a border of 1 above and below, each option padding 8, 6, 8, 6,
    ///   corners 4, 14 of 20, colorNeutralForeground1, the hover and press backgrounds; the ring; none; the ring; the
    ///   ring.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CandidateList_IsFluentsListbox_WithTheRingWhileTheFocusShowsIt()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;
        InnerRing ring = ButtonLooks.FocusRing(light, light.Sizes.StrokeWidths.StrokeWidthThick);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent
                        .AutoComplete(
                            Signal.Create(string.Empty),
                            Signal.Create<IReadOnlyList<string>>(Fruits),
                            Item,
                            static s => s,
                            new AutoCompleteOptions<string> { Filter = ByStart }
                        )
                        .Width(120)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Element field = app.FindByRole(SemanticsRole.ComboBox)[0];
        _ = app.Focus(field);
        _ = app.Keyboard.Press(Key.LeftShift);
        _ = app.Keyboard.Type("ap");
        _ = app.PumpAndSettle();

        NodeHandle surface = Surface(app);

        // The list, first in the column that holds the rows in place of the candidates too.
        NodeHandle list = First(app, First(app, surface));
        NodeVisual look = VisualOf(app, surface);
        Element[] rows = Shown(app);
        (float, float, float, float)[] borders =
        [
            .. rows.Select(row => app.Tree.Nodes.GetRef(row.Node).Layout.Border).Select(b => (b.Left, b.Top, b.Right, b.Bottom)),
        ];
        InnerRing? typed = SelectedRing(app, rows[0]);
        (int x, int y) = app.CenterOf(rows[1]);
        app.Pointer.Move(x, y);
        _ = app.PumpAndSettle();
        bool hovered = (app.Tree.Nodes.GetRef(First(app, rows[1].Node)).Pseudo & PseudoState.Hovered) != 0;
        app.Pointer.Click(field);
        _ = app.PumpAndSettle();
        InnerRing? pressed = SelectedRing(app, rows[0]);
        _ = app.Keyboard.Press(Key.Down);
        _ = app.PumpAndSettle();
        InnerRing? moved = SelectedRing(app, rows[0]);
        app.Pointer.Click(field);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.LeftShift);
        _ = app.Keyboard.Type("r");
        _ = app.PumpAndSettle();

        Assert.Equal(((Paint?)c.ColorNeutralBackground1, new CornerRadii(4)), (look.Background, look.Radii));
        Assert.Equal(160f, app.Tree.GetRect(surface).Width);
        Assert.Equal(Length.Px(374), app.Tree.Nodes.GetRef(list).Layout.Style.MaxHeight);
        Assert.Equal([(0f, 1f, 0f, 1f), (0f, 1f, 0f, 1f)], borders);
        Assert.All(rows, row =>
        {
            NodeHandle option = First(app, row.Node);
            NodeVisual visual = VisualOf(app, option);
            Edges padding = EdgeInsets.ResolveOrZero(app.Tree.Nodes.GetRef(option).Layout.Style.Padding, 0);
            Assert.Equal((8f, 6f, 8f, 6f), (padding.Left, padding.Top, padding.Right, padding.Bottom));
            Assert.Equal((new CornerRadii(4), (Color?)c.ColorNeutralForeground1), (visual.Radii, visual.Foreground));
            Assert.Equal(
                ((Paint?)c.ColorNeutralBackground1Hover, (Paint?)c.ColorNeutralBackground1Pressed),
                (visual.States!.Hovered!.Value.Background, visual.States.Pressed!.Value.Background)
            );
        });
        Assert.True(hovered);
        Assert.Equal(((InnerRing?)ring, (InnerRing?)null, (InnerRing?)ring), (typed, pressed, moved));
        Assert.Equal(ring, SelectedRing(app, Shown(app)[0]));
    }

    /// <summary>
    /// The border that makes the gap between the rows has no color in high contrast either, where colorTransparentStroke is the
    /// window's text color and its corners would show as arcs (Issue #1598).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, in Windows' black high-contrast theme, of a Fluent auto-complete field of four fruits.
    ///
    /// Steps:
    /// - Focus the field and type "a"; read the border's paint of each row, and the surface's.
    ///
    /// Expected:
    /// - Transparent on every row; colorTransparentStroke, the window's text color, on the surface.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CandidateList_HighContrast_DrawsNoBorderOnTheRows()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent.AutoComplete(Signal.Create(string.Empty), Signal.Create<IReadOnlyList<string>>(Fruits), Item, static s => s).Width(200)
                ),
            Options(new SystemAppearance(ColorScheme.Dark, true, null, Black))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Type("a");
        _ = app.PumpAndSettle();
        Element[] rows = Shown(app);

        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.Equal((Paint?)default(Color), VisualOf(app, row.Node).BorderPaint));
        Assert.Equal((Paint?)Black.WindowText, VisualOf(app, Surface(app)).BorderPaint);
    }

    /// <summary>
    /// The list keeps the height, the panel, and the scroll bars the options give, and the Fluent candidate list dresses a search
    /// field's list the same way.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent auto-complete field whose options give a most height of 100 and a panel that wraps the
    ///   list in a box keyed "panel"; and one of a Fluent search field with a Fluent candidate list of the four fruits.
    ///
    /// Steps:
    /// - Type "a" into the first; read the list's most height and whether the panel is there. Type "a" into the search field; read
    ///   the list's most height and the surface's background.
    ///
    /// Expected:
    /// - 100 and the panel; 374 and colorNeutralBackground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CandidateList_KeepsTheOptionsOwn_AndDressesASearchFieldsList()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Length own;
        bool panel;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Column(
                        Fluent
                            .AutoComplete(
                                Signal.Create(string.Empty),
                                Signal.Create<IReadOnlyList<string>>(Fruits),
                                Item,
                                static s => s,
                                new AutoCompleteOptions<string> { MaxDropDownHeight = 100, Panel = static list => Box(list).TestId("panel") }
                            )
                            .Width(200)
                    ),
                Options(Light)
            )
        )
        {
            _ = app.PumpAndSettle();
            _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
            _ = app.Keyboard.Type("a");
            _ = app.PumpAndSettle();
            Element box = app.Find("panel");

            // The list, first in the column that holds the rows in place of the candidates too.
            own = app.Tree.Nodes.GetRef(First(app, First(app, box.Node))).Layout.Style.MaxHeight;
            panel = !box.IsNone;
        }

        await using HeadlessApp search = await HeadlessApp.StartAsync(
            () =>
            {
                var editing = new TextEditing();
                Element field = Fluent.SearchField(Signal.Create(string.Empty), new SearchFieldOptions { Editing = editing }).Width(200);
                return Column(
                    Fluent.CandidateList(
                        field,
                        Signal.Create<IReadOnlyList<string>>(Fruits),
                        Item,
                        static _ => { },
                        new CandidateListOptions<string>(editing)
                    )
                );
            },
            Options(Light)
        );
        _ = search.PumpAndSettle();
        _ = search.Focus(search.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = search.Keyboard.Type("a");
        _ = search.PumpAndSettle();
        NodeHandle surface = Surface(search);

        Assert.Equal((Length.Px(100), true), (own, panel));
        Assert.Equal(Length.Px(374), search.Tree.Nodes.GetRef(First(search, surface)).Layout.Style.MaxHeight);
        Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(search, surface).Background);
    }

    /// <summary>
    /// An editable combo box's open button is the chevron of the size's icon size in colorNeutralStrokeAccessible, and the button's
    /// look the app gives takes the dressed button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a small and a large Fluent auto-complete field with the open button, the large one's look keying
    ///   the button "open".
    ///
    /// Steps:
    /// - Read each button's color and its icon's width, and whether "open" is the large field's button.
    ///
    /// Expected:
    /// - colorNeutralStrokeAccessible both; 16 and 24; it is.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoComplete_OpenButton_IsTheChevron()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var fields = new Element[2];
        IReadOnlySignal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(Fruits);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                fields[0] = Fluent.AutoComplete(
                    Signal.Create(string.Empty),
                    items,
                    Item,
                    static s => s,
                    new AutoCompleteOptions<string> { DropDownButton = true },
                    size: InputSize.Small
                );
                fields[1] = Fluent.AutoComplete(
                    Signal.Create(string.Empty),
                    items,
                    Item,
                    static s => s,
                    new AutoCompleteOptions<string> { DropDownButton = true, DropDownButtonLook = static b => b.TestId("open") },
                    size: InputSize.Large
                );
                return Column(fields[0], fields[1]);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle[] buttons = [.. fields.Select(f => app.Tree.Nodes.GetRef(f.Node).LastChild)];

        Assert.All(buttons, b => Assert.Equal((Color?)c.ColorNeutralStrokeAccessible, VisualOf(app, b).Foreground));
        Assert.Equal([16f, 24f], buttons.Select(b => app.Tree.GetRect(First(app, b)).Width));
        Assert.Equal(buttons[1], app.Find("open").Node);
    }

    /// <summary>
    /// A large auto-complete field in Compact is 24 high as the others, though its chevron of 24 is higher than the room inside its
    /// border.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, in Compact, of a large Fluent auto-complete field with the open button.
    ///
    /// Steps:
    /// - Read the field's height, its chevron's width, and the middles of both.
    ///
    /// Expected:
    /// - 24 and 24, and the same middle.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoComplete_LargeInCompact_KeepsItsHeightAroundTheChevron()
    {
        Element field = default;
        IReadOnlySignal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(Fruits);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Compact, null)));
                var options = new AutoCompleteOptions<string> { DropDownButton = true };
                return Column(field = Fluent.AutoComplete(Signal.Create(string.Empty), items, Item, static s => s, options, size: InputSize.Large));
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle button = app.Tree.Nodes.GetRef(field.Node).LastChild;
        Rect icon = app.Tree.GetRect(First(app, button));

        Assert.Equal((24f, 24f), (app.Tree.GetRect(field.Node).Height, icon.Width));
        Assert.Equal(app.CenterOf(field).Y, app.CenterOf(new Element(app.Tree, First(app, button))).Y);
    }

    /// <summary>
    /// A chosen mention takes colorBrandForegroundLink, light and dark, and the app's own decorator takes the theme's place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent @ field of the four fruits; and one, dark, of the same; and one, light, whose decorator
    ///   colors nothing.
    ///
    /// Steps:
    /// - In each, focus the field, type "@b", and press Enter; read the colored runs of the field's text.
    ///
    /// Expected:
    /// - (0, 7) in the light colorBrandForegroundLink; in the dark one; none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MentionField_Mentions_TakeTheLinksColor()
    {
        Color light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors.ColorBrandForegroundLink;
        Color dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null).Colors.ColorBrandForegroundLink;
        TextDecorator none = static (string _, IReadOnlyList<AtomicRange> _, ref TextDecorationWriter _) => { };

        Assert.Equal([(0, 7, (Color?)light)], await Mention(Light, null));
        Assert.Equal([(0, 7, (Color?)dark)], await Mention(Dark, null));
        Assert.Empty(await Mention(Light, none));
    }

    /// <summary>
    /// A token field is Fluent's tag picker: 34 or 42 high (a least height of 32 or 40 with its border, which the input's room of 6 or
    /// 10 and the border make 34 or 42, as Fluent's), with room of 12 at both ends, the chips' group 2 from the text across and none
    /// down; its chips are filled tags of 20 or
    /// 24, 4 or 6 apart, with room of 6 or 8 above and below the row, the dismiss of 12 or 16, colorCompoundBrandForeground1Hover
    /// under the pointer, and the ring of the focus; in a filled-darker box, outline tags. A chip the app makes takes the dressed
    /// dismiss.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium token field holding "apple" and "banana", a large filled-darker one holding "apple", and
    ///   a medium one holding "apple" whose chip the app makes as a box keyed "chip" around the dismiss.
    ///
    /// Steps:
    /// - Read each box's height, padding, and gaps across and down, the chips' heights, backgrounds, borders, and focus rings, the rows' padding and gap,
    ///   the dismisses' widths and hover colors, and the app's chip's dismiss.
    ///
    /// Expected:
    /// - 34 and 42, 12 at both ends, 2 across and 0 down; 20 and 24; colorNeutralBackground3 with colorTransparentStroke, and colorSubtleBackground with
    ///   colorNeutralStroke1; the ring of 2; 6 and 4, 8 and 6; 12 + 2 + 5 and 16 + 2 + 5, colorCompoundBrandForeground1Hover; the
    ///   app's chip holds a dressed dismiss.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TokenField_IsFluentsTagPicker()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = theme.Colors;
        var fields = new Element[3];
        IReadOnlySignal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(Fruits);
        var options = new TokenFieldOptions<string> { NameOf = static s => s };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                fields[0] = Fluent.TokenField(Signal.Create<IReadOnlyList<string>>(["apple", "banana"]), items, Item, static s => s, options);
                fields[1] = Fluent.TokenField(
                    Signal.Create<IReadOnlyList<string>>(["apple"]),
                    items,
                    Item,
                    static s => s,
                    options,
                    InputAppearance.FilledDarker,
                    TokenFieldSize.Large
                );
                fields[2] = Fluent.TokenField(
                    Signal.Create<IReadOnlyList<string>>(["apple"]),
                    items,
                    Item,
                    static s => s,
                    options with
                    {
                        Chip = static (_, remove) => Box(remove).TestId("chip"),
                    }
                );
                return Column(fields[0], fields[1], fields[2]).Width(300);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle[] chipRows = [.. fields.Select(f => First(app, f.Node))];
        NodeHandle medium = First(app, chipRows[0]);
        NodeHandle large = First(app, chipRows[1]);
        NodeHandle mediumDismiss = app.Tree.Nodes.GetRef(medium).LastChild;
        NodeHandle largeDismiss = app.Tree.Nodes.GetRef(large).LastChild;
        InnerRing ring = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick);

        Assert.Equal([34f, 42f], fields.Take(2).Select(f => app.Tree.GetRect(f.Node).Height));
        Assert.All(fields.Take(2), f => Assert.Equal((12f, 12f), (PaddingOf(app, f.Node).Left, PaddingOf(app, f.Node).Right)));
        Assert.All(fields.Take(2), f => Assert.Equal((2f, 0f), GapsOf(app, f.Node)));
        Assert.Equal((20f, 24f), (app.Tree.GetRect(medium).Height, app.Tree.GetRect(large).Height));
        Assert.Equal(
            ((Paint?)c.ColorNeutralBackground3, (Paint?)c.ColorTransparentStroke),
            (VisualOf(app, medium).Background, VisualOf(app, medium).BorderPaint)
        );
        Assert.Equal(
            ((Paint?)c.ColorSubtleBackground, (Paint?)c.ColorNeutralStroke1),
            (VisualOf(app, large).Background, VisualOf(app, large).BorderPaint)
        );
        Assert.Equal(ring, VisualOf(app, medium).States!.Focus!.FocusVisible!.Value.InnerRing);
        Assert.Equal((6f, 8f), (PaddingOf(app, chipRows[0]).Top, PaddingOf(app, chipRows[1]).Top));
        Assert.Equal((12f + 2 + 5, 16f + 2 + 5), (app.Tree.GetRect(mediumDismiss).Width, app.Tree.GetRect(largeDismiss).Width));
        Assert.Equal(4f, app.Tree.GetRect(app.Tree.Nodes.GetRef(medium).NextSibling).X - app.Tree.GetRect(medium).X - app.Tree.GetRect(medium).Width);
        Assert.Equal((Color?)c.ColorCompoundBrandForeground1Hover, VisualOf(app, mediumDismiss).States!.Hovered!.Value.Foreground);
        NodeHandle appDismiss = First(app, app.Find("chip").Node);
        Assert.Equal((Color?)c.ColorCompoundBrandForeground1Hover, VisualOf(app, appDismiss).States!.Hovered!.Value.Foreground);
    }

    /// <summary>
    /// The frames that draw the open list as the pointer moves over its rows, their hovered looks and the selected row's ring,
    /// allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent auto-complete field of four fruits with no filter, its list open by typing "x".
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs: before each, unmeasured, move the pointer over the first row, or
    ///   the second on every other run, and press Shift on every fourth; the run pumps 16 ms.
    ///
    /// Expected:
    /// - The frames allocate nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CandidateList_HoverFrames_AllocateNothing()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent.AutoComplete(Signal.Create(string.Empty), Signal.Create<IReadOnlyList<string>>(Fruits), Item, static s => s).Width(200)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Type("x");
        _ = app.PumpAndSettle();
        (int, int)[] centers = [.. Shown(app).Select(app.CenterOf)];

        _ = PerformanceAssert.DoesNotAllocate(
            100,
            i =>
            {
                (int x, int y) = centers[((i % 2) + 2) % 2];
                app.Pointer.Move(x, y);
                if (((i % 4) + 4) % 4 == 0)
                {
                    _ = app.Keyboard.Press(Key.LeftShift);
                }
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The search field with its dismiss, in the light, dark, and high-contrast themes, matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 320 by 120 in the locale "en" drawn by WARP, in the variant's appearance, of a search field holding
    ///   "fruit", focused, and one with the placeholder "Search".
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-search-light.png, fluent-search-dark.png, or fluent-search-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-search-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-search-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-search-high-contrast.png")]
    public async Task SearchField_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.SearchField(Signal.Create("fruit")),
                        Fluent.SearchField(Signal.Create(string.Empty), new SearchFieldOptions { Placeholder = "Search" })
                    )
                    .Padding(16)
                    .Gap(8)
                    .Width(288),
            GoldenOptions(variant, 320, 120)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.SearchBox)[0]);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The auto-complete field's open list, its first row selected with the ring and the pointer over the second, in the light, dark,
    /// and high-contrast themes, matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 320 by 260 in the locale "en" drawn by WARP, in the variant's appearance, of an editable combo box of four
    ///   fruits filtered by their start, focused.
    ///
    /// Steps:
    /// - Press Shift and type "a"; move the pointer over the second row without pressing; settle; compare the frame with the
    ///   golden.
    ///
    /// Expected:
    /// - The frame matches fluent-autocomplete-light.png, fluent-autocomplete-dark.png, or fluent-autocomplete-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-autocomplete-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-autocomplete-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-autocomplete-high-contrast.png")]
    public async Task AutoComplete_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        string[] fruits = ["apple", "apricot", "avocado", "banana"];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.AutoComplete(
                            Signal.Create(string.Empty),
                            Signal.Create<IReadOnlyList<string>>(fruits),
                            Item,
                            static s => s,
                            new AutoCompleteOptions<string>
                            {
                                Filter = ByStart,
                                DropDownButton = true,
                                Placeholder = "Fruit",
                            }
                        )
                    )
                    .Padding(16)
                    .Width(240),
            GoldenOptions(variant, 320, 260)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Press(Key.LeftShift);
        _ = app.Keyboard.Type("a");
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(Shown(app)[1]);
        app.Pointer.Move(x, y);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The auto-complete field's rows in place of the candidates are options that cannot be chosen, of the candidates' shape: no hover
    /// and no press background, no hand, in colorNeutralForeground3 (design §13.1, "文字の入力の組", "2 つの行の見た目").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in the light theme of two auto-complete fields of four fruits filtered by their start, 120 wide; the second
    ///   loads.
    ///
    /// Steps:
    /// - In each, focus the field, press Shift, and type "z" (and settle past the wait in the second); read the look of the option
    ///   around the text "No results found" or "Loading…", and of its row.
    ///
    /// Expected:
    /// - Each: padding 8, 6, 8, 6, corners 4, colorNeutralForeground3, no hover and no press look, the arrow; a row with a border of
    ///   1 above and below.
    /// </remarks>
    /// <param name="loads">Whether the row is the loading row.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RowInPlaceOfTheCandidates_IsAnOptionThatCannotBeChosen(bool loads)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent
                        .AutoComplete(
                            Signal.Create(string.Empty),
                            Signal.Create<IReadOnlyList<string>>(Fruits),
                            Item,
                            static s => s,
                            new AutoCompleteOptions<string> { Filter = ByStart, Loading = loads ? Signal.Create(true) : null }
                        )
                        .Width(120)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Press(Key.LeftShift);
        _ = app.Keyboard.Type("z");
        _ = app.PumpAndSettle();

        NodeHandle text = app.FindByRole(SemanticsRole.Text, loads ? "Loading…" : "No results found")[0].Node;
        NodeHandle option = app.Tree.Nodes.GetRef(text).Parent;
        NodeHandle row = app.Tree.Nodes.GetRef(option).Parent;
        NodeVisual visual = VisualOf(app, option);
        Edges padding = PaddingOf(app, option);
        Edges border = app.Tree.Nodes.GetRef(row).Layout.Border;
        Assert.Equal((8f, 6f, 8f, 6f), (padding.Left, padding.Top, padding.Right, padding.Bottom));
        Assert.Equal((new CornerRadii(4), (Color?)c.ColorNeutralForeground3), (visual.Radii, visual.Foreground));
        Assert.Null(visual.States?.Hovered);
        Assert.Null(visual.States?.Pressed);
        Assert.NotEqual(CursorKind.Hand, app.Tree.Nodes.GetRef(option).Input?.Cursor);
        Assert.Equal((0f, 1f, 0f, 1f), (border.Left, border.Top, border.Right, border.Bottom));
    }

    /// <summary>
    /// The auto-complete field's open list with "No results found" or the loading row, in the light, dark, and high-contrast
    /// themes, matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 320 by 200 in the locale "en" drawn by WARP, in the variant's appearance, of an editable combo box of four
    ///   fruits filtered by their start, focused; for the loading row, one that loads.
    ///
    /// Steps:
    /// - Press Shift and type "z"; settle, past the wait of the loading row; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches the golden of the variant and the row.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="loads">Whether the row is the loading row.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, false, "fluent-autocomplete-no-results-light.png")]
    [InlineData(ThemeVariant.Dark, false, "fluent-autocomplete-no-results-dark.png")]
    [InlineData(ThemeVariant.HighContrast, false, "fluent-autocomplete-no-results-high-contrast.png")]
    [InlineData(ThemeVariant.Light, true, "fluent-autocomplete-loading-light.png")]
    [InlineData(ThemeVariant.Dark, true, "fluent-autocomplete-loading-dark.png")]
    [InlineData(ThemeVariant.HighContrast, true, "fluent-autocomplete-loading-high-contrast.png")]
    public async Task AutoCompleteRowInPlaceOfTheCandidates_EachVariant_MatchesItsGolden(ThemeVariant variant, bool loads, string golden)
    {
        string[] fruits = ["apple", "apricot", "avocado", "banana"];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.AutoComplete(
                            Signal.Create(string.Empty),
                            Signal.Create<IReadOnlyList<string>>(fruits),
                            Item,
                            static s => s,
                            new AutoCompleteOptions<string>
                            {
                                Filter = ByStart,
                                DropDownButton = true,
                                Placeholder = "Fruit",
                                Loading = loads ? Signal.Create(true) : null,
                            }
                        )
                    )
                    .Padding(16)
                    .Width(240),
            GoldenOptions(variant, 320, 200)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Press(Key.LeftShift);
        _ = app.Keyboard.Type("z");
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The @ field with a chosen mention and its list open at the next word, in the light, dark, and high-contrast themes, matches
    /// its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 360 by 260 in the locale "en" drawn by WARP, in the variant's appearance, of a Fluent @ field of four
    ///   names, focused.
    ///
    /// Steps:
    /// - Press Shift, type "Hi @a", press Enter, type "and @"; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-mention-light.png, fluent-mention-dark.png, or fluent-mention-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-mention-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-mention-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-mention-high-contrast.png")]
    public async Task MentionField_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        string[] names = ["Aiko", "Ben", "Chen", "Dana"];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.MentionField(
                            Signal.Create(string.Empty),
                            Signal.Create<IReadOnlyList<string>>(names),
                            Item,
                            static s => "@" + s,
                            new MentionFieldOptions<string>
                            {
                                Filter = static (word, n) => n.StartsWith(word[1..], StringComparison.OrdinalIgnoreCase),
                            }
                        )
                    )
                    .Padding(16)
                    .Width(328),
            GoldenOptions(variant, 360, 260)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Press(Key.LeftShift);
        _ = app.Keyboard.Type("Hi @a");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.Keyboard.Type("and @");
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    /// <summary>
    /// The token field's chips, one of them focused, in a medium and a large field, in the light, dark, and high-contrast themes,
    /// matches its golden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 360 by 150 in the locale "en" drawn by WARP, in the variant's appearance, of a medium token field holding
    ///   three fruits, whose last chip has the focus, and a large filled-darker one holding two with the placeholder "Fruit".
    ///
    /// Steps:
    /// - Focus the first field's text and press Backspace; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-token-light.png, fluent-token-dark.png, or fluent-token-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-token-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-token-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-token-high-contrast.png")]
    public async Task TokenField_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        IReadOnlySignal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(Fruits);
        var options = new TokenFieldOptions<string> { NameOf = static s => s };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.TokenField(Signal.Create<IReadOnlyList<string>>(["apple", "banana", "cherry"]), items, Item, static s => s, options),
                        Fluent.TokenField(
                            Signal.Create<IReadOnlyList<string>>(["apple", "apricot"]),
                            items,
                            Item,
                            static s => s,
                            options with
                            {
                                Placeholder = "Fruit",
                            },
                            InputAppearance.FilledDarker,
                            TokenFieldSize.Large
                        )
                    )
                    .Padding(16)
                    .Gap(12)
                    .Width(328),
            GoldenOptions(variant, 360, 150)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
        _ = app.Keyboard.Press(Key.Back);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static Element Item(IReadOnlySignal<string> s) => Elements.Text(() => s.Get());

    private static HeadlessOptions GoldenOptions(ThemeVariant variant, int width, int height) =>
        Options(
            variant switch
            {
                ThemeVariant.Light => Light,
                ThemeVariant.Dark => Dark,
                _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
            }
        ) with
        {
            SupportedLocales = [CldrLocales.En],
            Width = width,
            Height = height,
            Renderer = () => new WarpRenderer(),
        };

    // Types "@b" into a Fluent @ field of the four fruits and chooses "banana"; returns the colored runs of its text.
    private static async Task<(int, int, Color?)[]> Mention(SystemAppearance os, TextDecorator? decorate)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent
                        .MentionField(
                            Signal.Create(string.Empty),
                            Signal.Create<IReadOnlyList<string>>(Fruits),
                            Item,
                            static s => "@" + s,
                            new MentionFieldOptions<string>
                            {
                                Filter = static (word, f) => f.StartsWith(word[1..], StringComparison.Ordinal),
                                Decorate = decorate,
                            }
                        )
                        .Width(300)
                ),
            Options(os)
        );
        _ = app.PumpAndSettle();
        Element field = app.FindByRole(SemanticsRole.ComboBox)[0];
        _ = app.Focus(field);
        _ = app.Keyboard.Type("@b");
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        TextLeaf leaf = LeafOf(app, field.Node)!;
        return leaf.Ranges is not { } ranges
            ? []
            : [.. ranges.Paint.ToArray().Where(run => run.Color is not null).Select(run => (run.Start, run.Length, run.Color))];
    }

    // The surface of the open popup's list: the box inside the box that casts the ambient shadow.
    private static NodeHandle Surface(HeadlessApp app)
    {
        NodeHandle content = First(app, First(app, app.Popups[^1].Node));
        return First(app, content);
    }

    // The rows of the open list that show a candidate.
    private static Element[] Shown(HeadlessApp app) =>
        [.. app.FindByRole(SemanticsRole.ListBoxItem).Where(row => !app.Tree.Nodes.GetRef(row.Node).Layout.Style.Hidden)];

    private static InnerRing? SelectedRing(HeadlessApp app, Element row) => VisualOf(app, row.Node).States!.Rare!.Selected!.Value.InnerRing;

    private static TextLeaf? LeafOf(HeadlessApp app, NodeHandle node)
    {
        if (app.Tree.Nodes.GetRef(node).Text is { } leaf)
        {
            return leaf;
        }

        for (NodeHandle child = First(app, node); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (LeafOf(app, child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static Edges PaddingOf(HeadlessApp app, NodeHandle node) => EdgeInsets.ResolveOrZero(app.Tree.Nodes.GetRef(node).Layout.Style.Padding, 0);

    private static (float Across, float Down) GapsOf(HeadlessApp app, NodeHandle node)
    {
        FlexProps props = ((LayoutAlgorithm.Flex)app.Tree.Nodes.GetRef(node).Layout.Style.Algorithm).Props;
        return (props.ColumnGap.ResolveOrZero(0), props.RowGap.ResolveOrZero(0));
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
