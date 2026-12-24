using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace XylemUI.Generators;

/// <summary>
/// Writes the table of an assembly's actions (design §7, "Shortcuts and actions"): for each class that carries
/// <c>XylemUI.ActionAttribute</c>, a call of <c>ActionRegistry.Register</c> with its name and a function that makes it. The table of
/// a library is a public method the apps that reference it call; an app's table also has a module initializer that calls its own
/// method and those of the assemblies it references, so that the names are known before the app's first line runs and nothing is
/// found by reflection. The module initializer also registers the default key bindings of the assemblies the app references
/// (<c>XylemUI.DefaultKeyBindingsAttribute</c>, design §7, "The default keys and actions"), an assembly after the assemblies
/// it references, sets the root wrapper of the windows that the app's own <c>XylemUI.WindowThemeAttribute</c> names (design
/// §13.2, "根で置くもの"), and registers the OS host that an assembly it references names with <c>XylemUI.PlatformHostAttribute</c>
/// (design §6.0, "ホストの選び方").
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class ActionTableGenerator : IIncrementalGenerator
{
    private const string ActionAttributeName = "XylemUI.ActionAttribute";
    private const string ActionTableAttributeName = "XylemUI.ActionTableAttribute";
    private const string ActionInterfaceName = "XylemUI.IAction";
    private const string DefaultKeyBindingsAttributeName = "XylemUI.DefaultKeyBindingsAttribute";
    private const string AddDefaultsName = "AddDefaults";
    private const string WindowThemeAttributeName = "XylemUI.WindowThemeAttribute";
    private const string WrapName = "Wrap";
    private const string PlatformHostAttributeName = "XylemUI.PlatformHostAttribute";
    private const string RegisterName = "Register";
    private const string MessagesAttributeName = "XylemUI.MessagesAttribute";

    // Internal to XylemUI.Core, which shows it to XylemUI.Primitives: the package registers its actions by groups (design §7,
    // "使わない部品の動作を exe に入れない").
    private const string ActionGroupsAttributeName = "XylemUI.ActionGroupsAttribute";
    private const string SignalInterfaceName = "XylemUI.IReadOnlySignal<T>";

    private static readonly DiagnosticDescriptor NotAnAction = new(
        "XYLEM001",
        "The type with [Action] is not an action",
        "'{0}' carries [Action] and does not implement XylemUI.IAction",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor NoConstructor = new(
        "XYLEM002",
        "The action cannot be made by its name",
        "'{0}' carries [Action] and has no constructor without parameters that the assembly can call; an action made by its name starts with its default arguments",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor DuplicateName = new(
        "XYLEM003",
        "Two actions have one name",
        "The action name '{0}' is given to '{1}' and to '{2}'; a name refers to one action",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor EmptyName = new(
        "XYLEM004",
        "The action has no name",
        "'{0}' carries [Action] with an empty name",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor NotReachable = new(
        "XYLEM005",
        "The action cannot be reached from the table",
        "'{0}' carries [Action] and is private, abstract, generic, or nested in a type the table cannot name",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor UnsupportedArgument = new(
        "XYLEM006",
        "The action's property cannot be given by name",
        "'{0}.{1}' can be set and its type is none an argument can be written in (int, long, float, double, bool, string, or an enum), or it is init-only on a class that is no record; the action made by its name keeps the property's default",
        "XylemUI",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor NoAddDefaults = new(
        "XYLEM007",
        "The class of the default key bindings has no AddDefaults method",
        "'{0}' is named by [assembly: DefaultKeyBindings] of '{1}' and is generic or has no accessible 'public static void AddDefaults(XylemUI.Keymap keymap)'; its default key bindings are not registered",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor TwoPlatformHosts = new(
        "XYLEM008",
        "The app references more than one platform host",
        "The assemblies the app references carry [assembly: PlatformHost] for '{0}'; an app runs on one host, so none is registered",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor NoRegister = new(
        "XYLEM009",
        "The class of the platform host has no Register method",
        "'{0}' is named by [assembly: PlatformHost] of '{1}' and is generic or has no accessible 'public static void Register()'; that host is not registered",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor TwoWindowThemes = new(
        "XYLEM010",
        "The app has more than one window theme",
        "The app carries [assembly: WindowTheme] for '{0}'; one wrapper owns a window's backdrop and title bar, so none is set",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor NoWrap = new(
        "XYLEM011",
        "The class of the window theme has no Wrap method",
        "'{0}' is named by [assembly: WindowTheme] and is generic or has no accessible 'public static XylemUI.Element Wrap(System.Func<XylemUI.Element> root)'; the windows are not wrapped",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor HalfTitle = new(
        "XYLEM033",
        "The action's title is named by half",
        "'{0}' carries [Action] with only one of TitleMessages and Title; the title is the message of the dictionary that the two name together, so the action is titled by its name",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor NotMessages = new(
        "XYLEM034",
        "The action's title is not in a message dictionary",
        "'{0}' carries [Action] with TitleMessages '{1}', which is no message dictionary: a class that [assembly: Messages] declares, with 'public static XylemUI.IReadOnlySignal<{1}> Use()'",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor NotTitleMessage = new(
        "XYLEM035",
        "The action's title is not a message without parameters",
        "'{0}' carries [Action] with Title '{2}', which is no message of '{1}' without parameters; a title is read with nothing to put in it",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly DiagnosticDescriptor AmbiguousMessages = new(
        "XYLEM036",
        "The action's title is in one of several message dictionaries",
        "'{0}' carries [Action] with TitleMessages '{1}', which names none or several of the assembly's message dictionaries '{2}'; write the dictionary's namespace in the typeof, or a using of it",
        "XylemUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<ActionInfo> actions = context.SyntaxProvider.ForAttributeWithMetadataName(
            ActionAttributeName,
            static (node, _) => IsClassOrRecord(node),
            static (attribute, cancellationToken) => Read(attribute, cancellationToken)
        );

        IncrementalValueProvider<string?> rootNamespace = context.AnalyzerConfigOptionsProvider.Select(
            static (options, _) =>
                options.GlobalOptions.TryGetValue("build_property.RootNamespace", out string? space) && space.Length > 0 ? space : null
        );
        IncrementalValueProvider<AssemblyInfo> assembly = context
            .CompilationProvider.Combine(rootNamespace)
            .Select(static (pair, cancellationToken) => ReadAssembly(pair.Left, pair.Right, cancellationToken));

        IncrementalValueProvider<(ImmutableArray<ActionInfo> Left, AssemblyInfo Right)> model = actions.Collect().Combine(assembly);

        // The sources come from the model with no place in the source, so that an edit that only moves an attribute writes
        // nothing again; the diagnostics come from the places (GeneratorSink).
        context.RegisterSourceOutput(
            model.Select(
                static (pair, _) =>
                    (
                        Actions: new EquatableArray<ActionInfo>([.. pair.Left.Select(static a => a with { Location = null })]),
                        Assembly: Unplaced(pair.Right)
                    )
            ),
            static (output, pair) => Write(GeneratorSink.ForSources(output), [.. pair.Actions], pair.Assembly)
        );
        context.RegisterSourceOutput(
            model.Select(
                static (pair, _) =>
                {
                    GeneratorSink sink = GeneratorSink.ForDiagnostics();
                    Write(sink, pair.Left, pair.Right);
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

    // The assembly's model with no place in the source: the places serve the diagnostics alone.
    private static AssemblyInfo Unplaced(AssemblyInfo assembly) =>
        assembly with
        {
            WindowThemes = new([.. assembly.WindowThemes.Select(static t => t with { Location = null })]),
        };

    // A record is a class too, and is not a ClassDeclarationSyntax; an action with arguments is naturally one.
    private static bool IsClassOrRecord(SyntaxNode node) => node is ClassDeclarationSyntax or RecordDeclarationSyntax;

    private static ActionInfo Read(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        var type = (INamedTypeSymbol)context.TargetSymbol;
        AttributeData attribute = context.Attributes[0];
        string name = attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string value ? value : string.Empty;
        bool isAction = type.AllInterfaces.Any(static i => i.ToDisplayString() == ActionInterfaceName);

        // The table is a class of the same assembly: it can call an internal constructor, and name a type that is internal.
        bool hasConstructor = type.InstanceConstructors.Any(static c =>
            c.Parameters.Length == 0 && c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal
        );
        bool reachable = !type.IsAbstract && !type.IsGenericType;
        for (INamedTypeSymbol? t = type; t is not null && reachable; t = t.ContainingType)
        {
            reachable =
                t.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal
                && (ReferenceEquals(t, type) || !t.IsGenericType);
        }

        var arguments = ImmutableArray.CreateBuilder<ArgumentInfo>();
        var unsupported = ImmutableArray.CreateBuilder<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (INamedTypeSymbol? t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
        {
            foreach (IPropertySymbol property in t.GetMembers().OfType<IPropertySymbol>())
            {
                // The properties code outside the type can set: those are the action's arguments.
                if (
                    property.IsStatic
                    || property.IsIndexer
                    || property.DeclaredAccessibility != Accessibility.Public
                    || property.SetMethod is not { DeclaredAccessibility: Accessibility.Public } setter
                    || !seen.Add(property.Name)
                )
                {
                    continue;
                }

                // An init-only property is set with a `with` expression, which only a record has.
                bool useWith = setter.IsInitOnly;
                string? kind = ArgumentKind(property.Type);
                if (kind is null || (useWith && !type.IsRecord))
                {
                    unsupported.Add(property.Name);
                    continue;
                }

                ImmutableArray<string> members =
                    property.Type.TypeKind == TypeKind.Enum
                        ? property
                            .Type.GetMembers()
                            .OfType<IFieldSymbol>()
                            .Where(static f => f.HasConstantValue)
                            .Select(static f => f.Name)
                            .ToImmutableArray()
                        : ImmutableArray<string>.Empty;
                arguments.Add(
                    new ArgumentInfo(
                        property.Name,
                        kind,
                        property.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        new EquatableArray<string>(members),
                        useWith
                    )
                );
            }
        }

        // The action's arguments, of any type: the properties code outside the type can set, and can read to compare. Two
        // actions with the same values in them have the same keys. A named action is made with no parameter, so it gets its
        // arguments in no other way.
        var compared = ImmutableArray.CreateBuilder<ComparedInfo>();
        var read = new HashSet<string>(StringComparer.Ordinal);
        for (INamedTypeSymbol? t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
        {
            foreach (IPropertySymbol property in t.GetMembers().OfType<IPropertySymbol>())
            {
                if (
                    !property.IsStatic
                    && !property.IsIndexer
                    && property.DeclaredAccessibility == Accessibility.Public
                    && property.GetMethod is { DeclaredAccessibility: Accessibility.Public }
                    && property.SetMethod is { DeclaredAccessibility: Accessibility.Public }
                    && read.Add(property.Name)
                )
                {
                    compared.Add(new ComparedInfo(property.Name, property.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
                }
            }
        }

        Location? location = type.Locations.FirstOrDefault();
        return new ActionInfo(
            name,
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.ToDisplayString(),
            isAction,
            hasConstructor,
            reachable,
            type.ContainingType?.Name ?? string.Empty,
            new EquatableArray<ArgumentInfo>(arguments.ToImmutable()),
            new EquatableArray<string>(unsupported.ToImmutable()),
            new EquatableArray<ComparedInfo>(compared.ToImmutable()),
            ReadTitle(attribute, cancellationToken),
            location is null ? null : LocationInfo.From(location)
        );
    }

    // The message the attribute names as the action's title (design §13.1, "The command palette", "The title"). A dictionary that
    // XylemUI.Generators writes for this assembly is not in the compilation the generator reads, so its typeof is an error type, or
    // a type of the same simple name that the dictionary will hide. The name is therefore kept as written, and Locate finds the
    // class among the assembly's [assembly: Messages] when the table is written. The compiler checks the message against the class
    // it generated: nameof in the attribute fails for a message that is missing, and the table's read of the message fails for one
    // with parameters. A class of another assembly is checked here.
    private static TitleInfo? ReadTitle(AttributeData attribute, CancellationToken cancellationToken)
    {
        ITypeSymbol? messages = null;
        string? title = null;
        foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments)
        {
            if (argument.Key == "TitleMessages")
            {
                messages = argument.Value.Value as ITypeSymbol;
            }
            else if (argument.Key == "Title")
            {
                title = argument.Value.Value as string;
            }
        }

        if (messages is null && title is null)
        {
            return null;
        }

        if (messages is null || string.IsNullOrEmpty(title))
        {
            return new TitleInfo(TitleKind.Half, string.Empty, messages?.ToDisplayString() ?? string.Empty, title ?? string.Empty, null);
        }

        WrittenTypeName? written = WrittenTypeName.Read(attribute, "TitleMessages", cancellationToken);
        if (messages.TypeKind == TypeKind.Error)
        {
            return new TitleInfo(TitleKind.NotFound, string.Empty, written?.Name ?? messages.Name, title!, written);
        }

        // A class nested in the action's own type is nearer than any dictionary.
        written = messages.ContainingType is null ? written : null;
        string typeName = messages.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (!IsDictionary(messages))
        {
            return new TitleInfo(TitleKind.NotMessages, typeName, messages.ToDisplayString(), title!, written);
        }

        bool isMessage = messages
            .GetMembers(title!)
            .OfType<IPropertySymbol>()
            .Any(static p =>
                !p.IsStatic
                && !p.IsIndexer
                && p.DeclaredAccessibility == Accessibility.Public
                && p.Type.SpecialType == SpecialType.System_String
                && p.GetMethod is { DeclaredAccessibility: Accessibility.Public }
            );
        return new TitleInfo(isMessage ? TitleKind.Resolved : TitleKind.NotTitleMessage, typeName, messages.ToDisplayString(), title!, written);
    }

    // Whether a class is a message dictionary: the generated class has a public static Use() that returns the signal of itself.
    private static bool IsDictionary(ITypeSymbol type) =>
        type is INamedTypeSymbol { TypeKind: TypeKind.Class }
        && type.GetMembers("Use")
            .OfType<IMethodSymbol>()
            .Any(m =>
                m.IsStatic
                && m.DeclaredAccessibility == Accessibility.Public
                && m.Parameters.Length == 0
                && m.ReturnType is INamedTypeSymbol { IsGenericType: true } result
                && result.ConstructedFrom.ToDisplayString() == SignalInterfaceName
                && SymbolEqualityComparer.Default.Equals(result.TypeArguments[0], type)
            );

    // The kind of a property's type an argument can be written in; null for the others.
    private static string? ArgumentKind(ITypeSymbol type) =>
        type.TypeKind == TypeKind.Enum
            ? "enum"
            : type.SpecialType switch
            {
                SpecialType.System_Int32 => "int",
                SpecialType.System_Int64 => "long",
                SpecialType.System_Single => "float",
                SpecialType.System_Double => "double",
                SpecialType.System_Boolean => "bool",
                SpecialType.System_String => "string",
                _ => null,
            };

    private static AssemblyInfo ReadAssembly(Compilation compilation, string? rootNamespace, CancellationToken cancellationToken)
    {
        bool isApp = IsApp(compilation);
        var tables = ImmutableArray.CreateBuilder<TableInfo>();
        foreach (IAssemblySymbol reference in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            foreach (AttributeData attribute in reference.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() != ActionTableAttributeName || attribute.ConstructorArguments.Length != 2)
                {
                    continue;
                }

                if (attribute.ConstructorArguments[0].Value is not INamedTypeSymbol table)
                {
                    continue;
                }

                ImmutableArray<string> names =
                    attribute.ConstructorArguments[1].Kind == TypedConstantKind.Array
                        ? attribute.ConstructorArguments[1].Values.Select(static v => v.Value as string ?? string.Empty).ToImmutableArray()
                        : ImmutableArray<string>.Empty;
                tables.Add(
                    new TableInfo(table.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), reference.Name, new EquatableArray<string>(names))
                );
            }
        }

        ImmutableArray<string> dictionaries = ReadDictionaries(compilation, rootNamespace);
        return new AssemblyInfo(
            Identifier(compilation.AssemblyName ?? "Assembly"),
            isApp,
            compilation.Assembly.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == ActionGroupsAttributeName),
            new EquatableArray<TableInfo>(tables.ToImmutable()),
            new EquatableArray<DefaultsInfo>(isApp ? ReadDefaults(compilation) : ImmutableArray<DefaultsInfo>.Empty),
            new EquatableArray<WindowThemeInfo>(isApp ? ReadWindowThemes(compilation) : ImmutableArray<WindowThemeInfo>.Empty),
            new EquatableArray<HostInfo>(isApp ? ReadHosts(compilation) : ImmutableArray<HostInfo>.Empty),
            new EquatableArray<string>(dictionaries),
            dictionaries.IsEmpty ? default : WrittenTypeName.ReadGlobalUsings(compilation, cancellationToken)
        );
    }

    // The full names of the message dictionaries this assembly declares (design §4.11, "メッセージの辞書"), named as the dictionaries'
    // generator names them: the namespace before the written name's last dot, or else the project's root namespace.
    private static ImmutableArray<string> ReadDictionaries(Compilation compilation, string? rootNamespace)
    {
        var names = ImmutableArray.CreateBuilder<string>();
        foreach (AttributeData attribute in compilation.Assembly.GetAttributes())
        {
            if (
                attribute.AttributeClass?.ToDisplayString() != MessagesAttributeName
                || attribute.ConstructorArguments.Length != 1
                || attribute.ConstructorArguments[0].Value is not string { Length: > 0 } written
            )
            {
                continue;
            }

            string name = written.IndexOf('.') >= 0 || rootNamespace is null ? written : rootNamespace + "." + written;
            if (!names.Contains(name))
            {
                names.Add(name);
            }
        }

        return names.ToImmutable();
    }

    // The OS hosts the assemblies the app references name (design §6.0, "ホストの選び方"), in the order of the assemblies' names.
    // The attribute is internal to XylemUI.Core, which shows it to its hosts, so the app's own assembly cannot carry it and is not
    // read. An attribute whose argument names no class (typeof(T[]), null) is kept as one with no Register: it is the error
    // XYLEM009, and it counts as a host for XYLEM008.
    private static ImmutableArray<HostInfo> ReadHosts(Compilation compilation)
    {
        var hosts = ImmutableArray.CreateBuilder<HostInfo>();
        IEnumerable<IAssemblySymbol> references = compilation.SourceModule.ReferencedAssemblySymbols.OrderBy(
            static r => r.Name,
            StringComparer.Ordinal
        );
        foreach (IAssemblySymbol reference in references)
        {
            foreach (AttributeData attribute in reference.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() != PlatformHostAttributeName)
                {
                    continue;
                }

                ITypeSymbol? argument = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as ITypeSymbol : null;
                INamedTypeSymbol? type = argument as INamedTypeSymbol;
                hosts.Add(
                    new HostInfo(
                        type?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ?? string.Empty,
                        argument?.ToDisplayString() ?? "null",
                        reference.Name,
                        type is not null && HasRegister(type, compilation)
                    )
                );
            }
        }

        return hosts.ToImmutable();
    }

    // Whether a class has the method the module initializer calls. The class is neither generic nor nested in a generic class: the
    // call names the class as the attribute gives it, and a call through an open type (typeof(Host<>)) does not compile; a closed
    // one (typeof(Host<int>)) is refused with it, so that the rule is one. The method is static and neither abstract nor virtual (an
    // interface's static abstract or virtual member cannot be called through the interface), not generic, with no parameter and no
    // result, and one the app's code can call.
    private static bool HasRegister(INamedTypeSymbol type, Compilation compilation) =>
        !type.IsGenericType
        && type.GetMembers(RegisterName)
            .OfType<IMethodSymbol>()
            .Any(m =>
                m.IsStatic
                && !m.IsAbstract
                && !m.IsVirtual
                && !m.IsGenericMethod
                && m.ReturnsVoid
                && m.Parameters.Length == 0
                && compilation.IsSymbolAccessibleWithin(m, compilation.Assembly)
            );

    // The classes the app's own [assembly: WindowTheme] attributes name. Those of the assemblies it references are not read: a
    // library's attribute does nothing (design §13.2, "包みは 1 つ"). An attribute of the app whose argument names no class
    // (typeof(T[]), null) is kept as one with no Wrap: it is the error XYLEM011, and it counts as an attribute for XYLEM010.
    private static ImmutableArray<WindowThemeInfo> ReadWindowThemes(Compilation compilation)
    {
        INamedTypeSymbol? element = compilation.GetTypeByMetadataName("XylemUI.Element");
        var themes = ImmutableArray.CreateBuilder<WindowThemeInfo>();
        foreach (AttributeData attribute in compilation.Assembly.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != WindowThemeAttributeName)
            {
                continue;
            }

            ITypeSymbol? argument = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as ITypeSymbol : null;
            INamedTypeSymbol? type = argument as INamedTypeSymbol;
            bool callable = type is not null && element is not null && HasWrap(type, element, compilation);
            SyntaxReference? syntax = attribute.ApplicationSyntaxReference;
            themes.Add(
                new WindowThemeInfo(
                    type?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ?? string.Empty,
                    argument?.ToDisplayString() ?? "null",
                    callable,
                    syntax is null ? null : LocationInfo.From(Location.Create(syntax.SyntaxTree, syntax.Span))
                )
            );
        }

        return themes.ToImmutable();
    }

    // Whether a class has the method the module initializer passes to WindowRoot.SetWrapper as a Func<Func<Element>, Element>. The
    // class is neither generic nor nested in a generic class, as for HasRegister. The method is static and neither abstract nor
    // virtual (an interface's static abstract or virtual member cannot be named through the interface), not generic, an Element
    // from one Func<Element> taken by value, and one the app's code can call. The types are compared as symbols, so that a nullable
    // annotation (Func<Element>? root) does not count.
    private static bool HasWrap(INamedTypeSymbol type, INamedTypeSymbol element, Compilation compilation) =>
        !type.IsGenericType
        && type.GetMembers(WrapName)
            .OfType<IMethodSymbol>()
            .Any(m =>
                m.IsStatic
                && !m.IsAbstract
                && !m.IsVirtual
                && !m.IsGenericMethod
                && SymbolEqualityComparer.Default.Equals(m.ReturnType, element)
                && m.Parameters.Length is 1
                && m.Parameters[0].RefKind == RefKind.None
                && IsFuncOf(m.Parameters[0].Type, element)
                && compilation.IsSymbolAccessibleWithin(m, compilation.Assembly)
            );

    // Whether a type is System.Func<T> of the given T. The definition is compared by its name: System.Func`1 is defined in one
    // assembly and forwarded from others, and a lookup by metadata name over several references is not relied on here.
    private static bool IsFuncOf(ITypeSymbol type, INamedTypeSymbol result) =>
        type is INamedTypeSymbol { Arity: 1 } named
        && named.ConstructedFrom.ToDisplayString() == "System.Func<TResult>"
        && SymbolEqualityComparer.Default.Equals(named.TypeArguments[0], result);

    // The classes that add default key bindings, of the assemblies the app references and then of the app itself, an assembly
    // after the assemblies it references: the rows of a package that builds on another are added later, and win at the same depth.
    // Among assemblies that do not reference each other, the order is that of their names.
    private static ImmutableArray<DefaultsInfo> ReadDefaults(Compilation compilation)
    {
        var found = new List<(IAssemblySymbol Assembly, DefaultsInfo Info)>();
        foreach (IAssemblySymbol reference in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            AddDefaults(found, reference, compilation);
        }

        var ordered = ImmutableArray.CreateBuilder<DefaultsInfo>();
        var remaining = found
            .OrderBy(static f => f.Assembly.Name, StringComparer.Ordinal)
            .ThenBy(static f => f.Info.TypeName, StringComparer.Ordinal)
            .ToList();
        var reach = new Dictionary<IAssemblySymbol, HashSet<IAssemblySymbol>>(SymbolEqualityComparer.Default);
        while (remaining.Count > 0)
        {
            int next = 0;
            for (int i = 0; i < remaining.Count; i++)
            {
                IAssemblySymbol candidate = remaining[i].Assembly;
                if (
                    !remaining.Any(other =>
                        !SymbolEqualityComparer.Default.Equals(other.Assembly, candidate) && Reaches(candidate, other.Assembly, reach)
                    )
                )
                {
                    next = i;
                    break;
                }
            }

            ordered.Add(remaining[next].Info);
            remaining.RemoveAt(next);
        }

        var own = new List<(IAssemblySymbol Assembly, DefaultsInfo Info)>();
        AddDefaults(own, compilation.Assembly, compilation);
        ordered.AddRange(own.Select(static o => o.Info));
        return ordered.ToImmutable();
    }

    private static void AddDefaults(List<(IAssemblySymbol Assembly, DefaultsInfo Info)> found, IAssemblySymbol assembly, Compilation compilation)
    {
        foreach (AttributeData attribute in assembly.GetAttributes())
        {
            if (
                attribute.AttributeClass?.ToDisplayString() != DefaultKeyBindingsAttributeName
                || attribute.ConstructorArguments.Length != 1
                || attribute.ConstructorArguments[0].Value is not INamedTypeSymbol type
            )
            {
                continue;
            }

            // The method the module initializer names: of a class neither generic nor nested in a generic class (as for
            // HasRegister), static and neither abstract nor virtual nor generic (as for HasRegister), with a keymap as its one
            // parameter, taken by value as the method group's delegate takes it, and one the app's code can call (public, or internal in the
            // app itself and in an assembly that shows the app its internals).
            bool callable =
                !type.IsGenericType
                && type.GetMembers(AddDefaultsName)
                    .OfType<IMethodSymbol>()
                    .Any(m =>
                        m.IsStatic
                        && !m.IsAbstract
                        && !m.IsVirtual
                        && !m.IsGenericMethod
                        && m.ReturnsVoid
                        && m.Parameters.Length == 1
                        && m.Parameters[0].RefKind == RefKind.None
                        && m.Parameters[0].Type.ToDisplayString() == "XylemUI.Keymap"
                        && compilation.IsSymbolAccessibleWithin(m, compilation.Assembly)
                    );
            found.Add(
                (
                    assembly,
                    new DefaultsInfo(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), type.ToDisplayString(), assembly.Name, callable)
                )
            );
        }
    }

    // Whether an assembly references another, directly or through the assemblies it references.
    private static bool Reaches(IAssemblySymbol from, IAssemblySymbol to, Dictionary<IAssemblySymbol, HashSet<IAssemblySymbol>> reach)
    {
        if (!reach.TryGetValue(from, out HashSet<IAssemblySymbol>? seen))
        {
            seen = new HashSet<IAssemblySymbol>(SymbolEqualityComparer.Default);
            var stack = new Stack<IAssemblySymbol>();
            stack.Push(from);
            while (stack.Count > 0)
            {
                foreach (IModuleSymbol module in stack.Pop().Modules)
                {
                    foreach (IAssemblySymbol reference in module.ReferencedAssemblySymbols)
                    {
                        if (seen.Add(reference))
                        {
                            stack.Push(reference);
                        }
                    }
                }
            }

            reach.Add(from, seen);
        }

        return seen.Contains(to);
    }

    private static void Write(GeneratorSink output, ImmutableArray<ActionInfo> actions, AssemblyInfo assembly)
    {
        var valid = new List<ActionInfo>();
        var byName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (TableInfo referenced in assembly.Tables)
        {
            foreach (string name in referenced.Names)
            {
                string owner = "an action of " + referenced.Assembly;
                if (byName.TryGetValue(name, out string? first))
                {
                    // Two of the assemblies this one references give the name: neither is this assembly's, so the error has no
                    // place in its source. Without it the app would build and throw in its module initializer.
                    output.Report(DuplicateName, Location.None, name, first, owner);
                }
                else
                {
                    byName.Add(name, owner);
                }
            }
        }

        foreach (ActionInfo action in actions.OrderBy(static a => a.DisplayName, StringComparer.Ordinal))
        {
            Location location = action.Location?.ToLocation() ?? Location.None;
            if (!action.IsAction)
            {
                output.Report(NotAnAction, location, action.DisplayName);
                continue;
            }

            if (!action.Reachable)
            {
                output.Report(NotReachable, location, action.DisplayName);
                continue;
            }

            if (!action.HasConstructor)
            {
                output.Report(NoConstructor, location, action.DisplayName);
                continue;
            }

            if (action.Name.Length == 0)
            {
                output.Report(EmptyName, location, action.DisplayName);
                continue;
            }

            if (byName.TryGetValue(action.Name, out string? other))
            {
                output.Report(DuplicateName, location, action.Name, other, action.DisplayName);
                continue;
            }

            foreach (string property in action.Unsupported)
            {
                output.Report(UnsupportedArgument, location, action.DisplayName, property);
            }

            TitleInfo? title = action.Title is null ? null : Locate(action.Title, assembly);
            if (title is not null)
            {
                switch (title.Kind)
                {
                    case TitleKind.Half:
                        output.Report(HalfTitle, location, action.DisplayName);
                        break;
                    case TitleKind.NotMessages:
                        output.Report(NotMessages, location, action.DisplayName, title.DisplayName);
                        break;
                    case TitleKind.NotTitleMessage:
                        output.Report(NotTitleMessage, location, action.DisplayName, title.DisplayName, title.Message);
                        break;
                    case TitleKind.Ambiguous:
                        string several = string.Join("', '", DictionariesNamed(title, assembly));
                        output.Report(AmbiguousMessages, location, action.DisplayName, title.DisplayName, several);
                        break;
                    default:
                        break;
                }
            }

            byName.Add(action.Name, action.DisplayName);
            valid.Add(action with { Title = title });
        }

        foreach (DefaultsInfo defaults in assembly.Defaults)
        {
            if (!defaults.Callable)
            {
                output.Report(NoAddDefaults, Location.None, defaults.DisplayName, defaults.Assembly);
            }
        }

        // One wrapper owns a window's backdrop and title bar, and wrappers have no order to be stacked in: with two, none is set.
        if (assembly.WindowThemes.Count > 1)
        {
            Location second = assembly.WindowThemes.ElementAt(1).Location?.ToLocation() ?? Location.None;
            string named = string.Join("', '", assembly.WindowThemes.Select(static t => t.DisplayName));
            output.Report(TwoWindowThemes, second, named);
        }

        foreach (WindowThemeInfo theme in assembly.WindowThemes)
        {
            if (!theme.Callable)
            {
                output.Report(NoWrap, theme.Location?.ToLocation() ?? Location.None, theme.DisplayName);
            }
        }

        WindowThemeInfo? wrapper = assembly.WindowThemes.Count == 1 ? assembly.WindowThemes.First() : null;

        // An app runs on one host, and hosts have no order in which one would win: with two, none is registered, and XylemApp.Run
        // throws for want of one. The errors have no place in the app's source: the attributes are the referenced assemblies'.
        if (assembly.Hosts.Count > 1)
        {
            string named = string.Join("', '", assembly.Hosts.Select(static h => h.DisplayName));
            output.Report(TwoPlatformHosts, Location.None, named);
        }

        foreach (HostInfo host in assembly.Hosts)
        {
            if (!host.Callable)
            {
                output.Report(NoRegister, Location.None, host.DisplayName, host.Assembly);
            }
        }

        HostInfo? platformHost = assembly.Hosts.Count == 1 ? assembly.Hosts.First() : null;

        // A library with no action has no table. An app has one even with none of its own when its module initializer has work:
        // the tables it references, their default key bindings, the root wrapper of its windows, or its host.
        if (
            valid.Count == 0
            && !(
                assembly.IsApp
                && (assembly.Tables.Count > 0 || assembly.Defaults.Count > 0 || wrapper is { Callable: true } || platformHost is { Callable: true })
            )
        )
        {
            return;
        }

        // A run that keeps the diagnostics makes no text.
        if (!output.WritesSources)
        {
            return;
        }

        string table = assembly.Identifier + "Actions";
        var text = new StringBuilder();
        _ = text.Append("// <auto-generated/>\n");
        _ = text.Append("#nullable enable\n\n");
        if (valid.Count > 0)
        {
            _ = text.Append("[assembly: global::XylemUI.ActionTableAttribute(typeof(global::XylemUI.Generated.")
                .Append(table)
                .Append("), new string[] { ");
            _ = text.Append(string.Join(", ", valid.Select(static a => SymbolDisplay.FormatLiteral(a.Name, quote: true))));
            _ = text.Append(" })]\n\n");
        }

        _ = text.Append("namespace XylemUI.Generated\n{\n");
        _ = text.Append("    /// <summary>The actions of this assembly, by their names (XylemUI.Generators).</summary>\n");
        _ = text.Append("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n");
        _ = text.Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"XylemUI.Generators\", \"1\")]\n");
        _ = text.Append("    ").Append(valid.Count > 0 ? "public" : "internal").Append(" static class ").Append(table).Append("\n    {\n");
        if (valid.Count > 0 && assembly.Grouped)
        {
            WriteGroups(text, valid);
        }
        else if (valid.Count > 0)
        {
            _ = text.Append("        /// <summary>Adds the actions of this assembly to <see cref=\"global::XylemUI.ActionRegistry\"/>.</summary>\n");
            _ = text.Append("        public static void Register()\n        {\n");
            foreach (ActionInfo action in valid)
            {
                WriteRegistration(text, action, valid.IndexOf(action));
            }

            _ = text.Append("        }\n");
        }

        for (int i = 0; i < valid.Count; i++)
        {
            if (valid[i].Arguments.Count > 0)
            {
                WriteSetter(text, valid[i], i);
            }

            if (valid[i].Compared.Count > 0)
            {
                WriteComparison(text, valid[i], i);
            }
        }

        if (assembly.IsApp)
        {
            if (valid.Count > 0)
            {
                _ = text.Append('\n');
            }

            _ = text.Append("        [global::System.Runtime.CompilerServices.ModuleInitializer]\n");
            _ = text.Append("        internal static void RegisterAll()\n        {\n");
            foreach (TableInfo reference in assembly.Tables.OrderBy(static t => t.TypeName, StringComparer.Ordinal))
            {
                _ = text.Append("            ").Append(reference.TypeName).Append(".Register();\n");
            }

            if (valid.Count > 0)
            {
                _ = text.Append("            Register();\n");
            }

            // After the actions: a row may name one. In the order ReadDefaults gave, which the rows' precedence follows.
            foreach (DefaultsInfo defaults in assembly.Defaults)
            {
                if (defaults.Callable)
                {
                    _ = text.Append("            global::XylemUI.Keymap.RegisterDefaults(").Append(defaults.TypeName).Append(".AddDefaults);\n");
                }
            }

            if (wrapper is { Callable: true })
            {
                _ = text.Append("            global::XylemUI.WindowRoot.SetWrapper(").Append(wrapper.TypeName).Append(".Wrap);\n");
            }

            // Last: nothing above reads the host. XylemApp.Run reads it, after the module initializers of the app have run.
            if (platformHost is { Callable: true })
            {
                _ = text.Append("            ").Append(platformHost.TypeName).Append(".Register();\n");
            }

            _ = text.Append("        }\n");
        }

        _ = text.Append("    }\n}\n");
        output.AddSource("XylemUI.Actions.g.cs", text.ToString());
    }

    // The calls that add an action to the registry: its name and the function that makes it, its title, and its comparison.
    private static void WriteRegistration(StringBuilder text, ActionInfo action, int index)
    {
        string number = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _ = text.Append("            global::XylemUI.ActionRegistry.Register(");
        _ = text.Append(SymbolDisplay.FormatLiteral(action.Name, quote: true))
            .Append(", typeof(")
            .Append(action.TypeName)
            .Append("), static () => new ")
            .Append(action.TypeName)
            .Append(action.Arguments.Count > 0 ? "(), Set" + number + ");\n" : "());\n");
        if (action.Title is { Kind: TitleKind.Resolved } title)
        {
            _ = text.Append("            global::XylemUI.ActionRegistry.Title(typeof(").Append(action.TypeName).Append("), static () => ");
            _ = text.Append(title.TypeName).Append(".Use().Get().").Append(title.Message).Append(");\n");
        }

        if (action.Compared.Count > 0)
        {
            _ = text.Append("            global::XylemUI.ActionRegistry.Compare(typeof(").Append(action.TypeName).Append("), Same");
            _ = text.Append(number).Append(");\n");
        }
    }

    // A package that registers its actions by groups (ActionGroupsAttribute): Register declares the names and the shapes of the
    // arguments alone, which name no type, and each class that holds actions gets a method that registers them, which the package
    // calls when a part is first made. A method no part calls is trimmed away with the types it names.
    private static void WriteGroups(StringBuilder text, List<ActionInfo> valid)
    {
        _ = text.Append(
            "        /// <summary>Declares the names of the actions of this assembly to <see cref=\"global::XylemUI.ActionRegistry\"/>.</summary>\n"
        );
        _ = text.Append("        public static void Register()\n        {\n");
        _ = text.Append("            global::XylemUI.ActionRegistry.Declare(\n                new string[] { ");
        _ = text.Append(string.Join(", ", valid.Select(static a => SymbolDisplay.FormatLiteral(a.Name, quote: true))));
        _ = text.Append(" },\n                new string?[] { ");
        _ = text.Append(
            string.Join(", ", valid.Select(static a => Shape(a) is { } shape ? SymbolDisplay.FormatLiteral(shape, quote: true) : "null"))
        );
        _ = text.Append(" }\n            );\n        }\n");
        foreach (IGrouping<string, ActionInfo> group in valid.GroupBy(static a => a.Group, StringComparer.Ordinal))
        {
            string method = group.Key.Length == 0 ? "RegisterUngrouped" : "Register" + group.Key;
            _ = text.Append("\n        /// <summary>Adds the actions of <c>").Append(group.Key).Append("</c> to the registry.</summary>\n");
            _ = text.Append("        internal static void ").Append(method).Append("()\n        {\n");
            foreach (ActionInfo action in group)
            {
                WriteRegistration(text, action, valid.IndexOf(action));
            }

            _ = text.Append("        }\n");
        }
    }

    // The arguments of an action as the registry reads them before the action is registered (ActionArgumentShapes): name:kind,
    // separated by commas, an enum as enum=A|B; null for an action with none.
    private static string? Shape(ActionInfo action) =>
        action.Arguments.Count == 0
            ? null
            : string.Join(
                ",",
                action.Arguments.Select(static a => a.Name + ":" + (a.Kind == "enum" ? "enum=" + string.Join("|", a.Members) : a.Kind))
            );

    // The method that compares the arguments of two actions of a type, each with its type's default comparer: what the
    // keymap asks to show the keys of an action with arguments (design §7, "Menu items that name actions").
    private static void WriteComparison(StringBuilder text, ActionInfo action, int index)
    {
        _ = text.Append("\n        private static bool Same")
            .Append(index)
            .Append("(global::XylemUI.IAction left, global::XylemUI.IAction right) =>\n");
        int i = 0;
        foreach (ComparedInfo property in action.Compared)
        {
            _ = text.Append("            ").Append(i == 0 ? string.Empty : "&& ");
            _ = text.Append("global::System.Collections.Generic.EqualityComparer<").Append(property.TypeName).Append(">.Default.Equals(((");
            _ = text.Append(action.TypeName)
                .Append(")left).")
                .Append(Escaped(property.Name))
                .Append(", ((")
                .Append(action.TypeName)
                .Append(")right).");
            _ = text.Append(Escaped(property.Name)).Append(')');
            _ = text.Append(++i == action.Compared.Count ? ";\n" : "\n");
        }
    }

    // The method that sets an action's property from an argument's name and its text. The name is compared without case; a
    // value that is not of the property's type, and a name that is no property, give false.
    private static void WriteSetter(StringBuilder text, ActionInfo action, int index)
    {
        const string Span = "global::System.ReadOnlySpan<char>";
        const string Same = ", global::System.StringComparison.OrdinalIgnoreCase)";
        const string Culture = "global::System.Globalization.CultureInfo.InvariantCulture";
        _ = text.Append("\n        private static bool Set").Append(index).Append("(ref global::XylemUI.IAction action, ");
        _ = text.Append(Span).Append(" name, ").Append(Span).Append(" value)\n        {\n");
        _ = text.Append("            var typed = (").Append(action.TypeName).Append(")action;\n");
        foreach (ArgumentInfo argument in action.Arguments)
        {
            _ = text.Append("            if (global::System.MemoryExtensions.Equals(name, ");
            _ = text.Append(SymbolDisplay.FormatLiteral(argument.Name, quote: true)).Append(Same).Append(")\n            {\n");
            string parsed = "parsed";
            switch (argument.Kind)
            {
                case "string":
                    parsed = "value.ToString()";
                    break;
                case "bool":
                    _ = text.Append(
                        "                if (!bool.TryParse(value, out bool parsed))\n                {\n                    return false;\n                }\n\n"
                    );
                    break;
                case "enum":
                    _ = text.Append("                ").Append(argument.TypeName).Append(" parsed;\n");
                    string keyword = "if";
                    foreach (string member in argument.Members)
                    {
                        _ = text.Append("                ").Append(keyword).Append(" (global::System.MemoryExtensions.Equals(value, ");
                        _ = text.Append(SymbolDisplay.FormatLiteral(member, quote: true)).Append(Same).Append(")\n                {\n");
                        _ = text.Append("                    parsed = ")
                            .Append(argument.TypeName)
                            .Append('.')
                            .Append(Escaped(member))
                            .Append(";\n                }\n");
                        keyword = "else if";
                    }

                    _ = text.Append(
                        argument.Members.Count > 0
                            ? "                else\n                {\n                    return false;\n                }\n\n"
                            : "                return false;\n"
                    );
                    break;
                default:
                    string styles = argument.Kind is "int" or "long" ? "Integer" : "Float";
                    _ = text.Append("                if (!")
                        .Append(argument.Kind)
                        .Append(".TryParse(value, global::System.Globalization.NumberStyles.");
                    _ = text.Append(styles).Append(", ").Append(Culture).Append(", out ").Append(argument.Kind);
                    _ = text.Append(" parsed))\n                {\n                    return false;\n                }\n\n");
                    break;
            }

            if (argument.Kind == "enum" && argument.Members.Count == 0)
            {
                _ = text.Append("            }\n\n");
                continue;
            }

            _ = text.Append(
                argument.UseWith
                    ? "                action = typed with { " + Escaped(argument.Name) + " = " + parsed + " };\n"
                    : "                typed." + Escaped(argument.Name) + " = " + parsed + ";\n"
            );
            _ = text.Append("                return true;\n            }\n\n");
        }

        _ = text.Append("            return false;\n        }\n");
    }

    /// <summary>
    /// Whether the compilation is an app: an executable, which adds what the assemblies it references declare (KM1a, and the
    /// message dictionaries of design §4.11), where a library only declares.
    /// </summary>
    /// <param name="compilation">The compilation.</param>
    /// <returns>Whether its output is an executable.</returns>
    internal static bool IsApp(Compilation compilation) =>
        compilation.Options.OutputKind is OutputKind.ConsoleApplication or OutputKind.WindowsApplication or OutputKind.WindowsRuntimeApplication;

    // A name of the app's code as C# writes it: a keyword gets its '@' back (the symbol's name has none).
    private static string Escaped(string name) => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

    /// <summary>
    /// Returns the assembly's name as a C# identifier: the generated class of each assembly (its actions, its locales of messages)
    /// has its own type name.
    /// </summary>
    /// <param name="assemblyName">The assembly's name.</param>
    /// <returns>The name with each character that is no letter or digit made an underscore, and one before a first digit.</returns>
    internal static string Identifier(string assemblyName)
    {
        var text = new StringBuilder(assemblyName.Length);
        foreach (char c in assemblyName)
        {
            _ = text.Append(char.IsLetterOrDigit(c) ? c : '_');
        }

        if (text.Length == 0 || char.IsDigit(text[0]))
        {
            _ = text.Insert(0, '_');
        }

        return text.ToString();
    }

    // Finds the title's class among the dictionaries this assembly declares, by the name as the attribute writes it. A name the
    // compilation already gives a type keeps that type, unless a dictionary is nearer: the compiler will take the dictionary. A name
    // that finds none is still taken for the one dictionary of its simple name: when that is wrong, the compiler reports the name.
    // With several of the simple name, or with none, the title is an error here: the compiler does not report it in every case.
    private static TitleInfo Locate(TitleInfo title, AssemblyInfo assembly)
    {
        if (title.Written is null && title.Kind != TitleKind.NotFound)
        {
            return title;
        }

        bool isFound = title.Kind != TitleKind.NotFound;
        var types = new HashSet<string>(assembly.Dictionaries, StringComparer.Ordinal);
        if (isFound)
        {
            _ = types.Add(title.DisplayName);
        }

        string? full = title.Written?.Find(types, assembly.GlobalUsings);
        if (isFound && (full is null || !assembly.Dictionaries.Contains(full)))
        {
            return title;
        }

        if (full is null)
        {
            string[] named = DictionariesNamed(title, assembly);
            if (named.Length != 1)
            {
                return title with { Kind = named.Length == 0 ? TitleKind.NotMessages : TitleKind.Ambiguous };
            }

            full = named[0];
        }

        return title with
        {
            Kind = TitleKind.Resolved,
            TypeName = "global::" + full,
            DisplayName = full,
        };
    }

    // The dictionaries of this assembly that have the simple name of the title's class.
    private static string[] DictionariesNamed(TitleInfo title, AssemblyInfo assembly)
    {
        string name = title.Written?.SimpleName ?? title.DisplayName;
        return [.. assembly.Dictionaries.Where(full => string.Equals(full.Substring(full.LastIndexOf('.') + 1), name, StringComparison.Ordinal))];
    }

    private sealed record ActionInfo(
        string Name,
        string TypeName,
        string DisplayName,
        bool IsAction,
        bool HasConstructor,
        bool Reachable,
        string Group,
        EquatableArray<ArgumentInfo> Arguments,
        EquatableArray<string> Unsupported,
        EquatableArray<ComparedInfo> Compared,
        TitleInfo? Title,
        LocationInfo? Location
    );

    // TypeName: the dictionary's class, fully qualified; empty until Locate finds one the compilation does not have. DisplayName: the
    // class as a diagnostic names it. Message: the message's member. Written: the class as the attribute writes it.
    private sealed record TitleInfo(TitleKind Kind, string TypeName, string DisplayName, string Message, WrittenTypeName? Written);

    // Resolved: the table reads the title. NotFound: the compilation has no such class, before Locate. The others are errors.
    private enum TitleKind
    {
        Resolved,
        NotFound,
        Half,
        NotMessages,
        NotTitleMessage,
        Ambiguous,
    }

    private sealed record ComparedInfo(string Name, string TypeName);

    private sealed record ArgumentInfo(string Name, string Kind, string TypeName, EquatableArray<string> Members, bool UseWith);

    private sealed record TableInfo(string TypeName, string Assembly, EquatableArray<string> Names);

    private sealed record DefaultsInfo(string TypeName, string DisplayName, string Assembly, bool Callable);

    private sealed record WindowThemeInfo(string TypeName, string DisplayName, bool Callable, LocationInfo? Location);

    private sealed record HostInfo(string TypeName, string DisplayName, string Assembly, bool Callable);

    private sealed record AssemblyInfo(
        string Identifier,
        bool IsApp,
        bool Grouped,
        EquatableArray<TableInfo> Tables,
        EquatableArray<DefaultsInfo> Defaults,
        EquatableArray<WindowThemeInfo> WindowThemes,
        EquatableArray<HostInfo> Hosts,
        EquatableArray<string> Dictionaries,
        EquatableArray<UsingInfo> GlobalUsings
    );
}
