using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The access keys and names of the buttons that press, open, and choose (row B1, design §13.1, "The button group", "Access keys") in a headless app.
public sealed class ButtonAccessKeyTests
{
    /// <summary>
    /// The access text in a toggle button and in a switch turns its value; the one in a hyperlink button clicks it, the one in a
    /// repeat button runs it once, and the one in a hold button runs it at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; a toggle button of "_Bold" at false; a switch of "_Wi-Fi" at false; a hyperlink button
    ///   of "_Help"; a repeat button of "_Next"; a hold button of "_Erase" with a progress signal. The handlers count.
    ///
    /// Steps:
    /// - Alt+B twice, reading the toggle button's value after each; Alt+W; Alt+H; Alt+N; pump 1 s; Alt+E; settle.
    ///
    /// Expected:
    /// - true, false; the switch on; one click of the hyperlink; one run of the repeat button; one run of the hold button with the
    ///   progress at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessKey_TurnsTheToggles_AndRunsTheButtonsOnce()
    {
        var bold = Signal.Create(false);
        var wifi = Signal.Create(false);
        var progress = Signal.Create(0.0);
        int help = 0;
        int next = 0;
        int erase = 0;
        Element start = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                start = Box().Width(50).Height(20).Focusable(),
                ToggleButton(AccessText("_Bold"), bold),
                Switch(AccessText("_Wi-Fi"), wifi),
                HyperlinkButton(AccessText("_Help"), () => help++),
                RepeatButton(AccessText("_Next"), () => next++),
                HoldButton(AccessText("_Erase"), () => erase++, progress)
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(start);

        _ = app.Keyboard.Press(Key.B, KeyModifiers.Alt);
        bool first = bold.Get();
        _ = app.Keyboard.Press(Key.B, KeyModifiers.Alt);
        bool second = bold.Get();
        _ = app.Keyboard.Press(Key.W, KeyModifiers.Alt);
        _ = app.Keyboard.Press(Key.H, KeyModifiers.Alt);
        _ = app.Keyboard.Press(Key.N, KeyModifiers.Alt);
        app.Pump(TimeSpan.FromSeconds(1));
        _ = app.Keyboard.Press(Key.E, KeyModifiers.Alt);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false), (first, second));
        Assert.True(wifi.Get());
        Assert.Equal((1, 1, 1), (help, next, erase));
        Assert.Equal(0, progress.Get());
    }

    /// <summary>
    /// The access text in a drop-down button opens its popup with its first node focused; the one in a split button's and a toggle
    /// split button's primary part runs the part; the one in a segment chooses it and focuses it, or turns its choice where several
    /// can be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column: a focusable box, focused; a drop-down button of "_More" whose popup holds a focusable box; a split button of
    ///   "_Save" that counts; a toggle split button of "_Bold" at false; a segmented button of one at a time over "_Day" and
    ///   "_Week", "Day" chosen; a segmented button of several over "_Left" and "_Right", none chosen.
    ///
    /// Steps:
    /// - Alt+M; read; Esc. Alt+S; Alt+B; Alt+W; read; Alt+R; read.
    ///
    /// Expected:
    /// - The popup open with its box focused, then closed; one run of "Save"; "Bold" true; "Week" chosen and focused; "Right"
    ///   chosen and focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessKey_OpensTheDropDown_RunsThePrimaryParts_AndChoosesSegments()
    {
        var moreOpen = Signal.Create(false);
        var saveOpen = Signal.Create(false);
        var boldOpen = Signal.Create(false);
        var bold = Signal.Create(false);
        var span = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Day" });
        var sides = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        int saves = 0;
        Element start = default;
        Element inside = default;
        Element week = default;
        Element right = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                start = Box().Width(50).Height(20).Focusable(),
                DropDownButton(AccessText("_More"), moreOpen, () => inside = Box().Width(50).Height(20).Focusable()),
                SplitButton(AccessText("_Save"), () => saves++, saveOpen, Box),
                ToggleSplitButton(AccessText("_Bold"), bold, boldOpen, Box),
                SegmentedButton(span, ["Day", "Week"], v => v == "Week" ? week = AccessText("_" + v) : AccessText("_" + v)),
                SegmentedButton(
                    sides,
                    ["Left", "Right"],
                    v => v == "Right" ? right = AccessText("_" + v) : AccessText("_" + v),
                    new SegmentedButtonOptions<string> { MultiSelect = true }
                )
            )
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(start);
        NodeHandle Parent(Element e) => app.Tree.Nodes.GetRef(e.Node).Parent;

        _ = app.Keyboard.Press(Key.M, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        (int Popups, bool Inside) opened = (app.Popups.Count, app.Tree.MainWindow.Focus.Focused == inside.Node);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        int closed = app.Popups.Count;
        _ = app.Keyboard.Press(Key.S, KeyModifiers.Alt);
        _ = app.Keyboard.Press(Key.B, KeyModifiers.Alt);
        _ = app.Keyboard.Press(Key.W, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        (string, bool) weekState = (string.Join(",", span.Get()), app.Tree.MainWindow.Focus.Focused == Parent(week));
        _ = app.Keyboard.Press(Key.R, KeyModifiers.Alt);
        _ = app.PumpAndSettle();
        (string, bool) rightState = (string.Join(",", sides.Get()), app.Tree.MainWindow.Focus.Focused == Parent(right));

        Assert.Equal((1, true), opened);
        Assert.Equal(0, closed);
        Assert.Equal(1, saves);
        Assert.True(bold.Get());
        Assert.Equal(("Week", true), weekState);
        Assert.Equal(("Right", true), rightState);
    }

    /// <summary>
    /// A split button's node is named by its primary part's text, and its part that opens adds nothing to the name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A split button of "Save" whose part that opens holds the text "v".
    ///
    /// Steps:
    /// - Read the button's node.
    ///
    /// Expected:
    /// - A button named "Save", with one child.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SplitButton_IsNamedByItsPrimaryPart()
    {
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = SplitButton("Save", () => { }, Signal.Create(false), Box, arrow: Elements.Text("v"))
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo node = app.AccessibilityOf(button);

        Assert.Equal((SemanticsRole.Button, "Save", 1), (node.Role, node.Name, node.ChildCount));
    }
}
