using Gallery;
using XylemUI.Testing.XUnit;

namespace XylemUI.Gallery.Tests;

// The settings the Gallery keeps between runs (design §13.3, "設定の保存"; Issue #1795, proposals 7 and 8): what is read from a file
// that is missing, broken, or of values the Gallery does not know, and what is written.
public sealed class GallerySettingsTests
{
    /// <summary>
    /// A folder with no file, a file that is no JSON, and a file of another shape all give the defaults, and the file is left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A folder of its own, with no file, or a settings.json of each case's text.
    ///
    /// Steps:
    /// - Read the settings.
    ///
    /// Expected:
    /// - The theme and the language follow the OS, and there are no favorites and no recent controls; the file's text is the same.
    /// </remarks>
    /// <param name="text">The file's text; <see langword="null"/> for no file.</param>
    [UiTheory]
    [InlineData(null)]
    [InlineData("not json {")]
    [InlineData("[1, 2, 3]")]
    [InlineData("")]
    public void Load_MissingOrBrokenFile_GivesTheDefaults(string? text)
    {
        using var folder = new TemporaryFolder();
        if (text is not null)
        {
            File.WriteAllText(folder.Settings, text);
        }

        GallerySettings settings = GallerySettings.Load(folder.Path);

        Assert.Equal(GalleryTheme.System, settings.Theme.Get());
        Assert.Equal(GalleryLanguage.System, settings.Language.Get());
        Assert.Empty(settings.Favorites.Get());
        Assert.Empty(settings.Recent.Get());
        Assert.Equal(text, File.Exists(folder.Settings) ? File.ReadAllText(folder.Settings) : null);
    }

    /// <summary>
    /// A field of a value the Gallery does not know, or of another shape, gives its default and leaves the other fields; a name of
    /// a control the Gallery does not have, a repeat, and a name that is no text are dropped; the recent list keeps 8.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A settings.json whose theme is "dark", whose language is 3, whose favorites hold "Button", "Gone", "Button", and 7, and
    ///   whose recent list holds 10 names of controls and an unknown one.
    ///
    /// Steps:
    /// - Read the settings.
    ///
    /// Expected:
    /// - Dark; the OS's language; the favorites are Button; the recent list is the first 8 known names, in their order.
    /// </remarks>
    [UiFact]
    public void Load_UnknownValuesAndNames_DropOnlyThose()
    {
        using var folder = new TemporaryFolder();
        string[] names = [.. GalleryCatalog.Parts.Select(static p => p.Name).Take(10)];
        string recent = string.Join(", ", names.Select(static n => "\"" + n + "\""));
        File.WriteAllText(
            folder.Settings,
            "{\"theme\": \"dark\", \"language\": 3, \"favorites\": [\"Button\", \"Gone\", \"Button\", 7], \"recent\": [\"Gone\", " + recent + "]}"
        );

        GallerySettings settings = GallerySettings.Load(folder.Path);

        Assert.Equal(GalleryTheme.Dark, settings.Theme.Get());
        Assert.Equal(GalleryLanguage.System, settings.Language.Get());
        Assert.Equal(["Button"], settings.Favorites.Get());
        Assert.Equal(names[..GallerySettings.RecentCount], settings.Recent.Get());
    }

    /// <summary>
    /// A visit puts the control at the front of the recent list, once, at most 8, and a change is written through a file beside it
    /// that takes its place; the next read gives the same settings.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty folder of its own.
    ///
    /// Steps:
    /// - Visit the 11 controls in order, then the third again; add ButtonGroup to the favorites; set the theme to light and the
    ///   language to Japanese and save; read the settings again.
    ///
    /// Expected:
    /// - The recent list is the third, then the last 7 others, newest first; the folder holds settings.json alone; the new read
    ///   has the same four fields.
    /// </remarks>
    [UiFact]
    public void Visit_AndSave_KeepEightNewestFirstAndReadBack()
    {
        using var folder = new TemporaryFolder();
        GallerySettings settings = GallerySettings.Load(folder.Path);
        string[] names = [.. GalleryCatalog.Parts.Select(static p => p.Name)];

        foreach (string name in names)
        {
            settings.Visit(name);
        }

        settings.Visit(names[2]);
        settings.SetFavorite("ButtonGroup", true);
        settings.Theme.Set(GalleryTheme.Light);
        settings.Language.Set(GalleryLanguage.Japanese);
        settings.Save();
        GallerySettings again = GallerySettings.Load(folder.Path);

        string[] expected = [names[2], .. names.Reverse().Where(n => n != names[2]).Take(GallerySettings.RecentCount - 1)];
        Assert.Equal(expected, settings.Recent.Get());
        Assert.Equal([folder.Settings], Directory.GetFiles(folder.Path));
        Assert.Equal(expected, again.Recent.Get());
        Assert.Equal(["ButtonGroup"], again.Favorites.Get());
        Assert.Equal(GalleryTheme.Light, again.Theme.Get());
        Assert.Equal(GalleryLanguage.Japanese, again.Language.Get());
    }

    /// <summary>
    /// A write that fails is not reported, and the settings in memory stay as they were set.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A folder of the settings that is a file, which no file can be written in.
    ///
    /// Steps:
    /// - Add Button to the favorites, which writes.
    ///
    /// Expected:
    /// - Nothing throws; the favorites are Button.
    /// </remarks>
    [UiFact]
    public void Save_FolderCannotBeWritten_IsNotReported()
    {
        using var folder = new TemporaryFolder();
        string blocked = Path.Combine(folder.Path, "blocked");
        File.WriteAllText(blocked, "a file, not a folder");
        GallerySettings settings = GallerySettings.Load(blocked);

        settings.SetFavorite("Button", true);

        Assert.Equal(["Button"], settings.Favorites.Get());
    }
}
