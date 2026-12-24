using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a color's hex field writes and reads (design §13.1, "選ぶ組の残り", "色の選択").
/// </summary>
public sealed record ColorHexFieldOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColorHexFieldOptions";
        }

        var text = RecordText.Begin("ColorHexFieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether the field writes and reads the alpha: <see langword="true"/> writes it after the blue, as
    /// <c>#RRGGBBAA</c>, and reads the alpha of 4 and 8 digits; <see langword="false"/>, the default, writes <c>#RRGGBB</c> and
    /// reads 4 and 8 digits as their color alone, dropping the alpha, so that the user cannot set an alpha the field does not show
    /// (design §13.1, "色の選択のテーマ").
    /// </summary>
    public bool IncludeAlpha { get; init; }

    /// <summary>
    /// Gets what makes the field from its text and its options, so that a theme draws the box (Fluent.ColorHexField); the
    /// primitive's TextField when <see langword="null"/>.
    /// </summary>
    internal Func<Signal<string>, TextFieldOptions, Element>? Field { get; init; }
}
