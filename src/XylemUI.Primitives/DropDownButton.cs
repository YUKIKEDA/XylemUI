using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The drop-down button, the split button, and the toggle split button (design §13.1, "The button group", "DropDownButton and
/// SplitButton").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a drop-down button (design §13.1, "DropDownButton and SplitButton"): a button that opens a popup below it while
    /// <paramref name="isOpen"/> is true. A press, Enter, Space, and its access text's key open the popup, and close it when it is
    /// open; the keys also focus the popup's first node that takes the focus, and a press leaves the focus on the button. Down opens
    /// it with its first node focused, and Up with its last. A press on the button while the popup is open only closes it: the popup
    /// takes a press outside it (<see cref="PopupOptions.ConsumeOutsidePress"/> is always on). Assistive technology reads a button
    /// that opens and closes, described as "Show menu" in the window's language unless the app gives a description. It has no
    /// look.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="isOpen">Whether the popup is open, written both ways.</param>
    /// <param name="popup">What the popup shows: a node of the same window with no parent, made each time it opens.</param>
    /// <param name="options">Where the popup goes and how it moves; below the button, at once, when <see langword="null"/>.</param>
    /// <returns>The drop-down button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    public static Element DropDownButton(Element content, Signal<bool> isOpen, Func<Element> popup, PopupOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        RequireScope(nameof(DropDownButton));
        Element button = Box(content).Focusable();
        UiTree tree = button.Tree!;
        NodeHandle node = button.Node;
        var state = new PopupButtonState(tree, node, isOpen, popup, options);
        DescribeOpener(button, isChecked: null);

        // An access text in the content opens the popup as Enter does (design §13.1, "Access keys").
        RegisterHost(tree, node, ButtonHost.Instance);
        button = button
            .On(PointerEventKind.Click, EventPhase.Bubble, state.Click)
            .PartKeyContext(PrimitiveKeyBindings.DropDownButtonContext)
            .OnAction<DropDownButtonActions.Open>(state.OpenFromArrow);
        return WithButtonKeys(button, acceptsEnter: true);
    }

    /// <summary>
    /// Makes a drop-down button whose content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="isOpen">Whether the popup is open, written both ways.</param>
    /// <param name="popup">What the popup shows.</param>
    /// <param name="options">Where the popup goes and how it moves; below the button, at once, when <see langword="null"/>.</param>
    /// <returns>The drop-down button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element DropDownButton(string label, Signal<bool> isOpen, Func<Element> popup, PopupOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        return DropDownButton(Elements.Text(label), isOpen, popup, options);
    }

    /// <summary>
    /// Makes a split button (design §13.1, "DropDownButton and SplitButton"): a row of two parts, the primary part, which holds the
    /// content and runs <paramref name="onClick"/>, and the part that opens a popup below the button while
    /// <paramref name="isOpen"/> is true. Tab stops at the button once. Enter, Space, and its access text's key run the primary part;
    /// F4, Alt+Down, and Down open the popup with its first node that takes the focus focused. A press on the primary part runs it,
    /// and a press on the other part opens the popup, or closes it when it is open; a press leaves the focus on the button. While the
    /// popup is open, a press outside it only closes it (<see cref="PopupOptions.ConsumeOutsidePress"/> is always on). Assistive
    /// technology reads a button that opens and closes, named by the primary part, which is a button inside it, and described as
    /// "Show menu" in the window's language unless the app gives a description; the other part is left out of the accessibility
    /// tree. It has no look.
    /// </summary>
    /// <param name="content">The primary part's content: a node of the current tree with no parent.</param>
    /// <param name="onClick">What the primary part runs, in the scope current now.</param>
    /// <param name="isOpen">Whether the popup is open, written both ways.</param>
    /// <param name="popup">What the popup shows: a node of the same window with no parent, made each time it opens.</param>
    /// <param name="options">Where the popup goes and how it moves; below the button, at once, when <see langword="null"/>.</param>
    /// <param name="arrow">The content of the part that opens the popup, usually an arrow a theme draws; an empty box when
    /// <see langword="null"/>.</param>
    /// <returns>The split button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">A content is no node, is of another window, or has a parent.</exception>
    public static Element SplitButton(
        Element content,
        Action onClick,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options = null,
        Element? arrow = null
    ) => SplitButton(content, onClick, isOpen, popup, options, arrow, parts: null);

    /// <summary>
    /// Makes a split button and gives its primary part and the part that opens to <paramref name="parts"/> once they are made: the
    /// theme lays its look on the nodes that take the parts' states (design §13.1, "The button group"; question 4 of row B1's fifth
    /// PR).
    /// </summary>
    /// <param name="content">The content of the primary part.</param>
    /// <param name="onClick">What the primary part runs.</param>
    /// <param name="isOpen">Whether the popup is open.</param>
    /// <param name="popup">Makes the popup's content.</param>
    /// <param name="options">The popup's settings.</param>
    /// <param name="arrow">The content of the part that opens.</param>
    /// <param name="parts">Takes the primary part and the part that opens; <see langword="null"/> for none.</param>
    /// <returns>The split button.</returns>
    internal static Element SplitButton(
        Element content,
        Action onClick,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options,
        Element? arrow,
        Action<Element, Element>? parts
    )
    {
        ArgumentNullException.ThrowIfNull(onClick);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        RequireScope(nameof(SplitButton));

        // The part that opens is made first, so that an arrow that is no node, or has a parent, throws before the primary part is.
        Element opener = Opener(arrow);
        Element primary = Box(content).OnClick(onClick);
        primary.Tree!.SetPartAccessibility(primary.Node, Roles.Button);
        Element split = MakeSplit(primary, opener, isOpen, popup, options, isChecked: null);
        parts?.Invoke(primary, opener);
        return split;
    }

    /// <summary>
    /// Makes a split button whose primary part's content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="onClick">What the primary part runs.</param>
    /// <param name="isOpen">Whether the popup is open, written both ways.</param>
    /// <param name="popup">What the popup shows.</param>
    /// <param name="options">Where the popup goes and how it moves; below the button, at once, when <see langword="null"/>.</param>
    /// <param name="arrow">The content of the part that opens the popup; an empty box when <see langword="null"/>.</param>
    /// <returns>The split button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element SplitButton(
        string label,
        Action onClick,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options = null,
        Element? arrow = null
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onClick);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        return SplitButton(Elements.Text(label), onClick, isOpen, popup, options, arrow);
    }

    /// <summary>
    /// Makes a toggle split button (design §13.1, "DropDownButton and SplitButton"): a
    /// <see cref="SplitButton(Element, Action, Signal{bool}, Func{Element}, PopupOptions?, Element?)"/> whose primary part turns
    /// <paramref name="isChecked"/>, from a press, Enter, Space, its access text's key, and assistive technology. While the value is
    /// <see langword="true"/>, the button and both its parts have the checked pseudo-state (<see cref="ElementExtensions.Checked"/>),
    /// and assistive technology reads the button, which takes the focus, and its primary part as buttons that can be checked, checked
    /// or not; the button's Toggle turns the value as the primary part's does.
    /// </summary>
    /// <param name="content">The primary part's content: a node of the current tree with no parent.</param>
    /// <param name="isChecked">Whether it is checked, written both ways.</param>
    /// <param name="isOpen">Whether the popup is open, written both ways.</param>
    /// <param name="popup">What the popup shows: a node of the same window with no parent, made each time it opens.</param>
    /// <param name="options">Where the popup goes and how it moves; below the button, at once, when <see langword="null"/>.</param>
    /// <param name="arrow">The content of the part that opens the popup, usually an arrow a theme draws; an empty box when
    /// <see langword="null"/>.</param>
    /// <returns>The toggle split button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">A content is no node, is of another window, or has a parent.</exception>
    public static Element ToggleSplitButton(
        Element content,
        Signal<bool> isChecked,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options = null,
        Element? arrow = null
    ) => ToggleSplitButton(content, isChecked, isOpen, popup, options, arrow, parts: null);

    /// <summary>
    /// Makes a toggle split button and gives its primary part and the part that opens to <paramref name="parts"/> once they are made
    /// (see <see cref="SplitButton(Element, Action, Signal{bool}, Func{Element}, PopupOptions?, Element?, Action{Element, Element}?)"/>).
    /// </summary>
    /// <param name="content">The content of the primary part.</param>
    /// <param name="isChecked">Whether the button is on.</param>
    /// <param name="isOpen">Whether the popup is open.</param>
    /// <param name="popup">Makes the popup's content.</param>
    /// <param name="options">The popup's settings.</param>
    /// <param name="arrow">The content of the part that opens.</param>
    /// <param name="parts">Takes the primary part and the part that opens; <see langword="null"/> for none.</param>
    /// <returns>The toggle split button.</returns>
    internal static Element ToggleSplitButton(
        Element content,
        Signal<bool> isChecked,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options,
        Element? arrow,
        Action<Element, Element>? parts
    )
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        RequireScope(nameof(ToggleSplitButton));
        Element openerPart = Opener(arrow);
        Element primary = Box(content).OnClick(() => isChecked.Set(!isChecked.Peek()));
        UiTree tree = primary.Tree!;
        NodeHandle primaryNode = primary.Node;
        NodeHandle opener = openerPart.Node;
        Element split = MakeSplit(primary, openerPart, isOpen, popup, options, isChecked);
        NodeHandle splitNode = split.Node;

        // The button takes the focus, so assistive technology's Toggle reaches it, as a click with no count on the button itself
        // (microsoft-ui-xaml `3f2cbed9`, `controls/dev/SplitButton/ToggleSplitButtonAutomationPeer.cpp`, lines 100 to 106): it turns
        // the value as the primary part's click does. The keys and a press click a part; a click of the pointer on the button's own
        // box does nothing.
        _ = split.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
        {
            if (e.TargetNode == splitNode && e.ClickCount == 0)
            {
                isChecked.Set(!isChecked.Peek());
            }
        });
        _ = Effect.Create(() =>
        {
            bool on = isChecked.Get();
            tree.SetPseudoState(splitNode, PseudoState.Checked, on);
            tree.SetPseudoState(primaryNode, PseudoState.Checked, on);
            tree.SetPseudoState(opener, PseudoState.Checked, on);
            tree.SetPartAccessibility(primaryNode, on ? Roles.CheckedToggleButton : Roles.ToggleButton);
        });
        parts?.Invoke(primary, openerPart);
        return split;
    }

    /// <summary>
    /// Makes a toggle split button whose primary part's content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="isChecked">Whether it is checked, written both ways.</param>
    /// <param name="isOpen">Whether the popup is open, written both ways.</param>
    /// <param name="popup">What the popup shows.</param>
    /// <param name="options">Where the popup goes and how it moves; below the button, at once, when <see langword="null"/>.</param>
    /// <param name="arrow">The content of the part that opens the popup; an empty box when <see langword="null"/>.</param>
    /// <returns>The toggle split button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ToggleSplitButton(
        string label,
        Signal<bool> isChecked,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options = null,
        Element? arrow = null
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(isChecked);
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(popup);
        return ToggleSplitButton(Elements.Text(label), isChecked, isOpen, popup, options, arrow);
    }

    // A split button around its primary part (design §13.1, "The a11y of SplitButton and ToggleSplitButton"): the row takes the focus,
    // the keys, and the popup, and is the node that opens and closes to assistive technology; the primary part is a button inside
    // it that names it; the part that opens is left out, as WinUI's template shows it in UIA's raw view only. A toggle split
    // button's row is checkable too and follows isChecked, as the focused node a screen reader reads.
    private static Element MakeSplit(
        Element primary,
        Element opener,
        Signal<bool> isOpen,
        Func<Element> popup,
        PopupOptions? options,
        IReadOnlySignal<bool>? isChecked
    )
    {
        Element split = Row(primary, opener).Focusable();
        UiTree tree = split.Tree!;
        var state = new PopupButtonState(tree, split.Node, isOpen, popup, options);
        _ = opener.On(PointerEventKind.Click, EventPhase.Bubble, state.Click);
        tree.SetPartAccessibility(opener.Node, Roles.Excluded);
        DescribeOpener(split, isChecked);
        DescribeRole(split, static strings => strings.SplitButtonRoleDescription);
        _ = split.LabelledBy(primary);

        // An access text in the primary part's content runs it, as Enter does (design §13.1, "Access keys").
        RegisterHost(tree, primary.Node, new PrimaryPartHost(split.Node));
        split = split.PartKeyContext(PrimitiveKeyBindings.SplitButtonContext).OnAction<SplitButtonActions.Open>(state.OpenFromKey);
        return WithButtonKeys(split, acceptsEnter: true, primary.Node);
    }

    // Makes a node a button whose description says that it opens the popup, in the window's language (design §13.1, "組み込みの文言"):
    // a drop-down button's node, and a split button's parent, which stands for its part that opens. The app's description wins. A
    // toggle split button's parent is a toggle button checked while isChecked is, so that the node with the focus has UIA's Toggle
    // beside ExpandCollapse and raises its toggle state's change, as WinUI's peer does (microsoft-ui-xaml `3f2cbed9`,
    // `controls/dev/SplitButton/ToggleSplitButtonAutomationPeer.cpp`, lines 19 to 28, and `ToggleSplitButton.cpp`, lines 35 to 51);
    // null for the others.
    private static void DescribeOpener(Element part, IReadOnlySignal<bool>? isChecked)
    {
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        UiTree tree = part.Tree!;
        NodeHandle node = part.Node;

        // The effect goes with the scope that made the node, which frees it: it never runs for a freed node.
        _ = Effect.Create(() =>
        {
            AccessibilityInfo role =
                isChecked is null ? Roles.Button
                : isChecked.Get() ? Roles.CheckedToggleButton
                : Roles.ToggleButton;
            tree.SetPartAccessibility(node, role with { Description = strings.Get().ShowMenuTooltip });
        });
    }

    // The part of a split button that opens the popup, around its arrow.
    private static Element Opener(Element? arrow) => arrow is { } content ? Box(content) : Box();

    // The access key of a split button's primary part clicks the part, while the button can take the focus.
    private sealed class PrimaryPartHost(NodeHandle split) : AccessKeyHost
    {
        public override AccessKeyTarget? TargetOf(UiTree tree, NodeHandle node) =>
            tree.WindowOfPart(node).Focus.CanFocus(split) ? new AccessKeyTarget(node, split, static (input, n, t) => input.ClickFromKey(n, t)) : null;

        public override NodeHandle NodeOf(NodeHandle node) => split;
    }

    // The popup of a drop-down button or a split button, and where the focus goes when it opens: the keys focus its first or its last
    // node, and a press leaves the focus where it is (design §13.1, the table of keys).
    private sealed class PopupButtonState
    {
        private readonly UiTree _tree;
        private readonly NodeHandle _node;
        private readonly Signal<bool> _isOpen;
        private readonly PopupBlock _block;
        private OpenFocus _focus;

        public PopupButtonState(UiTree tree, NodeHandle node, Signal<bool> isOpen, Func<Element> popup, PopupOptions? options)
        {
            (_tree, _node, _isOpen) = (tree, node, isOpen);

            // The popup takes a press outside it, as Avalonia's and WinUI's flyouts do, so that a press on the button while it is
            // open closes it and does not open it again (design §13.1, "DropDownButton and SplitButton").
            _block = PopupBlock.Create(tree, node, isOpen, popup, (options ?? new PopupOptions()) with { ConsumeOutsidePress = true }, Opened);
        }

        private enum OpenFocus : byte
        {
            None,
            First,
            Last,
        }

        private bool IsOpen => _block.Popup is { Closing: false };

        // A click opens the popup, or closes it when it is open; a click of the keys (none counted) also focuses its first node.
        public void Click(in PointerEvent e)
        {
            if (IsOpen)
            {
                _block.Dismiss();
                return;
            }

            Open(e.ClickCount == 0 ? OpenFocus.First : OpenFocus.None);
        }

        // A drop-down button's arrow, on the button itself: the popup's keys that go on to the button are the popup's.
        public void OpenFromArrow(in ActionEvent<DropDownButtonActions.Open> e)
        {
            if (e.TargetNode != _node)
            {
                e.Propagate();
                return;
            }

            Open(e.Action.Last ? OpenFocus.Last : OpenFocus.First);
        }

        // A split button's key that opens, on the button itself.
        public void OpenFromKey(in ActionEvent<SplitButtonActions.Open> e)
        {
            if (e.TargetNode != _node)
            {
                e.Propagate();
                return;
            }

            Open(OpenFocus.First);
        }

        // Opens the popup; on a popup open already, the keys move the focus into it.
        private void Open(OpenFocus focus)
        {
            if (IsOpen)
            {
                MoveFocus(focus);
                return;
            }

            _focus = focus;
            _isOpen.Set(true);
        }

        private void Opened(NodeHandle root)
        {
            OpenFocus focus = _focus;
            _focus = OpenFocus.None;
            MoveFocus(focus);
        }

        // The popup's scope is the top one when it has opened, so the order of Tab is the popup's.
        private void MoveFocus(OpenFocus focus)
        {
            if (focus != OpenFocus.None)
            {
                _ = _tree.WindowOfPart(_node).Focus.MoveToTabEnd(last: focus == OpenFocus.Last);
            }
        }
    }
}
