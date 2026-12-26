using System.Text.Json;

namespace XylemUI;

/// <summary>
/// A request of a program that is connected: one JSON object with a number, a command, and the command's fields (design §12.6).
/// </summary>
internal sealed class DevToolsRequest
{
    private readonly List<string> _fields = [];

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
    /// Gets the x of a point of the window, in logical pixels, as the boxes are written.
    /// </summary>
    public float? X { get; private set; }

    /// <summary>
    /// Gets the y of the point.
    /// </summary>
    public float? Y { get; private set; }

    /// <summary>
    /// Gets the key to press with its modifiers, as <c>ctrl-s</c> or <c>Ctrl+S</c>.
    /// </summary>
    public string? Stroke { get; private set; }

    /// <summary>
    /// Gets the text to type.
    /// </summary>
    public string? Text { get; private set; }

    /// <summary>
    /// Gets how many of the last frames to list; <see langword="null"/> for the slowest.
    /// </summary>
    public int? Last { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the time of each node is asked for.
    /// </summary>
    public bool Details { get; private set; }

    /// <summary>
    /// Gets how many seconds the nodes are measured.
    /// </summary>
    public int? Seconds { get; private set; }

    /// <summary>
    /// Gets how many nodes to list.
    /// </summary>
    public int? Top { get; private set; }

    /// <summary>
    /// Gets the state whose look a value is tried in: <c>state</c>.
    /// </summary>
    public string? State { get; private set; }

    /// <summary>
    /// Gets the value to try, written as the arguments of the chain's method: <c>value</c>.
    /// </summary>
    public string? Value { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a value is tried on all the parts that the node's line makes: <c>all</c>.
    /// </summary>
    public bool All { get; private set; }

    /// <summary>
    /// Gets the names of the fields that were read, other than the number and the command. One that the command does not have is no
    /// error of the line: the request may be for a command of a later version, whose reply says that the app does not have it.
    /// </summary>
    public IReadOnlyList<string> Fields => _fields;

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

    private static string ReadText(ref Utf8JsonReader reader, string field) =>
        reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw WrongType(field, "a string");

    private static int ReadCount(ref Utf8JsonReader reader, string field) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int value) && value >= 0
            ? value
            : throw WrongType(field, "a whole number from 0");

    private static float ReadCoordinate(ref Utf8JsonReader reader, string field) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetSingle(out float value) && float.IsFinite(value)
            ? value
            : throw WrongType(field, "a number");

    private static bool ReadFlag(ref Utf8JsonReader reader, string field) =>
        reader.TokenType is JsonTokenType.True or JsonTokenType.False
            ? reader.TokenType == JsonTokenType.True
            : throw WrongType(field, "true or false");

    private static DevToolsException WrongType(string field, string wanted) =>
        new(DevToolsError.BadRequest, "The field \"" + field + "\" is " + wanted + ".");

    private void ReadField(ref Utf8JsonReader reader, string field)
    {
        if (field is not ("id" or "command"))
        {
            _fields.Add(field);
        }

        switch (field)
        {
            case "id":
                Id = reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out long id) ? id : throw WrongType(field, "a whole number");
                break;
            case "command":
                Command = ReadText(ref reader, field);
                break;
            case "window":
                Window = ReadCount(ref reader, field);
                break;
            case "node":
                Node = ReadText(ref reader, field);
                break;
            case "depth":
                Depth = ReadCount(ref reader, field);
                break;
            case "key":
                Key = ReadText(ref reader, field);
                break;
            case "role":
                Role = ReadText(ref reader, field);
                break;
            case "name":
                Name = ReadText(ref reader, field);
                break;
            case "x":
                X = ReadCoordinate(ref reader, field);
                break;
            case "y":
                Y = ReadCoordinate(ref reader, field);
                break;
            case "stroke":
                Stroke = ReadText(ref reader, field);
                break;
            case "text":
                Text = ReadText(ref reader, field);
                break;
            case "last":
                Last = ReadCount(ref reader, field);
                break;
            case "details":
                Details = ReadFlag(ref reader, field);
                break;
            case "seconds":
                Seconds = ReadCount(ref reader, field);
                break;
            case "top":
                Top = ReadCount(ref reader, field);
                break;
            case "state":
                State = ReadText(ref reader, field);
                break;
            case "all":
                All = ReadFlag(ref reader, field);
                break;
            case "value":
                Value = ReadText(ref reader, field);
                break;
            default:
                reader.Skip();
                break;
        }
    }
}
