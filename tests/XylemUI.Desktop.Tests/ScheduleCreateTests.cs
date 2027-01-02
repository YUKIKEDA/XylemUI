using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Desktop.Tests.ScheduleScene;

namespace XylemUI.Desktop.Tests;

// The times traced for a new appointment, the requests for an editor, and the deletion (row SC4, design §13.1, "予定表"), in the window of
// ScheduleDragTests: a day is 100 wide from 64, a slot of 30 minutes 24 high, and the grid of the hours opens at 6:00.
public sealed class ScheduleCreateTests
{
    /// <summary>
    /// A drag over free times asks for an editor of a new appointment with the times it went over, in whichever direction; the press on
    /// an appointment does not start one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00, whose box gives the places: Tuesday 9:00 is 100 to its right.
    ///
    /// Steps:
    /// - Drag from the slot of Tuesday 9:00 to the one of 10:30, then from there back; then from Tuesday 9:00 to Wednesday 8:00.
    ///
    /// Expected:
    /// - Tuesday 9:00 to 11:00 twice, and Tuesday 9:00 to Wednesday 8:30, each with no title, no category, and no existing one. Nothing
    ///   is changed or selected, and the slot has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Trace_AsksForTheTimes()
    {
        List<AppointmentRequest<string>> asked = [];
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 11)], o => o with { OpenEditor = asked.Add });
        Rect a = scene.BoxOf("a");
        (int X, int Y) nine = ((int)a.X + 150, (int)a.Y + 12);
        (int X, int Y) half = (nine.X, nine.Y + (3 * 24));

        scene.Drag(nine, half);
        scene.Drag(half, nine);
        scene.Drag(nine, (nine.X + 100, nine.Y - 48));

        Assert.Equal(
            [At(string.Empty, 9, 11, 1), At(string.Empty, 9, 11, 1), At(string.Empty, 9, 32.5, 1)],
            asked.Select(static request => new Appointment<string>(string.Empty, request.Draft.Title, request.Draft.Start, request.Draft.End))
        );
        Assert.All(asked, static request => Assert.Equal((null, false, null), (request.Existing, request.Draft.AllDay, request.Draft.Category)));
        Assert.Empty(scene.Changes);
        Assert.Null(scene.Selected.Peek());
        Assert.Equal(SemanticsRole.GridCell, scene.Focused.Role);
    }

    /// <summary>
    /// A drag along the all-day row asks for whole days, and one that leaves the row stays in it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a, all of Monday, whose box gives the row's place.
    ///
    /// Steps:
    /// - Drag from Wednesday in the row to Friday, 100 pixels below the row; press Thursday in the row twice.
    ///
    /// Expected:
    /// - All of Wednesday to Friday, then all of Thursday.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AllDayRow_AsksForDays()
    {
        List<AppointmentRequest<string>> asked = [];
        await using ScheduleScene scene = await ScheduleScene.StartAsync([AllDay("a", 0, 1)], o => o with { OpenEditor = asked.Add });
        (int x, int y) = scene.Middle("a");

        scene.Drag((x + 200, y), (x + 400, y + 100));
        scene.App.Pointer.Click(x + 300, y);
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            [new AppointmentDraft(string.Empty, Day(2), Day(5), true, null), new AppointmentDraft(string.Empty, Day(3), Day(4), true, null)],
            asked.Select(static request => request.Draft)
        );
    }

    /// <summary>
    /// Escape, a change of the days, and the loss of the capture end a trace with no request.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty week.
    ///
    /// Steps:
    /// - Trace two slots, end the trace, and release.
    ///
    /// Expected:
    /// - No request.
    /// </remarks>
    /// <param name="end">How the trace ends.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ScheduleDragTests.End.Escape)]
    [InlineData(ScheduleDragTests.End.OtherDays)]
    [InlineData(ScheduleDragTests.End.LostCapture)]
    public async Task TraceEnded_AsksForNothing(ScheduleDragTests.End end)
    {
        List<AppointmentRequest<string>> asked = [];
        await using ScheduleScene scene = await ScheduleScene.StartAsync([], o => o with { OpenEditor = asked.Add });
        scene.App.Pointer.Move(200, 200);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(200, 230);
        _ = scene.App.PumpAndSettle();

        switch (end)
        {
            case ScheduleDragTests.End.Escape:
                _ = scene.App.Keyboard.Press(Key.Escape);
                break;
            case ScheduleDragTests.End.OtherDays:
                scene.Date.Set(Monday.AddDays(7));
                break;
            default:
                scene.Send(PointerInputKind.CaptureLost, 200, 230, PointerType.Mouse);
                break;
        }

        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(200, 260);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Empty(asked);
    }

    /// <summary>
    /// Enter, and a second press, open an editor: of the appointment, one that is read only included, or of a new one at the slot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a on Monday, 9:00 to 11:00, read only.
    ///
    /// Steps:
    /// - Press a twice; press Enter; press Tuesday 9:00 once, then a second time, then press Enter.
    ///
    /// Expected:
    /// - a twice, with its title and times, then Tuesday 9:00 to 9:30 twice. The first press on Tuesday opens nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EnterAndSecondPress_Open()
    {
        List<AppointmentRequest<string>> asked = [];
        Appointment<string> a = At("a", 9, 11) with { ReadOnly = true };
        await using ScheduleScene scene = await ScheduleScene.StartAsync([a], o => o with { OpenEditor = asked.Add });
        Rect box = scene.BoxOf("a");

        PressTwice(scene, scene.Middle("a"));
        _ = scene.App.Keyboard.Press(Key.Enter);
        scene.App.Pointer.Click((int)box.X + 150, (int)box.Y + 12);
        int one = asked.Count;
        PressTwice(scene, ((int)box.X + 150, (int)box.Y + 12));
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(2, one);
        var existing = new AppointmentRequest<string>(a, new AppointmentDraft("a", a.Start, a.End, false, null));
        Appointment<string> slot = At(string.Empty, 9, 9.5, 1);
        var created = new AppointmentRequest<string>(null, new AppointmentDraft(string.Empty, slot.Start, slot.End, false, null));
        Assert.Equal([existing, existing, created, created], asked);
    }

    /// <summary>
    /// The arrows with Shift stretch the times from the slot, whose name reads them, and Enter asks for them; Escape and an arrow
    /// alone let them go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty week, with the slot at Monday 6:00.
    ///
    /// Steps:
    /// - Shift+Down twice, and read the slot's name; Enter.
    /// - Shift+Right, and read it; Escape; Enter.
    ///
    /// Expected:
    /// - 6:00 to 7:30 on Monday, in the name and the request. 7:00 on Monday to 7:30 on Tuesday, then after Escape a slot at Tuesday
    ///   7:00, where the slot is.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShiftArrows_StretchTheTimes()
    {
        List<AppointmentRequest<string>> asked = [];
        await using ScheduleScene scene = await ScheduleScene.StartAsync([], o => o with { OpenEditor = asked.Add });
        scene.App.Pointer.Click(170, 60);
        _ = scene.App.PumpAndSettle();
        string Name()
        {
            _ = scene.App.PumpAndSettle();
            return scene.Focused.Name!;
        }

        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Shift);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Shift);
        string day = Name();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        string days = Name();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal("6:00\u2009–\u20097:30\u202fAM, Monday, January 3, 2000", day);
        Assert.Contains("January 3, 2000", days, StringComparison.Ordinal);
        Assert.Contains("January 4, 2000", days, StringComparison.Ordinal);
        Assert.Equal(
            [At(string.Empty, 6, 7.5), At(string.Empty, 7, 7.5, 1)],
            asked.Select(static request => new Appointment<string>(string.Empty, string.Empty, request.Draft.Start, request.Draft.End))
        );
    }

    /// <summary>
    /// Delete asks the app to delete the appointment that has the focus, whose place in the focus the next of the day takes, then the
    /// one before, then the slot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a, b, and c on Monday, one after the other.
    ///
    /// Steps:
    /// - Press b, then Delete three times.
    ///
    /// Expected:
    /// - b, c, and a are deleted; the focus is on c, on a, then on the slot, and no appointment is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Delete_MovesTheFocusOn()
    {
        List<string> deleted = [];
        ScheduleScene? made = null;
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 10), At("b", 10, 11), At("c", 11, 12)], o =>
            o with
            {
                Delete = one =>
                {
                    deleted.Add(one.Key);
                    made!.Data.Set([.. made.Data.Peek().Where(other => other.Key != one.Key)]);
                    return null;
                },
            }
        );
        made = scene;
        (int x, int y) = scene.Middle("b");
        scene.App.Pointer.Click(x, y);
        var names = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Delete);
            _ = scene.App.PumpAndSettle();
            names.Add(scene.Focused.Name![..2]);
        }

        Assert.Equal(["b", "c", "a"], deleted);
        Assert.Equal(["c,", "a,", "6:"], names);
        Assert.Null(scene.Selected.Peek());
    }

    /// <summary>
    /// Delete leaves an appointment that is read only, and shows the reason of an app that refuses.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - a, read only, and b on Monday; the app refuses with "It has started.".
    ///
    /// Steps:
    /// - Press a, then Delete; press b, then Delete.
    ///
    /// Expected:
    /// - The app is asked about b alone. The reason shows, and b has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Delete_IsRefused()
    {
        List<string> deleted = [];
        await using ScheduleScene scene = await ScheduleScene.StartAsync([At("a", 9, 10) with { ReadOnly = true }, At("b", 10, 11)], o =>
            o with
            {
                Change = null,
                Delete = one =>
                {
                    deleted.Add(one.Key);
                    return "It has started.";
                },
            }
        );
        foreach (string key in new[] { "a", "b" })
        {
            (int x, int y) = scene.Middle(key);
            scene.App.Pointer.Click(x, y);
            _ = scene.App.Keyboard.Press(Key.Delete);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal(["b"], deleted);
        _ = Assert.Single(scene.Find("It has started."));
        Assert.Equal(scene.Box("b").Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// No frame of a trace within a day allocates, nor does the move that comes to another slot and writes its times.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty week with a trace that went through every slot it comes to.
    ///
    /// Steps:
    /// - 200 times, move to another slot of the day and pump a frame.
    ///
    /// Expected:
    /// - Zero bytes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Trace_FramesDoNotAllocate()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([], static o => o with { OpenEditor = static _ => { } });
        scene.App.Pointer.Move(200, 200);
        scene.App.Pointer.Down();
        void Come(int i)
        {
            scene.App.Pointer.Move(200, 224 + ((i & 3) * 24));
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 8; i++)
        {
            Come(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(200, Come);
        scene.App.Pointer.Up();
    }

    private static DateTime Day(int day) => Monday.AddDays(day).ToDateTime(TimeOnly.MinValue);

    private static void PressTwice(ScheduleScene scene, (int X, int Y) at)
    {
        scene.App.Pointer.Click(at.X, at.Y);
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
    }
}
