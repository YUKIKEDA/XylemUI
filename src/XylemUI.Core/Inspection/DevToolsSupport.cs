using System.Diagnostics.CodeAnalysis;

namespace XylemUI;

/// <summary>
/// Where the developer tools join an app (design §12.6): the feature switch that decides whether they can be in it, and the tools
/// themselves once <c>DevTools.Enable</c> has set them.
/// </summary>
internal static class DevToolsSupport
{
    /// <summary>
    /// The name of the switch.
    /// </summary>
    internal const string SwitchName = "XylemUI.DevTools.IsSupported";

    /// <summary>
    /// Gets a value indicating whether the developer tools can be in this app: they can unless the switch is off, as a publish sets it
    /// (<c>XylemUI.Core.targets</c>). NativeAOT then takes it as a constant and leaves out the calls behind it and the tools.
    /// </summary>
    [FeatureSwitchDefinition(SwitchName)]
    internal static bool IsSupported => !AppContext.TryGetSwitch(SwitchName, out bool enabled) || enabled;

    /// <summary>
    /// Gets or sets the tools, or <see langword="null"/> in an app that did not enable them. Set and read on the UI thread.
    /// </summary>
    internal static IDevToolsHost? Host { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an app has started its loop in this process: the tools are enabled before it.
    /// </summary>
    internal static bool HasRun { get; set; }

    /// <summary>
    /// Tells the tools that an app starts, before it makes its first window.
    /// </summary>
    /// <param name="dispatcher">The queue of the app's UI thread.</param>
    internal static void RunStarted(UiDispatcher dispatcher)
    {
        HasRun = true;
        Host?.RunStarted(dispatcher);
    }
}
