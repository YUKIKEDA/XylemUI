using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The clip that cuts a rounded rectangle out (row R11, design §5.0, "The clip that cuts out"): what the display list writes for it,
// the clips it is not taken together with, the layer past the limit, the hit test, and ClipOut on a node, which the draw stage
// pushes around the node and its subtree.
[Collection(UiThreadGroup.Name)]
public sealed class ClipOutTests(UiThreadFixture ui)
{
    private static readonly Color Red = Color.FromRgb(0xCC3333);
    private static readonly Color Blue = Color.FromRgb(0x3366CC);
    private static readonly NodeHandle First = new(1, 1);

    /// <summary>
    /// A cut-out of width or height 0 cuts out nothing and starts no state, and its Pop ends it; so does one inside a transform that
    /// flattens the plane.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.
    ///
    /// Steps:
    /// - Push the cut-out (10, 10, 0, 20); fill (0, 0, 40, 40); pop. Push the cut-out (10, 10, 20, 0); fill the same; pop. Push the
    ///   scale by 0 and the cut-out (10, 10, 20, 20); pop both. Then push the cut-out (10, 10, 20, 20) of radius 10, fill, and pop.
    ///
    /// Expected:
    /// - The first part writes the two rectangles and no state; the list then has one state, whose one clip cuts out.
    /// </remarks>
    [Fact]
    public void PushClipOut_EmptyOrFlattened_StartsNoState()
    {
        var list = new DisplayList();

        list.PushClipOut(10, 10, 0, 20, new CornerRadii(4));
        list.FillRect(0, 0, 40, 40, Red);
        list.Pop();
        list.PushClipOut(10, 10, 20, 0, default);
        list.FillRect(0, 0, 40, 40, Red);
        list.Pop();
        list.PushTransform(Matrix3x2.CreateScale(0));
        list.PushClipOut(10, 10, 20, 20, default);
        list.Pop();
        list.Pop();
        Assert.Equal([CommandTag.FillRect, CommandTag.FillRect], Tags(list));
        Assert.Equal(0, list.StateCount);

        list.PushClipOut(10, 10, 20, 20, new CornerRadii(10));
        list.FillRect(0, 0, 40, 40, Red);
        list.Pop();
        List<(StateCommand State, ClipCommand[] Clips)> states = States(list);
        Assert.Single(states);
        Assert.True(Assert.Single(states[0].Clips).Outside);
    }

    /// <summary>
    /// A cut-out is written as a clip of the state with its rectangle and radii in physical pixels and a negative scale, the mark of
    /// a clip that cuts out; it narrows neither the state's rectangle nor its bounds.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.25.
    ///
    /// Steps:
    /// - Push the clip (0, 0, 80, 80) with no radius; push the cut-out (16, 8, 32, 24) with radii 4, 8, 12, and 2; fill (0, 0, 100,
    ///   100); pop twice. Read the second state.
    ///
    /// Expected:
    /// - One clip: (20, 10, 40, 30) and radii 5, 10, 15, and 2.5, in physical pixels; scale -1, the span of the identity, negative;
    ///   cutting out. The state's rectangle and bounds are both (0, 0, 100, 100), the first clip's in physical pixels.
    /// </remarks>
    [Fact]
    public void PushClipOut_Written_KeepsTheBoundsAndMarksTheClip()
    {
        var list = new DisplayList();
        list.Reset(1.25f);

        list.PushClip(0, 0, 80, 80, default);
        list.PushClipOut(16, 8, 32, 24, new CornerRadii(4, 8, 12, 2));
        list.FillRect(0, 0, 100, 100, Red);
        list.Pop();
        list.Pop();

        (StateCommand state, ClipCommand[] clips) = States(list)[1];
        ClipCommand clip = Assert.Single(clips);
        Assert.Equal((20f, 10f, 40f, 30f, -1f, true), (clip.X, clip.Y, clip.Width, clip.Height, clip.Scale, clip.Outside));
        Assert.Equal(new CornerRadii(5, 10, 15, 2.5f), clip.Radii);
        Assert.Equal(new Vector4(0, 0, 100, 100), state.ClipRect);
        Assert.Equal(new Vector4(0, 0, 100, 100), state.Bounds);
    }

    /// <summary>
    /// No clip is taken into a cut-out or a cut-out into another clip: a rounded clip around or inside it, a rectangle inside it,
    /// and the same cut-out twice are all kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.
    ///
    /// Steps:
    /// - Case "cut-out in a rounded clip": the clip (0, 0, 100, 100) of radius 10, then the cut-out (20, 20, 40, 40) of radius 5.
    /// - Case "rounded clip in a cut-out": the cut-out (0, 0, 100, 100) of radius 10, then the clip (20, 20, 40, 40) of radius 5.
    /// - Case "rectangle in a cut-out": the cut-out (0, 0, 100, 100) of radius 10, then the clip (20, 20, 40, 40) with no radius.
    /// - Case "the same cut-out twice": the cut-out (20, 20, 40, 40) of radius 20, twice.
    /// - In each, fill a rectangle and pop twice. Read the second state.
    ///
    /// Expected:
    /// - Two clips per pixel in the first, second, and fourth cases, one (the cut-out) in the third, whose rectangle is (20, 20,
    ///   60, 60).
    /// </remarks>
    /// <param name="case">The case.</param>
    /// <param name="count">The clips per pixel of the second state.</param>
    [Theory]
    [InlineData("cut-out in a rounded clip", 2)]
    [InlineData("rounded clip in a cut-out", 2)]
    [InlineData("rectangle in a cut-out", 1)]
    [InlineData("the same cut-out twice", 2)]
    public void PushClipOut_ContainingOrContained_IsNotTakenTogether(string @case, int count)
    {
        var list = new DisplayList();
        switch (@case)
        {
            case "cut-out in a rounded clip":
                list.PushClip(0, 0, 100, 100, new CornerRadii(10));
                list.PushClipOut(20, 20, 40, 40, new CornerRadii(5));
                break;
            case "rounded clip in a cut-out":
                list.PushClipOut(0, 0, 100, 100, new CornerRadii(10));
                list.PushClip(20, 20, 40, 40, new CornerRadii(5));
                break;
            case "rectangle in a cut-out":
                list.PushClipOut(0, 0, 100, 100, new CornerRadii(10));
                list.PushClip(20, 20, 40, 40, default);
                break;
            default:
                list.PushClipOut(20, 20, 40, 40, new CornerRadii(20));
                list.PushClipOut(20, 20, 40, 40, new CornerRadii(20));
                break;
        }

        list.FillRect(0, 0, 200, 200, Red);
        list.Pop();
        list.Pop();

        (StateCommand state, ClipCommand[] clips) = States(list)[1];
        Assert.Equal(count, clips.Length);
        if (count == 1)
        {
            Assert.True(clips[0].Outside);
            Assert.Equal(new Vector4(20, 20, 60, 60), state.ClipRect);
        }
    }

    /// <summary>
    /// A cut-out counts as one of the MaxRoundedClips rounded clips: past them it starts a clip's layer, in which a state applies the
    /// cut-out alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.
    ///
    /// Steps:
    /// - Push MaxRoundedClips rounded clips, none inside another ((k, 0, 100, 100) of radius 30 for each k); push the cut-out (40,
    ///   40, 20, 20) of radius 10; fill a rectangle; pop as many times. Read the commands.
    ///
    /// Expected:
    /// - MaxRoundedClips states, a group (alpha 1, a layer, a clip's), a state with one clip that cuts out, the rectangle, and a Pop
    ///   for each.
    /// </remarks>
    [Fact]
    public void PushClipOut_PastTheLimit_StartsAClipsLayer()
    {
        var list = new DisplayList();
        for (int k = 0; k < DisplayList.MaxRoundedClips; k++)
        {
            list.PushClip(k, 0, 100, 100, new CornerRadii(30));
        }

        list.PushClipOut(40, 40, 20, 20, new CornerRadii(10));
        list.FillRect(0, 0, 10, 10, Red);
        for (int k = 0; k <= DisplayList.MaxRoundedClips; k++)
        {
            list.Pop();
        }

        DisplayListReader reader = list.GetReader();
        var seen = new List<string>();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.PushState:
                    _ = reader.ReadState(out ReadOnlySpan<ClipCommand> clips);
                    seen.Add($"state {clips.Length} {clips[^1].Outside}");
                    break;
                case CommandTag.PushOpacity:
                    GroupCommand group = reader.ReadGroup();
                    seen.Add($"group {group.Alpha} {group.Layer} {group.Clip}");
                    break;
                default:
                    Skip(ref reader, tag);
                    seen.Add(tag.ToString());
                    break;
            }
        }

        string[] expected =
        [
            .. Enumerable.Range(1, DisplayList.MaxRoundedClips).Select(n => $"state {n} False"),
            "group 1 True True",
            "state 1 True",
            nameof(CommandTag.FillRect),
            .. Enumerable.Repeat(nameof(CommandTag.Pop), DisplayList.MaxRoundedClips + 2),
        ];
        Assert.Equal(expected, seen);
    }

    /// <summary>
    /// A cut-out with edges or a size that are not numbers, or a negative size or radius, is refused, as a clip is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list.
    ///
    /// Steps:
    /// - Push a cut-out with x NaN, y infinite, width -1, height NaN, a radius -1, and a radius NaN.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for each, naming the argument that is bad (x, y, width, height, radii); the list has no
    ///   command, and a Pop throws InvalidOperationException, as nothing was pushed.
    /// </remarks>
    [Fact]
    public void PushClipOut_BadValues_AreRefused()
    {
        var list = new DisplayList();

        Assert.Equal("x", Refused(() => list.PushClipOut(float.NaN, 0, 10, 10, default)));
        Assert.Equal("y", Refused(() => list.PushClipOut(0, float.PositiveInfinity, 10, 10, default)));
        Assert.Equal("width", Refused(() => list.PushClipOut(0, 0, -1, 10, default)));
        Assert.Equal("height", Refused(() => list.PushClipOut(0, 0, 10, float.NaN, default)));
        Assert.Equal("radii", Refused(() => list.PushClipOut(0, 0, 10, 10, new CornerRadii(-1, 0, 0, 0))));
        Assert.Equal("radii", Refused(() => list.PushClipOut(0, 0, 10, 10, new CornerRadii(0, 0, float.NaN, 0))));
        Assert.Equal(0, list.CommandCount);
        Assert.Throws<InvalidOperationException>(list.Pop);
    }

    /// <summary>
    /// A point hits a region in a turned cut-out inside a rounded clip only outside the cut-out and inside the clip, by the
    /// circle's equation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1. A rotation by 30 degrees about (60, 60); in it, the clip (0, 0, 120, 120) of radius 40 and the
    ///   cut-out (30, 30, 60, 60) of radius 30, a circle; the region (0, 0, 200, 200) of a node inside both.
    ///
    /// Steps:
    /// - Test points 0.47 pixels apart over (−20, −20) to (140, 140), each turned back by the rotation.
    ///
    /// Expected:
    /// - A point hits where it is inside the clip and outside the circle, by the circle's equation; points within 0.01 of an edge
    ///   are skipped. Hits, misses inside the circle, and misses outside the clip occur.
    /// </remarks>
    [Fact]
    public void HitTest_InATurnedCutOut_MissesInsideTheCut()
    {
        var list = new DisplayList();
        Matrix3x2 turn = Matrix3x2.CreateRotation(MathF.PI / 6, new Vector2(60, 60));
        list.PushTransform(turn);
        list.PushClip(0, 0, 120, 120, new CornerRadii(40));
        list.PushClipOut(30, 30, 60, 60, new CornerRadii(30));
        list.HitRegion(First, 0, 0, 200, 200, default);
        list.Pop();
        list.Pop();
        list.Pop();

        Assert.True(Matrix3x2.Invert(turn, out Matrix3x2 back));
        int hits = 0;
        int cut = 0;
        int outside = 0;
        for (float y = -20; y <= 140; y += 0.47f)
        {
            for (float x = -20; x <= 140; x += 0.47f)
            {
                Vector2 local = Vector2.Transform(new Vector2(x, y), back);
                float circle = Vector2.Distance(local, new Vector2(60, 60)) - 30;
                float? clip = RoundedMargin(local, new Vector4(0, 0, 120, 120), 40);
                if (MathF.Abs(circle) < 0.01f || (clip is { } m && MathF.Abs(m) < 0.01f))
                {
                    continue;
                }

                bool inside = clip is < 0 && circle > 0;
                Assert.Equal(inside ? First : default, list.HitTestAt(new Vector2(x, y)));
                hits += inside ? 1 : 0;
                cut += circle < 0 ? 1 : 0;
                outside += clip is < 0 ? 0 : 1;
            }
        }

        Assert.True(hits > 0 && cut > 0 && outside > 0, $"{hits} hits, {cut} in the cut, {outside} outside the clip");
    }

    /// <summary>
    /// Past the limit of rounded clips, a region in the cut-out's layer misses inside the cut-out and outside the clips around the
    /// layer, which the layer's composite applies.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1 with the clips (0, 0, 100, 100) and (20, 0, 100, 100) of radius 40, the cut-out (40, 30, 40, 40)
    ///   of radius 20 inside them, and the region (0, 0, 200, 200) of a node inside all three.
    ///
    /// Steps:
    /// - Test points 0.61 pixels apart over (−10, −10) to (130, 130).
    ///
    /// Expected:
    /// - The list has one clip's layer. A point hits where it is inside both clips and outside the circle; points within 0.01 of an
    ///   edge are skipped.
    /// </remarks>
    [Fact]
    public void HitTest_InACutOutsLayer_TakesTheClipsAroundTheLayer()
    {
        var list = new DisplayList();
        Vector4[] clips = [new(0, 0, 100, 100), new(20, 0, 100, 100)];
        foreach (Vector4 clip in clips)
        {
            list.PushClip(clip.X, clip.Y, clip.Z, clip.W, new CornerRadii(40));
        }

        list.PushClipOut(40, 30, 40, 40, new CornerRadii(20));
        list.HitRegion(First, 0, 0, 200, 200, default);
        for (int k = 0; k < 3; k++)
        {
            list.Pop();
        }

        Assert.Equal(1, list.GroupCount);
        for (float y = -10; y <= 130; y += 0.61f)
        {
            for (float x = -10; x <= 130; x += 0.61f)
            {
                var p = new Vector2(x, y);
                float circle = Vector2.Distance(p, new Vector2(60, 50)) - 20;
                float?[] margins = [RoundedMargin(p, clips[0], 40), RoundedMargin(p, clips[1], 40)];
                if (MathF.Abs(circle) < 0.01f || margins.Any(m => m is { } v && MathF.Abs(v) < 0.01f))
                {
                    continue;
                }

                bool inside = circle > 0 && margins.All(m => m is < 0);
                Assert.Equal(inside ? First : default, list.HitTestAt(p));
            }
        }
    }

    /// <summary>
    /// <c>ClipOut</c> on a node cuts its shadow, background, and subtree, drawn and hit: the draw stage pushes the cut-out, inside the
    /// node's transform and around its opacity, before the shadow and pops it after the subtree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 at scale 1 whose root holds a box of 60 x 40 at (0, 0) with a shadow, a red background, and a block of
    ///   the pointer; its child is a box of the same size with a blue background and a block.
    ///
    /// Steps:
    /// - Call <c>ClipOut(20, 10, 20, 20)</c> of radius 10 on the box; read the frame's commands; test the pixels (30, 20), the cut's
    ///   middle, (21, 11), in the corner of the cut's square outside the circle, and (5, 5). Then give the box a rotation and an
    ///   opacity of 0.5, run the frame, and read the commands.
    ///
    /// Expected:
    /// - A state whose one clip cuts out (20, 10, 20, 20), the shadow, the two backgrounds, and a Pop last. (30, 20) hits nothing;
    ///   (21, 11) and (5, 5) hit the child. Then: the transform's state, the cut-out's state, the group, the commands, and three
    ///   Pops.
    /// </remarks>
    [Fact]
    public void ClipOut_OnANode_CutsItAndItsSubtreeDrawnAndHit() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            Element child = default;
            scene.Mount(() =>
                box = Box(child = Box().Width(60).Height(40).Background(new Paint(Blue)).BlocksPointer())
                    .Width(60)
                    .Height(40)
                    .Shadow(new BoxShadow(Red, new Vector2(0, 2), 4))
                    .Background(new Paint(Red))
                    .BlocksPointer()
                    .ClipOut(20, 10, 20, 20, new CornerRadii(10))
            );

            DisplayList list = scene.Frames.List;
            List<string> tags = Commands(list);
            (StateCommand _, ClipCommand[] clips) = States(list)[0];
            NodeHandle middle = list.HitTest(30, 20);
            NodeHandle corner = list.HitTest(21, 11);
            NodeHandle away = list.HitTest(5, 5);

            Assert.Equal(["state", nameof(CommandTag.Shadow), nameof(CommandTag.FillRect), nameof(CommandTag.FillRect), "Pop"], tags);
            ClipCommand clip = Assert.Single(clips);
            Assert.Equal((20f, 10f, 20f, 20f, true), (clip.X, clip.Y, clip.Width, clip.Height, clip.Outside));
            Assert.Equal((default, child.Node, child.Node), (middle, corner, away));

            box.Transform(Matrix3x2.CreateRotation(0.3f)).Opacity(0.5f);
            scene.Scheduler.Run();
            Assert.Equal(
                ["state", "state", "group", nameof(CommandTag.Shadow), nameof(CommandTag.FillRect), nameof(CommandTag.FillRect), "Pop", "Pop", "Pop"],
                Commands(scene.Frames.List)
            );
            scene.Dispose();
        });

    /// <summary>
    /// The cut-out of a node cuts its hits at an opacity of 0, where nothing is drawn, and turns and moves with the node's transform.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 at scale 1 whose root holds a box of 60 x 40 at (0, 0) with a block of the pointer and
    ///   <c>ClipOut(20, 10, 20, 20)</c> of radius 10; its child is a box of the same size with a background and a block.
    ///
    /// Steps:
    /// - Give the box an opacity of 0, run the frame, and test (30, 20), the cut's middle, and (5, 5).
    /// - Give it an opacity of 1 and the transform of a quarter turn then a move of (100, 0), about the box's center (30, 20); run
    ///   the frame, and test (130, 20), where the cut's middle goes; (130, 45), where (55, 20) goes; (30, 20); and (55, 20).
    ///
    /// Expected:
    /// - At an opacity of 0: (30, 20) hits nothing, and (5, 5) hits the child.
    /// - Turned and moved: (130, 20) hits nothing, (130, 45) hits the child, and (30, 20) and (55, 20), where the box no longer is,
    ///   hit nothing.
    /// </remarks>
    [Fact]
    public void ClipOut_AtOpacityZeroOrTransformed_CutsTheHits() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            Element child = default;
            scene.Mount(() =>
                box = Box(child = Box().Width(60).Height(40).Background(new Paint(Blue)).BlocksPointer())
                    .Width(60)
                    .Height(40)
                    .BlocksPointer()
                    .ClipOut(20, 10, 20, 20, new CornerRadii(10))
            );

            box.Opacity(0);
            scene.Scheduler.Run();
            DisplayList list = scene.Frames.List;
            Assert.Equal((default, child.Node), (list.HitTest(30, 20), list.HitTest(5, 5)));

            box.Opacity(1).Transform(Matrix3x2.CreateRotation(MathF.PI / 2) * Matrix3x2.CreateTranslation(100, 0));
            scene.Scheduler.Run();
            list = scene.Frames.List;
            Assert.Equal(
                (default, child.Node, default, default),
                (list.HitTest(130, 20), list.HitTest(130, 45), list.HitTest(30, 20), list.HitTest(55, 20))
            );
            scene.Dispose();
        });

    /// <summary>
    /// A cut-out of nothing on a node with no look gives the node no look and marks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a box of 40 x 40 with no look, laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Call <c>ClipOut(5, 5, 0, 10)</c> of radius 5; read the box's look and marks.
    ///
    /// Expected:
    /// - The box has no look and no mark.
    /// </remarks>
    [Fact]
    public void ClipOut_EmptyOnANodeWithNoLook_MakesNoLook() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Box().Width(40).Height(40));

            box.ClipOut(5, 5, 0, 10, new CornerRadii(5));
            ref UiNode node = ref scene.Tree.Nodes.GetRef(box.Node);
            Assert.Null(node.Visual);
            Assert.Equal(DirtyFlags.None, node.Dirty.SelfDirty);
            scene.Dispose();
        });

    /// <summary>
    /// <c>ClipOut</c> marks the node to be drawn and hit tested again with no layout; the same value again changes nothing, another
    /// replaces it, and a width of 0 takes it away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a box of 40 x 40 with a background, laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Call <c>ClipOut(5, 5, 10, 10)</c> of radius 5; read the box's marks, the layout roots, the paint updates, and whether a
    ///   frame is asked for; run it. Call it again with the same values and read the marks. Call <c>ClipOut(20, 20, 10, 10)</c>,
    ///   run the frame, and read the cut-out's clip. Call <c>ClipOut(20, 20, 0, 10)</c>, run the frame, and read the box's look and
    ///   the states.
    ///
    /// Expected:
    /// - The first call returns the box and marks it for paint and the hit test, with no layout root queued; the box is in the paint
    ///   updates and a frame is asked for. The same values mark nothing and ask for no frame. The third call's clip is at (20, 20);
    ///   the width of 0 leaves the box no cut-out and the frame no state.
    /// </remarks>
    [Fact]
    public void ClipOut_Change_MarksPaintAndHitTestAndReplaces() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Box().Width(40).Height(40).Background(new Paint(Red)));
            scene.Scheduler.Run();
            Assert.False(scene.Scheduler.Pending);

            Element same = box.ClipOut(5, 5, 10, 10, new CornerRadii(5));
            ref UiNode node = ref scene.Tree.Nodes.GetRef(box.Node);
            (DirtyFlags Self, DirtyFlags Subtree) marks = (node.Dirty.SelfDirty, node.Dirty.SubtreeDirty);
            bool queuedLayout = scene.Tree.MainWindow.LayoutRoots.Count > 0;
            bool inPaintUpdates = scene.Tree.MainWindow.PaintUpdates.Contains(box.Node);
            bool askedFor = scene.Scheduler.Pending;
            scene.Scheduler.Run();
            _ = box.ClipOut(5, 5, 10, 10, new CornerRadii(5));
            DirtyFlags again = scene.Tree.Nodes.GetRef(box.Node).Dirty.SelfDirty;
            bool askedAgain = scene.Scheduler.Pending;
            _ = box.ClipOut(20, 20, 10, 10, new CornerRadii(5));
            scene.Scheduler.Run();
            ClipCommand moved = Assert.Single(States(scene.Frames.List)[0].Clips);
            _ = box.ClipOut(20, 20, 0, 10, new CornerRadii(5));
            scene.Scheduler.Run();

            Assert.Equal(box, same);
            Assert.Equal(DirtyFlags.Paint | DirtyFlags.HitTest, marks.Self);
            Assert.Equal(DirtyFlags.None, marks.Subtree & DirtyFlags.Layout);
            Assert.False(queuedLayout);
            Assert.True(inPaintUpdates);
            Assert.True(askedFor);
            Assert.Equal(DirtyFlags.None, again);
            Assert.False(askedAgain);
            Assert.Equal((20f, 20f), (moved.X, moved.Y));
            Assert.Null(scene.Tree.Nodes.GetRef(box.Node).Visual!.ClipOut);
            Assert.Equal(0, scene.Frames.List.StateCount);
            scene.Dispose();
        });

    /// <summary>
    /// <c>ClipOut</c> refuses an edge that is not a finite number and a size or a radius that is negative or not a finite number, and
    /// writes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box mounted on the UI thread with no cut-out.
    ///
    /// Steps:
    /// - Call <c>ClipOut</c> with x NaN, y infinite, width -1, height NaN, a radius -2, and a radius infinite.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/> naming x, y, width, height, radii, and radii; the box has no cut-out.
    /// </remarks>
    [Fact]
    public void ClipOut_BadValues_ThrowAndWriteNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Box().Width(40).Height(40).Background(new Paint(Red)));

            Assert.Equal("x", Refused(() => box.ClipOut(float.NaN, 0, 10, 10, default)));
            Assert.Equal("y", Refused(() => box.ClipOut(0, float.NegativeInfinity, 10, 10, default)));
            Assert.Equal("width", Refused(() => box.ClipOut(0, 0, -1, 10, default)));
            Assert.Equal("height", Refused(() => box.ClipOut(0, 0, 10, float.NaN, default)));
            Assert.Equal("radii", Refused(() => box.ClipOut(0, 0, 10, 10, new CornerRadii(0, -2, 0, 0))));
            Assert.Equal("radii", Refused(() => box.ClipOut(0, 0, 10, 10, new CornerRadii(0, 0, 0, float.PositiveInfinity))));
            Assert.Null(scene.Tree.Nodes.GetRef(box.Node).Visual!.ClipOut);
            scene.Dispose();
        });

    /// <summary>
    /// <c>ClipOut</c> throws on a thread that is not the UI thread before it reads its values, and writes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box made and mounted on the UI thread; the test's own thread is another.
    ///
    /// Steps:
    /// - On the test's thread, call <c>ClipOut</c> with good values and with x NaN; then read the box's look on the UI thread.
    ///
    /// Expected:
    /// - Both calls throw <see cref="InvalidOperationException"/>, the bad value too, as the thread is checked first; the box has no
    ///   cut-out.
    /// </remarks>
    [Fact]
    public void ClipOut_OffTheUiThread_Throws()
    {
        Scene? scene = null;
        Element box = default;
        ui.Invoke(() =>
        {
            scene = new Scene();
            scene.Mount(() => box = Box().Width(40).Height(40).Background(new Paint(Red)));
        });

        Assert.Throws<InvalidOperationException>(() => box.ClipOut(5, 5, 10, 10, new CornerRadii(5)));
        Assert.Throws<InvalidOperationException>(() => box.ClipOut(float.NaN, 5, 10, 10, new CornerRadii(5)));

        ui.Invoke(() =>
        {
            Assert.Null(scene!.Tree.Nodes.GetRef(box.Node).Visual!.ClipOut);
            scene!.Dispose();
        });
    }

    /// <summary>
    /// The frames of a node with a cut-out, a transform, and an opacity, drawn again for a change of its background, allocate
    /// nothing once their arrays have grown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of 20 boxes of 40 x 40, each with a cut-out circle of radius 6 at (28, 28), a rotation, an opacity of 0.8, a block
    ///   of the pointer, and a child; warmed up with the same iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the first box's background to red or blue,
    ///   run the frame, and hit test a pixel.
    ///
    /// Expected:
    /// - 0 bytes in every window; each iteration presents a frame.
    /// </remarks>
    [Fact]
    public void SteadyState_FramesWithCutOuts_AllocateNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var boxes = new Element[20];
            scene.Mount(() =>
            {
                for (int i = 0; i < boxes.Length; i++)
                {
                    boxes[i] = Box(Box().Width(20).Height(20).Background(new Paint(Blue)))
                        .Width(40)
                        .Height(40)
                        .Background(new Paint(Red))
                        .Transform(Matrix3x2.CreateRotation(0.1f))
                        .Opacity(0.8f)
                        .BlocksPointer()
                        .ClipOut(28, 28, 12, 12, new CornerRadii(6));
                }

                return Row(boxes);
            });
            Paint red = new(Red);
            Paint blue = new(Blue);
            NodeHandle hit = default;

            void Iteration(int index)
            {
                scene.Tree.SetBackground(boxes[0].Node, (index & 1) == 0 ? red : blue);
                scene.Scheduler.Run();
                hit = scene.Frames.List.HitTest(10, 10);
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration(i);
            }

            int before = scene.Target.Presents;
            int runs = PerformanceAssert.DoesNotAllocate(1_000, Iteration);
            Assert.Equal(before + runs, scene.Target.Presents);
            Assert.False(hit.IsNone);
            scene.Dispose();
        });

    // How far a point is inside (negative) or outside (positive) a rounded rectangle (x, y, width, height) with one radius, by the
    // circle's equation in the corners' squares and the distance to the edges elsewhere. Independent of the renderer's formula.
    private static float? RoundedMargin(Vector2 p, Vector4 rect, float radius)
    {
        float left = rect.X;
        float top = rect.Y;
        float right = rect.X + rect.Z;
        float bottom = rect.Y + rect.W;
        float cx = Math.Clamp(p.X, left + radius, right - radius);
        float cy = Math.Clamp(p.Y, top + radius, bottom - radius);
        bool inCorner = p.X != cx && p.Y != cy;
        if (inCorner)
        {
            return Vector2.Distance(p, new Vector2(cx, cy)) - radius;
        }

        return MathF.Max(MathF.Max(left - p.X, p.X - right), MathF.Max(top - p.Y, p.Y - bottom));
    }

    private static string? Refused(Action write) => Assert.Throws<ArgumentOutOfRangeException>(write).ParamName;

    private static List<(StateCommand State, ClipCommand[] Clips)> States(DisplayList list)
    {
        var states = new List<(StateCommand, ClipCommand[])>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.PushState)
            {
                StateCommand state = reader.ReadState(out ReadOnlySpan<ClipCommand> clips);
                states.Add((state, clips.ToArray()));
            }
            else
            {
                Skip(ref reader, tag);
            }
        }

        return states;
    }

    private static List<CommandTag> Tags(DisplayList list)
    {
        var tags = new List<CommandTag>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            tags.Add(tag);
            Skip(ref reader, tag);
        }

        return tags;
    }

    // The commands' tags, with "state", "group", and "Pop" for the scopes.
    private static List<string> Commands(DisplayList list)
    {
        var commands = new List<string>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            commands.Add(
                tag switch
                {
                    CommandTag.PushState => "state",
                    CommandTag.PushOpacity => "group",
                    CommandTag.Pop => "Pop",
                    _ => tag.ToString(),
                }
            );
            Skip(ref reader, tag);
        }

        return commands;
    }

    private static void Skip(ref DisplayListReader reader, CommandTag tag)
    {
        switch (tag)
        {
            case CommandTag.FillRect:
                _ = reader.ReadFillRect();
                break;
            case CommandTag.Shape:
                _ = reader.ReadShape();
                break;
            case CommandTag.Shadow:
                _ = reader.ReadShadow();
                break;
            case CommandTag.PushState:
                _ = reader.ReadState(out _);
                break;
            case CommandTag.PushOpacity:
                _ = reader.ReadGroup();
                break;
            case CommandTag.Pop:
                reader.ReadPop();
                break;
            default:
                throw new InvalidOperationException($"No reader for {tag}.");
        }
    }

    // A window of 200 x 100 logical pixels at scale 1 with no text: its tree and frames, and the root scope of what it mounted.
    private sealed class Scene
    {
        public Scene()
        {
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Atlas = new GlyphAtlas(new NoGlyphs());
            Frames = new WindowFrames(Tree, Root, Target, Atlas, Scheduler, Color.FromRgb(0x808080));
        }

        public UiTree Tree { get; }

        public NodeHandle Root { get; }

        public GlyphAtlas Atlas { get; }

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        public ScopeHandle RootScope { get; private set; }

        // Runs the root function as the window's host does, puts its element in the root, and draws the first frame.
        public void Mount(Func<Element> root)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                RootScope = Scope.Create(() => Tree.AppendChild(Root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            Frames.Resize(new Size(200, 100), 1);
        }

        public void Dispose()
        {
            if (Scope.IsAlive(RootScope))
            {
                Scope.Dispose(RootScope);
            }

            Atlas.Dispose();
        }
    }
}
