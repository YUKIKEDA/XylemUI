using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The parts of samples/Dialogs (row B7's spike S1) as a real UIA client reads them in Japanese: the lines Narrator and NVDA are
// checked against. The trees are copies of the sample's: loading the sample would run its module initializer, which sets the
// windows' root wrapper once in a process.
public sealed partial class UiaTests
{
    /// <summary>
    /// The Fluent dialogs, drawer, flyout, popconfirm, and hover card of samples/Dialogs are read by UIA in Japanese as the
    /// sample shows them: a dialog and a drawer as modal Windows named by their titles and described by their descriptions, the
    /// awaited dialogs as modal Windows with the primitives' Japanese words, and the flyouts with their content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window of the sample's size, wrapped by FluentRoot, whose locale is Japanese, for each part: the dialog "Rename the
    ///   file", the destructive confirmation "Delete the file?", the confirmation "Save the changes?", the message "Saved", the
    ///   prompt "Rename", the drawer "Settings", the flyout, the popconfirm "Remove the item?", the about dialog, and the hover card
    ///   of "Ada Lovelace".
    ///
    /// Steps:
    /// - Make the window under the loop's context, as XylemApp.Run makes the sample's. Open the part (the hover card by the keyboard's
    ///   focus on its anchor, WCAG 2.2's 1.4.13, running the loop until its open delay of 400 ms has passed and it opens); on the
    ///   client's thread, read the window's tree as Narrator walks it, each Window under it (its name, FullDescription, and
    ///   IsModal), and the names of the texts in it.
    ///
    /// Expected:
    /// - The dialog: a modal Window "Rename the file" described "The file report.txt gets the new name.", with the buttons "Rename"
    ///   and "Cancel". The destructive confirmation: a modal Window "Delete the file?" described "It cannot be undone.", with
    ///   "Delete" and "キャンセル". The confirmation: described "The file report.txt is changed.", with "OK" and "キャンセル". The
    ///   message: described "The file report.txt is saved.", with "OK". The prompt: a modal Window "Rename" with no description, an
    ///   edit box named by its message, "OK", and "キャンセル". The drawer: a modal Window "Settings" with the button "Close". The
    ///   flyout: "Open folder". The popconfirm: "Remove" and "Cancel". The about dialog: a modal Window named "Dialogs について"
    ///   with "閉じる". The hover card: the text "Mathematician". Every line is recorded in the test's output, for the words of the check.
    /// </remarks>
    /// <param name="part">The part to open.</param>
    [Theory]
    [InlineData("dialog")]
    [InlineData("destructive")]
    [InlineData("confirm")]
    [InlineData("message")]
    [InlineData("prompt")]
    [InlineData("drawer")]
    [InlineData("flyout")]
    [InlineData("popconfirm")]
    [InlineData("about")]
    [InlineData("hovercard")]
    public void DialogsSample_InJapanese_IsReadByUiaAsNarratorGetsThem(string part)
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;

            // The window is made under the loop's context, as XylemApp.Run makes the sample's (Win32PlatformApp): the hover card's
            // open delay posts its end to the context it was made under, and the loop runs only its own.
            SynchronizationContext? session = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(Win32MessageLoop.Dispatcher.SynchronizationContext);
            try
            {
                var sample = new DialogsSampleTree(part);
                using var window = new TestWindow(
                    sample.Root,
                    new WindowOptions("UIA dialogs " + part, 760, 560)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                sample.Open(window);
                RunAccessibilityStage(window);
                HWND hwnd = window.Window.Hwnd;
                (string[] read, string[] windows, string[] texts) = ReadByUia(() =>
                {
                    using var client = new UiaComClient((nint)hwnd);
                    AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                    (string[] lines, string[] kinds) = DescribeForNarrator(root, client);
                    var found = new List<string>();
                    foreach (
                        AutomationElement dialog in root.FindAll(
                            TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window)
                        )
                    )
                    {
                        bool modal =
                            dialog.TryGetCurrentPattern(WindowPattern.Pattern, out object? pattern) && ((WindowPattern)pattern).Current.IsModal;
                        string name = dialog.Current.Name;
                        found.Add($"{name} | {client.ReadByName(name, FullDescriptionId)} | modal:{modal} ({dialog.Current.LocalizedControlType})");
                    }

                    // The walk leaves out texts that hold nothing; Narrator reads them as it reads through the window.
                    var words = new List<string>();
                    foreach (
                        AutomationElement text in root.FindAll(
                            TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)
                        )
                    )
                    {
                        words.Add(text.Current.Name);
                    }

                    return (lines.Zip(kinds, static (line, kind) => $"{line}  ({kind})").ToArray(), found.ToArray(), words.ToArray());
                });
                foreach (string line in read)
                {
                    output?.WriteLine(line);
                }

                foreach (string line in windows)
                {
                    output?.WriteLine("Window: " + line);
                }

                foreach (string line in texts)
                {
                    output?.WriteLine("Text: " + line);
                }

                bool Has(string line) => read.Any(l => l.TrimStart().StartsWith(line + "  (", StringComparison.Ordinal));
                switch (part)
                {
                    case "dialog":
                        Assert.Contains(
                            "Rename the file | The file report.txt gets the new name. | modal:True",
                            windows[0],
                            StringComparison.Ordinal
                        );
                        Assert.True(Has("Button Rename") && Has("Button Cancel"));
                        break;
                    case "destructive":
                        Assert.Contains("Delete the file? | It cannot be undone. | modal:True", windows[0], StringComparison.Ordinal);
                        Assert.True(Has("Button Delete") && Has("Button キャンセル"));
                        break;
                    case "confirm":
                        Assert.Contains("Save the changes? | The file report.txt is changed. | modal:True", windows[0], StringComparison.Ordinal);
                        Assert.True(Has("Button OK") && Has("Button キャンセル"));
                        break;
                    case "message":
                        Assert.Contains("Saved | The file report.txt is saved. | modal:True", windows[0], StringComparison.Ordinal);
                        Assert.True(Has("Button OK"));
                        break;
                    case "prompt":
                        Assert.Contains("Rename |  | modal:True", windows[0], StringComparison.Ordinal);
                        Assert.True(Has("Edit The new name of report.txt.") && Has("Button OK") && Has("Button キャンセル"));
                        break;
                    case "drawer":
                        Assert.Contains("Settings |  | modal:True", windows[0], StringComparison.Ordinal);
                        Assert.True(Has("Button Close"));
                        break;
                    case "flyout":
                        Assert.True(Has("Button Open folder"));
                        break;
                    case "popconfirm":
                        Assert.True(Has("Button Remove") && Has("Button Cancel"));
                        break;
                    case "about":
                        Assert.Contains("Dialogs について", windows[0], StringComparison.Ordinal);
                        Assert.Contains("modal:True", windows[0], StringComparison.Ordinal);
                        Assert.True(Has("Button 閉じる"));
                        break;
                    default:
                        Assert.Contains("Mathematician", texts);
                        break;
                }
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(session);
                TestRootWrapper.Inner = null;
            }
        });
    }

    // A copy of samples/Dialogs' root with one part to open.
    private sealed class DialogsSampleTree(string part)
    {
        private readonly Signal<bool> _dialog = Signal.Create(part == "dialog");
        private readonly Signal<bool> _drawer = Signal.Create(part == "drawer");
        private readonly Signal<bool> _flyout = Signal.Create(part == "flyout");
        private readonly Signal<bool> _popconfirm = Signal.Create(part == "popconfirm");
        private readonly Signal<bool> _about = Signal.Create(part == "about");
        private readonly Signal<string> _last = Signal.Create("none");
        private DialogHost? _host;
        private Element _card;

        public Element Root()
        {
            _host = Dialogs.Use();

            _card = Fluent.HoverCard(Fluent.Button(Elements.Text("Ada Lovelace"), static () => { }), () =>
                Column(Elements.Text("Ada Lovelace"), Elements.Text("Mathematician")).Gap(4)
            );
            return Column(
                    Elements.Text(() => "Last: " + _last.Get()),
                    Row(
                            Fluent.Button(Elements.Text("Dialog"), () => _dialog.Set(true)),
                            Fluent.Button(Elements.Text("Confirm"), static () => { }),
                            Fluent.Button(Elements.Text("Delete file"), static () => { }),
                            Fluent.Button(Elements.Text("Message"), static () => { }),
                            Fluent.Button(Elements.Text("Prompt"), static () => { })
                        )
                        .Gap(8),
                    Row(
                            Fluent.Button(Elements.Text("Drawer"), () => _drawer.Set(true)),
                            Fluent.Flyout(Fluent.Button(Elements.Text("Flyout"), () => _flyout.Set(true)), _flyout, () =>
                                Column(Elements.Text("Saved to the cloud."), Fluent.Button(Elements.Text("Open folder"), static () => { })).Gap(8)
                            ),
                            Fluent.Popconfirm(
                                Fluent.Button(Elements.Text("Remove"), () => _popconfirm.Set(true)),
                                _popconfirm,
                                () => Elements.Text("Remove the item?"),
                                [new DialogButton<bool>("Remove", true) { IsDefault = true }, new("Cancel", false, DialogButtonKind.Cancel)],
                                removed => _last.Set(removed ? "removed" : "kept")
                            ),
                            Fluent.Button(Elements.Text("About"), () => _about.Set(true))
                        )
                        .Gap(8),
                    _card,
                    Fluent.Dialog(_dialog, () =>
                        Column(
                                Primitive.DialogTitle(Elements.Text("Rename the file")),
                                Primitive.DialogDescription(Elements.Text("The file report.txt gets the new name.")),
                                Fluent.DialogButtons<string>(
                                    [new("Rename", "renamed") { IsDefault = true }, new("Cancel", "cancelled", DialogButtonKind.Cancel)],
                                    result => _last.Set(result)
                                )
                            )
                            .Gap(8)
                    ),
                    Fluent.Drawer(_drawer, () =>
                        Column(
                                Primitive.DialogTitle(Elements.Text("Settings")),
                                Elements.Text("The settings of the sample."),
                                Fluent.Button(Elements.Text("Close"), () => _drawer.Set(false))
                            )
                            .Gap(8)
                            .Padding(24)
                    ),
                    Fluent.AboutDialog(
                        _about,
                        new AboutInfo("Dialogs")
                        {
                            Version = "1.0",
                            Legalese = "The sample of row B7.",
                            Licenses = [new LicenseEntry("XylemUI", "MIT License")],
                        }
                    )
                )
                .Gap(12)
                .Padding(16);
        }

        // Opens an awaited dialog through the host, or the hover card by the pointer; the others opened with the window.
        public void Open(TestWindow window)
        {
            DialogHost host = _host!;
            switch (part)
            {
                case "destructive":
                    _ = host.ConfirmAsync(
                        "Delete the file?",
                        "It cannot be undone.",
                        new ConfirmOptions { ConfirmLabel = "Delete", IsDestructive = true }
                    );
                    break;
                case "confirm":
                    _ = host.ConfirmAsync("Save the changes?", "The file report.txt is changed.");
                    break;
                case "message":
                    _ = host.MessageAsync("Saved", "The file report.txt is saved.");
                    break;
                case "prompt":
                    _ = host.PromptAsync("Rename", "The new name of report.txt.");
                    break;
                case "hovercard":
                    window.Input.SetActive(true);
                    window.Tree.Focus.SetLastInputWasKeyboard(true);
                    Assert.True(window.Tree.Focus.Focus(_card.Node));
                    using (var watchdog = new LoopWatchdog())
                    {
                        LoopTestHelpers.RunLoop(watchdog, () => window.Tree.Popups.Count > 0, static () => { });
                        Assert.False(watchdog.Expired);
                    }

                    break;
            }
        }
    }
}
