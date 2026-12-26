using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The colors of the Fluent list box's rows, grid view's tiles, and group headers for one theme (design §13.1, "テーマ", and the
/// owner's decisions in Issue #1095): WinUI's ListViewItem and ItemContainer brushes (microsoft-ui-xaml 3f2cbed9,
/// <c>ListViewItem_themeresources.xaml</c> lines 16 to 155 and <c>ItemContainer_themeresources.xaml</c> lines 4 to 56) put into Fluent
/// 2's tokens by the design's table, and in high contrast WinUI's system colors read from the tokens that hold the OS's colors
/// (Highlight is colorBrandBackgroundHover, HighlightText colorNeutralForeground1Hover, ButtonFace colorBrandBackground, Window
/// colorNeutralBackground1, WindowText colorNeutralForeground1, and GrayText colorNeutralForegroundDisabled). They are made once for
/// each theme, so that a row's effect allocates nothing when the theme, the selection, or a drag changes.
/// </summary>
internal sealed class ListLooks
{
    private static readonly ConditionalWeakTable<FluentTheme, ListLooks> Made = new();

    private ListLooks(FluentTheme theme)
    {
        FluentColors c = theme.Colors;
        bool high = theme.Variant == ThemeVariant.HighContrast;
        Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
        RowFocus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) with { Inset = 1 } };
        ColumnRowFocus = new PaintStyle
        {
            InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) with { Inset = 1, InsetLeft = 9, InsetRight = 3 },
        };
        Color none = c.ColorTransparentBackground;
        if (high)
        {
            Color highlight = c.ColorBrandBackgroundHover;
            Color highlightText = c.ColorNeutralForeground1Hover;

            // ListViewItem* in high contrast (lines 80 to 155): Window under WindowText at rest; Highlight under HighlightText while
            // hovered, pressed, or selected, in any of them; a pill of HighlightText, GrayText while disabled.
            (Ground, Text) = (c.ColorNeutralBackground1, c.ColorNeutralForeground1);
            var lit = new PaintStyle { Background = highlight, Foreground = highlightText };
            (Hovered, Pressed, Selected, SelectedHovered, SelectedPressed) = (lit, lit, lit, lit, lit);
            (SelectedGround, SelectedText) = (highlight, highlightText);
            Pill = highlightText;

            // ItemContainer* in high contrast: no fill; a line of Highlight while hovered or pressed; a frame of Highlight while
            // selected (SystemControlHighlightListAccentLowBrush, and SystemControlForegroundAccentBrush while hovered or pressed),
            // with the inner line of HighlightText; the check box on ButtonFace.
            TileFill = none;
            TileHovered = new PaintStyle { BorderPaint = highlight };
            TilePressed = TileHovered;
            (TileFrame, TileInner, CheckGround) = (highlight, highlightText, c.ColorBrandBackground);
            TileSelectedHovered = new PaintStyle { BorderPaint = highlightText };
            TileSelectedPressed = TileSelectedHovered;

            // A row's check box in high contrast (ListViewItem_themeresources.xaml lines 98 to 149): ButtonFace while not checked
            // and Window while checked, in every state; a border of ButtonText; a mark of WindowText, GrayText while disabled.
            Color buttonFace = c.ColorBrandBackground;
            Color buttonText = c.ColorNeutralForegroundOnBrand;
            Color window = c.ColorNeutralBackground1;
            Color gray = c.ColorNeutralForegroundDisabled;
            RowCheck = new CheckColors(buttonFace, window, buttonText, buttonText, c.ColorNeutralForeground1, buttonFace, window, buttonText, gray);

            // A tile's check box in high contrast: WinUI's CheckBox at rest, which the tile's pointer does not reach (IX's style sets
            // IsHitTestVisible false): not checked, ButtonFace (IR line 34) with a border of ButtonText; checked, Highlight with a
            // border of Highlight and a mark of HighlightText; disabled, Window with a border of GrayText, and checked, GrayText with
            // a mark of Window (CheckBox_themeresources.xaml lines 129 to 160). The box lies on the tile's content, never on a
            // Highlight ground.
            TileCheck = new CheckColors(buttonFace, highlight, buttonText, highlight, highlightText, window, gray, gray, window);
        }
        else
        {
            // ListViewItem*: SubtleFillColorTransparent, Secondary, and Tertiary at rest, hovered, and pressed; Secondary when
            // selected, Tertiary when selected and hovered, Secondary when selected and pressed; TextFillColorPrimary throughout; a
            // pill of AccentFillColorDefault (colorCompoundBrandBackground), AccentFillColorDisabled while disabled.
            (Ground, Text) = (c.ColorSubtleBackground, c.ColorNeutralForeground1);
            Hovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover };
            Pressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed };
            (SelectedGround, SelectedText) = (c.ColorSubtleBackgroundHover, c.ColorNeutralForeground1);
            Selected = Hovered;
            SelectedHovered = Pressed;
            SelectedPressed = Hovered;
            Pill = c.ColorCompoundBrandBackground;

            // ItemContainer*: a fill of SubtleFillColorTransparent, Secondary while hovered, and Tertiary while pressed, selected or
            // not, over the tile; a frame of 3 of AccentFillColorDefault while selected, with an inner line of 1 of
            // ControlSolidFillColorDefault (colorNeutralBackground1, the owner's decision 10); the check box on
            // ControlOnImageFillColorDefault, #C9FFFFFF in light and #B31C1C1C in dark, which Fluent has no token for: an opaque
            // colorNeutralBackground1 (Issue #1095's comment 7948858369).
            TileFill = none;
            TileHovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover };
            TilePressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed };
            (TileFrame, TileInner, CheckGround) = (c.ColorCompoundBrandBackground, c.ColorNeutralBackground1, c.ColorNeutralBackground1);
            TileSelectedHovered = TileHovered;
            TileSelectedPressed = TilePressed;
        }

        // A dragged row takes the pressed ground (the owner's decision 6), which the pointer keeps.
        Moving = Pressed;
        MovingGround = Pressed.Background!.Value;
        DisabledPill = c.ColorNeutralForegroundDisabled;

        // ListViewHeaderItem (generic.xaml lines 9448 to 9474): the list's ground (the owner's decision 5), a divider of BaseLow
        // (colorNeutralStroke2); the rubber band: a frame of colorBrandStroke1 over the brand at 20 %, the frame alone in high
        // contrast (decision 4).
        (HeaderGround, HeaderText, Divider) = (c.ColorNeutralBackground1, c.ColorNeutralForeground1, c.ColorNeutralStroke2);
        BandFrame = c.ColorBrandStroke1;
        Color brand = c.ColorBrandBackground;
        BandFill = high ? none : brand with { A = (byte)(brand.A * 0.2f) };
    }

    /// <summary>
    /// Gets the focus ring of a row's ground and of a tile.
    /// </summary>
    public PaintStyle Focus { get; }

    /// <summary>
    /// Gets the focus ring a row draws itself, 1 in from its edges (Issue #1800: WinUI's FocusVisualMargin of 1, LR line 248).
    /// </summary>
    public PaintStyle RowFocus { get; }

    /// <summary>
    /// Gets the focus ring a column view's row draws itself: 1 in from its top and bottom, and further in at the sides by its
    /// column's padding, 9 at the left (1 and the padding of 8) and 3 at the right (1 and the padding of 8 less the grip of 6), so that
    /// it keeps 3 outside the row's ground, as a list's row does (Issue #1800).
    /// </summary>
    public PaintStyle ColumnRowFocus { get; }

    /// <summary>
    /// Gets the colors of a row's check box in high contrast; <see langword="null"/> in the other themes, whose box is Fluent's.
    /// </summary>
    public CheckColors? RowCheck { get; }

    /// <summary>
    /// Gets the colors of a tile's check box in high contrast; <see langword="null"/> in the other themes, whose box is Fluent's.
    /// </summary>
    public CheckColors? TileCheck { get; }

    /// <summary>
    /// Gets the ground of a row that is not selected.
    /// </summary>
    public Paint Ground { get; }

    /// <summary>
    /// Gets the text color of a row that is not selected.
    /// </summary>
    public Color Text { get; }

    /// <summary>
    /// Gets the look of the ground of a row that is not selected under the pointer.
    /// </summary>
    public PaintStyle Hovered { get; }

    /// <summary>
    /// Gets the look of the ground of a row that is not selected while pressed.
    /// </summary>
    public PaintStyle Pressed { get; }

    /// <summary>
    /// Gets the ground of a selected row.
    /// </summary>
    public Paint SelectedGround { get; }

    /// <summary>
    /// Gets the text color of a selected row.
    /// </summary>
    public Color SelectedText { get; }

    /// <summary>
    /// Gets the look of the ground of a selected row.
    /// </summary>
    public PaintStyle Selected { get; }

    /// <summary>
    /// Gets the look of the ground of a selected row under the pointer.
    /// </summary>
    public PaintStyle SelectedHovered { get; }

    /// <summary>
    /// Gets the look of the ground of a selected row while pressed.
    /// </summary>
    public PaintStyle SelectedPressed { get; }

    /// <summary>
    /// Gets the look of the ground of a row a drag moves, which the pointer and a press keep.
    /// </summary>
    public PaintStyle Moving { get; }

    /// <summary>
    /// Gets the ground of a row a drag moves.
    /// </summary>
    public Paint MovingGround { get; }

    /// <summary>
    /// Gets the color of a selected row's pill.
    /// </summary>
    public Paint Pill { get; }

    /// <summary>
    /// Gets the color of the pill of a selected row that cannot be chosen.
    /// </summary>
    public Paint DisabledPill { get; }

    /// <summary>
    /// Gets the fill over a tile, and the paint of its line while not selected.
    /// </summary>
    public Paint TileFill { get; }

    /// <summary>
    /// Gets the look of the fill over a tile that is not selected under the pointer.
    /// </summary>
    public PaintStyle TileHovered { get; }

    /// <summary>
    /// Gets the look of the fill over a tile while pressed.
    /// </summary>
    public PaintStyle TilePressed { get; }

    /// <summary>
    /// Gets the look of the fill over a selected tile under the pointer.
    /// </summary>
    public PaintStyle TileSelectedHovered { get; }

    /// <summary>
    /// Gets the look of the fill over a selected tile while pressed.
    /// </summary>
    public PaintStyle TileSelectedPressed { get; }

    /// <summary>
    /// Gets the color of a selected tile's frame.
    /// </summary>
    public Paint TileFrame { get; }

    /// <summary>
    /// Gets the color of the line inside a selected tile's frame.
    /// </summary>
    public Paint TileInner { get; }

    /// <summary>
    /// Gets the ground of a tile's check box while not checked.
    /// </summary>
    public Paint CheckGround { get; }

    /// <summary>
    /// Gets the ground of a group's header.
    /// </summary>
    public Paint HeaderGround { get; }

    /// <summary>
    /// Gets the text color of a group's header.
    /// </summary>
    public Color HeaderText { get; }

    /// <summary>
    /// Gets the color of the divider under a group's header.
    /// </summary>
    public Paint Divider { get; }

    /// <summary>
    /// Gets the color of the rubber band's frame.
    /// </summary>
    public Paint BandFrame { get; }

    /// <summary>
    /// Gets the rubber band's fill.
    /// </summary>
    public Paint BandFill { get; }

    /// <summary>
    /// Gets the looks of a theme, made at its first call.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The looks.</returns>
    public static ListLooks Of(FluentTheme theme)
    {
        if (!Made.TryGetValue(theme, out ListLooks? looks))
        {
            looks = new ListLooks(theme);
            Made.AddOrUpdate(theme, looks);
        }

        return looks;
    }
}

/// <summary>
/// The colors of a check box of a row or a tile in high contrast.
/// </summary>
/// <param name="Ground">The box's ground while not checked.</param>
/// <param name="CheckedGround">The box's ground while checked.</param>
/// <param name="Border">The box's border while not checked.</param>
/// <param name="CheckedBorder">The box's border while checked.</param>
/// <param name="Mark">The check's color.</param>
/// <param name="DisabledGround">The box's ground on a row or a tile that cannot be chosen, while not checked.</param>
/// <param name="DisabledCheckedGround">The box's ground on a row or a tile that cannot be chosen, while checked.</param>
/// <param name="DisabledBorder">The box's border on a row or a tile that cannot be chosen.</param>
/// <param name="DisabledMark">The check's color on a row or a tile that cannot be chosen.</param>
internal readonly record struct CheckColors(
    Paint Ground,
    Paint CheckedGround,
    Paint Border,
    Paint CheckedBorder,
    Color Mark,
    Paint DisabledGround,
    Paint DisabledCheckedGround,
    Paint DisabledBorder,
    Color DisabledMark
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CheckColors";
        }

        var text = RecordText.Begin("CheckColors");
        return RecordText.End(text, PrintMembers(text));
    }
}
