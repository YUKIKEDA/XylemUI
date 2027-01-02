using System.Runtime.CompilerServices;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The segmented date and time fields (row B12, design §13.1, "The date and time group", "区切られた欄") in a headless window of the
// "en" locale, whose clock starts on Saturday 2000-01-01 00:00 (TestTime.Start), so that the dates from 1900-01-01 to 2100-01-01 are
// in the default range: the segments of the pattern and their text, where Tab stops, the arrows, the digits and the day period's
// character, emptying, reading and the problems, a value the app writes, the clipboard, the range of two fields, the field of a
// time, and what assistive technology reads. A focusable box comes before the field and one after it. en's pattern is
// M/d/y, h:mm a: the segments are the month, the day, the year, the hour, the minutes, and am or pm.
public sealed class DateTimeFieldTests
{
    private static readonly DateTime Afternoon = new(2000, 1, 5, 13, 5, 0);

    /// <summary>
    /// A segment for each field of the locale's pattern, with the pattern's text between them; an empty segment shows the hint of
    /// its field (yyyy, mm, dd for the date, -- for the time); a value shows each field in the locale's digits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no value; another of 2000-01-05 13:05; a third of that value with seconds, in 24 hours.
    ///
    /// Steps:
    /// - Read each field's segments' text, and the texts between them of the first.
    ///
    /// Expected:
    /// - mm, dd, yyyy, --, --, --; the texts "/", "/", ", " (its space as U+00A0, which does not hang), ":", and a space (U+202F,
    ///   en's) between them; 1, 5, 2000, 1, 05, PM; 1, 5, 2000, 13, 05, 00.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Segments_ShowThePatternAndTheHints()
    {
        await using Scene scene = await Scene.StartAsync(() =>
            Row(
                DateTimeField(Signal.Create<DateTime?>(null)),
                DateTimeField(Signal.Create<DateTime?>(Afternoon)),
                DateTimeField(Signal.Create<DateTime?>(Afternoon), new DateTimeFieldOptions { ShowSeconds = true, Use24HourFormat = true })
            )
        );

        string[] all = scene.Texts();

        Assert.Equal(["mm", "dd", "yyyy", "--", "--", "--"], all[..6]);
        Assert.Equal(["1", "5", "2000", "1", "05", "PM"], all[6..12]);
        Assert.Equal(["1", "5", "2000", "13", "05", "00"], all[12..]);
        Assert.Equal(["/", "/", ",\u00A0", ":", "\u202F"], scene.Between(0));
    }

    /// <summary>
    /// The pattern's text between the segments keeps the width of its spaces: the field's row is as wide as the same date and time
    /// formatted in one text, where no space is at a line's end (Issue #1538: a literal is a leaf of its own, and a space at its end
    /// hung past it, design §4.1, "折り返し").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In en (M/d/y, h:mm a; ", " between the date and the time) and fr (dd/MM/y HH:mm; a text of one space), a field of
    ///   2000-01-05 13:05 and, under it, a text of the locale's formatter of the same pattern for the value.
    ///
    /// Steps:
    /// - Read the width from the left of the field's first piece to the right of its last, and the text's width.
    ///
    /// Expected:
    /// - The two are within 1 px of each other in each locale (a space is about 4 px), and each text between two segments that
    ///   holds a space is wider than 0.
    /// </remarks>
    /// <param name="name">The locale's name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("en")]
    [InlineData("fr")]
    public async Task Between_KeepsTheWidthOfItsSpaces(string name)
    {
        (LocaleData locale, bool use24) = name == "en" ? (CldrLocales.En, false) : (CldrLocales.Fr, true);
        string formatted = DateFormatter.FromSkeletons(locale, "yMd", "jm", use24).Format(Afternoon);
        Element text = default;
        await using Scene scene = await Scene.StartAsync(
            () =>
            {
                text = Elements.Text(formatted);
                return Column(DateTimeField(Signal.Create<DateTime?>(Afternoon), new DateTimeFieldOptions { Use24HourFormat = use24 }), Row(text));
            },
            locale
        );

        Handle<UiNode> row = scene.App.Tree.Nodes.GetRef(scene.Segment(0).Node).Parent;
        float left = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        var spaced = new List<float>();
        for (
            Handle<UiNode> child = scene.App.Tree.Nodes.GetRef(row).FirstChild;
            !child.IsNone;
            child = scene.App.Tree.Nodes.GetRef(child).NextSibling
        )
        {
            Rect box = scene.App.Tree.GetRect(child);
            (left, right) = (Math.Min(left, box.X), Math.Max(right, box.X + box.Width));
            if (scene.App.Tree.Nodes.GetRef(child).Text is { } leaf && leaf.Text.Contains('\u00A0'))
            {
                spaced.Add(box.Width);
            }
        }

        Assert.InRange(right - left, scene.App.Tree.GetRect(text.Node).Width - 1, scene.App.Tree.GetRect(text.Node).Width + 1);
        Assert.NotEmpty(spaced);
        Assert.All(spaced, width => Assert.True(width > 0));
    }

    /// <summary>
    /// Tab stops at the field once: at its first segment coming forward and at its last coming back with Shift+Tab; Tab from any
    /// segment leaves the field (Issue #1002, PR 3's question 3, as Qt's QDateTimeEdit).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05 between the two boxes.
    ///
    /// Steps:
    /// - Focus the box before; press Tab, Tab; Shift+Tab, Shift+Tab. Focus the month, press Right, then Tab.
    ///
    /// Expected:
    /// - The month, then the box after; the day period, then the box before; from the day, the box after.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsOnce_FirstForwardLastBack()
    {
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(Signal.Create<DateTime?>(Afternoon)));
        var seen = new List<string>();

        _ = scene.App.Focus(scene.Before);
        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.Tab, KeyModifiers.None),
                (Key.Tab, KeyModifiers.None),
                (Key.Tab, KeyModifiers.Shift),
                (Key.Tab, KeyModifiers.Shift),
            }
        )
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            seen.Add(scene.FocusedName());
        }

        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Tab);
        seen.Add(scene.FocusedName());

        Assert.Equal(["Month", "after", "AM/PM", "before", "after"], seen);
    }

    /// <summary>
    /// The left and the right arrows move between the segments and stop at the ends; the up and the down arrows step the segment and
    /// wrap; nothing is written until Enter (design §13.1, "キーと文字").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05.
    ///
    /// Steps:
    /// - Focus the month; press Left; Right twice; Up (the year); Right, Down (the hour 1 to 12); Right, Right; Up (PM to AM); read
    ///   the value; Right; press Enter.
    ///
    /// Expected:
    /// - The month after Left, the day period after the last Right; the value still 2000-01-05 13:05 before Enter, and 2001-01-05
    ///   00:05 after it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_MoveAndStep_EnterWrites()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value));

        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.Left);
        string atStart = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Up);
        DateTime? before = value.Peek();
        _ = scene.App.Keyboard.Press(Key.Right);
        string atEnd = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(("Month", "AM/PM"), (atStart, atEnd));
        Assert.Equal(Afternoon, before);
        Assert.Equal(new DateTime(2001, 1, 5, 0, 5, 0), value.Peek());
    }

    /// <summary>
    /// Digits type the segment and move on when it is full or no digit after it could stay; a day period takes the character that
    /// tells am from pm; full-width digits, which an IME on types, are digits too (design §13.1, "キーと文字" and "IME"). The focus
    /// leaving the field reads it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no value.
    ///
    /// Steps:
    /// - Focus the month; type 2, 0, 3 (the day takes 03... as 0 then 3), 2000, 1, 2, 3, 0, p; press Tab. Then focus the month and
    ///   type ３ in full width, and press Enter.
    ///
    /// Expected:
    /// - The focus after typing ends on the day period; after Tab, 2000-02-03 12:30 (12 PM); after the full-width 3, 2000-03-03
    ///   12:30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Digits_TypeAndMoveOn_FocusLeavingReads()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value));

        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("203");
        _ = scene.App.Keyboard.Type("2000");
        _ = scene.App.Keyboard.Type("1230p");
        string last = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Tab);
        DateTime? left = value.Peek();
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("３");
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal("AM/PM", last);
        Assert.Equal(new DateTime(2000, 2, 3, 12, 30, 0), left);
        Assert.Equal(new DateTime(2000, 3, 3, 12, 30, 0), value.Peek());
    }

    /// <summary>
    /// Segments that make no value stay, the value does not change, and the field writes the problem and is invalid: a segment
    /// emptied with Backspace or Delete is unreadable, as is a day the month lacks; a date out of the range (a year typed as 26 is
    /// that year); a disabled day; all empty when a value is required. All empty when none is required writes null. A value read
    /// clears the problem (design §13.1, "キーと文字" and "誤り").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required field of 2000-01-05 13:05 writing to a signal of problems, 2000-01-10 disabled; another, not required.
    ///
    /// Steps:
    /// - Empty the minutes with Backspace, press Enter. Type 05 into them; type 30 into the day (2000-01-30 is fine), then February
    ///   into the month and press Enter. Type 1 into the month, 10 into the day, Enter. Type 26 into the year with a fresh start,
    ///   Enter. Empty every segment with Delete, Enter. In the second field empty every segment and press Enter.
    ///
    /// Expected:
    /// - Unreadable; unreadable (February 30th); a disabled day, 2000-01-10; out of the range with 0026-01-10; empty; the field
    ///   invalid and the value 2000-01-05 13:05 all along. The second field's value null and no problem.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Problems_AreReported_AndTheValueStays()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        Signal<DateTime?> other = Signal.Create<DateTime?>(Afternoon);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        Signal<DateInputProblem?> otherProblem = Signal.Create<DateInputProblem?>(null);
        var options = new DateTimeFieldOptions
        {
            Required = true,
            Problem = problem,
            DayDisabled = static d => d == new DateOnly(2000, 1, 10),
        };
        await using Scene scene = await Scene.StartAsync(() =>
            Row(DateTimeField(value, options), DateTimeField(other, new DateTimeFieldOptions { Problem = otherProblem }))
        );
        var seen = new List<(DateInputError?, DateOnly?, bool)>();
        void Enter()
        {
            _ = scene.App.Keyboard.Press(Key.Enter);
            seen.Add((problem.Peek()?.Kind, problem.Peek()?.Date, scene.IsInvalid(0)));
        }

        _ = scene.App.Focus(scene.Segment(4));
        _ = scene.App.Keyboard.Press(Key.Back);
        Enter();
        _ = scene.App.Keyboard.Type("05");
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("30");
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("2");
        Enter();
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("1");
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("10");
        Enter();
        _ = scene.App.Focus(scene.Segment(2));
        _ = scene.App.Keyboard.Type("26");
        Enter();
        for (int i = 0; i < 6; i++)
        {
            _ = scene.App.Focus(scene.Segment(i));
            _ = scene.App.Keyboard.Press(Key.Delete);
        }

        Enter();
        for (int i = 6; i < 12; i++)
        {
            _ = scene.App.Focus(scene.Segment(i));
            _ = scene.App.Keyboard.Press(Key.Delete);
        }

        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(
            [
                (DateInputError.Unreadable, null, true),
                (DateInputError.Unreadable, null, true),
                (DateInputError.DisabledDay, new DateOnly(2000, 1, 10), true),
                (DateInputError.OutOfRange, new DateOnly(26, 1, 10), true),
                (DateInputError.Empty, null, true),
            ],
            seen
        );
        Assert.Equal(Afternoon, value.Peek());
        Assert.Equal((null, (DateInputProblem?)null, false), (other.Peek(), otherProblem.Peek(), scene.IsInvalid(1)));
    }

    /// <summary>
    /// Min and Max bound the dates; a value the app writes shows in the segments and clears the problem; Min after Max throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05 whose dates are 2000-01-01 to 2000-01-31, writing to a signal of problems.
    ///
    /// Steps:
    /// - Type 2 into the month, press Enter; read the problem. Write 2000-01-20 08:00 to the value; read the segments and the problem.
    ///   Make a field whose Min is after its Max.
    ///
    /// Expected:
    /// - Out of the range with 2000-02-05; then 1, 20, 2000, 8, 00, AM and no problem, the field not invalid; ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MinMax_AndAValueTheAppWrites()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        var options = new DateTimeFieldOptions
        {
            Min = new DateOnly(2000, 1, 1),
            Max = new DateOnly(2000, 1, 31),
            Problem = problem,
        };
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value, options));

        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("2");
        _ = scene.App.Keyboard.Press(Key.Enter);
        DateInputProblem? outside = problem.Peek();
        value.Set(new DateTime(2000, 1, 20, 8, 0, 0));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new DateInputProblem(DateInputError.OutOfRange, new DateOnly(2000, 2, 5)), outside);
        Assert.Equal(["1", "20", "2000", "8", "00", "AM"], scene.Texts());
        Assert.Equal((null, false), (problem.Peek(), scene.IsInvalid(0)));
        Assert.Throws<ArgumentException>(() =>
            Scope.Run(Scope.Create(() => { }, "throw"), () =>
                DateTimeField(value, new DateTimeFieldOptions { Min = new DateOnly(2000, 2, 1), Max = new DateOnly(2000, 1, 1) })
            )
        );
    }

    /// <summary>
    /// A field writes only what its segments were edited to: the focus passing through it, or Enter in it, with no segment edited
    /// keeps the value the app wrote, though the segments show less of it (no seconds, no fractions), as does a value the app writes
    /// over an edit; an edit writes the value at the field's precision (design §13.1, "キーと文字").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field without seconds of 2000-01-05 14:30:45.123; a time picker without seconds of 14:30:45.
    ///
    /// Steps:
    /// - Focus the first field's month and press Tab, which leaves the field; focus its month again and press Enter. Focus the time
    ///   picker's hour and press Tab. Focus the first field's minutes, press Up, have the app write 2000-01-06 09:15:20.500, and
    ///   press Tab. Then focus the minutes, press Up, then Enter.
    ///
    /// Expected:
    /// - Both values the same until the app's write, which then stays, the edit before it undone; after the last edit, 2000-01-06
    ///   09:16:00.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusPassing_KeepsTheValue_AndAnEditWritesIt()
    {
        var written = new DateTime(2000, 1, 5, 14, 30, 45, 123);
        Signal<DateTime?> value = Signal.Create<DateTime?>(written);
        Signal<TimeOnly?> time = Signal.Create<TimeOnly?>(new TimeOnly(14, 30, 45));
        await using Scene scene = await Scene.StartAsync(() => Row(DateTimeField(value), TimePicker(time)));

        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.Tab);
        DateTime? passed = value.Peek();
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.Enter);
        DateTime? entered = value.Peek();
        _ = scene.App.Focus(scene.Segment(6));
        _ = scene.App.Keyboard.Press(Key.Tab);
        TimeOnly? timePassed = time.Peek();
        _ = scene.App.Focus(scene.Segment(4));
        _ = scene.App.Keyboard.Press(Key.Up);
        var later = new DateTime(2000, 1, 6, 9, 15, 20, 500);
        value.Set(later);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        DateTime? overwritten = value.Peek();
        _ = scene.App.Focus(scene.Segment(4));
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal((written, written, later), (passed, entered, overwritten));
        Assert.Equal(new TimeOnly(14, 30, 45), timePassed);
        Assert.Equal(new DateTime(2000, 1, 6, 9, 16, 0), value.Peek());
    }

    /// <summary>
    /// A click on a segment makes it the active one and starts its typing again, also when it has the focus already; the default
    /// range ends a hundred years after today (design §13.1, "キーと文字" and "誤り").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05 writing to a signal of problems; today is 2000-01-01.
    ///
    /// Steps:
    /// - Focus the month and type 1; click the month and type 2, then Enter. Type 2100 into the year with a fresh start, 1 into the
    ///   month, 1 into the day, Enter; then 2 into the day, Enter.
    ///
    /// Expected:
    /// - 2000-02-05 13:05 (the click started the month again; without it, 12 would be typed); 2100-01-01 13:05 and no problem; out of
    ///   the range with 2100-01-02, the value staying.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Click_StartsTheSegmentAgain_AndTheDefaultMaxIsAHundredYears()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value, new DateTimeFieldOptions { Problem = problem }));

        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("1");
        scene.App.Pointer.Click(scene.Segment(0));
        _ = scene.App.Keyboard.Type("2");
        _ = scene.App.Keyboard.Press(Key.Enter);
        DateTime? clicked = value.Peek();
        _ = scene.App.Focus(scene.Segment(2));
        _ = scene.App.Keyboard.Type("2100");
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("1");
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("1");
        _ = scene.App.Keyboard.Press(Key.Enter);
        (DateTime?, DateInputProblem?) last = (value.Peek(), problem.Peek());
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("2");
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(new DateTime(2000, 2, 5, 13, 5, 0), clicked);
        Assert.Equal((new DateTime(2100, 1, 1, 13, 5, 0), null), last);
        Assert.Equal(new DateInputProblem(DateInputError.OutOfRange, new DateOnly(2100, 1, 2)), problem.Peek());
        Assert.Equal(new DateTime(2100, 1, 1, 13, 5, 0), value.Peek());
    }

    /// <summary>
    /// A field under a clipboard the app provided for a part of the tree uses that one, and leaves the window's as it was (design
    /// §4.9, "The clipboard").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no value inside a <see cref="HeadlessClipboard"/> provided for it, which holds "2/3/2000, 1:05 PM"; "window" on
    ///   the window's clipboard.
    ///
    /// Steps:
    /// - Focus the month; press Control+V, then Enter; read the value. Put "x" on the provided one and press Control+C.
    ///
    /// Expected:
    /// - The value is 2000-02-03 13:05; the provided one holds "2/3/2000, 1:05 PM" (en's U+202F before PM); the window's still holds
    ///   "window".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Clipboard_ProvidedForAPartOfTheTree_IsTheOneTheFieldUses()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(null);
        var part = new HeadlessClipboard { Text = "2/3/2000, 1:05 PM" };
        await using Scene scene = await Scene.StartAsync(() => Clipboard.Current.Provide(part, () => DateTimeField(value)));
        scene.App.Clipboard.Text = "window";
        _ = scene.App.Focus(scene.Segment(0));

        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Enter);
        part.Text = "x";
        _ = scene.App.Keyboard.Press(Key.C, KeyModifiers.Control);

        Assert.Equal(new DateTime(2000, 2, 3, 13, 5, 0), value.Peek());
        Assert.Equal(("2/3/2000, 1:05\u202FPM", "window"), (part.Text, scene.App.Clipboard.Text));
    }

    /// <summary>
    /// A press on a field's blank part, the app's look around the segments or the pattern's text between them, gives its first
    /// segment the focus and starts its typing again; in a range it is the field on the side of the press; the right button, and a
    /// disabled field, do nothing (design §13.1, "余白の押下", Issue #2091).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05 in an app's look with 60 of room after the segments, a range of no value in the same look, and a
    ///   disabled field in it.
    ///
    /// Steps:
    /// - Press the field's room with the right button, then with the left one; type 1, press the room again, and type 2, then Enter;
    ///   read the focus after each press and the value.
    /// - Press the "/" after the range's start month, then the one after its end month, then the room after the range; read the
    ///   focus after each. Press the disabled field's room; read the focus.
    ///
    /// Expected:
    /// - No focus; the month; 2000-02-05 13:05 (the press started the month again; without it, 12 would be typed).
    /// - The start's month; the end's month twice; the focus stays there.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BlankPress_FocusesTheFirstSegment()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        var looks = new List<Element>();
        var options = new DateTimeFieldOptions
        {
            Field = row =>
            {
                Element look = Row(row).Padding(0, 0, 60, 0).AlignSelf(AlignItems.FlexStart);
                looks.Add(look);
                return look;
            },
        };
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                DateTimeField(value, options),
                DateTimeRangeField(Signal.Create<DateTime?>(null), Signal.Create<DateTime?>(null), options),
                DateTimeField(Signal.Create<DateTime?>(null), options).Disabled(true)
            )
        );
        void Press(int look, PointerButton button = PointerButton.Left)
        {
            Rect box = scene.App.Tree.WindowBoxOf(looks[look].Node);
            scene.App.Pointer.Click((int)(box.X + box.Width - 20), (int)(box.Y + (box.Height / 2)), button);
        }

        // The pattern's text after a segment: the node beside it.
        void PressAfter(Element segment) =>
            scene.App.Pointer.Click(new Element(scene.App.Tree, scene.App.Tree.Nodes.GetRef(segment.Node).NextSibling));
        Handle<UiNode> Focused() => scene.App.Tree.MainWindow.Focus.Focused;

        Press(0, PointerButton.Right);
        Handle<UiNode> right = Focused();
        Press(0);
        Handle<UiNode> left = Focused();
        _ = scene.App.Keyboard.Type("1");
        Press(0);
        _ = scene.App.Keyboard.Type("2");
        _ = scene.App.Keyboard.Press(Key.Enter);
        PressAfter(scene.Segment(6));
        Handle<UiNode> start = Focused();
        PressAfter(scene.Segment(12));
        Handle<UiNode> end = Focused();
        _ = scene.App.Focus(scene.Before);
        Press(1);
        Handle<UiNode> room = Focused();
        Press(2);

        Assert.True(right.IsNone);
        Assert.Equal(scene.Segment(0).Node, left);
        Assert.Equal(new DateTime(2000, 2, 5, 13, 5, 0), value.Peek());
        Assert.Equal((scene.Segment(6).Node, scene.Segment(12).Node), (start, end));
        Assert.Equal((scene.Segment(12).Node, scene.Segment(12).Node), (room, Focused()));
    }

    /// <summary>
    /// Control+V and Shift+Insert read the text of a date and a time into the segments, and text that is not one leaves them and is
    /// unreadable; Control+C and Control+Insert write the value of the segments as the field's text, and nothing while they make none; a field with seconds reads
    /// and writes them (design §13.1, "文字の解析の使い所"; Issue #1002, PR 3's questions 5 and 11).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no value writing to a signal of problems; another with seconds.
    ///
    /// Steps:
    /// - Put "abc" on the clipboard, focus the month, press Control+V; read the problem and the segments. Put "2/3/2000, 1:05 PM" on
    ///   it, press Control+V, then Enter; read the value. Put "x" on it and press Control+C; read the clipboard. Put "2/3/2000,
    ///   1:05:09 PM" on it, press Shift+Insert in the field with seconds, press Enter, then Control+Insert.
    ///
    /// Expected:
    /// - Unreadable, the segments still the hints; 2000-02-03 13:05; the clipboard "2/3/2000, 1:05 PM" (en's U+202F before PM); the
    ///   second field 2000-02-03 13:05:09, and its text on the clipboard.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Clipboard_PastesAndCopies()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(null);
        Signal<DateTime?> seconds = Signal.Create<DateTime?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() =>
            Row(
                DateTimeField(value, new DateTimeFieldOptions { Problem = problem }),
                DateTimeField(seconds, new DateTimeFieldOptions { ShowSeconds = true })
            )
        );

        _ = scene.App.Clipboard.SetText("abc");
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        (DateInputProblem? unreadable, string[] hints) = (problem.Peek(), scene.Texts()[..6]);
        _ = scene.App.Clipboard.SetText("2/3/2000, 1:05 PM");
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.Clipboard.SetText("x");
        _ = scene.App.Keyboard.Press(Key.C, KeyModifiers.Control);
        string? copied = scene.App.Clipboard.GetText();
        _ = scene.App.Clipboard.SetText("2/3/2000, 1:05:09 PM");
        _ = scene.App.Focus(scene.Segment(6));
        _ = scene.App.Keyboard.Press(Key.Insert, KeyModifiers.Shift);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.Clipboard.SetText("x");
        _ = scene.App.Keyboard.Press(Key.Insert, KeyModifiers.Control);

        Assert.Equal(new DateInputProblem(DateInputError.Unreadable), unreadable);
        Assert.Equal(["mm", "dd", "yyyy", "--", "--", "--"], hints);
        Assert.Equal(new DateTime(2000, 2, 3, 13, 5, 0), value.Peek());
        Assert.Equal("2/3/2000, 1:05\u202FPM", copied);
        Assert.Equal(new DateTime(2000, 2, 3, 13, 5, 9), seconds.Peek());
        Assert.Equal("2/3/2000, 1:05:09\u202FPM", scene.App.Clipboard.GetText());
    }

    /// <summary>
    /// A range's two fields are read together, on Enter and when the focus leaves both: an end before the start is EndBeforeStart
    /// on the end's field, one side alone is unreadable, and neither value is written while there is a problem; two values in order
    /// are written (design §13.1, "日付と時刻の範囲"; Issue #1002, PR 3's question 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range of no value writing to a signal of problems.
    ///
    /// Steps:
    /// - Paste 1/5/2000, 1:05 PM into the start and press Tab into the end: read the values. Press Tab out of both: read. Paste
    ///   1/4/2000, 1:05 PM into the end and press Enter: read. Paste 1/6/2000, 1:05 PM into the end and press Enter: read.
    ///
    /// Expected:
    /// - Nothing written while the focus is in the end; unreadable on the end, nothing written; EndBeforeStart, the end's field
    ///   invalid and the start's not, nothing written; 2000-01-05 13:05 to 2000-01-06 13:05 and no problem.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_ReadsBoth_AndRefusesAnEndBeforeTheStart()
    {
        Signal<DateTime?> start = Signal.Create<DateTime?>(null);
        Signal<DateTime?> end = Signal.Create<DateTime?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeRangeField(start, end, new DateTimeFieldOptions { Problem = problem }));

        _ = scene.App.Clipboard.SetText("1/5/2000, 1:05 PM");
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Tab);
        (DateTime?, DateTime?) inside = (start.Peek(), end.Peek());
        _ = scene.App.Keyboard.Press(Key.Tab);
        (DateInputError?, bool, DateTime?) oneSide = (problem.Peek()?.Kind, scene.IsInvalid(1), start.Peek());
        _ = scene.App.Clipboard.SetText("1/4/2000, 1:05 PM");
        _ = scene.App.Focus(scene.Segment(6));
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Enter);
        (DateInputError?, bool, bool, DateTime?, DateTime?) before = (
            problem.Peek()?.Kind,
            scene.IsInvalid(0),
            scene.IsInvalid(1),
            start.Peek(),
            end.Peek()
        );
        _ = scene.App.Clipboard.SetText("1/6/2000, 1:05 PM");
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal((null, null), inside);
        Assert.Equal((DateInputError.Unreadable, true, null), oneSide);
        Assert.Equal((DateInputError.EndBeforeStart, false, true, null, null), before);
        Assert.Equal((new DateTime(2000, 1, 5, 13, 5, 0), new DateTime(2000, 1, 6, 13, 5, 0)), (start.Peek(), end.Peek()));
        Assert.Null(problem.Peek());
    }

    /// <summary>
    /// A time picker's field has the segments of jm, reads the text of a time on the clipboard with DateFormatter's time parsing,
    /// and writes a time (design §13.1, "3 つ目が公開するもの", "TimePicker", and "文字の解析の使い所").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A time picker of no value.
    ///
    /// Steps:
    /// - Read its segments; put "1:05 PM" on the clipboard, focus the hour, press Control+V and Enter; then Up on the minutes and
    ///   Enter.
    ///
    /// Expected:
    /// - --, --, --; 13:05; 13:06.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TimePickerField_ReadsAndWritesATime()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => TimePicker(value));

        string[] empty = scene.Texts();
        _ = scene.App.Clipboard.SetText("1:05 PM");
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Enter);
        TimeOnly? pasted = value.Peek();
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(["--", "--", "--"], empty);
        Assert.Equal((new TimeOnly(13, 5), new TimeOnly(13, 6)), (pasted, value.Peek()));
    }

    /// <summary>
    /// The order of the segments is the locale's: ja's y/M/d H:mm has no day period and an hour of 24; the look of each segment
    /// receives what it holds, and the look of the field the row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05 in ja, whose Segment look records each kind and whose Field look wraps the row.
    ///
    /// Steps:
    /// - Read the segments' text, the kinds the look received, and whether the field's look holds the segments.
    ///
    /// Expected:
    /// - 2000, 1, 5, 13, 05; year, month, day, hour, minute; the look holds them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Locale_OrdersTheSegments_AndTheLooksAreCalled()
    {
        var kinds = new List<DateTimeSegment>();
        Element look = default;
        var options = new DateTimeFieldOptions
        {
            Segment = (kind, content) =>
            {
                kinds.Add(kind);
                return Box(content);
            },
            Field = row => look = Box(row),
        };
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(Signal.Create<DateTime?>(Afternoon), options), CldrLocales.Ja);

        Assert.Equal(["2000", "1", "5", "13", "05"], scene.Texts());
        Assert.Equal([DateTimeSegment.Year, DateTimeSegment.Month, DateTimeSegment.Day, DateTimeSegment.Hour, DateTimeSegment.Minute], kinds);
        Assert.True(scene.App.Tree.Nodes.GetRef(look.Node).FirstChild != default);
    }

    /// <summary>
    /// A field whose Use24HourFormat is null follows the window's setting (Localization.Use24HourFormat): when it changes, the
    /// segments are made again in the other form of the hours from the value, which a segment emptied before it no longer changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05:30 in en, the window's setting off.
    ///
    /// Steps:
    /// - Read the segments; focus the minutes, press Backspace, and focus the box after the field (unreadable); turn the window's
    ///   setting on; read the segments again; focus the month, then the box after the field.
    ///
    /// Expected:
    /// - 1, 5, 2000, 1, 05, PM; then 1, 5, 2000, 13, 05; the value still 2000-01-05 13:05:30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheWindowsHours_AreFollowed()
    {
        var written = new DateTime(2000, 1, 5, 13, 5, 30);
        Signal<DateTime?> value = Signal.Create<DateTime?>(written);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value));

        string[] twelve = scene.Texts();
        _ = scene.App.Focus(scene.Segment(4));
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Focus(scene.After);
        scene.App.SetUse24HourFormat(true);
        _ = scene.App.PumpAndSettle();
        string[] twentyFour = scene.Texts();
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Focus(scene.After);

        Assert.Equal(["1", "5", "2000", "1", "05", "PM"], twelve);
        Assert.Equal(["1", "5", "2000", "13", "05"], twentyFour);
        Assert.Equal(written, value.Peek());
    }

    /// <summary>
    /// What assistive technology reads, in the shape chosen after spike S3 (design §13.1, "区切られた欄", "a11y"; Issue #1002, comment 7643323527):
    /// the field a group, required and invalid as it is; each segment a spin button named by its kind, its text the value, its
    /// number in its range; a range's fields named Start Date and End Date; Increment and Decrement step a segment. The pattern's text between the segments is not
    /// read (Issue #2094: NVDA read each "/" and ":" as a dialog that has the field opened).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required field of 2000-01-05 13:05; a range of no value.
    ///
    /// Steps:
    /// - Read the field's role and states, each segment's name, value, and range; the range's empty start month; the range's
    ///   fields' names. Increment the month
    ///   through the node's handler and read its value.
    ///
    /// Expected:
    /// - A group, required; Month 1 [1..12], Day 5 [1..31], Year 2000 [1..9999], Hour 1 [1..12], Minute 05 [0..59], AM/PM PM
    ///   [0..1]; the range's empty start month Month mm [1..12] at 1, its least, as a rating with no value gives 0; Start Date
    ///   and End Date; after the increment, 2. No text is in the accessibility tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_GroupOfSpinButtons()
    {
        await using Scene scene = await Scene.StartAsync(() =>
            Row(
                DateTimeField(Signal.Create<DateTime?>(Afternoon), new DateTimeFieldOptions { Required = true }),
                DateTimeRangeField(Signal.Create<DateTime?>(null), Signal.Create<DateTime?>(null))
            )
        );

        Element field = scene.App.FindByRole(SemanticsRole.Group)[0];
        AccessibilityNodeInfo group = scene.App.AccessibilityOf(field);
        string[] segments =
        [
            .. Enumerable
                .Range(0, 6)
                .Select(i => scene.App.AccessibilityOf(scene.Segment(i)))
                .Select(a => $"{a.Name} {a.Value} [{a.Range?.Minimum}..{a.Range?.Maximum}] {a.Range?.Value}"),
        ];
        AccessibilityNodeInfo empty = scene.App.AccessibilityOf(scene.Segment(6));
        string?[] names = [.. scene.App.FindByRole(SemanticsRole.Group).Skip(1).Select(e => scene.App.AccessibilityOf(e).Name)];
        AccessibilityTree tree = scene.App.AccessibilityTree();
        tree.Increment(tree.Find(scene.Segment(0).Node)!);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(SemanticsRole.Group, group.Role);
        Assert.Equal(SemanticsStates.Required, group.States & (SemanticsStates.Required | SemanticsStates.Invalid));
        Assert.Equal(
            ["Month 1 [1..12] 1", "Day 5 [1..31] 5", "Year 2000 [1..9999] 2000", "Hour 1 [1..12] 1", "Minute 05 [0..59] 5", "AM/PM PM [0..1] 1"],
            segments
        );
        Assert.Equal(("Month", "mm", 1d, 1d, 12d), (empty.Name, empty.Value, empty.Range?.Value, empty.Range?.Minimum, empty.Range?.Maximum));
        Assert.Contains("Start Date", names);
        Assert.Contains("End Date", names);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Text));
        Assert.Equal("2", scene.App.AccessibilityOf(scene.Segment(0)).Value);
    }

    /// <summary>
    /// In a form field, the field relates the form field to its group and reports the text of each problem, which the form field
    /// shows as the group's error message (design §13.1, "行 B9 の `Field` との結び方", "誤り"); the form field's Required makes empty
    /// segments a problem, and an app's <see cref="DateTimeFieldOptions.Message"/> takes the strings' place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 2000-01-05 13:05 in a field that is not required itself, takes dates up to 2000-01-31, and disables 2000-01-10, in a
    ///   required form field labelled "When"; a second field, empty and required, whose options write the problem's kind.
    ///
    /// Steps:
    /// - Empty the minutes, press Enter. Type 05 into them and 2 into the month, Enter. Type 1 into the month and 10 into the day,
    ///   Enter. Empty every segment, Enter. Read the form field's message and the group after each.
    /// - Press Enter in the second field; read its form field's message.
    ///
    /// Expected:
    /// - The group is labelled by "When" and required throughout, invalid with the message as its error message.
    /// - "Invalid format."; "2/5/2000 is outside the range 1/1/1900 to 1/31/2000."; "This date can't be chosen."; "This field is
    ///   required."; "Bad Empty".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_TheGroupIsRelated_AndTheProblemsAreText()
    {
        FieldParts parts = default;
        FieldParts other = default;
        var options = new DateTimeFieldOptions { Max = new DateOnly(2000, 1, 31), DayDisabled = static d => d == new DateOnly(2000, 1, 10) };
        var bad = new DateTimeFieldOptions { Required = true, Message = static p => "Bad " + p.Kind };
        await using Scene scene = await Scene.StartAsync(() =>
            Row(
                Field(
                    Elements.Text("When"),
                    () => DateTimeField(Signal.Create<DateTime?>(Afternoon), options),
                    new FieldOptions { Required = true, Layout = p => Laid(parts = p) }
                ),
                Field(default, () => DateTimeField(Signal.Create<DateTime?>(null), bad), new FieldOptions { Layout = p => Laid(other = p) })
            )
        );
        var seen = new List<(string?, bool, bool, bool)>();
        void Enter()
        {
            _ = scene.App.Keyboard.Press(Key.Enter);
            _ = scene.App.PumpAndSettle();
            AccessibilityNodeInfo group = scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.Group)[0]);
            seen.Add(
                (
                    Message(scene, parts),
                    group.States.HasFlag(SemanticsStates.Invalid),
                    group.States.HasFlag(SemanticsStates.Required),
                    group.ErrorMessage.Equals(parts.Message!.Value)
                )
            );
        }

        _ = scene.App.Focus(scene.Segment(4));
        _ = scene.App.Keyboard.Press(Key.Back);
        Enter();
        _ = scene.App.Keyboard.Type("05");
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("2");
        Enter();
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("1");
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("10");
        Enter();
        for (int i = 0; i < 6; i++)
        {
            _ = scene.App.Focus(scene.Segment(i));
            _ = scene.App.Keyboard.Press(Key.Delete);
        }

        Enter();
        _ = scene.App.Focus(scene.Segment(6));
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([parts.Label!.Value], scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.Group)[0]).LabelledBy);
        Assert.Equal(
            [
                ("Invalid format.", true, true, true),
                ("2/5/2000 is outside the range 1/1/1900 to 1/31/2000.", true, true, true),
                ("This date can't be chosen.", true, true, true),
                ("This field is required.", true, true, true),
            ],
            seen
        );
        Assert.Equal("Bad Empty", Message(scene, other));
    }

    /// <summary>
    /// A range's two fields are one group in a form field, which the form field's label names and its error marks (question 4 of the
    /// hookup to row B9); outside a form, Enter reads the fields first and then runs the form field's validation once, whose rule sees
    /// the values read (question 5; Issue #1280).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range of 2000-01-05 13:05 to the same, in a form field labelled "Stay" whose validation refuses a start on the 7th and
    ///   keeps the day of each start its rule sees.
    ///
    /// Steps:
    /// - Type 03 into the end's day and press Enter; read the groups and the message.
    /// - Type 09 into the end's day and 07 into the start's, press Enter; read the start, the message, and the days seen.
    ///
    /// Expected:
    /// - The outer group labelled by "Stay" and invalid, the end's group invalid and the start's not; "The end is before the start.".
    /// - 2000-01-07 13:05 and "Taken"; 5 (the first Enter, which reads no range) and then 7 once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_ARangeIsOneGroup_AndEnterValidatesTheValuesRead()
    {
        Signal<DateTime?> start = Signal.Create<DateTime?>(Afternoon);
        Signal<DateTime?> end = Signal.Create<DateTime?>(Afternoon);
        var seen = new List<int?>();
        var validation = new FieldValidation<DateTime?>(start, v =>
        {
            seen.Add(v?.Day);
            return v?.Day == 7 ? "Taken" : null;
        });
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Field(
                Elements.Text("Stay"),
                () => DateTimeRangeField(start, end),
                new FieldOptions { Validation = validation, Layout = p => Laid(parts = p) }
            )
        );

        _ = scene.App.Focus(scene.Segment(7));
        _ = scene.App.Keyboard.Type("03");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo outer = scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.Group)[0]);
        (bool, bool) sides = (scene.IsInvalid(1), scene.IsInvalid(2));
        string? range = Message(scene, parts);
        _ = scene.App.Focus(scene.Segment(7));
        _ = scene.App.Keyboard.Type("09");
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("07");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([parts.Label!.Value], outer.LabelledBy);
        Assert.True(outer.States.HasFlag(SemanticsStates.Invalid));
        Assert.Equal((false, true), sides);
        Assert.Equal("The end is before the start.", range);
        Assert.Equal((new DateTime(2000, 1, 7, 13, 5, 0), "Taken"), (start.Peek(), Message(scene, parts)));
        Assert.Equal([5, 7], seen);
    }

    /// <summary>
    /// With a validation that runs when the focus leaves and a look that wraps the row, the field reads its segments first, on the
    /// row the form field relates to, and the form field's validation then runs once, on the value read (design §13.1,
    /// "フォーカスが離れた時と Enter の順"; Issue #1280; review of PR #1274, point 1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 2000-01-05 13:05 in a field whose look wraps the row in a box, in a form field whose validation runs when the focus leaves,
    ///   refuses the 7th with "Taken", and keeps the day of each value its rule sees.
    ///
    /// Steps:
    /// - Type 07 into the day and move the focus to the box after the field; read the days seen, the value, and the message.
    /// - Type 09 into the day and move the focus out again; read them again.
    ///
    /// Expected:
    /// - 7 seen once; 2000-01-07 13:05 and "Taken".
    /// - 9 seen once; 2000-01-09 13:05 and no message.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_TheFocusLeaving_ValidatesTheValueRead()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        var seen = new List<int?>();
        var validation = new FieldValidation<DateTime?>(
            value,
            v =>
            {
                seen.Add(v?.Day);
                return v?.Day == 7 ? "Taken" : null;
            },
            ValidationTiming.OnBlur
        );
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Field(
                Elements.Text("When"),
                () => DateTimeField(value, new DateTimeFieldOptions { Field = static row => Box(row) }),
                new FieldOptions { Validation = validation, Layout = p => Laid(parts = p) }
            )
        );

        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("07");
        _ = scene.App.Focus(scene.After);
        _ = scene.App.PumpAndSettle();
        int?[] first = [.. seen];
        (DateTime?, string?) taken = (value.Peek(), Message(scene, parts));
        seen.Clear();
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("09");
        _ = scene.App.Focus(scene.After);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([7], first);
        Assert.Equal((new DateTime(2000, 1, 7, 13, 5, 0), "Taken"), taken);
        Assert.Equal([9], seen);
        Assert.Equal((new DateTime(2000, 1, 9, 13, 5, 0), string.Empty), (value.Peek(), Message(scene, parts)));
    }

    /// <summary>
    /// The field of a time takes the same way into a form field as the field of a date and a time (question 6 of the hookup to row
    /// B9; review of PR #1269, point 3): its group is labelled by the form field, and its problems are the form field's message.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A time picker of 13:05, whose field is the field of a time, in a required form field labelled "At".
    ///
    /// Steps:
    /// - Empty the minutes, press Enter; read the message and the group.
    /// - Empty every segment, press Enter; read the message.
    /// - Put "2:10 PM" on the clipboard, focus the hour, press Control+V and Enter; read the value and the message.
    ///
    /// Expected:
    /// - "Invalid format."; the group labelled by "At", required, and invalid with the message as its error message.
    /// - "This field is required.".
    /// - 14:10 and no message.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_ATimesField_IsRelated_AndItsProblemsAreText()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(13, 5));
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Field(Elements.Text("At"), () => TimePicker(value), new FieldOptions { Required = true, Layout = p => Laid(parts = p) })
        );

        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        string? unreadable = Message(scene, parts);
        AccessibilityNodeInfo group = scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.Group)[0]);
        for (int i = 0; i < 3; i++)
        {
            _ = scene.App.Focus(scene.Segment(i));
            _ = scene.App.Keyboard.Press(Key.Delete);
        }

        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        string? empty = Message(scene, parts);
        _ = scene.App.Clipboard.SetText("2:10 PM");
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("Invalid format.", "This field is required."), (unreadable, empty));
        Assert.Equal([parts.Label!.Value], group.LabelledBy);
        Assert.Equal(
            (true, true, true),
            (
                group.States.HasFlag(SemanticsStates.Required),
                group.States.HasFlag(SemanticsStates.Invalid),
                group.ErrorMessage.Equals(parts.Message!.Value)
            )
        );
        Assert.Equal((new TimeOnly(14, 10), string.Empty), (value.Peek(), Message(scene, parts)));
    }

    /// <summary>
    /// When the locale changes, the segments are made again in the new order, and the group stays the node the form field relates to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field in a form field labelled "When", under a signal of the locale's data, "en".
    ///
    /// Steps:
    /// - Read the group and the first segment's name; write ja's data; read them again.
    ///
    /// Expected:
    /// - The same group, labelled by "When" both times; the first segment Month, then 年 (ja's y/M/d, named in ja's strings).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_TheLocaleChanging_KeepsTheGroup()
    {
        Signal<LocaleData> locale = Signal.Create(CldrLocales.En);
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Localization.Data.Provide(locale, () =>
                Field(
                    Elements.Text("When"),
                    () => DateTimeField(Signal.Create<DateTime?>(Afternoon)),
                    new FieldOptions { Layout = p => Laid(parts = p) }
                )
            )
        );
        Element group = scene.App.FindByRole(SemanticsRole.Group)[0];
        string? enFirst = scene.App.AccessibilityOf(scene.Segment(0)).Name;

        locale.Set(CldrLocales.Ja);
        _ = scene.App.PumpAndSettle();

        Assert.True(group.Node == scene.App.FindByRole(SemanticsRole.Group)[0].Node);
        Assert.Equal([parts.Label!.Value], scene.App.AccessibilityOf(group).LabelledBy);
        Assert.Equal(("Month", "年"), (enFirst, scene.App.AccessibilityOf(scene.Segment(0)).Name));
    }

    // The text a form field shows, "" for none.
    private static string? Message(Scene scene, FieldParts parts) => scene.App.AccessibilityOf(parts.Message!.Value).Name ?? string.Empty;

    // The form field's parts in a column, which a test keeps to read the label and the message.
    private static Element Laid(FieldParts parts)
    {
        var children = new List<Element>();
        if (parts.Label is { } label)
        {
            children.Add(label);
        }

        children.Add(parts.Control);
        if (parts.Message is { } message)
        {
            children.Add(message);
        }

        return Column([.. children]);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element before, Element after) => (App, Before, After) = (app, before, after);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        public static async Task<Scene> StartAsync(Func<Element> field, LocaleData? locale = null)
        {
            Element before = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box()
                        .Width(20)
                        .Height(20)
                        .Focusable()
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "before" });
                    Element made = field();
                    after = Box().Width(20).Height(20).Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "after" });
                    return Column(before, made, after);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 900,
                    Height = 400,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, after);
        }

        // The segments in the order of the tree, over every field of the scene.
        public Element Segment(int index) => App.FindByRole(SemanticsRole.SpinButton)[index];

        public string[] Texts() => [.. App.FindByRole(SemanticsRole.SpinButton).Select(s => App.AccessibilityOf(s).Value ?? string.Empty)];

        // The texts between the segments of a field: the text nodes of its row that are not in a segment. The row is the parent of
        // the field's first segment (one field's group holds the row its segments are made in again).
        public string[] Between(int field)
        {
            Element group = App.FindByRole(SemanticsRole.Group)[field];
            Handle<UiNode> row = App.FindByRole(SemanticsRole.SpinButton)
                .Select(s => App.Tree.Nodes.GetRef(s.Node).Parent)
                .First(p => Within(p, group.Node));
            var texts = new List<string>();
            for (Handle<UiNode> child = App.Tree.Nodes.GetRef(row).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                if (App.Tree.Nodes.GetRef(child).Text is { } leaf)
                {
                    texts.Add(leaf.Text.ToString());
                }
            }

            return [.. texts];
        }

        public bool Within(Handle<UiNode> node, Handle<UiNode> ancestor)
        {
            for (Handle<UiNode> at = node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (at == ancestor)
                {
                    return true;
                }
            }

            return false;
        }

        public bool IsInvalid(int field) => (App.AccessibilityOf(App.FindByRole(SemanticsRole.Group)[field]).States & SemanticsStates.Invalid) != 0;

        public string FocusedName() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Name ?? string.Empty;

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
