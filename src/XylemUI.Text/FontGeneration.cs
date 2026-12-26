namespace XylemUI.Text;

/// <summary>
/// The number that grows with each change of the fonts a text may resolve to (design §4.5, "OS のフォントの変化"): a file an app
/// registered (<see cref="AppFontSet.Generation"/>) and a change of the OS's fonts. A text shaped at another number is shaped
/// again before it is measured or drawn, also in a tree of another thread, which reads the number the next time it measures.
/// </summary>
internal static class FontGeneration
{
    private static int _systemChanges;

    /// <summary>
    /// Gets the number now.
    /// </summary>
    public static int Current => AppFontSet.Generation + Volatile.Read(ref _systemChanges);

    /// <summary>
    /// Counts a change of the OS's fonts, which a provider saw and raised <see cref="IFontProvider.FontsChanged"/> for.
    /// </summary>
    public static void NoteSystemChange() => _ = Interlocked.Increment(ref _systemChanges);
}
