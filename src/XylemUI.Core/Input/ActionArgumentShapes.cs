using System.Globalization;

namespace XylemUI;

/// <summary>
/// Reads the shapes of the arguments the table of names holds for the actions of parts not made yet (design §7, "引数の打ち間違い"):
/// <c>name:kind</c> separated by commas, where a kind is <c>int</c>, <c>long</c>, <c>float</c>, <c>double</c>, <c>bool</c>,
/// <c>string</c>, or <c>enum=A|B</c> with the enum's members. A value is checked as the generated setter reads it.
/// </summary>
internal static class ActionArgumentShapes
{
    /// <summary>
    /// Returns whether an action of a shape has an argument of a name, compared without case, that takes a value.
    /// </summary>
    /// <param name="shape">The shape; <see langword="null"/> for an action with no argument.</param>
    /// <param name="name">The argument's name.</param>
    /// <param name="value">The value, as text.</param>
    /// <returns>Whether the argument is the action's and the value is of its kind.</returns>
    public static bool Takes(string? shape, string name, string value)
    {
        if (shape is null)
        {
            return false;
        }

        foreach (Range part in shape.AsSpan().Split(','))
        {
            ReadOnlySpan<char> argument = shape.AsSpan(part);
            int colon = argument.IndexOf(':');
            if (colon < 0 || !argument[..colon].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return Fits(argument[(colon + 1)..], value);
        }

        return false;
    }

    private static bool Fits(ReadOnlySpan<char> kind, string value)
    {
        const string Enum = "enum=";
        if (kind.StartsWith(Enum, StringComparison.Ordinal))
        {
            ReadOnlySpan<char> members = kind[Enum.Length..];
            foreach (Range member in members.Split('|'))
            {
                if (!members[member].IsEmpty && members[member].Equals(value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        return kind switch
        {
            "int" => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
            "long" => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
            "float" => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
            "double" => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
            "bool" => bool.TryParse(value, out _),
            "string" => true,
            _ => false,
        };
    }
}
