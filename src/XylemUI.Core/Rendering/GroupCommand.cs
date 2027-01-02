using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The start of an opacity group, read from a <see cref="DisplayList"/> (design §5.0, "The API of layers, clips, transforms, and
/// DrawingContext"). The commands up to the matching <see cref="CommandTag.Pop"/> are its children.
/// </summary>
/// <param name="X">The left edge of the bounds of the group's children, in physical pixels, each cut to its clips.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="Alpha">The group's opacity, more than 0 and less than 1; 1 for a clip's layer, but for a node's clip to
/// a path, which takes the node's.</param>
/// <param name="Layer">
/// Whether the children are drawn into a layer and the layer is blended with <paramref name="Alpha"/>, because they overlap or
/// hold text, or the group is a clip's layer; otherwise each child's color takes the alpha.
/// </param>
/// <param name="Clip">
/// Whether the group is a clip's layer (row R4d): a rounded clip past <see cref="DisplayList.MaxRoundedClips"/> starts one, whose
/// children are drawn with that clip and the ones after it, and which is composited with the clips around it.
/// </param>
public readonly record struct GroupCommand(float X, float Y, float Width, float Height, float Alpha, bool Layer, bool Clip = false)
{
    /// <summary>
    /// Gets the path the layer is cut to when it is composited, as an index into <see cref="DisplayList.Paths"/>, or -1 for none: a clip to
    /// a path (row R5), whose children are drawn whole and cut once.
    /// </summary>
    internal int Path { get; init; } = -1;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "GroupCommand";
        }

        var text = RecordText.Begin("GroupCommand");
        return RecordText.End(text, PrintMembers(text));
    }
}
