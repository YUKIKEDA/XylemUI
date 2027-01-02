using System.Collections;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The segmented button (design §13.1, "The button group").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a segmented button (design §13.1, "The button group", Flutter's <c>SegmentedButton</c>): a row of segments, one for
    /// each value of <paramref name="segments"/>, whose chosen values are <paramref name="selected"/>. A chosen segment has the
    /// checked pseudo-state. A press on a segment, the up of Space on it, and its access text's key choose it; where one segment
    /// is chosen at a time, that segment replaces the ones chosen (one, or several the app wrote), and where several can be, it
    /// turns the segment's choice. A press that would leave no segment chosen does nothing unless <see
    /// cref="SegmentedButtonOptions{T}.AllowEmpty"/> is set. Tab stops once in the row: where one is chosen at a time, at the
    /// chosen segment; where several can be, at the one focused last; else at the first enabled segment. The arrows move the focus
    /// to the segment before (left, up) or after (right, down), past the disabled ones and round the ends; where one is chosen at
    /// a time, they also choose it. Enter goes on to the ancestors. Assistive technology reads a radio group of radio buttons
    /// where one is chosen at a time and none is never chosen; else a toolbar of buttons that can be checked. It has no look.
    /// </summary>
    /// <typeparam name="T">The type of a segment's value.</typeparam>
    /// <param name="selected">The values chosen, written both ways; the part writes a new set each time it changes them.</param>
    /// <param name="segments">The values of the segments, in their order.</param>
    /// <param name="segment">Makes the content of a segment from its value: a node of the current tree with no parent.</param>
    /// <param name="options">How many segments are chosen, and which can be; one at a time, never none, all enabled when
    /// <see langword="null"/>.</param>
    /// <returns>The segmented button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">There is no segment, two segments have the same value, or a content is no node, is of
    /// another window, or has a parent.</exception>
    public static Element SegmentedButton<T>(
        Signal<IReadOnlySet<T>> selected,
        IReadOnlyList<T> segments,
        Func<T, Element> segment,
        SegmentedButtonOptions<T>? options = null
    ) => SegmentedButton(selected, segments, segment, options, part: null);

    /// <summary>
    /// Makes a segmented button and gives each segment's node to <paramref name="part"/> once it is made, with its index: the theme
    /// lays its look on the nodes that take the segments' states (design §13.1, "The button group"; question 4 of row B1's fifth
    /// PR).
    /// </summary>
    /// <typeparam name="T">The type of a segment's value.</typeparam>
    /// <param name="selected">The values chosen.</param>
    /// <param name="segments">The segments' values, in order.</param>
    /// <param name="segment">Makes a segment's content from its value.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="part">Takes each segment's node and its index; <see langword="null"/> for none.</param>
    /// <returns>The segmented button.</returns>
    internal static Element SegmentedButton<T>(
        Signal<IReadOnlySet<T>> selected,
        IReadOnlyList<T> segments,
        Func<T, Element> segment,
        SegmentedButtonOptions<T>? options,
        Action<Element, int>? part
    )
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(segment);
        RequireScope(nameof(SegmentedButton));
        if (segments.Count == 0)
        {
            throw new ArgumentException("A segmented button has at least one segment.", nameof(segments));
        }

        var seen = new HashSet<T>(segments.Count);
        for (int i = 0; i < segments.Count; i++)
        {
            if (!seen.Add(segments[i]))
            {
                throw new ArgumentException("The segments of a segmented button have distinct values.", nameof(segments));
            }
        }

        return new SegmentedButtonState<T>(selected, segments, options ?? new SegmentedButtonOptions<T>()).Build(segment, part);
    }

    // One segmented button: its segments, which of them Tab stops at, and its arrows.
    private sealed class SegmentedButtonState<T>
    {
        private readonly Signal<IReadOnlySet<T>> _selected;
        private readonly IReadOnlyList<T> _values;
        private readonly SegmentedButtonOptions<T> _options;
        private readonly NodeHandle[] _items;

        // Where one segment is chosen at a time, the set of each segment, made once, so that an arrow that chooses allocates nothing.
        private readonly OneValueSet<T>[] _singles;

        // The segment focused last, where several can be chosen: Tab stops there (APG's toolbar).
        private readonly Signal<int> _lastFocused = Signal.Create(-1);
        private UiTree _tree = null!;

        public SegmentedButtonState(Signal<IReadOnlySet<T>> selected, IReadOnlyList<T> values, SegmentedButtonOptions<T> options)
        {
            (_selected, _values, _options) = (selected, values, options);
            _items = new NodeHandle[values.Count];
            _singles = [];
            if (!options.MultiSelect)
            {
                _singles = new OneValueSet<T>[values.Count];
                for (int i = 0; i < _singles.Length; i++)
                {
                    _singles[i] = new OneValueSet<T>(values[i]);
                }
            }
        }

        // A radio group where one is chosen at a time and none is never chosen (design §13.1, question 26); else a toolbar.
        private bool IsRadioGroup => !_options.MultiSelect && !_options.AllowEmpty;

        public Element Build(Func<T, Element> segment, Action<Element, int>? part)
        {
            var items = new Element[_values.Count];
            for (int i = 0; i < items.Length; i++)
            {
                T value = _values[i];
                int index = i;
                Element item = Box(segment(value)).Focusable();
                _tree = item.Tree!;
                if (_options.Enabled is { } enabled)
                {
                    _ = item.Disabled(Computed.Create(() => !enabled(value)));
                }

                NodeHandle node = item.Node;
                _items[i] = node;
                _ = item.OnClick(() => Choose(index));
                if (_options.MultiSelect)
                {
                    _ = item.On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) =>
                    {
                        if (e.TargetNode == node)
                        {
                            _lastFocused.Set(index);
                        }
                    });
                }

                // An access text in the content chooses the segment and focuses it, as a press does (design §13.1, "Access keys").
                RegisterHost(_tree, node, ButtonHost.Instance);
                items[i] = WithButtonKeys(item, acceptsEnter: false);
                part?.Invoke(items[i], index);
            }

            Element row = Row(items);
            _tree.SetPartAccessibility(row.Node, IsRadioGroup ? Roles.RadioGroup(SemanticsOrientation.Horizontal) : Roles.HorizontalToolbar);
            _ = Effect.Create(Show);

            // The toggle buttons of a toolbar are no set.
            if (IsRadioGroup)
            {
                TrackPlaces(_tree, row.Node);
            }

            return row.PartKeyContext(PrimitiveKeyBindings.SegmentedButtonContext).OnActionsOf<SegmentedButtonAction>(Act);
        }

        // A press, Space, and the access key: the segment takes the focus, and its choice changes.
        private void Choose(int index)
        {
            NodeHandle node = _items[index];
            if (_tree.WindowOfPart(node).Focus.Focused != node && _tree.WindowOfPart(node).Focus.CanFocus(node))
            {
                _ = _tree.WindowOfPart(node).Focus.Focus(node);
            }

            IReadOnlySet<T> chosen = _selected.Peek();
            bool on = chosen.Contains(_values[index]);
            if (!_options.MultiSelect)
            {
                // A set of several values that the app wrote becomes the one pressed, as a press on another segment would make it.
                if (!on || chosen.Count > 1)
                {
                    _selected.Set(_singles[index]);
                }
                else if (_options.AllowEmpty)
                {
                    _selected.Set(OneValueSet<T>.Empty);
                }

                return;
            }

            if (on && chosen.Count == 1 && !_options.AllowEmpty)
            {
                return;
            }

            var next = new HashSet<T>(chosen);
            _ = on ? next.Remove(_values[index]) : next.Add(_values[index]);
            _selected.Set(next);
        }

        // Each segment's checked state and role, and the one segment Tab stops at. It runs again when the nodes that can take the focus
        // change (a segment disabled or enabled by itself or an ancestor). While every segment is disabled, the segments' own flags
        // choose it, so that Tab finds the row as soon as it is enabled.
        private void Show()
        {
            IReadOnlySet<T> chosen = _selected.Get();
            int last = _options.MultiSelect ? _lastFocused.Get() : -1;
            UiTree tree = _tree;
            tree.WindowOfPart(_items[0]).Actions.TrackOrder();
            int first = -1;
            for (int i = 0; i < _items.Length; i++)
            {
                bool on = chosen.Contains(_values[i]);
                tree.SetPseudoState(_items[i], PseudoState.Checked, on);
                tree.SetPartAccessibility(
                    _items[i],
                    IsRadioGroup ? (on ? Roles.CheckedRadioButton : Roles.RadioButton) : (on ? Roles.CheckedToggleButton : Roles.ToggleButton)
                );
                if (on && first < 0)
                {
                    first = i;
                }
            }

            int preferred = _options.MultiSelect ? last : first;
            int stop =
                preferred >= 0 && IsEnabledByMarks(tree, _items[preferred]) && IsShown(tree, _items[preferred])
                    ? preferred
                    : FirstEnabled(byMarks: true);
            if (stop < 0)
            {
                stop = preferred >= 0 && OwnEnabled(preferred) ? preferred : FirstEnabled(byMarks: false);
            }

            for (int i = 0; i < _items.Length; i++)
            {
                tree.SetTabStop(_items[i], i == stop);
            }
        }

        private int FirstEnabled(bool byMarks)
        {
            for (int i = 0; i < _items.Length; i++)
            {
                if (byMarks ? IsEnabledByMarks(_tree, _items[i]) && IsShown(_tree, _items[i]) : OwnEnabled(i))
                {
                    return i;
                }
            }

            return -1;
        }

        // Whether a segment is enabled by its own mark, whatever its ancestors are.
        private bool OwnEnabled(int index) => _tree.Nodes.GetRef(_items[index]).Input is not { Disabled: true };

        // The arrows, from the focused segment of this row; a focus elsewhere in it leaves them to its ancestors.
        private void Act(in ActionEvent<SegmentedButtonAction> e)
        {
            int at = Array.IndexOf(_items, e.TargetNode);
            if (at < 0)
            {
                e.Propagate();
                return;
            }

            int count = _items.Length;
            int by = e.Action.Forward ? 1 : -1;
            for (int step = 1; step < count; step++)
            {
                int next = (((at + (by * step)) % count) + count) % count;
                if (!_tree.WindowOfPart(_items[0]).Focus.CanFocus(_items[next]))
                {
                    continue;
                }

                _ = _tree.WindowOfPart(_items[0]).Focus.Focus(_items[next]);
                if (!_options.MultiSelect)
                {
                    _selected.Set(_singles[next]);
                }

                return;
            }
        }
    }

    // A set of one value or none, which the part writes where one segment is chosen at a time. It compares with the default
    // equality comparer, as a HashSet<T> made with no comparer does. It is not System.Collections.ObjectModel.ReadOnlySet<T>:
    // that wrapper's Contains calls ICollection<T>.Contains through the interface, and with it the NativeAOT build of the E2E scenes
    // kept the Contains and IndexOf of every collection and array of a reference type: 98,816 bytes of the executable
    // (docs/benchmarks/b1-open-buttons.md).
    private sealed class OneValueSet<T> : IReadOnlySet<T>
    {
        private readonly T _value;

        public OneValueSet(T value) => (_value, Count) = (value, 1);

        private OneValueSet() => _value = default!;

        public static OneValueSet<T> Empty { get; } = new();

        public int Count { get; }

        public bool Contains(T item) => Count > 0 && EqualityComparer<T>.Default.Equals(_value, item);

        public IEnumerator<T> GetEnumerator()
        {
            if (Count > 0)
            {
                yield return _value;
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public bool IsSubsetOf(IEnumerable<T> other)
        {
            (bool has, _, _) = Read(other);
            return Count == 0 || has;
        }

        public bool IsProperSubsetOf(IEnumerable<T> other)
        {
            (bool has, bool others, bool any) = Read(other);
            return Count == 0 ? any : has && others;
        }

        public bool IsSupersetOf(IEnumerable<T> other)
        {
            (_, bool others, bool any) = Read(other);
            return Count == 0 ? !any : !others;
        }

        public bool IsProperSupersetOf(IEnumerable<T> other)
        {
            (_, _, bool any) = Read(other);
            return Count > 0 && !any;
        }

        public bool Overlaps(IEnumerable<T> other)
        {
            (bool has, _, _) = Read(other);
            return has;
        }

        public bool SetEquals(IEnumerable<T> other)
        {
            (bool has, bool others, bool any) = Read(other);
            return Count == 0 ? !any : has && !others;
        }

        // Whether the other values hold this set's value, a value other than it, and any value at all.
        private (bool Has, bool Others, bool Any) Read(IEnumerable<T> other)
        {
            ArgumentNullException.ThrowIfNull(other);
            bool has = false;
            bool others = false;
            bool any = false;
            foreach (T item in other)
            {
                any = true;
                if (Contains(item))
                {
                    has = true;
                }
                else
                {
                    others = true;
                }
            }

            return (has, others, any);
        }
    }
}
