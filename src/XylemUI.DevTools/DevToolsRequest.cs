using System.Text.Json;

namespace XylemUI;

/// <summary>
/// A request of a program that is connected: one JSON object with a number, a command, and the command's fields (design §12.6).
/// </summary>
internal sealed class DevToolsRequest
{
    /// <summary>
    /// Gets the request's number, which its reply repeats; <see langword="null"/> while none was read.
    /// </summary>
    public long? Id { get; private set; }

    /// <summary>
    /// Gets the command's name.
    /// </summary>
    public string? Command { get; private set; }

    /// <summary>
    /// Gets the number of the window to look into; <see langword="null"/> for the first that is open.
    /// </summary>
    public int? Window { get; private set; }

    /// <summary>
    /// Gets the node to start at, as a reply wrote it.
    /// </summary>
    public string? Node { get; private set; }

    /// <summary>
    /// Gets how many levels below the start a tree goes; <see langword="null"/> for all.
    /// </summary>
    public int? Depth { get; private set; }

    /// <summary>
    /// Gets the test ID or the text to search.
    /// </summary>
    public string? Key { get; private set; }

    /// <summary>
    /// Gets the role to search.
    /// </summary>
    public string? Role { get; private set; }

    /// <summary>
    /// Gets the name to search with the role; <see langword="null"/> for any.
    /// </summary>
    public string? Name { get; private set; }

    /// <summary>
    /// Gets the first field that no command has. It is no error of the line: the request may be for a command of a later version, whose
    /// reply says that the app does not have it.
    /// </summary>
    public string? UnknownField { get; private set; }

    /// <summary>
    /// Reads a line into the request. What was read before an error stays, so the error's reply has the request's number when it came
    /// first.
    /// </summary>
    /// <param name="line">The line, in UTF-8.</param>
    /// <exception cref="DevToolsException">The line is not JSON, or not a request.</exception>
    public void Read(ReadOnlySpan<byte> line)
    {
        try
        {
            var reader = new Utf8JsonReader(line);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                throw new DevToolsException(DevToolsError.BadRequest, "A request is a JSON object.");
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                string field = reader.GetString()!;
                reader.Read();
                ReadField(ref reader, field);
            }

            // Reads to the end: what follows the object is an error.
            while (reader.Read()) { }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: a string that is not valid UTF-8 or UTF-16.
            throw new DevToolsException(DevToolsError.BadJson, "The line is not valid JSON: " + exception.Message);
        }

        if (Id is null || Command is null)
        {
            throw new DevToolsException(DevToolsError.BadRequest, "A request has a number, \"id\", and a \"command\".");
        }
    }

    private static string Text(ref Utf8JsonReader reader, string field) =>
        reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw WrongType(field, "a string");

    private static int Number(ref Utf8JsonReader reader, string field) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int value) && value >= 0
            ? value
            : throw WrongType(field, "a whole number from 0");

    private static DevToolsException WrongType(string field, string wanted) =>
        new(DevToolsError.BadRequest, "The field \"" + field + "\" is " + wanted + ".");

    private void ReadField(ref Utf8JsonReader reader, string field)
    {
        switch (field)
        {
            case "id":
                Id = reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out long id) ? id : throw WrongType(field, "a whole number");
                break;
            case "command":
                Command = Text(ref reader, field);
                break;
            case "window":
                Window = Number(ref reader, field);
                break;
            case "node":
                Node = Text(ref reader, field);
                break;
            case "depth":
                Depth = Number(ref reader, field);
                break;
            case "key":
                Key = Text(ref reader, field);
                break;
            case "role":
                Role = Text(ref reader, field);
                break;
            case "name":
                Name = Text(ref reader, field);
                break;
            default:
                UnknownField ??= field;
                reader.Skip();
                break;
        }
    }
}
