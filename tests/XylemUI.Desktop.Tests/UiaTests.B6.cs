using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What row B6's progress, meter, info bar, and toast write for Windows (design §13.1, "The status and notification group",
// "Progress", "Meter", "InfoBar", and "Toast"), as a real UIA client reads it.
public sealed partial class UiaTests
{
    private static readonly string[] StatusNames = ["Busy Copy", "Paused Move", "Disk"];

    /// <summary>
    /// UIA reads an indeterminate progress as a progress bar whose name begins with "Busy" and that has no RangeValue pattern; a
    /// paused one at 0.4 as a progress bar whose name begins with "Paused", read-only, at 0.4 of 0 to 1; a meter as a read-only range
    /// at its value (design §13.1, "Progress" and "Meter"; WinUI's ProgressBarAutomationPeer).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA status" whose locale is English whatever the user's languages are, with an indeterminate progress named
    ///   "Copy", a paused progress at 0.4 named "Move", and a meter from 0 to 100 at 40 named "Disk".
    ///
    /// Steps:
    /// - On the client's thread, find each by its name, and read its control type, its localized control type, and its RangeValue
    ///   pattern's value, read-only state, minimum, and maximum, if it has one.
    ///
    /// Expected:
    /// - "Busy Copy" a progress bar with no RangeValue; "Paused Move" a progress bar, read-only, 0.4 of 0 to 1; "Disk" read-only, 40
    ///   of 0 to 100. The control types are recorded in the test's output, for the words of the Narrator check.
    /// </remarks>
    [Fact]
    public void Status_IsReadByUia_WithItsStateAndRange()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                () =>
                    Column(
                        Progress(Signal.Create<double?>(null)).Width(100).Height(8).Accessible(new AccessibilityInfo { Name = "Copy" }),
                        Progress(Signal.Create<double?>(0.4), new ProgressOptions { State = Signal.Create(ProgressState.Paused) })
                            .Width(100)
                            .Height(8)
                            .Accessible(new AccessibilityInfo { Name = "Move" }),
                        Meter(Signal.Create(40.0), new MeterOptions { Maximum = 100 })
                            .Width(100)
                            .Height(8)
                            .Accessible(new AccessibilityInfo { Name = "Disk" })
                    ),
                new WindowOptions("UIA status", 300, 200)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            (string Type, string Localized, (double Value, bool ReadOnly, double Min, double Max)? Range)[] read = ReadByUia(() =>
                StatusNames
                    .Select(name =>
                    {
                        AutomationElement element = AutomationElement
                            .FromHandle((nint)hwnd)
                            .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name))
                            ?? throw new InvalidOperationException("UIA found no " + name + ".");
                        (double, bool, double, double)? range = element.TryGetCurrentPattern(RangeValuePattern.Pattern, out object? pattern)
                            ? (
                                ((RangeValuePattern)pattern).Current.Value,
                                ((RangeValuePattern)pattern).Current.IsReadOnly,
                                ((RangeValuePattern)pattern).Current.Minimum,
                                ((RangeValuePattern)pattern).Current.Maximum
                            )
                            : null;
                        return (element.Current.ControlType.ProgrammaticName, element.Current.LocalizedControlType, range);
                    })
                    .ToArray()
            );
            output?.WriteLine(string.Join("; ", read.Select((r, i) => $"{StatusNames[i]}: {r}")));

            Assert.Equal("ControlType.ProgressBar", read[0].Type);
            Assert.Null(read[0].Range);
            Assert.Equal(("ControlType.ProgressBar", (0.4, true, 0.0, 1.0)), (read[1].Type, read[1].Range));
            Assert.Equal((40.0, true, 0.0, 100.0), read[2].Range);
        });
    }

    /// <summary>
    /// UIA reads an informational info bar as a status bar, polite, and one with an error as an alert, assertive, each named by its
    /// title and message; opening a closed one raises LiveRegionChanged (design §13.1, "InfoBar"; §4.4.1, "Live regions").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA info bar" with an open informational info bar "Saved" with the message "All files are on the disk.",
    ///   and a closed one with an error "Offline" with the message "Check the cable."; a client listening for LiveRegionChanged.
    ///
    /// Steps:
    /// - On the client's thread, read the control type and the LiveSetting of the first; open the second, run the accessibility
    ///   stage, and run the loop until the client got an event; read the second's control type and LiveSetting.
    ///
    /// Expected:
    /// - The first a status bar, Polite (1); an event; the second a text (UIA's type for an alert), Assertive (2). The control types
    ///   are recorded in the test's output, for the words of the Narrator check.
    /// </remarks>
    [Fact]
    public void InfoBar_IsReadByUia_AndOpeningRaisesLiveRegionChanged()
    {
        const string Saved = "Saved All files are on the disk.";
        const string Offline = "Offline Check the cable.";
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            Signal<bool> offline = Signal.Create(false);
            using var window = new TestWindow(
                () =>
                    Column(
                        InfoBar(Signal.Create(true), new InfoBarContent("Saved") { Message = "All files are on the disk." }),
                        InfoBar(offline, new InfoBarContent("Offline") { Message = "Check the cable.", Severity = InfoSeverity.Error })
                    ),
                new WindowOptions("UIA info bar", 300, 200)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            (string Type, object? Live) first = ReadInfoBar(hwnd, Saved);

            object? changed = ListenByUia(
                done =>
                {
                    bool got = false;
                    var handler = new AutomationEventHandler(
                        (_, _) =>
                        {
                            got = true;
                            done.Set();
                        }
                    );
                    Automation.AddAutomationEventHandler(
                        AutomationElementIdentifiers.LiveRegionChangedEvent,
                        AutomationElement.FromHandle((nint)hwnd),
                        TreeScope.Subtree,
                        handler
                    );
                    return (handler, () => got);
                },
                () =>
                {
                    offline.Set(true);
                    RunAccessibilityStage(window);
                }
            );
            (string Type, object? Live) second = ReadInfoBar(hwnd, Offline);
            output?.WriteLine($"{Saved}: {first}; {Offline}: {second}");

            Assert.Equal(("ControlType.StatusBar", (object?)1), first);
            Assert.True(changed is true);
            Assert.Equal(("ControlType.Text", (object?)2), second);
        });
    }

    /// <summary>
    /// UIA reads an informational toast as a polite status and an error toast as an assertive one, each named by its title and
    /// message; showing a toast raises LiveRegionChanged (design §13.1, "Toast"; PR #1303's questions 8 and 9; §4.4.1, "Live
    /// regions").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA toast" whose locale is English whatever the user's languages are, with a toast host, and a UIA client
    ///   on a thread of its own that listens for LiveRegionChanged in the window's subtree. Each toast has an action, so that it does
    ///   not close by itself.
    ///
    /// Steps:
    /// - Show "Saved" with the message "All files are on the disk."; read its control type and live setting. Close it, and show
    ///   "Offline" with the message "Check the cable." and the severity Error while the client listens; read the same.
    ///
    /// Expected:
    /// - "Saved All files are on the disk." a status bar, LiveSetting 1 (Polite); the client got LiveRegionChanged;
    ///   "Offline Check the cable." a text, LiveSetting 2 (Assertive), as the info bar's alert. The values are recorded in the test's
    ///   output, for the words of the Narrator check.
    /// </remarks>
    [Fact]
    public void Toast_IsReadByUia_AndShowingRaisesLiveRegionChanged()
    {
        const string Saved = "Saved All files are on the disk.";
        const string Offline = "Offline Check the cable.";
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            // A toast posts to the UI thread's context when it leaves; the fixture's thread may have none.
            SynchronizationContext? before = SynchronizationContext.Current;
            if (before is null)
            {
                SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
            }

            try
            {
                ToastHost? host = null;
                using var window = new TestWindow(
                    () =>
                    {
                        host = Toasts.Use();
                        return Box();
                    },
                    new WindowOptions("UIA toast", 300, 200)
                    {
                        SupportedLocales = [CldrLocales.En],
                        ResolveLocale = static (_, supported) => supported[0],
                    },
                    useWarp: true
                );
                HWND hwnd = window.Window.Hwnd;
                var keep = new ToastAction("Undo", static () => { });
                ToastHandle saved = host!.Show(new ToastRequest("Saved") { Message = "All files are on the disk.", Action = keep });
                RunAccessibilityStage(window);
                (string Type, object? Live) first = ReadInfoBar(hwnd, Saved);
                saved.Close();

                object? changed = ListenByUia(
                    done =>
                    {
                        bool got = false;
                        var handler = new AutomationEventHandler(
                            (_, _) =>
                            {
                                got = true;
                                done.Set();
                            }
                        );
                        Automation.AddAutomationEventHandler(
                            AutomationElementIdentifiers.LiveRegionChangedEvent,
                            AutomationElement.FromHandle((nint)hwnd),
                            TreeScope.Subtree,
                            handler
                        );
                        return (handler, () => got);
                    },
                    () =>
                    {
                        _ = host.Show(
                            new ToastRequest("Offline")
                            {
                                Message = "Check the cable.",
                                Severity = InfoSeverity.Error,
                                Action = keep,
                            }
                        );
                        RunAccessibilityStage(window);
                    }
                );
                (string Type, object? Live) second = ReadInfoBar(hwnd, Offline);
                output?.WriteLine($"{Saved}: {first}; {Offline}: {second}");

                Assert.Equal(("ControlType.StatusBar", (object?)1), first);
                Assert.True(changed is true);
                Assert.Equal(("ControlType.Text", (object?)2), second);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(before);
            }
        });
    }

    /// <summary>
    /// UIA reads an open teaching tip as a window that is not modal, named by its title, whose LiveSetting is Polite; opening it raises
    /// LiveRegionChanged from the teaching tip alone, not from the text and the button in it, which are Off (design §13.1,
    /// "TeachingTip"; PR #1303's question 15; §4.4.1, "Live regions").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA teaching tip" whose locale is English whatever the user's languages are, with a button "Save" and a
    ///   closed teaching tip on it whose content is the title "Try saving" and the text "Your work stays on the disk.", and a UIA
    ///   client on a thread of its own that takes the names of the elements that raise LiveRegionChanged in the window's subtree.
    ///
    /// Steps:
    /// - Open the teaching tip while the client listens, run the accessibility stage, and run the loop until a second after the
    ///   client got its first event; read the control type, the modal state, and the LiveSetting of "Try saving", and the LiveSetting of the text and of "Close".
    ///
    /// Expected:
    /// - The elements that raised the event: the window "Try saving" alone, once. "Try saving" a window, not modal, LiveSetting 1 (Polite); the text and
    ///   "Close" LiveSetting 0 (Off). The values are recorded in the test's output, for the words of the Narrator check.
    /// </remarks>
    [Fact(
        Skip = "Diagnostic run, to be undone: the expectation stands, and the theory Probe_LiveRegionChangedCount counts the events while NVDA's test runs after this project."
    )]
    public void TeachingTip_IsReadByUia_AndOpeningRaisesLiveRegionChangedOnce()
    {
        const string Title = "Try saving";
        const string Body = "Your work stays on the disk.";
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            var sent = new List<string>();
            BridgeTee? tee = null;
            var open = Signal.Create(false);
            using var window = new TestWindow(
                () =>
                    Column(
                        Primitive
                            .Button("Save", static () => { })
                            .TeachingTip(open, () => Column(DialogTitle(Elements.Text(Title)), Elements.Text(Body)))
                    ),
                new WindowOptions("UIA teaching tip", 400, 300)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            RunAccessibilityStage(window);

            using UiaComEventCount com = UiaComEventCount.Start((nint)hwnd, 20024);
            object? raised = ListenByUia(
                done =>
                {
                    // The events of one update come one after another: the wait ends a second after the first, so that an
                    // event of a node in the teaching tip, if any, is taken too.
                    var names = new List<string>();
                    var diagnosis = new List<string>();
                    Timer? grace = null;
                    var handler = new AutomationEventHandler(
                        (sender, _) =>
                        {
                            lock (names)
                            {
                                var element = (AutomationElement)sender;
                                names.Add(element.Current.ControlType.ProgrammaticName + " " + element.Current.Name);
                                AutomationProperty? live = AutomationProperty.LookupById(LiveSettingId);
                                object? setting = live is null ? null : element.GetCurrentPropertyValue(live);
                                diagnosis.Add(
                                    $"at {Environment.TickCount64} {element.Current.ControlType.ProgrammaticName} '{element.Current.Name}' id '{element.Current.AutomationId}' "
                                        + $"runtime [{string.Join(",", element.GetRuntimeId())}] live {setting ?? "?"}"
                                );
                                grace ??= new Timer(static state => ((ManualResetEventSlim)state!).Set(), done, 1000, Timeout.Infinite);
                            }
                        }
                    );
                    Automation.AddAutomationEventHandler(
                        AutomationElementIdentifiers.LiveRegionChangedEvent,
                        AutomationElement.FromHandle((nint)hwnd),
                        TreeScope.Subtree,
                        handler
                    );
                    return (handler, () =>
                    {
                        lock (names)
                        {
                            grace?.Dispose();
                            output?.WriteLine("LiveRegionChanged from: " + string.Join("; ", diagnosis));
                            return string.Join("|", names);
                        }
                    });
                },
                () =>
                {
                    tee = new BridgeTee(window.Tree.Accessibility, sent);
                    open.Set(true);
                    RunAccessibilityStage(window);
                }
            );
            output?.WriteLine("COM client: " + com.Stop());
            tee?.Restore();
            output?.WriteLine("Sent: " + string.Join(" / ", sent));
            (string Type, bool Modal, object? Live, object? BodyLive, object? CloseLive) read = ReadByUia(() =>
            {
                AutomationElement tip = AutomationElement
                    .FromHandle((nint)hwnd)
                    .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, Title))
                    ?? throw new InvalidOperationException("UIA found no " + Title + ".");
                bool modal = tip.TryGetCurrentPattern(WindowPattern.Pattern, out object? pattern) && ((WindowPattern)pattern).Current.IsModal;
                using var client = new UiaComClient((nint)hwnd);
                return (
                    tip.Current.ControlType.ProgrammaticName,
                    modal,
                    client.ReadByName(Title, LiveSettingId),
                    client.ReadByName(Body, LiveSettingId),
                    client.ReadByName("Close", LiveSettingId)
                );
            });
            output?.WriteLine($"Raised by: {raised}; {Title}: {read}");

            Assert.Equal("ControlType.Window " + Title, raised);
            Assert.Equal(("ControlType.Window", false, (object?)1, (object?)0, (object?)0), read);
        });
    }

    // The control type of the node of a name, and its LiveSetting, which the managed client does not support and the COM client reads
    // by its id.
    private static (string Type, object? Live) ReadInfoBar(HWND hwnd, string name) =>
        ReadByUia(() =>
        {
            AutomationElement element = AutomationElement
                .FromHandle((nint)hwnd)
                .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name))
                ?? throw new InvalidOperationException("UIA found no " + name + ".");
            using var client = new UiaComClient((nint)hwnd);
            return (element.Current.ControlType.ProgrammaticName, client.ReadByName(name, LiveSettingId));
        });

    // Diagnostic: hands the bridge's changes on and records, for each update, the time and what each node sent holds.
    private sealed class BridgeTee : IAccessibilityBridge
    {
        private readonly AccessibilityTree _tree;
        private readonly IAccessibilityBridge? _inner;
        private readonly List<string> _sent;

        public BridgeTee(AccessibilityTree tree, List<string> sent)
        {
            _tree = tree;
            _inner = tree.Bridge;
            _sent = sent;
            tree.Bridge = this;
        }

        public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes)
        {
            var update = new List<string>();
            foreach (AccessibilityChange change in changes)
            {
                AccessibilityNode? node = _tree.Find(change.Id);
                update.Add($"{change.Kind} {change.Id.Value} {node?.Role} '{node?.Name}' {node?.Live} {node?.States} {node?.Bounds}");
            }

            lock (_sent)
            {
                _sent.Add($"at {Environment.TickCount64} bridge {_inner?.GetType().Name}: " + string.Join("; ", update));
            }

            _inner?.NodesChanged(changes);
        }

        public void Restore() => _tree.Bridge = _inner;
    }
}
