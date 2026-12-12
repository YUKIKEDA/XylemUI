using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// A form field's validation (row B9, design §13.1, "文字の入力の組", "フォームの枠") in a headless window: when its rule runs as the
// value changes.
public sealed class FieldValidationTests
{
    /// <summary>
    /// A value the validation has checked runs the rule no more when its change comes in the same batch after the validation, as a
    /// part's read and the form field's validation do as the focus leaves and on Enter; a change to another value still runs it
    /// (design §13.1, "フォーカスが離れた時の順"; Issue #1280).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A form field over a focusable box, whose validation of 0 runs at each change and keeps each value its rule sees.
    ///
    /// Steps:
    /// - In one batch, write 5 and run the validation; read the values seen.
    /// - Write 6; read the values seen.
    /// - Reset the validation, which writes 0 back, and write 6 again; read the values seen.
    ///
    /// Expected:
    /// - 5 once.
    /// - 5, then 6.
    /// - 5, 6, then 6 again: a reset forgets the value checked, so that a change back to it runs the rule.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AValueChecked_InTheSameBatch_RunsTheRuleOnce()
    {
        Signal<int> value = Signal.Create(0);
        var seen = new List<int>();
        var validation = new FieldValidation<int>(
            value,
            v =>
            {
                seen.Add(v);
                return null;
            },
            ValidationTiming.OnChange
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Field(default, () => Box().Width(10).Height(10).Focusable(), new FieldOptions { Validation = validation })
        );

        ReactiveRuntime.Batch(() =>
        {
            value.Set(5);
            _ = validation.Validate();
        });
        int[] once = [.. seen];
        value.Set(6);
        int[] changed = [.. seen];
        validation.Reset();
        value.Set(6);

        Assert.Equal([5], once);
        Assert.Equal([5, 6], changed);
        Assert.Equal([5, 6, 6], seen);
    }
}
