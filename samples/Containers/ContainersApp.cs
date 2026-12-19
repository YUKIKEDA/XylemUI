using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Containers;

/// <summary>
/// The app of the real-machine check of row B3 (design §13.1, "入れ物の組"): one of each Fluent part of the row, and a line of text
/// that says each part's state, so that what a screen reader reads and what each key does can be compared.
/// </summary>
public static class ContainersApp
{
    private static readonly string[] Tabs = ["Home", "Files", "Settings"];

    private static readonly string[] Documents = ["Readme", "Notes", "Todo"];

    private static readonly string[] Steps = ["Account", "Profile", "Review", "Finish"];

    private static readonly string[] Panes = ["Left", "Right"];

    private static readonly string[] Sections = ["General", "Privacy", "About"];

    /// <summary>
    /// Makes the root: the line of the states, then the parts in the order of the design's table of roles.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var tab = Signal.Create("Home");
        var documents = Signal.Create<IReadOnlyList<string>>(Documents);
        var document = Signal.Create("Readme");
        var step = Signal.Create("Profile");
        var left = Signal.Create(1d);
        var right = Signal.Create(1d);
        var expanded = Signal.Create(false);
        var section = Signal.Create<string?>("General");

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write($"tab {tab.Get()}, document {document.Get()} of {documents.Get().Count}, step {step.Get()}; ");
                        int share = (int)Math.Round(100 * left.Get() / (left.Get() + right.Get()));
                        text.Write($"left pane {share}%, expander {(expanded.Get() ? "open" : "closed")}, section {section.Get() ?? "none"}");
                    }
                ),
                Fluent
                    .Tabs(
                        Signal.Create<IReadOnlyList<string>>(Tabs),
                        s => s,
                        tab,
                        look => Text(() => look.Item.Get()),
                        item => Text(() => "The page " + item.Get())
                    )
                    .Height(80),
                Fluent
                    .DocumentTabs(
                        documents,
                        s => s,
                        document,
                        look => Text(() => look.Item.Get()),
                        item => Text(() => "The document " + item.Get()),
                        new TabStripOptions<string>
                        {
                            IsClosable = static _ => true,
                            CloseRequested = s => documents.Set([.. documents.Get().Where(d => d != s)]),
                        }
                    )
                    .Height(96),
                Fluent.Stepper(
                    Signal.Create<IReadOnlyList<string>>(Steps),
                    s => s,
                    step,
                    look => Text(() => look.Item.Get()),
                    item => Text(() => "The step " + item.Get()),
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
                        IsEnabled = s => s != "Finish",
                    }
                ),
                Fluent
                    .SplitView(
                        Signal.Create<IReadOnlyList<string>>(Panes),
                        s => s,
                        s => new SplitPane(s == "Left" ? left : right) { Name = s, Minimum = 80 },
                        item => Text(() => "The " + item.Get() + " pane")
                    )
                    .Height(80),
                Fluent.Expander(expanded, Text("Advanced options"), () => Text("The advanced options")),
                Fluent.Accordion(
                    Signal.Create<IReadOnlyList<string>>(Sections),
                    s => s,
                    section,
                    s => Text(s),
                    item => Text(() => "The " + item.Get() + " settings"),
                    new AccordionOptions { HeadingLevel = 3 }
                ),
                Fluent.GroupBox(
                    Primitive.AccessText("_Display"),
                    Column(Fluent.Checkbox(Text("Wrap lines"), Signal.Create(true)), Fluent.Checkbox(Text("Show spaces"), Signal.Create(false)))
                        .Gap(4)
                )
            )
            .Padding(24)
            .Gap(12);
    }
}
