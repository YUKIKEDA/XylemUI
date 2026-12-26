using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace XylemUI.Generators;

/// <summary>
/// Writes an interceptor for each call that makes a part, so that the developer tools can show the line that made it (design §12.6):
/// a call of another assembly's static method that returns an <c>Element</c> and is not an extension. The interceptor calls the
/// method between <c>CreationPlaces.Enter</c> and <c>Leave</c> and tells the part it returned to <c>Made</c> while the tools run, and
/// calls only the method otherwise.
/// </summary>
/// <remarks>
/// <para>
/// It does so only in a development build, which <c>XylemUI.Core.targets</c> tells it by a feature of the compiler: the source has the
/// full paths of the app's files.
/// </para>
/// <para>
/// An extension method takes the part it returns, so it makes none, and neither does a generic method that returns its type parameter,
/// such as one that finds a part in a list. One that takes a pointer is left alone too, since the app's code may not allow unsafe code.
/// A method passed as a delegate is no call, so the line of what that delegate makes is not known, unless the method is the app's own and
/// calls something here.
/// </para>
/// <para>
/// Each interceptor is named by the member it is called in, with the types of its parameters, the method it calls, and its number among
/// such calls there, and not by its line: a method a hot reload leaves alone keeps calling the interceptor it called before
/// (Issue #1752).
/// </para>
/// </remarks>
[Generator]
public sealed class CreationPlacesGenerator : IIncrementalGenerator
{
    // The feature XylemUI.Core.targets passes to the compiler in a development build. A feature and not a property of the build: the
    // syntax can be asked for it before any symbol is looked up, so that every other build pays nothing.
    private const string Feature = "XylemUICreationPlaces";

    private const string PlacesType = "XylemUI.CreationPlaces";
    private const string PartType = "XylemUI.Element";

    private static readonly SymbolDisplayFormat Full = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
        SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
    );

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<bool> known = context.CompilationProvider.Select(
            static (compilation, _) =>
                compilation.GetTypeByMetadataName(PlacesType) is { } type && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)
        );
        IncrementalValuesProvider<Call> calls = context
            .SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax && node.SyntaxTree.Options.Features.ContainsKey(Feature),
                static (syntax, cancel) => Read(syntax, cancel)
            )
            .Where(static call => call is not null)
            .Select(static (call, _) => call!);
        context.RegisterSourceOutput(calls.Collect().Combine(known), static (output, pair) => Write(output, pair.Left, pair.Right));
    }

    private static Call? Read(GeneratorSyntaxContext syntax, CancellationToken cancel)
    {
        var invocation = (InvocationExpressionSyntax)syntax.Node;
        SemanticModel model = syntax.SemanticModel;

        // As it is declared, since the interceptor is declared so: for one that returns its type parameter the Element is the call's alone.
        if (
            model.GetSymbolInfo(invocation, cancel).Symbol
                is not IMethodSymbol { OriginalDefinition: { MethodKind: MethodKind.Ordinary, IsStatic: true, RefKind: RefKind.None } method }
            || method.IsExtensionMethod
            || method.ContainingType.IsGenericType
            || method.ReturnType.Name != "Element"
            || SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, model.Compilation.Assembly)
            || method.ReturnType.ToDisplayString() != PartType
            || method.Parameters.Any(static p => p.Type is IPointerTypeSymbol or IFunctionPointerTypeSymbol)
            || !model.Compilation.IsSymbolAccessibleWithin(method, model.Compilation.Assembly)
            || Owner(model.GetEnclosingSymbol(invocation.SpanStart, cancel)) is not { ContainingType: { } type } owner
            || model.GetInterceptableLocation(invocation, cancel) is not { } location
        )
        {
            return null;
        }

        string types = method.TypeParameters.IsEmpty ? string.Empty : "<" + string.Join(", ", method.TypeParameters.Select(static t => t.Name)) + ">";
        string arguments = types + "(" + string.Join(", ", method.Parameters.Select(static p => Pass(p.RefKind) + "@" + p.Name)) + ")";
        string signature =
            types + "(" + string.Join(", ", method.Parameters.Select(Declare)) + ")" + string.Concat(method.TypeParameters.Select(Constraints));

        // The line of the method's name: a chain of calls has each on a line of its own.
        SyntaxNode name = invocation.Expression is MemberAccessExpressionSyntax access ? access.Name : invocation.Expression;
        FileLinePositionSpan place = invocation.SyntaxTree.GetMappedLineSpan(name.Span, cancel);
        string file = model.Compilation.Options.SourceReferenceResolver?.NormalizePath(place.Path, baseFilePath: null) ?? place.Path;
        return new Call(
            owner.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + "/" + method.Name,
            type.ToDisplayString() + "." + NameOf(owner),
            method.Name,
            signature,
            arguments,
            method.ContainingType.ToDisplayString(Full) + "." + method.Name + arguments,
            file,
            place.StartLinePosition.Line + 1,
            invocation.SpanStart,
            location.Version,
            location.Data
        );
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

    // The member's name as the source has it: an accessor's is its property's, and that of the top-level statements ("<Main>$") Main.
    private static string NameOf(ISymbol owner)
    {
        string name = owner is IMethodSymbol { AssociatedSymbol: { } associated } ? associated.Name : owner.Name;
        int end = name.IndexOf('>');
        return name.Length > 0 && name[0] == '<' && end > 1 ? name.Substring(1, end - 1) : name;
    }

    private static string Declare(IParameterSymbol p) =>
        (p.ScopedKind == ScopedKind.ScopedValue || (p.ScopedKind == ScopedKind.ScopedRef && p.RefKind != RefKind.Out) ? "scoped " : string.Empty)
        + (p.RefKind == RefKind.RefReadOnlyParameter ? "ref readonly " : Pass(p.RefKind))
        + p.Type.ToDisplayString(Full)
        + " @"
        + p.Name;

    private static string Pass(RefKind kind) =>
        kind switch
        {
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            RefKind.In or RefKind.RefReadOnlyParameter => "in ",
            _ => string.Empty,
        };

    private static string Constraints(ITypeParameterSymbol t)
    {
        var all = new List<string>();
        if (t.HasUnmanagedTypeConstraint)
        {
            all.Add("unmanaged");
        }
        else if (t.HasValueTypeConstraint)
        {
            all.Add("struct");
        }
        else if (t.HasReferenceTypeConstraint)
        {
            all.Add(t.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "class?" : "class");
        }
        else if (t.HasNotNullConstraint)
        {
            all.Add("notnull");
        }

        all.AddRange(t.ConstraintTypes.Select(static c => c.ToDisplayString(Full)));
        if (t.HasConstructorConstraint)
        {
            all.Add("new()");
        }

        if (t.AllowsRefLikeType)
        {
            all.Add("allows ref struct");
        }

        return all.Count == 0 ? string.Empty : " where " + t.Name + " : " + string.Join(", ", all);
    }

    private static void Write(SourceProductionContext output, ImmutableArray<Call> calls, bool known)
    {
        if (!known || calls.IsEmpty)
        {
            return;
        }

        var text = new StringBuilder();
        _ = text.AppendLine("// <auto-generated/>")
            .AppendLine("#nullable enable")
            .AppendLine("#pragma warning disable")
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
            .AppendLine("    [global::System.Diagnostics.StackTraceHidden]")
            .AppendLine("    [global::System.Diagnostics.DebuggerStepThrough]")
            .AppendLine("    file static class CreationCalls")
            .AppendLine("    {");
        var names = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (IGrouping<string, Call> group in calls.GroupBy(static c => c.Key).OrderBy(static g => g.Key, System.StringComparer.Ordinal))
        {
            string first = group.First().Method + "_" + Fnv(group.Key).ToString("x8", CultureInfo.InvariantCulture);

            // Two keys of one hash (about one chance in 8,600 among 1,000 keys) are told apart by a suffix in the keys' order.
            string prefix = first;
            for (int n = 1; !names.Add(prefix); n++)
            {
                prefix = first + "x" + n.ToString(CultureInfo.InvariantCulture);
            }

            int number = 0;
            foreach (Call call in group.OrderBy(static c => c.File, System.StringComparer.Ordinal).ThenBy(static c => c.Start))
            {
                string name = prefix + "_" + number++.ToString(CultureInfo.InvariantCulture);

                // Inlined and in two methods, so that a publish by NativeAOT that has them keeps nothing but the call of the method,
                // as KeptSignalsGenerator's do.
                _ = text.Append("        [global::System.Runtime.CompilerServices.InterceptsLocation(")
                    .Append(call.Version.ToString(CultureInfo.InvariantCulture))
                    .Append(", \"")
                    .Append(call.Data)
                    .AppendLine("\")]")
                    .AppendLine(
                        "        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]"
                    )
                    .Append("        internal static global::XylemUI.Element ")
                    .Append(name)
                    .Append(call.Signature)
                    .Append(" => global::XylemUI.CreationPlaces.IsActive ? ")
                    .Append(name)
                    .Append("_Kept")
                    .Append(call.Arguments)
                    .Append(" : ")
                    .Append(call.Target)
                    .AppendLine(";")
                    .AppendLine()
                    .Append("        private static global::XylemUI.Element ")
                    .Append(name)
                    .Append("_Kept")
                    .AppendLine(call.Signature)
                    .AppendLine("        {")
                    .Append("            object? before = global::XylemUI.CreationPlaces.Enter(")
                    .Append(SymbolDisplay.FormatLiteral(call.Member, quote: true))
                    .Append(", ")
                    .Append(SymbolDisplay.FormatLiteral(call.File, quote: true))
                    .Append(", ")
                    .Append(call.Line.ToString(CultureInfo.InvariantCulture))
                    .Append(", \"")
                    .Append(name)
                    .AppendLine("\");")
                    .AppendLine("            try")
                    .AppendLine("            {")
                    .Append("                return global::XylemUI.CreationPlaces.Made(")
                    .Append(call.Target)
                    .AppendLine(");")
                    .AppendLine("            }")
                    .AppendLine("            finally")
                    .AppendLine("            {")
                    .AppendLine("                global::XylemUI.CreationPlaces.Leave(before);")
                    .AppendLine("            }")
                    .AppendLine("        }")
                    .AppendLine();
            }
        }

        _ = text.AppendLine("    }").AppendLine("}");
        output.AddSource("CreationPlaces.g.cs", text.ToString());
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

    // One call: the member with its parameters and the method called, what the tools show of it, how to declare the interceptor and to
    // call the method, and its place for the compiler.
    private sealed record Call(
        string Key,
        string Member,
        string Method,
        string Signature,
        string Arguments,
        string Target,
        string File,
        int Line,
        int Start,
        int Version,
        string Data
    );
}
