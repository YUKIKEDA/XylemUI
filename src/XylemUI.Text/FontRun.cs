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
    private const int LevelShift = 20;
    private const uint ScriptMask = (1u << LevelShift) - 1;
    private const uint LevelMask = 0xFFu << LevelShift;
    private const int OrientationShift = LevelShift + 8;
    private const uint OrientationMask = 0b11u << OrientationShift;

    // The script's four letters in the low 20 bits, 5 bits a letter, Bidi above them, and Orientation in the 2 bits above that. A
    // field for the level or the orientation alone would make every run 8 bytes larger, those of a text that runs left to right as a
    // whole too (design §3.2).
    private readonly uint _scriptAndLevel;

    /// <summary>
    /// Gets the script the run is shaped in, its ISO 15924 tag as HarfBuzz keeps it (design §4.1, step D); 0 for the script of its
    /// first character that has one.
    /// </summary>
    internal uint Script
    {
        get => Unpack(_scriptAndLevel & ScriptMask);
        init => _scriptAndLevel = (_scriptAndLevel & ~ScriptMask) | Pack(value);
    }

    /// <summary>
    /// Gets the embedding level of the run in the low seven bits and the level of its paragraph in the high one (design §4.2,
    /// "組む流れ"); 0 in a text with nothing right to left.
    /// </summary>
    internal byte Bidi
    {
        get => (byte)(_scriptAndLevel >> LevelShift);
        init => _scriptAndLevel = (_scriptAndLevel & ~LevelMask) | ((uint)value << LevelShift);
    }

    /// <summary>
    /// Gets how the run's glyphs lie (design §4.16, "字の向き"): <see cref="RunOrientation.Horizontal"/> in a horizontal text, and in
    /// a vertical one standing or on their side.
    /// </summary>
    internal RunOrientation Orientation
    {
        get => (RunOrientation)((_scriptAndLevel & OrientationMask) >> OrientationShift);
        init => _scriptAndLevel = (_scriptAndLevel & ~OrientationMask) | ((uint)value << OrientationShift);
    }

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

        if (Orientation != RunOrientation.Horizontal)
        {
            text.Append(", Orientation = ").Append(Orientation);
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

    // A tag is an upper case letter and three lower case ones (ISO 15924), so the low 5 bits of each tell it.
    private static uint Pack(uint tag) => ((tag >> 9) & 0xF8000) | ((tag >> 6) & 0x7C00) | ((tag >> 3) & 0x3E0) | (tag & 0x1F);

    private static uint Unpack(uint packed) =>
        packed == 0 ? 0 : 0x40606060 | ((packed & 0xF8000) << 9) | ((packed & 0x7C00) << 6) | ((packed & 0x3E0) << 3) | (packed & 0x1F);
}
