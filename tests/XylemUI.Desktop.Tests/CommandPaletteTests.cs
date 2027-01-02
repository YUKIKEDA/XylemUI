using System.Reflection;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The command palette (row B8, design §13.1, "The command palette"): the actions it lists, its search and order, its keys, what a
// choice does and in which order, how it closes, its place in the window, its rows' signals, and its accessibility. The scores are
// tested in PaletteSearchTests. The field and the rows shape text, so the tests run where the text library is built. The window is
// 400 × 500 and each row is 20 high, so every action fits the list; the actions of the tests are registered as palette_tests::*.
public sealed class CommandPaletteTests
{
    /// <summary>
    /// The palette lists, by title, the registered actions that the node focused before it opened can take, without the hidden
    /// namespaces and types; the focus goes to its field, and the first row is selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focused box with handlers of Copy, Paste, Undo, and Save, whose title is "Write file"; Lonely has no handler. A palette
    ///   that hides the type of Undo; then one that hides the namespace of all of them and
    ///   the engine's <c>focus</c>, whose actions the window takes.
    ///
    /// Steps:
    /// - Open the first and read the rows, the selected one, and the focus. Open the second and read the rows.
    ///
    /// Expected:
    /// - The titles of Copy, Paste, and Save, in the ordinal order of the titles; no Undo, no Lonely, no <c>palette::Toggle</c>; the
    ///   first selected; the focus in the combo box. The second lists none of them.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Open_ListsTheActionsTheFocusCanTake_ByTitle()
    {
        await using (Palette palette = await Palette.StartAsync(new CommandPaletteOptions { HiddenTypes = [typeof(Undo)] }))
        {
            palette.Open();

            Assert.Equal([Save.Title, Copy.Title, Paste.Title], palette.Shown());
            Assert.Equal(Save.Title, palette.Selected());
            Assert.Equal(palette.Field().Node, palette.App.Tree.MainWindow.Focus.Focused);
        }

        await using (
            Palette hidden = await Palette.StartAsync(new CommandPaletteOptions { HiddenNamespaces = ["palette_tests", "palette", "focus"] })
        )
        {
            hidden.Open();

            Assert.Empty(hidden.Shown());
        }
    }

    /// <summary>
    /// Typing keeps the actions whose title or English name matches, the better match first; the actions used before stay ahead of
    /// better matches; clearing the text lists every action again, the used ones first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A palette with Undo and then Paste as the used actions, open.
    ///
    /// Steps:
    /// - Read the rows; type "p" and read them; replace the text with "copy", and with "save", and read them after each (the name
    ///   of Save has it, its title "Write file" does not).
    ///
    /// Expected:
    /// - Undo, Paste, then the others by title. With "p", every action (the namespace has a p), Undo and Paste still first. With
    ///   "copy", Copy alone. With "save", Save alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_FiltersByTitleAndName_UsedActionsFirst()
    {
        await using Palette palette = await Palette.StartAsync(new CommandPaletteOptions { Recent = [Undo.Name, Paste.Name] });
        palette.Open();
        string[] opened = palette.Shown();
        palette.Type("p");
        string[] first = palette.Shown();
        palette.Clear();
        palette.Type("copy");
        string[] copy = palette.Shown();
        palette.Clear();
        palette.Type("save");

        Assert.Equal([Undo.Title, Paste.Title, Save.Title, Copy.Title], opened);
        Assert.Equal([Undo.Title, Paste.Title], first[..2]);
        Assert.Equal(4, first.Length);
        Assert.Equal([Copy.Title], copy);
        Assert.Equal([Save.Title], palette.Shown());
    }

    /// <summary>
    /// The keys move the selection and stop at the ends, and typing selects the first row again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open palette with the four actions: Save, Copy, Paste, Undo, by title.
    ///
    /// Steps:
    /// - Press Up, Down, Control+End, Down, Control+Home, PageDown, PageUp, reading the selected row after each; press Down and type
    ///   "p".
    ///
    /// Expected:
    /// - Save, Copy, Undo, Undo, Save, Undo, Save (a page is longer than the list); after typing, the first row shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheSelection_AndStopAtTheEnds()
    {
        await using Palette palette = await Palette.StartAsync();
        palette.Open();
        var seen = new List<string?>();
        (Key Key, KeyModifiers Modifiers)[] keys =
        [
            (Key.Up, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.End, KeyModifiers.Control),
            (Key.Down, KeyModifiers.None),
            (Key.Home, KeyModifiers.Control),
            (Key.PageDown, KeyModifiers.None),
            (Key.PageUp, KeyModifiers.None),
        ];
        foreach ((Key key, KeyModifiers modifiers) in keys)
        {
            palette.Press(key, modifiers);
            seen.Add(palette.Selected());
        }

        palette.Press(Key.Down);
        palette.Type("p");

        Assert.Equal([Save.Title, Copy.Title, Undo.Title, Undo.Title, Save.Title, Undo.Title, Save.Title], seen);
        Assert.Equal(palette.Shown()[0], palette.Selected());
    }

    /// <summary>
    /// Choosing with Enter or with a press on a row closes the palette, gives the focus back, dispatches the action from the node
    /// focused before, and tells the app its name; the next opening lists it first, and only as many as the most are kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A palette that keeps two used actions. The handlers log the action with the signal and the focus as they are when it comes.
    ///
    /// Steps:
    /// - Open, type "copy", press Enter. Open, press the row of Undo. Open, type "paste", press Enter. Open and read the rows.
    ///
    /// Expected:
    /// - Each action arrived once, with the palette closed and the focus on the node before; OnUsed heard of the names in the order
    ///   chosen, after the actions. The rows: Paste, Undo, then Save and Copy by title.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Choose_ClosesRestoresTheFocusAndThenDispatches()
    {
        Palette palette = null!;
        palette = await Palette.StartAsync(new CommandPaletteOptions { MaxRecent = 2, OnUsed = name => palette.Log.Add($"used {name}") });
        await using Palette owned = palette;

        palette.Open();
        palette.Type("copy");
        palette.Press(Key.Enter);
        bool closed = palette.App.Popups.Count == 0;
        palette.Open();
        (int X, int Y) undo = palette.App.CenterOf(palette.RowOf(Undo.Title));
        palette.App.Pointer.Click(undo.X, undo.Y);
        _ = palette.App.PumpAndSettle();
        palette.Open();
        palette.Type("paste");
        palette.Press(Key.Enter);
        palette.Open();

        Assert.True(closed);
        Assert.Equal(
            ["Copy closed focused", $"used {Copy.Name}", "Undo closed focused", $"used {Undo.Name}", "Paste closed focused", $"used {Paste.Name}"],
            palette.Log
        );
        Assert.Equal([Paste.Title, Undo.Title, Save.Title, Copy.Title], palette.Shown());
    }

    /// <summary>
    /// Toggle opens the palette from wherever the focus is and closes it; Esc and a press outside close it too. Each gives the focus
    /// back and dispatches nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed palette, <c>palette::Toggle</c> bound to Ctrl+Shift+P, and the focus on a box beside the palette's anchor.
    ///
    /// Steps:
    /// - Three times: press Ctrl+Shift+P; then close with Ctrl+Shift+P, with Esc after typing "co", and with a press at (5, 5).
    ///
    /// Expected:
    /// - Open after the key each time; after each closing no popup, false in the signal, the focus on the box, and no action.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ToggleEscAndAPressOutside_CloseWithNoAction()
    {
        await using Palette palette = await Palette.StartAsync();
        _ = palette.App.Keymap.Bind("ctrl-shift-p", new CommandPaletteActions.Toggle());
        Action[] closings =
        [
            () => palette.Press(Key.P, KeyModifiers.Control | KeyModifiers.Shift),
            () =>
            {
                palette.Type("co");
                palette.Press(Key.Escape);
            },
            () =>
            {
                palette.App.Pointer.Click(5, 5);
                _ = palette.App.PumpAndSettle();
            },
        ];

        foreach (Action close in closings)
        {
            palette.Press(Key.P, KeyModifiers.Control | KeyModifiers.Shift);
            Assert.True(palette.IsOpen.Get());
            Assert.Single(palette.App.Popups);
            close();

            Assert.False(palette.IsOpen.Get());
            Assert.Empty(palette.App.Popups);
            Assert.Equal(palette.Target.Node, palette.App.Tree.MainWindow.Focus.Focused);
        }

        Assert.Empty(palette.Log);
    }

    /// <summary>
    /// A part of the window that binds the palette's keys in its own context takes them first, although the palette's row was added
    /// after it; without the part's row the same keys open the palette from the same focus (the owner's condition, design §13.1,
    /// "Opening and closing").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed palette, the focus on a box with the context <c>Part</c>, Ctrl+Shift+P bound to Save in <c>Part</c>, and then to
    ///   <c>palette::Toggle</c> in <c>Window</c>.
    ///
    /// Steps:
    /// - Press Ctrl+Shift+P; remove the part's row and press it again.
    ///
    /// Expected:
    /// - Save is dispatched and the palette stays closed; then the palette opens, and no more action is dispatched.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task APartWithTheSameKeys_TakesThemBeforeThePalette()
    {
        await using Palette palette = await Palette.StartAsync();
        _ = palette.Target.KeyContext("Part");
        KeyBinding part = palette.App.Keymap.Bind("ctrl-shift-p", new Save(), "Part");
        _ = palette.App.Keymap.Bind("ctrl-shift-p", new CommandPaletteActions.Toggle(), "Window");

        palette.Press(Key.P, KeyModifiers.Control | KeyModifiers.Shift);
        Assert.False(palette.IsOpen.Get());
        Assert.Equal(["Save closed focused"], palette.Log);

        Assert.True(palette.App.Keymap.Remove(part));
        palette.Press(Key.P, KeyModifiers.Control | KeyModifiers.Shift);
        Assert.True(palette.IsOpen.Get());
        Assert.Single(palette.Log);
    }

    /// <summary>
    /// When nothing matches, the list is hidden and "No results found" shows in its place, the field is not expanded, Enter does
    /// nothing, and Esc still closes; a text that matches shows the list again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open palette.
    ///
    /// Steps:
    /// - Type "zz" and press Enter; read the rows, the texts, and the field. Clear the text and read the rows. Type "zz", press Esc.
    ///
    /// Expected:
    /// - No row, the text shown once, not expanded, the palette still open; then four rows, expanded, and the text gone; after Esc
    ///   closed, and no action at all.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoMatch_ShowsTheTextInPlaceOfTheList()
    {
        await using Palette palette = await Palette.StartAsync();
        palette.Open();
        palette.Type("zz");
        palette.Press(Key.Enter);
        (int, int, bool?, bool) none = (palette.Shown().Length, palette.NoResults(), palette.Expanded(), palette.IsOpen.Get());
        palette.Clear();
        (int, int, bool?) all = (palette.Shown().Length, palette.NoResults(), palette.Expanded());
        palette.Type("zz");
        palette.Press(Key.Escape);

        Assert.Equal((0, 1, (bool?)false, true), none);
        Assert.Equal((4, 0, (bool?)true), all);
        Assert.Empty(palette.App.Popups);
        Assert.Empty(palette.Log);
    }

    /// <summary>
    /// A row's signals follow the action it shows: the matched positions tell their readers when they change though the title stays,
    /// are in order and each once, and are empty when only the English name matched; a reader sees the title and the positions change
    /// together.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A palette whose rows log, in one effect, the title with the characters at the matched positions. The row of
    ///   Copy is alone while "copy" is typed.
    ///
    /// Steps:
    /// - Open and read the positions; type "cop"; clear the row's log; type "y"; read the log. Replace the text with "copy cop" and read the positions.
    ///   Replace it with "save" and read them. Empty the field and read them.
    ///
    /// Expected:
    /// - None while the field is empty. After "y" the log has one entry: the same title with "copy" marked. "copy cop" marks the same four characters once. "save"
    ///   shows "Write file" with nothing marked. In no entry is a position past the title's end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Matches_TellTheirReaders_WhenOnlyThePositionsChange()
    {
        CommandPaletteRow first = null!;
        var log = new List<string>();
        string Marked()
        {
            string title = first.Title.Get();
            return $"{title}|{string.Concat(first.Matches.Get().Select(position => title[position]))}";
        }

        await using Palette palette = await Palette.StartAsync(
            new CommandPaletteOptions
            {
                Row = row =>
                {
                    if (first is null)
                    {
                        first = row;
                        _ = Effect.Create(() => log.Add(Marked()));
                    }

                    return Box(Elements.Text(row.Title.Get)).Height(20);
                },
            }
        );
        palette.Open();
        int opened = first.Matches.Get().Count;
        palette.Type("cop");
        log.Clear();
        palette.Type("y");
        string[] typed = [.. log];
        int[] positions = [.. first.Matches.Get()];
        palette.Type(" cop");
        string twice = Marked();
        palette.Clear();
        int emptied = first.Matches.Get().Count;
        palette.Type("save");

        Assert.Equal((0, 0), (opened, emptied));
        Assert.Equal([$"{Copy.Title}|copy"], typed);
        Assert.Equal([.. positions.Order().Distinct()], positions);
        Assert.Equal($"{Copy.Title}|copy", twice);
        Assert.Equal($"{Save.Title}|", Marked());
    }

    /// <summary>
    /// Assistive technology reads the dialog and the field, an editable combo box, by the hint; the field controls the list and has the
    /// selected row as its active descendant; a row is named by its title and described by the keys of its action, which follow the keymap.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A palette, and Copy bound to Ctrl+K.
    ///
    /// Steps:
    /// - Open; read the dialog, the field, the list, and the row of Copy. Press Down and read the active descendant. Bind Paste to Ctrl+L and
    ///   settle; read the row of Paste. Collapse the field as assistive technology does.
    ///
    /// Expected:
    /// - One dialog, named "Type a command". The field: a combo box of the same name, expanded. One list box. Copy's row is described by its keys' text, and is the
    ///   active descendant after Down; Paste's description is its keys' text after the binding, and empty before. After Collapse the
    ///   palette is closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsAComboBoxOfNamedRows()
    {
        await using Palette palette = await Palette.StartAsync();
        _ = palette.App.Keymap.Bind("ctrl-k", new Copy());
        palette.Open();
        Element field = palette.Field();
        AccessibilityNodeInfo info = palette.App.AccessibilityOf(field);
        string? before = palette.App.AccessibilityOf(palette.RowOf(Paste.Title)).Description;
        palette.Press(Key.Down);
        _ = palette.App.Keymap.Bind("ctrl-l", new Paste());
        _ = palette.App.PumpAndSettle();

        Assert.Equal("Type a command", palette.App.AccessibilityOf(Assert.Single(palette.App.FindByRole(SemanticsRole.Dialog))).Name);
        Assert.Equal("Type a command", info.Name);
        Assert.True(info.IsExpanded);
        Assert.Single(palette.App.FindByRole(SemanticsRole.ListBox));
        Assert.Equal("Ctrl+K", palette.App.AccessibilityOf(palette.RowOf(Copy.Title)).Description);
        Assert.True(string.IsNullOrEmpty(before));
        Assert.Equal("Ctrl+L", palette.App.AccessibilityOf(palette.RowOf(Paste.Title)).Description);
        Assert.Equal(palette.RowOf(Copy.Title).Node, palette.App.AccessibilityOf(field).ActiveDescendant.Node);
        AccessibilityTree tree = palette.App.Tree.MainWindow.Accessibility;
        tree.SetExpanded(tree.Find(field.Node)!, open: false);
        _ = palette.App.PumpAndSettle();
        Assert.False(palette.IsOpen.Get());
    }

    /// <summary>
    /// The list tells assistive technology the number of the actions the search keeps, and each row its place among them, which follows
    /// the search and the scroll (design §4.4.1, "Level, place, and count"; Issue #1611).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open palette of four actions, Copy, Paste, Save, and Undo in some order, with rows 150 high, so that the list, 374 high,
    ///   scrolls.
    ///
    /// Steps:
    /// - Read the list's count and the place of the active descendant; press Down, then Ctrl+End, and read them after each. Type
    ///   "copy", which only Copy matches, and read them.
    ///
    /// Expected:
    /// - 1 of 4, 2 of 4, 4 of 4, and 1 of 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TheRowsPlaces_AreAmongTheActionsKept()
    {
        await using Palette palette = await Palette.StartAsync(
            new CommandPaletteOptions { Row = static row => Box(Elements.Text(row.Title.Get)).Height(150) }
        );

        (int Place, int Count) Read()
        {
            AccessibilityNodeInfo field = palette.App.AccessibilityOf(palette.Field());
            return (
                palette.App.AccessibilityOf(field.ActiveDescendant).PositionInSet,
                palette.App.AccessibilityOf(Assert.Single(field.Controls)).SizeOfSet
            );
        }

        palette.Open();
        (int, int) opened = Read();
        palette.Press(Key.Down);
        (int, int) next = Read();
        palette.Press(Key.End, KeyModifiers.Control);
        (int, int) last = Read();
        palette.Type("copy");
        (int, int) filtered = Read();

        Assert.Equal(((1, 4), (2, 4), (4, 4), (1, 1)), (opened, next, last, filtered));
    }

    /// <summary>
    /// The titles follow the locale while the palette is open: the rows, their names, and the search read the new titles, and the text
    /// typed stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open palette in English over an action whose title is a message, "More" in English and "その他" in Japanese, besides
    ///   the four; "more" typed.
    ///
    /// Steps:
    /// - Read the rows; change the system's locale to Japanese; read the rows, the field's text, and its name. Replace the text with
    ///   "その" and read the rows. Press Enter.
    ///
    /// Expected:
    /// - "More" alone; after the change no title but "その他", which matches by its English name, with "more" still in the field and
    ///   the hint in Japanese; "その" finds it by its new title; Enter dispatches it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LocaleChange_WhileOpen_ReadsTheTitlesAgain()
    {
        await using Palette palette = await Palette.StartAsync(translated: true);
        palette.Open();
        palette.Type("more");
        string[] english = palette.Shown();
        palette.App.SetSystemLocales(["ja"]);
        _ = palette.App.PumpAndSettle();
        string[] japanese = palette.Shown();
        AccessibilityNodeInfo field = palette.App.AccessibilityOf(palette.Field());
        palette.Clear();
        palette.Type("その");
        string[] typed = palette.Shown();
        palette.Press(Key.Enter);

        Assert.Equal(["More"], english);
        Assert.Equal(["その他"], japanese);
        Assert.Equal(("コマンドを入力", "more"), (field.Name, field.Value));
        Assert.Equal(["その他"], typed);
        Assert.Equal(["More closed focused"], palette.Log);
    }

    /// <summary>
    /// The surface's top edge is 80 pixels below the window's, centered across, and stays there as the list shrinks; in a low window
    /// the list shrinks so that the surface ends inside the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A palette whose surface is 200 wide, in a window of 400 × 500; then one in a window of 400 × 160.
    ///
    /// Steps:
    /// - Open the first; read the surface's rectangle; type "copy" and read it again. Open the second; read its surface, and the
    ///   field's height in both.
    ///
    /// Expected:
    /// - The first: top 80, left 100, and with one row lower in height with the same top. The second: top 80, the bottom at most 160,
    ///   and the field as high as in the first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Surface_StaysAt80_AndTheListShrinksInALowWindow()
    {
        Element surface = default;
        var options = new CommandPaletteOptions { Panel = column => surface = column.Width(200) };
        Rect all;
        Rect one;
        float field;
        await using (Palette palette = await Palette.StartAsync(options))
        {
            palette.Open();
            all = palette.RectOf(surface.Node);
            field = palette.RectOf(palette.Field().Node).Height;
            palette.Type("copy");
            one = palette.RectOf(surface.Node);
        }

        await using Palette low = await Palette.StartAsync(options, height: 160);
        low.Open();
        Rect shrunk = low.RectOf(surface.Node);

        Assert.Equal((80f, 100f), (all.Y, all.X));
        Assert.Equal((80f, 100f), (one.Y, one.X));
        Assert.True(one.Height < all.Height, $"{one.Height} < {all.Height}");
        Assert.Equal(80, shrunk.Y);
        Assert.True(shrunk.Y + shrunk.Height <= 160, $"The surface ends at {shrunk.Y + shrunk.Height}.");
        Assert.Equal(field, low.RectOf(low.Field().Node).Height);
    }

    /// <summary>
    /// A press on the surface beside a row leaves the focus in the field, so that typing goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open palette whose surface has a padding of 20.
    ///
    /// Steps:
    /// - Click in the padding, 5 pixels inside the surface's top-left corner; settle; type "copy".
    ///
    /// Expected:
    /// - The palette stays open, the focus stays in the field, and the row of Copy is alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressOnTheSurface_LeavesTheFocusInTheField()
    {
        Element surface = default;
        await using Palette palette = await Palette.StartAsync(
            new CommandPaletteOptions { Panel = column => surface = column.Width(200).Padding(20) }
        );
        palette.Open();
        Rect rect = palette.RectOf(surface.Node);
        palette.App.Pointer.Click((int)rect.X + 5, (int)rect.Y + 5);
        _ = palette.App.PumpAndSettle();
        bool focused = palette.App.Tree.MainWindow.Focus.Focused == palette.Field().Node;
        palette.Type("copy");

        Assert.True(focused);
        Assert.Equal([Copy.Title], palette.Shown());
    }

    /// <summary>
    /// Moving the selection, with matched positions in each row, allocates nothing once the rows are made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open palette with "p" typed, whose rows read every signal in an effect and show no text; warmed up with 100 of the
    ///   iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Down for 5 of every 10 iterations and Up for
    ///   the rest, and pump 16 ms.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DownAndUp_AllocateNothing()
    {
        int read = 0;
        await using Palette palette = await Palette.StartAsync(
            new CommandPaletteOptions
            {
                Row = row =>
                {
                    _ = Effect.Create(() =>
                        read += row.Title.Get().Length + row.Matches.Get().Count + (row.IsSelected.Get() ? 1 : 0) + (row.Keys.Get() is null ? 0 : 1)
                    );
                    return Box().Height(20);
                },
            }
        );
        palette.Open();
        palette.Type("p");

        void Step(int i)
        {
            _ = palette.App.Keyboard.Press(((i % 10) + 10) % 10 < 5 ? Key.Down : Key.Up);
            palette.App.Pump(TimeSpan.FromMilliseconds(16));
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        Assert.NotEqual(0, read);
    }

    /// <summary>
    /// Actions that match are in the order of their scores, not of their titles; an action used before stays ahead of one with a higher
    /// score.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A palette with no used action, and one whose used action is Undo. "past" matches every action through "palette tests", whose
    ///   letters are apart, and Paste through its own four letters in a row, which score more; the titles sort Save ("Write file"),
    ///   Copy, Paste, Undo.
    ///
    /// Steps:
    /// - Open each and type "past"; read the rows.
    ///
    /// Expected:
    /// - Paste, then the three of one score by title: Save, Copy, Undo. With Undo used: Undo, then Paste, Save, Copy.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_OrdersByScore_AfterTheUsedActions()
    {
        await using (Palette palette = await Palette.StartAsync())
        {
            palette.Open();
            palette.Type("past");

            Assert.Equal([Paste.Title, Save.Title, Copy.Title, Undo.Title], palette.Shown());
        }

        await using (Palette used = await Palette.StartAsync(new CommandPaletteOptions { Recent = [Undo.Name] }))
        {
            used.Open();
            used.Type("past");

            Assert.Equal([Undo.Title, Paste.Title, Save.Title, Copy.Title], used.Shown());
        }
    }

    /// <summary>
    /// An action's score is the better of its title's and its English name's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A palette whose box also takes three actions that "zip" matches both in the title and in the name: ZipIt, whose title "Zebra
    ///   mini cap" scores little and whose name "palette tests: zip it" much; Zebra, the other way round, with the title "a zip"; and
    ///   ZooIp, "a zoo ip", which scores between the two in both.
    ///
    /// Steps:
    /// - Open; type "zip"; read the rows.
    ///
    /// Expected:
    /// - "a zip" and "Zebra mini cap" before "a zoo ip": the first would be last by the names, the second by the titles.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_ScoresTheBetterOfTheTitleAndTheName()
    {
        await using Palette palette = await Palette.StartAsync(ranked: true);
        palette.Open();
        palette.Type("zip");

        Assert.Equal([Zebra.Title, ZipIt.Title, ZooIp.Title], palette.Shown());
    }

    /// <summary>
    /// By default the palette hides every namespace of the engine's and the primitives' actions but <c>text</c>, whose actions edit a
    /// text: a new part's namespace is put in one of the two groups.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read the names that <c>ActionAttribute</c> gives the types of XylemUI.Core and XylemUI.Primitives, and the default.
    ///
    /// Expected:
    /// - The default and <c>text</c> are the namespaces of those names, each once. When this fails for a new part, add its namespace to
    ///   the default, or here if its actions are of use to someone who does not have the part in mind.
    /// </remarks>
    [Fact]
    public void HiddenNamespaces_ByDefault_AreAllThatWorkAPart()
    {
        string[] listed = ["text"];
        IEnumerable<string> declared = new[] { typeof(ActionRegistry).Assembly, typeof(Primitive).Assembly }
            .SelectMany(static assembly => assembly.GetTypes())
            .Select(static type => type.GetCustomAttribute<ActionAttribute>()?.Name)
            .OfType<string>()
            .Select(static name => name[..name.IndexOf("::", StringComparison.Ordinal)])
            .Distinct();

        Assert.Equal(
            declared.Order(StringComparer.Ordinal),
            new CommandPaletteOptions().HiddenNamespaces.Concat(listed).Order(StringComparer.Ordinal)
        );
    }

    /// <summary>
    /// The palette keeps 30 used actions by default, a number the app can change; 0 lists none before the others, also after one was
    /// chosen, and a negative number is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A palette that keeps no used action, given Undo as one, and logs what <c>OnUsed</c> gets.
    ///
    /// Steps:
    /// - Read the default; make options with -1. Open and read the rows; choose Paste (Down twice, Enter); open and read them again.
    ///
    /// Expected:
    /// - 30; an exception. The rows by title both times; <c>OnUsed</c> got Paste.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MaxRecent_IsThirtyByDefault_AndZeroListsNoneFirst()
    {
        var used = new List<string>();
        await using Palette palette = await Palette.StartAsync(
            new CommandPaletteOptions
            {
                Recent = [Undo.Name],
                MaxRecent = 0,
                OnUsed = used.Add,
            }
        );
        palette.Open();
        string[] first = palette.Shown();
        palette.Press(Key.Down);
        palette.Press(Key.Down);
        palette.Press(Key.Enter);
        palette.Open();

        string[] byTitle = [Save.Title, Copy.Title, Paste.Title, Undo.Title];
        Assert.Equal(30, new CommandPaletteOptions().MaxRecent);
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new CommandPaletteOptions { MaxRecent = -1 });
        Assert.Equal(byTitle, first);
        Assert.Equal(byTitle, palette.Shown());
        Assert.Equal([Paste.Name], used);
    }

    /// <summary>
    /// A keystroke in the palette, which scores the actions, sorts them, and writes the rows, allocates what the same keystroke allocates
    /// in a text field alone, and nothing more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open palette, whose rows show the title and read every signal in an effect; and a text field alone, with the palette's
    ///   placeholder and a <c>TextEditing</c>, focused. A field makes a string of its text at each edit, so neither allocates nothing.
    ///
    /// Steps:
    /// - In each, from the empty field, 200 rounds of "p" (all match, Undo before Paste), Backspace, "z" (none: the list goes and the text
    ///   comes), Backspace, each with a frame of 16 ms; after 200 rounds not counted, five windows of 200, of which the least is read,
    ///   so that work of the runtime in one window is not counted.
    ///
    /// Expected:
    /// - The same number of bytes. The third row showed both Paste and Undo, so the rows were sorted again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Typing_AllocatesWhatTheFieldAloneDoes()
    {
        long field;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                    Column(
                        TextField(Signal.Create(string.Empty), new TextFieldOptions { Editing = new TextEditing(), Placeholder = "Type a command" })
                    ),
                new HeadlessOptions
                {
                    Width = 400,
                    Height = 500,
                    CaretBlink = false,
                }
            )
        )
        {
            _ = app.PumpAndSettle();
            Assert.True(app.Tree.MainWindow.Focus.MoveToTabEnd(last: false));
            _ = app.PumpAndSettle();
            field = TypingBytes(app);
        }

        int read = 0;
        int made = 0;
        var third = new HashSet<string>();
        await using Palette palette = await Palette.StartAsync(
            new CommandPaletteOptions
            {
                Row = row =>
                {
                    bool isThird = ++made == 3;
                    _ = Effect.Create(() =>
                    {
                        string title = row.Title.Get();
                        if (isThird)
                        {
                            _ = third.Add(title);
                        }

                        read += row.Matches.Get().Count + (row.IsSelected.Get() ? 1 : 0) + (row.Keys.Get() is null ? 0 : 1);
                    });
                    return Box(Elements.Text(row.Title.Get)).Height(20);
                },
            }
        );
        palette.Open();
        long palettes = TypingBytes(palette.App);

        Assert.NotEqual(0, read);
        Assert.Equal([Paste.Title, Undo.Title], third.Order(StringComparer.Ordinal));
        Assert.Equal(field, palettes);
    }

    // The bytes of 200 rounds of typing and erasing "p" and "z", the least of five windows after one not counted.
    private static long TypingBytes(HeadlessApp app)
    {
        long least = long.MaxValue;
        for (int window = 0; window < 6; window++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                Key("p");
                Erase();
                Key("z");
                Erase();
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (window > 0)
            {
                least = Math.Min(least, bytes);
            }
        }

        return least;

        void Key(string text)
        {
            _ = app.Keyboard.Type(text);
            app.Pump(TimeSpan.FromMilliseconds(16));
        }

        void Erase()
        {
            _ = app.Keyboard.Press(XylemUI.Key.Back);
            app.Pump(TimeSpan.FromMilliseconds(16));
        }
    }

    // The actions of the tests, registered by hand: this project does not run the action table's generator.
    private sealed class Copy : IAction
    {
        public const string Name = "palette_tests::Copy";

        public static string Title => ActionRegistry.TitleOf(Name);
    }

    private sealed class Paste : IAction
    {
        public const string Name = "palette_tests::Paste";

        public static string Title => ActionRegistry.TitleOf(Name);
    }

    private sealed class Undo : IAction
    {
        public const string Name = "palette_tests::Undo";

        public static string Title => ActionRegistry.TitleOf(Name);
    }

    private sealed class Save : IAction
    {
        public const string Name = "palette_tests::Save";

        // An ordinal order puts it before the lower-case names of the others.
        public const string Title = "Write file";
    }

    private sealed class Lonely : IAction
    {
        public const string Name = "palette_tests::Lonely";
    }

    // An action whose title is a message of the primitives, which has a Japanese text.
    private sealed class More : IAction
    {
        public const string Name = "palette_tests::More";
    }

    // Three actions for the scores of a title and of a name (Typing_ScoresTheBetterOfTheTitleAndTheName).
    private sealed class ZipIt : IAction
    {
        public const string Name = "palette_tests::ZipIt";

        public const string Title = "Zebra mini cap";
    }

    private sealed class Zebra : IAction
    {
        public const string Name = "palette_tests::ZebraMiniCap";

        public const string Title = "a zip";
    }

    private sealed class ZooIp : IAction
    {
        public const string Name = "palette_tests::ZooIp";

        public const string Title = "a zoo ip";
    }

    // A window with a palette and a focused box that takes the actions and logs them.
    private sealed class Palette : IAsyncDisposable
    {
        private Palette(HeadlessApp app, Signal<bool> isOpen, Element target, List<string> log)
        {
            App = app;
            IsOpen = isOpen;
            Target = target;
            Log = log;
        }

        public HeadlessApp App { get; }

        public Signal<bool> IsOpen { get; }

        public Element Target { get; }

        public List<string> Log { get; }

        public static async Task<Palette> StartAsync(
            CommandPaletteOptions? options = null,
            int height = 500,
            bool translated = false,
            bool ranked = false
        )
        {
            ActionRegistry.Register(Copy.Name, typeof(Copy), static () => new Copy());
            ActionRegistry.Register(Paste.Name, typeof(Paste), static () => new Paste());
            ActionRegistry.Register(Undo.Name, typeof(Undo), static () => new Undo());
            ActionRegistry.Register(Save.Name, typeof(Save), static () => new Save());
            ActionRegistry.Register(Lonely.Name, typeof(Lonely), static () => new Lonely());
            ActionRegistry.Register(More.Name, typeof(More), static () => new More());
            ActionRegistry.Register(ZipIt.Name, typeof(ZipIt), static () => new ZipIt());
            ActionRegistry.Register(Zebra.Name, typeof(Zebra), static () => new Zebra());
            ActionRegistry.Register(ZooIp.Name, typeof(ZooIp), static () => new ZooIp());
            ActionRegistry.Title(typeof(Save), static () => Save.Title);
            ActionRegistry.Title(typeof(ZipIt), static () => ZipIt.Title);
            ActionRegistry.Title(typeof(Zebra), static () => Zebra.Title);
            ActionRegistry.Title(typeof(ZooIp), static () => ZooIp.Title);
            ActionRegistry.Title(typeof(More), static () => PrimitiveStrings.Use().Get().MoreButtonTooltip);

            var isOpen = Signal.Create(false);
            var log = new List<string>();
            Element target = default;
            void Took(string name)
            {
                bool focused = target.Tree!.MainWindow.Focus.Focused == target.Node;
                log.Add($"{name} {(isOpen.Peek() ? "open" : "closed")} {(focused ? "focused" : "elsewhere")}");
            }

            options ??= new CommandPaletteOptions();
            options = options with { Row = options.Row ?? (static row => Box(Elements.Text(row.Title.Get)).Height(20)) };
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    target = Box()
                        .Width(50)
                        .Height(20)
                        .Focusable()
                        .OnAction((in ActionEvent<Copy> _) => Took("Copy"))
                        .OnAction((in ActionEvent<Paste> _) => Took("Paste"))
                        .OnAction((in ActionEvent<Undo> _) => Took("Undo"))
                        .OnAction((in ActionEvent<Save> _) => Took("Save"));
                    if (translated)
                    {
                        _ = target.OnAction((in ActionEvent<More> _) => Took("More"));
                    }

                    if (ranked)
                    {
                        _ = target
                            .OnAction((in ActionEvent<ZipIt> _) => Took("ZipIt"))
                            .OnAction((in ActionEvent<Zebra> _) => Took("Zebra"))
                            .OnAction((in ActionEvent<ZooIp> _) => Took("ZooIp"));
                    }

                    return Column(target, CommandPalette(isOpen, options));
                },
                new HeadlessOptions
                {
                    Width = 400,
                    Height = height,
                    CaretBlink = false,
                    SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                    SystemLocales = ["en"],
                }
            );
            _ = app.PumpAndSettle();
            Assert.True(app.Focus(target));
            _ = app.PumpAndSettle();
            return new Palette(app, isOpen, target, log);
        }

        public void Open()
        {
            IsOpen.Set(true);
            _ = App.PumpAndSettle();
        }

        public void Type(string text)
        {
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
        }

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void Clear()
        {
            Press(Key.A, KeyModifiers.Control);
            Press(Key.Back);
        }

        public Element Field() => Assert.Single(App.FindByRole(SemanticsRole.ComboBox));

        public bool? Expanded() => App.AccessibilityOf(Field()).IsExpanded;

        public int NoResults() => App.FindByRole(SemanticsRole.Text, "No results found").Count;

        // The titles of the rows that show, as assistive technology reads them.
        public string[] Shown() => [.. App.FindByRole(SemanticsRole.ListBoxItem).Select(row => App.AccessibilityOf(row).Name ?? string.Empty)];

        public string? Selected() =>
            App.FindByRole(SemanticsRole.ListBoxItem)
                .Where(row => (App.Tree.Nodes.GetRef(row.Node).Pseudo & PseudoState.Selected) != 0)
                .Select(row => App.AccessibilityOf(row).Name)
                .SingleOrDefault();

        public Element RowOf(string title) => Assert.Single(App.FindByRole(SemanticsRole.ListBoxItem, title));

        // The rectangle of a node in the window.
        public Rect RectOf(NodeHandle node)
        {
            Rect rect = App.Tree.Nodes.GetRef(node).Layout.Rect;
            for (NodeHandle parent = App.Tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = App.Tree.Nodes.GetRef(parent).Parent)
            {
                Rect outer = App.Tree.Nodes.GetRef(parent).Layout.Rect;
                rect = rect with { X = rect.X + outer.X, Y = rect.Y + outer.Y };
            }

            return rect;
        }

        public async ValueTask DisposeAsync()
        {
            IsOpen.Set(false);
            _ = App.PumpAndSettle();
            await App.DisposeAsync();
        }
    }
}
