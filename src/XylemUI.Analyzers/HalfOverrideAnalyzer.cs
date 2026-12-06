using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace XylemUI.Analyzers;

/// <summary>
/// Reports XYLEM140: a class that overrides one of the two forms of a message of a generated dictionary of messages, the string
/// form <c>string M(args)</c> or the writer form <c>void M(ref NodeTextWriter writer, args)</c>, and not the other (design §4.11,
/// "書き手の版を上書きする時"). A dictionary's base is the class the generator marks with
/// <c>GeneratedCode("XylemUI.Generators", ...)</c>, in the compilation or in a referenced assembly; the class may derive from the
/// base or from one of its locales' classes. The class is judged alone: a form one of its own bases overrides does not count.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HalfOverrideAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rules.HalfOverride);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(Names.GeneratedCodeAttribute) is not { } generated)
            {
                return;
            }

            start.RegisterSymbolAction(symbol => Analyze(symbol, generated), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol generated)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class)
        {
            return;
        }

        foreach (ISymbol member in type.GetMembers())
        {
            if (member is not IMethodSymbol { IsOverride: true, MethodKind: MethodKind.Ordinary } method)
            {
                continue;
            }

            IMethodSymbol declared = method;
            while (declared.OverriddenMethod is { } overridden)
            {
                declared = overridden;
            }

            // A generated dictionary's virtual methods are the two forms of its messages with placeholders (those without are
            // properties): the writer form returns void, and the string form a string.
            bool isWriter = method.ReturnsVoid;
            if (!IsDictionary(declared.ContainingType, generated) || HasOverride(type.GetMembers(method.Name), !isWriter, method.Parameters.Length))
            {
                continue;
            }

            string one = isWriter ? "writer form" : "string form";
            string other = isWriter ? "string form" : "writer form";
            context.ReportDiagnostic(Diagnostic.Create(Rules.HalfOverride, method.Locations[0], type.Name, one, method.Name, other));
        }
    }

    // Whether the members, of one name, hold an override of the given form of the message whose other form has the given number
    // of parameters: the writer form has the writer before the string form's arguments, and a message has one name.
    private static bool HasOverride(ImmutableArray<ISymbol> members, bool isWriter, int others)
    {
        int parameters = isWriter ? others + 1 : others - 1;
        foreach (ISymbol member in members)
        {
            if (member is IMethodSymbol { IsOverride: true, MethodKind: MethodKind.Ordinary } method && method.Parameters.Length == parameters)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDictionary(INamedTypeSymbol type, INamedTypeSymbol generated)
    {
        foreach (AttributeData attribute in type.GetAttributes())
        {
            if (
                SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, generated)
                && attribute.ConstructorArguments.Length > 0
                && attribute.ConstructorArguments[0].Value is Names.MessagesGenerator
            )
            {
                return true;
            }
        }

        return false;
    }
}
