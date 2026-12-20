using System.Globalization;

namespace XylemUI.Primitives.Tests;

// The expressions of a number box apart from its nodes (row B9, design §13.1, "文字の入力の組", "NumberBox", "式"): WinUI's
// NumberBoxParser's tokens, precedence, and computation, with each number read by the box's own parsing (here the invariant
// culture's).
public sealed class NumberBoxExpressionTests
{
    /// <summary>
    /// The four operations, powers, and parentheses compute with WinUI's precedence: the operators of one level apply from the
    /// left, powers among them; a minus sign where a number is expected belongs to the number; spaces are skipped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The invariant culture's reading of a number.
    ///
    /// Steps:
    /// - Compute each text.
    ///
    /// Expected:
    /// - The value of the row.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="expected">The value.</param>
    [Theory]
    [InlineData("5", 5)]
    [InlineData("1+2*3", 7)]
    [InlineData("(1+2)*3", 9)]
    [InlineData("10-4-3", 3)]
    [InlineData("12/3/2", 2)]
    [InlineData("2^3^2", 64)]
    [InlineData("2*3^2", 18)]
    [InlineData(" 1 + 2 ", 3)]
    [InlineData("-3*-2", 6)]
    [InlineData("1.5*2", 3)]
    [InlineData("((2))", 2)]
    public void Compute_Operations_FollowThePrecedence(string text, double expected)
    {
        Assert.Equal(expected, NumberBoxExpression.Compute(text, Invariant));
    }

    /// <summary>
    /// Text that is no expression, a division by 0, and a value that is not finite are none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The invariant culture's reading of a number.
    ///
    /// Steps:
    /// - Compute each text.
    ///
    /// Expected:
    /// - None for each.
    /// </remarks>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1+")]
    [InlineData("*2")]
    [InlineData("(1+2")]
    [InlineData("1+2)")]
    [InlineData("1 2")]
    [InlineData("4/0")]
    [InlineData("1/(2-2)")]
    [InlineData("10^400")]
    [InlineData("1%2")]
    public void Compute_NoExpression_IsNone(string text)
    {
        Assert.Null(NumberBoxExpression.Compute(text, Invariant));
    }

    /// <summary>
    /// Each number goes to the box's reading whole: a number with group separators and a symbol is one token.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A reading that takes "$1,000" as 1000 and nothing else.
    ///
    /// Steps:
    /// - Compute "$1,000*2" and "$1,000*x".
    ///
    /// Expected:
    /// - 2000, and none: x is no number.
    /// </remarks>
    [Fact]
    public void Compute_ReadsEachNumberWithTheBoxsReading()
    {
        static double? Dollars(ReadOnlySpan<char> text) =>
            text.SequenceEqual("$1,000") ? 1000
            : text.SequenceEqual("2") ? 2
            : null;

        Assert.Equal(2000, NumberBoxExpression.Compute("$1,000*2", Dollars));
        Assert.Null(NumberBoxExpression.Compute("$1,000*x", Dollars));
    }

    private static double? Invariant(ReadOnlySpan<char> text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;
}
