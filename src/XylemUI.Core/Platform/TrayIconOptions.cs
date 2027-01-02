using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// An icon of the app in the OS's notification area (design §6.0.3, "トレイ"): its picture, its tooltip, its menu, and what choosing
/// it does. The app adds it with <c>XylemApp.AddTrayIcon</c>.
/// </summary>
/// <param name="Icon">The picture, fitted to the size of a small icon at the DPI of the primary monitor.</param>
/// <param name="ToolTip">The tooltip; Windows shows at most 127 characters, and a longer one is cut.</param>
public sealed record TrayIconOptions(ImageSource Icon, string ToolTip)
{
    /// <summary>
    /// Gets the picture shown while the OS is in high contrast (<see cref="SystemAppearance.HighContrast"/>);
    /// <see langword="null"/> shows <see cref="Icon"/> then too. The icon changes to it, and back, by itself.
    /// </summary>
    public ImageSource? HighContrastIcon { get; init; }

    /// <summary>
    /// Gets what makes the icon's menu, called each time the menu opens (the right button, or the menu key); <see langword="null"/>
    /// for none. An entry that names an action sends it through the window that was active last, and with no window open, to the
    /// app's handlers (<c>XylemApp.OnAction</c>).
    /// </summary>
    public Func<IReadOnlyList<AppMenuItem>>? Menu { get; init; }

    /// <summary>
    /// Gets what choosing the icon does: a click of the left button, or Enter or Space on it in the notification area;
    /// <see langword="null"/> for nothing.
    /// </summary>
    public Action? Invoked { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TrayIconOptions";
        }

        var text = RecordText.Begin("TrayIconOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}
