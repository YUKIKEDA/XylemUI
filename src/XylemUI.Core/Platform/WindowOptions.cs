using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A top-level window an app opens, with <c>XylemApp.Run</c> or <c>XylemApp.OpenWindow</c> (design §2.13, §6.0.1).
/// </summary>
/// <param name="Title">The title bar text.</param>
/// <param name="Width">The width of the client area, in logical pixels: times the display's scale on the screen.</param>
/// <param name="Height">The height of the client area, in logical pixels.</param>
public sealed record WindowOptions(string Title = "XylemUI", float Width = 800, float Height = 600)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WindowOptions";
        }

        var text = RecordText.Begin("WindowOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the CLDR tables of the locales the app supports, such as <c>[CldrLocales.En, CldrLocales.Ja]</c> (design §4.11, "Where
    /// locales are declared"): the window's locale is the one of their locales that fits the user's languages best, and its tables
    /// are the ones the formats use (<see cref="Localization.Data"/>). Only the tables named somewhere stay in a NativeAOT binary.
    /// With none, the window's locale is the first of the user's languages, with the tables of <see cref="LocaleData.Root"/>.
    /// </summary>
    public IReadOnlyList<LocaleData> SupportedLocales { get; init; } = [];

    /// <summary>
    /// Gets what chooses the window's locale from the user's languages, most preferred first, and the locales of
    /// <see cref="SupportedLocales"/> in their order; <see langword="null"/> for <see cref="Localization.Resolve"/>. A function that
    /// returns one locale whatever it is given fixes the locale. The tables are the supported ones of the locale returned; else the
    /// first supported ones of its language and likely script; else <see cref="LocaleData.Root"/>; any of them under the returned
    /// locale's tag (design §4.11, "When there is no table"). The function does not change the lists it is given: the second is the
    /// window's own.
    /// </summary>
    public Func<IReadOnlyList<Locale>, IReadOnlyList<Locale>, Locale>? ResolveLocale { get; init; }

    /// <summary>
    /// Gets where the window opens: the corner of the window, not of its client area, on the virtual screen, in physical pixels.
    /// <see langword="null"/>, the default, leaves it to the OS. A position on no monitor opens the window where it can be seen. An
    /// app that keeps <see cref="WindowHandle.Placement"/> when a window closes gives its values here, to
    /// <see cref="Width"/>, to <see cref="Height"/>, and to <see cref="State"/> at its next start.
    /// </summary>
    public ScreenPoint? Position { get; init; }

    /// <summary>
    /// Gets how the window is shown when it opens. When it is not <see cref="WindowState.Normal"/>, the size and
    /// <see cref="Position"/> are the ones the window returns to.
    /// </summary>
    public WindowState State { get; init; } = WindowState.Normal;

    /// <summary>
    /// Gets the smallest and the largest size of the client area; none by default. <see cref="WindowHandle.SetSizeLimits"/> changes
    /// them while the window is open.
    /// </summary>
    public WindowSizeLimits SizeLimits { get; init; }

    /// <summary>
    /// Gets who draws the window's title bar (design §6.0.2): <see cref="TitleBarKind.System"/>, the default, for the OS's; with
    /// <see cref="TitleBarKind.Custom"/>, the window has no OS title bar, its tree draws one, and the nodes marked with
    /// <see cref="ElementExtensions.WindowControlArea"/> move, minimize, maximize, and close the window. It is read when the window
    /// opens and kept while it is open.
    /// </summary>
    public TitleBarKind TitleBar { get; init; } = TitleBarKind.System;

    /// <summary>
    /// Gets what the window shows behind its tree (design §6.0.2, "Mica の描き方"): <see cref="WindowBackdrop.Solid"/>, the
    /// default, for the theme's color; <see cref="WindowBackdrop.Mica"/> for the OS's Mica material where Windows draws it (build
    /// 22621 and later), else the theme's color. The tree reads which in <see cref="WindowSurface.UsesMica"/>. It is read when the
    /// window opens and kept while it is open.
    /// </summary>
    public WindowBackdrop Backdrop { get; init; } = WindowBackdrop.Solid;

    /// <summary>
    /// Checks the values, before anything of the window is made.
    /// </summary>
    /// <param name="parameter">The parameter of the caller that holds the options.</param>
    /// <exception cref="ArgumentNullException">The title is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The size is not a positive number, the size limits hold a negative or infinite one or a
    /// smallest one above the largest, the supported locales hold a <see langword="null"/>, or
    /// the title bar, the backdrop, or the state is none of the values of its type.</exception>
    internal void Verify(string parameter)
    {
        ArgumentNullException.ThrowIfNull(Title);
        if (!(Width > 0 && Height > 0 && float.IsFinite(Width) && float.IsFinite(Height)))
        {
            throw new ArgumentException("The window's width and height are finite numbers above 0.", parameter);
        }

        SizeLimits.Verify(parameter);
        if (TitleBar is not (TitleBarKind.System or TitleBarKind.Custom))
        {
            throw new ArgumentException("The window's title bar is neither the OS's nor the tree's.", parameter);
        }

        if (Backdrop is not (WindowBackdrop.Solid or WindowBackdrop.Mica))
        {
            throw new ArgumentException("The window's backdrop is neither the theme's color nor Mica.", parameter);
        }

        if (State > WindowState.FullScreen)
        {
            throw new ArgumentException("The window's state is none of the values of WindowState.", parameter);
        }

        WindowLocale.VerifySupported(SupportedLocales, parameter);
    }
}
