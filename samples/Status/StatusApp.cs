using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Status;

/// <summary>
/// The app of the real-machine checks of row B6's implementation PRs (design §13.1, "状態と知らせの組"), in the Fluent looks of its sixth
/// PR: a progress bar, a meter, and buttons that change the progress's value and state and the meter's value, with a line of text
/// that says each; then an informational info bar and one with an error, each with a button that opens it; then buttons that show
/// toasts, a button that opens a progress dialog, and a button with a teaching tip, so that what a screen reader reads can be
/// compared; then an indeterminate progress ring, an info badge, and a skeleton, which hold no stop of the keyboard; and, beside
/// them, the empty state of the seventh PR with an action, whose group NVDA reads when the action takes the focus.
/// </summary>
public static class StatusApp
{
    /// <summary>
    /// Makes the root: the line of the values, the progress and its buttons (a row for the value, a row for the state), the meter and
    /// its buttons, the info bars and the buttons that open them, the buttons that show toasts at the window's bottom right, the
    /// button that opens the progress dialog, a button that opens and closes its teaching tip, then the row of the ring, the badge, and
    /// the skeleton, in a column; beside it, the empty state "No results" with the action "Clear search" and, below it, the button that
    /// opens the dialog "Files", whose button shows a toast behind it, and two buttons whose work only a screen reader tells of. The five buttons of the
    /// progress in one row would be wider than the column.
    /// </summary>
    /// <param name="holdCopy">Whether the progress dialog's work stays at 10% until it is cancelled, in place of ending by itself.</param>
    /// <returns>The row of the two columns.</returns>
    public static Element Root(bool holdCopy)
    {
        var progress = Signal.Create<double?>(0.3);
        var state = Signal.Create(ProgressState.Normal);
        var disk = Signal.Create(40.0);
        var saved = Signal.Create(false);
        var offline = Signal.Create(false);
        var tip = Signal.Create(false);
        ToastHost toasts = Toasts.Use(Fluent.ToastHostOptions());
        DialogHost dialogs = Dialogs.Use();

        Element walked = Column(
                Text(
                    (ref text) =>
                    {
                        text.Write(
                            $"progress {(progress.Get() is { } value ? value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "indeterminate")}, "
                        );
                        text.Write($"state {state.Get()}, disk {disk.Get()} GB");
                    }
                ),
                Fluent.ProgressBar(progress, new ProgressOptions { State = state }).Accessible(new AccessibilityInfo { Name = "Copying files" }),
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
                Fluent
                    .Meter(
                        disk,
                        new MeterOptions
                        {
                            Maximum = 100,
                            Low = 60,
                            High = 85,
                            Optimum = 0,
                        }
                    )
                    .Accessible(new AccessibilityInfo { Name = "Disk use" }),
                Row(
                        Fluent.Button(Text("-10 GB"), () => disk.Set(Math.Max(disk.Get() - 10, 0))),
                        Fluent.Button(Text("+10 GB"), () => disk.Set(Math.Min(disk.Get() + 10, 100)))
                    )
                    .Gap(8),
                Row(Fluent.Button(Text("Show info"), () => saved.Set(true)), Fluent.Button(Text("Show error"), () => offline.Set(true))).Gap(8),
                Fluent.InfoBar(
                    saved,
                    new InfoBarContent("Saved")
                    {
                        Message = "All files are on the disk.",
                        Action = () => Fluent.Button(Text("Open folder"), static () => { }),
                    }
                ),
                Fluent.InfoBar(offline, new InfoBarContent("Offline") { Message = "Check the cable.", Severity = InfoSeverity.Error }),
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
                Fluent.Button(Text("Progress dialog"), () => _ = CopyAsync(dialogs, holdCopy)),
                Fluent.TeachingTip(Fluent.Button(Text("Show tip"), () => tip.Set(!tip.Get())), tip, () =>
                    Column(Primitive.DialogTitle(Text("Try saving")), Text("Your work stays on the disk."))
                ),
                Row(
                        Fluent
                            .ProgressRing(Signal.Create<double?>(null), size: ProgressRingSize.Small)
                            .Accessible(new AccessibilityInfo { Name = "Loading" }),
                        Fluent.InfoBadge(Signal.Create(120)),
                        Fluent.Skeleton(
                            Row(Fluent.SkeletonItem(SkeletonShape.Circle, 32), Fluent.SkeletonItem(size: 12).Width(160))
                                .Gap(8)
                                .AlignItems(AlignItems.Center)
                        )
                    )
                    .Gap(16)
                    .AlignItems(AlignItems.Center)
            )
            .Padding(24)
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);

        // Row B6's seventh PR: the empty state, after every stop above so that the counts of Tab in the speech tests stay; its
        // action is the next stop after Show tip.
        Element empty = Fluent
            .EmptyState(
                new EmptyStateOptions("No results") { Description = "Try a shorter search.", Icon = FluentIcons.Search24Regular },
                Fluent.Button(Text("Clear search"), static () => { })
            )
            .Width(300)
            .Height(300);

        // Issue #1747: a modal dialog that shows a toast behind it, after every stop above for the same reason. The dialog stays open.
        var files = Signal.Create(false);
        Element behind = Fluent.Dialog(files, () =>
            Column(
                    Primitive.DialogTitle(Text("Files")),
                    Fluent.Button(Text("Move files"), () =>
                        toasts.Show(new ToastRequest("Moved") { Message = "3 files were moved.", Action = new ToastAction("Undo", static () => { }) })
                    )
                )
                .Gap(8)
        );

        // Row AX5: messages the screen does not show, after every stop above for the same reason. The announcer is read here, since
        // the handler that waits has no current scope after its wait.
        IAnnouncer announcer = Announcer.Current.Use();
        Element told = Row(
                Fluent.Button(Text("Copy link"), () => announcer.Announce("Link copied")),
                Fluent.Button(Text("Save all"), () => _ = SaveAllAsync(announcer))
            )
            .Gap(8);
        Element more = Column(empty, Fluent.Button(Text("Show files"), () => files.Set(true)), behind, told).AlignItems(AlignItems.FlexStart);
        return Row(walked, more).AlignItems(AlignItems.FlexStart);
    }

    // Two messages at once and an important one, after a wait as of a real save.
    private static async Task SaveAllAsync(IAnnouncer announcer)
    {
        await Task.Delay(100);
        announcer.Announce("Notes saved");
        announcer.Announce("Pictures saved");
        announcer.Announce("The disk is almost full", AnnouncePriority.Important);
    }

    // The progress dialog of row B6's fifth PR: indeterminate for a second, then ten steps of 400 ms; its cancel button stops the
    // steps, and the dialog closes when they have stopped. Held, the work reports 10% at once and waits for the cancel button.
    private static async Task CopyAsync(DialogHost dialogs, bool hold)
    {
        try
        {
            await dialogs.ProgressAsync(
                "Copying files",
                async (progress, token) =>
                {
                    if (hold)
                    {
                        progress.Report(0.1);
                        await Task.Delay(Timeout.Infinite, token);
                    }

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
}
