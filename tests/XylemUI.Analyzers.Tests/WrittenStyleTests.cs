using System.Reflection;
using System.Text.RegularExpressions;

namespace XylemUI.Analyzers.Tests;

// While the developer tools try a value on a node, the node's layout style has that value (design §12.6, "動いているアプリの値を変えて試す"). Code
// that changes a part of the style starts from what the app wrote, or the tried value would be written as the app's.
public sealed partial class WrittenStyleTests
{
    /// <summary>
    /// No code of the libraries changes a part of the style that a node shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sources of the libraries.
    ///
    /// Steps:
    /// - Look for a <c>with</c> after a node's layout style.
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
                && ChangeOfTheShownStyle.IsMatch(File.ReadAllText(path))
            );

        Assert.Empty(found);
    }

    [GeneratedRegex(@"\.Layout\s*\.Style\s+with\b")]
    private static partial Regex ChangeOfTheShownStyle { get; }
}
