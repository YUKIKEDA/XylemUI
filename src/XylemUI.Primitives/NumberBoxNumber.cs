using System.Globalization;
using System.Numerics;

namespace XylemUI.Primitives;

/// <summary>
/// The arithmetic a number box does on its number type (design §13.1, "NumberBox", "decimal の値"): a struct type argument of the box's
/// state, whose static members each instantiation calls directly.
/// </summary>
/// <typeparam name="TNumber">The number type of the box's value.</typeparam>
internal interface INumberBoxNumber<TNumber>
    where TNumber : struct, INumber<TNumber>
{
    /// <summary>
    /// Gets the most fraction digits a box that shows every digit writes; above 15, a box does not round.
    /// </summary>
    static abstract int AllDigits { get; }

    /// <summary>
    /// Gets the smallest number, the start of a box with no minimum.
    /// </summary>
    static abstract TNumber MinValue { get; }

    /// <summary>
    /// Gets the largest number, the end of a box with no maximum.
    /// </summary>
    static abstract TNumber MaxValue { get; }

    /// <summary>
    /// Gets the number of a double of the options (the range and the steps).
    /// </summary>
    /// <param name="number">The double.</param>
    /// <returns>The number.</returns>
    static abstract TNumber FromDouble(double number);

    /// <summary>
    /// Gets the double of a number, for assistive technology's range and for an expression.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The double.</returns>
    static abstract double ToDouble(TNumber number);

    /// <summary>
    /// Rounds half away from zero to a number of fraction digits; above 15, gives the number as it is.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="digits">The fraction digits.</param>
    /// <returns>The rounded number.</returns>
    static abstract TNumber Round(TNumber number, int digits);

    /// <summary>
    /// Reads a finite number from text.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="text">The text.</param>
    /// <param name="number">The number read.</param>
    /// <returns>Whether the text is a finite number.</returns>
    static abstract bool TryParse(NumberFormatter format, ReadOnlySpan<char> text, out TNumber number);

    /// <summary>
    /// Writes a number as text.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="number">The number.</param>
    /// <returns>The text.</returns>
    static abstract string Format(NumberFormatter format, TNumber number);
}

/// <summary>
/// A double box's arithmetic: what the box did before it held a decimal.
/// </summary>
internal readonly struct DoubleNumber : INumberBoxNumber<double>
{
    /// <inheritdoc/>
    /// <remarks>340 fraction digits write the smallest double.</remarks>
    public static int AllDigits => 340;

    /// <inheritdoc/>
    public static double MinValue => double.MinValue;

    /// <inheritdoc/>
    public static double MaxValue => double.MaxValue;

    /// <inheritdoc/>
    public static double FromDouble(double number) => number;

    /// <inheritdoc/>
    public static double ToDouble(double number) => number;

    /// <inheritdoc/>
    public static double Round(double number, int digits) => digits <= 15 ? Math.Round(number, digits, MidpointRounding.AwayFromZero) : number;

    /// <inheritdoc/>
    public static bool TryParse(NumberFormatter format, ReadOnlySpan<char> text, out double number) =>
        format.TryParse(text, out number) && double.IsFinite(number);

    /// <inheritdoc/>
    public static string Format(NumberFormatter format, double number) => format.Format(number);
}

/// <summary>
/// A decimal box's arithmetic: every digit a decimal holds is read, kept, and written.
/// </summary>
internal readonly struct DecimalNumber : INumberBoxNumber<decimal>
{
    /// <inheritdoc/>
    /// <remarks>A decimal has at most 28 fraction digits.</remarks>
    public static int AllDigits => 28;

    /// <inheritdoc/>
    public static decimal MinValue => decimal.MinValue;

    /// <inheritdoc/>
    public static decimal MaxValue => decimal.MaxValue;

    /// <inheritdoc/>
    /// <remarks>A double beyond a decimal's range is taken as its end; within it, as the decimal of its shortest text, so that a step
    /// of 0.1 is 0.1.</remarks>
    public static decimal FromDouble(double number) =>
        number >= (double)decimal.MaxValue ? decimal.MaxValue
        : number <= (double)decimal.MinValue ? decimal.MinValue
        : Shortest(number);

    /// <inheritdoc/>
    public static double ToDouble(decimal number) => (double)number;

    /// <inheritdoc/>
    public static decimal Round(decimal number, int digits) => digits <= 15 ? decimal.Round(number, digits, MidpointRounding.AwayFromZero) : number;

    /// <inheritdoc/>
    public static bool TryParse(NumberFormatter format, ReadOnlySpan<char> text, out decimal number) => format.TryParse(text, out number);

    /// <inheritdoc/>
    public static string Format(NumberFormatter format, decimal number) => format.Format(number);

    private static decimal Shortest(double number)
    {
        Span<char> text = stackalloc char[32];
        _ = number.TryFormat(text, out int written, default, CultureInfo.InvariantCulture);
        return decimal.Parse(text[..written], NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
