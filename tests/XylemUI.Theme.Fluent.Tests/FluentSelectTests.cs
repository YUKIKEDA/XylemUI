using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using Drawn = XylemUI.Theme.Fluent.Tests.FluentInputTests.Drawn;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent select (Issue #1570, design §13.1, "Fluent の Select"): its box by appearance, size, and state, its placeholder, its open
// list, and the goldens. The expected values are Fluent v9's at microsoft/fluentui f9720c35, read through the theme's tokens.
public sealed class FluentSelectTests
{
    private static readonly string[] Fruits = ["apple", "banana", "cherry", "date"];

    // Windows' black high-contrast theme, for the golden images, as the text inputs' goldens take it.
    internal static readonly HighContrastColors Black = new(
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
    /// The box takes the Dropdown's height, room, text, and chevron in each size, is at least 250 wide, and grows with a value
    /// higher than a line; Compact makes it 24 high.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a small, a medium, and a large select of "apple", and a medium one whose value is a box 40 high;
    ///   in the standard density, and in Compact.
    ///
    /// Steps:
    /// - Read each box's height and width, where its value's room starts, how far the chevron's end is from the box's end and its
    ///   start from the value's room, the chevron's width and color, and the text's size and height.
    ///
    /// Expected:
    /// - Standard: 24, 32, 40, and 52 (40 with 5 above and below and the border); Compact: 24 for the three. 250 wide.
    ///   Room of 8, 12, and 18 before the value and 6, 10, and 12 after the chevron, the small size's in Compact; between them,
    ///   standard, 4, 4, and 12. Chevrons of 16, 20, and 24 in colorNeutralStrokeAccessible. Text of 12 on 16, 14 on 20, and 16 on 22:
    ///   caption1, body1, and body2.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task Box_EachSize_TakesTheDropdowns(Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        InputSize[] sizes = [InputSize.Small, InputSize.Medium, InputSize.Large];
        var boxes = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                for (int i = 0; i < 3; i++)
                {
                    boxes[i] = Fluent.Select(Signal.Create("apple"), Fruits, Item, size: sizes[i]);
                }

                boxes[3] = Fluent.Select(Signal.Create("apple"), Fruits, static _ => Box().Width(20).Height(40));
                return Column(boxes).AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Rect[] rects = [.. boxes.Select(b => app.Tree.GetRect(b.Node))];
        Rect[] chevrons = [.. boxes.Select(b => app.Tree.GetRect(Last(app, b.Node)))];
        float[] before = [.. boxes.Select(b => app.Tree.GetRect(First(app, b.Node)).X + PaddingOf(app, First(app, b.Node)).Left - 1)];
        float[] between = [.. boxes.Zip(chevrons, (b, icon) => icon.X - EndOfValue(app, First(app, b.Node)))];
        TextStyle[] texts = [.. boxes.Take(3).Select(b => app.Tree.TextStyleOf(Texts(app, b.Node)[0]))];
        float[] after = [.. rects.Zip(chevrons, (box, icon) => box.Width - 1 - icon.X - icon.Width)];

        Assert.All(rects, r => Assert.Equal(250f, r.Width));
        Assert.Equal([16f, 20f, 24f], chevrons.Take(3).Select(r => r.Width));
        Assert.All(boxes, b => Assert.Equal((Color?)c.ColorNeutralStrokeAccessible, VisualOf(app, Last(app, b.Node)).Foreground));
        Assert.Equal([12f, 14f, 16f], texts.Select(t => t.Size));
        Assert.Equal([16f, 20f, 22f], boxes.Take(3).Select(b => app.Tree.GetRect(Texts(app, b.Node)[0]).Height));
        if (density == Density.Standard)
        {
            Assert.Equal([24f, 32f, 40f, 52f], rects.Select(r => r.Height));
            Assert.Equal([8f, 12f, 18f, 12f], before);
            Assert.Equal([4f, 4f, 12f, 4f], between);
            Assert.Equal([6f, 10f, 12f, 10f], after);
        }
        else
        {
            Assert.Equal([24f, 24f, 24f], rects.Take(3).Select(r => r.Height));
            Assert.Equal([8f, 8f, 8f, 8f], before);
            Assert.Equal([6f, 6f, 6f, 6f], after);
        }
    }

    /// <summary>
    /// The frame draws the chevron in colorNeutralStrokeAccessible while the box is enabled, and the value and the chevron in
    /// colorNeutralForegroundDisabled while the box is disabled, by its own mark or by an ancestor's (Issue #1658; Fluent's expand
    /// icon, useDropdownStyles.styles.ts lines 228 to 262).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of three selects of "apple": one enabled, one disabled, and one in a disabled column.
    ///
    /// Steps:
    /// - Settle; read the color of the glyphs the frame drew in each box's value and chevron.
    ///
    /// Expected:
    /// - The enabled chevron in colorNeutralStrokeAccessible and its value in colorNeutralForeground1; both others' value and chevron
    ///   in colorNeutralForegroundDisabled, in light, dark, and high contrast.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Disabled_TheValueAndTheChevron_DrawInTheDisabledColor(ThemeVariant variant)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
        Element enabled = default;
        Element own = default;
        Element below = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        enabled = Fluent.Select(Signal.Create("apple"), Fruits, Item),
                        own = Fluent.Select(Signal.Create("apple"), Fruits, Item).Disabled(true),
                        Column(below = Fluent.Select(Signal.Create("apple"), Fruits, Item)).Disabled(true)
                    )
                    .Gap(8)
                    .Width(200),
            Options(os) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        Assert.Equal(
            (c.ColorNeutralForeground1, c.ColorNeutralStrokeAccessible),
            (FluentStateGroupTests.GlyphIn(app, First(app, enabled.Node)), FluentStateGroupTests.GlyphIn(app, Last(app, enabled.Node)))
        );
        Assert.All([own, below], box =>
            Assert.Equal(
                (c.ColorNeutralForegroundDisabled, c.ColorNeutralForegroundDisabled),
                (FluentStateGroupTests.GlyphIn(app, First(app, box.Node)), FluentStateGroupTests.GlyphIn(app, Last(app, box.Node)))
            )
        );
    }

    /// <summary>
    /// Each appearance has the Dropdown's background, border, and corners; only the outline one's border changes with the pointer, the
    /// press, and the focus, also while the list is open; a disabled box loses its background, and its value and chevron take the
    /// disabled color.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a select of each of the four appearances.
    ///
    /// Steps:
    /// - Read each box's background, border, corners, and the border of its hovered, pressed, open, and focused looks, and its and its
    ///   parts' disabled looks.
    ///
    /// Expected:
    /// - Outline: colorNeutralBackground1, colorNeutralStroke1, its hover, and its press for the other three, corners of 4.
    ///   Underline: no background, a bottom border of colorNeutralStrokeAccessible in every state, corners of 0. Filled:
    ///   colorNeutralBackground3 or 1, colorTransparentStroke in every state, corners of 4. Disabled: colorTransparentBackground,
    ///   colorNeutralStrokeDisabled, and colorNeutralForegroundDisabled for the value and the chevron.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Box_EachAppearance_TakesTheDropdownsColors()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        (InputAppearance Appearance, Color Background, Color Idle, Color Hover, Color Press, float Radius, float Side)[] cases =
        [
            (
                InputAppearance.Outline,
                c.ColorNeutralBackground1,
                c.ColorNeutralStroke1,
                c.ColorNeutralStroke1Hover,
                c.ColorNeutralStroke1Pressed,
                4,
                1
            ),
            (
                InputAppearance.Underline,
                c.ColorTransparentBackground,
                c.ColorNeutralStrokeAccessible,
                c.ColorNeutralStrokeAccessible,
                c.ColorNeutralStrokeAccessible,
                0,
                0
            ),
            (
                InputAppearance.FilledDarker,
                c.ColorNeutralBackground3,
                c.ColorTransparentStroke,
                c.ColorTransparentStroke,
                c.ColorTransparentStroke,
                4,
                1
            ),
            (
                InputAppearance.FilledLighter,
                c.ColorNeutralBackground1,
                c.ColorTransparentStroke,
                c.ColorTransparentStroke,
                c.ColorTransparentStroke,
                4,
                1
            ),
        ];
        var boxes = new Element[cases.Length];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < boxes.Length; i++)
                {
                    boxes[i] = Fluent.Select(Signal.Create("apple"), Fruits, Item, appearance: cases[i].Appearance);
                }

                return Column(boxes);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        for (int i = 0; i < boxes.Length; i++)
        {
            NodeVisual box = Visual(app, boxes[i]);
            var states = box.States!;
            Edges border = app.Tree.Nodes.GetRef(boxes[i].Node).Layout.Border;
            Assert.Equal(((Paint?)cases[i].Background, (Paint?)cases[i].Idle), (box.Background, box.BorderPaint));
            Assert.Equal((new CornerRadii(cases[i].Radius), cases[i].Side, 1f), (box.Radii, border.Top, border.Bottom));
            Assert.Equal(
                ((Paint?)cases[i].Hover, (Paint?)cases[i].Press, (Paint?)cases[i].Press, (Paint?)cases[i].Press),
                (
                    states.Hovered!.Value.BorderPaint,
                    states.Pressed!.Value.BorderPaint,
                    states.Rare!.Open!.Value.BorderPaint,
                    states.Focus!.FocusWithin!.Value.BorderPaint
                )
            );
            PaintStyle disabled = states.Disabled!.Value;
            Assert.Equal(((Paint?)c.ColorTransparentBackground, (Paint?)c.ColorNeutralStrokeDisabled), (disabled.Background, disabled.BorderPaint));
            Assert.All([First(app, boxes[i].Node), Last(app, boxes[i].Node)], part =>
                Assert.Equal((Color?)c.ColorNeutralForegroundDisabled, VisualOf(app, part).States!.Disabled!.Value.Foreground)
            );
        }
    }

    /// <summary>
    /// The placeholder shows in colorNeutralForeground4 while the value is null and null is none of the options, and the value's look
    /// takes its place, also when null becomes an option.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent select of a null value over a signal of the fruits, with the placeholder "Pick", whose
    ///   item writes "none" for null.
    ///
    /// Steps:
    /// - Read the box's shown texts and the first one's color and opacity. Set the value to "banana"; read the texts. Set it to null
    ///   and put null among the options; read the texts.
    ///
    /// Expected:
    /// - "Pick" in colorNeutralForeground4 at full opacity; "banana"; "none".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placeholder_ShowsWhileNoOptionIsTheValue()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<string?> value = Signal.Create<string?>(null);
        Signal<IReadOnlyList<string?>> options = Signal.Create<IReadOnlyList<string?>>(Fruits);
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    box = Fluent.Select(value, options, static s => Elements.Text(s ?? "none"), new SelectOptions<string?> { Placeholder = "Pick" })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        List<NodeHandle> texts = Texts(app, box.Node);
        string[] first = [.. texts.Select(t => TextOf(app, t))];
        NodeVisual hint = VisualOf(app, texts[0]);
        value.Set("banana");
        _ = app.PumpAndSettle();
        string[] chosen = [.. Texts(app, box.Node).Select(t => TextOf(app, t))];
        value.Set(null);
        options.Set([null, .. Fruits]);
        _ = app.PumpAndSettle();
        string[] listed = [.. Texts(app, box.Node).Select(t => TextOf(app, t))];

        Assert.Equal(["Pick"], first);
        Assert.Equal((c.ColorNeutralForeground4, 1f), (hint.Foreground, hint.Opacity));
        Assert.Equal(["banana"], chosen);
        Assert.Equal(["none"], listed);
    }

    /// <summary>
    /// The box takes the size and the error of the Fluent field around it: a red border, its bottom edge included, while neither the
    /// box nor its list has the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a large Fluent field whose message is an error, around a Fluent select.
    ///
    /// Steps:
    /// - Read the box's height and borders and draw its draw function. Open the list with F4 on the focused box; settle and draw
    ///   again.
    ///
    /// Expected:
    /// - 40; colorPaletteRedBorder2 at rest and hovered, colorNeutralStroke1Pressed open; nothing drawn over it; open, the edge of
    ///   colorNeutralStrokeAccessiblePressed and the line of colorCompoundBrandStroke.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAFieldShowingAnError_HasARedBorder_UntilItOpens()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.Field(
                    Elements.Text("Fruit"),
                    () => box = Fluent.Select(Signal.Create("apple"), Fruits, Item),
                    new FieldOptions { Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "Wrong")) },
                    size: FieldSize.Large
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeVisual look = Visual(app, box);
        (Paint?, Paint?, Paint?) borders = (look.BorderPaint, look.States!.Hovered!.Value.BorderPaint, look.States.Rare!.Open!.Value.BorderPaint);
        List<Drawn> error = FluentInputTests.DrawBox(app, box.Node);
        _ = app.Focus(box);
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();

        Assert.Equal(40f, app.Tree.GetRect(box.Node).Height);
        Assert.Equal(((Paint?)c.ColorPaletteRedBorder2, (Paint?)c.ColorPaletteRedBorder2, (Paint?)c.ColorNeutralStroke1Pressed), borders);
        Assert.Empty(error);
        Assert.Equal(
            [c.ColorNeutralStrokeAccessiblePressed, c.ColorCompoundBrandStroke],
            FluentInputTests.DrawBox(app, box.Node).ConvertAll(d => d.Color)
        );
    }

    /// <summary>
    /// The line of the focus stays while the list is open, whose rows hold the focus, and after a choice; it leaves when Tab closes
    /// the list and moves on, and it shows while a box without the focus is opened.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent select and a button after it.
    ///
    /// Steps:
    /// - Focus the box; press F4; press Down and Enter; press F4 and Tab. Focus the button and click the box; settle and draw the
    ///   box's draw function after each step.
    ///
    /// Expected:
    /// - The line of colorCompoundBrandStroke at full width after each but Tab, and after Tab the edge of
    ///   colorNeutralStrokeAccessible alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusLine_StaysWhileTheListIsOpen()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element box = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(box = Fluent.Select(Signal.Create("apple"), Fruits, Item), other = Primitive.Button(Elements.Text("B"), static () => { })),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        var drawn = new List<Color[]>();
        void Read()
        {
            _ = app.PumpAndSettle();
            drawn.Add([.. FluentInputTests.DrawBox(app, box.Node).Where(static d => d.Scale == 1).Select(static d => d.Color)]);
        }

        _ = app.Focus(box);
        Read();
        _ = app.Keyboard.Press(Key.F4);
        Read();
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Keyboard.Press(Key.Enter);
        Read();
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.Tab);
        app.Pointer.Move(700, 500);
        Read();
        _ = app.Focus(other);
        app.Pointer.Click(box);
        Read();

        Assert.Equal([true, true, true, false, true], drawn.Select(colors => colors.Contains(c.ColorCompoundBrandStroke)));
        Assert.Equal([c.ColorNeutralStrokeAccessible], drawn[3]);
    }

    /// <summary>
    /// The open list is Fluent's listbox, as wide as the box and 2 below it, whose options have a checkmark before the content
    /// that shows on the value's, the ring of the focus after a key, and no hover on the one that cannot be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent select of "banana" over four fruits, 300 wide, with "cherry" not enabled.
    ///
    /// Steps:
    /// - Focus the box and press F4; read the surface's look, width, and place; each option's checkmark's opacity
    ///   and place, padding, height, color, cursor, and hovered and pressed backgrounds; the rows' rings; and the focused row's state.
    ///
    /// Expected:
    /// - colorNeutralBackground1, corners 4, 300 wide, 34 down. The checkmarks 16 wide, 6 from the option's start, the content 6 after it;
    ///   opacity 0, 1, 0, 0. Options 32 high with a padding of 8 and 6; colorNeutralForeground1 with
    ///   colorNeutralBackground1Hover and Pressed, and for "cherry" colorNeutralForegroundDisabled with neither. The hand over
    ///   each but "cherry", which has the arrow. The ring of 2, and the
    ///   second row FocusVisible.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task List_IsFluentsListbox_WithTheCheckmarkOnTheValue()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    box = Fluent
                        .Select(Signal.Create("banana"), Fruits, Item, new SelectOptions<string> { Enabled = static f => f != "cherry" })
                        .Width(300)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(box);
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        NodeHandle surface = Surface(app);
        NodeVisual look = VisualOf(app, surface);
        Element[] rows = app.FindByRole(SemanticsRole.ListBoxItem).ToArray();
        NodeHandle[] options = [.. rows.Select(r => First(app, r.Node))];
        NodeHandle[] marks = [.. options.Select(o => First(app, o))];
        InnerRing ring = ButtonLooks.FocusRing(light, light.Sizes.StrokeWidths.StrokeWidthThick);

        Assert.Equal(((Paint?)c.ColorNeutralBackground1, new CornerRadii(4)), (look.Background, look.Radii));
        Assert.Equal((300f, 34f), (app.Tree.GetRect(surface).Width, app.Tree.GetRect(First(app, app.Popups[^1].Node)).Y));
        Assert.Equal([0f, 1f, 0f, 0f], marks.Select(m => VisualOf(app, m).Opacity));
        Assert.All(marks, m =>
        {
            Rect mark = app.Tree.GetRect(m);
            Assert.Equal((6f, 16f), (mark.X, mark.Width));
            Assert.Equal(28f, app.Tree.GetRect(app.Tree.Nodes.GetRef(m).NextSibling).X);
        });
        Assert.All(options, o =>
        {
            Edges padding = PaddingOf(app, o);
            Assert.Equal((8f, 6f, 8f, 6f), (padding.Left, padding.Top, padding.Right, padding.Bottom));
            Assert.Equal(32f, app.Tree.GetRect(o).Height);
        });
        Assert.Equal(
            [c.ColorNeutralForeground1, c.ColorNeutralForeground1, c.ColorNeutralForegroundDisabled, c.ColorNeutralForeground1],
            options.Select(o => VisualOf(app, o).Foreground!.Value)
        );
        Paint? hover = c.ColorNeutralBackground1Hover;
        Paint? press = c.ColorNeutralBackground1Pressed;
        Assert.Equal(
            [(hover, press), (hover, press), (null, null), (hover, press)],
            options.Select(o => (VisualOf(app, o).States?.Hovered?.Background, VisualOf(app, o).States?.Pressed?.Background))
        );
        Assert.Equal(
            [CursorKind.Hand, CursorKind.Hand, CursorKind.Arrow, CursorKind.Hand],
            options.Select(o => app.Tree.Nodes.GetRef(o).Input!.Cursor!.Value)
        );
        Assert.All(rows, r => Assert.Equal(ring, VisualOf(app, r.Node).States!.Focus!.FocusVisible!.Value.InnerRing));
        Assert.Equal([false, true, false, false], rows.Select(r => (app.Tree.Nodes.GetRef(r.Node).Pseudo & PseudoState.FocusVisible) != 0));
    }

    /// <summary>
    /// A long list scrolls in a surface of four fifths of the window's height, and PageDown moves by what shows; a height, a panel,
    /// and a least width the app gives win over the theme's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 by 300, light, of a Fluent select of 40 options; the same below a
    ///   box 260 high; the first with a height of 1,000; and one, 800 by 600, of the same whose options give a height of 100 and a
    ///   panel that wraps the list in a box keyed "panel", with a least width of 80 and a width of 100.
    ///
    /// Steps:
    /// - Open each with F4 on the focused box. In the first read the surface's height, press PageDown, read the focused
    ///   row, press PageDown and PageUp, and read it again. In the second read the list's bottom and the box's top. In the third read
    ///   the surface's height. In the fourth read the list's most height and the box's width.
    ///
    /// Expected:
    /// - The surface 240 high, the seventh row (234 of rows of 34) focused, both times; the
    ///   list's bottom 2 above the box; 300, the window's; 100 in the panel, and 100 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task List_StaysInTheWindow_AndKeepsTheOptionsOwn()
    {
        string[] many = [.. Enumerable.Range(0, 40).Select(static i => $"o{i}")];
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Column(Fluent.Select(Signal.Create("o0"), many, Item)),
                Options(Light) with
                {
                    Width = 400,
                    Height = 300,
                }
            )
        )
        {
            Open(app);
            Rect surface = app.Tree.GetRect(Surface(app));
            _ = app.Keyboard.Press(Key.PageDown);
            _ = app.PumpAndSettle();
            int focused = app.FindByRole(SemanticsRole.ListBoxItem).ToList().FindIndex(r => r.Node == app.Tree.MainWindow.Focus.Focused);

            _ = app.Keyboard.Press(Key.PageDown);
            _ = app.PumpAndSettle();
            _ = app.Keyboard.Press(Key.PageUp);
            _ = app.PumpAndSettle();
            int back = app.FindByRole(SemanticsRole.ListBoxItem).ToList().FindIndex(r => r.Node == app.Tree.MainWindow.Focus.Focused);

            Assert.Equal(240f, surface.Height, 0.01f);
            Assert.Equal((6, 6), (focused, back));
        }

        Element low = default;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Column(Box().Height(260), low = Fluent.Select(Signal.Create("o0"), many, Item)),
                Options(Light) with
                {
                    Width = 400,
                    Height = 300,
                }
            )
        )
        {
            Open(app);
            Rect surface = app.Tree.GetRect(First(app, app.Popups[^1].Node));
            Assert.Equal(app.Tree.GetRect(low.Node).Y - 2, surface.Y + surface.Height, 0.01f);
        }

        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () => Column(Fluent.Select(Signal.Create("o0"), many, Item, new SelectOptions<string> { MaxDropDownHeight = 1000 })),
                Options(Light) with
                {
                    Width = 400,
                    Height = 300,
                }
            )
        )
        {
            Open(app);
            Assert.Equal(300f, app.Tree.GetRect(Surface(app)).Height);
        }

        Element box = default;
        await using HeadlessApp own = await HeadlessApp.StartAsync(
            () =>
                Column(
                    box = Fluent
                        .Select(
                            Signal.Create("o0"),
                            many,
                            Item,
                            new SelectOptions<string> { MaxDropDownHeight = 100, Panel = static list => Box(list).TestId("panel") }
                        )
                        .MinWidth(80)
                        .Width(100)
                ),
            Options(Light)
        );
        Open(own);

        Assert.Equal(Length.Px(100), own.Tree.Nodes.GetRef(First(own, own.Find("panel").Node)).Layout.Style.MaxHeight);
        Assert.Equal(100f, own.Tree.GetRect(box.Node).Width);

        static void Open(HeadlessApp app)
        {
            _ = app.PumpAndSettle();
            _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
            _ = app.Keyboard.Press(Key.F4);
            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// The open list follows the window's height, below its box and above it: it shrinks to four fifths of a lower window, still
    /// scrolls to its last option by the keys and by the wheel, moves by what shows, and grows back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 400 by 600, light, of a Fluent select of 40 options at the top; and one of the same below a box 500 high.
    ///
    /// Steps:
    /// - Open the first with F4 on the focused box; read the surface's height; press PageDown and read the focused row. Resize the
    ///   window to 300 high; read the height after the one frame the resize runs, and settled. Press Home and PageDown, and read
    ///   the focused row; press End, and read the last row's middle; press Home, turn the wheel over the list by 100,000 down, and
    ///   read the middle again. Pump 100 frames under <c>PerformanceAssert.DoesNotAllocate</c>. Resize to 600 and read the height.
    /// - Open the second; read the surface's height and the list's bottom; resize to 540 high; read both again.
    ///
    /// Expected:
    /// - 480 and the row 13; 240 both times and the row 6; the last row's middle inside the list both times; no allocation; 480.
    /// - 480, then 432, the bottom 2 above the box both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task List_FollowsTheWindowsHeight_WhileItIsOpen()
    {
        string[] many = [.. Enumerable.Range(0, 40).Select(static i => $"o{i}")];
        HeadlessOptions high = Options(Light) with { Width = 400, Height = 600 };
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Fluent.Select(Signal.Create("o0"), many, Item)), high))
        {
            Open(app);
            float before = Shown(app).Height;
            int paged = Press(app, Key.PageDown);
            app.Resize(400, 300);

            // The resize runs one frame at once.
            float sameFrame = Shown(app).Height;
            _ = app.PumpAndSettle();
            Rect low = Shown(app);
            _ = Press(app, Key.Home);
            int pagedLow = Press(app, Key.PageDown);
            int last = Press(app, Key.End);
            Element[] rows = app.FindByRole(SemanticsRole.ListBoxItem).ToArray();
            int byKey = app.CenterOf(rows[^1]).Y;
            _ = Press(app, Key.Home);
            int atTop = app.CenterOf(rows[^1]).Y;
            app.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    100,
                    150,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    app.Time.Elapsed,
                    PointerType.Mouse,
                    Delta: new Vector2(0, 100_000)
                )
            );
            _ = app.PumpAndSettle();
            int byWheel = app.CenterOf(rows[^1]).Y;
            _ = PerformanceAssert.DoesNotAllocate(100, _ => app.Pump(TimeSpan.FromMilliseconds(16)));
            app.Resize(400, 600);
            _ = app.PumpAndSettle();

            Assert.Equal((480f, 240f, 240f, 480f), (before, sameFrame, low.Height, Shown(app).Height));
            Assert.Equal((13, 6, 39), (paged, pagedLow, last));
            Assert.True(atTop > low.Y + low.Height);
            Assert.InRange(byKey, low.Y, low.Y + low.Height);
            Assert.InRange(byWheel, low.Y, low.Y + low.Height);
        }

        Element box = default;
        await using HeadlessApp above = await HeadlessApp.StartAsync(
            () => Column(Box().Height(500), box = Fluent.Select(Signal.Create("o0"), many, Item)),
            high
        );
        Open(above);
        Rect tall = Shown(above);
        above.Resize(400, 540);
        _ = above.PumpAndSettle();
        Rect lower = Shown(above);
        float top = above.Tree.GetRect(box.Node).Y;

        Assert.Equal((480f, 432f), (tall.Height, lower.Height));
        Assert.Equal((top - 2, top - 2), (tall.Y + tall.Height, lower.Y + lower.Height));

        static void Open(HeadlessApp app)
        {
            _ = app.PumpAndSettle();
            _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox)[0]);
            _ = Press(app, Key.F4);
        }

        // The open list's box in the window, its surface included.
        static Rect Shown(HeadlessApp app) => app.Tree.GetRect(First(app, app.Popups[^1].Node));

        // Presses a key, and returns the index of the row that has the focus then.
        static int Press(HeadlessApp app, Key key)
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            return app.FindByRole(SemanticsRole.ListBoxItem).ToList().FindIndex(r => r.Node == app.Tree.MainWindow.Focus.Focused);
        }
    }

    /// <summary>
    /// The select's functions refuse a null argument and an enum's value that is none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None: the arguments are checked before a theme is read.
    ///
    /// Steps:
    /// - Call each overload with a null value, null options, and a null item; and with an appearance and a size of no name.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> for each of the first, <see cref="ArgumentOutOfRangeException"/> for the last two.
    /// </remarks>
    [UiFact]
    public void Select_WrongArguments_Throws()
    {
        Signal<string> value = Signal.Create("apple");
        IReadOnlySignal<IReadOnlyList<string>> options = Signal.Create<IReadOnlyList<string>>(Fruits);

        _ = Assert.Throws<ArgumentNullException>(() => Fluent.Select(null!, Fruits, Item));
        _ = Assert.Throws<ArgumentNullException>(() => Fluent.Select(value, (IReadOnlyList<string>)null!, Item));
        _ = Assert.Throws<ArgumentNullException>(() => Fluent.Select(value, Fruits, null!));
        _ = Assert.Throws<ArgumentNullException>(() => Fluent.Select(null!, options, Item));
        _ = Assert.Throws<ArgumentNullException>(() => Fluent.Select(value, (IReadOnlySignal<IReadOnlyList<string>>)null!, Item));
        _ = Assert.Throws<ArgumentNullException>(() => Fluent.Select(value, options, null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Fluent.Select(value, Fruits, Item, appearance: (InputAppearance)4));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Fluent.Select(value, Fruits, Item, size: (InputSize)3));
    }

    /// <summary>
    /// The frames that draw the open list as the pointer and the keys move over its rows, and the closed box's as its line of the focus
    /// grows and shrinks, allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent select of four fruits and a button after it.
    ///
    /// Steps:
    /// - Focus the box once and settle. Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs that pump 16 ms: before the first
    ///   of each 20, unmeasured, focus the box, and before the eleventh the button. Open the list; 100 runs more: before each,
    ///   unmeasured, move the pointer over the first row, or the second on every other run, and press Down on every fourth.
    ///
    /// Expected:
    /// - The frames allocate nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frames_OfTheBoxAndTheList_AllocateNothing()
    {
        Element box = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(box = Fluent.Select(Signal.Create("apple"), Fruits, Item), other = Primitive.Button(Elements.Text("B"), static () => { })),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        // The line of the focus is the window's first transform, which makes the display list's streams of scopes once (DisplayList's
        // ScopeStreams, 2,808 bytes); the 10 runs that are not measured only focus the button.
        _ = app.Focus(box);
        _ = app.PumpAndSettle();

        _ = PerformanceAssert.DoesNotAllocate(
            100,
            i =>
            {
                int at = ((i % 20) + 20) % 20;
                if (at is 0 or 10)
                {
                    _ = app.Focus(at == 0 ? box : other);
                }
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );
        _ = app.Focus(box);
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        (int, int)[] centers = [.. app.FindByRole(SemanticsRole.ListBoxItem).Select(app.CenterOf)];

        _ = PerformanceAssert.DoesNotAllocate(
            100,
            i =>
            {
                (int x, int y) = centers[((i % 2) + 2) % 2];
                app.Pointer.Move(x, y);
                if (((i % 4) + 4) % 4 == 0)
                {
                    _ = app.Keyboard.Press(Key.Down);
                }
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The select's appearances, sizes, and states, and its open list, in the light, dark, and high-contrast themes, match their
    /// goldens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 580 by 350 drawn by WARP, in the variant's appearance: on the left, a small and a large outline
    ///   select and a medium one with a placeholder; on the right, the underline, filled-darker, and filled-lighter ones, a disabled one, one in
    ///   a field that shows an error, and at the left's end one of "banana" with "cherry" not enabled.
    ///
    /// Steps:
    /// - Open the last with F4 and move the pointer over its fourth row, then press Up, so that the ring shows on the second and the
    ///   hover on the fourth; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-select-light.png, fluent-select-dark.png, or fluent-select-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-select-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-select-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-select-high-contrast.png")]
    public async Task Select_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        Element open = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var hint = new SelectOptions<string?> { Placeholder = "Pick a fruit" };
                var noCherry = new SelectOptions<string> { Enabled = static f => f != "cherry" };
                var wrong = new FieldOptions { Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "This is wrong.")) };
                return Row(
                        Column(
                                Fluent.Select(Signal.Create("Small"), Fruits, Item, size: InputSize.Small),
                                Fluent.Select(Signal.Create("Large"), Fruits, Item, size: InputSize.Large),
                                Fluent.Select(Signal.Create<string?>(null), Fruits, static s => Item(s!), hint),
                                open = Fluent.Select(Signal.Create("banana"), Fruits, Item, noCherry)
                            )
                            .Gap(12)
                            .Width(260),
                        Column(
                                Fluent.Select(Signal.Create("Underline"), Fruits, Item, appearance: InputAppearance.Underline),
                                Fluent.Select(Signal.Create("Filled darker"), Fruits, Item, appearance: InputAppearance.FilledDarker),
                                Fluent.Select(Signal.Create("Filled lighter"), Fruits, Item, appearance: InputAppearance.FilledLighter),
                                Fluent.Select(Signal.Create("Disabled"), Fruits, Item).Disabled(true),
                                Fluent.Field(Elements.Text("Field"), () => Fluent.Select(Signal.Create("Wrong"), Fruits, Item), wrong)
                            )
                            .Gap(12)
                            .Width(260)
                    )
                    .Padding(16)
                    .Gap(24);
            },
            Options(os) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 580,
                Height = 350,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(open);
        _ = app.Keyboard.Press(Key.F4);
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(app.FindByRole(SemanticsRole.ListBoxItem)[3]);
        app.Pointer.Move(x, y);
        _ = app.Keyboard.Press(Key.Up);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static Element Item(string s) => Elements.Text(s);

    // The surface of the open popup's list: the box inside the box that casts the ambient shadow.
    private static NodeHandle Surface(HeadlessApp app) => First(app, First(app, First(app, app.Popups[^1].Node)));

    // Where the room of a box's value ends: the content's end less its padding.
    private static float EndOfValue(HeadlessApp app, NodeHandle content)
    {
        Rect room = app.Tree.GetRect(content);
        return room.X + room.Width - PaddingOf(app, content).Right;
    }

    // The text nodes under a node that are shown.
    internal static List<NodeHandle> Texts(HeadlessApp app, NodeHandle node)
    {
        var found = new List<NodeHandle>();
        void Walk(NodeHandle at)
        {
            if (app.Tree.Nodes.GetRef(at).Layout.Style.Hidden)
            {
                return;
            }

            if (app.Tree.Nodes.GetRef(at).Text is not null)
            {
                found.Add(at);
            }

            for (NodeHandle child = First(app, at); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
            {
                Walk(child);
            }
        }

        Walk(First(app, node));
        return found;
    }

    internal static string TextOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Text!.Text.ToString();

    private static Edges PaddingOf(HeadlessApp app, NodeHandle node) => EdgeInsets.ResolveOrZero(app.Tree.Nodes.GetRef(node).Layout.Style.Padding, 0);

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeHandle Last(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).LastChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
