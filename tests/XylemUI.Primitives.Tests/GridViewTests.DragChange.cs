using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The grid view's tiles dragged while the app changes the items (design §13.1, "GridView" and "Reordering"; Issue #1568), in the
// scene of GridViewTests.cs: tiles 50 × 20, 4 a line, from (0, 20).
public sealed partial class GridViewTests
{
    private static readonly string[] ChangeProbes = ["i1", "i4", "i5", "i7", "i8"];

    /// <summary>
    /// When the app takes an item out during a drag, the layout after it shows the place again from where the pointer is: the tiles
    /// move for the place under the pointer in the new lines, and a release asks for it (Issue #1568); the same from a list signal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple grid with OnMove that records the request and a preview of its own; its items in a signal of a list, or in a list
    ///   signal.
    ///
    /// Steps:
    /// - Drag i1 (75, 30) to (160, 50), the first half of i7; settle. The app takes i0 out; settle, the pointer still; read the
    ///   transforms of i1, i4, i5, i7, and i8; release; read the request.
    ///
    /// Expected:
    /// - (160, 50) is now the first half of i8: i1 to i7's tile (+100, +20), i4 to i3's (−50, 0), i5 to i4's (+150, −20), i7 to
    ///   i6's (−50, 0), i8 not moved; [i1] before i8.
    /// </remarks>
    /// <param name="spliced">Whether the items come from a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Drag_ItemTakenOutMeanwhile_ShowsThePlaceAgain(bool spliced)
    {
        var asked = new List<string>();
        var options = new ListBoxOptions<string, string>
        {
            OnMove = (keys, target) => asked.Add("[" + string.Join(' ', keys) + "] " + (target.AtEnd ? "end" : target.Before)),
            MovePreview = _ => Box().Width(10).Height(10),
        };
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, options, focus: null, spliced: spliced);

        scene.App.Pointer.Move(75, 30);
        scene.App.Pointer.Down(PointerButton.Left);
        scene.App.Pointer.Move(110, 40);
        scene.App.Pointer.Move(160, 50);
        _ = scene.App.PumpAndSettle();
        if (scene.Items is ListSignal<string, string> list)
        {
            list.Splice(0, 1, []);
        }
        else
        {
            ((Signal<IReadOnlyList<string>>)scene.Items).Set([.. scene.Items.Get().Skip(1)]);
        }

        _ = scene.App.PumpAndSettle();
        Vector2[] shifts = [.. ChangeProbes.Select(scene.Shift)];
        scene.App.Pointer.Up(PointerButton.Left);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([new Vector2(100, 20), new Vector2(-50, 0), new Vector2(150, -20), new Vector2(-50, 0), Vector2.Zero], shifts);
        Assert.Equal(["[i1] i8"], asked);
    }
}
