using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The calls of Signal.Create in XylemUI.Theme.Fluent carry the keys of a hot reload (design §2.13, row H1a): the library is built
// with XylemUI's generator, as an app is.
[Collection(HotReloadGroup.Name)]
public sealed class HotReloadKeysTests
{
    /// <summary>
    /// A part of the theme records its signal under the call name the generator gave it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. A headless window wrapped by FluentRoot whose root is a card, which makes the signal of its hover.
    ///
    /// Steps:
    /// - Start the app; read the call names the table records.
    ///
    /// Expected:
    /// - They hold <c>XylemUI.Theme.Fluent.Fluent.Card/hovered:XylemUI.Signal&lt;bool&gt;</c>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LibraryCall_IsKeyed()
    {
        using IDisposable keep = HotReloadGroup.KeepSignals();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Fluent.Card(new CardOptions(), Box()), Options(Light));

        Assert.Contains("XylemUI.Theme.Fluent.Fluent.Card/hovered:XylemUI.Signal<bool>", HotReloadKeys.LiveCalls());
    }
}
