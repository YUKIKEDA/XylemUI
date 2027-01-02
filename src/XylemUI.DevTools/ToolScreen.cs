using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI;

/// <summary>
/// The window of the developer tools (design §12.6, "画面"): the parts of the app's open windows as a tree, the search, and the values
/// and the line of code of the part that is selected. It reads the app at the end of the app's frames, at most five times a second.
/// </summary>
/// <param name="windows">Returns the app's open windows.</param>
/// <param name="dispatcher">The queue of the UI thread.</param>
/// <param name="editors">What starts the editor.</param>
/// <param name="folder">The folder the window's place is kept in.</param>
/// <param name="tried">The values that are tried on the app, also by the commands.</param>
/// <param name="recordingTime">The clock of the recordings, the one the commands' recordings have.</param>
internal sealed partial class ToolScreen(
    Func<IReadOnlyList<InspectedWindow>> windows,
    UiDispatcher dispatcher,
    IEditorPrograms editors,
    string folder,
    TriedParts tried,
    TimeProvider recordingTime
)
{
    // The space at the sides of the values, as wide as the padding of a hyperlink button: the link's text starts where the others do.
    private const float Inset = 12;

    /// <summary>
    /// The shortest time between two readings of the app.
    /// </summary>
    internal static readonly TimeSpan Period = TimeSpan.FromMilliseconds(200);

    private readonly PartTree _parts = new();
    private readonly SelectionModel<PartRow> _selection = new(SelectionMode.Single);
    private readonly Signal<bool> _library = Signal.Create(false);
    private readonly Signal<bool> _tellsParts = Signal.Create(true);
    private readonly Signal<string> _key = Signal.Create(string.Empty);
    private readonly Signal<string> _found = Signal.Create(string.Empty);
    private readonly Signal<string> _message = Signal.Create(string.Empty);
    private readonly Signal<string> _label = Signal.Create(string.Empty);
    private readonly Signal<ChangePlace?> _place = Signal.Create<ChangePlace?>(null);
    private readonly Signal<IReadOnlyList<(string Path, int Level, string Name, string Text)>> _values = Signal.Create<
        IReadOnlyList<(string Path, int Level, string Name, string Text)>
    >([]);

    // Raised by each reading: the rows that the tree shows read their texts again.
    private readonly Signal<int> _readings = Signal.Create(0);

    private readonly AccessibilityReader _accessibility = new();
    private readonly Signal<bool> _picks = Signal.Create(false);
    private readonly Signal<bool> _keeps = Signal.Create(false);

    private WindowCore? _core;
    private PartPicker? _picker;
    private IClipboard? _clipboard;
    private Element _tree;
    private TimeProvider _time = TimeProvider.System;
    private ITimer? _timer;
    private long _last;
    private bool _waits;
    private bool _treeChanged;

    // The part that is selected, how to find it again, and whether it is gone.
    private PartRow? _selected;
    private PartPath? _path;

    /// <summary>
    /// Raised when the window has closed.
    /// </summary>
    public event Action? Closed;

    /// <summary>
    /// Gets the window's core; <see langword="null"/> before it opens.
    /// </summary>
    internal WindowCore? Core => _core;

    /// <summary>
    /// Gets the tree.
    /// </summary>
    internal PartTree Parts => _parts;

    /// <summary>
    /// Gets the row of the part that is selected, whose node may be gone.
    /// </summary>
    internal PartRow? Selected => _selected;

    /// <summary>
    /// Gets what is on the app's windows.
    /// </summary>
    internal PartPicker Picker => _picker ??= new PartPicker(windows, _parts.Nearest, Picked);

    /// <summary>
    /// Gets the values shown.
    /// </summary>
    internal IReadOnlyList<(string Path, int Level, string Name, string Text)> Values => _values.Peek();

    /// <summary>
    /// Gets the number of times the app was read.
    /// </summary>
    internal int Readings => _readings.Peek();

    /// <summary>
    /// Opens the window, with the part that has the app's focus selected, or else the window that got the key.
    /// </summary>
    /// <param name="from">The window that got the key.</param>
    public void Open(InspectedWindow from)
    {
        UiTree app = from.Core.Tree;
        _time = from.Core.UiWindow.Time;
        tried.Changed += TriedChanged;
        Read();
        Follow();
        NodeHandle focused = from.Core.UiWindow.Focus.Focused;
        Select(from, app.Nodes.IsAlive(focused) ? focused : from.Core.RootNode);
        WindowPlacement? place = ToolPlacement.Read(folder);
        var options = new WindowOptions("XylemUI DevTools", place?.Width ?? 1000, place?.Height ?? 700)
        {
            Position = place?.Position,
            State = place?.State ?? WindowState.Normal,
            SupportedLocales = [CldrLocales.En],
            ResolveLocale = static (_, supported) => supported[0],
        };
        try
        {
            _core = AppCore.Current!.OpenToolWindow(new ToolWindow(Root, FluentRoot.Wrap, options, Closing));
        }
        catch
        {
            Stop();
            throw;
        }

        if (_core.IsClosed)
        {
            Stop();
            return;
        }

        _core.Closed += (_, _) => Stop();
        ScrollToSelected();
    }

    /// <summary>
    /// Closes the window.
    /// </summary>
    public void Close()
    {
        if (_core is { } core)
        {
            AppCore.Current?.CloseToolWindow(core);
        }
    }

    /// <summary>
    /// The app has opened or closed a window.
    /// </summary>
    public void WindowsChanged()
    {
        Follow();
        Picker.WindowsChanged();
        KeepPopups(_keeps.Peek());
        _treeChanged = true;
        ReadSoon();
    }

    /// <summary>
    /// Starts picking a part in the app's windows, or ends it without one.
    /// </summary>
    /// <param name="picks">Whether to pick.</param>
    internal void Pick(bool picks)
    {
        if (picks)
        {
            Picker.Start();
        }
        else
        {
            Picker.Stop();
        }
    }

    /// <summary>
    /// Selects the next part that has the test ID or the text searched for, in the order of <c>find_all</c>, window after window.
    /// </summary>
    internal void FindNext()
    {
        var found = new List<(InspectedWindow Window, NodeHandle Node)>();
        string key = _key.Peek();
        if (key.Length == 0)
        {
            _found.Set(string.Empty);
            return;
        }

        foreach (InspectedWindow window in windows())
        {
            found.AddRange(TreeSearch.FindAll(window.Core.Tree, window.Core.RootNode, key).Select(element => (window, element.Node)));
        }

        if (found.Count == 0)
        {
            TellFound("No part", null);
            return;
        }

        int next = (found.FindIndex(part => _selected is { } row && part.Window == row.Window && part.Node == row.Node) + 1) % found.Count;
        (InspectedWindow at, NodeHandle node) = found[next];
        if (at.Core.Tree.KnowsAppParts && !at.Core.Tree.IsMadeByApp(node))
        {
            _library.Set(true);
        }

        Read();
        Select(at, node);
        TellFound(string.Create(CultureInfo.InvariantCulture, $"{next + 1} of {found.Count}"), _selected);
    }

    /// <summary>
    /// Opens the line that made the selected part in an editor, or puts it in the clipboard and says so.
    /// </summary>
    internal void OpenPlace() => OpenPlace(_place.Peek(), _message);

    // A line of the app's code in an editor, or in the clipboard; what happened goes to the message.
    private void OpenPlace(ChangePlace? at, Signal<string> message)
    {
        if (at is not { File: { } file } place)
        {
            return;
        }

        if (EditorLauncher.Open(editors, file, place.Line) is not { } reason)
        {
            message.Set(string.Empty);
            return;
        }

        string where = string.Create(CultureInfo.InvariantCulture, $"{file}:{place.Line}");
        bool copied = _clipboard?.SetText(where) ?? false;
        message.Set(reason + (copied ? " Copied " : " The clipboard did not take ") + where + ".");
    }

    /// <summary>
    /// Reads the app after a change: its trees when one was laid out, and the values of the selected part.
    /// </summary>
    internal void ReadAgain()
    {
        _waits = false;
        if (_core is not { IsClosed: false })
        {
            return;
        }

        if (_treeChanged)
        {
            Read();
            FindSelected();
        }

        ReactiveRuntime.Batch(ShowSelected);
        _last = _time.GetTimestamp();
    }

    // Shown beside the field, which keeps the focus; so a screen reader is told, and which part the tree has selected.
    private void TellFound(string result, PartRow? part)
    {
        _found.Set(result);
        _core?.Announcer.Announce(part is null ? result : result + ", " + PartValues.LabelOf(part));
    }

    private void Closing(WindowPlacement placement) =>
        ToolPlacement.Write(folder, placement.State == WindowState.Maximized ? placement : placement with { State = WindowState.Normal });

    // A part of the app was pressed while it is picked. The tools' window comes to the front without the keyboard, so that a menu the part
    // is in stays open; while the picking goes on it stays where it is.
    private void Picked(InspectedWindow window, NodeHandle node, bool goesOn) =>
        Post(() =>
        {
            if (_core is not { IsClosed: false } core || window.Core.IsClosed || !window.Core.Tree.Nodes.IsAlive(node))
            {
                return;
            }

            Read();
            Select(window, node);
            if (!goesOn)
            {
                core.Window.BringToFront();
            }
        });

    private void ToldToPick() => Pick(_picks.Peek());

    private void KeepPopups(bool keeps)
    {
        foreach (InspectedWindow window in windows())
        {
            window.Core.UiWindow.Popups.KeepsOpen = keeps;
        }
    }

    private void Stop()
    {
        StopRecording();
        Picker.Close();
        LeaveOverlay();
        KeepPopups(false);
        tried.Changed -= TriedChanged;
        _timer?.Dispose();
        _timer = null;
        foreach (InspectedWindow window in windows())
        {
            if (window.Core.Frames.Log is { } log)
            {
                log.Ended = null;
            }
        }

        _accessibility.Stop();
        Closed?.Invoke();
        Closed = null;
    }

    private void Follow()
    {
        foreach (InspectedWindow window in windows())
        {
            if (window.Core.Frames.Log is { } log)
            {
                log.Ended = FrameEnded;
            }
        }
    }

    // Every change of a tree lays it out; a frame that only draws can change a value.
    private void FrameEnded(bool drawn, int layouts)
    {
        _treeChanged |= layouts > 0;
        if (drawn || layouts > 0)
        {
            ReadSoon();
        }
    }

    private void ReadSoon()
    {
        if (_waits)
        {
            return;
        }

        _waits = true;
        TimeSpan rest = Period - _time.GetElapsedTime(_last);
        if (rest <= TimeSpan.Zero)
        {
            Post(ReadAgain);
            return;
        }

        _timer ??= _time.CreateTimer(
            static state => ((ToolScreen)state!).Post(((ToolScreen)state).ReadAgain),
            this,
            Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan
        );
        _ = _timer.Change(rest, Timeout.InfiniteTimeSpan);
    }

    // Out of what runs now, and not as work of the app.
    private void Post(Action action) => dispatcher.PostCallback(static state => ((Action)state!)(), action, batched: false, fromTools: true);

    private void Read()
    {
        _treeChanged = false;
        IReadOnlyList<InspectedWindow> open = windows();
        foreach (InspectedWindow window in open)
        {
            _accessibility.Read(window);
        }

        ReactiveRuntime.Batch(() =>
        {
            _tellsParts.Set(PartTree.TellsParts(open));
            _parts.Read(open, _library.Peek());
            _readings.Set(_readings.Peek() + 1);
        });
        _last = _time.GetTimestamp();
    }

    // The selected part after the tree changed: the row of its node, or of the nearest shown one when the row is hidden; and when the
    // node is gone, the part that has its place now, which may come later.
    private void FindSelected()
    {
        if (_selected is not { } row)
        {
            return;
        }

        if (row.IsAlive)
        {
            // Where it is now: the siblings before it may have gone since.
            _path = row.Window.Core.Tree.PathOf(row.Node) ?? _path;
            if (_parts.Nearest(row.Window, row.Node) is { } shown && shown != row)
            {
                Select(shown.Window, shown.Node);
            }

            return;
        }

        if (!row.Window.Core.IsClosed && _path is { } path && row.Window.Core.Tree.Find(row.Window.Core.UiWindow, path) is { IsNone: false } node)
        {
            Select(row.Window, node);
        }
    }

    private void Select(InspectedWindow window, NodeHandle node)
    {
        if (_parts.Nearest(window, node) is not { } row)
        {
            return;
        }

        _parts.Reveal(row);
        _selection.Select(row);
        Take(row);
        ScrollToSelected();
    }

    private void Take(PartRow row)
    {
        _selected = row;
        _path = row.Window.Core.Tree.PathOf(row.Node);
        _message.Set(string.Empty);
        ReactiveRuntime.Batch(ShowSelected);
        Picker.Show(row);
    }

    private void ShowSelected()
    {
        ShowChanges();
        ShowFrames();
        _styles.Show(_selected);
        if (_selected is not { } row)
        {
            return;
        }

        if (!row.IsAlive)
        {
            _message.Set("The part is gone.");
            _place.Set(null);
            _values.Set([]);
            return;
        }

        UiTree tree = row.Window.Core.Tree;
        List<(string Path, int Level, string Name, string Text)> values = PartValues.Of(row.Window.Core.UiWindow, row.Node);
        if (!_values.Peek().SequenceEqual(values))
        {
            _values.Set(values);
        }

        _label.Set(PartValues.LabelOf(row));
        _place.Set(tree.PlaceOf(row.Node));
    }

    // After the tree has its new rows: the effects of a batch have run by then.
    private void ScrollToSelected()
    {
        if (_core is null)
        {
            return;
        }

        Post(() =>
        {
            if (_core is { IsClosed: false } core && _selected is { } row && _parts.IndexOf(row) is >= 0 and var index)
            {
                IVirtualHost? rows = core.Tree.VirtualHostOf(_tree.Node);
                if (rows is not null && index < rows.Count)
                {
                    rows.ScrollToIndex(index, ScrollAlign.Nearest);
                }
            }
        });
    }

    private Element Root()
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.Current.Use();
        _ = Clipboard.Current.TryUse(out _clipboard);
        IReadOnlySignal<Color> quiet = Computed.Create(() => theme.Get().Colors.ColorNeutralForeground3);
        _tree = Fluent
            .Tree(
                _parts.Roots,
                static row => row,
                static row => row.Children,
                static row => row.Children.Get().Count > 0,
                _parts.Expanded,
                _selection,
                PartValues.LabelOf,
                look => Elements.Text(() => LabelOf(look.Item.Get())).TextTrimming(TextTrimming.End)
            )
            .Accessible(new AccessibilityInfo { Name = "Parts" })
            .TestId("parts");

        // What the user selects; the tools' own selections are taken already.
        _ = Effect.Create(() =>
        {
            _ = _selection.Count;
            if (_selection.TryGetAnchor(out PartRow row) && row != _selected && _selection.IsSelected(row) && row.IsAlive)
            {
                Take(row);
            }
        });

        // The button is down while a part is picked, however that started and ended.
        _ = Effect.Create(() => _picks.Set(Picker.Picking.Get()));

        Signal<IReadOnlyList<string>> panes = Signal.Create<IReadOnlyList<string>>(["parts", "values"]);
        Element split = Fluent.SplitView(
            panes,
            static pane => pane,
            static pane => new SplitPane(Signal.Create(1d)) { Minimum = 160, Name = pane == "parts" ? "Parts" : "Values" },
            pane => pane.Get() == "parts" ? _tree.WidthFraction(1).HeightFraction(1) : DetailsPane(quiet)
        );
        return Column(
                Row(
                        Fluent
                            .SearchField(_key, new SearchFieldOptions { Placeholder = "Test ID or text", OnSubmit = _ => Post(FindNext) })
                            .Accessible(new AccessibilityInfo { Name = "Search" })
                            .FlexGrow(1)
                            .TestId("search"),
                        Elements.Text(() => _found.Get()).Foreground(quiet).TestId("found"),
                        Fluent.ToggleButton(Elements.Text("Select in app"), _picks, () => Post(ToldToPick)).TestId("pick"),
                        Fluent.ToggleButton(Elements.Text("Keep popups open"), _keeps, () => KeepPopups(_keeps.Peek())).TestId("keep"),
                        Fluent
                            .ToggleButton(Elements.Text("Show library parts"), _library, () =>
                            {
                                _treeChanged = true;
                                Post(ReadAgain);
                            })
                            .Disabled(Computed.Create(() => !_tellsParts.Get()))
                            .TestId("library"),
                        OverlayButton()
                    )
                    .Gap(8)
                    .Padding(8)
                    .AlignItems(AlignItems.Center),
                WithGraph(split, quiet).FlexGrow(1).FlexShrink(1).MinHeight(0)
            )
            .WidthFraction(1)
            .HeightFraction(1);
    }

    private string LabelOf(PartRow row)
    {
        _ = _readings.Get();
        return PartValues.LabelOf(row);
    }

    private Element ValuesPane(IReadOnlySignal<Color> quiet)
    {
        IReadOnlySignal<bool> hasFile = Computed.Create(() => _place.Get()?.File is not null);
        IReadOnlySignal<bool> hasMessage = Computed.Create(() => _message.Get().Length > 0);
        Element lines = Column().For(_values, static line => line.Path, line => ValueLine(line, quiet));
        return Column(
                Elements.Text(() => _label.Get()).FontWeight(new FontWeight(600)).TextTrimming(TextTrimming.End).TestId("part"),
                Show(hasFile, () =>
                    Fluent
                        .HyperlinkButton(Elements.Text(() => PlaceText(_place.Get())), () => Post(() => OpenPlace()))
                        .AlignSelf(AlignItems.FlexStart)
                        .Margin(-Inset, 0, 0, 0)
                        .TestId("place")
                ),
                Elements.Text(() => _place.Get()?.Method ?? "Its line in the code is not known.").Foreground(quiet).TextTrimming(TextTrimming.End),
                Show(hasMessage, () =>
                    Elements.Text(() => _message.Get()).Accessible(new AccessibilityInfo { Live = SemanticsLive.Polite }).TestId("message")
                ),
                ScrollView(
                        Column(
                                StyleGroup(quiet),
                                Primitive.SelectionArea(lines).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "Values" })
                            )
                            .Gap(12)
                            .Padding(0, 8, 0, 0)
                    )
                    .ScrollBars(Fluent.ScrollBarOptions())
                    .FlexGrow(1)
                    .FlexShrink(1)
                    .MinHeight(0)
                    .TestId("values")
            )
            .Gap(4)
            .Padding(Inset, 8, Inset, 0)
            .WidthFraction(1)
            .HeightFraction(1);
    }

    private static Element ValueLine(IReadOnlySignal<(string Path, int Level, string Name, string Text)> line, IReadOnlySignal<Color> quiet)
    {
        Element row = Row(
                Elements.Text(() => line.Get().Name).Foreground(quiet).Width(140).FlexShrink(0),
                Elements.Text(() => line.Get().Text).FlexGrow(1).FlexShrink(1).MinWidth(0)
            )
            .Gap(8);
        _ = Effect.Create(() => row.Padding(line.Get().Level * 16, 2, 0, 2));
        return row;
    }

    // The file without its folders: the full path is what the editor and the clipboard get.
    private static string PlaceText(ChangePlace? place) =>
        place?.File is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(place.File)}:{place.Line}");
}
