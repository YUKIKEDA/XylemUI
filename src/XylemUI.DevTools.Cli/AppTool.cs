using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace XylemUI.DevToolsCli;

/// <summary>
/// A command as an MCP tool (design §12.6): its structured content is what <c>--json</c> writes, but for a picture, which is an image
/// of the result instead of a file.
/// </summary>
internal sealed class AppTool : McpServerTool
{
    private readonly AppFinder _finder;
    private readonly AppCommand? _command;
    private readonly string? _app;
    private readonly KeptConnection _recording;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppTool"/> class.
    /// </summary>
    /// <param name="finder">Finds the apps.</param>
    /// <param name="command">The command; <see langword="null"/> for the list of the apps.</param>
    /// <param name="app">The app that a call without <c>app</c> is for; <see langword="null"/> or empty when none was given.</param>
    /// <param name="recording">The connection that the tools of the server share for a recording.</param>
    public AppTool(AppFinder finder, AppCommand? command, string? app, KeptConnection recording)
    {
        _recording = recording;
        _finder = finder;
        _command = command;
        _app = app;
        ProtocolTool = new Tool
        {
            Name = command?.Name ?? CommandLine.Apps,
            Description = command?.Description ?? "Lists the running XylemUI apps that take a connection, with their windows.",
            InputSchema = Schema(command),
            Annotations = new ToolAnnotations { ReadOnlyHint = command?.IsReadOnly ?? true, OpenWorldHint = false },
        };
    }

    /// <inheritdoc/>
    public override Tool ProtocolTool { get; }

    /// <inheritdoc/>
    public override IReadOnlyList<object> Metadata => [];

    /// <summary>
    /// Runs the command.
    /// </summary>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>The result, or the error as one.</returns>
    public async Task<CallToolResult> CallAsync(IDictionary<string, JsonElement> arguments, CancellationToken cancellation)
    {
        try
        {
            string? wanted = null;
            foreach ((string name, JsonElement value) in arguments)
            {
                if (_command is not null && name == "app" && !StopsRecording)
                {
                    wanted = value.ToString();
                }
                else if (_command?.Fields.Any(field => field.Name == name) != true)
                {
                    throw ToolException.Usage("The tool " + ProtocolTool.Name + " has no argument \"" + name + "\".");
                }
            }

            if (_command is null)
            {
                // The structured content is an object: clients of the versions before 2026-07-28 take nothing else.
                IReadOnlyList<AppInfo> apps = await _finder.ListAsync(cancellation);
                return Result(
                    Json.Element(json =>
                    {
                        json.WriteStartObject();
                        json.WritePropertyName("apps");
                        AppInfo.Write(apps, json);
                        json.WriteEndObject();
                    })
                );
            }

            string? app = string.IsNullOrEmpty(wanted) ? _app : wanted;
            if (StopsRecording)
            {
                return Result(await _recording.StopAsync(cancellation));
            }

            if (_command.Name == AppCommand.StartInvalidations)
            {
                return Result(
                    await _recording.StartAsync(() => _finder.ConnectAsync(app, cancellation), json => WriteFields(arguments, json), cancellation)
                );
            }

            await using AppConnection connection = await _finder.ConnectAsync(app, cancellation);
            var result = AppResult.Of(
                await connection.AskAsync(_command.Name, json => WriteFields(arguments, json), cancellation, SecondsOf(arguments))
            );
            CallToolResult reply = Result(result.Json);
            if (result.Png is { } png)
            {
                reply.Content.Add(ImageContentBlock.FromBytes(png, "image/png"));
            }

            return reply;
        }
        catch (ToolException error)
        {
            CallToolResult reply = Result(
                Json.Element(json =>
                {
                    json.WriteStartObject();
                    json.WritePropertyName("error");
                    error.Error.WriteTo(json);
                    json.WriteEndObject();
                })
            );
            reply.IsError = true;
            return reply;
        }
    }

    /// <inheritdoc/>
    public override async ValueTask<CallToolResult> InvokeAsync(
        RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken = default
    ) => await CallAsync(request.Params.Arguments ?? new Dictionary<string, JsonElement>(), cancellationToken);

    // Which app it is for, the recording knows.
    private bool StopsRecording => _command?.Name == AppCommand.StopInvalidations;

    // How long the app measures before it answers; a wrong value, which the app refuses at once, waits no longer.
    private static int SecondsOf(IDictionary<string, JsonElement> arguments) =>
        arguments.TryGetValue("seconds", out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int seconds)
            ? Math.Clamp(seconds, 0, 60)
            : 0;

    // The app checks the types, as it does for the terminal, and its error says what a field is.
    private static void WriteFields(IDictionary<string, JsonElement> arguments, Utf8JsonWriter json)
    {
        foreach ((string name, JsonElement value) in arguments)
        {
            if (name != "app" && value.ValueKind != JsonValueKind.Null)
            {
                json.WritePropertyName(name);
                value.WriteTo(json);
            }
        }
    }

    // The text is the same JSON, for clients that do not read the structured content (MCP 2025-11-25, "Structured Content").
    private static CallToolResult Result(JsonElement json) =>
        new() { StructuredContent = json, Content = [new TextContentBlock { Text = Json.Text(json.WriteTo) }] };

    private static JsonElement Schema(AppCommand? command) =>
        Json.Element(json =>
        {
            json.WriteStartObject();
            json.WriteString("type", "object");
            json.WriteStartObject("properties");
            foreach (CommandField field in command?.Fields ?? [])
            {
                Property(field.Name, field.Kind, field.Description);
            }

            if (command is not null && command.Name != AppCommand.StopInvalidations)
            {
                Property(
                    "app",
                    FieldKind.Text,
                    "The app's process number or name, as the tool apps lists them; needed when more than one is running."
                );
            }

            json.WriteEndObject();
            json.WriteStartArray("required");
            foreach (CommandField field in command?.Fields ?? [])
            {
                if (field.IsRequired)
                {
                    json.WriteStringValue(field.Name);
                }
            }

            json.WriteEndArray();
            json.WriteBoolean("additionalProperties", false);
            json.WriteEndObject();

            void Property(string name, FieldKind kind, string description)
            {
                json.WriteStartObject(name);
                json.WriteString(
                    "type",
                    kind switch
                    {
                        FieldKind.Count => "integer",
                        FieldKind.Coordinate => "number",
                        FieldKind.Flag => "boolean",
                        _ => "string",
                    }
                );
                if (kind == FieldKind.Count)
                {
                    json.WriteNumber("minimum", 0);
                }

                json.WriteString("description", description);
                json.WriteEndObject();
            }
        });
}
