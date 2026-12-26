namespace XylemUI;

/// <summary>
/// The kinds of error in a reply, which a program tells apart.
/// </summary>
internal static class DevToolsError
{
    /// <summary>The line is not JSON.</summary>
    public const string BadJson = "bad_json";

    /// <summary>The line is JSON, but not a request: a field is missing, unknown, or of another type.</summary>
    public const string BadRequest = "bad_request";

    /// <summary>The app has no such command.</summary>
    public const string UnknownCommand = "unknown_command";

    /// <summary>The line is longer than the app reads; the app closes the connection after it.</summary>
    public const string LineTooLong = "line_too_long";

    /// <summary>No node or window matches.</summary>
    public const string NotFound = "not_found";

    /// <summary>More than one node matches, and the command wants one.</summary>
    public const string Ambiguous = "ambiguous";

    /// <summary>Another node takes the pointer at the point to press; the reply has its number.</summary>
    public const string Covered = "covered";

    /// <summary>The window or the node does not show, so there is nothing to press or to take a picture of.</summary>
    public const string NotShown = "not_shown";

    /// <summary>The command threw.</summary>
    public const string Failed = "failed";
}
