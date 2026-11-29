using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace XylemUI.RecordTextSwitches.PlatformWindows;

/// <summary>
/// Spike TH3 (Issue #1004): the feature switch that keeps a record's value text. On by default; a NativeAOT publish turns it off,
/// and ILC then drops the value text and the compiler's <c>PrintMembers</c>.
/// </summary>
internal static class RecordText
{
    /// <summary>
    /// The switch's name.
    /// </summary>
    internal const string SwitchName = "XylemUI.RecordValueText.IsSupported";

    /// <summary>
    /// Gets a value indicating whether a record's <c>ToString</c> writes its values.
    /// </summary>
    [FeatureSwitchDefinition(SwitchName)]
    internal static bool IsEnabled => !AppContext.TryGetSwitch(SwitchName, out bool enabled) || enabled;

    /// <summary>
    /// Starts the compiler's text of a record: its name and the opening brace.
    /// </summary>
    /// <param name="name">The record's name.</param>
    /// <returns>The builder that <c>PrintMembers</c> writes to.</returns>
    internal static StringBuilder Begin(string name) => new StringBuilder(name).Append(" { ");

    /// <summary>
    /// Ends the compiler's text of a record.
    /// </summary>
    /// <param name="text">The builder.</param>
    /// <param name="printed">What <c>PrintMembers</c> returned.</param>
    /// <returns>The text.</returns>
    internal static string End(StringBuilder text, bool printed)
    {
        if (printed)
        {
            text.Append(' ');
        }

        return text.Append('}').ToString();
    }
}
