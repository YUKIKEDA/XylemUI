using System.Windows.Automation;
using XylemUI.Platform.Windows;

namespace XylemUI.Desktop.Tests;

// What row B2a's Core changes write for Windows (design §13.1, "The selection group", "Rating"), as a real UIA client reads it.
public sealed partial class UiaTests
{
    private static readonly string[] RatingSliderNames = ["Stars", "Volume"];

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
                        AutomationElement element = AutomationElement
                            .FromHandle((nint)window.Hwnd)
                            .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name));
                        return (element.Current.ControlType.ProgrammaticName, element.Current.LocalizedControlType);
                    })
                    .ToArray()
            );

            Assert.Equal(("ControlType.Slider", "Rating Slider"), read[0]);
            Assert.Equal("ControlType.Slider", read[1].Type);
            Assert.NotEqual("Rating Slider", read[1].Localized);
        });
}
