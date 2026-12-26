using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace XylemUI.DevToolsCli;

/// <summary>
/// Writes JSON as the apps do: a text in Japanese stays readable.
/// </summary>
internal static class Json
{
    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Returns JSON as UTF-8.
    /// </summary>
    /// <param name="write">Writes one value.</param>
    /// <returns>The bytes.</returns>
    public static ReadOnlyMemory<byte> Bytes(Action<Utf8JsonWriter> write)
    {
        var bytes = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(bytes, Options))
        {
            write(json);
        }

        return bytes.WrittenMemory;
    }

    /// <summary>
    /// Returns JSON as a text of one line.
    /// </summary>
    /// <param name="write">Writes one value.</param>
    /// <returns>The text.</returns>
    public static string Text(Action<Utf8JsonWriter> write) => Encoding.UTF8.GetString(Bytes(write).Span);

    /// <summary>
    /// Returns JSON as a value that can be read.
    /// </summary>
    /// <param name="write">Writes one value.</param>
    /// <returns>The value.</returns>
    public static JsonElement Element(Action<Utf8JsonWriter> write)
    {
        using var document = JsonDocument.Parse(Bytes(write));
        return document.RootElement.Clone();
    }
}
