namespace XylemUI.DevToolsCli;

/// <summary>
/// What a field of a request holds.
/// </summary>
internal enum FieldKind
{
    /// <summary>A text.</summary>
    Text,

    /// <summary>A whole number from 0.</summary>
    Count,

    /// <summary>A number of logical pixels.</summary>
    Coordinate,

    /// <summary>
    /// True or false; an option without a value.
    /// </summary>
    Flag,
}
