using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The setup of scroll-frames --zoom (row I2): the container zooms from 0.5 to 4, at 1.5 about its start.
internal static class ScrollFrameZoom
{
    public static void Set(UiTree tree, NodeHandle container, ScrollState state)
    {
        tree.SetZoom(container, 0.5f, 4);
        state.ZoomTo(1.5f, System.Numerics.Vector2.Zero);
    }
}
