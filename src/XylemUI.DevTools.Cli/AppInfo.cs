using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// What an app says of itself when a program connects (design §12.6).
/// </summary>
/// <param name="Protocol">The version of the protocol it speaks.</param>
/// <param name="Version">The version of XylemUI in it.</param>
/// <param name="Name">Its name.</param>
/// <param name="Process">Its process number.</param>
/// <param name="Windows">Its open windows.</param>
internal sealed record AppInfo(int Protocol, string Version, string Name, int Process, IReadOnlyList<AppWindow> Windows)
{
    /// <summary>
    /// Reads the first line that an app sends.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>What it says; <see langword="null"/> when it is not an app's first line.</returns>
    public static AppInfo? Read(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            JsonElement greeting = document.RootElement;
            return new AppInfo(
                greeting.GetProperty("protocol").GetInt32(),
                greeting.GetProperty("version").GetString() ?? string.Empty,
                greeting.GetProperty("app").GetString() ?? string.Empty,
                greeting.GetProperty("process").GetInt32(),
                [
                    .. greeting
                        .GetProperty("windows")
                        .EnumerateArray()
                        .Select(window => new AppWindow(
                            window.GetProperty("id").GetInt32(),
                            window.GetProperty("title").GetString() ?? string.Empty
                        )),
                ]
            );
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes a list of apps.
    /// </summary>
    /// <param name="apps">The apps.</param>
    /// <param name="json">Where they go.</param>
    public static void Write(IReadOnlyList<AppInfo> apps, Utf8JsonWriter json)
    {
        json.WriteStartArray();
        foreach (AppInfo app in apps)
        {
            json.WriteStartObject();
            json.WriteNumber("process", app.Process);
            json.WriteString("app", app.Name);
            json.WriteString("version", app.Version);
            json.WriteNumber("protocol", app.Protocol);
            json.WriteStartArray("windows");
            foreach (AppWindow window in app.Windows)
            {
                json.WriteStartObject();
                json.WriteNumber("id", window.Id);
                json.WriteString("title", window.Title);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }
}
