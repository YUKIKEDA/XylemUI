using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// What an app answered to a command.
/// </summary>
/// <param name="Json">The result; a picture's bytes are left out of it.</param>
/// <param name="Png">The picture; <see langword="null"/> for a command that takes none.</param>
internal sealed record AppResult(JsonElement Json, byte[]? Png)
{
    /// <summary>
    /// Splits a reply's result.
    /// </summary>
    /// <param name="result">The result, as the app wrote it.</param>
    /// <returns>The result without the picture, and the picture.</returns>
    public static AppResult Of(JsonElement result) =>
        result.TryGetProperty("png", out JsonElement png)
            ? new AppResult(With(result, _ => { }), png.GetBytesFromBase64())
            : new AppResult(result, null);

    /// <summary>
    /// Returns the result with the name of the file that has the picture.
    /// </summary>
    /// <param name="file">The file's full path.</param>
    /// <returns>The result.</returns>
    public JsonElement WithFile(string file) => With(Json, json => json.WriteString("file", file));

    private static JsonElement With(JsonElement result, Action<Utf8JsonWriter> added) =>
        DevToolsCli.Json.Element(json =>
        {
            json.WriteStartObject();
            foreach (JsonProperty property in result.EnumerateObject())
            {
                if (!property.NameEquals("png"))
                {
                    property.WriteTo(json);
                }
            }

            added(json);
            json.WriteEndObject();
        });
}
