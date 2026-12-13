namespace XylemUI.Primitives;

/// <summary>
/// The text a text field copied last and the atomic ranges inside it, one pair for the process (design §13.1, "コピーと貼り付け"): the
/// clipboard holds plain text only, so a paste of the same text into a field with ranges gets the ranges back, as GPUI keeps a hash
/// of the text beside its metadata on Windows (zed v1.25.3, <c>crates/gpui_windows/src/clipboard.rs</c> lines 241 to 249). The
/// fields that use it are on the UI thread.
/// </summary>
internal static class AtomicClipboard
{
    private static string? _text;
    private static AtomicRange[]? _ranges;

    /// <summary>
    /// Remembers what a field copied: its text and its ranges, from the text's start.
    /// </summary>
    /// <param name="text">The text copied.</param>
    /// <param name="ranges">The ranges wholly inside it; <see langword="null"/> for none.</param>
    public static void Remember(string text, AtomicRange[]? ranges)
    {
        _text = text;
        _ranges = ranges;
    }

    /// <summary>
    /// Returns the ranges of the text copied last when a text pasted is that text (ordinal), moved to where it is pasted.
    /// </summary>
    /// <param name="text">The text pasted.</param>
    /// <param name="at">Where it is pasted.</param>
    /// <returns>The ranges; <see langword="null"/> for none.</returns>
    public static AtomicRange[]? RangesOf(string text, int at)
    {
        if (_ranges is not { } ranges || !string.Equals(text, _text, StringComparison.Ordinal))
        {
            return null;
        }

        var moved = new AtomicRange[ranges.Length];
        for (int i = 0; i < ranges.Length; i++)
        {
            moved[i] = ranges[i] with { Start = ranges[i].Start + at };
        }

        return moved;
    }
}
