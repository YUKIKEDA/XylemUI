using System.Globalization;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent swatch pickers (design §13.1, "見本から選ぶ", "テーマ").
public static partial class Fluent
{
    /// <summary>
    /// Makes a picker of colors (<see cref="Primitive.SwatchPicker{T}(Signal{T?}, IReadOnlyList{T}, Func{T, Element}, SwatchPickerOptions{T}?)"/>
    /// of <see cref="Color"/>) drawn as Fluent v9's <c>SwatchPicker</c> of <c>ColorSwatch</c>: each swatch a box of 28 (20, 24, or 32)
    /// filled with its color, the chosen one with Fluent's two rings inside it. A swatch's name is its color in hexadecimal,
    /// <c>#RRGGBB</c>, or <c>#RRGGBBAA</c> when it is not opaque, unless the options' <see cref="SwatchPickerOptions{T}.NameOf"/>
    /// gives one.
    /// </summary>
    /// <param name="selected">The color chosen; <see langword="null"/> for none.</param>
    /// <param name="colors">The swatches' colors, in order.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="size">The size of a swatch.</param>
    /// <param name="shape">The shape of a swatch.</param>
    /// <param name="spacing">The room between the swatches.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">There is no color, or two are the same.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element ColorSwatchPicker(
        Signal<Color?> selected,
        IReadOnlyList<Color> colors,
        SwatchPickerOptions<Color>? options = null,
        SwatchSize size = SwatchSize.Medium,
        SwatchShape shape = SwatchShape.Square,
        SwatchSpacing spacing = SwatchSpacing.Medium
    )
    {
        ArgumentNullException.ThrowIfNull(colors);
        SwatchPickerOptions<Color> settings = options ?? new SwatchPickerOptions<Color>();
        if (settings.NameOf is null)
        {
            settings = settings with { NameOf = HexOf };
        }

        return SwatchPicker(selected, colors, _ => Elements.Box(), settings, size, shape, spacing, (item, index) => item.Background(colors[index]));
    }

    /// <summary>
    /// Makes a swatch picker of reference values
    /// (<see cref="Primitive.SwatchPicker{T}(Signal{T?}, IReadOnlyList{T}, Func{T, Element}, SwatchPickerOptions{T}?)"/>) drawn as
    /// Fluent v9's: each swatch a box of the size and the shape that holds the app's content, the chosen one with Fluent's two rings
    /// inside it.
    /// </summary>
    /// <typeparam name="T">The type of a swatch's value.</typeparam>
    /// <param name="selected">The value chosen; <see langword="null"/> for none.</param>
    /// <param name="items">The swatches' values, in order.</param>
    /// <param name="swatch">Makes a swatch's content from its value.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="size">The size of a swatch.</param>
    /// <param name="shape">The shape of a swatch.</param>
    /// <param name="spacing">The room between the swatches.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">There is no item, an item is null, or two are the same.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element SwatchPicker<T>(
        Signal<T?> selected,
        IReadOnlyList<T> items,
        Func<T, Element> swatch,
        SwatchPickerOptions<T>? options = null,
        SwatchSize size = SwatchSize.Medium,
        SwatchShape shape = SwatchShape.Square,
        SwatchSpacing spacing = SwatchSpacing.Medium
    )
        where T : class
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(items);
        CheckSwatch(size, shape, spacing);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element picker = Primitive.SwatchPickerOfReferences(selected, items, swatch, options, (item, index) =>
            DressSwatch(theme, item, size, shape, () => EqualityComparer<T>.Default.Equals(selected.Get(), items[index]))
        );
        return picker.Gap(spacing == SwatchSpacing.Small ? 2 : 4);
    }

    /// <summary>
    /// Makes a swatch picker of values of a value type drawn as Fluent v9's, as
    /// <see cref="SwatchPicker{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SwatchPickerOptions{T}?, SwatchSize, SwatchShape, SwatchSpacing)"/>.
    /// </summary>
    /// <typeparam name="T">The type of a swatch's value.</typeparam>
    /// <param name="selected">The value chosen; <see langword="null"/> for none.</param>
    /// <param name="items">The swatches' values, in order.</param>
    /// <param name="swatch">Makes a swatch's content from its value.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="size">The size of a swatch.</param>
    /// <param name="shape">The shape of a swatch.</param>
    /// <param name="spacing">The room between the swatches.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="ArgumentException">There is no item, or two are the same.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element SwatchPicker<T>(
        Signal<T?> selected,
        IReadOnlyList<T> items,
        Func<T, Element> swatch,
        SwatchPickerOptions<T>? options = null,
        SwatchSize size = SwatchSize.Medium,
        SwatchShape shape = SwatchShape.Square,
        SwatchSpacing spacing = SwatchSpacing.Medium
    )
        where T : struct => SwatchPicker(selected, items, swatch, options, size, shape, spacing, part: null);

    // The swatch picker of values of a value type, with what the color picker lays on each swatch beside the theme's look.
    private static Element SwatchPicker<T>(
        Signal<T?> selected,
        IReadOnlyList<T> items,
        Func<T, Element> swatch,
        SwatchPickerOptions<T>? options,
        SwatchSize size,
        SwatchShape shape,
        SwatchSpacing spacing,
        Action<Element, int>? part
    )
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(items);
        CheckSwatch(size, shape, spacing);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element picker = Primitive.SwatchPickerOfValues(selected, items, swatch, options, (item, index) =>
        {
            part?.Invoke(item, index);
            DressSwatch(theme, item, size, shape, () => selected.Get() is T chosen && EqualityComparer<T>.Default.Equals(chosen, items[index]));
        });
        return picker.Gap(spacing == SwatchSpacing.Small ? 2 : 4);
    }

    private static void CheckSwatch(SwatchSize size, SwatchShape shape, SwatchSpacing spacing)
    {
        if (size is < SwatchSize.ExtraSmall or > SwatchSize.Large)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of SwatchSize.");
        }

        if (shape is < SwatchShape.Rounded or > SwatchShape.Circular)
        {
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "The shape is not a value of SwatchShape.");
        }

        if (spacing is not (SwatchSpacing.Small or SwatchSpacing.Medium))
        {
            throw new ArgumentOutOfRangeException(nameof(spacing), spacing, "The spacing is not a value of SwatchSpacing.");
        }
    }

    // A color in hexadecimal, #RRGGBB, with the alpha after it when it is not opaque (PR #1047).
    private static string HexOf(Color color) =>
        color.A == 255
            ? string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}");

    // One swatch's look (useColorSwatchStyles.styles.ts lines 105 to 145 for the sizes and the shapes, 22 to 103 for the rings): a
    // box of the size with a border of 1 in colorTransparentStroke and the shape's corners, clipping its content; on hover, on
    // press, while chosen, and while its focus shows, two rings inside it, the first of the brand's stroke (colorStrokeFocus2 for
    // the focus) and the second of colorStrokeFocus1. Fluent's two rings are two inset box shadows: the brand's of the first spread
    // over colorStrokeFocus1's of the second, so the pair ends at the second spread (selected: 3 over 5; hovered 4 over 6; pressed
    // 4 over 7; a small swatch 2 over 3). The core's inner ring draws two rings of one width, so each takes half of the second
    // spread: the pair ends where Fluent's ends, and the border between the two colors moves by half a pixel to a pixel. In forced colors the hover and the press take colorBrandStroke2Hover and
    // colorBrandStroke2Pressed, and the chosen one colorBrandStroke2Pressed. A disabled swatch draws no ring.
    private static void DressSwatch(IReadOnlySignal<FluentTheme> theme, Element item, SwatchSize size, SwatchShape shape, Func<bool> chosen)
    {
        float side = size switch
        {
            SwatchSize.ExtraSmall => 20,
            SwatchSize.Small => 24,
            SwatchSize.Medium => 28,
            _ => 32,
        };
        bool small = size is SwatchSize.ExtraSmall or SwatchSize.Small;
        _ = item.Width(side).Height(side).Border(1, default(Color)).Overflow(XylemUI.Overflow.Hidden, XylemUI.Overflow.Hidden);
        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentColors c = current.Colors;
            FluentStrokeWidths w = current.Sizes.StrokeWidths;
            bool highContrast = current.Variant == ThemeVariant.HighContrast;
            bool on = chosen();
            Color brand = highContrast ? c.ColorBrandStroke2Pressed : c.ColorBrandStroke1;
            Color hover = on
                ? highContrast
                    ? c.ColorBrandStroke2Hover
                    : c.ColorCompoundBrandStrokeHover
                : highContrast
                    ? c.ColorBrandStroke2Hover
                    : c.ColorBrandStroke1;
            Color press = highContrast ? c.ColorBrandStroke2Pressed : c.ColorCompoundBrandStrokePressed;
            Color white = c.ColorStrokeFocus1;

            // The second spreads of Fluent's pairs of rings (where the pair ends), by size and state.
            float hovered = on
                ? small
                    ? w.StrokeWidthThicker
                    : 6
                : size == SwatchSize.ExtraSmall
                    ? w.StrokeWidthThick
                    : w.StrokeWidthThicker;
            float pressed = on
                ? small
                    ? w.StrokeWidthThickest
                    : 7
                : small
                    ? w.StrokeWidthThicker
                    : w.StrokeWidthThickest;
            float rest = small ? w.StrokeWidthThicker : 5;
            float focus = on ? rest : w.StrokeWidthThicker;
            float radius = shape switch
            {
                SwatchShape.Rounded => current.Radii.BorderRadiusMedium,
                SwatchShape.Circular => current.Radii.BorderRadiusCircular,
                _ => current.Radii.BorderRadiusNone,
            };
            _ = item.CornerRadius(radius)
                .BorderPaint(c.ColorTransparentStroke)
                .Checked(new PaintStyle { InnerRing = new InnerRing(brand, rest / 2, white) })
                .Hovered(new PaintStyle { InnerRing = new InnerRing(hover, hovered / 2, white) })
                .Pressed(new PaintStyle { InnerRing = new InnerRing(press, pressed / 2, white) })
                .FocusVisible(new PaintStyle { InnerRing = new InnerRing(c.ColorStrokeFocus2, focus / 2, white) })
                .Disabled(new PaintStyle { InnerRing = new InnerRing(default, 0) });
        });
    }
}
