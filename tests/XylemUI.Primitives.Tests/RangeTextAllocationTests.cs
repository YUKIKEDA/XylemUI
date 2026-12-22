using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The value texts of the parts that give the accessibility tree a range (Issue #1537): a move of the focus writes the nodes of the
// part that loses it and the part that takes it, and reads their texts again; with the value and the locale the same, each text is
// the string it was, and the frame allocates nothing. The date and time field's segments are tested in FluentDateTimeTests.
public sealed class RangeTextAllocationTests
{
    /// <summary>
    /// A frame that moves the focus between two sliders, two dials, or two ratings allocates nothing with the accessibility tree
    /// made: each part gives the text of its value it gave before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of a column of two of the part: sliders and dials of the value 30, or ratings of the value 3 with stars of
    ///   20 × 20; the accessibility tree made, and the first part focused by Tab.
    ///
    /// Steps:
    /// - 1,000 runs in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, after 200 to warm up: press Tab and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <param name="part">The part: <c>slider</c>, <c>dial</c>, or <c>rating</c>.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("slider")]
    [InlineData("dial")]
    [InlineData("rating")]
    public async Task FocusMoves_BetweenTwoRanges_AllocateNothing(string part)
    {
        Func<Element> one = part switch
        {
            "slider" => () => Slider(Signal.Create(30.0)),
            "dial" => () => Dial(Signal.Create(30.0)),
            _ => () => Rating(Signal.Create<double?>(3), static _ => Box().Width(20).Height(20)),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(one(), one()));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        void Move(int i)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Move);
    }
}
