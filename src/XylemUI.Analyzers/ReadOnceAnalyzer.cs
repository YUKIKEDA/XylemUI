using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace XylemUI.Analyzers;

/// <summary>
/// Reports XYLEM110: a <c>Get()</c> of a signal written directly in the argument of an API that has a reactive overload, on the side
/// that does not react (design §2.2, "Analyzers"). An API has a reactive overload when its type has a method of the same name whose
/// parameter at the same position is <c>Func&lt;T&gt;</c> or <c>IReadOnlySignal&lt;T&gt;</c> where this one takes <c>T</c>, and that
/// takes the call's other arguments as they are, or as such a function or signal too. A lambda inside the argument is not looked
/// into: that is the reactive form.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReadOnceAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rules.ReadOnce);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (
                start.Compilation.GetTypeByMetadataName(Names.ReadOnlySignal) is not { } readOnlySignal
                || start.Compilation.GetTypeByMetadataName(Names.Signal) is not { } signal
                || start.Compilation.GetTypeByMetadataName(Names.ComputedValue) is not { } computed
                || start.Compilation.GetTypeByMetadataName("System.Func`1") is not { } func
            )
            {
                return;
            }

            var types = new Types(readOnlySignal, signal, computed, func);
            start.RegisterOperationAction(operation => Analyze(operation, types), OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context, Types types)
    {
        var invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;
        foreach (IArgumentOperation argument in invocation.Arguments)
        {
            if (
                argument.ArgumentKind != ArgumentKind.Explicit
                || argument.Parameter is not { } parameter
                || !HasReactiveOverload(invocation, parameter, types)
            )
            {
                continue;
            }

            foreach (IOperation operation in Operations.OfFunction(argument.Value))
            {
                if (operation is IInvocationOperation read && IsGet(read.TargetMethod, types))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rules.ReadOnce, argument.Syntax.GetLocation(), method.Name));
                    break;
                }
            }
        }
    }

    private static bool HasReactiveOverload(IInvocationOperation invocation, IParameterSymbol parameter, Types types)
    {
        IMethodSymbol method = invocation.TargetMethod;
        foreach (ISymbol member in method.ContainingType.GetMembers(method.Name))
        {
            // The type parameters of two generic overloads are different symbols: the other one is read with the call's arguments.
            if (member is IMethodSymbol other && other.Arity == method.Arity && other.IsStatic == method.IsStatic)
            {
                IMethodSymbol overload = other.Arity == 0 ? other : other.Construct([.. method.TypeArguments]);
                if (
                    overload.Parameters.Length > parameter.Ordinal
                    && Follows(overload.Parameters[parameter.Ordinal].Type, parameter.Type, types)
                    && TakesTheOthers(overload, invocation, parameter, types)
                )
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Whether a parameter's type is a function or a signal of the other type.
    private static bool Follows(ITypeSymbol type, ITypeSymbol value, Types types) =>
        type is INamedTypeSymbol { TypeArguments.Length: 1 } wrapper
        && (Names.Is(wrapper, types.Func) || Names.Is(wrapper, types.ReadOnlySignal))
        && SymbolEqualityComparer.Default.Equals(wrapper.TypeArguments[0], value);

    // Whether the overload takes the call's other arguments where they are, and needs none the call does not give.
    private static bool TakesTheOthers(IMethodSymbol overload, IInvocationOperation invocation, IParameterSymbol parameter, Types types)
    {
        var given = new HashSet<int> { parameter.Ordinal };
        foreach (IArgumentOperation argument in invocation.Arguments)
        {
            if (argument.ArgumentKind == ArgumentKind.DefaultValue || argument.Parameter is not { } at || at.Ordinal == parameter.Ordinal)
            {
                continue;
            }

            if (at.Ordinal >= overload.Parameters.Length)
            {
                return false;
            }

            ITypeSymbol type = overload.Parameters[at.Ordinal].Type;
            if (!SymbolEqualityComparer.Default.Equals(type, at.Type) && !Follows(type, at.Type, types))
            {
                return false;
            }

            _ = given.Add(at.Ordinal);
        }

        foreach (IParameterSymbol needed in overload.Parameters)
        {
            if (!needed.IsOptional && !needed.IsParams && !given.Contains(needed.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsGet(IMethodSymbol method, Types types) =>
        method.Name == "Get"
        && method.Parameters.Length == 0
        && (
            Names.Is(method.ContainingType, types.ReadOnlySignal)
            || Names.Is(method.ContainingType, types.Signal)
            || Names.Is(method.ContainingType, types.Computed)
        );

    private sealed class Types(INamedTypeSymbol readOnlySignal, INamedTypeSymbol signal, INamedTypeSymbol computed, INamedTypeSymbol func)
    {
        public INamedTypeSymbol ReadOnlySignal { get; } = readOnlySignal;

        public INamedTypeSymbol Signal { get; } = signal;

        public INamedTypeSymbol Computed { get; } = computed;

        public INamedTypeSymbol Func { get; } = func;
    }
}
