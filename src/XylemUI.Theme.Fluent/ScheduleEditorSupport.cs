using System.Diagnostics.CodeAnalysis;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// Whether the app has the standard editor of a schedule (design §13.1, "予定表", "入力の画面"). An app that always gives an
/// <see cref="XylemUI.Primitives.ScheduleOptions{TKey}.OpenEditor"/> turns it off in its project, and ILC then leaves the editor's
/// code out: that the option is given is known only as the app runs.
/// </summary>
internal static class ScheduleEditorSupport
{
    /// <summary>
    /// The switch's name.
    /// </summary>
    internal const string SwitchName = "XylemUI.ScheduleEditor.IsSupported";

    /// <summary>
    /// Gets a value indicating whether the editor is there; <see langword="true"/> unless the project turned it off.
    /// </summary>
    [FeatureSwitchDefinition(SwitchName)]
    internal static bool IsSupported => !AppContext.TryGetSwitch(SwitchName, out bool enabled) || enabled;
}
