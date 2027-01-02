// The end-to-end measurements of XylemUI (design §11.3; roadmap row M1a; docs/benchmarks/m1-baseline.md). Recorded, not a
// gate (.cursor/rules/bench.mdc). Judge the numbers on a NativeAOT Release build:
//   dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>, then <dir>/XylemUI.E2E.exe <scenario>.
// Each scenario prints one JSON object on a line, except scope-cost, which prints the rows ADR 0001 quotes. `--monitor N` opens
// the windows on \\.\DISPLAYN, else on the monitor with the highest refresh rate (MonitorChoice); the report names it, and the
// child processes of XylemUI.E2E (startup-check's, external's when the app is XylemUI.E2E) take the same monitor.
// `--no-late-start` runs each frame when the swap chain's object signals, without the late start (design §2.11, row R3), to
// compare with it. `--no-gpu-wait` presents each frame at once, so that the thread stops inside Present while the GPU has not
// finished the frame before, as before row R2 (design §2.11, "GPU を待つ間も UI スレッドを止めない"), to compare with the wait.
// `--no-gpu-end` takes a frame's time from the callback's length alone for the late start's margin, as before row R2, to compare
// with the time that runs to the GPU's end (design §2.11, "余裕").
//   startup [runs]             launch to the first frame on the display, launch to Main, and the executable's size
//                              (--scopes as frames' draws the first frame in clips and transforms, row R4d)
//   idle [runs] [--gray]       CPU time and memory of 10 idle seconds after the first frame (--gray: grayscale text)
//   startup-check [runs]       in one run, the desktop image with the marker against the frame statistics (the outside check)
//   frames [frames] [--warp]   CPU stages, GPU time, present latency, intervals, missed frames of the scene
//                              (--gray draws its text in grayscale instead of the window's ClearType, row T2; --shapes draws each
//                              rectangle rounded, with a gradient, a border, and a shadow, row R4a, and with --cross-fade
//                              a gradient halfway to one of another kind, row AN2; --curves draws each as a
//                              dashed line, an ellipse, and an arc, and 1,000 glyphs with a gradient, row R4b; --groups puts
//                              them in 100 groups of opacity 0.8, 50 of them layers or as many as --layers N, row R4c;
//                              --scopes cards|rect|rounded|rotated|nested|nested-heavy|zoom|zoom-still puts them in clips
//                              and transforms (cards and zoom-still are the scenes without them to compare with), with
//                              --nested N rounded clips for nested and nested-heavy, row R4d; --scopes
//                              avatars|avatars-cutout|avatars-image|avatars-image-rounded draws --nested N avatars with a
//                              presence badge, over them or in a circle cut out of them, row R11; --images draws each rectangle
//                              as one of 100 images of 64 x 64 at 16 x 16, row IM1; --scopes pinch|pinch-steps draws 40 lines of
//                              text in a scale that goes from 1 to 4 and back every 120 frames, each frame at a new scale, at
//                              its size or at the steps of the window's motion, row R13; --view none|rest|scroll|turn adds a
//                              scrolling area with a native view in it, row NV1)
//                              (--tree draws the plain scene from a UI tree with WindowFrames, row V1b; --no-text leaves
//                              the line of text out; --hover keeps its boxes still and changes the hover each frame, row V1c;
//                              --scroll keeps them still in a scroll container and changes its scroll position each frame, row V2;
//                              --bars puts the Fluent scroll bars that always show on the scroll container or the list, row B10;
//                              --avatars N draws N Fluent avatars whose ring moves, alternating with the same avatars
//                              without it every 60 frames, row B11;
//                              --resizes N presents N frames on the synchronous resize path first, as a resize drag does, row R3;
//                              --resizes-late N presents N of them after frame 300 while a frame waits for its late start)
//                              (--tree --windows N opens N windows of one host side by side, each with the tree scene, all of
//                              them moving: the time to open each, each one's intervals and missed
//                              frames, and the bytes the loop allocated, row MW1, SeveralWindows.cs)
//                              (with --tree the window is the Windows host's and the tree its window core's, on a thread in COM's
//                              single-threaded apartment, row PL1; with --mica the window shows Mica behind a composition swap
//                              chain, row TB1, and the report's swap_chain says which it got; the report adds host, presents, frames_not_presented,
//                              main_builds, text_input, accessibility_tree, the series a11y_ms (the accessibility stage, timed
//                              apart from build_ms and cpu_frame_ms), uia_provider and os_pointer (1 when the window has the
//                              host's UIA provider, and when the OS's mouse messages reach the core's input), and with --hover
//                              hover_misses (moves after which the node the hit test gives at the move's point was not
//                              hovered), hover_on_other_box (moves whose point is another box's than the target's),
//                              hover_other_box_index, layout_width and layout_height: Frames.cs. Two switches of the
//                              environment, read only by this benchmark (Scene.cs): XYLEMUI_E2E_NO_UIA=1 takes the host's UIA
//                              provider off the window before it shows, so no accessibility tree is made (uia_provider=0,
//                              accessibility_tree=0); XYLEMUI_E2E_NO_OS_POINTER=1 takes the OS's mouse messages off the core's
//                              input after it attaches (os_pointer=0))
//   resize-capture [--steps N] [--interval-ms N] [--settle-ms N] [--mica | --custom]   a window of stripes resized with
//                              SetWindowPos while Desktop Duplication counts the desktop images whose frame does not fit the
//                              window: stretched, or ending before the window's edge; with a bar, those whose caption buttons
//                              are not at the edge (row RS1, ResizeCapture.cs)
//   wm-size [frames] --resizes N | --resizes-late N  (N even)
//                              frames --tree whose resizes change the host's window with SetWindowPos, through WM_SIZE, the
//                              host's synchronous render, and the window core's Resize (row PL1, HostResize.cs), where
//                              frames' --resizes call the window core's Resize; takes frames' tree options. Reports frames'
//                              fields, and wm_resizes, wm_sizes, dropped_nested_resizes, and the series wm_size_to_present_ms,
//                              set_window_pos_ms, to_wm_size_ms, wm_size_to_draw_ms, resize_draw_ms, resize_present_ms
//   frames-heavy N [frames]    the same with N full-window translucent rectangles (Present under GPU load, row R2)
//   gpu-fence [rounds] [copies] how the UI thread learns that the GPU finished: fence, event, EnqueueSetEvent (row R2, no window)
//   event-latency [samples] [--presentmon <exe>]   a posted message to the present call and to the display (the stand-in for input latency)
//   resize-text [passes]       relayout of 10,101 text leaves after a window resize, cache hits and misses
//   sort-bytes                 no window: the bytes per call of each form of sort the frame path uses (Issue #2152, SortCost.cs)
//   resize-long-text [lines] [passes]  no window: one text of N lines (10,000 by default) broken again at a new width at each pass
//   text-align [start|center|end|justify]  no window: resize-text's tree with the root column's alignment: the first layout, the
//                              resizes, the draw stage, and a change of the alignment (row T18, TextAlignCost.cs)
//   text-align-body [start|justify] [font]  no window: one screen of Japanese body text: the layout, the first frame, and the glyph
//                              images it puts in the atlas (row T19, TextAlignCost.cs)
//   text-trim [none|end|end2|start|middle]  no window: resize-text's tree with the root column's trimming: the first layout, the
//                              resizes, the draw stage, and a row moved with trimmed states on the rows (row T17, TextTrimCost.cs)
//   text-shadow-move           no window: the frames in which the shadow of 100 texts, or of one of them, moves its color or its blur
//                              (row T14)
//   text-spacing [noto|meiryo] [plain|punct|sentence] [width]  no window: resize-text's tree in a font with or without halt, of a
//                              text without punctuation, with a trimmed pair, or with marks that do not pair, its leaves shrunk
//                              or of a fixed width: the first layout, the lines, the resizes, their bytes, and reshapes (row T22,
//                              TextSpacingCost.cs)
//   bidi-text [english|japanese|arabic|hebrew|mixed]  no window: 1,000 wrapped leaves of text of one direction or both: their
//                              text replaced, new widths, and the draw stage, and their bytes (row P03a, BidiTextCost.cs)
//   text-shadow [--plain]      no window: 2,960 glyphs drawn into a texture by the hardware, alone and with a shadow at blur radii of 4
//                              and 16, with a shadow whose blur moves, and 1,000 lines; --plain leaves the shadows out (row T14,
//                              TextShadowCost.cs)
//   text-buffer N [string|rope [chunk]]  no window: a character typed into a text of N characters held by a string or by a
//                              TextBuffer, with the 40 lines around it: each stage to the frame's end, the bytes the text keeps,
//                              and its reads (row DV2, TextBufferCost.cs)
//   code-field N [--a11y] [--long] [--mixed]
//                              no window: a code field over N lines: a character, Enter, scrolls, and the lines drawn again, each to
//                              the frame's end; --a11y: with the tree for assistive technology active; --long: lines of
//                              10,000 characters; --mixed: lines with Hebrew words (row DV3, CodeFieldCost.cs)
//   text-style [passes]        no window: a size, then a weight, set on the root column of resize-text's 10,000 text leaves,
//                              against the same value set on each leaf: the setters' time, the layout pass after them, the
//                              leaves marked and resolved, and the setters' bytes (row TS1, TextStyleCost.cs)
//   font-picks [rows] [passes] [--ask]  no window: a layout pass over N rows (500) of new texts of mixed scripts, with the fonts
//                              DirectWrite picked remembered, or asked for each time (Issue #1968, FontPicksCost.cs)
//   text-style-buttons [buttons] [passes]  no window: the three setters Fluent.Button's effect writes on N centering rows (1,000
//                              by default), with the values they hold and with others: their time, the leaves resolved (three
//                              walks a button) and marked, and the layout pass after a change of the typography (row TS1)
//   theme-follow               no window: 1,000 Fluent.Buttons in a window core wrapped by FluentRoot.Wrap, with a window tier
//                              of the scene's: their build (time, bytes, live scopes), the app's theme switched light to dark
//                              and back and Standard to Compact and back, the OS's appearance changed light to dark and back
//                              while the window follows it, the way back from the app's theme to the OS's, each in stages
//                              with its bytes and frames, and a hover frame (row TH1, ThemeFollowCost.cs)
//   locale-wrap                no window: 10, 100, and 1,000 text rows each wrapped in Localization.Provide with a signal of
//                              its own, against one shared signal: the locale effects and heap they keep after they are
//                              disposed, over 5 builds, and a change of one row's and of every row's locale (Issue #1345)
//   a11y-hide-show             no window: the accessibility update of a frame that hides or shows a box of 1 button, 100
//                              buttons, a heading with a side object and a relation, or a text field, with the tree made:
//                              its time and bytes (Issue #1279, HiddenNodeCost.cs)
//   layout [samples]           the four layout times of 10,101 nodes in three scenes (design §3.2, row L1a)
//   layout-loop scene kind N   one of them (kind change, fixed_row, content, or width; scene absolute: its change; scenes grid, subgrid, subgrid_flat, the same with _2500, and subgrid_depthN: change or width) repeated N times on one tree, for a profile
//   glyph-refused [requests]   a request refused at the atlas's page limit, against a cached one
//   glyph-resolve [runs]       ResolveGlyphs for a frame of 1 to 431 new glyphs, and of emoji, on 1, 2, and 4 threads (row T5)
//   glyph-resolve-child N T [--emoji] [--from F]  one sample of it: N new glyphs on T threads, to the workers from F on
//   hit-region                 writing a hit region, and testing a point against 1,000 that miss it, rounded, square, and in a clip (rows R4e, HT1)
//   push-move                  writing a rectangle in a move by whole pixels, and the move's push and pop, at 100 % and 175 % (Issue #1807)
//   input                      delivering a pointer move through routes of depth 1 and 50, and one that changes the hover (row V1c)
//   group-draw                 the draw stage of 1,000 leaves 1 and 10 below a state group's mark, plain, with a group look, and
//                              with the mark hovered, with no window (row P02d5)
//   group-show                 one hover change of a row of 1,000 whose button its group's look shows, with the accessibility
//                              tree made, and its control with a group look of a color, with no window (row G1)
//   image-upload [runs]        an image's upload with its mipmaps, by size: the CPU time of the draw that uploads it and the
//                              time until the GPU has done its frame (row IM1)
//   external-surface <form> <width> <height> <app GPU ms> [seconds]
//   external-surface-window <folder>   the same in a real window for about 40 s (opens a window; ExternalSurfaceWindow.cs)
//                              pictures of an app's own device: the frames that show them, and how late they come (row XS1)
//   image-decode <file> [runs] one image file decoded at its size and at the widths 1,024, 400, and 100 (row IM1, 1b-2)
//   image-tree [frames]        a frame of 100 image elements against 100 boxes, its CPU time and bytes (row IM1, 1b-2)
//   image-scroll [frames]      the 100 images of design §11.3 scrolled under the default limits of the image cache: the frame's
//                              CPU time, the bytes allocated, and the cache's counts (row IM1, 3a)
//   image-windows [frames]     no window: two windows of an app that show the same 100 images, painted in turn: the frame's CPU
//                              time and bytes, and the textures (row RP1, ImageWindowsCost.cs)
//   image-renderers [frames] [--warp]  no window: the CPU time of the renderer's Draw of 100 images, on one renderer and on two of
//                              one device, against 100 boxes (row RP1)
//   image-across-windows [report]  opens windows for about 6 s: one picture in two windows, one that moves between them, and a lost
//                              device, with the decodes, the uploads, the textures, and the pixels (row RP1, ImageAcrossWindows.cs)
//   listbox                    no window: a list box of 10,000 items, and one in 100 groups: the arrows', typing's, the band's,
//                              and the staying headers' steps, timed by stage, with their bytes (row B4, ListBoxCost.cs); with
//                              --a11y, the lists in groups with the accessibility tree, its update a stage of its own
//   tree                       no window: trees of 11,000 rows, of a node with 10,000 children, and 10 deep: the keys', the open
//                              nodes' set's, the checks', and the staying ancestors' steps, timed by stage, with their bytes
//                              (row B4, TreeCost.cs)
//   columnview                 no window: a column view of 100 roots, 10,000 children, and 100,000 leaves: the arrows' steps in a
//                              column, with and without a column made again, Right and Left across columns, and the scroll across,
//                              timed by stage, with their bytes (row B4, ColumnViewCost.cs)
//   cascader-fit               no window: a Fluent cascader's column of 10, 1,000, and 10,000 texts fitted to its widest text with
//                              the system's fonts, timed, with its bytes, and a column whose first text reaches the most
//                              (row B2b, CascaderFitCost.cs)
//   flipview                   no window: a flip view of 1,000 pages: each frame of a swipe's spring to the next page and back,
//                              of a wheel's notch, of the app's key, and of the arrows, timed, with their bytes and the pages made
//                              (row B4, FlipViewCost.cs)
//   virtual-auto-length        no window: a list of 10,000 rows in a box whose length its rows give, up to a MaxHeight of 300,
//                              with an estimate right, too small, and too large: the first frame, a frame after a resize, its
//                              bytes, and the rows made (Issue #1188's item 5a, VirtualAutoLengthCost.cs); then the list with no
//                              limit in a column that scrolls (Issue #2400)
//   chatlist                   no window: lists of 10,000 and 100,000 rows that keep to their end, against ones that do not: the first
//                              frame, an item added at the end, the last row growing, and a scroll, with their bytes (row CT1a,
//                              ChatListCost.cs)
//   layout-roots [leaves]      no window: a root column of text leaves (10,000 by default) whose size the root sets, set to another
//                              value and back: the setter's time and the layout pass after it (Issue #1558, LayoutRootsCost.cs)
//   item-sets                  no window: a list of 10,000 rows that scrolls a row and a page a frame, and 1,000 boxes added
//                              and taken out: beside no radio group, one, and ten with an open menu; and one radio hidden and
//                              shown (Issue #1623, ItemSetsCost.cs)
//   swipe                      no window: a set of tabs of twenty pages of 2,002 nodes whose stack swipes: the frames of the
//                              drag's start, its moves, the release, the spring, and the rest, on and back, and the app's switch,
//                              timed by stage, with their bytes (row B5, SwipeCost.cs)
//   menu                       a 10-item menu over the todo sample: the frame that opens it, and its key and hover frames (row P02d)
//   menubar                    a 5-item menu bar over the todo sample: the frames that select it, move in it, open a menu, and switch menus (row P02d3)
//   dialog                     a confirm dialog over 1,000 buttons: the frame that opens it, its steady, Tab, and motion frames, and ConfirmAsync (row B7)
//   dialog --count <form> [n]  n rounds of the awaited or the declared dialog, for a trace that counts their objects (row B7)
//   show-motion                the draw stage of 1,000 Shows, a popup of 1,000 boxes, and 500 stacks on their way in or out under
//                              each motion (fade, slide, scale, by size), and their bytes (row B7, ShowMotionCost.cs)
//   prompt                     PromptAsync and an about dialog over 1,000 buttons: the frames that open them, the steady, Tab, and
//                              typing frames, and the rounds of PromptAsync and ConfirmAsync (row B7, PromptCost.cs)
//   prompt --count <form> [n]  n rounds of PromptAsync, ConfirmAsync, or the about dialog, for a trace that counts their objects (row B7)
//   datepicker                 a calendar date picker of one day, one of a range, and one whose days are empty boxes, over the
//                              todo sample: the frames that open and close the calendar, in stages, with their bytes (row B12,
//                              DatePickerCost.cs)
//   datepicker --opens N       the picker of one day's calendar opened and closed N times, for a profile (row B12)
//   datepicker --close-parts [N]  the bytes of N closings of the picker of one day, beside the focus leaving its field and coming
//                              back with no popup (row B12)
//   calendar [--a11y-tree]     a calendar of one day over the todo sample, without a look and in the Fluent one: the frames of an arrow
//                              inside the month, of an arrow over its end, and of Page Down and Page Up, in stages, with their
//                              bytes; with --a11y-tree, with the accessibility tree alone (row B12, CalendarCost.cs)
//   schedule [--appointments N] [--a11y-tree]  a week of N appointments (500), without a look and in the Fluent one: the frames that
//                              make it, show the week after or before, and scroll the hours, in stages, with their bytes; with
//                              --a11y-tree, with the accessibility tree alone (row SC2, ScheduleCost.cs)
//   schedule --month [...]     the same of a month: the frames that make it, show the month after or before, and give it a height
//                              with room for more or fewer lines (row SC3)
//   schedule-timeline [--a11y-tree]  the timeline of a week of 300 rows with 60 appointments each: the rows' layout, the frames that
//                              open it, show another week, scroll it both ways, change its width, and fold a group, and those of a
//                              scroll without the lines of the times and without the titles that stay (row SC8, ScheduleCost.Timeline.cs)
//   schedule-timeline-drag     the same timeline without a look: the frames of drags of an appointment from a row to the next and
//                              back, of its start and its end, at the edges where it scrolls, and of a trace over free time (row SC9,
//                              ScheduleCost.TimelineDrag.cs)
//   datetimefield              a segmented date and time field over the todo sample: the frames of its arrows, a digit, and Enter,
//                              in stages, with their bytes (row B12, DateTimeFieldCost.cs)
//   rollingpicker [--a11y-tree]  a date picker and a time picker over the todo sample, without a look and in the Fluent one: the frames that open and close their
//                              popups and of Up and Down in each column, in stages, with their bytes; with --a11y-tree, with the
//                              accessibility tree alone (rows B12 and B14, RollingPickerCost.cs)
//   button-make                1,000 headless buttons made in a scope and taken out with it: the microseconds and bytes of each (row B7)
//   form                       100 labelled text fields as fields of a form with a validation, and as plain rows: making them,
//                              a keystroke that runs a validation, and FormState.Validate (row B9, FormCost.cs); with --accesskit,
//                              the keystrokes' accessibility stage in a hidden window's tree; with --a11y-tree, in the tree alone
//   textruns [--lines N] [--samples N] [--a11y-tree] [--no-edits] [--character-only] [--native-padding N] [--mixed]
//                              a focused field of 10,000 lines: the accessibility stage after a scroll, a caret move, a character,
//                              and Enter, in a hidden window's tree; with --a11y-tree, in the tree alone; with --no-edits, only the
//                              first two (row P02g2, TextRunCost.cs)
//   dragdrop                   a drag over the todo sample's rows: the frame of each move that changes the drop target (row DD1)
//   hovercard                  a hover card over the todo sample: a move over its anchor and over it, with it open (row B7)
//   tooltip [fluent]           a tooltip over the todo sample: the frame that shows it, with its bytes, and a move with it shown
//                              (row P02d2); with fluent, Fluent's tooltip on its board under the theme (row B6, TooltipCost.cs)
//   popup-kinds                1,000 buttons with a standard popup and one that takes no focus of 10 nodes: the frames that open and
//                              close each, hover and Tab with it open, and Tab, Esc, and F6 into and out of it (row PP1, PopupKindCost.cs)
//   popup-over-view <width> <height> [rounds] [scene]  opens a window: popups over a native view opened and closed, their pictures' time
//   popup-fade [frames]  opens a window: a fading dialog over a native view, its picture's edges read from the screen
//                              and memory (row NV1, PopupOverViewCost.cs)
//   popup-place                100 open popups of Transient whose anchors move in each frame: the frame that places them again,
//                              and its bytes (row B6, PopupPlaceCost.cs)
//   view-place                 the part of a frame that places native views, with none, one at rest, and one that scrolls, turns, or
//                              zooms: its time and bytes, in a window that is never shown (row WV1, ViewPlaceCost.cs)
//   fluent-teaching-tip        100 open Fluent teaching tips whose anchors move in each frame: the frame that places them and
//                              builds their lists again, and its bytes (row B6, FluentTeachingTipCost.cs)
//   toast                      1,000 buttons and a toast host: the frames that show and close a toast, by stage, with their bytes,
//                              and a hover frame with a toast shown and with none (row B6, ToastCost.cs)
//   teaching-tip               1,000 buttons with a teaching tip on one and one with no target: the frames that open and close
//                              each, by stage, with their bytes, and a hover frame with it open and with none (row B6,
//                              TeachingTipCost.cs)
//   progress-ring              1,000 buttons with and without an indeterminate ring that turns each frame: the steady frame's time,
//                              bytes, and list builds (row B6, ProgressRingCost.cs)
//   candidates                 a field with a candidate list of 1,000 and one without: a keystroke's frame, the keys that move the
//                              selected candidate, a composition's update, and the frames that open and close the list (row PP1,
//                              CandidateCost.cs)
//   font-picker [--pages]      the Fluent font picker over the machine's fonts: the first open and one a row at a time to the end (or a
//                              page at a time): the time of the frames that open a font, the bytes, and the memory after the end
//   font-closing               the font picker's fonts opened, then 75 s with no frame and 75 s with a frame each tick: the looks and
//                              the frames that close fonts not read for 30 s, and the private bytes (row T20, FontClosingCost.cs)
//   mention-token              the @ field and the token field over 1,000 candidates: a keystroke with 10 atomic ranges, a word that
//                              filters the list, a keystroke in the token field, and the frames that add and remove a chip (row B9,
//                              MentionTokenCost.cs)
//   button-press               a held repeat button and a held hold button over the todo sample: a repeat's frame and a progress
//                              frame, their time and bytes (row B1, ButtonPressCost.cs)
//   segmented-arrow            two segmented buttons over the todo sample, one chosen at a time and several: the frame of the
//                              right arrow, its time and bytes (row B1, SegmentedArrowCost.cs)
//   tabs                       twenty tabs of 2,001 nodes and a hundred that overflow: the frames of Control+Tab to a made tab and
//                              to a new one, of the strip's arrow, of End and Home, of a move by the keys, of a close, and of a drag over the tabs,
//                              their stages and bytes (row B3, TabsCost.cs)
//   tabs --count <n>           n tabs of 2,001 nodes, each selected for the first time, for a trace that counts their objects (row B3)
//   tabs --closes <n>          n scenes of twenty tabs of 2,001 nodes, each tab closed by Delete, for a trace that counts the objects of a close
//   palette                    no window: the command palette over 500 actions: a keystroke's frame beside that of the field alone, the
//                              keys that move the selection, and the frames that open and close it (row B8, PaletteCost.cs)
//   tab-overview               no window: a tab overview of 20 and 50 tabs at 100, 150, and 200 % on the hardware's device: the frames that
//                              draw the pictures, their stages and GPU time, the frames after them, and the memory (row B5, TabOverviewCost.cs)
//   paths [scene] [frames] [--warp] [--adapter n]  no window: the paths of row R5, in one of the scenes of PathCost (line-1000, line-10000, area-10000,
//                              links, icons, icons-moving, none, curves and boxes, both -turned, -uneven, or -mixed; each with -gradient, cards-10 and the others): the points, the list, the draw, the GPU, and the bytes; paths machine tells the
//                              GPUs, screens, and processor
//   combine [scene] [samples]  no window: one shape made of two (circles, outline-100, outline-1000, curves-100, or curves-1000), and a shape
//                              moved: the time and the bytes (row R15, CombineCost.cs)
//   device-recovery <jpeg>     the recovery from a lost device, offscreen on WARP and the hardware: its parts, its frames, the
//                              memory after 31 recoveries, and the shaders' bytecode (row R1, DeviceRecoveryCost.cs)
//   texts-marker [nolanguage] [--a11y none|tree|accesskit] [--texts none|all|one]
//                              no window: row M1b's texts window on the hardware's device, 200 frames that switch its marker
//                              alone: whole, to the draw, the draw, the GPU, the bytes, and the frame log's stages; --a11y starts
//                              the accessibility tree, or AccessKit's provider of a hidden window (TextsMarkerCost.cs)
//   buttons-theme [switches]   no window: row M1b's buttons window on the hardware's device at scale 1, the theme and the marker
//                              switched as the T key switches them (100 times by default): the switched frame whole, to the draw,
//                              the draw, the GPU, the bytes, and the frames after it (TextsMarkerCost.cs)
//   tile-clip [--first-unclipped]  no window: 100 dark Fluent tiles with pictures on the hardware's device, with and without the
//                              rounded clip of their corners, alternating every 60 frames: the build stage, the draw, the GPU time,
//                              the bytes, and the layers (row B4's 13a, TileClipCost.cs)
//   box-frame                  no window: 1,000 boxes with hit regions on the hardware's device, plain, clipping, with a transition at
//                              rest, and rotated, alternating every 60 frames: the draw stage, the draw, the GPU time, and the bytes
//                              (Issue #1189, BoxFrameCost.cs)
//   pinch-cost [repeat|repeat-steps|drift|drift-steps] [frames]  no window: frames' --scopes pinch text on the hardware's device
//                              at 150 %, in frames' scale (repeat) or in one that does not come back (drift), at the scale or at
//                              the steps of the window's motion: the build, the draw, the GPU time, the glyphs rasterized, the
//                              evictions, and the bytes (row R13, PinchCost.cs)
//   page-stack                 ten pages of 1,001 nodes: the frames of going on to a new page and of Alt+Left back, their stages and
//                              bytes (row NS1, PageStackCost.cs)
//   select                     a 10-option select over the todo sample: the frame that opens it, and its key and hover frames (row P02d2)
//   slider                     a slider and a range slider over the todo sample: the input, layout, and frame stages of a drag move
//                              and of a key, the bytes per frame, and the layouts (row B2a)
//   scrollbar                  no window: a drag of the Fluent scroll bar's thumb over 10,000 rows of VirtualFor: the input, layout,
//                              and frame stages, the bytes per frame, and the frames that lay the bar out (row B10, ScrollBarCost.cs)
//   table-scroll               no window: 10,000 rows of VirtualFor with 100 virtualized columns (VirtualCells) set 3 px a frame
//                              across, then down: the input, layout, and frame stages, the bytes per frame, the cells made, and the
//                              frames laid out again (row B4, TableScrollCost.cs); then 100,000 rows of 50 columns with two
//                              frozen (row V2D)
//   timeline                   no window: 300 rows of VirtualFor, each a week with 60 events, made with VirtualSpans and with For
//                              making every event, set 3 px a frame across, then down: the input, layout, and frame stages, the
//                              bytes per frame, the events made, and the frames laid out again (row V2D, TimelineCost.cs)
//   table                      no window: Primitive.Table over 100,000 rows and 100 columns set 3 px a frame across, then down,
//                              beside the same rows with every column's cell made, and drags of a column's edge in a table of
//                              shares that grows and in one that redistributes: the input, layout, and frame stages, the bytes
//                              per frame, the cells made, and the frames laid out again (row B4, TableCost.cs)
//   table-fluent               no window: Fluent.Table over the same rows and columns set 3 px a frame across, then down: the same
//                              figures, with the looks' rows and cells and the lines left out at the frame (row B4, Issue #1751)
//   datagrid-edit              no window: Primitive.DataGrid over the same rows and columns set 3 px a frame across, then down,
//                              with read-only columns and, when built with them, editable ones, each with a cell look and with
//                              none: the same figures (row DG1, Issue #1822, TableCost.cs)
//   datagrid-copy              no window: text::Copy on a data grid of 100,000 rows and 10 columns with 1,000, 10,000, and 100,000
//                              rows selected, with all, and with the last alone: the time, the bytes, and the characters of a copy
//                              (row DG1f, Issue #2331, GridCopyCost.cs)
//   datagrid-sort              no window: Primitive.DataGrid over 100,000 and 1,000,000 rows of five typed columns, sorted by one
//                              column and by three, rising and falling in turn: the milliseconds and the bytes of a sort with its
//                              frame, and the frame that changes nothing (row DG1b, DataGridSortCost.cs)
//   datagrid-filter            no window: Primitive.DataGrid over 100,000 and 1,000,000 rows of five typed columns, filtered by
//                              the bool column and by 100 names in turn, and the name column's value list of 50,000 texts opened:
//                              the milliseconds and the bytes of each with its frame, and the frame that changes nothing (row DG1c,
//                              DataGridFilterCost.cs)
//   document-edit              no window: an edit of one item of a list of 10,000 items, and of one of 10,000 paragraphs, in the
//                              document view: the change, the layout, the rest of the frame, and their bytes (row RT1)
//   propertygrid               no window: Primitive.PropertyGrid of 1,000 items in 10 categories: a letter typed and Backspace in
//                              its search field that keep the items and that filter them, the list's scroll, and Tab across its
//                              editors: the input, layout, and frame stages and the bytes of each step (row B4, PropertyGridCost.cs)
//   modal-a11y [--accesskit]   the accessibility stage of the frames that open and close a modal dialog over 1,000 and 10,000
//                              buttons, and that rename a button behind it: its time and bytes (Issue #1747, ModalA11yCost.cs);
//                              with --accesskit, in a hidden window's tree
//   table-a11y                 no window: the accessibility stage over a table of text cells (samples/Table's 4 rows, and 1,000
//                              rows of 4 columns): its time and bytes in frames that change nothing, a cell's text, the selection,
//                              and the scroll, with the first row's name (Issue #1460, TableA11yCost.cs); `table-a11y --pad N`
//                              also makes a string of N characters in each cell frame's window
//   tree-table                 no window: Primitive.TreeTable over 100 open roots of 1,000 children and 100 columns set 3 px a
//                              frame across, then down, then root 0 closed and opened each frame: the input, layout, and frame
//                              stages, the bytes per frame, the cells made, and the frames laid out again (row B4, TreeTableCost.cs);
//                              `tree-table --roots N --children M` changes the tree
//   annotated-bar              no window: an annotated scroll bar with 50 labels and 10,000 marks: the layouts and bytes of wheel
//                              frames and of the detail label's moves, the time to join the marks again, and the frame stage beside
//                              a plain bar's (row B10, AnnotatedBarCost.cs); `annotated-bar fluent` with the Fluent looks
//   selection                  no window: row B2a's Fluent parts over the todo sample: the input, layout, and frame stages of
//                              drags and keys, the bytes per frame with a drag's press and move frames apart, and the layouts
//   frame-times                no window: what the developer tools' times add to a frame, to an entry of the OS, and to a frame of
//                              10,000 nodes measured one by one; publish it with -p:XylemUIDevToolsSupport=true (row DT2)
//   card-hover                 no window: 20 selectable Fluent cards over the todo sample: the input, layout, and frame stages
//                              of the pointer moved onto and off a card, the bytes per frame, the layouts, and the shadow's changes (row B11)
//   fluent-dialog              no window: the Fluent confirm dialog over 1,000 buttons: the stages of the frame that opens it, the
//                              bytes of its motions, of open frames, and of resizes that do and do not cross 480 (row B7)
//   commandbar-flyout          no window: Fluent.CommandBarFlyout of 5 primary and 6 secondary items over 1,000 buttons: the
//                              stages of the frame that opens it standard and transient, the bytes of its motion, and the time and
//                              bytes of Down, Right and Left, and Enter on "More" (row B8, CommandBarFlyoutCost.cs)
//   emoji-picker [w h]         no window: Primitive.EmojiPicker with DirectWrite's fonts: the frame that shows it with and without
//                              the check of which emoji the fonts draw, and the time and bytes of the frames of a scroll through
//                              the list and of typing in the search field (row B8, EmojiPickerCost.cs)
//   emoji-picker-once [w h]    no window: the first show of the picker in the process, once
//   viewbox                    a viewbox the window's width stretches, over 1,012 nodes of rows of text and boxes: the input,
//                              layout, and frame stages of a resize, its bytes, and the layouts under the viewbox (row B3)
//   height-factor [factor|height]  a settings screen of 3,122 nodes whose one section opens by its height factor through a signal
//                              (factor) or by its height (height): the input, layout, and frame stages, the bytes, and the layouts
//                              (row L14)
//   expander                   an accordion of 20 sections of about 100 nodes that opens one, every content made, with WinUI's motion: the
//                              input, layout, and frame stages of the frame that switches the open section and of the frames where
//                              the two motions run, and the bytes of 1,000 switches (row B3, ExpanderCost.cs)
//   fluent-tabs [plain|bold]   a Fluent.Tabs of 10 tabs over contents of about 100 nodes, every content made: the input, layout, and
//                              frame stages of the frame that switches the tab and of the frames where the selected indicator
//                              slides, and the bytes of each over 1,000 switches; plain: the same tabs with Primitive.Tabs and no
//                              look; bold: plain with the selected tab's text at weight 600 (row B3's theme, FluentTabsCost.cs)
//   fluent-rows                no GPU: making and taking out a Fluent.ListBox, a Fluent.Tree, and a Fluent.ColumnView of 10,000 rows
//                              in 1,200 x 800, the rows their ranges show made: the medians, the bytes, and the nodes (Issue #1800,
//                              FluentRowCost.cs)
//   splitview                  a split view's drag over two panes of 5,000 nodes, and its arrow, Enter, and window resize over three
//                              panes, one keeping pixels: the input, layout, watcher, and frame stages, the bytes, and the layouts
//                              (row B3, SplitViewCost.cs)
//   dock                       no window: a Fluent.Dock: the resize of 20 panels in groups split four deep, the drag of the line between
//                              two groups, and the move of a panel of 1,000 and of 10,000 nodes: the input, layout, and frame stages
//                              and the bytes (row DK3, DockCost.cs)
//   fluent-step                no window: row B3's Fluent stepper and splitter over the todo sample: the input, layout, and frame
//                              stages and the bytes of a splitter's press and release and of a step's selection (FluentStepCost.cs);
//                              `fluent-step primitive` makes the stepper without the theme's look
//   fluent-inputs              no window: row B9's form of 30 Fluent fields: the input, layout, and frame stages and the bytes of a
//                              frame that builds the window's list, of a move of the focus, and of the frames of the line of the
//                              focus (FluentInputsCost.cs); `fluent-inputs primitive` makes the form without the theme's look
//   navigation                 no window: Primitive.NavigationView in the automatic form over contents of 1,000 nodes of rows of
//                              text and boxes: the stages and bytes of a resize inside a band, against the fixed left form, of one
//                              that crosses a band, of an effect that changes the tree after every layout, and of an item's first
//                              selection (row B5, NavigationCost.cs); `navigation nosize-first` runs the fixed form first
//   navigation --count <n>     n items, each selected for the first time, for a trace that counts their objects (row B5)
//   navigation-fluent          no window: Fluent.NavigationView of 10 items with icons, in the top and the left form: the input or
//                              tick, layout, and frame stages and the bytes of a repaint, of a selection, and of the frames of the
//                              bar's slide and of the mark's fade, and the same of Fluent.PagerControl's bar over 7 page buttons (row
//                              B5, FluentNavigationCost.cs)
//   overflow                   no window: a toolbar of 20 commands that hides those that do not fit, in the Core mechanism (a) and in
//                              the trial that writes the first that does not fit to a signal and lays out again (b): the input,
//                              layout, second layout, and frame stages of resizes that hide and show commands and that keep them,
//                              their bytes, and the layouts (row B5, OverflowCost.cs); and the same with priorities (p), as
//                              Primitive.CommandBar without and with them (bar, barp), with a frame of Right in the bar (row B8),
//                              and as Primitive.NavigationView in the top form (nav, row B5)
//   breadcrumb                 no window: Primitive.BreadcrumbBar of 20 crumbs that hides those that do not fit from the start,
//                              against the same slots by hand in the Core mechanism (row): the input, layout, after, and frame stages
//                              of resizes that hide and show crumbs and that keep them, their bytes, and the layouts; and a frame of
//                              Right or Left in the bar (row B5, BreadcrumbCost.cs)
//   pager                      no window: Primitive.PipsPager and Primitive.PagerControl of 20 pages, in ButtonPanel and in NumberBox:
//                              frames of Right or Left and of a selection set from outside, their bytes and layouts; and 1,000 pips
//                              pagers made, their time, bytes, and scopes (row B5, PagerCost.cs)
//   touchpad                   a frame's poll of a hidden window's DirectManipulation viewport with no contact (row I1c)
//   segment                    grapheme clusters and line break opportunities of a screen of text, per character (row T1)
//   record-text                no window: the text of a record of each kind, the type's name in a NativeAOT publish and the
//                              values under the JIT (design §0.1, "record の文字", row TH3)
//   number-format [--calls N]  no window: one TryFormat into a span and one Of(value) written through a NodeTextWriter's
//                              interpolation, for en's and ja's decimal, percent, USD, and short compact formats with a decimal
//                              and a double; per case the ns of a call (median, min, max of 7 batches of N calls, 200,000 by
//                              default, after 10,000 unmeasured), bytes per call (0 on NativeAOT), and the methods JIT
//                              compiled in the window (row LC2, NumberFormatCost.cs)
//   date-format [--calls N]    no window: the same two ways and figures for en's and ja's yMd and yMMMMEEEEd with a DateOnly, jm
//                              12-hour and 24-hour with a TimeOnly, jmz with a DateTimeOffset at +9 h, and yMd joined with jm
//                              with a DateTime (row LC2, DateFormatCost.cs)
//   recurrence [--calls N]     no window: the dates of 500 recurrence rules in one week and six, started 1 year and 20 years before,
//                              with no end and with a count, and one endless daily rule over a month, started up to 2,000 years
//                              before; per case the µs of a pass (median, min, max of 15 batches of N passes), its bytes, and its
//                              dates (row SC7, RecurrenceCost.cs)
//   messages-switch            no window and no GPU, the frames of a tree of 800 x 600: the frame that switches 1,000 text leaves of a stand-in
//                              message dictionary from en to ja and back, its bytes, and frames with no change (row LC3,
//                              design §4.11 "決める前に測ること" 1, MessagesCost.cs); --same-text: each leaf reads its message
//                              and shows the template's text in a language of its own, so a switch lays out no text;
//                              --reader switch|delegate|array: how a leaf reads its message (MessagesCost.cs)
//   message-reads <way> <n>    no window: the tree of messages-switch, then n rounds of 1,000 reads of the way (switch, delegate,
//                              array, switch_one, delegate_one, switch_k10 to switch_k500, switch_shuffled, delegate_shuffled,
//                              switch_k1)
//                              and nothing else, for a counter of hardware events (row LC3, MessagesCost.cs)
//   messages-plural            no window, the same tree: 1 and 100 text leaves of a plural message whose count changes in every
//                              frame, written as a string and through a NodeTextWriter: the frames' time and bytes, and the
//                              frames that allocated with the collections across them, from the counts 1,000 and 3,000 (row
//                              LC3, "決める前に測ること" 2, MessagesCost.cs)
//   messages-offset [--calls N]  no window: one call of a generated plural, selectordinal, and # with offset: on an integer, inside
//                              and outside of a long's range and without offset:, and of the selections and the number alone with
//                              the difference as a long and as a decimal: time, thread cycles, and bytes (row LC3,
//                              MessagesOffsetCost.cs)
//   messages-format [--calls N] [--direct-first]  no window: one call of a generated message that writes an int with no format,
//                              a currency, and a date and a time of yMd+jm, next to the same formats written without the message
//                              (after them, or before them with --direct-first): time, thread cycles, and bytes (row LC3,
//                              MessagesFormatCost.cs)
//   rich-text [plain|ranged] [--shadows]  the layout, draw, restyle, and link hover of text leaves with ranges, next to plain ones
//                              (row T12); --shadows gives all of them a shadow (row T14)
//   inline-objects             the layout, draw, and relayout of text leaves with inline objects, next to plain ones (row T13)
//   shapes                     the shapes of row R4a, to compare with benchmarks/compare/shapes.html in a browser
//   curves                     the lines, ellipses, and arcs of row R4b, to compare with benchmarks/compare/curves.html
//   dpi-awareness              whether the process is per-monitor DPI aware (V2) when fonts and glyphs come before the window (row W1)
//   draw-text [--cold]         DrawText of a screen of 40 lines whose glyphs are in the atlas, per glyph (row T5); --cold: the
//                              frame scene's line once per frame with the caches emptied before, as a frame calls it
//   font-fallback [splits]     the font fallback of a line: the first split, a split again, one match, the bytes (row F1)
//   dependency-order [sets]    an effect that alternates the order it reads two computed chains of 1, 10, 100
//   scope-cost                 ADR 0001: four ways to hold cleanups, and scopes rebuilt each frame
//   startup-draw [runs]        the start with no window: launch to the first frame drawn in a texture on the hardware, and the
//                              first frame with a clip after it (StartupDraw.cs)
//   startup-draw-child         the child of startup-draw
//   paint-gpu [frames]         no window: the GPU time of large fills that do not move, on the hardware (PaintGpu.cs)
//   startup-child [--idle]     the child of startup and idle
//   app [--static] [--period ms]  the scene as an app, animated (at most one frame per period) or drawn once, for `external`;
//                              the space key switches its marker's color (for `input-latency`); --tree draws it from a UI tree with
//                              WindowFrames, the path of an app (row R3), in a window of the Windows host (row PL1); --mica
//                              with --tree shows Mica behind it (row TB1); --beside with --tree opens a second window of the
//                              host whose scene moves all the time, to the right (row MW1)
//   atlas-windows N [frames]   no window: N copies of the todo sample's window with one glyph atlas, each with a tree and an offscreen
//                              renderer on one device: their memory, and the time of a Draw that sends 20 new glyphs (row MW1,
//                              AtlasCost.cs)
//   atlas-rest [rounds]        no window: a frame of such a window with its glyphs in the atlas, and after another window's glyphs
//                              took their room (row MW1)
//   app --buttons | --texts    the windows of row M1b (WidgetApps.cs): 1,000 small Fluent.Buttons whose theme the T key
//                              switches, or 10,000 Japanese text leaves whose texts the C key changes, with the marker of `app`
//                              [--trace <file>]: the key and frame times of the window, in QPC ticks (WidgetTrace.cs)
//   node-size                  the size of a node and its parts, the managed heap of 10,000 text leaves, and every leaf's text
//                              changed at once (row M1b, NodeSizeCost.cs)
//   actions                    an action made by its name from the generated table, and the cost of dispatching it through
//                              chains of boxes 1 and 50 deep (row KM1a, ActionCost.cs)
//   keymap                     a key through the chain of 50 boxes with no row in the keymap, with 200 rows it does not match,
//                              and with a row it matches (row KM1b, KeymapCost.cs); a key through chains 1 and 50 deep with
//                              the keymap grown to 200, 400, and 800 rows shaped like the parts', and the page faults of the
//                              first keymap (row KM3; --no-faults does not read them)
//   keymap --first-pieces      in a new process, the pieces a keymap's row is made of, each the first time, and then the first
//                              keymap (row KM3)
//   readers                    a scroll frame of a virtualized list of 10,000 rows next to 0 and 20 standing readers of
//                              CanDispatch and KeyBindingFor: its time, its bytes, and the readers' runs (row KM3, ReaderCost.cs)
//   text [--dark]              the text scene of the rendering comparison, drawn once (row T4, TextQuality.cs)
//                              (--gray in grayscale; --frames N draws N frames and reports their costs, row T2;
//                              --aliased bilevel and --scale S at scale S instead of the window's, row T8)
//   text-capture out.png app [args]  launch an app, and save its client area from the screen as a PNG (row T4)
//   external --presentmon <exe> --app <exe> [--name n] [--runs N]   the comparison of frameworks, from outside the process
//   titlebar [--mica]          a window whose tree draws its title bar, for the owner's checks on real hardware (row TB1);
//                              --mica shows Mica behind it
//   app-startup <exe> [--app-args <args>] [--at x,y | --at-logical x,y] [--runs N] [--idle]   an app's launch to its marker color on the display, and its close (row V1d)
//   input-latency [--presentmon <exe>] --app <exe> [--app-args a] [--static] [--covered] [--presses N] [--runs N] [--key k]
//                              the space key (or T or C of the widget windows), injected, to the display of the marker it
//                              switches (rows R3 and M1b, InputLatency.cs); with --presentmon, its columns, and
//                              presents_seen (the app's presents PresentMon traced, all runs) and presents_per_second_min (the
//                              lowest run's presents over its trace) show whether the app animated: about one a refresh when
//                              animated; with --static, PresentMon can count fewer presents than the keys shown
//   fluent-status [--reverse]  1,000 buttons with nothing, an indeterminate Fluent ring, bar, or skeleton: the steady frame's time,
//                              bytes, and list builds (row B6's sixth PR, FluentStatusCost.cs)
//   info-bar-resize [--reverse]   no window: a page of 20 Fluent info bars resized a frame at a time, on one line, wrapped, and
//                              between the two: the frame's time, bytes, and layout passes (row B6, InfoBarResizeCost.cs)
//   tilegrid                   no window: a grid of 10,000 tiles, 4 a line or counted from their least length: scrolls inside
//                              the rows made and down, a resize that changes the count in a line, and a far ScrollToIndex, timed
//                              by stage, with their bytes; and the line cache of 1,000,000 tiles, with and without headers (row
//                              P02e2, TileGridCost.cs); --min-first runs the counted form first; --gridview runs the same grid
//                              as an extended GridView instead: the arrows along and across the lines, Shift+Down, PageDown, Down
//                              across the headers of a grid in groups, and the band's moves, timed by stage, with their bytes (row
//                              B4, GridViewCost.cs)
//   list-extent                no window: a list of 10,000 rows that are measured, have one length, or take the lengths the app gives
//                              (VirtualOptions.ExtentOf): scrolls inside the rows made and down, a far ScrollToIndex, the items
//                              again, and a length that changes, timed by stage, with their bytes (row SC8, ListExtentCost.cs)
using System.Globalization;
using XylemUI.E2E;

string scenario = args.Length > 0 ? args[0] : "frames";
SceneErrors.Watch();
MonitorChoice.Configure(args);
XylemUI.Platform.Windows.Win32FrameScheduler.LateStartEnabled = !args.Contains("--no-late-start");
XylemUI.Platform.Windows.Win32FrameScheduler.WaitsForGpu = !args.Contains("--no-gpu-wait");
XylemUI.Platform.Windows.Win32FrameScheduler.ReadsGpuEnd = !args.Contains("--no-gpu-end");
float Scale() => Array.IndexOf(args, "--scale") is int at and >= 0 ? float.Parse(args[at + 1], System.Globalization.CultureInfo.InvariantCulture) : 0;

string Scopes() => Array.IndexOf(args, "--scopes") is int at and >= 0 && at + 1 < args.Length ? args[at + 1] : string.Empty;

int Number(int index, int fallback) =>
    args.Length > index && int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;

// The number after an option's name, such as "--relations 50".
int Option(string name, int fallback) => Array.IndexOf(args, name) is int at and >= 0 ? Number(at + 1, fallback) : fallback;

// frames, or wm-size; with the tree, in the host's window on a thread of its own (StaThread).
int RunFrames(bool wmSize)
{
    bool tree = wmSize || args.Contains("--tree");
    int resizes = Option("--resizes", 0);
    int resizesLate = Option("--resizes-late", 0);
    if (wmSize && resizes == 0 && resizesLate == 0)
    {
        throw new ArgumentException("wm-size resizes the window: give --resizes N or --resizes-late N.");
    }

    // Each resize of wm-size alternates the window between two sizes; an odd count would leave the frames after it at the larger
    // size, whose layout and pixels differ from frames --tree (PR #943's review).
    if (wmSize && (resizes % 2 != 0 || resizesLate % 2 != 0))
    {
        throw new ArgumentException(
            $"wm-size alternates the window between two sizes: --resizes ({resizes}) and --resizes-late ({resizesLate}) must be even."
        );
    }

    int Run() =>
        Frames.Run(
            Number(1, 600),
            heavy: 0,
            warp: args.Contains("--warp"),
            gray: args.Contains("--gray"),
            shapes: args.Contains("--shapes"),
            crossFade: args.Contains("--cross-fade"),
            curves: args.Contains("--curves"),
            groups: args.Contains("--groups"),
            layers: Option("--layers", 50),
            scopes: Scopes(),
            nested: Option("--nested", 0),
            tree: tree,
            noText: args.Contains("--no-text"),
            hover: args.Contains("--hover"),
            scroll: args.Contains("--scroll"),
            zoom: args.Contains("--zoom"),
            bars: args.Contains("--bars"),
            avatars: Option("--avatars", 0),
            list: Array.IndexOf(args, "--list") is int listAt and >= 0 && listAt + 1 < args.Length ? args[listAt + 1] : string.Empty,
            resizes: resizes,
            resizesLate: resizesLate,
            images: args.Contains("--images"),
            wmSize: wmSize,
            mica: args.Contains("--mica"),
            view: External.Option(args, "--view") ?? string.Empty
        );

    return tree ? StaThread.Run(Run) : Run();
}

int RunApp()
{
    if (args.Contains("--buttons"))
    {
        return WidgetApps.Buttons(External.Option(args, "--trace"));
    }

    if (args.Contains("--texts"))
    {
        return WidgetApps.Texts(External.Option(args, "--trace"));
    }

    int Run() =>
        External.App(
            isStatic: args.Contains("--static"),
            period: Option("--period", 0),
            tree: args.Contains("--tree"),
            mica: args.Contains("--mica"),
            beside: args.Contains("--beside")
        );

    // The window beside it is the Windows host's, and so is the measured one then.
    return args.Contains("--beside") && !args.Contains("--tree")
            ? throw new ArgumentException("--beside opens a second window of the host: give --tree.")
        : args.Contains("--tree") ? StaThread.Run(Run)
        : Run();
}

return SceneErrors.Finish(
    scenario switch
    {
        "startup" => Startup.Launch(Number(1, 10), Scopes()),
        "startup-child" => Startup.Child(idle: args.Contains("--idle"), gray: args.Contains("--gray"), scopes: Scopes()),
        "startup-draw" => StartupDraw.Launch(Number(1, 10)),
        "startup-draw-child" => StartupDraw.Child(),
        "paint-gpu" => PaintGpu.Run(Number(1, 300)),
        "idle" => Startup.Idle(Number(1, 3), gray: args.Contains("--gray")),
        "startup-check" => Startup.Check(Number(1, 5)),
        "frames" when Option("--windows", 0) is int windows and > 0 => StaThread.Run(() =>
            SeveralWindows.Run(Number(1, 600), windows, warp: args.Contains("--warp"))
        ),
        "frames" => RunFrames(wmSize: false),
        "wm-size" => RunFrames(wmSize: true),
        "file-dialog-open" => StaThread.Run(() => FileDialogOpenCost.Run(Number(1, 10))),
        "device-recovery" => DeviceRecoveryCost.Run(args[1]),
        "image-upload" => ImageUpload.Run(Number(1, 20)),
        "image-decode" => ImageCost.Decode(args[1], Number(2, 20)),
        "image-tree" => ImageCost.Tree(Number(1, 600)),
        "image-scroll" => ImageCost.Scroll(Number(1, 600)),
        "image-windows" => ImageWindowsCost.Windows(Number(1, 600)),
        "image-renderers" => ImageWindowsCost.Renderers(Number(1, 600), args.Contains("--warp")),
        "image-across-windows" => ImageAcrossWindows.Run(args.Length > 1 ? args[1] : null),
        "external-surface-window" => ExternalSurfaceWindow.Run(args.Length > 1 ? args[1] : "."),
        "external-surface" => ExternalSurfaceCost.Run(args[1], Number(2, 1280), Number(3, 720), Number(4, 6), Number(5, 10)),
        "image-play" => ImagePlay.Run(args[1], Number(2, 10), args.Contains("--warp")),
        "input" => InputCost.Run(),
        "group-draw" => StateGroupDrawCost.Run(),
        "group-show" => GroupShowCost.Run(),
        "move-content" => MoveContent.Run(),
        "touchpad" => TouchpadCost.Run(),
        "lists" => ListCost.Run(testIds: args.Contains("--test-ids")),
        "todo" => TodoCost.Run(),
        "document-edit" => DocumentEditCost.Run(),
        "context" => ContextCost.Run(),
        "theme-follow" => ThemeFollowCost.Run(),
        "locale-wrap" => LocaleWrapCost.Run(),
        "a11y-hide-show" => HiddenNodeCost.Run(),
        "a11y" => A11yCost.Run(
            Number(1, 1_000),
            accessKit: args.Contains("--accesskit"),
            relations: Option("--relations", 0),
            scroll: args.Contains("--scroll"),
            targetsInRows: args.Contains("--targets-in-rows"),
            outsideTargets: Option("--outside-targets", 0),
            outline: args.Contains("--tree"),
            counts: args.Contains("--counts"),
            accessText: args.Contains("--access-text"),
            tableRows: args.Contains("--table-rows"),
            focusableBox: Option("--focusable-box", 0),
            drawn: Option("--drawn", 0),
            owned: Option("--owned", 0)
        ),
        "textruns" => TextRunCost.Run(
            lines: Option("--lines", 10_000),
            samples: Option("--samples", 101),
            treeOnly: args.Contains("--a11y-tree"),
            edits: !args.Contains("--no-edits"),
            characterOnly: args.Contains("--character-only"),
            nativePadding: Option("--native-padding", 0),
            mixed: args.Contains("--mixed")
        ),
        "menu" => MenuCost.Run(),
        "listbox" => ListBoxCost.Run(accessibility: args.Contains("--a11y")),
        "tree" => args.Length > 1 ? TreeCost.Run(args[1], Number(2, 1)) : TreeCost.Run(),
        "columnview" => ColumnViewCost.Run(),
        "cascader-fit" => CascaderFitCost.Run(),
        "flipview" => FlipViewCost.Run(),
        "virtual-auto-length" => VirtualAutoLengthCost.Run(),
        "chatlist" => ChatListCost.Run(),
        "layout-roots" => LayoutRootsCost.Run(Number(1, 10_000)),
        "item-sets" => ItemSetsCost.Run(),
        "swipe" => SwipeCost.Run(),
        "dialog" => args.Length > 2 && args[1] == "--count" ? DialogCost.Count(args[2], Number(3, 1_000)) : DialogCost.Run(),
        "prompt" => args.Length > 2 && args[1] == "--count" ? PromptCost.Count(args[2], Number(3, 1_000)) : PromptCost.Run(),
        "datepicker" => args.Length > 1 && args[1] == "--close-parts" ? DatePickerCost.CloseParts(Number(2, 1_000))
        : args.Length > 2 && args[1] == "--opens" ? DatePickerCost.Profile(Number(2, 2_000))
        : DatePickerCost.Run(),
        "calendar" => CalendarCost.Run(a11yTree: args.Contains("--a11y-tree")),
        "schedule-timeline" => ScheduleCost.RunTimeline(args.Contains("--a11y-tree")),
        "schedule-timeline-drag" => ScheduleCost.RunTimelineDrag(),
        "schedule" => ScheduleCost.Run(Option("--appointments", 500), a11yTree: args.Contains("--a11y-tree"), month: args.Contains("--month")),
        "datetimefield" => DateTimeFieldCost.Run(),
        "rollingpicker" => RollingPickerCost.Run(a11yTree: args.Contains("--a11y-tree")),
        "button-make" => ButtonMakeCost.Run(),
        "text-edit" => TextEditCost.Run(),
        "text-buffer" => TextBufferCost.Run(
            int.Parse(args[1], CultureInfo.InvariantCulture),
            rope: args.Length < 3 || args[2] == "rope",
            args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : XylemUI.Text.TextBuffer.DefaultChunk
        ),
        "code-field" => CodeFieldCost.Run(
            args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 100_000,
            a11y: args.Contains("--a11y"),
            longLines: args.Contains("--long"),
            mixed: args.Contains("--mixed")
        ),
        "form" => FormCost.Run(accessKit: args.Contains("--accesskit"), treeOnly: args.Contains("--a11y-tree")),
        "actions" => ActionCost.Run(),
        "keymap" => args.Contains("--first-pieces") ? KeymapCost.FirstPieces() : KeymapCost.Run(countFaults: !args.Contains("--no-faults")),
        "readers" => ReaderCost.Run(),
        "menubar" => MenuBarCost.Run(),
        "dragdrop" => DragDropCost.Run(),
        "tooltip" => TooltipCost.Run(args.Length > 1 && args[1] == "fluent"),
        "hovercard" => HoverCardCost.Run(),
        "popup-kinds" => PopupKindCost.Run(),
        "popup-place" => PopupPlaceCost.Run(),
        "popup-over-view" => PopupOverViewCost.Run(Number(1, 640), Number(2, 400), Number(3, 40), args.Length > 4 ? args[4] : "menu"),
        "view-place" => ViewPlaceCost.Run(),
        "popup-fade" => PopupOverViewCost.Fade(Number(1, 600)),
        "fluent-teaching-tip" => FluentTeachingTipCost.Run(),
        "toast" => ToastCost.Run(),
        "teaching-tip" => TeachingTipCost.Run(),
        "progress-ring" => ProgressRingCost.Run(ringFirst: args.Contains("--ring-first")),
        "candidates" => CandidateCost.Run(),
        "font-picker" => FontPickerCost.Run(pages: args.Contains("--pages")),
        "font-closing" => FontClosingCost.Run(),
        "mention-token" => MentionTokenCost.Run(),
        "button-press" => ButtonPressCost.Run(),
        "segmented-arrow" => SegmentedArrowCost.Run(),
        "icons" => IconCost.Run(),
        "select" => SelectCost.Run(),
        "tabs" => args.Length > 2 && args[1] == "--count" ? TabsCost.Count(Number(2, 21))
        : args.Length > 2 && args[1] == "--closes" ? TabsCost.Closes(Number(2, 1))
        : TabsCost.Run(),
        "palette" => PaletteCost.Run(),
        "tab-overview" => TabOverviewCost.Run(),
        "paths" => PathCost.Run(
            args.Length > 1 ? args[1] : "links",
            Number(2, 600),
            args.Contains("--warp"),
            Option("--adapter", -1),
            args.Contains("--idle"),
            Option("--wait", -1),
            args.Contains("--small-first"),
            PathCost.Other(args)
        ),
        "combine" => CombineCost.Run(args.Length > 1 ? args[1] : "circles", Number(2, 200)),
        "tile-clip" => TileClipCost.Run(args.Contains("--first-unclipped")),
        "box-frame" => BoxFrameCost.Run(),
        "pinch-cost" => PinchCost.Run(args.Length > 1 ? args[1] : "drift", Number(2, 1_200)),
        "texts-marker" => TextsMarkerCost.Run(
            language: !args.Contains("nolanguage"),
            External.Option(args, "--a11y") ?? "none",
            External.Option(args, "--texts") ?? "none"
        ),
        "buttons-theme" => TextsMarkerCost.RunButtons(Number(1, 100)),
        "page-stack" => PageStackCost.Run(),
        "slider" => SliderCost.Run(),
        "number-box" => NumberBoxCost.Run(),
        "masked-otp" => MaskedOtpCost.Run(),
        "scrollbar" => ScrollBarCost.Run(),
        "table-scroll" => TableScrollCost.Run(),
        "timeline" => TimelineCost.Run(),
        "table" => TableCost.Run(),
        "datagrid-sort" => DataGridSortCost.Run(),
        "datagrid-filter" => DataGridFilterCost.Run(),
        "table-fluent" => TableCost.RunFluent(),
        "datagrid-edit" => TableCost.RunGrid(),
        "datagrid-copy" => GridCopyCost.Run(),
        "propertygrid" => PropertyGridCost.Run(),
        "tree-table" => TreeTableCost.Run(Option("--roots", 100), Option("--children", 1_000)),
        "modal-a11y" => ModalA11yCost.Run(accessKit: args.Contains("--accesskit")),
        "table-a11y" => TableA11yCost.Run(args.Length > 2 && args[1] == "--pad" ? Number(2, 32) : 0),
        "annotated-bar" => AnnotatedBarCost.Run(args.Length > 1 && args[1] == "fluent"),
        "selection" => SelectionCost.Run(),
        "card-hover" => CardHoverCost.Run(),
        "fluent-dialog" => FluentDialogCost.Run(),
        "commandbar-flyout" => CommandBarFlyoutCost.Run(),
        "emoji-picker" => EmojiPickerCost.Run(Number(1, 400), Number(2, 500)),
        "emoji-picker-once" => EmojiPickerCost.Once(Number(1, 400), Number(2, 500)),
        "viewbox" => ViewboxCost.Run(),
        "height-factor" => HeightFactorCost.Run(args.Length > 1 ? args[1] : "factor"),
        "expander" => ExpanderCost.Run(),
        "fluent-rows" => FluentRowCost.Run(),
        "fluent-tabs" => FluentTabsCost.Run(args.Length > 1 && args[1] is "plain" or "bold" ? args[1] : string.Empty),
        "splitview" => SplitViewCost.Run(),
        "dock" => DockCost.Run(),
        "fluent-step" => FluentStepCost.Run(args.Length > 1 && args[1] == "primitive"),
        "fluent-inputs" => FluentInputsCost.Run(args.Length > 1 && args[1] == "primitive"),
        "navigation" => args.Length > 2 && args[1] == "--count"
            ? NavigationCost.Count(Number(2, 21))
            : NavigationCost.Run(args.Length > 1 && args[1] == "nosize-first"),
        "navigation-fluent" => FluentNavigationCost.Run(),
        "overflow" => OverflowCost.Run(),
        "breadcrumb" => BreadcrumbCost.Run(),
        "pager" => PagerCost.Run(),
        "animations" => AnimationCost.Run(),
        "scroll-frames" => ScrollFrameCost.Run(args.Contains("--zoom") ? ScrollFrameZoom.Set : null),
        "text-scroll" => TextScrollCost.Run(),
        "frame-times" => FrameTimesCost.Run(),
        "transitions" => TransitionCost.Run(),
        "show-motion" => ShowMotionCost.Run(),
        "frames-heavy" => Frames.Run(Number(2, 120), heavy: Number(1, 20_000), warp: false),
        "gpu-fence" => GpuFenceCost.Run(Number(1, 50), Number(2, 64)),
        "event-latency" => EventLatency.Run(Number(1, 100), External.Option(args, "--presentmon")),
        "resize-text" => CoreCosts.ResizeText(Number(1, 51)),
        "sort-bytes" => SortCost.Run(),
        "resize-long-text" => CoreCosts.ResizeLongText(Number(1, 10_000), Number(2, 51)),
        "text-style" => TextStyleCost.Run(Number(1, 21)),
        "font-picks" => FontPicksCost.Run(Number(1, 500), Number(2, 51), args.Contains("--ask")),
        "text-align" => TextAlignCost.Run(args.Length > 1 ? args[1] : null),
        "text-align-body" => TextAlignCost.Body(args.Length > 1 ? args[1] : null, args.Length > 2 ? args[2] : null),
        "text-trim" => TextTrimCost.Run(args.Length > 1 ? args[1] : null),
        "bidi-text" => BidiTextCost.Run(args.Length > 1 ? args[1] : null),
        "text-shadow-move" => TextShadowMoveCost.Run(),
        "text-spacing" => TextSpacingCost.Run(args.Length > 1 ? args[1] : null, args.Length > 2 ? args[2] : null, args.Length > 3 ? args[3] : null),
        "text-shadow" => TextShadowCost.Run(args.Contains("--plain")),
        "text-style-buttons" => TextStyleCost.Buttons(Number(1, 1_000), Number(2, 21)),
        "layout" => LayoutCost.Run(Number(1, 15)),
        "input-loop" => InputLoop.Run(args.Length > 1 ? args[1] : "wheel", Number(2, 10_000)),
        "layout-loop" => LayoutCost.Loop(args.Length > 1 ? args[1] : "s6b", args.Length > 2 ? args[2] : "change", Number(3, 10_000)),
        "glyph-refused" => CoreCosts.GlyphRefused(Number(1, 2_000)),
        "glyph-resolve" => GlyphResolve.Run(Number(1, 5)),
        "atlas-forget" => GlyphResolve.ForgetCost(),
        "dpi-awareness" => DpiAwareness.Run(),
        "fill-rect" => GlyphResolve.FillRectCost(
            args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal) ? float.Parse(args[1], CultureInfo.InvariantCulture) : 1,
            grouped: args.Contains("--grouped"),
            bordered: args.Contains("--bordered")
        ),
        "hit-region" => HitCost.Run(),
        "nchittest" => StaThread.Run(() => NcHitTestCost.Run(Option("--calls", 10_000), args.Contains("--warp"), args.Contains("--fluent"))),
        "push-move" => HitCost.RunMoves(),
        "segment" => SegmentCost.Run(),
        "record-text" => RecordTextScene.Run(),
        "number-format" => NumberFormatCost.Run(Option("--calls", 200_000)),
        "date-format" => DateFormatCost.Run(Option("--calls", 200_000)),
        "recurrence" => RecurrenceCost.Run(Option("--calls", 20)),
        "messages-switch" => MessagesCost.Switch(
            sameText: args.Contains("--same-text"),
            reader: Array.IndexOf(args, "--reader") is int readerAt and >= 0 && readerAt + 1 < args.Length ? args[readerAt + 1] : "switch"
        ),
        "messages-plural" => MessagesCost.Plural(),
        "messages-offset" => MessagesOffsetCost.Run(Option("--calls", 2_000_000)),
        "messages-format" => MessagesFormatCost.Run(Option("--calls", 2_000_000), args.Contains("--direct-first")),
        "message-reads" => MessagesCost.Reads(args.Length > 1 ? args[1] : "switch", Number(2, 1_000)),
        "rich-text" => RichTextCost.Run(args.Length > 1 && args[1] != "--shadows" ? args[1] : null, args.Contains("--shadows")),
        "inline-objects" => InlineCost.Run(args.Length > 1 ? args[1] : null),
        "shapes" => ShapeGallery.Run(),
        "titlebar" => StaThread.Run(() => TitleBarManual.Run(args.Contains("--mica"))),
        "resize-capture" => ResizeCapture.Run(args),
        "curves" => CurveGallery.Run(),
        "draw-text" => GlyphResolve.DrawTextCost(cold: args.Contains("--cold")),
        "glyph-resolve-child" => GlyphResolve.Child(
            Number(1, 431),
            Number(2, 1),
            emoji: args.Contains("--emoji"),
            from: Array.IndexOf(args, "--from") is int at and >= 0 ? Number(at + 1, 0) : 0
        ),
        "font-fallback" => CoreCosts.FontFallbackCost(Number(1, 2_000)),
        "dependency-order" => CoreCosts.DependencyOrder(Number(1, 10_000)),
        "scope-cost" => ScopeCost.Run(),
        "node-size" => NodeSizeCost.Run(),
        "text" => TextQuality.Run(
            dark: args.Contains("--dark"),
            gray: args.Contains("--gray"),
            frames: Array.IndexOf(args, "--frames") is int at and >= 0 ? Number(at + 1, 0) : 0,
            aliased: args.Contains("--aliased"),
            scale: Scale()
        ),
        "text-capture" => TextCapture.Run(args[1], args[2], string.Join(' ', args.Skip(3))),
        "app" => RunApp(),
        "atlas-windows" => AtlasCost.Run(Number(1, 2), Number(2, 200)),
        "atlas-rest" => AtlasCost.Rest(Number(1, 30)),
        "external" => External.Run(args),
        "app-startup" => AppStartup.Run(args),
        "input-latency" => InputLatency.Run(args),
        "fluent-status" => FluentStatusCost.Run(reverse: args.Contains("--reverse")),
        "info-bar-resize" => InfoBarResizeCost.Run(reverse: args.Contains("--reverse")),
        "list-extent" => ListExtentCost.Run(),
        "tilegrid" => args.Contains("--gridview") ? GridViewCost.Run() : TileGridCost.Run(minFirst: args.Contains("--min-first")),
        _ => Unknown(scenario),
    }
);

static int Unknown(string scenario)
{
    Console.Error.WriteLine($"Unknown scenario '{scenario}'. See the comment at the top of Program.cs.");
    return 2;
}
