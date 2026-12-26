namespace XylemUI;

/// <summary>
/// What the host asks when the user's session ends (design §6.0.3, "OS の終了"; §6.0, "変わる契約"): whether it may end, and to end
/// the app as it does. The app's core answers it.
/// </summary>
internal interface ISessionEnd
{
    /// <summary>
    /// Asks every window, in the order they opened, whether the session may end, with <see cref="WindowCloseReason.OSShutdown"/>;
    /// closes none.
    /// </summary>
    /// <param name="blocker">The first window that stayed open with a text for the OS to show; <see langword="null"/> for none.</param>
    /// <param name="reason">That window's text.</param>
    /// <returns>Whether the session may end.</returns>
    [UiThreadOnly]
    bool Query(out IPlatformWindow? blocker, out string? reason);

    /// <summary>
    /// Ends the app as the session ends, without asking the windows again: closes them in the reverse of the order they opened and
    /// disposes the app's root.
    /// </summary>
    [UiThreadOnly]
    void End();
}
