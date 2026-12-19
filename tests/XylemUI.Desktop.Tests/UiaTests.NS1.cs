using System.Diagnostics;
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
    /// UIA reads samples/Navigation as Narrator gets it (design §13.1, "ページの積み重ね"): the back button is a Button named 戻る,
    /// disabled on the first page; going on with Next moves the focus to the new page's first node and enables the back button;
    /// going back with it moves the focus back to Next.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA navigation" on WARP whose locale is Japanese, under the Fluent theme, of the parts of
    ///   samples/Navigation as its root makes them: the back button over a page stack of the page 1.
    ///
    /// Steps:
    /// - On the client's thread, read the back button's control type, name, and whether it is enabled, and the control types and
    ///   names of the buttons; focus Next and invoke it; wait until the focus is on another element than Next and the window (on
    ///   which UIA puts it while the page leaves), and read its name and the back button's enabled state; invoke the back button;
    ///   wait until the focus moves again the same way, and read its name. Write the lines with
    ///   each element's localized control type to the test's output, for the words of the Narrator check.
    ///
    /// Expected:
    /// - The back button a Button "戻る", disabled; the buttons "Button of page 1" and "Next"; after Next, the focus on "Button of
    ///   page 2" and the back button enabled; after going back, the focus on "Next".
    /// </remarks>
    [Fact]
    public void Navigation_InJapanese_IsReadByUiaAsNarratorGetsIt()
    {
        // TestContext.Current does not flow to the fixture's UI thread; read it here.
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            TestRootWrapper.Inner = FluentRoot.Wrap;
            try
            {
                using var window = new TestWindow(
                    NavigationTree,
                    new WindowOptions("UIA navigation", 480, 360)
                    {
                        SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                        ResolveLocale = static (_, supported) => supported[1],
                    },
                    useWarp: true
                );
                nint hwnd = (nint)window.Window.Hwnd;
                var read = ReadByUia(() =>
                {
                    AutomationElement root = AutomationElement.FromHandle(hwnd);
                    AutomationElement Find(string name) =>
                        root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name))
                        ?? throw new InvalidOperationException("UIA found no " + name + ".");
                    string[] Describe(params string[] names) =>
                        [
                            .. names.Select(name =>
                            {
                                AutomationElement element = Find(name);
                                return $"{element.Current.ControlType.ProgrammaticName["ControlType.".Length..]} {name} | Enabled:{element.Current.IsEnabled}  ({element.Current.LocalizedControlType})";
                            }),
                        ];

                    // The name of the element the focus lands on next, other than the one before it and the window: while the page
                    // shown leaves, its node has given up the focus, and UIA reports the window.
                    string FocusAfter(string before)
                    {
                        var clock = Stopwatch.StartNew();
                        while (clock.Elapsed < TimeSpan.FromSeconds(10))
                        {
                            string name = AutomationElement.FocusedElement.Current.Name;
                            if (name != before && name != "UIA navigation")
                            {
                                return name;
                            }

                            Thread.Sleep(20);
                        }

                        return before;
                    }

                    string[] first = Describe("戻る", "Button of page 1", "Next");
                    AutomationElement next = Find("Next");
                    next.SetFocus();
                    ((InvokePattern)next.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    string onPushed = FocusAfter("Next");
                    bool backEnabled = Find("戻る").Current.IsEnabled;
                    ((InvokePattern)Find("戻る").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    string onBack = FocusAfter(onPushed);
                    return (First: first, OnPushed: onPushed, BackEnabled: backEnabled, OnBack: onBack);
                });
                foreach (string line in read.First)
                {
                    output?.WriteLine(line);
                }

                output?.WriteLine($"focus after Next: {read.OnPushed}; back enabled: {read.BackEnabled}; focus after going back: {read.OnBack}");

                Assert.StartsWith("Button 戻る | Enabled:False", read.First[0], StringComparison.Ordinal);
                Assert.StartsWith("Button Button of page 1 | Enabled:True", read.First[1], StringComparison.Ordinal);
                Assert.StartsWith("Button Next | Enabled:True", read.First[2], StringComparison.Ordinal);
                Assert.Equal(("Button of page 2", true, "Next"), (read.OnPushed, read.BackEnabled, read.OnBack));
            }
            finally
            {
                TestRootWrapper.Inner = null;
            }
        });
    }

    // The parts of samples/Navigation, as its root makes them: the sample's assembly is not loaded, as its module initializer sets
    // the windows' root wrapper once in a process.
    private static Element NavigationTree()
    {
        var pages = Signal.Create<IReadOnlyList<int>>([1]);
        var link = new PageStackLink();
        return Column(
                Row(Fluent.BackButton(link), Elements.Text(() => $"Page {pages.Get()[^1]} of 3")).Gap(8).AlignItems(AlignItems.Center),
                Fluent.PageStack(pages, static n => n, page => NavigationPage(page.Get(), pages), link)
            )
            .Gap(12)
            .Padding(16);
    }

    private static Element NavigationPage(int number, Signal<IReadOnlyList<int>> pages)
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
