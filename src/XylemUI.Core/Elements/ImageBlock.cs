using System.Numerics;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// The node of an image element and its states (design §5.0.4, "Size", "Owner and lifetime", "Display"; row IM1, 1b-2): while its
/// image is read, the loading part is its child; when the read failed, the error part; once read, it is a leaf whose content size
/// is the image's pixels as logical pixels, with the image's ratio, and its draw function draws the image as its fit asks.
/// </summary>
/// <remarks>
/// <para>
/// The node is the one the app holds and styles, so the states change its child and its measure, never the node. A part is made in
/// a scope of its own under the block's, as <see cref="ShowBlock"/> makes its parts.
/// </para>
/// <para>
/// The image belongs to the app's cache (<see cref="AppImageCache"/>; row IM1, 3a), not to the block: the block asks the
/// cache for its source at its decode size, shows the entry's image, and leaves the entry when its source changes or its scope is
/// disposed. The cache decides when the image is released and what becomes of a decode nobody waits for.
/// </para>
/// </remarks>
internal sealed class ImageBlock
{
    private readonly UiTree _tree;
    private readonly ImageOptions _options;
    private readonly SynchronizationContext? _context;
    private readonly ScopeRef _owner;
    private ImageSource? _source;
    private ImageEntry? _entry;

    // The cache the entry is from, which outlives the node: the node may be freed before the block's scope ends.
    private AppImageCache? _cache;
    private ImageHandle _image;
    private int _width;
    private int _height;
    private ScopeHandle _part;
    private NodeHandle _partNode;
    private bool _ratioSet;

    // Whether the image is decoded again after a loss of the GPU device: the box keeps the image's size and ratio, and the loading
    // part is out of the flow (design §5.0.2, "画像").
    private bool _reloading;

    private ImageBlock(UiTree tree, NodeHandle node, ImageOptions options, ScopeRef owner)
    {
        _tree = tree;
        Node = node;
        _options = options;
        _owner = owner;
        _context = SynchronizationContext.Current;
    }

    /// <summary>
    /// Gets the image element's node.
    /// </summary>
    public NodeHandle Node { get; }

    /// <summary>
    /// Gets the image shown, or <see langword="default"/> while it is read or when it failed.
    /// </summary>
    public ImageHandle Image => _image;

    /// <summary>
    /// Gets or sets the block that waits after this one for the same decode (<see cref="ImageEntry.FirstWaiting"/>); only
    /// <see cref="AppImageCache"/> writes it.
    /// </summary>
    internal ImageBlock? NextWaiting { get; set; }

    /// <summary>
    /// Gets or sets where the block stands among the elements that show an animation (<see cref="ImagePlayback.Add"/>); -1 when it
    /// shows none. Only <see cref="ImagePlayback"/> and the block write it.
    /// </summary>
    internal int ShowingIndex { get; set; } = -1;

    /// <summary>
    /// Gets or sets the block that shows the same entry's image before this one (<see cref="ImageEntry.FirstShowing"/>); only
    /// <see cref="AppImageCache"/> writes it.
    /// </summary>
    internal ImageBlock? PreviousShowing { get; set; }

    /// <summary>
    /// Gets or sets the block that shows the same entry's image after this one; only <see cref="AppImageCache"/> writes it.
    /// </summary>
    internal ImageBlock? NextShowing { get; set; }

    /// <summary>
    /// Gets or sets the entry in whose list of the blocks that show it the block is; <see langword="null"/> for none.
    /// </summary>
    internal ImageEntry? ShowingEntry { get; set; }

    /// <summary>
    /// Gets the window the element is in; <see langword="null"/> once its node is gone.
    /// </summary>
    internal UiWindow? Window => _tree.Nodes.IsAlive(Node) ? _tree.WindowOf(Node) : null;

    /// <summary>
    /// Gets the context the block's decodes post to.
    /// </summary>
    internal SynchronizationContext? Context => _context;

    /// <summary>
    /// Makes an image element in a scope of its own under the current one, which reads its first source at once.
    /// </summary>
    /// <param name="tree">The current tree.</param>
    /// <param name="source">The source, read in an effect when it is a function.</param>
    /// <param name="options">The options.</param>
    /// <returns>The element.</returns>
    public static Element Create(UiTree tree, Func<ImageSource> source, ImageOptions options)
    {
        ImageBlock? block = null;
        _ = Scope.Create(
            () =>
            {
                ImageBlock made = null!;
                NodeHandle node = tree.CreateNode(new LayoutStyle(), (known, _) => made.Measure(known));
                tree.Nodes.GetRef(node).Layout.MeasuresKnownSize = true;
                made = new ImageBlock(tree, node, options, Scope.CurrentRef);
                block = made;
                Scope.OnCleanup(() =>
                {
                    if (tree.Nodes.IsAlive(node))
                    {
                        tree.Remove(node);
                    }
                });
                Scope.OnCleanup(made.Dispose);
                tree.SetDraw(node, made.Draw);
                AccessibilityInfo info = options.Label is null
                    ? new AccessibilityInfo { Excluded = true }
                    : new AccessibilityInfo { Role = SemanticsRole.Image, Name = options.Label };
                tree.SetAccessibility(node, info);
                _ = Effect.Create(() => made.Load(source()));
            },
            "Image"
        );
        return new Element(tree, block!.Node);
    }

    // The content size of the leaf: the image's pixels as logical pixels (IM1's Grill, Q12). While a part is the child, the node
    // is not a leaf and this is not asked.
    // While it is decoded again after a loss of the device, the size of the image shown before (design §5.0.2, "画像"): the
    // loading part is out of the flow, so the node stays a leaf.
    // A side the layout has already decided, as a container's stretch decides it, gives the other through the box's ratio, as a
    // box given one side takes the other (IM1's Grill, Q12) and as CSS takes a content size through the preferred aspect ratio
    // (CSS Sizing 4, §5.1; CSS Flexbox §4.5's content size suggestion). The box's ratio is the image's unless the app set one.
    private MeasureResult Measure(OptionalSize known)
    {
        if (_image.IsNone && !_reloading)
        {
            return MeasureResult.Of(0, 0);
        }

        bool width = !float.IsNaN(known.Width);
        bool height = !float.IsNaN(known.Height);
        if (width == height)
        {
            return width ? MeasureResult.Of(known.Width, known.Height) : MeasureResult.Of(_width, _height);
        }

        float ratio = _tree.Nodes.GetRef(Node).Layout.Style.AspectRatio;
        if (!(ratio > 0))
        {
            ratio = (float)_width / _height;
        }

        return width ? MeasureResult.Of(known.Width, known.Width / ratio) : MeasureResult.Of(known.Height * ratio, known.Height);
    }

    // A source to show. An equal one changes nothing; another lets the image or the decode waited for go and asks the app's
    // cache for the new one (IM1's Grill, Q20): an image the cache holds is shown at once, with no loading part in between, and a
    // decode in flight is shared.
    private void Load(ImageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Equals(_source))
        {
            return;
        }

        _source = source;
        LetGo();
        var key = new ImageKey(source, _options.DecodeWidth ?? 0, _options.DecodeHeight ?? 0);
        _cache = _tree.WindowOfPart(Node).CachedImages;
        ImageEntry entry = _cache.Acquire(key, this, _context);
        switch (entry.State)
        {
            case ImageEntryState.Ready:
                _entry = entry;
                Show(entry);
                break;
            case ImageEntryState.Decoding:
                _entry = entry;
                ShowPart(_options.Loading);
                break;
            default:
                // Decoded here, with no loop to post to, and it failed: the cache does not keep the entry.
                ShowPart(_options.Error);
                break;
        }
    }

    /// <summary>
    /// Tells the block that the decode it waits for ended, on the UI thread: it shows the image, or the error part.
    /// </summary>
    /// <param name="entry">The entry <see cref="AppImageCache.Acquire"/> gave the block.</param>
    internal void Completed(ImageEntry entry)
    {
        if (!ReferenceEquals(entry, _entry) || !_tree.Nodes.IsAlive(Node))
        {
            return;
        }

        if (entry.State == ImageEntryState.Failed)
        {
            _entry = null;

            // Decoded again after a loss of the device and failed: as a first read that failed, with no size or ratio of an image.
            EndReloading();
            ShowErrorPart();
            return;
        }

        Show(entry);
    }

    /// <summary>
    /// Shows the loading part while the entry's image is decoded again after a loss of the GPU device (design §5.0.2, "画像"): the
    /// image is gone, the box keeps its size and ratio, and the part is placed over the box, out of the flow. The cache moved the
    /// block from the entry's showing list to its waiting list.
    /// </summary>
    internal void Reload()
    {
        _image = default;
        ShowingIndex = -1;
        _reloading = true;
        try
        {
            ShowPart(_options.Loading, overBox: true);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            // The app's loading part failed: the block waits for the decode with no part and no error node, and the other blocks and
            // the window go on. A part of Image reports as an effect, as it does when the source changes (design §2.2.2, question E9;
            // §5.0.2, "画像").
            ErrorReporting.Report(exception, ExceptionSource.Effect, Scope.NameOf(_owner));
        }

        Repaint();
    }

    /// <summary>
    /// Tells the block that the animation it shows could not go on: it shows the error part in place of the image (design §5.0.4,
    /// "Untrusted input").
    /// </summary>
    /// <param name="entry">The entry the block shows.</param>
    internal void Failed(ImageEntry entry)
    {
        if (!ReferenceEquals(entry, _entry) || !_tree.Nodes.IsAlive(Node))
        {
            return;
        }

        AppImageCache.StopShowing(entry, this);
        _entry = null;
        ShowingIndex = -1;
        LetGo();
        ShowErrorPart();
    }

    /// <summary>
    /// Marks the node for paint: the animation it shows advanced, and the texture has new pixels.
    /// </summary>
    internal void Repaint()
    {
        if (_tree.Nodes.IsAlive(Node))
        {
            Invalidation.Invalidate(_tree, Node, ChangeKind.Color);
        }
    }

    // The entry's image in place of the part.
    private void Show(ImageEntry entry)
    {
        RemovePart();
        _reloading = false;
        _image = entry.Image;
        _width = entry.Width;
        _height = entry.Height;
        entry.Playback?.Add(this);
        AppImageCache.Showing(entry, this);

        // The image's ratio, so that a box given one side takes the other from it (IM1's Grill, Q12), unless the app set a ratio.
        // An image decoded again after a loss of the device gives its ratio again, as its file may have changed.
        LayoutStyle style = _tree.WrittenStyleOf(Node);
        float ratio = (float)_width / _height;
        if (_ratioSet && style.AspectRatio == ratio)
        {
            // The same image as before the loss: the box does not move, and the image is drawn in it.
            Repaint();
        }
        else if (!style.HasAspectRatio || _ratioSet)
        {
            _ratioSet = true;
            _tree.SetStyle(Node, style with { AspectRatio = ratio });
        }
        else
        {
            Invalidation.Invalidate(_tree, Node, ChangeKind.Size);
        }
    }

    // Leaves the entry shown or waited for, and lets go of the ratio the image gave the box. The cache releases the image.
    private void LetGo()
    {
        Leave();
        EndReloading();
        if (!_image.IsNone)
        {
            _image = default;
            if (_tree.Nodes.IsAlive(Node))
            {
                Invalidation.Invalidate(_tree, Node, ChangeKind.Size);
            }
        }

        if (_ratioSet && _tree.Nodes.IsAlive(Node))
        {
            _ratioSet = false;
            _tree.SetStyle(Node, _tree.WrittenStyleOf(Node) with { AspectRatio = float.NaN });
        }
    }

    private void Dispose()
    {
        Leave();
        _image = default;
        _reloading = false;
    }

    // The size and the ratio kept while the image was decoded again go: an error part or another source takes the box.
    private void EndReloading()
    {
        if (!_reloading)
        {
            return;
        }

        _reloading = false;
        if (_tree.Nodes.IsAlive(Node))
        {
            Invalidation.Invalidate(_tree, Node, ChangeKind.Size);
            if (_ratioSet)
            {
                _ratioSet = false;
                _tree.SetStyle(Node, _tree.WrittenStyleOf(Node) with { AspectRatio = float.NaN });
            }
        }
    }

    private void Leave()
    {
        if (_entry is { } entry)
        {
            _entry = null;
            AppImageCache.StopShowing(entry, this);
            if (ShowingIndex >= 0)
            {
                // An animation that played its plays has no playing any more, and counts no elements.
                entry.Playback?.Remove(this);
                ShowingIndex = -1;
            }

            _cache!.Leave(entry, this);
        }
    }

    // Takes the part away, when there is one. It is a method of its own, apart from ShowPart: the function ShowPart gives the scope
    // captures its parameter, so ShowPart makes an object for it on entry, and an image the cache holds is shown with no
    // allocation (the Zero-Alloc test of switching between cached sources).
    private void RemovePart()
    {
        if (_partNode.IsNone)
        {
            return;
        }

        _tree.WindowOf(_partNode).Focus.Lose(_partNode);
        ScopeHandle old = _part;
        _part = default;
        _partNode = default;
        _tree.DetachChildren(Node);
        Scope.Dispose(old);
    }

    // The error part, when the cache tells the elements one after another: what its function throws is reported here, with the source
    // the image's effect reports it with, and the elements after this one are told too (Issue #1168). No part shows then, and no
    // error node (Issue #1069's question E9).
    private void ShowErrorPart()
    {
        try
        {
            ShowPart(_options.Error);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Effect, Scope.NameOf(_owner));
        }
    }

    // Makes `part` the node's child in place of the one there: nothing for null. Over the box, it is in a box placed on the node's
    // box and out of the flow, so that the node stays a leaf of the image's size (design §5.0.2, "画像").
    private void ShowPart(Func<Element>? part, bool overBox = false)
    {
        RemovePart();
        if (part is null)
        {
            return;
        }

        Element element = default;
        UiWindow? previousWindow = UiWindow.Current;
        Computation? running = ReactiveRuntime.Current;
        if (!Scope.TryEnter(_owner, out ScopeRef previousScope))
        {
            return;
        }

        UiWindow.Current = _tree.WindowOf(Node);
        ReactiveRuntime.Current = null;
        try
        {
            _part = Scope.Create(() => element = overBox ? Elements.Box(part()).Absolute(0, 0, 0, 0) : part(), "Image part");
        }
        finally
        {
            ReactiveRuntime.Current = running;
            UiWindow.Current = previousWindow;
            Scope.Exit(previousScope);
        }

        if (!element.IsIn(_tree.WindowOf(Node)) || !_tree.Nodes.GetRef(element.Node).Parent.IsNone)
        {
            Scope.Dispose(_part);
            _part = default;
            throw new InvalidOperationException("A part of Image returns a node of the same window with no parent.");
        }

        _partNode = element.Node;
        _tree.AppendChild(Node, _partNode);
    }

    // The image in the content box, as the fit asks.
    private void Draw(DrawingContext context, Rect bounds)
    {
        if (_image.IsNone)
        {
            return;
        }

        Vector4 box = ImageFitting.ContentBox(_tree, Node, bounds);
        if (box.Z <= 0 || box.W <= 0)
        {
            return;
        }

        Vector4 part = ImageFitting.Place(box, _width, _height, _options.Fit, out Vector4 destination);
        if (destination.Z > 0 && destination.W > 0)
        {
            context.DrawImage(destination.X, destination.Y, destination.Z, destination.W, _image, part);

            if (_entry?.Playback is { } playback)
            {
                NoteDrawn(playback);
            }
        }
    }

    // An animation goes on to its next frame after a frame drew it (design §5.0.4, "When it stops"). Out of the draw of a still image.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void NoteDrawn(ImagePlayback playback) => playback.NoteDrawn(_tree.WindowOf(Node));
}
