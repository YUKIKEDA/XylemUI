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

    /// <summary>
    /// When the second window's root throws in a rebuild, both windows keep the roots they had, the first window's new root is
    /// disposed, the exception is reported once, and the signals stay with the old roots (design §2.13, "作り直しで例外が出た時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept; the reports are recorded. An app; two window cores, each mounted with a root that makes a signal; the
    ///   second root throws at version 1. The first window's signal is set to 5.
    ///
    /// Steps:
    /// - Set the version to 1; rebuild all the windows. Set the version to 2; rebuild again.
    ///
    /// Expected:
    /// - After the first rebuild: both root scopes are the ones before; the first window's new root scope is not alive; one report,
    ///   of the source Build, owned by the second window's scope name.
    /// - After the second: both roots are new, and the first window's signal is the first one, holding 5; no more reports.
    /// </remarks>
    [Fact]
    public void OneWindowThatThrows_KeepsEveryWindow_AndReportsOnce() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            Action<ErrorReport> before = ErrorReporting.Handler;
            var reports = new List<ErrorReport>();
            ErrorReporting.Handler = reports.Add;
            using var app = new AppCore("HotReloadWindowsTests");
            int version = 0;
            var firstMade = new List<Signal<int>>();
            var firstScopes = new List<ScopeHandle>();
            WindowCore first = Open(firstMade, "first", () => firstScopes.Add(Scope.Current));
            WindowCore second = Open([], "second", () =>
            {
                if (version == 1)
                {
                    throw new InvalidOperationException("The edit's root throws.");
                }
            });
            try
            {
                firstMade[0].Set(5);
                ScopeHandle firstBefore = first.RootScope;
                ScopeHandle secondBefore = second.RootScope;

                version = 1;
                HotReload.RebuildAll();
                bool keptFirst = first.RootScope == firstBefore;
                bool keptSecond = second.RootScope == secondBefore;
                bool newGone = !Scope.IsAlive(firstScopes[^1]);
                ErrorReport report = Assert.Single(reports);

                version = 2;
                HotReload.RebuildAll();

                Assert.True(keptFirst);
                Assert.True(keptSecond);
                Assert.True(newGone);
                Assert.Equal(ExceptionSource.Build, report.Source);
                Assert.Equal("second", report.Owner);
                Assert.Single(reports);
                Assert.NotEqual(firstBefore, first.RootScope);
                Assert.NotEqual(secondBefore, second.RootScope);
                Assert.Same(firstMade[0], firstMade[^1]);
                Assert.Equal(5, firstMade[^1].Peek());
            }
            finally
            {
                first.Dispose();
                second.Dispose();
                ErrorReporting.Handler = before;
            }
        });

    /// <summary>
    /// A wrapper that throws in a rebuild keeps the window's root, as a root function that throws does, and is reported once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept; the reports are recorded. A window core mounted with a wrapper that throws at version 1.
    ///
    /// Steps:
    /// - Set the version to 1; rebuild all the windows.
    ///
    /// Expected:
    /// - The root scope is the one before; one report, of the source Build.
    /// </remarks>
    [Fact]
    public void WrapperThatThrows_KeepsTheRoot() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            Action<ErrorReport> before = ErrorReporting.Handler;
            var reports = new List<ErrorReport>();
            ErrorReporting.Handler = reports.Add;
            int version = 0;
            var core = new WindowCore(null, new FakeSettings(), null, null, null, null);
            core.Connect(new FakeWindow(), new GlyphAtlas(new NoGlyphs()), Gray);
            try
            {
                core.Mount(
                    Box,
                    root => version == 1 ? throw new InvalidOperationException("The edit's wrapper throws.") : root(),
                    default,
                    "wrapped",
                    new Size(200, 100),
                    1
                );
                ScopeHandle rootBefore = core.RootScope;

                version = 1;
                HotReload.RebuildAll();

                Assert.Equal(rootBefore, core.RootScope);
                ErrorReport report = Assert.Single(reports);
                Assert.Equal(ExceptionSource.Build, report.Source);
                Assert.Equal("The edit's wrapper throws.", report.Exception.Message);
            }
            finally
            {
                core.Dispose();
                ErrorReporting.Handler = before;
            }
        });

    /// <summary>
    /// A rebuild moves the start of the keys pressed with no focus to the node the root function returned this time, inside the theme's
    /// wrapper (design §7.2, "配る経路", Issue #1953); a rebuild whose root function throws leaves it where it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Signals are kept; the reports are recorded. A window core mounted with a wrapper that puts the root's node in a box,
    ///   and a root that returns a new box, and throws the third time it runs.
    ///
    /// Steps:
    /// - Read the tree's key root after the mount, a rebuild, a rebuild in which the root throws, and one more rebuild.
    ///
    /// Expected:
    /// - The key root is the box of the first run, then that of the second, still that one after the failed rebuild, then the box of
    ///   the fourth run. It is never the wrapper's box. One report, of the failed rebuild.
    /// </remarks>
    [Fact]
    public void Rebuild_UnderAWrapper_StartsKeysAtTheNewAppRoot() =>
        ui.Invoke(() =>
        {
            using IDisposable keep = HotReloadGroup.KeepSignals();
            Action<ErrorReport> before = ErrorReporting.Handler;
            var reports = new List<ErrorReport>();
            ErrorReporting.Handler = reports.Add;
            var inner = new List<NodeHandle>();
            int runs = 0;
            var core = new WindowCore(null, new FakeSettings(), null, null, null, null);
            core.Connect(new FakeWindow(), new GlyphAtlas(new NoGlyphs()), Gray);
            try
            {
                core.Mount(
                    () =>
                    {
                        if (++runs == 3)
                        {
                            throw new InvalidOperationException("The third run fails.");
                        }

                        Element root = Box();
                        inner.Add(root.Node);
                        return root;
                    },
                    static root => Box(root()),
                    default,
                    "HotReloadWindowsTests",
                    new Size(200, 100),
                    1
                );

                NodeHandle mounted = core.Tree.MainWindow.KeyRoot;
                HotReload.RebuildAll();
                NodeHandle rebuilt = core.Tree.MainWindow.KeyRoot;
                HotReload.RebuildAll();
                NodeHandle failed = core.Tree.MainWindow.KeyRoot;
                HotReload.RebuildAll();
                NodeHandle mended = core.Tree.MainWindow.KeyRoot;

                Assert.Equal(3, inner.Count);
                Assert.Equal(inner[0], mounted);
                Assert.Equal(inner[1], rebuilt);
                Assert.Equal(inner[1], failed);
                Assert.Equal(inner[2], mended);
                Assert.Single(reports);
            }
            finally
            {
                core.Dispose();
                ErrorReporting.Handler = before;
            }
        });

    // A core connected to a fake window, owning its atlas, and mounted with a root that makes one signal, records it, and runs the
    // step given.
    private static WindowCore Open(List<Signal<int>> made, string name = "HotReloadWindowsTests", Action? step = null)
    {
        var core = new WindowCore(null, new FakeSettings(), null, null, null, null);
        core.Connect(new FakeWindow(), new GlyphAtlas(new NoGlyphs()), Gray);
        core.Mount(
            () =>
            {
                var count = Signal.Create(0);
                made.Add(count);
                step?.Invoke();
                return Box();
            },
            null,
            default,
            name,
            new Size(200, 100),
            1
        );
        return core;
    }
}
