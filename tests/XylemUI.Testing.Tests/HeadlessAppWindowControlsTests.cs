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
}
