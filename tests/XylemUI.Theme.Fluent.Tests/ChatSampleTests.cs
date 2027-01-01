using System.Numerics;
using Chat;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The chat sample of row CT1b (design §13.1, "チャットの見本と吹き出し", "確かめ方"), headless: sending and stopping, editing the last
// message, the moving line, the button back to the end, the picture's dialog, and what a screen reader reads. The sample's day is
// 2027-01-04; its conversation starts with a page of older messages two days before and a message with a picture the day before.
public sealed class ChatSampleTests
{
    private static readonly DateOnly Today = new(2027, 1, 4);
    private static readonly TimeSpan Frame = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// Sending turns the send button into the stop button and reads the start once; the line shows until the first letter and goes;
    /// stopping turns the button back and keeps the answer as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root in a window of 560 by 720, in the light theme, settled.
    ///
    /// Steps:
    /// - Type "Hello" in the field and press Enter; read the buttons, the announcements, the line, and the answer's Copy and rating
    ///   buttons. Pump past the first letter and three words; read the line, the answer, and its Copy and rating buttons. Press
    ///   Stop; pump a second; read the buttons and the answer.
    ///
    /// Expected:
    /// - "Stop" and no "Send"; "Writing a response" read once; the line shows, and the answer's "Copy", "Regenerate", "Good
    ///   response", and "Bad response" are disabled. Then no line, an answer of some words, and "Copy" and the ratings enabled.
    ///   Then "Send" and no "Stop", and the answer is what it was when it stopped.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Send_TurnsIntoStop_AndStopKeepsTheAnswer()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await StartAsync(model);

        ChatItem answer = SendText(app, model, "Hello");

        Assert.Single(app.FindByRole(SemanticsRole.Button, "Stop"));
        Assert.Empty(app.FindByRole(SemanticsRole.Button, "Send"));
        Assert.Single(app.Announcements, static a => a.Message == ChatApp.WritingAnnouncement);
        Assert.Single(app.FindAll("flair"));
        Assert.All(["Copy", "Regenerate", "Good response", "Bad response"], n =>
            Assert.True(app.AccessibilityOf(app.FindByRole(SemanticsRole.Button, n)[^1]).IsDisabled)
        );

        app.Pump(model.FirstLetterDelay + (3 * ChatModel.WordInterval) + Frame);
        Assert.Empty(app.FindAll("flair"));
        Assert.All(["Copy", "Good response", "Bad response"], n =>
            Assert.False(app.AccessibilityOf(app.FindByRole(SemanticsRole.Button, n)[^1]).IsDisabled)
        );
        string written = answer.Text.Get();
        Assert.NotEmpty(written);

        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "Stop")));
        app.Pump(TimeSpan.FromSeconds(1));

        Assert.Single(app.FindByRole(SemanticsRole.Button, "Send"));
        Assert.Empty(app.FindByRole(SemanticsRole.Button, "Stop"));
        Assert.Equal(written, answer.Text.Get());
        Assert.False(answer.Writing.Get());
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// A message of one line with no attachment is a bubble of one line: its content is the text alone, with no gap left for the
    /// attachments, and the bubble is the line of 20, the padding of 8 at the top and the bottom, and the border of 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled, after "Hi" was sent and answered.
    ///
    /// Steps:
    /// - Read the boxes of the last message's content and of the bubble around it.
    ///
    /// Expected:
    /// - The content is 20 high and the bubble 38.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MessageOfOneLine_IsABubbleOfOneLine()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await StartAsync(model);
        _ = SendText(app, model, "Hi");
        _ = app.PumpAndSettle();

        Element content = app.FindAll("message-content")[^1];
        Rect contentBox = app.Frames.WindowBox(content.Node);
        Rect bubbleBox = app.Frames.WindowBox(app.Tree.Nodes.GetRef(content.Node).Parent);

        Assert.Equal(20f, contentBox.Height, 0.01f);
        Assert.Equal(20f + 16 + 2, bubbleBox.Height, 0.01f);
    }

    /// <summary>
    /// The picture in a bubble shows the focus ring whole when the keys move the focus to it: the ring is inside the button, and the
    /// bubble clips only at its padding box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled, in the light theme, WARP.
    ///
    /// Steps:
    /// - Read the first whole pixel inside each of the picture button's left, right, top, and bottom edges (inside the ring of 2,
    ///   whatever the box's fraction), halfway along each; focus the button, press Shift+Tab and Tab to come back to it by the keys; read
    ///   them again.
    ///
    /// Expected:
    /// - Before, none of them is the ring's color; after, all four are.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Picture_Focused_ShowsTheWholeRing()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => ChatApp.Root(model),
            Options(Light) with
            {
                Width = 560,
                Height = 720,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Color ring = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors.ColorStrokeFocus2;
        Element picture = Assert.Single(app.FindAll("picture"));
        Rect box = app.Frames.WindowBox(picture.Node);
        int midX = (int)(box.X + (box.Width / 2));
        int midY = (int)(box.Y + (box.Height / 2));
        (int X, int Y)[] edges =
        [
            ((int)MathF.Ceiling(box.X), midY),
            ((int)MathF.Floor(box.X + box.Width) - 1, midY),
            (midX, (int)MathF.Ceiling(box.Y)),
            (midX, (int)MathF.Floor(box.Y + box.Height) - 1),
        ];
        Color[] before = Array.ConvertAll(edges, e => Pixel(app, e.X, e.Y));

        Assert.True(app.Focus(picture));
        _ = app.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        Color[] after = Array.ConvertAll(edges, e => Pixel(app, e.X, e.Y));

        Assert.All(before, c => Assert.NotEqual(ring, c));
        Assert.All(after, c => Assert.Equal(ring, c));
    }

    /// <summary>
    /// Only the user's last message has the edit button; editing it and sending puts the new text in place and writes the answer
    /// again, with no item after it but the new answer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled, after "First" and "Second" were sent and answered.
    ///
    /// Steps:
    /// - Read the edit buttons. Press the one there; read the field. Type " again" and press Enter; settle; read the items.
    ///
    /// Expected:
    /// - One button "Edit"; the field holds "Second"; the last two items are the message "Second again" and a new answer, and the
    ///   message "First" is still before them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OnlyTheLastMessage_CanBeEdited_AndItsAnswerIsWrittenAgain()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await StartAsync(model);
        _ = SendText(app, model, "First");
        _ = app.PumpAndSettle();
        ChatItem old = SendText(app, model, "Second");
        _ = app.PumpAndSettle();

        app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "Edit")));
        _ = app.PumpAndSettle();
        Assert.Equal("Second", model.Draft.Get());
        Assert.True(app.Focus(app.Find("message")));
        _ = app.Keyboard.Press(Key.End);
        _ = app.Keyboard.Type(" again");
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();

        IReadOnlyList<ChatItem> items = model.Items.Get();
        Assert.Equal((ChatItemKind.User, "Second again"), (items[^2].Kind, items[^2].Text.Get()));
        Assert.Equal(ChatItemKind.Answer, items[^1].Kind);
        Assert.NotSame(old, items[^1]);
        Assert.Equal("First", items[^4].Text.Get());
    }

    /// <summary>
    /// The button back to the end is not there while the list follows its end; scrolled up, it shows; a message sent in the field
    /// takes the list to its end, so the button goes (row CT1b: ScrollToEnd after sending); scrolled up again, a message that comes
    /// shows its number in the button's name; pressed, the list follows again and the button goes. The sample has no other side
    /// whose messages come by themselves, so that message is sent through the model, as an app's message from elsewhere would come.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled, after three messages were sent and answered, so that the list scrolls.
    ///
    /// Steps:
    /// - Read the button. Turn the wheel up over the list; settle; read it. Send "More" in the field and settle; read the button and
    ///   whether the list follows and shows the message. Turn the wheel up again; settle; send "Late" through the model and settle;
    ///   read the button's name. Press it; settle; read it.
    ///
    /// Expected:
    /// - None; "Scroll down"; none, the list follows, and "More" is shown; "Scroll down, 2 new messages" (the message and its
    ///   answer); none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollDown_ShowsWhenNotFollowing_WithTheNewMessages()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await StartAsync(model);
        foreach (string text in (string[])["One", "Two", "Three"])
        {
            _ = SendText(app, model, text);
            _ = app.PumpAndSettle();
        }

        Assert.Empty(app.FindAll("scroll-down"));
        app.Pointer.Move(280, 300);
        app.Pointer.Wheel(new Vector2(0, -300));
        _ = app.PumpAndSettle();
        Assert.Equal("Scroll down", Name(app, "scroll-down"));

        _ = SendText(app, model, "More");
        _ = app.PumpAndSettle();
        Assert.Empty(app.FindAll("scroll-down"));
        Assert.NotEmpty(app.FindAll("More"));

        app.Pointer.Wheel(new Vector2(0, -300));
        _ = app.PumpAndSettle();
        model.Draft.Set("Late");
        Assert.NotNull(model.Send());
        _ = app.PumpAndSettle();
        Assert.Equal("Scroll down, 2 new messages", Name(app, "scroll-down"));

        app.Pointer.Click(app.Find("scroll-down"));
        _ = app.PumpAndSettle();
        Assert.Empty(app.FindAll("scroll-down"));
    }

    /// <summary>
    /// Attach puts the sample's picture and its file on the next message: the picture shows in the bubble as a picture, the file as a
    /// chip of its name, which the reader reads as text; the message is read with its two attachments (design §13.1, "添付と絵").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled; the message of the day before carries the picture alone.
    ///
    /// Steps:
    /// - Press "Attach"; settle; count the chips. Type "Packed" in the field and press Enter; settle; read the last message's chips,
    ///   pictures, and name, and the text nodes of the file's name.
    ///
    /// Expected:
    /// - Before the send, one chip of "packing-list.txt" under the field. After it, none there; the message holds one chip and one
    ///   picture "beach.png", it is read "You said: Packed, 2 attachments", and the file's name is a text node of the reader's tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Attach_PutsAPictureAndAFile_OnTheMessage()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await StartAsync(model);
        int pictures = app.FindByRole(SemanticsRole.Image, "beach.png").Count;

        app.Pointer.Click(app.FindByRole(SemanticsRole.Button, "Attach")[0]);
        _ = app.PumpAndSettle();
        Assert.Single(app.FindAll("file"));

        ChatItem answer = SendText(app, model, "Packed");
        _ = app.PumpAndSettle();
        IReadOnlyList<ChatItem> items = model.Items.Get();
        ChatItem message = items[items.Count - 2];
        Assert.Same(answer, items[^1]);
        Assert.Equal("You said: Packed, 2 attachments", message.SpokenName());
        Assert.Single(app.FindAll("file"));
        Assert.Equal(pictures + 1, app.FindByRole(SemanticsRole.Image, "beach.png").Count);
        Assert.NotEmpty(app.FindByRole(SemanticsRole.Text, ChatModel.PackingList));
        Assert.Empty(model.Pending.Get());
    }

    /// <summary>
    /// The picture of a message opens in a dialog titled with its file's name, which Escape, the close button, and a press outside
    /// each close.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled; the message of the day before carries "beach.png".
    ///
    /// Steps:
    /// - Three times: press the picture and settle, read the dialog; then close it by Escape, by the button "Close", or by a press
    ///   at the window's top left, settle, and read the dialog.
    ///
    /// Expected:
    /// - Each time a dialog with the name "beach.png" and then none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PictureDialog_ClosesByEscape_TheButton_AndAPressOutside()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await StartAsync(model);

        for (int way = 0; way < 3; way++)
        {
            app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Image, "beach.png")));
            _ = app.PumpAndSettle();
            Assert.Single(app.FindByRole(SemanticsRole.Dialog, "beach.png"));
            switch (way)
            {
                case 0:
                    _ = app.Keyboard.Press(Key.Escape);
                    break;
                case 1:
                    app.Pointer.Click(Assert.Single(app.FindByRole(SemanticsRole.Button, "Close")));
                    break;
                default:
                    app.Pointer.Click(4, 4);
                    break;
            }

            _ = app.PumpAndSettle();
            Assert.Empty(app.FindByRole(SemanticsRole.Dialog));
        }
    }

    /// <summary>
    /// A screen reader reads each message and answer by who said it and its text, with the number of the attachments, and the
    /// picture by its file's name; a new answer is read once in full when it ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled.
    ///
    /// Steps:
    /// - Read the names of the rows of the day before and of the picture. Send "Hi" and settle; read the announcements after the
    ///   start.
    ///
    /// Expected:
    /// - "You said: Here is the beach from last summer., 1 attachment" and "Assistant said: " with the answer; an image "beach.png";
    ///   after the start, the divider of the new day "January 4, 2027", the message "You said: Hi", and the answer "Assistant said: "
    ///   with its whole text, each read once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reader_GetsWhoSaidWhat_AndTheAttachments()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await StartAsync(model);
        IReadOnlyList<ChatItem> items = model.Items.Get();

        Assert.Equal("You said: Here is the beach from last summer., 1 attachment", items[^2].SpokenName());
        Assert.StartsWith("Assistant said: A beach in the morning", items[^1].SpokenName(), StringComparison.Ordinal);
        Assert.Single(app.FindByRole(SemanticsRole.Image, "beach.png"));
        Assert.NotEmpty(app.FindByRole(SemanticsRole.ListItem, items[^2].SpokenName()));

        int before = app.Announcements.Count;
        ChatItem answer = SendText(app, model, "Hi");
        _ = app.PumpAndSettle();

        string[] read = [.. app.Announcements.Skip(before).Select(static a => a.Message)];
        Assert.Equal([ChatApp.WritingAnnouncement, "January 4, 2027", "You said: Hi", "Assistant said: " + answer.Text.Get()], read);
    }

    /// <summary>
    /// A message and its answer that come while the reader is scrolled up, when the list has not made their rows, are read by the
    /// names <see cref="VirtualOptions.AccessibleItem"/> gives: the message when it comes, and the answer once in full when it ends.
    /// The sample has no other side whose messages come by themselves (a message sent in its field takes the list to its end), so
    /// the test sends through the model, as an app's message from elsewhere would come.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled, after three messages were sent and answered, so that the list scrolls.
    ///
    /// Steps:
    /// - Turn the wheel up over the list until the list does not follow and the last row is not made; settle. Write "Late" in the
    ///   model's draft and send it through the model; settle; read the rows of the message and the answer, and the announcements
    ///   after the send.
    ///
    /// Expected:
    /// - Neither row is made; the announcements are "You said: Late" and "Assistant said: " with the answer's whole text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Reader_GetsAMessageThatComesWhileScrolledUp()
    {
        ChatModel model = new(Today);
        await using HeadlessApp app = await StartAsync(model);
        foreach (string text in (string[])["One", "Two", "Three"])
        {
            _ = SendText(app, model, text);
            _ = app.PumpAndSettle();
        }

        app.Pointer.Move(280, 300);
        for (int i = 0; i < 10; i++)
        {
            app.Pointer.Wheel(new Vector2(0, -300));
            _ = app.PumpAndSettle();
        }

        int before = app.Announcements.Count;
        model.Draft.Set("Late");
        Assert.NotNull(model.Send());
        _ = app.PumpAndSettle();

        IReadOnlyList<ChatItem> items = model.Items.Get();
        Assert.Empty(app.FindAll("Late"));
        string[] read = [.. app.Announcements.Skip(before).Select(static a => a.Message)];
        Assert.Equal(["You said: Late", items[^1].SpokenName()], read);
    }

    /// <summary>
    /// A frame on which only the line moves, while the answer waits for its first letter, allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root with a model whose answers wait a minute for their first letter, settled, after "Hello" was sent.
    ///
    /// Steps:
    /// - Under <c>PerformanceAssert.DoesNotAllocate</c>, 50 runs: pump one frame.
    ///
    /// Expected:
    /// - No run allocates.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frame_WhileOnlyTheLineMoves_AllocatesNothing()
    {
        ChatModel model = new(Today) { FirstLetterDelay = TimeSpan.FromMinutes(1) };
        await using HeadlessApp app = await StartAsync(model);
        _ = SendText(app, model, "Hello");
        app.Pump(Frame);

        _ = PerformanceAssert.DoesNotAllocate(50, _ => app.Pump(Frame));
        Assert.Single(app.FindAll("flair"));
        model.Stop();
        _ = app.PumpAndSettle();
    }

    /// <summary>
    /// The sample looks as decided in each theme: the date dividers, the bubble with its picture, an answer with its actions, and
    /// a new message whose answer waits for its first letter under the moving line, with the stop button in the field's row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root in a window of 560 by 720 with WARP, in the theme, with a model whose answers wait a minute for their
    ///   first letter; high contrast with the Black colors.
    ///
    /// Steps:
    /// - Settle; send "Show me a plan for the trip."; pump 1.5 seconds, half the line's crossing; read the boxes of the answers'
    ///   names and of the dividers in view; compare the picture.
    ///
    /// Expected:
    /// - The top answer's name is under the divider of January 2, all but the bottom tenth of its line box, below its letters; the
    ///   divider stays at the top of the list over the rows below it (design
    ///   §13.1, "日付の区切り"; the list's sticky parent), so the picture shows no name over that answer; the other two names show.
    /// - The picture matches the golden <c>chat-sample-{theme}.png</c>.
    /// </remarks>
    /// <param name="theme">The theme: light, dark, or high-contrast.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("high-contrast")]
    public async Task Sample_MatchesItsGoldens(string theme)
    {
        SystemAppearance appearance = theme switch
        {
            "light" => Light,
            "dark" => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        ChatModel model = new(Today) { FirstLetterDelay = TimeSpan.FromMinutes(1) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => ChatApp.Root(model),
            Options(appearance) with
            {
                Width = 560,
                Height = 720,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = SendText(app, model, "Show me a plan for the trip.");
        app.Pump(TimeSpan.FromSeconds(1.5));

        Rect[] names = [.. app.FindAll("answer-name").Select(n => app.Frames.WindowBox(n.Node)).Where(r => r.Y + r.Height > 0).OrderBy(r => r.Y)];
        Rect pinned = app.FindAll("divider").Select(n => app.Frames.WindowBox(n.Node)).Where(r => r.Y + r.Height > 0).OrderBy(r => r.Y).First();
        Exception? golden = await Record.ExceptionAsync(() => app.MatchesGoldenAsync($"chat-sample-{theme}.png"));

        // Settled before the checks, so that a failing one is not hidden by the app that ends with a frame due.
        model.Stop();
        _ = app.PumpAndSettle();
        Assert.Equal(3, names.Length);
        float covered = pinned.Y + pinned.Height - names[0].Y;
        Assert.True(pinned.Y <= names[0].Y && covered >= 0.9f * names[0].Height, $"{names[0]} is not under {pinned}");
        Assert.All(names[1..], r => Assert.True(r.Y >= pinned.Y + pinned.Height, $"{r} is under {pinned}"));
        Assert.Null(golden);
    }

    private static Color Pixel(HeadlessApp app, int x, int y)
    {
        Color[] pixels = app.Capture(out int width, out _);
        return pixels[(y * width) + x];
    }

    private static async Task<HeadlessApp> StartAsync(ChatModel model)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(() => ChatApp.Root(model), Options(Light) with { Width = 560, Height = 720 });
        _ = app.PumpAndSettle();
        return app;
    }

    // Types a text in the message field and presses Enter; returns the answer that starts.
    private static ChatItem SendText(HeadlessApp app, ChatModel model, string text)
    {
        Assert.True(app.Focus(app.Find("message")));
        _ = app.Keyboard.Type(text);
        _ = app.Keyboard.Press(Key.Enter);
        app.Pump(Frame);
        ChatItem answer = model.Items.Get()[^1];
        Assert.Equal(ChatItemKind.Answer, answer.Kind);
        return answer;
    }

    private static string? Name(HeadlessApp app, string key) => app.AccessibilityOf(app.Find(key)).Name;
}
