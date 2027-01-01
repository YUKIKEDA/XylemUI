namespace XylemUI;

/// <content>
/// The pictures of subtrees drawn into images (design §13.1, "タブの一覧").
/// </content>
internal sealed partial class WindowFrames
{
    // The list of the picture being drawn: one for them all, as each is drawn before the next is written.
    private DisplayList? _pictureList;

    // Whether a picture was drawn in this frame.
    private bool _captured;

    /// <summary>
    /// Lays out a subtree that was shown for its picture, as the frame's layout pass lays out the window: the rows its lists need are
    /// made, and the parts that place what they draw from their boxes place it.
    /// </summary>
    internal void LayOutForPicture()
    {
        bool main = false;
        _ = LayOut(popups: false, ref main);
    }

    /// <summary>
    /// Draws a subtree, from its last layout, into an image that <see cref="TextureCache.Reserve"/> took: its box from the image's
    /// top left, over the window's clear color, in the color of text it inherits. That an ancestor hides it does not matter. The
    /// subtree takes no pointer from it. The frame then builds the window's list and draws.
    /// </summary>
    /// <param name="node">The subtree's root, laid out and not hidden itself.</param>
    /// <param name="image">The image.</param>
    /// <param name="scale">The picture's scale, from the subtree's logical pixels to the image's pixels.</param>
    /// <returns>
    /// Whether the picture was drawn: <see langword="false"/> when the target could not hold it (a GPU buffer over its limit, design
    /// §5.0.2), and the image keeps what it showed.
    /// </returns>
    internal bool Capture(NodeHandle node, ImageHandle image, float scale)
    {
        DisplayList list = _pictureList ??= new DisplayList();
        list.ClearCommands(scale);
        _building = list;
        _noHitDepth = 1;
        IsBuilding = true;
        try
        {
            Color text = InheritedText(_tree.Nodes.GetRef(node).Parent);

            // The scopes the ancestors' looks pushed are not the picture's. The pictures of one frame share the list, and are one frame
            // for its kept shapes: a frame for each let go the shapes of the picture before it, to make them again in the next frame.
            if (_captured)
            {
                list.ClearCommands(scale);
            }
            else
            {
                list.Reset(scale);
            }

            Rect rect = _tree.Nodes.GetRef(node).Layout.Rect;
            DrawNode(node, -rect.X, -rect.Y, text, hitsOnly: false);
        }
        finally
        {
            _building = _list;
            _noHitDepth = 0;
            _ringCount = 0;
            ResetShadows();
            IsBuilding = false;
        }

        // Each picture is drawn at once, so its glyphs may take the room of the ones before it: a frame of the atlas for each. The
        // window's lists are all built after it, in a frame of their own.
        _captured = true;
        _atlas.BeginFrame();
        _atlasFrame = _atlas.Frame;
        list.ResolveGlyphs(_atlas);
        _target.CaptureInto(list, image, ClearColor, _atlas, _window.Images);
        return !_target.DroppedLastCapture;
    }

    // The color of text a node gives its children: its look's, in the state it is in, else the one it inherits. The shadows of text it
    // gives them are left as the ones the draw is in.
    private Color InheritedText(NodeHandle node)
    {
        if (node.IsNone)
        {
            return RootText;
        }

        ref UiNode at = ref _tree.Nodes.GetRef(node);
        Color text = InheritedText(at.Parent);
        if (_tree.Nodes.GetRef(node).Visual is not { } visual)
        {
            return text;
        }

        PseudoState state = _tree.Nodes.GetRef(node).Pseudo;
        if (visual.States is null && visual.Transitions is null)
        {
            if (visual.TextShadows is { } shadows)
            {
                PushShadows(shadows);
            }

            return visual.Foreground ?? text;
        }

        // In the node's own size, which a function that writes the path it is cut to is called for.
        bool hitsOnly = true;
        Rect rect = _tree.Nodes.GetRef(node).Layout.Rect;
        var box = new Rect(0, 0, rect.Width, rect.Height);
        box = visual.DrawnSize?.Apply(box) ?? box;
        int pushed = DrawResolved(node, visual, state, default, box, ref text, ref hitsOnly);
        for (int scopes = pushed % ShadowsPushed; scopes > 0; scopes--)
        {
            _building.Pop();
        }

        return text;
    }

    // The stage of the pictures: the ones that are due, then the layout of what they changed, then, in a frame that draws, the live
    // ones. Returns whether one was drawn.
    private bool DrawPictures(bool popups, ref bool layout, ref bool mainLayout)
    {
        _captured = false;
        List<ISubtreePictures> pictures = _window.Pictures;
        for (int i = 0; i < pictures.Count; i++)
        {
            pictures[i].DrawDue(this);
        }

        if (_window.LayoutRoots.Count > 0)
        {
            bool laidOut = LayOut(popups, ref mainLayout);
            LayoutPasses++;
            layout |= laidOut;
            layout |= Settle(laidOut, popups, ref mainLayout);
        }

        if (layout || _captured || _window.PaintUpdates.Count > 0 || _window.PopupsChanged)
        {
            for (int i = 0; i < pictures.Count; i++)
            {
                pictures[i].DrawLive(this);
            }
        }

        return _captured;
    }
}
