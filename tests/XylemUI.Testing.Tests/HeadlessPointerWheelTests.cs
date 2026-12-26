using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The wheel of the headless app's mouse (design §12.4): it goes the way of a real one, from the node under the pointer through the
// scroll containers around it.
public sealed class HeadlessPointerWheelTests
{
    /// <summary>
    /// The wheel reaches the node under the pointer with its amount, its place, and the keys held.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 50 x 50 with a padding of 10 around it, which notes the wheel's events.
    ///
    /// Steps:
    /// - Move to (30, 40) and turn by (5, -20) with Control. Move off the box and turn again.
    ///
    /// Expected:
    /// - One event: (5, -20), Control, at (20, 30) in the box, of a mouse with no button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Wheel_ReachesTheNodeUnderThePointer()
    {
        List<(Vector2 Delta, KeyModifiers Keys, Vector2 At, PointerButtons Buttons, PointerType Type)> seen = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(
                    Box()
                        .Width(50)
                        .Height(50)
                        .On(PointerEventKind.Wheel, EventPhase.Bubble, (in PointerEvent e) =>
                            seen.Add((e.WheelDelta, e.Modifiers, e.LocalPosition, e.Buttons, e.PointerType))
                        )
                )
                .Padding(10)
        );

        app.Pointer.Move(30, 40);
        app.Pointer.Wheel(new Vector2(5, -20), KeyModifiers.Control);
        app.Pointer.Move(200, 40);
        app.Pointer.Wheel(new Vector2(0, 20));

        Assert.Equal([(new Vector2(5, -20), KeyModifiers.Control, new Vector2(20, 30), PointerButtons.None, PointerType.Mouse)], seen);
    }

    /// <summary>
    /// A positive y scrolls down and a negative one up, a positive x to the right, and Shift turns the wheel across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container of 100 x 100 around a box of 500 x 500.
    ///
    /// Steps:
    /// - Turn by (0, 60), by (0, -20), by (30, 0), and by (0, 10) with Shift, settling after each.
    ///
    /// Expected:
    /// - The offset is (0, 60), (0, 40), (30, 40), and (40, 40).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Wheel_ScrollsDownAndRightByAPositiveAmount()
    {
        var scroll = new ScrollState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ScrollView(Box().Width(500).Height(500).FlexShrink(0), scroll).Overflow(Overflow.Scroll, Overflow.Scroll).Width(100).Height(100)
        );
        app.Pointer.Move(50, 50);

        Assert.Equal(new Vector2(0, 60), After(new Vector2(0, 60)));
        Assert.Equal(new Vector2(0, 40), After(new Vector2(0, -20)));
        Assert.Equal(new Vector2(30, 40), After(new Vector2(30, 0)));
        Assert.Equal(new Vector2(40, 40), After(new Vector2(0, 10), KeyModifiers.Shift));

        Vector2 After(Vector2 delta, KeyModifiers modifiers = KeyModifiers.None)
        {
            app.Pointer.Wheel(delta, modifiers);
            _ = app.PumpAndSettle();
            return scroll.Offset.Get();
        }
    }

    /// <summary>
    /// Of nested scroll containers the inner one scrolls first, and the outer one once the inner is at its end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll container 100 high around one 80 high, whose content is 120 high, and a box of 300 under it.
    ///
    /// Steps:
    /// - Turn by 40 over the inner container, which is as far as it goes, and settle; turn by 40 again and settle.
    ///
    /// Expected:
    /// - The inner is at 40 and the outer at 0; then the inner at 40 and the outer at 40.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Wheel_ScrollsTheInnerContainerFirst()
    {
        var outer = new ScrollState();
        var inner = new ScrollState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ScrollView(
                    Column(
                            ScrollView(Box().Width(100).Height(120).FlexShrink(0), inner).Width(100).Height(80).FlexShrink(0),
                            Box().Width(100).Height(300).FlexShrink(0)
                        )
                        .FlexShrink(0),
                    outer
                )
                .Width(100)
                .Height(100)
        );
        app.Pointer.Move(50, 30);

        app.Pointer.Wheel(new Vector2(0, 40));
        _ = app.PumpAndSettle();
        Assert.Equal((40, 0), (inner.Offset.Get().Y, outer.Offset.Get().Y));

        app.Pointer.Wheel(new Vector2(0, 40));
        _ = app.PumpAndSettle();
        Assert.Equal((40, 40), (inner.Offset.Get().Y, outer.Offset.Get().Y));
    }

    /// <summary>
    /// An amount that is not finite is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with an empty box.
    ///
    /// Steps:
    /// - Turn the wheel by not-a-number, and by infinity.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Wheel_RefusesAnAmountThatIsNotFinite()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(static () => Box());
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => app.Pointer.Wheel(new Vector2(0, float.NaN)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => app.Pointer.Wheel(new Vector2(float.PositiveInfinity, 0)));
    }
}
