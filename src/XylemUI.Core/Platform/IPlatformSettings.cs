namespace XylemUI;

/// <summary>
/// The OS's settings that a window's tree takes (design §6.0, "OS settings"): one object of the app tier, which every window core of
/// the UI thread reads. How text is drawn is not here: it is read for the monitor of each window
/// (<see cref="IPlatformWindow.TextRendering"/>).
/// </summary>
/// <remarks>
/// It belongs to the UI thread. The host reads the values when it makes the object and again when the OS tells it that a setting
/// changed; a reading that changed values raises <see cref="Changed"/> once, marked with the values that changed, and a reading that
/// changed none raises nothing.
/// </remarks>
internal interface IPlatformSettings
{
    /// <summary>
    /// Occurs on the UI thread once for each reading that changed values, with the values that changed. A host whose readings can
    /// come during a synchronous render raises it through <see cref="SynchronousRenderGuard.RunOrDefer"/>, so that it runs after the
    /// render (design §2.11.1).
    /// </summary>
    event Action<PlatformSettingsChanges>? Changed;

    /// <summary>
    /// Gets a value indicating whether the OS asks for less motion (design §2.14, "Reduced motion").
    /// </summary>
    bool ReducesMotion { get; }

    /// <summary>
    /// Gets the OS's settings a text field draws with: the caret's blink and width, the selection's colors, whether access keys
    /// are always underlined, and how far a press moves before a drag starts (design §4.9).
    /// </summary>
    TextEditingSettings TextEditing { get; }

    /// <summary>
    /// Gets the tags of the OS's preferred languages, most preferred first (design §4.11, "The OS's languages").
    /// </summary>
    IReadOnlyList<string> UiLanguages { get; }

    /// <summary>
    /// Gets a value indicating whether the OS asks for times in 24-hour form (design §4.11, "The key of the 24-hour form").
    /// </summary>
    bool Use24HourFormat { get; }

    /// <summary>
    /// Gets the OS's appearance: light or dark, high contrast and its colors, and the accent color (design §13.2, "OS の見た目"). A
    /// host that does not read it gives the default value: light, with high contrast off and no accent color.
    /// </summary>
    SystemAppearance Appearance { get; }

    /// <summary>
    /// Gets the OS's key repeat: the delay before a held key's first repeat and the interval between the repeats after it, the
    /// default of a repeat button (design §13.1, "RepeatButton"). A host that cannot read it gives
    /// <see cref="KeyboardRepeat.Default"/>. A part reads it when it is pressed, so a change while it is held applies from the next
    /// press.
    /// </summary>
    KeyboardRepeat KeyboardRepeat { get; }

    /// <summary>
    /// Gets how long the OS shows a notification (design §13.1, "The status and notification group", "Toast"): the default time of a
    /// toast in a window. Windows' "Dismiss notifications after this amount of time" (<c>SPI_GETMESSAGEDURATION</c>). A host that
    /// cannot read it gives <see cref="DefaultMessageDuration"/>. A toast reads it when it shows, so a change applies from the next
    /// toast.
    /// </summary>
    TimeSpan MessageDuration { get; }

    /// <summary>
    /// Gets a value indicating whether the OS hides the scroll bars until the content scrolls or the pointer moves over it, where
    /// it would otherwise show them always (design §13.1, "The scroll group"): Windows' <c>UISettings.AutoHideScrollBars</c>, false
    /// while "Always show scrollbars" is on. A host that cannot read it gives <see langword="true"/>, Windows' default.
    /// </summary>
    bool AutoHideScrollBars { get; }

    /// <summary>
    /// Gets a value indicating whether the OS forbids showing the text of a password field (design §13.1, "文字の入力の組",
    /// "見せるボタンのキーとポリシー"): Windows' group policy <c>CredUI\DisablePasswordReveal</c>. A host that cannot read it gives
    /// <see langword="false"/>.
    /// </summary>
    bool PasswordRevealDisabled { get; }

    /// <summary>
    /// Gets the time a host that cannot read <see cref="MessageDuration"/> gives: 5 seconds, WinUI's when Windows' value cannot be
    /// read (microsoft-ui-xaml <c>3f2cbed9</c>, <c>dxaml/xcp/dxaml/lib/ToolTipService_Partial.h</c>, line 19).
    /// </summary>
    static TimeSpan DefaultMessageDuration => TimeSpan.FromSeconds(5);
}
