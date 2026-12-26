namespace XylemUI;

/// <summary>
/// Where a window opens that another one owns and that was given no position (design §6.0.1, "開く時の位置と状態").
/// </summary>
internal static class WindowCentering
{
    /// <summary>
    /// Returns the corner that centers a window on its owner, moved into the work area. On an axis on which the window is longer than the
    /// work area it is at the area's start, as in WPF: its title bar stays within the user's reach, which Avalonia, leaving the window
    /// centered, does not ensure.
    /// </summary>
    /// <param name="owner">The owner's rectangle, in physical pixels of the virtual screen, as all the values here; the work area for a
    /// minimized owner, which has no place on the screen.</param>
    /// <param name="width">The window's width.</param>
    /// <param name="height">The window's height.</param>
    /// <param name="workArea">The work area of the owner's monitor.</param>
    /// <returns>The corner.</returns>
    public static ScreenPoint Corner(Rect owner, int width, int height, Rect workArea) =>
        new(Along(owner.X, owner.Width, width, workArea.X, workArea.Width), Along(owner.Y, owner.Height, height, workArea.Y, workArea.Height));

    private static int Along(float ownerStart, float ownerLength, int length, float areaStart, float areaLength)
    {
        float start = ownerStart + ((ownerLength - length) / 2);
        float last = areaStart + areaLength - length;
        return (int)MathF.Floor(Math.Max(Math.Min(start, last), areaStart));
    }
}
