using System.Numerics;
using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

// The look of a Fluent text field, password field, or number box (design §13.1, "文字の入力の組", "テーマ", questions 62 to 65 and
// 80). The values are Fluent v9's at microsoft/fluentui 1f59fc2: I is react-input's Input/useInputStyles.styles.ts, T is
// react-textarea's Textarea/useTextareaStyles.styles.ts, S is react-spinbutton's SpinButton/useSpinButtonStyles.styles.ts, and B is
// react-search's SearchBox/useSearchBoxStyles.styles.ts; P is react-tag-picker's TagPickerControl/useTagPickerControlStyles.styles.ts
// and Q its TagPickerInput/useTagPickerInputStyles.styles.ts at f9720c35; D is
// react-combobox's Dropdown/useDropdownStyles.styles.ts at f9720c35, a select's box.
//
// The field's frame row is the box (I's root): its background, its border, its height, its text, and the room of its frames; the
// field's node inside it is I's input, with the room beside the text. The colors are written at each run, which allocates nothing.
// The frame row's layout values and text are compared with those the part wrote last, not with the node's: the row is the element
// the app receives, so a value the app chained on it stays at a light and dark switch (PR #1573's review). The input's are written
// at each run: a layout value equal to the one there changes nothing (design §2.13). Two things are drawn by the row's draw function,
// after its border
// and under the text: the bottom edge of the outline appearance, whose color differs from the rest of the border (I lines 56 to 59;
// a node has one border paint), and the line of the focus (I's ::after, lines 61 to 112).

/// <summary>
/// The look of a Fluent text field, password field, or number box: the box on the field's frame row and the room inside it.
/// </summary>
internal sealed class InputDress
{
    private readonly IReadOnlySignal<FluentTheme> _theme;
    private readonly InputAppearance _appearance;
    private readonly Shape _shape;
    private readonly InputSize _size;
    private readonly bool _leading;
    private readonly bool _trailing;
    private readonly FieldContext? _field;
    private readonly IReadOnlySignal<bool>? _invalid;
    private readonly PickerStyle? _style;

    // How far the line of the focus has grown, from 0 to 1 (I's scaleX of the ::after).
    private readonly Animation _line = Animation.Create(FluentMotion.DurationNormal, Curve.Ease);
    private readonly DrawFunc _one;
    private readonly DrawFunc _other;
    private Element _frame;
    private Element _input;
    private Element _holder;
    private bool _named;
    private Element _placeholder;
    private FluentTheme? _drawn;
    private bool _flip;
    private bool _focused;
    private bool _showsError;

    // Whether a select's list is open, while the focus is in the list and D's stays in the box; null for a field.
    private Signal<bool>? _open;

    // The colors of the box's sides that Apply read last: at rest, under the pointer, pressed, and with the focus.
    private Paint _rest;
    private PaintStyle _hover;
    private PaintStyle _press;
    private Paint _within;

    // The frame row's layout values and text written last.
    private bool _laid;
    private float _laidHeight;
    private float _laidStroke;
    private float _laidRadius;
    private float _laidGap;
    private EdgeRoom _laidFrame;
    private FluentTextStyle _laidText;

    /// <summary>
    /// Initializes a new instance of the <see cref="InputDress"/> class.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="appearance">The appearance.</param>
    /// <param name="shape">The kind of field.</param>
    /// <param name="size">The size.</param>
    /// <param name="leading">Whether the field has a frame before its text.</param>
    /// <param name="trailing">Whether the field has a frame after its text.</param>
    /// <param name="field">The form field around it, whose error the box shows; <see langword="null"/> for none.</param>
    /// <param name="invalid">Whether the part found a problem itself; <see langword="null"/> for a part that finds none.</param>
    /// <param name="style">The values of the box's look the app sets; <see langword="null"/> for the theme's alone.</param>
    public InputDress(
        IReadOnlySignal<FluentTheme> theme,
        InputAppearance appearance,
        Shape shape,
        InputSize size,
        bool leading,
        bool trailing,
        FieldContext? field,
        IReadOnlySignal<bool>? invalid,
        PickerStyle? style = null
    )
    {
        _style = style;
        (_theme, _appearance, _shape, _size, _leading, _trailing, _field, _invalid) = (
            theme,
            appearance,
            shape,
            size,
            leading,
            trailing,
            field,
            invalid
        );
        _one = Draw;
        _other = DrawAgain;
    }

    /// <summary>
    /// The kinds of field: a line (I), an area of many lines (T), and a number box (S).
    /// </summary>
    public enum Shape
    {
        /// <summary>A field of one line.</summary>
        Line,

        /// <summary>A field of many lines.</summary>
        Area,

        /// <summary>A number box.</summary>
        Spin,

        /// <summary>A token field: the chips and the text in a row that wraps (P).</summary>
        Tags,

        /// <summary>A segmented field of dates and times, of one line, whose focus moves between the segments inside it.</summary>
        Segments,

        /// <summary>
        /// A date picker's field, of one line, whose texts are columns that share its whole width inside the border with no room at
        /// the sides, as WinUI's (DatePicker_themeresources.xaml lines 239 to 252), so that they line up with its popup's columns;
        /// the box itself holds the focus.
        /// </summary>
        Columns,

        /// <summary>
        /// A select's box (D): I's box with a chevron after the value, which holds the focus itself and looks focused while its list
        /// is open.
        /// </summary>
        Select,
    }

    /// <summary>
    /// Gets a value indicating whether a field of one line, with a frame before and after its text, takes B's room instead of I's: the
    /// root's padding, the text spacingHorizontalSNudge after the search icon and spacingHorizontalM before the dismiss (design
    /// §13.1, question 65).
    /// </summary>
    public bool SearchBox { get; init; }

    /// <summary>
    /// Gets whether a date picker's field has no value, when its texts are the columns' names in the placeholder's color (design
    /// §13.1, "テーマの PR で決めた細部（DatePicker と TimePicker）"); <see langword="null"/> for a field that shows its own placeholder.
    /// </summary>
    public IReadOnlySignal<bool>? Empty { get; init; }

    private bool Underline => _appearance == InputAppearance.Underline;

    // The radius of the box's corners: the app's, else none for the underline appearance and borderRadiusMedium for the others.
    private float RadiusOf(FluentTheme theme) => _style?.Radius ?? (Underline ? 0 : theme.Radii.BorderRadiusMedium);

    // The node that holds the field's focus: for a date picker's field the one its picker names, or the box until it does; a select's
    // box; else the input.
    private Element Focused => _shape is Shape.Columns or Shape.Select ? (_named ? _holder : _frame) : _input;

    // Whether an app's look around the box holds the focus, which gives the box no focus within: that state is the focused node's and
    // its ancestors'.
    private bool Wrapped => _named && _holder != _frame;

    // Whether the field holds the focus: a segment inside its input, a select's open list, or its focused node.
    private bool HoldsFocus() =>
        (_open is { } open && Primitive.ValueOf(open))
        || (_shape == Shape.Segments ? Primitive.HoldsFocusWithin(_input) : Primitive.HoldsFocus(Focused));

    /// <summary>
    /// Dresses the field once it is made: the frame row, the field's node, and its placeholder.
    /// </summary>
    /// <param name="frame">The frame row, the box.</param>
    /// <param name="input">The field's focusable node.</param>
    /// <param name="placeholder">The placeholder, or none.</param>
    public void Dress(Element frame, Element input, Element placeholder)
    {
        (_frame, _input, _placeholder) = (frame, input, placeholder);
        _ = input.AlignSelf(AlignItems.Stretch);
        _ = frame
            .AlignItems(AlignItems.Center)
            .Draw(_one)
            .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
            .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
        if (_shape != Shape.Area)
        {
            _ = input.AlignItems(AlignItems.Center);
        }

        _ = Effect.Create(() => Apply(_theme.Get(), _field?.ShowsError.Get() == true || _invalid?.Get() == true));

        // The line of the focus is drawn again at each step of its animation.
        _ = Effect.Create(() =>
        {
            _ = _line.Value.Get();
            Redraw();
        });
    }

    /// <summary>
    /// Names the node that holds a date picker's field's focus: the field's box, or an app's look around it, which the box does not
    /// hear the focus of otherwise, so that the box draws the line of the focus and colors its sides whichever holds it.
    /// </summary>
    /// <param name="holder">The node.</param>
    public void FocusOn(Element holder)
    {
        (_holder, _named) = (holder, true);
        if (Wrapped)
        {
            _ = holder.On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn).On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
        }
    }

    /// <summary>
    /// Makes a select's box look focused while its list is open: D's button keeps the focus then, and the primitive's list takes it.
    /// </summary>
    /// <param name="open">Whether the list is open.</param>
    public void FocusedWhile(Signal<bool> open)
    {
        _open = open;
        _ = Effect.Create(() =>
        {
            bool now = open.Get();
            if (now && !_focused)
            {
                ShowFocus();
            }
            else if (!now && _focused && !HoldsFocus())
            {
                HideFocus();
            }
        });
    }

    /// <summary>
    /// Dresses a password field's button (design §13.1, question 65): B's dismiss, an icon with no background in
    /// colorNeutralForeground3 and colorNeutralForegroundDisabled while disabled, with the hand over it (B lines 86 to 110).
    /// </summary>
    /// <param name="button">The button.</param>
    /// <returns>The same button.</returns>
    public Element IconButton(Element button)
    {
        _ = button.Cursor(CursorKind.Hand);
        _ = Effect.Create(() =>
        {
            FluentColors c = _theme.Get().Colors;
            _ = button.Foreground(c.ColorNeutralForeground3).Disabled(new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled });
        });
        return button;
    }

    /// <summary>
    /// Dresses a number box's button (S lines 250 to 390, design §13.1, questions 64 and 80): 24 wide and 16 high (12 when small or
    /// in Compact) at the box's end, of which the border covers the outer pixel as S's ::before does, with the chevron drawn where S's
    /// padding puts it, in colorNeutralForeground3, and the appearance's subtle background under the pointer.
    /// </summary>
    /// <param name="which">Which button.</param>
    /// <param name="button">The button.</param>
    /// <returns>The same button.</returns>
    public Element SpinButton(NumberBoxButton which, Element button) => new SpinDress(this, which, button).Button;

    private void FocusIn(in FocusEvent e)
    {
        if (!_focused && (_shape == Shape.Segments ? HoldsFocus() : e.Target == Focused))
        {
            ShowFocus();
        }
    }

    private void FocusOut(in FocusEvent e)
    {
        // The field keeps the focus, and its line, while its window is not active, as its pseudo-state focus within does.
        if (_focused && (_shape == Shape.Segments || e.Target == Focused) && !HoldsFocus())
        {
            HideFocus();
        }
    }

    // I's focus in: durationNormal (lines 97 to 108). I writes its curve, curveDecelerateMid, to transitionDelay, which takes no curve,
    // so a browser drops it and eases the line with CSS's default ease.
    private void ShowFocus()
    {
        _focused = true;
        PaintWrapped();
        _line.AnimateTo(1, FluentMotion.DurationNormal, Curve.Ease);
    }

    // I's focus out: durationUltraFast (lines 86 to 91), eased as above.
    private void HideFocus()
    {
        _focused = false;
        PaintWrapped();
        _line.AnimateTo(0, FluentMotion.DurationUltraFast, Curve.Ease);
    }

    // The box's sides at a change of the focus of an app's look around it.
    private void PaintWrapped()
    {
        if (Wrapped)
        {
            _ = PaintSides();
        }
    }

    // Writes the colors of the box's sides at rest, under the pointer, and pressed. A box that holds the focus takes the focus's color
    // from its focus within, which lies over the three; one whose app's look holds it has all three in that color while it does.
    private Paint PaintSides()
    {
        bool within = Wrapped && _focused;
        Paint border = within ? _within : _rest;
        _ = _frame
            .BorderPaint(border)
            .Hovered(within ? _hover with { BorderPaint = _within } : _hover)
            .Pressed(within ? _press with { BorderPaint = _within } : _press);
        return border;
    }

    private void Apply(FluentTheme theme, bool invalid)
    {
        FluentColors c = theme.Colors;
        _showsError = invalid;
        Color none = c.ColorTransparentBackground;

        // The border's colors (I lines 56 to 59 and 131 to 217; S's ::before has the same, lines 136 to 213): the appearance's own,
        // its hover and its press, its focus within; red while the field shows an error and has no focus, on hover too (I lines 181
        // to 185); colorNeutralStrokeDisabled while disabled.
        (Color rest, Color hover, Color press, Color within) = _appearance switch
        {
            InputAppearance.Outline => (
                c.ColorNeutralStroke1,
                c.ColorNeutralStroke1Hover,
                c.ColorNeutralStroke1Pressed,
                c.ColorNeutralStroke1Pressed
            ),
            InputAppearance.Underline => (
                c.ColorNeutralStrokeAccessible,
                c.ColorNeutralStrokeAccessibleHover,
                c.ColorNeutralStrokeAccessiblePressed,
                c.ColorNeutralStrokeAccessiblePressed
            ),
            _ => (
                c.ColorTransparentStroke,
                c.ColorTransparentStrokeInteractive,
                c.ColorTransparentStrokeInteractive,
                c.ColorTransparentStrokeInteractive
            ),
        };
        if (_shape == Shape.Select && _appearance != InputAppearance.Outline)
        {
            // D's hover, press, and focus are the outline appearance's alone (D lines 151 to 179 and 273).
            (hover, press, within) = (rest, rest, rest);
        }

        if (invalid)
        {
            (rest, hover, press) = (c.ColorPaletteRedBorder2, c.ColorPaletteRedBorder2, c.ColorPaletteRedBorder2);
        }

        Color background = _appearance switch
        {
            InputAppearance.Outline or InputAppearance.FilledLighter => c.ColorNeutralBackground1,
            InputAppearance.FilledDarker => c.ColorNeutralBackground3,
            _ => none,
        };

        // The frames before and after the text: colorNeutralForeground3 (I lines 303 to 314); the text colorNeutralForeground1 and
        // the placeholder colorNeutralForeground4 at full opacity (I lines 245 to 252); colorNeutralForegroundDisabled for all three
        // while disabled (I lines 293 to 300 and 312 to 314).
        // The app's values take the theme's (PickerStyle); its border at rest is not the error's.
        var disabled = new PaintStyle { Foreground = c.ColorNeutralForegroundDisabled };
        _rest = invalid || _style?.Border is not { } app ? rest : app;
        _hover = _style?.Hovered ?? new PaintStyle { BorderPaint = hover };
        _press = _style?.Pressed ?? new PaintStyle { BorderPaint = press };
        _within = within;
        Paint border = PaintSides();
        _ = _frame
            .Background(_style?.Background ?? background)
            .Foreground(c.ColorNeutralForeground3)
            .FocusWithin(new PaintStyle { BorderPaint = within })
            .Disabled(_style?.Disabled ?? disabled with { Background = none, BorderPaint = c.ColorNeutralStrokeDisabled });
        if (_shape == Shape.Select)
        {
            // D's focus within, which the open list's focus does not give the box.
            _ = _frame.Open(new PaintStyle { BorderPaint = within });
        }

        // The columns' names of an empty date picker's field are its placeholder; in high contrast the token is the OS's text color, as
        // the value's is.
        Color text = Empty?.Get() == true ? c.ColorNeutralForeground4 : _style?.Foreground ?? c.ColorNeutralForeground1;
        _ = _input.Foreground(text).Disabled(disabled);
        if (!_placeholder.IsNone)
        {
            _ = ThemeLayout.Ink(_placeholder.Opacity(1), c.ColorNeutralForeground4).Disabled(disabled);
        }

        Lay(theme, border);
        _drawn = theme;
        Redraw();
    }

    // The layout's values, written when they change: the height, the text, the border and its corners, the gap between the frames
    // and the text, and the room beside the text.
    private void Lay(FluentTheme theme, Paint border)
    {
        FluentSpacing s = theme.Spacing;
        bool compact = theme.Density == Density.Compact;

        // Compact makes each size 24 high with the small size's room and keeps the text (design §13.1, question 63; WinUI's
        // DensityStyles/Compact.xaml lines 10 to 11).
        InputSize room = compact ? InputSize.Small : _size;
        FluentTextStyle text = TextOf(theme.Typography, _size);
        float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
        float radius = RadiusOf(theme);
        float height;
        float gap;
        EdgeRoom frame;
        EdgeRoom input;
        switch (_shape)
        {
            case Shape.Area:
                // T: the root has room for the line of the focus below the text (lines 21 to 22); the text area is at least 40, 52,
                // or 64 high, with room of spacingVerticalXS, SNudge, or S above and below, and of spacingHorizontalSNudge, MNudge, or
                // M with XXS beside (lines 179 to 198).
                height = room switch
                {
                    InputSize.Small => 40,
                    InputSize.Large => 64,
                    _ => 52,
                };
                float side =
                    s.SpacingHorizontalXXS
                    + room switch
                    {
                        InputSize.Small => s.SpacingHorizontalSNudge,
                        InputSize.Large => s.SpacingHorizontalM,
                        _ => s.SpacingHorizontalMNudge,
                    };
                float above = room switch
                {
                    InputSize.Small => s.SpacingVerticalXS,
                    InputSize.Large => s.SpacingVerticalS,
                    _ => s.SpacingVerticalSNudge,
                };
                frame = new EdgeRoom(0, 0, 0, theme.Sizes.StrokeWidths.StrokeWidthThick);
                input = new EdgeRoom(side, above, side, above);
                gap = s.SpacingHorizontalXXS;
                break;
            case Shape.Tags:
                // P: at least 32 or 40 high (lines 95 to 100), the content spacingHorizontalM from the border on both sides and
                // spacingHorizontalXXS apart (lines 27 to 30); Q: the text in Body1 with spacingVerticalSNudge or MNudge above and below
                // it (lines 41 to 49). The row of the chips takes its own room (TokenChips). The token field has no Compact look.
                height = FieldHeight(_size);
                text = theme.Typography.Body1;
                float across = _size == InputSize.Large ? s.SpacingVerticalMNudge : s.SpacingVerticalSNudge;
                frame = new EdgeRoom(s.SpacingHorizontalM, 0, s.SpacingHorizontalM, 0);
                input = new EdgeRoom(0, across, 0, across);
                gap = s.SpacingHorizontalXXS;
                break;
            case Shape.Spin:
                // S: 32 high (24 when small), the text spacingHorizontalMNudge (S when small) from the box's edge, which the border
                // takes 1 of here (S draws its border over its content); the buttons' column spacingHorizontalXS after it (lines 24 to
                // 37 and 121 to 127). A box with no buttons keeps the room on both sides.
                height = room == InputSize.Small ? 24 : 32;
                float start = (room == InputSize.Small ? s.SpacingHorizontalS : s.SpacingHorizontalMNudge) - stroke;
                frame = new EdgeRoom(start, 0, _trailing ? 0 : start, 0);
                input = default;
                gap = s.SpacingHorizontalXS;
                break;
            case Shape.Columns:
                // I's height (below), and no room at the sides: the columns place their texts inside themselves.
                height = compact ? 24 : FieldHeight(_size);
                frame = default;
                input = default;
                gap = s.SpacingHorizontalXXS;
                break;
            default:
                // I: 24, 32, or 40 high (lines 16 to 20 and 118 to 130); the text spacingHorizontalS, M, or M with SNudge from the
                // border, split at a frame between the box (SNudge, MNudge, M) and the text (XXS, XXS, SNudge) (lines 22 to 40 and
                // 218 to 292); a gap of spacingHorizontalXXS between the frames and the text, SNudge when large (lines 46 and 129).
                height = compact ? 24 : FieldHeight(_size);
                (float box, float beside) = LineRoom(s, room);
                gap = room == InputSize.Large ? s.SpacingHorizontalSNudge : s.SpacingHorizontalXXS;
                if (SearchBox)
                {
                    // B: the root spacingHorizontalSNudge, S, or MNudge from the border on both sides (lines 20 to 41); the text
                    // spacingHorizontalSNudge after the search icon (lines 43 to 46), and spacingHorizontalM before the dismiss while
                    // the field has the focus (lines 56 to 58 and 73 to 77).
                    float root = room switch
                    {
                        InputSize.Small => s.SpacingHorizontalSNudge,
                        InputSize.Large => s.SpacingHorizontalMNudge,
                        _ => s.SpacingHorizontalS,
                    };
                    frame = new EdgeRoom(root, 0, root, 0);
                    input = new EdgeRoom(s.SpacingHorizontalSNudge - gap, 0, s.SpacingHorizontalM - gap, 0);
                    break;
                }

                frame = new EdgeRoom(_leading ? box : 0, 0, _trailing ? box : 0, 0);
                float around = _shape == Shape.Select ? SelectAround(room, height, stroke, text, compact) : 0;
                input = new EdgeRoom(_leading ? beside : box + beside, around, _trailing ? beside : box + beside, around);
                break;
        }

        if (!_laid || _laidText != text)
        {
            _ = _frame.FontSize(text.FontSize).LineHeight(text.LineHeight).FontWeight(text.Weight);
        }

        if (!_laid || _laidStroke != stroke || _laidRadius != radius)
        {
            // The underline appearance has the bottom border alone, and square corners (I lines 145 to 157).
            _ = Underline ? _frame.Border(new BorderWidths(0, 0, 0, stroke), border) : _frame.Border(stroke, border);
            _ = _frame.CornerRadius(radius);
        }

        if (_shape == Shape.Area)
        {
            _ = _input.MinHeight(height);
        }
        else if (!_laid || _laidHeight != height)
        {
            _ = _frame.MinHeight(height);
        }

        if (!_laid || _laidGap != gap)
        {
            // P puts spacingHorizontalXXS between the chips' group and the text, and nothing between the lines they wrap to (line 30).
            _ = _shape == Shape.Tags ? ThemeLayout.ColumnGap(_frame, gap) : _frame.Gap(gap);
        }

        if (!_laid || _laidFrame != frame)
        {
            _ = _frame.Padding(frame.Left, frame.Top, frame.Right, frame.Bottom);
        }

        _ = _input.Padding(input.Left, input.Top, input.Right, input.Bottom);
        (_laid, _laidHeight, _laidStroke, _laidRadius, _laidGap, _laidFrame, _laidText) = (true, height, stroke, radius, gap, frame, text);
    }

    /// <summary>
    /// The text of a field of a size: Caption1, Body1, or Body2 (I lines 118 to 130).
    /// </summary>
    /// <param name="type">The theme's typography.</param>
    /// <param name="size">The size.</param>
    /// <returns>The text.</returns>
    internal static FluentTextStyle TextOf(FluentTypography type, InputSize size) =>
        size switch
        {
            InputSize.Small => type.Caption1,
            InputSize.Large => type.Body2,
            _ => type.Body1,
        };

    /// <summary>
    /// The room between a field of one line's border and its text, with no frame before or after it: the box's room and the room
    /// beside the text (I lines 22 to 40 and 218 to 292), the small size's in <see cref="Density.Compact"/>.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="size">The size.</param>
    /// <returns>The room.</returns>
    internal static float LineTextInset(FluentTheme theme, InputSize size)
    {
        (float box, float beside) = LineRoom(theme.Spacing, theme.Density == Density.Compact ? InputSize.Small : size);
        return box + beside;
    }

    /// <summary>
    /// The height of a field of one line of a size in a theme: 24 in <see cref="Density.Compact"/>, else
    /// <see cref="FieldHeight"/>.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="size">The size.</param>
    /// <returns>The height.</returns>
    internal static float LineHeight(FluentTheme theme, InputSize size) => theme.Density == Density.Compact ? 24 : FieldHeight(size);

    // D's room above and below the value, 3, 5, or 7 (lines 124 to 143), which a value higher than a line of text grows the box with;
    // in Compact what the line leaves of the 24.
    private static float SelectAround(InputSize size, float height, float stroke, FluentTextStyle text, bool compact) =>
        compact
            ? Math.Max(0, (height - (2 * stroke) - text.LineHeight) / 2)
            : size switch
            {
                InputSize.Small => 3,
                InputSize.Large => 7,
                _ => 5,
            };

    private static (float Box, float Beside) LineRoom(FluentSpacing s, InputSize room) =>
        room switch
        {
            InputSize.Small => (s.SpacingHorizontalSNudge, s.SpacingHorizontalXXS),
            InputSize.Large => (s.SpacingHorizontalM, s.SpacingHorizontalSNudge),
            _ => (s.SpacingHorizontalMNudge, s.SpacingHorizontalXXS),
        };

    /// <summary>
    /// The height of a field of one line of a size: 24, 32, or 40 (I lines 16 to 20 and 118 to 130).
    /// </summary>
    /// <param name="size">The size.</param>
    /// <returns>The height.</returns>
    internal static float FieldHeight(InputSize size) =>
        size switch
        {
            InputSize.Small => 24,
            InputSize.Large => 40,
            _ => 32,
        };

    private void Redraw()
    {
        if (_frame.IsNone)
        {
            return;
        }

        _flip = !_flip;
        _ = _frame.Draw(_flip ? _other : _one);
    }

    private void Draw(DrawingContext context, Rect box) => Paint(context, box);

    private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

    // The bottom edge of the outline appearance and the line of the focus, over the border. A disabled field has neither: its border
    // is colorNeutralStrokeDisabled all round, and it takes no focus (I lines 202 to 217).
    private void Paint(DrawingContext context, Rect box)
    {
        if (_drawn is not { } theme)
        {
            return;
        }

        PartStates states = Primitive.StatesOf(_frame);
        if ((states & PartStates.Disabled) != 0)
        {
            return;
        }

        FluentColors c = theme.Colors;
        float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
        float radius = RadiusOf(theme);
        bool pressed = (states & PartStates.Pressed) != 0;

        // The outline's bottom edge: colorNeutralStrokeAccessible, its hover, and its press or focus within (I lines 56 to 59 and 134
        // to 144); a field of many lines takes colorCompoundBrandStroke while it holds the focus (T lines 136 to 139). An error with no
        // focus makes the whole border red, the bottom edge included (I lines 181 to 185). The edge is the border's bottom with the
        // curve of the bottom corners, as a box of the radius's height with a bottom border alone draws it.
        if (_appearance == InputAppearance.Outline && !(_showsError && !_focused))
        {
            Color bottom =
                _focused ? (_shape == Shape.Area ? c.ColorCompoundBrandStroke : c.ColorNeutralStrokeAccessiblePressed)
                : pressed ? c.ColorNeutralStrokeAccessiblePressed
                : (states & PartStates.Hovered) != 0 ? c.ColorNeutralStrokeAccessibleHover
                : c.ColorNeutralStrokeAccessible;
            float edge = Math.Max(radius, stroke);
            context.FillRect(
                box.X,
                box.Y + box.Height - edge,
                box.Width,
                edge,
                new Paint(c.ColorTransparentBackground),
                new CornerRadii(0, 0, radius, radius),
                new Border(new BorderWidths(0, 0, 0, stroke), new Paint(bottom))
            );
        }

        // The line of the focus (I lines 61 to 112): 2 high (strokeWidthThick) across the whole box with the curve of the bottom
        // corners, of a box max(2, radius) high clipped to its bottom 2, in colorCompoundBrandStroke, or its press while pressed again;
        // it grows from the middle.
        float grown = _line.Value.Get();
        if (grown <= 0)
        {
            return;
        }

        float thick = theme.Sizes.StrokeWidths.StrokeWidthThick;
        float high = Math.Max(thick, radius);
        Color line = pressed && _focused ? c.ColorCompoundBrandStrokePressed : c.ColorCompoundBrandStroke;
        float middle = box.X + (box.Width / 2);
        using (context.PushTransform(Matrix3x2.CreateScale(grown, 1, new Vector2(middle, 0))))
        using (context.PushClip(box.X, box.Y + box.Height - thick, box.Width, thick, default))
        {
            context.FillRect(box.X, box.Y + box.Height - high, box.Width, high, new Paint(line), new CornerRadii(0, 0, radius, radius));
        }
    }

    // The room on the four sides of a box.
    private readonly record struct EdgeRoom(float Left, float Top, float Right, float Bottom)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "EdgeRoom";
            }

            var text = RecordText.Begin("EdgeRoom");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // The look of one button of a number box: its size, its corner, its colors by state, and its chevron.
    private sealed class SpinDress
    {
        private readonly InputDress _box;
        private readonly bool _up;
        private readonly GlyphText _chevron;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private bool _flip;

        // The size and the corners written last.
        private bool _laid;
        private bool _laidSmall;
        private float _laidRadius;

        public SpinDress(InputDress box, NumberBoxButton which, Element button)
        {
            (_box, _up, Button) = (box, which == NumberBoxButton.Increase, button);
            _chevron = new GlyphText(_up ? FluentIcons.ChevronUp16Regular : FluentIcons.ChevronDown16Regular, 16);
            _one = Draw;
            _other = DrawAgain;
            _ = Effect.Create(() => Apply(box._theme.Get()));
        }

        public Element Button { get; }

        private void Apply(FluentTheme theme)
        {
            FluentColors c = theme.Colors;
            bool small = IsSmall(theme);

            // The background under the pointer and pressed: colorSubtleBackgroundHover and Pressed for outline and underline, the
            // background's own hover and press for the filled ones (S lines 270 to 287 and 329 to 389); the chevron's color by state is
            // read by the draw function.
            (Color hover, Color press) = _box._appearance switch
            {
                InputAppearance.FilledDarker => (c.ColorNeutralBackground3Hover, c.ColorNeutralBackground3Pressed),
                InputAppearance.FilledLighter => (c.ColorNeutralBackground1Hover, c.ColorNeutralBackground1Pressed),
                _ => (c.ColorSubtleBackgroundHover, c.ColorSubtleBackgroundPressed),
            };
            _ = Button
                .Background(c.ColorTransparentBackground)
                .Cursor(CursorKind.Hand)
                .Hovered(new PaintStyle { Background = hover })
                .Pressed(new PaintStyle { Background = press })
                .Disabled(new PaintStyle { Background = c.ColorTransparentBackground });

            // 24 wide and 16 high, 12 when small (S lines 250 to 268 and 315 to 323), less the outer pixel the border takes; the
            // corner at the box's corner is borderRadiusMedium less the border (S lines 297 to 308).
            float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
            float radius = Math.Max(0, (_box.Underline ? 0 : theme.Radii.BorderRadiusMedium) - stroke);

            // They are compared with those the part wrote last, not with the node's: the button is handed to the app's SpinButton, so
            // a size or corners the app chained on it stay at a light and dark switch (PR #1573's review).
            if (!_laid || _laidSmall != small || _laidRadius != radius)
            {
                _ = Button.Width(24 - stroke).Height((small ? 12 : 16) - stroke);
                _ = Button.CornerRadius(_up ? new CornerRadii(0, radius, 0, 0) : new CornerRadii(0, 0, radius, 0));
                (_laid, _laidSmall, _laidRadius) = (true, small, radius);
            }

            _flip = !_flip;
            _ = Button.Draw(_flip ? _other : _one);
        }

        // Small in the small size and in Compact (design §13.1, question 80).
        private bool IsSmall(FluentTheme theme) => _box._size == InputSize.Small || theme.Density == Density.Compact;

        private void Draw(DrawingContext context, Rect box) => Paint(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

        // The chevron of 16, where S's padding centers it in the button's box: 5, 4, 5, 1 for the medium increase and 5, 1, 5, 4 for
        // its decrease (S lines 268 and 296 to 308), 4, 3, 6, 0 and 4, 0, 6, 3 when small (S lines 315 to 323), in a button 24 by 16 or
        // 12 whose outer pixel the border covers. Its color: colorNeutralForeground3, its hover, and its press; colorNeutralForegroundDisabled
        // while disabled (S lines 263 to 293).
        private void Paint(DrawingContext context, Rect box)
        {
            if (_box._drawn is not { } theme)
            {
                return;
            }

            FluentColors c = theme.Colors;
            float stroke = theme.Sizes.StrokeWidths.StrokeWidthThin;
            bool small = IsSmall(theme);
            float high = small ? 12 : 16;
            (float left, float top, float right, float bottom) =
                small ? (_up ? (4f, 3f, 6f, 0f) : (4f, 0f, 6f, 3f))
                : _up ? (5f, 4f, 5f, 1f)
                : (5f, 1f, 5f, 4f);

            // The button's box in S starts at the box's edge, under the border: its left edge is this box's, the increase's top is one
            // pixel above this box's, and the decrease's top is where the increase's ends, which is this box's.
            float x = box.X + left + ((24 - left - right - 16) / 2);
            float y = box.Y - (_up ? stroke : 0) + top + ((high - top - bottom - 16) / 2);
            PartStates states = Primitive.StatesOf(Button);
            Color color =
                (states & PartStates.Disabled) != 0 ? c.ColorNeutralForegroundDisabled
                : (states & PartStates.Pressed) != 0 ? c.ColorNeutralForeground3Pressed
                : (states & PartStates.Hovered) != 0 ? c.ColorNeutralForeground3Hover
                : c.ColorNeutralForeground3;
            _chevron.Draw(context, x, y, 16, 16, color);
        }
    }
}
