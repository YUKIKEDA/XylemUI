using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text;

/// <summary>
/// One change of a <see cref="TextBuffer"/>: the text in <see cref="Start"/> to <see cref="OldEnd"/> before it is the text in
/// <see cref="Start"/> to <see cref="NewEnd"/> after it, and the text around it is the same.
/// </summary>
/// <param name="Start">The UTF-16 offset the change starts at.</param>
/// <param name="OldLength">The number of UTF-16 code units taken out.</param>
/// <param name="NewLength">The number of UTF-16 code units put in.</param>
public readonly record struct TextBufferChange(int Start, int OldLength, int NewLength)
{
    /// <summary>
    /// Gets the end of the text taken out, an offset in the text before the change.
    /// </summary>
    public int OldEnd => Start + OldLength;

    /// <summary>
    /// Gets the end of the text put in, an offset in the text after the change.
    /// </summary>
    public int NewEnd => Start + NewLength;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TextBufferChange";
        }

        var text = RecordText.Begin("TextBufferChange");
        return RecordText.End(text, PrintMembers(text));
    }
}
