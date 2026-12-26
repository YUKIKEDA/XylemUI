using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The route of a key while no node has the focus (design §7.2, "配る経路", Issue #1953): it starts at the node the root function
// returned, then passes the theme's wrapper and the window's root, in each window, as in a window with no wrapper.
public sealed class KeyRootTests
{
    /// <summary>
    /// With no focus, a key reaches the handler on the app's root first, then the wrapper's, in the first window and in a second one;
    /// a window with no wrapper reaches the app's root alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose wrapper, when there is one, puts the root's node in a box that records a key coming up to it; a root function
    ///   that returns a box recording the same with the window's name.
    ///
    /// Steps:
    /// - With nothing focused, press F in the first window; open a second window, press F in it.
    ///
    /// Expected:
    /// - With the wrapper: "first", "wrapper", then "second", "wrapper". With none: "first", then "second".
    /// </remarks>
    /// <param name="wrapped">Whether the app has a wrapper.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Key_WithNoFocus_StartsAtTheAppsRootInEachWindow(bool wrapped)
    {
        var log = new List<string>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Recording("first", log),
            new HeadlessOptions { RootWrapper = wrapped ? root => Wrapper(root, log) : null }
        );
        _ = app.PumpAndSettle();

        _ = app.Keyboard.Press(Key.F);
        HeadlessWindow second = app.OpenWindow(() => Recording("second", log));
        _ = app.PumpAndSettle();
        _ = second.Keyboard.Press(Key.F);

        string[] expected = wrapped ? ["first", "wrapper", "second", "wrapper"] : ["first", "second"];
        Assert.Equal(expected, log);
    }

    /// <summary>
    /// While a modal popup of the app's root is open with the focus in it, a key takes the same route with a wrapper as with none,
    /// and with no focus left in the popup the app's root takes the key before the wrapper.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app, with and without a wrapper that records a key coming up to it, whose root records a key and opens a modal popup
    ///   holding a focusable box that records a key.
    ///
    /// Steps:
    /// - Open the popup; focus its box; press F; make the box unfocusable, which takes the focus off it; press F again.
    ///
    /// Expected:
    /// - The two logs, the wrapper's entries left out, are equal; the wrapped log has "wrapper" after "root" wherever both are.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Key_InAModalPopup_TakesTheRouteOfAWindowWithNoWrapper()
    {
        List<string> plain = await PopupLog(wrapped: false);
        List<string> wrapped = await PopupLog(wrapped: true);

        Assert.NotEmpty(plain);
        Assert.Equal(plain, wrapped.Where(static e => e != "wrapper"));
        for (int i = 0; i < wrapped.Count; i++)
        {
            if (wrapped[i] == "wrapper")
            {
                Assert.True(i > 0 && wrapped[i - 1] == "root", string.Join(", ", wrapped));
            }
        }
    }

    private static async Task<List<string>> PopupLog(bool wrapped)
    {
        var log = new List<string>();
        Signal<bool> open = Signal.Create(false);
        Element inside = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Box()
                    .Width(100)
                    .Height(100)
                    .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => log.Add("root"))
                    .Popup(
                        open,
                        () =>
                            inside = Box()
                                .Width(20)
                                .Height(20)
                                .Focusable()
                                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => log.Add("popup")),
                        new PopupOptions { IsModal = true }
                    ),
            new HeadlessOptions { RootWrapper = wrapped ? root => Wrapper(root, log) : null }
        );
        open.Set(true);
        _ = app.PumpAndSettle();
        _ = app.Focus(inside);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.F);
        _ = inside.Focusable(false);
        _ = app.PumpAndSettle();
        _ = app.Keyboard.Press(Key.F);
        return log;
    }

    private static Element Recording(string name, List<string> log) =>
        Box().Width(100).Height(100).On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => log.Add(name));

    private static Element Wrapper(Func<Element> root, List<string> log) =>
        Box(root()).On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => log.Add("wrapper"));
}
