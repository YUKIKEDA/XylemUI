namespace XylemUI.Tools.EmojiTableGen;

/// <summary>
/// An emoji of the list: its fully qualified sequence, its group, and where a skin tone goes in it.
/// </summary>
/// <param name="Text">The sequence, without a skin tone.</param>
/// <param name="Group">The index of its group.</param>
/// <param name="Tones">Where a skin tone goes, one of the constants of <see cref="EmojiList"/>.</param>
internal sealed record Emoji(string Text, int Group, int Tones);
