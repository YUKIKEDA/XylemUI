using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// What the headless app provides at a window's root for a theme (row TH1, design §13.2, "ヘッドレス" and "ヘッドレスとテスト"): the
// OS's appearance from its options and SetSystemAppearance, the wrapper of its options and never the process's, and the values the
// wrapper tells the window's surface. The trees here hold no text, so these tests run where HarfBuzz is not built.
public sealed class HeadlessAppAppearanceTests
{
    private static readonly Color LightBackdrop = Color.FromRgb(0xFAFAFA);
    private static readonly Color DarkBackdrop = Color.FromRgb(0x292929);

    private static readonly HighContrastColors Black = new(
        Color.FromRgb(0x000000),
        Color.FromRgb(0xFFFFFF),
        Color.FromRgb(0x75E9FC),
        Color.FromRgb(0xA6A6A6),
        Color.FromRgb(0x8EE3F0),
        Color.FromRgb(0x263B50),
        Color.FromRgb(0x000000),
        Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// With the defaults of the options, the root function finds the appearance of a host that does not read the OS: light, with
    /// high contrast off and no accent color; with an appearance in the options, it finds that one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One app with default options, and one whose options give dark with high contrast on and the black theme's colors.
    ///
    /// Steps:
    /// - Read the OS's appearance in each app's root function.
    ///
    /// Expected:
    /// - The default value, then the value of the options.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SystemAppearance_IsTheOptions_LightByDefault()
    {
        var contrast = new SystemAppearance(ColorScheme.Dark, true, Color.FromRgb(0xA1BFDE), Black);
        SystemAppearance? plain = null;
        SystemAppearance? given = null;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                plain = SystemAppearance.Current.Use().Get();
                return Box();
            })
        )
        {
            _ = app.PumpAndSettle();
        }

        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    given = SystemAppearance.Current.Use().Get();
                    return Box();
                },
                new HeadlessOptions { SystemAppearance = contrast }
            )
        )
        {
            _ = app.PumpAndSettle();
        }

        Assert.Equal(new SystemAppearance(ColorScheme.Light, false, null, null), plain);
        Assert.Equal(contrast, given);
    }

    /// <summary>
    /// A change of the OS's appearance runs again what reads it, and only that, and only when the value changed: the root function
    /// and an effect that reads another signal do not run again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose root function counts its runs, makes an effect that records the scheme it reads from the OS's appearance, and
    ///   an effect that counts its runs and reads another signal.
    ///
    /// Steps:
    /// - Set the OS's appearance to the default again, to dark, to dark again, then to light; pump after each.
    ///
    /// Expected:
    /// - The reader recorded light, dark, light: the default and the second dark ran nothing. The root function ran once and the
    ///   other effect once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SetSystemAppearance_ChangedValue_RunsOnlyItsReaders()
    {
        var dark = new SystemAppearance(ColorScheme.Dark, false, null, null);
        Signal<int> other = Signal.Create(0);
        var schemes = new List<ColorScheme>();
        int roots = 0;
        int others = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            roots++;
            IReadOnlySignal<SystemAppearance> appearance = SystemAppearance.Current.Use();
            _ = Effect.Create(() => schemes.Add(appearance.Get().Scheme));
            _ = Effect.Create(() =>
            {
                _ = other.Get();
                others++;
            });
            return Box();
        });
        _ = app.PumpAndSettle();

        app.SetSystemAppearance(default);
        _ = app.PumpAndSettle();
        app.SetSystemAppearance(dark);
        _ = app.PumpAndSettle();
        app.SetSystemAppearance(dark);
        _ = app.PumpAndSettle();
        app.SetSystemAppearance(new SystemAppearance(ColorScheme.Light, false, null, null));
        _ = app.PumpAndSettle();

        ColorScheme[] expected = [ColorScheme.Light, ColorScheme.Dark, ColorScheme.Light];
        Assert.Equal(expected, schemes);
        Assert.Equal(1, roots);
        Assert.Equal(1, others);
    }

    /// <summary>
    /// A window, one that another window owns too, draws in high contrast, where no text has a shadow (design §4.8), as the OS's
    /// appearance says, from its start and after each change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose options give high contrast on, with the black theme's colors; its window owns another, open from the start.
    ///
    /// Steps:
    /// - Read whether each window draws in high contrast; set the default appearance; read it; set the first one; read it.
    ///
    /// Expected:
    /// - Each does, does not, and does.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SystemAppearance_TellsTheWindowOfHighContrast()
    {
        var contrast = new SystemAppearance(ColorScheme.Dark, true, null, Black);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Window(Signal.Create(true), Box),
            new HeadlessOptions { SystemAppearance = contrast }
        );
        _ = app.PumpAndSettle();
        bool[] atStart = [.. app.Windows.Select(window => window.Frames.HighContrast)];
        app.SetSystemAppearance(default);
        bool[] off = [.. app.Windows.Select(window => window.Frames.HighContrast)];
        app.SetSystemAppearance(contrast);
        bool[] on = [.. app.Windows.Select(window => window.Frames.HighContrast)];
        _ = app.PumpAndSettle();

        Assert.Equal([true, true], atStart);
        Assert.Equal([false, false], off);
        Assert.Equal([true, true], on);
    }

    /// <summary>
    /// An appearance whose high contrast and high-contrast colors disagree is refused by the options before the app starts, and by
    /// <see cref="HeadlessApp.SetSystemAppearance"/>, which then leaves the appearance as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The two values that disagree: high contrast on with no colors, and off with the black theme's colors. An app with default
    ///   options whose root function keeps the OS's appearance's signal.
    ///
    /// Steps:
    /// - Start an app with each value in the options. Set each value on the running app.
    ///
    /// Expected:
    /// - Each start throws <see cref="ArgumentException"/> naming <c>options</c>, before the root function runs; each set throws
    ///   <see cref="ArgumentException"/>, and the appearance is still the default.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ContrastColors_DisagreeingWithHighContrast_AreRefused()
    {
        SystemAppearance[] wrong =
        [
            new SystemAppearance(ColorScheme.Dark, true, null, null),
            new SystemAppearance(ColorScheme.Dark, false, null, Black),
        ];
        int started = 0;
        foreach (SystemAppearance value in wrong)
        {
            ArgumentException thrown = await Assert.ThrowsAsync<ArgumentException>(() =>
                HeadlessApp.StartAsync(
                    () =>
                    {
                        started++;
                        return Box();
                    },
                    new HeadlessOptions { SystemAppearance = value }
                )
            );
            Assert.Equal("options", thrown.ParamName);
        }

        IReadOnlySignal<SystemAppearance>? appearance = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            appearance = SystemAppearance.Current.Use();
            return Box();
        });
        _ = app.PumpAndSettle();
        foreach (SystemAppearance value in wrong)
        {
            _ = Assert.Throws<ArgumentException>(() => app.SetSystemAppearance(value));
        }

        Assert.Equal(0, started);
        Assert.Equal(new SystemAppearance(ColorScheme.Light, false, null, null), appearance!.Get());
    }

    /// <summary>
    /// The options' wrapper runs inside the locale, the OS's appearance, and the window's surface, is given the app's root
    /// function, and its node is the window's: the root function runs inside it and finds the same values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that supports en and ja, with the OS's language "ja-JP" and a dark appearance. Its wrapper records the locale, the
    ///   scheme, and whether a surface is provided, calls the root function, and returns a box that holds the root's node. The root
    ///   function records the same and returns a box.
    ///
    /// Steps:
    /// - Start the app.
    ///
    /// Expected:
    /// - The log is "wrap ja dark surface", "root ja dark surface", "wrapped": the root ran inside the wrapper. The window's node
    ///   holds the wrapper's box, and that box holds the root's box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RootWrapper_Given_RunsInsideTheRootValuesAroundTheRoot()
    {
        var log = new List<string>();
        Element outer = default;
        Element inner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                log.Add("root " + Seen());
                return inner = Box();
            },
            new HeadlessOptions
            {
                SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                SystemLocales = ["ja-JP"],
                SystemAppearance = new SystemAppearance(ColorScheme.Dark, false, null, null),
                RootWrapper = root =>
                {
                    log.Add("wrap " + Seen());
                    outer = Box(root());
                    log.Add("wrapped");
                    return outer;
                },
            }
        );
        _ = app.PumpAndSettle();

        string[] expected = ["wrap ja dark surface", "root ja dark surface", "wrapped"];
        Assert.Equal(expected, log);
        Assert.Equal(app.RootNode, app.Tree.Nodes.GetRef(outer.Node).Parent);
        Assert.Equal(outer.Node, app.Tree.Nodes.GetRef(inner.Node).Parent);

        static string Seen() =>
            Localization.Locale.Use().Get().ToLanguageTag()
            + (SystemAppearance.Current.Use().Get().Scheme == ColorScheme.Dark ? " dark" : " light")
            + (WindowSurface.Current.TryUse(out _) ? " surface" : " no surface");
    }

    /// <summary>
    /// A wrapper of the options that throws, before or after it calls the root function, fails the start with its exception and
    /// frees what the app made: no scope of it is left, the scope tracker is as it was, and the next app starts and ends with no
    /// leak.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scope tracker off; the number of live scopes before.
    ///
    /// Steps:
    /// - Start an app whose wrapper throws a <see cref="FormatException"/> at once, and one whose wrapper calls the root function,
    ///   which makes a box, and then throws it; read the tracker and the live scopes after each. Then start an app of a box, check
    ///   it for leaks, and dispose it.
    ///
    /// Expected:
    /// - Each start throws that exception; after each, the tracker is off and the number of live scopes is the one before. The
    ///   last app's check passes and its disposal throws nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartAsync_TheWrapperThrows_FreesTheApp()
    {
        bool was = ScopeTracker.IsEnabled;
        ScopeTracker.IsEnabled = false;
        try
        {
            var error = new FormatException("The wrapper throws.");
            int live = Scope.LiveCount;
            foreach (bool afterRoot in (bool[])[false, true])
            {
                var options = new HeadlessOptions
                {
                    RootWrapper = root =>
                    {
                        if (afterRoot)
                        {
                            _ = root();
                        }

                        throw error;
                    },
                };

                FormatException thrown = await Assert.ThrowsAsync<FormatException>(() => HeadlessApp.StartAsync(Box, options));

                Assert.Same(error, thrown);
                Assert.False(ScopeTracker.IsEnabled);
                Assert.Equal(live, Scope.LiveCount);
            }

            HeadlessApp app = await HeadlessApp.StartAsync(Box);
            app.AssertNoLeakedScopes();
            await app.DisposeAsync();
        }
        finally
        {
            ScopeTracker.IsEnabled = was;
        }
    }

    /// <summary>
    /// The headless app never takes the process's wrapper (<see cref="WindowRoot.SetWrapper"/>): with no wrapper in the options the
    /// root function's node is the window's, and with one only the options' runs. Its windows do not mark the wrapper read, so the
    /// same method set again still does nothing, and another one is refused as a second wrapper (design §13.2, "包みは 1 つ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The process's wrapper is set to a static method that counts its runs; no other test of this project sets or reads it,
    ///   since it cannot be put back, so the order of the tests does not matter. The test project is an executable, as an app is,
    ///   so a wrapper the source generator set would stay there too (design §13.2, "ヘッドレスとテスト").
    ///
    /// Steps:
    /// - Start an app with default options. Start one whose options' wrapper counts its runs and returns a box around the root's.
    ///   Set a new delegate of the same static method. Set a delegate of another method.
    ///
    /// Expected:
    /// - The process's wrapper never ran. In the first app the root's node is the window's; in the second the options' wrapper ran
    ///   once. The wrapper is not marked read. The same method throws nothing; the other one throws
    ///   <see cref="InvalidOperationException"/> whose message says a wrapper is set once, not that a window read it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartAsync_TheProcessWrapper_IsNotRead()
    {
        int optionWraps = 0;
        var first = new Func<Func<Element>, Element>(ProcessWrapper.Wrap);
        var again = new Func<Func<Element>, Element>(ProcessWrapper.Wrap);
        WindowRoot.SetWrapper(first);
        Element plain = default;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(() => plain = Box()))
        {
            _ = app.PumpAndSettle();
            Assert.Equal(app.RootNode, app.Tree.Nodes.GetRef(plain.Node).Parent);
        }

        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                Box,
                new HeadlessOptions
                {
                    RootWrapper = root =>
                    {
                        optionWraps++;
                        return Box(root());
                    },
                }
            )
        )
        {
            _ = app.PumpAndSettle();
        }

        bool read = WindowRoot.IsRead;
        WindowRoot.SetWrapper(again);
        InvalidOperationException other = Assert.Throws<InvalidOperationException>(() => WindowRoot.SetWrapper(static root => root()));

        Assert.Equal(0, ProcessWrapper.Runs);
        Assert.Equal(1, optionWraps);
        Assert.False(read);
        Assert.NotSame(first, again);
        Assert.Contains("set once in a process", other.Message, StringComparison.Ordinal);
        Assert.False(WindowRoot.IsRead);
    }

    /// <summary>
    /// A headless window draws no Mica: with either backdrop, the surface the root function reads reports none, and the backdrop the
    /// host shows is the one the tree told it (design §6.0.2, "ヘッドレス").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The cases: <see cref="WindowBackdrop.Solid"/> and <see cref="WindowBackdrop.Mica"/>.
    ///
    /// Steps:
    /// - Start an app with the case's backdrop whose root function reads <see cref="WindowSurface.UsesMica"/> and tells the surface
    ///   #FAFAFA; pump; read the host's backdrop.
    ///
    /// Expected:
    /// - The root function read false, and the host shows #FAFAFA.
    /// </remarks>
    /// <param name="backdrop">The backdrop of the options.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(WindowBackdrop.Solid)]
    [InlineData(WindowBackdrop.Mica)]
    public async Task Backdrop_EitherValue_TheHeadlessWindowDrawsNoMica(WindowBackdrop backdrop)
    {
        bool? usesMica = null;
        Color light = Color.FromRgb(0xFAFAFA);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                WindowSurface surface = WindowSurface.Current.Use();
                usesMica = surface.UsesMica;
                surface.SetBackdrop(light);
                return Box();
            },
            new HeadlessOptions { Backdrop = backdrop }
        );
        _ = app.PumpAndSettle();

        Assert.Equal(((bool?)false, (Color?)light), (usesMica, app.Backdrop));
    }

    /// <summary>
    /// The headless host shows the backdrop and the title bar the wrapper told the window's surface last, none before any, and
    /// follows the wrapper's effect when the OS's appearance changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with no wrapper. An app whose wrapper makes an effect that reads the OS's appearance and tells the surface the
    ///   backdrop #292929 and a dark title bar when it is dark, and #FAFAFA and a light title bar when it is light.
    ///
    /// Steps:
    /// - Read the first app's values. Read the second's after its start; set the OS's appearance to dark and read them; set it to
    ///   light and read them.
    ///
    /// Expected:
    /// - The first app: none and none. The second: (#FAFAFA, light), (#292929, dark), (#FAFAFA, light).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BackdropAndDarkTitleBar_WrapperTellsTheSurface_ShowTheLastValues()
    {
        (Color? Backdrop, bool? Dark) none;
        await using (HeadlessApp app = await HeadlessApp.StartAsync(Box))
        {
            _ = app.PumpAndSettle();
            none = (app.Backdrop, app.DarkTitleBar);
        }

        var seen = new List<(Color? Backdrop, bool? Dark)>();
        await using HeadlessApp themed = await HeadlessApp.StartAsync(Box, new HeadlessOptions { RootWrapper = Wrap });
        _ = themed.PumpAndSettle();
        seen.Add((themed.Backdrop, themed.DarkTitleBar));
        themed.SetSystemAppearance(new SystemAppearance(ColorScheme.Dark, false, null, null));
        _ = themed.PumpAndSettle();
        seen.Add((themed.Backdrop, themed.DarkTitleBar));
        themed.SetSystemAppearance(default);
        _ = themed.PumpAndSettle();
        seen.Add((themed.Backdrop, themed.DarkTitleBar));

        Assert.Null(none.Backdrop);
        Assert.Null(none.Dark);
        (Color? Backdrop, bool? Dark)[] expected = [(LightBackdrop, false), (DarkBackdrop, true), (LightBackdrop, false)];
        Assert.Equal(expected, seen);

        static Element Wrap(Func<Element> root)
        {
            IReadOnlySignal<SystemAppearance> appearance = SystemAppearance.Current.Use();
            WindowSurface surface = WindowSurface.Current.Use();
            _ = Effect.Create(() =>
            {
                bool dark = appearance.Get().Scheme == ColorScheme.Dark;
                surface.SetBackdrop(dark ? DarkBackdrop : LightBackdrop);
                surface.SetDarkTitleBar(dark);
            });
            return root();
        }
    }

    // The process's wrapper of StartAsync_TheProcessWrapper_IsNotRead: a static method, so that two delegates of it are equal.
    private static class ProcessWrapper
    {
        public static int Runs { get; private set; }

        public static Element Wrap(Func<Element> root)
        {
            Runs++;
            return root();
        }
    }
}
