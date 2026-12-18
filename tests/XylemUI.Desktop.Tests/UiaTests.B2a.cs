using System.Windows.Automation;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row B2a's Core changes write for Windows (design §13.1, "The selection group", "Rating"), as a real UIA client reads it.
public sealed partial class UiaTests
{
    private static readonly string[] RatingSliderNames = ["Stars", "Volume"];

    // The swatch picker and its swatches whose control types SelectionGroup_InJapanese_IsReadByUiaAsNarratorGetsIt reads.
    private static readonly string[] SwatchNames = ["Color", "#a", "#b"];

    /// <summary>
    /// The text of what kind of part a node is reaches UIA as its LocalizedControlType, over the one of its role; a node with none
    /// keeps its role's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window "UIA rating" whose tree holds two sliders: "Stars" with the text "Rating Slider", and "Volume" with none.
    ///
    /// Steps:
    /// - Read each slider's control type and localized control type through UIA.
    ///
    /// Expected:
    /// - Both sliders; "Rating Slider" for "Stars", and not "Rating Slider" for "Volume".
    /// </remarks>
    [Fact]
    public void RoleDescription_IsTheLocalizedControlType() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("UIA rating", 200, 200);
            var tree = new UiTree { Title = "UIA rating" };
            using var provider = new Win32Accessibility(window, tree);
            window.Accessibility = provider;
            Handle<UiNode> root = tree.CreateNode(new LayoutStyle());
            foreach (string name in RatingSliderNames)
            {
                Handle<UiNode> slider = tree.CreateNode(new LayoutStyle { Width = Length.Px(100), Height = Length.Px(20) });
                tree.SetAccessibility(
                    slider,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Slider,
                        Name = name,
                        Range = new SemanticsRange(0, 5, 2, 1, 1),
                    }
                );
                if (name == "Stars")
                {
                    tree.SetAccessibilityRoleDescription(slider, "Rating Slider");
                }

                tree.AppendChild(root, slider);
            }

            Invalidation.NotifyWindowResized(tree, root, new Size(200, 200));
            LayoutEngine.RunLayoutPass(tree);

            (string Type, string Localized)[] read = ReadByUia(() =>
                RatingSliderNames
                    .Select(name =>
                    {
                        Trace("cctor AutomationElement");
                        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(AutomationElement).TypeHandle);
                        Trace("FromHandle");
                        AutomationElement r = AutomationElement.FromHandle((nint)window.Hwnd);
                        Trace("PropertyCondition");
                        var c = new PropertyCondition(AutomationElement.NameProperty, name);
                        Trace("FindFirst");
                        AutomationElement element = r.FindFirst(TreeScope.Descendants, c);
                        Trace("ControlType");
                        string ct = element.Current.ControlType.ProgrammaticName;
                        Trace("Localized");
                        string l = element.Current.LocalizedControlType;
                        Trace("props done");
                        return (ct, l);
                    })
                    .ToArray()
            );

            Assert.Equal(("ControlType.Slider", "Rating Slider"), read[0]);
            Assert.Equal("ControlType.Slider", read[1].Type);
            Assert.NotEqual("Rating Slider", read[1].Localized);
        });

    /// <summary>
    /// The selection group's parts as Narrator gets them in a window in Japanese (issue #1043, the Narrator check of
    /// samples/Selection): a rating's kind is the Japanese text; each swatch is a radio button named by its color, in a group named
    /// by the app; a range slider's start thumb has the range up to the end thumb's value, and its number as its Value, which
    /// Narrator reads in place of its share of that range (issue #1043, item 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA selection" on WARP, its locales English and Japanese, Japanese chosen (this test app declares ja): a
    ///   range slider of 10 to 80 whose thumbs are "Low" and "High"; a rating "Rating" of 3; a swatch picker "Color" of "#a" and
    ///   "#b" with "#b" chosen.
    ///
    /// Steps:
    /// - On the client's thread, read the localized control type of "Rating"; the control type of "Color", "#a", and "#b"; the
    ///   range of "Low" and its Value.
    ///
    /// Expected:
    /// - "Rating" is a 評価スライダー (primitives_ja.arb); "Color" a group, "#a" and "#b" radio buttons; "Low" 0 to 80 at 10, its
    ///   Value "10".
    /// </remarks>
    [Fact]
    public void SelectionGroup_InJapanese_IsReadByUiaAsNarratorGetsIt() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                () =>
                    Column(
                        Primitive
                            .Slider(Signal.Create(new SliderRange(10, 80)), new SliderOptions { StartName = "Low", EndName = "High" })
                            .Width(200)
                            .Height(20),
                        Primitive
                            .Rating(Signal.Create<double?>(3), _ => Box().Width(10).Height(10))
                            .Accessible(new AccessibilityInfo { Name = "Rating" }),
                        Primitive
                            .SwatchPicker(
                                Signal.Create<string?>("b"),
                                ["a", "b"],
                                _ => Box().Width(10).Height(10),
                                new SwatchPickerOptions<string> { NameOf = item => "#" + item }
                            )
                            .Accessible(new AccessibilityInfo { Name = "Color" })
                    ),
                new WindowOptions("UIA selection", 300, 300)
                {
                    SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                    ResolveLocale = static (_, supported) => supported[1],
                },
                useWarp: true
            );

            nint hwnd = (nint)window.Window.Hwnd;
            (string Kind, string[] Types, (double Min, double Max, double Value) Low, string LowValue) read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                AutomationElement Named(string name) =>
                    root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
                var range = (RangeValuePattern)Named("Low").GetCurrentPattern(RangeValuePattern.Pattern);
                return (
                    Named("Rating").Current.LocalizedControlType,
                    SwatchNames.Select(name => Named(name).Current.ControlType.ProgrammaticName).ToArray(),
                    (range.Current.Minimum, range.Current.Maximum, range.Current.Value),
                    ((ValuePattern)Named("Low").GetCurrentPattern(ValuePattern.Pattern)).Current.Value
                );
            });

            Assert.Equal("評価スライダー", read.Kind);
            Assert.Equal(["ControlType.Group", "ControlType.RadioButton", "ControlType.RadioButton"], read.Types);
            Assert.Equal((0d, 80d, 10d), read.Low);
            Assert.Equal("10", read.LowValue);
        });
}
