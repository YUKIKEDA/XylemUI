using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace XylemUI.Analyzers.Tests;

// XYLEM140 (design §4.11, "書き手の版を上書きする時"): an override of one of the two forms of a message of a generated dictionary.
// The dictionary is written here as the generator writes it: the base marked GeneratedCode("XylemUI.Generators", "1"), a message
// without placeholders as a property, a message with them as a string form and a writer form, one with an element placeholder
// whose string form takes a string where the writer form takes the Element (design §4.11, "要素の差し込み"), and a locale's class
// that overrides them all. The base is partial, as the generator writes it, and the app's own part adds virtual methods that are
// no message: one with no parameter, one that returns a string, and one named as a message with two numbers.
public sealed class HalfOverrideAnalyzerTests
{
    private const string Dictionary = """
        using XylemUI;

        namespace Lib;

        [System.CodeDom.Compiler.GeneratedCode("XylemUI.Generators", "1")]
        public abstract partial class AppStrings
        {
            public virtual string Title => "Settings";

            public virtual string Greeting(string name) => "Hello, " + name;

            public virtual void Greeting(ref NodeTextWriter writer, string name) { }

            public virtual string Count(int n, string unit) => n + " " + unit;

            public virtual void Count(ref NodeTextWriter writer, int n, string unit) { }

            public virtual string PageOf(string page, long count) => "Page " + page + " of " + count;

            public virtual void PageOf(ref NodeTextWriter writer, Element page, long count) { }
        }

        public abstract partial class AppStrings
        {
            public virtual void OnRefresh() { }

            public virtual string Describe(int n) => n.ToString();

            public virtual void Greeting(int first, int second) { }
        }

        public class AppStringsJa : AppStrings
        {
            public override string Title => "設定";

            public override string Greeting(string name) => "こんにちは、" + name;

            public override void Greeting(ref NodeTextWriter writer, string name) { }

            public override string Count(int n, string unit) => n + unit;

            public override void Count(ref NodeTextWriter writer, int n, string unit) { }

            public override string PageOf(string page, long count) => page + " / " + count + " ページ";

            public override void PageOf(ref NodeTextWriter writer, Element page, long count) { }
        }

        """;

    /// <summary>
    /// A class that overrides the string form or the writer form of a message with placeholders and not the other is reported at
    /// the member, once for each message, whether it derives from the base, from a locale's class, or from an app's class that
    /// overrides both forms.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dictionary above in the same source. Cases: the string form of Greeting in a class of AppStrings; the writer form of
    ///   Greeting; the string form of Count; the string form of Greeting in a class of AppStringsJa; the writer form of Count in a
    ///   class of an app's class that overrides both forms of Count; the string form and the writer form of PageOf, whose element
    ///   placeholder is a string in one and an Element in the other; the string form of Greeting with an override of the app's
    ///   Greeting(int, int), which has the writer form's number of parameters and is no writer form.
    ///
    /// Steps:
    /// - Run the analyzer.
    ///
    /// Expected:
    /// - One XYLEM140, an error, at the member's name, whose message names the class, the form it overrides, and the form it does
    ///   not.
    /// </remarks>
    /// <param name="parent">The class the override derives from.</param>
    /// <param name="members">The override's members.</param>
    /// <param name="name">The message.</param>
    /// <param name="form">The form overridden.</param>
    /// <param name="other">The form not overridden.</param>
    [Theory]
    [InlineData("AppStrings", "public override string Greeting(string name) => name;", "Greeting", "string form", "writer form")]
    [InlineData("AppStrings", "public override void Greeting(ref NodeTextWriter writer, string name) { }", "Greeting", "writer form", "string form")]
    [InlineData("AppStrings", "public override string Count(int n, string unit) => unit;", "Count", "string form", "writer form")]
    [InlineData("AppStringsJa", "public override string Greeting(string name) => name;", "Greeting", "string form", "writer form")]
    [InlineData("Both", "public override void Count(ref NodeTextWriter writer, int n, string unit) { }", "Count", "writer form", "string form")]
    [InlineData("AppStrings", "public override string PageOf(string page, long count) => page;", "PageOf", "string form", "writer form")]
    [InlineData(
        "AppStrings",
        "public override string Greeting(string name) => name; public override void Greeting(int first, int second) { }",
        "Greeting",
        "string form",
        "writer form"
    )]
    [InlineData(
        "AppStringsJa",
        "public override void PageOf(ref NodeTextWriter writer, Element page, long count) { }",
        "PageOf",
        "writer form",
        "string form"
    )]
    public async Task OneForm_IsReported(string parent, string members, string name, string form, string other)
    {
        ImmutableArray<Diagnostic> diagnostics = await Harness.DiagnoseAsync(new HalfOverrideAnalyzer(), Dictionary + Override(parent, members));

        Diagnostic diagnostic = Assert.Single(diagnostics);
        Assert.Equal("XYLEM140", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(name, Harness.At(diagnostic));
        Assert.Equal(
            "'Mine' overrides the " + form + " of the message '" + name + "' and not its " + other + "; override both",
            diagnostic.GetMessage()
        );
    }

    /// <summary>
    /// One form of two messages gives one diagnostic for each.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A class of AppStrings that overrides the string form of Greeting and the writer form of Count.
    ///
    /// Steps:
    /// - Run the analyzer.
    ///
    /// Expected:
    /// - Two XYLEM140, at Greeting and at Count.
    /// </remarks>
    [Fact]
    public async Task OneFormOfTwoMessages_IsReportedForEach()
    {
        string members = """
            public override string Greeting(string name) => name;

                public override void Count(ref NodeTextWriter writer, int n, string unit) { }
            """;

        ImmutableArray<Diagnostic> diagnostics = await Harness.DiagnoseAsync(
            new HalfOverrideAnalyzer(),
            Dictionary + Override("AppStrings", members)
        );

        Assert.Equal(["Greeting", "Count"], diagnostics.Select(Harness.At));
        Assert.All(diagnostics, static d => Assert.Equal("XYLEM140", d.Id));
    }

    /// <summary>
    /// A dictionary in a referenced assembly is found by its attribute in the metadata, as an app's override of
    /// <c>PrimitiveStrings</c> finds it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The dictionary above compiled into an assembly the source references; a class of its AppStringsJa that overrides the
    ///   string form of Greeting, and one that overrides both forms.
    ///
    /// Steps:
    /// - Run the analyzer.
    ///
    /// Expected:
    /// - One XYLEM140, at the first class's Greeting.
    /// </remarks>
    [Fact]
    public async Task ADictionaryOfAnotherAssembly_IsFound()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);
        CSharpCompilation library = CSharpCompilation.Create(
            "Lib",
            [CSharpSyntaxTree.ParseText(Dictionary, Harness.Parse, cancellationToken: cancellation)],
            Harness.References,
            options
        );
        using var image = new MemoryStream();
        Assert.True(library.Emit(image, cancellationToken: cancellation).Success);
        string source =
            Override("AppStringsJa", "public override string Greeting(string name) => name;")
            + """

                public sealed class Whole : AppStringsJa
                {
                    public override string Greeting(string name) => name;

                    public override void Greeting(ref NodeTextWriter writer, string name) { }
                }
                """;
        CSharpCompilation app = CSharpCompilation.Create(
            "Demo",
            [CSharpSyntaxTree.ParseText("using XylemUI;\nusing Lib;\n\nnamespace Demo;\n" + source, Harness.Parse, cancellationToken: cancellation)],
            Harness.References.Add(MetadataReference.CreateFromImage(image.ToArray())),
            options
        );
        Assert.Empty(Harness.Errors(app));

        ImmutableArray<Diagnostic> diagnostics = await app.WithAnalyzers([new HalfOverrideAnalyzer()]).GetAnalyzerDiagnosticsAsync(cancellation);

        Diagnostic diagnostic = Assert.Single(diagnostics);
        Assert.Equal("XYLEM140", diagnostic.Id);
        Assert.Contains("'Mine'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    /// <summary>
    /// What is not one form of a message of a generated dictionary is not reported: both forms, a message without placeholders, an
    /// override of object's ToString, a class that overrides nothing of a class that overrides both, the same shape in a class
    /// the generator did not mark or marked with another tool's name, and a virtual method the app added to the dictionary's
    /// partial class.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases: both forms of Greeting in a class of AppStrings, and in one of AppStringsJa; both forms of PageOf, whose element
    ///   placeholder is a string in one and an Element in the other, in a class of AppStrings and in one of AppStringsJa; Title alone; ToString alone; a class of
    ///   the app's class that overrides both forms of Count, with no member; the string form of Greeting in a class of a copy of
    ///   AppStrings without the attribute, and in one of a copy whose attribute names another tool; each of the app's own virtual
    ///   methods of the dictionary's partial class (OnRefresh, Describe, Greeting(int, int)) alone.
    ///
    /// Steps:
    /// - Run the analyzer.
    ///
    /// Expected:
    /// - No diagnostic.
    /// </remarks>
    /// <param name="parent">The class the override derives from.</param>
    /// <param name="members">The override's members.</param>
    [Theory]
    [InlineData(
        "AppStrings",
        "public override string Greeting(string name) => name; public override void Greeting(ref NodeTextWriter writer, string name) { }"
    )]
    [InlineData(
        "AppStringsJa",
        "public override string Greeting(string name) => name; public override void Greeting(ref NodeTextWriter writer, string name) { }"
    )]
    [InlineData(
        "AppStrings",
        "public override string PageOf(string page, long count) => page; public override void PageOf(ref NodeTextWriter writer, Element page, long count) { }"
    )]
    [InlineData(
        "AppStringsJa",
        "public override string PageOf(string page, long count) => page; public override void PageOf(ref NodeTextWriter writer, Element page, long count) { }"
    )]
    [InlineData("AppStrings", "public override string Title => \"x\";")]
    [InlineData("AppStrings", "public override string ToString() => \"x\";")]
    [InlineData("Both", "")]
    [InlineData("Unmarked", "public override string Greeting(string name) => name;")]
    [InlineData("OtherTool", "public override string Greeting(string name) => name;")]
    [InlineData("AppStrings", "public override void OnRefresh() { }")]
    [InlineData("AppStrings", "public override string Describe(int n) => \"x\";")]
    [InlineData("AppStrings", "public override void Greeting(int first, int second) { }")]
    public async Task NotOneFormOfADictionary_IsNotReported(string parent, string members)
    {
        Assert.Empty(await Harness.DiagnoseAsync(new HalfOverrideAnalyzer(), Dictionary + Override(parent, members)));
    }

    // The override Mine, after an app's class that overrides both forms of Count (Both), and two copies of the base's shape that
    // are not a generated dictionary.
    private static string Override(string parent, string members) => $$"""
        public class Both : AppStrings
        {
            public override string Count(int n, string unit) => unit;

            public override void Count(ref NodeTextWriter writer, int n, string unit) { }
        }

        public abstract class Unmarked
        {
            public virtual string Greeting(string name) => name;

            public virtual void Greeting(ref NodeTextWriter writer, string name) { }
        }

        [System.CodeDom.Compiler.GeneratedCode("Other", "1")]
        public abstract class OtherTool
        {
            public virtual string Greeting(string name) => name;

            public virtual void Greeting(ref NodeTextWriter writer, string name) { }
        }

        public sealed class Mine : {{parent}}
        {
            {{members}}
        }

        """;
}
