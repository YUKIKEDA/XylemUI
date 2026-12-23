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
            Assert.True(yuGothic.IsDisposed);
            Assert.False(segoe.IsDisposed);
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
