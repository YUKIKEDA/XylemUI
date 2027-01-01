using System.Globalization;
using System.Numerics;
using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace Chat;

/// <summary>
/// The window of row CT1b's chat sample (design §13.1, "チャットの見本と吹き出し"): a list that keeps to its bottom and follows its end
/// (§3.4, "下にそろえる一覧"), the user's messages in <see cref="Fluent.ChatBubble"/>, answers as wide as the list that stream in, a line
/// that moves until an answer's first letter, a button back to the end, and the message field, whose send button stops an answer.
/// </summary>
public static class ChatApp
{
    /// <summary>
    /// The words read once when an answer starts.
    /// </summary>
    public const string WritingAnnouncement = "Writing a response";

    // The time the line's colors take to cross it once (Copilot's useCopilotMessageStyles.styles.raw.js, lines 101 to 114).
    private const double FlairSeconds = 3;

    // The space between two paragraphs of a message: Fluent's SpacingVerticalS. Copilot's message lays out the app's content as it
    // comes and sets no space of its own (CopilotMessage/useCopilotMessageStyles.styles.raw.js, lines 78 to 83).
    private static readonly DocumentViewOptions AnswerLook = new() { Look = new DocumentLook { BlockGap = 8 } };

    // The flair colors of @fluentui-copilot/tokens 0.3.15 (lib/themeExtensions/copilotLightThemeExtension.js and
    // copilotDarkThemeExtension.js, lines 7 to 9), the same in the light and the dark theme; the licence is LICENSE-FluentCopilot.txt.
    private static readonly Color Flair1 = Color.FromRgb(0x185ABD);
    private static readonly Color Flair2 = Color.FromRgb(0x47CFFA);
    private static readonly Color Flair3 = Color.FromRgb(0xB47CF8);

    /// <summary>
    /// Makes the root: the conversation over the message field, and the dialog of a picture.
    /// </summary>
    /// <param name="model">The conversation.</param>
    /// <returns>The root.</returns>
    [UiThreadOnly]
    public static Element Root(ChatModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        _ = Announcer.Current.TryUse(out IAnnouncer? announcer);
        Signal<Attachment?> viewed = Signal.Create<Attachment?>(null);
        Signal<bool> viewing = Signal.Create(false);
        VirtualListState list = new();
        ChatContext context = new(model, theme, announcer, list, attachment =>
        {
            viewed.Set(attachment);
            viewing.Set(true);
        });

        // The model moves on with the frames while an answer is written or older messages load, and the frames stop with its work.
        FrameCallback? work = null;
        work = new FrameCallback(time =>
        {
            model.Advance(time);
            if (!model.HasWork)
            {
                work!.Stop();
            }
        });
        _ = Effect.Create(() =>
        {
            if (model.Busy.Get() | model.LoadingOlder.Get())
            {
                work.Start();
            }
        });

        // Older messages load when the first rows show.
        _ = Effect.Create(() =>
        {
            if (list.VisibleRange.Get().Start <= 1 && model.HasOlder)
            {
                model.LoadOlder();
            }
        });

        Element messages = Box()
            .Overflow(Overflow.Visible, Overflow.Scroll)
            .FlexGrow(1)
            .Padding(16, 8)
            .VirtualFor(
                model.Items,
                item => ItemRow(context, item.Get()),
                list,
                new VirtualOptions
                {
                    BottomAligned = true,
                    FollowEnd = true,
                    Growing = index => model.Items.Get()[index].Writing.Get(),
                    StickyParent = index => DividerBefore(model.Items.Get(), index),
                    AccessibleItem = index => model.Items.Get()[index].Spoken.Get(),
                }
            );
        Element older = Show(model.LoadingOlder, () =>
            Row(Fluent.ProgressRing(Signal.Create<double?>(null), size: ProgressRingSize.Small))
                .JustifyContent(JustifyContent.Center)
                .Absolute(left: 0, top: 8, right: 0)
        );
        Element down = Show(Computed.Create(() => !list.IsFollowing.Get()), () => ScrollDownButton(context).Absolute(right: 16, bottom: 12));
        Element conversation = Column(messages, older, down).FlexGrow(1).MinHeight(0);
        Element dialog = Fluent.Dialog(viewing, () => PictureDialog(viewed.Get(), viewing), new DialogOptions { DismissOnBackdropPress = true });
        return Column(conversation, Composer(context), dialog)
            .HeightFraction(1)
            .Background(Computed.Create<Paint>(() => theme.Get().Colors.ColorNeutralBackground1));
    }

    /// <summary>
    /// Returns the index of the divider of an item's day, which stays at the list's top while the day's items scroll under it, or -1
    /// for a divider.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <param name="index">The item's index.</param>
    /// <returns>The divider's index, or -1.</returns>
    public static int DividerBefore(IReadOnlyList<ChatItem> items, int index)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items[index].Kind == ChatItemKind.Divider)
        {
            return -1;
        }

        for (int i = index - 1; i >= 0; i--)
        {
            if (items[i].Kind == ChatItemKind.Divider)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Returns the name of the button back to the end: "Scroll down", with the number of the new messages when there are some.
    /// </summary>
    /// <param name="added">The number of the messages that came below while the list did not follow.</param>
    /// <returns>The name.</returns>
    public static string ScrollDownName(int added) =>
        added switch
        {
            <= 0 => "Scroll down",
            1 => "Scroll down, 1 new message",
            _ => $"Scroll down, {added.ToString(CultureInfo.InvariantCulture)} new messages",
        };

    // A row of the list: a divider, a message of the user's, or an answer.
    private static Element ItemRow(ChatContext context, ChatItem item) =>
        item.Kind switch
        {
            ChatItemKind.Divider => DayDivider(context, item),
            ChatItemKind.User => UserRow(context, item),
            _ => AnswerRow(context, item),
        };

    // The date alone, small, in the middle, with no line (Copilot's Timestamp). It has the window's background, as it stays over
    // the rows that scroll under it.
    private static Element DayDivider(ChatContext context, ChatItem item)
    {
        FluentTheme now = context.Theme.Get();
        FluentTextStyle caption = now.Typography.Caption1;
        string date = ChatItem.DayText(item.Day);
        return Column(
                Text(date)
                    .FontSize(caption.FontSize)
                    .LineHeight(caption.LineHeight)
                    .FontWeight(caption.Weight)
                    .Foreground(Computed.Create(() => context.Theme.Get().Colors.ColorNeutralForeground3))
            )
            .AlignItems(AlignItems.Center)
            .Padding(0, 8)
            .Background(Computed.Create<Paint>(() => context.Theme.Get().Colors.ColorNeutralBackground1))
            .TestId("divider");
    }

    // The user's message in the bubble, its attachments over its text, and under the user's last message the button that edits it.
    private static Element UserRow(ChatContext context, ChatItem item)
    {
        ChatModel model = context.Model;
        Element bubble = Fluent.ChatBubble(
            Column(
                    Show(Computed.Create(() => item.Attachments.Get().Count > 0), () =>
                        Rebuilt(item.Attachments, files => AttachmentList(context, files))
                    ),
                    Rebuilt(item.Text, Body)
                )
                .Gap(8)
                .TestId("message-content")
        );
        IReadOnlySignal<bool> editable = Computed.Create(() => !model.Busy.Get() && ReferenceEquals(model.LastUserMessage(), item));
        Element edit = Show(editable, () =>
            Row(Fluent.IconButton(FluentIcons.Edit20Regular, "Edit", () => model.Edit(item), ButtonAppearance.Subtle, size: ButtonSize.Small))
                .JustifyContent(JustifyContent.FlexEnd)
        );
        return Column(bubble, edit).Gap(4).Padding(0, 8).Accessible(item.Spoken);
    }

    // The answer as wide as the list: the name, the moving line until the first letter, the text, and the actions.
    private static Element AnswerRow(ChatContext context, ChatItem item)
    {
        ChatModel model = context.Model;
        FluentTheme now = context.Theme.Get();
        FluentTextStyle strong = now.Typography.Body1Strong;
        Element name = Text("Assistant").FontSize(strong.FontSize).LineHeight(strong.LineHeight).FontWeight(strong.Weight).TestId("answer-name");
        _ = Clipboard.Current.TryUse(out IClipboard? clipboard);

        // While the answer has no letter yet, there is nothing to copy or to rate (decided in Issue #2189's comment 8118986459).
        IReadOnlySignal<bool> empty = Computed.Create(() => item.Text.Get().Length == 0);
        Element actions = Row(
                Fluent
                    .IconButton(
                        FluentIcons.Copy20Regular,
                        "Copy",
                        () => clipboard?.SetText(item.Text.Get()),
                        ButtonAppearance.Subtle,
                        size: ButtonSize.Small
                    )
                    .Disabled(empty),
                Fluent
                    .IconButton(
                        FluentIcons.ArrowClockwise20Regular,
                        "Regenerate",
                        () =>
                        {
                            if (!model.Busy.Get())
                            {
                                model.Regenerate(item);
                                context.Announcer?.Announce(WritingAnnouncement);
                            }
                        },
                        ButtonAppearance.Subtle,
                        size: ButtonSize.Small
                    )
                    .Disabled(model.Busy),
                Rating(item.Good, item.Bad, FluentIcons.ThumbLike20Regular, FluentIcons.ThumbLike20Filled, "Good response").Disabled(empty),
                Rating(item.Bad, item.Good, FluentIcons.ThumbDislike20Regular, FluentIcons.ThumbDislike20Filled, "Bad response").Disabled(empty)
            )
            .Gap(4);
        return Column(name, Show(item.Waiting, () => FlairLine(context)), Rebuilt(item.Text, Body), actions)
            .Gap(8)
            .Padding(0, 8)
            .Accessible(item.Spoken);
    }

    // A rating button: pressed, it shows the filled icon and lets go of the other rating; it sends nothing anywhere.
    private static Element Rating(Signal<bool> mine, Signal<bool> other, IconGlyph off, IconGlyph on, string label) =>
        Fluent.ToggleIconButton(
            off,
            label,
            mine,
            () =>
            {
                if (mine.Get())
                {
                    other.Set(false);
                }
            },
            ButtonAppearance.Subtle,
            size: ButtonSize.Small,
            checkedIcon: on
        );

    // The text of a message or an answer as a document, a paragraph for each block of lines.
    private static Element Body(string text)
    {
        string[] parts = text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        Block[] blocks = new Block[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            blocks[i] = new ParagraphBlock(new InlineText(parts[i]));
        }

        return DocumentView(new Document(blocks), AnswerLook);
    }

    // Makes a part again from a value each time the value changes: a list of one item, whose key counts the changes, so that the old
    // part goes and a new one comes (Document has no public way to be changed, design §13.1).
    private static Element Rebuilt<T>(IReadOnlySignal<T> value, Func<T, Element> render)
    {
        int made = 0;
        ListSignal<(int Key, T Value), int> one = Signal.CreateList<(int Key, T Value), int>([], static item => item.Key);
        _ = Effect.Create(() =>
        {
            T now = value.Get();
            one.Set([(made++, now)]);
        });
        return Column().For(one, item => render(item.Get().Value));
    }

    // The attachments of a message: a picture to press, which opens it large, or a chip with a file's name.
    private static Element AttachmentList(ChatContext context, IReadOnlyList<Attachment> files)
    {
        Element[] parts = new Element[files.Count];
        for (int i = 0; i < files.Count; i++)
        {
            Attachment file = files[i];
            parts[i] = file.IsPicture ? PictureButton(context, file) : FileChip(context, file);
        }

        return Column(parts).Gap(8).AlignItems(AlignItems.FlexStart);
    }

    // A picture of 200 by 125, which a press opens in the dialog; it is read by its file's name.
    private static Element PictureButton(ChatContext context, Attachment file)
    {
        Element button = Button(Picture(file).Width(200).Height(125), () => context.View(file)).TestId("picture");

        // The focus shows Fluent's ring of 2 inside the button, over the picture; in high contrast, its two rings of the thin stroke.
        _ = Effect.Create(() =>
        {
            FluentTheme theme = context.Theme.Get();
            FluentColors c = theme.Colors;
            InnerRing ring =
                theme.Variant == ThemeVariant.HighContrast
                    ? new InnerRing(c.ColorNeutralForeground1Hover, theme.Sizes.StrokeWidths.StrokeWidthThin, c.ColorBrandBackgroundHover)
                    : new InnerRing(c.ColorStrokeFocus2, theme.Sizes.StrokeWidths.StrokeWidthThick);
            _ = button.CornerRadius(theme.Radii.BorderRadiusMedium).FocusVisible(new PaintStyle { InnerRing = ring });
        });
        return button;
    }

    private static Element Picture(Attachment file) =>
        Image(ImageSource.FromResource(typeof(ChatApp).Assembly, file.Name), new ImageOptions { Label = file.Name, Fit = ImageFit.Cover });

    // A file's chip (Copilot's useAttachmentStyles.styles.raw.js, lines 27 to 29).
    private static Element FileChip(ChatContext context, Attachment file)
    {
        FluentTheme now = context.Theme.Get();
        return Row(Icon(FluentIcons.Attach20Regular, 16), Text(file.Name))
            .Gap(4)
            .AlignItems(AlignItems.Center)
            .Padding(8, 4)
            .Background(now.Colors.ColorSubtleBackground)
            .Border(now.Sizes.StrokeWidths.StrokeWidthThin, now.Colors.ColorNeutralStroke1)
            .CornerRadius(now.Radii.BorderRadiusMedium)
            .TestId("file");
    }

    // The line of 4 under the answer's name while it waits for its first letter: a gradient of the three flair colors that crosses
    // it in 3 seconds; with less motion it stays and its opacity pulses; in high contrast it is Highlight alone.
    private static Element FlairLine(ChatContext context)
    {
        FluentTheme now = context.Theme.Get();
        Paint paint =
            now.Variant == ThemeVariant.HighContrast
                ? now.Colors.ColorCompoundBrandForeground1
                : GradientBrush.Linear(
                    90,
                    [
                        new GradientStop(0, Flair1 with { A = 0 }),
                        new GradientStop(0.35f, Flair1),
                        new GradientStop(0.7f, Flair2),
                        new GradientStop(0.92f, Flair3),
                        new GradientStop(1, Flair3 with { A = 0 }),
                    ]
                );
        IReadOnlySignal<bool>? reduced = SystemMotion.IsReduced.TryUse(out IReadOnlySignal<bool>? r) ? r : null;
        LayoutSizeState size = new();
        Element band = Box().Height(4).WidthFraction(1).Absolute(left: 0, top: 0).Background(paint);
        Element line = Box(band).Height(4).WidthFraction(1).Overflow(Overflow.Hidden, Overflow.Hidden).LayoutSize(size).TestId("flair");
        FrameCallback move = new(time =>
        {
            double phase = (time.TotalSeconds % FlairSeconds) / FlairSeconds;
            if (reduced?.Get() == true)
            {
                _ = band.Opacity((float)(0.7 - (0.3 * Math.Cos(phase * 2 * Math.PI))));
            }
            else
            {
                float width = size.Size.Get().Width;
                _ = band.Transform(Matrix3x2.CreateTranslation((float)((phase * 2) - 1) * width, 0));
            }
        });
        move.Start();
        return line;
    }

    // The round button of 36 back to the end, over the list's bottom right: a ring turns while an answer is written, and the number
    // of the new messages shows at its top right.
    private static Element ScrollDownButton(ChatContext context)
    {
        FluentTheme now = context.Theme.Get();
        VirtualListState list = context.List;
        Element ring = Show(context.Model.Busy, () =>
            Fluent.ProgressRing(Signal.Create<double?>(null), size: ProgressRingSize.Large).Absolute(left: 0, top: 0)
        );
        Element arrow = Column(Icon(FluentIcons.ArrowDown20Regular, 20, now.Colors.ColorBrandForeground1))
            .AlignItems(AlignItems.Center)
            .JustifyContent(JustifyContent.Center)
            .Width(36)
            .Height(36);
        Element badge = Show(Computed.Create(() => list.AddedBelow.Get() > 0), () => Fluent.InfoBadge(list.AddedBelow).Absolute(right: -4, top: -4));
        return Button(Column(ring, arrow, badge).Width(36).Height(36), list.ScrollToEnd)
            .Width(36)
            .Height(36)
            .CornerRadius(18)
            .Background(Computed.Create<Paint>(() => context.Theme.Get().Colors.ColorNeutralBackground1))
            .Shadow(now.Shadows.Shadow8.Key)
            .Accessible(Computed.Create(() => new AccessibilityInfo { Name = ScrollDownName(list.AddedBelow.Get()) }))
            .TestId("scroll-down");
    }

    // The message field, the files the next message carries, the attach button, and the send button, which is the stop button while
    // an answer is written. Editing the last message shows a line over the field with a button that leaves it.
    private static Element Composer(ChatContext context)
    {
        ChatModel model = context.Model;

        // A sent message goes to the end of the list, also when it was scrolled up (row CT1b: ScrollToEnd after sending).
        void Send()
        {
            if (model.Send() is not null)
            {
                context.List.ScrollToEnd();
                context.Announcer?.Announce(WritingAnnouncement);
            }
        }

        Element editing = Show(Computed.Create(() => model.Editing.Get() is not null), () =>
            Row(
                    Text("Editing your message").FlexGrow(1),
                    Fluent.Button(Text("Cancel"), model.CancelEdit, ButtonAppearance.Subtle, size: ButtonSize.Small)
                )
                .AlignItems(AlignItems.Center)
        );
        Element pending = Rebuilt(model.Pending, files => AttachmentList(context, files));
        Element field = Fluent
            .TextField(model.Draft, new TextFieldOptions { Placeholder = "Message", OnSubmit = _ => Send() })
            .FlexGrow(1)
            .TestId("message");
        Element attach = Fluent.IconButton(FluentIcons.Attach20Regular, "Attach", model.Attach, ButtonAppearance.Subtle);
        Element send = Show(
            model.Busy,
            () => Fluent.IconButton(FluentIcons.Stop20Filled, "Stop", model.Stop, ButtonAppearance.Subtle),
            () => Fluent.IconButton(FluentIcons.Send20Filled, "Send", Send, ButtonAppearance.Subtle)
        );
        return Column(editing, pending, Row(field, attach, send).Gap(4).AlignItems(AlignItems.Center)).Gap(8).Padding(16, 8, 16, 16);
    }

    // The dialog of a picture: its file's name as the title, the button that closes it, and the picture. Escape, the button, and a
    // press outside close it.
    private static Element PictureDialog(Attachment? file, Signal<bool> open)
    {
        if (file is null)
        {
            return Column();
        }

        Element close = Fluent.IconButton(FluentIcons.Dismiss20Regular, "Close", () => open.Set(false), ButtonAppearance.Subtle);
        return Column(Row(DialogTitle(Text(file.Name)).FlexGrow(1), close).AlignItems(AlignItems.Center), Picture(file).Width(480).Height(300))
            .Gap(12);
    }

    // What the rows read: the model, the theme, the announcer, the list's state, and what opens a picture.
    private sealed record ChatContext(
        ChatModel Model,
        IReadOnlySignal<FluentTheme> Theme,
        IAnnouncer? Announcer,
        VirtualListState List,
        Action<Attachment> View
    );
}
