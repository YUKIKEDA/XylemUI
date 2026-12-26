using System.Xml.Linq;

namespace XylemUI.DevToolsTests;

// What an app takes in with XylemUI does not grow by the terminal's tool (design §0, the matrix; Issue #1771): the MCP package comes to
// xylemui-devtools alone, and no other project takes that tool in.
public sealed class DevToolsPackagesTests
{
    /// <summary>
    /// Only the tool's project references the MCP package, and no project under <c>src</c> or <c>samples</c> references the tool's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The project files of <c>src</c> and <c>samples</c>, copied next to the tests.
    ///
    /// Steps:
    /// - Read the package and project references of each.
    ///
    /// Expected:
    /// - The tool alone has a package whose name starts with "ModelContextProtocol"; none has the tool's project; and the tool has no
    ///   project of XylemUI, which it would carry a copy of.
    /// </remarks>
    [Fact]
    public void Mcp_IsInTheToolAlone()
    {
        const string Tool = "XylemUI.DevTools.Cli";
        string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "projects"), "*.csproj", SearchOption.AllDirectories);
        Dictionary<string, string[]> packages = files.ToDictionary(NameOf, file => References(file, "PackageReference"));
        Dictionary<string, string[]> projects = files.ToDictionary(NameOf, file => References(file, "ProjectReference"));

        Assert.Contains("XylemUI.Core", packages.Keys);
        Assert.Contains("Counter", packages.Keys);
        Assert.Equal(
            [Tool],
            packages
                .Where(project => project.Value.Any(name => name.StartsWith("ModelContextProtocol", StringComparison.Ordinal)))
                .Select(project => project.Key)
        );
        Assert.DoesNotContain(projects, project => project.Value.Any(path => NameOf(path) == Tool));
        Assert.Empty(projects[Tool]);
    }

    private static string NameOf(string path) => Path.GetFileNameWithoutExtension(path.Replace('\\', '/'));

    private static string[] References(string file, string kind) =>
        [.. XDocument.Load(file).Descendants(kind).Select(reference => (string?)reference.Attribute("Include") ?? string.Empty)];
}
