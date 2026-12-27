using XylemUI.Primitives;
using XylemUI.Text;

namespace XylemUI.Theme.Fluent;

// The Fluent font picker (design §13.1, "フォントの選択（FontPicker）"). Fluent v9 and WinUI have none: the box, the list, and the rows are
// the select's (Fluent.Select.cs), and a row's content is Qt's QFontComboBox (qtbase 6.10.1, qfontcombobox.cpp lines 196 to 264).
public static partial class Fluent
{
    private static readonly AccessibilityInfo NoSampleNode = new() { Excluded = true };

    /// <summary>
    /// Makes a font picker (<see cref="Primitive.FontPicker(Signal{string?}, Func{FontFamilyName, Element}, FontPickerOptions?)"/>)
    /// drawn as <see cref="Select{T}(Signal{T}, IReadOnlyList{T}, Func{T, Element}, SelectOptions{T}?, InputAppearance, InputSize?)"/>.
    /// The name of a family with Latin letters is drawn in the family's own font; another family's, such as a font of symbols, is
    /// drawn in the text's font, with a sample in the family's after it. Assistive technology reads the name alone.
    /// The families that were not shown before take turns, a few a frame: until its turn, a name is in the text's font.
    /// </summary>
    /// <param name="family">The English name of the family chosen, written both ways; <see langword="null"/> for none.</param>
    /// <param name="options">Which families are listed, the placeholder, and the list's look and height; the defaults when
    /// <see langword="null"/>. A list given no height is at most 80 % of the window's, as the Fluent select's. A panel the app gives takes the place of the theme's.</param>
    /// <param name="appearance">The look of the box.</param>
    /// <param name="size">The size; <see langword="null"/> for the size of the Fluent field around it, else
    /// <see cref="InputSize.Medium"/>.</param>
    /// <returns>The box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's argument is not a value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope; or the window has no fonts.</exception>
    [UiThreadOnly]
    public static Element FontPicker(
        Signal<string?> family,
        FontPickerOptions? options = null,
        InputAppearance appearance = InputAppearance.Outline,
        InputSize? size = null
    )
    {
        ArgumentNullException.ThrowIfNull(family);
        var turns = FontTurns.OfWindow();
        return Primitive.FontPicker(family, name => FontName(turns, name), options, select => SelectLook(select, appearance, size));
    }

    // The name in the text's font until the family's turn comes.
    private static Element FontName(FontTurns turns, FontFamilyName family) =>
        turns.Wait(family.Name) is { } turn
            ? Elements.Show(turn, () => FontName(turns.Of(family.Name), family), () => Elements.Text(family.DisplayName))
            : FontName(turns.Of(family.Name), family);

    // A family's name, and its sample after it, 8 on: Qt puts two spaces between them (lines 253 to 262).
    private static Element FontName(FontSamples.Drawing drawing, FontFamilyName family)
    {
        Element name = Elements.Text(family.DisplayName);
        if (drawing.OwnFont)
        {
            return name.FontFamily(family.Name);
        }

        return drawing.Sample is { } sample
            ? Elements.Row(name, Elements.Text(sample).FontFamily(family.Name).Accessible(NoSampleNode)).Gap(8).AlignItems(AlignItems.Center)
            : name;
    }
}
