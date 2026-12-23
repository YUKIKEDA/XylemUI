using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace XylemUI.Generators;

/// <summary>
/// Writes the message dictionaries an assembly declares with <c>[assembly: XylemUI.Messages]</c> (design §4.11, "メッセージの辞書"):
/// from the ARB files of each one's folder, an abstract class whose members return the template's texts, a class for each locale that
/// overrides what the locale translates, and <c>Use()</c>, which returns the object of the resolved locale's tables through a signal.
/// A message with placeholders gets a method that makes a string and one that writes into a <c>NodeTextWriter</c>. It also writes
/// the classes of the translations an assembly gives a dictionary of another one (<c>[assembly: XylemUI.MessageTranslations]</c>),
/// and adds the locales (design §4.11, "アセンブリをまたぐ辞書"): an app adds its own and those of the assemblies it references that
/// its locales take in a module initializer, and a library names its own for the apps.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class MessagesGenerator : IIncrementalGenerator
{
    private const string AttributeName = "XylemUI.MessagesAttribute";
    private const string TranslationsAttributeName = "XylemUI.MessageTranslationsAttribute";
    private const string LocalesAttributeName = "XylemUI.MessageLocalesAttribute";
    private const string BundleAttributeName = "XylemUI.MessageBundleAttribute";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<CompilationInfo> declarations = context.CompilationProvider.Select(
            static (compilation, _) => ReadCompilation(compilation)
        );
        IncrementalValueProvider<ProjectInfo> project = context.AnalyzerConfigOptionsProvider.Select(
            static (options, _) => ReadProject(options.GlobalOptions)
        );
        IncrementalValueProvider<ImmutableArray<ArbFile>> files = context
            .AdditionalTextsProvider.Where(static file => file.Path.EndsWith(".arb", StringComparison.OrdinalIgnoreCase))
            .Select(static (file, cancellation) => ArbReader.Read(file, cancellation))
            .Collect();
        IncrementalValueProvider<((CompilationInfo Compilation, ProjectInfo Project) Left, ImmutableArray<ArbFile> Files)> input = declarations
            .Combine(project)
            .Combine(files);

        // The sources come from the attributes with no place, so that an edit that only moves one writes nothing again; the
        // diagnostics come from the places (GeneratorSink).
        context.RegisterSourceOutput(
            input.Select(static (input, _) => (Compilation: Unplaced(input.Left.Compilation), input.Left.Project, input.Files)),
            static (output, input) => Write(GeneratorSink.ForSources(output), input.Compilation, input.Project, input.Files)
        );
        context.RegisterSourceOutput(
            input.Select(
                static (input, _) =>
                {
                    GeneratorSink sink = GeneratorSink.ForDiagnostics();
                    Write(sink, input.Left.Compilation, input.Left.Project, input.Files);
                    return sink.Diagnostics;
                }
            ),
            static (output, diagnostics) =>
            {
                foreach (DiagnosticInfo diagnostic in diagnostics)
                {
                    output.ReportDiagnostic(diagnostic.ToDiagnostic());
                }
            }
        );
    }

    // What the compilation gives with no place in the source: the places serve the diagnostics alone.
    private static CompilationInfo Unplaced(CompilationInfo compilation) =>
        compilation with
        {
            Declarations = new([.. compilation.Declarations.Select(static d => d with { Location = null })]),
            Translations = new([.. compilation.Translations.Select(static t => t with { Location = null })]),
            Locales = new([.. compilation.Locales.Select(static l => l with { Location = null })]),
        };

    private static CompilationInfo ReadCompilation(Compilation compilation)
    {
        bool isApp = ActionTableGenerator.IsApp(compilation);
        var translations = ImmutableArray.CreateBuilder<TranslationsInfo>();
        var locales = ImmutableArray.CreateBuilder<LocalesInfo>();
        foreach (AttributeData attribute in compilation.Assembly.GetAttributes())
        {
            string? kind = attribute.AttributeClass?.ToDisplayString();
            if (kind == TranslationsAttributeName)
            {
                translations.Add(ReadTranslations(attribute, compilation));
            }
            else if (kind == LocalesAttributeName && isApp)
            {
                // MessageLocales(null) gives an array argument with no values (a default ImmutableArray): it declares nothing.
                ImmutableArray<TypedConstant> values =
                    attribute.ConstructorArguments.Length == 1
                    && attribute.ConstructorArguments[0].Kind == TypedConstantKind.Array
                    && !attribute.ConstructorArguments[0].Values.IsDefault
                        ? attribute.ConstructorArguments[0].Values
                        : ImmutableArray<TypedConstant>.Empty;
                SyntaxReference? syntax = attribute.ApplicationSyntaxReference;
                locales.Add(
                    new LocalesInfo(
                        new EquatableArray<string>([.. values.Select(static v => v.Value as string ?? string.Empty)]),
                        syntax is null ? null : LocationInfo.From(Location.Create(syntax.SyntaxTree, syntax.Span))
                    )
                );
            }
        }

        return new CompilationInfo(
            isApp,
            compilation.AssemblyName ?? "Assembly",
            ActionTableGenerator.Identifier(compilation.AssemblyName ?? "Assembly"),
            ReadDeclarations(compilation),
            new EquatableArray<TranslationsInfo>(translations.ToImmutable()),
            new EquatableArray<LocalesInfo>(locales.ToImmutable()),
            new EquatableArray<ReferencedBundle>(isApp ? ReadReferenced(compilation) : ImmutableArray<ReferencedBundle>.Empty)
        );
    }

    // An attribute of translations: the dictionary's base as the attribute names it, with what the classes of the translations take
    // from it. The base is one the generator wrote in another assembly: an abstract class with the generator's GeneratedCode attribute
    // and a protected constructor of the tables, whose assembly declares it with [assembly: Messages] (which gives its template).
    private static TranslationsInfo ReadTranslations(AttributeData attribute, Compilation compilation)
    {
        ITypeSymbol? argument = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as ITypeSymbol : null;
        string? directory = null;
        string? templateDirectory = null;
        bool missingKeysAreUntranslated = false;
        foreach (KeyValuePair<string, TypedConstant> named in attribute.NamedArguments)
        {
            if (named.Key == "Directory")
            {
                directory = named.Value.Value as string;
            }
            else if (named.Key == "TemplateDirectory")
            {
                templateDirectory = named.Value.Value as string;
            }
            else if (named.Key == "MissingKeysAreUntranslated")
            {
                missingKeysAreUntranslated = named.Value.Value is true;
            }
        }

        SyntaxReference? syntax = attribute.ApplicationSyntaxReference;
        LocationInfo? location = syntax is null ? null : LocationInfo.From(Location.Create(syntax.SyntaxTree, syntax.Span));
        string shown = argument?.ToDisplayString() ?? "null";
        IMethodSymbol? constructor = argument is INamedTypeSymbol type ? DictionaryConstructor(type) : null;
        bool foreign = argument is not null && !SymbolEqualityComparer.Default.Equals(argument.ContainingAssembly, compilation.Assembly);
        if (constructor is null || !foreign)
        {
            return new TranslationsInfo(shown, null, null, false, null, directory, templateDirectory, missingKeysAreUntranslated, location);
        }

        INamedTypeSymbol dictionary = (INamedTypeSymbol)argument!;
        string? space = dictionary.ContainingNamespace.IsGlobalNamespace ? null : dictionary.ContainingNamespace.ToDisplayString();
        return new TranslationsInfo(
            shown,
            space,
            dictionary.Name,
            constructor.Parameters.Length == 2,
            TemplateOf(dictionary),
            directory,
            templateDirectory,
            missingKeysAreUntranslated,
            location
        );
    }

    // The protected constructor of a dictionary's base that the generator wrote: of the tables, or of the tables and the 24-hour
    // setting. Null for a type that is no such base.
    private static IMethodSymbol? DictionaryConstructor(INamedTypeSymbol type)
    {
        bool generated = type.GetAttributes()
            .Any(static a =>
                a.AttributeClass?.ToDisplayString() == "System.CodeDom.Compiler.GeneratedCodeAttribute"
                && a.ConstructorArguments.Length == 2
                && a.ConstructorArguments[0].Value as string == "XylemUI.Generators"
            );
        if (!generated || type.TypeKind != TypeKind.Class || !type.IsAbstract || type.IsGenericType || type.ContainingType is not null)
        {
            return null;
        }

        return type.InstanceConstructors.FirstOrDefault(static c =>
            c.DeclaredAccessibility == Accessibility.Protected
            && c.Parameters.Length is 1 or 2
            && c.Parameters[0].Type.ToDisplayString() == "XylemUI.LocaleData"
            && (c.Parameters.Length == 1 || c.Parameters[1].Type.SpecialType == SpecialType.System_Boolean)
        );
    }

    // The template's locale of a dictionary of another assembly: the Template of the [assembly: Messages] of its assembly that names
    // it, by its full name, or by its name alone when the attribute writes no namespace (the class is then in the project's root
    // namespace, which the metadata does not keep).
    private static string? TemplateOf(INamedTypeSymbol dictionary)
    {
        string full = dictionary.ToDisplayString();
        string? alone = null;
        foreach (AttributeData attribute in dictionary.ContainingAssembly.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != AttributeName || attribute.ConstructorArguments.Length != 1)
            {
                continue;
            }

            string? name = attribute.ConstructorArguments[0].Value as string;
            string? template = attribute.NamedArguments.FirstOrDefault(static n => n.Key == "Template").Value.Value as string;
            if (name == full)
            {
                return template;
            }

            if (name == dictionary.Name)
            {
                alone ??= template;
            }
        }

        return alone;
    }

    // The locales that the assemblies an app references give the dictionaries ([assembly: MessageBundle]), with each dictionary's
    // template, in the order of the assemblies' names.
    private static ImmutableArray<ReferencedBundle> ReadReferenced(Compilation compilation)
    {
        var bundles = ImmutableArray.CreateBuilder<ReferencedBundle>();
        foreach (IAssemblySymbol reference in compilation.SourceModule.ReferencedAssemblySymbols.OrderBy(static r => r.Name, StringComparer.Ordinal))
        {
            foreach (AttributeData attribute in reference.GetAttributes())
            {
                if (
                    attribute.AttributeClass?.ToDisplayString() != BundleAttributeName
                    || attribute.ConstructorArguments.Length != 4
                    || attribute.ConstructorArguments[0].Value is not INamedTypeSymbol dictionary
                    || attribute.ConstructorArguments[1].Value is not string locale
                    || attribute.ConstructorArguments[2].Value is not INamedTypeSymbol registration
                    || attribute.ConstructorArguments[3].Value is not string method
                )
                {
                    continue;
                }

                bundles.Add(
                    new ReferencedBundle(
                        dictionary.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        dictionary.ToDisplayString(),
                        TemplateOf(dictionary),
                        locale,
                        registration.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        method,
                        reference.Name
                    )
                );
            }
        }

        return bundles.ToImmutable();
    }

    private static EquatableArray<DeclarationInfo> ReadDeclarations(Compilation compilation)
    {
        var declarations = ImmutableArray.CreateBuilder<DeclarationInfo>();
        foreach (AttributeData attribute in compilation.Assembly.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != AttributeName)
            {
                continue;
            }

            string? name = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
            string? template = null;
            string? directory = null;
            foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments)
            {
                if (argument.Key == "Template")
                {
                    template = argument.Value.Value as string;
                }
                else if (argument.Key == "Directory")
                {
                    directory = argument.Value.Value as string;
                }
            }

            SyntaxReference? syntax = attribute.ApplicationSyntaxReference;
            declarations.Add(
                new DeclarationInfo(
                    name,
                    template,
                    directory,
                    syntax is null ? null : LocationInfo.From(Location.Create(syntax.SyntaxTree, syntax.Span))
                )
            );
        }

        return new EquatableArray<DeclarationInfo>(declarations.ToImmutable());
    }

    // The project's folder and root namespace, which the SDK shows the compiler by default (Microsoft.NET.Sdk.Analyzers.targets of the
    // .NET 10 SDK lists RootNamespace and ProjectDir as CompilerVisibleProperty).
    private static ProjectInfo ReadProject(AnalyzerConfigOptions options)
    {
        _ = options.TryGetValue("build_property.ProjectDir", out string? folder);
        _ = options.TryGetValue("build_property.RootNamespace", out string? rootNamespace);
        return new ProjectInfo(string.IsNullOrEmpty(folder) ? null : folder, string.IsNullOrEmpty(rootNamespace) ? null : rootNamespace);
    }

    private static void Write(GeneratorSink output, CompilationInfo compilation, ProjectInfo project, ImmutableArray<ArbFile> files)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var written = new List<MessageDictionary>();
        foreach (DeclarationInfo declaration in compilation.Declarations)
        {
            var builder = new DictionaryBuilder(output, project, files, names, declaration.Name ?? string.Empty);
            MessageDictionary? dictionary = builder.Build(declaration);
            if (dictionary is not null)
            {
                if (output.WritesSources)
                {
                    MessagesWriter.Write(output, dictionary);
                }

                written.Add(dictionary);
            }
        }

        foreach (TranslationsInfo translations in compilation.Translations)
        {
            string shown = translations.Name is null ? translations.DisplayName : Full(translations.Namespace, translations.Name);
            var builder = new DictionaryBuilder(output, project, files, names, shown);
            MessageDictionary? dictionary = builder.BuildTranslations(translations);
            if (dictionary is not null)
            {
                if (output.WritesSources)
                {
                    MessagesWriter.Write(output, dictionary);
                }

                written.Add(dictionary);
            }
        }

        MessageRegistration.Write(output, compilation, written);
    }

    private static string Full(string? space, string name) => space is null ? name : space + "." + name;

    // Reads one dictionary from its attribute and its ARB files, and reports what is wrong; null when an error was reported, so that
    // no code is written that would not compile. The dictionary is one the assembly declares (Build), or the translations it gives a
    // dictionary of another assembly (BuildTranslations), whose base is not written.
    private sealed class DictionaryBuilder(
        GeneratorSink output,
        ProjectInfo project,
        ImmutableArray<ArbFile> files,
        HashSet<string> names,
        string shownName
    )
    {
        private static readonly HashSet<string> Reserved = new(MessagesWriter.PublicMembers, StringComparer.Ordinal)
        {
            "Equals",
            "GetHashCode",
            "ToString",
            "GetType",
            "MemberwiseClone",
            "ReferenceEquals",
            "Finalize",
        };

        private bool _failed;

        // For translations, whether the base in the other assembly takes the 24-hour setting: a format that reads it needs it.
        private bool? _baseHours;

        public MessageDictionary? Build(DeclarationInfo declaration)
        {
            Location attribute = declaration.Location?.ToLocation() ?? Location.None;
            string shown = declaration.Name ?? string.Empty;
            if (!TryName(declaration, out string? space, out string? name))
            {
                Report(
                    MessageDiagnostics.BadDeclaration,
                    attribute,
                    shown,
                    "has a name that is not a C# identifier, or one with a namespace before it"
                );
                return null;
            }

            // C# allows no member with the name of its class (CS0542).
            if (MessagesWriter.IsMemberOfBase(name!))
            {
                Report(MessageDiagnostics.BadDeclaration, attribute, shown, "names the class '" + name + "' as the generator names a member of it");
                return null;
            }

            string full = Full(space, name!);
            if (!names.Add(full))
            {
                Report(MessageDiagnostics.BadDeclaration, attribute, shown, "names the class '" + full + "' of another dictionary of the assembly");
                return null;
            }

            if (declaration.Template is null || LocaleTag.TryParse(declaration.Template.Replace('_', '-')) is not { } template)
            {
                string wrong = declaration.Template is null
                    ? "has no Template, the locale of the template's ARB file"
                    : "has the Template '" + declaration.Template + "', which is not a well-formed language tag";
                Report(MessageDiagnostics.BadDeclaration, attribute, shown, wrong);
                return null;
            }

            if (declaration.Directory is null)
            {
                Report(MessageDiagnostics.BadDeclaration, attribute, shown, "has no Directory, the folder of its ARB files");
                return null;
            }

            if (project.Folder is null)
            {
                Report(
                    MessageDiagnostics.BadDeclaration,
                    attribute,
                    shown,
                    "names a Directory, and the project's folder (build_property.ProjectDir) is not known"
                );
                return null;
            }

            List<ArbFile> own = FilesOf(declaration.Directory);
            if (own.Count == 0)
            {
                Report(
                    MessageDiagnostics.BadDeclaration,
                    attribute,
                    shown,
                    "names the Directory '" + declaration.Directory + "', which has no ARB file among the project's AdditionalFiles"
                );
                return null;
            }

            List<Bundle> bundles = ReadBundles(own.OrderBy(static file => file.Path, StringComparer.Ordinal));
            if (_failed)
            {
                return null;
            }

            Bundle? templateBundle = bundles.FirstOrDefault(bundle => bundle.Locale == template);
            if (templateBundle is null)
            {
                Report(
                    MessageDiagnostics.BadDeclaration,
                    attribute,
                    shown,
                    "has the Template '" + template.Tag + "', and its Directory has no ARB file of that locale"
                );
                return null;
            }

            foreach (Bundle bundle in bundles)
            {
                string locale = MessagesWriter.ClassOf(full, bundle);
                if (!names.Add(locale))
                {
                    string wrong =
                        "has the locale '" + bundle.Locale.Tag + "', whose class '" + locale + "' is one of another dictionary of the assembly";
                    Report(MessageDiagnostics.BadDeclaration, attribute, shown, wrong);
                    return null;
                }
            }

            CheckLanguages(bundles);

            // The entry of each bundle comes first: a plural's categories are those of the locale's rules (XYLEM023, XYLEM024).
            foreach (Bundle bundle in bundles)
            {
                bundle.Entry = CldrLocaleMap.Map(bundle.Locale);
                if (bundle.Entry < 0)
                {
                    Report(MessageDiagnostics.NotCldr, bundle.LocaleLocation, bundle.Locale.Tag);
                }
            }

            List<MessageDefinition> messages = ReadTemplate(templateBundle, name!, bundles);
            if (_failed)
            {
                return null;
            }

            foreach (Bundle bundle in bundles)
            {
                if (!ReferenceEquals(bundle, templateBundle))
                {
                    ReadTranslation(bundle, messages);
                }
            }

            CheckUntranslated(bundles, templateBundle, messages);

            return _failed ? null : new MessageDictionary(space, name!, templateBundle, bundles, messages, null);
        }

        // The translations of a dictionary of another assembly (design §4.11, "アセンブリをまたぐ辞書"): the files of Directory, read
        // against the dictionary's template, the file of the template's locale in TemplateDirectory. The template comes first, so
        // that a translation of its locale is two files of one locale (XYLEM014), and a locale of a region of the template's language
        // derives from the base when the template is that language alone.
        public MessageDictionary? BuildTranslations(TranslationsInfo translations)
        {
            Location attribute = translations.Location?.ToLocation() ?? Location.None;
            string shown = translations.DisplayName;
            if (translations.Name is null)
            {
                Report(
                    MessageDiagnostics.BadTranslations,
                    attribute,
                    shown,
                    "names no base class of a message dictionary that another assembly declares with [assembly: Messages]"
                );
                return null;
            }

            if (!names.Add("translations of " + shownName))
            {
                Report(
                    MessageDiagnostics.BadTranslations,
                    attribute,
                    shown,
                    "names the dictionary of another [assembly: MessageTranslations] of the assembly"
                );
                return null;
            }

            if (translations.Template is null || LocaleTag.TryParse(translations.Template.Replace('_', '-')) is not { } template)
            {
                Report(MessageDiagnostics.BadTranslations, attribute, shown, "names a dictionary whose assembly gives it no well-formed Template");
                return null;
            }

            if (translations.Directory is null || translations.TemplateDirectory is null)
            {
                string missing = translations.Directory is null
                    ? "Directory, the folder of its ARB files"
                    : "TemplateDirectory, the folder of the template's ARB file";
                Report(MessageDiagnostics.BadTranslations, attribute, shown, "has no " + missing);
                return null;
            }

            if (project.Folder is null)
            {
                Report(
                    MessageDiagnostics.BadTranslations,
                    attribute,
                    shown,
                    "names folders, and the project's folder (build_property.ProjectDir) is not known"
                );
                return null;
            }

            List<ArbFile> own = FilesOf(translations.Directory);
            ArbFile? templateFile = FilesOf(translations.TemplateDirectory).FirstOrDefault(file => FileLocale(file) == template);
            if (templateFile is null)
            {
                string wrong =
                    "names the TemplateDirectory '"
                    + translations.TemplateDirectory
                    + "', which has no ARB file of the template's locale '"
                    + template.Tag
                    + "' among the project's AdditionalFiles";
                Report(MessageDiagnostics.BadTranslations, attribute, shown, wrong);
                return null;
            }

            own.RemoveAll(file => SamePath(file.Path, templateFile.Path));
            if (own.Count == 0)
            {
                Report(
                    MessageDiagnostics.BadTranslations,
                    attribute,
                    shown,
                    "names the Directory '" + translations.Directory + "', which has no ARB file among the project's AdditionalFiles"
                );
                return null;
            }

            _baseHours = translations.Hours;
            List<Bundle> bundles = ReadBundles(own.OrderBy(static file => file.Path, StringComparer.Ordinal).Prepend(templateFile));
            Bundle? templateBundle = bundles.FirstOrDefault(bundle => bundle.Locale == template);
            if (_failed || templateBundle is null)
            {
                return null;
            }

            // The assembly's own dictionaries come first, so a name taken is one of theirs (CS0101).
            foreach (Bundle bundle in bundles.Where(bundle => !ReferenceEquals(bundle, templateBundle)))
            {
                string locale = MessagesWriter.ClassOf(shownName, bundle);
                if (!names.Add(locale))
                {
                    string wrong =
                        "has the locale '" + bundle.Locale.Tag + "', whose class '" + locale + "' is one of a dictionary the assembly declares";
                    Report(MessageDiagnostics.BadTranslations, attribute, shown, wrong);
                    return null;
                }
            }

            CheckLanguages(bundles);
            foreach (Bundle bundle in bundles)
            {
                bundle.Entry = CldrLocaleMap.Map(bundle.Locale);
                if (bundle.Entry < 0 && !ReferenceEquals(bundle, templateBundle))
                {
                    Report(MessageDiagnostics.NotCldr, bundle.LocaleLocation, bundle.Locale.Tag);
                }
            }

            List<MessageDefinition> messages = ReadTemplate(templateBundle, translations.Name, bundles);
            if (_failed)
            {
                return null;
            }

            foreach (Bundle bundle in bundles)
            {
                if (!ReferenceEquals(bundle, templateBundle))
                {
                    ReadTranslation(bundle, messages);
                }
            }

            if (translations.MissingKeysAreUntranslated)
            {
                FindUntranslated(bundles, templateBundle, messages);
            }
            else
            {
                CheckUntranslated(bundles, templateBundle, messages);
            }

            return _failed
                ? null
                : new MessageDictionary(translations.Namespace, translations.Name, templateBundle, bundles, messages, translations.Hours);
        }

        // The ARB files among the AdditionalFiles that sit in a folder relative to the project's.
        private List<ArbFile> FilesOf(string directory)
        {
            // A folder is written with / or \ whatever the OS, as MSBuild takes both in a path of a project.
            string folder = Normalize(Path.Combine(project.Folder!, directory.Replace('\\', '/')));
            return [.. files.Where(file => SamePath(Normalize(Path.GetDirectoryName(file.Path) ?? string.Empty), folder))];
        }

        // A file's locale as ReadBundles reads it, with nothing reported: the files of another assembly's folder were reported where
        // that assembly was built.
        private static LocaleTag? FileLocale(ArbFile file)
        {
            if (file.Error is not null)
            {
                return null;
            }

            LocaleTag? fromName = NameLocale(Path.GetFileNameWithoutExtension(file.Path));
            return file.Locale is { } attribute ? LocaleTag.TryParse(attribute.Value.Replace('_', '-')) : fromName;
        }

        private bool TryName(DeclarationInfo declaration, out string? space, out string? name)
        {
            space = null;
            name = null;
            string? written = declaration.Name;
            if (string.IsNullOrEmpty(written))
            {
                return false;
            }

            int dot = written!.LastIndexOf('.');
            name = dot < 0 ? written : written.Substring(dot + 1);
            space = dot < 0 ? project.RootNamespace : written.Substring(0, dot);
            if (!IsIdentifier(name))
            {
                return false;
            }

            return space is null || space.Split('.').All(IsIdentifier);
        }

        // The bundles of the files: each file's locale, with the errors of the files and of their locales reported.
        private List<Bundle> ReadBundles(IEnumerable<ArbFile> own)
        {
            var bundles = new List<Bundle>();
            foreach (ArbFile file in own)
            {
                if (file.Error is not null)
                {
                    Report(MessageDiagnostics.Unreadable, file.ErrorLocation?.ToLocation() ?? Location.None, Path.GetFileName(file.Path), file.Error);
                    continue;
                }

                Location start = Location.Create(file.Path, default, default);
                LocaleTag? fromName = NameLocale(Path.GetFileNameWithoutExtension(file.Path));
                LocaleTag? locale = fromName;
                Location where = start;
                if (file.Locale is { } attribute)
                {
                    where = attribute.Location.ToLocation();
                    locale = LocaleTag.TryParse(attribute.Value.Replace('_', '-'));
                    if (locale is null)
                    {
                        Report(
                            MessageDiagnostics.BadLocale,
                            where,
                            Path.GetFileName(file.Path),
                            "has the @@locale '" + attribute.Value + "', which is not a well-formed language tag"
                        );
                        continue;
                    }

                    if (fromName is not null && fromName != locale)
                    {
                        Report(
                            MessageDiagnostics.BadLocale,
                            where,
                            Path.GetFileName(file.Path),
                            "has the @@locale '" + locale.Tag + "', and its name ends with the locale '" + fromName.Tag + "'"
                        );
                        continue;
                    }
                }

                if (locale is null)
                {
                    Report(
                        MessageDiagnostics.BadLocale,
                        start,
                        Path.GetFileName(file.Path),
                        "has no @@locale, and its name does not end with a locale after an underscore (app_ja.arb)"
                    );
                    continue;
                }

                Bundle? same = bundles.FirstOrDefault(bundle => bundle.Locale == locale);
                if (same is not null)
                {
                    Report(
                        MessageDiagnostics.TwoFiles,
                        where,
                        shownName,
                        locale.Tag,
                        Path.GetFileName(same.File.Path),
                        Path.GetFileName(file.Path),
                        string.Empty
                    );
                    continue;
                }

                var bundle = new Bundle(locale, file, where);

                // Two locales of a region found by one locale (zh-TW and zh-Hant-TW are both zh-Hant-TW with its likely script): one of
                // the two classes would never be chosen.
                Bundle? found = bundle.IsRegion ? bundles.FirstOrDefault(other => other.IsRegion && other.Key == bundle.Key) : null;
                if (found is not null)
                {
                    Report(
                        MessageDiagnostics.TwoFiles,
                        where,
                        shownName,
                        bundle.Key.Tag,
                        Path.GetFileName(found.File.Path),
                        Path.GetFileName(file.Path),
                        " (" + found.Locale.Tag + " and " + locale.Tag + ", with their likely script)"
                    );
                    continue;
                }

                bundles.Add(bundle);
            }

            return bundles;
        }

        // The locale at the end of a file's name, as Flutter's gen-l10n finds it: after the first underscore whose rest is a tag of a
        // language CLDR knows (app_zh_TW is zh-TW; my_app_ja is ja, since app is no language).
        private static LocaleTag? NameLocale(string name)
        {
            for (int i = name.IndexOf('_'); i >= 0; i = name.IndexOf('_', i + 1))
            {
                LocaleTag? locale = LocaleTag.TryParse(name.Substring(i + 1).Replace('_', '-'));
                if (locale is not null && CldrLocaleMap.IsKnownLanguage(locale.Language))
                {
                    return locale;
                }
            }

            return null;
        }

        // A locale of a region or a script needs the file of its language alone, whose class its class derives from.
        private void CheckLanguages(List<Bundle> bundles)
        {
            foreach (Bundle bundle in bundles)
            {
                if (bundle.IsLanguage)
                {
                    continue;
                }

                bundle.Parent = bundles.FirstOrDefault(other => other.IsLanguage && other.Locale.Language == bundle.Locale.Language);
                if (bundle.Parent is null)
                {
                    Report(
                        MessageDiagnostics.NoLanguageFile,
                        bundle.LocaleLocation,
                        Path.GetFileName(bundle.File.Path),
                        bundle.Locale.Tag,
                        bundle.Locale.Language
                    );
                }
                else
                {
                    bundle.Parent.HasChildren = true;
                }
            }
        }

        private List<MessageDefinition> ReadTemplate(Bundle template, string className, List<Bundle> bundles)
        {
            var messages = new List<MessageDefinition>();
            var members = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (ArbMessage message in template.File.Messages)
            {
                Location location = message.Location.ToLocation();
                string member = message.Key.Length == 0 ? string.Empty : char.ToUpperInvariant(message.Key[0]) + message.Key.Substring(1);
                if (!IsIdentifier(member))
                {
                    Report(MessageDiagnostics.BadKey, location, message.Key, "makes the member name '" + member + "', which is not a C# identifier");
                    continue;
                }

                if (Reserved.Contains(member) || member == className)
                {
                    Report(
                        MessageDiagnostics.BadKey,
                        location,
                        message.Key,
                        "makes the member name '" + member + "', which the dictionary's class has already"
                    );
                    continue;
                }

                // The class would override a member of its own name (CS0542). The template's class overrides nothing.
                if (bundles.Find(bundle => !ReferenceEquals(bundle, template) && MessagesWriter.ClassOf(className, bundle) == member) is { } locale)
                {
                    Report(
                        MessageDiagnostics.BadKey,
                        location,
                        message.Key,
                        "makes the member name '" + member + "', which the class of the locale '" + locale.Locale.Tag + "' has already"
                    );
                    continue;
                }

                if (members.TryGetValue(member, out string? other))
                {
                    Report(
                        MessageDiagnostics.BadKey,
                        location,
                        message.Key,
                        "makes the member name '" + member + "', as the message '" + other + "' does"
                    );
                    continue;
                }

                members.Add(member, message.Key);
                List<MessagePart>? parts = Parse(message, template);
                if (parts is null)
                {
                    continue;
                }

                ArbMetadata? metadata = template.File.Metadata.FirstOrDefault(entry => entry.Key == message.Key);
                var uses = new List<(string Name, PlaceholderUse Use)>();
                Uses(parts, uses);
                List<MessageParameter>? parameters = Parameters(message, uses, metadata, template);
                if (parameters is not null && CheckElements(message, parts, template, parameters))
                {
                    CheckCategories(message, parts, template, parameters);
                    messages.Add(new MessageDefinition(message.Key, member, metadata?.Description, message.Text, parameters, parts, uses));
                }
            }

            return messages;
        }

        // The parameters of a template's message: the placeholders of its metadata in their order, then the ones its text uses and
        // the metadata does not declare, in the order the text uses them.
        private List<MessageParameter>? Parameters(
            ArbMessage message,
            List<(string Name, PlaceholderUse Use)> uses,
            ArbMetadata? metadata,
            Bundle template
        )
        {
            if (!DeclaredNames(message, metadata, template))
            {
                return null;
            }

            var order = new List<string>();
            foreach (ArbPlaceholder placeholder in metadata?.Placeholders ?? default)
            {
                order.Add(placeholder.Name);
            }

            foreach ((string name, _) in uses)
            {
                if (!order.Contains(name))
                {
                    order.Add(name);
                }
            }

            var parameters = new List<MessageParameter>();
            bool valid = true;
            Location location = message.Location.ToLocation();
            foreach (string name in order)
            {
                ArbPlaceholder? declared = metadata?.Placeholders.FirstOrDefault(placeholder => placeholder.Name == name);
                Location at = declared?.Location.ToLocation() ?? location;
                bool select = uses.Any(use => use.Name == name && use.Use == PlaceholderUse.Select);
                bool number = uses.Any(use => use.Name == name && use.Use is PlaceholderUse.Plural or PlaceholderUse.Ordinal);
                MessageType? type;
                if (declared?.Type is not null)
                {
                    type = MessageType.Read(declared.Type);
                    if (type is null)
                    {
                        Report(
                            MessageDiagnostics.BadType,
                            at,
                            name,
                            message.Key,
                            "has the type '" + declared.Type + "', which is not one of " + MessageType.Names
                        );
                        valid = false;
                        continue;
                    }
                }
                else if (number)
                {
                    // A placeholder with no type is a whole number in a plural or a selectordinal (design §4.11, "型を書かない差し込み").
                    type = MessageType.Long;
                }
                else if (select)
                {
                    type = MessageType.String;
                }
                else
                {
                    Report(
                        MessageDiagnostics.BadType,
                        at,
                        name,
                        message.Key,
                        "has no type, which only the value of a select, a plural, or a selectordinal may leave out"
                    );
                    valid = false;
                    continue;
                }

                MessageFormat? format = MessageFormat.Read(declared?.Format, type, out string? wrongFormat);
                if (wrongFormat is not null)
                {
                    Report(MessageDiagnostics.BadFormat, at, name, message.Key, wrongFormat);
                    valid = false;
                    continue;
                }

                string? misfit = uses.Where(use => use.Name == name)
                    .Select(use => Misfit(use.Use, type))
                    .FirstOrDefault(reason => reason is not null);
                if (misfit is not null)
                {
                    Report(
                        MessageDiagnostics.BadType,
                        at,
                        name,
                        message.Key,
                        "is " + misfit + ", and has the type '" + (declared?.Type ?? type.Name) + "'"
                    );
                    valid = false;
                    continue;
                }

                parameters.Add(new MessageParameter(name, type, format));
            }

            return valid ? parameters : null;
        }

        private void ReadTranslation(Bundle bundle, List<MessageDefinition> messages)
        {
            foreach (ArbMessage message in bundle.File.Messages)
            {
                MessageDefinition? definition = messages.FirstOrDefault(m => m.Key == message.Key);
                if (definition is null)
                {
                    Report(MessageDiagnostics.NotInTemplate, message.Location.ToLocation(), bundle.Locale.Tag, "has the message", message.Key);
                    continue;
                }

                List<MessagePart>? parts = Parse(message, bundle);
                if (parts is null)
                {
                    continue;
                }

                var uses = new List<(string Name, PlaceholderUse Use)>();
                Uses(parts, uses);
                bool valid = true;
                Location location = message.Location.ToLocation();
                foreach ((string name, PlaceholderUse use) in uses)
                {
                    MessageParameter? parameter = definition.Parameters.FirstOrDefault(p => p.Name == name);
                    if (parameter is null)
                    {
                        Report(
                            MessageDiagnostics.Mismatch,
                            location,
                            message.Key,
                            bundle.Locale.Tag,
                            "uses the placeholder '" + name + "', which the template's message does not have"
                        );
                        valid = false;
                    }
                    else if (Misfit(use, parameter.Type) is { } misfit)
                    {
                        string wrong =
                            "uses the placeholder '" + name + "' as " + misfit + ", and the template's type of it is " + parameter.Type.Name;
                        Report(MessageDiagnostics.Mismatch, location, message.Key, bundle.Locale.Tag, wrong);
                        valid = false;
                    }
                    else if (OtherUse(definition, name, use) is { } other)
                    {
                        // The template and the translation choose by the same value in different ways (design §4.11, "許す所とエラーの境目").
                        string wrong = "uses the placeholder '" + name + "' as " + Describe(use) + ", and the template uses it as " + Describe(other);
                        Report(MessageDiagnostics.Mismatch, location, message.Key, bundle.Locale.Tag, wrong);
                        valid = false;
                    }
                }

                ArbMetadata? metadata = bundle.File.Metadata.FirstOrDefault(entry => entry.Key == message.Key);
                valid &= DeclaredNames(message, metadata, bundle);
                foreach (ArbPlaceholder placeholder in metadata?.Placeholders ?? default)
                {
                    MessageParameter? parameter = definition.Parameters.FirstOrDefault(p => p.Name == placeholder.Name);
                    if (parameter is null)
                    {
                        continue;
                    }

                    if (placeholder.Type is null)
                    {
                        valid &= ReadOwnFormat(bundle, message.Key, placeholder, parameter);
                        continue;
                    }

                    MessageType? type = MessageType.Read(placeholder.Type);
                    if (type is null)
                    {
                        Report(
                            MessageDiagnostics.BadType,
                            placeholder.Location.ToLocation(),
                            placeholder.Name,
                            message.Key,
                            "has the type '" + placeholder.Type + "', which is not one of " + MessageType.Names
                        );
                        valid = false;
                    }
                    else if (type != parameter.Type)
                    {
                        string wrong =
                            "gives the placeholder '"
                            + placeholder.Name
                            + "' the type '"
                            + placeholder.Type
                            + "', and the template's type of it is "
                            + parameter.Type.Name;
                        Report(MessageDiagnostics.Mismatch, placeholder.Location.ToLocation(), message.Key, bundle.Locale.Tag, wrong);
                        valid = false;
                    }
                    else
                    {
                        valid &= ReadOwnFormat(bundle, message.Key, placeholder, parameter);
                    }
                }

                if (valid && CheckElements(message, parts, bundle, definition.Parameters))
                {
                    CheckCategories(message, parts, bundle, definition.Parameters);
                    bundle.Translations.Add(message.Key, parts);
                }
            }
        }

        // The format a translation's metadata gives a placeholder, which the locale's class writes the value with in place of its
        // language's or the template's, as Flutter's gen_l10n takes a locale's own placeholders (design §4.11, "実装の 3 つ目が置いた
        // 形"). Metadata that writes no format keeps the format it falls back to: none of the format's fields, an empty
        // optionalParameters, or isCustomDateFormat false (ArbReader reads those as none).
        private bool ReadOwnFormat(Bundle bundle, string key, ArbPlaceholder placeholder, MessageParameter parameter)
        {
            if (placeholder.Format is null)
            {
                return true;
            }

            MessageFormat? format = MessageFormat.Read(placeholder.Format, parameter.Type, out string? wrong);
            if (wrong is not null)
            {
                Report(
                    MessageDiagnostics.BadFormat,
                    placeholder.Location.ToLocation(),
                    placeholder.Name,
                    key,
                    wrong + " (locale '" + bundle.Locale.Tag + "')"
                );
                return false;
            }

            if (format is { UsesHours: true } && _baseHours == false)
            {
                string misfit =
                    "reads the 24-hour setting (a skeleton with j) in the locale '"
                    + bundle.Locale.Tag
                    + "', and the dictionary's base in another assembly does not take it: its template and its own files have no such format";
                Report(MessageDiagnostics.BadFormat, placeholder.Location.ToLocation(), placeholder.Name, key, misfit);
                return false;
            }

            if (format is not null)
            {
                bundle.Formats[Bundle.FormatKey(key, placeholder.Name)] = format;
            }

            return true;
        }

        // The warnings of a translation's list of untranslated keys, and of the messages a language does not translate. A locale of a
        // region or a script falls back to its language first, which is warned of there, and a locale of the template's language falls
        // back to the template's own texts: neither is warned of.
        private void CheckUntranslated(List<Bundle> bundles, Bundle template, List<MessageDefinition> messages)
        {
            foreach (Bundle bundle in bundles)
            {
                if (bundle.File.Untranslated is not { } list || ReferenceEquals(bundle, template))
                {
                    continue;
                }

                foreach (string key in list.Values)
                {
                    if (messages.All(m => m.Key != key))
                    {
                        Report(
                            MessageDiagnostics.NotInTemplate,
                            list.Location.ToLocation(),
                            bundle.Locale.Tag,
                            "lists in @@x-xylem-untranslated the key",
                            key
                        );
                    }
                }
            }

            foreach (Bundle bundle in bundles)
            {
                if (!bundle.IsLanguage || bundle.Locale.Language == template.Locale.Language)
                {
                    continue;
                }

                EquatableArray<string> meant = bundle.File.Untranslated?.Values ?? default;
                foreach (MessageDefinition message in messages)
                {
                    if (bundle.File.Messages.All(m => m.Key != message.Key) && !meant.Contains(message.Key))
                    {
                        Report(MessageDiagnostics.Untranslated, Location.Create(bundle.File.Path, default, default), bundle.Locale.Tag, message.Key);
                    }
                }
            }
        }

        // The untranslated keys of translations whose missing keys are untranslated (design §4.11, "未翻訳の一覧を求める"), as
        // Flutter's gen-l10n finds them (gen_l10n.dart, lines 1033 to 1036 and 1061 to 1071): the template's keys, in its order, that
        // the file does not have and, for a region or a script, that the file of its language does not have either. A locale of the
        // template's language falls back to the template's own texts, so it has none. No key is warned of as untranslated.
        private void FindUntranslated(List<Bundle> bundles, Bundle template, List<MessageDefinition> messages)
        {
            foreach (Bundle bundle in bundles)
            {
                if (ReferenceEquals(bundle, template))
                {
                    continue;
                }

                if (bundle.File.Untranslated is { } list)
                {
                    Report(MessageDiagnostics.ListNotRead, list.Location.ToLocation(), bundle.Locale.Tag);
                }

                if (bundle.Locale.Language == template.Locale.Language)
                {
                    continue;
                }

                Bundle? language = bundle.IsLanguage ? null : bundle.Parent;
                bundle.FoundUntranslated =
                [
                    .. messages.Select(static message => message.Key).Where(key => !bundle.Translates(key) && language?.Translates(key) != true),
                ];
            }
        }

        private List<MessagePart>? Parse(ArbMessage message, Bundle bundle)
        {
            try
            {
                return MessagePattern.Parse(message.Text);
            }
            catch (MessageSyntaxException error)
            {
                string at = error.Position.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (error.Kind == MessageError.Syntax)
                {
                    Report(
                        MessageDiagnostics.BadSyntax,
                        message.Location.ToLocation(),
                        message.Key,
                        bundle.Locale.Tag,
                        "at character " + at + ": " + error.Message
                    );
                }
                else
                {
                    Report(MessageDiagnostics.UnknownWord, message.Location.ToLocation(), message.Key, bundle.Locale.Tag, at, error.Message);
                }

                return null;
            }
        }

        // Whether every placeholder a message's metadata declares has a name that is a C# identifier, as the names its text uses are
        // (MessagePattern): a declared placeholder is a parameter even when the text does not use it.
        private bool DeclaredNames(ArbMessage message, ArbMetadata? metadata, Bundle bundle)
        {
            bool valid = true;
            foreach (ArbPlaceholder placeholder in metadata?.Placeholders ?? default)
            {
                if (!SyntaxFacts.IsValidIdentifier(placeholder.Name))
                {
                    string wrong = "in its metadata: the placeholder name '" + placeholder.Name + "' is not an identifier";
                    Report(MessageDiagnostics.BadSyntax, placeholder.Location.ToLocation(), message.Key, bundle.Locale.Tag, wrong);
                    valid = false;
                }
            }

            return valid;
        }

        // Whether a locale's text, the template's or a translation's, writes each element placeholder exactly once, at its top level
        // (design §4.11, "要素の差し込み"): the writer form puts the element there, which a write places once, and a translation that
        // leaves it out loses the part. This is the exception to a translation that leaves a placeholder out.
        private bool CheckElements(ArbMessage message, List<MessagePart> parts, Bundle bundle, List<MessageParameter> parameters)
        {
            bool valid = true;
            foreach (MessageParameter parameter in parameters.Where(static p => p.Type == MessageType.Element))
            {
                string name = parameter.Name;
                int count = parts.Count(part => part is ArgumentPart argument && argument.Name == name);
                string? wrong;
                if (Enclosing(parts, name) is { } inside)
                {
                    wrong = "writes the element placeholder '" + name + "' inside " + inside + "; an element is written only at the text's top level";
                }
                else if (count == 0)
                {
                    wrong = "does not write the element placeholder '" + name + "', which each locale's text writes once";
                }
                else if (count > 1)
                {
                    wrong =
                        "writes the element placeholder '"
                        + name
                        + "' "
                        + count.ToString(CultureInfo.InvariantCulture)
                        + " times; an element is written once";
                }
                else
                {
                    continue;
                }

                Report(MessageDiagnostics.ElementPlace, message.Location.ToLocation(), message.Key, bundle.Locale.Tag, wrong);
                valid = false;
            }

            return valid;
        }

        // The first select, plural, or selectordinal of a text whose messages write the placeholder as it is; null when none does.
        private static string? Enclosing(List<MessagePart> parts, string name)
        {
            foreach (MessagePart part in parts)
            {
                switch (part)
                {
                    case SelectPart select when select.Cases.Any(c => Writes(c.Message, name)):
                        return "a select";
                    case PluralPart plural when plural.Cases.Any(c => Writes(c.Message, name)):
                        return plural.Ordinal ? "a selectordinal" : "a plural";
                }
            }

            return null;
        }

        // Whether a text writes the placeholder as it is, in a select's or a plural's messages too.
        private static bool Writes(List<MessagePart> parts, string name) =>
            parts.Any(part =>
                part switch
                {
                    ArgumentPart argument => argument.Name == name,
                    SelectPart select => select.Cases.Any(c => Writes(c.Message, name)),
                    PluralPart plural => plural.Cases.Any(c => Writes(c.Message, name)),
                    _ => false,
                }
            );

        // The placeholders a message's text uses, in its order, and how.
        private static void Uses(List<MessagePart> parts, List<(string Name, PlaceholderUse Use)> uses)
        {
            foreach (MessagePart part in parts)
            {
                switch (part)
                {
                    case ArgumentPart argument:
                        uses.Add((argument.Name, PlaceholderUse.Plain));
                        break;
                    case SelectPart select:
                        uses.Add((select.Name, PlaceholderUse.Select));
                        foreach (SelectCase item in select.Cases)
                        {
                            Uses(item.Message, uses);
                        }

                        break;
                    case PluralPart plural:
                        uses.Add((plural.Name, plural.Ordinal ? PlaceholderUse.Ordinal : PlaceholderUse.Plural));
                        foreach (PluralCase item in plural.Cases)
                        {
                            Uses(item.Message, uses);
                        }

                        break;
                }
            }
        }

        // Why a type cannot be used so, or null when it can: a select takes a string, a plural a whole number or a decimal (whose
        // visible fraction digits choose the category), and a selectordinal a whole number (design §4.11, "plural と selectordinal").
        private static string? Misfit(PlaceholderUse use, MessageType type) =>
            use switch
            {
                PlaceholderUse.Select when type != MessageType.String => "the value of a select, which takes a string",
                PlaceholderUse.Plural when type != MessageType.Long && type != MessageType.Decimal =>
                    "the value of a plural, which takes a whole number or a decimal",
                PlaceholderUse.Ordinal when type != MessageType.Long => "the value of a selectordinal, which takes a whole number",
                _ => null,
            };

        // The way the template chooses by a placeholder that the translation's way differs from: a select, a plural, and a
        // selectordinal are three ways, and a placeholder written as it is chooses by none.
        private static PlaceholderUse? OtherUse(MessageDefinition definition, string name, PlaceholderUse use)
        {
            if (use == PlaceholderUse.Plain)
            {
                return null;
            }

            List<PlaceholderUse> ways = [.. definition.Uses.Where(u => u.Name == name && u.Use != PlaceholderUse.Plain).Select(u => u.Use)];
            return ways.Count == 0 || ways.Contains(use) ? null : ways[0];
        }

        private static string Describe(PlaceholderUse use) =>
            use switch
            {
                PlaceholderUse.Select => "the value of a select",
                PlaceholderUse.Plural => "the value of a plural",
                _ => "the value of a selectordinal",
            };

        // The warnings of a plural's or a selectordinal's categories against the rules of the bundle's locale (design §4.11,
        // "診断"): a keyword of a category the rules never select (English few, XYLEM023), and a category the rules select that no
        // keyword has (Polish few, XYLEM024), whose values fall to other, unless the =N take every value that reaches it. other is
        // always there.
        private void CheckCategories(ArbMessage message, List<MessagePart> parts, Bundle bundle, IEnumerable<MessageParameter> parameters)
        {
            foreach (MessagePart part in parts)
            {
                switch (part)
                {
                    case SelectPart select:
                        foreach (SelectCase item in select.Cases)
                        {
                            CheckCategories(message, item.Message, bundle, parameters);
                        }

                        break;
                    case PluralPart plural:
                        string list =
                            bundle.Entry < 0
                                ? (plural.Ordinal ? CldrLocaleTable.RootOrdinalCategories : CldrLocaleTable.RootCardinalCategories)
                                : (
                                    plural.Ordinal
                                        ? CldrLocaleTable.OrdinalCategories[bundle.Entry]
                                        : CldrLocaleTable.CardinalCategories[bundle.Entry]
                                );
                        string[] categories = list.Split(' ');
                        string kind = plural.Ordinal ? "selectordinal" : "plural";
                        var written = new HashSet<string>(StringComparer.Ordinal);
                        foreach (PluralCase item in plural.Cases)
                        {
                            CheckCategories(message, item.Message, bundle, parameters);
                            if (item.Category is { } category)
                            {
                                _ = written.Add(category);
                                if (Array.IndexOf(categories, category) < 0)
                                {
                                    Report(
                                        MessageDiagnostics.ExtraCategory,
                                        message.Location.ToLocation(),
                                        message.Key,
                                        bundle.Locale.Tag,
                                        kind,
                                        plural.Name,
                                        category,
                                        list
                                    );
                                }
                            }
                        }

                        foreach (string category in categories)
                        {
                            if (!written.Contains(category) && !IsTaken(plural, category, categories, bundle.Entry, parameters))
                            {
                                Report(
                                    MessageDiagnostics.MissingCategory,
                                    message.Location.ToLocation(),
                                    message.Key,
                                    bundle.Locale.Tag,
                                    kind,
                                    plural.Name,
                                    category
                                );
                            }
                        }

                        break;
                }
            }
        }

        // Whether no value of the placeholder's type, of 0 or more, is left for a category that has no keyword: each value whose
        // difference from the offset is of the category is an =N (design §4.11, "区分に届く値"). The sign of the difference is not read.
        // A decimal is rounded to the digits shown, so a number shown stands for a range of values, which no =N take whole: a decimal
        // does not reach a category only when the differences, the negated offset and up, are all over the category's greatest number.
        private static bool IsTaken(PluralPart plural, string category, string[] categories, int entry, IEnumerable<MessageParameter> parameters)
        {
            string reach = (plural.Ordinal ? CldrLocaleTable.OrdinalReach : CldrLocaleTable.CardinalReach)[entry];
            string[] sides = reach.Split(' ')[Array.IndexOf(categories, category)].Split('/');
            if (parameters.First(p => p.Name == plural.Name).Type == MessageType.Decimal)
            {
                return sides[1] != "*" && -(decimal)plural.Offset > decimal.Parse(sides[1], NumberStyles.Number, CultureInfo.InvariantCulture);
            }

            return sides[0] != "*"
                && sides[0]
                    .Split([','], StringSplitOptions.RemoveEmptyEntries)
                    .Select(static number => decimal.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture))
                    .All(difference => !IsLeft(plural.Offset + difference) && !IsLeft(plural.Offset - difference));

            bool IsLeft(decimal value) => value >= 0 && value <= long.MaxValue && !plural.Cases.Any(c => c.Exact == value);
        }

        private void Report(DiagnosticDescriptor descriptor, Location location, params object[] arguments)
        {
            output.Report(descriptor, location, arguments);
            _failed |= descriptor.DefaultSeverity == DiagnosticSeverity.Error;
        }

        private static bool IsIdentifier(string name) => SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None;

        private static string Normalize(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        // Paths compare without case on Windows and macOS, whose file systems do not tell case by default (NTFS, APFS), and with case
        // elsewhere: a Directory of another case than the folder finds it where the file system does.
        private static bool SamePath(string left, string right) => string.Equals(left, right, PathComparison);

        private static StringComparison PathComparison =>
            Path.DirectorySeparatorChar == '\\'
            || System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX)
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
    }
}

/// <summary>
/// One <c>[assembly: Messages]</c> attribute.
/// </summary>
/// <param name="Name">The class's name as written.</param>
/// <param name="Template">The template's locale as written.</param>
/// <param name="Directory">The folder of the ARB files as written.</param>
/// <param name="Location">Where the attribute is.</param>
internal sealed record DeclarationInfo(string? Name, string? Template, string? Directory, LocationInfo? Location);

/// <summary>
/// What the generator reads of the compilation.
/// </summary>
/// <param name="IsApp">Whether the assembly is an app (an executable), which adds the locales it declares in a module initializer.</param>
/// <param name="Assembly">The assembly's name.</param>
/// <param name="Identifier">The assembly's name as a C# identifier, which names its generated class of the locales.</param>
/// <param name="Declarations">The <c>[assembly: Messages]</c> attributes.</param>
/// <param name="Translations">The <c>[assembly: MessageTranslations]</c> attributes.</param>
/// <param name="Locales">An app's <c>[assembly: MessageLocales]</c> attributes.</param>
/// <param name="Referenced">For an app, the locales that the assemblies it references give dictionaries.</param>
internal sealed record CompilationInfo(
    bool IsApp,
    string Assembly,
    string Identifier,
    EquatableArray<DeclarationInfo> Declarations,
    EquatableArray<TranslationsInfo> Translations,
    EquatableArray<LocalesInfo> Locales,
    EquatableArray<ReferencedBundle> Referenced
);

/// <summary>
/// One <c>[assembly: MessageTranslations]</c> attribute.
/// </summary>
/// <param name="DisplayName">The type as the attribute names it.</param>
/// <param name="Namespace">The namespace of the dictionary's base, or <see langword="null"/> for the global one.</param>
/// <param name="Name">The name of the dictionary's base; <see langword="null"/> when the type is no base of a dictionary of another
/// assembly.</param>
/// <param name="Hours">Whether the base takes the 24-hour setting.</param>
/// <param name="Template">The template's locale, as the base's assembly gives it.</param>
/// <param name="Directory">The folder of the translations as written.</param>
/// <param name="TemplateDirectory">The folder of the template's file as written.</param>
/// <param name="MissingKeysAreUntranslated">Whether the generator finds the untranslated keys from the files.</param>
/// <param name="Location">Where the attribute is.</param>
internal sealed record TranslationsInfo(
    string DisplayName,
    string? Namespace,
    string? Name,
    bool Hours,
    string? Template,
    string? Directory,
    string? TemplateDirectory,
    bool MissingKeysAreUntranslated,
    LocationInfo? Location
);

/// <summary>
/// One <c>[assembly: MessageLocales]</c> attribute of an app.
/// </summary>
/// <param name="Tags">The tags as written.</param>
/// <param name="Location">Where the attribute is.</param>
internal sealed record LocalesInfo(EquatableArray<string> Tags, LocationInfo? Location);

/// <summary>
/// One <c>[assembly: MessageBundle]</c> attribute of an assembly an app references.
/// </summary>
/// <param name="Dictionary">The dictionary's base, fully qualified.</param>
/// <param name="DisplayName">The dictionary's base as the messages name it.</param>
/// <param name="Template">The dictionary's template locale, as its assembly gives it.</param>
/// <param name="Locale">The locale's tag.</param>
/// <param name="Registration">The class of the method that adds the locale, fully qualified.</param>
/// <param name="Method">The method's name.</param>
/// <param name="Assembly">The assembly's name.</param>
internal sealed record ReferencedBundle(
    string Dictionary,
    string DisplayName,
    string? Template,
    string Locale,
    string Registration,
    string Method,
    string Assembly
);

/// <summary>
/// What the generator reads of the project.
/// </summary>
/// <param name="Folder">The project's folder (<c>build_property.ProjectDir</c>).</param>
/// <param name="RootNamespace">The project's root namespace (<c>build_property.RootNamespace</c>).</param>
internal sealed record ProjectInfo(string? Folder, string? RootNamespace);
