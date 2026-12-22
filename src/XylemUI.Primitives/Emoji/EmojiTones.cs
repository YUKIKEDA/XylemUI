namespace XylemUI.Primitives;

/// <summary>
/// Where the skin tone of an emoji goes in its sequence, as tools/EmojiTableGen writes it (design §13.1, "絵文字の選択").
/// </summary>
internal enum EmojiTones
{
    /// <summary>The emoji takes no skin tone.</summary>
    None = 0,

    /// <summary>After the first scalar, in the place of the variation selector there.</summary>
    AfterFirst = 1,

    /// <summary>After the first scalar and at the end: two people.</summary>
    AfterFirstAndAtEnd = 2,
}
