namespace XylemUI.Tools.EmojiTableGen;

/// <summary>
/// What CLDR says of an emoji in a locale: its name, and the words it is found by, the name not among them.
/// </summary>
/// <param name="Name">The name (the annotation of the type tts).</param>
/// <param name="Words">The other annotations, in the file's order.</param>
internal sealed record Annotation(string Name, IReadOnlyList<string> Words)
{
    /// <summary>
    /// Returns a value indicating whether another annotation says the same.
    /// </summary>
    /// <param name="other">The other annotation.</param>
    /// <returns><see langword="true"/> when the names and the words are the same.</returns>
    public bool Same(Annotation other) => Name == other.Name && Words.SequenceEqual(other.Words, StringComparer.Ordinal);
}
