using System.Numerics;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// The shadows of a text (design §4.8, "文字の影", row T14), written as a collection: <c>[new(Colors.Blue, Vector2.Zero, 8)]</c>. The first
/// is drawn on top of the others, as in CSS, and all of them behind the text. An app makes one and uses it again, so that a write
/// allocates nothing. Two with the same shadows in the same order are equal.
/// </summary>
/// <remarks>
/// Each character is blurred on its own, once for each shadow, so where the shadows of two characters overlap they are a little lighter
/// than those of the text blurred as a whole. The GPU fills the box of every character, grown on each side by one and a half times the
/// blur radius: a large blur on a long text is heavy. While the window is in high contrast
/// (<see cref="SystemAppearance.HighContrast"/>) no shadow is drawn, and selected text has none.
/// </remarks>
[CollectionBuilder(typeof(TextShadows), nameof(Create))]
public sealed class TextShadows : IEquatable<TextShadows>
{
    private readonly TextShadow[] _shadows;

    private TextShadows(TextShadow[] shadows) => _shadows = shadows;

    /// <summary>
    /// Gets the empty list: text with no shadow, whatever the shadows around it.
    /// </summary>
    public static TextShadows None { get; } = new([]);

    /// <summary>
    /// Gets the number of shadows.
    /// </summary>
    public int Count => _shadows.Length;

    /// <summary>
    /// Gets the shadow at an index; the one at 0 is drawn on top.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <returns>The shadow.</returns>
    public TextShadow this[int index] => _shadows[index];

    /// <summary>
    /// Makes the shadows from a list; a collection expression calls it.
    /// </summary>
    /// <param name="shadows">The shadows, the one drawn on top first.</param>
    /// <returns>The shadows, or <see cref="None"/> for an empty list.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A shadow's blur radius is negative or not finite, or its offset is not finite.
    /// </exception>
    public static TextShadows Create(ReadOnlySpan<TextShadow> shadows)
    {
        foreach (TextShadow shadow in shadows)
        {
            if (!(shadow.BlurRadius >= 0) || !float.IsFinite(shadow.BlurRadius))
            {
                throw new ArgumentOutOfRangeException(nameof(shadows), shadow.BlurRadius, "The blur radius is not a number at or above 0.");
            }

            if (!float.IsFinite(shadow.Offset.X) || !float.IsFinite(shadow.Offset.Y))
            {
                throw new ArgumentOutOfRangeException(nameof(shadows), shadow.Offset, "The offset is not finite.");
            }
        }

        return shadows.IsEmpty ? None : new TextShadows(shadows.ToArray());
    }

    /// <summary>
    /// Returns an enumerator over the shadows, the one drawn on top first.
    /// </summary>
    /// <returns>The enumerator.</returns>
    public ReadOnlySpan<TextShadow>.Enumerator GetEnumerator() => new ReadOnlySpan<TextShadow>(_shadows).GetEnumerator();

    /// <inheritdoc/>
    public bool Equals(TextShadows? other) => ReferenceEquals(this, other) || (other is not null && _shadows.AsSpan().SequenceEqual(other._shadows));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as TextShadows);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (TextShadow shadow in _shadows)
        {
            hash.Add(shadow);
        }

        return hash.ToHashCode();
    }

    /// <summary>
    /// Makes a list for <see cref="Mix"/> to write, never given to an app: it changes.
    /// </summary>
    /// <param name="count">The number of shadows.</param>
    /// <returns>The list.</returns>
    internal static TextShadows Room(int count) => new(new TextShadow[count]);

    /// <summary>
    /// Writes the shadows part of the way from one list to another into this one, a <see cref="Room"/> as long as the longer. The lists
    /// are paired in order; a shadow with none to pair with fades in its place, at its own offset and blur (question 14 of Issue #1799).
    /// </summary>
    /// <param name="from">The list to start from.</param>
    /// <param name="to">The list to end at.</param>
    /// <param name="t">How far, 0 to 1; a curve may go past either.</param>
    internal void Mix(TextShadows from, TextShadows to, float t)
    {
        for (int i = 0; i < _shadows.Length; i++)
        {
            TextShadow a = i < from.Count ? from[i] : Faded(to[i]);
            TextShadow b = i < to.Count ? to[i] : Faded(from[i]);
            _shadows[i] = new TextShadow(
                NodeTransitions.Lerp(a.Color, b.Color, t),
                Vector2.Lerp(a.Offset, b.Offset, t),
                MathF.Max(0, a.BlurRadius + ((b.BlurRadius - a.BlurRadius) * t))
            );
        }
    }

    private static TextShadow Faded(TextShadow shadow) => shadow with { Color = shadow.Color with { A = 0 } };

    /// <summary>
    /// Returns whether two are equal, or both <see langword="null"/>.
    /// </summary>
    /// <param name="a">The one.</param>
    /// <param name="b">The other.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    internal static bool Same(TextShadows? a, TextShadows? b) => ReferenceEquals(a, b) || (a is not null && a.Equals(b));
}
