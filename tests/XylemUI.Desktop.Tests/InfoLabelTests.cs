using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The label with an info button (row B9, design §13.1, "文字の入力の組", "情報ボタン付きのラベル") in a headless window: the button's
// name and Tab stop, also as a field's label, and the flyout it opens. A focusable box comes before the label's field.
public sealed class InfoLabelTests
{
    /// <summary>
    /// As a field's label, the button is a Tab stop between the box before and the field, named by the label and "Information",
    /// and the field is named by the label alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In the "en" locale, a field labelled by an info label "Email" whose control is a text field; a focusable box before it.
    ///
    /// Steps:
    /// - Read the buttons named "Email Information" and the edit's name. Focus the box and press Tab; read whether the button has the
    ///   focus. Press Tab; read whether the edit has it.
    ///
    /// Expected:
    /// - One button; "Email"; the button; the edit.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AsAFieldsLabel_TheButtonIsATabStop_NamedByTheLabelAndInformation()
    {
        Element before = default;
        await using HeadlessApp app = await Start(
            () =>
                Column(
                    before = Box().Width(20).Height(20).Focusable(),
                    Field(InfoLabel(Elements.Text("Email"), () => Elements.Text("We never share it.")), () => TextField(Signal.Create(string.Empty)))
                ),
            CldrLocales.En
        );
        Element button = Assert.Single(app.FindByRole(SemanticsRole.Button, "Email Information"));
        Element edit = Assert.Single(app.FindByRole(SemanticsRole.Edit));
        _ = app.Focus(before);
        _ = app.Keyboard.Press(Key.Tab);
        bool onButton = app.Tree.MainWindow.Focus.Focused == button.Node;
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        Assert.Equal("Email", app.AccessibilityOf(edit).Name);
        Assert.True(onButton);
        Assert.Equal(edit.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// In Japanese, the button's own word is the primitives' "情報".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In the "ja" locale, an info label "メール".
    ///
    /// Steps:
    /// - Read the buttons named "メール 情報".
    ///
    /// Expected:
    /// - One.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Name_InJapanese_IsTheLabelAndJoho()
    {
        await using HeadlessApp app = await Start(() => InfoLabel(Elements.Text("メール"), () => Elements.Text("共有しません。")), CldrLocales.Ja);

        _ = Assert.Single(app.FindByRole(SemanticsRole.Button, "メール 情報"));
    }

    /// <summary>
    /// A press, Enter, and Space open a flyout that takes the focus and is named by the button; Esc closes it and gives the focus back
    /// to the button, and a press on the button while it is open only closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In the "en" locale, an info label "Email" whose information is a text.
    ///
    /// Steps:
    /// - Click the button; read the dialogs, the dialog's name, and whether the focus is in it. Press Esc; read the popups and whether
    ///   the button has the focus. Press Enter; read the dialogs; click the button; read the popups. Press Space; read the dialogs.
    ///
    /// Expected:
    /// - One, "Email Information", in it; none, the button; one; none; one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_OpensAStandardFlyout_NamedByTheButton()
    {
        await using HeadlessApp app = await Start(() => InfoLabel(Elements.Text("Email"), () => Elements.Text("We never share it.")), CldrLocales.En);
        Element button = app.FindByRole(SemanticsRole.Button, "Email Information")[0];
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();
        Element dialog = Assert.Single(app.FindByRole(SemanticsRole.Dialog));
        string? name = app.AccessibilityOf(dialog).Name;
        bool inside = app.Tree.MainWindow.Focus.Focused == dialog.Node;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        (int, bool) closed = (app.Popups.Count, app.Tree.MainWindow.Focus.Focused == button.Node);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        int entered = app.FindByRole(SemanticsRole.Dialog).Count;
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();
        int pressedOpen = app.Popups.Count;
        _ = app.Focus(button);
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();

        Assert.Equal("Email Information", name);
        Assert.True(inside);
        Assert.Equal((0, true), closed);
        Assert.Equal((1, 0), (entered, pressedOpen));
        _ = Assert.Single(app.FindByRole(SemanticsRole.Dialog));
    }

    /// <summary>
    /// The look gets the button once, and the flyout's placement is the app's; a transient flyout is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In the "en" locale, an info label with a Button look that counts its calls and puts the button in a box, and a flyout of the
    ///   placement Right.
    ///
    /// Steps:
    /// - Read the calls and the box's child; click the button; read the popup's placement. Make an info label with a transient
    ///   flyout.
    ///
    /// Expected:
    /// - 1 and the button; Right; ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_TheLookAndThePlacement_AndNoTransientFlyout()
    {
        int looks = 0;
        Element wrapper = default;
        Exception? thrown = null;
        await using HeadlessApp app = await Start(
            () =>
            {
                thrown = Record.Exception(() =>
                    InfoLabel(
                        Elements.Text("Other"),
                        () => Box(),
                        new InfoLabelOptions { Flyout = new FlyoutOptions { ShowMode = FlyoutShowMode.Transient } }
                    )
                );
                return InfoLabel(
                    Elements.Text("Email"),
                    () => Elements.Text("We never share it."),
                    new InfoLabelOptions
                    {
                        Button = button =>
                        {
                            looks++;
                            return wrapper = Box(button);
                        },
                        Flyout = new FlyoutOptions { Placement = PopupPlacement.Right },
                    }
                );
            },
            CldrLocales.En
        );
        Element button = app.FindByRole(SemanticsRole.Button, "Email Information")[0];
        bool child = app.Tree.Nodes.GetRef(wrapper.Node).FirstChild == button.Node;
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();

        Assert.Equal((1, true), (looks, child));
        Assert.Equal(PopupPlacement.Right, Assert.Single(app.Tree.MainWindow.Popups.Opened).Options.Placement);
        _ = Assert.IsType<ArgumentException>(thrown);
    }

    private static async Task<HeadlessApp> Start(Func<Element> root, LocaleData locale)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(
            root,
            new HeadlessOptions
            {
                SupportedLocales = [locale],
                Width = 600,
                Height = 300,
                CaretBlink = false,
            }
        );
        _ = app.PumpAndSettle();
        return app;
    }
}
