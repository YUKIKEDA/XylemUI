namespace XylemUI.Platform.Windows;

/// <summary>
/// PROBE for Issue #1399, not for merging: appends timed lines to the file XYLEM_UIA_TRACE names.
/// </summary>
internal static class ProbeTrace
{
    private static readonly string? FilePath = Environment.GetEnvironmentVariable("XYLEM_UIA_TRACE");
    private static readonly Lock Gate = new();

    /// <summary>Gets a value indicating whether the trace is on.</summary>
    public static bool On => FilePath is not null;

    /// <summary>A timestamp in milliseconds.</summary>
    /// <param name="timestamp">The timestamp.</param>
    /// <returns>The milliseconds.</returns>
    public static double Ms(long timestamp) => timestamp * 1000.0 / TimeProvider.System.TimestampFrequency;

    /// <summary>Appends a line.</summary>
    /// <param name="what">The line.</param>
    public static void Log(string what)
    {
        if (FilePath is null)
        {
            return;
        }

        string line = $"{Ms(TimeProvider.System.GetTimestamp()),12:F1} t{Environment.CurrentManagedThreadId,-3} {what}\n";
        lock (Gate)
        {
            File.AppendAllText(FilePath, line);
        }
    }
}
