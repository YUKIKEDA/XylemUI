namespace XylemUI.Primitives;

/// <content>
/// The menu of a dock's tabs and of its folded tools, and what the dock has read (design §13.1, "ドッキング", "右クリックのメニュー" and
/// "読み上げ").
/// </content>
public static partial class Primitive
{
    private sealed partial class DockState
    {
        // The panels the user asked to close, whose close is read once the layout is without them: the app may ask the user first.
        private readonly Dictionary<string, Panel> _closing = [];

        // What the announcer reads. Texts that follow each other fast, as from "Close Others", are read as a burst: the first, and the last.
        private readonly BurstAnnouncer? _announcer;
        private Func<PrimitiveStrings, string> _said = static _ => string.Empty;

        // The menu of a panel's tab or folded name, made as it opens. What a restriction forbids stays, disabled.
        private Element MenuOf(string id)
        {
            string Text(Func<PrimitiveStrings, string> text) => text(_strings.Get());
            DockPanel panel = _panels[id].Definition.Peek();
            GroupView? group = _groupOf.GetValueOrDefault(id);
            AppMenuCommand Item(Func<PrimitiveStrings, string> text, Action run, bool enabled) =>
                new(() => Text(text)) { OnSelect = run, Enabled = enabled };
            var items = new List<AppMenuItem> { Item(static s => s.CloseButtonLabel, () => TryClose(id), panel.CanClose) };
            if (panel.Kind == DockPanelKind.Document)
            {
                items.Add(Item(static s => s.DockCloseOthersLabel, () => CloseAll(Others(id, after: false)), Others(id, after: false).Count > 0));
                items.Add(Item(static s => s.DockCloseRightLabel, () => CloseAll(Others(id, after: true)), Others(id, after: true).Count > 0));
            }
            else
            {
                items.Add(
                    Item(static s => s.DockAutoHideLabel, () => ToggleFold(id), group is null ? panel.CanAutoHide : CanFold(id, group)) with
                    {
                        Checked = Signal.Create(group is null),
                    }
                );
            }

            AppMenuCommand Beside(DockSide side) =>
                Item(s => GroupName(side, s), () => MoveBeside(id, side), group is not null && TargetBeside(id, group, side) is not null);
            AppMenuCommand Edge(Area edge) =>
                Item(s => PlaceName(edge, s), () => MoveToEdge(id, edge), (panel.Places & edge.Place) != 0 && AreaOf(id) != edge);
            items.Add(
                new AppSubmenu(
                    () => Text(static s => s.DockMoveLabel),
                    () =>
                        [
                            Beside(DockSide.Left),
                            Beside(DockSide.Right),
                            Beside(DockSide.Top),
                            Beside(DockSide.Bottom),
                            Edge(_edges[0]),
                            Edge(_edges[1]),
                            Edge(_edges[2]),
                            Edge(_edges[3]),
                        ]
                )
                {
                    Enabled = panel.CanMove,
                }
            );
            bool zoomed = group is not null && _zoomShown.Peek() == group;
            items.Add(
                Item(
                    zoomed ? static s => s.RestoreButtonLabel : static s => s.DockMaximizeLabel,
                    () => _zoomed.Set(zoomed ? null : id),
                    group is not null
                )
            );
            return AppMenuPanel(new AppSubmenu(static () => string.Empty, () => items), _dress.Menu ?? AppMenuKit.Plain);
        }

        // The documents of a panel's group that can be closed, but the panel; those after it, or all.
        private List<string> Others(string id, bool after)
        {
            IReadOnlyList<string> panels = _groupOf[id].Model.Panels;
            var others = new List<string>();
            bool passed = !after;
            foreach (string other in panels)
            {
                if (other == id)
                {
                    passed = true;
                }
                else if (passed && _panels[other].Definition.Peek() is { Kind: DockPanelKind.Document, CanClose: true })
                {
                    others.Add(other);
                }
            }

            return others;
        }

        private void CloseAll(List<string> ids)
        {
            foreach (string id in ids)
            {
                Close(id);
            }
        }

        // The area a panel is in, or whose edge it is folded to.
        private Area? AreaOf(string id) =>
            _groupOf.TryGetValue(id, out GroupView? group) ? group.Area : Array.Find(_edges, e => e.Folded.Peek().Contains(id));

        private void ToggleFold(string id)
        {
            if (_groupOf.TryGetValue(id, out GroupView? group))
            {
                _ = Fold(id, group);
            }
            else
            {
                _ = Unfold(id);
            }
        }

        // Puts a folded tool back to its edge.
        private bool Unfold(string id)
        {
            if (AreaOf(id) is not { } edge || !Allows(id, static p => p.CanAutoHide))
            {
                return false;
            }

            _layout.Set(_layout.Peek().AutoHide(id, false));
            SayMoved(id, strings => PlaceName(edge, strings));
            return true;
        }

        private void MoveBeside(string id, DockSide side)
        {
            if (_groupOf.TryGetValue(id, out GroupView? group))
            {
                _ = Move(id, group, side);
            }
        }

        private void MoveToEdge(string id, Area edge)
        {
            _layout.Set(_layout.Peek().Move(id, DockTarget.Edge(edge.Side!.Value)));
            SayMoved(id, strings => PlaceName(edge, strings));
        }

        private static string GroupName(DockSide side, PrimitiveStrings strings) =>
            side switch
            {
                DockSide.Left => strings.DockLeftGroupLabel,
                DockSide.Top => strings.DockGroupAboveLabel,
                DockSide.Right => strings.DockRightGroupLabel,
                _ => strings.DockGroupBelowLabel,
            };

        // The name of an area as a place to move to.
        private static string PlaceName(Area area, PrimitiveStrings strings) =>
            area.Side switch
            {
                DockSide.Left => strings.DockLeftEdgeLabel,
                DockSide.Top => strings.DockTopEdgeLabel,
                DockSide.Right => strings.DockRightEdgeLabel,
                DockSide.Bottom => strings.DockBottomEdgeLabel,
                _ => strings.DockDocumentsLabel,
            };

        private void SayMoved(string id, Func<PrimitiveStrings, string> place)
        {
            Panel panel = _panels[id];
            Say(strings => strings.DockMovedMessage(panel.Title.Get(), place(strings)));
        }

        // Has the closes the user asked for read, of the panels the layout does not show any more.
        private void SayClosed()
        {
            foreach ((string id, Panel panel) in _closing)
            {
                if (AreaOf(id) is null)
                {
                    _ = _closing.Remove(id);
                    Say(strings => strings.DockClosedMessage(panel.Title.Get()));
                }
            }
        }

        // A press or a key in a document the user asked to close tells that the app kept it: a close from the app's code later is not the
        // one they asked for.
        private Element Used(string id, Element content) =>
            content
                .On(PointerEventKind.Down, EventPhase.Capture, (in PointerEvent _) => _closing.Remove(id))
                .On(KeyEventKind.Down, EventPhase.Capture, (in KeyEvent _) => _closing.Remove(id));

        private void Say(Func<PrimitiveStrings, string> text)
        {
            _said = text;
            _announcer?.Changed();
        }
    }
}
