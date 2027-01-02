using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Theme.Fluent.Tests;

/// <summary>
/// The shortcut input in the Fluent theme (design §13.1, "ショートカットの入力"): the box and the button of the search field, and the key
/// boxes of <see cref="Fluent.Keys(Keystroke)"/>.
/// </summary>
public sealed class FluentShortcutInputTests
{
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
    /// The box is as high as the text field of its size, and does not change its height as it records; it shows a box for each key
    /// recorded and for each modifier held. While it records, a board right below the box says how to end it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app, light, of an empty small, medium, and large shortcut input, each 400 wide.
    ///
    /// Steps:
    /// - Read each height. Focus the medium one and press Enter; press Control+K; hold Control and Shift; read the texts it shows, its
    ///   height, and the open popups: their texts, and how far below the box and from its left they are. Release both and press Esc
    ///   three times; read them.
    ///
    /// Expected:
    /// - 24, 32, and 40. "Ctrl", "K", "Ctrl", and "Shift", 32 high, and one popup of the recording's words, 4 below the box, at its left;
    ///   then "Ctrl" and "K", 32 high, and no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShortcutInput_ShowsTheKeysAndTheModifiersHeld_InTheTextFieldsBox()
    {
        var fields = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    fields[0] = Fluent.ShortcutInput(Steps(string.Empty), size: InputSize.Small).Width(400),
                    fields[1] = Fluent.ShortcutInput(Steps(string.Empty)).Width(400),
                    fields[2] = Fluent.ShortcutInput(Steps(string.Empty), size: InputSize.Large).Width(400)
                ),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        float[] heights = [.. fields.Select(f => app.Tree.GetRect(f.Node).Height)];

        _ = app.Focus(app.FindByRole(SemanticsRole.Edit)[1]);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.Keyboard.Press(Key.K, KeyModifiers.Control);
        _ = app.Keyboard.Down(Key.LeftShift, KeyModifiers.Control | KeyModifiers.Shift);
        _ = app.PumpAndSettle();
        (string[], float) recording = (Texts(app, fields[1].Node), app.Tree.GetRect(fields[1].Node).Height);
        NodeHandle hint = Assert.Single(app.Tree.MainWindow.Popups.Opened).Frame;
        string[] words = Texts(app, hint);
        (Rect box, Rect board) = (app.Frames.WindowBox(fields[1].Node), app.Frames.WindowBox(hint));
        _ = app.Keyboard.Up(Key.LeftShift);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();
        (string[], float) ended = (Texts(app, fields[1].Node), app.Tree.GetRect(fields[1].Node).Height);

        Assert.Equal([24f, 32f, 40f], heights);
        Assert.Equal(["Ctrl", "K", "Ctrl", "Shift"], recording.Item1);
        Assert.Equal(["Recording. Press Esc three times to stop."], words);
        Assert.Equal((box.X, box.Y + 32 + 4), (board.X, board.Y));
        Assert.Empty(app.Tree.MainWindow.Popups.Opened);
        Assert.Equal(["Ctrl", "K"], ended.Item1);
        Assert.Equal((32f, 32f), (recording.Item2, ended.Item2));
    }

    /// <summary>
    /// Shortcut inputs that are empty, hold keys, and record match their golden in the light, dark, and high-contrast themes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app of 460 by 208 in the locale "en" drawn by WARP, in the variant's appearance, of an empty shortcut input, one
    ///   holding Ctrl+K Ctrl+S, and one with the focus.
    ///
    /// Steps:
    /// - Focus the third by the keyboard; press Enter and Control+Shift+P, and hold Control; settle; compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches fluent-shortcut-input-light.png, -dark.png, or -high-contrast.png.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "fluent-shortcut-input-light.png")]
    [InlineData(ThemeVariant.Dark, "fluent-shortcut-input-dark.png")]
    [InlineData(ThemeVariant.HighContrast, "fluent-shortcut-input-high-contrast.png")]
    public async Task ShortcutInput_EachVariant_MatchesItsGolden(ThemeVariant variant, string golden)
    {
        SystemAppearance appearance = variant switch
        {
            ThemeVariant.Light => Light,
            ThemeVariant.Dark => Dark,
            _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Fluent.ShortcutInput(Steps(string.Empty)),
                        Fluent.ShortcutInput(Steps("ctrl-k ctrl-s")),
                        Fluent.ShortcutInput(Steps(string.Empty))
                    )
                    .Padding(16)
                    .Gap(16)
                    .Width(460),
            Options(appearance) with
            {
                SupportedLocales = [CldrLocales.En],
                Width = 460,
                Height = 208,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(app.FindByRole(SemanticsRole.Edit)[2]);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.Keyboard.Press(Key.P, KeyModifiers.Control | KeyModifiers.Shift);
        _ = app.Keyboard.Down(Key.LeftCtrl, KeyModifiers.Control);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync(golden);
    }

    private static Signal<IReadOnlyList<Keystroke>> Steps(string keys) =>
        Signal.Create<IReadOnlyList<Keystroke>>([.. keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(step => Keystroke.Parse(step))]);

    // The texts shown under a node that are not empty, but for the icons' glyphs.
    private static string[] Texts(HeadlessApp app, NodeHandle node)
    {
        var texts = new List<string>();
        Collect(node);
        return [.. texts];

        void Collect(NodeHandle at)
        {
            ref UiNode n = ref app.Tree.Nodes.GetRef(at);
            if (n.Layout.Style.Hidden)
            {
                return;
            }

            if (n.Text is { Length: > 0 } leaf && char.GetUnicodeCategory(leaf.Text[0]) != UnicodeCategory.PrivateUse)
            {
                texts.Add(leaf.Text.ToString());
            }

            NodeHandle child = n.FirstChild;
            while (!child.IsNone)
            {
                Collect(child);
                child = app.Tree.Nodes.GetRef(child).NextSibling;
            }
        }
    }
}
