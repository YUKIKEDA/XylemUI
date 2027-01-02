using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The set of tabs (design §13.1, "The container group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a set of tabs (design §13.1, "The container group"): a <see cref="TabStrip{T, TKey}"/> and a
    /// <see cref="Stack{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{TKey}, Func{IReadOnlySignal{T}, Element}, StackOptions?)"/> that share <paramref name="selected"/>, the strip before the content. Each content is made the
    /// first time its tab is selected, and kept, hidden and paused, while another tab is. Control+Tab and Control+Page Down select
    /// the next tab that can be chosen, and Control+Shift+Tab and Control+Page Up the one before, round the ends, from anywhere in
    /// the set; an inner set of tabs takes them first, and leaves them to the outer one when it has no other tab. When the focus was
    /// in the content, it goes to the node of the new content that had it last, else to the content's first node that can take it,
    /// else to the selected tab; when it was on a tab, it goes to the selected tab. Control+Shift+Page Down and Control+Shift+Page Up
    /// ask to move the selected tab one place (<see cref="TabStripOptions{T}.MoveRequested"/>), up to the ends, and Control+F4 asks
    /// to close it when it can be closed (<see cref="TabStripOptions{T}.CloseRequested"/>); a content that had the focus when its
    /// tab closed gives it to the content shown next, as Control+Tab does. Assistive technology reads each content as the
    /// panel of its tab: the tab controls the panel, and the panel is named by the tab. Where the set has a height, the content
    /// takes what the strip leaves of it.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the tabs apart.</typeparam>
    /// <param name="items">The items, one tab and one content for each, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected tab, written both ways.</param>
    /// <param name="tab">Makes the look of a tab.</param>
    /// <param name="content">Makes the content of a tab from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="strip">The strip's settings; the defaults when <see langword="null"/>.</param>
    /// <param name="stack">The content's settings; the defaults when <see langword="null"/>.</param>
    /// <returns>The set's root, which holds the strip and the content.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Tabs<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<TabLook<T>, Element> tab,
        Func<IReadOnlySignal<T>, Element> content,
        TabStripOptions<T>? strip = null,
        StackOptions? stack = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(Tabs));
        return new TabsState<T, TKey>(selected).Build(
            items,
            key,
            TabStripState<T, TKey>.LookOf(tab),
            content,
            strip ?? new TabStripOptions<T>(),
            stack
        );
    }

    // One set of tabs: its strip, its stack, and the tab and the panel of each key, linked for assistive technology once both are
    // made.
    private sealed class TabsState<T, TKey>(Signal<TKey> selected)
        where TKey : notnull
    {
        private readonly TabPanelLinks<TKey> _links = new();
        private TabStripState<T, TKey> _strip = null!;
        private StackState<T, TKey> _stack = null!;
        private UiTree _tree = null!;

        /// <summary>
        /// Gets the strip, once the set is built.
        /// </summary>
        public TabStripState<T, TKey> Strip => _strip;

        // What sets up the strip before it is built.
        public Action<TabStripState<T, TKey>>? Prepare { get; set; }

        /// <summary>
        /// Gives the focus to the content of the selected key: to the node of it that had the focus last, else its first node that can
        /// take it, else the selected tab.
        /// </summary>
        public void FocusContent() => _stack.FocusShown();

        /// <summary>
        /// Gets the box that holds the contents, under the strip.
        /// </summary>
        public Element Content => _stack.Element;

        public Element Build(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            Func<TabLook<T>, IReadOnlySignal<int>, IReadOnlySignal<StepState>, Element> tab,
            Func<IReadOnlySignal<T>, Element> content,
            TabStripOptions<T> stripOptions,
            StackOptions? stackOptions
        )
        {
            _strip = new TabStripState<T, TKey>(items, key, selected, tab, stripOptions);
            Prepare?.Invoke(_strip);
            Element strip = _strip.Build(_links.TabMade);
            _strip.Closing = Closing;
            _tree = strip.Tree!;
            _links.Tree = _tree;
            _stack = StackState<T, TKey>.Create(
                items,
                key,
                selected,
                content,
                stackOptions,
                _links.PanelMade,
                () => FocusSelected(_strip, _tree),
                select: selected.Set,
                neighborOf: _strip.Neighbor
            );
            Element root = StripAndStack(strip, _stack.Element, stripOptions.Orientation);
            return root.PartKeyContext(PrimitiveKeyBindings.TabsContext).OnActionsOf<TabsAction>(Act);
        }

        // A tab asked to close while the focus is in its content: the content shown next takes the focus, as after Control+Tab.
        private void Closing(TKey key)
        {
            if (_tree.IsInSubtree(_tree.WindowOfPart(_strip.List).Focus.Focused, _stack.Element.Node))
            {
                _stack.FocusOnRemovalOf(key);
            }
        }

        // Control+Tab and its kin, from anywhere in the set: the next or the previous tab is selected, and the focus follows. A move
        // or a close of the selected tab is asked of the strip; one it cannot ask goes on to the sets around.
        private void Act(in ActionEvent<TabsAction> e)
        {
            TabsVerb verb = e.Action.Verb;
            if (verb != TabsVerb.Select)
            {
                if (!(verb == TabsVerb.Move ? _strip.Move(e.Action.Forward) : _strip.CloseSelected()))
                {
                    e.Propagate();
                }

                return;
            }

            if (!_strip.Step(e.Action.Forward, out TKey next, out NodeHandle tab))
            {
                e.Propagate();
                return;
            }

            Select(next, tab);
        }

        /// <summary>
        /// Selects a key's tab, and moves the focus with it: from the content to the new content, and from the strip to the new tab.
        /// </summary>
        /// <param name="next">The key.</param>
        /// <param name="tab">The node of its tab.</param>
        public void Select(TKey next, NodeHandle tab)
        {
            FocusManager focus = _tree.WindowOfPart(_strip.List).Focus;
            NodeHandle focused = focus.Focused;
            bool onStrip = _tree.IsInSubtree(focused, _strip.List);
            if (_tree.IsInSubtree(focused, _stack.Element.Node))
            {
                _stack.FocusOnNextShow();
            }

            selected.Set(next);
            if (onStrip && focus.Focused != tab && focus.CanFocus(tab))
            {
                _ = focus.Focus(tab);
            }
        }
    }

    // The strip and the content of the selected key. The content takes the height the strip leaves where the set has one, as WinUI's
    // TabView gives its content the row of `*` (TabView.xaml lines 14 to 17 and 45); beside the strip, a row does so by itself. The
    // set shrinks to a height under its content's, which then scrolls.
    private static Element StripAndStack(Element strip, Element stack, SemanticsOrientation orientation) =>
        (orientation == SemanticsOrientation.Horizontal ? Column(strip.FlexShrink(0), stack.FlexGrow(1).MinHeight(0)) : Row(strip, stack)).MinHeight(
            0
        );

    // The content of a tab or a step with no node that takes the focus: the selected tab takes it (WinUI's TabView.cpp lines 998 to
    // 1002).
    private static void FocusSelected<T, TKey>(TabStripState<T, TKey> strip, UiTree tree)
        where TKey : notnull
    {
        NodeHandle node = strip.SelectedNode();
        if (!node.IsNone && tree.WindowOfPart(node).Focus.CanFocus(node))
        {
            _ = tree.WindowOfPart(node).Focus.Focus(node);
        }
    }

    // The tab and the panel of each key of a set of tabs or a stepper, linked for assistive technology once both are made: the panel
    // is a TabPanel, the tab controls it, and it is named by the tab (APG's Tabs; design §13.1, the table of the roles).
    private sealed class TabPanelLinks<TKey>
        where TKey : notnull
    {
        private static readonly AccessibilityInfo PanelInfo = new() { Role = SemanticsRole.TabPanel };

        private readonly Dictionary<TKey, NodeHandle> _tabs = [];
        private readonly Dictionary<TKey, NodeHandle> _panels = [];

        public UiTree Tree { get; set; } = null!;

        public void TabMade(TKey key, Element tab)
        {
            _tabs[key] = tab.Node;
            Scope.OnCleanup(() => Forget(_tabs, key, tab.Node));
            if (_panels.TryGetValue(key, out NodeHandle panel))
            {
                Link(tab.Node, panel);
            }
        }

        public void PanelMade(TKey key, Element panel)
        {
            Tree.SetPartAccessibility(panel.Node, PanelInfo);
            _panels[key] = panel.Node;
            Scope.OnCleanup(() => Forget(_panels, key, panel.Node));
            if (_tabs.TryGetValue(key, out NodeHandle tab))
            {
                Link(tab, panel.Node);
            }
        }

        private static void Forget(Dictionary<TKey, NodeHandle> nodes, TKey key, NodeHandle node)
        {
            if (nodes.TryGetValue(key, out NodeHandle kept) && kept == node)
            {
                _ = nodes.Remove(key);
            }
        }

        private void Link(NodeHandle tab, NodeHandle panel)
        {
            Tree.AddAccessibilityRelation(tab, AccessibilityRelation.Controls, panel);
            Tree.AddAccessibilityRelation(panel, AccessibilityRelation.LabelledBy, tab);
        }
    }
}
