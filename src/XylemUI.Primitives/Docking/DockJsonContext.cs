using System.Text.Json.Serialization;

namespace XylemUI.Primitives;

/// <summary>
/// The source generation of <see cref="DockJson"/>'s classes: camel case names, enums as their names, and no indentation.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
)]
[JsonSerializable(typeof(DockLayoutData))]
internal sealed partial class DockJsonContext : JsonSerializerContext;
