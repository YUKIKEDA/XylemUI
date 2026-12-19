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
    ///   names of the buttons, and listen to UIA's focus events. A focus change is an event for another element than the one
    ///   UIA reported the focus on last: AccessKit raises the focus again for the same element when the window takes the
    ///   keyboard focus (a WM_KILLFOCUS and a WM_SETFOCUS on the window after Next had the focus gave a second event for Next).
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
                using var events = new BlockingCollection<(string Name, string Id)>();

                // What UIA reported, for the message of a failure: each event's element and the steps, in ms from the start.
                var log = new ConcurrentQueue<string>();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                void Note(string line) => log.Enqueue($"{clock.Elapsed.TotalMilliseconds:F1} ms {line}");
                var onFocus = new AutomationFocusChangedEventHandler(
                    (sender, _) =>
                    {
                        (string Name, string Id) focus = ("?", "?");
                        if (sender is AutomationElement element)
                        {
                            AutomationElement.AutomationElementInformation current = element.Current;
                            focus = (current.Name, string.Join(".", element.GetRuntimeId()));
                            Note(
                                $"focus event: {focus.Name} | id {focus.Id} | {current.ControlType.ProgrammaticName} | framework {current.FrameworkId} | class {current.ClassName} | hwnd {current.NativeWindowHandle}"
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
                // each read has 5 s of its loop's watchdog. An event for the element that has the focus is no change: AccessKit
                // raises the focus again when the window takes the keyboard focus (a WM_KILLFOCUS and a WM_SETFOCUS on the window
                // raised a second event for Next, of the same runtime ID, with no update of the tree).
                string focusedId = string.Empty;
                string FirstChange()
                {
                    while (events.TryTake(out (string Name, string Id) focus, TimeSpan.FromSeconds(4)))
                    {
                        if (focus.Id != focusedId)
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
                    Automation.AddAutomationFocusChangedEventHandler(onFocus);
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
                        while (events.TryTake(out (string Name, string Id) focus, TimeSpan.FromMilliseconds(500)))
                        {
                            if (focus.Id != focusedId)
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
                    _ = ReadByUia(() =>
                    {
                        Automation.RemoveAutomationFocusChangedEventHandler(onFocus);
                        return true;
                    });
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
