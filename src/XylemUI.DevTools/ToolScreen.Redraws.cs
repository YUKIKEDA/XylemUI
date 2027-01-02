using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI;

// The record of why the parts are drawn again (design §12.6, "描き直した理由"): the button that starts and ends it, and the list of what it
// found, in the third tab of the details.
internal sealed partial class ToolScreen
{
    /// <summary>
    /// What is said when the terminal or an agent records the app.
    /// </summary>
    internal const string RecordingBlocked = "A recording from the terminal or an agent is running";

    private static readonly TimeSpan RecordingTick = TimeSpan.FromSeconds(1);

    private readonly Signal<bool> _records = Signal.Create(false);
    private readonly Signal<bool> _recorded = Signal.Create(false);
    private readonly Signal<string> _recordStatus = Signal.Create(string.Empty);
    private readonly Signal<string> _recordNote = Signal.Create(string.Empty);
    private readonly Signal<string> _redrawMessage = Signal.Create(string.Empty);
    private readonly Signal<IReadOnlyList<ToolRedraw>> _redraws = Signal.Create<IReadOnlyList<ToolRedraw>>([]);
    private ChangeRecording? _recording;
    private ITimer? _recordTimer;
    private int _recordings;

    /// <summary>
    /// Gets the recording that goes on; <see langword="null"/> for none.
    /// </summary>
    internal ChangeRecording? Recording => _recording;

    /// <summary>
    /// Gets the list "Redraws" of the last recording.
    /// </summary>
    internal IReadOnlyList<ToolRedraw> Redraws => _redraws.Peek();

    /// <summary>
    /// Starts to record the window of the selected part, or ends the recording and shows what it found.
    /// </summary>
    internal void Record()
    {
        if (_recording is not null)
        {
            EndRecording(atLimit: false);
            return;
        }

        if (_selected is not { } row || row.Window.Core.IsClosed)
        {
            return;
        }

        if (ChangeLog.Current is not null)
        {
            _recordNote.Set(RecordingBlocked);
            return;
        }

        var recording = new ChangeRecording(row.Window, recordingTime);
        recording.Start();
        _recording = recording;
        _recordings++;
        ReactiveRuntime.Batch(() =>
        {
            _redraws.Set([]);
            _recorded.Set(false);
            _recordNote.Set(string.Empty);
            _redrawMessage.Set(string.Empty);
            _records.Set(true);
            ShowRecording();
        });

        // On the clock of the commands' recordings, not the app's: the limit is theirs, and the app's clock moves only with its frames.
        _recordTimer = recordingTime.CreateTimer(
            static state => ((ToolScreen)state!).Post(((ToolScreen)state).RecordingTicked),
            this,
            RecordingTick,
            RecordingTick
        );
    }

    // The seconds and the changes while it records, and its end at the limit or when its window closed.
    private void RecordingTicked()
    {
        if (_recording is not { } recording)
        {
            return;
        }

        if (recording.Window.Core.IsClosed)
        {
            EndRecording(atLimit: false);
        }
        else if (recording.Length >= DevToolsServer.RecordingLimit)
        {
            EndRecording(atLimit: true);
        }
        else
        {
            ShowRecording();
        }
    }

    private void ShowRecording()
    {
        if (_recording is { } recording)
        {
            _recordStatus.Set(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Recording… {(int)recording.Length.TotalSeconds} s, {Counted(recording.Log.Count, "change")}"
                )
            );
        }
    }

    private void EndRecording(bool atLimit)
    {
        if (_recording is not { } recording)
        {
            return;
        }

        recording.Stop(atLimit);
        StopRecording();
        List<ToolRedraw> redraws = ToolRedraw.Of(recording, _recordings);
        long changes = recording.Log.Count;
        var notes = new List<string>();
        if (recording.ReachedLimit)
        {
            notes.Add("Stopped after 5 minutes");
        }

        if (recording.Log.Dropped > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"Dropped {recording.Log.Dropped} older changes"));
        }

        InspectedWindow window = recording.Window;
        string title = window.Core.IsClosed ? "Window \"" + window.Title + "\"" : PartValues.LabelOf(window, window.Core.RootNode);
        ReactiveRuntime.Batch(() =>
        {
            _records.Set(false);
            _recorded.Set(true);
            _redraws.Set(redraws);
            _recordNote.Set(string.Join("\n", notes));
            _recordStatus.Set(
                string.Create(CultureInfo.InvariantCulture, $"{title}: {recording.Length.TotalSeconds:0.0} s, {Counted(changes, "change")}")
            );
        });
        _core?.Announcer.Announce(
            string.Create(CultureInfo.InvariantCulture, $"Recorded {Counted(redraws.Count, "line")} of code, {Counted(changes, "change")}")
        );
    }

    // When the tools' window closes, what was recorded goes with it.
    private void StopRecording()
    {
        _recordTimer?.Dispose();
        _recordTimer = null;
        _recording?.Stop();
        _recording = null;
    }

    private void OpenExample(ToolRedrawExample example)
    {
        if (!ShowPart(example.Window, example.Node))
        {
            example.IsGone.Set(true);
        }
    }

    private static string Counted(long count, string name) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {name}{(count == 1 ? string.Empty : "s")}");

    private Element RedrawsPane(IReadOnlySignal<Color> quiet)
    {
        IReadOnlySignal<bool> hasNote = Computed.Create(() => _recordNote.Get().Length > 0);
        IReadOnlySignal<bool> hasMessage = Computed.Create(() => _redrawMessage.Get().Length > 0);
        IReadOnlySignal<bool> isEmpty = Computed.Create(() => _recorded.Get() && _redraws.Get().Count == 0);
        return Column(
                Row(
                        Fluent
                            .Button(Elements.Text(() => _records.Get() ? "Stop" : "Record redraws"), Later(Record), size: ButtonSize.Small)
                            .TestId("record"),
                        Elements.Text(() => _recordStatus.Get()).Foreground(quiet).TextTrimming(TextTrimming.End).FlexShrink(1).TestId("recorded")
                    )
                    .Gap(8)
                    .AlignItems(AlignItems.Center),
                Show(hasNote, () =>
                    Elements.Text(() => _recordNote.Get()).Accessible(new AccessibilityInfo { Live = SemanticsLive.Polite }).TestId("record-note")
                ),
                Show(hasMessage, () =>
                    Elements
                        .Text(() => _redrawMessage.Get())
                        .Accessible(new AccessibilityInfo { Live = SemanticsLive.Polite })
                        .TestId("redraw-message")
                ),
                Show(isEmpty, () => Elements.Text("No part was drawn again").Foreground(quiet).TestId("no-redraws")),
                ScrollView(
                        Column()
                            .For(_redraws, static redraw => redraw.Key, redraw => RedrawEntry(Untracked(redraw), quiet))
                            .Gap(12)
                            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Redraws" })
                    )
                    .ScrollBars(Fluent.ScrollBarOptions())
                    .FlexGrow(1)
                    .FlexShrink(1)
                    .MinHeight(0)
                    .TestId("redraws")
            )
            .Gap(8)
            .Padding(Inset, 8, Inset, 0);
    }

    // Two lines: where it was written and its numbers; then the parts, each a link to its row in the tree.
    private Element RedrawEntry(ToolRedraw redraw, IReadOnlySignal<Color> quiet)
    {
        Element title = Elements.Text(redraw.Title).TextTrimming(TextTrimming.End).FlexShrink(1).MinWidth(0);
        Element first = redraw.Place is { File: not null } place
            ? Row(
                    Fluent
                        .HyperlinkButton(Elements.Text(PlaceText(place)), Later(() => OpenPlace(place, _redrawMessage)))
                        .FlexShrink(0)
                        .Margin(-Inset, 0, 0, 0),
                    title.Foreground(quiet)
                )
                .Gap(8)
                .AlignItems(AlignItems.Center)
            : title;
        Element[] examples = [.. redraw.Examples.Select(ExampleLink)];
        return Column(first, Elements.Text(redraw.Counts).Foreground(quiet).TextTrimming(TextTrimming.End), Column(examples).TestId("examples"));
    }

    // The text is grown over the button's least width, which centers a short text: the parts' texts start where the others do.
    private Element ExampleLink(ToolRedrawExample example) =>
        Fluent
            .HyperlinkButton(
                Elements
                    .Text(() => example.IsGone.Get() ? example.Label + " (not shown now)" : example.Label)
                    .TextTrimming(TextTrimming.End)
                    .FlexGrow(1),
                Later(() => OpenExample(example))
            )
            .Disabled(example.IsGone)
            .AlignSelf(AlignItems.FlexStart)
            .Margin(16 - Inset, 0, 0, 0);
}
