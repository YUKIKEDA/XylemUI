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

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FontRun";
        }

        var text = RecordText.Begin("FontRun");
        _ = PrintMembers(text);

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
