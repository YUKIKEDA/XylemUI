using System.Numerics;

namespace XylemUI.Core.Tests;

// The native views of a display list (design §5.0.6, row NV1): where they are on the window's pixels, their order, and that a list
// written again keeps none.
public sealed class NativeViewListTests
{
    /// <summary>
    /// A native view has the pixels that a rectangle of the same box fills, also in a transform that moves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.25.
    ///
    /// Steps:
    /// - Write a native view at (10.3, 5.2, 20, 10); push the move by (8, 4) and write another at the same box; fill the box and pop.
    ///
    /// Expected:
    /// - The edges times 1.25 go to the nearest pixel (13, 7, 38, 19), so the first is at (13, 7) and 25 by 12. The second is moved by
    ///   (10, 5), where the rectangle is. The first written is first.
    /// </remarks>
    [Fact]
    public void NativeView_IsOnThePixelsOfARectangle()
    {
        var first = new Part();
        var second = new Part();
        var list = new DisplayList();
        list.Reset(1.25f);

        list.NativeView(first, 10.3f, 5.2f, 20, 10);
        list.PushTransform(Matrix3x2.CreateTranslation(8, 4));
        list.NativeView(second, 10.3f, 5.2f, 20, 10);
        list.FillRect(10.3f, 5.2f, 20, 10, Color.FromRgb(0xCC3333));
        list.Pop();

        Assert.Equal([new NativeViewEntry(first, 13, 7, 25, 12), new NativeViewEntry(second, 23, 12, 25, 12)], list.NativeViews.ToArray());
        Assert.Equal([23, 12, 25, 12], list.Rects[..4].ToArray());
    }

    /// <summary>
    /// A list that is reset has no native views, and later ones start again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list with five native views, more than its first array holds.
    ///
    /// Steps:
    /// - Reset it, and write one other.
    ///
    /// Expected:
    /// - Five are read before the reset, none after it, and the one written last.
    /// </remarks>
    [Fact]
    public void Reset_LetsTheNativeViewsGo()
    {
        var list = new DisplayList();
        for (int i = 0; i < 5; i++)
        {
            list.NativeView(new Part(), i, 0, 10, 10);
        }

        int before = list.NativeViews.Length;
        list.Reset();
        int after = list.NativeViews.Length;
        var last = new Part();
        list.NativeView(last, 1, 2, 3, 4);

        Assert.Equal((5, 0), (before, after));
        Assert.Equal([new NativeViewEntry(last, 1, 2, 3, 4)], list.NativeViews.ToArray());
    }

    /// <summary>
    /// A box that is not a rectangle is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty display list.
    ///
    /// Steps:
    /// - Write a native view with a left edge that is not a number, and one with a negative width.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> for x and for width, and the list has no native view.
    /// </remarks>
    [Fact]
    public void NativeView_WithABadBox_IsRefused()
    {
        var list = new DisplayList();

        Assert.Throws<ArgumentOutOfRangeException>("x", () => list.NativeView(new Part(), float.NaN, 0, 10, 10));
        Assert.Throws<ArgumentOutOfRangeException>("width", () => list.NativeView(new Part(), 0, 0, -1, 10));
        Assert.Equal(0, list.NativeViews.Length);
    }

    private sealed class Part : INativeView
    {
        public void Attached(nint layer) { }

        public void Resized(int width, int height) { }

        public void Detached() { }

        public void Refused() { }
    }
}
