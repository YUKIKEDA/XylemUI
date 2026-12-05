using XylemUI.Tests.Strings;

namespace XylemUI.Tests;

// An app's override of a generated dictionary (row LC4, design §4.11, "差し替え"): the function a subtree provides with Override, the
// object it makes for each of the tables (and the 24-hour setting), and the dictionary's own object where it returns null. The
// dictionaries are TestStrings (l10n, no skeleton of j) and HoursStrings (l10n-hours, skeletons of j), as MessagesTests and
// MessageFormatsTests read them.
[Collection(UiThreadGroup.Name)]
public sealed class MessageOverrideTests(UiThreadFixture ui)
{
    /// <summary>
    /// A subtree that provides a function reads the object it makes, which keeps the locale's other messages when it derives from the
    /// locale's class; outside the subtree, and where the function returns null, <c>Use()</c> gives the dictionary's own object.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A signal of the ja tables, provided around a body that calls <c>Use()</c>, and a subtree in it that provides a function
    ///   that makes, for ja's tables alone, an object of a class that derives from TestStringsJa and overrides the title; the
    ///   subtree calls <c>Use()</c> twice.
    ///
    /// Steps:
    /// - Read the title and the greeting inside and outside the subtree; set the signal to the en tables and read the objects.
    ///
    /// Expected:
    /// - The two calls in the subtree gave the same signal. Inside: the override's title and ja's greeting こんにちは、Ann さん.
    ///   Outside: 設定. Under en, where the function returns null: the same object inside and outside, whose title is Settings.
    /// </remarks>
    [Fact]
    public void Override_InASubtree_GivesTheFunctionsObject_AndTheDictionarysWhereItReturnsNull() =>
        ui.Invoke(() =>
        {
            Signal<LocaleData> tables = Signal.Create(CldrLocales.Ja);
            IReadOnlySignal<TestStrings>? outside = null;
            IReadOnlySignal<TestStrings>? inside = null;
            IReadOnlySignal<TestStrings>? again = null;
            ScopeHandle root = Scope.Create(() => _ = Localization.Provide(tables, () =>
                {
                    outside = TestStrings.Use();
                    return TestStrings.Override.Provide(
                        static t => t.Locale.Language == "ja" ? new TitleOverride(t) : null,
                        () =>
                        {
                            inside = TestStrings.Use();
                            again = TestStrings.Use();
                            return default;
                        }
                    );
                }));
            string insideTitle = inside!.Get().Title;
            string insideGreeting = inside.Get().Greeting("Ann");
            string outsideTitle = outside!.Get().Title;
            tables.Set(CldrLocales.En);
            TestStrings english = inside.Get();
            TestStrings outsideEnglish = outside.Get();
            Scope.Dispose(root);

            Assert.Same(inside, again);
            Assert.Equal("設定 (上書き)", insideTitle);
            Assert.Equal("こんにちは、Ann さん", insideGreeting);
            Assert.Equal("設定", outsideTitle);
            Assert.Same(outsideEnglish, english);
            Assert.Equal("Settings", english.Title);
        });

    /// <summary>
    /// The function is called once for each of the tables, the null it returns included: the objects are kept by the function and
    /// the tables, and the signal does not call it again until the tables change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A signal of the ja tables, provided around a subtree that provides a function that counts its calls and makes an override
    ///   for ja and null for en.
    ///
    /// Steps:
    /// - Read the object twice; set the signal to en and read it twice; set it back to ja and read it.
    ///
    /// Expected:
    /// - Two calls, one for ja and one for en. The ja object read last is the one read first.
    /// </remarks>
    [Fact]
    public void Override_IsCalledOnceForEachOfTheTables() =>
        ui.Invoke(() =>
        {
            int calls = 0;
            Signal<LocaleData> tables = Signal.Create(CldrLocales.Ja);
            IReadOnlySignal<TestStrings>? strings = null;
            Func<LocaleData, TestStrings?> function = t =>
            {
                calls++;
                return t.Locale.Language == "ja" ? new TitleOverride(t) : null;
            };
            ScopeHandle root = Scope.Create(() =>
                _ = Localization.Provide(tables, () =>
                    TestStrings.Override.Provide(function, () =>
                    {
                        strings = TestStrings.Use();
                        return default;
                    })
                )
            );
            TestStrings first = strings!.Get();
            _ = strings.Get();
            tables.Set(CldrLocales.En);
            _ = strings.Get();
            _ = strings.Get();
            tables.Set(CldrLocales.Ja);
            TestStrings last = strings.Get();
            Scope.Dispose(root);

            Assert.Equal(2, calls);
            Assert.IsType<TitleOverride>(first);
            Assert.Same(first, last);
        });

    /// <summary>
    /// A dictionary with a skeleton of j gives its function the 24-hour setting too, and keeps an object for each of the tables and
    /// the setting; where the function returns null, the dictionary's object of the setting is given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The en tables and a signal of the 24-hour setting, false, provided around a subtree that provides a function that counts its
    ///   calls and makes, when the setting is false, an object of a class that derives from HoursStringsEn and overrides Clock, and
    ///   null when it is true. (en, not ja: ja's region writes 24-hour time with either setting.)
    ///
    /// Steps:
    /// - Read Time and Clock of 13:05; set the setting to true and read them; set it back to false and read the object.
    ///
    /// Expected:
    /// - False: Now 1:05 PM (U+202F before PM) and the override's Clock. True: Now 13:05 and 13:05 sharp, from the dictionary's
    ///   object. Two calls; the object read last is the one read first.
    /// </remarks>
    [Fact]
    public void Override_OfADictionaryWithJ_TakesTheSetting() =>
        ui.Invoke(() =>
        {
            int calls = 0;
            Signal<bool> setting = Signal.Create(false);
            IReadOnlySignal<HoursStrings>? strings = null;
            Func<LocaleData, bool, HoursStrings?> function = (t, full) =>
            {
                calls++;
                return full ? null : new ClockOverride(t, full);
            };
            ScopeHandle root = Scope.Create(() =>
                _ = Localization.Use24HourFormat.Provide(setting, () =>
                    Localization.Provide(Signal.Create(CldrLocales.En), () =>
                        HoursStrings.Override.Provide(function, () =>
                        {
                            strings = HoursStrings.Use();
                            return default;
                        })
                    )
                )
            );
            HoursStrings twelve = strings!.Get();
            string[] before = [twelve.Time(new(13, 5)), twelve.Clock(new(13, 5))];
            setting.Set(true);
            HoursStrings full = strings.Get();
            string[] after = [full.Time(new(13, 5)), full.Clock(new(13, 5))];
            setting.Set(false);
            HoursStrings last = strings.Get();
            Scope.Dispose(root);

            Assert.Equal(["Now 1:05 PM", "clock (override)"], before);
            Assert.Equal(["Now 13:05", "13:05 sharp"], after);
            Assert.IsNotType<ClockOverride>(full);
            Assert.Equal(2, calls);
            Assert.Same(twelve, last);
        });

    private sealed class TitleOverride(LocaleData tables) : TestStringsJa(tables)
    {
        public override string Title => "設定 (上書き)";
    }

    private sealed class ClockOverride(LocaleData tables, bool use24HourFormat) : HoursStringsEn(tables, use24HourFormat)
    {
        public override string Clock(TimeOnly t) => "clock (override)";

        public override void Clock(ref NodeTextWriter writer, TimeOnly t) => NodeTextWriterExtensions.Write(ref writer, "clock (override)");
    }
}
