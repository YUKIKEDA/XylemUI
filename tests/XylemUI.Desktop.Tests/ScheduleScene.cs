using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// A schedule in a headless window for the tests of its drags, with the app's data, the changes it was asked for, and the contents it
// made: those in no list item are the targets of a drag.
internal sealed class ScheduleScene : IAsyncDisposable
{
    public static readonly DateOnly Monday = new(2000, 1, 3);

    private readonly List<Element> _contents = [];

    private ScheduleScene(IReadOnlyList<Appointment<string>> data) => Data = Signal.Create(data);

    public HeadlessApp App { get; private set; } = null!;

    public Signal<IReadOnlyList<Appointment<string>>> Data { get; }

    public Signal<DateOnly> Date { get; } = Signal.Create(Monday);

    public Signal<Appointment<string>?> Selected { get; } = Signal.Create<Appointment<string>?>(null);

    // Whether the window has the schedule.
    public Signal<bool> Shown { get; } = Signal.Create(true);

    public List<AppointmentChange<string>> Changes { get; } = [];

    // The slot or the appointment that has the focus.
    public AccessibilityNodeInfo Focused =>
        App.AccessibilityOf(
            App.FindByRole(SemanticsRole.ListItem)
                .Concat(App.FindByRole(SemanticsRole.GridCell))
                .First(e => e.Node == App.Tree.MainWindow.Focus.Focused)
        );

    // An appointment from an hour to another of a day counted from Monday 2000-01-03, whose title is its key.
    public static Appointment<string> At(string key, double from, double to, int day = 0)
    {
        DateTime midnight = Monday.AddDays(day).ToDateTime(TimeOnly.MinValue);
        return new Appointment<string>(key, key, midnight.AddMinutes(Math.Round(from * 60)), midnight.AddMinutes(Math.Round(to * 60)));
    }

    public static Appointment<string> AllDay(string key, int from, int to) =>
        new(key, key, Monday.AddDays(from).ToDateTime(TimeOnly.MinValue), Monday.AddDays(to).ToDateTime(TimeOnly.MinValue)) { AllDay = true };

    public static async Task<ScheduleScene> StartAsync(
        IReadOnlyList<Appointment<string>> data,
        Func<ScheduleOptions<string>, ScheduleOptions<string>>? options = null,
        string? reason = null,
        ScheduleDress? dress = null
    )
    {
        var scene = new ScheduleScene(data);
        var given = new ScheduleOptions<string>
        {
            Date = scene.Date,
            Selected = scene.Selected,
            Change = change =>
            {
                scene.Changes.Add(change);
                if (reason is null)
                {
                    scene.Data.Set([.. scene.Data.Peek().Select(a => a.Key == change.After.Key ? change.After : a)]);
                }

                return reason;
            },
            Appointment = _ =>
            {
                Element content = Elements.Box();
                scene._contents.Add(content);
                return content;
            },
        };
        given = options?.Invoke(given) ?? given;
        scene.App = await HeadlessApp.StartAsync(
            () => Column(Show(scene.Shown, () => Schedule(_ => scene.Data.Get(), given, dress ?? new ScheduleDress()).Width(764).Height(500))),
            new HeadlessOptions { SupportedLocales = [CldrLocales.En] }
        );
        _ = scene.App.PumpAndSettle();
        return scene;
    }

    public Element Box(string title) =>
        App.FindByRole(SemanticsRole.ListItem).First(e => App.AccessibilityOf(e).Name!.StartsWith(title + ", ", StringComparison.Ordinal));

    public Rect BoxOf(string title) => App.Tree.WindowBoxOf(Box(title).Node);

    public float OpacityOf(string title) => OpacityOf(Box(title));

    public float OpacityOf(Element box) => App.Tree.Nodes.GetRef(box.Node).Visual?.Opacity ?? 1;

    public (int X, int Y) Middle(string title)
    {
        Rect box = BoxOf(title);
        return ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
    }

    // The cursor once a frame has shown what the last move changed.
    public CursorKind Cursor()
    {
        App.Pump(TimeSpan.Zero);
        return App.Cursor;
    }

    // The boxes of a drag's targets that show. The appointments' boxes are told by their own role, since a modal dialog takes them out
    // of the accessibility tree.
    public List<Rect> Targets()
    {
        App.Pump(TimeSpan.Zero);
        var targets = new List<Rect>();
        foreach (Element content in _contents)
        {
            bool shown = App.Tree.Nodes.IsAlive(content.Node);
            for (Handle<UiNode> node = content.Node; shown && !node.IsNone; node = App.Tree.Nodes.GetRef(node).Parent)
            {
                shown = App.Tree.AccessibilityInfoOf(node)?.Role != SemanticsRole.ListItem && App.Tree.Nodes.GetRef(node).Input?.Invisible != true;
            }

            if (shown)
            {
                targets.Add(App.Tree.WindowBoxOf(content.Node));
            }
        }

        return targets;
    }

    public IReadOnlyList<AccessibilityNodeInfo> Find(string text) =>
        [.. App.FindByRole(SemanticsRole.Text, text).Select(e => App.AccessibilityOf(e))];

    public void Drag((int X, int Y) from, (int X, int Y) to)
    {
        App.Pointer.Move(from.X, from.Y);
        App.Pointer.Down();
        App.Pointer.Move((from.X + to.X) / 2, (from.Y + to.Y) / 2);
        App.Pointer.Move(to.X, to.Y);
        App.Pointer.Up();
        _ = App.PumpAndSettle();
    }

    public void Send(PointerInputKind kind, int x, int y, PointerType type) =>
        App.Input.Handle(
            new PointerInput(
                kind,
                x,
                y,
                kind is PointerInputKind.Down or PointerInputKind.Up ? PointerButton.Left : PointerButton.None,
                kind is PointerInputKind.Down or PointerInputKind.Move ? PointerButtons.Left : PointerButtons.None,
                KeyModifiers.None,
                1,
                App.Time.Elapsed,
                type,
                PointerId: type == PointerType.Touch ? 1 : 0
            )
        );

    public ValueTask DisposeAsync()
    {
        _ = App.PumpAndSettle();
        return App.DisposeAsync();
    }
}
