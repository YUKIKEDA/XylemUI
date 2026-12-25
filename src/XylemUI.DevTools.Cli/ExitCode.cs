namespace XylemUI.DevToolsCli;

/// <summary>
/// The numbers the tool ends with (design §12.6).
/// </summary>
internal static class ExitCode
{
    /// <summary>The command did its work.</summary>
    public const int Success = 0;

    /// <summary>The app answered that the command failed, or the picture could not be written.</summary>
    public const int Failed = 1;

    /// <summary>The command is written wrongly.</summary>
    public const int Usage = 2;

    /// <summary>There is no app to talk to, there are several, or the connection failed.</summary>
    public const int NoApp = 3;
}
