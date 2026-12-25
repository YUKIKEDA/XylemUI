namespace XylemUI;

/// <summary>
/// Where an exception that the framework caught, reported, and went on from came from (design §2.2.2, "未処理の例外の行き先").
/// </summary>
public enum ExceptionSource : byte
{
    /// <summary>An effect's code (design §2.2.2).</summary>
    Effect,

    /// <summary>A cleanup that ran before an effect ran again (design §2.3).</summary>
    Cleanup,

    /// <summary>A flush or a layout pass that did not stabilize within its limit (design §2.2.2, §2.4.1).</summary>
    Stabilization,

    /// <summary>A measure function or a layout of the tree (design §2.4.1).</summary>
    Layout,

    /// <summary>A draw function (design §5.0).</summary>
    Paint,

    /// <summary>An input handler: a pointer, key, text, focus, action, or drag-and-drop handler (design §7).</summary>
    Input,

    /// <summary>
    /// A function that builds a part of the tree: the content and the fallback of <c>Show</c>, a row of <c>For</c> or
    /// <c>VirtualFor</c>, a popup's content, or a window's root content. The part is an error node.
    /// </summary>
    Build,

    /// <summary>A receiver of a <see cref="UiMessage"/> (design §2.12).</summary>
    Message,

    /// <summary>Work queued on the UI thread: a callback or a continuation that <see cref="UiDispatcher.Drain"/> runs (design §2.12),
    /// or the function of a <see cref="FrameCallback"/>.</summary>
    Dispatch,

    /// <summary>A window procedure or a callback of the window's host, caught at the native boundary (design §2.11.1).</summary>
    Window,
}
