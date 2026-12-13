using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A range of a text field's text that moves and is deleted as one (design §13.1, "文字の入力の組", "不可分の範囲の API"): the caret
/// steps over it, Backspace and Delete take all of it, and an edit that removes its first character or overlaps part of it takes the
/// range away and leaves its text as plain text. A mention's text is such a range, with the person's id as its tag.
/// </summary>
/// <param name="Start">The range's start, in UTF-16 code units of the text.</param>
/// <param name="Length">The range's length, in UTF-16 code units.</param>
/// <param name="Tag">What the app gave the range (an id); <see langword="null"/> for nothing.</param>
public readonly record struct AtomicRange(int Start, int Length, object? Tag)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AtomicRange";
        }

        var text = RecordText.Begin("AtomicRange");
        return RecordText.End(text, PrintMembers(text));
    }
}
