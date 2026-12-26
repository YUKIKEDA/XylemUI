using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.WindowCoreTests;

namespace XylemUI.Tests;

// A hot reload's rebuild of several windows of one app (design §2.13, "ホットリロード", row H1b; row MW1, design §6.0.1): each
// window's root is made again under the app's root scope, and each takes back the signals of its own window.
[Collection(HotReloadGroup.Name)]
public sealed class HotReloadWindowsTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// Two windows of one app are both made again by one rebuild; each keeps its own signal's value, and each new root is under the
    /// app's root scope, so that disposing the app disposes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept. An app; two window cores connected to fake windows, each mounted with a root that makes a signal and a
    ///   box. The first window's signal is set to 5, the second's to 7.
    ///
    /// Steps:
    /// - Rebuild all the windows. Read the new roots' parents; dispose the app.
    ///
    /// Expected:
    /// - One rebuild ran. Each root ran twice and took back its own signal with its value. Both new roots are new scopes whose parent
    ///   is the app's root scope, and neither is alive after the app is disposed.
    /// </remarks>
    [Fact]
    public void TwoWindowsOfOneApp_AreRebuilt_EachWithItsSignals_UnderTheApp() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            var app = new AppCore("HotReloadWindowsTests");
            var firstMade = new List<Signal<int>>();
            var secondMade = new List<Signal<int>>();
            WindowCore first = Open(firstMade);
            WindowCore second = Open(secondMade);
            firstMade[0].Set(5);
            secondMade[0].Set(7);
            ScopeHandle firstBefore = first.RootScope;
            ScopeHandle secondBefore = second.RootScope;

            HotReload.RebuildAll();

            ScopeHandle firstAfter = first.RootScope;
            ScopeHandle secondAfter = second.RootScope;
            bool underApp = Scope.Get(firstAfter.Value).Parent == app.RootScope.Value && Scope.Get(secondAfter.Value).Parent == app.RootScope.Value;
            app.Dispose();
            bool alive = Scope.IsAlive(firstAfter) || Scope.IsAlive(secondAfter);
            first.Dispose();
            second.Dispose();

            Assert.Equal(1, HotReload.RebuildCount);
            Assert.Equal(2, firstMade.Count);
            Assert.Same(firstMade[0], firstMade[1]);
            Assert.Equal(5, firstMade[1].Peek());
            Assert.Equal(2, secondMade.Count);
            Assert.Same(secondMade[0], secondMade[1]);
            Assert.Equal(7, secondMade[1].Peek());
            Assert.NotEqual(firstBefore, firstAfter);
            Assert.NotEqual(secondBefore, secondAfter);
            Assert.True(underApp);
            Assert.False(alive);
        });

    // A core connected to a fake window, owning its atlas, and mounted with a root that makes one signal and records it.
    private static WindowCore Open(List<Signal<int>> made)
    {
        var core = new WindowCore(null, new FakeSettings(), null, null, null, null);
        core.Connect(new FakeWindow(), new GlyphAtlas(new NoGlyphs()), Gray);
        core.Mount(
            () =>
            {
                var count = Signal.Create(0);
                made.Add(count);
                return Box();
            },
            null,
            default,
            "HotReloadWindowsTests",
            new Size(200, 100),
            1
        );
        return core;
    }
}
