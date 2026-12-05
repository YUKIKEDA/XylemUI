using System.Text;

namespace XylemUI;

/// <summary>
/// Holds what gives the character a key types in the keyboard layout now, which the primitives read when they compose the text
/// of a key that has no name (design §7, "名前の無いキー"). <c>XylemApp.Run</c> sets the host's <see cref="IPlatformApp.KeyCharacter"/>
/// while its loop runs, and a headless app sets the US layout's characters while it lives; each puts back what it replaced.
/// </summary>
/// <remarks>
/// UI thread only, like <see cref="UiDispatcher.Current"/>: the hosts set and read it on their UI thread, and the source is one for
/// the process. Two apps that overlap must end in the reverse order they started, or the first to end leaves the other's source.
/// </remarks>
internal static class KeyCharacters
{
    private static Func<Key, Rune>? _source;

    /// <summary>
    /// Returns the character <paramref name="key"/> types in the keyboard layout now, without Shift.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The character; the default rune when the key types none, or when no host or headless app set a source.</returns>
    public static Rune Of(Key key) => _source is { } source ? source(key) : default;

    /// <summary>
    /// Sets what gives the characters, and returns what it replaces, which the caller puts back when it ends.
    /// </summary>
    /// <param name="source">The new source; <see langword="null"/> for none.</param>
    /// <returns>The source it replaced; <see langword="null"/> for none.</returns>
    public static Func<Key, Rune>? Use(Func<Key, Rune>? source)
    {
        Func<Key, Rune>? previous = _source;
        _source = source;
        return previous;
    }
}
