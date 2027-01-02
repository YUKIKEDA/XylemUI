using System.Windows.Automation;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using TreeWalker = System.Windows.Automation.TreeWalker;

namespace XylemUI.Desktop.Tests;

// Row B1's button group as a real UIA client reads it, and as a screen reader such as Narrator gets it (design §13.1, "The button
// group": "a11y roles and states", "SplitButton and ToggleSplitButton's a11y", and spike S4).
public sealed unsafe partial class UiaTests
{
    // The parts whose localized control type ButtonGroup_IsReadByUia_WithTheDesignsRolesNamesAndPatterns reads, in order: the first
    // element of each name in the tree's order, so the split buttons' parents.
    private static readonly string[] KindNames = ["Wrap", "Wi-Fi", "Save", "Bold"];

    // The parts whose description Openers_AreDescribedByUia_AsShowMenu reads, in order: the three that open a popup, then one that
    // does not.
    private static readonly string[] DescriptionNames = ["Sort", "Save", "Bold", "Wrap"];

    /// <summary>
    /// UIA reads each part of row B1 with its control type, name, patterns, and the kind Narrator speaks, in the design's table
    /// (§13.1, "a11y roles and states" and "種類の名前"): a split button is a button that expands, named by its primary part, which is
    /// a button inside it; the part that opens is not in the tree; a switch and a split button have their own kind.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA buttons" on WARP, in the case's language (en or ja, of the two the window supports): a toggle button "Wrap" off; a switch "Wi-Fi" on; a repeat button "More"; a hold
    ///   button "Erase"; a hyperlink button "Help"; a drop-down button "Sort", closed; a split button "Save" whose part that opens
    ///   holds a text "v", closed; a toggle split button "Bold" off, closed, its part that opens holding a text "w"; a segmented
    ///   button of "Day" and "Week" with "Week" chosen, one at a time; a segmented button of "Left" and "Right" with "Right" chosen,
    ///   several at a time.
    ///
    /// Steps:
    /// - On the client's thread, walk UIA's control view below the window in order and describe each element but the texts (the
    ///   tree test of row AX1 reads texts) and the OS's title bar: its control type, name, whether it has Invoke, its toggle state,
    ///   its expand state, and whether it is selected, each when it has the pattern; with one more indent for each level below the
    ///   window. Read the localized control type of "Wrap", "Wi-Fi", "Save", and "Bold" (the first of each name: the split buttons'
    ///   parents), which Narrator speaks as the kind of part.
    ///
    /// Expected:
    /// - "Wrap": Button, Toggle Off, no Invoke. "Wi-Fi": Button, Toggle On. "More" and "Erase": Button, Invoke. "Help": Hyperlink,
    ///   Invoke. "Sort": Button, Collapsed, no Invoke.
    /// - "Save": Button, Collapsed, no Invoke, with one child: Button "Save", Invoke. "Bold": Button, Toggle Off, Collapsed, no
    ///   Invoke, with one child: Button "Bold", Toggle Off, no Invoke. No element named "v" or "w".
    /// - Group holding RadioButtons "Day" (not selected) and "Week" (selected), as AccessKit gives a radio button SelectionItem and
    ///   no Toggle. ToolBar holding Buttons "Left" Toggle Off and "Right" Toggle On.
    /// - The localized control type, which Narrator speaks as the kind of part and NVDA does not read: in en, "Toggle Switch" for
    ///   "Wi-Fi" and "Split Button" for "Save" and "Bold"; in ja, "トグル スイッチ" and "分割ボタン" (primitives_en.arb and
    ///   primitives_ja.arb, design §13.1 "種類の名前"). "Wrap" has neither, as its button's own. The owner closed row B1's Narrator
    ///   check of these words on this test (Issue #996, 2026-12-20).
    /// </remarks>
    /// <param name="locale">The window's language: en or ja.</param>
    /// <param name="switchKind">The kind UIA gives the switch in that language.</param>
    /// <param name="splitKind">The kind UIA gives each split button's parent in that language.</param>
    [Theory]
    [InlineData("en", "Toggle Switch", "Split Button")]
    [InlineData("ja", "トグル スイッチ", "分割ボタン")]
    public void ButtonGroup_IsReadByUia_WithTheDesignsRolesNamesAndPatterns(string locale, string switchKind, string splitKind) =>
        ui.Invoke(() =>
        {
            int chosen = locale == "ja" ? 1 : 0;
            using var window = new TestWindow(
                ButtonGroup,
                new WindowOptions("UIA buttons " + locale, 400, 600)
                {
                    SupportedLocales = [CldrLocales.En, CldrLocales.Ja],
                    ResolveLocale = (_, supported) => supported[chosen],
                },
                useWarp: true
            );

            nint hwnd = (nint)window.Window.Hwnd;
            (string[] read, string[] kinds) = ReadByUia(() =>
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                return (
                    DescribeControls(root),
                    KindNames
                        .Select(name =>
                            root.FindFirst(
                                TreeScope.Descendants,
                                new PropertyCondition(AutomationElement.NameProperty, name)
                            ).Current.LocalizedControlType
                        )
                        .ToArray()
                );
            });

            Assert.Equal(
                [
                    "Button Wrap Toggle:Off",
                    "Button Wi-Fi Toggle:On",
                    "Button More Invoke",
                    "Button Erase Invoke",
                    "Hyperlink Help Invoke",
                    "Button Sort Expand:Collapsed",
                    "Button Save Expand:Collapsed",
                    "  Button Save Invoke",
                    "Button Bold Toggle:Off Expand:Collapsed",
                    "  Button Bold Toggle:Off",
                    "Group ",
                    "  RadioButton Day Selected:False",
                    "  RadioButton Week Selected:True",
                    "ToolBar ",
                    "  Button Left Toggle:Off",
                    "  Button Right Toggle:On",
                ],
                read
            );
            Assert.Equal([switchKind, splitKind, splitKind], kinds[1..]);
            Assert.DoesNotContain(kinds[0], kinds[1..]);
        });

    /// <summary>
    /// What assistive technology sends to the split buttons through UIA reaches the parts (design §13.1, "SplitButton and
    /// ToggleSplitButton's a11y"): Invoke on the primary part runs it, Toggle on a toggle split button's primary part and on its
    /// parent, which takes the focus, turns its value, and Expand and Collapse on the parent open and close the popup; UIA then reads
    /// the new states.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA split buttons" on WARP: a split button "Save" that counts its clicks, closed, and a toggle split button
    ///   "Bold", off and closed; each popup holds a box 20 x 20.
    ///
    /// Steps (on the client's thread, running the loop until each step's change):
    /// - Invoke the inner "Save". Toggle the inner "Bold", then read the toggle state of the inner and the outer one. Toggle the outer
    ///   "Bold", then read both again.
    /// - For "Save" and then "Bold": expand the outer one; read its expand state; collapse it; read its expand state.
    ///
    /// Expected:
    /// - "Save" ran once; "Bold" turned on and UIA read both On; it turned off and UIA read both Off.
    /// - Each popup opened on Expand and closed on Collapse, and UIA read Expanded and then Collapsed for each.
    /// </remarks>
    [Fact]
    public void SplitButtons_TakeInvokeToggleAndExpandFromUia() =>
        ui.Invoke(() =>
        {
            int saved = 0;
            var saveOpen = Signal.Create(false);
            var bold = Signal.Create(false);
            var boldOpen = Signal.Create(false);
            using var window = new TestWindow(
                () =>
                    Column(
                        SplitButton("Save", () => saved++, saveOpen, () => Box().Width(20).Height(20)),
                        ToggleSplitButton("Bold", bold, boldOpen, () => Box().Width(20).Height(20))
                    ),
                new WindowOptions("UIA split buttons", 300, 300),
                useWarp: true
            );
            var read = new List<string>();

            // Each step waits for its change, then runs the frame's accessibility stage, so that the provider has the new states
            // before the next step reads them or asks for the opposite (AccessKit refuses to expand what it reads as expanded).
            void Act(Action<AutomationElement> act, Func<bool> done)
            {
                ActByUia(window, act, done);
                RunAccessibilityStage(window);
            }

            Act(root => Pattern<InvokePattern>(Split(root, "Save").Primary, InvokePattern.Pattern).Invoke(), () => saved == 1);
            Act(root => Pattern<TogglePattern>(Split(root, "Bold").Primary, TogglePattern.Pattern).Toggle(), () => bold.Get());
            void ReadBold() =>
                Act(
                    root =>
                        read.Add(
                            $"{Pattern<TogglePattern>(Split(root, "Bold").Primary, TogglePattern.Pattern).Current.ToggleState} "
                                + $"{Pattern<TogglePattern>(Split(root, "Bold").Parent, TogglePattern.Pattern).Current.ToggleState}"
                        ),
                    () => true
                );
            ReadBold();
            Act(root => Pattern<TogglePattern>(Split(root, "Bold").Parent, TogglePattern.Pattern).Toggle(), () => !bold.Get());
            ReadBold();
            foreach ((string name, Signal<bool> open) in new[] { ("Save", saveOpen), ("Bold", boldOpen) })
            {
                Act(root => ExpandOf(root, name).Expand(), () => open.Get());
                Act(root => read.Add($"{name} {ExpandOf(root, name).Current.ExpandCollapseState}"), () => true);
                Act(root => ExpandOf(root, name).Collapse(), () => !open.Get());
                Act(root => read.Add($"{name} {ExpandOf(root, name).Current.ExpandCollapseState}"), () => true);
            }

            Assert.Equal((1, false), (saved, bold.Get()));
            Assert.Equal(["On On", "Off Off", "Save Expanded", "Save Collapsed", "Bold Expanded", "Bold Collapsed"], read);
        });

    /// <summary>
    /// Alt+Down and Escape on a focused split button reach a UIA client in WinUI's order (design §13.1, "SplitButton and
    /// ToggleSplitButton's a11y", owner's decision on Issue #996, comment 7459068582): the focus moves first, and then the split
    /// button raises its expand state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA split keys" on WARP, active: a split button "Save", focused and closed, whose popup holds a button
    ///   "Save as", and a button "Mark 0"; a UIA client listening for the focus, for the expand state of the split button, and for
    ///   the name of the mark.
    ///
    /// Steps:
    /// - Write the next mark; once the client heard the mark's new name, so that its events arrive, press Alt+Down; run the loop
    ///   until the client heard the state Expanded and a focus, or the watchdog ends it.
    /// - The same with Escape, until the state Collapsed and a focus.
    ///
    /// Expected:
    /// - After Alt+Down: the focus on "Save as", then the state Expanded on "Save".
    /// - After Escape: the focus on "Save", the split button, then the state Collapsed on "Save".
    /// - When the client hears nothing, the failure gives what the test saw at each step: the popup's state, the focus, and the
    ///   window's builds and presents (Issue #1132).
    /// </remarks>
    [Fact]
    public void SplitButton_AltDownAndEscape_MoveTheFocusThenRaiseTheExpandState() =>
        ui.Invoke(() =>
        {
            var open = Signal.Create(false);
            var mark = Signal.Create(0);
            Element split = default;
            using var window = new TestWindow(
                () =>
                    Column(
                        split = SplitButton("Save", static () => { }, open, static () => Button("Save as", static () => { })),
                        Button(
                            Elements.Text(
                                (ref NodeTextWriter text) =>
                                {
                                    text.Write("Mark ");
                                    text.Write(mark.Get());
                                }
                            ),
                            static () => { }
                        )
                    ),
                new WindowOptions("UIA split keys", 300, 300),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            window.Input.SetActive(true);
            Assert.True(window.Tree.MainWindow.Focus.Focus(split.Node));
            RunAccessibilityStage(window);
            _ = ReadByUia(() => AutomationElement.FromHandle((nint)hwnd).Current.Name);
            _ = SendMessageW(hwnd, WM.WM_SETFOCUS, 0, 0);

            // The UIA client may start to get a window's events a while after it asked for them, so the key is pressed only once the
            // client heard a change it asked for before.
            SynchronizationContext loop = Win32MessageLoop.Dispatcher.SynchronizationContext;
            string[] Hear(Key key, KeyModifiers modifiers, PhysicalKey physical, ExpandCollapseState until)
            {
                var press = new KeyInput(KeyEventKind.Down, key, physical, default, modifiers, false, TimeSpan.Zero);
                string named = $"Mark {mark.Peek()}";

                // What the test saw at each step, for the message when the client hears nothing (Issue #1132).
                var steps = new System.Collections.Concurrent.ConcurrentQueue<string>();
                string Seen() =>
                    $"open {open.Peek()}, focus {window.Tree.MainWindow.Focus.Focused}, builds {window.Frames.Builds}, presents {window.Frames.PresentCount}";
                steps.Enqueue($"before: {Seen()}");
                object? got = ListenByUia(
                    done =>
                    {
                        var heard = new List<string>();
                        bool primed = false;
                        bool state = false;
                        bool focused = false;
                        AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                        AutomationElement parent = Split(root, "Save").Parent;
                        AutomationElement marker = root.FindFirst(
                            TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.NameProperty, named)
                        );

                        // A mark the client cannot find is a change that did not reach AccessKit: say what the client reads instead.
                        if (marker is null)
                        {
                            IEnumerable<string> names = root.FindAll(TreeScope.Descendants, Condition.TrueCondition)
                                .Cast<AutomationElement>()
                                .Select(static element => element.Current.Name);
                            throw new InvalidOperationException($"UIA reads no \"{named}\" below the window, but: {string.Join(", ", names)}");
                        }

                        var marked = new AutomationPropertyChangedEventHandler(
                            (_, _) =>
                            {
                                lock (heard)
                                {
                                    steps.Enqueue("the client heard the mark");
                                    if (!primed)
                                    {
                                        primed = true;
                                        loop.Post(
                                            _ =>
                                            {
                                                window.Input.Handle(press);
                                                steps.Enqueue($"pressed: {Seen()}");
                                            },
                                            null
                                        );
                                    }
                                }
                            }
                        );
                        var expand = new AutomationPropertyChangedEventHandler(
                            (sender, e) =>
                            {
                                lock (heard)
                                {
                                    // The managed client hands each change of the state twice, with the same element and the same
                                    // old value: the second is not another change.
                                    string line = $"{((AutomationElement)sender).Current.Name} {(ExpandCollapseState)(int)e.NewValue}";
                                    if (heard.Count == 0 || heard[^1] != line)
                                    {
                                        heard.Add(line);
                                    }

                                    state |= (ExpandCollapseState)(int)e.NewValue == until;
                                    if (state && focused)
                                    {
                                        done.Set();
                                    }
                                }
                            }
                        );
                        var focus = new AutomationFocusChangedEventHandler(
                            (sender, _) =>
                            {
                                lock (heard)
                                {
                                    if (!primed)
                                    {
                                        return;
                                    }

                                    heard.Add($"focus {((AutomationElement)sender).Current.Name}");
                                    focused = true;
                                    if (state && focused)
                                    {
                                        done.Set();
                                    }
                                }
                            }
                        );
                        Automation.AddAutomationPropertyChangedEventHandler(
                            parent,
                            TreeScope.Element,
                            expand,
                            ExpandCollapsePattern.ExpandCollapseStateProperty
                        );
                        Automation.AddAutomationFocusChangedEventHandler(focus);
                        Automation.AddAutomationPropertyChangedEventHandler(marker, TreeScope.Element, marked, AutomationElement.NameProperty);
                        return (expand, () =>
                        {
                            lock (heard)
                            {
                                return heard.ToArray();
                            }
                        });
                    },
                    () => mark.Set(mark.Peek() + 1)
                );
                string[] heard = (string[])got!;
                if (heard.Length == 0)
                {
                    steps.Enqueue($"after: {Seen()}");
                    Assert.Fail($"UIA heard nothing after {key}: {string.Join("; ", steps)}");
                }

                return heard;
            }

            string[] opened = Hear(Key.Down, KeyModifiers.Alt, PhysicalKey.ArrowDown, ExpandCollapseState.Expanded);
            string[] closed = Hear(Key.Escape, KeyModifiers.None, PhysicalKey.Escape, ExpandCollapseState.Collapsed);
            _ = SendMessageW(hwnd, WM.WM_KILLFOCUS, 0, 0);

            Assert.Equal(["focus Save as", "Save Expanded"], opened);
            Assert.Equal(["focus Save", "Save Collapsed"], closed);
        });

    /// <summary>
    /// Space on a focused toggle split button raises the change of its toggle state on the element that has the focus, the parent,
    /// so that a screen reader reads it, as WinUI's ToggleSplitButton raises it on its peer (design §13.1, "SplitButton and
    /// ToggleSplitButton's a11y"; Issue #1450).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA toggle split" on WARP, active: a toggle split button "Bold", off, closed, and focused, and a button
    ///   "Mark 0"; a UIA client listening for the toggle state of the outer "Bold" alone and for the name of the mark.
    ///
    /// Steps:
    /// - Write the next mark; once the client heard the mark's new name, so that its events arrive, press and release Space; run the
    ///   loop until the client heard the toggle state On, or the watchdog ends it.
    ///
    /// Expected:
    /// - The value is on, and the client heard the outer "Bold" change to On.
    /// </remarks>
    [Fact]
    public void ToggleSplitButton_Space_RaisesTheToggleStateOnTheFocusedElement() =>
        ui.Invoke(() =>
        {
            var bold = Signal.Create(false);
            var mark = Signal.Create(0);
            Element split = default;
            using var window = new TestWindow(
                () =>
                    Column(
                        split = ToggleSplitButton("Bold", bold, Signal.Create(false), static () => Box().Width(20).Height(20)),
                        Button(
                            Elements.Text(
                                (ref NodeTextWriter text) =>
                                {
                                    text.Write("Mark ");
                                    text.Write(mark.Get());
                                }
                            ),
                            static () => { }
                        )
                    ),
                new WindowOptions("UIA toggle split", 300, 300),
                useWarp: true
            );
            HWND hwnd = window.Window.Hwnd;
            window.Input.SetActive(true);
            Assert.True(window.Tree.MainWindow.Focus.Focus(split.Node));
            RunAccessibilityStage(window);
            _ = ReadByUia(() => AutomationElement.FromHandle((nint)hwnd).Current.Name);
            _ = SendMessageW(hwnd, WM.WM_SETFOCUS, 0, 0);
            SynchronizationContext loop = Win32MessageLoop.Dispatcher.SynchronizationContext;
            var down = new KeyInput(KeyEventKind.Down, Key.Space, PhysicalKey.Space, default, KeyModifiers.None, false, TimeSpan.Zero);
            var up = new KeyInput(KeyEventKind.Up, Key.Space, PhysicalKey.Space, default, KeyModifiers.None, false, TimeSpan.Zero);
            object? got = ListenByUia(
                done =>
                {
                    var heard = new List<string>();
                    bool primed = false;
                    AutomationElement root = AutomationElement.FromHandle((nint)hwnd);
                    AutomationElement parent = Split(root, "Bold").Parent;
                    AutomationElement marker = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Mark 0"))
                        ?? throw new InvalidOperationException("UIA reads no \"Mark 0\" below the window.");
                    var marked = new AutomationPropertyChangedEventHandler(
                        (_, _) =>
                        {
                            lock (heard)
                            {
                                if (!primed)
                                {
                                    primed = true;
                                    loop.Post(
                                        _ =>
                                        {
                                            window.Input.Handle(down);
                                            window.Input.Handle(up);
                                        },
                                        null
                                    );
                                }
                            }
                        }
                    );
                    var toggled = new AutomationPropertyChangedEventHandler(
                        (sender, e) =>
                        {
                            lock (heard)
                            {
                                heard.Add($"{((AutomationElement)sender).Current.Name} {(ToggleState)(int)e.NewValue}");
                                if ((ToggleState)(int)e.NewValue == ToggleState.On)
                                {
                                    done.Set();
                                }
                            }
                        }
                    );
                    Automation.AddAutomationPropertyChangedEventHandler(parent, TreeScope.Element, toggled, TogglePattern.ToggleStateProperty);
                    Automation.AddAutomationPropertyChangedEventHandler(marker, TreeScope.Element, marked, AutomationElement.NameProperty);
                    return (toggled, () =>
                    {
                        lock (heard)
                        {
                            return heard.ToArray();
                        }
                    });
                },
                () => mark.Set(1)
            );
            _ = SendMessageW(hwnd, WM.WM_KILLFOCUS, 0, 0);

            Assert.True(bold.Peek());
            Assert.Contains("Bold On", (string[])got!);
        });

    /// <summary>
    /// UIA reads the description of the part that opens a popup (design §13.1, "組み込みの文言") as the FullDescription that Narrator
    /// speaks after the name: on a drop-down button, and on a split button's and a toggle split button's parent; a button that opens
    /// nothing has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window "UIA button descriptions" on WARP with the button group of
    ///   <see cref="ButtonGroup_IsReadByUia_WithTheDesignsRolesNamesAndPatterns"/>.
    ///
    /// Steps:
    /// - On the client's thread, read the FullDescription of the first element named "Sort", "Save", "Bold", and "Wrap" through the
    ///   COM client (the split buttons' parents come before their primary parts in the tree's order).
    ///
    /// Expected:
    /// - The window's text of "Show menu" (PrimitiveStrings) for the first three; no text for "Wrap" (null or empty).
    /// </remarks>
    [Fact]
    public void Openers_AreDescribedByUia_AsShowMenu() =>
        ui.Invoke(() =>
        {
            PrimitiveStrings? strings = null;
            using var window = new TestWindow(
                () =>
                {
                    strings = PrimitiveStrings.Use().Get();
                    return ButtonGroup();
                },
                new WindowOptions("UIA button descriptions", 400, 600),
                useWarp: true
            );

            nint hwnd = (nint)window.Window.Hwnd;
            string[] read = ReadByUia(() =>
            {
                // The managed client does not know FullDescription by its id: the COM client reads it. A part with no description
                // reads as an empty variant (null) or an empty string, by how UIA gives it; both are read as the empty string.
                using var client = new UiaComClient(hwnd);
                return DescriptionNames.Select(name => client.ReadByName(name, FullDescriptionId) as string ?? string.Empty).ToArray();
            });

            Assert.Equal([strings!.ShowMenuTooltip, strings.ShowMenuTooltip, strings.ShowMenuTooltip, string.Empty], read);
        });

    // Every part of row B1 that has no look, with a text for each content (ButtonGroup_IsReadByUia_WithTheDesignsRolesNamesAndPatterns).
    private static Element ButtonGroup() =>
        Column(
            ToggleButton("Wrap", Signal.Create(false)),
            Switch("Wi-Fi", Signal.Create(true)),
            RepeatButton("More", static () => { }),
            HoldButton("Erase", static () => { }),
            HyperlinkButton("Help", static () => { }),
            DropDownButton("Sort", Signal.Create(false), static () => Box()),
            SplitButton("Save", static () => { }, Signal.Create(false), static () => Box(), arrow: Elements.Text("v")),
            ToggleSplitButton("Bold", Signal.Create(false), Signal.Create(false), static () => Box(), arrow: Elements.Text("w")),
            SegmentedButton(Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Week" }), ["Day", "Week"], static name => Elements.Text(name)),
            SegmentedButton(
                Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "Right" }),
                ["Left", "Right"],
                static name => Elements.Text(name),
                new SegmentedButtonOptions<string> { MultiSelect = true }
            )
        );

    // Each element of UIA's control view below the root, in order, but the texts: two spaces for each level below the root, then the
    // control type, the name, and the patterns that the button group uses, each with its state.
    private static string[] DescribeControls(AutomationElement root)
    {
        var lines = new List<string>();
        Walk(root, 0);
        return [.. lines];

        void Walk(AutomationElement parent, int depth)
        {
            for (
                AutomationElement? child = TreeWalker.ControlViewWalker.GetFirstChild(parent);
                child is not null;
                child = TreeWalker.ControlViewWalker.GetNextSibling(child)
            )
            {
                // The OS's title bar of the window's frame is not the window's tree.
                if (child.Current.ControlType == ControlType.Text || child.Current.ControlType == ControlType.TitleBar)
                {
                    continue;
                }

                lines.Add(new string(' ', depth * 2) + Describe(child));
                Walk(child, depth + 1);
            }
        }
    }

    // "<control type> <name>", then " Invoke", " Toggle:<state>", " Expand:<state>", and " Selected:<bool>" for the patterns
    // the element has.
    private static string Describe(AutomationElement element)
    {
        string type = element.Current.ControlType.ProgrammaticName["ControlType.".Length..];
        string text = $"{type} {element.Current.Name}";
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out _))
        {
            text += " Invoke";
        }

        if (element.TryGetCurrentPattern(TogglePattern.Pattern, out object? toggle))
        {
            text += $" Toggle:{((TogglePattern)toggle).Current.ToggleState}";
        }

        if (element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object? expand))
        {
            text += $" Expand:{((ExpandCollapsePattern)expand).Current.ExpandCollapseState}";
        }

        if (element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? item))
        {
            text += $" Selected:{((SelectionItemPattern)item).Current.IsSelected}";
        }

        return text;
    }

    // The split button named so, which has ExpandCollapse, and its primary part: the one element of that name below it.
    private static (AutomationElement Parent, AutomationElement Primary) Split(AutomationElement root, string name)
    {
        AutomationElement parent = root.FindFirst(
            TreeScope.Descendants,
            new AndCondition(
                new PropertyCondition(AutomationElement.NameProperty, name),
                new PropertyCondition(AutomationElement.IsExpandCollapsePatternAvailableProperty, true)
            )
        ) ?? throw new InvalidOperationException($"UIA found no split button named \"{name}\".");
        AutomationElement primary = parent.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.NameProperty, name))
            ?? throw new InvalidOperationException($"UIA found no primary part named \"{name}\".");
        return (parent, primary);
    }

    private static ExpandCollapsePattern ExpandOf(AutomationElement root, string name) =>
        Pattern<ExpandCollapsePattern>(Split(root, name).Parent, ExpandCollapsePattern.Pattern);

    private static T Pattern<T>(AutomationElement element, AutomationPattern pattern)
        where T : BasePattern => (T)element.GetCurrentPattern(pattern);
}
