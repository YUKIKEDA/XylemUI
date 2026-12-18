using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The settings of a Fluent persona (design §13.1, "Persona と在席の印"): the props of Fluent v9's persona.
/// </summary>
public sealed record PersonaOptions
{
    /// <summary>
    /// Gets the name of the person, the first line unless <see cref="PrimaryText"/> is given, and the avatar's name unless
    /// <see cref="Avatar"/> gives one; <see langword="null"/> for none.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the first line; <see langword="null"/> for <see cref="Name"/>.
    /// </summary>
    public string? PrimaryText { get; init; }

    /// <summary>
    /// Gets the second line; <see langword="null"/> for none.
    /// </summary>
    public string? SecondaryText { get; init; }

    /// <summary>
    /// Gets the third line; <see langword="null"/> for none.
    /// </summary>
    public string? TertiaryText { get; init; }

    /// <summary>
    /// Gets the fourth line; <see langword="null"/> for none.
    /// </summary>
    public string? QuaternaryText { get; init; }

    /// <summary>
    /// Gets the settings of the avatar; <see langword="null"/> for the default ones. The persona's size replaces their
    /// <see cref="AvatarOptions.Size"/>; the persona's name and presence are used where they give none, as Fluent's persona gives
    /// its avatar's slot (usePersona.ts lines 43 to 52).
    /// </summary>
    public AvatarOptions? Avatar { get; init; }

    /// <summary>
    /// Gets the presence that the avatar's badge, or the badge in its place, shows and follows; <see langword="null"/> for none.
    /// </summary>
    public IReadOnlySignal<PresenceStatus>? Presence { get; init; }

    /// <summary>
    /// Gets whether the badge shows the out-of-office form of <see cref="Presence"/>, which it follows; <see langword="null"/> for
    /// never.
    /// </summary>
    public IReadOnlySignal<bool>? OutOfOffice { get; init; }

    /// <summary>
    /// Gets a value indicating whether a presence badge alone stands in the avatar's place, as Fluent's <c>presenceOnly</c>;
    /// <see cref="Presence"/> is given then.
    /// </summary>
    public bool PresenceOnly { get; init; }

    /// <summary>
    /// Gets the size.
    /// </summary>
    public PersonaSize Size { get; init; } = PersonaSize.Medium;

    /// <summary>
    /// Gets where the text is beside the avatar or the badge.
    /// </summary>
    public PersonaTextPosition TextPosition { get; init; }

    /// <summary>
    /// Gets how the avatar or the badge and the text beside it line up.
    /// </summary>
    public PersonaTextAlignment TextAlignment { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PersonaOptions";
        }

        var text = RecordText.Begin("PersonaOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
