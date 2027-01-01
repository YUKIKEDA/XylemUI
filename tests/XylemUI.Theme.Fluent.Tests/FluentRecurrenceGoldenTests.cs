using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The looks of the Fluent recurrence field (design §13.1, "予定表の繰り返し", "決まりを入れる欄"). 2027-01-04 is a Monday.
public sealed class FluentRecurrenceGoldenTests
{
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// The field in each variant: closed, each kind, a part that is wrong, and a rule it cannot show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; a window of 480 × 520 in "en" of a field that starts on Monday 2027-01-04.
    ///
    /// Steps:
    /// - Set the rule of the case; for "error", then choose no weekday.
    ///
    /// Expected:
    /// - The frame matches the golden: the list alone for no rule and for a rule the fields cannot show, the latter with its
    ///   sentence; else the parts of the kind and the sentence; for the error, its text under the weekdays and no sentence.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="name">The case.</param>
    /// <param name="rrule">The rule's text; <see langword="null"/> for none.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(Looks))]
    public async Task Field_MatchesItsGolden(ThemeVariant variant, string name, string? rrule)
    {
        var problem = Signal.Create<RecurrenceProblem?>(null);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements
                    .Column(
                        Fluent.RecurrenceField(
                            Signal.Create(rrule is null ? null : RecurrenceRule.Parse(rrule)),
                            Signal.Create(new DateOnly(2027, 1, 4)),
                            new RecurrenceFieldOptions { Problem = problem }
                        )
                    )
                    .Padding(24)
                    .Width(480)
                    .Height(520),
            Options(
                variant switch
                {
                    ThemeVariant.Light => Light,
                    ThemeVariant.Dark => Dark,
                    _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
                }
            ) with
            {
                Width = 480,
                Height = 520,
                Renderer = () => new WarpRenderer(),
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        if (name == "error")
        {
            (int x, int y) = app.CenterOf(app.FindByRole(SemanticsRole.Button).First(e => app.AccessibilityOf(e).Name == "Monday"));
            app.Pointer.Move(x, y);
            app.Pointer.Down();
            app.Pointer.Up();
            _ = app.PumpAndSettle();
            Assert.Equal(RecurrenceProblem.NoDays, problem.Peek());
        }

        string suffix = variant switch
        {
            ThemeVariant.Light => "light",
            ThemeVariant.Dark => "dark",
            _ => "high-contrast",
        };
        await app.MatchesGoldenAsync($"fluent-recurrence-{name}-{suffix}.png");
    }

    /// <summary>Returns each look in each variant.</summary>
    /// <returns>The cases.</returns>
    public static TheoryData<ThemeVariant, string, string?> Looks()
    {
        var data = new TheoryData<ThemeVariant, string, string?>();
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark, ThemeVariant.HighContrast })
        {
            data.Add(variant, "closed", null);
            data.Add(variant, "daily", "FREQ=DAILY;INTERVAL=3");
            data.Add(variant, "weekly", "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;COUNT=10");
            data.Add(variant, "monthly", "FREQ=MONTHLY;BYDAY=1MO;UNTIL=20271231");
            data.Add(variant, "yearly", "FREQ=YEARLY;BYMONTH=1;BYMONTHDAY=4");
            data.Add(variant, "error", "FREQ=WEEKLY;BYDAY=MO");
            data.Add(variant, "other", "FREQ=MONTHLY;BYMONTHDAY=1,15");
        }

        return data;
    }
}
