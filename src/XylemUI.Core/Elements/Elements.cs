using System.Numerics;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// Makes the nodes of a window's tree (design §2.13, "The component API"): boxes, the containers that lay their children out in a
/// column or a row, and text. Write <c>using static XylemUI.Elements;</c> to call them by name.
/// </summary>
/// <remarks>
/// A node is made in the tree whose root function the window's host runs now (<c>XylemApp.Run</c>), and belongs to the current scope
/// (design §2.3): disposing the scope takes the node out of the tree and frees it.
/// </remarks>
public static class Elements
{
    /// <summary>
    /// Gets the size of text that sets none, in logical pixels: Flutter's <c>kDefaultFontSize</c> (design §2.13).
    /// </summary>
    public const float DefaultFontSize = 14;

    /// <summary>
    /// Makes a box with no child.
    /// </summary>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Box() => Own(new LayoutStyle());

    /// <summary>
    /// Makes a box that holds one child.
    /// </summary>
    /// <param name="child">The child: a node of the same tree with no parent.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The child is no node, is of another tree, or has a parent.</exception>
    public static Element Box(Element child)
    {
        Element box = Box();
        Append(box, child, nameof(child));
        return box;
    }

    /// <summary>
    /// Makes a box that scrolls its one child vertically (design §3.4.1, "The scroll container"): its height overflows on
    /// <see cref="Overflow.Scroll"/>, its width stays <see cref="Overflow.Visible"/>. Give it a height, or a parent that bounds
    /// it, for the content to have room to scroll in.
    /// </summary>
    /// <param name="child">The child: a node of the same tree with no parent.</param>
    /// <param name="state">The scroll state the app reads and writes; <see langword="null"/> for one of the box's own.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The child is no node, is of another tree, or has a parent.</exception>
    public static Element ScrollView(Element child, ScrollState? state = null) =>
        Box(child).Overflow(Overflow.Visible, Overflow.Scroll).ScrollState(state ?? new ScrollState());

    /// <summary>
    /// Makes a container that lays its children out in a column, in the order given (a flex column).
    /// </summary>
    /// <param name="children">The children: nodes of the same tree with no parent.</param>
    /// <returns>The column.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">A child is no node, is of another tree, or has a parent.</exception>
    [UiThreadOnly]
    public static Element Column(params ReadOnlySpan<Element> children) => Container(LayoutAlgorithm.Flex.Column, children);

    /// <summary>
    /// Makes a container that lays its children out in a row, in the order given (a flex row).
    /// </summary>
    /// <param name="children">The children: nodes of the same tree with no parent.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">A child is no node, is of another tree, or has a parent.</exception>
    [UiThreadOnly]
    public static Element Row(params ReadOnlySpan<Element> children) => Container(LayoutAlgorithm.Flex.Row, children);

    /// <summary>
    /// Makes a container that lays its children out in a grid of columns and rows (design §3.3, CSS Grid): each child goes where
    /// its <see cref="ElementExtensions.GridColumn(Element, int, int)"/> and <see cref="ElementExtensions.GridRow(Element, int, int)"/>
    /// put it, and the auto-placement algorithm places the others in the next free cells, row by row, adding rows as needed.
    /// </summary>
    /// <param name="columns">The explicit grid's columns, such as <c>[Track.Px(120), Track.Fr(1)]</c>; empty for none;
    /// <c>[Track.Subgrid()]</c> for the parent grid's columns that the grid spans.</param>
    /// <param name="rows">The explicit grid's rows; empty for none, which makes a row for each line of items; <c>[Track.Subgrid()]</c>
    /// for the parent grid's rows.</param>
    /// <param name="children">The children: nodes of the same tree with no parent.</param>
    /// <returns>The grid.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">A child is no node, is of another tree, or has a parent; or a track list holds
    /// <see cref="Track.Subgrid"/> with another entry, or a repetition of line names alone.</exception>
    [UiThreadOnly]
    public static Element Grid(ReadOnlySpan<GridTrack> columns, ReadOnlySpan<GridTrack> rows, params ReadOnlySpan<Element> children)
    {
        CheckTrackList(columns, nameof(columns));
        CheckTrackList(rows, nameof(rows));
        return Container(new LayoutAlgorithm.Grid(new GridProps { Columns = [.. columns], Rows = [.. rows] }), children);
    }

    // A subgrid's entry stands alone in its track list, and a repetition of line names alone belongs to its line names.
    private static void CheckTrackList(ReadOnlySpan<GridTrack> template, string parameter)
    {
        foreach (GridTrack entry in template)
        {
            if (entry.IsSubgrid && template.Length > 1)
            {
                throw new ArgumentException("Track.Subgrid is the only entry of its track list.", parameter);
            }

            if (entry.IsNameRepeat)
            {
                throw new ArgumentException("A repetition of line names alone goes in the line names of Track.Subgrid.", parameter);
            }
        }
    }

    /// <summary>
    /// Makes text that does not change, at <see cref="DefaultFontSize"/>, in the OS's UI language (the one the window's host reads), with the color its ancestors give
    /// (design §5.0, "The color of text").
    /// </summary>
    /// <param name="content">The text.</param>
    /// <returns>The text node.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Text(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        Element text = TextLeaf();
        text.Tree!.SetText(text.Node, content);
        return text;
    }

    /// <summary>
    /// Makes text that <paramref name="content"/> writes again whenever a signal it read changes. Each change makes a string; use
    /// <see cref="Text(TextBuilder)"/> for text that changes often.
    /// </summary>
    /// <param name="content">The text, read in an effect of the current scope.</param>
    /// <returns>The text node.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Text(Func<string> content)
    {
        ArgumentNullException.ThrowIfNull(content);
        Element text = TextLeaf();
        UiTree tree = text.Tree!;
        NodeHandle node = text.Node;
        _ = Effect.Create(() =>
        {
            string written = content();
            if (tree.Nodes.IsAlive(node))
            {
                tree.SetText(node, written);
            }
        });
        return text;
    }

    /// <summary>
    /// Makes text that <paramref name="content"/> writes again whenever a signal it read changes, into a buffer that the node takes
    /// in place of its own when the text differs. A text equal to the one there changes nothing, and writing again allocates nothing
    /// once the buffers have grown (design §2.13).
    /// </summary>
    /// <param name="content">The text's writer, run in an effect of the current scope.</param>
    /// <returns>The text node.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element Text(TextBuilder content)
    {
        ArgumentNullException.ThrowIfNull(content);
        Element text = TextLeaf();
        UiTree tree = text.Tree!;
        NodeHandle node = text.Node;

        // The inline objects belong to the scopes that made them: the node lets go of them before it goes away, which runs before
        // its removal (a scope's cleanups run newest first), so that the removal of its subtree does not free them (design §4.8).
        Scope.OnCleanup(
            static (tree, node) =>
            {
                if (tree.Nodes.IsAlive(node) && !tree.Nodes.GetRef(node).FirstChild.IsNone)
                {
                    tree.DropChildren(node);
                }
            },
            tree,
            node
        );
        _ = Effect.Create(() =>
        {
            if (!tree.Nodes.IsAlive(node) || tree.Nodes.GetRef(node).Text is not { } leaf)
            {
                return;
            }

            // The tree of a text leaf has text tools (CreateTextNode).
            TextContext context = tree.Text!;
            char[] buffer = context.RentSpare(out bool shared, out TextRangeWriter ranges);
            ranges.Tree = tree;
            ranges.Owner = node;
            char[]? released = buffer;
            try
            {
                var writer = new NodeTextWriter(buffer, ranges);
                content(ref writer);
                released = writer.Buffer;
                writer.Finish();
                bool text = leaf.TakeWritten(writer.Buffer, writer.Length, out released);
                bool hadLinks = leaf.Ranges?.HasLinks == true;
                bool look = leaf.TakeRanges(ranges, out bool layout);
                if (look)
                {
                    tree.CountLinkLeaf(hadLinks, leaf.Ranges?.HasLinks == true);
                }

                if (layout)
                {
                    TakeInlines(tree, node, leaf.Ranges);
                }

                // A change of the text or of the layout's ranges lays the leaf out again; a change of the look's only draws it again.
                if (text || layout)
                {
                    Invalidation.Invalidate(tree, node, ChangeKind.TextContent);
                }
                else if (look)
                {
                    Invalidation.Invalidate(tree, node, ChangeKind.Color);

                    // A change of the look alone may change a link's URI, which the text's link node gives as its URL: the
                    // accessibility tree makes the text's node again (design §4.8, "a11y").
                    if (hadLinks || leaf.Ranges?.HasLinks == true)
                    {
                        tree.MarkAccessibilitySelf(node);
                    }
                }
            }
            finally
            {
                if (shared)
                {
                    context.ReturnSpare(released);
                }
            }
        });
        return text;
    }

    /// <summary>
    /// Shows one part or another by a condition (design §2.7): <paramref name="render"/>'s node while the condition is true, and
    /// <paramref name="fallback"/>'s, or nothing, while it is false. No box is added around the part: its node takes the place in
    /// the parent, as a child of it, so the parent lays it out as it would lay out the part itself. Each change of the condition's
    /// truth makes the other part again, in a new scope, and disposes the part shown before, with what it made; a value of the same
    /// truth changes nothing. Nothing in place shows as an empty hidden node, which the layout does not see. A part that throws, or
    /// that returns no node of the current tree with no parent, is reported to <see cref="ErrorReporting"/>, and the error node
    /// takes its place (design §2.2.2, "未処理の例外の行き先").
    /// </summary>
    /// <param name="when">The condition.</param>
    /// <param name="render">What the true state shows: a node of the current tree with no parent, made in the part's scope.</param>
    /// <param name="fallback">What the false state shows; nothing when <see langword="null"/>.</param>
    /// <param name="motion">How a part enters and leaves (design §2.14): the part shown leaves first, paused (its effects held), and
    /// the new one enters; a condition that comes back while a part leaves turns its exit into an entry. The part shown first does
    /// not enter. At once when <see langword="null"/>.</param>
    /// <returns>The node of the part shown first, to put in a parent. Put it in a parent before the condition changes: a change
    /// before that is reported to <see cref="ErrorReporting"/> and shows nothing new.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Show(IReadOnlySignal<bool> when, Func<Element> render, Func<Element>? fallback = null, ShowMotion? motion = null)
    {
        ArgumentNullException.ThrowIfNull(when);
        ArgumentNullException.ThrowIfNull(render);
        UiTree tree = CurrentTree();
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("Show is made inside a scope, which owns its parts; there is no current scope.");
        }

        return new Element(tree, ShowBlock.Create(tree, when, render, fallback, motion).Node);
    }

    /// <summary>
    /// Makes an element that shows the pictures an app draws with its own GPU code (design §5.0.5). It has the size it is given, and
    /// none otherwise: the app reads the size from <see cref="XylemUI.ExternalSurface.Size"/> and draws a picture of it. Several elements, in one
    /// window or more, can show one surface. It is a node like any other: the pointer handlers it is given get the position in it.
    /// </summary>
    /// <param name="surface">The surface, which the app disposes; the element does not.</param>
    /// <param name="options">How it is shown; the defaults when <see langword="null"/>.</param>
    /// <returns>The element's node.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ExternalSurfaceView(ExternalSurface surface, ExternalSurfaceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        UiTree tree = CurrentTree();
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("Elements are made inside a scope, which owns them; there is no current scope.");
        }

        return ExternalSurfaceBlock.Create(tree, surface, options ?? new ExternalSurfaceOptions());
    }

    /// <summary>
    /// Makes an image element (design §5.0.4, "API"): the image of <paramref name="source"/>, read and decoded on a worker thread.
    /// While it is read, the element shows <see cref="ImageOptions.Loading"/>, and when it could not be read,
    /// <see cref="ImageOptions.Error"/>; each is a box of size 0 when not given. A box not given a size takes the image's pixels as
    /// logical pixels; given one side, it takes the other from the image's ratio (design §5.0.4, "Size"). A side its container
    /// stretches counts as given: in a block, or in a flex container that stretches it across, the box takes the container's width
    /// and the ratio's height, smaller than the image in a narrow container and larger in a wide one (Issue #2270). Set
    /// <c>Width</c> or <c>MaxWidth</c> on the element to keep it from growing past a width.
    /// </summary>
    /// <remarks>
    /// The decoded image belongs to the window's cache (design §5.0.4, "Cache"; <see cref="ImageCache"/>): the elements of a window
    /// that show equal sources at the same <see cref="ImageOptions.DecodeWidth"/> and <see cref="ImageOptions.DecodeHeight"/> share
    /// one decode and one image, and an image the cache holds is shown at once, with no loading part before it. When the element's
    /// scope is disposed, the cache keeps the image for a later element within its limits.
    /// </remarks>
    /// <param name="source">Where the image's bytes come from.</param>
    /// <param name="options">How the image is read, sized, and shown; the defaults when <see langword="null"/>.</param>
    /// <returns>The image's node.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Image(ImageSource source, ImageOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Image(() => source, options);
    }

    /// <summary>
    /// Makes an image element whose source <paramref name="source"/> reads again whenever a signal it read changes. A source equal to
    /// the one shown changes nothing; another lets the image shown go at once and shows the loading part until the new one is read
    /// (IM1's Grill, Q20). A source whose image the window's cache holds is shown at once, with no loading part in between
    /// (design §5.0.4, "Cache"). It is sized as <see cref="Image(ImageSource, ImageOptions?)"/> is: a wide block or a stretching flex
    /// container grows a box given no size, which <c>Width</c> or <c>MaxWidth</c> stops.
    /// </summary>
    /// <param name="source">The source, read in an effect of the element's scope.</param>
    /// <param name="options">How the image is read, sized, and shown; the defaults when <see langword="null"/>.</param>
    /// <returns>The image's node.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Image(Func<ImageSource> source, ImageOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        UiTree tree = CurrentTree();
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("Elements are made inside a scope, which owns them; there is no current scope.");
        }

        return ImageBlock.Create(tree, source, options ?? new ImageOptions());
    }

    /// <summary>
    /// Makes a box that scales its content to fit it (design §13.1, "The container group", Viewbox): the content is laid out at its
    /// max-content size, centered in the box's content box, and scaled about its center as <paramref name="fit"/> asks, as an image
    /// fills its box (<see cref="ImageFit"/>); what goes past the box is cut off. A new size of the box changes the scale only and
    /// lays the content out no more. A box not given a size takes the content's size times the scale that fits the content into
    /// the sides the box knows and the space its parent gives (Avalonia's <c>Viewbox.MeasureOverride</c>): given its width alone
    /// under a parent of unbounded height, it takes its height from the content's ratio; a parent's bounded height bounds the
    /// scale too, and the box is then as high as the scaled content.
    /// </summary>
    /// <remarks>
    /// The box clips as <see cref="Overflow.Clip"/>, which makes no
    /// scroll container (no scroll range, no scroll to reveal a focused node, no scroll viewer for assistive technology), with
    /// a minimum width and height of 0, so that a flex or grid parent can make it smaller than its content. A percentage in the
    /// content resolves as auto: the content is given no parent size. The scale is the transform of a node the box makes between
    /// itself and the content, so that a transform set on the content stays the content's own. Pointer input and assistive
    /// technology see the content where it is drawn.
    /// </remarks>
    /// <param name="content">The content: a node of the same tree with no parent.</param>
    /// <param name="fit">How the content fills the box.</param>
    /// <returns>The box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fit"/> is not a value of <see cref="ImageFit"/>.</exception>
    [UiThreadOnly]
    public static Element Viewbox(Element content, ImageFit fit = ImageFit.Contain)
    {
        if (fit is < ImageFit.Contain or > ImageFit.None)
        {
            throw new ArgumentOutOfRangeException(nameof(fit), fit, "The fit is a value of ImageFit.");
        }

        Element scaled = Own(new LayoutStyle());
        Append(scaled, content, nameof(content));
        UiTree tree = scaled.Tree!;
        NodeHandle inner = scaled.Node;

        // Made now, so that the layout writes the scale into a look the node has and allocates nothing in a frame.
        tree.SetTransform(inner, Matrix3x2.Identity);
        NodeHandle box = tree.CreateNode(
            new LayoutStyle
            {
                Algorithm = new LayoutAlgorithm.Viewbox(fit),
                OverflowX = Overflow.Clip,
                OverflowY = Overflow.Clip,
                MinWidth = Length.Px(0),
                MinHeight = Length.Px(0),
            },
            (known, available) => LayoutEngine.MeasureViewbox(tree, inner, fit, known, available)
        );
        Own(tree, box);
        tree.AppendChild(box, inner);
        return new Element(tree, box);
    }

    /// <summary>
    /// Makes a window of its own, owned by the window this element is in, open while the signal is true (design §6.0.1, "`Window` の
    /// 要素"): a floating panel, say. It stays above its owner, hides when the owner is minimized, and closes with it.
    /// <paramref name="render"/> runs each time the window opens, in a scope under the current one, so it sees the values provided
    /// here, the locale and the OS's appearance among them; the window has its own focus, frames, and accessibility tree. A key goes no
    /// further than the window's root and the app's own handlers.
    /// </summary>
    /// <remarks>
    /// False in the signal, or the disposal of the current scope, closes the window and the windows it owns, and asks none of them. A
    /// window the user closes asks <see cref="OwnedWindowOptions.Closing"/> first, then writes false to the signal. When the owner
    /// closes, or the app quits, the owned windows are asked before their owner, and one that cancels keeps them all open. The window
    /// opens after its owner has opened, and comes to the screen after the batch or the effect that wrote true.
    /// </remarks>
    /// <param name="isOpen">Whether the window is open.</param>
    /// <param name="render">The root function: makes the window's content with <see cref="Elements"/> and returns it.</param>
    /// <param name="options">The window; <see langword="null"/> for the defaults of <see cref="OwnedWindowOptions"/>.</param>
    /// <returns>A node of no size, out of its parent's flow, which stands for the window in its owner's tree.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, the window belongs to no app, or there is no
    /// current scope.</exception>
    /// <exception cref="ArgumentException">The options are none a window can have: the size is not a positive number, or the title bar,
    /// the backdrop, or the state is none of the values of its type.</exception>
    [UiThreadOnly]
    public static Element Window(Signal<bool> isOpen, Func<Element> render, OwnedWindowOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(render);
        options ??= new OwnedWindowOptions();
        options.ToWindowOptions().Verify(nameof(options));
        if (CurrentTree().MainWindow.Core is not { } owner || AppCore.Current is null)
        {
            throw new InvalidOperationException("Window is made in a window of an app that runs (XylemApp.Run): it is opened by the app.");
        }

        Element anchor = Own(
            new LayoutStyle
            {
                Position = Position.Absolute,
                Width = Length.Px(0),
                Height = Length.Px(0),
            }
        );
        OwnedWindow.Create(owner, isOpen, render, options);
        return anchor;
    }

    /// <summary>
    /// Returns the tree whose root function runs now.
    /// </summary>
    /// <returns>The current tree.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running.</exception>
    internal static UiTree CurrentTree() =>
        UiTree.Current
        ?? throw new InvalidOperationException("Elements are made while a window's root function runs (XylemApp.Run); no tree is current.");

    /// <summary>
    /// Returns the text style of text that sets none, in a language.
    /// </summary>
    /// <param name="language">The language.</param>
    /// <returns>The default text style.</returns>
    internal static TextStyle DefaultTextStyle(TextLanguage language) => new(FontRequest.Default, DefaultFontSize, language, float.NaN);

    // A node of the current tree, owned by the current scope: disposing the scope takes it out and frees it.
    private static Element Own(LayoutStyle style)
    {
        UiTree tree = CurrentTree();
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("Elements are made inside a scope, which owns them; there is no current scope.");
        }

        NodeHandle node = tree.CreateNode(style);
        Own(tree, node);
        return new Element(tree, node);
    }

    /// <summary>
    /// Makes the current scope remove the node when it is disposed, with no closure made for the node (row Q32, Issue #1384).
    /// </summary>
    /// <param name="tree">The node's tree.</param>
    /// <param name="node">The node.</param>
    internal static void Own(UiTree tree, NodeHandle node) =>
        Scope.OnCleanup(
            static (tree, node) =>
            {
                if (tree.Nodes.IsAlive(node))
                {
                    tree.Remove(node);
                }
            },
            tree,
            node
        );

    // Makes the inline objects of a text's ranges the children of its node, in the order of the text (design §4.8). The children
    // the write left out lose the focus, as a node taken out of the tree does (design §7, "Removed, hidden, or disabled"), and are
    // let go of, alive: their scopes remove them. A write with the same children changes nothing.
    private static void TakeInlines(UiTree tree, NodeHandle node, TextRanges? ranges)
    {
        ReadOnlySpan<InlineObject> inlines = ranges is { } r ? r.Inlines : default;
        NodeHandle child = tree.Nodes.GetRef(node).FirstChild;
        int same = 0;
        while (same < inlines.Length && !child.IsNone && inlines[same].Child == child)
        {
            child = tree.Nodes.GetRef(child).NextSibling;
            same++;
        }

        if (same == inlines.Length && child.IsNone)
        {
            return;
        }

        // A move a focus handler asks for waits until the children kept are back in the tree.
        FocusManager focus = tree.WindowOf(node).Focus;
        focus.HoldMoves();
        try
        {
            for (child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                if (ranges?.HasInline(child) != true)
                {
                    focus.Lose(child);
                }
            }

            tree.DetachChildren(node);
            NodeHandle previous = default;
            foreach (InlineObject inline in inlines)
            {
                tree.InsertAfter(node, previous, inline.Child);
                previous = inline.Child;
            }
        }
        finally
        {
            focus.ReleaseMoves();
        }
    }

    private static Element TextLeaf()
    {
        UiTree tree = CurrentTree();
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("Elements are made inside a scope, which owns them; there is no current scope.");
        }

        TextLanguage language = tree.LeafTextLanguage(out UiTree.LocaleLeaves? locale, out bool rightToLeft);

        // No field is the leaf's own: it takes the text style of the containers it is put under (design §2.13, "The text style a
        // container gives"), and the defaults where none gives one.
        NodeHandle node = tree.CreateTextNode(new LayoutStyle(), DefaultTextStyle(language), TextStyleFields.None);
        var leaf = tree.Nodes.GetRef(node).Text!;
        tree.RememberLocale(node, locale);
        _ = leaf.SetPlacement(TextAlignment.Start, rightToLeft);
        Own(tree, node);
        return new Element(tree, node);
    }

    private static Element Container(LayoutAlgorithm algorithm, ReadOnlySpan<Element> children)
    {
        Element container = Own(new LayoutStyle { Algorithm = algorithm });
        foreach (Element child in children)
        {
            Append(container, child, nameof(children));
        }

        return container;
    }

    private static void Append(Element parent, Element child, string name)
    {
        if (child.IsNone || !ReferenceEquals(child.Tree, parent.Tree))
        {
            throw new ArgumentException("A child is a node of the same tree as its parent.", name);
        }

        if (!child.Tree!.Nodes.GetRef(child.Node).Parent.IsNone)
        {
            throw new ArgumentException("A child has no parent yet.", name);
        }

        parent.Tree!.AppendChild(parent.Node, child.Node);
    }
}
