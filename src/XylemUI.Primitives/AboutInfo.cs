using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What <see cref="Primitive.AboutDialog"/> shows of an application (design §13.1, "The dialog and flyout group", "About"): the app
/// gives the values; nothing is read from the assembly's attributes.
/// </summary>
/// <param name="ApplicationName">The application's name, which the dialog's title holds.</param>
public sealed record AboutInfo(string ApplicationName)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AboutInfo";
        }

        var text = RecordText.Begin("AboutInfo");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the version of this build of the application; <see langword="null"/> shows none.
    /// </summary>
    public string? Version { get; init; }

    /// <summary>
    /// Gets what makes the application's icon, shown before the texts; <see langword="null"/> shows none.
    /// </summary>
    public Func<Element>? Icon { get; init; }

    /// <summary>
    /// Gets the small print, such as the copyright; <see langword="null"/> shows none.
    /// </summary>
    public string? Legalese { get; init; }

    /// <summary>
    /// Gets the application's web site, shown as a link that opens it with the window's launcher; <see langword="null"/> shows none.
    /// </summary>
    public Uri? Website { get; init; }

    /// <summary>
    /// Gets the licenses of the software the application uses, which the dialog's "View licenses" button shows; with
    /// <see langword="null"/> or none, the dialog has no such button.
    /// </summary>
    public IReadOnlyList<LicenseEntry>? Licenses { get; init; }
}
