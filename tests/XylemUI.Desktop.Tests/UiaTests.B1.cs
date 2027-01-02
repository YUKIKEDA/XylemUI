using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What row B1's Core changes write for Windows (design §13.1, "The state that can be checked"), as a real UIA client reads it.
public sealed unsafe partial class UiaTests
{
    // The buttons CheckableButton_HasToggleOffAndNoInvoke_AndAPlainButtonKeepsInvoke reads, in order.
    private static readonly string[] CheckableNames = ["Bold", "Italic", "Plain"];

    /// <summary>
    /// The provider writes AccessKit's toggled state from Checkable, Checked, and Mixed for a role that does not toggle by itself
    /// (design §13.1, "The state that can be checked", and §4.4.1): Mixed before Checked before Checkable.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window "AccessKit checkable" and its provider; five nodes of the role Button: Checkable; Checkable and Checked;
    ///   Checkable and Mixed; Checked alone; none of them.
    ///
    /// Steps:
    /// - Make each node's AccessKit node; read its toggled state back; free it.
    ///
    /// Expected:
    /// - False; true; mixed; true; not set.
    /// </remarks>
    [Fact]
    public void MakeNode_WritesToggledFromCheckableCheckedAndMixed() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("AccessKit checkable", 200, 200);
            using var provider = new Win32Accessibility(window, new UiTree().MainWindow);
            AccessibilityStates[] states =
            [
                AccessibilityStates.Checkable,
                AccessibilityStates.Checkable | AccessibilityStates.Checked,
                AccessibilityStates.Checkable | AccessibilityStates.Mixed,
                AccessibilityStates.Checked,
                AccessibilityStates.None,
            ];
            var toggled = new List<byte?>();
            foreach (AccessibilityStates state in states)
            {
                nint made = provider.MakeNode(
                    new AccessibilityNode(new AccessibilityNodeId(2), default) { Role = SemanticsRole.Button, States = state }
                );
                try
                {
                    AccessKit.OptionalByte value = AccessKit.NodeToggled(made);
                    toggled.Add(value.HasValue ? value.Value : null);
                }
                finally
                {
                    AccessKit.NodeFree(made);
                }
            }

            Assert.Equal([AccessKit.ToggledFalse, AccessKit.ToggledTrue, AccessKit.ToggledMixed, AccessKit.ToggledTrue, null], toggled);
        });

    /// <summary>
    /// A button that is Checkable has UIA's Toggle and not Invoke while it is off, and is On while Checked; a button with neither
    /// keeps Invoke and has no Toggle (design §13.1, "The state that can be checked").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA checkable" with three buttons, each with a click handler: "Bold" Checkable, "Italic" Checkable and Checked, "Plain" with no
    ///   state.
    ///
    /// Steps:
    /// - On the client's thread, read each one's toggle state (none without Toggle) and whether it has Invoke.
    ///
    /// Expected:
    /// - "Bold": Off, no Invoke. "Italic": On, no Invoke. "Plain": no Toggle, Invoke.
    /// </remarks>
    [Fact]
    public void CheckableButton_HasToggleOffAndNoInvoke_AndAPlainButtonKeepsInvoke() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                () =>
                    Column(
                        Checkable("Bold", SemanticsStates.Checkable),
                        Checkable("Italic", SemanticsStates.Checkable | SemanticsStates.Checked),
                        Checkable("Plain", SemanticsStates.None)
                    ),
                new WindowOptions("UIA checkable", 200, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            (ToggleState?, bool)[] read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                return CheckableNames
                    .Select(name =>
                    {
                        AutomationElement button = Named(root, name);
                        ToggleState? toggle = button.TryGetCurrentPattern(TogglePattern.Pattern, out object? t)
                            ? ((TogglePattern)t).Current.ToggleState
                            : null;
                        return (toggle, button.TryGetCurrentPattern(InvokePattern.Pattern, out _));
                    })
                    .ToArray();
            });

            Assert.Equal([(ToggleState.Off, false), (ToggleState.On, false), (null, true)], read);
        });

    // A box 10 high with a click handler, of the role Button, a name, and the app's states.
    private static Element Checkable(string name, SemanticsStates states) =>
        Box()
            .Width(50)
            .Height(10)
            .OnClick(static () => { })
            .Accessible(
                new AccessibilityInfo
                {
                    Role = SemanticsRole.Button,
                    Name = name,
                    States = states,
                }
            );
}
