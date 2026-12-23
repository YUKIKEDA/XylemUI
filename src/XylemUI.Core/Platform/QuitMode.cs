namespace XylemUI;

/// <summary>
/// When an app ends by itself (design §6.0.1, "アプリが終わる時").
/// </summary>
public enum QuitMode : byte
{
    /// <summary>What the OS's apps do: <see cref="Explicit"/> on macOS, <see cref="LastWindowClosed"/> elsewhere.</summary>
    Default,

    /// <summary>The app ends when the last of its top-level windows closed.</summary>
    LastWindowClosed,

    /// <summary>The app ends only when it asks for it, also with no window open.</summary>
    Explicit,
}
