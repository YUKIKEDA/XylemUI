using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery.Samples;

/// <summary>
/// The samples of the title bar's page (design §13.3, "ナビゲーションの組（行 B5）のページ"): a title bar moves its own window and its
/// buttons act on it, so each sample is a button that opens a small window of the Gallery's own with that bar, which closes with the
/// Gallery (the owner's decisions, Issue #1795, issuecomment-8299466529 for the button and issuecomment-8302830219 for the page and
/// the windows as shown; WinUI Gallery's TitleBar page opens a window for its drag regions,
/// WinUIGallery/Samples/TitleBar/TitleBarPage.xaml lines 104 to 121 at WinUI-Gallery 4b8855ba).
/// </summary>
internal static class TitleBarSamples
{
    private static readonly TitleBarHeight[] HeightList = [TitleBarHeight.Compact, TitleBarHeight.Expanded];

    /// <summary>
    /// Makes a button that opens a window whose title bar shows the app's icon and its title.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Title()
    {
        return Opener(static () => Bar(TitleContent(), TitleBarHeight.Compact));
    }

    /// <summary>
    /// Makes a button that opens a window whose title bar holds a search field in its middle, in the taller bar.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Search()
    {
        return Opener(static () =>
            Bar(
                Row(
                        TitleContent(),
                        Row(Fluent.SearchField(Signal.Create(string.Empty)).FlexGrow(1).MaxWidth(360))
                            .FlexGrow(1)
                            .JustifyContent(JustifyContent.Center)
                    )
                    .AlignItems(AlignItems.Center)
                    .Gap(16)
                    .MinWidth(0)
                    .FlexGrow(1),
                TitleBarHeight.Expanded
            )
        );
    }

    /// <summary>
    /// Makes a select of the bar's height, 32 or 48, and a button that opens a window whose title bar has it; the open window's bar
    /// follows the select.
    /// </summary>
    /// <returns>The sample.</returns>
    public static Element Heights()
    {
        var height = Signal.Create(TitleBarHeight.Compact);
        IReadOnlySignal<bool> expanded = Computed.Create(() => height.Get() == TitleBarHeight.Expanded);
        return Column(
                Fluent.Select(height, HeightList, static h => Text(h.ToString())),
                Opener(() =>
                    Column(
                        Show(
                            expanded,
                            static () => Fluent.TitleBar(TitleContent(), new TitleBarStyle { Height = TitleBarHeight.Expanded }),
                            static () => Fluent.TitleBar(TitleContent(), new TitleBarStyle { Height = TitleBarHeight.Compact })
                        ),
                        Line()
                    )
                )
            )
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    // A line that says why, a button that opens, and the window it opens: owned by the Gallery's window, with the tree's own title bar.
    private static Element Opener(Func<Element> window)
    {
        var open = Signal.Create(false);
        return Column(
                Text("A title bar acts on a real window: the button opens one with this bar."),
                Fluent.Button(Text("Show window"), () => open.Set(true), ButtonAppearance.Primary),
                Window(open, window, new OwnedWindowOptions("Title bar sample", 480, 240) { TitleBar = TitleBarKind.Custom })
            )
            .Gap(12)
            .AlignItems(AlignItems.FlexStart);
    }

    // The window's content: the bar over a line of text.
    private static Element Bar(Element content, TitleBarHeight height) =>
        Column(Fluent.TitleBar(content, new TitleBarStyle { Height = height }), Line());

    // The line under the bar.
    private static Element Line() => Text("The window's content. Drag the title bar to move the window.").Padding(16);

    // The app's icon and its title.
    private static Element TitleContent() =>
        Row(Primitive.Icon(FluentIcons.Apps20Regular), Text("Title bar sample")).AlignItems(AlignItems.Center).Gap(12).Padding(12, 0);
}
