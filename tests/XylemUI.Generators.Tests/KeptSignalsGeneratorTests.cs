using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XylemUI.Generators.Tests;

// The interceptors of Signal.Create and Signal.CreateList (design §2.13, "ホットリロード", the table of call names, row H1a), run
// through the compiler's API on sources written here. That an intercepted call returns the signal of its key is checked in the
// headless tests (XylemUI.Core.Tests, HotReloadKeysTests).
public sealed partial class KeptSignalsGeneratorTests
{
    // Each row of the table of call names, in one type: a field's and a property's initializer, a local, an assignment with = and
    // with ??=, an argument of a method and of a constructor, two calls with no name, a list signal, a lambda's expression body, a
    // return, and a member's expression body.
    private const string EveryRow = """
        using System;
        using XylemUI;

        namespace Demo;

        public sealed record Item(string Id);

        public sealed class Holder(Signal<double> value)
        {
            public Signal<double> Value { get; } = value;
        }

        public sealed class Panel
        {
            private readonly Signal<int> _field = Signal.Create(1);
            private Signal<int>? _lazy;
            private Signal<int>? _assigned;

            public Signal<bool> Open { get; } = Signal.Create(false);

            public object Build()
            {
                var count = Signal.Create(0);
                _assigned = Signal.Create(2);
                _ = (_lazy ??= Signal.Create(3));
                Take(Signal.Create("a"));
                var holder = new Holder(Signal.Create(4.0));
                Signal<int>[] unnamed = new[] { Signal.Create(5), Signal.Create(6) };
                var items = Signal.CreateList(new[] { new Item("x") }, static item => item.Id);
                Func<Signal<int>> later = () => Signal.Create(7);
                return (count, holder, unnamed, items, later);
            }

            public Signal<int> Made()
            {
                return Signal.Create(8);
            }

            public Signal<int> Body() => Signal.Create(9);

            private static void Take(Signal<string> value) => _ = value;
        }
        """;

    // One language version for the sources here and the generated ones, with the interceptors' namespace listed as
    // Directory.Build.props and XylemUI.Core.targets list it.
    private static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.Preview).WithFeatures([
        new KeyValuePair<string, string>("InterceptorsNamespaces", "XylemUI.Generated"),
    ]);

    /// <summary>
    /// Each row of the table of call names gives the call its name, with the member and the signal's type.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A type <c>Demo.Panel</c> with a call of each row of the table (<see cref="EveryRow"/>).
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic from the generator and no error from the compiler. The source holds the keys
    ///   <c>Demo.Panel/_field</c> and <c>Demo.Panel/Open</c> (an initializer: the member is the type), <c>Demo.Panel.Build/count</c>,
    ///   <c>/_assigned</c>, <c>/_lazy</c>, <c>/Take.value</c>, <c>/Holder.value</c>, <c>/#0</c>, <c>/#1</c>, <c>/items</c>, and
    ///   <c>/return</c> for the lambda, and <c>Demo.Panel.Made/return</c> and <c>Demo.Panel.Body/return</c>, each with the signal's
    ///   type after a colon; 13 interceptors, one place each.
    /// </remarks>
    [Fact]
    public void EachRowOfTheTable_NamesTheCall()
    {
        Result result = Run(EveryRow);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string source = Assert.Single(result.Sources);
        string[] expected =
        [
            "Demo.Panel/_field:XylemUI.Signal<int>",
            "Demo.Panel/Open:XylemUI.Signal<bool>",
            "Demo.Panel.Build/count:XylemUI.Signal<int>",
            "Demo.Panel.Build/_assigned:XylemUI.Signal<int>",
            "Demo.Panel.Build/_lazy:XylemUI.Signal<int>",
            "Demo.Panel.Build/Take.value:XylemUI.Signal<string>",
            "Demo.Panel.Build/Holder.value:XylemUI.Signal<double>",
            "Demo.Panel.Build/#0:XylemUI.Signal<int>",
            "Demo.Panel.Build/#1:XylemUI.Signal<int>",
            "Demo.Panel.Build/items:XylemUI.ListSignal<Demo.Item, string>",
            "Demo.Panel.Build/return:XylemUI.Signal<int>",
            "Demo.Panel.Made/return:XylemUI.Signal<int>",
            "Demo.Panel.Body/return:XylemUI.Signal<int>",
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), Keys(source).Order(StringComparer.Ordinal));
        Assert.Equal(13, Locations(source));
    }

    /// <summary>
    /// The interceptor calls <c>KeptSignals</c> while signals are kept and the intercepted method otherwise, with the same
    /// parameters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A method with one <c>Signal.Create</c> and one <c>Signal.CreateList</c>.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No error. The source has the two interceptors, generic as the methods they replace, each guarded by
    ///   <c>KeptSignals.IsActive</c> and calling <c>Signal.Create</c> or <c>Signal.CreateList</c> on the other branch, and each
    ///   marked for aggressive inlining, so that a published exe keeps no stub per call (design §2.13, "発行した exe").
    /// </remarks>
    [Fact]
    public void Interceptor_IsGuardedByTheSwitch()
    {
        Result result = Run(
            """
            using XylemUI;

            namespace Demo;

            public static class Parts
            {
                public static object Make()
                {
                    var value = Signal.Create(0);
                    var list = Signal.CreateList(new[] { 1, 2 }, static item => item);
                    return (value, list);
                }
            }
            """
        );

        Assert.Empty(result.CompilerErrors);
        string source = Assert.Single(result.Sources);
        Assert.Equal(
            2,
            source
                .Split('\n')
                .Count(static line =>
                    line.Trim()
                    == "[global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]"
                )
        );
        Assert.Contains(
            "<T>(T value, global::System.Collections.Generic.IEqualityComparer<T>? comparer = null) =>",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "global::XylemUI.KeptSignals.IsActive ? global::XylemUI.KeptSignals.Create(\"Demo.Parts.Make/value:XylemUI.Signal<int>\", value, comparer) : global::XylemUI.Signal.Create(value, comparer);",
            source,
            StringComparison.Ordinal
        );
        Assert.Contains("<T, TKey>(global::System.ReadOnlySpan<T> items, global::System.Func<T, TKey> key)", source, StringComparison.Ordinal);
        Assert.Contains(
            "global::XylemUI.KeptSignals.IsActive ? global::XylemUI.KeptSignals.CreateList(\"Demo.Parts.Make/list:XylemUI.ListSignal<int, int>\", items, key) : global::XylemUI.Signal.CreateList(items, key);",
            source,
            StringComparison.Ordinal
        );
    }

    /// <summary>
    /// An interceptor is named from its call's name, so a call that moves keeps its interceptor's name; two calls of one name share
    /// one interceptor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A method whose two lambdas each make a signal into a local <c>count</c>, and a method with one call; then the same source
    ///   with lines added before each call.
    ///
    /// Steps:
    /// - Run the generator on both sources; read the names of the interceptors.
    ///
    /// Expected:
    /// - No error in either. Two interceptors in each: one with two locations, for the two lambdas, and one with one; the names are
    ///   the same in both runs.
    /// </remarks>
    [Fact]
    public void InterceptorName_FollowsTheKey_NotThePlace()
    {
        const string Before = """
            using System;
            using XylemUI;

            namespace Demo;

            public static class Parts
            {
                public static object Twice()
                {
                    Func<object> first = () => { var count = Signal.Create(0); return count; };
                    Func<object> second = () => { var count = Signal.Create(1); return count; };
                    return (first, second);
                }

                public static object Once()
                {
                    var open = Signal.Create(false);
                    return open;
                }
            }
            """;
        string after = Before
            .Replace(
                "    public static object Twice()",
                "    // A line that moves every call.\n\n    public static object Twice()",
                StringComparison.Ordinal
            )
            .Replace("        var open", "        int unused = 0;\n        _ = unused;\n        var open", StringComparison.Ordinal);

        Result first = Run(Before);
        Result second = Run(after);

        Assert.Empty(first.CompilerErrors);
        Assert.Empty(second.CompilerErrors);
        string[] names = Names(Assert.Single(first.Sources));
        Assert.Equal(2, names.Length);
        Assert.Equal(names, Names(Assert.Single(second.Sources)));
        Assert.Equal(3, Locations(Assert.Single(first.Sources)));
    }

    /// <summary>
    /// The calls with no name are counted in the member's source order, and a named call between them is not counted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A method with an unnamed call (an element of an array), a call into a local, and two more unnamed calls (an operand of
    ///   <c>?:</c> and an element).
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - The keys are <c>#0</c>, <c>named</c>, <c>#1</c>, and <c>#2</c> of <c>Demo.Parts.Mixed</c>.
    /// </remarks>
    [Fact]
    public void UnnamedCalls_AreCountedInSourceOrder()
    {
        Result result = Run(
            """
            using XylemUI;

            namespace Demo;

            public static class Parts
            {
                public static object Mixed(bool flag)
                {
                    object[] first = new object[] { Signal.Create(0) };
                    var named = Signal.Create(1);
                    Signal<int>? maybe = flag ? Signal.Create(2) : null;
                    object[] last = new object[] { Signal.Create(3) };
                    return (first, named, maybe, last);
                }
            }
            """
        );

        Assert.Empty(result.CompilerErrors);
        Assert.Equal(
            [
                "Demo.Parts.Mixed/#0:XylemUI.Signal<int>",
                "Demo.Parts.Mixed/#1:XylemUI.Signal<int>",
                "Demo.Parts.Mixed/#2:XylemUI.Signal<int>",
                "Demo.Parts.Mixed/named:XylemUI.Signal<int>",
            ],
            Keys(Assert.Single(result.Sources)).Order(StringComparer.Ordinal)
        );
    }

    /// <summary>
    /// A method named Create of another type is not intercepted, and a compilation that cannot reach <c>KeptSignals</c> gets no
    /// source.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A compilation with XylemUI.Core whose only <c>Create</c> is a type's own; another, with no XylemUI.Core, whose own
    ///   <c>XylemUI.Signal</c> has a <c>Create</c>.
    ///
    /// Steps:
    /// - Run the generator on each.
    ///
    /// Expected:
    /// - No source and no error in either.
    /// </remarks>
    [Fact]
    public void OtherCreates_AndNoKeptSignals_GetNothing()
    {
        Result other = Run(
            """
            namespace Demo;

            public static class Factory
            {
                public static int Create(int value) => value;

                public static int Use() => Create(1);
            }
            """
        );
        Result alone = Run(
            """
            namespace XylemUI
            {
                public static class Signal
                {
                    public static int Create(int value) => value;
                }
            }

            namespace Demo
            {
                public static class Parts
                {
                    public static int Make() => XylemUI.Signal.Create(1);
                }
            }
            """,
            core: false
        );

        Assert.Empty(other.Sources);
        Assert.Empty(other.CompilerErrors);
        Assert.Empty(alone.Sources);
        Assert.Empty(alone.CompilerErrors);
    }

    // The keys the interceptors pass to KeptSignals, in the order of the source.
    private static string[] Keys(string source) => [.. KeyPattern().Matches(source).Select(static match => match.Groups[1].Value)];

    // The names of the interceptors.
    private static string[] Names(string source) => [.. NamePattern().Matches(source).Select(static match => match.Groups[1].Value)];

    private static int Locations(string source) => LocationPattern().Count(source);

    [GeneratedRegex("KeptSignals\\.Create(?:List)?\\(\"([^\"]+)\"")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("internal static [^ ]+ (Create(?:List)?_[0-9a-f]{8}(?:_[0-9]+)?)<")]
    private static partial Regex NamePattern();

    [GeneratedRegex("InterceptsLocation\\(1, ")]
    private static partial Regex LocationPattern();

    private static Result Run(string source, bool core = true)
    {
        // The reference assemblies of the running test: the framework's, and XylemUI.Core with Signal and KeptSignals.
        MetadataReference[] references = core ? [.. Platform(), MetadataReference.CreateFromFile(typeof(Signal).Assembly.Location)] : [.. Platform()];
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Demo",
            [CSharpSyntaxTree.ParseText(source, Options)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)
        );
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new KeptSignalsGenerator().AsSourceGenerator()], parseOptions: Options);
        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out Compilation updated,
            out ImmutableArray<Diagnostic> diagnostics,
            TestContext.Current.CancellationToken
        );
        GeneratorDriverRunResult run = driver.GetRunResult();
        return new Result(
            diagnostics,
            [.. run.GeneratedTrees.Select(static tree => tree.GetText().ToString())],
            [.. updated.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error)]
        );
    }

    // The framework's reference assemblies of the running test.
    private static IEnumerable<MetadataReference> Platform()
    {
        string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        return trusted
            .Split(Path.PathSeparator)
            .Where(static path =>
                Path.GetFileName(path) is "System.Runtime.dll" or "System.Private.CoreLib.dll" or "netstandard.dll" or "System.Collections.dll"
            )
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path));
    }

    private sealed record Result(
        ImmutableArray<Diagnostic> GeneratorDiagnostics,
        ImmutableArray<string> Sources,
        ImmutableArray<Diagnostic> CompilerErrors
    );
}
