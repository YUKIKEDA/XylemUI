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
    /// whose tail writes its layout values in the theme's effect (PR #1549).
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
        bool laidOut = app.Tree.LayoutRoots.Count > 0;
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
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a part of this test."),
        };
    }
}
