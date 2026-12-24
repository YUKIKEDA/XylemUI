using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace XylemUI.Generators.Tests;

// The titles of actions in the action table (design §13.1, "The command palette", "The title"; design §7, "Shortcuts and actions"):
// the two generators run together, as they do in a build, since the dictionary a title names is generated in the same compilation.
public sealed class ActionTitleGeneratorTests
{
    private const string Template = """
        {
          "saveTitle": "Save file",
          "openTitle": "Open {name}",
          "@openTitle": { "placeholders": { "name": { "type": "String" } } }
        }
        """;

    private const string Dictionary = "[assembly: XylemUI.Messages(\"AppStrings\", Template = \"en\", Directory = \"l10n\")]\n";

    private const string TwoDictionaries = """

        [assembly: XylemUI.Messages("First.Texts", Template = "en", Directory = "l10n")]
        [assembly: XylemUI.Messages("Second.Texts", Template = "en", Directory = "l10n")]

        """;

    private static readonly CSharpParseOptions Options = new(LanguageVersion.Preview);

    private static readonly string Project = Path.Combine(Path.GetTempPath(), "xylemui-action-titles", "App");

    /// <summary>
    /// An action whose attribute names a message of a dictionary of its own assembly is given a title that reads the message.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library of root namespace <c>Demo</c> that declares the dictionary <c>AppStrings</c> with the message <c>saveTitle</c>,
    ///   and the action <c>demo::Save</c> with <c>TitleMessages = typeof(AppStrings), Title = nameof(AppStrings.SaveTitle)</c>.
    ///
    /// Steps:
    /// - Run the two generators; compile the result.
    ///
    /// Expected:
    /// - No diagnostic and no compiler error. The table gives the type the title
    ///   <c>static () => global::Demo.AppStrings.Use().Get().SaveTitle</c>, after its registration.
    /// </remarks>
    [Fact]
    public void Title_OfTheAssemblysDictionary_IsReadFromTheMessage()
    {
        Result result = Run(Action("TitleMessages = typeof(AppStrings), Title = nameof(AppStrings.SaveTitle)"));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        string table = result.Table;
        string title = "ActionRegistry.Title(typeof(global::Demo.Save), static () => global::Demo.AppStrings.Use().Get().SaveTitle);";
        Assert.Contains(title, table, StringComparison.Ordinal);
        Assert.True(
            table.IndexOf("Register(\"demo::Save\", typeof(global::Demo.Save)", StringComparison.Ordinal)
                < table.IndexOf(title, StringComparison.Ordinal)
        );
    }

    /// <summary>
    /// A title that names a message the dictionary does not have, or one with parameters, fails the build.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library of the first test, with <c>Title = nameof(AppStrings.Missing)</c>; another with
    ///   <c>Title = nameof(AppStrings.OpenTitle)</c>, whose message takes <c>name</c>.
    ///
    /// Steps:
    /// - Run the two generators on each; compile the results.
    ///
    /// Expected:
    /// - No diagnostic from the generators. The first: the compiler's CS0117 in the action's own source, at the
    ///   <c>nameof</c> (and the table's read of the message fails too). The second: the compiler's CS0428 in the generated
    ///   table, where it reads the method as a text, and no error elsewhere.
    /// </remarks>
    [Fact]
    public void Title_ThatIsNoMessageWithoutParameters_FailsTheBuild()
    {
        Result missing = Run(Action("TitleMessages = typeof(AppStrings), Title = nameof(AppStrings.Missing)"));
        Result method = Run(Action("TitleMessages = typeof(AppStrings), Title = nameof(AppStrings.OpenTitle)"));

        Assert.Empty(missing.GeneratorDiagnostics);
        Assert.Contains(missing.CompilerErrors, static d => d.Id == "CS0117" && Path.GetFileName(d.Location.SourceTree?.FilePath) == "Action.cs");

        Assert.Empty(method.GeneratorDiagnostics);
        Assert.NotEmpty(method.CompilerErrors);
        Assert.Contains(method.CompilerErrors, static d => d.Id == "CS0428");
        Assert.All(method.CompilerErrors, static d => Assert.EndsWith("Actions.g.cs", d.Location.SourceTree?.FilePath, StringComparison.Ordinal));
    }

    /// <summary>
    /// An attribute that gives one of <c>TitleMessages</c> and <c>Title</c> without the other is the error XYLEM033, and the
    /// action is registered without a title.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library of the first test, with <c>TitleMessages = typeof(AppStrings)</c> alone; another with
    ///   <c>Title = "SaveTitle"</c> alone.
    ///
    /// Steps:
    /// - Run the two generators on each.
    ///
    /// Expected:
    /// - Each: one XYLEM033 that names <c>Demo.Save</c>; the table registers <c>demo::Save</c> and gives no title.
    /// </remarks>
    [Theory]
    [InlineData("TitleMessages = typeof(AppStrings)")]
    [InlineData("Title = \"SaveTitle\"")]
    public void Title_NamedByHalf_IsAnError(string arguments)
    {
        Result result = Run(Action(arguments));

        Diagnostic diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("XYLEM033", diagnostic.Id);
        Assert.Contains("Demo.Save", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("Register(\"demo::Save\", typeof(global::Demo.Save)", result.Table, StringComparison.Ordinal);
        Assert.DoesNotContain("ActionRegistry.Title", result.Table, StringComparison.Ordinal);
    }

    /// <summary>
    /// A title of a dictionary of another assembly is read from it, and one the generator can check there is refused when the class
    /// is no dictionary (XYLEM034) or the message takes parameters (XYLEM035).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library <c>Demo.Strings</c> that declares the dictionary of the first test. Apps that reference it, each with one
    ///   action: one that names <c>SaveTitle</c>, one that names <c>OpenTitle</c>, and one whose <c>TitleMessages</c> is its own
    ///   class <c>Plain</c> with a text property <c>SaveTitle</c> and no <c>Use()</c>.
    ///
    /// Steps:
    /// - Run the two generators on each app.
    ///
    /// Expected:
    /// - The first: no diagnostic, no compiler error, and the title reads <c>global::Demo.AppStrings.Use().Get().SaveTitle</c>.
    ///   The second: one XYLEM035 that names <c>OpenTitle</c>. The third: one XYLEM034 that names <c>Plain</c>. Neither of the
    ///   two is given a title.
    /// </remarks>
    [Fact]
    public void Title_OfAReferencedDictionary_IsCheckedAndRead()
    {
        MetadataReference strings = Run("Demo.Strings", Dictionary, "Demo").Emit();
        const string Plain = "\nnamespace App { public sealed class Plain { public string SaveTitle => \"Save\"; } }\n";

        Result read = Run(
            "Demo.App",
            AppAction("TitleMessages = typeof(Demo.AppStrings), Title = nameof(Demo.AppStrings.SaveTitle)"),
            "App",
            strings
        );
        Result method = Run(
            "Demo.App",
            AppAction("TitleMessages = typeof(Demo.AppStrings), Title = nameof(Demo.AppStrings.OpenTitle)"),
            "App",
            strings
        );
        Result plain = Run("Demo.App", AppAction("TitleMessages = typeof(Plain), Title = nameof(Plain.SaveTitle)") + Plain, "App", strings);

        Assert.Empty(read.GeneratorDiagnostics);
        Assert.Empty(read.CompilerErrors);
        Assert.Contains(
            "ActionRegistry.Title(typeof(global::App.Save), static () => global::Demo.AppStrings.Use().Get().SaveTitle);",
            read.Table,
            StringComparison.Ordinal
        );

        Diagnostic parameters = Assert.Single(method.GeneratorDiagnostics);
        Assert.Equal("XYLEM035", parameters.Id);
        Assert.Contains("OpenTitle", parameters.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain("ActionRegistry.Title", method.Table, StringComparison.Ordinal);

        Diagnostic notMessages = Assert.Single(plain.GeneratorDiagnostics);
        Assert.Equal("XYLEM034", notMessages.Id);
        Assert.Contains("App.Plain", notMessages.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain("ActionRegistry.Title", plain.Table, StringComparison.Ordinal);
    }

    /// <summary>
    /// A title's dictionary is found by the name the attribute writes when two dictionaries of the assembly have one simple name:
    /// with its namespace, through a using, or from the namespace around the action.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library that declares the dictionaries <c>First.Texts</c> and <c>Second.Texts</c>, and one action that names the
    ///   message <c>SaveTitle</c> of one of them. The cases write the class with its namespace, with <c>global::</c>, through a using
    ///   of the file, a global using, a using in the action's namespace, and an alias of the class and of the namespace, and from a
    ///   namespace below the dictionary's. The two last have a using that is farther than the class they name.
    ///
    /// Steps:
    /// - Run the two generators on each; compile the result.
    ///
    /// Expected:
    /// - No diagnostic and no compiler error, so the compiler takes the same class; the title reads the dictionary of the case.
    /// </remarks>
    /// <param name="usings">What the file has before the dictionaries.</param>
    /// <param name="space">The namespace of the action, with the usings in it.</param>
    /// <param name="written">The class as the attribute writes it.</param>
    /// <param name="expected">The dictionary the title is read from.</param>
    [Theory]
    [InlineData("", "namespace App;", "First.Texts", "First.Texts")]
    [InlineData("", "namespace App;", "Second.Texts", "Second.Texts")]
    [InlineData("", "namespace App;", "global::Second.Texts", "Second.Texts")]
    [InlineData("using First;", "namespace App;", "Texts", "First.Texts")]
    [InlineData("using Second;", "namespace App;", "Texts", "Second.Texts")]
    [InlineData("global using Second;", "namespace App;", "Texts", "Second.Texts")]
    [InlineData("", "namespace App; using Second;", "Texts", "Second.Texts")]
    [InlineData("using T = Second.Texts;", "namespace App;", "T", "Second.Texts")]
    [InlineData("using S = Second;", "namespace App;", "S.Texts", "Second.Texts")]
    [InlineData("using First;", "namespace App; using Second;", "Texts", "Second.Texts")]
    [InlineData("using First;", "namespace Second.Actions;", "Texts", "Second.Texts")]
    public void Title_OfOneOfTwoDictionariesOfOneName_IsReadFromTheOneNamed(string usings, string space, string written, string expected)
    {
        Result result = Run(usings + TwoDictionaries + space + Titled(written));

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        Assert.Contains("), static () => global::" + expected + ".Use().Get().SaveTitle);", result.Table, StringComparison.Ordinal);
    }

    /// <summary>
    /// A name that refers to none, or to several, of the dictionaries of its simple name is the error XYLEM036, and a name that no
    /// dictionary has is XYLEM034: a title is never lost without an error of the generator.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The library of the test above. The action names <c>Texts</c> with no using, <c>Texts</c> with a using of both namespaces,
    ///   and <c>Others</c>, which is no dictionary.
    ///
    /// Steps:
    /// - Run the two generators on each.
    ///
    /// Expected:
    /// - One diagnostic each: XYLEM036 that names both dictionaries for the first two, XYLEM034 for the last. The table registers
    ///   the action and gives no title.
    /// </remarks>
    /// <param name="usings">What the file has before the dictionaries.</param>
    /// <param name="written">The class as the attribute writes it.</param>
    /// <param name="id">The diagnostic.</param>
    /// <param name="named">What its message names.</param>
    [Theory]
    [InlineData("", "Texts", "XYLEM036", "'First.Texts', 'Second.Texts'")]
    [InlineData("using First; using Second;", "Texts", "XYLEM036", "'First.Texts', 'Second.Texts'")]
    [InlineData("", "Others", "XYLEM034", "'Others'")]
    public void Title_OfADictionaryThatIsNotFound_IsAnError(string usings, string written, string id, string named)
    {
        Result result = Run(usings + TwoDictionaries + "namespace App;" + Titled(written));

        Diagnostic diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.Contains(named, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("Register(\"app::Save\", typeof(global::App.Save)", result.Table, StringComparison.Ordinal);
        Assert.DoesNotContain("ActionRegistry.Title", result.Table, StringComparison.Ordinal);
    }

    /// <summary>
    /// A dictionary of the assembly that is nearer than a referenced one of the same simple name is the one a title is read from, as
    /// the compiler takes it once the dictionary is generated.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A library that declares <c>Demo.AppStrings</c>. An app that references it, declares <c>App.AppStrings</c>, has a using of
    ///   <c>Demo</c> in its file, and names <c>AppStrings</c> from the namespace <c>App.Actions</c>; another whose action is in
    ///   <c>Other</c>.
    ///
    /// Steps:
    /// - Run the two generators on each app; compile the results.
    ///
    /// Expected:
    /// - No diagnostic and no compiler error. The first title reads <c>App.AppStrings</c>, the second <c>Demo.AppStrings</c>.
    /// </remarks>
    /// <param name="space">The namespace of the action.</param>
    /// <param name="expected">The dictionary the title is read from.</param>
    [Theory]
    [InlineData("App.Actions", "App.AppStrings")]
    [InlineData("Other", "Demo.AppStrings")]
    public void Title_NamedAsAReferencedDictionary_IsReadFromTheNearer(string space, string expected)
    {
        MetadataReference strings = Run("Demo.Strings", Dictionary, "Demo").Emit();

        Result result = Run("Demo.App", "using Demo;\n" + Dictionary + "namespace " + space + ";" + Titled("AppStrings"), "App", strings);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilerErrors);
        Assert.Contains("), static () => global::" + expected + ".Use().Get().SaveTitle);", result.Table, StringComparison.Ordinal);
    }

    // The action app::Save, titled by the message SaveTitle of a class.
    private static string Titled(string written) =>
        $"\n[XylemUI.Action(\"app::Save\", TitleMessages = typeof({written}), Title = nameof({written}.SaveTitle))] public sealed class Save : XylemUI.IAction;\n";

    // The library's source: the dictionary and the action demo::Save with the attribute's named arguments.
    private static string Action(string arguments) =>
        Dictionary + "namespace Demo { [XylemUI.Action(\"demo::Save\", " + arguments + ")] public sealed class Save : XylemUI.IAction; }\n";

    // An app's action app::Save with the attribute's named arguments.
    private static string AppAction(string arguments) =>
        "namespace App { [XylemUI.Action(\"app::Save\", " + arguments + ")] public sealed class Save : XylemUI.IAction; }\n";

    private static Result Run(string source) => Run("Demo.Lib", source, "Demo");

    // The two generators run on a library of the source, with the template's ARB in the project's l10n folder.
    private static Result Run(string assembly, string source, string rootNamespace, params MetadataReference[] references)
    {
        string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        IEnumerable<MetadataReference> platform = trusted
            .Split(Path.PathSeparator)
            .Where(static path =>
                Path.GetFileName(path) is "System.Runtime.dll" or "System.Private.CoreLib.dll" or "netstandard.dll" or "System.Collections.dll"
            )
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path));
        MetadataReference core = MetadataReference.CreateFromFile(typeof(IAction).Assembly.Location);
        CSharpCompilation compilation = CSharpCompilation.Create(
            assembly,
            [CSharpSyntaxTree.ParseText(source, Options, "Action.cs", cancellationToken: TestContext.Current.CancellationToken)],
            [.. platform, core, .. references],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)
        );
        var options = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["build_property.ProjectDir"] = Project + Path.DirectorySeparatorChar,
            ["build_property.RootNamespace"] = rootNamespace,
        };
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new MessagesGenerator().AsSourceGenerator(), new ActionTableGenerator().AsSourceGenerator()],
            [new TestText(Path.GetFullPath(Path.Combine(Project, "l10n", "app_en.arb")), Template)],
            Options,
            new TestOptionsProvider(new TestOptions(options))
        );
        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out Compilation updated,
            out ImmutableArray<Diagnostic> diagnostics,
            TestContext.Current.CancellationToken
        );
        GeneratorDriverRunResult run = driver.GetRunResult();
        string table = run.Results.SelectMany(static r => r.GeneratedSources)
            .Where(static s => s.HintName.EndsWith("Actions.g.cs", StringComparison.Ordinal))
            .Select(static s => s.SourceText.ToString())
            .SingleOrDefault()
            ?? string.Empty;
        return new Result(
            diagnostics,
            table,
            [.. updated.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error)],
            updated
        );
    }

    private sealed record Result(
        ImmutableArray<Diagnostic> GeneratorDiagnostics,
        string Table,
        ImmutableArray<Diagnostic> CompilerErrors,
        Compilation Compilation
    )
    {
        // The compiled assembly as a reference.
        public PortableExecutableReference Emit()
        {
            using var stream = new MemoryStream();
            Microsoft.CodeAnalysis.Emit.EmitResult emitted = Compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
            return MetadataReference.CreateFromImage(stream.ToArray());
        }
    }

    private sealed class TestText(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class TestOptions(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }

    private sealed class TestOptionsProvider(AnalyzerConfigOptions global) : AnalyzerConfigOptionsProvider
    {
        private static readonly TestOptions Empty = new([]);

        public override AnalyzerConfigOptions GlobalOptions { get; } = global;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Empty;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Empty;
    }
}
