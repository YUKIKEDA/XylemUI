namespace XylemUI.Testing;

/// <summary>
/// The OS's settings of a headless app (design §6.0, "Headless"): made from <see cref="HeadlessOptions"/>, so that a test does not
/// depend on the machine it runs on, and changed by the app (<see cref="HeadlessApp.SetSystemLocales"/>,
/// <see cref="HeadlessApp.SetUse24HourFormat"/>, <see cref="HeadlessApp.SetSystemAppearance"/>) as an OS's change is read. A change that makes a value differ raises
/// <see cref="Changed"/> once, marked with that value; one that does not raises nothing.
/// </summary>
/// <remarks>
/// A headless app runs no synchronous render, so the notice is raised at once, where the Windows host raises it through
/// <see cref="SynchronousRenderGuard.RunOrDefer"/>.
/// </remarks>
/// <param name="options">The options whose settings the app has at the start.</param>
internal sealed class HeadlessSettings(HeadlessOptions options) : IPlatformSettings
{
    private string[] _uiLanguages = [.. options.SystemLocales];

    /// <inheritdoc/>
    public event Action<PlatformSettingsChanges>? Changed;

    /// <inheritdoc/>
    public bool ReducesMotion { get; } = options.ReduceMotion;

    /// <inheritdoc/>
    /// <remarks>
    /// The defaults, with no blink unless <see cref="HeadlessOptions.CaretBlink"/>, and the keyboard cues of
    /// <see cref="HeadlessOptions.KeyboardCues"/>.
    /// </remarks>
    public TextEditingSettings TextEditing { get; } =
        (options.CaretBlink ? TextEditingSettings.Default : TextEditingSettings.Default with { CaretBlink = null }) with
        {
            KeyboardCues = options.KeyboardCues,
        };

    /// <inheritdoc/>
    public IReadOnlyList<string> UiLanguages => _uiLanguages;

    /// <inheritdoc/>
    public bool Use24HourFormat { get; private set; } = options.Use24HourFormat;

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="HeadlessOptions.SystemAppearance"/> at the start, which the window core checks when it mounts the root.
    /// </remarks>
    public SystemAppearance Appearance { get; private set; } = options.SystemAppearance;

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="HeadlessOptions.KeyboardRepeat"/> at the start.
    /// </remarks>
    public KeyboardRepeat KeyboardRepeat { get; private set; } = options.KeyboardRepeat;

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="HeadlessOptions.MessageDuration"/> at the start.
    /// </remarks>
    public TimeSpan MessageDuration { get; private set; } = options.MessageDuration;

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="HeadlessOptions.AutoHideScrollBars"/> at the start.
    /// </remarks>
    public bool AutoHideScrollBars { get; private set; } = options.AutoHideScrollBars;

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="HeadlessOptions.PasswordRevealDisabled"/> at the start.
    /// </remarks>
    public bool PasswordRevealDisabled { get; private set; } = options.PasswordRevealDisabled;

    /// <summary>
    /// Sets the OS's languages; tells the change when the list differs from the one before, in its tags or their order.
    /// </summary>
    /// <param name="tags">The tags of the languages, most preferred first; copied.</param>
    public void SetUiLanguages(IReadOnlyList<string> tags)
    {
        string[] next = [.. tags];
        if (!next.AsSpan().SequenceEqual(_uiLanguages))
        {
            _uiLanguages = next;
            Changed?.Invoke(PlatformSettingsChanges.UiLanguages);
        }
    }

    /// <summary>
    /// Sets whether the OS asks for times in 24-hour form; tells the change when the value differs from the one before.
    /// </summary>
    /// <param name="use24HourFormat">Whether times are in 24-hour form.</param>
    public void SetUse24HourFormat(bool use24HourFormat)
    {
        if (use24HourFormat != Use24HourFormat)
        {
            Use24HourFormat = use24HourFormat;
            Changed?.Invoke(PlatformSettingsChanges.Use24HourFormat);
        }
    }

    /// <summary>
    /// Sets the OS's appearance; tells the change when the value differs from the one before, as the Windows host tells only a
    /// reading that changed it (design §13.2, "同じ値はまとめる").
    /// </summary>
    /// <param name="value">The OS's appearance.</param>
    /// <exception cref="ArgumentException">Only one of <see cref="SystemAppearance.HighContrast"/> and
    /// <see cref="SystemAppearance.Contrast"/> says high contrast is on; the value before stays.</exception>
    public void SetAppearance(SystemAppearance value)
    {
        if (WindowAppearance.Check(value, nameof(value)) != Appearance)
        {
            Appearance = value;
            Changed?.Invoke(PlatformSettingsChanges.Appearance);
        }
    }

    /// <summary>
    /// Sets the OS's key repeat; tells the change when the value differs from the one before.
    /// </summary>
    /// <param name="value">The delay before the first repeat and the interval between the repeats after it.</param>
    public void SetKeyboardRepeat(KeyboardRepeat value)
    {
        if (value != KeyboardRepeat)
        {
            KeyboardRepeat = value;
            Changed?.Invoke(PlatformSettingsChanges.KeyboardRepeat);
        }
    }

    /// <summary>
    /// Sets how long the OS shows a notification; tells the change when the value differs from the one before.
    /// </summary>
    /// <param name="value">The time.</param>
    public void SetMessageDuration(TimeSpan value)
    {
        if (value != MessageDuration)
        {
            MessageDuration = value;
            Changed?.Invoke(PlatformSettingsChanges.MessageDuration);
        }
    }

    /// <summary>
    /// Sets whether the OS hides the scroll bars; tells the change when the value differs from the one before.
    /// </summary>
    /// <param name="value">Whether the scroll bars hide.</param>
    public void SetAutoHideScrollBars(bool value)
    {
        if (value != AutoHideScrollBars)
        {
            AutoHideScrollBars = value;
            Changed?.Invoke(PlatformSettingsChanges.AutoHideScrollBars);
        }
    }

    /// <summary>
    /// Sets whether the OS forbids showing a password; tells the change when the value differs from the one before.
    /// </summary>
    /// <param name="value">Whether showing a password is forbidden.</param>
    public void SetPasswordRevealDisabled(bool value)
    {
        if (value != PasswordRevealDisabled)
        {
            PasswordRevealDisabled = value;
            Changed?.Invoke(PlatformSettingsChanges.PasswordRevealDisabled);
        }
    }
}
