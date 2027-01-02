using System.Globalization;
using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The state that can be selected (design §4.4.1, Issue #1473) as AccessKit's node and a real UIA client read it: an item of a list
// that selects nothing has no SelectionItem, so that NVDA does not read it as not selected.
public sealed unsafe partial class UiaTests
{
    // The rows SelectableItems_HaveSelectionItem_AndItemsOfAListThatSelectsNothingHaveNone reads, in order.
    private static readonly string[] SelectableRowNames = ["n0", "s0", "s1", "t0", "u0"];

    /// <summary>
    /// The provider writes AccessKit's selected state for an item that is Selectable or Selected, whatever its role, and none for an
    /// item that is neither, a list's, a list box's, a tree's, and a tab strip's alike (design §4.4.1, "The state that can be
    /// selected"; WinUI's ListViewBase_Partial_Selection.cpp lines 599 to 607).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window "AccessKit selectable" and its provider; nodes of the roles ListItem, ListBoxItem, TreeItem, and TabItem, each with
    ///   no state, Selectable, Selectable and Selected, and Selected alone.
    ///
    /// Steps:
    /// - Make each node's AccessKit node; read its selected state back; free it.
    ///
    /// Expected:
    /// - For each role: not set; false; true; true.
    /// </remarks>
    [Fact]
    public void MakeNode_WritesSelectedOnlyForSelectableOrSelectedItems() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("AccessKit selectable", 200, 200);
            using var provider = new Win32Accessibility(window, new UiTree().MainWindow);
            SemanticsRole[] roles = [SemanticsRole.ListItem, SemanticsRole.ListBoxItem, SemanticsRole.TreeItem, SemanticsRole.TabItem];
            AccessibilityStates[] states =
            [
                AccessibilityStates.None,
                AccessibilityStates.Selectable,
                AccessibilityStates.Selectable | AccessibilityStates.Selected,
                AccessibilityStates.Selected,
            ];
            var read = new List<string>();
            foreach (SemanticsRole role in roles)
            {
                var selected = new List<byte?>();
                foreach (AccessibilityStates state in states)
                {
                    nint made = provider.MakeNode(new AccessibilityNode(new AccessibilityNodeId(2), default) { Role = role, States = state });
                    try
                    {
                        AccessKit.OptionalByte value = AccessKit.NodeIsSelected(made);
                        selected.Add(value.HasValue ? value.Value : null);
                    }
                    finally
                    {
                        AccessKit.NodeFree(made);
                    }
                }

                read.Add($"{role} {string.Join(' ', selected.Select(static s => s?.ToString(CultureInfo.InvariantCulture) ?? "-"))}");
            }

            Assert.Equal(["ListItem - 0 1 1", "ListBoxItem - 0 1 1", "TreeItem - 0 1 1", "TabItem - 0 1 1"], read);
        });

    /// <summary>
    /// The rows of a list box and a tree that select have UIA's SelectionItem, selected or not; the rows of a list box and a tree
    /// whose mode is None have none (design §4.4.1, "The state that can be selected"; WinUI's SelectorItemAutomationPeer_Partial.cpp
    /// lines 76 to 94).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA selectable" with a list box that selects nothing of "n0"; a single list box of "s0" and "s1", "s1"
    ///   selected; a tree that selects nothing of "t0"; a single tree of "u0". Each row holds its name as text.
    ///
    /// Steps:
    /// - On the client's thread, read whether each row has SelectionItem, and its IsSelected when it has.
    ///
    /// Expected:
    /// - "n0": none. "s0": False. "s1": True. "t0": none. "u0": False. Before the change, "n0" and "t0" had SelectionItem, not
    ///   selected, and NVDA read them as not selected.
    /// </remarks>
    [Fact]
    public void SelectableItems_HaveSelectionItem_AndItemsOfAListThatSelectsNothingHaveNone() =>
        ui.Invoke(() =>
        {
            var single = new SelectionModel<string>(SelectionMode.Single);
            single.Select("s1");
            using var window = new TestWindow(
                () =>
                    Column(
                        Primitive
                            .ListBox(SelectableItems("n0"), static s => s, new SelectionModel<string>(SelectionMode.None), SelectableRow)
                            .Height(30),
                        Primitive.ListBox(SelectableItems("s0", "s1"), static s => s, single, SelectableRow).Height(50),
                        SelectableTree("t0", SelectionMode.None),
                        SelectableTree("u0", SelectionMode.Single)
                    ),
                new WindowOptions("UIA selectable", 200, 300),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            string[] read = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                return SelectableRowNames
                    .Select(name =>
                        Named(root, name).TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? item)
                            ? $"{name} {((SelectionItemPattern)item).Current.IsSelected}"
                            : $"{name} none"
                    )
                    .ToArray();
            });

            Assert.Equal(["n0 none", "s0 False", "s1 True", "t0 none", "u0 False"], read);
        });

    private static Signal<IReadOnlyList<string>> SelectableItems(params string[] items) => Signal.Create<IReadOnlyList<string>>(items);

    // A row of 20 that holds its item's name as text, which names the row.
    private static Element SelectableRow(ListRowLook<string> look) => Box(Elements.Text(() => look.Item.Get())).Width(100).Height(20);

    // A tree of one root with no children, in a mode.
    private static Element SelectableTree(string root, SelectionMode mode) =>
        Primitive
            .Tree(
                SelectableItems(root),
                static s => s,
                static _ => SelectableItems(),
                static _ => false,
                Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                new SelectionModel<string>(mode),
                static s => s,
                static look => Box(Elements.Text(() => look.Item.Get())).Width(100).Height(20)
            )
            .Height(30);
}
