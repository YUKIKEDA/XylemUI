using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// A schedule whose resources have a row or a column each, in a headless window.
internal sealed class ResourceScene : IAsyncDisposable
{
    private ResourceScene(HeadlessApp app, Element before, Element after) => (App, Before, After) = (app, before, after);

    public HeadlessApp App { get; }

    public Element Before { get; }

    public Element After { get; }

    // The scroll of the rows.
    public ScrollState Scroll =>
        Descendants(App.Tree.Nodes.GetRef(Before.Node).Parent).Select(node => App.Tree.ScrollStateOf(node)).OfType<ScrollState>().First();

    public Vector2 Offset => Scroll.OffsetValue;

    public static Task<ResourceScene> StartAsync(
        Func<DateRange, IReadOnlyList<Appointment<string>>> appointments,
        ScheduleOptions<string> options,
        Func<float>? width = null
    ) =>
        StartAsync(() =>
        {
            Element schedule = Schedule(appointments, options);
            _ = Effect.Create(() => schedule.Width(width?.Invoke() ?? 760));
            return schedule.Height(400).FlexShrink(0);
        });

    // The schedule at the window's top left, with a focusable box before it and one after it.
    public static async Task<ResourceScene> StartAsync(Func<Element> schedule, bool todayTimer = false)
    {
        Element before = default;
        Element after = default;
        HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                before = Box().Width(20).Height(20).Focusable().Absolute(left: 0, top: 500);
                after = Box().Width(20).Height(20).Focusable().Absolute(left: 30, top: 500);
                return Column(before, schedule(), after);
            },
            new HeadlessOptions
            {
                SupportedLocales = [CldrLocales.En],
                Width = 2200,
                Height = 600,
                TodayTimer = todayTimer,
            }
        );
        if (todayTimer)
        {
            app.Pump(TimeSpan.Zero);
        }
        else
        {
            _ = app.PumpAndSettle();
        }

        return new ResourceScene(app, before, after);
    }

    public string[] Names(SemanticsRole role) => [.. App.FindByRole(role).Select(e => App.AccessibilityOf(e).Name).OfType<string>()];

    public Element[] Items(string title) =>
        [.. App.FindByRole(SemanticsRole.ListItem).Where(e => App.AccessibilityOf(e).Name!.StartsWith(title + ", ", StringComparison.Ordinal))];

    public Element Item(string title) => Items(title)[0];

    // The heading of a group.
    public Element Group(string name) =>
        App.FindByRole(SemanticsRole.Group).First(e => App.AccessibilityOf(e).Name?.StartsWith(name + ",", StringComparison.Ordinal) == true);

    public Rect[] Boxes(string title) => [.. Items(title).Select(e => App.AccessibilityOf(e).Bounds)];

    public Rect BoxOf(string title) => Assert.Single(Boxes(title));

    // Where a text is drawn, which may be none of assistive technology's.
    public Rect TextOf(string text) =>
        App.Tree.WindowBoxOf(
            Descendants(App.Tree.Nodes.GetRef(Before.Node).Parent).First(node => App.Tree.Nodes.GetRef(node).Text?.Text.ToString() == text)
        );

    public string Focused() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Name ?? string.Empty;

    // The first text of the name of the list the focus is in for assistive technology.
    public string RowOfFocus() => App.AccessibilityTree().Find(App.Tree.MainWindow.Focus.Focused)?.Parent?.Name?.Split(',')[0] ?? string.Empty;

    public string Press(Key key, KeyModifiers with = KeyModifiers.None)
    {
        _ = App.Keyboard.Press(key, with);
        _ = App.PumpAndSettle();
        return Focused();
    }

    public void Wheel(float x, float y)
    {
        Scroll.ScrollTo(Scroll.OffsetValue - new Vector2(x, y));
        _ = App.PumpAndSettle();
    }

    public ValueTask DisposeAsync()
    {
        _ = App.PumpAndSettle();
        return App.DisposeAsync();
    }

    private IEnumerable<Handle<UiNode>> Descendants(Handle<UiNode> node)
    {
        yield return node;
        for (Handle<UiNode> child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
        {
            foreach (Handle<UiNode> one in Descendants(child))
            {
                yield return one;
            }
        }
    }
}
