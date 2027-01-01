namespace XylemUI;

/// <summary>
/// The characters a notification's texts may hold (design §6.0.3, "呼び方"; Issue #164, comment 8089519769): those of an XML 1.0
/// document, in which the OS reads it. Checked in the app core, so that a headless app refuses what a desktop one does.
/// </summary>
internal static class NotificationText
{
    /// <summary>Throws when a text holds a character that XML 1.0 cannot hold.</summary>
    /// <param name="text">The text.</param>
    /// <param name="name">The name of the parameter or member that holds it.</param>
    /// <exception cref="ArgumentException">
    /// The text holds a control character other than tab, line feed, and carriage return, a surrogate without its pair, or U+FFFE
    /// or U+FFFF.
    /// </exception>
    public static void Verify(string text, string name)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }

            if ((c < ' ' && c is not ('\t' or '\n' or '\r')) || char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF')
            {
                throw new ArgumentException(
                    $"The text holds U+{(int)c:X4} at {i}, which an XML document cannot hold; a notification cannot show it.",
                    name
                );
            }
        }
    }
}
