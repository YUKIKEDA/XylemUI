using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What row B3's stepper writes for Windows (design §13.1, "The container group", the accessibility table, and "How it is checked"),
// as a real UIA client reads it.
public sealed unsafe partial class UiaTests
{
    /// <summary>
    /// UIA reads a stepper's step that is done as described "Completed" and one in error as described "Error", in its
    /// FullDescription; a step with neither state has no description (design §13.1, "The container group", round 2's question 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA stepper", whose locale is English whatever the user's languages are, with a stepper of the steps
    ///   "s0" (done), "s1" (in error), and "s2" (no state), "s1" selected.
    ///
    /// Steps:
    /// - On the client's thread, read the FullDescription of each step by its automation id.
    ///
    /// Expected:
    /// - "Completed"; "Error"; an empty description.
    /// </remarks>
    [Fact]
    public void Stepper_StepStates_AreReadByUiaAsFullDescriptions() =>
        ui.Invoke(() =>
        {
            var items = Signal.Create<IReadOnlyList<string>>(["s0", "s1", "s2"]);
            var selected = Signal.Create("s1");
            using var window = new TestWindow(
                () =>
                    Stepper(
                        items,
                        s => s,
                        selected,
                        look => Box().Width(40).Height(20).TestId(look.Item.Get()),
                        _ => Box().Width(50).Height(20),
                        new StepperOptions<string>
                        {
                            State = s =>
                                s switch
                                {
                                    "s0" => StepState.Completed,
                                    "s1" => StepState.Error,
                                    _ => StepState.None,
                                },
                        }
                    ),
                new WindowOptions("UIA stepper", 300, 200)
                {
                    SupportedLocales = [CldrLocales.En],
                    ResolveLocale = static (_, supported) => supported[0],
                },
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;

            object?[] read = ReadByUia(() =>
            {
                using var client = new UiaComClient((nint)hwnd);
                return new[]
                {
                    client.ReadById("s0", FullDescriptionId),
                    client.ReadById("s1", FullDescriptionId),
                    client.ReadById("s2", FullDescriptionId),
                };
            });

            Assert.Equal(("Completed", "Error"), (read[0], read[1]));
            Assert.True(string.IsNullOrEmpty(read[2] as string));
        });

    /// <summary>
    /// UIA reads a split view's splitter as a separator named by the pane it acts on, whose RangeValue is that pane's size in logical
    /// pixels between the sizes the splitter can give it, with the keyboard step; the value is read-only until row AX2 brings
    /// AccessKit's fix (design §13.1, "The container group", round 3's question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA split view" with a split view 202 wide and 100 high of two panes of weight 1, "Files" and "Editor"; the
    ///   first does not collapse, so that the splitter acts on "Editor", whose minimum is 40; the lines are 2 wide.
    ///
    /// Steps:
    /// - On the client's thread, find the separator named "Editor"; read its control type and its RangeValue.
    ///
    /// Expected:
    /// - Separator; the value 100, the minimum 40, the maximum 200, the small change 10, read-only.
    /// </remarks>
    [Fact]
    public void SplitView_Splitter_IsReadByUiaAsARange() =>
        ui.Invoke(() =>
        {
            var panes = Signal.Create<IReadOnlyList<string>>(["Files", "Editor"]);
            using var window = new TestWindow(
                () =>
                    SplitView(
                            panes,
                            s => s,
                            s => new SplitPane(Signal.Create(1.0)) { Name = s, Minimum = s == "Editor" ? 40 : 0 },
                            _ => Box(),
                            new SplitViewOptions { Splitter = _ => Box().Width(2) }
                        )
                        .Width(202)
                        .Height(100),
                new WindowOptions("UIA split view", 300, 200),
                useWarp: true
            );
            (string, double, double, double, double, bool) read = default;

            ActByUia(
                window,
                root =>
                {
                    AutomationElement splitter = root.FindFirst(
                        TreeScope.Descendants,
                        new AndCondition(
                            new PropertyCondition(AutomationElement.NameProperty, "Editor"),
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Separator)
                        )
                    ) ?? throw new InvalidOperationException("UIA found no separator named \"Editor\".");
                    var range = (RangeValuePattern)splitter.GetCurrentPattern(RangeValuePattern.Pattern);
                    read = (
                        splitter.Current.ControlType.ProgrammaticName,
                        range.Current.Value,
                        range.Current.Minimum,
                        range.Current.Maximum,
                        range.Current.SmallChange,
                        range.Current.IsReadOnly
                    );
                },
                () => true
            );

            Assert.Equal(("ControlType.Separator", 100.0, 40.0, 200.0, 10.0, true), read);
        });

    /// <summary>
    /// UIA's ExpandCollapse opens and closes an expander through its header, and an accordion's section through its own header,
    /// which closes the section open before (design §13.1, "a11y").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA expander" with a closed expander whose header is "Details", and an accordion of the sections "One"
    ///   and "Two" that opens one, "One" open.
    ///
    /// Steps:
    /// - Expand "Details" through UIA; run the loop until it is open. Collapse it; run the loop until it is closed. Expand "Two";
    ///   run the loop until it is the open key.
    ///
    /// Expected:
    /// - The expander open, then closed; "Two" open.
    /// </remarks>
    [Fact]
    public void ExpanderAndAccordion_ExpandAndCollapseThroughUia() =>
        ui.Invoke(() =>
        {
            var details = Signal.Create(false);
            var items = Signal.Create<IReadOnlyList<string>>(["One", "Two"]);
            var open = Signal.Create<string?>("One");
            using var window = new TestWindow(
                () =>
                    Column(
                        Expander(details, Elements.Text("Details"), () => Box().Width(40).Height(20)),
                        Accordion(items, s => s, open, s => Elements.Text(s), _ => Box().Width(40).Height(20))
                    ),
                new WindowOptions("UIA expander", 200, 200),
                useWarp: true
            );
            ExpandCollapsePattern Pattern(AutomationElement root, string name) =>
                (ExpandCollapsePattern)Named(root, name).GetCurrentPattern(ExpandCollapsePattern.Pattern);

            ActByUia(window, root => Pattern(root, "Details").Expand(), () => details.Peek());
            RunAccessibilityStage(window);
            bool opened = details.Peek();
            ActByUia(window, root => Pattern(root, "Details").Collapse(), () => !details.Peek());
            RunAccessibilityStage(window);
            bool closed = !details.Peek();
            ActByUia(window, root => Pattern(root, "Two").Expand(), () => open.Peek() == "Two");

            Assert.Equal((true, true, "Two"), (opened, closed, open.Peek()));
        });

    /// <summary>
    /// In an accordion that opens one and does not collapse, UIA reads the open section's header as not enabled, and its Collapse
    /// leaves the section open (design §13.1, "a11y": round 1's question 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA accordion" with an accordion of the sections "One" and "Two" that opens one and does not collapse,
    ///   "One" open.
    ///
    /// Steps:
    /// - On the client's thread, read whether "One" is enabled, and call its Collapse, noting whether UIA refused it as not enabled.
    ///   Run the accessibility stage; read the open key.
    ///
    /// Expected:
    /// - "One" not enabled; the open key still "One", whether UIA refused the call or passed it on.
    /// </remarks>
    [Fact]
    public void Accordion_NotCollapsible_CollapseThroughUiaLeavesItOpen() =>
        ui.Invoke(() =>
        {
            var items = Signal.Create<IReadOnlyList<string>>(["One", "Two"]);
            var open = Signal.Create<string?>("One");
            using var window = new TestWindow(
                () =>
                    Accordion(
                        items,
                        s => s,
                        open,
                        s => Elements.Text(s),
                        _ => Box().Width(40).Height(20),
                        new AccordionOptions { Collapsible = false }
                    ),
                new WindowOptions("UIA accordion", 200, 200),
                useWarp: true
            );
            bool enabled = true;
            ActByUia(
                window,
                root =>
                {
                    AutomationElement one = Named(root, "One");
                    enabled = one.Current.IsEnabled;
                    try
                    {
                        ((ExpandCollapsePattern)one.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
                    }
                    catch (ElementNotEnabledException) { }
                },
                () => true
            );
            RunAccessibilityStage(window);

            Assert.Equal((false, "One"), (enabled, open.Peek()));
        });
}
