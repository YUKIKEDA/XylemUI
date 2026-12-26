namespace XylemUI.DevToolsCli;

/// <summary>
/// Where a command line gives a field.
/// </summary>
internal enum FieldPlace
{
    /// <summary>After an option of the field's name, as <c>--depth 2</c>.</summary>
    Option,

    /// <summary>As the command's argument without an option.</summary>
    Argument,

    /// <summary>In a way of its own, which <see cref="CommandLine"/> knows: a node's number as an argument, a point as <c>--at x,y</c>.</summary>
    Special,
}
