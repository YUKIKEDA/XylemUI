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
    private const nuint DeferTimer = 4;

    private static readonly List<(nint Window, RECT Bounds)> Found = [];

    private readonly List<nint> _before = [];

    public float MenuScale { get; init; }

    public bool MenuRedrawn { get; init; }

    // `--form`: what opens the page's menu. web: WebView2, as it does by itself. lower: WebView2, after the page went back to the scale
    // of the screen, stretched by the layer. items: nothing; the report has the items WebView2 gave for a menu of the app's own, and
    // one of them, Select all, is given back as the one chosen.
    public string MenuForm { get; init; } = "web";

    // `--target`: what is pressed. page: the red square, with the right button; word: a misspelled word in a text field, with the right
    // button; select and date: the page's own list and calendar; title: nothing is pressed, the pointer rests for a tooltip.
    public string MenuTarget { get; init; } = "page";

    private string MenuTargetHtml =>
        MenuScale > 0
            ? "<style>#x{position:absolute;left:16px;top:64px;width:160px;height:24px;box-sizing:border-box}</style>"
                + MenuTarget switch
                {
                    "word" => "<textarea id=x lang=en spellcheck=true autofocus>speling mistaek</textarea>",
                    "select" => "<select id=x>"
                        + string.Concat(Enumerable.Range(1, 8).Select(static i => $"<option>Option {i}</option>"))
                        + "</select>",
                    "date" => "<input id=x type=date value=2027-01-03>",
                    "title" => "<div id=x title='A tooltip of the page'>Rest here</div>",
                    _ => string.Empty,
                }
                + "<script>document.addEventListener('selectionchange',function(){"
                + "chrome.webview.postMessage('selected '+String(getSelection()).length)})</script>"
            : string.Empty;

    private static readonly Guid IID_ICoreWebView2_11 = new("0be78e56-c193-4051-b943-23b460c08bdb");
    private static readonly Guid IID_ContextMenuRequested = new("04d3fe1d-ab87-42fb-a898-da241d35b63c");

    private void* _menuDeferral;

    private void ListenToMenu()
    {
        void* webView11;
        Com.Check(Com.QueryInterface(_webView, IID_ICoreWebView2_11, &webView11), "ICoreWebView2_11");
        ComHandler asked = Keep(new ComHandler(IID_ContextMenuRequested, (_, args) => MenuAsked((void*)args)));
        long token;

        // ICoreWebView2_11: 100 add_ContextMenuRequested.
        Com.Check(
            ((delegate* unmanaged<void*, void*, long*, int>)Com.Slot(webView11, 100))(webView11, asked.Pointer, &token),
            "add_ContextMenuRequested"
        );
        _ = Com.Release(webView11);
    }

    // ICoreWebView2ContextMenuRequestedEventArgs: 3 get_MenuItems, 5 get_Location, 6 put_SelectedCommandId, 8 put_Handled, 10 GetDeferral.
    private void MenuAsked(void* args)
    {
        POINT location;
        Com.Check(((delegate* unmanaged<void*, POINT*, int>)Com.Slot(args, 5))(args, &location), "get_Location");
        Line("menu_asked", string.Create(CultureInfo.InvariantCulture, $"{location.x},{location.y}"));
        if (MenuForm == "lower")
        {
            void* deferral;
            Com.Check(((delegate* unmanaged<void*, void**, int>)Com.Slot(args, 10))(args, &deferral), "GetDeferral");
            _menuDeferral = deferral;
            SetRaster(_dpiScale);
            SetScale(MenuScale);
            _ = SetTimer(_window, DeferTimer, 100, &OnTimer);
        }
        else if (MenuForm == "items")
        {
            void* items;
            Com.Check(((delegate* unmanaged<void*, void**, int>)Com.Slot(args, 3))(args, &items), "get_MenuItems");
            int chosen = Items(items, "item");
            _ = Com.Release(items);
            Com.Check(((delegate* unmanaged<void*, BOOL, int>)Com.Slot(args, 8))(args, BOOL.TRUE), "put_Handled");
            if (chosen >= 0)
            {
                Com.Check(((delegate* unmanaged<void*, int, int>)Com.Slot(args, 6))(args, chosen), "put_SelectedCommandId");
            }
        }
    }

    // ICoreWebView2Deferral: 3 Complete.
    private void ShowDeferred()
    {
        if (_menuDeferral != null)
        {
            _ = ((delegate* unmanaged<void*, int>)Com.Slot(_menuDeferral, 3))(_menuDeferral);
            _ = Com.Release(_menuDeferral);
            _menuDeferral = null;
        }
    }

    // ICoreWebView2ContextMenuItemCollection: 3 get_Count, 4 GetValueAtIndex. ICoreWebView2ContextMenuItem: 3 get_Name, 4 get_Label,
    // 5 get_CommandId, 6 get_ShortcutKeyDescription, 7 get_Icon, 8 get_Kind, 10 get_IsEnabled, 13 get_Children. Returns the command of
    // Select all, or -1.
    private int Items(void* items, string line)
    {
        uint count;
        Com.Check(((delegate* unmanaged<void*, uint*, int>)Com.Slot(items, 3))(items, &count), "get_Count");
        int chosen = -1;
        for (uint i = 0; i < count; i++)
        {
            void* item;
            Com.Check(((delegate* unmanaged<void*, uint, void**, int>)Com.Slot(items, 4))(items, i, &item), "GetValueAtIndex");
            int command;
            int kind;
            BOOL enabled;
            void* icon;
            _ = ((delegate* unmanaged<void*, int*, int>)Com.Slot(item, 5))(item, &command);
            _ = ((delegate* unmanaged<void*, int*, int>)Com.Slot(item, 8))(item, &kind);
            _ = ((delegate* unmanaged<void*, BOOL*, int>)Com.Slot(item, 10))(item, &enabled);
            bool hasIcon = ((delegate* unmanaged<void*, void**, int>)Com.Slot(item, 7))(item, &icon) >= 0 && icon != null;
            if (hasIcon)
            {
                _ = Com.Release(icon);
            }

            string name = ItemText(item, 3);
            Line(
                line,
                $"kind {kind} name '{name}' label '{ItemText(item, 4)}' keys '{ItemText(item, 6)}' {(enabled ? "enabled" : "disabled")} {(hasIcon ? "icon" : "no icon")}"
            );
            if (name == "selectAll")
            {
                chosen = command;
            }

            // COREWEBVIEW2_CONTEXT_MENU_ITEM_KIND_SUBMENU is 4.
            void* children;
            if (kind == 4 && ((delegate* unmanaged<void*, void**, int>)Com.Slot(item, 13))(item, &children) >= 0 && children != null)
            {
                _ = Items(children, line + "_child");
                _ = Com.Release(children);
            }

            _ = Com.Release(item);
        }

        return chosen;
    }

    private static string ItemText(void* item, int slot)
    {
        char* text;
        if (((delegate* unmanaged<void*, char**, int>)Com.Slot(item, slot))(item, &text) < 0 || text == null)
        {
            return string.Empty;
        }

        string value = new(text);
        System.Runtime.InteropServices.Marshal.FreeCoTaskMem((nint)text);
        return value;
    }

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
                (int x, int y) = MenuTarget switch
                {
                    "page" => (24, 24),
                    "select" or "date" => (166, 76),
                    _ => (34, 74),
                };
                (int atX, int atY) = ((int)(x * raster), (int)(y * raster));
                var corner = new POINT { x = 0, y = 0 };
                _ = ClientToScreen(_window, &corner);
                float shown = _dpiScale * MenuScale;
                Line(
                    "pressed_at",
                    string.Create(CultureInfo.InvariantCulture, $"{MenuTarget} {corner.x + (int)(x * shown)},{corner.y + (int)(y * shown)}")
                );
                Mouse(0x0200, 0, atX, atY);
                if (MenuTarget is "select" or "date")
                {
                    Mouse(0x0201, 1, atX, atY);
                    Mouse(0x0202, 0, atX, atY);
                }
                else if (MenuTarget != "title")
                {
                    Mouse(0x0204, 2, atX, atY);
                    Mouse(0x0205, 0, atX, atY);
                }

                Next(2500);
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
                                $"{MenuTarget} {MenuForm} {MenuScale}x {(MenuRedrawn ? "redrawn" : "stretched")} at {bounds.left},{bounds.top} size {bounds.right - bounds.left}x{bounds.bottom - bounds.top}"
                            )
                        );
                    }
                }

                Finish();
                break;
        }
    }

    // ICoreWebView2CompositionController: 5 SendMouseInput.
    private void Mouse(int kind, int keys, int x, int y) =>
        Com.Check(
            ((delegate* unmanaged<void*, int, int, uint, POINT, int>)Com.Slot(_composition, 5))(
                _composition,
                kind,
                keys,
                0,
                new POINT { x = x, y = y }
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
