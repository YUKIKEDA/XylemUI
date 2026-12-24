using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace XylemUI.Generators;

/// <summary>
/// Writes an interceptor for each call of <c>Signal.Create</c> and <c>Signal.CreateList</c> (design §2.13, "ホットリロード", row
/// H1a). The interceptor calls <c>KeptSignals</c> with the call's name while signals are kept for a hot reload, and the method it
/// replaces otherwise.
/// </summary>
/// <remarks>
/// <para>
/// A call's name is <c>Type.Member/name:SignalType</c>, after the table of call names in §2.13: the variable a call initializes, the
/// field or property it initializes (then the member is the type itself, <c>Type/name</c>), the target it is assigned to with
/// <c>=</c> or <c>??=</c>, <c>Method.parameter</c> for an argument, <c>return</c> for a returned value or an expression body, and
/// otherwise <c>#n</c>, the number of the member's calls with no name before it in the source. Parentheses around a call are passed
/// over. A lambda's or a local function's call belongs to the member the lambda is written in.
/// </para>
/// <para>
/// Each interceptor is named from its call's name and not from its place: a method a hot reload leaves alone keeps calling the
/// interceptor it called before, so a name that moved would give it another call's signal (Issue #1752). Calls of one name share
/// one interceptor.
/// </para>
/// </remarks>
[Generator]
public sealed class KeptSignalsGenerator : IIncrementalGenerator
{
    private const string SignalType = "XylemUI.Signal";
    private const string KeptType = "XylemUI.KeptSignals";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<bool> kept = context.CompilationProvider.Select(
            static (compilation, _) =>
                compilation.GetTypeByMetadataName(KeptType) is { } type && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)
        );
        IncrementalValuesProvider<Call> calls = context
            .SyntaxProvider.CreateSyntaxProvider(static (node, _) => MayCreate(node), static (syntax, cancel) => Read(syntax, cancel))
            .Where(static call => call is not null)
            .Select(static (call, _) => call!);
        context.RegisterSourceOutput(calls.Collect().Combine(kept), static (output, pair) => Write(output, pair.Left, pair.Right));
    }

    // The calls whose method is named Create or CreateList, before their symbol is known.
    private static bool MayCreate(SyntaxNode node) =>
        node is InvocationExpressionSyntax invocation && MethodName(invocation.Expression) is "Create" or "CreateList";

    private static string? MethodName(ExpressionSyntax expression) =>
        expression switch
        {
            MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
            SimpleNameSyntax name => name.Identifier.ValueText,
            _ => null,
        };

    // Whether a call binds to Signal.Create or Signal.CreateList.
    private static IMethodSymbol? Creates(SemanticModel model, InvocationExpressionSyntax invocation, CancellationToken cancel)
    {
        if (MethodName(invocation.Expression) is not ("Create" or "CreateList"))
        {
            return null;
        }

        return
            model.GetSymbolInfo(invocation, cancel).Symbol is IMethodSymbol { IsStatic: true } method
            && method.ContainingType.ToDisplayString() == SignalType
            ? method
            : null;
    }

    private static Call? Read(GeneratorSyntaxContext syntax, CancellationToken cancel)
    {
        var invocation = (InvocationExpressionSyntax)syntax.Node;
        SemanticModel model = syntax.SemanticModel;
        if (Creates(model, invocation, cancel) is not { } method)
        {
            return null;
        }

        if (model.GetInterceptableLocation(invocation, cancel) is not { } location)
        {
            return null;
        }

        ISymbol? owner = Owner(model.GetEnclosingSymbol(invocation.SpanStart, cancel));
        if (owner?.ContainingType is not { } type)
        {
            return null;
        }

        string? name = NameOf(model, invocation, cancel, out bool typeLevel);
        if (name is null)
        {
            name = "#" + Unnamed(model, owner, invocation, cancel).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        string typeName = type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
        string member = typeLevel ? typeName : typeName + "." + MemberName(owner);
        string key = member + "/" + name + ":" + method.ReturnType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
        return new Call(key, method.Name == "CreateList", location.Version, location.Data);
    }

    // The member a call belongs to: lambdas and local functions are passed over.
    private static ISymbol? Owner(ISymbol? symbol)
    {
        while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction } inner)
        {
            symbol = inner.ContainingSymbol;
        }

        return symbol;
    }

    // An accessor is named by its property or event, a constructor by ".ctor" as the compiler names it.
    private static string MemberName(ISymbol owner) => owner is IMethodSymbol { AssociatedSymbol: { } associated } ? associated.Name : owner.Name;

    // The name of a call after the table of call names; null for a call the table gives none.
    private static string? NameOf(SemanticModel model, InvocationExpressionSyntax invocation, CancellationToken cancel, out bool typeLevel)
    {
        typeLevel = false;
        SyntaxNode node = invocation;
        SyntaxNode? parent = node.Parent;
        while (parent is ParenthesizedExpressionSyntax)
        {
            node = parent;
            parent = parent.Parent;
        }

        switch (parent)
        {
            case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator }:
                typeLevel = declarator.Parent?.Parent is FieldDeclarationSyntax;
                return declarator.Identifier.ValueText;
            case EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property }:
                typeLevel = true;
                return property.Identifier.ValueText;
            case AssignmentExpressionSyntax assignment
                when assignment.Right == node
                    && (assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) || assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression)):
                return Target(assignment.Left);
            case ArgumentSyntax argument:
                return model.GetOperation(argument, cancel) is IArgumentOperation { Parameter: { } parameter }
                    ? (
                        parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor
                            ? constructor.ContainingType.Name
                            : parameter.ContainingSymbol.Name
                    )
                        + "."
                        + parameter.Name
                    : null;
            case ReturnStatementSyntax:
            case ArrowExpressionClauseSyntax:
            case LambdaExpressionSyntax lambda when lambda.ExpressionBody == node:
                return "return";
            default:
                return null;
        }
    }

    // The name of an assignment's target: a name, or the last name of a member access; null for any other target.
    private static string? Target(ExpressionSyntax target) =>
        target switch
        {
            IdentifierNameSyntax name => name.Identifier.ValueText,
            MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
            _ => null,
        };

    // The number of the member's calls with no name that come before the call in the source, in the order of its declarations.
    private static int Unnamed(SemanticModel model, ISymbol owner, InvocationExpressionSyntax invocation, CancellationToken cancel)
    {
        int count = 0;
        foreach (SyntaxReference reference in owner.DeclaringSyntaxReferences)
        {
            SyntaxNode declaration = reference.GetSyntax(cancel);
            SemanticModel declared = declaration.SyntaxTree == model.SyntaxTree ? model : model.Compilation.GetSemanticModel(declaration.SyntaxTree);
            foreach (InvocationExpressionSyntax other in declaration.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (other == invocation)
                {
                    return count;
                }

                if (Creates(declared, other, cancel) is not null && NameOf(declared, other, cancel, out _) is null)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static void Write(SourceProductionContext output, ImmutableArray<Call> calls, bool kept)
    {
        if (!kept || calls.IsEmpty)
        {
            return;
        }

        var text = new StringBuilder();
        _ = text.AppendLine("// <auto-generated/>")
            .AppendLine("#nullable enable")
            .AppendLine()
            .AppendLine("namespace System.Runtime.CompilerServices")
            .AppendLine("{")
            .AppendLine("    [global::System.AttributeUsage(global::System.AttributeTargets.Method, AllowMultiple = true)]")
            .AppendLine("    file sealed class InterceptsLocationAttribute : global::System.Attribute")
            .AppendLine("    {")
            .AppendLine("        public InterceptsLocationAttribute(int version, string data) { }")
            .AppendLine("    }")
            .AppendLine("}")
            .AppendLine()
            .AppendLine("namespace XylemUI.Generated")
            .AppendLine("{")
            .AppendLine("    file static class KeptSignalCalls")
            .AppendLine("    {");
        var names = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (IGrouping<string, Call> group in calls.OrderBy(static c => c.Key, System.StringComparer.Ordinal).GroupBy(static c => c.Key))
        {
            Call first = group.First();
            string name = (first.List ? "CreateList_" : "Create_") + Fnv(group.Key).ToString("x8", System.Globalization.CultureInfo.InvariantCulture);

            // Two keys of one hash (about one chance in 8,600 among 1,000 keys) are told apart by a suffix in the keys' order.
            string unique = name;
            for (int n = 1; !names.Add(unique); n++)
            {
                unique = name + "_" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            foreach (Call call in group.OrderBy(static c => c.Data, System.StringComparer.Ordinal))
            {
                _ = text.Append("        [global::System.Runtime.CompilerServices.InterceptsLocation(")
                    .Append(call.Version.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append(", \"")
                    .Append(call.Data)
                    .AppendLine("\")]");
            }

            // Inlined so that a published exe, where IsActive is the constant false, keeps no stub of its own per call: the call
            // of Signal.Create is all that is left at each place (design §2.13, "発行した exe").
            _ = text.AppendLine(
                "        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]"
            );
            string literal = SymbolDisplay.FormatLiteral(group.Key, quote: true);
            if (first.List)
            {
                _ = text.Append("        internal static global::XylemUI.ListSignal<T, TKey> ")
                    .Append(unique)
                    .AppendLine("<T, TKey>(global::System.ReadOnlySpan<T> items, global::System.Func<T, TKey> key)")
                    .AppendLine("            where TKey : notnull =>")
                    .Append("            global::XylemUI.KeptSignals.IsActive ? global::XylemUI.KeptSignals.CreateList(")
                    .Append(literal)
                    .AppendLine(", items, key) : global::XylemUI.Signal.CreateList(items, key);");
            }
            else
            {
                _ = text.Append("        internal static global::XylemUI.Signal<T> ")
                    .Append(unique)
                    .AppendLine("<T>(T value, global::System.Collections.Generic.IEqualityComparer<T>? comparer = null) =>")
                    .Append("            global::XylemUI.KeptSignals.IsActive ? global::XylemUI.KeptSignals.Create(")
                    .Append(literal)
                    .AppendLine(", value, comparer) : global::XylemUI.Signal.Create(value, comparer);");
            }

            _ = text.AppendLine();
        }

        _ = text.AppendLine("    }").AppendLine("}");
        output.AddSource("KeptSignals.g.cs", text.ToString());
    }

    // FNV-1a over the key's UTF-16 code units: the same key gives the same name in every build.
    private static uint Fnv(string text)
    {
        uint hash = 2166136261;
        foreach (char ch in text)
        {
            hash = (hash ^ ch) * 16777619;
        }

        return hash;
    }

    // One call: its name, whether it makes a list signal, and its place for the compiler.
    private sealed record Call(string Key, bool List, int Version, string Data);
}
