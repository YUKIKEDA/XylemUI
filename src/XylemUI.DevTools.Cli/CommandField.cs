namespace XylemUI.DevToolsCli;

/// <summary>
/// A field of a command's request (design §12.6).
/// </summary>
/// <param name="Name">The name in the request.</param>
/// <param name="Kind">What it holds.</param>
/// <param name="Place">Where a command line gives it.</param>
/// <param name="Description">What it is, for an AI agent.</param>
/// <param name="IsRequired">Whether the command cannot do without it.</param>
internal sealed record CommandField(string Name, FieldKind Kind, FieldPlace Place, string Description, bool IsRequired = false);
