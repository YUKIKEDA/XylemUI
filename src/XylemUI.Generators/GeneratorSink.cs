using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace XylemUI.Generators;

/// <summary>
/// Where one run of a generator's writing goes: the sources, or the diagnostics kept by value. Each generator runs its writing in
/// two outputs. One reads the model with no place in the source and writes the sources, so that an edit that only moves an
/// attribute leaves its step cached and the compilation keeps the generated trees. The other reads the model with the places and
/// keeps the diagnostics, which compare equal when nothing moved (Issue #1184).
/// </summary>
internal sealed class GeneratorSink
{
    private const string Extension = ".g.cs";

    private readonly SourceProductionContext _sources;
    private readonly ImmutableArray<DiagnosticInfo>.Builder? _diagnostics;

    // Roslyn compares the names of a generator's files with no case, and throws at the second of a name.
    private readonly HashSet<string> _hintNames = new(StringComparer.OrdinalIgnoreCase);

    private GeneratorSink(SourceProductionContext sources, ImmutableArray<DiagnosticInfo>.Builder? diagnostics)
    {
        _sources = sources;
        _diagnostics = diagnostics;
    }

    /// <summary>
    /// Gets a value indicating whether the run writes sources; a run that keeps the diagnostics does not make their text.
    /// </summary>
    public bool WritesSources => _diagnostics is null;

    /// <summary>
    /// Gets the diagnostics a run that keeps them has reported, in order.
    /// </summary>
    public EquatableArray<DiagnosticInfo> Diagnostics => new(_diagnostics?.ToImmutable() ?? ImmutableArray<DiagnosticInfo>.Empty);

    /// <summary>
    /// Makes a sink that writes the sources and drops the diagnostics.
    /// </summary>
    /// <param name="context">The output's context.</param>
    /// <returns>The sink.</returns>
    public static GeneratorSink ForSources(SourceProductionContext context) => new(context, null);

    /// <summary>
    /// Makes a sink that keeps the diagnostics and writes no source.
    /// </summary>
    /// <returns>The sink.</returns>
    public static GeneratorSink ForDiagnostics() => new(default, ImmutableArray.CreateBuilder<DiagnosticInfo>());

    /// <summary>
    /// Adds a source when the run writes them. A name an earlier file has, also in another case (the classes <c>App</c> and
    /// <c>APP</c>), takes _2, _3, and so on.
    /// </summary>
    /// <param name="hintName">The file's name, which ends with <c>.g.cs</c>.</param>
    /// <param name="text">The source.</param>
    public void AddSource(string hintName, string text)
    {
        if (WritesSources)
        {
            string unique = hintName;
            for (int n = 2; !_hintNames.Add(unique); n++)
            {
                unique = hintName.Substring(0, hintName.Length - Extension.Length) + "_" + n.ToString(CultureInfo.InvariantCulture) + Extension;
            }

            _sources.AddSource(unique, text);
        }
    }

    /// <summary>
    /// Keeps a diagnostic when the run keeps them.
    /// </summary>
    /// <param name="descriptor">The diagnostic.</param>
    /// <param name="location">Where it is.</param>
    /// <param name="arguments">The arguments of its message.</param>
    public void Report(DiagnosticDescriptor descriptor, Location location, params object?[] arguments) =>
        _diagnostics?.Add(
            new DiagnosticInfo(
                descriptor,
                DiagnosticInfo.Place(location),
                new EquatableArray<string>([.. arguments.Select(static a => Convert.ToString(a, CultureInfo.InvariantCulture) ?? string.Empty)])
            )
        );
}

/// <summary>
/// A diagnostic kept by value, which compares equal from one run to the next when nothing changed.
/// </summary>
/// <param name="Descriptor">The diagnostic.</param>
/// <param name="Location">Where it is; <see langword="null"/> for no place.</param>
/// <param name="Arguments">The arguments of its message, as text.</param>
internal sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, LocationInfo? Location, EquatableArray<string> Arguments)
{
    /// <summary>
    /// Takes the values of a location in a source file or in another file (an ARB file).
    /// </summary>
    /// <param name="location">The location.</param>
    /// <returns>The values; <see langword="null"/> for <see cref="Microsoft.CodeAnalysis.Location.None"/>.</returns>
    public static LocationInfo? Place(Location location)
    {
        if (location.Kind == LocationKind.None)
        {
            return null;
        }

        FileLinePositionSpan lines = location.GetLineSpan();
        return new LocationInfo(lines.Path, location.SourceSpan, lines.Span);
    }

    /// <summary>
    /// Makes the diagnostic again.
    /// </summary>
    /// <returns>The diagnostic.</returns>
    public Diagnostic ToDiagnostic() =>
        Diagnostic.Create(Descriptor, Location?.ToLocation() ?? Microsoft.CodeAnalysis.Location.None, [.. Arguments.Cast<object>()]);
}
