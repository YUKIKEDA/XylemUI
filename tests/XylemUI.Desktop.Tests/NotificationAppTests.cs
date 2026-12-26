using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The app's notifications (row D6, design §6.0.3, "通知"), through XylemApp.ShowNotification as an app's code calls it, and
// HeadlessApp.Notifications as the notification center would hold them.
public sealed class NotificationAppTests
{
    /// <summary>
    /// A notification shown is held; one with the tag of a shown one takes its place, one without a tag is added; removing the
    /// registration clears them all (design §6.0.3, "ヘッドレス"; Issue #164, comments 8089521597 and 8089519290).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app with an ID.
    ///
    /// Steps:
    /// - Show "3 new" with the tag "mail", "Saved" with no tag, and "4 new" with the tag "mail". Remove the registration.
    ///
    /// Expected:
    /// - Each show returns true.
    /// - Before the removal: "4 new" where "3 new" was, then "Saved".
    /// - After it: none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Notifications_ReplaceByTag_AndGoWithTheRegistration()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box, new HeadlessOptions { AppId = "XylemUI.Tests.Notes" });
        var three = new AppNotification("Mail", "3 new") { Tag = "mail" };
        var saved = new AppNotification("Notes", "Saved");
        var four = new AppNotification("Mail", "4 new") { Tag = "mail" };

        bool[] shown = [XylemApp.ShowNotification(three), XylemApp.ShowNotification(saved), XylemApp.ShowNotification(four)];
        AppNotification[] held = [.. app.Notifications];
        XylemApp.RemoveNotificationRegistration();

        Assert.Equal([true, true, true], shown);
        Assert.Equal([four, saved], held);
        Assert.Empty(app.Notifications);
    }

    /// <summary>
    /// A press runs NotificationActivated once with the notification's arguments, from the queue; a press of a notification the app
    /// does not hold runs nothing; a start by a press gives one press that says so (design §6.0.3, "受け取り", "起動していない時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app with an ID and a handler of the presses, started by a press with the arguments "open=1".
    ///
    /// Steps:
    /// - Read the presses before and after the queue runs. Show a notification with the arguments "a&amp;b" and one with none; press
    ///   both, and one never shown; run the queue.
    ///
    /// Expected:
    /// - Before the queue ran, no press; after it, the start's ("open=1", true).
    /// - Pressing the one never shown returns false.
    /// - Then ("a&amp;b", false) and ("", false), in the order pressed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Presses_RunTheHandler_FromTheQueue()
    {
        var presses = new List<NotificationActivation>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            Box,
            new HeadlessOptions
            {
                AppId = "XylemUI.Tests.Notes",
                NotificationActivated = presses.Add,
                LaunchedByNotification = "open=1",
            }
        );
        int beforeQueue = presses.Count;
        _ = app.PumpAndSettle();
        NotificationActivation[] started = [.. presses];

        var first = new AppNotification("Notes", "One") { Arguments = "a&b" };
        var second = new AppNotification("Notes", "Two");
        _ = XylemApp.ShowNotification(first);
        _ = XylemApp.ShowNotification(second);
        bool[] pressed = [app.Activate(first), app.Activate(second), app.Activate(new AppNotification("Notes", "Never"))];
        _ = app.PumpAndSettle();

        Assert.Equal(0, beforeQueue);
        Assert.Equal([new NotificationActivation("open=1", true)], started);
        Assert.Equal([true, true, false], pressed);
        Assert.Equal(
            [new NotificationActivation("open=1", true), new NotificationActivation("a&b", false), new NotificationActivation(string.Empty, false)],
            presses
        );
    }

    /// <summary>
    /// With no app ID, showing and removing throw; a text with a character XML 1.0 cannot hold throws, naming the member, and shows
    /// nothing (design §6.0.3, "ID", "呼び方"; Issue #164, comment 8089519769).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app without an ID, and one with an ID.
    ///
    /// Steps:
    /// - Without the ID: show a notification; remove the registration. With it: show one whose title holds U+0000, one whose body
    ///   holds a high surrogate alone, one whose arguments hold U+001B, and one whose title holds tab, line feed, carriage return, and
    ///   an emoji.
    ///
    /// Expected:
    /// - Without the ID: both throw <see cref="InvalidOperationException"/>.
    /// - With it: the first three throw <see cref="ArgumentException"/> naming Title, Body, and Arguments, and the last is shown;
    ///   the app holds the last only.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Show_RefusesNoId_AndWhatXmlCannotHold()
    {
        await using (HeadlessApp none = await HeadlessApp.StartAsync(Box))
        {
            _ = Assert.Throws<InvalidOperationException>(() => XylemApp.ShowNotification(new AppNotification("T", "B")));
            _ = Assert.Throws<InvalidOperationException>(XylemApp.RemoveNotificationRegistration);
        }

        await using HeadlessApp app = await HeadlessApp.StartAsync(Box, new HeadlessOptions { AppId = "XylemUI.Tests.Notes" });
        string?[] refused =
        [
            Assert.Throws<ArgumentException>(() => XylemApp.ShowNotification(new AppNotification("a\0b", "B"))).ParamName,
            Assert.Throws<ArgumentException>(() => XylemApp.ShowNotification(new AppNotification("T", "a\uD83Db"))).ParamName,
            Assert.Throws<ArgumentException>(() => XylemApp.ShowNotification(new AppNotification("T", "B") { Arguments = "\u001B" })).ParamName,
        ];
        var kept = new AppNotification("a\tb\nc\rd 😀", "B");

        Assert.True(XylemApp.ShowNotification(kept));
        Assert.Equal(["Title", "Body", "Arguments"], refused);
        Assert.Equal([kept], app.Notifications);
    }
}
