using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The cases of moving rows that PR #1235's review found untested (design §13.1, "Reordering"): a move the app refuses, a dragged row
// whose item goes during the drag, a drag by touch and by pen, the drags of single and none lists, and the gap of a drag of several
// selected rows. The list's box is at y 20, so the row of item n is at y 20 + 20 n while the list is not scrolled.
public sealed partial class ListBoxTests
{
    /// <summary>
    /// A move by the keys that the app refuses (it writes no items) leaves no reveal behind: a later change of the items does not
    /// scroll the list back to the focused row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list whose handler records the requests and writes no items, the focus on i5, the list scrolled to 600 (i5 is
    ///   out of the viewport).
    ///
    /// Steps:
    /// - Alt+Down; settle. The app writes the items without i50; settle; read the scroll position.
    ///
    /// Expected:
    /// - One request ("i5 > i7"); the position is still 600.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltArrow_RefusedByTheApp_LeavesNoRevealForALaterChange()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, focus: "i5", apply: false);
        ScrollState scroll = scene.App.Tree.ScrollStateOf(scene.Box.Node)!;
        scroll.ScrollTo(new Vector2(0, 600));
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set([.. scene.Items.Peek().Where(i => i != "i50")]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["i5 > i7"], moves);
        Assert.Equal(600, scroll.Offset.Get().Y, 0.01f);
    }

    /// <summary>
    /// A drag whose row's item goes while the drag goes on (the app removes it, and the row's scope is disposed) asks nothing at its
    /// release, and every row goes back to its place, the rows made after it too: the drag's end still runs (design §7, "Drag and
    /// drop", the ways out).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own; the handler records the requests and does not move the items.
    ///
    /// Steps:
    /// - Drag i2 to i5's second half (y 135); the app writes the items without i2; settle; release at y 135; settle; read the rows
    ///   shifted. Scroll to 1,000 and settle; read the rows shifted again.
    ///
    /// Expected:
    /// - No request; no row shifted after the release, nor after the scroll that makes other rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OfARowWhoseItemGoes_AsksNothing_AndPutsTheRowsBack()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true);

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set([.. scene.Items.Peek().Where(i => i != "i2")]);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        string afterRelease = Shifted(scene);
        scene.App.Tree.ScrollStateOf(scene.Box.Node)!.ScrollTo(new Vector2(0, 1000));
        _ = scene.App.PumpAndSettle();

        Assert.Empty(moves);
        Assert.Equal(string.Empty, afterRelease);
        Assert.Equal(string.Empty, Shifted(scene));
    }

    /// <summary>
    /// A touch and a pen held still on a row for the long press start its drag, and the release asks for the place, as the mouse's
    /// drag does (design §7, "Drag and drop", the distance that starts a drag).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple list with a preview of its own, by the type of the pointer (touch, pen); the handler records the requests and does
    ///   not move the items.
    ///
    /// Steps:
    /// - Put the pointer down on i2 (y 70) and settle, which runs the long press's 500 ms; move it to the second half of i5 (y 135);
    ///   lift it.
    ///
    /// Expected:
    /// - "i2 > i6".
    /// </remarks>
    /// <param name="type">The type of the pointer.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(PointerType.Touch)]
    [InlineData(PointerType.Pen)]
    public async Task Drag_ByALongPress_MovesTheRow(PointerType type)
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Multiple, moves, apply: false, preview: true);

        scene.Touch(PointerInputKind.Down, 10, 70, type);
        scene.Touch(PointerInputKind.Move, 10, 135, type);
        scene.Touch(PointerInputKind.Up, 10, 135, type);

        Assert.Equal(["i2 > i6"], moves);
    }

    /// <summary>
    /// A single list and a list that selects nothing move the dragged row alone, as the other modes do with a row that is not selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of the mode, with a preview of its own and i7 selected in the single list; the handler records the requests and does
    ///   not move the items.
    ///
    /// Steps:
    /// - Drag i2 (y 70) to the second half of i5 (y 135) and release.
    ///
    /// Expected:
    /// - "i2 > i6".
    /// </remarks>
    /// <param name="mode">The list's mode.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SelectionMode.Single)]
    [InlineData(SelectionMode.None)]
    public async Task Drag_InASingleOrNoneList_MovesTheRowAlone(SelectionMode mode)
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(mode, moves, apply: false, preview: true);
        if (mode == SelectionMode.Single)
        {
            scene.Selection.Select("i7");
            _ = scene.App.PumpAndSettle();
        }

        Press(scene, 10, 70);
        scene.App.Pointer.Move(10, 80);
        scene.App.Pointer.Move(10, 135);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["i2 > i6"], moves);
    }

    /// <summary>
    /// A drag of several selected rows opens a gap of the dragged row's length alone, and the other selected rows stay where they are
    /// until the app moves them (the form the fifth part wrote, design §13.1, "Reordering").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended list whose i3 and then i1 are selected, with a preview of its own; the handler records the requests and does not
    ///   move the items.
    ///
    /// Steps:
    /// - Press on i3 (y 90), move to y 100, then to the second half of i6 (y 155); read the shifts of i1 to i7; release.
    ///
    /// Expected:
    /// - i1 0, i2 0, i3 +60, i4 -20, i5 -20, i6 -20, i7 0; "i1 i3 > i7".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OfSeveralSelectedRows_OpensTheDraggedRowsGapAlone()
    {
        var moves = new List<string>();
        await using Scene scene = await StartMoving(SelectionMode.Extended, moves, apply: false, preview: true);
        scene.Preset("i3 i1");

        Press(scene, 10, 90);
        scene.App.Pointer.Move(10, 100);
        scene.App.Pointer.Move(10, 155);
        _ = scene.App.PumpAndSettle();
        string shifts = Shifts(scene, "i1 i2 i3 i4 i5 i6 i7");
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("i1 0, i2 0, i3 60, i4 -20, i5 -20, i6 -20, i7 0", shifts);
        Assert.Equal(["i1 i3 > i7"], moves);
    }
}
