using Gallery;

namespace XylemUI.Gallery.Tests;

// The code a sample's card shows is the code that runs (design §13.3, "ソースコード"), and the header's link to it on GitHub names a
// file of the repository (Issue #1795, the answer to question 5).
public sealed class SampleSourceTests
{
    /// <summary>
    /// Every sample's code is the body of its method in the repository's file, with the body's indent taken off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The samples of the catalog, and their files in the repository, found from the folder the build wrote.
    ///
    /// Steps:
    /// - Read each sample's code; read its file in the repository.
    ///
    /// Expected:
    /// - The code is not empty, starts with no space, and each of its lines, indented by 8 spaces, is a line of the file, in order,
    ///   right after the line "    {" that follows the method's signature.
    /// </remarks>
    [Fact]
    public void Of_EachSample_IsTheBodyOfItsMethodInTheRepository()
    {
        foreach (GallerySample sample in GalleryCatalog.Parts.SelectMany(static p => p.Samples))
        {
            string code = SampleSource.Of(sample);
            string[] file = File.ReadAllLines(Path.Combine(RepositoryRoot(), GalleryPaths.Folder, "Samples", sample.File));
            int start = Array.FindIndex(file, l => l.Contains(" " + sample.Method + "()", StringComparison.Ordinal)) + 2;
            string[] lines = code.Split('\n');

            Assert.False(string.IsNullOrWhiteSpace(code), sample.Method);
            Assert.False(char.IsWhiteSpace(code[0]), sample.Method);
            Assert.Equal("    {", file[start - 1]);
            Assert.Equal([.. lines.Select(static l => l.Length == 0 ? string.Empty : "        " + l)], file[start..(start + lines.Length)]);
        }
    }

    /// <summary>
    /// The file each control's page links to is in the repository, and the link is that file on GitHub's main branch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The controls of the catalog.
    ///
    /// Steps:
    /// - Read each control's source path and address.
    ///
    /// Expected:
    /// - The path names a file under the repository's root; the address is https://github.com/YUKIKEDA/XylemUI/blob/main/ and the path.
    /// </remarks>
    [Fact]
    public void SourcePath_EachControl_IsAFileOfTheRepository()
    {
        foreach (GalleryPart part in GalleryCatalog.Parts)
        {
            Assert.True(File.Exists(Path.Combine(RepositoryRoot(), part.SourcePath)), part.SourcePath);
            Assert.Equal("https://github.com/YUKIKEDA/XylemUI/blob/main/" + part.SourcePath, part.SourceUri.ToString());
        }
    }

    // The folder of global.json above the test's output.
    private static string RepositoryRoot()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "global.json")))
        {
            folder = Path.GetDirectoryName(folder);
        }

        return folder ?? throw new InvalidOperationException("No global.json is above " + AppContext.BaseDirectory);
    }
}
