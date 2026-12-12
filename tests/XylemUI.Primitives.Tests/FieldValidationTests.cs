using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// A form field's validation (row B9, design §13.1, "文字の入力の組", "フォームの枠") alone, with no window: when its rule runs as the
// value changes. Each test watches the value as a form field whose validation runs at each change does (FieldEntry.Changed runs
// the validation); a field would make a node of text for its message, which these layers cannot shape.
public sealed class FieldValidationTests
{
    /// <summary>
    /// A value the validation has checked runs the rule no more when its change comes in the same batch after the validation, as a
    /// part's read and the form field's validation do as the focus leaves and on Enter; a change to another value still runs it, and
    /// a reset forgets the value checked (design §13.1, "フォーカスが離れた時と Enter の順"; Issue #1280).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A validation of 0 whose rule keeps each value it sees, watched so that each change runs it.
    ///
    /// Steps:
    /// - In one batch, write 5 and run the validation; read the values seen.
    /// - Write 6; read the values seen.
    /// - Reset the validation, which writes 0 back, and write 6 again; read the values seen.
    ///
    /// Expected:
    /// - 5 once.
    /// - 5, then 6.
    /// - 5, 6, then 6 again: the reset forgot the value checked, so that a change back to it runs the rule.
    /// </remarks>
    [UiFact]
    public void AValueChecked_InTheSameBatch_RunsTheRuleOnce()
    {
        Signal<int> value = Signal.Create(0);
        var seen = new List<int>();
        FieldValidation<int> validation = Watched(value, seen, out ScopeHandle scope);
        try
        {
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
        finally
        {
            Scope.Dispose(scope);
        }
    }

    /// <summary>
    /// Clearing the errors, as <see cref="FormState.ClearErrors"/> does for each field, forgets the value the validation checked, so
    /// that a change after it runs the rule whatever the value (design §13.1, "`Reset` と `ClearErrors`"; review of PR #1295, B2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A validation of 0 whose rule keeps each value it sees, watched so that each change runs it.
    ///
    /// Steps:
    /// - In one batch, write 7, run the validation, and clear its errors; read the values seen.
    ///
    /// Expected:
    /// - 7, then 7 again: the change at the end of the batch runs the rule, since the errors cleared forgot the value checked.
    /// </remarks>
    [UiFact]
    public void ClearingTheErrors_ForgetsTheValueChecked()
    {
        Signal<int> value = Signal.Create(0);
        var seen = new List<int>();
        FieldValidation<int> validation = Watched(value, seen, out ScopeHandle scope);
        try
        {
            ReactiveRuntime.Batch(() =>
            {
                value.Set(7);
                _ = validation.Validate();
                validation.ClearErrors();
            });

            Assert.Equal([7, 7], seen);
        }
        finally
        {
            Scope.Dispose(scope);
        }
    }

    // A validation whose rule keeps each value it sees, watched in a scope of its own so that each change runs it.
    private static FieldValidation<int> Watched(Signal<int> value, List<int> seen, out ScopeHandle scope)
    {
        var validation = new FieldValidation<int>(value, v =>
        {
            seen.Add(v);
            return null;
        });
        scope = Scope.Create(() => validation.Watch(() => _ = validation.Run()));
        return validation;
    }
}
