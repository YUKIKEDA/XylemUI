using System.Numerics;

namespace XylemUI;

/// <summary>
/// An element that shows an <see cref="ExternalSurface"/> (design §5.0.5): it draws the surface's picture into its content box and
/// tells the surface the size of that box.
/// </summary>
internal sealed class ExternalSurfaceBlock
{
    private readonly ImageFit _fit;

    // What the last frame showed: how often the surface's picture had changed, and the size the node's commands were written for.
    private int _version;
    private int _width;
    private int _height;

    private ExternalSurfaceBlock(UiTree tree, NodeHandle node, ExternalSurface surface, ImageFit fit)
    {
        Tree = tree;
        Window = tree.WindowOf(node);
        Node = node;
        Surface = surface;
        _fit = fit;
    }

    /// <summary>
    /// Gets the tree of the element.
    /// </summary>
    public UiTree Tree { get; }

    /// <summary>
    /// Gets the window the element is in.
    /// </summary>
    public UiWindow Window { get; private set; }

    /// <summary>
    /// Gets the element's node.
    /// </summary>
    public NodeHandle Node { get; }

    /// <summary>
    /// Gets the surface.
    /// </summary>
    public ExternalSurface Surface { get; }

    /// <summary>
    /// Gets the size of the content box in physical pixels, as the last layout gave it.
    /// </summary>
    public ExternalSurfaceSize Size { get; private set; }

    /// <summary>
    /// Makes the element in the current scope.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="surface">The surface.</param>
    /// <param name="options">How it is shown.</param>
    /// <returns>The element.</returns>
    public static Element Create(UiTree tree, ExternalSurface surface, ExternalSurfaceOptions options)
    {
        NodeHandle node = default;
        _ = Scope.Create(
            () =>
            {
                node = tree.CreateNode(new LayoutStyle());
                var block = new ExternalSurfaceBlock(tree, node, surface, options.Fit);
                Scope.OnCleanup(() =>
                {
                    if (tree.Nodes.IsAlive(block.Node))
                    {
                        tree.Remove(block.Node);
                    }
                });
                Scope.OnCleanup(() =>
                {
                    _ = block.Window.Rows.Surfaces.Remove(block);
                    surface.Remove(block);
                });
                tree.SetDraw(node, block.Draw);
                tree.SetAccessibility(node, AccessibilityOf(options));
                if (options.Interactive)
                {
                    tree.SetFocusable(node, true);
                }

                tree.MarkRows(node).Surfaces.Add(block);
                surface.Add(block);
            },
            "ExternalSurfaceView"
        );
        return new Element(tree, node);
    }

    /// <summary>
    /// Notes that the element came to another window.
    /// </summary>
    /// <param name="window">The window.</param>
    public void MoveTo(UiWindow window)
    {
        bool changes = window.IsVisible != Window.IsVisible;
        Window = window;
        if (changes)
        {
            Surface.PublishShown();
        }
    }

    /// <summary>
    /// Reads the content box after a layout.
    /// </summary>
    public void Measure()
    {
        if (!Tree.Nodes.IsAlive(Node) || !Tree.Nodes.GetRef(Node).Layout.WasLaidOut)
        {
            return;
        }

        Rect rect = Tree.Nodes.GetRef(Node).Layout.Rect;
        Vector4 box = ImageFitting.ContentBox(Tree, Node, new Rect(0, 0, rect.Width, rect.Height));
        var size = new ExternalSurfaceSize(Pixels(box.Z), Pixels(box.W), Window.Scale);
        if (size != Size)
        {
            Size = size;
            Surface.PublishSize();
        }
    }

    /// <summary>
    /// Takes the picture the surface shows now. One of another size is drawn at another place or part, so the node is drawn again;
    /// one of the same size is drawn by the commands the node has.
    /// </summary>
    /// <returns>Whether it is another picture than the last frame's.</returns>
    public bool TakeShown()
    {
        if (_version == Surface.ShownVersion)
        {
            return false;
        }

        _version = Surface.ShownVersion;
        if (Surface.Shown is { } picture && (picture.Width != _width || picture.Height != _height))
        {
            Repaint();
        }

        return true;
    }

    /// <summary>
    /// Has the node drawn again.
    /// </summary>
    public void Repaint()
    {
        if (Tree.Nodes.IsAlive(Node))
        {
            Invalidation.Invalidate(Tree, Node, ChangeKind.Color);
        }
    }

    private static AccessibilityInfo AccessibilityOf(ExternalSurfaceOptions options) =>
        options.Interactive ? new AccessibilityInfo { Role = SemanticsRole.Pane, Name = options.Label }
        : options.Label is { } label ? new AccessibilityInfo { Role = SemanticsRole.Image, Name = label }
        : new AccessibilityInfo { Excluded = true };

    private int Pixels(float length) => length > 0 ? (int)MathF.Round(length * Window.Scale) : 0;

    private void Draw(DrawingContext context, Rect bounds)
    {
        (_width, _height) = Surface.Shown is { } shown ? (shown.Width, shown.Height) : (0, 0);
        Vector4 box = ImageFitting.ContentBox(Tree, Node, bounds);
        if (_width == 0 || box.Z <= 0 || box.W <= 0)
        {
            return;
        }

        Vector4 part = ImageFitting.Place(box, _width, _height, _fit, out Vector4 destination);
        if (destination.Z > 0 && destination.W > 0)
        {
            context.DrawSurface(destination.X, destination.Y, destination.Z, destination.W, Surface, part);
        }
    }
}
