using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The colors of what a code field draws beside its text (design §13.1, "文書とコードの表示"); one that is <see langword="null"/> is the
/// field's text color, lighter for the line numbers and the border.
/// </summary>
/// <param name="LineNumber">The line numbers.</param>
/// <param name="CurrentLineNumber">The number of the caret's line.</param>
/// <param name="CurrentLineBorder">The thin border around the caret's line.</param>
internal readonly record struct CodeFieldColors(Color? LineNumber = null, Color? CurrentLineNumber = null, Color? CurrentLineBorder = null)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CodeFieldColors";
        }

        var text = RecordText.Begin("CodeFieldColors");
        return RecordText.End(text, PrintMembers(text));
    }
}
