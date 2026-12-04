using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace XylemUI.RecordTextSwitches.PlatformWindows;

/// <summary>
/// The feature switch that decides what the <c>ToString</c> of this assembly's records returns (design §0.1, "record の文字"): the
/// compiler's text of the values while it is on, the default, and the type's name when it is off, as a NativeAOT publish sets it
/// (<c>XylemUI.Core.targets</c>). Each shipped assembly has its own copy of this class under its own namespace.
/// </summary>
internal static class RecordText
{
    /// <summary>
    /// The name of the switch, the same in every shipped assembly.
    /// </summary>
    internal const string SwitchName = "XylemUI.RecordValueText.IsSupported";

    /// <summary>
    /// Gets a value indicating whether a record's <c>ToString</c> writes its values. NativeAOT takes it as a constant when the
    /// publish sets the switch, and then leaves out the values' text and the compiler's <c>PrintMembers</c>.
    /// </summary>
    [FeatureSwitchDefinition(SwitchName)]
    internal static bool IsEnabled => !AppContext.TryGetSwitch(SwitchName, out bool enabled) || enabled;

    /// <summary>
    /// Starts the compiler's text of a record: its name and the opening brace.
    /// </summary>
    /// <param name="name">The record's name.</param>
    /// <returns>The builder that the record's <c>PrintMembers</c> writes to.</returns>
    internal static StringBuilder Begin(string name) => new StringBuilder(name).Append(" { ");

    /// <summary>
    /// Ends the compiler's text of a record: a space when <c>PrintMembers</c> wrote a member, then the closing brace.
    /// </summary>
    /// <param name="text">The builder that <see cref="Begin"/> returned.</param>
    /// <param name="printed">What the record's <c>PrintMembers</c> returned.</param>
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
