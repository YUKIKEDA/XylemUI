using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XylemUI.Generators.Tests;

// The interceptors of the calls that make parts (design §12.6, "部品と、作ったコードの行"), run through the compiler's API on sources written
// here. That a node gets the line is checked in XylemUI.DevTools.Tests, DevToolsPlacesTests.
public sealed partial class CreationPlacesGeneratorTests
{
    private const string Folder = "/app/";

    // A library of controls, compiled on its own: each way a method can declare its parameters.
    private const string Library = """
        using System;
        using System.Collections.Generic;
        using XylemUI;

        namespace Lib;

        public delegate ReadOnlySpan<char> Part<T>(T value) where T : allows ref struct;

        public static class Controls
        {
            public static Element Plain(string @class, int width = 3) => default;
            public static Element Many(params ReadOnlySpan<Element> children) => default;
            public static Element Refs(ref int a, out int b, in int c, ref readonly int d, scoped ReadOnlySpan<int> e) { b = 0; return default; }
            public static Element Generic<T, TKey>(IReadOnlyList<T> items, Func<T, TKey> key, T? first = default) where T : class?, new() where TKey : notnull, IComparable<TKey> => default;
            public static Element Values<T, U>(T value, U? other) where T : unmanaged where U : struct => default;
            public static Element Spans<T>(Part<T>? part) where T : allows ref struct => default;
            public static Element Shapes<T>(T[] all, (T Item, int Count) pair, Dictionary<string, T>? named = null, params IEnumerable<T> more) => default;
            public static Element Scoped(scoped ref int a, scoped in int b) => default;
            public static unsafe Element Pointer(int* at) => default;
            public static ref Element Shared(Element[] all) => ref all[0];
            public static Element Dress(this Element element) => element;
            public static T Same<T>(T value) => value;
            public static T First<T>(IEnumerable<T> items) where T : struct => default;
            public static string NoPart() => "";
            internal static Element Hidden() => default;
            [Obsolete("old")]
            public static Element Old() => default;
        }

        public static class Of<T>
        {
            public static Element Make() => default;
            public static T Give() => default!;

            public static class Inner
            {
                public static Element Make() => default;
            }
        }
        """;

    private static readonly CSharpParseOptions Release = new CSharpParseOptions(LanguageVersion.Preview).WithFeatures([
        new KeyValuePair<string, string>("InterceptorsNamespaces", "XylemUI.Generated"),
    ]);

    private static readonly CSharpParseOptions Development = Release.WithFeatures([
        .. Release.Features,
        new KeyValuePair<string, string>("XylemUICreationPlaces", "true"),
    ]);

    /// <summary>
    /// Every form of a method's parameters can be intercepted, and a call that makes no part, or that a method outside the type cannot
    /// make, is left alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library with static methods that return an <c>Element</c>: with a name that is a keyword and a default value, with
    ///   <c>params</c>, with each kind of reference, generic with constraints, with its type parameter inside other types, obsolete; and with
    ///   an extension, a method that returns a text, two that return their type parameter, one that returns a reference, one that takes a
    ///   pointer, and those of a generic type and of a type inside it.
    /// - An app that calls each once, the generic ones for an <c>Element</c> where they return their type parameter, and one also from a
    ///   generic function; and a function of its own that returns an <c>Element</c>.
    ///
    /// Steps:
    /// - Run the generator; compile the result.
    ///
    /// Expected:
    /// - No diagnostic from the generator and no error or new warning from the compiler. The calls of the nine methods of the first
    ///   kind are intercepted, and no other.
    /// </remarks>
    [Fact]
    public void EveryFormOfAFactory_IsIntercepted()
    {
        Result result = Run(
            """
            using System;
            using XylemUI;
            using Lib;

            namespace Demo;

            public static class App
            {
                private sealed class Item { public string Id = ""; }

                public static Element Build()
                {
                    int a = 0, c = 0, d = 0;
                    _ = Controls.Plain("x");
                    _ = Controls.Many(Own(), Own());
                    _ = Controls.Refs(ref a, out int b, in c, in d, [1, 2]);
                    _ = Controls.Generic(new Item[0], static item => item.Id);
                    _ = Controls.Values(1, (int?)2);
                    _ = Controls.Spans<ReadOnlySpan<char>>(static text => text);
            #pragma warning disable CS0618
                    _ = Controls.Old();
            #pragma warning restore CS0618
                    _ = Controls.NoPart();
                    _ = Controls.Shapes(new[] { new Item() }, (new Item(), 1));
                    _ = Controls.Scoped(ref a, in c);
                    unsafe { _ = Controls.Pointer(&a); }
                    _ = Controls.Shared([Own()]);
                    _ = Controls.Same(Own());
                    _ = Controls.First([Own()]);
                    _ = Of<int>.Make();
                    _ = Of<Element>.Give();
                    _ = Of<int>.Inner.Make();
                    _ = Each(1);
                    return Own().Dress();
                }

                private static Element Each<T>(T item) where T : unmanaged => Controls.Values(item, (int?)2);

                private static Element Own() => default;
            }
            """
        );

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.Problems);
        Assert.Equal(
            ["Generic", "Many", "Old", "Plain", "Refs", "Scoped", "Shapes", "Spans", "Values", "Values"],
            Places(result).Select(static p => p.Method).Order(StringComparer.Ordinal)
        );
    }

    /// <summary>
    /// A call has the line of the method's name, the file, and the member that it is written in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box in a method, in a lambda and in a local function of it, in a property, in a field, and in a call that is broken over
    ///   three lines, where the method's name is on the second.
    ///
    /// Steps:
    /// - Run the generator.
    ///
    /// Expected:
    /// - Each has its own line and the name of its member; the file is the path of the source.
    /// </remarks>
    [Fact]
    public void ACall_HasItsLineAndItsMember()
    {
        Result result = Run(
            """
            using System;
            using XylemUI;
            using static XylemUI.Elements;

            namespace Demo;

            public sealed class Panel
            {
                private readonly Element _field = Box();

                public Element Content => Box();

                public Element Build()
                {
                    Func<Element> lambda = () => Box();
                    Element Local() => Box();
                    Element broken = XylemUI.Elements
                        .Box(
                        );
                    return Column(broken, lambda(), Local());
                }
            }
            """
        );

        Assert.Empty(result.Problems);
        Assert.Equal(
            [
                ("Demo.Panel._field", 9),
                ("Demo.Panel.Content", 11),
                ("Demo.Panel.Build", 15),
                ("Demo.Panel.Build", 16),
                ("Demo.Panel.Build", 18),
                ("Demo.Panel.Build", 20),
            ],
            Places(result).OrderBy(static p => p.Line).Select(static p => (p.Member, p.Line))
        );
        Assert.All(Places(result), static p => Assert.Equal(Folder + "App.cs", p.File));
    }

    /// <summary>
    /// The interceptors of a method that an edit leaves alone keep their names, also when the edit adds a call to another overload of it,
    /// or moves its lines.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two overloads of a method, with a box each; then the same source with a line and one more box in the first.
    ///
    /// Steps:
    /// - Run the generator on both.
    ///
    /// Expected:
    /// - The interceptor that has the line of the second overload has the same name in both, and the line it has now.
    /// </remarks>
    [Fact]
    public void AnEdit_KeepsTheNamesInOtherMethods()
    {
        const string Before = """
            using XylemUI;
            using static XylemUI.Elements;

            namespace Demo;

            public static class Parts
            {
                public static Element Make(int width) => Column(Box());

                public static Element Make(string id) => Box();
            }
            """;

        Result first = Run(Before);
        Result second = Run(Before.Replace("Column(Box());", "\n        Column(Box(), Box());", StringComparison.Ordinal));

        Assert.Empty(first.Problems);
        Assert.Empty(second.Problems);
        Place before = Assert.Single(Places(first), static p => p.Line == 10);
        Place after = Assert.Single(Places(second), static p => p.Line == 11);
        Assert.Equal(before.Name, after.Name);
        Assert.Equal(4, Places(second).Select(static p => p.Name).Distinct().Count());
    }

    /// <summary>
    /// Only a development build gets the code, and only with an XylemUI.Core that can take the lines.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box, compiled without the feature that <c>XylemUI.Core.targets</c> sets; and with it, where <c>XylemUI.Element</c> is of
    ///   another library, with no <c>XylemUI.CreationPlaces</c>.
    ///
    /// Steps:
    /// - Run the generator on each.
    ///
    /// Expected:
    /// - No source in either.
    /// </remarks>
    [Fact]
    public void AnyOtherBuild_GetsNothing()
    {
        const string App = """
            public static class App
            {
                public static XylemUI.Element Build() => XylemUI.Elements.Box();
            }
            """;
        MetadataReference old = Compile(
            "Old",
            "namespace XylemUI { public struct Element; public static class Elements { public static Element Box() => default; } }",
            [.. Platform()]
        );

        Assert.Empty(Run(App, options: Release).Sources);
        Assert.Empty(Run(App, references: [.. Platform(), old]).Sources);
        _ = Assert.Single(Run(App).Sources);
    }

    // What the generated code tells of each call, with the name of its interceptor.
    private static List<Place> Places(Result result) =>
        [
            .. PlacePattern()
                .Matches(Assert.Single(result.Sources))
                .Select(static m => new Place(
                    m.Groups[1].Value,
                    m.Groups[1].Value[..m.Groups[1].Value.IndexOf('_', StringComparison.Ordinal)],
                    m.Groups[2].Value,
                    m.Groups[3].Value,
                    int.Parse(m.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture)
                )),
        ];

    [GeneratedRegex("Element (\\w+)_Kept[<(][^{]*\\{[^{}]*?Enter\\(\"([^\"]*)\", \"([^\"]*)\", ([0-9]+), \"\\1\"\\)")]
    private static partial Regex PlacePattern();

    private static Result Run(string source, CSharpParseOptions? options = null, MetadataReference[]? references = null)
    {
        options ??= Development;
        if (references is null)
        {
            MetadataReference core = MetadataReference.CreateFromFile(typeof(Signal).Assembly.Location);
            references = [.. Platform(), core, Compile("Lib", Library, [.. Platform(), core])];
        }

        CancellationToken cancel = TestContext.Current.CancellationToken;
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Demo",
            [CSharpSyntaxTree.ParseText(source.ReplaceLineEndings("\n"), options, Folder + "App.cs", cancellationToken: cancel)],
            references,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                allowUnsafe: true,
                nullableContextOptions: NullableContextOptions.Enable
            )
        );
        string[] before = Problems(compilation, cancel);
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new CreationPlacesGenerator().AsSourceGenerator()], parseOptions: options);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation updated, out ImmutableArray<Diagnostic> diagnostics, cancel);
        return new Result(
            diagnostics,
            [.. driver.GetRunResult().GeneratedTrees.Select(static tree => tree.GetText().ToString())],
            [.. Problems(updated, cancel).Except(before)]
        );
    }

    private static string[] Problems(Compilation compilation, CancellationToken cancel) =>
        [.. compilation.GetDiagnostics(cancel).Where(static d => d.Severity >= DiagnosticSeverity.Warning).Select(static d => d.ToString())];

    private static PortableExecutableReference Compile(string name, string source, MetadataReference[] references)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        CSharpCompilation compilation = CSharpCompilation.Create(
            name,
            [CSharpSyntaxTree.ParseText(source, Release, cancellationToken: cancel)],
            references,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                allowUnsafe: true,
                nullableContextOptions: NullableContextOptions.Enable
            )
        );
        using var image = new MemoryStream();
        Assert.Empty(compilation.Emit(image, cancellationToken: cancel).Diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error));
        return MetadataReference.CreateFromImage(image.ToArray());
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

    private sealed record Result(ImmutableArray<Diagnostic> GeneratorDiagnostics, ImmutableArray<string> Sources, ImmutableArray<string> Problems);

    private sealed record Place(string Name, string Method, string Member, string File, int Line);
}
