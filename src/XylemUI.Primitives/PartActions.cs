namespace XylemUI.Primitives;

/// <summary>
/// An action of a menu, which the open list of a select handles too (design §7, "The default keys and actions"): the base type of the part's actions, so that the part has
/// one handler for them all.
/// </summary>
public abstract class MenuAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Menu();

    /// <summary>
    /// Initializes a new instance of the <see cref="MenuAction"/> class.
    /// </summary>
    private protected MenuAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract MenuStep Step { get; }
}

/// <summary>
/// What a <see cref="MenuAction"/> does.
/// </summary>
internal enum MenuStep
{
    /// <summary>To the item before.</summary>
    SelectPrevious,

    /// <summary>To the item after.</summary>
    SelectNext,

    /// <summary>To the first item.</summary>
    SelectFirst,

    /// <summary>To the last item.</summary>
    SelectLast,

    /// <summary>Chooses the focused item.</summary>
    Confirm,

    /// <summary>Opens the focused item's submenu.</summary>
    OpenSubmenu,

    /// <summary>Closes the submenu.</summary>
    CloseSubmenu,
}

/// <summary>
/// The actions of a menu (design §13.1, "Keys"; §7, "The default keys and actions"). The menu whose item has the focus handles
/// them; the open list of a select handles the four that move and <see cref="MenuActions.Confirm"/> too.
/// </summary>
public static class MenuActions
{
    /// <summary>
    /// Moves the focus to the item before; the default of the up arrow in a menu.
    /// </summary>
    [Action("menu::SelectPrevious")]
    public sealed class SelectPrevious : MenuAction
    {
        /// <inheritdoc/>
        internal override MenuStep Step => MenuStep.SelectPrevious;
    }

    /// <summary>
    /// Moves the focus to the item after; the default of the down arrow in a menu.
    /// </summary>
    [Action("menu::SelectNext")]
    public sealed class SelectNext : MenuAction
    {
        /// <inheritdoc/>
        internal override MenuStep Step => MenuStep.SelectNext;
    }

    /// <summary>
    /// Moves the focus to the first item; the default of Home in a menu.
    /// </summary>
    [Action("menu::SelectFirst")]
    public sealed class SelectFirst : MenuAction
    {
        /// <inheritdoc/>
        internal override MenuStep Step => MenuStep.SelectFirst;
    }

    /// <summary>
    /// Moves the focus to the last item; the default of End in a menu.
    /// </summary>
    [Action("menu::SelectLast")]
    public sealed class SelectLast : MenuAction
    {
        /// <inheritdoc/>
        internal override MenuStep Step => MenuStep.SelectLast;
    }

    /// <summary>
    /// Chooses the focused item, or opens its submenu; the default of Enter and Space in a menu.
    /// </summary>
    [Action("menu::Confirm")]
    public sealed class Confirm : MenuAction
    {
        /// <inheritdoc/>
        internal override MenuStep Step => MenuStep.Confirm;
    }

    /// <summary>
    /// Opens the submenu of the focused item; the default of the right arrow in a menu. A menu whose focused item has none
    /// handles it and does nothing, so that the page under the menu does not scroll; a menu open from a menu bar leaves it to the
    /// bar, which opens the next menu.
    /// </summary>
    [Action("menu::OpenSubmenu")]
    public sealed class OpenSubmenu : MenuAction
    {
        /// <inheritdoc/>
        internal override MenuStep Step => MenuStep.OpenSubmenu;
    }

    /// <summary>
    /// Closes the submenu the focus is in; the default of the left arrow in a menu. A menu that is no submenu handles it and does
    /// nothing, so that the page under the menu does not scroll; a menu open from a menu bar leaves it to the bar, which opens the
    /// menu before.
    /// </summary>
    [Action("menu::CloseSubmenu")]
    public sealed class CloseSubmenu : MenuAction
    {
        /// <inheritdoc/>
        internal override MenuStep Step => MenuStep.CloseSubmenu;
    }

    /// <summary>
    /// Opens the context menu of the focused node, or of the nearest node above it that has one; the default of Shift+F10. The up
    /// of the application key opens it too, as Windows does, without this action: a row of the keymap is a key that goes down.
    /// </summary>
    [Action("menu::OpenContextMenu")]
    public sealed class OpenContextMenu : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.Menu();
    }
}

/// <summary>
/// An action of a select (design §7, "The default keys and actions"): the base type of the part's actions, so that the part has
/// one handler for them all.
/// </summary>
public abstract class SelectAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Select();

    /// <summary>
    /// Initializes a new instance of the <see cref="SelectAction"/> class.
    /// </summary>
    private protected SelectAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract SelectStep Step { get; }
}

/// <summary>
/// What a <see cref="SelectAction"/> does.
/// </summary>
internal enum SelectStep
{
    /// <summary>Opens the list.</summary>
    Open,

    /// <summary>Opens or closes the list.</summary>
    Toggle,

    /// <summary>The option before the value.</summary>
    Previous,

    /// <summary>The option after the value.</summary>
    Next,

    /// <summary>A page of rows up.</summary>
    PageUp,

    /// <summary>A page of rows down.</summary>
    PageDown,

    /// <summary>Closes the list and moves the focus on.</summary>
    CloseAndFocusNext,

    /// <summary>Closes the list and moves the focus back.</summary>
    CloseAndFocusPrevious,
}

/// <summary>
/// The actions of a select (design §13.1, "Select"; §7, "The default keys and actions").
/// </summary>
public static class SelectActions
{
    /// <summary>
    /// Opens the list of the closed box; the default of Enter and Space on the box.
    /// </summary>
    [Action("select::Open")]
    public sealed class Open : SelectAction
    {
        /// <inheritdoc/>
        internal override SelectStep Step => SelectStep.Open;
    }

    /// <summary>
    /// Opens the list, or closes it when it is open; the default of Alt and the up or the down arrow and of F4, on the box and
    /// in the list.
    /// </summary>
    [Action("select::Toggle")]
    public sealed class Toggle : SelectAction
    {
        /// <inheritdoc/>
        internal override SelectStep Step => SelectStep.Toggle;
    }

    /// <summary>
    /// Makes the option before the value the value, with the list closed; the default of the up arrow on the box.
    /// </summary>
    [Action("select::Previous")]
    public sealed class Previous : SelectAction
    {
        /// <inheritdoc/>
        internal override SelectStep Step => SelectStep.Previous;
    }

    /// <summary>
    /// Makes the option after the value the value, with the list closed; the default of the down arrow on the box.
    /// </summary>
    [Action("select::Next")]
    public sealed class Next : SelectAction
    {
        /// <inheritdoc/>
        internal override SelectStep Step => SelectStep.Next;
    }

    /// <summary>
    /// Moves the focus a page of rows up in the open list; the default of Page Up there.
    /// </summary>
    [Action("select::PageUp")]
    public sealed class PageUp : SelectAction
    {
        /// <inheritdoc/>
        internal override SelectStep Step => SelectStep.PageUp;
    }

    /// <summary>
    /// Moves the focus a page of rows down in the open list; the default of Page Down there.
    /// </summary>
    [Action("select::PageDown")]
    public sealed class PageDown : SelectAction
    {
        /// <inheritdoc/>
        internal override SelectStep Step => SelectStep.PageDown;
    }

    /// <summary>
    /// Closes the open list with the value kept and moves the focus on from the box to the next node of the Tab order; the default
    /// of Tab in the list.
    /// </summary>
    [Action("select::CloseAndFocusNext")]
    public sealed class CloseAndFocusNext : SelectAction
    {
        /// <inheritdoc/>
        internal override SelectStep Step => SelectStep.CloseAndFocusNext;
    }

    /// <summary>
    /// Closes the open list with the value kept and moves the focus on from the box to the previous node of the Tab order; the
    /// default of Shift+Tab in the list.
    /// </summary>
    [Action("select::CloseAndFocusPrevious")]
    public sealed class CloseAndFocusPrevious : SelectAction
    {
        /// <inheritdoc/>
        internal override SelectStep Step => SelectStep.CloseAndFocusPrevious;
    }
}

/// <summary>
/// An action of a menu bar (design §7, "The default keys and actions"): the base type of the part's actions, so that the part has
/// one handler for them all.
/// </summary>
public abstract class MenuBarAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.MenuBar();

    /// <summary>
    /// Initializes a new instance of the <see cref="MenuBarAction"/> class.
    /// </summary>
    private protected MenuBarAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract MenuBarStep Step { get; }
}

/// <summary>
/// What a <see cref="MenuBarAction"/> does.
/// </summary>
internal enum MenuBarStep
{
    /// <summary>To the item before.</summary>
    Previous,

    /// <summary>To the item after.</summary>
    Next,

    /// <summary>Opens the item's menu.</summary>
    Open,
}

/// <summary>
/// The actions of a menu bar (design §13.1, "The menu bar"; §7, "The default keys and actions").
/// </summary>
public static class MenuBarActions
{
    /// <summary>
    /// Moves to the item before, and opens its menu when a menu was open; the default of the left arrow on the bar.
    /// </summary>
    [Action("menubar::Previous")]
    public sealed class Previous : MenuBarAction
    {
        /// <inheritdoc/>
        internal override MenuBarStep Step => MenuBarStep.Previous;
    }

    /// <summary>
    /// Moves to the item after, and opens its menu when a menu was open; the default of the right arrow on the bar.
    /// </summary>
    [Action("menubar::Next")]
    public sealed class Next : MenuBarAction
    {
        /// <inheritdoc/>
        internal override MenuBarStep Step => MenuBarStep.Next;
    }

    /// <summary>
    /// Opens the menu of the focused item; the default of the down and the up arrow, Enter, and Space on the bar.
    /// </summary>
    [Action("menubar::Open")]
    public sealed class Open : MenuBarAction
    {
        /// <inheritdoc/>
        internal override MenuBarStep Step => MenuBarStep.Open;

        /// <summary>
        /// Gets or sets a value indicating whether the menu opens with its last item focused, as the up arrow opens it; otherwise
        /// its first.
        /// </summary>
        public bool Last { get; set; }
    }
}

/// <summary>
/// An action of a radio group (design §7, "The default keys and actions"): the base type of the part's actions, so that the part
/// has one handler for them all.
/// </summary>
public abstract class RadioGroupAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.RadioGroup();

    /// <summary>
    /// Initializes a new instance of the <see cref="RadioGroupAction"/> class.
    /// </summary>
    private protected RadioGroupAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract RadioGroupStep Step { get; }
}

/// <summary>
/// What a <see cref="RadioGroupAction"/> does.
/// </summary>
internal enum RadioGroupStep
{
    /// <summary>Focuses and chooses the radio before.</summary>
    SelectPrevious,

    /// <summary>Focuses and chooses the radio after.</summary>
    SelectNext,

    /// <summary>Focuses the radio before.</summary>
    FocusPrevious,

    /// <summary>Focuses the radio after.</summary>
    FocusNext,
}

/// <summary>
/// The actions of a radio group (design §13.1, "The selection group", "Keys"; §7, "The default keys and actions"). The group whose
/// radio has the focus handles them. The radios go in the order of Tab inside the group, past those that cannot take the focus,
/// and round the ends.
/// </summary>
public static class RadioGroupActions
{
    /// <summary>
    /// Moves the focus to the radio before and chooses it; the default of the left and the up arrow in a radio group.
    /// </summary>
    [Action("radio::SelectPrevious")]
    public sealed class SelectPrevious : RadioGroupAction
    {
        /// <inheritdoc/>
        internal override RadioGroupStep Step => RadioGroupStep.SelectPrevious;
    }

    /// <summary>
    /// Moves the focus to the radio after and chooses it; the default of the right and the down arrow in a radio group.
    /// </summary>
    [Action("radio::SelectNext")]
    public sealed class SelectNext : RadioGroupAction
    {
        /// <inheritdoc/>
        internal override RadioGroupStep Step => RadioGroupStep.SelectNext;
    }

    /// <summary>
    /// Moves the focus to the radio before without choosing it; the default of Control and the left or the up arrow in a radio
    /// group.
    /// </summary>
    [Action("radio::FocusPrevious")]
    public sealed class FocusPrevious : RadioGroupAction
    {
        /// <inheritdoc/>
        internal override RadioGroupStep Step => RadioGroupStep.FocusPrevious;
    }

    /// <summary>
    /// Moves the focus to the radio after without choosing it; the default of Control and the right or the down arrow in a radio
    /// group.
    /// </summary>
    [Action("radio::FocusNext")]
    public sealed class FocusNext : RadioGroupAction
    {
        /// <inheritdoc/>
        internal override RadioGroupStep Step => RadioGroupStep.FocusNext;
    }
}

/// <summary>
/// An action of a swatch picker that moves up or down (design §7, "The default keys and actions"): the base type of the part's
/// actions, so that the part has one handler for them all. Left and right are the actions of a radio group
/// (<see cref="RadioGroupActions"/>).
/// </summary>
public abstract class SwatchPickerAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.SwatchPicker();

    /// <summary>
    /// Initializes a new instance of the <see cref="SwatchPickerAction"/> class.
    /// </summary>
    private protected SwatchPickerAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract SwatchPickerStep Step { get; }
}

/// <summary>
/// What a <see cref="SwatchPickerAction"/> does.
/// </summary>
internal enum SwatchPickerStep
{
    /// <summary>Focuses and chooses the swatch above.</summary>
    SelectUp,

    /// <summary>Focuses and chooses the swatch below.</summary>
    SelectDown,

    /// <summary>Focuses the swatch above.</summary>
    FocusUp,

    /// <summary>Focuses the swatch below.</summary>
    FocusDown,
}

/// <summary>
/// The actions of a swatch picker that move up and down (design §13.1, "The selection group", "Pick from swatches"; §7, "The
/// default keys and actions"). The picker whose swatch has the focus handles them. In a grid they move by a column, past the
/// swatches that cannot take the focus, and round the ends of the column; in one row they move as left and right.
/// </summary>
public static class SwatchPickerActions
{
    /// <summary>
    /// Moves the focus to the swatch above and chooses it; the default of the up arrow in a swatch picker.
    /// </summary>
    [Action("swatch::SelectUp")]
    public sealed class SelectUp : SwatchPickerAction
    {
        /// <inheritdoc/>
        internal override SwatchPickerStep Step => SwatchPickerStep.SelectUp;
    }

    /// <summary>
    /// Moves the focus to the swatch below and chooses it; the default of the down arrow in a swatch picker.
    /// </summary>
    [Action("swatch::SelectDown")]
    public sealed class SelectDown : SwatchPickerAction
    {
        /// <inheritdoc/>
        internal override SwatchPickerStep Step => SwatchPickerStep.SelectDown;
    }

    /// <summary>
    /// Moves the focus to the swatch above without choosing it; the default of Control and the up arrow in a swatch picker.
    /// </summary>
    [Action("swatch::FocusUp")]
    public sealed class FocusUp : SwatchPickerAction
    {
        /// <inheritdoc/>
        internal override SwatchPickerStep Step => SwatchPickerStep.FocusUp;
    }

    /// <summary>
    /// Moves the focus to the swatch below without choosing it; the default of Control and the down arrow in a swatch picker.
    /// </summary>
    [Action("swatch::FocusDown")]
    public sealed class FocusDown : SwatchPickerAction
    {
        /// <inheritdoc/>
        internal override SwatchPickerStep Step => SwatchPickerStep.FocusDown;
    }
}

/// <summary>
/// The actions of a drop-down button (design §13.1, "The button group", "Keys"; §7, "The default keys and actions").
/// </summary>
public static class DropDownButtonActions
{
    /// <summary>
    /// Opens the button's popup and focuses its first node that takes the focus, or its last with <see cref="Last"/>; on a button
    /// whose popup is open already, moves the focus there. The default of the down arrow, and of the up arrow with
    /// <see cref="Last"/>, on a drop-down button.
    /// </summary>
    [Action("dropdown::Open")]
    public sealed class Open : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.DropDownButton();

        /// <summary>
        /// Gets or sets a value indicating whether the popup's last node takes the focus, as the up arrow opens it; otherwise its
        /// first.
        /// </summary>
        public bool Last { get; set; }
    }
}

/// <summary>
/// The actions of a split button and a toggle split button (design §13.1, "The button group", "Keys"; §7, "The default keys and
/// actions").
/// </summary>
public static class SplitButtonActions
{
    /// <summary>
    /// Opens the button's popup and focuses its first node that takes the focus; on a button whose popup is open already, moves the
    /// focus there. The default of F4, Alt and the down arrow, and the down arrow on a split button.
    /// </summary>
    [Action("splitbutton::Open")]
    public sealed class Open : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.SplitButton();
    }
}

/// <summary>
/// An action of a segmented button (design §7, "The default keys and actions"): the base type of the part's actions, so that the
/// part has one handler for them all.
/// </summary>
public abstract class SegmentedButtonAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.SegmentedButton();

    /// <summary>
    /// Initializes a new instance of the <see cref="SegmentedButtonAction"/> class.
    /// </summary>
    private protected SegmentedButtonAction() { }

    /// <summary>
    /// Gets a value indicating whether the action moves to the segment after; otherwise to the one before.
    /// </summary>
    internal abstract bool Forward { get; }
}

/// <summary>
/// The actions of a segmented button (design §13.1, "The button group", "Keys"; §7, "The default keys and actions"). The segmented
/// button whose segment has the focus handles them. The segments go in the order of the list, past those that cannot take the focus,
/// and round the ends; where one segment is chosen at a time, the segment moved to is chosen.
/// </summary>
public static class SegmentedButtonActions
{
    /// <summary>
    /// Moves the focus to the segment before, and chooses it where one segment is chosen at a time; the default of the left and the
    /// up arrow in a segmented button.
    /// </summary>
    [Action("segmented::Previous")]
    public sealed class Previous : SegmentedButtonAction
    {
        /// <inheritdoc/>
        internal override bool Forward => false;
    }

    /// <summary>
    /// Moves the focus to the segment after, and chooses it where one segment is chosen at a time; the default of the right and the
    /// down arrow in a segmented button.
    /// </summary>
    [Action("segmented::Next")]
    public sealed class Next : SegmentedButtonAction
    {
        /// <inheritdoc/>
        internal override bool Forward => true;
    }
}

/// <summary>
/// An action of a command bar (design §7, "The default keys and actions"): the base type of the part's actions, so that the part has
/// one handler for them all.
/// </summary>
public abstract class CommandBarAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.CommandBar();

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandBarAction"/> class.
    /// </summary>
    private protected CommandBarAction() { }

    /// <summary>
    /// Gets a value indicating whether the action moves to the item after; otherwise to the one before.
    /// </summary>
    internal abstract bool Forward { get; }
}

/// <summary>
/// The actions of a command bar (design §13.1, "The menu and toolbar group", "CommandBar"; §7, "The default keys and actions"). The
/// command bar whose item has the focus handles them. The items go in the bar's order, past those that are hidden, disabled, or
/// separators, with the "More" button last, and round the ends.
/// </summary>
public static class CommandBarActions
{
    /// <summary>
    /// Moves the focus to the item before; the default of the left arrow in a command bar, and of the up arrow in a vertical one.
    /// </summary>
    [Action("commandbar::Previous")]
    public sealed class Previous : CommandBarAction
    {
        /// <inheritdoc/>
        internal override bool Forward => false;
    }

    /// <summary>
    /// Moves the focus to the item after; the default of the right arrow in a command bar, and of the down arrow in a vertical one.
    /// </summary>
    [Action("commandbar::Next")]
    public sealed class Next : CommandBarAction
    {
        /// <inheritdoc/>
        internal override bool Forward => true;
    }
}

/// <summary>
/// An action of a command bar flyout (design §7, "The default keys and actions"): the base type of the part's actions, so that the
/// part has one handler for them all.
/// </summary>
public abstract class CommandBarFlyoutAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.CommandBarFlyout();

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandBarFlyoutAction"/> class.
    /// </summary>
    private protected CommandBarFlyoutAction() { }

    /// <summary>
    /// Gets a value indicating whether the action moves to the item after; otherwise to the one before.
    /// </summary>
    internal abstract bool Forward { get; }
}

/// <summary>
/// The actions of a command bar flyout (design §13.1, "The menu and toolbar group", "CommandBarFlyout"; §7, "The default keys and
/// actions"). The flyout whose bar has the focus handles them. The items go through the bar, its "More" button, and the list of the
/// secondary items, which opens when the focus goes to it, past those that are disabled or separators, and round the ends.
/// </summary>
public static class CommandBarFlyoutActions
{
    /// <summary>
    /// Moves the focus to the item before, through the bar and the list; the default of the up arrow in a command bar flyout.
    /// </summary>
    [Action("commandbarflyout::Previous")]
    public sealed class Previous : CommandBarFlyoutAction
    {
        /// <inheritdoc/>
        internal override bool Forward => false;
    }

    /// <summary>
    /// Moves the focus to the item after, through the bar and the list; the default of the down arrow in a command bar flyout.
    /// </summary>
    [Action("commandbarflyout::Next")]
    public sealed class Next : CommandBarFlyoutAction
    {
        /// <inheritdoc/>
        internal override bool Forward => true;
    }
}

/// <summary>
/// An action of a slider's thumb (design §7, "The default keys and actions"): the base type of the part's actions, so that the part
/// has one handler for them all.
/// </summary>
public abstract class SliderAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Slider();

    /// <summary>
    /// Initializes a new instance of the <see cref="SliderAction"/> class.
    /// </summary>
    private protected SliderAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract SliderStep Step { get; }
}

/// <summary>
/// What a <see cref="SliderAction"/> does.
/// </summary>
internal enum SliderStep
{
    /// <summary>Moves the value up by a step, down when the slider's direction is reversed.</summary>
    Increase,

    /// <summary>Moves the value down by a step, up when the slider's direction is reversed.</summary>
    Decrease,

    /// <summary>Moves the value up by a large step.</summary>
    IncreaseLarge,

    /// <summary>Moves the value down by a large step.</summary>
    DecreaseLarge,

    /// <summary>Sets the smallest value the thumb can take.</summary>
    ToMinimum,

    /// <summary>Sets the largest value the thumb can take.</summary>
    ToMaximum,
}

/// <summary>
/// The actions of a slider's thumb (design §13.1, "The selection group", "Keys"; §7, "The default keys and actions"). The slider
/// whose thumb has the focus handles them; each change that moves the value ends a change.
/// </summary>
public static class SliderActions
{
    /// <summary>
    /// Moves the value up by a step, or down when the slider's direction is reversed; the default of the right and the up arrow.
    /// </summary>
    [Action("slider::Increase")]
    public sealed class Increase : SliderAction
    {
        /// <inheritdoc/>
        internal override SliderStep Step => SliderStep.Increase;
    }

    /// <summary>
    /// Moves the value down by a step, or up when the slider's direction is reversed; the default of the left and the down arrow.
    /// </summary>
    [Action("slider::Decrease")]
    public sealed class Decrease : SliderAction
    {
        /// <inheritdoc/>
        internal override SliderStep Step => SliderStep.Decrease;
    }

    /// <summary>
    /// Moves the value up by a large step; the default of Page Up.
    /// </summary>
    [Action("slider::IncreaseLarge")]
    public sealed class IncreaseLarge : SliderAction
    {
        /// <inheritdoc/>
        internal override SliderStep Step => SliderStep.IncreaseLarge;
    }

    /// <summary>
    /// Moves the value down by a large step; the default of Page Down.
    /// </summary>
    [Action("slider::DecreaseLarge")]
    public sealed class DecreaseLarge : SliderAction
    {
        /// <inheritdoc/>
        internal override SliderStep Step => SliderStep.DecreaseLarge;
    }

    /// <summary>
    /// Sets the smallest value the thumb can take (a range slider's end thumb: the start's value); the default of Home.
    /// </summary>
    [Action("slider::ToMinimum")]
    public sealed class ToMinimum : SliderAction
    {
        /// <inheritdoc/>
        internal override SliderStep Step => SliderStep.ToMinimum;
    }

    /// <summary>
    /// Sets the largest value the thumb can take (a range slider's start thumb: the end's value); the default of End.
    /// </summary>
    [Action("slider::ToMaximum")]
    public sealed class ToMaximum : SliderAction
    {
        /// <inheritdoc/>
        internal override SliderStep Step => SliderStep.ToMaximum;
    }
}

/// <summary>
/// An action of a dialog's keys (design §13.1, "The dialog and flyout group", "Keys"): the base type of the two, so that the dialog
/// has one handler for both.
/// </summary>
public abstract class DialogAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Dialog();

    /// <summary>
    /// Initializes a new instance of the <see cref="DialogAction"/> class.
    /// </summary>
    private protected DialogAction() { }

    /// <summary>
    /// Gets a value indicating whether the action presses the default button; otherwise the cancel button.
    /// </summary>
    internal abstract bool IsConfirm { get; }
}

/// <summary>
/// The actions of a dialog with a row of buttons (<see cref="Primitive.DialogButtons{T}"/>; design §13.1, "The dialog and flyout
/// group", "Keys"; §7, "The default keys and actions"). The dialog's surface handles them.
/// </summary>
public static class DialogActions
{
    /// <summary>
    /// Presses the default button while it is enabled; the default of Enter in a dialog. It is not taken when the focused node is a
    /// button that takes Enter itself, which then presses itself.
    /// </summary>
    [Action("dialog::Confirm")]
    public sealed class Confirm : DialogAction
    {
        /// <inheritdoc/>
        internal override bool IsConfirm => true;
    }

    /// <summary>
    /// Presses the cancel button, or the only button of the row; with several and no cancel button, does nothing more. The default
    /// of Esc in a dialog.
    /// </summary>
    [Action("dialog::Cancel")]
    public sealed class Cancel : DialogAction
    {
        /// <inheritdoc/>
        internal override bool IsConfirm => false;
    }
}

/// <summary>
/// An action of a calendar's grid (design §13.1, "The date and time group", "Calendar"; §7, "The default keys and actions"): the
/// base type of the part's actions, so that the part has one handler for them all. The grid whose cell has the focus handles them.
/// </summary>
public abstract class CalendarAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Calendar();

    /// <summary>
    /// Initializes a new instance of the <see cref="CalendarAction"/> class.
    /// </summary>
    private protected CalendarAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract CalendarStep Step { get; }

    /// <summary>
    /// Gets a value indicating whether the move makes the range from the range's first day to the cell it reaches, in a calendar
    /// that chooses a range.
    /// </summary>
    internal virtual bool Extends => false;
}

/// <summary>
/// What a <see cref="CalendarAction"/> does.
/// </summary>
internal enum CalendarStep
{
    /// <summary>Focuses the cell before.</summary>
    Previous,

    /// <summary>Focuses the cell after.</summary>
    Next,

    /// <summary>Focuses the cell above.</summary>
    Up,

    /// <summary>Focuses the cell below.</summary>
    Down,

    /// <summary>Focuses the first cell of the week, the year, or the decade.</summary>
    First,

    /// <summary>Focuses the last cell of the week, the year, or the decade.</summary>
    Last,

    /// <summary>Focuses the same cell of the month, the year, or the decade before.</summary>
    PreviousPage,

    /// <summary>Focuses the same cell of the month, the year, or the decade after.</summary>
    NextPage,

    /// <summary>Focuses the same day of the year before.</summary>
    PreviousYear,

    /// <summary>Focuses the same day of the year after.</summary>
    NextYear,

    /// <summary>Goes up to the view above.</summary>
    UpperView,

    /// <summary>Goes down to the view below.</summary>
    LowerView,

    /// <summary>Chooses the focused day, or goes down to the view below.</summary>
    Choose,
}

/// <summary>
/// The actions of a calendar's grid (design §13.1, "The date and time group", "Calendar"). The moves focus a cell and choose
/// nothing; a move with <c>Extend</c> also makes the range, in a calendar that chooses one. A move that leaves the month shown
/// shows the month it reaches, and none goes past the calendar's least or greatest date.
/// </summary>
public static class CalendarActions
{
    /// <summary>
    /// Focuses the day before, the month before in the year view, or the year before in the decade view; the default of the left
    /// arrow, and with <see cref="Extend"/> of Shift and the left arrow.
    /// </summary>
    [Action("calendar::Previous")]
    public sealed class Previous : CalendarAction
    {
        /// <summary>
        /// Gets or sets a value indicating whether the move makes the range from the range's first day to the day it reaches.
        /// </summary>
        public bool Extend { get; set; }

        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.Previous;

        /// <inheritdoc/>
        internal override bool Extends => Extend;
    }

    /// <summary>
    /// Focuses the day after, the month after in the year view, or the year after in the decade view; the default of the right
    /// arrow, and with <see cref="Extend"/> of Shift and the right arrow.
    /// </summary>
    [Action("calendar::Next")]
    public sealed class Next : CalendarAction
    {
        /// <summary>
        /// Gets or sets a value indicating whether the move makes the range from the range's first day to the day it reaches.
        /// </summary>
        public bool Extend { get; set; }

        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.Next;

        /// <inheritdoc/>
        internal override bool Extends => Extend;
    }

    /// <summary>
    /// Focuses the same weekday of the week before, or the cell four before in the year and the decade view; the default of the up
    /// arrow, and with <see cref="Extend"/> of Shift and the up arrow.
    /// </summary>
    [Action("calendar::Up")]
    public sealed class Up : CalendarAction
    {
        /// <summary>
        /// Gets or sets a value indicating whether the move makes the range from the range's first day to the day it reaches.
        /// </summary>
        public bool Extend { get; set; }

        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.Up;

        /// <inheritdoc/>
        internal override bool Extends => Extend;
    }

    /// <summary>
    /// Focuses the same weekday of the week after, or the cell four after in the year and the decade view; the default of the down
    /// arrow, and with <see cref="Extend"/> of Shift and the down arrow.
    /// </summary>
    [Action("calendar::Down")]
    public sealed class Down : CalendarAction
    {
        /// <summary>
        /// Gets or sets a value indicating whether the move makes the range from the range's first day to the day it reaches.
        /// </summary>
        public bool Extend { get; set; }

        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.Down;

        /// <inheritdoc/>
        internal override bool Extends => Extend;
    }

    /// <summary>
    /// Focuses the first day of the week, January in the year view, or the decade's first year in the decade view; the default of
    /// Home, and with <see cref="Extend"/> of Shift and Home.
    /// </summary>
    [Action("calendar::First")]
    public sealed class First : CalendarAction
    {
        /// <summary>
        /// Gets or sets a value indicating whether the move makes the range from the range's first day to the day it reaches.
        /// </summary>
        public bool Extend { get; set; }

        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.First;

        /// <inheritdoc/>
        internal override bool Extends => Extend;
    }

    /// <summary>
    /// Focuses the last day of the week, December in the year view, or the decade's last year in the decade view; the default of
    /// End, and with <see cref="Extend"/> of Shift and End.
    /// </summary>
    [Action("calendar::Last")]
    public sealed class Last : CalendarAction
    {
        /// <summary>
        /// Gets or sets a value indicating whether the move makes the range from the range's first day to the day it reaches.
        /// </summary>
        public bool Extend { get; set; }

        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.Last;

        /// <inheritdoc/>
        internal override bool Extends => Extend;
    }

    /// <summary>
    /// Focuses the same day of the month before (its last day when the month is shorter), the same month of the year before, or the
    /// same year of the decade before; the default of Page Up.
    /// </summary>
    [Action("calendar::PreviousPage")]
    public sealed class PreviousPage : CalendarAction
    {
        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.PreviousPage;
    }

    /// <summary>
    /// Focuses the same day of the month after (its last day when the month is shorter), the same month of the year after, or the
    /// same year of the decade after; the default of Page Down.
    /// </summary>
    [Action("calendar::NextPage")]
    public sealed class NextPage : CalendarAction
    {
        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.NextPage;
    }

    /// <summary>
    /// Focuses the same day of the year before in the month view, and does as <see cref="PreviousPage"/> in the other views; the
    /// default of Shift and Page Up. It makes no range.
    /// </summary>
    [Action("calendar::PreviousYear")]
    public sealed class PreviousYear : CalendarAction
    {
        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.PreviousYear;
    }

    /// <summary>
    /// Focuses the same day of the year after in the month view, and does as <see cref="NextPage"/> in the other views; the default
    /// of Shift and Page Down. It makes no range.
    /// </summary>
    [Action("calendar::NextYear")]
    public sealed class NextYear : CalendarAction
    {
        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.NextYear;
    }

    /// <summary>
    /// Goes up to the year view from the month view, and to the decade view from the year view; the default of Control and the up
    /// arrow.
    /// </summary>
    [Action("calendar::UpperView")]
    public sealed class UpperView : CalendarAction
    {
        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.UpperView;
    }

    /// <summary>
    /// Goes down to the month view of the focused month from the year view, and to the year view of the focused year from the
    /// decade view; in the month view it does nothing. The default of Control and the down arrow.
    /// </summary>
    [Action("calendar::LowerView")]
    public sealed class LowerView : CalendarAction
    {
        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.LowerView;
    }

    /// <summary>
    /// In the month view chooses the focused day: the day, an end of the range, or a day added to or taken from the days chosen,
    /// by the calendar's mode; with <see cref="Extend"/>, the range from its first day to the focused day. A calendar that chooses
    /// nothing, and a disabled day, leave the key to the ancestors. In the year and the decade view it goes down to the view below.
    /// The default of Enter and Space, and with <see cref="Extend"/> of Shift and Enter or Space.
    /// </summary>
    [Action("calendar::Choose")]
    public sealed class Choose : CalendarAction
    {
        /// <summary>
        /// Gets or sets a value indicating whether the day ends the range that starts at the range's first day.
        /// </summary>
        public bool Extend { get; set; }

        /// <inheritdoc/>
        internal override CalendarStep Step => CalendarStep.Choose;

        /// <inheritdoc/>
        internal override bool Extends => Extend;
    }
}

/// <summary>
/// The actions of a number box (design §13.1, "NumberBox", "キー"; §7, "The default keys and actions"). The number box whose field
/// has the focus handles them.
/// </summary>
public static class NumberBoxActions
{
    /// <summary>
    /// Puts the value's text back over text typed and not read yet; with none, the key goes on. The default of Esc.
    /// </summary>
    [Action("numberbox::Revert")]
    public sealed class Revert : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.NumberBox();
    }
}

/// <summary>
/// The actions of an editable label (design §13.1, "文字の入力の組", "その場で編集できるラベル"; §7, "The default keys and actions").
/// The label's button handles <see cref="Edit"/> while it has the focus, and its field handles <see cref="Cancel"/> while the label is
/// being edited.
/// </summary>
public static class EditableLabelActions
{
    /// <summary>
    /// Starts editing the label, as Enter and a press do. The default of F2, Windows' key for renaming the selected item.
    /// </summary>
    [Action("editablelabel::Edit")]
    public sealed class Edit : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.EditableLabel();
    }

    /// <summary>
    /// Ends editing the label without writing the text; while text is being composed, the key goes on to the input method. The
    /// default of Esc.
    /// </summary>
    [Action("editablelabel::Cancel")]
    public sealed class Cancel : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.EditableLabel();
    }
}

/// <summary>
/// The actions of a password field (design §13.1, "パスワードの欄"; §7, "The default keys and actions"). The password field whose
/// field has the focus handles them.
/// </summary>
public static class PasswordFieldActions
{
    /// <summary>
    /// Shows the text or hides it again, as the field's button does, when the button may show; otherwise the key goes on. The
    /// default of Alt+F8.
    /// </summary>
    [Action("password::ToggleReveal")]
    public sealed class ToggleReveal : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.PasswordField();
    }
}

/// <summary>
/// The actions of a search field (design §13.1, "検索の欄"; §7, "The default keys and actions"). The search field whose field has the
/// focus handles them.
/// </summary>
public static class SearchFieldActions
{
    /// <summary>
    /// Empties the text, as the field's button does; with no text, the key goes on. The default of Esc while no candidate list
    /// attached to the field shows candidates.
    /// </summary>
    [Action("search::Clear")]
    public sealed class Clear : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.SearchField();
    }
}

/// <summary>
/// The actions of a token field (design §13.1, "文字の入力の組", "チップの消し方", "チップのキーと a11y"; §7, "The default keys and
/// actions"). The field's text field handles <see cref="FocusLastChip"/> and <see cref="Commit"/>; its row of chips handles the
/// others, from the focused chip.
/// </summary>
public static class TokenFieldActions
{
    /// <summary>
    /// Moves the focus to the last chip while the caret is at the start of the text with no selection (for Left in a text read right
    /// to left, at its end, which is beside the chips); otherwise does what the key does in a text field (Backspace deletes, Left
    /// moves). The default of Backspace and Left in the token field's text field.
    /// </summary>
    [Action("tokenfield::FocusLastChip")]
    public sealed class FocusLastChip : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.TokenField();

        /// <summary>
        /// Gets or sets a value indicating whether the key deletes when the caret is not at the start (Backspace), rather than moves
        /// (Left).
        /// </summary>
        public bool Deletes { get; set; }
    }

    /// <summary>
    /// Makes a chip of the text with <see cref="TokenFieldOptions{T}.FromText"/> and empties the text; with no value made, the field's
    /// submit runs (<see cref="TextActions.Submit"/>). The default of Enter while no candidate is shown.
    /// </summary>
    [Action("tokenfield::Commit")]
    public sealed class Commit : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.TokenField();
    }

    /// <summary>
    /// Moves the focus to the chip before the focused one, stopping at the first; the default of Left and Up on a chip.
    /// </summary>
    [Action("tokenfield::FocusPrevious")]
    public sealed class FocusPrevious : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.TokenField();
    }

    /// <summary>
    /// Moves the focus to the chip after the focused one; from the last, to the text field. The default of Right and Down on a chip.
    /// </summary>
    [Action("tokenfield::FocusNext")]
    public sealed class FocusNext : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.TokenField();
    }

    /// <summary>
    /// Removes the focused chip's value and moves the focus to the next chip, the previous chip, or the text field, the first there
    /// is; the default of Backspace and Delete on a chip.
    /// </summary>
    [Action("tokenfield::Remove")]
    public sealed class Remove : IAction
    {
        /// <inheritdoc/>
        static void IAction.RegisterGroup() => PrimitiveGroups.TokenField();
    }
}

/// <summary>
/// An action of a color area (design §13.1, "選ぶ組の残り", "色の選択"; §7, "The default keys and actions"): the base type of the part's
/// actions, so that the part has one handler for them all.
/// </summary>
public abstract class ColorAreaAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.ColorArea();

    /// <summary>
    /// Initializes a new instance of the <see cref="ColorAreaAction"/> class.
    /// </summary>
    private protected ColorAreaAction() { }

    /// <summary>
    /// Gets or sets a value indicating whether the move is the large one, 10 percent, as with Control; otherwise 1 percent.
    /// </summary>
    public bool Large { get; set; }

    /// <summary>
    /// Gets the direction of the move along the saturation: -1, 0, or 1.
    /// </summary>
    internal abstract int Saturation { get; }

    /// <summary>
    /// Gets the direction of the move along the value: -1, 0, or 1.
    /// </summary>
    internal abstract int Value { get; }

    /// <summary>
    /// Gets a value indicating whether the move goes to the edge in its direction, as Home and End do on a slider.
    /// </summary>
    internal virtual bool ToEdge => false;
}

/// <summary>
/// The actions of a color area (design §13.1, "選ぶ組の残り", "色の選択"; §7, "The default keys and actions"). The area stops at its
/// edges.
/// </summary>
public static class ColorAreaActions
{
    /// <summary>
    /// Lowers the saturation; the default of the left arrow, and with Control the large move.
    /// </summary>
    [Action("colorarea::Left")]
    public sealed class Left : ColorAreaAction
    {
        /// <inheritdoc/>
        internal override int Saturation => -1;

        /// <inheritdoc/>
        internal override int Value => 0;
    }

    /// <summary>
    /// Raises the saturation; the default of the right arrow, and with Control the large move.
    /// </summary>
    [Action("colorarea::Right")]
    public sealed class Right : ColorAreaAction
    {
        /// <inheritdoc/>
        internal override int Saturation => 1;

        /// <inheritdoc/>
        internal override int Value => 0;
    }

    /// <summary>
    /// Raises the value; the default of the up arrow, and with Control the large move.
    /// </summary>
    [Action("colorarea::Up")]
    public sealed class Up : ColorAreaAction
    {
        /// <inheritdoc/>
        internal override int Saturation => 0;

        /// <inheritdoc/>
        internal override int Value => 1;
    }

    /// <summary>
    /// Lowers the value; the default of the down arrow, and with Control the large move.
    /// </summary>
    [Action("colorarea::Down")]
    public sealed class Down : ColorAreaAction
    {
        /// <inheritdoc/>
        internal override int Saturation => 0;

        /// <inheritdoc/>
        internal override int Value => -1;
    }

    /// <summary>
    /// Takes the saturation to 0, the area's left edge, and keeps the value; the default of Home, as on a slider.
    /// <see cref="ColorAreaAction.Large"/> does not change it.
    /// </summary>
    [Action("colorarea::Home")]
    public sealed class Home : ColorAreaAction
    {
        /// <inheritdoc/>
        internal override int Saturation => -1;

        /// <inheritdoc/>
        internal override int Value => 0;

        /// <inheritdoc/>
        internal override bool ToEdge => true;
    }

    /// <summary>
    /// Takes the saturation to 1, the area's right edge, and keeps the value; the default of End, as on a slider.
    /// <see cref="ColorAreaAction.Large"/> does not change it.
    /// </summary>
    [Action("colorarea::End")]
    public sealed class End : ColorAreaAction
    {
        /// <inheritdoc/>
        internal override int Saturation => 1;

        /// <inheritdoc/>
        internal override int Value => 0;

        /// <inheritdoc/>
        internal override bool ToEdge => true;
    }
}

/// <summary>
/// The actions a part that edits sends to the fields inside it (design §13.1, "編集できる表", "確定の前に読む"); none has a name or a
/// key.
/// </summary>
internal static class EditorActions
{
    /// <summary>
    /// Asks the field the route starts from, and the fields around it, to read the text typed and not read yet, as the focus leaving
    /// would: a data grid sends it before it commits its editing, so that the text a number box, a date picker, or a date and time
    /// field holds is not lost on Tab or a press elsewhere. A field that reads lets the action go on, for the field around it.
    /// </summary>
    internal sealed class ReadInput : IAction;
}
