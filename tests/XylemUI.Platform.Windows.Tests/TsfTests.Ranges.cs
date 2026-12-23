using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

/// <content>
/// The ranges, the lengths, and the pointers the manager gives the document (Issue #1176): what the documentation of
/// <c>ITextStoreACP</c> and <c>ITextStoreACP2</c> refuses is refused, and the field is not asked.
/// </content>
public sealed unsafe partial class TsfTests
{
    private const int InvalidPosition = unchecked((int)0x80040200);
    private const uint NoQuery = 0x1; // TS_IAS_NOQUERY

    /// <summary>
    /// A range outside the text is refused by each call that takes one, and the field is not changed.
    /// </summary>
    /// <param name="start">The range's start.</param>
    /// <param name="end">Its end.</param>
    /// <remarks>
    /// Preconditions:
    /// - A document of a laid out field holding "abcdef" with the caret at 6, in a read-write lock.
    ///
    /// Steps:
    /// - Read the text, the box, set the selection, and set "x" at the range: past the end, before the start, and with its end before
    ///   its start.
    ///
    /// Expected:
    /// - <c>TS_E_INVALIDPOS</c> four times; the field took nothing, and the caret is at 6.
    /// </remarks>
    [Theory]
    [InlineData(2, 7)]
    [InlineData(7, 7)]
    [InlineData(-1, 2)]
    [InlineData(4, 2)]
    [InlineData(4, -2)]
    public void Ranges_OutsideTheText_AreRefused(int start, int end) =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abcdef") { Selection = TextSelection.Collapsed(6), Box = new Rect(0, 0, 1, 1) };
            int[] results = InLock(client, document =>
            {
                var selection = new TS_SELECTION_ACP { acpStart = start, acpEnd = end };
                RECT bounds;
                BOOL clipped;
                TS_TEXTCHANGE change;
                char x = 'x';
                return
                [
                    ReadText(document, start, end, out _),
                    document.GetTextExt(start, end, &bounds, &clipped),
                    document.SetSelection(1, &selection),
                    document.SetText(start, end, &x, 1, &change),
                ];
            });

            Assert.Equal([InvalidPosition, InvalidPosition, InvalidPosition, InvalidPosition], results);
            Assert.Empty(client.Calls);
            Assert.Equal(TextSelection.Collapsed(6), client.Selection);
        });

    /// <summary>
    /// A buffer said to be longer than an <see cref="int"/> holds takes the whole text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abcdef", in a lock.
    ///
    /// Steps:
    /// - Read the text from 1 with a buffer of <see cref="uint.MaxValue"/> characters (the memory given holds the text).
    ///
    /// Expected:
    /// - "bcdef", and the next position is 6.
    /// </remarks>
    [Fact]
    public void GetText_ABufferLongerThanAnInt_TakesTheText() =>
        ui.Invoke(() =>
        {
            string read = string.Empty;
            int next = 0;
            int[] results = InLock(new FakeClient("abcdef"), document =>
            {
                char* buffer = stackalloc char[8];
                uint count;
                uint runs;
                int after;
                int result = document.GetText(1, -1, buffer, uint.MaxValue, &count, null, 0, &runs, &after);
                (read, next) = (new string(buffer, 0, (int)count), after);
                return [result];
            });

            Assert.Equal([S.S_OK], results);
            Assert.Equal(("bcdef", 6), (read, next));
        });

    /// <summary>
    /// A null pointer where the documentation asks for one that is not is refused, before anything is read or written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a laid out field holding "abcdef", in a read-write lock.
    ///
    /// Steps:
    /// - Read the text with no place for the count, the runs' count, the next position, the characters asked for, and the runs asked
    ///   for; read and set the selection, read the box, set and insert text, ask where an insertion goes, and ask for the length, the
    ///   client area, the status, the position at a point, the attributes, and a lock, each with a null.
    ///
    /// Expected:
    /// - <c>E_INVALIDARG</c> each time, and the field took nothing.
    /// </remarks>
    [Fact]
    public void Pointers_ThatMayNotBeNull_AreRefused() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abcdef") { Box = new Rect(0, 0, 1, 1) };
            int[] results = InLock(client, document =>
            {
                char* buffer = stackalloc char[8];
                uint count;
                uint runs;
                int next;
                int start;
                TS_SELECTION_ACP selection;
                RECT bounds;
                BOOL clipped;
                TS_TEXTCHANGE change;
                return
                [
                    document.GetText(0, -1, buffer, 8, null, null, 0, &runs, &next),
                    document.GetText(0, -1, buffer, 8, &count, null, 0, null, &next),
                    document.GetText(0, -1, buffer, 8, &count, null, 0, &runs, null),
                    document.GetText(0, -1, null, 8, &count, null, 0, &runs, &next),
                    document.GetText(0, -1, buffer, 8, &count, null, 1, &runs, &next),
                    document.GetSelection(1, null, &count),
                    document.GetSelection(1, &selection, null),
                    document.SetSelection(1, null),
                    document.GetTextExt(0, 1, null, &clipped),
                    document.GetTextExt(0, 1, &bounds, null),
                    document.SetText(0, 1, null, 1, &change),
                    document.InsertTextAtSelection(0, null, 1, &start, &next, &change),
                    document.InsertTextAtSelection(0x2, null, 0, null, &next, null),
                    document.GetEndAcp(null),
                    document.GetScreenExt(null),
                    document.GetStatus(null),
                    document.GetAcpFromPoint(null, &next),
                    document.RetrieveRequestedAttrs(0, null, null),
                    document.RequestLock(0x2, null),
                ];
            });

            Assert.All(results, static result => Assert.Equal(E.E_INVALIDARG, result));
            Assert.Empty(client.Calls);
        });

    /// <summary>
    /// A text longer than the document can hold is refused: its length does not become a negative one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abcdef", in a read-write lock.
    ///
    /// Steps:
    /// - Set and insert a text said to be <see cref="uint.MaxValue"/> and <see cref="int.MaxValue"/> characters long.
    ///
    /// Expected:
    /// - <c>E_INVALIDARG</c> each time, and the field took nothing.
    /// </remarks>
    [Fact]
    public void Text_LongerThanADocumentHolds_IsRefused() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abcdef");
            int[] results = InLock(client, document =>
            {
                char x = 'x';
                int start;
                int end;
                TS_TEXTCHANGE change;
                return
                [
                    document.SetText(1, 1, &x, uint.MaxValue, &change),
                    document.SetText(1, 1, &x, int.MaxValue, &change),
                    document.InsertTextAtSelection(0, &x, uint.MaxValue, &start, &end, &change),
                    document.InsertTextAtSelection(0, &x, int.MaxValue, &start, &end, &change),
                ];
            });

            Assert.All(results, static result => Assert.Equal(E.E_INVALIDARG, result));
            Assert.Empty(client.Calls);
        });

    /// <summary>
    /// An insertion with <c>TS_IAS_NOQUERY</c> has no place for the inserted range, and the text goes in; so does an empty text with no
    /// characters, which deletes the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abcdef" with "cd" selected, in a read-write lock.
    ///
    /// Steps:
    /// - Insert "x" with the flag and null for the start and the end; then set 0 to 1 to a null text of length 0.
    ///
    /// Expected:
    /// - <c>S_OK</c> twice; the field took "x" at 2 to 4, whose change is 2, 4, 3, then the deletion of 0 to 1.
    /// </remarks>
    [Fact]
    public void Insert_WithNoQuery_NeedsNoPlaceForTheRange() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abcdef") { Selection = new TextSelection(2, 4) };
            (int, int, int) told = default;
            int[] results = InLock(client, document =>
            {
                char x = 'x';
                TS_TEXTCHANGE change;
                int inserted = document.InsertTextAtSelection(NoQuery, &x, 1, null, null, &change);
                told = (change.acpStart, change.acpOldEnd, change.acpNewEnd);
                return [inserted, document.SetText(0, 1, null, 0, null)];
            });

            Assert.Equal([S.S_OK, S.S_OK], results);
            Assert.Equal((2, 4, 3), told);
            Assert.Equal(["replace 2 4 x", "replace 0 1 "], client.Calls);
        });

    /// <summary>
    /// A composition whose range is not inside the field's text, as the manager's copy may give it after the text got shorter, is not
    /// written to the field when an edit ends.
    /// </summary>
    /// <param name="start">Where the composition starts for the manager.</param>
    /// <param name="length">Its length.</param>
    /// <param name="told">Whether the field takes it.</param>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abcdef", composing, whose view gives a range of its own.
    ///
    /// Steps:
    /// - End an edit.
    ///
    /// Expected:
    /// - The field takes "bcd" at 1 to 4 for a range inside the text, and nothing for one that ends past it, starts before it, or has a
    ///   negative length. The view's range has the references it had.
    /// </remarks>
    [Theory]
    [InlineData(1, 3, true)]
    [InlineData(4, 3, false)]
    [InlineData(-1, 2, false)]
    [InlineData(2, -1, false)]
    [InlineData(2, int.MaxValue, false)]
    public void EndEdit_ACompositionOutsideTheText_IsNotWritten(int start, int length, bool told) =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abcdef");
            (TsfDocument document, _) = Make(client);
            GivenRange* range = GivenRange.Create(start, length);
            _ = document.StartComposition((ITfCompositionView*)range);
            int references;
            try
            {
                document.EndEdit(null, 0);
            }
            finally
            {
                document.Close();
                references = range->References;
                NativeMemory.Free(range);
            }

            Assert.Equal(told ? ["compose 1 4 bcd"] : [], client.Calls);
            Assert.Equal(1, references);
        });

    /// <summary>
    /// The part of an attribute's range inside the composition is found for any numbers the manager gives.
    /// </summary>
    /// <param name="at">The range's start.</param>
    /// <param name="count">Its length.</param>
    /// <param name="from">The part's start in the composition.</param>
    /// <param name="to">Its end.</param>
    /// <remarks>
    /// Preconditions:
    /// - A composition of 5 characters at 10.
    ///
    /// Steps:
    /// - Cut a range inside it, one over both its ends, one whose end is past the largest <see cref="int"/>, one far before it, and one
    ///   of a negative length.
    ///
    /// Expected:
    /// - The part inside it; an empty part for the last two.
    /// </remarks>
    [Theory]
    [InlineData(11, 2, 1, 3)]
    [InlineData(5, 100, 0, 5)]
    [InlineData(12, int.MaxValue, 2, 5)]
    [InlineData(int.MinValue, 1, 0, 0)]
    [InlineData(12, -1, 2, 2)]
    public void AttributeRange_OfAnyNumbers_IsCutToTheComposition(int at, int count, int from, int to) =>
        Assert.Equal((from, to), TsfAttributes.Inside(at, count, 10, 5));

    // What the calls answer in a read-write lock of a document of the client.
    private static int[] InLock(FakeClient client, Func<TsfDocument, int[]> calls)
    {
        (TsfDocument document, FakeSink sink) = Make(client);
        int[] results = [];
        sink.Granted = _ => results = calls(document);
        int session;
        _ = document.RequestLock(ReadWrite | Sync, &session);
        return results;
    }

    // A composition's view and its range in one object: ITfCompositionView::GetRange gives the object, which is an ITfRangeACP of a
    // fixed extent. Only the methods the document calls are in the tables.
    private struct GivenRange
    {
        private static readonly void** Table = CreateTable();

        private void** _table;
        private int _start;
        private int _length;

        public int References;

        public static GivenRange* Create(int start, int length)
        {
            var given = (GivenRange*)NativeMemory.AllocZeroed((nuint)sizeof(GivenRange));
            given->_table = Table;
            given->_start = start;
            given->_length = length;
            given->References = 1;
            return given;
        }

        private static void** CreateTable()
        {
            // ITfCompositionView's GetRange is the fifth method; ITfRangeACP's GetExtent comes after IUnknown's three and ITfRange's 22
            // (msctf.h).
            void** table = (void**)NativeMemory.AllocZeroed((nuint)(27 * sizeof(void*)));
            table[0] = (delegate* unmanaged<GivenRange*, Guid*, void**, int>)&QueryInterface;
            table[1] = (delegate* unmanaged<GivenRange*, uint>)&AddRef;
            table[2] = (delegate* unmanaged<GivenRange*, uint>)&Release;
            table[4] = (delegate* unmanaged<GivenRange*, ITfRange**, int>)&GetRange;
            table[25] = (delegate* unmanaged<GivenRange*, int*, int*, int>)&GetExtent;
            return table;
        }

        [UnmanagedCallersOnly]
        private static int QueryInterface(GivenRange* self, Guid* iid, void** result)
        {
            *result = null;
            if (*iid != __uuidof<ITfRangeACP>())
            {
                return E.E_NOINTERFACE;
            }

            self->References++;
            *result = self;
            return S.S_OK;
        }

        [UnmanagedCallersOnly]
        private static uint AddRef(GivenRange* self) => (uint)++self->References;

        [UnmanagedCallersOnly]
        private static uint Release(GivenRange* self) => (uint)--self->References;

        [UnmanagedCallersOnly]
        private static int GetRange(GivenRange* self, ITfRange** range)
        {
            self->References++;
            *range = (ITfRange*)self;
            return S.S_OK;
        }

        [UnmanagedCallersOnly]
        private static int GetExtent(GivenRange* self, int* start, int* length)
        {
            (*start, *length) = (self->_start, self->_length);
            return S.S_OK;
        }
    }
}
