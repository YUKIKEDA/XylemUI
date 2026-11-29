namespace XylemUI;

/// <summary>
/// What the input of a window asks of the platform (design §7, "Pointer input"): to capture the pointer and to show a cursor.
/// Core references no OS type; the window implements it.
/// </summary>
internal interface IPointerPlatform
{
    /// <summary>
    /// Captures the pointer to the window, so that its moves and releases come outside the window too (Win32's <c>SetCapture</c>).
    /// </summary>
    void Capture();

    /// <summary>
    /// Releases the capture (Win32's <c>ReleaseCapture</c>). The window does not report the release as a capture lost.
    /// </summary>
    void ReleaseCapture();

    /// <summary>
    /// Shows <paramref name="cursor"/> while the pointer is over the window's client area.
    /// </summary>
    /// <param name="cursor">The shape.</param>
    void SetCursor(CursorKind cursor);

    /// <summary>
    /// Writes the coalesced points of the pointer message being handled for a pointer, newest first, in the window's client
    /// coordinates (physical pixels), as Win32's pointer history gives them (design §7, "Touch and pen"). It is called while the
    /// message is delivered: Win32 keeps the history of the thread's last pointer message only.
    /// </summary>
    /// <param name="pointerId">The pointer's number, as <see cref="PointerInput.PointerId"/> has it.</param>
    /// <param name="destination">Where to write; no more points than it holds.</param>
    /// <returns>The points written; 0 when the platform keeps no history, which leaves the event's own point alone.</returns>
    int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;

    /// <summary>
    /// Moves the platform's gestures one frame on (design §7, "Touch and pen", row I1c): Win32 calls DirectManipulation's
    /// <c>Update</c> and delivers the touchpad's pan inputs that came meanwhile, oldest first, with the frame's time. The frames call it
    /// at their start, after reading the frame's time and before the layout pass.
    /// </summary>
    /// <param name="frameTime">The frame's time (<see cref="WindowFrames.FrameTime"/>), which the inputs carry as their time.</param>
    /// <returns>Whether a gesture goes on and asks for the next frame; <see langword="false"/> for a platform without gestures.</returns>
    bool UpdateGestures(TimeSpan frameTime) => false;

    /// <summary>
    /// Hands a drag that left the window to the OS (design §7, "Drag and drop", "Out to the OS"), and returns when the OS's drag ends:
    /// the window's input is the OS's meanwhile. A platform with no such drag drops nothing.
    /// </summary>
    /// <param name="data">What the value is outside the app.</param>
    /// <param name="allowed">The effects the source allows.</param>
    /// <returns>The effect the drop chose, or <see cref="DragEffects.None"/> when it was cancelled or dropped where nothing took it.</returns>
    DragEffects StartExternalDrag(ExternalDragData data, DragEffects allowed) => DragEffects.None;
}

/// <summary>
/// One coalesced point of a pointer's history as the platform reads it (design §7, "Touch and pen").
/// </summary>
/// <param name="X">The column, in the window's client coordinates (physical pixels).</param>
/// <param name="Y">The row, in physical pixels.</param>
/// <param name="Pressure">The pressure, 0 to 1.</param>
/// <param name="TiltX">The tilt along x, in degrees.</param>
/// <param name="TiltY">The tilt along y, in degrees.</param>
/// <param name="Twist">The twist, in degrees.</param>
/// <param name="Timestamp">When the point was taken.</param>
internal readonly record struct PointerHistoryPoint(int X, int Y, float Pressure, float TiltX, float TiltY, float Twist, TimeSpan Timestamp)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!global::XylemUI.RecordTextSwitches.Core.RecordText.IsEnabled)
        {
            return "PointerHistoryPoint";
        }

        var text = global::XylemUI.RecordTextSwitches.Core.RecordText.Begin("PointerHistoryPoint");
        return global::XylemUI.RecordTextSwitches.Core.RecordText.End(text, PrintMembers(text));
    }
}
