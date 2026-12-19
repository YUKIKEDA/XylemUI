namespace XylemUI.Theme.Fluent;

// The Fluent persona (design §13.1, "Persona と在席の印"): Fluent v9's react-persona (Persona.types.ts, usePersona.ts,
// renderPersona.tsx, usePersonaStyles.styles.ts) at microsoft/fluentui 1f59fc2.
public static partial class Fluent
{
    /// <summary>
    /// Makes a persona drawn as Fluent v9's (design §13.1, "Persona と在席の印"): an avatar (<see cref="Avatar"/>), or a presence badge
    /// alone (<see cref="PresenceBadge"/>), with up to four lines of text after it, before it, or below it. The first line is in
    /// <see cref="FluentTypography.Body1"/> and <c>colorNeutralForeground1</c>, the others in <see cref="FluentTypography.Caption1"/>
    /// and <c>colorNeutralForeground2</c>, the second moved up by 2; the size sets the badge's size, the avatar's when its settings
    /// give none, the room between it and the text, and at the larger sizes the text's. The persona adds no role: assistive technology reads the avatar or the
    /// badge as an image and the lines as text.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The persona.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An enum's value of the options or of the avatar's settings is not a value of
    /// its enum.</exception>
    /// <exception cref="ArgumentException"><see cref="PersonaOptions.PresenceOnly"/> is set with no
    /// <see cref="PersonaOptions.Presence"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme or no locale is provided here; or no window's root function is running,
    /// or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Persona(PersonaOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        CheckPersona(options);
        PersonaSize size = options.Size;
        PersonaTextPosition position = options.TextPosition;
        bool presenceOnly = options.PresenceOnly;
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();

        // The coin (usePersona.ts lines 43 to 61): the avatar of the persona's size with the name and the presence, or the badge.
        Element coin;
        if (presenceOnly)
        {
            coin = PresenceBadge(options.Presence!, new PresenceBadgeOptions { Size = PersonaBadgeSize(size), OutOfOffice = options.OutOfOffice });
        }
        else
        {
            AvatarOptions avatar = options.Avatar ?? new AvatarOptions();
            coin = Avatar(
                avatar with
                {
                    Name = avatar.Name ?? options.Name,
                    Size = avatar.Size ?? PersonaAvatarSize(size),
                    Presence = avatar.Presence ?? options.Presence,
                    OutOfOffice = avatar.Presence is null ? options.OutOfOffice : avatar.OutOfOffice,
                }
            );
        }

        string?[] lines = [options.PrimaryText ?? options.Name, options.SecondaryText, options.TertiaryText, options.QuaternaryText];
        int count = 0;
        foreach (string? line in lines)
        {
            count += line is null ? 0 : 1;
        }

        var texts = new List<Element>(count);
        var kinds = new List<int>(count);
        Element? primary = null;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i] is { } line)
            {
                Element text = Elements.Text(line);
                primary ??= i == 0 ? text : null;
                texts.Add(text);
                kinds.Add(i);
            }
        }

        // A badge alone at the start, below the extra large size, is centered on the first line, and the other lines start under it
        // (usePersonaStyles.styles.ts lines 66 to 75 and 129, and 232 to 237).
        bool alignToPrimary =
            presenceOnly
            && options.TextAlignment == PersonaTextAlignment.Start
            && size < PersonaSize.ExtraLarge
            && position != PersonaTextPosition.Below
            && primary is not null;
        Element lead = alignToPrimary ? Elements.Row(coin).AlignItems(AlignItems.Center) : coin;
        Element column = Elements.Column([.. texts]);

        // The grid of Fluent's root (lines 20 to 49) as flex: the coin and the column of lines side by side, the lines ending at the
        // same place before the coin, or all centered below it; at the start or centered on each other.
        Element root = position switch
        {
            PersonaTextPosition.Before => Elements.Row(column.AlignItems(AlignItems.FlexEnd), lead),
            PersonaTextPosition.Below => Elements.Column(lead, column.AlignItems(AlignItems.Center)).AlignItems(AlignItems.Center),
            _ => Elements.Row(lead, column),
        };
        if (position != PersonaTextPosition.Below)
        {
            _ = root.AlignItems(options.TextAlignment == PersonaTextAlignment.Center ? AlignItems.Center : AlignItems.FlexStart);
        }

        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentSpacing spacing = current.Spacing;
            FluentTypography type = current.Typography;
            FluentColors c = current.Colors;

            // The room between the coin and the text (lines 87 to 121).
            float room = size switch
            {
                PersonaSize.ExtraSmall => spacing.SpacingHorizontalSNudge,
                PersonaSize.Small => presenceOnly ? spacing.SpacingHorizontalSNudge : spacing.SpacingHorizontalS,
                PersonaSize.Medium => spacing.SpacingHorizontalS,
                PersonaSize.Large or PersonaSize.ExtraLarge => spacing.SpacingHorizontalMNudge,
                _ => spacing.SpacingHorizontalM,
            };
            _ = position switch
            {
                PersonaTextPosition.Before => lead.Margin(room, 0, 0, 0),
                PersonaTextPosition.Below => lead.Margin(0, 0, 0, room),
                _ => lead.Margin(0, 0, room, 0),
            };

            // The text's styles (lines 219 to 289).
            FluentTextStyle first =
                presenceOnly && size == PersonaSize.ExtraSmall && count <= 1 ? type.Caption1
                : size >= PersonaSize.ExtraLarge ? type.Subtitle2
                : type.Body1;
            FluentTextStyle other = !presenceOnly && size == PersonaSize.Huge ? type.Body1 : type.Caption1;
            for (int i = 0; i < texts.Count; i++)
            {
                bool isPrimary = kinds[i] == 0;
                FluentTextStyle style = isPrimary ? first : other;
                _ = texts[i]
                    .FontSize(style.FontSize)
                    .LineHeight(style.LineHeight)
                    .FontWeight(style.Weight)
                    .Foreground(isPrimary ? c.ColorNeutralForeground1 : c.ColorNeutralForeground2);

                // The second line is moved up by 2 (lines 77 to 79 and 191).
                if (kinds[i] == 1)
                {
                    _ = texts[i].Margin(0, -2, 0, 0);
                }
            }

            if (alignToPrimary)
            {
                _ = lead.Height(first.LineHeight);
            }
        });
        return root;
    }

    // The avatar's size of each size (usePersona.ts lines 122 to 129).
    private static int PersonaAvatarSize(PersonaSize size) =>
        size switch
        {
            PersonaSize.ExtraSmall => 20,
            PersonaSize.Small => 28,
            PersonaSize.Large => 36,
            PersonaSize.ExtraLarge => 40,
            PersonaSize.Huge => 56,
            _ => 32,
        };

    // The badge's size of each size (lines 113 to 120).
    private static PresenceBadgeSize PersonaBadgeSize(PersonaSize size) =>
        size switch
        {
            PersonaSize.ExtraSmall => PresenceBadgeSize.Tiny,
            PersonaSize.Small => PresenceBadgeSize.ExtraSmall,
            PersonaSize.Large => PresenceBadgeSize.Medium,
            PersonaSize.ExtraLarge or PersonaSize.Huge => PresenceBadgeSize.Large,
            _ => PresenceBadgeSize.Small,
        };

    private static void CheckPersona(PersonaOptions options)
    {
        if (options.Size is < PersonaSize.ExtraSmall or > PersonaSize.Huge)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Size, "The size is not a value of PersonaSize.");
        }

        if (options.TextPosition is < PersonaTextPosition.After or > PersonaTextPosition.Below)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.TextPosition, "The text position is not a value of PersonaTextPosition.");
        }

        if (options.TextAlignment is < PersonaTextAlignment.Start or > PersonaTextAlignment.Center)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.TextAlignment,
                "The text alignment is not a value of PersonaTextAlignment."
            );
        }

        if (options.PresenceOnly && options.Presence is null)
        {
            throw new ArgumentException("A persona that shows the presence alone is given a presence.", nameof(options));
        }
    }
}
