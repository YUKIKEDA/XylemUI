// One plain window with the OS's title bar at a time, for: no attribute, DWMWA_NONCLIENT_RTL_LAYOUT, and WS_EX_LAYOUTRTL. In each, normal,
// maximized, and restored: where DWM says the caption buttons are, what WM_NCHITTEST answers along the title bar, where the client area
// is, and two pictures of the window alone (PrintWindow, and the screen inside the window's own frame while it is topmost). Last, the
// attribute and the style switched on and off again while the window is open, as a change of language would do.
using System.Runtime.InteropServices;

unsafe
{
    string output = args.Length > 0 ? args[0] : ".";
    Directory.CreateDirectory(output);
    _ = Win.SetProcessDpiAwarenessContext(-4);
    fixed (char* name = "XylemNonClientRtl")
    {
        var windowClass = new Win.WNDCLASSEX
        {
            Size = (uint)sizeof(Win.WNDCLASSEX),
            Procedure = &Procedure,
            Cursor = Win.LoadCursor(0, 32512),
            Icon = Win.LoadIcon(0, 32512),
            Name = name,
        };
        if (Win.RegisterClassEx(&windowClass) == 0)
        {
            Console.WriteLine("RegisterClassEx failed " + Marshal.GetLastPInvokeError());
            return 1;
        }
    }

    Console.WriteLine("os " + Environment.OSVersion.Version);
    int step = 0;
    foreach (string kind in new[] { "off", "attribute", "style" })
    {
        nint window = Open(kind == "style");
        if (kind == "attribute")
        {
            SetAttribute(window, true);
        }

        _ = Win.ShowWindow(window, 5);
        Look(window, kind + "-normal");
        _ = Win.ShowWindow(window, 3);
        Look(window, kind + "-maximized");
        _ = Win.ShowWindow(window, 9);
        Look(window, kind + "-restored");
        _ = Win.DestroyWindow(window);
    }

    nint open = Open(rightToLeft: false);
    _ = Win.ShowWindow(open, 5);
    Pump(300);
    SetAttribute(open, true);
    Look(open, "switched-attribute-on");
    SetAttribute(open, false);
    Look(open, "switched-attribute-off");
    SetStyle(open, true);
    Look(open, "switched-style-on");
    SetStyle(open, false);
    Look(open, "switched-style-off");
    _ = Win.DestroyWindow(open);
    Console.WriteLine("done");
    return 0;

    static nint Open(bool rightToLeft) =>
        Win.CreateWindowEx(
            0x8u | (rightToLeft ? 0x00400000u : 0), // WS_EX_TOPMOST, WS_EX_LAYOUTRTL
            "XylemNonClientRtl",
            "Window title",
            0x00CF0000, // WS_OVERLAPPEDWINDOW
            200,
            150,
            640,
            360,
            0,
            0,
            0,
            0
        );

    static void SetAttribute(nint window, bool on)
    {
        int value = on ? 1 : 0;
        Console.WriteLine($"set DWMWA_NONCLIENT_RTL_LAYOUT {on}: 0x{Win.DwmSetWindowAttribute(window, 6, &value, 4):X8}");
        _ = Win.SetWindowPos(window, 0, 0, 0, 0, 0, 0x37); // no size, move, order, or activation; the frame changed
    }

    static void SetStyle(nint window, bool on)
    {
        nint style = Win.GetWindowLongPtr(window, -20);
        _ = Win.SetWindowLongPtr(window, -20, on ? style | 0x00400000 : style & ~0x00400000);
        _ = Win.SetWindowPos(window, 0, 0, 0, 0, 0, 0x37);
        _ = Win.InvalidateRect(window, null, 1);
    }

    void Look(nint window, string name)
    {
        Pump(700);
        Console.WriteLine($"== {++step} {name}");
        Win.RECT rect;
        Win.RECT frame;
        Win.RECT buttons;
        Win.RECT client;
        _ = Win.GetWindowRect(window, &rect);
        _ = Win.DwmGetWindowAttribute(window, 9, &frame, sizeof(Win.RECT));
        int result = Win.DwmGetWindowAttribute(window, 5, &buttons, sizeof(Win.RECT));
        _ = Win.GetClientRect(window, &client);
        var origin = default(Win.POINT);
        _ = Win.ClientToScreen(window, &origin);
        Console.WriteLine($"dpi {Win.GetDpiForWindow(window)} window {rect} frame {frame} active {Win.GetForegroundWindow() == window}");
        Console.WriteLine($"caption buttons 0x{result:X8} {buttons}, from the window's left");
        Console.WriteLine($"client {client}, its (0, 0) at {origin.X},{origin.Y} on the screen");
        if (result >= 0)
        {
            Scan(window, rect, frame, rect.Top + ((buttons.Top + buttons.Bottom) / 2));
        }

        Scan(window, rect, frame, frame.Top + (16 * (int)Win.GetDpiForWindow(window) / 96));
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        Picture(Path.Combine(output, $"{step:00}-{name}-print.bmp"), width, height, dc => Win.PrintWindow(window, dc, 2) != 0);

        // Inside the frame by 10, so that nothing behind the rounded corners is in it, and only where the window is in front.
        int left = Math.Max(frame.Left + 10, 0);
        int top = Math.Max(frame.Top + 2, 0);
        int across = frame.Right - 10 - left;
        int down = frame.Bottom - 10 - top;
        bool front = true;
        for (int i = 0; i < 25; i++)
        {
            var at = new Win.POINT { X = left + ((across - 1) * (i % 5) / 4), Y = top + ((down - 1) * (i / 5) / 4) };
            front &= Win.WindowFromPoint(at) == window;
        }

        if (!front)
        {
            Console.WriteLine("another window is over it: no picture from the screen");
            return;
        }

        nint screen = Win.GetDC(0);
        Picture(
            Path.Combine(output, $"{step:00}-{name}-screen.bmp"),
            across,
            down,
            dc => Win.BitBlt(dc, 0, 0, across, down, screen, left, top, 0x00CC0020) != 0
        );
        _ = Win.ReleaseDC(0, screen);
    }

    // The answers of WM_NCHITTEST at a height, as runs from the left, in pixels from the window's left.
    static void Scan(nint window, Win.RECT rect, Win.RECT frame, int y)
    {
        var line = new System.Text.StringBuilder($"hits at y {y - rect.Top}:");
        int last = -99;
        for (int x = frame.Left; x < frame.Right; x++)
        {
            int hit = (int)Win.SendMessage(window, 0x84, 0, (nint)(uint)((ushort)x | ((ushort)y << 16)));
            if (hit != last)
            {
                _ = line.Append($" {x - rect.Left}={NameOf(hit)}");
                last = hit;
            }
        }

        Console.WriteLine(line.Append($" {frame.Right - rect.Left}=end"));
    }

    static string NameOf(int hit) =>
        hit switch
        {
            0 => "nowhere",
            1 => "client",
            2 => "caption",
            3 => "sysmenu",
            8 => "min",
            9 => "max",
            20 => "close",
            _ => "ht" + hit,
        };

    static void Picture(string path, int width, int height, Func<nint, bool> draw)
    {
        nint dc = Win.CreateCompatibleDC(0);
        var header = new Win.BITMAPINFOHEADER
        {
            Size = 40,
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
        };
        void* bits;
        nint bitmap = Win.CreateDIBSection(dc, &header, 0, &bits, 0, 0);
        if (bitmap == 0)
        {
            Console.WriteLine("no bitmap " + path);
            return;
        }

        nint old = Win.SelectObject(dc, bitmap);
        bool drawn = draw(dc);
        _ = Win.GdiFlush();
        int bytes = width * height * 4;
        using (FileStream file = File.Create(path))
        using (var writer = new BinaryWriter(file))
        {
            writer.Write((ushort)0x4D42);
            writer.Write(54 + bytes);
            writer.Write(0);
            writer.Write(54);
            writer.Write(new ReadOnlySpan<byte>(&header, 40));
            writer.Write(new ReadOnlySpan<byte>(bits, bytes));
        }

        Console.WriteLine($"picture {Path.GetFileName(path)} {width}x{height} drawn {drawn}");
        _ = Win.SelectObject(dc, old);
        _ = Win.DeleteObject(bitmap);
        _ = Win.DeleteDC(dc);
    }

    static void Pump(int milliseconds)
    {
        long end = Environment.TickCount64 + milliseconds;
        Win.MSG message;
        while (Environment.TickCount64 < end)
        {
            while (Win.PeekMessage(&message, 0, 0, 0, 1) != 0)
            {
                _ = Win.DispatchMessage(&message);
            }

            Thread.Sleep(5);
        }
    }

    // A light client area with a dark square and a word at its left top, in client coordinates.
    [UnmanagedCallersOnly]
    static nint Procedure(nint window, uint message, nint wide, nint @long)
    {
        if (message != 0x0F)
        {
            return Win.DefWindowProc(window, message, wide, @long);
        }

        Win.PAINTSTRUCT paint;
        nint dc = Win.BeginPaint(window, &paint);
        Win.RECT all;
        _ = Win.GetClientRect(window, &all);
        nint light = Win.CreateSolidBrush(0xF8F4F0);
        nint dark = Win.CreateSolidBrush(0xC05020);
        _ = Win.FillRect(dc, &all, light);
        var mark = new Win.RECT { Left = 10, Top = 10, Right = 50, Bottom = 50 };
        _ = Win.FillRect(dc, &mark, dark);
        _ = Win.SetBkMode(dc, 1);
        _ = Win.TextOut(dc, 60, 20, "left top", 8);
        _ = Win.DeleteObject(light);
        _ = Win.DeleteObject(dark);
        _ = Win.EndPaint(window, &paint);
        return 0;
    }
}

internal static unsafe partial class Win
{
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public override readonly string ToString() => $"({Left}, {Top}, {Right}, {Bottom})";
    }

    public struct POINT
    {
        public int X;
        public int Y;
    }

    public struct MSG
    {
        public nint Window;
        public uint Message;
        public nint Wide;
        public nint Long;
        public uint Time;
        public POINT Point;
    }

    public struct PAINTSTRUCT
    {
        public nint Dc;
        public int Erase;
        public RECT Rect;
        public int Restore;
        public int Update;
        public fixed byte Reserved[32];
    }

    public struct BITMAPINFOHEADER
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPels;
        public int YPels;
        public uint Used;
        public uint Important;
    }

    public struct WNDCLASSEX
    {
        public uint Size;
        public uint Style;
        public delegate* unmanaged<nint, uint, nint, nint, nint> Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public char* Menu;
        public char* Name;
        public nint SmallIcon;
    }

    [LibraryImport("user32", EntryPoint = "RegisterClassExW", SetLastError = true)]
    public static partial ushort RegisterClassEx(WNDCLASSEX* value);

    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowEx(uint ex, string name, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);

    [LibraryImport("user32", EntryPoint = "DefWindowProcW")]
    public static partial nint DefWindowProc(nint window, uint message, nint wide, nint @long);

    [LibraryImport("user32", EntryPoint = "SendMessageW")]
    public static partial nint SendMessage(nint window, uint message, nint wide, nint @long);

    [LibraryImport("user32", EntryPoint = "PeekMessageW")]
    public static partial int PeekMessage(MSG* message, nint window, uint first, uint last, uint remove);

    [LibraryImport("user32", EntryPoint = "DispatchMessageW")]
    public static partial nint DispatchMessage(MSG* message);

    [LibraryImport("user32", EntryPoint = "LoadCursorW")]
    public static partial nint LoadCursor(nint instance, nint name);

    [LibraryImport("user32", EntryPoint = "LoadIconW")]
    public static partial nint LoadIcon(nint instance, nint name);

    [LibraryImport("user32", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32", EntryPoint = "SetWindowLongPtrW")]
    public static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32")]
    public static partial int ShowWindow(nint window, int command);

    [LibraryImport("user32")]
    public static partial int DestroyWindow(nint window);

    [LibraryImport("user32")]
    public static partial int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32")]
    public static partial int InvalidateRect(nint window, RECT* rect, int erase);

    [LibraryImport("user32")]
    public static partial int GetWindowRect(nint window, RECT* rect);

    [LibraryImport("user32")]
    public static partial int GetClientRect(nint window, RECT* rect);

    [LibraryImport("user32")]
    public static partial int ClientToScreen(nint window, POINT* point);

    [LibraryImport("user32")]
    public static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32")]
    public static partial nint WindowFromPoint(POINT point);

    [LibraryImport("user32")]
    public static partial int SetProcessDpiAwarenessContext(nint context);

    [LibraryImport("user32")]
    public static partial int PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("user32")]
    public static partial nint GetDC(nint window);

    [LibraryImport("user32")]
    public static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("user32")]
    public static partial nint BeginPaint(nint window, PAINTSTRUCT* paint);

    [LibraryImport("user32")]
    public static partial int EndPaint(nint window, PAINTSTRUCT* paint);

    [LibraryImport("user32")]
    public static partial int FillRect(nint dc, RECT* rect, nint brush);

    [LibraryImport("gdi32")]
    public static partial nint CreateSolidBrush(uint color);

    [LibraryImport("gdi32")]
    public static partial int SetBkMode(nint dc, int mode);

    [LibraryImport("gdi32", EntryPoint = "TextOutW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int TextOut(nint dc, int x, int y, string text, int length);

    [LibraryImport("gdi32")]
    public static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32")]
    public static partial nint CreateDIBSection(nint dc, BITMAPINFOHEADER* info, uint usage, void** bits, nint section, uint offset);

    [LibraryImport("gdi32")]
    public static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32")]
    public static partial int DeleteObject(nint item);

    [LibraryImport("gdi32")]
    public static partial int DeleteDC(nint dc);

    [LibraryImport("gdi32")]
    public static partial int GdiFlush();

    [LibraryImport("gdi32")]
    public static partial int BitBlt(nint dc, int x, int y, int width, int height, nint source, int fromX, int fromY, uint operation);

    [LibraryImport("dwmapi")]
    public static partial int DwmSetWindowAttribute(nint window, uint attribute, void* value, uint size);

    [LibraryImport("dwmapi")]
    public static partial int DwmGetWindowAttribute(nint window, uint attribute, void* value, int size);
}
