using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.TestSupport;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// OLE's drag and drop of a window (row DD1, design §7, "Drag and drop"): the shell's data object with the files and the text, the
// window's drop target, and the drop source's answers.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class OleDragDropTests(UiThreadFixture ui)
{
    /// <summary>
    /// A data object made of files and text gives back the files as <see cref="DroppedFiles"/> (<c>CF_HDROP</c> first), text alone as
    /// <see cref="DroppedText"/>; with neither, none is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The UI thread, in a single-threaded apartment.
    ///
    /// Steps:
    /// - Make data objects of two paths (one with a space) and a text; of the text alone; of nothing; read each back.
    ///
    /// Expected:
    /// - The two paths; the text; no data object for nothing.
    /// </remarks>
    [Fact]
    public void DataObject_RoundTripsFilesAndText() =>
        ui.Invoke(() =>
        {
            object? files = Read(new ExternalDragData([@"C:\a b\x.txt", @"D:\y"], "text"));
            object? text = Read(new ExternalDragData(null, "日本語 and text"));
            IDataObject* none = Win32Window.CreateDataObject(new ExternalDragData(null, null));

            Assert.Equal([@"C:\a b\x.txt", @"D:\y"], Assert.IsType<DroppedFiles>(files).Paths);
            Assert.Equal("日本語 and text", Assert.IsType<DroppedText>(text).Text);
            Assert.True(none is null);
        });

    /// <summary>
    /// A dropped text whose source wrote no null after it ends with its memory block: nothing after the block is read
    /// (Issue #1175).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A block of 16 bytes full of "x", made 6 bytes long, so that "x"s are left after its end; given as <c>CF_UNICODETEXT</c>.
    ///
    /// Steps:
    /// - Read the dropped value.
    ///
    /// Expected:
    /// - "xxx".
    /// </remarks>
    [Fact]
    public void ReadDropped_TextWithNoNull_EndsWithItsBlock()
    {
        HGLOBAL block = Block("xxxxxxxx", bytes: 6);
        try
        {
            Assert.Equal("xxx", Assert.IsType<DroppedText>(ReadGiven(CF.CF_UNICODETEXT, TYMED.TYMED_HGLOBAL, block)).Text);
        }
        finally
        {
            _ = GlobalFree(block);
        }
    }

    /// <summary>
    /// A source that says it gives files or text and gives no memory block, or a medium of another kind than the one asked for, drops
    /// nothing (Issue #1175).
    /// </summary>
    /// <param name="format">The clipboard format the source has.</param>
    /// <param name="block">Whether it gives a block: the medium is then marked as none, not as global memory.</param>
    /// <remarks>
    /// Preconditions:
    /// - A data object of <c>CF_HDROP</c> or <c>CF_UNICODETEXT</c> whose medium is global memory with no handle, or a block with a
    ///   valid value of the format, marked <c>TYMED_NULL</c>.
    ///
    /// Steps:
    /// - Read the dropped value.
    ///
    /// Expected:
    /// - None.
    /// </remarks>
    [Theory]
    [InlineData(CF.CF_HDROP, false)]
    [InlineData(CF.CF_HDROP, true)]
    [InlineData(CF.CF_UNICODETEXT, false)]
    [InlineData(CF.CF_UNICODETEXT, true)]
    public void ReadDropped_NoBlockOrAnotherMedium_GivesNothing(int format, bool block)
    {
        string value = format == CF.CF_HDROP ? new string(MemoryMarshal.Cast<byte, char>(Win32Window.DropFiles([@"C:\x"]).AsSpan())) : "text\0";
        HGLOBAL memory = block ? Block(value, value.Length * sizeof(char)) : HGLOBAL.NULL;
        try
        {
            Assert.Null(ReadGiven((ushort)format, block ? TYMED.TYMED_NULL : TYMED.TYMED_HGLOBAL, memory));
        }
        finally
        {
            _ = GlobalFree(memory);
        }
    }

    /// <summary>
    /// Dropped files whose source wrote no null after the last path end with their memory block (Issue #1175).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A <c>CF_HDROP</c> of one path whose block ends in the middle of the path, the rest of the path left after its end.
    ///
    /// Steps:
    /// - Read the dropped value.
    ///
    /// Expected:
    /// - No path has a character from after the block.
    /// </remarks>
    [Fact]
    public void ReadDropped_FilesWithNoNull_EndWithTheirBlock()
    {
        byte[] files = Win32Window.DropFiles([@"C:\abcdefghijklmnopqrstuvwxyz"]);
        string value = new(MemoryMarshal.Cast<byte, char>(files.AsSpan()));
        HGLOBAL block = Block(value, bytes: files.Length - (12 * sizeof(char)));
        try
        {
            object? dropped = ReadGiven(CF.CF_HDROP, TYMED.TYMED_HGLOBAL, block);

            Assert.DoesNotContain((dropped as DroppedFiles)?.Paths ?? [], static path => path.Contains('z', StringComparison.Ordinal));
        }
        finally
        {
            _ = GlobalFree(block);
        }
    }

    /// <summary>
    /// The window's drop target hands a drag from the OS to the input: the value read from the data object, the point in the client
    /// area, the effects allowed, and the modifiers of the key state; the effect the input chose comes back, limited to the allowed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window whose drops go to a recorder that answers Link to every call.
    ///
    /// Steps:
    /// - Enter with a data object of one path at the client point (10, 20) with Control held and Copy and Move allowed; move to
    ///   (11, 20); leave; enter again and drop at (12, 20).
    ///
    /// Expected:
    /// - The recorder's calls: an enter of the path at (10, 20) with Copy and Move and Control, a move to (11, 20), a leave, an enter,
    ///   a drop at (12, 20). Each effect returned is 0, since Link is not allowed.
    /// </remarks>
    [Fact]
    public void DropTarget_HandsTheDragToTheInput() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("drop", 200, 100);
            var recorder = new Recorder();
            window.ExternalDrops = recorder;
            IDataObject* data = Win32Window.CreateDataObject(new ExternalDragData([@"C:\x"], null));
            try
            {
                uint allowed = (uint)(DragEffects.Copy | DragEffects.Move);
                var effects = new List<uint>
                {
                    window.DropEnter(data, Ole.Control, Screen(window, 10, 20), allowed),
                    window.DropOver(Ole.Control, Screen(window, 11, 20), allowed),
                };
                window.DropLeave();
                effects.Add(window.DropEnter(data, 0, Screen(window, 12, 20), allowed));
                effects.Add(window.DropDrop(data, 0, Screen(window, 12, 20), allowed));

                Assert.Equal(
                    [@"enter C:\x 10 20 Copy, Move Control", "over 11 20 Control", "leave", @"enter C:\x 12 20 Copy, Move None", "drop 12 20 None"],
                    recorder.Calls
                );
                Assert.Equal([0u, 0u, 0u, 0u], effects);
            }
            finally
            {
                Com.Release(ref data);
            }
        });

    /// <summary>
    /// Over a native view the window gives the OS's drag to the view, with the data object and the key state, and the input has no drag of
    /// the app there: the input's drag starts when the point first leaves the view, and ends when it comes over the view again (design
    /// §5.0.6, "OS からのドロップ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose input has a view from x = 100 on, which answers Copy; elsewhere it answers Link, which is not allowed.
    /// - A data object of one file; Copy and Move allowed.
    ///
    /// Steps:
    /// - Enter at (120, 20) with Control; move to (10, 20); move to (130, 20); drop at (130, 20).
    /// - A second drag: enter at (10, 20); drop at (10, 20).
    ///
    /// Expected:
    /// - The view has the enter with the data and the key state; the input's drag enters at (10, 20); the view has the move and the input's
    ///   drag leaves; the view has the drop, and the input none.
    /// - Of the second drag, the input has the enter and the drop, and the view nothing.
    /// - The effects: Copy, none, Copy, Copy; none, none.
    /// </remarks>
    [Fact]
    public void DropTarget_GivesTheDragOverANativeViewToTheView() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("drop", 200, 100);
            var recorder = new Recorder { ViewFrom = 100 };
            window.ExternalDrops = recorder;
            IDataObject* data = Win32Window.CreateDataObject(new ExternalDragData([@"C:\x"], null));
            try
            {
                uint allowed = (uint)(DragEffects.Copy | DragEffects.Move);
                uint[] effects =
                [
                    window.DropEnter(data, Ole.Control, Screen(window, 120, 20), allowed),
                    window.DropOver(0, Screen(window, 10, 20), allowed),
                    window.DropOver(0, Screen(window, 130, 20), allowed),
                    window.DropDrop(data, 0, Screen(window, 130, 20), allowed),
                    window.DropEnter(data, 0, Screen(window, 10, 20), allowed),
                    window.DropDrop(data, 0, Screen(window, 10, 20), allowed),
                ];

                Assert.Equal(
                    [
                        $"view Over 120 20 data {Ole.Control}",
                        @"enter C:\x 10 20 Copy, Move None",
                        "view Over 130 20 data 0",
                        "leave",
                        "view Drop 130 20 data 0",
                        @"enter C:\x 10 20 Copy, Move None",
                        "drop 10 20 None",
                    ],
                    recorder.Calls
                );
                Assert.Equal([(uint)DragEffects.Copy, 0u, (uint)DragEffects.Copy, (uint)DragEffects.Copy, 0u, 0u], effects);
            }
            finally
            {
                Com.Release(ref data);
            }
        });

    /// <summary>
    /// The drop source cancels on Esc, drops once the left button is up, and goes on while it is down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Ask with Esc and the left button down; with no button; with the left button down.
    ///
    /// Expected:
    /// - <c>DRAGDROP_S_CANCEL</c>, <c>DRAGDROP_S_DROP</c>, <c>S_OK</c>.
    /// </remarks>
    [Fact]
    public void DropSource_CancelsOnEsc_DropsOnTheRelease() =>
        Assert.Equal(
            [Ole.DragDropCancel, Ole.DragDropDrop, S.S_OK],
            [OleDropSource.Continue(true, Ole.LeftButton), OleDropSource.Continue(false, 0), OleDropSource.Continue(false, Ole.LeftButton)]
        );

    // Global memory holding the text, then made smaller in place, so that the rest of the text is left after its end.
    private static HGLOBAL Block(string text, int bytes)
    {
        HGLOBAL block = GlobalAlloc(GMEM.GMEM_MOVEABLE, (nuint)(text.Length * sizeof(char)));
        Assert.True(block != HGLOBAL.NULL);
        text.CopyTo(new Span<char>(GlobalLock(block), text.Length));
        _ = GlobalUnlock(block);
        if (bytes < text.Length * sizeof(char))
        {
            block = GlobalReAlloc(block, (nuint)bytes, GMEM.GMEM_MOVEABLE);
            Assert.Equal((nuint)bytes, GlobalSize(block));
        }

        return block;
    }

    // What the window reads from a data object of one format that gives this medium, as another process's may.
    private static object? ReadGiven(ushort format, TYMED kind, HGLOBAL block)
    {
        GivenData* given = GivenData.Create(format, kind, block);
        try
        {
            return Win32Window.ReadDropped((IDataObject*)given);
        }
        finally
        {
            Assert.Equal(1, given->References);
            NativeMemory.Free(given);
        }
    }

    private static object? Read(ExternalDragData data)
    {
        IDataObject* made = Win32Window.CreateDataObject(data);
        Assert.True(made is not null);
        try
        {
            return Win32Window.ReadDropped(made);
        }
        finally
        {
            Com.Release(ref made);
        }
    }

    private static POINTL Screen(Win32Window window, int x, int y)
    {
        var point = new POINT { x = x, y = y };
        _ = ClientToScreen((HWND)window.Handle, &point);
        return new POINTL { x = point.x, y = point.y };
    }

    // Records each call of a drop target and answers Link.
    private sealed class Recorder : IExternalDropTarget
    {
        public List<string> Calls { get; } = [];

        public DragEffects DropEnter(object value, int x, int y, DragEffects allowed, KeyModifiers modifiers)
        {
            Calls.Add($"enter {string.Join('|', ((DroppedFiles)value).Paths)} {x} {y} {allowed} {modifiers}");
            return DragEffects.Link;
        }

        public DragEffects DropReturn(int x, int y, KeyModifiers modifiers)
        {
            Calls.Add($"return {x} {y} {modifiers}");
            return DragEffects.Move;
        }

        public DragEffects DropOver(int x, int y, KeyModifiers modifiers)
        {
            Calls.Add($"over {x} {y} {modifiers}");
            return DragEffects.Link;
        }

        public void DropLeave() => Calls.Add("leave");

        public DragEffects Drop(int x, int y, KeyModifiers modifiers)
        {
            Calls.Add($"drop {x} {y} {modifiers}");
            return DragEffects.Link;
        }

        // Where a native view begins: the points from this x on are over one, which answers Copy.
        public int ViewFrom { get; init; } = int.MaxValue;

        public DragEffects? DropOnNativeView(NativeViewDropKind kind, nint data, int keyState, int x, int y, DragEffects allowed)
        {
            if (kind == NativeViewDropKind.Leave ? ViewFrom == int.MaxValue : x < ViewFrom)
            {
                return null;
            }

            Calls.Add($"view {kind} {x} {y} {(data != 0 ? "data" : "none")} {keyState}");
            return kind == NativeViewDropKind.Leave ? null : DragEffects.Copy;
        }
    }

    // A data object of one format whose medium is what the test says. The medium names the object as its owner (pUnkForRelease), so
    // ReleaseStgMedium gives back a reference and does not free the block. Only the methods ReadDropped calls are in the table.
    private struct GivenData
    {
        private static readonly void** Table = CreateTable();

        private void** _table;
        private ushort _format;
        private uint _kind;
        private HGLOBAL _block;

        public int References;

        public static GivenData* Create(ushort format, TYMED kind, HGLOBAL block)
        {
            var given = (GivenData*)NativeMemory.AllocZeroed((nuint)sizeof(GivenData));
            given->_table = Table;
            given->_format = format;
            given->_kind = (uint)kind;
            given->_block = block;
            given->References = 1;
            return given;
        }

        private static void** CreateTable()
        {
            void** table = (void**)NativeMemory.AllocZeroed((nuint)(12 * sizeof(void*)));
            table[1] = (delegate* unmanaged<GivenData*, uint>)&AddRef;
            table[2] = (delegate* unmanaged<GivenData*, uint>)&Release;
            table[3] = (delegate* unmanaged<GivenData*, FORMATETC*, STGMEDIUM*, int>)&GetData;
            return table;
        }

        [UnmanagedCallersOnly]
        private static uint AddRef(GivenData* self) => (uint)++self->References;

        [UnmanagedCallersOnly]
        private static uint Release(GivenData* self) => (uint)--self->References;

        [UnmanagedCallersOnly]
        private static int GetData(GivenData* self, FORMATETC* format, STGMEDIUM* medium)
        {
            if (format->cfFormat != self->_format)
            {
                return DV.DV_E_FORMATETC;
            }

            *medium = new STGMEDIUM { tymed = self->_kind, pUnkForRelease = (IUnknown*)self };
            medium->hGlobal = self->_block;
            self->References++;
            return S.S_OK;
        }
    }
}
