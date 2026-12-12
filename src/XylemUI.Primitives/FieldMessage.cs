using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A message an app gives a field (design §13.1, "文字の入力の組", "知らせの種類"): its kind and its text.
/// </summary>
/// <param name="Kind">The kind: an error makes the control invalid; the other kinds describe it.</param>
/// <param name="Text">The text the field shows and assistive technology reads.</param>
public readonly record struct FieldMessage(FieldMessageKind Kind, string Text)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FieldMessage";
        }

        var text = RecordText.Begin("FieldMessage");
        return RecordText.End(text, PrintMembers(text));
    }
}
