using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of the form frame (row B9's first implementation PR, design §13.1, "文字の入力の組", what to measure 2): a column of 100
// rows in a window of 800 x 600, each a label of text over a single-line text field 300 wide, with text by DirectWrite and no GPU, the
// caret's blink off. In one scene (form_) the rows are fields of a form, each with a validation whose rule says "Short" below 3
// characters (a string the program holds, so that the rule allocates nothing); in the second (plain_) they are a label and a field in
// a column, with no field, validation, or form; in the third (plain_short_) each plain row also holds the text "Short", as a field's
// row holds the node of its message, which shows "Short" in each field once the form was validated; in the fourth (plain_toggle_), as
// the third, but the first row's text is "Short" below 3 characters of its field and empty from 3, as the first field's message
// changes in the form: it tells the cost of a text that changes from the field's own (no build figures).
//
// Figures:
// - build: the 100 rows made in a scope of their own and put under the root, then taken out with the scope disposed; the median
//   microseconds of 31 passes after 10, and the bytes of one pass (build_bytes, remove_bytes).
// - type / erase: in the first row, whose text is "ab" and whose validation found "Short" when the form was validated (so it runs
//   again at each change), "c" typed (the error goes) and the Backspace back (the error comes back), each with its frame; the other
//   is the untimed undo, with its frame. Timed in three stages (the delivery, the layout pass, the rest of the frame) after 20 unmeasured, of 400;
//   *_bytes are the bytes of 1,000 such samples, each counted around its delivery and frame. The plain scene runs the same keys.
// - parts (form_ only), the bytes of the build split (parts_labelled_field_bytes: the fields with validations, each with a box as
//   its label, less 100 such pairs of boxes; parts_text_field_field_bytes: the same over text fields, less 100 boxes and text fields,
//   where the control function of each field is in the count): 100 validations made alone (parts_validation_bytes); 100 fields, each over a
//   box with a validation made before, less 100 boxes (parts_field_bytes); the same fields with no validation (parts_bare_field_bytes),
//   which make no node of a message and watch no value; the fields with validations outside a form (parts_field_outside_form_bytes),
//   which register with none. The last pass of 11 each.
// - type_short: from "a", "b" typed and the Backspace back (untimed): the text stays short, so in the form the validation runs and
//   finds the same error, and the message's text does not change; the same figures as type.
// - split (plain_ and form_), the bytes of one build of the rows, the last of 11, counted at each step of Make and MakeRows in a copy
//   of them with the counts between the steps: the FormState, the closure that Scope.Create runs, the scope and the closure of the
//   form's content, and over the 100 rows the class of each row's captured locals (made as the loop's body starts), the validations,
//   the labels, the control functions, the options, the text fields, the fields less their text fields, the plain rows' columns, the
//   rows' array, and the column; split_rest_bytes is what the steps do not hold (0 when they hold every byte).
// - With --accesskit, only plain_short_ and form_, and only the keystrokes and the stage after a validation, with the accessibility
//   tree of a hidden window (never shown) whose UIA provider is AccessKit's adapter, made by the WM_GETOBJECT UIA sends first, as in
//   A11yCost: each keystroke times a fourth stage after the layout pass, the accessibility stage (*_a11y_us_p50), which hands
//   AccessKit the nodes that changed (in form_, the field's node whose states and relations follow its message);
//   With --a11y-tree, the same with the tree alone, handed to no adapter (as A11yCost without --accesskit), which tells the
//   tree's own work from AccessKit's. *_type_refreshed and *_erase_refreshed are the nodes the last such stage made again, and
//   *_holders_written the nodes it wrote again for their relations, changed or not;
//   form_validate_a11y_us_p50 is the stage after FormState.Validate finds an error in every field (100 nodes related to their
//   messages again), with an untimed FormState.ClearErrors and frame after each; *_resize_a11y_us_p50 is the stage after the window's
//   width changes by one pixel, which moves the box of each node that stretches with it (*_resize_moved of them) and so marks each,
//   and *_resize_refreshed the nodes the last such stage made again; *_relayout_* the same after the first row's height changes by
//   one pixel, which moves the rows after it and the column of the rows, not the window (row Q23's review). No UIA client listens,
//   so AccessKit raises no event.
// - validate (form_ only): FormState.Validate over the 100 fields, each "ab" so each finds "Short", and the focus on the first;
//   an untimed FormState.ClearErrors after each. The median of 400 after 20, and the bytes of one.
internal static class FormCost
{
    private const int Rows = 100;
    private const int Samples = 400;
    private const int Warm = 20;
    private const int Frames = 1_000;
    private const int BuildPasses = 31;
    private const int BuildWarm = 10;
    private const string ShortError = "Short";

    // UIA's object id of the provider of a window's root (UiaRootObjectId, UIAutomationCoreApi.h).
    private const int UiaRootObjectId = -25;

    public static int Run(bool accessKit = false, bool treeOnly = false)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        accessKit |= treeOnly;
        using var report = new Report(
            treeOnly ? "form-a11y-tree"
            : accessKit ? "form-accesskit"
            : "form"
        );
        report.Number("rows", Rows);
        foreach (
            (bool form, bool shortText, bool toggle) in new[]
            {
                (false, false, false),
                (false, true, false),
                (false, true, true),
                (true, false, false),
            }
        )
        {
            if (accessKit && !form && !shortText)
            {
                continue;
            }

            string prefix =
                form ? "form_"
                : toggle ? "plain_toggle_"
                : shortText ? "plain_short_"
                : "plain_";
            using var scene = new FormScene(form, shortText, toggle);
            if (!accessKit && !toggle)
            {
                Build(report, prefix, scene);
                if (!shortText)
                {
                    scene.Split(report, prefix);
                }

                if (form)
                {
                    scene.Parts(report);
                }
            }

            scene.Start(accessKit, treeOnly);
            int maps = scene.MapsMade;
            Write(report, prefix + "type", scene.Time(() => scene.Type("c"), scene.Erase, "abc", valid: form ? true : null));
            if (accessKit)
            {
                report.Number(prefix + "type_refreshed", scene.LastRefreshed);
                report.Number(prefix + "type_holders_written", scene.LastHoldersWritten);
            }

            Write(report, prefix + "erase", scene.Time(scene.Back, scene.TypeWithFrame, "ab", valid: form ? false : null, undoFirst: true));
            if (accessKit)
            {
                report.Number(prefix + "erase_refreshed", scene.LastRefreshed);
                report.Number(prefix + "erase_holders_written", scene.LastHoldersWritten);
            }

            if (accessKit)
            {
                // The maps of the targets below each node the accessibility stage made in the two runs above, each of 1,420 keystrokes
                // with their 1,420 undos (row AX3's TargetMapsMade).
                report.Number(prefix + "type_erase_maps_made", scene.MapsMade - maps);
            }

            // From "a", "b" typed leaves the text short: the validation runs and finds the same error, and the message does not change.
            scene.Back();
            scene.RunFrame();
            Write(report, prefix + "type_short", scene.Time(() => scene.Type("b"), scene.Erase, "ab", valid: form ? false : null));
            scene.Type("b");
            scene.RunFrame();
            if (form && accessKit)
            {
                report.Number("form_validate_a11y_us_p50", Median(scene.ValidateStage()));
            }
            else if (form)
            {
                Validate(report, scene);
            }

            // After the other figures: the relayout leaves the first row 80 high.
            if (accessKit)
            {
                report.Number(prefix + "resize_a11y_us_p50", Median(scene.ResizeStage(out int moved)));
                report.Number(prefix + "resize_moved", moved);
                report.Number(prefix + "resize_refreshed", scene.LastRefreshed);
                report.Number(prefix + "relayout_a11y_us_p50", Median(scene.RelayoutStage(out moved)));
                report.Number(prefix + "relayout_moved", moved);
                report.Number(prefix + "relayout_refreshed", scene.LastRefreshed);
            }
        }

        return 0;
    }

    private static void Build(Report report, string prefix, FormScene scene)
    {
        var build = new double[BuildPasses];
        var remove = new double[BuildPasses];
        long buildBytes = 0;
        long removeBytes = 0;
        for (int pass = 0; pass < BuildWarm + BuildPasses; pass++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            (ScopeHandle scope, NodeHandle column) = scene.Make();
            double made = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long between = GC.GetAllocatedBytesForCurrentThread();
            start = Stopwatch.GetTimestamp();
            scene.Remove(scope, column);
            double removed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long after = GC.GetAllocatedBytesForCurrentThread();
            if (pass >= BuildWarm)
            {
                build[pass - BuildWarm] = made;
                remove[pass - BuildWarm] = removed;
                (buildBytes, removeBytes) = (between - before, after - between);
            }
        }

        report.Number(prefix + "build_us_p50", Median(build));
        report.Number(prefix + "build_bytes", buildBytes);
        report.Number(prefix + "remove_us_p50", Median(remove));
        report.Number(prefix + "remove_bytes", removeBytes);
    }

    private static void Validate(Report report, FormScene scene)
    {
        var times = new List<double>(Samples);
        long bytes = 0;
        for (int i = 0; i < Warm + Samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            bool passed = scene.State!.Validate();
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long after = GC.GetAllocatedBytesForCurrentThread();
            if (passed)
            {
                throw new InvalidOperationException("The form passed with every field short.");
            }

            scene.State.ClearErrors();
            scene.RunFrame();
            if (i >= Warm)
            {
                times.Add(us);
                bytes = after - before;
            }
        }

        report.Number("form_validate_us_p50", Median(times));
        report.Number("form_validate_bytes", bytes);
    }

    private static void Write(
        Report report,
        string name,
        (List<double> Input, List<double> Layout, List<double> A11y, List<double> Draw, List<double> Total, long Bytes) samples
    )
    {
        if (samples.A11y.Count > 0)
        {
            report.Number(name + "_a11y_us_p50", Median(samples.A11y));
        }

        report.Number(name + "_us_p50", Median(samples.Total));
        report.Number(name + "_input_us_p50", Median(samples.Input));
        report.Number(name + "_layout_us_p50", Median(samples.Layout));
        report.Number(name + "_draw_us_p50", Median(samples.Draw));
        report.Number(name + "_bytes", samples.Bytes);
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;

    // The steps of a build that Split counts.
    private enum Step
    {
        FormState,
        CreateClosure,
        FormContent,
        RowsArray,
        RowLocals,
        Validation,
        Label,
        Control,
        Options,
        TextField,
        Field,
        RowColumn,
        Column,
        Rest,
        Count,
    }

    private sealed class FormScene : IDisposable
    {
        private static readonly Func<string, string?> Rule = static v => v.Length < 3 ? ShortError : null;

        private static readonly string[] StepNames =
        [
            "form_state",
            "create_closure",
            "form_content",
            "rows_array",
            "row_locals",
            "validation",
            "label",
            "control",
            "options",
            "text_field",
            "field",
            "row_column",
            "column",
            "rest",
        ];

        private static long[] _split = [];
        private static long _rowBytes;

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly TextContext _context;
        private readonly UiTree _tree;
        private readonly NodeHandle _root;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly bool _form;
        private readonly bool _short;
        private readonly bool _toggle;
        private readonly Signal<string>[] _values = new Signal<string>[Rows];
        private readonly string[] _labels = new string[Rows];
        private readonly InputClock _clock = new();
        private ScopeHandle _scope;
        private NodeHandle _column;
        private NodeHandle _first;
        private FieldValidation<string>? _validation;
        private Win32Window? _window;
        private Win32Accessibility? _provider;
        private bool _a11y;

        public FormScene(bool form, bool shortText, bool toggle = false)
        {
            (_form, _short, _toggle) = (form, shortText, toggle);
            _context = new TextContext(_fonts);
            _tree = new UiTree(_context);
            _tree.SetTextEditing(TextEditingSettings.Default with { CaretBlink = null });
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default, time: _clock);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            for (int i = 0; i < Rows; i++)
            {
                _values[i] = Signal.Create("ab");
                _labels[i] = "Field " + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        public FormState? State { get; private set; }

        // Makes the rows in a scope of their own, under the root.
        public (ScopeHandle Scope, NodeHandle Column) Make()
        {
            NodeHandle column = default;
            NodeHandle first = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                FormState? state = _form ? new FormState() : null;
                FieldValidation<string>? firstValidation = null;
                ScopeHandle scope = Scope.Create(() =>
                {
                    // The fields find their form while they are made, so the form's content makes them.
                    column = state is null
                        ? MakeRows(null, ref first, ref firstValidation).Node
                        : Primitive.Form(state, () => MakeRows(state, ref first, ref firstValidation)).Node;
                    _tree.AppendChild(_root, column);
                });
                (State, _validation, _first) = (state, firstValidation, first);
                return (scope, column);
            }
            finally
            {
                UiWindow.Current = null;
            }
        }

        // The column of the rows: plain, or fields with their validations; the first row's text field and validation.
        private Element MakeRows(FormState? state, ref NodeHandle first, ref FieldValidation<string>? firstValidation)
        {
            var rows = new Element[Rows];
            for (int i = 0; i < Rows; i++)
            {
                Signal<string> value = _values[i];
                Element field = default;
                if (state is null)
                {
                    field = Primitive.TextField(value).Width(300);
                    Element? shown =
                        !_short ? null
                        : _toggle && i == 0 ? Elements.Text(() => value.Get().Length < 3 ? ShortError : string.Empty)
                        : Elements.Text(ShortError);
                    rows[i] = shown is { } text ? Column(Elements.Text(_labels[i]), field, text) : Column(Elements.Text(_labels[i]), field);
                }
                else
                {
                    var validation = new FieldValidation<string>(value, Rule);
                    firstValidation ??= validation;
                    rows[i] = Primitive.Field(
                        Elements.Text(_labels[i]),
                        () => field = Primitive.TextField(value).Width(300),
                        new FieldOptions { Validation = validation }
                    );
                }

                if (i == 0)
                {
                    first = field.Node;
                }
            }

            return Column(rows);
        }

        // The bytes of one build of the form's rows split by step (see the comment at the top), the last of 11 builds; each build is
        // taken out after it is counted.
        public void Split(Report report, string prefix)
        {
            long[] last = [];
            for (int pass = 0; pass < 11; pass++)
            {
                _split = new long[(int)Step.Count];
                long start = GC.GetAllocatedBytesForCurrentThread();
                (ScopeHandle scope, NodeHandle column) = MakeSplit();
                long total = GC.GetAllocatedBytesForCurrentThread() - start;
                Remove(scope, column);
                long held = 0;
                foreach (long bytes in _split)
                {
                    held += bytes;
                }

                _split[(int)Step.Rest] = total - held;
                last = _split;
            }

            for (int i = 0; i < last.Length; i++)
            {
                report.Number(prefix + "split_" + StepNames[i] + "_bytes", last[i]);
            }
        }

        // Make for the form, with the bytes of each step added to _split.
        private (ScopeHandle Scope, NodeHandle Column) MakeSplit()
        {
            NodeHandle column = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                long at = GC.GetAllocatedBytesForCurrentThread();
                FormState? state = _form ? new FormState() : null;
                at = Count(Step.FormState, at);
                ScopeHandle scope = Scope.Create(() =>
                {
                    long inside = Count(Step.CreateClosure, at);
                    if (!_form)
                    {
                        column = SplitRows().Node;
                        _tree.AppendChild(_root, column);
                        return;
                    }

                    Func<Element> content = () => SplitRows();
                    inside = Count(Step.FormContent, inside);
                    column = Primitive.Form(state!, content).Node;
                    _tree.AppendChild(_root, column);
                    _split[(int)Step.FormContent] += GC.GetAllocatedBytesForCurrentThread() - inside - _rowBytes;
                });
                return (scope, column);
            }
            finally
            {
                UiWindow.Current = null;
            }
        }

        // MakeRows for the form, with the bytes of each step added to _split; _rowBytes is the bytes of the whole call.
        private Element SplitRows()
        {
            long begin = GC.GetAllocatedBytesForCurrentThread();
            var rows = new Element[Rows];
            long mark = Count(Step.RowsArray, begin);
            for (int i = 0; i < Rows; i++)
            {
                long at = Count(Step.RowLocals, mark);
                Signal<string> value = _values[i];
                Element field = default;
                if (!_form)
                {
                    Element plainLabel = Elements.Text(_labels[i]);
                    at = Count(Step.Label, at);
                    field = Primitive.TextField(value).Width(300);
                    at = Count(Step.TextField, at);
                    rows[i] = Column(plainLabel, field);
                    mark = Count(Step.RowColumn, at);
                    continue;
                }

                var validation = new FieldValidation<string>(value, Rule);
                at = Count(Step.Validation, at);
                Element label = Elements.Text(_labels[i]);
                at = Count(Step.Label, at);
                Func<Element> control = () =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    Element made = Primitive.TextField(value).Width(300);
                    _split[(int)Step.TextField] += GC.GetAllocatedBytesForCurrentThread() - before;
                    return field = made;
                };
                at = Count(Step.Control, at);
                var options = new FieldOptions { Validation = validation };
                at = Count(Step.Options, at);
                long textFields = _split[(int)Step.TextField];
                rows[i] = Primitive.Field(label, control, options);
                long after = GC.GetAllocatedBytesForCurrentThread();
                _split[(int)Step.Field] += after - at - (_split[(int)Step.TextField] - textFields);
                _ = field;
                mark = after;
            }

            mark = Count(Step.RowLocals, mark);
            Element made = Column(rows);
            _ = Count(Step.Column, mark);
            _rowBytes = GC.GetAllocatedBytesForCurrentThread() - begin;
            return made;
        }

        // Adds the bytes allocated since a count to a step's, and returns the count now.
        private static long Count(Step step, long since)
        {
            long now = GC.GetAllocatedBytesForCurrentThread();
            _split[(int)step] += now - since;
            return now;
        }

        // The bytes of the parts of a form's row, each the last of 11 passes: 100 validations, 100 fields over boxes with validations
        // less 100 boxes, and 100 fields over boxes with no validation less 100 boxes.
        public void Parts(Report report)
        {
            long validations = 0;
            long fields = 0;
            long bare = 0;
            long outside = 0;
            long labelled = 0;
            long overText = 0;
            for (int pass = 0; pass < 11; pass++)
            {
                var made = new FieldValidation<string>[Rows];
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < Rows; i++)
                {
                    made[i] = new FieldValidation<string>(_values[i], Rule);
                }

                validations = GC.GetAllocatedBytesForCurrentThread() - before;
                long boxes = InScope(state => Field(state, null));
                fields = InScope(state => Field(state, made)) - boxes;
                bare = InScope(state => Field(state, Array.Empty<FieldValidation<string>>())) - boxes;
                labelled = InScope(state => Field(state, made, labelled: true)) - InScope(state => Field(state, null, labelled: true));
                overText = InScope(state => TextFields(made)) - InScope(state => TextFields(null));
                outside = InScope(state => Field(state, made), inForm: false) - InScope(state => Field(state, null), inForm: false);
            }

            report.Number("parts_validation_bytes", validations);
            report.Number("parts_field_bytes", fields);
            report.Number("parts_bare_field_bytes", bare);
            report.Number("parts_field_outside_form_bytes", outside);
            report.Number("parts_labelled_field_bytes", labelled);
            report.Number("parts_text_field_field_bytes", overText);
        }

        // 100 pairs of a box and a text field (null), or fields labelled by a box over a text field with a validation each.
        private void TextFields(FieldValidation<string>[]? validations)
        {
            for (int i = 0; i < Rows; i++)
            {
                Element label = Box();
                Signal<string> value = _values[i];
                if (validations is null)
                {
                    _ = Primitive.TextField(value).Width(300);
                }
                else
                {
                    _ = Primitive.Field(label, () => Primitive.TextField(value).Width(300), new FieldOptions { Validation = validations[i] });
                }
            }
        }

        // 100 boxes (null), or fields over boxes, each with its validation when there are any, in a form; with labelled, each also
        // with a box made before it as its label.
        private static void Field(FormState state, FieldValidation<string>[]? validations, bool labelled = false)
        {
            for (int i = 0; i < Rows; i++)
            {
                Element label = labelled ? Box() : default;
                if (validations is null)
                {
                    _ = Box();
                }
                else
                {
                    _ = Primitive.Field(label, static () => Box(), new FieldOptions { Validation = validations.Length > 0 ? validations[i] : null });
                }
            }
        }

        // The bytes the work allocates in a form, in a scope disposed after it; the form is made before the count.
        private long InScope(Action<FormState> work, bool inForm = true)
        {
            var state = new FormState();
            long bytes = 0;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                Func<Element> content = () =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    work(state);
                    bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    return Box();
                };
                ScopeHandle scope = Scope.Create(() => _ = inForm ? Primitive.Form(state, content) : content());
                Scope.Dispose(scope);
            }
            finally
            {
                UiWindow.Current = null;
            }

            return bytes;
        }

        // Takes the rows out and disposes their scope.
        public void Remove(ScopeHandle scope, NodeHandle column)
        {
            _tree.Remove(column);
            Scope.Dispose(scope);
        }

        // Makes the rows to keep, lays them out, focuses the first field with its caret at the end, and, in the form, validates it once,
        // which finds "Short" in every field and runs the first again at each change.
        public void Start(bool accessKit, bool treeOnly)
        {
            (_scope, _column) = Make();
            _input.SetActive(true);
            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            if (treeOnly)
            {
                // The tree alone, handed to no adapter, as A11yCost without --accesskit.
                _tree.MainWindow.Accessibility.Start();
                _a11y = true;
            }
            else if (accessKit)
            {
                _a11y = true;

                // A hidden window, never shown, whose UIA provider is AccessKit's adapter: the WM_GETOBJECT that UIA sends first makes the
                // tree, as in A11yCost. No UIA client listens, so AccessKit raises no event.
                _window = new Win32Window("form", 800, 600);
                _provider = new Win32Accessibility(_window, _tree.MainWindow);
                _window.Accessibility = _provider;
                _ = TerraFX.Interop.Windows.Windows.SendMessageW(_window.Hwnd, TerraFX.Interop.Windows.WM.WM_GETOBJECT, 0, UiaRootObjectId);
                if (!_tree.MainWindow.AccessibilityActive)
                {
                    throw new InvalidOperationException("The window's WM_GETOBJECT did not make the accessibility tree.");
                }
            }

            if (!_tree.MainWindow.Focus.Focus(_first))
            {
                throw new InvalidOperationException("The first text field did not take the focus.");
            }

            _frames.RunFrame();
            Press(Key.End);
            _frames.RunFrame();
            if (State is { } state)
            {
                if (state.Validate() || _validation!.Error.Get() != ShortError)
                {
                    throw new InvalidOperationException("The form's validation did not find the short field.");
                }

                _frames.RunFrame();
            }
        }

        public void RunFrame() => _frames.RunFrame();

        // The nodes the last timed accessibility stage made again (row P02g's LastRefreshed).
        public int LastRefreshed { get; private set; }

        // The nodes the last timed accessibility stage wrote again for their relations, changed or not.
        public int LastHoldersWritten { get; private set; }

        // The maps of the targets below each node the accessibility tree made so far; 0 with no tree.
        public int MapsMade => _a11y ? _tree.MainWindow.Accessibility.TargetMapsMade : 0;

        // Delivers a character typed at the caret.
        public void Type(string text) => _ = _input.Handle(new TextInput(text, Next()));

        // Types "c" with its frame, so that the Backspace timed after it starts from a frame that showed "abc" (and, in the form, no
        // error), the accessibility stage included.
        public void TypeWithFrame()
        {
            Type("c");
            _frames.RunFrame();
        }

        // Delivers a Backspace, down and up.
        public void Back() => Press(Key.Back);

        // Deletes the character before the caret, with its frame.
        public void Erase()
        {
            Press(Key.Back);
            _frames.RunFrame();
        }

        // The microseconds of a delivery, of the layout pass after it, of the accessibility stage (with the tree only), and of the
        // rest of its frame, and the bytes of all.
        public (double Input, double Layout, double A11y, double Draw, long Bytes) Stages(Action deliver)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            deliver();
            long delivered = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            if (_a11y)
            {
                _tree.MainWindow.Accessibility.Update();
                LastRefreshed = _tree.MainWindow.Accessibility.LastRefreshed;
                LastHoldersWritten = _tree.MainWindow.Accessibility.LastHoldersWritten;
            }

            long updated = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return (Us(start, delivered), Us(delivered, laidOut), Us(laidOut, updated), Us(updated, end), bytes);
        }

        // The microseconds of the accessibility stage after FormState.Validate finds an error in every field, which relates each
        // field's node to its message again; ClearErrors and its frame after it, untimed.
        public List<double> ValidateStage()
        {
            var stage = new List<double>(Samples);
            for (int i = 0; i < Warm + Samples; i++)
            {
                _ = State!.Validate();
                LayoutEngine.RunLayoutPass(_tree);
                long start = Stopwatch.GetTimestamp();
                _tree.MainWindow.Accessibility.Update();
                double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                State.ClearErrors();
                _frames.RunFrame();
                if (i >= Warm)
                {
                    stage.Add(us);
                }
            }

            return stage;
        }

        // The microseconds of the accessibility stage after the window's width changes by one pixel (799 and 800 in turn), which
        // moves the box of each node that stretches with the window and so marks each (row Q23's review); its frame after it,
        // untimed. moved is the number of nodes whose box one such change moved; each change is checked to move the first row's.
        public List<double> ResizeStage(out int moved)
        {
            NodeHandle row = _tree.Nodes.GetRef(_column).FirstChild;
            return MoveStage(
                i => Invalidation.NotifyWindowResized(_tree, _root, new Size((i & 1) == 0 ? 799 : 800, 600)),
                () => _tree.Nodes.GetRef(row).Layout.Rect,
                out moved
            );
        }

        // The microseconds of the accessibility stage after the first row's height changes by one pixel (81 and 80 in turn), which
        // moves the box of each row after it and of the column of the rows, but not the window's (row Q23's review); its frame after
        // it, untimed. moved is the number of nodes whose box one such change moved; each change is checked to move the second row's.
        public List<double> RelayoutStage(out int moved)
        {
            NodeHandle row = _tree.Nodes.GetRef(_column).FirstChild;
            NodeHandle second = _tree.Nodes.GetRef(row).NextSibling;
            return MoveStage(
                i => _tree.SetStyle(row, _tree.Nodes.GetRef(row).Layout.Style with { Height = Length.Px((i & 1) == 0 ? 81 : 80) }),
                () => _tree.Nodes.GetRef(second).Layout.Rect,
                out moved
            );
        }

        // Times the accessibility stage after each change, its frame after it untimed; checks that each change moved a box.
        private List<double> MoveStage(Action<int> change, Func<Rect> box, out int moved)
        {
            var stage = new List<double>(Samples);
            var before = new Dictionary<NodeHandle, Rect>();
            moved = 0;
            for (int i = 0; i < Warm + Samples; i++)
            {
                if (i == 0)
                {
                    Boxes(_root, before);
                }

                Rect was = box();
                change(i);
                LayoutEngine.RunLayoutPass(_tree);
                if (box() == was)
                {
                    throw new InvalidOperationException("The change did not move the box it is checked by.");
                }

                if (i == 0)
                {
                    foreach ((NodeHandle node, Rect rect) in before)
                    {
                        moved += _tree.Nodes.GetRef(node).Layout.Rect != rect ? 1 : 0;
                    }
                }

                long start = Stopwatch.GetTimestamp();
                _tree.MainWindow.Accessibility.Update();
                double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                LastRefreshed = _tree.MainWindow.Accessibility.LastRefreshed;
                _frames.RunFrame();
                if (i >= Warm)
                {
                    stage.Add(us);
                }
            }

            return stage;
        }

        // The boxes of a node and the nodes below it.
        private void Boxes(NodeHandle node, Dictionary<NodeHandle, Rect> boxes)
        {
            boxes[node] = _tree.Nodes.GetRef(node).Layout.Rect;
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                Boxes(child, boxes);
            }
        }

        // Each run of a delivery timed in its three stages, after the unmeasured ones; then the bytes of 1,000 runs, each counted
        // around its delivery and frame. An untimed undo (with its frame) follows each run, or comes before it with undoFirst. After
        // each run, the first field's text is checked, and in the form whether its error went (valid) or is there.
        public (List<double> Input, List<double> Layout, List<double> A11y, List<double> Draw, List<double> Total, long Bytes) Time(
            Action deliver,
            Action undo,
            string expected,
            bool? valid,
            bool undoFirst = false
        )
        {
            var input = new List<double>(Samples);
            var layout = new List<double>(Samples);
            var draw = new List<double>(Samples);
            var a11y = new List<double>(_a11y ? Samples : 0);
            var total = new List<double>(Samples);
            long bytes = 0;
            for (int i = 0; i < Warm + Samples + Frames; i++)
            {
                if (undoFirst)
                {
                    undo();
                }

                (double di, double dl, double da, double dd, long db) = Stages(deliver);
                if (_values[0].Get() != expected || (valid is { } v && (_validation!.Error.Get() is null) != v))
                {
                    throw new InvalidOperationException($"The first field holds \"{_values[0].Get()}\" with the error {_validation?.Error.Get()}.");
                }

                if (!undoFirst)
                {
                    undo();
                }

                if (i >= Warm + Samples)
                {
                    bytes += db;
                }
                else if (i >= Warm)
                {
                    input.Add(di);
                    layout.Add(dl);
                    draw.Add(dd);
                    if (_a11y)
                    {
                        a11y.Add(da);
                    }

                    total.Add(di + dl + da + dd);
                }
            }

            return (input, layout, a11y, draw, total, bytes);
        }

        public void Dispose()
        {
            _provider?.Dispose();
            _window?.Dispose();
            Remove(_scope, _column);
            _context.Dispose();
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void Press(Key key)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, Next()));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, Next()));
        }

        // A second between inputs, so that no two edits are one group of the undo.
        private TimeSpan Next() => _clock.Next();
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
