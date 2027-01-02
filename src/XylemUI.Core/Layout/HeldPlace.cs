namespace XylemUI;

/// <summary>
/// What a virtualized list as long as its rows holds where it shows, while a layout pass measures rows (design §3.4, "長さの限りが無い場所の
/// 一覧"); of the lists in one container, the largest value holds it.
/// </summary>
internal enum HoldKind
{
    /// <summary>
    /// Nothing: the list is after the viewport's end.
    /// </summary>
    None,

    /// <summary>
    /// The end of the list, which is before the viewport's start: what follows the list shows.
    /// </summary>
    End,

    /// <summary>
    /// The row at the viewport's start, or the list's start when that shows.
    /// </summary>
    Row,

    /// <summary>
    /// The end of a list that follows it (<see cref="VirtualOptions.FollowEnd"/>).
    /// </summary>
    FollowedEnd,

    /// <summary>
    /// The row that the app or a key moved the container to by its index, until it is laid out.
    /// </summary>
    Target,
}

/// <summary>
/// A place in a scroll container's content that is to show where it did once the layout pass is done.
/// </summary>
internal struct HeldPlace
{
    /// <summary>
    /// The container.
    /// </summary>
    public NodeHandle Scroller;

    /// <summary>
    /// The node the place is measured from: the container, or a row of it when it is a list with a length of its own.
    /// </summary>
    public NodeHandle From;

    /// <summary>
    /// The box of the list that holds the place.
    /// </summary>
    public NodeHandle Box;

    /// <summary>
    /// Whether the place is along the horizontal axis.
    /// </summary>
    public bool Horizontal;

    /// <summary>
    /// What is held.
    /// </summary>
    public HoldKind Kind;

    /// <summary>
    /// The round of the materialization stage that took it.
    /// </summary>
    public int Round;

    /// <summary>
    /// Where the place was before the pass.
    /// </summary>
    public float At;

    /// <summary>
    /// Whether the container was at its end.
    /// </summary>
    public bool PageAtEnd;

    /// <summary>
    /// How far the container is to move.
    /// </summary>
    public float Owed;
}
