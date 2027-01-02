using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The list box's rubber band (design §13.1, "Rubber band selection").
/// </content>
public static partial class Primitive
{
    private partial class ListBoxState<T, TKey>
    {
        // DD1's auto-scroll at an edge (design §7, "Drag and drop", "Auto-scroll at the edge"), from Flutter's EdgeDraggingAutoScroller:
        // the distance past the edge counted at most (widgets/scrollable_helpers.dart line 256) and the speed for each logical pixel of
        // it (widgets/reorderable_list.dart line 611).
        private const float BandScrollMax = 20;
        private const float BandScrollSpeed = 50;

        // What a rubber band's rows do to the selection (the answer to design §13.1's question 26, GTK 4.18.6's gtklistbase.c lines
        // 1766 to 1805): replace it, be added, be taken out, or be toggled.
        private enum BandOp : byte
        {
            Replace,
            Add,
            Remove,
            Toggle,
        }

        // The band's state: whether a press on the empty room armed it and whether its drag started; where it started, in the box's
        // border box with the content not scrolled; the pointer, in the window; and the items it holds, -1 for none.
        private readonly Dictionary<TKey, bool> _bandBefore = [];
        private bool _bandArmed;
        private bool _banding;
        private BandOp _bandOp;
        private Vector2 _bandStart;
        private Vector2 _bandDown;
        private Vector2 _bandPointer;
        private int _bandFrom = -1;
        private int _bandTo = -1;

        // In a grid view, the places in the line the band spans, the same in every line; all places in a list of rows.
        private int _bandFirstColumn;
        private int _bandLastColumn = int.MaxValue;
        private WindowInput? _bandInput;
        private BandScroller? _bandScroller;

        private bool Bands => _settings.RubberBand && _mode is SelectionMode.Multiple or SelectionMode.Extended;

        // The band's look, which the box holds over its rows.
        private void MakeBand()
        {
            if (!Bands || _settings.RubberBandLook is not { } make || _tree.VirtualHostOf(_box) is not { } host)
            {
                return;
            }

            Element look = make().HitTestVisible(false);
            host.SetOverlay(look.Node);
        }

        // A press on the box's own room, past the rows: the focus comes to the list, and a mouse's left press arms the band.
        private void ArmBand(in PointerEvent e)
        {
            if (e.TargetNode != _box)
            {
                return;
            }

            NodeHandle focused = _tree.WindowOfPart(_box).Focus.Focused;
            if (focused.IsNone || !_tree.IsInSubtree(focused, _box))
            {
                _ = _tree.WindowOfPart(_box).Focus.Focus(_box);
            }

            if (!Bands || e.Button != PointerButton.Left || e.PointerType != PointerType.Mouse || e.ClickCount != 1)
            {
                return;
            }

            bool control = (e.Modifiers & KeyModifiers.Control) != 0;
            bool shift = (e.Modifiers & KeyModifiers.Shift) != 0;
            _bandOp =
                _mode == SelectionMode.Multiple ? BandOp.Add
                : control && shift ? BandOp.Toggle
                : control ? BandOp.Add
                : shift ? BandOp.Remove
                : BandOp.Replace;
            _bandInput = e.Input;
            _bandDown = e.Position;
            _bandPointer = e.Position;
            _bandStart = ContentPoint(e.Position);
            _bandArmed = true;

            // The scroll at an edge is made at the first press that arms a band, not in the frame the band comes to an edge; a list that
            // is never banded does not hold it.
            _bandScroller ??= new BandScroller(this);
        }

        private void Moved(in PointerEvent e)
        {
            if (!_bandArmed)
            {
                return;
            }

            _bandPointer = e.Position;
            if (!_banding)
            {
                // The band starts past the OS's drag size, in physical pixels, as a drag does.
                float scale = _bandInput!.Frames.Scale;
                Vector2 moved = Vector2.Abs(e.Position - _bandDown) * scale;
                TextEditingSettings sizes = _tree.TextEditing;
                if (moved.X <= sizes.DragWidth && moved.Y <= sizes.DragHeight)
                {
                    return;
                }

                _banding = true;
                _bandBefore.Clear();
                (_bandFrom, _bandTo) = (-1, -1);
                if (_bandOp == BandOp.Replace)
                {
                    Selection.PutNone();
                    Selection.Commit();
                }
            }

            UpdateBand();
        }

        private void Released(in PointerEvent e)
        {
            if (_bandArmed)
            {
                EndBand();
            }
        }

        private void EndBand()
        {
            _bandArmed = false;
            _banding = false;
            _bandBefore.Clear();
            (_bandFrom, _bandTo) = (-1, -1);
            _tree.VirtualHostOf(_box)?.PlaceOverlay(null);
            if (_bandScroller is not null)
            {
                _bandScroller.Since = null;
                _bandScroller.LeaveClock();
            }
        }

        // The band from where it started to the pointer: its look, the items it holds, and the scroll at an edge.
        private void UpdateBand()
        {
            if (_tree.VirtualHostOf(_box) is not { } host || !_tree.Nodes.IsAlive(_box))
            {
                EndBand();
                return;
            }

            Vector2 end = ContentPoint(_bandPointer);
            Vector2 low = Vector2.Min(_bandStart, end);
            Vector2 high = Vector2.Max(_bandStart, end);
            host.PlaceOverlay(new Rect(low.X, low.Y, high.X - low.X, high.Y - low.Y));
            (int from, int to, int firstColumn, int lastColumn) = BandItems(host, low, high);
            ApplyBand(host, from, to, firstColumn, lastColumn);
            if (Past() != 0 && _bandScroller is { } scroller)
            {
                _tree.WindowOfPart(_box).Animations.Add(scroller);
            }
        }

        // The items whose rows the band's rectangle meets, by the rows' positions, measured or estimated, so that the rows not made
        // count too: the first and the last, or -1 for none. In a grid view the band takes the tiles of the lines it meets whose
        // places in the line it meets too (design §13.1, "GridView", G9), counted from the lines' cache and the places across, as
        // GTK's grid view counts its rubber band's rectangle (gtkgridview.c lines 471 to 510); an item that takes a line, as long
        // across as the box, is met wherever the band is across.
        private (int From, int To, int FirstColumn, int LastColumn) BandItems(IVirtualHost host, Vector2 low, Vector2 high)
        {
            ref UiNode box = ref _tree.Nodes.GetRef(_box);
            float basis = box.Parent.IsNone ? 0 : _tree.Nodes.GetRef(box.Parent).Layout.Rect.Width;
            Edges border = box.Layout.Border;
            Edges padding = EdgeInsets.ResolveOrZero(box.Layout.Style.Padding, basis);
            Rect rect = box.Layout.Rect;
            bool horizontal = host.Horizontal;
            float startMain = horizontal ? border.Left + padding.Left : border.Top + padding.Top;
            float crossStart = horizontal ? border.Top + padding.Top : border.Left + padding.Left;
            float crossEnd = horizontal ? rect.Height - border.Bottom - padding.Bottom : rect.Width - border.Right - padding.Right;
            float lowCross = horizontal ? low.Y : low.X;
            float highCross = horizontal ? high.Y : high.X;
            float first = (horizontal ? low.X : low.Y) - startMain;
            float last = (horizontal ? high.X : high.Y) - startMain;
            if (
                host.Count == 0
                || highCross < crossStart
                || lowCross > crossEnd
                || last < host.PositionOf(0)
                || first > host.PositionOf(0) + host.ContentLength()
            )
            {
                return (-1, -1, 0, int.MaxValue);
            }

            TileLines? lines = Lines;
            int start = host.IndexAt(Math.Max(first, 0));
            if (host.PositionOf(start) + host.LengthOf(start) <= first)
            {
                start = lines is null ? start + 1 : lines.LineOf(start).End;
            }

            int stop = host.IndexAt(last);
            if (lines is not null && stop < host.Count)
            {
                stop = lines.LineOf(stop).End - 1;
            }

            if (start >= host.Count || stop < start)
            {
                return (-1, -1, 0, int.MaxValue);
            }

            int firstColumn = 0;
            int lastColumn = int.MaxValue;
            if (lines is not null)
            {
                firstColumn = lines.Columns;
                lastColumn = -1;
                for (int c = 0; c < lines.Columns; c++)
                {
                    float at = lines.ColumnStart(c);
                    if (at + lines.TileCross > lowCross && at <= highCross)
                    {
                        firstColumn = Math.Min(firstColumn, c);
                        lastColumn = c;
                    }
                }
            }

            int from = ItemIndex(start, 1);
            int to = ItemIndex(stop, -1);
            return from < 0 || to < 0 || from > to ? (-1, -1, 0, int.MaxValue) : (from, to, firstColumn, lastColumn);
        }

        // The selection with the band's items: the items it no longer holds go back to what they were before it took them, and the
        // items it takes now get what the band does to them. One change is told for the move.
        private void ApplyBand(IVirtualHost host, int from, int to, int firstColumn, int lastColumn)
        {
            bool changed = false;
            TileLines? lines = _tiles is null ? null : host.Tiles;
            if (_bandFrom >= 0)
            {
                for (int i = _bandFrom; i <= _bandTo; i++)
                {
                    if (
                        !InBand(lines, i, from, to, firstColumn, lastColumn)
                        && i < _items.Count
                        && _bandBefore.TryGetValue(KeyAt(i), out bool before)
                    )
                    {
                        Selection.Put(KeyAt(i), _bandOp != BandOp.Replace && before);
                        changed = true;
                    }
                }
            }

            if (from >= 0)
            {
                for (int i = from; i <= to; i++)
                {
                    if (
                        !InBand(lines, i, from, to, firstColumn, lastColumn)
                        || InBand(lines, i, _bandFrom, _bandTo, _bandFirstColumn, _bandLastColumn)
                        || !Enabled(i)
                    )
                    {
                        continue;
                    }

                    TKey k = KeyAt(i);
                    if (!_bandBefore.TryGetValue(k, out bool before))
                    {
                        before = Selection.PeekSelected(k);
                        _bandBefore[k] = before;
                    }

                    Selection.Put(
                        k,
                        _bandOp switch
                        {
                            BandOp.Remove => false,
                            BandOp.Toggle => !before,
                            _ => true,
                        }
                    );
                    changed = true;
                }
            }

            (_bandFrom, _bandTo, _bandFirstColumn, _bandLastColumn) = (from, to, firstColumn, lastColumn);
            if (changed)
            {
                Selection.Commit();
            }
        }

        // Whether the band of the items from one to another, at the places in the line from one to another, holds an item: in a list of
        // rows, every item between; in a grid view, the tiles at those places, and the items that take a line.
        private bool InBand(TileLines? lines, int item, int from, int to, int firstColumn, int lastColumn)
        {
            if (from < 0 || item < from || item > to)
            {
                return false;
            }

            if (lines is null)
            {
                return true;
            }

            int column = lines.ColumnOf(RowIndex(item));
            return column < 0 || (column >= firstColumn && column <= lastColumn);
        }

        // A point of the window in the box's border box with its content not scrolled: where the rows are laid out. The scroll and
        // the zoom of the boxes above are taken back (Primitive.LocalPoint).
        private Vector2 ContentPoint(Vector2 window) => LocalPoint(_tree, _box, window) + _list.Scroll.OffsetValue;

        // How far the pointer is past the box's viewport along the axis that scrolls, at most BandScrollMax: negative before it,
        // positive past it, 0 inside.
        private float Past()
        {
            Rect box = _bandInput!.Frames.WindowBox(_box);
            bool horizontal = _settings.Orientation == SemanticsOrientation.Horizontal;
            float at = horizontal ? _bandPointer.X : _bandPointer.Y;
            float low = horizontal ? box.X : box.Y;
            float high = low + (horizontal ? box.Width : box.Height);
            return at < low ? -Math.Min(low - at, BandScrollMax)
                : at > high ? Math.Min(at - high, BandScrollMax)
                : 0;
        }

        // A frame of the scroll at an edge: the box moves by the distance past it times the speed, for the time since the frame before,
        // and the band follows.
        private bool ScrollBand(TimeSpan elapsed)
        {
            float past = _banding ? Past() : 0;
            if (past == 0)
            {
                return false;
            }

            // The first tick starts the clock. A tick that moves the box no more (it reached its end) stops, as the drag's scroll at an
            // edge does (Issue #1241); the pointer's next move starts it again.
            if (elapsed == TimeSpan.Zero)
            {
                return true;
            }

            float step = past * BandScrollSpeed * (float)elapsed.TotalSeconds;
            Vector2 offset = _list.Scroll.OffsetValue;
            _list.Scroll.ScrollTo(
                _settings.Orientation == SemanticsOrientation.Horizontal ? offset with { X = offset.X + step } : offset with { Y = offset.Y + step }
            );
            if (_list.Scroll.OffsetValue == offset)
            {
                return false;
            }

            UpdateBand();
            return true;
        }

        // The band's scroll at an edge, on the window's animation list.
        private sealed class BandScroller(ListBoxState<T, TKey> list) : Ticking
        {
            public TimeSpan? Since { get; set; }

            internal override bool Tick(TimeSpan now)
            {
                TimeSpan elapsed = Since is { } since ? now - since : TimeSpan.Zero;
                Since = now;
                bool runs = list.ScrollBand(elapsed);
                if (!runs)
                {
                    Since = null;
                }

                return runs;
            }
        }
    }
}
