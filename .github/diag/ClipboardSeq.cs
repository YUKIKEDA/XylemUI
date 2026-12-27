using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Probe for PR #2269: when does the clipboard's sequence number move around one write, as Win32Clipboard writes it?
public static class ClipboardSeq
{
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll", SetLastError = true)] static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetClipboardData(uint format, IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll")] static extern IntPtr GetOpenClipboardWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);

    const uint CF_UNICODETEXT = 13;

    static string Who(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "none";
        GetWindowThreadProcessId(hwnd, out uint pid);
        string name;
        try { name = Process.GetProcessById((int)pid).ProcessName; } catch { name = "?"; }
        return $"{name}({pid})" + (pid == (uint)Environment.ProcessId ? "=self" : "");
    }

    static IntPtr Global(byte[] bytes)
    {
        IntPtr h = GlobalAlloc(0x0002, (UIntPtr)bytes.Length);
        Marshal.Copy(bytes, 0, GlobalLock(h), bytes.Length);
        GlobalUnlock(h);
        return h;
    }

    public static void Run(string privacy, int round)
    {
        IntPtr owner = CreateWindowExW(0, "STATIC", "probe", 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        var log = new StringBuilder();
        void Note(string step) => log.Append($" {step}={GetClipboardSequenceNumber()}");
        Note("before");
        while (!OpenClipboard(owner)) Thread.Sleep(5);
        Note("open");
        EmptyClipboard();
        Note("empty");
        SetClipboardData(CF_UNICODETEXT, Global(Encoding.Unicode.GetBytes("secret\0")));
        Note("text");
        if (privacy != "Normal")
        {
            SetClipboardData(RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing"), Global(new byte[4]));
            SetClipboardData(RegisterClipboardFormatW("CanIncludeInClipboardHistory"), Global(new byte[4]));
            SetClipboardData(RegisterClipboardFormatW("CanUploadToCloudClipboard"), Global(new byte[4]));
            Note("marks");
        }
        uint ours = GetClipboardSequenceNumber();
        CloseClipboard();
        Note("closed");

        // The fix's reading: the number after closing, kept only while our window still owns the clipboard.
        uint after = GetClipboardSequenceNumber();
        bool owned = GetClipboardOwner() == owner;
        Console.WriteLine($"{privacy} round {round}: beforeClose={ours} afterClose={after} ownedAfter={owned}{log}");

        // Every change in the second after the write, with the clipboard's owner and the window that has it open.
        var watch = Stopwatch.StartNew();
        uint last = GetClipboardSequenceNumber();
        while (watch.ElapsedMilliseconds < 1000)
        {
            uint now = GetClipboardSequenceNumber();
            IntPtr open = GetOpenClipboardWindow();
            if (now != last || open != IntPtr.Zero)
            {
                Console.WriteLine($"  +{watch.Elapsed.TotalMilliseconds:F1} ms seq={now} owner={Who(GetClipboardOwner())} open={Who(open)}");
                last = now;
            }
            Thread.Sleep(1);
        }
        uint end = GetClipboardSequenceNumber();
        Console.WriteLine($"  end seq={end} owner={Who(GetClipboardOwner())} stillAfterClose={end == after}");
    }
}
