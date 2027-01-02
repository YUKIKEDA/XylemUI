using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace XylemUI.DevToolsCli;

/// <summary>
/// A command line of the tool, read (design §12.6).
/// </summary>
internal sealed partial class CommandLine
{
    /// <summary>The command that lists the apps; it asks no app.</summary>
    public const string Apps = "apps";

    /// <summary>The command that serves an AI agent over the standard streams.</summary>
    public const string Mcp = "mcp";

    private readonly List<(CommandField Field, string Value)> _fields = [];

    private CommandLine(string name)
    {
        Name = name;
        Command = AppCommand.Find(name);
    }

    /// <summary>
    /// Gets the command's name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the command of an app; <see langword="null"/> for <see cref="Apps"/> and <see cref="Mcp"/>.
    /// </summary>
    public AppCommand? Command { get; }

    /// <summary>
    /// Gets the app that <c>--app</c> names.
    /// </summary>
    public string? App { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the result is written as JSON.
    /// </summary>
    public bool IsJson { get; private set; }

    /// <summary>
    /// Gets the file that the picture goes to.
    /// </summary>
    public string? Out { get; private set; }

    /// <summary>
    /// Gets how many seconds the app measures before it answers; 0 for a command that it answers at once.
    /// </summary>
    public int Seconds =>
        _fields.Find(static given => given.Field.Name == "seconds").Value is { } value ? int.Parse(value, CultureInfo.InvariantCulture) : 0;

    /// <summary>
    /// Returns whether the arguments ask for JSON, for an error found before they are read to the end.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>Whether <c>--json</c> is among the options.</returns>
    public static bool AsksForJson(IReadOnlyList<string> arguments) => arguments.TakeWhile(argument => argument != "--").Contains("--json");

    /// <summary>
    /// Reads the arguments.
    /// </summary>
    /// <param name="arguments">The arguments, the command first.</param>
    /// <returns>What they say.</returns>
    /// <exception cref="ToolException">They are written wrongly.</exception>
    public static CommandLine Read(IReadOnlyList<string> arguments)
    {
        string name = arguments[0];
        var line = new CommandLine(name);
        if (line.Command is null && name is not (Apps or Mcp))
        {
            throw ToolException.Usage("There is no command \"" + name + "\"; xylemui-devtools --help lists them.");
        }

        // Only "--" starts an option: "-" and "-5" are texts. A text that starts with "--" comes after a "--" of its own.
        bool options = true;
        for (int i = 1; i < arguments.Count; i++)
        {
            string argument = arguments[i];
            if (options && argument == "--")
            {
                options = false;
            }
            else if (options && argument.StartsWith("--", StringComparison.Ordinal))
            {
                line.ReadOption(argument, () => ++i < arguments.Count ? arguments[i] : throw Wrong(name, argument + " wants a value"));
            }
            else
            {
                line.ReadArgument(argument);
            }
        }

        line.Check();
        return line;
    }

    /// <summary>
    /// Writes the fields of the command's request. The seconds of a recording are this tool's, which starts and stops it.
    /// </summary>
    /// <param name="json">Where they go, inside the request.</param>
    public void WriteFields(Utf8JsonWriter json)
    {
        foreach ((CommandField field, string value) in _fields)
        {
            if (Command == AppCommand.Invalidations && field.Name == "seconds")
            {
                continue;
            }

            switch (field.Kind)
            {
                case FieldKind.Count:
                    json.WriteNumber(field.Name, int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture));
                    break;
                case FieldKind.Flag:
                    json.WriteBoolean(field.Name, true);
                    break;
                case FieldKind.Coordinate:
                    json.WriteNumber(field.Name, float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture));
                    break;
                default:
                    json.WriteString(field.Name, value);
                    break;
            }
        }
    }

    [GeneratedRegex(@"\A[0-9]+\.[0-9]+\z")]
    private static partial Regex NodeNumber { get; }

    private static ToolException Wrong(string name, string message)
    {
        string? usage = AppCommand.Find(name)?.Usage;
        return ToolException.Usage(message + ". Usage: xylemui-devtools " + name + (usage is null ? string.Empty : " " + usage));
    }

    private void ReadOption(string option, Func<string> value)
    {
        string name = option[2..];
        if (name == "json" && Name != Mcp)
        {
            IsJson = true;
        }
        else if (name == "app" && Name != Apps)
        {
            App = value();
        }
        else if (name == "out" && Name == "screenshot")
        {
            Out = value();
        }
        else if (name == "at" && Name == "click")
        {
            string[] point = value().Split(',');
            if (point.Length != 2)
            {
                throw Wrong(Name, "--at wants a point, as 12,30");
            }

            Add("x", point[0]);
            Add("y", point[1]);
        }
        else if (name == "for" && Command?.Fields.Any(static field => field.Name == "seconds") == true)
        {
            Add("seconds", value());
        }
        else if (Command?.Fields.FirstOrDefault(field => field.Place == FieldPlace.Option && field.Name == name) is { } field)
        {
            Add(field.Name, field.Kind == FieldKind.Flag ? "true" : value());
        }
        else
        {
            throw Wrong(Name, "The command " + Name + " has no option " + option);
        }
    }

    // The arguments come in the order of the fields. A click takes a node's number where it takes a text: no other argument has the form
    // 42.7.
    private void ReadArgument(string argument)
    {
        string? field =
            Name == "click" && NodeNumber.IsMatch(argument)
                ? "node"
                : (
                    Command?.Fields.FirstOrDefault(field => field.Place == FieldPlace.Argument && !_fields.Exists(given => given.Field == field))
                    ?? Command?.Fields.LastOrDefault(static field => field.Place == FieldPlace.Argument)
                )?.Name;
        Add(field ?? throw Wrong(Name, "The command " + Name + " takes no \"" + argument + "\""), argument);
    }

    private void Add(string name, string value)
    {
        CommandField field = Command!.Fields.First(field => field.Name == name);
        bool isValid = field.Kind switch
        {
            FieldKind.Count => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _),
            FieldKind.Coordinate => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
                && float.IsFinite(number),
            _ => true,
        };
        if (!isValid)
        {
            throw Wrong(Name, "\"" + value + "\" is no " + (field.Kind == FieldKind.Count ? "whole number from 0" : "number"));
        }

        if (
            _fields.Exists(given => given.Field == field || (field.Name is "node" or "key" && given.Field.Name is "node" or "key" && Name == "click"))
        )
        {
            throw Wrong(Name, "The command " + Name + " takes one " + (field.Place == FieldPlace.Option ? "--" + name : "of its arguments"));
        }

        _fields.Add((field, value));
    }

    private void Check()
    {
        if (Command?.Fields.FirstOrDefault(field => field.IsRequired && !_fields.Exists(given => given.Field == field)) is { } missing)
        {
            throw Wrong(Name, "The command " + Name + " wants " + (missing.Name == "seconds" ? "--for" : "its " + missing.Name));
        }

        bool isTimed = _fields.Exists(static given => given.Field.Name == "seconds");
        if (Name == "frames" && isTimed != _fields.Exists(static given => given.Field.Name == "details"))
        {
            throw Wrong(Name, "--details and --for go together");
        }

        // The app refuses it for frames too, but the wait for its answer would be longer than a wait can be.
        if (isTimed && Seconds is not (>= 1 and <= 60))
        {
            throw Wrong(Name, "--for is from 1 to 60");
        }

        if (Name == "click")
        {
            bool byNode = _fields.Exists(given => given.Field.Name is "node" or "key");
            bool byPoint = _fields.Exists(given => given.Field.Name == "x");
            if (byNode == byPoint)
            {
                throw Wrong(Name, "The command click wants a node or --at");
            }
        }
    }
}
