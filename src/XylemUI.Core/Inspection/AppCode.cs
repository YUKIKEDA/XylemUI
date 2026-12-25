using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// Finds the line of the app's code that runs, for the developer tools (design §12.6): the first one on the stack that is not
/// XylemUI's or .NET's.
/// </summary>
internal static class AppCode
{
    // XylemUI's assemblies, whose code is not the app's. A name and not the prefix: an app may be called XylemUI.Something.
    private static readonly HashSet<string> Own =
    [
        "XylemUI.Core",
        "XylemUI.Desktop",
        "XylemUI.DevTools",
        "XylemUI.Imaging",
        "XylemUI.Platform.Windows",
        "XylemUI.Primitives",
        "XylemUI.Primitives.Translations",
        "XylemUI.Rendering.D3D11",
        "XylemUI.Testing",
        "XylemUI.Testing.D3D11",
        "XylemUI.Testing.XUnit",
        "XylemUI.Text",
        "XylemUI.Theme.Fluent",
    ];

    // Where the loop, the OS, or a frame begins to run code: what is under it on the stack did not make the change.
    private static readonly HashSet<(string Type, string Method)> Entries =
    [
        ("XylemUI.UiDispatcher", "Drain"),
        ("XylemUI.WindowFrames", "RunFrame"),
        ("XylemUI.WindowFrames", "RunStages"),
        ("XylemUI.WindowInput", "Handle"),
        ("XylemUI.Platform.Windows.Win32Window", "WindowProcedure"),
        ("XylemUI.XylemApp", "Run"),
    ];

    // The lines looked up, by the method with its parameters and the place in it. Reading the symbols of one takes some 50 µs, and the
    // nodes of a list are made on the same few lines.
    private static readonly Dictionary<(string Method, int Offset), ChangePlace> Known = [];

    /// <summary>
    /// Gets or sets a value indicating whether the nodes of the trees made from here on keep the line that made them (<see cref="UiTree.PlaceOf"/>). The
    /// tools set it before the app makes its first node.
    /// </summary>
    internal static bool RecordsNodes { get; set; }

    /// <summary>
    /// Returns the line of the app's code that runs, down to what began to run it. It belongs to the UI thread.
    /// </summary>
    /// <returns>The line, or <see langword="null"/> when XylemUI runs by itself.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static ChangePlace? Here()
    {
        var stack = new StackTrace(fNeedFileInfo: false);
        for (int i = 0; i < stack.FrameCount; i++)
        {
            if (stack.GetFrame(i) is not { } frame || DiagnosticMethodInfo.Create(frame) is not { } method)
            {
                continue;
            }

            string type = method.DeclaringTypeName ?? string.Empty;
            string assembly = method.DeclaringAssemblyName;
            int comma = assembly.IndexOf(',', StringComparison.Ordinal);
            assembly = comma < 0 ? assembly : assembly[..comma];
            if (Own.Contains(assembly))
            {
                if (Entries.Contains((type, method.Name)))
                {
                    break;
                }

                continue;
            }

            if (assembly.StartsWith("System.", StringComparison.Ordinal))
            {
                continue;
            }

            // Its text has the parameters, which tell the overloads of a method apart. Compiled ahead of time, no place in the IL is known.
            int offset = frame.GetILOffset();
            (string, int) key = (new StackTrace(frame).ToString(), offset == StackFrame.OFFSET_UNKNOWN ? frame.GetNativeOffset() : offset);
            if (!Known.TryGetValue(key, out ChangePlace? place))
            {
                var line = new StackFrame(i, needFileInfo: true);
                Known[key] = place = new ChangePlace(ChangePlace.NameOf(type, method.Name), line.GetFileName(), line.GetFileLineNumber());
            }

            return place;
        }

        return null;
    }
}
