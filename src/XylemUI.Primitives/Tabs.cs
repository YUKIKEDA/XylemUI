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
    /// <see cref="Stack{T, TKey}"/> that share <paramref name="selected"/>, the strip before the content. Each content is made the
    /// first time its tab is selected, and kept, hidden and paused, while another tab is. Control+Tab and Control+Page Down select
    /// the next tab that can be chosen, and Control+Shift+Tab and Control+Page Up the one before, round the ends, from anywhere in
    /// the set; an inner set of tabs takes them first, and leaves them to the outer one when it has no other tab. When the focus was
    /// in the content, it goes to the node of the new content that had it last, else to the content's first node that can take it,
    /// else to the selected tab; when it was on a tab, it goes to the selected tab. Assistive technology reads each content as the
    /// panel of its tab: the tab controls the panel, and the panel is named by the tab.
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
        return new TabsState<T, TKey>(selected).Build(items, key, tab, content, strip ?? new TabStripOptions<T>(), stack);
    }

    // One set of tabs: its strip, its stack, and the tab and the panel of each key, linked for assistive technology once both are
    // made.
    private sealed class TabsState<T, TKey>(Signal<TKey> selected)
        where TKey : notnull
    {
        private static readonly AccessibilityInfo PanelInfo = new() { Role = SemanticsRole.TabPanel };

        private readonly Dictionary<TKey, NodeHandle> _tabs = [];
        private readonly Dictionary<TKey, NodeHandle> _panels = [];
        private TabStripState<T, TKey> _strip = null!;
        private StackState<T, TKey> _stack = null!;
        private UiTree _tree = null!;

        public Element Build(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            Func<TabLook<T>, Element> tab,
            Func<IReadOnlySignal<T>, Element> content,
            TabStripOptions<T> stripOptions,
            StackOptions? stackOptions
        )
        {
            _strip = new TabStripState<T, TKey>(items, key, selected, tab, stripOptions);
            Element strip = _strip.Build(TabMade);
            _tree = strip.Tree!;
            _stack = StackState<T, TKey>.Create(items, key, selected, content, stackOptions, PanelMade, FocusSelectedTab);
            Element root = stripOptions.Orientation == SemanticsOrientation.Horizontal ? Column(strip, _stack.Element) : Row(strip, _stack.Element);
            return root.PartKeyContext(PrimitiveKeyBindings.TabsContext).OnActionsOf<TabsAction>(Act);
        }

        private void TabMade(TKey key, Element tab)
        {
            _tabs[key] = tab.Node;
            Scope.OnCleanup(() => Forget(_tabs, key, tab.Node));
            if (_panels.TryGetValue(key, out NodeHandle panel))
            {
                Link(tab.Node, panel);
            }
        }

        private void PanelMade(TKey key, Element panel)
        {
            _tree.SetPartAccessibility(panel.Node, PanelInfo);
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

        // The tab controls its panel, and the panel is named by its tab (APG's Tabs; design §13.1, the table of the roles).
        private void Link(NodeHandle tab, NodeHandle panel)
        {
            _tree.AddAccessibilityRelation(tab, AccessibilityRelation.Controls, panel);
            _tree.AddAccessibilityRelation(panel, AccessibilityRelation.LabelledBy, tab);
        }

        // The content of a tab with no node that takes the focus: the tab takes it (WinUI's TabView.cpp lines 998 to 1002).
        private void FocusSelectedTab()
        {
            NodeHandle node = _strip.SelectedNode();
            if (!node.IsNone && _tree.Focus.CanFocus(node))
            {
                _ = _tree.Focus.Focus(node);
            }
        }

        // Control+Tab and its kin, from anywhere in the set: the next or the previous tab is selected, and the focus follows.
        private void Act(in ActionEvent<TabsAction> e)
        {
            if (!_strip.Step(e.Action.Forward, out TKey next, out NodeHandle tab))
            {
                e.Propagate();
                return;
            }

            NodeHandle focused = _tree.Focus.Focused;
            bool onStrip = _tree.IsInSubtree(focused, _strip.List);
            if (_tree.IsInSubtree(focused, _stack.Element.Node))
            {
                _stack.FocusOnNextShow();
            }

            selected.Set(next);
            if (onStrip && _tree.Focus.Focused != tab && _tree.Focus.CanFocus(tab))
            {
                _ = _tree.Focus.Focus(tab);
            }
        }
    }
}
