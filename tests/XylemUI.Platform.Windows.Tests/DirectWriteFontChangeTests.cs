using System.Collections.Concurrent;
using XylemUI.Text;

namespace XylemUI.Platform.Windows.Tests;

// How DirectWriteFontProvider follows a change of the OS's fonts (design §4.5, "OS のフォントの変化"). The tests install no font:
// the provider waits on an event the test gives instead of the system collection's, and the test sets it, so the same path runs
// with the user's fonts as they are.
[Collection(UiThreadGroup.Name)]
public sealed class DirectWriteFontChangeTests(UiThreadFixture ui)
{
    private static readonly TextLanguage English = TextLanguage.FromTag("en");

    /// <summary>
    /// The event the provider waits on reaches the UI thread as one post, which raises <see cref="IFontProvider.FontsChanged"/>
    /// once and waits again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider made with a context that keeps what is posted to it, waiting on the test's events (a new one for each wait).
    ///
    /// Steps:
    /// - Set the first event, run what was posted; set the second event, run what was posted.
    ///
    /// Expected:
    /// - Each set gives one post, and each post raises FontsChanged once: 2 in all. Nothing was raised before a post ran.
    /// </remarks>
    [Fact]
    public void ExpiredEvent_RaisesFontsChangedOnceOnThePostedWork() =>
        ui.Invoke(() =>
        {
            var events = new Queue<ManualResetEvent>([new ManualResetEvent(false), new ManualResetEvent(false), new ManualResetEvent(false)]);
            var made = new List<ManualResetEvent>();
            var context = new KeptContext();
            using var provider = new DirectWriteFontProvider(context, () =>
            {
                ManualResetEvent next = events.Dequeue();
                made.Add(next);
                return next;
            });
            int changes = 0;
            provider.FontsChanged += () => changes++;

            made[0].Set();
            context.RunNext();
            Assert.Equal(1, changes);

            made[1].Set();
            context.RunNext();
            Assert.Equal(2, changes);
            Assert.Equal(3, made.Count);
        });

    /// <summary>
    /// The fonts opened before the change are retired: one a resolve chooses again comes back as the same font, and the others
    /// stay open until Core closes them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider waiting on the test's event. "A" resolved in Segoe UI and 漢 in Japanese (Yu Gothic UI), so that two fonts are
    ///   open.
    ///
    /// Steps:
    /// - Set the event and run the post. Resolve "A" in Segoe UI again. Close the retired fonts.
    ///
    /// Expected:
    /// - After the change both fonts are retired and open. "A" resolves to the same Segoe UI font, which leaves the retired set;
    ///   the Japanese font alone stays retired. Closing disposes it and empties the set; the Segoe UI font stays open.
    /// </remarks>
    [Fact]
    public void Change_RetiresTheOpenFonts_AndGivesBackOneChosenAgain() =>
        ui.Invoke(() =>
        {
            SkipWithout("Yu Gothic UI");
            var context = new KeptContext();
            var expired = new ManualResetEvent(false);
            bool first = true;
            using var provider = new DirectWriteFontProvider(context, () =>
            {
                if (!first)
                {
                    return new ManualResetEvent(false);
                }

                first = false;
                return expired;
            });
            var latin = FontRequest.Default with { Family = "Segoe UI" };
            Font segoe = provider.ResolveFont("A", 0, English, latin).Font!;
            Font yuGothic = provider.ResolveFont("漢", 0, TextLanguage.FromTag("ja"), FontRequest.Default with { Family = "Yu Gothic UI" }).Font!;
            var retiring = (IRetiringFontProvider)provider;

            expired.Set();
            context.RunNext();
            Assert.Equal(new[] { segoe, yuGothic }, retiring.Retired.OrderBy(font => font.Id));
            Assert.False(segoe.IsDisposed || yuGothic.IsDisposed);

            Assert.Same(segoe, provider.ResolveFont("A", 0, English, latin).Font);
            Assert.Equal(new[] { yuGothic }, retiring.Retired);

            retiring.CloseRetired();
            Assert.Empty(retiring.Retired);
            Assert.True(yuGothic.IsEmpty);
            Assert.False(segoe.IsEmpty || segoe.IsDisposed);
        });

    /// <summary>
    /// The emoji font the provider remembers is retired with the others: the next emoji takes it back from the retired fonts, and
    /// closing them leaves it open (design §4.5, "退いたフォント"; PR #1827's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider waiting on the test's event. 😀 resolved with the default request, so that the provider remembers Segoe UI
    ///   Emoji.
    ///
    /// Steps:
    /// - Set the event and run the post. Resolve 😀 again. Close the retired fonts.
    ///
    /// Expected:
    /// - After the change the emoji font is retired and open. 😀 resolves to the same font, which leaves the retired set. Closing
    ///   the retired fonts leaves it open. A provider that gave its remembered font without asking again would give a font that is
    ///   still retired and that closing disposes.
    /// </remarks>
    [Fact]
    public void Change_RetiresTheRememberedEmojiFont_AndTheNextEmojiTakesItBack() =>
        ui.Invoke(() =>
        {
            SkipWithout("Segoe UI Emoji");
            var context = new KeptContext();
            var expired = new ManualResetEvent(false);
            bool first = true;
            using var provider = new DirectWriteFontProvider(context, () =>
            {
                if (!first)
                {
                    return new ManualResetEvent(false);
                }

                first = false;
                return expired;
            });
            const string Grinning = "\U0001F600";
            Font emoji = provider.ResolveFont(Grinning, 0, English, FontRequest.Default).Font!;
            Assert.Equal("Segoe UI Emoji", emoji.FamilyName);
            var retiring = (IRetiringFontProvider)provider;

            expired.Set();
            context.RunNext();
            Assert.Contains(emoji, retiring.Retired);
            Assert.False(emoji.IsDisposed);

            Assert.Same(emoji, provider.ResolveFont(Grinning, 0, English, FontRequest.Default).Font);
            Assert.DoesNotContain(emoji, retiring.Retired);

            retiring.CloseRetired();
            Assert.False(emoji.IsDisposed);
        });

    /// <summary>
    /// A provider disposed after its event was set, before the post ran, does nothing when it runs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider waiting on the test's event.
    ///
    /// Steps:
    /// - Set the event, wait for the post, dispose the provider, then run the post.
    ///
    /// Expected:
    /// - The post runs without an exception and raises nothing.
    /// </remarks>
    [Fact]
    public void PostAfterDispose_DoesNothing() =>
        ui.Invoke(() =>
        {
            var context = new KeptContext();
            var expired = new ManualResetEvent(false);
            var provider = new DirectWriteFontProvider(context, () => expired);
            int changes = 0;
            provider.FontsChanged += () => changes++;

            expired.Set();
            Action post = context.Take();
            provider.Dispose();
            post();
            Assert.Equal(0, changes);
        });

    /// <summary>
    /// The provider an app's host makes waits on the system collection's own expiration event: making it and disposing it with
    /// nothing changed raises nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider made with a context and no event of the test's.
    ///
    /// Steps:
    /// - Resolve "A"; dispose the provider.
    ///
    /// Expected:
    /// - Nothing was posted.
    /// </remarks>
    [Fact]
    public void SystemEvent_PostsNothingWhileTheFontsStayTheSame() =>
        ui.Invoke(() =>
        {
            var context = new KeptContext();
            using (var provider = new DirectWriteFontProvider(context))
            {
                _ = provider.ResolveFont("A", 0, English, FontRequest.Default);
            }

            Assert.Equal(0, context.Count);
        });

    private static void SkipWithout(string family)
    {
        using var provider = new DirectWriteFontProvider();
        if (!provider.FontFamilies(English).Any(name => name.Name == family))
        {
            Assert.Skip($"The OS has no {family}.");
        }
    }

    // Keeps what is posted to it, from the thread pool's wait thread, for the test to run on the UI thread.
    /// <summary>
    /// When the system collection cannot be taken again, the provider keeps what it had, raises nothing, does not wait on the
    /// expired event again, and tries again on a timer that waits twice as long each time; a try that succeeds raises the change
    /// and waits on the new event.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider waiting on the test's events (a new one for each wait), with a clock that keeps its timers, whose taking of the
    ///   collection fails while the test says so.
    ///
    /// Steps:
    /// - Set the first event and run the post, failing. Fire the timer and run its post, failing again. Let taking succeed, fire the
    ///   timer, and run its post.
    ///
    /// Expected:
    /// - After each failure: no change raised, no new event waited on, nothing else posted, and one timer, of 1 s and then 2 s.
    /// - After the success: one change raised, a second event waited on, and no timer left.
    /// </remarks>
    [Fact]
    public void CollectionNotTaken_TriesAgainOnATimer_AndDoesNotWaitOnTheExpiredEvent() =>
        ui.Invoke(() =>
        {
            var made = new List<ManualResetEvent>();
            var context = new KeptContext();
            using var time = new KeptTime();
            bool fails = true;
            using var provider = new DirectWriteFontProvider(context, () =>
            {
                var next = new ManualResetEvent(false);
                made.Add(next);
                return next;
            }) { Time = time, CollectionFails = () => fails };
            int changes = 0;
            provider.FontsChanged += () => changes++;

            made[0].Set();
            context.RunNext();
            (int Changes, int Waited, int Posted, TimeSpan Due) first = (changes, made.Count, context.Count, time.Due);
            time.Fire();
            context.RunNext();
            (int Changes, int Waited, int Posted, TimeSpan Due) second = (changes, made.Count, context.Count, time.Due);
            fails = false;
            time.Fire();
            context.RunNext();

            Assert.Equal((0, 1, 0, TimeSpan.FromSeconds(1)), first);
            Assert.Equal((0, 1, 0, TimeSpan.FromSeconds(2)), second);
            Assert.Equal((1, 2, false), (changes, made.Count, time.Armed));
        });

    // A clock that keeps the one timer made last, which the test fires; disposing it disarms it.
    private sealed class KeptTime : TimeProvider, IDisposable
    {
        private Kept? _timer;

        public TimeSpan Due => _timer?.Due ?? Timeout.InfiniteTimeSpan;

        public bool Armed => _timer is { Disposed: false };

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            _timer = new Kept(callback, state, dueTime);

        public void Dispose() => _timer?.Dispose();

        public void Fire()
        {
            Kept timer = _timer ?? throw new InvalidOperationException("No timer was made.");
            timer.Callback(timer.State);
        }

        private sealed class Kept(TimerCallback callback, object? state, TimeSpan due) : ITimer
        {
            public TimerCallback Callback => callback;

            public object? State => state;

            public TimeSpan Due => due;

            public bool Disposed { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period) => false;

            public void Dispose() => Disposed = true;

            public ValueTask DisposeAsync()
            {
                Disposed = true;
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class KeptContext : SynchronizationContext
    {
        private readonly BlockingCollection<Action> _posts = [];

        public int Count => _posts.Count;

        public override void Post(SendOrPostCallback d, object? state) => _posts.Add(() => d(state));

        public Action Take() =>
            _posts.TryTake(out Action? post, TimeSpan.FromSeconds(10)) ? post : throw new TimeoutException("Nothing was posted in 10 s.");

        public void RunNext() => Take()();
    }
}
