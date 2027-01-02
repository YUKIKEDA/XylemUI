using System.Numerics;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// An element cut to a path (roadmap row R5, design §5.0, "An element's clip to a path"), in a headless app on WARP with no window: what is
// cut, the node's own focus ring, and what the parts outside the shape leave to the node behind.
public sealed class HeadlessClipTests
{
    private const int Width = 200;
    private const int Height = 160;

    private static readonly Color White = Color.FromRgb(0xFFFFFF);
    private static readonly Color Red = Color.FromRgb(0xCC3333);
    private static readonly Color Blue = Color.FromRgb(0x3366CC);

    // A triangle in a box of 100 by 80: the half of it left of the line from its top right to its bottom left.
    private static readonly PathGeometry Half = new PathBuilder().MoveTo(0, 0).LineTo(100, 0).LineTo(0, 80).Close().Build();

    /// <summary>
    /// The clip of a node cuts each part of its own look and of its subtree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A white headless app of 200 x 160 on WARP with a box of 100 x 80 at (40, 30), cut to the half left of its diagonal. The box has
    ///   the case's part, large enough to go past the diagonal.
    ///
    /// Steps:
    /// - Read every pixel; take the clip away and read them again.
    ///
    /// Expected:
    /// - With the clip, each pixel more than 1 from the half is white, and one inside it is not; but for the shadow, which is drawn around
    ///   the box alone, and so is cut whole. Without the clip, one outside is not white.
    /// </remarks>
    /// <param name="part">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("background")]
    [InlineData("border")]
    [InlineData("shadow")]
    [InlineData("draw")]
    [InlineData("text")]
    [InlineData("child")]
    [InlineData("the ring of a child")]
    public async Task Clip_EachPart_IsCut(string part)
    {
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var paint = new Paint(Red);
                Element inside = Box().Width(100).Height(80).Focusable().FocusVisible(new PaintStyle { InnerRing = new InnerRing(Red, 6) });
                box = part switch
                {
                    "background" => Box().Background(paint),
                    "border" => Box().Border(8, paint),
                    "shadow" => Box().Shadow(new BoxShadow(Red, new Vector2(-6, -6), 8)),
                    "draw" => Box().Draw((context, bounds) => context.FillRect(bounds.X - 10, bounds.Y - 10, 130, 110, Red)),
                    "text" => Box(Column(Elements.Text("MMMMMMMM"), Elements.Text("MMMMMMMM"), Elements.Text("MMMMMMMM"), Elements.Text("MMMMMMMM"))),
                    "child" => Box(Box().Width(120).Height(100).Background(paint)),
                    _ => Box(inside),
                };
                return Box(box.Width(100).Height(80).Absolute(40, 30).Clip(Half)).Width(Width).Height(Height).Background(new Paint(White));
            },
            Options()
        );
        if (part == "the ring of a child")
        {
            app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
        }

        Color[] cut = app.Capture(out int width, out int height);
        (bool inside1, bool outside1) = Marked(cut, width, height);
        _ = box.Clip(null);
        _ = app.PumpAndSettle();
        (_, bool outside2) = Marked(app.Capture(out _, out _), width, height);

        Assert.Equal((part != "shadow", false, true), (inside1, outside1, outside2));
    }

    /// <summary>
    /// A node's own focus ring is seen whole over its clip and its children; the clips around the node, and its own cut-out, cut it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A white headless app of 200 x 160 on WARP with a red box of 100 x 80 at (40, 30), cut to the half left of its diagonal, with a
    ///   blue ring 4 wide in keyboard focus. The case adds a clip of the parent to the same half, the parent's overflow at half the
    ///   box's width, a cut-out of the parent, or a cut-out of the box, each of the box's lower right.
    ///
    /// Steps:
    /// - Press Tab. Read the pixels in the middle of the ring's top, its left, and its right side.
    ///
    /// Expected:
    /// - The top left is blue in each case. The right side is blue with nothing around, and white in the other cases.
    /// </remarks>
    /// <param name="around">What else cuts.</param>
    /// <param name="shows">Whether the ring's right side shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("nothing", true)]
    [InlineData("the parent's clip", false)]
    [InlineData("the parent's overflow", false)]
    [InlineData("the parent's cut-out", false)]
    [InlineData("the node's cut-out", false)]
    public async Task Clip_OwnFocusRing_IsCutOnlyByWhatIsAround(string around, bool shows)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element box = Box(Box().Width(100).Height(80).Background(new Paint(Red)))
                    .Width(100)
                    .Height(80)
                    .Focusable()
                    .FocusVisible(new PaintStyle { InnerRing = new InnerRing(Blue, 4) })
                    .Clip(Half);
                Element parent = Box(box).Width(100).Height(80).Absolute(40, 30);
                switch (around)
                {
                    case "the parent's clip":
                        _ = parent.Clip(Half);
                        break;
                    case "the parent's overflow":
                        _ = parent.Width(50).Overflow(Overflow.Clip, Overflow.Clip);
                        _ = box.FlexShrink(0);
                        break;
                    case "the parent's cut-out":
                        _ = parent.ClipOut(60, 30, 40, 50, default);
                        break;
                    case "the node's cut-out":
                        _ = box.ClipOut(60, 30, 40, 50, default);
                        break;
                }

                return Box(parent).Width(Width).Height(Height).Background(new Paint(White));
            },
            Options()
        );

        app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        Color[] pixels = app.Capture(out int width, out _);

        Assert.Equal((Blue, Blue), (pixels[(32 * width) + 50], pixels[(60 * width) + 42]));
        Assert.Equal(shows ? Blue : White, pixels[(70 * width) + 138]);
    }

    /// <summary>
    /// What is pressed, hovered, wheeled, or dropped outside the shape goes to the node behind, also on the node's ring, and so does the
    /// cursor; inside it, they are the node's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 200 x 160 with a node over all of it and a focusable box of 100 x 80 at (40, 30) in front, cut to the half left
    ///   of its diagonal, with a ring 4 wide. Both write down the presses, the moves, the wheel, and the drops they take, and each has a
    ///   cursor of its own. A source of drags of 20 x 20 is at (0, 140), in front of both.
    ///
    /// Steps:
    /// - Press Tab. At (60, 50), in the shape, then at (138, 70), on the ring and outside the shape: move there, turn the wheel, read the
    ///   cursor, and click; then drag from the source and drop there.
    ///
    /// Expected:
    /// - The box alone takes all of the first point, with its cursor, and the node behind alone all of the second, with its own.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Clip_OutsideTheShape_TheNodeBehindTakesThePointer()
    {
        var taken = new List<string>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                Element behind = Taking(Box().Width(Width).Height(Height).Absolute(0, 0), "behind").Cursor(CursorKind.Crosshair);
                Element box = Taking(Box().Width(100).Height(80).Absolute(40, 30), "box")
                    .Cursor(CursorKind.Hand)
                    .Focusable()
                    .FocusVisible(new PaintStyle { InnerRing = new InnerRing(Blue, 4) })
                    .Clip(Half);
                Element source = Box().Width(20).Height(20).Absolute(0, 140).DragSource(static () => "value");
                return Row(behind, box, source).Width(Width).Height(Height);
            },
            Options()
        );

        app.Keyboard.Press(Key.Tab);
        (string[] inside, CursorKind insideCursor) = TakenAt(60, 50);
        (string[] outside, CursorKind outsideCursor) = TakenAt(138, 70);

        Assert.Equal(["box Move", "box Wheel", "box Down", "box Drop"], inside);
        Assert.Equal(["behind Move", "behind Wheel", "behind Down", "behind Drop"], outside);
        Assert.Equal((CursorKind.Hand, CursorKind.Crosshair), (insideCursor, outsideCursor));

        (string[] Taken, CursorKind Cursor) TakenAt(int x, int y)
        {
            taken.Clear();
            app.Pointer.Move(x, y);
            app.Pointer.Wheel(new Vector2(0, 100));
            CursorKind cursor = app.Cursor;
            app.Pointer.Click(x, y);
            _ = app.PumpAndSettle();
            string[] first = [.. taken.Distinct()];

            // The moves on the way to the drop are the drag's.
            app.Pointer.Move(10, 150);
            app.Pointer.Down();
            app.Pointer.Move(30, 150);
            app.Pointer.Move(x, y);
            taken.Clear();
            app.Pointer.Up();
            _ = app.PumpAndSettle();
            return ([.. first, .. taken.Where(static entry => entry.EndsWith("Drop", StringComparison.Ordinal))], cursor);
        }

        Element Taking(Element element, string name) =>
            element
                .On(PointerEventKind.Move, EventPhase.Bubble, (in PointerEvent _) => taken.Add(name + " Move"))
                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => taken.Add(name + " Down"))
                .On(PointerEventKind.Wheel, EventPhase.Bubble, (in PointerEvent _) => taken.Add(name + " Wheel"))
                .DropTarget(new DropTargetOptions<string> { Drop = (in DragEvent<string> _) => taken.Add(name + " Drop") });
    }

    /// <summary>
    /// The shape stays where it is while what is in it scrolls, a popup opened from the node is not cut, and assistive technology is given
    /// the node's own rectangle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A white headless app of 200 x 160 on WARP with a scroll view of 100 x 80 at (40, 30), cut to the half left of its diagonal, whose
    ///   content is red and 400 high, and a closed popup of 60 x 20, blue, below it.
    ///
    /// Steps:
    /// - Read the pixels; scroll by 33 and read them again. Read the rectangle of the scroll view for assistive technology, take the clip
    ///   away, and read it again. With the clip back, open the popup.
    ///
    /// Expected:
    /// - The pixels are the same after the scroll. The two rectangles are the same, 100 by 80. The popup has 60 by 20 blue pixels.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Clip_ScrolledContentPopupAndBounds_AreNotTheShapes()
    {
        var state = new ScrollState();
        Element box = default;
        Signal<bool> open = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                open = Signal.Create(false);
                box = ScrollView(Box().Width(100).Height(400).FlexShrink(0).Background(new Paint(Red)), state)
                    .Width(100)
                    .Height(80)
                    .Absolute(40, 30)
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group })
                    .Clip(Half)
                    .Popup(open, () => Box().Width(60).Height(20).Background(new Paint(Blue)));
                return Box(box).Width(Width).Height(Height).Background(new Paint(White));
            },
            Options()
        );

        Color[] before = app.Capture(out _, out _);
        state.ScrollTo(new Vector2(0, 33));
        _ = app.PumpAndSettle();
        Color[] after = app.Capture(out _, out _);
        Rect cut = app.AccessibilityOf(box).Bounds;
        _ = box.Clip(null);
        _ = app.PumpAndSettle();
        Rect whole = app.AccessibilityOf(box).Bounds;
        _ = box.Clip(Half);
        open.Set(true);
        _ = app.PumpAndSettle();
        Color[] opened = app.Capture(out _, out _);

        Assert.Equal(33, state.Offset.Get().Y);
        Assert.Equal(before, after);
        Assert.Equal((whole, 100f, 80f), (cut, cut.Width, cut.Height));
        Assert.Equal(60 * 20, opened.Count(pixel => pixel == Blue));
    }

    // Whether a pixel in the half of the box is not white, and whether one more than 1 from the half is not.
    private static (bool Inside, bool Outside) Marked(Color[] pixels, int width, int height)
    {
        bool inside = false;
        bool outside = false;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (pixels[(y * width) + x] == White)
                {
                    continue;
                }

                // How far the pixel's center is past the diagonal, and past the box.
                var p = new Vector2(x + 0.5f - 40, y + 0.5f - 30);
                float past = ((p.X * 80) + (p.Y * 100) - 8_000) / MathF.Sqrt((80 * 80) + (100 * 100));
                bool isOut = past > 1 || p.X < 0 || p.Y < 0;
                outside |= isOut;
                inside |= !isOut;
            }
        }

        return (inside, outside);
    }

    private static HeadlessOptions Options() =>
        new()
        {
            Width = Width,
            Height = Height,
            Renderer = () => new WarpRenderer(),
        };
}
