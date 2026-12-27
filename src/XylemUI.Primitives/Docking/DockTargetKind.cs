namespace XylemUI.Primitives;

/// <summary>
/// The kind of a <see cref="DockTarget"/>.
/// </summary>
internal enum DockTargetKind : byte
{
    /// <summary>The group of the documents' area used last.</summary>
    Documents,

    /// <summary>The group of a panel.</summary>
    Tabs,

    /// <summary>A new group beside the group of a panel.</summary>
    Split,

    /// <summary>An edge of the window.</summary>
    Edge,
}
