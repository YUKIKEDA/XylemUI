using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A closed tool and the place it comes back to (design §13.1, "ドッキング", question 4).
/// </summary>
/// <param name="Id">The tool.</param>
/// <param name="Place">Where <see cref="DockLayout.Show"/> puts it again.</param>
public sealed record DockHidden(string Id, DockTarget Place)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockHidden";
        }

        var text = RecordText.Begin("DockHidden");
        return RecordText.End(text, PrintMembers(text));
    }
}
