using System.Globalization;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace WebViewSpike;

// The third question of the variant zoom (`--menu`): how large the page's own menu and list are, and where they open, for a page
// that the layer stretches and for one drawn again at the scale. WebView2's documentation of RasterizationScale says that it applies to
// popups and context menus too. The page gets a right press and release through SendMouseInput at a point of its own, no input goes
// to the OS, and the report has the rectangles of the browser's windows that came. The run ends with the window, which closes them.
internal sealed unsafe partial class ZoomPage
{
    private static readonly List<(nint Window, RECT Bounds)> Found = [];

    private readonly List<nint> _before = [];

    public float MenuScale { get; init; }

    public bool MenuRedrawn { get; init; }

    // The colors the screen shows for the page's red square and its ground, and the display's profile.
    private void Colors()
    {
        if (_capture.Snapshot() is { } crop)
        {
            int at = (int)((16 + 8) * _dpiScale);
            Line("square_color", Pixel(crop, at, at));
            Line("ground_color", Pixel(crop, 4, 4));
        }

        HDC screen = GetDC(_window);
        char* path = stackalloc char[260];
        uint length = 260;
        Line("profile", GetICMProfileW(screen, &length, path) ? Path.GetFileName(new string(path)) : "none");
        _ = ReleaseDC(_window, screen);
    }

    private static string Pixel(byte[] crop, int x, int y)
    {
        int i = ((y * CropWidth) + x) * 4;
        return $"#{crop[i + 2]:X2}{crop[i + 1]:X2}{crop[i]:X2}";
    }

    private void MenuStep()
    {
        switch (_switchStep++)
        {
            case 0:
                Next(1500);
                break;
            case 1:
                if (MenuRedrawn)
                {
                    SetRaster(_dpiScale * MenuScale);
                }
                else
                {
                    SetScale(MenuScale);
                }

                Next(1500);
                break;
            case 2:
                Find();
                _before.AddRange(Found.Select(static found => found.Window));

                // The middle of the red square, in the page's pixels; on the screen it is the same point, stretched or redrawn.
                float raster = _dpiScale * (MenuRedrawn ? MenuScale : 1);
                int at = (int)((16 + 8) * raster);
                var corner = new POINT { x = 0, y = 0 };
                _ = ClientToScreen(_window, &corner);
                int shown = (int)((16 + 8) * _dpiScale * MenuScale);
                Line("pressed_at", string.Create(CultureInfo.InvariantCulture, $"{corner.x + shown},{corner.y + shown}"));
                Mouse(0x0200, 0, at);
                Mouse(0x0204, 2, at);
                Mouse(0x0205, 0, at);
                Next(1500);
                break;
            default:
                Find();
                foreach ((nint window, RECT bounds) in Found)
                {
                    if (!_before.Contains(window))
                    {
                        Line(
                            "menu",
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"{MenuScale}x {(MenuRedrawn ? "redrawn" : "stretched")} at {bounds.left},{bounds.top} size {bounds.right - bounds.left}x{bounds.bottom - bounds.top}"
                            )
                        );
                    }
                }

                Finish();
                break;
        }
    }

    // ICoreWebView2CompositionController: 5 SendMouseInput.
    private void Mouse(int kind, int keys, int at) =>
        Com.Check(
            ((delegate* unmanaged<void*, int, int, uint, POINT, int>)Com.Slot(_composition, 5))(
                _composition,
                kind,
                keys,
                0,
                new POINT { x = at, y = at }
            ),
            "SendMouseInput"
        );

    private static void Find()
    {
        Found.Clear();
        _ = EnumWindows(&FindOne, 0);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static BOOL FindOne(HWND window, LPARAM state)
    {
        uint process;
        _ = GetWindowThreadProcessId(window, &process);
        if (IsWindowVisible(window) && process != (uint)Environment.ProcessId)
        {
            RECT bounds;
            _ = GetWindowRect(window, &bounds);
            Found.Add((window, bounds));
        }

        return BOOL.TRUE;
    }
}
