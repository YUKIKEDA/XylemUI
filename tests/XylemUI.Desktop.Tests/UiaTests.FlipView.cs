using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The flip view (row B4, implementation PR 10, design §13.1, "FlipView") as a real UIA client reads it: a list whose current page is
// its selected item, with no buttons while no pointer is over it and the focus is not in it.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// The pages of a flip view have UIA's SelectionItem, the current page selected and the others not, and the list's Selection holds
    /// the current page alone; its buttons are not in the tree while they do not show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA flip view" of 400 × 300 with a flip view of 200 × 100 of the pages "f0", "f1", and "f2", each holding
    ///   its name as text, with buttons; the current key "f0". No pointer is over it, and the focus is not in it.
    ///
    /// Steps:
    /// - On the client's thread, read whether "f0" and "f1" are selected, the names of the list's selection, and whether a node
    ///   named "Next page" is in the tree.
    ///
    /// Expected:
    /// - "f0 True", "f1 False", the selection "f0", and no "Next page".
    /// </remarks>
    [Fact]
    public void FlipView_CurrentPageIsTheSelection_ButtonsHiddenAreNotInTheTree() =>
        ui.Invoke(() =>
        {
            using var window = new TestWindow(
                () =>
                    Localization.Provide(Signal.Create(CldrLocales.En), () =>
                        Primitive
                            .FlipView(
                                Signal.Create<IReadOnlyList<string>>(["f0", "f1", "f2"]),
                                static s => s,
                                Signal.Create("f0"),
                                static item => Box(Elements.Text(() => item.Get())),
                                new FlipViewOptions<string> { Button = static _ => Box().Width(20).Height(20) }
                            )
                            .Width(200)
                            .Height(100)
                    ),
                new WindowOptions("UIA flip view", 400, 300)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            string[] read = ReadByUia<string[]>(() =>
            {
                AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                AutomationElement first = Named(root, "f0");
                var items = (SelectionItemPattern)first.GetCurrentPattern(SelectionItemPattern.Pattern);
                var list = (SelectionPattern)items.Current.SelectionContainer.GetCurrentPattern(SelectionPattern.Pattern);
                var second = (SelectionItemPattern)Named(root, "f1").GetCurrentPattern(SelectionItemPattern.Pattern);
                AutomationElement? next = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Next page"));
                return
                [
                    $"f0 {items.Current.IsSelected}",
                    $"f1 {second.Current.IsSelected}",
                    string.Join(' ', list.Current.GetSelection().Select(static e => e.Current.Name)),
                    next is null ? "no next" : "next",
                ];
            });

            Assert.Equal(["f0 True", "f1 False", "f0", "no next"], read);
        });
}
