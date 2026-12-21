using System.Runtime.InteropServices;

namespace XylemUI.Primitives;

/// <summary>
/// The default rule that finds the word a <c>@</c> field offers candidates for (design §13.1, "文字の入力の組", "語の見つけ方"), as zed's
/// <c>MentionCompletion::try_parse</c> finds a mention (<c>agent_ui/src/completion_provider.rs</c>, lines 2082 to 2111).
/// </summary>
internal static class MentionWord
{
    /// <summary>
    /// Returns the word that holds the caret: from the rightmost trigger before the caret that is at the start of the text or after a
    /// white space, <c>(</c>, <c>[</c>, or <c>{</c>, and that no white space follows, to the next white space. An atomic range bounds
    /// a word as a white space does, so that a mention is never a word.
    /// </summary>
    /// <param name="text">The text the field shows.</param>
    /// <param name="caret">The caret's position.</param>
    /// <param name="triggers">The characters that start a word.</param>
    /// <param name="ranges">The field's atomic ranges, in order of their starts.</param>
    /// <returns>The word's range, the trigger included; <see langword="null"/> for none.</returns>
    public static TextSelection? Find(string text, int caret, IReadOnlyList<char> triggers, List<AtomicRange> ranges)
    {
        if (caret <= 0 || caret > text.Length)
        {
            return null;
        }

        // Back from the caret to the white space or the atomic range before it: the trigger is in that run.
        int start = caret;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1]) && !InRange(ranges, start - 1))
        {
            start--;
        }

        int trigger = -1;
        for (int i = caret - 1; i >= start && trigger < 0; i--)
        {
            if (IsTrigger(triggers, text[i]) && (i == 0 || OpensWord(text[i - 1])) && (i + 1 >= text.Length || !char.IsWhiteSpace(text[i + 1])))
            {
                trigger = i;
            }
        }

        if (trigger < 0)
        {
            return null;
        }

        int end = caret;
        while (end < text.Length && !char.IsWhiteSpace(text[end]) && !InRange(ranges, end))
        {
            end++;
        }

        return new TextSelection(trigger, end);
    }

    // A white space, or an opening bracket (zed's boundaries).
    private static bool OpensWord(char c) => char.IsWhiteSpace(c) || c is '(' or '[' or '{';

    private static bool IsTrigger(IReadOnlyList<char> triggers, char c)
    {
        for (int i = 0; i < triggers.Count; i++)
        {
            if (triggers[i] == c)
            {
                return true;
            }
        }

        return false;
    }

    // Whether a position's character is inside an atomic range.
    private static bool InRange(List<AtomicRange> ranges, int index)
    {
        foreach (AtomicRange range in CollectionsMarshal.AsSpan(ranges))
        {
            if (index < range.Start)
            {
                return false;
            }

            if (index < range.Start + range.Length)
            {
                return true;
            }
        }

        return false;
    }
}
