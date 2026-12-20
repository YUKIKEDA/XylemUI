namespace XylemUI.Primitives;

/// <summary>
/// What a theme runs to give a text field its look (design §13.1, "文字の入力の組", "テーマ"): the field puts itself in its frame, the
/// row that holds the frames before and after the text, also when it has neither, and hands the theme the row, the field's
/// focusable node, and the placeholder. The theme draws the box on the row and spaces the text inside the field.
/// </summary>
/// <param name="frame">The row that is the field's box.</param>
/// <param name="field">The field's focusable node inside the row.</param>
/// <param name="placeholder">The placeholder's text, or <c>default</c> for a field with none.</param>
internal delegate void TextFieldDress(Element frame, Element field, Element placeholder);
