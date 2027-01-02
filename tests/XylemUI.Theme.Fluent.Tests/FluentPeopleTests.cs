using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The people parts of row B11's third implementation PR in the Fluent theme (design §13.1, "そのほかの組"): the avatar, the presence
// badge, and the persona, with their goldens. The expected values are those of Fluent v9 at microsoft/fluentui 1f59fc2: react-avatar's
// Avatar.types.ts, useAvatar.tsx, useAvatarStyles.styles.ts, and utils/getInitials.ts with its tests (getInitials.test.ts,
// getInitials.enclosures.test.tsx), react-badge's usePresenceBadge.tsx and usePresenceBadgeStyles.styles.ts, and react-persona's
// usePersona.ts and usePersonaStyles.styles.ts, read through the theme's tokens. The color indices were computed by Fluent's own
// getHashCode under Node 26.
public sealed class FluentPeopleTests
{
    private static readonly int[] Sizes = [16, 20, 24, 28, 32, 36, 40, 48, 56, 64, 72, 96, 120, 128];

    // The activities the avatar goes through in turn, from Active: the inactive shrink and the ring's move (row R13).
    private static readonly AvatarActivity[] Cycle = [AvatarActivity.Active, AvatarActivity.Inactive, AvatarActivity.Active, AvatarActivity.Unset];

    // Windows' black high-contrast theme, for the golden images.
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// The initials are Fluent's <c>getInitials</c>: the cases of its tests give the same text, left to right, right to left, and
    /// with the first initial only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A name and the initials Fluent's tests expect of it left to right.
    ///
    /// Steps:
    /// - Make the initials left to right, right to left, and with the first initial only.
    ///
    /// Expected:
    /// - The expected text; its two letters swapped; its first letter.
    /// </remarks>
    /// <param name="name">The name.</param>
    /// <param name="expected">The initials left to right.</param>
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("Kat Larrson", "KL")]
    [InlineData("Írissa Þórðardóttir", "ÍÞ")]
    [InlineData("Øyvind Åsen", "ØÅ")]
    [InlineData("David Zearing-Goff", "DZ")]
    [InlineData("4lex 5loo", "45")]
    [InlineData("David (The man) Goff", "DG")]
    [InlineData("David Goff [The man]", "DG")]
    [InlineData("David {The man} Goff", "DG")]
    [InlineData(" !@#$%^&*()=+ (Alpha) David   (The man) `~<>,./?[]{}|   Goff   (Gamma)  [Beta]  ", "DG")]
    [InlineData("(Team [Inner) Grace) Hopper", "GH")]
    [InlineData("{Team {Inner] Grace} Hopper", "GH")]
    [InlineData("(Team)Ada[Role]Lovelace", "A")]
    [InlineData("Ada (Team) []{}(Role) Lovelace", "AL")]
    [InlineData("Ada (Team [Inner] Hopper)", "AH")]
    [InlineData("[Team {Inner) Grace] Hopper", "GH")]
    [InlineData("[Ada [Grace] Hopper", "H")]
    [InlineData("Ada (Grace [Hopper", "AH")]
    [InlineData("[Team] Ada [Grace Hopper", "AH")]
    [InlineData("Ada )Grace] Hopper}", "AH")]
    [InlineData("Ada [Team\n[Inner] Hopper]", "AH")]
    [InlineData("Ada [Team\u2028Role] Lovelace", "AL")]
    [InlineData("Ada [Grace\n", "AG")]
    [InlineData(" \tAda\u00a0[Team]\u2003Lovelace \n", "AL")]
    [InlineData("[Team] \U00020000 \U00020001", "\U00020000\U00020001")]
    [InlineData("[Team] 桂英", "")]
    [InlineData("[Team] 강현", "")]
    [InlineData("[Team] خسرو", "")]
    [InlineData("Ada [[[ Lovelace", "AL")]
    [InlineData("A", "A")]
    [InlineData("A B", "AB")]
    [InlineData("A B C", "AC")]
    [InlineData("A B C D", "A")]
    [InlineData("خسرو رحیمی", "")]
    [InlineData("佳", "")]
    [InlineData("南宮 成宗", "")]
    [InlineData("남궁 성종", "")]
    [InlineData("かり", "")]
    [InlineData("\U0002C11A", "\U0002C11A")]
    [InlineData("12345678", "")]
    [InlineData("+1 (555) 123-4567 ext.4567", "")]
    [InlineData("+47 12 34 56 78 (X 5678)", "")]
    [InlineData("1 Ext 2", "")]
    [InlineData("James Ext 2", "J2")]
    [InlineData("1x1", "")]
    [InlineData("1 EXT 234", "")]
    [InlineData("1y1", "1")]
    [InlineData("1", "1")]
    [InlineData("A 2", "A2")]
    public void Initials_FluentsCases_AreFluents(string? name, string expected)
    {
        Assert.Equal(expected, AvatarInitials.Of(name, false));
        Assert.Equal(Reverse(expected), AvatarInitials.Of(name, true));
        Assert.Equal(First(expected), AvatarInitials.Of(name, false, firstInitialOnly: true));
        Assert.Equal(First(expected), AvatarInitials.Of(name, true, firstInitialOnly: true));
    }

    /// <summary>
    /// Two halves of a surrogate pair that an enclosure parts join into one character once the enclosure is removed, as in Fluent.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The name "\ud800[Team]\udc00 Lovelace" (an attribute cannot hold a lone surrogate, so this case is apart from the table).
    ///
    /// Steps:
    /// - Make the initials left to right.
    ///
    /// Expected:
    /// - U+10000 and "L".
    /// </remarks>
    [Fact]
    public void Initials_SurrogatesPartedByAnEnclosure_Join() => Assert.Equal("\U00010000L", AvatarInitials.Of("\ud800[Team]\udc00 Lovelace", false));

    /// <summary>
    /// An enclosure inside an enclosure ends at the first closing mark, as the expression Fluent's <c>getInitials</c> pins
    /// (react-avatar's getInitials.ts at 1f59fc2, lines 4 and 71: an opening mark, then anything but a closing mark): the open
    /// mark left before it is taken out with the other marks, and its word stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The name "Anna (x (y) Zed Q".
    ///
    /// Steps:
    /// - Make the initials left to right.
    ///
    /// Expected:
    /// - "AQ": "(x (y)" goes, which leaves "Anna  Zed Q", three words.
    /// </remarks>
    [Fact]
    public void Initials_EnclosureInAnOpenOne_EndsAtTheFirstClose() => Assert.Equal("AQ", AvatarInitials.Of("Anna (x (y) Zed Q", false));

    /// <summary>
    /// A letter whose upper case is two letters stays one: the initials are upper-cased with <c>ToUpperInvariant</c>, not with
    /// JavaScript's <c>toUpperCase</c>, which makes ß into SS (design-decisions.md, the decision on the initials' upper case).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The name "ßa Ørn".
    ///
    /// Steps:
    /// - Make the initials left to right, and with the first initial only.
    ///
    /// Expected:
    /// - "ßØ" and "ß".
    /// </remarks>
    [Fact]
    public void Initials_SharpS_StaysOneLetter()
    {
        Assert.Equal("ßØ", AvatarInitials.Of("ßa Ørn", false));
        Assert.Equal("ß", AvatarInitials.Of("ßa Ørn", false, firstInitialOnly: true));
    }

    /// <summary>
    /// A colorful avatar takes the named color Fluent's hash of its text chooses, from <c>IdForColor</c> before the name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Names whose index Fluent's <c>getHashCode(name) % 30</c> gives under Node.
    ///
    /// Steps:
    /// - Read the index of each; resolve a colorful setting with the name, then with an ID beside it.
    ///
    /// Expected:
    /// - The indices of Fluent; Kat Larrson is Steel, and with the ID "a" Brass; a setting that is not colorful keeps its color.
    /// </remarks>
    [Fact]
    public void ColorIndex_Names_AreFluentsHash()
    {
        (string Name, int Index)[] cases =
        [
            ("Kat Larrson", 14),
            ("Mona Kane", 12),
            ("Ada Lovelace", 9),
            ("Grace Hopper", 26),
            ("Lydia Bauer", 20),
            ("佐藤 花子", 2),
            ("Erik Nason", 28),
            ("Henry Brill", 22),
            ("user-42", 27),
            (string.Empty, 0),
            ("a", 7),
            ("Isaac Fielder", 24),
            ("Kevin Sturgis", 19),
        ];
        Assert.All(cases, c => Assert.Equal(c.Index, AvatarInitials.ColorIndex(c.Name)));
        Assert.Equal(AvatarColor.Steel, Fluent.ColorOf(new AvatarOptions { Name = "Kat Larrson", Color = AvatarColor.Colorful }));
        Assert.Equal(
            AvatarColor.Brass,
            Fluent.ColorOf(
                new AvatarOptions
                {
                    Name = "Kat Larrson",
                    IdForColor = "a",
                    Color = AvatarColor.Colorful,
                }
            )
        );
        Assert.Equal(AvatarColor.Gold, Fluent.ColorOf(new AvatarOptions { Name = "Kat Larrson", Color = AvatarColor.Gold }));
    }

    /// <summary>
    /// Each color takes its background, text, and ring: neutral and brand their tokens, a named color its palette's Background2,
    /// Foreground2, and BorderActive.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light theme's colors.
    ///
    /// Steps:
    /// - Read the three colors of each color but Colorful.
    ///
    /// Expected:
    /// - Neutral: colorNeutralBackground6, colorNeutralForeground3, colorBrandStroke1; Brand: colorBrandBackgroundStatic,
    ///   colorNeutralForegroundStaticInverted, colorBrandStroke1; DarkRed, Red, Marigold, and Anchor their palette's three.
    /// </remarks>
    [Fact]
    public void AvatarColors_EachColor_IsFluents()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Assert.Equal((c.ColorNeutralBackground6, c.ColorNeutralForeground3, c.ColorBrandStroke1), Fluent.AvatarColors(c, AvatarColor.Neutral));
        Assert.Equal(
            (c.ColorBrandBackgroundStatic, c.ColorNeutralForegroundStaticInverted, c.ColorBrandStroke1),
            Fluent.AvatarColors(c, AvatarColor.Brand)
        );
        Assert.Equal(
            (c.ColorPaletteDarkRedBackground2, c.ColorPaletteDarkRedForeground2, c.ColorPaletteDarkRedBorderActive),
            Fluent.AvatarColors(c, AvatarColor.DarkRed)
        );
        Assert.Equal(
            (c.ColorPaletteRedBackground2, c.ColorPaletteRedForeground2, c.ColorPaletteRedBorderActive),
            Fluent.AvatarColors(c, AvatarColor.Red)
        );
        Assert.Equal(
            (c.ColorPaletteMarigoldBackground2, c.ColorPaletteMarigoldForeground2, c.ColorPaletteMarigoldBorderActive),
            Fluent.AvatarColors(c, AvatarColor.Marigold)
        );
        Assert.Equal(
            (c.ColorPaletteAnchorBackground2, c.ColorPaletteAnchorForeground2, c.ColorPaletteAnchorBorderActive),
            Fluent.AvatarColors(c, AvatarColor.Anchor)
        );

        // Each of the 30 named colors has three colors of its own.
        var seen = new HashSet<(Color, Color, Color)>();
        for (AvatarColor color = AvatarColor.DarkRed; color <= AvatarColor.Anchor; color++)
        {
            Assert.True(seen.Add(Fluent.AvatarColors(c, color)), color.ToString());
        }
    }

    /// <summary>
    /// An avatar's size chooses its badge's size as Fluent does, and each badge size its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The 14 sizes.
    ///
    /// Steps:
    /// - Read the badge's size of each, and the width of each badge size.
    ///
    /// Expected:
    /// - Tiny below 28, extra small below 40, small below 56, medium below 64, large below 96, extra large above; the widths 6, 10,
    ///   12, 16, 20, and 28.
    /// </remarks>
    [Fact]
    public void BadgeSize_EachAvatarSize_IsFluents()
    {
        PresenceBadgeSize[] expected =
        [
            PresenceBadgeSize.Tiny,
            PresenceBadgeSize.Tiny,
            PresenceBadgeSize.Tiny,
            PresenceBadgeSize.ExtraSmall,
            PresenceBadgeSize.ExtraSmall,
            PresenceBadgeSize.ExtraSmall,
            PresenceBadgeSize.Small,
            PresenceBadgeSize.Small,
            PresenceBadgeSize.Medium,
            PresenceBadgeSize.Large,
            PresenceBadgeSize.Large,
            PresenceBadgeSize.ExtraLarge,
            PresenceBadgeSize.ExtraLarge,
            PresenceBadgeSize.ExtraLarge,
        ];
        Assert.Equal(expected, Array.ConvertAll(Sizes, Fluent.AvatarBadgeSize));
        Assert.Equal(
            [6f, 10f, 12f, 16f, 20f, 28f],
            Array.ConvertAll(
                [
                    PresenceBadgeSize.Tiny,
                    PresenceBadgeSize.ExtraSmall,
                    PresenceBadgeSize.Small,
                    PresenceBadgeSize.Medium,
                    PresenceBadgeSize.Large,
                    PresenceBadgeSize.ExtraLarge,
                ],
                Fluent.BadgeDiameter
            )
        );
    }

    /// <summary>
    /// Each presence, in office and out of it, takes Fluent's glyph and color, and each size the glyph drawn for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tests' UI thread, where a glyph is read: the first read registers its font, which checks the thread.
    /// - The light theme's colors.
    ///
    /// Steps:
    /// - Read the glyph at the medium size and the color of the 8 presences with and without out of office; read the available
    ///   glyph at each size.
    ///
    /// Expected:
    /// - The rows of usePresenceBadge.tsx's iconMap and of the style's colors; the 10 glyph for tiny and extra small, 12 small, 16
    ///   medium, 20 large and extra large.
    /// </remarks>
    [UiFact]
    public void PresenceGlyph_EachPresence_IsFluents()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        (PresenceStatus Status, IconGlyph In, IconGlyph Out, Color InColor, Color OutColor)[] rows =
        [
            (
                PresenceStatus.Available,
                FluentIcons.PresenceAvailable16Filled,
                FluentIcons.PresenceAvailable16Regular,
                c.ColorPaletteLightGreenForeground3,
                c.ColorPaletteLightGreenForeground3
            ),
            (
                PresenceStatus.Away,
                FluentIcons.PresenceAway16Filled,
                FluentIcons.PresenceOof16Regular,
                c.ColorPaletteMarigoldBackground3,
                c.ColorPaletteBerryForeground3
            ),
            (
                PresenceStatus.Blocked,
                FluentIcons.PresenceBlocked16Regular,
                FluentIcons.PresenceBlocked16Regular,
                c.ColorPaletteRedBackground3,
                c.ColorPaletteRedBackground3
            ),
            (
                PresenceStatus.Busy,
                FluentIcons.PresenceBusy16Filled,
                FluentIcons.PresenceUnknown16Regular,
                c.ColorPaletteRedBackground3,
                c.ColorPaletteRedBackground3
            ),
            (
                PresenceStatus.DoNotDisturb,
                FluentIcons.PresenceDnd16Filled,
                FluentIcons.PresenceDnd16Regular,
                c.ColorPaletteRedBackground3,
                c.ColorPaletteRedBackground3
            ),
            (
                PresenceStatus.Offline,
                FluentIcons.PresenceOffline16Regular,
                FluentIcons.PresenceOof16Regular,
                c.ColorNeutralForeground3,
                c.ColorPaletteBerryForeground3
            ),
            (
                PresenceStatus.OutOfOffice,
                FluentIcons.PresenceOof16Regular,
                FluentIcons.PresenceOof16Regular,
                c.ColorPaletteBerryForeground3,
                c.ColorPaletteBerryForeground3
            ),
            (
                PresenceStatus.Unknown,
                FluentIcons.PresenceUnknown16Regular,
                FluentIcons.PresenceUnknown16Regular,
                c.ColorNeutralForeground3,
                c.ColorNeutralForeground3
            ),
        ];
        Assert.Equal(8, rows.Length);
        foreach ((PresenceStatus status, IconGlyph inOffice, IconGlyph outOfOffice, Color inColor, Color outColor) in rows)
        {
            Assert.Equal(inOffice, Fluent.PresenceGlyph(status, false, PresenceBadgeSize.Medium));
            Assert.Equal(outOfOffice, Fluent.PresenceGlyph(status, true, PresenceBadgeSize.Medium));
            Assert.Equal(inColor, Fluent.PresenceColor(c, status, false));
            Assert.Equal(outColor, Fluent.PresenceColor(c, status, true));
        }

        Assert.Equal(
            [
                FluentIcons.PresenceAvailable10Filled,
                FluentIcons.PresenceAvailable10Filled,
                FluentIcons.PresenceAvailable12Filled,
                FluentIcons.PresenceAvailable16Filled,
                FluentIcons.PresenceAvailable20Filled,
                FluentIcons.PresenceAvailable20Filled,
            ],
            Array.ConvertAll(
                [
                    PresenceBadgeSize.Tiny,
                    PresenceBadgeSize.ExtraSmall,
                    PresenceBadgeSize.Small,
                    PresenceBadgeSize.Medium,
                    PresenceBadgeSize.Large,
                    PresenceBadgeSize.ExtraLarge,
                ],
                s => Fluent.PresenceGlyph(PresenceStatus.Available, false, s)
            )
        );
    }

    /// <summary>
    /// An avatar with a name shows its initials in the color's face, a circle of its size, and is an image named by the name; a
    /// theme's change reaches its colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a colorful avatar of the name "Kat Larrson" (Steel) at the default size 32.
    ///
    /// Steps:
    /// - Pump; read the avatar's box, its face's box, look, and text, and its accessibility node. Make the OS dark; pump; read the
    ///   face's background.
    ///
    /// Expected:
    /// - The avatar and the face 32 x 32; the face's corners 16, its background colorPaletteSteelBackground2, its text color
    ///   colorPaletteSteelForeground2, its border colorTransparentStroke of 1; the text "KL" at 14 (Body1's size), semibold (600),
    ///   with a line as high as its size; an Image named "Kat Larrson"; dark: the dark theme's colorPaletteSteelBackground2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_Name_InitialsOnTheColorsFace()
    {
        FluentColors light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        FluentColors dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null).Colors;
        Element avatar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(avatar = Fluent.Avatar(new AvatarOptions { Name = "Kat Larrson", Color = AvatarColor.Colorful })),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle face = First(app, avatar.Node);
        Rect box = app.Tree.GetRect(avatar.Node);
        Assert.Equal((32f, 32f), (box.Width, box.Height));
        Assert.Equal((0f, 0f, 32f, 32f), Box(app, face));
        NodeVisual look = VisualOf(app, face);
        Assert.Equal(new CornerRadii(16), look.Radii);
        Assert.Equal((Paint?)light.ColorPaletteSteelBackground2, look.Background);
        Assert.Equal(light.ColorPaletteSteelForeground2, look.Foreground);
        Assert.Equal((Paint?)light.ColorTransparentStroke, look.BorderPaint);
        NodeHandle text = First(app, face);
        Assert.Equal("KL", app.Tree.Nodes.GetRef(text).Text!.Text.ToString());
        TextStyle style = app.Tree.TextStyleOf(text);
        Assert.Equal(
            (14f, 1f, FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Typography.Body1Strong.Weight),
            (style.Size, style.LineHeight, style.Font.Weight)
        );
        AccessibilityNodeInfo node = app.AccessibilityOf(avatar);
        Assert.Equal((SemanticsRole.Image, "Kat Larrson"), (node.Role, node.Name));

        app.SetSystemAppearance(Dark);
        _ = app.PumpAndSettle();
        Assert.Equal((Paint?)dark.ColorPaletteSteelBackground2, VisualOf(app, face).Background);
    }

    /// <summary>
    /// Each of the 14 sizes takes Fluent's text size, icon size, and square corners.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a row of square avatars of the name "Ada Lovelace" and of round avatars with no name, one of
    ///   each size.
    ///
    /// Steps:
    /// - Pump; read each named avatar's text size, text, and corners, and each nameless one's icon's size.
    ///
    /// Expected:
    /// - Text 10 up to 24, 12 at 28, 14 up to 40, 16 up to 56, 20 up to 96, 24 above; "A" at 16 and "AL" above; corners 2 up to
    ///   24, 4 up to 48, 6 up to 72, 8 above; icons 12 at 16, 16 up to 24, 20 up to 40, 24 at 48, 28 at 56, 32 up to 72, 48 above.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_EachSize_TakesFluentsTextIconAndCorners()
    {
        var named = new Element[Sizes.Length];
        var nameless = new Element[Sizes.Length];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                for (int i = 0; i < Sizes.Length; i++)
                {
                    named[i] = Fluent.Avatar(
                        new AvatarOptions
                        {
                            Name = "Ada Lovelace",
                            Size = Sizes[i],
                            Shape = AvatarShape.Square,
                        }
                    );
                    nameless[i] = Fluent.Avatar(new AvatarOptions { Size = Sizes[i] });
                }

                return Column(Row(named), Row(nameless));
            },
            Options(Light) with
            {
                Width = 2000,
            }
        );
        _ = app.PumpAndSettle();

        float[] text = [10, 10, 10, 12, 14, 14, 14, 16, 16, 20, 20, 20, 24, 24];
        float[] corners = [2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 8, 8, 8];
        float[] icons = [12, 16, 16, 20, 20, 20, 20, 24, 28, 32, 32, 48, 48, 48];
        for (int i = 0; i < Sizes.Length; i++)
        {
            NodeHandle face = First(app, named[i].Node);
            NodeHandle letters = First(app, face);
            Assert.Equal(text[i], app.Tree.TextStyleOf(letters).Size);
            Assert.Equal(i == 0 ? "A" : "AL", app.Tree.Nodes.GetRef(letters).Text!.Text.ToString());
            Assert.Equal(new CornerRadii(corners[i]), VisualOf(app, face).Radii);
            NodeHandle icon = First(app, First(app, nameless[i].Node));
            Assert.Equal(icons[i], app.Tree.TextStyleOf(icon).Size);
            Assert.Equal(new CornerRadii(Sizes[i] / 2f), VisualOf(app, First(app, nameless[i].Node)).Radii);
        }
    }

    /// <summary>
    /// The app's initials are shown as they are and name the avatar when it has no name; an empty text shows the person icon.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an avatar of the initials "xyz" with no name, and one of the name "佐藤" (no initials of its own).
    ///
    /// Steps:
    /// - Pump; read the first's text and name; read the second's child's glyph and its name.
    ///
    /// Expected:
    /// - "xyz", named "xyz"; the second shows Person20Regular's glyph and is named "佐藤".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_InitialsOrNone_ShowsThemOrTheIcon()
    {
        Element given = default;
        Element none = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(given = Fluent.Avatar(new AvatarOptions { Initials = "xyz" }), none = Fluent.Avatar(new AvatarOptions { Name = "佐藤" })),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal("xyz", app.Tree.Nodes.GetRef(First(app, First(app, given.Node))).Text!.Text.ToString());
        Assert.Equal("xyz", app.AccessibilityOf(given).Name);
        Assert.Equal(
            char.ConvertFromUtf32(FluentIcons.Person20Regular.CodePoint),
            app.Tree.Nodes.GetRef(First(app, First(app, none.Node))).Text!.Text.ToString()
        );
        Assert.Equal("佐藤", app.AccessibilityOf(none).Name);
    }

    /// <summary>
    /// An avatar with neither a name nor initials is named by its presence and its activity alone, and with neither by nothing
    /// (design-decisions.md, the decision on the name of an avatar with no name and no initials).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an avatar with no name and no initials, the presence Busy, and the activity Active; and one
    ///   with no setting.
    ///
    /// Steps:
    /// - Pump; read both names.
    ///
    /// Expected:
    /// - "busy active" and "".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_NoNameNoInitials_NamedByPresenceAndActivity()
    {
        Element busy = default;
        Element plain = default;
        AvatarOptions options = new() { Presence = Signal.Create(PresenceStatus.Busy), Activity = Signal.Create(AvatarActivity.Active) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(busy = Fluent.Avatar(options), plain = Fluent.Avatar(new AvatarOptions())),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal("busy active", app.AccessibilityOf(busy).Name);
        Assert.Equal(string.Empty, app.AccessibilityOf(plain).Name);
    }

    /// <summary>
    /// Where the locale writes right to left, the two initials are swapped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with the locale he provided over an avatar of the name "Kat Larrson", and one of the size 16.
    ///
    /// Steps:
    /// - Pump; read both texts.
    ///
    /// Expected:
    /// - "LK", and "K" at the size 16.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_RightToLeftLocale_SwapsTheInitials()
    {
        Element wide = default;
        Element small = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Localization.Locale.Provide(Signal.Create(Locale.Parse("he")), () =>
                    Column(
                        wide = Fluent.Avatar(new AvatarOptions { Name = "Kat Larrson" }),
                        small = Fluent.Avatar(new AvatarOptions { Name = "Kat Larrson", Size = 16 })
                    )
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal("LK", app.Tree.Nodes.GetRef(First(app, First(app, wide.Node))).Text!.Text.ToString());
        Assert.Equal("K", app.Tree.Nodes.GetRef(First(app, First(app, small.Node))).Text!.Text.ToString());
    }

    /// <summary>
    /// With a presence, the badge sits at the bottom right corner, a circle about it is cut out of the avatar with Fluent's gap,
    /// and the avatar's name reads the presence after the name; both follow the presence and out of office.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an avatar of the name "Kat Larrson" at 32 and one at 64, each with a presence signal at
    ///   Available and an out-of-office signal at false.
    ///
    /// Steps:
    /// - Pump; read each badge's box, the cut of the box that holds the face, the badge's color and glyph, and the names. Set the
    ///   first's presence to Busy; pump; read again. Set its out of office; pump; read again.
    ///
    /// Expected:
    /// - At 32, a badge 10 at (22, 22) and a cut of (21, 21, 12, 12) with corners 6; at 64, a badge 20 at (44, 44) and a cut of
    ///   (42, 42, 24, 24) with corners 12; the badge colorPaletteLightGreenForeground3 with PresenceAvailable10Filled; named
    ///   "Kat Larrson available"; Busy: colorPaletteRedBackground3, PresenceBusy10Filled, "Kat Larrson busy"; out of office:
    ///   PresenceUnknown10Regular, "Kat Larrson busy out of office".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_Presence_BadgeAtTheCornerWithTheGapCut()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<PresenceStatus> status = Signal.Create(PresenceStatus.Available);
        Signal<bool> away = Signal.Create(false);
        Element small = default;
        Element large = default;
        AvatarOptions smallOptions = new()
        {
            Name = "Kat Larrson",
            Presence = status,
            OutOfOffice = away,
        };
        AvatarOptions largeOptions = new()
        {
            Name = "Kat Larrson",
            Size = 64,
            Presence = Signal.Create(PresenceStatus.Available),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(small = Fluent.Avatar(smallOptions), large = Fluent.Avatar(largeOptions)),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] parts = Children(app, small.Node);
        Assert.Equal((22f, 22f, 10f, 10f), Box(app, parts[1]));
        NodeClipOut cut = VisualOf(app, parts[0]).ClipOut!;
        Assert.Equal((new Rect(21, 21, 12, 12), new CornerRadii(6)), (cut.Box, cut.Radii));
        NodeHandle[] big = Children(app, large.Node);
        Assert.Equal((44f, 44f, 20f, 20f), Box(app, big[1]));
        NodeClipOut bigCut = VisualOf(app, big[0]).ClipOut!;
        Assert.Equal((new Rect(42, 42, 24, 24), new CornerRadii(12)), (bigCut.Box, bigCut.Radii));
        Assert.Equal((c.ColorPaletteLightGreenForeground3, Glyph(FluentIcons.PresenceAvailable10Filled)), Badge(app, parts[1]));
        Assert.Equal("Kat Larrson available", app.AccessibilityOf(small).Name);

        status.Set(PresenceStatus.Busy);
        _ = app.PumpAndSettle();
        Assert.Equal((c.ColorPaletteRedBackground3, Glyph(FluentIcons.PresenceBusy10Filled)), Badge(app, parts[1]));
        Assert.Equal("Kat Larrson busy", app.AccessibilityOf(small).Name);

        away.Set(true);
        _ = app.PumpAndSettle();
        Assert.Equal((c.ColorPaletteRedBackground3, Glyph(FluentIcons.PresenceUnknown10Regular)), Badge(app, parts[1]));
        Assert.Equal("Kat Larrson busy out of office", app.AccessibilityOf(small).Name);
    }

    /// <summary>
    /// Active, an avatar's ring of its color's ring color and its shadow lie 2 ring widths out from the face; inactive, they move
    /// back to the face along curveDecelerateMin over 500 ms with the ring's line keeping its width, and fade out, while the avatar
    /// shrinks to 0.875 and takes the opacity 0.8; the name reads the activity.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an avatar of the name "Mona Kane" at 32 with an activity signal at Active and the ring and shadow
    ///   look, and one at 72 with the shadow look.
    ///
    /// Steps:
    /// - Pump; read the first's layers, its halo's box and what the halo draws, and the name; read the second's halo. Set the
    ///   activity to Inactive; pump 0 ms, then 100 ms; read the root's drawn opacity; pump 150 ms; read what the halo draws and the
    ///   root's drawn scale; settle; read what the halo draws, the halo's opacity, the root's opacity and transform, and the name.
    ///
    /// Expected:
    /// - The halo and the face; the halo on the face's box, (0, 0), 32 x 32, drawing shadow8's ambient and key shadows and a ring of
    ///   the border 2 of colorBrandStroke1, all out to (-4, -4), 40 x 40, with corners 20; named "Mona Kane active"; the second's halo at (0, 0), 72 x 72,
    ///   drawing shadow28's at (0, 0), 72 x 72 and no ring. After 100 ms the opacity is 0.8 (durationFaster is 100 ms). After 250
    ///   ms the ring is still 2 wide and has moved in by 4 x curveDecelerateMin(0.5) on each side, its corners half its width; the
    ///   scale is still moving. Settled: the ring 2 wide at (0, 0), 32 x 32 with corners 16, the halo's opacity 0, the root at 0.8
    ///   and a scale of 0.875, named "Mona Kane inactive".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_Activity_RingKeepsItsWidthAsItMoves()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Signal<AvatarActivity> activity = Signal.Create(AvatarActivity.Active);
        Element ringed = default;
        Element shadowed = default;
        AvatarOptions ringOptions = new()
        {
            Name = "Mona Kane",
            Activity = activity,
            ActiveAppearance = AvatarActiveAppearance.RingShadow,
        };
        AvatarOptions shadowOptions = new()
        {
            Name = "Mona Kane",
            Size = 72,
            Activity = Signal.Create(AvatarActivity.Active),
            ActiveAppearance = AvatarActiveAppearance.Shadow,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(ringed = Fluent.Avatar(ringOptions), shadowed = Fluent.Avatar(shadowOptions)).Padding(8),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] layers = Children(app, ringed.Node);
        Assert.Equal(2, layers.Length);
        NodeHandle halo = layers[0];
        Assert.Equal((0f, 0f, 32f, 32f), Box(app, halo));
        (List<ShadowCommand> shadows, List<ShapeCommand> rings) = DrawHalo(app, halo);
        Assert.Equal([Cast(theme.Shadows.Shadow8.Ambient, -4, 40), Cast(theme.Shadows.Shadow8.Key, -4, 40)], shadows);
        ShapeCommand ring = Assert.Single(rings);
        Assert.Equal((-4f, -4f, 40f, 40f), (ring.X, ring.Y, ring.Width, ring.Height));
        Assert.Equal(
            (new BorderWidths(2, 2, 2, 2), theme.Colors.ColorBrandStroke1, new CornerRadii(20)),
            (ring.BorderWidths, ring.BorderColor, ring.Radii)
        );
        Assert.Equal("Mona Kane active", app.AccessibilityOf(ringed).Name);
        NodeHandle shadow = First(app, shadowed.Node);
        Assert.Equal((0f, 0f, 72f, 72f), Box(app, shadow));
        (List<ShadowCommand> cast, List<ShapeCommand> none) = DrawHalo(app, shadow);
        Assert.Equal([Cast(theme.Shadows.Shadow28.Ambient, 0, 72), Cast(theme.Shadows.Shadow28.Key, 0, 72)], cast);
        Assert.Empty(none);

        activity.Set(AvatarActivity.Inactive);
        app.Pump(TimeSpan.Zero);
        app.Pump(TimeSpan.FromMilliseconds(100));
        float earlyOpacity = Shown(app, ringed.Node).Opacity;
        app.Pump(TimeSpan.FromMilliseconds(150));
        ShapeCommand middle = Assert.Single(DrawHalo(app, halo).Rings);
        float middleScale = Shown(app, ringed.Node).Transform.GetValueOrDefault(Matrix3x2.Identity).M11;
        _ = app.PumpAndSettle();

        Assert.Equal(0.8f, earlyOpacity, 0.01f);
        float inside = 4 * FluentMotion.CurveDecelerateMin.Transform(0.5f);
        Assert.Equal(new BorderWidths(2, 2, 2, 2), middle.BorderWidths);
        Assert.Equal(40 - (2 * inside), middle.Width, 1f);
        Assert.Equal(20 - inside, middle.Radii.TopLeft, 0.01f);
        Assert.InRange(middleScale, 0.876f, 0.999f);
        ShapeCommand rest = Assert.Single(DrawHalo(app, halo).Rings);
        Assert.Equal((0f, 0f, 32f, 32f), (rest.X, rest.Y, rest.Width, rest.Height));
        Assert.Equal((new BorderWidths(2, 2, 2, 2), new CornerRadii(16)), (rest.BorderWidths, rest.Radii));
        Assert.Equal(0f, VisualOf(app, halo).Opacity);
        Assert.Equal(0.8f, VisualOf(app, ringed.Node).Opacity);
        Assert.Equal(Matrix3x2.CreateScale(0.875f), VisualOf(app, ringed.Node).Transform);
        Assert.Equal("Mona Kane inactive", app.AccessibilityOf(ringed).Name);
    }

    /// <summary>
    /// A theme whose ring width differs moves the margin with the ring: the ring is drawn 2 ring widths out from the face, of the
    /// width of the theme it is drawn at.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an avatar at 32 with the activity Active (the ring look) under a theme signal of the light theme.
    ///
    /// Steps:
    /// - Pump; set the theme to the light one with StrokeWidthThick 3; pump; read what the halo draws.
    ///
    /// Expected:
    /// - The ring at (-6, -6), 44 x 44, 3 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_ThemeChange_MarginTakesTheNewRingWidth()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Signal<FluentTheme> theme = Signal.Create(light);
        Element avatar = default;
        AvatarOptions options = new() { Name = "Mona Kane", Activity = Signal.Create(AvatarActivity.Active) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(FluentTheme.Current.Provide(theme, () => avatar = Fluent.Avatar(options))).Padding(8),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        FluentStrokeWidths strokes = light.Sizes.StrokeWidths with { StrokeWidthThick = 3 };
        theme.Set(light with { Sizes = light.Sizes with { StrokeWidths = strokes } });
        _ = app.PumpAndSettle();

        ShapeCommand ring = Assert.Single(DrawHalo(app, First(app, avatar.Node)).Rings);
        Assert.Equal((-6f, -6f, 44f, 44f), (ring.X, ring.Y, ring.Width, ring.Height));
        Assert.Equal(new BorderWidths(3, 3, 3, 3), ring.BorderWidths);
    }

    /// <summary>
    /// Where the OS asks for less motion, an avatar takes its inactive look at once, its ring back at the face.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with reduced motion, of an avatar at 32 with an activity signal at Active (the ring look).
    ///
    /// Steps:
    /// - Pump; set the activity to Inactive; pump one frame; read the drawn opacity and scale and what the halo draws.
    ///
    /// Expected:
    /// - 0.8 and 0.875; the ring at (0, 0), 32 x 32, on the face.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_ReducedMotion_ChangesAtOnce()
    {
        Signal<AvatarActivity> activity = Signal.Create(AvatarActivity.Active);
        Element avatar = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(avatar = Fluent.Avatar(new AvatarOptions { Name = "Mona Kane", Activity = activity })),
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        _ = app.PumpAndSettle();

        activity.Set(AvatarActivity.Inactive);
        app.Pump(TimeSpan.FromMilliseconds(16));
        Assert.Equal(0.8f, Shown(app, avatar.Node).Opacity, 0.001f);
        Assert.Equal(0.875f, Shown(app, avatar.Node).Transform!.Value.M11, 0.001f);
        ShapeCommand ring = Assert.Single(DrawHalo(app, First(app, avatar.Node)).Rings);
        Assert.Equal((0f, 0f, 32f, 32f), (ring.X, ring.Y, ring.Width, ring.Height));
    }

    /// <summary>
    /// The frames of the ring's and the shadow's move, and of the inactive shrink, allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an avatar with an activity signal at Active and the ring and shadow look, pumped. The activity
    ///   goes from Active to Inactive, Active, and Unset in turn: the ring, the shadow, and their opacity move, and the avatar's
    ///   scale with its initials shrinks to 0.875 and grows back. Its text is drawn at the step 1 while the scale moves (row R13,
    ///   Issue #1397), so a scale of each frame adds no glyph.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 100 runs: before each, unmeasured, set the next activity and pump 16 ms
    ///   (the frame that starts the move); the run pumps 16 ms, a frame of the move.
    ///
    /// Expected:
    /// - 0 bytes in every window; the runs presented frames.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_RingFrames_AllocateNothing()
    {
        Signal<AvatarActivity> activity = Signal.Create(AvatarActivity.Active);
        AvatarOptions options = new()
        {
            Name = "Mona Kane",
            Activity = activity,
            ActiveAppearance = AvatarActiveAppearance.RingShadow,
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Fluent.Avatar(options)), Options(Light));
        _ = app.PumpAndSettle();
        int presented = 0;
        int turn = 0;

        int runs = PerformanceAssert.DoesNotAllocate(
            100,
            _ =>
            {
                activity.Set(Cycle[++turn % Cycle.Length]);
                app.Pump(TimeSpan.FromMilliseconds(16));
                presented = app.PresentCount;
            },
            _ => app.Pump(TimeSpan.FromMilliseconds(16))
        );

        Assert.True(app.PresentCount > presented);
        Assert.True(runs >= 100);
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// An avatar's image covers it once read; while it is read and when it cannot be read, the initials show in its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A decode that waits for the test and then gives an image of 8 x 8; a wrapped app, light, of an avatar of the name
    ///   "Kat Larrson" with an image, and one with an image the decode fails on.
    ///
    /// Steps:
    /// - Pump; read the first image node's child's text; let the decode go; settle; read whether the image node has a child; read
    ///   the second's.
    ///
    /// Expected:
    /// - "KL" while it is read; no child once read; "KL" for the failed one; the image node 32 x 32.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Avatar_Image_InitialsWhileReadAndOnError()
    {
        using var gate = new ManualResetEventSlim();
        ImageSource good = ImageSource.FromBytes(new byte[] { 1 });
        ImageSource bad = ImageSource.FromBytes(new byte[] { 2 });
        ImageDecodeQueue.DecodeForTests = (source, width, height) =>
        {
            if (source.Equals(bad))
            {
                return default;
            }

            // The decode of the process is replaced: the images of the tests that run beside this one are decoded as they are.
            if (!source.Equals(good))
            {
                return ImageDecodeQueue.DecodeSource(source, width, height);
            }

            _ = gate.Wait(TimeSpan.FromSeconds(10));
            return new ImageResult(new byte[8 * 8 * 4], 8, 8);
        };
        try
        {
            Element pictured = default;
            Element broken = default;
            await using HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Column(
                        pictured = Fluent.Avatar(new AvatarOptions { Name = "Kat Larrson", Image = good }),
                        broken = Fluent.Avatar(new AvatarOptions { Name = "Kat Larrson", Image = bad })
                    ),
                Options(Light)
            );
            _ = app.PumpAndSettle();

            NodeHandle image = First(app, First(app, pictured.Node));
            Assert.Equal((0f, 0f, 32f, 32f), Box(app, image));
            Assert.Equal("KL", app.Tree.Nodes.GetRef(First(app, First(app, image))).Text!.Text.ToString());
            gate.Set();
            for (int i = 0; i < 200 && !First(app, image).IsNone; i++)
            {
                await Task.Delay(10);
                _ = app.PumpAndSettle();
            }

            Assert.True(First(app, image).IsNone);
            NodeHandle failed = First(app, First(app, broken.Node));
            Assert.Equal("KL", app.Tree.Nodes.GetRef(First(app, First(app, failed))).Text!.Text.ToString());
        }
        finally
        {
            ImageDecodeQueue.DecodeForTests = null;
        }
    }

    /// <summary>
    /// A presence badge alone is a circle of its size on its background, an image named by the presence and "out of office" after
    /// another presence out of office, following both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a badge of a presence signal at Away with the default size, and a tiny one of OutOfOffice with an
    ///   out-of-office signal at true.
    ///
    /// Steps:
    /// - Pump; read the first's box, background's box and color, color, glyph, and name. Set its out of office; pump; read the
    ///   name. Read the second's box, background's box, and name.
    ///
    /// Expected:
    /// - 16 x 16, the background at (1, 1) 14 x 14 of colorNeutralBackground1 with corners 7, colorPaletteMarigoldBackground3,
    ///   PresenceAway16Filled, an Image named "away"; then "away out of office"; the tiny one 6 x 6, its background at (0, 0)
    ///   6 x 6, named "out of office".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PresenceBadge_Alone_IsAnImageOfThePresence()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Signal<bool> away = Signal.Create(false);
        Element medium = default;
        Element tiny = default;
        PresenceBadgeOptions tinyOptions = new() { Size = PresenceBadgeSize.Tiny, OutOfOffice = Signal.Create(true) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    medium = Fluent.PresenceBadge(Signal.Create(PresenceStatus.Away), new PresenceBadgeOptions { OutOfOffice = away }),
                    tiny = Fluent.PresenceBadge(Signal.Create(PresenceStatus.OutOfOffice), tinyOptions)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal((16f, 16f), (app.Tree.GetRect(medium.Node).Width, app.Tree.GetRect(medium.Node).Height));
        NodeHandle back = First(app, medium.Node);
        Assert.Equal((1f, 1f, 14f, 14f), Box(app, back));
        Assert.Equal((Paint?)c.ColorNeutralBackground1, VisualOf(app, back).Background);
        Assert.Equal(new CornerRadii(7), VisualOf(app, back).Radii);
        Assert.Equal((c.ColorPaletteMarigoldBackground3, Glyph(FluentIcons.PresenceAway16Filled)), Badge(app, medium.Node));
        AccessibilityNodeInfo node = app.AccessibilityOf(medium);
        Assert.Equal((SemanticsRole.Image, "away"), (node.Role, node.Name));

        away.Set(true);
        _ = app.PumpAndSettle();
        Assert.Equal("away out of office", app.AccessibilityOf(medium).Name);
        Assert.Equal((6f, 6f), (app.Tree.GetRect(tiny.Node).Width, app.Tree.GetRect(tiny.Node).Height));
        Assert.Equal((0f, 0f, 6f, 6f), Box(app, First(app, tiny.Node)));
        Assert.Equal("out of office", app.AccessibilityOf(tiny).Name);
    }

    /// <summary>
    /// A persona places its avatar and its lines after, before, or below each other with the size's room, in Fluent's text styles,
    /// the second line moved up by 2; it adds no role.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of three medium personas of the name "Kat Larrson" and the second line "Designer": after, before,
    ///   and below; and a huge one after.
    ///
    /// Steps:
    /// - Pump; read each one's avatar's and lines' boxes, the lines' styles and colors, and the first's accessibility role.
    ///
    /// Expected:
    /// - After: the avatar 32 at (0, 0), the lines from x 40 (8 after it), the first 20 high in Body1 and colorNeutralForeground1,
    ///   the second at y 18 in Caption1 and colorNeutralForeground2; before: the lines first, each ending where the column ends, the
    ///   avatar 8 after them; below: the avatar centered over the lines with 8 under it, the lines centered; huge: the avatar 56, the
    ///   lines 12 after it, the first in Subtitle2 and the second in Body1; the persona is not in the accessibility tree (it has no role).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Persona_EachPosition_PlacesTheAvatarAndTheLines()
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTypography type = theme.Typography;
        var personas = new Element[4];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                PersonaOptions kat = new() { Name = "Kat Larrson", SecondaryText = "Designer" };
                personas[0] = Fluent.Persona(kat);
                personas[1] = Fluent.Persona(kat with { TextPosition = PersonaTextPosition.Before });
                personas[2] = Fluent.Persona(kat with { TextPosition = PersonaTextPosition.Below });
                personas[3] = Fluent.Persona(kat with { Size = PersonaSize.Huge });
                return Column(personas).AlignItems(AlignItems.FlexStart).Gap(8);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        // After.
        NodeHandle[] after = Children(app, personas[0].Node);
        Assert.Equal((0f, 0f, 32f, 32f), Box(app, after[0]));
        Rect column = app.Tree.GetRect(after[1]);
        Assert.Equal(40f, column.X);
        NodeHandle[] lines = Children(app, after[1]);
        Rect primary = app.Tree.GetRect(lines[0]);
        Rect secondary = app.Tree.GetRect(lines[1]);
        Assert.Equal((0f, type.Body1.LineHeight), (primary.Y, primary.Height));
        Assert.Equal(primary.Height - 2, secondary.Y);
        Assert.Equal(type.Body1.FontSize, app.Tree.TextStyleOf(lines[0]).Size);
        Assert.Equal(type.Caption1.FontSize, app.Tree.TextStyleOf(lines[1]).Size);
        Assert.Equal(theme.Colors.ColorNeutralForeground1, app.Tree.Nodes.GetRef(lines[0]).Text!.Color);
        Assert.Equal(theme.Colors.ColorNeutralForeground2, app.Tree.Nodes.GetRef(lines[1]).Text!.Color);
        _ = Assert.Throws<InvalidOperationException>(() => app.AccessibilityOf(personas[0]));

        // Before.
        NodeHandle[] before = Children(app, personas[1].Node);
        Rect texts = app.Tree.GetRect(before[0]);
        Rect avatar = app.Tree.GetRect(before[1]);
        Assert.Equal(texts.X + texts.Width + 8, avatar.X);
        NodeHandle[] beforeLines = Children(app, before[0]);
        Assert.All(beforeLines, l => Assert.Equal(texts.Width, app.Tree.GetRect(l).X + app.Tree.GetRect(l).Width, 0.01f));

        // Below.
        NodeHandle[] below = Children(app, personas[2].Node);
        Rect top = app.Tree.GetRect(below[0]);
        Rect under = app.Tree.GetRect(below[1]);
        Rect whole = app.Tree.GetRect(personas[2].Node);
        Assert.Equal((whole.Width - 32) / 2, top.X, 0.01f);
        Assert.Equal(40f, under.Y);
        foreach (NodeHandle line in Children(app, below[1]))
        {
            Rect r = app.Tree.GetRect(line);
            Assert.Equal((under.Width - r.Width) / 2, r.X, 0.01f);
        }

        // Huge.
        NodeHandle[] huge = Children(app, personas[3].Node);
        Assert.Equal((56f, 56f), (app.Tree.GetRect(huge[0]).Width, app.Tree.GetRect(huge[0]).Height));
        Assert.Equal(68f, app.Tree.GetRect(huge[1]).X);
        NodeHandle[] hugeLines = Children(app, huge[1]);
        Assert.Equal(type.Subtitle2.FontSize, app.Tree.TextStyleOf(hugeLines[0]).Size);
        Assert.Equal(type.Body1.FontSize, app.Tree.TextStyleOf(hugeLines[1]).Size);
    }

    /// <summary>
    /// A persona of a presence alone shows the badge in the avatar's place: at the start it is centered on the first line with the
    /// small size's room of 6, and at the center it is centered on the lines; the presence reaches an avatar's badge otherwise.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a small persona of the name "Kat Larrson", the second line "Designer", and the presence Busy alone;
    ///   the same centered; a medium one with the avatar and the presence Busy; and the same whose avatar's settings give the
    ///   presence Away and the name "Kat".
    ///
    /// Steps:
    /// - Pump; read the first's badge's box and its holder's, and its lines' x; read the second's badge's y and the lines' height;
    ///   read the third's and the fourth's avatars' names.
    ///
    /// Expected:
    /// - The first's badge 10 across centered in a holder of Body1's line height, the lines 6 after the holder; the second's badge
    ///   centered on the lines; the third's avatar named "Kat Larrson busy"; the fourth's "Kat away" (the avatar's own settings
    ///   come first, as Fluent's slot props over its default props).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Persona_PresenceOnly_BadgeOnTheFirstLine()
    {
        FluentTypography type = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Typography;
        var personas = new Element[4];
        AvatarOptions own = new() { Name = "Kat", Presence = Signal.Create(PresenceStatus.Away) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                PersonaOptions kat = new()
                {
                    Name = "Kat Larrson",
                    SecondaryText = "Designer",
                    Presence = Signal.Create(PresenceStatus.Busy),
                    PresenceOnly = true,
                    Size = PersonaSize.Small,
                };
                personas[0] = Fluent.Persona(kat);
                personas[1] = Fluent.Persona(kat with { TextAlignment = PersonaTextAlignment.Center });
                personas[2] = Fluent.Persona(kat with { PresenceOnly = false, Size = PersonaSize.Medium });
                personas[3] = Fluent.Persona(kat with { PresenceOnly = false, Size = PersonaSize.Medium, Avatar = own });
                return Column(personas).AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] start = Children(app, personas[0].Node);
        Rect holder = app.Tree.GetRect(start[0]);
        Assert.Equal(type.Body1.LineHeight, holder.Height);
        Rect badge = app.Tree.GetRect(First(app, start[0]));
        Assert.Equal((10f, (holder.Height - 10) / 2), (badge.Width, badge.Y));
        Assert.Equal(holder.X + holder.Width + 6, app.Tree.GetRect(start[1]).X);

        NodeHandle[] center = Children(app, personas[1].Node);
        Rect centered = app.Tree.GetRect(center[0]);
        Rect lines = app.Tree.GetRect(center[1]);
        Assert.Equal(lines.Y + ((lines.Height - 10) / 2), centered.Y, 0.01f);

        NodeHandle avatar = First(app, personas[2].Node);
        Assert.Equal("Kat Larrson busy", app.AccessibilityOf(new Element(app.Tree, avatar)).Name);
        Assert.Equal("Kat away", app.AccessibilityOf(new Element(app.Tree, First(app, personas[3].Node))).Name);
    }

    /// <summary>
    /// A size the avatar's settings give wins over the persona's, as Fluent's avatar props win over the default props its persona
    /// gives (usePersona.ts lines 43 to 52); with none given, the persona's size chooses the avatar's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of three personas of the name "Kat Larrson": medium with avatar settings of the size 48, medium with
    ///   avatar settings that give no size, and large with no avatar settings.
    ///
    /// Steps:
    /// - Pump; read each avatar's box.
    ///
    /// Expected:
    /// - 48 x 48, 32 x 32 (medium's), and 36 x 36 (large's).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Persona_AvatarSize_GivenWinsElseThePersonas()
    {
        var personas = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                PersonaOptions kat = new() { Name = "Kat Larrson" };
                personas[0] = Fluent.Persona(kat with { Avatar = new AvatarOptions { Size = 48 } });
                personas[1] = Fluent.Persona(kat with { Avatar = new AvatarOptions() });
                personas[2] = Fluent.Persona(kat with { Size = PersonaSize.Large });
                return Column(personas).AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal([(48f, 48f), (32f, 32f), (36f, 36f)], Array.ConvertAll(personas, p =>
            {
                Rect box = app.Tree.GetRect(First(app, p.Node));
                return (box.Width, box.Height);
            }));
    }

    /// <summary>
    /// The name, the presence, and the out-of-office flag the avatar's settings give win over the persona's, as Fluent's avatar
    /// props win over the default props its persona gives (usePersona.ts lines 43 to 52); the persona's out-of-office flag goes
    /// with the persona's presence only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of four medium personas of the name "Kat Larrson" and the presence Busy: with avatar settings of the
    ///   name "Kat"; out of office, with avatar settings of the presence Away; out of office, with avatar settings that give no
    ///   presence; and with avatar settings of the presence Away, out of office.
    ///
    /// Steps:
    /// - Pump; read each avatar's name.
    ///
    /// Expected:
    /// - "Kat busy", "Kat Larrson away", "Kat Larrson busy out of office", and "Kat Larrson away out of office".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Persona_AvatarSettings_WinOverThePersonas()
    {
        var personas = new Element[4];
        IReadOnlySignal<PresenceStatus> away = Signal.Create(PresenceStatus.Away);
        IReadOnlySignal<bool> outOfOffice = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                PersonaOptions kat = new() { Name = "Kat Larrson", Presence = Signal.Create(PresenceStatus.Busy) };
                PersonaOptions gone = kat with { OutOfOffice = outOfOffice };
                personas[0] = Fluent.Persona(kat with { Avatar = new AvatarOptions { Name = "Kat" } });
                personas[1] = Fluent.Persona(gone with { Avatar = new AvatarOptions { Presence = away } });
                personas[2] = Fluent.Persona(gone with { Avatar = new AvatarOptions() });
                personas[3] = Fluent.Persona(
                    kat with
                    {
                        Avatar = new AvatarOptions { Presence = away, OutOfOffice = outOfOffice },
                    }
                );
                return Column(personas).AlignItems(AlignItems.FlexStart);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(
            ["Kat busy", "Kat Larrson away", "Kat Larrson busy out of office", "Kat Larrson away out of office"],
            Array.ConvertAll(personas, p => app.AccessibilityOf(new Element(app.Tree, First(app, p.Node))).Name)
        );
    }

    /// <summary>
    /// The settings are checked: a size that is not one of Fluent's, an enum's value out of its enum, and a persona of a presence
    /// alone with no presence.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, whose root makes each wrong part in a try.
    ///
    /// Steps:
    /// - Pump; read the exceptions' types.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for the size 30, the shape, the color, the active look, the badge's size, the persona's size,
    ///   text position, and alignment; ArgumentException for the presence alone with none; ArgumentNullException for no options.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Settings_Wrong_Throw()
    {
        var thrown = new List<Type>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                void Try(Action make)
                {
                    try
                    {
                        make();
                    }
                    catch (Exception e)
                    {
                        thrown.Add(e.GetType());
                    }
                }

                Try(() => Fluent.Avatar(new AvatarOptions { Size = 30 }));
                Try(() => Fluent.Avatar(new AvatarOptions { Shape = (AvatarShape)2 }));
                Try(() => Fluent.Avatar(new AvatarOptions { Color = (AvatarColor)33 }));
                Try(() => Fluent.Avatar(new AvatarOptions { ActiveAppearance = (AvatarActiveAppearance)3 }));
                Try(() => Fluent.PresenceBadge(Signal.Create(PresenceStatus.Busy), new PresenceBadgeOptions { Size = (PresenceBadgeSize)6 }));
                Try(() => Fluent.Persona(new PersonaOptions { Size = (PersonaSize)6 }));
                Try(() => Fluent.Persona(new PersonaOptions { TextPosition = (PersonaTextPosition)3 }));
                Try(() => Fluent.Persona(new PersonaOptions { TextAlignment = (PersonaTextAlignment)2 }));
                Try(() => Fluent.Persona(new PersonaOptions { PresenceOnly = true }));
                Try(() => Fluent.Avatar(null!));
                return Column();
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(
            [.. Enumerable.Repeat(typeof(ArgumentOutOfRangeException), 8), typeof(ArgumentException), typeof(ArgumentNullException)],
            thrown
        );
    }

    /// <summary>
    /// The avatars, badges, and personas match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 640 x 360 with WARP: a row of avatars (neutral initials, brand, colorful, the icon, a square, and the
    ///   sizes 16, 24, 48, and 72); a row with the 8 presences on avatars of 32 and one out of office; a row of an active ring, an
    ///   active shadow, an active ring and shadow, and an inactive avatar; the 6 badge sizes alone; personas after, before, and
    ///   below, and one of a presence alone. The OS's appearance is light, dark, or Windows' black high-contrast theme.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-people-light.png, fluent-people-dark.png, or fluent-people-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-people-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-people-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-people-high-contrast.png")]
    public async Task People_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element Of(AvatarOptions options) => Fluent.Avatar(options);
                PresenceStatus[] statuses =
                [
                    PresenceStatus.Available,
                    PresenceStatus.Away,
                    PresenceStatus.Busy,
                    PresenceStatus.DoNotDisturb,
                    PresenceStatus.Offline,
                    PresenceStatus.OutOfOffice,
                    PresenceStatus.Blocked,
                    PresenceStatus.Unknown,
                ];
                var presences = new List<Element>();
                foreach (PresenceStatus status in statuses)
                {
                    presences.Add(Of(new AvatarOptions { Name = "Mona Kane", Presence = Signal.Create(status) }));
                }

                presences.Add(
                    Of(
                        new AvatarOptions
                        {
                            Name = "Mona Kane",
                            Presence = Signal.Create(PresenceStatus.Available),
                            OutOfOffice = Signal.Create(true),
                        }
                    )
                );
                var badges = new List<Element>();
                for (PresenceBadgeSize size = PresenceBadgeSize.Tiny; size <= PresenceBadgeSize.ExtraLarge; size++)
                {
                    badges.Add(Fluent.PresenceBadge(Signal.Create(PresenceStatus.Available), new PresenceBadgeOptions { Size = size }));
                }

                PersonaOptions kat = new()
                {
                    Name = "Kat Larrson",
                    SecondaryText = "Designer",
                    Presence = Signal.Create(PresenceStatus.Available),
                    Avatar = new AvatarOptions { Color = AvatarColor.Colorful },
                };
                return Column(
                        Row(
                                Of(new AvatarOptions { Name = "Kat Larrson" }),
                                Of(new AvatarOptions { Name = "Kat Larrson", Color = AvatarColor.Brand }),
                                Of(new AvatarOptions { Name = "Kat Larrson", Color = AvatarColor.Colorful }),
                                Of(new AvatarOptions()),
                                Of(
                                    new AvatarOptions
                                    {
                                        Name = "Ada Lovelace",
                                        Shape = AvatarShape.Square,
                                        Color = AvatarColor.Colorful,
                                    }
                                ),
                                Of(
                                    new AvatarOptions
                                    {
                                        Name = "Ada Lovelace",
                                        Size = 16,
                                        Color = AvatarColor.Colorful,
                                    }
                                ),
                                Of(
                                    new AvatarOptions
                                    {
                                        Name = "Ada Lovelace",
                                        Size = 24,
                                        Color = AvatarColor.Colorful,
                                    }
                                ),
                                Of(
                                    new AvatarOptions
                                    {
                                        Name = "Ada Lovelace",
                                        Size = 48,
                                        Color = AvatarColor.Colorful,
                                    }
                                ),
                                Of(
                                    new AvatarOptions
                                    {
                                        Name = "Ada Lovelace",
                                        Size = 72,
                                        Color = AvatarColor.Colorful,
                                        Presence = Signal.Create(PresenceStatus.Busy),
                                    }
                                )
                            )
                            .Gap(12)
                            .AlignItems(AlignItems.Center),
                        Row([.. presences]).Gap(12),
                        Row(
                                Of(new AvatarOptions { Name = "Grace Hopper", Activity = Signal.Create(AvatarActivity.Active) }),
                                Of(
                                    new AvatarOptions
                                    {
                                        Name = "Grace Hopper",
                                        Activity = Signal.Create(AvatarActivity.Active),
                                        ActiveAppearance = AvatarActiveAppearance.Shadow,
                                    }
                                ),
                                Of(
                                    new AvatarOptions
                                    {
                                        Name = "Grace Hopper",
                                        Activity = Signal.Create(AvatarActivity.Active),
                                        ActiveAppearance = AvatarActiveAppearance.RingShadow,
                                        Presence = Signal.Create(PresenceStatus.Available),
                                    }
                                ),
                                Of(new AvatarOptions { Name = "Grace Hopper", Activity = Signal.Create(AvatarActivity.Inactive) })
                            )
                            .Gap(16)
                            .Padding(4),
                        Row([.. badges]).Gap(12).AlignItems(AlignItems.Center),
                        Row(
                                Fluent.Persona(kat),
                                Fluent.Persona(kat with { TextPosition = PersonaTextPosition.Before }),
                                Fluent.Persona(kat with { TextPosition = PersonaTextPosition.Below }),
                                Fluent.Persona(kat with { PresenceOnly = true })
                            )
                            .Gap(24)
                            .AlignItems(AlignItems.FlexStart)
                    )
                    .Padding(16)
                    .Gap(16)
                    .AlignItems(AlignItems.FlexStart);
            },
            Options(os) with
            {
                Width = 640,
                Height = 360,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static string Reverse(string text)
    {
        var runes = text.EnumerateRunes().ToList();
        runes.Reverse();
        return string.Concat(runes.Select(r => r.ToString()));
    }

    private static string First(string text) => text.Length == 0 ? string.Empty : text.EnumerateRunes().First().ToString();

    private static string Glyph(IconGlyph glyph) => char.ConvertFromUtf32(glyph.CodePoint);

    // A badge's color and the glyph its icon draws.
    private static (Color Color, string Glyph) Badge(HeadlessApp app, NodeHandle badge) =>
        (VisualOf(app, badge).Foreground!.Value, app.Tree.Nodes.GetRef(Children(app, badge)[1]).Text!.Text.ToString());

    private static (float X, float Y, float Width, float Height) Box(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        return (rect.X, rect.Y, rect.Width, rect.Height);
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeHandle[] Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle child = First(app, node); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            children.Add(child);
        }

        return [.. children];
    }

    // The opacity and the transform a node is drawn with now, its transitions applied.
    private static (float Opacity, Matrix3x2? Transform) Shown(HeadlessApp app, NodeHandle node)
    {
        NodeVisual visual = VisualOf(app, node);
        Paint? background = visual.Background;
        Paint? borderPaint = visual.BorderPaint;
        Color? foreground = visual.Foreground;
        float opacity = visual.Opacity;
        Matrix3x2? transform = visual.Transform;
        CornerRadii radii = visual.Radii;
        BoxShadow? shadow = visual.Shadow;
        visual.Transitions?.Apply(
            app.Frames.FrameTime,
            ref background,
            ref borderPaint,
            ref foreground,
            ref opacity,
            ref transform,
            ref radii,
            ref shadow
        );
        return (opacity, transform);
    }

    // What a halo's draw function draws, in the halo's own box: its shadows and its rings.
    private static (List<ShadowCommand> Shadows, List<ShapeCommand> Rings) DrawHalo(HeadlessApp app, NodeHandle halo)
    {
        Rect box = app.Tree.GetRect(halo);
        var list = new DisplayList();
        list.Reset(1);
        VisualOf(app, halo).Draw!(new DrawingContext(list, halo), new Rect(0, 0, box.Width, box.Height));
        var shadows = new List<ShadowCommand>();
        var rings = new List<ShapeCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.Shadow:
                    shadows.Add(reader.ReadShadow());
                    break;
                case CommandTag.Shape:
                    rings.Add(reader.ReadShape());
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return (shadows, rings);
    }

    // The shadow command a box shadow makes for a square box at an offset and of a side.
    private static ShadowCommand Cast(BoxShadow shadow, float at, float side)
    {
        var list = new DisplayList();
        list.Reset(1);
        list.DrawShadow(at, at, side, side, new CornerRadii(side / 2), shadow);
        DisplayListReader reader = list.GetReader();
        _ = reader.TryNext(out _);
        return reader.ReadShadow();
    }

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;
}
