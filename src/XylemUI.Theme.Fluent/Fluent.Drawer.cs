using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent drawer (row B7, design §13.1, "The dialog and flyout group", "Theme"): Fluent v9's overlay drawer at 1f59fc2.
public static partial class Fluent
{
    /// <summary>
    /// Makes a drawer drawn as Fluent v9's overlay drawer (design §13.1, "Theme"): <see cref="Primitive.Drawer"/> with the content on
    /// a surface of colorNeutralBackground1 and colorNeutralForeground1 and shadow64, which clips what overflows it, with a border
    /// of 1 of colorTransparentStroke on the edge toward the window's middle (none at the bottom). The size is the surface's width
    /// at the start or the end edge and its height at the bottom, at most the window's. Behind it a backdrop of
    /// colorBackgroundOverlay. The surface fades in and slides in by its own size from its edge, and the backdrop fades, over the
    /// size's time.
    /// </summary>
    /// <param name="isOpen">Whether the drawer is open.</param>
    /// <param name="content">The drawer's content: what the surface holds.</param>
    /// <param name="size">The surface's size; <see cref="DrawerSize.Small"/>, Fluent v9's default, by default.</param>
    /// <param name="options">Its edge and how it closes. Its backdrop and motions, where they are <see langword="null"/>, are the
    /// theme's; the backdrop's color is that of the theme when the drawer opens.</param>
    /// <returns>A node of no size, out of its parent's flow, which the drawer's popup belongs to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a value of <see cref="DrawerSize"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Drawer(Signal<bool> isOpen, Func<Element> content, DrawerSize size = DrawerSize.Small, DrawerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        if (size > DrawerSize.Full)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size is not a value of DrawerSize.");
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        DrawerOptions given = options ?? new DrawerOptions();
        DrawerSide side = given.Side;
        IReadOnlySignal<Size>? windowSize = FluentRoot.WindowSize();
        return Primitive.ThemedDrawer(
            isOpen,
            () => DrawerSurfaceBox(theme, windowSize, content(), size, side),
            () => DrawerLook(theme.Get(), given, size)
        );
    }

    /// <summary>
    /// Returns a drawer's options with the theme's values where the app's are <see langword="null"/>: the backdrop of
    /// colorBackgroundOverlay, and the surface's and the backdrop's motions for the size.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="given">The app's options.</param>
    /// <param name="size">The drawer's size.</param>
    /// <returns>The options.</returns>
    // The surface fades and slides by its own size, in along curveDecelerateMid and out along curveAccelerateMin; the backdrop fades
    // along curveLinear; both over the size's time (drawerMotions.ts lines 14 to 19, 25 to 45, and 85 to 129). Fluent's surface also
    // grows its shadow from none to shadow64; ShowMotion does not move a shadow, so the shadow is shadow64 all the time.
    internal static DrawerOptions DrawerLook(FluentTheme theme, DrawerOptions given, DrawerSize size)
    {
        TimeSpan duration = size switch
        {
            DrawerSize.Small => FluentMotion.DurationGentle,
            DrawerSize.Medium => FluentMotion.DurationSlow,
            DrawerSize.Large => FluentMotion.DurationSlower,
            _ => FluentMotion.DurationUltraSlow,
        };
        (float fx, float fy) = given.Side switch
        {
            DrawerSide.Start => (-1f, 0f),
            DrawerSide.End => (1f, 0f),
            _ => (0f, 1f),
        };
        return given with
        {
            Backdrop = given.Backdrop ?? new Paint(theme.Colors.ColorBackgroundOverlay),
            Motion = given.Motion
                ?? ShowMotion.FadeSlideBySize(fx, fy, duration, FluentMotion.CurveDecelerateMid).Exit(duration, FluentMotion.CurveAccelerateMin),
            BackdropMotion = given.BackdropMotion ?? ShowMotion.Fade(duration, FluentMotion.CurveLinear).Exit(duration, FluentMotion.CurveLinear),
        };
    }

    // The drawer's surface (useDrawerBaseStyles.styles.ts lines 18 to 85; useOverlayDrawerStyles.styles.ts lines 21 to 37): the box
    // around it is the size and casts shadow64's ambient shadow, and the surface fills it and casts the key one, as the dialog's
    // does. Every size is at most the window's (maxWidth 100vw, maxHeight 100vh), and full is the window's: the length follows the
    // window's size where FluentRoot.Wrap gives it, and is the room the drawer is in where it does not. The border of strokeWidthThin
    // in colorTransparentStroke is on the edge toward the window's middle: the right one at the start and the left one at the end,
    // and none at the bottom (useDrawerBaseStyles.styles.ts lines 39 to 54).
    private static Element DrawerSurfaceBox(
        IReadOnlySignal<FluentTheme> theme,
        IReadOnlySignal<Size>? windowSize,
        Element content,
        DrawerSize size,
        DrawerSide side
    )
    {
        float? length = size switch
        {
            DrawerSize.Small => 320,
            DrawerSize.Medium => 592,
            DrawerSize.Large => 940,
            _ => null,
        };
        bool bottom = side == DrawerSide.Bottom;
        BorderWidths border = side switch
        {
            DrawerSide.Start => new BorderWidths(0, 0, DialogBorder, 0),
            DrawerSide.End => new BorderWidths(DialogBorder, 0, 0, 0),
            _ => new BorderWidths(0),
        };
        Element surface = ThemeLayout
            .DrawerSurface(Elements.Box(content), null, bottom)
            .Border(border, default(Color))
            .Overflow(Overflow.Hidden, Overflow.Hidden);
        Element wrap = ThemeLayout.DrawerSurface(Elements.Box(surface), length, bottom);
        if (windowSize is not null)
        {
            // The surface is laid out again only when its length changes, not at each change of the window's size.
            Computed<float?> fitted = Computed.Create(() =>
            {
                Size at = windowSize.Get();
                float room = bottom ? at.Height : at.Width;
                return room <= 0 ? length : MathF.Min(length ?? room, room);
            });
            _ = Effect.Create(() => ThemeLayout.DrawerSurface(wrap, fitted.Get(), bottom));
        }

        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            _ = wrap.Shadow(t.Shadows.Shadow64.Ambient);
            _ = surface
                .Background(c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .BorderPaint(c.ColorTransparentStroke)
                .Shadow(t.Shadows.Shadow64.Key);
        });
        return wrap;
    }
}
