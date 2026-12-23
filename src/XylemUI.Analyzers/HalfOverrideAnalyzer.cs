using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace XylemUI.Analyzers;

/// <summary>
/// Reports XYLEM140: a class that overrides one of the two forms of a message of a generated dictionary of messages, the string
/// form <c>string M(args)</c> or the writer form <c>void M(ref NodeTextWriter writer, args)</c>, and not the other (design §4.11,
/// "書き手の版を上書きする時"). A dictionary's base is the class the generator marks with
/// <c>GeneratedCode("XylemUI.Generators", ...)</c>, in the compilation or in a referenced assembly; the class may derive from the
/// base or from one of its locales' classes. A method is a form of a message when the base declares the other form beside it: a
/// virtual method the app adds to the dictionary's partial class is none. The class is judged alone: a form one of its own bases
/// overrides does not count.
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

            // A message with placeholders has two forms in the dictionary's base (one without is a property): the writer form
            // returns void and takes the writer first, and the string form returns a string. A method whose base declares no other
            // form beside it is no message.
            bool isWriter = IsWriterForm(declared);
            if (
                !IsDictionary(declared.ContainingType, generated)
                || (!isWriter && declared.ReturnType.SpecialType != SpecialType.System_String)
                || OtherForm(declared, isWriter) is not { } otherForm
                || Overrides(type.GetMembers(method.Name), otherForm)
            )
            {
                continue;
            }

            string one = isWriter ? "writer form" : "string form";
            string other = isWriter ? "string form" : "writer form";
            context.ReportDiagnostic(Diagnostic.Create(Rules.HalfOverride, method.Locations[0], type.Name, one, method.Name, other));
        }
    }

    // Whether a method of the base is a writer form: it returns void and takes a NodeTextWriter by ref first.
    private static bool IsWriterForm(IMethodSymbol method) =>
        method.ReturnsVoid
        && method.Parameters.Length > 0
        && method.Parameters[0].RefKind == RefKind.Ref
        && method.Parameters[0].Type.ToDisplayString() == Names.NodeTextWriter;

    // The other form the base declares beside a form: the same name, the writer before the string form's arguments. The arguments
    // are compared by number only: an element placeholder is a string in the string form and an Element in the writer form.
    private static IMethodSymbol? OtherForm(IMethodSymbol form, bool isWriter)
    {
        int parameters = isWriter ? form.Parameters.Length - 1 : form.Parameters.Length + 1;
        foreach (ISymbol member in form.ContainingType.GetMembers(form.Name))
        {
            if (
                member is IMethodSymbol { IsVirtual: true, MethodKind: MethodKind.Ordinary } other
                && other.Parameters.Length == parameters
                && (isWriter ? other.ReturnType.SpecialType == SpecialType.System_String : IsWriterForm(other))
            )
            {
                return other;
            }
        }

        return null;
    }

    // Whether the members, of one name, hold an override of the given method of the base.
    private static bool Overrides(ImmutableArray<ISymbol> members, IMethodSymbol declared)
    {
        foreach (ISymbol member in members)
        {
            if (member is not IMethodSymbol { IsOverride: true, MethodKind: MethodKind.Ordinary } method)
            {
                continue;
            }

            while (method.OverriddenMethod is { } overridden)
            {
                method = overridden;
            }

            if (SymbolEqualityComparer.Default.Equals(method, declared))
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
