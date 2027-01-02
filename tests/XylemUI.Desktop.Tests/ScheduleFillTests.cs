using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The order in which a schedule makes the boxes of its hours (design §13.1, "予定表", "費用"; Issue #2074).
/// </summary>
public sealed class ScheduleFillTests
{
    private const int Slots = 46;
    private static readonly DateOnly Monday = new(2000, 1, 3);

    /// <summary>
    /// The first frame of a schedule has every appointment in view, and the count and places of all; the boxes out of view come with
    /// the next frames, each of which stops making them once its time is over or it made 32.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A week with 46 appointments of half an hour a day, from midnight on, in a height that shows about 7 hours from 6:00.
    /// - Each box takes half a millisecond of the app's clock to make, so that the 8 made between two looks at the clock are over the
    ///   2 ms a frame has; or it takes none of it.
    ///
    /// Steps:
    /// - Show the schedule and pump a frame; then pump until no frame is asked for.
    ///
    /// Expected:
    /// - After the first frame: each appointment that is in view at the end has its box, not all have one, each day's list is named by
    ///   46 and has that size, and the first appointment in view has its place among them.
    /// - Each later frame makes boxes, 8 or 32 at most (fewer where a day has less than 8 left), and at the end every appointment has one, at the place its time gives.
    /// </remarks>
    /// <param name="milliseconds">How long a box takes to make.</param>
    /// <param name="most">The boxes that a frame makes at most.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0.5, 8)]
    [InlineData(0, 32)]
    public async Task Opening_ShowsTheHoursInViewFirst(double milliseconds, int most)
    {
        await using Filled scene = await Filled.StartAsync(milliseconds: milliseconds);
        string[] first = [.. scene.Made];
        AccessibilityInfo[] lists = scene.Days();
        int? place = scene.App.AccessibilityOf(scene.Box("0.12")).PositionInSet;
        var frames = new List<int>();
        while (scene.Made.Count < 7 * Slots)
        {
            int before = scene.Made.Count;
            scene.App.Pump(TimeSpan.FromMilliseconds(16));
            frames.Add(scene.Made.Count - before);
        }

        _ = scene.App.PumpAndSettle();
        float top = scene.BoxOf("0.12").Y;
        string[] inView = [.. scene.Made.Where(title => scene.BoxOf(title) is var at && at.Y + at.Height > top && at.Y < Filled.Bottom)];
        Assert.InRange(inView.Length, 7 * 12, 7 * 20);
        Assert.Empty(inView.Except(first));
        Assert.InRange(first.Length, inView.Length, inView.Length + 7);
        Assert.Equal(7, lists.Length);
        Assert.All(lists, static list => Assert.Equal(Slots, list.SizeOfSet));
        Assert.All(lists, static list => Assert.Contains("46", list.Name!, StringComparison.Ordinal));
        Assert.Equal(13, place);
        Assert.All(frames, made => Assert.InRange(made, 1, most));
        Assert.InRange(frames.Max(), most - 7, most);
        Assert.Equal(7 * Slots, scene.App.FindByRole(SemanticsRole.ListItem).Count);
        Assert.Equal(24 * 12, top - scene.BoxOf("0.0").Y, 0.01f);
        Assert.Equal(24 * 33, scene.BoxOf("6.45").Y - top, 0.01f);
    }

    /// <summary>
    /// The hours a scroll brings into view have their boxes in the frame that shows them, before the frames have made the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of <see cref="Opening_ShowsTheHoursInViewFirst"/> after its first frame.
    ///
    /// Steps:
    /// - Turn the wheel by 10 hours; pump a frame.
    ///
    /// Expected:
    /// - Every appointment now in view has its box, and appointments of the first hours still have none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Scroll_MakesWhatItBringsIntoView()
    {
        await using Filled scene = await Filled.StartAsync();
        float top = scene.BoxOf("0.12").Y;
        scene.Wheel(480);
        scene.App.Pump(TimeSpan.Zero);
        string[] then = [.. scene.Made];
        _ = scene.App.PumpAndSettle();
        string[] inView = [.. scene.Made.Where(title => scene.BoxOf(title) is var at && at.Y + at.Height > top && at.Y < Filled.Bottom)];

        Assert.Contains("6.40", inView);
        Assert.DoesNotContain("0.12", inView);
        Assert.Empty(inView.Except(then));
        Assert.DoesNotContain("6.5", then);
    }

    /// <summary>
    /// The keys, a deletion, and Tab reach an appointment that has no box yet at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of <see cref="Opening_ShowsTheHoursInViewFirst"/> after its first frame, in an app that deletes.
    ///
    /// Steps:
    /// - Tab, Down, and Delete, with no frame between; focus the box before the schedule, select the last appointment of Sunday, and Tab.
    ///
    /// Expected:
    /// - The focus is on the first appointment of Monday, on the second, on the third, and on the selected one, each selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Focus_ReachesWhatHasNoBoxYet()
    {
        await using Filled scene = await Filled.StartAsync();
        var seen = new List<(string?, string?)>();
        void Press(Key key)
        {
            _ = scene.App.Keyboard.Press(key);
            seen.Add((scene.Focused(), scene.Selected.Peek()?.Title));
        }

        _ = scene.App.Focus(scene.Before);
        Press(Key.Tab);
        bool made = scene.Made.Contains("0.1");
        Press(Key.Down);
        Press(Key.Delete);
        _ = scene.App.Focus(scene.Before);
        scene.Selected.Set(scene.Data.Peek()[^1]);
        Press(Key.Tab);

        Assert.False(made);
        Assert.Equal([("0.0", "0.0"), ("0.1", "0.1"), ("0.2", "0.2"), ("6.45", "6.45")], seen);
    }

    /// <summary>
    /// A week with more appointments than the one before has those in view with its first frame too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The week of <see cref="Opening_ShowsTheHoursInViewFirst"/>, and no appointment in the week before, which shows.
    ///
    /// Steps:
    /// - Show the week with the appointments; pump a frame; settle.
    ///
    /// Expected:
    /// - Each appointment in view has its box after the frame, and not all have one; all do at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OtherDays_ShowTheHoursInViewFirst()
    {
        await using Filled scene = await Filled.StartAsync(Monday.AddDays(-7));
        Assert.Empty(scene.Made);
        scene.Date.Set(Monday);
        scene.App.Pump(TimeSpan.Zero);
        string[] first = [.. scene.Made];
        _ = scene.App.PumpAndSettle();
        float top = scene.BoxOf("0.12").Y;
        string[] inView = [.. scene.Made.Where(title => scene.BoxOf(title) is var at && at.Y + at.Height > top && at.Y < Filled.Bottom)];

        Assert.Empty(inView.Except(first));
        Assert.InRange(first.Length, inView.Length, (7 * Slots) - 1);
        Assert.Equal(7 * Slots, scene.Made.Count);
    }

    // A schedule shown for one frame.
    private sealed class Filled : IAsyncDisposable
    {
        public const float Bottom = 420;

        private HeadlessApp? _app;
        private bool _shown;
        private TimeSpan _took;

        public HeadlessApp App => _app!;

        // The titles in the order their boxes were made.
        public List<string> Made { get; } = [];

        public Signal<DateOnly> Date { get; } = Signal.Create(Monday);

        public Signal<Appointment<string>?> Selected { get; } = Signal.Create<Appointment<string>?>(null);

        public Signal<IReadOnlyList<Appointment<string>>> Data { get; } =
            Signal.Create<IReadOnlyList<Appointment<string>>>([
                .. from day in Enumerable.Range(0, 7)
                from slot in Enumerable.Range(0, Slots)
                let start = Monday.AddDays(day).ToDateTime(TimeOnly.MinValue).AddMinutes(30 * slot)
                select new Appointment<string>($"{day}.{slot}", $"{day}.{slot}", start, start.AddMinutes(30)),
            ]);

        public Element Before { get; private set; }

        public static async Task<Filled> StartAsync(DateOnly? date = null, double milliseconds = 0.5)
        {
            var scene = new Filled { _took = TimeSpan.FromMilliseconds(milliseconds) };
            scene.Date.Set(date ?? Monday);
            Signal<bool> shown = Signal.Create(false);
            var options = new ScheduleOptions<string>
            {
                Date = scene.Date,
                FirstDayOfWeek = DayOfWeek.Monday,
                Selected = scene.Selected,
                Appointment = scene.Look,
                Delete = gone =>
                {
                    scene.Data.Set([.. scene.Data.Peek().Where(item => item.Key != gone.Key)]);
                    return null;
                },
            };
            scene._app = await HeadlessApp.StartAsync(
                () =>
                {
                    scene.Before = Elements.Box().Width(20).Height(20).Focusable();
                    return Column(
                        scene.Before,
                        Show(shown, () => Schedule(range => range.Start == Monday ? scene.Data.Get() : [], options).Width(800).Height(400))
                    );
                },
                new HeadlessOptions { SupportedLocales = [CldrLocales.En] }
            );
            _ = scene.App.PumpAndSettle();
            scene._shown = true;
            shown.Set(true);
            scene.App.Pump(TimeSpan.Zero);
            return scene;
        }

        public Element Box(string title) =>
            App.FindByRole(SemanticsRole.ListItem).First(e => App.AccessibilityOf(e).Name!.StartsWith(title + ", ", StringComparison.Ordinal));

        public Rect BoxOf(string title) => App.AccessibilityOf(Box(title)).Bounds;

        public string? Focused() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Name?.Split(", ")[0];

        public AccessibilityInfo[] Days() =>
            [
                .. App.FindByRole(SemanticsRole.List)
                    .Select(e => App.AccessibilityOf(e))
                    .Where(static node => node.Name!.Contains("2000", StringComparison.Ordinal))
                    .Select(static node => new AccessibilityInfo { Name = node.Name, SizeOfSet = node.SizeOfSet }),
            ];

        public void Wheel(float delta) =>
            App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    400,
                    300,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    App.Time.Elapsed,
                    PointerType.Mouse,
                    new Vector2(0, delta)
                )
            );

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private Element Look(AppointmentLook<string> look)
        {
            Made.Add(look.Appointment.Get().Title);
            if (_shown)
            {
                App.Time.Advance(_took);
            }

            return Elements.Text(() => look.Appointment.Get().Title);
        }
    }
}
