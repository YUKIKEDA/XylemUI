using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The access keys of the menus (design §13.1, "Access keys").
/// </content>
public static partial class Primitive
{
    // The access keys of each tree: the key of each AccessText's node, and what each menu item and menu bar item does with its key,
    // which a letter typed in an open menu or a selected menu bar finds.
    private static readonly ConditionalWeakTable<UiTree, AccessKeyRegistry> AccessKeys = [];

    // The menu bars of each window: a selected one stops the access keys of its own window alone.
    private static readonly ConditionalWeakTable<UiWindow, MenuBars> BarsOf = [];

    private static readonly SpanStyle Underlined = new(Decoration: new TextDecoration(DecorationLines.Underline));

    /// <summary>
    /// Makes a text with an access key (design §13.1, "Access keys"): the character after the first single <c>_</c> is the key, and the
    /// text is drawn without the <c>_</c>; <c>__</c> draws one <c>_</c>. The key is underlined while the window shows the access keys:
    /// always with Windows' "underline access keys" setting on, else after Alt goes down and in a menu opened from the keys, until a
    /// pointer's press. A <see cref="MenuItem(Element, Action, bool)"/> or a <see cref="SubmenuItem"/> takes the key of the first access text in its content:
    /// in an open menu, typing the key, with Alt or without, chooses the item, or moves the focus between the items that share it.
    /// </summary>
    /// <param name="text">The text, with <c>_</c> before its key.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element AccessText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        UiTree tree = UiWindow.Current?.Tree ?? throw new InvalidOperationException("AccessText is made while a window's root function runs.");
        var access = new AccessTextState(tree.CurrentWindow, text);
        Element element = Elements.Text(access.Write);
        if (access.Key is { } key)
        {
            AccessKeyRegistry registry = RegistryOf(tree);
            NodeHandle node = element.Node;
            registry.Texts[node] = key;
            Scope.OnCleanup(() => registry.Texts.Remove(node));
        }

        return element;
    }

    /// <summary>
    /// Makes a text with an access key that <paramref name="text"/> writes again whenever a signal it read changes (design §13.1,
    /// "The app's menu as data"): the key is read as <see cref="AccessText(string)"/> reads it, again with each change. The function
    /// runs in an effect of the current scope, so it may read a context, such as a dictionary's <c>Use()</c>.
    /// </summary>
    /// <param name="text">The text, with <c>_</c> before its key.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    internal static Element AccessTextOf(Func<string> text)
    {
        UiTree tree = UiWindow.Current?.Tree ?? throw new InvalidOperationException("AccessText is made while a window's root function runs.");

        // The text is read in an effect, not in a computed value: a title reads a dictionary (AppStrings.Use(), or the action's
        // title in ActionRegistry), and a context is not read while a computed value computes (Scope.FindContext).
        Signal<string> source = Signal.Create(string.Empty);
        _ = Effect.Create(() => source.Set(text()));
        var access = new AccessTextState(tree.CurrentWindow, source);
        Element element = Elements.Text(access.Write);
        AccessKeyRegistry registry = RegistryOf(tree);
        NodeHandle node = element.Node;
        _ = Effect.Create(() =>
        {
            if (access.KeyNow() is { } key)
            {
                registry.Texts[node] = key;
            }
            else
            {
                _ = registry.Texts.Remove(node);
            }
        });
        Scope.OnCleanup(() => registry.Texts.Remove(node));
        return element;
    }

    // Registers a menu item or a menu bar item, so that a letter typed in its menu or its selected bar finds it.
    private static void RegisterItem(UiTree tree, NodeHandle node, Action activate)
    {
        AccessKeyRegistry registry = RegistryOf(tree);
        registry.Items[node] = activate;
        Scope.OnCleanup(() => registry.Items.Remove(node));
    }

    // Does what a menu item's access key does, for Enter and Space on it. Returns whether the node is a registered item.
    private static bool ActivateItem(UiTree tree, NodeHandle node)
    {
        if (!RegistryOf(tree).Items.TryGetValue(node, out Action? activate))
        {
            return false;
        }

        activate();
        return true;
    }

    // The access keys of a tree, made the first time: the tree's windows then send it their access keys.
    private static AccessKeyRegistry RegistryOf(UiTree tree) => AccessKeys.GetValue(tree, static tree =>
        {
            var registry = new AccessKeyRegistry();
            tree.AccessKeys = WindowKey;
            tree.AccessKeyOf = (tree, node) => AccessKeyOf(tree, registry, node);
            return registry;
        });

    // Registers what a node does with the access key of an access text under it: a button clicks, a label focuses its target.
    private static void RegisterHost(UiTree tree, NodeHandle node, AccessKeyHost host)
    {
        AccessKeyRegistry registry = RegistryOf(tree);
        registry.Hosts[node] = host;

        // The node the key acts on writes its access key again (design §4.4.1, "The shape of AX4"): a label's target is not under
        // the label, so no change of the label's children marks it.
        NodeHandle target = host.NodeOf(node);
        if (target != node)
        {
            if (!registry.Targets.TryGetValue(target, out List<NodeHandle>? givers))
            {
                registry.Targets[target] = givers = [];
            }

            givers.Add(node);
        }

        tree.MarkAccessibilitySelf(target);
        Scope.OnCleanup(() =>
        {
            _ = registry.Hosts.Remove(node);
            if (registry.Targets.TryGetValue(target, out List<NodeHandle>? givers) && givers.Remove(node) && givers.Count == 0)
            {
                _ = registry.Targets.Remove(target);
            }

            if (tree.Nodes.IsAlive(target))
            {
                tree.MarkAccessibilitySelf(target);
            }
        });
    }

    // The access key that acts on a node, for its node of the accessibility tree (design §4.4.1, "The shape of AX4"): the character
    // of the first access text whose key acts on it, whether or not it can take the key now; '\0' for none. The key of a text acts on
    // its nearest ancestor that is a host (or the node the host gives it to, as a label gives it to its field), or that takes the
    // focus; a menu bar's item is a host, which takes the focus only while its bar is selected. So the texts of a node are in its own
    // subtree, or in the subtree of a host that gives it the key, and the search stops at each node under it that takes the keys of
    // its own texts: a node is searched in the nodes of its part, not in every text of the window.
    private static char AccessKeyOf(UiTree tree, AccessKeyRegistry registry, NodeHandle node)
    {
        if (registry.Texts.Count == 0)
        {
            return '\0';
        }

        // The hosts that give the node their key, the first made first: of two labels for one field, the first one's key.
        if (registry.Targets.TryGetValue(node, out List<NodeHandle>? givers))
        {
            foreach (NodeHandle giver in givers)
            {
                if (tree.Nodes.IsAlive(giver) && KeyUnder(tree, registry, giver) is var given and not '\0')
                {
                    return given;
                }
            }
        }

        bool own = registry.Hosts.TryGetValue(node, out AccessKeyHost? host)
            ? host.NodeOf(node) == node
            : tree.Nodes.GetRef(node).Input is { Focusable: true };
        return own ? KeyUnder(tree, registry, node) : '\0';
    }

    // The key of the first access text under a node, in the order of the tree, leaving out the subtrees of the nodes under it that
    // take the keys of their own texts: a host, or a node that takes the focus.
    private static char KeyUnder(UiTree tree, AccessKeyRegistry registry, NodeHandle top)
    {
        NodeHandle at = top;
        while (!at.IsNone)
        {
            if (at != top && (registry.Hosts.ContainsKey(at) || tree.Nodes.GetRef(at).Input is { Focusable: true }))
            {
                at = NextAfter(tree, at, top);
                continue;
            }

            if (registry.Texts.TryGetValue(at, out char key))
            {
                return key;
            }

            at = NextInSubtree(tree, at, top);
        }

        return '\0';
    }

    // The window's access key (design §13.1, "The window's access keys"): the access texts of the key, in the window's tree and its
    // open popups in the order of the tree, each with the target its nearest host or focusable ancestor gives. Each target needs a
    // node that can take the focus, which a node outside the top modal scope cannot (FocusManager.CanFocus), so a modal dialog keeps
    // the keys inside it. One target is invoked; several take the focus in turn, round the end, and none is invoked.
    private static bool WindowKey(WindowInput input, char letter, TimeSpan timestamp)
    {
        UiTree tree = input.Tree;
        UiWindow window = input.Window;
        if (!AccessKeys.TryGetValue(tree, out AccessKeyRegistry? registry) || registry.Texts.Count == 0 || InMenu(window))
        {
            return false;
        }

        char key = char.ToUpperInvariant(letter);
        var targets = new List<AccessKeyTarget>();
        Collect(tree, registry, window.Root, key, targets);
        IReadOnlyList<PopupHandle> open = window.Popups.Opened;
        for (int i = 0; i < open.Count; i++)
        {
            if (!open[i].Closing)
            {
                Collect(tree, registry, open[i].Root, key, targets);
            }
        }

        if (targets.Count == 0)
        {
            return false;
        }

        if (targets.Count == 1)
        {
            targets[0].Invoke(input, timestamp);
            return true;
        }

        // The focus goes round the targets that can take it: a menu bar's item takes none while the bar is not selected.
        _ = targets.RemoveAll(t => !window.Focus.CanFocus(t.FocusNode));
        if (targets.Count == 0)
        {
            return true;
        }

        int focused = targets.FindIndex(t => t.FocusNode == window.Focus.Focused);
        _ = window.Focus.Focus(targets[(focused + 1) % targets.Count].FocusNode);
        return true;
    }

    // Whether the focus is in an open menu or a menu bar is selected: a letter their items did not take is not the window's access
    // key (design §13.1, "The window's access keys"; Win32's WM_MENUCHAR, whose default discards the character).
    private static bool InMenu(UiWindow window) =>
        (window.Popups.PopupContaining(window.Focus.Focused) is { } popup && IsMenu(popup))
        || (BarsOf.TryGetValue(window, out MenuBars? bars) && bars.All.Exists(static bar => bar.Selected));

    // The targets of the access texts of a key under a root, once each, in the order of the tree.
    private static void Collect(UiTree tree, AccessKeyRegistry registry, NodeHandle root, char key, List<AccessKeyTarget> targets)
    {
        for (NodeHandle node = root; !node.IsNone; node = NextInSubtree(tree, node, root))
        {
            if (
                registry.Texts.TryGetValue(node, out char text)
                && char.ToUpperInvariant(text) == key
                && TargetOf(tree, registry, node) is { } target
                && !targets.Exists(t => t.Node == target.Node)
            )
            {
                targets.Add(target);
            }
        }
    }

    // The target of an access text: its nearest ancestor that is a host (a button, a label) or takes the focus; none when that one
    // cannot take the key now (disabled, hidden), or there is none.
    private static AccessKeyTarget? TargetOf(UiTree tree, AccessKeyRegistry registry, NodeHandle text)
    {
        for (NodeHandle at = text; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            if (registry.Hosts.TryGetValue(at, out AccessKeyHost? host))
            {
                return host.TargetOf(tree, at);
            }

            if (tree.WindowOfPart(at).Focus.CanFocus(at))
            {
                return new AccessKeyTarget(at, at, null);
            }
        }

        return null;
    }

    // A letter typed in an open menu (Avalonia's MenuItemAccessKeyHandler.cs lines 22 to 34, DefaultMenuInteractionHandler.cs lines 86
    // to 90): the enabled items of the panel whose key it is; one is chosen, or opens its submenu; several pass the focus round them.
    private static bool ChooseByKey(UiTree tree, NodeHandle panel, char letter)
    {
        if (!AccessKeys.TryGetValue(tree, out AccessKeyRegistry? registry) || registry.Items.Count == 0)
        {
            return false;
        }

        char key = char.ToUpperInvariant(letter);
        NodeHandle focused = tree.WindowOfPart(panel).Focus.Focused;
        int count = 0;
        NodeHandle first = default;
        NodeHandle afterFocused = default;
        bool passed = false;
        Action? only = null;
        for (NodeHandle node = panel; !node.IsNone; node = NextInSubtree(tree, node, panel))
        {
            if (node == focused)
            {
                passed = true;
            }

            if (
                !registry.Items.TryGetValue(node, out Action? item)
                || !tree.WindowOfPart(panel).Focus.CanFocus(node)
                || KeyOf(tree, registry, node) != key
            )
            {
                continue;
            }

            count++;
            only = item;
            if (first.IsNone)
            {
                first = node;
            }

            if (passed && node != focused && afterFocused.IsNone)
            {
                afterFocused = node;
            }
        }

        if (count == 0)
        {
            return false;
        }

        if (count == 1)
        {
            only!();
        }
        else
        {
            _ = tree.WindowOfPart(panel).Focus.Focus(afterFocused.IsNone ? first : afterFocused);
        }

        return true;
    }

    // The key of the first access text in an item's content, upper case; '\0' with none.
    private static char KeyOf(UiTree tree, AccessKeyRegistry registry, NodeHandle item)
    {
        for (NodeHandle node = item; !node.IsNone; node = NextInSubtree(tree, node, item))
        {
            if (registry.Texts.TryGetValue(node, out char key))
            {
                return char.ToUpperInvariant(key);
            }
        }

        return '\0';
    }

    // The node after a node in the order of the tree, inside a subtree; none past its end.
    private static NodeHandle NextInSubtree(UiTree tree, NodeHandle node, NodeHandle top)
    {
        ref UiNode n = ref tree.Nodes.GetRef(node);
        return n.FirstChild.IsNone ? NextAfter(tree, node, top) : n.FirstChild;
    }

    // The next node under top after a node's subtree, in the order of the tree; none after the last.
    private static NodeHandle NextAfter(UiTree tree, NodeHandle node, NodeHandle top)
    {
        while (node != top)
        {
            ref UiNode at = ref tree.Nodes.GetRef(node);
            if (!at.NextSibling.IsNone)
            {
                return at.NextSibling;
            }

            node = at.Parent;
        }

        return default;
    }

    private sealed class AccessKeyRegistry
    {
        public Dictionary<NodeHandle, char> Texts { get; } = [];

        public Dictionary<NodeHandle, Action> Items { get; } = [];

        public Dictionary<NodeHandle, AccessKeyHost> Hosts { get; } = [];

        // The nodes a host gives its key to, other than its own (a label's field, a split button), each with its hosts in the order
        // they were made: two labels may name one field.
        public Dictionary<NodeHandle, List<NodeHandle>> Targets { get; } = [];
    }

    // The menu bars of a window, in the order they were made.
    private sealed class MenuBars
    {
        public List<MenuBarState> All { get; } = [];
    }

    // What a host does with an access key: its target, if it takes the key now.
    private abstract class AccessKeyHost
    {
        public abstract AccessKeyTarget? TargetOf(UiTree tree, NodeHandle node);

        // The node the key acts on, for its node of the accessibility tree: the host's own, unless it gives the key to another.
        public virtual NodeHandle NodeOf(NodeHandle node) => node;
    }

    // A button clicks, as its Enter does (design §7, "The button's keys").
    private sealed class ButtonHost : AccessKeyHost
    {
        public static ButtonHost Instance { get; } = new();

        public override AccessKeyTarget? TargetOf(UiTree tree, NodeHandle node) =>
            tree.WindowOfPart(node).Focus.CanFocus(node) ? new AccessKeyTarget(node, node, static (input, n, t) => input.ClickFromKey(n, t)) : null;
    }

    // A label focuses its target (Avalonia's Label.cs lines 44 to 47 and 74 to 80), while the label shows and the target can take the
    // focus.
    private sealed class LabelHost(NodeHandle target) : AccessKeyHost
    {
        public override AccessKeyTarget? TargetOf(UiTree tree, NodeHandle node) =>
            Shows(tree, node) && tree.WindowOfPart(node).Focus.CanFocus(target) ? new AccessKeyTarget(node, target, null) : null;

        public override NodeHandle NodeOf(NodeHandle node) => target;
    }

    // A target of an access key: the node it belongs to, the node it focuses, and what invoking it does besides; a target with no
    // action takes the focus.
    private sealed record AccessKeyTarget(NodeHandle Node, NodeHandle FocusNode, Action<WindowInput, NodeHandle, TimeSpan>? Action)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "AccessKeyTarget";
            }

            var text = RecordText.Begin("AccessKeyTarget");
            return RecordText.End(text, PrintMembers(text));
        }

        public void Invoke(WindowInput input, TimeSpan timestamp)
        {
            if (Action is { } action)
            {
                action(input, Node, timestamp);
                return;
            }

            _ = input.Window.Focus.Focus(FocusNode);
        }
    }

    // One access text: the text it draws, and where its key is in it.
    private sealed class AccessTextState
    {
        private readonly UiWindow _window;
        private readonly IReadOnlySignal<string>? _source;
        private string? _text;
        private string _shown = string.Empty;
        private int _at = -1;

        public AccessTextState(UiWindow window, string text)
        {
            _window = window;
            Read(text);
        }

        public AccessTextState(UiWindow window, IReadOnlySignal<string> source)
        {
            _window = window;
            _source = source;
        }

        public char? Key => _at >= 0 ? _shown[_at] : null;

        // The key of the text the source reads now.
        public char? KeyNow()
        {
            Read(_source!.Get());
            return Key;
        }

        // The text, the key underlined while the window shows the access keys; the cues' signal makes it written again, and so
        // does the source's.
        public void Write(ref NodeTextWriter text)
        {
            if (_source is not null)
            {
                Read(_source.Get());
            }

            if (_at < 0 || !_window.AccessKeyCues.Get())
            {
                text.Write(_shown);
                return;
            }

            text.Write(_shown.AsSpan(0, _at));
            using (text.Style(Underlined))
            {
                text.Write(_shown.AsSpan(_at, 1));
            }

            text.Write(_shown.AsSpan(_at + 1));
        }

        private void Read(string text)
        {
            if (!ReferenceEquals(text, _text))
            {
                _text = text;
                _shown = AccessKeyMark.Read(text, out _at);
            }
        }
    }
}
