using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The stepper (design §13.1, "The container group", "Stepper").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a stepper (design §13.1, "The container group", "Stepper"): a strip of steps, one for each item, with a state each, and
    /// a <see cref="Stack{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{TKey}, Func{IReadOnlySignal{T}, Element}, StackOptions?)"/> that shows the content of the step of <paramref name="selected"/>, the strip before the
    /// content. The strip selects by hand (<see cref="TabSelection.Manual"/>): the arrows along it, Home, and End move the focus
    /// alone, past the steps that cannot be chosen and round the ends, and Enter, Space, and a press select a step. In a stepper whose
    /// steps are taken in order (<see cref="StepperOptions{T}.IsLinear"/>), the user chooses only the selected step, the steps
    /// before it, the step after it, and the steps that are done. The stepper has no buttons that go to the next step or back: the
    /// app places them and writes the key. The selection is kept as a <see cref="TabStrip{T, TKey}"/> keeps it, and each content as
    /// a <see cref="Tabs{T, TKey}"/> keeps it; a content that hides with the focus in it, whatever changed the selection, gives the
    /// focus to the node of the new content that had it last, else to the content's first node that can take it, else to the
    /// selected step. Assistive technology reads a set of tabs, each step as a tab with its place in the set and a step that is done
    /// or in error described so, and each content as the panel of its step. Where the stepper has a height, the content takes what
    /// the strip leaves of it.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the steps apart.</typeparam>
    /// <param name="items">The items, one step and one content for each, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selected">The key of the selected step, written both ways.</param>
    /// <param name="step">Makes the look of a step, once for each step.</param>
    /// <param name="content">Makes the content of a step from its item's signal: a node of the current tree with no parent.</param>
    /// <param name="options">Which way the stepper runs, the steps' states, which steps can be chosen, and whether they are taken in
    /// order; the defaults when <see langword="null"/>.</param>
    /// <param name="stack">The content's settings; the defaults when <see langword="null"/>.</param>
    /// <returns>The stepper's root, which holds the strip and the content.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Stepper<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Signal<TKey> selected,
        Func<StepLook<T>, Element> step,
        Func<IReadOnlySignal<T>, Element> content,
        StepperOptions<T>? options = null,
        StackOptions? stack = null
    )
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(content);
        RequireScope(nameof(Stepper));
        options ??= new StepperOptions<T>();
        Func<T, StepState>? stateOf = options.State;
        var stripOptions = new TabStripOptions<T>
        {
            Orientation = options.Orientation,
            Selection = TabSelection.Manual,
            IsEnabled = options.IsEnabled,
        };
        var strip = new TabStripState<T, TKey>(
            items,
            key,
            selected,
            (look, index, state) => step(new StepLook<T>(look.Item, index, state, look.IsSelected, look.IsEnabled)),
            stripOptions
        )
        {
            IsStepper = true,
            StepStates = stateOf,
            Reach = options.IsLinear
                ? (item, place, current) => place <= current + 1 || (stateOf is not null && stateOf(item) == StepState.Completed)
                : null,
        };
        var links = new TabPanelLinks<TKey>();
        Element bar = strip.Build(links.TabMade);
        UiTree tree = bar.Tree!;
        links.Tree = tree;
        StackState<T, TKey> panels = StackState<T, TKey>.Create(
            items,
            key,
            selected,
            content,
            stack,
            links.PanelMade,
            () => FocusSelected(strip, tree),
            focusFollowsSelection: true,
            select: selected.Set,
            neighborOf: strip.Neighbor
        );
        return StripAndStack(bar, panels.Element, options.Orientation);
    }
}
