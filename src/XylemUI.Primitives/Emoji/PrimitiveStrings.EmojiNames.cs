namespace XylemUI.Primitives;

/// <content>
/// The names of the emoji (design §13.1, "絵文字の選択"). XylemUI.Primitives.Translations overrides it in each locale's class.
/// </content>
public partial class PrimitiveStrings
{
    /// <summary>
    /// Gets the names and the search words of the emoji in the strings' locale; English when it has none.
    /// </summary>
    internal virtual EmojiNames EmojiNames => EmojiNamesEn.Instance;
}
