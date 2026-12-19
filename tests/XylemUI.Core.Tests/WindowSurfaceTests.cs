namespace XylemUI.Tests;

// The window's surface (row TH1, design §13.2, "根の箱" and "題名の棒"): what the root wrapper tells the host of the color behind
// the tree, of the title bar, and of the popups' text. Its key has no default.
[Collection(UiThreadGroup.Name)]
public sealed class WindowSurfaceTests(UiThreadFixture ui)
{
    /// <summary>
    /// The key of the window's surface has no default: a lookup outside a window throws, and finds no value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scope that provides nothing.
    ///
    /// Steps:
    /// - Look the key up with <c>Use</c> and with <c>TryUse</c> in the scope.
    ///
    /// Expected:
    /// - <c>Use</c> throws <see cref="InvalidOperationException"/>; <c>TryUse</c> returns <see langword="false"/>.
    /// </remarks>
    [Fact]
    public void Current_OutsideAWindow_HasNoValue() =>
        ui.Invoke(() =>
        {
            Exception? thrown = null;
            bool found = true;
            ScopeHandle scope = Scope.Create(() =>
            {
                thrown = Record.Exception(() => WindowSurface.Current.Use());
                found = WindowSurface.Current.TryUse(out _);
            });
            Scope.Dispose(scope);

            Assert.IsType<InvalidOperationException>(thrown);
            Assert.False(found);
        });

    /// <summary>
    /// The surface keeps the last color and the last title bar it was given, each apart from the other, and none before the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A new surface.
    ///
    /// Steps:
    /// - Read both values. Set the backdrop to #FAFAFA and read both. Set a dark title bar, then the backdrop to #292929, then a
    ///   light title bar, and read both after each.
    ///
    /// Expected:
    /// - (none, none); (#FAFAFA, none); (#FAFAFA, dark); (#292929, dark); (#292929, light).
    /// </remarks>
    [Fact]
    public void SetBackdropAndSetDarkTitleBar_KeepTheLastValueOfEach() =>
        ui.Invoke(() =>
        {
            var surface = new WindowSurface();
            var seen = new List<(Color? Backdrop, bool? Dark)> { (surface.Backdrop, surface.DarkTitleBar) };

            surface.SetBackdrop(Color.FromRgb(0xFAFAFA));
            seen.Add((surface.Backdrop, surface.DarkTitleBar));
            surface.SetDarkTitleBar(true);
            seen.Add((surface.Backdrop, surface.DarkTitleBar));
            surface.SetBackdrop(Color.FromRgb(0x292929));
            seen.Add((surface.Backdrop, surface.DarkTitleBar));
            surface.SetDarkTitleBar(false);
            seen.Add((surface.Backdrop, surface.DarkTitleBar));

            (Color? Backdrop, bool? Dark)[] expected =
            [
                (null, null),
                (Color.FromRgb(0xFAFAFA), null),
                (Color.FromRgb(0xFAFAFA), true),
                (Color.FromRgb(0x292929), true),
                (Color.FromRgb(0x292929), false),
            ];
            Assert.Equal(expected, seen);
        });

    /// <summary>
    /// A value is kept only after its paint returns: a paint that throws leaves the value before, and setting the same value again
    /// paints it again (the Windows host throws when DWM refuses the title bar, design §13.2, "題名の棒").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A new surface bound to two paints that record each value they are given and throw on their first call.
    ///
    /// Steps:
    /// - Set a dark title bar, read the surface's value, and set a dark title bar again. Do the same with the backdrop #292929.
    ///
    /// Expected:
    /// - The first call of each throws what its paint threw and the surface still has no value; the second paints the same value
    ///   again and the surface keeps it. Each paint was given its value twice.
    /// </remarks>
    [Fact]
    public void SetBackdropAndSetDarkTitleBar_AfterAPaintThatThrew_PaintTheSameValueAgain() =>
        ui.Invoke(() =>
        {
            var surface = new WindowSurface();
            var backdrops = new List<Color>();
            var titleBars = new List<bool>();
            surface.Bind(PaintBackdrop, PaintTitleBar, null, usesMica: false);
            Color dark = Color.FromRgb(0x292929);

            _ = Assert.Throws<InvalidOperationException>(() => surface.SetDarkTitleBar(true));
            bool? afterFailedTitleBar = surface.DarkTitleBar;
            surface.SetDarkTitleBar(true);
            _ = Assert.Throws<InvalidOperationException>(() => surface.SetBackdrop(dark));
            Color? afterFailedBackdrop = surface.Backdrop;
            surface.SetBackdrop(dark);

            Assert.Equal(((bool?)null, (Color?)null), (afterFailedTitleBar, afterFailedBackdrop));
            Assert.Equal(((bool?)true, (Color?)dark), (surface.DarkTitleBar, surface.Backdrop));
            Assert.Equal([true, true], titleBars);
            Assert.Equal([dark, dark], backdrops);

            void PaintBackdrop(Color color)
            {
                backdrops.Add(color);
                if (backdrops.Count == 1)
                {
                    throw new InvalidOperationException("The first paint of the backdrop fails.");
                }
            }

            void PaintTitleBar(bool value)
            {
                titleBars.Add(value);
                if (titleBars.Count == 1)
                {
                    throw new InvalidOperationException("The first paint of the title bar fails.");
                }
            }
        });

    /// <summary>
    /// The surface tells its paint the popups' color of text only when it differs from the last one, and keeps the last one; it has
    /// none before the first (design §13.1, "ツールチップ"; Issue #1302's answer to question 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A new surface bound to a paint of the popups' text that records each color it is given.
    ///
    /// Steps:
    /// - Read the color. Set #242424, #242424 again, and #FFFFFF; read the color after each.
    ///
    /// Expected:
    /// - None, then #242424 twice, then #FFFFFF; the paint was given #242424 and #FFFFFF, once each.
    /// </remarks>
    [Fact]
    public void SetForeground_PaintsOnlyAChange_AndKeepsTheLastColor() =>
        ui.Invoke(() =>
        {
            var surface = new WindowSurface();
            var painted = new List<Color>();
            surface.Bind(null, null, painted.Add, usesMica: false);
            Color dark = Color.FromRgb(0x242424);
            Color white = Color.FromRgb(0xFFFFFF);
            var seen = new List<Color?> { surface.Foreground };

            surface.SetForeground(dark);
            seen.Add(surface.Foreground);
            surface.SetForeground(dark);
            seen.Add(surface.Foreground);
            surface.SetForeground(white);
            seen.Add(surface.Foreground);

            Assert.Equal([null, dark, dark, white], seen);
            Assert.Equal([dark, white], painted);
        });

    /// <summary>
    /// The surface belongs to the UI thread: a call from another thread throws and changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A new surface; the UI thread is the fixture's.
    ///
    /// Steps:
    /// - Set the backdrop, the title bar, and the popups' color of text from a thread of the pool.
    ///
    /// Expected:
    /// - All three throw <see cref="InvalidOperationException"/>; the surface still has no value.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task SetBackdropSetDarkTitleBarAndSetForeground_OffTheUiThread_Throw()
    {
        ui.Invoke(static () => Assert.True(UiThread.CheckAccess()));
        var surface = new WindowSurface();
        CancellationToken cancel = TestContext.Current.CancellationToken;

        // Method groups, not lambdas: the calls are what is tested off the UI thread (XYLEM100 reports a lambda).
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(SetBackdrop, cancel));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(SetDarkTitleBar, cancel));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(SetForeground, cancel));

        Assert.Null(surface.Backdrop);
        Assert.Null(surface.DarkTitleBar);
        Assert.Null(surface.Foreground);

        void SetBackdrop() => surface.SetBackdrop(Color.FromRgb(0x000000));
        void SetDarkTitleBar() => surface.SetDarkTitleBar(true);
        void SetForeground() => surface.SetForeground(Color.FromRgb(0xFFFFFF));
    }
}
