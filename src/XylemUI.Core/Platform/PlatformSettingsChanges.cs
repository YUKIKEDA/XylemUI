namespace XylemUI;

/// <summary>
/// The values of the OS's settings that one reading changed (<see cref="IPlatformSettings.Changed"/>).
/// </summary>
[Flags]
internal enum PlatformSettingsChanges : ushort
{
    /// <summary>
    /// No value changed.
    /// </summary>
    None = 0,

    /// <summary>
    /// <see cref="IPlatformSettings.ReducesMotion"/> changed.
    /// </summary>
    ReducesMotion = 1,

    /// <summary>
    /// <see cref="IPlatformSettings.TextEditing"/> changed.
    /// </summary>
    TextEditing = 2,

    /// <summary>
    /// <see cref="IPlatformSettings.UiLanguages"/> changed.
    /// </summary>
    UiLanguages = 4,

    /// <summary>
    /// <see cref="IPlatformSettings.Use24HourFormat"/> changed.
    /// </summary>
    Use24HourFormat = 8,

    /// <summary>
    /// <see cref="IPlatformSettings.Appearance"/> changed.
    /// </summary>
    Appearance = 16,

    /// <summary>
    /// <see cref="IPlatformSettings.KeyboardRepeat"/> changed.
    /// </summary>
    KeyboardRepeat = 32,

    /// <summary>
    /// <see cref="IPlatformSettings.MessageDuration"/> changed.
    /// </summary>
    MessageDuration = 64,

    /// <summary>
    /// <see cref="IPlatformSettings.AutoHideScrollBars"/> changed.
    /// </summary>
    AutoHideScrollBars = 128,

    /// <summary>
    /// <see cref="IPlatformSettings.PasswordRevealDisabled"/> changed.
    /// </summary>
    PasswordRevealDisabled = 256,
}
