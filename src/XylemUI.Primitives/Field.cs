namespace XylemUI.Primitives;

/// <content>
/// The form frame: the field and the form (design §13.1, "文字の入力の組", "フォームの枠").
/// </content>
public static partial class Primitive
{
    private static readonly FieldOptions DefaultFieldOptions = new();

    /// <summary>
    /// Makes a field (design §13.1, "フォームの枠"): it makes the control inside its <see cref="FieldContext"/>, relates the control's
    /// node (or the node a part inside it attached) to the label (labelled-by), to the message and the help (described-by, in that
    /// order), and, while the message shown is an error, to the message as its error message and as <see cref="SemanticsStates.Invalid"/>;
    /// with <see cref="FieldOptions.Required"/>, the node is <see cref="SemanticsStates.Required"/>. The message shown is the first error
    /// a part reports, else the validation's error, else the app's message. The field registers with the nearest
    /// <see cref="Form"/>, and runs its validation by itself when the validation's timing says, at a change of the value or when the
    /// focus leaves the node; outside a form, a field of one line inside it that sends its text with Enter runs it first. The field has
    /// no role and no look: <see cref="FieldOptions.Layout"/> lays out the parts, which a column stacks by default.
    /// </summary>
    /// <param name="label">The label; <c>default</c> for a field with no label.</param>
    /// <param name="control">Makes the control, in which a part finds the field with <see cref="FieldContext.Current"/>.</param>
    /// <param name="options">What the field holds besides its label and its control; <see langword="null"/> for none.</param>
    /// <returns>The field, laid out.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, the calling thread
    /// is not the UI thread, or the validation is given to another field.</exception>
    /// <exception cref="ArgumentException">The control is no node, or the node a part attached is of another window; or the label is the
    /// control's node, of another window, or removed.</exception>
    [UiThreadOnly]
    public static Element Field(Element label, Func<Element> control, FieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(control);
        UiThread.VerifyAccess();
        RequireScope(nameof(Field));
        return new FieldEntry(options ?? DefaultFieldOptions).Build(label, control);
    }

    /// <summary>
    /// Makes a form (design §13.1, "`Form`"): the fields made inside <paramref name="content"/> register with
    /// <paramref name="state"/>, the nearest form's when forms nest, and leave it when they are disposed. The form sends nothing at
    /// Enter: Enter is a field's or a dialog's default button's.
    /// </summary>
    /// <param name="state">The form's state, which validates, resets, and clears its fields.</param>
    /// <param name="content">Makes the content.</param>
    /// <returns>The element the content made.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, there is no current scope, or the calling
    /// thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static Element Form(FormState state, Func<Element> content)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(content);
        UiThread.VerifyAccess();
        RequireScope(nameof(Form));
        return FormState.Key.Provide(state, content);
    }
}
