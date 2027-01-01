using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The smallest and the largest size of a window's client area, in logical pixels: times the display's scale on the screen, so that they
/// follow the window to a display of another scale (design §6.0.1, "窓の大きさの範囲"). 0, the default of each, sets no limit.
/// </summary>
/// <remarks>
/// <para>
/// The user cannot drag the window's edges past them, and a maximized window is no larger than the largest size. The full screen
/// covers its monitor whatever they are. A window whose size is outside them, when it opens or when they change, takes the nearest size
/// inside.
/// </para>
/// <para>
/// With a smallest size equal to the largest in both directions, the user cannot change the window's size: its edges do not move, and its
/// maximize button is disabled (<see cref="WindowControls.CanMaximize"/>). One that is maximized when that begins can be restored.
/// </para>
/// <para>
/// Windows snaps a window to a zone of a snap layout only as far as the smallest size lets it. Microsoft asks for a smallest width of
/// 500 or less, and recommends 330 or less.
/// </para>
/// </remarks>
/// <param name="MinWidth">The smallest width; 0 for none.</param>
/// <param name="MinHeight">The smallest height; 0 for none.</param>
/// <param name="MaxWidth">The largest width; 0 for none.</param>
/// <param name="MaxHeight">The largest height; 0 for none.</param>
public readonly record struct WindowSizeLimits(float MinWidth = 0, float MinHeight = 0, float MaxWidth = 0, float MaxHeight = 0)
{
    /// <summary>
    /// Gets a value indicating whether the user cannot change the window's size: each largest value is set and equal to the smallest.
    /// </summary>
    internal bool IsFixed => MaxWidth > 0 && MaxHeight > 0 && MinWidth == MaxWidth && MinHeight == MaxHeight;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WindowSizeLimits";
        }

        var text = RecordText.Begin("WindowSizeLimits");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns the size nearest to a size inside the limits.
    /// </summary>
    /// <param name="size">The size of a client area, in logical pixels.</param>
    /// <returns>The size.</returns>
    internal Size Clamp(Size size) => new(Clamp(size.Width, MinWidth, MaxWidth), Clamp(size.Height, MinHeight, MaxHeight));

    /// <summary>
    /// Checks the values.
    /// </summary>
    /// <param name="parameter">The parameter of the caller that holds the limits.</param>
    /// <exception cref="ArgumentException">A value is negative or not finite, or a smallest one is above its largest.</exception>
    internal void Verify(string parameter)
    {
        if (!(IsLength(MinWidth) && IsLength(MinHeight) && IsLength(MaxWidth) && IsLength(MaxHeight)))
        {
            throw new ArgumentException("The window's smallest and largest sizes are finite numbers of 0 or more.", parameter);
        }

        if ((MaxWidth > 0 && MinWidth > MaxWidth) || (MaxHeight > 0 && MinHeight > MaxHeight))
        {
            throw new ArgumentException("The window's smallest size is not above its largest.", parameter);
        }
    }

    private static bool IsLength(float value) => value >= 0 && float.IsFinite(value);

    private static float Clamp(float value, float smallest, float largest) => MathF.Max(largest > 0 ? MathF.Min(value, largest) : value, smallest);
}
