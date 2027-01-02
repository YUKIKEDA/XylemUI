using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The parts that write their own places while the developer tools try a value on them (design §12.6, "動いているアプリの値を変えて試す"): the value
// tried is not left as the app's.
public sealed class TriedStyleWritesTests : IDisposable
{
    private static readonly EdgeInsets<LengthPercentage> Tried = EdgeInsets.Px(7, 7, 7, 7);

    public TriedStyleWritesTests() => TriedStyles.SetActive(true);

    public void Dispose() => TriedStyles.SetActive(false);

    /// <summary>
    /// An appointment that moves while a padding is tried on its box has the app's padding again once the tried one is taken away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule with a, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Try the padding 7 on a's box; have the app move a by an hour; take the padding away.
    ///
    /// Expected:
    /// - The box has the padding 7 at its new place, then the padding it had at first at that place.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Appointment_MovedWithATriedPadding_KeepsTheAppsPadding()
    {
        await using ScheduleScene scene = await ScheduleScene.StartAsync([ScheduleScene.At("a", 9, 10)]);
        UiTree tree = scene.App.Tree;
        NodeHandle box = scene.Box("a").Node;
        EdgeInsets<LengthPercentage> before = Shown(tree, box);
        float y = scene.BoxOf("a").Y;

        TryPadding(tree, box);
        scene.Data.Set([ScheduleScene.At("a", 10, 11)]);
        _ = scene.App.PumpAndSettle();
        Assert.Equal(box, scene.Box("a").Node);
        Assert.Equal(y + 48, scene.BoxOf("a").Y, 0.01f);
        Assert.Equal(Tried, Shown(tree, box));

        UndoPadding(tree, box);
        Assert.Equal(before, Shown(tree, box));
    }

    /// <summary>
    /// A popup that hides with its anchor while a padding is tried on its frame has its own padding again once the tried one is taken away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open popup of <see cref="PopupShowMode.Attached"/>, whose anchor is at the top of a 100 high scroll container.
    ///
    /// Steps:
    /// - Try the padding 7 on the popup's frame; scroll the anchor out of view; take the padding away.
    ///
    /// Expected:
    /// - The frame is hidden with the padding 7, then has the padding it had at first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AttachedPopup_HiddenWithATriedPadding_KeepsItsPadding()
    {
        var open = Signal.Create(false);
        var scroll = new ScrollState();
        Element anchor = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            anchor = Box().Width(50).Height(30).Focusable();
            _ = anchor.Popup(open, static () => Box().Width(60).Height(20), new PopupOptions { ShowMode = PopupShowMode.Attached });
            return ScrollView(Column(anchor, Box().Height(400)), scroll).Height(100);
        });
        Assert.True(app.Focus(anchor));
        open.Set(true);
        _ = app.PumpAndSettle();
        NodeHandle frame = Assert.Single(app.Tree.MainWindow.Popups.Opened).Frame;
        EdgeInsets<LengthPercentage> before = Shown(app.Tree, frame);

        TryPadding(app.Tree, frame);
        scroll.ScrollTo(new Vector2(0, 200));
        _ = app.PumpAndSettle();
        Assert.True(app.Tree.Nodes.GetRef(frame).Layout.Style.Hidden);
        Assert.Equal(Tried, Shown(app.Tree, frame));

        UndoPadding(app.Tree, frame);
        Assert.Equal(before, Shown(app.Tree, frame));
        Assert.True(app.Tree.Nodes.GetRef(frame).Layout.Style.Hidden);
        _ = app.PumpAndSettle();
    }

    private static EdgeInsets<LengthPercentage> Shown(UiTree tree, NodeHandle node) => tree.Nodes.GetRef(node).Layout.Style.Padding;

    private static void TryPadding(UiTree tree, NodeHandle node)
    {
        LayoutStyle app = tree.WrittenStyleOf(node);
        tree.Tried.Set(node, StyleSlot.Layout, "Padding", static style => style with { Padding = Tried }, app);
        tree.SetStyle(node, app);
    }

    private static void UndoPadding(UiTree tree, NodeHandle node)
    {
        LayoutStyle app = tree.WrittenStyleOf(node);
        Assert.True(tree.Tried.Unset(node, StyleSlot.Layout, "Padding"));
        tree.SetStyle(node, app);
    }
}
