using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Status;

/// <summary>
/// The app of the real-machine checks of row B6's first to fifth implementation PRs (design §13.1, "状態と知らせの組"): a progress, a
/// meter, and buttons that change the progress's value and state and the meter's value, with a line of text that says each; then an
/// informational info bar and one with an error, each with a button that opens it; then buttons that show toasts, a button that
/// opens a progress dialog, and a button with a teaching tip, so that what a screen reader reads can be compared. The looks are plain
/// boxes until the Fluent looks of row B6's sixth PR; the progress dialog's bar has none until then.
/// </summary>
public static class StatusApp
{
    private static readonly Color Track = Color.FromRgb(0xE0E0E0);
    private static readonly Color Bar = Color.FromRgb(0x0F6CBD);
    private static readonly Color[] Regions = [Color.FromRgb(0x107C10), Color.FromRgb(0xF7630C), Color.FromRgb(0xC50F1F)];

    /// <summary>
    /// Makes the root: the line of the values, the progress and its buttons (a row for the value, a row for the state), the meter and
    /// its buttons, the info bars and the buttons that open them, the buttons that show toasts at the window's bottom right, the
    /// button that opens the progress dialog, then a button that opens and closes its teaching tip. The five buttons of the progress
    /// in one row would be wider than the window of 560.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var progress = Signal.Create<double?>(0.3);
        var state = Signal.Create(ProgressState.Normal);
        var disk = Signal.Create(40.0);
        var saved = Signal.Create(false);
        var offline = Signal.Create(false);
        var tip = Signal.Create(false);
        ToastHost toasts = Toasts.Use(new ToastHostOptions { Panel = ToastLook });
        DialogHost dialogs = Dialogs.Use();

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write(
                            $"progress {(progress.Get() is { } value ? value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "indeterminate")}, "
                        );
                        text.Write($"state {state.Get()}, disk {disk.Get()} GB");
                    }
                ),
                Primitive
                    .Progress(progress, new ProgressOptions { State = state, Indicator = ProgressLook })
                    .Accessible(new AccessibilityInfo { Name = "Copying files" }),
                Row(
                        Fluent.Button(Text("+10%"), () => progress.Set(Math.Min((progress.Get() ?? 0) + 0.1, 1))),
                        Fluent.Button(Text("Indeterminate"), () => progress.Set(null))
                    )
                    .Gap(8),
                Row(
                        Fluent.Button(Text("Normal"), () => state.Set(ProgressState.Normal)),
                        Fluent.Button(Text("Paused"), () => state.Set(ProgressState.Paused)),
                        Fluent.Button(Text("Error"), () => state.Set(ProgressState.Error))
                    )
                    .Gap(8),
                Primitive
                    .Meter(
                        disk,
                        new MeterOptions
                        {
                            Maximum = 100,
                            Low = 60,
                            High = 85,
                            Optimum = 0,
                            Indicator = MeterLook,
                        }
                    )
                    .Accessible(new AccessibilityInfo { Name = "Disk use" }),
                Row(
                        Fluent.Button(Text("-10 GB"), () => disk.Set(Math.Max(disk.Get() - 10, 0))),
                        Fluent.Button(Text("+10 GB"), () => disk.Set(Math.Min(disk.Get() + 10, 100)))
                    )
                    .Gap(8),
                Row(Fluent.Button(Text("Show info"), () => saved.Set(true)), Fluent.Button(Text("Show error"), () => offline.Set(true))).Gap(8),
                Primitive.InfoBar(
                    saved,
                    new InfoBarContent("Saved")
                    {
                        Message = "All files are on the disk.",
                        Action = () => Fluent.Button(Text("Open folder"), static () => { }),
                    },
                    new InfoBarOptions { Panel = InfoBarLook }
                ),
                Primitive.InfoBar(
                    offline,
                    new InfoBarContent("Offline") { Message = "Check the cable.", Severity = InfoSeverity.Error },
                    new InfoBarOptions { Panel = InfoBarLook }
                ),
                Row(
                        Fluent.Button(Text("Toast"), () => toasts.Show(new ToastRequest("Copied") { Message = "The link is on the clipboard." })),
                        Fluent.Button(Text("Error toast"), () =>
                            toasts.Show(new ToastRequest("Not sent") { Message = "The server did not answer.", Severity = InfoSeverity.Error })
                        ),
                        Fluent.Button(Text("Toast with action"), () =>
                            toasts.Show(
                                new ToastRequest("Deleted") { Message = "3 files were deleted.", Action = new ToastAction("Undo", static () => { }) }
                            )
                        )
                    )
                    .Gap(8),
                Fluent.Button(Text("Progress dialog"), () => _ = CopyAsync(dialogs)),
                Fluent
                    .Button(Text("Show tip"), () => tip.Set(!tip.Get()))
                    .TeachingTip(tip, () => Column(Primitive.DialogTitle(Text("Try saving")), Text("Your work stays on the disk.")))
            )
            .Padding(24)
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    // The progress dialog of row B6's fifth PR: indeterminate for a second, then ten steps of 400 ms; its cancel button stops the
    // steps, and the dialog closes when they have stopped.
    private static async Task CopyAsync(DialogHost dialogs)
    {
        try
        {
            await dialogs.ProgressAsync(
                "Copying files",
                static async (progress, token) =>
                {
                    await Task.Delay(1000, token);
                    for (int step = 1; step <= 10; step++)
                    {
                        progress.Report(step / 10.0);
                        await Task.Delay(400, token);
                    }
                },
                new ProgressDialogOptions { Message = "10 files to the backup folder." }
            );
        }
        catch (OperationCanceledException)
        {
            // Cancelled with its button or Esc.
        }
    }

    private static Element ProgressLook(ProgressView view) => new ProgressBar(view).Element;

    private static Element MeterLook(MeterView view) => new MeterBar(view).Element;

    // A row of 400 wide on a pale box: the title, the message, the action, and a close button of 24 × 24 drawn as a gray square.
    private static Element InfoBarLook(InfoBarParts parts)
    {
        List<Element> row = [parts.Title];
        foreach (Element? part in new[] { parts.Message, parts.Action })
        {
            if (part is { } given)
            {
                row.Add(given);
            }
        }

        if (parts.CloseButton is { } close)
        {
            row.Add(
                close
                    .Width(24)
                    .Height(24)
                    .Draw(static (context, box) => context.FillRect(box.X + 6, box.Y + 6, box.Width - 12, box.Height - 12, Track))
            );
        }

        Color back = parts.Severity == InfoSeverity.Error ? Color.FromRgb(0xFDE7E9) : Color.FromRgb(0xEBF3FC);
        return Row([.. row])
            .Width(400)
            .Padding(8)
            .Gap(8)
            .AlignItems(AlignItems.Center)
            .Draw((context, box) => context.FillRect(box.X, box.Y, box.Width, box.Height, back));
    }

    // A toast as the info bar's row: the parts are the same but for the close button, which a toast always has.
    private static Element ToastLook(ToastParts parts) =>
        InfoBarLook(new InfoBarParts(parts.Title, parts.Message, parts.Action, parts.CloseButton, parts.Severity)).Margin(16);

    // A bar of 240 × 6: the value's share filled, or a third of the bar that slides with the phase while indeterminate. An effect reads
    // the view and swaps the bar's draw function between two made once, so that the bar is drawn again (a signal read inside a draw
    // function is not followed), as the theme's parts do.
    private sealed class ProgressBar
    {
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private double? _value;
        private double _phase;
        private ProgressState _state;
        private bool _flip;

        public ProgressBar(ProgressView view)
        {
            (_one, _other) = (Paint, PaintAgain);
            Element bar = Box().Width(240).Height(6).Draw(_one);
            Element = bar;
            _ = Effect.Create(() =>
            {
                (_value, _phase, _state) = (view.Value.Get(), view.Phase.Get(), view.State.Get());
                _flip = !_flip;
                _ = bar.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        private void PaintAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            context.FillRect(box.X, box.Y, box.Width, box.Height, Track);
            Color color =
                _state == ProgressState.Error ? Regions[2]
                : _state == ProgressState.Paused ? Regions[1]
                : Bar;
            if (_value is { } value)
            {
                context.FillRect(box.X, box.Y, (float)(box.Width * value), box.Height, color);
                return;
            }

            float width = box.Width / 3;
            float x = box.X - width + ((box.Width + width) * (float)_phase);
            float start = Math.Max(x, box.X);
            float end = Math.Min(x + width, box.X + box.Width);
            if (end > start)
            {
                context.FillRect(start, box.Y, end - start, box.Height, color);
            }
        }
    }

    // A bar of 240 × 6 filled to the value's place in the range, in the region's color, drawn again as the progress's bar is.
    private sealed class MeterBar
    {
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private double _fraction;
        private MeterRegion _region;
        private bool _flip;

        public MeterBar(MeterView view)
        {
            (_one, _other) = (Paint, PaintAgain);
            Element bar = Box().Width(240).Height(6).Draw(_one);
            Element = bar;
            _ = Effect.Create(() =>
            {
                (_fraction, _region) = (view.Fraction.Get(), view.Region.Get());
                _flip = !_flip;
                _ = bar.Draw(_flip ? _other : _one);
            });
        }

        public Element Element { get; }

        private void PaintAgain(DrawingContext context, Rect box) => Paint(context, box);

        private void Paint(DrawingContext context, Rect box)
        {
            context.FillRect(box.X, box.Y, box.Width, box.Height, Track);
            context.FillRect(box.X, box.Y, (float)(box.Width * _fraction), box.Height, Regions[(int)_region]);
        }
    }
}
