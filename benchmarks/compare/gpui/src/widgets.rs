// The widget windows of XylemUI's row M1b (Issue #1769; the same as benchmarks/XylemUI.E2E/WidgetApps.cs) in GPUI, for the
// measurements from outside the process (`external`, `input-latency`). Each window's content is 1,860 x 980 logical pixels and
// starts with the marker of M1a's scene: a box of 40 x 40 at the top left in #3366CC, which the space key switches to #CC6633
// and back. The scene's own key (T or C) switches the marker too, in the same listener as its change, so that `input-latency
// --key` times the key to the first present of the frame that shows the change.
//
//   --buttons  1,000 buttons of 64 x 24 over their numbers 000 to 999 in Segoe UI at 12 px, in rows of 28 with a gap of 2 under
//              the marker. GPUI has no button: each is a div with an id, a border of 1 and a radius of 4, a fill that changes on
//              hover and while pressed, and a click listener, as Zed's own `ui` crate builds its buttons from GPUI's elements
//              (XylemUI's plan for M1b, decision 2). Its colors are Fluent v9's (webLightTheme and webDarkTheme:
//              colorNeutralBackground1 and its Hover and Pressed, colorNeutralStroke1, colorNeutralForeground1), the tokens of
//              XylemUI's Fluent.Button; it shows no focus ring, since it takes no focus. GPUI has no theme either: the T key
//              switches the view's palette between the light and the dark one and draws again.
//   --texts    10,000 text divs in 100 rows of 100 under the marker, each with a text of its own ("日本語の文字" and its
//              number in kanji digits, 〇 to 九, so that every framework breaks after every character: see WidgetApps.cs) in Yu Gothic UI at 14 px, each 1 % of its row wide (18.6 px) as in XylemUI, wrapped. The C key changes
//              every text at once to another of the same length and back.
//
// The keys are read in the capture phase of the root, which holds the focus, as XylemUI reads them.
use gpui::{
    div, prelude::*, px, relative, rgb, AnyElement, Context, FocusHandle, KeyDownEvent, Rgba, SharedString, Window,
};

const BUTTON_COUNT: usize = 1_000;
const BUTTONS_PER_ROW: usize = 28;
const TEXT_ROWS: usize = 100;
const TEXT_COLUMNS: usize = 100;

pub struct Widgets {
    buttons: bool,
    marked: bool,
    dark: bool,
    other: bool,
    focus: FocusHandle,
    labels: Vec<SharedString>,
    first: Vec<SharedString>,
    second: Vec<SharedString>,
}

// The number in five kanji digits, 〇〇〇〇〇 to 九九九九九 (as WidgetApps.cs).
fn kanji_digits(mut number: usize) -> String {
    const DIGITS: [char; 10] = ['〇', '一', '二', '三', '四', '五', '六', '七', '八', '九'];
    let mut text = ['〇'; 5];
    for slot in text.iter_mut().rev() {
        *slot = DIGITS[number % 10];
        number /= 10;
    }

    text.iter().collect()
}

#[derive(Clone, Copy)]
struct Palette {
    window: Rgba,
    fill: Rgba,
    hover: Rgba,
    pressed: Rgba,
    stroke: Rgba,
    text: Rgba,
}

fn palette(dark: bool) -> Palette {
    if dark {
        Palette {
            window: rgb(0x292929),
            fill: rgb(0x292929),
            hover: rgb(0x3D3D3D),
            pressed: rgb(0x1F1F1F),
            stroke: rgb(0x666666),
            text: rgb(0xFFFFFF),
        }
    } else {
        Palette {
            window: rgb(0xFFFFFF),
            fill: rgb(0xFFFFFF),
            hover: rgb(0xF5F5F5),
            pressed: rgb(0xE0E0E0),
            stroke: rgb(0xD1D1D1),
            text: rgb(0x242424),
        }
    }
}

impl Widgets {
    pub fn new(buttons: bool, focus: FocusHandle) -> Self {
        let count = TEXT_ROWS * TEXT_COLUMNS;
        Widgets {
            buttons,
            marked: false,
            dark: false,
            other: false,
            focus,
            labels: (0..BUTTON_COUNT).map(|i| SharedString::from(format!("{i:03}"))).collect(),
            first: (0..count).map(|i| SharedString::from(format!("日本語の文字{}", kanji_digits(i)))).collect(),
            second: (0..count).map(|i| SharedString::from(format!("日本語の言葉{}", kanji_digits(i)))).collect(),
        }
    }

    fn button_rows(&self, p: Palette) -> Vec<AnyElement> {
        (0..BUTTON_COUNT)
            .step_by(BUTTONS_PER_ROW)
            .map(|start| {
                let end = (start + BUTTONS_PER_ROW).min(BUTTON_COUNT);
                div()
                    .flex()
                    .flex_row()
                    .gap(px(2.))
                    .children((start..end).map(|index| {
                        div()
                            .id(index)
                            .w(px(64.))
                            .h(px(24.))
                            .flex_shrink_0()
                            .flex()
                            .items_center()
                            .justify_center()
                            .rounded(px(4.))
                            .border_1()
                            .border_color(p.stroke)
                            .bg(p.fill)
                            .text_color(p.text)
                            .hover(move |s| s.bg(p.hover))
                            .active(move |s| s.bg(p.pressed))
                            .on_click(|_, _, _| {})
                            .child(self.labels[index].clone())
                    }))
                    .into_any_element()
            })
            .collect()
    }

    fn text_rows(&self) -> Vec<AnyElement> {
        let texts = if self.other { &self.second } else { &self.first };
        (0..TEXT_ROWS)
            .map(|r| {
                div()
                    .flex()
                    .flex_row()
                    .w_full()
                    .children((0..TEXT_COLUMNS).map(|c| div().w(relative(0.01)).child(texts[(r * TEXT_COLUMNS) + c].clone())))
                    .into_any_element()
            })
            .collect()
    }
}

impl Render for Widgets {
    fn render(&mut self, _window: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let p = palette(self.dark);
        let marker = if self.marked { rgb(0xCC6633) } else { rgb(0x3366CC) };
        let rows = if self.buttons { self.button_rows(p) } else { self.text_rows() };
        let root = div()
            .size_full()
            .flex()
            .flex_col()
            .overflow_hidden()
            .bg(p.window)
            .track_focus(&self.focus)
            .capture_key_down(cx.listener(|this, event: &KeyDownEvent, _, cx| {
                // A key held down repeats nothing.
                if event.is_held {
                    return;
                }

                match event.keystroke.key.as_str() {
                    "space" => this.marked = !this.marked,
                    "t" if this.buttons => {
                        this.dark = !this.dark;
                        this.marked = !this.marked;
                    }
                    "c" if !this.buttons => {
                        this.other = !this.other;
                        this.marked = !this.marked;
                    }
                    _ => return,
                }

                cx.stop_propagation();
                cx.notify();
            }))
            .child(div().w(px(40.)).h(px(40.)).flex_shrink_0().bg(marker));
        if self.buttons {
            root.gap(px(2.)).font_family("Segoe UI").text_size(px(12.)).children(rows)
        } else {
            root.font_family("Yu Gothic UI").text_size(px(14.)).text_color(rgb(0x242424)).children(rows)
        }
    }
}
