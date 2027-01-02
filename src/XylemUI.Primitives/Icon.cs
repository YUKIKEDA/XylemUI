using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// A glyph of an icon font (design §5.0.4, "Icons"): the family of the font that draws it, the code point of the glyph, and the size
/// the glyph was drawn for, which <see cref="Primitive.Icon"/> takes when no size is given. Flutter's <c>IconData</c>, with a size:
/// an icon font that draws each icon for several sizes (Fluent's 16, 20, 24) has a glyph of its own for each.
/// </summary>
/// <param name="Family">The family of the font, registered with <see cref="AppFonts"/> or one of the OS's.</param>
/// <param name="CodePoint">The code point of the glyph, a Unicode scalar value (usually in a private use area).</param>
/// <param name="Size">The size the glyph was drawn for, in logical pixels.</param>
public readonly record struct IconGlyph(string Family, int CodePoint, float Size)
{
    /// <summary>
    /// Gets a value indicating whether the glyph is drawn mirrored, left and right, where the layout runs from right to left (design
    /// §3.5, "部品"): that of an arrow that means back or forward, for example. Flutter's <c>IconData.matchTextDirection</c>. The place
    /// and the size of the icon do not change. <see langword="false"/> unless set.
    /// </summary>
    public bool MatchDirection { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "IconGlyph";
        }

        var text = RecordText.Begin("IconGlyph");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The icon (design §5.0.4, "Icons").
/// </content>
public static partial class Primitive
{
    // The icons each tree made, which a theme finds under a part's content to size and color them apart from the text (IconMarks).
    private static readonly ConditionalWeakTable<UiTree, IconMarks> IconsOf = [];

    /// <summary>
    /// Makes an icon: a text node that draws one glyph of an icon font (Flutter's <c>Icon</c>), in the middle of its box whatever
    /// alignment it is in, in the color of the text it is in unless <paramref name="color"/> is given. Without <paramref name="label"/> it is decorative: it is left out of the
    /// accessibility tree and out of the name of the button it is in (<see cref="AccessibilityInfo.Excluded"/>). With one, it is
    /// an image of that name (design §4.4.1).
    /// </summary>
    /// <param name="glyph">The glyph.</param>
    /// <param name="size">The size in logical pixels; <see langword="null"/> for the size the glyph was drawn for.</param>
    /// <param name="color">The color; <see langword="null"/> takes the color of the text around it.</param>
    /// <param name="label">The name assistive technology reads; <see langword="null"/> for a decorative icon.</param>
    /// <returns>The icon.</returns>
    /// <exception cref="ArgumentException">The glyph has no family, or its code point is not a Unicode scalar value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not a finite number greater than 0.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Icon(IconGlyph glyph, float? size = null, Color? color = null, string? label = null)
    {
        if (string.IsNullOrEmpty(glyph.Family))
        {
            throw new ArgumentException("The icon's glyph has no font family.", nameof(glyph));
        }

        if (!System.Text.Rune.IsValid(glyph.CodePoint))
        {
            throw new ArgumentException("The icon's code point is not a Unicode scalar value.", nameof(glyph));
        }

        float drawn = size ?? glyph.Size;
        if (!float.IsFinite(drawn) || drawn <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), drawn, "The icon's size is a finite number greater than 0.");
        }

        Element icon = Elements.Text(char.ConvertFromUtf32(glyph.CodePoint));
        UiTree tree = icon.Tree!;

        // The style read with the leaf's color, so that writing it back keeps the color (row T15).
        TextStyle style = tree.TextStyleOf(icon.Node);

        // A line as high as the size, as Flutter's Icon sets (height 1.0): the font's line gap would make the box taller than the
        // icon (Fluent's typographic gap is 45 of 500 units).
        tree.SetTextStyle(icon.Node, style with { Font = FontRequest.Default with { Family = glyph.Family }, Size = drawn, LineHeight = 1 });

        // The glyph is in the middle of a box wider than it, whatever alignment the icon is in and in either direction, as WinUI's
        // FontIcon centers its text (icon.cpp lines 356 and 357) and Flutter's Icon centers its glyph (icon.dart line 354) (design
        // §4.12, "Inheritance").
        _ = icon.TextAlignment(TextAlignment.Center);

        // An icon is never cut with an ellipsis, so that it keeps its width where its container trims the text beside it (a document
        // tab's label, a title bar's content; design §4.13, "使う部品"): a trimmed leaf's automatic minimum width is 0.
        _ = icon.TextTrimming(TextTrimming.None);
        if (color is { } c)
        {
            _ = icon.Foreground(c);
        }

        tree.Nodes.GetRef(icon.Node).Text!.MirrorsRightToLeft = glyph.MatchDirection;

        IconsOf.GetValue(tree, static made => new IconMarks(made)).Add(icon.Node, ownColor: color is not null);

        return icon.Accessible(
            label is null ? new AccessibilityInfo { Excluded = true } : new AccessibilityInfo { Role = SemanticsRole.Image, Name = label }
        );
    }

    /// <summary>
    /// Adds the icons under a node, made by <see cref="Icon"/>, to a list, in the order of a walk depth first (design §13.1,
    /// "テーマ"): a theme sizes, colors, or hides the icons of an app's content apart from its text, as Fluent's tabs do.
    /// </summary>
    /// <param name="root">The node whose subtree is searched, itself included; none is added when it is not alive.</param>
    /// <param name="icons">The list the icons are added to.</param>
    internal static void IconsUnder(Element root, List<Element> icons)
    {
        if (root.Tree is { } tree && tree.Nodes.IsAlive(root.Node) && IconsOf.TryGetValue(tree, out IconMarks? marks) && marks.Count > 0)
        {
            IconsUnder(tree, marks, root.Node, icons);
        }
    }

    private static void IconsUnder(UiTree tree, IconMarks marks, NodeHandle node, List<Element> icons)
    {
        if (marks.Contains(node, out _))
        {
            icons.Add(new Element(tree, node));
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            IconsUnder(tree, marks, child, icons);
        }
    }

    /// <summary>
    /// Returns a count that goes up when icons are made under a node by <see cref="Icon"/> (design §13.1, "テーマ"): a theme that
    /// sizes, spaces, or colors the icons under a part reads it in the effect that does, so that an icon the app adds later, as a
    /// <c>Show</c> in the content makes one, is dressed when it is made, not at the part's next change. Icons made in one batch or
    /// flush count once, when its effects have run and the icons are where they belong; an icon elsewhere in the tree does not count
    /// (Issue #1614). An icon that moves to another parent is no new icon: the part it moves to dresses it at its next change.
    /// </summary>
    /// <param name="root">The node whose subtree is watched, itself included.</param>
    /// <returns>The count; 0 before the first icon made after the first read, and for a node with no tree.</returns>
    internal static int IconsMade(Element root) =>
        root.Tree is { } tree ? IconsOf.GetValue(tree, static made => new IconMarks(made)).MadeUnder(root.Node).Get() : 0;

    /// <summary>
    /// Sets the size of each icon under a node, made by <see cref="Icon"/> (design §13.1, "テーマ"): Fluent's tab draws its icon 20
    /// wide, or 24 when large (react-tabs' useTabStyles.styles.ts lines 540 to 554; the owner's D4 on Issue #1089). The same size again
    /// changes nothing.
    /// </summary>
    /// <param name="root">The node whose subtree is searched, itself included.</param>
    /// <param name="size">The size in logical pixels, a finite number greater than 0.</param>
    internal static void SizeIcons(Element root, float size)
    {
        if (root.Tree is not { } tree || !tree.Nodes.IsAlive(root.Node) || !IconsOf.TryGetValue(tree, out IconMarks? marks) || marks.Count == 0)
        {
            return;
        }

        SizeIcons(tree, marks, root.Node, size);
    }

    private static void SizeIcons(UiTree tree, IconMarks marks, NodeHandle node, float size)
    {
        if (marks.Contains(node, out _))
        {
            _ = new Element(tree, node).FontSize(size);
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            SizeIcons(tree, marks, child, size);
        }
    }

    /// <summary>
    /// Sets the gap of the row, the column, or the grid that holds each icon under a node, made by <see cref="Icon"/> (design §13.1,
    /// "テーマ"): the room Fluent's tab leaves between its icon and its text (react-tabs' useTabStyles.styles.ts lines 64 to 90). A
    /// holder outside the node's subtree, or one with no gap (a box), is left as it is.
    /// </summary>
    /// <param name="root">The node whose subtree is searched, itself included.</param>
    /// <param name="gap">The gap, finite and at or above 0.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative or not a finite number.</exception>
    internal static void GapIcons(Element root, float gap)
    {
        _ = ThemeLayout.CheckGap(gap, nameof(gap));
        if (root.Tree is not { } tree || !tree.Nodes.IsAlive(root.Node) || !IconsOf.TryGetValue(tree, out IconMarks? marks) || marks.Count == 0)
        {
            return;
        }

        GapIcons(tree, marks, root.Node, LengthPercentage.Px(gap));
    }

    private static void GapIcons(UiTree tree, IconMarks marks, NodeHandle node, LengthPercentage gap)
    {
        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (marks.Contains(child, out _))
            {
                ref readonly LayoutStyle style = ref tree.WrittenStyleOf(node);
                if (style.Algorithm.WithGap(gap) is { } spaced && !ReferenceEquals(spaced, style.Algorithm))
                {
                    tree.SetStyle(node, style with { Algorithm = spaced });
                }
            }

            GapIcons(tree, marks, child, gap);
        }
    }

    /// <summary>
    /// Gives the icons under a node that were made without a color of their own (<see cref="Icon"/>) a color, or takes it away so
    /// that they take the text's color again (design §13.1, "テーマ"): Fluent's selected tab draws its icon in the brand's color and
    /// its text in another (react-tabs' useTabStyles.styles.ts lines 158 to 177; the owner's decision on Issue #1089). An icon given
    /// a color also takes <paramref name="disabled"/> while it or an ancestor is disabled.
    /// </summary>
    /// <param name="root">The node whose subtree is searched, itself included.</param>
    /// <param name="color">The icons' color; <see langword="null"/> takes it away.</param>
    /// <param name="disabled">The icons' color while disabled, used with <paramref name="color"/>.</param>
    internal static void ColorIcons(Element root, Color? color, Color disabled)
    {
        if (root.Tree is not { } tree || !tree.Nodes.IsAlive(root.Node) || !IconsOf.TryGetValue(tree, out IconMarks? marks) || marks.Count == 0)
        {
            return;
        }

        PaintStyle? look = color is null ? null : new PaintStyle { Foreground = disabled };
        ColorIcons(tree, marks, root.Node, color, look);
    }

    /// <summary>
    /// Gives the icons under a node that were made without a color of their own (<see cref="Icon"/>) a color for the hover and the
    /// press of the nearest ancestor marked with a key (design §2.13, "親の状態に従う子の見た目"), or takes them away: Fluent's
    /// selected tab draws its icon in colorCompoundBrandForeground1Hover while the tab is hovered (react-tabs'
    /// useTabStyles.styles.ts lines 158 to 167), and the subtle button its icon in colorNeutralForeground2BrandHover
    /// (react-button's useButtonStyles.styles.ts lines 205 to 206). The same colors again change nothing and allocate nothing.
    /// </summary>
    /// <param name="root">The node whose subtree is searched, itself included.</param>
    /// <param name="group">The key of the ancestor whose state the icons follow.</param>
    /// <param name="hovered">The icons' color while the ancestor is hovered; <see langword="null"/> takes it away.</param>
    /// <param name="pressed">The icons' color while the ancestor is pressed; <see langword="null"/> takes it away.</param>
    internal static void GroupColorIcons(Element root, StateGroup group, Color? hovered, Color? pressed)
    {
        if (root.Tree is not { } tree || !tree.Nodes.IsAlive(root.Node) || !IconsOf.TryGetValue(tree, out IconMarks? marks) || marks.Count == 0)
        {
            return;
        }

        PaintStyle? over = hovered is { } h ? new PaintStyle { Foreground = h } : null;
        PaintStyle? down = pressed is { } p ? new PaintStyle { Foreground = p } : null;
        GroupColorIcons(tree, marks, root.Node, group, over, down);
    }

    private static void GroupColorIcons(UiTree tree, IconMarks marks, NodeHandle node, StateGroup group, PaintStyle? hovered, PaintStyle? pressed)
    {
        if (marks.Contains(node, out bool ownColor) && !ownColor)
        {
            tree.SetGroupStyle(node, group, PseudoState.Hovered, hovered);
            tree.SetGroupStyle(node, group, PseudoState.Pressed, pressed);
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            GroupColorIcons(tree, marks, child, group, hovered, pressed);
        }
    }

    private static void ColorIcons(UiTree tree, IconMarks marks, NodeHandle node, Color? color, PaintStyle? disabled)
    {
        if (marks.Contains(node, out bool ownColor) && !ownColor)
        {
            tree.SetForeground(node, color);
            tree.SetDisabledStyle(node, disabled);
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            ColorIcons(tree, marks, child, color, disabled);
        }
    }

    /// <summary>
    /// Takes out of the layout every node under a node that is neither an icon made by <see cref="Icon"/> nor an ancestor of one,
    /// or puts back the nodes this took out (design §13.1, "テーマ"): a compact tab keeps only its icon, as WinUI's TabView does
    /// in its compact width (the owner's decision on Issue #1089, Q1 (D)). A node taken out is hidden (<see
    /// cref="LayoutStyle.Hidden"/>) with its subtree; the node itself is taken out when nothing under it is an icon. A node that
    /// was hidden already is left as it is and is not put back; a node this took out that holds an icon now is put back.
    /// </summary>
    /// <param name="root">The node whose subtree is collapsed or restored, itself included; nothing changes when it is not alive.</param>
    /// <param name="collapse"><see langword="true"/> to take the nodes out; <see langword="false"/> to put back the ones this took out.</param>
    internal static void CollapseAllButIcons(Element root, bool collapse)
    {
        if (root.Tree is not { } tree || !tree.Nodes.IsAlive(root.Node))
        {
            return;
        }

        IconMarks marks = IconsOf.GetValue(tree, static made => new IconMarks(made));
        if (!collapse)
        {
            if (marks.Collapsed.Count > 0)
            {
                Restore(tree, marks, root.Node);
            }

            return;
        }

        HashSet<NodeHandle> kept = marks.Kept;
        kept.Clear();
        foreach (NodeHandle icon in marks.Icons)
        {
            if (tree.Nodes.IsAlive(icon) && IsUnder(tree, icon, root.Node))
            {
                for (NodeHandle node = icon; kept.Add(node) && node != root.Node; node = tree.Nodes.GetRef(node).Parent) { }
            }
        }

        Collapse(tree, marks, root.Node);
        kept.Clear();
    }

    private static bool IsUnder(UiTree tree, NodeHandle node, NodeHandle root)
    {
        for (; !node.IsNone; node = tree.Nodes.GetRef(node).Parent)
        {
            if (node == root)
            {
                return true;
            }
        }

        return false;
    }

    private static void Collapse(UiTree tree, IconMarks marks, NodeHandle node)
    {
        ref readonly LayoutStyle style = ref tree.WrittenStyleOf(node);
        if (!marks.Kept.Contains(node))
        {
            if (!style.Hidden)
            {
                tree.SetStyle(node, style with { Hidden = true });
                _ = marks.Collapsed.Add(node);
            }

            return;
        }

        if (marks.Collapsed.Remove(node))
        {
            tree.SetStyle(node, style with { Hidden = false });
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            Collapse(tree, marks, child);
        }
    }

    private static void Restore(UiTree tree, IconMarks marks, NodeHandle node)
    {
        if (marks.Collapsed.Remove(node))
        {
            ref readonly LayoutStyle style = ref tree.WrittenStyleOf(node);
            tree.SetStyle(node, style with { Hidden = false });
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            Restore(tree, marks, child);
        }
    }

    // The icons of one tree, each with whether it was made with a color of its own. A removed node's handle is never alive again (its slot's generation moves on), so
    // the set keeps such handles until it has grown to twice its size after the last sweep, and then drops them: no icon needs a
    // cleanup of its own. A value of a ConditionalWeakTable is a class of our own whose constructor is not public (aot.mdc).
    private sealed class IconMarks
    {
        private const int FirstSweep = 64;

        private readonly Dictionary<NodeHandle, bool> _icons = [];

        // The parts that dress the icons under them, by their nodes, each with the count its effect reads (IconsMade); and the icons
        // made since the parts were told last.
        private readonly Dictionary<NodeHandle, Signal<int>> _parts = [];
        private readonly List<NodeHandle> _untold = [];
        private readonly UiTree _tree;
        private readonly Action _tell;
        private int _sweepAt = FirstSweep;
        private int _sweepPartsAt = FirstSweep;

        internal IconMarks(UiTree tree)
        {
            _tree = tree;
            _tell = Tell;
        }

        public int Count => _icons.Count;

        public Dictionary<NodeHandle, bool>.KeyCollection Icons => _icons.Keys;

        // The nodes CollapseAllButIcons took out of the layout, which it puts back; and its scratch set of the icons and their
        // ancestors under the node it collapses.
        public HashSet<NodeHandle> Collapsed { get; } = [];

        public HashSet<NodeHandle> Kept { get; } = [];

        public bool Contains(NodeHandle node, out bool ownColor) => _icons.TryGetValue(node, out ownColor);

        // The count of a part. A part whose node was removed is dropped as a removed icon is.
        public Signal<int> MadeUnder(NodeHandle part)
        {
            if (_parts.TryGetValue(part, out Signal<int>? made))
            {
                return made;
            }

            if (_parts.Count >= _sweepPartsAt)
            {
                foreach (KeyValuePair<NodeHandle, Signal<int>> old in _parts)
                {
                    if (!_tree.Nodes.IsAlive(old.Key))
                    {
                        _ = _parts.Remove(old.Key);
                    }
                }

                _sweepPartsAt = Math.Max(FirstSweep, _parts.Count * 2);
            }

            return _parts[part] = Signal.Create(0);
        }

        public void Add(NodeHandle node, bool ownColor)
        {
            if (_icons.Count >= _sweepAt)
            {
                foreach (KeyValuePair<NodeHandle, bool> icon in _icons)
                {
                    if (!_tree.Nodes.IsAlive(icon.Key))
                    {
                        _ = _icons.Remove(icon.Key);
                    }
                }

                _ = Collapsed.RemoveWhere(node => !_tree.Nodes.IsAlive(node));
                _sweepAt = Math.Max(FirstSweep, _icons.Count * 2);
            }

            _icons[node] = ownColor;
            if (_parts.Count > 0)
            {
                _untold.Add(node);
                if (_untold.Count == 1)
                {
                    ReactiveRuntime.WhenSettled(_tell);
                }
            }
        }

        // Adds one to the count of each part above an icon made since the last time. The flush's effects have run, so the icons are
        // in the content that made them; an icon with no part above it tells nobody.
        private void Tell()
        {
            foreach (NodeHandle icon in _untold)
            {
                for (NodeHandle node = icon; !node.IsNone && _tree.Nodes.IsAlive(node); node = _tree.Nodes.GetRef(node).Parent)
                {
                    if (_parts.TryGetValue(node, out Signal<int>? made))
                    {
                        made.Set(made.Peek() + 1);
                    }
                }
            }

            _untold.Clear();
        }
    }
}
