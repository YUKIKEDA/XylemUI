namespace XylemUI.Text;

/// <summary>
/// The numbers of the closing of fonts that were not used (design §4.5, "使っていないフォントを閉じる"): none is a setting an app
/// can change (導いた).
/// </summary>
internal static class FontCloser
{
    /// <summary>
    /// The most fonts closed at once when the UI thread has no work: about 1 ms (作り手の選択).
    /// </summary>
    public const int MostWhenIdle = 10;

    /// <summary>
    /// How long a font's contents go unread before they are closed (決定, Issue #2120).
    /// </summary>
    public static readonly TimeSpan Unused = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How often the UI thread looks for fonts to close while some are open.
    /// </summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
}
