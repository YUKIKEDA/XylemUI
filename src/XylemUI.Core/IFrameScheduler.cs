namespace XylemUI;

/// <summary>
/// Calls back on the UI thread at the platform's next frame (design §2.11).
/// </summary>
/// <remarks>
/// <para>
/// One callback is pending at a time: a second <see cref="RequestFrame"/> before the frame replaces the first. The callback runs
/// once; call <see cref="RequestFrame"/> again from inside it to get the next frame. Pass a delegate that is created once, so that a
/// request does not allocate.
/// </para>
/// <para>
/// When the clock is a swap chain, a callback that presents calls <see cref="FramePresented"/>. After a callback that did not,
/// the next frame waits on a timer instead of the swap chain, which stays unsignaled until a present (design §2.11, "Frames
/// that do not present").
/// </para>
/// </remarks>
public interface IFrameScheduler
{
    /// <summary>
    /// Asks for <paramref name="callback"/> to run once, on the UI thread, at the next frame.
    /// </summary>
    /// <param name="callback">The work to run at the frame.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    void RequestFrame(Action callback);

    /// <summary>
    /// Drops the pending request, if any. The callback does not run.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    void CancelFrame();

    /// <summary>
    /// Tells the scheduler that the callback running has presented a frame. Called from inside the callback, after the present.
    /// </summary>
    /// <remarks>
    /// The default does nothing: a scheduler whose clock does not count presents (a timer, a test's) needs nothing of it.
    /// </remarks>
    void FramePresented() { }

    /// <summary>
    /// Asks for <paramref name="present"/> to run once, on the UI thread, when <paramref name="gpuDone"/> is set: the GPU has finished
    /// the frame presented before, and the frame the callback drew can be presented without stopping the thread (design §2.11, "待つ順").
    /// Called from inside the callback, in place of the present.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A scheduler that waits runs the window's messages meanwhile, and runs no frame until <paramref name="present"/> has run: a
    /// window has at most one frame drawn and not presented. A frame asked for meanwhile runs after it. When the event is not set
    /// within 500 ms, <paramref name="present"/> runs then (design §2.11, "待ちの上限").
    /// </para>
    /// <para>
    /// The default runs <paramref name="present"/> at once: a scheduler that cannot wait (a timer, a test's) presents as before. Pass
    /// a delegate that is created once, so that a request does not allocate.
    /// </para>
    /// <para>
    /// A frame is asked for with the event also when it is set already: <paramref name="present"/> then runs at once, and the event
    /// is the target's event of the frame presented last, which from then on tells when the GPU finishes this frame. The Windows
    /// scheduler reads that end for the next frame's late start (design §2.11, "待たない場合", row R2).
    /// </para>
    /// </remarks>
    /// <param name="gpuDone">The event (a Win32 <c>HANDLE</c>) that is set when the GPU has finished; never 0.</param>
    /// <param name="present">The present, which calls <see cref="FramePresented"/> when the frame was shown.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    void RequestPresent(nint gpuDone, Action present) => present();

    /// <summary>
    /// Gets the time between two refreshes of the screen the frames are shown on, which the developer tools compare a frame's time
    /// with; <see langword="null"/>, the default, when the scheduler does not know it.
    /// </summary>
    TimeSpan? RefreshInterval => null;
}
