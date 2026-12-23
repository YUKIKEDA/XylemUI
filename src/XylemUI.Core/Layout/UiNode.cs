namespace XylemUI;

/// <summary>
/// A node of the UI tree, stored by value in the tree's arena and linked by handles (design §2.5). S6b holds the links and the
/// layout parts; text, paint, input, and semantics join with their rows.
/// </summary>
internal struct UiNode
{
    /// <summary>
    /// The parent; none for the root.
    /// </summary>
    public NodeHandle Parent;

    /// <summary>
    /// The first child; none for a leaf.
    /// </summary>
    public NodeHandle FirstChild;

    /// <summary>
    /// The last child, so that appending does not walk the siblings; none for a leaf.
    /// </summary>
    public NodeHandle LastChild;

    /// <summary>
    /// The next sibling; none for the last child.
    /// </summary>
    public NodeHandle NextSibling;

    /// <summary>
    /// The number of ancestors: 0 for the root. Orders the layout roots, shallowest first.
    /// </summary>
    public int Depth;

    // IsAttached, RouteWatched, and IsInert in one byte (bits 0 to 2), so that Pseudo takes two bytes and the four fields after Depth
    // still fill its eight (row B1, design §13.1, "The pseudo-state Checked"): two bools and a ushort made the node 600 bytes, past
    // 592. The four marks of the overflow take bits 3 to 6 (row B5, design §13.1, "The overflow"), and bit 7 says that the node has
    // an entry of its own in the overflow's table (row B8).
    private byte _flags;

    // The node's text style bits in one byte beside the other bytes above (Issue #960): the two TextStyleMarks in bits 0 and 1, and a
    // text leaf's own TextStyleFields in bits 2 to 7. Two bytes made the node 8 bytes larger, past its bound of 592.
    private byte _textStyleBits;

    /// <summary>
    /// The pseudo-states the input and the parts set (design §2.13). It sits after <see cref="Depth"/> with the two bytes of flags.
    /// </summary>
    public PseudoState Pseudo;

    /// <summary>
    /// Gets or sets a value indicating whether the node hangs from the tree's root. A node that is not attached yet (created, styled,
    /// and not appended) keeps its dirty flags but makes no layout root; appending it marks its new parent. A node taken out of its
    /// parent keeps the value, so that a move walks no subtree: <see cref="FocusManager.CanFocus"/> tells it from its
    /// <see cref="Depth"/>, and a layout root inside it is laid out for nothing at worst.
    /// </summary>
    public bool IsAttached
    {
        readonly get => (_flags & 1) != 0;
        set => _flags = (byte)(value ? _flags | 1 : _flags & ~1);
    }

    /// <summary>
    /// Gets or sets a value indicating whether a reader of what an action can do has read a route through the node
    /// (<see cref="ActionDispatch.TrackAvailability"/>): a change of the node's links, handlers, context, or disabled state then makes
    /// the readers read again. Never cleared.
    /// </summary>
    public bool RouteWatched
    {
        readonly get => (_flags & 2) != 0;
        set => _flags = (byte)(value ? _flags | 2 : _flags & ~2);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the node's subtree takes neither the pointer nor the focus: the root of a popup that
    /// leaves (design §7.3). A bit of the node and not of its <see cref="Input"/>, so that marking a root with no input makes no
    /// input part (Issue #1239).
    /// </summary>
    public bool IsInert
    {
        readonly get => (_flags & 4) != 0;
        set => _flags = (byte)(value ? _flags | 4 : _flags & ~4);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the node is a box whose layout hides the children that do not fit
    /// (<see cref="ElementExtensions.OverflowItems"/>, design §13.1, "The overflow"). Its state and its side are in
    /// <see cref="UiTree.OverflowRowOf"/>.
    /// </summary>
    public bool IsOverflowRow
    {
        readonly get => (_flags & 8) != 0;
        set => _flags = (byte)(value ? _flags | 8 : _flags & ~8);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the node is the button of the box above it that shows the children it hid
    /// (<see cref="ElementExtensions.OverflowButton"/>).
    /// </summary>
    public bool IsOverflowButton
    {
        readonly get => (_flags & 16) != 0;
        set => _flags = (byte)(value ? _flags | 16 : _flags & ~16);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the box above the node keeps it shown when the children do not fit: the value an
    /// effect wrote from the signal of <see cref="ElementExtensions.OverflowKeep"/>, which the layout reads in place of the signal.
    /// </summary>
    public bool OverflowKeep
    {
        readonly get => (_flags & 32) != 0;
        set => _flags = (byte)(value ? _flags | 32 : _flags & ~32);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the last layout of the box above the node hid it: it did not fit, or it is the
    /// button and every other child fit. Such a node is treated as <see cref="LayoutStyle.Hidden"/> until a layout shows it again.
    /// </summary>
    public bool OverflowHidden
    {
        readonly get => (_flags & 64) != 0;
        set => _flags = (byte)(value ? _flags | 64 : _flags & ~64);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the node has an entry in the tree's table of overflow items: an order in which its
    /// box hides it (<see cref="ElementExtensions.OverflowPriority"/>), a state its box writes whether it hid the node to
    /// (<see cref="ElementExtensions.OverflowItem"/>), or the mark of a separator. The layout looks the entry up only for such a node.
    /// </summary>
    public bool HasOverflowEntry
    {
        readonly get => (_flags & 128) != 0;
        set => _flags = (byte)(value ? _flags | 128 : _flags & ~128);
    }

    /// <summary>
    /// Gets or sets whether the node holds a text style for the text leaves below it, and whether it or an ancestor does (design
    /// §3.2, "The text style a container gives"): a node put under a parent without either takes nothing.
    /// </summary>
    public TextStyleMarks TextStyleMarks
    {
        readonly get => (TextStyleMarks)(_textStyleBits & 0b11);
        set => _textStyleBits = (byte)((_textStyleBits & ~0b11) | ((int)value & 0b11));
    }

    /// <summary>
    /// Gets or sets, for a text leaf, the fields of its style it set itself: they keep the leaf's values whatever its ancestors give.
    /// Here and not in <see cref="TextLeaf"/>, whose object it would make 8 bytes larger (Issue #960).
    /// </summary>
    public TextStyleFields TextOwnFields
    {
        readonly get => (TextStyleFields)(_textStyleBits >> 2);
        set => _textStyleBits = (byte)((_textStyleBits & 0b11) | (((int)value & 0b11_1111) << 2));
    }

    /// <summary>
    /// What the node and its subtree need again.
    /// </summary>
    public DirtyState Dirty;

    /// <summary>
    /// The layout part.
    /// </summary>
    public LayoutState Layout;

    /// <summary>
    /// The text of a text leaf; <see langword="null"/> on every other node (design §3.2, "Text leaves").
    /// </summary>
    public TextLeaf? Text;

    /// <summary>
    /// The box and the draw function the draw stage draws; <see langword="null"/> on a node with neither (design §5.0, "The draw
    /// stage and the frame drive").
    /// </summary>
    public NodeVisual? Visual;

    /// <summary>
    /// The pointer handlers, the cursor, and the block of the pointer; <see langword="null"/> on a node with none (design §7,
    /// "Pointer input").
    /// </summary>
    public NodeInput? Input;

    /// <summary>
    /// The child whose first baseline gives this container's in the last layout run, read when a parent reads this node's
    /// (design §2.4.1); none for a leaf, whose <see cref="LayoutState.FirstBaseline"/> is its own. Read it with
    /// <see cref="LayoutState.BaselineFromFirstChildWithOne"/>, which says how the child gives the baseline. It belongs to the
    /// layout part, but sits here: the runtime does not load a struct field of <see cref="Layout"/>'s type that holds a handle
    /// of <see cref="UiNode"/> (a <see cref="TypeLoadException"/>).
    /// </summary>
    public NodeHandle BaselineChild;

    /// <summary>
    /// The versions that validate cached results.
    /// </summary>
    public NodeVersions Versions;

    /// <summary>
    /// Gets a value indicating whether the node hides its subtree: its layout style is <see cref="LayoutStyle.Hidden"/>, which takes
    /// no place, the layout of the box above it hid it (<see cref="OverflowHidden"/>), which is the same, or its visibility is
    /// <see cref="Visibility.Hidden"/>, which keeps the place (design §3.2, "Nodes not shown"). Either way the subtree is neither
    /// drawn nor hit, takes no focus, and is left out of the accessibility tree and of a selection area.
    /// </summary>
    public readonly bool HidesSubtree => Layout.Style.Hidden || OverflowHidden || Input is { Invisible: true };
}
