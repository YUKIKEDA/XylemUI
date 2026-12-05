using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

// This test app declares ja and ps, and references no package of translations itself: XylemUI.Desktop brings
// XylemUI.Primitives.Translations (design §4.11, "アプリへの届け方").
[assembly: XylemUI.MessageLocales("ja", "ps")]

namespace XylemUI.Desktop.Tests;

// The primitives' translations as an app gets them (row LC4, design §4.11, "部品の文言"): an app that declares a locale reads its
// translation without a reference of its own, the ARB files that tools/FlutterArbImport wrote from Flutter 3.47.8 with the keys
// written by hand, and the list of the keys that fall to English; a locale the app does not declare stays English.
public sealed class PrimitiveTranslationsTests
{
    /// <summary>
    /// An app that declares ja shows the keys in Japanese: Flutter's translation for the keys Flutter names, and the translation
    /// written by hand for the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja and references XylemUI.Desktop alone of the packages that hold the translations; a headless
    ///   app in ja.
    ///
    /// Steps:
    /// - Write each step with the strings of the app's root function.
    ///
    /// Expected:
    /// - Flutter's ja (material_ja.arb) for Shift, PageUp, the number pad's 1 and its operator: Shift, PageUp, テンキー 1, テンキー +;
    ///   the hand-written ja for the arrow keys and the application key: 左, 上, アプリケーション; Ctrl as Flutter's ja writes it.
    /// </remarks>
    /// <param name="key">The step's key.</param>
    /// <param name="modifiers">The step's modifiers.</param>
    /// <param name="display">What a menu shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Key.Left, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Shift+左")]
    [InlineData(Key.PageUp, KeyModifiers.None, "PageUp")]
    [InlineData(Key.NumPad1, KeyModifiers.None, "テンキー 1")]
    [InlineData(Key.Add, KeyModifiers.None, "テンキー +")]
    [InlineData(Key.Up, KeyModifiers.None, "上")]
    [InlineData(Key.Apps, KeyModifiers.None, "アプリケーション")]
    public async Task ADeclaredLocale_ShowsItsTranslation(Key key, KeyModifiers modifiers, string display)
    {
        PrimitiveStrings strings = await StringsOf(CldrLocales.Ja);

        Assert.Equal(display, new Keystroke(key, modifiers).ToDisplayString(strings));
    }

    /// <summary>
    /// A locale the app does not declare has no translation registered, though the package holds one: the keys stay English.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which does not declare de; primitives_de.arb has Flutter's Strg for Ctrl. A headless app in de.
    ///
    /// Steps:
    /// - Write ctrl-delete with the strings of the app's root function.
    ///
    /// Expected:
    /// - Ctrl+Del, the English; de lists no untranslated key, as a locale that no bundle fits.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ALocaleNotDeclared_StaysEnglish()
    {
        PrimitiveStrings strings = await StringsOf(CldrLocales.De);

        Assert.Equal("Ctrl+Del", Keystroke.Parse("ctrl-delete").ToDisplayString(strings));
        Assert.Empty(PrimitiveStrings.UntranslatedFor(Locale.Parse("de")));
    }

    /// <summary>
    /// Flutter's Pashto copies the English for text it has not translated: those keys are listed as untranslated, with the keys
    /// Flutter has no text for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ps; Flutter 3.47.8's material_ps.arb has the English for all 28 keys the template takes from
    ///   it.
    ///
    /// Steps:
    /// - Read the untranslated keys of ps.
    ///
    /// Expected:
    /// - Every key of the template, in its order.
    /// </remarks>
    [Fact]
    public void Pashto_ListsTheCopiesOfTheEnglishAsUntranslated()
    {
        IReadOnlyList<string> keys = PrimitiveStrings.UntranslatedFor(Locale.Parse("ps"));

        Assert.Equal(35, keys.Count);
        Assert.Equal("keyboardKeyControl", keys[0]);
        Assert.Equal("keyboardKeyContextMenu", keys[^1]);
    }

    /// <summary>
    /// An app overrides one message of the primitives in a subtree (design §4.11, "差し替え"): its class derives from the declared
    /// locale's class, so the other messages stay in that locale; where its function returns null, the registered translation is
    /// shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test app, which declares ja; a headless app in ja whose root reads the strings, and has two subtrees that provide a
    ///   function to PrimitiveStrings.Override: one that makes an object of a class that derives from PrimitiveStringsJa and
    ///   overrides the left arrow key's name with ←, and one that returns null.
    ///
    /// Steps:
    /// - Write ctrl-left and up with the strings of the root and of each subtree.
    ///
    /// Expected:
    /// - The first subtree: Ctrl+←, and 上 for up. The root: Ctrl+左. The second subtree: the root's object itself.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Override_ChangesOneMessageInASubtree_AndNullKeepsTheTranslation()
    {
        PrimitiveStrings root = null!;
        PrimitiveStrings overridden = null!;
        PrimitiveStrings declined = null!;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    root = PrimitiveStrings.Use().Get();
                    return Column(
                        PrimitiveStrings.Override.Provide(
                            static tables => new LeftArrow(tables),
                            () =>
                            {
                                overridden = PrimitiveStrings.Use().Get();
                                return Box();
                            }
                        ),
                        PrimitiveStrings.Override.Provide(
                            static _ => null,
                            () =>
                            {
                                declined = PrimitiveStrings.Use().Get();
                                return Box();
                            }
                        )
                    );
                },
                new HeadlessOptions { SupportedLocales = [CldrLocales.Ja] }
            )
        ) { }

        Assert.Equal("Ctrl+←", Keystroke.Parse("ctrl-left").ToDisplayString(overridden));
        Assert.Equal("上", new Keystroke(Key.Up, KeyModifiers.None).ToDisplayString(overridden));
        Assert.Equal("Ctrl+左", Keystroke.Parse("ctrl-left").ToDisplayString(root));
        Assert.Same(root, declined);
    }

    private sealed class LeftArrow(LocaleData tables) : PrimitiveStringsJa(tables)
    {
        public override string KeyboardKeyArrowLeft => "←";
    }

    private static async Task<PrimitiveStrings> StringsOf(LocaleData locale)
    {
        PrimitiveStrings strings = null!;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    strings = PrimitiveStrings.Use().Get();
                    return Box();
                },
                new HeadlessOptions { SupportedLocales = [locale] }
            )
        ) { }

        return strings;
    }
}
