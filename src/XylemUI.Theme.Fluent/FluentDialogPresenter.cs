using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The Fluent dialog presenter (design §13.1, "Theme"): the surfaces and the buttons of the awaited dialogs and of the about
/// dialog, as Fluent v9's dialog surface and body. <see cref="FluentRoot.Wrap"/> provides it as <see cref="DialogPresenter.Current"/>.
/// </summary>
/// <param name="theme">The theme the surfaces follow.</param>
/// <param name="windowSize">The window's size, which the button row reads to stack its buttons in a narrow window; <see langword="null"/>
/// for a row that never stacks.</param>
internal sealed class FluentDialogPresenter(IReadOnlySignal<FluentTheme> theme, IReadOnlySignal<Size>? windowSize) : DialogPresenter
{
    /// <summary>
    /// Gets the theme's options of a dialog: its backdrop with the theme's color at the time it is read, its motions, and its
    /// margin.
    /// </summary>
    public override DialogOptions? Dialog => Fluent.DialogLook(theme.Get(), new DialogOptions());

    /// <summary>
    /// Gets the look of the progress dialog's progress: the Fluent progress bar (<see cref="Fluent.ProgressBar"/>), as wide as the
    /// surface's column, 2 high (design §13.1, "The progress dialog", PR #1492's question 1).
    /// </summary>
    public override Func<ProgressView, Element>? Progress => view => Fluent.ProgressBarLook(theme, view, ProgressBarThickness.Medium);

    /// <summary>
    /// Makes a dialog's surface, as Fluent v9's DialogSurface over a DialogBody: the title in Subtitle1, the message and the content
    /// in a box that scrolls under the Fluent scroll bars, and the buttons at the end, 8 apart (react-dialog's
    /// useDialogBodyStyles.styles.ts and useDialogTitleStyles.styles.ts line 18 at 1f59fc2).
    /// </summary>
    /// <param name="surface">The surface's parts.</param>
    /// <returns>The surface.</returns>
    public override Element Surface(DialogSurface surface)
    {
        Span<Element> parts = new Element[3];
        int count = 0;
        if (surface.Title is { } title)
        {
            Element heading = Primitive.DialogTitle(title);
            _ = Effect.Create(() =>
            {
                FluentTextStyle subtitle = theme.Get().Typography.Subtitle1;
                _ = heading.FontWeight(subtitle.Weight).FontSize(subtitle.FontSize).LineHeight(subtitle.LineHeight);
            });
            parts[count++] = heading;
        }

        if (surface.Message is not null || surface.Content is not null)
        {
            parts[count++] = Scrolled(surface.Message, surface.Content);
        }

        Element buttons = surface.Buttons;
        Fluent.DressDialogButtons(buttons, windowSize);
        parts[count++] = buttons;
        return Fluent.DialogSurfaceBox(theme, ThemeLayout.ShrinkingColumn(Column(parts[..count]).Gap(8)));
    }

    /// <summary>
    /// Makes a button of a dialog's row: <see cref="ButtonAppearance.Primary"/> for the default one, else
    /// <see cref="ButtonAppearance.Standard"/>.
    /// </summary>
    /// <param name="button">The button's label and kind.</param>
    /// <param name="onClick">What pressing it runs.</param>
    /// <returns>The button.</returns>
    public override Element Button(DialogButtonLook button, Action onClick) =>
        FluentTheme.Current.Provide(theme, () =>
            Fluent.Button(Elements.Text(button.Label), onClick, button.IsDefault ? ButtonAppearance.Primary : ButtonAppearance.Standard)
        );

    // The message and the content in a box that scrolls down; while it can scroll it takes the focus, as the plain presenter's does.
    private static Element Scrolled(Element? message, Element? content)
    {
        Span<Element> parts = new Element[2];
        int count = 0;
        if (message is { } text)
        {
            parts[count++] = Primitive.DialogDescription(text);
        }

        if (content is { } made)
        {
            parts[count++] = made;
        }

        var state = new ScrollState();
        Element box = ThemeLayout.ShrinkingColumn(ScrollView(Column(parts[..count]).Gap(8), state).ScrollBars(Fluent.ScrollBarOptions()));
        _ = Effect.Create(() => box.Focusable(state.MaxOffset.Get().Y > 0));
        return box;
    }
}
