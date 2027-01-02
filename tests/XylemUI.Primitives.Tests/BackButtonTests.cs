using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The back button and the link that joins it to a page stack outside it (row NS1, design §13.1, "The page stack", "Back button",
// questions 5, 6, 14, and 15) in a headless window in English.
public sealed class BackButtonTests
{
    private static readonly string[] A = ["a"];
    private static readonly string[] Ab = ["a", "b"];

    /// <summary>
    /// A back button in a page goes back in its page stack, by a click and by Enter; on the first page it stays where it is and
    /// cannot be used. It is a button named Back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b", each a back button over a box.
    ///
    /// Steps:
    /// - Read "b"'s button's role, name, and whether it is disabled; click it; read the pages and whether "a"'s button is disabled,
    ///   and its width. Write the pages "a" and "b"; focus "b"'s button and press Enter; read the pages.
    ///
    /// Expected:
    /// - Button, Back, not disabled; "a", disabled, a width of 40; "a".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAPage_GoesBack_AndCannotBeUsedOnTheFirstPage()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Ab);
        var buttons = new Dictionary<string, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(PageStack(pages, s => s, page => buttons[page.Get()] = BackButton(Box().Width(40).Height(20)))).AlignItems(AlignItems.Start)
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo b = app.AccessibilityOf(buttons["b"]);
        Press(app, buttons["b"]);
        _ = app.PumpAndSettle();
        (string Pages, bool Disabled, float Width) first = (
            string.Join(' ', pages.Get()),
            app.AccessibilityOf(buttons["a"]).IsDisabled,
            app.Tree.Nodes.GetRef(buttons["a"].Node).Layout.Rect.Width
        );
        pages.Set(Ab);
        _ = app.PumpAndSettle();
        _ = app.Tree.MainWindow.Focus.Focus(buttons["b"].Node);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        Assert.Equal((SemanticsRole.Button, "Back", false), (b.Role, b.Name, b.IsDisabled));
        Assert.Equal(("a", true, 40f), first);
        Assert.Equal("a", string.Join(' ', pages.Get()));
    }

    /// <summary>
    /// While a guard of the last page stops going back, the back button stays enabled; a click tells the guard and leaves the
    /// pages (question 14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pages "a" and "b", each a back button; "b" has a guard that says no and counts its stops.
    ///
    /// Steps:
    /// - Click "b"'s button; read whether it is disabled, the pages, and the stops.
    ///
    /// Expected:
    /// - Not disabled, "a b", 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GuardThatStops_IsTold_TheButtonStaysEnabled()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Ab);
        var buttons = new Dictionary<string, Element>();
        int stops = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    PageStack(
                        pages,
                        s => s,
                        page =>
                        {
                            if (page.Get() == "b")
                            {
                                GuardBack(Signal.Create(false), () => stops++);
                            }

                            return buttons[page.Get()] = BackButton(Box().Width(40).Height(20));
                        }
                    )
                )
                .AlignItems(AlignItems.Start)
        );
        _ = app.PumpAndSettle();

        Press(app, buttons["b"]);
        _ = app.PumpAndSettle();

        Assert.Equal((false, "a b", 1), (app.AccessibilityOf(buttons["b"]).IsDisabled, string.Join(' ', pages.Get()), stops));
    }

    /// <summary>
    /// A back button goes back in the innermost page stack it is in, and only there: in an inner stack of one page it cannot be
    /// used, though the outer stack can go back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Outer pages "o1" and "o2"; "o2" holds an inner stack of the page "i1", a back button.
    ///
    /// Steps:
    /// - Read whether the button is disabled; click it; read both stacks.
    ///
    /// Expected:
    /// - Disabled; "o1 o2 / i1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAnInnerStack_GoesBackThereOnly()
    {
        string[] outerPages = ["o1", "o2"];
        string[] innerPages = ["i1"];
        Signal<IReadOnlyList<string>> outer = Signal.Create<IReadOnlyList<string>>(outerPages);
        Signal<IReadOnlyList<string>> inner = Signal.Create<IReadOnlyList<string>>(innerPages);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    PageStack(
                        outer,
                        s => s,
                        page =>
                            page.Get() == "o2"
                                ? PageStack(inner, s => s, _ => button = BackButton(Box().Width(40).Height(20)))
                                : Box().Width(40).Height(20)
                    )
                )
                .AlignItems(AlignItems.Start)
        );
        _ = app.PumpAndSettle();

        bool disabled = app.AccessibilityOf(button).IsDisabled;
        Press(app, button);
        _ = app.PumpAndSettle();

        Assert.True(disabled);
        Assert.Equal("o1 o2 / i1", string.Join(' ', outer.Get()) + " / " + string.Join(' ', inner.Get()));
    }

    /// <summary>
    /// A back button with a link goes back in the page stack that holds it, not in the stack the button is in; while no stack holds
    /// the link it cannot be used. A stack that replaces another, made before the other is disposed, holds the link after it
    /// (question 15).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a page stack "s" of the pages "s1" and "s2", whose page "s2" is a back button with a link, and a Show that is
    ///   false; the Show makes a page stack "p" of the pages "a" and "b" that holds the link, and its fallback a stack "q" of the
    ///   pages "a" and "b" that holds it too.
    ///
    /// Steps:
    /// - Read whether the button is disabled (q holds the link). Click it; read q's pages and whether it is disabled. Turn the Show
    ///   true; read whether the button is disabled; click it; read p's pages, whether it is disabled, and s's pages. Turn the Show
    ///   false; write q's pages "a" and "b"; read whether the button is disabled.
    ///
    /// Expected:
    /// - Not disabled; "a", disabled; not disabled, "a", disabled, "s1 s2"; not disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithALink_GoesBackInTheStackThatHoldsIt()
    {
        string[] sPages = ["s1", "s2"];
        Signal<IReadOnlyList<string>> s = Signal.Create<IReadOnlyList<string>>(sPages);
        Signal<IReadOnlyList<string>> p = Signal.Create<IReadOnlyList<string>>(Ab);
        Signal<IReadOnlyList<string>> q = Signal.Create<IReadOnlyList<string>>(Ab);
        Signal<bool> shown = Signal.Create(false);
        var link = new PageStackLink();
        var options = new PageStackOptions { Link = link };
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    PageStack(s, k => k, page => page.Get() == "s2" ? button = BackButton(Box().Width(40).Height(20), link) : Box()),
                    Show(
                        shown,
                        () => PageStack(p, k => k, _ => Box().Width(40).Height(20), options),
                        () => PageStack(q, k => k, _ => Box().Width(40).Height(20), options)
                    )
                )
                .AlignItems(AlignItems.Start)
        );
        _ = app.PumpAndSettle();

        bool before = app.AccessibilityOf(button).IsDisabled;
        Press(app, button);
        _ = app.PumpAndSettle();
        (string Pages, bool Disabled) inQ = (string.Join(' ', q.Get()), app.AccessibilityOf(button).IsDisabled);
        shown.Set(true);
        _ = app.PumpAndSettle();
        bool held = app.AccessibilityOf(button).IsDisabled;
        Press(app, button);
        _ = app.PumpAndSettle();
        (string Pages, bool Disabled, string S) inP = (string.Join(' ', p.Get()), app.AccessibilityOf(button).IsDisabled, string.Join(' ', s.Get()));
        shown.Set(false);
        q.Set(Ab);
        _ = app.PumpAndSettle();

        Assert.False(before);
        Assert.Equal(("a", true), inQ);
        Assert.False(held);
        Assert.Equal(("a", true, "s1 s2"), inP);
        Assert.False(app.AccessibilityOf(button).IsDisabled);
    }

    /// <summary>
    /// A back button whose link no page stack holds cannot be used: before the stack is made and after it leaves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A back button with a link, beside a Show that is false and makes a page stack of the pages "a" and "b" that holds the link.
    ///
    /// Steps:
    /// - Read whether the button is disabled; turn the Show true and read it; turn the Show false and read it.
    ///
    /// Expected:
    /// - Disabled; not disabled; disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LinkThatNoStackHolds_CannotBeUsed()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(Ab);
        Signal<bool> shown = Signal.Create(false);
        var link = new PageStackLink();
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    button = BackButton(Box().Width(40).Height(20), link),
                    Show(shown, () => PageStack(pages, k => k, _ => Box().Width(40).Height(20), new PageStackOptions { Link = link }))
                )
                .AlignItems(AlignItems.Start)
        );
        _ = app.PumpAndSettle();

        bool before = app.AccessibilityOf(button).IsDisabled;
        shown.Set(true);
        _ = app.PumpAndSettle();
        bool held = app.AccessibilityOf(button).IsDisabled;
        shown.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal((true, false, true), (before, held, app.AccessibilityOf(button).IsDisabled));
    }

    /// <summary>
    /// Of two live page stacks made with one link, the one made last holds it; when it is disposed, the first holds it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A back button with a link; a page stack "p" of the pages "a" and "b" with the link, and a Show that is true and makes a page
    ///   stack "q" of the pages "a" and "b" with the link, made after "p".
    ///
    /// Steps:
    /// - Click the button; read both stacks. Turn the Show false; click the button; read both stacks and whether the button is
    ///   disabled.
    ///
    /// Expected:
    /// - "a b / a"; "a / a", disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoStacksWithALink_TheLastMadeHoldsIt()
    {
        Signal<IReadOnlyList<string>> p = Signal.Create<IReadOnlyList<string>>(Ab);
        Signal<IReadOnlyList<string>> q = Signal.Create<IReadOnlyList<string>>(Ab);
        Signal<bool> shown = Signal.Create(true);
        var link = new PageStackLink();
        var options = new PageStackOptions { Link = link };
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                    button = BackButton(Box().Width(40).Height(20), link),
                    PageStack(p, k => k, _ => Box().Width(40).Height(20), options),
                    Show(shown, () => PageStack(q, k => k, _ => Box().Width(40).Height(20), options))
                )
                .AlignItems(AlignItems.Start)
        );
        _ = app.PumpAndSettle();

        Press(app, button);
        _ = app.PumpAndSettle();
        string last = string.Join(' ', p.Get()) + " / " + string.Join(' ', q.Get());
        shown.Set(false);
        _ = app.PumpAndSettle();
        Press(app, button);
        _ = app.PumpAndSettle();

        Assert.Equal("a b / a", last);
        Assert.Equal(("a / a", true), (string.Join(' ', p.Get()) + " / " + string.Join(' ', q.Get()), app.AccessibilityOf(button).IsDisabled));
    }

    /// <summary>
    /// A back button without a link is made in a page; anywhere else, making one throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root function makes a back button without a link outside any page stack.
    ///
    /// Steps:
    /// - Start the window; read what the call threw.
    ///
    /// Expected:
    /// - An <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithoutALink_OutsideAPage_Throws()
    {
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown = Record.Exception(() => BackButton(Box()));
            return Box();
        });

        _ = Assert.IsType<InvalidOperationException>(thrown);
    }

    /// <summary>
    /// A name the app gives a back button wins over Back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The page "a", a back button the app names "Up".
    ///
    /// Steps:
    /// - Read the button's name.
    ///
    /// Expected:
    /// - "Up".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppsName_Wins()
    {
        Signal<IReadOnlyList<string>> pages = Signal.Create<IReadOnlyList<string>>(A);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            PageStack(pages, s => s, _ => button = BackButton(Box()).Accessible(new AccessibilityInfo { Name = "Up" }))
        );
        _ = app.PumpAndSettle();

        Assert.Equal("Up", app.AccessibilityOf(button).Name);
    }

    // Clicks a back button and moves the pointer off it, to a place no part covers, before any time passes, so that the button's
    // tooltip never shows: its text needs HarfBuzz, which this project does not load on Linux and macOS (as TabCloseTests'
    // ClickCloseButton does). (1, 1) would be over the buttons here, which sit at the window's top left.
    private static void Press(HeadlessApp app, Element button)
    {
        app.Pointer.Click(button);
        app.Pointer.Move(700, 500);
    }
}
