using System.Diagnostics;
using System.Runtime.CompilerServices;
using XylemUI.Platform.Windows;

namespace XylemUI.Desktop.Tests;

// PROBE for Issue #1399, not for merging: traces each managed assembly the process loads, and the native modules a UIA read loads.
internal static class ProbeModuleInit
{
    private static HashSet<string>? _modules;

    [ModuleInitializer]
    internal static void Init()
    {
        if (!ProbeTrace.On)
        {
            return;
        }

        ProbeTrace.Log("module init");
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => ProbeTrace.Log($"asm {e.LoadedAssembly.GetName().Name} {e.LoadedAssembly.Location}");
    }

    internal static void Snapshot()
    {
        if (ProbeTrace.On)
        {
            _modules = Names();
        }
    }

    internal static void Diff(string what)
    {
        if (_modules is null)
        {
            return;
        }

        HashSet<string> now = Names();
        now.ExceptWith(_modules);
        ProbeTrace.Log($"native modules new since snapshot ({what}): {string.Join(", ", now)}");
        _modules = null;
    }

    private static HashSet<string> Names()
    {
        using var process = Process.GetCurrentProcess();
        return [.. process.Modules.Cast<ProcessModule>().Select(m => m.ModuleName)];
    }
}
