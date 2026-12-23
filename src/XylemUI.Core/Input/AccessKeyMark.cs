using System.Text;

namespace XylemUI;

/// <summary>
/// Reads the access key mark of a text (design §13.1, "How an access key is written"): the character after the first single
/// <c>_</c> is the key, and the text is shown without the <c>_</c>; <c>__</c> shows one <c>_</c>, and a <c>_</c> at the end stays.
/// The access text, the menu made from an app's data, and the menus handed to the OS read the mark here.
/// </summary>
internal static class AccessKeyMark
{
    /// <summary>
    /// Reads the text: the text as shown, and where its key is in it.
    /// </summary>
    /// <param name="text">The text, with <c>_</c> before its key.</param>
    /// <param name="at">The index of the key in the text returned; -1 when the text has no key.</param>
    /// <returns>The text as shown.</returns>
    public static string Read(string text, out int at)
    {
        at = -1;
        if (!text.Contains('_', StringComparison.Ordinal))
        {
            return text;
        }

        var shown = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '_' && i + 1 < text.Length)
            {
                i++;
                if (text[i] != '_' && at < 0)
                {
                    at = shown.Length;
                }
            }

            _ = shown.Append(text[i]);
        }

        return shown.ToString();
    }

    /// <summary>
    /// Returns the text with its mark removed, as the macOS menu and the name for assistive technology take it.
    /// </summary>
    /// <param name="text">The text, with <c>_</c> before its key.</param>
    /// <returns>The text as shown.</returns>
    public static string Remove(string text) => Read(text, out _);

    /// <summary>
    /// Returns the text written for a Win32 menu (<c>HMENU</c>): <c>&amp;</c> before the key, each <c>&amp;</c> of the text doubled.
    /// </summary>
    /// <param name="text">The text, with <c>_</c> before its key.</param>
    /// <returns>The text for <c>MENUITEMINFOW.dwTypeData</c>.</returns>
    public static string ToWin32(string text)
    {
        string shown = Read(text, out int at);
        var menu = new StringBuilder(shown.Length + 2);
        for (int i = 0; i < shown.Length; i++)
        {
            if (i == at)
            {
                _ = menu.Append('&');
            }

            _ = menu.Append(shown[i]);
            if (shown[i] == '&')
            {
                _ = menu.Append('&');
            }
        }

        return menu.ToString();
    }
}
