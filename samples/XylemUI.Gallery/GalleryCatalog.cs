using Gallery.Samples;
using XylemUI;
using XylemUI.Theme.Fluent;

namespace Gallery;

/// <summary>
/// A sample of a control's page: its title, the method that makes it, and where its code is (design §13.3, "部品のページ").
/// </summary>
/// <param name="Title">The title in the Gallery's language.</param>
/// <param name="Make">Makes the sample.</param>
/// <param name="File">The name of the file under <c>Samples/</c> that holds the method.</param>
/// <param name="Method">The name of the method, whose body the card shows as the sample's code.</param>
internal sealed record GallerySample(Func<GalleryStrings, string> Title, Func<Element> Make, string File, string Method);

/// <summary>
/// A control of the Gallery: its name, which is its name in the code (design §13.3; Issue #1795, the answer to question 4), its line
/// of description, and its samples.
/// </summary>
/// <param name="Name">The name, such as <c>Button</c>, also the key the settings keep for favorites and recent pages.</param>
/// <param name="Api">The method that makes the control, as the code writes it.</param>
/// <param name="Description">The line of description in the Gallery's language.</param>
/// <param name="ControlPath">The path, from the repository's root, of the file that declares <paramref name="Api"/>: a table the
/// tests compare with the repository's files, so that a moved file fails a test rather than the link.</param>
/// <param name="Samples">The samples, in the page's order.</param>
internal sealed record GalleryPart(
    string Name,
    string Api,
    Func<GalleryStrings, string> Description,
    string ControlPath,
    IReadOnlyList<GallerySample> Samples
)
{
    /// <summary>
    /// Gets the path, from the repository's root, of the file of the page's samples, which the page header links to (Issue #1795,
    /// the answer to question 5): the place the build wrote, so that the link follows the folder.
    /// </summary>
    public string SourcePath => GalleryPaths.Folder + "/Samples/" + Samples[0].File;

    /// <summary>
    /// Gets the address of that file on GitHub's main branch.
    /// </summary>
    public Uri SourceUri => OnGitHub(SourcePath);

    /// <summary>
    /// Gets the address of the control's own file on GitHub's main branch (Issue #1795, the answer to question 5 on PR #1921).
    /// </summary>
    public Uri ControlUri => OnGitHub(ControlPath);

    private static Uri OnGitHub(string path) => new("https://github.com/YUKIKEDA/XylemUI/blob/main/" + path);
}

/// <summary>
/// A group of controls, one row B1 to B12 of the roadmap (design §13.1, "出す部品の範囲").
/// </summary>
/// <param name="Key">The key of the group's navigation item.</param>
/// <param name="Name">The name in the Gallery's language.</param>
/// <param name="Icons">Gives the icons of its navigation item, regular and filled. It is a function, called when a page is made, so
/// that the catalog is plain data any thread may read: reading a glyph registers its font, on the UI thread only.</param>
/// <param name="Parts">The controls, in the order of the design's table.</param>
internal sealed record GalleryGroup(string Key, Func<GalleryStrings, string> Name, Func<NavigationIcons> Icons, IReadOnlyList<GalleryPart> Parts);

/// <summary>
/// The groups and the controls the Gallery shows. A group comes with the pull request that writes its pages (Issue #1795, the
/// answer to question 11): this one has the button group of row B1.
/// </summary>
internal static class GalleryCatalog
{
    // The file that declares the theme's buttons.
    private const string FluentButtons = "src/XylemUI.Theme.Fluent/Fluent.cs";

    /// <summary>
    /// Gets the groups, in the order of the design's table.
    /// </summary>
    public static IReadOnlyList<GalleryGroup> Groups { get; } =
    [
        new(
            "group:buttons",
            static s => s.GroupButtons,
            static () => new NavigationIcons(FluentIcons.CursorClick20Regular, FluentIcons.CursorClick20Filled),
            [
                Part(
                    "Button",
                    "Fluent.Button",
                    static s => s.ButtonDescription,
                    Sample(static s => s.SampleSimpleButton, ButtonSamples.Simple, "ButtonSamples.cs", nameof(ButtonSamples.Simple)),
                    Sample(static s => s.SampleButtonAppearances, ButtonSamples.Appearances, "ButtonSamples.cs", nameof(ButtonSamples.Appearances)),
                    Sample(static s => s.SampleButtonWithIcon, ButtonSamples.WithIcon, "ButtonSamples.cs", nameof(ButtonSamples.WithIcon))
                ),
                Part(
                    "ToggleButton",
                    "Fluent.ToggleButton",
                    static s => s.ToggleButtonDescription,
                    Sample(static s => s.SampleToggleButton, ToggleSamples.Toggle, "ToggleSamples.cs", nameof(ToggleSamples.Toggle))
                ),
                Part(
                    "RepeatButton",
                    "Fluent.RepeatButton",
                    static s => s.RepeatButtonDescription,
                    Sample(static s => s.SampleRepeatButton, PressSamples.Repeat, "PressSamples.cs", nameof(PressSamples.Repeat))
                ),
                Part(
                    "SplitButton",
                    "Fluent.SplitButton",
                    static s => s.SplitButtonDescription,
                    Sample(static s => s.SampleSplitButton, MenuButtonSamples.Split, "MenuButtonSamples.cs", nameof(MenuButtonSamples.Split))
                ),
                Part(
                    "ToggleSplitButton",
                    "Fluent.ToggleSplitButton",
                    static s => s.ToggleSplitButtonDescription,
                    Sample(static s => s.SampleToggleSplitButton, ToggleSamples.ToggleSplit, "ToggleSamples.cs", nameof(ToggleSamples.ToggleSplit))
                ),
                Part(
                    "DropDownButton",
                    "Fluent.DropDownButton",
                    static s => s.DropDownButtonDescription,
                    Sample(static s => s.SampleDropDownButton, MenuButtonSamples.DropDown, "MenuButtonSamples.cs", nameof(MenuButtonSamples.DropDown))
                ),
                Part(
                    "HyperlinkButton",
                    "Fluent.HyperlinkButton",
                    static s => s.HyperlinkButtonDescription,
                    Sample(static s => s.SampleHyperlinkButton, PressSamples.Hyperlink, "PressSamples.cs", nameof(PressSamples.Hyperlink))
                ),
                Part(
                    "SegmentedButton",
                    "Fluent.SegmentedButton",
                    static s => s.SegmentedButtonDescription,
                    Sample(static s => s.SampleSingleSegment, ToggleSamples.SingleSegment, "ToggleSamples.cs", nameof(ToggleSamples.SingleSegment)),
                    Sample(
                        static s => s.SampleMultipleSegments,
                        ToggleSamples.MultipleSegments,
                        "ToggleSamples.cs",
                        nameof(ToggleSamples.MultipleSegments)
                    )
                ),
                Part(
                    "ButtonGroup",
                    "Fluent.ButtonGroup",
                    static s => s.ButtonGroupDescription,
                    Sample(static s => s.SampleButtonGroup, PressSamples.Group, "PressSamples.cs", nameof(PressSamples.Group))
                ),
                Part(
                    "CompoundButton",
                    "Fluent.CompoundButton",
                    static s => s.CompoundButtonDescription,
                    Sample(static s => s.SampleCompoundButton, PressSamples.Compound, "PressSamples.cs", nameof(PressSamples.Compound))
                ),
                Part(
                    "HoldButton",
                    "Fluent.HoldButton",
                    static s => s.HoldButtonDescription,
                    Sample(static s => s.SampleHoldButton, PressSamples.Hold, "PressSamples.cs", nameof(PressSamples.Hold))
                ),
            ]
        ),
    ];

    /// <summary>
    /// Gets every control, group by group.
    /// </summary>
    public static IReadOnlyList<GalleryPart> Parts { get; } = [.. Groups.SelectMany(static g => g.Parts)];

    /// <summary>
    /// Returns the control of a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The control; <see langword="null"/> when the Gallery has none of that name.</returns>
    public static GalleryPart? Find(string name)
    {
        foreach (GalleryPart part in Parts)
        {
            if (part.Name == name)
            {
                return part;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the group a control is in.
    /// </summary>
    /// <param name="part">The control.</param>
    /// <returns>The group.</returns>
    public static GalleryGroup GroupOf(GalleryPart part) => Groups.First(g => g.Parts.Contains(part));

    private static GalleryPart Part(string name, string api, Func<GalleryStrings, string> description, params GallerySample[] samples) =>
        new(name, api, description, FluentButtons, samples);

    private static GallerySample Sample(Func<GalleryStrings, string> title, Func<Element> make, string file, string method) =>
        new(title, make, file, method);
}
