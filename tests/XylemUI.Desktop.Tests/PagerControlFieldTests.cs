using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The pager control's field (row B5's seventh PR, design §13.1, "The navigation group", "PagerControl") in a headless window 900
// wide, in en with ja declared: which field the display mode makes, the text "Page [field] of N" each language writes around it,
// the field's name, and the field and the selected page following each other. The four buttons are Hidden, so that the pager holds
// the text alone. The text needs HarfBuzz (Windows only until rows P04 and P06), so these tests are here, not in
// XylemUI.Primitives.Tests (PagerControlTests), which CI runs on Linux and macOS.
public sealed class PagerControlFieldTests
{
    /// <summary>
    /// Auto shows a select below 10 pages and a number box from 10 pages on and while the number is not known; Select and NumberBox
    /// keep their field whatever the number (design §13.1, "PagerControl", Q16; WinUI's PagerControl.cpp lines 57 and 267 to 278).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A pager in Auto, one in Select, and one in NumberBox, sharing the number of pages.
    ///
    /// Steps:
    /// - For 0, 9, 10, and -1 pages, count the combo boxes and the spin buttons.
    ///
    /// Expected:
    /// - (2, 1), (2, 1), (1, 2), (1, 2): Auto's field is the select at 0 and 9 pages and the number box at 10 and -1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Auto_ChoosesASelectBelow10Pages_ElseANumberBox()
    {
        Signal<int> count = Signal.Create(0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    PagerControl(count, Signal.Create(0), Hidden(PagerDisplayMode.Auto)),
                    PagerControl(count, Signal.Create(0), Hidden(PagerDisplayMode.Select)),
                    PagerControl(count, Signal.Create(0), Hidden(PagerDisplayMode.NumberBox))
                ),
            Options()
        );
        var seen = new List<(int, int)>();
        foreach (int pages in (int[])[0, 9, 10, -1])
        {
            count.Set(pages);
            _ = app.PumpAndSettle();
            seen.Add((app.FindByRole(SemanticsRole.ComboBox).Count, app.FindByRole(SemanticsRole.SpinButton).Count));
        }

        Assert.Equal([(2, 1), (2, 1), (1, 2), (1, 2)], seen);
    }

    /// <summary>
    /// The field sits in the text where the window's language puts it: after "Page" and before "of 12" in English, before "/ 12 ページ"
    /// in Japanese; "Page [field]" while the number is not known. Assistive technology reads the text without the field's place and
    /// the field as named "Page" (design §13.1, "PagerControl", Q24, and questions 9 and 10 of PR #1352; the table of the strings).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box pager of 12 pages, page 3 selected, in en.
    ///
    /// Steps:
    /// - Read the text's name, the field's x in the text, and the spin button's name and value. Make the pages -1; read the text's
    ///   name. Make the pages 12 and change the OS's language to ja-JP; read the three again.
    ///
    /// Expected:
    /// - "Page of 12", an x above 0, "Page", "3"; "Page"; "/ 12 ページ", 0, "ページ", "3".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheField_IsPlacedWhereTheLanguagePutsIt_AndNamedPage()
    {
        Signal<int> count = Signal.Create(12);
        Element pager = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(pager = PagerControl(count, Signal.Create(2), Hidden(PagerDisplayMode.NumberBox))),
            Options()
        );
        _ = app.PumpAndSettle();
        (string?, float, string?, string?) Read()
        {
            Element text = app.FindByRole(SemanticsRole.Text).Single(t => IsWithin(app.Tree, t.Node, pager.Node));
            AccessibilityNodeInfo spin = app.AccessibilityOf(app.FindByRole(SemanticsRole.SpinButton).Single());
            float x = app.Tree.GetRect(app.Tree.Nodes.GetRef(text.Node).FirstChild).X;
            return (app.AccessibilityOf(text).Name, x, spin.Name, spin.Value);
        }

        (string? Name, float X, string? Field, string? Value) english = Read();
        count.Set(-1);
        _ = app.PumpAndSettle();
        string? unknown = Read().Item1;
        count.Set(12);
        app.SetSystemLocales(["ja-JP"]);
        _ = app.PumpAndSettle();

        Assert.Equal(("Page of 12", "Page", "3"), (english.Name, english.Field, english.Value));
        Assert.True(english.X > 0, $"The field is after \"Page\", at {english.X}.");
        Assert.Equal("Page", unknown);
        Assert.Equal(("/ 12 ページ", 0f, "ページ", "3"), Read());
    }

    /// <summary>
    /// The select offers the pages from 1, and 100 of them while the number is not known; choosing one selects its page, and a page
    /// selected elsewhere shows in it (design §13.1, "PagerControl"; WinUI's UpdateTemplateSettingElementLists, PagerControl.cpp lines
    /// 371 to 394, and line 58).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A select pager of 5 pages, page 2 (index 1) selected; its select focused.
    ///
    /// Steps:
    /// - Press Down; read the selection. Select page 5 elsewhere; press Down; read the selection. Make the pages -1 and select page
    ///   99 elsewhere; press Down twice; read the selection.
    ///
    /// Expected:
    /// - 2; 4 (the last page stays); 99 (the 100th page is the last).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheSelect_AndTheSelectedPage_FollowEachOther()
    {
        Signal<int> count = Signal.Create(5);
        Signal<int> selected = Signal.Create(1);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(PagerControl(count, selected, Hidden(PagerDisplayMode.Select))),
            Options()
        );
        _ = app.PumpAndSettle();

        int Down()
        {
            _ = app.Focus(app.FindByRole(SemanticsRole.ComboBox).Single());
            _ = app.Keyboard.Press(Key.Down);
            _ = app.PumpAndSettle();
            return selected.Get();
        }

        int chosen = Down();
        selected.Set(4);
        _ = app.PumpAndSettle();
        int atEnd = Down();
        count.Set(-1);
        selected.Set(98);
        _ = app.PumpAndSettle();
        _ = Down();

        Assert.Equal((2, 4, 99), (chosen, atEnd, Down()));
    }

    /// <summary>
    /// The number box goes from 1 to the number of pages, by 1 and by 5, with no top while the number is not known; a page typed
    /// selects it, a page selected elsewhere shows in it, and a number that is no page leaves the selection (design §13.1,
    /// "PagerControl"; WinUI's PagerControl.xaml line 152 and NumberBoxValueChanged, PagerControl.cpp lines 760 to 763).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A number box pager of 20 pages, page 3 (index 2) selected; its number box focused.
    ///
    /// Steps:
    /// - Read the range. Select all, type 7, press Enter; read the selection. Select page 12 elsewhere; read the value. Press End;
    ///   read the selection. Make the pages -1; read the range's top.
    ///
    /// Expected:
    /// - From 1 to 20 by 1 and 5; 6; "12"; 19; no top (double.MaxValue).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheNumberBox_AndTheSelectedPage_FollowEachOther()
    {
        Signal<int> count = Signal.Create(20);
        Signal<int> selected = Signal.Create(2);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(PagerControl(count, selected, Hidden(PagerDisplayMode.NumberBox))),
            Options()
        );
        _ = app.PumpAndSettle();
        Element spin = app.FindByRole(SemanticsRole.SpinButton).Single();
        SemanticsRange range = app.AccessibilityOf(spin).Range!.Value;
        _ = app.Focus(spin);
        _ = app.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = app.Keyboard.Type("7");
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        int typed = selected.Get();
        selected.Set(11);
        _ = app.PumpAndSettle();
        string? shown = app.AccessibilityOf(app.FindByRole(SemanticsRole.SpinButton).Single()).Value;
        _ = app.Keyboard.Press(Key.End);
        _ = app.PumpAndSettle();
        int end = selected.Get();
        count.Set(-1);
        _ = app.PumpAndSettle();

        Assert.Equal((1, 20, 1, 5), (range.Minimum, range.Maximum, range.Step, range.LargeStep));
        Assert.Equal((6, "12", 19), (typed, shown, end));
        Assert.Equal(double.MaxValue, app.AccessibilityOf(app.FindByRole(SemanticsRole.SpinButton).Single()).Range!.Value.Maximum);
    }

    private static PagerControlOptions Hidden(PagerDisplayMode mode) =>
        new()
        {
            DisplayMode = mode,
            FirstButton = PagerEdgeButton.Hidden,
            PreviousButton = PagerEdgeButton.Hidden,
            NextButton = PagerEdgeButton.Hidden,
            LastButton = PagerEdgeButton.Hidden,
        };

    private static HeadlessOptions Options() => new() { SupportedLocales = [CldrLocales.En, CldrLocales.Ja], Width = 900 };

    private static bool IsWithin(UiTree tree, Handle<UiNode> node, Handle<UiNode> top)
    {
        for (Handle<UiNode> at = node; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            if (at == top)
            {
                return true;
            }
        }

        return false;
    }
}
