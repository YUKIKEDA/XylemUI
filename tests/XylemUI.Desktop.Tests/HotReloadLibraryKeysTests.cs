using XylemUI.Testing.XUnit;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The calls of Signal.Create in XylemUI.Primitives carry the keys of a hot reload (design §2.13, row H1a): the library is built
// with XylemUI's generator, as an app is. The test is here, not in XylemUI.Primitives.Tests, because its headless app shapes text
// (the locale's language and the access text), which needs HarfBuzz; that project's tests on Linux have none.
[Collection(HotReloadGroup.Name)]
public sealed class HotReloadLibraryKeysTests
{
    /// <summary>
    /// A part of the library records its signal under the call name the generator gave it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window whose root is a text with an access key, which makes the signal of its source.
    ///
    /// Steps:
    /// - Start the app; read the call names the table records.
    ///
    /// Expected:
    /// - They hold <c>XylemUI.Primitives.Primitive.AccessTextOf/source:XylemUI.Signal&lt;string&gt;</c>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LibraryCall_IsKeyed()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => AccessTextOf(() => "_File"));

        Assert.Contains("XylemUI.Primitives.Primitive.AccessTextOf/source:XylemUI.Signal<string>", HotReloadKeys.LiveCalls());
    }
}
