using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The part of a text that an edit replaced: from <see cref="Start"/> to <see cref="BeforeEnd"/> in the text before it, and from
/// <see cref="Start"/> to <see cref="AfterEnd"/> in the text after it. The rest is the same in both.
/// </summary>
/// <param name="Start">Where the part starts in both texts.</param>
/// <param name="BeforeEnd">Where it ends in the text before the edit.</param>
/// <param name="AfterEnd">Where it ends in the text after the edit.</param>
internal readonly record struct EditSpan(int Start, int BeforeEnd, int AfterEnd)
{
    /// <summary>
    /// Gets the change of the text's length.
    /// </summary>
    public int Delta => AfterEnd - BeforeEnd;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "EditSpan";
        }

        var text = RecordText.Begin("EditSpan");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns the part two texts differ in, as the longest common start and end that the limits let stand: the limits anchor the
    /// part where the edit was, since the same text can be told apart in more than one way ("ab" to "abb" is an insertion at 1 or at
    /// 2). Neither end of the part is inside a surrogate pair: two emoji that share one half differ as a whole.
    /// </summary>
    /// <param name="before">The text before the edit.</param>
    /// <param name="after">The text after it.</param>
    /// <param name="maxPrefix">The longest common start to take.</param>
    /// <param name="maxSuffix">The longest common end to take.</param>
    /// <returns>The part.</returns>
    public static EditSpan Of(string before, string after, int maxPrefix, int maxSuffix)
    {
        int shorter = Math.Min(before.Length, after.Length);
        int limit = Math.Clamp(maxPrefix, 0, shorter);
        int prefix = before.AsSpan(0, limit).CommonPrefixLength(after.AsSpan(0, limit));
        if (prefix > 0 && char.IsHighSurrogate(before[prefix - 1]) && (LowAt(before, prefix) || LowAt(after, prefix)))
        {
            prefix--;
        }

        int suffixLimit = Math.Clamp(maxSuffix, 0, shorter - prefix);
        int suffix = 0;
        while (suffix < suffixLimit && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
        {
            suffix++;
        }

        if (
            suffix > 0
            && char.IsLowSurrogate(before[^suffix])
            && (HighAt(before, before.Length - suffix - 1) || HighAt(after, after.Length - suffix - 1))
        )
        {
            suffix--;
        }

        return new EditSpan(prefix, before.Length - suffix, after.Length - suffix);

        static bool LowAt(string text, int index) => index < text.Length && char.IsLowSurrogate(text[index]);

        static bool HighAt(string text, int index) => index >= 0 && char.IsHighSurrogate(text[index]);
    }

    /// <summary>
    /// Returns the part two values of a field differ in, anchored at the selections: the common start ends no later than either
    /// selection's start, and the common end starts no earlier than either selection's end. A formatter that sees only the two values
    /// finds the edit this way.
    /// </summary>
    /// <param name="before">The value before the edit.</param>
    /// <param name="after">The value after it.</param>
    /// <returns>The part.</returns>
    public static EditSpan Of(in TextEdit before, in TextEdit after) =>
        Of(
            before.Text,
            after.Text,
            Math.Min(before.Selection.Start, after.Selection.Start),
            Math.Min(before.Text.Length - before.Selection.End, after.Text.Length - after.Selection.End)
        );

    /// <summary>
    /// Returns where a position of the text after the edit goes when the part's new text becomes <paramref name="kept"/> characters
    /// long: a position before the part stays, one after it moves by the difference, and one inside it is clamped to the new part.
    /// </summary>
    /// <param name="position">The position in the text after the edit.</param>
    /// <param name="kept">The new length of the part in the text after the edit.</param>
    /// <returns>The position in the changed text.</returns>
    public int Shorten(int position, int kept)
    {
        int end = Start + kept;
        return position <= Start ? position
            : position >= AfterEnd ? position - (AfterEnd - end)
            : Math.Min(position, end);
    }
}
