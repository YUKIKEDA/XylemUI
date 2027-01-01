using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The tools folded to an edge, which slide out over the dock's content (design §13.1, "ドッキング", "端へ畳む").
/// </content>
public static partial class Primitive
{
    private sealed partial class DockState
    {
        // The thickness of the band a slid-out tool is resized by, and the step of its keys: those of a split view.
        private static readonly SplitViewOptions BandOptions = new();

        // The place of an edge's slid-out tool: at the edge, over the content. It is made again when the tool is shown elsewhere
        // (DropSlides).
        private Element Slide(Area edge)
        {
            Computed<bool> open = Computed.Create(() => _slid.Get() is { } id && edge.Folded.Get().Contains(id));
            Computed<IReadOnlyList<int>> turn = Computed.Create<IReadOnlyList<int>>(() => [edge.SlideTurn.Get()]);
            return Cover(
                Row().For(turn, static t => t, _ => Cover(Row(Show(open, () => SlidOut(edge), motion: _dress.Slide?.Motion(edge.Side!.Value)))))
            );
        }

        private static Element Cover(Element box) => box.Absolute(left: 0, top: 0, right: 0, bottom: 0);

        // Takes away at once each slide whose tool a group or another edge shows now: one that leaves with a motion keeps its part, and so
        // the tool's content, until the motion ends, and the content is in one place only.
        private void DropSlides()
        {
            foreach (Area edge in _edges)
            {
                if (!edge.Slide.IsNone && edge.SlideOf is { } id && (_groupOf.ContainsKey(id) || (AreaOf(id) ?? edge) != edge))
                {
                    edge.SlideTurn.Set(edge.SlideTurn.Peek() + 1);
                }
            }
        }

        // The tool slid out at an edge, of the edge's size, with the band that changes it at its inner side. A press anywhere else in the
        // window slides it back in; the pointer that only leaves it does not.
        private Element SlidOut(Area edge)
        {
            Computed<IReadOnlyList<string>> shown = Computed.Create<IReadOnlyList<string>>(() => _slid.Get() is { } id ? [id] : []);
            Element box = Row().BlocksPointer();
            _ = edge.Side switch
            {
                DockSide.Left => box.Absolute(left: 0, top: 0, bottom: 0),
                DockSide.Top => box.Absolute(left: 0, top: 0, right: 0),
                DockSide.Right => box.Absolute(top: 0, right: 0, bottom: 0),
                _ => box.Absolute(left: 0, right: 0, bottom: 0),
            };
            LayoutStyle style = _tree.WrittenStyleOf(box.Node);
            var most = Length.Percent(1);
            _tree.SetStyle(box.Node, edge.IsAcross ? style with { MaxWidth = most } : style with { MaxHeight = most });
            _ = box.For(shown, static id => id, id => SlidPanel(edge.SlideOf = id.Get()));
            _dress.Slide?.Surface(edge.Side!.Value, box);
            _ = Effect.Create(() =>
            {
                float size = (float)edge.Size.Get();
                _ = edge.IsAcross ? box.Width(size) : box.Height(size);
            });
            edge.Slide = box.Node;
            _tree.AppendChild(box.Node, new SlideBand(this, edge).Element.Node);

            // The window has no root yet when the tool is out before the first frame; it has one once the tool is laid out.
            var laid = new LayoutSizeState();
            Computed<bool> isLaid = Computed.Create(() => laid.Size.Get() != default);
            _ = box.LayoutSize(laid);
            _ = Effect.Create(() =>
            {
                if (isLaid.Get())
                {
                    Element root = new(_tree, _tree.Root);
                    _ = root.OnPassive(PointerEventKind.Down, EventPhase.Capture, (in PointerEvent e) => PressAnywhere(e.TargetNode));
                }
            });
            Scope.OnCleanup(() => edge.Slide = edge.Slide == box.Node ? default : edge.Slide);
            return box;
        }

        private Element SlidPanel(string id)
        {
            Panel panel = _panels[id];
            Element content = Row(panel.Content.Place().FlexGrow(1).MinWidth(0)).FlexGrow(1).MinWidth(0);
            panel.SlidContent = content.Node;
            Element group = content;
            if (_dress.Slide is { } dress)
            {
                var tool = new DockToolLook
                {
                    Panel = panel.Look,
                    IsFolded = true,
                    CanFold = Computed.Create(() => panel.Definition.Get().CanAutoHide),
                    CanClose = Computed.Create(() => panel.Definition.Get().CanClose),
                    ToggleFold = () => _ = Unfold(id),
                    Close = () => _ = TryClose(id),
                    Menu = () => MenuOf(id),
                };
                group = Column(dress.Header(tool).FlexShrink(0), content.MinHeight(0)).FlexGrow(1).MinWidth(0);
            }

            NodeHandle node = group.Node;
            _ = Effect.Create(() => _tree.SetPartAccessibility(node, Roles.Group with { Name = panel.Title.Get() }));
            return group;
        }

        // Whether a node is in the tool slid out.
        private bool IsSlid(NodeHandle node) => _slid.Peek() is { } id && IsWithin(node, SlideOf(id));

        // The box of the tool slid out, or none: one on its way back at another edge has a box too.
        private NodeHandle SlideOf(string id) => Array.Find(_edges, e => e.Folded.Peek().Contains(id))?.Slide ?? default;

        // A folded tool's button slides the tool out with the focus in its content, and back in; another one's takes its place.
        private void ToggleSlide(string id) => SetSlide(id, _slid.Peek() != id);

        // Slides out the tool the app chose. The focus stays where it is, as when the app selects a tab, but goes from a tool that slides
        // in into the one that takes its place.
        private void Reveal(string id)
        {
            if (IsSlid(_tree.Focus.Focused))
            {
                SetSlide(id, open: true);
            }
            else
            {
                _slid.Set(id);
            }
        }

        private void SetSlide(string id, bool open)
        {
            if (open == (_slid.Peek() == id))
            {
                return;
            }

            KeepFocus();
            _slid.Set(open ? id : null);
            ReactiveRuntime.WhenSettled(() =>
            {
                if (!open || !FocusSlid(id))
                {
                    RestoreFocus();
                }
                else
                {
                    _held = null;
                }
            });
        }

        // The content of the tool slid out takes the focus, where it was last; false when nothing of it does.
        private bool FocusSlid(string id)
        {
            NodeHandle slide = SlideOf(id);
            if (slide.IsNone || !_panels.TryGetValue(id, out Panel? panel))
            {
                return false;
            }

            NodeHandle last = panel.LastFocused;
            return (!last.IsNone && _tree.Nodes.IsAlive(last) && _tree.IsInSubtree(last, slide) && _tree.Focus.Focus(last))
                || (_tree.Nodes.IsAlive(panel.SlidContent) && _tree.Focus.FocusFirstIn(panel.SlidContent))
                || _tree.Focus.FocusFirstIn(_tree.Nodes.GetRef(slide).FirstChild);
        }

        private void SlideIn()
        {
            KeepFocus();
            _slid.Set(null);
            ReactiveRuntime.WhenSettled(RestoreFocus);
        }

        private void PressAnywhere(NodeHandle target)
        {
            // The buttons of the folded tools slide out and in by themselves.
            if (_slid.Peek() is null || IsSlid(target))
            {
                return;
            }

            foreach (NodeHandle button in _buttons.Values)
            {
                if (IsWithin(target, button))
                {
                    return;
                }
            }

            SlideIn();
        }

        // Escape slides the tool back in, unless it is for a popup in front.
        private void Dismiss(in ActionEvent<PopupActions.Dismiss> e)
        {
            if (_slid.Peek() is null || !_tree.IsInSubtree(e.TargetNode, _root))
            {
                e.Propagate();
                return;
            }

            SlideIn();
        }

        // The band at the inner side of a slid-out tool: the pointer and a splitter's keys change the edge's size with it (the owner's
        // answer, Issue #2181, question 3). The layout takes the size at the release, as from a line between two groups.
        private sealed class SlideBand : IAccessibilityRange
        {
            private readonly DockState _dock;
            private readonly Area _edge;
            private double _pressedAt;
            private double _pressedSize;
            private int _pointer;
            private bool _dragged;

            public SlideBand(DockState dock, Area edge)
            {
                (_dock, _edge) = (dock, edge);
                string context = PrimitiveKeyBindings.SplitterContext;
                if (edge.IsAcross)
                {
                    context += " " + PrimitiveKeyBindings.HorizontalContext;
                }

                float hit = (float)BandOptions.HitThickness;
                Element band = Box()
                    .Focusable()
                    .Cursor(edge.IsAcross ? CursorKind.ResizeEW : CursorKind.ResizeNS)
                    .PartKeyContext(context)
                    .OnActionsOf<SplitterAction>(Act)
                    .OnSetRangeValue(SetSize)
                    .OnIncrement(() => SetSize(edge.Size.Peek() + BandOptions.KeyboardStep))
                    .OnDecrement(() => SetSize(edge.Size.Peek() - BandOptions.KeyboardStep))
                    .On(PointerEventKind.Down, EventPhase.Bubble, Down)
                    .On(PointerEventKind.Move, EventPhase.Bubble, Move)
                    .On(PointerEventKind.Up, EventPhase.Bubble, Up)
                    .On(PointerEventKind.Cancel, EventPhase.Bubble, Cancel);
                Element = edge.Side switch
                {
                    DockSide.Left => band.Width(hit).Absolute(top: 0, right: 0, bottom: 0),
                    DockSide.Top => band.Height(hit).Absolute(left: 0, right: 0, bottom: 0),
                    DockSide.Right => band.Width(hit).Absolute(left: 0, top: 0, bottom: 0),
                    _ => band.Height(hit).Absolute(left: 0, top: 0, right: 0),
                };
                UiTree tree = dock._tree;
                NodeHandle node = band.Node;
                tree.SetPartAccessibility(
                    node,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Separator,
                        Orientation = edge.IsAcross ? SemanticsOrientation.Vertical : SemanticsOrientation.Horizontal,
                    }
                );
                tree.SetAccessibilityRange(node, this);
                _ = Effect.Create(() =>
                {
                    _ = edge.Size.Get();
                    tree.MarkAccessibilitySelf(node);
                });
                Scope.OnCleanup(End);
            }

            public Element Element { get; }

            // From the panel's least size to the room of the dock's content.
            public SemanticsRange? Range
            {
                get
                {
                    (double least, double most) = Limits();
                    double value = _edge.Size.Peek();
                    return new SemanticsRange(Math.Min(least, value), Math.Max(most, value), value, BandOptions.KeyboardStep);
                }
            }

            public string? ValueText => null;

            public string? Name => _dock._slid.Peek() is { } id && _dock._panels.TryGetValue(id, out Panel? panel) ? panel.Title.Get() : null;

            private bool Grows => _edge.Side is DockSide.Left or DockSide.Top;

            private (double Least, double Most) Limits()
            {
                Size least =
                    _dock._slid.Peek() is { } id && _dock._panels.TryGetValue(id, out Panel? panel) ? panel.Definition.Peek().MinimumSize : default;
                UiTree tree = _dock._tree;
                Rect room = tree.Nodes.GetRef(tree.Nodes.GetRef(_edge.Slide).Parent).Layout.Rect;
                (double low, double high) = _edge.IsAcross ? (least.Width, room.Width) : (least.Height, room.Height);
                return (low, Math.Max(low, high));
            }

            private void SetSize(double size)
            {
                (double least, double most) = Limits();
                _edge.Size.Set(Math.Clamp(size, least, most));
            }

            private void Act(in ActionEvent<SplitterAction> e)
            {
                double step = Grows ? BandOptions.KeyboardStep : -BandOptions.KeyboardStep;
                switch (e.Action.Step)
                {
                    case SplitterStep.Backward:
                        SetSize(_edge.Size.Peek() - step);
                        break;
                    case SplitterStep.Forward:
                        SetSize(_edge.Size.Peek() + step);
                        break;
                    case SplitterStep.ToMinimum:
                        SetSize(0);
                        break;
                    case SplitterStep.ToMaximum:
                        SetSize(double.MaxValue);
                        break;
                    case SplitterStep.CancelDrag when _dragged:
                        _edge.Size.Set(_pressedSize);
                        End();
                        break;
                    default:
                        e.Propagate();
                        break;
                }
            }

            private double Along(in PointerEvent e) => _edge.IsAcross ? e.Position.X : e.Position.Y;

            private void Down(in PointerEvent e)
            {
                if (e.Button != PointerButton.Left || _dragged)
                {
                    return;
                }

                e.StopPropagation();
                e.Capture(Element);
                (_dragged, _pointer, _pressedAt, _pressedSize) = (true, e.PointerId, Along(e), _edge.Size.Peek());
                _dock._edgeDrag.Set(true);
            }

            private void Move(in PointerEvent e)
            {
                if (_dragged && e.PointerId == _pointer)
                {
                    e.StopPropagation();
                    double moved = Along(e) - _pressedAt;
                    SetSize(_pressedSize + (Grows ? moved : -moved));
                }
            }

            private void Up(in PointerEvent e)
            {
                if (_dragged && e.PointerId == _pointer && e.Button == PointerButton.Left)
                {
                    e.StopPropagation();
                    End();
                }
            }

            // A lost capture ends the drag as a release does.
            private void Cancel(in PointerEvent e)
            {
                if (_dragged && e.PointerId == _pointer)
                {
                    End();
                }
            }

            private void End()
            {
                if (_dragged)
                {
                    _dragged = false;
                    _dock._edgeDrag.Set(false);
                }
            }
        }
    }
}
