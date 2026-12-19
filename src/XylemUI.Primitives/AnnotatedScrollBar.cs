using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The annotated scroll bar (design §13.1, "The shape of the annotated scroll bar").
/// </content>
public static partial class Primitive
{
    private static readonly AnnotatedScrollBarOptions DefaultAnnotatedScrollBarOptions = new();

    /// <summary>
    /// Makes an annotated scroll bar (design §13.1, "The shape of the annotated scroll bar") over what <paramref name="scrollable"/>
    /// scrolls: a scroll bar, expanded whenever it shows and by default always shown, whose track carries marks and has labels
    /// beside it, at their shares of the content's whole length. A press on the track or the labels jumps there, the thumb's start
    /// at the pointer, and drags until the release; an arrow moves an eighth of the viewport, or
    /// <see cref="AnnotatedScrollBarOptions.SmallChange"/>, and repeats as a scroll bar's does. Before it writes a position, the bar
    /// asks <see cref="AnnotatedScrollBarOptions.Scrolling"/>, which can keep it. The marks join as zed joins its markers and are
    /// drawn by one node; the labels at the content's side of a vertical track (its left, or its right where the text runs right to
    /// left) or above a horizontal one hide by WinUI's rule where they collide or leave the bar. While a mouse or a pen is over the
    /// track or the labels, a ghost of the thumb shows where a press would put it, unless a move was refused since it came or last
    /// pressed; while the pointer is over them, or holds the bar,
    /// a detail label follows it in a popup. It takes no focus, and assistive technology sees the scroll bar alone, with no labels
    /// or marks. Its look is the options': <see cref="AnnotatedScrollBarOptions.Bar"/> for the track, the thumb, and the arrows,
    /// and the other functions for the rest.
    /// </summary>
    /// <param name="scrollable">What the bar reads and moves.</param>
    /// <param name="orientation">Which way the bar runs: <see cref="SemanticsOrientation.Vertical"/> for the position's y,
    /// <see cref="SemanticsOrientation.Horizontal"/> for its x.</param>
    /// <param name="options">The bar, the marks and labels, and their looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The annotated scroll bar: the bar's thickness across its axis, and the labels' room beside it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="orientation"/> is neither vertical nor horizontal.</exception>
    /// <exception cref="ArgumentException">An element the options made is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element AnnotatedScrollBar(IScrollable scrollable, SemanticsOrientation orientation, AnnotatedScrollBarOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(scrollable);
        return MakeAnnotatedScrollBar(scrollable, null, orientation, options);
    }

    /// <summary>
    /// Makes an annotated scroll bar over a virtualized list, as
    /// <see cref="AnnotatedScrollBar(IScrollable, SemanticsOrientation, AnnotatedScrollBarOptions?)"/> does over its scroll state,
    /// with the positions of the marks and the labels read as rows' indices, a fraction a share of its row: after each layout, and
    /// when the list's length changes, each is placed at its row's position, measured or estimated. The detail label is given the
    /// row under the pointer, with its fraction; <see cref="AnnotatedScrollBarOptions.Scrolling"/> is still given positions of the
    /// content.
    /// </summary>
    /// <param name="list">The list the bar reads and moves.</param>
    /// <param name="orientation">Which way the bar runs.</param>
    /// <param name="options">The bar, the marks and labels, and their looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The annotated scroll bar.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="orientation"/> is neither vertical nor horizontal.</exception>
    /// <exception cref="ArgumentException">An element the options made is no node, is of another tree, or has a parent.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element AnnotatedScrollBar(VirtualListState list, SemanticsOrientation orientation, AnnotatedScrollBarOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(list);
        return MakeAnnotatedScrollBar(list.Scroll, list, orientation, options);
    }

    private static Element MakeAnnotatedScrollBar(
        IScrollable scrollable,
        VirtualListState? list,
        SemanticsOrientation orientation,
        AnnotatedScrollBarOptions? options
    )
    {
        if (orientation is not (SemanticsOrientation.Vertical or SemanticsOrientation.Horizontal))
        {
            throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "The orientation of a scroll bar is vertical or horizontal.");
        }

        RequireScope(nameof(AnnotatedScrollBar));
        options ??= DefaultAnnotatedScrollBarOptions;
        return new ScrollBarDriver(scrollable, orientation == SemanticsOrientation.Vertical, options.Bar, options, list).Element;
    }

    // The parts an annotated bar has besides a scroll bar's.
    private sealed partial class ScrollBarDriver
    {
        // A touch puts the detail label this far above the finger (WinUI's s_toolTipTouchOffset, AnnotatedScrollBar.h line 212).
        private const float TouchLift = 22;

        // The labels' column is no narrower than WinUI's LabelsGridMinWidth (AnnotatedScrollBar_themeresources.xaml line 37).
        private const float LabelsMinWidth = 44;

        private readonly AnnotatedScrollBarOptions? _annotated;
        private readonly VirtualListState? _list;
        private ScrollMarkLayer? _layer;
        private NodeHandle _marks;
        private NodeHandle _ghost;
        private NodeHandle _anchor;
        private NodeHandle _labels;
        private PopupBlock? _detail;
        private Signal<bool>? _detailOpen;
        private Signal<double>? _detailAt;

        // The pointer over the bar, in the bar's box, and its kind; the track's length the marks were joined for.
        private Vector2 _hoverAt;
        private PointerType _hoverType;
        private bool _hovering;

        // A move the options refused: no ghost until the pointer leaves or presses again (design §13.1, "The shape of the annotated
        // scroll bar", items 7 and 12).
        private bool _refused;
        private float _markLength = float.NaN;

        // The labels' places along the track, their lengths, and whether each shows, for the rule of collisions.
        private float[] _labelAt = [];
        private float[] _labelSize = [];
        private bool[] _labelShown = [];

        // The track's pieces: the track, the marks' node, the ghost, the detail label's anchor, and the thumb, drawn in that order.
        private Element AnnotatedArea(Element track, Element thumb, ScrollBarLook look)
        {
            ScrollMarkLayer layer = new(_vertical);
            Element marks = Box().Draw(layer.Draw);
            Element anchor = Box();
            Element? ghost = _annotated!.Ghost?.Invoke(look);
            (_layer, _marks, _anchor, _ghost) = (layer, marks.Node, anchor.Node, ghost?.Node ?? default);
            return ghost is { } made ? Column(track, marks, made, anchor, thumb) : Column(track, marks, anchor, thumb);
        }

        // The track with the labels' column beside it: at its left (its right where the text runs right to left, Annotate) or above
        // it. The column is there with no labels too, as WinUI's PART_LabelsGrid is (AnnotatedScrollBar.xaml lines 41 to 45), so that
        // the ghost and the detail label show over it either way (design §13.1, "The shape of the annotated scroll bar", item 6).
        private Element AnnotatedMiddle(Element area)
        {
            Element column =
                _annotated!.Labels is { } labels && _annotated.Label is not null ? Grid([], []).For(labels, static label => label, LabelCell) : Box();
            _labels = column.Node;
            return _vertical ? Row(column, area) : Column(column, area);
        }

        // A label in the one cell of the labels' grid: every label is laid out at the grid's start, so that the column is as wide
        // as the widest, and moved to its place with a transform (PlaceLabels).
        private Element LabelCell(IReadOnlySignal<ScrollLabel> label)
        {
            Element cell = Box(_annotated!.Label!(label.Get())).GridColumn(1).GridRow(1);
            AlignLabel(cell.Tree!, cell.Node);
            return cell;
        }

        // A label hugs the track: at the column's end beside a vertical track (its start where the text runs right to left), and at
        // the row's bottom above a horizontal one.
        private void AlignLabel(UiTree tree, NodeHandle cell)
        {
            var start = new ItemAlignment(AlignItemsKeyword.Start);
            var end = new ItemAlignment(AlignItemsKeyword.End);
            LayoutStyle style = tree.Nodes.GetRef(cell).Layout.Style;
            style = _vertical
                ? style with
                {
                    AlignSelf = start,
                    JustifySelf = _rtl ? start : end,
                }
                : style with
                {
                    AlignSelf = end,
                    JustifySelf = start,
                };
            tree.SetStyle(cell, style);
        }

        // The styles of the annotated pieces, the effects that follow the locale and join the marks, and the detail label's popup.
        private void Annotate()
        {
            AnnotatedScrollBarOptions options = _annotated!;
            LengthPercentageAuto zero = LengthPercentageAuto.Px(0);
            LengthPercentageAuto auto = LengthPercentageAuto.Auto;
            LayoutStyle style = _tree.Nodes.GetRef(_marks).Layout.Style;
            _tree.SetStyle(_marks, style with { Position = Position.Absolute, Inset = new(zero, zero, zero, zero) });
            style = _tree.Nodes.GetRef(_anchor).Layout.Style;
            style = _vertical
                ? style with
                {
                    Position = Position.Absolute,
                    Inset = new(zero, zero, zero, auto),
                    Height = Length.Px(0),
                }
                : style with
                {
                    Position = Position.Absolute,
                    Inset = new(zero, zero, auto, auto),
                    Width = Length.Px(0),
                    Height = Length.Px(0),
                };
            _tree.SetStyle(_anchor, style);
            if (!_ghost.IsNone)
            {
                PlaceAtStart(_ghost);
                _tree.SetVisibility(_ghost, Visibility.Hidden);
            }

            Length thickness = Length.Px(_options.Thickness);
            foreach (NodeHandle cell in (ReadOnlySpan<NodeHandle>)[_start, _end])
            {
                if (!cell.IsNone)
                {
                    style = _tree.Nodes.GetRef(cell).Layout.Style;
                    _tree.SetStyle(cell, _vertical ? style with { Width = thickness } : style with { Height = thickness });
                }
            }

            // The labels' column needs no mark for assistive technology: a scroll bar's node has no children (ScrollBar's role).
            if (_vertical)
            {
                style = _tree.Nodes.GetRef(_labels).Layout.Style;
                _tree.SetStyle(_labels, style with { MinWidth = Length.Px(LabelsMinWidth) });
            }

            IReadOnlySignal<Locale>? locale = Localization.Locale.TryUse(out IReadOnlySignal<Locale>? found) ? found : null;
            _ = Effect.Create(() => FollowDirection(locale is not null && Localization.DirectionOf(locale.Get()) == Direction.Rtl));
            _ = Effect.Create(() =>
            {
                IReadOnlyList<ScrollMark>? marks = options.Marks?.Get();
                _ = _scrollable.MaxOffset.Get();
                _ = _scrollable.Viewport.Get();
                _layer!.AskLooks(marks, options.Mark);
                JoinMarks();
            });

            // The labels, and the ghost on the thumb's room, are shares of the range too, and a change of the range lays nothing out:
            // the thumb's length is drawn (row R14), so no layout after it places them again.
            _ = Effect.Create(() =>
            {
                _ = _scrollable.MaxOffset.Get();
                _ = _scrollable.Viewport.Get();
                PlaceLabels();
                Hover();
            });

            if (options.Detail is { } detail)
            {
                Signal<double> at = _detailAt = Signal.Create(0d);
                Signal<bool> open = _detailOpen = Signal.Create(false);
                var popup = new PopupOptions
                {
                    IsTooltip = true,
                    PassesPointer = true,
                    DismissOnOutsidePress = false,
                    Placement = new PopupPlacement(PopupAnchor.Top, PopupAnchor.Top),
                };
                _detail = PopupBlock.Create(_tree, _anchor, open, () => Box(detail(at)), popup);
            }

            ShowAnnotations(_state.Peek() != ScrollBarState.Hidden);
        }

        // The side of a vertical bar's labels, arrows, and marks' columns: the labels at the content's side, the left, and at the
        // right where the text runs right to left, where the bar is at the content's left (design §13.1, "The shape of the annotated
        // scroll bar", item 6).
        private void FollowDirection(bool rtl)
        {
            if (!_tree.Nodes.IsAlive(_root))
            {
                return;
            }

            _rtl = rtl;
            var side = new ItemAlignment(_vertical && rtl ? AlignItemsKeyword.FlexStart : AlignItemsKeyword.FlexEnd);
            foreach (NodeHandle cell in (ReadOnlySpan<NodeHandle>)[_start, _end])
            {
                if (!cell.IsNone)
                {
                    LayoutStyle style = _tree.Nodes.GetRef(cell).Layout.Style;
                    if (style.AlignSelf != side)
                    {
                        _tree.SetStyle(cell, style with { AlignSelf = side });
                    }
                }
            }

            if (!_vertical)
            {
                return;
            }

            LayoutStyle middle = _tree.Nodes.GetRef(_middle).Layout.Style;
            LayoutAlgorithm row = rtl ? LayoutAlgorithm.Flex.Row.WithReversedDirection()! : LayoutAlgorithm.Flex.Row;
            if (middle.Algorithm != row)
            {
                _tree.SetStyle(_middle, middle with { Algorithm = row });
            }

            for (NodeHandle cell = _tree.Nodes.GetRef(_labels).FirstChild; !cell.IsNone; )
            {
                AlignLabel(_tree, cell);
                cell = _tree.Nodes.GetRef(cell).NextSibling;
            }

            _layer!.FromRight = rtl;
            Invalidation.Invalidate(_tree, _marks, ChangeKind.Color);
        }

        // The marks' and the labels' places, which the track's length decides, and the ghost and the detail label on it.
        private void AnnotatedAfterLayout()
        {
            if (!_tree.Nodes.IsAlive(_root))
            {
                return;
            }

            if (TrackLength() != _markLength)
            {
                JoinMarks();
            }

            PlaceLabels();
            Hover();
        }

        // The content's whole length along the axis, which the marks and the labels are shares of.
        private double ContentLength() => Along(_scrollable.MaxOffset.Get()) + (double)Along(_scrollable.Viewport.Get());

        // Joins the marks for the track's length, and draws them again.
        private void JoinMarks()
        {
            if (!_tree.Nodes.IsAlive(_marks))
            {
                return;
            }

            _markLength = TrackLength();
            _layer!.Join(_annotated!.Marks?.Get(), ContentLength(), _markLength, _list);
            Invalidation.Invalidate(_tree, _marks, ChangeKind.Color);
        }

        // Moves each label to its share of the track and hides by WinUI's rule (AnnotatedScrollBar.cpp lines 395 to 454): from the
        // last label back, a label that leaves the column hides; one that reaches the last label kept hides, but the first, which
        // hides that one instead unless it is the last label; the others show.
        private void PlaceLabels()
        {
            if (!_tree.Nodes.IsAlive(_labels) || _annotated!.Labels is not { } source)
            {
                return;
            }

            IReadOnlyList<ScrollLabel> labels = source.Get();
            Rect column = _tree.Nodes.GetRef(_labels).Layout.Rect;
            float extent = _vertical ? column.Height : column.Width;
            float length = TrackLength();
            double total = ContentLength();
            int count = 0;
            for (NodeHandle cell = _tree.Nodes.GetRef(_labels).FirstChild; !cell.IsNone && count < labels.Count; count++)
            {
                if (_labelAt.Length == count)
                {
                    Array.Resize(ref _labelAt, Math.Max(16, count * 2));
                    Array.Resize(ref _labelSize, _labelAt.Length);
                    Array.Resize(ref _labelShown, _labelAt.Length);
                }

                double content = ScrollMarkLayer.Content(labels[count].Position, _list);
                float at = total > 0 ? (float)(content / total * length) : 0;
                Rect box = _tree.Nodes.GetRef(cell).Layout.Rect;
                (_labelAt[count], _labelSize[count]) = (at, _vertical ? box.Height : box.Width);
                _tree.SetTransform(cell, _vertical ? Matrix3x2.CreateTranslation(0, at) : Matrix3x2.CreateTranslation(at, 0));
                cell = _tree.Nodes.GetRef(cell).NextSibling;
            }

            float keptAt = -1;
            int kept = count;
            for (int i = count - 1; i >= 0; i--)
            {
                float end = _labelAt[i] + _labelSize[i];
                if (_labelAt[i] < 0 || end > extent)
                {
                    _labelShown[i] = false;
                }
                else if (keptAt >= 0 && keptAt <= end)
                {
                    // The last label always stays; the first stays too, but where it reaches the last label.
                    if (i == 0 && kept < count - 1)
                    {
                        (_labelShown[kept], _labelShown[0]) = (false, true);
                    }
                    else
                    {
                        _labelShown[i] = false;
                    }
                }
                else
                {
                    _labelShown[i] = true;
                    (keptAt, kept) = (_labelAt[i], i);
                }
            }

            int index = 0;
            for (NodeHandle cell = _tree.Nodes.GetRef(_labels).FirstChild; !cell.IsNone && index < count; index++)
            {
                _tree.SetVisibility(cell, _labelShown[index] ? Visibility.Visible : Visibility.Hidden);
                cell = _tree.Nodes.GetRef(cell).NextSibling;
            }
        }

        // Shows or hides the marks and the labels with the bar.
        private void ShowAnnotations(bool shown)
        {
            if (_layer is { } layer && layer.Shown != shown && _tree.Nodes.IsAlive(_marks))
            {
                layer.Shown = shown;
                Invalidation.Invalidate(_tree, _marks, ChangeKind.Color);
            }

            if (_tree.Nodes.IsAlive(_labels))
            {
                _tree.SetVisibility(_labels, shown ? Visibility.Visible : Visibility.Hidden);
            }

            Hover();
        }

        // How far an arrow moves: the options' small change, or an eighth of the viewport (WinUI's AnnotatedScrollBar.h line 206).
        private float SmallChange() => (float)(_annotated!.SmallChange ?? (Along(_scrollable.Viewport.Get()) / 8.0));

        // The pointer entered the bar or moved over it.
        private void Hover(in PointerEvent e)
        {
            (_hoverAt, _hoverType, _hovering) = (e.LocalPosition, e.PointerType, true);
            Hover();
        }

        private void Left()
        {
            (_hovering, _refused) = (false, false);
            Hover();
        }

        // The options refused a move: the ghost hides until the pointer leaves or presses again.
        private void Refused()
        {
            _refused = true;
            Hover();
        }

        // A press ended: a touch leaves the bar with its finger (WinUI's AnnotatedScrollBar.cpp lines 812 to 819), and its leaving
        // ends a refusal as a mouse's does (Left).
        private void Released(in PointerEvent e)
        {
            _hoverAt = e.LocalPosition;
            if (e.PointerType == PointerType.Touch)
            {
                (_hovering, _refused) = (false, false);
            }

            Hover();
        }

        // The ghost where a press would put the thumb, while a mouse or a pen is over the track or the labels and holds nothing; the
        // detail label at the pointer while it is over them or holds the bar, above a touch by TouchLift. Neither while the bar hides
        // or is disabled.
        private void Hover()
        {
            if (!_tree.Nodes.IsAlive(_root))
            {
                return;
            }

            bool shown = _state.Peek() != ScrollBarState.Hidden && !Disabled();
            bool over = _hovering && Contains(_middle, _hoverAt);
            bool touch = _hoverType == PointerType.Touch;
            float along = AlongArea(_hoverAt);
            if (!_ghost.IsNone && _tree.Nodes.IsAlive(_ghost))
            {
                bool ghost = shown && over && _press == Press.None && !touch && !_refused;
                if (ghost)
                {
                    float at = Math.Clamp(along, 0, Room());
                    _tree.SetTransform(_ghost, _vertical ? Matrix3x2.CreateTranslation(0, at) : Matrix3x2.CreateTranslation(at, 0));
                }

                _tree.SetVisibility(_ghost, ghost ? Visibility.Visible : Visibility.Hidden);
            }

            if (_detail is null)
            {
                return;
            }

            bool detail = shown && (over || _press == Press.Thumb);
            if (detail)
            {
                float length = TrackLength();
                float on = Math.Clamp(along, 0, length);
                double content = length > 0 ? on / length * ContentLength() : 0;
                _detailAt!.Set(_list is null ? content : ScrollMarkLayer.Row(content, _list));
                float lift = touch ? TouchLift : 0;
                Matrix3x2 place = _vertical
                    ? Matrix3x2.CreateTranslation(0, on - lift)
                    : Matrix3x2.CreateTranslation(on, touch ? _hoverAt.Y - BoxInBar(_area).Y - lift : 0);
                _tree.SetTransform(_anchor, place);
            }

            if (_detailOpen!.Peek() != detail)
            {
                _detailOpen.Set(detail);
            }
        }
    }
}
