using static XylemUI.Elements;

namespace XylemUI.E2E;

// A window whose tree draws its title bar, for the owner's checks on real hardware (row TB1's PR 2, design §6.0.2, "確かめ方", the
// spike's items 4, 5, 9, and 10): XylemApp.Run with TitleBarKind.Custom and a bar of bare marked boxes, as "測ること" 1 has it
// (the Fluent bar is PR 3's). The bar is 32 high and marked Drag; at its right end, Minimize, Maximize, and Close boxes 46 wide,
// whose hover and press change their color and whose click calls WindowControls. Below it, the window's state (active, maximized)
// and a box that opens a modal popup below it, closed by a click on its surface, to check the bar and the buttons while a modal is
// open. The popup is placed below the box at its content's size, not over the window (PopupPlacement.Fill): content that fills the
// window covers the bar, and its points stop the press (design §6.0.2, "モーダルのポップアップ").
// The window stays open until it is closed. With --mica (row TB1's PR 4), the window shows Mica and the page and the bar paint
// nothing, so the material shows through them; Windows draws it as a single color while the window is inactive.
internal static class TitleBarManual
{
    private const float BarHeight = 32;
    private const float ButtonWidth = 46;
    private static readonly Color Page = Color.FromRgb(0xF3F3F3);
    private static readonly Color Bar = Color.FromRgb(0xDDE3EA);
    private static readonly Color InactiveBar = Color.FromRgb(0xEEEEEE);
    private static readonly Color Ink = Color.FromRgb(0x202020);
    private static readonly Color Hover = Color.FromRgb(0xC8CED6);
    private static readonly Color Press = Color.FromRgb(0xB0B6BE);
    private static readonly Color CloseHover = Color.FromRgb(0xC42B1C);
    private static readonly Color ClosePress = Color.FromRgb(0x9F2318);

    public static int Run(bool mica) =>
        XylemApp.Run(
            () => Root(mica),
            new WindowOptions("XylemUI title bar", 640, 400)
            {
                TitleBar = TitleBarKind.Custom,
                Backdrop = mica ? WindowBackdrop.Mica : WindowBackdrop.Solid,
            }
        );

    private static Element Root(bool mica)
    {
        WindowControls controls = WindowControls.Current.Use();
        bool clear = mica && WindowSurface.Current.Use().UsesMica;
        Color page = clear ? default : Page;
        Color activeBar = clear ? default : Bar;
        Color inactiveBar = clear ? default : InactiveBar;
        Signal<bool> modal = Signal.Create(false);
        Element Button(string label, WindowControlArea area, Color hover, Color press, Action click) =>
            Row(Elements.Text(label).Foreground(Ink))
                .Width(ButtonWidth)
                .HeightFraction(1)
                .AlignItems(AlignItems.Center)
                .JustifyContent(JustifyContent.Center)
                .Hovered(new PaintStyle { Background = hover })
                .Pressed(new PaintStyle { Background = press })
                .OnClick(click)
                .WindowControlArea(area);

        // The title shrinks to 0 and is clipped sideways in a narrow window, where the three buttons stay (design §13.2, "大きさ").
        Element bar = Row(
                Box(Elements.Text(controls.Title).Foreground(Ink)).Padding(12, 8).MinWidth(0).Overflow(Overflow.Clip, Overflow.Visible),
                Row(
                    Button("_", WindowControlArea.Minimize, Hover, Press, controls.Minimize),
                    Button("[ ]", WindowControlArea.Maximize, Hover, Press, controls.ToggleMaximize),
                    Button("X", WindowControlArea.Close, CloseHover, ClosePress, controls.Close)
                )
            )
            .WidthFraction(1)
            .Height(BarHeight)
            .JustifyContent(JustifyContent.SpaceBetween)
            .Background(Computed.Create<Paint>(() => controls.IsActive.Get() ? activeBar : inactiveBar))
            .WindowControlArea(WindowControlArea.Drag);
        Element state = Elements
            .Text(
                (ref text) =>
                    text.Write(
                        $"active: {(controls.IsActive.Get() ? "yes" : "no")}, maximized: {(controls.IsMaximized.Get() ? "yes" : "no")}, mica: {(clear ? "yes" : "no")}"
                    )
            )
            .Foreground(Ink);
        Element opener = Box(Elements.Text("Open a modal popup").Foreground(Ink))
            .Padding(12, 8)
            .Background(Bar)
            .Hovered(new PaintStyle { Background = Hover })
            .OnClick(() => modal.Set(true))
            .Popup(
                modal,
                () =>
                    Box(Elements.Text("A modal popup: click here to close it").Foreground(Ink))
                        .Padding(24)
                        .Background(Page)
                        .OnClick(() => modal.Set(false)),
                new PopupOptions { IsModal = true }
            );
        return Column(bar, Column(state, opener).Padding(16).Gap(12)).WidthFraction(1).HeightFraction(1).Background(page);
    }
}
