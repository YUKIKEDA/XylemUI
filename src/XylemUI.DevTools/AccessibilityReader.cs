namespace XylemUI;

/// <summary>
/// One of those that read the accessibility trees of the app's windows for the developer tools: the tools' window, and the commands.
/// A tree that they made is dropped once none of them reads it, since every change of the app's layout costs more while there is one
/// (design §12.6). One that assistive technology reads stays.
/// </summary>
internal sealed class AccessibilityReader
{
    private readonly List<InspectedWindow> _windows = [];

    /// <summary>
    /// Gets a value indicating whether it holds a tree.
    /// </summary>
    public bool IsReading => _windows.Count > 0;

    /// <summary>
    /// Brings a window's tree up to date, made when there is none, and holds it until <see cref="Stop"/>.
    /// </summary>
    /// <param name="window">The window.</param>
    public void Read(InspectedWindow window)
    {
        _ = _windows.RemoveAll(static held => held.Core.IsClosed);
        if (!_windows.Contains(window))
        {
            window.HoldAccessibility();
            _windows.Add(window);
        }

        window.Core.UiWindow.Accessibility.Update();
    }

    /// <summary>
    /// Holds no tree any more.
    /// </summary>
    public void Stop()
    {
        foreach (InspectedWindow window in _windows)
        {
            window.ReleaseAccessibility();
        }

        _windows.Clear();
    }
}
