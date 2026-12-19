using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The action a toast offers (design §13.1, "The status and notification group", "Toast"): a button with the label, which closes
/// the toast and then runs the action. A toast with an action does not close by itself.
/// </summary>
/// <param name="Label">The button's text.</param>
/// <param name="OnInvoke">What the button runs, on the UI thread, after the toast started to close.</param>
public readonly record struct ToastAction(string Label, Action OnInvoke)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ToastAction";
        }

        var text = RecordText.Begin("ToastAction");
        return RecordText.End(text, PrintMembers(text));
    }
}
