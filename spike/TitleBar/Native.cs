namespace TitleBarSpike;

// The numeric values of the Win32 constants the probe uses, from the Windows SDK headers (WinUser.h, dwmapi.h, shellapi.h).
// They are written out so that the probe does not depend on how TerraFX groups its constants.
internal static class Wm
{
    public const uint Create = 0x0001;
    public const uint Destroy = 0x0002;
    public const uint Move = 0x0003;
    public const uint Size = 0x0005;
    public const uint Activate = 0x0006;
    public const uint SetFocus = 0x0007;
    public const uint KillFocus = 0x0008;
    public const uint Paint = 0x000F;
    public const uint Close = 0x0010;
    public const uint EraseBkgnd = 0x0014;
    public const uint ShowWindow = 0x0018;
    public const uint ActivateApp = 0x001C;
    public const uint SetCursor = 0x0020;
    public const uint MouseActivate = 0x0021;
    public const uint GetMinMaxInfo = 0x0024;
    public const uint GetObject = 0x003D;
    public const uint WindowPosChanging = 0x0046;
    public const uint WindowPosChanged = 0x0047;
    public const uint ContextMenu = 0x007B;
    public const uint NcCalcSize = 0x0083;
    public const uint NcHitTest = 0x0084;
    public const uint NcPaint = 0x0085;
    public const uint NcActivate = 0x0086;
    public const uint NcMouseMove = 0x00A0;
    public const uint NcLButtonDown = 0x00A1;
    public const uint NcLButtonUp = 0x00A2;
    public const uint NcLButtonDblClk = 0x00A3;
    public const uint NcRButtonDown = 0x00A4;
    public const uint NcRButtonUp = 0x00A5;
    public const uint KeyDown = 0x0100;
    public const uint KeyUp = 0x0101;
    public const uint SysKeyDown = 0x0104;
    public const uint SysKeyUp = 0x0105;
    public const uint SysChar = 0x0106;
    public const uint SysCommand = 0x0112;
    public const uint Timer = 0x0113;
    public const uint InitMenu = 0x0116;
    public const uint InitMenuPopup = 0x0117;
    public const uint MenuSelect = 0x011F;
    public const uint EnterIdle = 0x0121;
    public const uint MouseMove = 0x0200;
    public const uint LButtonDown = 0x0201;
    public const uint LButtonUp = 0x0202;
    public const uint EnterMenuLoop = 0x0211;
    public const uint ExitMenuLoop = 0x0212;
    public const uint CaptureChanged = 0x0215;
    public const uint Moving = 0x0216;
    public const uint EnterSizeMove = 0x0231;
    public const uint ExitSizeMove = 0x0232;
    public const uint NcPointerUpdate = 0x0241;
    public const uint NcPointerDown = 0x0242;
    public const uint NcPointerUp = 0x0243;
    public const uint PointerUpdate = 0x0245;
    public const uint PointerDown = 0x0246;
    public const uint PointerUp = 0x0247;
    public const uint PointerEnter = 0x0249;
    public const uint PointerLeave = 0x024A;
    public const uint PointerActivate = 0x024B;
    public const uint PointerCaptureChanged = 0x024C;
    public const uint NcMouseHover = 0x02A0;
    public const uint NcMouseLeave = 0x02A2;
    public const uint MouseLeave = 0x02A3;
    public const uint DpiChanged = 0x02E0;
    public const uint DwmNcRenderingChanged = 0x031F;

    public static string Name(uint message) =>
        message switch
        {
            Create => "WM_CREATE",
            Destroy => "WM_DESTROY",
            Move => "WM_MOVE",
            Size => "WM_SIZE",
            Activate => "WM_ACTIVATE",
            SetFocus => "WM_SETFOCUS",
            KillFocus => "WM_KILLFOCUS",
            Paint => "WM_PAINT",
            Close => "WM_CLOSE",
            EraseBkgnd => "WM_ERASEBKGND",
            ShowWindow => "WM_SHOWWINDOW",
            ActivateApp => "WM_ACTIVATEAPP",
            SetCursor => "WM_SETCURSOR",
            MouseActivate => "WM_MOUSEACTIVATE",
            GetMinMaxInfo => "WM_GETMINMAXINFO",
            GetObject => "WM_GETOBJECT",
            WindowPosChanging => "WM_WINDOWPOSCHANGING",
            WindowPosChanged => "WM_WINDOWPOSCHANGED",
            ContextMenu => "WM_CONTEXTMENU",
            NcCalcSize => "WM_NCCALCSIZE",
            NcHitTest => "WM_NCHITTEST",
            NcPaint => "WM_NCPAINT",
            NcActivate => "WM_NCACTIVATE",
            NcMouseMove => "WM_NCMOUSEMOVE",
            NcLButtonDown => "WM_NCLBUTTONDOWN",
            NcLButtonUp => "WM_NCLBUTTONUP",
            NcLButtonDblClk => "WM_NCLBUTTONDBLCLK",
            NcRButtonDown => "WM_NCRBUTTONDOWN",
            NcRButtonUp => "WM_NCRBUTTONUP",
            KeyDown => "WM_KEYDOWN",
            KeyUp => "WM_KEYUP",
            SysKeyDown => "WM_SYSKEYDOWN",
            SysKeyUp => "WM_SYSKEYUP",
            SysChar => "WM_SYSCHAR",
            SysCommand => "WM_SYSCOMMAND",
            Timer => "WM_TIMER",
            InitMenu => "WM_INITMENU",
            InitMenuPopup => "WM_INITMENUPOPUP",
            MenuSelect => "WM_MENUSELECT",
            EnterIdle => "WM_ENTERIDLE",
            MouseMove => "WM_MOUSEMOVE",
            LButtonDown => "WM_LBUTTONDOWN",
            LButtonUp => "WM_LBUTTONUP",
            EnterMenuLoop => "WM_ENTERMENULOOP",
            ExitMenuLoop => "WM_EXITMENULOOP",
            CaptureChanged => "WM_CAPTURECHANGED",
            Moving => "WM_MOVING",
            EnterSizeMove => "WM_ENTERSIZEMOVE",
            ExitSizeMove => "WM_EXITSIZEMOVE",
            NcPointerUpdate => "WM_NCPOINTERUPDATE",
            NcPointerDown => "WM_NCPOINTERDOWN",
            NcPointerUp => "WM_NCPOINTERUP",
            PointerUpdate => "WM_POINTERUPDATE",
            PointerDown => "WM_POINTERDOWN",
            PointerUp => "WM_POINTERUP",
            PointerEnter => "WM_POINTERENTER",
            PointerLeave => "WM_POINTERLEAVE",
            PointerActivate => "WM_POINTERACTIVATE",
            PointerCaptureChanged => "WM_POINTERCAPTURECHANGED",
            NcMouseHover => "WM_NCMOUSEHOVER",
            NcMouseLeave => "WM_NCMOUSELEAVE",
            MouseLeave => "WM_MOUSELEAVE",
            DpiChanged => "WM_DPICHANGED",
            DwmNcRenderingChanged => "WM_DWMNCRENDERINGCHANGED",
            _ => "0x" + message.ToString("X4", System.Globalization.CultureInfo.InvariantCulture),
        };
}

internal static class Ht
{
    public const int Error = -2;
    public const int Transparent = -1;
    public const int Nowhere = 0;
    public const int Client = 1;
    public const int Caption = 2;
    public const int SysMenu = 3;
    public const int MinButton = 8;
    public const int MaxButton = 9;
    public const int Left = 10;
    public const int Right = 11;
    public const int Top = 12;
    public const int TopLeft = 13;
    public const int TopRight = 14;
    public const int Bottom = 15;
    public const int BottomLeft = 16;
    public const int BottomRight = 17;
    public const int Border = 18;
    public const int Close = 20;

    public static string Name(int value) =>
        value switch
        {
            Error => "HTERROR",
            Transparent => "HTTRANSPARENT",
            Nowhere => "HTNOWHERE",
            Client => "HTCLIENT",
            Caption => "HTCAPTION",
            SysMenu => "HTSYSMENU",
            MinButton => "HTMINBUTTON",
            MaxButton => "HTMAXBUTTON",
            Left => "HTLEFT",
            Right => "HTRIGHT",
            Top => "HTTOP",
            TopLeft => "HTTOPLEFT",
            TopRight => "HTTOPRIGHT",
            Bottom => "HTBOTTOM",
            BottomLeft => "HTBOTTOMLEFT",
            BottomRight => "HTBOTTOMRIGHT",
            Border => "HTBORDER",
            Close => "HTCLOSE",
            _ => value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
}

internal static class Sm
{
    public const int CyCaption = 4;
    public const int CxSize = 30;
    public const int CySize = 31;
    public const int CxSizeFrame = 32;
    public const int CySizeFrame = 33;
    public const int CxPaddedBorder = 92;
}

internal static class Ws
{
    public const uint Caption = 0x00C00000;
    public const uint SysMenu = 0x00080000;
    public const uint ThickFrame = 0x00040000;
    public const uint MinimizeBox = 0x00020000;
    public const uint MaximizeBox = 0x00010000;
    public const uint OverlappedWindow = 0x00CF0000;
}

internal static class Swp
{
    public const uint NoSize = 0x0001;
    public const uint NoMove = 0x0002;
    public const uint NoZOrder = 0x0004;
    public const uint NoActivate = 0x0010;
    public const uint FrameChanged = 0x0020;
    public const uint NoOwnerZOrder = 0x0200;
}

internal static class Sw
{
    public const int Normal = 1;
    public const int Maximize = 3;
    public const int Show = 5;
    public const int Minimize = 6;
}

internal static class Dwma
{
    public const uint CaptionButtonBounds = 5;
    public const uint ExtendedFrameBounds = 9;
    public const uint UseImmersiveDarkMode = 20;
    public const uint SystemBackdropType = 38;
}

internal static class Misc
{
    public const nuint SizeRestored = 0;
    public const nuint SizeMinimized = 1;
    public const nuint SizeMaximized = 2;
    public const uint TmeLeave = 0x00000002;
    public const uint TmeNonClient = 0x00000010;
    public const uint IsmexSend = 0x00000001;
    public const uint IsmexNotify = 0x00000002;
    public const uint AbmGetState = 0x00000004;
    public const uint AbmGetAutoHideBarEx = 0x0000000B;
    public const uint AbsAutoHide = 0x0000001;
    public const uint DtCenter = 0x00000001;
    public const uint DtVCenter = 0x00000004;
    public const uint DtSingleLine = 0x00000020;
    public const uint DtLeft = 0x00000000;
    public const uint DtNoPrefix = 0x00000800;
    public const int Transparent = 1;
    public const uint ClearTypeQuality = 5;
    public const uint DefaultCharset = 1;
    public const uint SignatureMask = 0xFFFFFF00;
    public const uint MiFromPenOrTouch = 0xFF515700;
    public const uint TouchBit = 0x80;

    public static string PointerType(uint type) =>
        type switch
        {
            1 => "pointer",
            2 => "touch",
            3 => "pen",
            4 => "mouse",
            5 => "touchpad",
            _ => type.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
}
