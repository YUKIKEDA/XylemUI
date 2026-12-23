using System.Numerics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The input method through TSF (row P02c, design §4.7): the document's calls on the field's client, its locks and the changes it
// holds while one is granted, the read-only status, the boxes for the candidate window, the display attributes as clauses, and
// the window's input method on and off. The document is called directly, as TSF calls it; the sink of the manager is a test's.
[Collection(UiThreadGroup.Name)]
public sealed unsafe partial class TsfTests(UiThreadFixture ui)
{
    private const int NoLock = unchecked((int)0x80040201);
    private const int NoLayout = unchecked((int)0x80040206);
    private const int Synchronous = unchecked((int)0x80040208);
    private const int ReadOnlyError = unchecked((int)0x80040209);
    private const int Async = 0x00040300;
    private const uint Read = 0x2;
    private const uint ReadWrite = 0x6;
    private const uint Sync = 0x1;

    /// <summary>
    /// The text, its end, and the selection are read only under a lock; under one, they are the field's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abcdef" with "cd" selected.
    ///
    /// Steps:
    /// - Read the text and the selection without a lock; then, in a read lock, read the text from 1 to 4, the whole text with -1,
    ///   the end, and the selection.
    ///
    /// Expected:
    /// - <c>TS_E_NOLOCK</c> without a lock; "bcd", "abcdef", 6, and 2 to 4 with one.
    /// </remarks>
    [Fact]
    public void Reads_UnderALock_AreTheFieldsText() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abcdef") { Selection = new TextSelection(2, 4) };
            (TsfDocument document, FakeSink sink) = Make(client);
            int noLock = ReadText(document, 0, -1, out _);

            string part = string.Empty;
            string whole = string.Empty;
            int end = 0;
            (int Start, int End) selected = default;
            sink.Granted = flags =>
            {
                _ = ReadText(document, 1, 4, out part);
                _ = ReadText(document, 0, -1, out whole);
                int length;
                _ = document.GetEndAcp(&length);
                end = length;
                TS_SELECTION_ACP selection;
                uint count;
                _ = document.GetSelection(1, &selection, &count);
                selected = (selection.acpStart, selection.acpEnd);
            };
            int session;
            _ = document.RequestLock(Read | Sync, &session);

            Assert.Equal(NoLock, noLock);
            Assert.Equal(("bcd", "abcdef", 6), (part, whole, end));
            Assert.Equal((2, 4), selected);
        });

    /// <summary>
    /// Under a read-write lock, committed text replaces its range, text being composed goes to the composition, the selection
    /// moves, and an insertion that only asks answers the selection; none of it is told back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of an empty field.
    ///
    /// Steps:
    /// - In a read-write lock: insert "ab" at the selection; ask where an insertion would go; start a composition and set "に" at
    ///   2 to 2; select 0 to 1.
    ///
    /// Expected:
    /// - The field took a replacement of 0 to 0 with "ab", then a composition of 2 to 2 with "に"; the query answered 2 to 2; the
    ///   selection is 0 to 1; the sink was told nothing.
    /// </remarks>
    [Fact]
    public void Writes_UnderAReadWriteLock_GoToTheField_AndAreNotToldBack() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient(string.Empty);
            (TsfDocument document, FakeSink sink) = Make(client);
            (int Start, int End) query = (-1, -1);
            sink.Granted = flags =>
            {
                int start;
                int end;
                TS_TEXTCHANGE change;
                fixed (char* ab = "ab")
                {
                    _ = document.InsertTextAtSelection(0, ab, 2, &start, &end, &change);
                }

                _ = document.InsertTextAtSelection(0x2, null, 0, &start, &end, null);
                query = (start, end);
                _ = document.StartComposition(null);
                fixed (char* ni = "に")
                {
                    _ = document.SetText(2, 2, ni, 1, &change);
                }

                var selection = new TS_SELECTION_ACP { acpStart = 0, acpEnd = 1 };
                _ = document.SetSelection(1, &selection);
            };
            int session;
            _ = document.RequestLock(ReadWrite | Sync, &session);

            Assert.Equal(["replace 0 0 ab", "compose 2 2 に"], client.Calls);
            Assert.Equal((2, 2), query);
            Assert.Equal(new TextSelection(0, 1), client.Selection);
            Assert.Empty(sink.Told);
        });

    /// <summary>
    /// While the manager holds a lock, a synchronous request is refused and an asynchronous one is granted after it; the changes
    /// the field tells meanwhile are told after the lock, in order (design §4.7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abc".
    ///
    /// Steps:
    /// - In a read lock: ask for a synchronous lock and an asynchronous read-write lock; the field tells a change of the text, of
    ///   the selection, and of the layout. Outside a lock, the field tells a change of the text.
    ///
    /// Expected:
    /// - <c>TS_E_SYNCHRONOUS</c> and <c>TS_S_ASYNC</c>; the locks granted are read, then read-write; the sink was told the text
    ///   change, the selection, and the layout after the locks, then the second change at once.
    /// </remarks>
    [Fact]
    public void Locks_HeldChangesAreToldAfter_AndASynchronousRequestIsRefused() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abc");
            (TsfDocument document, FakeSink sink) = Make(client);
            int syncResult = 0;
            int asyncResult = 0;
            var granted = new List<uint>();
            sink.Granted = flags =>
            {
                granted.Add(flags);
                if (granted.Count > 1)
                {
                    return;
                }

                int result;
                _ = document.RequestLock(ReadWrite | Sync, &result);
                syncResult = result;
                _ = document.RequestLock(ReadWrite, &result);
                asyncResult = result;
                document.TextChanged(0, 1, 2);
                document.SelectionChanged();
                document.LayoutChanged();
                Assert.Empty(sink.Told);
            };
            int session;
            _ = document.RequestLock(Read | Sync, &session);
            document.TextChanged(1, 1, 3);

            Assert.Equal((Synchronous, Async), (syncResult, asyncResult));
            Assert.Equal([Read, ReadWrite], granted);
            Assert.Equal(["text 0 1 2", "selection", "layout", "text 1 1 3"], sink.Told);
        });

    /// <summary>
    /// While held changes are not told yet, a synchronous request is refused and an asynchronous one is granted after they are told,
    /// so that the manager reads no text whose changes it does not know (design §4.7, Issue #1158). Once the last is being told, a
    /// request is granted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abc"; a sink that asks for a synchronous lock when it is told each change, and for an
    ///   asynchronous one when it is told the first.
    ///
    /// Steps:
    /// - In a read lock, the field tells two changes; in the lock granted while the second is told, it tells a third.
    ///
    /// Expected:
    /// - The first synchronous request is <c>TS_E_SYNCHRONOUS</c>, and the asynchronous one <c>TS_S_ASYNC</c>; the later synchronous
    ///   ones are granted. The sink was told the three changes in order, each once.
    /// </remarks>
    [Fact]
    public void HeldChanges_AManagerThatLocksWhileTold_WaitsForTheRest() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abc");
            (TsfDocument document, FakeSink sink) = Make(client);
            var results = new List<int>();
            var events = new List<string>();
            int locks = 0;
            sink.Granted = flags =>
            {
                events.Add($"lock {flags}");
                switch (++locks)
                {
                    case 1:
                        document.TextChanged(0, 0, 1);
                        document.TextChanged(1, 1, 2);
                        break;
                    case 2:
                        document.TextChanged(2, 2, 3);
                        break;
                }
            };
            sink.OnTold = told =>
            {
                events.Add(told);
                int inner;
                _ = document.RequestLock(Read | Sync, &inner);
                results.Add(inner);
                if (told == "text 0 0 1")
                {
                    _ = document.RequestLock(ReadWrite, &inner);
                    results.Add(inner);
                }
            };
            int session;
            _ = document.RequestLock(Read | Sync, &session);

            Assert.Equal([Synchronous, Async, 0, 0], results);
            Assert.Equal(["text 0 0 1", "text 1 1 2", "text 2 2 3"], sink.Told);
            Assert.Equal($"lock {Read}|text 0 0 1|text 1 1 2|lock {Read}", string.Join('|', events.Take(4)));
            Assert.Contains($"lock {ReadWrite}", events);
            Assert.False(document.Locked);
        });

    /// <summary>
    /// A change the field makes while the manager is told a held one is told after the others held before it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abc", whose text changes when the sink is told the first change.
    ///
    /// Steps:
    /// - In a read lock, the field tells two changes and the selection.
    ///
    /// Expected:
    /// - The sink was told the two changes, then the field's answer, then the selection.
    /// </remarks>
    [Fact]
    public void HeldChanges_AFieldThatChangesWhileTold_IsToldLast() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abc");
            (TsfDocument document, FakeSink sink) = Make(client);
            sink.Granted = _ =>
            {
                document.TextChanged(0, 0, 1);
                document.TextChanged(1, 1, 2);
                document.SelectionChanged();
            };
            sink.OnTold = told =>
            {
                if (told == "text 0 0 1")
                {
                    document.TextChanged(2, 2, 3);
                }
            };
            int session;
            _ = document.RequestLock(Read | Sync, &session);

            Assert.Equal(["text 0 0 1", "text 1 1 2", "text 2 2 3", "selection"], sink.Told);
        });

    /// <summary>
    /// A document closed inside a lock, as a field taken away by the text committed in it, or while a change is told, calls the
    /// manager's sink no more (Issue #1158).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abc".
    ///
    /// Steps:
    /// - In a read lock, ask for an asynchronous one, and tell two changes of the text and one of the selection; close the document in
    ///   the lock, or when the sink is told the first change.
    ///
    /// Expected:
    /// - One lock was granted when it closes in the lock, two when it closes later; the sink was told nothing, or the first change
    ///   alone. The document is not locked, and a request after is <c>E_UNEXPECTED</c>.
    /// </remarks>
    /// <param name="whileTold">Whether it closes while the sink is told, or in the lock.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Close_InsideALock_EndsTheCallsOfTheSink(bool whileTold) =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abc");
            (TsfDocument document, FakeSink sink) = Make(client);
            int locks = 0;
            sink.Granted = flags =>
            {
                if (++locks > 1)
                {
                    return;
                }

                int result;
                _ = document.RequestLock(ReadWrite, &result);
                document.TextChanged(0, 0, 1);
                document.TextChanged(1, 1, 2);
                document.SelectionChanged();
                if (!whileTold)
                {
                    document.Close();
                }
            };
            sink.OnTold = _ => document.Close();
            int session;
            Assert.Equal(0, document.RequestLock(Read | Sync, &session));

            Assert.Equal(whileTold ? 2 : 1, locks);
            Assert.Equal(whileTold ? ["text 0 0 1"] : Array.Empty<string>(), sink.Told);
            Assert.False(document.Locked);
            Assert.Equal(E.E_UNEXPECTED, document.RequestLock(Read | Sync, &session));
        });

    /// <summary>
    /// A lock whose grant throws leaves no request behind: the next lock grants itself alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field holding "abc", whose sink asks for an asynchronous lock in the first lock, then throws.
    ///
    /// Steps:
    /// - Ask for a read lock, which throws; ask for another.
    ///
    /// Expected:
    /// - The second grants a read lock alone.
    /// </remarks>
    [Fact]
    public void Lock_ThatThrows_LeavesNoRequest() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abc");
            (TsfDocument document, FakeSink sink) = Make(client);
            var granted = new List<uint>();
            sink.Granted = flags =>
            {
                granted.Add(flags);
                if (granted.Count == 1)
                {
                    int result;
                    _ = document.RequestLock(ReadWrite, &result);
                    throw new InvalidOperationException("grant");
                }
            };
            _ = Assert.Throws<InvalidOperationException>(() =>
            {
                int session;
                return document.RequestLock(Read | Sync, &session);
            });
            int next;
            _ = document.RequestLock(Read | Sync, &next);

            Assert.Equal([Read, Read], granted);
        });

    /// <summary>
    /// The manager's sink keeps a reference while a call on it runs, though the document closes inside the call (Issue #1158).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document that advised a COM sink of this test, which counts its references and holds none of its own.
    ///
    /// Steps:
    /// - Ask for a lock; close the document in <c>OnLockGranted</c>, and read the count there.
    ///
    /// Expected:
    /// - The count is at least 1 inside the call after the close, and 0 after it.
    /// </remarks>
    [Fact]
    public void Close_InsideTheSinksCall_KeepsTheSinkUntilItReturns() =>
        ui.Invoke(() =>
        {
            using var sink = new CountedSink();
            var document = new TsfDocument(new FakeClient("abc"), box => default, () => default, point => default);
            int inside = 0;
            sink.Granted = () =>
            {
                document.Close();
                inside = sink.References;
            };
            Guid iid = __uuidof<ITextStoreACPSink>();
            Assert.Equal(0, document.AdviseSink(&iid, sink.Pointer));
            int session;
            _ = document.RequestLock(Read | Sync, &session);

            Assert.True(inside > 0, $"The sink had {inside} references inside its call.");
            Assert.Equal(0, sink.References);
        });

    /// <summary>
    /// Each window's input method holds its own managers: one window's that ends leaves the other's working (PR #540's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two hidden windows, each with TSF's input method.
    ///
    /// Steps:
    /// - Attach a field to the second; dispose the first; detach and attach again on the second.
    ///
    /// Expected:
    /// - The second has a document and an input context after the first ended.
    /// </remarks>
    [Fact]
    public void TwoWindows_OneEnding_LeavesTheOthersInputMethod() =>
        ui.Invoke(() =>
        {
            using var first = new Win32Window("tsf 1", 200, 100);
            using var second = new Win32Window("tsf 2", 200, 100);
            TsfTextInput a = TsfTextInput.TryCreate(first) ?? throw new InvalidOperationException("TSF is not there.");
            using TsfTextInput b = TsfTextInput.TryCreate(second) ?? throw new InvalidOperationException("TSF is not there.");

            b.Attach(new FakeClient("abc"), showKeyboard: false);
            a.Dispose();
            b.Detach();
            b.Attach(new FakeClient("abc"), showKeyboard: false);

            Assert.NotNull(b.Attached);
            Assert.True(HasContext(second));
            b.Detach();
        });

    /// <summary>
    /// A read-only field's document says so in its status, and refuses text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a read-only field holding "ro".
    ///
    /// Steps:
    /// - Read the status; in a read-write lock, set "x" at 0 to 0.
    ///
    /// Expected:
    /// - The dynamic flags hold <c>TS_SD_READONLY</c>; the set returns <c>TS_E_READONLY</c>, and the field took no call.
    /// </remarks>
    [Fact]
    public void ReadOnlyField_SaysSo_AndRefusesText() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("ro") { ReadOnly = true };
            (TsfDocument document, FakeSink sink) = Make(client);
            TS_STATUS status;
            _ = document.GetStatus(&status);
            int result = 0;
            sink.Granted = flags =>
            {
                TS_TEXTCHANGE change;
                fixed (char* x = "x")
                {
                    result = document.SetText(0, 0, x, 1, &change);
                }
            };
            int session;
            _ = document.RequestLock(ReadWrite | Sync, &session);

            Assert.Equal(1u, status.dwDynamicFlags & 1u);
            Assert.Equal(ReadOnlyError, result);
            Assert.Empty(client.Calls);
        });

    /// <summary>
    /// The box of a range is the field's, turned into the screen's pixels; before the field is laid out, the answer is that there
    /// is no layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field whose box of a range is 10, 20, 30, 15, with a conversion to the screen that adds 100 and doubles.
    ///
    /// Steps:
    /// - In a read lock, ask for the box of 0 to 2; make the field not laid out; ask again.
    ///
    /// Expected:
    /// - 120, 140, 180, 170, not clipped; then <c>TS_E_NOLAYOUT</c>.
    /// </remarks>
    [Fact]
    public void TextExt_IsTheFieldsBoxOnTheScreen_OrNoLayout() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abc") { Box = new Rect(10, 20, 30, 15) };
            (TsfDocument document, FakeSink sink) = Make(client);
            RECT first = default;
            int second = 0;
            sink.Granted = flags =>
            {
                RECT box;
                BOOL clipped;
                _ = document.GetTextExt(0, 2, &box, &clipped);
                first = box;
                client.Box = null;
                second = document.GetTextExt(0, 2, &box, &clipped);
            };
            int session;
            _ = document.RequestLock(Read | Sync, &session);

            Assert.Equal((120, 140, 180, 170), (first.left, first.top, first.right, first.bottom));
            Assert.Equal(NoLayout, second);
        });

    /// <summary>
    /// The position under a point of the screen is the field's under the point in the window's pixels; before the field is laid
    /// out, the answer is that there is no layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field laid out, whose position under a point is its x, with a conversion from the screen that halves.
    ///
    /// Steps:
    /// - In a read lock, ask for the position under the screen's 8, 40; make the field not laid out; ask again.
    ///
    /// Expected:
    /// - 4; then <c>TS_E_NOLAYOUT</c>.
    /// </remarks>
    [Fact]
    public void AcpFromPoint_IsTheFieldsPositionUnderThePoint_OrNoLayout() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("abcdef") { Box = new Rect(0, 0, 10, 10) };
            (TsfDocument document, FakeSink sink) = Make(client);
            int first = -1;
            int second = 0;
            sink.Granted = flags =>
            {
                var point = new POINT(8, 40);
                int position;
                _ = document.GetAcpFromPoint(&point, &position);
                first = position;
                client.Box = null;
                second = document.GetAcpFromPoint(&point, &position);
            };
            int session;
            _ = document.RequestLock(Read | Sync, &session);

            Assert.Equal(4, first);
            Assert.Equal(NoLayout, second);
        });

    /// <summary>
    /// The document gives the input scope of the field's kind when the manager asks for <c>GUID_PROP_INPUTSCOPE</c>, as an
    /// <c>ITfInputScope</c>; it gives nothing when the manager asks for other attributes (design §4.7, "The kinds of input").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of a field whose kind is email.
    ///
    /// Steps:
    /// - Ask for an attribute that is not the input scope and retrieve; ask for the input scope and retrieve; read the input scopes
    ///   of the object given.
    ///
    /// Expected:
    /// - 0 values; then 1 value, the input scope's attribute as an unknown object whose one input scope is
    ///   <c>IS_EMAIL_SMTPEMAILADDRESS</c>. The kinds map to their input scopes, a password to <c>IS_PASSWORD</c>.
    /// </remarks>
    [Fact]
    public void InputScope_IsGivenForItsAttribute_AsTheFieldsKind() =>
        ui.Invoke(() =>
        {
            var client = new FakeClient("a") { Kind = TextInputKind.Email };
            (TsfDocument document, FakeSink _) = Make(client);
            TS_ATTRVAL value = default;
            uint fetched;
            Guid other = Guid.NewGuid();
            _ = document.RequestAttributes(1, &other);
            _ = document.RetrieveRequestedAttrs(1, &value, &fetched);
            uint none = fetched;

            Guid scope = TsfInputScope.Attribute;
            _ = document.RequestAttributes(1, &scope);
            _ = document.RetrieveRequestedAttrs(1, &value, &fetched);
            var unknown = (IUnknown*)value.varValue.punkVal;
            ITfInputScope* inputScope;
            Assert.True(unknown->QueryInterface(__uuidof<ITfInputScope>(), (void**)&inputScope) >= 0);
            InputScope* scopes;
            uint count;
            _ = inputScope->GetInputScopes(&scopes, &count);
            InputScope first = *scopes;
            CoTaskMemFree(scopes);
            _ = inputScope->Release();
            _ = unknown->Release();

            Assert.Equal(0u, none);
            Assert.Equal((1u, (ushort)VARENUM.VT_UNKNOWN, TsfInputScope.Attribute), (fetched, value.varValue.vt, value.idAttr));
            Assert.Equal((1u, InputScope.IS_EMAIL_SMTPEMAILADDRESS), (count, first));
            Assert.Equal(InputScope.IS_PASSWORD, TsfInputScope.ScopeOf(TextInputKind.Password));
            Assert.Equal(InputScope.IS_NUMBER, TsfInputScope.ScopeOf(TextInputKind.Number));
        });

    /// <summary>
    /// The window's touch keyboard shows when a field is attached by a finger's or a pen's press, stays when another field takes
    /// its place, and hides when the focus leaves the fields.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window with TSF's input method and a test's touch keyboard.
    ///
    /// Steps:
    /// - Attach a field with the keyboard asked for; attach another without; detach.
    ///
    /// Expected:
    /// - One show after the first attach, no hide after the second, one hide after the detach.
    /// </remarks>
    [Fact]
    public void TouchKeyboard_ShowsOnAPress_StaysBetweenFields_AndHidesOnDetach() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("keyboard", 200, 100);
            using TsfTextInput input = TsfTextInput.TryCreate(window) ?? throw new InvalidOperationException("TSF is not there.");
            var keyboard = new FakeKeyboard();
            input.Keyboard = keyboard;

            input.Attach(new FakeClient("a"), showKeyboard: true);
            (int, int) first = (keyboard.Shows, keyboard.Hides);
            input.Attach(new FakeClient("b"), showKeyboard: false);
            (int, int) second = (keyboard.Shows, keyboard.Hides);
            input.Detach();

            Assert.Equal((1, 0), first);
            Assert.Equal((1, 0), second);
            Assert.Equal((1, 1), (keyboard.Shows, keyboard.Hides));
        });

    /// <summary>
    /// A display attribute becomes the run it asks for: the shape of its line (a squiggle solid until row R5, none for no line), its
    /// bold line as thick, and its colors from a COLORREF (design §4.7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four attributes: dotted; bold and solid with a line of COLORREF 0x00332211; a squiggle; no line.
    ///
    /// Steps:
    /// - Turn each into a run over 1 to 3.
    ///
    /// Expected:
    /// - Dotted, thin; solid, thick, line color 11 22 33; solid; no line. Colors of type none are null.
    /// </remarks>
    [Fact]
    public void DisplayAttribute_BecomesTheRunItAsksFor()
    {
        var dotted = new TF_DISPLAYATTRIBUTE { lsStyle = TF_DA_LINESTYLE.TF_LS_DOT };
        var bold = new TF_DISPLAYATTRIBUTE { lsStyle = TF_DA_LINESTYLE.TF_LS_SOLID, fBoldLine = true };
        bold.crLine.type = TF_DA_COLORTYPE.TF_CT_COLORREF;
        bold.crLine.Anonymous.cr = 0x00332211;
        var squiggle = new TF_DISPLAYATTRIBUTE { lsStyle = TF_DA_LINESTYLE.TF_LS_SQUIGGLE };
        var none = new TF_DISPLAYATTRIBUTE { lsStyle = TF_DA_LINESTYLE.TF_LS_NONE };

        Assert.Equal(new ImeAttributeRun(1, 3, DecorationStyle.Dotted, false), TsfAttributes.RunOf(dotted, 1, 3));
        Assert.Equal(new ImeAttributeRun(1, 3, DecorationStyle.Solid, true, Color.FromRgb(0x112233)), TsfAttributes.RunOf(bold, 1, 3));
        Assert.Equal(DecorationStyle.Solid, TsfAttributes.RunOf(squiggle, 1, 3).Line);
        Assert.Null(TsfAttributes.RunOf(none, 1, 3).Line);
    }

    /// <summary>
    /// The window's input method is on while a field that takes it is attached, and off when it is detached and for a field that
    /// hides its text: no document and no IMM32 input context then (spike #510).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window with TSF's input method.
    ///
    /// Steps:
    /// - Attach a field; read the input context; detach; read it; attach a field that hides its text; read it.
    ///
    /// Expected:
    /// - A document and an input context; then neither; then neither for the hidden field.
    /// </remarks>
    [Fact]
    public void InputMethod_OnForAField_OffWhenDetachedAndForAHiddenField() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("tsf", 200, 100);
            using TsfTextInput input = TsfTextInput.TryCreate(window) ?? throw new InvalidOperationException("TSF is not there.");

            input.Attach(new FakeClient("abc"), showKeyboard: false);
            (bool, bool) on = (input.Attached is not null, HasContext(window));
            input.Detach();
            (bool, bool) off = (input.Attached is not null, HasContext(window));
            input.Attach(new FakeClient("pw") { Kind = TextInputKind.Password }, showKeyboard: false);
            (bool, bool) hidden = (input.Attached is not null, HasContext(window));
            input.Detach();

            Assert.Equal((true, true), on);
            Assert.Equal((false, false), off);
            Assert.Equal((false, false), hidden);
        });

    // Reads a range of the document's text into a string; the result of GetText.
    private static int ReadText(TsfDocument document, int start, int end, out string text)
    {
        char* buffer = stackalloc char[16];
        uint fetched = 0;
        uint runs;
        int next;
        TS_RUNINFO run;
        int result = document.GetText(start, end, buffer, 16, &fetched, &run, 1, &runs, &next);
        text = new string(buffer, 0, (int)fetched);
        return result;
    }

    private static bool HasContext(Win32Window window)
    {
        HIMC context = ImmGetContext((HWND)window.Handle);
        if (context == HIMC.NULL)
        {
            return false;
        }

        _ = ImmReleaseContext((HWND)window.Handle, context);
        return true;
    }

    private static (TsfDocument Document, FakeSink Sink) Make(FakeClient client)
    {
        var sink = new FakeSink();
        var document = new TsfDocument(
            client,
            box => new RECT(
                (int)((box.X + 100) * 2) - 100,
                (int)((box.Y + 100) * 2) - 100,
                (int)((box.X + box.Width + 100) * 2) - 100,
                (int)((box.Y + box.Height + 100) * 2) - 100
            ),
            () => default,
            point => new Vector2(point.x / 2f, point.y / 2f)
        )
        {
            Sink = sink,
        };
        return (document, sink);
    }

    // A touch keyboard that counts.
    private sealed class FakeKeyboard : ITouchKeyboard
    {
        public int Shows { get; private set; }

        public int Hides { get; private set; }

        public void Show() => Shows++;

        public void Hide() => Hides++;
    }

    // The manager's sink: it runs Granted in each lock, and records what it was told.
    private sealed class FakeSink : ITsfSink
    {
        public Action<uint>? Granted { get; set; }

        public Action<string>? OnTold { get; set; }

        public List<string> Told { get; } = [];

        public int OnLockGranted(uint flags)
        {
            Granted?.Invoke(flags);
            return 0;
        }

        public void OnTextChange(int start, int oldEnd, int newEnd)
        {
            string told = $"text {start} {oldEnd} {newEnd}";
            Told.Add(told);
            OnTold?.Invoke(told);
        }

        public void OnSelectionChange() => Told.Add("selection");

        public void OnLayoutChange() => Told.Add("layout");
    }

    // A COM object of ITextStoreACPSink that counts its references and calls back when a lock is granted. It frees nothing at 0, so
    // that a call after the last release is a failed assertion, not a crash.
    private sealed class CountedSink : IDisposable
    {
        private readonly nint* _object;
        private GCHandle _self;

        public CountedSink()
        {
            _self = GCHandle.Alloc(this);
            _object = (nint*)NativeMemory.AllocZeroed(13, (nuint)sizeof(nint));
            nint* table = _object + 2;
            _object[0] = (nint)table;
            _object[1] = GCHandle.ToIntPtr(_self);
            table[0] = (nint)(delegate* unmanaged<nint*, Guid*, void**, int>)&QueryInterface;
            table[1] = (nint)(delegate* unmanaged<nint*, uint>)&AddRef;
            table[2] = (nint)(delegate* unmanaged<nint*, uint>)&Release;
            table[8] = (nint)(delegate* unmanaged<nint*, uint, int>)&OnLockGranted;
        }

        public IUnknown* Pointer => (IUnknown*)_object;

        public int References { get; private set; }

        public Action? Granted { get; set; }

        public void Dispose()
        {
            NativeMemory.Free(_object);
            _self.Free();
        }

        private static CountedSink Of(nint* self) => (CountedSink)GCHandle.FromIntPtr(self[1]).Target!;

        [UnmanagedCallersOnly]
        private static int QueryInterface(nint* self, Guid* iid, void** result)
        {
            *result = self;
            Of(self).References++;
            return 0;
        }

        [UnmanagedCallersOnly]
        private static uint AddRef(nint* self) => (uint)++Of(self).References;

        [UnmanagedCallersOnly]
        private static uint Release(nint* self) => (uint)--Of(self).References;

        [UnmanagedCallersOnly]
        private static int OnLockGranted(nint* self, uint flags)
        {
            Of(self).Granted?.Invoke();
            return 0;
        }
    }

    // A field's client over a string, which records the edits it takes.
    private sealed class FakeClient(string text) : ITextInputClient
    {
        private string _text = text;

        public List<string> Calls { get; } = [];

        public int Length => _text.Length;

        public TextSelection Selection { get; set; }

        public (int Start, int End)? Composition { get; private set; }

        public bool ReadOnly { get; init; }

        public TextInputKind Kind { get; init; } = TextInputKind.Text;

        public Rect? Box { get; set; }

        public void Select(TextSelection selection) => Selection = selection;

        public void CopyText(int start, Span<char> into) => _text.AsSpan(start, into.Length).CopyTo(into);

        public bool BoundsOf(int start, int end, out Rect bounds)
        {
            bounds = Box ?? default;
            return Box is not null;
        }

        // The position under a point is its x, while the field is laid out (it has a box).
        public bool PositionAt(Vector2 point, out int position)
        {
            position = (int)point.X;
            return Box is not null;
        }

        public void Replace(int start, int end, ReadOnlySpan<char> text)
        {
            Calls.Add($"replace {start} {end} {text.ToString()}");
            _text = string.Concat(_text.AsSpan(0, start), text, _text.AsSpan(end));
            Selection = TextSelection.Collapsed(start + text.Length);
        }

        public void Compose(int start, int end, ReadOnlySpan<char> text, int cursor, ReadOnlySpan<ImeAttributeRun> clauses)
        {
            Calls.Add($"compose {start} {end} {text.ToString()}");
            _text = string.Concat(_text.AsSpan(0, start), text, _text.AsSpan(end));
            Composition = (start, start + text.Length);
            Selection = TextSelection.Collapsed(start + cursor);
        }

        public void EndComposition() => Composition = null;
    }
}
