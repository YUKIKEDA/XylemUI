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
/// A message with placeholders gets a method that makes a string and one that writes into a <c>NodeTextWriter</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class MessagesGenerator : IIncrementalGenerator
{
    private const string AttributeName = "XylemUI.MessagesAttribute";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<EquatableArray<DeclarationInfo>> declarations = context.CompilationProvider.Select(
            static (compilation, _) => ReadDeclarations(compilation)
        );
        IncrementalValueProvider<ProjectInfo> project = context.AnalyzerConfigOptionsProvider.Select(
            static (options, _) => ReadProject(options.GlobalOptions)
        );
        IncrementalValueProvider<ImmutableArray<ArbFile>> files = context
            .AdditionalTextsProvider.Where(static file => file.Path.EndsWith(".arb", StringComparison.OrdinalIgnoreCase))
            .Select(static (file, cancellation) => ArbReader.Read(file, cancellation))
            .Collect();
        context.RegisterSourceOutput(declarations.Combine(project).Combine(files), static (output, input) =>
            Write(output, input.Left.Left, input.Left.Right, input.Right)
        );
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

    private static void Write(
        SourceProductionContext output,
        EquatableArray<DeclarationInfo> declarations,
        ProjectInfo project,
        ImmutableArray<ArbFile> files
    )
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (DeclarationInfo declaration in declarations)
        {
            var builder = new DictionaryBuilder(output, declaration, project, files, names);
            MessageDictionary? dictionary = builder.Build();
            if (dictionary is not null)
            {
                MessagesWriter.Write(output, dictionary);
            }
        }
    }

    // Reads one dictionary from its attribute and its ARB files, and reports what is wrong; null when an error was reported, so that
    // no code is written that would not compile.
    private sealed class DictionaryBuilder(
        SourceProductionContext output,
        DeclarationInfo declaration,
        ProjectInfo project,
        ImmutableArray<ArbFile> files,
        HashSet<string> names
    )
    {
        private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
        {
            "Use",
            "SupportedLocales",
            "UntranslatedFor",
            "Tables",
            "Use24HourFormat",
            "Equals",
            "GetHashCode",
            "ToString",
            "GetType",
            "MemberwiseClone",
            "ReferenceEquals",
            "Finalize",
        };

        private bool _failed;

        public MessageDictionary? Build()
        {
            Location attribute = declaration.Location?.ToLocation() ?? Location.None;
            string shown = declaration.Name ?? string.Empty;
            if (!TryName(out string? space, out string? name))
            {
                Report(
                    MessageDiagnostics.BadDeclaration,
                    attribute,
                    shown,
                    "has a name that is not a C# identifier, or one with a namespace before it"
                );
                return null;
            }

            string full = space is null ? name! : space + "." + name;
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

            // A Directory is written with / or \ whatever the OS, as MSBuild takes both in a path of a project.
            string folder = Normalize(Path.Combine(project.Folder, declaration.Directory.Replace('\\', '/')));
            List<ArbFile> own = [.. files.Where(file => SamePath(Normalize(Path.GetDirectoryName(file.Path) ?? string.Empty), folder))];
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

            List<MessageDefinition> messages = ReadTemplate(templateBundle, name!);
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

            return _failed ? null : new MessageDictionary(space, name!, templateBundle, bundles, messages);
        }

        private bool TryName(out string? space, out string? name)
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
                        declaration.Name ?? string.Empty,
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
                        declaration.Name ?? string.Empty,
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

        private List<MessageDefinition> ReadTemplate(Bundle template, string className)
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
                if (parameters is not null)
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

                if (valid)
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
            output.ReportDiagnostic(Diagnostic.Create(descriptor, location, arguments));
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
/// What the generator reads of the project.
/// </summary>
/// <param name="Folder">The project's folder (<c>build_property.ProjectDir</c>).</param>
/// <param name="RootNamespace">The project's root namespace (<c>build_property.RootNamespace</c>).</param>
internal sealed record ProjectInfo(string? Folder, string? RootNamespace);
