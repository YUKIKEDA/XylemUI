using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// What a virtualized list that follows its end has assistive technology read (VirtualOptions.FollowEnd and Growing, design §3.4,
// "下にそろえる一覧"). The list is a box of 200 x 100 whose rows are 40 high; an item is a string, its own key, and its row's text. Each
// test that changes the items runs with a list signal, whose splices the list takes, and with a signal of a whole new list.
public sealed class VirtualReadingTests
{
    private static readonly VirtualOptions Follow = new() { FollowEnd = true };

    /// <summary>
    /// The items that come after the last one that stays are read, each once and in the order of the list; the first items, those put in
    /// over one that stays, and the items of another conversation are not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a", "b", "c" with FollowEnd.
    ///
    /// Steps:
    /// - Read the messages. Put "d" and "e" after the last item; "old" before the first; "mid" between two; "f" in the place of "e";
    ///   then set items none of which was there. After each change, pump and read the new messages.
    ///
    /// Expected:
    /// - None at first; "d" and "e"; none; none; "f"; none. Each message is of the normal priority.
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NewLastItems_AreReadOnce_InOrder(bool splices)
    {
        await using Scene scene = await Scene.StartAsync(Follow, splices, ["a", "b", "c"]);
        string[] first = scene.Read();

        string[] last = scene.Set(["a", "b", "c", "d", "e"]);
        string[] over = scene.Set(["old", "a", "b", "c", "d", "e"]);
        string[] between = scene.Set(["old", "a", "mid", "b", "c", "d", "e"]);
        string[] instead = scene.Set(["old", "a", "mid", "b", "c", "d", "f"]);
        string[] others = scene.Set(["x", "y"]);

        Assert.Empty(first);
        Assert.Equal(["d", "e"], last);
        Assert.Empty(over);
        Assert.Empty(between);
        Assert.Equal(["f"], instead);
        Assert.Empty(others);
        Assert.All(scene.App.Announcements, static a => Assert.Equal(AnnouncePriority.Normal, a.Priority));
    }

    /// <summary>
    /// Items that come in two changes before a frame are read in the order of the list, and one that went again is not read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" with FollowEnd.
    ///
    /// Steps:
    /// - With no frame between them, put "b" and "gone" after the last item, and then "c" in the place of "gone"; pump.
    ///
    /// Expected:
    /// - "b", then "c".
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangesBeforeAFrame_AreReadTogether(bool splices)
    {
        await using Scene scene = await Scene.StartAsync(Follow, splices, ["a"]);

        scene.Put(["a", "b", "gone"]);
        string[] read = scene.Set(["a", "b", "c"]);

        Assert.Equal(["b", "c"], read);
    }

    /// <summary>
    /// While the list is stopped, an item that comes out of the rows made is read by the name <see cref="VirtualOptions.AccessibleItem"/>
    /// gives, and not at all without that function; the rows a scroll makes again are not read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 40 items with FollowEnd and a cache extent of 0, scrolled to its first item.
    ///
    /// Steps:
    /// - Put "new" after the last item and pump; go to the end, to the start, and to the end again.
    ///
    /// Expected:
    /// - With the function, "item new"; without it, nothing. The scrolls add no message.
    /// </remarks>
    /// <param name="named">Whether the list has the function.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnItemWithNoRow_IsReadByItsAccessibleItem(bool named)
    {
        string[] items = [.. Enumerable.Range(0, 40).Select(static i => $"{i}")];
        Scene? scene = null;
        VirtualOptions options = Follow with
        {
            CacheExtent = 0,
            AccessibleItem = named ? index => new AccessibilityInfo { Name = $"item {scene!.Items[index]}" } : null,
        };
        await using Scene made = scene = await Scene.StartAsync(options, splices: true, items);
        scene.List.ScrollToIndex(0, ScrollAlign.Top);
        _ = scene.App.PumpAndSettle();

        string[] read = scene.Set([.. items, "new"]);
        bool following = scene.List.IsFollowing.Get();
        for (int i = 0; i < 2; i++)
        {
            scene.List.ScrollToEnd();
            _ = scene.App.PumpAndSettle();
            scene.List.ScrollToIndex(0, ScrollAlign.Top);
            _ = scene.App.PumpAndSettle();
        }

        Assert.False(following);
        Assert.Equal(named ? ["item new"] : [], read);
        Assert.Empty(scene.Read());
    }

    /// <summary>
    /// A row is read by the name its accessibility information gives, whether assistive technology's tree is made or not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" with FollowEnd, whose rows give the name "says" and their item.
    ///
    /// Steps:
    /// - Read the accessibility tree first, or not; put "b" after the last item and pump.
    ///
    /// Expected:
    /// - "says b".
    /// </remarks>
    /// <param name="tree">Whether the tree is made before the item comes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARowsOwnName_IsRead(bool tree)
    {
        await using Scene scene = await Scene.StartAsync(Follow, splices: true, ["a"], static item => new AccessibilityInfo
        {
            Name = $"says {item}",
        });
        if (tree)
        {
            _ = scene.App.FindByRole(SemanticsRole.List);
        }

        Assert.Equal(["says b"], scene.Set(["a", "b"]));
    }

    /// <summary>
    /// A list without FollowEnd reads nothing, also with BottomAligned.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a", with BottomAligned or with no option.
    ///
    /// Steps:
    /// - Put "b" after the last item and pump.
    ///
    /// Expected:
    /// - No message.
    /// </remarks>
    /// <param name="bottom">Whether the list has BottomAligned.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithoutFollowEnd_NothingIsRead(bool bottom)
    {
        await using Scene scene = await Scene.StartAsync(new VirtualOptions { BottomAligned = bottom }, splices: true, ["a"]);

        Assert.Empty(scene.Set(["a", "b"]));
    }

    /// <summary>
    /// An item that is still being written is read once, with its whole text, when the app says it is written; the items after it are
    /// read when they come; and an item that goes before is forgotten.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" with FollowEnd, whose Growing reads a signal of each item; the text of a row is a signal too.
    ///
    /// Steps:
    /// - Put "answer" and "left", both growing, after the last item, and lengthen the text of "answer" twice, a frame each. Put "note", which does not grow, after
    ///   them. End "answer" in the change that gives it its last text. Take "left" out, and end it. Pump after each.
    ///
    /// Expected:
    /// - Nothing while the text grows; "note"; "answer" with its last text; nothing more.
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGrowingItem_IsReadOnce_WhenItIsWritten(bool splices)
    {
        Scene? scene = null;
        VirtualOptions options = Follow with { Growing = index => scene!.IsGrowing(scene.Items[index]).Get() };
        await using Scene made = scene = await Scene.StartAsync(options, splices, ["a"]);
        scene.IsGrowing("answer").Set(true);
        scene.IsGrowing("left").Set(true);

        List<string> growing = [.. scene.Set(["a", "answer", "left"])];
        foreach (string text in (string[])["The", "The answer"])
        {
            scene.TextOf("answer").Set(text);
            _ = scene.App.PumpAndSettle();
            growing.AddRange(scene.Read());
        }

        string[] after = scene.Set(["a", "answer", "left", "note"]);
        ReactiveRuntime.Batch(() =>
        {
            scene.TextOf("answer").Set("The answer is 42.");
            scene.IsGrowing("answer").Set(false);
        });
        _ = scene.App.PumpAndSettle();
        string[] written = scene.Read();
        string[] gone = scene.Set(["a", "answer", "note"]);
        scene.IsGrowing("left").Set(false);
        _ = scene.App.PumpAndSettle();

        Assert.Empty(growing);
        Assert.Equal(["note"], after);
        Assert.Equal(["The answer is 42."], written);
        Assert.Empty(gone);
        Assert.Empty(scene.Read());
    }

    /// <summary>
    /// An item that is written after it came, but has no mark of it, is read once, with the text it came with.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" with FollowEnd, and with a Growing that is false for every item or with none; the text of a row is a signal.
    ///
    /// Steps:
    /// - Put "answer" after the last item, its text "The". Lengthen the text twice, a frame each.
    ///
    /// Expected:
    /// - "The" when it comes; nothing while the text grows.
    /// </remarks>
    /// <param name="marks">Whether the list has a Growing.</param>
    /// <param name="splices">Whether the items are a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AnItemWithoutTheMark_IsReadOnce_AsItCame(bool marks, bool splices)
    {
        VirtualOptions options = marks ? Follow with { Growing = static _ => false } : Follow;
        await using Scene scene = await Scene.StartAsync(options, splices, ["a"]);
        scene.TextOf("answer").Set("The");

        string[] came = scene.Set(["a", "answer"]);
        foreach (string text in (string[])["The answer", "The answer is 42."])
        {
            scene.TextOf("answer").Set(text);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal(["The"], came);
        Assert.Empty(scene.Read());
    }

    /// <summary>
    /// Growing finds the items by their indices now, also when the change that ends one moves it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" with FollowEnd, whose Growing looks the item up in the app's items by its index.
    ///
    /// Steps:
    /// - Put "answer", growing, after "a" and pump. In one change, end it and take "a" out.
    ///
    /// Expected:
    /// - Each index Growing is asked for is one of the app's items, and "answer" is read once.
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGrowingItem_ThatMovesAsItEnds_IsRead(bool splices)
    {
        Scene? scene = null;
        List<int> outside = [];
        VirtualOptions options = Follow with
        {
            Growing = index =>
            {
                if (index >= scene!.Items.Length)
                {
                    outside.Add(index);
                    return true;
                }

                return scene.IsGrowing(scene.Items[index]).Get();
            },
        };
        await using Scene made = scene = await Scene.StartAsync(options, splices, ["a"]);
        scene.IsGrowing("answer").Set(true);
        string[] growing = scene.Set(["a", "answer"]);

        ReactiveRuntime.Batch(() =>
        {
            scene.IsGrowing("answer").Set(false);
            scene.Put(["answer"]);
        });
        _ = scene.App.PumpAndSettle();

        Assert.Empty(growing);
        Assert.Equal(["answer"], scene.Read());
        Assert.Empty(outside);
    }

    /// <summary>
    /// A list made again with the same state reads none of its first items, and still reads the one that was being written, when it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" with FollowEnd, under a condition; "answer" came and is growing.
    ///
    /// Steps:
    /// - Take the list away, put "away" after the last item, and make the list again with the same state; pump. End "answer"; pump.
    ///
    /// Expected:
    /// - Nothing when the list is made; then "answer".
    /// </remarks>
    /// <param name="splices">Whether the items are a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MadeAgain_ReadsOnlyWhatWasBeingWritten(bool splices)
    {
        Scene? scene = null;
        VirtualOptions options = Follow with { Growing = index => scene!.IsGrowing(scene.Items[index]).Get() };
        await using Scene made = scene = await Scene.StartAsync(options, splices, ["a"]);
        scene.IsGrowing("answer").Set(true);
        _ = scene.Set(["a", "answer"]);

        scene.Shown.Set(false);
        _ = scene.App.PumpAndSettle();
        _ = scene.Set(["a", "answer", "away"]);
        scene.Shown.Set(true);
        _ = scene.App.PumpAndSettle();
        string[] first = scene.Read();
        scene.IsGrowing("answer").Set(false);
        _ = scene.App.PumpAndSettle();

        Assert.Empty(first);
        Assert.Equal(["answer"], scene.Read());
    }

    /// <summary>
    /// The rows of a list that follows its end are no live regions, also under the role Log, whose own setting is polite; a row that
    /// gives its own setting keeps it, and the rows of a list without FollowEnd take the role's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" and "b" of the role Log, with or without FollowEnd; the row of "b" gives Assertive.
    ///
    /// Steps:
    /// - Read the live settings of the two rows.
    ///
    /// Expected:
    /// - With FollowEnd, Off and Assertive; without, Polite and Assertive.
    /// </remarks>
    /// <param name="follow">Whether the list has FollowEnd.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rows_AreNoLiveRegions(bool follow)
    {
        await using Scene scene = await Scene.StartAsync(
            new VirtualOptions { FollowEnd = follow },
            splices: true,
            ["a", "b"],
            static item => new AccessibilityInfo { Live = item == "b" ? SemanticsLive.Assertive : SemanticsLive.Inherit },
            SemanticsRole.Log
        );

        IReadOnlyList<Element> rows = scene.App.FindByRole(SemanticsRole.ListItem);

        Assert.Equal(
            [follow ? SemanticsLive.Off : SemanticsLive.Polite, SemanticsLive.Assertive],
            rows.Select(row => scene.App.AccessibilityOf(row).Live)
        );
    }

    /// <summary>
    /// With nobody listening, no name is asked for and nothing waits: an item that came then is not read when somebody listens later.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 40 items with FollowEnd, scrolled to its first item, with AccessibleItem; the window tells that nothing listens.
    ///
    /// Steps:
    /// - Put "b" after the last item and pump; let the window be listened to; put "c" after it and pump.
    ///
    /// Expected:
    /// - No name is asked for "b"; "c" is read.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithNobodyListening_NoNameIsMade()
    {
        string[] items = [.. Enumerable.Range(0, 40).Select(static i => $"{i}")];
        int asked = 0;
        Scene? scene = null;
        VirtualOptions options = Follow with
        {
            CacheExtent = 0,
            AccessibleItem = index =>
            {
                asked++;
                return new AccessibilityInfo { Name = scene!.Items[index] };
            },
        };
        await using Scene made = scene = await Scene.StartAsync(options, splices: true, items);
        scene.List.ScrollToIndex(0, ScrollAlign.Top);
        _ = scene.App.PumpAndSettle();
        scene.App.Windows[0].HearsAnnouncements = false;

        string[] unheard = scene.Set([.. items, "b"]);
        int before = asked;
        scene.App.Windows[0].HearsAnnouncements = true;
        string[] heard = scene.Set([.. items, "b", "c"]);

        Assert.Empty(unheard);
        Assert.Equal(0, before);
        Assert.Equal(["c"], heard);
    }

    /// <summary>
    /// The items that come while the window is hidden or minimized are not read, neither then nor when it is back; the ones that come
    /// after that are (the owner's decision, Issue #1864).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" with FollowEnd.
    ///
    /// Steps:
    /// - Hide or minimize the window; put 30 items after the last one, one at a time; show the window and pump. Put one more and pump.
    ///
    /// Expected:
    /// - No message until the last item, which is the only one read.
    /// </remarks>
    /// <param name="minimized">Whether the window is minimized, not hidden.</param>
    /// <param name="splices">Whether the items are a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ItemsThatComeWhileTheWindowIsAway_AreNotRead(bool minimized, bool splices)
    {
        await using Scene scene = await Scene.StartAsync(Follow, splices, ["a"]);
        scene.Away(minimized, true);
        for (int i = 0; i < 30; i++)
        {
            _ = scene.Set([.. scene.Items, $"{i}"]);
        }

        string[] away = scene.Read();
        scene.Away(minimized, false);
        _ = scene.App.PumpAndSettle();
        string[] back = scene.Read();

        Assert.Empty(away);
        Assert.Empty(back);
        Assert.Equal(["new"], scene.Set([.. scene.Items, "new"]));
        _ = Assert.Single(scene.App.Announcements);
    }

    /// <summary>
    /// An item that is being written when the window goes away is read if it ends once the window is back, and not if it ends before;
    /// one that came while the window was away is not read, also when it ends after.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of "a" with FollowEnd and Growing; "ends away" and "ends back" came and are growing.
    ///
    /// Steps:
    /// - Hide or minimize the window; end "ends away"; put "came away", growing, after the last item. Show the window and pump; end
    ///   the other two, and pump.
    ///
    /// Expected:
    /// - Nothing when the window is back; then "ends back" alone.
    /// </remarks>
    /// <param name="minimized">Whether the window is minimized, not hidden.</param>
    /// <param name="splices">Whether the items are a list signal.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AGrowingItem_WhileTheWindowIsAway_IsReadIfItEndsAfter(bool minimized, bool splices)
    {
        Scene? scene = null;
        VirtualOptions options = Follow with { Growing = index => scene!.IsGrowing(scene.Items[index]).Get() };
        await using Scene made = scene = await Scene.StartAsync(options, splices, ["a"]);
        scene.IsGrowing("ends away").Set(true);
        scene.IsGrowing("ends back").Set(true);
        scene.IsGrowing("came away").Set(true);
        string[] before = scene.Set(["a", "ends away", "ends back"]);

        scene.Away(minimized, true);
        scene.IsGrowing("ends away").Set(false);
        string[] away = scene.Set(["a", "ends away", "ends back", "came away"]);
        scene.Away(minimized, false);
        _ = scene.App.PumpAndSettle();
        string[] back = scene.Read();
        scene.IsGrowing("ends back").Set(false);
        scene.IsGrowing("came away").Set(false);
        _ = scene.App.PumpAndSettle();

        Assert.Empty(before);
        Assert.Empty(away);
        Assert.Empty(back);
        Assert.Equal(["ends back"], scene.Read());
    }

    // A headless app with the list, under a condition so that a test can take it away and make it again with the same state.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Signal<string>> _texts = [];
        private readonly Dictionary<string, Signal<bool>> _growing = [];
        private readonly ListSignal<string, string>? _splices;
        private readonly Signal<IReadOnlyList<string>>? _whole;
        private int _read;

        private Scene(bool splices, string[] items)
        {
            Items = items;
            if (splices)
            {
                _splices = Signal.CreateList<string, string>(items, static i => i);
            }
            else
            {
                _whole = Signal.Create<IReadOnlyList<string>>(items);
            }
        }

        public HeadlessApp App { get; private set; } = null!;

        public string[] Items { get; private set; }

        public VirtualListState List { get; } = new();

        public Signal<bool> Shown { get; } = Signal.Create(true);

        public static async Task<Scene> StartAsync(
            VirtualOptions options,
            bool splices,
            string[] items,
            Func<string, AccessibilityInfo>? info = null,
            SemanticsRole? role = null
        )
        {
            var scene = new Scene(splices, items);
            scene.App = await HeadlessApp.StartAsync(
                () => Column(Show(scene.Shown, () => scene.Make(options, info, role))),
                new HeadlessOptions { Width = 300, Height = 200 }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public Signal<string> TextOf(string item)
        {
            if (!_texts.TryGetValue(item, out Signal<string>? text))
            {
                _texts[item] = text = Signal.Create(item);
            }

            return text;
        }

        public Signal<bool> IsGrowing(string item)
        {
            if (!_growing.TryGetValue(item, out Signal<bool>? growing))
            {
                _growing[item] = growing = Signal.Create(false);
            }

            return growing;
        }

        // Hides or minimizes the window, or brings it back.
        public void Away(bool minimized, bool away)
        {
            if (minimized)
            {
                App.Windows[0].Handle!.SetState(away ? WindowState.Minimized : WindowState.Normal);
            }
            else
            {
                App.SetVisible(!away);
            }
        }

        // The messages since the last call.
        public string[] Read()
        {
            string[] read = [.. App.Announcements.Skip(_read).Select(static a => a.Message)];
            _read = App.Announcements.Count;
            return read;
        }

        // Sets the items, for a list signal as the splices of one batch that make its items these.
        public void Put(string[] items)
        {
            Items = items;
            if (_splices is not null)
            {
                _splices.Set(items);
            }
            else
            {
                _whole!.Set(items);
            }
        }

        // Sets the items, runs the frames they ask for, and returns the messages of them.
        public string[] Set(string[] items)
        {
            Put(items);
            _ = App.PumpAndSettle();
            return Read();
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        private Element Make(VirtualOptions options, Func<string, AccessibilityInfo>? info, SemanticsRole? role)
        {
            Element box = Box().Overflow(Overflow.Visible, Overflow.Scroll).Width(200).Height(100);
            if (role is { } given)
            {
                box = box.Accessible(new AccessibilityInfo { Role = given });
            }

            return _splices is not null ? box.VirtualFor(_splices, Row, List, options) : box.VirtualFor(_whole!, static i => i, Row, List, options);

            Element Row(IReadOnlySignal<string> item)
            {
                string key = item.Get();
                Element row = Box(Elements.Text(TextOf(key).Get)).Height(40);
                return info is null ? row : row.Accessible(info(key));
            }
        }
    }
}
