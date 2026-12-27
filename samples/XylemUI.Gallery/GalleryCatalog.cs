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
/// answer to question 11): this one has the button group of row B1 and the selection group of row B2.
/// </summary>
internal static class GalleryCatalog
{
    // The file that declares the theme's buttons.
    private const string FluentButtons = "src/XylemUI.Theme.Fluent/Fluent.cs";

    // The folder of the theme's other files, each of which declares a control or two.
    private const string FluentFolder = "src/XylemUI.Theme.Fluent/";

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
                    FluentButtons,
                    static s => s.ButtonDescription,
                    Sample(static s => s.SampleSimpleButton, ButtonSamples.Simple, "ButtonSamples.cs", nameof(ButtonSamples.Simple)),
                    Sample(static s => s.SampleButtonAppearances, ButtonSamples.Appearances, "ButtonSamples.cs", nameof(ButtonSamples.Appearances)),
                    Sample(static s => s.SampleButtonWithIcon, ButtonSamples.WithIcon, "ButtonSamples.cs", nameof(ButtonSamples.WithIcon))
                ),
                Part(
                    "ToggleButton",
                    "Fluent.ToggleButton",
                    FluentButtons,
                    static s => s.ToggleButtonDescription,
                    Sample(static s => s.SampleToggleButton, ToggleSamples.Toggle, "ToggleSamples.cs", nameof(ToggleSamples.Toggle))
                ),
                Part(
                    "RepeatButton",
                    "Fluent.RepeatButton",
                    FluentButtons,
                    static s => s.RepeatButtonDescription,
                    Sample(static s => s.SampleRepeatButton, PressSamples.Repeat, "PressSamples.cs", nameof(PressSamples.Repeat))
                ),
                Part(
                    "SplitButton",
                    "Fluent.SplitButton",
                    FluentButtons,
                    static s => s.SplitButtonDescription,
                    Sample(static s => s.SampleSplitButton, MenuButtonSamples.Split, "MenuButtonSamples.cs", nameof(MenuButtonSamples.Split))
                ),
                Part(
                    "ToggleSplitButton",
                    "Fluent.ToggleSplitButton",
                    FluentButtons,
                    static s => s.ToggleSplitButtonDescription,
                    Sample(static s => s.SampleToggleSplitButton, ToggleSamples.ToggleSplit, "ToggleSamples.cs", nameof(ToggleSamples.ToggleSplit))
                ),
                Part(
                    "DropDownButton",
                    "Fluent.DropDownButton",
                    FluentButtons,
                    static s => s.DropDownButtonDescription,
                    Sample(static s => s.SampleDropDownButton, MenuButtonSamples.DropDown, "MenuButtonSamples.cs", nameof(MenuButtonSamples.DropDown))
                ),
                Part(
                    "HyperlinkButton",
                    "Fluent.HyperlinkButton",
                    FluentButtons,
                    static s => s.HyperlinkButtonDescription,
                    Sample(static s => s.SampleHyperlinkButton, PressSamples.Hyperlink, "PressSamples.cs", nameof(PressSamples.Hyperlink))
                ),
                Part(
                    "SegmentedButton",
                    "Fluent.SegmentedButton",
                    FluentButtons,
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
                    FluentButtons,
                    static s => s.ButtonGroupDescription,
                    Sample(static s => s.SampleButtonGroup, PressSamples.Group, "PressSamples.cs", nameof(PressSamples.Group))
                ),
                Part(
                    "CompoundButton",
                    "Fluent.CompoundButton",
                    FluentButtons,
                    static s => s.CompoundButtonDescription,
                    Sample(static s => s.SampleCompoundButton, PressSamples.Compound, "PressSamples.cs", nameof(PressSamples.Compound))
                ),
                Part(
                    "HoldButton",
                    "Fluent.HoldButton",
                    FluentButtons,
                    static s => s.HoldButtonDescription,
                    Sample(static s => s.SampleHoldButton, PressSamples.Hold, "PressSamples.cs", nameof(PressSamples.Hold))
                ),
            ]
        ),

        // 作り手の選択 (Issue #1795): the second group is row B2's, since all its controls are in main and people meet inputs and
        // choices first; §13.3 and #1795 set no order of the groups.
        // 提案（オーナーの確認待ち）: the group's English name "Selection" and WG's icon of its "Basic input" group
        // (CheckboxChecked); the range slider as a sample of Slider's page and TreeMultiSelect on TreeSelect's, since the code names
        // each with its sibling; one page "SwatchPicker" for both swatch pickers; and the samples of the six controls WG lacks
        // (SwatchPicker, Dial, TreeSelect, Cascader, Transfer, FontPicker).
        new(
            "group:selection",
            static s => s.GroupSelection,
            static () => new NavigationIcons(FluentIcons.CheckboxChecked20Regular, FluentIcons.CheckboxChecked20Filled),
            [
                Part(
                    "Checkbox",
                    "Fluent.Checkbox",
                    FluentFolder + "Fluent.Checkbox.cs",
                    static s => s.CheckboxDescription,
                    Sample(static s => s.SampleTwoStateCheckbox, ChoiceSamples.TwoState, "ChoiceSamples.cs", nameof(ChoiceSamples.TwoState)),
                    Sample(static s => s.SampleThreeStateCheckbox, ChoiceSamples.ThreeState, "ChoiceSamples.cs", nameof(ChoiceSamples.ThreeState))
                ),
                Part(
                    "Radio",
                    "Fluent.Radio",
                    FluentFolder + "Fluent.Checkbox.cs",
                    static s => s.RadioDescription,
                    Sample(static s => s.SampleRadioGroup, ChoiceSamples.RadioGroup, "ChoiceSamples.cs", nameof(ChoiceSamples.RadioGroup)),
                    Sample(
                        static s => s.SampleRadiosInARow,
                        ChoiceSamples.HorizontalRadios,
                        "ChoiceSamples.cs",
                        nameof(ChoiceSamples.HorizontalRadios)
                    )
                ),
                Part(
                    "Slider",
                    "Fluent.Slider",
                    FluentFolder + "Fluent.Slider.cs",
                    static s => s.SliderDescription,
                    Sample(static s => s.SampleSimpleSlider, SliderSamples.Simple, "SliderSamples.cs", nameof(SliderSamples.Simple)),
                    Sample(
                        static s => s.SampleSliderRangeAndStep,
                        SliderSamples.RangeAndStep,
                        "SliderSamples.cs",
                        nameof(SliderSamples.RangeAndStep)
                    ),
                    Sample(static s => s.SampleSliderTickMarks, SliderSamples.TickMarks, "SliderSamples.cs", nameof(SliderSamples.TickMarks)),
                    Sample(static s => s.SampleVerticalSlider, SliderSamples.Vertical, "SliderSamples.cs", nameof(SliderSamples.Vertical)),
                    Sample(static s => s.SampleRangeSlider, SliderSamples.Range, "SliderSamples.cs", nameof(SliderSamples.Range))
                ),
                Part(
                    "Select",
                    "Fluent.Select",
                    FluentFolder + "Fluent.Select.cs",
                    static s => s.SelectDescription,
                    Sample(static s => s.SampleSelectItems, PickerSamples.Colors, "PickerSamples.cs", nameof(PickerSamples.Colors)),
                    Sample(static s => s.SampleSelectPlaceholder, PickerSamples.Fonts, "PickerSamples.cs", nameof(PickerSamples.Fonts))
                ),
                Part(
                    "Switch",
                    "Fluent.Switch",
                    FluentFolder + "Fluent.Switch.cs",
                    static s => s.SwitchDescription,
                    Sample(static s => s.SampleSimpleSwitch, ChoiceSamples.Switch, "ChoiceSamples.cs", nameof(ChoiceSamples.Switch)),
                    Sample(static s => s.SampleSwitchWork, ChoiceSamples.SwitchWithWork, "ChoiceSamples.cs", nameof(ChoiceSamples.SwitchWithWork))
                ),
                Part(
                    "Rating",
                    "Fluent.Rating",
                    FluentFolder + "Fluent.Rating.cs",
                    static s => s.RatingDescription,
                    Sample(static s => s.SampleRatingClear, PickerSamples.Rating, "PickerSamples.cs", nameof(PickerSamples.Rating)),
                    Sample(
                        static s => s.SampleRatingPlaceholder,
                        PickerSamples.RatingPlaceholder,
                        "PickerSamples.cs",
                        nameof(PickerSamples.RatingPlaceholder)
                    )
                ),
                Part(
                    "ColorPicker",
                    "Fluent.ColorPicker",
                    FluentFolder + "Fluent.ColorPicker.cs",
                    static s => s.ColorPickerDescription,
                    Sample(static s => s.SampleSimpleColorPicker, ColorSamples.Picker, "ColorSamples.cs", nameof(ColorSamples.Picker)),
                    Sample(
                        static s => s.SampleColorPickerAlpha,
                        ColorSamples.PickerWithAlpha,
                        "ColorSamples.cs",
                        nameof(ColorSamples.PickerWithAlpha)
                    )
                ),
                Part(
                    "SwatchPicker",
                    "Fluent.SwatchPicker",
                    FluentFolder + "Fluent.SwatchPicker.cs",
                    static s => s.SwatchPickerDescription,
                    Sample(static s => s.SampleColorSwatches, ColorSamples.Swatches, "ColorSamples.cs", nameof(ColorSamples.Swatches)),
                    Sample(static s => s.SampleOtherSwatches, ColorSamples.SizeSwatches, "ColorSamples.cs", nameof(ColorSamples.SizeSwatches))
                ),
                Part(
                    "Dial",
                    "Fluent.Dial",
                    FluentFolder + "Fluent.Slider.cs",
                    static s => s.DialDescription,
                    Sample(static s => s.SampleDial, SliderSamples.Dial, "SliderSamples.cs", nameof(SliderSamples.Dial))
                ),
                Part(
                    "TreeSelect",
                    "Fluent.TreeSelect",
                    FluentFolder + "Fluent.TreeSelect.cs",
                    static s => s.TreeSelectDescription,
                    Sample(
                        static s => s.SampleTreeSelectOne,
                        TreeChoiceSamples.OneFolder,
                        "TreeChoiceSamples.cs",
                        nameof(TreeChoiceSamples.OneFolder)
                    ),
                    Sample(
                        static s => s.SampleTreeSelectMany,
                        TreeChoiceSamples.ManyFolders,
                        "TreeChoiceSamples.cs",
                        nameof(TreeChoiceSamples.ManyFolders)
                    )
                ),
                Part(
                    "Cascader",
                    "Fluent.Cascader",
                    FluentFolder + "Fluent.Cascader.cs",
                    static s => s.CascaderDescription,
                    Sample(static s => s.SampleCascader, TreeChoiceSamples.Cascader, "TreeChoiceSamples.cs", nameof(TreeChoiceSamples.Cascader))
                ),
                Part(
                    "Transfer",
                    "Fluent.Transfer",
                    FluentFolder + "Fluent.Transfer.cs",
                    static s => s.TransferDescription,
                    Sample(static s => s.SampleTransfer, TreeChoiceSamples.Transfer, "TreeChoiceSamples.cs", nameof(TreeChoiceSamples.Transfer))
                ),
                Part(
                    "FontPicker",
                    "Fluent.FontPicker",
                    FluentFolder + "Fluent.FontPicker.cs",
                    static s => s.FontPickerDescription,
                    Sample(static s => s.SampleFontPicker, PickerSamples.FontPicker, "PickerSamples.cs", nameof(PickerSamples.FontPicker))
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

    private static GalleryPart Part(
        string name,
        string api,
        string controlPath,
        Func<GalleryStrings, string> description,
        params GallerySample[] samples
    ) => new(name, api, description, controlPath, samples);

    private static GallerySample Sample(Func<GalleryStrings, string> title, Func<Element> make, string file, string method) =>
        new(title, make, file, method);
}
