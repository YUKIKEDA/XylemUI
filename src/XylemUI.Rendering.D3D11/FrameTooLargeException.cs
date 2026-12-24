namespace XylemUI.Rendering.D3D11;

/// <summary>
/// A frame that a GPU buffer of the renderer could not hold: it needs more than the buffer's limit, or the buffer could not grow
/// (<c>E_OUTOFMEMORY</c>). The renderer does not draw or present the frame, so the window keeps its last picture, and reports this
/// once until a frame fits (design §5.0.2, "インスタンスのバッファの上限").
/// </summary>
internal sealed class FrameTooLargeException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FrameTooLargeException"/> class for a frame over a buffer's limit.
    /// </summary>
    /// <param name="buffer">The buffer's name.</param>
    /// <param name="bytes">The bytes the frame needs in it.</param>
    /// <param name="limit">The buffer's limit, in bytes.</param>
    public FrameTooLargeException(string buffer, long bytes, long limit)
        : base($"The frame needs {bytes} bytes in the {buffer} buffer, over its limit of {limit} bytes; it was not drawn.") { }

    /// <summary>
    /// Initializes a new instance of the <see cref="FrameTooLargeException"/> class for a buffer that could not grow.
    /// </summary>
    /// <param name="buffer">The buffer's name.</param>
    /// <param name="bytes">The bytes it was to grow to.</param>
    /// <param name="inner">The failure of the buffer's creation.</param>
    public FrameTooLargeException(string buffer, long bytes, Exception inner)
        : base($"The {buffer} buffer could not grow to {bytes} bytes; the frame was not drawn.", inner)
    {
        HResult = inner.HResult;
    }
}
