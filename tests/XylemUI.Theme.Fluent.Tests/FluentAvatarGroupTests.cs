using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

// The avatar group of row B11's fourth implementation PR in the Fluent theme (design §13.1, "重ねたアバター", "「+N」の一覧"), with its
// goldens. The expected values are those of Fluent v9 at microsoft/fluentui 1f59fc2: react-avatar's AvatarGroup, AvatarGroupItem, and
// AvatarGroupPopover (their .types.ts, use*.ts(x), and use*Styles.styles.ts) and utils/partitionAvatarGroupItems.ts with its tests,
// read through the theme's tokens.
public sealed class FluentAvatarGroupTests
{
    private static readonly string[] Names =
    [
        "Kat Larrson",
        "Ada Lovelace",
        "Grace Hopper",
        "Mona Kane",
        "Alan Turing",
        "Edsger Dijkstra",
        "Barbara Liskov",
    ];

    // Windows' black high-contrast theme, for the golden images.
    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    /// <summary>
    /// The people a group shows and the ones it lists are Fluent's <c>partitionAvatarGroupItems</c>: the cases of its tests, the
    /// default <c>maxInlineItems</c> of 5, and a group that shows only its button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number of people, a layout, and the most shown.
    ///
    /// Steps:
    /// - Partition them.
    ///
    /// Expected:
    /// - The first shown, how many are shown, and how many are listed from the first, as Fluent's tests expect.
    /// </remarks>
    /// <param name="count">The number of people.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="maxInline">The most shown.</param>
    /// <param name="start">The first person shown.</param>
    /// <param name="shown">How many are shown.</param>
    /// <param name="hidden">How many are listed.</param>
    [Theory]
    [InlineData(10, AvatarGroupLayout.Spread, 5, 6, 4, 6)]
    [InlineData(10, AvatarGroupLayout.Stack, 5, 6, 4, 6)]
    [InlineData(10, AvatarGroupLayout.Pie, 5, 0, 3, 10)]
    [InlineData(3, AvatarGroupLayout.Spread, 5, 0, 3, 0)]
    [InlineData(5, AvatarGroupLayout.Spread, 5, 0, 5, 0)]
    [InlineData(6, AvatarGroupLayout.Spread, 5, 2, 4, 2)]
    [InlineData(2, AvatarGroupLayout.Pie, 5, 0, 2, 2)]
    [InlineData(10, AvatarGroupLayout.Pie, 10, 0, 3, 10)]
    [InlineData(10, AvatarGroupLayout.Spread, 8, 3, 7, 3)]
    [InlineData(0, AvatarGroupLayout.Pie, 5, 0, 0, 0)]
    [InlineData(3, AvatarGroupLayout.Stack, 1, 3, 0, 3)]
    public void Partition_FluentsCases_AreFluents(int count, AvatarGroupLayout layout, int maxInline, int start, int shown, int hidden) =>
        Assert.Equal((start, shown, hidden), Fluent.PartitionAvatarGroup(count, layout, maxInline));

    /// <summary>
    /// A spread group of seven people shows the last four, colorful unless a color is given, 16 apart at the size 32, and a "+3"
    /// button after them: a circle of 32 with a border of 1 colorNeutralStroke1 on colorNeutralBackground1, its text body1Strong. The
    /// group is a Group to assistive technology, of the four avatars and the button, named "View 3 more people".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a spread group of the seven names, the fifth of the color Neutral.
    ///
    /// Steps:
    /// - Pump; read the row's parts and their boxes, the second and the third avatar's face's background, the button's look and
    ///   text, and the accessibility nodes.
    ///
    /// Expected:
    /// - Five parts at x 0, 48, 96, 144, 192, each 32 x 32; the fifth person's face colorNeutralBackground6, the sixth's the
    ///   colorful color of "Edsger Dijkstra"; the button's corners 16, border 1 of colorNeutralStroke1, background
    ///   colorNeutralBackground1, text "+3" at 14 and 600; the root a Group of 5 children, the button a Button named
    ///   "View 3 more people".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spread_SevenPeople_ShowsTheLastFourAndPlusThree()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentColors c = light.Colors;
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(group = Fluent.AvatarGroup(People(7, neutral: 4))), Options(Light));
        _ = app.PumpAndSettle();

        NodeHandle[] parts = Children(app, group.Node);
        Assert.Equal(5, parts.Length);
        Assert.Equal(
            [(0f, 0f, 32f, 32f), (48f, 0f, 32f, 32f), (96f, 0f, 32f, 32f), (144f, 0f, 32f, 32f), (192f, 0f, 32f, 32f)],
            parts.Select(part => Box(app, part))
        );
        Assert.Equal((Paint?)c.ColorNeutralBackground6, VisualOf(app, Face(app, parts[1])).Background);
        (Color colorful, _, _) = Fluent.AvatarColors(c, Fluent.ColorOf(new AvatarOptions { Name = Names[5], Color = AvatarColor.Colorful }));
        Assert.Equal((Paint?)colorful, VisualOf(app, Face(app, parts[2])).Background);

        NodeVisual button = VisualOf(app, parts[4]);
        Assert.Equal(
            (new CornerRadii(16), (Paint?)c.ColorNeutralStroke1, (Paint?)c.ColorNeutralBackground1, c.ColorNeutralForeground1),
            (button.Radii, button.BorderPaint, button.Background, button.Foreground!.Value)
        );
        Assert.Equal(1f, app.Tree.Nodes.GetRef(parts[4]).Layout.Border.Left);
        NodeHandle text = First(app, parts[4]);
        Assert.Equal("+3", app.Tree.Nodes.GetRef(text).Text!.Text.ToString());
        TextStyle style = app.Tree.TextStyleOf(text);
        Assert.Equal((14f, light.Typography.Body1Strong.Weight), (style.Size, style.Font.Weight));

        AccessibilityNodeInfo root = app.AccessibilityOf(group);
        Assert.Equal((SemanticsRole.Group, 5), (root.Role, root.ChildCount));
        AccessibilityNodeInfo more = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Button)));
        Assert.Equal((SemanticsRole.Button, "View 3 more people", false), (more.Role, more.Name, more.IsExpanded));
        Assert.Equal(4, app.FindByRole(SemanticsRole.Image).Count);
    }

    /// <summary>
    /// The room between the parts of a spread group and their overlap in a stack follow Fluent's steps of the size, and a stack's
    /// parts have a ring of colorNeutralBackground2, as wide as Fluent's step of the size, out from their circle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a spread group and a stack group of two people at the size.
    ///
    /// Steps:
    /// - Pump; read the second part's x in each group and the stack's parts' shadows.
    ///
    /// Expected:
    /// - The spread's second part at the size and the spread's room, the stack's at the size less its overlap; each stack part's
    ///   shadow colorNeutralBackground2, at no offset and no blur, spread by the ring's width; no shadow in the spread.
    /// </remarks>
    /// <param name="size">The group's size.</param>
    /// <param name="spread">The room of the spread (useAvatarGroupItemStyles.styles.ts lines 77 to 83 and 254 to 263).</param>
    /// <param name="overlap">The overlap of the stack (lines 58 to 72 and 245 to 253).</param>
    /// <param name="ring">The ring's width (lines 236 to 243).</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(16, 8, 2, 2)]
    [InlineData(20, 10, 2, 2)]
    [InlineData(24, 10, 4, 2)]
    [InlineData(28, 10, 4, 2)]
    [InlineData(32, 16, 4, 2)]
    [InlineData(48, 16, 8, 2)]
    [InlineData(56, 16, 8, 3)]
    [InlineData(64, 20, 8, 3)]
    [InlineData(72, 20, 8, 4)]
    [InlineData(96, 20, 16, 4)]
    public async Task SpreadAndStack_EachSize_TakeFluentsRoomOverlapAndRing(int size, float spread, float overlap, float ring)
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element apart = default;
        Element stacked = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    apart = Fluent.AvatarGroup(People(2), new AvatarGroupOptions { Size = size }),
                    stacked = Fluent.AvatarGroup(People(2), new AvatarGroupOptions { Size = size, Layout = AvatarGroupLayout.Stack })
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] spreadParts = Children(app, apart.Node);
        NodeHandle[] stackParts = Children(app, stacked.Node);
        Assert.Equal(size + spread, app.Tree.GetRect(spreadParts[1]).X);
        Assert.Equal(size - overlap, app.Tree.GetRect(stackParts[1]).X);
        Assert.Null(VisualOf(app, spreadParts[0]).Shadow);
        var expected = new BoxShadow(c.ColorNeutralBackground2, Vector2.Zero, 0, ring);
        Assert.Equal([expected, expected], stackParts.Select(part => VisualOf(app, part).Shadow!.Value));
    }

    /// <summary>
    /// A change of theme repaints the group: the stack's rings, the colorful faces, and the "+N" button take the new theme's colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a stack group of seven people under a theme signal of the light theme.
    ///
    /// Steps:
    /// - Pump; set the theme to the dark one; pump; read the first part's shadow, the second part's face, and the button's look.
    ///
    /// Expected:
    /// - The ring of the dark colorNeutralBackground2; the face of the dark colorful color of "Alan Turing"; the button's border
    ///   colorNeutralStroke1, background colorNeutralBackground1, and text colorNeutralForeground1 of the dark theme.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Stack_ThemeChange_TakesTheNewColors()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        FluentTheme dark = FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null);
        FluentColors c = dark.Colors;
        Signal<FluentTheme> theme = Signal.Create(light);
        Element group = default;
        AvatarGroupOptions stack = new() { Layout = AvatarGroupLayout.Stack };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(FluentTheme.Current.Provide(theme, () => group = Fluent.AvatarGroup(People(7), stack))),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        theme.Set(dark);
        _ = app.PumpAndSettle();

        NodeHandle[] parts = Children(app, group.Node);
        Assert.Equal(c.ColorNeutralBackground2, VisualOf(app, parts[0]).Shadow!.Value.Color);
        (Color colorful, _, _) = Fluent.AvatarColors(c, Fluent.ColorOf(new AvatarOptions { Name = Names[4], Color = AvatarColor.Colorful }));
        Assert.Equal((Paint?)colorful, VisualOf(app, Face(app, parts[1])).Background);
        NodeVisual button = VisualOf(app, parts[4]);
        Assert.Equal(
            ((Paint?)c.ColorNeutralStroke1, (Paint?)c.ColorNeutralBackground1, c.ColorNeutralForeground1),
            (button.BorderPaint, button.Background, button.Foreground!.Value)
        );
    }

    /// <summary>
    /// The "+N" button counts up to 99 and reads "99+" above; below the size 24 it shows the ellipsis icon at Fluent's size instead;
    /// its border and text follow Fluent's steps of the size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of spread groups with MaxInline 1: 101 people at 32; 2 at 24, 20, 16, 40, 56, 72, and 120.
    ///
    /// Steps:
    /// - Pump; read each button's content and border width.
    ///
    /// Expected:
    /// - "99+"; at 24 "+2" in caption2Strong (10); at 20 and 16 the glyph MoreHorizontal16Regular drawn at 16 and 12; borders 1 below
    ///   36, 2 below 56, 3 below 72, and 4 above; text 14 at 40, 16 at 56, 20 at 72, 24 at 120.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_CountIconBorderAndText_FollowTheSize()
    {
        int[] sizes = [24, 20, 16, 40, 56, 72, 120];
        var groups = new Element[sizes.Length];
        Element many = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                many = Fluent.AvatarGroup(People(101), new AvatarGroupOptions { MaxInline = 1 });
                for (int i = 0; i < sizes.Length; i++)
                {
                    groups[i] = Fluent.AvatarGroup(People(2), new AvatarGroupOptions { Size = sizes[i], MaxInline = 1 });
                }

                return Column([many, .. groups]);
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal("99+", TextOf(app, First(app, First(app, many.Node))));
        var seen = new List<(string Text, float Size, float Border)>();
        foreach (Element group in groups)
        {
            NodeHandle button = First(app, group.Node);
            NodeHandle content = First(app, button);
            seen.Add((TextOf(app, content), app.Tree.TextStyleOf(content).Size, app.Tree.Nodes.GetRef(button).Layout.Border.Left));
        }

        string ellipsis = char.ConvertFromUtf32(FluentIcons.MoreHorizontal16Regular.CodePoint);
        Assert.Equal(
            [("+2", 10f, 1f), (ellipsis, 16f, 1f), (ellipsis, 12f, 1f), ("+2", 14f, 2f), ("+2", 16f, 3f), ("+2", 20f, 4f), ("+2", 24f, 4f)],
            seen
        );
    }

    /// <summary>
    /// A pie of three cuts the first person into the left half and the next two into the right quarters at half the size, the
    /// slices apart by the line's width; it is a circle on colorTransparentStroke, the faces square, and the button, transparent
    /// and empty, covers it and lists all three. A pie of two takes a half each, and one fills the circle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of pies of 32 of three, two, and one people.
    ///
    /// Steps:
    /// - Pump; read the slices' boxes, the faces' boxes in them and their transforms, the pie's look, the first face's corners, the
    ///   button's box, look, and name.
    ///
    /// Expected:
    /// - Three: (0, 0, 15, 32) with the face at (-8, 0); (17, 0, 15, 15) and (17, 17, 15, 15) with the faces at (-9, -8) and
    ///   (-9, -9) scaled by 0.5. Two: (0, 0, 15, 32) and (17, 0, 15, 32), the faces at (-8, 0) and (-9, 0). One: (0, 0, 32, 32).
    ///   The pie clipped, corners 16, colorTransparentStroke; the face's corners 0; the button (0, 0, 32, 32), transparent, named
    ///   "View 3 more people".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Pie_Slices_AreFluents()
    {
        FluentColors c = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null).Colors;
        Element three = default;
        Element two = default;
        Element one = default;
        AvatarGroupOptions pie = new() { Layout = AvatarGroupLayout.Pie };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    three = Fluent.AvatarGroup(People(3), pie),
                    two = Fluent.AvatarGroup(People(2), pie),
                    one = Fluent.AvatarGroup(People(1), pie)
                ),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        NodeHandle[] slices = Children(app, three.Node);
        Assert.Equal(4, slices.Length);
        Assert.Equal([(0f, 0f, 15f, 32f), (17f, 0f, 15f, 15f), (17f, 17f, 15f, 15f)], slices[..3].Select(slice => Box(app, slice)));
        Assert.Equal([(-8f, 0f), (-9f, -8f), (-9f, -9f)], slices[..3].Select(slice => Place(app, First(app, slice))));
        Matrix3x2?[] transforms = [.. slices[..3].Select(slice => app.Tree.Nodes.GetRef(First(app, slice)).Visual?.Transform)];
        Assert.Equal([null, Matrix3x2.CreateScale(0.5f), Matrix3x2.CreateScale(0.5f)], transforms);
        NodeVisual look = VisualOf(app, three.Node);
        Assert.Equal((new CornerRadii(16), (Paint?)c.ColorTransparentStroke), (look.Radii, look.Background));
        Assert.Equal(Overflow.Clip, app.Tree.Nodes.GetRef(three.Node).Layout.Style.OverflowX);
        NodeHandle face = First(app, First(app, First(app, slices[0])));
        Assert.Equal(new CornerRadii(0), VisualOf(app, face).Radii);
        Assert.Equal((0f, 0f, 32f, 32f), Box(app, slices[3]));
        Assert.Equal((Paint?)c.ColorTransparentBackground, VisualOf(app, slices[3]).Background);
        Assert.True(First(app, slices[3]).IsNone);
        Assert.Equal("View 3 more people", app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Button, "View 3 more people"))).Name);

        NodeHandle[] halves = Children(app, two.Node);
        Assert.Equal([(0f, 0f, 15f, 32f), (17f, 0f, 15f, 32f)], halves[..2].Select(slice => Box(app, slice)));
        Assert.Equal([(-8f, 0f), (-9f, 0f)], halves[..2].Select(slice => Place(app, First(app, slice))));
        Assert.Equal((0f, 0f, 32f, 32f), Box(app, Children(app, one.Node)[0]));
    }

    /// <summary>
    /// The button opens the list of the people the group does not show, first to last: each an avatar of 24 and the name 8 after it,
    /// 4 around both, the name left out for assistive technology; the list is 220 wide inside its padding of 8 and border of 1, on
    /// colorNeutralBackground1 with the key shadow of shadow16, its box casting the ambient one; it is a List in a dialog named
    /// "Overflow", and the button is expanded while it is open. The list opens above the button, centered on it (Fluent's Popover
    /// places its surface above and centered, react-popover's usePopover.ts lines 267 and 268, and AvatarGroupPopover gives no
    /// positioning of its own, useAvatarGroupPopover.tsx lines 109 to 120).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a spread group of the seven names, 200 below the window's top.
    ///
    /// Steps:
    /// - Pump; click the button; settle; read the list, its rows, the first row's parts, the dialog, and the button, and the centers
    ///   of the list and the button.
    ///
    /// Expected:
    /// - A List of three ListItems named by their avatars, "Kat Larrson", "Ada Lovelace", and "Grace Hopper"; the list 238 wide, its first row at (9, 9) inside the padding 8 and the border 1 of
    ///   colorTransparentStroke, corners 4, the key shadow, its parent the ambient shadow; the first row's avatar 24 x 24 at (4, 4),
    ///   named "Kat Larrson", its name "Kat Larrson" at x 36, left out; each row's focus shown by the "+N" button's ring,
    ///   colorStrokeFocus2 of strokeWidthThick inside it (Issue #1462's question 2); the dialog named "Overflow"; the button expanded; the
    ///   list's center on the button's x, its bottom at the button's top, within a pixel of the rounding.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_Opened_ListsTheOthersInFluentsSurface()
    {
        FluentTheme light = FluentTheme.Create(ThemeVariant.Light, Density.Standard, null);
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Elements.Box().Height(200), group = Fluent.AvatarGroup(People(7))),
            Options(Light)
        );
        _ = app.PumpAndSettle();
        Element button = Assert.Single(app.FindByRole(SemanticsRole.Button));
        app.Pointer.Click(button);
        _ = app.PumpAndSettle();

        Element list = Assert.Single(app.FindByRole(SemanticsRole.List));
        Assert.Equal(
            ["Kat Larrson", "Ada Lovelace", "Grace Hopper"],
            app.FindByRole(SemanticsRole.ListItem).Select(item => app.AccessibilityOf(item).Name)
        );
        NodeVisual look = Visual(app, list);
        Assert.Equal(238f, app.Tree.GetRect(list.Node).Width);
        Assert.Equal((9f, 9f), (app.Tree.GetRect(First(app, list.Node)).X, app.Tree.GetRect(First(app, list.Node)).Y));
        Assert.Equal((Paint?)light.Colors.ColorTransparentStroke, look.BorderPaint);
        Assert.Equal((new CornerRadii(4), light.Shadows.Shadow16.Key), (look.Radii, look.Shadow!.Value));
        Assert.Equal(light.Shadows.Shadow16.Ambient, VisualOf(app, app.Tree.Nodes.GetRef(list.Node).Parent).Shadow!.Value);

        NodeHandle row = First(app, list.Node);
        NodeHandle[] parts = Children(app, row);
        Assert.Equal((4f, 4f, 24f, 24f), Box(app, parts[0]));
        Assert.Equal("Kat Larrson", TextOf(app, parts[1]));
        Assert.Equal(36f, app.Tree.GetRect(parts[1]).X);
        var ring = new PaintStyle { InnerRing = new InnerRing(light.Colors.ColorStrokeFocus2, light.Sizes.StrokeWidths.StrokeWidthThick) };
        Assert.All(app.FindByRole(SemanticsRole.ListItem), item => Assert.Equal(ring, VisualOf(app, item.Node).States!.Focus!.FocusVisible));
        Assert.Contains(app.FindByRole(SemanticsRole.Image), image => app.AccessibilityOf(image).Name == "Kat Larrson");
        Assert.Equal("Overflow", app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog))).Name);
        Assert.True(app.AccessibilityOf(button).IsExpanded);
        _ = Assert.Single(app.FindByRole(SemanticsRole.Image, "Kat Larrson"));

        (int listX, int listY) = app.CenterOf(list);
        (int buttonX, int buttonY) = app.CenterOf(button);
        Assert.Equal(buttonX, listX);
        Assert.InRange(listY + (app.Tree.GetRect(list.Node).Height / 2) - (buttonY - 16), -1f, 1f);
    }

    /// <summary>
    /// An overflow list's button with no name of its own is named by its text content, as a button is (design §13.1, "「+N」の一覧";
    /// here and not in the primitives' tests, which shape no text, as HarfBuzz is built on Windows alone).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of Primitive.OverflowList on a box holding the text "+2", with no options, closed.
    ///
    /// Steps:
    /// - Pump; read the box.
    ///
    /// Expected:
    /// - A Button named "+2", collapsed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_TextContent_NamesTheButton()
    {
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(button = Elements.Box(Elements.Text("+2")).OverflowList(Signal.Create(false), static () => Column(Elements.Box().Height(20)))),
            Options(Light)
        );
        _ = app.PumpAndSettle();

        AccessibilityNodeInfo info = app.AccessibilityOf(button);
        Assert.Equal((SemanticsRole.Button, "+2", false), (info.Role, info.Name, info.IsExpanded));
    }

    /// <summary>
    /// The button's tooltip shows its name (useAvatarGroupPopover.tsx lines 142 to 147, the tooltip whose text labels the button).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of a spread group of the seven names.
    ///
    /// Steps:
    /// - Pump; move the pointer over the button; pump a second, past the tooltip's delay; read the tooltip.
    ///
    /// Expected:
    /// - One tooltip, named "View 3 more people".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_Tooltip_ShowsTheName()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Fluent.AvatarGroup(People(7))), Options(Light));
        _ = app.PumpAndSettle();
        Element button = Assert.Single(app.FindByRole(SemanticsRole.Button));
        Rect box = app.Tree.GetRect(button.Node);
        app.Pointer.Move((int)box.X + 10, 10);
        app.Pointer.Move((int)box.X + 16, 16);
        app.Pump(TimeSpan.FromSeconds(1));

        Assert.Equal("View 3 more people", app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.ToolTip))).Name);
    }

    /// <summary>
    /// The settings are checked: a size that is not one of Fluent's, a layout out of its enum, a MaxInline below 1, a null person, a
    /// person's size or square shape, a person's wrong color, and a null list throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light.
    ///
    /// Steps:
    /// - Make a group with each wrong setting.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException three times, ArgumentException three times, ArgumentOutOfRangeException, then
    ///   ArgumentNullException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Settings_Wrong_Throw()
    {
        var thrown = new List<Type>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                void Try(Action make)
                {
                    try
                    {
                        make();
                    }
                    catch (Exception e)
                    {
                        thrown.Add(e.GetType());
                    }
                }

                Try(() => Fluent.AvatarGroup(People(2), new AvatarGroupOptions { Size = 30 }));
                Try(() => Fluent.AvatarGroup(People(2), new AvatarGroupOptions { Layout = (AvatarGroupLayout)3 }));
                Try(() => Fluent.AvatarGroup(People(2), new AvatarGroupOptions { MaxInline = 0 }));
                Try(() => Fluent.AvatarGroup([null!]));
                Try(() => Fluent.AvatarGroup([new AvatarOptions { Name = "Ada", Size = 32 }]));
                Try(() => Fluent.AvatarGroup([new AvatarOptions { Name = "Ada", Shape = AvatarShape.Square }]));
                Try(() => Fluent.AvatarGroup([new AvatarOptions { Name = "Ada", Color = (AvatarColor)33 }]));
                Try(() => Fluent.AvatarGroup(null!));
                return Column();
            },
            Options(Light)
        );
        _ = app.PumpAndSettle();

        Assert.Equal(
            [
                .. Enumerable.Repeat(typeof(ArgumentOutOfRangeException), 3),
                .. Enumerable.Repeat(typeof(ArgumentException), 3),
                typeof(ArgumentOutOfRangeException),
                typeof(ArgumentNullException),
            ],
            thrown
        );
    }

    /// <summary>
    /// What the layouts cost in the frame's display list: a stack draws one shadow more than a spread for each part, its ring, and
    /// nothing else more; a pie draws its slices' cuts as clipped states, and its circle and its button as shapes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three wrapped apps, light, recording the commands of each frame: a spread group, a stack group, and a pie of three people of
    ///   32 with no image.
    ///
    /// Steps:
    /// - Pump; count each kind of command in the last frame.
    ///
    /// Expected:
    /// - The stack's commands are the spread's with 3 shadows more; the pie draws the spread's shapes with 2 more, the circle on
    ///   colorTransparentStroke and the button's colorTransparentBackground, and the spread's states with one for each slice, one
    ///   for the circle, and one for each of the two faces scaled to half.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Layouts_DrawCommands_RingsAndCuts()
    {
        Dictionary<CommandTag, int> spread = await CountAsync(AvatarGroupLayout.Spread);
        Dictionary<CommandTag, int> stack = await CountAsync(AvatarGroupLayout.Stack);
        Dictionary<CommandTag, int> pie = await CountAsync(AvatarGroupLayout.Pie);

        var expected = new Dictionary<CommandTag, int>(spread);
        expected[CommandTag.Shadow] = expected.GetValueOrDefault(CommandTag.Shadow) + 3;
        Assert.Equal(expected, stack);
        Assert.Equal(
            (spread.GetValueOrDefault(CommandTag.Shape) + 2, spread.GetValueOrDefault(CommandTag.PushState) + 6),
            (pie.GetValueOrDefault(CommandTag.Shape), pie.GetValueOrDefault(CommandTag.PushState))
        );
    }

    /// <summary>
    /// The avatar groups match their goldens in light, dark, and high contrast (WARP).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 480 x 240 with WARP: spread groups of 32 of three people and of seven (with "+3"), a stack of 32 of seven
    ///   and a stack of 20 of seven (the icon), a stack of 48 with a presence, and pies of 32 and 56 of three, two, and one people.
    ///   The OS's appearance is light, dark, or Windows' black high-contrast theme.
    ///
    /// Steps:
    /// - Pump; compare the frame with the variant's golden.
    ///
    /// Expected:
    /// - The frame matches fluent-avatar-group-light.png, fluent-avatar-group-dark.png, or fluent-avatar-group-high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-avatar-group-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-avatar-group-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-avatar-group-high-contrast.png")]
    public async Task AvatarGroup_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance os = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                AvatarOptions[] present = [.. People(3).Select(p => p with { Presence = Signal.Create(PresenceStatus.Available) })];
                AvatarGroupOptions Pie(int size) => new() { Layout = AvatarGroupLayout.Pie, Size = size };
                return Column(
                        Row(Fluent.AvatarGroup(People(3)), Fluent.AvatarGroup(People(7))).Gap(24).AlignItems(AlignItems.Center),
                        Row(
                                Fluent.AvatarGroup(People(7), new AvatarGroupOptions { Layout = AvatarGroupLayout.Stack }),
                                Fluent.AvatarGroup(People(7), new AvatarGroupOptions { Layout = AvatarGroupLayout.Stack, Size = 20 }),
                                Fluent.AvatarGroup(present, new AvatarGroupOptions { Layout = AvatarGroupLayout.Stack, Size = 48 })
                            )
                            .Gap(24)
                            .AlignItems(AlignItems.Center),
                        Row(
                                Fluent.AvatarGroup(People(3), Pie(32)),
                                Fluent.AvatarGroup(People(2), Pie(32)),
                                Fluent.AvatarGroup(People(1), Pie(32)),
                                Fluent.AvatarGroup(People(3), Pie(56)),
                                Fluent.AvatarGroup(People(2), Pie(56))
                            )
                            .Gap(24)
                            .AlignItems(AlignItems.Center)
                    )
                    .Padding(16)
                    .Gap(24)
                    .AlignItems(AlignItems.FlexStart);
            },
            Options(os) with
            {
                Width = 480,
                Height = 240,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    // The first people of the names, with no settings but the name; the one at the index given is Neutral.
    private static AvatarOptions[] People(int count, int neutral = -1)
    {
        var people = new AvatarOptions[count];
        for (int i = 0; i < count; i++)
        {
            people[i] = new AvatarOptions { Name = Names[i % Names.Length], Color = i == neutral ? AvatarColor.Neutral : null };
        }

        return people;
    }

    // The counts of each kind of command in the last frame of an app of a group of three people of 32 in the layout.
    private static async Task<Dictionary<CommandTag, int>> CountAsync(AvatarGroupLayout layout)
    {
        var renderer = new CountingRenderer();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Fluent.AvatarGroup(People(3), new AvatarGroupOptions { Layout = layout })),
            Options(Light) with
            {
                Renderer = () => renderer,
            }
        );
        _ = app.PumpAndSettle();
        return renderer.Counts;
    }

    // A part's face: the avatar in the part's box, then the face in the avatar.
    private static NodeHandle Face(HeadlessApp app, NodeHandle part) => First(app, First(app, part));

    private static string TextOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Text!.Text.ToString();

    private static (float X, float Y, float Width, float Height) Box(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        return (rect.X, rect.Y, rect.Width, rect.Height);
    }

    private static (float X, float Y) Place(HeadlessApp app, NodeHandle node)
    {
        Rect rect = app.Tree.GetRect(node);
        return (rect.X, rect.Y);
    }

    private static NodeHandle First(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).FirstChild;

    private static NodeHandle[] Children(HeadlessApp app, NodeHandle node)
    {
        var children = new List<NodeHandle>();
        for (NodeHandle child = First(app, node); !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            children.Add(child);
        }

        return [.. children];
    }

    private static NodeVisual VisualOf(HeadlessApp app, NodeHandle node) => app.Tree.Nodes.GetRef(node).Visual!;

    // A renderer that draws nothing and counts the kinds of command of each frame's display lists.
    private sealed class CountingRenderer : HeadlessRenderer
    {
        private readonly CountingTarget _target = new();

        public Dictionary<CommandTag, int> Counts => _target.Counts;

        internal override IRenderTarget Target => _target;

        internal override IGlyphRasterizer CreateRasterizer() => new EmptyGlyphs();

        internal override void Resize(int width, int height) { }

        internal override Color[] Capture(out int width, out int height)
        {
            (width, height) = (0, 0);
            return [];
        }
    }

    private sealed class CountingTarget : IRenderTarget
    {
        public Dictionary<CommandTag, int> Counts { get; private set; } = [];

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            var counts = new Dictionary<CommandTag, int>();
            foreach (DisplayList list in lists)
            {
                foreach (CommandTag tag in list.Commands)
                {
                    counts[tag] = counts.GetValueOrDefault(tag) + 1;
                }
            }

            Counts = counts;
        }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class EmptyGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
    }
}
