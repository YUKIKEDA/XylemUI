using System.Diagnostics.CodeAnalysis;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The radio group and its radios (design §13.1, "The selection group", "RadioGroup").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a radio group of reference values (design §13.1, "RadioGroup"): a box that holds the content, in which each
    /// <see cref="Radio{T}"/> made by <paramref name="content"/> chooses its value. The radio of the value has the checked
    /// pseudo-state; with no such radio, none has, and the signal is kept. Tab stops once in the group: at the chosen radio, or at
    /// the first one that can take the focus when none is chosen. The arrows move the focus to the radio before (left, up) or after
    /// (right, down) in the order of Tab inside the group, past those that cannot take the focus and round the ends, and choose it;
    /// with Control they only move the focus. Space chooses the focused radio at its up. The group has no look and no name: the app
    /// lays the radios out in the content and names the group with <see cref="ElementExtensions.LabelledBy"/>.
    /// </summary>
    /// <typeparam name="T">The type of a radio's value.</typeparam>
    /// <param name="selected">The value chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="content">Makes the content, in which the radios find the group.</param>
    /// <param name="options">What the group tells assistive technology; the defaults when <see langword="null"/>.</param>
    /// <returns>The group.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element RadioGroup<T>(Signal<T?> selected, Func<Element> content, RadioGroupOptions? options = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(RadioGroup));
        return new ReferenceRadioGroup<T>(selected).Build(content, options);
    }

    /// <summary>
    /// Makes a radio group of values of a value type (design §13.1, "RadioGroup"), such as an enum: the group of reference values,
    /// whose signal has no value when none is chosen.
    /// </summary>
    /// <typeparam name="T">The type of a radio's value.</typeparam>
    /// <param name="selected">The value chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="content">Makes the content, in which the radios find the group.</param>
    /// <param name="options">What the group tells assistive technology; the defaults when <see langword="null"/>.</param>
    /// <returns>The group.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element RadioGroup<T>(Signal<T?> selected, Func<Element> content, RadioGroupOptions? options = null)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(RadioGroup));
        return new ValueRadioGroup<T>(selected).Build(content, options);
    }

    /// <summary>
    /// Makes a radio of the nearest radio group of its type of value (design §13.1, "RadioGroup"): a box that holds the content,
    /// takes the focus, and chooses its value at a press anywhere on it, at the up of Space, and at its access text's key, which
    /// focuses it too. A press on the chosen radio keeps it chosen. Enter goes on to its ancestors.
    /// </summary>
    /// <typeparam name="T">The type of the value: that of the group's values, an enum's for a group of enums.</typeparam>
    /// <param name="value">The value it chooses.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="enabled">Whether it can be chosen; a disabled radio takes no focus, and the arrows pass it.</param>
    /// <returns>The radio.</returns>
    /// <exception cref="InvalidOperationException">No radio group of <typeparamref name="T"/> is made around it, no window's root
    /// function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element Radio<T>(T value, Element content, bool enabled = true)
        where T : notnull
    {
        // A value of a value type is not boxed to be checked.
        if (value is null)
        {
            ThrowNullValue();
        }

        RadioGroupState<T> group = RadioGroupKey<T>.Group.Use();
        Element radio = Box(content).Focusable();
        if (!enabled)
        {
            _ = radio.Disabled(true);
        }

        UiTree tree = radio.Tree!;
        NodeHandle node = radio.Node;
        _ = radio.OnClick(() => group.Choose(node));

        // An access text in the content chooses the radio and focuses it (design §13.1, "Access keys").
        RegisterHost(tree, node, ButtonHost.Instance);
        group.Add(tree, node, value, enabled);
        Scope.OnCleanup(() => group.Remove(node));
        return WithButtonKeys(radio, acceptsEnter: false);
    }

    /// <summary>
    /// Returns whether the nearest radio group of <typeparamref name="T"/> has <paramref name="value"/> chosen, read from the group's
    /// signal so that an effect that calls it runs again when the choice changes: the theme draws a radio's mark by it (design §13.1,
    /// "Primitives の見た目の口"), as the checked pseudo-state is the radio's node's alone.
    /// </summary>
    /// <typeparam name="T">The type of the group's values.</typeparam>
    /// <param name="value">The radio's value.</param>
    /// <returns>A function that tells whether the value is chosen now.</returns>
    /// <exception cref="InvalidOperationException">No radio group of <typeparamref name="T"/> is made around the caller.</exception>
    internal static Func<bool> RadioChosen<T>(T value)
        where T : notnull
    {
        RadioGroupState<T> group = RadioGroupKey<T>.Group.Use();
        return () => group.IsChosen(value);
    }

    // Whether a node is enabled now: neither it nor an ancestor is marked disabled. The marks are read, not the disabled state, since
    // the tree tells of the change (a part's effect that tracks the order runs) before it sets the state on the subtree. A radio group,
    // a segmented button, and a swatch picker choose the item Tab stops at with it and IsShown.
    private static bool IsEnabledByMarks(UiTree tree, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            if (tree.Nodes.GetRef(at).Input is { Disabled: true })
            {
                return false;
            }
        }

        return true;
    }

    // Whether neither a node nor an ancestor hides its subtree (UiNode.HidesSubtree). A hidden item takes no focus, so Tab cannot stop
    // at it: a group whose stop is hidden would be passed by Tab. The tree tells of a hide as it tells of a disabled mark (a part's
    // effect that tracks the order runs).
    private static bool IsShown(UiTree tree, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            if (tree.Nodes.GetRef(at).HidesSubtree)
            {
                return false;
            }
        }

        return true;
    }

    [DoesNotReturn]
    private static void ThrowNullValue() => throw new ArgumentNullException("value");

    // The key the radios of a type of value find their nearest group by (design §2.13).
    private static class RadioGroupKey<T>
        where T : notnull
    {
        public static readonly Context<RadioGroupState<T>> Group = new();
    }

    // A radio group of reference values.
    private sealed class ReferenceRadioGroup<T>(Signal<T?> selected) : RadioGroupState<T>
        where T : class
    {
        protected override void Track() => _ = selected.Get();

        protected override bool IsSelected(T value) => EqualityComparer<T>.Default.Equals(value, selected.Peek());

        protected override void Set(T value) => selected.Set(value);
    }

    // A radio group of values of a value type.
    private sealed class ValueRadioGroup<T>(Signal<T?> selected) : RadioGroupState<T>
        where T : struct
    {
        protected override void Track() => _ = selected.Get();

        protected override bool IsSelected(T value) => selected.Peek() is T chosen && EqualityComparer<T>.Default.Equals(value, chosen);

        protected override void Set(T value) => selected.Set(value);
    }

    // One radio group: its radios, which of them Tab stops at, and its arrows.
    private abstract class RadioGroupState<T>
        where T : notnull
    {
        private readonly Dictionary<NodeHandle, (T Value, bool Enabled)> _radios = [];
        private readonly List<NodeHandle> _order = [];

        // Counts the radios added and taken out, so that the effect shows a radio made after the group.
        private readonly Signal<int> _changes = Signal.Create(0);

        private UiTree? _tree;
        private NodeHandle _group;

        public Element Build(Func<Element> content, RadioGroupOptions? options)
        {
            Element group = Box(RadioGroupKey<T>.Group.Provide(this, content));
            (_tree, _group) = (group.Tree!, group.Node);
            _tree.SetPartAccessibility(_group, Roles.RadioGroup(options?.Orientation ?? SemanticsOrientation.None));
            FieldContext.AttachPart(group);
            _ = Effect.Create(Show);
            TrackPlaces(_tree, _group);
            return group.PartKeyContext(PrimitiveKeyBindings.RadioGroupContext).OnActionsOf<RadioGroupAction>(Act);
        }

        public void Add(UiTree tree, NodeHandle node, T value, bool enabled)
        {
            _tree ??= tree;
            _radios[node] = (value, enabled);

            // The role is there when the radio is put in, which counts the group's radios (TrackPlaces).
            tree.SetPartAccessibility(node, Roles.RadioButton);
            _changes.Set(_changes.Peek() + 1);
        }

        public void Remove(NodeHandle node)
        {
            if (_radios.Remove(node))
            {
                _changes.Set(_changes.Peek() + 1);
            }
        }

        // A press, Space, and the access key choose the radio, and focus it for the access key.
        public void Choose(NodeHandle node)
        {
            if (!_radios.TryGetValue(node, out (T Value, bool Enabled) radio))
            {
                return;
            }

            if (_tree!.WindowOfPart(_group).Focus.Focused != node && _tree.WindowOfPart(_group).Focus.CanFocus(node))
            {
                _ = _tree.WindowOfPart(_group).Focus.Focus(node);
            }

            Set(radio.Value);
        }

        // Whether the value is the one chosen, read from the signal.
        public bool IsChosen(T value)
        {
            Track();
            return IsSelected(value);
        }

        // Reads the signal of the chosen value, so that the effect runs again when it changes.
        protected abstract void Track();

        protected abstract bool IsSelected(T value);

        protected abstract void Set(T value);

        // Each radio's checked state, and the one radio Tab stops at: the chosen one, or the first enabled one in the order of Tab. It
        // runs again when the nodes that can take the focus change (a radio disabled or enabled by itself or an ancestor). While every
        // radio is disabled (the group is), the radios' own flags choose it, so that Tab finds the group as soon as it is enabled.
        private void Show()
        {
            Track();
            _ = _changes.Get();
            UiTree tree = _tree!;
            tree.WindowOfPart(_group).Actions.TrackOrder();
            NodeHandle chosen = default;
            foreach (KeyValuePair<NodeHandle, (T Value, bool Enabled)> radio in _radios)
            {
                if (!tree.Nodes.IsAlive(radio.Key))
                {
                    continue;
                }

                bool on = IsSelected(radio.Value.Value);
                tree.SetPseudoState(radio.Key, PseudoState.Checked, on);
                tree.SetPartAccessibility(radio.Key, on ? Roles.CheckedRadioButton : Roles.RadioButton);
                if (on)
                {
                    chosen = radio.Key;
                }
            }

            NodeHandle stop = !chosen.IsNone && IsEnabledByMarks(tree, chosen) && IsShown(tree, chosen) ? chosen : First(tree, byState: true);
            if (stop.IsNone)
            {
                stop = !chosen.IsNone && _radios[chosen].Enabled ? chosen : First(tree, byState: false);
            }

            foreach (NodeHandle node in _radios.Keys)
            {
                if (tree.Nodes.IsAlive(node))
                {
                    tree.SetTabStop(node, node == stop);
                }
            }
        }

        // The first radio in the order of Tab inside the group (the smallest Tab index, the first in the tree of those) that is enabled
        // and shown now, or, by its own flag only, enabled.
        private NodeHandle First(UiTree tree, bool byState)
        {
            NodeHandle first = default;
            int firstIndex = 0;
            if (!tree.Nodes.IsAlive(_group))
            {
                return first;
            }

            for (NodeHandle node = _group; !node.IsNone; node = NextInSubtree(tree, node, _group))
            {
                if (
                    _radios.TryGetValue(node, out (T Value, bool Enabled) radio)
                    && (byState ? IsEnabledByMarks(tree, node) && IsShown(tree, node) : radio.Enabled)
                )
                {
                    int index = tree.Nodes.GetRef(node).Input!.TabIndex;
                    if (first.IsNone || index < firstIndex)
                    {
                        (first, firstIndex) = (node, index);
                    }
                }
            }

            return first;
        }

        // The arrows, from the focused radio of this group; a focus elsewhere in the group leaves them to its ancestors.
        private void Act(in ActionEvent<RadioGroupAction> e)
        {
            UiTree tree = _tree!;
            NodeHandle focused = e.TargetNode;
            if (!_radios.ContainsKey(focused))
            {
                e.Propagate();
                return;
            }

            Order(tree);
            int at = _order.IndexOf(focused);
            if (at < 0)
            {
                e.Propagate();
                return;
            }

            RadioGroupStep step = e.Action.Step;
            int by = step is RadioGroupStep.SelectNext or RadioGroupStep.FocusNext ? 1 : -1;
            NodeHandle next = _order[(at + by + _order.Count) % _order.Count];
            _ = tree.WindowOfPart(_group).Focus.Focus(next);
            if (step is RadioGroupStep.SelectPrevious or RadioGroupStep.SelectNext)
            {
                Set(_radios[next].Value);
            }
        }

        // The radios that can take the focus, in the order of Tab inside the group: by Tab index, and in the tree's order for the same
        // index (an insertion sort keeps that order).
        private void Order(UiTree tree)
        {
            _order.Clear();
            for (NodeHandle node = _group; !node.IsNone; node = NextInSubtree(tree, node, _group))
            {
                if (_radios.ContainsKey(node) && tree.WindowOfPart(_group).Focus.CanFocus(node))
                {
                    _order.Add(node);
                }
            }

            for (int i = 1; i < _order.Count; i++)
            {
                NodeHandle node = _order[i];
                int index = tree.Nodes.GetRef(node).Input!.TabIndex;
                int j = i - 1;
                while (j >= 0 && tree.Nodes.GetRef(_order[j]).Input!.TabIndex > index)
                {
                    _order[j + 1] = _order[j];
                    j--;
                }

                _order[j + 1] = node;
            }
        }
    }
}
