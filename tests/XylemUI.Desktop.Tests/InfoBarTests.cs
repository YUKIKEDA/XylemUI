using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The info bar (row B6, design §13.1, "The status and notification group", "InfoBar") in a headless window: the role and the live
// setting of each severity, the name folded from the title and the message, the room it takes open and closed, the close button, the
// parts its panel lays out, and the checks of its arguments. Each bar is the first child of a column with a gap of 10, before a box
// of 100 × 20.
// The title and the message are text, which needs HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in
// XylemUI.Primitives.Tests, which CI runs on Linux and macOS.
public sealed class InfoBarTests
{
    /// <summary>
    /// An informational and a successful info bar are statuses, read politely; one with a warning and one with an error are alerts,
    /// read at once; each is named by the text of its title and its message, and the action and the close button stay nodes of their
    /// own (design §13.1, "InfoBar"; decisions of the 11th round and question 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each severity, an open info bar with the title "Saved", the message "All files are on the disk.", and an action "Undo".
    ///
    /// Steps:
    /// - Read the bar's role, live setting, name, and count of children, and find the buttons under it.
    ///
    /// Expected:
    /// - Status and Polite for Informational and Success; Alert and Assertive for Warning and Error; each named
    ///   "Saved All files are on the disk.", with two children, the buttons "Undo" and "Close".
    /// </remarks>
    /// <param name="severity">The severity.</param>
    /// <param name="role">The role expected.</param>
    /// <param name="live">The live setting expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(InfoSeverity.Informational, SemanticsRole.Status, SemanticsLive.Polite)]
    [InlineData(InfoSeverity.Success, SemanticsRole.Status, SemanticsLive.Polite)]
    [InlineData(InfoSeverity.Warning, SemanticsRole.Alert, SemanticsLive.Assertive)]
    [InlineData(InfoSeverity.Error, SemanticsRole.Alert, SemanticsLive.Assertive)]
    public async Task Severity_ChoosesTheRoleAndTheLiveSetting_AndTheNameIsTheText(InfoSeverity severity, SemanticsRole role, SemanticsLive live)
    {
        await using Scene scene = await Scene.StartAsync(
            Signal.Create(true),
            new InfoBarContent("Saved")
            {
                Message = "All files are on the disk.",
                Severity = severity,
                Action = () => Button("Undo", static () => { }),
            }
        );

        AccessibilityNodeInfo read = scene.Read();

        Assert.Equal((role, live, "Saved All files are on the disk.", 2), (read.Role, read.Live, read.Name, read.ChildCount));
        Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "Undo"));
        Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "Close"));
    }

    /// <summary>
    /// A closed info bar takes no room, not even the gap, and is not in the accessibility tree; opened, it takes its room and its
    /// node is added; closed again, it gives the room back (design §13.1, "InfoBar").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed info bar "Offline" with no message, whose panel is a box of 200 × 30 holding the parts.
    ///
    /// Steps:
    /// - Read the top of the box after it and look for a Status; open the bar and read both again; close it and read the top again.
    ///
    /// Expected:
    /// - 0 and no Status; then 40 (30 and the gap) and one Status "Offline"; then 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Closed_TakesNoRoom_AndOpeningAddsItsNode()
    {
        Signal<bool> isOpen = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(
            isOpen,
            new InfoBarContent("Offline"),
            new InfoBarOptions { Panel = static parts => Row(parts.Title, parts.CloseButton!.Value).Width(200).Height(30) }
        );
        float closedTop = scene.AfterTop();
        int closedFound = scene.App.FindByRole(SemanticsRole.Status).Count;

        isOpen.Set(true);
        _ = scene.App.PumpAndSettle();
        float openTop = scene.AfterTop();
        IReadOnlyList<Element> openFound = scene.App.FindByRole(SemanticsRole.Status, "Offline");

        isOpen.Set(false);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0f, 0), (closedTop, closedFound));
        Assert.Equal(40f, openTop);
        Assert.Single(openFound);
        Assert.Equal(0f, scene.AfterTop());
    }

    /// <summary>
    /// The close button, named Close, writes false to the open signal, pressed by the pointer or by Enter while it holds the focus;
    /// the bar then leaves the layout and the focus is empty (design §13.1, "InfoBar"; design §7, "外す・隠す・Disabled にする").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open info bar "Offline" whose panel gives the close button a size of 20 × 20.
    ///
    /// Steps:
    /// - Click the close button and read the signal and the bar's layout; open it again, focus the close button, press Enter, and
    ///   read the signal, the layout, and whether the button holds the focus.
    ///
    /// Expected:
    /// - The button's name "Close"; false and hidden after the click; false, hidden, and no focus after Enter.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CloseButton_ClosesTheBar_ByPointerAndByKey()
    {
        Signal<bool> isOpen = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(
            isOpen,
            new InfoBarContent("Offline"),
            new InfoBarOptions { Panel = static parts => Row(parts.Title, parts.CloseButton!.Value.Width(20).Height(20)) }
        );
        Element close = scene.Parts.CloseButton!.Value;
        string? name = scene.App.AccessibilityOf(close).Name;

        scene.App.Pointer.Click(close);
        _ = scene.App.PumpAndSettle();
        (bool, bool) clicked = (isOpen.Peek(), scene.Hidden());

        isOpen.Set(true);
        _ = scene.App.PumpAndSettle();
        bool focused = scene.App.Focus(close);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("Close", name);
        Assert.Equal((false, true), clicked);
        Assert.True(focused);
        Assert.Equal((false, true, false), (isOpen.Peek(), scene.Hidden(), scene.App.Tree.Focus.Focused == close.Node));
    }

    /// <summary>
    /// An info bar that cannot be closed gives its panel no close button and has no Close node; one with no message and no action
    /// gives none of them; the default panel puts the title, the message, the action, and the close button in a row, in that order
    /// (design §13.1, "InfoBar"; WinUI's IsClosable).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An info bar "Offline" that cannot be closed; one "Saved" with the message "Done" and an action, with the default panel.
    ///
    /// Steps:
    /// - Read the parts given to the first panel and look for a Close button; read the children of the second's row, in order, and the bar's name.
    ///
    /// Expected:
    /// - No message, no action, no close button, the severity Informational, and no Close node; the second's row holds four
    ///   children, the two texts first, whose folded name reads the title before the message, then the action and the close
    ///   button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Parts_AreTheOnesGiven_AndTheDefaultPanelIsARow()
    {
        InfoBarParts parts;
        int closeNodes;
        await using (
            Scene scene = await Scene.StartAsync(
                Signal.Create(true),
                new InfoBarContent("Offline") { IsClosable = false },
                new InfoBarOptions { Panel = static parts => Row(parts.Title) }
            )
        )
        {
            parts = scene.Parts;
            closeNodes = scene.App.FindByRole(SemanticsRole.Button, "Close").Count;
        }

        Element action = default;
        HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                InfoBar(
                    Signal.Create(true),
                    new InfoBarContent("Saved") { Message = "Done", Action = () => action = Button("Undo", static () => { }) }
                )
            )
        );
        await using (app)
        {
            _ = app.PumpAndSettle();
            Element close = app.FindByRole(SemanticsRole.Button, "Close")[0];
            Element undo = app.FindByRole(SemanticsRole.Button, "Undo")[0];
            UiTree tree = app.Tree;
            Handle<UiNode> row = tree.Nodes.GetRef(undo.Node).Parent;
            List<Handle<UiNode>> children = [];
            for (Handle<UiNode> child = tree.Nodes.GetRef(row).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                children.Add(child);
            }

            Assert.Equal(4, children.Count);
            Assert.Equal("Saved Done", app.FindByRole(SemanticsRole.Status).Single() is { } bar ? app.AccessibilityOf(bar).Name : null);
            Assert.Equal((action.Node, close.Node), (children[2], children[3]));
        }

        Assert.Equal(
            (false, false, false, InfoSeverity.Informational),
            (parts.Message.HasValue, parts.Action.HasValue, parts.CloseButton.HasValue, parts.Severity)
        );
        Assert.Equal(0, closeNodes);
    }

    /// <summary>
    /// The arguments are checked: a null open signal or content, a content with a null title, and a call outside a scope are refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless window whose root function makes the info bars.
    ///
    /// Steps:
    /// - In the root function, call InfoBar with a null signal, a null content, and a content whose title is null; outside any scope,
    ///   call it with good arguments.
    ///
    /// Expected:
    /// - ArgumentNullException for "isOpen" and "content", ArgumentException for "content", and InvalidOperationException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        List<Exception?> thrown = [];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown.Add(Record.Exception(() => InfoBar(null!, new InfoBarContent("Title"))));
            thrown.Add(Record.Exception(() => InfoBar(Signal.Create(true), null!)));
            thrown.Add(Record.Exception(() => InfoBar(Signal.Create(true), new InfoBarContent(null!))));
            return Box();
        });

        Assert.Equal("isOpen", Assert.IsType<ArgumentNullException>(thrown[0]).ParamName);
        Assert.Equal("content", Assert.IsType<ArgumentNullException>(thrown[1]).ParamName);
        Assert.Equal("content", Assert.IsType<ArgumentException>(thrown[2]).ParamName);
        _ = Assert.Throws<InvalidOperationException>(() => InfoBar(Signal.Create(true), new InfoBarContent("Title")));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element bar, Element after, InfoBarParts parts) => (App, Bar, After, Parts) = (app, bar, after, parts);

        public HeadlessApp App { get; }

        public Element Bar { get; }

        public Element After { get; }

        public InfoBarParts Parts { get; }

        public static async Task<Scene> StartAsync(Signal<bool> isOpen, InfoBarContent content, InfoBarOptions? options = null)
        {
            Element bar = default;
            Element after = default;
            InfoBarParts parts = default;
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                Func<InfoBarParts, Element>? panel = options?.Panel;
                bar = InfoBar(
                    isOpen,
                    content,
                    new InfoBarOptions
                    {
                        Panel = given =>
                        {
                            parts = given;
                            return panel is { } made ? made(given) : DefaultPanel(given);
                        },
                    }
                );
                after = Box().Width(100).Height(20);
                return Column(bar, after).Gap(10).AlignItems(AlignItems.FlexStart);
            });
            _ = app.PumpAndSettle();
            return new Scene(app, bar, after, parts);
        }

        public AccessibilityNodeInfo Read() => App.AccessibilityOf(Bar);

        public float AfterTop() => App.Tree.Nodes.GetRef(After.Node).Layout.Rect.Y;

        public bool Hidden() => App.Tree.Nodes.GetRef(Bar.Node).Layout.Style.Hidden;

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // The parts in a row, as the info bar's own panel lays them out.
        private static Element DefaultPanel(InfoBarParts parts)
        {
            List<Element> row = [parts.Title];
            foreach (Element? part in new[] { parts.Message, parts.Action, parts.CloseButton })
            {
                if (part is { } given)
                {
                    row.Add(given);
                }
            }

            return Row([.. row]);
        }
    }
}
