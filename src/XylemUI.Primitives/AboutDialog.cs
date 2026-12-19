using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The about dialog (design §13.1, "The dialog and flyout group", "About").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes the dialog about an application, open while the signal is true (design §13.1, "About"): a modal dialog titled
    /// "About" and the application's name, which shows the icon and, beside it, the version, the small print, and the web site as a
    /// link; the version and the small print describe it. Its buttons are "Close", the default and the cancel button, which closes
    /// it, and, when the application gives licenses, "View licenses", which opens over it a second dialog titled "Licenses" with each
    /// package's name and license, and a "Close" of its own. The texts are the primitives' in the window's locale. The surfaces and
    /// the buttons are those of the <see cref="DialogPresenter"/> provided where the dialog is declared.
    /// </summary>
    /// <param name="isOpen">Whether the dialog is open; "Close" writes false to it.</param>
    /// <param name="info">What the dialog shows.</param>
    /// <param name="options">The backdrop, the motions, the margin, and the backdrop's press of both dialogs; <see langword="null"/>
    /// for those of <see cref="DialogPresenter.Dialog"/>. Its <see cref="DialogOptions.Kind"/> is not read: both are dialogs.</param>
    /// <returns>A node of no size, out of its parent's flow, which the dialog's popup belongs to.</returns>
    /// <exception cref="ArgumentNullException">The signal, the information, its name, a license, or a license's package or text is
    /// <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or the
    /// information has a web site and no window provides a launcher.</exception>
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

        // The presenter, the strings, and the options of where the dialog is declared, as the awaited dialogs take them (PR #1107's
        // question 8; question 5 of the fifth implementation, https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7646331256).
        // The presenter's options are read each time the dialog opens, so that a theme's backdrop follows the theme of that time.
        DialogPresenter presenter = DialogPresenter.Current.Use();
        return ThemedAboutDialog(isOpen, info, licenses, presenter, () => options ?? presenter.Dialog ?? new DialogOptions());
    }

    /// <summary>
    /// Makes the dialog about an application (<see cref="AboutDialog(Signal{bool}, AboutInfo, DialogOptions?)"/>) with a presenter
    /// and options that are read each time it opens: a theme's about dialog.
    /// </summary>
    /// <param name="isOpen">Whether the dialog is open.</param>
    /// <param name="info">What the dialog shows; checked by the caller.</param>
    /// <param name="licenses">The licenses of the information, checked.</param>
    /// <param name="presenter">The presenter of the surfaces and the buttons.</param>
    /// <param name="options">Gives the options of the dialog and of the licenses' dialog.</param>
    /// <returns>A node of no size, out of its parent's flow, which the dialog's popup belongs to.</returns>
    internal static Element ThemedAboutDialog(
        Signal<bool> isOpen,
        AboutInfo info,
        IReadOnlyList<LicenseEntry> licenses,
        DialogPresenter presenter,
        Func<DialogOptions> options
    )
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        DialogOptions Of() => options() with { Kind = DialogKind.Dialog };
        return ThemedDialog(isOpen, () => AboutSurface(presenter, strings.Get(), info, licenses, isOpen, Of), Of);
    }

    // The about dialog's surface, made each time it opens; the dialog of the licenses is declared inside it, so that it goes with it.
    private static Element AboutSurface(
        DialogPresenter presenter,
        PrimitiveStrings strings,
        AboutInfo info,
        IReadOnlyList<LicenseEntry> licenses,
        Signal<bool> isOpen,
        Func<DialogOptions> dialog
    )
    {
        // Made with each opening, so that each opening starts with the licenses closed and holds no state of the last one. (The about
        // dialog closing also closes the licenses' as a popup nested in it, which writes false to this signal.)
        Signal<bool> licensesOpen = Signal.Create(false);
        Span<Element> texts = new Element[3];
        int count = 0;
        if (info.Version is { } version)
        {
            texts[count++] = DialogDescription(Elements.Text(version));
        }

        if (info.Legalese is { } legalese)
        {
            texts[count++] = DialogDescription(Elements.Text(legalese));
        }

        if (info.Website is { } website)
        {
            texts[count++] = Elements.Text(
                (ref NodeTextWriter writer) =>
                {
                    using (writer.Link(website))
                    {
                        writer.Write(website.OriginalString);
                    }
                }
            );
        }

        Element column = Column(texts[..count]);
        Element body = info.Icon is { } icon ? Row(icon(), column) : column;

        // "Close" is the default and the cancel button: Enter and Esc close the dialog, as a message's one button does (question 3 of
        // the fifth implementation).
        string close = strings.CloseButtonLabel;
        DialogButton<bool>[] buttons =
            licenses.Count > 0
                ? [new(strings.ViewLicensesButtonLabel, true), new(close, false, DialogButtonKind.Cancel) { IsDefault = true }]
                : [new(close, false, DialogButtonKind.Cancel) { IsDefault = true }];
        Element row = DialogButtons(
            buttons,
            licensesChosen => (licensesChosen ? licensesOpen : isOpen).Set(licensesChosen),
            new DialogButtonsOptions { Button = presenter.Button }
        );
        Element content =
            licenses.Count > 0
                ? Column(body, ThemedDialog(licensesOpen, () => LicensesSurface(presenter, strings, licenses, licensesOpen), dialog))
                : body;
        return presenter.Surface(
            new DialogSurface(Elements.Text(strings.AboutListTileTitle(info.ApplicationName)), null, content, row, DialogKind.Dialog)
        );
    }

    // The dialog of the licenses: each package's name and its license's text, and "Close".
    private static Element LicensesSurface(
        DialogPresenter presenter,
        PrimitiveStrings strings,
        IReadOnlyList<LicenseEntry> licenses,
        Signal<bool> isOpen
    )
    {
        var entries = new Element[licenses.Count * 2];
        for (int i = 0; i < licenses.Count; i++)
        {
            entries[2 * i] = Elements.Text(licenses[i].Package);
            entries[(2 * i) + 1] = Elements.Text(licenses[i].Text);
        }

        Element row = DialogButtons<bool>(
            [new(strings.CloseButtonLabel, false, DialogButtonKind.Cancel) { IsDefault = true }],
            _ => isOpen.Set(false),
            new DialogButtonsOptions { Button = presenter.Button }
        );
        return presenter.Surface(new DialogSurface(Elements.Text(strings.LicensesPageTitle), null, Column(entries), row, DialogKind.Dialog));
    }
}
