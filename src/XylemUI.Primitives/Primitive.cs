using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// Makes the headless primitives (design §13.1): parts with behavior and state but no look, which the app or a theme styles with
/// the method chain. Write <c>using static XylemUI.Primitives.Primitive;</c> to call them by name.
/// </summary>
public static partial class Primitive
{
    /// <summary>
    /// Makes a button: a box that holds the content, takes clicks, has the pressed pseudo-state while the left button is down on it,
    /// and takes the focus, from a press and from Tab (design §2.13). While it has the focus, Enter clicks it on each down, repeats
    /// included, and Space presses it on the down and clicks it on the up; the focus lost while Space is down releases it without a
    /// click. Of Space and a pointer that press it together, the first alone counts (design §7, "The button's keys"). A key's click has
    /// a <see cref="PointerEvent.ClickCount"/> of 0. It sets no background and no color of text.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onClick">What a click runs, in the scope current now (<see cref="ElementExtensions.OnClick"/>).</param>
    /// <returns>The button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    public static Element Button(Element content, Action onClick)
    {
        ArgumentNullException.ThrowIfNull(onClick);
        Element button = Box(content).Focusable().OnClick(onClick);
        button.Tree!.SetPartAccessibility(button.Node, Roles.Button);

        // An access text in the content clicks the button (design §13.1, "The window's access keys").
        RegisterHost(button.Tree!, button.Node, ButtonHost.Instance);
        return WithButtonKeys(button, acceptsEnter: true);
    }

    /// <summary>
    /// Makes a button whose content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="onClick">What a click runs, in the scope current now.</param>
    /// <returns>The button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Button(string label, Action onClick)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onClick);
        return Button(Elements.Text(label), onClick);
    }

    // A node's origin in the window's logical pixels: its layout box, moved by the scroll and the zoom of the boxes it is in, as the
    // frame draws it (UiTree.IntoParent: a pinned child does not move with its container's scroll; UiTree.StuckShiftOf).
    private static Vector2 WindowOrigin(UiTree tree, NodeHandle node)
    {
        Rect rect = tree.Nodes.GetRef(node).Layout.Rect;
        var point = new Vector2(rect.X, rect.Y) + tree.StuckShiftOf(node);
        NodeHandle below = node;
        for (NodeHandle parent = tree.Nodes.GetRef(node).Parent; !parent.IsNone; below = parent, parent = tree.Nodes.GetRef(parent).Parent)
        {
            Rect box = tree.Nodes.GetRef(parent).Layout.Rect;
            point = tree.IntoParent(below, point) + new Vector2(box.X, box.Y) + tree.StuckShiftOf(parent);
        }

        return point;
    }

    // How much the frame scales a node's box: the factors of the boxes that zoom above it, but those a pinned child is drawn outside
    // of (UiTree.IntoParent).
    private static float WindowScale(UiTree tree, NodeHandle node)
    {
        float scale = 1;
        NodeHandle below = node;
        for (NodeHandle parent = tree.Nodes.GetRef(node).Parent; !parent.IsNone; below = parent, parent = tree.Nodes.GetRef(parent).Parent)
        {
            if (!tree.Nodes.GetRef(below).Layout.Style.Pinned && tree.Nodes.GetRef(parent).Layout.Style.IsScrollContainer)
            {
                scale *= tree.ScrollStateOf(parent)?.ZoomValue ?? 1;
            }
        }

        return scale;
    }

    // A point of the window, in logical pixels, in a node's border box: the inverse of WindowOrigin and WindowScale, from the root
    // down (UiTree.FromParent).
    private static Vector2 LocalPoint(UiTree tree, NodeHandle node, Vector2 window)
    {
        NodeHandle parent = tree.Nodes.GetRef(node).Parent;
        Vector2 at = tree.FromParent(node, parent.IsNone ? window : LocalPoint(tree, parent, window));
        Rect rect = tree.Nodes.GetRef(node).Layout.Rect;
        return at - (new Vector2(rect.X, rect.Y) + tree.StuckShiftOf(node));
    }

    // Adds a button's keys to a node: Space, and Enter when the part takes it (a check box and a radio do not, design §13.1, "The
    // selection group").
    private static Element WithButtonKeys(Element element, bool acceptsEnter) => WithButtonKeys(element, acceptsEnter, element.Node);

    // Adds a button's keys to a node that presses and clicks another node with them: a split button's focus is on the whole, and its
    // keys press its primary part (design §13.1, "DropDownButton and SplitButton").
    private static Element WithButtonKeys(Element element, bool acceptsEnter, NodeHandle pressed)
    {
        var keys = new ButtonKeys(element.Tree!, element.Node, pressed, acceptsEnter);
        if (acceptsEnter)
        {
            RegisterEnterButton(element.Tree!, element.Node);
        }

        return element
            .On(KeyEventKind.Down, EventPhase.Bubble, keys.Down)
            .On(KeyEventKind.Up, EventPhase.Bubble, keys.Up)
            .On(FocusEventKind.FocusOut, EventPhase.Bubble, keys.FocusOut);
    }

    // The keys of one button, as Avalonia's Button takes them (Button.cs lines 307 to 344 and 465 to 469): its own bubble handlers,
    // for the keys with no modifier that the button itself is the target of (a focused descendant keeps its own keys). A part that
    // does not take Enter leaves it to its ancestors (a form's default button). The keys are those the node itself is the target of;
    // the pressed state and the click are the pressed node's, the same node but for a split button's.
    private sealed class ButtonKeys(UiTree tree, NodeHandle node, NodeHandle pressed, bool acceptsEnter)
    {
        private bool _spaceDown;

        public void Down(in KeyEvent e)
        {
            if (e.TargetNode != node || e.Modifiers != KeyModifiers.None)
            {
                return;
            }

            if (e.Key == Key.Enter && acceptsEnter)
            {
                e.StopPropagation();
                e.Input.ClickFromKey(pressed, e.Timestamp);
            }
            else if (e.Key == Key.Space)
            {
                e.StopPropagation();

                // The first press alone counts: while the pointer holds the button, Space does nothing (Issue #1707).
                if (!e.IsRepeat && (tree.WrittenStatesOf(pressed) & PseudoState.Pressed) == 0)
                {
                    _spaceDown = true;
                    tree.PressByKey(pressed, on: true);
                }
            }
        }

        public void Up(in KeyEvent e)
        {
            // Pressed is gone when the button was disabled meanwhile, whose handlers missed the focus-out (PR #360's review).
            if (e.TargetNode != node || e.Key != Key.Space || !_spaceDown || (tree.WrittenStatesOf(pressed) & PseudoState.Pressed) == 0)
            {
                _spaceDown &= e.Key != Key.Space;
                return;
            }

            e.StopPropagation();
            Release();
            e.Input.ClickFromKey(pressed, e.Timestamp);
        }

        // The focus lost while Space is down, the window's deactivation included, releases the button without a click.
        public void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == node && _spaceDown)
            {
                Release();
            }
        }

        private void Release()
        {
            _spaceDown = false;
            if (tree.Nodes.IsAlive(pressed))
            {
                tree.PressByKey(pressed, on: false);
            }
        }
    }
}

/// <summary>
/// The accessibility information the parts give their nodes by default (design §13.1, §4.4.1): one object for each role, made
/// once.
/// </summary>
internal static class Roles
{
    /// <summary>
    /// Gets the information of a text field; its value comes from its text's signal.
    /// </summary>
    public static AccessibilityInfo Edit { get; } = new() { Role = SemanticsRole.Edit };

    /// <summary>
    /// Gets the information of a text field of many lines.
    /// </summary>
    public static AccessibilityInfo MultilineEdit { get; } = new() { Role = SemanticsRole.Edit, PartStates = AccessibilityStates.Multiline };

    /// <summary>
    /// Gets the information of a password field, which has no value.
    /// </summary>
    public static AccessibilityInfo PasswordEdit { get; } = new() { Role = SemanticsRole.Edit, PartStates = AccessibilityStates.Password };

    /// <summary>
    /// Gets the information of a button.
    /// </summary>
    public static AccessibilityInfo Button { get; } = new() { Role = SemanticsRole.Button };

    /// <summary>
    /// Gets the information of an expander's header, or an accordion section's, whose content is open.
    /// </summary>
    public static AccessibilityInfo DisclosureOpen { get; } =
        new() { Role = SemanticsRole.Disclosure, States = SemanticsStates.Expandable | SemanticsStates.Expanded };

    /// <summary>
    /// Gets the information of an expander's header, or an accordion section's, whose content is closed.
    /// </summary>
    public static AccessibilityInfo DisclosureClosed { get; } = new() { Role = SemanticsRole.Disclosure, States = SemanticsStates.Expandable };

    /// <summary>
    /// Gets the information of a menu's panel.
    /// </summary>
    public static AccessibilityInfo Menu { get; } = new() { Role = SemanticsRole.Menu };

    /// <summary>
    /// Gets the information of a menu bar.
    /// </summary>
    public static AccessibilityInfo MenuBar { get; } = new() { Role = SemanticsRole.MenuBar };

    /// <summary>
    /// Gets the information of an item of a menu or a menu bar.
    /// </summary>
    public static AccessibilityInfo MenuItem { get; } = new() { Role = SemanticsRole.MenuItem };

    /// <summary>
    /// Gets the information of a menu's check item that is not checked. It has no Checked state, and
    /// the role alone makes assistive technology report the item as unchecked.
    /// </summary>
    public static AccessibilityInfo MenuItemCheckBox { get; } = new() { Role = SemanticsRole.MenuItemCheckBox };

    /// <summary>
    /// Gets the information of a menu's checked check item.
    /// </summary>
    public static AccessibilityInfo CheckedMenuItemCheckBox { get; } =
        new() { Role = SemanticsRole.MenuItemCheckBox, States = SemanticsStates.Checked };

    /// <summary>
    /// Gets the information of a menu's radio item that is not chosen. It has no Checked state, and
    /// the role alone makes assistive technology report the item as unchecked.
    /// </summary>
    public static AccessibilityInfo MenuItemRadio { get; } = new() { Role = SemanticsRole.MenuItemRadio };

    /// <summary>
    /// Gets the information of a menu's chosen radio item.
    /// </summary>
    public static AccessibilityInfo CheckedMenuItemRadio { get; } = new() { Role = SemanticsRole.MenuItemRadio, States = SemanticsStates.Checked };

    /// <summary>
    /// Gets the information of a separator between items, which takes no focus.
    /// </summary>
    public static AccessibilityInfo Separator { get; } = new() { Role = SemanticsRole.Separator };

    /// <summary>
    /// Gets the information of a select's box.
    /// </summary>
    public static AccessibilityInfo ComboBox { get; } = new() { Role = SemanticsRole.ComboBox };

    /// <summary>
    /// Gets the information of a select's list, whose items are chosen.
    /// </summary>
    public static AccessibilityInfo ListBox { get; } = new() { Role = SemanticsRole.ListBox };

    /// <summary>
    /// Gets the information of a choice of a select, and of a row of a list box that is not selected.
    /// </summary>
    public static AccessibilityInfo ListBoxItem { get; } = new() { Role = SemanticsRole.ListBoxItem, States = SemanticsStates.Selectable };

    /// <summary>
    /// Gets the information of the choice a select shows, and of a selected row of a list box.
    /// </summary>
    public static AccessibilityInfo SelectedListBoxItem { get; } =
        new() { Role = SemanticsRole.ListBoxItem, States = SemanticsStates.Selectable | SemanticsStates.Selected };

    /// <summary>
    /// Gets the information of a tree that selects one node or none (design §13.1, "Tree").
    /// </summary>
    public static AccessibilityInfo Tree { get; } = new() { Role = SemanticsRole.Tree };

    /// <summary>
    /// Gets the information of a tree that selects many nodes.
    /// </summary>
    public static AccessibilityInfo MultiselectableTree { get; } = new() { Role = SemanticsRole.Tree, States = SemanticsStates.Multiselectable };

    /// <summary>
    /// Gets the information of a group of a list box with groups or a group box, named by its header (design §13.1, "Group headers", "GroupBox").
    /// </summary>
    public static AccessibilityInfo Group { get; } = new() { Role = SemanticsRole.Group };

    /// <summary>
    /// Gets the information of an item of a list that selects nothing (design §13.1, "The list and data group"): it is not
    /// <see cref="SemanticsStates.Selectable"/>, so it has no selected state.
    /// </summary>
    public static AccessibilityInfo ListItem { get; } = new() { Role = SemanticsRole.ListItem };

    /// <summary>
    /// Gets the information of a tooltip.
    /// </summary>
    public static AccessibilityInfo ToolTip { get; } = new() { Role = SemanticsRole.ToolTip };

    /// <summary>
    /// Gets the information of a dialog's content.
    /// </summary>
    public static AccessibilityInfo Dialog { get; } = new() { Role = SemanticsRole.Dialog };

    /// <summary>
    /// Gets the information of a toggle button that is not checked: a button that can be checked but is not.
    /// Windows reports it as unchecked (design §13.1, "The button group", "The checkable state").
    /// </summary>
    public static AccessibilityInfo ToggleButton { get; } = new() { Role = SemanticsRole.Button, States = SemanticsStates.Checkable };

    /// <summary>
    /// Gets the information of a checked toggle button.
    /// </summary>
    public static AccessibilityInfo CheckedToggleButton { get; } =
        new() { Role = SemanticsRole.Button, States = SemanticsStates.Checkable | SemanticsStates.Checked };

    /// <summary>
    /// Gets the information of a switch that is off. It has no Checked state, and
    /// the role alone makes assistive technology report the switch as off.
    /// </summary>
    public static AccessibilityInfo Switch { get; } = new() { Role = SemanticsRole.Switch };

    /// <summary>
    /// Gets the information of a switch that is on.
    /// </summary>
    public static AccessibilityInfo CheckedSwitch { get; } = new() { Role = SemanticsRole.Switch, States = SemanticsStates.Checked };

    /// <summary>
    /// Gets the information of a hyperlink button.
    /// </summary>
    public static AccessibilityInfo Hyperlink { get; } = new() { Role = SemanticsRole.Hyperlink };

    /// <summary>
    /// Gets the information of a check box that is not checked. It has no Checked state, and
    /// the role alone makes assistive technology report the box as unchecked.
    /// </summary>
    public static AccessibilityInfo CheckBox { get; } = new() { Role = SemanticsRole.CheckBox };

    /// <summary>
    /// Gets the information of a checked check box.
    /// </summary>
    public static AccessibilityInfo CheckedCheckBox { get; } = new() { Role = SemanticsRole.CheckBox, States = SemanticsStates.Checked };

    /// <summary>
    /// Gets the information of a check box whose value is mixed.
    /// </summary>
    public static AccessibilityInfo MixedCheckBox { get; } = new() { Role = SemanticsRole.CheckBox, States = SemanticsStates.Mixed };

    /// <summary>
    /// Gets the information of a radio button that is not chosen. It has no Checked state, and
    /// the role alone makes assistive technology report the button as unchecked.
    /// </summary>
    public static AccessibilityInfo RadioButton { get; } = new() { Role = SemanticsRole.RadioButton };

    /// <summary>
    /// Gets the information of the chosen radio button.
    /// </summary>
    public static AccessibilityInfo CheckedRadioButton { get; } = new() { Role = SemanticsRole.RadioButton, States = SemanticsStates.Checked };

    /// <summary>
    /// Gets the information of a slider with no orientation: a dial and a rating, whose range their part gives
    /// (design §13.1, "The a11y roles and states").
    /// </summary>
    public static AccessibilityInfo Slider { get; } = new() { Role = SemanticsRole.Slider };

    /// <summary>
    /// Gets the information of a progress, whose range its part gives (design §13.1, "The status and notification group").
    /// </summary>
    public static AccessibilityInfo ProgressBar { get; } = new() { Role = SemanticsRole.ProgressBar };

    /// <summary>
    /// Gets the information of a meter, whose range its part gives (design §13.1, "The status and notification group").
    /// </summary>
    public static AccessibilityInfo Meter { get; } = new() { Role = SemanticsRole.Meter };

    /// <summary>
    /// Gets the information of an informational or successful info bar (design §13.1, "The status and notification group", "InfoBar")
    /// and of the text a tab overview shows with no card, read when the person is idle.
    /// </summary>
    public static AccessibilityInfo Status { get; } = new() { Role = SemanticsRole.Status };

    /// <summary>
    /// Gets the information of an info bar with a warning or an error, read at once (design §13.1, "The status and notification
    /// group", "InfoBar").
    /// </summary>
    public static AccessibilityInfo Alert { get; } = new() { Role = SemanticsRole.Alert };

    /// <summary>
    /// Gets a row of a table or a grid, such as a row of a table's items. A calendar's week is no row: its cells stand right under
    /// the grid (design §13.1, "Calendar").
    /// </summary>
    public static AccessibilityInfo Row { get; } = new() { Role = SemanticsRole.Row };

    /// <summary>
    /// Gets the box of a table's, a grid's, or a tree grid's rows, below the header, whose node holds the rows' count (row AX9,
    /// design §13.1, "Table").
    /// </summary>
    public static AccessibilityInfo RowGroup { get; } = new() { Role = SemanticsRole.RowGroup };

    /// <summary>
    /// Gets the head of a column of a grid, such as a weekday of a calendar.
    /// </summary>
    public static AccessibilityInfo ColumnHeader { get; } = new() { Role = SemanticsRole.ColumnHeader };

    /// <summary>
    /// Gets a cell of a table whose column is not known.
    /// </summary>
    public static AccessibilityInfo Cell { get; } = new() { Role = SemanticsRole.Cell };

    /// <summary>
    /// Gets the head of a row of a grid, such as the number of a calendar's week.
    /// </summary>
    public static AccessibilityInfo RowHeader { get; } = new() { Role = SemanticsRole.RowHeader };

    /// <summary>
    /// Gets the information of a node left out of the accessibility tree and of the name of its ancestor: the part of a split button
    /// that opens its popup (design §13.1, "The a11y of SplitButton and ToggleSplitButton").
    /// </summary>
    public static AccessibilityInfo Excluded { get; } = new() { Excluded = true };

    /// <summary>
    /// Gets the information of a toolbar whose items lie in a row: a segmented button whose segments are checked and not chosen
    /// one at a time (design §13.1, "The a11y roles and states"), and a command bar.
    /// </summary>
    public static AccessibilityInfo HorizontalToolbar { get; } =
        new() { Role = SemanticsRole.Toolbar, Orientation = SemanticsOrientation.Horizontal };

    /// <summary>
    /// Gets the information of a toolbar whose items lie in a column: a vertical command bar (design §13.1, "The menu and toolbar
    /// group", "CommandBar").
    /// </summary>
    public static AccessibilityInfo VerticalToolbar { get; } = new() { Role = SemanticsRole.Toolbar, Orientation = SemanticsOrientation.Vertical };

    /// <summary>
    /// Returns the information of a radio group whose items lie in an orientation.
    /// </summary>
    /// <param name="orientation">The orientation; <see cref="SemanticsOrientation.None"/> writes none.</param>
    /// <returns>The information, made once for each orientation.</returns>
    public static AccessibilityInfo RadioGroup(SemanticsOrientation orientation) =>
        orientation switch
        {
            SemanticsOrientation.Horizontal => HorizontalRadioGroup,
            SemanticsOrientation.Vertical => VerticalRadioGroup,
            _ => PlainRadioGroup,
        };

    private static AccessibilityInfo PlainRadioGroup { get; } = new() { Role = SemanticsRole.RadioGroup };

    private static AccessibilityInfo HorizontalRadioGroup { get; } =
        new() { Role = SemanticsRole.RadioGroup, Orientation = SemanticsOrientation.Horizontal };

    private static AccessibilityInfo VerticalRadioGroup { get; } =
        new() { Role = SemanticsRole.RadioGroup, Orientation = SemanticsOrientation.Vertical };
}
