using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The updates Win32Accessibility makes for AccessKit, read back from the native objects with no window: each is given to
/// <see cref="AccessibilityConsumer"/>, which throws where AccessKit ends the process.
/// </summary>
public sealed partial class SentUpdateTests
{
    /// <summary>
    /// The whole tree of a window with three text fields, and each update after it, gives AccessKit every child it names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of three text fields, the second of many lines and the third a password's, shown by a signal.
    ///
    /// Steps:
    /// - Make the native update of the whole tree; add lines to the second field, then enough for groups of runs, and one more line; show
    ///   the password and take the lines away; take the fields away and bring them back; after each, make the native update of the changes, and again of the whole tree.
    ///
    /// Expected:
    /// - The consumer takes every update; the whole tree has 5 GenericContainer nodes (each field's runs, the window's content, the
    ///   messages) and 4 TextRun nodes at first, the second field holding two lines, and each of the 3 fields has the direction left
    ///   to right.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EveryUpdateOfTextFields_NamesOnlyNodesSent()
    {
        Signal<string> lines = Signal.Create("a\nb");
        Signal<bool> revealed = Signal.Create(false);
        Signal<bool> shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Show(shown, () =>
                    Column(
                        TextField(Signal.Create("one")).Width(100),
                        TextField(lines, new TextFieldOptions { Multiline = true, MaxLines = 3 }).Width(100),
                        TextField(Signal.Create("pw!"), new TextFieldOptions { Password = true, Revealed = revealed }).Width(100)
                    )
                )
            )
        );
        _ = app.PumpAndSettle();
        using var sent = new Sent(app);
        string whole = sent.Last;

        Action[] changes =
        [
            () => lines.Set("a\nb\nc\nd"),
            () => lines.Set(string.Join('\n', Enumerable.Range(0, 250))),
            () => lines.Set(string.Join('\n', Enumerable.Range(-1, 251))),
            () =>
            {
                revealed.Set(true);
                lines.Set("a");
            },
            () => shown.Set(false),
            () => shown.Set(true),
        ];
        foreach (Action change in changes)
        {
            int before = sent.Updates;
            change();
            _ = app.PumpAndSettle();
            Assert.True(sent.Updates > before, "The change sent no update.");
            sent.TakeWhole();
        }

        // The container of each field's runs, the node that holds the window's own content, and the one that holds the messages.
        Assert.Equal(3 + 1 + 1, whole.Split("role: GenericContainer").Length - 1);
        Assert.Equal(4, whole.Split("role: TextRun").Length - 1);

        // Without a direction, AccessKit gives no boxes for the runs' characters (Issue #2002); the runs take their field's.
        Assert.Equal(3, whole.Split("text_direction: LeftToRight").Length - 1);
    }

    /// <summary>
    /// Each message an app has read out reaches AccessKit in an update of its own, as a new live node under the node that holds the
    /// messages, polite or assertive by its priority, and leaves the tree after a while (row AX5, design §4.4.1, "命令で読ませる口").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a text, whose tree AccessKit has.
    ///
    /// Steps:
    /// - Announce "Saved" twice and "Failed" as important; change the text; wait until the messages have gone.
    ///
    /// Expected:
    /// - Three updates, and the consumer takes each: they name one, two, and three Label nodes, of which the last alone is new, with
    ///   the words announced; the first two are polite and the third is assertive.
    /// - The update of the text's change names no message; the last update has the holder alone, with no child.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Announcements_AreSentOneByOne_AndLeaveTheTree()
    {
        Signal<string> text = Signal.Create("text");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Elements.Text(() => text.Get()));
        _ = app.PumpAndSettle();
        using var sent = new Sent(app);
        int before = sent.Updates;

        sent.Announce("Saved", AnnouncePriority.Normal);
        sent.Announce("Saved", AnnouncePriority.Normal);
        sent.Announce("Failed", AnnouncePriority.Important);
        string[] told = [.. sent.All.Skip(before)];
        text.Set("changed");
        app.Pump(TimeSpan.FromMilliseconds(100));
        string changed = sent.Last;
        app.Pump(Win32Accessibility.MessageStays);
        string last = sent.Last;

        Assert.Equal(3, told.Length);
        Assert.Equal([1, 2, 3], told.Select(static update => update.Split("role: Label").Length - 1));
        Assert.Equal([1, 2, 2], told.Select(static update => update.Split("value: \"Saved\"").Length - 1));
        Assert.Equal([0, 0, 1], told.Select(static update => update.Split("value: \"Failed\"").Length - 1));
        Assert.Equal([1, 2, 2], told.Select(static update => update.Split("live: Polite").Length - 1));
        Assert.Equal([0, 0, 1], told.Select(static update => update.Split("live: Assertive").Length - 1));
        Assert.Contains("value: \"changed\"", changed, StringComparison.Ordinal);
        Assert.DoesNotContain("live: ", changed, StringComparison.Ordinal);
        Assert.Contains("role: GenericContainer", last, StringComparison.Ordinal);
        Assert.DoesNotContain("role: Label", last, StringComparison.Ordinal);
        Assert.DoesNotContain("children: ", last, StringComparison.Ordinal);
    }

    /// <summary>
    /// A message announced while no assistive technology has asked the window for its tree makes no update and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose tree nothing has asked for.
    ///
    /// Steps:
    /// - Announce "Saved" 100 times.
    ///
    /// Expected:
    /// - No update, no accessibility tree, and 0 bytes allocated.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnAnnouncementNobodyListensTo_DoesNothing()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(static () => Elements.Text("text"));
        int updates = 0;
        using var maker = new Win32Accessibility(app.Tree.MainWindow, _ => updates++);
        maker.Announce("Saved", AnnouncePriority.Normal);

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            maker.Announce("Saved", AnnouncePriority.Normal);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(0, updates);
        Assert.False(app.Tree.MainWindow.HasAccessibilityTree);
    }

    /// <summary>
    /// What AccessKit is given for a password that is shown does not tell the width of its characters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a password field 100 px wide that shows its text, focused, over a text.
    ///
    /// Steps:
    /// - Type "i" 60 times in one and "W" 60 times in the other, which is longer than the field; settle after each.
    ///
    /// Expected:
    /// - Every native update is the same in both, values, transforms, bounds, and scroll positions included.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AShownPassword_IsSentTheSameWhateverItsCharactersWidth()
    {
        List<string> narrow = await TypePassword("i");
        List<string> wide = await TypePassword("W");

        Assert.True(narrow.Count > 60, $"Only {narrow.Count} updates were sent.");
        Assert.Equal(narrow, wide);
    }

    /// <summary>
    /// The value an app gives a password field is given to AccessKit masked, whatever the field holds: beside the field's runs, which
    /// are bullets already, AccessKit gives a value as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a password field holding "pw", an empty one, and one that shows its text "pw", to each of which the app gives the
    ///   value "hunter2", and a password field holding "pw" with the value "●●●".
    ///
    /// Steps:
    /// - Read the update of the whole tree.
    ///
    /// Expected:
    /// - "hunter2" and "pw" are nowhere in it. "•••••••" (seven U+2022) is the value of three nodes, and "●●●" of one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task APasswordFieldsValue_IsSentMasked()
    {
        var password = new TextFieldOptions { Password = true };
        TextFieldOptions shown = password with { Revealed = Signal.Create(true) };
        var value = new AccessibilityInfo { Name = "Secret", Value = "hunter2" };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                TextField(Signal.Create("pw"), password).Accessible(value),
                TextField(Signal.Create(string.Empty), password).Accessible(value),
                TextField(Signal.Create("pw"), shown).Accessible(value),
                TextField(Signal.Create("pw"), password).Accessible(value with { Value = "●●●" })
            )
        );
        _ = app.PumpAndSettle();
        using var sent = new Sent(app);

        Assert.DoesNotContain("hunter2", sent.Last, StringComparison.Ordinal);
        Assert.DoesNotContain("\"pw\"", sent.Last, StringComparison.Ordinal);
        Assert.Equal(3, sent.Last.Split("value: \"•••••••\"").Length - 1);
        Assert.Equal(1, sent.Last.Split("value: \"●●●\"").Length - 1);
    }

    private static async Task<List<string>> TypePassword(string character)
    {
        Element field = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                field = TextField(Signal.Create(string.Empty), new TextFieldOptions { Password = true, Revealed = Signal.Create(true) }).Width(100),
                Elements.Text("below")
            )
        );
        _ = app.PumpAndSettle();
        using var sent = new Sent(app);
        Assert.True(app.Focus(field));
        for (int i = 0; i < 60; i++)
        {
            app.Keyboard.Type(character);
            _ = app.PumpAndSettle();
        }

        sent.TakeWhole();
        return sent.All;
    }

    // Makes the native updates of an app's accessibility tree, and gives each to a consumer as AccessKit reads it.
    private sealed partial class Sent : IDisposable
    {
        private readonly Win32Accessibility _maker;
        private readonly AccessibilityConsumer _consumer;

        public Sent(HeadlessApp app)
        {
            _consumer = new AccessibilityConsumer(app.Tree.MainWindow.Accessibility);
            _maker = new Win32Accessibility(app.Tree.MainWindow, Take);
            _maker.StartIfAsked();
        }

        public List<string> All { get; } = [];

        public string Last => All[^1];

        public int Updates => All.Count;

        public void TakeWhole() => Take(_maker.MakeWholeUpdate());

        public bool HearsAnnouncements => _maker.HearsAnnouncements;

        public void Announce(string message, AnnouncePriority priority) => _maker.Announce(message, priority);

        public void Dispose() => _maker.Dispose();

        [LibraryImport("accesskit", EntryPoint = "accesskit_tree_update_debug")]
        private static partial nint Debug(nint update);

        [LibraryImport("accesskit", EntryPoint = "accesskit_string_free")]
        private static partial void FreeString(nint text);

        [LibraryImport("accesskit", EntryPoint = "accesskit_tree_update_free")]
        private static partial void FreeUpdate(nint update);

        // A node in the update's text: its id, then its properties up to the next node or the end of the nodes.
        [GeneratedRegex(@"\(#(\d+), Node \{(.*?)\}\)(?=, \(#\d+, Node|\], tree)", RegexOptions.Singleline)]
        private static partial Regex Nodes();

        [GeneratedRegex(@" children: \[([^\]]*)\]")]
        private static partial Regex Children();

        [GeneratedRegex(@", focus: #(\d+) \}$")]
        private static partial Regex Focus();

        private static ulong Id(string text) => ulong.Parse(text.AsSpan().Trim().TrimStart('#'), CultureInfo.InvariantCulture);

        private void Take(nint update)
        {
            nint text = Debug(update);
            string read = Marshal.PtrToStringUTF8(text)!;
            FreeString(text);
            FreeUpdate(update);
            All.Add(read);

            MatchCollection nodes = Nodes().Matches(read);
            Assert.Equal(read.Split(", Node {").Length - 1, nodes.Count);
            Match focus = Focus().Match(read);
            Assert.True(focus.Success, read);
            _consumer.Take(
                nodes.Select(node =>
                    (
                        Id(node.Groups[1].Value),
                        Children().Match(node.Groups[2].Value) is { Success: true } children
                            ? children.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Id).ToArray()
                            : []
                    )
                ),
                Id(focus.Groups[1].Value)
            );
        }
    }
}
