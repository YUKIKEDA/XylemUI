using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Diagnostic, to be removed: how many LiveRegionChanged events a UIA client gets when a polite named node joins the tree.
public sealed partial class UiaTests
{
    /// <summary>
    /// Diagnostic: counts the LiveRegionChanged events of one node that joins the tree, by its role and where it is.
    /// </summary>
    /// <param name="kind">The node.</param>
    [Theory]
    [InlineData("dialog-in-tree")]
    [InlineData("group-in-tree")]
    [InlineData("status-in-tree")]
    [InlineData("tip-no-title")]
    public void Probe_LiveRegionChangedCount(string kind)
    {
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        ui.Invoke(() =>
        {
            var open = Signal.Create(false);
            SemanticsRole role = kind switch
            {
                "dialog-in-tree" => SemanticsRole.Dialog,
                "status-in-tree" => SemanticsRole.Status,
                _ => SemanticsRole.Group,
            };
            using var window = new TestWindow(
                () =>
                    kind == "tip-no-title"
                        ? Column(Primitive.Button("Save", static () => { }).TeachingTip(open, () => Elements.Text("Body")))
                        : Column(
                            Primitive.Button("Save", static () => { }),
                            Show(open, () =>
                                Box()
                                    .Width(100)
                                    .Height(30)
                                    .Accessible(
                                        new AccessibilityInfo
                                        {
                                            Role = role,
                                            Name = "Probe",
                                            Live = SemanticsLive.Polite,
                                        }
                                    )
                            )
                        ),
                new WindowOptions("UIA probe", 400, 300)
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
                    var names = new List<string>();
                    Timer? grace = null;
                    var handler = new AutomationEventHandler(
                        (sender, _) =>
                        {
                            lock (names)
                            {
                                var element = (AutomationElement)sender;
                                names.Add(
                                    $"at {Environment.TickCount64} {element.Current.ControlType.ProgrammaticName} '{element.Current.Name}' "
                                        + $"[{string.Join(",", element.GetRuntimeId())}]"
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
                            return string.Join(" | ", names);
                        }
                    });
                },
                () =>
                {
                    open.Set(true);
                    RunAccessibilityStage(window);
                }
            );
            output?.WriteLine("COM client: " + com.Stop());
            output?.WriteLine($"Probe {kind}: {raised}");
        });
    }
}
