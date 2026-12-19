using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The settings of a Fluent avatar group (design §13.1, "重ねたアバター"): the <c>layout</c> and <c>size</c> of Fluent v9's avatar
/// group and the <c>maxInlineItems</c> of its <c>partitionAvatarGroupItems</c>.
/// </summary>
public sealed record AvatarGroupOptions
{
    /// <summary>
    /// Gets how the people are laid out.
    /// </summary>
    public AvatarGroupLayout Layout { get; init; }

    /// <summary>
    /// Gets the size of every avatar of the group and of its "+N" button, one of Fluent's 14 sizes: 16, 20, 24, 28, 32, 36, 40,
    /// 48, 56, 64, 72, 96, 120, and 128.
    /// </summary>
    public int Size { get; init; } = 32;

    /// <summary>
    /// Gets how many people the spread and the stack show at most, the "+N" button counting as one, from 1: with more people, the
    /// last ones are shown, one fewer than this, and the first ones go into the list the button opens. The pie always shows the
    /// first three.
    /// </summary>
    public int MaxInline { get; init; } = 5;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AvatarGroupOptions";
        }

        var text = RecordText.Begin("AvatarGroupOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
