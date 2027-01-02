using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static Gallery.Samples.SampleNames;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the status and info group's pages (design §13.1, "状態と知らせ（B6）"; §13.3, "状態と知らせの組（行 B6）のページ").
/// </summary>
internal static class StatusSamples
{
    private static readonly InfoSeverity[] Severities = [InfoSeverity.Informational, InfoSeverity.Success, InfoSeverity.Warning, InfoSeverity.Error];

    private static readonly ProgressState[] States = [ProgressState.Normal, ProgressState.Paused, ProgressState.Error];

    private static readonly InfoBadgeColor[] BadgeColors =
    [
        InfoBadgeColor.Brand,
        InfoBadgeColor.Danger,
        InfoBadgeColor.Important,
        InfoBadgeColor.Informative,
    ];

    private static readonly InfoBadgeSize[] BadgeSizes =
    [
        InfoBadgeSize.Tiny,
        InfoBadgeSize.ExtraSmall,
        InfoBadgeSize.Small,
        InfoBadgeSize.Medium,
        InfoBadgeSize.Large,
        InfoBadgeSize.ExtraLarge,
    ];

    private static readonly SkeletonAnimation[] Animations = [SkeletonAnimation.Wave, SkeletonAnimation.Pulse];

    /// <summary>
    /// Makes a button with a tooltip of text.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element SimpleTip()
    {
        return Fluent.Tooltip(Fluent.Button(Text("Button with a simple tooltip"), static () => { }), static () => Text("Simple tooltip"));
    }

    /// <summary>
    /// Makes a text whose tooltip shows to its right.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element PlacedTip()
    {
        return Fluent.Tooltip(
            Text("Text with a tooltip to its right"),
            static () => Text("A tooltip placed to the right"),
            new TooltipOptions { Placement = PopupPlacement.Right }
        );
    }

    /// <summary>
    /// Makes a button whose tooltip holds an icon and two lines.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element RichTip()
    {
        return Fluent.Tooltip(Fluent.Button(Row(Primitive.Icon(FluentIcons.Save20Regular), Text("Save")).Gap(8), static () => { }), static () =>
            Row(Primitive.Icon(FluentIcons.Save20Regular), Column(Text("Save"), Text("Saves the document (Ctrl+S)")).Gap(4))
                .Gap(8)
                .AlignItems(AlignItems.Center)
        );
    }

    /// <summary>
    /// Makes a progress bar that does not know how far the work is, with a select of its state.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element BarIndeterminate()
    {
        var state = Signal.Create(ProgressState.Normal);
        return Column(
                Fluent.ProgressBar(Signal.Create<double?>(null), new ProgressOptions { State = state }).Width(240).Named(static s => s.NameLoading),
                Fluent.Select(state, States, static s => Text(s.ToString()))
            )
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    /// <summary>
    /// Makes a progress bar whose value a slider sets, and a thicker one.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element BarDeterminate()
    {
        var value = Signal.Create(0.4);
        IReadOnlySignal<double?> shown = Computed.Create<double?>(() => value.Get());
        return Column(
                Fluent.ProgressBar(shown).Width(240).Named(static s => s.NameProgress),
                Fluent.ProgressBar(shown, thickness: ProgressBarThickness.Large).Width(240).Named(static s => s.NameProgressThick),
                Row(
                        Words(static s => s.NameValue),
                        Fluent.Slider(value, new SliderOptions { Minimum = 0, Maximum = 1 }).Width(200).Named(static s => s.NameValue)
                    )
                    .AlignItems(AlignItems.Center)
                    .Gap(12)
            )
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    /// <summary>
    /// Makes progress rings that do not know how far the work is, in three sizes.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element RingIndeterminate()
    {
        IReadOnlySignal<double?> none = Signal.Create<double?>(null);
        return Row(
                Fluent.ProgressRing(none, size: ProgressRingSize.Small).Named(static s => s.NameLoadingSmall),
                Fluent.ProgressRing(none).Named(static s => s.NameLoading),
                Fluent.ProgressRing(none, size: ProgressRingSize.Large).Named(static s => s.NameLoadingLarge)
            )
            .Gap(24)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a progress ring whose value a slider sets.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element RingDeterminate()
    {
        var value = Signal.Create(0.6);
        return Row(
                Fluent.ProgressRing(Computed.Create<double?>(() => value.Get())).Named(static s => s.NameProgress),
                Row(
                        Words(static s => s.NameValue),
                        Fluent.Slider(value, new SliderOptions { Minimum = 0, Maximum = 1 }).Width(200).Named(static s => s.NameValue)
                    )
                    .AlignItems(AlignItems.Center)
                    .Gap(12)
            )
            .Gap(24)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a meter of a disk's use, low below 0.5 and high above 0.8 with the optimum low, whose value a slider sets.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Levels()
    {
        var value = Signal.Create(0.65);
        return Column(
                Fluent
                    .Meter(
                        value,
                        new MeterOptions
                        {
                            Low = 0.5,
                            High = 0.8,
                            Optimum = 0.2,
                        }
                    )
                    .Width(240)
                    .Named(static s => s.NameDiskUse),
                Row(
                        Words(static s => s.NameUsed),
                        Fluent.Slider(value, new SliderOptions { Minimum = 0, Maximum = 1 }).Width(200).Named(static s => s.NameUsed)
                    )
                    .AlignItems(AlignItems.Center)
                    .Gap(12)
            )
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    /// <summary>
    /// Makes an info bar whose severity a select sets, and a button that opens it again after it is closed.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Severity()
    {
        var open = Signal.Create(true);
        var severity = Signal.Create(InfoSeverity.Informational);
        return Column(
                Show(
                    Computed.Create(() => severity.Get() == InfoSeverity.Informational),
                    () => Bar(InfoSeverity.Informational),
                    () =>
                        Show(
                            Computed.Create(() => severity.Get() == InfoSeverity.Success),
                            () => Bar(InfoSeverity.Success),
                            () =>
                                Show(
                                    Computed.Create(() => severity.Get() == InfoSeverity.Warning),
                                    () => Bar(InfoSeverity.Warning),
                                    () => Bar(InfoSeverity.Error)
                                )
                        )
                ),
                Row(Fluent.Select(severity, Severities, static s => Text(s.ToString())), Fluent.Button(Text("Open"), () => open.Set(true))).Gap(12)
            )
            .Gap(12)
            .WidthFraction(1);

        Element Bar(InfoSeverity s) =>
            Fluent.InfoBar(open, new InfoBarContent("Title") { Message = "Essential app message for your users.", Severity = s });
    }

    /// <summary>
    /// Makes an info bar of a short message and one of a long message that wraps.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Lengths()
    {
        return Column(
                Fluent.InfoBar(Signal.Create(true), new InfoBarContent("Title") { Message = "A short message." }),
                Fluent.InfoBar(
                    Signal.Create(true),
                    new InfoBarContent("Title")
                    {
                        Message =
                            "A long essential app message for your users to be informed of, acknowledge, or take action on. Lorem ipsum dolor sit amet, consectetur adipiscing elit.",
                    }
                )
            )
            .Gap(12)
            .WidthFraction(1);
    }

    /// <summary>
    /// Makes an info bar with an action button and no close button.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Acting()
    {
        var clicks = Signal.Create(0);
        return Column(
                Fluent.InfoBar(
                    Signal.Create(true),
                    new InfoBarContent("Update available")
                    {
                        Message = "Restart the app to finish the update.",
                        Action = () => Fluent.Button(Text("Restart"), () => clicks.Set(clicks.Get() + 1)),
                        IsClosable = false,
                    }
                ),
                Text(() => $"Restart pressed {clicks.Get()} times")
            )
            .Gap(12)
            .WidthFraction(1);
    }

    /// <summary>
    /// Makes a button that shows a toast of the severity a select sets.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element ToastSeverity()
    {
        ToastHost toasts = Toasts.Use(Fluent.ToastHostOptions());
        var severity = Signal.Create(InfoSeverity.Success);
        return Row(
                Fluent.Select(severity, Severities, static s => Text(s.ToString())),
                Fluent.Button(
                    Text("Show toast"),
                    () => toasts.Show(new ToastRequest("File saved") { Message = "Report.docx was saved.", Severity = severity.Get() }),
                    ButtonAppearance.Primary
                )
            )
            .Gap(12)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a button that shows a toast with an action, which counts its presses.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Undoable()
    {
        ToastHost toasts = Toasts.Use(Fluent.ToastHostOptions());
        var undone = Signal.Create(0);
        return Row(
                Fluent.Button(Text("Delete message"), () =>
                    toasts.Show(new ToastRequest("Message deleted") { Action = new ToastAction("Undo", () => undone.Set(undone.Get() + 1)) })
                ),
                Text(() => $"Undone {undone.Get()} times")
            )
            .Gap(12)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes a button whose teaching tip points at it.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element TargetedTip()
    {
        var open = Signal.Create(false);
        return Fluent.TeachingTip(Fluent.Button(Text("Show targeted tip"), () => open.Set(true)), open, static () =>
            Column(Text("Change themes without hassle"), Text("It's easier than ever to see control samples in both light and dark theme.")).Gap(4)
        );
    }

    /// <summary>
    /// Makes a button that opens a teaching tip that points at nothing.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element FreeTip()
    {
        var open = Signal.Create(false);
        return Column(
            Fluent.Button(Text("Show non-targeted tip"), () => open.Set(true)),
            Fluent.TeachingTip(open, static () =>
                Column(Text("Saving automatically"), Text("We save your changes as you go, so you never have to.")).Gap(4)
            )
        );
    }

    /// <summary>
    /// Makes a button that opens a progress dialog over a copy of ten steps, which its cancel button stops.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Copying()
    {
        DialogHost dialogs = Dialogs.Use();
        var said = Signal.Create("Not started");
        return Row(Fluent.Button(Text("Copy files"), () => _ = CopyAsync()), Text(() => said.Get())).Gap(12).AlignItems(AlignItems.Center);

        async Task CopyAsync()
        {
            said.Set("Copying");
            try
            {
                await dialogs.ProgressAsync(
                    "Copying files",
                    static async (progress, cancel) =>
                    {
                        for (int step = 1; step <= 10; step++)
                        {
                            await Task.Delay(300, cancel);
                            progress.Report(step / 10.0);
                        }
                    },
                    new ProgressDialogOptions { Message = "Copying 10 files to Documents" }
                );
                said.Set("Copied");
            }
            catch (OperationCanceledException)
            {
                said.Set("Canceled");
            }
        }
    }

    /// <summary>
    /// Makes badges of each color and size, and dots.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element BadgeStyles()
    {
        IReadOnlySignal<int> count = Signal.Create(5);
        var colors = new Element[BadgeColors.Length];
        for (int i = 0; i < BadgeColors.Length; i++)
        {
            colors[i] = Fluent.InfoBadge(count, new InfoBadgeOptions { Color = BadgeColors[i] });
        }

        var sizes = new Element[BadgeSizes.Length];
        for (int i = 0; i < BadgeSizes.Length; i++)
        {
            sizes[i] = Fluent.InfoBadge(count, new InfoBadgeOptions { Size = BadgeSizes[i] });
        }

        return Column(
                Row(colors).Gap(12).AlignItems(AlignItems.Center),
                Row(sizes).Gap(12).AlignItems(AlignItems.Center),
                Row(
                        Fluent.InfoBadge(count, new InfoBadgeOptions { Dot = true }),
                        Fluent.InfoBadge(count, new InfoBadgeOptions { Dot = true, Color = InfoBadgeColor.Danger })
                    )
                    .Gap(12)
                    .AlignItems(AlignItems.Center)
            )
            .Gap(12);
    }

    /// <summary>
    /// Makes a badge on a mail icon whose count a number box sets, past 99 as "99+".
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element BadgeCount()
    {
        var typed = Signal.Create<double?>(8);
        IReadOnlySignal<int> count = Computed.Create(() => (int)Math.Clamp(typed.Get() ?? 0, 0, 1000));
        return Row(
                Row(Primitive.Icon(FluentIcons.Mail20Regular), Fluent.InfoBadge(count)).Gap(4).AlignItems(AlignItems.Center),
                Row(Text("Count"), Fluent.NumberBox(typed).Width(120)).Gap(12).AlignItems(AlignItems.Center)
            )
            .Gap(24)
            .AlignItems(AlignItems.Center);
    }

    /// <summary>
    /// Makes the skeleton of a person's card: a circle beside two lines.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Card()
    {
        return Row(
                Fluent.Skeleton(Fluent.SkeletonItem(SkeletonShape.Circle, 48)).Named(static s => s.NameLoadingPhoto),
                Fluent.Skeleton(Fluent.SkeletonItem(), Fluent.SkeletonItem(size: 12)).Gap(8).FlexGrow(1).Named(static s => s.NameLoadingText)
            )
            .Gap(12)
            .AlignItems(AlignItems.Center)
            .Width(320);
    }

    /// <summary>
    /// Makes skeleton lines of each animation.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Animated()
    {
        var rows = new Element[Animations.Length];
        for (int i = 0; i < Animations.Length; i++)
        {
            rows[i] = Column(
                    Text(Animations[i].ToString()),
                    Fluent.Skeleton(Fluent.SkeletonItem(animation: Animations[i])).Named(static s => s.NameLoading)
                )
                .Gap(4)
                .Width(320);
        }

        return Column(rows).Gap(12);
    }

    /// <summary>
    /// Makes the empty state of an inbox with a button.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Inbox()
    {
        return Fluent.EmptyState(
            new EmptyStateOptions("No messages") { Description = "Messages you receive show here.", Icon = FluentIcons.MailInbox24Regular },
            Fluent.Button(Text("Refresh"), static () => { })
        );
    }

    /// <summary>
    /// Makes the result screen of the severity a select sets.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Outcome()
    {
        var severity = Signal.Create(InfoSeverity.Success);
        return Column(
                Fluent.Select(severity, Severities, static s => Text(s.ToString())),
                Show(
                    Computed.Create(() => severity.Get() == InfoSeverity.Success),
                    static () => Screen(InfoSeverity.Success, "Payment sent"),
                    () =>
                        Show(
                            Computed.Create(() => severity.Get() == InfoSeverity.Error),
                            static () => Screen(InfoSeverity.Error, "Payment failed"),
                            () =>
                                Show(
                                    Computed.Create(() => severity.Get() == InfoSeverity.Warning),
                                    static () => Screen(InfoSeverity.Warning, "Payment delayed"),
                                    static () => Screen(InfoSeverity.Informational, "Payment scheduled")
                                )
                        )
                )
            )
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);

        static Element Screen(InfoSeverity s, string title) =>
            Fluent.Result(
                new ResultOptions(title) { Description = "Order 2031 for 3 items.", Severity = s },
                Fluent.Button(Text("Back to orders"), static () => { }, ButtonAppearance.Primary)
            );
    }

    /// <summary>
    /// Makes statistics with a prefix and a suffix.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Figures()
    {
        return Row(
                Fluent.Statistic("Active users", Signal.Create("1,128")),
                Fluent.Statistic("Revenue", Signal.Create("12,400"), new StatisticOptions { Prefix = "$" }),
                Fluent.Statistic("Uptime", Signal.Create("99.9"), new StatisticOptions { Suffix = "%" })
            )
            .Gap(32);
    }

    /// <summary>
    /// Makes a timeline of an order with times above the titles.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Order()
    {
        return Fluent.Timeline(
            Fluent.TimelineItem(new TimelineItemOptions("Order placed") { Time = "09:12", Severity = InfoSeverity.Success }),
            Fluent.TimelineItem(new TimelineItemOptions("Payment confirmed") { Time = "09:13", Severity = InfoSeverity.Success }),
            Fluent.TimelineItem(new TimelineItemOptions("Shipped") { Time = "14:40", Content = static () => Text("Tracking number 1Z 999") }),
            Fluent.TimelineItem(new TimelineItemOptions("Delivered"))
        );
    }

    /// <summary>
    /// Makes a timeline with the times on the other side of the line.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Opposite()
    {
        return Fluent.Timeline(
            Fluent.TimelineItem(new TimelineItemOptions("Design review") { Time = "Mon", TimePosition = TimelineTimePosition.Opposite }),
            Fluent.TimelineItem(new TimelineItemOptions("Build") { Time = "Tue", TimePosition = TimelineTimePosition.Opposite }),
            Fluent.TimelineItem(new TimelineItemOptions("Release") { Time = "Fri", TimePosition = TimelineTimePosition.Opposite })
        );
    }

    /// <summary>
    /// Makes a description list of a file with its keys beside the values.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element FileDetails()
    {
        return Fluent.DescriptionList(
            Fluent.DescriptionItem("Name", "Report.docx"),
            Fluent.DescriptionItem("Size", "24 KB"),
            Fluent.DescriptionItem("Modified", "2027-01-02 09:12"),
            Fluent.DescriptionItem("Owner", "Alex")
        );
    }

    /// <summary>
    /// Makes a description list with each key above its value.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Stacked()
    {
        return Fluent.DescriptionList(
            new DescriptionListOptions { Layout = DescriptionListLayout.Stacked },
            Fluent.DescriptionItem("Name", "Report.docx"),
            Fluent.DescriptionItem("Size", "24 KB"),
            Fluent.DescriptionItem("Modified", "2027-01-02 09:12")
        );
    }
}
