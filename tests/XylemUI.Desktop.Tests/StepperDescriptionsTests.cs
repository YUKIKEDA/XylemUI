using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The descriptions of a stepper's steps in the window's locale (row B3, design §13.1, "The container group", "文言"): this test app
// declares ja (PrimitiveTranslationsTests), so the primitives' Japanese reaches the steps, and a change of the window's locale
// describes them again.
public sealed class StepperDescriptionsTests
{
    /// <summary>
    /// In a window in Japanese a step that is done is described 完了 and one in error エラー; a window whose locale becomes English
    /// describes them again, Completed and Error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app that supports ja and en, with the OS's locales ja, whose tree is a stepper
    ///   of "a" (done), "b" (in error), and "c", each step a box of 40 × 20, "b" selected.
    ///
    /// Steps:
    /// - Read the steps' descriptions; set the OS's locales to en, pump, and read them again.
    ///
    /// Expected:
    /// - 完了, エラー, none; Completed, Error, none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Descriptions_FollowTheWindowsLocale()
    {
        var steps = new Dictionary<string, Element>();
        var items = Signal.Create<IReadOnlyList<string>>(["a", "b", "c"]);
        var selected = Signal.Create("b");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Primitive.Stepper(
                    items,
                    s => s,
                    selected,
                    look => steps[look.Item.Get()] = Box().Width(40).Height(20),
                    _ => Box().Width(50).Height(20),
                    new StepperOptions<string>
                    {
                        State = s =>
                            s switch
                            {
                                "a" => StepState.Completed,
                                "b" => StepState.Error,
                                _ => StepState.None,
                            },
                    }
                ),
            new HeadlessOptions { SupportedLocales = [CldrLocales.Ja, CldrLocales.En], SystemLocales = ["ja"] }
        );
        _ = app.PumpAndSettle();
        string?[] Read() => [.. ((string[])["a", "b", "c"]).Select(k => app.AccessibilityOf(steps[k]).Description)];

        string?[] japanese = Read();
        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();

        Assert.Equal(["完了", "エラー", null], japanese);
        Assert.Equal(["Completed", "Error", null], Read());
    }
}
