using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace TitleBarSpike;

// One JSON object a line, to the console and to the log file. Lines are written outside the measured windows only.
internal static class Log
{
    private static readonly long Start = Stopwatch.GetTimestamp();
    private static StreamWriter? _file;

    public static string? FilePath { get; private set; }

    public static void Open(string path)
    {
        _file = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
        FilePath = Path.GetFullPath(path);
    }

    public static void Close()
    {
        _file?.Dispose();
        _file = null;
    }

    public static double ElapsedMs() => Stopwatch.GetElapsedTime(Start).TotalMilliseconds;

    public static double TicksToMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    public static double TicksToNs(long ticks) => ticks * 1_000_000_000.0 / Stopwatch.Frequency;

    public static void Line(string json)
    {
        Console.Out.WriteLine(json);
        _file?.WriteLine(json);
    }

    public static string Num(double value) =>
        double.IsFinite(value) ? value.ToString("0.###", CultureInfo.InvariantCulture) : "null";

    public static string Num(long value) => value.ToString(CultureInfo.InvariantCulture);
}

// A JSON line under construction: {"t_ms":...,"event":"...", ...}.
internal sealed class JsonLine
{
    private readonly StringBuilder _builder = new();

    public JsonLine(string name)
    {
        _builder.Append("{\"t_ms\":").Append(Log.Num(Log.ElapsedMs())).Append(",\"event\":\"").Append(name).Append('"');
    }

    public JsonLine Num(string key, long value)
    {
        Key(key).Append(Log.Num(value));
        return this;
    }

    public JsonLine Num(string key, double value)
    {
        Key(key).Append(Log.Num(value));
        return this;
    }

    public JsonLine Bool(string key, bool value)
    {
        Key(key).Append(value ? "true" : "false");
        return this;
    }

    public JsonLine Str(string key, string value)
    {
        StringBuilder b = Key(key).Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"':
                    b.Append("\\\"");
                    break;
                case '\\':
                    b.Append("\\\\");
                    break;
                default:
                    if (c < 0x20)
                    {
                        b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        b.Append(c);
                    }

                    break;
            }
        }

        b.Append('"');
        return this;
    }

    // A value that is already JSON (an array or an object).
    public JsonLine Raw(string key, string json)
    {
        Key(key).Append(json);
        return this;
    }

    public void Write()
    {
        _builder.Append('}');
        Log.Line(_builder.ToString());
    }

    private StringBuilder Key(string key) => _builder.Append(",\"").Append(key).Append("\":");
}
