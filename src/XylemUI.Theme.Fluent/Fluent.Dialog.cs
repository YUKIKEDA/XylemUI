using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

// The Fluent dialog, its button row, and its about dialog (row B7, design §13.1, "The dialog and flyout group", "Theme"): Fluent
// v9's react-dialog values at 1f59fc2.
public static partial class Fluent
{
    // The surface's padding (SURFACE_PADDING), the gap between its parts and between the buttons (DIALOG_GAP), its border
    // (SURFACE_BORDER_WIDTH), and its largest width: react-dialog's contexts/constants.ts lines 3 to 5 and
    // useDialogSurfaceStyles.styles.ts line 39.
    private const float DialogPadding = 24;
    private const float DialogGap = 8;
    private const float DialogBorder = 1;
    private const float DialogMaxWidth = 600;

    // At most this wide, a window stacks a dialog's buttons and stretches them across (DIALOG_MEDIA_QUERY_BREAKPOINT_SELECTOR,
    // contexts/constants.ts line 1; useDialogActionsStyles.styles.ts lines 22 to 25). The margin to the window stays (PR #1067's
    // question 4; the sixth implementation's question 2, https://github.com/YUKIKEDA/XylemUI/issues/1065).
    private const float NarrowWindow = 480;

    // The surface's motion: Scale with an outScale of 0.85, the opacity with it, in over durationGentle along curveDecelerateMid and
    // out over durationGentle along curveAccelerateMin (DialogSurfaceMotion.ts lines 4 to 10; react-motion-components-preview's
    // Scale.ts lines 29 and 44 to 47). The backdrop's: FadeRelaxed, durationGentle along curveEasyEase both ways
    // (DialogBackdropMotion.ts; Fade.ts lines 19 to 24 and 46).
    private static readonly ShowMotion DialogSurfaceMotion = ShowMotion
        .Fade(FluentMotion.DurationGentle, FluentMotion.CurveDecelerateMid)
        .Scale(0.85f)
        .Exit(FluentMotion.DurationGentle, FluentMotion.CurveAccelerateMin);

    private static readonly ShowMotion DialogBackdropMotion = ShowMotion
        .Fade(FluentMotion.DurationGentle, FluentMotion.CurveEasyEase)
        .Exit(FluentMotion.DurationGentle, FluentMotion.CurveEasyEase);

    /// <summary>
    /// Makes a modal dialog drawn as Fluent v9's (design §13.1, "Theme"): <see cref="Primitive.Dialog"/> with the content on a
    /// surface of colorNeutralBackground1 and colorNeutralForeground1, a border of 1 of colorTransparentStroke, the corners
    /// borderRadiusXLarge, shadow64, a padding of 24, and Body1 text, as wide as the room up to 600. Behind it a backdrop of
    /// colorBackgroundOverlay; the surface grows from 0.85 and fades in over 250 ms, and the backdrop fades. The window's edges keep
    /// a margin of 24.
    /// </summary>
    /// <param name="isOpen">Whether the dialog is open.</param>
    /// <param name="content">The dialog's content: what the surface holds.</param>
    /// <param name="options">How it closes and its kind. Its backdrop, motions, and margin, where they are <see langword="null"/>,
    /// are the theme's; the backdrop's color is that of the theme when the dialog opens.</param>
    /// <returns>A node of no size, out of its parent's flow, which the dialog's popup belongs to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element Dialog(Signal<bool> isOpen, Func<Element> content, DialogOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        DialogOptions given = options ?? new DialogOptions();
        return Primitive.ThemedDialog(isOpen, () => DialogSurfaceBox(theme, content()), () => DialogLook(theme.Get(), given));
    }

    /// <summary>
    /// Makes a dialog's button row (<see cref="Primitive.DialogButtons{T}"/>) drawn as Fluent v9's dialog actions (design §13.1,
    /// "Theme"): Fluent buttons 8 apart at the end of the row, the default one <see cref="ButtonAppearance.Primary"/> and the others
    /// <see cref="ButtonAppearance.Standard"/>. In a window at most 480 wide, the buttons stack and stretch across.
    /// </summary>
    /// <typeparam name="T">The type of the value a button gives.</typeparam>
    /// <param name="buttons">The buttons.</param>
    /// <param name="onChoose">What pressing a button runs, with its value.</param>
    /// <param name="options">The order of the buttons; a <see cref="DialogButtonsOptions.Button"/> of its own replaces the Fluent
    /// buttons.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="buttons"/> or <paramref name="onChoose"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The buttons are not a row a dialog can have (<see cref="Primitive.DialogButtons{T}"/>).</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DialogButtons<T>(IReadOnlyList<DialogButton<T>> buttons, Action<T> onChoose, DialogButtonsOptions? options = null)
    {
        _ = FluentTheme.UseForControl();
        DialogButtonsOptions settings = options ?? new DialogButtonsOptions();
        Element row = Primitive.DialogButtons(buttons, onChoose, settings with { Button = settings.Button ?? DialogButton });
        DressDialogButtons(row, FluentRoot.WindowSize());
        return row;
    }

    /// <summary>
    /// Makes the dialog about an application (<see cref="Primitive.AboutDialog"/>) drawn as a Fluent dialog: its surfaces and its
    /// buttons are those of the Fluent dialog presenter, whatever presenter is provided where it is declared.
    /// </summary>
    /// <param name="isOpen">Whether the dialog is open; "Close" writes false to it.</param>
    /// <param name="info">What the dialog shows.</param>
    /// <param name="options">How it closes. Its backdrop, motions, and margin, where they are <see langword="null"/>, are the
    /// theme's, as <see cref="Dialog"/>'s.</param>
    /// <returns>A node of no size, out of its parent's flow, which the dialog's popup belongs to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isOpen"/> or <paramref name="info"/> is <see langword="null"/>, or
    /// one of the information's licenses, or its package or text, is.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element AboutDialog(Signal<bool> isOpen, AboutInfo info, DialogOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(info.ApplicationName, nameof(info));
        IReadOnlyList<LicenseEntry> licenses = info.Licenses ?? [];
        for (int i = 0; i < licenses.Count; i++)
        {
            LicenseEntry entry = licenses[i] ?? throw new ArgumentNullException(nameof(info), "A license of the information is null.");
            ArgumentNullException.ThrowIfNull(entry.Package, nameof(info));
            ArgumentNullException.ThrowIfNull(entry.Text, nameof(info));
        }

        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();
        var presenter = new FluentDialogPresenter(theme, FluentRoot.WindowSize());
        DialogOptions given = options ?? new DialogOptions();
        return Primitive.ThemedAboutDialog(isOpen, info, licenses, presenter, () => DialogLook(theme.Get(), given));
    }

    /// <summary>
    /// Returns a dialog's options with the theme's values where the app's are <see langword="null"/>: the backdrop of
    /// colorBackgroundOverlay, the surface's and the backdrop's motions, and the margin of 24.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <param name="given">The app's options.</param>
    /// <returns>The options.</returns>
    internal static DialogOptions DialogLook(FluentTheme theme, DialogOptions given) =>
        given with
        {
            Backdrop = given.Backdrop ?? new Paint(theme.Colors.ColorBackgroundOverlay),
            Motion = given.Motion ?? DialogSurfaceMotion,
            BackdropMotion = given.BackdropMotion ?? DialogBackdropMotion,
            Margin = given.Margin ?? DialogPadding,
        };

    /// <summary>
    /// Makes the surface around a dialog's content.
    /// </summary>
    /// <param name="theme">The theme the surface follows.</param>
    /// <param name="content">The content.</param>
    /// <param name="padding">The room between the border and the content.</param>
    /// <returns>The surface.</returns>
    // It is 600 wide at most and as wide as the room below that, as Fluent's surface is
    // (a fixed box with an inset of 0 and a margin of auto, useDialogSurfaceStyles.styles.ts lines 24 to 39; the sixth
    // implementation's question 3); its height may go below its content's, so that a box that scrolls inside shrinks to the room.
    // The box around it casts shadow64's ambient shadow and the surface the key one, as the menu's panel does.
    internal static Element DialogSurfaceBox(IReadOnlySignal<FluentTheme> theme, Element content, float padding = DialogPadding)
    {
        Element surface = ThemeLayout.ShrinkingColumn(Box(content).Padding(padding).Border(DialogBorder, default(Color)));
        Element wrap = ThemeLayout.FillUpTo(Box(surface), DialogMaxWidth);
        _ = Effect.Create(() =>
        {
            FluentTheme t = theme.Get();
            FluentColors c = t.Colors;
            FluentTextStyle body = t.Typography.Body1;
            float radius = t.Radii.BorderRadiusXLarge;
            _ = wrap.CornerRadius(radius).Shadow(t.Shadows.Shadow64.Ambient);
            _ = surface
                .Background(c.ColorNeutralBackground1)
                .Foreground(c.ColorNeutralForeground1)
                .BorderPaint(c.ColorTransparentStroke)
                .CornerRadius(radius)
                .Shadow(t.Shadows.Shadow64.Key)
                .FontWeight(body.Weight)
                .FontSize(body.FontSize)
                .LineHeight(body.LineHeight);
        });
        return wrap;
    }

    // A button of a dialog's row: Primary for the default one, Standard for the others (the sixth implementation's values; PR #1396's
    // question 1: a destructive one is not colored).
    private static Element DialogButton(DialogButtonLook look, Action onClick) =>
        Button(Elements.Text(look.Label), onClick, look.IsDefault ? ButtonAppearance.Primary : ButtonAppearance.Standard);

    /// <summary>
    /// Sets a dialog's button row's gap, and, in a window at most 480 wide, stacks its buttons and stretches them across.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="windowSize">The window's size; <see langword="null"/> for a row that never stacks.</param>
    internal static void DressDialogButtons(Element row, IReadOnlySignal<Size>? windowSize)
    {
        _ = row.Gap(DialogGap);
        if (windowSize is null)
        {
            return;
        }

        // The row is laid out again only when the window crosses 480, not at each change of its size; the two layouts are made here,
        // so a crossing allocates nothing.
        var stack = new ThemeLayout.RowStack(row);
        Computed<bool> narrow = Computed.Create(() => windowSize.Get().Width is > 0 and <= NarrowWindow);
        _ = Effect.Create(() => stack.Set(narrow.Get()));
    }
}
