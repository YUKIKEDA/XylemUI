using System.Numerics;

namespace XylemUI;

/// <summary>
/// A filled or stroked path, read from a <see cref="DisplayList"/> (design §5.0, "How a path is drawn"). The spans are valid until the
/// list is written again.
/// </summary>
internal readonly ref struct PathCommand
{
    private readonly ref readonly PathRecord _record;

    /// <summary>
    /// Initializes a new instance of the <see cref="PathCommand"/> struct.
    /// </summary>
    /// <param name="record">The list's record of the path.</param>
    /// <param name="index">The record's index in the list.</param>
    /// <param name="scale">How many physical pixels one logical pixel of the path is.</param>
    /// <param name="color">The color, when the record has no gradient.</param>
    /// <param name="verbs">The path's commands.</param>
    /// <param name="points">The points of the commands.</param>
    internal PathCommand(
        ref readonly PathRecord record,
        int index,
        float scale,
        Color color,
        ReadOnlySpan<PathVerb> verbs,
        ReadOnlySpan<Vector2> points
    )
    {
        _record = ref record;
        Index = index;
        Scale = scale;
        Color = color;
        Verbs = verbs;
        Points = points;
    }

    /// <summary>Gets the path's record.</summary>
    internal ref readonly PathRecord Record => ref _record;

    /// <summary>Gets the record's index in the list.</summary>
    internal int Index { get; }

    /// <summary>Gets how many physical pixels one logical pixel of the path is, before the state's transform.</summary>
    internal float Scale { get; }

    /// <summary>Gets the color, when the record has no gradient.</summary>
    internal Color Color { get; }

    /// <summary>Gets the path's commands, as they were when the command was written.</summary>
    internal ReadOnlySpan<PathVerb> Verbs { get; }

    /// <summary>Gets the points of the commands.</summary>
    internal ReadOnlySpan<Vector2> Points { get; }
}
