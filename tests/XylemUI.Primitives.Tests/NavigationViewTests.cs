using System.Globalization;
using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The navigation view's left, compact, and minimal forms (row B5's fourth PR, design §13.1, "The navigation group", "NavigationView")
// in a headless window of 1,200 × 600. Unless a test says otherwise, the main list holds home, docs, a line, a heading, and music;
// docs has d1 and d2, and d2 has d2a; the foot's list holds settings. Each item is a box of 200 × 40 and each content a box of
// 10 × 10. The view sits in a box 500 high, below a focusable box of 50 × 20; the test sets the box's width, 1,100 at first.
public sealed class NavigationViewTests
{
    private const string Menu = "Navigation menu";

    // The items Accessibility_EachHeading_StartsANewSet reads the places of.
    private static readonly string[] SetItems = ["home", "docs", "music", "video", "photos"];

    /// <summary>
    /// The automatic form follows the view's own width: the left form from 1,008 up, the minimal form under 641, and the compact
    /// form between them; a fixed form stays at any width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The automatic view; a second view with the form LeftCompact.
    ///
    /// Steps:
    /// - Set the width to 1,100, 1,008, 1,007, 641, 640, 300, and 1,100 in turn, and read the form the items' look gets after each.
    ///   Set the second view to 1,100 and to 300, and read its form after each.
    ///
    /// Expected:
    /// - Left, Left, LeftCompact, LeftCompact, LeftMinimal, LeftMinimal, Left; LeftCompact twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Mode_Auto_FollowsTheViewsWidth()
    {
        var seen = new List<NavigationViewMode>();
        await using (Scene scene = await Scene.StartAsync())
        {
            foreach (float width in new float[] { 1100, 1008, 1007, 641, 640, 300, 1100 })
            {
                scene.Resize(width);
                seen.Add(scene.Mode);
            }
        }

        var fixedSeen = new List<NavigationViewMode>();
        await using (Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { Mode = NavigationViewMode.LeftCompact }))
        {
            scene.Resize(1100);
            fixedSeen.Add(scene.Mode);
            scene.Resize(300);
            fixedSeen.Add(scene.Mode);
        }

        Assert.Equal(
            [
                NavigationViewMode.Left,
                NavigationViewMode.Left,
                NavigationViewMode.LeftCompact,
                NavigationViewMode.LeftCompact,
                NavigationViewMode.LeftMinimal,
                NavigationViewMode.LeftMinimal,
                NavigationViewMode.Left,
            ],
            seen
        );
        Assert.Equal([NavigationViewMode.LeftCompact, NavigationViewMode.LeftCompact], fixedSeen);
    }

    /// <summary>
    /// The pane takes the open width in the open left form, the strip's in the closed left form and in the compact form, and none in
    /// the minimal form, where the pane's button lies over the content at the view's top left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The automatic view, home selected.
    ///
    /// Steps:
    /// - Read the width of the pane in the view and the left of the content. Press the pane's button and read. Set the width to 800
    ///   and read. Set it to 600 and read, with the left and top of the button.
    ///
    /// Expected:
    /// - 260 and 260; 48 and 48; 48 and 48; 0 and 0, the button at (0, 20).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pane_TakesTheWidthOfItsForm()
    {
        await using Scene scene = await Scene.StartAsync(select: "home");
        var seen = new List<string>();
        void Read() => seen.Add($"{scene.PaneWidth()} {scene.ContentLeft()}");

        Read();
        scene.PressToggle();
        Read();
        scene.Resize(800);
        Read();
        scene.Resize(600);
        Rect toggle = scene.App.AccessibilityOf(scene.Toggle()).Bounds;
        seen.Add($"{scene.PaneWidth()} {scene.ContentLeft()} {toggle.X} {toggle.Y}");

        Assert.Equal(["260 260", "48 48", "48 48", "0 0 0 20"], seen);
    }

    /// <summary>
    /// The open state follows the form (Q21): entering the left form opens the pane unless it was closed by other than a change of
    /// form; the change from the left form to the compact one and every change to the minimal one close it; a change of form does
    /// not mark the pane as closed by the user.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The automatic view at 1,100.
    ///
    /// Steps:
    /// - Read the open state. Set 800, then 1,100, reading after each. Press the pane's button and read. Set 800 and 1,100 and read.
    ///   Press the button and read. Set 600, then 1,100, reading after each.
    ///
    /// Expected:
    /// - True; false, true; false; false; true; false, true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PaneOpen_FollowsTheForm_UnlessTheUserClosedIt()
    {
        var open = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { PaneOpen = open });
        var seen = new List<bool> { open.Get() };

        scene.Resize(800);
        seen.Add(open.Get());
        scene.Resize(1100);
        seen.Add(open.Get());
        scene.PressToggle();
        seen.Add(open.Get());
        scene.Resize(800);
        scene.Resize(1100);
        seen.Add(open.Get());
        scene.PressToggle();
        seen.Add(open.Get());
        scene.Resize(600);
        seen.Add(open.Get());
        scene.Resize(1100);
        seen.Add(open.Get());

        Assert.Equal([true, false, true, false, false, true, false, true], seen);
    }

    /// <summary>
    /// The app's false closes the pane as the user's close does, so entering the left form keeps it closed; the app's true opens it
    /// and clears the mark.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The automatic view at 800 with the open state false.
    ///
    /// Steps:
    /// - Set 1,100 and read the open state. Write true and read. Set 800 and 1,100 and read. Write false; set 800 and 1,100 and read.
    ///
    /// Expected:
    /// - False; true; true; false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PaneOpen_AppsFalse_KeepsTheLeftFormClosed()
    {
        var open = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { PaneOpen = open }, width: 800);
        var seen = new List<bool>();

        scene.Resize(1100);
        seen.Add(open.Get());
        open.Set(true);
        _ = scene.App.PumpAndSettle();
        seen.Add(open.Get());
        scene.Resize(800);
        scene.Resize(1100);
        seen.Add(open.Get());
        open.Set(false);
        _ = scene.App.PumpAndSettle();
        scene.Resize(800);
        scene.Resize(1100);
        seen.Add(open.Get());

        Assert.Equal([false, true, true, false], seen);
    }

    /// <summary>
    /// In the compact form the pane's button opens the pane in a modal drawer; Esc and a press on the backdrop close it and mark the
    /// pane as closed by the user, so the left form keeps it closed. The button reads whether the pane is open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The automatic view at 800.
    ///
    /// Steps:
    /// - Press the pane's button; read the open state, the dialog and whether it is modal, the panes, and whether the drawer's button
    ///   reads as expanded. Press Esc; read the open state, the dialogs, and whether the strip's button reads as expanded. Press the button; click (1,150,
    ///   300) on the backdrop; read the open state and the dialogs. Set 1,100 and read the open state.
    ///
    /// Expected:
    /// - Open, one modal dialog, the drawer's pane alone (the strip is behind it), expanded; closed, no dialog, collapsed; closed, no dialog; closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_OpensInTheCompactForm_AndEscAndTheBackdropCloseIt()
    {
        var open = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { PaneOpen = open }, width: 800);

        scene.PressToggle();
        bool opened = open.Get();
        Element dialog = Assert.Single(scene.App.FindByRole(SemanticsRole.Dialog));
        bool modal = scene.App.AccessibilityOf(dialog).States.HasFlag(SemanticsStates.Modal);
        int panes = scene.App.FindByRole(SemanticsRole.Navigation).Count;
        bool? openState = scene.App.AccessibilityOf(scene.Toggle()).IsExpanded;
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        (bool, int, bool?) afterEsc = (open.Get(), scene.Dialogs(), scene.App.AccessibilityOf(scene.Toggle()).IsExpanded);
        scene.PressToggle();
        scene.App.Pointer.Click(1150, 300);
        _ = scene.App.PumpAndSettle();
        (bool, int) afterBackdrop = (open.Get(), scene.Dialogs());
        scene.Resize(1100);

        Assert.True(opened);
        Assert.True(modal);
        Assert.Equal(1, panes);
        Assert.True(openState);
        Assert.Equal((false, 0, (bool?)false), afterEsc);
        Assert.Equal((false, 0), afterBackdrop);
        Assert.False(open.Get());
    }

    /// <summary>
    /// The pane the user opens or closes is announced, by its button in the left form and in the drawer's, by Esc, and by Enter on its
    /// splitter; a write of the app's, a change of form, and the choice of an item in the drawer are not (design §4.4.1,
    /// "命令で読ませる口", the table of the parts' scenes).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The automatic view at 1,100, resizable, its pane open; a second between the steps.
    ///
    /// Steps:
    /// - Press the pane's button twice; press Enter on the splitter; set the open signal to true and to false; set 800; press the
    ///   button and Esc; press the button and choose the item home; focus the button and press Enter.
    ///
    /// Expected:
    /// - closed, opened; closed; nothing; nothing; opened, closed; opened alone; opened. Each is important.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ThePaneTheUserOpensOrCloses_IsAnnounced()
    {
        var open = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { PaneOpen = open, Resizable = true });
        var said = new List<string>();
        int read = 0;
        void Take()
        {
            _ = scene.App.PumpAndSettle();
            scene.App.Pump(TimeSpan.FromSeconds(1));
            said.Add(string.Join(" ", scene.App.Announcements.Skip(read).Select(static one => one.Message.Split(' ')[^1]).DefaultIfEmpty("none")));
            read = scene.App.Announcements.Count;
        }

        scene.PressToggle();
        Take();
        scene.PressToggle();
        Take();
        _ = scene.App.Focus(Assert.Single(scene.App.FindByRole(SemanticsRole.Separator)));
        _ = scene.App.Keyboard.Press(Key.Enter);
        Take();
        open.Set(true);
        Take();
        open.Set(false);
        scene.Resize(800);
        Take();
        scene.PressToggle();
        Take();
        _ = scene.App.Keyboard.Press(Key.Escape);
        Take();
        scene.PressToggle();
        Take();
        scene.Click("home");
        Take();
        bool chosen = !open.Get();
        Element button = scene.Toggle();
        _ = scene.App.Focus(button);
        _ = scene.App.Keyboard.Press(Key.Enter);
        Take();

        Assert.True(chosen);
        Assert.Equal(["closed", "opened", "closed", "none", "none", "opened", "closed", "opened", "none", "opened"], said);
        Assert.Equal(new HeadlessAnnouncement("Navigation pane closed", AnnouncePriority.Important), scene.App.Announcements[0]);
        Assert.All(scene.App.Announcements, static one => Assert.Equal(AnnouncePriority.Important, one.Priority));
    }

    /// <summary>
    /// In the drawer an item with children opens and keeps the drawer open, and an item with no children is selected and closes the
    /// drawer; in the minimal form the button over the content opens the drawer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The automatic view at 600, the minimal form.
    ///
    /// Steps:
    /// - Press the pane's button; click docs in the drawer; read the selection, the open items, and the open state. Click d1 and
    ///   read.
    ///
    /// Expected:
    /// - docs, {docs}, open; d1, {docs}, closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drawer_ItemWithNoChildren_ClosesIt()
    {
        var open = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { PaneOpen = open }, width: 600);
        var seen = new List<string>();

        scene.PressToggle();
        scene.Click("docs");
        seen.Add($"{scene.Selected.Get()} {scene.OpenText()} {open.Get()}");
        scene.Click("d1");
        seen.Add($"{scene.Selected.Get()} {scene.OpenText()} {open.Get()}");

        Assert.Equal(["docs {docs} True", "d1 {docs} False"], seen);
    }

    /// <summary>
    /// While the pane is closed to the strip, an item at the top with children shows them in a flyout beside it: an item with
    /// children opens in the flyout and keeps it open, an item with no children selected in it closes it, one SelectsOnInvoked refuses
    /// keeps it open (WinUI's CloseFlyoutIfRequired runs only after a selection, NavigationView.cpp lines 1127 to 1130), and opening
    /// the pane closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The automatic view at 1,100 whose SelectsOnInvoked refuses d1, the pane closed by its button.
    ///
    /// Steps:
    /// - Click docs; read the selection, the dialogs (a flyout is a dialog that is not modal), whether docs reads as expanded, and
    ///   the nodes that name the flyout. Click d2 in the flyout; read the open items and the dialogs. Click d1; read the selection and the dialogs. Click d2a; read
    ///   the selection and the dialogs. Click docs again, press the pane's button, and read the dialogs.
    ///
    /// Expected:
    /// - docs, 1, expanded, the flyout named by the item docs (not by the box around it that anchors it; PR #1443); {d2}, 1; still
    ///   d2, 1; d2a, 0; 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Strip_ShowsTheChildrenOfATopItem_InAFlyout()
    {
        await using Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { SelectsOnInvoked = static s => s != "d1" });
        scene.PressToggle();
        var seen = new List<string>();

        scene.Click("docs");
        seen.Add($"{scene.Selected.Get()} {scene.Dialogs()} {scene.App.AccessibilityOf(scene.Item("docs")).IsExpanded}");
        IReadOnlyList<Element> namedBy = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Dialog))).LabelledBy;
        Element docs = scene.Item("docs");
        scene.Click("d2");
        seen.Add($"{scene.OpenText()} {scene.Dialogs()}");
        scene.Click("d1");
        seen.Add($"{scene.Selected.Get()} {scene.Dialogs()}");
        scene.Click("d2a");
        seen.Add($"{scene.Selected.Get()} {scene.Dialogs()}");
        scene.Click("docs");
        scene.PressToggle();
        seen.Add($"{scene.Dialogs()}");

        Assert.Equal(["docs 1 True", "{d2} 1", "d2 1", "d2a 0", "0"], seen);
        Assert.Equal([docs], namedBy);
    }

    /// <summary>
    /// A press selects an item and opens or closes one with children; an item SelectsOnInvoked refuses only opens and closes; an item
    /// that IsEnabled refuses takes no press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100 whose SelectsOnInvoked refuses docs and whose IsEnabled refuses music, home selected.
    ///
    /// Steps:
    /// - Click docs, then docs, reading the selection and the open items after each. Click docs and d1 and read. Click music and
    ///   read.
    ///
    /// Expected:
    /// - home {docs}; home {}; d1 {docs}; d1 {docs}.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_SelectsAndOpens_AsTheOptionsSay()
    {
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string> { SelectsOnInvoked = s => s != "docs", IsEnabled = s => s != "music" },
            select: "home"
        );
        var seen = new List<string>();
        void Read() => seen.Add($"{scene.Selected.Get()} {scene.OpenText()}");

        scene.Click("docs");
        Read();
        scene.Click("docs");
        Read();
        scene.Click("docs");
        scene.Click("d1");
        Read();
        scene.Click("music");
        Read();

        Assert.Equal(["home {docs}", "home {}", "d1 {docs}", "d1 {docs}"], seen);
    }

    /// <summary>
    /// The selection may be none, which shows no content; each content is made the first time its item is selected and kept after;
    /// a selected key that leaves the items makes the selection none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100 with nothing selected.
    ///
    /// Steps:
    /// - Read the contents shown. Select home, music, home, and d2a, which is under closed items, settling after each; read the
    ///   contents made and shown. Take d2a out of d2's children and read the selection and the contents shown.
    ///
    /// Expected:
    /// - None shown; home, music, and d2a made once each, d2a shown; no selection, none shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Content_IsMadeOnce_AndARemovedKeySelectsNone()
    {
        await using Scene scene = await Scene.StartAsync();
        string first = scene.ShownContent();
        foreach (string key in new[] { "home", "music", "home", "d2a" })
        {
            scene.Selected.Set(key);
            _ = scene.App.PumpAndSettle();
        }

        string made = string.Join(' ', scene.ContentMade.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}:{p.Value}"));
        string shown = scene.ShownContent();
        scene.Children["d2"].Set([]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(string.Empty, first);
        Assert.Equal("d2a:1 home:1 music:1", made);
        Assert.Equal("d2a", shown);
        Assert.Null(scene.Selected.Get());
        Assert.Equal(string.Empty, scene.ShownContent());
    }

    /// <summary>
    /// The highest ancestor of the selected item whose children are not shown shows the selection and reads as the current page, so
    /// in the strip it is the item at the top; once every ancestor is open, the selected item alone reads as current.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, d2a selected, nothing open.
    ///
    /// Steps:
    /// - Read the items whose look shows the selection of a child and the items in view read as current. Open docs and read. Open d2
    ///   and read. Press the pane's button and read.
    ///
    /// Expected:
    /// - docs / docs; d2 / d2; nothing / d2a; docs / docs.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ChildSelected_ShowsOnTheHighestHiddenAncestor()
    {
        await using Scene scene = await Scene.StartAsync(select: "d2a");
        var seen = new List<string> { scene.IndicatorText() };

        scene.Expanded.Set(new HashSet<string> { "docs" });
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.IndicatorText());
        scene.Expanded.Set(new HashSet<string> { "docs", "d2" });
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.IndicatorText());
        scene.PressToggle();
        seen.Add(scene.IndicatorText());

        Assert.Equal(["docs / docs", "d2 / d2", " / d2a", "docs / docs"], seen);
    }

    /// <summary>
    /// Tab stops once in each list, at the selected item; the up and down arrows move the focus alone among the items in view, past
    /// headings, lines, and items that cannot be chosen, and stop at the ends; Home and End go to the ends; the arrows with Shift do
    /// nothing here.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100 whose IsEnabled refuses music, docs open, d1 selected; the focus on the box above the view.
    ///
    /// Steps:
    /// - Press Tab, Tab, Down, Down, Up, Home, End, Shift+Up, Tab, Shift+Tab, Shift+Tab, and Shift+Tab, reading the focused node
    ///   after each; read the selection.
    ///
    /// Expected:
    /// - The pane's button, d1, d2, d2, d1, home, d2, d2, settings, d1, the button, the box; d1 still selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheFocusAlone_AndStopAtTheEnds()
    {
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string> { IsEnabled = s => s != "music" },
            select: "d1",
            open: ["docs"]
        );
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        string[] seen = scene.Keys(
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Up, KeyModifiers.None),
            (Key.Home, KeyModifiers.None),
            (Key.End, KeyModifiers.None),
            (Key.Up, KeyModifiers.Shift),
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.Shift),
            (Key.Tab, KeyModifiers.Shift),
            (Key.Tab, KeyModifiers.Shift)
        );

        Assert.Equal(["button", "d1", "d2", "d2", "d1", "home", "d2", "d2", "settings", "d1", "button", "before"], seen);
        Assert.Equal("d1", scene.Selected.Get());
    }

    /// <summary>
    /// Tab enters a list with nothing selected at its first item, after the pane's button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100 with nothing selected; the focus on the box above the view.
    ///
    /// Steps:
    /// - Press Tab twice, reading the focused node after each.
    ///
    /// Expected:
    /// - The pane's button, then home.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_WithNothingSelected_EntersAtTheFirstItem()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["button", "home"], scene.Keys((Key.Tab, KeyModifiers.None), (Key.Tab, KeyModifiers.None)));
    }

    /// <summary>
    /// Enter and Space invoke the focused item as a press does: they select it, and open or close it when it has children.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, home selected, the focus on docs.
    ///
    /// Steps:
    /// - Press Enter and read the selection and the open items. Press Space and read. Press Down and Space and read.
    ///
    /// Expected:
    /// - docs {docs}; docs {}; music {}.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EnterAndSpace_InvokeTheFocusedItem()
    {
        await using Scene scene = await Scene.StartAsync(select: "home");
        _ = scene.App.Focus(scene.Item("docs"));
        _ = scene.App.PumpAndSettle();
        var seen = new List<string>();
        void Press(Key key)
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
        }

        Press(Key.Enter);
        seen.Add($"{scene.Selected.Get()} {scene.OpenText()}");
        Press(Key.Space);
        seen.Add($"{scene.Selected.Get()} {scene.OpenText()}");
        Press(Key.Down);
        Press(Key.Space);
        seen.Add($"{scene.Selected.Get()} {scene.OpenText()}");

        Assert.Equal(["docs {docs}", "docs {}", "music {}"], seen);
    }

    /// <summary>
    /// Assistive technology reads the pane as navigation named "Navigation menu"; the lists at the top as lists, and the children and
    /// each heading's run as groups, each with its count of items; each item as a list item with its level and place, selected or not, expandable and
    /// expanded when it has children, and the current page when selected; a heading as a heading of level 3; and no line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, docs open, d1 selected.
    ///
    /// Steps:
    /// - Read the nodes of the roles Navigation, List, Group (but the focusable box above the view), ListItem, Heading, and
    ///   Separator, and the values of docs, d1, d2, and music.
    ///
    /// Expected:
    /// - One navigation named "Navigation menu"; lists of 2 (home and docs, before the heading) and 1; groups of 2 (docs's
    ///   children) and 1 (the heading's run); six list items; one heading of level 3; no separator. docs: level 1, place 2, not
    ///   selected, expanded, not current. d1: level 2, place 1, selected, not expandable, the current page. d2: level 2, place 2,
    ///   collapsed. music: level 1, place 1 in its heading's run, not expandable.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsTheRolesAndStates()
    {
        await using Scene scene = await Scene.StartAsync(select: "d1", open: ["docs"]);
        HeadlessApp app = scene.App;

        Element navigation = Assert.Single(app.FindByRole(SemanticsRole.Navigation));
        int[] lists = [.. app.FindByRole(SemanticsRole.List).Select(l => app.AccessibilityOf(l).SizeOfSet)];
        int[] groups = [.. app.FindByRole(SemanticsRole.Group).Where(g => g.Node != scene.Before.Node).Select(g => app.AccessibilityOf(g).SizeOfSet)];
        int items = app.FindByRole(SemanticsRole.ListItem).Count;
        Element heading = Assert.Single(app.FindByRole(SemanticsRole.Heading));
        AccessibilityNodeInfo docs = app.AccessibilityOf(scene.Item("docs"));
        AccessibilityNodeInfo d1 = app.AccessibilityOf(scene.Item("d1"));
        AccessibilityNodeInfo d2 = app.AccessibilityOf(scene.Item("d2"));
        AccessibilityNodeInfo music = app.AccessibilityOf(scene.Item("music"));

        Assert.Equal(Menu, app.AccessibilityOf(navigation).Name);
        Assert.Equal([2, 1], lists);
        Assert.Equal([2, 1], groups);
        Assert.Equal(6, items);
        Assert.Equal(3, app.AccessibilityOf(heading).Level);
        Assert.Empty(app.FindByRole(SemanticsRole.Separator));
        Assert.Equal(
            (1, 2, SemanticsStates.Selectable, (bool?)true, SemanticsCurrent.None),
            (docs.Level, docs.PositionInSet, docs.States, docs.IsExpanded, docs.Current)
        );
        Assert.Equal(
            (2, 1, SemanticsStates.Selectable | SemanticsStates.Selected, (bool?)null, SemanticsCurrent.Page),
            (d1.Level, d1.PositionInSet, d1.States, d1.IsExpanded, d1.Current)
        );
        Assert.Equal((2, 2, (bool?)false), (d2.Level, d2.PositionInSet, d2.IsExpanded));
        Assert.Equal((1, 1, (bool?)null), (music.Level, music.PositionInSet, music.IsExpanded));
    }

    /// <summary>
    /// Each heading starts a new set: assistive technology counts the places and the number of the items that can be chosen in the
    /// run before the first heading and in each heading's run apart, past lines (WinUI's GetPositionOrSetCountHelper,
    /// NavigationViewItemAutomationPeer.cpp lines 279 to 310).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100 whose main list holds home, docs, a heading, music, a line, video, a second heading, and photos.
    ///
    /// Steps:
    /// - Read the count of the list and of each group in the tree's order, and the place of each item.
    ///
    /// Expected:
    /// - The list 2, the groups 2 (music and video) and 1 (photos); home 1, docs 2, music 1, video 2, photos 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_EachHeading_StartsANewSet()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Roots.Set(["home", "docs", "head", "music", "line", "video", "head2", "photos"]);
        _ = scene.App.PumpAndSettle();
        HeadlessApp app = scene.App;

        int list = app.AccessibilityOf(app.FindByRole(SemanticsRole.List)[0]).SizeOfSet;
        int[] groups = [.. app.FindByRole(SemanticsRole.Group).Where(g => g.Node != scene.Before.Node).Select(g => app.AccessibilityOf(g).SizeOfSet)];
        int[] places = [.. SetItems.Select(k => app.AccessibilityOf(scene.Item(k)).PositionInSet)];

        Assert.Equal(2, list);
        Assert.Equal([2, 1], groups);
        Assert.Equal([1, 2, 1, 2, 1], places);
    }

    /// <summary>
    /// A key given twice leaves the later item out with the items under it, when the view draws as when it reads the items, and each
    /// change that gives one reports once to ErrorReporting (design §13.1, "NavigationView", as row B4's tree does with question 42).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, docs open.
    ///
    /// Steps:
    /// - Set the main list to home, docs, music, home, and docs; read the reports, the items read as list items, the list's count,
    ///   and whether docs is still the node it was. Settle again and read the reports.
    ///
    /// Expected:
    /// - One report; home, docs, d1, d2, music, and settings once each; the count 3; the same docs; no report more.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Key_GivenTwice_LeavesTheLaterItemOut()
    {
        bool? debug = ErrorReporting.DebugMode;
        ErrorReporting.DebugMode = false;
        try
        {
            await using Scene scene = await Scene.StartAsync(open: ["docs"]);
            HeadlessApp app = scene.App;
            NodeHandle docs = scene.Item("docs").Node;
            scene.Roots.Set(["home", "docs", "music", "home", "docs"]);
            _ = app.PumpAndSettle();

            int reports = app.TakeExceptions().Count;
            string[] items = [.. app.FindByRole(SemanticsRole.ListItem).Select(e => scene.KeyOf(e)).Order(StringComparer.Ordinal)];
            int count = app.AccessibilityOf(app.FindByRole(SemanticsRole.List)[0]).SizeOfSet;
            bool same = scene.Item("docs").Node == docs;
            _ = app.PumpAndSettle();

            Assert.Equal(1, reports);
            Assert.Equal(["d1", "d2", "docs", "home", "music", "settings"], items);
            Assert.Equal(3, count);
            Assert.True(same);
            Assert.Empty(app.TakeExceptions());
        }
        finally
        {
            ErrorReporting.DebugMode = debug;
        }
    }

    /// <summary>
    /// A later item of a key given twice is left out with the items under it, also when the first item of its key has none; the
    /// selection and the content belong to the first item of the key; a key of the main list given again in the foot's list leaves
    /// the foot's item out (design §13.1, "NavigationView").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100 whose key is an item's text up to "~". The main list holds home, music, home~again, and music~kids, which
    ///   has the child m1 while music has none; the foot's list holds settings and home~foot; music is open; home is selected.
    ///
    /// Steps:
    /// - Read the reports, the items read as list items, the two lists' counts, whether the item home is selected, and the contents
    ///   made and shown.
    ///
    /// Expected:
    /// - One report; home, music, and settings once each, and no m1; the counts 2 and 1; home selected; the content of home made
    ///   once, from the item home, and shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Key_GivenTwice_LeavesTheLatersDescendantsOut_AndSelectsTheFirst()
    {
        bool? debug = ErrorReporting.DebugMode;
        ErrorReporting.DebugMode = false;
        try
        {
            await using Scene scene = await Scene.StartAsync(
                select: "home",
                open: ["music"],
                key: static s => s.Split('~')[0],
                roots: ["home", "music", "home~again", "music~kids"],
                footer: ["settings", "home~foot"],
                children: new() { ["music~kids"] = Signal.Create<IReadOnlyList<string>>(["m1"]) }
            );
            HeadlessApp app = scene.App;

            int reports = app.TakeExceptions().Count;
            string[] items = [.. app.FindByRole(SemanticsRole.ListItem).Select(e => scene.KeyOf(e)).Order(StringComparer.Ordinal)];
            int[] counts = [.. app.FindByRole(SemanticsRole.List).Select(l => app.AccessibilityOf(l).SizeOfSet)];
            SemanticsStates home = app.AccessibilityOf(scene.Item("home")).States;
            string made = string.Join(' ', scene.ContentMade.Select(p => $"{p.Key}:{p.Value}"));

            Assert.Equal(1, reports);
            Assert.Equal(["home", "music", "settings"], items);
            Assert.Equal([2, 1], counts);
            Assert.Equal(SemanticsStates.Selected, home & SemanticsStates.Selected);
            Assert.Equal("home:1", made);
            Assert.Equal("home", scene.ShownContent());
        }
        finally
        {
            ErrorReporting.DebugMode = debug;
        }
    }

    /// <summary>
    /// With Resizable, a splitter between the open pane and the content of the left form changes the pane's width, no narrower than
    /// the strip; the closed pane has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, Resizable, its pane length 260.
    ///
    /// Steps:
    /// - Focus the one splitter; press Right; read the pane length and the pane's width. Press Home and read the pane length. Press
    ///   the pane's button; read the splitters and the pane's width. Set 800 and read.
    ///
    /// Expected:
    /// - 270 and 270; 48; none and 48; none and 48.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Resizable_SplitterChangesTheOpenPanesWidth()
    {
        var length = Signal.Create(260d);
        await using Scene scene = await Scene.StartAsync(new NavigationViewOptions<string, string> { Resizable = true, PaneLength = length });
        var seen = new List<string>();

        _ = scene.App.Focus(Assert.Single(scene.App.FindByRole(SemanticsRole.Separator)));
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        seen.Add($"{length.Get()} {scene.PaneWidth()}");
        _ = scene.App.Keyboard.Press(Key.Home);
        _ = scene.App.PumpAndSettle();
        seen.Add($"{length.Get()}");
        scene.PressToggle();
        seen.Add($"{scene.App.FindByRole(SemanticsRole.Separator).Count} {scene.PaneWidth()}");
        scene.Resize(800);
        seen.Add($"{scene.App.FindByRole(SemanticsRole.Separator).Count} {scene.PaneWidth()}");

        Assert.Equal(["270 270", "48", "0 48", "0 48"], seen);
    }

    /// <summary>
    /// A content wider than the view does not press the pane: the open pane of the left form keeps its width, and the compact strip
    /// its own, after a press of the pane's button and after a change of form, with or without the splitter (Issue #2098).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, with or without Resizable (its pane length 260), whose contents are 2,000 wide; home is selected.
    ///
    /// Steps:
    /// - Read the pane's width. Press the pane's button and read; press it again and read. Set the view to 800 and read; set it to
    ///   1,100 and read.
    ///
    /// Expected:
    /// - 260, 48, 260, 48, 260.
    /// </remarks>
    /// <param name="resizable">Whether the view has the splitter.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WideContent_DoesNotPressThePane(bool resizable)
    {
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string> { Resizable = resizable, PaneLength = resizable ? Signal.Create(260d) : null }
        );
        scene.ContentWidth = 2000;
        scene.Selected.Set("home");
        _ = scene.App.PumpAndSettle();
        var seen = new List<int> { scene.PaneWidth() };

        scene.PressToggle();
        seen.Add(scene.PaneWidth());
        scene.PressToggle();
        seen.Add(scene.PaneWidth());
        scene.Resize(800);
        seen.Add(scene.PaneWidth());
        scene.Resize(1100);
        seen.Add(scene.PaneWidth());

        Assert.Equal([260, 48, 260, 48, 260], seen);
    }

    /// <summary>
    /// The options refuse a form that is not one and a width or threshold that is negative or not finite.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with the form 9, and with each threshold and pane length at -1 and at NaN.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    [Fact]
    public void Options_RefuseAnUndefinedModeAndABadWidth()
    {
        var options = new NavigationViewOptions<string, string>();
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => options with { Mode = (NavigationViewMode)9 });
        foreach (double bad in new[] { -1, double.NaN })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => options with { CompactModeThreshold = bad });
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => options with { ExpandedModeThreshold = bad });
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => options with { OpenPaneLength = bad });
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => options with { CompactPaneLength = bad });
        }
    }

    /// <summary>
    /// The arrows, a selection between items whose content is made, and the pane's open and close in the left form allocate nothing
    /// in the steady state (design §13.1, "測ること", item 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The view at 1,100, docs open, the content of music and home made, home selected and focused; warmed up with 100 rounds of
    ///   the steps.
    ///
    /// Steps:
    /// - In the windows of <c>PerformanceAssert.DoesNotAllocate</c>: 1,000 presses of Down and Up in turn; 1,000 writes of music and
    ///   home in turn to the selection; 1,000 writes of false and true in turn to the open state; each settled.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ArrowsSelectionAndOpenClose_AllocateNothing()
    {
        var open = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string> { PaneOpen = open },
            select: "music",
            open: ["docs"]
        );
        scene.Selected.Set("home");
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Item("home"));
        _ = scene.App.PumpAndSettle();

        void Arrow(int i)
        {
            _ = scene.App.Keyboard.Press((i & 1) == 0 ? Key.Down : Key.Up);
            _ = scene.App.PumpAndSettle();
        }

        void Select(int i)
        {
            scene.Selected.Set((i & 1) == 0 ? "music" : "home");
            _ = scene.App.PumpAndSettle();
        }

        void OpenClose(int i)
        {
            open.Set((i & 1) != 0);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Arrow(i);
            Select(i);
            OpenClose(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Select);
        _ = PerformanceAssert.DoesNotAllocate(1_000, OpenClose);
    }

    /// <summary>
    /// The look of an item is told where the item lies: the open pane, the strip, or the flyout of the children, in the strip and in
    /// the drawer too (the owner's answer to question 4, Issue #1258, comment 7947844816).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The left form at 1,100, open, with a flyout's look that wraps the list in a box.
    ///
    /// Steps:
    /// - Read home's place and the heading's. Close the pane and read them. Click docs in the strip; read d1's place. Resize to 800,
    ///   the compact form, open the pane in the drawer, and read home's place.
    ///
    /// Expected:
    /// - The open pane, twice; the strip, twice, on the same look; the flyout, whose list the app's look wrapped once; the open pane
    ///   in the drawer.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Placement_TellsPaneStripFlyoutAndDrawer()
    {
        int wrapped = 0;
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string>
            {
                FlyoutPanel = list =>
                {
                    wrapped++;
                    return Box(list).Padding(4);
                },
            }
        );
        NavigationItemLook<string> home = scene.Look("home");
        NavigationItemLook<string> head = scene.Look("head");
        (NavigationItemPlacement, NavigationItemPlacement) open = (home.Placement.Get(), head.Placement.Get());

        scene.PressToggle();
        (NavigationItemPlacement, NavigationItemPlacement) closed = (home.Placement.Get(), head.Placement.Get());
        scene.Click("docs");
        NavigationItemPlacement child = scene.Look("d1").Placement.Get();
        int wrappedOnce = wrapped;
        _ = scene.Keys((Key.Escape, KeyModifiers.None));
        scene.Resize(800);
        scene.PressToggle();

        Assert.Equal((NavigationItemPlacement.OpenPane, NavigationItemPlacement.OpenPane), open);
        Assert.Equal((NavigationItemPlacement.CompactPane, NavigationItemPlacement.CompactPane), closed);
        Assert.Equal((NavigationItemPlacement.Flyout, 1), (child, wrappedOnce));
        Assert.Equal(NavigationItemPlacement.OpenPane, scene.Look("home").Placement.Get());
    }

    /// <summary>
    /// The pane is as high as the view: the list at the foot lies at its bottom, and a main list that does not fit scrolls above it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view 500 high below a box of 20, in the form of the case: the left form, the left form with a pane that can be resized, the
    ///   compact form, or the minimal form with its drawer open. The main list holds 3 or 20 items of 40; the foot's list holds
    ///   settings, 40 high.
    ///
    /// Steps:
    /// - Read where settings lies. With 20 items, turn the wheel by 100 over the pane and read where the first item lies.
    ///
    /// Expected:
    /// - Settings ends at the view's bottom, 520 (the drawer's at the window's, 600), with 3 items and with 20. The wheel moves the
    ///   first item up, and leaves settings where it is.
    /// </remarks>
    /// <param name="mode">The form.</param>
    /// <param name="resizable">Whether the pane can be resized.</param>
    /// <param name="count">The number of items in the main list.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(NavigationViewMode.Left, false, 3)]
    [InlineData(NavigationViewMode.Left, false, 20)]
    [InlineData(NavigationViewMode.Left, true, 3)]
    [InlineData(NavigationViewMode.Left, true, 20)]
    [InlineData(NavigationViewMode.LeftCompact, false, 20)]
    [InlineData(NavigationViewMode.LeftMinimal, false, 3)]
    [InlineData(NavigationViewMode.LeftMinimal, false, 20)]
    public async Task Pane_FillsTheView_WithTheFootAtItsBottom(NavigationViewMode mode, bool resizable, int count)
    {
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string> { Mode = mode, Resizable = resizable },
            roots: [.. Enumerable.Range(0, count).Select(static i => "i" + i.ToString(CultureInfo.InvariantCulture))],
            fill: true
        );
        if (mode == NavigationViewMode.LeftMinimal)
        {
            scene.PressToggle();
        }

        float bottom = mode == NavigationViewMode.LeftMinimal ? 600 : 520;
        Rect foot = scene.App.Frames.WindowBox(scene.Item("settings").Node);
        float before = scene.App.Frames.WindowBox(scene.Item("i0").Node).Y;
        scene.Wheel(20, 300, 100);
        _ = scene.App.PumpAndSettle();
        float moved = before - scene.App.Frames.WindowBox(scene.Item("i0").Node).Y;

        Assert.Equal(bottom, foot.Y + foot.Height);
        Assert.Equal(count == 20, moved > 0);
        Assert.Equal(foot, scene.App.Frames.WindowBox(scene.Item("settings").Node));
    }

    /// <summary>
    /// The two lists of a pane divide its height as WinUI does, and the divider shows while they do not fit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view of 1100 x 500 in the left form, whose pane has a button of 40, a footer of the given height, and items of 40. The
    ///   lists share 460. The divider is 2 high.
    ///
    /// Steps:
    /// - Read the boxes of the two lists' first items, and the opacity of the divider. Turn the wheel to the end of each list.
    ///
    /// Expected:
    /// - The foot starts where the division puts it: under its own height while both fit or it is at most half, after the main list
    ///   when that is at most half, else at half. The footer counts in the foot's part.
    /// - The divider is opaque when they do not fit, else transparent.
    /// - After the wheel the last item of the main list ends at or over the foot's start, and the last of the foot at the view's end.
    /// </remarks>
    /// <param name="main">The number of items in the main list.</param>
    /// <param name="foot">The number of items at the foot.</param>
    /// <param name="footer">The height of the footer; 0 for none.</param>
    /// <param name="start">Where the foot starts under the button.</param>
    /// <param name="divided">Whether the divider shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(3, 2, 0, 380, false)]
    [InlineData(3, 2, 30, 350, false)]
    [InlineData(20, 2, 0, 380, true)]
    [InlineData(20, 2, 30, 350, true)]
    [InlineData(3, 20, 0, 120, true)]
    [InlineData(3, 20, 30, 120, true)]
    [InlineData(20, 20, 0, 230, true)]
    [InlineData(20, 20, 30, 230, true)]
    [InlineData(0, 20, 0, 0, true)]
    public async Task Pane_DividesItsHeight_BetweenTheTwoLists(int main, int foot, int footer, int start, bool divided)
    {
        Element divider = default;
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string>
            {
                Mode = NavigationViewMode.Left,
                PaneFooter = footer > 0 ? () => Box().Height(footer) : null,
                FooterSeparator = () => divider = Box().Height(2),
            },
            roots: [.. Enumerable.Range(0, main).Select(static i => "i" + i.ToString(CultureInfo.InvariantCulture))],
            footer: [.. Enumerable.Range(0, foot).Select(static i => "f" + i.ToString(CultureInfo.InvariantCulture))],
            fill: true
        );
        const float Top = 60;
        Rect first = scene.App.Frames.WindowBox(scene.Item("f0").Node);
        NodeHandle line = scene.App.Tree.Nodes.GetRef(divider.Node).Parent;
        float opacity = scene.App.Tree.Nodes.GetRef(line).Visual?.Opacity ?? 1;
        scene.Wheel(20, (int)Top + 20, 10000);
        scene.Wheel(20, 510, 10000);
        _ = scene.App.PumpAndSettle();
        Rect last = scene.App.Frames.WindowBox(scene.Item("f" + (foot - 1).ToString(CultureInfo.InvariantCulture)).Node);

        Assert.Equal(Top + start + footer, first.Y);
        Assert.Equal(divided ? 1 : 0, opacity);
        Assert.Equal(520, last.Y + last.Height);
        if (main > 0)
        {
            Rect end = scene.App.Frames.WindowBox(scene.Item("i" + (main - 1).ToString(CultureInfo.InvariantCulture)).Node);
            Assert.True(end.Y + end.Height <= Top + start);
        }
    }

    /// <summary>
    /// The arrow keys bring the item they focus into view, in the main list and in the list at the foot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view of 500 high in the left form, with 20 items of 40 in the main list and 20 at the foot, so that each list shows 230.
    ///
    /// Steps:
    /// - Focus the first item of a list, press Down 12 times, then Up 12 times.
    ///
    /// Expected:
    /// - After each press the item in focus lies whole in its list's part of the pane.
    /// </remarks>
    /// <param name="prefix">The start of the keys of the list's items.</param>
    /// <param name="top">Where the list's part starts.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("i", 60)]
    [InlineData("f", 290)]
    public async Task Arrows_BringTheItemInFocusIntoView_InAScrolledList(string prefix, int top)
    {
        await using Scene scene = await Scene.StartAsync(
            new NavigationViewOptions<string, string> { Mode = NavigationViewMode.Left },
            roots: [.. Enumerable.Range(0, 20).Select(static i => "i" + i.ToString(CultureInfo.InvariantCulture))],
            footer: [.. Enumerable.Range(0, 20).Select(static i => "f" + i.ToString(CultureInfo.InvariantCulture))],
            fill: true
        );
        _ = scene.App.Focus(scene.Item(prefix + "0"));
        for (int i = 1; i <= 24; i++)
        {
            _ = scene.App.Keyboard.Press(i <= 12 ? Key.Down : Key.Up);
            _ = scene.App.PumpAndSettle();
            int at = i <= 12 ? i : 24 - i;
            Rect box = scene.App.Frames.WindowBox(scene.Item(prefix + at.ToString(CultureInfo.InvariantCulture)).Node);

            Assert.True(box.Y >= top && box.Y + box.Height <= top + 230, $"Item {at} lies at {box.Y}.");
        }
    }

    /// <summary>
    /// A page fills the height the view leaves it, so that a list in it scrolls (the owner's decision in Issue #2003).
    /// </summary>
    /// <param name="mode">The view's form.</param>
    /// <param name="expected">The list's height.</param>
    /// <remarks>
    /// Preconditions:
    /// - A view 800 x 300 whose items are 20 high; its page is a list of 100 rows of 20 with no size of its own.
    ///
    /// Steps:
    /// - Read the list's height, and how far it scrolls.
    ///
    /// Expected:
    /// - 300 with the pane at the left; 280 under the band of items on top. It scrolls the rest of its 2,000.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(NavigationViewMode.Left, 300)]
    [InlineData(NavigationViewMode.LeftCompact, 300)]
    [InlineData(NavigationViewMode.LeftMinimal, 300)]
    [InlineData(NavigationViewMode.Top, 280)]
    public async Task Page_FillsTheHeightLeft(NavigationViewMode mode, float expected)
    {
        IReadOnlySignal<IReadOnlyList<string>> none = Signal.Create<IReadOnlyList<string>>([]);
        IReadOnlySignal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box(
                NavigationView(
                        Signal.Create<IReadOnlyList<string>>(["home"]),
                        static s => s,
                        _ => none,
                        static _ => false,
                        Signal.Create<string?>("home"),
                        static _ => Box().Width(40).Height(20),
                        _ => list = ListBox(rows, static i => i, new SelectionModel<int>(SelectionMode.Single), static _ => Box().Height(20)),
                        new NavigationViewOptions<string, string> { Mode = mode }
                    )
                    .Width(800)
                    .Height(300)
            )
        );
        _ = app.PumpAndSettle();

        Assert.Equal((expected, 2_000 - expected), (app.Tree.GetRect(list.Node).Height, app.Tree.ScrollStateOf(list.Node)!.MaxOffset.Get().Y));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly List<(string Key, Element Node, NavigationItemLook<string> Look)> _items = [];
        private readonly List<(string Key, Element Node)> _contents = [];
        private IReadOnlySignal<NavigationViewMode>? _mode;
        private Element _host;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Roots { get; } = Signal.Create<IReadOnlyList<string>>(["home", "docs", "line", "head", "music"]);

        public Signal<IReadOnlyList<string>> Footer { get; } = Signal.Create<IReadOnlyList<string>>(["settings"]);

        public Dictionary<string, Signal<IReadOnlyList<string>>> Children { get; } =
            new() { ["docs"] = Signal.Create<IReadOnlyList<string>>(["d1", "d2"]), ["d2"] = Signal.Create<IReadOnlyList<string>>(["d2a"]) };

        public Signal<string?> Selected { get; } = Signal.Create<string?>(null);

        public Signal<IReadOnlySet<string>> Expanded { get; } = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());

        public Dictionary<string, int> ContentMade { get; } = [];

        // The width of each content made from now on.
        public float ContentWidth { get; set; } = 10;

        public Element Before { get; private set; }

        public NavigationViewMode Mode => _mode!.Get();

        public static async Task<Scene> StartAsync(
            NavigationViewOptions<string, string>? options = null,
            float width = 1100,
            string? select = null,
            string[]? open = null,
            Func<string, string>? key = null,
            string[]? roots = null,
            string[]? footer = null,
            Dictionary<string, Signal<IReadOnlyList<string>>>? children = null,
            bool fill = false
        )
        {
            var scene = new Scene();
            if (roots is not null)
            {
                scene.Roots.Set(roots);
            }

            if (footer is not null)
            {
                scene.Footer.Set(footer);
            }

            foreach ((string item, Signal<IReadOnlyList<string>> list) in children ?? [])
            {
                scene.Children[item] = list;
            }

            scene.Selected.Set(select);
            scene.Expanded.Set(new HashSet<string>(open ?? []));
            options = (options ?? new NavigationViewOptions<string, string>()) with
            {
                KindOf = static s =>
                    s.StartsWith("line", StringComparison.Ordinal) ? NavigationItemKind.Separator
                    : s.StartsWith("head", StringComparison.Ordinal) ? NavigationItemKind.Header
                    : NavigationItemKind.Item,
                FooterItems = scene.Footer,
                Expanded = scene.Expanded,
                PaneToggleIcon = static () => Box().Width(48).Height(40),
            };
            scene.App = await HeadlessApp.StartAsync(
                () =>
                {
                    scene.Before = Box().Width(50).Height(20).Focusable();
                    Element view = NavigationView(
                        scene.Roots,
                        key ?? (static s => s),
                        s => scene.Children[s],
                        scene.Children.ContainsKey,
                        scene.Selected,
                        scene.MakeItem,
                        scene.MakeContent,
                        options
                    );
                    if (fill)
                    {
                        _ = view.Height(500);
                    }

                    scene._host = Box(view).Width(width).Height(500);
                    return Column(scene.Before, scene._host);
                },
                new HeadlessOptions { Width = 1200, Height = 600 }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public void Resize(float width)
        {
            UiTree tree = App.Tree;
            LayoutStyle style = tree.Nodes.GetRef(_host.Node).Layout.Style;
            tree.SetStyle(_host.Node, style with { Width = Length.Px(width) });
            _ = App.PumpAndSettle();
        }

        // The live item of a key made last: a drawer's or a flyout's over the pane's.
        public Element Item(string key) => _items.Last(i => i.Key == key && App.Tree.Nodes.IsAlive(i.Node.Node)).Node;

        public NavigationItemLook<string> Look(string key) => _items.Last(i => i.Key == key && App.Tree.Nodes.IsAlive(i.Node.Node)).Look;

        // A click 10 from the item's left, inside the strip too.
        public void Click(string key)
        {
            Rect box = App.Frames.WindowBox(Item(key).Node);
            App.Pointer.Click((int)box.X + 10, (int)(box.Y + (box.Height / 2)));
            _ = App.PumpAndSettle();
        }

        // The key of the item a node is, among the items made.
        public string KeyOf(Element element) => _items.Last(i => i.Node.Node == element.Node).Key;

        // The pane's button made last: the drawer's over the pane's and the minimal form's.
        public Element Toggle() => App.FindByRole(SemanticsRole.Button, Menu)[^1];

        public void PressToggle()
        {
            App.Pointer.Click(Toggle());
            _ = App.PumpAndSettle();
        }

        public void Wheel(int x, int y, float delta) =>
            App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    App.Time.Elapsed,
                    PointerType.Mouse,
                    Delta: new Vector2(0, delta)
                )
            );

        public int Dialogs() => App.FindByRole(SemanticsRole.Dialog).Count;

        // The width of the pane in the view, 0 for none.
        public int PaneWidth()
        {
            IReadOnlyList<Element> panes = App.FindByRole(SemanticsRole.Navigation);
            return panes.Count == 0 ? 0 : (int)App.AccessibilityOf(panes[0]).Bounds.Width;
        }

        public int ContentLeft() => (int)App.Frames.WindowBox(_contents[^1].Node.Node).X;

        public string ShownContent() =>
            string.Join(' ', _contents.Where(c => App.Tree.Nodes.IsAlive(c.Node.Node) && IsShown(c.Node)).Select(c => c.Key));

        public string OpenText() => "{" + string.Join(' ', Expanded.Get().Order(StringComparer.Ordinal)) + "}";

        // The live items whose look shows the selection of a child, and the list items in view read as the current page.
        public string IndicatorText()
        {
            IEnumerable<string> child = _items.Where(i => App.Tree.Nodes.IsAlive(i.Node.Node) && i.Look.IsChildSelected.Get()).Select(i => i.Key);
            IEnumerable<string> current = App.FindByRole(SemanticsRole.ListItem)
                .Where(e => App.AccessibilityOf(e).Current == SemanticsCurrent.Page)
                .Select(e => _items.Last(i => i.Node.Node == e.Node).Key);
            return $"{string.Join(' ', child)} / {string.Join(' ', current)}";
        }

        // The key of the focused item after each key: "before" for the box above the view, "button" for the pane's button.
        public string[] Keys(params (Key Key, KeyModifiers Modifiers)[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i].Key, keys[i].Modifiers);
                _ = App.PumpAndSettle();
                NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
                seen[i] =
                    focused == Before.Node ? "before"
                    : App.FindByRole(SemanticsRole.Button, Menu).Any(b => b.Node == focused) ? "button"
                    : _items.LastOrDefault(it => it.Node.Node == focused).Key ?? "other";
            }

            return seen;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private bool IsShown(Element element)
        {
            for (NodeHandle at = element.Node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.Tree.Nodes.GetRef(at).HidesSubtree)
                {
                    return false;
                }
            }

            return true;
        }

        private Element MakeItem(NavigationItemLook<string> look)
        {
            _mode ??= look.Mode;
            Element node = Box().Width(200).Height(40);
            _items.Add((look.Item.Get(), node, look));
            return node;
        }

        private Element MakeContent(IReadOnlySignal<string> item)
        {
            string key = item.Get();
            ContentMade[key] = ContentMade.GetValueOrDefault(key) + 1;
            Element node = Box().Width(ContentWidth).Height(10);
            _contents.Add((key, node));
            return node;
        }
    }
}
