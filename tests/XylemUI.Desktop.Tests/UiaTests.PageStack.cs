using System.Collections.Concurrent;
using System.Windows.Automation;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Row NS1's page stack and back button under the Fluent theme as a real UIA client reads them in Japanese, as Narrator gets them on
// the owner's machine (docs/conventions.md: the words of the Narrator check come from a test that reads the sample's tree through
// UIA).
public sealed partial class UiaTests
{
    /// <summary>
    /// UIA reads samples/PageStack as Narrator gets it (design §13.1, "ページの積み重ね"): the back button is a Button named 戻る,
    /// disabled on the first page; going on with Next moves the focus to the new page's first node and enables the back button;
    /// going back with it moves the focus back to Next.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA page stack" on WARP whose locale is Japanese, under the Fluent theme, of the parts of
    ///   samples/PageStack as its root makes them: the back button over a page stack of the page 1.
    ///
    /// Steps:
    /// - On the client's thread, read the back button's control type, name, and whether it is enabled, and the control types and
    ///   names of the buttons, and listen to UIA's focus events. A focus change is an event of the window's provider (framework
    ///   XylemUI) for another element than the one UIA reported the focus on last. AccessKit raises the focus again for the
    ///   same element when the window takes the keyboard focus (a WM_KILLFOCUS and a WM_SETFOCUS on the window after Next had
    ///   the focus gave a second event for Next). On CI's Windows runner, UIA also reported Next once more after the invoke on an
    ///   element of no framework, not of the window's provider (the comment at FirstChange). The handler hears every window,
    ///   so an event of another window is no change either.
    /// - Focus Next by UIA and wait for its focus change: UIA's SetFocus returns before the window's thread moves the focus, and
    ///   UIA first reports the window, which takes the system's focus.
    /// - Invoke Next; take the first focus change after it, and those of the next 500 ms, while the page 1 goes out; read the
    ///   back button's enabled state.
    /// - Focus the back button by UIA and wait for its focus change: UIA's Invoke reached the window as AccessKit's focus action
    ///   and then its click. AccessKit sends the focus action only for a provider's SetFocus, so the client sets the focus before
    ///   it invokes; on the back button without the focus, UIA reported that focus change before the one of going back in 1 of
    ///   12 runs.
    /// - Invoke the back button and take the first focus change after it.
    /// - Write the lines with each element's localized control type to the test's output, for the words of the Narrator check.
    ///
    /// Expected:
    /// - The back button a Button "戻る", disabled; the buttons "Button of page 1" and "Next"; the focus on Next; the first focus
    ///   change after Next on "Button of page 2", not on the window while the page leaves, and no focus change after it while
    ///   the page goes out; the back button enabled; the focus on the back button; the first focus change after going back on
    ///   "Next", not on the window.
    /// </remarks>
    [Fact]
    public void PageStack_InJapanese_IsReadByUiaAsNarratorGetsIt()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    PageStackTree,
                    new WindowOptions("UIA page stack", 480, 360)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                nint hwnd = (nint)window.Window.Hwnd;
                AutomationElement Find(string name) =>
                    AutomationElement.FromHandle(hwnd).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name))
                    ?? throw new InvalidOperationException("UIA found no " + name + ".");
                void Invoke(string name) => ((InvokePattern)Find(name).GetCurrentPattern(InvokePattern.Pattern)).Invoke();

                // Every focus event UIA reports, in order, with its element's runtime ID: a focus on the window while a page leaves
                // would be one too.
                using var events = new BlockingCollection<(string Name, string Id, string Framework)>();

                // What UIA reported, for the message of a failure: each event's element and the steps, in ms from the start.
                var log = new ConcurrentQueue<string>();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                void Note(string line) => log.Enqueue($"{clock.Elapsed.TotalMilliseconds:F1} ms {line}");
                var onFocus = new AutomationFocusChangedEventHandler(
                    (sender, _) =>
                    {
                        (string Name, string Id, string Framework) focus = ("?", "?", "?");
                        if (sender is AutomationElement element)
                        {
                            AutomationElement.AutomationElementInformation cached = element.Cached;
                            focus = (
                                cached.Name,
                                string.Join(".", (int[])element.GetCachedPropertyValue(AutomationElement.RuntimeIdProperty)),
                                cached.FrameworkId
                            );
                            Note(
                                $"focus event: {focus.Name} | id {focus.Id} | {cached.ControlType.ProgrammaticName} | framework {cached.FrameworkId}"
                            );
                        }
                        else
                        {
                            Note("focus event on no element");
                        }

                        events.Add(focus);
                    }
                );

                // The element UIA reported the focus on last, and the first focus change from it after a step; none within 4 s, as
                // each read has 5 s of its loop's watchdog. Two kinds of event are no change:
                // - One for the element that has the focus: AccessKit raises the focus again when the window takes the keyboard
                //   focus (a WM_KILLFOCUS and a WM_SETFOCUS on the window raised a second event for Next, of the same runtime ID,
                //   with no update of the tree).
                // - One of an element that the window's provider does not make, whose framework is not XylemUI's. On the Windows
                //   runner of CI (run 50476723979), UIA reported Next once more 18 ms after the invoke, before page 2's button, on
                //   an element of runtime ID 42.<hwnd>.4.4 with no framework, not AccessKit's 42.<hwnd>.4.0.6.0.0 of framework
                //   XylemUI. Its likely source is Windows' bridge to MSAA clients: AccessKit answers WM_GETOBJECT for OBJID_CLIENT
                //   with UiaReturnRawElementProvider, which shows the tree to MSAA clients and raises a WinEvent for each focus
                //   event. It was not seen in local runs.
                // - One of another window: the handler hears the whole desktop, and the windows of other processes' tests too (a
                //   test of persons in another process gave the focus to "Available" and "Away" during a local run).
                string windowId = "42." + hwnd.ToString(System.Globalization.CultureInfo.InvariantCulture);
                bool Ours((string Name, string Id, string Framework) focus) =>
                    focus.Framework == "XylemUI" && (focus.Id == windowId || focus.Id.StartsWith(windowId + ".", StringComparison.Ordinal));
                string focusedId = string.Empty;
                string FirstChange()
                {
                    while (events.TryTake(out (string Name, string Id, string Framework) focus, TimeSpan.FromSeconds(4)))
                    {
                        if (Ours(focus) && focus.Id != focusedId)
                        {
                            Note($"taken as a change from {focusedId}: {focus.Name}");
                            focusedId = focus.Id;
                            return focus.Name;
                        }
                    }

                    return "no focus change";
                }

                // Focuses a button by UIA and waits for its focus change. UIA's SetFocus returns before the window's thread moves the
                // focus, and on the first one the window takes the system's focus and UIA reports it before the button.
                string FocusByUia(string name)
                {
                    Note("SetFocus " + name);
                    Find(name).SetFocus();
                    string landed = FirstChange();
                    while (landed == "UIA page stack")
                    {
                        landed = FirstChange();
                    }

                    return landed;
                }

                string[] first = ReadByUia(() =>
                {
                    string Describe(string name)
                    {
                        AutomationElement element = Find(name);
                        return $"{element.Current.ControlType.ProgrammaticName["ControlType.".Length..]} {name} | Enabled:{element.Current.IsEnabled}  ({element.Current.LocalizedControlType})";
                    }

                    string[] described = [Describe("戻る"), Describe("Button of page 1"), Describe("Next")];

                    // The event brings the properties read, so that the handler calls nothing back while the handler is taken
                    // away: a handler that read them from the element made the removal outrun its loop's watchdog in 3 of 30 runs.
                    var cache = new CacheRequest();
                    cache.Add(AutomationElement.NameProperty);
                    cache.Add(AutomationElement.ControlTypeProperty);
                    cache.Add(AutomationElement.FrameworkIdProperty);
                    cache.Add(AutomationElement.RuntimeIdProperty);
                    using (cache.Activate())
                    {
                        Automation.AddAutomationFocusChangedEventHandler(onFocus);
                    }

                    return described;
                });
                try
                {
                    string onNext = ReadByUia(() => FocusByUia("Next"));
                    var pushed = ReadByUia(() =>
                    {
                        Note("Invoke Next");
                        Invoke("Next");
                        string landed = FirstChange();

                        // The page 1 takes 150 ms and more to go out; the focus stays where it landed.
                        var later = new List<string>();
                        while (events.TryTake(out (string Name, string Id, string Framework) focus, TimeSpan.FromMilliseconds(500)))
                        {
                            if (Ours(focus) && focus.Id != focusedId)
                            {
                                later.Add(focus.Name);
                            }
                        }

                        return (Landed: landed, Later: string.Join(", ", later), BackEnabled: Find("戻る").Current.IsEnabled);
                    });
                    string onBackButton = ReadByUia(() => FocusByUia("戻る"));
                    string onBack = ReadByUia(() =>
                    {
                        Note("Invoke 戻る");
                        Invoke("戻る");
                        return FirstChange();
                    });
                    foreach (string line in first)
                    {
                        output?.WriteLine(line);
                    }

                    output?.WriteLine(
                        $"focus after Next: {pushed.Landed}; later changes: [{pushed.Later}]; back enabled: {pushed.BackEnabled}; focus after going back: {onBack}"
                    );

                    Assert.StartsWith("Button 戻る | Enabled:False", first[0], StringComparison.Ordinal);
                    Assert.StartsWith("Button Button of page 1 | Enabled:True", first[1], StringComparison.Ordinal);
                    Assert.StartsWith("Button Next | Enabled:True", first[2], StringComparison.Ordinal);
                    var read = (onNext, pushed.Landed, pushed.Later, pushed.BackEnabled, onBackButton, onBack);
                    Assert.True(
                        read == ("Next", "Button of page 2", string.Empty, true, "戻る", "Next"),
                        $"Read {read}; what UIA reported:{Environment.NewLine}{string.Join(Environment.NewLine, log)}"
                    );
                }
                finally
                {
                    // UIA's removal of a handler waits for the events it is handing out: it outran one loop's watchdog of 5 s in 1
                    // of 30 local runs while other processes' tests ran windows. The loop runs, one watchdog after another, for up
                    // to 30 s, until the client's thread has taken the handler away.
                    var removed = new ManualResetEventSlim();
                    var removing = System.Diagnostics.Stopwatch.StartNew();
                    var removal = TestThread.Start(
                        () =>
                        {
                            try
                            {
                                Automation.RemoveAutomationFocusChangedEventHandler(onFocus);
                            }
                            finally
                            {
                                removed.Set();
                                XylemUI.Platform.Windows.Win32MessageLoop.Wake();
                            }
                        },
                        ApartmentState.MTA
                    );
                    for (int i = 0; i < 6 && !removed.IsSet; i++)
                    {
                        using var watchdog = new LoopWatchdog();
                        LoopTestHelpers.RunLoop(watchdog, () => removed.IsSet, () => { });
                    }

                    output?.WriteLine($"the handler taken away in {removing.ElapsedMilliseconds} ms");
                    Assert.True(removed.IsSet, "UIA did not take the focus handler away within 30 s.");
                    removal.Join();
                    removed.Dispose();
                }
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // The parts of samples/PageStack, as its root makes them: the sample's assembly is not loaded, as its module initializer sets
    // the windows' root wrapper once in a process.
    private static Element PageStackTree()
    {
        var pages = Signal.Create<IReadOnlyList<int>>([1]);
        var link = new PageStackLink();
        return Column(
                Row(Fluent.BackButton(link), Elements.Text(() => $"Page {pages.Get()[^1]} of 3")).Gap(8).AlignItems(AlignItems.Center),
                Fluent.PageStack(pages, static n => n, page => PageStackPage(page.Get(), pages), link)
            )
            .Gap(12)
            .Padding(16);
    }

    private static Element PageStackPage(int number, Signal<IReadOnlyList<int>> pages)
    {
        Element own = Fluent.Button(Elements.Text($"Button of page {number}"), static () => { });
        if (number == 3)
        {
            return Column(Elements.Text($"Page {number}"), own, Elements.Text("This is the last page.")).Gap(8).AlignItems(AlignItems.FlexStart);
        }

        return Column(Elements.Text($"Page {number}"), own, Fluent.Button(Elements.Text("Next"), () => pages.Set([.. pages.Get(), number + 1])))
            .Gap(8)
            .AlignItems(AlignItems.FlexStart);
    }
}
