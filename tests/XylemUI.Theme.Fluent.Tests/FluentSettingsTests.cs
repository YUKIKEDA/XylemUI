using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent settings rows (row B4, design §13.1, "設定の行"): the Windows Community Toolkit's SettingsCard and SettingsExpander, their
// sizes, colors, and wrap, the title that names the part, the row that is a button, and the rows an expander opens.
public sealed class FluentSettingsTests
{
    /// <summary>
    /// A settings row puts the title and the description at the start and the part at the end: the title names the part and the
    /// description describes it, the row is no node of the accessibility tree, and it takes SettingsCard's sizes and colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row 600 wide titled "Theme", described "Pick a theme", whose part is a focusable box 80 × 32.
    ///
    /// Steps:
    /// - Pump; read the row's box, fill, border, and corners, the title's and the part's places, the title's and the description's
    ///   colors as the frame draws them and their font sizes, the part's name and description, and whether the row is in the
    ///   accessibility tree.
    ///
    /// Expected:
    /// - The row 70 high (a border of 1, a padding of 16, and the title's 20 and the description's 16 high lines, above the least
    ///   68), colorNeutralCardBackground, a
    ///   border of 1 in colorNeutralStroke2, corners of 4; the title 17 from the start; the part's end 17 from the row's end, on the
    ///   title's line; the title colorNeutralForeground1 at Body1's 14, the description colorNeutralForeground2 at Caption1's 12; the
    ///   part named "Theme" and described "Pick a theme"; the row not in the tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_TitleNamesThePart_SettingsCardsSizesAndColors()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element row = default;
        Element header = default;
        Element description = default;
        Element part = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                header = Elements.Text("Theme");
                description = Elements.Text("Pick a theme");
                row = Fluent
                    .SettingsCard(header, () => part = Box().Width(80).Height(32).Focusable(), new SettingsCardOptions { Description = description })
                    .Width(600);
                return Column(row);
            },
            Options(Light) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        NodeVisual visual = Visual(app, row);
        Rect box = Absolute(app, row.Node);
        Rect title = Absolute(app, header.Node);
        Rect control = Absolute(app, part.Node);
        AccessibilityNodeInfo info = app.AccessibilityOf(part);

        Assert.Equal(70f, box.Height);
        Assert.Equal(c.ColorNeutralCardBackground, visual.Background!.Value);
        Assert.Equal(c.ColorNeutralStroke2, visual.BorderPaint!.Value);
        Assert.Equal(1f, app.Tree.Nodes.GetRef(row.Node).Layout.Border.Left);
        Assert.Equal(new CornerRadii(4), visual.Radii);
        Assert.Equal(17f, title.X - box.X);
        Assert.Equal(17f, box.X + box.Width - (control.X + control.Width));
        Assert.True(control.Y < title.Y + title.Height);
        Assert.Equal((c.ColorNeutralForeground1, 14f), (FluentStateGroupTests.GlyphIn(app, header.Node), FontSizeOf(app, header)));
        Assert.Equal((c.ColorNeutralForeground2, 12f), (FluentStateGroupTests.GlyphIn(app, description.Node), FontSizeOf(app, description)));
        Assert.Equal(("Theme", "Pick a theme"), (info.Name, info.Description));
        Assert.Null(app.AccessibilityTree().Find(row.Node));
    }

    /// <summary>
    /// While a settings row is narrower than 476, its part wraps below the title, 8 below the text, at the start; as it widens again,
    /// the part goes back to the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row whose width a signal gives, 400 at first, titled "Theme" with no description, whose part is
    ///   a box 80 × 32.
    ///
    /// Steps:
    /// - Pump; read the title's and the part's places. Set the width to 600; pump; read them.
    ///
    /// Expected:
    /// - At 400: the part 17 from the row's start, 8 below the title. At 600: the part on the title's line, its end 17 from the row's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_NarrowerThanTheThreshold_WrapsThePartBelowTheTitle()
    {
        var width = Signal.Create(400f);
        Element row = default;
        Element header = default;
        Element part = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                header = Elements.Text("Theme");
                row = Fluent.SettingsCard(header, () => part = Box().Width(80).Height(32));
                Element holder = Box(row);
                _ = Effect.Create(() => holder.Width(width.Get()));
                return Column(holder);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Rect box = Absolute(app, row.Node);
        Rect title = Absolute(app, header.Node);
        Rect wrapped = Absolute(app, part.Node);
        width.Set(600);
        _ = app.PumpAndSettle();
        Rect wide = Absolute(app, part.Node);
        Rect widened = Absolute(app, row.Node);
        Rect wideTitle = Absolute(app, header.Node);

        Assert.Equal(17f, wrapped.X - box.X);
        Assert.Equal(title.Y + title.Height + 8, wrapped.Y);
        Assert.True(wide.Y < wideTitle.Y + wideTitle.Height);
        Assert.Equal(17f, widened.X + widened.Width - (wide.X + wide.Width));
    }

    /// <summary>
    /// A row gives the fields of a text, a number box, and a slider its least content width of 120, as SettingsCard gives its TextBox
    /// and Slider (Issue #2414), and keeps a larger least width the app gave; a select keeps its own 250, and a switch and a button
    /// keep their widths. A text field out of a row keeps its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of rows 600 wide titled "Setting", whose parts are an empty text field, an empty password field, a
    ///   masked text box of "000", an empty search field, a number box of 120, a slider, a select of "Blue", a switch, a button
    ///   "Open", and an empty text field the app gave a least width of 200; under them, an empty text field, a switch, and a button
    ///   "Open" out of a row.
    ///
    /// Steps:
    /// - Pump; read the parts' widths.
    ///
    /// Expected:
    /// - The four fields of a text and the number box 120 wide, the slider at least 120, the select 250; the switch and the button
    ///   as wide in a row as out of one; the field of the app's least width 200 wide; the text field out of a row narrower than 120.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_TextAndNumberFieldsAndSliders_TakeTheLeastContentWidth()
    {
        Func<Element>[] made =
        [
            () => Fluent.TextField(Signal.Create(string.Empty)),
            () => Fluent.PasswordField(Signal.Create(string.Empty)),
            () => Fluent.MaskedTextBox("000", Signal.Create(string.Empty)),
            () => Fluent.SearchField(Signal.Create(string.Empty)),
            () => Fluent.NumberBox(Signal.Create<double?>(120)),
            () => Fluent.Slider(Signal.Create(50d)),
            () => Fluent.Select(Signal.Create("Blue"), ["Blue", "Green"], static c => Elements.Text(c)),
            () => Fluent.Switch(Elements.Text("On"), Signal.Create(true)),
            () => Fluent.Button(Elements.Text("Open"), static () => { }),
            () => Fluent.TextField(Signal.Create(string.Empty)).MinWidth(200),
        ];
        int n = made.Length;
        var parts = new Element[n + 3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var rows = new Element[n + 3];
                for (int i = 0; i < n; i++)
                {
                    int at = i;
                    rows[i] = Fluent.SettingsCard(Elements.Text("Setting"), () => parts[at] = made[at]()).Width(600);
                }

                rows[n] = Box(parts[n] = Fluent.TextField(Signal.Create(string.Empty)));
                rows[n + 1] = Box(parts[n + 1] = Fluent.Switch(Elements.Text("On"), Signal.Create(true)));
                rows[n + 2] = Box(parts[n + 2] = Fluent.Button(Elements.Text("Open"), static () => { }));
                return Column(rows).AlignItems(AlignItems.FlexStart);
            },
            Options(Light) with
            {
                Width = 700,
                Height = 1300,
            }
        );
        _ = app.PumpAndSettle();
        float[] widths = [.. parts.Select(p => Absolute(app, p.Node).Width)];

        Assert.Equal([120f, 120f, 120f, 120f, 120f], widths[..5]);
        Assert.True(widths[5] >= 120, $"{widths[5]}");
        Assert.Equal(250f, widths[6], 0.5f);
        Assert.Equal(widths[n + 1], widths[7], 0.5f);
        Assert.Equal(widths[n + 2], widths[8], 0.5f);
        Assert.Equal(200f, widths[9], 0.5f);
        Assert.True(widths[n] < 120, $"{widths[n]}");
    }

    /// <summary>
    /// A description longer than the row wraps in the room the part leaves, and the part keeps the width it has beside a short
    /// description, as in SettingsCard's Auto column (Issue #1584).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of four rows 600 wide titled "Theme": two whose part is the text "Version 1.2.3 of the app" and two
    ///   whose part is a button of the text "Check for updates now"; of each pair, one described "Short", the other by a text of
    ///   about 1,400 characters.
    ///
    /// Steps:
    /// - Pump; read the parts' rectangles and the long descriptions' heights.
    ///
    /// Expected:
    /// - Each part as wide and as high beside the long description as beside the short one, its end 17 from the row's end; each
    ///   long description higher than one line of 16 and ending before its part.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Card_LongDescription_WrapsAndThePartKeepsItsWidth()
    {
        string longText = string.Concat(Enumerable.Repeat("A long description of the setting. ", 40));
        var rows = new Element[4];
        var parts = new Element[4];
        var descriptions = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < 4; i++)
                {
                    int index = i;
                    descriptions[i] = Elements.Text(i % 2 == 0 ? "Short" : longText);
                    rows[i] = Fluent
                        .SettingsCard(
                            Elements.Text("Theme"),
                            () =>
                                parts[index] =
                                    index < 2
                                        ? Elements.Text("Version 1.2.3 of the app")
                                        : Fluent.Button(Elements.Text("Check for updates now"), () => { }),
                            new SettingsCardOptions { Description = descriptions[i] }
                        )
                        .Width(600);
                }

                return Column(rows);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        for (int i = 0; i < 4; i += 2)
        {
            Rect row = Absolute(app, rows[i + 1].Node);
            Rect shortPart = Absolute(app, parts[i].Node);
            Rect longPart = Absolute(app, parts[i + 1].Node);
            Rect description = Absolute(app, descriptions[i + 1].Node);
            Assert.Equal((shortPart.Width, shortPart.Height), (longPart.Width, longPart.Height));
            Assert.Equal(17f, row.X + row.Width - (longPart.X + longPart.Width));
            Assert.True(description.Height > 16, $"The description is {description.Height} high.");
            Assert.True(description.X + description.Width <= longPart.X, $"The description ends at {description.X + description.Width}.");
        }
    }

    /// <summary>
    /// A settings row with an action is a button named by the title and described by the description, with a chevron at its end;
    /// a click, Enter, and Space run the action, and it takes the card's fills under the pointer and pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row 600 wide titled "Accounts", described "Sign in", whose action counts.
    ///
    /// Steps:
    /// - Pump; read the row's role, name, and description and its looks hovered and pressed. Click it; focus it and press Enter and
    ///   Space; read the count.
    ///
    /// Expected:
    /// - A button "Accounts" described "Sign in"; hovered colorNeutralCardBackgroundHover, pressed colorNeutralCardBackgroundPressed;
    ///   3 runs.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClickableCard_IsAButtonNamedByTheTitle_RunsItsAction()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        int runs = 0;
        Element row = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                row = Fluent
                    .SettingsCard(
                        Elements.Text("Accounts"),
                        null,
                        new SettingsCardOptions { Description = Elements.Text("Sign in"), OnClick = () => runs++ }
                    )
                    .Width(600);
                return Column(row);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo info = app.AccessibilityOf(row);
        NodeVisual visual = Visual(app, row);
        app.Pointer.Click(row);
        _ = app.PumpAndSettle();
        _ = app.Focus(row);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();

        Assert.Equal((SemanticsRole.Button, "Accounts", "Sign in"), (info.Role, info.Name, info.Description));
        Assert.Equal(new Paint(c.ColorNeutralCardBackgroundHover), visual.States!.Hovered!.Value.Background);
        Assert.Equal(new Paint(c.ColorNeutralCardBackgroundPressed), visual.States.Pressed!.Value.Background);
        Assert.Equal(3, runs);
    }

    /// <summary>
    /// In high contrast, a settings row that is a button takes the OS's colors of a button: ButtonFace under ButtonText, and
    /// HighlightText under Highlight's text and border while hovered.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast of a row titled "Accounts" whose action does nothing.
    ///
    /// Steps:
    /// - Pump; read the row's fill, border, and hovered look, and the color the frame draws the title in.
    ///
    /// Expected:
    /// - The fill colorBrandBackground (ButtonFace), the border and the title colorNeutralForegroundOnBrand (ButtonText), and
    ///   hovered colorNeutralForeground1Hover (HighlightText) under colorBrandBackgroundHover (Highlight).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClickableCard_InHighContrast_TakesTheButtonsSystemColors()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, DarkContrast).Colors;
        Element row = default;
        Element title = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                row = Fluent.SettingsCard(title = Elements.Text("Accounts"), null, new SettingsCardOptions { OnClick = () => { } }).Width(600);
                return Column(row);
            },
            Options(HighContrast) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        NodeVisual visual = Visual(app, row);

        Assert.Equal(c.ColorBrandBackground, visual.Background!.Value);
        Assert.Equal(c.ColorNeutralForegroundOnBrand, visual.BorderPaint!.Value);
        Assert.Equal(c.ColorNeutralForegroundOnBrand, FluentStateGroupTests.GlyphIn(app, title.Node));
        Assert.Equal(
            new PaintStyle
            {
                Background = c.ColorNeutralForeground1Hover,
                BorderPaint = c.ColorBrandBackgroundHover,
                Foreground = c.ColorBrandBackgroundHover,
            },
            visual.States!.Hovered
        );
    }

    /// <summary>
    /// A disabled settings row draws its title, its description, and its chevron in colorNeutralForegroundDisabled, by its own mark
    /// or by an ancestor's, and keeps its fill and its border (SettingsCard.xaml lines 268 to 295; Issue #1095).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of three rows that are buttons, titled "Accounts" and described "Sign in": one enabled, one
    ///   disabled, and one in a disabled column.
    ///
    /// Steps:
    /// - Pump; read the colors the frame draws each row's title, description, and chevron in, and each row's fill and border.
    ///
    /// Expected:
    /// - The enabled row's title and chevron in the title's color and its description in the description's (colorNeutralForeground1
    ///   and colorNeutralForeground2; in high contrast colorNeutralForegroundOnBrand, ButtonText, for both); the other two rows' in
    ///   colorNeutralForegroundDisabled; all three rows in colorNeutralCardBackground (ButtonFace) with the same border.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task DisabledCard_TheTextAndTheChevron_DrawInTheDisabledColor(ThemeVariant variant)
    {
        (SystemAppearance os, HighContrastColors? contrast) = variant switch
        {
            ThemeVariant.Light => (Light, (HighContrastColors?)null),
            ThemeVariant.Dark => (Dark, null),
            _ => (HighContrast, DarkContrast),
        };
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, contrast).Colors;
        bool high = variant == ThemeVariant.HighContrast;
        (Color title, Color text, Color fill, Color border) = high
            ? (c.ColorNeutralForegroundOnBrand, c.ColorNeutralForegroundOnBrand, c.ColorBrandBackground, c.ColorNeutralForegroundOnBrand)
            : (c.ColorNeutralForeground1, c.ColorNeutralForeground2, c.ColorNeutralCardBackground, c.ColorNeutralStroke2);
        var rows = new (Element Row, Element Title, Element Description)[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    Element header = Elements.Text("Accounts");
                    Element description = Elements.Text("Sign in");
                    Element row = Fluent.SettingsCard(header, null, new SettingsCardOptions { Description = description, OnClick = () => { } });
                    rows[i] = (row, header, description);
                }

                return Column(rows[0].Row, rows[1].Row.Disabled(true), Column(rows[2].Row).Disabled(true)).Width(600);
            },
            Options(os) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        (Color, Color, Color) Drawn(int i) =>
            (
                FluentStateGroupTests.GlyphIn(app, rows[i].Title.Node),
                FluentStateGroupTests.GlyphIn(app, rows[i].Description.Node),
                FluentStateGroupTests.GlyphIn(app, Chevron(app, rows[i].Row))
            );
        Color off = c.ColorNeutralForegroundDisabled;

        Assert.Equal((title, text, title), Drawn(0));
        Assert.Equal((off, off, off), Drawn(1));
        Assert.Equal((off, off, off), Drawn(2));
        Assert.All(rows, r =>
            Assert.Equal(
                ((Paint?)fill, (Paint?)border, (Paint?)null, (Paint?)null),
                (
                    Visual(app, r.Row).Background,
                    Visual(app, r.Row).BorderPaint,
                    Visual(app, r.Row).States!.Disabled?.Background,
                    Visual(app, r.Row).States!.Disabled?.BorderPaint
                )
            )
        );
    }

    /// <summary>
    /// A settings row that is a button draws its title in the row's foreground under the pointer and pressed, and pressed its
    /// description too; its chevron keeps its color (SettingsCard.xaml lines 207 to 267; Issue #1095).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of a row that is a button, titled "Accounts" and described "Sign in": light, then in high contrast.
    ///
    /// Steps:
    /// - Light: move the pointer onto the row and press it; read the colors the frame draws the title and the description in. High
    ///   contrast: move the pointer onto the row; read the title's, the description's, and the chevron's.
    ///
    /// Expected:
    /// - Light and pressed: both colorNeutralForeground2 (TextFillColorSecondary). High contrast and hovered: the title
    ///   colorBrandBackgroundHover (Highlight), the description and the chevron colorNeutralForegroundOnBrand (ButtonText).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClickableCard_UnderThePointer_TheTitleTakesTheRowsForeground()
    {
        FluentColors light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        FluentColors high = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, DarkContrast).Colors;
        var seen = new List<Color>();
        foreach (bool contrast in new[] { false, true })
        {
            Element row = default;
            Element header = default;
            Element description = default;
            await using HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    row = Fluent
                        .SettingsCard(
                            header = Elements.Text("Accounts"),
                            null,
                            new SettingsCardOptions { Description = description = Elements.Text("Sign in"), OnClick = () => { } }
                        )
                        .Width(600);
                    return Column(row);
                },
                Options(contrast ? HighContrast : Light) with
                {
                    Renderer = () => new WarpRenderer(),
                }
            );
            _ = app.PumpAndSettle();
            Rect box = app.Frames.WindowBox(row.Node);
            app.Pointer.Move((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
            if (!contrast)
            {
                app.Pointer.Down();
            }

            _ = app.PumpAndSettle();
            seen.Add(FluentStateGroupTests.GlyphIn(app, header.Node));
            seen.Add(FluentStateGroupTests.GlyphIn(app, description.Node));
            if (contrast)
            {
                seen.Add(FluentStateGroupTests.GlyphIn(app, Chevron(app, row)));
            }
            else
            {
                app.Pointer.Up();
            }

            _ = app.PumpAndSettle();
        }

        Assert.Equal(
            [
                light.ColorNeutralForeground2,
                light.ColorNeutralForeground2,
                high.ColorBrandBackgroundHover,
                high.ColorNeutralForegroundOnBrand,
                high.ColorNeutralForegroundOnBrand,
            ],
            seen
        );
    }

    /// <summary>
    /// A settings expander's header is the expander's button, named by the title and described by the description; the part in it
    /// takes its own presses and keys and does not open the rows; a press elsewhere on the header opens them, and each row below has
    /// a border above it alone, a padding of 58 before it, and is at least 52 high.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a closed expander 600 wide titled "Sound", described "Volume", whose part is a button 60 × 32 that
    ///   counts, and whose rows are one row titled "Output".
    ///
    /// Steps:
    /// - Pump; read the header button's role, name, and description. Click the part; focus it and press Space; read the count and
    ///   whether the rows are open. Click the title; read whether the rows are open, and the row's border, padding, and height.
    ///
    /// Expected:
    /// - A closed disclosure "Sound" described "Volume" (the part is named "Sound" too, by the title); 2 presses of the part and the rows still closed; open after the click
    ///   on the title; the row's border (0, 1, 0, 0), its title 58 from its start, and 52 high.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Expander_HeaderNamedByTheTitle_ThePartTakesItsOwnPresses()
    {
        var open = Signal.Create(false);
        int presses = 0;
        Element header = default;
        Element part = default;
        Element output = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                header = Elements.Text("Sound");
                Element expander = Fluent.SettingsExpander(
                    open,
                    header,
                    () => [Fluent.SettingsCard(output = Elements.Text("Output"))],
                    () => part = Primitive.Button(Box().Width(60).Height(32), () => presses++),
                    new SettingsCardOptions { Description = Elements.Text("Volume") }
                );
                return Column(expander.Width(600));
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Element button = Assert.Single(app.FindByRole(SemanticsRole.Disclosure, "Sound"));
        AccessibilityNodeInfo info = app.AccessibilityOf(button);
        app.Pointer.Click(part);
        _ = app.PumpAndSettle();
        _ = app.Focus(part);
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();
        bool afterPart = open.Peek();
        app.Pointer.Click(header);
        _ = app.PumpAndSettle();
        NodeHandle row = Row(app, output.Node);
        Rect rowBox = Absolute(app, row);
        Rect title = Absolute(app, output.Node);
        Edges border = app.Tree.Nodes.GetRef(row).Layout.Border;

        Assert.Equal(("Sound", "Volume", false), (info.Name, info.Description, info.IsExpanded));
        Assert.Equal(2, presses);
        Assert.False(afterPart);
        Assert.True(open.Peek());
        Assert.Equal((0f, 1f, 0f, 0f), (border.Left, border.Top, border.Right, border.Bottom));
        Assert.Equal(58f, title.X - rowBox.X);
        Assert.Equal(52f, rowBox.Height);
    }

    /// <summary>
    /// A settings expander's header draws its title in the expander's header color and its description in the description's, and
    /// its rows below draw theirs as a settings row does; disabled, by the rows' own mark or by the expander's, all of them draw in
    /// colorNeutralForegroundDisabled (SettingsCard.xaml lines 268 to 295; Issue #1095).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of two open expanders 600 wide titled "Sound" and described "Volume", each with two rows below
    ///   titled "Output" and described "Speakers", the first a button and the second disabled; the second expander disabled.
    ///
    /// Steps:
    /// - Pump; read the colors the frame draws each header's title and description in, and each row's title and description.
    ///
    /// Expected:
    /// - The enabled expander: its title colorNeutralForeground1 (in high contrast ButtonText, colorNeutralForegroundOnBrand) and its
    ///   description colorNeutralForeground2 (ButtonText); its first row's the same two, and its chevron the title's; its disabled
    ///   row's colorNeutralForegroundDisabled. The disabled expander: its header's and both rows' colorNeutralForegroundDisabled.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task Expander_TheHeaderAndTheRows_DrawTheirTextInTheirColors(ThemeVariant variant)
    {
        (SystemAppearance os, HighContrastColors? contrast) = variant switch
        {
            ThemeVariant.Light => (Light, (HighContrastColors?)null),
            ThemeVariant.Dark => (Dark, null),
            _ => (HighContrast, DarkContrast),
        };
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, contrast).Colors;
        (Color title, Color text) =
            variant == ThemeVariant.HighContrast
                ? (c.ColorNeutralForegroundOnBrand, c.ColorNeutralForegroundOnBrand)
                : (c.ColorNeutralForeground1, c.ColorNeutralForeground2);
        Color off = c.ColorNeutralForegroundDisabled;
        var made = new ExpanderNodes[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Expander(out made[0]), Expander(out made[1]).Disabled(true)).Width(600),
            Options(os) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        Color Glyph(Element e) => FluentStateGroupTests.GlyphIn(app, e.Node);
        (Color, Color, Color, Color, Color, Color, Color) Drawn(ExpanderNodes n) =>
            (
                Glyph(n.Title),
                Glyph(n.Description),
                Glyph(n.Clickable.Title),
                Glyph(n.Clickable.Description),
                FluentStateGroupTests.GlyphIn(app, Chevron(app, n.Clickable.Row)),
                Glyph(n.Disabled.Title),
                Glyph(n.Disabled.Description)
            );

        Assert.Equal((title, text, title, text, title, off, off), Drawn(made[0]));
        Assert.Equal((off, off, off, off, off, off, off), Drawn(made[1]));
    }

    /// <summary>
    /// In high contrast, under the pointer, a settings expander's header draws its title in Highlight, as the expander's header does,
    /// and keeps its description in ButtonText; a row below that is a button draws its title in Highlight and keeps its description
    /// and its chevron in ButtonText (SettingsCard.xaml lines 207 to 267; Issue #1095).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in high contrast of an open expander 600 wide titled "Sound" and described "Volume", whose first row below,
    ///   titled "Output" and described "Speakers", is a button.
    ///
    /// Steps:
    /// - Move the pointer onto the header's title; read the colors the frame draws the header's title and description in. Move it
    ///   onto the row's title; read the row's title's, description's, and chevron's.
    ///
    /// Expected:
    /// - colorBrandBackgroundHover (Highlight) and colorNeutralForegroundOnBrand (ButtonText) for the header; Highlight, ButtonText,
    ///   and ButtonText for the row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Expander_InHighContrast_UnderThePointer_TheTitlesTakeHighlight()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, DarkContrast).Colors;
        ExpanderNodes made = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Expander(out made)).Width(600),
            Options(HighContrast) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        MoveOnto(app, made.Title);
        _ = app.PumpAndSettle();
        (Color, Color) header = (FluentStateGroupTests.GlyphIn(app, made.Title.Node), FluentStateGroupTests.GlyphIn(app, made.Description.Node));
        MoveOnto(app, made.Clickable.Title);
        _ = app.PumpAndSettle();
        (Color, Color, Color) row = (
            FluentStateGroupTests.GlyphIn(app, made.Clickable.Title.Node),
            FluentStateGroupTests.GlyphIn(app, made.Clickable.Description.Node),
            FluentStateGroupTests.GlyphIn(app, Chevron(app, made.Clickable.Row))
        );

        Color highlight = c.ColorBrandBackgroundHover;
        Color buttonText = c.ColorNeutralForegroundOnBrand;
        Assert.Equal((highlight, buttonText), header);
        Assert.Equal((highlight, buttonText, buttonText), row);
    }

    /// <summary>
    /// A disabled settings row that holds a part draws its title and its description in colorNeutralForegroundDisabled, as one
    /// without a part does (SettingsCard.xaml lines 268 to 295; Issue #1095).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of the variant, of two rows 600 wide titled "Accounts" and described "Sign in", each holding a button 60 × 32;
    ///   the second disabled.
    ///
    /// Steps:
    /// - Pump; read the colors the frame draws each row's title and description in.
    ///
    /// Expected:
    /// - The first row's colorNeutralForeground1 and colorNeutralForeground2 (in high contrast ButtonText for both); the second's
    ///   colorNeutralForegroundDisabled for both.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    [InlineData(ThemeVariant.HighContrast)]
    public async Task DisabledCard_WithAPart_TheTextDrawsInTheDisabledColor(ThemeVariant variant)
    {
        (SystemAppearance os, HighContrastColors? contrast) = variant switch
        {
            ThemeVariant.Light => (Light, (HighContrastColors?)null),
            ThemeVariant.Dark => (Dark, null),
            _ => (HighContrast, DarkContrast),
        };
        FluentColors c = FluentTheme.Create(variant, Density.Standard, null, contrast).Colors;
        (Color title, Color text) =
            variant == ThemeVariant.HighContrast
                ? (c.ColorNeutralForegroundOnBrand, c.ColorNeutralForegroundOnBrand)
                : (c.ColorNeutralForeground1, c.ColorNeutralForeground2);
        var rows = new (Element Row, Element Title, Element Description)[2];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    Element header = Elements.Text("Accounts");
                    Element description = Elements.Text("Sign in");
                    Element row = Fluent.SettingsCard(
                        header,
                        () => Primitive.Button(Box().Width(60).Height(32), () => { }),
                        new SettingsCardOptions { Description = description }
                    );
                    rows[i] = (row, header, description);
                }

                return Column(rows[0].Row, rows[1].Row.Disabled(true)).Width(600);
            },
            Options(os) with
            {
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        (Color, Color) Drawn(int i) =>
            (FluentStateGroupTests.GlyphIn(app, rows[i].Title.Node), FluentStateGroupTests.GlyphIn(app, rows[i].Description.Node));
        Color off = c.ColorNeutralForegroundDisabled;

        Assert.Equal((title, text), Drawn(0));
        Assert.Equal((off, off), Drawn(1));
    }

    /// <summary>
    /// A settings expander takes no action of its own: options with one are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app whose root makes a settings expander with an action.
    ///
    /// Steps:
    /// - Start the app; take its reports.
    ///
    /// Expected:
    /// - One ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Expander_WithAnAction_IsRefused()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                try
                {
                    return Fluent.SettingsExpander(
                        Signal.Create(false),
                        Elements.Text("Sound"),
                        () => [],
                        null,
                        new SettingsCardOptions { OnClick = () => { } }
                    );
                }
                catch (ArgumentException exception)
                {
                    ErrorReporting.Report(exception, ExceptionSource.Effect);
                    return Box();
                }
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.IsType<ArgumentException>(Assert.Single(app.TakeExceptions()).Exception);
    }

    // An open settings expander titled "Sound" and described "Volume", whose rows below are a button and a disabled row, each titled
    // "Output" and described "Speakers".
    private static Element Expander(out ExpanderNodes made)
    {
        Element title = Elements.Text("Sound");
        Element description = Elements.Text("Volume");
        CardNodes clickable = default;
        CardNodes disabled = default;
        Element expander = Fluent.SettingsExpander(
            Signal.Create(true),
            title,
            () => [Card(out clickable, () => { }), Card(out disabled, null).Disabled(true)],
            null,
            new SettingsCardOptions { Description = description }
        );
        made = new ExpanderNodes(title, description, clickable, disabled);
        return expander;
    }

    // Moves the pointer onto the middle of a node.
    private static void MoveOnto(HeadlessApp app, Element element)
    {
        Rect box = app.Frames.WindowBox(element.Node);
        app.Pointer.Move((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
    }

    // A settings row titled "Output" and described "Speakers".
    private static Element Card(out CardNodes made, Action? onClick)
    {
        Element title = Elements.Text("Output");
        Element description = Elements.Text("Speakers");
        Element row = Fluent.SettingsCard(title, null, new SettingsCardOptions { Description = description, OnClick = onClick });
        made = new CardNodes(row, title, description);
        return row;
    }

    // The row among an expander's rows that holds a node: its nearest ancestor with a border above it.
    private static NodeHandle Row(HeadlessApp app, NodeHandle node)
    {
        NodeHandle at = node;
        while (app.Tree.Nodes.GetRef(at).Layout.Border.Top == 0)
        {
            at = app.Tree.Nodes.GetRef(at).Parent;
        }

        return at;
    }

    // The chevron of a row that is a button: the last child of the row's content.
    private static NodeHandle Chevron(HeadlessApp app, Element row) => app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(row.Node).FirstChild).LastChild;

    private static float FontSizeOf(HeadlessApp app, Element element) => app.Tree.TextStyleOf(element.Node).Size;

    // A node's rectangle in the window: its rectangle moved by each ancestor's.
    private static Rect Absolute(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        for (NodeHandle up = app.Tree.Nodes.GetRef(node).Parent; !up.IsNone; up = app.Tree.Nodes.GetRef(up).Parent)
        {
            Rect at = app.Tree.GetRect(up);
            rect = new Rect(rect.X + at.X, rect.Y + at.Y, rect.Width, rect.Height);
        }

        return rect;
    }

    private readonly record struct CardNodes(Element Row, Element Title, Element Description);

    private readonly record struct ExpanderNodes(Element Title, Element Description, CardNodes Clickable, CardNodes Disabled);
}
