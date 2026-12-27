using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text;

/// <summary>
/// A range of a text of one script that one font renders, to shape and draw as one glyph run (design §4.1, step E).
/// </summary>
/// <param name="Font">The font.</param>
/// <param name="Start">The index of the run's first UTF-16 character in the text.</param>
/// <param name="Length">The number of UTF-16 characters in the run.</param>
/// <param name="Scale">The factor to multiply the size asked for by when the run is shaped and drawn.</param>
public readonly record struct FontRun(Font Font, int Start, int Length, float Scale)
{
    /// <summary>
    /// Gets the script the run is shaped in, its ISO 15924 tag as HarfBuzz keeps it (design §4.1, step D); 0 for the script of its
    /// first character that has one.
    /// </summary>
    internal uint Script { get; init; }

    /// <summary>
    /// Gets the embedding level of the run in the low seven bits and the level of its paragraph in the high one (design §4.2,
    /// "組む流れ"); 0 in a text with nothing right to left.
    /// </summary>
    internal byte Bidi { get; init; }

    /// <summary>
    /// Gets the embedding level of the run (UAX #9): an odd one is shaped and drawn right to left.
    /// </summary>
    internal byte Level => (byte)(Bidi & 0x7F);

    /// <summary>
    /// Gets the embedding level of the paragraph the run is in: 0 left to right, 1 right to left.
    /// </summary>
    internal byte ParagraphLevel => (byte)(Bidi >> 7);

    /// <summary>
    /// Gets a value indicating whether the run is shaped and drawn right to left.
    /// </summary>
    internal bool IsRightToLeft => (Bidi & 1) != 0;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FontRun";
        }

        var text = RecordText.Begin("FontRun");
        _ = PrintMembers(text);

        if (Bidi != 0)
        {
            text.Append(", Level = ").Append(Level).Append(", ParagraphLevel = ").Append(ParagraphLevel);
        }

        // Two runs that differ in the script alone are not equal: the text shows why.
        if (Script != 0)
        {
            text.Append(", Script = ");
            for (int shift = 24; shift >= 0; shift -= 8)
            {
                text.Append((char)((Script >> shift) & 0xFF));
            }
        }

        return RecordText.End(text, true);
    }
}
