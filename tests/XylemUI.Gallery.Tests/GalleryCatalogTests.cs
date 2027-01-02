using Gallery;

namespace XylemUI.Gallery.Tests;

// The Gallery's catalog is plain data: a thread other than the UI thread reads it, as a test with no app does, and no font is
// registered until a page is made.
public sealed class GalleryCatalogTests
{
    /// <summary>
    /// A thread that is not the UI thread reads the catalog: its groups, its controls, and a control by its name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A thread of its own, which is not the UI thread.
    ///
    /// Steps:
    /// - On it, read the groups, every control's name and paths, and the control "Button".
    ///
    /// Expected:
    /// - Nothing throws; there are six groups, the 11 controls of row B1, the 13 of row B2, the 8 of row B3, the 9 of row B4, the 8 of row B5, and the 15 of row B6, and "Button" is found.
    /// </remarks>
    [Fact]
    public void Catalog_ReadOffTheUiThread_IsPlainData()
    {
        int groups = 0;
        int parts = 0;
        GalleryPart? button = null;

        TestThread
            .Start(() =>
            {
                groups = GalleryCatalog.Groups.Count;
                parts = GalleryCatalog.Parts.Count(static p => p.SourcePath.Length > 0 && p.ControlPath.Length > 0);
                button = GalleryCatalog.Find("Button");
            })
            .Join();

        Assert.Equal(6, groups);
        Assert.Equal(64, parts);
        Assert.NotNull(button);
    }
}
