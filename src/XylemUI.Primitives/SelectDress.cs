namespace XylemUI.Primitives;

/// <summary>
/// What a theme runs to give a select's box its look (design §13.1, "Fluent の Select"): the select puts the value and what comes
/// after it in a row, which is its focusable box, and hands the theme the row, the value's part, the placeholder, and whether the
/// list is open, while the focus is in the list and not in the box.
/// </summary>
/// <param name="box">The row that is the select's box.</param>
/// <param name="content">The part of the row that shows the value or the placeholder.</param>
/// <param name="placeholder">The placeholder's text, or <c>default</c> for a select with none.</param>
/// <param name="open">Whether the list is open.</param>
internal delegate void SelectDress(Element box, Element content, Element placeholder, Signal<bool> open);

/// <summary>
/// What a theme runs to make a row of a select's open list from the look the app made of its option.
/// </summary>
/// <param name="content">The option's look.</param>
/// <param name="chosen">Whether the option is the value the list opened with.</param>
/// <param name="enabled">Whether the option can be chosen.</param>
/// <returns>The row, which the select makes focusable.</returns>
internal delegate Element SelectRowDress(Element content, bool chosen, bool enabled);
