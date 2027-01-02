using XylemUI.Platform.Windows;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The updates the window's accessibility hands AccessKit, with no window: the tests take them in AccessKit's place.
/// </summary>
public sealed class Win32AccessibilityTests
{
    /// <summary>
    /// A node that opens as the focus moves is handed as open, though a client's answer to the events of the update that moves the focus
    /// brings another update in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "more" that a signal opens, a button "next", and a text of a signal; the trees made; the update handed in
    ///   two, as the focus and the open state change together.
    ///
    /// Steps:
    /// - Focus next and open more; settle. While the events of the first update are raised, change the text, and update the tree.
    ///
    /// Expected:
    /// - More than one update, the last of which left AccessKit with "more" as open. Before the fix, the update that came in was handed
    ///   with the open state held back, and took the nodes that waited, so that no later update told it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Push_ThatComesInWhileEventsAreRaised_LosesNoState()
    {
        Signal<bool> open = Signal.Create(false);
        Signal<string> text = Signal.Create("one");
        Element more = default;
        Element next = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                more = Box()
                    .Width(20)
                    .Height(20)
                    .Focusable()
                    .Accessible(Computed.Create(() => Info("more", open.Get())))
                    .OnExpand(() => open.Set(true))
                    .OnCollapse(() => open.Set(false)),
                next = Box().Width(20).Height(20).Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "next" }),
                Elements.Text(() => text.Get())
            )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(more));
        _ = app.PumpAndSettle();
        int updates = 0;
        bool comesIn = false;
        using var provider = new Win32Accessibility(app.Tree.MainWindow, update =>
        {
            AccessKit.TreeUpdateFree(update);
            updates++;
            if (comesIn)
            {
                comesIn = false;
                text.Set("two");
                app.Tree.MainWindow.UpdateAccessibility();
            }
        });
        provider.StartIfAsked();
        AccessibilityNodeId id = app.Tree.MainWindow.Accessibility.Find(more.Node)!.Id;
        bool closed = !provider.SentExpanded(id);

        (updates, comesIn) = (0, true);
        Assert.True(app.Focus(next));
        open.Set(true);
        _ = app.PumpAndSettle();

        Assert.True(closed);
        Assert.False(comesIn);
        Assert.True(updates > 1);
        Assert.True(provider.SentExpanded(id));

        static AccessibilityInfo Info(string name, bool isOpen) =>
            new()
            {
                Role = SemanticsRole.Button,
                Name = name,
                States = SemanticsStates.Expandable | (isOpen ? SemanticsStates.Expanded : SemanticsStates.None),
            };
    }
}
