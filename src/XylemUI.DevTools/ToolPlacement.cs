using System.Text.Json;

namespace XylemUI;

/// <summary>
/// The file that keeps where the tools' window was when it closed (design §12.6, "位置と大きさ"), one for all apps of the user. What
/// cannot be read is no place, and what cannot be written is not kept.
/// </summary>
internal static class ToolPlacement
{
    private const string FileName = "window.json";

    /// <summary>
    /// Reads the place.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The place; <see langword="null"/> when there is none.</returns>
    public static WindowPlacement? Read(string folder)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, FileName)));
            JsonElement root = json.RootElement;
            if (
                root.ValueKind == JsonValueKind.Object
                && TryInt(root, "x", out int x)
                && TryInt(root, "y", out int y)
                && TryInt(root, "width", out int width)
                && TryInt(root, "height", out int height)
                && width is > 0 and <= short.MaxValue
                && height is > 0 and <= short.MaxValue
            )
            {
                bool maximized = root.TryGetProperty("maximized", out JsonElement value) && value.ValueKind == JsonValueKind.True;
                return new WindowPlacement(new ScreenPoint(x, y), width, height, maximized ? WindowState.Maximized : WindowState.Normal);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // No file, or one that something else wrote: the window opens where the OS puts it.
        }

        return null;
    }

    /// <summary>
    /// Writes the place.
    /// </summary>
    /// <param name="folder">The folder, which is made when it is not there.</param>
    /// <param name="placement">The place.</param>
    public static void Write(string folder, WindowPlacement placement)
    {
        try
        {
            _ = Directory.CreateDirectory(folder);
            using FileStream file = File.Create(Path.Combine(folder, FileName));
            using var json = new Utf8JsonWriter(file);
            json.WriteStartObject();
            json.WriteNumber("x", placement.Position.X);
            json.WriteNumber("y", placement.Position.Y);
            json.WriteNumber("width", (int)MathF.Round(placement.Width));
            json.WriteNumber("height", (int)MathF.Round(placement.Height));
            json.WriteBoolean("maximized", placement.State == WindowState.Maximized);
            json.WriteEndObject();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The tools and the app go on; the next window opens where the OS puts it.
        }
    }

    private static bool TryInt(JsonElement root, string name, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out JsonElement number) && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out value);
    }
}
