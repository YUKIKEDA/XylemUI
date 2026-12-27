using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A floating window of a dock (design §13.1, "浮いた窓"): a tree of its own, which may be split as the main window's (question 5).
/// </summary>
/// <param name="Content">The window's tree.</param>
/// <param name="Bounds">The window's top left corner and size, in the logical pixels of the screen that place an owned window (design §6.0.1); a size of 0
/// lets the dock make the window at the panel's present size, centered on its owner.</param>
/// <param name="State">How the window is shown.</param>
public sealed record DockWindow(DockNode Content, Rect Bounds, WindowState State)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockWindow";
        }

        var text = RecordText.Begin("DockWindow");
        return RecordText.End(text, PrintMembers(text));
    }
}
