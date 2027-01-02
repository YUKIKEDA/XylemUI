using TerraFX.Interop.DirectX;
using XylemUI.Rendering.D3D11;

namespace XylemUI.E2E;

// The refreshes of the display that kept the frame before, by the numbers of the swap chain's statistics: the refresh that showed each
// present (PresentCount, PresentRefreshCount). missed_frames counts the times between the frames' starts, which are uneven where a
// frame that starts late follows one that starts at once, with no refresh missed: on the RTX 3060 Ti a Mica window had 2 to 9 of
// those in 590 frames and lost none or one refresh (Issue #2088).
internal sealed unsafe class DisplayedRefreshes
{
    private uint _present;
    private uint _refresh;

    // The refreshes that showed no new frame though one was presented for them.
    public int Missed { get; private set; }

    // The times the statistics told of a present after the one before. They answer now and then for a window that DWM composes on a
    // PC with two monitors: Missed is 0 then for want of answers.
    public int Answers { get; private set; }

    // Reads the statistics; called once in each frame that counts.
    public void Read(D3D11Renderer renderer)
    {
        DXGI_FRAME_STATISTICS statistics;
        if (renderer.SwapChain->GetFrameStatistics(&statistics) < 0 || statistics.PresentCount == _present)
        {
            return;
        }

        // The counts go back when the window moves between composition and an overlay plane: counted again from there.
        if (Answers > 0 && statistics.PresentCount > _present && statistics.PresentRefreshCount > _refresh)
        {
            long missed = (long)(statistics.PresentRefreshCount - _refresh) - (statistics.PresentCount - _present);
            Missed += (int)Math.Max(0, missed);
        }

        (_present, _refresh) = (statistics.PresentCount, statistics.PresentRefreshCount);
        Answers++;
    }
}
