using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The id of a node of the accessibility tree (design §6): a number given when the node is made, never given again, so that a node
/// made for a node of the UI tree that reuses a freed slot has another (AccessKit's node id is 64 bits).
/// </summary>
/// <param name="Value">The number.</param>
internal readonly record struct AccessibilityNodeId(ulong Value)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AccessibilityNodeId";
        }

        var text = RecordText.Begin("AccessibilityNodeId");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// What became of a node of the accessibility tree in an update (design §6).
/// </summary>
internal enum AccessibilityChangeKind : byte
{
    /// <summary>The node was made: everything of it is new.</summary>
    Added,

    /// <summary>The node's values or children changed.</summary>
    Updated,

    /// <summary>The node went away.</summary>
    Removed,
}

/// <summary>
/// A node of the accessibility tree that an update made, changed, or took away (design §6, <c>IAccessibilityBridge</c>).
/// </summary>
/// <param name="Id">The node's id.</param>
/// <param name="Kind">What became of it.</param>
internal readonly record struct AccessibilityChange(AccessibilityNodeId Id, AccessibilityChangeKind Kind)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AccessibilityChange";
        }

        var text = RecordText.Begin("AccessibilityChange");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The states of a node of the accessibility tree, read from its pseudo-states, its input, and its information (design §4.4.1).
/// </summary>
[Flags]
internal enum AccessibilityStates : uint
{
    /// <summary>No state.</summary>
    None = 0,

    /// <summary>The node is disabled (its pseudo-state).</summary>
    Disabled = 1,

    /// <summary>The node holds the focus.</summary>
    Focused = 2,

    /// <summary>The node can take the focus.</summary>
    Focusable = 4,

    /// <summary>
    /// The node opens and closes: it anchors a popup it opens, or the app's states say so (<see cref="SemanticsStates.Expandable"/>).
    /// </summary>
    Expandable = 8,

    /// <summary>The node is open: its popup (its pseudo-state <c>Open</c>), or the app's states say so.</summary>
    Expanded = 16,

    /// <summary>The node is checked.</summary>
    Checked = 32,

    /// <summary>The node is checked in part.</summary>
    Mixed = 64,

    /// <summary>The node is selected.</summary>
    Selected = 128,

    /// <summary>The node's value cannot be changed.</summary>
    ReadOnly = 256,

    /// <summary>The node needs a value.</summary>
    Required = 512,

    /// <summary>The node is a text field of many lines (AccessKit's <c>MultilineTextInput</c>).</summary>
    Multiline = 1024,

    /// <summary>The node is a password field (AccessKit's <c>PasswordInput</c>).</summary>
    Password = 2048,

    /// <summary>The node has a click handler of its own, in the bubble phase: assistive technology can click it.</summary>
    Clickable = 4096,

    /// <summary>The node scrolls and clips its children: AccessKit leaves out the nodes outside its box.</summary>
    ClipsChildren = 8192,

    /// <summary>The node's value is not valid.</summary>
    Invalid = 16384,

    /// <summary>More than one of the node's items can be selected.</summary>
    Multiselectable = 32768,

    /// <summary>The node is changing.</summary>
    Busy = 65536,

    /// <summary>The node keeps the rest of the window from being used.</summary>
    Modal = 131072,

    /// <summary>The node has a handler of assistive technology's Increment (<see cref="ElementExtensions.OnIncrement"/>).</summary>
    Increments = 262144,

    /// <summary>The node has a handler of assistive technology's Decrement (<see cref="ElementExtensions.OnDecrement"/>).</summary>
    Decrements = 524288,

    /// <summary>The node has a handler of a number assistive technology sets (<see cref="ElementExtensions.OnSetRangeValue"/>).</summary>
    SetsRangeValue = 1048576,

    /// <summary>The node has a handler of assistive technology's Expand or Collapse (<see cref="ElementExtensions.OnExpand"/>).</summary>
    ExpandsByHandler = 2097152,

    /// <summary>The node is checked or not, whatever its role (<see cref="SemanticsStates.Checkable"/>).</summary>
    Checkable = 4194304,

    /// <summary>
    /// The node takes assistive technology's ScrollUp: a scroll container that can move back on its vertical axis, or a node with a
    /// handler (<see cref="ElementExtensions.OnScrollUp"/>).
    /// </summary>
    ScrollsUp = 8388608,

    /// <summary>The node takes ScrollDown: a scroll container that can move on on its vertical axis, or a node with a handler.</summary>
    ScrollsDown = 16777216,

    /// <summary>The node takes ScrollLeft: a scroll container that can move back on its horizontal axis, or a node with a handler.</summary>
    ScrollsLeft = 33554432,

    /// <summary>The node takes ScrollRight: a scroll container that can move on on its horizontal axis, or a node with a handler.</summary>
    ScrollsRight = 67108864,

    /// <summary>The node takes SetScrollOffset: a scroll container with room to scroll, or a node with a handler.</summary>
    SetsScrollOffset = 134217728,

    /// <summary>The node is an item that can be selected, whether it is or not (<see cref="SemanticsStates.Selectable"/>).</summary>
    Selectable = 268435456,

    /// <summary>
    /// The node is a combo box the user types in (AccessKit's <c>EditableComboBox</c>): a text field with a list of candidates, whose
    /// value is its text and whose content is no node of its own (design §13.1, "文字の入力の組", "候補の一覧を付けた欄の役").
    /// </summary>
    Editable = 536870912,
}

/// <summary>
/// A node of the accessibility tree (design §4.4.1, "The shape of P02g"): what it is, for which node of the UI tree, where it is in
/// its parent's coordinates, and its children. The Platform reads it and never changes it (Invariant 10).
/// </summary>
/// <param name="id">The node's id.</param>
/// <param name="node">The node of the UI tree it stands for.</param>
internal sealed class AccessibilityNode(AccessibilityNodeId id, NodeHandle node)
{
    // The node's value in a range, but the steps, which are in the side object: a node with a range and no step holds what it held
    // before row AX1.
    private RangeValues? _range;

    // The node's name (design §4.4.1, "The buffer of a name"): a string, the one the app or a part gave or a built name made a string
    // when it was read; or a char[], a name the tree built from text (the content's, the labels', the children's), its length in the
    // first two chars and its text after them, or, kept by Renew, none (the length -1). The buffer is reused and grows only when a
    // name needs more, so that a name that changes makes no string. One field, so that the node is no larger for the buffer, and a
    // built name takes what its string took.
    private object? _name;

    /// <summary>
    /// Gets the node's id.
    /// </summary>
    public AccessibilityNodeId Id { get; private set; } = id;

    /// <summary>
    /// Gets the node of the UI tree it stands for.
    /// </summary>
    public NodeHandle Node { get; } = node;

    /// <summary>
    /// Gets or sets the node's parent; <see langword="null"/> for the root.
    /// </summary>
    public AccessibilityNode? Parent { get; set; }

    /// <summary>
    /// Gets or sets the node's role.
    /// </summary>
    public SemanticsRole Role { get; set; }

    /// <summary>
    /// Gets or sets the node's name. A name the tree built in place (<see cref="SetName"/>) is made a string when it is read, which
    /// the node then holds in place of the buffer until the name changes; the Platform reads <see cref="NameText"/>, which makes none.
    /// </summary>
    public string? Name
    {
        get => _name is char[] built ? BuiltName(built) : (string?)_name;
        set => _name = value;
    }

    /// <summary>
    /// Gets a value indicating whether the node has a name, an empty one included.
    /// </summary>
    internal bool HasName => _name is string || (_name is char[] built && LengthOf(built) >= 0);

    /// <summary>
    /// Gets the node's name when it is a string, given or made when it was read; <see langword="null"/> for a name in the buffer and
    /// for none.
    /// </summary>
    internal string? NameString => _name as string;

    /// <summary>
    /// Gets the node's name with no string made; empty when it has none (<see cref="HasName"/> tells the two apart).
    /// </summary>
    internal ReadOnlySpan<char> NameText =>
        _name is char[] built ? (LengthOf(built) < 0 ? default : built.AsSpan(2, LengthOf(built))) : (string?)_name;

    /// <summary>
    /// Returns whether the node's name is <paramref name="name"/>: both none, or the same text.
    /// </summary>
    /// <param name="name">The name; <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> when the names are the same.</returns>
    internal bool HasNameOf(string? name) => name is null ? !HasName : HasName && NameText.SequenceEqual(name);

    /// <summary>
    /// Returns whether the node's name is the text of <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the node has a name of that text.</returns>
    internal bool HasNameOf(StringBuilder name) => HasName && name.Equals(NameText);

    /// <summary>
    /// Copies <paramref name="name"/> into the node's buffer as its name, growing the buffer only when the name needs more. A node
    /// whose name is a string (given, or read) makes a buffer again.
    /// </summary>
    /// <param name="name">The name the tree built.</param>
    internal void SetName(StringBuilder name)
    {
        char[]? built = _name as char[];
        if (built is null || built.Length < name.Length + 2)
        {
            built = new char[Math.Max(name.Length + 2, (built?.Length ?? 0) * 2)];
        }

        name.CopyTo(0, built.AsSpan(2), name.Length);
        (built[0], built[1]) = ((char)name.Length, (char)(name.Length >> 16));
        _name = built;
    }

    /// <summary>
    /// Makes the node a new node for the same node of the UI tree, under <paramref name="id"/>: it holds nothing it held, as when it
    /// was made, but keeps its lists of children and links, emptied, its name's buffer, holding no name, its side object, at its
    /// defaults with its lists emptied, and a field's text runs, whose nodes the tree names again (design §4.4.1, "A hidden node"),
    /// so that a node shown again after it was hidden makes nothing.
    /// </summary>
    /// <param name="id">The new id.</param>
    internal void Renew(AccessibilityNodeId id)
    {
        Rename(id);
        Clear();
    }

    /// <summary>
    /// Gives the node a new id, and keeps all it holds: a run of a field's text kept while the field was hidden, whose values stay
    /// right for the text.
    /// </summary>
    /// <param name="id">The new id.</param>
    internal void Rename(AccessibilityNodeId id) => Id = id;

    // The values of a node as made, but the lists and the side object, which are emptied for the next use.
    private void Clear()
    {
        _range = null;
        if (_name is char[] built)
        {
            (built[0], built[1]) = (char.MaxValue, char.MaxValue);
        }
        else
        {
            _name = null;
        }

        Parent = null;
        Role = default;
        Description = null;
        Value = null;
        Placeholder = null;
        Url = null;
        States = default;
        Bounds = default;
        ChildOffset = default;
        ScrollRange = default;
        PositionInSet = -1;
        SizeOfSet = -1;
        LinkIndex = -1;
        Links.Clear();
        AutomationId = null;
        Children.Clear();
        More?.Reset();
        RowIndex = -1;
        InOutline = false;
        PlaceFromList = false;
        CountFromList = false;
        Stamp = 0;
        Depth = 0;
        QueuedWhole = false;
        PartHead = -1;
        JoinsNames = false;
        JoinQueued = false;
    }

    // The length of a built name, in the first two chars of its buffer: -1 for a buffer kept by Renew that holds no name.
    private static int LengthOf(char[] built) => built[0] | (built[1] << 16);

    // A built name made a string, which the node then holds in place of the buffer; none for a buffer that holds no name.
    private string? BuiltName(char[] built) => LengthOf(built) < 0 ? null : (string)(_name = new string(built, 2, LengthOf(built)));

    /// <summary>
    /// Gets or sets the node's description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the node's value as text.
    /// </summary>
    public string? Value { get; set; }

    /// <summary>
    /// Gets or sets the text a text field shows while it is empty.
    /// </summary>
    public string? Placeholder { get; set; }

    /// <summary>
    /// Gets or sets the URI a hyperlink opens, as text (design §4.8, "URI を開くリンク"; §13.1, "HyperlinkButton の URI").
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// Gets or sets the node's states.
    /// </summary>
    public AccessibilityStates States { get; set; }

    /// <summary>
    /// Gets or sets the node's value in a range.
    /// </summary>
    public SemanticsRange? Range
    {
        get => RangeOf();
        set => SetRange(value);
    }

    /// <summary>
    /// Gets or sets the node's border box in its parent's coordinates: from the parent's border box, before the parent moves its
    /// children by its scroll position.
    /// </summary>
    public Rect Bounds { get; set; }

    /// <summary>
    /// Gets or sets how far the node moves its children: minus its scroll position, for a box that scrolls.
    /// </summary>
    public Vector2 ChildOffset { get; set; }

    /// <summary>
    /// Gets or sets how a box that zooms scales its children (design §7, "Gestures"): 1 for any other node. It is on the side object,
    /// as few boxes zoom.
    /// </summary>
    public float ChildScale
    {
        get => More?.ChildScale ?? 1;
        set => SetChildScale(value);
    }

    /// <summary>
    /// Gets or sets how far a box that zooms moves its children besides its scroll position: the start of its padding box times one
    /// less the factor, plus the room the smaller content leaves. A child's point p is at p × <see cref="ChildScale"/> +
    /// <see cref="ChildShift"/> + <see cref="ChildOffset"/> in the node's border box; zero for a node that does not zoom. It is on the
    /// side object, as <see cref="ChildScale"/>.
    /// </summary>
    public Vector2 ChildShift
    {
        get => More?.ChildShift ?? default;
        set => SetChildShift(value);
    }

    /// <summary>
    /// Gets or sets the largest scroll position of a box that scrolls, or zero for a node that does not.
    /// </summary>
    public Size ScrollRange { get; set; }

    /// <summary>
    /// Gets or sets the node's place in its set, from 0 as AccessKit counts it: the app's <see cref="AccessibilityInfo.PositionInSet"/>
    /// less 1, else a virtualized list's row's place; -1 for none.
    /// </summary>
    public int PositionInSet { get; set; } = -1;

    /// <summary>
    /// Gets or sets the number of the items of the set the node holds: the app's <see cref="AccessibilityInfo.SizeOfSet"/>, else the
    /// number of a virtualized list's items, for its box's node; -1 for none.
    /// </summary>
    public int SizeOfSet { get; set; } = -1;

    /// <summary>
    /// Gets or sets the index of the link in its text leaf's ranges, for the node of a link range, or -1 for another node.
    /// </summary>
    public int LinkIndex { get; set; } = -1;

    /// <summary>
    /// Gets the nodes of a text leaf's link ranges, which come after its children (design §4.8).
    /// </summary>
    public List<AccessibilityNode> Links { get; } = [];

    /// <summary>
    /// Gets or sets the test ID of the node, which is its automation ID.
    /// </summary>
    public string? AutomationId { get; set; }

    /// <summary>
    /// Gets the node's children, in the order of the tree.
    /// </summary>
    public List<AccessibilityNode> Children { get; } = [];

    /// <summary>
    /// Gets the values row AX1 added to a node (design §4.4.1, "The shape AX1 adds"), made when the node first takes one of them and
    /// kept after; <see langword="null"/> for a node that never took one, which pays one reference for them.
    /// </summary>
    internal AccessibilityNodeMore? More { get; private set; }

    /// <summary>
    /// Gets or sets the node's level, from 0 as AccessKit counts it: the app's <see cref="AccessibilityInfo.Level"/> less 1; -1 for
    /// none.
    /// </summary>
    public int Level
    {
        get => More?.Level ?? -1;
        set => SetLevel(value);
    }

    /// <summary>
    /// Gets or sets how a change of the node's name is read out: the app's or its part's, else its role's own;
    /// <see cref="SemanticsLive.Inherit"/> when none, which AccessKit takes from the node above.
    /// </summary>
    public SemanticsLive Live
    {
        get => More?.Live ?? SemanticsLive.Inherit;
        set => SetLive(value);
    }

    /// <summary>
    /// Gets or sets which way the node's items run; <see cref="SemanticsOrientation.None"/> for none given.
    /// </summary>
    public SemanticsOrientation Orientation
    {
        get => More?.Orientation ?? SemanticsOrientation.None;
        set => SetOrientation(value);
    }

    /// <summary>
    /// Gets or sets which current item of its set the node is; <see cref="SemanticsCurrent.None"/> for none, which is not written.
    /// </summary>
    public SemanticsCurrent Current
    {
        get => More?.Current ?? SemanticsCurrent.None;
        set => SetCurrent(value);
    }

    /// <summary>
    /// Gets or sets what kind of popup the node opens; <see cref="SemanticsPopup.None"/> for none, which is not written.
    /// </summary>
    public SemanticsPopup Popup
    {
        get => More?.Popup ?? SemanticsPopup.None;
        set => SetPopup(value);
    }

    /// <summary>
    /// Gets or sets the text of what kind of part the node is, over its role's own; <see langword="null"/> for none.
    /// </summary>
    public string? RoleDescription
    {
        get => More?.RoleDescription;
        set => SetRoleDescription(value);
    }

    /// <summary>
    /// Gets or sets the row's place in its table, from 0 as AccessKit counts it: the information's
    /// <see cref="SemanticsTable.RowIndex"/> less 1, else a virtualized list's row's index (design §4.4.1, "The shape of AX4"); -1
    /// for none. It is on the node, not on its side object: each row of a virtualized table has one, and a row the list makes as it
    /// scrolls makes no side object for it.
    /// </summary>
    public int RowIndex { get; set; } = -1;

    /// <summary>
    /// Gets or sets the cell's column in its table, from 0 as AccessKit counts it; -1 for none.
    /// </summary>
    public int ColumnIndex
    {
        get => More?.ColumnIndex ?? -1;
        set => MoreIf(value != -1)?.ColumnIndex = value;
    }

    /// <summary>
    /// Gets or sets the number of rows in the table; 0 for none.
    /// </summary>
    public int RowCount
    {
        get => More?.RowCount ?? 0;
        set => MoreIf(value != 0)?.RowCount = value;
    }

    /// <summary>
    /// Gets or sets the number of columns in the table; 0 for none.
    /// </summary>
    public int ColumnCount
    {
        get => More?.ColumnCount ?? 0;
        set => MoreIf(value != 0)?.ColumnCount = value;
    }

    /// <summary>
    /// Gets or sets the number of rows the cell spans; 0 for none.
    /// </summary>
    public int RowSpan
    {
        get => More?.RowSpan ?? 0;
        set => MoreIf(value != 0)?.RowSpan = value;
    }

    /// <summary>
    /// Gets or sets the number of columns the cell spans; 0 for none.
    /// </summary>
    public int ColumnSpan
    {
        get => More?.ColumnSpan ?? 0;
        set => MoreIf(value != 0)?.ColumnSpan = value;
    }

    /// <summary>
    /// Gets or sets how the table is sorted by the column; <see cref="SemanticsSortDirection.None"/> for none.
    /// </summary>
    public SemanticsSortDirection SortDirection
    {
        get => More?.SortDirection ?? SemanticsSortDirection.None;
        set => MoreIf(value != SemanticsSortDirection.None)?.SortDirection = value;
    }

    /// <summary>
    /// Gets or sets the keys that run the node's command, as the person reads them; <see langword="null"/> for none.
    /// </summary>
    public string? KeyboardShortcut
    {
        get => More?.KeyboardShortcut;
        set => MoreIf(value is not null)?.KeyboardShortcut = value;
    }

    /// <summary>
    /// Gets or sets the character that, with Alt, acts on the node; <see langword="null"/> for none.
    /// </summary>
    public char? AccessKey
    {
        get => More?.AccessKey;
        set => MoreIf(value is not null)?.AccessKey = value;
    }

    /// <summary>
    /// Gets the nodes that name this one (<see cref="ElementExtensions.LabelledBy"/>), those in the tree, in the order given;
    /// <see langword="null"/> for a node that never had one.
    /// </summary>
    public List<AccessibilityNodeId>? LabelledBy => More?.LabelledBy;

    /// <summary>
    /// Gets the nodes that describe this one (<see cref="ElementExtensions.DescribedBy"/>), those in the tree, in the order given;
    /// <see langword="null"/> for a node that never had one.
    /// </summary>
    public List<AccessibilityNodeId>? DescribedBy => More?.DescribedBy;

    /// <summary>
    /// Gets the nodes this one controls (<see cref="ElementExtensions.Controls"/>), those in the tree, in the order given;
    /// <see langword="null"/> for a node that never had one.
    /// </summary>
    public List<AccessibilityNodeId>? Controls => More?.Controls;

    /// <summary>
    /// Gets or sets the node that holds this one's error message (<see cref="ElementExtensions.ErrorMessage"/>), while it is in the
    /// tree; <c>default</c> for none.
    /// </summary>
    public AccessibilityNodeId ErrorMessage
    {
        get => More?.ErrorMessage ?? default;
        set => SetErrorMessage(value);
    }

    /// <summary>
    /// Gets or sets the node that is active inside this one, which holds the focus (<c>ActiveDescendant</c>), while it is in the
    /// tree; <c>default</c> for none.
    /// </summary>
    public AccessibilityNodeId ActiveDescendant
    {
        get => More?.ActiveDescendant ?? default;
        set => SetActiveDescendant(value);
    }

    /// <summary>
    /// Gets the nodes a draw function adds to this node (<see cref="ElementExtensions.AccessibleChildren"/>), which come after its
    /// children and its link nodes. Reading it makes the list: a reader that may find none reads <see cref="SyntheticCount"/>.
    /// </summary>
    public List<AccessibilityNode> Synthetic => MoreOf().Synthetic ??= [];

    /// <summary>
    /// Gets the number of the nodes a draw function added to this node, without making their list.
    /// </summary>
    public int SyntheticCount => More?.Synthetic?.Count ?? 0;

    /// <summary>
    /// Gets the nodes of a virtualized list's items that go under this node (design §4.4.1, "A flattened tree"): after its children,
    /// its link nodes, and the nodes its draw function adds. For the list's node, and for a node written for an item with no row, they
    /// are all its children. Reading it makes the list: a reader that may find none reads <see cref="OutlineCount"/>.
    /// </summary>
    public List<AccessibilityNode> Outline => MoreOf().Outline ??= [];

    /// <summary>
    /// Gets the number of the nodes of a virtualized list's items under this node, without making their list.
    /// </summary>
    public int OutlineCount => More?.Outline?.Count ?? 0;

    /// <summary>
    /// Puts a node in <see cref="Outline"/> in place of the ones from a place to the end of its part: the items of the node's own list,
    /// or those below the node in the list it is a row of.
    /// </summary>
    /// <param name="own">Whether the part is the items of the node's own list.</param>
    /// <param name="at">The place in the part.</param>
    /// <param name="item">The node.</param>
    /// <returns>Whether the list changed.</returns>
    internal bool PlaceInOutline(bool own, int at, AccessibilityNode item)
    {
        List<AccessibilityNode> outline = Outline;
        int place = (own ? 0 : OwnOutlineCount) + at;
        if (place < (own ? OwnOutlineCount : outline.Count) && outline[place] == item)
        {
            return false;
        }

        _ = EndOutline(own, at);
        outline.Insert(place, item);
        if (own)
        {
            MoreOf().OwnOutlineCount++;
        }

        return true;
    }

    /// <summary>
    /// Takes the nodes from a place to the end of a part out of <see cref="Outline"/>.
    /// </summary>
    /// <param name="own">Whether the part is the items of the node's own list.</param>
    /// <param name="at">The place in the part; 0 for the whole part.</param>
    /// <returns>Whether the list changed.</returns>
    internal bool EndOutline(bool own, int at)
    {
        int start = (own ? 0 : OwnOutlineCount) + at;
        int end = own ? OwnOutlineCount : OutlineCount;
        if (start >= end)
        {
            return false;
        }

        Outline.RemoveRange(start, end - start);
        if (own)
        {
            MoreOf().OwnOutlineCount = at;
        }

        return true;
    }

    /// <summary>
    /// Takes a node out of <see cref="Outline"/>.
    /// </summary>
    /// <param name="item">The node.</param>
    /// <returns>Whether it was there.</returns>
    internal bool TakeFromOutline(AccessibilityNode item)
    {
        int at = OutlineCount > 0 ? Outline.IndexOf(item) : -1;
        if (at < 0)
        {
            return false;
        }

        Outline.RemoveAt(at);
        if (at < OwnOutlineCount)
        {
            MoreOf().OwnOutlineCount--;
        }

        return true;
    }

    /// <summary>
    /// Gets how many nodes of <see cref="Outline"/>, from its start, are the items of the node's own list. The rest are the items below
    /// the node in the list it is a row of: a row that is itself a list that nests its rows has both.
    /// </summary>
    internal int OwnOutlineCount => More?.OwnOutlineCount ?? 0;

    /// <summary>
    /// Gets or sets a value indicating whether the node is in its parent's <see cref="Outline"/>: a row of a list that nests its rows,
    /// or a node written for an item with no row, whose box is found from the list's.
    /// </summary>
    internal bool InOutline { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="PositionInSet"/> came from the function of the list that nests the node's row
    /// (<see cref="VirtualOptions.AccessiblePlace"/>), not from the node's information, so that the list's update reads it again.
    /// </summary>
    internal bool PlaceFromList { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="SizeOfSet"/> came from the function of the list that nests the node's row
    /// (<see cref="VirtualOptions.AccessibleCount"/>), not from the node's information, so that the list's update reads it again.
    /// </summary>
    internal bool CountFromList { get; set; }

    /// <summary>
    /// Gets or sets the key a draw function gave the node, for a node it added (<see cref="AccessibleChildren"/>);
    /// <see langword="null"/> for another node.
    /// </summary>
    public int? ChildKey
    {
        get => More?.ChildKey;
        set => SetChildKey(value);
    }

    /// <summary>
    /// Gets or sets the number of the update that last recorded the node, so that an update records it once.
    /// </summary>
    internal int Stamp { get; set; }

    /// <summary>
    /// Gets or sets the node's depth in the tree, found when an update orders its work from the top down.
    /// </summary>
    internal int Depth { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the update in progress makes the node again whole, all its children taken again (row
    /// Q23). A field of the node, not a set the update keeps: a resize marks every node whose box moved, and a set's lookups for each
    /// of them made the stage longer than the one it replaced (PR #1265's review).
    /// </summary>
    internal bool QueuedWhole { get; set; }

    /// <summary>
    /// Gets or sets the index of the last part of the node's children that the update in progress takes again, -1 for none (row Q23).
    /// </summary>
    internal int PartHead { get; set; } = -1;

    /// <summary>
    /// Gets or sets a value indicating whether the node's name joins its children's names: a node given a separator
    /// (<see cref="UiTree.SetAccessibilityNameSeparator"/>) and no name of its own, as a table's row (design §4.4.1, "A row's name").
    /// </summary>
    internal bool JoinsNames { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the update in progress joins the node's children's names again.
    /// </summary>
    internal bool JoinQueued { get; set; }

    /// <summary>
    /// Gets a value indicating whether the node ever held the ids of a relation, so that a node that never did skips writing them.
    /// </summary>
    internal bool HadRelations =>
        More is { } more
        && (more.LabelledBy is not null || more.DescribedBy is not null || more.Controls is not null || more.ErrorMessage.Value != 0);

    /// <summary>
    /// Gets or sets the place of a node a draw function added in its parent's list of them, which tells when the list changed.
    /// </summary>
    internal int SyntheticIndex
    {
        get => More?.SyntheticIndex ?? 0;
        set => SetSyntheticIndex(value);
    }

    /// <summary>
    /// Gets or sets the text runs of a text field's node (design §4.4.1, "The shape P02g2 adds"); <see langword="null"/> for a node
    /// with none.
    /// </summary>
    internal AccessibilityTextRuns? TextRuns
    {
        get => More?.TextRuns;
        set => SetTextRuns(value);
    }

    /// <summary>
    /// Gets the number of the nodes under this one in an update for the platform (<see cref="SentAt"/>).
    /// </summary>
    internal int SentCount =>
        TextPart switch
        {
            TextRunPart.Container when Parent?.TextRuns is { } runs => runs.Groups.Count > 0 ? runs.Groups.Count : runs.Nodes.Count,
            TextRunPart.Group when Parent?.Parent?.TextRuns is { } runs => runs.EndOf(runs.GroupOf(TextRunIndex)) - TextRunIndex,
            _ => Children.Count + Links.Count + SyntheticCount + OutlineCount + (TextRuns is null ? 0 : 1),
        };

    /// <summary>
    /// Gets or sets which part of a field's text runs the node is: its container, a group of its runs, or a run of it
    /// (<see cref="TextRunIndex"/>).
    /// </summary>
    internal TextRunPart TextPart
    {
        get => More?.TextPart ?? TextRunPart.None;
        set => SetTextPart(value);
    }

    /// <summary>
    /// Gets the text runs of the field a run's node belongs to: the run is under their container, or under a group in it.
    /// </summary>
    internal AccessibilityTextRuns? RunsOfField => (Parent?.TextPart == TextRunPart.Group ? Parent.Parent : Parent)?.Parent?.TextRuns;

    /// <summary>
    /// Gets or sets the index of a run's node, or of a group's first run, in its field's runs (<see cref="AccessibilityTextRuns.Nodes"/>).
    /// </summary>
    internal int TextRunIndex
    {
        get => More?.TextRunIndex ?? 0;
        set => MoreOf().TextRunIndex = value;
    }

    /// <summary>
    /// Writes the ids of the nodes of a relation; returns whether they changed.
    /// </summary>
    /// <param name="kind">The relation.</param>
    /// <param name="ids">The ids, in order; empty for none.</param>
    /// <returns>Whether the node's ids of the relation changed.</returns>
    internal bool SetRelation(AccessibilityRelation kind, ReadOnlySpan<AccessibilityNodeId> ids)
    {
        List<AccessibilityNodeId>? list = kind switch
        {
            AccessibilityRelation.LabelledBy => LabelledBy,
            AccessibilityRelation.DescribedBy => DescribedBy,
            _ => Controls,
        };
        if (list is null ? ids.IsEmpty : CollectionsMarshal.AsSpan(list).SequenceEqual(ids))
        {
            return false;
        }

        if (list is null)
        {
            list = [];
            AccessibilityNodeMore more = MoreOf();
            switch (kind)
            {
                case AccessibilityRelation.LabelledBy:
                    more.LabelledBy = list;
                    break;
                case AccessibilityRelation.DescribedBy:
                    more.DescribedBy = list;
                    break;
                default:
                    more.Controls = list;
                    break;
            }
        }

        list.Clear();
        list.AddRange(ids);
        return true;
    }

    /// <summary>
    /// Gets a node under this one in an update for the platform: the children, the link nodes, the nodes a draw function adds, a
    /// virtualized list's items, and a text field's container of runs, in this order; under that container, the runs. The ids a node is
    /// sent with and the nodes of a whole tree both come from here: AccessKit ends the process at an id whose node it never got.
    /// </summary>
    /// <param name="index">The node's index, less than <see cref="SentCount"/>.</param>
    /// <returns>The node.</returns>
    internal AccessibilityNode SentAt(int index)
    {
        if (TextPart == TextRunPart.Container && Parent?.TextRuns is { } runs)
        {
            return runs.Groups.Count > 0 ? runs.Groups[index] : runs.Nodes[index];
        }

        if (TextPart == TextRunPart.Group && Parent?.Parent?.TextRuns is { } held)
        {
            return held.Nodes[TextRunIndex + index];
        }

        if (index < Children.Count)
        {
            return Children[index];
        }

        index -= Children.Count;
        if (index < Links.Count)
        {
            return Links[index];
        }

        index -= Links.Count;
        if (index < SyntheticCount)
        {
            return Synthetic[index];
        }

        index -= SyntheticCount;
        return index < OutlineCount ? Outline[index] : TextRuns!.Container;
    }

    private void SetTextRuns(AccessibilityTextRuns? value)
    {
        if (value is not null || More is not null)
        {
            MoreOf().TextRuns = value;
        }
    }

    private void SetTextPart(TextRunPart value)
    {
        if (value != TextRunPart.None || More is not null)
        {
            MoreOf().TextPart = value;
        }
    }

    // The side object, made the first time a value of row AX1 other than its default is written.
    private AccessibilityNodeMore MoreOf() => More ??= new AccessibilityNodeMore();

    // The side object to write a value into: the one there is, else one made for a value other than its default; none for the default
    // when there is none, which keeps a node that never took a value without it.
    private AccessibilityNodeMore? MoreIf(bool given) => More is not null || given ? MoreOf() : null;

    // Each setter writes into the side object when there is one, so that a value going back to its default is kept as the default,
    // and makes it only for a value other than the default.
    private void SetLevel(int value)
    {
        if (More is not null || value != -1)
        {
            MoreOf().Level = value;
        }
    }

    private void SetChildScale(float value)
    {
        if (More is not null || value != 1)
        {
            MoreOf().ChildScale = value;
        }
    }

    private void SetChildShift(Vector2 value)
    {
        if (More is not null || value != default)
        {
            MoreOf().ChildShift = value;
        }
    }

    private void SetLive(SemanticsLive value)
    {
        if (More is not null || value != SemanticsLive.Inherit)
        {
            MoreOf().Live = value;
        }
    }

    private void SetOrientation(SemanticsOrientation value)
    {
        if (More is not null || value != SemanticsOrientation.None)
        {
            MoreOf().Orientation = value;
        }
    }

    private void SetCurrent(SemanticsCurrent value)
    {
        if (More is not null || value != SemanticsCurrent.None)
        {
            MoreOf().Current = value;
        }
    }

    private void SetPopup(SemanticsPopup value)
    {
        if (More is not null || value != SemanticsPopup.None)
        {
            MoreOf().Popup = value;
        }
    }

    private void SetRoleDescription(string? value)
    {
        if (More is not null || value is not null)
        {
            MoreOf().RoleDescription = value;
        }
    }

    private void SetErrorMessage(AccessibilityNodeId value)
    {
        if (More is not null || value.Value != 0)
        {
            MoreOf().ErrorMessage = value;
        }
    }

    private void SetActiveDescendant(AccessibilityNodeId value)
    {
        if (More is not null || value.Value != 0)
        {
            MoreOf().ActiveDescendant = value;
        }
    }

    private void SetChildKey(int? value)
    {
        if (More is not null || value is not null)
        {
            MoreOf().ChildKey = value;
        }
    }

    private void SetSyntheticIndex(int value)
    {
        if (More is not null || value != 0)
        {
            MoreOf().SyntheticIndex = value;
        }
    }

    private SemanticsRange? RangeOf() =>
        _range is { } range ? new SemanticsRange(range.Minimum, range.Maximum, range.Value, More?.Step ?? 0, More?.LargeStep ?? 0) : null;

    private void SetRange(SemanticsRange? value)
    {
        _range = value is { } range ? new RangeValues(range.Minimum, range.Maximum, range.Value) : null;
        double step = value?.Step ?? 0;
        double large = value?.LargeStep ?? 0;
        if (More is not null || step != 0 || large != 0)
        {
            AccessibilityNodeMore more = MoreOf();
            more.Step = step;
            more.LargeStep = large;
        }
    }

    // A range's bounds and value, as a node held them before row AX1 added the steps.
    private readonly record struct RangeValues(double Minimum, double Maximum, double Value)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "RangeValues";
            }

            var text = RecordText.Begin("RangeValues");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}

/// <summary>
/// The values row AX1 added to a node of the accessibility tree (design §4.4.1, "The shape AX1 adds"), and the zoom's of row I2, apart
/// from the node, so that a node that takes none of them is the size it was before: see <see cref="AccessibilityNode.More"/>. Each value's default is "none".
/// </summary>
internal sealed class AccessibilityNodeMore
{
    /// <summary>
    /// Gets or sets the level, from 0; -1 for none.
    /// </summary>
    public int Level { get; set; } = -1;

    /// <summary>
    /// Gets or sets how a box that zooms scales its children; 1 for none.
    /// </summary>
    public float ChildScale { get; set; } = 1;

    /// <summary>
    /// Gets or sets how far a box that zooms moves its children besides its scroll position; zero for none.
    /// </summary>
    public Vector2 ChildShift { get; set; }

    /// <summary>
    /// Gets or sets the live setting written; <see cref="SemanticsLive.Inherit"/> for none.
    /// </summary>
    public SemanticsLive Live { get; set; }

    /// <summary>
    /// Gets or sets the orientation; <see cref="SemanticsOrientation.None"/> for none.
    /// </summary>
    public SemanticsOrientation Orientation { get; set; }

    /// <summary>
    /// Gets or sets which current item of its set the node is; <see cref="SemanticsCurrent.None"/> for none.
    /// </summary>
    public SemanticsCurrent Current { get; set; }

    /// <summary>
    /// Gets or sets what kind of popup the node opens; <see cref="SemanticsPopup.None"/> for none.
    /// </summary>
    public SemanticsPopup Popup { get; set; }

    /// <summary>
    /// Gets or sets the text of what kind of part the node is; <see langword="null"/> for none.
    /// </summary>
    public string? RoleDescription { get; set; }

    /// <summary>
    /// Gets or sets the small step of the range; 0 for none.
    /// </summary>
    public double Step { get; set; }

    /// <summary>
    /// Gets or sets the large step of the range; 0 for none.
    /// </summary>
    public double LargeStep { get; set; }

    /// <summary>
    /// Gets or sets the ids of the nodes that name the node.
    /// </summary>
    public List<AccessibilityNodeId>? LabelledBy { get; set; }

    /// <summary>
    /// Gets or sets the ids of the nodes that describe the node.
    /// </summary>
    public List<AccessibilityNodeId>? DescribedBy { get; set; }

    /// <summary>
    /// Gets or sets the ids of the nodes the node controls.
    /// </summary>
    public List<AccessibilityNodeId>? Controls { get; set; }

    /// <summary>
    /// Gets or sets the id of the node of the error message; <c>default</c> for none.
    /// </summary>
    public AccessibilityNodeId ErrorMessage { get; set; }

    /// <summary>
    /// Gets or sets the id of the active descendant; <c>default</c> for none.
    /// </summary>
    public AccessibilityNodeId ActiveDescendant { get; set; }

    /// <summary>
    /// Gets or sets the nodes a draw function added; <see langword="null"/> until it adds one.
    /// </summary>
    public List<AccessibilityNode>? Synthetic { get; set; }

    /// <summary>
    /// Gets or sets a text field's text runs; <see langword="null"/> for none.
    /// </summary>
    public AccessibilityTextRuns? TextRuns { get; set; }

    /// <summary>
    /// Gets or sets which part of a field's text runs the node is.
    /// </summary>
    public TextRunPart TextPart { get; set; }

    /// <summary>
    /// Gets or sets a run's index in its field's runs, or that of a group's first run.
    /// </summary>
    public int TextRunIndex { get; set; }

    /// <summary>
    /// Gets or sets the key a draw function gave the node; <see langword="null"/> for another node.
    /// </summary>
    public int? ChildKey { get; set; }

    /// <summary>
    /// Gets or sets the nodes of a virtualized list's items under the node; <see langword="null"/> until it has one.
    /// </summary>
    public List<AccessibilityNode>? Outline { get; set; }

    /// <summary>
    /// Gets or sets how many of the nodes in <see cref="Outline"/>, from its start, are the items of the node's own list.
    /// </summary>
    public int OwnOutlineCount { get; set; }

    /// <summary>
    /// Gets or sets the place of a drawn node in its parent's list of them.
    /// </summary>
    public int SyntheticIndex { get; set; }

    /// <summary>
    /// Gets or sets the cell's column in its table, from 0; -1 for none.
    /// </summary>
    public int ColumnIndex { get; set; } = -1;

    /// <summary>
    /// Gets or sets the number of rows in the table; 0 for none.
    /// </summary>
    public int RowCount { get; set; }

    /// <summary>
    /// Gets or sets the number of columns in the table; 0 for none.
    /// </summary>
    public int ColumnCount { get; set; }

    /// <summary>
    /// Gets or sets the number of rows the cell spans; 0 for none.
    /// </summary>
    public int RowSpan { get; set; }

    /// <summary>
    /// Gets or sets the number of columns the cell spans; 0 for none.
    /// </summary>
    public int ColumnSpan { get; set; }

    /// <summary>
    /// Gets or sets how the table is sorted by the column; <see cref="SemanticsSortDirection.None"/> for none.
    /// </summary>
    public SemanticsSortDirection SortDirection { get; set; }

    /// <summary>
    /// Gets or sets the keys that run the node's command; <see langword="null"/> for none.
    /// </summary>
    public string? KeyboardShortcut { get; set; }

    /// <summary>
    /// Gets or sets the character that, with Alt, acts on the node; <see langword="null"/> for none.
    /// </summary>
    public char? AccessKey { get; set; }

    /// <summary>
    /// Sets the values back to their defaults, as when the object was made, but for the text runs, which the node keeps: the lists
    /// are emptied and kept (an empty list of relations is as none).
    /// </summary>
    public void Reset()
    {
        Level = -1;
        Live = default;
        Orientation = default;
        Current = default;
        Popup = default;
        RoleDescription = null;
        Step = 0;
        LargeStep = 0;
        LabelledBy?.Clear();
        DescribedBy?.Clear();
        Controls?.Clear();
        ErrorMessage = default;
        ActiveDescendant = default;
        Synthetic?.Clear();
        TextPart = default;
        TextRunIndex = 0;
        ChildKey = null;
        Outline?.Clear();
        SyntheticIndex = 0;
        ColumnIndex = -1;
        RowCount = 0;
        ColumnCount = 0;
        RowSpan = 0;
        ColumnSpan = 0;
        SortDirection = default;
        KeyboardShortcut = null;
        AccessKey = null;
    }
}

/// <summary>
/// A relation of a node of the accessibility tree that names other nodes (design §4.4.1, "Relations").
/// </summary>
internal enum AccessibilityRelation : byte
{
    /// <summary>The nodes that name the node.</summary>
    LabelledBy,

    /// <summary>The nodes that describe the node.</summary>
    DescribedBy,

    /// <summary>The nodes the node controls.</summary>
    Controls,
}
