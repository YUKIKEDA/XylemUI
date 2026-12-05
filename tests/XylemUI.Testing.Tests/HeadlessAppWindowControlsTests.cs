using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The window's controls in a headless app (row TB1, design §6.0.2, "ヘッドレス"): the window is active and not maximized from the
// start, SetActive and SetMaximized change the values the tree reads, and the operations of WindowControls are counted, a toggle of
// the maximized state changing it.
public sealed class HeadlessAppWindowControlsTests
{
    /// <summary>
    /// The tree reads the window's controls at its root: the default title, the OS's title bar, active, and not maximized; the
    /// values follow <see cref="HeadlessApp.SetActive"/> and <see cref="HeadlessApp.SetMaximized"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose root reads <see cref="WindowControls.Current"/> and makes an effect that records (active, maximized) each
    ///   time either changes.
    ///
    /// Steps:
    /// - Read the controls. SetActive(false); SetMaximized(true); SetMaximized(true) again; SetActive(true); SetMaximized(false).
    ///
    /// Expected:
    /// - "XylemUI", <see cref="TitleBarKind.System"/>. The records: (true, false), (false, false), (false, true), (true, true),
    ///   (true, false): the second SetMaximized(true) records nothing. <see cref="HeadlessApp.IsMaximized"/> is false at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Controls_StartActiveAndNotMaximized_AndFollowTheApp()
    {
        WindowControls? controls = null;
        var records = new List<(bool Active, bool Maximized)>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            WindowControls read = WindowControls.Current.Use();
            controls = read;
            _ = Effect.Create(() => records.Add((read.IsActive.Get(), read.IsMaximized.Get())));
            return Box();
        });

        app.SetActive(false);
        app.SetMaximized(true);
        app.SetMaximized(true);
        app.SetActive(true);
        app.SetMaximized(false);
        _ = app.PumpAndSettle();

        Assert.Equal("XylemUI", controls!.Title);
        Assert.Equal(TitleBarKind.System, controls.TitleBar);
        (bool, bool)[] expected = [(true, false), (false, false), (false, true), (true, true), (true, false)];
        Assert.Equal(expected, records);
        Assert.False(app.IsMaximized);
    }

    /// <summary>
    /// The operations a click asks for are counted, and a toggle of the maximized state changes it, as the OS would.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with three boxes of 20 x 20 in a row whose clicks call <see cref="WindowControls.Minimize"/>,
    ///   <see cref="WindowControls.ToggleMaximize"/>, and <see cref="WindowControls.Close"/>.
    ///
    /// Steps:
    /// - Click the first box; click the second and read the state; click the second again and read the state; click the third.
    ///
    /// Expected:
    /// - One minimize, two toggles, one close. Maximized after the first toggle, not after the second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Operations_AreCounted_AndAToggleChangesTheState()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            WindowControls controls = WindowControls.Current.Use();
            return Row(
                Box().Width(20).Height(20).OnClick(controls.Minimize),
                Box().Width(20).Height(20).OnClick(controls.ToggleMaximize),
                Box().Width(20).Height(20).OnClick(controls.Close)
            );
        });

        app.Pointer.Click(10, 10);
        app.Pointer.Click(30, 10);
        bool afterFirst = app.IsMaximized;
        app.Pointer.Click(30, 10);
        bool afterSecond = app.IsMaximized;
        app.Pointer.Click(50, 10);
        _ = app.PumpAndSettle();

        Assert.Equal(1, app.MinimizeRequests);
        Assert.Equal(2, app.ToggleMaximizeRequests);
        Assert.Equal(1, app.CloseRequests);
        Assert.True(afterFirst);
        Assert.False(afterSecond);
    }

    /// <summary>
    /// <see cref="HeadlessApp.WindowControlAt"/> answers what the OS's hit test of a desktop window whose tree draws its title bar
    /// would, at a logical point tested in its physical pixel (design §6.0.2, decided in PR #1012's question 16); a window with the
    /// OS's title bar answers the client area everywhere. The tree reads the title bar it was opened with.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two apps at a scale of 1.5 with a bar of 200 x 30 marked Drag, holding at its right end a box of 40 x 30 marked Close and
    ///   below it a box that takes clicks: the first with <see cref="TitleBarKind.Custom"/>, the second with the default.
    ///
    /// Steps:
    /// - Ask the first at (10, 10), (170, 10), (10, 50), and (500, 10); ask the second at (10, 10).
    ///
    /// Expected:
    /// - Drag, Close, the client area, the client area; the controls report Custom. The second: the client area, and its controls
    ///   report System.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowControlAt_AnswersTheMarks_OnlyWithTheTitleBarTheTreeDraws()
    {
        TitleBarKind? customKind = null;
        TitleBarKind? systemKind = null;
        await using HeadlessApp custom = await HeadlessApp.StartAsync(
            () =>
            {
                customKind = WindowControls.Current.Use().TitleBar;
                return Bar();
            },
            new HeadlessOptions { TitleBar = TitleBarKind.Custom, Scale = 1.5f }
        );
        await using HeadlessApp system = await HeadlessApp.StartAsync(
            () =>
            {
                systemKind = WindowControls.Current.Use().TitleBar;
                return Bar();
            },
            new HeadlessOptions { Scale = 1.5f }
        );

        WindowControlArea?[] answers =
        [
            custom.WindowControlAt(10, 10),
            custom.WindowControlAt(170, 10),
            custom.WindowControlAt(10, 50),
            custom.WindowControlAt(500, 10),
        ];

        Assert.Equal([WindowControlArea.Drag, WindowControlArea.Close, null, null], answers);
        Assert.Equal(TitleBarKind.Custom, customKind);
        Assert.Null(system.WindowControlAt(10, 10));
        Assert.Equal(TitleBarKind.System, systemKind);

        static Element Bar() =>
            Column(
                Row(Box().Width(160), Box().Width(40).WindowControlArea(WindowControlArea.Close))
                    .Width(200)
                    .Height(30)
                    .WindowControlArea(WindowControlArea.Drag),
                Box().Width(200).Height(50).OnClick(static () => { })
            );
    }
}
