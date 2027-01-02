using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// A switch between the light and the dark theme changes paints only (design §13.2, the setter): the parts that write their layout
// values in the theme's effect at each run allocated and laid out again at each switch before the layout setters wrote nothing for
// an equal value (Issue #1559; the calendar 26,608 B a switch). The density's switch may still allocate (Issue #879).
public sealed class FluentThemeSwitchTests
{
    /// <summary>
    /// Gets the 16 parts whose light and dark switch allocated and laid out again before Issue #1559, and an open teaching tip,
    /// whose tail writes its layout values in the theme's effect (PR #1549), and parts whose hand-written guard PR #1573 removed,
    /// and the select and a large auto-complete field, whose chevron has a margin of its own in Compact.
    /// </summary>
    public static TheoryData<string> PartNames =>
        [
            "Calendar",
            "Card",
            "Keys",
            "Accordion",
            "AvatarGroup",
            "GroupBox",
            "Chip",
            "Expander",
            "SettingsExpander",
            "Field",
            "InfoLabel",
            "Persona",
            "EditableLabel",
            "SettingsCard",
            "Divider",
            "Avatar",
            "TeachingTip",
            "Stepper",
            "SplitView",
            "DocumentTabs",
            "Dock",
            "MenuSeparator",
            "Tabs",
            "CircularTabs",
            "EmptyState",
            "Result",
            "Statistic",
            "Timeline",
            "DescriptionList",
            "Select",
            "AutoComplete",
        ];

    /// <summary>
    /// A part switched between the light and the dark theme lays nothing out and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in English of 900 x 700 that asks for the light theme from a signal, of the part in a column with the padding
    ///   200; settled; the light and the dark theme made before.
    ///
    /// Steps:
    /// - Set the dark theme; read whether a layout is queued; pump; set the light theme; pump. Then, under
    ///   <c>PerformanceAssert.DoesNotAllocate</c>, 20 runs: set the dark theme and pump, set the light theme and pump.
    ///
    /// Expected:
    /// - No layout queued at the switch; 0 bytes in every window.
    /// </remarks>
    /// <param name="name">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(PartNames))]
    public async Task LightDarkSwitch_LaysNothingOut_AndAllocatesNothing(string name)
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        Signal<FluentTheme> window = Signal.Create(light);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                return Column(Part(name)).Padding(200, 200);
            },
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 900,
                Height = 700,
            }
        );
        _ = app.PumpAndSettle();

        window.Set(dark);
        bool laidOut = app.Tree.MainWindow.LayoutRoots.Count > 0;
        _ = app.PumpAndSettle();
        window.Set(light);
        _ = app.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(20, _ =>
        {
            window.Set(dark);
            _ = app.PumpAndSettle();
            window.Set(light);
            _ = app.PumpAndSettle();
        });

        Assert.False(laidOut);
    }

    /// <summary>
    /// Gets the parts whose returned element takes layout values from the theme's effect, and the size an app chains on it.
    /// </summary>
    public static TheoryData<string> ChainedNames =>
        ["Button", "InfoBadge", "MenuSeparator", "TextField", "Select", "NumberBox", "Timeline", "DescriptionList"];

    /// <summary>
    /// A size the app chains on the element a part returns stays at a light, dark, and high-contrast switch, which lays nothing out
    /// for it and allocates nothing; a theme whose stroke width differs writes the theme's value over the app's (PR #1573's review).
    /// ButtonStyle and the other records have no size, so chaining is how an app gives a part its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 900 x 700 that asks for the light theme from a signal, of the part with a size chained on it: a button
    ///   with the smallest width 200 and the padding 30, 30; an info badge with the padding 9, 0; a menu separator 5 high; a text
    ///   field with the smallest height 60 and the padding 30, 30; a select with those and the
    ///   smallest width 100; a number box's increase button, through its SpinButton, 40 wide, 30 high, with corners of 9; a
    ///   timeline and a description list of one item each, with the gap 33. Each but the separator, the spin button, and the two
    ///   lists also has a border of 5 chained. Settled; the themes made before.
    ///
    /// Steps:
    /// - Set the dark theme; read whether a layout is queued; pump; read the sizes. Set the high-contrast theme; pump; read them.
    ///   Under <c>PerformanceAssert.DoesNotAllocate</c>, 10 runs: set the dark theme and pump, set the light theme and pump. Set a
    ///   light theme whose strokeWidthThin is 2 and whose spacingVerticalL and spacingVerticalXL are 7; pump; read the border's
    ///   width, the separator's height, the spin button's width, or the list's gap.
    ///
    /// Expected:
    /// - No layout queued at the dark switch; the chained sizes after the dark and after the high-contrast switch; 0 bytes; after
    ///   the stroke's change, the border 2 wide (2 on the button's left side), the separator 2 high, or the spin button 22 wide
    ///   (24 less the stroke), or the list's gap 7.
    /// </remarks>
    /// <param name="name">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(ChainedNames))]
    public async Task ChainedSize_StaysAtASwitch_AndATokenChangeWritesTheTheme(string name)
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        FluentTheme contrast = FluentTheme.Create(ThemeVariant.HighContrast, Density.Standard, null, DarkContrast);
        FluentTheme thicker = light with
        {
            Sizes = light.Sizes with { StrokeWidths = light.Sizes.StrokeWidths with { StrokeWidthThin = 2 } },
            Spacing = light.Spacing with { SpacingVerticalL = 7, SpacingVerticalXL = 7 },
        };
        Signal<FluentTheme> window = Signal.Create(light);
        Element part = default;
        Element box = default;
        Paint red = Color.FromRgb(0xFF0000);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(window);
                part = name switch
                {
                    "Button" => Fluent.Button(Elements.Text("Save"), static () => { }).MinWidth(200).Padding(30, 30).Border(5, red),
                    "InfoBadge" => Fluent.InfoBadge(Signal.Create(3)).Padding(9, 0).Border(5, red),
                    "MenuSeparator" => Fluent.MenuSeparator().Height(5),
                    "NumberBox" => Spun(),
                    "Select" => Fluent
                        .Select(Signal.Create("a"), (IReadOnlyList<string>)["a", "b"], static s => Elements.Text(s))
                        .MinWidth(100)
                        .MinHeight(60)
                        .Padding(30, 30)
                        .Border(5, red),
                    "Timeline" => Fluent.Timeline(Fluent.TimelineItem(new TimelineItemOptions("Made"))).Gap(33),
                    "DescriptionList" => Fluent.DescriptionList(Fluent.DescriptionItem("Owner", "Ann")).Gap(33),
                    _ => Fluent.TextField(Signal.Create("x")).MinHeight(60).Padding(30, 30).Border(5, red),
                };
                return Column(name == "NumberBox" ? box : part).Padding(20, 20);
            },
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 900,
                Height = 700,
            }
        );
        _ = app.PumpAndSettle();
        string chained = Sizes(app, part);

        window.Set(dark);
        bool laidOut = app.Tree.MainWindow.LayoutRoots.Count > 0;
        _ = app.PumpAndSettle();
        string afterDark = Sizes(app, part);
        window.Set(contrast);
        _ = app.PumpAndSettle();
        string afterContrast = Sizes(app, part);
        window.Set(light);
        _ = app.PumpAndSettle();
        _ = PerformanceAssert.DoesNotAllocate(10, _ =>
        {
            window.Set(dark);
            _ = app.PumpAndSettle();
            window.Set(light);
            _ = app.PumpAndSettle();
        });
        window.Set(thicker);
        _ = app.PumpAndSettle();
        LayoutStyle style = app.Tree.Nodes.GetRef(part.Node).Layout.Style;
        bool themes = name switch
        {
            "MenuSeparator" => style.Height.Equals(Length.Px(2)),
            "NumberBox" => style.Width.Equals(Length.Px(22)),
            "DescriptionList" => (style.Algorithm as LayoutAlgorithm.Grid)?.Props is { } grid
                && (grid.RowGap, grid.ColumnGap) == (LengthPercentage.Px(7), LengthPercentage.Px(8)),
            "Timeline" => (style.Algorithm as LayoutAlgorithm.Flex)?.Props.RowGap.Equals(LengthPercentage.Px(7)) == true,
            _ => style.Border.Left.Equals(LengthPercentage.Px(2)),
        };

        Assert.False(laidOut);
        Assert.Equal((chained, chained), (afterDark, afterContrast));
        Assert.True(themes);

        // The number box, with its increase button chained through SpinButton into part.
        Element Spun()
        {
            box = Fluent.NumberBox(
                Signal.Create<double?>(1),
                new NumberBoxOptions
                {
                    SpinButton = (which, button) => which == NumberBoxButton.Increase ? part = button.Width(40).Height(30).CornerRadius(9) : button,
                }
            );
            return part;
        }
    }

    // The sizes an app chains in ChainedSize_StaysAtASwitch_AndATokenChangeWritesTheTheme, as one text to compare.
    private static string Sizes(HeadlessApp app, Element part)
    {
        LayoutStyle s = app.Tree.Nodes.GetRef(part.Node).Layout.Style;
        CornerRadii? radii = app.Tree.Nodes.GetRef(part.Node).Visual?.Radii;
        return string.Join(
            " ",
            (s.Algorithm as LayoutAlgorithm.Flex)?.Props.RowGap,
            (s.Algorithm as LayoutAlgorithm.Grid)?.Props.RowGap,
            s.Width,
            s.MinWidth,
            s.MinHeight,
            s.Height,
            s.Padding.Left,
            s.Padding.Top,
            s.Border.Left,
            s.Border.Top,
            radii
        );
    }

    private static Element Part(string name)
    {
        var ann = new AvatarOptions { Name = "Ann Lee" };
        return name switch
        {
            "Calendar" => Fluent.Calendar(Signal.Create<DateOnly?>(new DateOnly(2026, 12, 22))),
            "Card" => Fluent.Card(
                Fluent.CardHeader(Elements.Text("Title"), Elements.Text("Description")),
                Fluent.CardFooter(Elements.Text("Footer"))
            ),
            "Keys" => Fluent.Keys(new Keystroke(Key.S, KeyModifiers.Control)),
            "Accordion" => Fluent.Accordion(
                Signal.Create<IReadOnlyList<string>>(["A", "B"]),
                s => s,
                Signal.Create<string?>("A"),
                s => Elements.Text(s),
                _ => Elements.Text("Content")
            ),
            "AvatarGroup" => Fluent.AvatarGroup([ann, new AvatarOptions { Name = "Bo Kim" }, new AvatarOptions { Name = "Cy Ito" }]),
            "GroupBox" => Fluent.GroupBox(Elements.Text("Header"), Elements.Text("Content")),
            "Chip" => Fluent.Chip(Elements.Text("Chip")),
            "Expander" => Fluent.Expander(Signal.Create(true), Elements.Text("Header"), () => Elements.Text("Content")),
            "SettingsExpander" => Fluent.SettingsExpander(Signal.Create(true), Elements.Text("Header"), () => [Elements.Text("Item")]),
            "Field" => Fluent.Field(Elements.Text("Label"), () => Fluent.TextField(Signal.Create("x"))),
            "InfoLabel" => Fluent.InfoLabel(Elements.Text("Email"), () => Elements.Text("Info")),
            "Persona" => Fluent.Persona(new PersonaOptions { Name = "Ann Lee" }),
            "EditableLabel" => Fluent.EditableLabel(Signal.Create("Draft")),
            "SettingsCard" => Fluent.SettingsCard(Elements.Text("Header")),
            "Divider" => Fluent.Divider(),
            "Avatar" => Fluent.Avatar(ann),
            "TeachingTip" => Fluent.TeachingTip(Box().Width(40).Height(20), Signal.Create(true), static () => Elements.Text("Tip")),
            "Stepper" => Fluent.Stepper(
                Signal.Create<IReadOnlyList<string>>(["a", "b", "c"]),
                s => s,
                Signal.Create("b"),
                look => Elements.Text(() => look.Item.Get()),
                item => Elements.Text(() => item.Get())
            ),
            "SplitView" => Fluent.SplitView(
                Signal.Create<IReadOnlyList<string>>(["x", "y"]),
                s => s,
                s => new SplitPane(Signal.Create(1d)) { Name = s },
                item => Elements.Text(() => item.Get())
            ),
            "DocumentTabs" => Fluent.DocumentTabs(
                Signal.Create<IReadOnlyList<string>>(["Home", "Report"]),
                s => s,
                Signal.Create("Report"),
                look => Elements.Text(() => look.Item.Get()),
                _ => Box().Height(40),
                new TabStripOptions<string> { IsClosable = _ => true, CloseRequested = _ => { } }
            ),
            "Dock" => Row(
                    Fluent
                        .Dock(
                            Signal.Create(
                                DockLayout
                                    .Create(id => new DockPanel(Signal.Create(id), () => Box())
                                    {
                                        Kind = id == "Report" ? DockPanelKind.Document : DockPanelKind.Tool,
                                        DefaultPlace = DockSide.Left,
                                    })
                                    .Open("Report")
                                    .Show("Files")
                                    .Show("Search")
                                    .AutoHide("Search", true)
                            )
                        )
                        .FlexGrow(1)
                )
                .Width(500)
                .Height(300),
            "MenuSeparator" => Column(Fluent.MenuSeparator()).Width(100),
            "Tabs" or "CircularTabs" => Fluent.Tabs(
                Signal.Create<IReadOnlyList<string>>(["Home", "Report"]),
                s => s,
                Signal.Create("Home"),
                look => Elements.Text(() => look.Item.Get()),
                item => Elements.Text(() => item.Get()),
                appearance: name == "Tabs" ? TabListAppearance.Transparent : TabListAppearance.FilledCircular
            ),
            "EmptyState" => Fluent.EmptyState(
                new EmptyStateOptions("No results") { Description = "Try another search.", Icon = FluentIcons.Search24Regular },
                Fluent.Button(Elements.Text("Clear"), static () => { })
            ),
            "Result" => Fluent.Result(new ResultOptions("Saved") { Description = "All set.", Severity = InfoSeverity.Success }),
            "Statistic" => Fluent.Statistic("Files", Signal.Create("12")),
            "Timeline" => Fluent.Timeline(
                Fluent.TimelineItem(new TimelineItemOptions("Made") { Time = "9:00" }),
                Fluent.TimelineItem(new TimelineItemOptions("Sent") { Severity = InfoSeverity.Warning })
            ),
            "DescriptionList" => Fluent.DescriptionList(Fluent.DescriptionItem("Owner", "Ann"), Fluent.DescriptionItem("Size", "2 MB")),
            "Select" => Fluent.Select(Signal.Create("a"), (IReadOnlyList<string>)["a", "b"], static s => Elements.Text(s)),
            "AutoComplete" => Fluent.AutoComplete(
                Signal.Create("a"),
                Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                static s => Elements.Text(() => s.Get()),
                static s => s,
                new AutoCompleteOptions<string> { DropDownButton = true },
                size: InputSize.Large
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a part of this test."),
        };
    }
}
