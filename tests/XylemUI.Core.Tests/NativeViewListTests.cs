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

    /// <summary>
    /// A native view has the state and the clip's layer it is written in, also when nothing else is in the scope, and the product of the
    /// opacities around it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at a scale of 1.
    ///
    /// Steps:
    /// - Write a view in a turn, a rounded clip, and the opacities 0.5 and 0.5, with nothing drawn; then a rectangle in a scale of 2.
    ///
    /// Expected:
    /// - The view's opacity is 0.25, and its state has the turn and the clip, not the scale written after it.
    /// </remarks>
    [Fact]
    public void NativeView_KeepsTheScopesAroundIt()
    {
        var turn = Matrix3x2.CreateRotation(0.5f);
        var list = new DisplayList();

        list.PushOpacity(0.5f);
        list.PushTransform(turn);
        list.PushClip(0, 0, 40, 40, new CornerRadii(8));
        list.PushOpacity(0.5f);
        list.NativeView(new Part(), 10, 10, 20, 20);
        list.PopTo(0);
        list.PushTransform(Matrix3x2.CreateScale(2));
        list.FillRect(0, 0, 10, 10, Color.FromRgb(0xCC3333));
        list.Pop();

        NativeViewEntry entry = Assert.Single(list.NativeViews.ToArray());
        StateRecord state = list.States[entry.State];
        Assert.Equal((0.25f, turn), (entry.Opacity, state.Transform));
        Assert.Equal(new CornerRadii(8), Assert.Single(list.Clips.Slice(state.ClipStart, state.ClipCount).ToArray()).Radii);
        Assert.Equal(0, list.Holes.Length);
    }

    /// <summary>
    /// A group that draws behind an opaque native view in it has a hole for the view, whose part follows the groups between them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group of opacity 0.5 with a rectangle, and in it a group of 0.5 with a rectangle and a native view over both.
    ///
    /// Steps:
    /// - Read the holes with a view that is opaque, with one that is not, and with an opaque one beside the rectangles.
    ///
    /// Expected:
    /// - With the opaque view, the inner group has a hole of 1 and the outer one of 1 - (1 - 0.5) / (1 - 0.25), and both are layers.
    ///   With each other view there is no hole.
    /// </remarks>
    [Fact]
    public void Groups_HaveAHoleBehindAnOpaqueView()
    {
        DisplayList over = Faded(new Part(), 0);
        DisplayList clear = Faded(new Part { IsOpaque = false }, 0);
        DisplayList beside = Faded(new Part(), 50);

        Assert.Equal([1, 1 - (0.5f / 0.75f)], over.Holes.ToArray().Select(static hole => hole.Cut));
        Assert.Equal((1, 1), (over.Groups[0].HoleStart, over.Groups[0].HoleCount));
        Assert.Equal((0, 1), (over.Groups[1].HoleStart, over.Groups[1].HoleCount));
        Assert.True(over.Groups[0].Layer && over.Groups[1].Layer);
        Assert.Equal((0, 0), (clear.Holes.Length, beside.Holes.Length));
        Assert.Equal(0.25f, beside.NativeViews[0].Opacity);

        static DisplayList Faded(Part view, float x)
        {
            var list = new DisplayList();
            list.PushOpacity(0.5f);
            list.FillRect(0, 0, 40, 40, Color.FromRgb(0x0000FF));
            list.PushOpacity(0.5f);
            list.FillRect(0, 0, 40, 40, Color.FromRgb(0x000000));
            list.NativeView(view, x, 10, 20, 20);
            list.PopTo(0);
            return list;
        }
    }

    /// <summary>
    /// A clip to a path that takes its node's opacity gives it to the native views in it, as a group of that opacity does; one without an
    /// opacity changes nothing. Both cut the view to the box around the path.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A clip to the triangle (0, 0), (60, 0), (0, 40), with a rectangle and an opaque native view over it.
    ///
    /// Steps:
    /// - Read the view's opacity, the holes, and the view's rectangle with an opacity of 0.5 on the clip, and of 1.
    ///
    /// Expected:
    /// - 0.5 and one hole of 1; 1 and no hole. Both views are cut to (0, 0, 60, 40).
    /// </remarks>
    [Fact]
    public void ClipToAPath_GivesItsOpacityToTheView()
    {
        DisplayList faded = Cut(0.5f);
        DisplayList full = Cut(1);

        Assert.Equal((0.5f, 1f), (faded.NativeViews[0].Opacity, full.NativeViews[0].Opacity));
        Assert.Equal([1], faded.Holes.ToArray().Select(static hole => hole.Cut));
        Assert.Equal(0, full.Holes.Length);
        Assert.Equal(new Vector4(0, 0, 60, 40), faded.States[faded.NativeViews[0].State].ClipRect);
        Assert.Equal(new Vector4(0, 0, 60, 40), full.States[full.NativeViews[0].State].ClipRect);

        static DisplayList Cut(float alpha)
        {
            var list = new DisplayList();
            list.PushClip(new PathBuilder().MoveTo(0, 0).LineTo(60, 0).LineTo(0, 40).Close().Build(), Vector2.Zero, alpha);
            list.FillRect(0, 0, 80, 80, Color.FromRgb(0x0000FF));
            list.NativeView(new Part(), 0, 0, 80, 80);
            list.PopTo(0);
            return list;
        }
    }

    private sealed class Part : INativeView
    {
        public bool IsOpaque { get; init; } = true;

        public void Attached(nint layer, INativeViewSite site) { }

        public void Resized(int width, int height, float scale) { }

        public void Detached() { }

        public void Refused() { }
    }
}
