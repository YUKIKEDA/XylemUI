namespace XylemUI;

/// <summary>
/// What the OS says about motion (design §2.14, "動きを減らす設定"). The framework's own animations follow it by themselves; an app reads it
/// to stop the decorative motion it draws itself, such as from a <see cref="FrameCallback"/>, which the setting does not stop.
/// </summary>
public static class SystemMotion
{
    /// <summary>
    /// Gets the key of whether the OS asks for less motion (design §2.13): a window provides a signal of it at its root, which changes
    /// when the OS's setting does. The key has no default, so a lookup outside a window throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public static Context<IReadOnlySignal<bool>> IsReduced { get; } = new();
}
