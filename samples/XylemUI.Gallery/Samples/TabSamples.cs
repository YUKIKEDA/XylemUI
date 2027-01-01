using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the tabs, stack, and stepper pages (design §13.1, "入れ物").
/// </summary>
internal static class TabSamples
{
    private static readonly TabListAppearance[] Appearances =
    [
        TabListAppearance.Transparent,
        TabListAppearance.Subtle,
        TabListAppearance.SubtleCircular,
        TabListAppearance.FilledCircular,
    ];

    private static readonly TabSize[] Sizes = [TabSize.Small, TabSize.Medium, TabSize.Large];

    /// <summary>
    /// Makes document tabs that the user closes, and a button after them that adds one.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element AddAndClose()
    {
        var count = 3;
        var documents = Signal.Create<IReadOnlyList<string>>(["Document 1", "Document 2", "Document 3"]);
        var selected = Signal.Create("Document 1");
        return Fluent
            .DocumentTabs(
                documents,
                static d => d,
                selected,
                static look => Text(() => look.Item.Get()),
                static item => Text(() => "The content of " + item.Get() + ".").Padding(12),
                new TabStripOptions<string>
                {
                    IsClosable = static _ => true,
                    CloseRequested = d => documents.Set([.. documents.Get().Where(x => x != d)]),
                    Trailing = () =>
                        Fluent.IconButton(
                            FluentIcons.Add20Regular,
                            "Add a document",
                            () =>
                            {
                                string name = "Document " + ++count;
                                documents.Set([.. documents.Get(), name]);
                                selected.Set(name);
                            },
                            ButtonAppearance.Subtle
                        ),
                }
            )
            .Width(560)
            .Height(160);
    }

    /// <summary>
    /// Makes tabs whose look and size two selects change.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Looks()
    {
        var appearance = Signal.Create(TabListAppearance.Transparent);
        var size = Signal.Create(TabSize.Medium);
        var look = Computed.Create(() => (appearance.Get(), size.Get()));
        (TabListAppearance, TabSize)[] looks = [.. Appearances.SelectMany(a => Sizes.Select(s => (a, s)))];
        return Column(
                Row(
                        Fluent.Select(appearance, Appearances, static a => Text(a.ToString())),
                        Fluent.Select(size, Sizes, static s => Text(s.ToString()))
                    )
                    .Gap(12),
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<(TabListAppearance, TabSize)>>(looks),
                    static l => l,
                    look,
                    static l =>
                        Fluent.Tabs(
                            Signal.Create<IReadOnlyList<string>>(["Home", "Files", "Settings"]),
                            static t => t,
                            Signal.Create("Home"),
                            static tab => Text(() => tab.Item.Get()),
                            static item => Text(() => "The page " + item.Get() + ".").Padding(12),
                            appearance: l.Get().Item1,
                            size: l.Get().Item2
                        )
                )
            )
            .Gap(16);
    }

    /// <summary>
    /// Makes a stack of three pages that a tab strip switches.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Switched()
    {
        var page = Signal.Create("Photos");
        var pages = Signal.Create<IReadOnlyList<string>>(["Photos", "Music", "Videos"]);
        return Column(
                Fluent.TabStrip(pages, static p => p, page, static look => Text(() => look.Item.Get())),
                Primitive.Stack(pages, static p => p, page, static item => Text(() => "Your " + item.Get().ToLowerInvariant() + ".")).Padding(12)
            )
            .Gap(8);
    }

    /// <summary>
    /// Makes a stepper of three steps with the buttons that go back and on (neither past an end), and a checkbox that lets the user skip steps.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Steps()
    {
        string[] steps = ["Account", "Profile", "Done"];
        var step = Signal.Create("Account");
        var linear = Signal.Create(true);
        return Column(
                Fluent.Checkbox(Text("Go step by step"), linear),
                Primitive.Stack(
                    Signal.Create<IReadOnlyList<bool>>([true, false]),
                    static l => l,
                    linear,
                    l =>
                        Fluent.Stepper(
                            Signal.Create<IReadOnlyList<string>>(steps),
                            static s => s,
                            step,
                            static look => Text(() => look.Item.Get()),
                            static item => Text(() => "The step " + item.Get() + ".").Padding(12),
                            new StepperOptions<string> { IsLinear = l.Get() }
                        )
                ),
                Row(
                        Fluent
                            .Button(Text("Back"), () => step.Set(steps[Array.IndexOf(steps, step.Get()) - 1]))
                            .Disabled(Computed.Create(() => step.Get() == steps[0])),
                        Fluent
                            .Button(Text("Next"), () => step.Set(steps[Array.IndexOf(steps, step.Get()) + 1]), ButtonAppearance.Primary)
                            .Disabled(Computed.Create(() => step.Get() == steps[^1]))
                    )
                    .Gap(8)
            )
            .Gap(16);
    }
}
