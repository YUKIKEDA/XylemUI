using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent settings rows (design §13.1, "設定の行"): the shapes of the Windows Community Toolkit's SettingsCard and
// SettingsExpander at CommunityToolkit/Windows 73f08346. SC is components/SettingsControls/src/SettingsCard/SettingsCard.xaml, SCS its
// SettingsCard.cs, and SE components/SettingsControls/src/SettingsExpander/SettingsExpander.xaml.
public static partial class Fluent
{
    private static readonly SettingsCardOptions DefaultSettingsCard = new();

    // Whether a settings row is made among a settings expander's rows, which take the item's look.
    private static readonly Context<bool> SettingsItem = new(false);

    /// <summary>
    /// Makes a settings row, the Windows Community Toolkit's SettingsCard (design §13.1, "設定の行"): the title, with the description
    /// below it, at the start, and the part at the end. The title names the part (its labelled-by) and the description describes it
    /// (its described-by); the row is no group of its own. While the row is narrower than 476, the part wraps below the title, 8
    /// below it, at the start. The row has a padding of 16, is at least 68 high and 148 wide, and has a border of 1 and corners of 4;
    /// the title is in <see cref="FluentTypography.Body1"/> and the description in <see cref="FluentTypography.Caption1"/>, 24
    /// before the part. With <see cref="SettingsCardOptions.OnClick"/> the row is a button, named by the title and described by the
    /// description, with a chevron of 13 at its end, 14 after the part, and a click, Enter, or Space runs the action; a part in it
    /// takes its own presses and keys. The colors are SettingsCard's resources mapped to Fluent 2's tokens: the fill
    /// <see cref="FluentColors.ColorNeutralCardBackground"/>, <see cref="FluentColors.ColorNeutralCardBackgroundHover"/> under the
    /// pointer, and <see cref="FluentColors.ColorNeutralCardBackgroundPressed"/> pressed; the border
    /// <see cref="FluentColors.ColorNeutralStroke2"/>; the title <see cref="FluentColors.ColorNeutralForeground1"/>
    /// (<see cref="FluentColors.ColorNeutralForeground2"/> pressed), and the description
    /// <see cref="FluentColors.ColorNeutralForeground2"/>. In high contrast, the face and the text of a button, and the highlight
    /// under the pointer and pressed.
    /// </summary>
    /// <param name="header">The title: a node of the current tree with no parent.</param>
    /// <param name="content">Makes the part at the end, in which a part finds the row's field with <see cref="FieldContext.Current"/>;
    /// <see langword="null"/> for a row with no part.</param>
    /// <param name="options">The description and the action of a click; <see langword="null"/> for neither.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or the calling thread is not the UI thread.</exception>
    /// <exception cref="ArgumentException">The title or the description is no node, is of another window, or has a parent.</exception>
    [UiThreadOnly]
    public static Element SettingsCard(Element header, Func<Element>? content = null, SettingsCardOptions? options = null)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        options ??= DefaultSettingsCard;
        var dress = new SettingsDress(theme, nested: false);
        Element body = dress.Body(header, content, options.Description, options.OnClick is not null);
        Element row = options.OnClick is { } onClick ? Clickable(body, header, options.Description, onClick) : Box(body);
        dress.Frame(row, options.OnClick is not null, SettingsItem.Use());
        return row;
    }

    /// <summary>
    /// Makes a settings row that opens rows below it, the Windows Community Toolkit's SettingsExpander (design §13.1, "設定の行"): an
    /// expander (<see cref="Expander"/>) whose header holds the title, the description, and the part, as a
    /// <see cref="SettingsCard"/> does, and whose content holds the rows <paramref name="items"/> makes, each with a border of 1 above
    /// it, a padding of 58 before it, 8 above and below it, and 44 after it, and at least 52 high. The header is the expander's
    /// button, named by the title and described by the description; the part in it takes its own presses and keys, so that they do
    /// not open the rows. The colors are those of <see cref="SettingsCard"/> and of the expander's content.
    /// </summary>
    /// <param name="isExpanded">Whether the rows below are open.</param>
    /// <param name="header">The title: a node of the current tree with no parent.</param>
    /// <param name="items">Makes the rows below, each of them made with <see cref="SettingsCard"/>, in the order they show.</param>
    /// <param name="content">Makes the part in the header; <see langword="null"/> for none.</param>
    /// <param name="options">The description; <see cref="SettingsCardOptions.OnClick"/> is not taken, since a click opens the rows.
    /// <see langword="null"/> for no description.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isExpanded"/> or <paramref name="items"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options give <see cref="SettingsCardOptions.OnClick"/>; or the title or the
    /// description is no node, is of another window, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, there is no
    /// current scope, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element SettingsExpander(
        Signal<bool> isExpanded,
        Element header,
        Func<IReadOnlyList<Element>> items,
        Func<Element>? content = null,
        SettingsCardOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(isExpanded);
        ArgumentNullException.ThrowIfNull(items);
        options ??= DefaultSettingsCard;
        if (options.OnClick is not null)
        {
            throw new ArgumentException("A click on a settings expander's header opens its rows: it takes no action of its own.", nameof(options));
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var dress = new SettingsDress(theme, nested: true);
        Element body = dress.Body(header, content, options.Description, clickable: false);
        Element description = options.Description;
        var expander = new ExpanderOptions
        {
            Motion = WinUiExpandMotion,
            Frame = parts =>
            {
                _ = parts.Button.LabelledBy(header);
                if (!description.IsNone)
                {
                    _ = parts.Button.DescribedBy(description);
                }

                return new ExpanderDress(theme, parts, up: false).Frame;
            },
        };
        return Primitive.Expander(isExpanded, body, () => SettingsItems(theme, items), expander);
    }

    // The rows below a settings expander (SE lines 25 to 42, 133, and 270 to 272): no padding around them, at least 16 high, in the
    // expander's content's fill and border, the rows in a column. Each row, made under the context, takes the item's look.
    private static Element SettingsItems(IReadOnlySignal<FluentTheme> theme, Func<IReadOnlyList<Element>> items)
    {
        Element box = Box(SettingsItem.Provide(true, () => Column([.. items()]))).MinHeight(SettingsSizes.ExpanderContentMinHeight);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            ExpanderLooks looks = ExpanderLooks.Of(t);
            float stroke = t.Sizes.StrokeWidths.StrokeWidthThin;
            _ = box.Background(looks.ContentFill)
                .Border(new BorderWidths(stroke, 0, stroke, stroke), looks.ContentBorder)
                .CornerRadius(new CornerRadii(0, 0, ExpanderSizes.Radius, ExpanderSizes.Radius));
        });
        return box;
    }

    // The row that runs an action: a button named by the title and described by the description.
    private static Element Clickable(Element body, Element header, Element description, Action onClick)
    {
        Element button = Primitive.Button(body, onClick).LabelledBy(header);
        return description.IsNone ? button : button.DescribedBy(description);
    }

    // SettingsCard's sizes (SC lines 98 to 110) and SettingsExpander's (SE lines 15 to 19 and 30).
    private static class SettingsSizes
    {
        // SC line 99: SettingsCardPadding.
        public const float Padding = 16;

        // SC lines 100 and 101: SettingsCardMinWidth and SettingsCardMinHeight.
        public const float MinWidth = 148;

        // SC line 105: SettingsCardContentMinWidth, the least width of a text field, a number box, or a slider in a row (SC lines
        // 146 to 163).
        public const float ContentMinWidth = 120;

        public const float MinHeight = 68;

        // SC line 98: SettingsCardBorderThickness, and ControlCornerRadius (SC line 124).
        public const float BorderWidth = 1;

        public const float Radius = 4;

        // SC line 411, the HeaderPanel's margin: 24 after the title and the description.
        public const float HeaderAfter = 24;

        // SC lines 107 and 108: SettingsCardActionIconMargin and SettingsCardActionIconMaxSize.
        public const float ActionBefore = 14;

        public const float ActionSize = 13;

        // SC line 109: SettingsCardVerticalHeaderContentSpacing, between the title and a part wrapped below it.
        public const float WrappedSpacing = 8;

        // SC line 110: SettingsCardWrapThreshold.
        public const float WrapThreshold = 476;

        // SE line 15: SettingsExpanderHeaderPadding, 16, 16, 4, 16, inside the expander's header padding of 16 before it.
        public const float ExpanderHeaderEnd = 4;

        // SE lines 16 and 30: SettingsExpanderItemPadding, 58, 8, 44, 8, and the items' least height.
        public const float ItemStart = 58;

        public const float ItemBlock = 8;

        public const float ItemEnd = 44;

        public const float ItemMinHeight = 52;

        // SE line 19: SettingsExpanderContentMinHeight.
        public const float ExpanderContentMinHeight = 16;
    }

    // One settings row's parts and look: the title and the description in a column, the part after them, which wraps below them
    // while the row is narrower than the threshold, and the row's fill, border, and text colors from the looks of its theme.
    private sealed class SettingsDress
    {
        // A property grid's row: the room between the name and the reset button.
        private const float ResetGap = 4;

        private readonly IReadOnlySignal<FluentTheme> _theme;
        private readonly bool _nested;
        private readonly StateGroup _group = new();
        private Element _header;
        private Element _description;
        private Element _descriptionBox;
        private Element _chevron;

        public SettingsDress(IReadOnlySignal<FluentTheme> theme, bool nested) => (_theme, _nested) = (theme, nested);

        // The title, the description, and the part: through a field when there is a part, which names it by the title and describes
        // it by the description.
        public Element Body(Element header, Func<Element>? content, Element description, bool clickable)
        {
            (_header, _description) = (header, description);
            _descriptionBox = description.IsNone ? default : Box(description);
            Element body = content is null
                ? Lay(Text(header, _descriptionBox.IsNone ? null : _descriptionBox), default)
                : Primitive.Field(
                    header,
                    content,
                    new FieldOptions
                    {
                        Help = description.IsNone ? null : description,
                        Layout = parts => Lay(Text(parts.Label!.Value, parts.Help is null ? null : _descriptionBox), parts.Control),
                    }
                );
            _ = Effect.Create(() => Apply(_theme.Get()));
            if (!clickable)
            {
                return body;
            }

            // The chevron at the end of a row that is a button (SCS line 73: E974, ChevronRight; SC's action icon holder).
            _chevron = Box(Primitive.Icon(FluentIcons.ChevronRight12Regular, SettingsSizes.ActionSize)).Margin(SettingsSizes.ActionBefore, 0, 0, 0);
            _ = body.FlexGrow(1).MinWidth(0);
            return Row(body, _chevron).AlignItems(AlignItems.Center);
        }

        // A property grid's row (design §13.1, "PropertyGrid の値"): the parts the grid made and named, laid out as a row that is not
        // a button, the reset button 4 after the name (the owner's decision in Issue #1095) and the field's message under the
        // description.
        public Element PropertyRow(PropertyRowLook parts)
        {
            (_header, _description) = (parts.Name, parts.Description);

            // The description in the box that Apply gives its color and its disabled look, as in Body.
            _descriptionBox = Box(parts.Description);
            Element title = Row(parts.Name, parts.Reset).AlignItems(AlignItems.Center).Gap(ResetGap);
            Element text = parts.Message is { } message ? Column(title, _descriptionBox, message) : Column(title, _descriptionBox);
            Element body = Lay(text, parts.Editor);
            _ = Effect.Create(() => Apply(_theme.Get()));
            return body;
        }

        // The row's box: its padding, sizes, and corners, and its colors as the theme changes. A row among a settings expander's
        // rows has a border above it alone, square corners, and the item's padding and least height (SE lines 25 to 42). The title's
        // color is the row's, so that the row's states reach a title that is a text leaf: a leaf's own color would win over them
        // (design §5.0, "The color of text"; Issue #1095). Under the pointer and pressed, the title takes the row's foreground, and
        // pressed the description takes it too (SC lines 207 to 267); disabled, the title, the description, and the chevron take
        // the disabled color (SC lines 268 to 295). The fill and the border do not change while disabled: SC defines their disabled
        // resources (lines 17, 18, 35, and 36) but no state uses them, and a disabled row is not hovered or pressed.
        public void Frame(Element row, bool clickable, bool item)
        {
            _ = item
                ? row.Padding(
                        SettingsSizes.ItemStart,
                        SettingsSizes.ItemBlock,
                        clickable ? SettingsSizes.Padding : SettingsSizes.ItemEnd,
                        SettingsSizes.ItemBlock
                    )
                    .MinHeight(SettingsSizes.ItemMinHeight)
                : row.Padding(SettingsSizes.Padding).MinHeight(SettingsSizes.MinHeight).CornerRadius(SettingsSizes.Radius);
            _ = row.MinWidth(SettingsSizes.MinWidth);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                SettingsLooks looks = SettingsLooks.Of(t);
                _ = row.Background(looks.Fill)
                    .Border(item ? new BorderWidths(0, looks.BorderWidth, 0, 0) : new BorderWidths(looks.BorderWidth), looks.Border)
                    .Foreground(looks.Title)
                    .Disabled(looks.Disabled);
                if (clickable)
                {
                    _ = row.StateGroup(_group).Hovered(looks.Hovered).Pressed(looks.Pressed).FocusVisible(looks.Focus);
                    if (!_descriptionBox.IsNone)
                    {
                        _ = _descriptionBox.GroupPressed(_group, looks.DescriptionPressed);
                    }

                    // The chevron keeps its color under the pointer and pressed: SC's pointer states leave the action icon (lines 207 to
                    // 267).
                    var rest = new PaintStyle { Foreground = looks.Title };
                    _ = _chevron.GroupHovered(_group, rest).GroupPressed(_group, rest);
                }
            });
        }

        // The title and the description in a column.
        private static Element Text(Element header, Element? description) => description is { } help ? Column(header, help) : Column(header);

        // The text and the part in a row, the part at the end; the part wraps below the text while the row is narrower than the
        // threshold (SC lines 313 to 326: the RightWrapped state). The text takes the room the part leaves from a basis of 0, so a
        // long description wraps and the part keeps its width, as in SettingsCard's columns of Auto, *, Auto, and Auto (SC lines 199
        // to 205), whose part is in an Auto column (lines 452 to 454). With the text's basis its content's width, a description
        // wider than the row would shrink the part too (Issue #1584).
        private Element Lay(Element text, Element control)
        {
            if (control.IsNone)
            {
                return text;
            }

            if (SettingsField.IsMarked(control))
            {
                _ = ThemeLayout.AtLeastWide(control, SettingsSizes.ContentMinWidth);
            }

            _ = text.Flex(1).MinWidth(0).Margin(0, 0, SettingsSizes.HeaderAfter, 0);
            Element row = Row(text, control).AlignItems(AlignItems.Center);
            if (_nested)
            {
                _ = row.Padding(0, SettingsSizes.Padding, SettingsSizes.ExpanderHeaderEnd, SettingsSizes.Padding);
            }

            var wrap = new ThemeLayout.RowWrap(row, SettingsSizes.WrappedSpacing);
            var size = new LayoutSizeState();
            _ = row.LayoutSize(size);
            bool laid = false;
            bool was = false;
            _ = Effect.Create(() =>
            {
                bool wrapped = size.Size.Get().Width is > 0 and < SettingsSizes.WrapThreshold;
                if (laid && wrapped == was)
                {
                    return;
                }

                (laid, was) = (true, wrapped);
                wrap.Set(wrapped);
                _ = text.Margin(0, 0, wrapped ? 0 : SettingsSizes.HeaderAfter, 0);
            });
            return row;
        }

        // The title's and the description's text styles (SC lines 409 to 450), and the colors of the boxes around the description and
        // the chevron, which pass them to the text: the title takes the row's color, or a settings expander header's.
        private void Apply(FluentTheme theme)
        {
            FluentTypography type = theme.Typography;
            SettingsLooks looks = SettingsLooks.Of(theme);
            _ = _header.FontSize(type.Body1.FontSize).LineHeight(type.Body1.LineHeight).FontWeight(type.Body1.Weight);
            if (!_description.IsNone)
            {
                _ = _description.FontSize(type.Caption1.FontSize).LineHeight(type.Caption1.LineHeight).FontWeight(type.Caption1.Weight);
                _ = _descriptionBox.Foreground(looks.Description).Disabled(looks.Disabled);
            }

            if (!_chevron.IsNone)
            {
                _ = _chevron.Foreground(looks.Title).Disabled(looks.Disabled);
            }
        }
    }

    // The colors of a settings row: SettingsCard's resources (SC lines 10 to 96) mapped to Fluent 2's tokens, as the expander's are
    // (CardBackgroundFillColorDefault is colorNeutralCardBackground, CardStrokeColorDefault colorNeutralStroke2, TextFillColorPrimary
    // colorNeutralForeground1). Its fill under the pointer and pressed, ControlFillColorSecondary and Tertiary, are the card's
    // hover and pressed backgrounds, colorNeutralCardBackgroundHover and Pressed, and TextFillColorSecondary is
    // colorNeutralForeground2. In high contrast (SC lines 68 to 96), ButtonFace, ButtonText, Highlight, and HighlightText, read from
    // the tokens that hold the OS's colors as the expander's are. The disabled text, TextFillColorDisabled and in high contrast
    // SystemControlDisabledBaseMediumLow, which is GrayText (microsoft-ui-xaml's dxaml/xcp/dxaml/themes/generic.xaml line 2026), is
    // colorNeutralForegroundDisabled in both, as the expander's. They are made once for each theme.
    private sealed class SettingsLooks
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FluentTheme, SettingsLooks> _made = new();

        private SettingsLooks(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            Disabled = new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled };
            Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
            BorderWidth = SettingsSizes.BorderWidth;
            if (theme.Variant == ThemeVariant.HighContrast)
            {
                Color buttonFace = c.ColorBrandBackground;
                Color buttonText = c.ColorNeutralForegroundOnBrand;
                Color highlight = c.ColorBrandBackgroundHover;
                Color highlightText = c.ColorNeutralForeground1Hover;
                Fill = buttonFace;
                Border = buttonText;
                Title = buttonText;
                Description = buttonText;
                Hovered = new PaintStyle
                {
                    Background = highlightText,
                    BorderPaint = highlight,
                    Foreground = highlight,
                };
                DescriptionPressed = new PaintStyle { Foreground = highlight };
                Pressed = new PaintStyle
                {
                    Background = highlightText,
                    BorderPaint = highlightText,
                    Foreground = highlight,
                };
                return;
            }

            Fill = c.ColorNeutralCardBackground;
            Border = c.ColorNeutralStroke2;
            Title = c.ColorNeutralForeground1;
            Description = c.ColorNeutralForeground2;
            Hovered = new PaintStyle { Background = c.ColorNeutralCardBackgroundHover, BorderPaint = Border };
            Pressed = new PaintStyle
            {
                Background = c.ColorNeutralCardBackgroundPressed,
                BorderPaint = Border,
                Foreground = Description,
            };
            DescriptionPressed = new PaintStyle { Foreground = Description };
        }

        public Color Fill { get; }

        public Color Border { get; }

        public float BorderWidth { get; }

        public Color Title { get; }

        public Color Description { get; }

        public PaintStyle Hovered { get; }

        public PaintStyle Pressed { get; }

        public PaintStyle DescriptionPressed { get; }

        public PaintStyle Disabled { get; }

        public PaintStyle Focus { get; }

        public static SettingsLooks Of(FluentTheme theme)
        {
            if (!_made.TryGetValue(theme, out SettingsLooks? made))
            {
                made = new SettingsLooks(theme);
                _made.AddOrUpdate(theme, made);
            }

            return made;
        }
    }
}
