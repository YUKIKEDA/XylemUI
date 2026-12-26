namespace XylemUI;

/// <summary>
/// What a present of <see cref="IRenderTarget.Present"/> did (design §2.11, "Present が返す状態").
/// </summary>
internal enum PresentResult
{
    /// <summary>The frame was given to the display: the frame clock counts it (<see cref="IFrameScheduler.FramePresented"/>).</summary>
    Shown,

    /// <summary>
    /// The window is hidden by others, or its monitor is off (<c>DXGI_STATUS_OCCLUDED</c>): the frame is not counted, and the next
    /// one waits on the timer, as after a frame that did not present.
    /// </summary>
    Occluded,

    /// <summary>The device was lost: the target gave the loss to the recovery (design §5.0.2), and the frame is not counted.</summary>
    Lost,
}
