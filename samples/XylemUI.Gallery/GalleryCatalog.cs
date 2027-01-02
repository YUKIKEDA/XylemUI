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
/// answer to question 11): this one has the button group of row B1, the selection group of row B2, the containers group of
/// row B3, the collections group of row B4, and the navigation group of row B5.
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
    /// <remarks>
    /// 決定 (<see href="https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8117741307"/>): the selection group is "Selection"
    /// (選択) with the icon of WinUI Gallery's "Basic input" group (CheckboxChecked), after the buttons; the range slider is a sample of
    /// Slider's page and TreeMultiSelect is on TreeSelect's; one page "SwatchPicker" holds both swatch pickers; and the samples of the
    /// six controls WinUI Gallery lacks (SwatchPicker, Dial, TreeSelect, Cascader, Transfer, FontPicker) stay as they are.
    /// 決定 (<see href="https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8118788073"/>): the containers group is "Containers"
    /// (入れ物) with the icon LayoutCellFour, after the selection group; it has eight pages, and the Switcher, a stack with a tab strip,
    /// is a sample of Stack's page; and the samples are the ones listed there, with the fields that change a property.
    /// 決定 (<see href="https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8287125832"/>): the collections group is "Collections"
    /// (一覧とデータ), after the containers group; it has nine pages, the list that reorders and the list with checks are samples of
    /// ListBox's page, one page "SettingsCard" holds the settings card and the settings expander, and the editable table comes with
    /// its own row; its icon is AppsList (決定, <see href="https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8298648649"/>).
    /// 決定 (<see href="https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8298672162"/>): the navigation group is "Navigation"
    /// (ナビゲーション), after the collections group; it has eight pages with the title bar's, and the samples listed there. 決定
    /// (<see href="https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8299466529"/>): each sample of the title bar is a
    /// button that opens a window of the Gallery's own. 決定 (<see href="https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8300136717"/>): the icon is Navigation, the glyph of
    /// WinUI Gallery's "Navigation" group.
    /// </remarks>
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
                    Sample(static s => s.SampleToggleButton, ToggleSamples.Toggle, "ToggleSamples.cs", nameof(ToggleSamples.Toggle)),
                    Sample(static s => s.SampleToggleIconButton, ToggleSamples.Pin, "ToggleSamples.cs", nameof(ToggleSamples.Pin))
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
        new(
            "group:containers",
            static s => s.GroupContainers,
            static () => new NavigationIcons(FluentIcons.LayoutCellFour20Regular, FluentIcons.LayoutCellFour20Filled),
            [
                Part(
                    "Tabs",
                    "Fluent.Tabs",
                    FluentFolder + "Fluent.Tabs.cs",
                    static s => s.TabsDescription,
                    Sample(static s => s.SampleTabsAddClose, TabSamples.AddAndClose, "TabSamples.cs", nameof(TabSamples.AddAndClose)),
                    Sample(static s => s.SampleTabsLooks, TabSamples.Looks, "TabSamples.cs", nameof(TabSamples.Looks))
                ),
                Part(
                    "Stack",
                    "Primitive.Stack",
                    "src/XylemUI.Primitives/Stack.cs",
                    static s => s.StackDescription,
                    Sample(static s => s.SampleStackSwitched, TabSamples.Switched, "TabSamples.cs", nameof(TabSamples.Switched))
                ),
                Part(
                    "Stepper",
                    "Fluent.Stepper",
                    FluentFolder + "Fluent.Stepper.cs",
                    static s => s.StepperDescription,
                    Sample(static s => s.SampleStepper, TabSamples.Steps, "TabSamples.cs", nameof(TabSamples.Steps))
                ),
                Part(
                    "Expander",
                    "Fluent.Expander",
                    FluentFolder + "Fluent.Expander.cs",
                    static s => s.ExpanderDescription,
                    Sample(
                        static s => s.SampleExpanderText,
                        ExpanderSamples.TextExpander,
                        "ExpanderSamples.cs",
                        nameof(ExpanderSamples.TextExpander)
                    ),
                    Sample(
                        static s => s.SampleExpanderControls,
                        ExpanderSamples.ControlsExpander,
                        "ExpanderSamples.cs",
                        nameof(ExpanderSamples.ControlsExpander)
                    )
                ),
                Part(
                    "Accordion",
                    "Fluent.Accordion",
                    FluentFolder + "Fluent.Accordion.cs",
                    static s => s.AccordionDescription,
                    Sample(static s => s.SampleAccordion, ExpanderSamples.Sections, "ExpanderSamples.cs", nameof(ExpanderSamples.Sections))
                ),
                Part(
                    "GroupBox",
                    "Fluent.GroupBox",
                    FluentFolder + "Fluent.GroupBox.cs",
                    static s => s.GroupBoxDescription,
                    Sample(static s => s.SampleGroupBox, ExpanderSamples.Notifications, "ExpanderSamples.cs", nameof(ExpanderSamples.Notifications))
                ),
                Part(
                    "SplitView",
                    "Fluent.SplitView",
                    FluentFolder + "Fluent.SplitView.cs",
                    static s => s.SplitViewDescription,
                    Sample(static s => s.SampleSplitTwo, SplitSamples.TwoPanes, "SplitSamples.cs", nameof(SplitSamples.TwoPanes)),
                    Sample(static s => s.SampleSplitThree, SplitSamples.ThreePanes, "SplitSamples.cs", nameof(SplitSamples.ThreePanes))
                ),
                Part(
                    "Viewbox",
                    "Elements.Viewbox",
                    "src/XylemUI.Core/Elements/Elements.cs",
                    static s => s.ViewboxDescription,
                    Sample(static s => s.SampleViewbox, SplitSamples.Scaled, "SplitSamples.cs", nameof(SplitSamples.Scaled))
                ),
            ]
        ),
        new(
            "group:collections",
            static s => s.GroupCollections,
            static () => new NavigationIcons(FluentIcons.AppsList20Regular, FluentIcons.AppsList20Filled),
            [
                Part(
                    "ListBox",
                    "Fluent.ListBox",
                    FluentFolder + "Fluent.ListBox.cs",
                    static s => s.ListBoxDescription,
                    Sample(static s => s.SampleListBasic, ListSamples.Basic, "ListSamples.cs", nameof(ListSamples.Basic)),
                    Sample(static s => s.SampleListSelecting, ListSamples.Selecting, "ListSamples.cs", nameof(ListSamples.Selecting)),
                    Sample(static s => s.SampleListGrouped, ListSamples.Grouped, "ListSamples.cs", nameof(ListSamples.Grouped)),
                    Sample(static s => s.SampleListReorder, ListSamples.Reorder, "ListSamples.cs", nameof(ListSamples.Reorder)),
                    Sample(static s => s.SampleListMany, ListSamples.Many, "ListSamples.cs", nameof(ListSamples.Many))
                ),
                Part(
                    "GridView",
                    "Fluent.GridView",
                    FluentFolder + "Fluent.ListBox.cs",
                    static s => s.GridViewDescription,
                    Sample(static s => s.SampleGridTiles, ListSamples.Tiles, "ListSamples.cs", nameof(ListSamples.Tiles)),
                    Sample(static s => s.SampleGridLayouts, ListSamples.Layouts, "ListSamples.cs", nameof(ListSamples.Layouts))
                ),
                Part(
                    "Tree",
                    "Fluent.Tree",
                    FluentFolder + "Fluent.Tree.cs",
                    static s => s.TreeDescription,
                    Sample(static s => s.SampleTreeFiles, TableSamples.Files, "TableSamples.cs", nameof(TableSamples.Files)),
                    Sample(static s => s.SampleTreeChecked, TableSamples.Checked, "TableSamples.cs", nameof(TableSamples.Checked))
                ),
                Part(
                    "Table",
                    "Fluent.Table",
                    FluentFolder + "Fluent.Table.cs",
                    static s => s.TableDescription,
                    Sample(static s => s.SampleTablePeople, TableSamples.People, "TableSamples.cs", nameof(TableSamples.People))
                ),
                Part(
                    "TreeTable",
                    "Fluent.TreeTable",
                    FluentFolder + "Fluent.Table.cs",
                    static s => s.TreeTableDescription,
                    Sample(static s => s.SampleTreeTableTeams, TableSamples.Teams, "TableSamples.cs", nameof(TableSamples.Teams))
                ),
                Part(
                    "FlipView",
                    "Fluent.FlipView",
                    FluentFolder + "Fluent.FlipView.cs",
                    static s => s.FlipViewDescription,
                    Sample(static s => s.SampleFlipAcross, DataSamples.Flip, "DataSamples.cs", nameof(DataSamples.Flip)),
                    Sample(static s => s.SampleFlipUp, DataSamples.FlipUp, "DataSamples.cs", nameof(DataSamples.FlipUp))
                ),
                Part(
                    "ColumnView",
                    "Fluent.ColumnView",
                    FluentFolder + "Fluent.ColumnView.cs",
                    static s => s.ColumnViewDescription,
                    Sample(static s => s.SampleColumnBrowse, TableSamples.Browse, "TableSamples.cs", nameof(TableSamples.Browse))
                ),
                Part(
                    "PropertyGrid",
                    "Fluent.PropertyGrid",
                    FluentFolder + "Fluent.PropertyGrid.cs",
                    static s => s.PropertyGridDescription,
                    Sample(static s => s.SamplePropertyShape, DataSamples.Shape, "DataSamples.cs", nameof(DataSamples.Shape))
                ),
                Part(
                    "SettingsCard",
                    "Fluent.SettingsCard",
                    FluentFolder + "Fluent.Settings.cs",
                    static s => s.SettingsCardDescription,
                    Sample(static s => s.SampleSettingsSwitch, DataSamples.Switched, "DataSamples.cs", nameof(DataSamples.Switched)),
                    Sample(static s => s.SampleSettingsSelect, DataSamples.Chosen, "DataSamples.cs", nameof(DataSamples.Chosen)),
                    Sample(static s => s.SampleSettingsExpander, DataSamples.Expanded, "DataSamples.cs", nameof(DataSamples.Expanded))
                ),
            ]
        ),
        new(
            "group:navigation",
            static s => s.GroupNavigation,
            static () => new NavigationIcons(FluentIcons.Navigation20Regular, FluentIcons.Navigation20Filled),
            [
                Part(
                    "NavigationView",
                    "Fluent.NavigationView",
                    FluentFolder + "Fluent.Navigation.cs",
                    static s => s.NavigationViewDescription,
                    Sample(static s => s.SampleNavLeft, NavigationSamples.Left, "NavigationSamples.cs", nameof(NavigationSamples.Left)),
                    Sample(static s => s.SampleNavTop, NavigationSamples.Top, "NavigationSamples.cs", nameof(NavigationSamples.Top)),
                    Sample(static s => s.SampleNavAdaptive, NavigationSamples.Adaptive, "NavigationSamples.cs", nameof(NavigationSamples.Adaptive)),
                    Sample(static s => s.SampleNavFooter, NavigationSamples.Footer, "NavigationSamples.cs", nameof(NavigationSamples.Footer)),
                    Sample(static s => s.SampleNavNested, NavigationSamples.Nested, "NavigationSamples.cs", nameof(NavigationSamples.Nested))
                ),
                Part(
                    "BreadcrumbBar",
                    "Fluent.BreadcrumbBar",
                    FluentFolder + "Fluent.Breadcrumb.cs",
                    static s => s.BreadcrumbBarDescription,
                    Sample(static s => s.SampleBreadcrumbPath, NavigationSamples.Path, "NavigationSamples.cs", nameof(NavigationSamples.Path)),
                    Sample(static s => s.SampleBreadcrumbNarrow, NavigationSamples.Narrow, "NavigationSamples.cs", nameof(NavigationSamples.Narrow))
                ),
                Part(
                    "TabStrip",
                    "Fluent.TabStrip",
                    FluentFolder + "Fluent.Tabs.cs",
                    static s => s.TabStripDescription,
                    Sample(static s => s.SampleTabStripPivot, NavigationSamples.Pivot, "NavigationSamples.cs", nameof(NavigationSamples.Pivot)),
                    Sample(
                        static s => s.SampleTabStripSelector,
                        NavigationSamples.Selector,
                        "NavigationSamples.cs",
                        nameof(NavigationSamples.Selector)
                    )
                ),
                Part(
                    "PipsPager",
                    "Fluent.PipsPager",
                    FluentFolder + "Fluent.PipsPager.cs",
                    static s => s.PipsPagerDescription,
                    Sample(static s => s.SamplePipsFlip, NavigationSamples.Flip, "NavigationSamples.cs", nameof(NavigationSamples.Flip)),
                    Sample(static s => s.SamplePipsOptions, NavigationSamples.Pips, "NavigationSamples.cs", nameof(NavigationSamples.Pips))
                ),
                Part(
                    "PagerControl",
                    "Fluent.PagerControl",
                    FluentFolder + "Fluent.PagerControl.cs",
                    static s => s.PagerControlDescription,
                    Sample(static s => s.SamplePagerBasic, NavigationSamples.Pager, "NavigationSamples.cs", nameof(NavigationSamples.Pager)),
                    Sample(static s => s.SamplePagerModes, NavigationSamples.PagerModes, "NavigationSamples.cs", nameof(NavigationSamples.PagerModes))
                ),
                Part(
                    "StatusBar",
                    "Fluent.StatusBar",
                    FluentFolder + "Fluent.StatusBar.cs",
                    static s => s.StatusBarDescription,
                    Sample(static s => s.SampleStatusBar, NavigationSamples.Status, "NavigationSamples.cs", nameof(NavigationSamples.Status))
                ),
                Part(
                    "TitleBar",
                    "Fluent.TitleBar",
                    FluentFolder + "Fluent.TitleBar.cs",
                    static s => s.TitleBarDescription,
                    Sample(static s => s.SampleTitleBarTitle, TitleBarSamples.Title, "TitleBarSamples.cs", nameof(TitleBarSamples.Title)),
                    Sample(static s => s.SampleTitleBarSearch, TitleBarSamples.Search, "TitleBarSamples.cs", nameof(TitleBarSamples.Search)),
                    Sample(static s => s.SampleTitleBarHeights, TitleBarSamples.Heights, "TitleBarSamples.cs", nameof(TitleBarSamples.Heights))
                ),
                Part(
                    "TabOverview",
                    "Fluent.TabOverview",
                    FluentFolder + "Fluent.TabOverview.cs",
                    static s => s.TabOverviewDescription,
                    Sample(static s => s.SampleTabOverview, NavigationSamples.Overview, "NavigationSamples.cs", nameof(NavigationSamples.Overview))
                ),
            ]
        ),
        new(
            "group:status",
            static s => s.GroupStatus,
            static () => new NavigationIcons(FluentIcons.Info20Regular, FluentIcons.Info20Filled),
            [
                Part(
                    "Tooltip",
                    "Fluent.Tooltip",
                    FluentFolder + "Fluent.Tooltip.cs",
                    static s => s.TooltipDescription,
                    Sample(static s => s.SampleTipSimple, StatusSamples.SimpleTip, "StatusSamples.cs", nameof(StatusSamples.SimpleTip)),
                    Sample(static s => s.SampleTipPlaced, StatusSamples.PlacedTip, "StatusSamples.cs", nameof(StatusSamples.PlacedTip)),
                    Sample(static s => s.SampleTipRich, StatusSamples.RichTip, "StatusSamples.cs", nameof(StatusSamples.RichTip))
                ),
                Part(
                    "ProgressBar",
                    "Fluent.ProgressBar",
                    FluentFolder + "Fluent.Progress.cs",
                    static s => s.ProgressBarDescription,
                    Sample(
                        static s => s.SampleBarIndeterminate,
                        StatusSamples.BarIndeterminate,
                        "StatusSamples.cs",
                        nameof(StatusSamples.BarIndeterminate)
                    ),
                    Sample(static s => s.SampleBarDeterminate, StatusSamples.BarDeterminate, "StatusSamples.cs", nameof(StatusSamples.BarDeterminate))
                ),
                Part(
                    "ProgressRing",
                    "Fluent.ProgressRing",
                    FluentFolder + "Fluent.Progress.cs",
                    static s => s.ProgressRingDescription,
                    Sample(
                        static s => s.SampleRingIndeterminate,
                        StatusSamples.RingIndeterminate,
                        "StatusSamples.cs",
                        nameof(StatusSamples.RingIndeterminate)
                    ),
                    Sample(
                        static s => s.SampleRingDeterminate,
                        StatusSamples.RingDeterminate,
                        "StatusSamples.cs",
                        nameof(StatusSamples.RingDeterminate)
                    )
                ),
                Part(
                    "Meter",
                    "Fluent.Meter",
                    FluentFolder + "Fluent.Progress.cs",
                    static s => s.MeterDescription,
                    Sample(static s => s.SampleMeterLevels, StatusSamples.Levels, "StatusSamples.cs", nameof(StatusSamples.Levels))
                ),
                Part(
                    "InfoBar",
                    "Fluent.InfoBar",
                    FluentFolder + "Fluent.InfoBar.cs",
                    static s => s.InfoBarDescription,
                    Sample(static s => s.SampleInfoBarSeverity, StatusSamples.Severity, "StatusSamples.cs", nameof(StatusSamples.Severity)),
                    Sample(static s => s.SampleInfoBarLengths, StatusSamples.Lengths, "StatusSamples.cs", nameof(StatusSamples.Lengths)),
                    Sample(static s => s.SampleInfoBarAction, StatusSamples.Acting, "StatusSamples.cs", nameof(StatusSamples.Acting))
                ),
                Part(
                    "Toast",
                    "Toasts.Use",
                    "src/XylemUI.Primitives/Toasts.cs",
                    static s => s.ToastDescription,
                    Sample(static s => s.SampleToastSeverity, StatusSamples.ToastSeverity, "StatusSamples.cs", nameof(StatusSamples.ToastSeverity)),
                    Sample(static s => s.SampleToastAction, StatusSamples.Undoable, "StatusSamples.cs", nameof(StatusSamples.Undoable))
                ),
                Part(
                    "TeachingTip",
                    "Fluent.TeachingTip",
                    FluentFolder + "Fluent.TeachingTip.cs",
                    static s => s.TeachingTipDescription,
                    Sample(static s => s.SampleTeachingTipTargeted, StatusSamples.TargetedTip, "StatusSamples.cs", nameof(StatusSamples.TargetedTip)),
                    Sample(static s => s.SampleTeachingTipFree, StatusSamples.FreeTip, "StatusSamples.cs", nameof(StatusSamples.FreeTip))
                ),
                Part(
                    "ProgressDialog",
                    "DialogHost.ProgressAsync",
                    "src/XylemUI.Primitives/DialogHost.Progress.cs",
                    static s => s.ProgressDialogDescription,
                    Sample(static s => s.SampleProgressDialog, StatusSamples.Copying, "StatusSamples.cs", nameof(StatusSamples.Copying))
                ),
                Part(
                    "InfoBadge",
                    "Fluent.InfoBadge",
                    FluentFolder + "Fluent.InfoBadge.cs",
                    static s => s.InfoBadgeDescription,
                    Sample(static s => s.SampleBadgeStyles, StatusSamples.BadgeStyles, "StatusSamples.cs", nameof(StatusSamples.BadgeStyles)),
                    Sample(static s => s.SampleBadgeCount, StatusSamples.BadgeCount, "StatusSamples.cs", nameof(StatusSamples.BadgeCount))
                ),
                Part(
                    "Skeleton",
                    "Fluent.Skeleton",
                    FluentFolder + "Fluent.Skeleton.cs",
                    static s => s.SkeletonDescription,
                    Sample(static s => s.SampleSkeletonCard, StatusSamples.Card, "StatusSamples.cs", nameof(StatusSamples.Card)),
                    Sample(static s => s.SampleSkeletonAnimations, StatusSamples.Animated, "StatusSamples.cs", nameof(StatusSamples.Animated))
                ),
                Part(
                    "EmptyState",
                    "Fluent.EmptyState",
                    FluentFolder + "Fluent.StatusPage.cs",
                    static s => s.EmptyStateDescription,
                    Sample(static s => s.SampleEmptyInbox, StatusSamples.Inbox, "StatusSamples.cs", nameof(StatusSamples.Inbox))
                ),
                Part(
                    "Result",
                    "Fluent.Result",
                    FluentFolder + "Fluent.StatusPage.cs",
                    static s => s.ResultDescription,
                    Sample(static s => s.SampleResultSeverity, StatusSamples.Outcome, "StatusSamples.cs", nameof(StatusSamples.Outcome))
                ),
                Part(
                    "Statistic",
                    "Fluent.Statistic",
                    FluentFolder + "Fluent.Statistic.cs",
                    static s => s.StatisticDescription,
                    Sample(static s => s.SampleStatistic, StatusSamples.Figures, "StatusSamples.cs", nameof(StatusSamples.Figures))
                ),
                Part(
                    "Timeline",
                    "Fluent.Timeline",
                    FluentFolder + "Fluent.Timeline.cs",
                    static s => s.TimelineDescription,
                    Sample(static s => s.SampleTimelineOrder, StatusSamples.Order, "StatusSamples.cs", nameof(StatusSamples.Order)),
                    Sample(static s => s.SampleTimelineOpposite, StatusSamples.Opposite, "StatusSamples.cs", nameof(StatusSamples.Opposite))
                ),
                Part(
                    "DescriptionList",
                    "Fluent.DescriptionList",
                    FluentFolder + "Fluent.DescriptionList.cs",
                    static s => s.DescriptionListDescription,
                    Sample(static s => s.SampleDescriptionList, StatusSamples.FileDetails, "StatusSamples.cs", nameof(StatusSamples.FileDetails)),
                    Sample(static s => s.SampleDescriptionStacked, StatusSamples.Stacked, "StatusSamples.cs", nameof(StatusSamples.Stacked))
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
