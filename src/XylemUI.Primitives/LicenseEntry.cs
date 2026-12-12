using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The license of one package an application uses, which the dialog of the licenses of <see cref="Primitive.AboutDialog"/> shows
/// (design §13.1, "The dialog and flyout group", "About").
/// </summary>
/// <param name="Package">The package's name.</param>
/// <param name="Text">The license's text.</param>
public sealed record LicenseEntry(string Package, string Text)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LicenseEntry";
        }

        var text = RecordText.Begin("LicenseEntry");
        return RecordText.End(text, PrintMembers(text));
    }
}
