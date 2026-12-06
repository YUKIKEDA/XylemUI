using System.Windows.Automation;
using TerraFX.Interop.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Scratch probe of row B3's design PR: a Separator (AccessKit's Splitter) with a range and a handler, beside a Slider.
public sealed unsafe partial class UiaTests
{
    /// <summary>Probe: the read-only flag and SetValue of a Separator with a range, through the managed and the native clients.</summary>
    [Fact]
    public void B3Probe_SeparatorRange() =>
        ui.Invoke(() =>
        {
            var split = new List<double>();
            var slide = new List<double>();
            using var window = new TestWindow(
                () =>
                    Column(
                        Ranged(SemanticsRole.Separator, "Split", 1, 0).Focusable(true).OnSetRangeValue(split.Add),
                        Ranged(SemanticsRole.Slider, "Slide", 1, 0).OnSetRangeValue(slide.Add)
                    ),
                new WindowOptions("UIA splitter", 200, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            string log = string.Empty;
            ActByUia(
                window,
                root =>
                {
                    RangeValuePattern Range(string name) => (RangeValuePattern)Named(root, name).GetCurrentPattern(RangeValuePattern.Pattern);
                    log += $"type={Named(root, "Split").Current.ControlType.ProgrammaticName} ";
                    log += $"splitRO={Range("Split").Current.IsReadOnly} slideRO={Range("Slide").Current.IsReadOnly} ";
                    try
                    {
                        Range("Split").SetValue(41);
                        log += "managedSplit=ok ";
                    }
                    catch (Exception e)
                    {
                        log += $"managedSplit={e.GetType().Name}:{e.HResult:X8} ";
                    }

                    using var client = new UiaComClient((nint)hwnd);
                    log += $"nativeSplit={client.SetRangeValueByName("Split", 42):X8} ";
                    log += $"nativeSlide={client.SetRangeValueByName("Slide", 43):X8} ";
                },
                () => slide.Count > 0
            );
            for (int i = 0; i < 20; i++)
            {
                RunAccessibilityStage(window);
            }

            log += $"split=[{string.Join(",", split)}] slide=[{string.Join(",", slide)}]";
            Assert.Fail("PROBE " + log);
        });
}
