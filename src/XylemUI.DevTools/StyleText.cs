using System.Globalization;

namespace XylemUI;

/// <summary>
/// The text of a value that the developer tools try, split at its commas as a call's arguments are (design §12.6, "動いているアプリの値を変えて
/// 試す"). It reads them with the checks the chain's methods make.
/// </summary>
internal sealed class StyleText
{
    private readonly string _name;
    private readonly string _text;
    private readonly string[] _parts;

    /// <summary>
    /// Initializes a new instance of the <see cref="StyleText"/> class.
    /// </summary>
    /// <param name="name">The value's name, for the errors.</param>
    /// <param name="text">The text.</param>
    public StyleText(string name, string text)
    {
        _name = name;
        _text = text;
        _parts = text.Split(',', StringSplitOptions.TrimEntries);
    }

    /// <summary>
    /// Gets the number of its parts.
    /// </summary>
    public int Count => _parts.Length;

    /// <summary>
    /// Gets a value indicating whether it is <c>null</c>: what a method that takes no value is given.
    /// </summary>
    public bool IsNull => string.Equals(_text.Trim(), "null", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Returns a color as the tools write one.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <returns><c>#RRGGBB</c>, or <c>#RRGGBBAA</c> for one that is not opaque.</returns>
    public static string Of(Color color) =>
        color.A == 255
            ? string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}")
            : string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}");

    /// <summary>
    /// Returns a number as the tools write one.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The text.</returns>
    public static string Of(float value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Returns the values of a box's four sides as the chain's methods take them: one for equal sides, two for the horizontal and the
    /// vertical ones, or four.
    /// </summary>
    /// <param name="left">The left side.</param>
    /// <param name="top">The top side.</param>
    /// <param name="right">The right side.</param>
    /// <param name="bottom">The bottom side.</param>
    /// <returns>The text.</returns>
    public static string OfSides(string left, string top, string right, string bottom) =>
        left != right || top != bottom ? string.Join(", ", left, top, right, bottom)
        : left != top ? left + ", " + top
        : left;

    /// <summary>
    /// Returns what a text that is no value of its kind fails with.
    /// </summary>
    /// <param name="wanted">What the value is.</param>
    /// <returns>The error.</returns>
    public DevToolsException Wrong(string wanted) => new(DevToolsError.BadRequest, _name + " is " + wanted + ", not \"" + _text + "\".");

    /// <summary>
    /// Checks the number of parts.
    /// </summary>
    /// <param name="wanted">What the value is.</param>
    /// <param name="counts">The numbers there may be.</param>
    /// <exception cref="DevToolsException">There is another number of them.</exception>
    public void CheckCount(string wanted, params ReadOnlySpan<int> counts)
    {
        if (!counts.Contains(Count))
        {
            throw Wrong(wanted);
        }
    }

    /// <summary>
    /// Reads a part that is a number.
    /// </summary>
    /// <param name="index">The part's place.</param>
    /// <param name="wanted">What the value is.</param>
    /// <param name="min">The least number.</param>
    /// <param name="max">The greatest number.</param>
    /// <returns>The number.</returns>
    /// <exception cref="DevToolsException">It is no finite number, or out of the range.</exception>
    public float Number(int index, string wanted, float min = 0, float max = float.MaxValue) =>
        float.TryParse(_parts[index], NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
        && float.IsFinite(value)
        && value >= min
        && value <= max
            ? value
            : throw Wrong(wanted);

    /// <summary>
    /// Reads a part that is a color.
    /// </summary>
    /// <param name="index">The part's place.</param>
    /// <param name="wanted">What the value is.</param>
    /// <returns>The color.</returns>
    /// <exception cref="DevToolsException">It is not <c>#RRGGBB</c> or <c>#RRGGBBAA</c>.</exception>
    public Color Color(int index, string wanted)
    {
        string part = _parts[index];
        if (
            part.Length is not (7 or 9)
            || part[0] != '#'
            || !uint.TryParse(part.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value)
        )
        {
            throw Wrong(wanted);
        }

        return part.Length == 7 ? XylemUI.Color.FromRgb(value) : new Color((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    /// <summary>
    /// Reads a part that is the name of an enum's value, in any case.
    /// </summary>
    /// <typeparam name="T">The enum.</typeparam>
    /// <param name="index">The part's place.</param>
    /// <returns>The value.</returns>
    /// <exception cref="DevToolsException">The enum has no such name.</exception>
    public T Name<T>(int index)
        where T : struct, Enum
    {
        // Enum.TryParse also takes a number, which is no name.
        string part = _parts[index];
        return Enum.TryParse(part, ignoreCase: true, out T value) && string.Equals(value.ToString(), part, StringComparison.OrdinalIgnoreCase)
            ? value
            : throw Wrong("one of " + string.Join(", ", Enum.GetNames<T>()));
    }

    /// <summary>
    /// Returns all parts as the arguments of a call that takes numbers.
    /// </summary>
    /// <param name="from">The first part.</param>
    /// <returns>The code.</returns>
    public string Numbers(int from = 0) => string.Join(", ", _parts.Skip(from).Select(NumberCode));

    /// <summary>
    /// Returns a part as the code of a number.
    /// </summary>
    /// <param name="index">The part's place.</param>
    /// <returns>The code.</returns>
    public string NumberCode(int index) => NumberCode(_parts[index]);

    /// <summary>
    /// Returns a part as the code of a color.
    /// </summary>
    /// <param name="index">The part's place.</param>
    /// <returns>The code.</returns>
    public string ColorCode(int index)
    {
        Color color = Color(index, "a color");
        return color.A == 255
            ? string.Create(CultureInfo.InvariantCulture, $"Color.FromRgb(0x{color.R:X2}{color.G:X2}{color.B:X2})")
            : string.Create(CultureInfo.InvariantCulture, $"new Color(0x{color.R:X2}, 0x{color.G:X2}, 0x{color.B:X2}, 0x{color.A:X2})");
    }

    /// <summary>
    /// Returns a part as it is.
    /// </summary>
    /// <param name="index">The part's place.</param>
    /// <returns>The text.</returns>
    public string Part(int index) => _parts[index];

    private static string NumberCode(string part) =>
        part.Contains('.', StringComparison.Ordinal) || part.Contains('E', StringComparison.OrdinalIgnoreCase) ? part + "f" : part;
}
