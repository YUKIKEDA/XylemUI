using System.Globalization;
using System.Numerics;
using XylemUI.Text;
using XylemUI.Text.LineBreak;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The code field (design §13.1, "文書とコードの表示", "コードの欄").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a code field (design §13.1, "文書とコードの表示"): a field of many lines over a <see cref="TextBuffer"/>, which shapes and
    /// draws the lines it shows alone, so that typing and scrolling cost the same in a text of any length. It takes the keys, the
    /// pointer, the clipboard, and the input method as a text field of many lines does, and beside them: line numbers, the colors a
    /// <see cref="LineTokenizer"/> tells, a border around the caret's line, Tab and Shift+Tab to indent (Control+M makes them move the
    /// focus instead), Enter that keeps the indent, Home that goes to the first character of the line first, copy and cut that take the
    /// whole line when nothing is selected, Control+G to go to a line, and Control+F to find a text. With <see
    /// cref="CodeFieldOptions.Language"/> it also closes pairs, types over them, puts them around a selection, and indents after brackets.
    /// Its lines are not wrapped. It scrolls until the last line is at the top. It has no background or border of its own.
    /// </summary>
    /// <param name="buffer">The text. A change the app makes moves the selection with the text and forgets the undo.</param>
    /// <param name="options">What the field does beyond holding the text; <see langword="null"/> for the defaults.</param>
    /// <returns>
    /// The field, or, with <see cref="CodeFieldOptions.GoToLineBar"/> or <see cref="CodeFieldOptions.FindBar"/>, a box
    /// around the field and its bars: the label of a <see cref="Field"/> names the field in both, and a name given to the box is not the
    /// field's.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="CodeFieldOptions.TabSize"/> is less than 1 or more than 16.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element CodeField(TextBuffer buffer, CodeFieldOptions? options = null)
    {
        UiThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(buffer);
        options ??= new CodeFieldOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.TabSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.TabSize, 16);
        return new CodeFieldState(buffer, options).Build();
    }

    // One code field: its editor, its lines on the screen, and the nodes that give it its size.
    private sealed partial class CodeFieldState : ITextInputClient
    {
        private readonly TextBuffer _buffer;
        private readonly CodeFieldOptions _options;
        private readonly CodeEditor _editor;
        private readonly CodeTokens? _tokens;
        private readonly ScrollState _scroll = new();
        private readonly Signal<int> _lineCount;
        private readonly SpanStyle[] _styles = new SpanStyle[(int)TokenKind.Invalid + 1];
        private readonly TextRangeWriter _ranges = new();

        // The lines to be used again for others.
        private readonly Stack<CodeLine> _free = new();

        // The bar that goes to a line: whether it is open, and the text typed.
        private readonly Signal<bool> _goTo = Signal.Create(false);
        private readonly Signal<string> _goToText = Signal.Create(string.Empty);
        private CodeFieldColors _colors;
        private UiTree _tree = null!;
        private NodeHandle _field;

        // The field's size comes from two leaves with no text that are as many lines high as the text: the ruler, in the flow, which
        // also gives the lines their style and height; and _above, one line less, in the layer _tail over the field, with the box _view
        // below it, as high as the field and as wide as the widest line seen. The layer adds to what the field scrolls to and not to the
        // field's own size, so that the last line can go to the top.
        private NodeHandle _content;
        private NodeHandle _ruler;
        private NodeHandle _above;
        private NodeHandle _view;

        // The layer the lines are drawn on, which stays over the field while it scrolls.
        private NodeHandle _layer;
        private IClipboard? _clipboard;
        private CaretTimer _blink = null!;

        // The lines on the screen in their order, from _first, and one line apart, for what asks of a line that is not on the screen.
        private CodeLine?[] _shown = [];
        private CodeLine?[] _next = [];
        private int _first;
        private int _shownCount;
        private CodeLine? _apart;

        // The widest line seen, and the width the layout knows.
        private float _widest;
        private int _widestLine = -1;
        private float _laidWidth = -1;

        // The width of a digit, for the style and the fonts it was measured with, and the room of the line numbers.
        private float _digit;
        private TextStyleKey _digitStyle;
        private int _digitFonts = -1;
        private float _gutter;

        // Whether the last frame drew lines the tokenizer had not reached.
        private bool _tokensOwed;

        // Whether the caret is to be brought into view when the lines are drawn next.
        private bool _revealOwed;
        private float? _preferredX;

        private int _dragUnit;
        private TextSelection _dragStart;
        private bool _dragging;

        // Whether Tab moves the focus rather than indents (Control+M).
        private bool _tabMovesFocus;

        // The clauses of the text being composed, from its start, and those of one line.
        private ImeAttributeRun[] _clauses = [];
        private SpanStyle[] _clauseLooks = [];
        private ImeAttributeRun[] _lineClauses = [];
        private int _clauseCount;

        // What the input method knows: the selection, and where the text was on the screen. A change it made itself is not told back.
        private TextSelection _knownSelection;
        private Vector2 _knownOrigin = new(float.NaN);
        private bool _fromInputMethod;
        private bool _layoutOwed;

        // The line the open bar shows, and where the text was when it opened.
        private int _goToLine = -1;
        private Vector2 _goToFrom;

        private Signal<int>? _canEpoch;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;

        // Tells what Tab does now, when the keys changed it; none for a field made outside a window.
        private BurstAnnouncer? _tabAnnouncer;

        public CodeFieldState(TextBuffer buffer, CodeFieldOptions options)
        {
            _buffer = buffer;
            _options = options;
            _tokens = options.Tokenizer is { } tokenizer ? new CodeTokens(buffer, tokenizer, options.TokenizeLimit, TokensRead) : null;
            _editor = new CodeEditor(
                buffer,
                options.TabSize,
                options.IndentWithSpaces,
                BufferChanged,
                options.Language,
                _tokens is { } tokens ? tokens.PlacesIfTyped : null
            );
            _lineCount = Signal.Create(buffer.LineCount);
        }

        private bool Focused => _tree.Nodes.IsAlive(_field) && (_tree.Nodes.GetRef(_field).Pseudo & PseudoState.Focused) != 0;

        private TextLeaf Ruler => _tree.Nodes.GetRef(_ruler).Text!;

        private float LineHeight => LayoutEngine.EmptyTextLine(Ruler).Height;

        private float CaretWidth => Math.Max(1, _tree.TextEditing.CaretWidth);

        public Element Build()
        {
            Element ruler = Elements.Text(string.Empty);
            _tree = ruler.Tree!;
            _ = Clipboard.Current.TryUseInside(out _clipboard);
            _ruler = ruler.Node;
            Element content = Column(ruler);
            _content = content.Node;
            _tree.SetStyle(_content, _tree.WrittenStyleOf(_content) with { FlexShrink = 0, MinWidth = Length.Percent(1) });
            Element above = Elements.Text(string.Empty);
            _above = above.Node;
            Element view = Box();
            _view = view.Node;
            Element tail = Column(above, view).Absolute(left: 0, top: 0).HitTestVisible(false);
            _tree.SetStyle(tail.Node, _tree.WrittenStyleOf(tail.Node) with { Height = Length.Percent(1) });
            Element layer = Box().Draw(Draw).Pinned(0, 0, 0, 0);
            _layer = layer.Node;
            _blink = new CaretTimer(_tree, _layer);
            Element field = Column(content, tail, layer);
            _field = field.Node;
            _tree.SetUnselectable(_field);
            foreach (NodeHandle leaf in (ReadOnlySpan<NodeHandle>)[_ruler, _above])
            {
                _tree.SetStyle(leaf, _tree.WrittenStyleOf(leaf) with { FlexShrink = 0 });
            }

            FitView();
            FitLines();
            _ = field
                .Focusable()
                .Cursor(CursorKind.IBeam)
                .Overflow(XylemUI.Overflow.Scroll, XylemUI.Overflow.Scroll)
                .ScrollState(_scroll)
                .PartKeyContext(
                    PrimitiveKeyBindings.TextFieldContext + " " + PrimitiveKeyBindings.MultilineContext + " " + PrimitiveKeyBindings.CodeFieldContext
                )
                .On(KeyEventKind.Down, EventPhase.Bubble, KeyDown)
                .OnActionsOf<TextAction>(Act, Can)
                .OnTextInput(EventPhase.Bubble, TextInput)
                .On(PointerEventKind.Down, EventPhase.Bubble, PointerDown)
                .On(PointerEventKind.Move, EventPhase.Bubble, PointerMove)
                .On(PointerEventKind.Up, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, PointerCancel)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut)
                .ScrollBars(_options.ScrollBars);
            _tree.SetTextInputClient(_field, this);
            _strings = PrimitiveStrings.Use();
            _tabAnnouncer = BurstAnnouncer.Use(_tree, AnnouncePriority.Normal, strings =>
                _tabMovesFocus ? strings.CodeFieldTabLeaves : strings.CodeFieldTabIndents
            );
            _ = Effect.Create(() => Describe(_strings.Get()));
            _ = Effect.Create(TakeLooks);
            Scope.OnCleanup(_blink.Stop);
            Scope.OnCleanup(_editor.Stop);
            if (_tokens is { } tokens)
            {
                Scope.OnCleanup(tokens.Stop);
            }

            if (FieldContext.Current.Use() is { CanAttach: true } around)
            {
                around.Attach(field);
            }

            return (_options.GoToLineBar is null && _options.FindBar is null ? field : WithBars(field)).OnActionsOf<CodeFieldAction>(ActOnCode);
        }

        // The field in a box with its bars over its top right, one of which is there while it is open.
        private Element WithBars(Element field)
        {
            LayoutStyle style = _tree.WrittenStyleOf(_field);
            _tree.SetStyle(_field, style with { FlexGrow = 1, FlexShrink = 1, MinHeight = Length.Px(0) });
            NodeHandle goToBar = default;
            Element[] parts =
            [
                field,
                .. _options.GoToLineBar is { } goTo ? [GoToLinePart(goTo, made => goToBar = made)] : (Element[])[],
                .. _options.FindBar is { } find ? [FindPart(find)] : (Element[])[],
            ];
            Element box = Column(parts).PartKeyContext(PrimitiveKeyBindings.CodeFieldContext);
            _tree.SetFocusTarget(box.Node, _field);

            if (_options.GoToLineBar is not null)
            {
                // After the bar is in its place: it takes the focus.
                _ = Effect.Create(() =>
                {
                    if (_goTo.Get() && _tree.Nodes.IsAlive(goToBar))
                    {
                        _ = _tree.WindowOfPart(_field).Focus.FocusFirstIn(goToBar);
                    }
                });
                _ = Effect.Create(() => ShowLineTyped(_goToText.Get()));
            }

            if (_finder is null)
            {
                return box;
            }

            FollowFind();
            return box.OnActionsOf<FindAction>(ActOnFind);
        }

        private Element GoToLinePart(Func<GoToLineLook, Element> bar, Action<NodeHandle> shown) => Show(_goTo, () =>
            {
                Element made = Column(bar(new GoToLineLook(_goToText, _lineCount, ConfirmLine, CloseGoToLine)))
                    .Absolute(top: 0, right: 0)
                    .PartKeyContext(PrimitiveKeyBindings.GoToLineBarContext);
                shown(made.Node);
                return made;
            });

        // The theme's looks, taken again when a signal they read changes: the colors, the backgrounds, and the decorations alone, so
        // that no look moves the text.
        private void TakeLooks()
        {
            _colors = _options.Colors?.Invoke() ?? default;
            for (int i = 0; i < _styles.Length; i++)
            {
                SpanStyle style = _options.TokenStyle?.Invoke((TokenKind)i) ?? default;
                _styles[i] = new SpanStyle(Color: style.Color, Background: style.Background, Decoration: style.Decoration);
            }

            ForgetLooks();
            Repaint();
        }

        private void ForgetLooks()
        {
            foreach (CodeLine? line in _shown.AsSpan(0, _shownCount))
            {
                line!.Looked = false;
            }
        }

        private void Repaint() => Invalidation.Invalidate(_tree, _layer, ChangeKind.Color);

        // Gives the layout the number of lines.
        private void FitLines()
        {
            int count = _buffer.LineCount;
            _tree.SetTextLineLimits(_ruler, count, 0);
            _tree.SetTextLineLimits(_above, count - 1, 0);

            // A leaf of no lines is one line high.
            _tree.SetStyle(_above, _tree.WrittenStyleOf(_above) with { Hidden = count == 1 });
        }

        // Gives the layout the width of the widest line seen, with the room of the caret after it.
        private void FitView()
        {
            float left = _tree.Nodes.GetRef(_content).Layout.Rect.X - _tree.Nodes.GetRef(_field).Layout.Border.Left;
            float width = left + _gutter + _widest + CaretWidth;
            if (width != _laidWidth)
            {
                _laidWidth = width;
                _tree.SetStyle(_view, _tree.WrittenStyleOf(_view) with { FlexShrink = 0, Width = Length.Px(width), Height = Length.Percent(1) });
            }
        }

        // After each change of the text, by the user or the app, with the selection moved.
        private void BufferChanged(TextBufferChange change)
        {
            int before = _lineCount.Peek();
            var lines = LineChange.Of(_buffer, change, before);
            _tokens?.Changed(lines);
            _read?.Changed(lines);
            if (Finding)
            {
                _finder!.Changed(change);
            }

            foreach (CodeLine? line in _shown.AsSpan(0, _shownCount))
            {
                Follow(line!, lines);
            }

            if (_apart is { } apart)
            {
                Follow(apart, lines);
            }

            if (_widestLine >= lines.First && _widestLine <= lines.OldLast)
            {
                // The lines on the screen are measured again when they are drawn.
                (_widest, _widestLine) = (0, -1);
            }
            else if (_widestLine > lines.OldLast)
            {
                _widestLine += lines.Added;
            }

            if (_buffer.LineCount != before)
            {
                FitLines();
                _lineCount.Set(_buffer.LineCount);
            }

            if (!_fromInputMethod && Focused)
            {
                _tree.WindowOfPart(_field).TextInput?.TextChanged(change.Start, change.OldEnd, change.NewEnd);
            }

            if (!_editor.Writing)
            {
                Moved(reveal: false);
            }
        }

        private static void Follow(CodeLine line, in LineChange lines)
        {
            if (line.Line > lines.OldLast)
            {
                line.Line += lines.Added;
            }
            else if (line.Line >= lines.First)
            {
                line.Fresh = false;
                if (line.Line > lines.Last)
                {
                    line.Line = -1;
                }
            }
        }

        // After an edit or a move of the selection: the input method is told, and the caret shows and blinks again.
        private void Moved(bool reveal)
        {
            if (_canEpoch is { } epoch)
            {
                epoch.Set(epoch.Peek() + 1);
            }

            TextSelection selection = _editor.Selection;
            if (!_fromInputMethod && Focused && selection != _knownSelection)
            {
                _tree.WindowOfPart(_field).TextInput?.SelectionChanged();
            }

            bool moved = selection != _knownSelection;
            _knownSelection = selection;
            _tree.MarkAccessibilitySelf(_field);
            if (Finding)
            {
                if (moved && Focused)
                {
                    // The user went on in the text: a search that is not done yet no longer takes the selection to a match.
                    (_toFirst, _steps) = (false, 0);
                }

                _findFrom = selection.Start;
                CountMatches();
            }

            if (reveal)
            {
                _revealOwed = true;

                // The width of the caret's line goes to this frame's layout, so that the field can scroll to its end.
                if (Measured)
                {
                    _ = LineOf(_buffer.LineAt(selection.Caret));
                    FitView();
                }
            }

            _blink.Restart(Focused);
        }

        private bool Measured => _tree.Text is not null && Ruler.Shaped is { Valid: true };

        // The lines the layout made room for, after a layout pass when an edit left one to be run.
        private bool LaidOut()
        {
            LayoutEngine.RunLayoutPass(_tree);
            return Measured && LineHeight > 0;
        }

        // A line with its text laid out: one on the screen, or the one apart.
        private CodeLine LineOf(int line)
        {
            int guess = line - _first;
            CodeLine? found = guess >= 0 && guess < _shownCount && _shown[guess]!.Line == line ? _shown[guess] : null;
            for (int i = 0; i < _shownCount && found is null; i++)
            {
                found = _shown[i]!.Line == line ? _shown[i] : null;
            }

            if (found is null)
            {
                found = _apart ??= NewLine();
                if (found.Line != line)
                {
                    found.Line = line;
                    found.Fresh = false;
                }
            }

            Fill(found);
            if (!LayoutEngine.IsShaped(found.Text.Leaf))
            {
                found.Text.Placed?.Forget();
            }

            Widen(line, LayoutEngine.LayOutText(_tree.Text!, found.Text.Leaf, float.PositiveInfinity).Width);
            return found;
        }

        // The style of the lines comes with their text (Fill), as this field's may change.
        private CodeLine NewLine() => new(DefaultTextStyle(Ruler.Style.Language));

        private void Widen(int line, float width)
        {
            if (width > _widest)
            {
                (_widest, _widestLine) = (width, line);
            }
        }

        // Writes a line's text when it is not the text now, and its style.
        private void Fill(CodeLine line)
        {
            if (!line.Fresh)
            {
                int start = _buffer.LineStart(line.Line);
                line.Write(_editor.Read(start, Math.Min(_editor.LineEnd(line.Line), start + CodeLine.Longest + 1)), _options.TabSize);
            }

            _ = line.Text.Leaf.SetStyle(Ruler.Style);
        }

        // Writes the looks of a line on the screen: its tokens, read when the state before the line is known, and the clauses of the text
        // being composed. A line whose state is not known keeps the colors it had, or has none until it is.
        private void Dress(CodeLine line)
        {
            ReadOnlySpan<Token> tokens = default;
            object? before = null;
            bool known = _tokens is { Active: true } active && active.TryStateBefore(line.Line, out before);
            bool stale = !line.Colored || !line.Looked || !Equals(line.Before, before);
            if (known && (stale || line.Line == _tokens!.Done))
            {
                tokens = _tokens!.Tokenize(line.Line);
            }

            if (_tokens is { Active: true } && !known)
            {
                _tokensOwed = true;
            }

            if (!line.Looked || (known && stale) || (line.Colored && _tokens is not { Active: true }))
            {
                line.Look(_ranges, tokens, _styles, ClausesOn(line.Line), _clauseLooks);
                line.Colored = known;
                line.Before = before;
            }
        }

        // The clauses of the text being composed, from a line's start; none on the lines it is not on.
        private ReadOnlySpan<ImeAttributeRun> ClausesOn(int line)
        {
            if (_clauseCount == 0 || _editor.Composition is not { } composing)
            {
                return default;
            }

            int start = _buffer.LineStart(line);
            if (composing.End <= start || composing.Start > _editor.LineEnd(line))
            {
                return default;
            }

            for (int i = 0; i < _clauseCount; i++)
            {
                ImeAttributeRun clause = _clauses[i];
                _lineClauses[i] = clause with
                {
                    Start = composing.Start + clause.Start - start,
                    End = Math.Min(composing.Start + clause.End, composing.End) - start,
                };
            }

            return _lineClauses.AsSpan(0, _clauseCount);
        }

        // Keeps the lines from one to another as the lines on the screen: those there already stay, and the others are used again.
        private void ShowLines(int first, int last)
        {
            int count = last - first + 1;
            if (_next.Length < count)
            {
                _next = new CodeLine?[Math.Max(count, _next.Length * 2)];
            }

            for (int i = 0; i < _shownCount; i++)
            {
                CodeLine line = _shown[i]!;
                _shown[i] = null;
                if (line.Line >= first && line.Line <= last)
                {
                    _next[line.Line - first] = line;
                }
                else
                {
                    _free.Push(line);
                }
            }

            for (int i = 0; i < count; i++)
            {
                if (_next[i] is null)
                {
                    CodeLine line = _free.TryPop(out CodeLine? used) ? used : NewLine();
                    line.Line = first + i;
                    line.Fresh = false;
                    _next[i] = line;
                }
            }

            (_shown, _next) = (_next, _shown);
            (_first, _shownCount) = (first, count);
        }

        // The room of the line numbers: as many digits as the last line's number has, one digit's width before them and two after.
        private void MeasureGutter()
        {
            TextLeaf ruler = Ruler;
            if (!TextStyleKey.Same(ruler.Style, _digitStyle) || _digitFonts != ruler.Shaped!.FontGeneration)
            {
                _digitStyle = ruler.Style;
                _digitFonts = ruler.Shaped!.FontGeneration;
                _digit = _tree.TextWidth(_content, "0", ruler.Style.Language);
            }

            int digits = 1;
            for (int count = _buffer.LineCount; count >= 10; count /= 10)
            {
                digits++;
            }

            _gutter = _options.LineNumbers ? (digits + 3) * _digit : 0;
        }

        // Draws the lines on the screen, at the scroll position of this frame. The layer stays in its place while the field scrolls, so
        // that no part of the text is drawn far from the origin.
        private void Draw(DrawingContext context, Rect bounds)
        {
            if (!Measured || LineHeight <= 0)
            {
                return;
            }

            MeasureGutter();
            TellLayout();
            Reveal();
            (float height, float baseline) = LayoutEngine.EmptyTextLine(Ruler);
            Vector2 offset = _scroll.OffsetValue;
            Vector2 origin = ContentOrigin();
            double top = ChooseLines(bounds.Height);
            int first = _first;
            int last = _first + _shownCount - 1;
            _tokensOwed = false;
            bool active = _tokens is { Active: true };
            _tokens?.Advance(first);
            for (int i = 0; i < _shownCount; i++)
            {
                CodeLine line = _shown[i]!;
                Fill(line);
                Dress(line);
                Widen(line.Line, context.LayoutText(line.Text, float.PositiveInfinity).Width);
            }

            float textLeft = bounds.X + origin.X + _gutter;
            TextSelection selection = _editor.Selection;
            bool focused = Focused;
            int caretLine = _buffer.LineAt(selection.Caret);
            int marked =
                _goToLine >= 0 ? _goToLine
                : selection.IsCollapsed ? caretLine
                : -1;
            if (marked >= first && marked <= last)
            {
                float y = bounds.Y + (float)(top + ((double)marked * height));
                Color border = _colors.CurrentLineBorder ?? Lighter(0.2f);
                context.FillRect(
                    bounds.X + origin.X,
                    y,
                    Math.Max(0, bounds.Width - origin.X),
                    height,
                    default(Color),
                    default,
                    new Border(new BorderWidths(1), border)
                );
            }

            using (context.PushClip(textLeft, bounds.Y, Math.Max(0, bounds.X + bounds.Width - textLeft), bounds.Height, default))
            {
                for (int i = 0; i < _shownCount; i++)
                {
                    CodeLine line = _shown[i]!;
                    float y = bounds.Y + (float)(top + ((double)line.Line * height));
                    float x = textLeft - offset.X;
                    if (Finding)
                    {
                        MarkMatches(context, line, x, y, height, bounds.X + bounds.Width - textLeft);
                    }

                    Select(context, line, x, y, height, focused ? selection : default);
                    context.DrawText(line.Text, x, y + baseline - BaselineOf(line.Text.Leaf, baseline));
                }

                if (focused && selection.IsCollapsed && _blink.Shown && caretLine >= first && caretLine <= last)
                {
                    CodeLine line = _shown[caretLine - first]!;
                    float x = textLeft - offset.X + XOf(line, selection.Caret - _buffer.LineStart(caretLine));
                    float y = bounds.Y + (float)(top + ((double)caretLine * height));
                    context.FillLine(x, y, CaretWidth, height, LineAxis.Width, ForegroundOf(_tree, _field));
                }
            }

            if (_options.LineNumbers)
            {
                DrawNumbers(context, textLeft, bounds.Y, top, height, baseline, caretLine);
            }

            FitView();
            if (active && _tokens is not { Active: true })
            {
                // The tokenizer threw: the lines drawn with colors before it did lose them.
                Repaint();
            }

            _tokens?.Continue();
        }

        private void DrawNumbers(DrawingContext context, float textLeft, float layerTop, double top, float height, float baseline, int caretLine)
        {
            Color number = _colors.LineNumber ?? Lighter(0.6f);
            Color current = _colors.CurrentLineNumber ?? ForegroundOf(_tree, _field);
            for (int i = 0; i < _shownCount; i++)
            {
                CodeLine line = _shown[i]!;
                line.WriteNumber();
                _ = line.Number.Leaf.SetStyle(Ruler.Style);
                float width = context.LayoutText(line.Number, float.PositiveInfinity).Width;
                float y = layerTop + (float)(top + ((double)line.Line * height)) + baseline - BaselineOf(line.Number.Leaf, baseline);
                context.DrawText(line.Number, textLeft - (2 * _digit) - width, y, line.Line == caretLine ? current : number);
            }
        }

        // The selected part of a line: the background as high as the line, past its end where the line break is selected too, and the
        // color of the glyphs, which the line's own selection gives them.
        private void Select(DrawingContext context, CodeLine line, float x, float y, float height, TextSelection selection)
        {
            int start = _buffer.LineStart(line.Line);
            int length = _editor.LineEnd(line.Line) - start;
            int from = selection.Start - start;
            int to = selection.End - start;
            bool any = !selection.IsCollapsed && from <= length && to > 0;
            int shownFrom = any ? line.ToShown(Math.Max(0, from)) : 0;
            int shownTo = any ? line.ToShown(Math.Min(length, to)) : 0;
            if (shownTo > shownFrom || line.Text.Leaf.Selection is not null)
            {
                _ = (line.Text.Leaf.Selection ??= new LeafSelection()).Set(shownFrom, shownTo, default(Color), null);
            }

            if (any)
            {
                FillPart(context, line, x, y, height, from, to, _tree.TextEditing.SelectionBackground);
            }
        }

        // Fills behind a part of a line that is not empty, from the line's start or after it, and the room of its line break when the
        // part goes past its end.
        private void FillPart(DrawingContext context, CodeLine line, float x, float y, float height, int from, int to, Color background)
        {
            int length = _editor.LineEnd(line.Line) - _buffer.LineStart(line.Line);
            if (TextCaret.CommittedLayout(line.Text.Leaf) is { Lines: [{ Span.Turned: true } or { Span.RightToLeft: true }, ..] } layout)
            {
                // The parts of the line that hold the selection, and the line break's room right of them all.
                LaidLine laid = layout.Lines[0];
                int glyph = 0;
                float right = line.Text.Leaf.FirstPen(laid);
                (int shownFrom, int shownTo) = (line.ToShown(Math.Max(0, from)), line.ToShown(Math.Min(length, to)));
                while (TextCaret.NextPart(line.Text.Leaf, laid, shownFrom, shownTo, ref glyph, ref right, out float left))
                {
                    context.FillRect(x + left, y, right - left, height, background);
                }

                if (to > length)
                {
                    context.FillRect(x + right, y, _digit, height, background);
                }
            }
            else
            {
                float left = XOf(line, Math.Max(0, from));
                float right = XOf(line, Math.Min(length, to)) + (to > length ? _digit : 0);
                context.FillRect(x + left, y, right - left, height, background);
            }
        }

        // The field's text color, less opaque.
        private Color Lighter(float share)
        {
            Color color = ForegroundOf(_tree, _field);
            return color with { A = (byte)(color.A * share) };
        }

        // The baseline of a text's line, which a font chosen for its characters may put elsewhere than the field's font does.
        private static float BaselineOf(TextLeaf leaf, float empty) =>
            TextCaret.CommittedLayout(leaf) is { Lines: { IsEmpty: false } lines }
                ? LayoutEngine.TextLine(leaf, leaf.Shaped!.Result!, lines[0].Span).Baseline
                : empty;

        // Where a position of a line is, from the line's left.
        private static float XOf(CodeLine line, int offset) =>
            line.Text.Leaf.Length == 0 ? 0 : TextCaret.CaretGeometry(line.Text.Leaf, line.ToShown(offset), Affinity.Downstream).Rect.X;

        // The first line's top left at no scroll, from the field's padding box.
        private Vector2 ContentOrigin()
        {
            ref readonly LayoutState field = ref _tree.Nodes.GetRef(_field).Layout;
            Rect content = _tree.Nodes.GetRef(_content).Layout.Rect;
            return new Vector2(content.X - field.Border.Left, content.Y - field.Border.Top);
        }

        // Where the first line's top left is in the window, and the text's, after the line numbers.
        private Vector2 TextOrigin()
        {
            Rect content = _tree.Nodes.GetRef(_content).Layout.Rect;
            return WindowOrigin(_tree, _field) + new Vector2(content.X + _gutter, content.Y) - _scroll.OffsetValue;
        }

        // Scrolls to the nearest position that shows the caret, when a key or an edit moved it. The lines are drawn after it, at the new
        // position.
        private void Reveal()
        {
            if (!_revealOwed)
            {
                return;
            }

            _revealOwed = false;
            int caret = _editor.Selection.Caret;
            int at = _buffer.LineAt(caret);
            float x = XOf(LineOf(at), caret - _buffer.LineStart(at));
            float height = LineHeight;
            Vector2 origin = ContentOrigin();
            Size viewport = _scroll.ViewportValue;
            Vector2 offset = _scroll.OffsetValue;
            float y = origin.Y + (at * height);
            float room = viewport.Width - origin.X - _gutter - CaretWidth;
            offset.X =
                x < offset.X ? x
                : x > offset.X + room ? x - Math.Max(0, room)
                : offset.X;

            // The first line brings the padding above it into view too.
            offset.Y =
                y < offset.Y ? (at == 0 ? 0 : y)
                : y + height > offset.Y + viewport.Height ? y + height - viewport.Height
                : offset.Y;
            if (offset != _scroll.OffsetValue)
            {
                _scroll.ScrollTo(offset);
            }
        }

        // A part read on the pool was taken.
        private void TokensRead()
        {
            if (_tree.Nodes.IsAlive(_layer) && (_tokensOwed || !_tokens!.Active))
            {
                Repaint();
            }
        }

        private void FocusIn(in FocusEvent e)
        {
            if (e.TargetNode == _field)
            {
                // The app may have bound the keys anew since.
                Describe(_strings.Get());
                _goTo.Set(false);

                // The window becoming active again is no entry: the field stays where the user left it.
                Moved(reveal: !e.IsWindowReturn && _tree.WindowOfPart(_field).Focus.LastInputWasKeyboard);
            }
        }

        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode != _field)
            {
                return;
            }

            if (_editor.Composition is not null && _tree.WindowOfPart(_field).Focus.Focused != _field)
            {
                ((ITextInputClient)this).EndComposition();
            }

            _blink.Stop();
            _dragging = false;
            Repaint();
        }

        private void TextInput(in TextInputEvent e)
        {
            if (e.TargetNode != _field || _options.ReadOnly)
            {
                return;
            }

            e.StopPropagation();
            if (_editor.Composition is null)
            {
                _ = Edit(_editor.Type(e.Text, e.Timestamp));
            }
        }

        private void KeyDown(in KeyEvent e)
        {
            if (e.TargetNode == _field && !e.PrefersCharacter && _editor.Composition is not null)
            {
                // The keys while composing are the input method's, not the field's commands (design §4.7).
                e.StopPropagation();
            }
        }

        private void Act(in ActionEvent<TextAction> e)
        {
            if (e.TargetNode != _field || _editor.Composition is not null || !Run(e.Action, Now()))
            {
                e.Propagate();
            }
        }

        private bool Can(TextAction action)
        {
            _ = (_canEpoch ??= Signal.Create(0)).Get();
            TextSelection selection = _editor.Selection;
            return action.Command switch
            {
                TextCommand.Paste => !_options.ReadOnly && _clipboard?.HasText() == true,
                TextCommand.SelectAll => selection.Length < _buffer.Length,
                TextCommand.Undo => !_options.ReadOnly && _editor.CanUndo,
                TextCommand.Redo => !_options.ReadOnly && _editor.CanRedo,
                TextCommand.Cut or TextCommand.Delete or TextCommand.DeleteWord or TextCommand.Newline => !_options.ReadOnly,
                TextCommand.Submit => false,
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
                    return Move(
                        !select && !selection.IsCollapsed ? (forward ? selection.End : selection.Start) : _editor.Character(selection.Caret, forward),
                        select
                    );
                case TextCommand.Word:
                    return Move(_editor.Word(selection.Caret, forward), select);
                case TextCommand.Line:
                    return Move(forward ? _editor.LineEnd(_buffer.LineAt(selection.Caret)) : _editor.Home(selection.Caret), select);
                case TextCommand.Document:
                    return Move(forward ? _buffer.Length : 0, select);
                case TextCommand.Vertical or TextCommand.Page:
                    return Move(Vertical(page: action.Command == TextCommand.Page, forward), select, keepX: true);
                case TextCommand.Delete or TextCommand.DeleteWord:
                    return !_options.ReadOnly && Edit(_editor.Delete(forward, word: action.Command == TextCommand.DeleteWord, now));
                case TextCommand.Cut:
                    // The text leaves only when the clipboard took it, as in the text field.
                    return !_options.ReadOnly && (_clipboard?.SetText(_editor.Copied()) != true || Edit(_editor.Cut(now)));
                case TextCommand.Copy:
                    _ = _clipboard?.SetText(_editor.Copied());
                    return true;
                case TextCommand.Paste:
                    return !_options.ReadOnly && (_clipboard?.GetText() is not { Length: > 0 } pasted || Edit(_editor.Paste(pasted, now)));
                case TextCommand.SelectAll:
                    _editor.Select(new TextSelection(0, _buffer.Length));
                    Moved(reveal: false);
                    return true;
                case TextCommand.Undo:
                    return !_options.ReadOnly && Edit(_editor.Undo());
                case TextCommand.Redo:
                    return !_options.ReadOnly && Edit(_editor.Redo());
                case TextCommand.Newline:
                    return !_options.ReadOnly && Edit(_editor.Newline(now));
                default:
                    return false;
            }
        }

        // The field's own actions, on the field or on the box around it and its bar.
        private void ActOnCode(in ActionEvent<CodeFieldAction> e)
        {
            CodeCommand command = e.Action.Command;
            bool onText = e.TargetNode == _field && _editor.Composition is null;
            bool done = command switch
            {
                CodeCommand.Indent => onText && !_options.ReadOnly && !_tabMovesFocus && Edit(_editor.Indent(Now())),
                CodeCommand.Outdent => onText && !_options.ReadOnly && !_tabMovesFocus && Edit(_editor.Outdent(Now())),
                CodeCommand.ToggleTabMovesFocus => onText && ToggleTab(),
                CodeCommand.GoToLine => _options.GoToLineBar is not null && _editor.Composition is null && OpenGoToLine(),
                CodeCommand.ConfirmLine => _goTo.Peek() && Confirmed(),
                CodeCommand.CloseGoToLine => _goTo.Peek() && Closed(),
                _ => false,
            };
            if (!done)
            {
                e.Propagate();
            }
        }

        private bool ToggleTab()
        {
            _tabMovesFocus = !_tabMovesFocus;
            Describe(_strings.Get());
            _tabAnnouncer?.Changed();
            return true;
        }

        private bool OpenGoToLine()
        {
            if (!_goTo.Peek())
            {
                if (Finding)
                {
                    LeaveFind();
                }

                _goToFrom = _scroll.OffsetValue;
                _goToText.Set(string.Empty);
                _goTo.Set(true);
            }

            return true;
        }

        private bool Confirmed()
        {
            ConfirmLine();
            return true;
        }

        private bool Closed()
        {
            CloseGoToLine();
            return true;
        }

        // The line typed, or -1 for a text that is no number of a line. A number past the last line is the last line.
        private int LineTyped(string typed) =>
            uint.TryParse(typed.AsSpan().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out uint number) && number > 0
                ? (int)Math.Min(number, (uint)_buffer.LineCount) - 1
                : -1;

        // While the bar is open, the line typed is brought to the middle and marked; a text that is no line shows where the text was.
        private void ShowLineTyped(string typed)
        {
            if (!_goTo.Peek())
            {
                return;
            }

            int line = LineTyped(typed);
            _goToLine = line;
            if (line < 0)
            {
                _scroll.ScrollTo(_goToFrom);
            }
            else if (LaidOut())
            {
                _scroll.ScrollTo(new Vector2(0, ContentOrigin().Y + (((float)line + 0.5f) * LineHeight) - (_scroll.ViewportValue.Height / 2)));
            }

            Repaint();
        }

        private void ConfirmLine()
        {
            int line = LineTyped(_goToText.Peek());
            if (!_goTo.Peek() || line < 0)
            {
                return;
            }

            CommitComposition();
            _editor.MoveTo(_buffer.LineStart(line), extend: false);
            _preferredX = null;
            LeaveBar();
            Moved(reveal: true);
        }

        private void CloseGoToLine()
        {
            if (_goTo.Peek())
            {
                _scroll.ScrollTo(_goToFrom);
                LeaveBar();
                _revealOwed = false;
            }
        }

        // Gives the focus back to the text, which closes the bar.
        private void LeaveBar()
        {
            _goToLine = -1;
            _ = _tree.WindowOfPart(_field).Focus.Focus(_field);
            _goTo.Set(false);
        }

        private bool Edit(bool changed)
        {
            if (changed)
            {
                _preferredX = null;
                Moved(reveal: true);
            }

            return true;
        }

        private bool Move(int offset, bool extend, bool keepX = false)
        {
            if (!keepX)
            {
                _preferredX = null;
            }

            _editor.MoveTo(offset, extend);
            Moved(reveal: true);
            return true;
        }

        // The position a line or a page up or down, at the same x as the caret: the x of the first such move stays for the next.
        private int Vertical(bool page, bool forward)
        {
            int caret = _editor.Selection.Caret;
            if (!LaidOut())
            {
                return caret;
            }

            int line = _buffer.LineAt(caret);
            float x = _preferredX ??= XOf(LineOf(line), caret - _buffer.LineStart(line));
            int step = page ? Math.Max(1, (int)(_scroll.ViewportValue.Height / LineHeight)) : 1;
            if (forward ? line == _buffer.LineCount - 1 : line == 0)
            {
                return forward ? _buffer.Length : 0;
            }

            return OffsetIn(Math.Clamp(forward ? line + step : line - step, 0, _buffer.LineCount - 1), x);
        }

        // The position nearest an x on a line.
        private int OffsetIn(int line, float x)
        {
            CodeLine at = LineOf(line);
            int shown = at.Text.Leaf.Length == 0 ? 0 : TextCaret.HitTestText(at.Text.Leaf, 0, x).TextOffset;
            return _buffer.LineStart(line) + at.FromShown(shown);
        }

        // The position under a point of the field.
        private int OffsetAt(Vector2 local)
        {
            if (!LaidOut())
            {
                return 0;
            }

            Rect content = _tree.Nodes.GetRef(_content).Layout.Rect;
            Vector2 offset = _scroll.OffsetValue;
            double y = (double)local.Y - content.Y + offset.Y;
            int line = (int)Math.Clamp(Math.Floor(y / LineHeight), 0, _buffer.LineCount - 1);
            return OffsetIn(line, local.X - content.X - _gutter + offset.X);
        }

        private void PointerDown(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left)
            {
                return;
            }

            // The press is the field's own: a drag source around it does not start a drag from it (design §4.9, "The pointer").
            e.StopPropagation();
            CommitComposition();
            int offset = OffsetAt(e.LocalPosition);
            _dragUnit = Math.Clamp(e.ClickCount, 1, 3);
            _dragging = true;
            if (_dragUnit == 1)
            {
                bool extend = (e.Modifiers & KeyModifiers.Shift) != 0;
                _dragStart = TextSelection.Collapsed(extend ? _editor.Selection.Anchor : offset);
                _editor.MoveTo(offset, extend);
            }
            else
            {
                _dragStart = Unit(offset);
                _editor.Select(_dragStart);
            }

            _preferredX = null;
            Moved(reveal: _dragUnit == 1);
        }

        private void PointerMove(in PointerEvent e)
        {
            if (!_dragging || (e.Buttons & PointerButtons.Left) == 0)
            {
                return;
            }

            int offset = OffsetAt(e.LocalPosition);
            TextSelection next;
            if (_dragUnit == 1)
            {
                next = new TextSelection(_dragStart.Anchor, offset);
            }
            else
            {
                TextSelection unit = Unit(offset);
                next =
                    unit.End <= _dragStart.Start
                        ? new TextSelection(_dragStart.End, unit.Start)
                        : new TextSelection(Math.Min(_dragStart.Start, unit.Start), Math.Max(_dragStart.End, unit.End));
            }

            if (next != _editor.Selection)
            {
                _editor.Select(next);
                Moved(reveal: true);
            }
        }

        private void PointerUp(in PointerEvent e) => _dragging &= e.Button != PointerButton.Left;

        private void PointerCancel(in PointerEvent e) => _dragging = false;

        // What a double or a triple click selects at a position: a word or a line.
        private TextSelection Unit(int offset) => _dragUnit == 2 ? _editor.WordAt(offset) : _editor.LineAt(offset);

        // Asks the input method to commit what it composes before the user changes the text or the selection (design §4.7).
        private void CommitComposition()
        {
            if (_editor.Composition is null)
            {
                return;
            }

            _tree.WindowOfPart(_field).TextInput?.CommitComposition();
            if (_editor.Composition is not null)
            {
                ((ITextInputClient)this).EndComposition();
            }
        }

        // Tells the input method that the text moved on the screen, or that the layout it asked for is there (design §4.7).
        private void TellLayout()
        {
            if (!Focused || _tree.WindowOfPart(_field).TextInput is not { } platform)
            {
                _knownOrigin = new Vector2(float.NaN);
                return;
            }

            Vector2 origin = TextOrigin();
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

        int ITextInputClient.Length => _buffer.Length;

        TextSelection ITextInputClient.Selection => _editor.Selection;

        (int Start, int End)? ITextInputClient.Composition => _editor.Composition;

        bool ITextInputClient.ReadOnly => _options.ReadOnly;

        TextInputKind ITextInputClient.Kind => TextInputKind.Text;

        void ITextInputClient.Select(TextSelection selection) => FromInputMethod(() => _editor.Select(selection));

        void ITextInputClient.CopyText(int start, Span<char> into)
        {
            start = Math.Clamp(start, 0, _buffer.Length);
            _buffer.CopyTo(start, into[..Math.Min(into.Length, _buffer.Length - start)]);
        }

        bool ITextInputClient.BoundsOf(int start, int end, out Rect bounds)
        {
            if (!LaidOut())
            {
                // The input method asks again when the field tells it the layout is there (TSF's TS_E_NOLAYOUT).
                _layoutOwed = true;
                bounds = default;
                return false;
            }

            start = Math.Clamp(start, 0, _buffer.Length);
            end = Math.Clamp(end, start, _buffer.Length);
            int first = _buffer.LineAt(start);
            int last = _buffer.LineAt(end);
            float left = XOf(LineOf(first), start - _buffer.LineStart(first));
            float right = XOf(LineOf(last), end - _buffer.LineStart(last));
            if (first == last && end > start)
            {
                CodeLine line = LineOf(first);
                int at = _buffer.LineStart(first);
                (left, right) = TextCaret.TurnedExtent(line.Text.Leaf, line.ToShown(start - at), line.ToShown(end - at)) ?? (left, right);
            }

            float height = LineHeight;
            Vector2 origin = TextOrigin();
            bounds = new Rect(
                origin.X + Math.Min(left, right),
                origin.Y + (first * height),
                Math.Max(Math.Abs(right - left), 1),
                (last - first + 1) * height
            );
            return true;
        }

        bool ITextInputClient.PositionAt(Vector2 point, out int position)
        {
            position = LaidOut() ? OffsetAt(point - WindowOrigin(_tree, _field)) : 0;
            return Measured;
        }

        void ITextInputClient.Replace(int start, int end, ReadOnlySpan<char> text)
        {
            if (_options.ReadOnly)
            {
                return;
            }

            string inserted = text.ToString();
            (int from, int to) = Clamped(start, end);
            (int grownStart, int grownEnd) = (from, to);
            _editor.Grow(ref grownStart, ref grownEnd, inserted);
            _clauseCount = 0;
            FromInputMethod(() => _editor.ReplaceRange(grownStart, grownEnd, inserted, Now()));
            TellGrown((from, to), (grownStart, grownEnd), inserted.Length);
        }

        void ITextInputClient.Compose(int start, int end, ReadOnlySpan<char> text, int cursor, ReadOnlySpan<ImeAttributeRun> clauses)
        {
            if (_options.ReadOnly)
            {
                return;
            }

            string composed = text.ToString();
            (int from, int to) = Clamped(start, end);
            (int grownStart, int grownEnd) = (from, to);
            _editor.Grow(ref grownStart, ref grownEnd, composed);
            int caret = grownStart + Math.Clamp(cursor, 0, composed.Length);
            if (_clauses.Length < clauses.Length)
            {
                _clauses = new ImeAttributeRun[clauses.Length];
                _clauseLooks = new SpanStyle[clauses.Length];
                _lineClauses = new ImeAttributeRun[clauses.Length];
            }

            _clauseCount = clauses.Length;
            for (int i = 0; i < clauses.Length; i++)
            {
                _clauses[i] = clauses[i];
                _clauseLooks[i] = TextFieldState.LookOf(clauses[i]);
            }

            FromInputMethod(() => _editor.Compose(grownStart, grownEnd, composed, caret));
            TellGrown((from, to), (grownStart, grownEnd), composed.Length);
        }

        void ITextInputClient.EndComposition()
        {
            if (_editor.Composition is not null)
            {
                _clauseCount = 0;
                FromInputMethod(() => _editor.EndComposition(Now()));
            }
        }

        private (int From, int To) Clamped(int start, int end)
        {
            start = Math.Clamp(start, 0, _buffer.Length);
            return (start, Math.Clamp(end, start, _buffer.Length));
        }

        // Tells the input method where its copy of the text differs, when the range it gave grew not to leave half of a character
        // (TextEditor.KeepPairs).
        private void TellGrown((int Start, int End) given, (int Start, int End) grown, int length)
        {
            if (given != grown && Focused && _tree.WindowOfPart(_field).TextInput is { } platform)
            {
                int start = Math.Min(given.Start, grown.Start);
                int end = Math.Max(given.End, grown.End);
                platform.TextChanged(start, end - (given.End - given.Start) + length, end - (grown.End - grown.Start) + length);
                platform.SelectionChanged();
            }
        }

        // A change the input method made, which is not told back to it. The looks of the lines follow the clauses.
        private void FromInputMethod(Action change)
        {
            _fromInputMethod = true;
            try
            {
                change();
                ForgetLooks();
                _preferredX = null;
                Moved(reveal: true);
            }
            finally
            {
                _fromInputMethod = false;
            }
        }

        private TimeSpan Now() => _tree.WindowOfPart(_field).Time.GetElapsedTime(0);
    }
}
