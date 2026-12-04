using System.Globalization;
using System.Text.RegularExpressions;

namespace XylemUI.Tools.CldrTableGen;

/// <summary>
/// Derives, from the rules of a set, the numbers that reach each of its categories (design §4.11, "区分に届く値"), so that the message
/// generator knows when the <c>=N</c> of a plural take all of them. The samples are not read: they are not a full list.
/// </summary>
/// <remarks>
/// A whole number enters a rule through comparisons of n or i with literals, plain or modulo a literal. Above the greatest literal (M)
/// every plain comparison has a constant result, and the moduli repeat with their least common multiple (P). A category is therefore
/// finite exactly when no number of M + 1 to M + P reaches it, and then its numbers are all at most M. The fraction of a number shown
/// enters through v, w, f, and t, and makes n equal to no whole number; so one fraction stands for every fraction that gives the
/// relations of v, w, f, and t the same results.
/// </remarks>
internal static partial class PluralReach
{
    /// <summary>
    /// The most fraction digits a locale's decimal format shows, which <c>DecimalFormat.Round</c> rounds a decimal to.
    /// </summary>
    private const int FractionDigits = 3;

    /// <summary>
    /// Returns the numbers that reach each category of a set but other, as the table writes them: for each category, the whole numbers
    /// (joined by commas, <c>*</c> when there is no last one, empty when there is none), a slash, and the greatest decimal shown
    /// (<c>*</c> when there is no greatest). The categories are in the rules' order, joined by spaces.
    /// </summary>
    /// <param name="set">The set.</param>
    /// <returns>The text; empty for a set that selects other alone.</returns>
    public static string Of(PluralRuleSet set)
    {
        Relation[][][] rules = [.. set.Rules.Select(rule => Read(rule.Condition))];
        Relation[] all = [.. rules.SelectMany(rule => rule).SelectMany(and => and)];
        long literal = 0;
        long period = 1;
        foreach (Relation relation in all)
        {
            literal = Math.Max(literal, relation.Ranges.Max(range => range.High));
            if (relation.Modulus != 0)
            {
                period = checked(period / Gcd(period, relation.Modulus) * relation.Modulus);
            }
        }

        var whole = new SortedSet<long>[rules.Length];
        decimal?[] greatest = new decimal?[rules.Length];
        bool[] wholeEndless = new bool[rules.Length];
        bool[] decimalEndless = new bool[rules.Length];
        for (int i = 0; i < rules.Length; i++)
        {
            whole[i] = [];
        }

        List<Number> fractions = Fractions(all);
        for (long integer = 0; integer <= literal + period; integer++)
        {
            foreach (Number fraction in fractions)
            {
                Number number = fraction with { Integer = integer };
                int category = Array.FindIndex(rules, rule => Holds(rule, number));
                if (category < 0)
                {
                    continue;
                }

                if (integer > literal)
                {
                    decimalEndless[category] = true;
                    wholeEndless[category] |= number.Digits == 0;
                    continue;
                }

                greatest[category] = Math.Max(greatest[category] ?? 0, integer + Value(number));
                if (number.Digits == 0)
                {
                    _ = whole[category].Add(integer);
                }
            }
        }

        return string.Join(
            " ",
            rules.Select(
                (_, i) =>
                    (wholeEndless[i] ? "*" : string.Join(",", whole[i].Select(n => n.ToString(CultureInfo.InvariantCulture))))
                    + "/"
                    + (
                        decimalEndless[i]
                            ? "*"
                            : greatest[i]?.ToString(CultureInfo.InvariantCulture)
                                ?? throw new InvalidDataException("No number reaches a category of " + set.Method + ".")
                    )
            )
        );
    }

    // No fraction, and the greatest of the fractions that give the relations the same results, without trailing zeros, which the
    // decimal formats do not show.
    private static List<Number> Fractions(Relation[] all)
    {
        Relation[] read = [.. all.Where(relation => relation.Operand is not 'i' and not 'n')];
        var byResults = new SortedDictionary<string, Number>(StringComparer.Ordinal);
        int power = 1;
        for (int digits = 1; digits <= FractionDigits; digits++)
        {
            power *= 10;
            for (int fraction = 1; fraction < power; fraction++)
            {
                if (fraction % 10 == 0)
                {
                    continue;
                }

                var number = new Number(0, fraction, digits);
                string results = string.Concat(read.Select(relation => Holds(relation, number) ? '1' : '0'));
                if (!byResults.TryGetValue(results, out Number known) || Value(number) > Value(known))
                {
                    byResults[results] = number;
                }
            }
        }

        return [new Number(0, 0, 0), .. byResults.Values];
    }

    private static decimal Value(Number number) => new(number.Fraction, 0, 0, false, (byte)number.Digits);

    private static bool Holds(Relation[][] rule, Number number)
    {
        foreach (Relation[] and in rule)
        {
            if (Array.TrueForAll(and, relation => Holds(relation, number)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Holds(Relation relation, Number number)
    {
        // A number with a fraction is equal to no whole number, modulo a whole number or not.
        bool inside = false;
        if (relation.Operand != 'n' || number.Digits == 0)
        {
            long value = relation.Operand switch
            {
                'n' or 'i' => number.Integer,
                'v' or 'w' => number.Digits,
                'f' or 't' => number.Fraction,

                // c, or e, its older name: PluralRules passes a number written in full, whose exponent is 0.
                _ => 0,
            };
            value = relation.Modulus == 0 ? value : value % relation.Modulus;
            foreach ((long low, long high) in relation.Ranges)
            {
                inside |= value >= low && value <= high;
            }
        }

        return inside == relation.Equal;
    }

    // The condition's alternatives, each the relations that hold together. PluralRuleCompiler has checked the syntax.
    private static Relation[][] Read(string condition) =>
        [.. condition.Split(" or ").Select(static and => and.Split(" and ").Select(ReadRelation).ToArray())];

    private static Relation ReadRelation(string text)
    {
        Match match = RelationPattern().Match(text.Replace(" ", string.Empty, StringComparison.Ordinal));
        if (!match.Success)
        {
            throw new InvalidDataException("The plural relation \"" + text + "\" is not in the syntax the tool reads.");
        }

        (long Low, long High)[] ranges = [.. match.Groups[4].Value.Split(',').Select(ReadRange)];
        long modulus = match.Groups[2].Success ? long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        return new Relation(match.Groups[1].Value[0], modulus, match.Groups[3].Value == "=", ranges);
    }

    private static (long Low, long High) ReadRange(string range)
    {
        string[] ends = range.Split("..");
        return (long.Parse(ends[0], CultureInfo.InvariantCulture), long.Parse(ends[^1], CultureInfo.InvariantCulture));
    }

    private static long Gcd(long left, long right) => right == 0 ? left : Gcd(right, left % right);

    [GeneratedRegex(@"^([nivwftce])(?:%([0-9]+))?(!?=)([0-9]+(?:\.\.[0-9]+)?(?:,[0-9]+(?:\.\.[0-9]+)?)*)$")]
    private static partial Regex RelationPattern();

    private sealed record Relation(char Operand, long Modulus, bool Equal, (long Low, long High)[] Ranges);

    private readonly record struct Number(long Integer, int Fraction, int Digits);
}
