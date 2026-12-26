using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The announcer of a headless app's windows (row AX5, design §4.4.1, "命令で読ませる口"): which window a message goes to, and the
// calls that do nothing or throw. The headless window records what a desktop window gives assistive technology.
public sealed class AnnouncerTests
{
    /// <summary>
    /// A part reads the window's announcer once and calls it after an <c>await</c>, where there is no current scope: the message goes
    /// to that window, with the priority given, and each call is its own message, one with the same words too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose root reads <see cref="Announcer.Current"/>.
    ///
    /// Steps:
    /// - Await a task that completes later, and then announce "Saved" twice and "Failed" as important; pump.
    ///
    /// Expected:
    /// - The app's announcements are the three, in order: "Saved" and "Saved" normal, and "Failed" important.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnnouncerReadBeforeAnAwait_AnnouncesInItsWindowAfterIt()
    {
        IAnnouncer? announcer = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            announcer = Announcer.Current.Use();
            return Box();
        });
        var saved = new TaskCompletionSource();

        async Task SaveAsync()
        {
            await saved.Task;
            announcer!.Announce("Saved");
            announcer.Announce("Saved");
            announcer.Announce("Failed", AnnouncePriority.Important);
        }

        Task done = SaveAsync();
        Assert.Empty(app.Announcements);
        saved.SetResult();
        _ = app.PumpAndSettle();
        await done;

        Assert.Equal(
            [
                new HeadlessAnnouncement("Saved", AnnouncePriority.Normal),
                new HeadlessAnnouncement("Saved", AnnouncePriority.Normal),
                new HeadlessAnnouncement("Failed", AnnouncePriority.Important),
            ],
            app.Announcements
        );
    }

    /// <summary>
    /// A part of a window that another one owns announces in the owned window, not in its owner, and does nothing once it closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose window owns an open one; both contents read <see cref="Announcer.Current"/>.
    ///
    /// Steps:
    /// - Announce "owned" with the owned window's announcer, and "owner" with the owner's. Close the owned window by its signal, and
    ///   announce "late" with its announcer.
    ///
    /// Expected:
    /// - The owned window has "owned" alone, and the owner "owner" alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnedWindowsAnnouncer_AnnouncesInTheOwnedWindow()
    {
        IAnnouncer owner = null!;
        IAnnouncer inner = null!;
        Signal<bool> open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Announcer.Current.Use();
            return Window(
                open,
                () =>
                {
                    inner = Announcer.Current.Use();
                    return Box();
                },
                new OwnedWindowOptions("owned")
            );
        });
        _ = app.PumpAndSettle();
        HeadlessWindow owned = app.Windows[1];

        inner.Announce("owned");
        owner.Announce("owner");
        open.Set(false);
        _ = app.PumpAndSettle();
        inner.Announce("late");

        Assert.Equal([new HeadlessAnnouncement("owned", AnnouncePriority.Normal)], owned.Announcements);
        Assert.Equal([new HeadlessAnnouncement("owner", AnnouncePriority.Normal)], app.Announcements);
    }

    /// <summary>
    /// Each window has an announcer of its own, and <see cref="WindowHandle.Announce"/> goes to
    /// the handle's window. A window that is not in front takes messages.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app with a second window; both roots read <see cref="Announcer.Current"/>.
    ///
    /// Steps:
    /// - Announce "first" with the first window's announcer, which is behind, and "second" with the second's.
    /// - Announce "handle" with the second window's handle, as important.
    ///
    /// Expected:
    /// - The first window has "first" alone; the second has "second" and then "handle", which is important.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnnouncersOfTwoWindows_AnnounceEachInItsOwn()
    {
        IAnnouncer? first = null;
        IAnnouncer? second = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            first = Announcer.Current.Use();
            return Box();
        });
        HeadlessWindow window = app.OpenWindow(() =>
        {
            second = Announcer.Current.Use();
            return Box();
        });
        _ = app.PumpAndSettle();

        Assert.False(app.Windows[0].IsActive);
        first!.Announce("first");
        second!.Announce("second");
        window.Handle!.Announce("handle", AnnouncePriority.Important);

        Assert.Equal([new HeadlessAnnouncement("first", AnnouncePriority.Normal)], app.Announcements);
        Assert.Equal(
            [new HeadlessAnnouncement("second", AnnouncePriority.Normal), new HeadlessAnnouncement("handle", AnnouncePriority.Important)],
            window.Announcements
        );
    }

    /// <summary>
    /// After its window closed, an announcer and the handle do nothing, as <see cref="WindowHandle.SetState"/> does nothing: the work
    /// whose end they tell may end after the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app with a second window, whose root reads <see cref="Announcer.Current"/>.
    ///
    /// Steps:
    /// - Close the second window; announce with its announcer and with its handle.
    ///
    /// Expected:
    /// - Neither throws, and neither window has a message.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Announce_AfterTheWindowClosed_DoesNothing()
    {
        IAnnouncer? announcer = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(static () => Box());
        HeadlessWindow window = app.OpenWindow(() =>
        {
            announcer = Announcer.Current.Use();
            return Box();
        });
        WindowHandle handle = window.Handle!;
        window.Close();
        _ = app.PumpAndSettle();

        announcer!.Announce("late");
        handle.Announce("late");

        Assert.Empty(window.Announcements);
        Assert.Empty(app.Announcements);
    }

    /// <summary>
    /// A null message, a priority that is none of the values, and a call from another thread throw; an empty message is no message.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app whose root reads <see cref="Announcer.Current"/>.
    ///
    /// Steps:
    /// - Announce null, "Saved" with the priority 2, and "" ; announce "Saved" from a thread of the pool.
    /// - Read <see cref="Announcer.Current"/> with no current scope.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/>, <see cref="ArgumentOutOfRangeException"/>, nothing, and
    ///   <see cref="InvalidOperationException"/>; the read throws <see cref="InvalidOperationException"/>. No message is recorded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Announce_WithWhatItDoesNotTake_Throws()
    {
        IAnnouncer? announcer = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            announcer = Announcer.Current.Use();
            return Box();
        });

        _ = Assert.Throws<ArgumentNullException>(() => announcer!.Announce(null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => announcer!.Announce("Saved", (AnnouncePriority)2));
        announcer!.Announce(string.Empty);
        Exception? other = null;
        var thread = new Thread(() => other = Record.Exception(() => announcer.Announce("Saved")));
        thread.Start();
        thread.Join();

        _ = Assert.IsType<InvalidOperationException>(other);
        _ = Assert.Throws<InvalidOperationException>(static () => Announcer.Current.Use());
        Assert.Empty(app.Announcements);
    }
}
