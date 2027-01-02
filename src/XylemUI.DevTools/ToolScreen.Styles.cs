using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI;

// The values that are tried from the window (design §12.6, "画面で値を試す"): the group "Style" and the list "Changes"; and the tabs of the
// details.
internal sealed partial class ToolScreen
{
    private const float NameWidth = 140;

    private readonly StyleEditor _styles = new(tried);
    private readonly Signal<string> _tab = Signal.Create("values");
    private readonly Signal<int> _changeCount = Signal.Create(0);
    private readonly Signal<IReadOnlyList<ToolChange>> _changes = Signal.Create<IReadOnlyList<ToolChange>>([]);

    /// <summary>
    /// Gets the group "Style".
    /// </summary>
    internal StyleEditor Styles => _styles;

    /// <summary>
    /// Gets the list "Changes".
    /// </summary>
    internal IReadOnlyList<ToolChange> Changes => _changes.Peek();

    private static Element SmallButton(string text, string name, Action onClick) =>
        Fluent
            .Button(Elements.Text(text), onClick, ButtonAppearance.Subtle, size: ButtonSize.Small)
            .Accessible(new AccessibilityInfo { Name = name });

    /// <summary>
    /// Reads a signal without depending on it.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="signal">The signal.</param>
    /// <returns>Its value.</returns>
    internal static T Untracked<T>(IReadOnlySignal<T> signal)
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            return signal.Get();
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }

    // Whoever tried or took away a value: this window, the terminal, or an AI.
    private void TriedChanged() => ReadSoon();

    private void ShowChanges()
    {
        List<ToolChange> changes = ToolChange.Of(tried);
        if (!_changes.Peek().SequenceEqual(changes))
        {
            _changes.Set(changes);
        }

        _changeCount.Set(tried.Values().Count);
    }

    private void Undo(TriedValue value)
    {
        tried.Remove(value);
        ReactiveRuntime.Batch(ShowSelected);
    }

    private void UndoAll()
    {
        IReadOnlyList<TriedValue> all = tried.Snapshot();
        for (int i = all.Count - 1; i >= 0; i--)
        {
            tried.Remove(all[i]);
        }

        tried.ForgetDropped();
        ReactiveRuntime.Batch(ShowSelected);
    }

    private void Copy(string code)
    {
        bool copied = _clipboard?.SetText(code) ?? false;
        _core?.Announcer.Announce(copied ? "Copied." : "The clipboard did not take the code.");
    }

    // The part of a change: shown in the tree also when it is one that XylemUI made.
    private void SelectPart(ToolChange change) => _ = ShowPart(change.Value.Window, change.Node);

    // Selects a part in the tree, also one that XylemUI made; false when it is gone.
    private bool ShowPart(InspectedWindow window, NodeHandle node)
    {
        if (window.Core.IsClosed || !window.Core.Tree.Nodes.IsAlive(node))
        {
            return false;
        }

        if (window.Core.Tree.KnowsAppParts && !window.Core.Tree.IsMadeByApp(node))
        {
            _library.Set(true);
        }

        Read();
        Select(window, node);
        return true;
    }

    // The button is pressed in the reactive flow; what it does to the app is done after it.
    private Action Later(Action action) => () => Post(action);

    private Element DetailsPane(IReadOnlySignal<Color> quiet) =>
        Column(
                Fluent
                    .TabStrip(
                        Signal.Create<IReadOnlyList<string>>(["values", "changes", "redraws"]),
                        static tab => tab,
                        _tab,
                        look => Elements.Text(() => TabText(look.Item.Get())),
                        size: TabSize.Small
                    )
                    .Accessible(new AccessibilityInfo { Name = "Details" })
                    .TestId("tabs"),
                Show(Computed.Create(() => _tab.Get() == "values"), () => ValuesPane(quiet).FlexGrow(1).FlexShrink(1).MinHeight(0)),
                Show(Computed.Create(() => _tab.Get() == "changes"), () => ChangesPane(quiet).FlexGrow(1).FlexShrink(1).MinHeight(0)),
                Show(Computed.Create(() => _tab.Get() == "redraws"), () => RedrawsPane(quiet).FlexGrow(1).FlexShrink(1).MinHeight(0))
            )
            .WidthFraction(1)
            .HeightFraction(1);

    private string TabText(string tab) =>
        tab == "values" ? "Values"
        : tab == "redraws" ? "Redraws"
        : _changeCount.Get() is > 0 and var count ? string.Create(CultureInfo.InvariantCulture, $"Changes ({count})")
        : "Changes";

    private Element StyleGroup(IReadOnlySignal<Color> quiet)
    {
        // The state is chosen in the window; the values of its look come in the place of the others.
        _ = Effect.Create(() =>
        {
            _ = _styles.State.Get();
            Post(() => ReactiveRuntime.Batch(ShowSelected));
        });
        return Column(
                Elements.Text("Style").FontWeight(new FontWeight(600)),
                Row(
                        Fluent
                            .TabStrip(
                                Signal.Create<IReadOnlyList<PseudoState>>([
                                    PseudoState.None,
                                    .. StyleValues.OfStates.Select(static look => look.State),
                                ]),
                                static state => state,
                                _styles.State,
                                static look => Elements.Text(() => look.Item.Get() is PseudoState.None ? "Normal" : look.Item.Get().ToString()),
                                size: TabSize.Small
                            )
                            .Accessible(new AccessibilityInfo { Name = "State" })
                            .TestId("states"),
                        Fluent
                            .Checkbox(Elements.Text("All parts of this line"), _styles.ForAll)
                            .Disabled(Computed.Create(() => !_styles.KnowsLine.Get()))
                            .TestId("all")
                    )
                    .Gap(8)
                    .AlignItems(AlignItems.Center),
                Column().For(_styles.Entries, static entry => (entry.State, entry.Value.Name), entry => StyleLine(Untracked(entry), quiet)).Gap(2)
            )
            .Gap(4)
            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Style" })
            .TestId("style");
    }

    private Element StyleLine(StyleEntry entry, IReadOnlySignal<Color> quiet)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        _ = Effect.Create(() =>
        {
            if (entry.Text.Get() != entry.Known)
            {
                Post(() => _styles.Type(entry));
            }
        });
        return Fluent
            .Field(
                Elements
                    .Text(entry.Value.Name)
                    .Foreground(Computed.Create(() => entry.IsTried.Get() ? theme.Get().Colors.ColorNeutralForeground1 : quiet.Get()))
                    .Width(NameWidth),
                () => Fluent.TextField(entry.Text, new TextFieldOptions { OnSubmit = _ => Post(_styles.End) }).TestId("style-" + entry.Value.Name),
                new FieldOptions
                {
                    Message = Computed.Create<FieldMessage?>(() =>
                        entry.Problem.Get() is { } problem ? new FieldMessage(FieldMessageKind.Error, problem) : null
                    ),
                },
                FieldOrientation.Horizontal,
                FieldSize.Small
            )
            .On(KeyEventKind.Down, EventPhase.Capture, (in KeyEvent e) =>
            {
                if (e.Key == Key.Escape && _styles.Cancel(entry))
                {
                    e.StopPropagation();
                }
            })
            .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => Post(_styles.End));
    }

    private Element ChangesPane(IReadOnlySignal<Color> quiet)
    {
        IReadOnlySignal<bool> isEmpty = Computed.Create(() => _changes.Get().Count == 0);
        return Column(
                Row(
                        Fluent.Button(Elements.Text("Undo all"), Later(UndoAll), size: ButtonSize.Small).Disabled(isEmpty).TestId("undo-all"),
                        Fluent
                            .Button(Elements.Text("Copy all as code"), Later(() => Copy(ToolChange.CodeOf(Changes))), size: ButtonSize.Small)
                            .Disabled(Computed.Create(() => _changeCount.Get() == 0))
                            .TestId("copy-all")
                    )
                    .Gap(8),
                Show(isEmpty, () => Elements.Text("No value is tried.").Foreground(quiet).TestId("no-changes")),
                ScrollView(
                        Column()
                            .For(_changes, static change => change.Key, change => ChangeLine(change, quiet))
                            .Gap(2)
                            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Changes" })
                    )
                    .ScrollBars(Fluent.ScrollBarOptions())
                    .FlexGrow(1)
                    .FlexShrink(1)
                    .MinHeight(0)
                    .TestId("changes")
            )
            .Gap(8)
            .Padding(Inset, 8, Inset, 0);
    }

    private Element ChangeLine(IReadOnlySignal<ToolChange> change, IReadOnlySignal<Color> quiet)
    {
        ToolChange first = Untracked(change);
        Element text = Elements.Text(() => change.Get().Text).TextTrimming(TextTrimming.End);
        if (first.IsPart)
        {
            return Row(
                    Fluent
                        .HyperlinkButton(text, Later(() => SelectPart(Untracked(change))))
                        .Disabled(Computed.Create(() => change.Get().Node.IsNone))
                        .FlexShrink(1)
                        .MinWidth(0)
                        .Margin(-Inset, 0, 0, 0),
                    Elements.Text(() => ToolChange.PlaceOf(change.Get().Value) ?? string.Empty).Foreground(quiet).FlexShrink(0)
                )
                .Gap(8)
                .AlignItems(AlignItems.Center);
        }

        if (first.Code.Length == 0)
        {
            return text.Foreground(quiet);
        }

        return Row(
                text.FlexGrow(1).FlexShrink(1).MinWidth(0),
                SmallButton("Undo", "Undo " + first.Value.Value.Name, Later(() => Undo(Untracked(change).Value))).FlexShrink(0),
                SmallButton("Copy", "Copy " + first.Value.Value.Name, Later(() => Copy(Untracked(change).Code))).FlexShrink(0)
            )
            .Gap(4)
            .Padding(16, 0, 0, 0)
            .AlignItems(AlignItems.Center);
    }
}
