using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The settings of a Fluent avatar (design §13.1, "Avatar"): the props of Fluent v9's avatar.
/// </summary>
public sealed record AvatarOptions
{
    /// <summary>
    /// Gets the name of the person or the thing the avatar stands for, which gives the initials, the color of
    /// <see cref="AvatarColor.Colorful"/>, and the name assistive technology reads; <see langword="null"/> for none.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the initials shown, as they are; <see langword="null"/> for the ones made from <see cref="Name"/> as Fluent's
    /// <c>getInitials</c> makes them (design §13.1, "頭文字"). An empty text shows the person icon.
    /// </summary>
    public string? Initials { get; init; }

    /// <summary>
    /// Gets the image shown, covering the avatar; while it is read and when it cannot be read, the initials or the person icon show
    /// in its place. <see langword="null"/> for none.
    /// </summary>
    public ImageSource? Image { get; init; }

    /// <summary>
    /// Gets the width and the height, one of Fluent's 14 sizes: 16, 20, 24, 28, 32, 36, 40, 48, 56, 64, 72, 96, 120, and 128;
    /// <see langword="null"/> for not given: 32 alone, the persona's size's in <see cref="Fluent.Persona"/>. A size given here wins
    /// over the persona's, as Fluent's avatar props win over the default props its persona gives (usePersona.ts lines 43 to 52). In
    /// <see cref="Fluent.AvatarGroup"/> it is not given: the group's size is every person's.
    /// </summary>
    public int? Size { get; init; }

    /// <summary>
    /// Gets the shape; in <see cref="Fluent.AvatarGroup"/>, always <see cref="AvatarShape.Circular"/>.
    /// </summary>
    public AvatarShape Shape { get; init; }

    /// <summary>
    /// Gets the color of the initials or the icon and of the face behind them; <see langword="null"/> for not given:
    /// <see cref="AvatarColor.Neutral"/> alone, <see cref="AvatarColor.Colorful"/> in <see cref="Fluent.AvatarGroup"/>, as Fluent's
    /// group items default to colorful (useAvatarGroupItem.ts line 42).
    /// </summary>
    public AvatarColor? Color { get; init; }

    /// <summary>
    /// Gets the text <see cref="AvatarColor.Colorful"/> chooses its color from in place of <see cref="Name"/>, such as an ID that
    /// stays when a name is not known; <see langword="null"/> for the name.
    /// </summary>
    public string? IdForColor { get; init; }

    /// <summary>
    /// Gets whether the person is active, which the avatar follows, moving between the looks as Fluent's transitions do;
    /// <see langword="null"/> for <see cref="AvatarActivity.Unset"/> always.
    /// </summary>
    public IReadOnlySignal<AvatarActivity>? Activity { get; init; }

    /// <summary>
    /// Gets the look of <see cref="AvatarActivity.Active"/>.
    /// </summary>
    public AvatarActiveAppearance ActiveAppearance { get; init; }

    /// <summary>
    /// Gets the presence that a badge at the avatar's bottom right corner shows and follows, with a gap cut out of the avatar around
    /// it; <see langword="null"/> for no badge.
    /// </summary>
    public IReadOnlySignal<PresenceStatus>? Presence { get; init; }

    /// <summary>
    /// Gets whether the badge shows the out-of-office form of <see cref="Presence"/>, which it follows; <see langword="null"/> for
    /// never.
    /// </summary>
    public IReadOnlySignal<bool>? OutOfOffice { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AvatarOptions";
        }

        var text = RecordText.Begin("AvatarOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
