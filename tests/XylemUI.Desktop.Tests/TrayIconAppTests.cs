using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The app's tray icons (row D6, design §6.0.3, "トレイ"), through XylemApp.AddTrayIcon as an app's code calls it, and
// HeadlessApp.TrayIcons as the notification area would show them.
public sealed class TrayIconAppTests
{
    private static readonly ImageSource Picture = ImageSource.FromBytes(new byte[] { 1 });
    private static readonly ImageSource Other = ImageSource.FromBytes(new byte[] { 2 });
    private static readonly ImageSource Contrast = ImageSource.FromBytes(new byte[] { 3 });

    /// <summary>
    /// An icon added shows its picture and tooltip; SetIcon and SetToolTip change them; the picture for high contrast shows while
    /// the OS is in high contrast; Remove takes the icon away, a second Remove does nothing, and a change after it does nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Add an icon. Set another picture with one for high contrast, and another tooltip. Turn high contrast on. Remove the icon
    ///   twice; set a tooltip.
    ///
    /// Expected:
    /// - After the add: one icon with the picture and the tooltip; it is added.
    /// - After the changes: the other picture and tooltip; in high contrast, the picture for it.
    /// - After the removal: no icon; it is not added, and the tooltip it shows stays the one before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Icon_ShowsWhatTheAppGives_UntilItIsRemoved()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        TrayIcon icon = XylemApp.AddTrayIcon(new TrayIconOptions(Picture, "First"));
        HeadlessTrayIcon shown = Assert.Single(app.TrayIcons);
        (ImageSource, string, bool) added = (shown.Icon, shown.ToolTip, icon.IsAdded);

        icon.SetIcon(Other, Contrast);
        icon.SetToolTip("Second");
        (ImageSource, string) changed = (shown.Icon, shown.ToolTip);
        var one = new Color(0x10, 0x20, 0x30);
        app.SetSystemAppearance(new SystemAppearance(ColorScheme.Dark, true, null, new HighContrastColors(one, one, one, one, one, one, one, one)));
        ImageSource inContrast = shown.Icon;

        icon.Remove();
        icon.Remove();
        icon.SetToolTip("Third");

        Assert.Equal((Picture, "First", true), added);
        Assert.Equal((Other, "Second"), changed);
        Assert.Equal(Contrast, inContrast);
        Assert.Empty(app.TrayIcons);
        Assert.False(icon.IsAdded);
        Assert.Equal("Second", shown.ToolTip);
    }

    /// <summary>
    /// Choosing the icon calls Invoked, and its menu is made each time it opens: an entry of an action goes to the app's handler
    /// with no window open and through the window that was active last with one, a command calls its handler, and an entry that
    /// cannot be chosen does nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app with the quit mode Explicit, an app's handler of an action, and an icon with Invoked and a menu of an
    ///   action, a command, and a command with no handler.
    ///
    /// Steps:
    /// - Invoke the icon. Open the menu and choose each entry. Close the window; open the menu and choose the action again.
    ///
    /// Expected:
    /// - Invoked ran once; the menu was made twice.
    /// - The action and the command were chosen, the command with no handler was not; the app's handler took the action both
    ///   times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Choices_CallTheIconsHandlers_AndSendTheMenusActions()
    {
        var log = new List<string>();
        int menus = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box, new HeadlessOptions { QuitMode = QuitMode.Explicit });
        ScopeHandle scope = Scope.Create(() => XylemApp.OnAction((in ActionEvent<Ping> _) => log.Add("action")));
        _ = XylemApp.AddTrayIcon(
            new TrayIconOptions(Picture, "Tray")
            {
                Invoked = () => log.Add("invoked"),
                Menu = () =>
                {
                    menus++;
                    return
                    [
                        new AppMenuAction(new Ping()) { Title = () => "Ping" },
                        new AppMenuCommand(() => "Command") { OnSelect = () => log.Add("command") },
                        new AppMenuCommand(() => "None"),
                    ];
                },
            }
        );
        HeadlessTrayIcon icon = app.TrayIcons[0];

        icon.Invoke();
        IReadOnlyList<AppMenuItem> items = icon.OpenMenu()!;
        bool[] chosen = [icon.Choose(items[0]), icon.Choose(items[1]), icon.Choose(items[2])];
        app.Windows[0].Close();
        bool withoutWindow = icon.Choose(icon.OpenMenu()![0]);
        Scope.Dispose(scope);

        Assert.Equal(["invoked", "action", "command", "action"], log);
        Assert.Equal([true, true, false], chosen);
        Assert.True(withoutWindow);
        Assert.Equal(2, menus);
    }

    /// <summary>
    /// The app's end removes its icons, and an app that has ended adds none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app with two icons.
    ///
    /// Steps:
    /// - Quit the app; add an icon.
    ///
    /// Expected:
    /// - No icon is left and neither is added; the add throws InvalidOperationException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppEnd_RemovesTheIcons()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        TrayIcon first = XylemApp.AddTrayIcon(new TrayIconOptions(Picture, "First"));
        TrayIcon second = XylemApp.AddTrayIcon(new TrayIconOptions(Picture, "Second"));

        bool quit = XylemApp.Quit();

        Assert.True(quit);
        Assert.Empty(app.TrayIcons);
        Assert.False(first.IsAdded);
        Assert.False(second.IsAdded);
        Assert.Throws<InvalidOperationException>(() => XylemApp.AddTrayIcon(new TrayIconOptions(Picture, "Third")));
    }

    private sealed class Ping : IAction;
}
