using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The value texts of the parts that give the accessibility tree a range (Issue #1537): a move of the focus writes the nodes of the
// part that loses it and the part that takes it, and reads their texts again; with the value and the locale the same, each text is
// the string it was, and the frame allocates nothing. The date and time field's segments are tested in FluentDateTimeTests.
public sealed class RangeTextAllocationTests
{
    /// <summary>
    /// A frame that moves the focus between two sliders, two dials, two ratings, or the thumbs of two range sliders allocates
    /// nothing with the accessibility tree made: each part gives the text of its value it gave before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of a column of two of the part: sliders and dials of the value 30, ratings of the value 3 with stars of
    ///   20 × 20, or range sliders from 20 to 60, whose two thumbs each take the focus; the accessibility tree made, and the first
    ///   part focused by Tab.
    ///
    /// Steps:
    /// - 1,000 runs in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, after 200 to warm up: press Tab and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <param name="part">The part: <c>slider</c>, <c>dial</c>, <c>rating</c>, or <c>range</c>.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("slider")]
    [InlineData("dial")]
    [InlineData("rating")]
    [InlineData("range")]
    public async Task FocusMoves_BetweenTwoRanges_AllocateNothing(string part)
    {
        Func<Element> one = part switch
        {
            "slider" => () => Slider(Signal.Create(30.0)),
            "dial" => () => Dial(Signal.Create(30.0)),
            "range" => () => Slider(Signal.Create(new SliderRange(20, 60))),
            _ => () => Rating(Signal.Create<double?>(3), static _ => Box().Width(20).Height(20)),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(one(), one()));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        void Move(int i)
        {
            _ = app.Keyboard.Press(Key.Tab);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Move);
    }

    /// <summary>
    /// An app's override of the primitives' strings is asked for a rating's label each time the node is written, as before Issue
    /// #1537: its label can read state that is not the value or the locale.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of two ratings of the value 3, under <c>PrimitiveStrings.Override</c> with a class that derives from
    ///   <c>PrimitiveStringsEn</c> and writes its field <c>Mood</c> into the value's label; <c>Mood</c> "calm", the accessibility
    ///   tree made, and the first rating focused by Tab.
    ///
    /// Steps:
    /// - Read the first rating's value; set <c>Mood</c> to "glad", which is no signal; press Tab and settle, which writes both
    ///   ratings' nodes again; read the first rating's value.
    ///
    /// Expected:
    /// - "Rating 3 calm", then "Rating 3 glad".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueText_AnAppsOverride_IsAskedEachTime()
    {
        Moody? moody = null;
        Element first = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            PrimitiveStrings.Override.Provide(
                tables => moody = new Moody(tables),
                () =>
                {
                    first = Rating(Signal.Create<double?>(3), static _ => Box().Width(20).Height(20));
                    return Column(first, Rating(Signal.Create<double?>(3), static _ => Box().Width(20).Height(20)));
                }
            )
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        string? calm = app.AccessibilityOf(first).Value;
        moody!.Mood = "glad";
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();

        Assert.Equal(("Rating 3 calm", "Rating 3 glad"), (calm, app.AccessibilityOf(first).Value));
    }

    /// <summary>
    /// A rating's kept label follows a change of locale: the strings and the number's format are the new locale's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app supporting English and German (CLDR en, de), the OS's language English: a rating of the value 3.5, the
    ///   accessibility tree made.
    ///
    /// Steps:
    /// - Read the value; make the OS's language German and settle; read it; make it English again and settle; read it.
    ///
    /// Expected:
    /// - "Rating, 3.5 of 5", then "Rating, 3,5 of 5" (the test project has no translations, so the words stay English and the
    ///   number takes the German decimal comma), then "Rating, 3.5 of 5" again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueText_AChangeOfLocale_GivesTheNewLocalesText()
    {
        Element rating = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => rating = Rating(Signal.Create<double?>(3.5), static _ => Box().Width(20).Height(20)),
            new HeadlessOptions { SupportedLocales = [CldrLocales.En, CldrLocales.De], SystemLocales = ["en"] }
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        string? english = app.AccessibilityOf(rating).Value;
        app.SetSystemLocales(["de"]);
        _ = app.PumpAndSettle();
        string? german = app.AccessibilityOf(rating).Value;
        app.SetSystemLocales(["en"]);
        _ = app.PumpAndSettle();

        Assert.Equal(("Rating, 3.5 of 5", "Rating, 3,5 of 5", "Rating, 3.5 of 5"), (english, german, app.AccessibilityOf(rating).Value));
    }

    private sealed class Moody(LocaleData tables) : PrimitiveStringsEn(tables)
    {
        public string Mood { get; set; } = "calm";

        public override string RatingValueLabel(double value, long max) => $"Rating {value} {Mood}";

        // The labels of the test read the string form; the writer form writes the same text.
        public override void RatingValueLabel(ref NodeTextWriter writer, double value, long max) => writer.Write(RatingValueLabel(value, max));
    }
}
