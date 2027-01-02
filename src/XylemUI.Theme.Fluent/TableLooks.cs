using System.Runtime.CompilerServices;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The colors of the Fluent table for one theme (design §13.1, "表と列のあるツリーの値", and the owner's decision in Issue #1095's
/// comment 7977088267): WinUI's TableView brushes (microsoft-ui-xaml 3f2cbed9,
/// <c>controls/dev/TableView/TableView_themeresources.xaml</c> lines 10 to 173) put into Fluent 2's tokens by the design's table, and in
/// high contrast WinUI's system colors read from the tokens that hold the OS's colors, as <see cref="ListLooks"/> reads them. They are
/// made once for each theme object, so that a row's effect allocates nothing when the selection changes; a switch of the OS's
/// appearance makes a new theme (<c>FluentRoot</c>), for which they are made once again.
/// </summary>
internal sealed class TableLooks
{
    private static readonly ConditionalWeakTable<FluentTheme, TableLooks> Made = new();

    private TableLooks(FluentTheme theme)
    {
        FluentColors c = theme.Colors;
        Focus = new PaintStyle { InnerRing = ButtonLooks.FocusRing(theme, theme.Sizes.StrokeWidths.StrokeWidthThick) };

        // A data grid's current cell (design §13.1, "編集できる表"; the owner's form A, Issue #1822's comment 8018120785): WCT's
        // DataGridCell's focus visual, a ring of 2 in DataGridCellFocusVisualPrimaryBrush with one of 1 inside it in the secondary
        // brush (DataGrid.xaml lines 484 to 490), which are WinUI's FocusStrokeColorOuter and Inner, colorStrokeFocus2 and 1; in high
        // contrast the same two rings in WindowText and Window (Issue #1814's decision, Common_themeresources_any.xaml lines 484 and 485).
        float thick = theme.Sizes.StrokeWidths.StrokeWidthThick;
        float thin = theme.Sizes.StrokeWidths.StrokeWidthThin;
        CellFocus = new PaintStyle
        {
            InnerRing =
                theme.Variant == ThemeVariant.HighContrast
                    ? new InnerRing(c.ColorNeutralForeground1, thick, c.ColorNeutralBackground1, thin)
                    : new InnerRing(c.ColorStrokeFocus2, thick, c.ColorStrokeFocus1, thin),
        };

        // The border of a data grid's cell whose value was refused (the owner's decision, Issue #1822's comment 8082076484): WCT's
        // InvalidBrush, #C50500 in the light dictionary and #FFFF00 in the default (dark) one (DataGrid.xaml lines 20 and 54); in high
        // contrast WindowText, the owner's decision on PR #1937's comment 8087841034 (WCT's high-contrast dictionary has #FFFF00, line
        // 37).
        Invalid = theme.Variant switch
        {
            ThemeVariant.HighContrast => c.ColorNeutralForeground1,
            ThemeVariant.Dark => Color.FromRgb(0xFFFF00),
            _ => Color.FromRgb(0xC50500),
        };

        // The surface of a data grid's row's details (design §13.1, "行の詳細"; the owner's answer on Issue #1822's comment
        // 8116220848): a step darker than the window's ground, as WCT's ChromeMediumLow (DataGrid.xaml lines 94, 666 and 667); the
        // OS's Window in high contrast, which the token holds.
        Details = c.ColorNeutralBackground2;
        if (theme.Variant == ThemeVariant.HighContrast)
        {
            Color highlight = c.ColorBrandBackgroundHover;
            Color buttonText = c.ColorNeutralForegroundOnBrand;
            Color window = c.ColorNeutralBackground1;
            Color windowText = c.ColorNeutralForeground1;
            Color gray = c.ColorNeutralForegroundDisabled;

            // Lines 120 to 173: the table, its rows, and its header on Window with WindowText; the lines and the frame GrayText. A row
            // paints no fill in any state: TableView.xaml lines 304 to 334 (the HighContrast states, which TableViewRow.cpp lines 1375
            // to 1384 choose) show only the selection's frame, of Highlight while hovered, pressed, or selected, and of ButtonText
            // while selected and hovered or pressed.
            Ground = window;
            Band = window;
            Text = windowText;
            HeaderText = windowText;
            Line = gray;
            Frame = gray;
            Hovered = default;
            Pressed = default;
            Selected = window;
            SelectedHovered = default;
            SelectedPressed = default;
            Indicator = highlight;
            IndicatorHovered = new PaintStyle { Opacity = 1, BorderPaint = highlight };
            IndicatorPressed = IndicatorHovered;
            SelectedIndicatorHovered = new PaintStyle { BorderPaint = buttonText };
            SelectedIndicatorPressed = SelectedIndicatorHovered;
            GripPressed = new PaintStyle { Background = highlight };
        }
        else
        {
            // Lines 10 to 63: the rows' grounds SubtleFillColorTransparent, Secondary while hovered, Tertiary while pressed;
            // Secondary when selected, Tertiary when selected and hovered, Secondary when selected and pressed; the banded rows'
            // Tertiary; the text TextFillColorPrimary in every state, the headers' TextFillColorSecondary; the lines and the frame
            // DividerStrokeColorDefault; the selection's frame AccentFillColorDefault. The grip's line ControlStrongStrokeColorDefault
            // (ResizeGripper_themeresources.xaml line 15), Fluent 2's colorNeutralStrokeAccessible.
            Ground = c.ColorSubtleBackground;
            Band = c.ColorSubtleBackgroundPressed;
            Text = c.ColorNeutralForeground1;
            HeaderText = c.ColorNeutralForeground2;
            Line = c.ColorNeutralStroke2;
            Frame = c.ColorNeutralStroke2;
            Hovered = new PaintStyle { Background = c.ColorSubtleBackgroundHover };
            Pressed = new PaintStyle { Background = c.ColorSubtleBackgroundPressed };
            Selected = c.ColorSubtleBackgroundHover;
            SelectedHovered = new PaintStyle { Background = c.ColorSubtleBackgroundPressed };
            SelectedPressed = new PaintStyle { Background = c.ColorSubtleBackgroundHover };
            Indicator = c.ColorCompoundBrandBackground;
            IndicatorHovered = default;
            IndicatorPressed = default;
            SelectedIndicatorHovered = default;
            SelectedIndicatorPressed = default;
            GripPressed = new PaintStyle { Background = c.ColorNeutralStrokeAccessible };
        }
    }

    /// <summary>
    /// Gets the focus ring of a row's ground and of a header.
    /// </summary>
    public PaintStyle Focus { get; }

    /// <summary>
    /// Gets the focus ring of a data grid's current cell.
    /// </summary>
    public PaintStyle CellFocus { get; }

    /// <summary>
    /// Gets the border of a data grid's cell whose value was refused.
    /// </summary>
    public Color Invalid { get; }

    /// <summary>
    /// Gets the surface of a data grid's row's details.
    /// </summary>
    public Color Details { get; }

    /// <summary>
    /// Gets the ground of the table, its header, and a row that is not selected.
    /// </summary>
    public Color Ground { get; }

    /// <summary>
    /// Gets the ground of every other row of a banded table.
    /// </summary>
    public Color Band { get; }

    /// <summary>
    /// Gets the color of the rows' text.
    /// </summary>
    public Color Text { get; }

    /// <summary>
    /// Gets the color of the headers' text.
    /// </summary>
    public Color HeaderText { get; }

    /// <summary>
    /// Gets the color of the lines between the rows, the cells, and the headers, and below the header.
    /// </summary>
    public Color Line { get; }

    /// <summary>
    /// Gets the color of the table's frame.
    /// </summary>
    public Color Frame { get; }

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
    public Color Selected { get; }

    /// <summary>
    /// Gets the look of the ground of a selected row under the pointer.
    /// </summary>
    public PaintStyle SelectedHovered { get; }

    /// <summary>
    /// Gets the look of the ground of a selected row while pressed.
    /// </summary>
    public PaintStyle SelectedPressed { get; }

    /// <summary>
    /// Gets the color of a selected row's frame.
    /// </summary>
    public Color Indicator { get; }

    /// <summary>
    /// Gets the look of the frame of a row that is not selected under the pointer: shown in high contrast alone.
    /// </summary>
    public PaintStyle IndicatorHovered { get; }

    /// <summary>
    /// Gets the look of the frame of a row that is not selected while pressed: shown in high contrast alone.
    /// </summary>
    public PaintStyle IndicatorPressed { get; }

    /// <summary>
    /// Gets the look of a selected row's frame under the pointer.
    /// </summary>
    public PaintStyle SelectedIndicatorHovered { get; }

    /// <summary>
    /// Gets the look of a selected row's frame while pressed.
    /// </summary>
    public PaintStyle SelectedIndicatorPressed { get; }

    /// <summary>
    /// Gets the look of the line a header's grip shows while it is pressed, which drags the column's width.
    /// </summary>
    public PaintStyle GripPressed { get; }

    /// <summary>
    /// Gets the colors of a theme.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The colors, made once for the theme.</returns>
    public static TableLooks Of(FluentTheme theme) => Made.GetValue(theme, static t => new TableLooks(t));
}
