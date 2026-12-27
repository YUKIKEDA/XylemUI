using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// An image read from the clipboard, as a file of the type named (design §13.1, "書式のある文字を編集する欄").
/// </summary>
/// <param name="Data">The file's bytes.</param>
/// <param name="MediaType">The type: <c>image/png</c>, or <c>image/bmp</c> when the clipboard holds only a bitmap of the OS.</param>
public sealed record ClipboardImage(ReadOnlyMemory<byte> Data, string MediaType)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ClipboardImage";
        }

        var text = RecordText.Begin("ClipboardImage");
        return RecordText.End(text, PrintMembers(text));
    }
}
