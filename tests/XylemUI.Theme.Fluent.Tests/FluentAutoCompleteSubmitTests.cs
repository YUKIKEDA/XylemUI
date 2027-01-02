using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent auto-complete field passes SelectsFirst and OnSubmit on to the part (Issue #1975, design §13.1, "先頭を選ばない
// AutoComplete と、打った文字の確定": "テーマの Fluent.AutoComplete は同じ options を受けるので、2 つの欄もそのまま渡る").
public sealed class FluentAutoCompleteSubmitTests
{
    private static readonly string[] Fruits = ["apple", "apricot", "banana", "cherry"];

    /// <summary>
    /// A Fluent auto-complete field with SelectsFirst off opens with no candidate selected and no active descendant, and Enter then
    /// closes the list and sends the text typed to OnSubmit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a Fluent auto-complete field of four fruits filtered by their start, with SelectsFirst off and
    ///   OnSubmit, with the focus.
    ///
    /// Steps:
    /// - Type "ap"; read the popups and whether the field has an active descendant. Press Enter; read the popups, the submits, and
    ///   the text.
    ///
    /// Expected:
    /// - One popup and none; no popup, "ap", "ap".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AutoComplete_PassesSelectsFirstAndOnSubmit()
    {
        var submitted = new List<string>();
        Signal<string> text = Signal.Create(string.Empty);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Fluent.AutoComplete(
                        text,
                        Signal.Create<IReadOnlyList<string>>(Fruits),
                        static s => Elements.Text(() => s.Get()),
                        static s => s,
                        new AutoCompleteOptions<string>
                        {
                            Filter = static (typed, c) => c.StartsWith(typed, StringComparison.Ordinal),
                            SelectsFirst = false,
                            OnSubmit = submitted.Add,
                        }
                    )
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Element field = app.FindByRole(SemanticsRole.ComboBox)[0];
        Assert.True(app.Focus(field));
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Type("ap");
        _ = app.PumpAndSettle();
        (int, bool) opened = (app.Popups.Count, app.AccessibilityOf(field).ActiveDescendant.IsNone);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal((1, true), opened);
        Assert.Equal((0, "ap"), (app.Popups.Count, text.Peek()));
        Assert.Equal(["ap"], submitted);
        app.Tree.MainWindow.Focus.Lose(field.Node);
        _ = app.PumpAndSettle();
    }
}
