using System.Reflection;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The places where Windows calls into XylemUI, which the developer tools time (design §12.6, the table of the entries).
public sealed class UiWorkEntryTests
{
    // The callbacks that begin no run: none of them runs the app's code outside a run or a frame.
    // - COM's own calls of each object (QueryInterface, AddRef, Release).
    // - MessageWindow's procedure, GiveFeedback, QueryContinueDrag, and OnViewportUpdated answer with a constant, or from the button
    //   and the key the OS gives.
    // - AutoHideScrollBarsHandler.Invoke and Win32Accessibility.OnAction run on another thread: what they queue is timed when the UI
    //   thread runs it. OnActivate and OnUpdate run inside WM_GETOBJECT, or inside a frame.
    // - FileDialogEvents' and Win32FileDialog's run on the dialog's own thread, and its result comes through the queue.
    // - NotificationActivator's count their references and answer COM from their own tables, and Activate copies the arguments
    //   and queues them: the app's handler is timed when the UI thread runs it.
    // - Win32PlatformApp.FindFront runs inside the call that looks for the window at a point, and compares windows.
    // - GpuDoneWatch.Done runs on a thread of the pool and only stores the counter (row R2, the margin of the late start).
    // - TextAnalysisSource answers while DirectWrite lays a text out, and TsfInputScope as TSF asks what a text field takes.
    // - The rest of TsfTextStore's read the field's text and the places of its characters, and change nothing.
    private static readonly string[] Untimed =
    [
        .. Of("AutoHideScrollBarsHandler", "QueryInterface", "AddRef", "ReleaseCallback"),
        .. Of("FileDialogEvents", "QueryInterface", "AddRef", "Release"),
        .. Of("FileDialogEvents", "Accept", "Default", "FolderChange", "FolderChanging"),
        .. Of("Win32FileDialog", "OnTimer"),
        .. Of("NotificationActivator", "FactoryQueryInterface", "CallbackQueryInterface", "AddRef", "Release"),
        .. Of("NotificationActivator", "CreateInstance", "LockServer", "Activate"),
        .. Of("Win32PlatformApp", "FindFront"),
        .. Of("GpuDoneWatch", "Done"),
        .. Of("FontDataOwner", "QueryInterface", "AddRef", "Release"),
        .. Of("OleDropSource", "QueryInterface", "AddRef", "ReleaseCallback"),
        .. Of("OleDropTarget", "QueryInterface", "AddRef", "ReleaseCallback"),
        .. Of("TextAnalysisSource", "QueryInterface", "AddRef", "Release"),
        .. Of("TsfEditSink", "QueryInterface", "AddRef", "ReleaseCallback"),
        .. Of("TsfInputScope", "QueryInterface", "AddRef", "Release"),
        .. Of("TsfTextStore", "QueryInterface", "AddRef", "ReleaseCallback"),
        .. Of("TsfTextStore", "CompositionQueryInterface", "CompositionAddRef", "CompositionRelease"),
        .. Of("ViewportEventHandler", "QueryInterface", "AddRef", "ReleaseCallback"),
        .. Of("ViewportEventHandler", "InteractionQueryInterface", "InteractionAddRef", "InteractionRelease"),
        .. Of("MessageWindow", "Procedure"),
        .. Of("OleDropSource", "GiveFeedback", "QueryContinueDrag"),
        .. Of("ViewportEventHandler", "OnViewportUpdated"),
        .. Of("AutoHideScrollBarsHandler", "Invoke"),
        .. Of("Win32Accessibility", "OnAction"),
        .. Of("Win32Accessibility", "OnActivate", "OnUpdate"),
        .. Of("TextAnalysisSource", "GetTextAtPosition", "GetTextBeforePosition", "GetParagraphReadingDirection"),
        .. Of("TextAnalysisSource", "GetLocaleName", "GetNumberSubstitution"),
        .. Of("TsfInputScope", "GetInputScopes", "GetPhrase", "GetString"),
        .. Of("TsfTextStore", "AdviseSink", "UnadviseSink", "GetStatus", "QueryInsert", "GetSelection", "GetText", "GetFormattedText"),
        .. Of("TsfTextStore", "GetEmbedded", "QueryInsertEmbedded", "InsertEmbedded", "InsertEmbeddedAtSelection"),
        .. Of("TsfTextStore", "RequestSupportedAttrs", "RequestAttrsAtPosition", "RequestAttrsTransitioningAtPosition"),
        .. Of("TsfTextStore", "FindNextAttrTransition", "RetrieveRequestedAttrs", "GetEndACP", "GetActiveView"),
        .. Of("TsfTextStore", "GetACPFromPoint", "GetTextExt", "GetScreenExt", "OnUpdateComposition"),
    ];

    /// <summary>
    /// Every callback that native code calls begins a run of the developer tools, or is on the list of those that run no code of the
    /// app outside a run or a frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Look for the call of <c>UiWork.Begin</c> in the IL of each method of the assembly with <c>UnmanagedCallersOnly</c>.
    ///
    /// Expected:
    /// - The methods without the call are the list, neither more nor fewer.
    /// </remarks>
    [Fact]
    public void Callbacks_BeginARun_OrAreListed()
    {
        List<string> without = [];
        const BindingFlags All = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (Type type in typeof(Win32Window).Assembly.GetTypes())
        {
            foreach (MethodInfo method in type.GetMethods(All))
            {
                if (method.IsDefined(typeof(UnmanagedCallersOnlyAttribute)) && !BeginsRun(method))
                {
                    without.Add(type.Name + "." + method.Name);
                }
            }
        }

        without.Sort(StringComparer.Ordinal);
        Assert.Equal(Untimed.Order(StringComparer.Ordinal), without);
    }

    /// <summary>
    /// A window's message has the kind of what it brings.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Ask for the kind of a message.
    ///
    /// Expected:
    /// - The mouse, the touch, and the pointer's leaving are the pointer's; the keys, the text, and assistive technology's their own;
    ///   the rest the window's.
    /// </remarks>
    /// <param name="message">The message.</param>
    /// <param name="kind">The kind's name.</param>
    [Theory]
    [InlineData(WM.WM_MOUSEMOVE, nameof(WorkKind.Pointer))]
    [InlineData(WM.WM_LBUTTONUP, nameof(WorkKind.Pointer))]
    [InlineData(WM.WM_MOUSEWHEEL, nameof(WorkKind.Pointer))]
    [InlineData(WM.WM_MOUSELEAVE, nameof(WorkKind.Pointer))]
    [InlineData(WM.WM_NCLBUTTONUP, nameof(WorkKind.Pointer))]
    [InlineData(WM.WM_POINTERUPDATE, nameof(WorkKind.Pointer))]
    [InlineData(WM.WM_KEYDOWN, nameof(WorkKind.Key))]
    [InlineData(WM.WM_SYSKEYUP, nameof(WorkKind.Key))]
    [InlineData(WM.WM_CHAR, nameof(WorkKind.Text))]
    [InlineData(WM.WM_GETOBJECT, nameof(WorkKind.Accessibility))]
    [InlineData(Win32Window.WmAccessKitAction, nameof(WorkKind.Accessibility))]
    [InlineData(WM.WM_SIZE, nameof(WorkKind.Window))]
    [InlineData(WM.WM_CLOSE, nameof(WorkKind.Window))]
    [InlineData(WM.WM_SETTINGCHANGE, nameof(WorkKind.Window))]
    public void WorkKindOf_IsWhatTheMessageBrings(uint message, string kind) => Assert.Equal(kind, Win32Window.WorkKindOf(message).ToString());

    private static IEnumerable<string> Of(string type, params string[] methods) => methods.Select(method => type + "." + method);

    // Whether the IL has a call (0x28) of UiWork.Begin. A byte that only looks like the opcode gives a token that resolves to nothing,
    // or to something else.
    private static bool BeginsRun(MethodInfo method)
    {
        byte[] il = method.GetMethodBody()!.GetILAsByteArray()!;
        for (int i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != 0x28)
            {
                continue;
            }

            try
            {
                if (
                    method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1)) is { Name: nameof(UiWork.Begin) } called
                    && called.DeclaringType == typeof(UiWork)
                )
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                // No token of a method.
            }
        }

        return false;
    }
}
