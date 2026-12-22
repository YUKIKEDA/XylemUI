using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace XylemUI.Generators;

/// <summary>
/// The name of a type as an attribute's <c>typeof</c> writes it, with the namespaces and the usings it is read in. A class that a
/// generator writes for the same assembly is not in the compilation the generators read, so the compiler's symbol for the name says
/// nothing of its namespace; this finds the class among the names the assembly will have, in the order C# looks names up.
/// </summary>
/// <param name="Name">The name as written, without spaces, and with <c>global::</c> when it is written with it.</param>
/// <param name="Scopes">The namespaces around the attribute, the innermost first; the last is the file, with no namespace.</param>
internal sealed record WrittenTypeName(string Name, EquatableArray<NameScope> Scopes)
{
    private const string Global = "global::";

    /// <summary>
    /// Gets the name without its namespace.
    /// </summary>
    public string SimpleName => Name.Substring(Name.LastIndexOfAny(['.', ':']) + 1);

    /// <summary>
    /// Reads the type that a named argument of an attribute gives with <c>typeof</c>.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The name, or <see langword="null"/> when the source gives none that a class without type parameters can have.</returns>
    public static WrittenTypeName? Read(AttributeData attribute, string argument, CancellationToken cancellationToken)
    {
        if (attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken) is not AttributeSyntax syntax)
        {
            return null;
        }

        TypeOfExpressionSyntax? type = syntax
            .ArgumentList?.Arguments.FirstOrDefault(a => a.NameEquals?.Name.Identifier.ValueText == argument)
            ?.Expression.DescendantNodesAndSelf()
            .OfType<TypeOfExpressionSyntax>()
            .FirstOrDefault();
        if (NameOf(type?.Type) is not { } name)
        {
            return null;
        }

        var scopes = ImmutableArray.CreateBuilder<NameScope>();
        BaseNamespaceDeclarationSyntax[] namespaces = [.. syntax.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()];
        string full = string.Join(".", Enumerable.Reverse(namespaces).Select(static n => NameOf(n.Name)));
        foreach (BaseNamespaceDeclarationSyntax declaration in namespaces)
        {
            // namespace A.B { } is B in A: the usings are those of B, and A is a scope without any.
            EquatableArray<UsingInfo> usings = ReadUsings(declaration.Usings, isGlobal: false);
            for (NameSyntax? part = declaration.Name; part is not null; part = (part as QualifiedNameSyntax)?.Left)
            {
                scopes.Add(new NameScope(full, usings));
                usings = default;
                full = full.Substring(0, Math.Max(full.LastIndexOf('.'), 0));
            }
        }

        SyntaxList<UsingDirectiveSyntax> file = (syntax.SyntaxTree.GetRoot(cancellationToken) as CompilationUnitSyntax)?.Usings ?? default;
        scopes.Add(new NameScope(string.Empty, ReadUsings(file, isGlobal: false)));
        return new WrittenTypeName(name, new EquatableArray<NameScope>(scopes.ToImmutable()));
    }

    /// <summary>
    /// Reads the global usings of a compilation, which every file has.
    /// </summary>
    /// <param name="compilation">The compilation.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The usings.</returns>
    public static EquatableArray<UsingInfo> ReadGlobalUsings(Compilation compilation, CancellationToken cancellationToken) =>
        new([
            .. compilation
                .SyntaxTrees.Select(tree => tree.GetRoot(cancellationToken))
                .OfType<CompilationUnitSyntax>()
                .SelectMany(static unit => ReadUsings(unit.Usings, isGlobal: true)),
        ]);

    /// <summary>
    /// Finds the type the name refers to.
    /// </summary>
    /// <param name="types">The full names of the types it can refer to.</param>
    /// <param name="globalUsings">The global usings of the compilation.</param>
    /// <returns>
    /// The full name of the type, or <see langword="null"/> when the name refers to none of them, or to several through the usings of
    /// one scope.
    /// </returns>
    public string? Find(ICollection<string> types, EquatableArray<UsingInfo> globalUsings)
    {
        NameScope[] scopes = [.. Scopes];
        int dot = Name.IndexOf('.');
        string first = dot < 0 ? Name : Name.Substring(0, dot);
        for (int i = 0; i < scopes.Length; i++)
        {
            string member = scopes[i].Member(Name);
            if (types.Contains(member))
            {
                return member;
            }

            UsingInfo[] usings = i == scopes.Length - 1 ? [.. scopes[i].Usings, .. globalUsings] : [.. scopes[i].Usings];
            if (usings.FirstOrDefault(u => u.Alias == first) is { } alias)
            {
                return FindFrom(alias.Name + Name.Substring(first.Length), i);
            }

            if (dot < 0)
            {
                string[] imported =
                [
                    .. usings.Where(static u => u.Alias is null).Select(u => FindFrom(u.Name + "." + Name, i)).OfType<string>().Distinct(),
                ];
                if (imported.Length > 0)
                {
                    return imported.Length == 1 ? imported[0] : null;
                }
            }
        }

        return null;

        // The name a using gives is read in the scopes around the using, without their usings.
        string? FindFrom(string name, int scope) => scopes.Skip(scope).Select(s => s.Member(name)).FirstOrDefault(types.Contains);
    }

    private static EquatableArray<UsingInfo> ReadUsings(SyntaxList<UsingDirectiveSyntax> usings, bool isGlobal)
    {
        var read = ImmutableArray.CreateBuilder<UsingInfo>();
        foreach (UsingDirectiveSyntax directive in usings)
        {
            if (
                directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword) == isGlobal
                && !directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword)
                && NameOf(directive.Name) is { } name
            )
            {
                read.Add(new UsingInfo(directive.Alias?.Name.Identifier.ValueText, name));
            }
        }

        return new EquatableArray<UsingInfo>(read.ToImmutable());
    }

    // The text of a name without its spaces and comments, or null for a type that is no name or has type arguments.
    private static string? NameOf(TypeSyntax? type) =>
        type switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            QualifiedNameSyntax name when NameOf(name.Left) is { } left && NameOf(name.Right) is { } right => left + "." + right,
            AliasQualifiedNameSyntax name when NameOf(name.Name) is { } right => name.Alias.Identifier.IsKind(SyntaxKind.GlobalKeyword)
                ? Global + right
                : name.Alias.Identifier.ValueText + "." + right,
            _ => null,
        };
}

/// <summary>
/// A namespace a name is read in, or the file around the namespaces.
/// </summary>
/// <param name="Namespace">The namespace's full name; empty for the file.</param>
/// <param name="Usings">The usings written in it, the global ones left out.</param>
internal sealed record NameScope(string Namespace, EquatableArray<UsingInfo> Usings)
{
    /// <summary>
    /// Returns the full name that a name has as a member of the namespace.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The full name; that of a name written with <c>global::</c> is the rest of it.</returns>
    public string Member(string name) =>
        name.StartsWith("global::", StringComparison.Ordinal) ? name.Substring("global::".Length)
        : Namespace.Length == 0 ? name
        : Namespace + "." + name;
}

/// <summary>
/// A using of a namespace, or an alias.
/// </summary>
/// <param name="Alias">The alias, or <see langword="null"/> for the using of a namespace.</param>
/// <param name="Name">The name it gives.</param>
internal sealed record UsingInfo(string? Alias, string Name);
