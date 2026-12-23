using TerraFX.Interop.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The objects of the text input and of drag and drop that Windows calls through their tables of functions, called here the same way.
// An exception that leaves such a function ends the process, so a null it may not take is refused before it is read or written
// (Issue #1176).
public sealed unsafe class ComCallbackTests
{
    /// <summary>
    /// The text store refuses null pointers in the functions that answer without its document, and in the start of a composition.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text store of no document.
    ///
    /// Steps:
    /// - Call <c>QueryInterface</c> with no place for the object and with no interface, <c>QueryInsert</c>, <c>QueryInsertEmbedded</c>,
    ///   <c>FindNextAttrTransition</c>, <c>GetActiveView</c>, and, on its composition sink, <c>OnStartComposition</c>, each with a null.
    ///
    /// Expected:
    /// - <c>E_POINTER</c> from <c>QueryInterface</c>, and <c>E_INVALIDARG</c> from the others.
    /// </remarks>
    [Fact]
    public void TextStore_NullPointers_AreRefused()
    {
        ITextStoreACP2* store = TsfTextStore.Create(0);
        try
        {
            void** table = *(void***)store;
            Guid unknown = IID.IID_IUnknown;
            Guid sinkId = IID.IID_ITfContextOwnerCompositionSink;
            void* sink;
            int value;
            Assert.Equal(S.S_OK, ((delegate* unmanaged<void*, Guid*, void**, int>)table[0])(store, &sinkId, &sink));
            int[] results =
            [
                ((delegate* unmanaged<void*, Guid*, void**, int>)table[0])(store, &unknown, null),
                ((delegate* unmanaged<void*, Guid*, void**, int>)table[0])(store, null, &sink),
                ((delegate* unmanaged<void*, int, int, uint, int*, int*, int>)table[7])(store, 0, 0, 0, null, &value),
                ((delegate* unmanaged<void*, Guid*, void*, int*, int>)table[14])(store, null, null, null),
                ((delegate* unmanaged<void*, int, int, uint, Guid*, uint, int*, int*, int*, int>)table[21])(
                    store,
                    0,
                    0,
                    0,
                    null,
                    0,
                    null,
                    &value,
                    &value
                ),
                ((delegate* unmanaged<void*, uint*, int>)table[24])(store, null),
                ((delegate* unmanaged<void*, void*, BOOL*, int>)(*(void***)sink)[3])(sink, null, null),
            ];
            _ = ((IUnknown*)sink)->Release();

            Assert.Equal([E.E_POINTER, E.E_POINTER, .. Enumerable.Repeat(E.E_INVALIDARG, 5)], results);
        }
        finally
        {
            TsfTextStore.Release(store);
        }
    }

    /// <summary>
    /// The sink of edits and the input scope refuse null pointers.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A sink of no document, and the input scope of a text field.
    ///
    /// Steps:
    /// - Call <c>QueryInterface</c> of both with no place for the object; <c>GetInputScopes</c>, <c>GetPhrase</c>, and
    ///   <c>GetRegularExpression</c> with a null. Advise a document with no sink.
    ///
    /// Expected:
    /// - <c>E_POINTER</c> from <c>QueryInterface</c>, and <c>E_INVALIDARG</c> from the others.
    /// </remarks>
    [Fact]
    public void EditSinkAndInputScope_NullPointers_AreRefused()
    {
        ITfTextEditSink* sink = TsfEditSink.Create(0);
        IUnknown* scope = TsfInputScope.Create(TextInputKind.Text);
        try
        {
            void** table = *(void***)scope;
            Guid unknown = IID.IID_IUnknown;
            uint count;
            void* value;
            int[] results =
            [
                ((delegate* unmanaged<void*, Guid*, void**, int>)(*(void***)sink)[0])(sink, &unknown, null),
                ((delegate* unmanaged<void*, Guid*, void**, int>)table[0])(scope, &unknown, null),
                ((delegate* unmanaged<void*, void**, uint*, int>)table[3])(scope, &value, null),
                ((delegate* unmanaged<void*, void**, uint*, int>)table[4])(scope, null, &count),
                ((delegate* unmanaged<void*, void**, int>)table[5])(scope, null),
            ];

            Assert.Equal([E.E_POINTER, E.E_POINTER, .. Enumerable.Repeat(E.E_INVALIDARG, 3)], results);
        }
        finally
        {
            TsfEditSink.Release(sink);
            _ = scope->Release();
        }
    }

    /// <summary>
    /// The drop target and the drop source refuse null pointers.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A drop target of no window, and a drop source.
    ///
    /// Steps:
    /// - Call <c>QueryInterface</c> of both with no place for the object; <c>DragEnter</c>, <c>DragOver</c>, and <c>Drop</c> with no
    ///   place for the effect, and <c>DragEnter</c> with no data object.
    ///
    /// Expected:
    /// - <c>E_POINTER</c> from <c>QueryInterface</c>, and <c>E_INVALIDARG</c> from the others.
    /// </remarks>
    [Fact]
    public void DropTargetAndSource_NullPointers_AreRefused()
    {
        OleDropTarget* target = OleDropTarget.Create(0);
        OleDropSource* source = OleDropSource.Create();
        try
        {
            void** table = *(void***)target;
            Guid unknown = IID.IID_IUnknown;
            uint effect = 1;
            int data;
            int[] results =
            [
                ((delegate* unmanaged<void*, Guid*, void**, int>)table[0])(target, &unknown, null),
                ((delegate* unmanaged<void*, Guid*, void**, int>)(*(void***)source)[0])(source, &unknown, null),
                ((delegate* unmanaged<void*, void*, uint, POINTL, uint*, int>)table[3])(target, &data, 0, default, null),
                ((delegate* unmanaged<void*, void*, uint, POINTL, uint*, int>)table[3])(target, null, 0, default, &effect),
                ((delegate* unmanaged<void*, uint, POINTL, uint*, int>)table[4])(target, 0, default, null),
                ((delegate* unmanaged<void*, void*, uint, POINTL, uint*, int>)table[6])(target, &data, 0, default, null),
            ];

            Assert.Equal([E.E_POINTER, E.E_POINTER, .. Enumerable.Repeat(E.E_INVALIDARG, 4)], results);
        }
        finally
        {
            OleDropTarget.Release(target);
            OleDropSource.Release(source);
        }
    }
}
