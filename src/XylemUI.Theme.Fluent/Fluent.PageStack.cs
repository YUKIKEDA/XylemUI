using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent page stack and back button (design §13.1, "ページの積み重ね", "Fluent の見た目と動き"; row NS1's fourth PR, decided by the
// owner on Issue #1325, comment 7857330288).
public static partial class Fluent
{
    // WinUI's EntranceNavigationTransitionInfo, the Frame's default (microsoft-ui-xaml 3f2cbed9, dxaml/phone/lib/ThemeTransitions.cpp
    // lines 3179 to 3222). Going on, the page shown fades out over 150 ms along (0.7, 0, 1, 0.5), and the new page then slides 140 up
    // over 300 ms along (0.1, 0.9, 0.2, 1); going back, the page below waits 150 ms and fades in over 300 ms along the same curve.
    // 150 and 300 ms and (0.1, 0.9, 0.2, 1) are Fluent 2's durationFast, durationSlow, and curveDecelerateMax; (0.7, 0, 1, 0.5) is
    // WinUI's own. A ShowMotion moves the opacity and the offset together, so the page shown also slides 140 down as it fades out,
    // and the new page fades in as it slides, where WinUI's shows at once; and the page taken off is gone at once (question 17), so
    // its 150 ms slide down is not copied (PR #1409's question 5 and Issue #1325, comment 7859996020).
    private static readonly Curve LeaveCurve = Curve.CubicBezier(0.7f, 0, 1, 0.5f);

    private static readonly ShowMotion PushMotion = ShowMotion
        .FadeSlide(0, 140, FluentMotion.DurationSlow, FluentMotion.CurveDecelerateMax)
        .Exit(FluentMotion.DurationFast, LeaveCurve);

    private static readonly ShowMotion PopMotion = ShowMotion.Fade(FluentMotion.DurationSlow, FluentMotion.CurveDecelerateMax);

    private static readonly PageStackOptions Motions = new()
    {
        PushMotion = PushMotion,
        PopMotion = PopMotion,
        PopDelay = FluentMotion.DurationFast,
    };

    /// <summary>
    /// Makes a page stack (<see cref="Primitive.PageStack{T, TKey}"/>) that moves as WinUI's page transition (design §13.1,
    /// "ページの積み重ね"): going on, the page shown slides 140 down as it fades out over 150 ms, and the new page then slides 140 up as it fades in over
    /// 300 ms (durationSlow, curveDecelerateMax); going back, the page taken off is gone at once, and the page below waits 150 ms and
    /// fades in over 300 ms. The OS asking for less motion shows a page at once. The stack has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of a page.</typeparam>
    /// <typeparam name="TKey">The type of a page's key, which tells the pages apart.</typeparam>
    /// <param name="pages">The pages, the first at the bottom; the stack writes it to go back.</param>
    /// <param name="key">The function that gives a page's key; the keys of the pages differ.</param>
    /// <param name="content">Makes a page's content from its signal.</param>
    /// <param name="link">The link to a back button outside the pages (<see cref="BackButton"/>); <see langword="null"/> for none.</param>
    /// <returns>The stack's box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/>, <paramref name="key"/>, or <paramref name="content"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element PageStack<T, TKey>(
        Signal<IReadOnlyList<T>> pages,
        Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> content,
        PageStackLink? link = null
    )
        where TKey : notnull => Primitive.PageStack(pages, key, content, link is null ? Motions : Motions with { Link = link });

    /// <summary>
    /// Makes a back button (<see cref="Primitive.BackButton"/>) drawn as Fluent v9's hamburger button (design §13.1, "ページの積み重ね"):
    /// a transparent button of the medium size with only an icon, 32 by 32, that shows the 20 px filled left arrow. It goes back in
    /// the page stack that holds <paramref name="link"/>, or, without a link, in the innermost one whose page it is in.
    /// </summary>
    /// <param name="link">The link the page stack outside holds; <see langword="null"/> finds the page stack the button is in.</param>
    /// <returns>The button.</returns>
    /// <exception cref="InvalidOperationException">No theme is provided here; no window's root function is running, or there is no
    /// current scope; or <paramref name="link"/> is <see langword="null"/> and the current scope is in no page of a page stack.</exception>
    [UiThreadOnly]
    public static Element BackButton(PageStackLink? link = null)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        Element button = Primitive.BackButton(Centered(Primitive.Icon(FluentIcons.ArrowLeft20Filled, IconSizeOf(ButtonSize.Medium))), link);
        ButtonDress.Dress(theme, button, default, ButtonAppearance.Transparent, null, ButtonSize.Medium, ButtonShape.Rounded, ButtonKind.IconOnly);
        return button;
    }
}
