using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace XylemUI.Analyzers.Tests;

// While the developer tools try a value on a node, the node's layout style has that value (design §12.6, "動いているアプリの値を変えて試す"). Code
// that changes a part of the style starts from what the app wrote, or the tried value would be written as the app's.
public sealed class WrittenStyleTests
{
    /// <summary>
    /// No code of the libraries writes a layout style that starts from the one a node shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sources of the libraries.
    ///
    /// Steps:
    /// - Look for a <c>with</c> on a node's layout style, for a <c>SetStyle</c> that is given it or a part of it, and for a method that
    ///   returns it, each also through a local.
    ///
    /// Expected:
    /// - There is none: <c>UiTree.WrittenStyleOf</c> is what such code reads.
    /// </remarks>
    [Fact]
    public void ChangesOfAStyle_StartFromTheAppsOwn()
    {
        string root = typeof(WrittenStyleTests)
            .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(static metadata => metadata.Key == "XylemUI.Analyzers.Tests.SourceRoot")
            .Value!;
        string separator = Path.DirectorySeparatorChar.ToString();
        IEnumerable<string> found = Directory
            .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path =>
                !path.Contains(separator + "obj" + separator, StringComparison.Ordinal)
                && !path.Contains(separator + "bin" + separator, StringComparison.Ordinal)
            )
            .SelectMany(path => LinesOf(File.ReadAllText(path)).Select(line => $"{Path.GetFileName(path)}:{line}"));

        Assert.Empty(found);
    }

    /// <summary>
    /// The check sees each form in which the shown style comes into what is written, and none of what only reads it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The body of a method.
    ///
    /// Steps:
    /// - Check it.
    ///
    /// Expected:
    /// - It is found, or it is not.
    /// </remarks>
    /// <param name="body">The body.</param>
    /// <param name="isFound">Whether the check finds it.</param>
    [Theory]
    [InlineData("tree.SetStyle(node, tree.Nodes.GetRef(node).Layout.Style with { Hidden = true });", true)]
    [InlineData("LayoutStyle style = tree.Nodes.GetRef(node).Layout.Style; tree.SetStyle(node, style with { Hidden = true });", true)]
    [InlineData("ref readonly LayoutStyle style = ref n.Layout.Style; tree.SetStyle(node, style with { Hidden = true });", true)]
    [InlineData("var style = n.Layout.Style; style.Hidden = true; tree.SetStyle(node, style);", true)]
    [InlineData("LayoutStyle style; style = n.Layout.Style; LayoutStyle next = style; tree.SetStyle(node, next);", true)]
    [InlineData("ref LayoutState layout = ref n.Layout; tree.SetStyle(node, layout.Style with { Hidden = true });", true)]
    [InlineData("tree.SetStyle(node, tree.WrittenStyleOf(node) with { Padding = n.Layout.Style.Padding });", true)]
    [InlineData("LayoutStyle next = wide ? n.Layout.Style : default; tree.SetStyle(node, next);", true)]
    [InlineData("return n.Layout.Style;", true)]
    [InlineData("LayoutStyle style = tree.WrittenStyleOf(node); tree.SetStyle(node, style with { Hidden = true });", false)]
    [InlineData(
        "LayoutStyle style = n.Layout.Style; if (style.Hidden) { tree.SetStyle(node, tree.WrittenStyleOf(node) with { Hidden = false }); }",
        false
    )]
    [InlineData("leaf.SetStyle(leaf.Style with { Language = language });", false)]
    public void Check_SeesEachForm(string body, bool isFound) => Assert.Equal(isFound, LinesOf("class C { LayoutStyle M() { " + body + " } }").Any());

    // The lines where a member writes, or returns, a style that starts from the one a node shows. By the names alone: a local is followed
    // inside its member, a style given to another method is not.
    private static IEnumerable<int> LinesOf(string source)
    {
        SyntaxNode file = CSharpSyntaxTree.ParseText(source).GetRoot();
        foreach (MemberDeclarationSyntax member in file.DescendantNodes().OfType<MemberDeclarationSyntax>())
        {
            if (
                member is BaseTypeDeclarationSyntax or BaseNamespaceDeclarationSyntax or MethodDeclarationSyntax { Identifier.Text: "WrittenStyleOf" }
            )
            {
                continue;
            }

            var layouts = new HashSet<string>(StringComparer.Ordinal);
            var styles = new HashSet<string>(StringComparer.Ordinal);
            (string Name, ExpressionSyntax Value)[] given =
            [
                .. member
                    .DescendantNodes()
                    .OfType<VariableDeclaratorSyntax>()
                    .Where(static local => local.Initializer is not null)
                    .Select(static local => (local.Identifier.Text, local.Initializer!.Value)),
                .. member
                    .DescendantNodes()
                    .OfType<AssignmentExpressionSyntax>()
                    .Where(static write => write.Left is IdentifierNameSyntax)
                    .Select(static write => (((IdentifierNameSyntax)write.Left).Identifier.Text, write.Right)),
            ];
            int known = -1;
            while (layouts.Count + styles.Count > known)
            {
                known = layouts.Count + styles.Count;
                foreach ((string name, ExpressionSyntax value) in given)
                {
                    if (IsLayout(Plain(value)))
                    {
                        _ = layouts.Add(name);
                    }

                    if (IsStyle(value))
                    {
                        _ = styles.Add(name);
                    }
                }
            }

            foreach (SyntaxNode node in member.DescendantNodes())
            {
                bool writes = node switch
                {
                    WithExpressionSyntax change => IsStyle(change.Expression),
                    InvocationExpressionSyntax { ArgumentList.Arguments: { Count: > 1 } arguments } call => NameOf(call) == "SetStyle"
                        && arguments[1].DescendantNodes().OfType<ExpressionSyntax>().Any(IsStyle),
                    ReturnStatementSyntax { Expression: { } value } => IsStyle(value) && ReturnsAStyle(member),
                    ArrowExpressionClauseSyntax { Expression: { } value } => IsStyle(value) && ReturnsAStyle(member),
                    _ => false,
                };
                if (writes)
                {
                    yield return node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                }
            }

            bool IsLayout(ExpressionSyntax value) =>
                value switch
                {
                    IdentifierNameSyntax name => name.Identifier.Text == "Layout" || layouts.Contains(name.Identifier.Text),
                    MemberAccessExpressionSyntax access => access.Name.Identifier.Text == "Layout",
                    _ => false,
                };

            // The whole style, or a change of it.
            bool IsStyle(ExpressionSyntax value) =>
                Plain(value) switch
                {
                    IdentifierNameSyntax name => name.Parent is not MemberAccessExpressionSyntax { Name: var part } || part != name
                        ? styles.Contains(name.Identifier.Text)
                        : false,
                    MemberAccessExpressionSyntax access => access.Name.Identifier.Text == "Style" && IsLayout(Plain(access.Expression)),
                    WithExpressionSyntax change => IsStyle(change.Expression),
                    ConditionalExpressionSyntax choice => IsStyle(choice.WhenTrue) || IsStyle(choice.WhenFalse),
                    _ => false,
                };
        }
    }

    private static ExpressionSyntax Plain(ExpressionSyntax value) =>
        value switch
        {
            RefExpressionSyntax reference => Plain(reference.Expression),
            ParenthesizedExpressionSyntax inside => Plain(inside.Expression),
            _ => value,
        };

    private static string? NameOf(InvocationExpressionSyntax call) =>
        call.Expression switch
        {
            MemberAccessExpressionSyntax access => access.Name.Identifier.Text,
            IdentifierNameSyntax name => name.Identifier.Text,
            _ => null,
        };

    // A reference to the style, as LayoutEngine.StyleOf returns, is a way to read it.
    private static bool ReturnsAStyle(MemberDeclarationSyntax member) =>
        member switch
        {
            MethodDeclarationSyntax { ReturnType: RefTypeSyntax } => false,
            MethodDeclarationSyntax method => method.ReturnType.ToString().EndsWith("LayoutStyle", StringComparison.Ordinal),
            PropertyDeclarationSyntax property => property.Type.ToString().EndsWith("LayoutStyle", StringComparison.Ordinal),
            _ => false,
        };
}
