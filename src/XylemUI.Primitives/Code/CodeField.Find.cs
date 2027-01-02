using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The bar that finds a text in a code field (design §13.1, "文書とコードの表示", "検索の欄").
/// </content>
public static partial class Primitive
{
    private sealed partial class CodeFieldState
    {
        private readonly Signal<bool> _findOpen = Signal.Create(false);
        private readonly Signal<string> _query = Signal.Create(string.Empty);
        private readonly Signal<bool> _matchCase = Signal.Create(false);
        private readonly Signal<bool> _wholeWord = Signal.Create(false);
        private readonly Signal<int> _match = Signal.Create(0);
        private readonly Signal<int> _matchCount = Signal.Create(0);

        // What looks for the text; none for a field with no bar.
        private TextFinder? _finder;
        private BurstAnnouncer? _findAnnouncer;
        private NodeHandle _findBar;
        private bool _findTakesFocus;

        // Where the first match is looked for while the user types: the start of the selection, where the user left it. And what is
        // done once the search is: whether to go to that match, and how many matches to go on from there, or back.
        private int _findFrom;
        private bool _toFirst;
        private int _steps;

        // What was looked for last.
        private (string Query, bool MatchCase, bool WholeWord) _looked = (string.Empty, false, false);

        private bool Finding => _findOpen.Peek();

        private Element FindPart(Func<FindBarLook, Element> bar)
        {
            _finder = new TextFinder(_buffer, Found);
            if (_options.FindWorker is { } worker)
            {
                _finder.Worker = worker;
            }

            Scope.OnCleanup(_finder.Stop);
            _findAnnouncer = BurstAnnouncer.Use(_tree, AnnouncePriority.Normal, strings =>
                _matchCount.Peek() == 0 ? strings.NoResultsFound : strings.FindCount(_match.Peek(), _matchCount.Peek())
            );
            return Show(_findOpen, () =>
            {
                var look = new FindBarLook(_query, _matchCase, _wholeWord, _match, _matchCount, () => Step(1), () => Step(-1), () => CloseFind());
                Element made = Column(bar(look)).Absolute(top: 0, right: 0).PartKeyContext(PrimitiveKeyBindings.FindBarContext);
                _findBar = made.Node;
                return made;
            });
        }

        // After the bar is in its place: it takes the focus when Control+F opened it, and each text typed is looked for.
        private void FollowFind()
        {
            _ = Effect.Create(() =>
            {
                if (_findOpen.Get() && _findTakesFocus)
                {
                    FocusFind();
                }
            });
            _ = Effect.Create(() =>
            {
                if ((_query.Get(), _matchCase.Get(), _wholeWord.Get()) != _looked && Finding)
                {
                    Look(toFirst: true);
                }
            });
        }

        private void Look(bool toFirst)
        {
            (_toFirst, _steps) = (toFirst, 0);
            _looked = (_query.Peek(), _matchCase.Peek(), _wholeWord.Peek());
            _finder!.Search(_looked.Query, _looked.MatchCase, _looked.WholeWord);
        }

        private void FocusFind()
        {
            if (_tree.Nodes.IsAlive(_findBar))
            {
                _ = _tree.WindowOfPart(_field).Focus.FocusFirstIn(_findBar);
            }
        }

        private void ActOnFind(in ActionEvent<FindAction> e)
        {
            bool done =
                _finder is not null
                && _editor.Composition is null
                && e.Action.Command switch
                {
                    FindCommand.OpenBar => OpenFind(seed: !Finding || e.TargetNode == _field, focus: true),
                    FindCommand.Next => Step(1),
                    FindCommand.Previous => Step(-1),
                    FindCommand.CloseBar => CloseFind(),
                    FindCommand.MatchCase => Finding && Toggle(_matchCase),
                    _ => Finding && Toggle(_wholeWord),
                };
            if (!done)
            {
                e.Propagate();
            }
        }

        private static bool Toggle(Signal<bool> option)
        {
            option.Set(!option.Peek());
            return true;
        }

        // Opens the bar on the text selected in one line, or on the word at the caret; with neither, on the text from before, and the
        // field stays where it is.
        private bool OpenFind(bool seed, bool focus)
        {
            if (seed || !Finding)
            {
                _findFrom = _editor.Selection.Start;
            }

            bool seeded = false;
            if (seed && Seed() is { IsCollapsed: false } part)
            {
                seeded = true;
                _findFrom = part.Start;
                _query.Set(_buffer.GetText(part.Start, part.Length));
            }

            if (!Finding)
            {
                if (_goTo.Peek())
                {
                    LeaveBar();
                }

                _findTakesFocus = focus;
                _findOpen.Set(true);
                Look(toFirst: seeded);
                return true;
            }

            if (seeded)
            {
                Look(toFirst: true);
            }

            if (focus)
            {
                FocusFind();
            }

            return true;
        }

        // The longest text that opens the bar is one a user reads there; a longer selection is no text to find.
        private TextSelection Seed()
        {
            const int Longest = 1_000;
            TextSelection selection = _editor.Selection;
            if (!selection.IsCollapsed)
            {
                return selection.Length <= Longest && _buffer.LineAt(selection.Start) == _buffer.LineAt(selection.End) ? selection : default;
            }

            // The word the caret is in, before, or after.
            TextSelection word = _editor.WordAt(selection.Caret);
            if (!IsWord(word) && selection.Caret > _buffer.LineStart(_buffer.LineAt(selection.Caret)))
            {
                word = _editor.WordAt(_editor.Character(selection.Caret, forward: false));
            }

            return IsWord(word) ? word : default;

            bool IsWord(TextSelection part) => part.Length is > 0 and <= Longest && TextSearch.HasWord(_buffer.GetText(part.Start, part.Length));
        }

        // Goes to the next match or the one before, once what is looked for now is found. With the bar closed it opens first, and the
        // focus stays in the text.
        private bool Step(int by)
        {
            if (!Finding)
            {
                _ = OpenFind(seed: _query.Peek().Length == 0, focus: false);
            }

            _steps += by;
            if (!_finder!.Searching)
            {
                Go();
            }

            return true;
        }

        private bool CloseFind()
        {
            if (!Finding)
            {
                return false;
            }

            _ = _tree.WindowOfPart(_field).Focus.Focus(_field);
            LeaveFind();
            return true;
        }

        private void LeaveFind()
        {
            _findOpen.Set(false);
            (_toFirst, _steps) = (false, 0);
            _finder!.Stop();
            CountMatches();
            Repaint();
        }

        // The matches of a search were taken, or there is nothing to look for.
        private void Found()
        {
            if (Finding)
            {
                CountMatches();
                Go();
                Repaint();
            }
        }

        private void Go()
        {
            (bool toFirst, int steps) = (_toFirst, _steps);
            (_toFirst, _steps) = (false, 0);
            if ((!toFirst && steps == 0) || _query.Peek().Length == 0)
            {
                return;
            }

            // Before a match is taken: it is an edit, which may move the matches.
            CommitComposition();
            FindMatches matches = _finder!.Matches;
            if (matches.Count > 0)
            {
                int from = _findFrom;
                TextSelection selection = _editor.Selection;
                int at =
                    toFirst ? matches.FirstFrom(from)
                    : steps > 0 ? matches.FirstFrom(selection.End) - 1
                    : matches.FirstEndingAfter(selection.Start);
                at = (int)((((long)at + steps) % matches.Count) + matches.Count) % matches.Count;
                TextSelection match = matches[at];
                _editor.Select(match);
                _preferredX = null;
                Moved(reveal: true);

                // While the user types, each text is looked for from the same place.
                _findFrom = toFirst && steps == 0 ? from : match.Start;
                ShowInTheMiddle(_buffer.LineAt(match.Start));
            }

            _findAnnouncer?.Changed();
        }

        // Brings a line that is not on the screen to the middle.
        private void ShowInTheMiddle(int line)
        {
            if (!LaidOut())
            {
                return;
            }

            float height = LineHeight;
            float y = ContentOrigin().Y + (line * height);
            float shown = _scroll.ViewportValue.Height;
            Vector2 offset = _scroll.OffsetValue;
            if (y < offset.Y || y + height > offset.Y + shown)
            {
                _scroll.ScrollTo(offset with { Y = Math.Max(0, y + ((height - shown) / 2)) });
            }
        }

        // Writes the number of matches and of the one that is selected, if one is.
        private void CountMatches()
        {
            FindMatches matches = _finder!.Matches;
            TextSelection selection = _editor.Selection;
            int at = matches.FirstFrom(selection.Start);
            _match.Set(at < matches.Count && matches[at].End == selection.End && matches[at].Start == selection.Start ? at + 1 : 0);
            _matchCount.Set(matches.Count);
        }

        // Draws the marks of the matches on a line that can be seen, the one that is selected stronger.
        private void MarkMatches(DrawingContext context, CodeLine line, float x, float y, float height, float width)
        {
            FindMatches matches = _finder!.Matches;
            int start = _buffer.LineStart(line.Line);
            int length = Math.Min(_editor.LineEnd(line.Line) - start, CodeLine.Longest);
            (int from, int to) = (0, length);
            if (
                line.Text.Leaf.Length > 0
                && TextCaret.CommittedLayout(line.Text.Leaf) is not { Lines: [{ Span.Turned: true } or { Span.RightToLeft: true }, ..] }
            )
            {
                // A long line may have thousands of matches beside the field.
                float left = _scroll.OffsetValue.X;
                from = line.FromShown(TextCaret.HitTestText(line.Text.Leaf, 0, left).TextOffset);
                to = line.FromShown(TextCaret.HitTestText(line.Text.Leaf, 0, left + width).TextOffset);
            }

            int current = _match.Peek() - 1;
            for (int i = matches.FirstEndingAfter(start + from); i < matches.Count && matches[i].Start <= start + to; i++)
            {
                TextSelection match = matches[i];
                int at = match.Start - start;
                if (at < 0 || at >= length)
                {
                    continue;
                }

                Color color = i == current ? _colors.CurrentMatch ?? Lighter(0.35f) : _colors.Match ?? Lighter(0.15f);
                FillPart(context, line, x, y, height, at, match.End - start, color);
            }
        }
    }
}
