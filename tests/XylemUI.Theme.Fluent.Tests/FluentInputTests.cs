using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The text inputs of row B9 in the Fluent theme (design §13.1, "文字の入力の組", "テーマ"): the text field's box in each size and
// appearance, the room around its frames, the line of the focus, the error's border, the number box's buttons, the password field's
// icons, the field's layout, and the goldens. The expected values are those of Fluent v9 at microsoft/fluentui 1f59fc2
// (react-input's useInputStyles.styles.ts, react-textarea's useTextareaStyles.styles.ts, react-spinbutton's
// useSpinButtonStyles.styles.ts, react-field's useFieldStyles.styles.ts, and react-label's useLabelStyles.styles.ts), read through
// the theme's tokens.
public sealed class FluentInputTests
{
    // Windows' black high-contrast theme, for the golden images.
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
    /// A text field's box takes Input's height, corners, border, background, and room beside the text in each size, its states'
    /// borders, and the placeholder's color at full opacity; Compact makes each size 24 high with the small size's room.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a small, a medium, and a large text field of the outline appearance, each with a placeholder; once
    ///   in Standard and once in Compact.
    ///
    /// Steps:
    /// - Pump; read each box's height, corners, border, colors, and states' borders, the field's padding, and the placeholder's
    ///   color and opacity.
    ///
    /// Expected:
    /// - Heights 24, 32, and 40 (24 each in Compact); corners 4 (borderRadiusMedium); a border of 1 in colorNeutralStroke1 on
    ///   colorNeutralBackground1; hovered colorNeutralStroke1Hover, pressed and focus within colorNeutralStroke1Pressed; room 8, 12,
    ///   and 18 beside the text (8 each in Compact); placeholders colorNeutralForeground4 at opacity 1.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task TextField_EachSize_TakesInputsBox(Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, density, null).Colors;
        var fields = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                var options = new TextFieldOptions { Placeholder = "Hint" };
                return Column(
                        fields[0] = Fluent.TextField(Signal.Create(string.Empty), options, size: InputSize.Small),
                        fields[1] = Fluent.TextField(Signal.Create(string.Empty), options),
                        fields[2] = Fluent.TextField(Signal.Create(string.Empty), options, size: InputSize.Large)
                    )
                    .Width(300);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        bool compact = density == Density.Compact;
        Assert.Equal(compact ? [24f, 24f, 24f] : [24f, 32f, 40f], Array.ConvertAll(fields, f => app.Tree.GetRect(f.Node).Height));
        Assert.Equal(compact ? [8f, 8f, 8f] : [8f, 12f, 18f], Array.ConvertAll(fields, f => Pad(app, First(app, f.Node)).Left));
        Assert.All(fields, f =>
        {
            NodeVisual box = Visual(app, f);
            Assert.Equal((new CornerRadii(4), (1f, 1f, 1f, 1f)), (box.Radii, BorderOf(app, f.Node)));
            Assert.Equal(((Paint?)c.ColorNeutralBackground1, (Paint?)c.ColorNeutralStroke1), (box.Background, box.BorderPaint));
            Assert.Equal(
                ((Paint?)c.ColorNeutralStroke1Hover, (Paint?)c.ColorNeutralStroke1Pressed, (Paint?)c.ColorNeutralStroke1Pressed),
                (box.States!.Hovered!.Value.BorderPaint, box.States.Pressed!.Value.BorderPaint, box.States.Focus!.FocusWithin!.Value.BorderPaint)
            );
            NodeHandle hint = WithText(app, f.Node, "Hint");
            Assert.Equal(((Color?)c.ColorNeutralForeground4, 1f), (VisualOf(app, hint).Foreground, VisualOf(app, hint).Opacity));
        });
    }

    /// <summary>
    /// The underline appearance has the bottom border alone with square corners and no background, and the filled ones a
    /// transparent border on their own background.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a text field of each of the underline, filled darker, and filled lighter appearances.
    ///
    /// Steps:
    /// - Pump; read each box's border, corners, background, and border color.
    ///
    /// Expected:
    /// - Underline: a border 0, 0, 0, 1 in colorNeutralStrokeAccessible, corners 0, colorTransparentBackground. Filled darker and
    ///   filled lighter: a border of 1 in colorTransparentStroke, corners 4, colorNeutralBackground3 and colorNeutralBackground1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextField_EachAppearance_TakesItsBorderAndBackground()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var fields = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        fields[0] = Fluent.TextField(Signal.Create(string.Empty), appearance: InputAppearance.Underline),
                        fields[1] = Fluent.TextField(Signal.Create(string.Empty), appearance: InputAppearance.FilledDarker),
                        fields[2] = Fluent.TextField(Signal.Create(string.Empty), appearance: InputAppearance.FilledLighter)
                    )
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal([(0f, 0f, 0f, 1f), (1f, 1f, 1f, 1f), (1f, 1f, 1f, 1f)], Array.ConvertAll(fields, f => BorderOf(app, f.Node)));
        Assert.Equal([new CornerRadii(0), new CornerRadii(4), new CornerRadii(4)], Array.ConvertAll(fields, f => Visual(app, f).Radii));
        Assert.Equal(
            [(Paint?)c.ColorTransparentBackground, c.ColorNeutralBackground3, c.ColorNeutralBackground1],
            Array.ConvertAll(fields, f => Visual(app, f).Background)
        );
        Assert.Equal(
            [(Paint?)c.ColorNeutralStrokeAccessible, c.ColorTransparentStroke, c.ColorTransparentStroke],
            Array.ConvertAll(fields, f => Visual(app, f).BorderPaint)
        );
    }

    /// <summary>
    /// The room beside the text splits at a frame between the box and the text, with Input's gap between them, and the frames take
    /// colorNeutralForeground3.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium and a large text field, each with a frame of 16 before and after its text.
    ///
    /// Steps:
    /// - Pump; read each box's padding and the field's padding, the distance from each frame to the field, and the box's color.
    ///
    /// Expected:
    /// - Medium: the box 10 on each side, the field 2, frames 2 from the field. Large: 12, 6, and 6. The box's color
    ///   colorNeutralForeground3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextField_WithFrames_SplitsTheRoomAroundThem()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        var fields = new Element[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var options = new TextFieldOptions { Leading = () => Box().Width(16).Height(16), Trailing = () => Box().Width(16).Height(16) };
                return Column(
                        fields[0] = Fluent.TextField(Signal.Create(string.Empty), options),
                        fields[1] = Fluent.TextField(Signal.Create(string.Empty), options, size: InputSize.Large)
                    )
                    .Width(300);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal([(10f, 2f, 2f, 2f), (12f, 6f, 6f, 6f)], Array.ConvertAll(fields, f =>
            {
                NodeHandle before = First(app, f.Node);
                NodeHandle field = app.Tree.Nodes.GetRef(before).NextSibling;
                NodeHandle after = app.Tree.Nodes.GetRef(field).NextSibling;
                Rect start = app.Tree.GetRect(before);
                Rect middle = app.Tree.GetRect(field);
                Rect end = app.Tree.GetRect(after);
                return (Pad(app, f.Node).Left, Pad(app, field).Left, middle.X - (start.X + start.Width), end.X - (middle.X + middle.Width));
            }));
        Assert.All(fields, f => Assert.Equal((Color?)c.ColorNeutralForeground3, Visual(app, f).Foreground));
    }

    /// <summary>
    /// A field that takes the focus draws the brand's line along the box's bottom, growing from the middle over durationNormal, over
    /// the outline's bottom edge of colorNeutralStrokeAccessiblePressed; the line shrinks away over durationUltraFast when the focus
    /// leaves, and the edge goes back to colorNeutralStrokeAccessible.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium text field of the outline appearance, 300 wide, and a button.
    ///
    /// Steps:
    /// - Focus the field; pump once, then 100 ms, and draw the box's draw function; settle and draw again.
    /// - Focus the button; settle and draw again.
    ///
    /// Expected:
    /// - At 100 ms: the edge, then the line of colorCompoundBrandStroke 2 high at the box's bottom under a scale of x between 0 and
    ///   1 about the box's middle. Settled: the same with a scale of 1. With the focus on the button: the edge of
    ///   colorNeutralStrokeAccessible alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextField_Focus_GrowsTheBrandLineFromTheMiddle()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element field = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(field = Fluent.TextField(Signal.Create(string.Empty)).Width(300), other = Primitive.Button(Elements.Text("B"), () => { })),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Rect box = app.Tree.GetRect(field.Node);

        _ = app.Focus(new Element(app.Tree, First(app, field.Node)));
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(100));
        List<Drawn> growing = DrawBox(app, field.Node);
        _ = app.PumpAndSettle();
        List<Drawn> grown = DrawBox(app, field.Node);
        _ = app.Focus(other);
        _ = app.PumpAndSettle();
        List<Drawn> left = DrawBox(app, field.Node);

        Drawn edge = new(0, box.Height - 4, box.Width, 4, c.ColorNeutralStrokeAccessiblePressed, 1);
        Assert.Equal(edge, growing[0]);
        Assert.InRange(growing[1].Scale, 0.01f, 0.99f);
        Assert.Equal(new Drawn(0, box.Height - 4, box.Width, 4, c.ColorCompoundBrandStroke, growing[1].Scale), growing[1]);
        Assert.Equal([edge, new Drawn(0, box.Height - 4, box.Width, 4, c.ColorCompoundBrandStroke, 1)], grown);
        Assert.Equal([edge with { Color = c.ColorNeutralStrokeAccessible }], left);
    }

    /// <summary>
    /// A text field in a field that shows an error has a red border while it does not hold the focus, its bottom edge included; the
    /// focus within takes the appearance's own; a warning leaves the border as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent field whose message is an error, around a text field.
    ///
    /// Steps:
    /// - Pump; read the box's borders and draw its draw function.
    /// - Make the message a warning; pump; read the border and draw again.
    ///
    /// Expected:
    /// - The error: colorPaletteRedBorder2 at rest and hovered, colorNeutralStroke1Pressed with the focus within, and no edge drawn.
    /// - The warning: colorNeutralStroke1 and the edge of colorNeutralStrokeAccessible.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextField_InAFieldShowingAnError_HasARedBorder()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<FieldMessage?> message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "Wrong"));
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .Field(Elements.Text("Name"), () => field = Fluent.TextField(Signal.Create(string.Empty)), new FieldOptions { Message = message })
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeVisual box = Visual(app, field);
        (Paint?, Paint?, Paint?) error = (box.BorderPaint, box.States!.Hovered!.Value.BorderPaint, box.States.Focus!.FocusWithin!.Value.BorderPaint);
        List<Drawn> errorDrawn = DrawBox(app, field.Node);

        message.Set(new FieldMessage(FieldMessageKind.Warning, "Careful"));
        _ = app.PumpAndSettle();

        Assert.Equal(((Paint?)c.ColorPaletteRedBorder2, (Paint?)c.ColorPaletteRedBorder2, (Paint?)c.ColorNeutralStroke1Pressed), error);
        Assert.Empty(errorDrawn);
        Assert.Equal((Paint?)c.ColorNeutralStroke1, Visual(app, field).BorderPaint);
        Assert.Equal([c.ColorNeutralStrokeAccessible], DrawBox(app, field.Node).ConvertAll(d => d.Color));
    }

    /// <summary>
    /// A number box shows the error's border while it reads text that is no number, also outside a field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a number box of 5.
    ///
    /// Steps:
    /// - Focus the field, select all, type "abc", and press Enter; pump and read the box's border; type "7" over it, press Enter,
    ///   and read it again.
    ///
    /// Expected:
    /// - colorPaletteRedBorder2, then colorNeutralStroke1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NumberBox_UnreadableText_HasARedBorder()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element number = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(number = Fluent.NumberBox(Signal.Create<double?>(5)).Width(200)),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        _ = app.Focus(new Element(app.Tree, First(app, number.Node)));
        Replace(app, "abc");
        Paint? wrong = Visual(app, number).BorderPaint;
        Replace(app, "7");

        Assert.Equal(((Paint?)c.ColorPaletteRedBorder2, (Paint?)c.ColorNeutralStroke1), (wrong, Visual(app, number).BorderPaint));
    }

    /// <summary>
    /// A number box is SpinButton's: 32 high (24 small), the text 9 from the border, and the buttons stacked 4 after the text, each
    /// 23 wide and 15 high (11 small and in Compact) inside the border, with the corners at the box's corners and the subtle
    /// backgrounds of their states; with no buttons the room is the same on both sides.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a medium and a small number box, and a medium one with no buttons; once in Standard and once in
    ///   Compact.
    ///
    /// Steps:
    /// - Pump; read the boxes' heights and paddings, the gap to the buttons, and each button's size, corners, and states'
    ///   backgrounds.
    ///
    /// Expected:
    /// - Heights 32, 24, and 32 (24 each in Compact); padding 9, 7, and 9 (7 each in Compact) before the text, 0, 0, and 9 after it;
    ///   the buttons 4 after the field, 23 by 15, 11, and 15 (11 each in Compact); corners 0, 3, 0, 0 and 0, 0, 3, 0; hovered
    ///   colorSubtleBackgroundHover and pressed colorSubtleBackgroundPressed.
    /// </remarks>
    /// <param name="density">The density.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Density.Standard)]
    [InlineData(Density.Compact)]
    public async Task NumberBox_Buttons_TakeSpinButtonsSize(Density density)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, density, null).Colors;
        var boxes = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(Signal.Create(FluentTheme.Create(ThemeVariant.Light, density, null)));
                return Column(
                        boxes[0] = Fluent.NumberBox(Signal.Create<double?>(1)),
                        boxes[1] = Fluent.NumberBox(Signal.Create<double?>(1), size: NumberBoxSize.Small),
                        boxes[2] = Fluent.NumberBox(Signal.Create<double?>(1), new NumberBoxOptions { SpinButtons = false })
                    )
                    .Width(200);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        bool compact = density == Density.Compact;
        Assert.Equal(compact ? [24f, 24f, 24f] : [32f, 24f, 32f], Array.ConvertAll(boxes, b => app.Tree.GetRect(b.Node).Height));
        Assert.Equal(
            compact ? [(7f, 0f), (7f, 0f), (7f, 7f)] : [(9f, 0f), (7f, 0f), (9f, 9f)],
            Array.ConvertAll(boxes, b => (Pad(app, b.Node).Left, Pad(app, b.Node).Right))
        );
        float high = compact ? 11 : 15;
        Assert.Equal([(4f, 23f, high, 23f, high), (4f, 23f, 11f, 23f, 11f)], Array.ConvertAll(boxes[..2], b =>
            {
                NodeHandle field = First(app, b.Node);
                NodeHandle column = app.Tree.Nodes.GetRef(field).NextSibling;
                Rect up = app.Tree.GetRect(First(app, column));
                Rect down = app.Tree.GetRect(app.Tree.Nodes.GetRef(First(app, column)).NextSibling);
                Rect text = app.Tree.GetRect(field);
                return (app.Tree.GetRect(column).X - (text.X + text.Width), up.Width, up.Height, down.Width, down.Height);
            }));
        NodeHandle buttons = app.Tree.Nodes.GetRef(First(app, boxes[0].Node)).NextSibling;
        NodeVisual increase = VisualOf(app, First(app, buttons));
        NodeVisual decrease = VisualOf(app, app.Tree.Nodes.GetRef(First(app, buttons)).NextSibling);
        Assert.Equal((new CornerRadii(0, 3, 0, 0), new CornerRadii(0, 0, 3, 0)), (increase.Radii, decrease.Radii));
        Assert.Equal(
            ((Paint?)c.ColorSubtleBackgroundHover, (Paint?)c.ColorSubtleBackgroundPressed),
            (increase.States!.Hovered!.Value.Background, increase.States.Pressed!.Value.Background)
        );
    }

    /// <summary>
    /// A password field's button shows the eye of the field's size while the text is hidden and the struck eye while it shows, in
    /// colorNeutralForeground3.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an empty medium password field.
    ///
    /// Steps:
    /// - Focus the field and type "secret"; pump; read whether each icon is hidden and the button's color; click the button, pump, and read them again.
    ///
    /// Expected:
    /// - Before: the eye shown and the struck eye hidden; after: the reverse. The button colorNeutralForeground3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PasswordField_Button_ShowsTheEyeThenTheStruckEye()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(field = Fluent.PasswordField(Signal.Create(string.Empty)).Width(300)),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, First(app, field.Node)));
        _ = app.Keyboard.Type("secret");
        _ = app.PumpAndSettle();
        NodeHandle button = app.Tree.Nodes.GetRef(First(app, field.Node)).NextSibling;
        NodeHandle eye = First(app, First(app, First(app, button)));
        NodeHandle struck = app.Tree.Nodes.GetRef(eye).NextSibling;
        (bool, bool) before = (Hidden(app, eye), Hidden(app, struck));

        app.Pointer.Click(new Element(app.Tree, button));
        _ = app.PumpAndSettle();

        Assert.Equal((false, true), before);
        Assert.Equal((true, false), (Hidden(app, eye), Hidden(app, struck)));
        Assert.Equal((Color?)c.ColorNeutralForeground3, VisualOf(app, button).Foreground);
    }

    /// <summary>
    /// A vertical field stacks the label of its size, the control, the message, and the help; a required label ends with a red
    /// asterisk; the text fields inside that name no size take the field's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a required vertical Fluent field of each size, labeled "Name", around a text field, with a
    ///   message of no kind and a help text.
    ///
    /// Steps:
    /// - Pump; read the label's text style and padding, the asterisk's color and padding, the text field's height, and the colors and
    ///   margins of the message and the help.
    ///
    /// Expected:
    /// - Small: Caption1 (12 of 16), the label 2 above and below and 2 over the control, the text field 24. Medium: Body1 (14 of 20),
    ///   2 and 2, 32. Large: Subtitle2 (16 of 22, semibold), 1 and 4, 40. The asterisk colorPaletteRedForeground3, 4 after the label;
    ///   the message and the help colorNeutralForeground3, 2 below what is above them.
    /// </remarks>
    /// <param name="size">The field's size.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(FieldSize.Small)]
    [InlineData(FieldSize.Medium)]
    [InlineData(FieldSize.Large)]
    public async Task Field_Vertical_StacksItsPartsInItsSize(FieldSize size)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element label = default;
        Element control = default;
        Element root = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        root = Fluent.Field(
                            label = Elements.Text("Name"),
                            () => control = Fluent.TextField(Signal.Create(string.Empty)),
                            new FieldOptions
                            {
                                Required = true,
                                Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.None, "Note")),
                                Help = Elements.Text("Help"),
                            },
                            size: size
                        )
                    )
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle row = app.Tree.Nodes.GetRef(label.Node).Parent;
        NodeHandle star = app.Tree.Nodes.GetRef(label.Node).NextSibling;
        NodeHandle message = app.Tree.Nodes.GetRef(control.Node).NextSibling;
        NodeHandle help = app.Tree.Nodes.GetRef(message).NextSibling;
        (int, float, float, float, float, float) expected = size switch
        {
            FieldSize.Small => (400, 12, 16f / 12, 2, 2, 24),
            FieldSize.Large => (600, 16, 22f / 16, 1, 4, 40),
            _ => (400, 14, 20f / 14, 2, 2, 32),
        };
        TextStyleKey style = app.Tree.Nodes.GetRef(label.Node).Text!.Style;
        Assert.Equal(
            expected,
            (
                style.Font.Weight.Value,
                style.Size,
                style.LineHeight,
                Pad(app, row).Top,
                app.Tree.GetRect(control.Node).Y - (app.Tree.GetRect(row).Y + app.Tree.GetRect(row).Height),
                app.Tree.GetRect(control.Node).Height
            )
        );
        Assert.Equal(row, First(app, root.Node));
        Assert.Equal(((Color?)c.ColorPaletteRedForeground3, 4f), (ColorOf(app, star), Pad(app, star).Left));
        Assert.Equal(
            ((Color?)c.ColorNeutralForeground3, (Color?)c.ColorNeutralForeground3),
            (VisualOf(app, message).Foreground, VisualOf(app, help).Foreground)
        );
        Assert.Equal(2f, app.Tree.GetRect(message).Y - (app.Tree.GetRect(control.Node).Y + app.Tree.GetRect(control.Node).Height));
        Assert.Equal(2f, app.Tree.GetRect(help).Y - (app.Tree.GetRect(message).Y + app.Tree.GetRect(message).Height));
    }

    /// <summary>
    /// A horizontal field puts its label in a column of a third of its width, 12 before the control, with Field's room above and
    /// below the label's text; the column stays when the field has no label.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 600 wide, of a horizontal medium Fluent field labeled "Name" and one with no label, each around a text
    ///   field.
    ///
    /// Steps:
    /// - Pump; read the label column's width and padding and where each text field starts.
    ///
    /// Expected:
    /// - The column 198 wide (33 % of 600) with padding 0, 6, 12, 6; each text field starts at 198.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_Horizontal_PutsTheLabelInAThirdOfTheWidth()
    {
        Element label = default;
        var controls = new Element[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.Field(
                            label = Elements.Text("Name"),
                            () => controls[0] = Fluent.TextField(Signal.Create(string.Empty)),
                            orientation: FieldOrientation.Horizontal
                        ),
                        Fluent.Field(
                            default,
                            () => controls[1] = Fluent.TextField(Signal.Create(string.Empty)),
                            orientation: FieldOrientation.Horizontal
                        )
                    )
                    .Width(600),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle column = app.Tree.Nodes.GetRef(label.Node).Parent;
        Assert.Equal((198f, (0f, 6f, 12f, 6f)), (MathF.Round(app.Tree.GetRect(column).Width, 3), Pad(app, column)));
        Assert.Equal([198f, 198f], Array.ConvertAll(controls, f => MathF.Round(app.Tree.GetRect(app.Tree.Nodes.GetRef(f.Node).Parent).X, 3)));
    }

    /// <summary>
    /// The message's text is red for an error and colorNeutralForeground3 otherwise; an error, a warning, and a success start with
    /// their icon and a message of no kind with none; the message takes no room while the field shows none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent field around a text field, whose message is a signal.
    ///
    /// Steps:
    /// - Set the message to an error, a warning, a success, a message of no kind, and none; after each, pump and read the message
    ///   row's color and whether it and its icon are hidden.
    ///
    /// Expected:
    /// - Error: colorPaletteRedForeground1, icon shown. Warning and success: colorNeutralForeground3, icon shown. No kind:
    ///   colorNeutralForeground3, icon hidden. None: the row hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_EachMessageKind_TakesItsColorAndIcon()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<FieldMessage?> message = Signal.Create<FieldMessage?>(null);
        Element control = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.Field(
                            Elements.Text("Name"),
                            () => control = Fluent.TextField(Signal.Create(string.Empty)),
                            new FieldOptions { Message = message }
                        )
                    )
                    .Width(300),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        NodeHandle row = app.Tree.Nodes.GetRef(control.Node).NextSibling;
        NodeHandle icon = First(app, row);
        var seen = new List<(Color?, bool, bool)>();

        foreach (
            FieldMessage? shown in new FieldMessage?[]
            {
                new(FieldMessageKind.Error, "E"),
                new(FieldMessageKind.Warning, "W"),
                new(FieldMessageKind.Success, "S"),
                new(FieldMessageKind.None, "N"),
                null,
            }
        )
        {
            message.Set(shown);
            _ = app.PumpAndSettle();
            seen.Add((VisualOf(app, row).Foreground, Hidden(app, row), Hidden(app, icon)));
        }

        Color red = c.ColorPaletteRedForeground1;
        Color gray = c.ColorNeutralForeground3;
        Assert.Equal([(red, false, false), (gray, false, false), (gray, false, false), (gray, false, true), (gray, true, true)], seen);
    }

    /// <summary>
    /// The looks refuse a value that is not one of their enums.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Call FieldLayout with an orientation of 2 and with a size of 3.
    ///
    /// Expected:
    /// - Each throws ArgumentOutOfRangeException.
    /// </remarks>
    [Fact]
    public void FieldLayout_ValueOfNoEnum_Throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Fluent.FieldLayout((FieldOrientation)2, FieldSize.Medium));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Fluent.FieldLayout(FieldOrientation.Vertical, (FieldSize)3));
    }

    /// <summary>
    /// The frames while the line of the focus grows and shrinks allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a text field and a button.
    ///
    /// Steps:
    /// - Focus the field and settle, then the button and settle.
    /// - Run 100 frames of 16 ms, focusing the field before the first of each 20 and the button before the eleventh, outside the
    ///   measure.
    ///
    /// Expected:
    /// - The frames allocate nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextField_FocusLine_AllocatesNothing()
    {
        Element field = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(field = Fluent.TextField(Signal.Create(string.Empty)).Width(300), other = Primitive.Button(Elements.Text("B"), () => { })),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        var input = new Element(app.Tree, First(app, field.Node));

        // The line's first two moves make what a process makes once: the runtime has two queues of effects, which take turns, and
        // each makes its list for a depth when it first meets an effect of that depth (EffectQueue). The 10 runs that are not
        // measured only focus the button, so without this the test passed only after another that had moved an effect of that depth.
        _ = app.Focus(input);
        _ = app.PumpAndSettle();
        _ = app.Focus(other);
        _ = app.PumpAndSettle();

        _ = PerformanceAssert.DoesNotAllocate(
            100,
            i =>
            {
                if (((i % 20) + 20) % 20 == 0)
                {
                    _ = app.Focus(input);
                }
                else if (((i % 20) + 20) % 20 == 10)
                {
                    _ = app.Focus(other);
                }
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );
    }

    /// <summary>
    /// The frame draws the placeholder of an empty text field, a select with no value, and an empty code field in colorNeutralForeground4 while the part
    /// is enabled, and in colorNeutralForegroundDisabled while it is disabled, by its own mark or by an ancestor's (I lines 249 to 250
    /// and 293 to 300; Issue #1676).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of three empty text fields, three selects of null, and three empty code fields, with the placeholder
    ///   "Placeholder" ("0" in each slot of the code fields): of each part one enabled, one disabled, and one in a disabled column.
    ///
    /// Steps:
    /// - Settle; read the color of the glyphs the frame drew in each.
    ///
    /// Expected:
    /// - The enabled one's in colorNeutralForeground4; both others' in colorNeutralForegroundDisabled, in light, dark, and high
    ///   contrast.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Placeholder_Disabled_DrawsInTheDisabledColor(ThemeVariant variant)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, variant == ThemeVariant.HighContrast ? Black : null).Colors;
        var hint = new TextFieldOptions { Placeholder = "Placeholder" };
        var pick = new SelectOptions<string?> { Placeholder = "Placeholder" };
        var parts = new Element[9];
        Element Field() => Fluent.TextField(Signal.Create(string.Empty), hint);
        Element Select() => Fluent.Select(Signal.Create<string?>(null), ["a"], static s => Elements.Text(s ?? string.Empty), pick);
        Element Code() =>
            Primitive.OtpField(Signal.Create(string.Empty), 4, new OtpFieldOptions { Placeholder = "0000", Slot = s => Fluent.OtpSlot(s) });
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        parts[0] = Field(),
                        parts[1] = Field().Disabled(true),
                        parts[2] = Select(),
                        parts[3] = Select().Disabled(true),
                        parts[6] = Code(),
                        parts[7] = Code().Disabled(true),
                        Column(parts[4] = Field(), parts[5] = Select(), parts[8] = Code()).Gap(8).Disabled(true)
                    )
                    .Gap(8)
                    .Width(200),
            Options(os) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        Color on = c.ColorNeutralForeground4;
        Color off = c.ColorNeutralForegroundDisabled;
        Assert.Equal([on, off, on, off, off, off, on, off, off], Array.ConvertAll(parts, part => FluentStateGroupTests.GlyphIn(app, part.Node)));
    }

    /// <summary>
    /// The text inputs in the light, dark, and high-contrast themes match their goldens: the four appearances with placeholder and
    /// text, a focused field, a disabled one, a field of many lines, a password field, number boxes, and vertical and horizontal
    /// fields with an error, a warning, and a help.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 760 by 420 drawn by WARP, in the variant's appearance, of those parts; the first field focused.
    ///
    /// Steps:
    /// - Settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-inputs-light.png, fluent-inputs-dark.png, or fluent-inputs-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-inputs-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-inputs-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-inputs-high-contrast.png")]
    public async Task Inputs_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var hint = new TextFieldOptions { Placeholder = "Placeholder" };
                return Row(
                        Column(
                                focused = Fluent.TextField(Signal.Create("Focused"), hint),
                                Fluent.TextField(Signal.Create(string.Empty), hint, InputAppearance.Underline),
                                Fluent.TextField(Signal.Create("Filled darker"), hint, InputAppearance.FilledDarker),
                                Fluent.TextField(Signal.Create(string.Empty), hint, InputAppearance.FilledLighter),
                                Fluent.TextField(Signal.Create("Disabled"), hint).Disabled(true),
                                Fluent.TextField(Signal.Create("Many\nlines"), new TextFieldOptions { Multiline = true }),
                                Fluent.PasswordField(Signal.Create("secret")),
                                Row(
                                        Fluent.NumberBox(Signal.Create<double?>(42)).Width(120),
                                        Fluent.NumberBox(Signal.Create<double?>(7), size: NumberBoxSize.Small).Width(120),
                                        Fluent.NumberBox(Signal.Create<double?>(3), appearance: InputAppearance.Underline).Width(120)
                                    )
                                    .Gap(8)
                            )
                            .Gap(8)
                            .Width(360),
                        Column(
                                Fluent.Field(
                                    Elements.Text("Required"),
                                    () => Fluent.TextField(Signal.Create(string.Empty)),
                                    new FieldOptions
                                    {
                                        Required = true,
                                        Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Error, "This is wrong.")),
                                        Help = Elements.Text("Help text"),
                                    }
                                ),
                                Fluent.Field(
                                    Elements.Text("Large"),
                                    () => Fluent.TextField(Signal.Create("Large")),
                                    new FieldOptions
                                    {
                                        Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Warning, "Check this.")),
                                    },
                                    size: FieldSize.Large
                                ),
                                Fluent.Field(
                                    Elements.Text("Side"),
                                    () => Fluent.TextField(Signal.Create(string.Empty)),
                                    new FieldOptions
                                    {
                                        Message = Signal.Create<FieldMessage?>(new FieldMessage(FieldMessageKind.Success, "Looks good.")),
                                    },
                                    FieldOrientation.Horizontal,
                                    FieldSize.Small
                                )
                            )
                            .Gap(12)
                            .Width(340)
                    )
                    .Padding(16)
                    .Gap(24);
            },
            Options(os) with
            {
                Width = 760,
                Height = 420,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(new Element(app.Tree, First(app, focused.Node)));
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // Selects the focused field's text, types over it, and presses Enter.
    private static void Replace(HeadlessApp app, string text)
    {
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.Keyboard.Type(text);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
    }

    // The node of the first text node under a node that reads the text, depth first.
    private static NodeHandle WithText(HeadlessApp app, NodeHandle node, string text)
    {
        ref UiNode at = ref app.Tree.Nodes.GetRef(node);
        if (at.Text is { } leaf && leaf.Text.ToString() == text)
        {
            return node;
        }

        for (NodeHandle child = at.FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            if (WithText(app, child, text) is { IsNone: false } found)
            {
                return found;
            }
        }

        return default;
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    // The color of a text node's text, or of a box's text.
    private static Color? ColorOf(HeadlessApp app, NodeHandle node) =>
        app.Tree.Nodes.GetRef(node).Text is { } leaf ? leaf.Color : VisualOf(app, node).Foreground;

    private static bool Hidden(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Layout.Style.Hidden;

    private static (float Left, float Top, float Right, float Bottom) Pad(HeadlessApp app, NodeHandle node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Padding);

    private static (float Left, float Top, float Right, float Bottom) BorderOf(HeadlessApp app, NodeHandle node) =>
        Four(app.Tree.Nodes.GetRef(node).Layout.Style.Border);

    private static (float Left, float Top, float Right, float Bottom) Four(EdgeInsets<LengthPercentage> edges) =>
        (edges.Left.ResolveOrZero(0), edges.Top.ResolveOrZero(0), edges.Right.ResolveOrZero(0), edges.Bottom.ResolveOrZero(0));

    // What a text field's box draws over its border: each rectangle in the box's own space, its color, and the horizontal scale of
    // the transform it is under. The select's tests read its box with it too.
    internal static List<Drawn> DrawBox(HeadlessApp app, NodeHandle box)
    {
        Rect rect = app.Tree.GetRect(box);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, box).Draw!(new DrawingContext(list, box), new Rect(0, 0, rect.Width, rect.Height));
        var drawn = new List<Drawn>();
        var scales = new Stack<float>();
        scales.Push(1);
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    FillRectCommand fill = reader.ReadFillRect();
                    drawn.Add(new Drawn(fill.X, fill.Y, fill.Width, fill.Height, fill.Color, scales.Peek()));
                    break;
                case CommandTag.Shape:
                    ShapeCommand shape = reader.ReadShape();
                    Color color = shape.BorderWidths.Bottom > 0 && shape.Fill.A == 0 ? shape.BorderColor : shape.Fill;
                    drawn.Add(new Drawn(shape.X, shape.Y, shape.Width, shape.Height, color, scales.Peek()));
                    break;
                case CommandTag.PushState:
                    scales.Push(reader.ReadState(out _).Transform.M11);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    _ = scales.Pop();
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return drawn;
    }

    // A rectangle a draw function filled, with its color and the horizontal scale it is under.
    internal readonly record struct Drawn(float X, float Y, float Width, float Height, Color Color, float Scale);
}
