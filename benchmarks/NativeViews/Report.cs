using System.Globalization;
using System.Text;

namespace NativeViews;

/// <summary>
/// Writes one line per fact to standard output as "name key=value key=value", and keeps a summary of the lines for the
/// end of the part. Numbers use the invariant culture.
/// </summary>
internal static class Report
{
    public static void Line(string name, params (string Key, object? Value)[] values)
    {
        var text = new StringBuilder(name);
        foreach ((string key, object? value) in values)
        {
            text.Append(' ').Append(key).Append('=').Append(Format(value));
        }

        Console.WriteLine(text.ToString());
    }

    /// <summary>The median and the largest of a set of samples, or -1 when there are none.</summary>
    public static (double Median, double Max) Spread(List<double> samples)
    {
        if (samples.Count == 0)
        {
            return (-1, -1);
        }

        var sorted = samples.ToArray();
        Array.Sort(sorted);
        return (sorted[sorted.Length / 2], sorted[^1]);
    }

    private static string Format(object? value) =>
        value switch
        {
            null => "null",
            double d => d.ToString("0.###", CultureInfo.InvariantCulture),
            float f => f.ToString("0.###", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            string s when s.Contains(' ') => '"' + s + '"',
            _ => value.ToString() ?? "",
        };
}
