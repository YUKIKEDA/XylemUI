using XylemUI.RecordTextSwitches.Primitives;
using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Which families a font picker lists, and the look and the height of its list (design §13.1, "フォントの選択（FontPicker）").
/// </summary>
public sealed record FontPickerOptions
{
    private readonly float _maxDropDownHeight = 360;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FontPickerOptions";
        }

        var text = RecordText.Begin("FontPickerOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets whether a family is in the list, such as one that keeps the monospaced families; <see langword="null"/>, the default,
    /// lists every family. The box shows a value the filter leaves out all the same.
    /// </summary>
    public Func<FontFamilyName, bool>? Filter { get; init; }

    /// <summary>
    /// Gets the text the box shows, at half the opacity, while the value is <see langword="null"/>; <see langword="null"/>, the
    /// default, shows nothing.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Gets the look of the open list: given the list, it returns a node that holds it, or the list itself with a look (a background,
    /// a border, a padding); <see langword="null"/>, the default, shows the list with no look.
    /// </summary>
    public Func<Element, Element>? Panel { get; init; }

    /// <summary>
    /// Gets the most height of the open list, in logical pixels, past which it scrolls; 360 by default.
    /// </summary>
    public float MaxDropDownHeight
    {
        get => _maxDropDownHeight;
        init => (_maxDropDownHeight, HasMaxDropDownHeight) = (value, true);
    }

    /// <summary>
    /// Gets a value indicating whether the app gave <see cref="MaxDropDownHeight"/>: a theme gives its own height to a list that has
    /// none.
    /// </summary>
    internal bool HasMaxDropDownHeight { get; private init; }
}
