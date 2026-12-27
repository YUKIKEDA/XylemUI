using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The switch that leaves a schedule's standard editor out (row SC5, design §13.1, "予定表", "入力の画面"). It is the process's, so no
// other test runs meanwhile.
[Collection(RecordTextGroup.Name)]
public sealed class ScheduleEditorSupportTests
{
    /// <summary>
    /// With the switch off, a schedule that has every function but its own editor opens nothing; with it unset, the editor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty week with a function for a new appointment, made with the switch off or on.
    ///
    /// Steps:
    /// - Press a free time, then Enter.
    ///
    /// Expected:
    /// - No dialog with the switch off, and one with it on.
    /// </remarks>
    /// <param name="supported">The switch's value.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Switch_DecidesWhetherTheEditorOpens(bool supported)
    {
        AppContext.SetSwitch(ScheduleEditorSupport.SwitchName, supported);
        try
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(
                () => Fluent.Schedule<string>(static _ => [], new ScheduleOptions<string> { Create = static _ => null }).Width(800).Height(500),
                Options(Light) with
                {
                    SupportedLocales = [CldrLocales.En],
                }
            );
            _ = app.PumpAndSettle();
            app.Pointer.Click(400, 300);
            _ = app.Keyboard.Press(Key.Enter);
            _ = app.PumpAndSettle();

            Assert.Equal(supported ? 1 : 0, app.FindByRole(SemanticsRole.Dialog).Count);
        }
        finally
        {
            AppContext.SetSwitch(ScheduleEditorSupport.SwitchName, true);
        }
    }
}
