using XylemUI.Tests.Strings;

namespace XylemUI.Tests;

// The title of an action that names a message, when the locale changes (design §13.1, "The command palette", "The title").
[Collection(UiThreadGroup.Name)]
public sealed class ActionTitleTests(UiThreadFixture ui)
{
    /// <summary>
    /// A title read in an effect is read again when the locale changes, and a computed value cannot read one, as it cannot look up
    /// a dictionary.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - <c>Titled</c>, an action of this test assembly whose title is the message <c>Title</c> of <see cref="TestStrings"/>, a
    ///   dictionary of the same assembly.
    /// - A signal of the en tables, provided around an effect and a computed value that read the title of <c>test::Titled</c>.
    ///
    /// Steps:
    /// - Set the signal to the ja tables; read the computed value.
    ///
    /// Expected:
    /// - The effect read Settings, then 設定, and ran twice. The computed value throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    [Fact]
    public void TitleOf_TheLocaleChanges_IsReadAgainByAnEffect() =>
        ui.Invoke(() =>
        {
            Signal<LocaleData> tables = Signal.Create(CldrLocales.En);
            Computed<string>? computed = null;
            var read = new List<string>();
            ScopeHandle root = Scope.Create(() => _ = Localization.Provide(tables, () =>
                {
                    computed = Computed.Create(static () => ActionRegistry.TitleOf("test::Titled"));
                    _ = Effect.Create(() => read.Add(ActionRegistry.TitleOf("test::Titled")));
                    return default;
                }));
            tables.Set(CldrLocales.Ja);

            Assert.Equal(["Settings", "設定"], read);
            _ = Assert.Throws<InvalidOperationException>(() => computed!.Get());
            Scope.Dispose(root);
        });

    [Action("test::Titled", TitleMessages = typeof(TestStrings), Title = nameof(TestStrings.Title))]
    internal sealed class Titled : IAction;
}
