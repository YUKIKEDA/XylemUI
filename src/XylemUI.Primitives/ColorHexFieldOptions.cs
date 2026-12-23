using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a color's hex field writes (design §13.1, "選ぶ組の残り", "色の選択").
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
    /// Gets a value indicating whether the field writes the alpha after the blue, as <c>#RRGGBBAA</c>; <see langword="false"/>, the
    /// default, writes <c>#RRGGBB</c>. The field reads either way.
    /// </summary>
    public bool IncludeAlpha { get; init; }
}
