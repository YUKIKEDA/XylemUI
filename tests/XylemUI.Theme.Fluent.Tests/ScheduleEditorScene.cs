using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// A schedule whose app has every function of the editor, with what it was asked for.
internal sealed class ScheduleEditorScene : IAsyncDisposable
{
    public static readonly DateTime Monday = new(2000, 1, 3);
    public static readonly AppointmentCategory Work = new("Work", Color.FromRgb(0x0F6CBD));
    public static readonly AppointmentCategory Home = new("Home", Color.FromRgb(0x107C10));

    public static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    private ScheduleEditorScene(IReadOnlyList<Appointment<string>> data) => Data = Signal.Create(data);

    public HeadlessApp App { get; private set; } = null!;

    public Signal<IReadOnlyList<Appointment<string>>> Data { get; }

    public Signal<Appointment<string>?> Selected { get; } = Signal.Create<Appointment<string>?>(null);

    public List<AppointmentChange<string>> Changes { get; } = [];

    public List<AppointmentDraft> Created { get; } = [];

    public List<Appointment<string>> Deleted { get; } = [];

    // The name of the dialog that is open, or none.
    public string? Dialog => App.FindByRole(SemanticsRole.Dialog) is [var one] ? App.AccessibilityOf(one).Name : null;

    public (SemanticsRole Role, string? Name) Focused
    {
        get
        {
            SemanticsRole[] roles =
            [
                SemanticsRole.Edit,
                SemanticsRole.Switch,
                SemanticsRole.SpinButton,
                SemanticsRole.ComboBox,
                SemanticsRole.Button,
                SemanticsRole.ListItem,
                SemanticsRole.GridCell,
            ];
            foreach (Element element in roles.SelectMany(role => App.FindByRole(role)))
            {
                if (element.Node == App.Tree.MainWindow.Focus.Focused)
                {
                    AccessibilityNodeInfo info = App.AccessibilityOf(element);
                    return (info.Role, info.Name);
                }
            }

            return default;
        }
    }

    public static async Task<ScheduleEditorScene> StartAsync(
        IReadOnlyList<Appointment<string>> data,
        Func<ScheduleOptions<string>, ScheduleOptions<string>>? options = null,
        string? refuse = null,
        SystemAppearance? appearance = null,
        bool draws = false,
        int height = 640
    )
    {
        var scene = new ScheduleEditorScene(data);
        string? Answer(IReadOnlyList<Appointment<string>> after)
        {
            if (refuse is null)
            {
                scene.Data.Set(after);
            }

            return refuse;
        }

        var given = new ScheduleOptions<string>
        {
            Date = Signal.Create(DateOnly.FromDateTime(Monday)),
            Selected = scene.Selected,
            Categories = [Work, Home],
            Change = change =>
            {
                scene.Changes.Add(change);
                return Answer([.. scene.Data.Peek().Select(a => a.Key == change.After.Key ? change.After : a)]);
            },
            Create = draft =>
            {
                scene.Created.Add(draft);
                var made = new Appointment<string>("new", draft.Title, draft.Start, draft.End) { AllDay = draft.AllDay, Category = draft.Category };
                return Answer([.. scene.Data.Peek(), made]);
            },
            Delete = one =>
            {
                scene.Deleted.Add(one);
                return Answer([.. scene.Data.Peek().Where(a => a.Key != one.Key)]);
            },
        };
        given = options?.Invoke(given) ?? given;
        HeadlessOptions window = Options(appearance ?? Light) with { Width = 960, Height = height, SupportedLocales = [CldrLocales.En] };
        scene.App = await HeadlessApp.StartAsync(
            () => Fluent.Schedule(_ => scene.Data.Get(), given).Width(960).Height(height),
            draws ? window with { Renderer = () => new WarpRenderer() } : window
        );
        scene.Settle();
        return scene;
    }

    public void Settle() => _ = App.PumpAndSettle();

    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        _ = App.Keyboard.Press(key, modifiers);
        Settle();
    }

    public void Type(string text)
    {
        _ = App.Keyboard.Type(text);
        Settle();
    }

    public void PressButton(string name)
    {
        App.Pointer.Click(Assert.Single(App.FindByRole(SemanticsRole.Button, name)));
        Settle();
    }

    // A segment of the start (0) or of the end (1).
    public void PressSegment(string name, int side)
    {
        App.Pointer.Click(App.FindByRole(SemanticsRole.SpinButton, name)[side]);
        Settle();
    }

    public void PressTwice(int x, int y)
    {
        App.Pointer.Click(x, y);
        App.Pointer.Down(clickCount: 2);
        App.Pointer.Up();
        Settle();
    }

    public void FocusBox(string title)
    {
        (int x, int y) = Middle(title);
        App.Pointer.Click(x, y);
        Settle();
    }

    public void OpenBox(string title)
    {
        (int x, int y) = Middle(title);
        PressTwice(x, y);
    }

    // For an appointment at hours the schedule does not show yet: the focus scrolls to it.
    public void OpenByKey(string title)
    {
        _ = ElementOf(title).Focus();
        Settle();
        Press(Key.Enter);
    }

    // Tuesday 9:00, one column to the right of A, which starts at Monday 9:00.
    public (int X, int Y) TuesdayNine()
    {
        Rect box = BoxOf("A");
        return ((int)(box.X + (box.Width * 1.5f)), (int)box.Y + 6);
    }

    public ValueTask DisposeAsync()
    {
        Settle();
        return App.DisposeAsync();
    }

    private Element ElementOf(string title) =>
        App.FindByRole(SemanticsRole.ListItem).First(e => App.AccessibilityOf(e).Name!.StartsWith(title, StringComparison.Ordinal));

    private Rect BoxOf(string title) => App.Tree.WindowBoxOf(ElementOf(title).Node);

    private (int X, int Y) Middle(string title)
    {
        Rect box = BoxOf(title);
        return ((int)(box.X + (box.Width / 2)), (int)(box.Y + (Math.Min(box.Height, 40) / 2)));
    }
}
