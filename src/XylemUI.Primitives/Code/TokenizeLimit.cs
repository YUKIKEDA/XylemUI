using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The largest text a code field colors (design §13.1, "文書とコードの表示", "大きなファイル"): a text past either number is shown in one
/// color.
/// </summary>
/// <param name="Characters">The most UTF-16 code units.</param>
/// <param name="Lines">The most lines.</param>
internal readonly record struct TokenizeLimit(int Characters, int Lines)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TokenizeLimit";
        }

        var text = RecordText.Begin("TokenizeLimit");
        return RecordText.End(text, PrintMembers(text));
    }
}
