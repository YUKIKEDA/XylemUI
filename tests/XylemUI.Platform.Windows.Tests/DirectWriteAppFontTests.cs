using XylemUI.Text;

namespace XylemUI.Platform.Windows.Tests;

// The fonts an app registers (design §4.5, "App fonts", row IC1) through DirectWriteFontProvider: a collection of their own, the
// base collection of a request for their family. The test fonts are the bundled fallback font renamed, ASCII only
// (tests/XylemUI.Text.Tests/Fonts/README.md). A registered font stays for the process; "Gabriola" is registered by one test alone.
[Collection(UiThreadGroup.Name)]
public sealed class DirectWriteAppFontTests(UiThreadFixture ui)
{
    private const string Family = "XylemUI Test App";
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");

    /// <summary>
    /// A registered family resolves to the registered face nearest the weight asked for, and the characters it lacks go to the
    /// system's fallback.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The regular (400) and bold (700) test app fonts are registered; the provider over the system fonts.
    ///
    /// Steps:
    /// - Resolve "Ab日本" in "XylemUI Test App" from 0 and from 2 at weight 400, and from 0 at weight 700.
    ///
    /// Expected:
    /// - From 0: the registered regular font for 2 characters. From 2: Yu Gothic UI for the 2 kanji, which the registered font
    ///   lacks. At 700: the registered bold font.
    /// </remarks>
    [Fact]
    public void RegisteredFamily_TakesItsFont_AndTheFallbackForWhatItLacks() =>
        ui.Invoke(() =>
        {
            AppFonts.Add(Read("XylemUITestApp-Regular.ttf"));
            AppFonts.Add(Read("XylemUITestApp-Bold.ttf"));
            using var provider = new DirectWriteFontProvider();
            var request = new FontRequest(Family, FontWeight.Normal, FontSlant.Normal, FontStretch.Normal);

            FontMatch latin = provider.ResolveFont("Ab日本", 0, Japanese, request);
            FontMatch bold = provider.ResolveFont("Ab日本", 0, Japanese, request with { Weight = FontWeight.Bold });

            Assert.Same(Face(400), latin.Font);
            Assert.Equal(2, latin.Length);
            Assert.Same(Face(700), bold.Font);
            if (!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "YuGothR.ttc")))
            {
                Assert.Skip("Yu Gothic UI is not installed.");
            }

            FontMatch kanji = provider.ResolveFont("Ab日本", 2, Japanese, request);
            Assert.Equal(("Yu Gothic UI", 2), (kanji.Font!.FamilyName, kanji.Length));
        });

    /// <summary>
    /// A registered text font gives its digits to text, not to a keycap, which the emoji font of Windows draws (design §4.5, "The
    /// font of an emoji").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The regular test app font, which has the digits and no emoji, is registered; Windows has Segoe UI Emoji.
    ///
    /// Steps:
    /// - Resolve "1" with U+FE0F and U+20E3, then "1" alone, in "XylemUI Test App".
    ///
    /// Expected:
    /// - Segoe UI Emoji for the three characters of the keycap; the registered font for the digit.
    /// </remarks>
    [Fact]
    public void Keycap_InATextFontOfTheApp_TakesTheEmojiFont() =>
        ui.Invoke(() =>
        {
            if (!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf")))
            {
                Assert.Skip("Segoe UI Emoji is not installed.");
            }

            AppFonts.Add(Read("XylemUITestApp-Regular.ttf"));
            using var provider = new DirectWriteFontProvider();
            var request = new FontRequest(Family, FontWeight.Normal, FontSlant.Normal, FontStretch.Normal);

            FontMatch keycap = provider.ResolveFont("1\uFE0F\u20E3", 0, Japanese, request);
            FontMatch digit = provider.ResolveFont("1", 0, Japanese, request);

            Assert.Equal(("Segoe UI Emoji", 3), (keycap.Font!.FamilyName, keycap.Length));
            Assert.Same(Face(400), digit.Font);
        });

    /// <summary>
    /// A registered font made for emoji draws the emoji it has, also the ones U+FE0F makes emoji, before the emoji font of Windows,
    /// which draws the ones it lacks (design §4.5, "The font of an emoji").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The test emoji font, which has U+1F600 and U+2764 alone, is registered; Windows has Segoe UI Emoji.
    ///
    /// Steps:
    /// - Resolve the grinning face, the heart with U+FE0F, and a keycap, in "XylemUI Test Emoji".
    ///
    /// Expected:
    /// - The registered font for the whole of the first two; Segoe UI Emoji for the keycap.
    /// </remarks>
    [Fact]
    public void Emoji_InAnEmojiFontOfTheApp_TakesThatFont() =>
        ui.Invoke(() =>
        {
            if (!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf")))
            {
                Assert.Skip("Segoe UI Emoji is not installed.");
            }

            AppFonts.Add(Read("XylemUITestEmoji.ttf"));
            using var provider = new DirectWriteFontProvider();
            var request = new FontRequest("XylemUI Test Emoji", FontWeight.Normal, FontSlant.Normal, FontStretch.Normal);

            FontMatch face = provider.ResolveFont("\U0001F600", 0, Japanese, request);
            FontMatch heart = provider.ResolveFont("\u2764\uFE0F", 0, Japanese, request);
            FontMatch keycap = provider.ResolveFont("1\uFE0F\u20E3", 0, Japanese, request);

            Assert.Equal(("XylemUI Test Emoji", 2), (face.Font!.FamilyName, face.Length));
            Assert.Equal(("XylemUI Test Emoji", 2), (heart.Font!.FamilyName, heart.Length));
            Assert.Equal(("Segoe UI Emoji", 3), (keycap.Font!.FamilyName, keycap.Length));
        });

    /// <summary>
    /// A font registered with the name of a family the OS has comes before the OS's family, also in a provider made before it was
    /// registered.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The provider over the system fonts; Windows has Gabriola (gabriola.ttf). No test of this process registers that family
    ///   before.
    ///
    /// Steps:
    /// - Resolve "Ab" in Gabriola; register the test font named "Gabriola"; resolve "Ab" in Gabriola again with the same provider.
    ///
    /// Expected:
    /// - First the OS's Gabriola (its file in the fonts folder); then the registered font.
    /// </remarks>
    [Fact]
    public void FamilyOfTheOs_RegisteredByTheApp_ComesFirst() =>
        ui.Invoke(() =>
        {
            if (!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "Gabriola.ttf")))
            {
                Assert.Skip("Gabriola is not installed.");
            }

            using var provider = new DirectWriteFontProvider();
            var request = new FontRequest("Gabriola", FontWeight.Normal, FontSlant.Normal, FontStretch.Normal);
            FontMatch before = provider.ResolveFont("Ab", 0, Japanese, request);

            AppFonts.Add(Read("XylemUITestGabriola.ttf"));
            FontMatch after = provider.ResolveFont("Ab", 0, Japanese, request);

            Assert.EndsWith("gabriola.ttf", before.Font!.FilePath, StringComparison.OrdinalIgnoreCase);
            Assert.Same(AppFontSet.Find("Gabriola", FontWeight.Normal, FontSlant.Normal, FontStretch.Normal)!.Font, after.Font);
            Assert.Equal(2, after.Length);
        });

    private static Font Face(int weight) => AppFontSet.Find(Family, new FontWeight(weight), FontSlant.Normal, FontStretch.Normal)!.Font;

    /// <summary>
    /// A family the app registered is not in the family list, which holds the OS's fonts alone (design §4.5, Issue #1595's
    /// decision 9), while a text asked for in it is drawn with the registered font.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider whose list was read in English before the regular test app font is registered; then the font is registered
    ///   and a second provider is made.
    ///
    /// Steps:
    /// - Read the second provider's families in English; resolve "Ab" asked for in "XylemUI Test App".
    ///
    /// Expected:
    /// - The text takes the registered font (its family is "XylemUI Test App"), so the registration is in effect.
    /// - No family of the list is named "XylemUI Test App", and the list has the same names in the same order as the list read
    ///   before the registration.
    /// </remarks>
    [Fact]
    public void FontFamilies_LeaveOutAFamilyTheAppRegistered() =>
        ui.Invoke(() =>
        {
            using var before = new DirectWriteFontProvider();
            string[] names = [.. before.FontFamilies(TextLanguage.FromTag("en")).Select(family => family.Name)];
            AppFonts.Add(Read("XylemUITestApp-Regular.ttf"));
            using var provider = new DirectWriteFontProvider();

            IReadOnlyList<FontFamilyName> families = provider.FontFamilies(TextLanguage.FromTag("en"));
            FontMatch match = provider.ResolveFont("Ab", 0, Japanese, FontRequest.Default with { Family = Family });

            Assert.Equal(Family, match.Font!.FamilyName);
            Assert.DoesNotContain(families, family => family.Name == Family || family.DisplayName == Family);
            Assert.Equal(names, families.Select(family => family.Name));
        });

    private static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", name));
}
