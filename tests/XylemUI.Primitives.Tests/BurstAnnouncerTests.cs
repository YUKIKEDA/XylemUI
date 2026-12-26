using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Primitives.Tests;

/// <summary>
/// The announcements of what a part did, for changes that follow each other fast (design §4.4.1, "命令で読ませる口", the table of the
/// parts' scenes), on fake time.
/// </summary>
public sealed class BurstAnnouncerTests
{
    /// <summary>
    /// One change is announced at once, and nothing follows it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A part whose text is "1".
    ///
    /// Steps:
    /// - Tell of a change; read the announcements with no time passed; let 2 seconds pass; read them again.
    ///
    /// Expected:
    /// - "1" both times, of the priority given.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OneChange_IsAnnouncedAtOnce_AndOnce()
    {
        await using Part part = await Part.StartAsync(AnnouncePriority.Important);

        part.Change("1");
        string[] atOnce = part.Said;
        part.App.Pump(TimeSpan.FromSeconds(2));

        Assert.Equal(["1"], atOnce);
        Assert.Equal([new HeadlessAnnouncement("1", AnnouncePriority.Important)], part.App.Announcements);
    }

    /// <summary>
    /// Of the changes of a held key the first is announced at once and the last once the changes stop; no other is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A part whose text is the number of its change.
    ///
    /// Steps:
    /// - Tell of 40 changes, one each 33 ms, more than a second in all; let time pass to 1 ms before the quiet time after the last;
    ///   let 1 ms more pass; tell of one more change.
    ///
    /// Expected:
    /// - "1" alone through the changes and to 1 ms before the quiet time; "1", "40" after it; the change after the burst starts
    ///   another, announced at once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ChangesOfAHeldKey_AnnounceTheFirst_AndTheLastWhenTheyStop()
    {
        await using Part part = await Part.StartAsync();
        for (int i = 1; i <= 40; i++)
        {
            part.Change($"{i}");
            if (i < 40)
            {
                part.App.Pump(TimeSpan.FromMilliseconds(33));
            }
        }

        part.App.Pump(BurstAnnouncer.Quiet - TimeSpan.FromMilliseconds(1));
        string[] before = part.Said;
        part.App.Pump(TimeSpan.FromMilliseconds(1));
        string[] stopped = part.Said;
        part.Change("41");

        Assert.Equal(["1"], before);
        Assert.Equal(["1", "40"], stopped);
        Assert.Equal(["1", "40", "41"], part.Said);
    }

    /// <summary>
    /// A burst that ends on the text it began with says it once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A part.
    ///
    /// Steps:
    /// - Tell of changes to "a", "b", and "a"; let 2 seconds pass; tell of a change to "a" again.
    ///
    /// Expected:
    /// - "a" once for the burst, and once more for the change after it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ABurstThatEndsOnItsFirstText_SaysItOnce()
    {
        await using Part part = await Part.StartAsync();

        part.Change("a");
        part.Change("b");
        part.Change("a");
        part.App.Pump(TimeSpan.FromSeconds(2));
        string[] burst = part.Said;
        part.Change("a");

        Assert.Equal(["a"], burst);
        Assert.Equal(["a", "a"], part.Said);
    }

    /// <summary>
    /// A part that is gone announces nothing more, and leaves no timer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A part shown by a condition.
    ///
    /// Steps:
    /// - Tell of changes to "a" and "b"; take the part out; let 2 seconds pass.
    ///
    /// Expected:
    /// - "a" alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task APartThatIsGone_AnnouncesNoLastText()
    {
        await using Part part = await Part.StartAsync();

        part.Change("a");
        part.Change("b");
        part.Shown.Set(false);
        part.App.Pump(TimeSpan.FromSeconds(2));

        Assert.Equal(["a"], part.Said);
    }

    /// <summary>
    /// A computation that tells of a change does not run again when the text's own signals change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A part whose text reads a signal, and an effect that counts its runs and tells of a change.
    ///
    /// Steps:
    /// - Write the signal and settle.
    ///
    /// Expected:
    /// - The effect ran once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheTextsSignals_AreNotReadByTheComputationThatTells()
    {
        Signal<string> text = Signal.Create("a");
        int runs = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element box = Box();
            BurstAnnouncer announcer = BurstAnnouncer.Use(box.Tree!, AnnouncePriority.Normal, _ => text.Get())!;
            _ = Effect.Create(() =>
            {
                runs++;
                announcer.Changed();
            });
            return box;
        });

        text.Set("b");
        _ = app.PumpAndSettle();

        Assert.Equal(1, runs);
    }

    private sealed class Part : IAsyncDisposable
    {
        private BurstAnnouncer _announcer = null!;
        private string _text = string.Empty;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<bool> Shown { get; } = Signal.Create(true);

        public string[] Said => [.. App.Announcements.Select(static said => said.Message)];

        public static async Task<Part> StartAsync(AnnouncePriority priority = AnnouncePriority.Normal)
        {
            var part = new Part();
            part.App = await HeadlessApp.StartAsync(() => Show(part.Shown, () =>
                {
                    Element box = Box();
                    part._announcer = BurstAnnouncer.Use(box.Tree!, priority, _ => part._text)!;
                    return box;
                }));
            _ = part.App.PumpAndSettle();
            return part;
        }

        public void Change(string text)
        {
            _text = text;
            _announcer.Changed();
        }

        // The last burst's timer runs out first: an app that ends with a timer due throws.
        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
