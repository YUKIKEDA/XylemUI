using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What row B2b's Core change writes for Windows (design §4.4.1, "Row exceptions", and §13.1, "ツリーから選ぶ Select"): the kind of
// popup a node opens, as AccessKit's node holds it and as a real UIA client reads it in AriaProperties, on a tree select's box.
public sealed unsafe partial class UiaTests
{
    private const int PopupControlTypeId = 30003;
    private const int ComboBoxControlType = 50003;

    /// <summary>
    /// The provider writes AccessKit's has_popup from each value of <see cref="SemanticsPopup"/>, and nothing for None.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window "AccessKit popup" and its provider; a node of the role ComboBox for each of the six values.
    ///
    /// Steps:
    /// - Make each node's AccessKit node; read its has_popup back; free it.
    ///
    /// Expected:
    /// - Not set for None; for Menu, ListBox, Tree, Grid, and Dialog, AccessKit's values 0 to 4 (accesskit.h lines 187 to 191).
    /// </remarks>
    [Fact]
    public void MakeNode_WritesHasPopup_AndNothingForNone() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("AccessKit popup", 200, 200);
            using var provider = new Win32Accessibility(window, new UiTree().MainWindow);
            var written = new List<byte?>();
            foreach (SemanticsPopup popup in Enum.GetValues<SemanticsPopup>())
            {
                nint made = provider.MakeNode(
                    new AccessibilityNode(new AccessibilityNodeId(2), default) { Role = SemanticsRole.ComboBox, Popup = popup }
                );
                try
                {
                    AccessKit.OptionalByte value = AccessKit.NodeHasPopup(made);
                    written.Add(value.HasValue ? value.Value : null);
                }
                finally
                {
                    AccessKit.NodeFree(made);
                }
            }

            Assert.Equal([null, (byte)0, (byte)1, (byte)2, (byte)3, (byte)4], written);
        });

    /// <summary>
    /// A real UIA client reads a tree select's box as a combo box whose AriaProperties say it opens a tree (Issue #1595's decision
    /// 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA tree select" with a tree select of one named "Place".
    ///
    /// Steps:
    /// - On the client's thread, read the control type and the AriaProperties of "Place".
    ///
    /// Expected:
    /// - A combo box, with "haspopup=tree" among its properties.
    /// </remarks>
    [Fact]
    public void TreeSelect_IsReadByUiaAsAComboBoxThatOpensATree() =>
        ui.Invoke(() =>
        {
            Signal<IReadOnlyList<string>> roots = Signal.Create<IReadOnlyList<string>>(["a", "b"]);
            var value = Signal.Create("a");
            using var window = new TestWindow(
                () =>
                    TreeSelect(roots, k => k, _ => roots, _ => false, value, k => k, _ => Box().Width(100).Height(20))
                        .Width(100)
                        .Height(20)
                        .Accessible(new AccessibilityInfo { Name = "Place" }),
                new WindowOptions("UIA tree select", 200, 200),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            (object? type, string properties) = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return (client.ReadByName("Place", PopupControlTypeId), client.ReadByName("Place", AriaPropertiesId) as string ?? string.Empty);
            });

            Assert.Equal(ComboBoxControlType, type);
            Assert.Contains("haspopup=tree", properties, StringComparison.Ordinal);
        });
}
