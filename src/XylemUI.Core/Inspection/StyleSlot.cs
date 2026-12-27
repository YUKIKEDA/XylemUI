namespace XylemUI;

/// <summary>
/// What one setter of the tree writes, where the developer tools can try a value (<see cref="TriedStyles"/>).
/// </summary>
internal enum StyleSlot : byte
{
    /// <summary>The layout's style (<see cref="UiTree.SetStyle"/>).</summary>
    Layout,

    /// <summary>The background.</summary>
    Background,

    /// <summary>The border's paint.</summary>
    BorderPaint,

    /// <summary>The color of text: a text leaf's own, or the one a node gives the texts below it.</summary>
    Foreground,

    /// <summary>The corner radii.</summary>
    CornerRadius,

    /// <summary>The shadow.</summary>
    Shadow,

    /// <summary>The opacity.</summary>
    Opacity,

    /// <summary>The look while the pointer is over the node.</summary>
    Hovered,

    /// <summary>The look while the node is pressed.</summary>
    Pressed,

    /// <summary>The size of text: a text leaf's own, or the one a node gives the texts below it; <see langword="null"/> for none.</summary>
    FontSize,

    /// <summary>The weight of text, as <see cref="FontSize"/>.</summary>
    FontWeight,

    /// <summary>The states whose look a node shows (<see cref="UiTree.SetPseudoState"/>).</summary>
    States,

    /// <summary>The last of them.</summary>
    Last = States,
}
