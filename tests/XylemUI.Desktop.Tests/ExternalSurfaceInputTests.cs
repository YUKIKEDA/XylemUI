using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The input of an app's surface (design §5.0.5, "入力"): the surface is an ordinary node, so its events come with positions in the
// surface's box, and what lies over it is hit first.
public sealed class ExternalSurfaceInputTests
{
    private static readonly ExternalSurfaceOptions Interactive = new() { Interactive = true, Label = "Plot" };

    /// <summary>
    /// The events' positions are in the surface's box, in logical pixels, so that the app finds the pixel of its picture with the
    /// surface's scale, and a drag goes on outside the box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app at 150 % whose root has a padding of 20 and shows a surface of 100 x 60.
    ///
    /// Steps:
    /// - Press at the physical point (45, 60), move to (15, 200), which is outside the box, release there, and move back.
    ///
    /// Expected:
    /// - The surface's size is 150 x 90 at 1.5. The press is at (10, 20) in the box; the move and the release come to the surface
    ///   too, at (-10, 113.3). The scale times the position is the pixel of the picture.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task APress_IsInTheBox_AndADragGoesOnOutsideIt()
    {
        ExternalSurface surface = null!;
        List<(PointerEventKind Kind, Vector2 At)> seen = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                surface = Surface();
                Element view = ExternalSurfaceView(surface, Interactive).Width(100).Height(60);
                foreach (PointerEventKind kind in new[] { PointerEventKind.Down, PointerEventKind.Move, PointerEventKind.Up })
                {
                    _ = view.On(kind, EventPhase.Bubble, (in PointerEvent e) => seen.Add((e.Kind, e.LocalPosition)));
                }

                return Column(view).Padding(20);
            },
            new HeadlessOptions
            {
                Width = 200,
                Height = 200,
                Scale = 1.5f,
            }
        );
        Assert.Equal(new ExternalSurfaceSize(150, 90, 1.5f), surface.SizeNow);

        app.Pointer.Move(45, 60);
        seen.Clear();
        app.Pointer.Down();
        app.Pointer.Move(15, 200);
        app.Pointer.Up();
        app.Pointer.Move(16, 200);

        Assert.Equal([PointerEventKind.Down, PointerEventKind.Move, PointerEventKind.Up], seen.Select(static one => one.Kind));
        Vector2[] expected = [new(10, 20), new(-10, (200 / 1.5f) - 20), new(-10, (200 / 1.5f) - 20)];
        Assert.All(expected.Zip(seen), static pair => Assert.Equal(0, Vector2.Distance(pair.First, pair.Second.At), 0.001f));
    }

    /// <summary>
    /// An element over the surface is hit first, and the surface gets nothing of a press on it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A surface of 100 x 60, and a box of 20 x 20 over its top left corner that counts clicks.
    ///
    /// Steps:
    /// - Click in the box, then beside it.
    ///
    /// Expected:
    /// - The first click is the box's alone, the second the surface's alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnElementOverIt_IsHitFirst()
    {
        int over = 0;
        int under = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                    ExternalSurfaceView(Surface(), Interactive).Width(100).Height(60).OnClick(() => under++),
                    Box().Width(20).Height(20).Absolute(left: 0, top: 0).OnClick(() => over++)
                )
                .Width(100)
                .Height(60)
        );

        app.Pointer.Click(10, 10);
        Assert.Equal((1, 0), (over, under));
        app.Pointer.Click(50, 10);
        Assert.Equal((1, 1), (over, under));
    }

    /// <summary>
    /// The wheel over the surface comes to the app first: what the app takes does not scroll the container around it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container 60 high around a surface 200 high, whose wheel handler stops the event when told to.
    ///
    /// Steps:
    /// - Turn the wheel by 30 over the surface with the handler taking it, then with the handler letting it pass.
    ///
    /// Expected:
    /// - The handler gets 30 both times. The container stays at 0 the first time and moves the second time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheWheel_ScrollsTheContainer_OnlyWhenTheAppLetsItPass()
    {
        var scroll = new ScrollState();
        List<float> turned = [];
        bool takes = true;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ScrollView(
                    ExternalSurfaceView(Surface(), Interactive)
                        .Width(100)
                        .Height(200)
                        .FlexShrink(0)
                        .On(PointerEventKind.Wheel, EventPhase.Bubble, (in PointerEvent e) =>
                        {
                            turned.Add(e.WheelDelta.Y);
                            if (takes)
                            {
                                e.StopPropagation();
                            }
                        }),
                    scroll
                )
                .Width(100)
                .Height(60)
        );

        app.Pointer.Move(50, 30);
        Turn(app, 30);
        _ = app.PumpAndSettle();
        Assert.Equal(0, scroll.Offset.Get().Y);

        takes = false;
        Turn(app, 30);
        _ = app.PumpAndSettle();
        Assert.Equal([30, 30], turned);
        Assert.True(scroll.Offset.Get().Y > 0);
    }

    /// <summary>
    /// An interactive surface takes the focus from a press and from Tab, and the keys then come to it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A surface that is not interactive, and one that is; both note the keys pressed. A box that takes the focus after them.
    ///
    /// Steps:
    /// - Press Tab, then Left. Give the box the focus, click the interactive surface, and press Home. Click the other and press End.
    ///
    /// Expected:
    /// - The interactive surface gets Left and Home; the other gets nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_ComeToAnInteractiveSurface_WithTheFocus()
    {
        List<Key> plain = [];
        List<Key> keys = [];
        Element view = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            view = Noting(ExternalSurfaceView(Surface(), Interactive), keys);
            other = Box().Width(100).Height(20).Focusable();
            return Column(Noting(ExternalSurfaceView(Surface()), plain), view, other);
        });

        _ = app.Keyboard.Press(Key.Tab);
        _ = app.Keyboard.Press(Key.Left);
        Assert.True(app.Focus(other));
        app.Pointer.Click(view);
        _ = app.Keyboard.Press(Key.Home);
        Assert.Equal([Key.Left, Key.Home], keys.Where(static key => key != Key.Tab));

        app.Pointer.Click(50, 10);
        _ = app.Keyboard.Press(Key.End);
        Assert.Empty(plain);
        _ = app.PumpAndSettle();

        static Element Noting(Element view, List<Key> into) =>
            view.Width(100).Height(60).On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => into.Add(e.Key));
    }

    // A surface that its scope closes.
    private static ExternalSurface Surface()
    {
        var surface = new ExternalSurface();
        Scope.OnCleanup(surface.Dispose);
        return surface;
    }

    // The mouse's wheel where the pointer is, down by some logical pixels.
    private static void Turn(HeadlessApp app, float down)
    {
        (int x, int y) = app.Pointer.Position;
        app.Input.Handle(
            new PointerInput(
                PointerInputKind.Wheel,
                x,
                y,
                PointerButton.None,
                PointerButtons.None,
                KeyModifiers.None,
                0,
                app.Time.Elapsed,
                PointerType.Mouse,
                new Vector2(0, down)
            )
        );
        _ = app.DrainQueue();
    }
}
