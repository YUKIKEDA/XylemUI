using System.Numerics;
using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent avatar and presence badge (design §13.1, "Avatar", "Persona と在席の印"): Fluent v9's react-avatar (Avatar.types.ts,
// useAvatar.tsx, useAvatarStyles.styles.ts) and react-badge's PresenceBadge (usePresenceBadge.tsx, usePresenceBadgeStyles.styles.ts)
// at microsoft/fluentui 1f59fc2.
public static partial class Fluent
{
    // The opacity and the scale of an inactive avatar (useAvatarStyles.styles.ts lines 169 to 171).
    private const float InactiveOpacity = 0.8f;
    private const float InactiveScale = 0.875f;

    /// <summary>
    /// Makes an avatar drawn as Fluent v9's (design §13.1, "Avatar"): a circle or a rounded square of the size, with the image
    /// covering it, or the initials (Fluent's <c>getInitials</c> of the name, one letter at the size 16, swapped where the window's
    /// locale writes right to left) or the person icon on the color's face, the initials also while the image is read and when it
    /// cannot be read. With a presence, a badge sits at the bottom right corner and a gap is cut out of the avatar around it, which
    /// shows what is behind. Active, it has a ring or a shadow; inactive, it shrinks to 0.875 and takes the opacity 0.8; it moves
    /// between the looks along Fluent's durations and curves, at once where the OS asks for less motion. To assistive technology it
    /// is one image, named by the name (else the initials), then the presence, then the activity; its parts are left out.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The avatar.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not one of Fluent's 14, or an enum's value of the options is not a
    /// value of its enum.</exception>
    /// <exception cref="InvalidOperationException">No theme or no locale is provided here; or no window's root function is running,
    /// or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Avatar(AvatarOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        CheckAvatar(options);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        IReadOnlySignal<Locale> locale = Localization.Locale.Use();
        int size = options.Size ?? 32;

        // The initials (useAvatar.tsx lines 37 to 47 and 108 to 121): the app's as they are, else the name's; with none, the icon
        // (lines 123 to 133). Whether there are any does not change with the direction, which only swaps them.
        string? given = options.Initials;
        bool hasInitials = given is not null ? given.Length > 0 : AvatarInitials.Of(options.Name, false).Length > 0;
        Computed<string> initials = Computed.Create(() =>
            given ?? AvatarInitials.Of(options.Name, Localization.DirectionOf(locale.Get()) == Direction.Rtl, firstInitialOnly: size <= 16)
        );
        Func<Element> fallback = hasInitials ? () => Elements.Text(initials.Get) : () => Primitive.Icon(AvatarIcon(size), AvatarIconSize(size));

        // The initials or the icon fill the face inside a transparent stroke that high contrast draws (lines 72 to 89); the image
        // fills it to the edge (lines 60 to 70), and while it is read or when it cannot be, the initials or the icon show in its place.
        Element Slot()
        {
            Element slot = Elements.Row(fallback()).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center);
            _ = Effect.Create(() =>
            {
                FluentTheme current = theme.Get();
                _ = slot.Border(current.Sizes.StrokeWidths.StrokeWidthThin, current.Colors.ColorTransparentStroke)
                    .CornerRadius(AvatarRadius(size, options.Shape, current.Radii));
            });
            return slot;
        }

        // The face: the color behind the initials, the icon, or the image, clipped to the shape (lines 60 to 89).
        Element face;
        if (options.Image is { } source)
        {
            Func<Element> part = () => Slot().Absolute(0, 0, 0, 0);
            Element image = Elements
                .Image(
                    source,
                    new ImageOptions
                    {
                        Fit = ImageFit.Cover,
                        Loading = part,
                        Error = part,
                    }
                )
                .Absolute(0, 0, 0, 0);
            face = Elements.Box(image);
        }
        else
        {
            face = Slot();
        }

        _ = face.Width(size).Height(size).Overflow(Overflow.Clip, Overflow.Clip).Accessible(new AccessibilityInfo { Excluded = true });

        // The ring is the root's ::before and the shadow its ::after (lines 36 to 57): behind the face, 2 ring widths out from it.
        IReadOnlySignal<AvatarActivity>? activity = options.Activity;
        AvatarActiveAppearance appearance = options.ActiveAppearance;
        bool ringed = activity is not null && appearance is AvatarActiveAppearance.Ring or AvatarActiveAppearance.RingShadow;
        bool shadowed = activity is not null && appearance is AvatarActiveAppearance.Shadow or AvatarActiveAppearance.RingShadow;
        float ringWidth = RingWidth(size, theme.Get());
        float outset = ringed ? 2 * ringWidth : 0;
        Element? ring = ringed ? Elements.Box().Absolute(-outset, -outset, -outset, -outset) : null;
        Element? keyShadow = shadowed ? Elements.Box().Absolute(0, 0, 0, 0) : null;
        Element? shadow = keyShadow is { } key ? Elements.Box(key).Absolute(-outset, -outset, -outset, -outset) : null;

        // The badge's gap is cut out of the face and the ring (lines 91 to 110 and 139 to 141), not of the badge: they go in a box of
        // their own with the cut.
        Element? body = null;
        Element root;
        PresenceBadgeSize badgeSize = AvatarBadgeSize(size);
        Element[] layers = Layers(shadow, ring, face);
        if (options.Presence is { } presence)
        {
            Element mark = PresenceBadgeOf(theme, presence, options.OutOfOffice, badgeSize)
                .Absolute(right: 0, bottom: 0)
                .Accessible(new AccessibilityInfo { Excluded = true });
            Element cut = Elements.Column(layers).Width(size).Height(size);
            root = Elements.Column(cut, mark);
            body = cut;
        }
        else
        {
            root = Elements.Column(layers);
        }

        _ = root.Width(size).Height(size);

        // To assistive technology (useAvatar.tsx lines 80 to 88 and 142 to 170): an image named by the name, else the initials,
        // then the badge's text and the activity's.
        IReadOnlySignal<bool>? outOfOffice = options.OutOfOffice;
        _ = root.Accessible(
            Computed.Create(() =>
            {
                PrimitiveStrings text = strings.Get();
                string name = options.Name ?? initials.Get();
                if (options.Presence is { } status)
                {
                    name = Join(name, PresenceText(text, status.Get(), outOfOffice?.Get() ?? false));
                }

                if (activity is not null)
                {
                    name = Join(
                        name,
                        activity.Get() switch
                        {
                            AvatarActivity.Active => text.AvatarActiveLabel,
                            AvatarActivity.Inactive => text.AvatarInactiveLabel,
                            _ => string.Empty,
                        }
                    );
                }

                return new AccessibilityInfo { Role = SemanticsRole.Image, Name = name };
            })
        );

        _ = Effect.Create(() =>
        {
            FluentTheme current = theme.Get();
            FluentColors c = current.Colors;
            float radius = AvatarRadius(size, options.Shape, current.Radii);
            (Color background, Color foreground, Color ringColor) = AvatarColors(c, ColorOf(options));
            FluentTextStyle text = AvatarText(size, current.Typography);
            _ = face.Background(background)
                .Foreground(foreground)
                .CornerRadius(radius)
                .FontSize(text.FontSize)
                .LineHeight(text.FontSize)
                .FontWeight(current.Typography.Body1Strong.Weight);
            float ringRadius = options.Shape == AvatarShape.Circular ? (size / 2f) + outset : radius;
            float width = RingWidth(size, current);
            if (ring is { } circle)
            {
                _ = circle.Border(width, ringColor).CornerRadius(ringRadius);
            }

            if (shadow is { } ambient && keyShadow is { } below)
            {
                FluentShadow cast = AvatarShadow(size, current.Shadows);
                _ = ambient.CornerRadius(ringRadius).Shadow(cast.Ambient);
                _ = below.CornerRadius(ringRadius).Shadow(cast.Key);
            }

            if (body is { } cutOut)
            {
                // The cut: a circle about the badge's center, the badge's radius and the gap wider (lines 201 to 224).
                float r = BadgeDiameter(badgeSize) / 2;
                float cut =
                    r
                    + (
                        badgeSize >= PresenceBadgeSize.Large
                            ? current.Sizes.StrokeWidths.StrokeWidthThick
                            : current.Sizes.StrokeWidths.StrokeWidthThin
                    );
                float center = size - r;
                _ = cutOut.ClipOut(center - cut, center - cut, 2 * cut, 2 * cut, new CornerRadii(cut));
            }
        });

        if (activity is not null)
        {
            Follow(root, ring, shadow, activity, size, outset);
        }

        return root;
    }

    /// <summary>
    /// Makes a presence badge drawn as Fluent v9's (design §13.1, "Persona と在席の印"): the presence's glyph of Fluent's icons in its
    /// color, on a circle of <c>colorNeutralBackground1</c> 1 inside it, following the presence. To assistive technology it is an
    /// image named by the presence, and "out of office" after another presence that is out of office.
    /// </summary>
    /// <param name="status">The presence, which the badge follows.</param>
    /// <param name="options">The settings; <see langword="null"/> for the default ones.</param>
    /// <returns>The badge.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="status"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not a value of <see cref="PresenceBadgeSize"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element PresenceBadge(IReadOnlySignal<PresenceStatus> status, PresenceBadgeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(status);
        PresenceBadgeOptions settings = options ?? new PresenceBadgeOptions();
        CheckBadgeSize(settings.Size, nameof(options));
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        IReadOnlySignal<bool>? outOfOffice = settings.OutOfOffice;
        Element badge = PresenceBadgeOf(theme, status, outOfOffice, settings.Size);

        // usePresenceBadge.tsx lines 97 to 107: role img, named by the status and "out of office" after another status.
        return badge.Accessible(
            Computed.Create(() =>
                new AccessibilityInfo { Role = SemanticsRole.Image, Name = PresenceText(strings.Get(), status.Get(), outOfOffice?.Get() ?? false) }
            )
        );
    }

    /// <summary>
    /// Returns the size of the badge of an avatar of a size (<c>useAvatar.tsx</c> lines 184 to 198).
    /// </summary>
    /// <param name="size">The avatar's size.</param>
    /// <returns>The badge's size.</returns>
    internal static PresenceBadgeSize AvatarBadgeSize(int size) =>
        size switch
        {
            >= 96 => PresenceBadgeSize.ExtraLarge,
            >= 64 => PresenceBadgeSize.Large,
            >= 56 => PresenceBadgeSize.Medium,
            >= 40 => PresenceBadgeSize.Small,
            >= 28 => PresenceBadgeSize.ExtraSmall,
            _ => PresenceBadgeSize.Tiny,
        };

    /// <summary>
    /// Returns the width across a badge of a size (react-badge's <c>useBadgeStyles.styles.ts</c> lines 53 to 68 and the glyphs' sizes,
    /// with <c>usePresenceBadgeStyles.styles.ts</c> lines 79 to 103).
    /// </summary>
    /// <param name="size">The size.</param>
    /// <returns>The width.</returns>
    internal static float BadgeDiameter(PresenceBadgeSize size) =>
        size switch
        {
            PresenceBadgeSize.Tiny => 6,
            PresenceBadgeSize.ExtraSmall => 10,
            PresenceBadgeSize.Small => 12,
            PresenceBadgeSize.Large => 20,
            PresenceBadgeSize.ExtraLarge => 28,
            _ => 16,
        };

    /// <summary>
    /// Returns the glyph of a presence at a badge's size (<c>usePresenceBadge.tsx</c> lines 25 to 44, and <c>presenceIcons.ts</c>:
    /// the 10 glyph for the tiny and extra small sizes, 12 small, 16 medium, 20 large and extra large).
    /// </summary>
    /// <param name="status">The presence.</param>
    /// <param name="outOfOffice">Whether the person is out of office.</param>
    /// <param name="size">The badge's size.</param>
    /// <returns>The glyph.</returns>
    internal static IconGlyph PresenceGlyph(PresenceStatus status, bool outOfOffice, PresenceBadgeSize size)
    {
        int drawn = size switch
        {
            PresenceBadgeSize.Tiny or PresenceBadgeSize.ExtraSmall => 10,
            PresenceBadgeSize.Small => 12,
            PresenceBadgeSize.Medium => 16,
            _ => 20,
        };
        PresenceGlyphKind kind = status switch
        {
            PresenceStatus.Available => outOfOffice ? PresenceGlyphKind.AvailableRegular : PresenceGlyphKind.AvailableFilled,
            PresenceStatus.Away => outOfOffice ? PresenceGlyphKind.Oof : PresenceGlyphKind.AwayFilled,
            PresenceStatus.Blocked => PresenceGlyphKind.Blocked,
            PresenceStatus.Busy => outOfOffice ? PresenceGlyphKind.Unknown : PresenceGlyphKind.BusyFilled,
            PresenceStatus.DoNotDisturb => outOfOffice ? PresenceGlyphKind.DndRegular : PresenceGlyphKind.DndFilled,
            PresenceStatus.Offline => outOfOffice ? PresenceGlyphKind.Oof : PresenceGlyphKind.Offline,
            PresenceStatus.OutOfOffice => PresenceGlyphKind.Oof,
            _ => PresenceGlyphKind.Unknown,
        };
        return (kind, drawn) switch
        {
            (PresenceGlyphKind.AvailableFilled, 10) => FluentIcons.PresenceAvailable10Filled,
            (PresenceGlyphKind.AvailableFilled, 12) => FluentIcons.PresenceAvailable12Filled,
            (PresenceGlyphKind.AvailableFilled, 16) => FluentIcons.PresenceAvailable16Filled,
            (PresenceGlyphKind.AvailableFilled, _) => FluentIcons.PresenceAvailable20Filled,
            (PresenceGlyphKind.AvailableRegular, 10) => FluentIcons.PresenceAvailable10Regular,
            (PresenceGlyphKind.AvailableRegular, 12) => FluentIcons.PresenceAvailable12Regular,
            (PresenceGlyphKind.AvailableRegular, 16) => FluentIcons.PresenceAvailable16Regular,
            (PresenceGlyphKind.AvailableRegular, _) => FluentIcons.PresenceAvailable20Regular,
            (PresenceGlyphKind.AwayFilled, 10) => FluentIcons.PresenceAway10Filled,
            (PresenceGlyphKind.AwayFilled, 12) => FluentIcons.PresenceAway12Filled,
            (PresenceGlyphKind.AwayFilled, 16) => FluentIcons.PresenceAway16Filled,
            (PresenceGlyphKind.AwayFilled, _) => FluentIcons.PresenceAway20Filled,
            (PresenceGlyphKind.Blocked, 10) => FluentIcons.PresenceBlocked10Regular,
            (PresenceGlyphKind.Blocked, 12) => FluentIcons.PresenceBlocked12Regular,
            (PresenceGlyphKind.Blocked, 16) => FluentIcons.PresenceBlocked16Regular,
            (PresenceGlyphKind.Blocked, _) => FluentIcons.PresenceBlocked20Regular,
            (PresenceGlyphKind.BusyFilled, 10) => FluentIcons.PresenceBusy10Filled,
            (PresenceGlyphKind.BusyFilled, 12) => FluentIcons.PresenceBusy12Filled,
            (PresenceGlyphKind.BusyFilled, 16) => FluentIcons.PresenceBusy16Filled,
            (PresenceGlyphKind.BusyFilled, _) => FluentIcons.PresenceBusy20Filled,
            (PresenceGlyphKind.DndFilled, 10) => FluentIcons.PresenceDnd10Filled,
            (PresenceGlyphKind.DndFilled, 12) => FluentIcons.PresenceDnd12Filled,
            (PresenceGlyphKind.DndFilled, 16) => FluentIcons.PresenceDnd16Filled,
            (PresenceGlyphKind.DndFilled, _) => FluentIcons.PresenceDnd20Filled,
            (PresenceGlyphKind.DndRegular, 10) => FluentIcons.PresenceDnd10Regular,
            (PresenceGlyphKind.DndRegular, 12) => FluentIcons.PresenceDnd12Regular,
            (PresenceGlyphKind.DndRegular, 16) => FluentIcons.PresenceDnd16Regular,
            (PresenceGlyphKind.DndRegular, _) => FluentIcons.PresenceDnd20Regular,
            (PresenceGlyphKind.Offline, 10) => FluentIcons.PresenceOffline10Regular,
            (PresenceGlyphKind.Offline, 12) => FluentIcons.PresenceOffline12Regular,
            (PresenceGlyphKind.Offline, 16) => FluentIcons.PresenceOffline16Regular,
            (PresenceGlyphKind.Offline, _) => FluentIcons.PresenceOffline20Regular,
            (PresenceGlyphKind.Oof, 10) => FluentIcons.PresenceOof10Regular,
            (PresenceGlyphKind.Oof, 12) => FluentIcons.PresenceOof12Regular,
            (PresenceGlyphKind.Oof, 16) => FluentIcons.PresenceOof16Regular,
            (PresenceGlyphKind.Oof, _) => FluentIcons.PresenceOof20Regular,
            (_, 10) => FluentIcons.PresenceUnknown10Regular,
            (_, 12) => FluentIcons.PresenceUnknown12Regular,
            (_, 16) => FluentIcons.PresenceUnknown16Regular,
            _ => FluentIcons.PresenceUnknown20Regular,
        };
    }

    /// <summary>
    /// Returns the color of a presence's glyph (<c>usePresenceBadgeStyles.styles.ts</c> lines 44 to 135).
    /// </summary>
    /// <param name="c">The theme's colors.</param>
    /// <param name="status">The presence.</param>
    /// <param name="outOfOffice">Whether the person is out of office.</param>
    /// <returns>The color.</returns>
    internal static Color PresenceColor(FluentColors c, PresenceStatus status, bool outOfOffice) =>
        status switch
        {
            PresenceStatus.Busy or PresenceStatus.DoNotDisturb or PresenceStatus.Blocked => c.ColorPaletteRedBackground3,
            PresenceStatus.Available => c.ColorPaletteLightGreenForeground3,
            PresenceStatus.Away => outOfOffice ? c.ColorPaletteBerryForeground3 : c.ColorPaletteMarigoldBackground3,
            PresenceStatus.Offline => outOfOffice ? c.ColorPaletteBerryForeground3 : c.ColorNeutralForeground3,
            PresenceStatus.OutOfOffice => c.ColorPaletteBerryForeground3,
            _ => c.ColorNeutralForeground3,
        };

    /// <summary>
    /// Returns the background, the text, and the ring color of an avatar's color that is not <see cref="AvatarColor.Colorful"/>
    /// (<c>useAvatarStyles.styles.ts</c> lines 252 to 480).
    /// </summary>
    /// <param name="c">The theme's colors.</param>
    /// <param name="color">The color.</param>
    /// <returns>The three colors.</returns>
    internal static (Color Background, Color Foreground, Color Ring) AvatarColors(FluentColors c, AvatarColor color) =>
        color switch
        {
            AvatarColor.Brand => (c.ColorBrandBackgroundStatic, c.ColorNeutralForegroundStaticInverted, c.ColorBrandStroke1),
            AvatarColor.DarkRed => (c.ColorPaletteDarkRedBackground2, c.ColorPaletteDarkRedForeground2, c.ColorPaletteDarkRedBorderActive),
            AvatarColor.Cranberry => (c.ColorPaletteCranberryBackground2, c.ColorPaletteCranberryForeground2, c.ColorPaletteCranberryBorderActive),
            AvatarColor.Red => (c.ColorPaletteRedBackground2, c.ColorPaletteRedForeground2, c.ColorPaletteRedBorderActive),
            AvatarColor.Pumpkin => (c.ColorPalettePumpkinBackground2, c.ColorPalettePumpkinForeground2, c.ColorPalettePumpkinBorderActive),
            AvatarColor.Peach => (c.ColorPalettePeachBackground2, c.ColorPalettePeachForeground2, c.ColorPalettePeachBorderActive),
            AvatarColor.Marigold => (c.ColorPaletteMarigoldBackground2, c.ColorPaletteMarigoldForeground2, c.ColorPaletteMarigoldBorderActive),
            AvatarColor.Gold => (c.ColorPaletteGoldBackground2, c.ColorPaletteGoldForeground2, c.ColorPaletteGoldBorderActive),
            AvatarColor.Brass => (c.ColorPaletteBrassBackground2, c.ColorPaletteBrassForeground2, c.ColorPaletteBrassBorderActive),
            AvatarColor.Brown => (c.ColorPaletteBrownBackground2, c.ColorPaletteBrownForeground2, c.ColorPaletteBrownBorderActive),
            AvatarColor.Forest => (c.ColorPaletteForestBackground2, c.ColorPaletteForestForeground2, c.ColorPaletteForestBorderActive),
            AvatarColor.Seafoam => (c.ColorPaletteSeafoamBackground2, c.ColorPaletteSeafoamForeground2, c.ColorPaletteSeafoamBorderActive),
            AvatarColor.DarkGreen => (c.ColorPaletteDarkGreenBackground2, c.ColorPaletteDarkGreenForeground2, c.ColorPaletteDarkGreenBorderActive),
            AvatarColor.LightTeal => (c.ColorPaletteLightTealBackground2, c.ColorPaletteLightTealForeground2, c.ColorPaletteLightTealBorderActive),
            AvatarColor.Teal => (c.ColorPaletteTealBackground2, c.ColorPaletteTealForeground2, c.ColorPaletteTealBorderActive),
            AvatarColor.Steel => (c.ColorPaletteSteelBackground2, c.ColorPaletteSteelForeground2, c.ColorPaletteSteelBorderActive),
            AvatarColor.Blue => (c.ColorPaletteBlueBackground2, c.ColorPaletteBlueForeground2, c.ColorPaletteBlueBorderActive),
            AvatarColor.RoyalBlue => (c.ColorPaletteRoyalBlueBackground2, c.ColorPaletteRoyalBlueForeground2, c.ColorPaletteRoyalBlueBorderActive),
            AvatarColor.Cornflower => (
                c.ColorPaletteCornflowerBackground2,
                c.ColorPaletteCornflowerForeground2,
                c.ColorPaletteCornflowerBorderActive
            ),
            AvatarColor.Navy => (c.ColorPaletteNavyBackground2, c.ColorPaletteNavyForeground2, c.ColorPaletteNavyBorderActive),
            AvatarColor.Lavender => (c.ColorPaletteLavenderBackground2, c.ColorPaletteLavenderForeground2, c.ColorPaletteLavenderBorderActive),
            AvatarColor.Purple => (c.ColorPalettePurpleBackground2, c.ColorPalettePurpleForeground2, c.ColorPalettePurpleBorderActive),
            AvatarColor.Grape => (c.ColorPaletteGrapeBackground2, c.ColorPaletteGrapeForeground2, c.ColorPaletteGrapeBorderActive),
            AvatarColor.Lilac => (c.ColorPaletteLilacBackground2, c.ColorPaletteLilacForeground2, c.ColorPaletteLilacBorderActive),
            AvatarColor.Pink => (c.ColorPalettePinkBackground2, c.ColorPalettePinkForeground2, c.ColorPalettePinkBorderActive),
            AvatarColor.Magenta => (c.ColorPaletteMagentaBackground2, c.ColorPaletteMagentaForeground2, c.ColorPaletteMagentaBorderActive),
            AvatarColor.Plum => (c.ColorPalettePlumBackground2, c.ColorPalettePlumForeground2, c.ColorPalettePlumBorderActive),
            AvatarColor.Beige => (c.ColorPaletteBeigeBackground2, c.ColorPaletteBeigeForeground2, c.ColorPaletteBeigeBorderActive),
            AvatarColor.Mink => (c.ColorPaletteMinkBackground2, c.ColorPaletteMinkForeground2, c.ColorPaletteMinkBorderActive),
            AvatarColor.Platinum => (c.ColorPalettePlatinumBackground2, c.ColorPalettePlatinumForeground2, c.ColorPalettePlatinumBorderActive),
            AvatarColor.Anchor => (c.ColorPaletteAnchorBackground2, c.ColorPaletteAnchorForeground2, c.ColorPaletteAnchorBorderActive),
            _ => (c.ColorNeutralBackground6, c.ColorNeutralForeground3, c.ColorBrandStroke1),
        };

    /// <summary>
    /// Returns the color an avatar's settings resolve to, <see cref="AvatarColor.Colorful"/> to the named color its text chooses
    /// (<c>useAvatar.tsx</c> lines 31 to 35).
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The color, never <see cref="AvatarColor.Colorful"/>.</returns>
    internal static AvatarColor ColorOf(AvatarOptions options) =>
        options.Color == AvatarColor.Colorful
            ? AvatarColor.DarkRed + AvatarInitials.ColorIndex(options.IdForColor ?? options.Name ?? string.Empty)
            : options.Color;

    // A badge with no name: the glyph on its background (usePresenceBadgeStyles.styles.ts lines 22 to 42), following the presence.
    private static Element PresenceBadgeOf(
        IReadOnlySignal<FluentTheme> theme,
        IReadOnlySignal<PresenceStatus> status,
        IReadOnlySignal<bool>? outOfOffice,
        PresenceBadgeSize size
    )
    {
        float d = BadgeDiameter(size);

        // The background is 1 inside the glyph's ring, which antialiasing would show around it; the tiny badge's ring is thinner,
        // so it fills the badge (lines 31 to 36 and 82).
        float inside = size == PresenceBadgeSize.Tiny ? 0 : 1;
        Element back = Elements.Box().Absolute(inside, inside, inside, inside).CornerRadius((d / 2) - inside);
        Computed<IconGlyph> glyph = Computed.Create(() => PresenceGlyph(status.Get(), outOfOffice?.Get() ?? false, size));
        Element icon = Primitive.Icon(glyph.Get(), d);
        _ = icon.Bind(NodeProperties.Text, Computed.Create(() => char.ConvertFromUtf32(glyph.Get().CodePoint)));
        Element badge = Elements.Column(back, icon).Width(d).Height(d);
        _ = Effect.Create(() =>
        {
            FluentColors c = theme.Get().Colors;
            PresenceStatus now = status.Get();
            bool away = outOfOffice?.Get() ?? false;
            Color color = PresenceColor(c, now, away);
            _ = icon.FontFamily(glyph.Get().Family);
            _ = back.Background(c.ColorNeutralBackground1);
            _ = badge.Foreground(color);
        });
        return badge;
    }

    // Follows the activity: the root's opacity and scale, and the ring's and the shadow's, which go back to the face's box and fade
    // when it is not active (useAvatarStyles.styles.ts lines 124 to 179), each moving along Fluent's duration and curve.
    private static void Follow(Element root, Element? ring, Element? shadow, IReadOnlySignal<AvatarActivity> activity, int size, float outset)
    {
        float back = outset > 0 ? size / (size + (2 * outset)) : 1;
        _ = Effect.Create(() =>
        {
            AvatarActivity now = activity.Get();
            Curve curve = now == AvatarActivity.Inactive ? FluentMotion.CurveDecelerateMin : FluentMotion.CurveEasyEaseMax;
            bool inactive = now == AvatarActivity.Inactive;
            _ = root.Transition(NodeProperties.Transform, FluentMotion.DurationUltraSlow, curve)
                .Transition(NodeProperties.Opacity, FluentMotion.DurationFaster, FluentMotion.CurveLinear)
                .Transform(inactive ? Matrix3x2.CreateScale(InactiveScale) : Matrix3x2.Identity)
                .Opacity(inactive ? InactiveOpacity : 1);
            bool shown = now == AvatarActivity.Active;
            Matrix3x2 scale = shown ? Matrix3x2.Identity : Matrix3x2.CreateScale(back);
            foreach (Element? layer in (ReadOnlySpan<Element?>)[ring, shadow])
            {
                if (layer is { } node)
                {
                    _ = node.Transition(NodeProperties.Transform, FluentMotion.DurationUltraSlow, curve)
                        .Transition(NodeProperties.Opacity, FluentMotion.DurationSlower, FluentMotion.CurveLinear)
                        .Transform(scale)
                        .Opacity(shown ? 1 : 0);
                }
            }
        });
    }

    // The layers that are given, in order.
    private static Element[] Layers(Element? shadow, Element? ring, Element face) =>
        (shadow, ring) switch
        {
            ({ } a, { } b) => [a, b, face],
            ({ } a, null) => [a, face],
            (null, { } b) => [b, face],
            _ => [face],
        };

    private static string Join(string first, string second) =>
        first.Length == 0 ? second
        : second.Length == 0 ? first
        : first + " " + second;

    // The badge's text (usePresenceBadge.tsx lines 46 to 55 and 99 to 100).
    private static string PresenceText(PrimitiveStrings text, PresenceStatus status, bool outOfOffice)
    {
        string name = status switch
        {
            PresenceStatus.Available => text.PresenceAvailableLabel,
            PresenceStatus.Away => text.PresenceAwayLabel,
            PresenceStatus.Busy => text.PresenceBusyLabel,
            PresenceStatus.DoNotDisturb => text.PresenceDoNotDisturbLabel,
            PresenceStatus.Offline => text.PresenceOfflineLabel,
            PresenceStatus.OutOfOffice => text.PresenceOutOfOfficeLabel,
            PresenceStatus.Blocked => text.PresenceBlockedLabel,
            _ => text.PresenceUnknownLabel,
        };
        return outOfOffice && status != PresenceStatus.OutOfOffice ? Join(name, text.PresenceOutOfOfficeLabel) : name;
    }

    // The ring's width (useAvatarStyles.styles.ts lines 534 to 540).
    private static float RingWidth(int size, FluentTheme theme) =>
        size switch
        {
            <= 48 => theme.Sizes.StrokeWidths.StrokeWidthThick,
            <= 64 => theme.Sizes.StrokeWidths.StrokeWidthThicker,
            _ => theme.Sizes.StrokeWidths.StrokeWidthThickest,
        };

    // The shadow (lines 543 to 554).
    private static FluentShadow AvatarShadow(int size, FluentShadows shadows) =>
        size switch
        {
            <= 28 => shadows.Shadow4,
            <= 48 => shadows.Shadow8,
            <= 64 => shadows.Shadow16,
            _ => shadows.Shadow28,
        };

    // The corners (lines 513 to 523): a circle, or the square's radius of the size.
    private static float AvatarRadius(int size, AvatarShape shape, FluentRadii radii) =>
        shape == AvatarShape.Circular ? size / 2f
        : size <= 24 ? radii.BorderRadiusSmall
        : size <= 48 ? radii.BorderRadiusMedium
        : size <= 72 ? radii.BorderRadiusLarge
        : radii.BorderRadiusXLarge;

    // The initials' size (lines 499 to 511): fontSizeBase100 to fontSizeBase600, which are the sizes of these styles; the weight is
    // fontWeightSemibold (line 31), the line 1 (line 79).
    private static FluentTextStyle AvatarText(int size, FluentTypography type) =>
        size switch
        {
            <= 24 => type.Caption2,
            <= 28 => type.Caption1,
            <= 40 => type.Body1,
            <= 56 => type.Subtitle2,
            <= 96 => type.Subtitle1,
            _ => type.Title3,
        };

    // The person icon's size (lines 592 to 608).
    private static float AvatarIconSize(int size) =>
        size switch
        {
            <= 16 => 12,
            <= 24 => 16,
            <= 40 => 20,
            <= 48 => 24,
            <= 56 => 28,
            <= 72 => 32,
            _ => 48,
        };

    // Fluent's PersonRegular is drawn at its own size; here the glyph drawn for that size.
    private static IconGlyph AvatarIcon(int size) =>
        AvatarIconSize(size) switch
        {
            12 => FluentIcons.Person12Regular,
            16 => FluentIcons.Person16Regular,
            20 => FluentIcons.Person20Regular,
            24 => FluentIcons.Person24Regular,
            28 => FluentIcons.Person28Regular,
            32 => FluentIcons.Person32Regular,
            _ => FluentIcons.Person48Regular,
        };

    private static void CheckAvatar(AvatarOptions options)
    {
        if (options.Size is not (null or 16 or 20 or 24 or 28 or 32 or 36 or 40 or 48 or 56 or 64 or 72 or 96 or 120 or 128))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Size, "The avatar's size is not one of Fluent's 14 sizes.");
        }

        if (options.Shape is < AvatarShape.Circular or > AvatarShape.Square)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Shape, "The shape is not a value of AvatarShape.");
        }

        if (options.Color is < AvatarColor.Neutral or > AvatarColor.Anchor)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Color, "The color is not a value of AvatarColor.");
        }

        if (options.ActiveAppearance is < AvatarActiveAppearance.Ring or > AvatarActiveAppearance.RingShadow)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.ActiveAppearance,
                "The active appearance is not a value of AvatarActiveAppearance."
            );
        }
    }

    private static void CheckBadgeSize(PresenceBadgeSize size, string name)
    {
        if (size is < PresenceBadgeSize.Tiny or > PresenceBadgeSize.ExtraLarge)
        {
            throw new ArgumentOutOfRangeException(name, size, "The size is not a value of PresenceBadgeSize.");
        }
    }

    private enum PresenceGlyphKind
    {
        AvailableFilled,
        AvailableRegular,
        AwayFilled,
        Blocked,
        BusyFilled,
        DndFilled,
        DndRegular,
        Offline,
        Oof,
        Unknown,
    }
}
