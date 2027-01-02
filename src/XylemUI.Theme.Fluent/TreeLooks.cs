using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The colors of the Fluent tree's rows for one theme (design §13.1, "ツリーの値", and the owner's decisions in Issue #1095's comment
/// 7973535635): WinUI's TreeViewItem brushes (microsoft-ui-xaml 3f2cbed9, <c>controls/dev/TreeView/TreeView_themeresources.xaml</c>
/// lines 5 to 36 and 87 to 119) put into Fluent 2's tokens by the design's table, and in high contrast WinUI's system colors read from
/// the tokens that hold the OS's colors, as <see cref="ListLooks"/> reads them. They are made once for each theme, so that a row's
/// effect allocates nothing when the theme or the selection changes.
/// </summary>
internal sealed class TreeLooks
{
    private static readonly ConditionalWeakTable<FluentTheme, TreeLooks> Made = new();

    private TreeLooks(FluentTheme theme)
    {
        FluentColors c = theme.Colors;
        Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };
        RowFocus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) with { Inset = 1 } };
        if (theme.Variant == ThemeVariant.HighContrast)
        {
            Color highlight = c.ColorBrandBackgroundHover;
            Color buttonFace = c.ColorBrandBackground;
            Color buttonText = c.ColorNeutralForegroundOnBrand;
            Color window = c.ColorNeutralBackground1;
            Color gray = c.ColorNeutralForegroundDisabled;

            // TreeViewItem* in high contrast (lines 87 to 119): a ground of Window, ButtonFace while selected and hovered or pressed;
            // a text of ButtonText at rest, Highlight while hovered, pressed, or selected, ButtonText while selected and hovered or
            // pressed, GrayText while disabled; a line of 1 of Window at rest and pressed, Highlight while hovered or selected,
            // ButtonText while selected and hovered, ButtonFace while selected and pressed, GrayText while selected and disabled; a
            // bar of Highlight, ButtonText while hovered or pressed, GrayText while disabled.
            Line = 1;
            Rest = new RowColors(window, buttonText, window);
            Hovered = new PaintStyle
            {
                Background = window,
                Foreground = highlight,
                BorderPaint = highlight,
            };
            Pressed = new PaintStyle
            {
                Background = window,
                Foreground = highlight,
                BorderPaint = window,
            };
            Selected = new RowColors(window, highlight, highlight);
            SelectedHovered = new PaintStyle
            {
                Background = buttonFace,
                Foreground = buttonText,
                BorderPaint = buttonText,
            };
            SelectedPressed = new PaintStyle
            {
                Background = buttonFace,
                Foreground = buttonText,
                BorderPaint = buttonFace,
            };
            Disabled = new RowColors(window, gray, window);
            SelectedDisabled = new RowColors(window, gray, gray);
            Bar = highlight;
            BarHovered = new PaintStyle { Background = buttonText };
            BarPressed = BarHovered;
            DisabledBar = gray;
        }
        else
        {
            // TreeViewItem*: SubtleFillColorTransparent, Secondary, and Tertiary at rest, hovered, and pressed; Secondary when
            // selected, Tertiary when selected and hovered, Secondary when selected and pressed; SubtleFillColorDisabled (#00FFFFFF,
            // colorSubtleBackground's transparent) while disabled; TextFillColorPrimary, Secondary while pressed, Disabled while
            // disabled; no line; a bar of AccentFillColorDefault (colorCompoundBrandBackground), TextFillColorDisabled while disabled.
            Color none = c.ColorSubtleBackground;
            Color text = c.ColorNeutralForeground1;
            Color pressedText = c.ColorNeutralForeground2;
            Color gray = c.ColorNeutralForegroundDisabled;
            Line = 0;
            Rest = new RowColors(none, text, none);
            Hovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover };
            Pressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed, Foreground = pressedText };
            Selected = new RowColors(c.ColorSubtleBackgroundHover, text, none);
            SelectedHovered = new PaintStyle { Background = c.ColorSubtleBackgroundPressed };
            SelectedPressed = new PaintStyle { Background = c.ColorSubtleBackgroundHover, Foreground = pressedText };
            Disabled = new RowColors(none, gray, none);
            SelectedDisabled = Disabled;
            Bar = c.ColorCompoundBrandBackground;
            BarHovered = default;
            BarPressed = default;
            DisabledBar = gray;
        }
    }

    /// <summary>
    /// Gets the focus ring of a row's ground.
    /// </summary>
    public PaintStyle Focus { get; }

    /// <summary>
    /// Gets the focus ring a row draws itself, 1 in from its edges (Issue #1800: WinUI's FocusVisualMargin of 1, LR line 248).
    /// </summary>
    public PaintStyle RowFocus { get; }

    /// <summary>
    /// Gets the width of the line around a row's ground: 1 in high contrast, 0 in the other themes.
    /// </summary>
    public float Line { get; }

    /// <summary>
    /// Gets the colors of a row that is not selected.
    /// </summary>
    public RowColors Rest { get; }

    /// <summary>
    /// Gets the look of the ground of a row that is not selected under the pointer.
    /// </summary>
    public PaintStyle Hovered { get; }

    /// <summary>
    /// Gets the look of the ground of a row that is not selected while pressed.
    /// </summary>
    public PaintStyle Pressed { get; }

    /// <summary>
    /// Gets the colors of a selected row.
    /// </summary>
    public RowColors Selected { get; }

    /// <summary>
    /// Gets the look of the ground of a selected row under the pointer.
    /// </summary>
    public PaintStyle SelectedHovered { get; }

    /// <summary>
    /// Gets the look of the ground of a selected row while pressed.
    /// </summary>
    public PaintStyle SelectedPressed { get; }

    /// <summary>
    /// Gets the colors of a disabled row that is not selected.
    /// </summary>
    public RowColors Disabled { get; }

    /// <summary>
    /// Gets the colors of a disabled selected row.
    /// </summary>
    public RowColors SelectedDisabled { get; }

    /// <summary>
    /// Gets the color of a selected row's bar.
    /// </summary>
    public Color Bar { get; }

    /// <summary>
    /// Gets the look of a selected row's bar under the pointer.
    /// </summary>
    public PaintStyle BarHovered { get; }

    /// <summary>
    /// Gets the look of a selected row's bar while pressed.
    /// </summary>
    public PaintStyle BarPressed { get; }

    /// <summary>
    /// Gets the color of a disabled selected row's bar.
    /// </summary>
    public Color DisabledBar { get; }

    /// <summary>
    /// Gets the colors of a theme.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The colors, made once for the theme.</returns>
    public static TreeLooks Of(FluentTheme theme) => Made.GetValue(theme, static t => new TreeLooks(t));

    /// <summary>
    /// The colors of a row's ground in one state: its fill, its text and disclosure, and its line.
    /// </summary>
    /// <param name="Ground">The fill.</param>
    /// <param name="Text">The color of the text and the disclosure.</param>
    /// <param name="Line">The color of the line, which shows in high contrast alone.</param>
    internal readonly record struct RowColors(Color Ground, Color Text, Color Line)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "RowColors";
            }

            var text = RecordText.Begin("RowColors");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
