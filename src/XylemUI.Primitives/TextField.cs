using System.Numerics;
using System.Text;
using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The text field (design §4.9).
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a text field (design §4.9): a box that holds a line of text, or many with <see cref="TextFieldOptions.Multiline"/>,
    /// that takes the focus, the typing, the keys of Windows' text fields (moves by cluster, word, line, and page; deletion; Control+A,
    /// C, X, V, Z, Y), the pointer's selection (a click, a double click for a word, a triple click for all or a paragraph, a drag),
    /// and the clipboard, and scrolls to keep the caret in view. It draws its selection and its caret over the text, and no
    /// background or border.
    /// </summary>
    /// <param name="text">The text, written both ways: an edit writes it, and a write from the app moves the caret to the end and
    /// forgets the undo.</param>
    /// <param name="options">What the field does beyond holding text; <see langword="null"/> for a field of one line with none.</param>
    /// <returns>The field.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element TextField(Signal<string> text, TextFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new TextFieldState(text, options ?? new TextFieldOptions()).Build();
    }

    // One text field: its editor, the nodes that show it, and the caret's blink.
    private sealed class TextFieldState(Signal<string> text, TextFieldOptions options) : ITextInputClient, IKeptNodeState
    {
        private const char Bullet = '●';

        private readonly TextEditor _editor = new(options.Multiline)
        {
            MaxLength = options.MaxLength,
            Password = options.Password,
            Formatters = options.Formatters,
        };

        // The decorations the app's decorator wrote at the last write of the text, in the shown text's positions (design §13.1,
        // "飾りの口"); null for a field with no decorator.
        private readonly TextDecorations? _decorations = options.Decorate is null ? null : new TextDecorations();

        private readonly Signal<int> _version = Signal.Create(0);
        private readonly ScrollState _scroll = new();

        // The field that wraps this one, which runs its validation before the text is sent (design §13.1, "`Form` の外の `Field`").
        private readonly FieldContext? _wrapping = FieldContext.Current.Use();
        private readonly SendOrPostCallback _tick = static state => ((TextFieldState)state!).Blink();
        private UiTree _tree = null!;
        private IClipboard? _clipboard;
        private NodeHandle _field;
        private NodeHandle _leaf;
        private NodeHandle _content;
        private NodeHandle _caret;
        private NodeHandle _placeholder;

        // The placeholder's text, which a theme's look colors; none for a field with no placeholder.
        private Element _placeholderText;
        private ITimer? _timer;
        private SynchronizationContext? _ui;
        private bool _caretShown = true;
        private TimeSpan _shownAt;
        private bool _textShown;

        // The caret's box the field last scrolled to show, in the content's coordinates; null while no caret is drawn.
        private Rect? _revealed;
        private bool _writing;

        // Whether the caret stands beside the character before it, where the direction changes and the two characters around it are
        // apart on the screen (design §4.2, "キャレット"): after an edit and a move forward. After a move back it stands beside the
        // one after it, and after a press beside the character pressed.
        private bool _besideBefore = true;

        // The version of the text signal after the field's own last write: an effect run that finds it is not an app's write.
        private ulong? _ownVersion;

        // The version of the text signal the field last read, which a write since then has changed.
        private ulong? _takenVersion;

        private bool _appWrite;
        private float? _preferredX;

        // The tops and heights of the leaf's lines, for the layout they were stacked for.
        private float[] _tops = [];
        private float[] _heights = [];
        private object? _topsOf;
        private float _topsWidth;
        private int _topsEdits;
        private int _topsCount;

        // The count of the edits to the text, which a move of the caret or the selection does not change: the lines' tops are
        // stacked again only after an edit.
        private int _edits;

        // What a press and a drag select: by cluster, by word (a double click), or by line or all (a triple click), from the anchor
        // range the press made.
        private int _dragUnit;
        private TextSelection _dragStart;
        private bool _dragging;

        // The display text of a hidden text, and where each of its clusters starts in the text.
        private string _shown = string.Empty;
        private int[] _clusterStarts = [];

        // The composition of the OS's input method (design §4.7): its range in the text, its clauses with their looks, and the text
        // and the selection it started from, which its commit is recorded against as one undo.
        private (int Start, int End)? _composition;
        private ImeAttributeRun[] _clauses = [];
        private SpanStyle[] _clauseLooks = [];
        private int _clauseCount;
        private string _composeBase = string.Empty;
        private TextSelection _composeBaseSelection;

        // What the input method knows of the field, to tell it what changed without it: the text and the selection it saw last, and
        // where the text was on the screen. A change the input method made itself is not told back.
        private string _known = string.Empty;
        private TextSelection _knownSelection;
        private Vector2 _knownOrigin = new(float.NaN);
        private bool _fromInputMethod;
        private bool _layoutOwed;

        // The context menu, and the commands it was last opened with.
        private ContextMenuHost? _menu;

        // Counts the edits and the moves, for the computations that asked what the field can take (Can); made when one first asks.
        private Signal<int>? _canEpoch;

        private bool Focused => _tree.Nodes.IsAlive(_field) && (_tree.Nodes.GetRef(_field).Pseudo & PseudoState.Focused) != 0;

        // Whether the text shows as bullets: a password field's, unless its part shows it (design §13.1, "パスワードの欄"). Shown, it
        // is still a password: it is not copied or cut, the input method stays off, and assistive technology reads no value.
        private bool Hidden => options.Password && !_textShown;

        private TextLeaf Leaf => _tree.Nodes.GetRef(_leaf).Text!;

        public Element Build()
        {
            // A field's text and its placeholder are not trimmed, whatever the containers above give (design §4.13, "Inheritance").
            // The direction of a password would tell the language it is in (design §4.2, "伏せた欄").
            Element leaf = Ordered(
                Elements.Text(Write).TextTrimming(TextTrimming.None),
                options.Password ? TextReadingOrder.Layout : options.ReadingOrder
            );
            _tree = leaf.Tree!;
            _ = Clipboard.Current.TryUseInside(out _clipboard);
            _leaf = leaf.Node;

            // Nothing shows that the length limit dropped what was typed, so it is announced (row AX5).
            if (
                options.MaxLength is not null
                && BurstAnnouncer.Use(_tree, AnnouncePriority.Normal, static strings => strings.TextLimitReachedMessage) is { } limited
            )
            {
                _editor.OverLimit = limited.Changed;
            }

            Element caret = Box().Draw(DrawCaret);
            _caret = caret.Node;
            _tree.SetStyle(_caret, Layer());

            // The text and the placeholder share a box in the field's flow, inside the field's padding, at least as wide as the field
            // so that the placeholder has the field's width to wrap in.
            Element content =
                options.Placeholder is { } placeholder
                    ? Container(leaf, PlaceholderOf(Ordered(Elements.Text(placeholder).TextTrimming(TextTrimming.None), options.ReadingOrder)))
                : options.PlaceholderSource is { } source
                    ? Container(leaf, PlaceholderOf(Ordered(Elements.Text(source).TextTrimming(TextTrimming.None), options.ReadingOrder)))
                : Container(leaf);
            _content = content.Node;

            // A field's text has the field's own selection, and joins no selection area's (design §4.10).
            _tree.SetUnselectable(_content);
            _tree.SetStyle(_content, _tree.WrittenStyleOf(_content) with { FlexShrink = options.Multiline ? 1 : 0, MinWidth = Length.Percent(1) });
            Element field = Container(content, caret);
            _field = field.Node;

            // The caret at the end of a line has room inside the content, so that scrolling to it shows all of it (Flutter's
            // EditableText adds the caret's width the same way). One line keeps its width and scrolls sideways (design §4.9,
            // "Scrolling"). One line also grows to the content's width, so that a text shorter than the field is aligned in the
            // field's width and not in its own (design §4.12, "The width").
            float room = Math.Max(1, _tree.TextEditing.CaretWidth);
            _tree.SetStyle(
                _leaf,
                _tree.WrittenStyleOf(_leaf) with
                {
                    FlexGrow = options.Multiline ? 0 : 1,
                    FlexShrink = options.Multiline ? 1 : 0,
                    Padding = EdgeInsets.Px(0, 0, room, 0),
                }
            );
            if (!_placeholder.IsNone)
            {
                // The placeholder keeps the same room, so that it is aligned where the text is.
                _tree.SetStyle(_placeholder, _tree.WrittenStyleOf(_placeholder) with { Padding = EdgeInsets.Px(0, 0, room, 0) });
            }

            _ = field
                .Focusable()
                .Cursor(CursorKind.IBeam)
                .Overflow(XylemUI.Overflow.Hidden, options.Multiline ? XylemUI.Overflow.Scroll : XylemUI.Overflow.Hidden)
                .ScrollState(_scroll)
                .PartKeyContext(
                    options.Multiline ? PrimitiveKeyBindings.TextFieldContext + " " + PrimitiveKeyBindings.MultilineContext
                    : options.KeyContext is { } added ? PrimitiveKeyBindings.TextFieldContext + " " + added
                    : PrimitiveKeyBindings.TextFieldContext
                )
                .On(KeyEventKind.Down, EventPhase.Bubble, KeyDown)
                .On(KeyEventKind.Up, EventPhase.Bubble, KeyUp)
                .OnAction<MenuActions.OpenContextMenu>(AskMenu)
                .OnActionsOf<TextAction>(Act, Can)
                .OnTextInput(EventPhase.Bubble, TextInput)
                .On(PointerEventKind.Down, EventPhase.Bubble, PointerDown)
                .On(PointerEventKind.Move, EventPhase.Bubble, PointerMove)
                .On(PointerEventKind.Up, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, PointerCancel)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);

            // A field of many lines scrolls down with the wheel too, under its bar (design §13.1, "The parts that take scroll bars",
            // question 3 of the fifth PR of row B10).
            if (options.Multiline)
            {
                _ = field.ScrollBars(options.ScrollBars);
            }

            // A hot reload's rebuild gives the caret and the selection to the field at the same place (design §2.13, "フォーカス、キャレット、
            // スクロール").
            if (KeptSignals.IsActive)
            {
                HotReloadPlaces.Keep(_tree, _field, this);
            }

            // The field that shows the text being composed writes it to the app's TextEditing (design §4.7), and moves its atomic
            // ranges (design §13.1, "不可分の範囲の API").
            if (options.Editing is { } editing)
            {
                editing.Bind(_field, text);
                Scope.OnCleanup(() => editing.Unbind(_field));
                editing.Inserter = InsertAtomic;
                editing.ForgetUndo = _editor.ForgetUndo;
            }

            // A field of many lines is as high as its lines between its fewest and its most (design §13.1, "内容で伸びる複数行の欄"):
            // the leaf's height is held there, and the lines past the most overflow it, so that the field scrolls to them. One line
            // with no most is what a leaf is anyway.
            if (options.Multiline && (options.MinLines > 1 || options.MaxLines is not null))
            {
                _tree.SetTextLineLimits(_leaf, options.MinLines, options.MaxLines ?? 0);
            }

            _ = Effect.Create(() => TakeWrite(text.Get()));
            if (options.Editing is { } kept)
            {
                // After the field took its first text, whose reset would take away the ranges a field before it left.
                _editor.Ranges = kept.Ranges;
                _editor.RangesChanged = kept.RangesChanged;
            }

            if (options.Selection is { } shared)
            {
                _ = Effect.Create(() =>
                {
                    TextSelection value = shared.Get();
                    if (!_writing && value != _editor.Selection)
                    {
                        // The app's selection that holds text widens over each atomic range it cuts, as WinUI's TextSelection
                        // normalizes one (TextSelection.cpp, lines 458 to 469); a caret goes to the nearer end, as a press does (PR
                        // #1272's question B-2).
                        int forward =
                            value.IsCollapsed ? 0
                            : value.Caret > value.Anchor ? 1
                            : -1;
                        CommitComposition();
                        _editor.Select(value, -forward, forward);
                        Changed(selectionOnly: true);
                    }
                });
            }

            if (options.ContextMenu is { } menu)
            {
                _menu = new ContextMenuHost(_tree, _field, menu);
            }

            // A password field's part shows its text or hides it again: the leaf writes the text or its bullets, and the selection
            // follows the positions of what it shows.
            if (options.Password && options.Revealed is { } revealed)
            {
                _ = Effect.Create(() =>
                {
                    bool now = revealed.Get();
                    if (now == _textShown)
                    {
                        return;
                    }

                    _textShown = now;
                    _clusterStarts = [];
                    _version.Set(_version.Peek() + 1);
                    PaintSelection();
                    Invalidation.Invalidate(_tree, _caret, ChangeKind.Color);
                });
            }

            _tree.SetTextInputClient(_field, this);

            // A field is an edit to assistive technology, with its text as its value; a password field shows none (design §4.4.1). The
            // tree reads the text when it makes the node again, which a change of the text leaf marks: a keystroke makes no information.
            AccessibilityInfo edit =
                options.Password ? Roles.PasswordEdit
                : options.Multiline ? Roles.MultilineEdit
                : Roles.Edit;
            if (options.ReadOnly)
            {
                edit = edit with { PartStates = edit.PartStates | AccessibilityStates.ReadOnly };
            }

            if (options.Placeholder is { } hint)
            {
                edit = edit with { Placeholder = hint };
            }

            _tree.SetPartAccessibility(_field, edit);
            if (options.Placeholder is null && options.PlaceholderSource is { } changing)
            {
                // The placeholder that changes is written over what the field's part wrote since (its name, its states).
                _ = Effect.Create(() =>
                {
                    string hint = changing();
                    AccessibilityInfo now = _tree.PartAccessibilityOf(_field) ?? edit;
                    _tree.SetPartAccessibility(_field, now with { Placeholder = hint });
                });
            }

            if (options.DefaultName is { } named)
            {
                // The part's name, under the app's and a label's (design §4.4.1, "Folding on Windows"), written over what the field's
                // part wrote since; a change of the locale writes it again, a keystroke does not.
                _ = Effect.Create(() =>
                {
                    string name = named();
                    AccessibilityInfo now = _tree.PartAccessibilityOf(_field) ?? edit;
                    if (!string.Equals(now.Name, name, StringComparison.Ordinal))
                    {
                        _tree.SetPartAccessibility(_field, now with { Name = name });
                    }
                });
            }

            // Assistive technology's SetValue is a user's edit of the whole text: it passes the formatters, MaxLength among them, and a
            // field of one line keeps the first line (design §13.1, "編集の通り道"). The provider refuses it for a field that is
            // read-only or disabled (design §4.4.1).
            _tree.SetAccessibilityValueSetter(_field, value =>
            {
                CommitComposition();
                _ = Edit(_editor.SetValue(value, Now()));
            });
            if (!options.Password)
            {
                _tree.SetAccessibilityValue(_field, text);
            }

            Scope.OnCleanup(StopBlink);
            Scope.OnCleanup(() => text.TellsEqualWrites = false);
            options.FieldMade?.Invoke(field);
            if (options.Leading is null && options.Trailing is null && options.Dress is null)
            {
                return field;
            }

            Element frame = Framed(field);
            options.Dress?.Invoke(frame, field, _placeholderText);
            return frame;
        }

        // The field with its frames before and after the text, in a row that is the field's box (design §13.1, "欄の前後の付属物"),
        // as Avalonia's InnerLeftContent and InnerRightContent sit in the TextBox's border; a field a theme dresses is in the row also
        // with neither, so that the theme draws its box on the row in every case. The row takes no focus from a press: a
        // press on a frame gives the field the focus, unless it falls on a node there that takes the focus itself. A field around
        // this one relates to the edit, not to the row. Focus() on the row gives the field the focus, as Avalonia's AutoCompleteBox
        // passes its focus to its TextBox (AutoCompleteBox.cs lines 753 to 762).
        private Element Framed(Element field)
        {
            Element? before = options.Leading?.Invoke();
            Element? after = options.Trailing?.Invoke();
            _tree.SetStyle(_field, _tree.WrittenStyleOf(_field) with { FlexGrow = 1, MinWidth = Length.Px(0) });
            Element box =
                before is { } leading && after is { } trailing ? Row(leading, field, trailing)
                : before is { } only ? Row(only, field)
                : after is { } end ? Row(field, end)
                : Row(field);
            if (_wrapping is { CanAttach: true } wrapping)
            {
                wrapping.Attach(field);
            }

            NodeHandle row = box.Node;
            _tree.SetFocusTarget(row, _field);
            return box.KeepsFocusOnPress().On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => FramePressed(e, row));
        }

        // A left press on a frame: the field takes the focus, unless a node on the press's way below the row takes it itself.
        private void FramePressed(in PointerEvent e, NodeHandle row)
        {
            if (e.Button != PointerButton.Left)
            {
                return;
            }

            for (NodeHandle node = e.TargetNode; !node.IsNone && node != row; node = _tree.Nodes.GetRef(node).Parent)
            {
                if (node == _field || _tree.Focus.CanFocus(node))
                {
                    return;
                }
            }

            _ = _tree.Focus.Focus(_field);
        }

        // The app's InsertAtomic (design §13.1, "不可分の範囲の API"): an app's edit, which no candidate list opens on, in a group of
        // undo of its own.
        private void InsertAtomic(TextSelection range, string value, string after, object? tag)
        {
            CommitComposition();
            if (range.Start < 0 || range.End > _editor.Text.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(range), range, "The range replaced by an atomic range is inside the field's text.");
            }

            _appWrite = true;
            try
            {
                _editor.InsertAtomic(range.Start, range.End, value, after, tag, Now());
                _preferredX = null;
                Changed(selectionOnly: false);
            }
            finally
            {
                _appWrite = false;
            }
        }

        // The field's box and its content's: a row for one line, which keeps the text on one line and lets the leaf grow to the
        // field's width, or a column for many, which wraps it.
        private Element Container(params ReadOnlySpan<Element> children) => options.Multiline ? Column(children) : Row(children);

        // An absolute layer over its parent's padding box: the caret's over the field's, the placeholder's over the content's.
        private static LayoutStyle Layer() =>
            new()
            {
                Position = Position.Absolute,
                Inset = new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0)
                ),
            };

        // The placeholder: over the content's box, aligned as the text is, at half the opacity, while the text is empty.
        private Element PlaceholderOf(Element text)
        {
            Element shown = text.Opacity(0.5f);
            _placeholder = shown.Node;
            _placeholderText = shown;
            _tree.SetStyle(_placeholder, Layer() with { Hidden = _editor.Text.Length > 0 });
            return shown;
        }

        // The text the leaf shows, written again after each edit; the selection is the leaf's own (design §4.10, "Drawing").
        private void Write(ref NodeTextWriter writer)
        {
            _ = _version.Get();
            ReadOnlySpan<char> shown = Shown();
            if (options.Decorate is { } decorate)
            {
                WriteDecorated(ref writer, decorate, shown);
                return;
            }

            if (_composition is not { } composition || Hidden)
            {
                writer.Write(shown);
                return;
            }

            // The text being composed, each clause in its look, between the text before it and after it (design §4.7).
            int at = composition.Start;
            writer.Write(shown[..at]);
            for (int i = 0; i < _clauseCount; i++)
            {
                int start = Math.Clamp(composition.Start + _clauses[i].Start, at, composition.End);
                int end = Math.Clamp(composition.Start + _clauses[i].End, start, composition.End);
                writer.Write(shown[at..start]);
                using (writer.Style(_clauseLooks[i]))
                {
                    writer.Write(shown[start..end]);
                }

                at = end;
            }

            writer.Write(shown[at..]);
        }

        // The text with the app's decorations (design §13.1, "飾りの口"), computed here, when the field writes its text for the layout
        // (in the text node's effect, after each edit), from the committed text and the atomic ranges. While the input method
        // composes, they are computed from the text the composition started from, and then moved past the composition. The text is
        // written in segments between the decorations' ends, each segment in the looks over it in the order the decorator wrote
        // them, a clause's look innermost; the ghost texts go in before the text at their positions.
        private void WriteDecorated(ref NodeTextWriter writer, TextDecorator decorate, ReadOnlySpan<char> shown)
        {
            TextDecorations decorations = _decorations!;
            decorations.Clear();
            IReadOnlyList<AtomicRange> ranges = options.Editing?.AtomicRanges.Get() ?? [];
            string committed = _composition is null ? _editor.Text : _composeBase;
            var decorationWriter = new TextDecorationWriter(decorations, committed.Length);
            decorate(committed, ranges, ref decorationWriter);
            Span<int> starts = decorations.StyleStarts;
            Span<int> ends = decorations.StyleEnds;
            for (int i = 0; i < starts.Length; i++)
            {
                starts[i] = ToBullets(FromCommitted(starts[i], end: false));
                ends[i] = Math.Max(starts[i], ToBullets(FromCommitted(ends[i], end: true)));
            }

            Span<int> ghosts = decorations.GhostIndexes;
            for (int i = 0; i < ghosts.Length; i++)
            {
                ghosts[i] = ToBullets(FromCommitted(ghosts[i], end: false));
            }

            decorations.SortGhosts();
            ReadOnlySpan<SpanStyle> looks = decorations.Styles;
            ReadOnlySpan<string> ghostTexts = decorations.GhostTexts;
            ReadOnlySpan<SpanStyle> ghostLooks = decorations.GhostStyles;
            (int Start, int End) composing = _composition is { } shownComposition && !Hidden ? shownComposition : (0, 0);
            int clauses = composing.End > composing.Start ? _clauseCount : 0;
            int ghost = 0;
            int at = 0;
            while (true)
            {
                for (; ghost < ghosts.Length && ghosts[ghost] == at; ghost++)
                {
                    writer.OpenSpan(ghostLooks[ghost]);
                    writer.Write(ghostTexts[ghost].AsSpan());
                    writer.CloseSpan();
                }

                if (at >= shown.Length)
                {
                    break;
                }

                // The segment ends at the next end of a look, a ghost, or a clause.
                int next = ghost < ghosts.Length ? Math.Min(ghosts[ghost], shown.Length) : shown.Length;
                int open = 0;
                for (int i = 0; i < looks.Length; i++)
                {
                    next = NextEdge(next, at, starts[i], ends[i]);
                }

                int clause = -1;
                for (int i = 0; i < clauses; i++)
                {
                    int start = composing.Start + _clauses[i].Start;
                    int end = Math.Min(composing.Start + _clauses[i].End, composing.End);
                    next = NextEdge(next, at, start, end);
                    if (start <= at && at < end)
                    {
                        clause = i;
                    }
                }

                for (int i = 0; i < looks.Length; i++)
                {
                    if (starts[i] <= at && at < ends[i])
                    {
                        writer.OpenSpan(looks[i]);
                        open++;
                    }
                }

                if (clause >= 0)
                {
                    writer.OpenSpan(_clauseLooks[clause]);
                    open++;
                }

                writer.Write(shown[at..next]);
                for (; open > 0; open--)
                {
                    writer.CloseSpan();
                }

                at = next;
            }

            // The leaf's selection is in the positions of the text with its ghosts, which this write moved. The first write runs while
            // the field is made, before the leaf is known, with no selection to draw.
            if (!_leaf.IsNone)
            {
                PaintSelection();
            }
        }

        // The nearer of an end found so far and a range's start or end past a position.
        private static int NextEdge(int next, int at, int start, int end)
        {
            if (start > at && start < next)
            {
                next = start;
            }

            return end > at && end < next ? end : next;
        }

        // A position of the committed text as one of the text now, so that no decoration takes in the text being composed: a start at
        // the composition or in what it replaced goes past it, an end there stays before it, and the positions after it move by its
        // change of length.
        private int FromCommitted(int offset, bool end)
        {
            if (_composition is not { } composition)
            {
                return offset;
            }

            int delta = _editor.Text.Length - _composeBase.Length;
            int replacedEnd = composition.End - delta;
            if (end ? offset <= composition.Start : offset < composition.Start)
            {
                return offset;
            }

            return offset >= replacedEnd ? offset + delta
                : end ? composition.Start
                : composition.End;
        }

        // The look of a clause: its underline (thick twice the normal, a clause's, design §4.7) and its text's color.
        private static SpanStyle LookOf(in ImeAttributeRun clause)
        {
            TextDecoration? underline = clause.Line is { } line ? TextDecoration.Clause(line, clause.LineColor, clause.Thick ? 2 : 1) : null;
            return new SpanStyle(Color: clause.TextColor, Decoration: underline);
        }

        // The selection the leaf draws: the field's while it has the focus and the selection holds text, none otherwise (design §4.9,
        // "Drawing the selection").
        private void PaintSelection()
        {
            TextSelection selection = _editor.Selection;
            bool shown = Focused && !selection.IsCollapsed;
            _tree.SetTextSelection(
                _leaf,
                shown ? ToShown(selection.Start) : 0,
                shown ? ToShown(selection.End) : 0,
                options.SelectionBackground,
                options.SelectionForeground
            );
        }

        // The text on the screen: the text itself, or one bullet for each cluster of a hidden text.
        private string Shown()
        {
            return Hidden ? Bullets() : _editor.Text;
        }

        // One bullet for each cluster of the text: what a hidden text shows on the screen, and what a password field gives assistive
        // technology also while its part shows the text (design §4.4.1, question 9).
        private string Bullets()
        {
            if (_clusterStarts.Length == 0)
            {
                var starts = new List<int>();
                string value = _editor.Text;
                for (int position = 0; position < value.Length; position = Graphemes.NextBoundary(value, position))
                {
                    starts.Add(position);
                }

                starts.Add(value.Length);
                _clusterStarts = [.. starts];
                _shown = new string(Bullet, starts.Count - 1);
            }

            return _shown;
        }

        // A position of the text as a position of the text on the screen, and back: a hidden text's cluster as its bullet, and the
        // decorations' ghost texts around it. A position at a ghost text is before it, so a selection takes the ghosts at its start and
        // not the ones at its end, as an inline object of one position in Flutter, Avalonia, and WinUI (PR #1272's question A). A
        // position inside a ghost text is the ghost's position.
        private int ToShown(int offset)
        {
            int shown = ToBullets(offset);
            if (_decorations is not { GhostCount: > 0 } decorations)
            {
                return shown;
            }

            ReadOnlySpan<int> ghosts = decorations.GhostIndexes;
            ReadOnlySpan<string> texts = decorations.GhostTexts;
            int moved = shown;
            for (int i = 0; i < ghosts.Length && ghosts[i] < shown; i++)
            {
                moved += texts[i].Length;
            }

            return moved;
        }

        private int FromShown(int offset)
        {
            if (_decorations is { GhostCount: > 0 } decorations)
            {
                ReadOnlySpan<int> ghosts = decorations.GhostIndexes;
                ReadOnlySpan<string> texts = decorations.GhostTexts;
                int moved = 0;
                for (int i = 0; i < ghosts.Length && offset > ghosts[i] + moved; i++)
                {
                    if (offset <= ghosts[i] + moved + texts[i].Length)
                    {
                        return FromBullets(ghosts[i]);
                    }

                    moved += texts[i].Length;
                }

                offset -= moved;
            }

            return FromBullets(offset);
        }

        // A position of the text as one of the shown text, whose clusters are bullets for a hidden text, and back.
        private int ToBullets(int offset) => Hidden ? ClusterOf(offset) : offset;

        // The cluster of the text a position is at, which is the position in the bullets.
        private int ClusterOf(int offset)
        {
            _ = Bullets();
            int index = Array.BinarySearch(_clusterStarts, offset);
            return index >= 0 ? index : ~index;
        }

        private int FromBullets(int offset) => Hidden ? FromCluster(offset) : offset;

        private int FromCluster(int offset)
        {
            _ = Bullets();
            return _clusterStarts[Math.Clamp(offset, 0, _clusterStarts.Length - 1)];
        }

        // After an edit or a move: after an edit, the leaf writes again and the placeholder follows the text; the leaf's selection
        // follows the field's, the signals take the values, and the caret shows and blinks again.
        private void Changed(bool selectionOnly)
        {
            if (_canEpoch is { } epoch)
            {
                epoch.Set(epoch.Peek() + 1);
            }

            if (!selectionOnly)
            {
                _besideBefore = true;
                _edits++;
                _clusterStarts = [];
                if (!_placeholder.IsNone && _tree.Nodes.IsAlive(_placeholder))
                {
                    _tree.SetStyle(_placeholder, _tree.WrittenStyleOf(_placeholder) with { Hidden = _editor.Text.Length > 0 });
                }

                _version.Set(_version.Peek() + 1);
            }

            PaintSelection();
            TellInputMethod();

            // The selection is the field's text runs' (design §4.4.1, "The shape P02g2 adds"): its node is written again; a change of the
            // text marks the leaf, which makes the runs again.
            _tree.MarkAccessibilitySelf(_field);

            // The text the field shows, the text being composed included, goes to the app's TextEditing; then a user's edit is told.
            if (options.Editing is { } editing)
            {
                editing.Selection = _editor.Selection;
                editing.Write(_editor.Text, _composition is { } shown ? new TextSelection(shown.Start, shown.End) : null);
                if (!selectionOnly && !_appWrite)
                {
                    editing.UserEdited?.Invoke();
                }
                else if (selectionOnly && _composition is null)
                {
                    editing.Moved?.Invoke();
                }
            }

            // A part built on the field hears of a user's edit before the text signal takes it (design §13.1, "見せるボタンを出す条件"):
            // only of one the signal takes, so that an edit to the same text, which the signal does not tell, is not taken for the
            // app's next write (PR #1403's review, O3).
            if (options.UserEdited is { } userEdited && !selectionOnly && !_appWrite && _composition is null && _editor.Text != text.Peek())
            {
                userEdited();
            }

            // The signals take committed text only: the text being composed is the field's until its commit (as Avalonia keeps it
            // in PreeditText, out of Text).
            if (_composition is not null)
            {
                RestartBlink();
                return;
            }

            // A change of the selection alone writes no text: the signal may hold an app's write the field has not taken yet, which
            // the field's text would put back.
            _writing = true;
            try
            {
                if (!selectionOnly)
                {
                    text.Set(_editor.Text);
                    _ownVersion = text.Version;
                }

                options.Selection?.Set(_editor.Selection);
            }
            finally
            {
                _writing = false;
            }

            RestartBlink();
        }

        // Tells the input method what changed without it, as the change between the text and the selection it saw last and the
        // ones now (design §4.7, "What the app tells the OS"). A change it made itself is not told back.
        private void TellInputMethod()
        {
            string now = _editor.Text;
            TextSelection selection = _editor.Selection;
            if (!_fromInputMethod && Focused && _tree.TextInput is { } platform)
            {
                if (!ReferenceEquals(now, _known) && now != _known)
                {
                    EditSpan change = EditSpan.Of(_known, now, int.MaxValue, int.MaxValue);
                    platform.TextChanged(change.Start, change.BeforeEnd, change.AfterEnd);
                }

                if (selection != _knownSelection)
                {
                    platform.SelectionChanged();
                }
            }

            _known = now;
            _knownSelection = selection;
        }

        // The range of the text being composed. While there is one, the text signal lacks it, so a write of the value the signal has
        // is a change of what the field shows, and the signal tells of it (design §4.7, "The focus and the app's writes").
        private void SetComposition((int Start, int End)? range)
        {
            _composition = range;
            text.TellsEqualWrites = range is not null;
        }

        // Asks the input method to commit what it composes, before the app or the user changes the text or the selection: the
        // input method ends the composition before it returns (design §4.7, "The focus and the app's writes").
        private void CommitComposition()
        {
            if (_composition is null)
            {
                return;
            }

            _tree.TextInput?.CommitComposition();
            if (_composition is not null)
            {
                ((ITextInputClient)this).EndComposition();
            }
        }

        // The caret, over the text: its geometry from the leaf's lines, at the width Windows asks for, while the field has the focus,
        // the selection is collapsed, and the blink shows it. The field scrolls to show it when it appears or moves, and not
        // otherwise: a wheel or a scroll bar moves the text away from a caret that stays (Flutter's _scheduleShowCaretOnScreen runs
        // when the user changes the value and when the focus comes, editable_text.dart lines 3722 to 3726 and 4947 to 4949).
        private void DrawCaret(DrawingContext context, Rect bounds)
        {
            TellLayout();
            if (!Focused || !_editor.Selection.IsCollapsed || !CaretRect(out Rect caret))
            {
                _revealed = null;
                return;
            }

            Vector2 origin = LeafOrigin();
            float width = Math.Max(1, _tree.TextEditing.CaretWidth);
            float x = origin.X + caret.X;
            float y = origin.Y + caret.Y;
            var box = new Rect(x, y, width, caret.Height);
            if (_revealed != box)
            {
                _revealed = box;
                Reveal(x, y, width, caret.Height);
            }

            if (_caretShown)
            {
                context.FillRect(bounds.X + x, bounds.Y + y, width, caret.Height, options.CaretColor ?? Foreground());
            }
        }

        // The caret's box in the leaf's content, from its lines; an empty text has none, and its caret is where the line the
        // measurement gave it starts, aligned like a line of no width (design §4.12).
        private bool CaretRect(out Rect caret)
        {
            TextLeaf leaf = Leaf;
            if (leaf.LineBreaks is { Committed: >= 0 })
            {
                caret = CaretOf(leaf).Rect;
                return true;
            }

            if (leaf.Length > 0 || leaf.Shaped is not { Valid: true })
            {
                caret = default;
                return false;
            }

            caret = new Rect(leaf.LineLeft(0), 0, 0, LayoutEngine.EmptyTextLine(leaf).Height);
            return true;
        }

        // The caret in the leaf's content (design §4.2, "キャレット"): beside the character it passed last where the direction changes
        // inside its line. Where a line ends and the next starts it is on the next one, whichever character it passed (design §4.9).
        private CaretPosition CaretOf(TextLeaf leaf)
        {
            int offset = ToShown(_editor.Selection.Caret);
            CaretPosition after = TextCaret.CaretGeometry(leaf, offset, Affinity.Downstream);
            if (!_besideBefore || leaf.Shaped?.Result is not { IsBidi: true })
            {
                return after;
            }

            CaretPosition before = TextCaret.CaretGeometry(leaf, offset, Affinity.Upstream);
            return before.Rect.Y == after.Rect.Y ? before : after;
        }

        // Whether the paragraph that holds the caret is read right to left, so that the left arrow goes on in the text (design §4.2,
        // "← と →"). The text is laid out first: an edit may have changed the direction.
        private bool ReadsRightToLeft() =>
            LaidOut(out TextLeaf leaf) && leaf.Shaped?.Result is { } result && (result.ParagraphLevelAt(ToShown(_editor.Selection.Caret)) & 1) != 0;

        // Gives a text the reading order the field has for it; null leaves the one it inherits.
        private static Element Ordered(Element text, TextReadingOrder? order) => order is { } value ? text.ReadingOrder(value) : text;

        // The leaf's content box, from the layer's origin (the field's padding box), in the content's coordinates.
        private Vector2 LeafOrigin()
        {
            Rect content = _tree.Nodes.GetRef(_content).Layout.Rect;
            Rect leaf = _tree.Nodes.GetRef(_leaf).Layout.Rect;
            Rect layer = _tree.Nodes.GetRef(_caret).Layout.Rect;
            Edges inner = Leaf.PaddingBorder;
            return new Vector2(content.X + leaf.X - layer.X + inner.Left, content.Y + leaf.Y - layer.Y + inner.Top);
        }

        // Scrolls to the nearest offset that shows a box of the content (Flutter's _getOffsetToRevealCaret, editable_text.dart lines
        // 4053 to 4069).
        private void Reveal(float x, float y, float width, float height)
        {
            Size viewport = _scroll.ViewportValue;
            Vector2 offset = _scroll.OffsetValue;
            Vector2 next = offset;
            if (x < offset.X)
            {
                next.X = x;
            }
            else if (x + width > offset.X + viewport.Width)
            {
                next.X = x + width - viewport.Width;
            }

            if (y < offset.Y)
            {
                next.Y = y;
            }
            else if (y + height > offset.Y + viewport.Height)
            {
                next.Y = y + height - viewport.Height;
            }

            // This runs at a display list, so it scrolls only when the offset changes: a caret in view marks nothing. A scroll draws at
            // the next frame, one frame late.
            if (next != offset)
            {
                _scroll.ScrollTo(next);
            }
        }

        // The color of the field's text: the nearest foreground of the field and its ancestors.
        private Color Foreground()
        {
            for (NodeHandle node = _field; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
            {
                if (_tree.Nodes.GetRef(node).Visual?.Foreground is { } color)
                {
                    return color;
                }
            }

            return Color.FromRgb(0x000000);
        }

        // Takes the text an app wrote to the signal into the field.
        private void TakeWrite(string value)
        {
            _takenVersion = text.Version;

            // While text is being composed, a write of the value the signal has already ends the composition too
            // (Signal.TellsEqualWrites, set by SetComposition), as any write does.
            if (!_writing && text.Version != _ownVersion && (_composition is not null || value != _editor.Text))
            {
                // An app's write is no user's edit: a candidate list does not open on it (design §13.1, "The candidate list").
                _appWrite = true;
                try
                {
                    CommitComposition();
                    _editor.Reset(value);
                    Changed(selectionOnly: false);
                }
                finally
                {
                    _appWrite = false;
                }
            }
        }

        private void FocusIn(in FocusEvent e)
        {
            if (e.TargetNode != _field)
            {
                return;
            }

            // A write made as the focus moved (in the batch that focuses the field, or by the field the focus left) has not reached
            // the reaction that takes it: it is taken before the selection is made, which the reset for the new text would undo.
            // Only a write the reaction has not read: the field's own text, or a composition the window keeps while it is not active,
            // stays when the focus comes back.
            if (text.Version != _takenVersion)
            {
                TakeWrite(text.Peek());
            }

            // A field of one line selects all when it takes the focus (Flutter's selectAllOnFocus on the desktop); a press then puts
            // the caret where it is. The focus its own context menu gives back keeps the selection the menu's command works on,
            // and the window becoming active again keeps the caret and the selection the user left (Flutter's _justResumed).
            if (!options.Multiline && !e.IsWindowReturn && _menu is not { IsOpen: true })
            {
                _editor.SelectAll();
            }

            Changed(selectionOnly: true);
        }

        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode != _field)
            {
                return;
            }

            // A composition the input method left when the focus moved away is committed (design §4.7); a window that stops being
            // active keeps it, as the OS keeps the window's input context. The selection stays, not drawn (design §4.9, "Drawing
            // the selection").
            if (_composition is not null && _tree.Focus.Focused != _field)
            {
                ((ITextInputClient)this).EndComposition();
            }

            StopBlink();
            _dragging = false;
            PaintSelection();
            Invalidation.Invalidate(_tree, _caret, ChangeKind.Color);
        }

        private void TextInput(in TextInputEvent e)
        {
            if (e.TargetNode != _field || options.ReadOnly)
            {
                return;
            }

            e.StopPropagation();
            if (_composition is not null)
            {
                // The input method takes the keys while it composes (design §4.7, "The keys while composing").
                return;
            }

            if (_editor.Type(e.Text, e.Timestamp))
            {
                _preferredX = null;
                Changed(selectionOnly: false);
            }
        }

        private void KeyDown(in KeyEvent e)
        {
            if (e.TargetNode != _field || e.PrefersCharacter)
            {
                return;
            }

            if (_composition is not null)
            {
                // The keys while composing are the input method's, not the field's commands (design §4.7).
                e.StopPropagation();
            }
        }

        // Shift+F10 asks for the field's menu, through its row of the keymap.
        private void AskMenu(in ActionEvent<MenuActions.OpenContextMenu> e)
        {
            if (e.TargetNode != _field || _composition is not null || _menu is null)
            {
                e.Propagate();
                return;
            }

            OpenMenu(at: null);
        }

        // An action of the field (design §7, "The default keys and actions"), which the keymap asks for from the field's keys.
        // The field handles it when it has the focus itself and can do it; otherwise the action goes on, to the next row of the
        // keys. One handler takes every action of the field (OnActionsOf).
        private void Act(in ActionEvent<TextAction> e)
        {
            if (e.TargetNode != _field || _composition is not null || !Run(e.Action, Now()))
            {
                e.Propagate();
            }
        }

        // The application key asks for the menu on its up.
        private void KeyUp(in KeyEvent e)
        {
            if (e.TargetNode == _field && _composition is null && _menu is not null && IsMenuKeyUp(e))
            {
                e.StopPropagation();
                OpenMenu(at: null);
            }
        }

        // Opens the context menu (design §4.9, "The context menu"): at the pointer, or at the bottom left of the caret's box
        // (Microsoft's WM_CONTEXTMENU: a menu from the keyboard opens at the selection).
        private void OpenMenu(Vector2? at) => _menu!.OpenAt(at ?? CaretCorner());

        private void SelectAll()
        {
            _editor.SelectAll();
            Changed(selectionOnly: true);
        }

        // The bottom left of the caret's box, in the window's logical pixels; the field's when the text is not laid out.
        private Vector2 CaretCorner()
        {
            Vector2 layer = WindowOrigin(_tree, _caret);
            if (!LaidOut(out TextLeaf leaf))
            {
                return layer + new Vector2(0, _tree.Nodes.GetRef(_field).Layout.Rect.Height);
            }

            Rect caret = CaretOf(leaf).Rect;
            return layer + LeafOrigin() + new Vector2(caret.X, caret.Y + caret.Height);
        }

        // Whether the field can take an action now (design §7, "Menu items that name actions"), for a menu item to show itself
        // enabled with: the conditions of design §4.9's context menu, as Flutter's on Windows, and of Run for the rest. The
        // computation that asks runs again after the field's next edit or move; the clipboard is read when it is asked.
        private bool Can(TextAction action)
        {
            _ = (_canEpoch ??= Signal.Create(0)).Get();
            TextSelection selection = _editor.Selection;
            int length = _editor.Text.Length;
            return action.Command switch
            {
                TextCommand.Cut => !options.ReadOnly && !options.Password && !selection.IsCollapsed,
                TextCommand.Copy => !options.Password && !selection.IsCollapsed,
                TextCommand.Paste => !options.ReadOnly && _clipboard?.HasText() == true,
                TextCommand.SelectAll => length > 0 && (selection.Start > 0 || selection.End < length),
                TextCommand.Undo => !options.ReadOnly && _editor.CanUndo,
                TextCommand.Redo => !options.ReadOnly && _editor.CanRedo,
                TextCommand.Delete or TextCommand.DeleteWord => !options.ReadOnly,
                TextCommand.Vertical or TextCommand.Page => options.Multiline,
                TextCommand.Newline => options.Multiline && !options.ReadOnly,
                TextCommand.Submit => !options.Multiline && options.OnSubmit is not null,
                _ => true,
            };
        }

        // The commands of design §4.9's table. Returns whether the field did the action, which handles it.
        private bool Run(TextAction action, TimeSpan now)
        {
            bool forward = action.Forward;
            bool select = action.Select;
            TextSelection selection = _editor.Selection;
            switch (action.Command)
            {
                case TextCommand.Character:
                    forward ^= ReadsRightToLeft();
                    int to =
                        !select && !selection.IsCollapsed ? (forward ? selection.End : selection.Start) : _editor.Character(selection.Caret, forward);
                    return Move(to, select, side: forward ? 1 : -1);
                case TextCommand.Word:
                    forward ^= ReadsRightToLeft();
                    return Move(_editor.Word(selection.Caret, forward), select, side: forward ? 1 : -1);
                case TextCommand.Line:
                    _besideBefore = forward;
                    return Move(LineEnd(forward), select, keepX: false);
                case TextCommand.Document:
                    _besideBefore = forward;
                    return Move(forward ? _editor.Text.Length : 0, select, keepX: false);
                case TextCommand.Vertical or TextCommand.Page:
                    return options.Multiline && Move(Vertical(page: action.Command == TextCommand.Page, forward), select, keepX: true);
                case TextCommand.Delete or TextCommand.DeleteWord:
                    return !options.ReadOnly && Edit(_editor.Delete(forward, word: action.Command == TextCommand.DeleteWord, now));
                case TextCommand.Cut:
                    return Cut(now);
                case TextCommand.Copy:
                    return Copy();
                case TextCommand.Paste:
                    return Paste(now);
                case TextCommand.SelectAll:
                    SelectAll();
                    return true;
                case TextCommand.Undo:
                    return !options.ReadOnly && Edit(_editor.Undo());
                case TextCommand.Redo:
                    return !options.ReadOnly && Edit(_editor.Redo());
                case TextCommand.Newline:
                    // Shift+Enter breaks a line too, as in Avalonia (TextBox.cs line 1700) and zed (default-windows.json line 131).
                    return options.Multiline && !options.ReadOnly && Edit(_editor.Type("\n", now));
                case TextCommand.Submit:
                    if (options.Multiline || options.OnSubmit is not { } submit)
                    {
                        return false;
                    }

                    // The signal's text, which an app's write in the same batch has changed before the field takes it: a candidate
                    // the search field's list chose sends its text (design §13.1, "文字の入力の組", "候補を選んだ時"). It is the text the
                    // field shows otherwise: a user's edit passes the formatters and MaxLength before the field writes the signal, and
                    // an app's write passes none of them (design §13.1, "formatter"); only the text being composed is not in it.
                    _wrapping?.Submitted();
                    submit(text.Peek());
                    return true;
                default:
                    return false;
            }
        }

        private bool Edit(bool changed)
        {
            if (changed)
            {
                _preferredX = null;
                Changed(selectionOnly: false);
            }

            return true;
        }

        // A move by character or word leaves an atomic range on its side (side > 0 after it, side < 0 before it); the others go to
        // the nearer end (design §13.1, "不可分の範囲の API").
        private bool Move(int offset, bool extend, bool keepX = false, int side = 0)
        {
            if (!keepX)
            {
                _preferredX = null;
            }

            // A key that moves the caret shows it again, even where it stays (Left at the start): the text a wheel or a bar moved away
            // comes back to it, as Flutter's _updateSelection brings the caret into view on every such key (editable_text.dart line
            // 5628).
            _revealed = null;
            _besideBefore = side == 0 ? _besideBefore : side > 0;
            _editor.MoveTo(offset, extend, side);
            Changed(selectionOnly: true);
            return true;
        }

        private bool Copy()
        {
            if (!options.Password && !_editor.Selection.IsCollapsed && _clipboard?.SetText(_editor.SelectedText) == true)
            {
                Remember();
            }

            return true;
        }

        private bool Cut(TimeSpan now)
        {
            if (options.Password || options.ReadOnly || _editor.Selection.IsCollapsed)
            {
                return true;
            }

            // The text leaves only when the clipboard took it, as Avalonia's Cut deletes after the write succeeds.
            if (_clipboard?.SetText(_editor.SelectedText) == true)
            {
                Remember();
                if (_editor.Cut(now) is not null)
                {
                    Changed(selectionOnly: false);
                }
            }

            return true;
        }

        // The text copied and the atomic ranges inside it, which a paste of the same text into a field with ranges brings back (design
        // §13.1, "コピーと貼り付け"). A copy from a field with none remembers none.
        private void Remember()
        {
            TextSelection selection = _editor.Selection;
            AtomicClipboard.Remember(_editor.SelectedText, _editor.RangesIn(selection.Start, selection.End));
        }

        private bool Paste(TimeSpan now)
        {
            if (!options.ReadOnly && _clipboard?.GetText() is { Length: > 0 } pasted)
            {
                _ = Edit(_editor.Paste(pasted, now));
            }

            return true;
        }

        // The start or the end of the line on the screen that holds the caret: where the reading of it starts and ends, so the start
        // of a line read right to left is at its right edge (design §4.2, "Home と End").
        private int LineEnd(bool end)
        {
            if (!LaidOut(out TextLeaf leaf))
            {
                return end ? _editor.Text.Length : 0;
            }

            CaretPosition caret = CaretOf(leaf);
            int line = LineAt(leaf, caret.Rect.Y + (caret.Rect.Height / 2), out _, out _);
            bool rightToLeft = leaf.LineBreaks is { Committed: >= 0 } cache && cache[cache.Committed].Layout.Lines[line].Span.RightToLeft;
            return FromShown(TextCaret.HitTestText(leaf, line, end != rightToLeft ? float.MaxValue : float.MinValue).TextOffset);
        }

        // The position a line or a page up or down, at the same x as the caret: the x of the first such move stays for the next.
        private int Vertical(bool page, bool forward)
        {
            if (!LaidOut(out TextLeaf leaf))
            {
                return _editor.Selection.Caret;
            }

            CaretPosition caret = CaretOf(leaf);
            float x = _preferredX ??= caret.Rect.X;
            float step = page ? Math.Max(caret.Rect.Height, _scroll.ViewportValue.Height) : caret.Rect.Height;
            float y = caret.Rect.Y + (caret.Rect.Height / 2) + (forward ? step : -step);
            if (y < 0)
            {
                return 0;
            }

            int line = LineAt(leaf, y, out float top, out float height);
            if (y >= top + height)
            {
                return _editor.Text.Length;
            }

            return OffsetIn(leaf, line, x, out _besideBefore);
        }

        // The line at a height of the leaf, found by halves on the lines' tops, which the field stacks once for each layout of its
        // lines (design §4.9, "The lines' tops"). TextCaret.LineAt stacks them at each call.
        private int LineAt(TextLeaf leaf, float y, out float top, out float height)
        {
            top = 0;
            height = 0;
            if (leaf.Shaped?.Result is not { } result || leaf.LineBreaks is not { Committed: >= 0 } cache)
            {
                return -1;
            }

            LineBreakEntry entry = cache[cache.Committed];
            ReadOnlySpan<LaidLine> lines = entry.Layout.Lines;
            if (lines.IsEmpty)
            {
                return -1;
            }

            if (!ReferenceEquals(entry.Layout, _topsOf) || _topsWidth != entry.Width || _topsEdits != _edits || _topsCount != lines.Length)
            {
                if (_tops.Length < lines.Length)
                {
                    _tops = new float[lines.Length];
                    _heights = new float[lines.Length];
                }

                float stacked = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    _tops[i] = stacked;
                    _heights[i] = LayoutEngine.TextLine(leaf, result, lines[i].Span).Height;
                    stacked += _heights[i];
                }

                (_topsOf, _topsWidth, _topsEdits, _topsCount) = (entry.Layout, entry.Width, _edits, lines.Length);
            }

            int low = 0;
            int high = lines.Length - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (_tops[middle] <= y)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            top = _tops[low];
            height = _heights[low];
            return low;
        }

        // The leaf with its lines laid out for the text now: a layout pass first when an edit left it to be laid out.
        private bool LaidOut(out TextLeaf leaf)
        {
            LayoutEngine.RunLayoutPass(_tree);
            leaf = Leaf;
            return leaf.LineBreaks is { Committed: >= 0 };
        }

        // The position under a point of the field.
        private int OffsetAt(Vector2 local, out bool besideBefore)
        {
            besideBefore = true;
            if (!LaidOut(out TextLeaf leaf))
            {
                return 0;
            }

            Vector2 point = local + _scroll.OffsetValue - LeafOrigin() + LayerOffset();
            int line = LineAt(leaf, point.Y, out _, out _);
            return line < 0 ? 0 : OffsetIn(leaf, line, point.X, out besideBefore);
        }

        // The position at an x of a line, and whether the character there is the one before it (design §4.2, "キャレット").
        private int OffsetIn(TextLeaf leaf, int line, float x, out bool besideBefore)
        {
            CaretPosition hit = TextCaret.HitTestText(leaf, line, x);
            besideBefore = hit.Affinity == Affinity.Upstream;
            return FromShown(hit.TextOffset);
        }

        // The layer's origin from the field's border box, which a pointer's local position starts at.
        private Vector2 LayerOffset()
        {
            Rect layer = _tree.Nodes.GetRef(_caret).Layout.Rect;
            return new Vector2(-layer.X, -layer.Y);
        }

        private void PointerDown(in PointerEvent e)
        {
            if (e.Button == PointerButton.Right && _menu is not null)
            {
                RightDown(e.LocalPosition);
                return;
            }

            if (e.Button != PointerButton.Left)
            {
                return;
            }

            // The field's press is its own: a drag source around it does not start a drag from it (design §4.9, "The pointer", and
            // §7, "Drag and drop").
            e.StopPropagation();

            // A press commits a composition before it moves the caret (design §4.7, "The focus and the app's writes").
            CommitComposition();
            int offset = OffsetAt(e.LocalPosition, out _besideBefore);
            int clicks = e.ClickCount;
            bool extend = (e.Modifiers & KeyModifiers.Shift) != 0;
            _dragUnit =
                clicks >= 3 ? 3
                : clicks == 2 ? 2
                : 1;
            _dragging = true;
            if (_dragUnit == 1)
            {
                _dragStart = TextSelection.Collapsed(extend ? _editor.Selection.Anchor : offset);
                _editor.MoveTo(offset, extend);
            }
            else
            {
                _dragStart = Unit(offset);
                _editor.Select(_dragStart);
            }

            _preferredX = null;
            Changed(selectionOnly: true);
        }

        private void PointerMove(in PointerEvent e)
        {
            if (!_dragging || (e.Buttons & PointerButtons.Left) == 0)
            {
                return;
            }

            // The press's capture keeps the moves coming outside the field (design §7).
            int offset = OffsetAt(e.LocalPosition, out bool besideBefore);
            TextSelection unit = _dragUnit == 1 ? TextSelection.Collapsed(offset) : Unit(offset);
            TextSelection next =
                unit.End <= _dragStart.Start
                    ? new TextSelection(_dragStart.End, unit.Start)
                    : new TextSelection(Math.Min(_dragStart.Start, unit.Start), Math.Max(_dragStart.End, unit.End));
            if (_dragUnit == 1)
            {
                next = new TextSelection(_dragStart.Anchor, offset);
            }

            if (next != _editor.Selection)
            {
                _besideBefore = besideBefore;
                _editor.Select(next);
                Changed(selectionOnly: true);
            }
        }

        // The press lost its capture: a drag that took it, or the OS (design §7, "Drag and drop"). The selection stays where it is.
        private void PointerCancel(in PointerEvent e) => _dragging = false;

        private void PointerUp(in PointerEvent e)
        {
            _dragging &= e.Button != PointerButton.Left;
            if (e.Button == PointerButton.Right && _menu is not null)
            {
                e.StopPropagation();
                OpenMenu(e.Position);
            }
        }

        // The right button's down before the menu (design §4.9, "The context menu"): it commits a composition, and puts the caret at
        // the point when the point is outside the selection or the field had no focus (Flutter selects the position then,
        // text_selection.dart lines 2895 to 2916); inside the selection, it stays. The field takes the focus itself, as the window
        // gives it on the left button only.
        private void RightDown(Vector2 local)
        {
            CommitComposition();
            bool focused = Focused;
            if (!focused && !_tree.Focus.Focus(_field))
            {
                return;
            }

            int offset = OffsetAt(local, out bool besideBefore);
            TextSelection selection = _editor.Selection;
            if (!focused || selection.IsCollapsed || offset < selection.Start || offset > selection.End)
            {
                _besideBefore = besideBefore;
                _ = Move(offset, extend: false);
            }
        }

        // The unit a double or a triple click selects at a position: a word; all of a field of one line, or a paragraph of a field of
        // many (Flutter on Windows, text_selection.dart lines 3055 to 3071).
        private TextSelection Unit(int offset)
        {
            if (_dragUnit == 2)
            {
                return options.Password ? new TextSelection(0, _editor.Text.Length) : _editor.WordAt(offset);
            }

            if (!options.Multiline)
            {
                return new TextSelection(0, _editor.Text.Length);
            }

            return TextUnits.ParagraphAt(_editor.Text, offset);
        }

        // Tells the input method that the text moved on the screen: the field's box or its scroll moved since it was told last, or
        // it asked for a box before the text was laid out (design §4.7, "What the app tells the OS"). It runs at each display list,
        // after the frame's layout.
        private void TellLayout()
        {
            if (!Focused || _tree.TextInput is not { } platform)
            {
                _knownOrigin = new Vector2(float.NaN);
                return;
            }

            Vector2 origin = WindowOrigin(_tree, _caret);
            if (origin != _knownOrigin || _layoutOwed)
            {
                bool told = !float.IsNaN(_knownOrigin.X) || _layoutOwed;
                _knownOrigin = origin;
                _layoutOwed = false;
                if (told)
                {
                    platform.LayoutChanged();
                }
            }
        }

        int ITextInputClient.Length => _editor.Text.Length;

        TextSelection ITextInputClient.Selection => _editor.Selection;

        object? IKeptNodeState.Save() => _editor.Selection;

        void IKeptNodeState.Restore(object value)
        {
            if (value is TextSelection selection)
            {
                ((ITextInputClient)this).Select(selection);
            }
        }

        void ITextInputClient.Select(TextSelection selection)
        {
            int length = _editor.Text.Length;
            _editor.Select(new TextSelection(Math.Clamp(selection.Anchor, 0, length), Math.Clamp(selection.Caret, 0, length)));
            FromInputMethod(selectionOnly: true);
        }

        (int Start, int End)? ITextInputClient.Composition => _composition;

        NodeHandle ITextInputClient.ShownText => _leaf;

        // A password field gives its bullets whether its part shows the text or not, so that no character reaches the tree (design
        // §4.4.1, question 9; §13.1, question 19).
        string? ITextInputClient.MaskedText => options.Password ? Bullets() : null;

        TextSelection ITextInputClient.ShownSelection =>
            options.Password
                ? new(ClusterOf(_editor.Selection.Anchor), ClusterOf(_editor.Selection.Caret))
                : new(ToShown(_editor.Selection.Anchor), ToShown(_editor.Selection.Caret));

        // Assistive technology's selection is the user's, as the selection of the app's TextEditing is (design §4.4.1, question 12):
        // the text being composed is committed, and the input method is told.
        void ITextInputClient.SelectShown(TextSelection selection)
        {
            TextSelection shown;
            if (options.Password)
            {
                int clusters = Bullets().Length;
                shown = new TextSelection(
                    FromCluster(Math.Clamp(selection.Anchor, 0, clusters)),
                    FromCluster(Math.Clamp(selection.Caret, 0, clusters))
                );
            }
            else
            {
                int length = Leaf.Length;
                shown = new TextSelection(FromShown(Math.Clamp(selection.Anchor, 0, length)), FromShown(Math.Clamp(selection.Caret, 0, length)));
            }

            int forward =
                shown.IsCollapsed ? 0
                : shown.Caret > shown.Anchor ? 1
                : -1;
            CommitComposition();
            _editor.Select(shown, -forward, forward);
            Changed(selectionOnly: true);
        }

        bool ITextInputClient.ReadOnly => options.ReadOnly;

        TextInputKind ITextInputClient.Kind => options.Password ? TextInputKind.Password : options.InputKind;

        void ITextInputClient.CopyText(int start, Span<char> into)
        {
            string value = _editor.Text;
            start = Math.Clamp(start, 0, value.Length);
            value.AsSpan(start, Math.Min(into.Length, value.Length - start)).CopyTo(into);
        }

        bool ITextInputClient.BoundsOf(int start, int end, out Rect bounds)
        {
            if (!LaidOut(out TextLeaf leaf))
            {
                // The input method asks again when the field tells it the layout is there (TSF's TS_E_NOLAYOUT).
                _layoutOwed = true;
                bounds = default;
                return false;
            }

            int length = _editor.Text.Length;
            Rect first = TextCaret.CaretGeometry(leaf, ToShown(Math.Clamp(start, 0, length)), Affinity.Downstream).Rect;
            Rect last = TextCaret.CaretGeometry(leaf, ToShown(Math.Clamp(end, 0, length)), Affinity.Upstream).Rect;
            Vector2 origin = WindowOrigin(_tree, _caret) + LeafOrigin();
            float left = Math.Min(first.X, last.X);
            float top = Math.Min(first.Y, last.Y);
            float right = Math.Max(first.X + first.Width, last.X + last.Width);
            if (
                first.Y == last.Y
                && TextCaret.TurnedExtent(leaf, ToShown(Math.Clamp(start, 0, length)), ToShown(Math.Clamp(end, 0, length))) is { } parts
            )
            {
                (left, right) = parts;
            }

            float bottom = Math.Max(first.Y + first.Height, last.Y + last.Height);
            bounds = new Rect(origin.X + left, origin.Y + top, Math.Max(right - left, 1), bottom - top);
            return true;
        }

        bool ITextInputClient.PositionAt(Vector2 point, out int position)
        {
            if (!LaidOut(out _))
            {
                position = 0;
                return false;
            }

            // A pointer's local position starts at the field's border box.
            position = OffsetAt(point - WindowOrigin(_tree, _field), out _);
            return true;
        }

        void ITextInputClient.Replace(int start, int end, ReadOnlySpan<char> text)
        {
            if (options.ReadOnly)
            {
                return;
            }

            int length = _editor.Text.Length;
            start = Math.Clamp(start, 0, length);
            end = Math.Clamp(end, start, length);
            string inserted = text.ToString();
            string? copy = WholePairs(ref start, ref end, inserted);
            if (_composition is { } composition)
            {
                // Committed text that comes inside a composition is the composition's, recorded when it ends.
                int from = Math.Min(start, composition.Start);
                int to = Math.Max(end, composition.End) - (end - start) + inserted.Length;
                _editor.Compose(start, end, inserted, start + inserted.Length);
                SetComposition((from, Math.Max(from, to)));
                _clauseCount = 0;
                Written(copy);
                return;
            }

            string before = _editor.Text;
            bool changed = _editor.ReplaceRange(start, end, inserted, Now());
            if (_editor.Reshaped)
            {
                // Text the formatters changed (MaxLength among them), or refused, is told back, as a commit's is: from the text the
                // input method wrote in its copy.
                _preferredX = null;
                _known = copy ?? string.Concat(before.AsSpan(0, start), inserted, before.AsSpan(end));
                Changed(selectionOnly: false);
            }
            else if (changed)
            {
                _preferredX = null;
                Written(copy);
            }
        }

        // Grows a range that would leave half of a character (TextEditor.KeepPairs). Returns the text the input method then has in
        // its copy, which differs from the field's, or null when the range stayed.
        private string? WholePairs(ref int start, ref int end, ReadOnlySpan<char> inserted)
        {
            (int from, int to) = (start, end);
            TextEditor.KeepPairs(_editor.Text, ref start, ref end, inserted);
            return (from, to) == (start, end) ? null : string.Concat(_editor.Text.AsSpan(0, from), inserted, _editor.Text.AsSpan(to));
        }

        // After an input method's write: told nothing, as its copy has the text, or told the difference from the copy given.
        private void Written(string? copy)
        {
            if (copy is null)
            {
                FromInputMethod(selectionOnly: false);
                return;
            }

            _known = copy;
            Changed(selectionOnly: false);
        }

        void ITextInputClient.Compose(int start, int end, ReadOnlySpan<char> text, int cursor, ReadOnlySpan<ImeAttributeRun> clauses)
        {
            if (options.ReadOnly)
            {
                return;
            }

            if (_composition is null)
            {
                _composeBase = _editor.Text;
                _composeBaseSelection = _editor.Selection;
            }

            int length = _editor.Text.Length;
            start = Math.Clamp(start, 0, length);
            end = Math.Clamp(end, start, length);
            string? copy = WholePairs(ref start, ref end, text);
            _editor.Compose(start, end, text.ToString(), start + Math.Clamp(cursor, 0, text.Length));
            SetComposition((start, start + text.Length));
            if (_clauses.Length < clauses.Length)
            {
                _clauses = new ImeAttributeRun[clauses.Length];
                _clauseLooks = new SpanStyle[clauses.Length];
            }

            _clauseCount = clauses.Length;
            for (int i = 0; i < clauses.Length; i++)
            {
                _clauses[i] = clauses[i];
                _clauseLooks[i] = LookOf(clauses[i]);
            }

            _preferredX = null;
            Written(copy);
        }

        void ITextInputClient.EndComposition()
        {
            if (_composition is not { } composition)
            {
                return;
            }

            SetComposition(null);
            _clauseCount = 0;
            bool reshaped = _editor.EndComposition(_composeBase, _composeBaseSelection, composition.Start, composition.End, Now());
            _composeBase = string.Empty;

            // A commit the formatters changed (MaxLength among them) is told back: the input method's copy holds what it composed
            // (design §4.7).
            if (reshaped)
            {
                Changed(selectionOnly: false);
            }
            else
            {
                FromInputMethod(selectionOnly: false);
            }
        }

        // A change the input method made, which is not told back to it.
        private void FromInputMethod(bool selectionOnly)
        {
            _fromInputMethod = true;
            try
            {
                Changed(selectionOnly);
            }
            finally
            {
                _fromInputMethod = false;
            }
        }

        private TimeSpan Now() => _tree.Time.GetElapsedTime(0);

        // The caret shows again, and blinks from there at Windows' interval while the field has the focus.
        private void RestartBlink()
        {
            _caretShown = true;
            _shownAt = Now();
            Invalidation.Invalidate(_tree, _caret, ChangeKind.Color);
            if (!Focused || _tree.TextEditing.CaretBlink is not { } interval)
            {
                StopBlink();
                return;
            }

            // The timer ticks on the thread pool, and the blink posts itself to the UI thread's context: with none, the caret stays.
            _ui ??= SynchronizationContext.Current;
            if (_ui is null)
            {
                StopBlink();
                return;
            }

            if (_timer is null)
            {
                _timer = _tree.Time.CreateTimer(static state => ((TextFieldState)state!).Tick(), this, interval, interval);
            }
            else
            {
                _ = _timer.Change(interval, interval);
            }
        }

        private void StopBlink()
        {
            _timer?.Dispose();
            _timer = null;
            _caretShown = true;
        }

        // A tick of the timer, which may come on another thread: the blink runs on the UI thread.
        private void Tick()
        {
            if (SynchronizationContext.Current != _ui)
            {
                _ui!.Post(_tick, this);
            }
            else
            {
                Blink();
            }
        }

        private void Blink()
        {
            if (_timer is null || !_tree.Nodes.IsAlive(_caret))
            {
                return;
            }

            // A tick posted before the caret was shown again is no tick of this blink. The system's timer counts on a coarser clock
            // than the timestamp and can tick a little early, so half of the interval tells the two apart.
            if (_tree.TextEditing.CaretBlink is { } interval && Now() - _shownAt < interval / 2)
            {
                return;
            }

            _caretShown = !_caretShown;
            Invalidation.Invalidate(_tree, _caret, ChangeKind.Color);
        }
    }
}
