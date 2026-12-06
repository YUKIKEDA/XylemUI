namespace XylemUI.Theme.Fluent.Tests;

// The text and the background a Fluent button draws in each state it can be in (design §13.1, "ハイコントラストの上書き"): the
// looks laid over each other in Core's order (WindowFrames.DrawResolved: checked, hovered, pressed, open, focus visible, disabled),
// a background that lets the window through taken over the window's color, and the contrast of the two by WCAG 2.2's formula.
public sealed class FluentButtonContrastTests
{
    // WCAG 2.2's smallest contrast of normal text (1.4.3); a disabled button's text is exempt there, but high contrast keeps it.
    private const double TextContrast = 4.5;

    // WCAG 2.2's smallest contrast of a part of the interface against what is next to it (1.4.11), for the focus indicator.
    private const double PartContrast = 3;

    // The states a button's node can be in together: a toggle button's take the checked ones, a drop-down button's the open ones.
    private static readonly PseudoState[] Plain =
    [
        PseudoState.None,
        PseudoState.Hovered,
        PseudoState.Hovered | PseudoState.Pressed,
        PseudoState.FocusVisible,
        PseudoState.Hovered | PseudoState.FocusVisible,
        PseudoState.Hovered | PseudoState.Pressed | PseudoState.FocusVisible,
        PseudoState.Disabled,
    ];

    private static readonly PseudoState[] Checks =
    [
        PseudoState.Checked,
        PseudoState.Checked | PseudoState.Hovered,
        PseudoState.Checked | PseudoState.Hovered | PseudoState.Pressed,
        PseudoState.Checked | PseudoState.FocusVisible,
        PseudoState.Checked | PseudoState.Hovered | PseudoState.FocusVisible,
        PseudoState.Checked | PseudoState.Hovered | PseudoState.Pressed | PseudoState.FocusVisible,
        PseudoState.Checked | PseudoState.Disabled,
    ];

    private static readonly PseudoState[] Opens =
    [
        PseudoState.Open,
        PseudoState.Open | PseudoState.Hovered,
        PseudoState.Open | PseudoState.Pressed,
        PseudoState.Open | PseudoState.FocusVisible,
        PseudoState.Open | PseudoState.Disabled,
    ];

    // The five appearances and the hyperlink button's look (null).
    private static readonly ButtonAppearance?[] Appearances =
    [
        ButtonAppearance.Standard,
        ButtonAppearance.Primary,
        ButtonAppearance.Outline,
        ButtonAppearance.Subtle,
        ButtonAppearance.Transparent,
        null,
    ];

    /// <summary>
    /// Gets Windows 11's four contrast themes (Settings, Accessibility, Contrast themes), by name.
    /// </summary>
    public static TheoryData<string> ContrastThemes => new("Aquatic", "Desert", "Dusk", "Night sky");

    /// <summary>
    /// In each of Windows 11's contrast themes, every appearance's and the hyperlink button's text keeps 4.5:1 against the
    /// background under it in every state: at rest, hovered, pressed, focus visible, disabled, checked with each of those, and
    /// open, hovered and pressed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A high-contrast theme of the named OS colors.
    ///
    /// Steps:
    /// - For each appearance and the hyperlink button, lay the looks of each state over the button's own in Core's order; take a
    ///   background that is not opaque over the window's color; compute the contrast of the text's color with it.
    ///
    /// Expected:
    /// - Every pair is at least 4.5:1. Before row B1's fifth PR's review, the outline, subtle, and transparent buttons' hovered and
    ///   pressed looks drew Highlight on Highlight (1:1), and an open outline button HighlightText on the window.
    /// </remarks>
    /// <param name="name">The name of the contrast theme.</param>
    [Theory]
    [MemberData(nameof(ContrastThemes))]
    public void HighContrast_EveryState_KeepsTheTextReadable(string name)
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, Windows(name));

        Assert.Empty(Unreadable(theme, includeDisabled: true));
    }

    /// <summary>
    /// In each of Windows 11's contrast themes, the focus indicator is seen on every face it lies on: its border or one of its
    /// ring's two colors keeps 3:1 against the face, on Canvas, on a primary, checked, or open button's Highlight, and on a hovered
    /// one's HighlightText (PR #1072's review, N1; question 8 of row B1's fifth PR).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A high-contrast theme of the named OS colors.
    ///
    /// Steps:
    /// - For each appearance and the hyperlink button, and each state with focus visible but not disabled, lay the looks over each
    ///   other as in the test of the text; take the border, the ring, and the ring's inside color, and compare each with the face.
    ///
    /// Expected:
    /// - In every state one of them is at least 3:1. Before the review the border and the ring were both Highlight, which vanished
    ///   on a face of Highlight.
    /// </remarks>
    /// <param name="name">The name of the contrast theme.</param>
    [Theory]
    [MemberData(nameof(ContrastThemes))]
    public void HighContrast_FocusVisible_IsSeenOnEveryFace(string name)
    {
        FluentTheme theme = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, Windows(name));
        Color window = theme.Colors.ColorNeutralBackground1;
        var unseen = new List<string>();

        foreach (ButtonAppearance? appearance in Appearances)
        {
            ButtonLooks look = ButtonLooks.Of(theme, appearance);
            IEnumerable<PseudoState> states = appearance is null ? Plain : [.. Plain, .. Checks, .. Opens];
            foreach (PseudoState state in states)
            {
                if ((state & PseudoState.FocusVisible) == 0 || (state & PseudoState.Disabled) != 0)
                {
                    continue;
                }

                (_, Color under, Color border, InnerRing? ring) = Resolve(look, state, window);
                double seen = Math.Max(
                    Contrast(border, under),
                    ring is { } r ? Math.Max(Contrast(r.Color, under), r.Inside is { } i ? Contrast(i, under) : 0) : 0
                );
                if (seen < PartContrast)
                {
                    unseen.Add($"{appearance?.ToString() ?? "Hyperlink"} {state}: {seen:0.00}");
                }
            }
        }

        Assert.Empty(unseen);
    }

    /// <summary>
    /// In the light and the dark theme, every appearance's and the hyperlink button's text keeps 4.5:1 against the background
    /// under it in every state but the disabled one, which WCAG 2.2 exempts (1.4.3) and Fluent draws faint on purpose, save the
    /// pairs Fluent v9's own tokens give below it, which the theme copies as they are.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The light or the dark theme with Fluent's own brand steps.
    ///
    /// Steps:
    /// - As in the high-contrast test, without the disabled states.
    ///
    /// Expected:
    /// - Light: none below 4.5:1. Dark: only Fluent's own pairs: the transparent button's pressed text
    ///   (colorNeutralForeground2BrandPressed on colorTransparentBackgroundPressed, 3.85:1), checked or not, and the hyperlink
    ///   button's pressed text (colorBrandForegroundLinkPressed on colorSubtleBackgroundPressed, 3.59:1), each also with the focus
    ///   visible, whose look changes neither.
    /// </remarks>
    /// <param name="variant">The variant.</param>
    [Theory]
    [InlineData(ThemeVariant.Light)]
    [InlineData(ThemeVariant.Dark)]
    public void LightAndDark_EveryState_KeepsTheTextReadable(ThemeVariant variant)
    {
        FluentTheme theme = FluentTheme.Create(variant, Density.Standard, null);
        string[] fluents =
            variant == ThemeVariant.Dark
                ?
                [
                    "Transparent Hovered, Pressed: 3.85",
                    "Transparent Hovered, Pressed, FocusVisible: 3.85",
                    "Transparent Hovered, Pressed, Checked: 3.85",
                    "Transparent Hovered, Pressed, FocusVisible, Checked: 3.85",
                    "Hyperlink Hovered, Pressed: 3.59",
                    "Hyperlink Hovered, Pressed, FocusVisible: 3.59",
                ]
                : [];

        Assert.Equal(fluents, Unreadable(theme, includeDisabled: false));
    }

    // The pairs below 4.5:1, as text that names the look, the states, and the contrast.
    private static List<string> Unreadable(FluentTheme theme, bool includeDisabled)
    {
        var found = new List<string>();
        Color window = theme.Colors.ColorNeutralBackground1;
        foreach (ButtonAppearance? appearance in Appearances)
        {
            ButtonLooks look = ButtonLooks.Of(theme, appearance);
            IEnumerable<PseudoState> states = appearance is null ? Plain : [.. Plain, .. Checks, .. Opens];
            foreach (PseudoState state in states)
            {
                if (!includeDisabled && (state & PseudoState.Disabled) != 0)
                {
                    continue;
                }

                (Color text, Color under, _, _) = Resolve(look, state, window);
                double ratio = Contrast(text, under);
                if (ratio < TextContrast)
                {
                    found.Add($"{appearance?.ToString() ?? "Hyperlink"} {state}: {ratio:0.00}");
                }
            }
        }

        return found;
    }

    // The text and the background of a look in a state: the states' looks over the button's own in Core's order, a background
    // that lets the window through taken over the window's color.
    private static (Color Text, Color Under, Color Border, InnerRing? Ring) Resolve(ButtonLooks look, PseudoState state, Color window)
    {
        Color background = look.Background.Color;
        Color text = look.Foreground;
        Color border = look.Border.Color;
        InnerRing? ring = null;
        Over(PseudoState.Checked, look.Checked);
        Over(PseudoState.Hovered, look.Hovered);
        Over(PseudoState.Pressed, look.Pressed);
        Over(PseudoState.Open, look.Open);
        Over(PseudoState.FocusVisible, look.FocusVisible);
        Over(PseudoState.Disabled, look.Disabled);
        Color under = Blend(background, window);
        return (text, under, Blend(border, under), ring);

        void Over(PseudoState one, PaintStyle style)
        {
            if ((state & one) == 0)
            {
                return;
            }

            if (style.Background is { } paint)
            {
                background = paint.Color;
            }

            if (style.Foreground is { } color)
            {
                text = color;
            }

            if (style.BorderPaint is { } edge)
            {
                border = edge.Color;
            }

            if (style.InnerRing is { } set)
            {
                ring = set;
            }
        }
    }

    private static Color Blend(Color top, Color under)
    {
        double a = top.A / 255.0;
        return new Color(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));

        byte Mix(byte t, byte u) => (byte)Math.Round((t * a) + (u * (1 - a)));
    }

    // WCAG 2.2's contrast ratio: (L1 + 0.05) / (L2 + 0.05) of the relative luminances, the lighter over the darker.
    internal static double Contrast(Color a, Color b)
    {
        double la = Luminance(a);
        double lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c) => (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));

    private static double Linear(byte channel)
    {
        double s = channel / 255.0;
        return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }

    // The eight colors of Windows 11's contrast themes, as their theme files give them ([Control Panel\Colors] of
    // C:\Windows\Resources\Ease of Access Themes: hcblack.theme is Aquatic, hcwhite.theme Desert, hc1.theme Dusk, and hc2.theme
    // Night sky; Hilight is Highlight, HilightText HighlightText, and HotTrackingColor Hotlight).
    private static HighContrastColors Windows(string name) =>
        name switch
        {
            "Aquatic" => new(
                Window: Color.FromRgb(0x202020),
                WindowText: Color.FromRgb(0xFFFFFF),
                Hotlight: Color.FromRgb(0x75E9FC),
                GrayText: Color.FromRgb(0xA6A6A6),
                Highlight: Color.FromRgb(0x8EE3F0),
                HighlightText: Color.FromRgb(0x263B50),
                ButtonFace: Color.FromRgb(0x202020),
                ButtonText: Color.FromRgb(0xFFFFFF)
            ),
            "Desert" => new(
                Window: Color.FromRgb(0xFFFAEF),
                WindowText: Color.FromRgb(0x3D3D3D),
                Hotlight: Color.FromRgb(0x1C5E75),
                GrayText: Color.FromRgb(0x676767),
                Highlight: Color.FromRgb(0x903909),
                HighlightText: Color.FromRgb(0xFFF5E3),
                ButtonFace: Color.FromRgb(0xFFFAEF),
                ButtonText: Color.FromRgb(0x202020)
            ),
            "Dusk" => new(
                Window: Color.FromRgb(0x2D3236),
                WindowText: Color.FromRgb(0xFFFFFF),
                Hotlight: Color.FromRgb(0x70EBDE),
                GrayText: Color.FromRgb(0xA6A6A6),
                Highlight: Color.FromRgb(0xA1BFDE),
                HighlightText: Color.FromRgb(0x212D3B),
                ButtonFace: Color.FromRgb(0x2D3236),
                ButtonText: Color.FromRgb(0xB6F6F0)
            ),
            _ => new(
                Window: Color.FromRgb(0x000000),
                WindowText: Color.FromRgb(0xFFFFFF),
                Hotlight: Color.FromRgb(0x8080FF),
                GrayText: Color.FromRgb(0xA6A6A6),
                Highlight: Color.FromRgb(0xD6B4FD),
                HighlightText: Color.FromRgb(0x2B2B2B),
                ButtonFace: Color.FromRgb(0x000000),
                ButtonText: Color.FromRgb(0xFFEE32)
            ),
        };
}
