using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The swatch picker (design §13.1, "The selection group", "Pick from swatches").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a swatch picker of reference values (design §13.1, "Pick from swatches"): a row, or a grid of
    /// <see cref="SwatchPickerOptions{T}.Columns"/> columns, of a swatch for each item, which chooses its value at a press, at the up
    /// of Space, and at its access text's key. To assistive technology it is a radio group of radio buttons. The swatch of the value
    /// has the checked pseudo-state; with no such swatch, none has, and the signal is kept. Tab stops once in the picker: at the
    /// chosen swatch, or at the first one that can take the focus when none is chosen. Left and right move the focus to the swatch
    /// before and after, past those that cannot take the focus and round the ends, and choose it; up and down do the same by a column
    /// in a grid; with Control they only move the focus. Enter goes on to its ancestors.
    /// </summary>
    /// <typeparam name="T">The type of a swatch's value.</typeparam>
    /// <param name="selected">The value chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="items">The values, one for each swatch, in the order of the swatches.</param>
    /// <param name="swatch">Makes the element of a swatch: a node of the current tree with no parent.</param>
    /// <param name="options">The columns, which swatches can be chosen, and their names; the defaults when <see langword="null"/>.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">There is no item, two items are the same value, or an element is no node, is of another window,
    /// or has a parent.</exception>
    public static Element SwatchPicker<T>(
        Signal<T?> selected,
        IReadOnlyList<T> items,
        Func<T, Element> swatch,
        SwatchPickerOptions<T>? options = null
    )
        where T : class
    {
        ArgumentNullException.ThrowIfNull(selected);
        CheckSwatches(items, swatch);
        return new ReferenceSwatchPicker<T>(selected, items, options ?? new SwatchPickerOptions<T>()).Build(swatch, part: null);
    }

    /// <summary>
    /// Makes a swatch picker of values of a value type (design §13.1, "Pick from swatches"), such as colors: the picker of reference
    /// values, whose signal has no value when none is chosen.
    /// </summary>
    /// <typeparam name="T">The type of a swatch's value.</typeparam>
    /// <param name="selected">The value chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="items">The values, one for each swatch, in the order of the swatches.</param>
    /// <param name="swatch">Makes the element of a swatch: a node of the current tree with no parent.</param>
    /// <param name="options">The columns, which swatches can be chosen, and their names; the defaults when <see langword="null"/>.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">There is no item, two items are the same value, or an element is no node, is of another window,
    /// or has a parent.</exception>
    public static Element SwatchPicker<T>(
        Signal<T?> selected,
        IReadOnlyList<T> items,
        Func<T, Element> swatch,
        SwatchPickerOptions<T>? options = null
    )
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(selected);
        CheckSwatches(items, swatch);
        return new ValueSwatchPicker<T>(selected, items, options ?? new SwatchPickerOptions<T>()).Build(swatch, part: null);
    }

    /// <summary>
    /// Makes a swatch picker of reference values and gives each swatch's node to <paramref name="part"/> once it is made, with its
    /// index: the theme lays its look on the nodes that take the swatches' states (design §13.1, "テーマ").
    /// </summary>
    /// <typeparam name="T">The type of a swatch's value.</typeparam>
    /// <param name="selected">The value chosen; <see langword="null"/> for none.</param>
    /// <param name="items">The swatches' values, in order.</param>
    /// <param name="swatch">Makes a swatch's content from its value.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="part">Takes each swatch's node and its index.</param>
    /// <returns>The swatch picker.</returns>
    internal static Element SwatchPickerOfReferences<T>(
        Signal<T?> selected,
        IReadOnlyList<T> items,
        Func<T, Element> swatch,
        SwatchPickerOptions<T>? options,
        Action<Element, int> part
    )
        where T : class
    {
        ArgumentNullException.ThrowIfNull(selected);
        CheckSwatches(items, swatch);
        return new ReferenceSwatchPicker<T>(selected, items, options ?? new SwatchPickerOptions<T>()).Build(swatch, part);
    }

    /// <summary>
    /// Makes a swatch picker of values of a value type and gives each swatch's node to <paramref name="part"/>, as
    /// <see cref="SwatchPickerOfReferences{T}"/> does.
    /// </summary>
    /// <typeparam name="T">The type of a swatch's value.</typeparam>
    /// <param name="selected">The value chosen; <see langword="null"/> for none.</param>
    /// <param name="items">The swatches' values, in order.</param>
    /// <param name="swatch">Makes a swatch's content from its value.</param>
    /// <param name="options">The settings; <see langword="null"/> for the defaults.</param>
    /// <param name="part">Takes each swatch's node and its index.</param>
    /// <returns>The swatch picker.</returns>
    internal static Element SwatchPickerOfValues<T>(
        Signal<T?> selected,
        IReadOnlyList<T> items,
        Func<T, Element> swatch,
        SwatchPickerOptions<T>? options,
        Action<Element, int> part
    )
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(selected);
        CheckSwatches(items, swatch);
        return new ValueSwatchPicker<T>(selected, items, options ?? new SwatchPickerOptions<T>()).Build(swatch, part);
    }

    // The checks of a swatch picker's items: at least one, none null, and no two the same (design §13.1, "The shape of the API").
    private static void CheckSwatches<T>(IReadOnlyList<T> items, Func<T, Element> swatch)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(swatch);
        RequireScope(nameof(SwatchPicker));
        if (items.Count == 0)
        {
            throw new ArgumentException("A swatch picker has at least one item.", nameof(items));
        }

        var seen = new HashSet<T>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] is null)
            {
                throw new ArgumentException("The items of a swatch picker are not null.", nameof(items));
            }

            if (!seen.Add(items[i]))
            {
                throw new ArgumentException("The items of a swatch picker are distinct values.", nameof(items));
            }
        }
    }

    // A swatch picker of reference values.
    private sealed class ReferenceSwatchPicker<T>(Signal<T?> selected, IReadOnlyList<T> items, SwatchPickerOptions<T> options)
        : SwatchPickerState<T>(items, options)
        where T : class
    {
        protected override int Chosen()
        {
            T? value = selected.Get();
            return value is null ? -1 : IndexOf(value);
        }

        protected override void Set(T value) => selected.Set(value);
    }

    // A swatch picker of values of a value type.
    private sealed class ValueSwatchPicker<T>(Signal<T?> selected, IReadOnlyList<T> items, SwatchPickerOptions<T> options)
        : SwatchPickerState<T>(items, options)
        where T : struct
    {
        protected override int Chosen() => selected.Get() is T value ? IndexOf(value) : -1;

        protected override void Set(T value) => selected.Set(value);
    }

    // One swatch picker: its swatches, which of them Tab stops at, and its arrows.
    private abstract class SwatchPickerState<T>(IReadOnlyList<T> items, SwatchPickerOptions<T> options)
        where T : notnull
    {
        private readonly NodeHandle[] _swatches = new NodeHandle[items.Count];

        // Each swatch's information as a radio button not chosen and chosen, with its name, made once, so that an arrow that chooses
        // allocates nothing.
        private readonly AccessibilityInfo[] _roles = new AccessibilityInfo[items.Count * 2];
        private UiTree _tree = null!;

        public Element Build(Func<T, Element> swatch, Action<Element, int>? part)
        {
            var elements = new Element[items.Count];
            for (int i = 0; i < elements.Length; i++)
            {
                T value = items[i];
                int index = i;
                Element item = Box(swatch(value)).Focusable();
                _tree = item.Tree!;
                if (options.Enabled is { } enabled)
                {
                    _ = item.Disabled(Computed.Create(() => !enabled(value)));
                }

                _swatches[i] = item.Node;
                string? name = options.NameOf?.Invoke(value);
                (_roles[i * 2], _roles[(i * 2) + 1]) = name is not null
                    ? (Roles.RadioButton with { Name = name }, Roles.CheckedRadioButton with { Name = name })
                    : (Roles.RadioButton, Roles.CheckedRadioButton);
                _ = item.OnClick(() => Choose(index));
                part?.Invoke(item, index);

                // An access text in the content chooses the swatch and focuses it, as a press does (design §13.1, "Access keys").
                RegisterHost(_tree, item.Node, ButtonHost.Instance);
                elements[i] = WithButtonKeys(item, acceptsEnter: false);
            }

            int columns = options.Columns;
            Element picker = columns > 0 ? Grid([Track.Repeat(columns, Track.Auto)], [], elements) : Row(elements);
            _tree.SetPartAccessibility(picker.Node, Roles.RadioGroup(SemanticsOrientation.None));
            _ = Effect.Create(Show);
            TrackPlaces(_tree, picker.Node);
            return picker
                .PartKeyContext(PrimitiveKeyBindings.SwatchPickerContext)
                .OnActionsOf<RadioGroupAction>(Act)
                .OnActionsOf<SwatchPickerAction>(Act);
        }

        // The place of the value chosen, read from the signal so that the effect runs again when it changes; -1 for none.
        protected abstract int Chosen();

        protected abstract void Set(T value);

        protected int IndexOf(T value)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (EqualityComparer<T>.Default.Equals(items[i], value))
                {
                    return i;
                }
            }

            return -1;
        }

        // A press, Space, and the access key: the swatch takes the focus and is chosen.
        private void Choose(int index)
        {
            NodeHandle node = _swatches[index];
            if (_tree.WindowOfPart(node).Focus.Focused != node && _tree.WindowOfPart(node).Focus.CanFocus(node))
            {
                _ = _tree.WindowOfPart(node).Focus.Focus(node);
            }

            Set(items[index]);
        }

        // Each swatch's checked state and role, and the one swatch Tab stops at. It runs again when the nodes that can take the focus
        // change. While every swatch is disabled, the swatches' own flags choose it, so that Tab finds the picker as soon as it is
        // enabled. A swatch's name is the app's NameOf, read once, else the text of its element (design §13.1, "Pick from swatches").
        private void Show()
        {
            int chosen = Chosen();
            UiTree tree = _tree;
            tree.WindowOfPart(_swatches[0]).Actions.TrackOrder();
            for (int i = 0; i < _swatches.Length; i++)
            {
                bool on = i == chosen;
                tree.SetPseudoState(_swatches[i], PseudoState.Checked, on);
                tree.SetPartAccessibility(_swatches[i], _roles[(i * 2) + (on ? 1 : 0)]);
            }

            int stop =
                chosen >= 0 && IsEnabledByMarks(tree, _swatches[chosen]) && IsShown(tree, _swatches[chosen]) ? chosen : FirstEnabled(byMarks: true);
            if (stop < 0)
            {
                stop = chosen >= 0 && OwnEnabled(chosen) ? chosen : FirstEnabled(byMarks: false);
            }

            for (int i = 0; i < _swatches.Length; i++)
            {
                tree.SetTabStop(_swatches[i], i == stop);
            }
        }

        private int FirstEnabled(bool byMarks)
        {
            for (int i = 0; i < _swatches.Length; i++)
            {
                if (byMarks ? IsEnabledByMarks(_tree, _swatches[i]) && IsShown(_tree, _swatches[i]) : OwnEnabled(i))
                {
                    return i;
                }
            }

            return -1;
        }

        // Whether a swatch is enabled by its own mark, whatever its ancestors are.
        private bool OwnEnabled(int index) => _tree.Nodes.GetRef(_swatches[index]).Input is not { Disabled: true };

        // Left and right: the swatch before or after, round the ends.
        private void Act(in ActionEvent<RadioGroupAction> e)
        {
            int at = Array.IndexOf(_swatches, e.TargetNode);
            if (at < 0)
            {
                e.Propagate();
                return;
            }

            RadioGroupStep step = e.Action.Step;
            int by = step is RadioGroupStep.SelectNext or RadioGroupStep.FocusNext ? 1 : -1;
            Go(at, by, 0, step is RadioGroupStep.SelectPrevious or RadioGroupStep.SelectNext);
        }

        // Up and down: by a column in a grid, as left and right in one row.
        private void Act(in ActionEvent<SwatchPickerAction> e)
        {
            int at = Array.IndexOf(_swatches, e.TargetNode);
            if (at < 0)
            {
                e.Propagate();
                return;
            }

            SwatchPickerStep step = e.Action.Step;
            int by = step is SwatchPickerStep.SelectDown or SwatchPickerStep.FocusDown ? 1 : -1;
            bool choose = step is SwatchPickerStep.SelectUp or SwatchPickerStep.SelectDown;
            Go(at, options.Columns > 0 ? 0 : by, options.Columns > 0 ? by : 0, choose);
        }

        // Moves the focus from a swatch to the next one that can take it, along the order or down the columns, and chooses it.
        private void Go(int at, int along, int down, bool choose)
        {
            int next = at;
            for (int tries = 1; tries < _swatches.Length; tries++)
            {
                next = down == 0 ? (((next + along) % _swatches.Length) + _swatches.Length) % _swatches.Length : Vertical(next, down);
                if (next == at)
                {
                    return;
                }

                if (_tree.WindowOfPart(_swatches[0]).Focus.CanFocus(_swatches[next]))
                {
                    _ = _tree.WindowOfPart(_swatches[0]).Focus.Focus(_swatches[next]);
                    if (choose)
                    {
                        Set(items[next]);
                    }

                    return;
                }
            }
        }

        // The swatch above or below in the grid (design §13.1, "Pick from swatches", PR #1047's question 10): down from a column with
        // no swatch below goes to the last swatch; down from the last row goes round to the first row of the column, and up from the
        // first row to the last row that has a swatch in the column.
        private int Vertical(int at, int down)
        {
            int columns = options.Columns;
            int count = _swatches.Length;
            int lastRow = (count - 1) / columns;
            int row = at / columns;
            int column = at % columns;
            if (down > 0)
            {
                return row == lastRow ? column : Math.Min(at + columns, count - 1);
            }

            if (row > 0)
            {
                return at - columns;
            }

            int bottom = (lastRow * columns) + column;
            return bottom < count ? bottom : bottom - columns;
        }
    }
}
