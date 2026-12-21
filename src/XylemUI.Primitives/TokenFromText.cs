namespace XylemUI.Primitives;

/// <summary>
/// Makes a chip's value from text the user typed (design §13.1, "文字の入力の組", "候補に無い文字"), in the form of
/// <see cref="int.TryParse(string?, out int)"/>.
/// </summary>
/// <typeparam name="T">The type of a value.</typeparam>
/// <param name="text">The text, with the white space at its ends taken away; not empty.</param>
/// <param name="value">The value, when the text makes one.</param>
/// <returns>Whether the text makes a value: <see langword="false"/> leaves the text in the field.</returns>
public delegate bool TokenFromText<T>(string text, out T value);
