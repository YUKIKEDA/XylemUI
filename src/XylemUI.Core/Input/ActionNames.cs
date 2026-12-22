using System.Text;

namespace XylemUI;

/// <summary>
/// The readable form of an action's name, the title of an action whose attribute names no message (design §13.1, "The command
/// palette", "The title"). The rules are those of zed's <c>humanize_action_name</c> (<c>crates/command_palette/src/command_palette.rs</c>
/// from line 867 in v1.25.3), except that a name that starts with a capital does not start with a space.
/// </summary>
internal static class ActionNames
{
    /// <summary>
    /// Makes a name readable. A colon after a colon becomes a space and an underscore always does, so <c>editor::select_all</c> is
    /// <c>editor: select all</c>. A capital starts a word and is lower-cased; a run of two or more capitals keeps its case as one
    /// word, and when a lower-case letter follows the run, the run's last capital starts the next word instead (<c>zed::OpenURL</c>
    /// is <c>zed: open URL</c>, <c>zed::OpenURLInBrowser</c> is <c>zed: open URL in browser</c>). A word gets a space before it
    /// only where the text so far does not end with one. A digit is an ordinary character, and ends a run without taking its last
    /// capital.
    /// </summary>
    /// <param name="name">The name of an action.</param>
    /// <returns>The readable form.</returns>
    internal static string Humanize(string name)
    {
        var text = new StringBuilder(name.Length + 8);
        int i = 0;
        while (i < name.Length)
        {
            char c = name[i];
            if (c == ':')
            {
                _ = text.Append(text.Length > 0 && text[^1] == ':' ? ' ' : ':');
                i++;
            }
            else if (c == '_')
            {
                _ = text.Append(' ');
                i++;
            }
            else if (char.IsUpper(c))
            {
                int end = i + 1;
                while (end < name.Length && char.IsUpper(name[end]))
                {
                    end++;
                }

                if (end - i == 1)
                {
                    Word(text);
                    _ = text.Append(char.ToLowerInvariant(c));
                }
                else if (end < name.Length && char.IsLower(name[end]))
                {
                    Word(text);
                    _ = text.Append(name, i, end - 1 - i);
                    Word(text);
                    _ = text.Append(char.ToLowerInvariant(name[end - 1]));
                }
                else
                {
                    Word(text);
                    _ = text.Append(name, i, end - i);
                }

                i = end;
            }
            else
            {
                _ = text.Append(c);
                i++;
            }
        }

        return text.ToString();
    }

    // Puts the space before a word, where the text so far does not end with one; zed puts one at the start of the name too.
    private static void Word(StringBuilder text)
    {
        if (text.Length > 0 && text[^1] != ' ')
        {
            _ = text.Append(' ');
        }
    }
}
