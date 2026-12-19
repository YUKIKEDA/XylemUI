using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// What the accessibility tree reads of the Fluent document tabs and stepper (design §13.1, "入れ物の組", the accessibility table): the
// theme's boxes add no role that would take the tabs' names from their labels, and a step's name is its label in every state.
public sealed class FluentTabAccessibilityTests
{
    /// <summary>
    /// A Fluent document tab takes its name from its label, and the tab panel from the selected tab, as a tab without the theme does;
    /// the boxes the theme clips the strip, the label, and the selected tab's feet with are no scroll viewers.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 400 wide, of document tabs "Readme" and "Notes" that can be closed, "Readme" selected, each label a
    ///   text of the item, each content a text.
    ///
    /// Steps:
    /// - Pump; read the tree's tab items, tab panel, and scroll viewers.
    ///
    /// Expected:
    /// - The tab items are named "Readme" and "Notes", and the tab panel "Readme".
    /// - The one scroll viewer is the strip's list, which scrolls when the tabs overflow.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DocumentTabs_Tabs_AreNamedByTheirLabels()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent
                    .DocumentTabs(
                        Signal.Create<IReadOnlyList<string>>(["Readme", "Notes"]),
                        s => s,
                        Signal.Create("Readme"),
                        look => Elements.Text(() => look.Item.Get()),
                        item => Elements.Text(() => "The document " + item.Get()),
                        new TabStripOptions<string> { IsClosable = static _ => true, CloseRequested = static _ => { } }
                    )
                    .Height(96),
            Options(Light) with
            {
                Width = 400,
            }
        );
        _ = app.PumpAndSettle();

        Assert.Equal(["Readme", "Notes"], app.FindByRole(SemanticsRole.TabItem).Select(e => app.AccessibilityOf(e).Name));
        Assert.Equal("Readme", app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.TabPanel))).Name);
        Element scroller = Assert.Single(app.FindByRole(SemanticsRole.ScrollViewer));
        Assert.Equal(app.Tree.Nodes.GetRef(app.FindByRole(SemanticsRole.Tab)[0].Node).Parent, scroller.Node);
    }

    /// <summary>
    /// A Fluent step's name is its label in every state: the number the circle shows is left out of the tree, as the check mark
    /// and the exclamation mark are, and the step's place reaches assistive technology as its place in the set instead.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, 600 wide, of a stepper of "Account" (done), "Profile" (selected), "Review" (in error), and "Finish",
    ///   each label a text of the item, not in order.
    ///
    /// Steps:
    /// - Pump; read the names and the places in the set of the tree's tab items, and the name of the tab panel.
    ///
    /// Expected:
    /// - The tab items are named "Account", "Profile", "Review", and "Finish", with no number, and the tab panel "Profile".
    /// - The tab items' places are 1, 2, 3, and 4, in every state.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stepper_Steps_AreNamedByTheirLabelsInEveryState()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Fluent.Stepper(
                    Signal.Create<IReadOnlyList<string>>(["Account", "Profile", "Review", "Finish"]),
                    s => s,
                    Signal.Create("Profile"),
                    look => Elements.Text(() => look.Item.Get()),
                    item => Elements.Text(() => "The step " + item.Get()),
                    new StepperOptions<string>
                    {
                        IsLinear = false,
                        State = s =>
                            s switch
                            {
                                "Account" => StepState.Completed,
                                "Review" => StepState.Error,
                                _ => StepState.None,
                            },
                    }
                ),
            Options(Light) with
            {
                Width = 600,
            }
        );
        _ = app.PumpAndSettle();

        Assert.Equal(["Account", "Profile", "Review", "Finish"], app.FindByRole(SemanticsRole.TabItem).Select(e => app.AccessibilityOf(e).Name));
        Assert.Equal([1, 2, 3, 4], app.FindByRole(SemanticsRole.TabItem).Select(e => app.AccessibilityOf(e).PositionInSet));
        Assert.Equal("Profile", app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.TabPanel))).Name);
    }
}
