using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The root function runs in one batch (Issue #1614, design §2.2.1): what its effects do when it writes a signal, throws, or runs while
// a batch or a flush runs.
public sealed partial class WindowCoreTests
{
    /// <summary>
    /// The runs of the effects a root makes grow with its parts, not with their square: an effect that follows the tree's focusable
    /// nodes runs when it is made and once more after the root function.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A connected core.
    ///
    /// Steps:
    /// - Mount a root function that makes n focusable boxes in a column each and, for each, an effect that reads the count of the
    ///   tree's focus order and counts its runs.
    ///
    /// Expected:
    /// - 2 n runs, for 50 and for 100 parts.
    /// </remarks>
    /// <param name="parts">The number of parts.</param>
    [Theory]
    [InlineData(50)]
    [InlineData(100)]
    public void Mount_EffectRuns_GrowWithTheParts(int parts) =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = Connected(atlas);
            int runs = 0;

            MountRoot(core, () =>
            {
                var made = new Element[parts];
                for (int i = 0; i < parts; i++)
                {
                    made[i] = Column(Box().Focusable());
                    _ = Effect.Create(() =>
                    {
                        core.Tree.MainWindow.Actions.TrackOrder();
                        runs++;
                    });
                }

                return Column(made);
            });

            Assert.Equal(2 * parts, runs);
            core.DisposeRoot();
        });

    /// <summary>
    /// An effect that reads a signal the root function writes runs again once, after the root function returned and before the first
    /// frame, with the tree still the current one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A connected core whose window's target counts its frames.
    ///
    /// Steps:
    /// - Mount a root function that makes an effect on a signal of 0, writes 1 and 2 into it, and notes its end. The effect records
    ///   the value, the frames presented, and the current tree.
    ///
    /// Expected:
    /// - The value 0, the end of the root function, then the value 2; no frame was presented at either run, and the current tree was
    ///   the core's. One frame is presented after Mount, and none is pending.
    /// </remarks>
    [Fact]
    public void Mount_ASignalTheRootWrites_RunsItsReaderOnceAfterTheRoot() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, FakeWindow window) = Connected(atlas);
            var log = new List<string>();

            MountRoot(core, () =>
            {
                Signal<int> value = Signal.Create(0);
                _ = Effect.Create(() => log.Add($"{value.Get()} {window.Target.Presents} {ReferenceEquals(UiTree.Current, core.Tree)}"));
                value.Set(1);
                value.Set(2);
                log.Add("end");
                return Box();
            });

            Assert.Equal(["0 0 True", "end", "2 0 True"], log);
            Assert.Equal(1, window.Target.Presents);
            Assert.False(window.Scheduler.Pending);
            core.DisposeRoot();
        });

    /// <summary>
    /// The effects of a root function that throws do not run again when the batch ends, nor later, and its cleanups have run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A connected core; <see cref="ErrorReporting.DebugMode"/> false; a signal made outside it.
    ///
    /// Steps:
    /// - Mount a root function that makes an effect on the signal and a cleanup, writes the signal, and throws. Write the signal
    ///   again.
    ///
    /// Expected:
    /// - One run of the effect and one of the cleanup. One report, of what was thrown, with the source Build. The root scope is
    ///   alive, and the node a route starts from is the hidden error node.
    /// </remarks>
    [Fact]
    public void Mount_RootThrowsAfterItWroteASignal_ItsEffectsDoNotRunAgain() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = Connected(atlas);
            Signal<int> value = Signal.Create(0);
            (int runs, int cleanups) = (0, 0);
            var thrown = new InvalidOperationException("root");
            bool? debug = ErrorReporting.DebugMode;
            ErrorReporting.DebugMode = false;
            try
            {
                MountRoot(core, () =>
                {
                    _ = Effect.Create(() =>
                    {
                        _ = value.Get();
                        runs++;
                    });
                    Scope.OnCleanup(() => cleanups++);
                    value.Set(1);
                    throw thrown;
                });
            }
            finally
            {
                ErrorReporting.DebugMode = debug;
            }

            value.Set(2);

            Assert.Equal((1, 1), (runs, cleanups));
            ErrorReport report = Assert.Single(HeadlessSession.TakeExceptions());
            Assert.Equal(ExceptionSource.Build, report.Source);
            Assert.Same(thrown, report.Exception);
            Assert.True(Scope.IsAlive(core.RootScope));
            Assert.True(core.Tree.Nodes.GetRef(core.Tree.MainWindow.KeyRoot).Layout.Style.Hidden);
            core.DisposeRoot();
        });

    /// <summary>
    /// What the wrapper throws leaves Mount as it is, and no effect of the wrapper or the root function runs again; the next batch
    /// works as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A connected core; a signal made outside it.
    ///
    /// Steps:
    /// - Mount a root function that makes an effect on the signal, inside a wrapper that calls it, writes the signal, and throws.
    ///   Make an effect on the signal outside the core, and write the signal.
    ///
    /// Expected:
    /// - Mount throws the wrapper's exception. The root's effect ran once. The effect outside ran twice.
    /// </remarks>
    [Fact]
    public void Mount_WrapperThrowsAfterItWroteASignal_PassesTheExceptionOn() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = Connected(atlas);
            Signal<int> value = Signal.Create(0);
            (int inside, int outside) = (0, 0);
            var thrown = new InvalidOperationException("wrapper");

            InvalidOperationException caught = Assert.Throws<InvalidOperationException>(() =>
                MountRoot(
                    core,
                    () =>
                    {
                        _ = Effect.Create(() =>
                        {
                            _ = value.Get();
                            inside++;
                        });
                        return Box();
                    },
                    root =>
                    {
                        _ = root();
                        value.Set(1);
                        throw thrown;
                    }
                )
            );
            using Effect after = Effect.Create(() =>
            {
                _ = value.Get();
                outside++;
            });
            value.Set(2);

            Assert.Same(thrown, caught);
            Assert.Equal((1, 2), (inside, outside));
            core.DisposeRoot();
        });

    /// <summary>
    /// A Mount called while a batch or a flush runs leaves the effects its root queued to that batch or flush: they run after Mount
    /// returned.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A connected core.
    ///
    /// Steps:
    /// - In a batch, or in an effect that a signal's change runs, mount a root function that makes an effect on a signal of 0 and
    ///   writes 1 into it; then note that Mount returned.
    ///
    /// Expected:
    /// - The value 0, the return of Mount, then the value 1.
    /// </remarks>
    /// <param name="inFlush">Whether Mount is called in an effect of a flush; in a batch otherwise.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Mount_InABatchOrAFlush_LeavesItsEffectsToIt(bool inFlush) =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            (WindowCore core, _) = Connected(atlas);
            var log = new List<string>();

            if (inFlush)
            {
                Signal<bool> open = Signal.Create(false);
                using Effect opens = Effect.Create(() =>
                {
                    if (open.Get())
                    {
                        MountAndNote();
                    }
                });
                open.Set(true);
            }
            else
            {
                ReactiveRuntime.Batch(MountAndNote);
            }

            Assert.Equal(["0", "mounted", "1"], log);
            core.DisposeRoot();

            void MountAndNote()
            {
                MountRoot(core, () =>
                {
                    Signal<int> value = Signal.Create(0);
                    _ = Effect.Create(() => log.Add($"{value.Get()}"));
                    value.Set(1);
                    return Box();
                });
                log.Add("mounted");
            }
        });

    private static void MountRoot(WindowCore core, Func<Element> root, Func<Func<Element>, Element>? wrapper = null) =>
        core.Mount(root, wrapper, default, "WindowCoreTests", new Size(200, 100), 1);
}
