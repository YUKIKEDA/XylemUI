using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The <c>IFileDialogEvents</c> a file dialog is advised of (design §6.0.3): its first <c>OnFolderChange</c> tells the dialog's
/// thread that a <c>Close</c> takes effect from then (<see cref="Win32FileDialog.FolderChanged"/>). The other events keep the
/// dialog's own behavior.
/// </summary>
/// <remarks>
/// One object for each dialog, made on its thread and freed at its last <c>Release</c>; the count is changed with
/// <see cref="Interlocked"/>, as the interface's page asks of a thread-safe count. The callbacks run on the dialog's thread, call
/// nothing that can throw, and so have no <c>catch</c> (.cursor/rules/interop.mdc).
/// </remarks>
internal unsafe struct FileDialogEvents
{
    private static readonly void** Table = CreateTable();

    private void** _vtable;
    private uint _references;

    /// <summary>
    /// Makes an object with one reference, the caller's.
    /// </summary>
    /// <returns>The object.</returns>
    public static FileDialogEvents* Create()
    {
        var events = (FileDialogEvents*)NativeMemory.Alloc((nuint)sizeof(FileDialogEvents));
        events->_vtable = Table;
        events->_references = 1;
        return events;
    }

    // The order of IFileDialogEvents: IUnknown, then OnFileOk, OnFolderChanging, OnFolderChange, OnSelectionChange,
    // OnShareViolation, OnTypeChange, OnOverwrite. One table for the process, never freed.
    private static void** CreateTable()
    {
        void** table = (void**)NativeMemory.Alloc((nuint)(10 * sizeof(void*)));
        table[0] = (delegate* unmanaged<FileDialogEvents*, Guid*, void**, int>)&QueryInterface;
        table[1] = (delegate* unmanaged<FileDialogEvents*, uint>)&AddRef;
        table[2] = (delegate* unmanaged<FileDialogEvents*, uint>)&Release;
        table[3] = (delegate* unmanaged<FileDialogEvents*, IFileDialog*, int>)&Accept;
        table[4] = (delegate* unmanaged<FileDialogEvents*, IFileDialog*, IShellItem*, int>)&FolderChanging;
        table[5] = (delegate* unmanaged<FileDialogEvents*, IFileDialog*, int>)&FolderChange;
        table[6] = (delegate* unmanaged<FileDialogEvents*, IFileDialog*, int>)&Accept;
        table[7] = (delegate* unmanaged<FileDialogEvents*, IFileDialog*, IShellItem*, int*, int>)&Default;
        table[8] = (delegate* unmanaged<FileDialogEvents*, IFileDialog*, int>)&Accept;
        table[9] = (delegate* unmanaged<FileDialogEvents*, IFileDialog*, IShellItem*, int*, int>)&Default;
        return table;
    }

    [UnmanagedCallersOnly]
    private static int QueryInterface(FileDialogEvents* self, Guid* iid, void** result)
    {
        if (*iid == IID.IID_IUnknown || *iid == IID.IID_IFileDialogEvents)
        {
            _ = Interlocked.Increment(ref self->_references);
            *result = self;
            return S.S_OK;
        }

        *result = null;
        return E.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly]
    private static uint AddRef(FileDialogEvents* self) => Interlocked.Increment(ref self->_references);

    [UnmanagedCallersOnly]
    private static uint Release(FileDialogEvents* self)
    {
        uint left = Interlocked.Decrement(ref self->_references);
        if (left == 0)
        {
            NativeMemory.Free(self);
        }

        return left;
    }

    // OnFileOk, OnSelectionChange, and OnTypeChange: S_OK lets the dialog go on as it would.
    [UnmanagedCallersOnly]
    private static int Accept(FileDialogEvents* self, IFileDialog* dialog) => S.S_OK;

    [UnmanagedCallersOnly]
    private static int FolderChanging(FileDialogEvents* self, IFileDialog* dialog, IShellItem* folder) => S.S_OK;

    [UnmanagedCallersOnly]
    private static int FolderChange(FileDialogEvents* self, IFileDialog* dialog)
    {
        Win32FileDialog.FolderChanged();
        return S.S_OK;
    }

    // OnShareViolation and OnOverwrite: E_NOTIMPL keeps the dialog's own answer (the question whether to replace the file).
    [UnmanagedCallersOnly]
    private static int Default(FileDialogEvents* self, IFileDialog* dialog, IShellItem* item, int* response) => E.E_NOTIMPL;
}
