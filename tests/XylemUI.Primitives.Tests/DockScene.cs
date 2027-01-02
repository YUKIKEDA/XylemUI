using XylemUI.Testing;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// A dock of 800 × 600 at (0, 0) in a box that counts the actions the dock leaves, with the looks and the contents kept by panel.
internal sealed class DockScene : IAsyncDisposable
{
    private Element _box;
    private Element _face;

    public HeadlessApp App { get; private set; } = null!;

    public Signal<DockLayout> Layout { get; private set; } = null!;

    public DockLayout Now => Layout.Peek();

    private int _read;

    public int PassedOn { get; private set; }

    public HashSet<string> Forgotten { get; } = [];

    public Dictionary<string, int> Made { get; } = [];

    public Dictionary<string, Element> Tabs { get; } = [];

    public Dictionary<string, Element> Folded { get; } = [];

    public Dictionary<string, Element> X { get; } = [];

    public Dictionary<string, Element> Y { get; } = [];

    // The rows of the panels "r…", whose content is 20 rows of two boxes. That of a panel "o…" is larger than its group: a box 900 wide
    // (X) over a box that scrolls 1,000 and takes the rest (Y). That of "h…" is two boxes 900 high, of which only the first (X) may
    // shrink.
    public HashSet<NodeHandle> Rows { get; } = [];

    private Dictionary<string, IReadOnlySignal<string>> Titles { get; } = [];

    public static async Task<DockScene> StartAsync(
        Func<DockLayout, DockLayout> layout,
        DockOptions? options = null,
        Func<Element, Element>? around = null
    )
    {
        var scene = new DockScene();
        scene.Layout = Signal.Create(layout(DockLayout.Create(scene.Define)));
        string NameOf(DockPanelLook look) => look.Title.Get();
        var dress = new DockDress(
            group => new DockGroupDress(look => scene.Tabs[NameOf(group.PanelOf(look.Item.Get()))] = Box().Width(40).Height(20)),
            (panel, _, _) => scene.Folded[NameOf(panel)] = Box().Width(30).Height(20),
            dropFace: () => scene._face = Box()
        );
        scene.App = await HeadlessApp.StartAsync(
            () =>
            {
                Element dock = ThemedDock(scene.Layout, options, dress).FlexGrow(1).MinWidth(0);
                scene._box = Row(around?.Invoke(dock) ?? dock)
                    .Width(800)
                    .Height(600)
                    .OnActionsOf<DockAction>(
                        (in ActionEvent<DockAction> e) =>
                        {
                            scene.PassedOn++;
                            e.Propagate();
                        }
                    )
                    .OnActionsOf<TabsAction>((in ActionEvent<TabsAction> _) => scene.PassedOn++);
                return Column(scene._box).AlignItems(AlignItems.Start);
            },
            new HeadlessOptions { Width = 1000, Height = 700 }
        );
        _ = scene.App.PumpAndSettle();
        return scene;
    }

    public void Change(Func<DockLayout, DockLayout> change)
    {
        Layout.Set(change(Layout.Peek()));
        _ = App.PumpAndSettle();
    }

    public ScopeHandle Watch(Action changed) =>
        Scope.Create(() =>
            Effect.Create(() =>
            {
                _ = Layout.Get();
                changed();
            })
        );

    public void Resize(float width, float height)
    {
        _ = _box.Width(width).Height(height);
        _ = App.PumpAndSettle();
    }

    public bool Press(Key key, KeyModifiers modifiers = default)
    {
        bool handled = App.Keyboard.Press(key, modifiers);
        _ = App.PumpAndSettle();
        return handled;
    }

    // Dispatches an action from the focused node, as a menu does.
    public void Do(IAction action)
    {
        _ = App.Tree.MainWindow.Actions.Dispatch(App.Tree.MainWindow.Focus.Focused, action);
        _ = App.PumpAndSettle();
    }

    // Selects a panel and puts the focus on its "x".
    public void FocusIn(string id)
    {
        if (GroupOf(id).Selected != id)
        {
            Change(l => l.Select(id));
        }

        Assert.True(App.Focus(X[id]), id);
        _ = App.PumpAndSettle();
    }

    public void Drag(int from, int to)
    {
        App.Pointer.Move(from, 300);
        App.Pointer.Down();
        _ = App.PumpAndSettle();
        App.Pointer.Move(to, 300);
        _ = App.PumpAndSettle();
        App.Pointer.Up();
        _ = App.PumpAndSettle();
    }

    // Presses a panel's tab and drags it to a point, with the button still down.
    public void DragTab(string id, int x, int y)
    {
        Element shown = Tabs[id];
        Rect tab = App.Tree.WindowBoxOf(shown.Node);
        App.Pointer.Move((int)tab.X + 5, (int)tab.Y + 5);
        App.Pointer.Down();
        App.Pointer.Move((int)tab.X + 20, (int)tab.Y + 5);
        _ = App.PumpAndSettle();

        // The drag's picture of the tab is made by the same function, and is gone after the drag.
        Tabs[id] = shown;
        Hover(x, y);
    }

    public void Hover(int x, int y)
    {
        App.Pointer.Move(x, y);
        _ = App.PumpAndSettle();
    }

    public void Drop()
    {
        App.Pointer.Up();
        _ = App.PumpAndSettle();
    }

    // The face that shows where the drop puts the tab, or null while none does.
    public Rect? Face() => App.Tree.WrittenStyleOf(_face.Node).Hidden ? null : App.Tree.WindowBoxOf(_face.Node);

    // The layout in short: "|" splits left and right, "/" top and bottom, and the edges with a panel follow the documents.
    public string Shape()
    {
        DockLayout now = Now;
        static string Of(DockNode node) =>
            node switch
            {
                DockGroup group => string.Join(',', group.Panels),
                DockSplit split => $"({string.Join(split.Axis == SemanticsOrientation.Horizontal ? '|' : '/', split.Children.Select(Of))})",
                _ => "?",
            };
        return Of(now.Documents)
            + string.Concat(
                new[] { ("left", now.Left), ("top", now.Top), ("right", now.Right), ("bottom", now.Bottom) }.Select(e =>
                    (e.Item2.Content is { } content ? $" {e.Item1}:{Of(content)}" : string.Empty)
                    + (e.Item2.AutoHidden.Count > 0 ? $" {e.Item1}!{string.Join(',', e.Item2.AutoHidden)}" : string.Empty)
                )
            );
    }

    // Opens the menu of a tab or a folded name with the right button, and returns its items (Items).
    public string[] OpenMenu(Element target)
    {
        App.Pointer.Click(target, PointerButton.Right);
        _ = App.PumpAndSettle();
        return Items();
    }

    // The items of the open menus: the name, "-" before a disabled one, and "+" before a checked one.
    public string[] Items() =>
        [
            .. MenuNodes()
                .Select(n =>
                    (n.Info.IsDisabled ? "-" : string.Empty) + ((n.Info.States & SemanticsStates.Checked) != 0 ? "+" : string.Empty) + n.Info.Name
                ),
        ];

    // Chooses an item of an open menu, or opens its submenu.
    public void Choose(string name)
    {
        App.Pointer.Click(MenuNodes().Single(n => n.Info.Name == name).Element);
        _ = App.PumpAndSettle();
    }

    // What was read since the last call.
    public string[] Said()
    {
        string[] said = [.. App.Announcements.Skip(_read).Select(a => a.Message)];
        _read = App.Announcements.Count;
        return said;
    }

    private IEnumerable<(Element Element, AccessibilityNodeInfo Info)> MenuNodes() =>
        App.FindByRole(SemanticsRole.MenuItem)
            .Concat(App.FindByRole(SemanticsRole.MenuItemCheckBox))
            .Select(e => (e, App.AccessibilityOf(e)))
            .OrderBy(n => n.Item2.Bounds.X)
            .ThenBy(n => n.Item2.Bounds.Y);

    // The group of the layout that holds a panel.
    public DockGroup GroupOf(string id)
    {
        DockLayout now = Now;
        return new[] { now.Documents, now.Left.Content, now.Top.Content, now.Right.Content, now.Bottom.Content }
            .SelectMany(Groups)
            .Single(g => g.Panels.Contains(id));
    }

    // The node of a panel's group: its tabs and its content.
    public NodeHandle GroupNode(string id)
    {
        NodeHandle node = Tabs[id].Node;
        while (App.Tree.Nodes.GetRef(node).Input?.KeyContext?.Has(PrimitiveKeyBindings.TabsContext) != true)
        {
            node = App.Tree.Nodes.GetRef(node).Parent;
        }

        return node;
    }

    public Rect GroupBox(string id) => App.Tree.WindowBoxOf(GroupNode(id));

    // The box of the tool slid out: the named group around its content.
    public Rect SlidBox(string id) => App.Tree.WindowBoxOf(Assert.Single(App.FindByRole(SemanticsRole.Group, id)).Node);

    // Whether a panel's content can take the focus: it is made, placed, and not hidden.
    public bool IsShown(string id) =>
        X.TryGetValue(id, out Element x) && App.Tree.Nodes.IsAlive(x.Node) && App.Tree.MainWindow.Focus.CanFocus(x.Node);

    public bool? IsExpanded(Element look) => App.AccessibilityOf(new Element(App.Tree, App.Tree.Nodes.GetRef(look.Node).Parent)).IsExpanded;

    public string?[] Regions() => [.. App.FindByRole(SemanticsRole.Region).Select(r => App.AccessibilityOf(r).Name).Order()];

    // The focused node: "d1.x", "tab d1", or "fold t1", else "other".
    public string Focused()
    {
        NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
        if (focused.IsNone)
        {
            return "none";
        }

        NodeHandle child = App.Tree.Nodes.GetRef(focused).FirstChild;
        return X.FirstOrDefault(p => p.Value.Node == focused).Key is { } x ? x + ".x"
            : Y.FirstOrDefault(p => p.Value.Node == focused).Key is { } y ? y + ".y"
            : Tabs.FirstOrDefault(p => p.Value.Node == focused).Key is { } tab ? "tab " + tab
            : Folded.FirstOrDefault(p => p.Value.Node == child || p.Value.Node == focused).Key is { } fold ? "fold " + fold
            : "other";
    }

    // What waits to be read has its time: an app that ends with a timer due throws.
    public ValueTask DisposeAsync()
    {
        _ = App.PumpAndSettle();
        return App.DisposeAsync();
    }

    private static IEnumerable<DockGroup> Groups(DockNode? node) =>
        node switch
        {
            DockGroup group => [group],
            DockSplit split => split.Children.SelectMany(Groups),
            _ => [],
        };

    private Element RowsOf()
    {
        var made = new Element[20];
        for (int i = 0; i < made.Length; i++)
        {
            made[i] = Row(Box().Width(50).Height(10), Box().Width(20).Height(8));
            _ = Rows.Add(made[i].Node);
        }

        return Column(made);
    }

    private DockPanel? Define(string id)
    {
        if (Forgotten.Contains(id))
        {
            return null;
        }

        if (!Titles.TryGetValue(id, out IReadOnlySignal<string>? title))
        {
            Titles[id] = title = Signal.Create(id);
        }

        var panel = new DockPanel(title, () =>
        {
            Made[id] = Made.GetValueOrDefault(id) + 1;
            X[id] = Box().Width(50).Height(20).Focusable();
            Y[id] = Box().Width(50).Height(20).Focusable();
            return id[0] switch
            {
                'r' => RowsOf(),
                'o' => Column(X[id].Width(900).FlexShrink(0), Y[id] = ScrollView(Box().Height(1000)).FlexGrow(1).MinHeight(0)),
                'h' => Column(X[id].Height(900), Y[id].Height(900).FlexShrink(0)),
                _ => Column(X[id], Y[id]),
            };
        });
        return id[0] switch
        {
            't' => panel with { Kind = DockPanelKind.Tool, DefaultPlace = DockSide.Left },
            'b' => panel with { Kind = DockPanelKind.Tool, Places = DockPlaces.Bottom | DockPlaces.Documents },
            'l' => panel with { Kind = DockPanelKind.Tool, DefaultPlace = DockSide.Left, CanClose = false, CanMove = false, CanAutoHide = false },
            'n' => panel with { CanClose = false, CanMove = false },
            _ => panel,
        };
    }
}
