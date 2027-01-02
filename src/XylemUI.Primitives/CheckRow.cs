namespace XylemUI.Primitives;

/// <content>
/// The row with a check or a switch (design §13.1, "The list and data group", "Rows with a check or a switch").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a row with a check or a switch (design §13.1, "Rows with a check or a switch"): the row itself is the part, which takes the
    /// focus, stops Tab once, and turns the value at a press anywhere on it and at Space. A check box's row is a
    /// <see cref="Checkbox(Element, Signal{bool})"/>: Enter goes on to its ancestors, and the plus and the minus keys check and uncheck
    /// it. A switch's row (<see cref="CheckRowOptions.IsSwitch"/>) is a <see cref="Switch(Element, Signal{bool}, Action?)"/>: Enter
    /// turns it too. While the value is <see langword="true"/>, the row has the checked pseudo-state
    /// (<see cref="ElementExtensions.Checked"/>). The check is the app's data, apart from any selection of a list the row is in. It has
    /// no look: the content holds the title, the description, and the mark.
    /// </summary>
    /// <param name="isChecked">Whether it is checked, or on, written both ways.</param>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="options">Whether the row is a switch; a check box when <see langword="null"/>.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
    public static Element CheckRow(Signal<bool> isChecked, Element content, CheckRowOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        return options?.IsSwitch == true ? Switch(content, isChecked) : Checkbox(content, isChecked);
    }
}
