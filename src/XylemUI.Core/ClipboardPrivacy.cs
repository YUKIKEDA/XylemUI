namespace XylemUI;

/// <summary>
/// What a copy asks of the clipboard's history, its sync to the user's other devices, and the programs that record the clipboard
/// (design §6.0, "履歴に残さない書き方（行 PL5）"): <see cref="IClipboard.SetText(string, ClipboardPrivacy)"/> and
/// <see cref="IClipboard.SetImage"/> put marks beside the content. Whether a program that records the clipboard reads a mark is up to
/// that program; the clipboard only puts it.
/// </summary>
public enum ClipboardPrivacy
{
    /// <summary>
    /// No marks, as the overloads without a privacy write: the copy goes into the OS's history and sync, and a program may record it.
    /// </summary>
    Normal,

    /// <summary>
    /// Kept out of the history and the sync, and the programs that record the clipboard are asked not to: a copy from a private view.
    /// On Windows, the three formats <c>CanIncludeInClipboardHistory</c>, <c>CanUploadToCloudClipboard</c>, and
    /// <c>ExcludeClipboardContentFromMonitorProcessing</c>, each a DWORD of 0.
    /// </summary>
    Private,

    /// <summary>
    /// <see cref="Private"/>, and the content is marked as secret, which a program that still records it is asked to hide: a password.
    /// Windows has no such mark, so it puts what <see cref="Private"/> puts there.
    /// </summary>
    Secret,
}
