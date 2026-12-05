using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// What opens a URI in a headless app (row PL2, design §6.0, "URI を開く口"): the hyperlink button and the link in a text that open
// one, the launcher the window provides at its root, and the headless launcher, which records and opens nothing.
// A text with a link sits in a row, so that its box is its line and a click at the box's center falls on the link.
public sealed class UriLaunchTests
{
    private static readonly Uri Docs = new("https://example.com/docs");

    /// <summary>
    /// A hyperlink button with a URI runs its click and then gives the URI to the window's launcher, on a click, Enter, and Space
    /// alike; assistive technology reads a hyperlink whose URL is the URI (design §13.1, "HyperlinkButton の URI").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hyperlink button with <see cref="Docs"/> whose click records how many URIs the app's launcher had then, focused.
    ///
    /// Steps:
    /// - Click it; read the launcher. Down of Enter; down and up of Space. Read the node's role and URL.
    ///
    /// Expected:
    /// - After the click, the click saw 0 URIs and the launcher has <see cref="Docs"/>. After the keys, the clicks saw 1 and 2, and
    ///   the launcher has <see cref="Docs"/> three times.
    /// - The role is a hyperlink and the URL is "https://example.com/docs".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HyperlinkButton_Click_RunsTheClickThenOpensTheUri()
    {
        var seen = new List<int>();
        Element button = default;
        HeadlessApp? running = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            button = HyperlinkButton(Box().Width(100).Height(30), Docs, () => seen.Add(running!.Launcher.Launched.Count))
        );
        running = app;
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        app.Pointer.Click(button);
        _ = app.PumpAndSettle();
        Assert.Equal([0], seen);
        Assert.Equal([Docs], app.Launcher.Launched);

        _ = app.Keyboard.Down(Key.Enter);
        _ = app.Keyboard.Press(Key.Space);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityNode node = app.Tree.Accessibility.Find(button.Node)!;

        Assert.Equal([0, 1, 2], seen);
        Assert.Equal([Docs, Docs, Docs], app.Launcher.Launched);
        Assert.Equal((SemanticsRole.Hyperlink, "https://example.com/docs"), (node.Role, node.Url));
    }

    /// <summary>
    /// A hyperlink button with a URI and no click opens the URI; one whose click throws opens nothing, and the exception goes to the
    /// handler of unhandled exceptions (design §13.1, "HyperlinkButton の URI"; Avalonia's order, where Click is raised first).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hyperlink button with <see cref="Docs"/> and no click, and one with another URI whose click throws. The handler of
    ///   unhandled exceptions records, and is put back after.
    ///
    /// Steps:
    /// - Click the first, then the second.
    ///
    /// Expected:
    /// - The launcher has <see cref="Docs"/> alone; the handler received the click's exception.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HyperlinkButton_WithoutAClick_Opens_AndAClickThatThrowsOpensNothing()
    {
        var boom = new InvalidOperationException("boom");
        Element plain = default;
        Element throwing = default;
        var reported = new List<Exception>();
        Action<Exception> previous = ReactiveRuntime.UnhandledExceptionHandler;
        ReactiveRuntime.UnhandledExceptionHandler = reported.Add;
        try
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Column(
                    plain = HyperlinkButton(Box().Width(100).Height(30), Docs),
                    throwing = HyperlinkButton(Box().Width(100).Height(30), new Uri("https://example.com/other"), () => throw boom)
                )
            );
            _ = app.PumpAndSettle();

            app.Pointer.Click(plain);
            app.Pointer.Click(throwing);
            _ = app.PumpAndSettle();

            Assert.Equal([Docs], app.Launcher.Launched);
            Assert.Same(boom, Assert.Single(reported));
        }
        finally
        {
            ReactiveRuntime.UnhandledExceptionHandler = previous;
        }
    }

    /// <summary>
    /// A hyperlink button reads the launcher of the scope that makes it, so a test's fake provided around a part of the tree gets
    /// the URI in place of the window's (design §6.0, "URI を開く口", question 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hyperlink button with <see cref="Docs"/>, made inside a scope that provides a launcher of its own.
    ///
    /// Steps:
    /// - Click it.
    ///
    /// Expected:
    /// - The fake has <see cref="Docs"/>; the app's launcher has nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HyperlinkButton_ReadsTheLauncherOfItsScope()
    {
        var fake = new HeadlessLauncher();
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            UriLauncher.Current.Provide(fake, () => button = HyperlinkButton(Box().Width(100).Height(30), Docs))
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(button);
        _ = app.PumpAndSettle();

        Assert.Equal([Docs], fake.Launched);
        Assert.Empty(app.Launcher.Launched);
    }

    /// <summary>
    /// A link in a text that opens a URI runs its click and then gives the URI to the window's launcher; one with no click opens it
    /// too. Each link's node of the accessibility tree has the URI as its URL (design §4.8, "URI を開くリンク").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text that is one link to <see cref="Docs"/> whose click records how many URIs the launcher had then, and a text that is
    ///   one link to "https://example.com/other" with no click.
    ///
    /// Steps:
    /// - Click the first text, then the second. Read the link nodes.
    ///
    /// Expected:
    /// - The click saw 0 URIs; the launcher has <see cref="Docs"/> and the other URI, in order.
    /// - The first text's link node is a hyperlink "Read the docs" with the URL "https://example.com/docs"; the second's has
    ///   "https://example.com/other".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextLink_Click_RunsTheClickThenOpensTheUri()
    {
        var other = new Uri("https://example.com/other");
        var seen = new List<int>();
        HeadlessApp? running = null;
        PointerHandler click = (in PointerEvent e) => seen.Add(running!.Launcher.Launched.Count);
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            first = Elements.Text(
                (ref w) =>
                {
                    using (w.Link(Docs, click))
                    {
                        w.Write("Read the docs".AsSpan());
                    }
                }
            );
            second = Elements.Text(
                (ref w) =>
                {
                    using (w.Link(other))
                    {
                        w.Write("Other".AsSpan());
                    }
                }
            );
            return Column(Row(first), Row(second));
        });
        running = app;
        _ = app.PumpAndSettle();

        app.Pointer.Click(first);
        app.Pointer.Click(second);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityNode firstLink = Assert.Single(app.Tree.Accessibility.Find(first.Node)!.Links);
        AccessibilityNode secondLink = Assert.Single(app.Tree.Accessibility.Find(second.Node)!.Links);

        Assert.Equal([0], seen);
        Assert.Equal([Docs, other], app.Launcher.Launched);
        Assert.Equal((SemanticsRole.Hyperlink, "Read the docs", "https://example.com/docs"), (firstLink.Role, firstLink.Name, firstLink.Url));
        Assert.Equal("https://example.com/other", secondLink.Url);
    }

    /// <summary>
    /// A link in a text whose click throws opens nothing, and the exception goes to the handler of unhandled exceptions (design §4.8,
    /// "URI を開くリンク").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text that is one link to <see cref="Docs"/> whose click throws. The handler of unhandled exceptions records, and is put
    ///   back after.
    ///
    /// Steps:
    /// - Click the text.
    ///
    /// Expected:
    /// - The launcher has nothing; the handler received the click's exception.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextLink_ClickThatThrows_OpensNothing()
    {
        var boom = new InvalidOperationException("boom");
        PointerHandler click = (in PointerEvent e) => throw boom;
        Element text = default;
        var reported = new List<Exception>();
        Action<Exception> previous = ReactiveRuntime.UnhandledExceptionHandler;
        ReactiveRuntime.UnhandledExceptionHandler = reported.Add;
        try
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                text = Elements.Text(
                    (ref w) =>
                    {
                        using (w.Link(Docs, click))
                        {
                            w.Write("Docs".AsSpan());
                        }
                    }
                );
                return Column(Row(text));
            });
            _ = app.PumpAndSettle();

            app.Pointer.Click(text);
            _ = app.PumpAndSettle();

            Assert.Empty(app.Launcher.Launched);
            Assert.Same(boom, Assert.Single(reported));
        }
        finally
        {
            ReactiveRuntime.UnhandledExceptionHandler = previous;
        }
    }

    /// <summary>
    /// A link whose URI changes in a later write opens the new URI, and its node's URL follows; a write with an equal URI keeps the
    /// link (design §4.8, "URI を開くリンク"). A URI that differs only by its fragment differs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text that is one link to the URI of a signal that compares by reference, at <see cref="Docs"/>.
    ///
    /// Steps:
    /// - Set the signal to "https://example.com/docs#next"; settle; click the text; read the link node.
    ///
    /// Expected:
    /// - The launcher has "https://example.com/docs#next" alone; the node's URL is that URI.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextLink_UriThatChanges_OpensTheNewUri()
    {
        var next = new Uri("https://example.com/docs#next");

        // Uri.Equals leaves the fragment out, so the signal compares by reference to see the change.
        var uri = Signal.Create<Uri>(Docs, ReferenceEqualityComparer.Instance);
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            text = Elements.Text(
                (ref w) =>
                {
                    using (w.Link(uri.Get()))
                    {
                        w.Write("Docs".AsSpan());
                    }
                }
            );
            return Column(Row(text));
        });
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        uri.Set(next);
        _ = app.PumpAndSettle();
        app.Pointer.Click(text);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityNode link = Assert.Single(app.Tree.Accessibility.Find(text.Node)!.Links);

        Assert.Same(next, Assert.Single(app.Launcher.Launched));
        Assert.Equal("https://example.com/docs#next", link.Url);
    }

    /// <summary>
    /// A link to a <c>file</c> URI runs its click, and the launcher refuses the URI without recording it (design §6.0, "URI を開く口",
    /// question 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text that is one link to "file:///C:/Windows/System32/calc.exe" whose click counts.
    ///
    /// Steps:
    /// - Click the text.
    ///
    /// Expected:
    /// - One click; the launcher has nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextLink_FileUri_RunsTheClickAndOpensNothing()
    {
        var file = new Uri("file:///C:/Windows/System32/calc.exe");
        int clicks = 0;
        PointerHandler click = (in PointerEvent e) => clicks++;
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            text = Elements.Text(
                (ref w) =>
                {
                    using (w.Link(file, click))
                    {
                        w.Write("Calculator".AsSpan());
                    }
                }
            );
            return Column(Row(text));
        });
        _ = app.PumpAndSettle();

        app.Pointer.Click(text);
        _ = app.PumpAndSettle();

        Assert.Equal(1, clicks);
        Assert.Empty(app.Launcher.Launched);
    }

    /// <summary>
    /// The headless launcher records the URIs it takes and returns <see cref="HeadlessLauncher.Result"/> for them; it refuses a
    /// relative URI and a <c>file</c> URI in any case with <see langword="false"/>, recording neither (design §6.0, "URI を開く口",
    /// question 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app; its launcher's result is true.
    ///
    /// Steps:
    /// - Launch <see cref="Docs"/>; set the result to false; launch "mailto:a@example.com", "docs/index.html" as a relative URI,
    ///   and "FILE:///C:/x.exe".
    ///
    /// Expected:
    /// - Each task has completed when its call returns: true, then false three times. A null URI throws
    ///   <see cref="ArgumentNullException"/>.
    /// - The launcher has <see cref="Docs"/> and the mailto URI, which it took with the result false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeadlessLauncher_RecordsWhatItTakes_AndRefusesRelativeAndFileUris()
    {
        var mail = new Uri("mailto:a@example.com");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        HeadlessLauncher launcher = app.Launcher;

        Task<bool> docs = launcher.LaunchUriAsync(Docs);
        launcher.Result = false;
        Task<bool>[] refused =
        [
            launcher.LaunchUriAsync(mail),
            launcher.LaunchUriAsync(new Uri("docs/index.html", UriKind.Relative)),
            launcher.LaunchUriAsync(new Uri("FILE:///C:/x.exe")),
        ];

        Assert.True(docs.IsCompletedSuccessfully && docs.Result);
        Assert.All(refused, task => Assert.False(!task.IsCompletedSuccessfully || task.Result));
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            _ = launcher.LaunchUriAsync(null!);
        });
        Assert.Equal([Docs, mail], launcher.Launched);
    }
}
