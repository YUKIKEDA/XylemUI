using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// An app's name on a Fluent part whose role, states, or other information the theme gives (Issue #2527): the theme's information is
// the part's own, below the app's, as a primitive's is.
public sealed class FluentPartNameTests
{
    private const string AppName = "Named by the app";

    /// <summary>
    /// Gets each Fluent part whose information the theme sets, with what it keeps under the app's name: its role, whether it is busy,
    /// its orientation, and its description.
    /// </summary>
    public static TheoryData<string> Parts { get; } =
    [
        "Skeleton",
        "Avatar",
        "PresenceBadge",
        "AvatarGroup",
        "DescriptionList",
        "DescriptionItem",
        "Divider",
        "Keys",
        "EmptyState",
        "Result",
        "Timeline",
        "TimelineItem",
        "IconButton",
        "ToggleIconButton",
        "CompoundButton",
    ];

    /// <summary>
    /// A Fluent part that the app names with <c>Accessible</c> keeps the role, the states, the orientation, and the description the theme
    /// gives it, and takes the app's name (design §4.4.1, "テーマの部品の情報"; Issue #2527).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, with reduced motion, of a column holding the part, named "Named by the app" with <c>Accessible</c>; one frame settled.
    ///
    /// Steps:
    /// - Read the part's node of the accessibility tree.
    ///
    /// Expected:
    /// - The role the theme gives it; Busy for the skeleton; Vertical for the vertical divider; the secondary text as the compound
    ///   button's description; and the app's name.
    /// </remarks>
    /// <param name="part">The part.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [MemberData(nameof(Parts))]
    public async Task Part_NamedByTheApp_KeepsWhatTheThemeGives(string part)
    {
        Element made = default;
        Signal<bool> isChecked = Signal.Create(false);

        // The skeleton moves while it shows; under reduced motion it holds still, so that the settle ends.
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                (Element shown, made) = Make(part, isChecked);
                _ = made.Accessible(new AccessibilityInfo { Name = AppName });
                return Column(shown).Width(400);
            },
            Options(Light) with
            {
                ReduceMotion = true,
            }
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo read = app.AccessibilityOf(made);
        (SemanticsRole Role, bool Busy, SemanticsOrientation Orientation, string? Description) expected = part switch
        {
            "Skeleton" => (SemanticsRole.ProgressBar, true, SemanticsOrientation.None, null),
            "Avatar" or "PresenceBadge" => (SemanticsRole.Image, false, SemanticsOrientation.None, null),
            "AvatarGroup" or "EmptyState" or "Result" => (SemanticsRole.Group, false, SemanticsOrientation.None, null),
            "DescriptionList" or "Timeline" => (SemanticsRole.List, false, SemanticsOrientation.None, null),
            "DescriptionItem" or "TimelineItem" => (SemanticsRole.ListItem, false, SemanticsOrientation.None, null),
            "Divider" => (SemanticsRole.Separator, false, SemanticsOrientation.Vertical, null),
            "Keys" => (SemanticsRole.Text, false, SemanticsOrientation.None, null),
            "ToggleIconButton" => (SemanticsRole.Button, false, SemanticsOrientation.None, null),
            "CompoundButton" => (SemanticsRole.Button, false, SemanticsOrientation.None, "Second line"),
            _ => (SemanticsRole.Button, false, SemanticsOrientation.None, null),
        };

        Assert.Equal(
            (expected.Role, expected.Busy, expected.Orientation, expected.Description, AppName),
            (read.Role, (read.States & SemanticsStates.Busy) != 0, read.Orientation, read.Description, read.Name)
        );
    }

    /// <summary>
    /// An icon button that the app describes with <c>Accessible</c> keeps the label the theme names it by, and a toggle icon button
    /// keeps it also after it turns, when its primitive sets its own information again (Issue #2527).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an icon button and a toggle icon button labeled "Add", both described "Described by the app" with
    ///   <c>Accessible</c>; one frame settled.
    ///
    /// Steps:
    /// - Read both buttons' nodes; check the toggle button and settle; read its node again.
    ///
    /// Expected:
    /// - Both are named "Add" and described by the app; after the turn the toggle button is named "Add", described by the app, and
    ///   checkable and checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IconButtons_DescribedByTheApp_KeepTheirLabel_AlsoAfterATurn()
    {
        const string Described = "Described by the app";
        Element plain = default;
        Element toggle = default;
        Signal<bool> isChecked = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                var info = new AccessibilityInfo { Description = Described };
                plain = Fluent.IconButton(FluentIcons.Add20Regular, "Add", () => { }).Accessible(info);
                toggle = Fluent.ToggleIconButton(FluentIcons.Add20Regular, "Add", isChecked).Accessible(info);
                return Column(plain, toggle);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();
        (string?, string?) Read(Element element) => (app.AccessibilityOf(element).Name, app.AccessibilityOf(element).Description);
        (string?, string?) before = Read(plain);
        (string?, string?) toggleBefore = Read(toggle);

        isChecked.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal(
            (("Add", Described), ("Add", Described), ("Add", Described), SemanticsStates.Checkable | SemanticsStates.Checked),
            (before, toggleBefore, Read(toggle), app.AccessibilityOf(toggle).States & (SemanticsStates.Checkable | SemanticsStates.Checked))
        );
    }

    // The part to show, and the part to name: an item shows in its list.
    private static (Element Shown, Element Named) Make(string part, Signal<bool> isChecked)
    {
        Element item;
        switch (part)
        {
            case "DescriptionItem":
                item = Fluent.DescriptionItem("Size", "12 KB");
                return (Fluent.DescriptionList(item), item);
            case "TimelineItem":
                item = Fluent.TimelineItem(new TimelineItemOptions("Ordered"));
                return (Fluent.Timeline(item), item);
            default:
                Element made = part switch
                {
                    "Skeleton" => Fluent.Skeleton(Fluent.SkeletonItem()),
                    "Avatar" => Fluent.Avatar(new AvatarOptions { Name = "Ada Lovelace" }),
                    "PresenceBadge" => Fluent.PresenceBadge(Signal.Create(PresenceStatus.Available)),
                    "AvatarGroup" => Fluent.AvatarGroup([new AvatarOptions { Name = "Ada Lovelace" }, new AvatarOptions { Name = "Grace Hopper" }]),
                    "DescriptionList" => Fluent.DescriptionList(Fluent.DescriptionItem("Size", "12 KB")),
                    "Divider" => Fluent.Divider(vertical: true).Height(40),
                    "Keys" => Fluent.Keys(new Keystroke(Key.S, KeyModifiers.Control)),
                    "EmptyState" => Fluent.EmptyState(new EmptyStateOptions("No messages")),
                    "Result" => Fluent.Result(new ResultOptions("Order placed")),
                    "Timeline" => Fluent.Timeline(Fluent.TimelineItem(new TimelineItemOptions("Ordered"))),
                    "IconButton" => Fluent.IconButton(FluentIcons.Add20Regular, "Add", () => { }),
                    "ToggleIconButton" => Fluent.ToggleIconButton(FluentIcons.Add20Regular, "Add", isChecked),
                    "CompoundButton" => Fluent.CompoundButton(Elements.Text("First line"), "Second line", () => { }),
                    _ => throw new ArgumentOutOfRangeException(nameof(part), part, null),
                };
                return (made, made);
        }
    }
}
