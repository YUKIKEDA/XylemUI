## 13. デザインシステムと Gallery

### 13.1 XylemUI.Primitives（見た目のない部品）

Web の Radix UI / shadcn/ui と同じ考え方で、**振る舞いだけを持ち見た目を持たない部品**を `XylemUI.Primitives` に置く。各部品が提供するのは、状態（開閉・選択・押下・値）、キーボード操作、フォーカスの扱い（§7.2）、a11y の役割と状態（§4.4.1）、ポップアップの開閉（§7.3）である。見た目はテーマ（§13.2）またはアプリが被せる。Core には部品を一切置かない（§2.9.1）。

**出す部品の範囲（D14 の Grill でオーナーが決定、Issue #169）:** 出す部品は、デスクトップのアプリでよく使う部品を網羅する。比べた 3 つ（Flutter 3.47.8、Avalonia 12.1.4、GPUI と zed v1.25.3 の `ui`）と WinUI 3 Gallery にあるかどうかで絞らない。部品は機能ごとに 1 つに数え、同じ機能の別名と見た目の違い（Flutter の `ElevatedButton`・`FilledButton`・`OutlinedButton`・`TextButton`、Material と Cupertino の対）は 1 つにする。

- **一覧の元:** Flutter・Avalonia・zed の `ui` の本体（下の表の宣言は、それぞれのタグで読んだ）、WinUI 3 Gallery のページ（`microsoft/WinUI-Gallery` の `WinUIGallery/SampleSupport/Data/ControlInfoData.json`、コミット `6de91fecca`、19 の組で 126 ページ）、デスクトップのツールキット（Qt Widgets と Qt Quick Controls、WPF、Windows Forms、GTK 4、libadwaita）と Web の部品のライブラリ（MUI と MUI X、Ant Design、Radix Primitives、shadcn/ui、Fluent 2 の React、WAI-ARIA APG のパターン）の公式の一覧のページ。Apple の HIG の一覧は読めなかったので、元にしていない
- **Primitives とテーマ:** 振る舞い（キーの操作、フォーカス、a11y の役と状態）を持つ部品は、`XylemUI.Primitives`（見た目なし）とテーマ（§13.2）の両方に置く。見た目だけの部品（Card、区切り線、InfoBadge、Chip の飾り、人のアイコン、重ねたアバター、在席の印、Skeleton、空の状態、結果の画面、数値の強調、時系列、キーと値の一覧、キーの表記）は、テーマだけに置く。重ねたアバターの「+N」で一覧を開く形は、行 B7 の Flyout を使う Primitive にする。Chip の飾りは行 B11 の見た目だけのチップで、振る舞いを持つチップは、その振る舞いを持つ行に置く（Grill の 13 巡目、Issue #931。持ち主の行の表は、下の「そのほかの組」）。Switch は、Primitive としては ToggleButton と同じ振る舞いである（Avalonia の `ToggleSwitch` も `ToggleButton` の派生、`src/Avalonia.Controls/ToggleSwitch.cs` 19 行目）。a11y の役は Primitives が持つ決まりなので、Primitives にも入口 `Switch` を置き、中身は ToggleButton で、役だけを Switch にする（B1・B2 の Grill の 1 巡目でオーナーが決定、Issue #860。下の「ボタンの組」）。テーマの Switch は、この入口に被せる見た目である
- **時期:** 下の 12 の組の部品は、G1（§13.3）の前に入れる。組ごとにロードマップの 1 行（B1〜B12）とし、行ごとに Grill、設計の PR、実装の PR の順で進める。部品ごとの API とキーの表は、その行の Grill で決めて、この節に足す
- **別の行にするもの:** 編集できる表（並べ替え、絞り込み、セルの編集、行のグループ、列の固定。行 DG1）、予定表（行 SC1）、文書とコードの表示（行 DV1）、チャットの UI（行 CT1）は、部品 1 つでなく機能のまとまりなので、それぞれの行で Grill から始める。時期は G1 の後。ドッキング（パネルをドラッグして分け、タブにまとめる）は、比べた相手の本体にも WinUI 3 Gallery にも無いが、エディタ型のデスクトップのアプリに要るので、行 DK1 として G1 の後に Grill から始める。土台は、行 B3 の SplitView と Tabs、§7 のドラッグ＆ドロップである
- **入れないもの:** タッチとモバイルが前提の形、Web のページに特有の形、用途の狭いもの、OS が持つ機能を包むもの、レイアウトの道具は入れない。一覧と理由は `docs/design-decisions.md`「デザインシステム / Gallery」
- **WebView:** Primitives の部品でなく、別のパッケージ `XylemUI.WebView` の部品にする（§5.0.6 の決定 9、行 WV1。2026-12-23 にオーナーが決定、[Issue #172 のパッケージの記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7996765487)）。HWND を持つほかのネイティブ部品を置く汎用の口は、今は公開しない（§5.0.6 の決定 6、2026-12-23 にオーナーが決定、[Issue #172 の記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7993550979)）

| 組（行） | 部品（**太字**は実装済み） |
| --- | --- |
| ボタン（B1） | Button、ToggleButton、RepeatButton、SplitButton、ToggleSplitButton、DropDownButton、HyperlinkButton、まとめたトグル（SegmentedButton）、ボタンの束（ButtonGroup）、副題付きのボタン、長押しで働くボタン（HoldButton） |
| 選ぶ（B2） | Checkbox、RadioGroup、Slider、範囲のスライダー、**Select**、Switch（Primitives の入口は行 B1 と B2a に共通の変更）、評価（RatingControl）、色の選択（ColorPicker）、見本から選ぶ（SwatchPicker）、つまみ（Dial）、ツリーから選ぶ Select、多段の Select（Cascader）、2 つの一覧の間で移す（Transfer）、フォントの選択 |
| 入れ物（B3） | Tabs、Expander、Accordion（Expander の束）、SplitView と区切りのドラッグ、見出し付きの箱（GroupBox）、重ねて 1 つだけ見せる入れ物と切り替え（Stack と Switcher）、Stepper、Viewbox |
| 一覧とデータ（B4） | ListBox（仮想化対応）、格子の一覧（GridView）、ツリー、表（列と見出し、読むだけ）、列のあるツリー、並べ替えのできる一覧、めくる一覧（FlipView）、チェックや切り替えの付いた行の一覧、列で階層を見せる一覧、プロパティの一覧（PropertyGrid）、設定の行 |
| ナビゲーション（B5） | NavigationView、BreadcrumbBar、Pivot と SelectorBar（TabStrip）、PipsPager、PagerControl、ステータスバー、タイトルバー（HeaderBar。行 TB1 の `TitleBar` を指す。下の「タイトルバー（行 TB1）」）、タブの一覧（TabOverview） |
| 状態と知らせ（B6） | **Tooltip**、ProgressBar、ProgressRing、計器（Meter）、InfoBar、通知（Toast）、TeachingTip、進み具合のダイアログ（行 B7 の Dialog の上に作る。行 B7 の Grill の 1 巡目の 16 で行 B7 から移した、Issue #1065）。テーマだけ: InfoBadge、Skeleton、空の状態、結果の画面、数値の強調、時系列、キーと値の一覧 |
| ダイアログとフライアウト（B7） | **Dialog**、メッセージと確認のダイアログ、近くに出る小さな確認、値を 1 つ聞くダイアログ、ダイアログのボタンの並び、About のダイアログ、Flyout（Popover）、端から出るパネル（Drawer）、ホバーで出るカード |
| メニューとツールバー（B8） | **Menu**、**MenuBar**、**ContextMenu**、メニューの項目の種類（チェック・ラジオ・区切り・見出し。下の「メニューとツールバーの組」）、CommandBar（ツールバー）、CommandBarFlyout、収まらない項目をメニューへ逃がす（Overflow）、コマンドパレット、ショートカットの入力と表示、絵文字の選択。コマンドパレットとショートカットの入力は、行 K2 の仕組みの上に作る |
| 文字の入力（B9） | **TextField**、パスワードの欄、数値の欄（NumberBox）、型のある欄（MaskedTextBox）、AutoComplete、検索の欄、トークンの欄、1 文字ずつの欄（OTP）、`@` で候補を出す欄（AutoComplete・検索の欄・`@` の欄は、行 PP1 の見た目の無い「候補の一覧」の上に作る。行 PP1 の Grill の 1 巡目の 12）、内容で伸びる複数行の欄、欄の前後の付属物（欄の箱の中の `Leading`・`Trailing`。行 B9 の問い 2）、その場で編集できるラベル、フォームの枠（ラベル・補助の文・検証の知らせ）、情報ボタン付きのラベル、リッチテキストの欄と表示 |
| スクロール（B10） | ScrollBar、目盛り付きの ScrollBar |
| そのほか（B11） | テーマだけ: 人のアイコン（Avatar）、重ねたアバター、人の表示（Persona と在席の印）、区切り線、Card、Chip（見た目だけ。振る舞いを持つチップの持ち主は下の「そのほかの組」）、キーの表記。Primitives: 重ねたアバターの「+N」の一覧（行 B7 の Flyout の上） |
| 日付と時刻（B12） | Calendar、CalendarDatePicker、DatePicker、TimePicker、日付の範囲の選択、日付と時刻を 1 つで選ぶ欄とその範囲。月と曜日の名前と週の始まりが要るので、ローカライズの書式（§4.11、行 LC2）の後に入れる |

読んだ宣言と一覧（部品の名前がそこにあることを確かめた。振る舞いは、それぞれの行の Grill で読む）:

- Flutter（`packages/flutter/lib/src/`）: `LinearProgressIndicator`・`CircularProgressIndicator`（`material/progress_indicator.dart` 414・863 行目）、`Expansible`（`widgets/expansible.dart` 239 行目）、`TreeSliver`（`widgets/sliver_tree.dart` 398 行目）、`DataTable`（`material/data_table.dart` 446 行目）、`CalendarDatePicker`（`material/calendar_date_picker.dart` 93 行目）、`Switch`（`material/switch.dart` 94 行目）、`SnackBar`（`material/snack_bar.dart` 271 行目）、`RawAutocomplete`（`widgets/autocomplete.dart` 172 行目）、`RangeSlider`（`material/range_slider.dart` 121 行目）、`Badge`（`material/badge.dart` 40 行目）、`Stepper`（`material/stepper.dart` 204 行目）。`TreeView`・`TableView`・`SplitView` は本体に無い
- Avalonia（`src/Avalonia.Controls/`）: `ProgressBar`（`ProgressBar.cs` 18 行目）、`Expander`（`Expander.cs` 44 行目）、`SplitView`（`SplitView/SplitView.cs` 23 行目）、`GridSplitter`（`GridSplitter.cs` 23 行目）、`TreeView`（`TreeView.cs` 26 行目）、`TableView`（`TableView.cs` 17 行目）、`Calendar`（`Calendar/Calendar.cs` 229 行目）、`DatePicker`（`DateTimePickers/DatePicker.cs` 28 行目）、`NumericUpDown`（`NumericUpDown/NumericUpDown.cs` 24 行目）、`AutoCompleteBox`（`AutoCompleteBox/AutoCompleteBox.cs` 76 行目）、`WindowNotificationManager`（`Notifications/WindowNotificationManager.cs` 17 行目）。`src/` の `Avalonia.Controls.*` は `Avalonia.Controls.ColorPicker` だけで、DataGrid のプロジェクトは無い
- zed（`crates/ui/src/components/`）: `ProgressBar`（`progress/progress_bar.rs` 11 行目）、`CircularProgress`（`progress/circular_progress.rs` 9 行目）、`Disclosure`（`disclosure.rs` 9 行目）、`Table`（`data_table.rs` 356 行目）、`TreeViewItem`（`tree_view_item.rs` 8 行目）、`Switch`（`toggle.rs` 338 行目）、`Banner`（`banner.rs` 22 行目）、`TabBar`（`tab_bar.rs` 8 行目）。分けて並べるペインと通知は `ui` でなくアプリの側にある（`crates/workspace/src/pane_group.rs` 30 行目の `PaneGroup`、`crates/workspace/src/toast_layer.rs` 98 行目の `ToastLayer`）。数値の欄は `crates/settings_ui/src/components/number_field.rs` 258 行目
- 公式の一覧のページで名前を確かめたもの:
  - Qt（`doc.qt.io/qt-6/widget-classes.html`、`qtwidgets-module.html`、`qtquick-controls-qmlmodule.html`）: `QStatusBar`、`QColumnView`、`QToolBox`、`QStackedWidget`、`QDial`、`QDateTimeEdit`、`QFontComboBox`、`QTableView`、`QKeySequenceEdit`、`QMessageBox`、`QInputDialog`、`QProgressDialog`、`QDialogButtonBox`、`QFontDialog`、Qt Quick の `DelayButton`・`Dial`・`CheckDelegate`・`SwitchDelegate`・`StackView`・`Drawer`・`DialogButtonBox`
  - WPF（`learn.microsoft.com` の「Controls by Category」）: `StatusBar`、`DataGrid`、`Frame`、`GridSplitter`、`DocumentViewer`
  - Windows Forms（「Controls by Function」と `PropertyGrid` のクラスのページ）: `StatusStrip`、`DataGridView`、`CheckedListBox`、`DateTimePicker`、`FontDialog`、`PropertyGrid`
  - GTK 4（`docs.gtk.org/gtk4/visual_index.html`）: `GtkStatusbar`、`GtkLevelBar`、`GtkEditableLabel`、`GtkHeaderBar`、`GtkStack`、`GtkStackSwitcher`、`GtkEmojiChooser`、`GtkAboutDialog`、`GtkFontDialogButton`、`GtkShortcutsWindow`
  - libadwaita（widget gallery）: `AdwViewSwitcher`、`AdwStatusPage`、`AdwTabOverview`、`AdwActionRow`、`AdwSwitchRow`、`AdwComboRow`、`AdwExpanderRow`、`AdwAlertDialog`、`AdwAboutDialog`、`AdwShortcutLabel`、`AdwHeaderBar`
  - MUI（「All components」）: Accordion、Button Group、Drawer、Skeleton、Transfer List、Textarea Autosize、Timeline。MUI X（「Introduction」）: Data Grid、Charts、Date and Time Pickers、Tree View、Scheduler、Chat
  - Ant Design（「Components Overview」）: Collapse、Popconfirm、Drawer、Skeleton、Empty、Result、Statistic、Timeline、Descriptions、TreeSelect、Cascader、Transfer、Mentions、Form
  - Radix Primitives（components の一覧）: Accordion、Alert Dialog、Hover Card、One-Time Password Field、Form。shadcn/ui（components の一覧）: Accordion、Alert Dialog、Hover Card、Drawer、Sheet、Skeleton、Empty、Input OTP、Input Group、Field、Button Group、Command、Kbd、Data Table、Chart
  - Fluent 2 の React（`fluent2.microsoft.design/components/web/react/` と Storybook の索引）: Accordion、Drawer、Skeleton、Tag picker、Field、Info label、Avatar group、Persona、CompoundButton、Overflow、PresenceBadge、SwatchPicker、DataGrid
  - WAI-ARIA APG（patterns の一覧）: Accordion、Alert and Message Dialogs、Meter、Grid、Treegrid

**最初の 13 個（V1 から P02d まで）:** この節の下の API は、最初に v1 の対象とした部品のものである: Button / ToggleButton / Checkbox / RadioGroup / Slider / TextField / Select（ComboBox）/ Menu / Tooltip / Dialog / Tabs / ListBox（仮想化対応）/ NavigationView。

各部品は、既定の役と状態を a11y の表に書く（ボタン Button、文字の欄 Edit、メニューの項目 MenuItem、Select ComboBox など。一覧と、状態とパターンの決め方は §4.4.1「P02g で入れる形」）。アプリは `.Accessible(...)` でその上に重ねる（P02g の Grill、Issue #620）。

**Menu と Dialog（行 P02d、P02d の Grill、Issue #547）:** ポップアップ（§7.3 の `Popup`）の上に作る。Tooltip・Select とメニューのアクセスキーは行 P02d2 で入れる（下の「Tooltip・Select・メニューのアクセスキー」）。

```csharp
// XylemUI.Primitives の Primitive に足す
public static Element Menu(this Element anchor, Signal<bool> isOpen, Func<Element> panel, MenuOptions? options = null);
public static Element MenuItem(Element content, Action onSelect, bool enabled = true);
public static Element SubmenuItem(Element content, Func<Element> panel, bool enabled = true);
public static Element ContextMenu(this Element target, Func<Element> panel);
public static Element Dialog(Signal<bool> isOpen, Func<Element> content, DialogOptions? options = null);

public sealed record MenuOptions
{
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public ShowMotion? Motion { get; init; }
}

public sealed record DialogOptions
{
    public bool DismissOnBackdropPress { get; init; }   // 既定は閉じない（§7.3「閉じ方」）
    public Paint? Backdrop { get; init; }               // 背景の塗り。null は塗らない（遮るのは同じ）
    public ShowMotion? Motion { get; init; }
    // 行 B7 で BackdropMotion・Kind・Margin を足す（下の「ダイアログとフライアウトの組」）
}
```

- **見た目:** `panel` が返す要素が、メニューの見た目（背景・枠・影と、`MenuItem` を並べた列）である。部品は見た目を付けない。項目の見た目は、`.Hovered`・`.Focused`・`.Disabled` の `PaintStyle` でアプリが付ける
- **`MenuItem`:** フォーカスでき、押すか Enter か Space で選ばれる。`enabled: false` の項目は Disabled（§7「キーの入力とフォーカス」）で、押しても選ばれず、キーの移動でも止まらない（Tab が Disabled を飛ばすのと同じ、§7.1）。選ばれたら、メニューの組を全部閉じ、フォーカスを開いた側に戻してから `onSelect` を走らせる。GPUI も、開いたときのフォーカスに戻してから命令を送る（`ui/src/components/context_menu.rs` 717〜720・751〜754 行目）。ポインタが入った項目はフォーカスを取る
- **キー:** 上下キーで前後の項目へ移り、端では反対の端へ回る（Avalonia の `DefaultMenuInteractionHandler.cs` 418〜545 行目、GPUI の `context_menu.rs` 1093〜1109 行目）。Home と End で最初と最後の項目へ移る（zed の `assets/keymaps/default-windows.json` 6〜21 行目）。Enter と Space で選ぶ。Esc で、サブメニューなら自分だけを閉じて親の項目にフォーカスを戻し、根のメニューならメニューを閉じる。右キーでサブメニューを開いて最初の項目にフォーカスし、左キーでサブメニューを閉じる。左右は、右から左に書く向き（P03b）では入れ替える
- **開いたとき:** 最初の使える項目にフォーカスする（Avalonia の flyout は最初のタブストップにフォーカスする、`Avalonia.Controls/Flyouts/PopupFlyoutBase.cs` 315〜326 行目）。ポインタで開いたときは最後の入力がポインタなので、フォーカスの輪（FocusVisible）は出ない。使える項目が 1 つも無ければ、パネルがフォーカスを取り、キーを後ろのノードへ渡さない。中が何もフォーカスできない Flyout と同じ形で、Tab はパネルに止まらない（提案、Issue #1191、オーナーの確認待ち）
- **`SubmenuItem`:** ポインタが入るか右キーで、`PopupPlacement.Right` に子のポップアップを開く（Flutter の既定の `hoverOpenDelay` は 0、`material/menu_anchor.dart` 1768 行目）。兄弟の項目にポインタが入ると閉じる（§7.3「入れ子」）
- **`ContextMenu`:** 付けたノードの上で右ボタンの Up があったら、そのポインタの位置（`PopupPlacement.AtPoint`）に開く。フォーカスがあるときの Shift+F10 の Down とアプリケーションキー（`Key.Apps`）の Up では、ノードの箱の下に開く（Avalonia の `ContextMenu` はポインタ以外の要求で `PlacementMode.Bottom`、`Avalonia.Controls/ContextMenu.cs` 427〜430 行目）。欄と選べる領域は、キャレットか選択の位置に開く（§4.9・§4.10）。Windows も、右ボタンの Up、Shift+F10、アプリケーションキーで `WM_CONTEXTMENU` を出す（`WM_CONTEXTMENU` の文書）
- **`Dialog`:** 置いた所に大きさ 0 のノードを置き、それをアンカーにしてモーダル（`IsModal`、`PopupPlacement.Fill`）で開く。背景（`Backdrop`）の上の中央に `content` を置く。開いたら、`content` の中で最初のフォーカスできるノードにフォーカスする。ただし、行 B7 の壊す確認のダイアログは、ボタンの並びのうち一番害の少ないボタンに最初のフォーカスを置く（APG。Grill の 11 巡目でオーナーが決定、Issue #918）。Esc で閉じる（§7.3「閉じ方」）。役の `Modal`、題と本文による名前（`Primitive.DialogTitle`・`DialogDescription`）、最初のフォーカスの順、背景の動きは、下の「ダイアログとフライアウトの組（行 B7）」で足す
- **実装で決めた形（P02d の 2 つ目の PR）:**
  - 項目は、メニューのポップアップのスコープの中でフォーカスできるノードを、Tab の順に並べたものである。上下キー・Home・End は、そのスコープで Tab の順に動かす（`FocusManager.MoveToTabEnd` を足した）。Tab の順で動かすので、`.TabStop(false)`（行 B1）のノードは、上下キーでも飛ばされる（行 B1 の実装でオーナーが決定、Issue #996 のコメント 7432082885）。パネルの中にフォーカスできるノードを項目のほかに置くと、それも項目として数える。項目の一覧は持たないので、`For` で項目を足し引きしても数え直しは要らない
  - 上下キー・Home・End は、パネルから開いているサブメニューを先に閉じる。閉じないと、そのサブメニューのスコープが一番上のままで、移る先がサブメニューの項目になる
  - `SubmenuItem` は、Enter と Space でも、サブメニューを開いて最初の項目にフォーカスする（右キーと同じ）。押すとフォーカスを動かさずに開く。ポインタが入ったときも、フォーカスはサブメニューの項目でなく `SubmenuItem` に置く
  - メニューを閉じる組は、選ばれた項目のポップアップから親へたどり、メニューのポップアップが続く所までである。ダイアログの中から開いたメニューで項目を選んでも、ダイアログは閉じない
  - `ContextMenu` は、開いている間に次の要求が来たら、閉じてから新しい位置に開き直す
  - `Dialog` のアンカーは絶対配置で大きさ 0 のノードで、親の並びに場所も flex の隙間も取らない。`content` にフォーカスできるノードが無ければ、フォーカスを空にして、後ろのノードにキーが届かないようにする
- **確かめ方:** `XylemUI.Primitives.Tests` に、キーの表の各行、使えない項目を飛ばすこと、選んだ後の閉じる順とフォーカス、サブメニューの開閉、`Dialog` のフォーカスの閉じ込めと戻す先。Todo のサンプルに、欄の右クリックのメニューと、項目を消す前に確かめるダイアログを足す

**Tooltip・Select・メニューのアクセスキー（行 P02d2、P02d2 の Grill、Issue #559）:** どれも §7.3 の `Popup` の上に作る。比べた版は Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3。窓全体の Alt+文字（ラベルから欄へフォーカスを移す）とメニューバー（Alt を押して離すと開く、F10）は、行 P02d3 で入れる。

```csharp
// XylemUI.Primitives の Primitive に足す
public static Element Tooltip(this Element anchor, Func<Element> content, TooltipOptions? options = null);
public static Element Select<T>(Signal<T> value, IReadOnlyList<T> options, Func<T, Element> item, SelectOptions<T>? selectOptions = null);
public static Element Select<T>(Signal<T> value, IReadOnlySignal<IReadOnlyList<T>> options, Func<T, Element> item,
    SelectOptions<T>? selectOptions = null);   // 選択肢が変わる Select（行 B5 の実装の 7 つ目、PR #1504 の問い 20）
public static Element AccessText(string text);   // "_File"。"__" は "_" そのもの

public sealed record TooltipOptions
{
    public TimeSpan ShowDelay { get; init; } = TimeSpan.FromMilliseconds(400);
    public TimeSpan BetweenShowDelay { get; init; } = TimeSpan.FromMilliseconds(100);   // 閉じてからこの間に別の Tooltip に移ったら待たない
    public TimeSpan HideDelay { get; init; } = TimeSpan.FromMilliseconds(100);          // アンカーからも Tooltip からも離れてから隠すまで
    public PopupPlacement? Placement { get; init; }                                       // null はポインタの位置の 20 px 下
    public ShowMotion? Motion { get; init; }
}

public sealed record SelectOptions<T>
{
    public Func<T, bool>? Enabled { get; init; }       // null はすべて使える
    public Func<T, string>? TextOf { get; init; }      // 文字で探すときの文字。null は探さない
    public float MaxDropDownHeight { get; init; } = 200;
    public string? Placeholder { get; init; }          // 値が null で、選択肢にも null が無い間に箱に出す文字（下の「Fluent の Select」）
    public Func<Element, Element>? Panel { get; init; }   // 一覧の見た目。一覧を受け取り、それを含む要素を返す。null は見た目なし
    public ShowMotion? Motion { get; init; }
}
```

- **Tooltip の中身:** `content` は、出すたびに開いた側の子の Scope で作り、隠れたら Scope ごと捨てる（GPUI の `.tooltip` は出すときに作る、`gpui/src/elements/div.rs` 696〜736 行目）。出ていない間は、アンカーに付けたハンドラとタイマーのほかに何も持たない。窓ごとに同時に 1 つだけ出し、新しい Tooltip が出るときに前のものを隠す（3 つとも同じ。Flutter の `raw_tooltip.dart` 738〜757 行目、Avalonia の `ToolTipService.cs` 219〜222 行目、GPUI の `window.rs` 3802 行目）
- **出るまで:** ポインタがアンカーに入ってから 400 ms。前の Tooltip が閉じてから 100 ms 以内なら待たずに出す（Avalonia の `ToolTip.cs` 64・70 行目、`ToolTipService.cs` 231〜238 行目。Windows のホバーの時間 `SPI_GETMOUSEHOVERTIME` の既定も 400 ms）。Flutter は 0 ms（`material/tooltip.dart` 394 行目）、GPUI は 500 ms で待ちを省かない（`div.rs` 53 行目）。タイマーは窓の時計（`TimeProvider`）の 1 つのタイマーで数え、UI スレッドへ送る。欄のキャレットの点滅（§4.9）と同じ形で、待つ間はフレームを回さない。ヘッドレスでは `TestTime` で進む（P02d2 の 1 つ目の PR で決めた。設計の最初の版は「窓のフレームの時計で数える」と書いたが、それでは 400 ms の間、毎フレームを回すことになる）
- **隠れるとき:**
  - アンカーからも Tooltip からも離れてから 100 ms 後に隠す（Flutter の `dismissDelay`、`raw_tooltip.dart` 248 行目）。その間にポインタがどちらかに戻れば隠さない。ポインタは Tooltip の中に入れる。Tooltip の根の中身の箱はポインタを受ける（Flutter の既定、Avalonia の `ToolTipService.cs` 118〜121 行目）
  - どのボタンの押下でも隠す（3 つとも同じ）。外の押下は §7.3 の「閉じ方」のまま隠れ、Tooltip の中の押下は Tooltip が自分で隠す
  - アンカーか Tooltip の上のホイールで隠す（GPUI の `div.rs` 3793〜3800 行目）。アンカーの祖先のスクロールの箱がスクロールしたときは、§7.3 の「閉じ方」のまま隠れる
  - Esc で隠す（§7.3 の、一番手前のポップアップを閉じる既定の動作）。3 つとも Esc では隠さないが、WCAG 1.4.13 は、ポインタを動かさずに消せることを求める
  - 時間切れでは隠さない（Avalonia と GPUI。Flutter はタッチのときだけ 1.5 秒）
- **置き場所:** 既定は、出すときのポインタの位置の 20 px 下（`PopupPlacement.AtPoint`）。Avalonia は既定がポインタの位置で、縦に 20 px ずらす（`ToolTip.cs` 42・54 行目）。GPUI もポインタの位置から (1, 1) に出す（`window.rs` 3816〜3817 行目）。Flutter は、アンカーの中心の 24 px 下に出す（`material/tooltip.dart` 389 行目）。はみ出したときの反転とスライドは §7.3 の「置き場所」のまま。`TooltipOptions.Placement` を渡したときは、ポインタでなくアンカーに対して置き、ポインタでもタッチとペンの長押しでも同じ場所に出す
- **ポップアップの形:** Tooltip のポップアップは一時のポップアップ（`PopupOptions.IsTooltip`、§7.3「入れ子」）である。フォーカスのスコープを積まず、開くときに兄弟のポップアップを閉じない。ほかのポップアップ（メニュー、Select、ダイアログ）が開くと閉じる。Tooltip はそれらの前置きの案内なので、開いたものの上に残さない。積むと、Tooltip が出ている間 Tab が空のスコープで回る。兄弟を閉じると、メニューの項目の Tooltip が、その項目のサブメニューを閉じる。Avalonia の Tooltip も、フォーカスを取らない（`ToolTip.cs` 435〜438 行目、`TakesFocusFromNativeControl = false`）
- **テーマの見た目（決定（[行 B6 の答え (a)](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7863042019)））:** Primitives の `Tooltip` は、呼んだ所で `Primitive.TooltipFrame`（`Context<Func<Element, Element>?>`、既定は null）を引き、値があれば、出すたびに作った中身をその関数に渡し、返った要素を出す。null なら中身をそのまま出す（中身が見た目である）。テーマは根でこの関数を配り、アプリのツールチップも、部品が自分で作るツールチップ（戻るボタン、コマンドバーの「その他」、タブの帯の閉じるボタンとスクロールのボタン）も、テーマの板に載る。WinUI も、ToolTip でない中身をいつもテーマの ToolTip で包む（`dxaml/xcp/dxaml/lib/ToolTipService_Partial.cpp` 537〜571 行目の `ConvertToToolTip` が、`ctl::make<ToolTip>` を作り、`put_Content` で中身を入れる）。関数を引くのは `Tooltip` を呼ぶ時だけで、出すたびに引かず、フレームの道は変わらない。Theme.Fluent の形は、下の行 B6 の「Fluent のツールチップ」に書く。退けた案: 部品ごとの options にツールチップの中身の口を足す（口が部品の数だけ増え、アプリのツールチップには効かない）
- **フォーカスとタッチ:** キーボードのフォーカスでは出さない（3 つとも出さない）。タッチとペンの長押しで、待たずに出し、離したら隠す。押下の `Cancel`（スクロールがタッチを取った時、窓がキャプチャを失った時）も、離した時と同じに扱う。後に Up が来ないからである（Issue #1183）（GPUI の `div.rs` 3759〜3790 行目。Flutter も長押しで出す）。長押しは、タッチかペンの押下が、押した所から §7 の「タッチとペンのドラッグ」の閾値（18 論理画素）を超えて動かずに 500 ms 続くことで、Tooltip が自分で判定する（Flutter の `kLongPressTimeout` は 500 ms、`gestures/constants.dart` 29 行目。GPUI の `long_press_duration` も 500 ms、`gpui/src/gestures.rs` 138 行目）。Core の長押しの判定（`WindowInput.DragDrop.cs` 17 行目の 500 ms）は、ドラッグの元の上のタッチとペンの押下だけに働く DD1 の内部のもので、部品からは使えない。そこで Tooltip は自分の判定を持つ。行 B1 の長押しで働くボタンは、自分の `Delay`（既定 3000 ms）を窓の時計で数え、Tooltip と判定を分け合わない。そのボタンの押下では Tooltip の長押しの判定を始めず、ボタンは押されている間、自分の Tooltip を出さない（Issue #996 でオーナーが決定。Grill の 7 巡目の「Core の判定にそろえる」を改めた。§13.1「ボタンの組」）。Tooltip がそれを知る仕組みは、§13.1「ボタンの組」の「長押しで働くボタン」の「Tooltip の仕組み」に書く（PR #997 の問い 28 で決定）。Disabled のアンカーには出さない（Avalonia の `ShowOnDisabled` の既定は false、`ToolTip.cs` 76 行目）
- **Select の箱:** 箱はフォーカスでき、選ばれている値を `item(value)` で作って中に見せる。値が変わったら作り直す。値が `options` に無いときも、その値を `item` で見せる。箱は見た目を付けない（§13.1）。一覧が開いている間、フォーカスは一覧の行へ移るので、箱の `Focused` の見た目は消える。開いている箱は `.Open(PaintStyle)` で示す（§7.3「アンカーの Open」、行 P02d4）
- **一覧の見た目（P02d2 の 2 つ目の PR で決めた）:** 一覧の行は、`item(option)` が作る要素そのもので、部品が包まない。行はフォーカスでき、使えない選択肢の行は Disabled なので、行の見た目はアプリが `item` の `.Hovered`・`.Focused`・`.Disabled` で付ける。箱の中の要素はフォーカスできないので、`.Focused` の見た目は出ない。一覧全体の見た目（背景・枠・余白）は `SelectOptions.Panel` で付ける。設計の最初の版の API では、アプリが一覧の背景も行の強調も付けられなかった。§13.1 のメニューは `panel` が見た目で、同じ考え方である
- **閉じているときのキー**（Avalonia の `ComboBox.cs` 258〜292 行目。Windows の標準のコンボボックスも同じ）:
  - 上下キーで、開かずに値を次と前の使える選択肢に変える。端で止まる。値が `options` に無いときは、下キーで最初の、上キーで最後の使える選択肢にする
  - Alt+上下キーと F4 で開閉する。Enter と Space で開く
  - Flutter の `DropdownButton` は Enter と Space で開くだけで、GPUI には標準の Select が無い（チェック付きの項目を並べたメニュー、`ui/src/components/dropdown_menu.rs`）
- **開いているとき:**
  - 選ばれている選択肢にフォーカスを置き、見える所までスクロールする（Avalonia の `ComboBox.cs` 525〜537 行目、Flutter の `DropdownButton`）。値が無いときは、最初の使える選択肢に置く
  - 上下キーで次と前の使える選択肢へフォーカスを移し、端で止まる（Avalonia は `WrapFocus` が false）。Home・End で最初と最後、PageUp・PageDown で一覧の高さ分だけ移る。§13.1 のメニューは端で回るが、Select は Windows のリストと同じく止める。選べる選択肢が 1 つも無ければ、一覧の箱がフォーカスを取り、キーを後ろのノードへ渡さない（提案、Issue #1191、オーナーの確認待ち）
  - フォーカスを動かしても値は変えない。Enter・Space・押下で値を決めて閉じ、フォーカスを箱に戻す
  - Esc と外の押下は、値を変えずに閉じる。外の押下は消費し、下のノードに届けない（`PopupOptions.ConsumeOutsidePress`）。Avalonia の `ComboBox` も、一覧の外の押下を後ろへ届けない。届けると、一覧が開いている間に箱を押したとき、閉じた直後の押下が箱を開き直す（P02d2 の 2 つ目の PR で決めた）。Tab は、閉じてから箱からフォーカスを次へ進める（Avalonia は Tab を処理済みにしない、`ComboBox.cs` 277〜280 行目）
  - ポインタが入った選択肢はフォーカスを取る（§13.1 の `MenuItem` と同じ）
- **開く場所と幅:** 箱の下に開き（`PopupPlacement.Below`）、一覧の幅は箱の幅以上にする（Avalonia の `ComboBox.xaml` 163 行目、Flutter の `DropdownMenu`）。高さが `MaxDropDownHeight`（既定 200 px、Avalonia の `ComboBox.cs` 54 行目）を超えたら、一覧の中でスクロールする。Flutter の `DropdownButton` の、選ばれている項目を箱に重ねる置き方は採らない
- **文字で探す:** `TextOf` があるとき、打った文字で始まる使える選択肢を探す。続けて打った文字は、前の文字から 1 秒以内ならつなげて探す。閉じていれば値を変え、開いていればフォーカスを移す（Avalonia の `SelectingItemsControl.cs` 631〜650 行目。Windows のリストも同じ）。大文字と小文字は区別しない
- **アクセスキーの書き方:** `AccessText("_File")` は、`_` の次の文字をアクセスキーにし、`_` を取り除いた文字を描く。`__` は `_` そのものを描く（Avalonia の `AccessText.cs` 140・143 行目、WPF も同じ。Flutter は `&`、`material/menu_anchor.dart` 2986 行目。GPUI には無い）。キーの文字は大文字と小文字を区別しない。`MenuItem` と `SubmenuItem` は、中身の部分木の最初の `AccessText` からキーを読む
- **下線を見せるとき:**
  - Windows の「キーボードの合図を常に表示する」（`SPI_GETKEYBOARDCUES`）が on なら、常に見せる。off なら、Alt の Down と、キーで開いたメニュー（Shift+F10、アプリケーションキー、メニューの Enter と右キー）で見せ始め、ポインタの押下で隠す。メニューで見せ始めたものは、そのメニューが閉じたら隠す
  - 比べた 3 つは、この設定を読まない。Avalonia は Alt を押してから押下かメニューが閉じるまで見せ（`AccessKeyHandler.cs` 199〜201 行目、`AccessText.cs` 70 行目）、Flutter は Alt を押している間だけ見せる（`menu_anchor.dart` 3134〜3139 行目）。Windows の標準のメニューは、この設定に従う
  - 見せるかどうかは窓ごとの状態で、`AccessText` はそれを読んで、キーの文字に下線の範囲（§4.8 の装飾、`DecorationLines.Underline`）を付ける。ヘッドレスでは `HeadlessOptions` で設定を選ぶ
  - 実装で決めた形（P02d2 の 3 つ目の PR）: 設定は `TextEditingSettings.KeyboardCues` として、欄の設定と同じく窓が読み、`WM_SETTINGCHANGE` で読み直す。木は、設定・Alt・メニューの 3 つから見せるかどうかを 1 つの signal にまとめ、`AccessText` はその signal を読んで書き直す。「キーで開いたメニュー」は、開いたときに最後の入力がキーボードだったメニューとする（`FocusManager.LastInputWasKeyboard`）。Shift+F10、アプリケーションキー、Enter と右キーで開くサブメニュー、アプリがキーで開く `Menu` のどれも、この 1 つの規則に入る
- **開いたメニューの中の文字:** 開いたメニューでは、Alt と Shift の有無によらず（Control と Meta が無いとき）、打った文字で項目を選ぶ。文字はキーの `KeyChar`（配列どおりの文字）で比べる（Avalonia の `MenuItemAccessKeyHandler.cs` 22〜34 行目。Windows の標準のメニューも同じ。Flutter は Alt+文字が要る）。そのパネルの使える項目のうち、キーが合うものが 1 つなら、選ぶかサブメニューを開いて最初の項目にフォーカスする。複数あれば、選ばずに今のフォーカスの次のものへフォーカスを移し、端では最初に戻る（Avalonia の `DefaultMenuInteractionHandler.cs` 86〜90 行目）。合うものが無ければ何もしない
- **確かめ方:**
  - `XylemUI.Primitives.Tests`: Tooltip の出るまでの時間・続けて移ったとき・隠れる 6 つの場合・置き場所・同時に 1 つ・スコープを積まないこと・長押し。Select の閉じているときと開いているときのキーの表の各行・使えない選択肢・値が無いとき・決めると取り消し・文字で探す。アクセスキーの `_` と `__`・下線を見せる 3 つの場合・1 つと複数の文字。アクセスキーのテストは、`AccessText` が文字の葉を作り HarfBuzz が要るので、Windows の `XylemUI.Desktop.Tests` に置く（P02d2 の 3 つ目の PR）
  - golden: Tooltip と、開いた Select の 2 枚（`HeadlessPixelTests`）
  - 費用（`XylemUI.E2E`）: Tooltip を出すフレームと、開いた Select の中でキーとポインタで移るフレーム。後の 2 つは割り当て 0

**Fluent の Select（[Issue #1570](https://github.com/YUKIKEDA/XylemUI/issues/1570)）:** 上の Select に、Fluent UI React v9 の Dropdown の見た目を被せる。単独の部品として、ページ送りの見た目より先に作ることは決定（[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7950336670)）。動作・キー・a11y は上の Select のまま変えない

```csharp
// XylemUI.Theme.Fluent の Fluent。選択肢をシグナルで渡す多重定義も同じ形
public static Element Select<T>(Signal<T> value, IReadOnlyList<T> options, Func<T, Element> item, SelectOptions<T>? selectOptions = null,
    InputAppearance appearance = InputAppearance.Outline, InputSize? size = null);
```

- 値は microsoft/fluentui の `f9720c35` から写す。D は `react-combobox/library/src/components/Dropdown/useDropdownStyles.styles.ts`、L は `Listbox/useListboxStyles.styles.ts`、O は `Option/useOptionStyles.styles.ts`、P は `utils/useComboboxPositioning.ts` である

  | 部分 | 値 | 元 |
  | --- | --- | --- |
  | 箱の高さ | Small 24・Medium 32・Large 40。値の上下の余白は 3・5・7 で、値が 1 行より高ければ箱が伸びる。文字は caption1・body1・body2 | D 125〜143 行目 |
  | 箱の横の余白 | 値の前は 8・12・18、山形の後は 6・10・12、値と山形の間は 4・4・12 | D 106・125〜143・225〜236 行目 |
  | 箱の最小の幅 | 250。後から `.MinWidth` を付けると、そちらを使う | D 26 行目 |
  | outline の箱 | 背景 `colorNeutralBackground1`、枠 `colorNeutralStroke1`、下の縁 `colorNeutralStrokeAccessible`、角 `borderRadiusMedium`。ホバー・押下・フォーカスで、それぞれの色に変わる | D 23・146〜166 行目 |
  | underline の箱 | 背景なし、下の枠だけ `colorNeutralStrokeAccessible`、角 0。ホバーでも変わらない | D 167〜171・273 行目 |
  | filled の箱 | 背景 `colorNeutralBackground3`（darker）・`colorNeutralBackground1`（lighter）、枠 `colorTransparentStroke`。ホバーでも変わらない | D 172〜179・273 行目 |
  | フォーカスの線 | 文字の欄と同じ、2 px の `colorCompoundBrandStroke`。一覧が開いている間も出す。Fluent v9 のフォーカスは、一覧が開いている間も箱に残るためである | D 38〜74 行目、`useDropdown.tsx` 38〜44 行目 |
  | 誤りの箱 | フォーカスが無く、一覧も閉じている間、枠を `colorPaletteRedBorder2` にする。誤りは囲む `Field` から読む | D 180〜189 行目 |
  | 使えない箱 | 背景なし、枠 `colorNeutralStrokeDisabled`、値と山形は `colorNeutralForegroundDisabled` | D 190〜202・238〜240 行目 |
  | 置き文字 | `colorNeutralForeground4` | D 120〜122 行目 |
  | 山形 | ChevronDown の 16・20・24、`colorNeutralStrokeAccessible` | D 210〜236 行目、`internalTokens.ts`、`useDropdown.tsx` 175 行目 |
  | 一覧の面 | 候補の一覧と同じ（背景 `colorNeutralBackground1`、余白 4、枠 `colorTransparentStroke`、角 `borderRadiusMedium`、影 `shadow16`、最小の幅 160、行の間 2） | L 16〜26 行目、D 83〜88 行目 |
  | 箱と一覧の間 | 2。上に開く時も同じ | P 23 行目 |
  | 一覧の幅 | 面の外側の幅を箱の幅にする。中身が広ければ広がる（上の「開く場所と幅」） | P 25 行目 |
  | 一覧の高さ | 面の外側で窓の高さの 80% まで。アプリが `MaxDropDownHeight` を渡せばその値で、窓に収まらない時だけ低くする（[決定](https://github.com/YUKIKEDA/XylemUI/pull/1580#issuecomment-7960081806)） | D 87 行目、P 26 行目 |
  | 項目 | 候補の一覧の行と同じ（文字 body1、余白 6 と 8、角 `borderRadiusMedium`、ホバー `colorNeutralBackground1Hover`、押下 `colorNeutralBackground1Pressed`） | O 18〜44 行目 |
  | 選んだ印 | 値の項目の前に、16 の Checkmark を文字の色で出す。ほかの項目も、同じ幅の場所を空ける。印の前は 2 詰め、後ろは 2 足す（項目の間隔 4 と合わせて、文字まで 6） | O 22・74〜90 行目、`useOption.tsx` 48 行目 |
  | キーで動かしている項目 | 2 px の `colorStrokeFocus2` の輪。最後の入力がキーボードの間だけ出す | O 46〜61 行目 |
  | 使えない項目 | 文字も印も `colorNeutralForegroundDisabled` で、ホバーと押下の背景は無い。カーソルは矢印 | O 63〜70・114〜120・134 行目 |

- **分け合う部品:** 箱は、文字の欄・NumberBox・AutoComplete と同じ `InputDress`、一覧の面と項目は、候補の一覧と同じ `CandidateLook` で描く。Compact の箱は、ほかの欄と同じく高さ 24 で、余白は Small の値である（問い 63）
- **一覧の高さが候補の一覧と違う理由:** 候補の一覧は、窓の高さに比べる値を持たないので 374 にした（問い 60）。Select は、窓の高さのシグナル（`FluentRoot`）を読んで Fluent v9 の 80vh をそのまま使う。WinUI の ComboBox は 504 である（microsoft-ui-xaml の `3f2cbed9`、`controls/dev/ComboBox/ComboBox_themeresources.xaml` 361 行目）
- **PageUp・PageDown:** 移る量は、`MaxDropDownHeight` でなく、一覧の実際の高さから決める。窓に合わせて低くなった一覧で、見えている分より多く移らないためである
- **決定（[PR #1580 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1580#issuecomment-7955015337)）:**
  - `Placeholder` は `SelectOptions<T>` に置き、値が `null` で、選択肢にも `null` が無い間に出す。Fluent v9 は、選んだ項目の文字が空の間に出す（`useDropdown.tsx` 120 行目）。`null` でない値が選択肢に無い時は、上の「Select の箱」のとおり、その値を見せる。値型は `int?` のようにして使う
  - 一覧が開いている間に窓の高さが変わったら、一覧の最大の高さも同じフレームで変える。窓を低くすると縮み、高くすると元の高さまで戻る。Fluent v9 も、窓の大きさが変わるたびに位置と高さを計算し直す（`react-positioning` の `createPositionManager.ts` 199 行目、P 26 行目の `autoSize`）
- **Fluent v9 と違う所:**
  - 項目の輪は、行の外 2 px でなく、行の縁に描く（候補の一覧の「実装で決めた形」の (2) と同じ）
  - 使えない箱のカーソルは、`not-allowed`（D 191 行目）にしない。Theme.Fluent のほかの部品と同じである
  - 値を消すボタン（`clearable`）、複数の選択（`multiselect`）、組の見出し（`OptionGroup`）は無い。上の Select がどれも持たないためである
- **確かめ方:** `XylemUI.Theme.Fluent.Tests` の `FluentSelectTests`（箱の値と状態、置き文字、一覧、割り当て 0、明・暗・ハイコントラストの golden）

**窓全体のアクセスキー・Label・メニューバー（行 P02d3、P02d3 の Grill、Issue #573）:** P02d2 のアクセスキー（上の節）の上に作る。比べた版は Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3。Flutter と GPUI には、メニューの外のアクセスキーも、Alt で選ぶメニューバーも無い（Flutter の `MenuBar` は Alt を押している間に下線を見せるだけ）。

```csharp
// XylemUI.Primitives の Primitive に足す
public static Element MenuBar(params ReadOnlySpan<Element> items);
public static Element MenuBarItem(Element content, Func<Element> panel);   // content の AccessText がキー
public static Element Label(Element content, Element target);              // content の AccessText がキー
```

- **窓全体のアクセスキーの相手:** `AccessText` は窓のどこにあってもキーを登録する。キーで何をするかは、文字のノードから根へたどって最初に見つかった相手で決める
  - `MenuBarItem`: そのメニューを開き、最初の項目にフォーカスする
  - ボタン（`Primitive.Button`）: クリックする
  - `Label`: `target` にフォーカスを移す
  - それ以外のフォーカスできるノード: フォーカスを移す
  - Avalonia は、ボタン・ラベル・タブ・メニューの項目が相手を決め（`AccessKeyPressed` の祖先のハンドラ）、相手の無い `AccessText` は何もしない（`Avalonia.Base/Input/AccessKeyHandler.cs` 382 行目）。最後の「フォーカスできるノード」は Avalonia に無い追加で、相手の無い文字のキーが黙って効かないのを避ける
- **`Label`:** アクセスキーと、左ボタンの押下で、`target` にフォーカスを移す（Avalonia の `Label.cs` 44〜47・74〜80 行目）。`Label` 自身はフォーカスを取らない
- **探す範囲:** 窓全体（主の木と、開いているポップアップ）から探す。モーダルのダイアログが開いている間は、その中だけから探す。Avalonia は窓（TopLevel）全体から探し、モーダルかどうかで絞らない。絞らないと、ダイアログの外のボタンがキーで押される。開いたメニューと、選んだ状態のメニューバーの中では、上の節の「開いたメニューの中の文字」を先に使い、どの項目にも合わない文字は窓全体のアクセスキーにしない。メニューの後ろのボタンが、メニューを開いたまま押されないためである。Win32 も、メニューが開いている間に項目に合わないキーが来ると `WM_MENUCHAR` を送り、既定の戻り値（`MNC_IGNORE`）はその文字を捨てる（Microsoft Learn の「WM_MENUCHAR message」）
- **Alt:** メニューの外では Alt+文字が要る。Ctrl+Alt（AltGr）は除く（Avalonia の `AccessKeyHandler.cs` 235〜238 行目）。文字だけでよいのは、開いたメニューと、選んだ状態のメニューバーの中だけである
- **同じキーと、使えないもの:** 同じキーの相手が複数あるときは、何もせず、今のフォーカスの次の相手へフォーカスを回す。ボタンも押さない（Avalonia の 342〜346・357 行目）。Disabled と、見えていないものは飛ばす（401〜402 行目）。フォーカスを回す先には、フォーカスを取れる相手だけを入れる。選んでいないメニューバーの項目はフォーカスを取らないので入らない（PR #584 のレビュー）
- **処理する時:** フォーカスのあるノードの経路を流し終えた後の、既定の動作として処理する（§7「キーの入力とフォーカス」の 4 つ目）。Alt+文字を自分で使う部品があれば、そちらが先に受ける。文字の欄は Alt+文字を命令にしないので、欄にフォーカスがあってもアクセスキーが効く。フォーカスしたノードがキーを生で受けるモード（§7、行 K3）の間は、アクセスキーも、Alt と F10 のメニューバーも働かず、Alt を押しても下線は出ない
- **メニューバーの形:** `MenuBar` は `MenuBarItem` を横に並べる。項目は見た目を付けず、パネルは §13.1 のメニューと同じもの（`panel` がメニューの見た目）である。開いている項目は、`.Open(PaintStyle)` で強調できる（§7.3「アンカーの Open」、行 P02d4）。Avalonia は `Menu` と上の段の `MenuItem`、Flutter は `MenuBar` と `SubmenuButton` の形である
- **選んだ状態:** Alt だけを押して離すか F10 で、メニューバーを選んだ状態にし、最初の項目を強調して、メニューは開かない。Windows の標準のメニューバーと Avalonia（`AccessKeyHandler.cs` 256〜263 行目）の形である。zed の F10 は、最初のメニューを開く（`assets/keymaps/default-windows.json` 662 行目）。Alt が Down の間にほかのキーを押したら、Alt の Up では選ばない（Avalonia の `_ignoreAltUp`、`AccessKeyHandler.cs` 216〜218・256〜258 行目）
- **抜けるとき:** Alt・F10・メニューの開いていないときの Esc で選んだ状態を抜け、選ぶ前にフォーカスしていたノードへフォーカスを戻す。メニューの開いているときの Esc は、メニューだけを閉じ、選んだ状態は残す。Avalonia は Esc でフォーカスを戻さない（`Platform/DefaultMenuInteractionHandler.cs` 496〜506 行目）。zed は閉じるときに前のフォーカスへ戻す（`ui/src/components/popover_menu.rs` 281〜292 行目）
- **選んだ状態のキー:**
  - 左右キーで上の段を移り、端で回る（Avalonia、zed、Windows の標準）
  - 下キー・Enter・Space でメニューを開き、最初の項目にフォーカスする。上キーでも開き、最後の項目にフォーカスする（Flutter の `menu_anchor.dart` の `_SubmenuDirectionalFocusAction`）
  - メニューが開いている間の左右キーは、隣の上の段の項目のメニューを開く
  - 開いたメニューの中で、サブメニューの無い項目での右キーと、1 段目のパネルでの左キーは、隣の上の段の項目のメニューへ移る（Avalonia、Flutter、Windows の標準）
- **ポインタ:** 上の段の項目を押すと、そのメニューを開閉する（3 つとも同じ）。項目にポインタが入っただけでは開かず、ほかのメニューが開いているときだけ、その項目のメニューに切り替わる（3 つとも同じ。Flutter の `menu_anchor.dart` 2189〜2195 行目）
- **Tab:** 選んでいない間のメニューバーは、Tab で止まらない。Flutter はメニューが開くまでフォーカスを取らない（2773〜2777 行目）。Windows の標準も止まらない。Avalonia はバー全体で 1 つの止まり所（`Menu.cs` 40〜42 行目）、zed は項目ごとに止まる
- **実装で決めた細部（Issue #580）:**
  - Alt の Down は、選んだ状態か、メニューの開いているメニューバーを抜け、その Up では選び直さない（Avalonia の `AccessKeyHandler.cs` 203〜214 行目）
  - メニューの項目を選ぶと、メニューを閉じ、選んだ状態も抜けて、前のフォーカスへ戻してから項目の動作を行う
  - 選んだ状態の間に、フォーカスがメニューバーとそのメニューの外へ移ったら（押下や Tab）、フォーカスを戻さずに抜ける
  - Alt だけと F10 は、Tooltip のほかのポップアップが開いている間は選ばない
  - 項目のアクセスキーでメニューを開くと、選んだ状態にもなる。モーダルのダイアログが開いている間は、項目のアクセスキーは効かない
  - メニューバーのメニューの外の押下は、メニューを閉じ、その先のノードへは届かない（`PopupOptions.ConsumeOutsidePress`）。開いている項目を押すと、メニューを閉じるだけで、同じ押下のクリックで開き直さない
- **確かめ方:**
  - `XylemUI.Desktop.Tests`（文字を使うので Windows）: 相手の 4 つの種類、`Label` の押下、モーダルの中だけ、Alt が要ることと Ctrl+Alt、同じキーと使えないもの、欄にフォーカスがあるとき。メニューバーの選んだ状態に入る 2 つと抜ける 3 つ、キーの表の各行、ポインタの開閉と切り替え、Tab で止まらないこと
  - golden: 選んだ状態のメニューバーの 1 枚。開いたメニューバー（開いている項目を `Open` で強調）の 1 枚は、行 P02d4 で撮る

**ボタンの組（行 B1。Grill は B1・B2 の 1 巡目（Issue #860）、7・10・11・13 巡目（Issue #912・#917・#918・#931）と Issue #996）:** §13.1「出す部品の範囲」の組 B1 の部品である。比べた版は Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3 で、Fluent v9 は microsoft/fluentui のコミット `1f59fc2`（§13.2「トークンの元」と同じ）である。決まった項には、決めた Issue を書く。設計の PR（#997）が「推奨」としてオーナーに問うた 30 の問いは、2026-12-05 にオーナーがすべて勧めのとおりに決めた（Issue #996 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7430321447）。その項には「問い N で決定」と書く。Avalonia、AccessKit、zed（`gpui` と `crates/ui`）、Fluent v9 の Button は手元の `.repos/` で読んだ。WPF は dotnet/wpf v11.0.0（`ae7ab9b`）、WinUI は microsoft-ui-xaml のコミット `63a885f`、Qt は qtdeclarative v6.12.1 と qtbase v6.12.1 を、GitHub から固定した版で読んだ（S1・S3・S6・S7 と、PR #997 のレビューだけが読んでいた所を読み直した PR）。Flutter の `material` と APG は web で読み、ページの名前だけを書く。

- **部品:** Button、ToggleButton、Switch の入口、RepeatButton、長押しで働くボタン、HyperlinkButton、DropDownButton、SplitButton、ToggleSplitButton、SegmentedButton は、振る舞いを持つので Primitives とテーマの両方に置く。ButtonGroup は見た目だけの部品としてテーマだけに置き、矢印で動くツールバーの振る舞いは行 B8 の CommandBar が持つ（Issue #912）。副題付きのボタン（Fluent 2 の CompoundButton）はテーマの部品で、副題の文字を `AccessibilityInfo.Description` に入れ、副題の葉を名前のたたみから外す（Issue #912）
- **ほかの行で作るもの:** 動作（`IAction`）を指すボタン（WinUI の AppBarButton に当たる）は行 B8 の CommandBar で、Enter と Esc で働く既定のボタンと取り消しのボタン（`IsDefault`・`IsCancel`）は行 B7 の「ダイアログのボタンの並び」で作った（Issue #912、PR #1107）。絞り込みのチップは、この組の ToggleButton と SegmentedButton にテーマが被せる見た目、押せるカードは Button にテーマが被せる見た目である（Issue #931）
- **Switch:** Primitives に入口を置く。中身は ToggleButton と同じで、a11y の役だけが Switch である。a11y の役は Primitives が持つ決まりだからである（B1・B2 の Grill の 1 巡目、Issue #860。上の「Primitives とテーマ」の文もこれに合わせて直した）

```csharp
// XylemUI.Primitives の Primitive に足す。形は PR #997 の問い 1 で決定。Button は今のまま
public static Element ToggleButton(Element content, Signal<bool> isChecked, Action? onClick = null);
public static Element Switch(Element content, Signal<bool> isOn, Action? onClick = null);   // 中身は ToggleButton、役だけが Switch
public static Element RepeatButton(Element content, Action onRepeat, RepeatButtonOptions? options = null);
public static Element HoldButton(Element content, Action onActivated, Signal<double>? progress = null, HoldButtonOptions? options = null);
public static Element HyperlinkButton(Element content, Action onClick);
public static Element HyperlinkButton(Element content, Uri navigateUri, Action? onClick = null);   // 行 PL2（下の「HyperlinkButton の URI」）
public static Element DropDownButton(Element content, Signal<bool> isOpen, Func<Element> popup, PopupOptions? options = null);
public static Element SplitButton(Element content, Action onClick, Signal<bool> isOpen, Func<Element> popup, PopupOptions? options = null, Element? arrow = null);
public static Element ToggleSplitButton(Element content, Signal<bool> isChecked, Signal<bool> isOpen, Func<Element> popup, PopupOptions? options = null, Element? arrow = null);
// arrow は開く部分の中身（null は空の箱）。決定（PR #1061 の問い 2、https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7435407296 ）
public static Element SegmentedButton<T>(Signal<IReadOnlySet<T>> selected, IReadOnlyList<T> segments, Func<T, Element> segment, SegmentedButtonOptions<T>? options = null);

public sealed record RepeatButtonOptions
{
    public TimeSpan? Delay { get; init; }      // 最初の繰り返しまで。null は OS のキーの繰り返しの遅れ（下の「RepeatButton」）
    public TimeSpan? Interval { get; init; }   // 以後の繰り返しの間。null は OS のキーの繰り返しの間隔
}

public sealed record HoldButtonOptions
{
    public TimeSpan Delay { get; init; } = TimeSpan.FromMilliseconds(3000);   // 押してから働くまで（Qt の DelayButton の delay の文書の既定。Issue #996）
}

public sealed record SegmentedButtonOptions<T>
{
    public bool MultiSelect { get; init; }        // 既定は 1 つを選ぶ（Flutter の multiSelectionEnabled）
    public bool AllowEmpty { get; init; }         // 既定は空を許さない（Flutter の emptySelectionAllowed）
    public Func<T, bool>? Enabled { get; init; }  // null はすべて使える
}
```

- **API の形（問い 1 で決定）:** 今ある部品の形にそろえる。値は両方向のシグナル（`Select<T>` と行 B2a）、ポップアップの中身は `Func<Element>`（`Menu`）、細かい設定は options の record（`TooltipOptions`）で受ける
  - options の record（`RepeatButtonOptions`・`HoldButtonOptions`・`SegmentedButtonOptions<T>`）と、§6.0 の internal の `KeyboardRepeat` は、§0.1「record の文字」の `ToString`（JIT では値、NativeAOT の発行では型の名前）を書く（行 TH3、Issue #1004 でオーナーが決定）。`ButtonStyle` に足す欄（下の「`ButtonStyle` に足す欄」）は、`ButtonStyle` の `ToString` に入るだけで、`ToString` は行 TH3 で §0.1 の形になる（PR #1003 で、行 B1 と B12 をそろえて足した）
  - `isOpen` を引数で受けるのは、`Menu(anchor, isOpen, panel)` と同じ形である。Avalonia の `Button.Flyout` と WinUI の `DropDownButton.Flyout` は、開閉を部品の中に持つ。引数で受ければ、アプリが開閉を読み書きでき、§13.1 のメニューと同じ書き方になる
  - SegmentedButton は、選んだものの集合を受ける。Flutter の `SegmentedButton<T>.selected` は `Set<T>` で（web で読んだ）、行 B4 も選択をキーの集合で持つ。1 つを選ぶ設定でも同じ集合で受ける。1 つを選ぶ設定で、アプリが複数の値を持つ集合を書いた時は、選ばれた区画の押下も、その区画だけの集合を書く（ほかの区画の押下と同じ。PR #1061 の 2 回目の問い 1、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7436323946 ）。空を許さない設定で、選ばれた区画の押下が何もしないままだと、利用者は押下で 1 つに戻せない
  - 長押しで働くボタンの進み具合は、アプリが渡したシグナルに部品が書く。Qt の `DelayButton.progress` はプロパティである（qtdeclarative v6.12.1 の `src/quicktemplates/qquickdelaybutton.cpp` 160〜179 行目）
  - 名前は `HoldButton` にする（問い 2 で決定）。Qt の名前は `DelayButton` である。`HoldButton` は押し続ける操作を名前で言い、RepeatButton の `Delay`（最初の繰り返しまでの遅れ）と同じ語が、別の意味で型の名前に入らない。採らなかった案は Qt と同じ `DelayButton` である。§13.1「出す部品の範囲」の表の「長押しで働くボタン」にも名前を添えた
  - ToggleSplitButton は、WinUI と Avalonia にならって別の部品にする。主の操作が値を変えてからクリックを呼ぶ順は ToggleButton と同じで、Avalonia の `ToggleSplitButton.cs` 72〜81・111〜115 行目も同じ順である
  - 引数の確かめ（問い 24 で決定）: null の中身、ハンドラ、シグナル、関数は `ArgumentNullException`。`RepeatButtonOptions` の `Delay`・`Interval` と `HoldButtonOptions.Delay` が 0 以下なら、init アクセサーで `ArgumentOutOfRangeException`（`SemanticsRange` と同じ）。`segments` が空か、同じ値を 2 つ持てば `ArgumentException`。WPF の `RepeatButton` は `Delay` の 0 を受ける（dotnet/wpf v11.0.0（`ae7ab9b`）の `src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/RepeatButton.cs` 101 行目の `IsDelayValid` は `>= 0`。`Interval` は 102 行目の `IsIntervalValid` で `> 0`）ので、遅れの 0 を拒むのは WPF と違う所である
- **中身（問い 3 で決定）:**
  - Primitives の部品は `Element content` だけを受ける（Radix の考え）。今の `Button(string, Action)` のような文字の多重定義は、ほかの部品にも同じく付ける
  - テーマは、Fluent v9 の `icon` と `iconPosition`（`Button.types.ts` 10〜13・50〜55 行目）に当たる引数 `IconGlyph? icon` と `IconPosition`（`Before`・`After`）を、`Fluent.Button` などに足す
  - アイコンだけのボタンは `Fluent.IconButton(IconGlyph icon, string label, Action onClick, ...)` にする。`label` は a11y の名前（`AccessibilityInfo.Name`）と Tooltip の両方になる。名前の無いアイコンだけのボタンを型で作れなくする。Flutter の `IconButton.tooltip` は名前にもなる（web で読んだ）。zed の `IconButton` は、名前の `aria_label` と `tooltip(...)` を別に持ち、`aria_label` の文書には、たいてい Tooltip の文と同じとある（zed v1.25.3 の `crates/ui/src/components/button/icon_button.rs` 58〜65 行目。Tooltip は同じファイルの 224 行目の `tooltip` で別に受ける）。XylemUI は 1 つの `label` を両方に使い、zed のように別の文を渡す口は持たない
  - アイコンの大きさと、アイコンと文字の間は、下の寸法の表のトークンで決める。右から左に書く向きでは、アイコンの前後を行 P03b で入れ替える
  - アイコンの大きさは表の値が勝つ（問い 29 で決定）。テーマは `Primitive.Icon(glyph, size: 表の値)` で描き、`IconGlyph.Size`（字形を描いた大きさ、`src/XylemUI.Primitives/Icon.cs` 14 行目）は使わない。Fluent のアイコンは大きさごとに別の字形を持つ（`FluentIcons` の `…20Regular` と `…24Regular`）ので、アプリは表の大きさの字形を渡す。ほかの大きさの字形を渡しても、表の大きさで描く

```csharp
// XylemUI.Theme.Fluent に足す。ButtonSize・ButtonShape・IconPosition と IconButton は PR #997 の問い 3・4 で決定。ButtonAppearance の 3 つは Issue #907、PR #929 で決定
public enum ButtonAppearance { Standard, Primary, Outline, Subtle, Transparent }
public enum ButtonSize { Small, Medium, Large }           // 既定は Medium
public enum ButtonShape { Rounded, Circular, Square }     // 既定は Rounded
public enum IconPosition { Before, After }

public static class Fluent
{
    public static Element Button(Element content, Action onClick, ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null, ButtonSize size = ButtonSize.Medium, ButtonShape shape = ButtonShape.Rounded,
        IconGlyph? icon = null, IconPosition iconPosition = IconPosition.Before);
    public static Element IconButton(IconGlyph icon, string label, Action onClick, ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null, ButtonSize size = ButtonSize.Medium, ButtonShape shape = ButtonShape.Rounded);
    public static Element CompoundButton(Element content, string secondary, Action onClick, ButtonAppearance appearance = ButtonAppearance.Standard,
        ButtonStyle? style = null, ButtonSize size = ButtonSize.Medium, IconGlyph? icon = null);
    public static Element ButtonGroup(params ReadOnlySpan<Element> buttons);   // 見た目だけ。隣り合う角丸と枠をつなぐ
    // ToggleButton・RepeatButton・HoldButton・DropDownButton・SplitButton・ToggleSplitButton・SegmentedButton は、
    // Primitives の同じ名前の部品の引数に、appearance・style・size・shape を足した形
    public static Element Switch(Element content, Signal<bool> isOn, Action? onClick = null,
        ButtonStyle? style = null, ButtonSize size = ButtonSize.Medium);   // Medium と Small だけ。見た目の種類と形は持たない（行 B1 の 5 本目の問い 1）
    public static Element HyperlinkButton(Element content, Action onClick,
        ButtonStyle? style = null, ButtonSize size = ButtonSize.Medium);   // 見た目の種類と形は持たない（行 B1 の 5 本目の問い 2）
    public static Element HyperlinkButton(Element content, Uri navigateUri, Action? onClick = null,
        ButtonStyle? style = null, ButtonSize size = ButtonSize.Medium);   // Primitives の URI の多重定義（行 PL2）に見た目を被せる。行 B1 の 6 本目
}
```

- **見た目の種類（決定。Issue #907、PR #929）:** `ButtonAppearance` に `Outline`・`Subtle`・`Transparent` を足す。色は Fluent v9 の `useButtonStyles.styles.ts` の別名のトークンで読む。outline は背景が `colorTransparentBackground*`、subtle は背景が `colorSubtleBackground*` でホバーの文字が `colorNeutralForeground2Hover`、transparent は背景が `colorTransparentBackground*` でホバーの文字が `colorNeutralForeground2BrandHover` である（outline は 140〜150 行目、subtle は 190〜241 行目、transparent は 242〜281 行目）
- **大きさと形（問い 4 で決定）:** `ButtonSize`（Small・Medium・Large、既定は Medium）と `ButtonShape`（Rounded・Circular・Square、既定は Rounded）をテーマに足す。Fluent v9 は `size` と `shape` を持ち（`Button.types.ts` 19・57〜62・64〜69 行目）、zed は `ButtonSize` の Large・Medium・Default・Compact・None で 32・28・22・18・16 px を持つ（zed v1.25.3 の `crates/ui/src/components/button/button_like.rs` 455〜473 行目）。密度は大きさとは別の軸である。ボタンは密度 `Compact` でも変えない（下の「Compact の値」）
- **寸法:** Fluent v9 のボタンの寸法は次のとおりである（`useButtonStyles.styles.ts` の 17〜21 行目に余白の定数、63〜69 行目に medium（base のクラス）、291〜299 行目に small、300〜303 行目にアイコンのある small、307〜315 行目に large、316〜318 行目にアイコンのある large、502〜522 行目にアイコンだけ、126〜136 行目と 524〜551 行目にアイコンの大きさ。S6 で `.repos/fluentui` の `1f59fc2` を数え直した）。文字の組は、`FluentTypography` のうち同じ大きさ・行の高さ・太さを持つメンバーである（`src/XylemUI.Theme.Fluent/FluentTokens.g.cs` 1993〜2003 行目）

  | | Small | Medium | Large |
  | --- | --- | --- | --- |
  | 縦の余白 | 3 px | 5 px | 8 px |
  | アイコンのある時の縦の余白 | 1 px | 5 px（変えない） | 7 px |
  | 横の余白 | `spacingHorizontalS` | `spacingHorizontalM` | `spacingHorizontalL` |
  | 最小の幅 | 64 | 96 | 96 |
  | 文字 | `fontSizeBase200`・`lineHeightBase200`（12・16 px） | `fontSizeBase300`・`lineHeightBase300`（14・20 px） | `fontSizeBase400`・`lineHeightBase400`（16・22 px） |
  | 文字の太さ | `fontWeightRegular` | `fontWeightSemibold` | `fontWeightSemibold` |
  | `FluentTypography` のメンバー | `Caption1` | `Body1Strong`（TH1 の `Fluent.Button` と同じ） | `Subtitle2` |
  | アイコンだけの時の幅と余白 | 24、余白 1 px | 32、余白 5 px | 40、余白 7 px |
  | アイコンの大きさ | 20 px | 20 px | 24 px |
  | アイコンと文字の間 | `spacingHorizontalXS` | `spacingHorizontalSNudge` | `spacingHorizontalSNudge` |
  | 高さ（下の計算） | 24 | 32 | 40 |

  文字の太さは、Small が `fontWeightRegular`（297 行目）、Medium が base のクラスの `fontWeightSemibold`（68 行目）、Large が `fontWeightSemibold`（313 行目）である（S6 で確かめた）

- **高さの置き場所（問い 5 で決定。PR #929 のレビューの後の決定を改めた）:** §13.2「高さの置き場所」は、部品の高さを `FluentSizes` の欄と密度ごとの値として足すと決めていた（PR #929 のレビューの後）。問い 5 で、ボタンの高さを欄にせず、余白・中身の行の高さ・枠の幅から決める形に改めた。Fluent のボタンは高さを直に持たず、この 3 つから決まる。中身の行の高さは、文字の行の高さとアイコンの大きさの大きいほうである。テーマは Fluent の Web の値を写すので、上の表の縦の余白を、アイコンのある時の値も含めて持てば、高さは計算で Fluent と一致する。計算は次のとおりで、枠は 1 px × 2 である。
  - Small: アイコンが無ければ 3 + 16 + 3 + 2 = 24、あれば 1 + 20 + 1 + 2 = 24
  - Medium: アイコンが無ければ 5 + 20 + 5 + 2 = 32、あっても 5 + 20 + 5 + 2 = 32
  - Large: アイコンが無ければ 8 + 22 + 8 + 2 = 40、あれば 7 + 24 + 7 + 2 = 40

  Fluent は、アイコンのある時に Small と Large の縦の余白を変えて、高さを 24・32・40 にそろえている。アイコンのある時の余白を持たずに計算すると、Small は 28、Large は 42 になり、Fluent と合わない（PR #997 のレビューの指摘）。高さの欄を別に持つと、文字の大きさを変えたアプリで、余白と高さが食い違う。`FluentSizes` には、アイコンだけのボタンの正方形の大きさ（24・32・40）を欄として密度ごとに足す。ボタンは `Compact` で変えないので（下の「Compact の値」）、この欄は 2 つの密度で同じ値になる。ボタンのために `FluentSpacing` の手で書く部分に足す `Compact` の値は無い
- **Compact の値（2026-12-05 にオーナーが決定。Issue #996 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7430478673）:** ボタンは、WinUI と同じく `Compact` でも余白と大きさを変えない。 S1 で WinUI の Compact の辞書を読んだ（microsoft-ui-xaml のコミット `63a885f` の `controls/dev/dll/DensityStyles/Compact.xaml`、1〜24 行目）。この辞書はボタンの値を 1 つも持たない。持つのは、文字の大きさ（`ControlContentThemeFontSize` と `ContentControlFontSize` は 14 で、標準の `dxaml/xcp/dxaml/themes/generic.xaml` 36〜37 行目と同じ）と、文字の欄、一覧の項目、TreeView、日付と時刻の選び、ComboBox、NavigationView の値だけである
  - WinUI のボタンの余白は `ButtonPadding` の 11,5,11,6（`controls/dev/CommonStyles/Button_themeresources.xaml` 152 行目）で、Button（同じファイルの 160 行目）、ToggleButton（`ToggleButton_themeresources.xaml` 186 行目）、RepeatButton（`RepeatButton_themeresources.xaml` 84 行目）、HyperlinkButton（`HyperlinkButton_themeresources.xaml` 57 行目）、DropDownButton（`controls/dev/DropDownButton/DropDownButton.xaml` 8 行目）が使う。SplitButton は `SplitButtonPadding` の 11,6,11,7（`controls/dev/SplitButton/SplitButton_themeresources.xaml` 103 行目）を使う。どれも Compact の辞書が上書きしないので、WinUI のボタンは Compact でも標準と同じ余白と文字の大きさで、高さも変わらない
  - Avalonia 12.1.4 の Compact の辞書は、ボタンの余白を縮める（`.repos/avalonia12` の `src/Avalonia.Themes.Fluent/DensityStyles/Compact.xaml` 26 行目の `ButtonPadding` 6,4。標準は `src/Avalonia.Themes.Fluent/Accents/BaseResources.xaml` 17 行目の 8,5,8,6）。WinUI の文書（learn.microsoft.com の「Spacing」）は、Compact の的を 32×32 epx（標準は 40×40）とする
  - Avalonia の 6,4 に縮める形は採らない（理由は `docs/design-decisions.md`「ボタン（行 B1）」）。`FluentTheme.Create` は、`Compact` でもボタンに `Standard` の余白と大きさを使う（PR #929 の形のまま）。アイコンだけのボタンの正方形の欄（上の「高さの置き場所」）は、2 つの密度で同じ値になる
- **疑似状態 Checked（Checked を疑似状態に足すことは決定、Issue #860。収め方は問い 6 で決定）:** `PseudoState` は 8 ビットを使い切っている（`src/XylemUI.Core/Input/PseudoState.cs`）。`UiNode` では、`IsAttached`・`RouteWatched`・`Pseudo`・`_textStyleBits` の 4 バイトが `Depth` の後の枠を埋めていて（`src/XylemUI.Core/Layout/UiNode.cs` 32〜53 行目）、2 バイトの欄を 1 つ足すとノードが 8 バイト大きくなり、上限の 592 を超える（52 行目のコメント。上限は `tests/XylemUI.Core.Tests/WindowInputTests.cs` 740 行目）
  - `IsAttached` と `RouteWatched` を 1 バイトのビットにまとめて 1 バイトを空け、`Pseudo` を `ushort` にする。ノードの大きさは 592 のままで、Flutter の `WidgetState.selected` と Avalonia の `:checked` に並ぶ。実装の 1 つ目（Core）の最初に、ノードの大きさと、ホバーとルートを監視する読みの時間を測り（下の S5）、592 を保てなければ設計に戻す（問い 6）
  - 採らない案: `PseudoState` を `ushort` にして欄をそのまま足す形（ノードが 600 になり、上限を上げる別の Issue が要る）と、Checked のビットを `UiNode` の外に置く形（ホバーと同じ描く段の経路で、別の表を引くことになる）
  - Checked の見た目は、Open・DragOver と同じく `RareStyles` に参照で持つ（`src/XylemUI.Core/Layout/PaintStyle.cs` の `PseudoStyles.Rare`）。`PseudoStyles` の大きさ（上限 344 バイト、`WindowInputTests.cs` 744 行目）は変わらない。アプリは `.Checked(PaintStyle)` で付ける（`.Open(PaintStyle)` と同じ形）
  - 重ねる順は、基本、Checked、Hovered、Pressed、Open、DragOver、フォーカスの 3 つ、Disabled である。Checked をホバーと押下の下に置くので、選んだボタンにもホバーと押した見た目が出る。Avalonia の ToggleButton の `:checked:pointerover` も同じ考え方である
  - ToggleButton は、`isChecked` を読む Effect でビットを立て、同じ値から a11y の `SemanticsStates.Checked`（AccessKit の `toggled`）を書く。選ばれていない間も Toggle のパターンを持つように、いつも `SemanticsStates.Checkable` を付ける（問い 25 で決定。下の「選べる状態」）
- **押した時（問い 7 で決定）:** クリックは離した時（WinUI と Avalonia の `ClickMode.Release`）のままにし、`ClickMode.Press` と `Hover` は入れない。Flutter・GPUI・Fluent はどれも離した時に働き、WinUI と Avalonia も既定は Release である。押した時だけに働く部品はこの組に無く、RepeatButton は自分で繰り返しの時機を数える
- **RepeatButton（形は決定、Issue #912。時機は Issue #996 でオーナーが決定。外に出た時の形は S2 の後にオーナーが決定、[Issue #996 のコメント 7453033437](https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7453033437)）:** 押している間、`onRepeat` を繰り返し呼ぶ。1 回も繰り返さずに離せば 1 回呼び、繰り返した後に離した時は呼ばない。Avalonia 12.1.4 は、離した所がボタンの上なら、基の `Button` が繰り返しの数によらずもう 1 回クリックする（`src/Avalonia.Controls/Button.cs` 439〜455 行目）ので、繰り返した後に離した時も 1 回多く呼ぶ。XylemUI はそこが違う（PR #1055 のレビューで上流を読んだ）。1 回も繰り返さずにボタンの外で離した時は呼ばない。Button と同じく、クリックは離した所がボタンの上の時だけで、外へ動かして離せば押下を取り消せる（実装の 3 つ目の PR #1055 の問い 1 でオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1055#issuecomment-7434073347）。
  - **ポインタが外に出た時（WinUI の形）:** 押しているポインタがボタンの枠の箱の外にある間は繰り返さず、押したまま戻ると、押した時と同じく遅れの後から繰り返しを始め直す。WinUI の `RepeatButton` は、押下でタイマーを始め（microsoft-ui-xaml のコミット `63a885f` の `dxaml/xcp/dxaml/lib/RepeatButton_Partial.cpp` 386〜431 行目）、刻み（`TickCallback`、550〜578 行目）で押されていてポインタが上にある時だけクリックし、そうでなければタイマーを止める（567・573 行目）。戻ると `OnPointerEntered`（309〜335 行目）の `UpdateRepeatState`（530〜548 行目）が、`StartTimer`（493〜515 行目）で `Delay` からタイマーを始め直す。WPF も外ではクリックしない（dotnet/wpf v11.0.0（`ae7ab9b`）の `RepeatButton.cs` 135〜145 行目の `OnTimeout` は `IsPressed` の時だけクリックし、`ButtonBase.cs` 146〜160・503〜513 行目が、捕まえた後の動きで外なら `IsPressed` を false にする）。戻るとタイマーを止めていないので次の `Interval` で再開する。Qt Quick は外に出ると押下を離して繰り返しを止め、戻っても始め直さない（qtdeclarative v6.12.1 の `src/quicktemplates/qquickabstractbutton.cpp` 170〜180 行目の `handleMove`）。Avalonia 12.1.4 だけが続ける（`src/Avalonia.Controls/RepeatButton.cs` 100〜108 行目で押下とともにタイマーを始め、73〜81・110〜118 行目で押下が解けた時だけ止める。外に出ても押下は解けない）。Issue #912 の 7 巡目は Avalonia の「続ける」に決めていたが、S2 で上の 3 つを読み、2026-12-06 にオーナーが WinUI の形に改めた。続けると、外へ動かしてクリックを取り消す上の規則と食い違い、外へ逃げても数値が増え続ける。WPF の形は戻った時に遅れ無しで次の刻みが来て WinUI と違い、Qt の形は戻っても再開しないので、スクロールバーの矢印のような長い押下で使いにくい
  - 外かどうかは、押しているポインタの動き（`Move`。押下でポインタを捕まえるので、外でもボタンを通る）の位置（`PointerEvent.LocalPosition`）がボタンの枠の箱にあるかで決める。外に出た時はフレームを止め、戻った時は遅れからフレームを始め直す（下の「フレームの時計」）。Space で押している時は、ポインタの位置で止めない（押しているのがポインタでないため）
  - Enter を押し続けた時は、OS のキーの繰り返し（Down の繰り返し）ごとに 1 回呼ぶ
  - **フレームの時計（2026-12-06 にオーナーが決定、[Issue #996 のコメント 7456798605](https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7456798605)）:** 押している間、ボタンは窓のアニメーションの一覧（§2.14「フレームの時計」）に入り、フレームごとにその時刻で繰り返しの時機を決める。長押しで働くボタンと同じ形である。離した時、外に出た時、スコープを捨てた時は、一覧から外れてフレームを頼まない。
    - 繰り返しの時機（2026-12-07 にオーナーが決定、PR #1122 の問 15 の (a)、[PR #1122 のコメント 7468163567](https://github.com/YUKIKEDA/XylemUI/pull/1122#issuecomment-7468163567)）: 繰り返しは、時機より半フレーム（と間隔の 4 分の 1 の小さい方）以内に来た最初のフレームで呼び、次の時機はそのフレームの時刻に間隔を足した時とする（前の時機に間隔を足すのではない）。これで繰り返しはリフレッシュの刻みにそろい、60 Hz で 33 ms の間隔なら、どの繰り返しも前の 2 フレーム後になる。次の時機を今の時刻から決めるのは、WinUI（microsoft-ui-xaml `63a885f` の `dxaml/xcp/dxaml/lib/TimelineTimer.cpp` 86〜107 行目。刻みの後に SetTimer を掛け直す）と Avalonia（`src/Avalonia.Base/Threading/DispatcherTimer.cs` 288〜312 行目。`DueTimeInMs = Now + interval`）と同じで、遅れを取り戻さない。どちらもタイマーで数えるので、時機より早く呼ぶことはない。フレームの時計で数えると、フレームの時刻が vblank の揺れで時機のわずか手前に来るので、早めの許しが要る。退けた形は `docs/design-decisions.md`
    - 改めた理由: 前の形（Issue #912）は、窓の時計の 1 つのタイマーで数えて UI スレッドへ送り、待つ間はフレームを回さなかった。Windows の `TimeProvider.System` のタイマーは OS のタイマーの刻み（既定 15.6 ms）に丸めるので、OS の最速の間隔 33 ms が 31 ms と 47 ms の間隔で交互に来て、表示では 16.7・33.3・50 ms に揺れた（`samples/Buttons` を NativeAOT で動かし、PresentMon で測った。オーナーが実機で引っかかりとして見た）。WPF と WinUI の `DispatcherTimer` も同じく粗いが、WinUI の既定の間隔は 250 ms なので目立たない
    - 費用: 押している間は、何も変わらないフレームもリフレッシュごとに回る（変わらないフレームは Present しない、§2.11）。押している間の割り当ては 0 のままである（下の「測ること」の 3）
  - **既定の遅れと間隔（Issue #996）:** OS のキーの繰り返しの設定から取る。WPF の形である（dotnet/wpf v11.0.0（`ae7ab9b`）の `src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/RepeatButton.cs` 48〜51・75〜78・153〜175 行目）。最初の繰り返しまでは `(SPI_GETKEYBOARDDELAY + 1) × 250` ms（設定の 0〜3 で 250〜1000 ms、159 行目）、以後の間隔は `SPI_GETKEYBOARDSPEED`（0〜31）を、整数の式 `(31 - speed) × (400 - 33) / 31 + 33` ms で 400〜33 ms に写したものである（174 行目。WPF は `1000/30` と書き、整数の割り算で 33 になる）。WPF は範囲の外の値を、遅れなら 0（250 ms）、速さなら 31（33 ms）として扱う（157〜158・172〜173 行目）。OS の 2 つの値の読み方は、下の S7 に書いたEnter を押し続けた時は OS の繰り返しに任せると決めたので（Issue #912）、ポインタでもキーでも同じ速さになる
  - **OS の設定:** 行 PL1 の OS の設定のオブジェクト（§6.0 の `IPlatformSettings`）に、この 2 つの値を足す（Issue #996）。読めない OS は 300 ms と 100 ms を使う（Avalonia の既定、`src/Avalonia.Controls/RepeatButton.cs` 15〜22 行目）。WinUI の既定（`RepeatButton.Delay` と `Interval` は 250 ms と 250 ms、learn.microsoft.com）は採らない
  - 問い 8 で決定: 値は `IPlatformSettings.KeyboardRepeat`（遅れと間隔の 2 つの `TimeSpan` の組 `KeyboardRepeat`。§6.0 の一覧に書いた）とし、変わった時の印 `PlatformSettingsChanges.KeyboardRepeat` を足す。印の値は 32 である。16 は、行 TH1 が足した `Appearance` が使っている（`src/XylemUI.Core/Platform/PlatformSettingsChanges.cs` 37 行目）。Windows は、今の `Win32PlatformSettings.ReadAgain` に 2 つの読みを足す。`ReadAgain` は、`WM_SETTINGCHANGE`・`WM_SYSCOLORCHANGE`・`WM_DWMCOLORIZATIONCOLORCHANGED` のたびに、`wParam` で絞らずにすべての設定を読み直す（`src/XylemUI.Platform.Windows/Win32PlatformSettings.cs` 100〜110 行目）。部品は押した時に値を読み、押している間に設定が変わっても次の押下から使う。部品が読むのは窓の木の値（`UiTree.KeyboardRepeat`）で、窓の核が Connect の時と、印 `KeyboardRepeat` の知らせの時に書く（ほかの設定と同じ形。実装の 2 つ目）。ヘッドレスは OS を読まず、`HeadlessOptions` の値（既定は 300 ms と 100 ms）を使う。`KeyboardRepeat` は internal の型なので、`HeadlessOptions.KeyboardRepeat` と、変えるための `HeadlessApp.SetKeyboardRepeat` も internal にする（Primitives のテストが `InternalsVisibleTo` で使う）
  - WPF との違い: WPF は、既定の遅れと間隔を `DependencyProperty` の静的な既定として、型を初めて使う時に 1 度だけ読む（上の `RepeatButton.cs` 50 行目の `FrameworkPropertyMetadata(GetKeyboardDelay())` と 77 行目の `GetKeyboardSpeed()`）。WPF の `SystemParameters` は、値を覚え、設定の変化で覚えを捨てるが（同じ版の `src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/SystemParameters.cs` 593〜615 行目の `KeyboardDelay`、5001 行目からの `InvalidateCache`）、依存プロパティの既定は初めの値のままである。XylemUI は押すたびに読むので、アプリの実行中に OS の設定を変えると、次の押下から新しい値になる。WPF ではアプリを起動し直すまで変わらない
  - `RepeatButtonOptions` の欄に値があれば、OS の設定より勝つ
- **トグルの状態（決定、Issue #912。残りの 1 つは問い 9 で決定）:** ToggleButton は `Signal<bool>` を両方向でつなぎ、3 つ目の状態は持たない（Checkbox が持つ）。押すと値を変えてからクリックを呼ぶ（Avalonia の順）。アプリが `isChecked` を書き換えた時には、クリックを呼ばない。値の変化はシグナルで見え、クリックは利用者の操作だけで呼ぶ。Avalonia の `IsCheckedChanged` は、どちらの変更でも出る（`ToggleSplitButton.cs` 88〜90 行目）が、XylemUI ではそれに当たるものはシグナルである。ToggleSplitButton の疑似状態 Checked は、親の節と、主の部分と、開く部分の 3 つに付ける（PR #1061 の 2 回目の問い 2、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7436323946 ）。WinUI の ToggleSplitButton の Checked の見た目の状態は、2 つの部分の背景をともに変え、Avalonia の Fluent のテンプレートも、`:checked` の時に 2 つのボタンの両方の色を変える。部分ごとに疑似状態があれば、テーマは部分ごとに色を選べる
- **DropDownButton と SplitButton（決定、Issue #912）:** 中身はメニューに限らず任意のポップアップ（§7.3 の `Popup`）である。開いている時にアンカーを押すと、閉じるだけで開き直さない（メニューバーの規則と同じ）。SplitButton は Tab で 1 回だけ止まり、主の操作は Enter と Space、ポップアップは F4・Alt+Down・Down で開く。F4 と Alt+Down は、離した時に働く Avalonia と違い、XylemUI の Select と同じく押した時に働く。ポインタでは、主の部分を押すと主の操作、開く部分（矢印）を押すと開閉である
  - 実装で決めたこと（PR #1061 の問い 1・2・4、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7435407296 ）: DropDownButton と SplitButton のポップアップは、外の押下をいつも取る（`PopupOptions` に何を渡しても `ConsumeOutsidePress = true` を重ねる）。取らないと、外の押下で閉じた後に同じ押下がボタンに届いて開き直す。SplitButton と ToggleSplitButton は、開く部分の中身を `arrow` で受ける（テーマが矢印を置く。WinUI と Avalonia のテンプレートの `SecondaryButton` も中身を持つ）。アプリが `isOpen` を書いて開いた時と、支援技術の Expand で開いた時は、押下で開いた時と同じくフォーカスを動かさない
- **SplitButton と ToggleSplitButton の a11y（決定、Issue #917・#918。親の名前と役は問い 10 で決定）:**
  - 開閉を持つ親の節の子に、主の操作のボタン（Invoke）を置く。AccessKit は開閉を持つ節に Invoke を付けない（`accesskit_consumer` 0.39.1 の `accesskit_consumer/src/node.rs` 661〜668 行目の `supports_expand_collapse` と 670〜685 行目の `is_invocable`）。上流が 1 つの節に両方を許したら、親の節に Invoke を付けて 1 つに戻す（行 AX2）
  - ToggleSplitButton の子は `toggled` を持つので、Invoke でなく Toggle になる。Avalonia の `ToggleSplitButtonAutomationPeer` は Toggle と ExpandCollapse を持ち、Invoke も継ぐ。XylemUI の 2 つの節でも Toggle と ExpandCollapse が UIA に出るので、主の操作は支援技術から呼べる
  - ToggleSplitButton では、フォーカスを持つ親の節も `toggled` を持つ（Checkable で、オンの間は Checked。Issue #1450）。親は Toggle と ExpandCollapse の両方を出し、値が変わると、フォーカスのある親で ToggleState の変化が出る。WinUI の `ToggleSplitButtonAutomationPeer` は、1 つの節に Toggle と ExpandCollapse を返し（microsoft-ui-xaml のコミット `3f2cbed9` の `controls/dev/SplitButton/ToggleSplitButtonAutomationPeer.cpp` 19〜28 行目）、`IsChecked` が変わるとその節で ToggleState の変化を出す（`controls/dev/SplitButton/ToggleSplitButton.cpp` 35〜51 行目）。Fluent の v8 の分割ボタンも、フォーカスを持つ外側の節と、中の主のボタンの両方に `aria-pressed` を付ける（fluentui のコミット `f9720c35` の `packages/react/src/components/Button/BaseButton.tsx` 251・633 行目）。子だけが状態を持っていた時は、スクリーンリーダーがフォーカスのある親を読むので、Space で変わった状態が読まれなかった（NVDA 2026.3.2 で確かめた、Issue #1450）。AccessKit は、Toggle と ExpandCollapse を 1 つの節に出せる（accesskit_consumer 0.39.1 の `accesskit_consumer/src/node.rs` 657〜668 行目、accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 576〜578 行目）。親の Toggle は AccessKit の Click として届く（同じファイルの 1336〜1338 行目）。部品は、それを親の節そのものへの数の無いクリックとして受け、値を変える。キーと押下は部分をクリックするので、どの入り口でも値は 1 回だけ変わる。親の節の上を指でクリックしても、何もしない。確かめ方: `XylemUI.Primitives.Tests` の `SplitButtonTests` が親の状態と親へのクリックを、`XylemUI.Desktop.Tests` の `UiaTests.Buttons.cs` が UIA の木、親への Toggle、Space の後に親で出る ToggleState の変化を確かめる
  - 親の節は、役 Button に開閉を付けたものにし、名前は主の部分の名前を取る。UIA の「SplitButton Control Type」のページの木では、親の名前は主のボタンの文字と同じである。実装は、親の節から主の部分を `LabelledBy` で指す（PR #1061 の 2 回目の問い 2、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7436323946 ）。Core の名前のたたみ（§4.4.1「名前のたたみ」）は役を持たない子孫だけを読み、主の部分は役 Button を持つので、たたみでは親に主の部分の文字が入らないからである。labelled-by は部品の名前とたたみより先に相手の文字を名前にするので（同じ所）、親の名前は主の部分の名前と同じになり、上の UIA の木の形と合う。親の説明（Description）には、下の「組み込みの文言」の 1 つを入れる
  - 2 つの節の並べ方と、ToggleSplitButton の Toggle と ExpandCollapse は、Narrator で確かめる（決定、下の S4）
  - **開閉の知らせとフォーカスの順（2026-12-06 にオーナーが決定、[Issue #996 のコメント 7459068582](https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7459068582)）:** Alt+Down で開いてフォーカスが開いた側に移る時は、先にフォーカスの移動を、その後で親の節の開閉（Expanded）を支援技術に知らせる。Esc で閉じてフォーカスが親の節に戻る時も、フォーカスが先で、Collapsed が後である。WinUI の形である。WinUI は、飛び出しの中にフォーカスを移してから Opened を出し（microsoft-ui-xaml のコミット `63a885f` の `dxaml/xcp/dxaml/lib/FlyoutBase_partial.cpp` 2298〜2317 行目）、SplitButton は Opened と Closed で開閉の変化を出す（`controls/dev/SplitButton/SplitButton.cpp` 252〜263 行目）。AccessKit は、1 つの更新の中では節の変化をフォーカスの移動より先に出す（accesskit_consumer 0.39.1 の `accesskit_consumer/src/tree.rs` 640〜672 行目）。そこで Windows の橋（`Win32Accessibility`）は、フォーカスが移り、同じ更新で節の開閉が変わる時、更新を 2 つに分ける。1 つ目はフォーカスの移動と、開閉が変わる前の節で、2 つ目は開閉が変わった節である。オーナーの Narrator での確かめ（2026-12-06）で、Alt+Down と Esc で展開と折りたたみが読まれなかったので、順を WinUI に合わせた。読み上げは、オーナーが WinUI 3 Gallery の SplitButton と比べて確かめる。確かめ方（`XylemUI.Desktop.Tests` の `UiaTests.Buttons.cs`）: UIA のクライアントが、Alt+Down の後に「Save as」へのフォーカス、その後に親の Expanded を聞き、Esc の後に親へのフォーカス、その後に Collapsed を聞くこと。.NET の UIA のクライアント（`System.Windows.Automation`）は、開閉の 1 つの変化を、同じ要素・同じ前の値で 2 回渡すので、テストは続けて同じものを 1 つとして数える。渡すのは AccessKit の 1 回である。`accesskit.dll` の取り込みの表の `UiaRaiseAutomationPropertyChangedEvent` と `UiaRaiseAutomationEvent` を数える仮の差し替え（コミットしない）で、Alt+Down でフォーカスの出来事 1 回の後に ExpandCollapseState（30070）の Collapsed から Expanded が 1 回、Esc でフォーカス 1 回の後に Expanded から Collapsed が 1 回だけ出ることを、2026-12-07 に確かめた
- **「フォーカスは取れるが Tab では止まらない」印（印を足すことは決定、Issue #860。名前と細部は問い 11 で決定）:**
  - 名前は `.TabStop(bool)` にする。Avalonia の `IsTabStop`、GPUI の `tab_stop` に当たり、Flutter は `FocusNode.skipTraversal` である。`.TabStop(false)` のノードは、押下と `Element.Focus()`（部品が自分の矢印のキーのハンドラで呼ぶものを含む）でフォーカスを取り、Tab と Shift+Tab の順（§7.1）と、その順で動かすメニューの上下キーでは飛ばされる。§7.1「K1 の決め方」の Tab の順の文に、この例外を書いた
  - SegmentedButton の中で Tab が止まる項目は、1 つを選ぶ設定では選ばれた項目（APG の radio group。選ばれた項目が無ければ最初の使える項目）、複数を選ぶ設定では最後にフォーカスした項目、無ければ最初の使える項目（APG の toolbar）である
  - 1 万個のノードの木で、Tab の時間を前後で測る（決定、Issue #860）
  - 実装で決めたこと（オーナーが決定、Issue #996 のコメント 7432082885）: メニューの上下キーは Tab の順で動かす（§13.1「Menu と Dialog」の項目）ので、`.TabStop(false)` のノードを飛ばす。矢印で `.TabStop(false)` のノードへ動かす部品（SegmentedButton や Toolbar の矢印）は、自分のハンドラで `Element.Focus()` を呼ぶ。`.TabStop(false)` のノードから押した Tab は、そのノードの順の位置から続きへ進む（§7.1）
- **使えないがフォーカスできる（問い 12 で決定）:** Core に `.FocusableWhenDisabled()` を足す。WinUI は `Control.AllowFocusWhenDisabled`、Fluent v9 は `disabledFocusable`（`Button.types.ts` 34〜41 行目）を持ち、Avalonia・Flutter・zed は持たない。テーマが写す Fluent が持つ。APG の menu は使えない項目にフォーカスできるとし、toolbar は使えないものにフォーカスできると役に立つことがある、と書くだけである（web で読んだ。PR #997 のレビューの読み）
  - 付けたノードは、Disabled の見た目と a11y の Disabled を持ち、フォーカスと Tab を受け、クリックとキーの操作のハンドラは呼ばない
  - フォーカスがこのノードにある時のキーは、Disabled でない祖先のハンドラへ届く。行 B12 の Calendar の格子が、矢印などの格子のキーを、使えない日のセルでなく格子のノードのハンドラで受けるためである（§13.1「日付と時刻の組」の「使えない日とフォーカス」）
  - §7「Disabled（K1b）」の「Disabled のノードはフォーカスできない」の隣に、この例外を書いた
  - 実装で決めたこと（オーナーが決定、Issue #996 のコメント 7432082885）: フォーカスを取るのは、自分の印で Disabled のときだけで、祖先の印で Disabled のときは取らない。Tab はこのノードの下の Disabled の部分木へ降りず、その部分木の子の上の押下は、このノードにフォーカスを渡す（§7「Disabled（K1b）」と §7.1）
- **キー（行の分け方と、表の「決定」の印の付いた行は決定、Issue #912。「問い」の印の付いた所は PR #997 の問い 13・15 で決定）:** 一点のキーはキーマップの行と動作に、押して離すキーは部品のハンドラにする（KM2 の規則）。キーは、ボタンの今のキーと同じく修飾キーの無いものだけを受ける（§7「ボタンのキー（K1b）」）。Shift などの付いたキーは部品が受けず、先へ流す（この「修飾キーの無いものだけ」を新しいキーにも当てることは問い 13 で決定）。例外は行 B2a の 2 つで、Checkbox の文字の + は Shift の付いたものも受け、ラジオの組と見本から選ぶは Ctrl + 矢印でフォーカスだけを動かす（下の「選ぶ組」の「キー」）

  | 部品 | キー | すること | 置き場所 |
  | --- | --- | --- | --- |
  | Button・ToggleButton・Switch | Enter・Space | 決定。§7「ボタンのキー（K1b）」のまま。ToggleButton と Switch は値を変えてからクリックを呼ぶ | 部品のハンドラ（今のまま） |
  | HyperlinkButton | Enter | 決定。§7「ボタンのキー（K1b）」の Enter のまま | 部品のハンドラ（今のまま） |
  | HyperlinkButton | Space | 問い 15 で決定。Button と同じく働く（下の「HyperlinkButton の Space」） | 部品のハンドラ |
  | RepeatButton | Space | 決定。Down で押し、繰り返しを始める。Up で止め、1 回も繰り返していなければ 1 回呼ぶ（Issue #1183、重ね押しは [PR #1721 でオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1721#issuecomment-7988471219)）。ポインタで押している間の Space は何もせず、Space で押している間のポインタの押下は遅れを始め直さない。先に押した方だけが効く。後から押した方は、離してもクリックにならず、先の押下と押した見た目を終わらせない。HoldButton も同じである | 部品のハンドラ |
  | RepeatButton | Enter | 決定。Down とその繰り返しごとに 1 回呼ぶ | 部品のハンドラ |
  | 長押しで働くボタン | Space | 決定。Down で進み始め、Up で、働く前なら 0 に戻る | 部品のハンドラ |
  | DropDownButton | Enter・Space | 決定。開閉する（ボタンのクリック）。キーで開いた時は、ポップアップの中の最初のフォーカスできるノードにフォーカスし、押下で開いた時はフォーカスを動かさない（問い 13 で決定。メニューバーの Enter・Space と、`SubmenuItem` の押下と同じ）。アプリが `isOpen` を書いた時と、支援技術の Expand で開いた時も動かさない（PR #1061 の問い 4、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7435407296 ） | 部品のハンドラ |
  | DropDownButton | Down・Up | 決定。押した時に開く。Down は最初の項目に、Up は最後の項目にフォーカスする（Up の行き先は問い 13 で決定。メニューバーの規則と同じ） | キーマップの行 |
  | SplitButton・ToggleSplitButton | Enter・Space | 決定。主の操作 | 部品のハンドラ |
  | SplitButton・ToggleSplitButton | F4・Alt+Down・Down | 決定。押した時に開く | キーマップの行 |
  | SegmentedButton | 左右と上下の矢印 | 決定。次と前の使える項目へ動く。問い 13 で決定: 端では反対の端へ回る。1 つを選ぶ設定では、動いた項目を選ぶ（APG の radio group）。複数を選ぶ設定では動くだけにする（APG の toolbar）。左右は右から左に書く向き（P03b）で入れ替える | キーマップの行 |
  | SegmentedButton（複数を選ぶ設定） | Space | 問い 13 で決定。その項目の選びを切り替える（APG の toolbar の中のトグルボタン）。押して離すキーなので、ほかのボタンの Space と同じく Up で働く | 部品のハンドラ |

  - SegmentedButton の区画の上の Enter は受けず、祖先へ渡す（PR #1061 の問い 5、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7435407296 ）。表は Space だけを挙げ、行 B2a のラジオとチェックボックスも Enter を受けずに既定のボタンへ渡す。APG のラジオグループのキーの表にも Enter は無い
  - 長押しで働くボタンの Enter は受けない（問い 14 で決定）。押し続けの判定には Down と Up の 2 つの時点が要り、Enter は Down とその繰り返しでクリックする今の形と合わないからである。Qt Quick のボタンは、固定の Enter や Space でなく、プラットフォームの `ButtonPressKeys` のヒントで押すキーを決める（qtdeclarative v6.12.1 の `src/quicktemplates/qquickabstractbutton.cpp` 256〜260 行目の `acceptKeyClick`、1278〜1310 行目の `keyPressEvent`・`keyReleaseEvent`）。ヒントの既定は Space と Select で（qtbase v6.12.1 の `src/gui/kernel/qplatformtheme.cpp` 699〜700 行目）、Windows のテーマ（`src/plugins/platforms/windows/qwindowstheme.cpp`）はこのヒントを返さない。Return と Enter を足すのは GNOME のテーマだけである（`src/gui/platform/unix/qgnometheme.cpp` 129〜131 行目）。Windows の Qt の `DelayButton` も Enter では押せない
  - **HyperlinkButton の Space（問い 15 で決定）:** APG の link は Enter だけを書き、Space を書かない（w3.org の APG の「Link」の頁）。WinUI と Avalonia の `HyperlinkButton` は Button の派生なので、Space でも働く（Avalonia の `HyperlinkButton.cs` は `Button` を継ぐ）。デスクトップの 2 つに合わせて、Space でも働かせる
- **HyperlinkButton の URI（行 PL2、Issue #1064 の Grill の問い 10 でオーナーが決定（[Grill の記録](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7437794232)、前提を直した後の確かめは[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438618960)））:** `navigateUri` を受ける多重定義は、押すと（ポインタのクリック、Enter と Space（下のキーの表）、アクセスキー、支援技術の Invoke のどれでも。どれも部品の 1 つのクリックのハンドラを通る）`onClick` を呼んでから、作る時に引いた `Launcher.Current`（§6.0「URI を開く口」。行 PL2 の名前は `UriLauncher.Current`）の `LaunchUriAsync(navigateUri)` を呼ぶ。順は Avalonia 12.1.4 と同じで、`HyperlinkButton.OnClick` は `base.OnClick()`（Click を上げる）の後に `Launcher.LaunchUriAsync` を呼ぶ（`src/Avalonia.Controls/HyperlinkButton.cs` 77〜93 行目）。WinUI も、`NavigateUri` を置けばハンドラ無しで既定のアプリで開く（Microsoft Learn の `HyperlinkButton.NavigateUri`）
  - 失敗: 結果は待たず、`false` でも部品は何もしない。結果を見たいアプリは、`onClick` の代わりに `Launcher.Current` を自分で呼ぶ。Avalonia は失敗すると何もせず（成功の時だけ `IsVisited` を立てる、同じファイルの 84〜91 行目）、GPUI の `ButtonLink` は `cx.open_url` を呼ぶだけで（zed v1.25.3 の `crates/ui/src/components/button/button_link.rs` 74 行目）、失敗はログに書かれる（`crates/gpui_windows/src/platform.rs` 786〜798 行目）。Flutter の url_launcher の `Link` は失敗を `FlutterError.reportError` に渡す（`lib/src/link.dart` 131〜141 行目）。XylemUI は部品の外に知らせる口を持たないので、Avalonia と GPUI の形にする
  - 押したことの印（Avalonia の `:visited`）は付けない（前提を直した後に、[Issue #1064 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438618960)でオーナーが決定）。WinUI の HyperlinkButton も持たない（Microsoft Learn の HyperlinkButton が宣言するプロパティは `NavigateUri` だけで、見た目の状態は `Normal`・`PointerOver`・`Pressed`・`Disabled` の 4 つ。microsoft-ui-xaml のコミット `8463f451` の `controls/dev/CommonStyles/HyperlinkButton_themeresources.xaml` 74・75・88・101 行目）
  - a11y: 役は Hyperlink のまま（下の表）、AccessKit の `accesskit_node_set_url` で URI を渡す。UIA には、Value のパターンの値として出る（§4.8「URI を開くリンク」）
- **アクセスキー（問い 16 で決定）:** 中身の `AccessText` が何をするかを部品ごとに決め、`ButtonHost` と同じ形の相手を部品ごとに登録する（§13.1「窓全体のアクセスキーの相手」）。ToggleButton と Switch は値を変える。SplitButton と ToggleSplitButton は主の操作をする。DropDownButton は開いて、ポップアップの最初の項目にフォーカスする（キーの表の Enter・Space で開いた時と同じ）。SegmentedButton は、1 つを選ぶ設定ではその項目を選んでフォーカスし、複数を選ぶ設定ではその項目の選びを切り替えてフォーカスする（Space と同じ）。HyperlinkButton と RepeatButton はクリックする（RepeatButton は 1 回呼ぶ）。長押しで働くボタンは、支援技術の Invoke と同じくすぐに働く
- **a11y の役と状態（役は決定、Issue #912。DropDownButton の扱いは問い 17 で決定）:**

  | 部品 | 役 | 状態とパターン |
  | --- | --- | --- |
  | Button | Button | Invoke |
  | RepeatButton | Button | Invoke。Invoke は `onRepeat` を 1 回呼ぶ（問い 27 で決定。アクセスキーと同じ） |
  | ToggleButton | Button | Checkable（問い 25）と Checked（AccessKit の `toggled`）。UIA は Toggle |
  | Switch | Switch | Checked。役の説明は「Toggle Switch」（下の「種類の名前」） |
  | 長押しで働くボタン | Button | Invoke はすぐに働く（決定）。`onActivated` を 1 回呼び、進み具合のシグナルは書かずに 0 のままにする（問い 27 で決定）。進み具合は a11y に出さない |
  | HyperlinkButton | Hyperlink | Invoke |
  | DropDownButton | Button | 開閉はポップアップのアンカーとして疑似状態 `Open` から読む（§4.4.1） |
  | SplitButton・ToggleSplitButton | 上の 2 つの節 | 親は開閉、子は Invoke か Toggle。ToggleSplitButton の子は Checkable を持つ（問い 25）。ToggleSplitButton の親も Checkable を持ち、開閉と Toggle を出す（Issue #1450）。親の役の説明は「Split Button」（下の「種類の名前」） |
  | SegmentedButton | 1 つを選び空を許さないなら RadioGroup と RadioButton（決定）で、位置と数も伝える（§4.4.1「メニューの項目とラジオボタン」）。複数を選ぶなら Toolbar と、Checkable と Checked を持つ Button（Checkable は問い 25）。1 つを選び空を許す設定も、Toolbar と同じ Button にする（問い 26 で決定。下の項） | — |

  - **選べる状態（問い 25 で決定）:** 役 Button の ToggleButton は、選ばれていない間、Toggle のパターンを持たない。今の Windows の a11y は、Checked も Mixed も無い節には、CheckBox・RadioButton・Switch・MenuItemCheckBox・MenuItemRadio の役でだけ toggled を書く（`src/XylemUI.Platform.Windows/Win32Accessibility.cs` 714〜734 行目）。AccessKit の `is_invocable` は、toggled も開閉も選択も無い節を Invoke にする（`accesskit_consumer` 0.39.1 の `accesskit_consumer/src/node.rs` 670〜685 行目）。そのため、選ばれていない ToggleButton は Invoke の Button として出て、選ばれると Toggle に変わる。Narrator は、最初のクリックまで「Bold, button」と読み、その後「toggle button, on」と読むことになる（PR #997 のレビューの場面。Narrator では確かめていない）。ToggleSplitButton の子と、複数を選ぶ SegmentedButton の Button も同じである
    - 公開の `SemanticsStates.Checkable`（2048）を足す。Checkable を持つ節は、Checked が無ければ toggled を false で書く。Checked と Mixed の書き方は変えない。`Expandable` と `Expanded` が、開閉を持つかと開いているかを 2 つのビットに分けたのと同じ形である（§4.4.1「2 つのビットの開閉」）。内部の `AccessibilityStates`（`uint`）にも 1 ビットを足す。公開にするのは、アプリが `.Accessible` で役 Button の切り替えボタンを作る時にも、同じ穴があるからである。§4.4.1「AX1 で足す形」の「公開の列挙型を行ごとに足さない」の例外になるので、その理由を §4.4.1「行の例外」に書いた（PR #997 のレビューの任意 1 を受け、PR #1003 で足した）
    - 採らない案: Win32 の写しで、役 Button の節にいつも toggled を書く形（ふつうの Button が Toggle になる）。ToggleButton に新しい役を足す形（AccessKit に ToggleButton の役は無く、`toggled` を持つ Button が UIA の Toggle になる。行 B1 の文の「Grill の後に読んで確かめたこと」）
    - 確かめ方: a11y の木のテストで、選ばれていない ToggleButton が toggled を false で持ち、Invoke を持たないこと。Narrator では S4 で確かめる
  - **1 つを選び空を許す SegmentedButton の役（問い 26 で決定）:** RadioButton は、選んだものを押しても選びが外れない部品の役である。`AllowEmpty` の 1 つを選ぶ設定は、押して選びを外せるので、ラジオの意味に合わない。この設定は、複数を選ぶ設定と同じ Toolbar と、Checkable と Checked を持つ Button にする。矢印と Tab の止まり方は、1 つを選ぶ設定のまま（動いた項目を選ぶ。Tab は選ばれた項目に止まる）にする

  - DropDownButton は、アンカーとして開閉を持つので、AccessKit の `is_invocable` が Invoke を外し、UIA には ExpandCollapse だけが出る（`accesskit_consumer/src/node.rs` 670〜685 行目）。WinUI の DropDownButton は Button の peer を継ぐので Invoke も持つ。主の操作が開閉なので、このまま受ける（問い 17 で決定）。上流への頼みは、SplitButton と同じ issue にまとめる（行 AX2）
  - 調べ物は `has_popup` を DropDownButton に付ける形を書いたが、Core の `SemanticsStates` には has_popup に当たる状態が無い。AccessKit の Windows の adapter は、`has_popup` を AriaProperties の `haspopup` の文字に書き（`.repos/accesskit` の `adapters/windows/src/node.rs` 485〜498 行目）、ExpandCollapse を付ける理由の 1 つにする（`accesskit_consumer/src/node.rs` 661〜668 行目の `supports_expand_collapse`）。DropDownButton は、アンカーの開閉ですでに ExpandCollapse を持つので、足して Windows で増えるのは `haspopup` の文字だけである。足さない（問い 17 で決定）。後の行に送るのではなく採らない案で、理由を `docs/design-decisions.md`「ボタン（行 B1）」に書いた
  - アイコンだけのボタンの名前は、上の「中身」の `label` である
  - **種類の名前（2026-12-06 にオーナーが決定。Switch は Issue #996 の (A)、SplitButton は問 11 の (a)、[Issue #996 のコメント 7457314206](https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7457314206)）:** Switch の節と、SplitButton・ToggleSplitButton の親の節に、役の説明（行 B2a の `UiTree.SetAccessibilityRoleDescription`、§13.1「選ぶ組」の「評価」）を書く。英語は「Toggle Switch」と「Split Button」、日本語は「トグル スイッチ」と「分割ボタン」で、行 LC4 の辞書（`PrimitiveStrings` の `switchRoleDescription` と `splitButtonRoleDescription`）に足す。役は Switch と Button のままである。AccessKit の Windows の adapter は、LocalizedControlType を役の説明からしか出さず（accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 267〜271 行目）、Switch の役は UIA の Button と ARIA の役 `switch` に写す（同じファイルの 370 行目）。Narrator は ARIA の役を読まないので、オーナーの Narrator の確かめ（2026-12-06）で Switch は「ボタン」と読まれた。WinUI は、`ToggleSwitchAutomationPeer` が ControlType の Button に種類の名前 `UIA_AP_TOGGLESWITCH` を付け（microsoft-ui-xaml のコミット `63a885f` の `dxaml/xcp/dxaml/lib/ToggleSwitchAutomationPeer_Partial.cpp` 89〜101 行目）、`SplitButtonAutomationPeer` と `ToggleSplitButtonAutomationPeer` は ControlType の SplitButton を返す（`controls/dev/SplitButton/SplitButtonAutomationPeer.cpp` と `ToggleSplitButtonAutomationPeer.cpp` の 35〜37 行目）。Narrator はそれぞれ「トグル スイッチ」「分割ボタン」と読む。DropDownButton・RepeatButton・ToggleButton は WinUI でも Button で、HyperlinkButton は Hyperlink なので、XylemUI の読みと同じである。確かめ方（`XylemUI.Desktop.Tests` の `UiaTests.Buttons.cs`）: UIA の LocalizedControlType が、Switch で「Toggle Switch」、SplitButton と ToggleSplitButton の親で「Split Button」になること（英語の窓）と、日本語の窓でそれぞれ「トグル スイッチ」「分割ボタン」になること。NVDA はこの種類の名前を読まず、Narrator だけが読む。オーナーの判断（2026-12-20、[Issue #996 のコメント 7885810570](https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7885810570)）で、この 2 つの言語の UIA のテストを、Narrator での確かめの代わりの根拠とした
- **組み込みの文言（行 LC4 の辞書に足すことは決定、Issue #910。中身は問い 18 で決定）:** `PrimitiveStrings` に足すのは 1 つで、SplitButton・ToggleSplitButton・DropDownButton の開く部分の説明である。英語は Flutter の `MaterialLocalizations.showMenuTooltip`（"Show menu"、web で読んだ）を、同じ意味の文として取る。SplitButton と ToggleSplitButton は親の節の説明に入れ、名前は主の部分から取る（上の「SplitButton と ToggleSplitButton の a11y」）。DropDownButton は節の全体が開く部分なので、その節の説明に入れる。Flutter の PopupMenuButton も、この文を既定のツールチップに使う（Flutter 3.47.8 の `packages/flutter/lib/src/material/popup_menu.dart` 1752・1784 行目）。アプリが `.Accessible` で説明を渡せば、アプリの説明が勝つ。説明は窓の言語に従う。WinUI の SplitButton は、2 つ目の部分（テンプレートの `SecondaryButton`）の名前を、資源のキー `SplitButtonSecondaryButtonName` から読む。英語は "More Options"、日本語は「その他のオプション」である（S3。microsoft-ui-xaml のコミット `63a885f` の `controls/dev/SplitButton/Strings/en-us/Resources.resw` 120〜123 行目と、`Strings/ja-JP/Resources.resw` の同じキー。`controls/dev/SplitButton/SplitButton.cpp` 47〜51 行目で `AutomationProperties.SetName` に渡す）。ただし、テンプレートはその部分を `AutomationProperties.AccessibilityView="Raw"` にしている（`controls/dev/SplitButton/SplitButton.xaml` 228 行目）ので、UIA の Control と Content のビューには出ない。UIA に出るのは、Invoke と ExpandCollapse の両方を持つ親の節である（`SplitButtonAutomationPeer.cpp` 19〜28 行目）。XylemUI の英語は、問い 18 のとおり Flutter の "Show menu" である。行 B1 の 4 本目（PR #1061）は説明を付けず、行 LC4 の辞書（Issue #1058）が足すとした（PR #1061 の問い 3、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7435407296 ）。LC4 は部品ごとの文言を行 B1〜B12 に残したので、行 B1 の 8 本目が `PrimitiveStrings.ShowMenuTooltip`（ARB の鍵 `showMenuTooltip`、Flutter の material の訳を取り込む）として足した。長押しで働くボタンの「押し続けて〜」の案内は、上流に対応する文が無いので持たず、アプリの文に任せる
- **focus-visible の残りの 2 つ（問い 19 で決定。外側の線は §13.2 の決まった文を改めた）:** §13.2「TH1 のボタンの値」は、Fluent の focus-visible（`useButtonStyles.styles.ts` 105〜114 行目）のうち残りの 2 つ、枠の内側の 1 px の影と外側の 2 px の透明な `outline` を、行 B1 が足すと書いた（PR #950 のレビュー）
  - 内側の 1 px（枠と同じ色）は足す。`PaintStyle` に、レイアウトを変えない内側の輪（色と幅）の欄を足す。§11.6 の Invariant 14（疑似状態の変化はレイアウトを無効化しない）は保たれる。`PaintStyle` の上限 104 バイト（`tests/XylemUI.Core.Tests/WindowInputTests.cs` 741 行目）の内に収まるかを測る
  - 外側 2 px の透明な `outline` は、足さない。Fluent の Web がこれを置くのは、forced-colors のブラウザが透明の線を見える色で描くためである。XylemUI のハイコントラストは、`colorStrokeFocus2` を OS の `Highlight` に当てたトークンで描き、透明の線を色に変える仕組みを持たない。どのテーマでも何も描かない線なので、Core の `outline` は要らない。理由を `docs/design-decisions.md`「ボタン（行 B1）」に書き、§13.2「TH1 のボタンの値」の文を直した
- **ハイコントラストの上書き（問い 20 で決定）:** Fluent の Web のボタンの forced-colors の上書き 5 つを写す。base（83〜101 行目）はホバーと押した時に背景を `HighlightText`、枠と文字を `Highlight` にする。primary（168〜185 行目）は平常で背景 `Highlight`、文字 `HighlightText` にし、ホバーで入れ替える。subtle（225〜240 行目）と transparent（271〜280 行目）はホバーの文字を `Highlight` にする。disabled（373〜405 行目）は `ButtonFace` の上に `GrayText` である（S6 で `1f59fc2` を数え直した。base の 83〜101 行目は媒体の問い合わせの閉じ括弧までで、disabled の 373〜405 行目は `highContrast` の 371〜406 行目の中にある。§13.2 が TH1 で書いた 83〜100・371〜405 行目も同じ所を指す）。TH1 のトークンのままでは、`Primary` のホバーが `Highlight` の上の `ButtonText` になり、平常と見分けにくい。写し方は、`ButtonLooks` の `HighContrast` の時だけの値にし、`FluentColors` の欄（OS の 8 色）から引く。トークンの道具は変えない。**ホバーと押した時（PR #1072 のレビューの必須 1）:** base のホバーと押した時の上書き（背景 `HighlightText`、枠と文字 `Highlight`、`forcedColorAdjust: none`）は、媒体の問い合わせの規則が見た目の種類の規則の後に来るので、outline と subtle の背景と枠にも勝つ。transparent の上書き（271〜280 行目）は背景を透明にするが、XylemUI では base と同じ `HighlightText` にする。チェックした transparent のボタンの `Highlight` の上に、ホバーの文字の `Highlight` が来ないようにするためである。WinUI のハイコントラストの Button と SubtleButton も、ホバーと押下は `SystemColorHighlightTextColor` の背景に `SystemColorHighlightColor` の枠と文字である（`Button_themeresources.xaml`）。前は outline・subtle・transparent がトークンの背景 `Highlight` を残し、その上に文字の `Highlight` を描いていた。開いた見た目は、ハイコントラストでは checked と同じ `Highlight` の上の `HighlightText` にする（開いた見た目は selected のトークンを使い、ハイコントラストではその組になる。outline は文字だけを書くので、透明な背景の上に `HighlightText` を描いていた）。Windows 11 の 4 つのコントラストのテーマで、どの見た目の種類とハイパーリンクのボタンの、どの状態の組（平常、ホバー、押下、focus-visible、無効、それぞれの checked、開いた時）でも、文字と背景が 4.5:1 以上あることを `FluentButtonContrastTests` で確かめる。明と暗では、WCAG 2.2 の 1.4.3 が除く無効の状態のほかを同じく確かめる
- **`ButtonStyle` に足す欄（問い 21 で決定）:** `Checked`（`PaintStyle?`、ToggleButton と SegmentedButton）と `IconColor`（`Color?`）だけを足す。余白と大きさの欄は足さない。Flutter の `ButtonStyle` は padding と size を持つが、XylemUI ではレイアウトの値を部品の Effect が書くので、アプリは `ButtonSize` で選ぶ。ToggleButton などの部品ごとに record を分けず、`ButtonStyle` を共有する
- **Fluent の部品の見た目（行 B1 の 5 本目の問い 1〜5。2026-12-05 にオーナーが推奨のとおりに決定。問い、推奨、採らない案、オーナーの答えは PR #1072 のコメント、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）:** Fluent v9（`1f59fc2`）を、テーマの別名のトークンで読んで写す。採らなかった案は `docs/design-decisions.md`「ボタン（行 B1）」に書いた
  - **Switch（問い 1）:** Fluent v9 の Switch の形で、溝とつまみで描く（`react-switch` の `useSwitchStyles.styles.ts`）。溝は 40×20（Small は 32×16）、枠は 1 px、端は丸い。つまみは字形 CircleFilled（`FluentIcons.Circle20Filled`）を、溝の高さから 2 を引いた大きさ（18 と 14）で描く。Fluent も、つまみを字形で描き、字の大きさを溝の高さ − 2 にする。切った時は左、入れた時は右に置き、右へ動く量は溝の幅 − つまみ − 2 である。切った時は枠とつまみが `colorNeutralStrokeAccessible`（ホバーと押した時はその Hover と Pressed）、入れた時は背景が `colorCompoundBrandBackground`（Hover と Pressed）で、つまみが `colorNeutralForegroundInverted` である。使えない時は `colorNeutralStrokeDisabled` と `colorNeutralForegroundDisabled`（入れた時は背景 `colorNeutralBackgroundDisabled`）、ハイコントラストでは入れた時が `Highlight` の上の `Canvas` である。溝の外側に `spacingHorizontalS` の余白、ラベルは溝の後ろで、余白は `spacingHorizontalS`、左だけ `spacingHorizontalXS`、文字は `Body1` である。フォーカスの輪は、Fluent の focus-within の outline に当たり、部品全体の内側に 2 px で描く。引数は `style` と `size`（Medium・Small）だけである。`ButtonStyle` の欄は、切った時の `Background`・`Border`、入れた時の `Checked`、つまみの `IconColor`、溝の Hovered・Pressed・Disabled に当てる
  - **HyperlinkButton（問い 2）:** WinUI 3 と Avalonia の HyperlinkButton の形で、下線を引かない。余白と大きさは Button と同じで、背景は透明、ホバーで `colorSubtleBackgroundHover`（押した時は Pressed）を塗る。文字は `colorBrandForegroundLink`、ホバーで `…LinkHover`、押した時に `…LinkPressed` である。枠はどのテーマでも描かない。WinUI の `HyperlinkButtonBorderBrush` は、ハイコントラストを含むどのテーマでも透明である（`HyperlinkButton_themeresources.xaml`）。Avalonia の HyperlinkButton にも枠は無い。`colorTransparentStroke` は、ハイコントラストで `WindowText` になり、リンクを箱で囲んでいた（PR #1072 のレビューの任意 5）。ハイコントラストのホバーと押した時は、背景を透明のままにし、文字は `LinkText`（`Hotlight`）のままにする。WinUI のハイコントラストの HyperlinkButton も、ホバーと押下の背景は透明である（同じファイル）。subtle のホバーの `Highlight` を塗ると、その上の `LinkText` が読めない
  - **SegmentedButton（問い 3）:** 区画を ButtonGroup と同じくつなぐ（内側の角は四角、間の枠は 1 本）。選んだ区画は Fluent v9 の ToggleButton の checked の見た目にし、チェックの字形は置かない
  - **部分の見た目（問い 4）:** SplitButton・ToggleSplitButton の 2 つの部分と SegmentedButton の区画は、Primitives の internal の多重定義が部分のノードをテーマに渡し、テーマがそれぞれに Button の見た目を書く。主の部分は左、開く部分は右の角だけを丸め、開く部分の左の枠を 0 にする（Fluent の `useSplitButtonStyles.styles.ts` の menu button の `borderLeftWidth: 0`）。開く部分の最小の幅は 24 である（同じファイルの `MIN_TARGET_SIZE`）。Primary の主の部分は、右の枠の所に `colorNeutralStrokeOnBrand` の線を描く関数で引く。フォーカスは根が持つので、根に 2 px の内側の輪を置き、2 つの部分の上に描く（上の §2.13「内側の輪」）。Primitives の internal を Theme.Fluent に見せる形は §2.9.1「今の形」に書いた
  - **辺ごとの枠と角丸（問い 5）:** つなぐ所の角と枠は、Core の公開の `CornerRadius(CornerRadii)` と `Border(BorderWidths, Paint)` で書く（§2.13「辺ごとの枠と余白、角ごとの角丸」）
  - **長押しで働くボタンの進み具合（PR #1072 のレビューの必須 2。2026-12-05 にオーナーが推奨の案 (B) に決定、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439111984。決定は、枠の内側の下の端の高さ 2 px の棒、色、左から伸ばしてボタンの角丸に沿わせることまでで、両端の丸みと空ける幅は実装の判断である）:** 面を塗る帯ではなく、Fluent v9 の ProgressBar の medium の棒（`react-progress` の `useProgressBarStyles.styles.ts` の `barThicknessValues.medium`、2 px）を、枠の内側の下の端に、左から伸ばして描く。両端は丸く、ボタンの角丸の内側の半径だけ左右を空ける。どの大きさでも下の余白（3、5、8 px）の中に収まるので、ラベルにもアイコンにも重ならない。色は `colorBrandBackground` で、ハイコントラストでは `Highlight` である（同じファイルの 55〜56 行目の forced-colors）。面がブランドの色の Primary でだけ、線を `colorNeutralForegroundOnBrand`（ハイコントラストでは `HighlightText`）で塗る。Primary の面も `colorBrandBackground` なので、同じ色の線は見えないからである。Fluent v9 も、ブランドの色の面に重ねる物を OnBrand のトークンで描く（Primary の文字、分割ボタンの区切りの `colorNeutralStrokeOnBrand`）（行 B1 の 5 本目の問い 7。2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439858559）。前の形は面の全体を左から塗る帯で、帯の上のラベルが、明るい色で約 2.6:1、ハイコントラストで約 1.3:1 になった。この部品の元の Qt の DelayButton は、スタイルで扱いが分かれる（qtdeclarative v6.8.0 の `src/quickcontrols/*/DelayButton.qml`）。Basic と Fusion は同じ文字を 2 回、帯の上を `brightText` で切り抜いて描き、Material は下の端に 4 px の棒を描き、Universal は面を塗って文字の色を変えない。2 色の切り抜きは、任意の Element の部分木を切り抜いて色を替えて 2 回描く仕組みが Core に要るので採らず、Material の形を Fluent の棒の太さで写した。棒は 2 つの描く関数を Effect が入れ替えて描き直すので、押している間のフレームは割り当てない（「測ること」の 3）
  - **Fluent と違う所（行 B1 の 5 本目で残した）:** 次の 5 つは写していない。Primary の focus-visible が 1 px の輪の内側に重ねる 2 px の `colorNeutralForegroundOnBrand` の輪（`useButtonStyles.styles.ts` の primary の focus）。大きさごとのフォーカスの角丸（small と large の `borderRadius`）。Outline の checked と開いた時の太い枠（`strokeWidthThicker`）。CompoundButton の副題の文字とアイコンの色、Switch のつまみの根のホバーは、行 B1 の時は子の色を親の疑似状態で変える口が無く、写していなかった。行 P02d5 の `StateGroup` で写した（問い 19、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)。値と上流の行は §2.13「親の状態に従う子の見た目」の「使う所」。アイコンの色は、前にここに書いた「ホバーの `colorBrandForeground1`」ではなく、Subtle の `colorNeutralForeground2BrandHover` である）。DropDownButton は、開いている間にホバーしても開いた見た目のままである（Core の重ね順で Open は Hovered の上）。Fluent はホバーの見た目を出す。SplitButton の使えない時の線の色（`colorNeutralStrokeDisabled` の主の部分の右の枠）
- **長押しで働くボタン（形は決定、Issue #912。判定は Issue #996 でオーナーが決定）:** Qt の `DelayButton` の形である。押している間、進み具合 0〜1 のシグナルを書き、1 になったら `onActivated` を呼び、途中で離すと 0 に戻る。支援技術からの Invoke は、待たずにすぐに働く（Issue #912）
  - **判定（Issue #996）:** 部品が自分の `HoldButtonOptions.Delay`（既定 3000 ms）を、窓の時計（`TimeProvider`）で数える。3000 ms は Qt の `DelayButton.delay` の文書の既定で、qtdeclarative v6.12.1 の `src/quicktemplates/qquickdelaybutton.cpp` 136〜141 行目の文書の注釈も 3000 ms と書く。ただし、同じファイルの 58 行目のコードの既定は 300 ms で、文書と食い違う（S1〜S7 を読んだ PR #1038 で見つけた）。2026-12-05 にオーナーが、3000 ms のままにし、出どころを Qt の文書の既定とすると決めた（Issue #996 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7430478673）。300 ms はクリックとほとんど区別がつかず、取り消せない操作を確かめるという部品の目的に合わないからである。Grill の 7 巡目は Core の長押しの判定（`WindowInput.DragDrop.cs` 17 行目の 500 ms）にそろえると決めていたが、その判定はドラッグの元の上のタッチとペンだけに働く手振りの閾値で、マウスと Space でも押し続けるこの部品とは意味が違うので、Issue #996 で改めた
  - **働く時機もフレームで決める（2026-12-06 にオーナーが決定、[Issue #996 のコメント 7457314206](https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7457314206)）:** 押している間、ボタンは窓のアニメーションの一覧（§2.14「フレームの時計」）に入り、フレームごとにその時刻で押した時からの経過を読む。遅れに届かないフレームは進み具合を書き、届いた最初のフレームは進み具合を 1 にして `onActivated` を 1 回呼び、一覧から外れる。タイマーと、UI スレッドへ送る仕組み（`SynchronizationContext.Post` と押下ごとの番号）は持たない。前の形は遅れをタイマーで待ったので、上の RepeatButton と同じく OS のタイマーの刻み（既定 15.6 ms）に丸められ、進み具合が 1 になったフレームより最大 1 刻み遅れて働いた（RepeatButton の「フレームの時計」の後に、同じ種類の問題として見つけた）。確かめ方（`XylemUI.Primitives.Tests`、`TestTime`）: 遅れ 100 ms のボタンを 16 ms のフレームで押し続けると、96 ms までのフレームでは働かず、112 ms のフレームで進み具合が 1 になって 1 回働くこと。押している間にタイマーを 1 つも置かないこと
  - **Tooltip（Issue #996）:** Tooltip と判定を分け合わない。部品は、自分が押されている間、自分の Tooltip を出さない。同じアンカーの Tooltip は、タッチとペンの長押しの 500 ms で出るので（§13.1 の Tooltip の「フォーカスとタッチ」）、長押しで働くボタンの押下では Tooltip の長押しの判定を始めない
  - **Tooltip の仕組み（問い 28 で決定）:** 今の `Tooltip` は、アンカーに `.On` で付けた独立のハンドラで動き、タッチとペンの Down で 500 ms の待ちを始める（`src/XylemUI.Primitives/Tooltip.cs` 60〜73・204〜213 行目）。決定のとおりに止めるには、Tooltip が、押下が長押しで働くボタンのものかを知る必要がある。窓ごとの表で知らせる
    - 長押しで働くボタンは、窓ごとの表（Primitives の内部。アクセスキーの相手の表 `AccessKeyRegistry.Hosts` と同じく、`UiTree` ごとの `Dictionary<NodeHandle, …>`。`src/XylemUI.Primitives/AccessText.cs` 78〜83 行目）に、自分のノードと押されているかの印を登録し、Scope の後始末で外す
    - Tooltip の Down は、タッチかペンの押下なら、押下の的（`PointerEvent.Target`）から自分のアンカーまでのノードを表で引き、長押しで働くボタンがあれば、長押しの待ちを始めない。どの押下でも Tooltip を隠すことは今のまま（`Down` の `Hide`）である。アンカーの祖先に付けた Tooltip も、子のボタンの押下では待ちを始めない
    - Tooltip は、出す前（ホバーの待ちの終わり、続けて移った時のすぐの表示、長押しの待ちの終わり）に、アンカーが押されている長押しで働くボタンかを表で引き、そうなら出さない。Space を押している間に、ポインタがボタンの上に来た時のためである。引くのはアンカー自身だけで、ホバーしているノードからアンカーまでは引かない。祖先に付けた Tooltip は、Space で子のボタンを押したままポインタを動かして入った時には出る。押下を始めた時に Tooltip は隠れ、マウスの押下では待ちも止まるので、出るのはこの場合だけである（実装の 3 つ目の PR #1055 の問い 2 でオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1055#issuecomment-7434073347）
    - 長押しで働くボタンを Space で押した時も、出ている自分の Tooltip を隠す。ポインタの押下では Tooltip の Down が隠すが、Space では隠すものが無く、上の「押している間は、自分の Tooltip を出さない」に合わない（PR #1055 のレビューの任意 7）。ボタンは押し始めに窓の Tooltip の表を引き、自分をアンカーにする Tooltip が出ていれば隠す
    - 費用: 表を引くのは、タッチとペンの Down で木の深さの分、Tooltip を出す前に 1 回で、割り当ては無い。表への登録はボタンを作る時だけである
    - 採らない案: ボタンの Down で `StopPropagation` を呼ぶ形。同じノードの後のハンドラも止まるので（`src/XylemUI.Core/Input/WindowInput.cs` 1216〜1219・1261〜1264 行目の形）、Tooltip を隠す処理も、祖先の押下のハンドラも止まる
    - 確かめ方（`XylemUI.Primitives.Tests`、`TestTime`）: `.Tooltip` を付けた長押しで働くボタンをタッチで押し続けると、500 ms で Tooltip が出ず、3000 ms で `onActivated` が呼ばれること。ペンでも同じこと。マウスで Tooltip を出してからボタンを押すと Tooltip が隠れること。ポインタがボタンの上にある間に Space を押し続けると、400 ms で Tooltip が出ないこと。祖先に付けた Tooltip が、ボタンのタッチの長押しでは出ず、祖先のほかの所の長押しでは出ること
  - 問い 22 で決定: 押すのは、左ボタン、タッチ、ペン、Space である。進み具合は押した時刻からの経過を `Delay` で割った値で、押している間はフレームごとに書く（§2.14 の動きと同じく、押している間だけフレームを回す）。1 になったら `onActivated` を 1 回だけ呼び、離すまで 1 のまま、離すと 0 に戻る。Qt の `DelayButton` は働くと checked になるが（qtdeclarative v6.12.1 の `src/quicktemplates/qquickdelaybutton.cpp` 132 行目の `setCheckable(true)` と、221〜225 行目の `nextCheckState`）、XylemUI の部品は押している間だけの状態にし、値を残したいアプリは ToggleButton を使う。タッチとペンの押下が §7「タッチとペンのドラッグ」の閾値（18 論理画素）を超えて動いたら、囲むスクロールの箱が取り、部品は 0 に戻る。ドラッグの元の中に置いた時は、§7 の規則どおり中の部品（このボタン）が勝つ。ポインタが働く前に外に出たら、押下を離した時と同じく 0 に戻す。Qt Quick も、ポインタが外に出ると押下を離し（qtdeclarative v6.12.1 の `src/quicktemplates/qquickabstractbutton.cpp` 169〜181 行目の `handleMove` は `setPressed(keepPressed || contains(point))`）、`DelayButton` は押下の変化で進みを 0 へ戻し始める（`qquickdelaybutton.cpp` 211〜214 行目）。Qt は戻りも動きで見せ（Basic の `src/quickcontrols/basic/DelayButton.qml` 20〜24 行目は、戻りを `delay × 0.3 × progress` の時間で動かす）、離す前にポインタが戻れば押下も戻って進みを続ける。XylemUI は外に出た時を離した時と同じに扱う（問い 22）
  - 問い 23 で決定: テーマは進み具合を、ノードの描く関数（`.Draw`）で描き、レイアウトを変えない。描く形は、問い 23 の「背景の上に左から進み具合の幅だけ塗る帯」を、PR #1072 のレビューの後にオーナーが下の端の 2 px の棒に改めた（上の「Fluent の部品の見た目」の「長押しで働くボタンの進み具合」）
- **測ること（設計の PR と実装の PR。`bench` の規則のとおり、NativeAOT の Release で交互に 3 回以上、各側の最良）:**
  1. `OnActionsOf<T>` を公開する前後の NativeAOT の sample の大きさ（ILC の map。決定、Issue #912）
  2. キーマップの行を足す前後の `input` と `keymap` の時間（決定、Issue #912）
  3. RepeatButton と長押しで働くボタンを押している間のフレームの割り当て 0（窓の総数で読む。RepeatButton は決定、Issue #912）
  4. 1 万個のノードの木の Tab の時間（`.TabStop` の前後。決定、Issue #860）
  5. `UiNode`・`PseudoStyles`・`PaintStyle` の大きさ（Checked と内側の輪の後。ノードの大きさは決定、Issue #860）
  6. 1,000 個の `Fluent.Button`・`ToggleButton`・`SplitButton` を作る時間と割り当てと、生きている Scope（`theme-follow` の場面を広げる）
  7. ホバーのフレームの時間と割り当て 0（Checked のビットの前後。決定、Issue #860）
  8. 密度の切り替えは、行 B1 では測らない。ボタンは `Compact` でも余白と大きさを変えず、アイコンだけのボタンの正方形の欄も 2 つの密度で同じ値なので（問い 5 と 2026-12-05 の決定）、切り替えでボタンの値は入れ替わらない。密度の切り替えの費用は、§13.2 の `theme-follow` の場面が測る
  9. SegmentedButton の矢印のフレームの割り当て 0
- **残っていること（実装の前に読んで確かめる）:**
  - S1（読んだ）: WinUI の Compact の辞書はボタンの値を持たず、WinUI のボタンは Compact でも標準と同じ大きさである。値と行は上の「Compact の値」。これを受けて、ボタンを Compact で変えないと決めた（2026-12-05）
  - S2（読んだ）: WinUI の `RepeatButton` は、ポインタが外に出ると繰り返しを止め、押したまま戻ると `Delay` から始め直す。WPF と Qt Quick も外では繰り返さず、続けるのは Avalonia だけだった。これを受けて、2026-12-06 にオーナーが WinUI の形に改めた（行と理由は上の「RepeatButton」の「ポインタが外に出た時」）
  - S3（読んだ）: キーは `SplitButtonSecondaryButtonName`、英語は "More Options"。その部分は UIA の Raw のビューにだけ出る。行は上の「組み込みの文言」
  - S4（行 B1 の 6 本目）: 本物の UIA のクライアント（`tests/XylemUI.Desktop.Tests/UiaTests.Buttons.cs`）で、行 B1 の部品の木を確かめた。SplitButton と ToggleSplitButton は、ExpandCollapse を持ち Invoke を持たない親の Button の下に、主の部分の Button が 1 つだけあり（名前は親と同じ）、開く部分は木に無い。主の部分は SplitButton で Invoke、ToggleSplitButton で Toggle を持つ。ToggleSplitButton の親も、開閉に加えて Toggle を持つ（Issue #1450）。UIA から送った Invoke・Toggle・Expand・Collapse は部品に届き、値と開閉が変わる。ほかの部品の役・名前・パターンも、上の「a11y の役と状態」の表のとおりである。Narrator での読み上げと操作は、`samples/Buttons` でオーナーが実機で確かめる（`.cursor/rules/testing.mdc` の「スクリーンリーダーで確かめる」。行 B1 の文の残りの 1）。読み上げと操作は NVDA のテスト `SampleSpeechTests.Buttons_WalkedWithTheKeys_ReadsTheRolesAndStates`（`tests/XylemUI.ScreenReader.Tests`）が日本語と英語で確かめ、NVDA が読まない種類の名前は上の「種類の名前」の UIA のテストが確かめる（2026-12-20 のオーナーの判断）
  - S5: `IsAttached` と `RouteWatched` を 1 バイトにまとめた時に、`UiNode` が 592 のままか、ルートを監視する読みの時間が変わらないかを測る
  - S6（読んだ）: `.repos/fluentui` で `1f59fc2` の `useButtonStyles.styles.ts` と `Button.types.ts` を数え直した。PR #997 が書いた行は、どれも引いた中身を含んでいた。範囲の端を 1 行ずつ直した所（subtle の 190 行目、`Button.types.ts` の 10・34・50・57・64 行目）と、文字の太さ（Small は regular、Medium と Large は semibold）を上に書いた
  - S7（読んだ）: Microsoft Learn の `SystemParametersInfo` の頁（その元の MicrosoftDocs/sdk-api のコミット `656e965` の `sdk-api-src/content/winuser/nf-winuser-systemparametersinfow.md` 1098〜1106・1120〜1128 行目）は、次のとおり書く。`SPI_GETKEYBOARDDELAY`（0x0016）は 0（約 250 ms）から 3（約 1 秒）の値を、`pvParam` が指す整数に返し、実際の遅れはハードウェアで変わる。`SPI_GETKEYBOARDSPEED`（0x000A）は 0（毎秒約 2.5 回）から 31（毎秒約 30 回）の値を、`pvParam` が指す `DWORD` に返し、実際の速さはハードウェアで変わり、直線から 20% までずれる。どちらも `uiParam` は 0 である（WPF の `SystemParameters.cs` 603・659 行目も `SystemParametersInfo(SPI_GETKEYBOARD…, 0, ref int, 0)` で読む）。時間への写し方は WPF の式（上の「既定の遅れと間隔」の 159・174 行目）で、範囲の外の値の扱いも WPF にそろえる。どの `wParam` で届くかは問わない。`Win32PlatformSettings.ReadAgain` は `wParam` で絞らずに全部を読み直すからである（上の「OS の設定」）
- **確かめ方:**
  - `XylemUI.Primitives.Tests`: 部品ごとのキーの表の各行、アプリが値を書いた時にクリックを呼ばないこと、開いている時のアンカーの押下が閉じるだけなこと、RepeatButton の遅れと間隔と、繰り返す前に離した時の 1 回と、外に出た時に止まり押したまま戻ると遅れの後に始め直すこと、60 Hz で 33 ms の間隔の繰り返しがどれも 2 フレームずつ空くこと（`TestTime` とフレームの刻み）、長押しで働くボタンの進み具合と途中で離した時の 0 と Invoke、押している間に Tooltip が出ないこと（上の「Tooltip の仕組み」の 5 つ）、SegmentedButton の 3 つの設定と Tab で止まる項目、`.TabStop(false)` のノードが押下でフォーカスを取り Tab で飛ばされること、a11y の木（SplitButton の 2 つの節、ToggleButton の Checked と、選ばれていない時の toggled の false、SegmentedButton の役）
  - `XylemUI.Core.Tests`: `.FocusableWhenDisabled()` のノードが押下と Tab でフォーカスを取り、自分のクリックとキーのハンドラを呼ばないこと、フォーカスがそのノードにある時のキーが Disabled でない祖先のハンドラへ届くこと（行 B12 の格子が使う。実装の 1 つ目で足す）
  - `XylemUI.Testing.Tests`: `PlatformSettingsChanges` の値が互いに重ならないこと（ヘッドレスの設定で、キーの繰り返しと見た目を 1 つずつ変えると、`KeyboardRepeat` と `Appearance` の別の印で届くこと）。ヘッドレスの設定は `XylemUI.Testing` の internal なので、このテストのプロジェクトに置く（実装の 2 つ目）
- **実装の PR の分け方（問い 30 で決定）:** 行 B1 の実装は、次の 5 つの PR に分ける。どの PR も、入れる部品のキーと a11y の役を同じ PR に持ち、半分だけの機能を出さない（`scope` の規則）
  1. Core: 疑似状態 Checked と `UiNode` のビットのまとめ（S5 の測定を含む）、`.Checked(PaintStyle)`、`.TabStop(bool)`、`.FocusableWhenDisabled()`、`SemanticsStates.Checkable` と Windows の写し、`OnActionsOf<T>` の公開
  2. 行 PL1 の値: `IPlatformSettings.KeyboardRepeat` と `PlatformSettingsChanges.KeyboardRepeat`（32）、Windows の読み、`HeadlessOptions` の値
  3. Primitives の押すボタン: ToggleButton、Switch、RepeatButton、長押しで働くボタン（Tooltip の仕組みを含む）、HyperlinkButton
  4. Primitives の開くボタンと選ぶボタン: DropDownButton、SplitButton、ToggleSplitButton、SegmentedButton と、そのキーマップの行
  5. Theme.Fluent: 見た目の種類・大きさ・形、寸法（`Compact` でも変えない。`src/XylemUI.Theme.Fluent/FluentSizes.cs` の XML docs の「row B1 adds the heights here」を問い 5 の形に直す）、`ButtonStyle` の欄、focus-visible とハイコントラストの上書き、ButtonGroup と CompoundButton、golden
  - `XylemUI.Desktop.Tests`（文字を使うので Windows）: アクセスキーの部品ごとの相手
  - `XylemUI.Platform.Windows.Tests`: OS のキーの繰り返しの設定を読む写し（WPF の式と範囲の外の値）と、`Win32PlatformSettings` が変わった時だけ印 `KeyboardRepeat` で知らせること。読み手と同じプロジェクトの `Win32PlatformSettingsTests` の隣に置く（実装の 2 つ目）
  - `XylemUI.Theme.Fluent.Tests`: 見た目の種類・大きさ・形の値、`Compact` でボタンの余白と大きさが変わらないこと、ハイコントラストの上書き、`ButtonStyle` の欄が勝つこと
  - golden: 見た目の種類 5 つと大きさ 3 つと、ToggleButton の Checked、SplitButton、SegmentedButton を、明・暗・ハイコントラストで（WARP）
  - 費用（`XylemUI.E2E`）: 上の「測ること」

**選ぶ組（行 B2a。Grill は B1・B2 の 1 巡目（Issue #860）と、行 B2a の Grill の 1 巡目と 2 巡目（Issue #1043））:** §13.1「出す部品の範囲」の組 B2 のうち、Checkbox、RadioGroup、Slider、範囲のスライダー、評価（Rating）、見本から選ぶ（SwatchPicker）、つまみ（Dial）の 7 つである。Select は実装済みで、ほかの 5 つ（ツリーから選ぶ Select、Cascader、Transfer、フォントの選択、ColorPicker）は行 B2b にある（下の「選ぶ組の残り」）。決まった項には、決めた巡と問いの番号を書く。1 巡目の 13 の問いと 2 巡目の 19 の問いは、2026-12-05 にオーナーがすべて推奨のとおりに決めた（Issue #1043 の本文と、2 巡目のコメント https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7431523384 ）。「1 巡目の N」「2 巡目の N」はその問いを指す。この節を書いた設計の PR #1047 の問い 1〜12 と、その本文の「この PR で私が決めたこと」の 8 つも、2026-12-05 にオーナーがすべて推奨のとおりに決めた（https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7432050934 ）。下では、その項に「決定（PR #1047 の問い N）」か「PR #1047 で決定」と書く。オーナーの決定として書くのは、Issue #1043 の本文と 2 つのコメントに書かれたことだけである。PR #1047 の問い 4・5 は 2 巡目の 8・9 の一部を改め、2 巡目の 15 は評価の 3 つの文言だけを決めた（UIA の種類の名前は問い 7 で決まった）。PR #1047 のレビューの後に足した問い 13〜16 も、2026-12-05 にオーナーが推奨のとおりに決めた（https://github.com/YUKIKEDA/XylemUI/pull/1047#issuecomment-7432234351 ）。

比べた版と読み方は次のとおりである。Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3 は手元の `.repos/` の tag で、AccessKit は `.repos/accesskit` の tag `accesskit_windows-v0.35.1`（`adapters/windows/src/node.rs`）で、Fluent v9 は `.repos/fluentui` のコミット `1f59fc2`（`git show`、`packages/react-components/` の下）で読んだ。WinUI は microsoft-ui-xaml のコミット `63a885f3d6`、gpui-component は longbridge/gpui-component のコミット `e7b13434`（`crates/base/src` と `crates/component/src`）、Qt は qtdeclarative v6.10.1、WPF は dotnet/wpf のコミット `bddc4298` を、raw.githubusercontent.com から固定した版で取って、この節を書いた PR で行を読み直した。Microsoft Learn の頁は原文を引く。APG の頁（slider-multithumb、radio-rating の例）は 2 巡目の下調べが 2026-12-05 に読んだもので、設計の PR では読み直していない（下の「残っていること」の R1）。

- **前に要る行:** 行 B1 の実装の 1 つ目（Core の `.TabStop(bool)`、疑似状態 Checked と `.Checked(PaintStyle)`、`SemanticsStates.Checkable`。§13.1「ボタンの組」）、行 LC4（部品の文言）、行 TH1（テーマの土台）。範囲の値の a11y（`SemanticsRange.Step`・`LargeStep`、`OnIncrement`・`OnDecrement`・`OnSetRangeValue`、Windows の SetValue による代替）は行 AX1 で入っている（Issue #1043 の本文の「事実の確認」。§4.4.1「操作」）
- **Core に足すもの:** a11y の表の内部の欄の役の説明 1 つと、その Windows の写しである（決定（PR #1047 の問い 7）。下の「評価」）。置くのは実装の 3 つ目の PR で、層は Core の内部と `XylemUI.Platform.Windows` の `AccessKit.cs` である（下の「実装の PR の分け方」）
  - 実装の 3 つ目の PR で置いた形: a11y の表（`UiTree` の中の `AccessibilityTables`）に節ごとの文字の表 `RoleDescriptions` を足し、`UiTree.SetAccessibilityRoleDescription` で書く。範囲の口（`SetAccessibilityRange`）と同じく、節を解放すると外れ、外す引数を持たない。a11y の木は、その文字を節の AX1 の副オブジェクト（`AccessibilityNodeMore.RoleDescription`）に写し、持たない節には副オブジェクトを作らない。Windows の写しは、副オブジェクトを持つ節でだけ `accesskit_node_set_role_description_with_length` を呼ぶ。評価は、窓の言語の `PrimitiveStrings` を読む効果で文字を書き、言語が変われば書き直す
  - 実装の 2 つ目の PR（スライダー）で、Core の internal の口を 2 つ足した（決定（PR #1056 の問い 1・2、https://github.com/YUKIKEDA/XylemUI/pull/1056#issuecomment-7434347270 ）。公開の API は増やさない）。1 つ目は、a11y の木が節を書く時に範囲と値の文字と名前を読む口（`IAccessibilityRange`、`UiTree.SetAccessibilityRange`）である。値が変わるたびに部品が `AccessibilityInfo` を作り直すと、ドラッグの 1 回の移動ごとに record を 1 つ割り当て、「測ること」の 1 の割り当て 0 を満たせない。口を使えば、部品は値の変化で節に印を付けるだけで（支援技術が読んでいない窓では何もしない）、`ValueText` もその時にだけ呼ぶ。テキストの欄の値のシグナル（`SetAccessibilityValue`）と同じ形である。2 つ目は、部品が自分のノードのレイアウトと使えない状態の変化を知る口（`INodeWatcher`、`UiTree.SetNodeWatcher`）である。つまみの変換は根の大きさから決まるので、窓の大きさが変わったら、レイアウトの後、同じフレームの描く段の前に変換を書き直す。また、ドラッグの途中で使えなくなった時（PR #1047 の問い 11）、使えないノードにはポインタの知らせが届かない（§7「Disabled」）ので、`UiTree.SetDisabled` の後に知らせを受けてドラッグを終える
  - 口の形（実装の 2 つ目の PR のレビューで直した）:
    - レイアウトの後の知らせ（`UiTree.TellWatchersAfterLayout`）は、`WindowFrames` が、レイアウトの段の後、フレームの要求を消す前に呼ぶ。そこで書いた変換は、そのフレームの塗りの更新になり、次のフレームを要求しない。スクロールの範囲を書く所（要求を消した後）で呼ぶと、変換の印が空のフレームを 1 つ要求した。そこで印を付けたレイアウトは、ほかの何かが要求する次のフレームまで待つので、知らせでは塗りだけを書く
    - 1 つのノードの見張りは 1 つまでで、別のものを置くと `InvalidOperationException` にする。ノードを放すと見張りも外れる
    - 見張りの表と一覧は、a11y の表と同じく `UiTree` の中の 1 つの物（`NodeWatchers`）に置く（`perf` の規則。`docs/benchmarks/b2a-slider.md`）
    - 範囲と見張りは、節を解放すると外れる。スライダーのスコープを閉じると、そのノードは子ごと解放される（別のスコープで作ったつまみも含む）。そのため、部品は自分で外さず、2 つの口は外す引数（`null`）を持たない（実装の 2 つ目の PR の再レビューの N2）
    - 使えない状態の知らせは、表を呼ぶたびに別の一覧に写してから回す。知らせを受けたスライダーがドラッグを終え、アプリの `ChangeEnd` がほかのノードを使えなくすると、知らせが中で入れ子に回る。一覧を共有すると、外の回り（`foreach`）が変わった一覧で例外を投げる。一覧は使い回すので、定常状態では割り当てない
  - a11y の位置（実装の 2 つ目の PR のレビューの B5 で足した）: a11y の木の節の矩形（`AccessibilityTree.BoundsOf`）は、ノードと、役の無い間のノードの変換を、フレームが描くのと同じく（境界の矩形の中心のまわり。`WindowFrames.WindowBox`）折り込む。回転や傾きは 4 つの角を囲む矩形にする。`UiTree.SetTransform` は、レイアウトがノードを動かした時と同じくノードに a11y の印を付ける。これが無いと、つまみの矩形は値によらず溝の始まりに残り、タッチの探索、拡大鏡の追従、UIA のヒットテストがつまみを見失う。役を持つ親の変換は、子の矩形に掛けない。子の矩形は親の矩形からの相対で、親の平行移動は親の矩形が運ぶ。回転や拡大をした役を持つ親の子は、変換の前の親の座標の矩形になる（XylemUI は AccessKit に節の変換を渡さない。実装の 2 つ目の PR の再レビューの N3）
- **右から左:** 左右の入れ替えは行 P03b まで扱わない（Issue #860）

```csharp
// XylemUI.Primitives の Primitive に足す。形は 1 巡目の 1・3・5・9・10・11・12 と 2 巡目の 14 で決定。
// RadioGroup と SwatchPicker の 2 つずつの多重定義（where T : class と where T : struct）は PR #1047 の問い 1 で決定
public static Element Checkbox(Element content, Signal<bool> isChecked);
public static Element Checkbox(Element content, Signal<bool?> isChecked, CheckboxOptions? options = null);   // null が mixed
public static Element RadioGroup<T>(Signal<T?> selected, Func<Element> content, RadioGroupOptions? options = null) where T : class;
public static Element RadioGroup<T>(Signal<T?> selected, Func<Element> content, RadioGroupOptions? options = null) where T : struct;
public static Element Radio<T>(T value, Element content, bool enabled = true) where T : notnull;   // 最も近い祖先の RadioGroup<T> に入る
public static Element Slider(Signal<double> value, SliderOptions? options = null);
public static Element Slider(Signal<SliderRange> value, SliderOptions? options = null);   // 範囲のスライダー
public static Element Rating(Signal<double?> value, Func<IReadOnlySignal<RatingItem>, Element> item, RatingOptions? options = null);   // null が未評価。item の引数の型は実装の 3 つ目の PR の問い 1 で決定
public static Element SwatchPicker<T>(Signal<T?> selected, IReadOnlyList<T> items, Func<T, Element> swatch, SwatchPickerOptions<T>? options = null) where T : class;
public static Element SwatchPicker<T>(Signal<T?> selected, IReadOnlyList<T> items, Func<T, Element> swatch, SwatchPickerOptions<T>? options = null) where T : struct;
public static Element Dial(Signal<double> value, DialOptions? options = null);

public sealed record CheckboxOptions
{
    public bool ThreeState { get; init; }   // 利用者が mixed に回せるか（1 巡目の 1）
}

public sealed record RadioGroupOptions
{
    public SemanticsOrientation Orientation { get; init; }   // a11y に書く並びの向き。None は書かない（1 巡目の 4）
}

public sealed record SliderOptions
{
    public double Minimum { get; init; }                     // 既定 0
    public double Maximum { get; init; } = 100;              // 既定 100
    public double Step { get; init; }                        // 値の合わせと矢印の量。0 は連続で、矢印は範囲の 1/100
    public double LargeStep { get; init; }                   // PageUp・PageDown の量。0 は Step の 10 倍（有限の最大の数まで）、連続なら範囲の 1/10
    public SemanticsOrientation Orientation { get; init; } = SemanticsOrientation.Horizontal;   // None は ArgumentOutOfRangeException
    public bool IsDirectionReversed { get; init; }
    public Action? ChangeEnd { get; init; }                  // 変更の終わり。型は PR #1047 の問い 2
    public Func<double, string>? ValueText { get; init; }    // a11y の値の文字
    public string? StartName { get; init; }                  // 範囲のスライダーの始まりのつまみの名前。null は全体の名前（2 巡目の 11）
    public string? EndName { get; init; }
    public Func<Element>? Track { get; init; }               // 溝の見た目。PR #1047 の問い 3
    public Func<SliderThumb, Element>? Thumb { get; init; }  // つまみの見た目。PR #1047 の問い 3
    public Func<SliderThumb, Element>? ValueTip { get; init; }   // 値の吹き出しの中身。PR #1047 の問い 4。つまみを受けるのは PR #1056 のレビューの O4 で決定（https://github.com/YUKIKEDA/XylemUI/pull/1056#issuecomment-7434488481 ）
}

public enum SliderThumb : byte { Single, Start, End }    // PR #1047 の問い 3

public readonly record struct SliderRange(double Start, double End);   // 1 巡目の 9

public sealed record RatingOptions
{
    public int Max { get; init; } = 5;            // 星の数
    public double Step { get; init; } = 1;        // 利用者が入れる刻み。1 か 0.5
    public bool AllowClear { get; init; } = true; // 消せるか（下の「評価」）
    public bool IsReadOnly { get; init; }
    public double? Placeholder { get; init; }     // みんなの評価。値が null の間だけ描く（2 巡目の 13）
}

public readonly record struct RatingItem(int Index, double Fill, RatingItemStates States);   // Fill は 0〜1（2 巡目の 14）
[Flags] public enum RatingItemStates : byte { None = 0, Preview = 1, Placeholder = 2 }        // Preview はホバーの見せ値

public sealed record SwatchPickerOptions<T>
{
    public int Columns { get; init; }              // 0 は 1 行に並べる。正なら、その数の列の格子
    public Func<T, bool>? Enabled { get; init; }   // null はすべて使える
    public Func<T, string>? NameOf { get; init; }  // 見本の a11y の名前。null は中身の文字のたたみ（2 巡目の 16）
}

public enum DialInputMode : byte { Circular, Horizontal, Vertical }

public sealed record DialOptions
{
    // Slider と同じ Minimum・Maximum・Step・LargeStep・ChangeEnd・ValueText（1 巡目の 12）
    public double Minimum { get; init; }
    public double Maximum { get; init; } = 100;
    public double Step { get; init; }
    public double LargeStep { get; init; }
    public Action? ChangeEnd { get; init; }
    public Func<double, string>? ValueText { get; init; }
    public DialInputMode InputMode { get; init; } = DialInputMode.Circular;
    public double StartAngle { get; init; } = -140;   // 度。真上が 0、時計回りが正
    public double EndAngle { get; init; } = 140;
    public bool Wrap { get; init; }                   // 端の継ぎ目を越えて回すか
    public Func<Element>? Face { get; init; }         // つまみの見た目。PR #1047 の問い 3。値の吹き出しの欄は持たない（下の「値の吹き出し」）
}
```

- **API の形（1 巡目の 1・3・5・9・10・11・12 で決定）:** 値は両方向のシグナルでつなぐ（Issue #860）。細かい設定は options の record で受ける（行 B1 と同じ）。数値は `double`（Issue #860）
  - options の record の `ToString` は、行 B1 の record と同じく行 TH3（Issue #1004）の §0.1「record の文字」の形にする
  - 引数の確かめ（Slider の分は 2 巡目の 7 で決定。行 B1 の形）: null の中身・シグナル・関数・一覧は `ArgumentNullException`。`SliderOptions` の `Minimum`・`Maximum`・`Step` の NaN と無限大と負の `Step` は、init アクセサーで `ArgumentOutOfRangeException`。`Minimum > Maximum` は、2 つの欄にまたがるので init では確かめられず、`Slider` を呼んだ時に `ArgumentException` にする。`Minimum == Maximum` は受け、動かせない部品にする。範囲の両端の差が `double` に収まらない範囲（例: −1e308〜1e308）も受ける。位置・値・刻みの計算は、差が収まらない時だけ半分の値で行い、無限大や NaN にしない（`RangeMath`。Dial と Meter も同じ、Issue #1181）
  - ほかの部品の引数の確かめ（決定（PR #1047 の問い 13）。2 巡目の 7 は Slider だけを決めた）: 上と同じ形を次に広げる。`LargeStep`（Slider と Dial）の NaN と無限大と負。`DialOptions` の `Minimum`・`Maximum`・`Step`・`StartAngle`・`EndAngle` の NaN と無限大と負の `Step`、`Dial` を呼んだ時の `Minimum > Maximum`。`RatingOptions.Max` が 1 より小さいか、`Step` が 1 と 0.5 のほかなら init で `ArgumentOutOfRangeException`。`SwatchPickerOptions.Columns` の負も同じ。`items` が同じ値を 2 つ持てば `ArgumentException`（行 B1 の `segments` と同じ）
  - `SliderOptions.Orientation` の `SemanticsOrientation.None` は、init で `ArgumentOutOfRangeException` にする。スライダーは向きが無いと押した位置から値を決められないからである（PR #1047 で決定）。`RadioGroupOptions.Orientation` の `None` は、a11y に向きを書かないだけで、矢印は 4 つとも効く
  - 部品の関数と options の関数の欄（`ValueText`、`NameOf`、`item`、`swatch` など）は、ほかの部品と同じく UI スレッドで呼ぶ（§2.12）
- **値の型の引数が値の型の時（決定（PR #1047 の問い 1））:** 1 巡目の 3 と 11 は `RadioGroup<T>(Signal<T?> …)` と `SwatchPicker<T>(Signal<T?> …)` と決めた。制約の無い `T` の `T?` は、`T` が値の型（列挙、`Color`）の時に `Nullable<T>` にならず `T` のままで、何も選ばれていない状態を書けない。そこで、同じ名前に `where T : class` と `where T : struct` の 2 つの多重定義を置く。2 つは引数の型（`Signal<T>` と `Signal<Nullable<T>>`）が違うので、C# の多重定義として並べられる（下の「確かめ方」の作業用のプロジェクトで、`Radio(Size.Small, …)` と `RadioGroup(Signal<Size?>)`、`SwatchPicker(Signal<Color?>, IReadOnlyList<Color>, …)` を書いてコンパイルした）。`Radio<T>` の `T` は値の型そのもの（`Size`）で、struct の組も `T` の鍵で組を引くので、型の引数が合う
  - 採らない案（`docs/design-decisions.md`「選ぶ部品（行 B2a）」）: Select と同じ `Signal<T>` にして、アプリが `T` に `Size?` を選ぶ形。`Radio(Size.Small, …)` の型の引数は `Size` に推論され、`Size?` の組と合わないので、アプリが毎回 `Radio<Size?>(…)` と書くことになり、書き忘れると組の外のラジオの例外になる
- **Primitives の見た目の口（決定（PR #1047 の問い 3））:** Primitives は見た目を持たない（§13.1）。部品が見せる画面の部分ごとに、アプリが見た目を渡す所は次のとおりである（`design-docs` の規則の「見た目のない部品」）
  - Checkbox とラジオ: `content` の全体。枠と印も、アプリかテーマが `content` の中に置き、疑似状態 Checked（`.Checked(PaintStyle)`）か値のシグナルを読んで描く。mixed の印は値を読んで描く（2 巡目の 4）
  - RadioGroup: `content` が返す全体（並べ方はアプリの Flex。1 巡目の 3）
  - Slider と範囲のスライダー: `SliderOptions.Track` が溝の要素を、`Thumb` がつまみの要素を返す。部品は溝の要素を根の子に置いて大きさを決めさせ、つまみの要素を、値の位置へ変換（`Transform`）で動かす。値が変わってもレイアウトは走らない（下の「測ること」の 5 で測る）。値までの塗りは、溝の要素が値のシグナルを読んで描く関数（`.Draw`）で描く。部品は返った要素を包まず、つまみの要素にフォーカスと押下と a11y を付ける（行 B12 の問い 4 と同じ受け方）。null なら大きさ 0 の要素を置く
  - 評価: `item` が星ごとの要素を返す（2 巡目の 14）。部品は `item` を星ごとに 1 度だけ呼び、その星の `RatingItem` のシグナルを渡す。星の要素は描く関数（`.Draw`）でシグナルを読み、`Fill` の割合で切って描く。値・ホバー・`Placeholder` の変化はシグナルの書き込みと塗りだけで、要素を作らない（決定（実装の 3 つ目の PR の問い 1、https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7453033213 ）。2 巡目の 14 の `Func<RatingItem, Element>` は値の写しを受けるので、Fill が変わるたびに星の要素を作り直すことになり、「測ること」の 2 の割り当て 0 を満たせなかった。Fluent v9 の `RatingItem` も index だけを受け、評価の値とホバーの値を Context から読み直す（fluentui `1f59fc2` の `react-rating/library/src/components/RatingItem/useRatingItem.tsx` 21・43〜49 行目））
  - 見本から選ぶ: `swatch` が見本ごとの要素を返す（1 巡目の 11）
  - つまみ: `DialOptions.Face` が全体の要素を返す。部品はその要素に押下・キー・a11y を付け、描く関数が値のシグナルを読んで弧と印を描く
  - 採らない案: Slider と Dial に `Element content` の引数を足す形。溝とつまみの 2 つの要素を分けて受けないと、部品がつまみだけを変換で動かせず、値の変化でレイアウトが走る
- **Checkbox（1 巡目の 1・2、2 巡目の 2・3・4 で決定）:**
  - 回り方: `ThreeState` の時は 未選択 → 選択 → mixed → 未選択（WinUI の `ToggleButton_Partial.cpp` 249〜297 行目、Avalonia の `src/Avalonia.Controls/Primitives/ToggleButton.cs` 87〜112 行目、Flutter の `packages/flutter/lib/src/widgets/toggleable.dart` 241〜247 行目）。`ThreeState` でない時に、アプリが書いた mixed（`null`）から押すと選択にする。zed（`crates/ui/src/traits/toggleable.rs` 26〜31 行目の `inverse`）、gpui-component（`crates/base/src/checkbox.rs` 35〜40 行目の `activated`）と同じで、Fluent v9 はブラウザが indeterminate を外した値を読む（`react-checkbox/library/src/components/Checkbox/useCheckbox.tsx` 153・163〜167 行目）。WinUI と Avalonia は未選択にするので、そこは違う（上の 2 つの行の `null` の枝）
  - 押せる範囲: 箱の全体（枠と中身）。WinUI と Avalonia の CheckBox は中身を持つ部品で全体を押せる（2 巡目の 2）
  - 1 つ目の多重定義の `Signal<bool>` は mixed を型で持たない。押すたびに値を反転する
  - 「すべて選ぶ」の近道は持たない。親の値はアプリが子の値から `Computed` で作り、親の押下で子に書く。zed も、子の値から親の状態を作る関数（`toggleable.rs` 34 行目の `from_any_and_all`）だけを持つ（2 巡目の 2）
  - mixed の見た目は疑似状態にビットを足さず、テーマが値を読んで印を替える。疑似状態 Checked は値が `true` の時だけ立てる（2 巡目の 4）
- **RadioGroup（1 巡目の 3・4、2 巡目の 5・6 で決定）:**
  - 組の見つけ方: `Radio<T>` は、最も近い祖先の `RadioGroup<T>` を Reactive Context（§2.13）で引く。そのため、組の中身は `Element` ではなく、組が鍵を置いてから呼ぶ `Func<Element>` で受ける。Issue #1043 の本文の 3 が決めた `Element content` を、実装の 1 つ目の PR #1052 の問い 1 で直した（2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1052#issuecomment-7433781667 ）。`Element` の引数は組より先に作られ、中のラジオが組を引けない。`Context.Provide` と同じ形で、中身の `For` が後から作るラジオも組を引ける。採らない案は `docs/design-decisions.md`「選ぶ部品（行 B2a）」にあるFlutter の `RawRadio` が祖先の登録口に自分を登録する形である（`packages/flutter/lib/src/widgets/raw_radio.dart` 58 行目は「an enabled raw radio must have a registry」と assert する）。名前の文字列で窓全体の組を作る形（WinUI と Avalonia の `GroupName`）と、一覧から作る近道は持たない
  - 選んだラジオを押しても外れない（WinUI の `RadioButton_Partial.cpp` 194〜202 行目の `OnToggle`、Avalonia の `src/Avalonia.Controls/RadioButton.cs` 44〜50 行目）
  - 値に合うラジオが無い時（アプリが組に無い値を書いた時、選ばれていたラジオが消えた時）は、どのラジオも選ばれていない状態にし、シグナルは書き換えない（2 巡目の 5。Select の箱と同じ規則）
  - 組の外の `Radio<T>`（祖先に同じ `T` の組が無い）は、組の鍵の `Use` が `InvalidOperationException` を投げる（§2.13「値が無い時」。2 巡目の 5）
  - 名前: 部品は見出しを持たない。アプリは `.LabelledBy(label)` か `AccessibilityInfo.Name` で付け、テーマの見出しは行 B9 のフォームの枠が受け持つ（2 巡目の 6）
  - 使えない組: 組のノードに `.Disabled(true)` を付ける。Disabled は祖先から受け継ぐ（§7「Disabled（K1b）」。2 巡目の 6）。1 つのラジオは `Radio` の `enabled` で使えなくする
  - Tab で入る所: 選ばれたラジオ、無ければ最初の使えるラジオで、ほかのラジオは `.TabStop(false)`（行 B1）にする。Flutter（`packages/flutter/lib/src/widgets/radio_group.dart` 30〜36 行目の文書）と WinUI の `RadioButtons`（`controls/dev/RadioButtons/RadioButtons.cpp` 78〜108 行目）は、外から入る時に選ばれたものにフォーカスする（1 巡目の 4）
  - 矢印と順: 下の「キー」の表。順は組のスコープの中の Tab の順（`TabIndex`、同じ値なら木の前順）で、使えないラジオは飛ばす（1 巡目の 4）。WinUI の `RadioButtons` は端で止まる（`RadioButtons.cpp` 216〜241 行目の `HandleEdgeCaseFocus`）が、端で回ることは Issue #860 で決まっている
- **Slider（1 巡目の 5・6・7・8、2 巡目の 1・7・9・10 で決定）:**
  - 範囲の既定は 0〜100 で、Avalonia（`src/Avalonia.Controls/Primitives/RangeBase.cs` 24 行目の `Maximum` の既定 100）、gpui-component、Fluent v9（`react-slider/library/src/components/Slider/useSliderState.tsx` 12 行目）と同じである。Flutter は 0〜1
  - `Step` は値の合わせと矢印の量を兼ねる。WinUI は合わせ（`StepFrequency`）と矢印（`SmallChange`）を分け、Avalonia は矢印（`SmallChange`）と目盛りへの合わせを持つ。1 つにすると、矢印で刻みの途中の値に止まる状態が無い（1 巡目の 5）
  - 向き（`IsDirectionReversed`）: 溝に沿って値が増える向きを逆にする。横は左へ、縦は下へ増える。つまみの位置、溝を押した位置から値への写し、矢印のキーがこれに従い、Page Up・Page Down・Home・End は従わない（実装の 2 つ目の PR のレビューで、実装に合わせて書いた）。WinUI の `IsDirectionReversed` も、つまみの位置と矢印を逆にする（`SliderKeyProcess.h` 22〜57 行目）
  - 刻みへの合わせ: 最も近い刻みにする。2 つの刻みのちょうど中間は、最小から遠い方にする（`MidpointRounding.AwayFromZero`。実装の 2 つ目の PR のレビューの O3）。偶数への丸めでは、刻み 10 の中間の 5・15・25 が 0・20・20 になり、押す位置で向きが変わる
  - 範囲の外の値（2 巡目の 7）: アプリが範囲の外の値を書いた時は、見た目と a11y を範囲に切った値で出し、シグナルは書き換えない。利用者と支援技術の変更は、範囲に切って `Step` に合わせた値を書く。WinUI は `Value` を範囲に切って置き、切る前の値を覚えて、範囲が広がると戻す（`dxaml/xcp/core/core/elements/RangeBase.cpp` 50〜61 行目の `CoerceAndSetValue`、87〜95 行目）。`Minimum` を `Maximum` より大きくすると `Maximum` を引き上げる（123〜131 行目）。Avalonia も `Value` を範囲に切る（`RangeBase.cs` 18〜31 行目の `coerce`）。どちらとも違う
  - 溝の押下: その位置へ値を跳ばし（`Step` に合わせる）、押したままならドラッグを続ける（1 巡目の 7）
  - つまみの押下（2 巡目の 1 で 1 巡目の 7 を確かめ直した）: 値を跳ばさず、押した点とつまみの中心のずれを保ってドラッグする。WinUI はつまみ（Thumb）が押下を処理済みにし（`dxaml/xcp/dxaml/lib/Thumb_Partial.cpp` 388 行目）、ドラッグの差分を値に足す（`Slider_Partial.cpp` 1147〜1211 行目の `OnThumbDragDelta`）。Fluent v9 の RangeSlider も、つまみを押しても値を変えない（`react-range-slider-preview/library/src/components/RangeSlider/useRangeSliderState.tsx` 196 行目のコメント）。Avalonia は押しても跳ばないが、動かすとつまみの中心をポインタへ合わせる（`Slider.cs` 210 行目の `IgnoreThumbDrag`、344〜356 行目の `TrackMoved`、416〜419 行目）。gpui-component も同じで、つまみの押下は伝播を止め（`crates/base/src/slider.rs` 1102 行目）、ドラッグはポインタの位置から値を決める（1107〜1119・421〜440 行目）。Flutter の既定の `tapAndSlide` は、つまみの上でも押した点へ跳ぶ（`packages/flutter/lib/src/material/slider.dart` 1599〜1602 行目）
  - 押して離しただけで値が変わらなければ、変更の終わりは出さない（2 巡目の 1）。Flutter は値が同じでも `onChangeEnd` を呼ぶ（`slider.dart` 735〜741 行目）
  - 押下でフォーカスを取り、ポインタを捕まえる（1 巡目の 7）。同じ押下を取りうる部品との関係は、§7 の規則のままである。スクロールする箱の中では、タッチとペンのドラッグが閾値（18 論理画素）を超えても中の部品（スライダー）が勝つ（§7「タッチとペンのドラッグ」）。ドラッグの元（行 DD1）と文字の選択の範囲（`SelectionArea`）の中でも、中の部品が勝つ（行 B1 の長押しで働くボタンと同じ扱い）
  - ホイールは受けず、外側のスクロールする箱へ流す（1 巡目の 7）。WinUI・Avalonia・Flutter・gpui-component は受けない（1 巡目の下調べ）。Qt Quick の `wheelEnabled` の既定は false である（qtdeclarative v6.10.1 の `src/quicktemplates/qquickcontrol.cpp` 1515〜1520 行目の文書「The default value is false」と、`qquickcontrol_p_p.h` 198 行目）
  - Disabled のスライダーは押下もキーも受けない（1 巡目の 7）
  - ドラッグの途中で Disabled になった時と、ポインタの捕まえを失った時（窓の非活性化を含む）: 決定（PR #1047 の問い 11）。ドラッグを終え、捕まえを放し、値が押下の時から変わっていれば変更の終わりを出す。離した時と同じ扱いである。§7「Disabled（K1b）」の Space の Pressed を `UiTree` が下ろす規則と同じく、止めた後に押したままの状態を残さない
  - 対数などの写像は持たない。アプリが位置（0〜1）のシグナルを Slider に渡し、`Computed` で値に写す（2 巡目の 10）。gpui-component だけが `ValueMapping` を持つ（`crates/base/src/slider.rs` 241〜262 行目）
- **変更の終わり（1 巡目の 6、2 巡目の 1 で決定。型は PR #1047 の問い 2 で決定）:** 終わりの知らせだけを持ち、始まりの知らせは持たない。出すのは、ドラッグを離した時、キーの 1 回の変更、支援技術の SetValue・Increment・Decrement の後で、どれも値が変わった時だけである。「値が変わった」は、どの道でも、シグナルの値が始まりの時（押下、キー、支援技術の要求の前）と違うことである（実装の 2 つ目の PR のレビューの O2）。範囲の外のアプリの値 150 を、利用者が範囲の端の 100 へドラッグして戻した時も、シグナルが変わったので出す。見た目の値で比べると、この時に出ない。WinUI の Slider には公開のドラッグの終わりの知らせが無い（`dxaml/xcp/dxaml/idl/winrt/controls/microsoft.ui.xaml.controls.controls.idl` 2341〜2376 行目の `runtimeclass Slider` は event を持たない）
  - 型は `Action`（引数なし）にする。アプリは自分のシグナルから値を読む。`SliderOptions` は Slider と範囲のスライダーで共有するので、`Action<double>` では範囲の値を渡せない。採らない案は、`Action<double>` と範囲のための `Action<SliderRange>` の 2 つの欄を持つ形である
  - Slider・範囲のスライダー・つまみでは、キーで値を変えた時、1 回のキーごとに変更の終わりを出す（1 巡目の 6）。Down の繰り返しも 1 回ずつ数える
- **値の吹き出し（2 巡目の 8 と、それを改めた PR #1047 の問い 4 で決定）:** テーマの `Fluent.Slider` が、`showValueTip`（既定 true）の時に、つまみの近くに `ValueText`（無ければ値の数）を出す。行 P02d2 の Tooltip（400 ms 待ってから出し、どの押下でも隠れる）は使わない（2 巡目の 8）
  - 吹き出しの中身は Primitives の `SliderOptions.ValueTip`（`Func<SliderThumb, Element>?`、null なら出さない。範囲のスライダーの 2 つのつまみが、どちらの吹き出しかを中身に渡せるように、`Thumb` と同じくつまみを受ける。PR #1056 のレビューの O4 でオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1056#issuecomment-7434488481 ）で受け、出し入れは Primitives が受け持つ。出す所は §7.3 の一時のポップアップ（`PopupOptions.IsTooltip`。フォーカスのスコープを積まず、兄弟を閉じない）である。テーマは `showValueTip` の時に自分の見た目の要素を渡す。これは 2 巡目の 8 の「テーマの `Fluent.Slider` だけが持つ」を改めたものである（問い 4）。理由は 2 つある。`IsTooltip` は Core の internal で、`InternalsVisibleTo` を持つのは Primitives だけ（`src/XylemUI.Core/XylemUI.Core.csproj` 92 行目）で、テーマは一時のポップアップを開けない。また、テーマがスライダーの部分木の中に描くと、スクロールする箱の切り取りで吹き出しが欠ける。WinUI もつまみの ToolTip をポップアップで出す（`Slider_Partial.cpp` 2054・2094〜2100 行目で `Placement` を決める）
  - 時間（問い 4）: ポインタで押している間は出し、離した後 500 ms で隠す（Flutter の `_minimumInteractionTime`、`slider.dart` 1226 行目と 1621〜1627 行目）。キーで動かした時は出し、フォーカスが離れるまで出しておく。WinUI はキーボードでフォーカスを得た時に出してフォーカスを失った時に隠し（`Slider_Partial.cpp` 224〜266 行目の `OnGotFocus` と `OnLostFocus`）、Flutter もフォーカスの間は出す（`slider.dart` 1470〜1481 行目の `_updateForFocus`）。どの押下でも、ほかの部品の上なら隠す
  - 位置（問い 4）: 横のスライダーはつまみの上、縦はつまみの左で、タッチでも同じ側にする。WinUI は横で `PlacementMode_Top`、縦で利き手の反対の側（右利きなら左）に置く（2094〜2100 行目の `IsLefthandedUser`）。XylemUI は利き手の設定を読まない
  - つまみからの隔たり（決定（PR #1047 の問い 16））: 入れ方ごとに WinUI と同じ値にする。キーで出した時 12、マウスで 20、タッチで 44 論理画素である。ペンはマウスと同じ 20 にする（決定（PR #1056 の問い 4）。WinUI の `Slider_Partial.cpp` 512〜518 行目は、タッチでない押下をすべて Mouse の入れ方にする）。窓の上の端などで収まらない時は、ほかのポップアップと同じく反対の側へ返す（§7.3「配置」。決定（PR #1056 の問い 5））。WinUI の ToolTip は、つまみの吹き出しを側を変えずにつまみの要素へ付け（`dxaml/xcp/dxaml/lib/ToolTip_Partial.cpp` 1169〜1170 行目は、ポインタの位置へ付ける枝からつまみの吹き出しを外す）、隔たりだけを入れ方で選ぶ（同 1226〜1258 行目。値は `ToolTip_Partial.h` 10〜13 行目の `DEFAULT_KEYBOARD_OFFSET` 12、`DEFAULT_MOUSE_OFFSET` 20、`DEFAULT_TOUCH_OFFSET` 44）。Slider は入れ方を吹き出しに渡す（`Slider_Partial.cpp` 423・514・1838 行目）。指で押している間も、指に隠れない所に出すためである
  - つまみ（Dial）は値の吹き出しを持たない。2 巡目の 8 は Slider だけを決めたので、`DialOptions.ValueTip` を足すのは決定を越える。テーマの `Fluent.Dial` も `showValueTip` を取らない。値を見せたいアプリは `Face` の中に値を描く
  - 採らない案: テーマがスライダーの部分木の中に描く形（切り取りで欠ける）と、`IsTooltip` を公開にしてテーマが開く形（Core の公開の API が増え、時間の規則がテーマごとに分かれる）
- **目盛り（2 巡目の 9 と、その「詰まる時は描かない」を改めた PR #1047 の問い 5 で決定）:** テーマの `Fluent.Slider` と `Fluent.Dial` に `tickFrequency`（既定 0 で描かない）を、スライダーに `TickPlacement` を置く。目盛りへの値の合わせ（WinUI の `SnapsTo=Ticks`）は持たない。目盛りはノードの描く関数（`.Draw`）で描く
  - `TickPlacement` は WinUI と同じ値（`TopLeft`・`BottomRight`・`Outside`・`Inline`。WinUI の IDL 323〜330 行目の `enum TickPlacement`。描かない `None` は `tickFrequency` の 0 が受け持つので持たない）で、既定は `Inline` にする。`Inline` は Fluent v9 の刻みの印と同じ見た目で、溝を `colorNeutralBackground1` の 1 px の線で切る（`react-slider/library/src/components/Slider/useSliderStyles.styles.ts` 143〜160 行目、ハイコントラストでは `HighlightText`）。Fluent v9 は `step` があればいつもこの印を描く（`useSliderState.tsx` 36〜42 行目）が、XylemUI は 2 巡目の 9 のとおり `tickFrequency` が 0 なら描かない
  - 目盛りの間が 20 論理画素より詰まる時は、間が 20 以上になる最も小さい整数 k をとり、k 個ごとに描く。WinUI の文書は一部を描かないとだけ書き、どれを残すかは書かない（Microsoft Learn の「Slider.TickFrequency」: "To prevent tick marks from being packed too densely, the Slider will only show tick marks that are a minimum of 20 pixels apart. If a combination of Slider size, value range, and tick frequency results in tick marks that are too close together, some tick marks are not shown."）。2 巡目の 9 は詰まる時に描かないと決めていて、問い 5 がこの形に改めた。採らない案は、詰まる時に 1 つも描かない形（スライダーを縮めると目盛りがすべて消える）。目盛りの数は `int` で数えない。範囲を `tickFrequency` で割った数が `int` を超えても、描くのは間が 20 以上の目盛りだけである（Issue #1181）
- **スライダーの a11y（1 巡目の 8 で決定）:** 役 Slider と `Range`（最小・最大・値・`Step`・`LargeStep`）。値は範囲に切った値を書く（2 巡目の 7）。`Step`・`LargeStep` には矢印と PageUp・PageDown の実際の量（`Step` が 0 なら範囲の 1/100、`LargeStep` が 0 なら `Step` の 10 倍か範囲の 1/10）を書く。0 を書くと UIA の SmallChange が 0 になるからである（PR #1047 で決定）
  - `OnSetRangeValue`: Core が NaN を捨てて範囲に切った値（§4.4.1「数値を書く」）を、部品が `Step` に合わせてシグナルに書き、変更の終わりを出す。WinUI は範囲の外の SetValue を `E_INVALIDARG` で拒む（`dxaml/xcp/dxaml/lib/RangeBaseAutomationPeer_Partial.cpp` 83 行目の `SetValueImpl` の 102〜105 行目）が、XylemUI は行 AX1 で切ると決めてある
  - `OnIncrement`・`OnDecrement` も付ける。Windows の adapter には届かないが（Windows は `OnSetRangeValue` がある節に代替を使わない）、macOS と Linux の adapter の行（P06・P04）で届く
  - 値の文字を `AccessibilityInfo.Value` に書く。`ValueText` があればその文字、無ければ窓のロケールの数（`LocaleData.DecimalFormat`、値の吹き出しと同じ書き方）である。つまみ（Dial）も同じ。AccessKit は値の文字を持つ節に Value のパターンも付ける（`adapters/windows/src/node.rs` 592〜597 行目）。Narrator は Value のパターンの無いスライダーを RangeValue の範囲の中の割合で読むので、数を書かないと、範囲を狭めた範囲のつまみの値 10（範囲 0〜80）を「13%」と読んだ（Narrator の確認の 5。値の文字に数を書くのは 2026-12-12 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7627269716 。範囲の狭め方は変えない。Flutter の `RangeSlider` は範囲全体の割合を値の文字にする（`packages/flutter/lib/src/material/range_slider.dart` 1897〜1900 行目）が、表示の数と違うので採らない）
  - `Orientation` を書く
  - AccessKit は数値の値を持つ節に RangeValue を付け（`node.rs` 599〜601 行目）、6 つの値を写し（1356〜1362 行目）、SetValue を `Action::SetValue` で送る（1364〜1368 行目）
- **範囲のスライダー（1 巡目の 9、2 巡目の 11 で決定）:**
  - つまみはすれ違わない。始まりは終わりを、終わりは始まりを越えない。2 つは同じ値まで寄れ、最小の隔たりは持たない（2 巡目の 11）。gpui-component（`crates/base/src/slider.rs` 111〜123 行目）、Fluent v9（`useRangeSliderState.tsx` 143〜144 行目）、Qt（qtdeclarative v6.10.1 の `src/quicktemplates/qquickrangeslider.cpp` 104〜105 行目）は同じ値を許す。Flutter は連続のスライダーだけテーマの画素の隔たりを取る（`packages/flutter/lib/src/material/range_slider.dart` 1019〜1020 行目）
  - 溝の押下は近い方のつまみを動かす（2 つの値の中点で分ける）。2 つが重なった所を押した時は、最初に動いた向きでつまみを決める（Flutter の `range_slider.dart` 622〜643 行目）。押しただけで動かなければ、どちらのつまみも動かさない（Fluent v9 の `useRangeSliderState.tsx` 196〜198 行目は、重なったつまみの押下で最初の動きを待つ）
  - つまみごとに Tab で止まり、a11y の Slider の節を 1 つずつ持つ。各つまみの `Range` の最小と最大は、もう一方のつまみの値で狭める（1 巡目の 9）
  - つまみの名前: `StartName`・`EndName`。null なら全体の名前（アプリが `Slider` の返す要素に付けた `AccessibilityInfo.Name`。根の LabelledBy は追わない。決定（PR #1056 の問い 3））を両方に使う（Fluent v9 の `react-range-slider-preview/library/src/components/RangeSlider/useRangeSlider.ts` 76〜79・103〜106 行目）。組み込みの「最小」「最大」の文言は持たない（2 巡目の 11）
  - 片方のつまみだけを使えなくする口は持たない（2 巡目の 11。Fluent v9 だけが `startDisabled`・`endDisabled` を持つ）
- **評価（1 巡目の 10、2 巡目の 12・13・14・15 で決定）:**
  - 値は `double?` で、`null` が未評価である。描く時は半端な値も星の一部を塗って見せる（`RatingItem.Fill`）。WinUI の `Value` は既定 −1 が未評価で、`MaxRating` の既定は 5、`IsClearEnabled` の既定は true、`InitialSetValue` の既定は 1 である（`controls/dev/RatingControl/RatingControl.idl` 61〜73 行目）
  - 刻みは `Step`（1 か 0.5）。0.5 の時は星の左半分と右半分で別の値を入れる（Fluent v9 の `step?: 0.5 | 1`、`react-rating/library/src/components/Rating/Rating.types.ts` 53 行目）
  - 押下: 押した後、離した時にポインタのある星の値にする（星の左の外で離すと一番小さい値、`AllowClear` なら `null`）。`AllowClear` の時に今の値の星で離すと `null` にする（WinUI も押した時でなく離した時に値を決める。`RatingControl.cpp` 904〜925 行目）。消した後もポインタが星の上にある間は、ホバーの `Preview` がその星の値を見せる（もう一度押せば入る値で、ホバーの規則のまま。実装の 3 つ目の PR のレビューの O2）。今の値の星で `null` にするのは、WinUI の `SetRatingTo`（`RatingControl.cpp` 583〜615 行目）と同じである。gpui-component は今の値以下の星を押すと 1 つ下げる（`crates/component/src/rating.rs` 184〜188 行目）
  - ホバー: 押す前に、ホバーした値を `RatingItemStates.Preview` で見せる
  - キー: 下の表。`AllowClear` の時は Home と、一番小さい値（`Step`）からの左・下で `null` にする。End・右・上は最大で止まる。`null` からの右・上は一番小さい値にし、左・下は何もしない（2 巡目の 12）。WinUI も Home で `SetRatingTo(0)` を呼び、`IsClearEnabled` なら未評価にする（`RatingControl.cpp` 1013〜1028 行目と 583〜615 行目）。最大での右は値を変えない（同じ関数のコメント「If you increase the Rating via the keyboard/gamepad when it's maxed, the value should stay stable」）
  - みんなの評価: `Placeholder` を、値が `null` の間だけ `RatingItemStates.Placeholder` で描き、a11y の値の文字を「みんなの評価」の形にする（2 巡目の 13。WinUI の `PlaceholderValue`、`RatingControl.idl` 69〜70 行目）
  - 星の中身: `item` がアプリかテーマの要素を返す。テーマの `Fluent.Rating` は Fluent のアイコンの字形（塗りと線）を重ね、`Fill` の割合で切って描く（2 巡目の 14）。Disabled と押した見た目は、星の要素の疑似状態（`.Disabled`・`.Pressed(PaintStyle)`）から付ける。`RatingItemStates` に Disabled と押下のビットは足さない（決定（PR #1047 の問い 6））。`item` は `RatingItem` のシグナルを受ける（上の「Primitives の見た目の口」、実装の 3 つ目の PR の問い 1）
  - `IsReadOnly`（決定（PR #1047 の問い 12））:押下・ホバー・キーを受けず、Tab では止まらない。a11y は役 Slider と `Range` と値の文字を持ち、`OnSetRangeValue` などのハンドラを付けないので、Core が読み取り専用を書く（§4.4.1「読み取り専用」）
  - a11y: 役 Slider と `Range`（最小 0、最大 `Max`、値、刻み `Step`）と値の文字。値が `null` の時は `Range` の値に 0 を書く（WinUI の `RatingControlAutomationPeer.cpp` 86〜92 行目も −1 の時に 0 を返す）。`OnSetRangeValue` は、受けた値を最も近い `Step` の倍数に合わせ、0 になれば `AllowClear` なら `null`、そうでなければ `Step` にする（2 巡目の 12。最も近い倍数に合わせることは PR #1047 で決定）
  - 値の文字（行 LC4。2 巡目の 15 で決定）: 「評価、{0} / {1}」（英語 "Rating, {0} of {1}"）、「コミュニティの評価、{0} / {1}」（"Community Rating, {0} of {1}"）、「評価が設定されていません」（"Rating Unset"）。WinUI の `BasicRatingString`・`CommunityRatingString`・`RatingUnset` である（`controls/dev/RatingControl/Strings/en-us/Resources.resw` 120〜141 行目、`Strings/ja-JP/Resources.resw` 121・125・129 行目。選び方は `RatingControlAutomationPeer.cpp` 28〜52 行目）。Flutter の ARB に同じ意味の文は無いので、英語と日本語だけを持つ（Issue #910 の規則）
  - UIA の種類の名前（決定（PR #1047 の問い 7））: 2 巡目の 15 は評価の 3 つの文言だけを決め、種類の名前は決めていない。AccessKit は節の `role_description` を UIA の LocalizedControlType にし（`node.rs` 267〜271 行目の `localized_control_type`）、同梱の accesskit-c 0.23.2 は `accesskit_node_set_role_description` と `…_with_length` を持つ（`include/accesskit.h` 1732・1738 行目）。WinUI の評価は種類の名前を替える（`RatingControlAutomationPeer.cpp` 17〜19 行目の `GetLocalizedControlTypeCore`。"Rating Slider" は `RatingLocalizedControlType`、`Resources.resw` 140〜141 行目、日本語は「評価スライダー」）。Primitives だけが書ける internal の欄（`AccessibilityInfo` の外の、a11y の表の内部の値）で役の説明を書き、評価は行 LC4 の「評価スライダー」（"Rating Slider"）を入れる。公開の欄にはしない
  - その置き場: Core の a11y の表に internal の欄を 1 つ足し、Primitives が書く（`InternalsVisibleTo`、`XylemUI.Core.csproj` 92 行目）。`XylemUI.Platform.Windows` の `AccessKit.cs` は、ほかの文字の欄（`accesskit_node_set_description_with_length` など）と同じく `accesskit_node_set_role_description_with_length` で写す（`InternalsVisibleTo`、同 86 行目）。実装の 3 つ目の PR に置く。採らない案: 公開の `AccessibilityInfo.RoleDescription` を足す形（行の部品 1 つのために Core の公開の型が増える。要る行が出たら、その行で公開にする）と、種類の名前を替えない形（Narrator が WinUI の評価と違い「スライダー」と読む）
- **見本から選ぶ（1 巡目の 11、2 巡目の 16 で決定）:**
  - 値の型は色に限らない `T` である（Fluent v9 の画像の見本も入る）。本体に見本の選択を持つのは、Fluent v9 の `SwatchPicker` と gpui-component の色の選択の中の見本だけである
  - a11y は、1 行でも格子でも、役 RadioGroup と RadioButton にする。Fluent v9 の格子は役 grid（`react-swatch-picker/library/src/components/SwatchPicker/useSwatchPicker.ts` 35 行目）だが、同梱の AccessKit では Grid の選ばれた項目が空になる（§4.4.1「行 AX2 まで待つもの」）。gpui-component も見本を RadioButton にし、toggled と selected を書く（`crates/base/src/color_picker.rs` 741〜752 行目）。見本は位置と数も伝え、格子でも行と列に分けずに通しで数える（§4.4.1「メニューの項目とラジオボタン」）
  - キーとフォーカスは RadioGroup と同じ（Tab で 1 回、矢印で選択も動き端で回る、Ctrl + 矢印はフォーカスだけ）。格子では左右で前後へ、上下で列の数だけ移る（1 巡目の 11）。見本から選ぶは、ラジオの文脈 `RadioGroup` の行を変えず、自分の文脈と上下の動作を実装の 3 つ目の PR で足す（PR #1052 の問い 2。2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1052#issuecomment-7433781667 ）。Fluent v9 は矢印でフォーカスだけを動かし（`useSwatchPicker.ts` 84 行目の `focusMode` の既定 `'arrow'` と 88〜92 行目の `useArrowNavigationGroup`）、そこは違う
  - 格子の最後の行の矢印（決定（PR #1047 の問い 10））: 見本の数が列の数で割り切れない時、下の行に見本の無い列から下へ動くと、最後の見本へ移る。最後の行から下へ動くと、同じ列の最初の行へ回る。最初の行から上へ動くと、同じ列で見本のある最後の行へ回る。Fluent v9 の矢印は tabster の `grid-linear` で動き、tabster v8.8.1 の `src/Mover.ts` 1119〜1185 行目は、上下で横に最も重なる見本か、無ければ最も近い見本を選び、上下では回らない（fluentui `1f59fc2` は `tabster` を `^8.8.1` で受け、`yarn.lock` 30904〜30906 行目で 8.8.1 に解く）。上下で回るのは、端で回る決定（Issue #860）を格子の縦にも当てたものである
  - 名前: `NameOf` が null なら、見本の要素の文字をたたんで名前にする（RadioButton の役のたたみ、§4.4.1）。テーマの `Fluent.ColorSwatchPicker`（`Color` の見本）は、`NameOf` の既定を 16 進の色（`#RRGGBB`、不透明でなければ `#RRGGBBAA`。書き方は PR #1047 で決定）にする。gpui-component も見本の名前の既定を 16 進の色とする（`color_picker.rs` 664 行目の文書）
  - 空の見本は持たない。「色なし」を選ばせたいアプリは `items` にその値を入れる（2 巡目の 16）
- **つまみ（1 巡目の 12、2 巡目の 17 で決定）:** 比べた中でつまみを持つのは Qt だけである
  - 入れ方の既定は `Circular` で、押した点の角度で値を決める（押した時に跳ぶ。Qt Quick の `inputMode` の既定、qtdeclarative v6.10.1 の `src/quicktemplates/qquickdial.cpp` 125 行目）。`Horizontal` と `Vertical` は押した点からのずれで値を変え、押しただけでは跳ばず、幅か高さの 2 倍で範囲の全部を動く（同 198〜221 行目の `linearPositionAt`。2 巡目の 17）
  - `StartAngle` −140 と `EndAngle` 140（同 84〜85 行目）、`Wrap` false（同 127 行目）は Qt Quick の既定である。値はいつも `Step` に合わせる（Qt Quick の `snapMode` の既定 NoSnap（124 行目）とは違う。2 巡目の 17）
  - キー、Disabled、変更の終わり、a11y（役 Slider と `Range`）は Slider と同じである。AccessKit に Dial の役は無い。ホイールは受けない（Qt Quick も `wheelEnabled` の時だけ受け（`qquickdial.cpp` 966〜977 行目）、その既定は false）
  - `Wrap` の時に一周したことの知らせは持たない（2 巡目の 17）。キーは `Wrap` でも端で止まる（PR #1047 で決定）
  - 継ぎ目の判定: `Wrap` が無い時、弧が 180 度以上で、位置の変化が半分を超える押下と移動は値を変えない（Qt Quick の `isLargeChange`、`qquickdial.cpp` 247〜252 行目）。Qt は弧を符号つきの差（`endAngle - startAngle`）で比べ、`EndAngle` が `StartAngle` より小さい（左回りの）つまみでは判定が働かない。XylemUI は差の絶対値で比べ、左回りでも同じ判定にする（実装の 3 つ目の PR のレビューの O1）
- **書字の向き（実装の 3 つ目の PR のレビューの O4）:** 評価・見本から選ぶ・つまみは、今は左から右の向きだけを扱う。評価の右・左のキーと星の左半分の値、見本の左右の矢印は、右から左の言語でも向きを変えない。部品のキーと位置を書字の向きで反転させるのは、行 P03b（RTL のレイアウトの向き）で行う
  - 見た目（決定（PR #1047 の問い 9））: 下の「テーマ」
- **キー（決定。置き場所は KM2 の規則で、PR #1047 で決定）:** 一点のキーはキーマップの行と動作に、押して離すキーは部品のハンドラにする（KM2 の規則、行 B1 と同じ）。新しいキーは修飾キーの無いものだけを受ける（行 B1 の問い 13）。例外は RadioGroup と見本の Ctrl + 矢印（Issue #860）と、Checkbox の + の Shift（下）である

  | 部品 | キー | すること | 置き場所 |
  | --- | --- | --- | --- |
  | Checkbox | Space | 1 巡目の 2。Down で Pressed を立て、Up で値を回す（ボタンの Space と同じ） | 部品のハンドラ |
  | Checkbox | Enter | 1 巡目の 2。受けず、先へ流す（行 B7 の既定のボタンへ届く）。WinUI の CheckBox も受けない（`CheckBox_Partial.cpp` 27 行目の `SetAcceptsReturn(false)`） | — |
  | Checkbox | 文字の + と =、文字の - | 2 巡目の 3。`ThreeState` でない時だけ、+ と = で選び、- で外す。打った文字（`KeyEvent.KeyChar`）で比べ、修飾キーは Shift だけを許す | 部品のハンドラ |
  | ラジオ（組の中） | 上下左右の矢印 | 1 巡目の 4。右と下で次、左と上で前の使えるラジオへ動き、選ぶ。端で回る | キーマップの行 |
  | ラジオ（組の中） | Ctrl + 矢印 | Issue #860。フォーカスだけを動かす | キーマップの行 |
  | ラジオ（組の中） | Space | 1 巡目の 4。Up でフォーカスのあるラジオを選ぶ。Enter は受けない（WinUI の `RadioButton_Partial.cpp` 30 行目） | 部品のハンドラ |
  | Slider・範囲のつまみ・つまみ（Dial） | 右と上、左と下 | 1 巡目の 5。右と上で `Step` だけ増やし、左と下で減らす。向きによらず 4 つとも効き、`IsDirectionReversed` で逆になる（WinUI の `SliderKeyProcess.h` 22〜57 行目。PR #1047 で決定）。`IsDirectionReversed` は、つまみの位置と押した位置から値への写しも逆にする（上の「Slider」の「向き」） | キーマップの行 |
  | Slider・範囲のつまみ・つまみ | PageUp・PageDown | 1 巡目の 5。`LargeStep` だけ増やし、減らす（Avalonia の `Slider.cs` 263〜268 行目。WinUI は持たない） | キーマップの行 |
  | Slider・範囲のつまみ・つまみ | Home・End | 1 巡目の 5。最小と最大（範囲のつまみは、もう一方のつまみで狭めた範囲の端） | キーマップの行 |
  | 評価 | 右と上、左と下、Home・End | 2 巡目の 12。上の「評価」。文脈 `Rating` の行で、スライダーの動作（`slider::Increase`・`Decrease`・`ToMinimum`・`ToMaximum`）を使う。PageUp・PageDown の行は持たない（実装の 3 つ目の PR で決めた） | キーマップの行 |
  | 見本から選ぶ | 矢印、Ctrl + 矢印、Space | ラジオと同じ。格子の上下は列の数だけ動く。文脈 `SwatchPicker` の行で、左右はラジオの動作（`radio::SelectPrevious` など）、上下は見本の動作（`swatch::SelectUp`・`SelectDown`・`FocusUp`・`FocusDown`）。1 行の時の上下は左右と同じ（実装の 3 つ目の PR で決めた） | ラジオと同じ |

  - Checkbox の + と - は、行 B1 の「修飾キーの無いものだけ」の例外である（2 巡目の 3）。+ が Shift の要る配列でも効くように Shift を許す。Win32 の標準のチェックボックスと同じく文字で受ける（Microsoft Learn の「Button Messages」の `WM_CHAR` の行: "Checks a check box or automatic check box when the user presses the plus (+) or equal (=) keys. Clears a check box or automatic check box when the user presses the minus (–) key."）。WinUI はテンキーの `VirtualKey_Add`・`VirtualKey_Subtract` で受け、3 状態でない時だけ働く（`CheckBox_Partial.cpp` 48〜66 行目）。キーマップの行はキーで引くので（§7「ショートカットと動作」）、配列で変わる打った文字を比べるこのキーは部品のハンドラにした（PR #1047 で決定）
- **アクセスキー（2 巡目の 2・6 で決定）:** Checkbox は中身の `AccessText` で値を回す（押した時と同じ）。ラジオは中身の `AccessText` で、そのラジオを選んでフォーカスする。登録の形は行 B1 の「アクセスキー」と同じである。Slider・評価・見本・つまみは中身の文字を持たないので、アクセスキーは `Label`（行 P02d3）がフォーカスを移す形で付ける
- **a11y の役と状態:**

  | 部品 | 役 | 状態とパターン |
  | --- | --- | --- |
  | Checkbox | CheckBox | 未選択は toggled の false、選択は Checked、mixed は Mixed（2 巡目の 4。AccessKit は Mixed を UIA の Indeterminate にする、`node.rs` 580〜586 行目） |
  | RadioGroup | RadioGroup | Selection。`Orientation` を書く（1 巡目の 4）。中の RadioButton は位置と数を伝える（§4.4.1「メニューの項目とラジオボタン」） |
  | ラジオ | RadioButton | 選ばれていないラジオにも toggled の false を書き、UIA には SelectionItem で出る（`node.rs` 648〜656 行目） |
  | Slider・範囲のつまみ・つまみ | Slider | `Range`、値の文字、`Orientation`（範囲のスライダーは 2 つの節。つまみは向きを書かない） |
  | 評価 | Slider | `Range`、値の文字。種類の名前は「評価スライダー」（PR #1047 の問い 7） |
  | 見本から選ぶ | RadioGroup と RadioButton | ラジオと同じ |

- **テーマ（2 巡目の 16・18 で決定。API と寸法の表は PR #1047 の問い 8 で決定）:** 寸法と色は Fluent v9（`1f59fc2`）の styles を写し、ハイコントラストは各 styles の forced-colors の上書きを写す（行 B1 の問い 20 と同じ）。密度 `Compact` は、WinUI の Compact の辞書（`controls/dev/dll/DensityStyles/Compact.xaml` 8〜23 行目）が CheckBox・RadioButton・Slider・RatingControl の値を 1 つも持たないので、どの部品も変えない（行 B1 の決定と同じ規則）。つまみは Fluent v9 に無いので、スライダーのトークンから作る（2 巡目の 18）

```csharp
// XylemUI.Theme.Fluent の Fluent に足す。PR #1047 の問い 8 で決定。ほかの部品も、Primitives の引数に下の欄を足した形
public enum CheckboxSize { Medium, Large }                  // Fluent v9 の Checkbox の size。既定 Medium
public enum CheckboxShape { Square, Circular }              // 既定 Square
public enum SliderSize { Small, Medium }                    // 既定 Medium。範囲のスライダーとつまみも使う
public enum TickPlacement { Inline, TopLeft, BottomRight, Outside }   // 問い 5。既定 Inline
public enum RatingSize { Small, Medium, Large, ExtraLarge } // 既定 ExtraLarge
public enum RatingColor { Neutral, Brand, Marigold }        // 既定 Neutral
public enum SwatchSize { ExtraSmall, Small, Medium, Large } // 2 巡目の 16。既定 Medium
public enum SwatchShape { Rounded, Square, Circular }       // 既定 Square
public enum SwatchSpacing { Small, Medium }                 // 既定 Medium

public static class Fluent
{
    public static Element Checkbox(Element content, Signal<bool> isChecked, CheckboxSize size = CheckboxSize.Medium,
        CheckboxShape shape = CheckboxShape.Square, CheckStyle? style = null);
    public static Element Checkbox(Element content, Signal<bool?> isChecked, CheckboxOptions? options = null,
        CheckboxSize size = CheckboxSize.Medium, CheckboxShape shape = CheckboxShape.Square, CheckStyle? style = null);
    public static Element Radio<T>(T value, Element content, bool enabled = true, CheckStyle? style = null) where T : notnull;
    public static Element Slider(Signal<double> value, SliderOptions? options = null, SliderSize size = SliderSize.Medium,
        double tickFrequency = 0, TickPlacement tickPlacement = TickPlacement.Inline, bool showValueTip = true, SliderStyle? style = null);
    public static Element Rating(Signal<double?> value, RatingOptions? options = null, RatingSize size = RatingSize.ExtraLarge,
        RatingColor color = RatingColor.Neutral);
    public static Element ColorSwatchPicker(Signal<Color?> selected, IReadOnlyList<Color> colors, SwatchPickerOptions<Color>? options = null,
        SwatchSize size = SwatchSize.Medium, SwatchShape shape = SwatchShape.Square, SwatchSpacing spacing = SwatchSpacing.Medium);
    public static Element Dial(Signal<double> value, DialOptions? options = null, SliderSize size = SliderSize.Medium,
        double tickFrequency = 0, SliderStyle? style = null);   // 値の吹き出しは持たない（上の「値の吹き出し」）
    // RadioGroup は Primitives と同じ（見た目を持たない入れ物）。範囲の Slider と SwatchPicker<T> も同じ形
}

public sealed record CheckStyle                 // Checkbox とラジオ
{
    public Paint? Background { get; init; }     // 枠の中
    public Paint? Border { get; init; }
    public Color? Mark { get; init; }           // 印（チェック、ダッシュ、点）
    public PaintStyle? Hovered { get; init; }
    public PaintStyle? Pressed { get; init; }
    public PaintStyle? Checked { get; init; }
    public PaintStyle? Disabled { get; init; }
    public override string ToString();          // JIT では値、NativeAOT の発行では型の名前。§0.1「record の文字」
}

public sealed record SliderStyle                // スライダー、範囲のスライダー、つまみ
{
    public Paint? Rail { get; init; }
    public Paint? Progress { get; init; }
    public Paint? Thumb { get; init; }
    public PaintStyle? Hovered { get; init; }
    public PaintStyle? Pressed { get; init; }
    public PaintStyle? Disabled { get; init; }
    public override string ToString();          // §0.1「record の文字」
}
```

  - アプリが options の見た目の欄を書いた時（決定（PR #1047 の問い 14））: `Fluent.Slider` と `Fluent.Dial` は、受けた `SliderOptions` と `DialOptions` のうち null の `Track`・`Thumb`・`ValueTip`・`Face` だけに自分の要素を入れ（`with` で写す）、アプリが書いた欄はそのまま Primitives に渡す。`showValueTip` が false なら、アプリの `ValueTip` も渡さない
  - 寸法（PR #1047 の問い 8 で決定。`.repos/fluentui` の `1f59fc2` で数えた）:

    | 部品 | 値 | 出どころ |
    | --- | --- | --- |
    | Checkbox | 印の箱 16 px（Medium）・20 px（Large）、字形 12・16 px、枠 `strokeWidthThin`、角 `borderRadiusSmall`（Circular は `borderRadiusCircular`）、箱の外の余白 `spacingVerticalS`・`spacingHorizontalS` | `react-checkbox/.../useCheckboxStyles.styles.ts` 24〜25・123〜146・148〜156 行目 |
    | ラジオ | 輪 16 px、枠 `strokeWidthThin`、選んだ点は輪の 0.625 倍（10 px）、余白は Checkbox と同じ | `react-radio/.../useRadioStyles.styles.ts` 17・158〜171・172〜185 行目 |
    | Slider | つまみ 16・20 px（Small・Medium）、内側の輪はつまみの 0.2 倍の `colorNeutralBackground1`、つまみの縁は 0.05 倍の `colorNeutralStroke1`、溝の太さ 2・4 px、角 `borderRadiusXLarge`、最小の高さ 24・32 px、最小の幅 120 px | `react-slider/.../useSliderStyles.styles.ts` 44〜59・120〜122・188〜221 行目。範囲のスライダーも同じ値（`useRangeSliderStyles.styles.ts` 44〜56 行目） |
    | 評価 | 星 12・16・20・28 px（Small〜ExtraLarge）。星の間の余白は持たない（行を `display: flex` で並べるだけ） | `react-rating/.../useRatingItemStyles.styles.ts` 25〜46 行目、`useRatingStyles.styles.ts` |
    | 見本 | 20・24・28・32 px（ExtraSmall〜Large）、角は Rounded が `borderRadiusMedium`、Circular が `borderRadiusCircular`、Square が `borderRadiusNone`、間は Small 2 px・Medium 4 px | `react-swatch-picker/.../useColorSwatchStyles.styles.ts` 105〜145 行目、`useSwatchPickerStyles.styles.ts` 25〜26 行目 |

  - 色: Checkbox は選んだ時に `colorCompoundBrandBackground`（ホバー・押下は `…Hover`・`…Pressed`）の箱に `colorNeutralForegroundInverted` の印、選ばない時は枠 `colorNeutralStrokeAccessible`（`useCheckboxStyles.styles.ts` 37〜89 行目）。ラジオは選んだ時に枠と点が `colorCompoundBrandStroke`・`colorCompoundBrandForeground1`（`useRadioStyles.styles.ts` 80〜110 行目）。スライダーは溝 `colorNeutralStrokeAccessible`、塗りとつまみ `colorCompoundBrandBackground`（`useSliderStyles.styles.ts` 72〜103 行目）。評価の星は `RatingColor` ごとに `colorNeutralForeground1`・`colorBrandForeground1`・`colorPaletteMarigoldBorderActive` で、塗らない星は同じ色の線（outline の見た目。`useRatingItemStyles.styles.ts` 72〜101 行目。下の問い 8）
  - ハイコントラスト: Checkbox の Disabled は `GrayText`（`useCheckboxStyles.styles.ts` 90〜93 行目）、ラジオの選んだ時は `Highlight`（`useRadioStyles.styles.ts` 88〜93 行目）、スライダーは溝 `CanvasText`、つまみと塗り `Highlight`、Disabled は `GrayText`（`useSliderStyles.styles.ts` 84〜102 行目）、評価の星は、トークンがシステムの色（`CanvasText` など）になるだけで、outline の見た目は同じ
  - つまみ（Dial）の見た目（決定（PR #1047 の問い 9））: `StartAngle` から `EndAngle` の弧を溝として、スライダーの溝の色と太さで描き、`StartAngle` から値の角度までの弧を塗りの色で描く。値の角度の弧の上に、スライダーのつまみと同じ円（大きさ・内側の輪・縁）を描いて印にする。`Wrap` の時も同じ弧を描く。目盛りは弧の外側に、`tickFrequency` ごとの短い線で描く。全体の大きさは、Medium で 64 論理画素四方を最小にする（問い 9）。Small は 48 論理画素四方にする（決定（PR #1047 の問い 15）。スライダーの Small と Medium の最小の高さの比 24 : 32 と同じ 3 : 4）。Qt の Basic のスタイルの Dial は 184 論理画素四方の背景に 14 × 10 の印を置く（qtdeclarative v6.10.1 の `src/quickcontrols/basic/Dial.qml` 19〜20・31〜32 行目）。Fluent の部品と並べると大きすぎるので写さない
  - `Fluent.ColorSwatchPicker` の見本は、`Color` で塗った箱を描き、選ばれた見本に Fluent v9 の内側の 2 重の輪（`colorBrandStroke1` と `colorNeutralBackground1`）を描く（`useColorSwatchStyles.styles.ts` 79〜90 行目）
  - `Fluent.Rating` の既定の中身は、Fluent のアイコンの字形の星（塗りと線）である（2 巡目の 14）
  - 実装の 4 つ目の PR（Theme.Fluent の見た目、PR #1143）の作り:
    - Primitives に internal の口を 3 つ足した。`SwatchPicker` の見本ごとの箱に手を入れる `part`、ラジオが選ばれているかを読む `RadioChosen<T>`（`RadioGroupState<T>.IsChosen`）、描く関数が節の疑似状態を読む `Primitive.StatesOf`。描く関数で塗る部分（Checkbox の印、溝、星、つまみの弧）は、空の見た目を Hovered・Pressed・Disabled に置いて、状態が変わった時に描き直させる（`UiTree.SetPseudoState` は、その状態の見た目を持つ節だけを無効にする）。値が変わった時は、前もって作った 2 つの描く関数を入れ替える
    - 値の吹き出しの文字は `Text(TextBuilder)` で節の文字の入れ物に書く（`perf` の規則の「毎フレーム変わる文字」）。数は `NumberFormatter.Of` の `FormattedNumber` で書き、文字列を作らないので、刻みの有無によらずドラッグ中に割り当てない（「測ること」の 1。PR #1143 のレビューの必須 1・2）。アプリの `ValueText` はアプリの文字列を書く
    - 縦のスライダーの溝とつまみの面は、Core の `MinHeight`（§2.13「最小の高さ」）で最小の高さを持つ。面は `MinWidth` も持ち、横に並べた行が狭い時も縮まない
    - 目盛りは画素に合わせて整数の位置に描く（幅 1 の矩形が x.5 で幅 0 に丸められないように）
  - 見本の内側の 2 重の輪（決定（PR #1143 の問い 3、2026-12-07 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1143#issuecomment-7474115400 ）: 今のまま）: Fluent の 2 つの輪は 2 つの内側の `box-shadow` で、ブランドの輪が 1 つ目の広がり、`colorStrokeFocus1` の輪が 2 つ目の広がりまでを塗る（選んだ時は 3 と 5、ホバーは 4 と 6、押下は 4 と 7、小さい見本は 2 と 3。`useColorSwatchStyles.styles.ts` 76〜94 行目）。Core の `InnerRing` は同じ太さの輪を 2 つ描くので、2 つ目の広がりの半分ずつで描く。輪の外と内の縁は Fluent と同じ所にあり、色の境が 0.5〜1 px ずれる
  - PR #1143 の問い 4〜8 の細部（決定（2026-12-07 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1143#issuecomment-7475686767 ））:
    - 問い 4（部分ごとのホバー）: 疑似状態はポインタの下の節とその祖先にしか立たない。Fluent は根のホバーで子の印や溝の色を変える（`useCheckboxStyles.styles.ts` 39・56・72 行目の根の `:hover` が印の色の変数を書く）。行 B2a の時は、印・溝・つまみがそれぞれ自分のホバーで色を変えていた（行 B1 の Switch と同じ形）。根のホバーで子を変えることは、行 P02d5 の口（§2.13「親の状態に従う子の見た目」）で入れた。Checkbox と Radio の印の箱と印、Slider のつまみと進みを、根のホバーと押下に従わせ、値は今のままにする（`Fluent.Checkbox.cs` の `CheckDress`、`Fluent.Slider.cs` の `SliderDress`。行 P02d5 の 2 巡目の問い 13、[Issue #1360 のコメント 7905178312](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7905178312)。この行の問い 10 で G1 から移した、[Issue #1360 のコメント 7905121129](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7905121129)）
    - 問い 5（外の目盛りの寸法）: 溝の外の目盛り（`TickPlacement.TopLeft`・`BottomRight`・`Outside`）は、長さ 4・つまみからの隔たり 4。Fluent v9 の Slider は外の目盛りを持たないので、WinUI の値を写した（microsoft-ui-xaml `63a885f3d6` の `Slider_themeresources.xaml` 5・413・415 行目）（`Fluent.Slider.cs` の `TickLength`・`TickGap`）
    - 問い 6（値の吹き出しの影）: Fluent のツールチップの 2 つの `drop-shadow`（Ambient の `0 0 2px` と Key の `0 4px 8px`、`useTooltipStyles.styles.ts` 33〜36 行目。`shadow8` の値）を両方描く。Core の `Shadow` は節に影を 1 つ持つので、吹き出しの箱を同じ大きさの箱で包み、外の箱が `Shadows.Shadow8.Ambient`、吹き出しの箱が `Shadows.Shadow8.Key` を落とす（`Fluent.Slider.cs` の `MakeTip`。行 B6 で、この板を `Fluent.Tooltip.cs` の `TooltipBoard` にまとめた。`FluentSelectionTests.ValueTip_CastsFluentsTwoShadows` と golden `fluent-slider-tip-light.png` で確かめる）
    - 問い 7（スライダーのフォーカスの輪）: 輪はつまみに描く。Fluent v9 は根の `focus-within` に輪を置く（`useSliderStyles.styles.ts` 106〜112・286 行目）が、XylemUI ではフォーカスはつまみの節にあり、範囲のスライダーではどちらのつまみにあるかを輪で示せる（`Fluent.Slider.cs` の `MakeThumb`）
    - 問い 8（評価の見た目）: 入力を受ける `Fluent.Rating` は、Fluent v9 の `Rating` と同じ outline の見た目にする。塗らない星は `StarRegular` の線を星の色で描き、塗る分は `StarFilled` を同じ色で切って重ねる（`useRatingItem.tsx` 51 行目の `const appearance = context.interactive ? 'outline' : 'filled';`、`useRatingItemStyles.styles.ts` 72〜101 行目）。filled の見た目は Fluent では表示だけの `RatingDisplay` のもので、設計の PR #1047 の「色」と「ハイコントラスト」の行はそれを書いていたので、上の 2 行を直した（`Fluent.Rating.cs` の `RatingStar.Paint`）
- **測ること（2 巡目の 19 で決定。`bench` の規則のとおり、NativeAOT の Release で交互に 3 回以上、各側の最良）:**
  1. スライダー・範囲のスライダー・つまみをドラッグしている間のフレームの割り当て 0（窓の総数）。値の吹き出しを開く押下は、吹き出しの中身を作るので割り当てる（Tooltip と同じ形）。押下ごとの割り当ては認め、記録に残す（PR #1152 の問い 11、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1152#issuecomment-7476646758 ）
     - 押下が作った吹き出しの文字の節は、その後のドラッグで 2 度だけ割り当てる。文字が初めて変わった時に、木の書き手の予備の入れ物を 1 つ作る（`TextContext.RentSpare`。新しい節の最初の書き込みが予備を持っていったため）。文字が節の初めの文字より長く広くなった時（9 から 10、99 から 100）に、形を作った結果の配列を伸ばし（`ShapingResult`）、行の分け方の覚えに 2 つ目の幅の欄とその配列を作る（`LineBreakCache.Take`）。どちらも押下の費用の続きで、同じ節では 1 度ずつしか起きない（`docs/benchmarks/b2a-fluent.md`）
  2. スライダーと評価をキーで動かすフレームの割り当て 0
  3. RadioGroup と見本から選ぶを矢印で動くフレームの割り当て 0
  4. 1,000 個の `Fluent.Checkbox`・`Fluent.Slider` を作る時間と割り当てと、生きている Scope（行 B1 の 6 と同じく `theme-follow` の場面を広げる）
  5. ドラッグ中のフレームの `layout` と `paint` の時間。値の変化がつまみの変換と塗りだけを書き直し、値の吹き出しの中のほかは `layout` が走らないこと。吹き出しの文字は値とともに変わるので、その文字の節と吹き出しの箱は値の変化ごとにレイアウトし直す（WinUI の Slider も吹き出しの TextBlock の Text を値に結ぶ、`dxaml/xcp/dxaml/lib/Slider_Partial.cpp` 2070〜2084 行目。PR #1152 の問い 10、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1152#issuecomment-7476646758 ）
  6. 密度の切り替えは、行 B2a では測らない。7 つの部品は `Compact` でも寸法を変えない（PR #1047 の問い 8）ので、切り替えでこの行の値は入れ替わらない。密度の切り替えの費用は、§13.2 の `theme-follow` の場面が測る（行 B1 の測ること 8 と同じ）
- **残っていること（実装の前に読んで確かめる）:**
  - R1: APG の「Slider (Multi-Thumb)」と「Rating Radio Group」の例の頁を読み直し、キーの表と範囲のスライダーの a11y と合うかを確かめる。範囲のスライダーは実装の 2 つ目、評価は 3 つ目の PR の最初に読む
    - 範囲のスライダーの分は、実装の 2 つ目の PR で読んだ（2026-12-05）。上の決定と合い、変えることは無かった。パターンの頁は、つまみごとに Tab の順にあり "The tab order remains constant regardless of thumb value and visual position within the slider." と書き、他方のつまみに依る範囲は "the values of aria-valuemin or aria-valuemax of the dependent sliders are updated when the value changes" と書く（XylemUI のつまみはすれ違わず、Tab は始まり・終わりの順で変わらない。範囲は他方の値で狭める）。例の頁のキーの表は、矢印 4 つが 1 刻み、PageUp・PageDown が "jumps ten steps"、Home・End が "Sets slider to its minimum value." / "maximum value." で、上の「キー」の表（`LargeStep` の既定は `Step` の 10 倍）と合う。1 つのつまみのスライダーの頁は、Home を "the first allowed value in its range" と書き、狭めた範囲の端へ動く形と合う。評価の分は 3 つ目の PR で読む
    - 評価の分は、実装の 3 つ目の PR で読んだ（2026-12-06。頁は 2025-08-12 の版）。上の決定を変えることは無かった。「Rating Radio Group」の例は星ごとに役 radio を付け、矢印は端で回り（"If focus is on the last radio button, moves focus to the first radio button."）、評価を消す口を持たない。XylemUI は WinUI と同じく評価を役 Slider の 1 つの節にする（上の「a11y の役と状態」）ので、この例の回り方は当てない。同じ APG の「Rating Slider」の例（`slider/examples/slider-rating/`）は役 slider で、矢印 4 つが "one rating step"、Home・End が最小・最大、`aria-valuemin="0"` を「まだ評価していない」とする（"0 indicates a rating value has not yet been set."）。役と矢印と End は XylemUI と合う。違うのは 2 つで、APG の PageUp・PageDown（2 刻み）を XylemUI は持たず（WinUI の `RatingControl.cpp` 1013〜1028 行目の `OnKeyDown` も Left・Right・Home・End だけ）、APG の Home は評価の最小へ動くが、XylemUI は `AllowClear` の時に未評価にする（2 巡目の 12。WinUI の `SetRatingTo(0.0)`）
  - R2（読んだ）: WinUI の ToolTip はタッチで側を変えず、隔たりだけを変える。値と行は上の「値の吹き出し」で、隔たりは問い 16
  - R3（読んだ）: fluentui `1f59fc2` の tabster は 8.8.1 に解く。行は上の「見本から選ぶ」
  - R4（読んだ）: Qt の Basic のスタイルの Dial は 184 論理画素四方。行は上の「テーマ」
  - R5（読んだ）: WinUI の `RangeBaseAutomationPeer_Partial.cpp` の `E_INVALIDARG` は 102〜105 行目。行は上の「スライダーの a11y」
- **確かめ方:** 入力は §12.4 のキーとポインタの注入で入れる
  - `XylemUI.Primitives.Tests`: キーの表の各行（Checkbox の + = - は `ThreeState` の時に働かないこと、US 配列の Shift の付いた + とテンキーの + - が働き、Alt の付いた + - が働かないことを含む。Control の付いたキーは Windows でも `HeadlessKeyboard` でも文字を持たないので、Control の行は作れない。+ を Shift で打つ配列は、`HeadlessKeyboard` の US 配列の写しで、この層で確かめる（PR #1052 の問い 3。2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1052#issuecomment-7433781667 ）。本物の Windows で配列のキーから文字を作る `Win32Window.Keyboard.cs` の経路を通した + は確かめていない（JIS 配列の `;` のキーの Shift を含む）。AltGr で + や = を打つ配列では、修飾キーが Shift だけの規則のとおり働かない）。Checkbox の回り方の 2 つ（`ThreeState` の有無と、アプリが書いた mixed からの押下）。RadioGroup の Tab で入る所、端で回ること、Ctrl + 矢印、使えないラジオを飛ばすこと、値に合うラジオが無い時、組の外のラジオの例外、struct と class の多重定義。Slider の溝とつまみの押下（つまみではずれを保つこと）、範囲の外の値を書き換えないこと、引数の確かめの各項、変更の終わりを出す時と出さない時（値が変わらない押下）、ドラッグ中の Disabled。範囲のスライダーのすれ違わないこと、近い方のつまみ、重なったつまみの最初の動き。評価の押下・消し方・キーの各行・`Placeholder`・`OnSetRangeValue` の 0。見本の格子の上下と最後の行。つまみの 3 つの入れ方と `Wrap`。値の吹き出しの出し入れの時間（`TestTime`）。a11y の木（上の表の各行、範囲のつまみの狭めた `Range`、`ValueText`）
  - 同じく `XylemUI.Primitives.Tests`（PR #1047 のレビューで足した項）: 疑似状態 Checked が値 `true` の時だけ立つこと。RadioGroup の `.Disabled(true)` がラジオに受け継がれること。値の吹き出しが押している間に出て離して 500 ms で隠れること、キーで出した時はフォーカスが離れるまで出ること、横で上・縦で左に出ること、入れ方ごとの隔たり（問い 16）。Slider がホイールを受けず外のスクロールする箱へ流すこと。スクロールする箱の中で、タッチのドラッグが閾値を超えてもスライダーが勝つこと。範囲のつまみの `StartName`・`EndName` が null の時に全体の名前を使うこと。評価の `IsReadOnly`（押下・ホバー・キーを受けず Tab で止まらず、a11y が読み取り専用）、ホバーの `Preview`、`AllowClear = false` の時に `null` にならないこと、`Step` 0.5 の左半分と右半分、行 LC4 の 3 つの値の文字、`OnSetRangeValue` の最も近い倍数。見本の `NameOf` と null の時の名前のたたみ。Rating・SwatchPicker・Dial の引数の確かめの各項（問い 13）。つまみの `StartAngle`・`EndAngle` と押した角度からの値、キーが `Wrap` でも端で止まること
  - `XylemUI.Platform.Windows.Tests`: 評価の節に役の説明が書かれ、UIA の LocalizedControlType が「評価スライダー」になること（問い 7）
  - `XylemUI.Desktop.Tests`（文字を使うので Windows）: アクセスキーの相手（Checkbox は値を回し、ラジオは選んでフォーカスする）
  - `XylemUI.Theme.Fluent.Tests`: 大きさと形の値、`Compact` で変わらないこと、ハイコントラストの上書き。目盛りの間引き（20 論理画素より詰まる時に k 本ごと）と、`tickFrequency` が 0 の時に描かないこと。つまみの最小の大きさ（Small 48、Medium 64）。アプリが書いた `Track`・`Thumb`・`ValueTip`・`Face` をテーマが置き換えないこと（問い 14）
  - golden: 7 つの部品の状態（未選択・選択・mixed、ホバー、押下、Disabled、目盛り、吹き出し）を、明・暗・ハイコントラストで（WARP）
  - 設計の PR で、この節の公開の型とメソッドを作業用のプロジェクトにスタブで写してコンパイルした（`design-docs` の規則）
- **実装の PR の分け方（1 巡目の 13 で決定。5 つ目は PR #1143 の問い 1 で分けた）:** 7 つとも Primitives とテーマの両方に置く。実装の PR は 5 つで、どの PR も入れる部品のキーと a11y を持ち、半分だけの機能を出さない（`scope` の規則）。行 B1 の実装の 1 つ目（Core）の後に入れる
  1. Checkbox と RadioGroup（キーマップの行を含む）
  2. Slider と範囲のスライダー（値の吹き出しの出し入れを含む）
  3. 評価、見本から選ぶ、つまみ（評価の文言を行 LC4 の辞書に足す）。評価の種類の名前のために、Core の a11y の表の internal の欄と、`XylemUI.Platform.Windows` の `AccessKit.cs` の `accesskit_node_set_role_description_with_length` の呼び出しを、この PR に置く（問い 7）
  4. Theme.Fluent の見た目と golden（PR #1143）。ヘッドレスのテストで、ドラッグの割り当て 0 も確かめる
  5. 「測ること」の 1〜5 の NativeAOT の Release での測定（1〜3 の割り当て 0 は、部品を入れる PR がヘッドレスのテストでも確かめる）と、Narrator での実機の確認。PR #1143 のレビューが挙げたテストの穴（ホバー・押下・フォーカスの golden、目盛りの位置と描き分け、縦・反転・範囲のスライダー、全部品の `Compact`、ハイコントラスト、mixed のホバーと押下）もこの PR で埋める（PR #1143 の問い 9、2026-12-07 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1143#issuecomment-7475686767 ）。測定とテストの穴は PR #1152 で済んだ。Narrator の確認の結果は下の項に書き、その PR が行 B2a（Issue #1043）を閉じる（`docs/roadmap.md` の行 B2a。これらを 1 つの PR に入れる経緯: PR #1052 の問い 4 でこれらを 4 つ目に入れると決め、2026-12-05 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1052#issuecomment-7433781667 。PR #1143 の問い 1 で 5 つ目に分けた。2026-12-07 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1143#issuecomment-7474115400 ）
  - **Narrator での実機の確認の結果（2026-12-12、オーナーが `samples/Selection` で PR #1152 の 8 項目を確かめた。[Issue #1043 の結果](https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7626992319)）:** 1〜4 と 8 は違いが無かった。違いのあった 3 項目は、原因を本物の UIA のクライアントで確かめて直した（[原因の調べ](https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7627220321)）
    - 5（範囲のスライダーの値）: 値の文字が無く、Narrator が狭めた範囲の中の割合で読んだ。値の文字に数を書く（上の「Slider」の a11y の項。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7627269716 ）。`UiaTests.SelectionGroup_InJapanese_IsReadByUiaAsNarratorGetsIt` が、始まりのつまみの UIA の Value が "10" であることを確かめる
    - 6（評価の種類の名前）: 見本が ja を宣言していなかったので、窓が英語の「Rating Slider」を渡していた。ja の訳（`primitives_ja.arb` の「評価スライダー」）はあった。Narrator で確かめる見本は ja を宣言する（`docs/conventions.md`）。`NarratorSampleTests` が見本の宣言を、上の UIA のテストが ja の窓の「評価スライダー」を確かめる
    - 7（見本の役）: 不具合ではなかった。見本は UIA で RadioButton、名前は 16 進の色で、日本語の Windows は RadioButton を「オプション ボタン」と言う。チェックリストの「ラジオ ボタン」という書き方が誤りだった（項目 3 のラジオも同じ）。UIA のテストで閉じる（オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7627269716 ）

**候補の一覧（行 PP1。行 PP1 の Grill の 1 巡目の 12 で行 B9 から移した、[Issue #1094 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454538191)）:** 欄に付けて出す、見た目の無い候補の一覧である。§7.3「ポップアップの 3 つの種類」の種類 2 で開き、フォーカスと IME の相手を欄に残す。行 B9 の AutoComplete・検索の欄・`@` で候補を出す欄は、この上に作る。3 つの欄が同じキー・a11y・IME の振る舞いを持ち、IME と両立することを行 PP1 の中で確かめられる。Flutter も、見た目の無い `RawAutocomplete`（`widgets/autocomplete.dart` 172 行目）を widgets の層に置き、Material の `Autocomplete` をその上の見た目にする。Avalonia の `AutoCompleteBox` と WinUI の `AutoSuggestBox` は 1 つの部品で、zed は補完の一覧を editor の中に持つ。

- **持つもの:** 選んでいる候補（部品の中のシグナル）、§7.3 の種類 2 のキー（旗と行）、a11y（欄の Expanded、欄から一覧への controls、選んでいる候補への active-descendant）、変換中の文字を含む欄の文字（§4.7「変換中の文字を含むシグナル」）での絞り込み、欄の箱か欄の文字の範囲への置き場所。選んで Enter を押すか行を押すと、`onChoose` を呼んで閉じる
- **行 B9 に残るもの:** 欄の役（ComboBox・Edit・SearchBox。1 巡目の 11）、Tab の扱い（1 巡目の 8）、選んだ候補を欄の文字にどう書くか（AutoComplete は文字を置き換え、`@` の欄はメンションの範囲を入れる）、キャレットが候補の語の外へ出た時に閉じるか（1 巡目の 7）、Theme.Fluent の見た目。行 B9 の Grill で、役は問い 5、Tab は問い 32、候補の書き方は問い 31・45、閉じ方は問い 43、一覧の高さは問い 60 で決めた（§13.1「文字の入力の組」）
- **費用（1 巡目の 12 で決定）:** 候補の配列は開いた時に 1 回だけ作り、1 打では割り当てない（行 B8 のコマンドパレットと同じ規則、`docs/design-decisions.md`）。測ることは §7.3「ポップアップの 3 つの種類」の「測ること」の 4〜7 にある

```csharp
// XylemUI.Primitives の Primitive に足す。入口の形・名前・items・Filter・IsOpen・AnchorRange・Panel は決定（行 PP1 の 2 巡目の問い 9〜11・13〜15、
// Issue #1094 のコメント）。onChoose の受け持ちと TextOf、Placement と MaxDropDownHeight の既定は決定（行 PP1 の 3 巡目の問い 19〜21、Issue #1094 のコメント）
public static Element CandidateList<T>(this Element field, IReadOnlySignal<IReadOnlyList<T>> items, Func<IReadOnlySignal<T>, Element> item,
    Action<T> onChoose, CandidateListOptions<T> options);   // item の形は決定（PR #1146 の問い 1。下の「見た目の口」）

public sealed record CandidateListOptions<T>(TextEditing Editing)   // Editing は欄の TextFieldOptions.Editing に渡したもの（§4.7）
{
    public Func<string, T, bool>? Filter { get; init; }                  // 欄に見えている文字と候補を受ける。null は絞らない
    public Signal<bool>? IsOpen { get; init; }                           // null は部品の中に持つ。アプリが開け閉めしたい時に渡す
    public IReadOnlySignal<TextSelection?>? AnchorRange { get; init; }   // §7.3 の PopupOptions.AnchorRange へ渡す。null は欄の箱
    public Func<T, string>? TextOf { get; init; }                        // 決定（3 巡目の問い 19）。null でなければ、部品が欄の文字を置き換えてから onChoose を呼ぶ
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;   // 決定（3 巡目の問い 21）
    public float MaxDropDownHeight { get; init; } = 200;                 // 決定（3 巡目の問い 20）。Select と同じ
    public Func<Element, Element>? Panel { get; init; }                  // 一覧の見た目。Select の SelectOptions.Panel と同じ形
}
```

- **選んだ時（決定（[行 PP1 の 3 巡目の問い 19](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134)））:** `onChoose` は必須のままにし、`TextOf` を渡した時だけ、部品が欄の文字を `TextOf(候補)` で置き換え、キャレットを末尾に置いてから `onChoose` を呼ぶ。WinUI の `UpdateTextOnSelect` と `TextMemberPath` の形である（`dxaml/xcp/dxaml/lib/AutoSuggestBox_Partial.cpp` 2359〜2397 行目）。`TextOf` が null なら、アプリが `onChoose` の中で書く（`@` の欄は範囲に書く）。Flutter（`widgets/autocomplete.dart` 522〜538 行目）と Avalonia（`AutoCompleteBox.cs` 1683〜1707 行目）は、いつも部品が書く
  - 選んだ後の書き込みでは、一覧は開き直さない。開くのは利用者が打った時だけで（下の「開く時」）、部品やアプリが文字のシグナルに書いた時は開かない。Flutter（`_selecting` と `_lastFieldText`、`widgets/autocomplete.dart` 478〜488・498 行目）、Avalonia（`_ignoreTextPropertyChange`、`AutoCompleteBox.cs` 1218〜1245 行目）、WinUI（理由が `UserInput` の時だけ一覧を更新、`AutoSuggestBox_Partial.cpp` 475〜480 行目）も同じである
- **置き場所と高さの既定（決定（[行 PP1 の 3 巡目の問い 20・21](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134)））:** 既定は `PopupPlacement.Below`（下に入らなければ上へ反転する、§7.3「置き場所」）と `MaxDropDownHeight = 200` である。Avalonia の既定の置き場所（`Avalonia.Controls/Primitives/Popup.cs` 61〜64・77〜78 行目）と、Flutter の `optionsMaxHeight`（`material/autocomplete.dart` 68 行目）と同じで、Select とそろう。Fluent の見た目の高さ（Avalonia と WinUI のテーマの 374）は、行 B9 の Theme.Fluent が値を渡す
  - RTL: `PopupPlacement.Below` は今、物理の左の辺にそろえる（`src/XylemUI.Core/Popups/PopupPlacement.cs` 138 行目）。欄の始まりの辺にそろえる反転（Flutter の `AlignmentDirectional`、`widgets/autocomplete.dart` 643〜647 行目。Avalonia の `PopupPositioning/IPopupPositioner.cs` 544〜560 行目）は、すべてのポップアップの置き場所の話なので、RTL の行 P03b で入れる
  - IME の候補窓（決定（[行 PP1 の 3 巡目の問い 24](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134)））: 変換中に OS の候補窓が一覧の上に重なっても、一覧は動かさない。Flutter・Avalonia・zed と同じである。WinUI は候補窓の矩形を受けて一覧をずらす（`AutoSuggestBox_Partial.cpp` 506〜548・2743〜2810 行目）が、3 つの OS で候補窓の矩形を受ける口が要る

- **候補と絞り方（決定（[行 PP1 の 2 巡目の問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）:** アプリは元の候補を `items` で、絞る関数を `Filter` で渡す。部品は、開いた時に元の数だけの番号の配列を作り、欄に見えている文字が変わるたびに `Filter` で絞って番号を書き直す。`items` のシグナルが変わった時（非同期の検索の結果）だけ配列を作り直す。Avalonia の `AutoCompleteBox` も、元の一覧を `ItemFilter`・`TextFilter` で絞る（`Avalonia.Controls/AutoCompleteBox/AutoCompleteBox.cs` 1331〜1400 行目）。Avalonia は絞るたびに新しい `Collection` を作る（1362 行目）が、XylemUI は番号の配列を使い回す
- **見た目の口（決定（[行 PP1 の 2 巡目の問い 10](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)。`item` の形は [PR #1146 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1146#issuecomment-7474458238) で改めた））:** 行ごとの `item`（候補のシグナルを受ける `Func<IReadOnlySignal<T>, Element>`）と、一覧を包む `Panel` である（Select と同じ口）。選んでいる行は、行の根に疑似状態 `Selected` を付けて示し、アプリは `.Selected(PaintStyle)` で見せる。行の要素は、見えている行の数だけ作って使い回し、1 打では作り直さない
  - `item` の形（決定（[PR #1146 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1146#issuecomment-7474458238)）。オーナーの答えは「(a) シグナルを渡す (推奨)」）: 2 巡目の問い 10 は `Func<T, Element>` だったが、値の写しを受ける形では、使い回す行に別の候補を見せるたびに行の要素を作り直すことになり、上の「使い回し」と「測ること」の 4 の割り当て 0 を満たせない。評価の `RatingItem`（下の「評価」）と同じく `Func<IReadOnlySignal<T>, Element>` にする。部品は行ごとに `item` を 1 度だけ呼び、1 打では行のシグナルに候補を書くだけである。zed のコード補完の一覧も、見えている範囲の行だけを描く（`crates/editor/src/code_context_menus.rs` 966 行目の `uniform_list`、`crates/gpui/src/elements/uniform_list.rs` 482 行目）
  - 行の高さ（決定（[PR #1146 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1146#issuecomment-7474458238)）。オーナーの答えは「(a) すべて同じ高さ (推奨)」）: 行はすべて同じ高さとして、最初の行を測った高さで見える範囲を求め、上と下の空きの箱で残りの高さを持つ（zed の `uniform_list` が 1 行だけを測る形、`uniform_list.rs` 359〜368 行目）。高さの違う行は、行 P02e の仮想化の箱に任せる
  - `Selected` のビットは、行 B1 で `ushort` にした `PseudoState` の空き（10 ビット目）を使うので、ノードは大きくならない（`src/XylemUI.Core/Input/PseudoState.cs`、§2.13）
  - 見た目の置き場所（決定（[行 PP1 の 3 巡目の問い 23](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134)））: Checked・Open・DragOver と同じく `RareStyles` の 4 つ目の欄にする。重ねる順は、基本、Checked、Selected、Hovered、Pressed、Open、DragOver、フォーカスの 3 つ、Disabled である。`PseudoStyles` の大きさ（上限 344 バイト、`WindowInputTests.cs` 744 行目）は変わらず、珍しい見た目を持つノードの `RareStyles` が `PaintStyle?` 1 つ分大きくなる。`PseudoStyles` から別の箱を指す形は、参照 1 つ分で上限を超える。測るのは §7.3「ポップアップの 3 つの種類」の「測ること」の 9
- **開く時（決定（[行 PP1 の 2 巡目の問い 13](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)））:** 欄にフォーカスがある間に、利用者の入力（打鍵、貼り付け、変換の更新）で欄に見えている文字が変わった時に開く。アプリと部品が文字のシグナルに書いた時は開かない（上の「選んだ時」）。`IsOpen` を渡したアプリは、それに true を書いても開ける。閉じ方は §7.3 の種類 2 の表のとおりで、閉じた時は `IsOpen` に false を書く
- **0 件の時（決定（[行 PP1 の 2 巡目の問い 11](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)））:** 絞った結果が 0 件なら、ポップアップは開いたまま中身を `Hidden` にし、a11y の木とヒット領域から外し、欄の Expanded も外す。次の 1 打で候補が戻っても作り直さないので、割り当てない。隠した間は、§7.3 の旗 `candidates` も下ろす（旗は一覧が見えている間だけ立つ）。下ろすので、Enter は候補の無い `menu::Confirm` でなく欄の `text::Submit` に届き、Esc は欄とダイアログの行に届く。Flutter（`widgets/autocomplete.dart` 425 行目の `_canShowOptionsView`）と Avalonia（`AutoCompleteBox.cs` 1529〜1533 行目）は 0 件なら出さないので、利用者に見える振る舞いは同じである
- **選んでいる候補（決定（[行 PP1 の 2 巡目の問い 14](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）:** 開いた時と絞り直した時は、先頭の候補を選ぶ。上下キーで移り、端で止まる（§13.1 の Select の一覧と同じ）。Flutter の `RawAutocomplete` も先頭の番号 0 から始め（`widgets/autocomplete.dart` 392 行目）、端で止め（542 行目）、Enter でその候補を選ぶ（517 行目）
- **スレッドと引数:** 部品の関数は UI スレッドで呼ぶ（§2.12）。null の関数・シグナル・options は `ArgumentNullException`。`MaxDropDownHeight` が正でなければ、init アクセサーで `ArgumentOutOfRangeException`
- **options の record の `ToString`:** `CandidateListOptions<T>` と §4.7 の `TextEditingValue` は、§0.1「record の文字」の形の `ToString` を書く（行 TH3）

**選ぶ組の残り（行 B2b。Grill は Issue #1595 の 1 巡目）:** §13.1「出す部品の範囲」の組 B2 のうち、行 B2a に入らなかった 5 つである。色の選択（ColorPicker）、ツリーから選ぶ Select（TreeSelect）、多段の Select（Cascader）、2 つの一覧の間で移す部品（Transfer）、フォントの選択（FontPicker）を扱う。オーナーの答えは、Issue #1595 の 11 のコメントにある（[決定（1）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7958314515)、[決定（2）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7958354237)、[決定（3）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7958399030)、[決定（4）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7958443894)、[決定（5）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7958702893)、[決定（6）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7959159835)、[決定（7）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7959244084)、[決定（8）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7959369261)、[決定（9）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7959626112)）。下の「問い N で決定」は、その問いの番号を指す。

決定（4）の最後の問いは、10・11・12・14・15・16・17 の 7 つの細部を 1 つの答えで聞いた。`consent` の規則は、これを決定として数えない。この 7 つは 1 つずつ聞き直し、決定（6）で決まった。下の「問い N で決定」は、決定（6）の答えを指す。オーナーに聞いていない作り手の案は「提案（オーナーの確認待ち）」と書く。アプリから見えない中の作りは「作り手の選択」と書き、理由を添える。

- **順番（問い 1 で決定）:** 5 つとも、行 G1（Gallery）の前に作る。
- **スレッド:** 5 つの部品と `HsvColor` の変換は、どれも UI スレッドで作り、UI スレッドで使う。部品の関数は、ほかの Primitive と同じく、作る時に `VerifyAccess` で確かめる。`IFontProvider.FontFamilies` は、FontPicker が UI スレッドから呼ぶ（§4.5）。
- **前に要る行:** 行 B4（Tree、ColumnView、ListBox、三つの状態のチェック）、行 B9（SearchField、TokenField、NumberBox）、行 B2a（Slider）、行 PP1（ポップアップ）、行 LC4（部品の文言）は済んでいる。色の面の絵は、Core の `GradientBrush`（線形と円錐、sRGB と Oklab）だけで描ける。テーマの TreeSelect と FontPicker の箱は、`Fluent.Select`（PR #1580）の見た目を使う。

**色の選択（ColorPicker）**

- **形（問い 2 で決定）:** 部分に分けて出し、テーマが既定の並びも出す。Primitive は、色の面 `ColorArea`、1 つの値を動かすスライダー `ColorSlider`、16 進の欄 `ColorHexField`、数値の欄 `ColorNumberField` の 4 つである。どれも同じ `Signal<HsvColor>` を受けるので、アプリは好きに並べられる。テーマの `Fluent.ColorPicker` は、この 4 つを WinUI と同じ順に並べ、WinUI と同じく見本の箱も置く（下の「色の選択のテーマ」、決定（17））。Fluent v9 も、部分を別々に出す（`microsoft/fluentui` `f9720c35ba` の `react-color-picker` の `renderColorPicker.tsx` 19〜23 行目は、文脈と子だけを描く）。WinUI（`microsoft-ui-xaml` `63a885f3d6`）は、1 つの部品の中で `Is*Visible` の 9 つの設定（`ColorPicker.idl` 15〜30 行目）を使い、要らない部分を隠す。
- **値（問い 3 で決定）:** 値は HSV で持つ。RGB との変換も出す。RGB で持つと、灰色の色相が消える。WinUI は値を RGB で持ち、色が変わるたびに HSV を作り直す（`ColorPicker.cpp` 310〜321 行目）。そのとき、灰色の色相は 0 になる（`ColorConversion.cpp` 74〜78 行目）。Fluent v9 の値は `HsvColor`（`types/color.ts` 1〜6 行目）である。Avalonia 12.1.4 は 2 つの値を交互に同期させる（`ColorView.cs` 113〜139 行目）。
- **色の面（問い 4 で決定）:** 四角だけを作る。横が彩度、縦が明度で、色相は別のスライダーで動かす。Fluent v9 も同じ軸である（`useColorArea.ts` 61〜65 行目）。輪の形と、軸の組み合わせを選ぶ設定（WinUI の `ColorSpectrumShape`・`ColorSpectrumComponents`、`ColorPicker.idl` 43〜46 行目）は作らない。既定の見た目の大きさは 300 × 300 で、面の根に置くので、アプリが大きさを渡せばそれに替わる（決定、[Issue #1595 のコメント 7994891644](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994891644)。Fluent v9 の最小の大きさ、`useColorAreaStyles.styles.ts` 33〜34 行目。Fluent v9 は最小なので小さくできないが、XylemUI はアプリが小さくできる。小さくできるのは、単体で置く `Fluent.ColorArea` だけである。`Fluent.ColorPicker` の中では、Fluent v9 の列と同じく 300 が下限のままである（`Fluent.ColorPicker.cs` 22 行目）。
- **キー（問い 7 で決定し、決定（5）で大きな刻みを決め直した）:** 矢印で 1 ずつ動く。単位は、彩度と明度が 1%、色相が 1 度である。Ctrl と矢印では、決まった量だけ動く。彩度と明度は 10、色相は 30 である。WinUI は、色の名前が変わる所まで飛ぶ（`ColorHelpers.cpp` 89〜90 行目と 106 行目からの `FindNextNamedColor`）。Avalonia 12.1.4 も、画面の言語が英語の時だけ名前の変わる所まで飛ぶ。ほかの言語では、XylemUI と同じ 30 と 10 の決まった量で動く（`ColorPickerHelpers.cs` 334 行目と 349〜385 行目、`ColorHelper.cs` 53〜56 行目）。XylemUI は、言語で動きを変えない。端を越えて反対の端へ回るのは色相だけで、彩度と明度は端で止まる（決定（10）（Issue #1595 のコメント 7960052540））。WinUI の色の面は 3 つとも回る（`ColorSpectrum.cpp` 204 行目）が、彩度と明度は輪ではないので、回ると白から黒へ飛ぶ。Fluent v9 は 1% ずつ動くだけで、端で止まる（`useColorArea.ts` 108〜152 行目）。Home と End は、行 B2a の Slider の両端と同じく、彩度を 0 と 100 にする。明度と色相は変えない（決定（[Issue #1595 のコメント 7996898052](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7996898052)））。横の軸を動かすのは React Aria と同じだが、React Aria は端までではなく、大きな刻みの 10 だけ動かす（`adobe/react-spectrum` `5b5b089cd8` の `packages/react-aria/src/color/useColorArea.ts` 143〜164 行目、刻みは `packages/react-stately/src/color/Color.ts` 601 行目）。WinUI の色の面は矢印のほかのキーを受けない（`ColorSpectrum.cpp` 92〜97 行目）。Fluent v9 も矢印だけである（`useColorArea.ts` 113〜135 行目）。
- **16 進の欄（問い 5 と 6b で決定。桁の数は決定（7）の 6a で、確定の時は決定（9）で決定。`#` と大文字小文字は提案（オーナーの確認待ち））:** 透明度は後ろに書く（`#RRGGBBAA`）。読む時も、後ろの 2 桁を透明度として読む。行 B2a の SwatchPicker と同じ書き方である。WinUI は透明度を前に書く（`ColorConversion.cpp` 295〜307 行目の `#%08X`）。Avalonia の既定も、WinUI に合わせて前に書く（`ColorView.Properties.cs` 51 行目）。読める桁の数は、3・4・6・8 の 4 通りである（6a）。ただし、透明度を書かない欄（`IncludeAlpha` が `false`）は、4 桁と 8 桁の色だけを読み、透明度の桁を捨てる（下の「色の選択のテーマ」、[2026-12-23 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)）。3 桁と 4 桁は、1 桁ずつ 2 倍に広げて読む。`#` の有無と、大文字か小文字かは問わない。値は、Enter を押した時と、フォーカスが離れた時に決まる（決定（9））。WinUI は 1 文字打つたびに読める値を色にする（`ColorPicker.cpp` 963〜1003 行目の `OnHexTextChanging`）が、3 桁を読むので、「#123456」を打つ途中の「#123」で色が飛ぶ。読めない文字は、今の色の文字に戻す。3 桁と 6 桁の時と、透明度を書かない欄の 4 桁と 8 桁の時は、今の透明度を残す。Avalonia も、この 4 通りを読み（`ColorToHexConverter.cs` 157〜240 行目）、読めない時は戻す（`ColorView.cs` 37〜51 行目、245〜260 行目）。
- **数値の欄（問い 5 で決定）:** 赤・緑・青（0〜255）、色相（0〜359）、彩度・明度（0〜100）、不透明度（0〜100%）の欄を、行 B9 の NumberBox の上に作る。どの欄を出すかは、アプリが決める。テーマの既定の並びは、WinUI と同じく、16 進の欄と数値の欄をどちらも出す（WinUI の既定は `ColorPicker.idl` 26〜30 行目。決定（9）で決定）。RGB の欄を書き換えた結果が灰色になる時は、今の色相を残す。
- **読み上げ（問い 8 で決定）:** 色の面は、色の名前と、色相・彩度・明度の数値を読ませる。WinUI は役を Slider にして「2D slider」と伝え、値を「名前, Hue H, Saturation S, Value V」の 1 つの文にする（`ColorSpectrumAutomationPeer.cpp` 30〜59 行目、109〜129 行目、`Resources.resw` の `ValueStringColorSpectrumWithColorName`）。XylemUI も、役を Slider にして、同じ形の文を値に入れる。文の形は、行 LC4 の差し込みのある 1 つのメッセージにする（提案（オーナーの確認待ち））。スライダーは、行 B2a の Slider の範囲の値を使い、名前を「色相」「彩度」「明度」「不透明度」（英語は Hue、Saturation、Value、Opacity）にする。値の 100 が不透明なので、「透明度」ではなく「不透明度」とする（決定（11）（Issue #1595 のコメント 7960148475））。アプリが名前を付けた時は、アプリの名前を使う。
- **色の名前（決定（5）で決定。名前の数 29 は決定（9）で決定。区切りの値は[Issue #1595 のコメント 7994938836](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)で決定）:** 色の名前の表は、XylemUI が持つ。Windows の `ColorHelper.ToDisplayName` は使わない。Avalonia 12.1.4 も自分の表を持ち、CSS の名前付きの色のうち最も近いものの名前を返すが、英語だけである（`ColorHelper.cs` 53〜56 行目、63 行目から）。名前は英語と日本語だけを持ち、ほかの言語は英語に落とす（決定（8）で決定）。§4.11「部品の文言」の、Flutter に対応する文が無いメッセージの決まりと同じである。決定（5）の「すべての言語に訳す」は、Flutter に色の名前が無いことを示さずに聞いたので、決定（8）で聞き直した。名前は次の 29 である（決定（9））。Avalonia の約 140 の名前（CSS の名前付きの色）にしない。
  - 色みのある 8 つ: 赤（色相 345〜15 度）、橙（15〜45）、黄（45〜70）、緑（70〜165）、青緑（165〜195）、青（195〜255）、紫（255〜290）、桃（290〜345）。
  - それぞれに「明るい」と「暗い」の 2 つを足して、24 になる。明度 80% 以上で彩度 50% 未満を「明るい」、明度 45% 未満を「暗い」とする。
  - 色みの無い 5 つ: 黒、暗い灰色、灰色、明るい灰色、白。彩度が 15% 未満の時は、明度で 5 つに分ける（15% 未満が黒、40% 未満が暗い灰色、65% 未満が灰色、85% 未満が明るい灰色、85% 以上が白。区切りは決定、[Issue #1595 のコメント 7994938836](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)。15% から 85% までを 3 つの灰色に等しく分ける形（38%・62%）は退けた）。色みのある色でも、明度が 15% 未満なら黒とする。
  - **形容詞の変わる言語:** 「明るい」と「緑」を差し込みで組み合わせない。29 の名前は、それぞれ 1 つのメッセージにする。ロシア語の「светло-зелёный」や、ドイツ語・ポーランド語の性による語尾の変化は、訳す人が 1 つの語句として書く。組み合わせの数が少ないので、メッセージを分けても数は増えすぎない。
- **文言（行 LC4。英語と日本語だけ。決定（8）で決定。色の名前の区切りは上の提案のとおり）:** 40 の鍵を足す。ほかの言語は英語に落とす（§4.11「Flutter に対応する文が無いメッセージ」）。

  | 鍵 | 英語 | 日本語 | 使う所 |
  | --- | --- | --- | --- |
  | `colorNameRed` | "Red" | 「赤」 | 色の面の値の文の {name} |
  | `colorNameLightRed` | "Light red" | 「明るい赤」 | 色の面の値の文の {name} |
  | `colorNameDarkRed` | "Dark red" | 「暗い赤」 | 色の面の値の文の {name} |
  | `colorNameOrange` | "Orange" | 「橙」 | 色の面の値の文の {name} |
  | `colorNameLightOrange` | "Light orange" | 「明るい橙」 | 色の面の値の文の {name} |
  | `colorNameDarkOrange` | "Dark orange" | 「暗い橙」 | 色の面の値の文の {name} |
  | `colorNameYellow` | "Yellow" | 「黄」 | 色の面の値の文の {name} |
  | `colorNameLightYellow` | "Light yellow" | 「明るい黄」 | 色の面の値の文の {name} |
  | `colorNameDarkYellow` | "Dark yellow" | 「暗い黄」 | 色の面の値の文の {name} |
  | `colorNameGreen` | "Green" | 「緑」 | 色の面の値の文の {name} |
  | `colorNameLightGreen` | "Light green" | 「明るい緑」 | 色の面の値の文の {name} |
  | `colorNameDarkGreen` | "Dark green" | 「暗い緑」 | 色の面の値の文の {name} |
  | `colorNameCyan` | "Cyan" | 「青緑」 | 色の面の値の文の {name} |
  | `colorNameLightCyan` | "Light cyan" | 「明るい青緑」 | 色の面の値の文の {name} |
  | `colorNameDarkCyan` | "Dark cyan" | 「暗い青緑」 | 色の面の値の文の {name} |
  | `colorNameBlue` | "Blue" | 「青」 | 色の面の値の文の {name} |
  | `colorNameLightBlue` | "Light blue" | 「明るい青」 | 色の面の値の文の {name} |
  | `colorNameDarkBlue` | "Dark blue" | 「暗い青」 | 色の面の値の文の {name} |
  | `colorNamePurple` | "Purple" | 「紫」 | 色の面の値の文の {name} |
  | `colorNameLightPurple` | "Light purple" | 「明るい紫」 | 色の面の値の文の {name} |
  | `colorNameDarkPurple` | "Dark purple" | 「暗い紫」 | 色の面の値の文の {name} |
  | `colorNamePink` | "Pink" | 「桃」 | 色の面の値の文の {name} |
  | `colorNameLightPink` | "Light pink" | 「明るい桃」 | 色の面の値の文の {name} |
  | `colorNameDarkPink` | "Dark pink" | 「暗い桃」 | 色の面の値の文の {name} |
  | `colorNameBlack` | "Black" | 「黒」 | 色の面の値の文の {name} |
  | `colorNameDarkGray` | "Dark gray" | 「暗い灰色」 | 色の面の値の文の {name} |
  | `colorNameGray` | "Gray" | 「灰色」 | 色の面の値の文の {name} |
  | `colorNameLightGray` | "Light gray" | 「明るい灰色」 | 色の面の値の文の {name} |
  | `colorNameWhite` | "White" | 「白」 | 色の面の値の文の {name} |
  | `colorAreaLabel` | "Color picker" | 「カラー ピッカー」 | 色の面の既定の名前（[2026-12-23 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1632#issuecomment-7979978462)。WinUI の `AutomationNameColorSpectrum`） |
  | `colorModelLabel` | "Color model" | 「カラー モデル」 | RGB と HSV を切り替える欄の名前（[2026-12-23 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1632#issuecomment-7979978462)。WinUI の `AutomationNameColorModelComboBox`） |
  | `colorAreaValueLabel` | "{name}, Hue {hue}, Saturation {saturation}, Value {value}" | 「{name}、色相 {hue}、彩度 {saturation}、明度 {value}」 | 色の面の値（読み上げ） |
  | `colorChannelHueLabel` | "Hue" | 「色相」 | スライダーと数値の欄の既定の名前 |
  | `colorChannelSaturationLabel` | "Saturation" | 「彩度」 | スライダーと数値の欄の既定の名前 |
  | `colorChannelValueLabel` | "Value" | 「明度」 | スライダーと数値の欄の既定の名前 |
  | `colorChannelAlphaLabel` | "Opacity" | 「不透明度」 | スライダーと数値の欄の既定の名前 |
  | `colorChannelRedLabel` | "Red" | 「赤」 | スライダーと数値の欄の既定の名前 |
  | `colorChannelGreenLabel` | "Green" | 「緑」 | スライダーと数値の欄の既定の名前 |
  | `colorChannelBlueLabel` | "Blue" | 「青」 | スライダーと数値の欄の既定の名前 |
  | `colorHexLabel` | "Hex" | 「16 進数」 | 16 進の欄の既定の名前 |

- **描き方（測った。spike の枝 `spike/b2b-font-color` の commit `e2eaeb7035` の `tests/XylemUI.Rendering.D3D11.Tests/ColorGradientSpike.cs`。merge しない枝）:** 色の面は 3 つの層で描く。純色の色相、左から右へ白（透明度 1 → 0）、上から下へ黒（透明度 0 → 1）である。D3D11 の後ろのバッファーは B8G8R8A8_UNORM なので、重ねは sRGB の符号化された値の上で行われる。この 3 つの層は、その空間で V·((1−S)+S·H) と同じになり、正しい HSV である。WARP で、200×120 の面を正しい HSV（8 ビットに丸めた値）と比べた（spike の枝 `spike/b2b-font-color` の `ColorGradientSpike`。マージしない）。
  - 色の面（色相 0・17・120・200・299 の 5 つ）: 1 つのチャンネルの差は最大 2、平均 0.24〜0.43 である。差が 1 を超えた画素は、24000 画素のうち最大 198 だった。2 を超えた画素は無かった。
  - 色相のスライダー（7 つの点の線形）と色相の輪（7 つの点の円錐）: 最大 1、平均 0.42。
  - 彩度と明度のスライダー: 最大 1〜2。
  - Oklab で描いた色の面は、sRGB と同じ結果だった。どの層も 1 つの色の透明度だけを変えるので、色の空間で結果は変わらない。いくつもの色の点を持つスライダーでは色の空間で結果が変わるが、Oklab のスライダーは測っていない。スライダーは sRGB で描く。

```csharp
namespace XylemUI;

public readonly record struct HsvColor
{
    public HsvColor(float hue, float saturation, float value, float alpha = 1);
    public float Hue { get; }        // 0 以上 360 未満の度
    public float Saturation { get; } // 0〜1
    public float Value { get; }      // 0〜1
    public float Alpha { get; }      // 0〜1
    public static HsvColor FromColor(Color color);                  // 灰色の色相は 0
    public static HsvColor FromColor(Color color, float hueAtGray); // 灰色の時は hueAtGray を残す
    public Color ToColor();
}

namespace XylemUI.Primitives;

public enum HsvChannel : byte { Hue, Saturation, Value, Alpha }
public enum ColorComponent : byte { Red, Green, Blue, Hue, Saturation, Value, Alpha }

public readonly record struct ColorAreaLook(IReadOnlySignal<HsvColor> Color);
public readonly record struct ColorSliderLook(IReadOnlySignal<HsvColor> Color, HsvChannel Channel, SemanticsOrientation Orientation);

public sealed record ColorAreaOptions
{
    public Func<ColorAreaLook, Element>? Look { get; init; } // null は上の 3 つの層
    public Func<Element>? Thumb { get; init; }
}

public sealed record ColorSliderOptions
{
    public SemanticsOrientation Orientation { get; init; } = SemanticsOrientation.Horizontal;
    public Func<ColorSliderLook, Element>? Track { get; init; }
    public Func<Element>? Thumb { get; init; }
}

public sealed record ColorHexFieldOptions
{
    public bool IncludeAlpha { get; init; } // true で #RRGGBBAA を書く
}

public static partial class Primitive
{
    public static Element ColorArea(Signal<HsvColor> color, ColorAreaOptions? options = null);
    public static Element ColorSlider(Signal<HsvColor> color, HsvChannel channel, ColorSliderOptions? options = null);
    public static Element ColorHexField(Signal<HsvColor> color, ColorHexFieldOptions? options = null);
    public static Element ColorNumberField(Signal<HsvColor> color, ColorComponent component);
}

// 色の面のキー（§7「既定のキーと動作」）。Large は Ctrl の 10% の刻み
public abstract class ColorAreaAction : IAction { public bool Large { get; set; } }
public static class ColorAreaActions { /* Left, Right, Up, Down */ }

public static partial class PrimitiveKeyBindings
{
    public const string ColorSliderContext = "ColorSlider"; // Slider のキーに、Ctrl と矢印の大きな刻みを足す
    public const string ColorAreaContext = "ColorArea";
}
```

`ColorArea`、`ColorHexField`、`ColorNumberField` の名前と、スライダーで動かすもの（`HsvChannel`）と数値の欄で編むもの（`ColorComponent`）を別の型にすることは、決定（11）（Issue #1595 のコメント 7960148475）で決めた。スライダーで動かすものの名前 `HsvChannel` は、[Issue #1595 のコメント 7996461398](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7996461398)で決めた（WinUI の `ColorPickerHsvChannel` と同じ考えで、7 つを持つ `ColorComponent` と名前で見分けられる）。`ColorSlider`、`HsvColor`、`ColorComponent` という名前そのものは、提案（オーナーの確認待ち）である。別の案は、`ColorChannelSlider`（スライダー）、`ColorHsv`（値）、`ColorNumberChannel`（数値の欄で編むもの）である。`ColorArea`・`ColorSlider` は Fluent v9 と、`HsvColor` は Avalonia と同じ名前である。

**色の選択のテーマ（Fluent.ColorPicker）**

部品の見た目は Fluent v9（`microsoft/fluentui` `f9720c35ba` の `packages/react-components/react-color-picker/library/src`。下の表の「Fluent」はこの下のファイル）から取る。Fluent v9 の ColorPicker は、部品を縦に並べる入れ物だけで（`ColorPicker/useColorPickerStyles.styles.ts` 16〜20 行目）、見本の箱と数値の欄を持たない。既定の並びと、Fluent v9 に無いものは、WinUI（`microsoft-ui-xaml` `63a885f3d6` の `controls/dev/ColorPicker`。表の「WinUI」）から取る。

- **出すもの:** `Fluent.ColorPicker` が既定の並びを出す。並べた部分を 1 つずつ使えるように、`Fluent.ColorArea`・`Fluent.ColorSlider`・`Fluent.ColorHexField`・`Fluent.ColorNumberField` も出す（名前は Primitive と同じ。提案（オーナーの確認待ち））。

```csharp
public static partial class Fluent
{
    public static Element ColorPicker(Signal<HsvColor> color, ColorPickerOptions? options = null);
    public static Element ColorArea(Signal<HsvColor> color);
    public static Element ColorSlider(Signal<HsvColor> color, HsvChannel channel,
        SemanticsOrientation orientation = SemanticsOrientation.Horizontal);
    public static Element ColorHexField(Signal<HsvColor> color, ColorHexFieldOptions? options = null);
    public static Element ColorNumberField(Signal<HsvColor> color, ColorComponent component);
}

public sealed record ColorPickerOptions
{
    public bool ShowsPreview { get; init; } = true;   // 見本の箱（決定（17））
    public bool IncludeAlpha { get; init; }           // 不透明度のスライダーと欄、16 進の 8 桁（決定（17））
}
```

テーマの部分は、Primitive の部分に見た目を渡して作る。16 進の欄と数値の欄の箱は `Fluent.TextField` と `Fluent.NumberBox` で描く。そのため、Primitive の `ColorHexFieldOptions` と `ColorNumberField` に、箱を作る関数を受ける internal の口を足す（`ColorHexFieldOptions.Field`、`ColorNumberField` の引数 `box`）。

- **見本の箱（[決定（17）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7974525929)の問い 1）:** 既定で出す。色の面の右に、幅 44 で、間を 12 空けて置き、高さは色の面と同じにする（WinUI の `ColorPicker.idl` 18〜19 行目の `IsColorPreviewVisible` の既定 true、`ColorPicker.xaml` 219 行目）。透明度のある色では、下に市松模様を敷く（同じファイルの 230 行目）。アプリは設定で消せる。
- **不透明度（決定（17）の問い 2）:** 不透明度のスライダーと欄は、既定では出さない。アプリが設定で出す（WinUI の `IsAlphaEnabled` は既定が false で、`ColorPicker.cpp` 462 行目と 473 行目で、どちらも出さない）。
- **不透明度を出さない時の値（WinUI に合わせる。4 桁と 8 桁の読み方は[2026-12-23 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)で決定。ほかは提案（オーナーの確認待ち））:**
  - 外から来た値の透明度は、そのまま残す。見本の箱と、色の面のつまみは、その透明度で描く。WinUI も、値の透明度をそのまま持ち（`ColorPicker.cpp` 319 行目）、見本を値の色で塗る（同じファイルの 564〜566 行目）。
  - 16 進の欄は 6 桁で書く（WinUI の `GetCurrentHexValue`、1017 行目）。
  - 16 進の欄で打った 3 桁と 6 桁は、ほかの所と同じく今の透明度を残す（上の「16 進の欄」の規則のまま。スライダーと色の面も値の透明度を変えないので、打った時だけアプリの透明度が消えることがない）。WinUI は、不透明度を出さない時に打った色を不透明にする（`ColorPicker.cpp` 990 行目と 1001 行目）。この形は退けた（`docs/design-decisions.md`「色の選択のテーマ（行 B2b）」）。
  - 4 桁と 8 桁は、不透明度を出さない時は色だけを読み、透明度の桁を捨てる（[2026-12-23 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)「色だけを読む」）。値の透明度は、3 桁と 6 桁の時と同じく今のまま残すので、見えない透明度は変わらない。WinUI の `HexToRgb` も、8 桁を渡されると透明度の 2 桁を捨て、残りの 6 桁を色として読む（`controls/dev/Common/ColorConversion.cpp` 250〜254 行目と 286〜292 行目）。WinUI の欄は 7 文字までなので、8 桁は打てない（`ColorPicker.xaml` 419 行目）。
  - このため、16 進の欄の設定 `ColorHexFieldOptions.IncludeAlpha` は、書き方と読み方の両方を決める。`false`（既定）では 6 桁で書き、3・4・6・8 桁の色だけを読む。`true` では 8 桁で書き、4 桁と 8 桁の透明度も読む。

| 部分 | 値 | 出どころ |
| --- | --- | --- |
| 並び | 縦に、色の面（と見本）、色相のスライダー、不透明度のスライダー（出す時）、文字の欄の順。間は 4（`spacingVerticalXS`） | Fluent `ColorPicker/useColorPickerStyles.styles.ts` 19 行目。順は WinUI `ColorPicker.xaml` 213〜259 行目 |
| 色の面 | 最小 300 × 300、枠 1（`colorNeutralStroke1`）、角 4（`borderRadiusMedium`）、下に 6（`spacingVerticalSNudge`） | Fluent `ColorArea/useColorAreaStyles.styles.ts` 25・33〜34・36・94〜96 行目 |
| 色の面のつまみ | 20 の円。枠 1（`colorNeutralForeground4`）、影 `shadow4`、内側に 2 の輪（`colorNeutralBackground1`）、塗りは今の色（透明度を含む） | 同じファイルの 32・45〜53・57〜64 行目、`ColorArea/useColorArea.ts` 163 行目 |
| スライダー | 最小の高さ 32、横の最小の幅 200（縦は最小の高さ 280）。レールの太さ 20、角 4、外に 1 の線（`colorTransparentStroke`） | Fluent `ColorSlider/useColorSliderStyles.styles.ts` 38・39・44・51・82〜84・93・150〜153 行目 |
| 色相のレール | 左から右へ、赤・黄・緑・水色・青・紫・赤 | 同じファイルの 16〜25 行目、`ColorSlider/useColorSlider.ts` 103 行目（`-90deg` で、最初の点が右の端） |
| 彩度・明度のレール | 左が 0、右が 1 の、今の色の線形 | 同じファイルの 26 行目、`useColorSlider.ts` 107〜121 行目 |
| スライダーのつまみ | 色の面のつまみと同じ形。色相のつまみは純色（彩度・明度 100%）、ほかは今の色 | 同じファイルの 115〜139 行目、`useColorSlider.ts` 105〜106 行目 |
| 不透明度のレール | 透明から今の不透明な色への線形を、市松模様の上に描く。枠 1（`colorNeutralStroke1`） | Fluent `AlphaSlider/useAlphaSliderStyles.styles.ts` 24〜25 行目、`AlphaSlider/useAlphaSliderState.ts` 49 行目 |
| 不透明度のつまみ | 地は `colorNeutralBackground1`、その上に透明度を含む今の色 | 同じファイルの 33〜37 行目、`useAlphaSliderState.ts` 46〜48 行目 |
| 市松模様 | 4 の四角を互い違いに、`SystemListLowColor` の色で塗る。Fluent v9 は外の画像（`transparent-pattern.png`）を読むので使わない | WinUI `ColorHelpers.cpp` 9 行目と 389 行目、`ColorPicker.xaml` 12 行目。Fluent `useAlphaSliderStyles.styles.ts` 10 行目 |
| フォーカス | つまみの枠を 2 にし、`colorStrokeFocus2` で描く | Fluent `useColorSliderStyles.styles.ts` 172〜176 行目、`useColorAreaStyles.styles.ts` 66〜73 行目 |
| 文字の欄 | 左上に RGB と HSV を切り替える `Fluent.Select`（幅 120、既定は RGB）、右上に 16 進の欄（幅 132）。その下に、幅 120 の数値の欄を 12 ずつ空けて並べ、右に 8 空けて名前の文字を置く。不透明度の欄は、出す時に最後に置く | WinUI `ColorPicker.xaml` 352〜419 行目 |
| ハイコントラスト | 色の面・レール・つまみの色は、ハイコントラストでも変えない。枠と線は、トークンのハイコントラストの値（`colorNeutralStroke1` と `colorTransparentStroke` は CanvasText、`colorStrokeFocus2` は Highlight）で描く | Fluent `useColorAreaStyles.styles.ts` 27・49 行目と `useColorSliderStyles.styles.ts` 81・126 行目の `forcedColorAdjust: 'none'` |

- **市松模様の描き方（作り手の選択。見た目は四角を 1 つずつ塗るのと同じで、塗る回数だけが違う）:** Core の塗りには、模様を繰り返す種類が無い。部品の描く関数（`Draw`）で、長い向きに沿った帯を並べる。帯は、入れ物の `Overflow` の切り抜きで角に合わせて切る（この切り抜きは、枠の内側の角の丸みに従う。`WindowFrames.cs` の切り抜きを積む所）。帯の幅は 4 で、帯ごとに、4 ごとに透明と `SystemListLowColor` が切り替わる線形の勾配（同じ位置に色の点を 2 つ置く）で塗り、隣の帯は切り替えを 4 ずらす。四角を 1 つずつ塗ると、44 × 300 の見本で 11 × 75 ÷ 2 ≒ 413 個、200 × 20 のレールで 125 個になるが、帯なら 11 個と 5 個で済む。2 つの位相の勾配は、描く関数ごとに最後の長さの分を持ち、長さか向きが変わった時だけ作り直す。値が変わっても描く関数は変わらない（色の層は別の要素に置く）。色の面とスライダーのキーで色を動かすフレームの割り当ては、0 B である（`FluentColorPickerTests`）。
- **使えない時（決定、[Issue #1595 のコメント 7995415039](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7995415039)）:** Fluent v9 の色の部品には、使えない時の見た目が無い。WinUI はつまみを `ControlStrongFillColorDisabled` で塗る（`ColorPicker_themeresources.xaml` 8 行目）。XylemUI は、`Fluent.Slider` の使えない時と同じく、つまみを `colorNeutralForegroundDisabled` で塗り、色の面とレールの色はそのまま残す。
- **幅:** 色の面とスライダーは、`Fluent.ColorPicker` の幅いっぱいに伸びる。色の面は 300 より狭くならず、高さは 300 のままである。見本の箱は 44 のまま右の端に置く。Fluent v9 の `ColorPicker` は子を幅いっぱいに伸ばす縦の並びで、色の面が持つのは最小の幅だけである（Fluent `ColorPicker/useColorPickerStyles.styles.ts` 16〜20 行目、`ColorArea/useColorAreaStyles.styles.ts` 33 行目）。1 つで使う `Fluent.ColorArea` は 300 × 300 で、アプリが大きさを替えられる。
- **確かめ方:** `FluentColorPickerTests` が、並び・幅・値・割り当て 0 と、明・暗・ハイコントラストの golden（`fluent-color-picker-*.png`）を確かめる。読み上げは、`SampleSpeechTests.Colors_WalkedWithTheKeys_ReadsTheNamesAndValues` が `samples/Colors` を NVDA で日本語と英語で読む。
- **不透明度の欄:** WinUI は「100%」と `%` を付けて書く（`ColorPicker.cpp` 624 行目）。XylemUI の数値の欄は数だけを書き、名前の「不透明度」で伝える（決定、[Issue #1595 のコメント 7994891644](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994891644)）。値は 0〜100 の数（上の「数値の欄」の「不透明度（0〜100%）」）で、`%` を欄の文字に入れると、打つ時に `%` を消すか残すかの決まりが要り、数を読む NumberBox の規則から外れる。単位は、欄の右に置く名前の文字の側で伝える。

**ツリーから選ぶ Select（TreeSelect）**

- **複数を選んだ時に箱に出すもの（問い 9 で決定）:** 3 通りから選べ、既定は下の項目だけを出す。Ant Design 5.29.3 の `showCheckedStrategy` と同じで、既定は `SHOW_CHILD` である（`tree-select/index.en-US.md` 69 行目、rc-tree-select v5.27.0 の `strategyUtil.ts` 5〜7 行目）。複数を選ぶ形は、行 B4 のツリーの三つの状態のチェック（`TreeOptions.Checked` と `LinkChecks`）を使う。箱の中のタグは、Primitive ではアプリが渡す関数（`tag`）で作る。テーマの `Fluent.TreeSelect` は、行 B9 の TokenField のトークンの見た目でタグを描く。
- **読み上げ（問い 10 と[決定（12）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973288264)で決定。値の名前と形は作り手の選択で、§4.4.1 の `Current` と同じ形に従う）:** 箱は ComboBox で、開く一覧はツリーである。APG（`w3c/aria-practices` `cd214bd34a`）は、一覧がツリーの時に `aria-haspopup="tree"` にすると書く（`combobox-pattern.html` 410〜411 行目）。Ant は、箱を listbox の一覧を持つ combobox として伝える（rc-select v14.16.8 の `Input.tsx` 74〜76 行目）。その一覧の役は tree である（rc-tree v5.13.1 の `NodeList.tsx` 332 行目）。XylemUI は、APG のとおり、一覧がツリーであることを箱にも書く（決定（12））。Core に `AccessibilityInfo.Popup`（`SemanticsPopup.Tree`）を足し、Windows は AccessKit の `has_popup` から UIA の AriaProperties の `haspopup=tree` を出す（§4.4.1「行の例外」）。キーは、APG の「Tree Popup Keyboard Interaction」（同じファイル 312 行目から）に従う。
- **検索（問い 11 の 2 つと決定（10）（Issue #1595 のコメント 7960052540）で決定。大文字と小文字の扱いは提案（オーナーの確認待ち））:** 合った項目の祖先を残し、合った項目の子孫もすべて残す（問い 11）。検索の間はすべてを開き、検索を消すと前の開き方に戻る（決定（10）（Issue #1595 のコメント 7960052540））。検索は部分一致で、大文字と小文字を区別しない（提案。別の案は区別する形で、その時は「tokyo」で「Tokyo」が見つからない）。Ant の形である（rc-tree-select の `useFilterTreeData.ts` 25〜42 行目、`OptionList.tsx` 155〜158 行目）。検索は、1 つを選ぶ時は既定で使わず、複数を選ぶ時は使う（Ant の `tree-select/index.en-US.md` 70 行目）。
- **1 件も合わない時の読み上げ（決定、[Issue #1742](https://github.com/YUKIKEDA/XylemUI/issues/1742)）:** ツリーの下に出す `noResultsFound` の文を、PropertyGrid と同じ Polite の live の領域にし、出た時に 1 回読み上げる。検索の間もフォーカスは欄に残るので、文を出すだけでは画面を見ない人に伝わらない。続けて打った文字でも 1 件も合わなければ、同じノードと同じ文のままなので、もう一度は読まない。合う節が出ると文は消え、次に 0 件になった時にまた読む。live の設定は、役 Text を持つ文のノードに付ける。役の無い入れ物に付けると、a11y の木に入らず読まれない。Flutter は、候補の有無が変わった時に知らせる（3.47.8 の `widgets/autocomplete.dart` 446〜454・501〜503 行目）。Fluent v9 の Combobox と Ant の Select は、文を一覧に出すだけで知らせない
- **検索の文字を打つ場所（[決定（14）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973367258)で決定。キーの細部は提案（オーナーの確認待ち））:** 検索が有効な時は、箱の中に文字を打つ。1 つを選ぶ形では値の表示の後ろに、複数を選ぶ形ではタグと「+N」の後ろに、行 B9 の TextField を置く。Ant の形である（rc-select の `BaseSelect/index.tsx` 496 行目）。文字がある間は、1 つを選ぶ形の値の表示を隠す（rc-select v14.16.8 の `SingleSelector.tsx` 61 行目と 119 行目）。この時の箱は、利用者が文字を打てる ComboBox（行 B9 の「候補の一覧を付けた欄の役」と同じく、欄自身が ComboBox で、`Editable`）で、`Popup` は Tree である。フォーカスは欄に残り、ツリーの行はフォーカスを取らない。欄の `ActiveDescendant` が、ツリーの「今の行」を指す。今の行は、行の見た目の `IsSelected` で示す。APG のツリーの一覧が「動いた先を選ぶ」と書く形である。キーは、Ant が欄から一覧へ渡すものに合わせる（rc-tree-select v5.27.0 の `OptionList.tsx` 274〜300 行目）。上下の矢印・PageUp・PageDown は今の行を動かし、左右の矢印は今の節を閉じる・開く（ツリーのキーと同じ）。Enter は、1 つを選ぶ形では今の行を選んで閉じ、複数を選ぶ形では今の行のチェックを切り替える。Esc と Alt+↑ は閉じる。Tab と Shift+Tab は、検索の有無によらず、ツリーを閉じて、箱から次（前）の部品へフォーカスを移す。Select の一覧と同じで、Avalonia の ComboBox も Tab で閉じる（`ComboBox.cs` 277〜280 行目）。Home と End は欄の文字のキーのままにする（提案。別の案は Home と End もツリーに渡す形で、その時は欄の中でキャレットを端に動かせない）。閉じた欄では、↓ と Alt+↓ と文字を打つことが開く。今の行は、開いた時と検索の文字が変わった時に決める。検索の文字があれば、合った最初の選べる節である。無ければ、1 つを選ぶ形では値の節、それ以外は最初の行である（rc-tree-select の `OptionList.tsx` 247〜266 行目）。閉じると検索の文字を空にする（提案。rc-select の既定の形）。合う節が無い時は、一覧に `noResultsFound` の文字（「No results found」/「一致する検索結果はありません」）を出す。
- **検索の間のチェック（決定、[Issue #1595 のコメント 7994891644](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994891644)）:** 複数を選ぶ形のチェックのつながりは、検索が隠した節を含めて、木の全体で数える。検索中に親をチェックすると、隠れた子孫もチェックされる。祖先の状態も、見えている子でなく、すべての子から決める。rc-tree-select は、絞る前のデータの全体でチェックをつなぐ（`TreeSelect.tsx` 228 行目の `useDataEntities(mergedTreeData)` と `useCheckedKeys.ts` 23〜27 行目）。ツリーに `LinkChecks` を渡すと、見えている子だけでつなぐことになるので、TreeSelect はツリーのつなぎを切り、自分で全体のチェックを数えてツリーに渡す（`TreeOptions` の内部の `CheckOf` と `ToggleCheck`）。
- **選べない節のチェック（[決定](https://github.com/YUKIKEDA/XylemUI/pull/1606#issuecomment-7978007153)）:** 複数を選ぶ形で親のチェックを切り替えても、選べない節（`IsEnabled` が `false`）のチェックは変えない。選べない節の下の節にも、親の切り替えは届かない。親の状態は、選べる子だけで数える。選べない節と、子がすべて選べない節の状態は、その節のキーがチェックの集合にあるかで決める。親を外しても、チェックされた選べない子はそのまま残り、箱にはそのタグが出る（× は付かない）。Ant Design の形である（rc-tree-select v5.27.0 が使う rc-tree v5.13.1 の `src/utils/conductUtil.ts`。付ける時は 47〜53 行目、外す時は 119〜131 行目で、選べない子を飛ばす。親の状態は 58〜89 行目・135〜162 行目で、選べない子を除いて数え、選べない親は数えない）。行 B4 のツリーの `LinkChecks` は、この行では変えない
- **開いた時のフォーカス（決定、[Issue #1595 のコメント 7994938836](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)）:** 検索を使わない形では、開くとフォーカスがツリーに入る。1 つを選ぶ形では値の行、それ以外は最初の行である。行 B1 の Select が値の行にフォーカスを置く形と同じである。値の節が閉じた節の下にある時は、その祖先を開いてから開く（退けた案は、Ant のように祖先を開かず、最初の行に置く形。rc-tree-select は値の行へスクロールするだけで、`OptionList.tsx` 99〜103 行目、閉じた節の下の行は見えない）。
- **箱に出すもの（[決定（13）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973326363)で決定。設定の名前は作り手の選択で、決定（13）の Select の形の関数に従う）:** 1 つを選ぶ形の箱は、既定で値の節の文字を出す。アプリは、設定の関数（`Label`）で、出すものを替えられる。Ant の TreeSelect は `treeNodeLabelProp`（`tree-select/index.en-US.md` 90 行目）で出す項目を替え、Select は `labelRender`（`select/index.en-US.md` 132 行目）で出すものを関数で作る。XylemUI は、Select の形の関数にする。複数を選ぶ形で `MaxTags` を超えた分は、部品が「+3」の形で出す（文言 `treeSelectMoreTagsLabel`。Ant の `maxTagPlaceholder` の既定と同じ）。タグは横に並べる。
- **名前の付け方（提案（オーナーの確認待ち））:** 検索を使わない形では、アプリが箱に付けた名前が ComboBox の名前になる。検索を使う形では、ComboBox は箱の中の欄なので、名前はフォームの欄（行 B12 の `Field`）のラベルで付ける。行 B9 の枠付きの TextField や NumberBox と同じである。選んである項目は、名前か値で読み上げに伝える（§4.4.1「選択の箱の値」）。

```csharp
namespace XylemUI.Primitives;

public enum TreeSelectShown : byte { Children, Parents, All } // 既定は Children（問い 9）

public sealed record TreeSelectOptions<T, TKey> where TKey : notnull
{
    public TreeSelectShown Shown { get; init; }
    public bool? Search { get; init; }        // null は「複数の時だけ」。true の時、文字は箱の中に打つ（決定（14））
    public Func<T, Element>? Label { get; init; } // 1 つを選ぶ形の箱に出すもの。null は節の文字（決定（13））
    public int? MaxTags { get; init; }
    public Func<T, bool>? IsEnabled { get; init; }
    public Func<Element, Element>? Panel { get; init; }
    public float MaxDropDownHeight { get; init; } = 360;
}

public static partial class Primitive
{
    public static Element TreeSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren,
        Signal<TKey> value, Func<T, string> textOf, Func<TreeRowLook<T>, Element> row,
        TreeSelectOptions<T, TKey>? options = null) where TKey : notnull;

    public static Element TreeMultiSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> checkedKeys, Func<T, string> textOf, Func<TreeRowLook<T>, Element> row,
        Func<T, Element> tag, TreeSelectOptions<T, TKey>? options = null) where TKey : notnull;
}
```

引数の順は、行 B4 の `Tree` と `ColumnView` に合わせた。1 つを選ぶ形では、行 B1 の Select と同じく、値に合う項目が無い時は何も選んでいない形で出し、シグナルを書き換えない。名前と形は作り手の選択で、行 B4 の `Tree` と `ColumnView` の引数の順と、Select の options の形に従う。

**Fluent のツリーから選ぶ Select（`Fluent.TreeSelect`・`Fluent.TreeMultiSelect`）**

Fluent v9 にも WinUI にもこの部品は無い。上の TreeSelect に、Fluent の部品の見た目を組み合わせて被せる。箱は上の「Fluent の Select」の箱で、開いた一覧は Select の一覧の面と高さで、中の行は行 B4 の `Fluent.Tree` の行である。タグは行 B9 の `Fluent.TokenField` のチップである。Ant Design の TreeSelect も、Select の箱とタグを使う（rc-select v14.16.8 の `MultipleSelector.tsx`）。動作・キー・a11y は上の TreeSelect のまま変えない。

```csharp
namespace XylemUI.Theme.Fluent;

public static partial class Fluent
{
    public static Element TreeSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren,
        Signal<TKey> value, Func<T, string> textOf, Func<TreeRowLook<T>, Element> row,
        TreeSelectOptions<T, TKey>? options = null,
        InputAppearance appearance = InputAppearance.Outline, InputSize? size = null) where TKey : notnull;

    public static Element TreeMultiSelect<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> checkedKeys, Func<T, string> textOf, Func<TreeRowLook<T>, Element> row,
        Func<T, Element> tag, TreeSelectOptions<T, TKey>? options = null,
        InputAppearance appearance = InputAppearance.Outline, InputSize? size = null) where TKey : notnull;
}
```

`row` と `tag` は中身だけを作り、行とチップはテーマが作る。`appearance` と `size` は `Fluent.Select` と同じである。名前と引数の形は提案（オーナーの確認待ち）である。

| 部分 | 値 | 決め方 |
| --- | --- | --- |
| 箱 | `Fluent.Select` の箱（`InputDress` の Select の形）、最小の幅 250、後ろに chevron | 提案（オーナーの確認待ち） |
| 一覧の面と場所 | Select の一覧の面（`CandidateLook.Surface`）で、箱の 2 下 | 提案（オーナーの確認待ち） |
| 一覧の幅 | 面の外側の幅を箱の幅にし、それより広げない。Ant の `popupMatchSelectWidth` の既定（`true`）と同じである。ツリーは仮想の一覧なので、中身の幅では広がらない | 提案（オーナーの確認待ち） |
| 一覧の高さ | Select と同じで、面の外側で窓の高さの 80% まで。アプリが `MaxDropDownHeight` を渡せばその値。窓の高さが変われば追う | 提案（オーナーの確認待ち） |
| 行 | `Fluent.Tree` の行。1 つを選ぶ形は値の行に、検索の形は今の行に、選んだ地と棒を出す。複数を選ぶ形はチェックの箱を出す | 提案（オーナーの確認待ち） |
| タグ | `Fluent.TokenField` のチップ（高さ 20、`colorNeutralBackground3`、`FilledDarker` の箱では枠のチップ）。間は `spacingHorizontalXS` | 提案（オーナーの確認待ち） |
| タグの × | 付ける。押すと、その節のチェックを、ツリーの行の切り替えと同じ形で外す。選べない節のタグには付けない（rc-select v14.16.8 の `MultipleSelector.tsx` 115〜123・156 行目）。× はフォーカスを受けず、Tab で止まらない。押してもツリーは開かず、フォーカスも動かない。キーボードでは、開いたツリーの行でチェックを外す | [決定](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7976544104)（細部は提案（オーナーの確認待ち）） |
| 「+N」 | × の無いチップに入れる（rc-select の同じファイルの 181〜193 行目は、残りの数も同じタグの形で出す） | 提案（オーナーの確認待ち） |
| 結果が無い時の文字 | Body1 で `colorNeutralForeground2`。横に 16、上下に 6 の余白 | 提案（オーナーの確認待ち） |

Select の箱と一覧の面を使うので、テーマが Primitive の TreeSelect に渡す口が要る。`TreeSelectOptions` に、Select と同じ internal の口を足す。足すのは、箱の見た目（`Dress`・`Trailing`）、開く場所（`Placement`）、開いたツリーの幅と高さ（`TreeDress`）、スクロールバー（`ScrollBars`）、タグ（`Chip`・`RemoveContent`・`ChipsDress`）、「+N」（`Rest`）、結果が無い時の文字（`EmptyDress`）である。アプリには見えない。

**多段の Select（Cascader）**

- **途中の段を選べるか（問い 13 で決定）:** 既定では、一番下の項目まで進んだ時だけ値が決まる。設定で、途中の段でも決められる。Ant の `changeOnSelect`（`cascader/index.en-US.md` 56 行目、既定は false）である。rc-cascader v3.34.0 は、葉の時か、`changeOnSelect` の時か、複数を選ぶ時に選べる（`List.tsx` 126〜134 行目）。 途中の段をクリックすると、値をその道筋に決め、一覧は開いたまま次の列を出す。Enter は、どの段でも値を決めて一覧を閉じる。一番下の項目のクリックは、値を決めて閉じる（決定（15）、[Issue #1595 のコメント 7973406246](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973406246)）。
- **一覧の形（問い 12 で決定）:** 開く一覧は、行 B4 の ColumnView（`Signal<IReadOnlyList<TKey>> path`）を使う。値は道筋で、根から選んだ項目までのキーの並びである。rc-cascader の値も道筋である（`Cascader.tsx` 171〜172 行目）。
- **次の段の開き方（問い 14 で決定）:** 既定はクリックで開き、設定でホバーでも開く。Ant の `expandTrigger` で、既定は click である（`cascader/index.en-US.md` 69 行目、rc-cascader の `Column.tsx` 177〜181 行目）。
- **検索と箱の文字（問い 15 で決定。件数は決定（9）で決定。箱の文字は提案（オーナーの確認待ち））:** 検索の結果は、道筋を「A / B / C」とつないだ 1 行ずつで 1 列に出す（rc-cascader の `useSearchOptions.ts` 9〜10 行目）。件数に上限を置かない（決定（9））。結果の一覧は見える行だけを作るので、件数が多くても作る行は増えない。Ant は最大 50 件にする（`useSearchOptions.ts` 87〜89 行目、`useSearchConfig.ts` 12〜15 行目）。箱の中も、同じつなぎの文字で道筋を出す（Ant の `cascader/index.tsx` 96〜99 行目）。
- **1 件も合わない時の読み上げ（決定、[Issue #1742](https://github.com/YUKIKEDA/XylemUI/issues/1742)）:** 列の代わりに出す `cascaderNotFoundLabel` の文を、TreeSelect と同じ形で出た時に 1 回読み上げる（Polite）
- **結果の一覧の高さと、一覧の幅（提案（オーナーの確認待ち））:** 見える行だけを作る一覧は、自分の高さを持たない。そこで、検索の結果の一覧は、直前に出ていた列の高さにする。列がまだ並んでいない時は、Select の一覧の既定の上限と同じ 200 にする（`SelectOptions.MaxDropDownHeight`）。Ant は、列の高さを `dropdownHeight` で決め（v5.29.3 の `cascader/style/columns.ts` 56 行目）、検索の結果も同じ列の部品で 1 列に出す。開いた一覧の幅は、箱の幅より狭くしない。Select と、ツリーから選ぶ Select と同じ形である。
- **読み上げ（一覧が ColumnView であることは問い 12 で決定。箱の伝え方は提案（オーナーの確認待ち））:** rc-cascader は、列を menu、項目を menuitemcheckbox として伝える（`Column.tsx` 105 行目、159〜161 行目）。ColumnView は、ツリーとして伝える（`src/XylemUI.Primitives/ColumnView.cs` 205 行目）。提案は、箱を TreeSelect と同じく、ツリーが開く ComboBox として伝える形である（APG の `combobox-pattern.html` 410〜411 行目）。別の案は、箱を普通の一覧が開く ComboBox として伝える形で、その時は開く一覧の役（ツリー）と箱の伝え方が合わない。
- **複数を選ぶ形（決定（8）で決定）:** 作らない。Ant の Cascader には複数を選ぶ形もある（`cascader/index.en-US.md` 27 行目の Multiple）。ツリーから複数を選ぶ場面は、TreeMultiSelect が受け持つ。

```csharp
namespace XylemUI.Primitives;

public sealed record CascaderOptions<T>
{
    public bool ChooseAnyLevel { get; init; }  // 問い 13。既定は一番下だけ
    public bool OpenOnHover { get; init; }
    public string Separator { get; init; } = " / ";
    public bool Search { get; init; }
    public Func<T, bool>? IsEnabled { get; init; }
    public Func<Element, Element>? Panel { get; init; }
    public Func<CascaderResultLook<T>, Element>? ResultRow { get; init; }  // 決定（15）。既定はつないだ文字だけ
}

public readonly record struct CascaderResultLook<T>(IReadOnlyList<T> Path, string Text, IReadOnlySignal<bool> IsSelected, bool IsEnabled);

public static partial class Primitive
{
    public static Element Cascader<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren,
        Signal<IReadOnlyList<TKey>> path, Func<T, string> textOf, Func<TreeRowLook<T>, Element> row,
        CascaderOptions<T>? options = null) where TKey : notnull;
}
```

検索の結果の行の見た目は、アプリが `ResultRow` で作れる。渡さない時は、つないだ文字だけを出す（決定（15）、[Issue #1595 のコメント 7973406246](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973406246)）。`CascaderResultLook<T>` は、道筋の項目、つないだ文字、値の道筋かどうか、選べるかどうかを持つ。Cascader の型・引数・選択肢の名前と形は、ほかは作り手の選択で、一覧の `…Look` の名付けと Primitives の options の形に従う。

**2 つの一覧の間で移す部品（Transfer）**

- **向き（問い 16 で決定）:** 既定は両方向に移せる。設定で片方向にでき、その時は戻すボタンが無くなり、右の一覧の項目に消すボタンが付く。Ant の `oneWay`（`transfer/index.en-US.md` 49 行目、既定は false。`operation.tsx` 38〜57 行目、`ListItem.tsx` 51〜62 行目）である。
- **一覧（問い 17 で決定。「すべて」のチェックは決定（9）で決定）:** 2 つの一覧は、行 B4 の仮想化した ListBox に、行のチェックを付けたものである。見出しに、三つの状態の「すべて」のチェックを置き、使える項目だけを選ぶ（Ant の `list.tsx` 263〜274 行目）。Ant の一覧は仮想化せず、ページ送りで分ける（`ListBody.tsx` は `Pagination` だけを読み込む）。XylemUI は ListBox の仮想化を使うので、ページ送りは作らない。
- **読み上げ（提案（オーナーの確認待ち））:** Ant の一覧には、一覧の役が付いていない。MUI v7.3.11 の見本は、list と listitem の役を付け、4 つのボタンに名前を付ける（`TransferList.tsx` 64・71 行目、107〜137 行目）。XylemUI は、2 つの ListBox の役（List）と、移すボタンの名前（行 LC4 の文言）を出す。

```csharp
namespace XylemUI.Primitives;

public enum TransferMove : byte { ToTarget, ToSource, Remove }
public enum TransferSide : byte { Source, Target }
public readonly record struct TransferButtonLook(TransferMove Move, IReadOnlySignal<bool> IsEnabled);
public readonly record struct TransferHeaderLook(
    TransferSide Side, IReadOnlySignal<bool?> Checked, IReadOnlySignal<int> CheckedCount, IReadOnlySignal<int> Count);
public readonly record struct TransferPanelLook(
    TransferSide Side, Element Header, Element Search, Element List, IReadOnlySignal<int> Count);
public readonly record struct TransferButtonsLook(Element ToTarget, Element ToSource);

public sealed record TransferOptions<T>
{
    public bool OneWay { get; init; }
    public bool Search { get; init; }
    public Func<Signal<string>, Element>? SearchField { get; init; }
    public ScrollBarOptions? ScrollBars { get; init; }
    public Func<Element>? RubberBandLook { get; init; }
    public Func<T, bool>? IsEnabled { get; init; }
    public Element SourceTitle { get; init; }
    public Element TargetTitle { get; init; }
    public Func<TransferHeaderLook, Signal<bool?>, Element>? Header { get; init; }
    public Func<TransferPanelLook, Element>? Panel { get; init; }
    public Func<TransferButtonsLook, Element>? Buttons { get; init; }
    public Func<ListRowLook<T>, Element, Element>? RemovableRow { get; init; }
}

public static partial class Primitive
{
    public static Element Transfer<T, TKey>(
        IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<IReadOnlySet<TKey>> target,
        Func<T, string> textOf, Func<ListRowLook<T>, Element> row, Func<TransferButtonLook, Action, Element> button,
        TransferOptions<T>? options = null) where TKey : notnull;
}
```

Transfer の型・引数・選択肢の名前と形は、作り手の選択で、Primitives の部品の値と options の形に従う。実装の 7 つ目（Issue #1595）で、次の 4 つを足した。テーマが部品を整えられるように、ボタン、「すべて」のチェック、検索の欄は、テーマが部品の全体を作る（`DialogButtonsOptions.Button` の `Func<DialogButtonLook, Action, Element>` と同じ形。Fluent のボタン・チェック・欄は、部品の外側の node に hover・押下・フォーカスの枠・使えない時の色を付けるので、中身だけでは描けない）。Transfer は、作られた要素の中で最初にフォーカスを受ける node を部品の node とし、使えない状態と読み上げの名前をその node に付ける。移した時にフォーカスがその node にあれば、フォーカスを返す。片方向の消すボタンは、テーマが何を返しても Tab で止まらないようにする。`SearchField` は `Search` が true の時だけ呼ぶ。`ScrollBars` は 2 つの ListBox に渡す（`ListBoxOptions.ScrollBars` と同じ名前と型）。`Panel` と `Buttons` は、一覧の部品（見出し・検索の欄・ListBox）と 2 つのボタンを、テーマが並べるための口である（決めていただいた一覧の枠と、間の列に並べるボタンを描くため）。どちらも組み立ての時に 1 回だけ呼ぶ。null の時は、今と同じ列にする。渡された部品は、無いもの（None）を除いて、渡した順にすべて置く。置かない部品があるか、順が違う時は `InvalidOperationException` を投げる（その順が Tab の順なので、黙って崩さない）。名前、一覧とボタンの間の Tab の順、移した後のフォーカスは、テーマが何を描いても Transfer が持つ。型の 3 つと片方向の右の一覧は提案（オーナーの確認待ち）で、検索の 2 点と右の一覧の並びは [決定（16）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973920233) で決まった。

- `TransferHeaderLook` と `Header`: 「すべて」のチェックを、テーマが作るための口である。チェックの値（すべて・一部・なし）と数と、両方向に書く `Signal<bool?>` を渡す。値はチェックに従う。true を書くと使える項目をすべてチェックし、false を書くと外す。null を書いた時はチェックを変えず、値をチェックの状態に戻す（すべてチェックした後で 1 行を外すと、値は null になるが、この書き込みはチェックを変えないので、繰り返さない）。
- `TransferMove.Remove`: 片方向の時に右の一覧の各行に付く、消すボタンを作る時の値である。
- `RemovableRow`（作り手の選択。TokenField の `Chip` と同じ形）: 片方向の右の一覧の行を、テーマが作るための口である。行の look と消すボタンを渡し、ボタンを中に置いた行を返してもらう。TokenField の `Chip`（`Func<IReadOnlySignal<T>, Element, Element>`。値と消すボタンを受けて、ボタンを中に置いたチップを返す）と同じ形にした。行の中身は、テーマが自分の行の関数で作る。テーマが `row` に渡す関数は、左右の一覧のチェック付きの行を描くので、それで作った中身を渡すと、右の一覧にもチェックが出てしまうからである。行を作るたびに 1 回呼ぶ。null の時は、今と同じ行（`row` の行を伸ばし、その後にボタン）にする。ボタンを置かない時は `InvalidOperationException` を投げる。消すボタンの名前、使えない状態、Tab で止まらないこと、消した後のフォーカスは、テーマが何を描いても Transfer が持つ。
- `TransferPanelLook.Count` と `RubberBandLook`（作り手の選択。`RubberBandLook` は `ListBoxOptions` と同じ名前と型）: `Count` は、一覧が見せている項目の数（検索の間は合う項目の数）で、テーマが空の一覧に「項目がありません」などを出すための値である。`RubberBandLook` は 2 つの ListBox に渡す（`ListBoxOptions.RubberBandLook` と同じ名前と型）。チェックの一覧は複数選びなので、空いた所からのドラッグで行を選ぶ四角が出る。
- Fluent の見た目のために要る口（実装の 7 つ目で、両方向、片方向、検索、見出し、空の一覧、使えない項目、ハイコントラストを見て数えた）: 枠と見出しの下の線は `Panel`、見出しの数は `Header` の `CheckedCount` と `Count`、題名を右の端に置くのは `Header` が返すチェックを伸ばすこと（見出しの行は縦の中央にそろえる）、矢印のボタンとその間隔は `button` と `Buttons`、検索の欄は `SearchField`、棒は `ScrollBars`、選ぶ四角は `RubberBandLook`、片方向の右の行は `RemovableRow`、空の一覧は `Count` で描く。使えない項目とボタンとチェックの色は、Transfer が node に付ける使えない状態から、テーマの部品が自分で描く。ハイコントラストは色だけの違いで、口は要らない。
- 片方向の右の一覧: チェックも「すべて」のチェックも無い。Ant の `oneWay` の右の一覧も、チェックの代わりに消すボタンを出す（`ListItem.tsx` 51〜62 行目）。消すボタンは Tab で止まらず、行で Enter を押すか、行をダブルクリックしても消える。行で Enter を押して消した後のフォーカスは、右の一覧に残し、右の一覧が空になった時は左の一覧に置く（提案（オーナーの確認待ち）。[決定（16）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973920233) は移した後のフォーカスだけを決めた。これはその形を消す時に広げたもの）。Tab で止まらなくても、消すボタンは押下（タッチとペンを含む）で押せ、読み上げソフトには名前（行 LC4 の文言）の付いたボタンとして伝わる。
- 検索（[決定（16）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973920233)）: 打った文字を、大文字と小文字を区別せずに、項目の文字の途中にも合わせる（`CompareInfo.IndexOf` の `IgnoreCase`）。「すべて」のチェックと移すボタンは、見えている項目にだけ働く。見えなくなった項目のチェックは外れる（ListBox が、無い項目をチェックから外すため）。Ant Design 5.29.3 は大文字と小文字を区別し（`components/transfer/list.tsx` 150〜155 行目の `matchFilter` は `text.includes(filterValue)`）、見えなくなった項目のチェックを残し、移す時にはそれも移す（`index.tsx` 249〜265 行目の `moveTo` は、チェックした鍵をすべて移す）。
- 右の一覧の並び（[決定（16）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973920233)）: `target` が集合なので、右の一覧も `items` の順に並べる。Ant は、右の一覧を `targetKeys` の順に並べ（`hooks/useData.ts` 24〜39 行目）、移した項目を前に足す（`index.tsx` 255〜258 行目の `newMoveKeys.concat(targetKeys)`）。

- **キー（提案（オーナーの確認待ち））:** Tab は、左の一覧、移すボタン、右の一覧の順に進む。一覧の中は、行 B4 の ListBox のキー（矢印、Home、End、文字で探す）で動き、Space で行のチェックを切り替える。Ctrl+A は、その一覧の使える項目をすべてチェックする（見出しの「すべて」のチェックと同じ）。見えている項目に使えるものが 1 つも無い一覧では、「すべて」のチェックを使えなくする（決定、[Issue #1595 のコメント 7995314811](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7995314811)。Ant の `list.tsx` 265 行目も、使える項目が無い時にこのチェックを `disabled` にする。Ant は検索で隠れた項目も数えるが、ここでは、押して働く相手が見えている項目だけなので、見えている項目で決める）。移すボタンは Enter と Space で押す。移した後のフォーカスは、移した元の一覧に戻し、その一覧が空になった時は反対の一覧に置く（[決定（16）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973920233)）。フォーカスを置くのは、移した後の layout で一覧の行が作り直された後である。すぐに置くと、一覧はフォーカスを、移して消える行に渡してしまう（一覧は、フォーカスを受けると Tab の止まる行へ渡し、その行が消えるとフォーカスは無くなる）。Ant の Transfer は一覧に独自のキーを持たず、行のチェックボックスが Tab で 1 つずつ止まる。別の案はこの Ant の形で、項目が多いと Tab の回数が増える。

**Transfer の見た目（Theme.Fluent。[決定（オーナー、Issue #1595 のコメント 7976315851）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7976315851)）**

`Fluent.Transfer(items, key, target, textOf, row, options)` は、Primitive の `Transfer` に Fluent の口を渡す。アプリが渡した口（`Header`・`Panel`・`Buttons`・`RemovableRow`・`SearchField`・`ScrollBars`・`RubberBandLook`）は、そちらを使う。Fluent v9 にも WinUI にも Transfer は無いので、形は Ant Design 5.29.3（`components/transfer`）に取り、色と部品は Fluent v9（microsoft/fluentui `f9720c35`）のものにする。

- 決定: 一覧ごとに 1 の枠と角 4 を付け、見出し・検索の欄・行をその中に置く。数は「3/10 件」で、何もチェックしていない時は「10 件」と書く。移すボタンは 24 の 2 つで、矢印だけにして、一覧の間の上下中央に置く。幅が狭い時は、一覧を左右に並べたまま半分ずつにし、文字を省略記号で切る。
- 決定（2026-12-23、[PR #1705 のコメント 7994292424](https://github.com/YUKIKEDA/XylemUI/pull/1705#issuecomment-7994292424)）: 数の文字を押しても全部のチェックを入切する。空の一覧には文字だけを出す。片方向の右の行の削除のボタンはいつも出す。枠の色は `colorNeutralStroke1` にする。
- 提案（オーナーの確認待ち）: 枠のほかの色、見出しの下の線、題を右の端に置くこと、間隔の 4 と 8、数の文字の大きさ、および下の表で「提案」と書いたもの。

| 所 | 値 | 元 |
| --- | --- | --- |
| 枠 | 1、`colorNeutralStroke1`、角 `borderRadiusMedium`（4）（決定）、地は `colorNeutralBackground1`（地の色は提案） | Fluent v9 `react-card` の `useCardStyles.styles.ts` 165・256〜262 行目（outline の Card）。Ant の `style/index.ts` 149〜150 行目 |
| 見出し | 高さ 40、左右 12、下に 1 の線 `colorNeutralStroke2`（線と色は提案）。題は右の端（提案）。縦は中央 | Ant の `style/index.ts` 163〜189 行目（高さは `controlHeightLG`、374 行目）。線の色は Fluent v9 `react-divider` の `useDividerStyles.styles.ts` 92〜100 行目 |
| 「すべて」のチェック | Fluent の Checkbox（16 の箱）で、数をその文字にする（提案）。箱の前の余白は Checkbox が持つ 8 で、見出しの左は 4 にして、箱の位置を Ant と同じ 12 にする | Ant の `list.tsx` 263〜274 行目。Fluent の Checkbox は §13.2 |
| 数 | `Body1`（14/20。提案）。色は Fluent の Checkbox の文字の色（チェックが無い時は `colorNeutralForeground3`、ある時は `colorNeutralForeground1`。§13.2）。片方向の右の見出しの数は `colorNeutralForeground1`。チェックがある時は「3/10 件」、無い時は「10 件」。英語は CLDR の複数形で「1 item」「3 items」と書く | Ant の `list.tsx` 285〜290 行目 |
| 検索の欄 | Fluent の SearchField、周りに 12（提案） | Ant の `style/index.ts` 212〜215 行目 |
| 行 | Fluent の ListBox の行（チェック付き、複数を選ぶ一覧の形）。使えない項目は ListBox の使えない行の色 | §13.1「一覧とデータの組」のテーマ |
| 片方向の右の行 | Fluent の ListBox の行で、チェックも選んだ印も出さない（提案）。中身の後ろに 8 空けて、透明の小さいボタン（24、削除のアイコン）を、どの行にもいつも置く（決定） | Ant の `ListItem.tsx` 51〜62 行目（`DeleteOutlined` のボタン）。Fluent v9 `react-button` の `useButtonStyles.styles.ts` 502〜507 行目 |
| 片方向の右の見出し | チェックの代わりに数（「2 件」）を出し、その後に題（提案） | Ant の右の一覧も数を出す（`list.tsx` 285〜290 行目） |
| 移すボタン | Fluent の Primary の小さいボタンで、アイコンだけ（24 × 24、20 の山形の矢印）。間は 4、一覧との間は 8（間隔は提案）。列の上下中央 | Fluent v9 `useButtonStyles.styles.ts` 502〜507 行目。Ant の `operation.tsx` 38〜56 行目（`type="primary"`・`size="small"`）と `style/index.ts` 341〜348 行目 |
| 空の一覧 | 「項目がありません」を一覧の中央に、`colorNeutralForeground3` で出す。Ant の Empty の絵は出さず、文字だけにする（決定。色は提案） | Ant の `list.tsx` 245〜249 行目と `style/index.ts` 295〜301 行目（Ant は `colorTextDisabled` と Empty の絵） |
| 幅 | 2 つの一覧が、中身の幅によらず半分ずつ（Transfer の `FlexGrow(1)`・`MinWidth(0)` に、Fluent が `FlexBasis(0)` を足す）。ボタンの列は縮まない。入らない文字は一覧の端で切る。省略記号「…」は、行 T17 の `TextTrimming`（§4.13）が入った時に、行の文字に付ける | 決定。Ant の customize の一覧も `flex: 1 1 50%`（`style/index.ts` 55〜60 行目） |
| ハイコントラスト | 上のトークンの、ハイコントラストでの値（§13.2）。ほかの口は要らない | §13.2 |
| スクロールバーと選ぶ四角 | Fluent の `ScrollBarOptions()` と、ListBox の選ぶ四角 | §13.1「一覧とデータの組」 |

- 数の文言は、チェックがある時の `transferCheckedCountLabel`（`{checked}/{count} 件`）と無い時の `transferCountLabel`（`{count} 件`）の 2 つにする。英語は、Ant が「1 より大きい時に items」と書く（`list.tsx` 285 行目）のに対し、CLDR の複数形に従う。英語で 0 は「0 items」になり、Ant の「0 item」と違う。日本語は数の形が 1 つで、どの数も「件」である。
- 数を「すべて」のチェックの文字にするので、数を押してもすべてのチェックを入切する（決定）。Fluent の Checkbox は文字を押せる範囲に含める形で、Ant の数はチェックの外の文字で押せない。読み上げの名前は Transfer が付ける「すべて選択」で、数は読まない。
- 片方向の右の行は、単一選択の一覧の行の見た目に、いつも「選んでいない」状態を渡して作る。押しても選んだ地と印は出ない。右の一覧の選択は Enter で消す相手を決めるだけで、見せる意味が無いからである。

**フォントの選択（FontPicker）**

- **形（問い 18 で決定）:** 押すと一覧が開く Select の形にする。Qt の `QFontComboBox` の形である。GTK の、検索・一覧・大きさ・見本を 1 つにまとめた大きな面の形にはしない。
- **名前の描き方（問い 19 で決定）:** Qt の形にする。ラテン文字を持つフォントだけ、名前をそのフォントで描く。持たないフォントは、普通の文字で名前を描き、そのフォントの見本を添える（Qt 6.10.1 の `qfontcombobox.cpp` 196〜211 行目で、ラテン文字を持つ時だけそのフォントを使い、249 行目で名前を描く）。
- **名前の言語（問い 21 で決定）:** 出す名前は画面の言語にし、値は英語の名前にする。DirectWrite のファミリーの名前は、言語ごとに持てる（「メイリオ」と「Meiryo」）。
- **絞り込み（問い 22 で決定）:** アプリが条件の関数（`Func<FontFamilyName, bool>`）を渡す。Qt は、等幅や文字体系の絞り込みを部品の設定として持つ（同じファイルの 294〜318 行目）。
- **一覧を読む口（問い 20 で決定）:** `IFontProvider` に、必須のメンバー `FontFamilies` を足す（§4.5）。Skia（`3a09006c2b`）は同じ口を純粋仮想として必ず実装させる（`include/core/SkFontMgr.h` 152〜153 行目）。Avalonia 12.1.4 の `IFontManagerImpl` でも必須である（`src/Avalonia.Base/Platform/IFontManagerImpl.cs` 10〜22 行目の `GetInstalledFontFamilyNames`）。
- **一覧に入れるフォント（決定（9）で決定）:** OS に入っているフォントだけである。アプリが登録したフォント（§4.5 の `AppFonts`）は入れない。Avalonia 12.1.4 の一覧も OS のものだけである（`IFontManagerImpl.cs` 19〜22 行目の「Get all installed fonts in the system」）。
- **フォントが増えたり減ったりした時（Issue #1750 でオーナーが決定）:** アプリを起動したまま OS のフォントが変わると、一覧は、開いている間でもその場で作り直す（§4.5「OS のフォントの変化」、行 T21）。
- **測ること（Issue #1595 の受け入れ条件）:** 一覧を最後まで流した後のメモリと、行が初めて出るフレームの時間である。
- **spike で測った数字（2026-12-23、spike の枝 `spike/b2b-font-color` の commit `e2eaeb7035` の `tests/XylemUI.Rendering.D3D11.Tests/FontListSpike.cs`。merge しない枝）:** この機械（Windows 11、190 のファミリー）で、Release の build を xUnit v3 の in-process runner で実行した（JIT。NativeAOT ではない）。占有のゲートの中で、ほかの計測とは重ならない。ファミリーを高さ 32 の行で高さ 640 の一覧に出し、WARP の隠れた窓で、1 フレームに 1 行ずつ最後まで流した。どの行も、名前をそのファミリーのフォントで描く。Qt の形（ラテン文字を持つフォントだけを、そのフォントで描く）より重い側の上限である。
  - ファミリーの一覧を読む時間: 1.11 ms（2 回目は 0.17 ms）。フォントの提供元を作る時間は 28.62 ms。
  - 最初の 20 行: 分割（フォールバックがフォントを開く）59.89 ms、整形 13.41 ms、一覧とラスタ化 53.07 ms、描画 15.19 ms。
  - 新しい行が 1 つ出るフレーム（170 回）の中央値・p95・最大: 分割 4.045・10.056・18.949 ms、整形 0.050・0.258・1.027 ms、一覧とラスタ化 1.207・3.171・6.682 ms、描画 10.763・15.650・24.235 ms。
  - 最後まで流した後のメモリ: private bytes が +37.1 MB、working set が +93.9 MB、managed が 4.3 MB（GC の総量）。開いたままのフォントは 182 である。基準は、フォントの提供元と隠れた窓（WARP のデバイスとグリフのアトラス）を作る前に取った。なので、この差には、フォントの一覧そのものの分のほかに、提供元・窓・WARP の分が入っている。一覧だけの分は、実装の PR で、窓と提供元を作った後を基準にして測る。
  - 20 行を一度に作るページ送り: 分割と整形で約 87.58 ms。GTK のように 1 フレームに 10 行ずつ作ると、1 フレームあたり約 43.79 ms。
  - 読み方: 1 行ずつ流す時、分割と描画の中央値を足すだけで 14.8 ms になる。描画の最大は、それだけで 24.235 ms になり、16.7 ms（60 Hz の 1 フレーム）を超える。ページ送りは、何フレームかに分けても 1 フレームに収まらない。実装の PR（4 つ目）は、本物の部品で同じ場面を測り直す。そのうえで、行をフォント自身で描くのを Qt の形に限った時の数字と、フォントを開いたままにする数の上限を、この節に書く。

```csharp
namespace XylemUI.Text;

public readonly record struct FontFamilyName(string Name, string DisplayName, bool IsMonospace);

namespace XylemUI.Primitives;

public sealed record FontPickerOptions
{
    public Func<FontFamilyName, bool>? Filter { get; init; }
    public Func<Element, Element>? Panel { get; init; }
    public float MaxDropDownHeight { get; init; } = 360;
}

public static partial class Primitive
{
    public static Element FontPicker(Signal<string?> family, Func<FontFamilyName, Element> row, FontPickerOptions? options = null);
}
```

`FontFamilyName.Name` は英語の名前（値）、`DisplayName` は画面の言語の名前である。名前は提案（オーナーの確認待ち）である。

**文言（行 LC4 に足すもの。提案（オーナーの確認待ち））:** 色の部品の 40 の文言は、「色の選択」の「文言」の表にある。ほかに足すのは、TreeSelect と Cascader の「結果がありません」、Transfer の 2 つの移すボタンと消すボタンの名前、Fluent の Transfer の見出しの数の 2 つと空の一覧の文字、FontPicker の見本の文字である。キーは、`transferMove*` のように、部品の名前で始める。

**確かめ方:**

- **0 B のフレーム（Issue #1595 の終了条件）:** 5 つの部品のそれぞれで、何も変わらないフレームの割り当てが 0 B であることを `PerformanceAssert.DoesNotAllocate` で確かめる。色の面のドラッグとキー、スライダーのキー、一覧のスクロールも、アプリが値を変えない間は 0 B にする。
- **キーと読み上げ:** 上に書いたキーと、読み上げソフトに伝える役・名前・値を、headless の窓で確かめる（`XylemUI.Primitives.Tests`。文字の欄は `XylemUI.Desktop.Tests`）。テーマの PR ごとに NVDA で、名前と値が読まれることを確かめる。
- **golden:** テーマの PR で、WARP の golden を明るい色・暗い色・ハイコントラストの 3 つで撮る。色の面の golden は、上で測った誤差（1 つのチャンネルで最大 2）を許して比べる。
- **フォントの一覧:** 一覧を最後まで流した後のメモリと、行が初めて出るフレームの時間を、実装の PR（4 つ目）の本物の部品で測って、この節に書く。spike の数字は「フォントの選択」に書いた。
- **NativeAOT:** 公開の部品を足す PR ごとに、発行の警告と実行ファイルの大きさを main と比べる。

**実装の PR（この設計の PR とは別に数える）:**

1. **実装の 1 つ目（すぐ始められる）:** ColorPicker の Primitive（`HsvColor`、`ColorArea`、`ColorSlider`、`ColorHexField`、`ColorNumberField`）と、色の名前の表と文言である。要るもの（Slider、NumberBox、TextField、`GradientBrush`、行 LC4）は、すべて main にある。
2. **実装の 2 つ目:** テーマの `Fluent.ColorPicker`（既定の並びと、ハイコントラストの見た目）。1 つ目の後に作る。
3. **実装の 3 つ目（すぐ始められる）:** `IFontProvider.FontFamilies` と、Windows（DirectWrite）の実装、`TestFontProvider` の実装である。main にはまだ macOS と Linux の provider が無いので、行 P06（Core Text）と行 P04（fontconfig）が、それぞれの provider と一緒にこの必須のメンバーを実装する。1 つ目と触るファイルが重ならない。
4. **実装の 4 つ目:** `FontPicker` と `Fluent.FontPicker`、メモリと時間の測定。3 つ目と、`Fluent.Select`（PR #1580）の後に作る。
5. **実装の 5 つ目:** `TreeSelect`・`TreeMultiSelect` と見た目。
6. **実装の 6 つ目:** `Cascader` と見た目。
7. **実装の 7 つ目:** `Transfer` と見た目。

**入れ物の組（行 B3。Grill は 3・6・8・9 巡目（Issue #863・#910・#914・#916）と、行 B3 の Grill の 1 巡目と 2 巡目（Issue #1089））:** §13.1「出す部品の範囲」の組 B3 の部品である。1 巡目の 15 の問いと 2 巡目の 11 の問いは、2026-12-06 にオーナーがすべて推奨のとおりに決めた（オーナーの答えは「推奨案で進めてください」。1 巡目は [Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7453152839)、2 巡目は [Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7453367514)）。下では、その項に「1 巡目の N で決定」「2 巡目の N で決定」と書く。Grill の 3・6・8・9 巡目で決まったことは、ロードマップの行 B3 と `docs/design-decisions.md`「タブの中身とキー（行 B3）」「入れ物の組の前半、行 B3」にあり、ここでは「9 巡目」のように書く。3 巡目の 3 つの問い（Expander の高さの動き、区切りの読み取り専用、区切りのドラッグの layout の予算）と、設計の PR（#1091）の本文の問い 2・3 も、2026-12-06 にオーナーがすべて推奨のとおりに決めた（オーナーの答えは「推奨案で進めてください」。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454382981)）。下では「3 巡目の N で決定」「決定（PR #1091 の問い N）」と書く。同じコメントの問い 1（API の形）は、代わりの案を示していなかったので、オーナーの決定として扱わない（PR #1091 のレビューの必須 B1）。問い 1 がまとめていた形は、Issue #1089 の 4 巡目で 6 つの問いに分け、PR #1091 のレビューの O1・O5 から出た 2 つと合わせて、選択肢を付けて聞き直した。2026-12-06 に、オーナーが 8 つ（8 は 8-1〜8-4）をすべて推奨のとおりに決めた（オーナーの答えは「推奨案で進めてください」。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454617437)）。その項に「4 巡目の N で決定」と書く。

比べた版と読み方は、Grill と同じである。Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3 は手元の `.repos/` の tag で（Avalonia は `git show 12.1.4:` で）、AccessKit は `.repos/accesskit` の tag `accesskit_consumer-v0.39.1` と `accesskit_windows-v0.35.1` で、Fluent v9 は `.repos/fluentui` のコミット `1f59fc2` で読んだ。WinUI は microsoft-ui-xaml のコミット `63a885f3d6`、MUI は v9.6.0 を、raw.githubusercontent.com から固定した版で取って読んだ。Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/Avalonia.Controls/` から書く。WAI-ARIA APG の Accordion・Tabs・Window Splitter の頁は、Grill の下調べが 2026-12-06 に読んだもので、設計の PR では読み直していない。

- **部品:** Tabs、タブの帯（`TabStrip`）、重ねて 1 つだけ見せる入れ物（Stack）、Stepper、Expander、Accordion、GroupBox、SplitView、Viewbox。Viewbox だけが Core の要素で（8 巡目）、ほかは Primitives とテーマの両方に置く。Switcher は部品を作らず、Stack と組んだ `TabStrip` を指す名前にする（1 巡目の 1 で決定。§13.1 の「同じ機能は 1 つに数える」。GTK の `GtkStackSwitcher` も、選んだページを見せるボタンの列である）。行 B5 の Pivot と SelectorBar も、この行の `TabStrip` を単独で使う（9 巡目）
- **前に要る行:** テーマの土台（行 TH1〜TH3）、a11y の役と状態（行 AX1）、キーマップ（行 KM1a・KM1b・KM2a・KM2b・KM2c・KM3）、`ShowMotion`（行 AN1）、部品の文言（行 LC4）、行 B1 のボタン（スクロールのボタンに使う RepeatButton を含む）、ドラッグ＆ドロップ（行 DD1）は済んでいる。右から左の左右の入れ替えは行 P03b で実装する（9 巡目）
- **Core に足すもの:** Viewbox と、倍率の layout の性質（行 L14 の `LayoutStyle.HeightFactor`。3 巡目の 1 で決定）である。ほかは今の Core で足りる（2 巡目の前提の事実。`Scope.Pause` は internal で Primitives から見え（`src/XylemUI.Core/Reactive/Scope.cs` 262 行目、`XylemUI.Core.csproj` 92 行目の `InternalsVisibleTo`）、`AccessibilityInfo` は `Level`・`PositionInSet`・`SizeOfSet` を持ち（`src/XylemUI.Core/Elements/Accessibility.cs` 425・435・446 行目）、区切りの `Controls` の関係もある（`src/XylemUI.Core/Accessibility/AccessibilityRelations.cs` 23 行目））

```csharp
// XylemUI.Primitives の Primitive に足す。関数と options の形は 4 巡目の 1〜6 で決定。
// 帯と中身を分けることは 1 巡目の 1、選択を Signal<TKey> で持つことは 8 巡目で決定
public static Element TabStrip<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
    Func<TabLook<T>, Element> tab, TabStripOptions<T>? options = null) where TKey : notnull;
public static Element Stack<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, IReadOnlySignal<TKey> selected,
    Func<IReadOnlySignal<T>, Element> content, StackOptions? options = null) where TKey : notnull;   // Swipe を受けると ArgumentException（行 B5 の実装の 10 の問い 1）
public static Element Stack<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
    Func<IReadOnlySignal<T>, Element> content, StackOptions? options = null) where TKey : notnull;   // 払った先のキーを書く版（同じ問い 1）
public static Element Tabs<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
    Func<TabLook<T>, Element> tab, Func<IReadOnlySignal<T>, Element> content,
    TabStripOptions<T>? strip = null, StackOptions? stack = null) where TKey : notnull;   // 帯と中身の options を別々に受ける（4 巡目の 1）。引数名 stack は 5 巡目で決定
public static Element Stepper<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
    Func<StepLook<T>, Element> step, Func<IReadOnlySignal<T>, Element> content,
    StepperOptions<T>? options = null, StackOptions? stack = null) where TKey : notnull;   // content と stack は実装の 4 つ目の問い 1 で決定（Tabs と同じ形）
public static Element Expander(Signal<bool> isExpanded, Element header, Func<Element> content, ExpanderOptions? options = null);
public static Element Accordion<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey?> expanded,
    Func<T, Element> header, Func<IReadOnlySignal<T>, Element> content, AccordionOptions? options = null) where TKey : struct;
public static Element Accordion<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey?> expanded,
    Func<T, Element> header, Func<IReadOnlySignal<T>, Element> content, AccordionOptions? options = null) where TKey : class;
public static Element Accordion<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<IReadOnlySet<TKey>> expanded,
    Func<T, Element> header, Func<IReadOnlySignal<T>, Element> content, AccordionOptions? options = null) where TKey : notnull;   // いくつも開く形
public static Element GroupBox(Element header, Element content);
public static Element SplitView<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> panes, Func<T, TKey> key, Func<T, SplitPane> pane,
    Func<IReadOnlySignal<T>, Element> content, SplitViewOptions? options = null) where TKey : notnull;

public enum TabSelection : byte { Automatic, Manual }   // 2 巡目の 6 で決定。Tabs は Automatic、Stepper は Manual

public sealed record TabStripOptions<T>
{
    public SemanticsOrientation Orientation { get; init; } = SemanticsOrientation.Horizontal;   // 縦の帯（9 巡目）
    public TabSelection Selection { get; init; }                 // 既定は Automatic。実装の 4 つ目で足した（下の「Stepper」）
    public Func<T, bool>? IsEnabled { get; init; }               // null はいつも使える（1 巡目の 3）
    public Func<T, bool>? IsClosable { get; init; }              // null は閉じられない（1 巡目の 3。WinUI の IsClosable）。実装の 3 で足した
    public Action<T>? CloseRequested { get; init; }              // 閉じる要求（9 巡目）。一覧から消すのはアプリ。実装の 3 で足した
    public Action<T, int>? MoveRequested { get; init; }          // 並べ替えの要求（取り除いてから入れる位置。PR #1237 のレビューの後の決定の 1）。決定（PR #1091 の問い 2）。実装の 3 で足した
    public Func<Element>? Leading { get; init; }                 // 帯の前の口（1 巡目の 5）
    public Func<Element>? Trailing { get; init; }                // 帯の後ろの口（1 巡目の 5）
    public Func<ScrollButtonLook, Element>? ScrollButton { get; init; }   // あふれた時のスクロールのボタンの見た目（2 巡目の 8）。null はボタンを作らない（提案）
    public Func<Element>? CloseButton { get; init; }             // 閉じるボタンの中身（アイコン）。ボタンは部品が作る（4 巡目の 3）。実装の 3 で足した
}

// 状態はシグナルで渡す（オーナーの決定。下の「見た目の関数に渡す状態」）。IsClosable と CloseButton は実装の 3 で足した（CloseButton は閉じるボタンを作らない時とドラッグのプレビューで null）
public readonly record struct TabLook<T>(IReadOnlySignal<T> Item, IReadOnlySignal<bool> IsSelected, IReadOnlySignal<bool> IsEnabled,
    IReadOnlySignal<bool> IsClosable, Element? CloseButton);
public enum ScrollDirection : byte { Backward, Forward }
public readonly record struct ScrollButtonLook(ScrollDirection Direction, IReadOnlySignal<bool> IsEnabled);   // TabLook と同じ理由でシグナル（提案。下の「見た目の関数に渡す状態」）

public sealed record StackOptions
{
    public ShowMotion? Motion { get; init; }   // 切り替えの動き。既定は動かない（1 巡目の 2）
    public bool Swipe { get; init; }           // 中身のタッチのスワイプ。既定は切る（行 B5。PR #1352 の問い 13、型は実装の 10 の問い 8）
}

public enum StepState : byte { None, Completed, Error }   // 1 巡目の 13。使えない段は StepperOptions.IsEnabled で表す

public sealed record StepperOptions<T>
{
    public SemanticsOrientation Orientation { get; init; } = SemanticsOrientation.Horizontal;
    public Func<T, StepState>? State { get; init; }   // null はすべて None
    public Func<T, bool>? IsEnabled { get; init; }    // null はいつも使える
    public bool IsLinear { get; init; } = true;   // 順に進む（1 巡目の 13。MUI の既定と同じ）。選べる段は実装の 4 つ目の問い 2
}

public readonly record struct StepLook<T>(IReadOnlySignal<T> Item, IReadOnlySignal<int> Index, IReadOnlySignal<StepState> State,
    IReadOnlySignal<bool> IsSelected, IReadOnlySignal<bool> IsEnabled);   // TabLook と同じ理由でシグナル（実装の 4 つ目の問い 4 で決定）。Index は 0 から（PR #1266 の提案をオーナーが決定）

public enum ExpandDirection : byte { Down, Up }   // 1 巡目の 11

public sealed record ExpanderOptions
{
    public ExpandDirection Direction { get; init; }
    public int? HeadingLevel { get; init; }   // null は見出しを作らない（1 巡目の 11）
    public ExpandMotion? Motion { get; init; }   // null は一度に開け閉めする（実装の 5 つ目の問い 1 で決定）
}

public sealed record AccordionOptions
{
    public int? HeadingLevel { get; init; }
    public bool Collapsible { get; init; } = true;   // 1 つだけ開く形で、開いている見出しを押すと閉じる（1 巡目の 12）
    public ExpandMotion? Motion { get; init; }   // ExpanderOptions.Motion と同じ
}

public sealed class ExpandMotion(TimeSpan expandDuration, Curve expandCurve, TimeSpan collapseDuration, Curve collapseCurve);
// 開く時と閉じる時に、別の長さと曲線を持つ（WinUI の Expander.xaml 43〜44・56〜57 行目、Fluent v9 の Collapse.ts 11〜15 行目）。
// テーマが WinUI の値（開く 333 ms・(0, 0, 0, 1)、閉じる 167 ms・(1, 1, 0, 1)）を渡す。動きを減らす設定では一度に開け閉めする

public sealed record SplitPane(Signal<double> Size)   // 1 巡目の 7
{
    public double Minimum { get; init; }
    public double Maximum { get; init; } = double.PositiveInfinity;
    public bool KeepsPixels { get; init; }   // 窓の大きさが変わっても画素で保つ（8 巡目）。Size は画素、それ以外は重み
    public bool Collapsible { get; init; }   // 1 巡目の 8
    public Signal<bool>? IsCollapsed { get; init; }   // たたんだか。null は部品が自分で持つ（実装の 6 つ目の問い 1）
    public string? Name { get; init; }       // 区切りと区画の名前の元（2 巡目の 10、実装の 6 つ目の問い 8）
}

public sealed record SplitViewOptions
{
    public SemanticsOrientation Orientation { get; init; } = SemanticsOrientation.Horizontal;
    public double KeyboardStep { get; init; } = 10;   // 矢印 1 回の論理画素（2 巡目の 4）
    public Func<SplitterLook, Element>? Splitter { get; init; }   // 区切りの線の見た目（4 巡目の 5）
    public double HitThickness { get; init; } = 8;                // 当たりの帯の幅（論理画素）。値はテーマが渡す（1 巡目の 15）
}

public readonly record struct SplitterLook(SemanticsOrientation Orientation, IReadOnlySignal<bool> IsDragging,
    IReadOnlySignal<bool> IsFocused);   // 4 巡目の 5。状態はシグナル、Orientation は線の向き（実装の 6 つ目の問い 3・6）
```

```csharp
// XylemUI.Core の Elements に足す（8 巡目で Core の要素と決定。形は決定（PR #1091 の問い 3））
public static Element Viewbox(Element content, ImageFit fit = ImageFit.Contain);
```

- **帯と中身（1 巡目の 1 で決定）:** Tabs は、`TabStrip` と Stack が 1 つの `Signal<TKey>` を分け合う組み合わせである。中身の保ち方と Scope の止め方は Stack の 1 か所に置き、Tabs・Stack・Stepper・行 B5 が同じ動きをする。比べた 4 つとも帯と中身を分けられる（Flutter の `TabBar`（`material/tabs.dart` 989 行目）と `TabBarView`（同 2213 行目）は、どちらも `TabController` を受ける（同 1110・2231 行目）。Avalonia は帯だけの `Primitives/TabStrip.cs` と `TabControl` を、WinUI は `SelectorBar` と `TabView` を持ち、Fluent v9 は `TabList` だけを持つ）
- **Stack（1 巡目の 2 で決定。中身の保ち方は 9 巡目）:** 選ばれたキーの子だけを見せる。子は初めて選ばれた時に作り、その後は `Hidden` で隠して保ち、隠している間は子の Scope を止める（`Scope.Pause`）。大きさは今の子の大きさで、ほかの子は `Hidden` なので layout に入らない。WinUI の `TabView` も選ばれた中身だけを 1 つの `ContentPresenter` に入れ（`TabView.cpp` 964〜994 行目）、Avalonia の `TabControl` も 1 つの presenter に出す（`TabControl.cs` 484〜485 行目）。Flutter の `IndexedStack` は一番大きい子の大きさになる（`widgets/indexed_stack.dart` 23 行目）が、それには隠した子を毎回 layout することになる。切り替えの動きは `StackOptions.Motion` で任意に渡し、既定は動かない（WinUI の `TabContentPresenter` と zed の `Pane` も動かない）
  - 中身は、Tabs が持たない Scope の中身（行 DK1 のドックが持ち、グループの間を動く中身）も受ける（9 巡目）。生きた部分木を Scope ごと移す Core の操作は行 RP1 で作る
  - Stack が止めるのは、自分が作った Scope だけである。外の Scope が持つ中身は、隠している間も止めない。止めるかどうかは中身の持ち主が決める。決定（Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7476234290 ）
  - 実装の形（実装の 2 つ目の提案。オーナーの決定ではない）: 各子は Stack が自分の Scope の中で作る箱（パネル）に入れ、隠すことと止めることはパネルとその Scope にだけ掛ける。子のキーが一覧から消えた時は、パネルの Scope を捨てる前に中身をパネルから外すので、外の Scope が持つ中身は生きたまま木から外れる
  - Stack は単独では役を持たない。Tabs と組んだ時だけ、各パネルを TabPanel にし、タブとパネルを Controls と LabelledBy でつなぐ（4 巡目の 4）
  - **動きのある切り替えの間（Issue #1428、2026-12-19 にオーナーが問い 1〜4 をすべて推奨のとおりに決定）:** `StackOptions.Motion` のある Stack で選択が変わったら、描く順は「今の子が出てから、次の子が入る」のままにし、フォーカスと a11y の木だけを先に次の子へ移す。WinUI の `Frame` は進むとすぐ中身を新しいページにし（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/Frame_Partial.cpp` 646 行目）、Flutter の `ModalRoute.didPush` は動きを始める前に新しいルートへフォーカスを渡す（`packages/flutter/lib/src/widgets/routes.dart` 1690〜1695 行目）。これより前は、去る子が出終わるまでフォーカスがどこにも無く、窓に置かれた（Narrator が窓の名前を読んだ）
    1. **待つ間の置き場所と大きさ（問い 1）:** 次の子は、選択が変わった時に作り（または Hidden を外して Scope を動かし）、見えない度合い（presence 0）で待たせる。待つ間は layout の流れから外し（`Position.Absolute`）、Stack の左上に Stack の幅で重ねる（置き方の細部、`Inset` の左・上・右を 0、下を自動にすることは、PR #1436 の実装の提案で、オーナーの決定ではない）。Stack の大きさと流れは、去る子が出終わるまで去る子のものである。出終わったら、去る子を Hidden にし、次の子を流れに戻して入れる。周りの部品が動くのは、今と同じく出終わった時である。次の子をすぐ流れに入れる形（WinUI の `Frame` に近い）は、周りの部品が去り始めに動き、今の見た目が変わるので採らない。2 つの大きい方（Flutter の `IndexedStack`）は、大きさが 2 回変わるので採らない
    2. **去る子（問い 2）:** 去り始めに inert（ポインタもフォーカスも取らない。閉じる途中のポップアップと同じ、`src/XylemUI.Core/Popups/OverlayPopupHost.cs` 327 行目）にし、a11y の木からも外す。Flutter も戻る途中のルートにフォーカスを取らせず、ポインタも通さない（`routes.dart` 1154〜1157・1220〜1222 行目）。出終わった時と、入り直す時に、元に戻す
    3. **待つ子の Scope（問い 3）:** 作った時から動かす。フォーカスを持つ子の効果が止まっていると、フォーカスを受けた時の処理が走らない
    4. **去る途中でまた選択が変わった時（問い 4）:** 去る子のキーに戻ったら、待っていた子を Hidden にして Scope を止め、去る子は今の位置から入り直してフォーカスを取り戻す（下の「Stepper」の問い 5）。3 つ目のキーなら、待っていた子を同じく隠して止め、3 つ目の子を作って待たせ、フォーカスを渡す。去る動きは最初からやり直さない。去る子のキーが一覧から消えたら、去る子をすぐ捨て、待っていた子がすぐ入り始める
- **見た目の関数に渡す状態（決定、Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7476319096 ）:** `TabLook<T>` は項目と状態をシグナルで渡す。タブの見た目は `For` と同じくタブごとに 1 回だけ作り、選択や使えるかどうかが変わっても作り直さない。値で渡すと、選択が変わるたびに見た目を作り直すことになり、フレームの中で割り当てる。オーナーが決めたのは `TabLook<T>` である
  - **実装の 2 つ目の提案（オーナーの決定ではない）:** `ScrollButtonLook.IsEnabled` も、同じ理由でシグナルにする。コメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7476319096 は `TabLook<T>` だけを決めている
  - `StepLook<T>` の欄もシグナルにすることは、実装の 4 つ目の問い 4 でオーナーが決めた（下の「Stepper」）
- **選んだキーが一覧に無い時（1 巡目の 3 で決定）:** 部品が選び直し、選んだキーをシグナルに書き戻す。選ばれたタブが一覧から消えた時は、次のタブ、無ければ前のタブを選ぶ（8 巡目）。最初から一覧に無いキーなら、使える最初のタブを選ぶ。一覧が空の時は何も選ばず、シグナルはそのままにする。Avalonia の `TabControl` も `AlwaysSelected` で（`TabControl.cs` 95 行目）、一覧が作り直されると、見えていて使える最初の項目を選ぶ（`Primitives/SelectingItemsControl.cs` 1098〜1100 行目）
- **キーで選択が変わった時のフォーカス（1 巡目の 4 で決定）:** 中身にフォーカスがある時に Ctrl+Tab などで選択が変わったら、新しいタブの中で最後にフォーカスのあったノードへ戻し、無ければ中身の最初のフォーカスできるノードへ動かす。持つのはタブごとにノードを 1 つ指す値だけで、フレームの中では割り当てない。帯の上で矢印を使って選んだ時は、フォーカスはタブに残る（APG の自動の選択）。WinUI は新しい中身の最初の要素へ動かし（`TabView.cpp` 984〜1000 行目）、zed は項目自身のフォーカスへ動かす（`crates/workspace/src/pane.rs` 1496〜1497・2565〜2569 行目）
  - **実装の 2 つ目の提案（オーナーの決定ではない）:** 新しい中身にフォーカスできるノードが無ければ、選ばれたタブへ動かす（WinUI の `TabView.cpp` 998〜1004 行目）。Ctrl+Tab などで選んだ時にフォーカスが帯のタブにあったら、フォーカスは選ばれたタブへ動く（帯の矢印と同じく、フォーカスと選択が一緒に動く）
- **帯の口（1 巡目の 5 で決定）:** 帯の前と後ろに `Leading`・`Trailing` の口を置く。「追加」のボタンは部品に持たせず、アプリが後ろの口に置く普通のボタンにし、帯の矢印の輪には入れない（APG は tablist の中に役 tab の要素だけを置く）。WinUI は `TabStripHeader`・`TabStripFooter` を持ち（`TabView.idl` 113〜117 行目）、zed の `TabBar` は `start_children`・`end_children` を持つ（`crates/ui/src/components/tab_bar.rs` 10〜12 行目）
- **閉じること（9 巡目。中ボタンは 1 巡目の 6 で決定）:** 閉じる操作は `CloseRequested` の要求として出し、一覧から消すのはアプリである（WinUI の `TabCloseRequested`）。閉じられるタブ（`IsClosable`）は、閉じるボタン、Delete、Ctrl+F4、中ボタンの押して離す操作で要求を出す。中ボタンは、WinUI がポインタを捕まえて離した時に `RequestClose` を呼び（`TabViewItem.cpp` 418〜425・449〜459 行目）、zed もクリックで閉じる（`crates/workspace/src/pane.rs` 2942〜2944 行目）
  - 閉じるボタンは Tab で止まらない（WinUI の `TabView.xaml` 576 行目の `IsTabStop="False"`）。タブの子の Button として a11y の木に残す（2 巡目の 7 で決定）
  - **実装の 3 つ目で決めたこと（2026-12-12、オーナーが問い 1〜9 をすべて推奨のとおりに決定。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7642620371)）:** 下では「実装の 3 つ目の問い N」と書く
    - **中ボタン（問い 5）:** タブの上で押し、同じタブの上で離した時だけ閉じる要求を出す（zed の `on_aux_click`、`pane.rs` 2942〜2951 行目。左ボタンのクリックと同じ）。WinUI は捕まえたポインタを離した位置を見ずに閉じる（`TabViewItem.cpp` 449〜459 行目）が、押した後で外して離せば取り消せる形を採る。押しても選ばず、フォーカスも動かさない
    - **閉じた後のフォーカス（問い 6）:** 閉じたタブ（その閉じるボタンを含む）にフォーカスがあったら、アプリが一覧から消した後に選び直したタブへ動かす。WinUI も次、無ければ前のフォーカスできるタブへ動かし（`TabView.cpp` 1017〜1086 行目）、選び直しの規則（次、無ければ前）と同じタブになる。閉じたタブの中身にフォーカスがあったら（中身からの Ctrl+F4、閉じるボタンの押下）、Ctrl+Tab と同じく、新しい中身で最後にフォーカスのあったノード、無ければ最初のノード、無ければタブへ動かす。どちらも、部品が出した要求の後の一覧の変化にだけ働く
    - **閉じるボタン（問い 7）:** `TabStripOptions.CloseButton`・`IsClosable`・`CloseRequested` がそろった時だけ、各タブにボタンを作って `TabLook.CloseButton` で渡す（そろわない時は null）。今閉じられないタブではボタンを `Hidden` にする（WinUI の `UpdateCloseButton` は `IsClosable` が false なら Collapsed、`TabViewItem.cpp` 251〜258 行目）。押してもフォーカスを動かさず、タブも選ばない
    - **キーと動作（問い 8）:** 帯の Delete は動作 `tabstrip::Close`、Tabs の Ctrl+F4 は `tabs::Close` である。閉じられないタブ、`CloseRequested` が無い時は、キーを祖先へ渡す（WinUI の Ctrl+F4 は閉じられない時に Handled を立てない、`TabView.cpp` 1547〜1566 行目）
  - 閉じるボタンは部品が作る（押した時の閉じる要求、名前、Tooltip、Tab で止まらないこと、a11y の子）。中身（アイコン）は `TabStripOptions.CloseButton` で受け、できたボタンを `TabLook.CloseButton` で `tab` の関数に渡し、テーマがタブの中に置く。4 巡目の 3 で決定。zed もペインが閉じるボタンを作り（`crates/workspace/src/pane.rs` 3021 行目）、`Tab` の `end_slot` に渡す（`crates/ui/src/components/tab.rs` 74 行目）
- **並べ替え（9 巡目）:** キー（Ctrl+Shift+PageUp・PageDown）と行 DD1 のドラッグで並べ替える。一覧はアプリのシグナルなので、部品は `MoveRequested(item, newIndex)` を出し、アプリが一覧を書き換える。決定（PR #1091 の問い 2）。閉じることと同じく、一覧を持つ側が書く形である
  - **実装の 3 つ目で決めたこと（上の「閉じること」と同じコメント）:**
    - **落とす位置（問い 1）:** タブの上に落とすと、そのタブの位置へ動かす（zed の `handle_tab_drop(ix)`、`pane.rs` 2983〜2987 行目）。帯の中でタブの外に落とすと末尾へ動かす（同 3716〜3719 行目の `items.len()`）。ドラッグ中のポインタの動きでは位置を計算しない
    - **動かす時（問い 2）:** 落とした時に 1 回だけ `MoveRequested` を出す（zed）。ドラッグ中に並びを動かさない
    - **ドラッグ中の見た目（問い 3）:** プレビューは、`tab` の関数をもう一度呼んで作ったタブの見た目である（zed の `DraggedTab` の `Render` はタブを描く、`pane.rs` 5055〜5080 行目）。プレビューの `TabLook.CloseButton` は null である。落とし先のタブには DD1 の drag-over の状態（`DragOver` のスタイル）だけを付け、公開の型は足さない
    - **ドラッグできる範囲（問い 4）:** 同じ帯の中だけである。値は部品の内部の型で、ほかの帯とアプリの落とし先は受けない。帯の間の移動と帯の外へ出すことは行 DK1 である。`MoveRequested` の無い帯はドラッグを作らない。使えないタブはドラッグを始めない（Disabled のノードは押下を受けない）が、落とし先にはなる（下の「PR #1237 のレビューの後に決めたこと」の 4）。ドラッグはタブを選ばない（DD1 ではドラッグを始めた押下はクリックにならない）
    - **キー（問い 8）:** 端では何もせず、回らない（zed の `swap_item_left`・`swap_item_right` は端で戻る、`pane.rs` 1561〜1590 行目）。動作は `tabs::MovePrevious`・`tabs::MoveNext` で、端と `MoveRequested` の無い時はキーを祖先へ渡す
  - **PR #1237 のレビューの後に決めたこと（2026-12-12、オーナーが 6 点とも推奨のとおりに決定。[PR #1237 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1237#issuecomment-7644295917)）:** 問い 1〜9 の答えに無く、実装の 3 つ目の PR が選んで、レビューが問いにした 6 点である
    1. **並べ替えの新しい位置:** `MoveRequested` の位置は、一覧から取り除いてから入れる位置である（Flutter の `onReorderItem`、`widgets/reorderable_list.dart` 36〜50 行目）
    2. **使えない隣:** キーでの並べ替えは、使えない隣のタブとも入れ替わる
    3. **並べ替えの後:** 選ばれたタブはフォーカスを保ち、帯があふれていれば見える所へスクロールする（キーとドラッグのどちらでも）。この追随と、閉じた後のフォーカスの追随は、部品が要求を出した後の、次の一覧の変更にだけ働く。アプリが要求を断って一覧を変えなければ何も起きず、ほかの理由で一覧が先に変わると追随はそこで消える
    4. **使えないタブの上へのドロップ:** 使えないタブは Disabled なので、DD1 の落とし先にならない（§7「ドラッグ＆ドロップ」）。帯の全体を落とし先にし、落とした点の下のタブの位置を引くので、使えないタブの上に落としてもそのタブの位置へ動く
    5. **`TabLook.IsClosable`:** `IsClosable` と `CloseRequested` の両方がある時だけ true になり、片方でも無ければ false である
    6. **使えないタブ:** 使えないタブ（`IsEnabled` が false）は閉じられない。閉じるボタンもタブの Disabled で使えず、選ばれていても Ctrl+F4 はキーを祖先へ渡す
- **あふれた時（9 巡目。ボタンは 2 巡目の 8 で決定）:** 帯がはみ出したら帯の中をスクロールし、選ばれたタブを見える所へ動かす。前と後ろのスクロールのボタンは行 B1 の RepeatButton で、Tab で止まらず、a11y の木から外す（WinUI の `TabView.xaml` 158・164 行目の `AccessibilityView="Raw"`、ボタンの種類は `TabView.cpp` 643・661 行目）。UIA の Scroll のパターンは行 AX4 と行 AX2 にある（9 巡目）
  - **実装の 2 つ目の提案（オーナーの決定ではない）:** ボタンは `ScrollButton` を渡した時だけ作る（WinUI の `TabView` はボタンを型紙に常に持ち（`TabView.xaml` 157〜164 行目）、Fluent v9 の `TabList` はあふれを扱わず、アプリが `Overflow` とメニューで包む（`react-tabs/stories/src/Tabs/TabListWithOverflow.stories.tsx` 231〜242 行目））。帯があふれている間だけ見せ（WinUI の `TabView.cpp` 1306〜1311 行目）、端に着いた側を使えなくする。押し続けると 50 ms の後に 100 ms ごとに繰り返す（`TabView.xaml` 158・164 行目の `Delay="50"`・`Interval="100"`）。1 回押すと 50 論理画素動かす（WinUI の `TabView.cpp` 30 行目の `c_scrollAmount`、1103〜1115 行目）。端からの距離が 0.1 未満なら端とみなす（同 697〜735 行目）。押してもフォーカスはタブに残る
- **a11y の役と状態:**

  | 部品 | 役 | 状態・関係 |
  | --- | --- | --- |
  | `TabStrip`（Tabs の帯、Stepper の帯を含む） | Tab（UIA の Tab、AccessKit の TabList） | 向き（`Required` は付けない。AccessKit は同じ値を IsRequiredForForm にも出し、NVDA が「必須」と読む。IsSelectionRequired は行 AX2 まで false。Issue #1447 の決定、§4.4.1 の UIA の試験の項）、タブの数（`SizeOfSet`。§4.4.1「数は入れ物に」で帯の節に書く。行 B13 で直した） |
  | タブ | TabItem | 選択、Disabled、`PositionInSet`（2 巡目の 10。数は帯の節から読まれる）。`Controls` は Stack の中身 |
  | Stepper の段 | TabItem | 上に加えて、「済み」「誤り」を説明（`Description`、UIA の FullDescription）に書く（2 巡目の 9）。今の段に `Current` = Step（行 B5 の Grill の Q17。§4.4.1「行の例外」。入れるのは行 B5 の実装の PR） |
  | Stack の中身 | 帯（Tabs と Stepper）と組む時は TabPanel（UIA の Pane）。単独の Stack は役を付けない（4 巡目の 4 で決定。Flutter の `TabBarView` も各ページを `SemanticsRole.tabPanel` で包む、`material/tabs.dart` 2376 行目） | 名前は選ばれたタブから labelled-by |
  | Expander・Accordion の見出し | Disclosure（AccessKit の `DisclosureTriangle`、UIA の Button と ExpandCollapse） | 開閉の状態。`HeadingLevel` がある時は、Heading（`Level`）の節の中に置く（1 巡目の 11） |
  | GroupBox | Group | 名前は見出しから labelled-by（9 巡目、行 AX1） |
  | 区切り | Separator（AccessKit の Splitter） | `Range`（下の「区切りの値」）、`Controls` は主の区画、名前は主の区画の `Name` から（2 巡目の 5・10）。向きは線の向き（実装の 6 つ目の問い 6） |
  | SplitView の区画 | Group（実装の 6 つ目の問い 8） | 名前は `SplitPane.Name`。区切りの `Controls` の先 |

  - Accordion に矢印のキーと、まとめる役は持たせない（1 巡目の前提の事実。APG の Accordion のキーは Enter・Space・Tab・Shift+Tab だけで、Fluent v9 も矢印を勧めない（`Accordion.types.ts` 44〜48 行目））
  - Accordion で閉じられない形（`Collapsible = false`）の開いている見出しは、押せない状態として a11y に示す（APG の `aria-disabled`）。フォーカスは取れたままにする（Fluent v9 の `useAccordionHeader.tsx` 74 行目と同じ）
  - 区画に `Name` が無い区切りは、Debug のビルドで a11y の段の不変条件の失敗にする。`Expandable` にハンドラが無い時と同じ扱いである（2 巡目の 10 で決定。§4.4.1「開く・閉じる」）
- **キー（決定。置き場所は KM2 の規則。新しいキーは修飾キーの無いものだけを受ける（行 B1 の問い 13））:**

  | 部品 | キー | 文脈 | すること | 決めた所 |
  | --- | --- | --- | --- | --- |
  | タブの帯 | 左右（縦の帯は上下） | 帯 | 次と前の使えるタブへ動いて選ぶ（自動の選択）。端で回る。右から左では左右を入れ替える（行 P03b） | 9 巡目 |
  | タブの帯 | Home・End | 帯 | 最初と最後の使えるタブ | 9 巡目 |
  | タブの帯 | Delete | 帯 | フォーカスのあるタブが閉じられるなら閉じる要求（動作 `tabstrip::Close`。実装の 3 つ目の問い 8） | 9 巡目 |
  | タブの帯 | Enter・Space | — | 自動の選択の帯では受けずに祖先へ渡す（ダイアログの既定のボタンなど）。行 B1 の SegmentedButton と同じ。手動の選択の帯は下の Stepper の行と同じ | 2 巡目の 3 |
  | Tabs | Ctrl+Tab・Ctrl+Shift+Tab、Ctrl+PageDown・Ctrl+PageUp | Tabs の根（文脈 `Tabs`） | 次と前の使えるタブを選ぶ。端で回る（WinUI の `TabView.cpp` 1517〜1545 行目） | 9 巡目、2 巡目の 2 |
  | Tabs | Ctrl+Shift+PageUp・Ctrl+Shift+PageDown | 同じ | 選ばれたタブの並べ替えの要求（動作 `tabs::MovePrevious`・`tabs::MoveNext`。端では何もしない。実装の 3 つ目の問い 8） | 9 巡目、2 巡目の 2 |
  | Tabs | Ctrl+F4 | 同じ | 選ばれたタブが閉じられるなら閉じる要求（動作 `tabs::Close`） | 9 巡目、2 巡目の 2 |
  | Stepper（と手動の選択の帯） | 左右（縦は上下）、Home・End | 帯 | フォーカスだけを動かす。使えない段と、順に進む時のまだ進めない段は飛ばし、端で回る（MUI の `useRovingTabIndex.ts` 190・207・311・388〜392 行目） | 2 巡目の 6 |
  | Stepper（と手動の選択の帯） | Enter・Space | 帯（文脈 `TabStrip && manual`） | フォーカスのある段を選ぶ（動作 `tabstrip::Select`、押した時に働く一点のキー）。選べない段は Disabled でフォーカスを失うので、Enter・Space は祖先へ渡る | 2 巡目の 6、実装の 4 つ目の問い 3 |
  | Expander・Accordion の見出し | Enter・Space | 見出し | 開け閉め（押して離すキーなので部品のハンドラ） | 1 巡目の前提の事実、KM2 の規則 |
  | 区切り | 区切りの向きに沿った 2 つの矢印 | 区切り | 区切りを `KeyboardStep` だけ動かす。右から左でも画面の向きのまま動かす。もう一方の 2 つは祖先へ渡す | 9 巡目、2 巡目の 4 |
  | 区切り | Enter | 区切り | 主の区画をたたむ・戻す。どちらもたためなければ受けずに祖先へ渡す | 9 巡目、1 巡目の 8、実装の 6 つ目の問い 10 |
  | 区切り | Home・End | 区切り | 主の区画を最小・最大にする | 9 巡目、2 巡目の 5 |
  | 区切り | Esc（ドラッグ中） | 区切り | ドラッグを取り消して元に戻す | 9 巡目 |
  | GroupBox | 見出しのアクセスキー | 窓 | 中の最初のフォーカスできるノードへ動かす | 9 巡目 |

  - 文脈 `Tabs` は Tabs の根（帯と中身の両方を含むノード）に付ける。中身のどこにフォーカスがあっても働き、入れ子の Tabs では内側が勝つ（部品の文脈は木の深い所にある。`src/XylemUI.Primitives/PrimitiveKeyBindings.cs` 9〜13 行目）。単独の `TabStrip`（Switcher の形、行 B5 の Pivot）は帯の中のキーだけを持つ（2 巡目の 2 で決定。WinUI の TabView も `ScopeOwner` を TabView 自身にし（`TabView.cpp` 77〜98 行目）、zed は文脈 `Pane` に置く（`assets/keymaps/default-windows.json` 490〜508 行目））
  - Ctrl+W と Alt+1〜9・Alt+0 は既定に置かない。zed の形を採るかは行 DK1 の Grill で決める（2 巡目の 3 で決定）
  - 区切りの Shift+矢印と PageUp・PageDown は持たない。大きく動かすのは Home・End とダブルクリックである（2 巡目の 4 で決定）
  - F6 で区画を巡るキーは SplitView に置かない。窓全体の領域を巡るキーとして行 DK1 の Grill で扱う（2 巡目の 5 で決定。zed は F6 を文脈 `Workspace` に置く、`default-windows.json` 634・642〜644 行目）
- **SplitView（8・9 巡目。区画の記述は 1 巡目の 7 で決定）:** 区画はキーの付いた一覧から作り、区画ごとの `SplitPane` を受ける。大きさは区画ごとの `Signal<double>` で、「画素で保つ」区画では論理画素、ほかの区画では重みである。ドラッグはポインタが動くたびに 2 つの区画のシグナルに `double` を書くだけで（例外は下の実装の 6 つ目の問い 20）、割り当てない（zed も `flexes` をその場で書き換える、`crates/workspace/src/pane_group.rs` 651 行目）。ドラッグ中は各区画を毎回並べ直す（9 巡目、zed の形）
  - 最小と最大は区画ごとに持つ。最大は Avalonia が持ち（`GridSplitter.cs` 743 行目）、zed は持たない（最小は 80 と 100 の固定値、`pane_group.rs` 23〜24 行目）
  - **主の区画（1 巡目の 8 で決定）:** 区切りの主の区画は、前（始まり側）の区画がたためればそれ、無ければ後ろの区画である。Enter はそれをたたみ、戻す時はたたむ前の大きさに戻す
  - **ドラッグ（1 巡目の 8 で決定）:** 最小で止め、たたまない（Avalonia と zed と同じ。zed は最小より小さい区画を縮めない、`pane_group.rs` 858〜860 行目）
  - **ダブルクリック（1 巡目の 9 で決定）:** 区切りの両側の 2 つの区画を、アプリが最初に渡した大きさ（作った時のシグナルの値）に戻す。zed は全部を等分にする（`pane_group.rs` 1559〜1561 行目）が、「画素で保つ」区画があると、等分では横の道具の区画が窓の幅の何分の 1 にもなる
  - **当たり（1 巡目の 9 で決定）:** 線は layout の中でテーマの太さを取り、当たりはそれより広い帯にして両側の区画に重ねる（zed の当たりは 4 px で（`pane_group.rs` 22 行目）、1 px の線（同 1161 行目）の真ん中に重ねる（同 1326〜1341 行目））。当たりの幅はテーマの値である（下の「テーマ」）
  - **区切りの値（2 巡目の 5 で決定）:** a11y の `Range` の値は主の区画の大きさ（論理画素）で、最小と最大は、その区切りが今の配置で主の区画に与えられる最小と最大（Home・End が行く値。主の区画の `Minimum`・`Maximum` と、隣の区画の最小・最大のうち、きつい方。実装の 6 つ目の問い 2）、`Step` は `KeyboardStep` である。Home は主の区画を最小に、End は最大にする。後ろの区画が主の時、Home は区切りを右（下）の端へ動かし、右の矢印は値を減らす（APG の Window Splitter の形）。読み取り専用は、下の「3 巡目で決めたこと」の 2 のとおりである
  - Grid の列と行の間の区切り（GridSplitter）は作らない。SplitView と同じ機能として数え、入れ子の SplitView で行も列も分ける。表の列の幅は行 B4 と行 DG1 の列の見出しが持つ（1 巡目の 10 で決定。§3.3「入れないもの」）
  - **実装の 6 つ目で決めたこと（2026-12-12、オーナーが問い 1〜8 をすべて推奨のとおりに決定。問い 1〜5 は [Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7650310287)、問い 6・7 は [Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7650407942)、問い 8 は [Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7650582529)）:**
    1. **たたんだ状態（問い 1）:** `SplitPane` に `Signal<bool>? IsCollapsed` を足し、たたんだかどうかを大きさと別に持つ。`null` なら部品が自分で持つ。たたんでも `Size` は書かないので、戻すとたたむ前の大きさになる。たたんだ区画は `Hidden` にして場所を取らず、中身の Scope を止める（Expander の閉じた中身と同じ）。アプリは `Collapsible` でない区画もシグナルでたためる（Enter はたたまない）。たたんだ区画の区切りを動かす操作（ドラッグ、矢印、Home・End、ダブルクリック、a11y の値）は、先に区画を戻し、戻った大きさから動かす。ドラッグ中の Esc は、押した時のたたんだ状態にも戻す。zed の Dock（`crates/workspace/src/dock.rs` 513・578 行目の `is_open`）、Avalonia の `SplitView`（`SplitView/SplitView.cs` 56 行目の `IsPaneOpenProperty`）、WinUI の `SplitView`（`microsoft.ui.xaml.controls.controls2.idl` 1618 行目の `IsPaneOpen`）も、開閉を大きさと別の bool で持つ
    2. **区切りの値の範囲（問い 2）:** 上の「区切りの値」のとおり、今届く範囲にする。`Maximum` の既定の無限大を支援技術に出さない
    3. **`SplitterLook` の状態（問い 3）:** `IsDragging` と `IsFocused` をシグナルにし、線は区切りごとに 1 回だけ作る。押す・離す・フォーカスが動くフレームで作り直さず、割り当てない（`TabLook<T>` と同じ理由）
    4. **画素の区画が入りきらない時（問い 4）:** 窓が「画素で保つ」区画の合計より狭くなったら、画素の区画も各区画の `Minimum` まで縮む（CSS の flex-shrink の既定の形。重みの区画は基準の大きさが 0 なので、先に縮みきる）。シグナルは書き換えない
    5. **キーの動作（問い 5）:** 区切りの文脈は `Splitter`（区画が左右に並ぶ区切りは `Splitter && horizontal`）で、動作は `splitter::MoveBackward`（左・上）、`splitter::MoveForward`（右・下）、`splitter::ToMinimum`（Home）、`splitter::ToMaximum`（End）、`splitter::ToggleCollapse`（Enter）、`splitter::CancelDrag`（Esc。ドラッグ中だけ受け、ほかは祖先へ渡す）である。`slider::*` を流用しないのは、値の向きの動作が、後ろの区画が主の時に画面の向きと逆になるためである
    6. **向き（問い 6）:** 区切りの a11y の向きと `SplitterLook.Orientation` は、線の向きである。区画が左右に並ぶ SplitView の区切りは縦（Vertical）になる（ARIA の separator の aria-orientation と同じ意味）
    7. **はみ出す中身（問い 7）:** 区画の箱は両軸を `Overflow.Clip` で切り抜く（スクロールの入れ物にはならない。Viewbox と同じ）。zed は最大化した区画だけを切り抜く（`crates/workspace/src/pane_group.rs` 577 行目）
    8. **区画の a11y（問い 8）:** 区画の箱は役 Group で、名前は `SplitPane.Name` である。区切りの `Controls` はその箱を指す。役の無い箱は a11y の木のノードにならず、関係の先にもならない（`src/XylemUI.Core/Accessibility/AccessibilityTree.cs` の `IdsOf`・`IdOf`）
  - **問い 9〜13 でオーナーが決めたこと（2026-12-12、5 つとも推奨のとおり。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7650621312)）:** `SplitViewOptions` の `Orientation` が横・縦以外、`KeyboardStep` が正の有限の数でない、`HitThickness` が 0 未満か有限でない時は、`ArgumentOutOfRangeException` を投げる。どちらの区画もたためない区切りの Enter は、受けずに祖先へ渡す。ドラッグとキーは、押した時（キーの時）の layout から 1 論理画素あたりの重み（重みの区画の重みの和を幅の和で割った値）を求め、動いた画素に掛けて 2 つの区画の重みを増減し、画素の区画は画素で増減する。こうすると、ほかの区画の幅は変わらない。SplitView の根は自分の大きさを持たず、アプリか親が与える。当たりの帯のポインタの形は、左右に並ぶ時は左右の矢印、上下の時は上下の矢印である（Avalonia の `GridSplitter.cs` 61〜62・444〜447 行目、zed の `pane_group.rs` 1531〜1541 行目）
  - **問い 14〜18 でオーナーが決めたこと（2026-12-12、5 つとも推奨のとおり。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7652058689)）:**
    1. **重みの和（問い 14）:** 重みの区画は、重みの和に関係なく、部屋全体を重みの比で分ける。CSS の flex-grow は和が 1 未満だと余りを空けるので、見えている重みの区画の和が 1 未満の時は、和が 1 になるように揃える（Avalonia の `Grid.cs` 1741 行目と WinUI の `Grid.cpp` 931 行目は和に関係なく比で全部を分け、zed は重みの和を区画の数に保つ。`pane_group.rs` 1615〜1616 行目）。ドラッグの 1 画素あたりの重みは、最小か最大に張りついた区画（動かす 2 つの区画を除く）を数えない。張りついた区画は重みの取り分を取らないので、数えると区切りがポインターからずれる
    2. **右から左（問い 15）:** 行 P03b に先送りする。右から左でも、矢印は画面の向きのまま区切りを動かし（上のキーの表）、ドラッグでは区切りがポインターに付いて動く（WinUI の `ResizeGripper.cpp` 196〜200・415〜418 行目）
    3. **重みの和が 0 の時（問い 16 を問い 19 で決め直した。[PR #1287 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1287#issuecomment-7652432145)）:** 見えている重みの区画の重みの和が 0 の時は、各区画を重み 1 として部屋を等しく分ける。区切りを動かす時の 1 画素あたりの重みも、この 1 として数えた重みと幅から求めるので、区切りはポインターに付いて動く。重みの区画に部屋が無い時（画素の区画の隣で 0 まで縮めた時）は、1 画素を重み 1 にする。zed は重みの和を区画の数に保ち、保てない値を読んだ時は全部を 1 にする（`pane_group.rs` 669〜672・1615〜1616 行目）。問い 16 の「残った部屋から求める」は、窓を広げた後に区切りを 1 画素動かすと、区画が残った部屋を全部取って跳んだので、やめた
    4. **縮んだ画素の区画を動かす起点（問い 17）:** 利用者が区切りを動かす時は、layout の幅から動かし、その値を `Size` に書く（Avalonia の `GridSplitter.cs` 721〜722・688 行目、WinUI の `TableView.cpp` 4423〜4424 行目）。窓の大きさが変わって縮んだ時は、`Size` を書き換えない（問い 4）
    5. **たたんだ主の区画の範囲（問い 18）:** 値は見えている大きさの 0 で、最小を 0 まで広げた、今届く範囲を出す（問い 2 と同じ考え）
    6. **重みの和が 0 の時の動き（問い 20。[PR #1287 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1287#issuecomment-7652523377)）:** 重みの和が 0 の時に区切りを動かしたら（ドラッグとキー）、最初に区切りが動いた時に、見えている重みの区画すべてのシグナルに 1 を書き、それから動かす。動かない押下、クリック、ダブルクリックは書かない（動きではないので）。これは問い 11 の例外で、動く区切りが両側の 2 つの区画のシグナルの外に書くのは、この時だけである。書かないと、動かした 2 つの区画の重みが 0 でなくなり、ほかの重み 0 の区画が幅 0 へ跳ぶ。Escape で取り消すと、1 を書いた区画をドラッグの前の値に戻す（NaN のような数でない値も、そのまま戻す）。ドラッグの途中でキーが区切りを動かしても、戻すのはドラッグの前の値である（[PR #1287 のレビュー](https://github.com/YUKIKEDA/XylemUI/pull/1287#issuecomment-7653608719) の B17・B18）
    7. **1 を書いた区画のダブルクリック（問い 21。[PR #1287 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1287#issuecomment-7653111486)）:** 問い 20 で 1 を書いた区画は、ダブルクリックで戻す大きさ（作った時の大きさ）も 1 にする。ダブルクリックで両側の 2 つが 0 に戻り、ほかの 1 の区画の横で幅 0 へ跳ぶことが無い。1 巡目の 9 はそのままで、Escape で取り消すと、戻す大きさも元に戻す。zed はダブルクリックで全部の区画を重み 1 にする（`pane_group.rs` 1559〜1561 行目）
- **Expander（9 巡目。形は 1 巡目の 11 で決定）:** `Signal<bool>` で開け閉めし、閉じた中身は保ったまま隠す（Flutter の `Expansible.maintainState` の既定 true）。向きは `Down` と `Up` で（WinUI の `Expander.idl` 46〜50 行目）、横の向きは持たない（横に開いて場所を取る区画は SplitView のたたむ動きと行 B5 の NavigationView が持つ）。開く前に取り消す口は持たない（WinUI の `ExpanderExpandingEventArgs` も何も持たない、`Expander.idl` 55〜58 行目）。開け閉めの高さは、中身を切り抜く箱に倍率（行 L14 の `LayoutStyle.HeightFactor`、0〜1）を付け、その値を動かす。倍率は、その layout で求めた中身の高さに掛ける（3 巡目の 1 で決定、Flutter の `Expansible` の `Align(heightFactor:)` と同じ形。下の「3 巡目で決めたこと」の 1）。倍率がどの高さに掛かり、何が倍率に勝つかは §3.2「高さの倍率」（行 L14）にある。倍率は中身を切らないので、Expander は中身を包む箱に `Overflow.Clip` を付ける。倍率を掛けた高さは padding と border の和より小さくならない（§3.2「高さの倍率」の「値」）ので、倍率と `Overflow.Clip` を持つ箱には padding も border も付けず、中身の余白はその内側の箱に置く（Flutter の `Expansible` も、余白を `Align(heightFactor:)` の内側に置く。`widgets/expansible.dart` 465〜467 行目）
  - **閉じた中身（4 巡目の 7 で決定。PR #1091 のレビューの O1）:** 中身（`content`）は初めて開いた時に作り、以後は保つ。閉じ終えたら中身の箱を `Hidden` で隠し、中身の Scope を止める（`Scope.Pause`。Stack と同じ）。開け閉めの間は隠さず、倍率を 0 と 1 の間で動かす。閉じ終えた時は `Hidden` にするので、倍率 0 のまま止めることはない。倍率だけで閉じると、Tab とナレーターが高さ 0 の中身に届くためである。Flutter の `Expansible` も、閉じ終えた中身を `Offstage` で隠し、`TickerMode` で止める（`widgets/expansible.dart` 454〜459 行目）。閉じている中身を作らないのは、Flutter の `ExpansionTile` の既定（`maintainState` が false、`material/expansion_tile.dart` 131 行目）と同じである。Accordion の区画も同じにする
- **実装の 5 つ目の問い（2026-12-13 にオーナーが 4 つとも推奨のとおりに決定。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7665019283)）:**
  1. **開け閉めの動き:** 公開の `ExpandMotion` を足し、`ExpanderOptions.Motion` と `AccordionOptions.Motion` で受ける。開く時と閉じる時に別の長さと曲線を持つ（WinUI 3f2cbed9 の `controls/dev/Expander/Expander.xaml` 43〜44・56〜57 行目は、開くのが 0.333 秒・(0, 0, 0, 1)、閉じるのが 0.167 秒・(1, 1, 0, 1)。Fluent v9 の `Collapse.ts` 11〜15 行目も、閉じる時の値を別に持つ）。既定の null と、動きを減らす設定では一度に開け閉めする。テーマ（実装の 7 つ目）が WinUI の値を渡す
  2. **Accordion の見出しの作り直し:** 同じキーの項目の値が変わると、見出しを作り直す。押せる外の箱（フォーカス、Disclosure の役、キー）は保ち、中の見出しだけを、区画の中の自分の Scope で作り直す（Flutter 3.47.8 の `material/expansion_panel.dart` は、build のたびに `headerBuilder` を呼ぶ）
  3. **項目に無い開いたキー:** 1 つだけ開く形で、開いているキーを持つ項目が無い時も、一覧から消えた時も、シグナルは書き換えず、何も開かない。そのキーが一覧に戻ると、その区画が開く（Fluent v9 1f59fc2 の `useAccordion.ts` 53〜64 行目は、制御された `openItems` を項目と照らして書き換えない。Stack の選んだキーと同じ）
  4. **`Up` の開け閉めの途中:** 中身は Down と同じく、切り抜く箱の上端にそろえる（行 L14 の倍率は子を箱の上にそろえたまま置く、§3.2「切らない」）。親が下にそろえる配置では、見出しは止まったままで、中身は見出しの側から上へ出てくる。WinUI の ExpandUp（`Expander.xaml` 72〜73 行目、中身の `TranslateY` を NegativeContentHeight から 0 へ動かす）と同じ見え方である
- **実装の 5 つ目の P1〜P4（PR #1331 のレビューの B1 から出た 4 つの問い。2026-12-13 にオーナーが 4 つとも推奨のとおりに決定。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7667112566)）:**
  - **途中で向きが変わった時（P1 で決定）:** 今の倍率から、新しい向きの長さに残りの距離の割合を掛けた長さで、その向きの曲線に沿って戻る（Flutter 3.47.8 の `animation/animation_controller.dart` 652〜666 行目の `remainingFraction`）。WinUI の、端から全部やり直す形（`Expander.xaml` 43・56 行目の `KeyTime="0"` の値）は採らない
  - **見出しを作り直す時（P2 で決定）:** 同じキーの項目の新旧を `EqualityComparer<T>.Default` で比べ、違う時だけ作り直す
  - **いくつも開く形の集合（P3 で決定）:** 項目に無いキーを含んでいても、1 つだけ開く形（問い 3）と同じく書き換えず、何も開かない（Fluent v9 1f59fc2 の `useAccordion.ts` 61 行目、Flutter 3.47.8 の `expansion_panel.dart` 339 行目）
  - **見出しのアクセスキー（P4 で決定）:** Expander と Accordion の見出しの中のアクセスキー（§13.1「窓全体のアクセスキー・Label・メニューバー」）は、ボタンと同じく見出しを押し、開け閉めする。WinUI 3f2cbed9 の Expander の見出しは ToggleButton で、`IsChecked` を `IsExpanded` と双方向に結ぶ（`controls/dev/Expander/Expander.xaml` 111 行目）。Avalonia 12.1.4 も ToggleButton（`src/Avalonia.Themes.Fluent/Controls/Expander.xaml` 230〜236 行目）で、GTK 4.18.6 の `GtkExpander` はニーモニックで開閉を反転する（`gtk/gtkexpander.c` 806〜810・846〜857 行目）
- **Accordion（9 巡目。閉じ方は 1 巡目の 12 で決定）:** 1 つだけ開く形（`Signal<TKey?>`）と、いくつも開く形（キーの集合）を持つ。1 つだけ開く形で開いている見出しを押すと閉じ、全部が閉じた状態（null）を許す（Flutter の `ExpansionPanelList.radio`、`material/expansion_panel.dart` 358 行目）。`Collapsible = false` では閉じず、上の a11y の表のとおり示す（Fluent v9 の既定、`useAccordion.ts` 55〜56 行目）。区画は Expander と同じく閉じた中身を保つ
- **GroupBox（9 巡目）:** 見出しで名前の付く Group で、見出しにアクセスキーを持つ。アクセスキーは見出しの文字の書き方（§13.1「窓全体のアクセスキー・Label・メニューバー」）で付け、押すと中の最初のフォーカスできるノードへ動く
- **Stepper（1 巡目の 13 で決定）:** `TabStrip` に段ごとの状態（済み、誤り）と使えるか、「順に進む」の設定を足した部品で、選び方は手動（`TabSelection.Manual`）である。順に進む時は、済んだ段と今の段の次までしか選べない。中身は Stack で、選んだ段のキーで出す。「次へ」「戻る」のボタンは持たず、アプリが置いてキーのシグナルを書く（Flutter の `controlsBuilder`、`material/stepper.dart` 344 行目も、ボタンをアプリに作らせる口である）。キーと a11y は MUI と同じ形である（段は役 tab、`aria-posinset`・`aria-setsize`、`StepButton.js` 118〜121 行目。順に進むのが既定、`Stepper.js` 121 行目）
  - **実装の 4 つ目で決めたこと（2026-12-12、オーナーが問い 1〜6 をすべて推奨のとおりに決定。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7646351845)）:**
    1. **中身（問い 1）:** Stepper は Tabs と同じく `content` と `StackOptions? stack` を受け、中身は帯と組んだ Stack の TabPanel で、段と Controls・LabelledBy でつなぐ。横の Stepper は帯を中身の上に、縦の Stepper は帯を中身の横に置く。Flutter の `Stepper` も段ごとに `content` を受け（`material/stepper.dart` 167 行目）、選んでいない段の中身を保つ（936〜937 行目の `Visibility(maintainState: true)`）
    2. **順に進む時に選べる段（問い 2）:** 選ばれた段、その前のすべての段、次の 1 段、済んだ（`Completed`）段である。MUI の `Step` も、順に進む時は今の段より後ろで済んでいない段を使えなくする（`Step.js` 103〜109 行目）。届かない段は `StepLook.IsEnabled` が false で、a11y は Disabled、矢印は飛ばし、押しても何もしない。この制限は利用者の操作（キーと押下）にだけ掛け、アプリがキーのシグナルに書く値と、部品の選び直しは制限しない
    3. **選ぶ動作（問い 3）:** 動作は `tabstrip::Select` の 1 つにし、Enter・Space を文脈 `TabStrip && manual` に置く。帯は `TabStripOptions.Selection` が `Manual` の時に文脈 `manual` を足し、Stepper は `Manual` の帯を使う。手動の帯の矢印はフォーカスだけを動かす（Fluent v9 の `TabList` の `selectTabOnFocus` が false の形、`TabList.types.ts` 80〜84 行目）
    4. **`StepLook<T>`（問い 4）:** 欄はすべてシグナルである（上の「見た目の関数に渡す状態」と同じ理由）
    5. **選択が変わった時のフォーカス（問い 5）:** 中身にフォーカスがある時に、理由を問わず（アプリの「次へ」のボタンを含む）選択が変わったら、新しい中身で最後にフォーカスのあったノード、無ければ中身の最初のフォーカスできるノード、無ければ選ばれた段へ動かす（WinUI の `TabView.cpp` 842 行目の `UpdateTabContent` から 986〜1010 行目）
       - **去る途中で選択が戻った時（2026-12-12、PR #1266 のレビューの任意 3 にオーナーが推奨のとおりに答えた。[PR #1266 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1266#issuecomment-7649194637)）:** `StackOptions.Motion` のある Stack で、中身が去り始めた時にフォーカスは中身から外れ、すぐ次の中身へ移る（上の「Stack」の「動きのある切り替えの間」、Issue #1428）。去り終える前に選択がその中身に戻ったら、フォーカスも戻す（その中身で最後にフォーカスのあったノード、無ければ最初のノード、無ければ選ばれた段かタブ）。Tabs の Ctrl+Tab でも同じである。WinUI の `TabView` は中身を動かさないので、この場合を持たない（`TabView.cpp` 963〜1010 行目）
    6. **測ること（問い 6）:** `tabs` の場面に 20 段 × 2,001 ノードの Stepper を置き、矢印のフレームと Enter のフレームの段ごとの時間と割り当て 0 を測る（下の「測ること」の 3。記録は `docs/benchmarks/b3-stepper.md`）
  - **PR #1266 の提案をオーナーが認めたこと（2026-12-12、5 つとも推奨のとおりに決定。[PR #1266 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1266#issuecomment-7647961021)）:** 段の Tab の止まり先は、フォーカスが帯の外から入る時、選ばれた段である（MUI の `StepButton.js` 135 行目の `tabIndex`）。`StepLook.Index` は 0 から数える（見た目が番号を出す時は 1 を足す。Flutter の `stepper.dart` 498 行目と MUI の `Step.js` 112 行目も 1 を足す）。`StepState.None` の段には説明を付けない。`StepperOptions.Orientation` が横でも縦でもない時は `ArgumentOutOfRangeException` を投げる（`TabStripOptions.Selection` も同じ）。文言の鍵は `stepCompletedDescription`・`stepErrorDescription` である
- **Viewbox（8 巡目。切り抜きは 1 巡目の 14 で決定）:** 中身を `ImageFit` で箱に合わせて縮める（大きくもする）変形のノードである。中身は制約無しで layout し、箱の大きさが変わっても中身の制約は変わらないので、中身の layout は走らず変形だけが変わる（Avalonia は中身を無限の大きさで測り（`Viewbox.cs` 132 行目）、Flutter は中身を制約無しで layout する（`rendering/proxy_box.dart` 2922 行目）。2 巡目の 11 の「測ること」の 7 がこれを確かめる）。はみ出す時（`Cover` と `None`）は切り抜く。Avalonia の `Viewbox` も `ClipToBounds` の既定が true で（`Viewbox.cs` 34 行目）、同じ `ImageFit` を使う `Image` と同じになる。`ImageFit` に `fitWidth`・`fitHeight` は足さない
  - **実装の 1 つ目で決めた形（行 B3 の実装の 1 つ目の PR）:** 算法は `LayoutAlgorithm.Viewbox(ImageFit)` で、箱は葉と同じく大きさを決める。測る関数は、中身の max-content の大きさに、内容の箱の既知の辺か、与えられた場所に合わせた倍率を掛けた大きさを返す（Avalonia の `Viewbox.MeasureOverride`、`Viewbox.cs` 128〜139 行目と `MediaExtensions.CalculateScaling`、`src/Avalonia.Base/Media/MediaExtensions.cs` 19〜98 行目。片方の辺しか決まっていない時は、その辺の倍率を両方に使う）。そのため、大きさを与えない Viewbox は中身の比で大きさが決まる。幅だけを与えた時に高さが中身の比で決まるのは、親の高さが決まっていない時だけである。親が高さを決めて与える時は、それも倍率を抑え、箱は縮めた中身の高さになる（幅 400、中身 200×200、親の高さ 100、`Contain` なら、倍率 0.5 で箱は 400×100。Avalonia も同じ）。中身は内容の箱の真ん中に置き、倍率は Viewbox が自分と中身の間に作るノードの変形に書く（Avalonia も内側の `ViewboxContainer` に置く、`Viewbox.cs` 44〜49 行目）。中身にアプリが付けた変形は、中身のまま残る
  - **切り抜きと縮み方（オーナーが PR #1141 の問い 1 で決定、2026-12-07）:** 切り抜きは両軸の `Overflow.Clip` にし、`MinWidth` と `MinHeight` を `Length.Px(0)` にする。`Clip` は切り抜くだけでスクロールの入れ物にならない。`Overflow.Hidden` はスクロールの入れ物になり、a11y の役割が ScrollViewer になる、中のフォーカスを見せるためにスクロールする、スクロールの範囲を持つ、の 3 つが付いてくるので使わない。最小の大きさを 0 にするので、flex と grid の中でも中身より小さく縮む（CSS Flexbox §4.5 の自動の最小の大きさを、`Hidden` を使わずに 0 にする）。Avalonia（`Viewbox.cs` 34 行目の `ClipToBounds` と 136 行目）と Flutter の `RenderFittedBox`（`rendering/proxy_box.dart` 2922・2935 行目）も、切り抜くだけでスクロールはせず、与えられた場所に収まる大きさになる
- **文言（行 LC4 の辞書に足すことは決定、Issue #910。中身は 2 巡目の 7・8・9・10 で決定）:**

  | 鍵 | 英語 | 日本語 | 使う所 | 出典 |
  | --- | --- | --- | --- | --- |
  | `closeButtonLabel` | "Close" | 「閉じる」 | タブの閉じるボタンの名前と Tooltip | Flutter の `material/material_localizations.dart` 1191 行目（82 言語）。行 B7 も同じ鍵を足すので、先に入る行が足し、後の行は使う |
  | 帯のスクロールのボタン（後ろ） | "Scroll tab list backward" | 「タブ一覧を後ろへスクロール」 | スクロールのボタンの Tooltip | WinUI の `TabView/Strings/en-us/Resources.resw` 140〜141 行目と `ja-JP` の同じ行。英語と日本語だけ |
  | 帯のスクロールのボタン（前） | "Scroll tab list forward" | 「タブ一覧を前へスクロール」 | 同じ | 同じ 144〜145 行目 |
  | Stepper の済み | "Completed" | 「完了」 | 段の説明 | Flutter の `StepState.complete`（`material/stepper.dart` 40 行目）の名前。英語と日本語だけ |
  | Stepper の誤り | "Error" | 「エラー」 | 段の説明 | 同じ `StepState.error`（47 行目）。英語と日本語だけ |

  - 選ばれたタブの閉じるボタンの Tooltip には、`tabs::Close` のキーをキーマップから引いて、メニューと同じく別の文字として添える（`element.KeyBindingFor<T>()`、`src/XylemUI.Core/Elements/ElementExtensions.cs` 1526 行目、`ToDisplayString(PrimitiveStrings)`、`src/XylemUI.Primitives/KeyDisplayExtensions.cs` 32 行目）。ほかのタブでは文だけを出す（zed の `Tooltip::for_action_in`、`crates/workspace/src/pane.rs` 3037〜3048 行目）。「{0} ({1})」の書式のメッセージは足さない
  - タブの位置、Expander と Accordion の開閉、区切りの名前、GroupBox には文言を足さない（2 巡目の 10 で決定）。UIA の PositionInSet・SizeOfSet と ExpandCollapse の状態が伝え、区切りと GroupBox の名前は labelled-by で取る
  - 行 AX2 で AccessKit の `invalid` が UIA に出るようになった時に、Stepper の誤りを状態へ移すかは、行 AX2 の行の文に書いた（2 巡目の 9 で決定）
- **テーマ（1 巡目の 15 で決定）:** 写す元は部品ごとに違う。どの値も、写した元のファイルと行をこの節の表に書いてから実装の 7 つ目（7a と 7b）に入れ、ハイコントラストは §13.2 の 8 色で上書きする（行 B1 と同じ）

  | 部品 | 写す元 |
  | --- | --- |
  | Tabs の帯（下線の形） | Fluent v9 の `TabList`（`react-tabs`、`TabList.types.ts` 51〜102 行目の `appearance`・`size`・`vertical`）。行 B5 の Pivot と SelectorBar も使う |
  | Tabs の帯（文書のタブの形） | WinUI の `TabView`（`TabView_themeresources.xaml`、幅の 3 つの形は `TabView.idl` 6〜11 行目）。閉じるボタンを持つ。行 DK1 と文書のタブが使う |
  | Accordion | Fluent v9 の `react-accordion` |
  | Expander | WinUI の `Expander_themeresources.xaml` |
  | 区切り、GroupBox、Stepper | Fluent 2 のトークン（線、余白、角丸）から組み、どのトークンから作ったかを書く。区切りの当たりの幅もここで決める |

  - `Compact` でも B3 の部品の寸法は変えない。WinUI の Compact の辞書（`controls/dev/dll/DensityStyles/Compact.xaml` 8〜23 行目）に、TabView・Expander・区切りの値が無いためである（2 巡目の 11 で決定）
- **値の表（実装の 7 つ目。7a と 7b が使う。上の表の写す元から写した値。fluentui の部品は `f9720c3`、トークンは `1f59fc2`、WinUI は microsoft-ui-xaml `3f2cbed`）:** 長さは論理画素で、トークンの名前は Fluent 2 のものである
  - 下線のタブの帯（react-tabs。`T` は `react-tabs/library/src/components/Tab/useTabStyles.styles.ts`、`TL` は同じ所の `TabList/useTabListStyles.styles.ts`）

    | 値 | small | medium | large | 元 |
    | --- | --- | --- | --- | --- |
    | 横のタブの余白（縦、横） | `spacingVerticalSNudge`、`spacingHorizontalSNudge` | `spacingVerticalM`、`spacingHorizontalMNudge` | `spacingVerticalL`、`spacingHorizontalMNudge` | T 64〜85 行目 |
    | 縦のタブの余白（縦、横） | `spacingVerticalXXS`、`spacingHorizontalSNudge` | `spacingVerticalSNudge`、`spacingHorizontalMNudge` | `spacingVerticalS`、`spacingHorizontalMNudge` | T 68〜90 行目 |
    | アイコンと文字の間 | `spacingHorizontalXXS` | `spacingHorizontalSNudge` | `spacingHorizontalSNudge` | T 64〜90 行目 |
    | 文字（選ばれていない、選ばれた） | body1、body1Strong | body1、body1Strong | body2、subtitle2 | T 540〜583 行目 |
    | 横の帯の印（太さ、左右の内側） | `strokeWidthThick`、`spacingHorizontalSNudge` | `strokeWidthThicker`、`spacingHorizontalM` | `strokeWidthThicker`、`spacingHorizontalM` | T 470〜517 行目 |
    | 縦の帯の印（太さ、上下の内側） | `strokeWidthThicker`、`spacingVerticalXS` | `strokeWidthThicker`、`spacingVerticalS` | `strokeWidthThicker`、`spacingVerticalMNudge` | 同じ |

    - タブの角丸は `borderRadiusMedium`（T 44 行目）、印の角丸は `borderRadiusCircular`（T 438 行目）である。印は横の帯で下端、縦の帯で始まりの端に置く
    - 選ばれた印の色は `colorCompoundBrandStroke`、ホバーと押下で `…Hover`・`…Pressed`、使えないタブで `colorNeutralForegroundDisabled` である（T 437〜468 行目）。ホバーと押下の灰色の印は `colorNeutralStroke1Hover`・`colorNeutralStroke1Pressed` で、使えないタブには出さない（T 346〜374 行目）
    - 文字の色は `colorNeutralForeground2`（ホバー・押下で `…Hover`・`…Pressed`）、選ばれたタブで `colorNeutralForeground1`、アイコンは選ばれたタブで `colorCompoundBrandForeground1`、使えないタブで `colorNeutralForegroundDisabled` である（T 91〜177 行目）
    - フォーカスの輪は `strokeWidthThick` の `colorStrokeFocus2` をタブの角丸の矩形に描く（T 313〜326 行目）
    - ハイコントラスト: 選ばれた印は `ButtonText`、灰色の印は `Highlight` である（T 359〜382・453〜463 行目）
  - 文書のタブの帯（WinUI の TabView。`TR` は `controls/dev/TabView/TabView_themeresources.xaml`、`TX` は同じ所の `TabView.xaml`）

    | 値 | 値の中身 | 元 |
    | --- | --- | --- |
    | 帯の上の余白 | 8 | TR 239 行目 |
    | タブの最小の高さ | 32 | TR 242 行目 |
    | `Equal` の幅の最小と最大 | 100 と 240 | TR 243〜244 行目 |
    | タブの余白（閉じるボタンあり、なし） | 8,3,4,3 と 8,3,8,3 | TR 253〜254 行目 |
    | 見出しの文字 | 12、選ばれたタブは SemiBold | TR 245 行目、TX 351・370・389 行目 |
    | アイコンの大きさと文字までの間 | 16 と 10 | TR 246〜247 行目 |
    | 角丸 | 上の 2 つの角だけ 8（`OverlayCornerRadius`） | TX 297・562 行目 |
    | タブの間の線 | 幅 1、上下に 8 の余白 | TX 553 行目、TR 266 行目 |
    | 閉じるボタン | 32×24、字の大きさ 12、角丸 4、左に 4 | TR 248〜252 行目、TX 179 行目 |
    | スクロールのボタン | 32×24、字の大きさ 8、角丸 4 | TR 255〜257 行目、TX 586 行目 |
    | 選ばれたタブの足の曲線 | 半径 4 の外向きの曲線を両の下端に付け、中身の線とつなぐ | TX 547〜551 行目、`TabViewItem.cpp` 98〜123 行目 |

  - Expander（WinUI。`ER` は `controls/dev/Expander/Expander_themeresources.xaml`、`EX` は同じ所の `Expander.xaml`）

    | 値 | 値の中身 | 元 |
    | --- | --- | --- |
    | 見出しと中身の最小の高さ | 48 | ER 77 行目 |
    | 見出しの余白 | 左に 16 | ER 80 行目 |
    | 枠の太さ | 1（ハイコントラストは 2） | ER 14・62 行目 |
    | 角丸 | 4（`ControlCornerRadius`）。開いている間、見出しは中身の側の 2 つの角を四角にする | EX 26・35・64 行目 |
    | 開閉の印のボタン | 32×32、左に 20・右に 8、角丸 4 | ER 81・84 行目、ER 280 行目 |
    | 開閉の印の字 | 大きさ 12、下向き E70D と上向き E70E | ER 82〜85 行目 |
    | 中身の余白と枠 | 16。枠は見出しの側を除く 3 辺 | ER 86〜88 行目 |

    - 見出しの背景は、ホバーと押下で変えない。印のボタンの背景だけが、ホバーで `SubtleFillColorSecondary`、押下で `SubtleFillColorTertiary` になる（ER 103〜184 行目）
  - Accordion（react-accordion。`H` は `react-accordion/library/src/components/AccordionHeader/useAccordionHeaderStyles.styles.ts`）

    | 値 | 値の中身 | 元 |
    | --- | --- | --- |
    | 見出しの最小の高さ | small 32、ほかは 44 | H 49・56〜57 行目 |
    | 見出しの余白 | 左 `spacingHorizontalMNudge`、右 `spacingHorizontalM`。印が終わりの側なら左 `spacingHorizontalM`、右 `spacingHorizontalMNudge` | H 48・71〜76 行目 |
    | 見出しの文字 | small 12/20、medium body1、large 16/22、extra-large 20/28 | H 53・56〜67 行目 |
    | 開閉の印 | 20（`fontSizeBase500`）、文字との間 `spacingHorizontalS` | H 80〜97 行目 |
    | 中身の外の余白 | 左右に `spacingHorizontalM` | `AccordionPanel/useAccordionPanelStyles.styles.ts` 17〜19 行目 |
    | 文字の色 | `colorNeutralForeground1`、使えない時 `colorNeutralForegroundDisabled` | H 20〜21・77〜79 行目 |
- **実装の 7 つ目の問い（2026-12-13 にオーナーがすべて推奨のとおりに決定。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668457130)。退けた案は `docs/design-decisions.md` の「行 B3 のテーマ」）:**
  - **公開 API と値の表（Q0 で決定）:** 実装の 7a の最初のコミットで、この節に書く。API は次のとおりである

    ```csharp
    // XylemUI.Theme.Fluent の Fluent に足す。部品の見た目のない引数は Primitives の同じ名前の部品と同じである
    public enum TabListAppearance : byte { Transparent, Subtle, SubtleCircular, FilledCircular } // 既定 Transparent
    public enum TabSize : byte { Small, Medium, Large }                                         // 既定 Medium
    public enum TabWidthMode : byte { Equal, SizeToContent, Compact }                            // 既定 Equal

    // 下線の形（react-tabs の TabList）。label は、タブの中身（文字とアイコン）を作る
    public static Element TabStrip<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
        Func<TabLook<T>, Element> label, TabStripOptions<T>? options = null,
        TabListAppearance appearance = TabListAppearance.Transparent, TabSize size = TabSize.Medium) where TKey : notnull;
    public static Element Tabs<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
        Func<TabLook<T>, Element> label, Func<IReadOnlySignal<T>, Element> content, TabStripOptions<T>? strip = null,
        StackOptions? stack = null, TabListAppearance appearance = TabListAppearance.Transparent, TabSize size = TabSize.Medium)
        where TKey : notnull;

    // 文書のタブ（WinUI の TabView）。閉じるボタンとスクロールのボタンの中身は、options に無ければテーマが入れる
    public static Element DocumentTabStrip<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
        Func<TabLook<T>, Element> label, TabStripOptions<T>? options = null, TabWidthMode widthMode = TabWidthMode.Equal)
        where TKey : notnull;
    public static Element DocumentTabs<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
        Func<TabLook<T>, Element> label, Func<IReadOnlySignal<T>, Element> content, TabStripOptions<T>? strip = null,
        StackOptions? stack = null, TabWidthMode widthMode = TabWidthMode.Equal) where TKey : notnull;

    // Stepper。label は段の名前を作る。番号の丸と線はテーマが描く
    public static Element Stepper<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
        Func<StepLook<T>, Element> label, Func<IReadOnlySignal<T>, Element> content, StepperOptions<T>? options = null,
        StackOptions? stack = null) where TKey : notnull;

    // SplitView。options に Splitter と HitThickness が無ければ、テーマの線と当たりの幅を入れる
    public static Element SplitView<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> panes, Func<T, TKey> key, Func<T, SplitPane> pane,
        Func<IReadOnlySignal<T>, Element> content, SplitViewOptions? options = null) where TKey : notnull;
    ```

    - Expander・Accordion・GroupBox の API は、下の「実装の 7b の公開 API」に書いた
  - **Tabs の帯の 2 つの形（Q1 で決定）:** 下線の形と文書のタブは別の関数にする。下線の形は react-tabs の `appearance` の 4 種（`TabList.types.ts` 41〜51 行目）と `size` の 3 種（91〜96 行目）を受け、文書のタブは TabView の幅の 3 つの形（`TabView.idl` 6〜11 行目）を受ける
  - **選んだ印の動き（Q2 で決定）:** 下線の形の選んだ印は、前に選ばれていたタブの位置と長さから、新しいタブの位置と長さへ滑る。長さは `durationSlow`（300 ms）、曲線は `curveDecelerateMax`（0.1, 0.9, 0.2, 1）で、動きを減らす設定では一度に移る（`useTabAnimatedIndicator.styles.ts` 23〜34 行目）。円の形（`SubtleCircular`・`FilledCircular`）は印を持たない（`useTabStyles.styles.ts` 630 行目）。Theme.Fluent に動きのトークン（react-motion の `motionTokens.ts` 8〜24 行目）を足す
  - **区切りの当たり（Q8 で決定）:** 当たりの幅は 8（線の両側に 4）にする。Fluent の `TableResizeHandle` の 16（`useTableResizeHandleStyles.styles.ts` 23〜24 行目）は両側の区画に 8 ずつ重なり、区画の端のスクロールバーの当たりを奪う。zed の 4（`pane_group.rs` 22 行目）はマウスでつかみにくい
  - **Stepper の形（Q7 で決定）:** 番号の丸（直径 24。Flutter の `material/stepper.dart` 122 行目の `_kStepSize`）と段の名前を並べ、段の間を線でつなぐ。色は下の表のとおり状態ごとにトークンで分ける
  - **WinUI から写す部品の色（Q10 で決定）:** 文書のタブと Expander は、寸法を WinUI から写し、色は役の同じ Fluent 2 のトークンに置き換える。Calendar の問い 1 と同じく、テーマ全体の色を 1 つのトークンの組で決め、ブランドの色とハイコントラストの 8 色の上書きをそのまま効かせる。対応は次のとおりである

    | WinUI の色の資源 | Fluent 2 のトークン |
    | --- | --- |
    | `CardBackgroundFillColorDefault` | `colorNeutralCardBackground` |
    | `CardBackgroundFillColorSecondary` | `colorNeutralBackground2` |
    | `CardStrokeColorDefault`、`DividerStrokeColorDefault` | `colorNeutralStroke2` |
    | `TextFillColorPrimary`・`Secondary`・`Tertiary`・`Disabled` | `colorNeutralForeground1`・`2`・`3`・`colorNeutralForegroundDisabled` |
    | `SubtleFillColorTransparent`・`Secondary`・`Tertiary` | `colorSubtleBackground`・`colorSubtleBackgroundHover`・`colorSubtleBackgroundPressed` |
    | `LayerOnMicaBaseAltFillColorTransparent`・`Secondary`・`Default` | `colorTransparentBackground`・`colorSubtleBackgroundHover`・`colorSubtleBackgroundPressed` |
    | `SolidBackgroundFillColorTertiary` | `colorNeutralBackground1` |
    | `SolidBackgroundFillColorBase` | `colorNeutralBackground1`（決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)。窓の地と同じにする。行 B4 の実装の 13e）。WinUI の値は Light #F3F3F3・Dark #202020（`controls/dev/CommonStyles/Common_themeresources_any.xaml` 281・71 行目）、Fluent 2 の値は Light #FFFFFF・Dark #292929（`packages/tokens/src/alias/lightColor.ts`・`darkColor.ts` 67 行目）。WinUI の窓の土台の層の色である。テーマは窓の土台（`FluentRoot` の根の箱と、Mica を使えない時の単色。§13.2「根の箱」「Mica と Acrylic」）をすでに `colorNeutralBackground1` で塗るので、同じ役の色をそれにそろえる |
    | `ControlSolidFillColorDefault` | `colorNeutralBackground1`（行 B4 の実装の 13a の問い 10 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7947790230)） |
    | `ControlOnImageFillColorDefault` | `colorNeutralBackground1`（透けない地。WinUI は明 `#C9FFFFFF`・暗 `#B31C1C1C` の透ける地で、Fluent 2 に当たるトークンが無い。行 B4 の実装の 13a で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7948858369)） |
    | `AccentFillColorDefault` | `colorCompoundBrandBackground`（PR 7 の問い 5） |

    - ハイコントラストは、WinUI の HighContrast の辞書の System 色（`TabView_themeresources.xaml` 161〜236 行目、`Expander_themeresources.xaml` 53〜74 行目）を、§13.2 の 8 色に写す
  - 実装の 7b の決定（Q3〜Q6）は、7b の項に書く。Q3 は Accordion の大きさ 4 種と印の位置（Start と End。`AccordionHeader.types.ts` 5〜6 行目）、Q4 は Accordion の開け閉めを高さだけ 200 ms・(0.8, 0, 0.2, 1) で動かすこと、Q5 は Expander の印の下向きの字を開け閉めと同じ動きで 180 度回すこと、Q6 は GroupBox を Card の outline の形の枠にし、見出しを枠の中の上に置くことである
- **Stepper と区切りの値（Q7・Q8 の決定から組んだ値。トークンは `1f59fc2`）:**

  | 値 | 値の中身 |
  | --- | --- |
  | 番号の丸 | 直径 24、`borderRadiusCircular`、枠 `strokeWidthThin`。番号の文字は caption1Strong |
  | 丸と名前の間、段と線の間 | `spacingHorizontalS`（8） |
  | 段をつなぐ線 | `strokeWidthThin`、`colorNeutralStroke1`。済んだ段の後ろの線は `colorCompoundBrandStroke` |
  | 選ばれた段 | 丸は `colorCompoundBrandBackground` の塗りに `colorNeutralForegroundOnBrand` の番号、名前は body1 の `colorNeutralForeground1`。名前の太さは変えない（S1 で決定） |
  | 選ばれていない段 | 丸は `colorNeutralStrokeAccessible` の枠に `colorNeutralForeground2` の番号、名前は body1 の `colorNeutralForeground2` |
  | 済んだ段 | 丸は `colorCompoundBrandBackground` の塗りに `colorNeutralForegroundOnBrand` のチェックの字 |
  | 誤りの段 | 丸は `colorStatusDangerBackground3` の塗りに `colorNeutralForegroundOnBrand` の「!」、名前は `colorStatusDangerForeground1` |
  | 使えない段 | 丸の枠と番号と名前は `colorNeutralStrokeDisabled`・`colorNeutralForegroundDisabled` |
  | 段のフォーカスの輪 | 下線のタブと同じ（`strokeWidthThick` の `colorStrokeFocus2`） |
  | 区切りの線 | `strokeWidthThin`、`colorNeutralStroke1`（`react-table` の `useTableResizeHandleStyles.styles.ts` 45・50 行目、`react-drawer` の `drawerSeparatorStyles.ts` 5・10 行目）。ドラッグ中とフォーカス中は `strokeWidthThick` の `colorCompoundBrandStroke` |
  | 区切りの当たりの幅 | 8 |

  - ハイコントラスト: 選ばれた段と済んだ段の丸は `Highlight` の塗りに `HighlightText`、線と枠は `ButtonText`、使えない段は `GrayText`、区切りの線は `ButtonText`（ドラッグ中とフォーカス中は `Highlight`）である
- **実装の 7a で決めたこと（2026-12-13 にオーナーがすべて推奨のとおりに決定。[Issue #1089 のコメント 7668579456](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668579456) と [7668631744](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668631744)。退けた案は `docs/design-decisions.md` の「行 B3 のテーマ: 下線のタブのアイコン」と「行 B3 のテーマの Stepper と区切り」）:**
  - **タブのアイコン（決定）:** Primitives に、`Primitive.Icon` で作ったノードを見分ける internal の目印を 1 つ足す（`Icon.cs` の `IconsUnder`・`GapIcons`・`ColorIcons`・`CollapseAllButIcons`）。下線のタブは、選ばれたタブのアイコンを `colorCompoundBrandForeground1` にし、アイコンと文字の間を書く（react-tabs の `useTabStyles.styles.ts` 64〜90・158〜177 行目）
  - **文書のタブのアイコン（決定）:** テーマは目印で見つけたアイコンに大きさ 16 と文字までの間 10 を書く。`Compact` で選ばれていないタブは、アイコンとその祖先でないノードを隠し、間を 0 にする。アイコンの無いタブでは文字だけが消える（WinUI の `TabView.xaml` 476〜490 行目）
  - **Stepper の線と輪（決定）:** 段をつなぐ線は長さ 16 の固定で、段の節点の中に絶対配置で置き、最後の段には出さない。段の節点は四辺に `spacingHorizontalXS`（4）の余白と `borderRadiusMedium` の角丸を持ち、フォーカスの輪は丸と名前だけを囲む。段と線の間の 8 は節点の端から測る（Flutter の `material/stepper.dart` 885〜931 行目）
  - **Stepper の選ばれた段の名前（S1 で決定。2026-12-13 にオーナーが (3) に決定。[Issue #1089 のコメント 7669811584](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7669811584)）:** 選ばれた段の名前も、ほかの段と同じ body1 の太さにし、色だけを `colorNeutralForeground1` に変える。Flutter の Stepper も、選ばれた段の名前を太くしない（`material/stepper.dart` 680〜693 行目）。太さを変えないので、選ぶたびに後ろの段がずれず、選択のフレームの layout は見た目のない Stepper と同じ節点だけを測る
  - **Stepper の誤りの段のハイコントラスト（決定）:** Canvas の塗りに、`ButtonText` の枠と「!」を描く
  - **区切りの太い線（決定）:** ドラッグ中とフォーカス中の太さ 2 の線は、layout の幅 1 を変えずに中心をそろえて重ね、両側に 0.5 ずつはみ出して描く。区画は動かず、layout は走らない
- **実装の 7a の作り（作者の判断。internal の口の名前と置き場で、オーナーの決定ではない）:**
  - テーマが帯の中に届く口として、Primitives に internal の欄を足した。`TabStripOptions.Gap`（タブの間。円の形のタブの間を react-tabs の `useTabListStyles.styles.ts` 31〜54 行目の値で書く）、`TabStripOptions.ShrinkTabs`（横の帯の list の最小幅を外し、`Equal` のタブを最小の幅まで縮める。WinUI の `TabView.cpp` 1180〜1230 行目の clamp と同じ幅になる）、`Primitive.TryLaidOutBox`（滑る印が選ばれたタブの矩形を読む）、`Icon.cs` の `IconsMade`・`SizeIcons`（後から作られたアイコンにも、作られた時に大きさと間と色を書く。走るのは、そのアイコンを中に持つ部品の Effect だけで、木のほかの部品の Effect は走らない。別の部品へ移したアイコンは新しいアイコンと数えず、移った先の部品が次に変わる時に書く。Issue #1614）である。Primitives の公開の API は増やしていない
  - `SplitViewOptions.HitThickness` の既定は Primitives で 8 なので、テーマは当たりの幅を書かない。アプリが渡した値はそのまま使う
  - 文書のタブの帯の背景と下の線は、テーマが `Leading` の中に置く横に広い背景の箱で描き、帯の根で横を切る（テーマは帯の list のノードに見た目を書けない）
- **UIA で読んで直したこと（行 B3 の 7b の UIA のテストで見つけた。作者の判断で、オーナーの決定ではない）:**
  - **テーマの切り抜く箱:** テーマが描くものを切るだけの箱は `Overflow.Clip` にし、`Overflow.Hidden` にしない。`Hidden` の箱はスクロールの入れ物で、a11y の木では役 ScrollViewer（UIA の Pane「領域」）になる（`AccessibilityTree.cs` の `RoleOf`）。役のある節は名前の文字を集める道を止めるので、文書のタブの名前とタブのパネルの名前が空になっていた。`Hidden` の箱の最小の幅は 0 なので、`Clip` にした箱には `MinWidth(0)` を書いて layout を変えない
  - **段の番号:** 段の丸の番号は a11y の木から外し、段の名前は、どの状態でも `label` の文字だけにする（上の公開 API の「label は段の名前を作る」）。済みと誤りの段の印は `Primitive.Icon` なので、もともと木に無い。段の位置は `PositionInSet` が伝える。MUI の `StepIcon` も番号を読ませない（mui/material-ui fb78f04 の `StepIcon.js` 97〜110 行目の番号の `text` は、`SvgIcon.js` 139 行目の `aria-hidden` の中にある）。Flutter の Stepper は番号を名前に含め、済みの段では印だけになる（flutter 737ba8f の `material/stepper.dart` 487〜498 行目）ので、状態で名前が変わる。これには合わせない
  - **選ばれていないタブ:** タブの帯のタブはいつも `SemanticsStates.Selectable` を持ち、Windows は選ばれていないタブにも選択の値（false）を書いて、UIA の SelectionItem を持たせる（§4.4.1「選択できる状態」、Issue #1473）。WinUI の `TabViewItemAutomationPeer.cpp`（3f2cbed）20〜28 行目は、選択に関係なく SelectionItem を返す
- **実装の 7a の上流と違う所（D1〜D4。2026-12-13 にオーナーが 4 つとも (a) に決定。[Issue #1089 のコメント 7669766915](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7669766915)。退けた案は `docs/design-decisions.md` の「行 B3 のテーマ: 上流と違う所」）:**
  - **滑る印の端（D1 で決定）:** 印は幅を動かし、端の丸みは保つ。react-tabs は印を `scaleX` で伸び縮みさせ、滑っている間は端も伸びる（`useTabAnimatedIndicator.styles.ts` 36〜49・88〜109 行目）。始まりと終わりの見た目は同じである
  - **円の形のタブの内側の輪（D2 で決定）:** 外は `strokeWidthThick` の `colorStrokeFocus2`、内は `strokeWidthThin` の `colorNeutralStrokeOnBrand` で、上流と同じにする（`useTabStyles.styles.ts` 327〜341 行目）
  - **親の状態に従う子の色（D3 で決定）:** 選ばれたタブのアイコンのホバーと押下の色（`useTabStyles.styles.ts` 158〜177 行目）と、ハイコントラストの文書のタブで、タブにポインタが乗った時と押された時の閉じるボタンの色（WinUI の `TabView.xaml` 320・330 行目）は、親の疑似状態で子の見た目を変える Core の口が要る。口は行 P02d5（Issue #1360）で足し、この 2 つの差はそこで写した。7a は子を休みの時の色のままにしていた。口の形は §2.13「親の状態に従う子の見た目」で、テーマはタブの箱に `StateGroup` を付け、アイコンと閉じるボタンにグループの Hovered・Pressed を書く（行 P02d5 の問い 9）
    - **ハイコントラストの選ばれたタブのアイコン（Issue #1540 でオーナーが決定、[Issue #1540 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1540#issuecomment-7911477952)）:** transparent と subtle の見た目で、選ばれたタブのアイコンは、タブのホバーと押下の間だけ `HighlightText`（`colorNeutralForeground1Hover`・`…Pressed`。文字と同じ色）にする。休みの時は上流のトークンのまま `colorCompoundBrandForeground1`（`Highlight`）である。上流のトークンの組では、ホバーと押下の背景（`colorTransparentBackgroundHover`・`colorSubtleBackgroundHover`）も、アイコンの `colorCompoundBrandForeground1Hover`・`…Pressed` も `hcHighlight` で（`highContrastColor.ts` 52〜53・111〜112・122〜123 行目）、アイコンが背景に溶けて消える。上流はこの 2 つの見た目に forced-colors の上書きを持たない。色の組は、上流が Highlight で塗るタブ（filled-circular）の forced-colors のホバーで、文字とアイコンに付ける `HighlightText` に合わせた（`useTabStyles.styles.ts` 255〜268 行目）。上流から外れる所で、採らなかった案は `docs/design-decisions.md`「行 B3 のテーマ: ハイコントラストの選ばれたタブのアイコン」に書いた
  - **下線のタブのアイコンの大きさ（D4 で決定）:** 目印で見つけたアイコンに、テーマが small と medium で 20、large で 24 を書く（`useTabStyles.styles.ts` 540〜554 行目）
  - 使えないタブの閉じるボタン（作者の判断）: 隠さずに使えない色で見せ、押しても閉じない。WinUI の閉じるボタンも、使えないタブで字を使えない色にして残す（`TabView.xaml` 401〜403 行目）
- **実装の 7b の公開 API（Q0 の決定のとおり、7b の最初のコミットで書いた）:**

  ```csharp
  // XylemUI.Theme.Fluent に足す
  public enum AccordionSize : byte { Small, Medium, Large, ExtraLarge }   // 既定 Medium（AccordionHeader.types.ts 5 行目）
  public enum ExpandIconPosition : byte { Start, End }                    // 既定 Start（同じ 6 行目）

  // Expander（WinUI の Expander）。見出しの右に開閉の印のボタンを描き、中身を余白と枠の付いた箱に入れる
  public static Element Expander(Signal<bool> isExpanded, Element header, Func<Element> content, ExpanderOptions? options = null);

  // Accordion（react-accordion）。3 つの多重定義は Primitives と同じで、大きさと印の位置を足す
  public static Element Accordion<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey?> expanded,
      Func<T, Element> header, Func<IReadOnlySignal<T>, Element> content, AccordionOptions? options = null,
      AccordionSize size = AccordionSize.Medium, ExpandIconPosition expandIconPosition = ExpandIconPosition.Start) where TKey : struct;
  public static Element Accordion<T, TKey>(/* 同じ */ Signal<TKey?> expanded, /* 同じ */) where TKey : class;
  public static Element Accordion<T, TKey>(/* 同じ */ Signal<IReadOnlySet<TKey>> expanded, /* 同じ */) where TKey : notnull;

  // GroupBox（Card の outline の形の枠、Q6）
  public static Element GroupBox(Element header, Element content);
  ```

  - options の `Motion` が null なら、テーマの動きを入れる（Expander は WinUI の値、Accordion は Q4 の値）。アプリが渡した動きはそのまま使う。区切りの `Splitter` と同じ扱いである
- **Expander の色（Q10 の対応表で置き換えた値。`ER` と `EX` は上の Expander の表と同じ）:**

  | 値 | 値の中身 | 元 |
  | --- | --- | --- |
  | 見出しの背景、文字、枠 | `colorNeutralCardBackground`、`colorNeutralForeground1`、`colorNeutralStroke2`。ホバーと押下でも変えない。使えない時は文字と印が `colorNeutralForegroundDisabled` | ER 5〜13・18〜20 行目 |
  | 印のボタンの背景 | 透明。見出しのホバーで `colorSubtleBackgroundHover`、押下で `colorSubtleBackgroundPressed`。枠は無い | ER 15〜17・21〜24 行目 |
  | 中身の背景と枠 | `colorNeutralBackground2` と `colorNeutralStroke2`。枠は見出しの側を除く 3 辺で、角丸は見出しの側を除く 2 つの角 | ER 25〜26・86〜88 行目、EX 114 行目 |
  | 開閉の印の字 | `ChevronDown12Regular`（`Up` では `ChevronUp12Regular`）を 12 で描く。WinUI の E70D と E70E の代わりである | ER 82〜85・284 行目 |
  | 見出しのフォーカスの輪 | 下線のタブと同じ（`strokeWidthThick` の `colorStrokeFocus2`）。WinUI は既定のフォーカスの輪を描く | EX 111 行目 |

  - ハイコントラスト（ER 53〜74 行目）: 見出しは `ButtonFace` の上に `ButtonText` の文字と太さ 2 の枠、ホバーと押下で文字と枠が `Highlight`、使えない時は文字と枠が `GrayText`。印のボタンは `ButtonFace` の背景に太さ 2 の `ButtonText` の枠で、見出しのホバーと押下で背景が透明、枠が `Highlight` になる。中身は `Window` の背景に `WindowText` の枠である
  - 見出しの角丸は、シグナルが開いた時に中身の側の 2 つを四角にし、閉じた時に戻す（EX 33〜35・62〜64 行目の `ExpandUp`・`ExpandDown` の状態は、開け閉めの動きの始まりで切り替わる）
  - 印のボタンの背景と枠は、見出しのノードの描く関数が印の箱の位置に描く（7a の下線のタブの印と同じく、見出しのノードの疑似状態を読む。印の箱のホバーではなく、見出しのホバーで変わる）
  - Expander は見出しと中身の最小の高さを 48 にする。WinUI の `MinWidth`（`FlyoutThemeMinWidth`）と左寄せ（EX 19・24 行目）は写さず、幅は親の配置に従う。ほかの部品と同じく、幅はアプリが決める
- **Accordion の値（Q3・Q4 の決定。`H` は上の Accordion の表と同じ）:**
  - 見出しは、背景が透明で、ホバーと押下でも変えない（H 31〜36 行目。疑似状態の規則が無い）。フォーカスの輪は下線のタブと同じで、角丸は `borderRadiusMedium`（H 30・35 行目）
  - 開閉の印は `ChevronRight20Regular` を 20 で描く（`useAccordionHeader.tsx` 13・42〜48 行目）。印が始まりの側なら、閉じて 0 度、開いて 90 度。終わりの側なら、閉じて 90 度、開いて -90 度に回す（同じ 32〜40 行目）。右から左の配置で閉じた印を 180 度にすること（同じ 39 行目）は、アイコンの左右の反転を持つ行 P03b で入れる。今の Core には書字の向きが無い
  - 印は、Expander の印と違って中身の動きとは別に、`durationNormal`（200 ms）と CSS の `ease-out`（0, 0, 0.58, 1）で回る（同じ 47 行目の `transition`）。動きを減らす設定では一度に回る
  - 中身の開け閉めは、高さだけを `durationNormal`・`curveEasyEaseMax`（0.8, 0, 0.2, 1）で動かす（Q4。`Collapse.ts` 30〜43 行目の既定）
  - 閉じない形（`Collapsible = false`）で開いた区画の見出しは、Primitives が使えない状態にするが、文字の色は変えない。Fluent v9 も、この見出しには `disabledFocusable` だけを付け、`rootDisabled` の色は付けない（`useAccordionHeader.tsx` 74 行目、H 115 行目）
- **GroupBox の値（Q6 の決定から組んだ値。`C` は `react-card/library/src/components/Card/useCardStyles.styles.ts`）:**

  | 値 | 値の中身 | 元 |
  | --- | --- | --- |
  | 枠 | `strokeWidthThin` の `colorNeutralStroke1`、角丸 `borderRadiusMedium`、背景 `colorTransparentBackground` | C 62・165・257〜262 行目（Card の outline と medium） |
  | 余白と、見出しと中身の間 | 12（Card の medium の `--fui-Card--size`）。枠の太さは余白から引く（Fluent の枠は `::after` で場所を取らない。`Fluent.Card` と同じ） | C 43〜44・164 行目 |
  | 見出しの文字 | body1Strong（`react-label` の medium と semibold の組） | `react-label/library/src/components/Label/useLabelStyles.styles.ts` 39〜52 行目 |
  | 文字の色 | `colorNeutralForeground1`。使えない時は文字が `colorNeutralForegroundDisabled`、枠が `colorNeutralStrokeDisabled`（Card の使えない時の色） | C 49・72〜75 行目 |

  - ハイコントラストは、トークンが持つ 8 色のままにする（Card の選べない形と同じ）
- **実装の 7b の作り（作者の判断。internal の口の名前と置き場で、オーナーの決定ではない）:**
  - テーマが見出しのノードに届く口として、Primitives に internal の欄を足した。`ExpanderOptions.Frame` と `AccordionOptions.Frame`（`DisclosureParts` を受けて、押せる見出しのノードの中に置く枠を返す。枠の中の `DisclosureParts.Header` にアプリの見出しが入る。`DisclosureParts` は、押せる見出し、開いているかのシグナル、閉じない形で開いているかのシグナル、倍率が変わるたびに呼ばれる `Moved` を持つ）と、`Primitive.GroupBox` の見出しの箱を返す internal の多重定義である。Primitives の公開の API は増やしていない。`Frame` が null の時の木は、前と同じである
  - Expander の印の回る角度は、`Moved` が渡す倍率に 180 度を掛けたもので、中身の高さと同じ動き（途中で向きが変わった時の P1 の形も含む）になる（Q5）
- **見た目の口:** Primitives の部品は見た目を持たない（§13.1）。アプリが見た目を渡す所は、`TabStrip` と Tabs の `tab`、`TabStripOptions.Leading`・`Trailing`・`ScrollButton`、Stepper の `step`、Expander と Accordion の `header`、GroupBox の `header`、各部品の `content` である。区切りの線は `SplitViewOptions.Splitter`、当たりの幅は `SplitViewOptions.HitThickness` で受ける（4 巡目の 5 で決定）
- **options の record の `ToString`:** 上の options の record と見え方の record struct は、§0.1「record の文字」の形の `ToString` を書く（行 TH3）
- **スレッド:** 部品の関数は、ほかの `Element` を作る関数と同じく UI スレッドで呼ぶ（§2.12）
- **3 巡目で決めたこと（2026-12-06、オーナーがすべて推奨のとおりに決定。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454382981)）:**
  1. **Expander の高さの動き（3 巡目の 1）:** Core に倍率の layout の性質（Flutter の `heightFactor`）を足す形（C）にする。性質は新しい行 L14 の `LayoutStyle.HeightFactor` で、行 B3 の実装の 5 つ目の前に入れる。費用は中身の高さを動かす形（B）と同じだった（下の「設計の PR で測ったこと」の 2）。C は layout の結果を読み戻さないので、開いている間に中身の高さが変わっても、同じフレームで正しい高さになる。B は前のフレームの高さを目標にし、開き終えた時に書いた `Height` を外す必要がある。WinUI の形（高さは一度に変え、中身の変形だけを動かす）は、下の区画が跳ぶので採らない
  2. **区切りの読み取り専用（3 巡目の 2）:** 役 Separator と `Range` とハンドラを保ち、accesskit_consumer の `is_read_only_supported` に `Role::Splitter` を足す 1 行の直し（上流の issue #866 が示す直し）を、行 AX2 で上流に出す。入った版を同梱するまで、Windows では区切りの RangeValue の IsReadOnly が true で、値は読めるが支援技術からは書けない（下の「設計の PR で測ったこと」の 4、§4.4.1「読み取り専用」）。キーで動かすことは a11y と関係なく働く。値を読めてキーで動かせる区切りは APG の Window Splitter の形で、Windows Community Toolkit の `Sizer` と Avalonia の `GridSplitter` は値を出さない
  3. **区切りのドラッグの layout（3 巡目の 3）:** ドラッグ中は各区画を毎回並べ直す形（9 巡目、zed の形）を保つ。2 つの区画に 5,000 ノードずつ置いた場面で、ドラッグの 1 フレームの `layout` は 3.2〜3.6 ms で、§11.3 の Layout の予算（120 Hz で 2.0 ms）を超えた（下の「設計の PR で測ったこと」の 3）。費用は幅が変わった行の layout にあり、窓の幅の変更と同じ種類なので、区切りでは直さない。多くの行を持つ木の幅の変更（窓の縁と区切りのドラッグ）を、行 M1b で Flutter・Avalonia・GPUI の同じ場面と比べてから、直す所を決める。実装の 6 つ目は、この場面の段ごとの時間と割り当て 0 を測り、2.0 ms は判定に使わない。測った `layout` は 3.2〜3.4 ms、描く段は 2.0〜2.1 ms、割り当ては 0 だった（記録は `docs/benchmarks/b3-splitview.md`）
- **4 巡目で決めたこと（2026-12-06、オーナーがすべて推奨のとおりに決定。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454617437)）:** 3 巡目の記録の「問い 1（API の形）」を分けた 6 つと、PR #1091 のレビューの O1・O5 から出た 2 つである
  1. Tabs は、帯の `TabStripOptions<T>? strip` と中身の `StackOptions? stack` を別々の引数で受ける（Flutter の `TabBar` と `TabBarView` の形）。中身の options の引数名 `stack` は、5 巡目でオーナーが決めた（中身を作る関数の引数 `content` と重ならず、型の名前から取る `strip` とそろう。[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454654616)）。1 つの record に並べる形は、帯の欄が 2 か所に重なるので採らない
  2. タブと段の見た目の関数に、状態を record struct（`TabLook<T>`・`StepLook<T>`）で渡す（zed の `Tab` の形、`crates/ui/src/components/tab.rs` 35〜36 行目）。段の番号と状態と閉じるボタンは、疑似状態で表せない。欄を値ではなくシグナルにすることは、実装の 2 つ目の問い 3 でオーナーが決めた（上の「見た目の関数に渡す状態」、[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7476319096)）
  3. 閉じるボタンは部品が作り、中身（アイコン）を `TabStripOptions.CloseButton` で受ける（上の「閉じること」）
  4. 帯（Tabs と Stepper）と組んだ Stack の中身は TabPanel にし、単独の Stack には役を付けない（上の a11y の表）
  5. 区切りの線は `SplitViewOptions.Splitter`、当たりの幅は `SplitViewOptions.HitThickness` で受ける。当たりの帯、キー、a11y は部品が持つ。`SplitterLook` の状態をシグナルにし、向きを線の向きにすることは、上の「SplitView」の「実装の 6 つ目で決めたこと」の 3 と 6 で決めた
  6. Accordion は 3 つの多重定義のまま、渡すシグナルの型で形を選ぶ
  7. 閉じた Expander と Accordion の中身は、上の「Expander」の「閉じた中身」のとおりである
  8. 端の場合:
     - **区画が 1 つの SplitView（8-1）:** 区切りを作らず、その区画が全体を占める（zed の `PaneGroup` は区画が 1 つの時に軸を持たない、`crates/workspace/src/pane_group.rs` 52・69〜77 行目）。たたんだ区画は一覧に残るので、その区切りは残る
     - **Expander を開いた時のスクロール（8-2）:** 外のスクロールする箱を動かさない。WinUI の `Expander.cpp`、Avalonia の `Expander.cs`、Flutter の `Expansible`・`ExpansionTile`・`ExpansionPanelList`、Fluent v9 の Accordion、zed の `Disclosure` も動かさない
     - **一覧から消えた項目の子（8-3）:** Stack が作った子（Stack が Scope を持つ子）は、一覧から消えた時に捨てる。外の Scope が持つ中身（行 DK1 のドックが持つ中身）は捨てず、木から外すだけにする（9 巡目と行 RP1）。zed の `Pane` も閉じたタブの項目を捨てる（`crates/workspace/src/pane.rs` 2135 行目の `_remove_item`）
     - **単位と DPI（8-4）:** `KeyboardStep` と `HitThickness` は論理画素で持ち、DPI が変わっても値を変えない。Avalonia の `GridSplitter.KeyboardIncrement`（`GridSplitter.cs` 46〜47 行目）と Windows Community Toolkit の `SizerBase.KeyboardIncrement`（`components/Sizers/src/SizerBase.Properties.cs` 74〜75 行目）も論理単位である
     - **決まった規則から出ること:** SplitView の区画が 0 個なら何も描かない。Stack の一覧が空なら何も見せず、大きさは 0 である（1 巡目の 3 と 2）。Stepper と Accordion の項目が 0 個なら何も描かず、シグナルは書き換えない（1 巡目の 3）。隠した子は `Hidden` で木に残るので、子の中のスクロールの位置は保たれる（9 巡目と上の 7）
- **名前のある行が決めること:** 倍率を min-content と max-content の計測にも掛けるか、倍率 0 と 1 の意味、幅の倍率を足すかは、行 L14 の Grill で決めた（Issue #1281 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7650265980 ）。計測にも掛け、0 は高さ 0、1 は何も変えず、幅の倍率は持たない。Viewbox の中身に倍率を持つノードがある時は、Viewbox が中身を測った大きさ（倍率を掛けた後の高さ）に合わせる。規則は §3.2「高さの倍率」にある。区切りの SetValue を UIA のどこが断ったかは、行 AX2 で上流の直しを入れた後に、UIA のクライアントのテストで値が届くことを確かめて閉じる
- **設計の PR で測ったこと（1 巡目の前提の 3 つと、区切りの読み取り専用。記録は `docs/benchmarks/b3-design.md`）:** NativeAOT の Release で、論理プロセッサ 2 に固定し、2 つの形を交互に 8 回ずつ（区切りは 6 回）流した。範囲は各回の中央値の最小〜最大である。場面は作業用で、`main` には入れていない

  1. **隠したタブの Scope（20 タブ × 2,000 ノード、19 を隠す。各タブに時計のシグナルを読む Effect が 20）:** 止める形と止めない形で、40,022 ノードの木の管理ヒープは同じ 94.5 MB だった。`Scope.Pause` はノードを保つので、メモリは変わらない。何もしないフレームは、どちらも 0.1 µs だった（変わったものが無いので、layout も描く段も走らない）。違いは、時計が進むフレームの入力の段だけである。止める形は Effect が 20 回走って 1.5〜1.7 µs、止めない形は 400 回走って 13.7〜20.2 µs だった（最大の 20.2 µs の回は、走り終えた時の CPU の負荷が 90 % で、ほかの `dotnet` のプロセスが走っていた。排他のロック（`.dev/gate-lock.md`）は、ロックを通る実行どうしを順にするだけで、ほかのセッションのビルドのような、ロックを通らないプロセスは止めない）。Effect 1 回あたり約 33 ns で、Effect の数に比例する。割り当ては、どちらも 1,000 フレームで 0 バイトだった。止める形（1 巡目の前提、9 巡目の決定）を保つ
  2. **Expander の高さの動き（30 の区画、3,122 ノード。15 番目の区画の中身（186 論理画素）を 30 フレームで開く）:** 中身の高さを動かす形（B）は `layout` が 5.3〜6.7 µs、Core に倍率の性質を足した試作（C）は 5.8〜17.2 µs（17.2 µs の回は、走り終えた時の CPU の負荷が 63 % で、ほかの回は 8〜34 % だった。その回を除くと 5.8〜6.2 µs）だった。layout の後のフレーム（`WindowFrames.RunFrame`。描く先は何もしない作業用の物で、段の内訳は取っていない。内訳は実装の 5 つ目が測る）は、どちらも 249〜463 µs で、形による違いは無い。割り当ては、どちらも 0 バイトだった。1 フレームで layout の算法が走るノードは、B が 9、C が 12 である。C は中身の高さを中身から求め直すので、開く区画の中で 3 つ多く走る。費用で B と C を選び分けることはできない
  3. **区切りのドラッグ（2 つの区画に 500 行ずつ。行は文字の葉 1 つと 8 × 8 の箱 8 つで、全体で 10,005 ノード）:** ドラッグの 1 フレームで、入力（2 つの重みを書く）が 1.1〜1.6 µs、`layout` が 3.2〜3.6 ms（最大 3.9〜4.8 ms）、layout の後のフレームが 2.0〜2.1 ms（段の内訳は実装の 6 つ目が測る）、合わせて 5.2〜5.8 ms だった。割り当ては 0 バイトだった。区画の幅が変わると、1,000 の行がすべて新しい幅で layout し直される。1 フレームで layout の算法が走るノードは 3,114 で（JIT で数えた。文字の葉を同じ大きさの箱にすると 2,986）、行 1 つにつき約 3 回である。1 回あたり約 1 µs で、行 V1a の幅が変わる時の文字の葉と同じ程度である。窓の幅を変えた時に同じ木が払う費用と同じ種類で、区切りに固有の費用ではない。60 Hz のフレーム（16.7 ms）には収まるが、§11.3 の Layout の予算（120 Hz で 2.0 ms）は超える（上の「3 巡目で決めたこと」の 3）
  4. **区切りの読み取り専用（UIA のクライアントのテスト、`XylemUI.Desktop.Tests`）:** `OnSetRangeValue` を持つ Separator は、UIA の ControlType が Separator で、RangeValue の IsReadOnly が true だった。`IUIAutomationRangeValuePattern::SetValue` は `0x80131509`（UIA_E_INVALIDOPERATION）を返し、ハンドラは呼ばれなかった。同じ木の Slider は IsReadOnly が false で、SetValue が `S_OK` を返し、ハンドラに値が届いた。§4.4.1 の「SetValue だけは届く」は誤りだったので、直した。Narrator では確かめていない

- **測ること（実装の PR。2 巡目の 11 で決定。`bench` の規則のとおり、NativeAOT の Release で交互に 3 回以上、各側の最良）:** 場面は `XylemUI.E2E` に `tabs`・`splitview`・`expander`・`viewbox` の 4 つを作り、`theme-follow` を広げる
  1. 作り済みのタブへの切り替え（`tabs`。20 タブ × 2,000 ノード）: Ctrl+Tab のフレームの段ごとの時間（入力と Scope の再開、見せ直した部分木の `layout`、描く段）と割り当て 0
  2. 初めて選ぶタブ（同じ場面）: 作る時間と、割り当ての数と大きさ（0 にはならないので値を書く）
  3. 帯の矢印と Stepper の矢印のフレームの割り当て 0。Stepper は 20 段 × 2,001 ノードで、矢印と Enter のフレームの段ごとの時間も測る（実装の 4 つ目の問い 6）
  4. あふれた帯（`tabs`。100 タブ）: End で最後のタブを選んで見える所へスクロールするフレームの時間と割り当て 0
  5. 区切りのキー（`splitview`）: 矢印と Enter（たたむ・戻す）のフレームの割り当て 0。「画素で保つ」区画を含む 3 つの区画で、窓の大きさを変えるフレームの割り当て 0 と段ごとの時間（記録は `docs/benchmarks/b3-splitview.md`）
  6. Accordion の切り替え（`expander`。1 つだけ開く形で 20 の区画）: 1 つが閉じて 1 つが開く、2 つの動きが重なるフレームの割り当て 0
  7. Viewbox（`viewbox`。中身は 1,000 ノード）: 窓の大きさを変えるフレームで、中身の `layout` が走らず変形だけが変わることと、割り当て 0
  8. 1,000 個の Fluent の部品を作る費用（`theme-follow` を広げる）: 閉じた `Fluent.Expander` と `Fluent.GroupBox` を 1,000 個ずつ作る時間と割り当てと、生きている Scope（記録は `docs/benchmarks/b3-theme-7b.md`）
  9. NativeAOT の実行ファイルの増分（B3 の部品を使う sample の前後。ILC の map で内訳。記録は `docs/benchmarks/b3-theme-7b.md`）
  10. タブの並べ替えのキー（`tabs`。20 タブ × 2,000 ノード。実装の 3 つ目の問い 9 で決定）: Ctrl+Shift+PageDown・PageUp のフレームの段ごとの時間と割り当て。アプリが作る一覧は分けて書き、部品の割り当ては 0
  11. タブを閉じる Delete（同じ場面。同じ問い）: 1 フレームの段ごとの時間と割り当ての値（閉じたタブの Scope を捨てるので 0 にはならない。アプリの一覧は除く）
  12. タブのドラッグ（同じ場面。同じ問い）: タブの上を動かすフレームの時間と割り当て 0
  - 部品の PR（下の 1〜6）は、自分の場面の段ごとの時間と割り当て 0 を NativeAOT の Release で測り、割り当て 0 はヘッドレスのテストでも確かめる。テーマの PR（7）は 8 と 9 を測る（2 巡目の 1 で決定）。7 を分けた後は 7b が測る
  - GroupBox と Stack は自分のフレームの経路を持たない。Stack の切り替えは 1 で測る（2 巡目の 11）
- **確かめ方:** 入力は §12.4 のキーとポインタの注入で入れる
  - `XylemUI.Primitives.Tests`: キーの表の各行（修飾キーごと、端で回ること、使えないタブを飛ばすこと、入れ子の Tabs で内側が勝つこと）、選び直しの 3 つの場合（消えた選択、最初から無いキー、空の一覧）、フォーカスを戻すこと、隠したタブの Scope が止まること、閉じる要求の 4 つの手段、主の区画の選び方と Enter・Home・End・Esc・ダブルクリック、最小で止まるドラッグ、a11y の表の役と状態と関係、区画の名前が無い時の Debug の失敗
  - `XylemUI.Desktop.Tests`: 区切りの RangeValue と Stepper の段の FullDescription を、UIA のクライアントで読む
  - `XylemUI.Core.Tests`: Viewbox の 5 つの `ImageFit` の変形と切り抜き、窓の大きさの変更で中身の layout が走らないこと
  - `XylemUI.Theme.Fluent.Tests`: 表の値、`Compact` で変わらないこと、ハイコントラストの上書き
  - golden: 各部品の状態を、明・暗・ハイコントラストで（WARP）
  - 費用（`XylemUI.E2E`）: 上の「測ること」
  - 設計の PR で、この節の公開の型とメソッドを作業用のプロジェクトにスタブで写してコンパイルした（`design-docs` の規則）
- **実装の PR の分け方（2 巡目の 1 で決定）:** どの PR も、入れる部品のキーと a11y を同じ PR に持ち、半分だけの機能を出さない（`scope` の規則）
  1. Core: Viewbox（`ImageFit`、はみ出す時に切り抜く既定）
  2. Primitives: Stack、`TabStrip`、Tabs（選ぶこと、キー、a11y、フォーカスを戻すこと、Scope を止めること、あふれた時のスクロールとスクロールのボタン）
  3. Primitives: タブを閉じることと並べ替え（閉じるボタン、Delete・Ctrl+F4・中ボタン、閉じた後の選び直し、キーと行 DD1 のドラッグでの並べ替え）
  4. Primitives: Stepper（段の状態、「順に進む」、キー）。2 の後
  5. Primitives: Expander、Accordion、GroupBox。行 L14（`LayoutStyle.HeightFactor`）の後（3 巡目の 1 で決定）
  6. Primitives: SplitView
  7. Theme.Fluent: 全部の部品の見た目と golden、Narrator での実機の確認。2026-12-13 にオーナーが 2 つの PR に分けた（[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668457130)）
     - 7a: Tabs の帯の 2 つの形（下線の形と文書のタブ）、Stepper、区切りの見た目と golden
     - 7b: Expander、Accordion、GroupBox の見た目と golden、測ること 8・9、Narrator での実機の確認。行を閉じる。7b（PR #1398）はマージされ、行は閉じた。Narrator での実機の確認は、オーナーの指示（[PR #1424 のコメント 7865865367](https://github.com/YUKIKEDA/XylemUI/pull/1424#issuecomment-7865865367)）で、NVDA のテスト `tests/XylemUI.ScreenReader.Tests` の `Containers_WalkedWithTheKeys_ReadsTheRolesStatesAndPositions` が #1398 のチェックリストを確かめる形に替わった（Issue #1444）。UIA で見つかった 3 つの不具合は PR #1401 で直した
  - 1・2・5・6 は互いにファイルが重ならないので、別々の worktree で並べて進める。3 と 4 は 2 の後、5 は行 L14 の後である
  - 行 LC4 は済んでいるので、文言を持つ PR は待たない（2 巡目の前提の事実）

**一覧とデータの組（行 B4。Grill は 3・6・9・10 巡目（Issue #863・#910・#916・#917）と、行 B4 の Grill の 1 巡目と 2 巡目（Issue #1095））:** §13.1「出す部品の範囲」の組 B4 の部品である。1 巡目の 20 の問いと 2 巡目の 16 の問いは、2026-12-06 にオーナーがすべて推奨のとおりに決めた（オーナーの答えは、1 巡目が「すべて推奨案で進めてください」、2 巡目が「推奨案で進めてください」。1 巡目は [Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7454538736)、2 巡目は [Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7454781311)）。下では、その項に「1 巡目の N で決定」「2 巡目の N で決定」と書く。Grill の 3・6・9・10 巡目で決まったことは、ロードマップの行 B4 と `docs/design-decisions.md`「一覧と表（行 B4）」にあり、ここでは「10 巡目」のように書く。

2 つの巡が形を決めずに残した公開の型と既定は、3 巡目の 22 の問いにした（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457302272)）。22 の問いは、2026-12-06 にオーナーがすべて推奨のとおりに決めた（オーナーの答えは「推奨案で進めてください」。[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）。下では、その項に「3 巡目の N で決定」と書く。3 巡目でも問わなかった名前・引数の並び・既定は、「提案（オーナーの確認待ち）」と書く。オーナーの決定ではなく、マージの前に問う（`design-docs` の規則）。

比べた版と読み方は、Grill と同じである。Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3 は手元の `.repos/` の tag で、WinUI は microsoft-ui-xaml のコミット `63a885f3d6`、Avalonia TreeDataGrid は `914572f`、Windows Community Toolkit の DataGrid は `winui-7.1.2`、SettingsCard は CommunityToolkit/Windows の `73f08346` で読んだ。Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/Avalonia.Controls/` から、zed は `crates/` から書く。WAI-ARIA APG の Listbox・Treeview・Treegrid の頁は、Grill の下調べが 2026-12-06 に読んだもので、設計の PR では読み直していない。

- **部品:** ListBox（仮想化対応）、格子の一覧（GridView）、ツリー、表（列と見出し、読むだけ）、列のあるツリー、並べ替えのできる一覧、めくる一覧（FlipView）、チェックや切り替えの付いた行、列で階層を見せる一覧（Miller columns）、PropertyGrid、設定の行。設定の行だけはテーマに置き（10 巡目）、ほかは Primitives とテーマの両方に置く。選択は全部の部品が 1 つの `SelectionModel<TKey>` を使う（10 巡目。GridView も同じ、1 巡目の 1）
- **前に要る行:** テーマの土台（行 TH1〜TH3）、a11y の役と状態（行 AX1）、キーマップ（行 KM1a〜KM3）、部品の文言（行 LC4）、ドラッグ＆ドロップ（行 DD1。囲んで選ぶ時の端のスクロールと並べ替えのドラッグ）、行 B1 のボタン、行 B3 の Expander（開く設定の行）は済んでいるか、この行より前に入る。表の実装（下の分け方の 7）は行 AX4 の後（1 巡目の 20）、GridView（同じく 12）は行 P02e2 の後（9 巡目、2 巡目の 1）である。右から左の左右の入れ替えは行 P03b で実装する
- **Core に足すもの（2 巡目の 1 で決定。実装の 1〜3 つ目）:**
  1. 一覧の口: `VirtualListState` の 2 つの口（インデックスの行をその場で作ってフォーカスする、行の位置を引く。10 巡目）、行を上に残す口（2 巡目の 9・10）、平らにしたツリーの a11y の入れ子（2 巡目の 11、§3.4.2「平らに並べたツリー」）
  2. 2 次元: `VirtualFor` の箱が交差軸もスクロールすること（1 巡目の 15。交差軸は仮想化しない）、列の仮想化（2 巡目の 7）、ホイールを軸ごとに渡すこと（2 巡目の 8、§3.4.1「ホイールを配る相手」）
  3. スナップ: スクロールが止まる時にページの境目へ揃えること（1 巡目の 18）。形（境目、ホイール、離した時、ほかの動き、見える大きさが変わった時）は実装の 3 つ目の問い 52〜58 で決め（2026-12-19、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7857471337)）、§3.4.1「スナップ」に書いた。その記録に無かった細部は PR #1420 の (a)〜(e) でオーナーが決めた（[PR #1420 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1420#issuecomment-7861889727)）
  - 口の形（型と名前）は、3 巡目の 10〜13・19・20 で決定（下のコードの塊。[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）
  - 実装の 1 つ目が問うた 3 つ（問い 14〜16）は、2026-12-06 にオーナーがすべて推奨のとおりに決めた（オーナーの答えは「推奨案で進めてください」。[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457613081)）
    - **`FocusIndex` の戻り値（問い 14）:** `bool` である。行を作り、行の根がフォーカスを取れれば根に、取れなければ行の中の Tab の順で最初のフォーカスできるノードに、それも無ければ（行の部品がみな Tab の止まりでない時）木の順で最初のフォーカスできるノードにフォーカスし（`FocusAnyIn`。`LoopBlock`・`VirtualBlock`・`UiTree.Overflow` が、根、`FocusFirstIn`、`FocusAnyIn` の順に試す）、できたら true を返す（根に置く形は実装の 4 つ目で足した。上の「4a で書いた形」、問い 23 で決定）。フォーカスできるノードの無い行は、スクロールだけして false を返す。そのために作った行はすぐに離し、次のフレームが範囲の中の行として作る（範囲の外で layout されていない行を、a11y の段に読ませない。PR #1123 のレビューの O4）。範囲の外の番号は、`ScrollToIndex` と同じく `ArgumentOutOfRangeException` である。XylemUI の `Element.Focus()` も Avalonia の `InputElement.Focus()` も `bool` を返し、ListBox は false を見て使えない行を飛ばせる
    - **a11y の入れ子の口（問い 15）:** `VirtualOptions.AccessibleParent`（項目の a11y の親の番号。無ければ -1）と `VirtualOptions.AccessibleItem`（行を作っていない祖先の節に書く役・名前・`Level`・位置・数・開閉）である。位置と数と深さは部品が数え、Core は節を入れ子にする。位置と数は、行 B13 で足した `VirtualOptions.AccessiblePlace`・`AccessibleCount` で部品が int で返し、Core が項目の節と入れ物の節に書く（オーナーの決定、[Issue #1229 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1229#issuecomment-7642646513)。§4.4.1「位置と数の口」）。子の数を知るのは部品で、WinUI の TreeView の peer も部品の木から数える（`controls/dev/TreeView/TreeViewItemAutomationPeer.cpp` 110〜161 行目）。§4.4.1「平らに並べたツリー」に節の作り方を書いた
    - **上に残す行のノード（問い 16）:** 元の行のノードそのものである。作る範囲の外なら作って layout し、描画とヒットの段で上へ平行移動して、ほかの行の後に描く。押すとフォーカスがその行に入り、行は元の位置へスクロールする。a11y の節も 1 つで、二重にならない。WinUI は見出しの要素そのものを留め（`dxaml/xcp/dxaml/lib/ModernCollectionBasePanel_StickyHeaders.cpp` 28〜37 行目）、Flutter の `PinnedHeaderSliver` も見出しのウィジェットそのものを留める。写しを作る形（zed の `sticky_items`）は、同じキーの行が 2 つでき、フォーカスとホバーの状態が分かれる
    - **位置の口の引数（問い 18。2026-12-07 にオーナーが推奨のとおりに決定、[PR #1123 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1123#issuecomment-7468163988)）:** `PositionOf` は番号 0 から項目の数までを受け、項目の数は最後の行の終わりの位置を返す。PageDown や「最後まで送る」処理が終わりの位置を使う（Flutter 3.47.8 の `computeMaxScrollOffset` も `childCount * itemExtent`）。その外は呼び出し側の誤りなので `ArgumentOutOfRangeException` を投げる（WinUI の `ItemsView::StartBringItemIntoView` も範囲の外で投げる。`controls/dev/ItemsView/ItemsView.cpp` 2239〜2241 行目）。`IndexAt` は空の一覧で -1 を返し（WinUI の `TryGetItemIndex` と Avalonia の `FirstRealizedIndex` と同じ慣例）、NaN と無限大で `ArgumentOutOfRangeException` を投げる。有限の位置は 0 から最後の行までに丸める
    - **上に残す行の並べ方（実装の 1 つ目で書いた形）:** 上に残す行は、ビューポートの始めの行から `StickyParent` で親をたどった鎖で、根から順に前の行の後ろに重ねる。始めの行の次の行がその行の子孫なら、始めの行も鎖に入る（開いた親へスクロールした時）。鎖の行の子孫でない次の行が、その行の終わりより前に始まると、その行を上へ押し出し、鎖はそこで終わる。描く順は深い行からで、押し出された行は上の行の下へ潜る。描画とヒットの段は行を平行移動して描き、窓の中の矩形（`WindowFrames.WindowBox`）と a11y の節の矩形も同じだけ動かす。`ScrollToIndex` と `FocusIndex` は、行の上に残る祖先の長さの分だけ、ビューポートの始めを空けて置く。上に残る行の下に隠れた行にフォーカスが移ると、その行を残る行の下へ出す

```csharp
// XylemUI.Core に足す。足すことは 1 巡目の 15・18、2 巡目の 7〜11、10 巡目で決定。下の口の形は 3 巡目で決定。
// ScrollAxis の名前と値は実装の 2 つ目の問い 6 で決定（PR #1393）。FocusIndex の戻り値と a11y の入れ子の 2 つの口は、実装の 1 つ目の問い 14・15 で決定
public sealed record VirtualOptions
{
    // 今の 3 つ（CacheExtent、FixedExtent、EstimatedExtent）に足す
    public ScrollAxis? Axis { get; init; }            // 両方の軸がスクロールする箱で仮想化する軸。null は今のまま（3 巡目の 10 で決定）
    public Func<int, int>? StickyParent { get; init; } // 番号の行を上に残す親の番号。無ければ -1（3 巡目の 12 で決定）
    public Func<int, int>? AccessibleParent { get; init; }            // a11y の木で番号の節が入る親の番号。無ければ -1（問い 15 で決定）
    public Func<int, AccessibilityInfo>? AccessibleItem { get; init; } // 行を作っていない祖先の節の値（問い 15 で決定）
    public Func<int, int>? AccessiblePlace { get; init; }             // 項目の a11y の親の中での位置。1 から。0 は無し（行 B13 で決定）
    public Func<int, int>? AccessibleCount { get; init; }             // 項目の a11y の子の数。-1 はリストの節。0 は無し（行 B13 で決定）
}

public enum ScrollAxis : byte { Vertical, Horizontal }

public sealed class VirtualListState
{
    // 今の Scroll、VisibleRange、ScrollToIndex に足す（10 巡目で決定。名前と形は 3 巡目の 19 で決定）
    public bool FocusIndex(int index, ScrollAlign align = ScrollAlign.Nearest);   // その場で作って並べ、行の最初のフォーカスできるノードへ。取れたか（問い 14 で決定）
    public float PositionOf(int index);   // 作っていない行は見積もり。番号は 0 から項目の数まで（数は最後の行の終わり）、外は ArgumentOutOfRangeException（問い 18）
    public int IndexAt(float position);   // 空の一覧は -1、有限でない位置は ArgumentOutOfRangeException（問い 18）
}

public static Element ScrollSnap(this Element box, float? interval = null);   // null は見える大きさ（3 巡目の 13 で決定）

// 列の仮想化（PR #1393）。型と作り方、Range、PositionOf、TotalWidth、VirtualCells は問い 1〜5 で決定。ScrollAxis の名前と値は問い 6 で決定。
// Count、SetWidths、SetWidth、WidthOf、MeasuredWidth の名前と NaN の扱いは、マージの後にオーナーが決定（Issue #1095 のコメント 7859062223）
public sealed class VirtualColumns
{
    public VirtualColumns(VirtualListState list);          // 縦の一覧の状態。今の Scope の Effect で範囲を引く
    public int Count { get; }
    public IReadOnlySignal<IndexRange> Range { get; }       // 見える列と前後の CacheExtent の列
    public float TotalWidth { get; }
    public void SetWidths(ReadOnlySpan<float> widths);      // 画素の幅（問い 3）
    public void SetWidth(int index, float width);           // 1 つの列。ドラッグの 1 フレームに 1 回
    public float WidthOf(int index);
    public float PositionOf(int index);                     // 0 から列の数まで（数は最後の列の終わり）
    public float MeasuredWidth(int index);                  // 作ったセルの内容の最大幅。作ったセルが無ければ NaN（問い 3）
}

public static Element VirtualCells<TColumn, TColumnKey>(this Element row, VirtualColumns columns,
    IReadOnlySignal<IReadOnlyList<TColumn>> items, Func<TColumn, TColumnKey> key, Func<IReadOnlySignal<TColumn>, Element> render)
    where TColumnKey : notnull;                             // 列のキーでセルを見分ける（問い 2）
```

- 列の仮想化の Core の形は、表が持つ列の範囲を各行のセルの入れ物が読む TreeDataGrid の形である（3 巡目の 11 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）。型は実装の 2 つ目（PR #1393）が問い、2026-12-19 にオーナーが 6 つの問いすべてを推奨の (A) に決めた（[PR #1393 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1393#issuecomment-7845408190)。下のコードの塊と、`docs/design-decisions.md`「一覧とデータの組の細部（行 B4）」）
  - **列の範囲（問い 1）:** Core の公開の型 `VirtualColumns` が持つ。表が作り、`VirtualFor` の箱の `ScrollState` の横の位置と見える幅を読む Effect を 1 つ持つ。列の幅は Fenwick 木に持ち、範囲は表で 1 回だけ引く。範囲が変わらない横のスクロールでは何も書かず、行の Effect も layout も走らない
  - **セルの入れ物（問い 2）:** `row.VirtualCells(columns, items, key, render)` である。行の中は `For` と同じく列のキーでセルを見分け、項目の並びのうち範囲の中の列だけを渡す。範囲が動くと、入ってきた列のセルだけを作り、出た列のセルを捨て、残る列のセルはそのまま残す。行の layout（`LayoutAlgorithm.Cells`）は、k 番目のセルを範囲の始めから k 番目の列の始めに、列の幅で置き、セルの高さは行の内容の高さにする。行の幅は全部の列の幅の和に行の padding を足した値、高さは最も高いセルである。layout の置き方と、行の幅と高さの決め方は、#1393 のマージの後にオーナーが決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7859062223)。Flutter の表と TreeDataGrid に揃える）
  - **幅と「中身に合わせる」（問い 3）:** Core は画素の幅だけを受ける。layout はセルを置いた後、各セルを内容の大きさで測り、layout の後の batch で、列ごとの最大を書く。値が変わった時だけ読み手が走る。#1393 のマージの後にオーナーが決定したこと（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7859062223)）: 口の名前は `SetWidths`・`SetWidth`・`WidthOf`・`Count`・`MeasuredWidth` にする。測る幅にセルの margin を含める（Avalonia と WinUI の DesiredSize に揃える）。作ったセルが無い列は NaN にする（TreeDataGrid の測る前の列の幅に揃える）。隠れたセルは幅 0 を測ったことにし、全部のセルが隠れた列は 0 になる（Avalonia の見えない要素の DesiredSize と、Flutter の Offstage に揃える）
  - **前後に作る長さ（問い 4）:** 箱の `VirtualOptions.CacheExtent` を使う
  - **見出しの行（問い 5）:** 箱の外の見出しの行も、同じ `VirtualColumns` で `VirtualCells` を使い、本体と同じ範囲の列だけを作る
  - 範囲は、箱の内容の箱の始め（行が始まる位置。箱の左の padding を引いた位置）からの横の位置で引く。表で 1 回だけ引く形のまま、TreeDataGrid が各 presenter の箱で切った viewport から引くのと同じく、padding の分のずれを持たない。#1393 のマージの後にオーナーが決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7859062223)）
  - 行 V2D は、この行の実装の 2 つ目が入れる交差軸のスクロールと列の仮想化の上に、編集できる表（行 DG1）と予定表（行 SC1）に要る残り（作る範囲の外のセルへのフォーカス、列の固定の区画）を足す行にする。2 つの形の比べは、この行の実装の 7 つ目（10 万行 × 100 列）が測る（3 巡目の 22 で決定）

```csharp
// XylemUI.Primitives に足す。モードの 4 つ（10 巡目）、補集合を持つ自分の型と読む口（1 巡目の 2）、
// OnInvoke（1 巡目の 7）、OnMove の要求（1 巡目の 11）、SelectionRequired（1 巡目の 5）、注に「3 巡目の N」と書いた形は決定。
// それ以外の名前・引数の並びは作り手の選択（3 巡目で決めた形に従う）。既定は提案（オーナーの確認待ち）
public enum SelectionMode : byte { Single, Multiple, Extended, None }

public sealed class SelectionModel<TKey> where TKey : notnull
{
    public SelectionModel(SelectionMode mode = SelectionMode.Single);   // モードをモデルに持つ（3 巡目の 2 で決定）
    public SelectionMode Mode { get; }
    public bool IsSelected(TKey key);    // 版のシグナルを読む（3 巡目の 1 で決定）
    public int Count { get; }            // 補集合の形では、付いた部品の項目の数から除いたキーの数を引く
    public IEnumerable<TKey> SelectedKeys<T>(IReadOnlyList<T> items, Func<T, TKey> key);   // 今の項目の並びを渡して列挙（1 巡目の 2）
    public bool TryGetAnchor(out TKey anchor);   // 範囲の起点（10 巡目）。起点が無ければ false（3 巡目の 21 で決定）
    public void Select(TKey key);
    public void Deselect(TKey key);
    public void Toggle(TKey key);
    public void SelectRange<T>(IReadOnlyList<T> items, Func<T, TKey> key, int start, int end);   // 番号で渡し、キーで持つ（3 巡目の 3 で決定。名前は Avalonia に合わせ、Toggle と起点を足す）
    public void DeselectRange<T>(IReadOnlyList<T> items, Func<T, TKey> key, int start, int end);
    public void SelectAll();   // 補集合の形。除くキーが空なら O(1)（1 巡目の 2）
    public void Clear();
}

public static Element ListBox<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, SelectionModel<TKey> selection,
    Func<ListRowLook<T>, Element> row, ListBoxOptions<T, TKey>? options = null) where TKey : notnull;
public static Element ListBox<T, TKey, TGroupKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, SelectionModel<TKey> selection,
    Func<ListRowLook<T>, Element> row, Func<T, TGroupKey> group, Func<TGroupKey, Element> groupHeader,
    ListBoxOptions<T, TKey>? options = null) where TKey : notnull where TGroupKey : notnull;   // グループの見出し（2 巡目の 9。型の引数は 3 巡目の 17 で決定）
public static Element ListBox<T, TKey>(ListSignal<T, TKey> items, SelectionModel<TKey> selection, Func<ListRowLook<T>, Element> row,
    ListBoxOptions<T, TKey>? options = null) where TKey : notnull;   // 並びの一部の差し替え（行 P02e3 の問い 1・11、§3.4）
public static Element ListBox<T, TKey, TGroupKey>(ListSignal<T, TKey> items, SelectionModel<TKey> selection,
    Func<ListRowLook<T>, Element> row, Func<T, TGroupKey> group, Func<TGroupKey, Element> groupHeader,
    ListBoxOptions<T, TKey>? options = null) where TKey : notnull where TGroupKey : notnull;

// 行の見え方: 選ばれた塗りは疑似状態 Selected（§2.13。行 PP1 で入る）、中身を変える値はシグナルの欄（3 巡目の 4 で決定）
// IsMoving: ドラッグで動く行と、その行から作るプレビューで真（実装の 13a の問い 8 で決定。下の「テーマ」）
public readonly record struct ListRowLook<T>(IReadOnlySignal<T> Item, IReadOnlySignal<bool> IsSelected, IReadOnlySignal<bool> IsMoving);

public sealed record ListBoxOptions<T, TKey> where TKey : notnull
{
    public SemanticsOrientation Orientation { get; init; } = SemanticsOrientation.Vertical;
    public bool SelectionRequired { get; init; }                 // Single で外せない（1 巡目の 5）
    public Func<T, bool>? IsEnabled { get; init; }               // 使えない項目はキーで飛ばす（Select の規則）
    public Func<T, string>? TextOf { get; init; }                // 打って探す。null なら探さない（3 巡目の 15 で決定）
    public Action<TKey>? OnInvoke { get; init; }                 // 1 巡目の 7
    public Action<IReadOnlyList<TKey>, MoveTarget<TKey>>? OnMove { get; init; }   // null でなければ並べ替えられる（3 巡目の 16 で決定）。行き先は MoveTarget（3 巡目の 21 で決定）
    public Func<IReadOnlyList<TKey>, Element>? MovePreview { get; init; }        // 並べ替えのドラッグの像。null は行の見た目をもう 1 つ作る（実装の 5 つ目の問い 30 で決定）
    public MoveTransition? MoveTransition { get; init; }         // ドラッグ中に行がずれる動き。null は動かさずに移す（実装の 13a の問い 12 で決定。下の「並べ替え」）
    public bool RubberBand { get; init; } = true;                // 囲んで選ぶ（1 巡目の 10。Multiple と Extended で働く）
    public Func<Element>? RubberBandLook { get; init; }          // 囲みの四角の見た目。null は描かない（実装の 4b の問い 24 で決定）
    public bool StickyGroupHeaders { get; init; } = true;        // 2 巡目の 9
    public VirtualOptions? Virtual { get; init; }
}

public readonly record struct MoveTarget<TKey>(TKey Before, bool AtEnd);   // 3 巡目の 21 で決定。AtEnd が真の時の Before は default
public readonly record struct MoveTransition(TimeSpan Duration, Curve Curve);   // 長さは 0 より大きい

public static Element Tree<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
    Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren, Signal<IReadOnlySet<TKey>> expanded,
    SelectionModel<TKey> selection, Func<T, string> textOf, Func<TreeRowLook<T>, Element> row,
    TreeOptions<T, TKey>? options = null) where TKey : notnull;   // 開いた節の型は 3 巡目の 5、textOf を必須にするのは 3 巡目の 15 で決定

public readonly record struct TreeRowLook<T>(IReadOnlySignal<T> Item, int Level, IReadOnlySignal<bool> IsSelected,
    IReadOnlySignal<bool> IsExpanded, IReadOnlySignal<CheckState>? Check)
{
    public IReadOnlySignal<bool>? IsPathEnd { get; init; }   // 列で階層を見せる一覧の、道筋の最後の節の行か。ほかの部品は null（実装の 13d。提案（オーナーの確認待ち））
}

public sealed record TreeOptions<T, TKey> where TKey : notnull
{
    public Signal<IReadOnlySet<TKey>>? Checked { get; init; }   // 三つの状態のチェック（1 巡目の 13）。型は 3 巡目の 6 で決定（読み込んでいない子は親の状態を受け継ぐ）
    public bool LinkChecks { get; init; } = true;               // 親と子をつなぐ（1 巡目の 13）
    public bool StickyAncestors { get; init; }                  // 既定は切る（2 巡目の 10）
    public Func<T, bool>? IsEnabled { get; init; }
    public Action<TKey>? OnInvoke { get; init; }
    public VirtualOptions? Virtual { get; init; }
}

public enum CheckState : byte { Unchecked, Checked, Mixed }

public static Element TreeDisclosure(this Element element);   // 行の見た目の中の開閉の印（実装の 6 つ目の問い 37 で決定）
public static Element TreeCheck(this Element element);        // 行の見た目の中のチェックボックス（実装の 6 つ目の問い 39 で決定）

public sealed record TableColumn<T, TColumnKey>(TColumnKey Key, Func<Element> Header, Func<IReadOnlySignal<T>, Element> Cell,
    Signal<ColumnWidth> Width)   // 列のキーの型は 3 巡目の 7、幅の状態の置き場所は 3 巡目の 9 で決定
{
    public float MinWidth { get; init; }
    public float MaxWidth { get; init; } = float.PositiveInfinity;
    public bool IsResizable { get; init; } = true;
}

public readonly record struct ColumnWidth   // 固定・比率・中身に合わせるの 3 つ（9 巡目）。値の形と、最小と最大を列の欄にするのは 3 巡目の 8 で決定
{
    public static ColumnWidth Fixed(float pixels);
    public static ColumnWidth Ratio(float weight);
    public static ColumnWidth Fit { get; }
}

public enum ColumnResizeMode : byte { Grow, Redistribute }   // 1 巡目の 16。既定は Grow（表が横にスクロールする）。名前は提案

public static Element Table<T, TKey, TColumnKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key,
    IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns, SelectionModel<TKey> selection,
    TableOptions<T, TKey, TColumnKey>? options = null) where TKey : notnull where TColumnKey : notnull;
public static Element TreeTable<T, TKey, TColumnKey>(IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
    Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren, Signal<IReadOnlySet<TKey>> expanded,
    IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns, SelectionModel<TKey> selection, Func<T, string> textOf,
    TableOptions<T, TKey, TColumnKey>? options = null) where TKey : notnull where TColumnKey : notnull;   // 列のあるツリー（1 巡目の 14）

public sealed record TableOptions<T, TKey, TColumnKey> where TKey : notnull where TColumnKey : notnull
{
    public ColumnResizeMode ResizeMode { get; init; }
    public ColumnChoice<TColumnKey> ExpanderColumn { get; init; }   // 列のあるツリーの開閉の印と字下げを置く列。選んでいない時と、どの列も持たないキーの時は最初の列（1 巡目の 14、実装の 8 つ目の問い 2 で決定）
    public Func<TreeRowLook<T>, Element>? Expander { get; init; }   // 列のあるツリーの行ごとに、ExpanderColumn のセルの中身の前に置く部分（字下げと、TreeDisclosure で印を付けた開閉の印）。null なら何も置かない（実装の 8 つ目の問い 3 で決定）
    public double KeyboardStep { get; init; } = 10;     // 「列の幅を変える」のモードの矢印 1 回（2 巡目の 6）
    public Func<T, string>? TextOf { get; init; }
    public Action<TKey>? OnInvoke { get; init; }
    public VirtualOptions? Virtual { get; init; }
}

public readonly record struct ColumnChoice<TColumnKey> where TColumnKey : notnull   // 実装の 8 つ目の問い 2 で決定。値の型のキーで「選んでいない」を持つ（MoveTarget と同じ理由）
{
    public ColumnChoice(TColumnKey key);   // IsChosen が真になる。既定の値は選んでいない
    public TColumnKey Key { get; }
    public bool IsChosen { get; }
}

public static Element FlipView<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> current,
    Func<IReadOnlySignal<T>, Element> page, FlipViewOptions<T>? options = null) where TKey : notnull;   // 今のページの型は 3 巡目の 14 で決定
public static Element FlipView<T, TKey>(ListSignal<T, TKey> items, Signal<TKey> current,
    Func<IReadOnlySignal<T>, Element> page, FlipViewOptions<T>? options = null) where TKey : notnull;   // P02e3 の問い 12

public sealed record FlipViewOptions<T>   // T は TextOf のため（3 巡目の 15 の (c)）
{
    public SemanticsOrientation Orientation { get; init; } = SemanticsOrientation.Horizontal;
    public Func<FlipButtonLook, Element>? Button { get; init; }   // 前と次のボタンの中身。ボタンは部品が作る（B3 の閉じるボタンと同じ形）。null ならボタンを作らない
    public Func<T, string>? TextOf { get; init; }   // 打って探す文字。null なら探さない（ListBox と同じ）
}

public readonly record struct FlipButtonLook(ScrollDirection Direction, IReadOnlySignal<bool> IsEnabled);   // TabStrip の ScrollButtonLook と同じ形

public static Element ColumnView<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
    Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren, Signal<IReadOnlyList<TKey>> path,
    Func<T, string> textOf, Func<TreeRowLook<T>, Element> row, ColumnViewOptions<T>? options = null) where TKey : notnull;   // Miller columns（1 巡目の 19）

public sealed record ColumnViewOptions<T>   // T は Preview のため（実装の 9 つ目の問い 45）
{
    public float? ColumnWidth { get; init; }   // 提案（オーナーの確認待ち、実装の 13d）。null はテーマの値で、テーマが無ければ部品の 220。Fluent は 200（Files アプリに合わせる決定）。アプリが渡した値はテーマより優先する
    public Func<IReadOnlySignal<T>, Element>? Preview { get; init; }   // 子の無い節が道筋の最後の時、右に出す列。null は出さない（実装の 9 つ目の問い 45 で決定）
    public ScrollBarOptions? ScrollBars { get; init; }   // 横にスクロールする箱の棒と、各列の ListBox の縦の棒。null は既定（行 B10 の「棒を付ける部品」、実装の 8 つ目の PR）
}

public static class ColumnViewActions   // 文脈 `ListBox columnview` の左右（実装の 9 つ目の問い 44・49 で決定）
{
    public sealed class Parent : ColumnViewAction;   // `columnview::Parent`。Left
    public sealed class Child : ColumnViewAction;    // `columnview::Child`。Right
}

public sealed record PropertyItem(string Name, string Category, Func<Element> Editor)   // 10 巡目。リフレクションを使わない
{
    public string? Description { get; init; }
    public Action? Reset { get; init; }                     // 「既定に戻す」（2 巡目の 13）
    public IReadOnlySignal<bool>? IsDefault { get; init; }  // 真の間はボタンを出さない（3 巡目の 18 で決定）
}

public static Element PropertyGrid<TKey>(IReadOnlySignal<IReadOnlyList<PropertyItem>> items, Func<PropertyItem, TKey> key,
    PropertyGridOptions? options = null) where TKey : notnull;

public static Element PropertyGrid<TKey>(ListSignal<PropertyItem, TKey> items, PropertyGridOptions? options = null)
    where TKey : notnull;   // 問い 12。実装の 11 番目

public sealed record PropertyGridOptions
{
    public bool Search { get; init; } = true;   // 検索の欄（2 巡目の 13）
    // 以下の 6 つは見た目の口（実装の 13f。作り手の選択。ListBox の行の見た目の口と同じ形）。null は今の形
    public Func<PropertyRowLook, Element>? Row { get; init; }                       // 項目の行の形。部品が作った部分を受けて並べる
    public Func<Element, Element>? ResetButton { get; init; }                       // 「既定に戻す」ボタンの見た目。部品が作り、名前と Tooltip と押した時の動きを付けたボタン（中身は空の箱）を受け、大きさ・中身・状態の見た目・フォーカスの輪を付けて返す
    public Func<string, Element>? CategoryHeader { get; init; }                     // 分類の見出しの中身（ListBox の groupHeader と同じ形）
    public Func<Signal<string>, SearchFieldOptions, Element>? SearchField { get; init; }   // 検索の欄。部品が名前を付ける options を渡す
    public Func<Element, Element>? NoResults { get; init; }                         // 合う項目が無い時の文を包む
    public ScrollBarOptions? ScrollBars { get; init; }                              // 一覧の棒（ListBoxOptions.ScrollBars と同じ）
}

public readonly record struct PropertyRowLook(IReadOnlySignal<PropertyItem> Item, Element Name, Element Reset,
    Element Description, Element? Message, Element Editor);   // 名前・説明・編集の部品の名付けは部品が付けたまま（提案（オーナーの確認待ち））

// 設定の行（Theme.Fluent だけ。実装の 11 番目。名前は PR #1496 の問い 9 でオーナーが決定）
public static Element Fluent.SettingsCard(Element header, Func<Element>? content = null, SettingsCardOptions? options = null);
public static Element Fluent.SettingsExpander(Signal<bool> isExpanded, Element header, Func<IReadOnlyList<Element>> items,
    Func<Element>? content = null, SettingsCardOptions? options = null);   // OnClick を持つ options は ArgumentException

public sealed record SettingsCardOptions
{
    public Element Description { get; init; }   // default は説明なし
    public Action? OnClick { get; init; }       // 押せる行。null は押せない
}

// チェックや切り替えの付いた行（10 巡目。行そのものが部品で、Tab で 1 回、Space で切り替え）
public static Element CheckRow(Signal<bool> isChecked, Element content, CheckRowOptions? options = null);

public sealed record CheckRowOptions
{
    public bool IsSwitch { get; init; }   // a11y の役を Switch にする。既定は CheckBox
}
```

- **選択のモデル（10 巡目、1 巡目の 2・3・5 で決定）:** 選択はアプリが持つ `SelectionModel<TKey>` で、キーで持つ。中では、明示したキーの集合と、「全部、ただしこれを除く」の補集合の 2 つの形を持つ。「全部選ぶ」は補集合の形にし、除くキーが空なら O(1) である（1 巡目の 2。Avalonia の `Selection/SelectionModel.cs` 281 行目と WinUI の `controls/dev/Repeater/SelectionNode.cpp` 285〜294 行目は、番号の範囲 1 つで同じ費用を得る）。読む口を型のメソッドにしたので、測った結果で中の形を変えても API は変わらない
  - 設計の PR で、10 万件の「全部選ぶ」を `Signal<IReadOnlySet<TKey>>` と補集合の形の両方で測った（下の「設計の PR で測ったこと」の 1）。前例の形（SegmentedButton・Calendar の `Signal<IReadOnlySet<T>>`）は、この行では変えない
  - **消えたキー（1 巡目の 3）:** 部品は項目の変化を見て、消えたキーを選択から外す。範囲の起点が消えたら、起点を無くす。ツリーでは、子を返す関数がたどれる全体から消えた時に外し、閉じた節の中の選択は残す。Avalonia（`Selection/SelectionNodeBase.cs` 133〜135・336 行目）と WinUI（`controls/dev/Repeater/SelectionNode.cpp` 515〜541・633 行目）と同じく、選択には今の項目だけが入る。zed の project panel は外さず、読むたびに消えた項目を飛ばす（`project_panel/src/project_panel.rs` 4120〜4126 行目。2 巡目の前提の 1）
  - **Single の必須（1 巡目の 5）:** 既定では、Single の選んだ行を Ctrl+押下と Ctrl+Space で外せる（WinUI の `controls/dev/ItemsView/SingleSelector.cpp` 32〜43 行目）。`SelectionRequired` を立てると外せず、項目があれば必ず 1 つ選ばれる（Avalonia の `SelectionMode.AlwaysSelected`、`SelectionMode.cs` 26〜29 行目）。a11y に `Required` は書かない（欄の必須の IsRequiredForForm にもなるため。Issue #1447 の決定、§4.4.1 の UIA の試験の項）
  - **ポインタで選ぶ時機（1 巡目の 8）:** マウスでは押した時に選ぶ。ただし、選ばれた行を修飾キーなしで押した時は、離した時に（ドラッグにならなければ）その行だけに置き換える。タッチとペンは離した時に選ぶ。押した時に選ぶのは Avalonia（`Primitives/ItemSelectionEventTriggers.cs` 34〜35・42・45 行目）、選ばれた複数の行をまとめてドラッグできるのは WinUI の ListView（`dxaml/xcp/dxaml/lib/ListViewBase_Partial_Reorder.cpp` 624 行目）である
  - **右押し（1 巡目の 9）:** 選ばれていない行の右押しは、その行だけを選んでフォーカスする。選ばれた行の右押しは、選択を変えずにフォーカスだけを移す。Avalonia（`Primitives/SelectingItemsControl.cs` 822〜828 行目）と zed（`project_panel.rs` 6775〜6795 行目）と同じで、メニューが働く先と見えている選択が一致する
  - **囲んで選ぶ（1 巡目の 10）:** 何も無い所から押してドラッグすると、四角で囲んだ行を選ぶ。ListBox・GridView・表の Multiple と Extended で働き、`RubberBand` で切れる。囲みが端に来たら §7「ドラッグ＆ドロップ」の端のスクロールと同じく自動でスクロールする。作っていない行も、§3.4 の大きさのキャッシュ（位置の累積の和）で範囲に入れる。GTK 4 の `enable-rubberband` と Qt の `QListView.selectionRectVisible` が持つ（比べた 4 つには無い。§13.1 は比べた中に無いことで部品を絞らない、Issue #169）
  - モデルの型の細部は 3 巡目で決まった（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）。変化は 1 つの版のシグナルで知らせ、行は `IsSelected(key)` を読み直す（3 巡目の 1）。モードはモデルが持ち、部品はそれを読む（3 巡目の 2）。範囲は呼ぶ時の番号で渡し、モデルはキーにして持つ（3 巡目の 3）。「起点が無い」は `TryGetAnchor` が false を返して表す（3 巡目の 21）
- **フォーカスと Tab（10 巡目、1 巡目の 4 で決定）:** 行には本当のフォーカスを置き、Tab では 1 回だけ止まる（行 B1 の印）。行がフォーカスを取らない一覧だけ active-descendant（行 AX1）を使う。Tab で一覧に入った時は、最後にフォーカスがあった行（キーで覚える）へ行き、それが無いか消えていれば最初の選ばれた行、それも無ければ最初の行へ行く。覚えるキーは `SelectionModel` でなく部品の状態に持ち、アプリが選択だけを書いた時に動かない。WinUI の ItemsView は「今の項目」を持ち、外から Tab で入るフォーカスをその項目へ向け直す（`controls/dev/ItemsView/ItemsViewInteractions.cpp` 645〜716 行目）。zed もフォーカスのある項目 `selection` を選択 `marked_entries` と別に持つ（`project_panel.rs` 150〜151 行目）
  - 矢印で作った範囲の外の行へ動く時は、`VirtualListState.FocusIndex` でその場で作ってフォーカスする（10 巡目。次のフレームでフォーカスする形は退けた）。PageUp・PageDown は、`PositionOf` と `IndexAt` で画面の高さだけ離れた行を引く（提案、Issue #1182、オーナーの確認待ち: 画面の高さが行の高さの倍数でない時も、PageUp は PageDown と同じ数だけ動く。上の端で切れる行は、入る行に数えない。GridView の段も同じ）
- **開く動作（1 巡目の 7 で決定）:** 部品の設定に `OnInvoke(TKey)` を持つ。モードが None 以外なら Enter とダブルクリックで、None ならクリック（離した時）・Enter・Space で働く。支援技術の Click は、選ぶ一覧では行を選び、None の一覧では開く（実装の 4 つ目の問い 21 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7473855505)。AccessKit は UIA の Select と Invoke をどちらも Click にし（accesskit `adapters/windows/src/node.rs` 980〜994・1341〜1343 行目）、選択の状態を持つノードには Invoke のパターンを出さない（`accesskit_consumer/src/node.rs` 670〜684 行目））。WinUI の ItemsView の `ItemInvoked` と同じ規則である（`controls/dev/ItemsView/ItemsView.cpp` 424〜427 行目、`ItemsView.idl` 42・60 行目）
- **並べ替え（1 巡目の 11 で決定）:** 部品は並べ替えず、動かすキーと行き先を知らせる要求 `OnMove` を出し、並べ替えるのはアプリである（Flutter の `ReorderableListView` の `onReorderItem`、`material/reorderable_list.dart` 25〜27・87 行目と同じく要求にする）。行き先は番号でなくキーにする（§3.4 の行をキーで見分ける決まり）。ドラッグした行が選ばれていれば、選んだ行をすべて元の順で動かす（WinUI の `ListViewBase_Partial_Reorder.cpp` 624 行目）。Alt+Up・Alt+Down も同じ要求を出す（10 巡目）。支援技術の独自の操作（Flutter の move to start・up・down・end）は、行 P06 と行 P04 の後にこの部品に足す（10 巡目）
  - **ドラッグ中の行の知らせと動き（実装の 13a の問い 8 と 12 で決定、[Issue #1095 のコメント 7947790230](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7947790230)）:** ドラッグが始まると押した状態は消える（`WindowInput.DragDrop.cs` の `StartDrag`）。そこで、動く行は `ListRowLook.IsMoving` で見た目に伝える。ドラッグの始まりから終わり（置いた時、Esc、一覧の外で離した時）まで、動く行（選んだ行をつかめば選んだ行すべて、ほかは 1 行）で真になる。ドラッグ中に作った行も、作った時から真で、行の見た目から作るプレビューはいつも真である。Alt と矢印で動かす時は真にならない。ずれる動きは `MoveTransition` で一覧が付ける。ドラッグの始まりから、行は書かれたずれへ、長さと曲線に沿って動く。置いて、アプリがその呼び出しの中で項目を書き換えた時は、行は新しい場所へすぐ移る（ずれから滑り直さない）。アプリが書き換えない時（断った時、後で書く時）と、何も置かずに終わった時は、行は元の場所へ滑って戻り、戻る途中に項目が書き換わると、その場で新しい場所へ移る。戻る途中に次のドラッグが始まると、行はいまの位置から動く。OS の動きを減らす設定では、すぐ移る。グループのある一覧は行を動かさないので、どちらも働かない。テーマが動きを付けられないのは、置いた時と取り消した時の区別を一覧だけが知るためである（テーマの側で動きを付けると、置いた時に行が一度ずれから滑り直して見える）
  - **実装の 5 つ目が問うた 8 つ（問い 29〜36）:** 2026-12-12 にオーナーがすべて推奨のとおりに決めた（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7642646852)）。上流は Flutter 3.47.8 の `widgets/reorderable_list.dart`、WinUI は microsoft-ui-xaml の `3f2cbed9` の `dxaml/xcp/dxaml/lib/ListViewBase_Partial_Reorder.cpp` で読んだ
    - **ドラッグ中の見せ方（問い 29）:** 元の場所から行き先までの間の行を、ドラッグした行の長さだけずらして隙間を開ける。Primitives は行に平行移動（`UiTree.SetTransform`）を書くだけで、動きの時間は持たない（見た目の側が行の `Transition` で付ける）。Flutter は間の行をずらし（`updateForGap`、1315〜1340 行目。250 ms の easeInOut は 1339・1309 行目）、WinUI の ListView も間の行を動かす（1028〜1035 行目、待ちは 50 行目の 200 ms）
    - **ドラッグの像（問い 30）:** `ListBoxOptions.MovePreview` に動かすキーを渡して像を作る。null なら、ドラッグした行の見た目を `row` でもう 1 つ作る（Flutter の像は項目の子をもう一度置く、1607〜1620 行目）。WinUI は複数の行を動かす時に像に数を出す（164 行目の `SetDragItemsCountDisplay`）
    - **Alt と矢印（問い 31・32）:** フォーカスのある行が選ばれていれば選んだ行をすべて項目の順で、そうでなければフォーカスのある行だけを動かす。Alt+Up は動かす最初の行の前の項目の前へ（無ければ先頭の動かさない項目の前へ）、Alt+Down は動かす最後の行の次の項目の後ろへ動かす。並びが変わらない時は要求を出さない（Flutter も変わらない時は呼ばない、1016〜1029 行目）。横の一覧は Alt+Left・Alt+Right で、動作は `list::MovePrevious`・`list::MoveNext` である
    - **ドラッグの範囲（問い 33）:** その一覧の行から始め、その一覧の中で離した時だけ要求を出す。運ぶ値は Primitives の内部の型で、ほかの一覧とアプリのドロップ先は受けない。窓の外へは持ち出さない。一覧の外で離すと取り消しで、何も動かさない
    - **ドラッグを始めた時の選択（問い 36）:** Extended で選ばれた行を修飾キーなしで押してドラッグすると、離した時の「その行だけに置き換える」は行わず（ドラッグの後は Click が来ない、§7「ドラッグ＆ドロップ」）、選択を保ったまま選んだ行をすべて動かす
    - **実装の 5 つ目で書いた形（提案。オーナーの決定ではない）:** (1) 落とす場所は、ポインタが乗った行の前半なら行の前、後半なら行の後ろで、行の位置は隙間でずらす前の layout の位置（測ったか見積もった位置）で決める。(2) ドラッグした行も平行移動して、落とす場所に置く（Flutter は元の場所を空の箱にし、WinUI はドラッグした行を薄くする。Primitives は平行移動だけを書くので、薄くするかは見た目が決める）。複数の行を動かす時、隙間を開けるのはドラッグした行の分だけで、ほかの選んだ行は元の場所に残す。(3) ドラッグ中に作った行（アプリが項目を変えた時など）も、作った時にずらす。(4) `OnMove` に渡すキーの一覧は一覧が持つ使い回しの一覧で、呼び出しの間だけ読める（割り当て 0 のため）。(5) Alt と矢印の後、アプリが `OnMove` の呼び出しの中で項目を書き換えたら、フォーカスのある行を見える所へスクロールする（`ScrollToIndex`、`Nearest`）。呼び出しの後で（確認のダイアログの後や非同期で）書き換えた時は、スクロールしない。同じ参照の一覧を書き直した時も、呼び出しの中なら見える所へスクロールする（PR #1246 のレビューの指摘。PR #1362 で入れた）。(6) 平行移動は行の見た目が持つ変換を置き換える。グループの一覧は 3 巡目の 16 のとおり並べ替えない
    - **ドラッグの間に項目が変わった時（2026-12-22 にオーナーが推奨のとおりに決定、[PR #1567 のコメント 7949797167](https://github.com/YUKIKEDA/XylemUI/pull/1567#issuecomment-7949797167)、Issue #1568）:** アプリがドラッグの間に項目を足すか抜いた時は、ポインターが動かなくても、項目が変わった後の layout の後に、ポインターの最後の位置から落とす場所を決め直し、作ってあるすべての行のずれを書き直す（残った行も番号が変わるため）。一覧は `Enter` と `Over` で受けた最後の位置を窓の座標で持ち（項目の変化で一覧の箱そのものが動くことがあるため、決め直す時は箱の今の原点を引く）、項目が変わった時だけ、layout の後の知らせ（ノードの見張りの `AfterLayout`）で決め直す。**ドラッグの間のスクロール（2026-12-23 にオーナーが推奨のとおりに決定、[PR #1577 のコメント 7956320705](https://github.com/YUKIKEDA/XylemUI/pull/1577#issuecomment-7956320705)）:** ドラッグの間にスクロールの位置が変わった時も、同じ位置から決め直す（ホイールでのスクロールも含む）。見張りは layout がスクロールの位置を書く前に呼ばれ、見えている行の前に項目を足すと、一覧は見えている行を保つためにスクロールの位置を変えるので、項目の変化の決定を守るにも要る（§3.4）。Flutter 3.47.8 も、端の自動のスクロールのたびに置く位置を決め直す（`widgets/reorderable_list.dart` 1032〜1036 行目）。WinUI の ListView は、項目が変わった時に最後の位置で当て直す（`ListViewBase_Partial_Selection.cpp` 338〜343 行目の `ProcessDragOverAt(m_lastDragOverPoint)`）。スクロールだけの時に当て直すコードは `ListViewBase_Partial_Reorder.cpp` に見つからない。どちらも同じフレームの描画に入る。それまでは、`Over` が来るまで古い場所を見せたままで、離した時だけ `Dropped` が決め直すので、見えていた場所と違う所に入ることがあった。端での自動のスクロールの間は、スクロールした各フレームでドラッグの仕組みが同じ位置で `Over` を送り直すので（`WindowInput.DragDrop.cs` の `AdvanceDragScroll` と `Retarget`）、そのまま同じになる。ポインターが一覧の上に無い時（`Leave` の後）は、決め直さず、どの行もずらさない。ドラッグした項目が消えた時は、ドラッグは続き、どの行もずらさず、離しても要求を出さない（離した時にキーがまだ一覧にある時だけ要求を出す）。Flutter 3.47.8 は、項目の数が変わるとドラッグを取り消す（`widgets/reorderable_list.dart` 796〜799 行目）
  - 1 巡目の 11 の文の `TKey? before` は、`TKey` が値の型（`int` のキー）の時に「末尾へ」を表せない（`where TKey : notnull` の型の引数に付けた `?` は、値の型では null を持てない）。設計を書く時に見つけた。行き先は値 `MoveTarget<TKey>(Before, AtEnd)` で渡す（3 巡目の 21 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）
- **チェックや切り替えの付いた行（10 巡目）:** 行そのものが部品で、Tab で 1 回止まり、Space で切り替え、a11y は CheckBox か Switch である。行の選択（UI の状態）とチェック（データ）は分ける（Flutter の `CheckboxListTile`、libadwaita の `AdwSwitchRow` の形）
  - **キー（実装の 5 つ目の問い 34 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7642646852)）:** 役が CheckBox の行は `Primitive.Checkbox` と同じキーで、Enter は祖先へ渡し、+・=・- でチェックと外しをする。`IsSwitch` の行は `Primitive.Switch` と同じキーで、Enter でも切り替え、役の説明は「Toggle Switch」である。Flutter の `CheckboxListTile` は Enter でも切り替え（`material/checkbox_list_tile.dart` 614 行目の onTap と、`widgets/app.dart` 1265〜1267 行目の `ActivateIntent`）、WinUI の ToggleSwitch は Space だけである（`ToggleSwitch_Partial.cpp` 1007〜1008 行目）。同じ役の部品が同じキーで動くことを選んだ
- **ツリー（10 巡目、1 巡目の 12・13 で決定）:** 子を返す関数と「子を持つか」の述語で受け、見えている節を 1 つの `VirtualFor` に平らにする。開いている節はアプリが持つキーの集合である
  - **閉じた時（1 巡目の 12）:** フォーカスが閉じた節の子孫にあれば、閉じた節へ移す。子孫の選択は残す（項目から消えたわけではないため。上の「消えたキー」）。フォーカスは zed（`project_panel.rs` 1557〜1563 行目）と Avalonia（`TreeViewItem.cs` 295〜312 行目）と同じく閉じた節へ移り、選択は WinUI の TreeView と同じく残る（`controls/dev/TreeView/ViewModel.cpp` 1066〜1105 行目）
  - **三つの状態のチェック（1 巡目の 13）:** ツリーの設定で、チェックの集合（アプリが持つキーの集合）と、親子をつなぐかの印を持つ。つなぐ時は、親のチェックで子孫を全部切り替え、子の変化で祖先を「チェック・一部・なし」にする。a11y は CheckBox の `Toggled` の Mixed である。祖先の状態は、子を全部作らなくても、チェックの集合から数えて決める。WinUI の TreeView の形である（`ViewModel.cpp` 1096〜1105 行目）。作っていない子の数え方の費用は、実装の 6 つ目が子が 1 万個の節で測る（2 巡目の 16 の 5）。行 B2b の「ツリーから選ぶ Select」も、この形で複数を選ぶ（§13.1「選ぶ組の残り」の TreeSelect）
  - **祖先を上に残す（2 巡目の 10）:** `StickyAncestors` を持ち、既定は切る。入れると、一番上に見えている行の祖先を深さの順に上に重ねる。重ねた行を押すと、その節へスクロールしてフォーカスする。重ねた行は a11y の木に足さない（元の行と二重になるため）。zed は既定で入れている（`assets/settings/default.json` 944〜945 行目）が、部品としてのツリーを持つ WinUI・Avalonia・Flutter は持たない
  - **平らにしたツリーの a11y（2 巡目の 11）:** a11y の木の中で、TreeItem を親の TreeItem の下に入れ子にする。Active の行の祖先の行が作られていない時は、その祖先の節を、行のノードなしで、キーと名前（`textOf`）から書く。位置と数は兄弟の組で数え、数は親の節（入れ物）に書き（§4.4.1「数は入れ物に」）、`Level` も書く。WinUI の TreeView は平らな ListView の行から節の木をたどって位置と数と深さを出す（`controls/dev/TreeView/TreeViewItemAutomationPeer.cpp` 110〜128・131〜146・149〜161 行目）。§3.4.2「平らに並べたツリー」に Core の側を書いた
  - 打って探すのは、開いている節だけである（APG。10 巡目）
  - **実装の 6 つ目が問うた 5 つ（問い 37〜41）:** 2026-12-12 にオーナーがすべて推奨のとおりに決めた（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7646352135)）。37〜39 と 40・41 をそれぞれまとめて答えた。上流は WinUI の `3f2cbed9`、Avalonia 12.1.4、Flutter 3.47.8、zed v1.25.3、AccessKit v0.25.1 で読んだ
    - **ポインタでの開け閉め（問い 37）:** 行の見た目が、行の中のノードに印 `.TreeDisclosure()` を付ける。そこを押すと節を開け閉めする。マウスは押した時、タッチとペンは離した時（クリック）に働く。選択は変えず、Tab で止まらず、a11y の木にも出さない（役 `Excluded`）。子の無い節の印を押すと、行を押したのと同じになる。WinUI の `TreeViewItem.cpp` 717〜733 行目の形である
    - **ダブルクリック（問い 38）:** `OnInvoke` があればそれを呼び、無ければ節を開け閉めする。Avalonia の `TreeViewItem.cs` 381〜388 行目の形である
    - **チェックの節（問い 39）:** 行の見た目が、チェックボックスにするノードに印 `.TreeCheck()` を付ける。そのノードは行とは別の a11y の節で、役 CheckBox、名前は `textOf`、状態は `Toggled`（一部は Mixed）である。支援技術の Click でチェックを切り替える。AccessKit は選べる項目に Toggle を出さないので（`adapters/windows/src/node.rs` 576〜577 行目）、行に Toggled を書く形は退けた。チェックのあるツリーでは、Space がフォーカスのある行のチェックを切り替え、Ctrl+Space と Shift+Space が選ぶ。答えが挙げたのは Ctrl+Space だけで、Shift+Space は一覧のキーの表（Extended の範囲の選択）をそのまま引き継いだものである。`Checked` の無いツリーで `.TreeCheck()` を使うと、`InvalidOperationException` を投げる
    - **キー（問い 40）:** 文脈は `ListBox tree` である。右は `tree::Expand`、左は `tree::Collapse`、`*` は `tree::ExpandSiblings` で、ほかは一覧のキーのままである。`tree::ExpandSubtree` と `tree::CollapseAll` にキーは置かない（2 巡目の 4）
    - **選択の範囲（問い 41）:** Shift の範囲は見えている行だけを取る。Ctrl+A は、閉じた節の中も含めて全部を補集合の形で選ぶ。選んだ数（`Count`）は、読んだ節の数から数える。選択からキーが外れるのは、読んだ節のどれもそのキーを持たない時で、閉じた節の中の節も読んだ節に入る。一度も開いていない節の子は読まない
  - **実装の 6 つ目で、決まったことから従う形:** (1) 行のキーは（節のキー、深さ）にする。`TreeRowLook.Level` は値（3 巡目で決めた API）なので、別の深さへ動いた節は行を作り直す。(2) 節の子の並びは、初めて開いた時に `children` から受け、節が木にある間はそれを読み続ける（問い 41）。木から消えた節の並びは手放し、戻ってきた節は、開いた時にまた受ける。消えた節への参照を残さないためである。(3) 子の無い節の開閉の印を押すと、行を押したのと同じになる。WinUI の `TreeViewItem.cpp` 721〜727 行目が、葉の隠れた印への押下を項目へ通す形である（問い 37）。(4) ツリーでは、囲んで選ぶことと並べ替え（`OnMove`）は働かない。`TreeOptions` にその欄が無いためである。(5) `*` は止めたキーなので、Windows はその文字を送らず（`WM_CHAR` が来ない、§4.9）、打って探すのには入らない。(6) 行を作っていない祖先の a11y の情報は、キーごとに覚え、名前と深さと選択が変わった時だけ作り直す。`VirtualOptions.AccessibleItem` の契約（フレームの道で割り当てない）に従う
  - **実装の 6 つ目が問うた 2 つ（問い 42・43）:** 2026-12-12 にオーナーがどちらも推奨のとおりに決めた（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7647178957)）
    - **同じキーの節（問い 42）:** 同じキーが木の中に 2 回出た時（自分の子孫に自分がいる循環も含む）は、後から出た節をその下の節ごと除き、変更ごとに `ErrorReporting` へ 1 回知らせる。キーで 1 つの節を指す決まり（§3.4）を守り、循環するデータでも木が終わる。一覧の前例は問い 27 の形（`ListBox.Groups.cs` で 1 回知らせて続ける）である。WinUI・Avalonia・Flutter のツリーはキーを持たず、節のオブジェクトで見分けるので、前例が無い。`VirtualFor` と同じく例外を投げる形と、知らせずに除く形は退けた
    - **つないだチェックの祖先（問い 43）:** 祖先は、子が全部チェックの時だけチェックの集合に入れ、一部やなしでは外す。一部の節で Space（とチェックの節の Click）を押すと、子孫を全部チェックにする。WinUI の TreeView の形で、選んだ節の一覧は Selected の節だけを持ち（`controls/dev/TreeView/ViewModel.cpp` 1076〜1084 行目）、Selected でない節で Space を押すとチェックにする（`TreeViewItem.cpp` 54〜60 行目）。祖先を集合に書かない形（アプリが「全部がチェック済み」を集合から読めない）と、一部の節の切り替えで全部を外す形は退けた
- **表（9 巡目、1 巡目の 15〜17・20 で決定）:** 読むだけの表と行 DG1 の編集できる表は、1 つの列と行の形にする。列は安定したキーを持つ型付きの定義で、セルは（行のキー、列のキー）で見分け、列の幅は行の外の状態に持つ。見出しには並べ替えの印と絞り込みのボタンの場所を置き、見出しを押しての並べ替えは行 DG1 である。行の入れ物は、固定の区画に分けられる形にする。キーの文脈の名前は `Table` である
  - **横のスクロール（1 巡目の 15）:** `VirtualFor` の箱が、スクロールの軸のほかに交差軸もスクロールする（交差軸は仮想化しない）。行の交差軸の大きさは、箱の内容の幅か、行が求める幅の大きい方である。見出しは箱の外に置き、同じ横の位置を読む。Avalonia の TableView は 1 つの ScrollViewer で縦と横にスクロールし（`src/Avalonia.Themes.Fluent/Controls/TableView.xaml` 84 行目）、見出しは横の位置に付いていく（`Presenters/TableViewColumnHeadersPresenter.cs` 71・101 行目）。設計の PR で、縦の箱を横の箱で包む形と費用を比べた（下の「設計の PR で測ったこと」の 3）
  - **列の仮想化（2 巡目の 7）:** 行の中のセルは、見えている列と、その前後の `CacheExtent` の列だけを作る。列の幅の累積の和（行の大きさのキャッシュと同じ Fenwick 木）から見えている列の範囲を引く。セルの同一性は（行のキー、列のキー）なので、横にスクロールしても残る列のセルは作り直さない。「中身に合わせる」の列は作ったセルだけを測り、まだ作っていない列は見積もりの幅にする。TreeDataGrid の形である（`Primitives/TreeDataGridCellsPresenter.cs` 12・32 行目、`Primitives/TreeDataGridColumnarPresenterBase.cs` 26〜34 行目）。設計の PR で、作る列の数と隠し方で縦のスクロールの費用がどう変わるかを測った（下の「設計の PR で測ったこと」の 3）。列を仮想化した形と全部の列を作る形の比べは、実装の 7 つ目が 10 万行 × 100 列で測り（2 巡目の 16 の 7）、仮想化した形が縦のスクロールで遅ければ持ち帰る
  - **列の幅のドラッグ（1 巡目の 16）:** ドラッグした列を画素の幅にし、比率の列が残りを分け、和が表の幅を越えたら表が横にスクロールする（`ColumnResizeMode.Grow`、既定。Avalonia の `TableViewColumnHeader.cs` 55〜67 行目と `Presenters/TableViewLayoutHelper.cs` 39〜58 行目）。表の幅を保って隣の列と分け合う形（`Redistribute`。zed の `ui/src/components/data_table.rs` 231〜239 行目の `Redistributable`）も設定で選べる
  - **フォーカス（1 巡目の 17）:** 行にフォーカスを置き、キーは ListBox と同じにする。セルにはフォーカスを置かない。セルの中のボタンなどは、行の中の Tab の順で届く。Avalonia の TableView の行は `ListBoxItem` の派生で（`TableViewRow.cs` 13 行目）、zed の表も行を単位に描く。セルを単位に動くのは行 DG1 の Grid の役と一緒に入れる
  - **行の名前（Issue #1460。2026-12-20 にオーナーが推奨の「WinUI 式」と「訳文に足す、ja は「、」」を選んだ、[Issue #1460 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1460#issuecomment-7880767708)）:** 行にはフォーカスが止まる（上の「フォーカス」）。名前の無い役 Row を AccessKit は UIA の名前の無い DataItem に出す（§4.4.1 の役の表）ので、名前が無いと、NVDA は行を移るたびに名前の無い「データ項目」を読む。そこで行の名前は WinUI の TableView と同じに決める。行に名前が与えられていれば、それを使う（アプリの名前、labelled-by の相手の文字、部品の名前。§4.4.1「Windows での折り込み」の順）。アプリが行に名前を付ける口は `TableOptions.RowName` で、行の項目から名前を返す関数である。表はその名前を行の部品の名前にする。関数が `null` か空の文字を返した行は、下のとおりセルの名前をつなぐ（2026-12-20 にオーナーが推奨の「オプションに足す」を選んだ、[PR #1475 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1475#issuecomment-7882562190)。WinUI でもアプリの `AutomationProperties.Name` がセルの文字より勝つ。`TableViewRowAutomationPeer.cpp` 504〜508 行目）。関数は行の項目が変わった時と、関数が読むシグナルが変わった時に呼び直し、名前が前と同じなら行の情報を作り直さない。無ければ、行の作ったセルの名前（セルは中身の文字をたたむ）を列の順に、`PrimitiveStrings.TableCellSeparator`（英語 ", "、日本語「、」）でつなぐ。名前の無いセルと空のセルは飛ばし、どのセルにも名前が無ければ行も名前を持たない。隠したセルと、列の一覧から外した列のセルは、a11y の木に載らないので入らない。見出しの行は a11y の木に節を持たない（役 `SemanticsRole.None`）。列の見出しは表の節の直下に並ぶ。見出しの行を役 Row で出すと、AccessKit は UIA の名前の無い DataItem にするので、NVDA が表に入るたびに名前の無い「データ項目」を読んだ（2026-12-20 にオーナーが推奨の「出さない」を選んだ、[PR #1475 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1475#issuecomment-7882562190)。WinUI の TableView は列の見出しの `TableViewColumnHeaderAutomationPeer` だけを持ち、見出しの行の peer を持たない。Calendar の週の行を外した Issue #1459 の決定と同じ形）。見出しの行はフォーカスを取るが、フォーカスを受けるとすぐ列の見出しへ移す（下の「見出しの行」）。WinUI の `controls/dev/TableView/TableViewRowAutomationPeer.cpp`（microsoft-ui-xaml `3f2cbed9`）の `GetNameCore` は、`AutomationProperties.Name`、LabeledBy の相手の名前の順に使い、無ければセルの入れ物の子（作ったセル）のうち見える列のセルの文字を、空のものを飛ばして区切りでつなぐ（492〜573 行目）。区切りは訳文の `TableViewCellTextSeparator` で、日本語は「,」である（`Strings/ja-JP/Resources.resw` 115〜116 行目）が、XylemUI は日本語の文の区切りの「、」にする（オーナーの決定）
    - **実装で書いた形（提案。オーナーの決定ではない）:** (1) WinUI は、つないだ文字も空の時に行の項目（`DataContext`）を文字列にして名前にするが、決定の形はセルの文字までなので、その最後の手は入れない。どのセルにも名前の無い行は名前を持たない。(2) 作る範囲の外の列のセルは作らないので、行の名前は作ったセルの名前である。表を横にスクロールすると、作るセルが変わり、行の名前も変わる。WinUI も作ったセル（セルの入れ物の子）だけをつなぐ。(3) NVDA の確かめには、表だけを置いた見本 `samples/Table` を足した（表を見せる見本が無かった）
    - 名前は a11y の木の更新で、行の節か、そのセルの節を書き直した時だけつなぎ直す（§4.4.1「行の名前」）。つないだ名前は行の節のバッファーに写すので、名前が変わっても文字列を作らない（§4.4.1「名前のバッファー」）。区切りは窓の言語の `PrimitiveStrings` を読む効果が行ごとに書き、言語が変われば書き直す
  - **見出しの行（2 巡目の 6）:** 見出しの行は表の 2 つ目の Tab の止まりである（「Tab で 1 回」は一覧の行の決まりで、見出しは別の止まりとして書き足す）。見出しの中は左右・Home・End で列の見出しの間を動き、Shift+F10 かアプリケーションキーで列のメニュー（`menu::OpenContextMenu`）を開く。メニューの「列の幅を変更」を選ぶと、見出しが幅を変えるモードになり、左右で `KeyboardStep`（既定 10 論理画素、行 B3 の区切りと同じ）ずつ変え、Enter で決め、Esc で元の幅に戻す。「列の幅を内容に合わせる」は作った行だけを測って幅にする。行 DG1 の並べ替えは、この見出しの Enter・Space に足す。TreeDataGrid の見出しは `Button` の派生でフォーカスを取る（`Primitives/TreeDataGridColumnHeader.cs` 9 行目）。比べた 4 つのうち WinUI の TableView は、見出しの Alt+左右で幅を変える（`TableView_Keyboard.cpp` 224・257 行目）。表もメニューのモードに加えて Alt+左右で `KeyboardStep` ずつ変え、Alt+Shift+左右とモードの中の Shift+左右はその 4 倍で変える（WinUI の `ResizeGripper.cpp` 20 行目の 4 倍。実装の 7 つ目の問い 10・12）
  - **実装の 7 つ目が問うた 12（問い 1〜12）:** 2026-12-19 にオーナーがすべて推奨のとおりに決めた（問い 9 は推奨のまま進めた。[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7861582584)と[続きのコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7861616183)）。上流は WinUI の microsoft-ui-xaml `3f2cbed9` の TableView、zed の `ui/src/components/data_table/redistributable_columns.rs`、WPF の `DataGridColumnHeader.cs`、Avalonia TreeDataGrid の `TreeDataGridColumnHeader.cs` で読んだ
    - **列の幅の型（問い 1〜4・9）:** 列の幅は `Signal<ColumnWidth>` で、`ColumnWidth` は `Fixed(画素)`・`Ratio(重み)`・`Fit` の 3 つの値を持つ値の型である。列は `MinWidth`・`MaxWidth`・`IsResizable` を持つ。`ColumnResizeMode` の名前は `Grow`・`Redistribute` のまま（問い 1）。比率の列は、固定と Fit の列の残りを重みで分け、最小か最大に当たった列はそこで止めて残りの列で分け直す（問い 2。WinUI の `TableView_Layout.cpp` 58〜162 行目）。Fit の列は作ったセル（見出しを含む）の最も広い幅で、伸びるだけで縮まない。Fit を書き直すと測り直す（問い 3。WinUI の同じファイル 342〜344 行目、WPF、TreeDataGrid）。まだセルを作っていない Fit の列は 120 論理画素である（問い 4。WinUI の `TableViewColumn.h` 20 行目、`TableView_Layout.cpp` 350 行目）。`KeyboardStep` は float である（問い 9。ほかの幅と同じ型）
    - **見出しの境目のダブルクリック（問い 5）:** その列を Fit にする。WPF の `DataGridColumnHeader.cs` 349〜358 行目と TreeDataGrid の `TreeDataGridColumnHeader.cs` 97〜99 行目と同じである
    - **Redistribute のドラッグ（問い 6）:** zed の形にする。広げる列は後ろの列から順に、それぞれの最小まで幅を取る。狭める列が最小に当たると、前の列が順に狭まる。表の幅は変わらず、動いた列は比率の幅になる（`redistributable_columns.rs` 406〜460 行目、305 行目）
    - **Tab の順（問い 7）:** 見出しの止まりは行の止まりの前である（WinUI の `TableView_Keyboard.cpp` 478 行目）。止まる見出しは最後にフォーカスのあった列の見出しで、無ければ最初の列の見出しである。範囲の外にあって作っていない列の見出しに動く時は、箱を横にスクロールしてその列を見せ、同じキーのフレームで、作った見出しにフォーカスを渡す（Core の口は足さない）
    - **`ExpanderColumn` の形（問い 8）:** 印つきの値の型にし、実装の 8 つ目で足す。8 つ目の問い 2 で決めた形（2026-12-20 にオーナーが決定）は `ColumnChoice<TColumnKey>` で、`IsChosen` が偽の既定と、どの列も持たないキーは最初の列になる（下の「列のあるツリー」）
    - **キーボードで幅を変える（問い 10・12）:** 上の「見出しの行」に書いた。Alt+左右と Alt+Shift+左右は見出しの文脈で受け、幅を変えるモードの中では左右と Shift+左右で受ける
    - **列のメニュー（問い 11）:** アプリかテーマが `TableOptions.ColumnMenu`（`Func<TColumnKey, Element>?`）で、列のキーから板を作って渡す。項目は操作 `table::ResizeColumn` と `table::FitColumn` を指し、文言は `PrimitiveStrings` に足す（下の文言の表）。null ならメニューは出ないが、Alt+左右とドラッグで幅を変えられる。Fluent の既定の板は実装の 13 で渡す（TextField の `ContextMenu` と同じ形。WinUI の `TableView.idl` 132 行目の `HeaderContextFlyout`）
  - **実装の 7 つ目で書いた形（提案。オーナーの決定ではない）:** (1) 見出しの右の端のつまみは幅 8 論理画素で、SplitView の `HitThickness` の既定と同じにした。見た目を持たず、a11y の節にしない。(2) `ColumnWidth` は `Value`・`IsFixed`・`IsRatio`・`IsFit` を公開で読める。(3) 幅を変えるモードで見出しからフォーカスが離れると、その幅に決める。(4) Esc はポインタのドラッグを取り消さない。(5) 行が変わっても Fit の列の測った幅は戻さない（伸びるだけの決まりのまま）。(6) 右から左の向きでも、見出しとつまみを鏡に写さない。(7) 比率の列の幅は装置の画素に丸めない。(8) `TableOptions` は `ListBoxOptions` と同じく `TextOf`・`OnInvoke`・`Virtual`・`ScrollBars` を持ち、`Virtual` の軸は縦に決める。(9) 見出しのキーの文脈は `TableHeader`、幅を変えるモードは `TableHeader resizing` である。(10) `IsResizable` が false の列は、ドラッグ、ダブルクリック、Alt+左右、メニューの 2 つの操作のどれでも幅を変えない。(11) `MaxWidth` が `MinWidth` より小さい列は、最小を採る。(12) 測り直すのは、Fit でない幅から Fit に書いた時と、メニューの「列の幅を内容に合わせる」と、境目のダブルクリックである。すでに Fit の列に Fit を書いても、シグナルは同じ値を知らせない（`Signal.Set`）ので、測り直さない
  - **a11y の行と列の番号（1 巡目の 20）:** 行 AX4 を表の実装の PR より前に入れ、表は最初から行と列の番号と数（`RowIndex`・`ColumnIndex`・`RowCount`・`ColumnCount`）を書く。仮想化した表では a11y の木に Active の行しか載らないので、何行目かは番号の欄でしか伝わらない。WinUI の DataGrid の peer は行と列の数を出す（`Automation/DataGridAutomationPeer.cs` 25〜30・252〜268 行目）
- **列のあるツリー（1 巡目の 14、2 巡目の 5 で決定）:** 表の行の元として、ツリーの子を返す関数と開いた節の集合を受ける。最初の列（か `ExpanderColumn`）に開閉の印と字下げを置く。`ExpanderColumn` の `TColumnKey?` は、`TColumnKey` が値の型（列挙のキー）の時に「指定なし」を持てない（`where TColumnKey : notnull` の型の引数に付けた `?` は、値の型では null を持てない。3 巡目の 21 の `TKey?` と同じ欠陥）。形は表の実装の PR（7 つ目）で問う。a11y は TreeGrid・Row・Cell・ColumnHeader で、行に Level と Expanded を書く。Avalonia TreeDataGrid の `HierarchicalExpanderColumn`（`Models/TreeDataGrid/HierarchicalExpanderColumn.cs` 22〜23・43〜44 行目）と同じ形である。左右はツリーと同じ動き（下のキーの表）で、TreeDataGrid の行の選択と同じである（`Selection/TreeDataGridRowSelectionModel.cs` 90・98〜112・478〜502 行目）
  - **実装の 8 つ目で決めた形（実装の 8 つ目の問い 1〜5。2026-12-20 にオーナーが決定、PR #1483）:** 表の列の仕組み（見出しの行、列の幅、セルの仮想化、行の名前）を表と列のあるツリーで分け合い、行と開け閉めとキーはツリーのものを使う。
    1. 開閉の印と字下げは `TableOptions.Expander`（`Func<TreeRowLook<T>, Element>?`）が作り、部品は `ExpanderColumn` のセルの中身の前に置く。ツリーの見た目の関数と同じく、印には `.TreeDisclosure()` を付ける。null なら何も置かない。Primitives は見た目を持たないので、字下げの幅はアプリかテーマが決める（TreeDataGrid はテーマのテンプレートで 1 段 20 px。`Converters/IndentConverter.cs` 15 行目、`Themes/Generic.axaml` 224〜247 行目）
    2. `ExpanderColumn` が別の列に移ると、2 つの列のセルを作り直す（セルを列のキーと「開閉の列か」で見分ける）
    3. 打って探すのは `textOf` の文字で、`TableOptions.TextOf` を渡すと `ArgumentException` にする（ツリーと同じく、文字は節から読む）
    4. a11y: 行は Row で、ツリーの項目と同じ Level・Expanded・兄弟の組の位置と数を持ち、子の行は親の行の下に入れ子にする（2 巡目の 11）。行の名前は表の行と同じで、`TableOptions.RowName`、無ければセルの名前をつなぐ（上の「行の名前」）。作っていない祖先の行は `textOf` の文字で書く。行の箱は役を書かない（表と同じ）ので、AccessKit では List の節として TreeGrid と行の間に残る。根の数はこの節に書く。役を None にすると箱が木から外れ、根の行の入れ子が切れる。Core に RowGroup の役を足して箱をその役にするかは、行 AX9 で決める（問い 5）
    5. 列のあるツリーには、チェック、上に残る祖先の行、使えない行が無い（`TableOptions` が持たない）
  - **表の見た目の口（行 B4 の実装の 13c。作り手の選択。ListBox とツリーの行の見た目の口と同じ形）:** 行の地・選んだ印・ホバー・罫線は行全体とセルの間に描くもので、列の `Header` と `Cell` の関数（アプリが渡す中身）からは描けない。そこで、ListBox とツリーが行の見た目の関数を受けるのと同じく、`TableOptions` に見た目の関数を 4 つ足す。どれも既定は null で、null の時は今と同じ形（行はセルの並びの箱、見出しのセルは中身とつまみの箱）にし、今の呼び出し側は変わらない。WinUI の TableView も、行と見出しの形をテンプレートで替えさせる（`controls/dev/TableView/TableView.xaml` 97〜268・276〜571 行目、見出しは `TableView.idl` の `ColumnHeaderStyle`）
    1. `Row`（`Func<TableRowLook<T>, Element>?`）: 行を作る。`TableRowLook<T>` は `Item`（`IReadOnlySignal<T>`）・`IsSelected`（`IReadOnlySignal<bool>`）・`Cells`（セルの並びの要素）を持つ値の型で、返す要素は `Cells` を中に持つ。返した要素が行になり、フォーカス・疑似状態 `Selected`・役 Row・行の名前を受ける（関数が無い時の `Cells` と同じ）。列のあるツリーでも同じで、開け閉めのキーと Expanded の状態も返した要素が受ける。`TableRowLook<T>.RowIndex()` は、行の番号（0 から）のシグナルを返す。番号は Core の仮想化の行が持つ番号で、作った行の番号を書く所（項目が替わった時の照らし合わせ、差し込みと取り除きの splice、行を作る時。`VirtualBlock.cs`）が、そのシグナルにも書く。等しい値は誰にも知らせない。シグナルは、見た目の関数が呼んだ行にだけ作るので、呼ばない一覧と表は行ごとのシグナルを持たない。差し込み 1 回の仕事は、もともと作った行をたどる所で、呼んだ行のシグナルに 1 回ずつ書く分だけ増える。1 行おきの地は、この番号の偶奇で描く
    2. `Cell`（`Func<TableCellLook, Element>?`）: 本体のセルを作る。`TableCellLook` は `Content`（列の `Cell` が作った中身）・`Lead`（列のあるツリーの開閉の列で `Expander` が作った部分。ほかは null）・`IsLast`（その列が最後の列か、`IReadOnlySignal<bool>`）を持つ。返す要素は `Content` と `Lead` を中に持ち、役 Cell と列の番号を受ける。関数が無い時は今と同じく、`Lead` と `Content` を横に並べる。セルの余白を `Lead` の後に置けるように（WinUI は開閉の区画の後にセルの余白を置く。`TableViewRow.cpp` 1512〜1527・1623〜1636 行目）、`Lead` を `Content` と分けて渡す
    3. `HeaderCell`（`Func<TableHeaderLook, Element>?`）: 見出しのセルを作る。`TableHeaderLook` は `Content`（列の `Header` が作った中身）・`Grip`（右の端のつまみ。幅 8 の、右の端に重ねて置いた箱）・`IsLast` を持つ。返す要素は `Content` と `Grip` を中に持ち、フォーカス・役 ColumnHeader・列のメニューを受ける。`Grip` は押している間、疑似状態 Pressed を持つ（§7 の押下の状態は、押した節とその祖先に付く）ので、テーマはドラッグの間だけ線を見せられる
    4. `HeaderRow`（`Func<Element, Element>?`）: 見出しの行の箱（列の幅で切る箱）を包む。見出しの地と下の線を描く。返す要素は受けた箱を中に持つ
    - `IsLast` は表に 1 つの「最後の列のキー」の計算から読む。見た目の関数が無い表は、この計算も、セルごとのシグナルも作らない。関数はどれも行かセルを作る時に 1 回だけ呼び、スクロールして作るものが変わらないフレームでは何も作らない（下の「測ること」の割り当て 0）

- **FlipView（1 巡目の 18、2 巡目の 12 で決定）:** 横の `VirtualFor`（行が箱の内容の長さを取る内部の `VirtualOptions.FillsViewport`。実装の 10 の問い 59 で `FixedExtent` から替えた）の上に作り、Core のスナップでページの境目に止める。ボタンと矢印は `ScrollToIndex` で動かす。WinUI の FlipView は ScrollViewer に `MandatorySingle` を置き（`controls/dev/CommonStyles/FlipView_themeresources.xaml` 94・297 行目）、Flutter の `PageView` は `PageScrollPhysics` を使う（`widgets/page_view.dart` 567 行目）
  - 前と次のボタンは、ポインタが上にある時かフォーカスがある時だけ見せ、見せる時だけ a11y の木に載せ、Tab では止めない（WinUI の `FlipView_themeresources.xaml` 300〜303 行目、`FlipView_Partial.cpp` 1242〜1277 行目）。a11y の役は ListBox で、今のページを選ばれた項目にする
  - **実装の 10 で決めた形（問い 59〜68。2026-12-21 にオーナーがすべて推奨の (a) に決定、[PR #1493 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1493#issuecomment-7897211357)）:** 各項の (a) が決まった形で、残した (b)・(c) は退けた案である
    - **問い 59（ページの長さ）:** (a) 内部の `VirtualOptions.FillsViewport` を Core に足し、行に箱の内容の箱の長さを取らせ、箱の大きさが変わると追わせる（Flutter の `SliverFillViewport`、`widgets/sliver_fill.dart`）。長さを知る前の一覧はアンカーの行だけを作る。(b) 決めた形のとおり `FixedExtent` を使う。`FixedExtent` は作る時に決まる 1 つの数で、窓の大きさが変わると FlipView を作り直すことになり、ページの状態が消える
    - **問い 60（今のページのキーを書く時）:** (a) 箱の位置がページの始めにある時（誤差 0.5 論理画素の内）。WinUI がスクロールが止まった時だけ位置から選択を決める形である（`dxaml/xcp/dxaml/lib/FlipView_Partial.cpp` 441〜537 行目）。(b) 動いている間に半分を越えた時。Flutter の `PageView` の `onPageChanged` である（`widgets/page_view.dart` 1006〜1018 行目）
    - **問い 61（ページが替わった時のフォーカス）:** (a) フォーカスが FlipView の中にあれば新しいページへ動かし、外にあれば動かさない（WinUI の `FlipView_Partial.cpp` 1625〜1729 行目）。(b) 動かさない
    - **問い 62（今のキーが項目から消えた時）:** (a) 箱の位置のページ（消えた項目の次の項目）を今のページにしてキーを書く。項目が無い時はキーを変えない。TabStrip が選んだタブの項目が消えた時に次のタブを選ぶのと同じ向きである。(b) 最初のページにする
    - **問い 63（端のキー）:** (a) 端でもキーを受けて動かない（WinUI の `FlipViewItem_Partial.cpp` 125〜236 行目は、端でも Handled にする）。(b) 端では受けずに祖先へ渡す（OverflowList の形）
    - **問い 64（端のボタン）:** (a) 無効にして場所に残す（Fluent v9 の `react-carousel/library/src/components/CarouselButton/useCarouselButton.tsx` 114〜116 行目。決めた形の `FlipButtonLook.IsEnabled` も無効を前提にしている）。(b) WinUI のように畳む（`FlipView_Partial.cpp` 1220〜1300 行目）
    - **問い 65（ボタンを見せる時）:** (a) マウスかペンが箱の上にある時と、キーボードでフォーカスが中に入った時。タッチでは見せない（WinUI の `FlipView_Partial.cpp` 752〜778 行目はタッチで隠し、1462〜1472 行目はキーボードのフォーカスで見せる）。WinUI の 3 秒で消える時計（`FlipView_Partial.h` 13 行目、`FlipView_Partial.cpp` 1834〜1928 行目）は入れない。消えるとボタンが a11y の木から消え、読み上げの利用者が届かなくなるからである。(b) どのフォーカスでも見せる。(c) WinUI の 3 秒の時計も入れる。ボタンは箱の中の向きの両端に、交差の向きの真ん中に置き（WinUI の `FlipView_themeresources.xaml` 300〜303 行目）、見せない時は `Visibility.Hidden` で場所を残す。名前と Tooltip は `previousPageTooltip`・`nextPageTooltip` である
    - **問い 66（横の FlipView への縦のホイール）:** (a) WinUI のように、縦のホイールでもページをめくる（`FlipView_Partial.cpp` 651〜750 行目は `MouseWheelDelta` の向きだけを見て `MoveNext`・`MovePrevious` を呼び、FlipView の向きを見ない）。横のホイールの無いマウスでもめくれる。(b) 今の Core の規則のまま、横だけの箱には Shift か横のホイールだけが効く（Flutter の `Scrollable` も軸の量だけを使う、`widgets/scrollable.dart` の `_pointerSignalEventDelta`）。(a) に決まったので、PR #1493 で入れた。スナップする箱のうち横だけにスクロールする箱が、内部の `SnapPoints.WheelAcross` を立てると、横の量の無いホイールを横の量として受ける。次の境目へ動き、同じ向きの 200 ms の間は動かず、範囲の端では外の箱へ渡す（WinUI も端で動かなかったホイールを Handled にしない）。Shift を押した縦のホイールと同じ道である
    - **問い 67（番号への移動が止める流す動き）:** (a) `ScrollToIndex` を通るすべての移動（アプリの呼び出し、`FocusIndex`、行を見せる `RevealRow`、回る一覧が待たせた移動のやり直し）で、その箱の流す動きとばねを止める（§3.4.1「スナップ」。Flutter の `jumpTo` は、どこから呼ばれても動いている動きを終える、`widgets/scroll_position_with_single_context.dart` 197〜206 行目）。(b) アプリの呼び出しだけで止める。(b) では FlipView のキーが `FocusIndex` を通るので、ばねの間のキーが引き戻される
    - **問い 68（名前）:** 動作は `flipview::Previous`・`Next`・`First`・`Last`、キーの文脈は `FlipView` とする（§7 の表）
    - 打って探す文字（`TextOf`）は、3 巡目の 15 の (c)（ListBox・表・FlipView では任意）のとおり options に置き、ListBox と同じ規則で探す。決めた形の API には書き落としていたので、ここで足した
- **列で階層を見せる一覧（1 巡目の 19 で決定）:** ツリーと同じく子を返す関数と「子を持つか」の述語で受け、状態は選んだ道筋のキーの列（`Signal<IReadOnlyList<TKey>>`）である。列ごとに 1 つの `VirtualFor` を使い、列を横に並べ、新しい列が出たら横にスクロールして見せる。Left・Right で列を移る。a11y はツリー全体を Tree・TreeItem（Level 付き）にする。横にスクロールする箱は子を切り抜かず、左の外に出た列の項目も UIA に出る。外にあることは項目の「画面外」の状態で伝える（§4.4.1「列で階層を見せる一覧の箱も子を切り抜かない」、Issue #1434）。Qt の `QColumnView` の形である（比べた 4 つの本体には無い）。外が横、各列が縦の箱なので、斜めのホイールは軸ごとに渡す（2 巡目の 8）
  - **実装の 9 つ目が問うた 8 つ（問い 44〜51、Issue #1323）:** 2026-12-13 にオーナーがすべて推奨のとおりに決めた（[Issue #1323 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1323#issuecomment-7665942536)）。上流は Qt 6.8.0 の `src/widgets/itemviews/qcolumnview.cpp` と AccessKit v0.25.1 で読んだ
    - **列の間のキー（問い 44）:** Left は前の列の親へ動き、道筋の最後のキーを外す。Right は子を持つ節で次の列の最初の子へ動いて道筋に足し、子の無い節では何もしない。Qt の `moveCursor` は子の無い節の Right で次の兄弟へ動く（346〜355 行目）が、下矢印と同じことを別のキーに持たせるので退けた。列の中の上下・Home・End・PageUp・PageDown は動いて選び、道筋をその列までとその節にする
    - **プレビュー（問い 45）:** `ColumnViewOptions<T>.Preview` で、子の無い節が道筋の最後にある時、その要素を右の列に出す。Qt の `setPreviewWidget`（806〜850 行目）と同じ機能である。options は `T` を持つ型になる
    - **列をまたぐ a11y の入れ子（問い 46）:** Core に、箱の a11y の節を、ノードの木の親でなく指したノードの子として出す口（`AccessibleOwner`、ARIA の `aria-owns` の形）を足し、道筋の行は作る範囲の外でも作ったままにする。AccessKit の節の子は木の作り手が決める id の並びである（`accesskit/src/lib.rs` 2028 行目）。合成の木（フォーカスを持つ行が a11y の木に無い）と、列ごとの List（列の間のつながりが読めない）は退けた。この口は実装の 9 つ目の続きの PR で入れた（Issue #1445）。2 つ目からの列の箱は、前の列で道筋にある項目の行を持ち主にする。持ち主の節は、自分の子の後に持った節を子に持ち、持った一覧の項目の数（SizeOfSet）を持つ。Tree の節は根の列の項目の数を持つ。道筋の行は、`VirtualOptions.KeptIndex` で、作る範囲の外でも作ったままにする（`VirtualBlock.cs`。並べず、a11y の木にだけ出る）。持った節の位置は、描く所（持ち主の節から測ったウィンドウの上の位置）にする。持ち主が木に無い時（隠れた、外した、一覧が持たない行、役が無いか子を持たない役、持った節の中、持ち主の輪）は、ノードの木の親の下に戻る。持ち主が替わった節は、id を保つ。入れ子にするリスト（`VirtualOptions.AccessibleParent`）の行に付けた持ち主は、行と、その下の項目を、まとめて持ち主の下へ移す（オーナーの決定、2026-12-23）。これは Issue #1749 で作る。それまでは持ち主を使わず、行はリストが決めた所に置く: 行だけを移すと、下の項目の親が無くなる。Avalonia も、`GetChildrenCore` が返した peer を、自分の子として親を付け替える（`.repos/avalonia12` の `src/Avalonia.Controls/Automation/Peers/ControlAutomationPeer.cs` 62〜78 行目と 203〜207 行目）。AccessKit の `Owns`（`accesskit/src/lib.rs` 2058〜2063 行目）は、consumer と adapter のどこからも読まれないので、作り手が子の並びに入れる
    - **つながらない道筋（問い 47）:** つながる所までを見せ、道筋のシグナルをその長さに書き直す。列の項目から道筋の節が消えた時も同じである。Qt の `closeColumns` も根から届かない道筋を受けない（576〜579 行目）
    - **列の幅（問い 48）:** 列の右の端のつまみ（列の中の幅 6 論理画素、見た目は持たず a11y の節にしない）をドラッグして、その列の幅を変える。幅は深さごとに一覧が持ち、最小は 100 論理画素である。Qt の `resizeGripsVisible`（105〜110 行目）と `initializeColumn` の最小 100（770 行目）と同じである。キーボードの手段は持たない
    - **Tab と打って探す範囲（問い 49）:** Tab は一覧全体で 1 回止まる。止まる列は、最後にフォーカスのあった列、無ければ道筋の最後の節の列（道筋が空なら最初の列）である。打って探すのはフォーカスのある列の項目だけ。キーの文脈は `ListBox columnview` である
    - **測る場面（問い 50）:** `XylemUI.E2E` の `columnview` の場面で測り、記録は `docs/benchmarks/b4i-columnview.md` に書く（下の「測ること」）
    - **割り当ての例外（問い 51）:** 列の中の矢印・Left・Right は、アプリの道筋を新しい一覧に書き換えるので、配列を 1 つ割り当てる（長さ k の道筋で `TKey` の k 個）。`perf` の規則の例外で、Issue #1323 に書いた。行 NS1 の戻るキー（Issue #1325）と同じ扱いである
  - **実装の 9 つ目で書いた形（提案。オーナーの決定ではない）:** (1) 列は `SelectionMode.Single` の一覧で、選んだ行が道筋の節である。(2) 列の同一性は（深さ、親のキー）で、道筋が変わっても同じ親の列は作り直さない。プレビューの列は（深さ、節のキー）である。(3) 子の並びは、節が道筋にある間 `children` から受けたものを読み続ける。(4) 新しい列が箱の外に出たら、箱を横にスクロールして最後の列を見せる。(5) 支援技術の Expand はその節を選び、Collapse はその節から先の道筋を切る
- **GridView（1 巡目の 1、行 P02e2 の後の巡で G1〜G9 を決定）:** 行 P02e2 のタイルの格子（§3.4「タイルの格子」、`VirtualOptions.Tiles`）の上に作る ListBox である。下の「段」は、§3.4 と同じく、タイルが並ぶ一筋（縦の格子では横の一段、横の格子では縦の一列）を指す。G1〜G4 は [Issue #1095 のコメント 7900344140](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7900344140)、G5〜G9 は [Issue #1095 のコメント 7900436737](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7900436737) で、2026-12-21 にオーナーが決めた。どの問いも、オーナーがセッションの中で尋ねられ、推奨の案を選んだ。上流は、WinUI を microsoft-ui-xaml の `3f2cbed9`、GTK を 4.18.6、Avalonia を 12.1.4 で読んだ
  - **形（PR #1505 の提案 10 で決定、[PR #1505 のコメント 7900628109](https://github.com/YUKIKEDA/XylemUI/pull/1505#issuecomment-7900628109)）:** ListBox と同じ 4 つの overload（項目の Signal とキー、`ListSignal`、それぞれのグループのある形）に、`TileLayout tiles` の引数を足す。設定は `ListBoxOptions<T, TKey>` をそのまま受け、タイルを作る関数も `Func<ListRowLook<T>, Element>` である。見た目はアプリが渡す: タイルはこの関数、グループの見出しはグループのある overload の `groupHeader`、囲みの四角は `ListBoxOptions.RubberBandLook` である。選択は、ほかの部品と同じ 1 つの `SelectionModel<TKey>` で、4 つのモード、`SelectionRequired`、押した時と離した時の選び方、右押し、Tab、打って探す、開く動作、消えたキーは ListBox と同じである
  - **役（G1 で決定）:** ListBox と ListBoxItem にする（UIA の List と ListItem、Selection のパターン）。位置と数は ListBox と同じで、項目の番号と項目の数である。WinUI の GridView の peer は List（`dxaml/xcp/dxaml/lib/GridViewAutomationPeer_Partial.cpp` 66〜68 行目）、項目は ListItem（`ListViewBaseItemAutomationPeer_Partial.cpp` 13 行目）、ItemsView も List（`controls/dev/ItemsView/ItemsViewAutomationPeer.cpp` 36〜38 行目）である。Avalonia の `ItemsControlAutomationPeer` も List（`Automation/Peers/ItemsControlAutomationPeer.cs` 42 行目）である。GTK は Grid と GridCell にする（`gtkgridview.c` 1224・317〜319 行目）。同梱の AccessKit の Windows の adapter は Grid を UIA の DataGrid にし（`adapters/windows/src/node.rs` 146 行目）、Grid のパターンを持たない。Selection の選ばれた項目も空になる（`docs/design-decisions.md` の見本の格子と同じ）。段の中の数は窓の幅で変わるので、行と列の番号には意味が無い（TabOverview の格子と同じ）
  - **グループがある時の位置と数（G8 で決定）:** グループの中で数え、グループを名前のある Group にする（ListBox と同じ。下の「グループの見出し」）。見出しはタイルの格子の段を占める項目（§3.4 の `FullLine`）で、上に残す
  - **段の端での左右（G2 で決定）:** 段に沿った矢印（縦の格子では左右、横の格子では上下）は、前と次の項目へ動く（番号の ±1）。段の端では、次の段の始めか前の段の終わりへ進む。WinUI の ItemsWrapGrid（`dxaml/xcp/components/moco/lib/WrappingLayoutStrategyImpl.cpp` 490〜494 行目）と ItemsView（`controls/dev/ItemsView/ItemsViewInteractions.cpp` 300〜326・1053〜1064 行目）、GTK（`gtkgridview.c` 537〜549 行目）、Avalonia の `WrapPanel`（`WrapPanel.cs` 168〜173 行目）と同じである。並びの最初と最後では止まる（ListBox と同じく端で回らない）
  - **段をまたぐ矢印と、欠けた最後の段（G3 で決定）:** 段をまたぐ矢印（縦の格子では上下、横の格子では左右）は、段の中の数だけ動く。下の段の同じ位置に項目が無い時（最後の欠けた段）は、最後の項目へ動く。GTK と同じである（`gtkgridview.c` 513〜534 行目）。WinUI の ItemsView は、下の項目のうち近いものを幾何で選ぶ（`ItemsViewInteractions.cpp` 150〜240 行目）。古い ItemsWrapGrid は動かない（`WrappingLayoutStrategyImpl.cpp` 500〜504 行目）。最初の段で上、最後の段で下を押した時は動かない
  - **選べない項目のある段（実装の 12 番目の問い 1 で決定、[Issue #1095 のコメント 7906488679](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7906488679)）:** 段をまたぐ矢印は、次の段の選べる項目のうち、段の中の位置が覚えた位置に最も近いものへ動く。次の段に選べる項目が 1 つも無い時だけ、その先の段へ進む。段の中の項目は動く向きに読み、近さが同じなら先に読んだものを採る。段を占める項目（グループの見出しでないもの）は、どの位置からも近さ 0 である。WinUI の ItemsView と同じである（`controls/dev/ItemsView/ItemsViewInteractions.cpp` 156〜245 行目）。オーナーは、同じ位置の項目だけを見て、選べなければその先の段へ進む案（推奨）でなく、この案を選んだ
  - **グループの欠けた段（実装の 12 番目の問い 2 で決定、同じコメント）:** グループがある時、次の段がグループの最後の欠けた段なら、最後の段と同じく、その段の最後の項目へ動く。見出しは飛ばす（上の「グループの見出し」）。オーナーは推奨の案を選んだ
  - **列の記憶（段の中の位置。G5 で決定）:** 段をまたいで動く間は、始めの段の中の位置を覚え、欠けた段を通った後も、その位置へ戻る。段に沿った矢印（Ctrl・Shift と組んだものも）、Home・End、クリックで、覚えた位置を捨てる。WinUI の ItemsView の `keyboardNavigationReferenceOffset` と同じである（`ItemsViewInteractions.cpp` 332〜450 行目。段に沿った矢印で捨てるのは 1060 行目）。ほかのキー（Space、Ctrl+A、Enter、Alt と矢印）では、覚えた位置を保つ（実装の 12 番目の作者の細部 1 で決定、[Issue #1095 のコメント 7908694696](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7908694696)）。覚えた位置は、覚えた時にフォーカスのあった項目のキーと組で持ち、フォーカスがほかの手段（打って探す、アプリの `FocusIndex` など）でほかの項目へ移った時と、フォーカスが一覧の外へ出た時に捨てる（同じコメントの細部 2 で決定）。外へ出て同じ項目へ戻っても、覚えた位置は戻らない
  - **Home・End・PageUp・PageDown（G6 で決定）:** Home と End は、最初と最後の項目へ動く（ListBox と同じ。WinUI の ItemsView、`ItemsViewInteractions.cpp` 1008〜1040 行目。GTK の `gtklistbase.c` 1368〜1370 行目）。PageUp と PageDown は、見えている段の数だけ、段の中の位置を保って動く。動く先の段は、フォーカスのある段の位置から見える長さ（縦の格子は高さ、横の格子は幅）だけ離れた位置の段で、その段の中では段をまたぐ矢印と同じく最も近い項目を選ぶ。並びの端を越える時は最初か最後の段で止まり、動く先が今の項目なら動かない（同じコメントの細部 3 で決定）
  - **キーの文脈と動作（G7 で決定）:** 新しい文脈 `GridView` と `GridView horizontal` を持つ。段に沿った動きは今の `list::SelectPrevious`・`SelectNext` を使い、段をまたぐ動きの `list::SelectAbove`・`SelectBelow` を足す。どちらも値 `Extend`・`Keep` を持ち、キーマップの行が値を決める（上の「一覧のキーの動作」）。`SelectAbove` と `SelectBelow` は、横の格子では左と右の段へ動く。見本から選ぶで `swatch::SelectUp`・`SelectDown` を足したのと同じ規則で、1 つの文脈では 1 つの矢印が 1 つの意味しか持たない
  - **囲んで選ぶ（G9 で決定）:** 囲みの四角と重なるタイルを選ぶ。作っていないタイルも、段のキャッシュと段の中の位置から数えて含める。WinUI の GridView と、GTK の `enable-rubberband`（`gtkgridview.c` 55〜56 行目）と同じである。四角が端に来た時の自動のスクロールは ListBox と同じである
  - **並べ替え（G4 で決定）:** 実装の 12 番目の PR に入れる。ListBox と同じく、部品は並べ替えず `OnMove` の要求を出す。WinUI の GridView は ListViewBase で並べ替える（`dxaml/xcp/dxaml/lib/ListViewBase_Partial_Reorder.cpp` 1180〜1191 行目）。キーで動かす時は、Alt と段に沿った矢印で 1 つ前と後ろへ動かす（`list::MovePrevious`・`MoveNext`）。Alt と段をまたぐ矢印は、段の中の数だけ動かす `list::MoveAbove`・`MoveBelow` で、フォーカスの動く先へ項目も動く（PR #1505 の提案 11 で決定、[PR #1505 のコメント 7900628109](https://github.com/YUKIKEDA/XylemUI/pull/1505#issuecomment-7900628109)）。この点は WinUI と違う。WinUI は Alt+Shift と 4 つの矢印のどれでも、番号を 1 つだけ動かす（`ListViewBaseItem_Partial.cpp` 2095〜2129 行目）
    - **動かす量（実装の 12 番目の作者の提案 1 で決定、[Issue #1095 のコメント 7906488679](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7906488679)）:** `MoveAbove`・`MoveBelow` は、選んだ項目の塊を、段をまたぐ矢印でフォーカスが動く番号の差だけずらす要求を出す。差は、段をまたぐ矢印と同じく覚えた位置から数え、覚えた位置は動かした項目とともに残る（覚えた位置が無ければ、その項目の位置を覚える）。欠けた最後の段では、その差は段の中の数より小さい。行き先を探す時は、選べない項目も数える（並べ替えは選べるかどうかに関わらない）
    - **ドラッグの置き場所（同じコメントの作者の提案 2 で決定）:** 置く場所は、ポインターの下のタイルの、段に沿った向きの前半か後半かで決める（前半ならそのタイルの前、後半なら後ろ）。段の最後のタイルより先は、その段の終わりである。段を占める項目の上では、ListBox と同じく段をまたぐ向きの前半か後半で決める。間のタイルは、隣のタイルの場所へ 2 次元でずれて見せる（段の端のタイルは前か次の段の端へ移る）。ドラッグの間に項目が変わった時は、ListBox と同じく、layout の後にポインターの最後の位置から決め直す（Issue #1568）
    - グループのある GridView は、ListBox のグループの一覧と同じく並べ替えない（3 巡目の 16）
  - **形の細部（同じコメントの細部 4・5 で決定）:** `tiles` の引数は、各 overload の `options` の前に置く。グループのある形は、見出しを段を占める項目にするため、アプリが `TileLayout.FullLine` に渡した関数を見出しの判定で置き換える
  - **揃えた段（行 P02e4）:** `TileLayout` の代わりに `LineLayout`（§3.4「揃えた段のタイル」）を受ける GridView と、その段をまたぐ矢印は、§3.4 の同じ項にある（PR #1555 の提案 12 で決定、[PR #1555 のコメント 7947720455](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947720455)。PageUp・PageDown、画面の外へ流れたフォーカス、囲んで選ぶ、並べ替えの途中は PR #1555 の問い C〜F で決定、[PR #1555 のコメント 7947681175](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947681175)）
- **グループの見出し（2 巡目の 9 で決定）:** ListBox と GridView は、項目からグループのキーを返す関数と、見出しを描く関数を受ける。見出しは平らにした並びの中の、フォーカスを取らず選べない行で、キーの移動と選択と「全部選ぶ」は見出しを飛ばす。見出しはスクロールしても上に残ることを既定にし、`StickyGroupHeaders` で切れる（Core の上に残す口）。a11y では、グループを名前付きの Group にして中の項目を入れ子にし、項目の位置と数はグループの中で数える。位置は項目の節に、グループの件数は Group の節に書く（§4.4.1「数は入れ物に」。UIA は項目の数を、数を持つ最も近い祖先から読む）。位置と数は `AccessiblePlace`・`AccessibleCount` で渡し、一覧は位置の記録を作らない。そのため、どのグループの大きさでもキーの 1 歩は割り当てない（行 B13、Issue #1229）。WinUI の ListView は上に残すのが既定で（`AreStickyGroupHeadersEnabled`、`dxaml/xcp/components/DependencyObject/DependencyProperty.cpp` 368〜372 行目）、グループは UIA の Group になる（`GroupItemAutomationPeer_Partial.cpp` 182・188〜190 行目）。表の行のグループは行 DG1 である
- **PropertyGrid（10 巡目、2 巡目の 13 で決定）:** アプリが渡す記述の一覧（名前、分類、説明、`Func<Element>` の編集の部品）で作り、リフレクションは使わない。分類ごとに見出しを出し（上のグループの見出しと同じ部品）、分類と項目の順はアプリが渡す順にする。上に検索の欄を置き、打った語を名前・説明・分類の語の前方一致で比べ（打って探すと同じ比べ方）、合わない項目と空になった分類を隠す。記述に `Reset` があれば、項目に「既定に戻す」ボタンを出す。zed の設定の画面と同じ 3 つの機能である（`settings_ui/src/settings_ui.rs` 1088・1202〜1203・2443〜2452・1440〜1448 行目）。名前の順への並べ替えと入れ子の項目は持たない
  - 実装の 11 番目（PR #1496）で、下の 8 項を作者の提案で入れ、2026-12-21 にオーナーが PR の問い 1〜8 で推奨のとおりに決定した（[PR #1496 のコメント 7897228475](https://github.com/YUKIKEDA/XylemUI/pull/1496#issuecomment-7897228475)）。「既定に戻す」ボタンを作る条件は問い 13 で決めた（6 の後ろ）
    1. フォーカスの形: 行はフォーカスを取らず、一覧は Tab の止まりを持たない。Tab は、編集の部品と「既定に戻す」ボタンを項目の順にたどり、作られていない行は Core が作る（§3.4.2）。一覧は矢印・Home・End・Space を受けず、祖先へ渡す。zed の設定の画面（`settings_ui.rs` 4033〜4118 行目。Tab で次の項目を作ってフォーカスを置く）と、Toolkit の SettingsCard（`SettingsCard.xaml` 129 行目の `IsTabStop` False）と同じである。行がフォーカスを取り矢印で動く WinForms の PropertyGrid の形は採らない。そのため、上の「測ること」の 1（矢印）は PropertyGrid には当たらない。分類の見出しは上に残さない（下の「PropertyGrid の値」、決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)））ので、4（上に残る見出し）も当たらない
    2. a11y の役: 一覧は List、分類は見出しで名前を付けた Group、項目は ListItem で、位置と数は分類の中で数える（上のグループの一覧と同じ）。編集の部品は名前が名前（labelled-by）、説明が説明（described-by）である。検索の欄は SearchBox で、名前は `searchFieldLabel` である
    3. 検索の比べ方: 打った文字列を空白で語に分け、どの語も、名前・説明・分類のどれかの語の先頭に合う項目を出す（Ordinal で大文字小文字を無視）。項目の語は、文字・数字・結合記号の続きである。zed の `settings_ui.rs` 2340〜2349 行目（全部の語が合う）と 2400〜2410 行目（`split_into_words`、英数字でない文字で分ける）の形である。空白で語を分けない日本語の文は 1 つの長い語になり、文の途中の語には合わない（「大きさ」は「フォントの大きさ」に合わない）。ロケールに合わせた比べ方は行 CL1 である
    4. 検索の欄は名前だけを持ち、Placeholder を出さない（名前と Placeholder が同じ文で、読み上げが 2 度になるため）。Flutter の `SearchDelegate` は同じ文を `hintText` に出す（`material/search.dart` 649 行目）
    5. 合う項目が無い間だけ、一覧の上に `noResultsFound` の文を出す。文は Polite の live の領域で、出た時に読み上げる。Flutter は同じ鍵を、Autocomplete の候補が無くなった時の読み上げに使う（`widgets_en.arb` 16 行目）。zed は「No Results」を出すが、読み上げの印は無い（`settings_ui.rs` 3568〜3578 行目）
    6. 「既定に戻す」ボタンは名前の直後に置き（zed の `settings_ui.rs` 1430〜1448 行目）、Tab の順は編集の部品の前になる。名前と Tooltip は `resetToDefaultLabel` である。押して値が既定に戻りボタンが隠れる時、ボタンにあったフォーカスは同じ行の編集の部品へ移す。Primitives のボタンは見た目を持たず、印はテーマが付ける（実装の 13 番目。問い 12）。ボタンは項目が `Reset` を持つ間だけ作る（問い 13）。`Reset` を持たない項目の行にボタンのノードは無く、後から `Reset` を持った項目はその時に作り、`Reset` を失った項目はボタンを隠してフォーカスを編集の部品へ移してから捨てる。作って隠しておく形は、`Reset` を持たない項目の 1 行に 4,616 B 多かった（NativeAOT）（`docs/benchmarks/b4k-property-grid.md`）
    7. 編集の部品は、行を作る時の項目の `Editor` で 1 度だけ作る。同じキーの項目が変わると、名前・説明・ボタンは新しい項目に従い、編集の部品は作り直さない（入力の途中のフォーカスと状態を保つ）
    8. `ListSignal` を受ける overload を持つ（上の問い 12）。何も打っていない間の差し替えは、変わった行の数に比例する。検索で隠れた項目がある間は、項目の数に比例する。表示する項目は自分の `ListSignal` に持ち、検索の語が変わっても合う項目が同じなら何も書かない（割り当て 0）
- **設定の行（10 巡目、2 巡目の 14 で決定）:** テーマだけに置く。題と説明を左、部品を右に置き、題が部品の名前になる（`Label` の相手）。行を名前付きの Group にしない（zed の `settings_ui.rs` 1408〜1428 行目）。行の幅がテーマの閾値（写す元の SettingsCard は 476 論理画素）より狭い時は、部品を題の下へ折り返す。押せる行（行そのものが Button で、名前は題、説明は説明。右に矢印の印）と、子の行を開く行（行 B3 の Expander の見出しに題と部品を置き、中に設定の行を並べる）もテーマに置く。Toolkit の SettingsCard（`SettingsCard/SettingsCard.xaml` 110〜111・313〜343 行目）と SettingsExpander（`SettingsExpander/SettingsExpander.xaml` 77〜113 行目）の形で、SettingsCard の Group の役は付けない
  - 実装の 11 番目で、Theme.Fluent に `Fluent.SettingsCard` と `Fluent.SettingsExpander` を入れた。形は下の API のとおりで、名前は Toolkit の 2 つの部品の名前である（PR #1496 の問い 9 でオーナーが決定、[PR #1496 のコメント 7897228475](https://github.com/YUKIKEDA/XylemUI/pull/1496#issuecomment-7897228475)）。次の 4 項のうち、1 は問い 11、3 は問い 10 でオーナーが推奨のとおりに決めた。2 と 4 は、2026-12-21 にオーナーが Toolkit の値を写すと決めた（[PR #1496 のコメント 7898129145](https://github.com/YUKIKEDA/XylemUI/pull/1496#issuecomment-7898129145)）
    1. 押せる行は `SettingsCardOptions.OnClick` を持つ行で、行そのものが Button（名前は題、説明は説明）になり、右に `ChevronRight12Regular` を 13 で出す（`SettingsCard.cs` 73 行目の E974、`SettingsCard.xaml` 107〜108 行目）。中の部品は自分の押下とキーを受ける。子の行を開く行の見出しも同じで、見出しの部品を押しても子の行は開かない
    2. 大きさは SettingsCard と SettingsExpander の値を写す（`SettingsCard.xaml` 98〜110 行目と 124・411 行目: 余白 16、高さ 68 以上、幅 148 以上、枠 1、角 4、説明は Caption1、題の後ろ 24、折り返した部品は 8 下、閾値 476。`SettingsExpander.xaml` 15〜19・30 行目: 子の行は上だけの枠、余白 58・8・44・8（押せる子の行は右 16）、高さ 52 以上、子の行の箱は余白なしで高さ 16 以上）。見出しは行 B3 の Expander の見出しの形（左の余白 16、矢印のボタン 32）に、SettingsCard の右の余白 4 と上下の余白 16 を足す
    3. 色は SettingsCard の WinUI の資源を、行 B3 の Expander と同じ対応で Fluent 2 のトークンへ写す: 地は `colorNeutralCardBackground`、ポインタの下は `colorNeutralCardBackgroundHover`（`ControlFillColorSecondary`）、押した時は `colorNeutralCardBackgroundPressed`（`ControlFillColorTertiary`）、枠は `colorNeutralStroke2`、題は `colorNeutralForeground1`（押した時は `colorNeutralForeground2`）、説明は `colorNeutralForeground2`（`TextFillColorSecondary`）。ハイコントラストは ButtonFace・ButtonText・Highlight・HighlightText（`SettingsCard.xaml` 68〜96 行目）を、Expander と同じトークンから読む。使えない行は、題・説明・矢印を `colorNeutralForegroundDisabled`（`TextFillColorDisabled`。ハイコントラストは GrayText）で描き、地と枠は変えない（`SettingsCard.xaml` 268〜295 行目。使えない時の地と枠の資源は 17・18・35・36 行目にあるが、どの状態も使わない）。題の色は行に付け、文字の葉の自分の色にしない。自分の色は状態の色より先なので、使えない時と、ポインタの下と押した時の題の色が届かなくなる（Issue #1095）。上の「テーマ」の値の表と golden は実装の 13 番目で書き、その時に見直す
    4. 折り返しは行の幅（`LayoutSizeState`）で決め、476 未満（`SettingsCard.xaml` 110 行目の `SettingsCardWrapThreshold`）で部品を題の下の左に置く。Toolkit の 286 未満の段（111 行目の `SettingsCardWrapNoIconThreshold`、313〜342 行目の `RightWrappedNoIcon`）も部品を題の下に置いたまま、題の前の印を隠す段で、印を持たない XylemUI の行には無い。折り返さない時は、題と説明の列が、basis 0 から部品の残りの幅を取り、部品は自分の幅を保つ（`ThemeLayout.Share(text, 1)`）。Toolkit は列を Auto・*・Auto・Auto に分け（`SettingsCard.xaml` 199〜205 行目）、部品を Auto の列に置く（452〜454 行目）ので、長い説明は折り返し、部品は縮まない。basis を中身の幅にすると、行に入りきらない説明の横で部品も縮む（Issue #1584）
- **a11y の役と状態:**

  | 部品 | 役 | 状態・関係 |
  | --- | --- | --- |
  | ListBox（モードが None 以外）、GridView | ListBox（UIA の List と Selection のパターン） | Multiselectable（Multiple と Extended）、向き（`SelectionRequired` でも `Required` は付けない。Issue #1447 の決定）。項目の数は並びの節（§4.4.1「仮想化した並び」） |
  | ListBox の行 | ListBoxItem | `Selectable` と選択、Disabled、`PositionInSet`・`SizeOfSet` |
  | モードが None の一覧 | List・ListItem で、Selection のパターンを出さない（1 巡目の 6。WinUI の ItemsView も None の時だけ Selection を出さない、`controls/dev/ItemsView/ItemsViewAutomationPeer.cpp` 22・36〜38 行目）。項目は `Selectable` を持たず、SelectionItem も出さない（Issue #1473、§4.4.1「選択できる状態」） | 位置と数 |
  | グループ | Group（名前は見出しから labelled-by） | 中の項目の位置と数はグループの中で数える（2 巡目の 9）。件数は Group の節に、位置は項目の節に書く（行 B13） |
  | ツリー、列で階層を見せる一覧 | Tree・TreeItem（入れ子。2 巡目の 11、1 巡目の 19） | 選択（ツリーはモードが None 以外の時だけ `Selectable`。列で階層を見せる一覧はいつも `Selectable`。§4.4.1「選択できる状態」）、Expanded、Level、兄弟の組の位置と数。チェックは CheckBox の Toggled（Mixed を含む） |
  | 表 | Table・Row・Cell・ColumnHeader（9 巡目） | 行と列の番号と数（行 AX4、1 巡目の 20）、行の選択（モードが None 以外の時だけ `Selectable`）。行の名前はセルの名前をつなぐ（下の「行の名前」） |
  | 列のあるツリー | TreeGrid・Row・Cell・ColumnHeader（1 巡目の 14） | 行に Level と Expanded |
  | FlipView | ListBox と ListBoxItem（2 巡目の 12） | 今のページが選ばれた項目。前と次のボタンは見せる時だけ Button |
  | チェックや切り替えの付いた行 | CheckBox か Switch（10 巡目） | Toggled |
  | PropertyGrid | List・Group・ListItem（実装の 11 番目。PR #1496 の問い 2 でオーナーが決定） | 分類は見出しで名前を付けた Group、項目の位置と数は分類の中で数える。編集の部品の名前は項目の名前、説明は項目の説明。検索の欄は SearchBox |
  | 押せる設定の行 | Button（2 巡目の 14） | 名前は題、説明は説明 |
  | 子の行を開く設定の行 | 行 B3 の Expander（実装の 11 番目。PR #1496 の問い 11 でオーナーが決定） | 見出しのボタンの名前は題、説明は説明。見出しの部品の名前も題 |

- **キー（決定。置き場所は KM2 の規則。範囲を広げる版は明示した動作にし、動作の中で今の Shift を読まない（10 巡目））:**

  | 部品 | キー | Single | Multiple | Extended | 決めた所 |
  | --- | --- | --- | --- | --- | --- |
  | ListBox・表 | 上下（横の一覧は左右） | 動いて選ぶ | フォーカスだけ | 動いてその行だけを選ぶ | 10 巡目、2 巡目の 2 |
  | 同じ | Ctrl+上下 | フォーカスだけ | フォーカスだけ | フォーカスだけ | 10 巡目 |
  | 同じ | Shift+上下・Home・End・PageUp・PageDown | 受けない | 起点からの範囲を足す | 起点からの範囲に置き換える | 2 巡目の 2 |
  | 同じ | Ctrl+Shift+上下・Home・End | 受けない | 起点からの範囲を足す | 起点からの範囲を足す | 2 巡目の 2 |
  | 同じ | Space | 選ぶ | 切り替える | その行だけを選ぶ | 2 巡目の 2 |
  | 同じ | Ctrl+Space | 外せる時は外す（1 巡目の 5） | 切り替える | 切り替える | 2 巡目の 2 |
  | 同じ | Shift+Space | 受けない | 起点からの範囲を足す | 起点からの範囲に置き換える | 2 巡目の 2 |
  | 同じ | Ctrl+A | 受けない | 全部を選ぶ | 全部を選ぶ | 2 巡目の 2 |

  - 修飾キーの無い Home・End・PageUp・PageDown は、上下と同じく動く（PageUp・PageDown は画面の高さで動く、10 巡目）。端では回らない（WinUI の ItemsView と Avalonia の既定、2 巡目の 2）。Ctrl+A は全部が選ばれていても全部を外さない（WinUI の `ItemsViewInteractions.cpp` 35〜49 行目、Avalonia の `ListBox.cs` 149〜153 行目）
  - これは APG の Listbox の「別の形」で、WinUI の ItemsView の Extended（`controls/dev/ItemsView/ExtendedSelector.cpp` 23〜82 行目）と同じである。Extended のマウスの動き（押すと置き換え、Ctrl で切り替え）とキーが同じ規則になる
  - 打って探すのは Select の規則（1 秒、前方一致、Ordinal で大文字小文字を無視、次の項目から、端で回る。打った文字は固定のバッファに持つ）である（10 巡目）。ロケールに合わせた比べ方は行 CL1 である
  - Enter は開く動作（モードが None 以外）、ダブルクリックも同じである（1 巡目の 7）。モードが None の一覧はクリック・Enter・Space で開く
  - Alt+Up・Alt+Down（横の一覧は Alt+Left・Alt+Right）は並べ替えの要求で、動作は `list::MovePrevious`・`list::MoveNext` である（10 巡目、1 巡目の 11、実装の 5 つ目の問い 32）。`OnMove` の無い一覧とグループの一覧は受けずに祖先へ渡す
  - **Esc は受けない（2 巡目の 3）:** 一覧は Esc を受けず、ダイアログやポップアップへ渡す。WinUI の ItemsView と ListView、Avalonia の ListBox も Escape を扱わない。Extended では修飾キーの無い矢印 1 回で選択が 1 つに戻る

  | 部品 | キー | 文脈 | すること | 決めた所 |
  | --- | --- | --- | --- | --- |
  | ツリー、列のあるツリー | 右（閉じた節） | `ListBox tree`（ツリー。列のあるツリーの行も同じ文脈で、根は `Table`、見出しは `TableHeader` の文脈。実装の 8 つ目の問い 1 で決定） | 開く（`tree::Expand`） | 2 巡目の 4・5、実装の 6 つ目の問い 40 |
  | 同じ | 右（開いた節） | 同じ | 最初の子へ動く（`tree::Expand`） | 同じ |
  | 同じ | 左（開いた節） | 同じ | 閉じる（`tree::Collapse`） | 同じ |
  | 同じ | 左（それ以外） | 同じ | 親へ動く（`tree::Collapse`） | 同じ |
  | ツリー | `*`（打った文字で比べ、Shift だけを許す。テンキーの `*` も同じ） | `ListBox tree` | 同じ深さの兄弟をすべて開く（APG。`tree::ExpandSiblings`） | 2 巡目の 4、実装の 6 つ目の問い 40 |
  | チェックのあるツリー | Space | `ListBox tree` | フォーカスのある行のチェックを切り替える。Ctrl+Space と Shift+Space は上の一覧の表のとおり選ぶ（Shift+Space は一覧の表から引き継いだもの） | 実装の 6 つ目の問い 39 |
  | ツリー | 既定のキー無し | — | 部分木を開く `tree::ExpandSubtree`、全部を閉じる `tree::CollapseAll` | 2 巡目の 4 |
  | 平らな表 | 左右 | — | 受けずに祖先へ渡す（文脈 `Window` の `scroll::LineLeft`・`LineRight` が表を横にスクロールする） | 2 巡目の 5 |
  | 表の見出しの行 | 左右・Home・End | `TableHeader` | 列の見出しの間を動く（`table::PreviousColumn`・`NextColumn`・`FirstColumn`・`LastColumn`） | 2 巡目の 6 |
  | 表の見出し | Shift+F10・アプリケーションキー | `TableHeader` | 列のメニューを開く（`ColumnMenu` のある時） | 2 巡目の 6、実装の 7 つ目の問い 11 |
  | 表の見出し | Alt+左右、Alt+Shift+左右 | `TableHeader` | 列の幅を `KeyboardStep` ずつ（Shift で 4 倍）狭める・広げる（`table::NarrowColumn`・`table::WidenColumn`） | 実装の 7 つ目の問い 10・12 |
  | 幅を変えるモードの見出し | 左右、Shift+左右、Enter、Esc | `TableHeader resizing` | `KeyboardStep` ずつ（Shift で 4 倍）変える、決める（`table::CommitResize`）、元の幅に戻す（`table::CancelResize`） | 2 巡目の 6、実装の 7 つ目の問い 12 |
  | FlipView | 左・上、右・下、PageUp・PageDown | FlipView | 前と次のページ。端で止まる。右から左では左右を入れ替える（行 P03b。それまでは右から左でも入れ替えない） | 2 巡目の 12 |
  | FlipView | Home・End | FlipView | 最初と最後のページ | 2 巡目の 12 |
  | 列で階層を見せる一覧 | 左右 | `ListBox columnview` | 前の列の親へ（`columnview::Parent`。道筋を切る）、次の列の最初の子へ（`columnview::Child`。子の無い節では何もしない） | 1 巡目の 19、実装の 9 つ目の問い 44・49 |
  | GridView | 段に沿った矢印（縦の格子は左右、横の格子は上下） | `GridView`、`GridView horizontal` | 前と次の項目へ。段の端では次の段と前の段へ進む。並びの端で止まる（`list::SelectPrevious`・`SelectNext`）。選び方は上の一覧の表のモードの列のとおり | G2・G7 |
  | 同じ | 段をまたぐ矢印（縦の格子は上下、横の格子は左右） | 同じ | 段の中の数だけ動く。欠けた最後の段（グループの欠けた段も）では最後の項目へ。選べない項目があれば次の段の最も近い選べる項目へ。始めの位置を覚える（`list::SelectAbove`・`SelectBelow`） | G3・G5・G7、実装の 12 番目の問い 1・2 |
  | 同じ | Home・End、PageUp・PageDown | 同じ | 最初と最後の項目へ。見えている段の数だけ、位置を保って動く | G6 |
  | 同じ | Shift・Ctrl・Ctrl+Shift と上のキー、Space、Ctrl+A、Enter | 同じ | 上の一覧の表と同じ（動作の値 `Extend`・`Keep`） | G7 |
  | 同じ | Alt と矢印 | 同じ | 並べ替えの要求。段に沿って 1 つ（`list::MovePrevious`・`MoveNext`）、段をまたいで段の中の数だけ（`list::MoveAbove`・`MoveBelow`） | G4、PR #1505 の提案 11 |
  | チェックや切り替えの付いた行 | Space | 行 | 切り替える | 10 巡目 |

  - ツリーの左右は右から左で入れ替える（行 P03b）。APG と WinUI の TreeView（`controls/dev/TreeView/TreeViewItem.cpp` 664〜710 行目）で同じ動きである。Avalonia のテンキーの `+`・`-`・`*`・`/` と Ctrl+左右（`TreeViewItem.cs` 232〜236・263〜271 行目）、zed の Ctrl+左右の全部を開け閉め（`assets/keymaps/default-windows.json` 991・993 行目）は既定に置かず、アプリがキーマップに行を足せば同じにできる
  - 列のあるツリーで、APG の Treegrid の行の形（左で親へ動かない）を採らないのは、APG のその文がセルにフォーカスを置く表の前提の上にあり、行だけにフォーカスを置く読むだけの表には Treeview の左右が合うからである（2 巡目の 5）
  - GridView のキー（2 次元の矢印、段の端で次の段へ進むこと）と a11y（ListBox）は、行 P02e2 の Grill の後の巡（G1〜G9）で決めた。上の「GridView」にある。GridView の左右は、右から左の書字ではほかの一覧と同じく行 P03b で入れ替える
- **文言（行 LC4 の辞書に足すことは決定、Issue #910。中身は 2 巡目の 6・12・13・15 で決定）:**

  | 鍵 | 英語 | 日本語 | 使う所 | 出典 |
  | --- | --- | --- | --- | --- |
  | `previousPageTooltip` | "Previous page" | 「前のページ」 | FlipView の前のボタンの名前と Tooltip | Flutter の `material_en.arb` 54 行目と `material_ja.arb` 11 行目（82 言語） |
  | `nextPageTooltip` | "Next page" | 「次のページ」 | FlipView の次のボタン | 同じ 59 行目と 12 行目 |
  | `searchFieldLabel` | "Search" | 「検索」 | PropertyGrid の検索の欄の名前 | Flutter の `material_en.arb` 437 行目（82 言語） |
  | `noResultsFound` | "No results found" | 「一致する検索結果はありません」 | PropertyGrid と TreeSelect で合う項目が無い時 | Flutter の `widgets_en.arb` 16 行目（82 言語）。日本語は `widgets_ja.arb` の訳（実装の 11 番目で直した。前は「結果が見つかりませんでした」と書いていた） |
  | `resetToDefaultLabel` | "Reset to default" | 「既定に戻す」 | PropertyGrid の項目のボタンの名前と Tooltip | 英語と日本語だけ（Flutter に同じ意味の文が無い） |
  | 列の幅を変更 | "Resize column" | 「列の幅を変更」 | 列のメニューの項目 | 英語と日本語だけ（`material_en.arb` に resize の語が無い） |
  | 列の幅を内容に合わせる | "Fit column to contents" | 「列の幅を内容に合わせる」 | 列のメニューの項目 | 英語と日本語だけ |
  | `tableCellSeparator` | ", " | 「、」 | 表の行の名前で、セルの文字の間に入れる文字（下の「行の名前」） | 英語と日本語だけ（Issue #1460 でオーナーが決定。Flutter の表は行に名前を付けない） |

  - 日本語の訳は、Flutter に鍵があるものは `material_ja.arb`・`widgets_ja.arb` の文をそのまま使う。上の表の日本語は、実装の PR がその文と突き合わせる
  - ツリーの開閉の印、選んだ数、空の一覧、並べ替えの独自の操作には文言を足さない（2 巡目の 15）。開閉と選んだ数は UIA の ExpandCollapse と Selection が伝え、空の一覧はアプリが中身を渡す。並べ替えの 6 つ（Flutter の `reorderItemUp` など、`widgets_en.arb` 2〜12 行目）は、独自の操作を足す時（行 P06 と行 P04 の後）に Flutter の訳と一緒に足す
- **テーマ:** 行 B3 と同じく、写す元のファイルと行をこの節の表に書いてから実装の 13 番目に入れ、ハイコントラストは §13.2 の 8 色で上書きする。写す元は部品ごとの WinUI である（実装の 13a の問い 2 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7947455628)）。ListBox の行は `ListViewItem`、GridView のタイルは `ItemContainer`、グループの見出しは `ListViewHeaderItem`、ツリーは `TreeViewItem`、表は `TableView`、FlipView は `FlipView_themeresources.xaml`、設定の行は Toolkit の SettingsCard と SettingsExpander である。表は部品の PR（13a〜13f）がその最初に書く。選んだ行は薄い地と左の短い棒で見せ、3 の太さの枠は GridView のタイルだけに付ける（問い 1）。木の 1 段の字下げは 16（問い 3）、囲んで選ぶ四角は `colorBrandStroke1` の枠と 20 % のブランドの塗りで、ハイコントラストでは枠だけにする（問い 4）
- **ListBox と GridView の値（実装の 13a。WinUI は `3f2cbed9`。LR は `controls/dev/CommonStyles/ListViewItem_themeresources.xaml`、LC は `dxaml/xcp/core/core/elements/ListViewBaseItemChrome.cpp`、LP は `dxaml/xcp/dxaml/lib/ListViewBaseItemPresenter_Partial.cpp`、IR と IX は `controls/dev/ItemContainer/` の `ItemContainer_themeresources.xaml` と `ItemContainer.xaml`、G は `dxaml/xcp/dxaml/themes/generic.xaml`）:**

  | 値 | 値の中身 |
  | --- | --- |
  | 行の高さ | 40 以上（LR 14 行目） |
  | 行の地 | 行の端から横 4・縦 2 の内側（LC 79 行目、4002〜4013 行目）、角 4（LR 58 行目） |
  | 行の中身 | 行の始まりから 16、終わりから 12（LR 241 行目。地の中では 12 と 8）。文字は body1 |
  | 行の地の色 | 普段 `colorSubtleBackground`、ホバー `colorSubtleBackgroundHover`、押下 `colorSubtleBackgroundPressed`。選んだ行は `colorSubtleBackgroundHover`、そのホバーは `colorSubtleBackgroundPressed`、その押下は `colorSubtleBackgroundHover`（LR 16〜22 行目）。文字は `colorNeutralForeground1` |
  | 棒 | 幅 3、高さ max(16, 行の高さ − 40) で地の始まりに置き、縦は中央（LC 52〜58 行目、1749〜1757 行目、3937〜3967 行目）。角 1.5（LR 60 行目）。中身の上に重ね、中身はずらさない（Overlay の形、`DependencyProperty.cpp` 578 行目）。Single と Extended で選んだ行だけに出し、Multiple では出さない（LC 1617〜1640 行目）。色は `colorCompoundBrandBackground`。使えない行では `colorNeutralForegroundDisabled` にする（決定（[PR #1569 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1569#issuecomment-7959043226)）: WinUI は `AccentFillColorDisabled` で、§13.2 の対応の表に写す先のトークンが無い）。押している間、WinUI は棒を 6 短くする（LC 55 行目、2587〜2604 行目）。XylemUI は棒を縦に 0.625 倍にする。高さ 16 の棒（行の高さ 56 まで）では WinUI と同じ 10 になり、それより高い行では WinUI より短くなる（決定（[PR #1569 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1569#issuecomment-7959043226)）: 高さを変えずに変形の倍率で縮めるので、押してもレイアウトをやり直さない）。出る時は 83 ms で現れ、縮みは 167 ms・(0, 0, 0, 1)（LP 958〜975 行目）。WinUI の出る時の伸び（0 から、(0.167, 0.167, 0, 1)）は写さず、曲線は押下の 1 つにする（決定（[PR #1569 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1569#issuecomment-7959043226)）: 棒の変形には長さと曲線を 1 組しか付けられない） |
  | ドラッグ中の行 | `colorSubtleBackgroundPressed`。ホバーしても変えない（問い 6） |
  | 使えない行 | 中身を 0.3 に薄くし、地は薄くしない（LR 6 行目。WinUI も、薄くするのは中身だけで、地と棒は薄くしない。`ListViewBaseItemChrome.cpp` 3308〜3326 行目、4841 行目）。（決定（[PR #1569 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1569#issuecomment-7959043226)）: 問い 11 の「0.3 に薄くする」を、WinUI のとおり中身だけに当てた。地も薄くすると、中身が二重に薄くなる） |
  | チェック（Multiple） | Fluent の 16 の箱を行の始まりに置き、中身との間は 12（問い 7）。色は Fluent の Checkbox と同じ |
  | タイル | 角 4。ホバーと押下の塗り `colorSubtleBackgroundHover`・`colorSubtleBackgroundPressed` を中身の上に重ねる（IR 4〜18 行目、IX 13〜34 行目）。選んだタイルは太さ 3 の `colorCompoundBrandBackground` の枠と、端から 2 の内側に太さ 1 の `colorNeutralBackground1` の線（IR 17・57〜58 行目、問い 10）。使えないタイルは全体を 0.3 にし、枠を隠す。内側の線は残す（IR 54 行目、IX 103〜110 行目。DisabledStates が畳むのは PART_SelectionVisual だけで、線を描く PART_CommonVisual は残る）。タイルは、選んでいてもいなくても、中身を角 4 で切る（IX 11 行目の PART_ContainerRoot の CornerRadius。角の丸い要素には丸く切る見た目が付く、`HWCompNodeWinRT.cpp` 3189〜3250 行目） |
  | タイルのチェック（Multiple） | Fluent の 16 の箱を、右から 4、上から 4 に置く（問い 9）。WinUI の CheckBox は右から 4、上から −2 に置かれ（IR 56・59〜60 行目）、既定のスタイルの MinHeight 32（`CheckBox_themeresources.xaml` 272・291 行目）の中で 20 の箱を中央に置くので、箱は上から 4 になる。選んでいない時の地は透けない `colorNeutralBackground1` |
  | グループの見出し | 高さ 44 以上（G 103 行目）、中身は横 12・上 8 の内側で subtitle2（16/22・semibold）、中身の 8 下に 1 の区切り線 `colorNeutralStroke2`、次の行まで 4（G 9448〜9474 行目）。地は一覧と同じ `colorNeutralBackground1`（問い 5） |
  | 並べ替え | ずれる動きは 200 ms・`curveEasyEase`（`ListBoxOptions.MoveTransition` の既定。問い 6 と 12） |
  | ハイコントラスト | 行は普段 Window の地に WindowText、ホバー・押下・選んだ行は Highlight の地に HighlightText、棒は HighlightText、使えない行の棒は GrayText（LR 80〜155 行目）。タイルは塗りが無く、ホバーと押下で Highlight の線、選んだタイルは Highlight の枠と HighlightText の内側の線、チェックの地は ButtonFace（IR 20〜34 行目）。ドラッグ中の行は、選んだ行と同じく Highlight の地に HighlightText の文字である。行のチェックは ListViewItem の値で、選んでいない時は ButtonFace、選んだ時は Window の地に ButtonText の枠と WindowText の印、使えない時の印は GrayText（LR 98〜99・137〜149 行目）。タイルのチェックは CheckBox の平常の値で（タイルのポインタは箱に届かない）、選んでいない時は ButtonFace の地に ButtonText の枠、選んだ時は Highlight の地と枠に HighlightText の印、使えない時は Window の地に GrayText の枠、選んだ時は GrayText の地に Window の印（`CheckBox_themeresources.xaml` 129〜160 行目） |

  - アプリが options で渡した値（スクロールバー、`MoveTransition`、`RubberBandLook`）は、テーマの既定より優先する
- **PropertyGrid の値（実装の 13f。WinUI にも Fluent v9 にもこの部品は無い。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7983177074)）: 項目の行は、設定の行（`Fluent.SettingsCard`、上の「設定の行」の 1〜4）と同じ形にする。Toolkit は `CommunityToolkit/Windows` の `73f08346`。SP は `components/SettingsControls/samples/SettingsPageExample.xaml`）:**

  | 値 | 値の中身 |
  | --- | --- |
  | 項目の行 | 設定の行の値をそのまま使う: 余白 16、高さ 68 以上、枠 1、角 4、地と枠と文字の色、説明は Caption1、476 未満で編集の部品を題の下へ折り返す（上の「設定の行」の 2〜4）。行は押せない（`OnClick` の無い設定の行と同じ）。名前の後に「既定に戻す」ボタンを置く（実装の 11 番目の 6） |
  | 行の間 | 4（SP 14〜15 行目の `SettingsCardSpacing`、Toolkit が Windows 11 の設定の画面の値として示す）。提案（オーナーの確認待ち）: 一覧の行の間は、行の下の余白 4 で作る（テーマの中の選び方） |
  | 分類の見出し | 決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7991705226)）: Toolkit の設定の画面の例の節の見出し（SP 17〜24 行目の `SettingsSectionHeaderTextBlockStyle`）。BodyStrong、余白 `1,30,0,6`、線は無い。13a の一覧のグループの見出しは、一覧のためにそのまま残す。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993455194)）: 最初の分類の見出しも、ほかの見出しと同じく上に 30 を空け、検索の欄の下の 12 に足す。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)）: 見出しは、スクロールしても一覧の上に残さない。Toolkit の設定の画面の例の節の見出しは、`ScrollViewer` の中の `StackPanel` にある `TextBlock` で、行と一緒に流れる（SP 26〜36 行目）。部品（Primitives の `PropertyGrid`）が、一覧を作る所で `StickyGroupHeaders` を切る。テーマの選択ではなく部品の形にするのは、`PropertyGridOptions` に一覧の設定を渡す口が無く、今も残すかをアプリが選べないためである。見出しは文字そのもので、`1,30,0,6` はその外の余白、地は持たない（上に残る帯を透かさないための箱は要らない）。提案（オーナーの確認待ち）: 見出しの下には、行の間と同じ 4 を足す（SP の `StackPanel` の `Spacing` 4 は、見出しと最初の行の間にも入る） |
  | 「既定に戻す」ボタン | 決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)。普段は地の無いアイコンだけで、ポインタを乗せると薄い地を出す）: Fluent の Button の Subtle・Small・アイコンだけの形（XylemUI の `ButtonAppearance.Subtle`・`ButtonSize.Small`）に、`ArrowReset20Regular` を描く（テーマの中の選び方）。置き場所は名前の後（実装の 11 番目の 6）で、決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7991705226)）により名前との間を 4 空ける（Fluent v9 の InfoLabel のボタンが横 4 の余白を持つ形、`useInfoButtonStyles.styles.ts` 36 行目）。長い名前は、設定の行の題と同じく折り返し、ボタンと編集の部品に重ならない。名前と Tooltip は部品が付けた `resetToDefaultLabel` のまま |
  | 検索の欄 | `Fluent.SearchField` を、一覧の上に置く。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)）: 欄と一覧の間は `spacingVerticalM`（12）。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7991705226)）: 幅は `Fluent.SearchField` の最大幅 468 のまま（Fluent v9 の SearchBox の `maxWidth`、`useSearchBoxStyles.styles.ts` 23・30・37 行目）で、一覧がそれより広い時は右が空く。欄の名前は部品が付ける（実装の 11 番目の 2） |
  | 合う項目が無い時の文 | 提案（オーナーの確認待ち）: コマンドパレットの「合う動作が無い時」と同じ値: 文字 body1、色 `colorNeutralForeground3`、余白 `spacingVerticalM`・`spacingHorizontalM`（そちらの表が「PropertyGrid の同じ文と同じ色」としている） |
  | 一覧の棒 | 提案（オーナーの確認待ち）: Fluent のスクロールバー（`Fluent.ScrollBarOptions()`）。13a の一覧とツリーと同じ |
  | ハイコントラスト | 行は設定の行のハイコントラストの値、見出しは一覧の見出しの色、ボタンと検索の欄はそれぞれの部品の値。合う項目が無い時の文は WindowText |

  - 見た目の口（提案（オーナーの確認待ち）。下の「見た目の口」の規則に従う）: Primitives の `PropertyGridOptions` に、`Row`・`ResetButton`・`CategoryHeader`・`SearchField`・`NoResults`・`ScrollBars` の 6 つを足す（上の API）。今の口は項目の `Editor` だけで、行・見出し・ボタン・検索の欄・文・一覧の棒の見た目をテーマが付けられない。`ResetButton` は、中身だけでなくボタンそのものを受けるので、テーマがボタンの大きさとフォーカスの輪を付けられる。`Row` は、部品が作った名前・ボタン・説明・検証の文・編集の部品を受けて並べるだけで、名前と説明の名付け（labelled-by・described-by）とフォーカスの形（実装の 11 番目の 1）は部品が持ったままにする。どれも `null` が既定で、その時は今と同じ木を作る
  - Fluent の関数（提案（オーナーの確認待ち）。ほかの部品の Fluent の関数と同じ形）: `Fluent.PropertyGrid` の 2 つは、Primitives の `PropertyGrid` と同じ引数を取り、上の 6 つの口にテーマの値を渡す。アプリが options で渡した値は、テーマの既定より優先する

- **ツリーの値（実装の 13b。WinUI は `3f2cbed9f833c9ab660bb24172e98db9bf0f97d3`。TR は `controls/dev/TreeView/TreeView_themeresources.xaml`、TX は `controls/dev/TreeView/TreeViewItem.xaml`、TC は `controls/dev/TreeView/TreeViewItem.cpp`、TI は `controls/dev/TreeView/TreeView.idl`。色は上の「WinUI から写す部品の色」の対応で Fluent 2 のトークンに写す）:**

  | 値 | 値の中身 |
  | --- | --- |
  | 行の高さ | 28 以上（TR 41 行目、TX 9 行目） |
  | 行の地 | 行の端から横 4・縦 2 の内側（TR 38 行目、TX 15 行目）、角 4（`ControlCornerRadius`、TX 10 行目）。地の中は上 3・下 5（TR 39 行目）、中身の高さは 20 以上（TR 43 行目、TX 147 行目）。チェックの箱がある行は、地の中の上下の余白を 0 にし、高さ 28 の CheckBox が地の高さを決める（TX 107・116 行目、TR 42 行目）。箱は地の中で縦の中央に来る |
  | 字下げ | 深さ 1 つにつき 16（TC 534〜544 行目。13a の問い 3 と同じ）。開け閉めの印とチェックも、字下げの後に置く（TX 131 行目の `Indentation` は、チェックと印と中身を含む格子の内側の余白） |
  | 開け閉めの印 | 閉じた節は `ChevronRight12Regular`、開いた節は `ChevronDown12Regular` を 8 画素で描く（WinUI は Segoe の E76C と E70D を 8 で描く。TI 201〜206 行目。Expander が E70D を `ChevronDown12Regular` に写したのと同じ対応）。印は 12 の箱の中に余白 2 で置き、箱の左右に 14（TX 143〜145 行目）。子の無い節も同じ幅を空けて印を描かない（`GlyphOpacity` 0、TC 342〜344 行目）。開け閉めは、回さずに 2 つの印を入れ替える（TX 144〜145 行目）。色は中身の文字と同じ（TX の各状態の `ExpandedGlyph.Foreground` と `CollapsedGlyph.Foreground`） |
  | 行の地の色 | 普段 `colorSubtleBackground`、ホバー `colorSubtleBackgroundHover`、押下 `colorSubtleBackgroundPressed`。選んだ行は `colorSubtleBackgroundHover`、そのホバーは `colorSubtleBackgroundPressed`、その押下は `colorSubtleBackgroundHover`（TR 5〜12 行目） |
  | 文字の色 | 普段・ホバー・選んだ行とそのホバーは `colorNeutralForeground1`、押下と選んだ行の押下は `colorNeutralForeground2`（TR 13〜20 行目） |
  | 棒 | 幅 3、高さ 16、角 2 で、地の始まりに置き、縦は中央（TX 130 行目）。色は `colorCompoundBrandBackground`（TR 33〜35 行目）。選んだ行だけに出し、選んでいない行のホバーと押下では出さない（TX 19〜94 行目の `SelectionIndicator.Opacity`）。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7973535635)）: 動きを付けずにすぐ出し入れし、押しても縮めない。WinUI の Setter に動きが無い形で、一覧の棒（83 ms で現れ、押すと 0.625 倍）とは違う |
  | チェック | WinUI は、字下げの後に 32 の幅の CheckBox を左から 10 に置いてその左に 20 の箱を描き、印の箱の左の 14 を外す（TX 103〜118・138 行目）。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7973535635)）: Fluent の 16 の箱を、WinUI の箱と同じ中心（字下げの後、左から 12）に置く。印の箱は字下げの後の 42 から始まり、中身はその 12 と 14 の後に来る。色は Fluent の Checkbox と同じ。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7973611554)）: 箱が示すものは、ツリーにチェック（`TreeOptions.Checked`）があればそのチェック（チェック・一部・なし）で、選択は地と棒で示す。チェックが無く選択が Multiple なら、一覧と同じく箱が選択を示し、棒は出さない。箱は 2 つにしない |
  | ハイコントラスト | 地は Window で、選んだ行のホバーと押下は ButtonFace（TR 87〜94 行目）。文字は普段 ButtonText、ホバー・押下・選んだ行は Highlight、選んだ行のホバーと押下は ButtonText、使えない行は GrayText（TR 95〜102 行目）。地の線は太さ 1 で、ホバーと選んだ行は Highlight、選んだ行のホバーは ButtonText、ほかは地と同じ色（TR 103〜110・119 行目）。棒は Highlight、ホバーと押下では ButtonText、使えない行は GrayText（TR 115〜118 行目） |
  | 使えない行 | WinUI は、地を `SubtleFillColorDisabled`（透明の `#00FFFFFF`、`controls/dev/CommonStyles/Common_themeresources_any.xaml` 28・238 行目）、文字と印を `TextFillColorDisabled`、選んだ行の棒を `TextFillColorDisabled` にする（TR 8・12・16・20・36 行目）。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7973535635)）: この形を写し、地を `colorSubtleBackground`、文字と印を `colorNeutralForegroundDisabled`、選んだ行の棒を `colorNeutralForegroundDisabled` にする。一覧（中身を 0.3 に薄くする）とは違い、薄くはしない |
  | フォーカスの輪 | 決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7973535635)）: 一覧と同じく、地（角 4 の板）の周りに描く。WinUI は行全体の周りに、上下へ 1 はみ出して描く（TX 11 行目の `FocusVisualMargin`）ので、WinUI とは違う形である |

- **列で階層を見せる一覧の値（実装の 13d。WinUI にも Fluent v9 にもこの部品は無い。決定（[Issue #1323 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1323#issuecomment-7982251128)）: WinUI で作られた Files アプリの列の表示に合わせる。提案（オーナーの確認待ち）: 行そのものは 13a の一覧の行にする（下の「行」の行）。Files は `files-community/Files` の `8042c6e6e5bbe987c1a6829a3938c661635c3fc7`。CS は `src/Files.App/Views/Layouts/ColumnsLayoutPage.xaml`、CL は `src/Files.App/Views/Layouts/ColumnLayoutPage.xaml`、CC は `src/Files.App/Views/Layouts/ColumnLayoutPage.xaml.cs`。色は上の「WinUI から写す部品の色」の対応で Fluent 2 のトークンに写す）:**

  | 値 | 値の中身 |
  | --- | --- |
  | 列の幅 | 200（CS 17〜23 行目の `BladeItem` のスタイルの `Width`）。テーマは、`ColumnViewOptions.ColumnWidth` が `null` の時に 200 を渡す。アプリが options で渡した幅は、テーマの値より優先する。提案（オーナーの確認待ち）: `ColumnWidth` を `float?` にし、`null` をテーマの値（テーマが無ければ部品の 220）とする。既定が 220 の `float` では、アプリが渡した 220 とテーマが渡す値の区別がつかないためである |
  | 列の線 | どの列も、右の端に太さ 1 の `colorNeutralStroke2`（CS 20〜21 行目の `BorderThickness="0,0,1,0"` と `DividerStrokeColorDefaultBrush`）。提案（オーナーの確認待ち）: プレビューの列（`ColumnViewOptions.Preview`）にも同じ線を引く。Files にはプレビューの列が無い |
  | 列の中の余白 | 左右に 8（CL 196 行目の `ListView` の `Padding="8,0,8,0"`）。上下は 0 |
  | 行 | 提案（オーナーの確認待ち）: 13a の ListBox の行と同じ高さ・地・色・フォーカスの輪（上の「ListBox と GridView の値」）。Files の行も `DefaultListViewItemStyle` を基にした `ListViewItem` である（CL 130〜148 行目の `CompactItemContainerStyle` と `RegularItemContainerStyle`） |
  | 子を持つ行の印 | 行の中身の終わりに、`ChevronRight12Regular` を 12 で、`colorNeutralForeground2` で描く（CL 350〜358 行目。WinUI の E76C、`TextFillColorSecondaryBrush`、`FontSize="12"`）。子の無い行は、印も印の幅も持たない（CL 355 行目の `x:Load="{x:Bind IsFolder}"`）。印は中身の後に置き、行の中身の終わりの余白（13a の 12）の内側に入る |
  | 今の行と道筋の行 | 決定（[Issue #1323 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1323#issuecomment-7982251128)）: 道筋の最後の節の行（今の行）は、13a の選んだ行と同じく地と左の短い棒で見せる。道筋のそれより前の節の行（開いてきた途中の行）は、選んだ行の地だけで、棒を出さない。Files は、開いたフォルダーの行に、選択の地 `ListViewItemBackgroundSelected` だけを付ける（CL 150〜152 行目の `PathTracedRowStyle`、CC 99〜103 行目）。提案（オーナーの確認待ち）: 途中の行のホバーと押下の地は、選んだ行のホバーと押下と同じにする |
  | 今の行かを渡す口 | 提案（オーナーの確認待ち）: `TreeRowLook<T>` に、位置の引数でない `IReadOnlySignal<bool>? IsPathEnd { get; init; }` を足す。列で階層を見せる一覧は、行が道筋の最後の節の時に true になるシグナルを渡し、ツリー・列のあるツリー・ツリーから選ぶ Select は `null` を渡す。位置の引数にしないので、今の `TreeRowLook` の作り方と分解は変わらない。道筋の最後の節が子を持つ時も、次の列は開くが今の行はその節である（次の列にはまだ選んだ行が無い） |
  | ハイコントラスト | 行は 13a のハイコントラストの値。提案（オーナーの確認待ち）: 途中の行は、選んだ行と同じく Highlight の地に HighlightText で、棒を出さない。列の線は GrayText（表の線と同じ）。子を持つ行の印は、行の文字と同じ色（普段 WindowText、Highlight の地の上では HighlightText）にする。Files は `HighContrastAdjustment="None"`（CS 11 行目）で、行は `ListViewItem` のハイコントラストの色を使う |

  - 列の幅のつまみ（実装の 9 つ目の問い 48）は見た目を持たない。Files の列にもつまみの見た目は無い
  - Fluent の関数（提案（オーナーの確認待ち））: `Fluent.ColumnView` は、Primitives の `ColumnView` と同じ引数を取る。`row` が返す中身を、テーマの行（地・棒・子を持つ行の印）で包む。テーマは `ColumnViewOptions` の `ColumnWidth` とスクロールバーを渡す。アプリが options で渡した値は、テーマの既定より優先する（一覧とツリーと同じ）

- **表と列のあるツリーの値（実装の 13c。WinUI は `3f2cbed9f833c9ab660bb24172e98db9bf0f97d3`。BR は `controls/dev/TableView/TableView_themeresources.xaml`、BX は `controls/dev/TableView/TableView.xaml`、BI は `controls/dev/TableView/TableView.idl`、BW は `controls/dev/TableView/TableViewRow.cpp`、BV は `controls/dev/TableView/TableView.cpp`、BH は `controls/dev/TableView/TableViewColumnHeader.cpp`、GX と GR は `controls/dev/ResizeGripper/` の `ResizeGripper.xaml` と `ResizeGripper_themeresources.xaml`。色は上の「WinUI から写す部品の色」の対応で Fluent 2 のトークンに写す）:**

  | 値 | 値の中身 |
  | --- | --- |
  | 表の枠 | 太さ 1 の `colorNeutralStroke2`（WinUI は `DividerStrokeColorDefault`）、角 4（`ControlCornerRadius`。BX 24・27〜28 行目、BR 62 行目）。表の地は `colorSubtleBackground`（BR 12 行目） |
  | 行の高さ | 32 以上（Standard。BR 195 行目）。セルの余白は横 12・縦 6、文字だけのセルは上 5・下 7（BR 199・203 行目）。文字は body1（14、BR 178 行目）。提案（オーナーの確認待ち）: WinUI の `Density` と同じく 3 つの高さを `TableStyle.Density`（`TableDensity`） で選べる。Compact は 24 以上で余白は縦 2、Comfortable は 40 以上で縦 10、既定は Standard（BI 41〜47・323〜324 行目、BR 194〜204・207〜213 行目）。見出しの余白も同じ値を取る。提案（オーナーの確認待ち）: 行と見出しの行の下の線は、行の高さの中に入れる（WinUI の MinHeight も、行の下の枠線 `0,0,0,1` を含む。BX 289〜290 行目）。線の 1 は下の余白から引く。WinUI の文字のセルは 5 + 19 + 7 + 1 = 32 で、19 は WinUI の文字の行の高さ。XylemUI の body1 は行の高さが 20 で、セルの関数が文字を返すかも表には分からないので、セルの余白 6 を使い 6 + 20 + 5 + 1 = 32 とし、行の間隔を WinUI と同じ 32 にする。Compact は 2 + 20 + 1 + 1 = 24、Comfortable は 10 + 20 + 9 + 1 = 40。横の線を引かない時（`TableGridLines.Vertical` と `None`）は下の余白を引かず、6 + 20 + 6 = 32 で、間隔は線の設定で変わらない。見出しの行の下の線はいつも引くので、見出しは 6 + 20 + 5 + 1 = 32。選んだ行の細い枠とフォーカスの輪は、行の地と同じ絶対位置か描くだけの輪なので、中身を動かさない |
  | 行の地 | 行の端から横 3・縦 2 の内側、角 4（BX 8・502〜508 行目） |
  | 行の地の色 | 普段 `colorSubtleBackground`、ホバー `colorSubtleBackgroundHover`、押下 `colorSubtleBackgroundPressed`。選んだ行は `colorSubtleBackgroundHover`、そのホバーは `colorSubtleBackgroundPressed`、その押下は `colorSubtleBackgroundHover`（BR 12〜18 行目）。文字はどの状態も `colorNeutralForeground1`（BR 25〜30 行目） |
  | 選んだ印 | WinUI は、行の地と同じ内側に、太さ 1・角 4 の `AccentFillColorDefault`（`colorCompoundBrandBackground`）の枠を 83 ms で出す（BX 383〜401・561〜568 行目、BR 21 行目）。左の短い棒は無い。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7977088267)）: 表と列のあるツリーは、この薄い地と細い枠にする。一覧とツリーは左の短い棒のまま（13a の問い 1）。棒と同じく、出る時は 83 ms で現れ、押しても縮めない（枠に押下の形は無い。BX 423〜442 行目） |
  | 見出し | 地は `colorSubtleBackground`、文字は `colorNeutralForeground2` の 14・Regular（BR 34〜35・180・182 行目）、余白は横 12・縦 6（BR 208 行目）。並べ替えのできない見出しは、ホバーでも押下でも変わらない（BH 301〜315 行目）。XylemUI の表にはまだ並べ替えが無い（行 DG1）ので、見出しは状態で変わらない。外の端の見出しの角は 4（BR 189〜191 行目） |
  | 見出しの線 | 見出しの行の下に太さ 1、見出しの間に太さ 1 の縦の線を、`colorNeutralStroke2` で引く（BX 58〜62・254〜260 行目、BR 36 行目）。縦の線は罫線の設定にかかわらず引き、外の枠に重なる最後の線だけを引かない（BV 1625〜1642 行目） |
  | 罫線 | 既定は All で、行の下の横の線とセルの間の縦の線を、太さ 1 の `colorNeutralStroke2` で引く（BI 31〜37・300〜301 行目、BX 290 行目、BR 61 行目）。外の枠に重なる最後の線は引かない（BW 2437〜2528 行目、BV 1742〜1803 行目）。提案（オーナーの確認待ち）: `TableStyle.GridLines`（`TableGridLines`） で WinUI の 4 つ（All・Horizontal・Vertical・None）を選べ、既定は All。提案（オーナーの確認待ち）: `TableStyle.Banded` で、番号が奇数の行（2 行目から 1 行おき。BW 2564 行目）の地を `colorSubtleBackgroundPressed`（WinUI は `SubtleFillColorTertiary`、BR 13・240〜242 行目）にする。提案（オーナーの確認待ち）: `TableStyle.Borderless` で外の枠を消す（BR 63・244〜246 行目）。外の枠が無い時は、最後の線も引く（BV 1745〜1750 行目）。提案（オーナーの確認待ち）: XylemUI は最後の列の縦の線を、その列が表の端に届かない時も引かない（WinUI は届かない時は引く。BV 1742〜1803 行目。届いたかを読むには、行のレイアウトの後の位置が要る）。提案（オーナーの確認待ち）: XylemUI は最後の行の下の横の線も引く（WinUI は外の枠に重なる最後の行の線を引かない。BW 2437〜2528 行目。最後の行かを知るには、行の見た目が項目の数も読む必要があり、数が変わるたびに作った行のすべてに知らせが行く。線は表の枠の 1 つ内側に重なって見える） |
  | 列の幅のつまみ | 幅 8（BR 187 行目）。ドラッグしている間だけ、見出しの右の端に太さ 1 の線を出す（GX 29〜56 行目、GR 9 行目）。WinUI の色は `ControlStrongStrokeColorDefault`（GR 15 行目）。決定（[Issue #1095 のコメント 7995362930](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7995362930)）: Fluent 2 の太い線の `colorNeutralStrokeAccessible` に写す。見せるのはドラッグの間（つまみの疑似状態 Pressed）だけで、キーボードで幅を変えるモードでは出さない（WinUI もフォーカスを見出しに置き、つまみには出さない。GX 8〜11 行目） |
  | 開け閉めの印（列のあるツリー） | 字下げの後の、幅 24 の区画の中央に、ツリーと同じ `ChevronRight12Regular` と `ChevronDown12Regular` を 12 で描く（BX 270・532〜545 行目。WinUI は E76C と E70D）。子の無い行も区画の幅を残す（BX 486〜492 行目）。字下げは深さ 1 つにつき 16（BX 274 行目。13a の問い 3） |
  | フォーカスの輪 | 行に置く（セルにはフォーカスを置かない。上の「表」の 1 巡目の 17）。提案（オーナーの確認待ち）: 一覧とツリーと同じく、行の地（横 3・縦 2 の内側、角 4）の周りに描く。WinUI は行の `FocusVisualMargin` の `0,-1,0,-1`（BX 292 行目、BR 186 行目）でシステムのフォーカスの輪を描き、輪は行の端まで広がって、行の地（BX 8 行目の `3,2,3,2`）は囲まない |
  | ハイコントラスト | 表の地と見出しは Window の地に WindowText、線と罫線と枠は GrayText（BR 122・144〜146・171〜172 行目）。行はどの状態でも地を塗らず、ホバー・押下・選んだ行は枠だけを Highlight で、選んだ行のホバーと押下は ButtonText で描く（BX 304〜334 行目、BW 1375〜1384 行目）。つまみの線は Highlight（GR 22 行目） |

  - 表にはグループも、使えない行の設定も無い。並べ替えの印と固定した列の境目は、その仕組みが出る行で決める
  - Fluent の関数（作り手の選択。Fluent の部品が Primitives と同じ引数に最後の style を足す形）: `Fluent.Table` と `Fluent.TreeTable` は、Primitives の `Table` と `TreeTable` と同じ引数に、最後の `TableStyle? style` を足す。`TableStyle` は `Density`・`GridLines`・`Banded`・`Borderless` を持つ。テーマは `TableOptions` の `Row`・`Cell`・`HeaderCell`・`HeaderRow` と、列のあるツリーの `Expander` と、スクロールバーを渡す。アプリが options で渡した値は、テーマの既定より優先する（一覧とツリーと同じ）

- **FlipView の値（実装の 13e。WinUI は `3f2cbed9f833c9ab660bb24172e98db9bf0f97d3`。FR は `controls/dev/CommonStyles/FlipView_themeresources.xaml`、FI は `controls/dev/CommonStyles/FlipViewItem_themeresources.xaml`、CA は `controls/dev/CommonStyles/Common_themeresources_any.xaml`。色は上の「WinUI から写す部品の色」の対応で Fluent 2 のトークンに写し、対応に無い色は ScrollBar（§13.1「棒を付ける部品」の Theme.Fluent の見た目）と同じ扱いにする）:**

  | 値 | 値の中身 |
  | --- | --- |
  | 箱 | 角 4（FR 98 行目の `ControlCornerRadius`）、枠なし（FR 79 行目）。地は `FlipViewBackground`（FR 6・52 行目）の `SolidBackgroundFillColorBase` で、上の対応の表で `colorNeutralBackground1` に写す（決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)。窓の地と同じ） |
  | ページの地 | 透明（FI 5・11 行目の `SubtleFillColorTransparentBrush`、`colorSubtleBackground`） |
  | 前と次のボタン | 横の FlipView は幅 16・高さ 38、縦は幅 38・高さ 16 で、箱の端から 1（FR 300〜303 行目の `Margin="1"`）。角は箱と同じ 4。置き方（両端、縦横の中央）は Primitives が決める（実装の 10） |
  | ボタンの地 | `AcrylicInAppFillColorDefaultBrush`（FR 7〜9・53〜55 行目。ホバーと押下でも同じ）。ScrollBar の溝と同じく、FallbackColor を不透明で塗る（Light #F9F9F9、Dark #2C2C2C、`controls/dev/Materials/Acrylic/AcrylicBrush_themeresources.xaml` 96・44 行目）。アプリ内の Acrylic（§13.2 で v1.x）が入ったら、そちらに替える。枠の太さは 0（FR 5・51 行目） |
  | 矢印 | 同梱の Fluent System Icons の `CaretLeft`・`CaretRight`・`CaretUp`・`CaretDown` の Filled 12 を 8 画素で描く（FR 74 行目の `FlipViewButtonFontSize` 8。WinUI は Segoe の EDD9・EDDA・EDDB・EDDC、FR 145・193・241・289 行目。ScrollBar の矢印と同じ対応）。WinUI は、横の矢印を右から左で左右に入れ替える（FR 145・193 行目の `MirroredWhenRightToLeft`）。XylemUI では、これを行 P03b で行う。Primitives の FlipView が、右から左でボタンの左右とキーをまだ入れ替えないためで、それまでは実装の 13e も左から右の形だけを描く。色は `ControlStrongFillColorDefault`（Light #72000000、Dark #8BFFFFFF。CA 232・22 行目）、ホバーと押下は `TextFillColorSecondary`（`colorNeutralForeground2`。FR 10〜12・56〜58 行目）。押している間は 0.875 倍に縮める（FR 75 行目、122〜141 行目ほか。動きは付けず、16 ms の後に切り替わる） |
  | 端のボタン | 決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)。スクロールバーと同じ色）: 端で使えないボタン（実装の 10 の問い 64 で、場所に残して使えなくする形に決定）の矢印は `ControlStrongFillColorDisabled`（Light #51000000、Dark #3FFFFFFF。CA 233・23 行目）にする。WinUI は端のボタンを隠すので、使えない時の色を持たない。ScrollBar の使えない矢印と同じ色である |
  | フォーカスの輪 | 箱とページは、キーボードでフォーカスが来た時に、Fluent のフォーカスの輪を描く。WinUI は、箱（FR 90 行目）とページ（FI 20 行目）の両方に `UseSystemFocusVisuals` を付け、前と次のボタンには付けない（FR 300〜303 行目の `IsTabStop="False"`・`UseSystemFocusVisuals="False"`）。輪は一覧とツリーの行と同じ形（`strokeWidthThick` の内側の輪、ハイコントラストでは同じ輪の系の色）で、箱は角 4 に沿う。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7991705226)）: 輪は箱とページの内側に描く。WinUI の系の輪は要素の外に出る。XylemUI のページは箱のスクロールする領域いっぱいにあり、その外に描く輪は、箱のスクロールの切り抜きで見えなくなるためである。ページの輪は、テーマがアプリの `page` の返す節に付け、節を足さない |
  | ハイコントラスト | 箱の地は ButtonFace（FR 29 行目）。ボタンは ButtonFace の地に太さ 1 の ButtonText の枠、矢印は ButtonText。ホバーと押下は Highlight の地に HighlightText の矢印、枠は ButtonText のまま（FR 28・30〜38 行目）。決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7998705418)）: 端で使えないボタンの矢印は、ほかの部品の使えない文字と同じ GrayText。WinUI の矢印の `ControlStrongFillColorDisabledBrush` は、ハイコントラストで ButtonFace で（CA 449 行目）、ButtonFace の地の上で矢印が見えなくなる |

  - Fluent の関数（13a の一覧とツリーの Fluent の関数と同じ形に従う。上の「ListBox と GridView の値」の終わりの「アプリが options で渡した値は、テーマの既定より優先する」で、PR #1569 でマージした形）: `Fluent.FlipView` の 2 つは、Primitives の `FlipView` と同じ引数を取り、`FlipViewOptions.Button` にテーマのボタンの中身を渡す。アプリが options で渡したボタンは、テーマの既定より優先する

- **見た目の口:** Primitives の部品は見た目を持たない（§13.1）。アプリが見た目を渡す所は、ListBox・ツリー・列で階層を見せる一覧の `row`、グループの `groupHeader`、表の列の `Header` と `Cell`（セルの中身）、表と列のあるツリーの `TableOptions.Row`・`Cell`・`HeaderCell`・`HeaderRow`（行とセルと見出しの形。上の「表の見た目の口」、提案（オーナーの確認待ち））、FlipView の `page` と `FlipViewOptions.Button`、PropertyGrid の項目の `Editor` と、`PropertyGridOptions` の `Row`・`ResetButton`・`CategoryHeader`・`SearchField`・`NoResults`・`ScrollBars`（上の「PropertyGrid の値」）である。選ばれた行の塗りは疑似状態 `Selected` で、行の構造を変える値は見え方の record のシグナルの欄で渡す（3 巡目の 4 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）
- **options の record の `ToString`:** 上の options の record と見え方の record struct は、§0.1「record の文字」の形の `ToString` を書く（行 TH3）
- **スレッド:** 部品の関数と `SelectionModel<TKey>` の書く口は、UI スレッドで呼ぶ（§2.12）。ほかのスレッドで読み込んだ子は、メッセージで UI スレッドへ渡してからシグナルに書く
- **設計の PR で測ったこと（1 巡目の前提の 2 つ、1 巡目の 15、2 巡目の 1。記録は `docs/benchmarks/b4-design.md`）:** NativeAOT の Release で、論理プロセッサ 2 に固定し、比べる形を交互に流した。範囲は各回の中央値の最小〜最大である。場面は作業用で、`main` には入れていない（ブランチ `spike/1095-b4-measure`）
  1. 10 万件の「全部選ぶ」（作る行は 41、行は選ばれたかを読む Effect を持つ）: 前例の `Signal<IReadOnlySet<int>>` は入力が 688.9〜856.5 µs で、1 回に 1,738,216 バイト（10 万のキーの `HashSet<int>` の 2 つの配列）を LOH に作る。1 つの切り替えも集合を写すので、178.3〜289.8 µs と同じバイト数である。補集合を持つ自分の型は、どの操作も 2.0〜2.5 µs（41 の行の Effect の分）で、割り当ては 0 である。1 巡目の 2 の決定を変える結果ではない
  2. 子が 1 万個の節を開く（1,000 の根の平らな並びに 1 万の子を差し込む）: 見えている節で、入力 85.4〜106.8 µs、`layout` 2.0〜2.2 µs、行を 41 作るフレーム 283.8〜308.9 µs。入力のほとんどは `VirtualFor` が 11,000 のキーを付け直す時間（1 キー約 8〜9 ns）で、付け直しは割り当てない。割り当ては、アプリが書く並びの配列（88,024 バイト）と、作った行（1 行約 2.5 KB）だけである。見えていない節では、行を作らずフレームは 17.9〜19.9 µs だった
  3. 表のスクロール（10 万行 × 100 列、1 行は 100 のセル）: 1 つの箱が縦と横にスクロールする形（試作）と、縦の箱を横の箱で包む形は、横のスクロール（878.1〜993.7 µs と 911.3〜1,002.8 µs）でも縦のスクロール（2,150.0〜2,413.4 µs と 2,158.7〜2,462.5 µs）でも範囲が重なり、費用の差は無かった。横のスクロールは `layout` が走らず、割り当ては 0 である。フレームの費用は、描くセルと作るセルの数に比例する。12 列の表（窓に入る列だけ）の縦のスクロールは 100 列の約 12〜15 % で、88 列を `Visibility.Hidden` にして全部を作る形（Toolkit の DataGrid の代わり）は約 53〜61 % までしか下がらない。隠したセルもノードと文字と layout を持つからである。列を仮想化した形との比べは、実装の 7 つ目が測る（2 巡目の 16 の 7）

- **測ること（実装の PR。2 巡目の 16 で決定。`bench` の規則のとおり、NativeAOT の Release で交互に 3 回以上、各側の最良）:** 場面は `XylemUI.E2E` に `listbox`・`tree`・`table`・`flipview` の 4 つを作り、`a11y` と `theme-follow` を広げる
  1. 矢印のフレーム（`listbox`、1 万件）: 下矢印、Shift+下、Ctrl+下のフレームの段ごとの時間と割り当て 0。作る範囲の外へ動いて行を作るフレームは、行を作る分を除いた割り当てを書く
  2. 打って探す（`listbox`）: 1 打ごとのフレームの割り当て 0
  3. 囲んで選ぶ（`listbox`）: 囲みを動かすフレームと、端で自動にスクロールするフレームの時間と割り当て 0
  4. グループの見出しを上に残すスクロール（`listbox`、100 グループ × 100 件）: 見出しが入れ替わるフレームと入れ替わらないフレームの時間と割り当て 0
  5. 三つの状態のチェック（`tree`、子が 1 万個の節）: 親を切り替えた時の時間と割り当てと、子を 1 つ切り替えた時に祖先の状態を決める時間
  6. 祖先を上に残すスクロール（`tree`、深さ 10）: 割り当て 0
  7. 表のスクロール（`table`、10 万行 × 100 列）: 縦と横のスクロールのフレームの段ごとの時間と割り当てを、列を仮想化した形と全部の列を作る形で並べる。作るセルが変わらないフレームは割り当て 0。横のスクロールのフレームに `layout` が走らないこと
  8. 列の幅のドラッグ（`table`、100 列）: 1 フレームの時間と割り当て 0。比率の列が残りを分け直す時も含める
  9. FlipView のスナップ（`flipview`、1,000 ページ）: 離してから境目に止まるまでの動きのフレームの割り当て 0（PR #1420 の (e) でオーナーが決定: ページを作るフレームは、スナップしないスクロールと同じ `VirtualFor` の 1 ページ分だけを割り当てる）。場面は実装の 3 つ目（Core のスナップ）が、見える幅のページ 1,000 枚の横の `VirtualFor` に `ScrollSnap` を付けて作り、測った値は `docs/benchmarks/b4c-snap.md` にある。FlipView の実装の PR（10）が、この場面を FlipView に替えて、キーの歩を足して測り直した（`docs/benchmarks/b4j-flipview.md`）
  10. 入れ子にした a11y の木（`a11y` を広げる。1 万節のツリー、深さ 10）: AccessKit がつながった時の、スクロールのフレームの a11y の段の時間と割り当て
  11. 1,000 行の Fluent の部品を作る費用（`theme-follow` を広げる）: Fluent の ListBox の行と設定の行を 1,000 個ずつ作る時間と割り当てと、生きている Scope
  12. NativeAOT の実行ファイルの増分: B4 の部品を使う sample の前後で比べ、ILC の map で内訳を出す
  - 部品の PR（下の 1〜12）は、自分の場面の段ごとの時間と割り当て 0 を NativeAOT の Release で測り、割り当て 0 はヘッドレスのテストでも確かめる。テーマの PR（13）は 11 と 12 を測る（2 巡目の 1）
  - 実装の 5 つ目は `listbox` の場面に、Alt+Down と Alt+Up、ドラッグ中に動くフレーム（落とす場所が変わる時と変わらない時）、落としたフレーム、CheckRow の Space の 4 つを足して測る（問い 35 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7642646852)）。記録は `docs/benchmarks/b4e-move.md` である
  - 実装の 9 つ目は `columnview` の場面を作り、列の中の下矢印（右の列を作り直す時と、作り直さない時）、右、左、新しい列を見せる横のスクロールのフレームの段ごとの時間と割り当てを測る（問い 50）。列を替えない歩の割り当ては、道筋の配列 1 つだけである（問い 51）。列を作り直す歩は、それに加えて列と行を作る分を割り当てる。記録は `docs/benchmarks/b4i-columnview.md` である
  - 実装の 6 つ目は `tree` の場面を作り、5 と 6 に加えて、ツリーの矢印のフレームと、節を開け閉めするフレーム（開いた節の集合を書く形、3 巡目の 5）を測る。記録は `docs/benchmarks/b4f-tree.md` である
  - **大きいツリーの開け閉め（2026-12-12 にオーナーが決定、[PR #1273 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1273#issuecomment-7650098585)）:** 実装の 6 つ目のツリーは、開け閉めのたびに平らにした並び全体を `ListBox` と `VirtualFor` に渡し直す。11,000 行で入力の段は約 0.33 ms で、費用は行の数に比例し、約 17,000 行で 0.5 ms に届く（見積もり）。`VirtualFor` と `ListBox` に並びの一部だけを差し替える口を足し、開け閉めの費用を変わった行の数に比例させる。行 P02e3（Issue #1277）で、口の形は設計の PR で決める。WinUI の TreeView も、開いた節の子孫だけを平らな並びに差し込む（`controls/dev/TreeView/ViewModel.cpp` 867〜884 行目。前の版は 866〜882 行目と書いていたが、866 行目は空行で、関数は 884 行目まで）。実装の 6 つ目は、今の形のまま出す
    - **行 P02e3 の口（Grill の 1〜3 巡目でオーナーが決定、Issue #1277。3 巡目の問い 16〜26 の答えは [3 巡目](https://github.com/YUKIKEDA/XylemUI/pull/1297#issuecomment-7655910814)）:** この項と下の 6 つの項の上流は、WinUI は microsoft-ui-xaml の `3f2cbed9` で読んだ（この節の初めの `63a885f3d6` ではない）。口は §3.4「並びの一部の差し替え」の `ListSignal<T, TKey>`（`Splice` と `Set`）である。ListBox は `ListSignal` を受ける key の引数の無い overload を持ち、グループのある ListBox も持つ（問い 1・11。下のコードの塊）。ListBox は `ListSignal` のキーの表から番号を引き、自分の表を持たない（問い 10）。消えたキーを選択から外すのと、フォーカスを覚えたキーと Tab の止まりを外すのは、batch の終わりに 1 回、その batch で外して足し直されなかったキーだけに行う（問い 4）
    - **ツリーの行（問い 6・7・10・19 で決定）:** ツリーは見えている行を 1 つの `ListSignal`（行のキーは今の（節のキー、深さ））に持ち、ListBox の部分と `VirtualFor` の両方がそれを読む。読んだ節は、深さ・親・兄弟の中の位置・子の数・開いているかを持つ節ごとのオブジェクトにする（今の先行順の配列は、途中に節が入ると後ろを全部ずらすので使わない）。節を開くと、その節の見えている子孫を先行順に集め（閉じた節の下は飛ばす）、節の行の次に範囲 1 つで差し込む。閉じると、見えている子孫を数えて範囲 1 つで外す。どちらも変わった行の数に比例する。`ParentRow`・`PlaceOf`・`CountOf`・`AncestorInfo` は、行の項目が指す節から引く。行の `ListSignal` はキーから葉への表を持たず、行の場所を節に持つ（§3.4「キーと位置を持つ構造」、[#1312 の P1](https://github.com/YUKIKEDA/XylemUI/pull/1312#issuecomment-7665942014) で決定）
    - **開いた節の集合（問い 6）:** 公開の型 `Signal<IReadOnlySet<TKey>>` は変えない。ツリーが書く集合は、構造を共有する持続的な集合にする（問い 6 で決定）。その作りはハッシュ配列マップの木（HAMT。internal の型）にする（問い 20 で決定）。HAMT は、1 つの節の開け閉めで O(log n) の節だけを作る。この集合は、自分の元になった集合と変えたキーを覚える。ツリーが受け取った集合が、前に読んだ集合から自分が書いたものの鎖なら、鎖の変えたキーだけを読む。比べ方の分け方（鎖なら変えたキーだけ、アプリが書いた集合の場合だけ前の集合と全部を比べる）は問い 6・20 の答えに無く、この設計が選んだ形である。全部と比べるのは、ツリーの書いた鎖でない集合、つまりアプリが自分で作って書いた集合の時だけである（開いた節の数に比例。ツリーの書く開け閉めはこの比べを通らない）。アプリの集合からの初めての書き込みは、その集合から HAMT を 1 回作る（開いた節の数に比例。今の `CopyOf` と同じく、`HashSet<TKey>` ならその比較器を使う。問い 20 の HAMT の入り口）。WinUI は節ごとの `IsExpanded` の変化で変わった節を直接知る（`ViewModel.cpp` 501〜509・1484〜1522 行目）。3 巡目の 5 で退けたのは公開の型を自分の型にする形で（`docs/design-decisions.md`「一覧と表（行 B4）」）、この形は公開の型を変えない
    - **子の並びと根の並びの変化（問い 7）:** 変わった子の並びだけを比べ、その節の範囲を差し替える（問い 7 で決定）。変わった並びを見つける仕組みは、読んだ節ごとに子の並びを読む Effect を 1 つ持つ形にする（問い 19 で決定。Effect 1 つ分のメモリが節ごとに要るので、節あたりのバイトを測った。読んだ節 1 つは約 710 B（節の物 136 B、Effect とその関数・配列の 408 B、スコープの枠 128 B、節の表と親の一覧の枠）、閉じた節は約 173〜177 B で、子の並びが `ListSignal` なら 40 B を足す。NativeAOT の値と内訳は `docs/benchmarks/p02e3-list-signal.md` の「節あたりのバイト」）（今は 1 つの Effect が全部の子の並びを読み、どれかが変わると木全体を読み直す）。WinUI の TreeView も、平らな並びに入れた節ごとに子の変化と開閉の変化を購読する（`ViewModel.cpp` 701〜715 行目。購読は 711〜714 行目、変化を受けるのは 1311〜1390 行目）。子の並びが `ListSignal` なら、その差し替えを、節が開いて見えている時だけ、その節の見えている行の範囲の差し替えに写す。項目の Signal の並びなら、変わった節の前の子とキーで比べ（その節の子の数に比例）、同じく範囲の差し替えにする。根の並びも同じである。木から消えた節の後始末（選択から外す、子の並びを手放す、上の「実装の 6 つ目で、決まったことから従う形」の 2）は batch の終わりに行う。同じキーの節（行 B4 の問い 42）は、節を足す時に節の表で見つけ、今までどおり後の節を除いて変更ごとに 1 回知らせる
    - **グループのある ListBox（問い 21 で決定）:** 見出し入りの行も 1 つの internal の B+ 木に持ち、その要約に項目の数（見出しを数えない）を足す。項目の番号と行の番号は、この要約から O(log n) で写す。行の木は項目のキーの表を持たない。項目のキーは、アプリの `ListSignal.IndexOf` で項目の番号にし、要約で行の番号へ写す。見出しのキー（グループのキーと何回目の続きか）だけを、グループの続きの数に比例する小さい表に持つ（キーの表が 2 つになるのを避ける。問い 10 と同じ理由）。項目の半開区間 [s, s + r) を k 個の項目で差し替えたら、行の半開区間「項目 s の行（その直前に見出しがあれば見出しから）から、前の項目 s + r の行の前まで」を、新しい項目の半開区間 [s, s + k) の行と、そのうち前の項目とグループのキーが違う項目の前に置く見出しで差し替える。項目 s + k（前の項目 s + r）の前の見出しも、新しい項目 s + k − 1 とのグループのキーで要るかを決め直す。見出しが要るかは隣の項目のグループのキーだけで決まる（問い 27 の「続きごとに別のグループ」）ので、費用は r + k に比例する。見出しの行のキーの「何回目の続きか」は、同じグループのキーの続きが前に増えたり減ったりした時だけ、後ろの同じキーの続きの見出しの数だけ作り直す。これは `ErrorReporting` に知らせる、離れて現れるグループのキーの場合だけに起きる。WinUI の `GroupedDataCollectionView` は、グループの中の変化を平らな番号に写す（`dxaml/xcp/dxaml/lib/GroupedDataCollectionView_Partial.cpp` 206〜251 行目）。グループの始めの番号は `GetBaseIndexOfGroup` が前のグループの大きさを足して求める（645〜679 行目）ので O(グループの数) で、見出しは項目の並びに入れず、グループの集まりに分けて持つ。要約で引くこの形は O(log n) である
    - **チェックの集合（問い 22 で決定）:** Space でのチェックの切り替え（`Tree.cs` の `ToggleCheck` が 841〜850 行目で呼ぶ `CopyOf`。チェックの集合を毎回まるごと写す）と、子が親のチェックを受け継ぐ時（`Flatten` の `_inherit`、314〜317 行目）も、チェックの集合を写す（チェックした節の数に比例）。この行で、開いた節の集合と同じ持続的な集合（HAMT）にする（問い 22 で決定）。名前のある別の行にする案は退けた
    - **まだ無い部品（問い 12）:** 表・列のあるツリー・列で階層を見せる一覧・FlipView・PropertyGrid・GridView は、それぞれの実装の PR で `ListSignal` を受ける overload を持つ。列のあるツリーと列で階層を見せる一覧の `roots` と `children` は、ツリーと同じく `ListSignal` の差し替えも受ける
  - GridView は行 P02e2 の後の実装の 12 番目で、P02e2 の場面 `tilegrid`（§3.4「タイルの格子」の「測ること」）の上に測る。GridView に替えた場面で、段に沿った矢印と段をまたぐ矢印の歩、PageDown、Shift で広げる歩、見出しをまたぐ歩、囲んで選ぶフレームを測り、行を作らないフレームの割り当てを 0 B にする（PR #1505 の提案 12 で決定）。場面は `tilegrid --gridview` にした（実装の 12 番目の作者の提案 3 で決定、[Issue #1095 のコメント 7906488679](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7906488679)）。実装の 12 番目で測り（`docs/benchmarks/b4l-gridview.md`）、行を作らないフレームはどの歩も 0 B だった。端でスクロールしながら作っていないタイルまで広がる囲み（87 タイル）と、2 次元のドラッグの置き場所も測った。1 タイルを作る分は 2,784 B（グループの中は 3,136 B）である。PropertyGrid と設定の行のスクロールは ListBox と同じ仮想化した並びで、1 が同じ経路を測る。PropertyGrid は分類の見出しを上に残さない（実装の 13f で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)）ので、4 には当たらない。検索の 1 打の時間は実装の 11 番目で測る（2 巡目の 16）。実装の 11 番目で、場面 `propertygrid` に検索の 1 打、スクロール、Tab を測った（`docs/benchmarks/b4k-property-grid.md`）。一致の変わらない 1 打に PropertyGrid が足す割り当ては 0 B で、一致の変わる 1 打は作り直す行の分（`Reset` を持たない項目の 1 行 10,808 B）と、差し入れる項目の分を割り当てる
- **確かめ方:** 入力は §12.4 のキーとポインタの注入で入れる
  - Core の口のテストは、P02e の仮想化のテストと同じく `XylemUI.Desktop.Tests` のヘッドレスのテストに置く（`HeadlessApp` は `XylemUI.Testing` にあり、`XylemUI.Core.Tests` は参照しない。実装の 1 つ目で分かった）
  - `XylemUI.Core.Tests`（上のとおり、ヘッドレスのテストに置く）: `FocusIndex` が作った範囲の外の行をそのフレームで作ってフォーカスすること、`PositionOf`・`IndexAt` が作っていない行の見積もりを返すこと、上に残す行が作る範囲の外でも作られること、交差軸のスクロールで行が箱の内容の幅か求める幅の大きい方になること、横のスクロールのフレームで `layout` が走らないこと、列の仮想化で残る列のセルが作り直されないこと、スナップがページの境目に止まること、ホイールの斜めの量が内側と外側の箱へ軸ごとに届くこと、入れ子にした a11y の木の位置と数と深さ
  - `XylemUI.Primitives.Tests`: キーの表の各行（モードごと、修飾キーごと、端で回らないこと、使えない項目を飛ばすこと）、消えたキーが選択から外れること、閉じた節の中の選択が残ること、Tab で入る行の 3 つの場合、`SelectionRequired`、押した時と離した時の選び方、右押し、囲んで選ぶこと、並べ替えの要求（選んだ行をまとめる、Alt+Up・Alt+Down）、三つの状態のチェックの親と子、ツリーの閉じた時のフォーカス、列のメニューの幅の変更と Esc、FlipView のボタンの見せ方、a11y の表の役と状態と関係
  - `XylemUI.Desktop.Tests`: Selection・SelectionItem のパターン（None の一覧に出ないこと）、TreeItem の兄弟の位置と数と深さ、表の行と列の番号を、UIA のクライアントで読む
  - `XylemUI.Theme.Fluent.Tests`: 表の値、ハイコントラストの上書き
  - golden: 各部品の状態を、明・暗・ハイコントラストで（WARP）
  - 費用（`XylemUI.E2E`）: 上の「測ること」
- **実装の PR の分け方（2 巡目の 1 で決定）:** どの PR も、入れる部品のキーと a11y を同じ PR に持ち、半分だけの機能を出さない（`scope` の規則）
  1. Core の一覧: `VirtualListState` の 2 つの口、行を上に残す口、平らにしたツリーの a11y の入れ子
  2. Core の 2 次元: `VirtualFor` の交差軸のスクロール、列の仮想化、ホイールを軸ごとに渡すこと。PR #1393 で入れた。列の仮想化の型は、その PR の問い 1〜6 で決めた（上の「列の仮想化の Core の形」）
  3. Core のスナップ（ホイールの経路 `WindowInput.Scroll` が 2 と重なるので、2 の後に作った）。形は問い 52〜58 で決めた（上の「Core に足すもの」の 3。記録に無かった細部は PR #1420 の (a)〜(e)）
  4. Primitives: `SelectionModel<TKey>` と ListBox。1 の後。2 つの PR に分ける（実装の 4 つ目の問い 19 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7473855505)）
     - 4a（PR #1138）: `SelectionModel<TKey>`、ListBox の 4 つのモード、キー、a11y、打って探す、開く動作、右押し、Tab、消えたキー、疑似状態 `Selected`
     - 4b（PR #1215）: 囲んで選ぶ、グループの見出しとそれを上に残すこと、`listbox` の E2E の場面と、下の「測ること」の 1〜4 の NativeAOT の Release での測定。4a の後
     - **4b が問うた 5 つ（問い 24〜28）:** 2026-12-07 にオーナーが、問い 27 を除き、すべて推奨のとおりに決めた（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7475946813)）。コメントは問いを 1〜5 と数える。対応は 1→24、2→25、3→26、4→27、5→28 で、4 と 5 はコメントの 1 行にまとめて答えた。問い 27 は PR #1215 のレビューの後に問い直し、オーナーは続きごとに別のグループにする案 (A) に決めた（[PR #1215 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1215#issuecomment-7622685763)）。GTK は 4.18.6 の `gtk/gtklistbase.c`、WinUI は上の版で読んだ
       - **囲みの四角の見た目（問い 24）:** テーマかアプリが四角の要素を `ListBoxOptions.RubberBandLook`（`Func<Element>?`）で渡し、ListBox はそれを行の上に重ねて置く。そのために Core の `VirtualFor` の箱は、行でない絶対配置の子を 1 つ持ち、行の後に描く。null なら四角は描かず、選択だけが働く。GTK は四角を CSS ノード `rubberband` の gizmo として一覧の子にし、テーマが見た目を決める（1738〜1740 行目）
       - **選択を書く時機（問い 25）:** 囲みを動かすたびに、選択をその場で書き換える。今の `Selected` の見た目が囲みの結果を見せる。GTK は離した時に 1 回だけ書き（1949〜1972 行目）、ドラッグ中は囲みの中の行に ACTIVE の状態を付ける（1848〜1878 行目）
       - **修飾キーとモード（問い 26）:** Extended は GTK の表に従う。修飾キーなしは置き換え、Ctrl は足し、Shift は外し、Ctrl+Shift は切り替える（1766〜1805 行目）。修飾キーは押した時のものを使う。Multiple は、行を押すと置き換えずに切り替えるので、修飾キーに関係なく足す
       - **離れて現れるグループのキー（問い 27）:** 同じグループのキーが続く項目を 1 つのグループにする。一度ほかのグループを挟んで同じキーが出たら、その続きも自分の見出しを持つ別のグループとして見せ、項目はすべて出す。変更ごとに `ErrorReporting` へ 1 回知らせる。見出しの行のキーは（グループのキー、そのキーの何回目の続きか）にして、`VirtualFor` のキーが重ならないようにする。WinUI はグループ分けしたソースをそのまま使い（`dxaml/xcp/dxaml/lib/CollectionViewManager.cpp` 38〜46 行目は `IsSourceGrouped` の時に `CreateGroupedView` を呼ぶだけ）、同じ名前の 2 つのグループを別々に見せる。もとの答えはこの扱いを決めていなかったので、PR #1215 のレビューの後に問い直し、2026-12-11 にオーナーが (A) 続きごとに別のグループ（推奨）に決めた（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7622685763)）。退けた案は、見出しを付けずに前のグループへ続ける形（a11y の位置と数が離れた項目をまたぐ）と、2 回目の続きを落とす形（データが黙って欠ける）である
       - **見出しの行を作っていない時の Group の名前（問い 28）:** 名前の無い Group にする（`VirtualOptions.AccessibleItem` の契約どおり）。見出しの行を作っている時は、見出しの中身で labelled-by する。見出しを上に残す設定（既定）では、ビューポートの始めのグループの見出しは必ず作られている。WinUI の `GroupItemAutomationPeer` は名前を返さず、見出しの中身を UIA の子として足す（`dxaml/xcp/dxaml/lib/GroupItemAutomationPeer_Partial.cpp` 88〜93 行目）
     - **一覧のキーの動作（問い 20 で決定）:** `ListAction` を基にした `list::SelectPrevious`・`SelectNext`・`SelectFirst`・`SelectLast`・`SelectPageUp`・`SelectPageDown`・`SelectFocused`・`SelectAll`・`Invoke` で、範囲を広げるか（Shift）と選択を保つか（Ctrl）を動作の値 `Extend`・`Keep` に持ち、キーマップの行が値を決める（zed も値を持つ動作をキーマップに書く、`assets/keymaps/default-windows.json` 1008 行目）。動作の中で今の修飾キーを読む zed の project panel の形（`project_panel/src/project_panel.rs` 3289 行目）は 10 巡目で退けた。キーの文脈は `ListBox`、横の一覧は `ListBox horizontal` で、左右で動く。Ctrl+PageUp・PageDown はタブの行に残す
     - **疑似状態 `Selected`（問い 22 で決定）:** PR #1138 が §2.13 の決まった形のまま入れる。行 PP1 の実装の 2 つ目は、その後に main の版にそろえる。`RareStyles` は 328 から 432 バイトになり、チェックか選んだ行の見た目を持つノードが 104 バイトずつ大きくなる
     - ダブルクリックの開く動作は 2 回目の押下で働く（離した時のクリックの数は 1 なので）
     - 4a で書いた形（PR #1138 の問い 23 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7475673876)）: `VirtualListState.FocusIndex` は、行の根がフォーカスを取れれば、Tab の止まりでなくても根にフォーカスを置き、取れなければ行の中の Tab の順で最初のノードに置く。一覧の行は 1 つを除いて Tab の止まりでなく、前の形では矢印で作った行にフォーカスを置けなかった。`SelectionModel.SelectAll` は Single と None で `InvalidOperationException` を投げ、補集合の `Count` は付いた一覧が知らせる項目の数から数える。`SelectAll` と範囲の選択は、使えない項目も含む。`SelectAll` の後に足した項目は選ばれた扱いになる。ただし、一覧が 0 件になると `SelectAll` は終わり、その後に足した項目は選ばれない（決定、[Issue #1182 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1182#issuecomment-7983176441)。Avalonia は、消えた項目を選択から外す: `SelectionNodeBase.cs` 133〜138 行目）。行は押下でフォーカスを動かさない印（`.KeepsFocusOnPress()`）を持ち、押下のハンドラが選んだ後に行へフォーカスを置く。Core は押下のルートの前にフォーカスを動かすので、そうしないと、起点の無い Shift の押下の範囲が「押す前にフォーカスのあった行から」にならない（PR #1138 のレビューの任意 1）
  5. Primitives: 並べ替えのできる一覧と、チェックや切り替えの付いた行。4 の後。上の「並べ替え」の問い 29〜36 で形を決めた
  6. Primitives: ツリー（平らにする形、開いた節の集合、キー、三つの状態のチェック、上に残る祖先の行）
  7. Primitives: 表（列の定義、列の幅の 3 つの種類、見出しの行、ドラッグとキーボードでの幅の変更）。行 AX4 と 2 の後
  8. Primitives: 列のあるツリー。6 と 7 の後
  9. Primitives: 列で階層を見せる一覧。6 の後
  10. Primitives: FlipView。3 の後。PR #1493
  11. Primitives: PropertyGrid と設定の行。4 の後
  12. Primitives: GridView（キー、a11y、並べ替え。G1〜G9）。行 P02e2 と 4 の後
  13. Theme.Fluent: 全部の部品の見た目と golden、Narrator での実機の確認。6 つの PR に分ける（実装の 13 の問い、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7947556660)）
      - 13a: ListBox と GridView（グループの見出し、囲んで選ぶ四角、並べ替えの動きを含む）
      - 13b: ツリー
      - 13c: 表と列のあるツリー。先に Primitives の見た目の口（上の「表の見た目の口」）を 1 つの小さな PR で足し、見た目の PR をその上に重ねる（作り手の選択。PR の分け方で、アプリからは見えない）
      - 13d: 列で階層を見せる一覧
      - 13e: FlipView
      - 13f: PropertyGrid と設定の行
  - 1・2・3 は互いにファイルが重ならないので、別々の worktree で並べて進める。行 AX4 はこの行の数に入れず、7 の前に入る（1 巡目の 20）
- **名前のある行が決めること:** GridView のキーと a11y は、行 P02e2 の Grill の後の巡（G1〜G9）で決めた（上の「GridView」）。並べ替えの独自の操作は行 P06 と行 P04 の後に足す。ロケールに合わせた打って探す比べ方は行 CL1 である。表の行の番号と数の公開の欄は行 AX4、UIA の Grid と Table のパターンは行 AX2 で出る

**ナビゲーションの組（行 B5。Grill は 3・6・11 巡目（Issue #863・#910・#918）と、行 B5 の Grill の 1 巡目と 2 巡目（Issue #1258））:** §13.1「出す部品の範囲」の組 B5 の部品である。1 巡目の 18 の問いと 2 巡目の 10 の問い（問い 19〜28）は、2026-12-12 にオーナーがすべて推奨のとおりに決めた（オーナーの答えは「すべて推奨のとおり (推奨)」。問いは [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7646486656) と [2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7646696154)、答えは [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7646496579) と [2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7646743950)）。下では、その項に「Q1 で決定」のように問いの番号で書く。Grill の 11 巡目で決まったことは、Issue #918 と `docs/design-decisions.md`「ナビゲーション・知らせ・ダイアログ・メニューの部品（行 B5〜B8）」にあり、ここでは「11 巡目」と書く。問いの答えに無く、この設計が選んだ名前・引数の並び・既定・細部は、設計の PR（#1262）の本文の問い 1〜10 でオーナーに聞き、2026-12-12 にオーナーがすべて推奨のとおりに決めた。問い 2〜10 の答えは [PR #1262 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647053943)、問い 1（P1〜P32 の項を、[表](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647099632) と [その更新](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647150049) のとおりまとめて認める）の答えは [PR #1262 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647168981) にある。PR #1262 のレビューの後に足した 8 項は、2026-12-12 にオーナーがすべて推奨のとおりに決めた（[PR #1262 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)）。下では、その項に「PR の問い N で決定」「[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定」と書く。

比べた版と読み方は、Grill と同じである。WinUI は `.repos/microsoft-ui-xaml` のコミット `3f2cbed9` で、Fluent v9 は `.repos/fluentui` のコミット `1f59fc2` で（`git show 1f59fc2:` で）、Avalonia 12.1.4 と Flutter 3.47.8 は手元の `.repos/` の tag で、AccessKit は accesskit-c 0.23.2 の release の `include/accesskit.h` と `.repos/accesskit` の tag `accesskit_windows-v0.35.2` で、libadwaita 1.7.0 と GTK 4.18.6 は GNOME の GitLab の tag の raw のファイルで読んだ。設計の PR で、下に引いた行をすべて読み直した。WinUI のパスは `controls/dev/` から、Fluent v9 は `packages/react-components/` から、Avalonia は `src/` から、Flutter は `packages/flutter/lib/src/` から書く。

- **部品:** NavigationView、BreadcrumbBar、PipsPager、PagerControl、ステータスバー（`StatusBar`）、タブの一覧（TabOverview）を、Primitives とテーマの両方に置く。Pivot と SelectorBar は部品を作らず、行 B3 の `TabStrip` を指す名前にする（9 巡目、Q25 で決定。下の「Pivot と SelectorBar」）。タイトルバーは行 TB1 の `TitleBar`、ページの積み重ねは行 NS1 である
- **前に要る行:** 行 B3 の Stack・`TabStrip`・SplitView、行 B4 のツリーの受け方、行 B7 の Drawer と Flyout、行 B9 の NumberBox と検索の欄、行 P02d2 の Select、テーマの土台（行 TH1〜TH3）、a11y の役と状態（行 AX1）、キーマップ（行 KM1a〜KM3）、部品の文言（行 LC4）。どの実装の PR が、どの行を待つかは下の「実装の PR の分け方」に書く
- **Core に足すもの:** 3 つある。ノードの layout の後の大きさをシグナルで読む口（`LayoutSizeState`、Q19）と、その値を書いた後に木が変わった時の同じフレームの layout のし直し（Q20）は §3.4.1「layout が出す値を Signal に書く時」と §2.10 に書く。収まらない子を隠す仕組み（Overflow、Q12）は、行 B8 の 11 巡目の案 a の形で、下の「Overflow の仕組み」に書く。「今のページ」の a11y の値（`SemanticsCurrent`、Q17）は §4.4.1「行の例外」に書く。名前の無い値の検査（`Live` と `Orientation` にも足す）と、`XylemUI.Testing` の `AccessibilityNodeInfo.Current` は、実装の 3 つ目でオーナーが決めた（[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7650118782)。§4.4.1「行の例外」、§12.5）

```csharp
// XylemUI.Core の Elements に足す。形は Q19 で決定（ScrollState と同じ、付ける状態の形）。§3.4.1「layout が出す値を Signal に書く時」
public sealed class LayoutSizeState
{
    public IReadOnlySignal<Size> Size { get; }   // 付けたノードの border box の大きさ（論理画素）。layout の後に書き、等しい値は書かない。
                                                 // 隠して layout から外れたノードには書かず、最後の大きさを残す（実装の 1 つ目の問い A）
}
public static Element LayoutSize(this Element element, LayoutSizeState state);   // 別のノードに付いていた状態は、このノードへ移る

// XylemUI.Core の Elements に足す。仕組みは Q12 で決定（行 B8 の 11 巡目の案 a）。名前と口の形は PR の問い 1 で決定
public enum OverflowFrom : byte { End, Start }   // 末尾から隠す（CommandBar、NavigationView の上の形）、先頭から隠す（BreadcrumbBar）
public sealed class OverflowState
{
    public IReadOnlySignal<int> HiddenCount { get; }   // 隠した子の数（「その他」のボタンと区切りは数えない）。layout の後に書く。メニューの中身はこの数から作る（行 B8 の問い 1 の優先の値が入ると、どの子を隠したかを読む口を足す）
}
public static Element OverflowItems(this Element row, OverflowState state, OverflowFrom from = OverflowFrom.End);
public static Element OverflowButton(this Element button);                     // 「その他」「…」のボタンの印。隠した子がある時だけ見せる
public static Element OverflowKeep(this Element item, IReadOnlySignal<bool> keep);   // 隠さない子（上の形の選んだ項目、BreadcrumbBar の最後の項目）

// XylemUI.Core の Accessibility に足す。7 つの値は Q17 で決定。§4.4.1「行の例外」
public enum SemanticsCurrent : byte { None, True, Page, Step, Location, Date, Time }
// AccessibilityInfo に足す: public SemanticsCurrent Current { get; init; }   // None は書かない。名前の無い値は ArgumentOutOfRangeException（実装の 3 つ目で決定）
```

```csharp
// XylemUI.Primitives の Primitive に足す。注に「Q 番号」を書いた形は決定。それ以外の名前・引数の並び・既定は PR の問い 1 で決定
public enum NavigationViewMode : byte { Auto, Left, LeftCompact, LeftMinimal, Top }   // Q1。Auto が既定
public enum NavigationItemKind : byte { Item, Header, Separator }                    // Q5

// 項目は行 B4 の Tree と同じ受け方（Q5）。選択は null を許し、struct と class の 2 つの多重定義（Q6。行 B3 の Accordion と同じ）
public static Element NavigationView<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
    Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren, Signal<TKey?> selected,
    Func<NavigationItemLook<T>, Element> item, Func<IReadOnlySignal<T>, Element> content,
    NavigationViewOptions<T, TKey>? options = null, StackOptions? stack = null) where TKey : struct;   // stack は実装の 10 の問い 5 で足した
public static Element NavigationView<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> roots, Func<T, TKey> key,
    Func<T, IReadOnlySignal<IReadOnlyList<T>>> children, Func<T, bool> hasChildren, Signal<TKey?> selected,
    Func<NavigationItemLook<T>, Element> item, Func<IReadOnlySignal<T>, Element> content,
    NavigationViewOptions<T, TKey>? options = null, StackOptions? stack = null) where TKey : class;

// 状態はシグナルで渡す（行 B3 の TabLook と同じ理由）。IsChildSelected は Q7、Mode は今のモード（Auto を解いた値）
public readonly record struct NavigationItemLook<T>(IReadOnlySignal<T> Item, int Level, NavigationItemKind Kind,
    IReadOnlySignal<bool> IsSelected, IReadOnlySignal<bool> IsChildSelected, IReadOnlySignal<bool> IsExpanded,
    IReadOnlySignal<NavigationViewMode> Mode);

public sealed record NavigationViewOptions<T, TKey> where TKey : notnull
{
    public NavigationViewMode Mode { get; init; } = NavigationViewMode.Auto;   // Q1
    public double CompactModeThreshold { get; init; } = 641;    // Q1。部品の幅がこれ未満なら最小の形（WinUI の既定）。名前は[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定。WinUI は CompactModeThresholdWidth（NavigationView.idl 176〜178 行目）
    public double ExpandedModeThreshold { get; init; } = 1008;  // Q1。これ以上なら左の形（WinUI の既定）。名前は同じく[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定。WinUI は ExpandedModeThresholdWidth（同 179〜181 行目）
    public Func<T, NavigationItemKind>? KindOf { get; init; }  // Q5。null はすべて Item
    public IReadOnlySignal<IReadOnlyList<T>>? FooterItems { get; init; }   // Q5。選択を分け合う 2 つ目の一覧
    public Signal<IReadOnlySet<TKey>>? Expanded { get; init; }  // Q5 の開いた節。null は部品の中に持つ（PR の問い 1 で決定。Fluent v9 の openCategories と defaultOpenCategories）
    public Func<T, bool>? SelectsOnInvoked { get; init; }      // Q7。null はすべて選ぶ
    public Func<T, bool>? IsEnabled { get; init; }             // null はいつも使える。行 B3 の Tabs と同じ形（PR の問い 1 で決定。WinUI は項目ごとの IsEnabled）
    public Signal<bool>? PaneOpen { get; init; }               // Q21。null は部品の中に持つ
    public double OpenPaneLength { get; init; } = 260;         // 開いたペインの幅。値はテーマが渡す（Q22）
    public double CompactPaneLength { get; init; } = 48;       // 細い帯の幅。値はテーマが渡す（Q22）
    public bool Resizable { get; init; }                       // Q3。左の形のペインの幅をドラッグで変える
    public Signal<double>? PaneLength { get; init; }           // Resizable の幅。null は部品の中に持ち、OpenPaneLength から始める
    public Func<Element>? PaneHeader { get; init; }            // Q11 の口
    public Func<Element>? PaneFooter { get; init; }
    public Func<Element>? PaneSearch { get; init; }            // 行 B9 の検索の欄を置く口
    public Func<Element>? Leading { get; init; }               // 上の形の帯の前
    public Func<Element>? Trailing { get; init; }              // 上の形の帯の後ろ
    public Func<Element>? PaneToggleIcon { get; init; }        // 開閉のボタンの中身。ボタンは部品が作る（Q11）
    public Func<Element>? MoreIcon { get; init; }              // 上の形の「その他」のボタンの中身（Q10）
    public Func<IReadOnlySignal<NavigationViewMode>, Element, Element>? Pane { get; init; }   // ペインの箱の見た目。中身を受けて包む
    public Func<SplitterLook, Element>? Splitter { get; init; }   // Resizable の区切りの線（行 B3 と同じ口）
}

public static Element BreadcrumbBar<T>(IReadOnlySignal<IReadOnlyList<T>> items, Func<BreadcrumbItemLook<T>, Element> item,
    Action<T, int> onItemClick, BreadcrumbBarOptions? options = null);   // 最後の項目も押せる（Q14）。項目と添字を渡す（PR の問い 1 で決定。WinUI の ItemClicked の Item と Index）
public readonly record struct BreadcrumbItemLook<T>(IReadOnlySignal<T> Item, IReadOnlySignal<bool> IsCurrent);
public sealed record BreadcrumbBarOptions
{
    public Func<Element>? EllipsisIcon { get; init; }   // 「…」のボタンの中身（Q13）
    public Func<Element>? Separator { get; init; }      // 項目の間の区切りの見た目
}

public enum PagerButtonVisibility : byte { Collapsed, Visible, VisibleOnPointerOver }   // Q15（WinUI の PipsPagerButtonVisibility）
public static Element PipsPager(IReadOnlySignal<int> count, Signal<int> selected, Func<PipLook, Element> pip,
    PipsPagerOptions? options = null);
public readonly record struct PipLook(int Index, IReadOnlySignal<bool> IsSelected);
public sealed record PipsPagerOptions
{
    public SemanticsOrientation Orientation { get; init; } = SemanticsOrientation.Horizontal;   // Q28
    public int MaxVisiblePips { get; init; } = 5;    // Q15
    public bool Wrap { get; init; }                  // Q15。既定 off
    public PagerButtonVisibility PreviousButton { get; init; } = PagerButtonVisibility.Collapsed;   // Q15
    public PagerButtonVisibility NextButton { get; init; } = PagerButtonVisibility.Collapsed;
    public Func<Element>? PreviousIcon { get; init; }   // 前と次のボタンは部品が作り、中身だけを受ける（PR の問い 1 で決定。WinUI は点と前後のボタンの Style を受ける、PipsPager.idl 61〜65 行目）
    public Func<Element>? NextIcon { get; init; }
}

public enum PagerDisplayMode : byte { Auto, Select, NumberBox, ButtonPanel }   // Q16
public enum PagerEdgeButton : byte { Visible, HiddenOnEdge, Hidden }          // Q16
public static Element PagerControl(IReadOnlySignal<int> pageCount, Signal<int> selected, PagerControlOptions? options = null);   // pageCount の -1 は総数が分からない（Q16）
public readonly record struct PageButtonLook(int Index, IReadOnlySignal<bool> IsSelected);
public sealed record PagerControlOptions
{
    public PagerDisplayMode DisplayMode { get; init; }   // 既定 Auto（Q16）
    public PagerEdgeButton FirstButton { get; init; }    // 既定 Visible（PR #1262 の再レビューの任意 2 でオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7649000925 ）。WinUI 3f2cbed の PagerControl.idl 54 行目の FirstButtonVisibility は既定の印を持たず（51 行目の NumberOfPages は持つ）、PagerControl.xaml にも Setter が無いので、列挙 PagerControlButtonVisibility（15〜20 行目）の最初の値の Visible になる
    public PagerEdgeButton PreviousButton { get; init; }
    public PagerEdgeButton NextButton { get; init; }
    public PagerEdgeButton LastButton { get; init; }
    public Func<PageButtonLook, Element>? PageButton { get; init; }   // 番号の列の 1 つのボタンの見た目
    public Func<Element>? EllipsisLook { get; init; }                // 番号の列の省いた所
    public Func<Element>? FirstIcon { get; init; }      // 4 つのボタンの中身（実装の 7 つ目の問い 7 で決定（[2026-12-21](https://github.com/YUKIKEDA/XylemUI/pull/1504#issuecomment-7901897284)））。null なら «・‹・›・» の文字
    public Func<Element>? PreviousIcon { get; init; }
    public Func<Element>? NextIcon { get; init; }
    public Func<Element>? LastIcon { get; init; }
}

public static Element StatusBar(Element content);   // 役 Status（11 巡目）。配置はアプリ

// TabOverview の形は Q18 と Q27 で、絵の仕組みは Q29〜Q32 で、カードの見た目に絵を渡す 2 つの欄は PR #1267 の問い H で決まった（下の「タブの一覧」）
public static Element TabOverview<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Signal<TKey> selected,
    Signal<bool> isOpen, Func<T, string> searchText, Func<TabCardLook<T>, Element> card, Element child,
    TabOverviewOptions<T>? options = null) where TKey : notnull;   // options の型引数は決定（#1258 の TabOverview の問い 2、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）。閉じる口が項目を受けるため
public readonly record struct TabCardLook<T>(IReadOnlySignal<T> Item, IReadOnlySignal<bool> IsSelected,
    Element Thumbnail,                     // 部品が作る絵の要素（PR #1267 の問い H）
    IReadOnlySignal<bool> HasThumbnail,    // 絵を描き終えているか。false の間、見た目は題名のカードを出す
    IReadOnlySignal<bool> IsClosable,      // 以下 2 つは行 B3 の TabLook<T> と同じ形。決定（#1258 の TabOverview の問い 2、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）
    Element? CloseButton);                 // 部品が作る閉じるボタン。閉じる口が無ければ null
public sealed record TabOverviewOptions<T>
{
    public Action? CreateTab { get; init; }   // 新しいタブのボタン（Q18 のアプリの口）。null はボタンを作らない
    public Func<Element>? CreateTabIcon { get; init; }   // 新しいタブのボタンの中身（設計の 3 つ目の PR #1352 の問い 19 で決定）
    public Func<T, bool>? IsClosable { get; init; }      // 以下 3 つは行 B3 の TabStripOptions と同じ名前と型。決定（#1258 の TabOverview の問い 1、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）
    public Action<T>? CloseRequested { get; init; }
    public Func<Element>? CloseButton { get; init; }     // カードの閉じるボタンの中身。見た目は TabCardLook<T>.CloseButton から置く
}
```

- **見た目の口:** Primitives の部品は見た目を持たない（§13.1）。アプリが見た目を渡す所は、NavigationView の `item`・`Pane`・`PaneToggleIcon`・`MoreIcon`・`Splitter` と Q11 の 5 つの口、BreadcrumbBar の `item`・`EllipsisIcon`・`Separator`、PipsPager の `pip` と前と次のアイコン、PagerControl の `PageButton`・`EllipsisLook`、TabOverview の `card` である。NavigationView の子の Flyout（Q8）とペインの Drawer（Q2）の箱は、行 B7 の `Flyout`・`Drawer` の口のとおり Context の見た目で受ける（PR の問い 1 で決定）。PagerControl の Select と NumberBox は、行 P02d2 と行 B9 の部品の見た目のままにする
- **スレッドと `ToString`:** 部品の関数は UI スレッドで呼ぶ（§2.12）。options の record と見え方の record struct は、§0.1「record の文字」の形の `ToString` を書く（行 TH3）

**NavigationView（11 巡目。形は Q1〜Q11・Q21 で決定）:**

- **モード（Q1 で決定）:** `Mode` は `Auto`・`Left`（左）・`LeftCompact`（左の細い形）・`LeftMinimal`（左の最小）・`Top`（上）で、既定は `Auto` である。`Auto` は部品自身の幅で、`ExpandedModeThreshold`（1008）以上なら左、`CompactModeThreshold`（641）未満なら最小、その間なら細い形にする。WinUI も既定は Auto で（`NavigationView/NavigationView.idl` 261〜262 行目）、閾値は 641 と 1008（同 176〜181 行目）、自分の `SizeChanged` の幅で `UpdateAdaptiveLayout` を呼ぶ（`NavigationView/NavigationView.cpp` 200・1550〜1554 行目、決め方は 1642〜1671 行目）。Avalonia の `DrawerPage` は閾値を 1 つだけ持ち、既定の 0 は切り替えない（`Avalonia.Controls/Page/DrawerPage.cs` 88〜89・1031〜1036 行目）。Flutter の `NavigationRail` は、広げるかどうかをアプリの bool で受ける（`material/navigation_rail.dart` 143 行目）
  - 幅は Core の `LayoutSizeState`（Q19）で読み、`Computed` で 3 つの区分に変えて、区分が替わった時だけ木を変える（Q19）。木の形（帯から Drawer へ）が変わるので layout の中では決められず、区分をまたぐフレームだけ同じフレームでもう一度 layout する（Q20。§3.4.1「layout が出す値を Signal に書く時」）。窓の幅で決めないのは、ほかのパネルと並べた時に閾値がずれるためである
  - `LayoutSizeState` は部品の根のノードに付ける（[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定）。根の幅は親が渡す幅で決まり、帯か Drawer かに依らないので、区分を替えた後の 2 回目の layout で幅は変わらず、繰り返しは 2 回目で終わる。アプリが根の幅を区分に依らせると、区分が 1 回の layout ごとに替わり得る。その時は §3.4.1 の上限（最初の layout を含めて 10 回。実装の 1 つ目の問い B で決定、[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7650786893)）で止まり、残りは次のフレームに回る。隠したタブの中の NavigationView には大きさを書かず、最後の幅を残すので、隠しても形は替わらない（問い A、同じコメント）
  - 0 の幅（最初の layout の前）は、WinUI と同じく最小の形にしない（`width > 0 && width < CompactModeThresholdWidth()`、`NavigationView.cpp` 1651 行目）。最初の layout の前の区分は細い形として作る（PR の問い 1 で決定）
- **ペインの形（Q2 で決定）:** 左の形は、行 B3 の SplitView の上に、場所を取るペイン（`OpenPaneLength`）として置き、中身を押す。左の形で閉じると、細い帯（`CompactPaneLength`）に縮み、やはり中身を押す。細い形は細い帯を場所を取って置き、開くと、細い帯の上に行 B7 の Drawer（モーダル）として開いたペインを重ねる。最小の形は帯を持たず、開くと Drawer として重ねる。WinUI は Compact を `CompactOverlay`、Expanded を `CompactInline`、Minimal を `Overlay` にし（`NavigationView.cpp` 3172〜3186 行目）、重ねる形は押下で閉じ（2069〜2073 行目）、Tab をペインの中に閉じ込める（5111〜5131 行目）。Fluent v9 の `Drawer` の `type` は `'inline' | 'overlay'`（`react-drawer/library/src/components/Drawer/Drawer.types.ts` 20 行目）で、NavDrawer はその上にある
  - WinUI と違う所: WinUI は重ねたペインの後ろを暗くしない。B7 の Drawer は、一番下のモーダルとして背景を塗る（下の「ダイアログとフライアウトの組」の「重ねた時の背景」）。Drawer の背景の押下と Esc で閉じ、フォーカスを Drawer の中に閉じ込めるのは B7 のとおりである
- **開閉の状態（Q21 で決定）:** 開閉は `PaneOpen`（`Signal<bool>?`。null なら部品の中に持つ）である。左の形に入ると開く。ただし利用者が開閉のボタンで閉じていた時は開かない。左の形から細い形へ移ると閉じる。WinUI の `IsPaneOpen`（`NavigationView.idl` 175 行目）、Expanded に入ると `!m_wasForceClosed` なら `OpenPane`（`NavigationView.cpp` 1684〜1690 行目）、Expanded から Compact で `ClosePane`（1692〜1697 行目）、ボタンで閉じると `m_wasForceClosed = true`（1872〜1882 行目）と同じである。上の形にはペインが無く、`PaneOpen` を読まず、書きもしない（PR の問い 1 で決定）。WinUI は上の形に入ると `ClosePane` で閉じ（`NavigationView.cpp` 4956 行目）、開閉のボタンを隠す（4929 行目）。書かないのは、アプリが渡したシグナルを部品が書き換えないためで、左の形へ戻った時は上の Q21 の規則で開く
  - 「利用者が閉じた」の印は部品の中に持つ（[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定）。部品が区分の切り替えで書いた false のほかの閉じ（開閉のボタン、Drawer の Esc と背景の押下、アプリが `PaneOpen` に書いた false）で付け、開いた時に外す。WinUI も、窓の大きさで SplitView が閉じた時のほかの閉じ（API で閉じた時を含む）を `m_wasForceClosed` にし、開くと外す（`NavigationView.cpp` 4882〜4904 行目の `OnIsPaneOpenChanged`）
  - 細い形と最小の形の Drawer で、子を持たない項目を選ぶと Drawer を閉じる（[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定）。WinUI も、左の形（Expanded）でない時に子を持たない項目を押すとペインを閉じる（`NavigationView.cpp` 5390〜5396 行目の `ClosePaneIfNeccessaryAfterItemIsClicked`、1125 行目から呼ぶ）
- **幅のドラッグ（Q3 で決定）:** `Resizable` は既定 off で、on なら左の形の開いたペインと中身の間に行 B3 の SplitView の区切りを置き、`PaneLength` に幅を書く。細い形と最小の形の Drawer は区切りを持たない（PR の問い 1 で決定）。WinUI は `OpenPaneLength`（320）と `CompactPaneLength`（48）だけを持ち（`NavigationView.idl` 195〜200 行目）、ドラッグで変えられない
- **中身（Q4 で決定）:** `content` を行 B3 の Stack に渡し、選んだキーの中身だけを見せる。初めて選んだ時に作り、以後は `Hidden` で保って Scope を止める（行 B3 の「Stack」。Tabs と同じ）。選択が null なら Stack は何も見せない（Q6）。行 NS1 のページの積み重ねは、各中身の中に置く。WinUI は 1 つの `ContentPresenter` を持ち（`NavigationView/NavigationView.xaml` 405 行目）、GTK の `GtkStackSidebar` は別の `GtkStack` を切り替える（`gtk/gtkstacksidebar.c` 70 行目）
- **項目（Q5 で決定）:** 項目は行 B4 の Tree と同じ形（`roots`・`key`・`children`・`hasChildren`、開いた節は `Signal<IReadOnlySet<TKey>>`）で受ける。`roots` と `children` は、行 B4 のツリーと同じく `ListSignal<T, TKey>` の差し替えも受ける（行 P02e3 の問い 12、§3.4「並びの一部の差し替え」）。見出しと区切りは `KindOf`（Item・Header・Separator）で同じ一覧に置く。下の項目は、選択を分け合う 2 つ目の一覧（`FooterItems`）である。組み込みの「設定」の項目は持たず、アプリが下の一覧に置く。WinUI は見出しと区切りを別の型にし（`NavigationView.idl` 377・384 行目）、`FooterMenuItems`（182 行目）、`PaneFooter`（184 行目）、既定 true の `IsSettingsVisible`（189〜190 行目）を持ち、設定の項目は `TKey` の外の `SettingsItem`（205 行目）になる
- **何も選ばない状態（Q6 で決定）:** 選択は `Signal<TKey?>` で null を許す。WinUI の NavigationView は選択を必須にしない（`NavigationViewAutomationPeer.cpp` 34〜36 行目）。Flutter の `selectedIndex` も `int?` である（`navigation_rail.dart` 176 行目）。選んだキーが一覧から消えた時は、選び直さずに null にする（PR の問い 2 で決定。行 B3 の Tabs の選び直しは、何も選ばない状態を持たない部品の規則である）
- **子を持つ項目（Q7 で決定）:** 押すと、選んだうえで開け閉めを切り替える。選ばない項目は `SelectsOnInvoked` で示す。閉じた親の中に選んだ子がある時は、見えている一番深い祖先の `IsChildSelected` を true にし、その祖先に `aria-current=page` を付ける。WinUI の `SelectsOnInvoked` は既定 true で（`NavigationView.idl` 337〜338 行目）、押すと選択と開け閉めをし（`NavigationView.cpp` 1100〜1124 行目）、印は見えている一番深い祖先に付ける（6141 行目からの `FindLowestLevelContainerToDisplaySelectionIndicator`）。Fluent v9 の NavCategoryItem は開け閉めだけで（`react-nav/library/src/components/NavCategoryItem/useNavCategoryItem.tsx` 83〜87 行目）、閉じていて選んだ子を含むと `aria-current=page` にする（90〜92 行目）
- **細い形と上の形の子（Q8 で決定）:** ペインを閉じた細い形の一番上の項目の子と、上の形の項目の子は、行 B7 の Flyout に出す（WinUI の `ShouldRepeaterShowInFlyout`、`NavigationView/NavigationViewItem.cpp` 1080〜1083 行目）。Flyout の中で子を持たない項目を選ぶと Flyout を閉じ、子を持つ項目は Q7 のとおり開け閉めして Flyout を開いたままにする（PR の問い 1 で決定）。WinUI も、子を持たない項目を選んだ時だけ閉じる（`CloseFlyoutIfRequired`、`NavigationView.cpp` 385〜414 行目、1129 行目から呼ぶ）
- **上の形であふれた時（Q10 で決定）:** 帯を下の「Overflow の仕組み」の上に作る。収まらない項目は末尾から「その他」のメニュー（行 B7 の Flyout の中の一覧）へ移す。メニューの中の項目を選ぶと、その項目に `OverflowKeep` を付けて帯に残し、代わりに帯の末尾の項目がメニューへ移る。WinUI も選んだあふれの項目を主の一覧へ移す（`NavigationView.cpp` 354〜382 行目の `SelectandMoveOverflowItem`、4244 行目の `MoveItemsToPrimaryList`）。帯の中のスクロール（行 B3 の `TabStrip` の形）にしないのは、WinUI も Fluent v9 もメニューへ逃がし、スクロールでは項目の数が一目で分からないためである
- **上の形の置き方（#1262 のレビューが挙げた、まだ書いていない動き。設計の 3 つ目の PR #1352 で、点ごとに問い 5-1〜6-6 として聞き、2026-12-13 にオーナーがすべて推奨の (a) を選んだ）:** WinUI 3f2cbed9 の上の形の帯にそろえる
  - 帯の並び（決定（#1352 の問い 5-1、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ））: 左から `Leading`、`PaneHeader`、項目の帯（「Overflow の仕組み」の箱）、「その他」のボタン、伸びる空き、`PaneSearch`、`PaneFooter`、`FooterItems` の一覧、`Trailing` の順に 1 行に置く。WinUI の上の帯は 1 つの Grid（`NavigationView/NavigationView.xaml` 214 行目の `TopNavGrid`）で、列 2 に `PaneHeaderOnTopPane`（227 行目）、列 3 に項目（232 行目の `TopNavMenuItemsHost`）、列 4 に「More」のボタン（239 行目）、伸びる列 5 に `PaneCustomContentOnTopPane`（274 行目）、列 6 に検索の欄（275〜276 行目の `TopPaneAutoSuggestBoxPresenter`）、列 7 に `PaneFooterOnTopPane`（278 行目）、列 8 に下の項目（280 行目の `TopFooterMenuItemsHost`）を置く。上の形に入ると、`PaneHeader`・`PaneCustomContent`・`PaneFooter` を左の形の置き場から帯の置き場へ移し（`NavigationView.cpp` 4959〜4961 行目の `SwapPaneHeaderContent`）、下の項目を帯の右端の一覧に渡す（同 924〜926 行目）。XylemUI は `PaneCustomContent` を持たない（Q11）ので、その列は空きだけにする。`Leading`・`Trailing` は XylemUI の口（Q11）で、帯の両端に置く
  - 下の項目: 帯の右端の 2 つ目の一覧で、Overflow の箱の外に置く（決定（#1352 の問い 5-2、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ））。あふれさせない（決定（#1352 の問い 5-3、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ）。`NavigationView.cpp` 4524〜4541 行目は主の一覧の項目だけを移す）。WinUI も下の項目を、あふれを扱う主の一覧（`TopNavMenuItemsHost`）と別の一覧に置く。選択は主の一覧と分け合い（Q5）、Tab の止まりは一覧ごとに 1 つ（Q9）のままである
  - 見出し: 帯の中に、項目の間の文字としてそのまま出す（決定（#1352 の問い 6-1、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ））。フォーカスを取らず、役は左の形と同じ Heading（`Level` 3）である。WinUI の見出しは上の形で状態 `TopMode`（`NavigationViewItemHeader.cpp` 67 行目）になり、余白を `12,0` にするだけで（`NavigationView.xaml` 557〜559 行目、`NavigationView_themeresources.xaml` 230 行目）、文字は帯に残る。帯の見出しの余白は、XylemUI も `12,0` にする（決定（#1352 の問い 6-2、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ））
  - 区切り: 帯の中では縦の線にし、「その他」のメニューの中では横の線にする（決定（#1352 の問い 6-3、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ））。縦の線は幅 1、高さ 24、余白 `3,0,4,0` である（決定（#1352 の問い 6-4、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ））。a11y の木に載せない（P18）のは左の形と同じである。WinUI の区切りは、帯の主の一覧と下の一覧では `VerticalLine`、ほかでは横の線にする（`NavigationViewItemSeparator.cpp` 22〜27 行目。寸法は `NavigationView.xaml` 589〜595 行目と `NavigationView_themeresources.xaml` 224・249 行目）
  - あふれ: 見出しと区切りも、項目と同じく並びの順で「その他」のメニューへ移る（決定（#1352 の問い 6-5、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ））。WinUI も、帯から移す項目を添字と幅だけで選び、見出しと区切りを除かない（`NavigationView.cpp` 4533〜4537 行目。型を見るのは数を数える `TopNavigationViewDataProvider.cpp` 356〜361 行目だけ）
  - 見出しと区切りの置き方: 主の一覧と下の一覧のどちらでも、項目の並びの中のその位置に置く（決定（#1352 の問い 6-6、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 ））。WinUI は主の一覧を 1 つの `ItemsRepeater`（`NavigationView.xaml` 232 行目）に同じデータで並べ、下の一覧の区切りも縦の線にする（`NavigationViewItemSeparator.cpp` 23 行目の TopFooter）
  - **実装の 5 つ目の細部（PR #1487 の問い T1〜T5。2026-12-20 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1487#issuecomment-7888681773 ）:**
    1. 帯に残す項目（T1）: 選んだ項目か、選んだ項目を下に持つ一番上の項目に `OverflowKeep` を付ける。選択が主の一覧に無い時（何も選ばない時と、下の項目を選んだ時）は、帯の最初の子に付ける。WinUI も、子を選ぶと一番上の祖先を帯へ移し（`NavigationView.cpp` 4282〜4294 行目の `SelectOverflowItem`）、どの項目も残らなくなる時は最初の項目を残す（4590〜4603 行目の `KeepAtLeastOneItemInPrimaryList`）
    2. 帯の数え方（T2）: 帯の主と下の一覧は役 Tab（向きは横）で、`SizeOfSet` は帯が見せている項目の数、項目の `PositionInSet` は帯の中で見せている項目の順である。見出しで数え直さない。WinUI は帯の一覧の見えている項目だけを数え、見出しで数え直す（`NavigationViewItemAutomationPeer.cpp` 279〜310 行目）。AccessKit は数を入れ物から読み（accesskit_consumer の `node.rs` 629〜641 行目）、帯の項目は Overflow の箱の子なので見出しごとの Group の箱に入れられず、数え直すと数と順が合わなくなる
    3. 「その他」のメニューの中（T3）: 隠した子を帯の順に、左の形と同じ一覧（List・ListItem、見出しの後は Group）で並べ、子を持つ項目はメニューの中で開け閉めする。メニューの中で子を持たない項目を選ぶと、メニューを閉じる。WinUI はメニューの中の項目も TabItem にする（`NavigationViewItemAutomationPeer.cpp` 238〜242 行目の `IsOnTopNavigation` は TopOverflow を含む）が、縦に並ぶメニューの一覧なので左の形にそろえた。子をメニューの中で開くのは WinUI と同じである（`NavigationViewItem.cpp` 1080〜1083 行目の `ShouldRepeaterShowInFlyout` は帯の主の一覧だけ）
    4. 「その他」のボタン（T4）: 部品が作るボタンで、中身を `MoreIcon` で受ける。Tab の止まりを 1 つ持ち、帯の左右の矢印は届かない。メニューはボタンの下に右の端をそろえて出す（WinUI の `NavigationView.xaml` 241 行目の `BottomEdgeAlignedRight`）。ツールチップは名前と同じ `moreButtonTooltip` である（`NavigationView.cpp` 548〜553 行目）
    5. 見た目の関数が知る置き場所（T5）: 帯とメニューの項目は同じ `item` の関数で作り、`NavigationItemLook.Mode` はどちらも `Top` である。区切りを帯で縦、メニューで横に描く（#1352 の問い 6-3）には、見た目の関数が置き場所を知る必要がある。PR #1394 の問い 10（`NavigationItemLook` に入れるペインの状態）と一緒に、実装の 9 つ目（Fluent の見た目）で決める（T5 は、この PR では決めず実装の 9 つ目へ送ることを決めた）
- **ペインの口とボタン（Q11 で決定）:** 口は `PaneHeader`・`PaneFooter`・`PaneSearch`・上の形の帯の `Leading`・`Trailing` である。開閉のボタンは部品が作り、中身のアイコンを `PaneToggleIcon` で受ける。名前は行 LC4 の文言（下の「文言」）で、行 B3 の閉じるボタンと同じ形である。戻るボタンは持たず、行 NS1 が `PaneHeader` か中身の側に置く。WinUI は戻るボタン（`NavigationView.idl` 244〜248 行目）、`PaneHeader`・`PaneCustomContent`・`ContentOverlay`（264〜268 行目）、`AutoSuggestBox`（206 行目）、`IsPaneToggleButtonVisible`（191〜192 行目）を持つ。戻る履歴を NavigationView に入れる形は 11 巡目で退けた
- **a11y とキー（Q9 で決定）:** 下の「a11y の役と状態」と「キー」の表のとおりである。選択はフォーカスに付いて動かない。WinUI の `SelectionFollowsFocus` の既定も Disabled である（`NavigationView.idl` 271〜272 行目）

**Overflow の仕組み（Q12 で決定。行 B8 の 11 巡目の案 a。口の形は PR の問い 1 で決定）:** 横（縦）に並べる箱の子を、layout が順に測り、収まらない子を同じ layout のパスで決めて隠す。Flutter の text selection toolbar は、子を順に測りながら収まらない最初の位置を同じ layout で決める（`material/text_selection_toolbar.dart` 430・442・499〜500 行目。行 B8 の 11 巡目）。行 B5 の設計と実装の 1 つ目で作り、行 B8 の CommandBar はこれを使う（Q12）

- 箱は `OverflowItems(state, from)` で印を付ける。子のうち `OverflowButton` の印の付いた 1 つが「その他」（BreadcrumbBar では「…」）のボタンで、ほかの子が項目である。layout は、すべての項目が収まればボタンを隠す（ボタンに `OverflowKeep` が付いていれば隠さず、収まるかを比べる幅にボタンも入れる。行 B8 の実装の 3 つ目）。収まらなければ、まずボタンと `OverflowKeep` が true の項目の幅を取り、残りの項目を、隠す側の反対から順に、収まる所まで置く（`from` が `End` なら先頭から、`Start` なら末尾から）。収まらない項目は、隠す側から数えて連続する（`OverflowKeep` の項目を除く）。行 B8 の実装の 3 つ目（CommandBar）で、項目ごとの優先の値 `OverflowPriority(int)` と、子ごとに隠したかを読む `OverflowItemState` を足した（行 B8 の設計の PR #1327 の問い 1'b と、[Issue #1324 の問い B-1・B-2](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7847659965)）。どちらかを付けた子が 1 つでもある箱は、値の小さい項目から隠し、隠す項目は連続しなくなる。どちらも付けない箱は、上の連続した隠し方のままである（§13.1「メニューとツールバーの組」の CommandBar の「項目ごとのあふれる順」）。この置き方は[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定
- `OverflowKeep` のシグナルは layout が読まない（layout の中のシグナルの読みは不変条件の違反、`ReactiveRuntime.cs` 105 行目）。Effect がその値をノードの印に写し、layout は印を読む。`Hidden` と同じ形である
- 隠した項目は、そのフレームの layout の結果として `Hidden` と同じに扱う。描かず、当たらず、Tab で止まらず、a11y の木に載せない。フォーカスのある項目が隠れたら、フォーカスをボタンへ移す（PR の問い 3 で決定）
- 実装の PR で決めた細部（[実装の PR #1278 の問い](https://github.com/YUKIKEDA/XylemUI/pull/1278#issuecomment-7650913225)でオーナーが決定）:
  - 項目の幅: 仮の主軸の大きさに外側の余白を足した幅で、項目の間に箱の間隔を数える（問い 1）。Flutter の OverflowBar も間隔を足して比べ（`widgets/overflow_bar.dart` 489〜490 行目）、WinUI の CommandBar は余白を含む DesiredSize を引く（`CommandBar_Partial.cpp` 2901〜2903 行目）
  - 幅が決まらない時（問い 3）: max-content の制約では全部の項目が収まり、min-content の制約ではボタンと `OverflowKeep` の項目だけが残る。幅が auto の箱は、与えられた幅の中で決め、最大の幅で抑える。最低 1 つの項目を残すのは部品の側で、`OverflowKeep` を使う（WinUI の NavigationView は少なくとも 1 項目を残す、`NavigationView.cpp` 4469〜4476 行目）
  - 書き方の誤り（問い 4・5・7・8）: flex でない箱と、子を折り返す箱（flex-wrap）は `ArgumentException` を投げる。印を付けた後に `SetStyle` でそういう style を与えた時も、同じ `ArgumentException` を投げる（PR #1278 のレビューの指摘。PR #1362 で入れた）。逆向きの箱（`*-reverse`）は受け、`OverflowFrom` の端は子の並びの端とする。逆向きの横の箱では、`End` が隠す末尾の子は左（見た目の先頭）にある。状態を別の箱に付けると、前の箱から外れ、前の箱は隠した子をまた見せる。`OverflowButton` の印が複数あれば、すべてをボタンとして扱う
  - フォーカスのあるボタンが隠れたら（問い 6 と[その補い](https://github.com/YUKIKEDA/XylemUI/pull/1278#issuecomment-7651034399)）、ボタンにいちばん近い見えている項目へフォーカスを移す。`End` の箱では子の並びで最後の見えている項目、`Start` の箱では最初の見えている項目である。移せなければフォーカスを失う。WinUI の CommandBar も、並べ替えの後に、移った先へフォーカスを戻す（`CommandBar_Partial.cpp` 4048 行目からの `RestoreCommandBarElementFocus`）
  - 付け替え（問い 9）: `OverflowButton` と `OverflowKeep` の印はノードについて回り、別の箱へ移しても残る。Avalonia の `DynamicOverflowOrder` も要素の値である（`CommandBar/CommandBarButton.cs` 29〜30・75 行目）。layout が付けた「隠した」の印は、親から外す時に消す
- `OverflowState.HiddenCount` は、ほかの layout が出す値と同じく layout の後の batch で書く（§3.4.1「layout が出す値を Signal に書く時」）。子ごとの `OverflowItemState.IsHidden` も同じ batch で書く（行 B8 の実装の 3 つ目）。帯の layout はこの値を読まない。メニューが閉じている間は、値を書いても木は変わらず、2 回目の layout は無い。メニューが開いている間は、この数から中身を作る Effect がメニューの木を変え、Q20 の繰り返しでもう一度 layout する。案 b との違いは、帯のどの子を隠すかが 1 回目の layout で決まることで、帯が古い形で 1 フレーム出ることも、帯の子を測り直すことも無い
- 向き: Fluent v9 の `priority-overflow` も、隠す向きを `'start' | 'end'` で持ち、既定は `end` である（`priority-overflow/src/types.ts` 4・141〜145 行目）。項目ごとの優先の順（Fluent v9 の `priority`、同 25〜28 行目。Avalonia 12.1.4 の `CommandBar`、WinUI の `DynamicOverflowOrder`）は、行 B8 の設計の PR #1327 の問い 1 で Fluent v9 の形を足すと決め、行 B8 の実装の 3 つ目で入れた（§13.1「メニューとツールバーの組」の CommandBar）
- 費用: 案 a と案 b の 20 項目のツールバーの比べ（行 B8 の 11 巡目の残り）は、行 B5 の実装の 2 つ目で測った（`docs/benchmarks/b5-overflow.md`）。NativeAOT の Release で、隠す・戻すが毎フレーム起きる大きさの変更の layout とその後の段の和は、案 a が 2.3〜2.7 µs、案 b が 15.5〜17.1 µs だった。案 b の隠すフレームの 1 回目の layout は、前のフレームの項目を見せたまま狭い幅に詰めて測り直す（layout が走るノードは、案 a の平均 8 に対して 41）。a11y の木が無い時は、どちらも割り当ては 0 である。a11y の木がある時は、どちらも、戻ったノード（項目か、「もっと」のボタン）1 つにつき、a11y の節を作る 280 B を割り当てる。`LayoutStyle.Hidden` で隠したノードが戻る時と同じ割り当てで、main でも同じだった（#1279）

**BreadcrumbBar（11 巡目。形は Q13・Q14 で決定）:**

- **隠す項目（Q13 で決定）:** 「Overflow の仕組み」の `OverflowFrom.Start` の上に作り、最後の項目に `OverflowKeep` を付ける。幅が足りない時は根から順に隠し、根も隠す。隠した項目は、先頭の「…」のボタンを押すと出る行 B7 の Flyout に、下向きで並べる。WinUI も「…」を 0 番目の子にし（`Breadcrumb/BreadcrumbLayout.cpp` 51 行目）、最後の項目から収まる所まで見せ、根（1 番目）も隠す（158〜189 行目）。Flyout は下に出す（`Breadcrumb/BreadcrumbBarItem.cpp` 489〜524 行目）。Fluent v9 は数で切り、根を残す（`maxDisplayedItems` 6、`overflowIndex` 1。`react-breadcrumb/library/src/utils/partitionBreadcrumbItems.ts` 1〜2・30〜46 行目）が、根の名前が長いと今の場所に近い項目が先に隠れる
- **役と最後の項目（Q14 で決定）:** 帯は役 Navigation、項目は役 Button である。最後の項目も押せて、ほかの項目と同じく `onItemClick` を呼ぶ。何をするかはアプリが決める。最後の項目に `aria-current=page`（`SemanticsCurrent.Page`）を付け、`IsCurrent` を見た目の関数へ渡す。WinUI は項目を Button にし（`Breadcrumb/BreadcrumbBarItemAutomationPeer.cpp` 37〜40 行目）、最後の項目にも同じクリックを付け（`BreadcrumbBarItem.cpp` 124〜131・190〜193 行目）、違いは見た目の状態「Current」だけである（402〜405 行目）。Fluent v9 は今の項目を `aria-current=page` と `aria-disabled` にする（`react-breadcrumb/library/src/components/BreadcrumbButton/useBreadcrumbButton.ts` 60〜61 行目）が、それではエクスプローラーのように最後を押して読み直す使い方ができない
- **キー（Q14 で決定）:** 帯の Tab の止まりは 1 つで、外から入ると「…」（見えている時）か最初の見えている項目へ行く。左右で動く。WinUI も入る先を「…」か 1 番目にし（`Breadcrumb/BreadcrumbBar.cpp` 370〜391 行目）、左右で動く（514〜560 行目）。Fluent v9 の既定は項目ごとに Tab で止まる（`useBreadcrumb.ts` 19 行目の `focusMode = 'tab'`。`'arrow'` は 71〜80 行目）が、PipsPager などの 1 つの止まりとずれる
- 端では回らない（PR の問い 5 で決定。ほかの組は回ることを添えて問い直し、オーナーは回らないままにした、[PR #1262 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647630891)。不整合は `docs/design-decisions.md` の B5 の節に書いた）。WinUI の `MoveFocusNext`（`BreadcrumbBar.cpp` 487〜505 行目）と `MoveFocusPrevious`（462〜485 行目）は `MoveFocus`（427〜460 行目）に任せ、`MoveFocus` のループ（441 行目）は先頭か末尾を越えると終わって false を返す
- **実装の 6 つ目の細部（PR #1494 の問い C1〜C5。2026-12-21 にオーナーが決定、[PR #1494 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1494#issuecomment-7897114482)）:**
  - 「…」の一覧は、隠した項目を今の場所に近い順に並べる（C1 で決定）。WinUI の `CloneEllipsisItemSource` は隠した項目を逆順に写す（`Breadcrumb/BreadcrumbBarItem.cpp` 279〜299 行目）。Fluent v9 の一覧は根からの順である
  - 「…」の一覧は、「+N」の一覧（§13.1「そのほかの組」）の `OverflowList` をそのまま使う（C2 で決定）。一覧は名前「Overflow」の Dialog の中の List で、項目は ListItem、上下・Home・End で動いて端で止まる。項目を押すと一覧を閉じてから `onItemClick` を呼ぶ（WinUI の `OnClickEvent`、`BreadcrumbBarItem.cpp` 712〜734 行目）。WinUI は一覧の項目を Button にして PositionInSet を付ける
  - `Separator` が null なら区切りを置かない。シェブロンは Fluent のテーマが渡す（C3 で決定）。区切りは支援技術から外し（WinUI の `BreadcrumbBar.xaml` 313〜314 行目の Raw、Fluent v9 の `aria-hidden`）、最後の項目の区切りは隠す（WinUI の LastItem の状態、90 行目）。`EllipsisIcon` が null なら「…」の文字を出す。「…」のボタンは役 Button で、名前とツールチップは辞書の `MoreButtonTooltip`（「More」。WinUI の `Resources.resw` 120〜121 行目）
  - 帯の項目に PositionInSet と SizeOfSet を付けない（C4 で決定）。上の役の表のとおりで、新しい文言も足さない。WinUI は見えている項目に付ける（`ReIndexVisibleElementsForAccessibility`）
  - 一覧は「…」のボタンの下に、中央をそろえて出す（`PopupPlacement` の `Anchor` と `Gravity` が `Bottom`。C5 で決定。作者の推奨の左の辺をそろえる形は採らなかった）。WinUI の Flyout も `FlyoutPlacementMode::Bottom` で中央にそろう（`BreadcrumbBarItem.cpp` 522 行目）。下に収まらなければ上へ返し、横は窓の中へずらす（§7.3「置き場所」の調整。WinUI の Popup も Bottom から Top へ代え、窓の中へずらす）
  - Tab の止まりは、フォーカスが帯の中にある間はフォーカスのある項目に付き、帯を出ると「…」か最初の見えている項目に戻る。Shift+Tab で帯を出られるようにするためで、WinUI がフォーカスを受ける時に入る先を決め直す（370〜391 行目）のと同じ結果になる
  - フォーカスのある項目を layout が隠すと、フォーカスは「…」へ移る。「…」は Tab の止まりでない時もあるので、Core の `OverflowItems` の箱は、移す先の子の中に Tab で止まるノードが無ければ、フォーカスを取れる最初のノードへ移す（`FocusManager.FocusAnyIn`）

**PipsPager（11 巡目。形は Q15・Q28 で決定）:**

- 点の帯は役 List、点は役 ListItem で SelectionItem を持つ（AccessKit の `ListBox`・`ListBoxOption`。§4.4.1 の「選択」）（Q15 で決定）。Tab の止まりは 1 つで、外から入ると選んだ点へ行く（WinUI の `PipsPager/PipsPager.cpp` 590〜604 行目）。矢印はフォーカスだけを動かし（同 175〜187 行目）、Enter・Space・押下で選ぶ（同 360〜370 行目の Click）。Avalonia は矢印と Home・End で選ぶ（`Avalonia.Controls/PipsPager/PipsPager.cs` 294〜319 行目）が、1 つ動くたびにページが替わり、重いページでは押し続ける間ずっと読み込みが走る。WinUI の役は Menu（`PipsPagerAutomationPeer.cpp` 49〜51 行目）だが、点は MenuItem ではなく、「メニュー」と読まれる。Avalonia の役は List である（`Avalonia.Controls/Automation/Peers/PipsPagerAutomationPeer.cs` 59〜61 行目）
- options は `MaxVisiblePips`（既定 5。Avalonia の `PipsPager.cs` 48〜49 行目と WinUI の `PipsPager.idl` 50〜51 行目）、`Wrap`（既定 off）、前と次のボタン（`Collapsed`・`Visible`・`VisibleOnPointerOver`、既定 `Collapsed`。WinUI の `PipsPager.idl` 56〜59 行目）である（Q15）
- 向きは横と縦の両方で、既定は横である（Q28。WinUI の `PipsPager.idl` 53〜54 行目。縦の点の寸法は `PipsPager/PipsPager_themeresources.xaml` 96〜97 行目）。縦では上下の矢印で動く
- `MaxVisiblePips` を超える点は、選んだ点が帯の中央に来るように帯の中をスクロールする（PR の問い 1 で決定）。WinUI は選んだ点を中央へ寄せ（`PipsPager/PipsPager.cpp` 240〜252・268 行目の `ScrollToCenterOfViewport`）、Avalonia 12.1.4 も選んだ点を中央に置く位置を計算する（`Avalonia.Controls/PipsPager/PipsPager.cs` 509〜539 行目の `ScrollToSelectedPip`）

**PagerControl（11 巡目。形は Q16・Q24 で決定）:**

- 表示の形は `Auto`・`Select`（行 P02d2 の Select）・`NumberBox`（行 B9）・`ButtonPanel`（番号のボタンの列）の 4 つである。`Auto` は 10 ページ未満なら Select、10 以上と総数が分からない時は NumberBox にする（WinUI の `PagerControl/PagerControl.cpp` 57・267〜278 行目）。番号の列は、8 ページ未満なら全部を出し、以上なら「1 2 3 4 5 … n」のように省く（同 524〜558 行目）。最初・前・次・最後のボタンは、それぞれ `Visible`・`HiddenOnEdge`・`Hidden` を選ぶ（`PagerControl.idl` 15〜20・54〜57 行目）。総ページ数が分からない時（`pageCount` が -1）も扱う（`PagerControl.cpp` 526〜528 行目）（Q16）
- 役は List で、番号の列のボタンは ListItem と SelectionItem にする（Q16 の答え。PipsPager と同じ）。WinUI は Menu と Selection（`PagerControlAutomationPeer.cpp` 21・51 行目）である
- 「Page [欄] of N」は、1 つの文「Page {page} of {count}」を自前の鍵に置き、差し込みの位置で分けて、その間に NumberBox か Select を置く（Q24）。WinUI のように「Page」と「of」の 2 つの鍵に分けると（`PagerControl/Strings/en-us/Resources.resw` 133・137・145 行目）、語順の違う言語で正しい語順を作れない。WinUI の日本語の訳は「of」を「/」にしている（`ja-JP/Resources.resw` 145 行目）。行 LC3 の辞書には、差し込みの位置で文を分けて出す口が無い（§4.11 と `src/XylemUI.Core`・`src/XylemUI.Generators` を `Split`・`Segment`・`Parts`・`Interpolat` で探した。当たったのは数や日付の差し込み（`FormattedNumber` など）と、生成器の中の `MessagePart` で、生成した辞書の関数は文全体を 1 つの文字列か `NodeTextWriter` に書く（`src/XylemUI.Generators/MessagesWriter.cs` 560〜626 行目））ので、Q24 のとおり LC3 に口を足す（口の形を設計の 3 つ目の PR で書くことは PR の問い 9 で決定）。口の形は、この行の設計の 3 つ目の PR #1352 の問い 2・3 で決めた（2026-12-13）。ARB の差し込みの `type` に `Element` を足し、生成した書き手の版がその位置で欄を §4.8 のインラインの要素として文字の葉に置く（§4.11「差し込みの型」の「要素の差し込み」）。PagerControl は `Text((ref NodeTextWriter w) => strings.PagerPageOf(ref w, box, count))` のように、欄を先に作って 1 つの文字の葉に書く。総数が分からない時（-1）は、別の鍵「Page {page}」の文（下の「文言」）を使う（設計の 3 つ目の PR #1352 の問い 9 で決定）。WinUI も、総数が分からない時は後ろの文と総数を隠す（`PagerControl/PagerControl.xaml` 136〜140 行目）。1 つの鍵の中で総数が分かるかを `select` で分ける形（Flutter の `pageRowsInfoTitle`、`material/material_localizations.dart` 105・1162〜1165 行目）は、`Element` の差し込みを `select` の中に置けない（問い 3 で決定、XYLEM031）ので採れない。欄の a11y の名前は、WinUI と同じく変わらない「Page」にし、今の番号は欄の値（Value・RangeValue）で読ませる（設計の 3 つ目の PR #1352 の問い 10 で決定）。WinUI は欄に「Page」の名前を付ける（`PagerControl.cpp` 129・140 行目、`Strings/en-us/Resources.resw` 132〜135 行目）。今のページを入れた文（「Page 3 of 10」）を名前にすると、ページを替えるたびに名前が変わり、値と二重に読まれる

- **実装の 7 つ目の細部（実装の 7 つ目の PR #1504 の問い 1〜21。2026-12-21 にオーナーが推奨のとおりに決めた、https://github.com/YUKIKEDA/XylemUI/pull/1504#issuecomment-7901897284 ）:**
  - PipsPager の総数が 0 未満なら、点を 0 個にする（問い 1）。Avalonia は負の数を 0 にする（`Avalonia.Controls/PipsPager/PipsPager.cs` 361〜368 行目）。WinUI の既定 -1（`PipsPager.idl` の `NumberOfPages`）は「数が分からない」で、点を `MaxVisiblePips` だけ出し続ける
  - `MaxVisiblePips` が 1 未満なら `ArgumentOutOfRangeException` を投げる（問い 2）。WinUI は 0 で点を出さない
  - 帯は点を 1 個の単位で動かし、選んだ点を中央に置き、端では端の点に寄せる（問い 3。Avalonia の `ScrollToSelectedPip`、`PipsPager.cs` 507〜539 行目と同じ単位）。WinUI は画素で中央に寄せる（`PipsPager.cpp` 240〜252 行目の `ScrollToCenterOfViewport`、呼ぶのは選択が変わった時の 268 行目とテンプレートを当てた時の 484 行目）。フォーカスのある点が窓の外に出たら、その点が入るまで窓を動かす。これは WinUI と違う（問い 3 で決定）。WinUI はフォーカスで起きる BringIntoView を止める（`PipsPager.cpp` 663〜676 行目の `OnPipsAreaBringIntoViewRequested` は、揃えの比が NaN の、自分で始めていない要求を Handled にする）ので、矢印で窓の外の点へ動いたフォーカスは、選ぶまで見えない
  - 前と次のボタンは、進めない時と、`VisibleOnPointerOver` でポインタもキーボードのフォーカスも無い時に、不透明度 0 で場所を保つ（問い 4。WinUI の Hidden の状態は Opacity 0、`PipsPager.xaml` 19〜47 行目）。ボタンはその間もフォーカスを取れる
  - `Wrap` はボタンだけに効き、矢印は端で止まって祖先へ渡す（問い 5。WinUI の前と次のボタンの押下、`PipsPager.cpp` 522〜565 行目。矢印は 160〜190 行目で回らない）
  - 横の帯は上下の矢印を、縦の帯は左右の矢印を取らない（問い 6）。これは WinUI と違う。WinUI は向きによらず Left と Up を前、Right と Down を次にする（`PipsPager.cpp` 175〜187 行目）
  - PagerControl の 4 つのボタンの中身を `PagerControlOptions` の `FirstIcon`〜`LastIcon` で受け、null なら «・‹・›・» の文字を出す。PipsPager の前と次の既定の文字は、横で ‹・›、縦で ˄・˅ である（問い 7）
  - 総数が分からない時（-1）、最後のボタンを隠し、次のボタンは使えなくならない（問い 8。WinUI の `PagerControl.xaml` 136〜140 行目）。Select は 100 ページを出す（問い 9。`PagerControl.cpp` 58 行目）
  - 番号の列の「…」は支援技術から外す。番号のボタンに部品は名前を付けず、PositionInSet にそのページの番号、帯の SizeOfSet に総数（分からない時は 0）を置く（問い 10。上の文言の表の「番号のボタンには文言を足さない」）。これは WinUI と違う。WinUI は「Page n」を名前にする（`PagerControl.cpp` 714〜731 行目、728 行目の `SetName`）
  - 既定の番号のボタンの文字は、言語によらずラテンの数字で書く（問い 11）
  - 選んだページが範囲の外なら、両方の部品とも `selected` へ範囲の中の値を書き戻す（問い 12。WinUI の `PipsPager.cpp` 400〜430 行目、`PagerControl.cpp` 281〜288・313〜325 行目）
  - 番号の列の形が変わる選択（「1 2 3 4 5 … 20」から「1 … 10 11 12 … 20」へ）は、新しく出す番号のボタンを作り、消える分を捨てるので割り当てる（問い 13。`docs/benchmarks/b5-pager-status.md`）。形が変わらない選択と矢印は割り当てない
  - NumberBox の形の選択は、NumberBox が値の文字を文字列で作り直す 24 B を割り当てる（問い 14。行 B9 の NumberBox の形で、この部品は足していない）
  - 欄を差し込んだ文字の葉の a11y の名前は、U+FFFC を外し、役の無い差し込みの要素の文字をその位置に入れる（問い 15。Core の `AccessibilityTree` の名前のたたみ）。英語は「Page of 12」、日本語は「/ 12 ページ」になり、欄はその後ろの子の節として「Page」の名前で読まれる
  - 帯の Tab の止まりは、帯が作った項目と捨てた項目の数を読み直す。木のフォーカスの順（`ActionDispatch.TrackOrder`）を読むと、木のどこかで子がつながるたびに全部の帯が止まりを書き直し、1,000 個を作る時間が個数の 2 乗で増えた（JIT の実行で 1,000 個が 1.04〜2.02 秒、替えた後は 265 ms。100 個は替えた後 8.8 ms。問い 16。`docs/benchmarks/b5-pager-status.md`）。帯の項目は 1 つずつ使えなくなったり隠れたりしないので、止まりは使えるかを問わない
  - 総数が変わっても、Select と NumberBox の欄を残し、NumberBox の上限と Select の項目と、欄の周りの文「of N」をその場で替える（問い 20）。欄で打ちかけた文字と欄のフォーカスは残る。WinUI と同じ形である（`PagerControl.cpp` 281〜311 行目の `OnNumberOfPagesChanged`、299・307 行目の `Maximum` と、419〜440 行目の `FillComboBoxCollectionToSize`）。口は、上の「文字の入力の組」の `NumberBoxOptions.Range` と、シグナルの選択肢を受ける `Select` である。欄を作り直すのは、`Auto` で総数が 10 をまたぎ、Select と NumberBox が入れ替わる時だけである。WinUI もこの時は 2 つの欄の見える方を替える（`PagerControl.cpp` 267〜278 行目の `UpdateDisplayModeAutoState`）
  - 総数が分からない時の Select は 100 ページを出し、選んだページが一覧の最後に届くたびに 100 ページを足す（問い 21）。一覧は縮めない。選んだページが外から一覧より後に書かれた時も、そのページが最後でなくなるまで足す。これは WinUI と違う。WinUI は 100 で止め、名前の `c_infiniteModeComboBoxItemsIncrement`（`PagerControl.cpp` 58 行目）に反して増やさない（405〜411 行目で 100 未満の時だけ 100 まで埋め、選んだページが 100 を越えた時は 330〜335 行目で ComboBox の選択を替えない）。足すのは選んだページで決め、開いた一覧のフォーカスが最後の行に来ただけでは足さない（PR #1504 の問い 25 で決定（[2026-12-21](https://github.com/YUKIKEDA/XylemUI/pull/1504#issuecomment-7903490745)）。WinUI は足さないので、足し方そのものが WinUI と違う）
  - 行 LC3 の `Element` の差し込みの細部（生成器の 6 つの選び方）は問い 17、欄の名前「Page」を欄のフォーカスを取るノード（Select の箱、NumberBox の中の文字の欄）に付けることは問い 18、ステータスバーが設定を持たず、中身を 1 つの箱に入れて役 Status を付けるだけであることは問い 19 である

**ステータスバー（11 巡目）:** 役 Status（ライブリージョンの既定は Polite、§4.4.1 の役の表）を付けるだけの Primitive で、配置と中身はアプリに任せる。中の文字の変化は、Status の節の名前のたたみとライブリージョンで読まれる

**Pivot と SelectorBar（9 巡目。Q25 で決定）:** 独自の部品を作らない。SelectorBar は単独の `TabStrip` で、中身はアプリが出す。Pivot は Tabs（`TabStrip` と Stack）に Fluent v9 の `TabList` の下線の見た目（行 B3 の「テーマ」の表）を付けたものの名前である。WinUI の `SelectorBar` は `Items`・`SelectedItem`・`SelectionChanged` だけを持つ（`SelectorBar/SelectorBar.idl` 31〜38 行目）。WinUI の Pivot は Phone の API（`dxaml/phone/idl/Microsoft.UI.Xaml.Phone.idl` 376・378・380 行目の `IsLocked`・`IsHeaderItemsCarouselEnabled`・`PivotItemLoading`）を持つが、別の部品にすると、中身の保ち方と Scope の止め方が Stack の外にもう 1 つでき、行 B3 の「帯と中身」と §13.1「同じ機能は 1 つに数える」に反する。Gallery（行 G1）の Pivot と SelectorBar のページは、この 2 つの組み合わせを見せる

**中身のタッチのスワイプ（Q26 で決定。測ってから決める）:** 中身をタッチのスワイプで隣のページへ動かすかは、測ってから決める。Stack が隣のページを描きながら指に付いて動かす試しの費用（隠したページの Scope を戻して描くフレームの時間と割り当て）を、この行の設計の 3 つ目の PR で測り、Tabs・Stepper・NavigationView・Pivot に共通の `StackOptions` の設定として入れるかをオーナーに聞く。Pivot だけに入れる形は、同じ機能が Stack の外に 1 か所できるので採らない（Q26）。Flutter の `TabBarView`（`material/tabs.dart` 2213 行目）は払ってページを替える。D14 の範囲の決定は「横に払う操作」をタッチとモバイルが前提の形として外した（`docs/design-decisions.md`「デザインシステム / Gallery」）。Q26 はそれより後の新しい決定で、測った後に中身のスワイプを入れることを妨げない。D14 の項にもそう書いた（PR の問い 8 で決定）

- **測ったこと（設計の 3 つ目の PR、`docs/benchmarks/b5-swipe.md`）:** 2,002 ノードのページを 20 個持つ Stack の試作で、NativeAOT で測った。指に付いて動くフレーム（`move`）は、2 つのページを描くだけで、layout は 0.1 µs、フレームは 344〜398 µs、割り当ては 0 だった。ドラッグの最初のフレーム（`start`）は 889〜1,145 µs で、今の Stack がページを替えるフレーム（`switch`、761〜1,004 µs）に、2 つ目のページを描く分（約 170〜240 µs）を足したものである。離したフレーム（`commit`・`cancel`）は 234〜288 µs だった。隠している間に中身が変わったページでは、Scope を戻すフレームに 200 個の文字の形を作り直す費用（layout 約 2.5〜2.9 ms）が乗るが、これは今の Stack の `switch` でも同じだけ払っている。スワイプで新しく増える費用は、2 つ目のページを描く分だけである。`move` の最大は、0 B で回収の無いフレームでも、6 回ずつの 2 度の測りを合わせて 527〜12,908 µs と回によって変わり、2 つの段で §11.3 の 120 Hz の予算（8.33 ms）を超えた（12,908 µs と 9,007 µs）。そのフレームでも場面のスレッドが CPU を使った時間は 511〜616 µs で、残りはスレッドが CPU の上にいなかった時間である（スレッドのサイクルで分けた。他のプロセスかスレッドに CPU を取られたか、カーネルで待ったかは、まだ分けていない）。場面のコードの仕事が予算を超えたのではないので、判断には p50 を使う
- **入れ方（入れることと、隣のページを見せる時は設計の 3 つ目の PR #1352 の問い 4 で決定。装置・判定・既定は問い 11〜13 で決定。2026-12-13 にオーナーが推奨のとおりに決めた、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669036193 と https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669112768 ）:** `StackOptions` に `Swipe` を足し、Tabs・Stepper・NavigationView・Pivot は、受けた `StackOptions` をそのまま Stack に渡す
  - 隣のページは、ドラッグの最初のフレームで見せ、Scope を戻す。指を離して半分の前なら、隠して止め直す。止めたまま描く形は、ドラッグの間に古い中身を見せ、離した時に中身が跳ぶ。費用は `commit` に移るだけで、和は変わらない。WinUI の Pivot は、指で動かしている間だけ隣の項目を見せ（`dxaml/phone/lib/Pivot_Partial.cpp` 1083〜1103 行目）、Avalonia 12.1.4 はドラッグの始めに隣のページを測って並べる（`src/Avalonia.Controls/VirtualizingCarouselPanel.cs` 1154〜1159 行目）。どちらも生きた中身を見せる
  - 受けるのはタッチとペンだけで、マウスのドラッグでは動かさない（設計の 3 つ目の PR #1352 の問い 11 で決定）。§7「タッチとペンのドラッグ（I1b）」がスクロールの箱を動かす装置と同じにする。Avalonia の `SwipeGestureRecognizer` はタッチとペンだけを既定で受け（`src/Avalonia.Base/Input/GestureRecognizers/SwipeGestureRecognizer.cs` 50〜51・114〜116 行目。マウスは `IsMouseEnabled` の既定 false）、WinUI の Pivot はタッチだけを受ける（`Pivot_Partial.cpp` 3749 行目）。Flutter の既定のドラッグの装置もマウスを含まない（`widgets/scroll_configuration.dart` 29〜36・120 行目）
  - 離した時は、半分を越えたか、払う速さが閾値を越えたら次のページへ進む（設計の 3 つ目の PR #1352 の問い 12 で決定）。速さの測り方は §7「タッチとペンのドラッグ（I1b）」の速さの追跡器と同じものを使う。Flutter の `PageView` と同じ形である（`widgets/page_view.dart` 590〜597 行目。速さが許容を越えたら半ページ分を足して丸める）。Avalonia は 0.25 の距離と 800 の速さで進む（`VirtualizingCarouselPanel.cs` 65〜67 行目）
    - 払う速さの閾値は、§7 の流す条件（速さが 50 論理画素毎秒を越え、動きが 18 論理画素を越える）にそろえる。行 B4 の実装の 3 つ目（Core のスナップ）の問い 55 で、オーナーがスナップの箱を離した時の閾値をこの条件に決め、スワイプもこれにそろえると決めた（2026-12-19、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7857471337)。§3.4.1「スナップ」）。比べた候補は、Flutter の `PageView` が使う許容 $1 / (0.05 \cdot s)$ と Avalonia の 800 である。実装の 10 は、この条件で実装した。速さの追跡器は最後の 100 ms の点だけを読むので、その間に 18 論理画素を越えるには毎秒 180 論理画素ほどが要り、ここでは動きの条件のほうが先に効く。テスト（`StackSwipeTests`）は、条件のすぐ下（毎秒 167、読む点の動きが 16）とすぐ上（毎秒 200、動きが 20）で半分の前に離した 2 つの点の列を、偽の時計で入れ、下では戻り、上では進むことを確かめる。半分を越えて離した遅い点の列では進むことも確かめる
    - 流す条件を越えた時は、速さの向きで決める。払う向きなら進み、逆の向きなら、半分を越えていても戻る。Flutter の `PageScrollPhysics` は、速さの向きに半ページを足して丸める（Flutter 3.38.0 の `widgets/page_view.dart` 587〜595 行目。GitHub の tag を読んだ。手元の `.repos/flutter` にはこのファイルが無い）
  - 既定は切る（設計の 3 つ目の PR #1352 の問い 13 で決定）。スワイプは選んだページを変えるので、ページの中にポインタを捕まえずにタッチで描く面があると、アプリが知らないうちにページが替わる。Avalonia の `Carousel.IsSwipeEnabled`（`src/Avalonia.Controls/Carousel.cs` 23〜24 行目、既定 false）と Fluent v9 の Carousel の `draggable`（既定 false）も既定で切る。Flutter の `TabBarView`（`material/tabs.dart` 2213 行目）と WinUI の Pivot は既定で払える
  - ページの中の要素とどちらが指を取るか（ジェスチャの競合）は、§7「タッチとペンのドラッグ（I1b）」の規則のままにする。スワイプする Stack は、横の軸を持つスクロールする箱と同じく、経路の bubble で Move を受ける。押した点からの $|\Delta x|$ が 18 論理画素を超え、その向きに隣のページがあり、まだどの箱もドラッグを取っていない時に、Stack がドラッグを取る。取ったら、押したノードに Cancel を送り、キャプチャを取る
    - ページの中の横にスクロールする箱は、Stack より内側なので、先に Move を受ける。その向きにまだ動ける範囲があれば、箱がドラッグを取り、Stack は動かない。範囲の端に着いていれば箱は取らず、Stack が取る。ドラッグの途中で、箱から Stack へ渡すことはしない（§7 の「範囲の端に着いても外の箱へは渡さない」と同じ）
    - 縦にスクロールする箱は $|\Delta y|$ で測るので、先に 18 を超えた軸の方がドラッグを取る。斜めの指は、横が先に超えれば Stack、縦が先なら縦の箱になる
    - スライダーのように押下でポインタを捕まえる部品の上では、その部品が勝つ（§13.1 の「Slider」と同じ。スクロールする箱の中でも、閾値を越えたドラッグは押下を捕まえた中の部品のものになる）
    - Flutter も同じく内側が勝つ。Move は当たった経路の最も内側から順に配られ（`gestures/binding.dart` 506 行目、`gestures/hit_test.dart` 144〜147 行目）、閾値を最初に越えて受け入れた認識器が勝つ（`gestures/arena.dart` 226〜240 行目）ので、`PageView` の中の横の `Scrollable` は端でも外へ渡さない。Avalonia 12.1.4 の Carousel は、動き始めの差の大きい方の軸に固定して、斜めのドラッグを 1 つの軸で扱う（`VirtualizingCarouselPanel.cs` 1102〜1107 行目）。WinUI は、中の `ScrollViewer` が端で外へつなぐ設定（`IsHorizontalScrollChainingEnabled`、`dxaml/xcp/dxaml/lib/ScrollViewer_Partial.cpp` 688〜697 行目）を持つが、XylemUI の §7 は端で渡さない形を選んでいる
  - **実装の 10 の決定（2026-12-21 にオーナーがすべて推奨のとおりに決めた。[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7909454636)）:** 実装の PR を書く間に出た 8 問と、作者の提案 1 つである
    - 問い 1（Stack だけで払った時の選択）: `Signal<TKey> selected` を受ける Stack の多重定義を足す。読むだけの `IReadOnlySignal<TKey>` の版に `Swipe = true` を渡すと `ArgumentException` にする。払った先のキーを書けないからである。退けた案は、実行時に型を調べる形と、`selected` の型を変える形である。Avalonia 12.1.4 の Carousel は `SelectedIndex` を自分で書く（`VirtualizingCarouselPanel.cs` 1086 行目）
    - 問い 2（離した後）: §3.4.1「スナップ」と同じ Flutter の既定のばね（質量 0.5、硬さ 100、減衰比 1.1）で、離した位置と速さから行き先まで動かし、止まったフレームでキーを書く。止まる条件もスナップと同じで、行き先まで $1/s$ 論理画素の内に入り、速さが $1/(0.05 \cdot s)$ を下回った時である。ばねの途中でタッチかペンが Stack を押すと、ページをその場で掴み、その指がまた動かす。離せば、改めて進むか戻るかを決める（Flutter の `PageView` のばねの下の hold）。退けた案は、離した時にキーを書く形と、離したフレームで跳ぶ形（設計の 3 つ目の試作）である。Flutter の `TabBarView` はスクロールの終わりで index を書き（Flutter 3.38.0 の `material/tabs.dart` 2351〜2353 行目）、Avalonia は終わりのアニメーションの後で `SelectedIndex` を書く（`VirtualizingCarouselPanel.cs` 1424〜1431 行目）。行 B4 の FlipView も、ページが止まった時に今のキーを書く
    - 問い 3（Motion）: 払って変わった選択には `StackOptions.Motion` を走らせない。ページはもう指とばねで動いている。退けた案は、止まった後で Motion も走らせる形である。Motion の動きの途中（出る子がいる間）は、払う操作を始めない（下の「実装の 10 の細部の決定」の 1）
    - 問い 4（Tabs と Stepper の隣のページ）: 項目の順で次の、利用者が選べる項目である。`IsEnabled` が false の項目と、`IsLinear` で選べない段は飛ばす。キーが飛ばすのと同じである。端で回らない。退けた案は、すぐ隣だけを見る形と、Ctrl+Tab のように端で回る形である。Avalonia の Carousel は `SelectedIndex` ± 1 で、使えない項目を持たない（`VirtualizingCarouselPanel.cs` 1215 行目）。Stack だけの時は、項目の順で次の項目である
    - 問い 5（NavigationView の口）: Tabs と Stepper と同じく、`options` の後ろに `StackOptions? stack = null` を足した。退けた案は `NavigationViewOptions.Stack` である
    - 問い 6（NavigationView の隣のページ）: 木を深さ優先でたどった順（ルート、その子、最後に `FooterItems`）で、押しても選ばない項目（見出し、区切り、`SelectsOnInvoked` が false、`IsEnabled` が false）を飛ばす。ペインと節を開いているかで順は変わらない。最小の形では、ペインは閉じている。退けた案は、同じ親の項目だけの形と、ルートだけの形である。WinUI と Fluent v9 の NavigationView に払う操作があるかは確かめていない
    - 問い 7（切り取り）: `Swipe` のある Stack は、いつも中身を自分の箱で切り取る（`Overflow.Clip`）。ドラッグの間、隣のページが箱の外にはみ出すからである。Flutter の `PageView` と `TabBarView` の既定も `Clip.hardEdge` である（Flutter 3.38.0 の `widgets/page_view.dart` 695 行目、`material/tabs.dart` 2092 行目）。退けた案は、ドラッグの間だけ切り取る形（始めと終わりで overflow を変えるので layout が要る）と、切り取らない形である
    - 問い 8（型）: `bool Swipe { get; init; }` で、既定は false である。Avalonia の `Carousel.IsSwipeEnabled` と同じ形である（`Carousel.cs` 23〜24 行目）。退けた案は、軸などを持つ record である。設計は横の $\Delta x$ だけを使う
    - 作者の提案: ドラッグかばねの途中で、アプリかキーが選択を変えた時と、項目が変わった時は、払う操作を捨てる。ページを元の場所に置き直し、隣のページを隠して止め直し、新しい選択をふつうに出す。退けた案は、払う操作を続ける形である
  - **実装の 10 の細部の決定（作者の提案を、2026-12-21 にオーナーが 5 点とも提案のとおりに決めた。[PR #1536 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1536#issuecomment-7911826456)）:**
    1. `Motion` の動きの途中（出る子か入る子が動いている間）には、払う操作を始めない
    2. 払う向きは、ドラッグを取った時の向きの 1 つに決める。逆の向きへは 0 で止め、反対の隣のページは見せない
    3. 進んで止まった時に、前のページにフォーカスがあれば、フォーカスを新しいページへ移す
    4. 押したノードには Cancel を送る（ボタンの Click は出ない）。中のスクロールの箱は、端に着くまでドラッグを取る。Slider はスワイプに勝つ
    5. ばねで動いている途中にタッチかペンが押すと、ページを掴む。§3.4.1「スナップ」の箱と同じ動きである
  - **実装の形（実装の 10）:** Core の `WindowInput` が、スクロールの箱のドラッグと同じ道で、Stack の箱をドラッグの受け手にする。受け手は Core の内部の `ISwipeHost` で、`UiTree.SetSwipeHost` で箱に付ける。経路の bubble で、押した点からの $|\Delta x|$ が 18 を越え、その向きに隣のページがあり、まだどの箱もドラッグを取っていない時に、Stack がドラッグを取る。取ったら押したノードに Cancel を送り、キャプチャを取る。ドラッグの最初のフレームで、隣のページを見せて Scope を戻す。隣のページは、待っている子と同じく Stack の layout の外で上端に置き、Stack の幅にする。2 つのページは変形（`SetTransform`）で指に付いて動くので、layout は要らない。ばねは、スナップの箱と同じく `WindowInput` がフレームごとに進める。スクロールの箱と同じく、スワイプする Stack の箱は、子が受けない所でもポインタを受ける（当たりの領域を書く）。何も描かないページの上でも払えるようにするためである。スワイプする箱は、ノードの入力の旗（`NodeInput.Swipes`）で印を付け、ほかの当たりの領域の理由と同じく `WritesHitRegion` の 1 つとして読む。受け手そのものは木の辞書に置き、ドラッグを取る時だけ引く。最初の版は描くノードごとに辞書を引いたので、1 つのページを描く段が main より 18〜39 µs 伸びた（`docs/benchmarks/b5-swipe.md`「main との比べ」）。止まったフレームで、戻った時は隣のページを隠して止め直し、進んだ時は前のページを隠して止め、前のページにフォーカスがあれば新しいページへ移してから、キーを書く。ばねはフレームの layout の後で進むので、ページを隠す layout は次のフレームで走る（`docs/benchmarks/b5-swipe.md` の `commit_after`・`cancel_after`）

**タブの一覧（TabOverview。形は Q18・Q27 で決定。絵の仕組みは Q29〜Q32 で決定）:**

- libadwaita の `AdwTabOverview` と同じく、行 B3 の Tabs の項目を格子に並べ、各タブの縮小した絵を出す。選んだタブだけ毎回描く。題名で探す欄と、新しいタブのボタン（アプリの口 `CreateTab`）を置く（Q18 で決定）。libadwaita 1.7.0 の `src/adw-tab-overview.c` 44〜63 行目のドキュメントが、選んだタブ以外の止まった絵、題名・tooltip・`keyword` で探すこと、`create-tab` を書く。ほかのタブの絵は、一覧を開いた時に描いたものである。Q18 は「最後に見えていた時の絵を保つ」としたが、絵を持つ期間（Q29）と描く時（Q30）で改めた
- **絵の仕組みの決定:** Grill の 3 巡目（問い 29〜32）で、2026-12-12 にオーナーがすべて推奨のとおりに決めた（[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7648067960)）。この PR を書いた後で出た細部（PR #1267 の問い A〜H）も、同じ日にオーナーがすべて推奨のとおりに決めた（[PR #1267 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1267#issuecomment-7648334849)）。その後の問い J〜L も同じ日に推奨のとおりに決まった（[PR #1267 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1267#issuecomment-7648603292)）。その項に「問い A で決定」のように書く。数はスパイク #1259 の Result（NativeAOT の Release、RTX 3060 Ti、10 回の中央値の中央値と最大、1,011 ノードのページ、窓は 1920 × 1080 の論理 px）から書く。退けた形は `docs/design-decisions.md` の「ナビゲーションの組の細部（行 B5）」にある
- **絵を持つ期間（Q29 で決定）:** 絵は一覧を開いている間だけ持ち、閉じたら捨てる。一覧を閉じている時の増分は 0 である。libadwaita は絵をページがある限り持つ（`src/adw-tab-view.c` 1350〜1352 行目の dispose でだけ捨てる）。#1259 では、100 % の 20 枚で GPU のメモリが記述から数えて 11.3 MB、アダプタの数えで 15.2 MB 増え、ハードウェアの D3D11 でもプロセスのプライベートメモリがアダプタの数えと 1 % 以内で同じだけ増えた。§11 のアイドルのプライベートメモリの目安 64 MB（`docs/design/11-acceptance.md` 148 行目。今は 57.1〜59.4 MB）を、持ち続ける形は超える
- **描く時（Q30 で決定）:** 一覧を開いた時に、フレームごとに約 4 ms ずつ、見える枠から順に描く。まだ描いていない枠は、題名のカードを出す。1 枚を描く増分は、隠したタブの layout を除いて 0.64〜0.69 ms（表示リストを作る CPU 581〜625 µs、Draw の CPU 41〜43 µs、GPU 0.018〜0.024 ms）で、開いたフレームで全部描くと、layout を除いて 20 枚で 13.0〜17.0 ms、50 枚で 32〜44 ms になり、1 フレームに収まらない。libadwaita は、開く時に印の付いたページを見える状態に戻して allocate し直し（`adw-tab-view.c` 4728〜4741 行目）、そのフレームでまとめて描く（同 2217〜2252 行目の `adw_tab_view_snapshot`）
  - 分け方（問い G で決定）: 時間で区切る。1 枚ずつ描き、描いた時間の和が約 4 ms に達したら、そのフレームの分を止める。1 フレームに少なくとも 1 枚描く。決まった枚数にしないのは、1 枚の時間が機械とページで変わるためである
  - 順（問い F で決定）: フレームごとに、そのとき見えていてまだ描いていない枠を先に描き、残りは格子の順に描く。描き終える前にスクロールした時は、次のフレームから新しく見えた枠が先になる。libadwaita は 1 フレームでまとめて描くので、順を持たない
  - 選んだタブ（問い A で決定）: 一覧を開いている間、一覧のフレームごとに、同じ口で枠に描き直す（Q18 の「選んだタブだけ毎回描く」）。1 枚の増分は約 0.65 ms で、何も変わらないフレームは描かない（問い A）。libadwaita も選んだタブを生きたまま描き、子の `invalidate-contents` で描き直す（`adw-tab-view.c` 1379〜1382・1196〜1220 行目）
  - 隠したタブの Scope（問い B で決定）: 止めたまま（`Scope.Pause`）、layout して描くだけにする。絵は、隠した時の中身のままになる。libadwaita は一覧を開く時にページを見える状態に戻す（`adw-tab-view.c` 4736〜4737 行目）が、XylemUI の Stack は隠した子の Scope を止めており（行 B3 の「Stack」）、描くフレームだけ動かす費用は測っていない
  - 一度も選んでいないタブ（問い C で決定）: Stack は中身を初めて選んだ時に作る（行 B3 の「Stack」）ので、描く中身が無い。このタブの枠は、一覧を開いている間ずっと題名のカードを出す（`HasThumbnail` が false のまま）。描くために中身を作ると、アプリのコードが走り、1 枚で 5 ms を超え 1.59 MB を割り当てる（下の「一度も layout したことのないタブ」）
  - 開いている間に窓の大きさか倍率が変わった時（問い E で決定）: すべての絵に古い印を付け、上の分け方と順で描き直す。描き直すまでは、古い絵を枠に縮めて出す。描き直す絵の大きさが変わる時は新しい枠に描き、描き終えたら古い枠を捨てる。描き直す間は、タブごとに新旧 2 枚の枠を持つことを許す（問い L で決定）。一覧を開いている間だけなので、閉じている時の増分は 0 のままである。libadwaita も、一覧を開いている間はページの描き直しと大きさの変化で絵を描き直す（`adw-tab-view.c` 1196〜1220・1231〜1236 行目）
  - 隠したタブは Stack が `Hidden` にしているので layout されていない（行 B3 の「Stack」）。描く前に、そのタブを layout する。その時間を、この設計の PR の前に、#1259 と同じ 1,011 ノードのページと測り方で測った（2026-12-12、`main` の `2a92272a` から作った使い捨ての worktree、NativeAOT の Release、排他の run、窓は開かない。倍率の順を回して 10 回）。1 枚ごとに、`Hidden` を外して layout し、絵の倍率で表示リストを作り、枠に描き、`Hidden` に戻して layout した。表は 10 回の中央値の中央値（10 回の p95 の中央値、全サンプルの最大）で、単位は µs
  - 一度 layout したことのあるタブ（Stack のタブは、初めて選んだ時に作って見せるので、どれもこれに当たる）。1 回に 20 枚 × 5 周（最初の周を捨てた）:

    | 倍率 | `Hidden` を外す layout | 表示リストを作る | Draw の CPU | `Hidden` に戻す layout | 1 枚の CPU の和 | GPU（ms） | 割り当て |
    | --- | --- | --- | --- | --- | --- | --- | --- |
    | 100 % | 280（388、8344） | 596（702、5544） | 45（69、288） | 27（40、238） | 958（1166、9036） | 0.018 | 0 B |
    | 150 % | 294（380、2789） | 561（676、2265） | 48（71、297） | 26（42、131） | 928（1155、3591） | 0.021 | 0 B |
    | 200 % | 313（368、790） | 574（653、931） | 43（65、393） | 28（37、161） | 968（1132、1610） | 0.026 | 0 B |

  - 「1 枚の CPU の和」は 1 枚ごとの和の中央値で、列の中央値を足した値とは一致しない（100 % で 948 と 958、150 % で 929 と 928、200 % で 958 と 968。差は 10 µs 以内）
  - 100 % の最大（`Hidden` を外す layout 8,344 µs、1 枚の和 9,036 µs）は、publish の直後に走った 30 回の最初の回のものである。ほかの 29 回では、1 枚の和の最大は 3,591 µs 以下（2,000 µs を超えたのは 150 % の 2 回）で、各回の p95 は 2,187 µs 以下だった。最初の回が遅い理由は追っていない
  - 1 枚は中央値で 0.93〜0.97 ms、p95 で 1.13〜1.17 ms である。問い G の規則（和が約 4 ms に達したら止める）では、中央値なら 4 枚で 3.72〜3.88 ms とまだ達しないので 5 枚描き、そのフレームの分は 4.65〜4.85 ms になる。p95 なら 4 枚で 4.5〜4.7 ms になる。20 タブは 4〜5 フレーム（120 Hz で約 33〜42 ms）で描き終える。layout は 1 枚の CPU の約 3 割である
  - 一度も layout したことのないタブ（文字の形をまだ作っていない。1 回に 20 枚 × 1 周）は、`Hidden` を外す layout だけで 5,226〜5,538 µs（p95 14,763〜15,386 µs）かかり、1 枚で約 4 ms を超える。1 枚あたり 1.59 MB を割り当てる。Stack のタブはこの状態にならないので、比べのために書く
  - 測っていないこと: タブを隠した後に窓の大きさが変わり、文字の折り返しが変わる時の layout（ページの子は絶対位置で幅が決まっていて、折り返さない）
- **大きさと縮め方（Q31 と問い D で決定）:** 絵の論理 px の大きさは、libadwaita と同じ出し方で、Stack の中身の区画の縦横の比から出す（問い D。`adw-tab-view.c` 26〜29・1138〜1160 行目）。幅を 500 にし、その時の高さが 200 より小さければ高さを 200、600 より大きければ高さを 600 にして、幅を高さ × 比で出す。この幅は上限の 500 で切らない。最後に幅が 250 より小さければ、幅を 250 にして高さを比から出す。そのため端の比では、幅が 500 を超え（4:1 で 800 × 200）、高さが 600 を超える（1:3 で 250 × 750）。libadwaita と同じ形で、問い D の (a) はこの形を採った。16:9 では 500 × 281.25 で、Q31 の 500 × 281 はこの場合である。物理 px は、これに窓の倍率を 1 度掛けて切り上げたもので、16:9 では 100 % で 500 × 282、150 % で 750 × 422、200 % で 1000 × 563 になる（#1259 の試作も `MathF.Ceiling` で切り上げた）（libadwaita の 1148・1151 行目は、倍率を掛けた高さにもう一度倍率を掛けて幅を出している。XylemUI はそれを写さない）。ミップは作らない。1 枚は記述から数えて 100 % で 0.564 MB、150 % で 1.266 MB、200 % で 2.252 MB。一覧の枠へは描く時に縮める。#1259 の 352 × 198 の枠で、面積平均で縮めた基準の絵との PSNR は 22.3〜24.8 dB で、見出し（40 px）と副題（24 px）は読めた。等倍で取ってミップで縮める形は 26.0〜28.4 dB だが、20 枚で 221〜885 MB になる
- **仕組みの置き場所（Q32 で決定）:** `TextureCache` に「画素を持たず、レンダラが描く画像の枠」を足し、`IRenderTarget` に「部分木をその枠に描く」口を足す。一覧は各枠を `DrawImage` で描く。どちらも internal の口で、名前は試作と同じ `TextureCache.Reserve(w, h)` と `IRenderTarget.CaptureInto(...)` にする（問い H）。カードの見た目には、部品が作る絵の要素 `Thumbnail`（枠を `DrawImage` で箱に合わせて描く）と、描き終えたかを示す `HasThumbnail` を `TabCardLook<T>` で渡す（問い H）。箱と絵の縦横の比が違う時は、絵を箱を覆う大きさに広げて左上に寄せ、はみ出しを切る（問い J で決定）。libadwaita の `transform_thumbnail`（`adw-tab-view.c` 1001〜1033 行目、呼び出しは 1325〜1328 行目）と同じで、寄せの既定 0（`thumbnail-xalign`・`thumbnail-yalign`、777〜779・799〜801 行目）に当たる。寄せを変える口は足さない。絵の要素は a11y の木に載せない（問い K で決定）。飾りであり、題名はカードの ListItem の名前として読まれる。libadwaita も、部品の中の `GtkPicture` に絵を描く（`src/adw-tab-thumbnail.c` 599〜601 行目）。部分木を描く口は、その部分木の表示リストを絵の倍率で作って描く。XylemUI の表示リストは書く時に倍率を掛けた物理 px で持つ（`DisplayList.Reset(scale)`）ので、窓のフレームの表示リストを別の倍率で描き直すことはできない。#1259 の 20 タブの一覧のフレームは、CPU 3〜5 µs、GPU 0.06〜0.18 ms、割り当て 0 バイトだった。部分木を毎フレーム一覧の表示リストに描き直す形（GTK の `GtkWidgetPaintable`、`gtk/gtkwidgetpaintable.c` 79〜110 行目）は、表示リストを作るだけで 11.4〜11.9 ms かかった
- **開き方とキー（Q27 で決定）:** 開閉は `Signal<bool>` である（libadwaita の `open`、`adw-tab-overview.c` 1576〜1579 行目）。Esc で閉じ、Ctrl+F（macOS は Cmd+F）で探す欄へ動く（同 1815〜1822 行目）。格子は矢印でフォーカスを動かし（`src/adw-tab-grid.c` 3094 行目からの `adw_tab_grid_focus`）、Enter で選んで閉じる（同 3477〜3482 行目の Enter と 975〜984 行目の `activate_tab`）。Tab の止まりは、探す欄と格子に 1 つずつである
- **a11y（Q27 で決定）:** 格子は役 List、各タブは ListItem で、SelectionItem と `PositionInSet`・`SizeOfSet` を持つ。役 Grid にしないのは、列の数が窓の幅で 2〜8 列に替わり（`adw-tab-grid.c` 39〜40 行目）、行と列の番号が意味を持たないためである
- 格子の中での並べ替えは入れない（Q27）。libadwaita は Shift＋矢印で並べ替える（`adw-tab-grid.c` 959〜972・3484〜3487 行目）。並べ替えは行 B3 の `TabStrip` の機能で、入れるなら B3 の帯のキーを読み直してからにする。Grill の問い 27 は、これを Ctrl＋矢印、3487〜3490 行目と書いたが、読み直すと修飾キーは Shift で、行は上のとおりだった（設計の PR で直した。決定は変わらない）
- **ポインタ（#1262 のレビューが挙げた、まだ書いていない動き。中ボタンと閉じるボタンで閉じることは設計の 3 つ目の PR #1352 の問い 7、押して離す時・文脈のメニュー・ドラッグは問い 14〜16 で決定。2026-12-13、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669036193 と https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669112768 ）:** libadwaita 1.7.0 の格子にそろえる
  - カードを主のボタンで押して同じカードの上で離すと（Click）、そのタブを選んで一覧を閉じる（設計の 3 つ目の PR #1352 の問い 14 で決定）。Enter と同じである。libadwaita は、押下では主のボタンに何もせず（`src/adw-tab-grid.c` 2922 行目からの `pressed_cb`）、離した所がタブの上なら選んで閉じる（2972 行目からの `released_cb` の 3010〜3011 行目）。タブの外で離すと何もしない（同 2981〜2992 行目）。GTK の `GtkGridView` の既定は、1 回目の押下で選ぶだけで、開くのはダブルクリックか Enter である（`gtk/gtkgridview.c` 1161〜1169 行目、`single-click-activate` の既定 false）
  - 閉じる: カードの上の中のボタンの押下と離し、カードの閉じるボタンでタブを閉じる要求を出す（設計の 3 つ目の PR #1352 の問い 7 で決定、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669036193 ）。問い 7 が決めなかった次の細部は、行 B3 に合わせて、2026-12-13 にオーナーが #1258 の TabOverview の問い 1〜6-2 ですべて推奨の (a) を選んだ（[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）。退けた案は `docs/design-decisions.md` の「ナビゲーションの組の細部（行 B5）」にある
    - 口の名前と型: 行 B3 の `TabStripOptions` と同じ `IsClosable`（`Func<T, bool>`）・`CloseRequested`（`Action<T>`）・`CloseButton`（`Func<Element>`）を `TabOverviewOptions<T>` に足し、`TabCardLook<T>` に行 B3 の `TabLook<T>` と同じ `IsClosable`・`CloseButton` を足す。`IsClosable` と `CloseRequested` の両方がある時だけ閉じる要求を出す。部品はタブを消さず、アプリが項目から外す（行 B3 と同じ）。決定（#1258 の TabOverview の問い 1・2、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）
    - フォーカスのあるカードの Delete も、閉じる要求を出す（行 B3 の帯の Delete と同じ）。閉じられないタブの時と、閉じる口が無い時は、キーを祖先へ渡す。決定（#1258 の TabOverview の問い 3、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）
    - 閉じるボタンは Tab で止まらず、a11y の木にはカードの子の Button として残す。決定（#1258 の TabOverview の問い 4-1、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）。WinUI もタブの閉じるボタンを `IsTabStop="False"` にする（`controls/dev/TabView/TabView.xaml` 576 行目）
    - 閉じるボタンの名前は、行 B3 と同じ `closeButtonLabel`（「Close」・「閉じる」）である。決定（#1258 の TabOverview の問い 4-2、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）
    - 「ピン留め」に当たるタブ（`IsClosable` が false を返すタブ）では、行 B3 と同じく閉じるボタンを `Hidden` にし、中のボタンと Delete でも要求を出さない。決定（#1258 の TabOverview の問い 5、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）。WinUI も閉じられないタブでは閉じるボタンを Collapsed にし（`TabViewItem.cpp` 251〜258 行目）、中のボタンでも `IsClosable` を確かめる（同 457〜459 行目）
    - 閉じた後のフォーカス: フォーカスのあるカードを閉じたら、選び直したタブのカードへフォーカスを動かす（行 B3 の「閉じた後のフォーカス」と同じ）。決定（#1258 の TabOverview の問い 6-1、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）。libadwaita も、フォーカスのあるタブのページが外れると、選んだタブへフォーカスを動かす（`adw-tab-grid.c` 2015〜2016 行目の `adw_tab_grid_try_focus_selected_tab`）
    - 一覧の中の Ctrl+F4 は受けない。カードを閉じるキーは Delete で足りる。決定（#1258 の TabOverview の問い 6-2、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）。libadwaita の格子と一覧のキーにも、閉じるキーは無い（`adw-tab-grid.c` 3474〜3487 行目）
    - libadwaita は、中のボタンの押下と離しで閉じ（`adw-tab-grid.c` 2957〜2959・2997〜3005 行目）、カードに Tab で止まらない閉じるボタン（`src/adw-tab-thumbnail.ui` 37〜49 行目、"Close Tab"）を置き、ピン留めしたタブでは隠す（`adw-tab-thumbnail.c` 356 行目）
  - 右のボタンと長押しのメニュー: 部品は持たない（設計の 3 つ目の PR #1352 の問い 15 で決定）。アプリがカードの見た目に行 B7 の `ContextMenu` を付ける。libadwaita は、右のボタンの押下で `do_popup` を呼び（`adw-tab-grid.c` 2947〜2953 行目）、`do_popup` はアプリが渡したメニューのモデルが無ければ何もしない（同 2837 行目から。2842〜2846 行目）。zed のタブのメニューは、部品が Close Others・Close Left などの項目を持つ（`crates/workspace/src/pane.rs` 3147・3180 行目）
  - ドラッグ: 並べ替え（Q27 で入れない）と同じく持たず、別の窓やタブの帯へのドラッグも持たない（設計の 3 つ目の PR #1352 の問い 16 で決定）。窓の間でタブを動かすのは、行 DK1 と行 DD1 が帯で持つ機能である。libadwaita はドラッグで並べ替え（同 1649 行目からの `reorder_update_cb`）、閾値を越えると外へのドラッグを始める（同 1691〜1692 行目の `begin_drag`、2590 行目の `gdk_drag_begin`）
- **探す欄と新しいタブのボタンの a11y（#1262 のレビューが挙げた、まだ書いていない動き。探している間ボタンを隠すことは設計の 3 つ目の PR #1352 の問い 8、欄の部品・ボタンの名前・アイコンの口は問い 17〜19 で決定。2026-12-13、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669036193 と https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669112768 ）:**
  - 探す欄は行 B9 の `SearchField`（役 SearchBox）で（設計の 3 つ目の PR #1352 の問い 17 で決定）、名前とプレースホルダーは「タブを検索」（下の「文言」）である。libadwaita は `GtkSearchEntry`（`src/adw-tab-overview.ui` 48〜52 行目。役は GTK 4.18.6 の `gtk/gtksearchentry.c` 679 行目の `GTK_ACCESSIBLE_ROLE_SEARCH_BOX`）にプレースホルダーだけを書き、名前を書かない。zed のタブの切り替えは、Picker の 1 行の editor で絞る（`crates/picker/src/head.rs` 17〜25 行目、`crates/tab_switcher/src/tab_switcher.rs` 741 行目）
  - 新しいタブのボタンは役 Button で、名前は自前の文言「New tab」（下の「文言」）である（設計の 3 つ目の PR #1352 の問い 18 で決定）。中身のアイコンは `TabOverviewOptions.CreateTabIcon` で受け、ボタンは部品が作る（`PaneToggleIcon` と行 B3 の `TabStripOptions.CloseButton` と同じ形。設計の 3 つ目の PR #1352 の問い 19 で決定）。WinUI はテンプレートで決まった字形を描き（`controls/dev/TabView/TabView.xaml` 41 行目）、libadwaita は決まったアイコン名を使う（`src/adw-tab-overview.ui` 129 行目）。`CreateTab` が null なら作らない（PR の問い 1 の P27）。探している間（探す欄に文字がある間）は隠す。押すと `CreateTab` を呼び、一覧を閉じる。新しいタブを選ぶのはアプリである（`CreateTab` は `Action` で、作ったタブを返さない）。libadwaita のボタンは、`enable-new-tab` が true で探していない時だけ見え（`src/adw-tab-overview.c` 817〜820 行目）、ラベル "New _Tab"（`adw-tab-overview.ui` 130 行目）を名前にし、押すと作ったページを選んで一覧を閉じる（`adw-tab-overview.c` 878〜891 行目）。WinUI の TabView の追加のボタンの名前は "Add New Tab"（`controls/dev/TabView/Strings/en-us/Resources.resw` 120〜121 行目）
- **実装の PR で決まった動き（問い 1〜6 は[記録](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7934101357)、問い 7・8 は[記録](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7934141903)。2026-12-22）:**
  - 絵を取る相手（問い 1）: 一覧に渡したのと同じ `selected` の Signal を渡した Stack（Tabs・Stepper の中の Stack も同じ）から取る。入れ子の Tabs があっても取り違えず、公開の引数は増えない。libadwaita は相手の view を明示して渡す
  - 相手が無い時（問い 7）: 絵の無いカードを出す（`HasThumbnail` は false のまま）。選ぶ・閉じる・探すは動き、開いている間に相手が作られたら、その時から絵が出る。libadwaita は警告を出して開かない（`adw-tab-overview.c` 2109〜2112 行目）
  - 相手が 2 つ以上ある時（問い 8）: 木の順で最初の、隠れていないものから取り、開くたびに選び直す。横のパネルが本文より前にあるとパネルの絵になるので、`TabOverview` の XML ドキュメントにそう書く
  - 列の数とカードの幅（問い 2）: 部品が libadwaita の式で決める（`adw-tab-grid.c` 39〜54・476〜522 行目。`ADW_EASE_OUT_CUBIC` を含む）。列は 2〜8（タブの数まで）、カードの幅は 100〜500、間は 5 論理 px。カードの高さはアプリの見た目が決める
  - フォーカス（問い 3）: 開くと選んだタブのカードへ動かす。閉じると開く前にいた所へ戻し、別のタブを選んだ時はそのタブの中身へ動かす
  - 探す時の比べ方（問い 4）: 大文字と小文字を区別しない `Ordinal` の部分一致。言語に合わせた比べ方は行 CL1 で入れる
  - 絵の背景（問い 5）: 窓の `ClearColor` で塗ってから中身を描く
  - タブが 0 個の時の Esc（問い 6）: 一覧を閉じるだけで、タブは作らない。libadwaita は作ってから閉じる（`adw-tab-overview.c` 1495〜1502 行目）
  - 閉じた後の GPU のメモリ（[問い 9](https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947158083)）: 絵のテクスチャを放したフレームの終わりに、レンダラが `ID3D11DeviceContext::Flush` を 1 回呼ぶ。絵を放さないフレームでは呼ばない。放すだけでは、ドライバがメモリを持ち続け、開閉のたびに増える（`docs/benchmarks/b5-tab-overview.md`）。画面に出す窓では測っていない
  - 実装で出た 4 つの選択（[決定](https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947738634)、2026-12-22）:
    - フォーカス: 探して選んだタブのカードが無い時は最初のカードへ、カードが 1 枚も無い時は探す欄へ動かす
    - 動きのある Stack: 子が入れ替わる動きの間は、まだ描いていない絵を描かず、動きが終わってから描く。前に描いた、選んだタブの絵は、動きの間も描き直す。中身のスワイプ（指に付いて動く間と、離した後のばね）も、この動きに入る
    - スワイプで中身ができたタブ（[決定](https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7948858948)、2026-12-22）: スワイプは隣の中身を作る。離して元へ戻り、一度も選ばれなかったタブも、中身があるので絵を出す。問い C が題名のカードのままにするのは、描く中身が無いタブである
    - `Flush` は、閉じた時だけでなく、絵のテクスチャを放したどのフレームでも呼ぶ（タブが減った時、窓の大きさが変わって絵を作り直した時）
    - `CreateTab` だけを渡して `CreateTabIcon` を渡さない時は、新しいタブのボタンの中身を空にする（読み上げの名前は付く。絵は、実装の 9 つ目で Fluent の側が付ける）
  - キーの口の名前（アクションの 8 つは[決定](https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947748519)）: コンテキストは `PrimitiveKeyBindings.TabOverviewContext` と `TabOverviewGridContext`、アクションは `TabOverviewActions` の `Close`・`Search`・`FocusPrevious`・`FocusNext`・`FocusAbove`・`FocusBelow`・`Select`・`CloseTab`
- **TabOverview の見た目（実装の 9c。1〜5 は 2026-12-23 にオーナーが決定。[1〜4](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7973513013)、[5](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7973554787)）:** 口は `Fluent.TabOverview(items, key, selected, isOpen, searchText, label, child, options)` である。Primitives の `TabOverview` に、部品が自分で作る所（探す欄・新しいタブのボタン・地・タブが無い時の文字・スクロールバー）の見た目を渡す internal の口 `TabOverviewDress` を足した
  1. カードは Fluent v9 の Card（Filled、余白 12、角 borderRadiusMedium、影 4、ホバーで影 8）である。上の行にアプリの `label`（アイコンと題名）と閉じるボタンを、下に絵を置く。絵はカードの枠の内側まで届く
  2. 選んだタブのカードは、選んだ Card の見た目の上に、幅 2（strokeWidthThick）の colorBrandStroke1 の枠を出す。枠は絵の上に描き、layout を変えない
  3. 地は colorNeutralBackground3 である
  4. 新しいタブのボタンは Primary で、`Add20Regular` と文字「New tab」を出す。`CreateTabIcon` はアイコンだけを替える
  5. アプリが渡すのは題名とアイコンだけで、`label` は `DocumentTabStrip` の `label` と同じ役である。カードの形・絵・閉じるボタンはテーマが作る
  6. 絵がまだ無いタブと一度も選んでいないタブは、題名の下の絵の場所を空のままにする（[決定](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7976065000)、2026-12-23）。libadwaita は既定のアイコンを描く（`src/adw-tab-view.c` 1322〜1325 行目）
  - Fluent v9 の形をそのまま使う所:
    - 題名は body1Strong（Card の見本の題名は `<b>`、`CardHeaderDefault.stories.tsx` 38 行目）
    - ハイコントラストの選んだカードは Highlight の地（`useCardStyles.styles.ts` 355〜358 行目）。枠は colorBrandStroke1（CanvasText）である
    - 探す欄は `Fluent.SearchField` で、幅の上限は 468（`useSearchBoxStyles.styles.ts` 23 行目）。中央に置く
  - 決定（[2026-12-23](https://github.com/YUKIKEDA/XylemUI/pull/1696#issuecomment-7985422034)）: 閉じるボタンは Subtle の Small（24 × 24）に `Dismiss16Regular` を出す。`CloseButton` は中のアイコンだけを替える。大きさは Fluent v9 の Small のアイコンだけのボタンに従う（`useButtonStyles.styles.ts` 504〜509 行目）が、図像は同じ所の 20（526〜529 行目）でなく 16 にする。libadwaita も 24 × 24 の閉じるボタンで、絵の右上に重ねる（`src/stylesheet/widgets/_tab-view.scss` 235〜239 行目、`src/adw-tab-thumbnail.ui` 37〜53 行目）
  - ハイコントラストで Highlight の地になったカード（選んだカードと、ポインタが乗った・押したカード）では、閉じるボタンは塗らず、× を HighlightText にする。ButtonText のままでは読めない。Fluent v9 は、強制色の時の選んだ Card で、見出しの中のボタンの色を決めていない（`useCardStyles.styles.ts` の `highContrastSelected`）。だから XylemUI の `DocumentTabStrip` の閉じるボタン（`CloseInHoveredTab`）に合わせる。× の色と塗らないことは WinUI のタブとも同じである（`TabView_themeresources.xaml` 206〜207・213〜214 行目）。枠は `DocumentTabStrip` と違う。`DocumentTabStrip` と WinUI は、ボタンにポインタが無い間は枠を出さない（同 217 行目）。決定（[2026-12-23](https://github.com/YUKIKEDA/XylemUI/pull/1696#issuecomment-7985566481)）: 枠も HighlightText で、いつも見せる。ほかの Subtle のボタンと同じく、押せる物だと枠で分かる。ボタン自身のホバーと押下は、ほかのボタンと同じ（HighlightText の地に Highlight）
  - 決定（[2026-12-23](https://github.com/YUKIKEDA/XylemUI/pull/1696#issuecomment-7985422034)）: 一覧の余白は 16（spacingHorizontalL）、上下の間は 12（spacingVerticalM）である。Fluent v9 にも WinUI にもこの画面は無い。libadwaita は、格子の端の余白が 5（`src/adw-tab-grid.c` 23・518 行目）、新しいタブのボタンの周りが 18 で（`_tab-view.scss` 264〜266 行目）、どちらにも従わず Fluent の間の段を使う
  - 決定（[2026-12-23](https://github.com/YUKIKEDA/XylemUI/pull/1696#issuecomment-7985422034)）: タブが無い時と、探して見つからない時の文字は、見出しを Subtitle1 と colorNeutralForeground1、説明を Body1 と colorNeutralForeground2 で、カードの場所の中央に出す。文字の組は `Fluent.EmptyState` と同じである。libadwaita は、128 の図像と大きな見出しを出す（`src/adw-tab-overview.ui` 91〜116 行目、`src/stylesheet/widgets/_misc.scss` 134〜149 行目）が、図像は出さない
    - 読み上げ: 2 つの文を 1 つの Status のノードにまとめ、出た時に Polite で読ませる（InfoBar の Status と同じ形）。役の無い入れ物にライブリージョンの設定だけを付けても、a11y の木に入らないので読まれない
  - 決定（[2026-12-23](https://github.com/YUKIKEDA/XylemUI/pull/1696#issuecomment-7985422034)）: フォーカスの輪は枠と同じ所に描くので、選んだカードにフォーカスがある間は、輪が枠を覆う。選んだ地は残る。Fluent v9 の Card に従う: 輪は幅 2 で、縁の内側に描く（`useCardStyles.styles.ts` 34〜37 行目）。libadwaita は、輪をカードの外側に描く（`_tab-view.scss` 171〜173 行目）

- **a11y の役と状態:**

  | 部品 | 役 | 状態・関係 | 決めた所 |
  | --- | --- | --- | --- |
  | NavigationView のペインの根（上の形は帯の根） | Navigation | 名前は行 LC4 の `drawerLabel`（PR の問い 1 で決定） | Q9 |
  | 項目の一覧（主と下） | List（上の形は Tab） | 最初の見出しより前の項目の数（`SizeOfSet`） | Q9（PR の問い 1 で決定: 上の形の帯を役 Tab にする） |
  | 見出しとその後の項目の組 | Group | `SizeOfSet`（組の項目の数。項目の `PositionInSet` は組ごとに 1 から） | 実装の 4 つ目の PR #1394 の問い 5（下の「見出しごとの組」） |
  | 項目（左の形） | ListItem | SelectionItem（役は ListItem だが、いつも `Selectable` を持つ。§4.4.1「選択できる状態」）、子がある時だけ `Expandable`・`Expanded`、選んだ項目と、選んだ子を含む閉じた祖先に `Current` = Page、Disabled | Q7・Q9 |
  | 項目（上の形） | TabItem | 左の形と同じ | Q9 |
  | 見出し | Heading（`Level` 3。PR の問い 1 で決定） | — | Q5（PR の問い 1 で決定: Fluent v9 の `NavSectionHeader` の `h3`、`react-nav/library/src/components/NavSectionHeader/useNavSectionHeader.ts` 20〜27 行目。WinUI は見出しの部品を `Raw` にし（`NavigationView/NavigationView.xaml` 509 行目）、中の文字だけが Text として出る） |
  | 区切り | 載せない（`Excluded`。PR の問い 1 で決定） | — | Q5（PR の問い 1 で決定: WinUI も `Raw` にする、`NavigationView.xaml` 576 行目。Fluent v9 の `NavDivider` は役 separator（`react-divider/library/src/components/Divider/useDivider.ts` 44 行目）だが、Windows の読み上げを WinUI にそろえる） |
  | 開閉のボタン | Button | `Expandable`・`Expanded`（ペインの開閉）、名前は `drawerLabel` | Q23 |
  | 「その他」のボタン | Button | `Expandable`、名前は `moreButtonTooltip` | Q10 |
  | BreadcrumbBar の帯 | Navigation | — | 11 巡目 |
  | BreadcrumbBar の項目 | Button | 最後の項目に `Current` = Page | Q14 |
  | 「…」のボタン | Button | `Expandable`、名前は `moreButtonTooltip` | Q13 |
  | PipsPager の帯 | List（AccessKit の `ListBox`） | 名前は自前の「Pager」、`SizeOfSet` は点の数、向き | Q15・Q28 |
  | PipsPager の点 | ListItem（AccessKit の `ListBoxOption`） | SelectionItem（`Selectable`）、`PositionInSet`、名前は自前の「Page {index}」 | Q15 |
  | PagerControl の番号の列 | List・ListItem | PipsPager と同じ（列の名前も PipsPager と同じ「Pager」の文。[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定） | Q16 |
  | PagerControl の欄 | 行 B9 の NumberBox と行 P02d2 の Select の役のまま | 名前は変わらない「Page」（下の「文言」）。今の番号は欄の値（Value・RangeValue）で読み、総数は RangeValue の最大で届く | 決定（設計の 3 つ目の PR #1352 の問い 10。WinUI の `PagerControl.cpp` 129・140 行目） |
  | ステータスバー | Status | ライブリージョンの既定は Polite | 11 巡目 |
  | TabOverview の格子 | List | `SizeOfSet` | Q27 |
  | TabOverview のタブ | ListItem | SelectionItem（`Selectable`）、`PositionInSet` | Q27 |
  | TabOverview の探す欄 | SearchBox（行 B9 の `SearchField`） | 名前とプレースホルダーは「タブを検索」 | 決定（設計の 3 つ目の PR #1352 の問い 17） |
  | TabOverview の新しいタブのボタン | Button | 名前は自前の「New tab」 | 決定（同じ PR の問い 18） |
  | TabOverview のカードの閉じるボタン | Button | 名前は `closeButtonLabel`。Tab で止まらない | ボタンを置くことは同じ PR の問い 7 で決定。Tab で止まらないことと名前は決定（#1258 の TabOverview の問い 4-1・4-2、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)） |

  - WinUI の項目の役は、左の形で ListItem、上の形で TabItem で（`NavigationView/NavigationViewItemAutomationPeer.cpp` 67〜80 行目）、パターンは SelectionItem と、子がある時だけ ExpandCollapse で、Invoke を持たない（同 47〜57 行目）。開閉のボタンと上の形の項目の入れ物に LandmarkType Navigation を付ける（`NavigationView.xaml` 197・232 行目）。Fluent v9 は根を役 navigation（`react-nav/library/src/components/NavDrawer/useNavDrawer.ts` 38〜39 行目）、項目を button にして `aria-current` を page と false で書く（`NavItem/useNavItem.ts` 66 行目）。Flutter の各行き先は `selected` と「Tab i of n」を持つ（`material/navigation_rail.dart` 533〜536 行目）。Tree と TreeItem にして左右で開け閉めする形は、WinUI が ListItem のまま（78 行目の TODO が TreeItem を検討している）で、Windows の利用者の慣れた読み方と変わる。Navigation と Button に `aria-current` だけを付ける形（Fluent v9）は、SelectionItem が無く UIA で選択を読めない（Q9）
  - `aria-current` は、accesskit_windows が UIA の AriaProperties の `current=page` などとして出す（§4.4.1「行の例外」）。XylemUI は、選んだ項目と、選んだ子を含む閉じた祖先に `current=page` を出す。Fluent v9 と同じ値である（`NavItem/useNavItem.ts` 66 行目）。WinUI は選択だけを出し、`current` に当たる値は出さない（`NavigationView/NavigationViewItemAutomationPeer.cpp` 47〜80 行目のパターンと役。WinUI 3f2cbed9 の `controls/dev/NavigationView` に aria の値は無い）。Narrator が読み上げるかを、この行の実装の PR でオーナーが Narrator で確かめる
  - **NVDA の読み上げ（Issue #1451。2026-12-19 にオーナーが決定、[Issue #1451 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1451#issuecomment-7867191304)）:** NVDA 2026.3.2 は、選んだ項目を「選択」と読み、「現在のページ」とは読まない。NVDA が AriaProperties の `current` を読むのは、Edge と Chromium の要素だけだからである。`isCurrent` を AriaProperties から読むのは `UIAWeb` の `_get_isCurrent` だけで（NVDA の tag `release-2026.3.2` の `source/NVDAObjects/UIA/web.py` 395〜408 行目）、`UIAWeb` の型を付けるのは、FrameworkId が `InternetExplorer`・`MicrosoftEdge`・`Chrome` の時か、窓のクラスが `Chrome_RenderWidgetHostHWND` の時だけである（同じ tag の `source/NVDAObjects/UIA/__init__.py` 1293〜1345 行目）。XylemUI の窓はどれにも当たらないので、NVDA は WinUI の NavigationView と同じく「選択」だけを読む。値は今のまま出し、名前や ItemStatus に「現在のページ」を足さない。WinUI も Fluent v9 も足しておらず、`current` を読む読み上げソフトでは二重に読まれるからである（退けた案は `docs/design-decisions.md`「ナビゲーションの組の細部（行 B5）」）。NVDA が UIA の要素の `current` を読むようになれば、そのまま伝わる
  - **見出しごとの組（実装の 4 つ目の PR #1394 の問い 5。2026-12-19 にオーナーが決定、[PR #1394 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1394#issuecomment-7845527189)）:** 項目の `PositionInSet` と数は、見出しごとに 1 から数え直す。WinUI の peer は、同じ一覧の中で見出しに当たると数を 0 に戻す（`NavigationView/NavigationViewItemAutomationPeer.cpp` 279〜310 行目）。AccessKit は数を項目ではなく入れ物から読む（accesskit `ce8164b` の `accesskit_consumer/src/node.rs` 629〜641 行目）ので、見出しの後の項目は、見出しと一緒に役 Group の箱に入れ、その箱に `SizeOfSet` を書く。最初の見出しより前の項目は、一覧（List、子の一覧は Group）が数を持つ。区切りは組を分けず、数にも入らない。行 B4 の見出しのある一覧が項目を Group に入れ子にする形（§4.4.1）と同じである
  - **実装の 4 つ目の細部（PR #1394 の問い 1〜4・6〜9。同じ日にオーナーが推奨のとおりに決定、同じコメント）:**
    1. 最小の形へ移ると、いつもペインを閉じる（WinUI の `UpdateAdaptiveLayout`、`NavigationView.cpp` 1698〜1701 行目）。Q21 の 3 つの規則に足す
    2. 初めの形が細い形か最小の形なら、閉じて始める（同 1679〜1684 行目）。アプリが初めに `PaneOpen` に false を渡すと「利用者が閉じた」の印が付く（`OnIsPaneOpenChanged`、同 4882〜4904 行目）
    3. Drawer で子を持たない項目を押すと、`SelectsOnInvoked` が false でも Drawer を閉じる（`ClosePaneIfNeccessaryAfterItemIsClicked`、同 5390〜5396 行目）。子の Flyout は、選んだ時だけ閉じる（P14）。`SelectsOnInvoked` が false の項目を押しても Flyout は開いたままである。WinUI も、Flyout を閉じる `CloseFlyoutIfRequired` を、選択を書いた時だけ呼ぶ（同 1127〜1130 行目。PR #1394 のレビューの O2）
    4. 上下の矢印が表示中の項目の端で止まった時は、キーを祖先へ渡す
    5. 選択が一覧にあるかは、木全体を先に読んで確かめる（WinUI の `SearchEntireTreeForIndexPath`）。`children` はキーごとに 1 度だけ呼ぶ
    6. `Resizable` の区切りの最小は `CompactPaneLength` で、最大は無い。ペインの区画をたためる区画（`SplitPane.Collapsible`）にするので、区切りはペインの幅を読み、Home はペインを最小にし、Enter（`splitter::ToggleCollapse`）はペインを帯に閉じる
    7. 最小の形の開閉のボタンは、中身の左上に重ねて置く。`PaneSearch` はいつもペインの中に置く
    8. 帯の子の Flyout は、項目を包む役の無い箱に付ける。Flyout の基点は、Flyout が開いている間だけ開いていると読まれるので、項目に付けると、開いたペインで子を開いても閉じていると読まれる
    - Flyout の面の見た目の口と、`NavigationItemLook` に入れるペインの状態（PR #1394 の問い 10）は、実装の 9 つ目（Fluent の見た目）で決める
  - **同じキーの項目（PR #1394 のレビューの O1）:** 同じキーが木の中に 2 回出た時は、後から出た項目をその下の項目ごと、選択を探す表からも描く一覧からも除き、変更ごとに `ErrorReporting` へ 1 回知らせる。行 B4 の Tree の同じキーの節（問い 42）と同じ扱いである。WinUI の NavigationView はキーを持たず、項目のオブジェクトで見分けるので、前例は無い

- **キー（決定。置き場所は KM2 の規則。新しいキーは修飾キーの無いものだけを受ける（行 B1 の問い 13））:**

  | 部品 | キー | 文脈 | すること | 決めた所 |
  | --- | --- | --- | --- | --- |
  | NavigationView の一覧（主と下、それぞれ） | Tab で入る | 一覧 | 外から入ると選んだ項目へ。選んだ項目がその一覧に無ければ最初の項目へ（PR の問い 1 で決定）。WinUI の `NavigationView.cpp` 3462〜3466 行目 | Q9 |
  | 同じ（左の形） | 上下 | 一覧 | フォーカスだけを動かす。端で回らない（PR の問い 1 で決定。WinUI の `FocusNextDownItem`・`FocusNextUpItem`、3282〜3287 行目） | Q9 |
  | 同じ（上の形） | 左右 | 帯 | フォーカスだけを動かす。右から左では左右を入れ替える（行 P03b）（PR の問い 1 で決定） | Q9 |
  | 同じ | Home・End | 一覧 | 最初と最後の項目へ（`NavigationView.cpp` 3274〜3281 行目） | Q9 |
  | 同じ | Enter・Space | 項目 | 選ぶ。子があれば開け閉めも切り替える（Q7）。Alt+Space は受けない（WinUI の 3260〜3272 行目） | Q9 |
  | 開いた Drawer（細い形と最小の形） | Esc | Drawer | 閉じる（行 B7 の Drawer） | Q2 |
  | BreadcrumbBar | Tab で入る | 帯 | 「…」か最初の見えている項目へ | Q14 |
  | BreadcrumbBar | 左右 | 帯 | フォーカスを動かす。右から左では入れ替える | Q14 |
  | BreadcrumbBar | Enter・Space | 項目 | 押す（`onItemClick`。「…」は Flyout を開く） | Q14 |
  | PipsPager | 左右（縦は上下） | 帯 | フォーカスだけを動かす | Q15・Q28 |
  | PipsPager | Enter・Space | 点 | 選ぶ | Q15 |
  | PagerControl の番号の列 | PipsPager と同じ | 列 | PipsPager と同じ | Q16 |
  | TabOverview | Esc | 一覧 | 閉じる | Q27 |
  | TabOverview | Ctrl+F（macOS は Cmd+F） | 一覧 | 探す欄へ | Q27 |
  | TabOverview の格子 | 矢印 | 格子 | フォーカスを動かす | Q27 |
  | TabOverview の格子 | Enter | タブ | 選んで閉じる | Q27 |
  | TabOverview の格子 | Delete | タブ | `IsClosable` と `CloseRequested` がある時、閉じる要求を出す（行 B3 の帯の Delete と同じ）。閉じられないタブの時と口が無い時は、キーを祖先へ渡す | 決定（#1258 の TabOverview の問い 3、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)） |

  - 修飾キーの例外: TabOverview の Ctrl+F（macOS は Cmd+F）は、libadwaita のキー（`adw-tab-overview.c` 1815〜1822 行目）を Q27 で採った例外である。
  - TabOverview の一覧は、行 B3 の Tabs と違い Ctrl+F4 を受けない。カードを閉じるキーは Delete である。決定（#1258 の TabOverview の問い 6-2、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）
  - Shift の付いた形（[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定）: Shift+Tab は Tab の逆に入る。表の矢印・Home・End・Enter・Space に Shift が付いた時は、どの部品も受けず、キーを祖先へ渡す（範囲の選択を持つ部品が無いため。TabOverview は並べ替えを入れない、Q27）

- **文言（行 LC4 の辞書に足すことは決定、Issue #910。中身は Q23・Q24 と §4.11 の規則で決まる）:**

  | 鍵 | 英語 | 日本語 | 使う所 | 出典 |
  | --- | --- | --- | --- | --- |
  | `drawerLabel` | "Navigation menu" | 「ナビゲーション メニュー」 | 開閉のボタンとペインの根の名前（Q23） | Flutter の `material_en.arb` 412 行目、`material_ja.arb` 41 行目（82 言語） |
  | `moreButtonTooltip` | "More" | 「その他」 | 「その他」と「…」のボタンの名前と Tooltip | Flutter の `material_en.arb` 39 行目、`material_ja.arb` 57 行目 |
  | `firstPageTooltip`・`previousPageTooltip`・`nextPageTooltip`・`lastPageTooltip` | "First page" ほか | 「最初のページ」ほか | PagerControl の 4 つのボタンと PipsPager の前と次 | Flutter の `material_en.arb` 54〜69 行目、`material_ja.arb` 11〜14 行目 |
  | PipsPager の名前 | "Pager" | 「ページ送り」（PR の問い 6 で決定） | 点の帯の名前 | WinUI の `PipsPager/Strings/en-us/Resources.resw` 121 行目。英語と日本語だけ。WinUI の `ja-JP` は「ポケットベル」（同 121 行目）で、意味が違うので使わない |
  | PipsPager の点 | "Page {index}" | 「{index} ページ」（PR の問い 1 で決定） | 点の名前 | WinUI の同じファイル 133 行目の "Page" と番号を、1 つの文にする。英語と日本語だけ |
  | PagerControl の文 | "Page {page} of {count}" | 「{page} / {count} ページ」（PR の問い 1 で決定） | 欄の前後の文（Q24） | 自前。英語と日本語だけ |
  | PagerControl の総数が分からない時の文 | "Page {page}" | 「{page} ページ」 | 総数が -1 の時の欄の前後の文 | 自前。英語と日本語だけ（設計の 3 つ目の PR #1352 の問い 9 で決定）。WinUI は後ろの文と総数を隠す（`PagerControl/PagerControl.xaml` 136〜140 行目） |
  | PagerControl の欄の名前 | "Page" | 「ページ」 | NumberBox と Select の a11y の名前。今の番号は欄の値で読む | 自前。英語と日本語だけ（設計の 3 つ目の PR #1352 の問い 10 で決定）。WinUI の `PagerControlPageText`（`PagerControl/Strings/en-us/Resources.resw` 132〜135 行目）と同じ |
  | TabOverview の探す欄 | "Search tabs" | 「タブを検索」（PR の問い 1 で決定） | 欄のプレースホルダーと名前 | libadwaita 1.7.0 の `src/adw-tab-overview.ui` 50 行目。英語と日本語だけ |
  | TabOverview の空の一覧 | "No Open Tabs" | 「開いているタブはありません」（PR の問い 1 で決定） | タブが無い時 | 同 96 行目 |
  | TabOverview の見つからない時 | "No Tabs Found" と "Try a different search" | 「タブが見つかりません」（[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)で決定）「他のキーワードを試してください」 | 探して 0 件の時 | 同 109・110 行目。日本語の 2 つ目は libadwaita 1.7.0 の `po/ja.po` 79 行目（"Try a different search." の訳）。1 つ目の訳は `po/ja.po` に無い |
  | TabOverview の新しいタブのボタン | "New tab" | 「新しいタブ」 | ボタンの名前 | 自前。英語と日本語だけ（設計の 3 つ目の PR #1352 の問い 18 で決定）。libadwaita 1.7.0 は "New _Tab"（`src/adw-tab-overview.ui` 130 行目。`po/ja.po` に訳は無い）、WinUI の TabView の追加のボタンは "Add New Tab"・「新しいタブの追加」（`controls/dev/TabView/Strings/en-us/Resources.resw` と `ja-JP/Resources.resw` の 120〜121 行目） |

  - 開閉のボタンの名前は開閉で替えず、開閉は状態（`Expandable`・`Expanded`）で出す（Q23）。WinUI のように "Open Navigation"・"Close Navigation"（`NavigationView/Strings/en-us/Resources.resw` 121・125 行目）で替えると、閉じる方の文は Flutter に無く、82 言語の訳を自前で持つか英語に落とすことになる。Fluent v9 の `Hamburger` は名前も開閉の状態も持たない Button である（`react-nav/library/src/components/Hamburger/useHamburger.tsx` 14〜19 行目）
  - 項目の位置（「Tab i of n」）、Breadcrumb の今の場所、PagerControl の番号のボタンには文言を足さない。UIA の PositionInSet・SizeOfSet・SelectionItem と AriaProperties の `current` が伝える（行 B3 の「タブの位置」と同じ。PR の問い 1 で決定）

- **テーマ（Q22 で決定）:** Fluent v9 を先に写し、無いものだけ WinUI から写す（行 B1〜B3 の規則）。どの値も、写した元のファイルと行をこの表に書いてから、テーマの実装の PR に入れる。ハイコントラストは §13.2 の 8 色で上書きする

  | 部品と値 | 値 | 写す元 |
  | --- | --- | --- |
  | 開いたペインの幅 | 260 | Fluent v9 の `react-nav/library/src/components/sharedNavStyles.styles.ts` 10 行目の `defaultDrawerWidth` |
  | 細い帯の幅、上の形の帯の高さ | 48、48 | Fluent v9 に無く、WinUI の `NavigationView/NavigationView_themeresources.xaml` 208・210 行目 |
  | 選んだ印 | 幅 4、高さ 20 | Fluent v9 の `sharedNavStyles.styles.ts` 12〜13 行目 |
  | 上の形の区切り、見出しの余白 | 幅 1・高さ 24・余白 3,0,4,0、見出しの左右の余白 12 | Fluent v9 に上の形が無く、WinUI の `NavigationView/NavigationView.xaml` 589〜595 行目と `NavigationView_themeresources.xaml` 224・230・249 行目（設計の 3 つ目の PR #1352 の問い 6 で決定） |
  | PipsPager の点 | 8 × 8、選んだ点は幅 16 | Fluent v9 の Carousel の点（`react-carousel/library/src/components/CarouselNavButton/useCarouselNavButtonStyles.styles.ts` 20〜21 行目の `spacingHorizontalS`・`spacingVerticalS`、66・75 行目の `spacingHorizontalL`） |
  | PagerControl | WinUI の値 | WinUI の `PagerControl` の themeresources（行は実装の PR の前にこの表へ書く） |
  | BreadcrumbBar | Fluent v9 の値 | Fluent v9 の `react-breadcrumb`（行は同じ） |
  | ステータスバー | Fluent 2 のトークン | 線、余白、文字の大きさのトークンから組み、どのトークンから作ったかを書く |

  - WinUI の値だけにする形（開いたペイン 320、`NavigationView.idl` 195〜200 行目。点 12 × 24、`PipsPager_themeresources.xaml` 92〜97 行目）は、行 B1 で写した Fluent v9 のボタンや文字の欄と寸法がそろわない（Q22）

- **測ること（実装の PR。`bench` の規則のとおり、NativeAOT の Release で交互に 3 回以上、各側の最良。段ごとの時間と割り当てを書く）:** 場面は `XylemUI.E2E` に `navigation`・`overflow`・`breadcrumb`・`pager` を作る
  1. **区分をまたがないフレーム（Q1・Q19）:** `LayoutSizeState` を付けたノードを含む木（NavigationView と 1,000 ノードの中身）で、窓の幅を区分の中で変えるフレームの段ごとの時間と割り当て 0。`LayoutSizeState` の無い同じ木との差が、大きさを比べて書く費用である
  2. **区分をまたぐフレーム（Q1・Q19・Q20）:** 同じ場面で、幅が 1008 と 641 をまたぎ、帯から Drawer へ木が変わるフレームの段ごとの時間（1 回目の layout、値の batch と Effect、2 回目の layout、描く段）と割り当て（木が変わるので 0 にならない。値を書く）。2 回目の layout の時間が、§11.3 のフレームの予算に収まるか
  3. **同じフレームの layout の繰り返しの上限（Q20）:** Effect が毎回木を変える場面で、上限の 10 回で止まり、残りが次のフレームに回ること（`XylemUI.Core.Tests`）と、その時の時間
  4. **Overflow（Q12。行 B8 から移した）:** 20 項目のツールバー（`overflow`）で、窓の大きさを変えるフレームの段ごとの時間と割り当てを、案 a（この仕組み）と案 b（layout の後に収まらない位置をシグナルへ書き、2 回目の layout をする試し）で測り、案 a を確かめる。項目が隠れる・戻るフレームも測る
  5. **定常のフレームの割り当て 0:** NavigationView の矢印、選択の変化（作り済みの中身へ）、開閉、上の形のあふれ、BreadcrumbBar の左右と幅の変化、PipsPager と PagerControl の矢印と選択のフレーム
  6. **初めて選ぶ項目:** 中身を作る時間と割り当ての数と大きさ（0 にはならないので値を書く）
  7. **中身のスワイプ（Q26）:** 設計の 3 つ目の PR で、Stack が隣のページを描きながら指に付いて動くフレームの時間と割り当て（隠したページの Scope を戻す費用を含む）を測り、入れるかをオーナーに聞く。設計の 3 つ目の PR で試作して測った（`docs/benchmarks/b5-swipe.md`）。指に付いて動くフレームは 344〜398 µs で割り当ては 0、スワイプで新しく増える費用は 2 つ目のページを描く分だけだった。PR #1352 の問い 4 で入れると決めた（2026-12-13）
  8. **1,000 個の Fluent の部品を作る費用（`theme-follow` を広げる）:** BreadcrumbBar と PipsPager を 1,000 個ずつ作る時間と割り当てと、生きている Scope
  9. **NativeAOT の実行ファイルの増分:** B5 の部品を使う sample の前後（ILC の map で内訳）
  10. **スクロールの範囲を繰り返しに入れる費用（PR の問い 4）:** すべてのスクロールの箱と `VirtualListState` の範囲が同じフレームの繰り返しに入るので、既存の `layout` の場面の `scroll_change`・`scroll_publish`・`scroll_resize`・`scroll_resize_publish`（`docs/benchmarks/v2-scroll.md` と `v3b-scroll-range.md`。`PublishScrollRanges` は v2 の記録で 106.3〜117.3 µs）を、Core の実装の 1 つ目の前と後で交互に測る。範囲を読む Effect が木を変えないフレームで、時間が増えず割り当てが 0 のままであること
  11. **TabOverview（Q29〜Q32）:** 20 タブと 50 タブ、100・150・200 %。開いてから全部の絵を描き終えるまでの各フレームの段ごとの時間（隠したタブの layout、表示リストを作る、枠に描く、GPU）と、その中の絵を描く時間が、問い G の規則のとおり、和が約 4 ms に達した枚で止まること（約 4 ms に最後の 1 枚を足した長さを超えないこと。Q30・問い G）。描き終えた後の一覧のフレームの時間と割り当て 0（Q32。#1259 は CPU 3〜5 µs、GPU 0.06〜0.18 ms）と、選んだタブを描き直すフレームの時間と割り当て 0（問い A）。開いている間に窓の大きさを変えた後、描き直し終えるまでの各フレームの時間（問い E）。一覧を閉じた後に、絵のテクスチャが 0 枚に戻り、開閉を繰り返しても、GPU のメモリが 1 回分の絵の量で止まること（Q29、[実装の問い 9](https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947158083)。20 タブで 60 回の開閉では、100・150・200 % で 25・44・75 MB。ドライバが放したテクスチャのメモリを持ち続けるので、開く前には戻らない）
  - 1・2 は、Grill（Q1・Q19）が「設計の PR で測る」とした。この設計の PR は文書だけなので、設計の 3 つ目の PR で使い捨ての試作で測ってオーナーに出し（Q26 と同じ PR）、Core の実装の PR（下の 1）で同じ場面を本物のコードで測り直す（PR の問い 7 で決定）
  - 実装の 1 つ目（PR #1283）が、設計の 3 つ目の PR より先に、本物のコードで 1〜3 を測った（`docs/benchmarks/b5-layout-size.md`。`XylemUI.E2E` の `navigation`）。区分の中のフレームで大きさを書く費用は値の batch の 0.1〜0.3 µs、割り当て 0 B。区分をまたぐフレームはどれも 2 回の pass で、いちばん長い `cross_left` 上で 0.69〜0.77 ms（§11.3 の layout の予算 2.0 ms の中）、割り当ては新しいペインを作る分の 336〜20,888 B である。設計の 3 つ目の PR は試作で測り直さず、この数を Q1・Q19 の答えにした（設計の 3 つ目の PR #1352 の問い 1 で決定、2026-12-13）。上の 1 つ前の項の「設計の 3 つ目の PR で使い捨ての試作で測る」（#1262 の問い 7 の (a) の決定）は、この問い 1 の答え（https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7668842122 ）で変えた
  - 実装の 4 つ目（PR #1394）が、`XylemUI.E2E` の `navigation` を本物の `NavigationView` に替え、1〜3 と 6 を測り直した（`docs/benchmarks/b5-navigation.md`。PR #1394 の問い 5 と同じ日のオーナーの指示）。区分の中のフレームで大きさを書く費用は値の batch の 0.2 µs、割り当て 0 B。区分をまたぐフレームはどれも 2 回の pass で、p50 は 0.65〜0.70 ms（§11.3 の layout の予算 2.0 ms の中）、割り当ては左と細い形の間が 0 B（同じペインの幅と開閉を書くだけ）、最小の形へは中身の上のボタンを作る 2,344 B、戻る時はその片付けの 128 B である。繰り返しの上限のフレームは 1.58〜1.64 ms。初めて選ぶ項目は、1,001 ノードの中身を作る入力が 0.70〜0.81 ms、layout が 1.16〜1.32 ms、割り当てが 509,304 B（約 7,800 個。中身のノードと 100 個の文字の葉の組み）である
- **確かめ方:** 入力は §12.4 のキーとポインタの注入で入れる
  - `XylemUI.Core.Tests`: `LayoutSizeState` の書く時と等しい値を書かないこと、付け替え、同じフレームの layout の繰り返しと上限、木を変える Effect が読む `ScrollState` の範囲と `VisibleRange` も同じフレームで繰り返されること（PR の問い 4）、Overflow の両方の向きと `OverflowKeep`、隠した子が描かれず当たらず Tab で止まらず a11y の木に無いこと、`SemanticsCurrent` の 7 つの値が節に書かれること、`Current`・`Live`・`Orientation` の名前の無い値が `ArgumentOutOfRangeException` になること
  - `XylemUI.Testing.Tests`: `AccessibilityOf` が `Current` を返すこと
  - `XylemUI.Primitives.Tests`: キーの表の各行（修飾キーごと、端の動き）、Shift の付いた形（Shift+Tab が Tab の逆に入ること、表の矢印・Home・End・Enter・Space に Shift が付いた時はどの部品も受けず、キーが祖先へ渡ること。[レビューの後の 8 項の問い](https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647650335)）、モードの区分と閾値、開閉の状態の 3 つの規則（Q21）と「利用者が閉じた」の印の付け外し、上の形で `PaneOpen` を読まず書かないこと（P12）、Drawer の Esc と背景の押下で閉じること（Q2）、Drawer で子を持たない項目を選ぶと閉じること、子の Flyout が子を持たない項目を選んだ時だけ閉じること（P14）、選択の null と選んだキーが一覧から消えると null になること（PR の問い 2）、隠れた項目のフォーカスが「その他」のボタンへ移ること（PR の問い 3）、子を持つ項目の押下と祖先の印、上の形のあふれの入れ替え、BreadcrumbBar の隠す順と最後の項目の押下、PipsPager の `MaxVisiblePips`・`Wrap`、PagerControl の 4 つの形と `Auto` の閾値と番号の列の省き方と -1、a11y の表の役と状態と関係
  - 「範囲を読んだ Effect の木の変化は次のフレームに回る」形を前提にした既存のテストは、Core の実装の 1 つ目で調べると無かった。`XylemUI.Core.Tests` の `ScrollRangeReuseTests` は範囲を書く回数と値だけを確かめ、木を変える Effect を持たない。`XylemUI.Desktop.Tests` の `VirtualListTests` も、範囲を読む Effect で木を変えない。同じフレームの期待は、`XylemUI.Core.Tests` の `LayoutSizeTests` に足した（範囲と `VisibleRange` を読む Effect の場合を含む）
  - `XylemUI.Desktop.Tests`: UIA のクライアントで、項目の AriaProperties の `current=page`、Stepper の段の `current=step`、PipsPager の点の SelectionItem を読む
  - 実機: Narrator が `aria-current` を読み上げるかを、オーナーが確かめる（Issue #1258 の Scope）。結果は Issue #1258 に書く。NVDA 2026.3.2 は読まないと分かっている（上の a11y の「NVDA の読み上げ」、Issue #1451）
  - `XylemUI.Theme.Fluent.Tests`: 表の値、ハイコントラストの上書き
  - golden: 各部品の状態を、明・暗・ハイコントラストで（WARP）
  - 設計の PR で、この節の公開の型とメソッドを、本物のアセンブリを参照する作業用のプロジェクトにスタブで写してコンパイルした（`design-docs` の規則）
- **実装の PR の分け方（PR の問い 10 で決定）:** どの PR も、入れる部品のキーと a11y を同じ PR に持ち、半分だけの機能を出さない（`scope` の規則）
  1. Core: `LayoutSizeState` と同じフレームの layout の繰り返し（Q19・Q20）。上の「測ること」の 1〜3
  2. Core: Overflow の仕組み（Q12）。「測ること」の 4
  3. Core と Platform.Windows: `SemanticsCurrent`（Q17）、AccessKit への書き出し、行 B3 の Stepper の段の Step、UIA のクライアントのテスト
  4. Primitives: NavigationView の左・細い形・最小と `Auto`（ペインの開閉、Drawer、子の Flyout、幅のドラッグ、キー、a11y）。1・3 の後
  5. Primitives: NavigationView の上の形とあふれ。2・4 の後
  6. Primitives: BreadcrumbBar。2・3 の後
  7. Primitives: PipsPager、PagerControl（LC3 の文を分ける口を含む）、ステータスバー。設計の 3 つ目の PR の後
  8. Core とレンダラと Primitives: TabOverview（絵の仕組みを含む）。設計の 2 つ目の PR の後
  9. Theme.Fluent: 全部の部品の見た目と golden、Narrator での実機の確認
  10. Primitives: Stack の中身のスワイプ（`StackOptions.Swipe`、設計の 3 つ目の PR #1352 の問い 4。払う速さの閾値の数は 2026-12-19 に決まり、PR の中で出た問いは 2026-12-21 に決まった。上の「中身のタッチのスワイプ」）と、Tabs・Stepper・NavigationView・Pivot が `StackOptions` を渡すこと、上の「中身のタッチのスワイプ」のジェスチャの競合。`docs/benchmarks/b5-swipe.md` の場面を `XylemUI.E2E` に入れ、本物のコードで測り直す。4 の後
  - 1・2・3 は互いにファイルが重ならないので、別々の worktree で並べて進める。設計の 2 つ目の PR（PR #1267、TabOverview の絵の仕組み）と 3 つ目の PR（LC3 の文を分ける口、Q1・Q19 の試作の計測、Q26 の計測）は、スパイク #1259 の後に、1〜3 と並べて進める（3 つ目に分けたのは PR #1267 の問い I で決定）
  - 設計の 3 つ目の PR は、この PR のレビューが挙げた、まだ書いていない動きも、上流を読んで書く: 上の形での見出し・区切り・`FooterItems`・`PaneHeader`・`PaneFooter` の置き方、TabOverview のポインタの押下、探す欄と `CreateTab` のボタンの a11y。設計の 3 つ目の PR は、それぞれを NavigationView の「上の形の置き方」と、タブの一覧の「ポインタ」「探す欄と新しいタブのボタンの a11y」に書き、PR #1352 の問い 5-1〜6-6・7・8・14〜19 で決まった（2026-12-13）。TabOverview の閉じる口の細部は、その後に同じ日に決まった。決定（#1258 の TabOverview の問い 1〜6-2、[7671083554](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554)）
- **名前のある行が決めること:** 項目ごとのあふれる優先の順は行 B8（設計の PR #1327 の問い 1 で決定、実装の 3 つ目で入れる）、ページの積み重ねと戻るボタンは行 NS1、右から左の左右の入れ替えは行 P03b、NVDA での読み上げは行 Q27、AccessKit の LandmarkType は行 AX2 で出る

**ページの積み重ね（行 NS1。Grill は 11 巡目（Issue #918）と、行 NS1 の Grill の 1 巡目（Issue #1325））:** ページを積んで進み、戻るボタンと戻るキーで前のページへ戻る部品である。ナビゲーションの組（行 B5）の NavigationView には入れない（11 巡目）。NavigationView の各中身の中に置く（上の「ナビゲーションの組」の「中身」）。1 巡目の 12 の問いは、2026-12-13 にオーナーがすべて推奨のとおりに決めた（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665019495)。エージェントの書き起こしである）。PR #1328 のレビューで問い直した問 13〜16 も、同じ日にオーナーがすべて推奨のとおりに決めた（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665329032)。Issue の記録を正とする）。2 つの記録が書き起こしのとおりだという確認は、エージェントの申告である。オーナーは、セッションの中で選択肢として答えた記録を正とし、申告の形で足りると決めた（PR #1328 の再レビューの B3。[記録](https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665555556)）。下では、その項に「問 N で決定」と書く。問 16（名前、見分け方、分け方をまとめて「提案のとおり」）は束ねた問いだったので、決定とは見ず、問 17〜21 として代案を付けて聞き直した（再レビューの B5）。オーナーは同じ日に、すべて推奨のとおりに決めた（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665555556)）。

比べた版と読み方は、Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3 が手元の `.repos/` の tag（`git show HEAD:`）、WinUI が `.repos/microsoft-ui-xaml` のコミット `3f2cbed9` である。WinUI のパスは `controls/dev/` か `dxaml/xcp/dxaml/lib/` から、Flutter は `packages/flutter/lib/src/` から、Avalonia は `src/Avalonia.Controls/` から書く。

```csharp
// XylemUI.Primitives の Primitive に足す。形（一覧を Signal で受けて Stack の上に作る）は問 1、PageStackLink でつなぐことは問 15 で決定。
// 名前は問 20 で決定。PageStack・PageStackOptions の動き・PageStackActions・PageStackContext は、実装の作業用のブランチ
// （feat/1325-ns1-page-stack）で実装してコンパイルした。GuardBack・BackButton・PageStackLink・Link は、仮の本体を置いて型の検査だけを通した。
// 実装は、PageStack と GuardBack が PR #1340・#1358、BackButton・PageStackLink・Link が行 NS1 の 3 つ目の PR である
public static Element PageStack<T, TKey>(Signal<IReadOnlyList<T>> pages, Func<T, TKey> key,
    Func<IReadOnlySignal<T>, Element> content, PageStackOptions? options = null) where TKey : notnull;
public static void GuardBack(IReadOnlySignal<bool> canGoBack, Action blocked);   // 問 7 の口
public static Element BackButton(Element content, PageStackLink? link = null);   // 問 5・6・15。見た目（矢印）はテーマが content に渡す

public sealed class PageStackLink { }   // 問 15。アプリが作り、PageStack と BackButton に同じものを渡す

public sealed record PageStackOptions   // 問 11・15
{
    public PageStackLink? Link { get; init; }      // ページの外の BackButton とつなぐ。null は Context だけで探す
    public ShowMotion? PushMotion { get; init; }   // 新しいページへ進む時。null は動かさない
    public ShowMotion? PopMotion { get; init; }    // 一覧にあったページへ戻る時。null は動かさない
    public TimeSpan PopDelay { get; init; }        // 戻る時、下のページが入る前に待つ時間。既定は 0。負は ArgumentOutOfRangeException（行 NS1 の 5 つ目の PR）
}

public static class PageStackActions   // 問 3・20
{
    [Action("pagestack::GoBack")] public sealed class GoBack : IAction;
}

public static class PrimitiveKeyBindings { public const string PageStackContext = "PageStack"; }
```

- **決まっていること（11 巡目、Issue #918）:** 戻るボタンは行 B1 の Button を使う。この行の文言とその訳を、行 LC4 の辞書に足す。英語は Flutter の material の `backButtonTooltip`（"Back"）で、WinUI の NavigationView の戻るボタンの名前と同じである（`NavigationView/Strings/en-us/Resources.resw` 140〜141 行目）。訳は Flutter の ARB から取り込む（§4.11「取り込みの道具」）
- **API の形（問 1 で決定）:** 宣言の形にする。ページの一覧を `Signal<IReadOnlyList<T>>` で受け、最後の項目のページを見せる。中身は行 B3 の `Stack` に、一覧と「最後の項目のキー」を渡して作る。戻るボタンと戻るキーは、一覧の最後を取り除いてシグナルに書く。Flutter の `Navigator.pages` と `onDidRemovePage`（`widgets/navigator.dart` 1586・1674 行目）の形である。履歴がアプリの値なので、NavigationView の選択（行 B5）と同じく `Signal` で持ち、保存と復元も値の読み書きで済む。採らない案は、命令の `PushAsync`・`PopAsync`（Avalonia の `Page/NavigationPage.cs` 892・953 行目）と、両方を出す形（Flutter）
  - キー（行 B3 の `Stack` に合わせた）: `Stack` と同じく `Func<T, TKey> key` を受け、ページのキーは互いに違う。ページを、一覧の中の位置ではなくキーで見分けるので、下のページを差し替えても、同じキーのページは作り直さない
  - 空の一覧（問 21 で決定）: 何も見せず、戻れない。最初のページを積むと、そのページを見せる
- **下のページ（問 2 で決定）:** 行 B3 の `Stack` のとおり、隠して（`Hidden`）Scope を止める（`Scope.Pause`）。戻ると、離れた時の状態のまま見える。一覧から取り除いたページだけ、Scope を捨てる。Flutter のルートの `maintainState` は既定で true（`widgets/routes.dart` 2394 行目）で、Avalonia は下のページを論理の木に残す（`NavigationPage.cs` 837〜842 行目）。WinUI の Frame は既定でページをキャッシュしない（`NavigationCache.cpp` 79・102 行目の `NavigationCacheMode_Disabled`）
- **キー（問 3・4・10・13 で決定）:**

  | 入力 | 働き | 置き場所 | 上流 |
  | --- | --- | --- | --- |
  | Alt+←、`Key.BrowserBack` | 戻る | PageStack の文脈のキーマップの行と動作 `PageStackActions.GoBack`（KM2 の規則） | Avalonia `NavigationPage.cs` 2163 行目、zed `assets/keymaps/default-windows.json` 516〜518 行目 |
  | マウスの XButton1 | 戻る | 部品のポインタのハンドラ（キーマップはマウスのボタンを持たない） | WinUI `NavigationView/NavigationView.cpp` 3641〜3642 行目 |

  - 進む履歴（Alt+→、XButton2）は持たない（問 4）。ページの積み重ねで、閲覧の履歴ではない。Flutter の Navigator と Avalonia の NavigationPage も持たない
  - 入れ子では、フォーカスから最も近い PageStack が受ける。戻れなければ（一覧が 1 つ）、外の PageStack へ渡す（問 10）。問 7 の口が止めた時は、止めた口の関数を呼び、外へは渡さない（問 13。問 10 の答えの「または問 7 の `can` が false」を、この答えで変えた）。渡すのは、動作のハンドラが `Propagate()` を呼ぶ形である（§7「既定のキーと動作」の行 KM2b の、部品が受けられない動作は受けずに次へ進む形。`OnActionsOf<T>` の `can` は `CanDispatch` が聞くだけで、経路は変えない）。XButton1 も、一覧が 1 つなら止めずに外へ進み、問 7 の口が止めた時は、止めた口の関数を呼んで外へは進まない（問 13）
  - 止めた時に外へ渡さないのは、内のページが保存していない入力を理由に止めている間に外の PageStack が戻ると、内のページごと入力が失われるためである（PR #1328 のレビューの B2）。Flutter の `maybePop` も、止めた時に `onPopInvokedWithResult(false)` を呼んで消費する（`widgets/navigator.dart` 5611〜5613 行目）
  - Alt+← と `Key.BrowserBack` の文字の形（問 20 で決定）: キーマップの行は `alt-left` と `back` と書く。`back` は zed の Windows のキーマップの名前である（`default-windows.json` 516 行目）。`Keystroke` の名前の表に `back`（`Key.BrowserBack`）を足す
- **戻るボタン（問 5・6・14・15 で決定）:** PageStack とは別の部品 `BackButton` にし、アプリが置く（NavigationView の `PaneHeader` か中身の側）。最も近い PageStack を Context で探す。Flutter の `BackButton` も最も近い Navigator に `maybePop` する（`material/action_buttons.dart` 189・196 行目）。戻れない時は、見せたまま使えない状態にする。WinUI の NavigationView の `IsBackEnabled`（`NavigationView/NavigationView.idl` 246 行目）と同じで、周りの位置が動かない
  - PageStack は、Context を自分のページの中に置く。ページの外（NavigationView の `PaneHeader`）に置く戻るボタンには、アプリが `PageStackLink` を作り、`PageStackOptions.Link` と `BackButton` の `link` に同じものを渡す（問 15）。`link` を省くと Context で探す。WinUI でも、アプリが NavigationView の `BackRequested` で Frame を戻し、ボタンとスタックをアプリがつなぐ
  - 1 つの `PageStackLink` を持つ PageStack が同時に 2 つ以上ある時は、最後に作ったものがリンクを持つ（実装の PR #1395 の問い 1 で、オーナーが決定。[記録](https://github.com/YUKIKEDA/XylemUI/pull/1395#issuecomment-7845527976)）。それが捨てられると、残りのうち最後に作ったものが持ち直し、1 つも無ければ戻るボタンは使えない状態になる。行 B3 の `Stack` や `Show` は、新しい部分を作ってから古い部分を捨てる（`src/XylemUI.Core/Elements/ShowBlock.cs` の `Build`）ので、2 つ目を誤りにすると、PageStack を差し替えるだけで例外になる。退けた案は、Flutter の `GlobalKey` の重複と同じく 2 つ目を誤りにする形（`widgets/framework.dart` 3248〜3254 行目）である
  - ツールチップ（PR #1395 の問い 2 で、オーナーが決定。[記録](https://github.com/YUKIKEDA/XylemUI/pull/1395#issuecomment-7845527976)）: 戻るボタンは、上の文言（`backButtonTooltip`）をツールチップに出す。行 B3 のタブの閉じるボタンが「閉じる」を出すのと同じ形である。Flutter の `BackButton` は文言を `IconButton` の `tooltip` に渡し（`material/action_buttons.dart` 54 行目）、WinUI の NavigationView は `NavigationBackButtonToolTip` を持つ（`NavigationView/Strings/en-us/Resources.resw` 144〜146 行目）。退けた案は、名前だけにして出さない形
  - `link` を省いて、ページの外で `BackButton` を作ると、`InvalidOperationException` を投げる（`GuardBack` と同じ）。Flutter の `BackButton` も、押した時の `Navigator.maybePop` が、外に Navigator が無いと誤りになる（`widgets/navigator.dart` 2757・2958〜2963 行目）
  - 問 7 の口が止めている間も、戻るボタンは使える状態のままで、押すと止めた口の関数を呼ぶ（問 14）。Flutter の `BackButton` も、押すと `maybePop` するだけで、`PopScope` が止めていても使える（`material/action_buttons.dart` 189・196 行目）。使えない状態にするのは、戻れるページが無い時だけである（問 6）
- **戻るのを止める口（問 7 で決定）:** ページが「今戻ってよいか」のシグナルと、止めた時に呼ぶ関数を登録する。Flutter の `PopScope`（`widgets/pop_scope.dart` 125・165 行目）の形である
  - 登録（Flutter の `PopScope` に合わせた）: ページの中身の Scope の中で `GuardBack(canGoBack, blocked)` を呼ぶ。登録は、呼んだ Scope が捨てられると外れる。1 つのページに複数あれば、すべてが true の時だけ戻る（Flutter の `PopScope` の `canPop` と同じ、`widgets/pop_scope.dart` 158〜160 行目）。ページの外で呼ぶと `InvalidOperationException` を投げる
  - 止めるのは、戻るキー、XButton1、戻るボタンの戻り方だけである。アプリが一覧のシグナルを自分で書くのは止めない（Flutter の `Navigator.pop` も `PopScope` を通らない）
- **結果（問 8 で決定）:** 部品は結果を返さない。ページの値と結果はアプリの状態で持つ
- **フォーカス（問 9 で決定）:** 進むと、新しいページの最初のフォーカスできるノードへ移す。戻ると、そのページで最後にフォーカスしていたノードへ戻す。Flutter は、ルートごとの FocusScope にフォーカスを移す（`widgets/routes.dart` 1691〜1700 行目）
  - 「最初のフォーカスできるノード」（行 B3 の Stack と Tabs の、中身へフォーカスを移す形（1 巡目の 4）に合わせた）: Tab の順で最初のノードである（`FocusManager.FocusFirstIn`）。無ければ、フォーカスはどこにも移らない
  - 戻す元のノードの持ち場所（同じく行 B3 に合わせた）: `Stack` が子ごとに持つ「最後にフォーカスしていたノード」（子の `FocusIn` で書く）を使う。行 B3 の Tabs が中身へフォーカスを戻す時と同じ持ち場所である
  - 最初に見せるページは、フォーカスを取らない（問 18 で決定）。PageStack を作る時に見せるページは、まだ窓に無く、フォーカスを取れない。窓を開いた時のフォーカスは、アプリが決める
- **動き（問 11 で決定）:** Primitives は既定で動かさず、行 B3 の `StackOptions.Motion` と同じ口を、進むと戻るで別々に受ける。値は Fluent のテーマの PR で、WinUI のページの遷移から写す。値を決めるのはこの行の 3 つ目以降の PR で、行 NS1 の中で終わる
  - 進むか戻るか（問 17 で決定）: Flutter の `DefaultTransitionDelegate` と同じに見分ける（`widgets/navigator.dart` 1228〜1229・1261〜1262 行目）。新しい最後のページが前の一覧に無ければ進む（`PushMotion`）。前の最後のページが一覧から消え、新しい最後のページが前の一覧にあれば戻る（`PopMotion`）。どちらでもない時（前の最後のページが一覧に残ったまま、別のページが最後へ動いただけの時）は、動かずにすぐ切り替える（Flutter の `markForAdd`）。一覧から取り除いたページは、Scope をすぐ捨てるので、戻る時に動くのは、下から出てくるページだけである
- **Fluent の見た目と動き（行 NS1 の 4 つ目の PR の問い 1〜3。2026-12-19 にオーナーがすべて推奨の (a) に決めた。[記録](https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7857330288)）:**
  - 入口（問い 3）: Theme.Fluent の `Fluent.PageStack<T, TKey>(pages, key, content, PageStackLink? link = null)` と `Fluent.BackButton(PageStackLink? link = null)` である。`Fluent.PageStack` は下の動きの値を入れた `PageStackOptions` で `Primitive.PageStack` を作り、自分の見た目は持たない。`Fluent.BackButton` は下の矢印を `Primitive.BackButton` の `content` に渡す。退けた案は、動きの値だけを `FluentMotions` に出してアプリが `PageStackOptions` を組む形
  - 戻るボタン（問い 1）: Fluent v9 の `Hamburger` と同じ形である（`react-nav/library/src/components/Hamburger/useHamburger.tsx` 18 行目。`appearance: 'transparent'` と `Navigation20Filled` の `icon` だけを渡し、大きさは既定の medium）。透明（Transparent）で、アイコンだけの中の大きさ（Medium）のボタンで、32 × 32、アイコンは 20 px の `ArrowLeft20Filled` である。色と状態（ホバー・押下・使えない）は `Fluent.IconButton` の Transparent と同じ。退けた案は、subtle の見た目と `ArrowLeft20Regular`、WinUI の `NavigationBackButton`（`NavigationView/NavigationBackButton.xaml` 6〜18 行目、`NavigationBackButton_themeresources.xaml` 5・14・15 行目。40 × 36、グリフ 16。Fluent のアイコンに `ArrowLeft16` が無い）
  - 動き（問い 2。行 NS1 の 5 つ目の PR で、下の決定に置き換えた）: 4 つ目の PR では、進む動きを `ShowMotion.FadeSlide(0, 140, durationSlow, curveDecelerateMax)`、戻る動きを `ShowMotion.Fade(durationSlow, curveDecelerateMax)` とし、WinUI の出るページの 150 ms と、入るページの 150 ms の待ちは写さなかった（`ShowMotion` が時間を 1 つしか持たなかったため）。その後、設計の PR #1409 の問い 5 で、出の時間は §2.14「`ShowMotion` を広げる」（行 B7）で Core に足し、入りの遅れは行 NS1 の PR で足して、150 ms を写すと決まった（[記録](https://github.com/YUKIKEDA/XylemUI/pull/1409#issuecomment-7858047461)）。これが問い 2 の (a) の「150 ms を写さない」を置き換える
  - 今の動き（行 NS1 の 5 つ目の PR の問い 1〜3。2026-12-19 にオーナーがすべて推奨のとおりに決めた。[記録](https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7859996020)）: WinUI の Frame の既定の `EntranceNavigationTransitionInfo`（`dxaml/phone/lib/ThemeTransitions.cpp` 3179〜3222 行目。既定に選ぶのは 231〜233 行目）を写す
    - 進む時（`PushMotion`）: `ShowMotion.FadeSlide(0, 140, durationSlow, curveDecelerateMax).Exit(durationFast, (0.7, 0, 1, 0.5))` である。行 B3 の `Stack` のとおり、見えていたページが 150 ms で出てから、新しいページが 300 ms で入る。フォーカスは、進んだ時にすぐ新しいページへ移る（行 B3 の「Stack」の「動きのある切り替えの間」）。WinUI の去るページの 150 ms と、入るページの 150 ms の待ちが、この順でそのまま出る。150 ms と 300 ms と (0.1, 0.9, 0.2, 1) は Fluent 2 の `durationFast`・`durationSlow`・`curveDecelerateMax` で、出の曲線 (0.7, 0, 1, 0.5) は WinUI の値（Fluent 2 に同じ曲線は無い）である
    - 戻る時（`PopMotion` と `PopDelay`）: `ShowMotion.Fade(durationSlow, curveDecelerateMax)` と、`PopDelay` の `durationFast`（150 ms）である。取り除いたページはすぐ消え（上の「動き」、問 17）、下のページは 150 ms 見えないまま待ってから、300 ms でフェードして出てくる。遅れの口は `PageStackOptions.PopDelay` に置き、行 B3 の `StackOptions` は広げない（問い 1）。中では `Stack` の内部の口で、そのページの入りだけを遅らせる
    - WinUI との違い（問い 2。口を足さずに今の `ShowMotion` の形で近づけた）: `ShowMotion` は不透明度とずれを同じ度合いで動かす。なので、進む時の去るページは、WinUI では不透明度だけが消えるのに対し、140 下へ滑りながら消える。入るページは、WinUI では 150 ms の時点で不透明度が 1 に跳ぶのに対し、滑りながらフェードして入る
    - 戻る時の去るページ（問い 3）: WinUI は 150 ms で 140 下へ滑ってから消える（同じファイルの 3208〜3216 行目）が、写さない。取り除いたページは Scope をすぐ捨てる（問 17）ので、出る間だけ残す形にはしない
    - OS が動きを減らすよう求める時は、Core の `ShowMotion` のとおりすぐ切り替え、`PopDelay` も待たない
    - 退けた案: 遅れを行 B3 の `StackOptions` に一般の入りの遅れとして足す形（Stack はほかの部品と共有していて、広げる範囲が大きい。問い 1）。不透明度とずれに別々の曲線を持つ口を足して、WinUI の違いまで写す形（問い 2）。取り除いたページを出る間だけ残して、戻る時の去る滑りを写す形（問 17 を変えることになる。問い 3）
- **a11y（問 12 で決定）:** PageStack は役を持たない（行 B3 の Stack と同じ）。隠したページは a11y の木から外れる。ページの変化は、フォーカスの移動で読まれる。戻るボタンは役 Button、名前は上の文言で、同じ文言をツールチップに出す（上の「戻るボタン」）
- **測ること:** 1,000 ノードのページを 10 枚積んだ時の、進むと戻るのフレームの時間と割り当て（隠したページは layout も描画もしない）。戻るキーの割り当ては、新しい一覧の配列 1 つだけ（n−1 個の参照）である。これは、フレームの経路は割り当てないという決まり（`.cursor/rules/perf.mdc` の「割り当て」）の例外で、[Issue #1343](https://github.com/YUKIKEDA/XylemUI/issues/1343) に記録した（オーナーの決定は [Issue #1325 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665903039)）。一覧はアプリの値で、行 B3 の `Stack` は新しい一覧を参照の違いで見分ける。配列を使い回すと、アプリが持つ古い一覧の中身が変わる。取り除いたページを捨てる費用は、行 B3 の Tabs が閉じたタブの中身を捨てる時と同じ Core の費用で、別に数える（`docs/benchmarks/b3-close.md`「閉じる 1 回の割り当ての内訳」）
- **実装の PR の分け方（問 19 で決定。PR #1328 のレビューの O4 で見直した）:**
  1. Primitives: PageStack、`PageStackOptions`（動き）、フォーカス、戻るキーのキーマップの行と XButton1（問 1〜4・9〜12）
  2. Primitives: `GuardBack`（問 7・13）
  3. Primitives: BackButton、`PageStackLink`、文言（問 5・6・14・15）。行 LC4 の辞書に `backButtonTooltip` を足す
  4. Theme.Fluent: 戻るボタンの見た目、動きの値、golden、Narrator での実機の確認（見本 `samples/PageStack` で、2026-12-19 にオーナーが確かめて合格した。[Issue #1325 のコメント 7862604779](https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7862604779)。そのとき見えたツールチップの見た目は PR #1438 で、進んだ直後にフォーカスが窓に置かれる件は PR #1436 で直した）
  5. Primitives と Theme.Fluent: 戻る時の入りの遅れ（`PageStackOptions.PopDelay`）と、WinUI の 150 ms の出る動きと待ちを写す値（設計の PR #1409 の問い 5 で足した。上の「Fluent の見た目と動き」）。4 つ目の PR（#1415）のレビューの任意の指摘 O1〜O3（この分け方、描いた位置での動きの確かめ、既定の経路の戻るボタンのテスト、Desktop.Tests でのツールチップの文字の確かめ）
- **範囲の外:** NavigationView そのものは行 B5。右から左での矢印の向きと Alt+→ の入れ替えは行 P03b

**状態と知らせの組（行 B6。Grill は 6・11・13 巡目（Issue #910・#918・#931）と、行 B7 の Grill の 1 巡目の 16（Issue #1065）、行 PP1 の 2 巡目の問い 12（Issue #1094）。Issue #1302）:** §13.1「出す部品の範囲」の組 B6 の部品である。下で「決定（11 巡目）」などと書く項は、ロードマップの行 B6 の本文と上の Issue が記録したオーナーの決定である。設計の PR #1303 の問い 1〜18 は、2026-12-13 にオーナーがすべて推奨の (a) に決めた（[Issue #1302 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）。その項に「決定（問い N）」と書く。

比べた版と読み方は次のとおりである。Flutter 3.47.8（`.repos/flutter` の `git show HEAD:`、パスは `packages/flutter/lib/src/` から）、Avalonia 12.1.4（`git show 12.1.4:`、パスは `src/Avalonia.Controls/` から）、zed v1.25.3（`git show v1.25.3:`、リポジトリの根から）、WinUI（microsoft-ui-xaml のコミット `3f2cbed9`、`git show HEAD:`、リポジトリの根から）、Fluent v9（`.repos/fluentui` のコミット `1f59fc2`、`packages/react-components/` から）、GTK 4.18.6（`.repos/gtk-4.18.6`）、Qt は qtbase v6.12.1 の `src/widgets/dialogs/qprogressdialog.cpp` を raw.githubusercontent.com から固定した版で取って読んだ。

- **部品:** 振る舞いを持つ部品は、進み具合（ProgressBar と ProgressRing を 1 つにした `Progress`）、計器（`Meter`）、`InfoBar`、通知（Toast）、`TeachingTip`、進み具合のダイアログで、Primitives とテーマの両方に置く。Tooltip は行 P02d2 で入れた（上の「Tooltip・Select・メニューのアクセスキー」）。テーマだけに置くものは、InfoBadge、Skeleton、空の状態、結果の画面、数値の強調、時系列、キーと値の一覧である（§13.1「出す部品の範囲」）。チャートは作らないので、スパークラインと、`Meter` のテーマの見た目のゲージも作らない（2026-12-24 にオーナーが決定、[Issue #1845 のコメント 8014404726](https://github.com/YUKIKEDA/XylemUI/issues/1845#issuecomment-8014404726)。ゲージを作らないことは [PR #1852 のコメント 8015742707](https://github.com/YUKIKEDA/XylemUI/pull/1852#issuecomment-8015742707) でオーナーが「消す」と答えた。`Meter` は残す。前の決定は 13 巡目・11 巡目）
- **前に要る行:** ポップアップの種類 1（行 PP1）、a11y の役とライブリージョン（行 AX1）、`ShowMotion` とフレームの時計（行 AN1）、テーマの土台（行 TH1〜TH3）、部品の文言（行 LC4）は済んでいる。`TeachingTip` は行 B7 の `Transient` の Flyout（行 B7 の実装の 4 つ目）、進み具合のダイアログは行 B7 の `Dialogs`・`DialogHost`（行 B7 の実装の 1 つ目）の上に作る。この行は行 B7 の後に実装する（決定（11 巡目））

```csharp
// XylemUI.Primitives の Primitive に足す。方針は下の各項の問いで決定。型の細部は決定（[問い 22](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)。下の「型の細部」）
public static Element Progress(IReadOnlySignal<double?> value, ProgressOptions? options = null);   // null は不定。0〜1（決定（11 巡目））
public static Element Meter(IReadOnlySignal<double> value, MeterOptions? options = null);           // 役 Meter、読み取りだけ（決定（11 巡目））
public static Element InfoBar(Signal<bool> isOpen, InfoBarContent content, InfoBarOptions? options = null);
public static Element TeachingTip(this Element target, Signal<bool> isOpen, Func<Element> content, TeachingTipOptions? options = null);
public static Element TeachingTip(Signal<bool> isOpen, Func<Element> content, TeachingTipOptions? options = null);   // 対象なし。決定（[問い 14](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）

public enum ProgressState : byte { Normal, Paused, Error }   // 決定（[問い 11](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）
public enum InfoSeverity : byte { Informational, Success, Warning, Error }   // InfoBar と通知に共通。決定（[問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）

public sealed record ProgressOptions
{
    public IReadOnlySignal<ProgressState>? State { get; init; }   // null は Normal。決定（[問い 11](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）
    public Func<ProgressView, Element>? Indicator { get; init; }  // 棒か輪の見た目。null は見た目なし（テーマが渡す）
    public Func<double, string>? ValueText { get; init; }         // a11y の値の文字。null は百分率
}

// 見た目に渡す値。Phase は不定の時の動きの位置（0〜1 を繰り返す）。値がある時は 0。動きを減らす設定の間は動かない（下の「不定の動き」）
// ReduceMotion は OS が動きを減らすよう求めているか。テーマはその間、止まった Phase で動きを減らした形を描く（実装の 6 つ目の問い 10 で決定）
public readonly record struct ProgressView(IReadOnlySignal<double?> Value, IReadOnlySignal<double> Phase, IReadOnlySignal<ProgressState> State, IReadOnlySignal<bool> ReduceMotion);

public sealed record MeterOptions   // 決定（[問い 13](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）
{
    public double Minimum { get; init; }          // 既定 0
    public double Maximum { get; init; } = 1;     // 既定 1。Minimum 以下は ArgumentOutOfRangeException
    public double? Low { get; init; }             // HTML の meter の low・high・optimum と同じ意味。null は無し
    public double? High { get; init; }
    public double? Optimum { get; init; }
    public Func<MeterView, Element>? Indicator { get; init; }
    public Func<double, string>? ValueText { get; init; }
}

public enum MeterRegion : byte { Optimum, Suboptimal, Poor }   // Low・High・Optimum から決める値の区分。テーマが色を選ぶ
public readonly record struct MeterView(IReadOnlySignal<double> Fraction, IReadOnlySignal<MeterRegion> Region);

public sealed record InfoBarContent(string Title)
{
    public string? Message { get; init; }
    public InfoSeverity Severity { get; init; }      // 既定 Informational
    public Func<Element>? Action { get; init; }      // 操作のボタン（行 B1 の Button）。null は無し
    public bool IsClosable { get; init; } = true;    // 閉じるボタンを出す。WinUI の IsClosable と同じ既定
}

public sealed record InfoBarOptions
{
    public Func<InfoBarParts, Element>? Panel { get; init; }   // 見た目。部品が作った題・本文・操作・閉じるボタンの要素を受けて並べる
}

public readonly record struct InfoBarParts(Element Title, Element? Message, Element? Action, Element? CloseButton, InfoSeverity Severity);

public sealed record TeachingTipOptions
{
    public bool IsLightDismissEnabled { get; init; }   // 既定 false（§7.3 の種類 1 の既定。WinUI の既定も false）
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public ShowMotion? Motion { get; init; }
    public Func<TeachingTipParts, Element>? Panel { get; init; }   // 見た目。null は中身と閉じるボタンを並べるだけ（実装の 6 つ目の問い 2 で決定）
}

public readonly record struct TeachingTipParts(Element Content, Element? CloseButton);   // light dismiss がオンの時は閉じるボタンが無い

// 通知（決定（[問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)））
public static class Toasts
{
    public static ToastHost Use(ToastHostOptions? options = null);   // 組み立てる時に呼ぶ。今の Scope と窓に結び付く（行 B7 の Dialogs.Use と同じ形）
}

public enum ToastPlacement : byte { BottomEnd, BottomCenter, BottomStart, TopEnd, TopCenter, TopStart }   // 既定の BottomEnd は決定（[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）。値の並びは決定（[問い 22](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)）

public sealed record ToastHostOptions
{
    public ToastPlacement Placement { get; init; } = ToastPlacement.BottomEnd;   // 決定（[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）
    public Func<ToastParts, Element>? Panel { get; init; }   // 見た目。null は見た目なし（テーマが渡す）
    public ShowMotion? Motion { get; init; }
}

public readonly record struct ToastParts(Element Title, Element? Message, Element? Action, Element CloseButton, InfoSeverity Severity);

public sealed class ToastHost
{
    public ToastHandle Show(ToastRequest request);   // UI スレッドから。待ち行列の後ろに足す
    public void CloseAll();                           // 出ている通知を閉じ、待ち行列を空にする
}

public sealed record ToastRequest(string Title)
{
    public string? Message { get; init; }
    public InfoSeverity Severity { get; init; }       // 決定（[問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）
    public ToastAction? Action { get; init; }         // 操作。あれば自動で消さない（決定（11 巡目））
    public TimeSpan? Duration { get; init; }          // null は OS の設定（決定（[問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)））。操作のある通知は読まない
    public string? Key { get; init; }                 // 決定（[問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）
}

public readonly record struct ToastAction(string Label, Action OnInvoke);


public sealed class ToastHandle
{
    public void Close();
    public Task Closed { get; }   // 消える動きを終えて消えた時に終わる。閉じた理由は持たない
}

// 進み具合のダイアログ（決定（問い 16））。既にある DialogHost のメンバーなので、この節では注にした。
// API の確かめでは、DialogHost の代わりの型に同じ署名を置いてコンパイルした。options の中身は決定（[問い 19](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)）
// public Task ProgressAsync(string title, Func<IProgress<double?>, CancellationToken, Task> work, ProgressDialogOptions? options = null);
public sealed record ProgressDialogOptions
{
    public string? Message { get; init; }
    public string? CancelLabel { get; init; }   // null は行 LC4 の「キャンセル」
    public DialogOptions? Dialog { get; init; }
}
```

- **進み具合（`Progress`）:** ProgressBar と ProgressRing を 1 つの Primitive にし、棒と輪はテーマの見た目にする（決定（11 巡目）。Flutter の共通の基底 `ProgressIndicator`、`material/progress_indicator.dart` 49・414・863 行目）。値は 0〜1 で、範囲の外は端に丸める。決定（[問い 22](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)）: NaN は `ErrorReporting` へ送り、0 として出す（シグナルの値なので、呼んだ側へ例外を投げられない）。Fluent v9 も既定の最大を 1 にし、値を丸める（`react-progress/library/src/components/ProgressBar/useProgressBar.tsx` 73〜74 行目）
  - 役は ProgressBar（AccessKit の `ProgressIndicator`、§4.4.1）。値がある時は `SemanticsRange(0, 1, value)` と `ValueText` の文字を書く。不定の時は `Range` を書かない。WinUI の ProgressBar と ProgressRing も、不定の時は RangeValue のパターンを返さない（`controls/dev/ProgressBar/ProgressBarAutomationPeer.cpp` 19〜35 行目、`controls/dev/ProgressRing/ProgressRingAutomationPeer.cpp` 18〜33 行目）。Fluent v9 は不定の時に `aria-valuenow` などを書かない（`useProgressBar.tsx` 83〜85 行目）
  - 決定（[問い 12](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 不定の時は、行 LC4 の文言「不定」を名前の前に付ける（WinUI の形。`ProgressBarAutomationPeer.cpp` 57〜59 行目、`ProgressRingAutomationPeer.cpp` 47〜51 行目）。付けないと、役と名前だけが読まれ、不定であることが伝わらないと見ている（Narrator では未確認で、確かめることは行 B6 に残す。付けた時の NVDA の読み方は、`SampleSpeechTests` が確かめる）
  - 決定（[問い 11](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 状態 `ProgressState`（一時停止、誤り）を持つ。名前の前に行 LC4 の文言「一時停止」「エラー」を付け、テーマは色を変える。WinUI の ProgressBar の `ShowPaused`・`ShowError`（`controls/dev/ProgressBar/ProgressBar.idl` 34・37 行目、名前は `ProgressBarAutomationPeer.cpp` 42〜63 行目）の形である。Fluent v9 は、包んだ Field の検証の状態を読む（`useProgressBar.tsx` 27 行目）が、一時停止の状態は持たない。Flutter と Avalonia はどちらも持たない
  - 不定の動き: 部品が行 AN1 のフレームの時計で `Phase` を進め、テーマはそれを読んで棒か輪を描く。動きの時計を部品に置くので、動きを減らす設定の扱いがテーマごとにばらつかない。動きを減らす設定の間は、動く画像の決まり（§2.14「動きを減らす設定」）に合わせてフレームを予約しない。設定が入った状態で不定になれば `Phase` は 0（最初の絵）で止まり、再生の途中で設定が入れば、その時の `Phase` で止まる。外れれば、止まった `Phase` から続ける（決定（11 巡目））。Fluent v9 は止めない。棒は、動きを減らす設定で横に滑る動き（3 秒の繰り返し）を、同じ 3 秒の透明度の明滅に替える（`react-progress/library/src/components/ProgressBar/progressBarMotions.ts` 13〜14・18〜20 行目）。Spinner は、1 回転 1.5 秒を 1.8 秒に延ばすだけである（`react-spinner/library/src/components/Spinner/useSpinnerStyles.styles.ts` 58・66〜67 行目）。止めるのは、決定（11 巡目）が動く画像の決まりに合わせたからである。止まっている間の絵はテーマが決める。部品は `ProgressView.ReduceMotion` で設定を渡し、Fluent のテーマは Fluent v9 の動きを減らした形を、止まった `Phase` で描く（実装の 6 つ目の問い 10 で決定）
  - 実装（実装の 6 つ目）: `Phase` を進める時計は Primitives の内部の `MotionLoop` にした。`Progress` は部品ごとに 1 つ持つ。Theme.Fluent の Skeleton は、窓ごと・1 周の時間ごとに 1 つを分け合う（`MotionLoop.Share`）。分け合う最後の Scope が消えると止まる
  - 不定の動きは描き直しだけにし、layout を走らせない（`Phase` を読むのは描く段だけにする）。1,000 ボタンの場面に不定の輪を 1 つ置いた定常のフレームを、設計の PR の前に測った（ロードマップの行 B6 の本文、`XylemUI.E2E` の `progress-ring`。結果は `docs/benchmarks/b6-ring.md` と [Issue #1302](https://github.com/YUKIKEDA/XylemUI/issues/1302) の本文）。割り当ては 0、layout の pass は 0〜0.1 µs で、フレームは 203〜235 µs（NativeAOT の Release、6 回）だった。輪の無い窓はフレームを走らせない。この時間は弧 1 つの費用ではなく、毎フレーム窓の表示リストを全体で作り直す費用である（§5.0.1）。変わらない部分木の描き直しを省く仕組みは、行 R6 で決める
- **計器（`Meter`）:** 進み具合とは別の Primitive で、役は Meter、値は読み取りだけである（決定（11 巡目）。§4.4.1 の役の表で、Meter の RangeValue は常に読み取り専用）
  - 決定（[問い 13](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 範囲 `Minimum`・`Maximum`（既定 0〜1）と、HTML の meter と同じ `Low`・`High`・`Optimum` を持ち、部品が値の区分 `MeterRegion` を出して、テーマが色を選ぶ。GTK 4.18.6 の `GtkLevelBar` は役 METER で（`gtk/gtklevelbar.c` 1027 行目）、既定の範囲 0〜1（1034〜1035 行目）と、`low` 0.25・`high` 0.75・`full` 1.0 の区切り（1052〜1054 行目）を持つ。Flutter、Avalonia、zed、WinUI は計器の部品を持たない
- **InfoBar:** 木の中に置く部品にする（決定（11 巡目））。開閉は `isOpen` で、閉じるボタンは `isOpen` に false を書く。閉じた時は場所を取らない。WinUI の InfoBar も `IsOpen`・`Title`・`Message`・`Severity`・`IsClosable`・`ActionButton` を持つ（`controls/dev/InfoBar/InfoBar.idl` 14〜19・64〜92 行目）
  - 役とライブリージョン: 重さが情報なら役 Status（既定 Polite）、誤りなら役 Alert（既定 Assertive）にする（決定（11 巡目））。名前は題と本文をたたんだ文字で、開いた時に節が足され、LiveRegionChanged が出る（§4.4.1「ライブリージョン」）
  - 決定（[問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 警告は Alert、成功は Status にする。WinUI の InfoBar は、開いた時の通知のイベントを、誤りと警告では `ImportantAll`、情報と成功では `CurrentThenMostRecent` で出す（`controls/dev/InfoBar/InfoBarAutomationPeer.cpp` 45〜56 行目）。Fluent v9 の MessageBar は情報だけを polite にし（`react-message-bar/library/src/components/MessageBar/useMessageBar.ts` 22〜23 行目）、Toast は情報だけを polite、成功・警告・誤りを assertive にする（`react-toast/library/src/components/ToastContainer/useToastContainer.ts` 14〜19 行目）。行 AX5 で、開いた時は WinUI と同じ Kind（Other）と Processing の通知を出し、節の Live は Off にして二重に読ませないことにした（§4.4.1「命令で読ませる口」。通知はオーナーが決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7994726410)。Live を Off にするのは提案で、12-24 に NVDA と Narrator で確かめてから決める（§4.4.1「InfoBar の二重の読み」））
  - 閉じるボタンの名前は行 LC4 の文言「閉じる」である
  - 決定（[実装の PR #1391 の問い 1〜3](https://github.com/YUKIKEDA/XylemUI/pull/1391#issuecomment-7845185406)）: 題・本文・操作・閉じるボタンは、部品を作る時に 1 回だけ作り、閉じている間も残す。閉じると根のノードを layout から外し（`Hidden`）、a11y の木からも外れる。WinUI の InfoBar も、閉じた時にテンプレートを残したまま見えなくし、a11y の木から外す（`controls/dev/InfoBar/InfoBar.cpp` 215〜216 行目）。閉じるボタンは中身の無いボタンで、字形は `Panel` が描く。`Panel` が null の時は、題・本文・操作・閉じるボタンを、WinUI のテンプレートの順（`InfoBar.xaml` 113〜115・127 行目）に、塗りの無い行に並べる
  - 決定（[実装の PR #1391 の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1391#issuecomment-7845185406)）: 閉じた時は節を黙って外し、読み上げない。WinUI は閉じる前に UIA の通知のイベントで「InfoBar dismissed」を出す（`controls/dev/InfoBar/InfoBar.cpp` 208〜212 行目、`InfoBarAutomationPeer.cpp` 33〜43 行目、`Strings/en-us/Resources.resw` 128〜130 行目）が、XylemUI には命令で読ませる口も通知のイベントも無い（§4.4.1「ライブリージョン」）。Fluent v9 の MessageBar も、出た時にだけ読ませる（`react-message-bar/library/src/components/MessageBar/useMessageBar.ts` 36〜42 行目）。閉じた時の読み上げは、行 AX5 で命令で読ませる口を決める時に決め直す。行 AX5 で決め直した（2026-12-23 にオーナーが推奨の「WinUI と同じ分け方」を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7994726410)）: 閉じた時は、訳した「InfoBar dismissed」を、開いた時と同じ Processing の通知で出す（§4.4.1「命令で読ませる口」）
- **通知（Toast）:** 窓の中の通知である。窓の外の OS の通知は扱わない
  - 1 つずつ出し、ほかは待ち行列で待たせる（決定（11 巡目））。Flutter の SnackBar は待ち行列で 1 つずつ出す（`material/scaffold.dart` 198〜199 行目）。zed の `ToastLayer` は 1 つだけを持ち、新しいものが前のものを置き換える（`crates/workspace/src/toast_layer.rs` 141〜153 行目）。Avalonia は既定で 5 つまで重ねる（`Notifications/WindowNotificationManager.cs` 45〜46 行目）
  - 操作のある通知は自動で消さない。ホバーかフォーカスの間は時間を止める（決定（11 巡目）。WCAG 2.2 の 2.2.1）。Flutter も、操作のある SnackBar の既定を消えないもの（`persist`）にする（`material/snack_bar.dart` 303 行目）。zed はホバーの間に時間を止め（`toast_layer.rs` 246〜253 行目）、再開した時の残りを 800 ms 以上にする（16・175〜186 行目）
  - 決定（[問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 再開した時の残りを 800 ms 以上にする（zed の `MINIMUM_RESUME_DURATION`）。残りが短いまま再開すると、ポインタを離した直後に消えて、読み終えられない
  - 決定（[問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 既定の表示時間は、OS の「通知を表示する時間」の設定にする。Windows は `SystemParametersInfo(SPI_GETMESSAGEDURATION)` で秒を読み、読めない時と、その設定を持たない OS は 5 秒にする。Microsoft の `SystemParametersInfoW` の文書は、`SPI_GETMESSAGEDURATION` を "Retrieves the time that notification pop-ups should be displayed, in seconds." とし、"Users with visual impairments or cognitive conditions such as ADHD and dyslexia might need a longer time to read the text in notification messages." と書く。WinUI の ToolTip も、出している時間をこの値で決め、読めなければ 5 秒にする（`dxaml/xcp/dxaml/lib/ToolTipService_Partial.cpp` 449〜459 行目、`ToolTipService_Partial.h` 19 行目）。比べた既定は、Fluent v9 が 3 秒（`react-toast/library/src/state/vanilla/createToaster.ts` 30 行目）、Flutter が 4 秒（`material/snack_bar.dart` 29 行目）、Avalonia が 5 秒（`Notifications/Notification.cs` 39 行目）、zed が 10 秒（`toast_layer.rs` 15 行目）で、OS の設定を読むものは無い。読む値は §6.0 の `IPlatformSettings.MessageDuration`（決定（[問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)））で、設定が変わると次に出す通知から使う
  - 決定（[問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 窓が非アクティブの間は時間を止める。Fluent v9 は `pauseOnWindowBlur` を持ち、既定は止めない（`createToaster.ts` 28 行目）。Flutter と zed は止めない。利用者が別の窓にいる間に消えると、読む機会が無い
  - 通知のアンカーは窓の主の根のノードで、§7.3 の種類 1（`PopupShowMode.Transient`）、light dismiss はオフで開く（アンカーは行 PP1 の 2 巡目の問い 12、種類 1 で light dismiss の既定がオフであることは §7.3「ポップアップの 3 つの種類」の「閉じ方」）。種類 1 は Esc を出方に使うので、通知は Esc を自分の動作に割り当てない（§7.3「キーボードで入る」）。閉じるのは、閉じるボタン、操作の実行、時間切れ、`ToastHandle.Close`、`ToastHost` を取った Scope の破棄である
  - 決定（[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: モーダルが開いている間に出した通知は、§7.3「重なり」の規則のまま、そのモーダルの後ろに入れ、後ろにある間は時間を止める。Flutter も、SnackBar の時間を、Scaffold の route が一番上の間だけ数える（`material/scaffold.dart` 616〜627 行目）。モーダルの中の誤りは、モーダルの中の InfoBar かフォームの知らせ（行 B9）で出す
  - 決定（[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 置き場所の既定は、窓の下の端の、終わりの側（左から右の言語では右下）にする。Fluent v9 の既定は `bottom-end`（`createToaster.ts` 29 行目）、zed は下の中央（`toast_layer.rs` 232〜240 行目）、Avalonia は右上（`Notifications/WindowNotificationManager.cs` 29〜30 行目）である。`ToastHost` を取る時の引数で変えられる
  - 決定（[問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 開く口は、行 B7 の `Dialogs.Use()` と同じく、組み立てる時に `Toasts.Use()` で取る `ToastHost` で、ハンドラの中で `Show` を呼ぶ（上のコード）。待ち行列は窓ごとに 1 つで、`ToastHost` は窓の待ち行列に足す
  - 決定（[問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: `Key` が同じ通知が出ているか待っている間は、新しい `Show` を足さず、前の通知の `ToastHandle` を返す。Fluent v9 も、同じ `toastId` の通知を足さない（`createToaster.ts` 105〜110 行目）。1 つずつ出す形では、同じ誤りを繰り返し出すと、待ち行列がその数だけ伸びる
  - 決定（[問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 通知も InfoBar と同じ重さ `InfoSeverity` を持ち、役とライブリージョンは InfoBar の規則（問い 9）にする。Fluent v9 の Toast は `intent` を持つ（`useToastContainer.ts` 14〜19 行目）。Flutter の SnackBar はライブリージョンの真偽だけを持ち（`material/snack_bar.dart` 828〜830 行目）、重さを持たない
  - 決定（[問い 10](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 通知の操作を走らせる既定のキーは足さない。中へは §7.3 の Tab と F6 で入る。zed は `shift-alt-enter` を `toast::RunAction` にする（`assets/keymaps/default-windows.json` 654 行目、`toast_layer.rs` 20〜40 行目）
  - 閉じるボタンの名前は行 LC4 の文言「閉じる」である
  - 実装（行 B6 の実装の 3 つ目、実装の PR #1418）: 待ち行列は窓の木ごとに 1 つで、`ToastHost` は自分の Scope と置き場所・見た目・動きを持ち、窓の待ち行列に足す。通知は、その通知を出した `ToastHost` の置き場所・見た目・動きで出る。時間は窓の時計（`UiTree.Time`）のタイマーで数え、UI スレッドへ送る（行 B7 のホバーカードと同じ）。待つ間はフレームを走らせない。止めるのは、ポインタが上にある間、フォーカスが中にある間（中の節の間を動く間も止めたまま）、窓が非アクティブの間（`WindowControls.IsActive`）、モーダルが前にある間（`OverlayPopupHost.IsBehindModal`。ポップアップが開くか閉じ始めるたびに読み直す）である。`ToastHost.Show` は UI スレッドの同期コンテキストを要る（無ければ `InvalidOperationException`。行 B7 の `DialogHost` の取り消しのトークンと同じ）。`Duration` が 0 以下なら `ArgumentOutOfRangeException` にする。閉じるボタンは InfoBar と同じ中身の無いボタンで、作る関数を共有する。確かめ方は `XylemUI.Desktop.Tests` の `ToastTests` と `UiaTests.B6` で、HarfBuzz を要る文字の葉を置くので、InfoBar と同じく Windows のテストのプロジェクトに置く。出すフレームと閉じるフレームの費用は `XylemUI.E2E` の `toast` で測った（`docs/benchmarks/b6-toast.md`）。出すフレームの割り当ては中身を作る 9,472 バイト、閉じるフレームは 0 バイトで、通知を出したままのフレームは通知の無い時と同じ時間で割り当て 0 である
  - モーダルの後ろにある間の読み上げ（Issue #1747 でオーナーが決定）: 文は出た時に読み上げ、操作のボタンと閉じるボタンは、モーダルが去り始めるまで支援技術に見せない（§4.4.1「モーダルの後ろ」）
  - 決定（[実装の PR #1418 の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7860172134)）: `ToastHost.CloseAll` は、窓の待ち行列の全部（ほかの `ToastHost` が出したものも）を閉じる。Flutter の `ScaffoldMessengerState.clearSnackBars`（`material/scaffold.dart` 463〜472 行目）、Fluent v9 の `dismissAllToasts`（`react-toast/library/src/state/vanilla/createToaster.ts` 96〜99 行目、Toaster ごと）、Avalonia の `WindowNotificationManager.CloseAll`（`Notifications/WindowNotificationManager.cs` 190〜194 行目、窓ごと）も、誰が出したかによらず、待ち行列を持つ単位で全部を閉じる
  - 決定（[問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7860172134)）: `ToastHandle.Closed` は、通知が消える動きを終えて消えた時に終わる。出ないまま待ち行列から外れた時と、`ToastHost` を取った Scope が破棄された時は、すぐに終わる。Flutter の `hideCurrentSnackBar` は消える動きの後に終え（`material/scaffold.dart` 440 行目）、Avalonia も消える動きの後に `onClose` を呼ぶ（`WindowNotificationManager.cs` 148〜152 行目、`NotificationCard.cs` 160〜167 行目、`Avalonia.Themes.Fluent/Controls/NotificationCard.xaml` 80 行目）。Fluent v9 は閉じ始めと消えた後の両方を知らせる（`createToaster.ts` 112〜121 行目、`components/ToastContainer/useToastContainer.ts` 111 行目）。行 B7 の `DialogHost` の `Task`（閉じ始めに終わる）とは揃わない
  - 決定（[問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7860172134)）: 操作のボタンは、先に操作を走らせ、その後で通知を閉じる。Flutter の `SnackBarAction`（`material/snack_bar.dart` 153〜154 行目）、Fluent v9 の `ToastTrigger`（`components/ToastTrigger/useToastTrigger.ts` 31〜33 行目）、Avalonia の通知（`WindowNotificationManager.cs` 154〜158 行目）も、この順である
  - 決定（[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7860172134)）: 次の通知は、前の通知が消える動きを終えて消えた後に出す。Flutter（`material/scaffold.dart` 396〜406 行目）と Fluent v9（`useToastContainer.ts` 131〜135 行目、`createToaster.ts` 123〜138 行目）も、前の通知の動きが終わってから次を出す。消えた時に、次を出す仕事を UI スレッドの待ち行列に送る。窓や Scope を捨てている途中で、別の通知のポップアップを開かないためである。消える動きの間の通知は「出ている」に入らず、同じ `Key` の `Show` は新しい通知を足す
  - 決定（[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7860172134)）: `SPI_GETMESSAGEDURATION` が 0 秒を返した時は、読めなかった時と同じく前の値（初めは 5 秒）を使う。0 秒で消える通知は読めず、WCAG 2.2 の 2.2.1 に反する。WinUI の ToolTip は 0 もそのまま使う（`dxaml/xcp/dxaml/lib/ToolTipService_Partial.cpp` 449〜458 行目）
- **TeachingTip:** 行 B7 の `Transient` の Flyout と、行 PP1 の種類 1 の上に作る（決定（11 巡目））。light dismiss の既定はオフで、閉じるのは閉じるボタンか `isOpen` だけである（§7.3「閉じ方」）。WinUI の TeachingTip も `IsLightDismissEnabled` を持ち、既定は false である（`controls/dev/TeachingTip/TeachingTip.idl` 122〜123 行目）
  - 決定（[問い 14](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 対象の無い形を持ち、窓の主の根をアンカーにして、窓の下の端の終わりの側に置く。WinUI の `Target` は省ける（`TeachingTip.idl` 104 行目）
  - 決定（[問い 22](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)）: 対象の無い形は `TeachingTipOptions.Placement` を読まず、いつも窓の下の端の終わりの側に置く。`Placement` は対象のある形だけが使う
  - 種類 1 は Esc を出方に使うので、TeachingTip は Esc を自分の動作に割り当てない（§7.3「キーボードで入る」。通知と同じ）
  - 決定（[問い 15](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 役は Dialog（`Modal` なし）で、名前は題である。行 B7 の Flyout と同じ役である。WinUI は、light dismiss がオンなら Window、オフなら Pane にし（`controls/dev/TeachingTip/TeachingTipAutomationPeer.cpp` 17〜26 行目）、開いた時に通知のイベントを出す（105〜119 行目）。命令で読ませる口は行 AX5 なので、この行は開いた時の読み上げをライブリージョン（Polite）で出す。行 AX5 で、開いた時は WinUI と同じ Other・CurrentThenMostRecent の通知で読ませ、ライブリージョンをやめることにした（§4.4.1「命令で読ませる口」。[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7994726410)）
  - 実装（行 B6 の実装の 4 つ目）: 行 B7 の Flyout の作り（`Flyout.cs` の `OpenFlyout`）を `Transient` で使い、light dismiss のスイッチ（§7.3）に `TeachingTipOptions.IsLightDismissEnabled` を渡す。開いてもフォーカスを動かさないのは、light dismiss がオンの時も同じである（§7.3 の種類 1 の規則）。WinUI はオンの時に中の最初のノードへフォーカスを移す（`TeachingTip.cpp` 1349〜1355 行目）が、この行は種類 1 の上に作るので移さない。対象のある形は、Flyout の `Transient` と同じ門を通し、対象の押下で閉じた後のクリックで開き直さない（行 B7 の PR #1137 の問い 1）。Esc は Flyout と同じく行 B7 のダイアログのキーで取らず、窓の `popup::Dismiss` へ送る（§7.3 の表のとおり、オフなら中の Esc はフォーカスだけを戻す）
  - 実装: 対象の無い形は、Dialog と同じ大きさの無い節（親の流れの外）を返し、ポップアップはその節でなく木の根に置く。窓の根の関数が走る間は木にまだ根が無い（根は関数が返った後の `NotifyWindowResized` で決まる）ので、Core の `PopupBlock` は、アンカーを渡されなければ開く時に `UiTree.Root` を読み、根がまだ無ければ次のフレームまで待つ（アンカーが根に入るのを待つのと同じ道）。置き場所は通知の `ToastPlacement.BottomEnd` と同じで、窓の中の右下の角から左上へ伸ばす
  - 決定（[PR #1484 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1484#issuecomment-7889710672)）: 閉じるボタンは、light dismiss がオフの時だけ中身の後に置き、オンの時は置かない。WinUI も、閉じるボタンの文言も操作のボタンも無い時、オフなら見出しの閉じるボタン（`AlternateCloseButton`）を出し、オンなら隠す（`TeachingTip.cpp` 751〜785 行目の `UpdateButtonsState`、`TeachingTip.xaml` 76〜85 行目）。Fluent v9 の `TeachingPopoverHeader` は、いつも閉じるボタンを出す（`react-teaching-popover/library/src/components/TeachingPopoverHeader/useTeachingPopoverHeader.tsx` 60〜68 行目）。閉じるボタンは InfoBar・通知と同じ中身の無いボタン（`CloseButton`）で、名前は行 LC4 の「閉じる」である。中身と閉じるボタンは塗りの無い行に並べ、見た目はテーマ（行 B6 の実装の 6 つ目）が渡す。WinUI の尾（`TailVisibility`、`TeachingTip.cpp` 301 行目）も、その見た目に入る
  - 決定（[PR #1484 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1484#issuecomment-7889710672)）: 役 Dialog の節に `Live` の Polite を書く。名前とライブの設定を持つ節が足されると LiveRegionChanged が出る（§4.4.1「ライブリージョン」）。中の節は、自分で書かなければ親の設定を継ぐ（accesskit_consumer の `node.rs` 906〜910 行目）。継いだままでは、題・本文・閉じるボタンも足された時にそれぞれ LiveRegionChanged を出す（accesskit_windows の `adapter.rs` 256〜263 行目は、足された節ごとに出す）。そこで、中身と閉じるボタンを、名前の無い役 Group の箱で包み、その箱に `Live` の Off を書いて、開いた時に出るのを TeachingTip の節の 1 つにする。役の無い節は a11y の木に入らず、書いた設定がどの節にも届かないので、Group にした
  - 決定（[PR #1484 の B1](https://github.com/YUKIKEDA/XylemUI/pull/1484#issuecomment-7897086424)）: 開いた時に読まれるのが 1 回であることは、NVDA のテスト（`SampleSpeechTests.TeachingTip_OpenedByItsButton_IsAnnouncedOnce`、ja と en）で確かめる。UIA のテスト（`UiaTests.TeachingTip_IsReadByUia_AndOnlyItRaisesLiveRegionChanged`）は、LiveRegionChanged が 1 回以上届き、出したのがどれも TeachingTip の節であることを確かめ、回数は見ない。測った事実（PR #1484 の 2026-12-20 の CI）: 開いた時に Core が AccessKit へ渡す更新は 1 回で、AccessKit もその更新でイベントを 1 回出す（`adapters/windows/src/adapter.rs` 256〜263 行目）。それでも、managed のクライアント（`System.Windows.Automation`）と COM のクライアント（`IUIAutomation::AddAutomationEventHandler`）のどちらにも、同じ要素から 2 回届いた。役が Dialog・Group・Status（InfoBar と通知の役）の節を木に足した時も同じで、TeachingTip の作りにはよらない。NVDA は ja・en とも題を 1 回だけ読んだ
- **進み具合のダイアログ:** 行 B7 の Dialog とこの行の `Progress` の上に作る（行 B7 の Grill の 1 巡目の 16）。役は Dialog と Modal で、中に役 ProgressBar の節を持つ。取り消しのボタンは行 B7 のボタンの並びの取り消し（`DialogButtonKind.Cancel`）で、Esc でも押される（§13.1「ダイアログとフライアウトの組」の「キー」）。文言は行 LC4 の「キャンセル」である
  - 決定（[問い 16](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: `DialogHost` に `ProgressAsync(string title, Func<IProgress<double?>, CancellationToken, Task> work, ProgressDialogOptions? options = null)` を足す。作業の `Task` が終わると閉じ、取り消しのボタンは `CancellationToken` を取り消す。`IProgress<double?>` の null は不定である。Qt の `QProgressDialog` は、既定で値が最大に届くと元に戻して閉じる（`autoReset` と `autoClose`、`qprogressdialog.cpp` 64〜65・558・661 行目）
  - 決定（[問い 19](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)）: `ProgressDialogOptions` は、本文 `Message`（null は無し）、取り消しのボタンの文言 `CancelLabel`（null は行 LC4 の「キャンセル」）、`Dialog`（`DialogOptions?`、行 B7 の `MessageOptions.Dialog` と同じ）を持つ
  - 決定（[問い 20](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)）: 取り消しのボタンを押すと、`CancellationToken` を取り消し、ボタンを使えなくし、作業の `Task` が終わるまでダイアログを開いたままにする。閉じるのは作業が終わった時だけで、問い 17 と同じく、作業の途中の窓に操作が届かない
  - 決定（[問い 21](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)）: 作業が投げた例外は、ダイアログを閉じてから、`ProgressAsync` の返す `Task` に載せる。取り消しで作業が `OperationCanceledException` を投げた時は、その `Task` を取り消し済みで終える
  - 決定（[問い 17](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）: 開くまでの待ちを持たず、呼んだらすぐ開く。Qt は既定で 4,000 ms 待ち、早く終わる作業ではダイアログを出さない（`qprogressdialog.cpp` 32・710〜720 行目）。待つ間はモーダルが無いので、利用者は作業の途中の窓を操作できる
  - 決まったことから出る細部（実装の 5 つ目で書いた）: 背景の押下でも、フォーカスがダイアログの中に無い時の Esc（Core の `popup::Dismiss`）でも閉じない。作業の間は `PopupBlock.KeepsOpen` がいつも真で、`ProgressDialogOptions.Dialog` の `DismissOnBackdropPress` も閉じない（問い 20 の「閉じるのは作業が終わった時だけ」。WinUI の ContentDialog も light dismiss を持たず、閉じるボタンの押下を遅らせる口は deferral である（`dxaml/xcp/dxaml/lib/ContentDialog_Partial.cpp` 840〜873 行目））。持ち主の scope が破棄されるとダイアログは消え、作業の `CancellationToken` を取り消す。返す `Task` は、その後も作業の終わりに従う（行 B7 の「持ち主が消えた時」）。作業が `Task` を返す前に投げた例外と、`null` を返したこと（`InvalidOperationException`）も、問い 21 のとおりダイアログを閉じてから `Task` に載せる。報告は、UI スレッドからならその場で、ほかのスレッドからなら UI スレッドの同期コンテキストに送って出す。UI スレッドが出すより速く来た報告は、最後の値だけを出す。作業が終わった後の報告は何も出さない。UI スレッドに同期コンテキストが無ければ `InvalidOperationException` を投げる（行 B7 の、token を持つダイアログと同じ）
  - 決定（[PR #1492 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1492#issuecomment-7888848503)）: 最初の報告までは不定にする。Fluent v9 の ProgressBar は値が無ければ不定で（`react-progress/library/src/components/ProgressBar/useProgressBar.tsx` 49〜51 行目）、Flutter も `value` が null なら不定である（`material/progress_indicator.dart` 78〜81 行目）。WinUI の ProgressBar と Qt の `QProgressDialog` は、値の 0（空の棒）から始まる
  - 決定（[PR #1492 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1492#issuecomment-7888848503)）: 棒の見た目は `DialogPresenter.Progress`（`Func<ProgressView, Element>?`、既定の null は見た目なし）から取り、ダイアログの中の `Progress` の `Indicator` に渡す。`await` の API のダイアログの見た目が presenter の `Surface` と `Button` から来るのと同じ口である（PR #1137 の問い 2）。Fluent の presenter は、行 B6 の実装の 6 つ目で Fluent の棒を返す。退けた案は、`Indicator` の無いどの `Progress` にも効く文脈（`Primitive.TooltipFrame` の形）と、`ProgressDialogOptions.Indicator` である
  - 確かめ方: ダイアログの題は文字の葉なので、テストは `XylemUI.Desktop.Tests` の headless の窓に置く（`ProgressDialogTests`。上の「確かめ方」の InfoBar と通知と同じ）。UIA で読む形は `UiaTests.ProgressDialog_IsReadByUia_AsAModalWindowWithAProgressBar` である。NVDA の読み上げは、`XylemUI.ScreenReader.Tests` の `SampleSpeechTests.Status_ProgressDialog_ReadsTheTitleMessageAndPercent_AndClosesOnCancel` が日本語と英語で確かめる（`samples/Status` の「Progress dialog」。開いた時の題・本文・キャンセル、最初の報告の後の百分率、キャンセルの後に開いたボタンへフォーカスが戻ること）。取り消しのボタンが使えなくなることは、サンプルの作業が取り消しですぐ止まり、読み上げに出る間が無いので、`ProgressDialogTests` で確かめる
- **型の細部（決定（[問い 22](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840)））:** 問い 1〜18 が決めたのは方針で、上のコードの次の細部は、設計の PR #1303 の問い 22 で決めた
  - `ToastHost.CloseAll()` と `ToastHandle.Closed`（`Task`、閉じた理由を持たない）
  - `ToastPlacement` の 6 つの値
  - `ToastRequest.Duration`（null は OS の設定）と `ToastAction`（文言と動作）
  - `InfoBarContent.IsClosable`（既定 true）
  - `ProgressOptions.Indicator` と `ValueText`（null は百分率）、`MeterOptions` の同じ 2 つ
  - `MeterRegion` の 3 つの値と、`Maximum` が `Minimum` 以下の時の `ArgumentOutOfRangeException`
  - `Progress` の NaN を `ErrorReporting` へ送り 0 として出すこと
  - `TeachingTipOptions` の 3 つの項目（`IsLightDismissEnabled` の既定 false は §7.3 の種類 1 の既定、`Placement` の既定 `Below`、`Motion`）と、対象の無い形が `Placement` を読まないこと
- **Fluent のツールチップ（決定（[問い 1〜3](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7862706560)、[Q1〜Q3](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7862769005)））:** Theme.Fluent に、静的な `Fluent.Tooltip(Element anchor, Func<Element> content, TooltipOptions? options = null)` と `Fluent.Tooltip(Element anchor, string text, TooltipOptions? options = null)` を置く。どちらも Primitives の `Tooltip`（上の「Tooltip・Select・メニューのアクセスキー」）に、中身を Fluent の板で包んだものを渡す。出し入れ・置き場所・時間は Primitives のままである。WinUI の ToolTip と Fluent v9 の Tooltip も、アプリの中身（文字か要素。Fluent v9 の `react-tooltip/library/src/components/Tooltip/Tooltip.types.ts` 11〜13 行目）をテーマの板で包む。拡張メソッドにしないのは、Primitives の拡張 `Tooltip` と名前がぶつかるためである
  - 板は Fluent v9 のツールチップのもの（`react-tooltip/library/src/components/Tooltip/useTooltipStyles.styles.ts` 18〜37 行目）: 背景 `colorNeutralBackground1`、文字 `colorNeutralForeground1` と `caption1`（`fontSizeBase200`・`lineHeightBase200`）、1 px の枠 `colorTransparentStroke`、余白 4・11・6・11、角 `borderRadiusMedium`、幅は 240 まで（21 行目）、影は `shadow8` の 2 つ（33〜36 行目。行 B2a の値の吹き出しと同じく、同じ大きさの箱で包んで 2 つ目を落とす）。行 B2a のスライダーの値の吹き出しと行 B10 の注釈付きスクロールバーの説明も、同じ板（`Fluent.TooltipBoard`、internal）を使い、文字のスタイルだけを変える（吹き出しは `caption1`、説明は `body1Strong`）
  - `Fluent.IconButton` のラベルのツールチップと、ラベルを畳んだ `Fluent.CommandBar` のボタンのツールチップも、この口で出す。前は板の無い文字だけを Primitives の `Tooltip` に渡しており、行 B4 の PageStack の見本（PR #1432）で、戻るボタンの「戻る」が板なしの暗い文字で出た
  - `FluentRoot.Wrap` は、`Primitive.TooltipFrame` に Fluent の板（`caption1`、幅は 240 まで）を配る（[答え (a)](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7863042019)。上の「Tooltip・Select・メニューのアクセスキー」の「テーマの見た目」）。そのため、窓の中のどの `Tooltip` も板に載る。Primitives が自分で作るツールチップ（`PageStack.cs` の戻るボタン、`CommandBar.cs` の「その他」、`TabStrip.cs` の閉じるボタンとスクロールのボタン）も同じである。PR #1432 で板なしで出た戻るボタンの「戻る」は、Primitives の `PageStack.cs` が作るツールチップだった。`Fluent.Tooltip` は、自分の中で同じ板を配ってから Primitives の `Tooltip` を呼ぶ。そのため、`FluentRoot` の外でも Fluent のテーマがあれば板に載り、板が 2 重にはならない
  - Fluent v9 の `appearance` の `inverted`（`Tooltip.types.ts` 54〜60 行目、`useTooltipStyles.styles.ts` 48〜51 行目）は持たない。WinUI の ToolTip には無い（Q3）
  - ポップアップの文字の色: ポップアップの根は窓の根の箱の子ではないので、文字の色を受け継がず、黒から始まっていた（§5.0「文字の色」）。`FluentRoot.Wrap` の Effect は、`WindowSurface.SetBackdrop` と同じ所で `WindowSurface.SetForeground(colorNeutralForeground1)` を呼び、窓はどのポップアップの根の文字もこの色から始める。Fluent v9 も、ポータルの土台にプロバイダーのクラスを付け（`react-portal/library/src/components/Portal/usePortalMountNode.ts` 248・255 行目）、プロバイダーの文字の色（`useFluentProviderStyles.styles.ts` 15〜16 行目）がポップアップに届く。色は窓に 1 つで、背景の色と同じ制約がある: 部分木で別のテーマ（§13.2「部分木の明暗」）を置いても、その中から開いたポップアップの文字は窓のテーマの色から始まる。アンカーの色を受け継ぐ形は採らない（塗りのボタンのツールチップが白い文字になる。Q1）
  - 確かめ方（`XylemUI.Theme.Fluent.Tests` の `FluentTooltipTests`）: 板の色・枠・影・余白・`caption1`、240 の幅、2 つの口と null を拒むこと、IconButton と CommandBar のツールチップの板、FluentRoot の下で Primitives の `Tooltip` とコマンドバーの「その他」のツールチップが板に載ること、色を持たないポップアップの文字が暗いテーマで白・明るいテーマで `colorNeutralForeground1` になること（WARP の画素）、ツールチップを出したままテーマを切り替えるフレームの割り当て 0、明・暗・ハイコントラストの golden（`fluent-tooltip-*.png`）。`XylemUI.Core.Tests` の `WindowSurfaceTests` で、`SetForeground` が違う値だけを知らせて最後の値を持つことと、UI スレッドの外で投げること。`XylemUI.Primitives.Tests` の `TooltipTests` で、配った関数が中身を包み、配らなければ中身をそのまま出すこと。`XylemUI.Core.Tests` の `WindowCoreTests.SetPopupText_ANewColor_BuildsTheOpenPopupsAgain_TheSameAsksForNoFrame` で、窓の `SetPopupText` の違う色が開いているポップアップの表示リストを 1 つのフレームで作り直し、始めの色（黒）と同じ色はフレームを求めないこと。色そのものは文字にしか届かず、Core のテストは文字を形にしないので、色は上の WARP の画素で確かめる
  - 費用（PR #1438 の `XylemUI.E2E tooltip fluent`、NativeAOT）: Fluent の板を出すフレームは、板の無い文字より 4.7 µs と 1,136 B 多い（14.4 → 19.1 µs、3,728 → 4,864 B）。段ごとには分けていない。ツールチップを出すフレームでだけ払う費用で、定常のフレームではないためである（出す時の割り当ては、中身を作るので前から 0 ではない。行 B2a の値の吹き出しと同じく、出すごとの割り当てとして認められている。PR #1152 の問い 11）。出したまま動かすフレームは板があっても 1.5 µs、割り当て 0 B で、板の無い時と同じである
- **テーマ（実装の 6 つ目、Theme.Fluent）:** どの部品も、Primitive の見た目の口（`Indicator`・`Panel`・`Motion`・`DialogPresenter.Progress`）に Fluent の見た目を渡す。値は Fluent v9（microsoft/fluentui `1f59fc2`）を写し、一時停止と誤りの不定の形は WinUI（microsoft-ui-xaml `3f2cbed9`）を写す。どの値もトークンから読み、高コントラストではトークンがシステムの色になる。実装の 6 つ目の問い 1〜12 は、2026-12-21 にオーナーがすべて推奨の (a) に決めた（[PR #1509 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1509#issuecomment-7902038055)）。下に「問い N で決定」と書く。

```csharp
// XylemUI.Theme.Fluent の Fluent に足す
public static Element ProgressBar(IReadOnlySignal<double?> value, ProgressOptions? options = null, ProgressBarThickness thickness = ProgressBarThickness.Medium);
public static Element ProgressRing(IReadOnlySignal<double?> value, ProgressOptions? options = null, ProgressRingSize size = ProgressRingSize.Medium);
public static Element Meter(IReadOnlySignal<double> value, MeterOptions? options = null, ProgressBarThickness thickness = ProgressBarThickness.Medium);
public static Element InfoBar(Signal<bool> isOpen, InfoBarContent content);
public static ToastHostOptions ToastHostOptions(ToastPlacement placement = ToastPlacement.BottomEnd);   // Toasts.Use に渡す（問い 7）
public static Element TeachingTip(Element target, Signal<bool> isOpen, Func<Element> content, TeachingTipOptions? options = null);
public static Element TeachingTip(Signal<bool> isOpen, Func<Element> content, TeachingTipOptions? options = null);
public static Element InfoBadge(IReadOnlySignal<int> count, InfoBadgeOptions? options = null);   // 問い 11
public static Element Skeleton(params ReadOnlySpan<Element> items);                                // 問い 12
public static Element SkeletonItem(SkeletonShape shape = SkeletonShape.Rectangle, float size = 16, SkeletonAnimation animation = SkeletonAnimation.Wave, SkeletonAppearance appearance = SkeletonAppearance.Opaque);

public enum ProgressBarThickness : byte { Medium, Large }                                                       // 2 と 4
public enum ProgressRingSize : byte { ExtraTiny, Tiny, ExtraSmall, Small, Medium, Large, ExtraLarge, Huge }     // 16〜44
public enum InfoBadgeColor : byte { Brand, Danger, Important, Informative }
public enum InfoBadgeSize : byte { Tiny, ExtraSmall, Small, Medium, Large, ExtraLarge }                         // 6〜32
public enum SkeletonShape : byte { Rectangle, Square, Circle }
public enum SkeletonAnimation : byte { Wave, Pulse }
public enum SkeletonAppearance : byte { Opaque, Translucent }

public sealed record InfoBadgeOptions
{
    public InfoBadgeColor Color { get; init; }                     // 既定 Brand
    public InfoBadgeSize Size { get; init; } = InfoBadgeSize.Medium;
    public bool Dot { get; init; }
    public int OverflowCount { get; init; } = 99;                  // これを超えると「99+」
    public bool ShowZero { get; init; }
}

// FluentDialogPresenter は DialogPresenter.Progress に Fluent の ProgressBar（Medium）を返す
```

| 部品 | 値 | 出典（`1f59fc2` の react-components の各パッケージ、または microsoft-ui-xaml `3f2cbed9`） |
| --- | --- | --- |
| ProgressBar | 親の幅、高さ 2（Large は 4）、角は `borderRadiusMedium`（高さの半分まで）。溝 `colorNeutralBackground6`、棒 `colorCompoundBrandBackground`、一時停止 `colorPaletteDarkOrangeBackground3`、誤り `colorPaletteRedBackground3`。高コントラストは溝 CanvasText、棒 Highlight | `react-progress` の `useProgressBarStyles.styles.ts` 17〜20・25〜93 行目 |
| ProgressBar の値の動き | 0.01 を超える値へは幅を 300 ms の CSS の ease で動かし、0.01 以下へはすぐに置く | 同 13〜15・61〜65 行目 |
| ProgressBar の不定 | 溝の 33% の幅の棒が、1 周 3 秒で左の外から右の端へ等速で動く。棒の上に `colorNeutralBackground6`・透明・`colorNeutralBackground6` の勾配を重ねる | `progressBarMotions.ts` 9〜16 行目、`useProgressBarStyles.styles.ts` 66〜74 行目 |
| ProgressBar の動きを減らした形 | 棒が溝の全体を覆い、透明度が 1 周で 0.2→1→0.2 と動く。ここでは止まった `Phase` の透明度で描く（問い 10） | `useProgressBarStyles.styles.ts` 75〜78 行目、`progressBarMotions.ts` 18〜21 行目 |
| 一時停止と誤りの不定 | 動きを止め、溝の全体をその状態の色で塗る（問い 4） | `ProgressBar.xaml` 113〜149 行目（IndeterminatePaused・IndeterminateError） |
| ProgressRing | 幅は 16 + 4 × 大きさの番号（Medium は 32）、線は Small まで 2、Huge は 4、ほかは 3。溝 `colorBrandStroke2Contrast`、弧 `colorBrandStroke1`。高コントラストは溝 HighlightText、弧 Highlight。値がある時は上から時計回りに値の分を描く（WinUI の決まった値の輪） | `react-spinner` の `useSpinnerStyles.styles.ts` 50〜56・139〜185 行目、`useSpinner.tsx` 20 行目 |
| ProgressRing の不定 | 1 回転 1.5 秒。弧は回転の半分ごとに `curveEasyEase` で 30° から 255° へ開いて戻る。動きを減らした形は、120° から 360° へ濃くなる止まった尾（円錐の勾配）を、止まった回転で描く（問い 10） | 同 39〜121 行目 |
| Meter | ProgressBar の溝と棒で、動かない。区分の色は、最適が棒の色、準最適が `colorPaletteDarkOrangeBackground3`、悪いが `colorPaletteRedBackground3`（問い 6） | ProgressBar と同じ |
| InfoBar | MessageBar: 高さ 36 以上、始まりの余白 12、枠 1、角 `borderRadiusMedium`。情報は `colorNeutralBackground3` と `colorNeutralStroke1`、成功・警告・誤りは状態の色の Background1 と Border1。重さの塗りの図像 20（Info・CheckmarkCircle・Warning・DiamondDismiss）の後に 8 の間。題は body1Strong、本文は body1 で、題の後に 4 の間。本文・操作・閉じるボタンの終わりに 12 の余白。1 行に入らない時は、本文と操作を次の行へ回す（問い 9）。題の後の 4 は Fluent v9 では空白の文字なので、折り返した行の間には空けない（`useMessageBarTitleStyles.styles.ts` 17〜19 行目） | `react-message-bar` の `useMessageBarStyles.styles.ts` 14〜36 行目、`useMessageBarBodyStyles.styles.ts` 15 行目、`useMessageBarActionsStyles.styles.ts` 19〜25 行目、`useMessageBarTitleStyles.styles.ts` 17〜19 行目、`getIntentIcon.tsx` 6〜20 行目 |
| 閉じるボタン | InfoBar・通知・TeachingTip で共通。中くらいの透明のアイコンボタンに Dismiss20Regular（問い 8） | MessageBar のストーリーの `<Button appearance="transparent" icon={<DismissRegular />} />` |
| 通知 | 幅 292、余白 12、枠 1（`colorTransparentStroke`）、`colorNeutralBackground1`、角 `borderRadiusMedium`、shadow8。窓の端から横に 20（中央は 0）、縦に 16、各通知の上に 16。題は semibold 14・行 20 で、重さの塗りの図像 16 の後に 8 の間。本文は 6 下、操作はリンクの見た目で 16 下。出る時と消える時は 400 ms の `curveEasyEase` で薄れる（Fluent v9 の出る前の 200 ms の待ちは持たない）。閉じるボタンは題の行の終わり（Fluent v9 の `ToastTitle` の `action` の枠）に置くので、木の順と Tab の順は「閉じる → 操作」になり、F6 で通知に入ると閉じるボタンに着く（`renderToastTitle.tsx` 16〜18 行目。`ToastFooter` は題の後。[PR #1509 の指摘 B1 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1509#issuecomment-7903453581)）。InfoBar の「操作 → 閉じる」とは違う | `react-toast` の `useToasterStyles.styles.ts` 17 行目、`getPositionStyles.ts` 21 行目、`useToastContainerStyles.styles.ts` 16 行目、`useToastStyles.styles.ts` 12〜24 行目、`useToastTitleStyles.styles.ts` 14〜36 行目、`useToastBodyStyles.styles.ts` 13〜22 行目、`useToastFooterStyles.styles.ts` 14〜21 行目、`useToastTitle.tsx` 62〜76 行目、`Collapse.ts` 112〜125 行目 |
| TeachingTip | ポップオーバーの板（`colorNeutralBackground1`、枠 1、shadow16、body1）に、角 `borderRadiusXLarge`、余白 16、幅 320 以上。閉じるボタンは中身の後の上に、8 の間をあけて置く。動きはフライアウトと同じ。指す三角（tail）は、ポップオーバーの中くらいの矢印で、高さ 8 である。一辺 8 × √2 の正方形を 45° 回し、中心を板の枠の内側の端に置く（Fluent v9 の矢印は、位置を板の padding box から数えるため。PR #1549 の提案 1 は採らず、Fluent に合わせた。[PR #1549 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1549#issuecomment-7932953305)、[決定の記録](https://github.com/YUKIKEDA/XylemUI/pull/1549#issuecomment-7933316754)）。塗りは板と同じ `colorNeutralBackground1`、枠は 1 の `colorTransparentStroke`、先の角は `borderRadiusSmall` である。描くのは、正方形のうち枠の内側の端より外の半分だけである（Fluent v9 は `::before` を三角に切り抜く）。塗りは板の上に描き、枠の内側の端まで板の枠を覆う。高コントラストでも、板の枠の線は三角の根元で切れ、三角の枠に続く。影は板の下に描き、三角も板と同じ shadow16 の 2 つの影を落とす（Fluent v9 は板と矢印の全体に drop-shadow を掛ける。PR #1549 のレビューの B1）。影は枠の内側の端でだけ切り、ほかの 3 方は、ぼかしが消えるところ（オフセットとぼかしの標準偏差の 3 倍）まで描く。三角は、`PopupPlacedSide` の辺に、対象の中心の位置（`AnchorAt`）で描く。中心は辺の端から 8 + 4√2 より内に寄せない。三角の分だけ、板を対象から 8 遠ざける。辺が `None` の時（角から角への置き方、対象の無い形）は描かず、遠ざけもしない（問い 3。遠ざけないことは PR #1549 の提案 2 でオーナーが決定）。三角は板の一部で、押すと板を押したことになる。light dismiss がオンでも閉じず、三角の下の部品にも届かない。WinUI の `TailPolygon` も板と同じ入れ物の中にあり、`IsHitTestVisible` を外していない（`TeachingTip.xaml` 353 行目）。描く関数が三角の形のヒット領域（`DrawingContext.HitRegion`、§5.0）を書く（PR #1549 の提案 3 をオーナーが変えて決定。[PR #1549 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1549#issuecomment-7932953305)） | `react-teaching-popover` の `useTeachingPopoverSurfaceStyles.styles.ts` 15〜17 行目、`react-popover` の `usePopoverSurfaceStyles.styles.ts` 14〜17 行目と `usePopover.ts` 269・280〜282 行目、`react-positioning` の `createArrowStyles.ts` 73〜139 行目 |
| InfoBadge | CounterBadge: 高さと最小の幅が大きさ（Tiny 6、ExtraSmall 10、Small 16、Medium 20、Large 24、ExtraLarge 32）、横の余白は 6（Small は 4、ExtraLarge は 8）、角は円、caption1Strong（Small は caption2Strong）。色は Brand が `colorBrandBackground`、Danger が `colorPaletteRedBackground3`、Important が `colorNeutralForeground1`、Informative が `colorNeutralBackground5`。枠 1 の `colorTransparentStroke` は高コントラストで見え、その時の塗りは Canvas、文字は CanvasText。`OverflowCount` を超えると「99+」、0 は `ShowZero` が無ければ隠す。点は 6 で文字が無く、Tiny と ExtraSmall も文字が無い（問い 11） | `react-badge` の `useBadgeStyles.styles.ts` 18〜126 行目、`useCounterBadge.ts` 15〜50 行目、`useCounterBadgeStyles.styles.ts` 15〜20 行目 |
| Skeleton | 項目を縦に並べる。役は ProgressBar、状態 Busy、範囲なし（不定）。項目は読み上げの木の外（問い 12） | `react-skeleton` の `useSkeleton.ts` 48〜56 行目 |
| SkeletonItem | 長方形は親の幅で、高さが大きさ、角 4。正方形は大きさの四角、円は大きさの円。Opaque は `colorNeutralStencil1` の上を、`colorNeutralStencil1`→`colorNeutralStencil2`→`colorNeutralStencil1` の光が左の外から右の外へ 3 秒の ease-in-out で流れる。Translucent は `colorNeutralStencil1Alpha` の上を、透明→`colorNeutralStencil1Alpha`→透明の光が流れる。Pulse は塗りの透明度が 1 秒で 1→0.4→1。高コントラストでは stencil の色が CanvasText。動きを減らす設定の間は塗りだけ（Fluent v9 の 0.01 ms の 1 回の終わりの絵） | `useSkeletonItemStyles.styles.ts` 12〜184 行目 |

  - 問い 1 で決定: テーマだけの部品のうち、Fluent にも WinUI にも元の無い 5 つ（空の状態、結果の画面、数値の強調、時系列、キーと値の一覧）は、先に設計の問いの巡を持ち、行 B6 の実装の 7 つ目の PR にする。InfoBadge と Skeleton はこの PR に入れる
  - 問い 2 で決定: TeachingTip の見た目の口は、公開の `TeachingTipOptions.Panel`（`TeachingTipParts` を受ける）にする。InfoBar と通知の `Panel` と同じ形である
  - 問い 3 で決定: 指す三角（tail）は、先に Core にポップアップが実際に置かれた辺を読む口を足してから描く。この PR は三角なしで出し、その 2 つは後の PR にする（下の「実装の PR の分け方」）。読む口は `PopupPlacedSide`（§7.3「置き場所」の「置かれた辺」、Issue #1522）
  - 問い 4 で決定: 一時停止と誤りの形は WinUI のもの（不定の時は止めて、溝を状態の色で塗る）にする
  - 問い 5 で決定: Fluent の部品は `ProgressBar` と `ProgressRing` の 2 つにする（同じ `Progress` の上の見た目）
  - 問い 6 で決定: Meter の区分の色は、ブランド・警告・誤りの色にする
  - 問い 7 で決定: 通知の見た目は、`Fluent.ToastHostOptions()` を `Toasts.Use` に渡して入れる
  - 問い 8 で決定: InfoBar・通知・TeachingTip の閉じるボタンは、アイコンだけの透明のボタンにする
  - 問い 9 で決定: InfoBar は、1 行に入らない時に自動で折り返す（Fluent v9 の自動の reflow）
    - 折り返した形: 上の行に、アイコン・題・閉じるボタンを上端でそろえて置き、本文を題の下に、操作をその下の行の終わりに置く。上の余白は 10、操作の上は 10、下の余白は 8、終わりの余白は 12 である（`useMessageBarStyles.styles.ts` 44〜60 行目、`useMessageBarActionsStyles.styles.ts` 28〜35 行目）。操作が無い時も、下の 8 は残す（`bottomReflowSpacer`、`useMessageBarStyles.styles.ts` 38〜41 行目と `useMessageBar.ts` 63〜66 行目）
    - 順: 折り返した時は、閉じるボタンの後に操作が来る。キーボードも同じ順に進む（`renderMessageBarActions.tsx` 24〜26 行目）。操作にフォーカスがある時に形が替わっても、フォーカスは残る
    - 決め方: 全部の部品を中身の幅で並べた時の幅より、InfoBar の幅が狭ければ折り返す。Fluent v9 は、はみ出した時の幅を覚えて使う（`useMessageBarReflow.ts` 48〜60 行目）。ここでは、InfoBar の大きさか操作の中身の大きさが変わった時だけ部品の幅を測るので、形が替わらないフレームに layout のやり直しは無い。替わるフレームは、同じフレームの中で 1 回だけやり直す
    - 決定（[PR #1726 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1726#issuecomment-7989298024)）: 折り返した形では、本文をいつも題の下の行から始める。題の行に入る短い本文でも同じである。WinUI も、入らない時は題・本文・操作を縦に並べる（`3f2cbed9` の `InfoBarPanel.cpp` 69〜75・93〜110 行目）。Fluent v9 とはここだけが違う。Fluent v9 は題と本文を 1 つの文として続けて折り返す（`useMessageBarTitleStyles.styles.ts` 15〜20 行目）
  - 問い 10 で決定: 動きを減らす設定は、公開の `ProgressView.ReduceMotion` で見た目に渡す。Fluent の見た目は、その間 Fluent v9 の動きを減らした形を、止まった `Phase` で描く
  - 問い 11 で決定: InfoBadge は Fluent v9 の CounterBadge の値を写す。見た目だけで、役を持たない
  - 問い 12 で決定: `Fluent.Skeleton` は役 ProgressBar のまとまりで、不定として読まれる。`Fluent.SkeletonItem` は形・大きさ・動き・見た目を取る。まとまりの項目は 1 つの光の時計を分け合い、時計は動きを減らす設定の間は止まる
  - 実装: InfoBar の枠の幅は、テーマの Effect が毎回書く。レイアウトの値の setter は、同じ値なら何もせず、割り当てない（§2.13「スタイルのメソッドチェーン」、Issue #1559）。そのため明暗の切り替えでは、レイアウトの印も付かない。InfoBadge の余白と枠の幅は、部品が前に書いた値と比べ、変わった時だけ書く。InfoBadge はアプリが受け取る要素なので、アプリがチェーンした寸法を明暗の切り替えで消さないためである（§13.2「アプリが重ねた見た目」）
  - 確かめ方（`XylemUI.Theme.Fluent.Tests` の `FluentStatusTests`）: 棒・輪・計器の描く命令（形、色、幅、角、弧の角度、透明度の組）、幅の動き、一時停止と誤り、不定の滑り、動きを減らした形、高コントラストの色、InfoBar の重さごとの色と並び、通知の板と置き場所、TeachingTip の板、進み具合のダイアログの棒、InfoBadge の文字・大きさ・隠し方、Skeleton の役・大きさ・時計の分け合い・Pulse を確かめる。不定の棒・輪・Skeleton のフレームと、明暗のテーマの切り替えは割り当て 0。golden は `fluent-status-*`（明・暗・高コントラスト）、`fluent-teaching-tip-*` と `fluent-progress-dialog-*`（明・高コントラスト）。TeachingTip の三角は `FluentTeachingTipTailTests` で、4 つの辺の向き・位置・色・角・枠・切り抜き・影、板が対象から 8 離れること、辺の両端からの余白、反転した時に反対の辺から指すこと、辺が `None` の時に描かず遠ざけもしないこと、三角を押しても light dismiss で閉じず下のボタンに届かないこと、テーマを切り替えた後の色、描く時の割り当て 0 を確かめる。開いた TeachingTip のテーマの切り替えが割り当てないことは `FluentStatusTests.SteadyState_FramesAndThemeSwitch_AllocateNothing` で確かめる。golden は `fluent-teaching-tip-tail-*`（明。上・下・左・右と、対象の無い形）
  - 費用（`XylemUI.E2E fluent-status`、NativeAOT、`FluentStatusCost.cs`）: 1,000 ボタンの場面（`progress-ring` と同じ）に、不定の Fluent の輪、不定の Fluent の棒、2 つの項目の Skeleton のどれか 1 つを置いた定常のフレーム。`gate-exclusive.sh` の下で、順を替えて 3 回ずつ 6 回走らせた（13th Gen Intel Core i5-13400F）。フレームの中央値は、輪 202.9〜229.6 µs、棒 200.7〜233.1 µs、Skeleton 202.5〜234.2 µs（逆の順の 1 回目だけ 370.9 µs。プロセスの最初の場面で、走る前の負荷が 17% だった）。どれも割り当ては 1,000 フレームで 0 B、layout は 0〜0.1 µs、表示リストは毎フレーム 1 回作り直す。設計の前の計測（`docs/benchmarks/b6-ring.md`、弧 1 つで 203.2〜235.0 µs）と同じ幅に入る。時間の大半は、1,000 ボタンを含む窓の表示リストを記録し直す費用である（§5.0.1、行 R6）。何も置かない側は 0 µs のまま
- **テーマだけの部品:** InfoBadge、Skeleton、空の状態、結果の画面、数値の強調、時系列、キーと値の一覧は、Theme.Fluent に置き、Primitive を持たない。InfoBadge と Skeleton は実装の 6 つ目で入れ（上の「テーマ」）、残りの 5 つは設計の問いの巡の後の 7 つ目にする（実装の 6 つ目の問い 1）。Skeleton の上を流れる光（shimmer）の動きは、不定の進み具合と同じく、動きを減らす設定の間は止める。Fluent v9 も止める（`react-skeleton/library/src/components/SkeletonItem/useSkeletonItemStyles.styles.ts` 46 行目）
- **残りの 5 つのテーマだけの部品（実装の 7 つ目。設計の PR #1525 の問い 1〜19）:** 空の状態、結果の画面、数値の強調、時系列、キーと値の一覧の形である。問い 1〜19 は、2026-12-21 にオーナーがセッションですべて推奨のとおりに決めた（[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7909574367)）。下の項に「決定（問い N）」と書く。問いに無かった細部の確かめ方も、オーナーが提案のとおりに決めた（[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7913122721)）。5 つの名前は §13.1「出す部品の範囲」の一覧の元（Ant Design の Empty・Result・Statistic・Timeline・Descriptions、MUI の Timeline、shadcn/ui の Empty、libadwaita の `AdwStatusPage`）から来ている。入口の名前は決定（問い 4）である
  - 比べた版: 上の版に加えて、libadwaita 1.7.0（`.repos/libadwaita-1.7.0/src`）、Ant Design 6.7.4（`components/`、raw.githubusercontent.com から tag で取って読んだ）、MUI v9.6.0（`packages/mui-lab/src/`、同じ）、shadcn/ui のコミット `b37b8de86a`（`apps/v4/registry/new-york-v4/ui/empty.tsx`、同じ）。Fluent v9（`f9720c35` の `packages/react-components/` の package の一覧）、Avalonia 12.1.4（`src/Avalonia.Controls/`）、Flutter 3.47.8（`packages/flutter/lib/src/`）には、5 つのどれも無い。WinUI は、TableView の空の時に出す型紙 `EmptyTemplate`（`controls/dev/TableView/TableView.idl` 314 行目）と、その見本の空の状態（`Samples/TableViewSampleApp/Pages/EmptyStatePage.xaml` 15〜44 行目）だけを持つ。zed は、プロジェクトの無い時の `ProjectEmptyState`（`crates/ui/src/components/project_empty_state.rs` 47〜93 行目）と、一覧の空の文言（`list/list.rs` 7・31 行目、既定は「No items」）を持つ
  - 見た目の値の出典（決定（問い 1））: Fluent v9 の token（型の段、色、線の太さ、間）だけで組み、並びの形は一番近い上流から取る。空の状態と結果の画面は WinUI の見本、キーと値の一覧は libadwaita の property row、数値の強調と時系列は Ant Design である。どの値にも出典を書く。Ant Design の値をそのまま写す形は採らない（Fluent v9 の中に値があるのに Fluent の外から取った前の例は、`docs/design-decisions.md` の Popconfirm の間の項で退けた。ここでは Fluent v9 に元が無いので、退けた形とは違う）
  - 空の状態と結果の画面（決定（問い 2・5〜9））: 1 つの並び（図、題、説明、操作の列）を分け合い、入口を `Fluent.EmptyState(EmptyStateOptions, params ReadOnlySpan<Element> actions)` と `Fluent.Result(ResultOptions, params ReadOnlySpan<Element> actions)` の 2 つにする。libadwaita は 1 つの `AdwStatusPage` で両方を表し、Ant Design は `Empty` と `Result` の 2 つに分ける。並びは WinUI の見本の値を Fluent v9 の token に写す: 縦と横の中央に置き、幅は 320 まで、子の間は 12、図は 64 の円、題は `Subtitle1`（WinUI の `SubtitleTextBlockStyle` の 20 の太字と同じ。`TextBlock_themeresources.xaml` 6・36〜37 行目、Fluent v9 の `typographyStyles.ts` 62〜66 行目）、説明は `Body1` と `colorNeutralForeground2`（WinUI の `TextFillColorSecondaryBrush`）、題と説明は中央揃えで折り返す（libadwaita の `adw-status-page.ui` 39〜42・54〜57 行目）。大きさは 1 つである。図は `IconGlyph`（`colorNeutralForeground3` で描く）か、アプリが渡す `Func<Element>`（絵）にする。既定の文言は持たず、題は必須にする（行 LC4 の辞書に足さない）
  - 空の状態と結果の画面の a11y（決定（問い 5・6））: 根は役 Group で、題で名前を（labelled-by）、説明で説明を（described-by）付ける。図は読み上げの木の外に置く。libadwaita と同じ形である（`adw-status-page.ui` 5〜8・25 行目、`adw-status-page.c` 273 行目の `GTK_ACCESSIBLE_ROLE_GROUP`）。NVDA は、中の操作のボタンにフォーカスが入ると、まとまりの名前と説明を読んでからボタンを読む見込みで、実装の PR の NVDA のテスト（行 Q27 の形）で確かめる。出た時に読ませる口は持たない（WinUI の TableView も Ant Design も読ませない）。検索の結果が 0 件だったことなどを読ませたいアプリは、行 AX5 の命令で読ませる口を使う
  - 結果の画面の重さ（決定（問い 9））: `ResultOptions.Severity` は行 B6 の `InfoSeverity`（情報・成功・警告・誤り）で、Ant Design の `ResultStatusType` の 4 つ（`result/index.tsx` 19〜24 行目）と同じである。図は InfoBar と同じ Fluent v9 の図像（Info・CheckmarkCircle・Warning・DiamondDismiss）の 48 の Filled を、InfoBar の重さの色で描く。`Icon` か `Image` を渡すと、それに替わる。Ant Design の 403・404・500 の絵（同 26〜30 行目）は持たない。Fluent v9 に元の絵が無いからで、アプリは `Image` で渡す。重さは色と図の形で見せ、意味は題の文字で伝える（WCAG 2.2 の 1.4.1）。役は重さで変えない（InfoBar の Status・Alert とは違う。結果の画面は場所を取る画面で、出た時の読み上げは問い 6 と同じく行 AX5 の口に任せる）
  - 数値の強調（決定（問い 10〜13））: `Fluent.Statistic(string label, IReadOnlySignal<string> value, StatisticOptions? options = null)` と、数を `NumberFormatter`（§4.11 の CLDR の書式）で書く `Fluent.Statistic(string label, IReadOnlySignal<decimal> value, NumberFormatter format, StatisticOptions? options = null)` の 2 つにする。Ant Design は数と桁の区切り・小数の桁を受けて自分で書く（`statistic/Number.tsx` 52〜55 行目）。`StatisticOptions` は値の前と後の文字（`Prefix`・`Suffix`）を持つ。秒読み（Ant Design の `Statistic.Countdown`・`Timer`）と読み込み中の印（同じく `loading`、`Statistic.tsx` 192 行目）は持たない。アプリは値のシグナルを自分の時計で進め、読み込み中は `Fluent.SkeletonItem` を置く。並びは、ラベルの文字の葉の下に、前の文字・値・後の文字を 1 つの文字の葉の範囲（§4.8）として置く。役は足さず（Persona と同じ）、NVDA はラベルと値を 2 つの文字として読む。値は `Title3`（24 の太字。Ant Design の `fontSizeHeading3` の 24 と同じ、`statistic/style/index.ts` 73〜77 行目）と `colorNeutralForeground1`、ラベルは `Body1` と `colorNeutralForeground2`、値には桁の幅を揃える OpenType の機能 `tnum` を付ける（libadwaita の `.numeric`、`stylesheet/widgets/_labels.scss` 78〜80 行目）。増減の印（矢印と色）は持たない。Ant Design も見本で `prefix` の図像と `valueStyle` の色を組むだけである
  - 時系列（決定（問い 14〜16））: `Fluent.Timeline(params ReadOnlySpan<Element> items)` が入れ物で、項目は `Fluent.TimelineItem(TimelineItemOptions)` で作る。シグナルの一覧は Core の `For`（`ElementExtensions.For`）で入れ物に流す。仮想化はしない（Ant Design・MUI もしない）。役は、入れ物が List、項目が ListItem である（Ant Design は `ol` と `li`、`timeline/Timeline.tsx` 20〜23 行目。MUI は `ul` と `li`、`Timeline/Timeline.tsx` 25 行目と `TimelineItem/TimelineItem.tsx` 18 行目）。NVDA は一覧の数と、項目ごとに時刻・題・中身を続けて読む見込みである。`TimelineItemOptions` は、題（必須）、時刻の文字（`Time`、アプリが §4.11 の `DateFormatter` で書く）、中身（`Func<Element>?`）、印の図像（`IconGlyph?`）、印の重さ（`InfoSeverity?`。色だけで、意味は題の文字で伝える）を持つ。並べ方は縦だけで、時刻を題の上に置く形（既定）と、線の反対側に置く形（MUI の `TimelineOppositeContent`、Ant Design の `titleSpan`）の 2 つを持つ。左右に互い違いに置く形と横の形は持たない。線は `strokeWidthThick`（2。Ant Design の `tailWidth` も `lineWidthBold` の 2、`timeline/style/index.ts` 253 行目）の `colorNeutralStroke2`、既定の印は `colorBrandBackground` の円である
  - キーと値の一覧（決定（問い 3・17・18））: `Fluent.DescriptionList(DescriptionListOptions?, params ReadOnlySpan<Element> items)`（実装の 7 つ目は options を持たない `Fluent.DescriptionList(params ReadOnlySpan<Element> items)` だけを入れ、`DescriptionListOptions` は横の形の PR で足した。options を渡さない呼び方も残り、横の形になる。下の「DescriptionList の API」と「DescriptionList の横の形」、[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7910082941)）と `Fluent.DescriptionItem(string key, Element value)`（文字の値には `Fluent.DescriptionItem(string key, string value)`）にする。役は Core に足さず、今の役で、入れ物が List、項目が ListItem（中身のキーと値から名前を取る）にする（問い 3）。AccessKit は `DescriptionList`・`Term`・`Definition` の役を持つが（`accesskit/src/lib.rs` 137・138・197 行目）、Windows の adapter はそれぞれを UIA の List・ListItem・Group にする（`adapters/windows/src/node.rs` 128・129・201 行目）。今の役で作る木と UIA の制御の種類が同じで、違うのは LocalizedControlType の「term」「definition」だけである（同 291・375 行目）。§4.4.1「行の例外」の、今の木で正しく出せない時に限るという理由に当たらない。macOS と Linux では役が分かれる（`adapters/macos/src/node.rs` 109・110・168 行目、`adapters/atspi-common/src/node.rs` 123・124・259 行目）ので、行 P04 の時に読み直す。並べ方は、キーを縦の列に揃えて値を横に置く形（既定。Ant Design の `layout="horizontal"`）と、キーを値の上に置く形（libadwaita の property row。`stylesheet/widgets/_lists.scss` 161〜171 行目、`adw-action-row.c` 53〜55 行目）の 2 つで、1 行に 1 組を置く。Ant Design の 1 行に何組も置く `column` と枠の `bordered` は持たない。キーは `Body1` と `colorNeutralForeground2`（上に置く形では `Caption1`。libadwaita の小さく薄いキー）、値は `Body1` と `colorNeutralForeground1` である。値を写したいアプリは、一覧を §4.10 の `SelectionArea` で囲む（libadwaita の `subtitle-selectable` に当たる）
  - PR の分け方（決定（問い 19））: 問い 3 で Core に役を足さないと決めたので、5 つを 1 つの Theme.Fluent の PR（実装の 7 つ目）に入れる。Core の PR は要らない。ただし題と説明の中央揃え（問い 7）は、Core の文字の葉の行の揃え方（Start・Center・End、Issue #1527）で作るので、7 つ目はその Core の PR の上に積む（下の「実装で見つかった細部」の文字の揃え方）。DescriptionList の横に並べる形だけは、行 P02f2 の subgrid（Issue #1528）の後の PR に分け、7 つ目は空の状態、結果の画面、数値の強調、時系列、DescriptionList の上に置く形を入れる（問い 19 の「1 つの PR」は、この分だけ改めた。下の D7）。`DescriptionListOptions`（`Layout`）も横の形の PR で足し、7 つ目は options を持たない（[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7910082941)）
  - 実装で見つかった細部（D1〜D8 と文字の揃え方。2026-12-21 にオーナーがセッションですべて推奨のとおりに決めた、[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7909778387)）:
    - 文字の揃え方: 今の Core の文字の葉には行の揃え方が無く、問い 7 の「中央揃えで折り返す」を作れない。Core の文字の葉に行の揃え方（Start・Center・End）を足す（Issue #1527。Flutter の `TextAlign`、`engine/src/flutter/lib/ui/text.dart` 1299 行目。Avalonia 12.1.4 の `TextBlock.TextAlignmentProperty`、`src/Avalonia.Controls/TextBlock.cs` 122 行目）。文字の箱を中央に置くだけの形（折り返した 2 行目から左に寄る）と、問い 7 を始まり揃えに変える形は退けた
    - D1 空の状態の図: 64 の円の塗りは `colorSubtleBackgroundHover`、線は 1 の `colorNeutralStroke3`、図像は 32 で `colorNeutralForeground3`（WinUI の見本 `EmptyStatePage.xaml` 21〜37 行目の Ellipse は、Fill が SubtleFillColorSecondary、Stroke が CardStrokeColorDefault の 1、印が TextFillColorTertiary）
    - D2 結果の画面の図像: 円に入れず、48 の図像だけを置く（Ant Design 6.7.4 の `components/result/style/index.ts` 74〜79 行目）
    - D3 操作のボタンの間: `spacingHorizontalS`（8。Fluent v9 `f9720c35` の `react-dialog/library/src/contexts/constants.ts` 4 行目の `DIALOG_GAP`）
    - D4 Statistic のラベルと値の間: `spacingVerticalXS`（4。Ant Design の `components/statistic/style/index.ts` 37〜38 行目の header の `paddingBottom: marginXXS`）
    - D5 Timeline: 印は 10 の円（Ant Design の `components/timeline/style/index.ts` 264 行目の `itemHeadSize`）、項目の間は `spacingVerticalXL`（20。同 257 行目の `itemPaddingBottom` は padding × 1.25）、線と中身の間は `spacingHorizontalM`（12）。題は `Body1Strong`、時刻は `Caption1` と `colorNeutralForeground2`、中身は `Body1`。印の図像は 16 で、印の場所に置く
    - D6 DescriptionList の区切り: キーの後に「:」を付けず、間と色で見せる（libadwaita の property row も付けない）。組の間は `spacingVerticalL`（16。Ant Design の `components/descriptions/style/index.ts` 253 行目の `itemPaddingBottom`）、キーと値の間は、横の形で `spacingHorizontalS`（8。同 255 行目の `colonMarginRight`）、上に置く形で `spacingVerticalXXS`（2）
    - D7 横の形のキーの列の幅: 一番長いキーの幅に揃える（Ant Design の `<table>` の列と同じ）。問い 3 で 1 組を 1 つの ListItem の要素にしたので、キーと値は入れ物の Grid の直の子にならず、今の Core では組どうしで列を分け合えない。オーナーが作り方を決め直し、行 P02f2（subgrid、Issue #1528）を今始め、横の形は各組を親のトラックを使う subgrid にする（[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7909811619)）。§3.3「subgrid」は、兄弟のグリッドの列をそろえる用途（設定のフォーム、一覧の行）に subgrid を採ると決めていて、Avalonia の `SharedSizeGroup`（`src/Avalonia.Controls/DefinitionBase.cs` 24 行目）の用途もそこに含めている。退けた案: 部品の中でキーの幅を測り、各キーの最小の幅に書いて同じフレームで layout をやり直す形（subgrid と二重の仕組みになり、組の数やキーが変わるたびに layout が 2 回走る）、固定の幅（どの上流にも既定の値が無い）
    - D8 Timeline の時刻の置き方: `TimelineItemOptions.TimePosition`（`Above`・`Opposite`、既定は `Above`）で項目ごとに持つ。項目は入れ物より先に作られ、`For` で後から流されるので、入れ物の設定を項目に渡せない。反対側の形は、時刻の列と中身の列を同じ幅で伸ばし、線をその間に置く（MUI v9.6.0 の `packages/mui-lab/src/TimelineItem/TimelineItem.tsx` 22 行目の `position` も項目ごと）
    - 実装の PR #1539 で作者が選び、オーナーが提案のとおりに決めた細部（[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1539#issuecomment-7911829417)）: EmptyState と Result は図を `Icon`（`IconGlyph?`）か `Image`（`Func<Element>?`）で受け、TimelineItem は中身を `Func<Element>? Content` で受ける。高コントラストでは、強制色が塗りを Canvas にするので、空の状態の円の塗りを `colorNeutralBackground1`（線と図像はそのまま）、時系列の印を重さによらず `colorNeutralForeground1`（CanvasText）にする。InfoBadge の高コントラストの色と同じ扱いである（`Fluent.InfoBadge.cs`）。時系列の印は 1 行目（時刻が上にあれば時刻の行、無ければ題の行）の縦の中央に置き、印と線の溝の幅は 16（図像の印の大きさ）にする。`Opposite` の時刻の列は、題の行の縦の中央に揃える
    - DescriptionList の API（7 つ目の分）: 7 つ目は上に置く形だけを入れるので、`Fluent.DescriptionList(params ReadOnlySpan<Element> items)` とし、`DescriptionListOptions` を持たない。横の形の PR（Issue #1528 の後）が `DescriptionListOptions { Layout }` を足し、既定を横の形にする（問い 17）。その時、上に置く形を使う側は `Layout` に上に置く形を書く。まだ作れない横の形の値を先に出さないためである（2026-12-21 にオーナーが推奨のとおりに決めた、[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7910082941)）。退けた案: 今 `Layout` を足し、値を上に置く形だけにして既定もそれにする形（後の PR で既定が変わり、値の 1 つしか無い enum を出す）
    - DescriptionList の横の形（Issue #1528 の後の PR。[2026-12-23 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7976285435)）:
      - 名前の列の幅: 一番長い名前に合わせる（D7）。`DescriptionListOptions.MaxKeyWidth`（論理ピクセル、既定は null で上限なし）を渡すと、それより長い名前は折り返す。上に置く形は、この値を読まない
      - 狭い幅: 上に置く形へ自動では替えない。値は自分の列の中で折り返す。替えたいアプリは `Layout` を書き分ける。Ant Design 5.29.3 が幅で変えるのは 1 行の組の数だけで（`components/descriptions/constant.ts` 3〜10 行目、`index.tsx` 103〜114 行目）、Fluent v9 の Field の横の形も幅によらず `33% 1fr` である（`useFieldStyles.styles.ts` 29〜32 行目）
      - 縦の位置: 名前と値の 1 行目の文字の下端（baseline）をそろえる。値がボタンの時は、名前がボタンの文字と同じ高さになる。Fluent v9 の Field も、ラベルを入力欄の文字の高さに合わせる（同 73〜78 行目）。文字の無い値（絵など）の baseline は下端なので、名前は絵の下端に来る
      - 作り方: 項目は一覧より先に作られ、`For` で後からも来るので、項目は自分がどちらの形に入るかを知らない。そこで、項目が親から形を受け取るようにした。項目の列は `Track.Subgrid()` で、横の形（Grid の `auto 1fr`）では親の 2 列になる。上に置く形（縦の Flex）では親が Grid でないので、subgrid は auto の 1 列になり（§3.3「subgrid にならない時」）、値が名前の下に来る。名前の文字の大きさは一覧に書き、名前がそれを継ぐ（横の形は `Body1`、上に置く形は `Caption1`）。値の `Body1` の置き場は、次の項の 2 つ目にある
      - 残りの 2 つ（[2026-12-23 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7985301849)）:
        - 上限より長い 1 語は切らず、列がその語の幅まで広がる（CSS の `fit-content()` と同じ。`Track.FitContent`）
        - アプリが項目に書いた `FontSize` は名前だけに効き、値には効かない。中の作り: 値を 1 つの箱で包み、値の `Body1` をその箱に書く
  - 確かめ方（決定（[2026-12-21 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7913122721)））: `XylemUI.Theme.Fluent.Tests` で、5 つの並び・色・型の段・`tnum`、役と名前と説明（空の状態と結果の画面の Group、時系列とキーと値の一覧の List と ListItem）、明暗と高コントラストの色、テーマの切り替えの割り当て 0 を確かめる。golden は 5 つを明・暗・高コントラストで撮る。NVDA の読み上げは、空の状態の中のボタンにフォーカスが入った時に名前と説明が読まれることを NVDA のテストで確かめる
- **文言（行 LC4 に足す）:** 閉じる（InfoBar・通知・TeachingTip の閉じるボタン）、キャンセル（進み具合のダイアログ）、不定・一時停止・エラー（進み具合の名前の前、問い 11・12）。Flutter の訳がある鍵は、行 LC4 の取り込みの道具で Flutter の訳を使う
- **確かめ方:** 第 1 層（`XylemUI.Primitives.Tests`）で、進み具合の値の丸めと NaN、不定の時の `Range` の無いこと、動きを減らす設定で `Phase` が止まりフレームを予約しないこと、Meter の区分、InfoBar の重さごとの役とライブの値、通知の待ち行列・時間・ホバーとフォーカスで止めること・`Key`・閉じ方、TeachingTip の種類 1 の閉じ方とフォーカス、進み具合のダイアログの取り消しと閉じ方。時間は `TestTime` で進める（§12）。InfoBar と通知は題が文字の葉で、文字の葉は HarfBuzz を要る（行 P04・P06 までは Windows だけ）ので、そのテストは CI が Linux と macOS でも走らせる `XylemUI.Primitives.Tests` でなく、`XylemUI.Desktop.Tests` の headless の窓に置く（行 B9 の `FieldTests` と同じ）。費用（`XylemUI.E2E`）は、不定の輪を 1 つ置いた定常のフレームの時間と割り当て 0、通知を開くフレームと閉じるフレームの段ごとの時間と割り当てである
- **実装の PR の分け方（決定（[問い 18](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)））:** どの PR も、入れる部品のキーと a11y を同じ PR に持ち、半分だけの機能を出さない（`scope` の規則）
  1. Core と Primitives: `Progress`（値、不定の動き、動きを減らす設定、a11y、`ProgressState`）と `Meter`
  2. Primitives: `InfoBar`
  3. Core・Platform・Primitives: 通知（`Toasts`・`ToastHost`、待ち行列、時間、`IPlatformSettings.MessageDuration`）
  4. Primitives: `TeachingTip`（行 B7 の実装の 4 つ目の後）
  5. Primitives: 進み具合のダイアログ（行 B7 の実装の 1 つ目の後）
  6. Theme.Fluent: 全部の部品の見た目、テーマだけの部品のうち InfoBadge と Skeleton、golden（行 B1 の実装の 5 つ目の後）。Fluent の presenter が進み具合のダイアログの棒を返すことを含む
  7. Theme.Fluent: 残りのテーマだけの部品（空の状態、結果の画面、数値の強調、時系列、キーと値の一覧）。先に設計の問いの巡を持つ（実装の 6 つ目の問い 1）
  - TeachingTip の指す三角（tail）は、Core にポップアップが置かれた辺を読む口を足す PR と、三角を描く PR で入れる（実装の 6 つ目の問い 3）。口は `PopupPlacedSide`（§7.3「置き場所」の「置かれた辺」）で、形は [Issue #1522](https://github.com/YUKIKEDA/XylemUI/issues/1522) でオーナーが決めた（描く時に読む値、辺とアンカーの位置、辺の決まらない時は辺なし、Core の Popups の隣）。三角を描く PR では、Fluent の TeachingTip の `Panel` が中身を作る時に `PopupPlacedSide.Read()` を取り、板の `Draw` で `Side` が `None` でない時だけ三角を描く
  - Fluent のツールチップの板とポップアップの文字の色（上の「Fluent のツールチップ」）は、6 つ目を待たずに別の PR で先に入れる（[問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7862706560)）
- **名前のある行が決めること:** 命令でその場に読ませる口は行 AX5、右から左の時の置き場所の入れ替えは行 P03b、NVDA での読み上げは行 Q27 である

**ダイアログとフライアウトの組（行 B7。Grill は 3・6・7・11・13 巡目（Issue #863・#910・#912・#918・#931）と、行 B7 の Grill の 1 巡目（Issue #1065））:** §13.1「出す部品の範囲」の組 B7 の部品である。行 B7 の Grill の 1 巡目の 20 の問いは、2026-12-05 にオーナーがすべて推奨のとおりに決めた（Issue #1065 の本文）。下では、その項に「1 巡目の N で決定」と書く。設計を書く時に見つかった 2 つの問い（A1・A2）と、スパイクの後の 2 つの問い（Drawer の辺、重ねた時の背景）も、同じ日にオーナーが推奨のとおりに決めた。問い、選択肢、推奨、オーナーの答えは [Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290) にある。20 の問いにも 4 つの問いにも無かった細部は、設計の PR #1067 の問い 1〜11 として、同じ日にオーナーがすべて推奨のとおりに決めた（[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)）。その項に「決定（PR #1067 の問い N）」と書く。進み具合のダイアログは、1 巡目の 16 で行 B6 へ移した。

比べた版と読み方は次のとおりである。Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3 は手元の `.repos/` の tag で（Avalonia は `git show 12.1.4:` で）、Fluent v9 は `.repos/fluentui` のコミット `1f59fc2` で読んだ。WinUI は microsoft-ui-xaml のコミット `63a885f3d6`、Qt は qtbase v6.12.1 を、raw.githubusercontent.com から固定した版で取って読んだ。Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/Avalonia.Controls/` から、Fluent v9 は `packages/react-components/` から書く。

- **部品:** Dialog、メッセージと確認のダイアログ、値を 1 つ聞くダイアログ、近くに出る小さな確認（Popconfirm）、ダイアログのボタンの並び、About のダイアログ、Flyout（Popover）、端から出るパネル（Drawer）、ホバーで出るカード。どれも振る舞いを持つので、Primitives とテーマの両方に置く。進み具合のダイアログは行 B6 の部品である（1 巡目の 16 で決定。進み具合のダイアログの振る舞い（値と不定、動きを減らす時の決まり、役 ProgressBar）は行 B6 の ProgressBar のもので、行 B7 の Dialog に足す振る舞いが無いため）
- **前に要る行:** ポップアップ（行 P02d〜P02d4）、a11y の役と状態（行 AX1）、キーマップ（行 KM1a・KM1b・KM2a・KM2b・KM2c・KM3）、`ShowMotion`（行 AN1）、Reactive Context（行 RC1）、テーマの土台（行 TH1〜TH3）、行 B1 のボタン（Theme.Fluent の見た目は PR #1072）は済んでいる。行 LC4 の部品の文言（実装の 2 つ目の翻訳のパッケージ）、行 PP1 のフォーカスを取らないポップアップ、行 B9 のフォームの枠（行 B9 の実装の 1 つ目）は、下の「実装の PR の分け方」のとおり、それぞれを使う PR の前に入る

```csharp
// XylemUI.Primitives の Primitive に足す。Dialog は今の形のまま、DialogOptions に欄を足す
public static Element DialogTitle(Element content);         // 決定（A2、Issue #1065 のコメント）
public static Element DialogDescription(Element content);   // 決定（A2、Issue #1065 のコメント）
public static Element DialogButtons<T>(IReadOnlyList<DialogButton<T>> buttons, Action<T> onChoose, DialogButtonsOptions? options = null);
public static Element Flyout(this Element anchor, Signal<bool> isOpen, Func<Element> content, FlyoutOptions? options = null);
// 下の 4 つの API の形（引数の並びと options の record）は、決定（PR #1067 の問い 9）
public static Element Popconfirm(this Element anchor, Signal<bool> isOpen, Func<Element> content,
    IReadOnlyList<DialogButton<bool>> buttons, Action<bool> onChoose, PopconfirmOptions? options = null);
public static Element Drawer(Signal<bool> isOpen, Func<Element> content, DrawerOptions? options = null);
public static Element HoverCard(this Element anchor, Func<Element> content, HoverCardOptions? options = null);
public static Element AboutDialog(Signal<bool> isOpen, AboutInfo info, DialogOptions? options = null);

public sealed record DialogOptions
{
    public bool DismissOnBackdropPress { get; init; }   // 今のまま。既定は閉じない（§7.3「閉じ方」）
    public Paint? Backdrop { get; init; }               // 今のまま
    public ShowMotion? Motion { get; init; }            // 面（内容の箱）の動き。1 巡目の 12 で意味を改めた
    public ShowMotion? BackdropMotion { get; init; }    // 背景の動き。1 巡目の 12 で決定
    public DialogKind Kind { get; init; }               // 既定は Dialog。Alert は役 AlertDialog
    public float? Margin { get; init; }                 // 窓の端との余白（論理画素、4 辺に同じ）。null はテーマの値（下の「大きさ」）。決定（PR #1067 の問い 4・9）
}

public enum DialogKind : byte { Dialog, Alert }
public enum DialogButtonKind : byte { Affirmative, Negative, Cancel }               // 1 巡目の 8 で決定
public enum DialogButtonOrder : byte { Platform, Windows, MacOS, Gnome, Kde }      // Platform は実行している OS の順

public readonly record struct DialogButton<T>(string Label, T Value, DialogButtonKind Kind = DialogButtonKind.Affirmative)
{
    public bool IsDefault { get; init; }                  // Enter で働く（下の「キー」）
    public bool IsDestructive { get; init; }              // 壊す操作。最初のフォーカスを避ける（Fluent のテーマは色を変えない。PR #1396 の問い 1）
    public IReadOnlySignal<bool>? Enabled { get; init; }  // null はいつも使える
}

public readonly record struct DialogButtonLook(string Label, DialogButtonKind Kind, bool IsDefault, bool IsDestructive, IReadOnlySignal<bool>? Enabled);

public sealed record DialogButtonsOptions
{
    public DialogButtonOrder Order { get; init; } = DialogButtonOrder.Platform;
    public Func<DialogButtonLook, Action, Element>? Button { get; init; }   // ボタンの見た目の口。null は Primitive.Button(Label, onClick)
}

public enum FlyoutShowMode : byte { Standard, Transient }   // Transient は行 PP1 の種類 1（1 巡目の 15 で決定）

public sealed record FlyoutOptions
{
    public FlyoutShowMode ShowMode { get; init; }   // 実装の 4 つ目（PR #1148）で Transient と一緒に足した。決定（PR #1137 の問い 3）
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public ShowMotion? Motion { get; init; }
}

public sealed record PopconfirmOptions   // 決定（PR #1067 の問い 9）。ShowMode を持たない（下の「Popconfirm」）
{
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public ShowMotion? Motion { get; init; }
}

public enum DrawerSide : byte { Start, End, Bottom }   // Start・End は行 P03b で右から左の時に入れ替える。上の辺は持たない（下の「Drawer」）

public sealed record DrawerOptions
{
    public DrawerSide Side { get; init; } = DrawerSide.Start;
    public bool DismissOnBackdropPress { get; init; } = true;   // 1 巡目の 11 で決定
    public Paint? Backdrop { get; init; }
    public ShowMotion? Motion { get; init; }
    public ShowMotion? BackdropMotion { get; init; }
}

public sealed record HoverCardOptions
{
    public TimeSpan OpenDelay { get; init; } = TimeSpan.FromMilliseconds(400);    // 1 巡目の 13 で決定
    public TimeSpan CloseDelay { get; init; } = TimeSpan.FromMilliseconds(500);   // 1 巡目の 13 で決定
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public ShowMotion? Motion { get; init; }
}

public sealed record AboutInfo(string ApplicationName)
{
    public string? Version { get; init; }
    public Func<Element>? Icon { get; init; }
    public string? Legalese { get; init; }
    public Uri? Website { get; init; }
    public IReadOnlyList<LicenseEntry>? Licenses { get; init; }   // null か空なら「ライセンスを見る」を出さない
}

public sealed record LicenseEntry(string Package, string Text);

// await の API（1 巡目の 1・2・3 で決定）
public static class Dialogs
{
    public static DialogHost Use();   // 組み立てる時に呼ぶ。今の Scope と窓に結び付く
}

public sealed class DialogHost
{
    public Task<T> ShowAsync<T>(DialogRequest<T> request, CancellationToken cancellationToken = default);
    public Task MessageAsync(string title, string message, MessageOptions? options = null, CancellationToken cancellationToken = default);
    public Task<bool> ConfirmAsync(string title, string message, ConfirmOptions? options = null, CancellationToken cancellationToken = default);
    public Task<string?> PromptAsync(string title, string message, PromptOptions? options = null, CancellationToken cancellationToken = default);
}

public sealed record DialogRequest<T>(string Title, IReadOnlyList<DialogButton<T>> Buttons)
{
    public string? Message { get; init; }
    public Func<Element>? Content { get; init; }
    public DialogKind Kind { get; init; } = DialogKind.Dialog;   // 1 巡目の 10。メッセージと確認だけが Alert
    public T DismissValue { get; init; } = default!;   // 取り消しのボタンが無い時に、閉じられた時の値。決定（PR #1067 の問い 1）
    public DialogOptions? Dialog { get; init; }        // 背景・動き・余白・背景の押下。null は DialogPresenter.Dialog。Kind は読まない。決定（PR #1107 の問い 8）
}

public sealed record MessageOptions
{
    public string? CloseLabel { get; init; }      // null は「OK」
    public DialogOptions? Dialog { get; init; }   // DialogRequest.Dialog と同じ（PR #1107 の問い 8）
}
public sealed record ConfirmOptions
{
    public string? ConfirmLabel { get; init; }    // null は「OK」
    public string? CancelLabel { get; init; }     // null は「キャンセル」
    public bool IsDestructive { get; init; }
    public DialogOptions? Dialog { get; init; }   // DialogRequest.Dialog と同じ（PR #1107 の問い 8）
}
public sealed record PromptOptions
{
    public string InitialText { get; init; } = "";
    public Func<string, string?>? Validate { get; init; }   // null を返せば受ける。文字を返せば誤りの文（行 B9 の FieldValidation<string> の規則）
    public string? ConfirmLabel { get; init; }
    public string? CancelLabel { get; init; }
    public DialogOptions? Dialog { get; init; }   // DialogRequest.Dialog と同じ（PR #1107 の問い 8）
}

// テーマが見た目を渡す口（1 巡目の 18 で決定）
public abstract class DialogPresenter
{
    public static Context<DialogPresenter> Current { get; }   // 既定値は見た目の無い presenter
    public abstract Element Surface(DialogSurface surface);
    public abstract Element Button(DialogButtonLook button, Action onClick);
    public virtual DialogOptions? Dialog => null;   // 呼ぶ所が渡さない時の背景・動き・余白。null は無し。決定（PR #1107 の問い 8）
    public virtual Func<ProgressView, Element>? Progress => null;   // 行 B6 の進み具合のダイアログの棒の見た目。null は見た目なし。決定（PR #1492 の問い 1）
}

public readonly record struct DialogSurface(Element? Title, Element? Message, Element? Content, Element Buttons, DialogKind Kind);
```

- **API の形（1 巡目の 1 で決定）:** 宣言の `Dialog(isOpen, content)` は今のまま残し、`await` の API はその上に作る。`ShowAsync<T>` は、`DialogButton<T>` を並べたダイアログを開き、押されたボタンの値で終わる。`MessageAsync` はボタン 1 つ、`ConfirmAsync` は肯定と取り消しの 2 つ（`true`・`false`）、`PromptAsync` は 1 行の欄と肯定と取り消し（欄の文字・`null`）である。Avalonia の `ShowDialog<TResult>(Window owner)` も `Task<TResult>` を返し（`Window.cs` 1168 行目）、`Close(object? dialogResult)` の値で終わる（585・1111 行目）。Flutter の `showDialog<T>` は `Future<T?>` を返す（`material/dialog.dart` 1622 行目）。
  - 閉じられた時（Esc、持ち主が消えた時、`CancellationToken` での取り消し）の値は、種類が `Cancel` のボタンの値である。GPUI の `PromptButton::Cancel`（zed v1.25.3 の `crates/gpui/src/platform.rs` 2828 行目）、Qt の `RejectRole` と同じ考えである。`Cancel` のボタンが無い時は `DialogRequest<T>.DismissValue` である（決定（[PR #1067 の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)））。`await` の API のダイアログは、背景の押下では閉じない（下の「閉じ方」の表）
  - **決定（[PR #1067 の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)）:** `Cancel` のボタンは 1 つまでで、2 つあれば `ArgumentException`。`IsDefault` のボタンも 1 つまでで、2 つあれば同じ例外である。ボタンが 0 個なら `ArgumentException`
  - 採らない案は `docs/design-decisions.md`「ダイアログとフライアウト（行 B7）」にある（WinUI の 3 つに固定したボタンと、GPUI のボタンの番号）
- **開く場所（1 巡目の 2 で決定）:** `await` の続きは Scope の外で動く（§2「`await` の後」）ので、開く場所は組み立てる時に取る。`Dialogs.Use()` は、今の Scope とその窓に結び付いた `DialogHost` を返す。ハンドラの中で `host.ConfirmAsync(...)` を呼ぶと、ダイアログは `Use()` を呼んだ場所の Scope の子の Scope で作られ、その場所の Context の値（ロケール、テーマ、`Provide`）を引く（§2.13「ポップアップの中身は、宣言した場所の値を引く」と同じ）。Flutter の `showDialog` も、呼んだ `BuildContext` からテーマを写す（`dialog.dart` 1640〜1643 行目の `InheritedTheme.capture`）。Avalonia は持ち主の窓を、WinUI は `XamlRoot` を、GPUI は `Window` を取る（`crates/gpui/src/window.rs` 6667 行目の `prompt`）
  - `DialogHost` のメソッドは UI スレッドだけから呼べる（§2.12）。ほかのスレッドから呼ぶと `InvalidOperationException` を投げる
  - `Use()` は組み立てる関数の中だけで呼べる。今の Scope が無ければ `InvalidOperationException` を投げる
- **持ち主が消えた時と、コードから閉じる時（1 巡目の 3 で決定）:** `Use()` を呼んだ Scope が破棄されたら、開いているダイアログを閉じ、`Task` を閉じられた時の値で終える。`CancellationToken` が取り消されても、同じ値で閉じる。`TaskCanceledException` にはしない。Avalonia も、閉じた時に `SetResult(_dialogResult ?? default)` で終える（`Window.cs` 1111 行目）
- **費用:** `ShowAsync` は 1 回ごとに `Task` と待ち合わせの物を割り当てる。開く操作はフレームの経路ではないが、割り当ての数を「測ること」の 5 で書く
- **重ねる（1 巡目の 6 で決定）:** ダイアログは重ねて開ける。下のダイアログの `await` は待ち続け、Esc は一番上のダイアログだけに働く（§7.3「入れ子」と、§7.2 のスコープの積み重ね）。WinUI は同時に 1 つしか開けず、2 つ目で例外を投げる（`ContentDialog_Partial.cpp` 650〜652・738〜740 行目）。zed の `ModalLayer` は 1 つだけを持ち、新しいものが前のものを置き換える（`crates/workspace/src/modal_layer.rs` 146・152 行目）。Flutter のダイアログは Navigator のルートとして重なる
  - **重ねた時の背景（2026-12-05、スパイクの後の問い 2 でオーナーが推奨のとおりに決定、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290)）:** 背景を塗るのは、一番下のモーダルのダイアログ（Drawer を含む）だけである。その上に重ねたダイアログの背景は透明にし、重ねても 2 重に暗くならない。透明でも、根が窓全体のヒット領域を書くので、後ろへの押下は遮る（§7.3「閉じ方」）。Primitives の `Dialog` が、同じ `UiTree` に開いているモーダルのダイアログがあるかを見て、`DialogOptions.Backdrop` を塗るかを決めるので、テーマに依らない。「一番下」は、今開いているダイアログを開いた順に並べた中の一番下である。閉じ始めたダイアログは、閉じる動きの間もその並びから外れるので、一番下のダイアログが先に閉じ始めた時や持ち主の Scope と一緒に消えた時は、その上のダイアログがすぐに塗る。ここまでは [PR #1107 のレビューの R2](https://github.com/YUKIKEDA/XylemUI/pull/1107#issuecomment-7457147519) の指示である（内容を作った時に数で決めると、閉じる順と、閉じる動きの間に開いたダイアログで誤った）。決定（PR #1107 の問い 9、[PR #1107 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1107#issuecomment-7459069406)）: 閉じ始めた一番下のダイアログは、上に残るダイアログが塗りを引き継ぐ時は自分の塗りをすぐ外し（窓が 2 重に暗くならない）、残るダイアログが無い時は塗りを持ったまま背景の動きで消えるFluent v9 も、入れ子のダイアログの背景を透明にする（`react-dialog/library/src/components/DialogSurface/useDialogSurfaceStyles.styles.ts` 71・88 行目）。Flutter は重ねるたびに背景の色を重ねて塗る形で、採らない（`docs/design-decisions.md`）
- **窓の中のモーダル（1 巡目の 5 で決定）:** ダイアログ、Drawer、`await` の API のダイアログは、どれも窓の中のモーダル（§7.3 の `IsModal`、`PopupPlacement.Fill`）である。行 P10 で別ウィンドウのポップアップを既定にしても、この組のモーダルはその既定に含めない（§7.3「別ウィンドウは P10」）。持ち主を使えなくする持ち主のある窓は、行 MW1 の実装の 3 つ目が `OwnedWindowOptions.IsModal` として足す（§6.0.1「モーダルの持ち主のある窓」）。Flyout とホバーカードは、ほかのポップアップと同じく行 P10 で別ウィンドウに出せる
- **題と本文（決定（A2、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290)））:** `DialogTitle(content)` と `DialogDescription(content)` は、中身をそのまま返し、近いダイアログの根（Dialog・Flyout・Drawer・Popconfirm の内容の箱）に、中身を labelled-by・described-by の相手として付ける（§4.4.1「関係」の `LabelledBy`・`DescribedBy`）。ダイアログの根は自分のノードを Context で渡し、2 つはそれを引く。Radix の `Dialog.Title`・`Dialog.Description`、WinUI の `ContentDialog.Title`、Flutter の `AlertDialog` の `title`・`content` に当たる
  - 題が無いダイアログの名前は、行 LC4 の「Dialog」（`dialogLabel`）か「Alert」（`alertDialogLabel`）である。Flutter も Windows で題の無い時にこの 2 つを名前にする（`dialog.dart` 779・1294 行目）
  - 題が無い Flyout と Popconfirm は、開いたアンカーから labelled-by で名前を取る。Dialogs の見本の Flyout は「Flyout ダイアログ Saved to the cloud.」、Popconfirm は「Remove ダイアログ Remove the item?」と読まれる。アンカーの言葉と言語で読まれ、アンカーの名前が変われば Flyout の名前も変わる。アンカーに名前が無ければ、行 LC4 の「Dialog」を名前にする。NavigationView の帯で子を出す Flyout は、アンカーにする役の無い箱でなく、その中の項目から名前を取る。この Flyout のアンカーの箱は役も名前も持たないため、そのままでは「Dialog」に戻る。押したのはその項目なので、開いたボタンの名前で呼ぶ決定の趣旨どおりである（決定（[PR #1443 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1443#issuecomment-7868348011)、2026-12-19、オーナーが推奨のとおりに決定））。内容の中の `DialogTitle` は、面より先に作られても後から作られても、アンカーに代わって名前になり、2 つを並べて読みはしない。題がすべて消えれば（`Show` が題を外した時など）、アンカーの名前に戻る。前は題が無ければいつも「Dialog」で、NVDA は役と同じ言葉を 2 回読んだ（「ダイアログ ダイアログ Saved to the cloud.」）。決定（[PR #1443 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1443#issuecomment-7866329251)、2026-12-19、オーナーが推奨のとおりに決定）。Fluent v9 の popover の面は役だけを付け、名前を付けない（microsoft/fluentui `1f59fc2` の `react-popover/library/src/components/PopoverSurface/usePopoverSurface.ts` 57〜58 行目）。退けた案は `docs/design-decisions.md`「ダイアログとフライアウト（行 B7）」にある
  - 近いダイアログの根が無い所で呼ぶと、中身をそのまま返すだけで、関係を付けない
- **ボタンの並び（Grill の 11 巡目、Issue #918。種類と順は 1 巡目の 8 で決定）:** `DialogButtons` は、ボタンの種類で OS ごとの順に並べ、`IsDefault` のボタンを Enter で、`Cancel` のボタンを Esc で働かせる（下の「キー」）。並びのノードは部品の文脈 `DialogButtons` を名乗る。押されたら `onChoose(value)` を呼ぶ。閉じるのはアプリ（宣言の形）か `DialogHost`（`await` の形）である
  - 見た目は `DialogButtonsOptions.Button` で受ける。関数は、ボタンの見え方と押した時の動作を受けて、ボタンの要素を返す（テーマは `Fluent.Button` を返す）。部品は、返った要素の中で最初にフォーカスできるノードを、そのボタンのノードとして覚える（最初のフォーカスと、下の A1 の表に使う）。A1 の表はボタンごとに 1 つのノードを要るので、 `Button` の関数は、ボタンのノードが最初にフォーカスできるノードになる要素（`Primitive.Button` か、それを包むだけの要素）を返す。ボタンの前に別のフォーカスできるノードを置くと、最初のフォーカスと A1 の表がそのノードを指す
  - 順は、Qt の表（qtbase v6.12.1 の `src/gui/kernel/qplatformdialoghelper.cpp` 54〜85 行目の横の並び）の 3 つの種類の部分を写す。肯定・否定・取り消しは、Qt の `YesRole`・`NoRole`・`RejectRole` に当てる。肯定を `AcceptRole` に当てると、3 つの種類の並びが表と合わない。Windows は肯定、否定、取り消しの順に左から並べ、まとめて右に寄せる（`WinLayout`）。KDE も 3 つの種類では同じ並びである（`KdeLayout`、67〜70 行目の `Yes`、`No`、…、`Reject`）。macOS と GNOME は取り消し、否定、肯定の順に並べ、肯定を右端に置く（`MacLayout` 58〜65 行目、`GnomeLayout` 72〜77 行目の …`Reject`、`Accept`、`No`、`Yes`）。Qt の `Reverse` は、1 つの役の中のボタンの順を逆にするだけで（`src/widgets/widgets/qdialogbuttonbox.cpp` 194〜206・247〜248 行目）、役の並びは表が決める。壊す印は順を変えない
  - `Platform` は実行している OS の順である。Windows と macOS は `OperatingSystem.IsMacOS()` で選ぶ。Linux は、デスクトップが GNOME の系統なら GNOME、ほかは KDE の順（3 つの種類では Windows と同じ）にする。Qt の `QDialogButtonBox` は、スタイルの `SH_DialogButtonLayout`（`qdialogbuttonbox.cpp` 162 行目）からテーマの値を読む（`src/widgets/styles/qcommonstyle.cpp` 5243〜5247 行目）。`src/gui/platform/unix/qgenericunixtheme.cpp` の `themeNames`（149〜184 行目）は、GNOME・X-CINNAMON・PANTHEON・UNITY・MATE・XFCE・LXDE の 7 つで gtk3 か gnome のテーマを選び、その順は `GnomeLayout` である（`qgnometheme.cpp` 108〜109 行目、`qgtk3theme.cpp` 154〜155 行目）。KDE は `KdeLayout`（`qkdetheme.cpp` 614〜615 行目）、ほかは `WinLayout`（`src/gui/kernel/qplatformtheme.cpp` 633〜634 行目）である（どれも qtbase v6.12.1）。行 P04 は、`XDG_CURRENT_DESKTOP` を `:` で分け、この 7 つのどれかがあれば GNOME の系統とする。それまで Linux は KDE の順である。Apple・GNOME・KDE・Windows の指針の順は、スパイク S2 で読んで確かめた（下の「残っていること」の S2）
  - ボタンの数は種類によらず受けるが、同じ種類のボタンが 2 つ以上あれば、渡した順のまま隣に並べる（決定（[PR #1067 の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)））
  - 右から左に書く向きでの左右の入れ替えは、行 P03b で決める
- **キー（決定。置き場所は KM2 の規則。Enter の譲り方は A1 で決定、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290)）:** 一点のキーは、キーマップの行と動作にする。

  | キー | 文脈 | 動作 | 働き |
  | --- | --- | --- | --- |
  | `enter` | `DialogButtons` を持つダイアログの内容の箱（文脈 `Dialog`） | `dialog::Confirm` | `IsDefault` のボタンが使える時に、その `onClick` を呼ぶ。使えない時は受けない |
  | `escape` | 同じ | `dialog::Cancel` | `Cancel` のボタンがあれば、その `onClick` を呼ぶ。無ければ、ボタンが 1 つだけならそのボタンを呼び、2 つ以上なら何もせずに受ける（1 巡目の 4 で決定）。Flyout と Popconfirm の中では受けない（次の行） |
  | `escape` | Popconfirm の内容の箱 | `popup::Dismiss`（Core の文脈 `Window` の行のまま） | `dialog::Cancel` が受けないので Core の行に進み、ポップアップを閉じて `isOpen` に `false` を書く。Popconfirm は、ボタンで選ばれずに閉じた時に `onChoose(false)` を呼ぶ（1 巡目の 11 の「Esc は取り消し」） |

  - 内容の箱は、`DialogButtons` が中にある時だけ文脈 `Dialog` を名乗る。`DialogButtons` を持たない `Dialog` は今のとおり、Core の `escape → popup::Dismiss`（文脈 `Window`）で閉じる（§7.3「閉じ方」）
  - **フォーカスしたノードが先（決定（A1、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290)））:** §7「ショートカットと動作」の「順」では、キーマップがキーのハンドラより先に試される。行 B1 のボタンは Enter と Space を部品のハンドラで受ける（押して離すキーのため）ので、文脈 `Dialog` の `enter` の行がそのままでは、フォーカスしたボタンより先に既定のボタンを押す。そこで `dialog::Confirm` の `CanRun` は、フォーカスしたノードが Enter で押されるボタン（行 B1 のボタンの組の部品）なら false を返し、ボタン自身のハンドラに任せる。ボタンは、作る時に Primitives の内部の窓ごとの表（`UiTree` ごとの `Dictionary<NodeHandle, …>`。長押しで働くボタンの表と同じ形、§13.1「ボタンの組」の「Tooltip の仕組み」）に自分のノードを登録し、Scope の後始末で外す。WinUI の `ContentDialog` は、LayoutRoot まで bubble してきた KeyDown で既定のボタンを押し（`ContentDialog_Partial.cpp` 1772〜1789 行目）、Avalonia の `IsDefault` のボタンは、窓の根の KeyDown で未処理の Enter だけを受ける（`Button.cs` 699 行目。フォーカスしたボタンは 307 行目で自分の Enter を受ける）。どちらもフォーカスしたボタンが勝つ
  - ほかのノードの Enter: 複数行の欄は `text::InsertNewline`（文脈 `TextField && multiline`）が深いので勝つ。1 行の欄の `text::Submit` は、`OnSubmit` が無ければ受けず、次の行の `dialog::Confirm` が試される（§4.9 の表）。Checkbox は Enter を受けない（行 B2a）ので、既定のボタンが押される。Select の箱の Enter は `select::Open` が深いので勝つ
  - Enter をキーのハンドラで受けるほかのノード（行 B1 の表に登録しない、アプリの部品）は、キーマップが先に試されるので `dialog::Confirm` に負ける。そうしたノードは、自分の文脈の行で `enter` を自分の動作に割り当てる。文脈が `Dialog` より深いので勝つ（§7「既定のキーと動作」の、欄の Esc と同じ形）。1 巡目の 4 の「フォーカスしたノードが Enter を止めた時は届かない」が成り立つのは、キーマップの行を持つノードと、行 B1 の表に登録したボタンである
  - Esc の `dialog::Cancel` は文脈 `Dialog` の行で、Core の `popup::Dismiss` より深いので勝つ。ダイアログの中で開いたメニューや Select の一覧は、その一覧のスコープが一番上なので、`popup::Dismiss` が先にそれを閉じる（その一覧の内容の箱は文脈 `Dialog` を持たない）
  - Win32 の `MessageBox` は、取り消しのボタンが無い時、`MB_OK` なら Esc で `IDOK` を返し、ほかの組では Esc を受けない（MicrosoftDocs/sdk-api のコミット `656e9656` の `nf-winuser-messagebox.md` 494 行目）。上のキーの表の `escape` の行（取り消しが無ければ、ボタンが 1 つの時だけそのボタンを呼び、2 つ以上なら何もしない）と同じである。GNOME の HIG も、ボタンが 1 つのダイアログは Esc でそのボタンと同じに閉じると書く（`dialogs.rst` 65 行目）（スパイク S3）
- **最初のフォーカス（1 巡目の 7 で決定）:** 開いた時は、本文の中で最初にフォーカスできるノード、`IsDefault` のボタン、並びの最初のボタンの順に試す（WinUI、`ContentDialog_Partial.cpp` 2008〜2069 行目）。ただし壊す確認（`IsDestructive` のボタンを持つ並び）は、一番害の少ないボタン（`Cancel`、無ければ `Negative`、無ければ壊す印の無いボタン）に置く（APG、Grill の 11 巡目、Issue #918）。フォーカスを取れないボタン（使えないボタン）と、壊す印のボタンは候補にしない。候補が無ければ本文の中で最初にフォーカスできるノード、それも無ければダイアログの面に置き、壊すボタンには置かない（提案、Issue #1191、オーナーの確認待ち）。閉じた時に戻す先は §7.2 の `RestoreTo` である
  - 「本文」はボタンの並びの外の内容である。`ConfirmAsync`・`MessageAsync` の本文は文字だけで、フォーカスできるノードを持たないので、既定のボタンか取り消しのボタンに置かれる
- **閉じ方（1 巡目の 11 で決定）:**

  | 部品 | 外の押下 | 押下を下へ届けるか | Esc | 窓の非アクティブ化・アンカーの祖先のスクロール |
  | --- | --- | --- | --- | --- |
  | Dialog と `await` の API | 閉じない（`DismissOnBackdropPress` の既定） | 届けない（モーダル） | 上の「キー」 | 閉じない |
  | Drawer | 背景の押下で閉じる（`DismissOnBackdropPress` の既定 true） | 届けない（モーダル） | 閉じる | 閉じない |
  | Flyout（`Standard`） | 閉じる | 届けない（`ConsumeOutsidePress`） | 閉じる | 閉じる |
  | Flyout（`Transient`） | 閉じる | 届ける（§7.3 のメニューの既定） | 閉じる | 閉じる |
  | Popconfirm | `false` を選んで閉じる | 届けない | `false` を選んで閉じる（`popup::Dismiss`、上の「キー」） | 閉じる |
  | ホバーカード | 閉じる | 届ける | 閉じる | 閉じる |

  - Avalonia の flyout は、外の押下で閉じ（`Flyouts/PopupFlyoutBase.cs` 419 行目の `IsLightDismissEnabled = true`）、その押下を下に渡さない（`Primitives/Popup.cs` 101 行目の `OverlayDismissEventPassThrough` の既定 false）。行 B1 の開くボタンのポップアップも渡さない（PR #1061 の問い 1）。フォーカスを取る Flyout を開いたボタンを押しても、閉じるだけで開き直さない（押下を下へ渡さないという 1 巡目の 11 から決まる。行 B1 の開くボタンと同じ）
  - Flutter の Drawer は幕の押下で閉じる（`material/drawer.dart` 713 行目）
  - フォーカスを取らない Flyout とホバーカードの細部（ほかのポップアップが開いた時、フォーカスが中へ入った時）は、行 PP1 の種類 1 の規則に従う（§7.3「ポップアップの 3 つの種類」の「兄弟と親」「キーボードで入る」）。どちらも light dismiss のスイッチをオンにして開く
- **Flyout（1 巡目の 15 で決定）:** `Menu` と同じく、アンカーに付けて `isOpen` で開閉する。アプリが `isOpen` を書いて開く（ボタンの `onClick` から）。Avalonia の `Button.Flyout` のように押下で自分から開く形は持たない
  - `Standard` は開くと中の最初のフォーカスできるノードへフォーカスを移し、閉じたら戻す。中が何もフォーカスできなければ、内容の箱にフォーカスを置く（決定（[PR #1067 の問い 11](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)））。Avalonia の `ShowMode == Standard` も中の最初の止まり先へ動かす（`Flyouts/PopupFlyoutBase.cs` 315〜326 行目）
  - `Transient` はフォーカスを動かさない（Avalonia の `FlyoutShowMode.Transient`、`Flyouts/FlyoutShowMode.cs` 17 行目）。行 PP1 の種類 1 のポップアップで開く
  - Tab はスコープの中を回る（§7.2）。モーダルではないので、外の押下は上の表のとおり閉じる
  - **決定（[PR #1137 の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1137#issuecomment-7474055367)、2026-12-07、オーナーが推奨のとおりに決定）:** 中に `DialogButtons` を入れた Flyout でも、Esc は並びの中身に関わらず Flyout を閉じ、取り消しのボタンを押さない（`dialog::Cancel` が受けず、`popup::Dismiss` へ進む）。Enter は既定のボタンを押す。上の「キー」の `escape` の行のとおり取り消しを押すと、取り消しの無い並びを持つ Flyout が Esc で閉じなくなり、「閉じ方」の表の Flyout の行と食い違う。Flyout はモーダルでなく、閉じることがそのまま取り消しである。Avalonia のボタンも、Flyout を Esc で閉じる（`Button.cs` 324〜326 行目）
  - **決定（[PR #1137 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1137#issuecomment-7474055367)）:** `FlyoutOptions.ShowMode` と `Transient` は、実装の 4 つ目（下の「実装の PR の分け方」、PR #1148）で一緒に足した。実装の 2 つ目（PR #1137）は `Standard` だけを持ち、`FlyoutOptions` に `ShowMode` を置かなかった。使えない値を持つ `ShowMode` を先に出すと、`scope` の規則の「半分だけの機能」になるためである
  - **`Transient` の Flyout を開いたアンカーの押下（決定（[PR #1137 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1137#issuecomment-7474055367)）。行 PP1 の問い 4 が行 B7 に残したもの）:** `Transient` の押下は下へ届け、アンカーの `onClick` も走らせる。ただし、アンカーへの押下で閉じた Flyout は、同じクリックの間に書かれた `isOpen = true` では開き直さない。ポインタがアンカーから出た時、押下が取り消された時は、この印を消す。WinUI は、light dismiss の層を通した押下が flyout のアンカーのボタンに当たると `Button_SuppressFlyoutOpening` を呼び（microsoft-ui-xaml `3f2cbed` の `dxaml/xcp/components/ContentRoot/PointerInputProcessor.cpp` 1119〜1137 行目）、ボタンは次の `OpenAssociatedFlyout` だけを飛ばし（`dxaml/xcp/dxaml/lib/Button_Partial.cpp` 136〜155 行目）、ポインタが出た時・キャンセル・キャプチャを失った時に印を消す（同 114〜133 行目）。採らない案は `docs/design-decisions.md`「ダイアログとフライアウト（行 B7）」にある
- **Popconfirm（形は Grill の 11 巡目。API の形は決定（[PR #1067 の問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)））:** `Flyout`（`Standard`）の中に `content` と `DialogButtons<bool>` を並べる。ボタンの並び・Enter・最初のフォーカスは上と同じで、選んだら閉じてから `onChoose` を呼ぶ。Esc と外の押下は上の「キー」と「閉じ方」のとおり `popup::Dismiss` で閉じ、`onChoose(false)` を呼ぶ
  - options は `PopconfirmOptions` で、`ShowMode` を持たない。フォーカスを取らない形では、キーボードでボタンへ届かないためである。Grill の 11 巡目も「フォーカスを取る形にボタンの並びを載せる」と決めている
  - **ボタンの見た目（決定（[PR #1137 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1137#issuecomment-7474055367)、2026-12-07、オーナーが推奨のとおりに決定））:** ボタンは、宣言した場所の `DialogPresenter.Current` の `Button` で作る。`await` の API のボタンと同じ口で（1 巡目の 18）、テーマが `DialogPresenter` を根に置けば、Primitives の Popconfirm もテーマのボタンになる。`PopconfirmOptions` に見た目の口は足さない（PR #1067 の問い 9 の形のまま）
  - 「ボタンで選ばれずに閉じた時」は、Esc・外の押下・窓の非アクティブ化・アンカーの祖先のスクロール・アプリが `isOpen` に false を書いた時で、どれも `onChoose(false)` を 1 回だけ呼ぶ。開いたまま持ち主の Scope が破棄された時は、何も呼ばない（実装の 2 つ目、PR #1137）
- **Drawer（1 巡目の 14 で決定）:** モーダルの重ねるパネルで、`Side` の辺に置き、その辺の向きの全体の長さを取る。もう一方の向きの大きさは `content` が決める（テーマは下の値）。Flutter の `Drawer` の幅 304（`material/drawer.dart` 61 行目）、Fluent v9 の small・medium・large（下の「テーマ」）。端をなぞって開く形は入れない（Grill の 11 巡目、Issue #918。タッチの操作で、D14 がタッチとモバイルが前提の形を外した理由（モバイルは v1 の対象外、§0）と同じ）
  - **辺（2026-12-05、スパイクの後の問い 1 でオーナーが推奨のとおりに決定、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290)）:** 置ける辺は `Start`・`End`・`Bottom` の 3 つで、上の辺は持たない。Fluent v9 の Drawer の位置も start・end・bottom だけで（`react-drawer/library/src/shared/DrawerBase.types.ts` 44 行目）、Flutter は `Drawer`・`endDrawer` と下から出る bottom sheet、WinUI の `SplitView` は左右だけである。上から出すパネルが要るアプリが出てきた時に足す（今は行を立てない）。採らない案は `docs/design-decisions.md`「ダイアログとフライアウト（行 B7）」にある
- **ホバーカード（1 巡目の 13 で決定。形は Grill の 11 巡目）:** ポインタがアンカーに入ってから `OpenDelay`（400 ms。§13.1 の Tooltip の「出るまで」と同じ）で開き、アンカーとカードの両方から出て `CloseDelay`（500 ms）で閉じる。間にどちらかへ戻れば閉じない。Fluent v9 の Popover の `mouseLeaveDelay` の既定は 500 ms である（`react-popover/library/src/components/Popover/usePopover.ts` 95 行目）。Avalonia の `TransientWithDismissOnPointerMoveAway` は、カードを 100 px 広げた範囲から出たら閉じる（`Flyouts/PopupFlyoutBase.cs` 346〜349 行目）が、アンカーとカードの間を斜めに動く時に閉じやすいので採らない
  - 引き金にキーボードのフォーカスが来た時も、`OpenDelay` の後に開く。Esc で閉じる。中にフォーカスが入ったら、フォーカスのスコープを積み、`Standard` の Flyout と同じく閉じたら戻す（Grill の 11 巡目、WCAG 2.2 の 1.4.13）
  - **押下とフォーカスの細部（2026-12-07 にオーナーが 3 つとも推奨のとおりに決定、[PR #1148 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1148#issuecomment-7476013187)）:**
    - 押下でアンカーへ来たフォーカスでは開かない。開く待ちを始めるのはキーボードのフォーカスだけである（`FocusManager.LastInputWasKeyboard`）。アンカーの押下は、開いたカードにとって外の押下で、カードを閉じる（「閉じ方」の表）。その押下のフォーカスで待ちを始めると、閉じたカードが `OpenDelay` の後に開き直す。ポインタで開く道は、アンカーに入った時の待ちが受け持つ。Radix の HoverCard の引き金は、どのフォーカスでも開く（radix-ui/primitives `f600ff6` の `packages/react/hover-card/src/hover-card.tsx` 140 行目）。ただし、それは Web のマウスの押下の多くがフォーカスを動かさないことを前提にしている
    - アンカーの押下は開く待ちを止める。Tooltip の「どのボタンの押下でも隠す」と同じである。開いていたカードは外の押下として閉じ、ポインタがアンカーから出て入り直すまで開かない。Radix も、内容の外の押下で閉じ（同 337 行目の `onPointerDownOutside`）、開くのは `pointerenter` の時だけなので（同 138 行目）、ポインタが引き金の上に残っても閉じたままである
    - カードが閉じた時（Esc、外の押下、窓の非アクティブ化、スクロール）にフォーカスがアンカーかカードの中にあったら、アンカーへ戻ったフォーカスでは開き直さない。この印は、フォーカスがアンカーから出た時か、ポインタがアンカーに入った時に消す。窓の非アクティブ化のフォーカスアウトでは消さない（`HoverCard.cs` の `EndMarkUnlessInactive`。この 1 点は作者の提案で、オーナーが決めた 3 点には入らない）。非アクティブ化では、カードが先に閉じ（`WindowInput.SetActive`）、フォーカスはそのノードに残り、窓がアクティブに戻るとフォーカスインで戻ってくるためである（`FocusManager.SetActive`）。フォーカスを戻す順と閉じる順のどちらが先でも、Esc の後に開き直さないためである
  - タイマーは Tooltip と同じく、窓の時計（`TimeProvider`）の 1 つのタイマーで数え、待つ間はフレームを回さない
  - 1 つの窓で同時に開くホバーカードは 1 つで、別のアンカーのカードが開くと前のものを閉じる（決定（[PR #1067 の問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)））。閉じるのは、Tooltip の「窓ごとに同時に 1 つ」（§13.1 の「Tooltip の中身」）と同じく、`HoverCard` が Primitives の内部に窓ごとに持つ状態である。ホバーカードは行 PP1 の種類 1 で開き、種類 1 は §7.3「入れ子」の兄弟の規則で閉じない（行 PP1 の Grill の 1 巡目の 2、[Issue #1094 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454538191)）。問い 7 の前の文は兄弟の規則で閉じると書いていたが、結果（窓に 1 つ）は変えずに、閉じる仕組みだけを改めた
- **About（1 巡目の 16 の (c) で決定）:** アプリが渡す `AboutInfo` を見せる `Dialog` である。アセンブリの属性は読まない（§0.1、`aot.mdc`）。Flutter の `AboutDialog` も値を引数で受ける（`material/about.dart` 71〜73 行目）。題は行 LC4 の `aboutListTileTitle`（「{applicationName} について」）で、ボタンは「閉じる」（`closeButtonLabel`、`Cancel` の種類）と、`Licenses` がある時だけの「ライセンスを見る」（`viewLicensesButtonLabel`）である。「ライセンスを見る」は、題を `licensesPageTitle` にした 2 つ目のダイアログを重ねて開き、パッケージごとの文を並べる（決定（[PR #1067 の問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)）。Flutter はページを積む `showLicensePage` で開く（`material/about.dart` 295〜310 行目）。XylemUI のページの積み重ねは行 NS1 である）
- **値を 1 つ聞くダイアログ（1 巡目の 16 の (a) で決定）:** `PromptAsync` は 1 行の `TextField` を本文に置く
  - **検証（決定（[PR #1067 の問い 10](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)））:** 肯定のボタンはいつも使える。肯定を押すか Enter を押した時に `Validate` を呼び、文字が返れば閉じずに、その文を行 B9 のフォームの枠の誤りとして欄に付け、欄にフォーカスを戻す。誤りを出した後は、欄の文字が変わるたびに `Validate` を呼び直し、誤りの文を書き換える。開いたばかりの欄は誤りの見た目にしない。Flutter の `TextFormField` の既定（`AutovalidateMode.disabled`。`widgets/form.dart` 885〜894 行目、`material/text_form_field.dart` 215 行目）も、送るまで誤りを出さない。使えないボタンは理由を伝えられず、キーボードの利用者には押せない理由が分からない
    - 行 B9 の形での書き方: 本文の欄を行 B9 の `Field` で包み、`Validate` を規則にした `FieldValidation<string>` を渡す。「いつ見せるか」は行 B9 の既定の「送った時」で、`Form` は使わない。肯定のボタンと Enter が `FieldValidation.Validate()` を呼ぶ（行 B9 の問い 27 の「`Form` の外の送った時」）。誤りを出した後に変わるたびに検証し直すのも、行 B9 の既定の動きである。誤りの文は `Field` が error-message と Invalid とライブリージョンで a11y に届ける（§13.1「文字の入力の組」の「フォームの枠」）
- **大きさ（1 巡目の 9 で決定）:** Primitive のダイアログは、内容の箱の最大の大きさを、窓のクライアント領域から `Margin` を引いた大きさにする。最小の大きさ（テーマの値）より窓が小さい時は、窓の上限が勝つ。Fluent v9 は最小の大きさを持たない（下の「テーマ」）ので、Fluent のテーマではこの規則は働かず、アプリが内容に最小の大きさを書いた時だけ働く。`DialogPresenter` の面は、題とボタンの並びを動かさず、本文と中身をスクロールの箱に入れる（WinUI の本文の ScrollViewer、`ContentDialog_Partial.cpp` 2013 行目）
- **動き（1 巡目の 12 で決定）:** `DialogOptions.Motion` は面の動き、`BackdropMotion` は背景の動きである。Primitive の既定はどちらも動きなし。今の `Motion` はポップアップの根全体を動かしているが、面の箱だけを動かす形に改める。Fluent v9 は面を `Scale`、背景を `FadeRelaxed` で別に動かす（`react-dialog/library/src/components/DialogSurfaceMotion.ts` 4〜10 行目、`DialogBackdropMotion.ts` 3 行目）。WinUI は面を 1.05 倍から 1 倍へ縮めながら現す（`ContentDialog_themeresources.xaml` 96〜113 行目）。Flutter は全体を 150 ms でフェードする（`dialog.dart` 1853・1865・1879 行目）。動きを減らす設定の時は §2.14 の規則に従う
- **a11y の役と状態（1 巡目の 10 で決定）:**

  | 部品 | 役 | 状態・関係 |
  | --- | --- | --- |
  | `Dialog`（`Kind` が `Dialog`）、Drawer、About、`PromptAsync`、`ShowAsync` の既定（`DialogRequest.Kind` の既定 `Dialog`） | Dialog | `Modal`。名前は `DialogTitle` から、説明は `DialogDescription` から |
  | `Dialog`（`Kind` が `Alert`）、`MessageAsync`・`ConfirmAsync` | AlertDialog | 同じ |
  | Flyout、Popconfirm | Dialog | `Modal` は付けない（行 B12 の決定と同じ。フォーカスを後ろの窓へ移せば後ろも使えるため。外の押下は閉じるだけで後ろには届かない、`Flyout.cs` の `ConsumeOutsidePress = true`）。名前は `DialogTitle` から、題が無ければアンカーから（上の「題と本文」） |
  | ホバーカード | Group（決定（[PR #1067 の問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)）） | 中にフォーカスが入っても役は変えない |
  | ボタンの並び | 付けない（決定（[PR #1067 の問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)）） | 子は Button |

  - 実装の 1 つ目の前の `Primitive.Dialog` は役 Dialog だけを付け、`Modal` と名前を付けていなかった（`src/XylemUI.Primitives/Dialog.cs` の `Backdrop`）。実装の 1 つ目（PR #1107）で直した
  - Flutter の `AlertDialog` は役 `alertDialog`（`dialog.dart` 953 行目）、`Dialog` の既定は `dialog` である（84 行目）。Fluent v9 は `modalType` に `alert` を持ち、示された選択肢で答えないと閉じないと書く（`react-dialog/library/src/components/Dialog/Dialog.types.ts` 72〜75 行目）
  - AccessKit は、Dialog と AlertDialog の節を UIA の Window のパターンにし、`Modal` で IsModal を立てる（§4.4.1 の表）。窓の中のダイアログを開いた時に、名前と説明が読まれるかは、スパイク S1 で確かめた。NVDA で合格し、Narrator は走らせていない（下の「スパイク」の S1）
  - ホバーカードの役 Group は、Fluent v9 の `PopoverSurface` がフォーカスを閉じ込めない時の役である（`react-popover/library/src/components/PopoverSurface/usePopoverSurface.ts` 57 行目。閉じ込める時は dialog）
  - ボタンの並びは役を付けない。Fluent v9 の `DialogActions` は役を持たず、Flutter の `AlertDialog` の並びは `OverflowBar` で、意味の節を足さない
- **文言（行 LC4 の辞書に足すことは決定、Issue #910。中身は 1 巡目の 17 で決定）:** `PrimitiveStrings` に次の 8 つを足す。どれも Flutter の `MaterialLocalizations` に同じ意味のメッセージがあるので、Flutter の鍵と英語と訳を使う（§4.11「部品の文言」）。「はい」「いいえ」は持たない。確認のボタンには、アプリが具体的な動詞を渡す

  | 鍵 | 英語 | 使う所 | Flutter の行（`material/material_localizations.dart`） |
  | --- | --- | --- | --- |
  | `okButtonLabel` | "OK" | `MessageAsync`・`ConfirmAsync`・`PromptAsync` の肯定の既定 | 1206 |
  | `cancelButtonLabel` | "Cancel" | 同じ取り消しの既定 | 1188 |
  | `closeButtonLabel` | "Close" | About の閉じる | 1191 |
  | `dialogLabel` | "Dialog" | 題の無いダイアログの名前 | 1122 |
  | `alertDialogLabel` | "Alert" | 題の無い AlertDialog の名前 | 1125 |
  | `aboutListTileTitle` | "About $applicationName" | About の題 | 1146 |
  | `viewLicensesButtonLabel` | "View licenses" | About のボタン | 1224 |
  | `licensesPageTitle` | "Licenses" | ライセンスの一覧の題 | 1149 |

  - `okButtonLabel` と `cancelButtonLabel` は、行 B12 の確定と取り消しのボタンも使う。この 2 つは行 B7 が足し、行 B12 は足さずに使う（下の「日付と時刻の組」の「a11y」）
  - `modalBarrierDismissLabel`（"Dismiss"、1239 行目）は足さない。背景は a11y の節にならない（§7.3 の根はヒット領域だけを書く）
- **テーマ（1 巡目の 9・12・14・18 で決定）:** `XylemUI.Theme.Fluent` は、`DialogPresenter` の Fluent の実装を `FluentRoot.Wrap` の根で `DialogPresenter.Current` に置き、次の部品と値を持つ。値は Fluent v9（`1f59fc2`）を写し、ハイコントラストは §13.2 の 8 色で上書きする（行 B1 と同じ）

  ```csharp
  // XylemUI.Theme.Fluent に足す
  public enum DrawerSize : byte { Small, Medium, Large, Full }   // Full は決定（PR #1067 の問い 3。Fluent v9 の `full`、`react-drawer/library/src/shared/DrawerBase.types.ts` 52・56 行目）
  public static class Fluent
  {
      public static Element Dialog(Signal<bool> isOpen, Func<Element> content, DialogOptions? options = null);   // 面・背景・動きを付けた Primitive.Dialog
      public static Element DialogButtons<T>(IReadOnlyList<DialogButton<T>> buttons, Action<T> onChoose, DialogButtonsOptions? options = null);
      public static Element Flyout(this Element anchor, Signal<bool> isOpen, Func<Element> content, FlyoutOptions? options = null);
      public static Element Popconfirm(this Element anchor, Signal<bool> isOpen, Func<Element> content,
          IReadOnlyList<DialogButton<bool>> buttons, Action<bool> onChoose, PopconfirmOptions? options = null);
      public static Element Drawer(Signal<bool> isOpen, Func<Element> content, DrawerSize size = DrawerSize.Small, DrawerOptions? options = null);   // 既定の Small は Fluent v9 の既定の大きさ
      public static Element HoverCard(this Element anchor, Func<Element> content, HoverCardOptions? options = null);
      public static Element AboutDialog(Signal<bool> isOpen, AboutInfo info, DialogOptions? options = null);
  }
  ```

  | 値 | Fluent v9 | 出典 |
  | --- | --- | --- |
  | 面の最大の幅 | 600 px。窓の幅が 480 px 以下では窓の幅 | `react-dialog/library/src/components/DialogSurface/useDialogSurfaceStyles.styles.ts` 39・48〜49 行目、`contexts/constants.ts` 1 行目 |
  | 面の余白 | 24 px | `contexts/constants.ts` 3 行目（`SURFACE_PADDING`） |
  | 題・本文・ボタンの間と、ボタンどうしの間 | 8 px | 同じ 4 行目（`DIALOG_GAP`） |
  | 面の角丸と影 | `borderRadiusXLarge`、`shadow64` | `useDialogSurfaceStyles.styles.ts` 32・46 行目 |
  | 面の動き | `Scale`（大きさと一緒に不透明度も 0 から 1 へ、同じ時間と曲線で動かす）、`outScale` 0.85、入りは 250 ms（`durationGentle`）と `curveDecelerateMid`（`cubic-bezier(0,0,0,1)`）、出は 250 ms と `curveAccelerateMin`（`cubic-bezier(0.8,0,0.78,1)`） | `DialogSurfaceMotion.ts` 4〜10 行目、`react-motion-components-preview/library/src/components/Scale/Scale.ts` 29・44〜47 行目、`react-motion/library/src/motions/motionTokens.ts` 9・20・22 行目 |
  | 背景の動き | `FadeRelaxed`。入りも出も 250 ms（`durationGentle`）と `curveEasyEase`（`cubic-bezier(0.33,0,0.67,1)`） | `DialogBackdropMotion.ts`、`react-motion-components-preview/library/src/components/Fade/Fade.ts` 19〜24・46 行目、`motionTokens.ts` 25 行目 |
  | 背景の色 | `colorBackgroundOverlay` | `useDialogSurfaceStyles.styles.ts` 65 行目 |
  | Drawer の大きさ | small 320 px、medium 592 px、large 940 px、full は窓全体。どの大きさも窓を上限にする（`maxWidth` 100vw、`maxHeight` 100vh） | `react-drawer/library/src/shared/useDrawerBaseStyles.styles.ts` 22・24・57〜66 行目 |
  | Drawer の動き | 時間は大きさごとに small 250 ms、medium 300 ms、large 400 ms、full 500 ms。面は位置の移動・不透明度・影を、入りは `curveDecelerateMid`、出は `curveAccelerateMin` で動かす。背景は `curveLinear` | `react-drawer/library/src/shared/drawerMotions.ts` 14〜19・85〜129 行目 |
  | Flyout とホバーカードの面の色 | 背景 `colorNeutralBackground1`、文字 `colorNeutralForeground1`、枠 1 px の `colorTransparentStroke`、文字の型 `body1`。`appearance` の brand・inverted は持たない（Fluent v9 の既定は無指定の見た目） | `react-popover/library/src/components/PopoverSurface/usePopoverSurfaceStyles.styles.ts` 25〜29・43〜51 行目、`react-popover/library/src/components/Popover/Popover.types.ts` 34〜37 行目 |
  | Flyout とホバーカードの面の角丸と影 | `borderRadiusMedium`。影は `drop-shadow(0 0 2px colorNeutralShadowAmbient)` と `drop-shadow(0 8px 16px colorNeutralShadowKey)` で、`shadow16` と同じ値である（行 B8 の Fluent のメニューと同じ `Shadows.Shadow16`） | `usePopoverSurfaceStyles.styles.ts` 27・32〜34 行目 |
  | Flyout とホバーカードの面の余白 | 16 px（Fluent v9 の既定の大きさ `medium`。small は 12、large は 20） | `usePopoverSurfaceStyles.styles.ts` 53〜57 行目、`react-popover/library/src/components/Popover/usePopover.ts` 46 行目、`Popover.types.ts` 120〜124 行目 |
  | Flyout とホバーカードの矢印 | 持たない（Fluent v9 の `withArrow` の既定は false）。InfoLabel の Flyout だけは持つ（下の「情報ボタン付きのラベル」の 5） | `Popover.types.ts` 73〜76 行目 |
  | Flyout とホバーカードの面の動き | 入りだけ。不透明度を 0 から 1 へ、置いた向きから 10 px の移動を 0 へ、どちらも 400 ms（`durationSlower`）と `curveDecelerateMid` で動かす。出の動きは無く、すぐ消える | `react-popover/library/src/components/Popover/PopoverSurfaceMotion.ts` 9〜10・21〜41 行目、`motionTokens.ts` 11・22 行目 |
  | ボタンの並びの間 | 8 px（`DIALOG_GAP`）。並び自身はボタンの見た目を決めない | `react-dialog/library/src/components/DialogActions/useDialogActionsStyles.styles.ts` 15〜26 行目 |
  | Popconfirm の本文とボタンの並びの間 | 8 px（`DIALOG_GAP`）。Fluent v9 は popconfirm を持たないので、ダイアログの本文とボタンの並びの間と同じにする（決定（[#1429 のマージ後の問い](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7862942406)）） | `react-dialog/library/src/contexts/constants.ts` 4 行目 |
  | ボタンの並びの見た目の種類 | `IsDefault` のボタンは `ButtonAppearance.Primary`、ほかは `Standard`（Fluent v9 の例は主のボタンに `appearance="primary"` を付ける。WinUI の `ContentDialog` も既定のボタンだけを `AccentButtonStyle` にする） | `react-dialog/stories/src/Dialog/DialogAlert.stories.tsx` 29 行目、`DialogActions.stories.tsx` 43 行目。microsoft-ui-xaml `3f2cbed9` の `dxaml/xcp/dxaml/themes/generic.xaml` 8517〜8533 行目 |

  - 最小の大きさは持たない（Fluent v9 も持たない）。WinUI の `ContentDialog` の最小 320×184・最大 548×756（`ContentDialog_themeresources.xaml` 12〜15 行目）は採らない（`docs/design-decisions.md`）
  - 窓との余白の既定は、面の余白と同じ 24 px にする（決定（[PR #1067 の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)）。Flutter の既定は横 40・縦 24（`material/dialog.dart` 32 行目）、Fluent v9 は窓の幅が 480 px 以下で面を窓の幅に広げる）
  - Flyout とホバーカードの面の値と、ボタンの並びでの `Fluent.Button` の見た目の種類は、Fluent v9 の `react-popover` と `react-dialog` の styles を読んで、上の表に足した（スパイク S4）。表の値は、どれも Fluent v9 のコミット `1f59fc2` で読んだ。次の 3 つは、決定（[PR #1396 の問い 1〜3](https://github.com/YUKIKEDA/XylemUI/pull/1396#issuecomment-7845773448)、2026-12-19、オーナーが推奨のとおりに決定）である。退けた案は `docs/design-decisions.md`「ダイアログとフライアウト（行 B7）」にある
    - 壊す印のボタンの色（問い 1）: Fluent のテーマは色を変えず、壊す印のボタンも上の表の見た目の種類のとおりにする（既定なら `Primary`、ほかは `Standard`）。壊す印が働くのは最初のフォーカスだけである（上の「最初のフォーカス」）。Fluent v9 の Button は壊す操作の見た目を持たない（`appearance` は 5 つだけ、`react-button/library/src/components/Button/Button.types.ts` 32 行目。`react-button`・`react-dialog`・`react-popover` の `library/src` に `danger`・`destructive` の語が無い）。WinUI の `ContentDialog` も、既定のボタンを `AccentButtonStyle` にするだけで（microsoft-ui-xaml `3f2cbed9` の `dxaml/xcp/dxaml/themes/generic.xaml` 8517〜8533 行目）、壊す操作の見た目を持たない
    - Flyout の面の大きさ（問い 2）: Fluent v9 の既定の `medium`（余白 16 px）の 1 つにし、大きさの引数を `Fluent.Flyout`・`Fluent.HoverCard`・`Fluent.Popconfirm` に足さない。余白を変えたいアプリは `content` に書く
    - Flyout とホバーカードの出の動き（問い 3）: Fluent v9 のとおり出の動きを持たず、閉じたらすぐ消す
  - `await` の API の Fluent の面は、題を `DialogTitle`、本文を `DialogDescription` で包む
  - 窓の幅（実装の 6 つ目）: 面を 600 px と窓の幅まで広げることと、窓の幅が 480 px 以下でボタンを縦に積むことは、Fluent v9 のとおり窓の幅（CSS の viewport）で決める。`FluentRoot.Wrap` は根の箱に Core の `LayoutSizeState`（上の「ナビゲーションの組」の Q19）を付け、その大きさを Theme.Fluent の中の文脈で部品に渡す。ボタンの並びは 480 px をまたいだ時だけ、Drawer の面は長さが変わった時だけ、layout をし直す。Drawer の大きさの上限（`maxWidth` 100vw、`maxHeight` 100vh）と full も、同じ窓の大きさで決める
  - テーマの値を読む時（実装の 6 つ目）: 背景の色、動き、余白は、ダイアログと Drawer を開くたびに、その時のテーマから読む。Primitives は、開くたびに options を読む内部の口（`ThemedDialog`・`ThemedDrawer`・`ThemedAboutDialog`・`ThemedPopconfirm`）と、Core の内部の layout を使う並べ方（`ThemeLayout`）を Theme.Fluent に見せる。公開の API は上の形のままである
  - 呼び方（決定（[#1429 のマージ後の問い](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7862942406)））: `Fluent.Flyout`・`Fluent.Popconfirm`・`Fluent.HoverCard` は拡張メソッドにせず、`Fluent.Flyout(anchor, …)` の形で呼ぶ。Primitives の同じ名前の拡張メソッドと並べると、両方の名前空間を using したファイルで `anchor.Flyout(…)` が曖昧になる（CS0121）。Fluent の他の部品も `Fluent.Button(…)` の形で呼ぶので、それと揃う
- **見た目の口:** Primitives の部品は見た目を持たない（§13.1）。アプリが見た目を渡す所は、`Dialog`・`Flyout`・`Drawer`・`HoverCard`・`Popconfirm` の `content`（返した要素がそのまま面になる）、`DialogButtonsOptions.Button`、`DialogPresenter` の 2 つのメソッドである。テーマの無いアプリの `await` の API は、`DialogPresenter.Current` の既定値（見た目の無い presenter。題、本文と中身を入れたスクロールの箱、並びを縦に並べる。上の「実装の 5 つ目で決めた細部」の問い 4）で出る
- **options の record の `ToString`:** 上の options の record と `DialogButton<T>`・`DialogButtonLook`・`DialogSurface`・`AboutInfo`・`LicenseEntry`・`DialogRequest<T>` は、§0.1「record の文字」の形の `ToString` を書く（行 TH3）
- **引数の確かめ:** null の関数・シグナル・一覧・文字は `ArgumentNullException`。`HoverCardOptions` の 2 つの時間が負なら、init アクセサーで `ArgumentOutOfRangeException`。上の「API の形」のボタンの数と種類の規則に反すれば `ArgumentException`
- **スレッド:** 部品の関数は、ほかの `Element` を作る関数と同じく UI スレッドで呼ぶ（§2.12）。`DialogHost` も同じ
- **実装の 1 つ目で決めた細部（決定（PR #1107 の問い 2〜10、2026-12-06、オーナーが推奨のとおりに決定、[PR #1107 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1107#issuecomment-7459069406)））:** 上の項が書いていなかった所を、実装の 1 つ目で次のとおりにした
  - 使えない取り消しのボタンと Esc: `Cancel` のボタン（無ければ 1 つだけのボタン）が使えない時、`dialog::Cancel` はボタンを押さずに受け、ダイアログは開いたままになる。Enter の行は使えない時に受けないが、Esc の行が受けないと Core の `popup::Dismiss` がボタンを飛ばしてダイアログを閉じ、アプリが取り消しを止めた意味が無くなる。同じ間は、`DismissOnBackdropPress` の背景の押下も閉じない（Core の `PopupBlock.KeepsOpen`）。フォーカスがダイアログの中に無い時（フォーカスのあったボタンが使えなくなると、フォーカスはどこにも無くなる）は、`dialog::Cancel` の行に Esc が届かないので、Core の `popup::Dismiss` も `KeepsOpen` を読み、閉じずに受ける。行 B6 の進み具合のダイアログの取り消しのボタンは、押されると自分を使えなくするので、この形になる（行 B6 の実装の 5 つ目で直した）。WinUI は使えない閉じるボタンでも Esc で閉じる（`ContentDialog_Partial.cpp` 2074〜2104 行目）が、`Enabled` はアプリが取り消しを止める唯一の口なので、それに従う（問い 2）
  - `Margin` の `null`: 見た目の無い Primitives の `Dialog` では 0 である。テーマのダイアログと `DialogPresenter` が自分の値を渡す
  - `await` の形のアンカー: `DialogHost` のダイアログは、置く場所を持たないので、窓の根をアンカーにして開く。Core の `PopupOptions` の内部の印 `OfWindow` を立て、根に `Open` の擬似状態を付けず、開いたポップアップのアンカーの表にも入れない
  - 自前のタイトルバーとダイアログの背景（§6.0.2「モーダルのポップアップ」）: 背景は窓全体を覆うので、Core の窓の操作の当たり判定は、ポップアップの最初の子ではなく、ダイアログが Core の `PopupBlock.Surface` に書く面（内容の箱）の外を背景として扱う。背景の上では窓の題の行とボタン（`WindowControlArea`）が働き、面の上では働かない
  - 題と本文の関係の相手: `DialogTitle` と `DialogDescription` は中身を箱で包まず、中身のノードそのものを関係の相手にする。Core は a11y の木に無いノード（役の無い箱）を関係の id から落とす（`AccessibilityTree.IdsOf`）ので、包む箱を相手にすると、名前と説明の文字は付いても、UIA の LabeledBy と AccessKit の `labelled_by` が空になる。文字の葉は節になるので、題が文字なら関係が残る
  - 動き: 面と背景の動きは、ポップアップの枠の動き（`PopupOptions.Motion`）とは別に、`PopupBlock` が開くたびに作る `Presence` で動かす。両方が去った時にポップアップを閉じる
  - `await` の形の見た目の値（問い 8）: 背景・動き・余白・背景の押下は、呼ぶ所の `Dialog`（`DialogRequest`・`MessageOptions`・`ConfirmOptions`）があればそれ、無ければ `DialogPresenter.Dialog`、それも無ければ無し（背景も動きも無く余白 0）。値は丸ごと取り、項目ごとには混ぜない。`Kind` はダイアログ自身のものを使う。Flutter の `showDialog` の `barrierColor` が引数、`DialogTheme`、テーマの順に取るのと同じ（`material/dialog.dart` 1626・1655〜1658 行目）
  - 1 つのダイアログの 2 つのボタンの並び（問い 10）: 並びを作った順に持ち、生きている一番新しい並びがキーを受ける。一番新しいものが消えたら、前のものに戻る。`Show` は新しい部分を作ってから古い部分の Scope を破棄する（`src/XylemUI.Core/Elements/ShowBlock.cs` 155〜191 行目）ので、2 つ目で例外を投げる形では、並びを入れ替えるだけのアプリが壊れる
- **実装の 5 つ目で決めた細部（決定（実装の 5 つ目の問い 1〜6、2026-12-12、オーナーが推奨のとおりに決定、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7646331256)））:** 上の項が書いていなかった所を、実装の 5 つ目で次のとおりにした
  - `PromptAsync` の `message`（問い 1）: 本文の `Field` のラベルにする。欄の名前（labelled-by）になり、ダイアログの説明（described-by）にはしない。`DialogSurface` の `Message` は `null` で、`Content` が `Field` である。Qt の `QInputDialog` もラベルを欄の buddy にし（qtbase v6.10.3 の `src/widgets/dialogs/qinputdialog.cpp` 212 行目。v6.12.1 でも同じ行）、欄の a11y の名前は buddy の文字である（`src/widgets/accessible/qaccessiblewidget.cpp` 43〜56・333 行目）。説明にもすると、開いた時と欄のフォーカスで 2 回読まれる
  - About の中身（問い 2）: 題は `aboutListTileTitle`（アプリの名前）で、中身では名前を繰り返さない。中身は、アイコンと、その横に縦に並べた版・細則・Web サイトである。版と細則の文字は `DialogDescription` で包み、開いた時に読まれる。Web サイトは §4.8「URI を開くリンク」の `Link(uri)` で、文字は `uri.OriginalString`、押すと `Launcher` で開く。Flutter の `AboutDialog` は題を持たず、中身に名前・版・細則を縦に並べる（`material/about.dart` 421〜443 行目）
  - About のボタン（問い 3）: 「閉じる」は `Cancel` の種類で、`IsDefault` も立てる。Enter と Esc で閉じ、`MessageAsync` の 1 つのボタンと同じである。「ライセンスを見る」は `Affirmative` である。Flutter の 2 つの `TextButton` は既定を持たない（`material/about.dart` 446〜469 行目）。重ねるライセンスのダイアログは、題が `licensesPageTitle`、中身がパッケージごとの名前と本文の文字、ボタンが「閉じる」（`Cancel`・既定）1 つで、役は Dialog である
  - 長い中身（問い 4）: 見た目の無い presenter も、本文と中身をスクロールの箱に入れる（上の「大きさ」）。`await` の API のダイアログと About とライセンスのダイアログの全部に効く。箱はキーボードでもスクロールできるよう、スクロールできる間（中身が箱より高い間）だけフォーカスを取る（下の「フォーカスと返す文字」の問い 7）
  - About の `options` が `null` の時（問い 5）: 宣言した場所の `DialogPresenter.Current` の `Dialog`、それも無ければ無しである（`await` の形の PR #1107 の問い 8 と同じ順）。`Kind` は読まず、どちらのダイアログも Dialog である。重ねるライセンスのダイアログも同じ値を使う。About の面とボタンも宣言した場所の `DialogPresenter.Current` で作る（Popconfirm の PR #1137 の問い 2 と同じ口）
  - 測ることと大きさ（問い 6）: E2E に場面 `prompt` を足して、下の「測ること」の 7 を測る。`PromptAsync` と About を使う sample は無いので、6 の大きさは E2E の実行ファイルの前後と ILC の map の内訳で書く
  - **フォーカスと返す文字（決定（PR #1264 の問い 7・8、2026-12-12、オーナーが推奨のとおりに決定、[PR #1264 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1264#issuecomment-7647423158)））:**
    - スクロールの箱は、スクロールできる間（中身が箱より高い間）だけフォーカスを取る（問い 7）。いつも取ると、本文に止まりの無いダイアログの最初のフォーカス（上の「最初のフォーカス」）が既定のボタンでなく箱に行き、短いダイアログにも Tab の止まり先が増える。上流は箱を Tab の止まり先にしない。WinUI の ScrollViewer の既定は `IsTabStop=False` で（microsoft-ui-xaml `3f2cbed9` の `dxaml/xcp/dxaml/themes/generic.xaml` 8029 行目）、ContentDialog の本文の `ContentScrollViewer` も同じである（8569〜8574 行目）。Avalonia 12.1.4 の `Focusable` の既定は false で（`src/Avalonia.Base/Input/InputElement.cs` 24〜25 行目）、ScrollViewer は中にフォーカスがある時の PageUp・PageDown だけを受ける（`src/Avalonia.Controls/ScrollViewer.cs` 797〜808 行目）。Flutter 3.47.8 のキーのスクロールは、フォーカスを囲む `Scrollable` か `PrimaryScrollController` が受ける（`widgets/scrollable_helpers.dart` 410〜421 行目）。XylemUI のキーのスクロールはフォーカスのあるノードからの経路の箱だけが受けるので、止まり先の無い長い本文をキーでスクロールするには、箱がフォーカスを取る必要がある（問い 4）
    - `PromptAsync` は欄の文字を削らずにそのまま返す（問い 8）。`Validate` が見る文字と返る文字が同じになり、空白に意味のある値も受けられる。削るかはアプリが決める。Qt の `QInputDialog::getText` も `textValue()` をそのまま返す（qtbase v6.10.3 の `src/widgets/dialogs/qinputdialog.cpp` 674〜678・1153〜1154 行目。v6.12.1 でも同じ行）。肯定のボタンは既定で、値は `null` でない仮の値である。押した時に欄の文字に置き換える。既定にするのは、Enter で肯定を押す決定（PR #1067 の問い 10）のとおりである
  - **実装の選び方（外から見える振る舞いは上の「大きさ」のとおりで、問いにしない）:** ダイアログの面（内容の箱）を縦の flex にした。題とボタンの並びの間のスクロールの箱が、面の上限まで縮むためである。中身が面に収まる時の置き方は変わらない。宣言のダイアログを開く layout は、算法が走るノードが 57 から 69 になり、+5.0 µs だった（`docs/benchmarks/b7-prompt.md`）
- **測ること（1 巡目の 19 で決定。`bench` の規則のとおり、NativeAOT の Release で交互に 3 回以上、各側の最良）:**
  1. 1,000 ボタンの場面でダイアログを開くフレーム（作る・レイアウト・描く）の時間と割り当て
  2. ダイアログを開いたままの定常のフレームの割り当て 0
  3. ダイアログの中の Tab と、ホバーカードの上のポインタの移動のフレームの割り当て 0
  4. 開く・閉じる動きの間のフレームの割り当て 0（背景と面を別に動かした時）
  5. `ConfirmAsync` 1 回の割り当ての数と大きさ（`Task` と待ち合わせのため 0 にはならない。数を書く）
  6. NativeAOT の実行ファイルの増分（この組を使う sample の前後。ILC の map で）
  7. 実装の 5 つ目（決定（[実装の 5 つ目の問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7646331256)））: 場面 `prompt` で、1,000 ボタンの上で `PromptAsync` を開くフレーム（作る・レイアウト・描く）、開いたままのフレームと Tab の割り当て 0、欄に 1 字打つフレーム（`Validate` 無しと、誤りを出した後に打つたびに検証し直す時）の時間と割り当て、`PromptAsync` 1 回の割り当て（`ConfirmAsync` との差と dotnet-trace の物の数）、About を開くフレームと 1 回の割り当て。記録は `docs/benchmarks/b7-prompt.md` である
- **スパイク（結果は Issue #1065 の「Result」に書く）:** S1〜S3 は実装の 1 つ目の前に、S4 と S5 は実装の 6 つ目の前に済ませると決めていた。合格しなければ、その PR を出す前にオーナーに問う決まりだった。S1〜S5 はすべて済んだ（S1・S2・S4・S5 は合格、S3 は済み）。S1 は、実装の 6 つ目（PR #1429）のマージの後に、NVDA と UIA のテストで確かめた（下の S1 の結果）。S4 と S5 の結果は、下の各項と PR #1396 の本文（S5 の SHA-256）にある
  - S1（済み、合格。2026-12-06 にオーナーが、実装の 1 つ目の PR で自ら Narrator と NVDA で確かめると決めた（[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7453032989)）。その確かめは、2026-12-21 のオーナーの決定で、NVDA と UIA のテストに替わった（下の結果））: 窓の中の Dialog と AlertDialog（`Modal`、labelled-by・described-by）を開いた時に、Narrator と NVDA が名前と説明を読むか（AccessKit 0.35.1 の UIA の Window のパターンと IsModal）。合格の条件: 両方の読み上げが、開いた時に題と説明を読む。読まなければ、開いた時にライブリージョンで知らせる形をオーナーに問う
    - NVDA（合格）: `tests/XylemUI.ScreenReader.Tests/SampleSpeechTests.cs` の `Dialogs_OpenedWithTheKeys_ReadsTheDialogsAndKeepsTabInside` は、samples/Dialogs のモーダルのダイアログ 7 つをキーで開く。Dialog・Prompt・Drawer・About は役 Dialog、Confirm・Delete file・Message は役 AlertDialog である（`DialogHost` の `MessageAsync`・`ConfirmAsync` が `DialogKind.Alert` で開く）。どれも開いた時に、名前、「ダイアログ」（en では dialog）、説明の順に読まれ、Tab はダイアログの中だけを回り、Esc でフォーカスが開いたボタンへ戻る。Prompt は説明を持たないので、名前と「ダイアログ」だけを確かめる。ja と en の両方が、`main` の CI の実行 50714188237（コミット `04a5fb36`、job 156491551495「windows and NVDA, Release」、NVDA 2026.3.2）で通った
    - UIA（合格）: 本物の UIA のクライアントで木を読むテストが、同じ job で通った。`tests/XylemUI.Desktop.Tests/UiaTests.B7.cs` の `Dialog_IsReadByUia_AsAModalWindow_NamedAndDescribed` は、題のある Dialog と題の無い AlertDialog が Window で、WindowPattern の IsModal が真で、名前が題（題が無ければ「Alert」）、FullDescription が説明であることを確かめる。`UiaTests.DialogsSample.cs` の `DialogsSample_InJapanese_IsReadByUiaAsNarratorGetsThem` は、samples/Dialogs の各部品を日本語の窓で開き、同じことを確かめる。`UiaTests.Ax1.cs` の `ModalAlertDialog_IsModal` は、AlertDialog の IsModal を確かめる
    - Narrator（走らせていない）: Narrator で読ませる自動のテストは無く、Narrator を手で聞く確かめもしていない。2026-12-21 にオーナーが、Narrator を走らせずに、上の NVDA と UIA のテストで S1 を合格にすると決めた（推奨のとおり、[PR #1502 のコメント 7900700436](https://github.com/YUKIKEDA/XylemUI/pull/1502#issuecomment-7900700436)）。決定の根拠は、Narrator が読む UIA の Window の名前、FullDescription、IsModal を上の UIA のテストが確かめ、NVDA のテストが ja と en の両方を確かめていることである
  - S2（済み、合格）: Windows・Apple・GNOME・KDE の指針のボタンの順を読み、上の Qt の表と食い違わないかを確かめる。合格の条件: 4 つの指針の 3 つの種類の順が、上の「順」と同じ。Qt の表の読み方と、Qt が Linux でどの順を選ぶかは読んだ（上の「順」と `Platform` の項）
    - 結果: 指針が書く所は、どれも上の「順」と食い違わない。Windows の指針は肯定、否定、取り消しの順に右へ寄せる（MicrosoftDocs/win32 のコミット `5d77221` の `desktop-src/uxguide/win-dialog-box.md` 483・491〜496 行目）。Apple の HIG の「Alerts」は既定のボタンを後ろ（右）に、取り消しを前（左）に置く。GNOME の HIG は取り消しを肯定の前に置く（developer.gnome.org-hig のコミット `97028ea` の `source/patterns/feedback/dialogs.rst` 63 行目）。Apple と GNOME の指針は否定のボタンの位置を書かず、KDE の HIG（コミット `d211c6b`、古い版の `8565e75` も）はボタンの順を書かない
    - 指針が書かない所（Apple と GNOME の否定の位置、KDE の順）は Qt の表に従う。2026-12-06 にオーナーが推奨のとおりに決定（[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7453032989)）
  - S3（済み）: Win32 の `MessageBox` の Esc の規則は、上の「キー」の Esc の行と同じだった（上の「キー」の `MessageBox` の項）
  - S4（済み、合格）: Fluent v9 の `react-dialog` と `react-drawer` の styles と動きを読み、上の「テーマ」の表に背景の色と動き、面の不透明度、Drawer の上限と動きを足した。続けて `react-popover` と `react-dialog` の `DialogActions` を読み、Flyout とホバーカードの面の値と、ボタンの並びでの `Fluent.Button` の見た目の種類を足した（PR #1396）。合格の条件: 上の「テーマ」の表に、出典の行の付いた値として入っている。壊す印のボタンの色、Flyout の面の大きさ、出の動きは、Fluent v9 に値が無いか、選べる値があるので、[PR #1396 の問い 1〜3](https://github.com/YUKIKEDA/XylemUI/pull/1396#issuecomment-7845773448) でオーナーが決めた（「テーマ」の表の下の項）
  - S5（済み、合格）: 行 B1 の実装の 5 つ目（`Fluent.Button`）が入った後に、ボタンの並びの golden を明・暗・ハイコントラストで撮れるかを確かめる。合格の条件: WARP で 3 回撮って、3 つの見た目とも画素が同じ
    - 結果: `Primitive.DialogButtons` の `DialogButtonsOptions.Button` に `Fluent.Button` を渡した並び（Windows の順で、既定の肯定「Save」を `Primary`、使えない否定「Don't save」と取り消し「Cancel」を `Standard`）を、360×72 の WARP の窓で、3 つの見た目ごとに別々のテストのプロセスで 3 回撮った。3 つの見た目とも、3 回の PNG のバイトが同じだった（PR #1396 の Verification に SHA-256 を書いた）。撮るテストは作業用で、golden は実装の 6 つ目（PR #1429）が足した（`tests/XylemUI.Theme.Fluent.Tests/Goldens/` の `fluent-dialog-confirm-*.png`・`fluent-dialog-destructive-*.png`）
- **確かめ方:**
  - `XylemUI.Primitives.Tests`（ボタンの名札とダイアログの題は文字で、文字には HarfBuzz が要るので、行 P04・P06 までは Windows だけで走る `XylemUI.Desktop.Tests` に置く。実装の 1 つ目の CI で、Linux の実行が `DllNotFoundException` で落ちた）: キーの表の各行（フォーカスしたボタンの Enter が既定のボタンでなく自分を押すこと、`OnSubmit` の無い 1 行の欄の Enter が既定を押すこと、複数行の欄の Enter が改行を入れること、Esc の 3 つの場合）、OS ごとの順の 5 つ（`DialogButtonOrder` の上書きで）、最初のフォーカスの 4 つの場合、`await` の値（押したボタン、Esc、背景、持ち主の Scope の破棄、`CancellationToken`）、重ねたダイアログの Esc、Flyout の 2 つの形のフォーカスと閉じ方の表の各行、ホバーカードの時間（`TestTime`）、`PromptAsync` の検証、a11y の木（役、`Modal`、labelled-by・described-by、題の無い時の名前）
  - `XylemUI.Theme.Fluent.Tests`: 表の値、ハイコントラストの上書き、`DialogPresenter` が根に置かれること
  - golden: ダイアログ（確認と壊す確認）、Flyout、Drawer、ホバーカードを、明・暗・ハイコントラストで（WARP）
  - 費用（`XylemUI.E2E`）: 上の「測ること」
- **実装の PR の分け方（1 巡目の 20 で決定）:** どの PR も、入れる部品のキーと a11y を同じ PR に持ち、半分だけの機能を出さない（`scope` の規則）
  1. Core と Primitives: Dialog の a11y の直し（`Modal`、`DialogTitle`・`DialogDescription`、`Kind`）、`BackdropMotion`、`Margin`、ボタンの並び（種類、順、Enter で押すボタンの表、文脈 `Dialog` と `dialog::Confirm`・`dialog::Cancel`）、`Dialogs`・`DialogHost`・`ShowAsync`・`MessageAsync`・`ConfirmAsync`、`DialogPresenter` と見た目の無い既定値
  2. Flyout（`Standard`）と Popconfirm
  3. Drawer
  4. Flyout（`Transient`）とホバーカード（行 PP1 の実装の 1 つ目の後）
  5. `PromptAsync`（行 B9 の実装の 1 つ目（フォームの枠）の後）と About
  6. Theme.Fluent: 上の「テーマ」の部品と値、Fluent の `DialogPresenter`、golden（行 B1 の実装の 5 つ目の後）
  - 文言を持つ 1・5・6 は、行 LC4 の実装の 2 つ目（翻訳のパッケージ）のマージを待つ

**メニューとツールバーの組（行 B8。Grill は 6・7・11・12 巡目（Issue #910・#912・#918・#927）と Issue #1324）:** §13.1「出す部品の範囲」の組 B8 の部品である。Menu・MenuBar・ContextMenu は行 P02d〜P02d3 で入っている（上の「Menu と Dialog」「Tooltip・Select・メニューのアクセスキー」「窓全体のアクセスキー・Label・メニューバー」）。この節は、それに足す CommandBar（ツールバー）、CommandBarFlyout、メニューの項目の種類、コマンドパレット、ショートカットの入力、絵文字の選択を書く。Grill で決まったことは「決定（N 巡目）」と書く。設計の PR #1327 の問い 1〜12 は、2026-12-13 にオーナーがすべて推奨のとおりに決めた（[PR #1327 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1327#issuecomment-7665148883)、Issue #1324 にも同じ記録がある）。答えはオーナーがセッションで選び、エージェントが書き起こしたものである。問い 1・3・7 は、前提に誤りのある版（head afd92c41）で答えを得た。問い 1 は案 a の欠点（行 B5 の `OverflowKeep` に触れていなかった）、問い 3 は行 B5 の前例、問い 7 は 12 巡目の却下との関係を、PR #1327 のレビューの後に直した。問い 1 と問い 3 は直した前提で聞き直し（問い 1' と 3'）、2026-12-13 にオーナーが推奨の 1'b（優先の値を足し、`OverflowKeep` も残す。既定 0）と 3'a（端で回る）を選んだ（[PR #1327 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1327#issuecomment-7666018096)、Issue #1324 にも同じ記録がある）。問い 7 は、規則を読む後の段取りがあるので聞き直していない。その項は「問い N で決定」と書き、退けた案は `docs/design-decisions.md`「メニューとツールバーの組の細部（行 B8）」にある。どちらにも無く、この設計が選んだ名前・既定・細部は「提案」と書く。

比べた版と読み方は、行 B5 と同じである。WinUI は `.repos/microsoft-ui-xaml` のコミット `3f2cbed9` で、Fluent v9 は `.repos/fluentui` のコミット `1f59fc2` で（`git show 1f59fc2:` で）、Avalonia 12.1.4 と Flutter 3.47.8 は手元の `.repos/` の tag で、zed は v1.25.3 で（`git show v1.25.3:` で）、GTK は 4.18.6 で読んだ。WinUI のパスは `controls/dev/` か `dxaml/` から、Fluent v9 は `packages/react-components/` から、Avalonia は `src/` から、Flutter は `packages/flutter/lib/src/` から書く。

- **部品:** CommandBar、CommandBarFlyout、メニューの項目の種類（チェック・ラジオ・区切り・見出し）、コマンドパレット、ショートカットの入力は、振る舞いを持つので Primitives とテーマの両方に置く。収まらない項目をメニューへ逃がす形は、行 B5 の Overflow の仕組み（上の「ナビゲーションの組」の「Overflow の仕組み」）を CommandBar が使うもので、独立した部品にはしない（決定（11 巡目）。行 B5 の Q12）。ショートカットの表示は、行 B11 のキーの表記（キーの箱）を使い、この行は部品を持たない（決定（行 B11 の問い 17、Issue #1309 のコメント））。絵文字の選択も Primitives とテーマの両方に置く
- **前に要る行:** 行 B1 の `.TabStop(bool)` と疑似状態 Checked、行 B5 の Overflow の仕組み、行 B7 の Flyout（`Transient` は行 B7 の実装の 4 つ目）、キーマップ（行 KM1a〜KM3）、部品の文言（行 LC4）、テーマの土台（行 TH1〜TH3）は済んでいるか進んでいる。ショートカットの入力は行 K3、絵文字の選択は行 P02e2、ショートカットの見た目は行 B11 のキーの表記の後に入る（下の「実装の PR の分け方」）
- **名前のある行が決めること:** macOS のネイティブのメニューバーへの書き出しは行 P06、右から左の左右の入れ替えは行 P03b、「捕まえる」モードは行 K3、タイルの仮想化した格子は行 P02e2 である

下の署名は、作業用のプロジェクトで、PR #1330 の `XylemUI.Core` と `XylemUI.Primitives` のアセンブリを参照してコンパイルした（警告を誤りにして 0 件。`ActionAttribute` の 2 つの欄だけは、Core に無いので作業用の型で確かめた）。形は問い 2〜8 と問い 11 で決まり、型・欄・引数の名前と並び・既定の値は、どれも提案である。

```csharp
// XylemUI.Core（提案）
public static class ActionRegistry
{
    // 登録した動作の名前を序数の順に並べた読むだけの一覧。UI スレッドで読む。
    // 新しい名前を登録した時だけ作り直し、読むたびには割り当てない（PR #1330）
    public static IReadOnlyList<string> Names { get; }

    // PR #1561 で足す（決定、「コマンドパレット」の「題名」）。生成器が登録の後に呼ぶ。アプリは呼ばない
    // Issue #1604（PR #1624）で総称でない形にした。前は Title<TAction>(Func<string>)
    public static void Title(Type actionType, Func<string> title);
    // 題名を返す。辞書のメッセージなら、今の Scope が解くロケールの文。無ければ名前を人の読める形にした文
    public static string TitleOf(string name);
}

public sealed class ActionAttribute(string name) : Attribute
{
    public string Name { get; }
    public Type? TitleMessages { get; init; }   // 題名を持つ行 LC3 の辞書の型（問い 6）
    public string? Title { get; init; }         // その辞書のメッセージの名前。nameof で書く（問い 6）
}
// 例: [Action("editor::Save", TitleMessages = typeof(AppStrings), Title = nameof(AppStrings.SaveCommandTitle))]

// XylemUI.Core（実装の 3 つ目で入れた。口の形は Issue #1324 の問い B-1・B-2 で決定、名前は提案）
public sealed class OverflowItemState                  // 子ごとに、layout が隠したかを読む（問い B-1）
{
    public IReadOnlySignal<bool> IsHidden { get; }      // HiddenCount と同じ layout の後の batch で書く
}
public static Element OverflowPriority(this Element item, int priority);          // 動かない値（問い B-2）。既定 0
public static Element OverflowItem(this Element item, OverflowItemState state);   // 状態を子に付ける

// XylemUI.Primitives（実装の 3 つ目で入れた。名前は提案）
public abstract record CommandBarItem                    // 項目の 4 種類の基底。外では継がせない（問い 2）
{
    private protected CommandBarItem() { }
    public int OverflowPriority { get; init; }           // 問い 1。値の小さい項目から隠す。既定 0（問い 1'b）
    public IReadOnlySignal<bool>? OverflowKeep { get; init; }   // 行 B5 の OverflowKeep と同じ。true の間は隠さない（問い 1'b）
}

public sealed record CommandBarButton : CommandBarItem
{
    public CommandBarButton(IAction action, Func<string> label, Func<Element>? icon = null);
    public CommandBarButton(Func<string> label, Action onInvoke, Func<Element>? icon = null);
    public IAction? Action { get; }
    public Action? OnInvoke { get; }
    public Func<string> Label { get; }
    public Func<Element>? Icon { get; }
    public IReadOnlySignal<bool>? Enabled { get; init; }   // コールバックの項目が使えるか。動作の項目は CanDispatch で決める
}

public sealed record CommandBarToggle : CommandBarItem
{
    public CommandBarToggle(Signal<bool> value, Func<string> label, Func<Element>? icon = null);
    public CommandBarToggle(IAction action, IReadOnlySignal<bool> isChecked, Func<string> label, Func<Element>? icon = null);
    public Signal<bool>? Value { get; }
    public IAction? Action { get; }
    public IReadOnlySignal<bool> IsChecked { get; }
    public Func<string> Label { get; }
    public Func<Element>? Icon { get; }
    public IReadOnlySignal<bool>? Enabled { get; init; }
}

public sealed record CommandBarSeparator : CommandBarItem;
public sealed record CommandBarContent(Func<Element> Content) : CommandBarItem;   // 帯にだけ出す中身

public enum CommandBarPlace : byte { Bar, Menu, FlyoutBar }   // テーマの関数に、どこに作る項目かを渡す。FlyoutBar は CommandBarFlyout の帯（実装の 4 つ目で足した）。CommandBarFlyout の一覧は Menu

public sealed record CommandBarView(CommandBarPlace Place, Func<string> Label, Func<Element>? Icon,
    Computed<KeyBinding?>? Keys, IReadOnlySignal<bool>? IsChecked);

public sealed record CommandBarOptions
{
    public bool Vertical { get; init; }
    public OverflowFrom From { get; init; } = OverflowFrom.End;   // 行 B5
    public Func<CommandBarView, Element>? Button { get; init; }   // 帯の項目の見た目（テーマが渡す）
    public Func<CommandBarView, Element>? MenuItem { get; init; } // メニューの項目の見た目
    public Func<CommandBarPlace, Element>? Separator { get; init; }   // 帯とメニューで違う線を作れるよう、置き場所を受ける
    public Func<Element>? MoreButton { get; init; }
    public Func<Element[], Element>? Panel { get; init; }         // 「その他」のメニューの面。Fluent.MenuList と同じく項目の並びを受ける
    public ShowMotion? Motion { get; init; }
}

public sealed record CommandBarFlyoutOptions
{
    public FlyoutShowMode ShowMode { get; init; }                 // 行 B7。Standard は一覧を開いて出す
    public bool AlwaysExpanded { get; init; }
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public Func<CommandBarView, Element>? Button { get; init; }
    public Func<CommandBarView, Element>? MenuItem { get; init; }
    public Func<CommandBarPlace, Element>? Separator { get; init; }   // 実装の 4 つ目で足した（提案）。帯は FlyoutBar、一覧は Menu
    public Func<Element>? MoreButton { get; init; }
    public Func<Element[], Element>? List { get; init; }          // 実装の 4 つ目で足した（提案）。一覧の項目の並び。既定は縦の Column
    public Func<Element, Element>? Panel { get; init; }           // 帯と一覧を縦に並べた Column を受け、面を付ける
    public ShowMotion? Motion { get; init; }
}

public sealed record CommandPaletteRow(                       // 値ごとのシグナル。下の「行に渡す値」
    IReadOnlySignal<string> Title,
    IReadOnlySignal<IAction> Action,
    IReadOnlySignal<KeyBinding?> Keys,
    IReadOnlySignal<IReadOnlyList<int>> Matches,              // 題名の中の合った字の位置。UTF-16 の単位で、小さい順
    IReadOnlySignal<bool> IsSelected);

public sealed record CommandPaletteOptions
{
    public IReadOnlyList<string> HiddenNamespaces { get; init; }   // 既定は、部品を動かすだけの名前空間のすべて（問い 5 と #1582 の決定）
    public IReadOnlyList<Type> HiddenTypes { get; init; } = [];                                    // 問い 5
    public IReadOnlyList<string> Recent { get; init; } = [];   // 前に使った動作の名前。新しい順（問い 8）
    public Action<string>? OnUsed { get; init; }               // 動作を選んだ時に名前を知らせる。アプリが保存する
    public int MaxRecent { get; init; } = 30;
    public Func<CommandPaletteRow, Element>? Row { get; init; }
    public Func<Element, Element>? Field { get; init; }
    public Func<Element, Element>? Panel { get; init; }
    public ShowMotion? Motion { get; init; }
}

public sealed record ShortcutInputView(IReadOnlyList<Keystroke> Keystrokes, IReadOnlySignal<bool> IsRecording);

public sealed record ShortcutInputOptions
{
    public int MaxKeystrokes { get; init; } = 3;
    public Func<ShortcutInputView, Element>? Look { get; init; }
}

public sealed record EmojiPickerOptions
{
    public IReadOnlyList<string> Recent { get; init; } = [];   // 前に選んだ絵文字。新しい順
    public Action<string>? OnUsed { get; init; }
    public int MaxRecent { get; init; } = 21;
    public Func<string, Element>? Cell { get; init; }
    public Func<Element, Element>? Panel { get; init; }
}

public static class CommandPaletteActions
{
    [Action("palette::Toggle")] public sealed class Toggle : IAction;
}

public static class ShortcutInputActions
{
    [Action("shortcut_input::StartRecording")] public sealed class StartRecording : IAction;
    [Action("shortcut_input::StopRecording")] public sealed class StopRecording : IAction;
    [Action("shortcut_input::ClearKeystrokes")] public sealed class ClearKeystrokes : IAction;
}

// Primitive に足す
public static Element CommandBar(IReadOnlyList<CommandBarItem> primary, IReadOnlyList<CommandBarItem>? secondary = null, CommandBarOptions? options = null);
// XylemUI.Theme.Fluent（実装の 3 つ目で入れた）
public enum CommandBarLabelPosition { Right, Bottom, Collapsed }
public static Element Fluent.CommandBar(IReadOnlyList<CommandBarItem> primary, IReadOnlyList<CommandBarItem>? secondary = null,
    CommandBarLabelPosition labelPosition = CommandBarLabelPosition.Right, bool vertical = false, OverflowFrom from = OverflowFrom.End,
    ButtonSize size = ButtonSize.Medium);
public static Element CommandBarFlyout(this Element anchor, Signal<bool> isOpen, IReadOnlyList<CommandBarItem> primary,
    IReadOnlyList<CommandBarItem>? secondary = null, CommandBarFlyoutOptions? options = null);
// XylemUI.Theme.Fluent（実装の 4 つ目で入れた。提案）。Fluent.Flyout と同じく拡張メソッドにしない（CS0121）
public static Element Fluent.CommandBarFlyout(Element anchor, Signal<bool> isOpen, IReadOnlyList<CommandBarItem> primary,
    IReadOnlyList<CommandBarItem>? secondary = null, CommandBarLabelPosition labelPosition = CommandBarLabelPosition.Collapsed,
    CommandBarFlyoutOptions? options = null);

public static Element MenuCheckboxItem(Signal<bool> value, Element content, bool enabled = true);
public static Element MenuCheckboxItem(IAction action, IReadOnlySignal<bool> isChecked, Func<Computed<KeyBinding?>, Element> content);
public static Element MenuRadioItem<T>(Signal<T> group, T value, Element content, bool enabled = true);
public static Element MenuSeparator();
public static Element MenuGroupHeader(Element content);

public static Element CommandPalette(Signal<bool> isOpen, CommandPaletteOptions? options = null);
public static Element ShortcutInput(Signal<IReadOnlyList<Keystroke>> value, ShortcutInputOptions? options = null);
public static Element EmojiPicker(Action<string> onPick, EmojiPickerOptions? options = null);
```

**CommandBar（決定（7・11・12 巡目）。細部は問い 1〜3 で決定と提案）**

- **項目の形（決定（12 巡目）。受け方は問い 2 で決定）:** 項目は、`MenuItem` と同じく、動作（`IAction`。使えるかは `CanDispatch`、キーの表示は `KeyBindingFor`、§7「メニューの項目が動作を指す形」）とコールバックの両方の形で受ける。主の項目（帯に出し、収まらなければメニューへ逃がす）と副の項目（いつもメニューに出す）を分ける。Avalonia 12.1.4 も `PrimaryCommands` と `SecondaryCommands` を分けて持つ（`Avalonia.Controls/CommandBar/CommandBar.cs` 28〜35 行目）。項目の種類は、ボタン、トグル（`Signal<bool>`）、区切り、帯にだけ出す任意の中身（WinUI の `AppBarElementContainer` に当たる）の 4 つである（提案）
- **帯とメニューの両方に出す（問い 2 で決定）:** 収まらない主の項目は、帯では行 B5 の仕組みで隠し、「その他」のメニューに項目として出す。WinUI と Avalonia は、同じ要素の見た目を `IsInOverflow` で切り替えて、帯からメニューへ移す（Avalonia の `CommandBar.cs` 742〜759 行目の `SetOverflowMode`）。XylemUI のノードは 2 つの所に置けないので、項目をデータ（`CommandBarItem`。種類、動作かコールバック、題名の文字、アイコンの関数）で受け、部品が帯のボタンとメニューの項目の 2 つのノードを作る。見た目はテーマが関数で付ける。1 つの記述から帯、メニュー、CommandBarFlyout、書き出し（問い 11）まで作るので、名前・使えるか・キーの表示が食い違わない。帯だけの中身の項目は、メニューに出さない
- **ラベルの位置（決定（12 巡目））:** テーマが決める。Primitives は、項目のラベルの文字とアイコンをテーマの見た目の関数へ渡すだけで、位置を持たない。Avalonia の `DefaultLabelPosition`（`CommandBar.cs` 46 行目）に当たる値は Theme.Fluent の部品の引数 `CommandBarLabelPosition` にする（提案）。値は WinUI の `CommandBarDefaultLabelPosition` と同じ 3 つ（`dxaml/xcp/dxaml/idl/winrt/controls/microsoft.ui.xaml.controls.controls2.idl` 83〜88 行目）で、見た目は Fluent v9 から写す。`Right`（既定）はアイコンの後ろに文字を置く Fluent v9 の `ToolbarButton`、`Bottom` は縦にした `ToolbarButton`（`react-toolbar/library/src/components/ToolbarButton/useToolbarButtonStyles.styles.ts` 7〜15 行目）、`Collapsed` はアイコンだけで、文字は名前と Tooltip になる。アイコンの無い項目は、どの値でも文字を見せる。WinUI の既定は `Bottom` だが、Fluent v9 の `ToolbarButton` の既定に合わせて `Right` にした。縦の `ToolbarButton` のアイコンの 24 は写さない（アイコンはアプリが作る要素で、大きさもアプリが決める）
- **「その他」のボタン（提案）:** 隠した主の項目か副の項目がある時だけ見せる。行 B5 の `OverflowButton` の印を付け、行 B1 の DropDownButton と同じキー（下キー・上キーで開く）と a11y（役 Button、`Expandable`）を持つ。名前と Tooltip は行 B5 の表の `moreButtonTooltip`（"More"）を使う。行 B5 の部品はまだこの鍵を使っておらず、辞書に入っていなかったので、実装の 3 つ目で行 B5 の表のとおりに足した（Flutter の ARB から全言語の文を取り込んだ）。WinUI の名前は "More options" である（`dxaml/xcp/dxaml/dllsrv/winrt/Microsoft.UI.Xaml.Common.rc` 126 行目の `UIA_MORE_BUTTON`）
- **メニューの中の順（提案）:** 隠した主の項目を帯の順に並べ、区切りを 1 つ置き、副の項目を続ける。隠した主の項目が無い時と副の項目が無い時は、区切りを置かない。Avalonia の `AddOverflowItems`（`CommandBar.cs` 827〜845 行目）と同じである。主の項目の中の区切りは、隣の項目と一緒に隠し、端に残った区切りと続いた区切りは隠す（Avalonia の `TrimOrphanedSeparatorsFromVisibleCommands`、884 行目から）
- **項目ごとのあふれる順（問い 1 と問い 1' で決定。同じ値の中の順、区切り、費用は [Issue #1324 の問い 2〜4](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7905026486) で決定。ほかの細部は提案）:** 項目に優先の値（既定 0）を付け、値の小さい項目から隠す（問い 1'b で決定）。同じ値の中では、隠す側の端から 1 つずつ隠す（[Issue #1324 の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7905026486) で決定。2026-12-21 にオーナーがセッションで推奨を選んだ）。Fluent v9 の形で、Theme.Fluent の写す元と意味をそろえる。行 B5 の `OverflowKeep`（true の間は隠さない印）は、優先の値に吸収せず、そのまま残す（問い 1'b で決定、[PR #1327 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1327#issuecomment-7666018096)。Fluent v9 の `priority-overflow` も、`priority` と別に「決して隠さない」`pinned` を持つ（`priority-overflow/src/types.ts` 25〜28・40〜45 行目）。行 B5 の NavigationView の選んだ項目と BreadcrumbBar の最後の項目は、状態で変わる固定で、優先の値の 1 つの数では書けない）。layout は、まずボタンと `OverflowKeep` が true の項目の幅を取り、残りの項目の中で優先の値の小さい順に隠す（提案）。`OverflowKeep` は 2 値（隠す・隠さない）で、帯の中の隠す順は位置だけで決まる。優先の値は、残す項目の間の順を多値で付けられる（保存を端に置いても、編集の項目より後に隠す）。そのため隠す項目は連続しなくなり、行 B5 の「Overflow の仕組み」の「隠す側から数えて連続する」と、`HiddenCount` の数からメニューの中身を作る形を改める。どの項目を隠したかを読む口は、子ごとの `IReadOnlySignal<bool>`（`OverflowItemState.IsHidden`）にした（[Issue #1324 の問い B-1](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7847659965) で決定。WinUI の `ICommandBarElement.IsInOverflow`、`controls2.idl` 633 行目と同じ形）。`HiddenCount` に「何番目の子を隠したか」を足す案は、隠す数が変わらないまま隠す子が入れ替わった時に知らせが来ないので採らない。優先の値は Core の `.OverflowPriority(int)` で付ける動かない値にした（同じ問い B-2。WinUI の `DynamicOverflowOrder`、同 634 行目）。シグナルで受ける案は、値を変える用途が上流のどれにも無いので採らない。同じ値の中では、隠す側の端から 1 つずつ隠す（`from` が `End` なら末尾から。Avalonia の `CommandBar.cs` 719〜721 行目、Fluent v9 の `priority-overflow/src/overflowManager.ts` 93〜96 行目）。WinUI は同じ値の組をまとめて移す（`CommandBar_Partial.cpp` 2984〜3026 行目。同じ値の項目を、収まった後も同じループの中で移し続ける。Learn の `AppBarButton.DynamicOverflowOrder` のページも「Elements with the same value move in and out of the overflow area at the same time.」と書く）。この形は採らない。1 つずつ隠せば収まる幅でも、組の全部が隠れるからである（問い 2）。区切りは自分の値を持たない。両隣に見えている項目がある時だけ見せ、`CommandBarSeparator` が `CommandBarItem` から受け継ぐ `OverflowPriority` は効かない。同じく受け継ぐ `OverflowKeep` も、区切りでは効かない。layout は区切りの印を「隠さない」の印より先に見るので、両隣の項目が隠れれば、`OverflowKeep` を付けた区切りも隠れる（[Issue #1324 のコメント 7906157425](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7906157425) で決定。2026-12-21 にオーナーがセッションで推奨を選んだ）（`OverflowPriority` は [Issue #1324 の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7905026486) で決定。Avalonia の `TrimOrphanedSeparatorsFromVisibleCommands`（`CommandBar.cs` 884 行目から）と、Fluent v9 の divider（`overflowManager.ts` 139〜158 行目）と同じである）。WinUI の `AppBarSeparator` は値を持ち（Learn の例は `appBarSeparator1.DynamicOverflowOrder = 2`）、動かす項目の前後の区切りを一緒に移す（`CommandBar_Partial.cpp` 3007〜3017 行目）が、区切りの出し方の規則が 2 つになるので採らない。隠す項目を選ぶのは同じ layout のパスで、固定の作業の場所を使い、割り当ては 0 にする。項目を 1 つ置くたびに全体を 1 回歩く（`LayoutEngine.FlexOverflow.cs` の `DecideByPriority`）ので、項目の数の 2 乗に比例する。この費用は認めた（[Issue #1324 の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7905026486)。20 項目の帯で約 1 µs 長くなる。下の「費用」）。費用は行 B5 の 20 項目の場面（`docs/benchmarks/b5-overflow.md`）で前後を測る。比べた上流の形は次のとおりである。WinUI は `DynamicOverflowOrder` が正の項目を、値の小さい組から先にメニューへ移し、0 の項目は右の端から移す（`dxaml/xcp/dxaml/lib/CommandBar_Partial.cpp` 2853〜2918 行目の `FindMovablePrimaryCommands`、2928 行目からの `FindMovablePrimaryCommandsFromOrderSet`）。Avalonia 12.1.4 は値の小さい項目から残す（`CommandBar.cs` 714〜721 行目。値は `CommandBar/CommandBarButton.cs` 29〜30 行目）。Fluent v9 の `priority-overflow` は値の小さい項目から隠し、既定は 0 である（`priority-overflow/src/types.ts` 25〜28 行目）。3 つとも項目ごとの順を持つが、意味は 3 通りに分かれる。WinUI の形は 0 と正の値で規則が 2 つになり、Avalonia の形は Fluent v9 と逆の意味になるので採らない
- **キー（決定（7 巡目）。端と Tab の入る所は問い 3 と問い 3'a で決定）:** 帯は Tab で 1 回だけ止まり、左右キーで項目の間を動き、端では反対の端へ回る。Tab で入る所は、最後にフォーカスした項目（無ければ最初の使える項目）である。Fluent v9 の Toolbar（`react-toolbar/library/src/components/Toolbar/useToolbar.ts` 145〜149 行目の `circular: true`、`react-tabster/src/hooks/useArrowNavigationGroup.ts` 49 行目の `memorizeCurrent` の既定 true）と、同じ役 Toolbar の行 B1 の SegmentedButton の複数を選ぶ設定（行 B1 の問い 13）と同じで、端で止まる WinUI（`dxaml/xcp/dxaml/lib/CommandBar_Partial.cpp` 1175 行目）とは違う。行 B5 の BreadcrumbBar の左右と NavigationView の上下は、WinUI に合わせて端で回らない（`docs/design-decisions.md` の「Known inconsistency（PR #1262 のレビュー）」）。問い 3 を聞いた時、推奨はこの前例を引いていなかったので、前例を書いて聞き直し、オーナーが a（回る）を選んだ（問い 3'a）。b（止める）を採れば行 B5 とそろうが、同じ役 Toolbar の SegmentedButton と食い違う。a は役 Toolbar の部品の間でそろえる形で、行 B5 との違いは `docs/design-decisions.md`「メニューとツールバーの組の細部（行 B8）」の Known inconsistency に書いた。止まらない項目は行 B1 の `.TabStop(false)` にし、部品が矢印のハンドラで `Element.Focus()` を呼ぶ（行 B1 の SegmentedButton と同じ作り方。上の「ボタンの組」）。隠した項目、使えない項目、区切りは飛ばす。「その他」のボタンも矢印の並びの最後に入る
- **a11y（提案）:** 帯は役 Toolbar（`SemanticsRole.Toolbar`）で、Fluent v9 の Toolbar も `role: 'toolbar'` である（`react-toolbar/library/src/components/Toolbar/useToolbar.ts` 62 行目）。縦の帯は向きを持つ。ボタンは役 Button、トグルは Button と `Checkable`・`Checked`（行 B1 の ToggleButton と同じ）、区切りは役 Separator である。メニューに逃がした項目は、行 P02d のメニューの項目の役（MenuItem、トグルは MenuItemCheckBox）になる
- **実装の 3 つ目で決めた細部（提案）:**
  - **区切りの扱いは layout が持つ:** 主の項目の区切りは、Core の内部の印（`SetOverflowSeparator`）を付けた子にし、layout が隠す子を決める同じパスで、端に残った区切りと続いた区切りを隠す。区切りは幅を取るので、区切りを残すかどうかで収まる項目の数が変わる。Effect で後から隠すと、2 回目の layout が要り、帯の子が 1 フレーム古い形で出る（行 B5 の案 b と同じ欠点）。区切りの印は今は部品の中だけで使い、公開しない。区切りに付いた `OverflowKeep` の印は読まない（[Issue #1324 のコメント 7906157425](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7906157425)）
  - **副の項目がある帯の「その他」:** ボタンに `OverflowKeep` を付け、すべての主の項目が収まっても見せる。行 B5 の仕組みは、すべての項目が収まればボタンを隠していた。実装の 3 つ目で、`OverflowKeep` を付けたボタンは隠さず、すべてが収まるかを比べる幅にもボタンを入れるようにした（上の「Overflow の仕組み」）
  - **動作の項目の文脈:** 帯の動作の項目は、帯の外でフォーカスがあったノードを文脈にして `CanDispatch` と `Dispatch` を呼ぶ（§7「メニューの項目が動作を指す形」の「文脈のノード」。メニューの項目が開く前のフォーカスを文脈にするのと同じ）。帯の項目は押してもフォーカスを取らない（行 B1 の `KeepsFocusOnPress`）ので、文脈は押す前のフォーカスのままである。帯の中にフォーカスがある時は、帯へ入る前のノード（Core の `FocusManager` が持つ 1 つ前のフォーカス）を文脈にする。「その他」のメニューの項目も同じ文脈を使う
  - **キーマップ:** 文脈 `CommandBar` の `left`・`right` と、縦の帯の文脈 `VerticalCommandBar` の `up`・`down` に、`commandbar::Previous`・`commandbar::Next` を置く。「その他」のボタンは行 B1 の DropDownButton の文脈を使い、下キーは最初の項目、上キーは最後の項目にフォーカスを置いて開く
  - **a11y の役:** 帯は `HorizontalToolbar` か `VerticalToolbar`（役 Toolbar と向き）。トグルは行 B1 の ToggleButton と同じ役と `Checked` の疑似状態を持つ
  - **テーマの関数の形:** `Separator` は置き場所（`CommandBarPlace`）を受け、帯の線とメニューの区切りを作り分ける。`Panel` は項目の並び（`Element[]`）を受け、Theme.Fluent の `MenuList` をそのまま渡せる。`CommandBarPlace.FlyoutBar` は CommandBarFlyout（実装の 4 つ目）で足した
  - **Theme.Fluent の「その他」のメニュー:** キーの表示は出さない（行 B11 のキーの表記で足す）。トグルのアイコンの色（Fluent v9 の `iconSelected`、`colorNeutralForeground2BrandSelected`、`useToolbarToggleButtonStyles.styles.ts` 15〜17 行目）は写さない。アイコンはアプリが作る要素で、テーマが色を付ける口を持たない
- **費用（提案）:** 矢印で動くフレームの割り当ては 0。窓の大きさを変えて項目が隠れる・戻るフレームを、行 B5 の `docs/benchmarks/b5-overflow.md` の 20 項目の場面に CommandBar の項目を載せて測り、段ごとの時間を書く。問い 1 で項目ごとの順を持つので、順を持たない帯と持つ帯の両方を測る。実装の 3 つ目で測った（`docs/benchmarks/b8-commandbar.md`）。NativeAOT の Release で、20 項目の帯の隠す・戻すが毎フレーム起きる大きさの変更の layout は、CommandBar で 3.8〜6.0 µs、その後に状態を書く段は 0.6 µs、割り当ては 0 だった。優先の値を持つ箱は、並びの順に 1 回歩く箱より layout が約 1 µs 長い。CommandBar はすべての項目に状態を付けるので、優先の値の有無で費用は変わらない。右キーのフレームは 1.6〜1.7 µs で、割り当ては 0 である

**CommandBarFlyout（行 B7 の Flyout の上に作る。細部は実装の 4 つ目の PR #1489 の問い 1〜5 で決定と提案）**

PR #1489 の問い 1〜5 は、2026-12-20 にオーナーが決めた（[PR #1489 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1489#issuecomment-7888660345)）。答えはオーナーがセッションで選び、エージェントが書き起こしたものである。問い 3 は作者の推奨（`Transient` のまま切り替えない）を採らず、WinUI に合わせた。問い 3 の切り替えと問い 1 のあふれは、PR #1489 のマージの後、続きの PR（Follow-up to #1489）で入れた。その項は「問い N で決定」と書く。


- **形:** 主の項目を横に並べた帯と、副の項目を縦に並べた一覧を、行 B7 の Flyout の中に置く。WinUI の `CommandBarFlyout` と同じく、`Standard`（コンテキストメニューとして開く）では一覧を開いた形で出し、`Transient`（選択の近くに出す）では帯だけを出して一覧は閉じておく（`CommandBarFlyout/CommandBarFlyout.cpp` 173〜176・194〜197 行目）。`AlwaysExpanded` に当たる値（同 173〜176 行目）も持つ
- **キー（提案）:** 上下キーは帯と一覧を通して動き、端で回る。左右キーは帯の中だけを動き、端で止まる。問い 3 の a（CommandBar の帯は回る）と違うのは、上下が帯と一覧をまたいで回る輪になり、左右まで回すと帯の端から一覧へ移る上下の動きと区別できないからである。WinUI も上下だけを回す（`CommandBarFlyout/CommandBarFlyoutCommandBar.cpp` 1215〜1219 行目の `shouldLoop = isUp || isDown`）。一覧が閉じている時の Tab は一覧を開いて最初の項目へ移り（同 1172〜1188 行目）、Esc は Flyout を閉じる（同 1190〜1197 行目）
- **項目:** CommandBar と同じ `CommandBarItem` を受ける。副の項目に中身（`CommandBarContent`）は置けない
- **あふれ（問い 1 で決定）:** 帯は行 B5 の仕組みで、面が帯に与える幅に収まらない主の項目を隠し、下の一覧の先頭に出す。WinUI の帯の既定の style は `IsDynamicOverflowEnabled` が True で、幅は 440 までである（`CommandBarFlyout/CommandBarFlyout_themeresources.xaml` 640〜641 行目）。隠す順は CommandBar と同じで、`OverflowPriority` の小さい項目から、同じ値の中では末尾から 1 つずつ隠し、`OverflowKeep` の項目は隠さない。区切りの扱いも CommandBar と同じである（同じ値の中の順と区切りは [Issue #1324 の問い 2・3](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7905026486) で決定。末尾から隠すのは提案で、CommandBarFlyout は隠す端を選ぶ値を持たない）。一覧の中の順も CommandBar の「その他」のメニューと同じく、隠した主の項目を帯の順に並べ、区切りを 1 つ置き、副の項目を続ける。帯だけの中身の項目は一覧に出さない。Primitives は幅の上限を持たず、面を作るテーマの `Panel` が上限を付ける。Theme.Fluent は 440 にする（下の表）
- **細部（実装の 4 つ目で入れた。問い 1〜5 で決めた項の他は提案）:**
  - **開き方:** `AlwaysExpanded` は `Standard` として開き、「その他」のボタンを出さず、一覧は閉じない（`CommandBarFlyout.cpp` 173〜177 行目）。`Standard` は、主の項目があれば帯の最初の使える項目に、主の項目が 1 つも無ければ一覧の最初の使える項目にフォーカスを置く（`CommandBarFlyoutCommandBar.cpp` 32〜35 行目）。主の項目があってどれも使えない時は、帯の Tab の止まる所である「その他」に置く（提案。WinUI の `FocusCommand`（同 1380〜1414 行目）はどれにもフォーカスを置かず、Flyout に任せる）。`Transient` はフォーカスを動かさない
  - **一覧を開くと `Standard` へ切り替える（問い 3 で決定）:** `Transient` で開いた Flyout は、一覧を開いた時に `Standard` へ切り替わる。WinUI も一覧が開くと `ShowMode(Standard)` にする（`CommandBarFlyout.cpp` 345〜352 行目。利用者が中で操作すると分かったため）。切り替えた後は `Standard` の Flyout と同じく、外の押下を先へ渡さずに閉じ、閉じる時にフォーカスを戻す。一覧を閉じても `Transient` へは戻らず、次に開く時は `Transient` で開く。フォーカスは動かさない。このため Core に、開いている `Transient` の popup を `Standard` に変える口（`OverlayPopupHost.ShowStandard`、内部）を足した。中でフォーカスを持った時の `Transient` の範囲（§7.3）はそのまま `Standard` の範囲になり、フォーカスが外にあれば、今のフォーカスへ戻す範囲を足す。置き場所と動きは開いた時のものを使う
  - **閉じ方:** Flyout の popup にメニューの印を付け、一覧の項目を選ぶと `MenuItem` と同じく Flyout を閉じてから動く。帯の項目は閉じない。WinUI も副のボタンを押した時と副のトグルを切り替えた時だけ閉じる（`CommandBarFlyout.cpp` 398〜422 行目）
  - **一覧へ移った主の項目も閉じる（PR #1497 の問いで決定、[PR #1497 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1497#issuecomment-7897086723)）:** 帯からあふれて一覧へ移った主の項目も、選ぶと Flyout を閉じる。一覧の中では、どの項目もメニューの項目として扱い、CommandBar の「その他」のメニューとそろえる。WinUI はここが違う。閉じるハンドラを副の項目にだけ付けるので（同 398〜422 行目）、一覧へ移った主の項目を押しても閉じない
  - **動作の文脈:** 動作を指す項目は、開いた時にフォーカスのあったノードで使えるかを読み、そこで動作を送る（CommandBar の「その他」のメニューと同じ）。`Standard` はフォーカスを Flyout の中へ動かすので、開いた後のフォーカスでは読まない
  - **Tab の止まる所:** 帯（主の項目と「その他」）と一覧で 1 つずつ止まり、最後にフォーカスした項目に入る（WinUI の `EnsureTabStopUniqueness`、`CommandBarFlyoutCommandBar.cpp` 1420〜1466 行目）。Shift+Tab も一覧が閉じていれば一覧を開く（同 1172〜1188 行目は Tab と Shift+Tab を同じ枝で扱う）。一覧が開いていれば、Tab は Flyout の Tab の扱い（行 B7）に任せる
  - **上下キーの輪:** 帯の止まる所（主の項目があるときだけ）と一覧の項目を、この順に回る（同 1108〜1157 行目）。一覧が閉じていて一覧の項目に着いた時は一覧を開く。動けない時もキーを消費する（同 1285〜1289 行目）。一覧の中の Home と End は一覧の端へ動く（メニューと同じ）。使えない項目と区切りは飛ばす
  - **「その他」のボタン:** 一覧を開け閉めする（支援技術の Expand と Collapse でも）。帯の `OverflowButton` で、副の項目がある時は `OverflowKeep` を付けていつも見せ、副の項目が無い時は帯が項目を隠している間だけ見せる（問い 1 の決定に合わせた。CommandBar と同じ）。`AlwaysExpanded` の時は隠し、支援技術にも出さないので、一覧を閉じる手は無い。一覧を閉じる時にフォーカスが一覧の中にあれば、「その他」へ戻す
  - **支援技術:** Flyout のダイアログ（行 B7）の中に、帯を役 Toolbar、一覧を役 Menu、「その他」を展開できるボタン（開いている間は Expanded。支援技術の Expand と Collapse でも開け閉めする）として出す。CommandBar と同じ役である（問い 2 で決定）。WinUI は帯全体を Menu、ボタンを "menu item" として読ませる（`CommandBarFlyout/Strings/en-us/Resources.resw` 124〜130 行目）が、採らない。一覧の項目は位置と数を伝える（§4.4.1「メニューの項目とラジオボタン」）
  - **キーマップ:** 帯は CommandBar の文脈 `CommandBar`（左右で `commandbar::Previous`・`Next`。帯では端で止まる）、帯と一覧を包む列は文脈 `CommandBarFlyout`（`up`・`down` に `commandbarflyout::Previous`・`commandbarflyout::Next`）、一覧はメニューの文脈を使う
  - **TextCommandBarFlyout（問い 5 で決定）:** 文字の切り取り・コピー・貼り付けなどを持つ WinUI の `TextCommandBarFlyout` は、この行では作らない。行 B9（文字の入力の組）で、入力欄のコンテキストメニューとして作る。WinUI でも TextBox の標準のコンテキストメニューである
  - **費用:** 実装の 4 つ目で測った（`docs/benchmarks/b8-commandbar-flyout.md`）。NativeAOT の Release で、文字のボタン 1,000 個の窓の上に主 5・副 6 の項目の Fluent の Flyout を開くフレームは、Effect が中身を作る段が 97〜108 µs（`Transient` は 73〜80 µs）、layout が 111〜122 µs（同 38〜42 µs）、残りが 5 µs 以下で、開くフレームは popup のリストだけを作る。上下と左右のキーのフレームは 7〜8 µs、「その他」で一覧を開くフレームは 37〜41 µs で、どのフレームも割り当ては 0 である。問い 1 と問い 3 を入れた続きの PR で測り直すと、一覧が主の項目を隠した形で作る分、中身を作る段が 131〜150 µs（`Transient` は 100〜115 µs）になった。`Transient` で一覧を開いて `Standard` へ切り替えるフレームは 90〜102 µs で、切り替えを呼ばない版との差は 1 µs 未満だった。このフレームの 12,848 B は、その開き方で初めて見せる一覧の最初の layout の割り当てで、切り替えを呼ばない版も同じである
**メニューの項目の種類（形は問い 4 で決定。細部は提案）**

- KM2c が「チェックの付く項目は、部品の組の行で扱う」とした項目である（§7「メニューの項目が動作を指す形」の「API」）。チェックの項目、ラジオの項目、区切り、見出しを足す
- **チェックとラジオ（問い 4 で決定）:** Flutter の形にする。チェックは `Signal<bool>`、ラジオは組の値 `Signal<T>` と自分の値で受け（`material/menu_anchor.dart` 1345・1371・1541・1573 行目）、行 B2a の RadioGroup と同じく型で束ねる。項目ごとに `IsChecked` を持ちラジオを `GroupName` の文字で束ねる WinUI・Avalonia の形（`controls/dev/RadioMenuFlyoutItem/RadioMenuFlyoutItem.idl` 12〜13 行目、Avalonia の `MenuItem.cs` 78〜91 行目）と、メニューが名前ごとの値の一覧を持つ Fluent v9 の形（`react-menu/library/src/components/MenuList/MenuList.types.ts` 23・47 行目）は採らない。選ぶとメニューを閉じる（Flutter の `CheckboxMenuButton`・`RadioMenuButton` の `closeOnActivate` の既定は true、`material/menu_anchor.dart` 1363・1559 行目。Fluent v9 の `persistOnClick` の既定は false、`react-menu/library/src/components/MenuItem/MenuItem.types.ts` 53 行目）。役は MenuItemCheckBox と MenuItemRadio で、`Checked` を持つ。動作を指すチェックの項目は、zed の `toggleable_entry`（`crates/ui/src/components/context_menu.rs` 586 行目）と同じく、動作と「チェックが付いているか」を受ける。この形の欠点は、項目ごとの `IsChecked` を読み書きする形（WinUI と Avalonia）が書けないことで、アプリはチェックの値を項目でなく値のシグナルから読む
- **項目の位置と数（決定、2026-12-23、Issue #1623）:** メニューの項目は、種類によらず「何件中の何番目」を支援技術に伝える。数え方は §4.4.1「メニューの項目とラジオボタン」にある
- **区切りと見出し:** 区切りは役 Separator で、フォーカスを取らず、上下キーで止まらない。見出しは文字だけで、フォーカスを取らない。zed の `separator`・`header`（`context_menu.rs` 477・458 行目）、Fluent v9 の `MenuDivider`・`MenuGroupHeader`、WinUI の `MenuFlyoutSeparator` に当たる

**コマンドパレット（決定（12 巡目）。細部は問い 5〜8 と、実装の 5 つ目の設計の PR の問い 13-1〜13-10 で決定）**

- **並べる動作（決定（12 巡目）。外す口は問い 5 で決定）:** `ActionRegistry` に登録した動作を、名前ごとに引数の既定で 1 つ作り（`ActionRegistry.TryCreate`。この作り方は問い 13-6 で、[Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7948838544) で決定。引数を持つ動作は、既定の引数の 1 行だけ出る）、`CanDispatch(action, from)` で絞る。`from` は、パレットを開く前にフォーカスがあったノードである（§7「メニューの項目が動作を指す形」の「文脈のノード」）。zed も、開く前のフォーカスで受けられる動作（`window.available_actions`、`crates/gpui/src/window.rs` 6741 行目）を並べ、`CommandPaletteFilter` が隠すものを外す（`crates/command_palette/src/command_palette.rs` 113〜137 行目、`crates/command_palette_hooks/src/command_palette_hooks.rs` 55・69・79 行目）。XylemUI も zed の形にし、アプリが名前空間と型で隠す口を持ち、Core の `focus`・`popup`・`scroll` の名前空間は既定で隠す（問い 5 で決定）。Primitives の `palette` も既定で隠す（パレットの中でパレットを開き直す動作は要らない。[Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7947556132) で決定）。`shortcut_input` の動作は欄の文脈でしか `CanDispatch` が通らないので、パレットには出ない
  - **既定で隠す部品の動作（[#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7973405744) で決定）:** 部品を動かすだけの動作（`commandbar::Next`、`tree::` の開閉など）は、名前空間ごと既定ですべて隠す。Core と Primitives の名前空間のうち、既定で出すのは、コピーや元に戻すを含む `text` だけである。隠さないと、フォーカスのある部品の内部の動作が、アプリの動作に混ざって並ぶ。新しい部品の名前空間がどちらの組にも無ければ、テスト（`HiddenNamespaces_ByDefault_AreAllThatWorkAPart`）が落ちる。もっと隠すアプリは、既定の値に足した一覧を渡す。退けた案: `commandbar` と `commandbarflyout` だけを足す
- **並べる口（実装の 1 つ目、PR #1330 で入れた）:** `ActionRegistry.Names` を足した。名前を序数の順に並べた読むだけの一覧で、読むたびには割り当てない。名前の表はモジュール初期化子で全部が入り、部品を初めて作る時の登録（§7「使わない部品の動作を exe に入れない」）では変わらないので、作り直しはパレットを開くフレームに来ない。まだ作っていない部品の動作は `TryCreate` で作れず並ばないが、その部品のハンドラは経路に無いので、`CanDispatch` でも並ばない
- **題名（決定（12 巡目）。辞書から読む形は問い 6 で、属性の名前と人の読める形に落とすことは [Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7947556132) で決定）:** 行 LC3 の辞書から読み、無ければ動作の名前を人の読める形にする。動作の属性で辞書のメッセージを名指し（`[Action("editor::Save", TitleMessages = typeof(AppStrings), Title = nameof(AppStrings.SaveCommandTitle))]` の形）、生成器が名前から題名を引く表を作り、メッセージが無ければビルドの誤りにする。LC3 の辞書は実行時に鍵の文字で引く口を持たない（§4.11「メッセージの辞書」）ので、生成器が表を作る。パレット・メニュー・書き出し（問い 11）が同じ題名を読む。Core と Primitives の動作は題名の辞書を名指さず、人の読める形に落ちる。Core の動作は既定で隠すので、アプリが隠すのを外した時だけその形で出る（同じコメントで決定）。例えば `mail::MarkAsRead` は `mail: mark as read` になる。下の 3 つの細部は、2026-12-22 にオーナーが決めた（[PR #1561 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1561#issuecomment-7948746984)）
  - **人の読める形（決定。[書き直しの決定](https://github.com/YUKIKEDA/XylemUI/pull/1561#issuecomment-7949423038)）:** 語を小文字にし、語の間に空白を 1 つだけ置いた句にする。頭と終わりに空白は付かず、空の名前は空の文になる
    - `::` は、前の語に続くコロンと、その後の空白になる（`garden::Water` は `garden: water`）
    - 大文字は新しい語を始め、`_` も語を分ける（`WaterThePlants` と `water_the_plants` は `water the plants`）
    - 大文字が 2 字以上続く略語は、大文字のまま 1 語にする（`dimLED` は `dim LED`）。すぐ後に小文字が続けば、最後の大文字は次の語のものである（`LEDLamp` は `LED lamp`）。ただし、続く小文字が複数形の `s` 1 字だけなら、略語と合わせて 1 語にする（`OpenURLs` は `open URLs`）
    - 数字とほかの字は、今いる語に残り、語を始めない（`Row12Seeds` は `row12 seeds`）
  - **Core の口（決定）:** 生成器は、題名を名指した動作ごとに、登録の後で `ActionRegistry.Title(typeof(TAction), static () => AppStrings.Use().Get().SaveCommandTitle)` を書く（前は `Title<TAction>(…)`。総称でない形は Issue #1604。NativeAOT で動作ごとに型が増えないようにした）。`ActionRegistry.TitleOf(name)` がそれを呼び、無ければ人の読める形を返す。辞書の `Use()` は Scope の文脈からロケールの表を読むので、題名がメッセージの動作は、UI スレッドで、窓の Scope の中で読む。Effect の中で読めば、ロケールが変わった時に読み直される。Computed の中では、辞書の `Use()` と同じく例外になる（文脈は、Computed の計算の中では引けない）。パレットは開く時に 1 回だけ読む（下の「あいまい検索」）
  - **ビルドの誤りにする所（決定。XYLEM036 と、辞書が見つからない時の XYLEM034 は [PR #1561 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1561#issuecomment-7951478859)で決定。同じ単純名の辞書を探す順は提案）:** 同じアセンブリの辞書は、同じビルドの別の生成器が作るので、動作の表の生成器からは型が見えない（`typeof(AppStrings)` は解けない型として届き、`nameof` は書いた名前の文字を返す）。生成器はその名前を、そのアセンブリの `[assembly: Messages]` の宣言（名前空間の決め方は §4.11 と同じ）から引いて表に書き、メッセージの確かめはコンパイラに任せる。同じ単純名の辞書が 2 つ以上あれば、属性に書いた名前を、C# と同じ順（内側の名前空間から外へ、それぞれの場所で名前空間の中、別名、`using` の順。ファイルの場所では `global using` も含む）で探して 1 つに決める。別のアセンブリに同じ単純名の型があっても、このアセンブリの辞書の方が近ければ、そちらを読む。コンパイラも、辞書が生成された後はそちらを選ぶ。辞書に無いメッセージは、属性の `nameof` の所で CS0117 になり、差し込みを取るメッセージ（生成されるのはメソッド）は、表の中の読み取りで CS0428 になる。別のアセンブリの辞書は型が見えるので、生成器が自分で確かめる。誤りはどれも Error で、4 つある。XYLEM033（`TitleMessages` と `Title` の片方だけを書いた）、XYLEM034（`TitleMessages` が辞書でない。自分の型を返す `public static IReadOnlySignal<T> Use()` を持たないか、その名前の型も辞書も無い）、XYLEM035（`Title` が、その辞書の差し込みの無いメッセージでない）、XYLEM036（同じ単純名の辞書が 2 つ以上あり、書いた名前からは 1 つに決まらない）である。どれも動作は登録し、題名は人の読める形に落とす。退けた案は `docs/design-decisions.md` にある
- **あいまい検索（決定（12 巡目）。採点の形は問い 7 で決定）:** 自前で書き、1 打ごとの割り当てを 0 にする。採点は、zed v1.25.3 のパレットが使う nucleo の形にする（`command_palette.rs` 618〜627 行目、`crates/fuzzy_nucleo/Cargo.toml` 17 行目）。これは、12 巡目が退けた「nucleo のライブラリを使う」（`docs/design-decisions.md` の 12 巡目）とは別で、nucleo の採点の規則を XylemUI のコードに写し、ライブラリには頼らない。時間と割り当ては XylemUI のコードが決める。パレットの実装の PR（実装の 5 つ目）の最初に crates.io の版を固定して読み、規則を下に書いた。規則を書く変更は設計の更新なので、コードより先に設計の PR として出した（`design-docs.mdc` の「設計の PR が先」）。候補の配列と採点の作業の場所は開いた時に 1 回だけ作る（`docs/design-decisions.md` の 12 巡目）
  - **読んだ版（2026-12-22）:** nucleo-matcher 0.3.1（crates.io、zed v1.25.3 の `Cargo.lock` が固定する版。オーナーの許可は [Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7947456665)）を `.repos/nucleo-matcher-0.3.1-dl/` に置き、`src/score.rs`・`src/config.rs`・`src/chars.rs`・`src/fuzzy_optimal.rs`・`src/exact.rs`・`src/prefilter.rs`・`src/pattern.rs`・`src/lib.rs`・`src/matrix.rs` を読んだ。ライセンスは MPL-2.0 なので、コードと表は写さず、規則を自分の言葉で書く。大文字と小文字の対応と、文字の正規化の表は、nucleo のものを使わず、.NET か Unicode のデータから作る。zed の使い方（`crates/fuzzy_nucleo` と `command_palette.rs`）は、親のセッションが zed v1.25.3 のオブジェクトから読んだ事実である
  - **zed から読んだ規則とライセンス（決定。[Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7951478227)）:** 次の 4 つは、zed v1.25.3 の `crates/command_palette` と `crates/fuzzy_nucleo`（どちらも GPL-3.0-or-later）を読んで取った規則である: 問いの整え方、大文字と小文字の違う字ごとの 0.9、長さ 1 字ごとの 0.01、最近使った項目を先に出すこと。取ったのは振る舞いだけで、コードは写していない。採点のコード（`PaletteScoring.cs`）は、この設計だけを読んだ担当が書く
  - **問いの整え方（zed の `normalize_action_query`、`command_palette.rs` 56〜75 行目）:** 前後の空白を取り、`_` を空白にし、`:` の直後の `:` を落とし、空白の直後の空白を落とす。整えた問いを空白で語に分け、語ごとに候補を採点する。候補を出すのは、すべての語が合った時だけで、合わない語が 1 つでもあれば出さない。候補の点は、語の点の和である（`pattern.rs` の `Pattern::score`）。語の中の空白は、`\ ` と書けば語の一部になる（`pattern_atoms`）
  - **「字」の単位（作り手の選択）:** この「あいまい検索」の節の「字」は、すべて UTF-16 の 1 単位（.NET の `char`）である。加点、飛ばした字、長さ、合った字の位置を、同じ単位で数える。合った字の位置は、そのまま `string` の添字に使える。サロゲートの組の字（絵文字など）は 2 字と数え、どちらの半分も記号とみなす。結合文字も 1 字と数える。nucleo は書記素（grapheme）の最初の文字を 1 字とするので、結合文字や絵文字を含む題名では、点が nucleo と違うことがある
  - **事前の絞り込み（作り手の選択）:** zed の `CharBag`（採点の前に、合わない候補を大まかに外すもの）は写さない。語の字を候補の中に前から順に探せば、合わない候補はそこで落ちるので、別の仕組みは要らない
  - **照らす文字（問い 13-5、[Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7948838544) で決定）:** 候補ごとに 2 つの文字に照らす。画面に出す題名と、動作の名前の人の読める形（`editor: select all`。名前空間を含む）である。2 つの点の高い方を、その行の点にする。題名と人の読める形が同じ動作（辞書の題名を持たない動作）は、1 回だけ照らす。合った字を強調するのは、画面に出す題名の中だけで、題名が合わずに人の読める形だけが合った行は、強調しない。日本語の題名でも、IME を切り替えずに英語の名前で探せる。VS Code も、訳した題名と英語の題名の両方で探す（`commandsQuickAccess.ts` 94〜104 行目。親のセッションが読んだ）。zed は人の読める形だけに照らす（`command_palette.rs` 131・613〜617 行目）。zed には訳した題名が無い
  - **文字の種類:** 候補の各字を、下の 7 つに分ける。分けるのは、小文字にする前と正規化する前の、元の字である
    - ASCII の字: `a`〜`z` は小文字、`A`〜`Z` は大文字、`0`〜`9` は数字、空白・タブ・改行・改ページ・復帰は空白、`/`・`,`・`:`・`;`・`|` は区切り、ほか（制御文字を含む）は記号である
    - ASCII でない字: .NET の `char` の判定で、`IsLower` なら小文字、`IsUpper` なら大文字、`IsNumber` なら数字、`IsLetter` なら字（大文字と小文字の別の無い字。かな・漢字など）、`IsWhiteSpace` なら空白、ほかは記号である。`、` や `・` も記号で、区切りにはならない
  - **字の加点:** 候補の各字の加点は、その字の種類と、すぐ前の字の種類で決まる。問いにはよらないので、開いた時に 1 回だけ作れる。候補の最初の字は、空白の後の字とみなす

    | 前の字 | 小文字 | 大文字 | 字 | 数字 | 空白 | 区切り | 記号 |
    | --- | --- | --- | --- | --- | --- | --- | --- |
    | 空白、候補の頭 | 10 | 10 | 10 | 10 | 10 | 0 | 8 |
    | 区切り | 9 | 9 | 9 | 9 | 10 | 0 | 8 |
    | 記号 | 8 | 8 | 8 | 8 | 10 | 0 | 8 |
    | 小文字 | 0 | 5 | 0 | 5 | 10 | 0 | 8 |
    | 大文字、字 | 0 | 0 | 0 | 5 | 10 | 0 | 8 |
    | 数字 | 0 | 0 | 0 | 0 | 10 | 0 | 8 |

  - **語が合う条件:** 語の字が、候補の中に同じ順ですべて見つかれば合う。間に別の字があってもよい。語が候補より長ければ合わない
  - **道の点:** 語の字を候補の位置に順に当てたものを、道と呼ぶ。道の点は、語の字ごとに左から足す
    - 最初の字は、16 と、その位置の加点の 2 倍を得る。最初の字より前の字では、何も引かない
    - 次の字が、前に合った字のすぐ後にあれば「続いた字」である。続いた字は、16 と、下の「続きの加点」とその位置の加点の大きい方を得る
    - 次の字が離れていれば、間に飛ばした字の 1 つ目で 3、2 つ目からは 1 つごとに 1 を引く（g 字を飛ばすと g + 2）。引いた後の点が 0 より小さければ、0 にする。その後で、16 と、その位置の加点を得る
    - 最後に合った字より後の字では、何も引かない
    - 続きの加点は、道が持って進む値である。最初の字と離れた字では、その位置の加点（最初の字でも 2 倍にしない）になる。続いた字では、まず 4 より小さければ 4 に上げ、その位置の加点が 8 以上でそれより大きければ、その加点に上げる。5 の加点は、続きの加点を上げない。その字の点には使う
  - **どの道を取るか:** 語の点は、下の決め方で残った道の点である。語の字と候補の位置の組ごとに、その字をその位置に当てた道を 1 つだけ残す。残すのは、点の高い方である。続きの加点が大きくても、点の低い道は残さない。このため、すべての道を比べた時の最高点とは、まれに違う
    - 続いた道と離れた道の点が同じなら、離れた道を残す
    - 離れた道どうしで、飛ばした分を引いて 0 で止めた後の点が同じなら、前の字の位置が左の道を残す
    - 語の最後の字まで来たら、点のいちばん高い道を取る。同じ点なら、最後の字の位置が右の道を取る
    - 例: 問い `sa` を `editor: select all` に照らすと、`select` の `s`（空白の後で 10、2 倍で 20、計 36）と `all` の `a`（空白の後で 10、計 26）の道は、間の 6 字で 3+5=8 を引いて 54 である。同じ問いを `editor: save` に照らすと、`s`（36）と、続いた `a`（自分の加点 0、続きの加点 10 で 26）で 62 になり、長さの減点の前で `editor: save` が上に来る
  - **1 字の語:** 合う位置のうち、点（16 と加点の 2 倍）がいちばん高い所を取る。同じ点なら、左の位置を取る
  - **64 字を超える語:** 道を比べない。語の字を、前に合った字より後の最初の位置に順に当てた、1 つの道の点にする。点の足し方は同じである。合った字の位置は、語の最初の 64 字の分だけを返す（0.9 を掛ける数も、この 64 字で数える）
  - **大文字と小文字（zed の `CaseMatching::Ignore`）:** 比べる時は区別しない。問いに大文字があれば、合った字のうち大文字と小文字の違う字ごとに、点に 0.9 を掛ける（zed の `strings.rs` 254〜270 行目）。違うかどうかは、候補の元の字（小文字にする前で、正規化する前の字）と、問いの字で比べる。読み替えの表は小文字しか持たないので、正規化した後の字では大文字が分からないためである。対応は、.NET の `char.ToLowerInvariant` で作る。nucleo は Unicode の CaseFolding.txt の単純な対応を使うが、MPL-2.0 の表は写さず、.NET が持つ Unicode の対応を使う（作り手の選択。`InvariantGlobalization` でも、.NET 8 からは Unicode の対応で小文字にする）
  - **アクセントの正規化（zed の `Normalization::Smart`。表の作り方は [PR #1562 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1562#issuecomment-7949145773) で決定）:** 問いの語に、正規化で変わる字が 1 つも無ければ、候補の字を正規化して比べる（`ä` は `a` に合い、`cafe` は `café` に合う）。語に変わる字があれば、正規化しない（問いの `ä` は候補の `a` に合わない）。字ごとの結果は、開いた時に候補の文字ごとに 1 回だけ作り、1 打では作らない
    - **表:** `tools/UnicodeTableGen` が UCD 18.0.0 の `UnicodeData.txt` から作り、`src/XylemUI.Primitives/LatinLetters.g.cs` に書く。生成した表だけをコミットする。範囲は U+00C0〜U+02AF と U+1E00〜U+1EFF で、1 字 1 バイト、合わせて 752 バイトである。範囲は [#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7959097217) で決定した。ヨーロッパの言語とベトナム語の印の付いた字が入る 2 つの塊に絞った。値は、読み替える小文字の ASCII の英字か、読み替えない印の 0 である。`string.Normalize(NormalizationForm.FormD)` は、`InvariantGlobalization`（`Directory.Build.props`）の下では ASCII でない字を分けないので使えない。nucleo もラテン文字の表を持つが、写さない
    - **規則:** 正準分解をたどった最初の字が ASCII の英字なら、その字にする。そうでない字は、Unicode の名前が「LATIN、CAPITAL か SMALL、LETTER、英字 1 つ」の形で、その後に何も無いか、`WITH` と印の名前が続く時に、その英字にする。英字の前の `SHARP`・`DOTLESS`・`LONG` は読み飛ばす。名前で読み替えることは [PR #1562 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1562#issuecomment-7949795795) で決定した（`ø`→`o`・`ł`→`l`・`đ`→`d`・`ß`→`s`。`æ` や `œ` は読み替えない）
    - **合う字:** `é`・`ä`・`ç`・`ñ`・`ǖ`・`ẓ`・`ỹ` など（分解）と、`ø`→`o`・`ł`→`l`・`đ`→`d`・`ħ`→`h`・`ŧ`→`t`・`ß`→`s`・`ı`→`i`・`ſ`→`s`（名前）
    - **合わない字:** 合字と別の字（`æ`・`œ`・`þ`・`ð`・`ə`・`ɛ`・`ɔ`）は、読み替えない。範囲の外の字（ラテン文字拡張 C〜E、全角の英字、上付きと下付きの字）と、ラテン文字でない字も読み替えない。`ß` は 1 字の `s` なので、`strasse` は `straße` に合わず、`strase` が合う。分解した形で書いた文字（`e` と U+0301 の 2 字）は、`e` の字がそのまま合い、U+0301 は飛ばした字になる
  - **長さの減点（zed の `strings.rs` 283〜290 行目）:** 0.9 を掛けた後で、候補の長さに 0.01 を掛けて引く。点は小数（`double`）である
  - **作業の場所（作り手の選択）:** 作業の場所は、開いた時に 1 回だけ作り、打つたびに使い回す。大きさは、全候補の 2 つの文字（題名と人の読める形）のうち、いちばん長い文字の字の数 L と、問いの語の 64 字で決める。点の行は L 個、道を戻す印は L × 64 個である。L が 60 なら、道を戻す印は 3,840 バイトになる。語の上限を 64 字にするのは、このためである（nucleo は、候補と語の字の数の積が 100 × 1024 を超えるか、どちらかが 2,048 字を超えた時に、道を比べるのをやめる）。打つたびに作業の場所を作り直すと、1 打の割り当てが 0 でなくなるので採らない
  - **並べ方（zed の `command_palette.rs` 606〜640 行目と 92〜97・208〜224 行目）:**
    - 問いが空（空白だけを含む）なら、使った項目を `Recent` の順に先に並べ、残りを題名の順に並べる
    - 問いがあれば、合った項目を点の高い順に並べ、その後で、使った項目を `Recent` の順に前へ出す（並べ方の安定なソート）。使った項目は、点がどれほど低くても、使っていない項目より前に出る
    - zed は 10,000 件で切る。パレットは切らない（作り手の選択。候補の配列は開いた時に全部の分を作るので、切っても 1 打の仕事は減らない）
    - 同じ点の項目は、題名の順（Ordinal）に並べる（問い 13-2、同じコメントで決定）。zed は名前の順の逆（後の名前が先）に並べる。`Ord`（92〜97 行目）が点と候補の番号を比べ、並びを逆にするためで、意図した順ではないと読める。例: 問い `ed` で `editor: copy` と `editor: undo` は同じ点になり、XylemUI は copy が先、zed は undo が先である
  - **長さの数え方（問い 13-1、[Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7948838544) で決定）:** 長さの減点は、UTF-16 の長さ（.NET の `string.Length`）で数える。zed は UTF-8 のバイト数で数えるので、かなと漢字は 1 字が 3 になる。題名「ファイルを保存」（7 字）は 0.07 を引かれ、zed の数え方なら 0.21 である
  - **1 字の問いの癖（問い 13-4、同じコメントで決定）:** 写さない。nucleo は、1 字の問いを ASCII でない字を含む候補に照らす道（`exact.rs` 185〜214 行目）で、前の字の種類を、合った字の所でしか読み直さない。このため、`ça a` に `a` を照らすと、2 つ目の `a`（空白の後で加点 10、計 36）の加点を 0 として 16 点にする。ASCII だけの `ca a` は 36 点である。XylemUI は、どの候補も上の規則で採点する
- **最近使った項目（部品が持つことと保存をアプリに任せることは 12 巡目、並べ方は問い 8、受け渡しと上限は [Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7947556132) の問い 2 で決定）:** 部品が一覧を持ち、保存はアプリに任せる。最後に使った順に上へ出す。アプリは、前に使った動作の名前を新しい順に `Recent` で渡し、動作を選んだ時に `OnUsed` で名前を受け取って保存する。部品は、選んだ動作を一覧の先頭へ移し、`MaxRecent`（既定は 30、アプリが変えられる）を超えた古いものを落とす。`Recent` を読むのは、部品を作った時の 1 回で、`MaxRecent` は 0 も受ける（0 なら、使った動作を先に出さない。負の値は例外）。どちらも [#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7959097217) で決定した。zed も使った時刻を先に比べる（`command_palette.rs` 218〜222 行目の `CommandUsage`）。問いがある時の並べ方は、上の「並べ方」のとおりである
- **行に渡す値（[Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7949304971) で決定。`Matches` の約束は [#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7959097217) で決定）:** 行の見た目を作る `Row` は、題名、動作、キー、合った字の位置、選んでいるかを、値ごとのシグナルで受け取る。`Row` は、動作ごとではなく、一覧に見えている行ごとに 1 回だけ走る。打つ時とスクロールの時は、行を使い回し、シグナルの値だけを書き換える。1 行の値はまとめて（バッチで）書くので、新しい題名と前の位置が一緒に見えることはない。zed の `render_match` も、合った字の位置を行の見た目に渡す（`command_palette.rs` 764〜792 行目）
  - `Matches` は、行ごとに 1 つの読むだけの一覧で、部品がその中身を書き換える。1 打の割り当てを 0 にするためである。位置が変わった時は、同じ一覧でも必ず知らせる（比べ方が「常に違う」のシグナル）ので、題名が同じで位置だけが変わっても、強調は追いつく。次の 1 打の後まで位置を持つアプリは、写しを取る
  - 問いが空の時と、題名が合わずに人の読める形だけが合った時は、`Matches` は空である
- **開き方と閉じ方（既定のキーを持たないことは [Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7947556132) で決定。ほかは問い 13-7 で、[Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7948838544) で決定）:** 行 B7 の Dialog（モーダル）の上に、検索の欄と、行 B4 の仮想化した一覧を置く。zed もモーダルで開く（`command_palette.rs` 108〜110 行目の `toggle_modal`）。開く動作 `palette::Toggle` を Primitives が登録し、既定のキーは持たない（アプリが `ctrl-shift-p` などに割り当てる）。選ぶと、閉じ、開く前のフォーカスへ戻してから動作を配る（`command_palette.rs` 759〜761 行目。§13.1 の `MenuItem` と同じ順）。Esc と外の押下で閉じる
- **欄と一覧のキーと a11y（問い 13-8・13-9 で、[Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7948838544) で決定）:** 一覧はポップアップでなくダイアログの中に置くが、キーと a11y は行 PP1 の「候補の一覧」と同じ規則にする。フォーカスは欄に残し、上下キーで選んでいる行を動かし、Enter で選ぶ。欄から一覧への controls と、選んでいる行への active-descendant を持つ。欄は役 ComboBox（`Expanded`）、一覧は役 ListBox、行は ListBoxItem で、名前は題名、キーの表示は行 B11 のキーの表記の a11y の文字を説明に入れる。欄の文字が空の時の文言（`commandPaletteHint`）を行 LC4 の辞書に足す。合う動作が無い時の文言は、今ある `noResultsFound` を使う（下の 13-9）。zed の文は "Execute a command..."（`command_palette.rs` 523〜525 行目）である
- **測ること（決定（12 巡目）。行 B8 の残っていることの 2）:** 500 個の動作で（候補の文字は 2 つずつで、1 打は 500 × 2 の文字に照らす。上の「照らす文字」）、パレットを開くフレームの時間と割り当て、1 打のフレームの時間と割り当て（1 打は 0）。NativeAOT の Release で測り、`docs/benchmarks/b8-command-palette.md` に書いた。1 打の割り当ては、文字の欄だけの時と同じで、パレットの分は 0 である

**コマンドパレットの細部（実装の 5 つ目の設計の PR。問い 13-6〜13-10 は [Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7948838544) で決定。作り手の選択と書いたものは、理由を添えて作り手が決めた）**

- **13-6 並べる動作の作り方（決定）:** 名前ごとに `ActionRegistry.TryCreate(name)` で引数の既定のまま 1 つ作り、`CanDispatch(action, from)` で絞る。引数を持つ動作（`editor::MoveLines` の `Count` など）は、既定の引数の 1 行だけ出る。zed も、開く前のフォーカスで受けられる動作を既定の値で並べる（`crates/gpui/src/window.rs` 6741 行目の `available_actions`）。退けた案: (a) 引数を持つ動作を出さない、(b) アプリが並べる動作の実体を渡す
- **13-7 開き方と閉じ方（決定）:**
  - 行 B7 の Dialog（モーダル）で開く。面の上の端を窓の上の端から 80 px に置き、横は中央である。zed も上寄せで、`crates/workspace/src/modal_layer.rs` 317 行目の `top_20()`（親のセッションが読んだ）である。窓が低くて面の下の端が窓から出る時は、一覧の高さを縮めて、面の下の端を窓の中に収める。退けた案: ほかのダイアログと同じ中央
  - 行を選ぶと、閉じ、開く前のフォーカスへ戻してから、動作を配る（zed の 759〜762 行目と同じ順。§13.1 の `MenuItem` とも同じ）。動作は開く前のフォーカスのノードが受ける。退けた案: 配ってから閉じる（動作がダイアログの中のノードから配られ、`CanDispatch` で絞った相手と違うノードが受けることがある）
  - Esc、外の押下、`palette::Toggle` で閉じ、フォーカスを開く前の所へ戻す。動作は配らない（作り手の選択。Dialog の閉じ方と同じで、選ばずに閉じたのだから配らない）
  - `palette::Toggle` は、`Primitive.CommandPalette` が窓の根で受ける（[#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7959097217) で決定）。フォーカスが窓のどこにあっても開き、アプリはキーを割り当てるだけでよい。同じキーを使う部品が窓の中にあれば、その部品が先に受け取る。ただし、下の 2 つの場合はパレットが先に受け取る（[#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7959243193) で決定。今のキーマップの仕組みは変えない。退けた案: キーマップの規則を変えて、いつも部品を先にする）。部品を先にするため、割り当てには最も浅い条件 `Window` を付ける（`keymap.Bind("ctrl-shift-p", new CommandPaletteActions.Toggle(), "Window")`）。パレットが先になるのは、1 つはアプリが条件を付けずに割り当てた時で、条件の無い行は最も深いものとして扱われ、部品の行に勝つ（§7「ショートカットと動作」）。もう 1 つは部品がキーマップの行ではなくキーのハンドラで受けている時で、キーマップはキーのハンドラより先に試す。開いている間も、ダイアログの中のフォーカスから窓の根まで動作が届くので、同じキーで閉じる
  - 文字があっても、Esc は 1 回でパレットを閉じる（[#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7955887096) で決定。退けた案: 先に文字を消す）。このため欄は、消すボタンも Esc で消す働きも持たない `TextField` である。Fluent の虫眼鏡などの見た目は `Field` で付ける
  - 面を押しても、フォーカスは欄に残る（[#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7959097217) で決定）。行を選ぶ前に、続けて打てる
  - 開いている間にロケールが変わると、題名、キーの表記、欄の文を読み直す。打った文字は残し、候補を並べ直して、先頭の行を選ぶ（[#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7955887096) で決定。退けた案: 文字を消す、パレットを閉じる）。題名を読むのは、開いた時とロケールが変わった時だけで、1 打では読まない
- **13-8 欄と一覧のキーと a11y（決定）:**
  - 行 PP1 の「候補の一覧」と同じ規則にする。フォーカスは欄に残す。上下キー、Ctrl+Home、Ctrl+End、PageUp、PageDown で選んでいる行を動かし、端で止まる。zed のピッカーは端で反対の端へ回る（`crates/picker/src/picker.rs` 923・950 行目。親のセッションが読んだ）が、XylemUI の候補の一覧と同じく止める。Enter で選ぶ。選んでいる行は、開いた時と問いが変わった時に先頭へ戻る
  - 欄は役 ComboBox で、`Expanded`、一覧への controls、選んでいる行への active-descendant を持つ。一覧は役 ListBox、行は ListBoxItem で、名前は題名、説明はキーの表記の a11y の文字（行 B11）である。行は検索の後に残った動作の中の位置を、一覧はその数を持つ（§4.4.1「深さ・位置・数」）。例: NVDA は「Save file, Ctrl+S」と読む
  - ダイアログの名前は、欄が空の時の文（`commandPaletteHint`）である（[#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7973368300) で決定。退けた案: ほかの題の無いダイアログと同じ「ダイアログ」）。AccessKit は、active-descendant のある欄にフォーカスが来ると、選んでいる行のフォーカスとして知らせる（`accesskit_consumer/src/tree.rs` 538〜541 行目）。欄の名前は開いた時に読まれないので、ダイアログの名前で何の画面かを伝える
  - 支援技術の Collapse はパレットを閉じる（[#1582 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1582#issuecomment-7955887096) で決定。退けた案: 何もしない）。一覧だけを閉じる形は無い。合う動作が無い間は、`Expanded` は false である
  - 退けた案: フォーカスを一覧へ移し、一覧の中で上下に動かす（打つには欄へ戻る必要がある）
- **13-9 文言（決定）:** 欄の文字が空の時の文は、行 LC4 の辞書に足す `commandPaletteHint`（"Type a command" /「コマンドを入力」）で、アプリが変えられる。合う動作が無い時の文は、新しい文を足さず、今ある `noResultsFound`（"No results found"、`primitives_*.arb`。`PropertyGrid.cs` 210 行目が使う）を使う。退けた案: zed と同じ "Execute a command..."（`command_palette.rs` 523〜525 行目）、合う動作が無い時の専用の文 `commandPaletteNoMatches`
- **13-10 テーマ（幅、欄の形、合った字の太さ、欄に「×」を置かないことは決定。ほかの行は提案（オーナーの確認待ち））:** Fluent v9 にパレットの部品は無いので、ほかの部品で使った Fluent 2 のトークンから組む。入口は `Fluent.CommandPalette(Signal<bool> isOpen, CommandPaletteOptions? options = null)` である。中身は Primitive の `CommandPalette` と同じで、アプリが渡した `Row`・`Field`・`Panel`・`Motion` は、そちらを使う（`Fluent.CandidateList` と同じ形）。1 行の区切りは、アプリの `Field` の時も置く。下の「出所」の行番号は fluentui `f9720c35` のもの

  | 部分 | 値 | 出所 |
  | --- | --- | --- |
  | 面 | 幅 600（窓の幅が 480 以下では窓の幅）、背景 `colorNeutralBackground1`、枠 1 px `colorTransparentStroke`、角 `borderRadiusXLarge`、影 `shadow64` | 幅は決定。ほかは Dialog の面（上の「ダイアログの組」の Fluent の表、`useDialogSurfaceStyles.styles.ts` 32・39・46〜49 行目） |
  | 面の余白 | 上下 `spacingVerticalS`、左右 `spacingHorizontalS` | 一覧の箱の余白（`spacingVerticalXS`）を、面の角 `borderRadiusXLarge` に合わせて広げた |
  | 欄 | `Fluent.SearchField` の Medium（高さ 32、虫眼鏡 20、左の余白 8）、見た目は `InputAppearance.Underline`。文字を消す「×」は置かない | 決定。上の「文字の入力の組」の (C)。「×」を置かないことは [Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7956349283) で決定（退けた案: 「×」を付ける） |
  | 欄と一覧の区切り | 1 px の `colorNeutralStroke2`、上下に `spacingVerticalS` | Fluent v9 の Divider の線の色と太さ（`useDividerStyles.styles.ts` 92〜101 行目） |
  | 一覧の高さ | 最大 374。行が少なければ縮む。窓が低い時は上の 13-7 のとおり縮む | `Fluent.CandidateList` と同じ（上の (E)） |
  | 行 | Option の値: 余白 `spacingVerticalSNudge`・`spacingHorizontalS`、文字 body1、角 `borderRadiusMedium`、指した行の地 `colorNeutralBackground1Hover`、選んでいる行の輪は上の (A) | `Option/useOptionStyles.styles.ts` |
  | 題名 | 1 行。行の幅に入らない分は、キーの表記の手前で切る（「…」で切る機能は行 T17） | 行はどれも同じ高さなので、折り返さない |
  | 題名の合った字 | body1Strong の太さ（600）だけ。色は変えない | [Issue #1324 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7956349283) で決定（退けた案: 色を変える、太くして色も変える）。Fluent v9 の候補の一覧に、合った字の手本は無い |
  | キーの表記 | 行の右の端、文字 caption1、行の高さ `lineHeightBase300`、左右 `2px`、色 `colorNeutralForeground3`、ポインタが載ると `colorNeutralForeground3Hover`。ハイコントラストでは、行のどこを指しても、押しても、この色になる。箱で囲まない文字である | Fluent v9 の MenuItem の `secondaryContent`（`useMenuItemStyles.styles.ts` 96〜108 行目、ハイコントラストは 71〜82 行目） |
  | 合う動作が無い時 | 文字 body1、色 `colorNeutralForeground3`、余白 `spacingVerticalM`・`spacingHorizontalM` | PropertyGrid の同じ文と同じ色 |
  | 開く動きと背景 | Dialog と同じ。窓の幅が 480 より広い時は、左右と下に 24 を空ける | 上の「ダイアログの組」 |

**ショートカットの入力（決定（12 巡目）。行 K3 の後）**

- **作り方（決定（12 巡目））:** 行 K3 の「捕まえる」モードの上に作る。モードの間は、キーマップ、アクセスキー、Alt のメニューバーを飛ばし、キーの事象を欄が受ける（行 K3 の文。形は §7「キーを生で受けるモード」）。Tab、Alt+F4、Alt+Space も記録する（[行 K3 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1637#issuecomment-7977866013)）
- **終わり方（決定（12 巡目）。zed に合わせる）:** 記録は、止める動作とフォーカスが離れた時に止める。止めるキーは、Esc を続けて 3 回である。時間の制限は無い（[行 K3 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1637#issuecomment-7977866013)。zed の `escape escape escape` と同じキー、下の `default-windows.json`）。モードの間はキーマップを引かないので、キーマップの行にはせず、Core が数える（§7「キーを生で受けるモード」）。動作の名前 `shortcut_input::StopRecording` は提案で、欄の中の止めるボタンなどが頼む。zed v1.25.3 の `KeystrokeInput` も、止める動作（`assets/keymaps/default-windows.json` 1456〜1461 行目）とフォーカスが離れた時（`crates/keymap_editor/src/ui_components/keystroke_input.rs` 352〜358 行目）に止める。300 ms のタイマー（同 24〜25 行目）は、止めるキーの途中まで打った並びを忘れるだけで、記録を止めない（行 B8 の文。12 巡目の問いの「タイマーと明示の停止」は、この読み方に直した）
- **止めるための Esc は、記録に残さない（提案）:** 1 回目と 2 回目の Esc は、普通のキーとして記録に出る（記録が 3 つある時は出ない。下の「長さと、いっぱいの時のキー」）。続けて 3 回目を押すと、欄は、続けて押した Esc の 1 回目より前の長さまで記録を戻して終わる。`ctrl-k` の後に Esc を 3 回押せば、`ctrl-k` だけが残る。Esc を 3 回押しただけなら、記録は空になる
  - Esc 1 回か 2 回の割り当ても記録できる。押した後に、ほかの所を押すか、止めるボタンを押すか、Alt+Tab でほかの窓へ移ると、Esc を残したまま終わる。キーボードだけで、窓を離れずに残すには、Esc、Shift、Esc を 3 回、の順に押す。Shift は Esc の数え方を 0 に戻し、記録には何も足さないので、初めの Esc だけが残る（記録が 3 つある時は、Esc は入らない）。画面の文は「Esc を 3 回押すと終わります」のままにし、この手順は部品の文書に書く。時間で見分ける形は、ゆっくり押す利用者の止める Esc が記録に残るので採らない
- **始める・消す（提案）:** zed と同じく、欄の文脈で Enter が記録を始める動作（`shortcut_input::StartRecording`）、Delete が記録を消す動作（`shortcut_input::ClearKeystrokes`）である（`default-windows.json` 1456〜1461 行目）
- **マウスでの始め方とボタン（[決定](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7982850165)）:** 欄をクリックすると、フォーカスが来て記録が始まる。右端のボタンは、状態に応じて 1 つだけ出す。記録中は「止める」、記録していなくてキーが入っている時は「消す」で、空の時は無い。ボタンを押しても記録は始まらない。PowerToys も 1 回のクリックで記録のダイアログを開く。zed は記録のボタンを別に持つ。ボタンをいつも 2 つ並べる形は、クリックが 1 回増え、欄も狭くなるので採らない
- **公開の形（作り手の選択。Primitives の部品の「値の Signal と options」の形）:** `Primitive.ShortcutInput(Signal<IReadOnlyList<Keystroke>> value, ShortcutInputOptions? options)`。`Fluent.ShortcutInput` は、これに `InputAppearance` と `InputSize` を足す
  - `value` には、キーを 1 つ記録するごとに書く。終わりを待つアプリは `ShortcutInputOptions.OnRecorded` を使う。記録が終わるごとに 1 回、その時のキーを渡す
  - `ShortcutInputOptions` は `MaxKeystrokes`（既定は 3）・`Look`・`StopContent`・`ClearContent`・`Button`・`OnRecorded` を持つ。`Look` には `ShortcutInputView`（キー、押している修飾キー、記録中かどうか）を渡す
- **記号のキー（提案（オーナーの確認待ち））:** 記号のキー（`Oem…`）は、キーマップが比べる文字（§7「照合」）で記録する。Ctrl+/ は `ctrl-/` になる。文字を打たない記号のキーと、ほかのキー（文字、数字、F キー、Enter、テンキーなど）は、キーとして記録する。記録した組は、どれも `Keystroke.Parse` で同じ組に読み戻せる。読み戻せないもの（OS が名前を付けず、文字も打たないキー）は、記録しない
- **修飾キーだけの押下（[行 K3 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1637#issuecomment-7978025528)）:** 記録しない。Alt や Ctrl を押している間だけ、それを欄に見せ、ほかのキーを押さずに離すと消す。今のキーマップは修飾キーだけの割り当てを持てないので（`src/XylemUI.Core/Input/WindowInput.Keymap.cs` 46 行目）、欄に残るのは、割り当てられる組だけになる。PowerToys も離した修飾キーを消し（v0.103.3551 の `ShortcutControl.xaml.cs` 410〜466 行目）、Flutter の `SingleActivator` も修飾キーを引き金に取らない（3.47.8 の `packages/flutter/lib/src/widgets/shortcuts.dart` 466〜479 行目）
- **長さと、いっぱいの時のキー（3 つまでは[Issue #1595 のコメント 7994938836](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)で決定。4 つ目のキーの扱いは決定）:** 記録するキーは 3 つまでにする。zed の `KEYSTROKE_COUNT_MAX` も 3 である（`keystroke_input.rs` 71 行目）。§7 の「続けて押す形」は長さを決めていないので、ここで部品の上限として書く。「キー」は、修飾キー以外のキーの Down を、押していた修飾キーと合わせて 1 つと数える。押したままの繰り返しは数えず、記録もしない
  - **始めた時:** 記録を空にしてから始める（zed も同じ、`keystroke_input.rs` 385〜393 行目）。前の割り当ての続きには足さない
  - **3 つより少ない時:** 押したキーを後ろに足す。Esc も同じである
  - **3 つある時の、Esc でないキー（[決定](https://github.com/YUKIKEDA/XylemUI/pull/1639#issuecomment-7979979260)）:** 記録を空にし、そのキーを 1 つ目にして始め直す。打ち間違えた利用者は、止めずにそのまま打ち直せる。VS Code 1.151.1 も、上限（2 つ）の時は空にしてからそのキーを足す（`src/vs/workbench/contrib/preferences/browser/keybindingWidgets.ts` 121〜124 行目）。PowerToys は 1 つだけを持ち、次の組が前の組に替わる（v0.103.3551 の `ShortcutControl.xaml.cs` 463・537〜545 行目）。zed は空にするだけで、そのキーは足さない（`keystroke_input.rs` 322〜325 行目）。押したキーが出ず、もう 1 回押すことになるので採らない
  - **3 つある時の Esc（修飾キー無し）:** 記録も表示も変えない。Core の数には入る。いっぱいの時の Esc は、止める 3 回の 1 回目であることが多い。ここで始め直すと、止める途中で 3 つのキーが画面から消える。zed も、いっぱいの時の止めるキーは記録を変えない（同 315〜320 行目）。Esc から始まる割り当てに打ち直すには、記録を始め直す
  - **3 回目の Esc:** 続けて押した Esc の 1 回目より前の記録に戻して終わる。前の 3 つは失われない
  - **2 回の Esc の後に、ほかのキーを押した時:** Core は 0 から数え直す。記録に入った Esc は普通のキーとして残り、押したキーに上の決まりを使う
  - **3 つある時に、修飾キーだけを押した時:** 表示を変えない。3 つより少ない時だけ、押している修飾キーを後ろに見せる

  | 前の記録 | 押したキー | 結果 |
  | --- | --- | --- |
  | 空 | Esc、Esc、A | `escape escape a` |
  | `x` | Esc、Esc、A | `a`（2 回目の Esc で 3 つになり、A で始め直す） |
  | `x y` | Esc、Esc、Esc | `x y` で終わる（1 回目の Esc は記録に出て、2 回目は出ず、3 回目で戻る） |
  | `x y z` | Esc、Esc、Esc | `x y z` のまま終わる |
  | `x y z` | Esc、Esc、A | `a` |
  | `x y z` | A | `a` |
- **表示（決定（行 B11 の問い 17））:** 記録したキーは行 B11 のキーの表記で見せる。空の時の文言（`shortcutInputHint`）と、終わり方の案内（`shortcutInputRecording`）と、ボタンの名前（`shortcutInputStopLabel`・`shortcutInputClearLabel`）を行 LC4 の辞書に足す（提案）
- **終わり方の案内の場所（[決定](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7982850165)）:** 「記録中。Esc を 3 回押すと終わります」を、記録中だけ、箱のすぐ下に小さな面で浮かせて出す。記録中は Tab で欄を出られないので、狭い欄でも全文が読める必要がある（WCAG 2.2 の 2.1.2）。箱の中に出すと、幅 428 でも 2 行に折り返し、箱の高さが 32 から 42 に伸びたので採らない
  - `Transient` のポップアップ（§7.3）で、フォーカスもポインタも取らない。スクロールすると欄に付いて動き、記録が終わるまで閉じない。下に場所が無ければ上に出る（提案）
- **Fluent の値（決定、[PR #1679 のコメント 7996960133](https://github.com/YUKIKEDA/XylemUI/pull/1679#issuecomment-7996960133)）:** Fluent v9 と WinUI に、この部品は無い。箱と右端のボタンは、検索の欄と同じにする（高さは 24・32・40）。記録したキーと押している修飾キーは、`Fluent.Keys` の箱で並べる。止めるボタンのアイコンは RecordStop、消すボタンは Dismiss である。案内の面はツールチップの板（`TooltipBoard`、`caption1`）で、箱との間は 4 である
- **a11y（提案）:** 役 Edit で、値は記録したキーの `ToDisplayString` の文字である。記録中は `Busy` でなく、名前の後ろの説明に、記録中であることと、Esc を 3 回押すと終わることを入れる。後の方は画面にも出す（[行 K3 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1637#issuecomment-7977866013)）

**絵文字の選択（決定（12 巡目）。行 P02e2 の後）**

- **データ（決定（12 巡目））:** Unicode の `emoji-test.txt`（一覧と組）と、行 LC4 の言語の CLDR の注記（検索の名前）を同梱する。版と SHA-256 は `vendor/versions.lock` に書く（§9 の他のデータと同じ。提案）
- **格子（決定（12 巡目））:** 行 P02e2 のタイルの仮想化の上に作る
- **英語の注記でも探す（問い 9 で決定）:** 今の言語の注記と英語の注記の両方で探す。GTK 4.18.6 も同じである（`gtk/gtkemojichooser.c` 911〜917 行目）。英語は行 LC4 の言語に入っているので、同梱するデータは増えない
- **肌の色（問い 10 で決定）:** 肌の色を持つ絵文字ごとに、5 つの違いを小さな一覧で出す。GTK と同じである（`gtkemojichooser.c` 497〜531 行目）。キーでは、アプリケーションキーと Shift+F10 で開く（提案）
- **最近使った項目（提案）:** コマンドパレットと同じく、部品が持ち、保存はアプリに任せる。数の既定は 21 で、GTK の `MAX_RECENT`（`7*3`、`gtkemojichooser.c` 330 行目）と同じである
- **測ること（決定（12 巡目）。行 B8 の残っていることの 3）:** データを入れる前と後の NativeAOT の実行ファイルの大きさを、§0 の「Dependency Decision Matrix」の行に書く。測るのは、絵文字の選択の実装の PR の最初である

**macOS へ書き出せる項目の形（決定（行 B8 の文）。形は問い 11 で決定）**

- この行は、メニューの項目の形（動作・題名・キー）を書き出せるように保ち、書き出しそのものは行 P06 で入れる。今の `MenuItem(IAction, Func<Computed<KeyBinding?>, Element>)` と `MenuBarItem(Element, Func<Element>)` は題名を要素として受けるので、そのままでは OS のメニューに書き出せない
- zed は、アプリのメニューバーをデータ（`Menu`・`MenuItem`、`crates/gpui/src/platform/app_menu.rs` 4〜12・76〜107 行目）で持ち、macOS では OS へ渡し、Windows と Linux では同じデータから窓の中のメニューを作る（`crates/title_bar/src/application_menu.rs` 55・126〜147 行目）。Flutter は `PlatformMenuBar`（`widgets/platform_menu_bar.dart` 453 行目）、Avalonia は `NativeMenu`（`Avalonia.Controls/NativeMenu.cs` 10 行目）を、窓の中のメニューとは別の型で持つ
- **決定（問い 11）:** zed の形にする。アプリのメニューバーをデータ（題名・動作・キー・チェック・区切り・サブメニュー）で書き、Windows では同じデータから窓の中の `MenuBar` を作り、行 P06 で macOS へ書き出す。題名は問い 6 の辞書から読む。データの型の名前と形は、実装の 6 つ目の PR で書く（提案）

**アプリのメニューのデータ（実装の 6 つ目の PR、Issue #1324。名前と形は提案（オーナーの確認待ち））**

問い 11 の形の細部である。同じデータを使う所は 3 つある。窓の中の `MenuBar`（この行）、トレイの OS のメニュー（行 D6、§6.0.3「トレイ」の `TrayIconOptions.Menu`。そこでは仮の名前 `AppMenuItem` で書いている）、macOS の OS のメニューバー（行 P06）である。

```csharp
// XylemUI（Core）。トレイを出す XylemUI.Desktop は XylemUI.Primitives を参照しないので、型は Core に置く（提案）
// record にする。コマンドバーのデータ（CommandBarItem、§13.1「CommandBar」）と同じく、コンストラクターを自分で書く形にする。
// positional record（record AppMenuAction(IAction action)）にはしない。その形では、コンストラクターの引数が、そのまま
// 公開の property（action）になる。公開の property は、下に書いた Action・Title などだけである
public abstract record AppMenuItem;                                  // 提案（オーナーの確認待ち）

public sealed record AppMenuAction : AppMenuItem                     // 提案（オーナーの確認待ち）
{
    public AppMenuAction(IAction action);
    public IAction Action { get; }
    public Func<string>? Title { get; init; }                        // null なら ActionRegistry.TitleOf（パレットと同じ題名）
    public IReadOnlySignal<bool>? Checked { get; init; }             // null ならチェックの印を持たない
}

public sealed record AppMenuCommand : AppMenuItem                    // 提案（オーナーの確認待ち）。動作を持たない項目
{
    public AppMenuCommand(Func<string> title);
    public Func<string> Title { get; }
    public Action? OnSelect { get; init; }                           // null なら文字だけの項目（「接続中」など）
    public bool Enabled { get; init; } = true;                       // 提案（オーナーの確認待ち）
    public IReadOnlySignal<bool>? Checked { get; init; }
}

public sealed record AppSubmenu : AppMenuItem                        // 提案（オーナーの確認待ち）
{
    public AppSubmenu(Func<string> title, Func<IReadOnlyList<AppMenuItem>> items);
    public Func<string> Title { get; }
    public Func<IReadOnlyList<AppMenuItem>> Items { get; }           // 開くたびに呼ぶ
    public bool Enabled { get; init; } = true;                       // 提案（オーナーの確認待ち）
}

public sealed record AppMenuSeparator : AppMenuItem                  // 提案（オーナーの確認待ち）
{
    public static AppMenuSeparator Instance { get; }
}

// XylemUI.Primitives。メニューバーの 1 つの段は、題名と、開くたびに呼ぶ項目の関数
public static Element MenuBar(IReadOnlyList<AppSubmenu> menus);     // 作り手の選択。今の MenuBar の重ね定義
```

- **キーはデータに持たない（提案）:** 問い 11 の「キー」は、データに書く値ではなく、動作の行をキーマップから引いて見せるものと読む。窓の中では、今の `MenuItem(IAction, …)` と同じく `KeyBindingFor` で引く（§7「メニューの項目が動作を指す形」）。利用者がキーを変えると、表示も変わる。データにキーを書くと、キーマップと食い違った時にどちらも正しく見えてしまう。zed の `MenuItem::Action` もキーを持たず、表示の時にキーマップから引く（`crates/gpui/src/platform/app_menu.rs` 87〜103 行目）。トレイのメニューはキーを出さない（§6.0.3「トレイ」の「メニュー」）。macOS の `keyEquivalent` は、行 P06 で、メニューを作る時と作り直す時に同じ道で引く
- **使えない項目（決まり。新しく足す欄は提案（オーナーの確認待ち））:** 今の `MenuItem` と `SubmenuItem` と同じ形にする（§7「メニューの項目が動作を指す形」と、その細部の Issue #818 の決定）
  - 動作のある項目（`AppMenuAction`）は、メニューを開いた時に `CanDispatch` が受け手を見つけた時だけ使える。2 つ目の欄は持たない。アプリが「今は使えない」と言う時は、`OnAction` の `can` で言う
  - 動作の無い項目（`AppMenuCommand`）とサブメニュー（`AppSubmenu`）は、`Enabled`（既定 true）で決める。`MenuItem(content, onSelect, enabled = true)` と `SubmenuItem(content, panel, enabled = true)` と同じである。`OnSelect` も動作も無い文字だけの項目は、`Enabled` によらず選べない（提案）。Flutter も、呼ぶ物の無い項目を使えないものとして OS へ渡す（下の退けた案の 2 つ目）
- **アクセスキーの印（提案（オーナーの確認待ち））:** データから作るメニューバーも、今の `MenuBarItem` と同じく Alt+文字に答える。印の書き方は上の「アクセスキーの書き方」と同じで、`_` の次の文字がキー、`__` は `_` そのものである。日本語の題名も、「ファイル(_F)」と書けば同じに働く
  - 印を読むのは、アプリがデータに書いた `Title` だけである。題名の代わりに使う名前（動作の `ActionRegistry.TitleOf`、型の名前）は印の無い文字として扱い、中の `_` もそのまま見せる。パレットは同じ名前を印なしで見せるからである
  - 読む処理は 1 つにする。`AccessText` の今の処理（`AccessText.cs` の `AccessTextState`）を、Core・Primitives・Desktop から使える所へ移し、写しは作らない
  - トレイの `HMENU`: `_x` は `&x` に、題名の中の `&` は `&&` に、`__` は `_` にする。macOS（行 P06）: 印を取り除く。Avalonia も、OS のメニューへ渡す時に取り除く（Avalonia 12.1.4 の `src/Avalonia.Native/IAvnMenu.cs` 55 行目と `IAvnMenuItem.cs` 30 行目の `AccessText.RemoveAccessKeyMarker`）。支援技術に渡す名前にも、印を入れない
  - テスト: 窓の中、`HMENU` の文字、macOS の文字、支援技術の名前の 4 つ。`_` と `&` の両方を持つ題名を含める
- **題名と言語:** 題名は `Func<string>` で、問い 6 の辞書を読む関数を渡す（`() => AppStrings.Use().Get().FileMenu` など）。窓の中の `MenuBar` は、段と項目の題名を、部品のスコープのエフェクトの中で読み、言語が変わると書き直す。計算（`Computed`）の中では読まない。辞書の `Use()` も `ActionRegistry.TitleOf` が呼ぶ辞書も文脈を読み、文脈は計算の中では読めないからである（`Scope.FindContext`）。開いたメニューの項目は、開くたびに作る。トレイと macOS のメニューは、OS のメニューを作る時と作り直す時に読む。辞書を読む題名は今のスコープを要るので、そこでもスコープの中で呼ぶ。`AppMenuAction` の `Title` が null の時は `ActionRegistry.TitleOf` を読み、コマンドパレットの題名と同じになる（§13.1「コマンドパレット」の「題名」）
- **チェック:** `Checked` はシグナルである。窓の中のメニューは、開いている間、シグナルに従って印を書き直す。トレイのメニューは開いている間は OS のものなので、開いた時の値を出す（提案）。macOS は、行 P06 で、開く時に読む
- **開いた時に作る、作り直す:** どの所も、項目はメニューを開く時に読む。窓の中のメニューは、`MenuBarItem` の `panel` と同じく、開く時に `Items` を呼んで中身を作る。トレイは、`WM_CONTEXTMENU` を受けるたびに `TrayIconOptions.Menu` と `Items` を呼び、`HMENU` を作り直して `TrackPopupMenuEx` で出す（§6.0.3「トレイ」）。使えるかどうかの `CanDispatch` も、そのたびに聞く。macOS は、行 P06 で、データが変わった時に `NSMenu` を作り、開く時（`validateMenuItem:` と `menuNeedsUpdate:`）に使えるかどうかと題名とチェックを読み直す
- **`CanDispatch` を聞くノード:**
  - 窓の中のメニューバー: 今と同じく、一番外のメニューが開く前にフォーカスがあったノード（文脈のノード）から聞き、選んだらそこから送る（§7「文脈のノード」）
  - トレイ（提案（オーナーの確認待ち）。上流の部品に同じ形は見つけていない）: アプリの段だけに聞く。経路は `XylemApp.OnAction` の受け手だけで（§6.0.1、`AppCore` の一覧）、選んだ時もそこへ送る。トレイのメニューを出す時は、見えない窓が前に出るので（§6.0.3「トレイ」の `SetForegroundWindow`）、アプリの窓にフォーカスは無い。窓が 1 つも開いていないこともある（`QuitMode.Explicit`）。最後に使った窓のフォーカスから聞く形は退けた。トレイの同じ項目が、どの窓を最後に使ったかで使えたり使えなかったりするからである
  - macOS のメニューバー: 行 P06 で、前にある窓のフォーカスから聞き、窓が無ければアプリの段に聞く。GPUI も、前にある窓が無ければアプリの段に送る（`cx.dispatch_action`、`app_menu.rs` 350〜357 行目）
- **マージの順:** `ActionRegistry.TitleOf` は main にある（main 19e38310 の `src/XylemUI.Core/Input/ActionRegistry.cs` 205 行目）ので、実装の PR はそれを待たない。`TrayIconOptions.Menu` は PR #1627（トレイの設計）にあり、まだ main に無い。#1627 は、この PR の後に、仮の名前 `AppMenuItem` をここで決めた型に合わせる。トレイの実装は、この行の実装の PR の型を使うので、その後に入れる
- **フレームごとの費用:** 0 である。データはアプリが一度作って渡し、項目の関数はメニューを開く時だけ呼ぶ。窓の中の `MenuBar` が毎フレーム読むものは無い。段の題名の計算が走るのは言語が変わった時だけで、チェックのシグナルを読むのは開いたメニューだけである。メニューを開く時の割り当て（項目と要素を作る）は、今のメニューと同じく認める
- **コマンドパレット（PR #1582）との関係:** 重ならない。パレットは `ActionRegistry.Names` のすべての動作から作り、`CanDispatch` で絞る（§13.1「コマンドパレット」）。メニューのデータは、アプリが選んだ動作を並べる。2 つが同じ動作を並べた時は、題名（`ActionRegistry.TitleOf`、動作の名前で引く）とキー（`KeyBindingFor`）が同じ道から来るので、同じに見える。メニューのデータはパレットに何も足さず、パレットもメニューのデータを読まない
- **退けた案:**
  - データの `Enabled` と動作の `CanDispatch` を両方使い、両方が true の時だけ使える形（Avalonia と WinUI の形）。Avalonia の `NativeMenuItem` は `IsEnabled` を持ち（`src/Avalonia.Controls/NativeMenuItem.cs` 140〜148 行目）、`Command` があれば `CanExecute` の答えで書き直す（166〜172 行目）。WinUI の `MenuFlyoutItem` は、`Command` の `CanExecute` が false の間 `SuppressIsEnabled` で使えなくする（`dxaml/xcp/dxaml/lib/MenuFlyoutItem_Partial.cpp` 652〜666 行目）。退けたのは、動作のある項目が「使えない」を言う道が 2 つになり、`OnAction` の `can` と食い違うからである。今の `MenuItem(IAction, …)` に `enabled` が無いのと同じ理由である（Issue #818 の決定）
  - 呼ぶ物があれば使える形（Flutter 3.47.8 の形）。`PlatformMenuItem`（`packages/flutter/lib/src/widgets/platform_menu_bar.dart` 718 行目）は使えない欄を持たず、`onSelected` か `onSelectedIntent` があれば使えるものとして OS へ渡す（821 行目）。`Intent` を今受けられるかは聞かず、選ばれた時に呼ぶだけである（400 行目）。退けたのは、受け手の無い動作の項目が、使える見た目のまま何もしないからである
  - GPUI のデータの `disabled`（`crates/gpui/src/platform/app_menu.rs` 98〜102 行目）は、両方を組み合わせる形ではない。macOS では、`disabled` を `setEnabled_` で渡す（`crates/gpui_macos/src/platform.rs` 460・479 行目）が、メニューを開く時の `validateMenuItem:`（同じファイルの 137・1517〜1537 行目）は `is_action_available` だけを聞く（`app_menu.rs` 341〜348 行目）。そのため、開く時に使えるかどうかを決めるのは `disabled` ではない。XylemUI の動作のある項目は、この開く時の形と同じである

**文言（行 LC4 に足すことは決定（6 巡目）。鍵と文は提案）**

| 鍵 | 英語 | 日本語 | 使う所 | 出典 |
| --- | --- | --- | --- | --- |
| `commandPaletteHint` | "Type a command" | 「コマンドを入力」 | パレットの欄が空の時 | Flutter の ARB に無い（英語と日本語だけ） |
| `shortcutInputHint` | "Press a shortcut" | 「ショートカットを押してください」 | ショートカットの入力が空の時 | Flutter の ARB に無い（英語と日本語だけ） |
| `shortcutInputRecording` | "Recording. Press Esc three times to stop." | 「記録中。Esc を 3 回押すと終わります」 | 記録中の、画面の文と読み上げの説明 | Flutter の ARB に無い（英語と日本語だけ） |
| `emojiPickerSearchHint` | "Search emoji" | 「絵文字を検索」 | 絵文字の検索の欄 | Flutter の ARB に無い（英語と日本語だけ） |
| `emojiPickerRecentLabel` | "Recently used" | 「最近使ったもの」 | 最近使った絵文字の組の見出し | Flutter の ARB に無い（英語と日本語だけ） |

- どれも Flutter の ARB に対応する文が無いので、行 LC4 の決まりのとおり英語と日本語だけを持ち、ほかの言語は英語に落ちる
- 「その他」のボタンは行 B5 の `moreButtonTooltip` を使う。絵文字の組の名前（`emoji-test.txt` の `# group:` の 10 個）は、この辞書の鍵にするか CLDR の注記から取るかを、絵文字の選択の実装の PR で決める（提案。CLDR の `annotations` は組の名前を持たないので、辞書の鍵になる見込みである。この見込みは実装の PR でデータを読んで確かめる）

**テーマ（提案）**

- 行 B5 と同じく、Fluent v9 を先に写し、無いものだけ WinUI から写す（行 B1〜B3 の規則、行 B5 の Q22）。どの値も、写した元のファイルと行をこの表に書いてから、テーマの実装の PR に入れる。ハイコントラストは §13.2 の 8 色で上書きする。§13.2 は部品ごとの値を持たず、行 B5〜B7 と同じく値はこの節に書く。今読んだ値は次のとおりで、残りは各部品の実装の PR の前にこの表へ書く

  | 部品と値 | 値 | 写す元 |
  | --- | --- | --- |
  | 帯の余白（small・medium・large） | 0 4、4 8、4 20 | Fluent v9 の `react-toolbar/library/src/components/Toolbar/useToolbarStyles.styles.ts` 18・24〜26 行目 |
  | 帯の区切り | 左右の余白 12 | Fluent v9 の `ToolbarDivider/useToolbarDividerStyles.styles.ts` 12 行目 |
  | メニューの面 | 幅 138〜300、余白 4、角丸 `borderRadiusMedium` | Fluent v9 の `react-menu/library/src/components/MenuPopover/useMenuPopoverStyles.styles.ts` 14・18・19・23 行目 |
  | メニューの項目 | 高さ 32 以上、余白 `spacingVerticalSNudge`（6）、角丸 `borderRadiusMedium` | Fluent v9 の `MenuItem/useMenuItemStyles.styles.ts` 25・29〜32・35 行目 |
  | 「その他」のメニューの幅 | 138〜300 | Fluent v9 のメニューの面と同じ（`useMenuPopoverStyles.styles.ts` 18〜19 行目）。[Issue #1324 の問い A](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7847659965) で決定。WinUI の 160〜480（`controls/dev/CommonStyles/CommandBar_themeresources.xaml` 5・7 行目）は採らない |
  | 帯のボタン | medium の subtle のボタン（行 B1）。ラベルの位置は上の「ラベルの位置」 | Fluent v9 の `ToolbarButton/useToolbarButton.ts` 22・27 行目（`appearance` の既定 `'subtle'`、`size: 'medium'`）、`useToolbarButtonStyles.styles.ts` 7〜15 行目 |
  | 帯のトグル | 選んだ時の背景 `colorSubtleBackgroundSelected`、文字 `colorNeutralForeground2Selected`（行 B1 の subtle の ToggleButton と同じ） | Fluent v9 の `ToolbarToggleButton/useToolbarToggleButtonStyles.styles.ts` 10〜13 行目 |
  | 帯の区切りの線 | `strokeWidthThin` の `colorNeutralStroke2`、長さ 20 以上 | Fluent v9 の `ToolbarDivider/useToolbarDividerStyles.styles.ts` 9〜13 行目（`react-divider` の styles を使う） |
  | 「その他」のボタン | subtle のアイコンだけのボタン（32 × 32）に `MoreHorizontal20Filled` | Fluent v9 の `react-toolbar/stories/src/Toolbar/ToolbarOverflow.stories.tsx` 77 行目（名前は "More items" だが、XylemUI は上の `moreButtonTooltip` を使う） |
  | 「その他」のメニューの面と項目 | Theme.Fluent の `MenuList` と `MenuItem`（上の 2 行）。トグルは `MenuCheckboxItem` のチェックの印 | Fluent v9 の `ToolbarOverflow.stories.tsx` 80〜81 行目（`MenuPopover`・`MenuList`） |
  | CommandBarFlyout の面 | メニューの面（上の「メニューの面」の行）。幅は 138 以上 440 以下（問い 1 で決定。メニューの 300 ではなく WinUI の帯の値）。帯と一覧は縦に 4 離す（提案） | Fluent v9 に CommandBarFlyout は無いので、toolbar と menu の値を使う（問い 4 で決定）。面は `useMenuPopoverStyles.styles.ts` 14〜23 行目、440 は WinUI の `CommandBarFlyout_themeresources.xaml` 640 行目。4 は面の余白と同じ値にした（提案） |
  | CommandBarFlyout の帯 | 帯のボタン・トグル・区切り・「その他」（上の行）。ラベルの位置の既定は `Collapsed`（アイコンだけ。文字は名前と Tooltip） | WinUI の `CommandBarFlyout_themeresources.xaml` 639 行目（`DefaultLabelPosition` Collapsed） |
  | CommandBarFlyout の一覧 | メニューの項目・チェックの印・区切り（上の行）、項目の間 2 | Fluent v9 の `MenuList` の並び（Theme.Fluent の `MenuList` と同じ） |
  | チェックとラジオの項目 | Fluent v9 の値 | `MenuItemCheckbox`・`MenuItemRadio` の styles（行は実装の 2 つ目の前にこの表へ書く） |
  | パレット、ショートカットの入力、絵文字の格子 | Fluent v9 に部品が無い | Fluent 2 のトークン（面、線、余白、文字の大きさ）から組み、どのトークンから作ったかを書く |

**メニューバーの見た目（Issue #1324。値と名前は提案（オーナーの確認待ち））**

窓の中のメニューバーに Theme.Fluent の見た目を付ける。対象は、§13.1「窓全体のアクセスキー・Label・メニューバー」の `MenuBar` と `MenuBarItem`、上の「アプリのメニューのデータ」の `MenuBar(IReadOnlyList<AppSubmenu>)` である。今の main の Theme.Fluent には、メニューバーの見た目が無い。Fluent v9 には MenuBar が無いので、バーと上の段の項目は WinUI の `controls/dev/MenuBar` から写す（行 B1〜B3 の規則、行 B5 の Q22）。開いたメニューは、上の表の Theme.Fluent のメニュー（`MenuList` と項目）を使う。

WinUI は上と同じコミット `3f2cbed9` で読んだ。ファイルの略は次のとおりである。

- `MB`: `controls/dev/MenuBar/MenuBar.xaml`
- `MBI`: `controls/dev/MenuBar/MenuBarItem.xaml`
- `MBT`: `controls/dev/MenuBar/MenuBar_themeresources.xaml`。暗は `Default` の辞書（4〜16 行目）、明は `Light`（17〜29 行目）、ハイコントラストは `HighContrast`（30〜42 行目）である
- `MBC`: `controls/dev/MenuBar/MenuBarItem.cpp`
- `BT`: `controls/dev/CommonStyles/Button_themeresources.xaml`。上の段の項目の文字は、項目の中の `Button`（MBI 56 行目）が描くので、文字の色は Button の資源から来る。暗は 34〜37 行目、ハイコントラストは 82〜85 行目、明は 132〜135 行目である
- `G`: `dxaml/xcp/dxaml/themes/generic.xaml`。ハイコントラストの System の色（2021〜2099 行目）
- `MI`: Fluent v9（`1f59fc2`）の `react-menu/library/src/components/MenuItem/useMenuItemStyles.styles.ts`

寸法と文字:

| 値 | 値の中身 | 元 |
| --- | --- | --- |
| バーの高さ | 40 以上 | MB 7 行目、MBT 44 行目 |
| バーの地 | `colorSubtleBackground`（透明）。ハイコントラストも透明 | MB 5 行目、MBT 5・18・31 行目 |
| 項目の並び | 左から横に並べる | MB 13〜17 行目 |
| 項目の外の余白 | 四方に 4。バーの左の端から最初の項目まで 4、項目の間は 8 になる。項目の高さは、バーの 40 から上下の 4 を引いた 32 | MBI 8 行目、MBT 46 行目 |
| 項目の中の余白 | 左右 10、上下 4。文字は上下の中央に置く | MBI 56 行目、MBT 45 行目 |
| 項目の角丸 | `borderRadiusMedium`（4。WinUI の `ControlCornerRadius`） | MBI 9 行目 |
| 文字 | Body1（14、Regular） | BT 163〜165 行目（`ControlContentThemeFontSize` の 14、`Normal`） |
| 項目の枠 | 明と暗は無い。ハイコントラストは太さ 2 | MBT 11・24・37 行目 |
| フォーカスの輪 | Fluent のボタンと同じ輪（`strokeWidthThick` の `colorStrokeFocus2` を項目の内側に描く）。WinUI は既定のフォーカスの輪を項目の外側 3 に描く（MBI 13〜14 行目）が、行 B3 の Expander の見出しと同じく、Fluent の輪にそろえる | 上の「Expander の色」の「見出しのフォーカスの輪」（行 B3） |

色（明と暗の列の左は WinUI の資源で、右がそれを写した Fluent 2 のトークン）:

| 状態 | 明と暗 | ハイコントラスト | 元 |
| --- | --- | --- | --- |
| 平常 | 地 `SubtleFillColorTransparent` → `colorSubtleBackground`。文字 `TextFillColorPrimary` → `colorNeutralForeground1` | 地は透明。文字は `ButtonText`。太さ 2 の枠も `ButtonText` | MBT 6〜7・12、19〜20・25、32〜33・38 行目。BT 34・82・132 行目。G 2043 行目 |
| ホバー | 地 `SubtleFillColorSecondary` → `colorSubtleBackgroundHover`。文字 `TextFillColorPrimary` → `colorNeutralForeground1` | 地 `ButtonFace`。枠と文字 `Highlight` | MBT 8・13、21・26、34・39 行目。BT 35・83・133 行目。G 2021・2069・2071 行目 |
| 押下 | 地 `SubtleFillColorTertiary` → `colorSubtleBackgroundPressed`。文字 `TextFillColorSecondary` → `colorNeutralForeground2` | 地 `ButtonFace`。枠と文字 `Highlight` | MBT 9・14、22・27、35・40 行目。BT 36・84・134 行目。G 2022・2069・2073 行目 |
| 開いている（WinUI の `Selected`） | 地 `SubtleFillColorTertiary` → `colorSubtleBackgroundPressed`。文字は平常のまま | 地 `ButtonFace`。枠 `Highlight`。文字は平常のまま `ButtonText` | MBT 10・15、23・28、36・41 行目。G 2022・2073 行目。MBC 427〜430 行目 |
| 使えない | 地は平常のまま。文字 `TextFillColorDisabled` → `colorNeutralForegroundDisabled` | 文字 `GrayText`。地と枠は平常のまま | BT 37・85・135 行目。G 2026 行目 |

- **状態の重なり（決定、[Issue #1324 のコメント 7995413524](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7995413524)）:** XylemUI の疑似状態は、平常、ホバー、押下、開いている、の順に重なる（§2.13「親の状態に従う子の見た目」の重ねる順）。WinUI は押下とホバーを、開いているより強くする（MBC 417〜433 行目）。そのため、メニューの開いている項目にポインタが乗ると、WinUI はホバーの地になり、XylemUI は開いている地のままになる。違いは地の色の段 1 つ（明で #F5F5F5 と #E0E0E0）だけである。メニューのアンカーや選択の箱など、ほかの部品の Open とそろえるため、§2.13 の順に従う。開いている見た目（§7.3 の `.Open(PaintStyle)`）は地と枠だけを書き、文字の色は書かない。文字の色は、ホバーと押下の見た目のものがそのまま残る
- **使えない項目:** WinUI の `MenuBarItem` は自分の Disabled の状態を持たない（MBI 33〜53 行目の `CommonStates` は 4 つだけ）。中の Button の Disabled（BT 211〜225 行目）が文字の色だけを変えるので、ハイコントラストの枠は平常の `ButtonText` のまま残る
- **Alt か F10 で選んだ状態:** 選んだ項目にはフォーカスがある（§13.1「窓全体のアクセスキー・Label・メニューバー」の「選んだ状態」）ので、平常の見た目にフォーカスの輪を描く。WinUI の `Selected` はメニューの開いている間だけで（MBC 427〜430 行目）、選んだ状態の見た目を別に持たない
- **トークンへの写し方:** 明と暗は、行 B5 の Q10 の対応表（`SubtleFillColor*` と `TextFillColor*`）をそのまま使う。ハイコントラストは、行 B3 の Expander と同じく、OS の色を持つトークンから読む。`ButtonFace` は `colorBrandBackground`、`ButtonText` は `colorNeutralForegroundOnBrand`、`Highlight` は `colorBrandBackgroundHover`、`GrayText` は `colorNeutralForegroundDisabled` である（`FluentColors.HighContrast`）
- **アクセスキーの下線:** 下線は文字の範囲の色で描く（§4.8 の `TextDecoration` の `Color` が null）。そのため、どのテーマでも文字と同じ色になる。ハイコントラストでは、平常と開いている時は `ButtonText`、ホバーと押下では `Highlight`、使えない時は `GrayText` である。太さはフォントの下線の太さのまま（`Thickness` が 1）にする。WinUI はアクセスキーを下線ではなく、キーの印（KeyTips）で見せるので、写す元は無い
- **開いたメニューの項目（Fluent v9 の MenuItem）:** 上の表の Theme.Fluent の項目に、データの形が使う 2 つの項目を足す。どちらも Fluent v9 の値である
  - 動作の項目: 動作のキーを、行の右の端に caption1 の `colorNeutralForeground3` で出す（MI 96〜108 行目の `secondaryContent`。コマンドパレットのキーの表記と同じ）
  - サブメニューの項目: 右の端に 20 の箱で `ChevronRight20Regular` を出し、ホバーの間は `ChevronRight20Filled` に替える（MI 121〜129 行目と 47〜52 行目、`useMenuItem.tsx` 16・27〜28 行目）。サブメニューの開いている間は、ホバーと同じ見た目にする（MI 156〜183 行目の `submenuOpen`）

```csharp
// XylemUI.Theme.Fluent の Fluent に足す（作り手の選択。Primitives と同じ名前と引数）
public static Element MenuBar(IReadOnlyList<AppSubmenu> menus);              // データから作る。開いたメニューは MenuList と Fluent の項目
public static Element MenuBar(params ReadOnlySpan<Element> items);            // 手で並べる。items は下の MenuBarItem で作る
public static Element MenuBarItem(Element content, Func<Element> panel);      // panel は MenuList で作る
public static Element MenuItem(IAction action, Func<Computed<KeyBinding?>, Element> content);  // 動作の項目
public static Element SubmenuItem(Element content, Func<Element> panel, bool enabled = true);
```

- **退けた案: 上の段の項目を Fluent v9 の MenuItem の値にする形。** Fluent v9 の Menu は開いたメニューの項目で、バーの項目の部品ではない。Fluent v9 に無い部品は WinUI から写す規則（行 B1〜B3、行 B5 の Q22）によって、バーは WinUI の値にする。Fluent v9 の MenuItem の値は次のとおりである
  - 文字: 平常は `colorNeutralForeground2`（明 #424242、暗 #D6D6D6）。ホバーと押下は `colorNeutralForeground2Hover` と `colorNeutralForeground2Pressed`（明 #242424、暗 #FFFFFF）（MI 27・45・64 行目）
  - 地: `colorNeutralBackground1`。ホバーと押下は `colorNeutralBackground1Hover` と `colorNeutralBackground1Pressed`（MI 28・44・63 行目）
  - 左右の余白: 項目の 6 と中身の 2 を足した 8（MI 29〜30・90〜91 行目）
  - ハイコントラスト: 枠は無い。ホバーで地が `Highlight`、文字が `HighlightText` になる（MI 72〜83 行目）
- **下に開くメニューとの見た目の違い:** バーは WinUI の値、開いたメニューは Fluent v9 の値なので、次の 2 つが目に見えて違う
  - 暗のホバー: バーの項目は `colorSubtleBackgroundHover`（#383838）、メニューの項目は `colorNeutralBackground1Hover`（#3D3D3D）。明では同じ #F5F5F5 である
  - ハイコントラスト: バーの項目は太さ 2 の枠を持ち、ホバーで `ButtonFace` の地と `Highlight` の枠と文字になる。メニューの項目は枠が無く、ホバーで `Highlight` の地と `HighlightText` の文字になる
- **データから作る形:** Primitives の `MenuBar(IReadOnlyList<AppSubmenu>)` と同じ作り方を使い、写しは作らない。Primitives の内部の作り方が項目を作る関数の組を受け取り、Theme.Fluent は Fluent の項目を作る組を渡す（提案）。項目の種類の選び方（動作・チェック・コマンド・サブメニュー・区切り）、`CanDispatch`、アクセスキーの印は、どちらの形でも同じ道を通る
- **確かめ方（提案）:**
  - golden: バーの平常、メニューの開いている項目、選んだ状態（フォーカスの輪とアクセスキーの下線）、使えない項目を、明・暗・ハイコントラストで撮る
  - NVDA: データから作った Fluent のメニューバーで、バーと項目の役と名前（アクセスキーの印を取り除いた題名）を読み上げる
  - 大きさ: Fluent のメニューバーを使う見本の exe を NativeAOT で出し、使う前との差を書く

**確かめ方（提案）**

- `XylemUI.Primitives.Tests`: CommandBar のキーの各行（端、Tab の入る所、隠した項目と使えない項目を飛ばすこと）、隠した項目がメニューに帯の順で出ること、区切りの扱い、動作の項目が `CanDispatch` で使えなくなること、トグルの値。CommandBarFlyout の帯が収まらない主の項目を一覧の先頭に出すこと、一覧へ移った主の項目を選ぶと Flyout が閉じること（PR #1497 の問い）、`Transient` の Flyout が一覧を開くと `Standard` に変わること（PR #1489 の問い 1・3）。切り替えの Core の口は、`XylemUI.Desktop.Tests` の `PopupTests` で、フォーカスが外にある時（積む）と中にある時（種類 1 のスコープが標準になり、閉じるとフォーカスを元へ戻し、種類 1 のスコープの数が残らない）の両方を確かめる。この 2 つのテストは「その他」を支援技術の Expand で開き、ポインタを「その他」に残さない。残すと Tooltip の文字が出て、HarfBuzz の無い Linux の CI で落ちる。メニューのチェックとラジオの値と閉じ方、区切りと見出しを上下キーが飛ばすこと。パレットの絞り込み、題名、選んだ後の閉じる順とフォーカス、最近使った項目。ショートカットの入力の終わり方の 3 つ（止める動作、フォーカスが離れた時、300 ms で途中の並びを忘れること）
- golden: CommandBar（帯、隠れた項目のあるメニュー）、CommandBarFlyout の 2 つの形、チェックとラジオの項目、パレット、ショートカットの入力、絵文字の選択を、明・暗・ハイコントラストで撮る
- 費用（`XylemUI.E2E`）: 上の CommandBar とパレットの「測ること」、絵文字の格子のスクロールのフレームの割り当て 0

**実装の PR の分け方（問い 12 で決定）**

1. Core: `ActionRegistry.Names`（PR #1330）
2. メニューの項目の種類（問い 4）
3. CommandBar と、項目ごとのあふれる順（問い 1〜3）
4. CommandBarFlyout（行 B7 の実装の 4 つ目の `Transient` の後）
5. コマンドパレットと 500 個の動作の測定（問い 5〜8）
6. メニューの項目を書き出せる形（問い 11）
7. ショートカットの入力（行 K3 と行 B11 のキーの表記の後）
8. 絵文字の選択（行 P02e2 の後。データの大きさの測定から始める。問い 9・10）

テーマ（Theme.Fluent）の見た目は、それぞれの PR で Primitives と一緒に入れる。

**文字の入力の組（行 B9。Grill は 3・6・10・12・13 巡目（Issue #863・#910・#917・#927・#931）と、行 B9 の Grill の 1〜4 巡目（Issue #1151））:** §13.1「出す部品の範囲」の組 B9 の部品である。行 B9 の Grill の問い 1〜80 と、設計の PR #1212 の問い 1〜17 は、オーナーがすべて推奨のとおりに決めた。下では、Grill の答えの項に「問い N で決定」、PR の答えの項に「決定（PR #1212 の問い N）」と書く。答えと問いの本文は、次のコメントにある。

- 問い 1〜15・18〜21: 答えは [Issue #1151 のコメント 7476450391](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476450391)、問いは [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)
- 問い 16・17・22: 答えは [コメント 7476466599](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476466599)、問いは [1 巡目の残り](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476450391)
- 問い 23〜42: 答えは [コメント 7476614424](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476614424)、問いは [2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)
- 問い 43〜67: 答えは [コメント 7621615222](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7621615222)（オーナーの確認は [コメント 7623995860](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7623995860)）、問いは [3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)
- 問い 68〜80: 答えは [コメント 7624109143](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624109143)、問いは [4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)
- PR #1212 の問い 1〜16: 答えは [PR #1212 のコメント 7622008046](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)、問いは PR #1212 の本文
- PR #1212 の問い 17（4 巡目の型をコンパイルして見つけた `FromText` の形）: 答えは [PR #1212 のコメント 7625149800](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7625149800)、問いは [PR #1212 のコメント 7625119701](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7625119701)
- 実装の 1 つ目（フォームの枠）の問い 1〜7: 問いと答えは [Issue #1151 のコメント 7625860349](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349)。問い 8: [コメント 7625935900](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625935900)。下では「決定（実装の 1 つ目の問い N）」と書く

Grill の問いは 4 巡目で尽きた。決まっていない項目は無い。

比べた版と読み方は次のとおりである。

- `.repos/` の tag で読んだもの: Avalonia 12.1.4、Flutter 3.47.8、zed v1.25.3
- `.repos/` のコミットで読んだもの: Fluent v9 は `.repos/fluentui` の `1f59fc2`、WinUI は `.repos/microsoft-ui-xaml` の `3f2cbed`（行 B7 の節の WinUI は `63a885f3d6` で、版が違う）
- GitHub の版で読んだもの（3 巡目）: dotnet/runtime `v10.0.0`、dotnet/winforms `v10.0.0`、input-otp `cf81845`、Radix Primitives `f600ff6`、shadcn/ui `e4734c7`、CommunityToolkit/Windows `73f0834`。パスは各リポジトリの根から書く
- そのほか: GTK は tag `4.18.6` の `gtk/gtkeditablelabel.c` を、WAI-ARIA APG は「Spinbutton Pattern」のページを読んだ

Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/Avalonia.Controls/` から、Fluent v9 は `packages/react-components/` から書く。WinUI の `NumberBox.*` は `controls/dev/NumberBox/`、`PasswordBox.cpp` は `dxaml/xcp/core/native/text/Controls/`、ほかの WinUI のファイルは、パスを書いたもののほかは `dxaml/xcp/dxaml/lib/` にある。

- **部品:** TextField、パスワードの欄、NumberBox、MaskedTextBox、AutoComplete（打てる ComboBox を含む）、検索の欄、トークンの欄、OTP の欄、`@` で候補を出す欄、内容で伸びる複数行の欄、欄の前後の付属物、その場で編集できるラベル、フォームの枠（`Field`・`Form`・検証の手助け）、情報ボタン付きのラベル。どれも振る舞いを持つので、Primitives とテーマの両方に置く。リッチテキストの欄と表示は行 RT1 に分けた（Grill の 3 巡目、Issue #863）。見た目の無い候補の一覧は行 PP1 に移した（§13.1「候補の一覧」）
- **前に要る行:** IME（行 P02c）、a11y の関係と状態（行 AX1）、キーマップ（行 KM1〜KM3）、数値の解析（行 LC2）、部品の文言（行 LC4）、テーマの土台（行 TH1〜TH3）は済んでいる。行 PP1 の候補の一覧（実装の 2 つ目）、行 B1 の RepeatButton（NumberBox の増減のボタン）、行 B7 の Flyout（情報ボタン付きのラベル）は、下の「実装の PR の分け方」のとおり、それぞれを使う PR の前に入る
- **後の行が待つもの:** 行 B7 の実装の 5 つ目（`PromptAsync`）と行 B12 の欄は、下の実装の 1 つ目（フォームの枠）を待つ。行 B2b は検索の欄を部品として使う（問い 4）。Transfer の検索の欄である。TreeSelect は、Issue #1595 の決定（14）で、検索の文字を箱の中の TextField に打つ（§13.1「選ぶ組の残り」）

```csharp
// XylemUI.Primitives の Primitive に足す
// フォームの枠（実装の 1 つ目）。Field の 4 つの役（ラベル・欄・補助の文・知らせ）は Grill の 10 巡目、ほかの形と名前はPR #1212 の問い 1 で決定
public static Element Field(Element label, Func<Element> control, FieldOptions? options = null);   // control は関数（実装の 1 つ目の問い 1）。label の default はラベル無し（同じ問い 2）
public static Element Form(FormState state, Func<Element> content);   // 問い 12

public sealed record FieldOptions
{
    public Element? Help { get; init; }                              // 補助の文。described-by（問い 30）
    public IReadOnlySignal<FieldMessage?>? Message { get; init; }    // アプリの知らせ（問い 9）
    public FieldValidation? Validation { get; init; }                // 問い 23。渡すと Form に登録される
    public bool Required { get; init; }                              // 問い 24
    public Func<FieldParts, Element>? Layout { get; init; }          // 問い 29・59
}

public readonly struct FieldParts                                   // 問い 59。Primitive が作り、a11y の関係を付けてから渡す
{
    public Element? Label { get; }                                  // Control だけが必須（問い 59）
    public Element Control { get; }
    public Element? Message { get; }                                // 知らせの文のノード（ライブリージョン、問い 10）
    public Element? Help { get; }
    public IReadOnlySignal<FieldMessageKind> MessageKind { get; }  // 見せている知らせの種類（問い 25 の順で選んだもの）
    public bool Required { get; }
}

public enum FieldMessageKind : byte { None, Error, Warning, Success }   // 問い 9
public readonly record struct FieldMessage(FieldMessageKind Kind, string Text);

public enum ValidationTiming : byte { OnSubmit, OnChange, OnBlur }      // 問い 11・26。既定は OnSubmit

public abstract class FieldValidation                                   // Form と Field が値の型によらずに持つ
{
    public IReadOnlySignal<string?> Error { get; }                      // 規則の誤り（問い 23）
    public bool Validate();                                             // 規則を走らせ、誤りが無ければ true
    public void Reset();                                                // 作った時の値に戻し、誤りと「触った」を消す（問い 28）
}

public sealed class FieldValidation<T> : FieldValidation                // 問い 23。アプリが作る
{
    public FieldValidation(Signal<T> value, Func<T, string?> rule, ValidationTiming? timing = null);   // timing の null は Form の既定
}

public sealed class FormState                                          // 問い 12・26・28。アプリが作る
{
    public FormState(ValidationTiming timing = ValidationTiming.OnSubmit);
    public bool Validate();      // すべてを検証し、誤りがあれば最初の誤りの欄にフォーカスして false
    public void Reset();         // すべての FieldValidation.Reset
    public void ClearErrors();   // 値を変えずに誤りだけを消す
}

public sealed class FieldContext                                      // 問い 8。部品が組み立ての時に引く
{
    public static Context<FieldContext?> Current { get; }
    public bool Required { get; }                                       // Field.Required（問い 24）
    public void Attach(Element focusTarget);                            // 関係を付けるノード（問い 8）
    public void ReportProblem(IReadOnlySignal<string?> problem);        // 部品が見つけた誤り（問い 25）
}

// 編集の通り道（実装の 2 つ目）。TextEdit と TextFormatter は問い 7、組み込みの 4 つは問い 34。入れ物のクラスの名前はPR #1212 の問い 2 で決定
public readonly record struct TextEdit(string Text, TextSelection Selection);
public delegate TextEdit TextFormatter(in TextEdit before, in TextEdit after);

public static class TextFormatters
{
    public static TextFormatter MaxLength(int graphemes);
    public static TextFormatter Allow(Func<Rune, bool> keep);
    public static TextFormatter Deny(Func<Rune, bool> drop);
    public static TextFormatter DigitsOnly { get; }
}

// TextFieldOptions に足す（§4.9 の一覧）
public int MinLines { get; init; } = 1;                     // 問い 1。複数行の欄だけが読む
public int? MaxLines { get; init; }                         // 問い 1。null は上限なし
public Func<Element>? Leading { get; init; }                // 問い 2
public Func<Element>? Trailing { get; init; }               // 問い 2
public IReadOnlyList<TextFormatter>? Formatters { get; init; }   // 問い 7
public TextDecorator? Decorate { get; init; }                    // 10 巡目、問い 46・47・56。形はPR #1212 の問い 14 で決定

public delegate void TextDecorator(string text, IReadOnlyList<AtomicRange> ranges, ref TextDecorationWriter writer);
public ref struct TextDecorationWriter
{
    public void Style(int start, int length, in SpanStyle style);     // §4.8 の範囲のスタイル
    public void Ghost(int index, string text, in SpanStyle style);    // 値に入らない見せるだけの文字（マスクの空きの字）
}

// 部品。形と名前はPR #1212 の問い 3〜7・9 で決定
// AutoComplete・MentionField・TokenField の item は、行 PP1 の CandidateList と同じく値の Signal を受ける（決定（[実装の 5 つ目の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7886665752)）。PR #1212 の `Func<T, Element>` から直した。行を割り当てずに使い回すため。PR #1146 の問い 1）
public static Element SearchField(Signal<string> text, SearchFieldOptions? options = null);           // 問い 4
public static Element PasswordField(Signal<string> text, PasswordFieldOptions? options = null);       // 問い 18〜20・39・40
public static Element NumberBox(Signal<double?> value, NumberBoxOptions? options = null);            // 12 巡目、問い 13〜17・35〜38
public static Element AutoComplete<T>(Signal<string> text, IReadOnlySignal<IReadOnlyList<T>> items, Func<IReadOnlySignal<T>, Element> item,
    Func<T, string> textOf, AutoCompleteOptions<T>? options = null);                                    // 問い 3・33
public static Element AutoComplete<T>(Signal<string> text, Signal<T?> selected, IReadOnlySignal<IReadOnlyList<T>> items,
    Func<IReadOnlySignal<T>, Element> item, Func<T, string> textOf, AutoCompleteOptions<T>? options = null) where T : struct;
public static Element AutoComplete<T>(Signal<string> text, Signal<T?> selected, IReadOnlySignal<IReadOnlyList<T>> items,
    Func<IReadOnlySignal<T>, Element> item, Func<T, string> textOf, AutoCompleteOptions<T>? options = null) where T : class;
                                                // 選んだ項目は値型用と参照型用の 2 つの口（実装の 5 つ目の問い 2。Accordion と同じ形）
public static Element InfoLabel(Element label, Func<Element> info, InfoLabelOptions? options = null); // 問い 21
public static Element EditableLabel(Signal<string> text, EditableLabelOptions? options = null);      // 問い 22

// 3 巡目の部品。関数と options の名前、引数の並びは PR #1212 の問い 16 で決定。中の設定は問い 44・50・51・54〜56
public static Element MaskedTextBox(string mask, Signal<string> raw, MaskedTextBoxOptions? options = null);  // 12 巡目、問い 41・42・55〜58
public static Element OtpField(Signal<string> text, int length, OtpFieldOptions options);                    // 12 巡目、問い 51〜54
public static Element MentionField<T>(Signal<string> text, IReadOnlySignal<IReadOnlyList<T>> items, Func<IReadOnlySignal<T>, Element> item,
    Func<T, string> textOf, MentionFieldOptions<T>? options = null);                                        // 10 巡目、問い 43〜47
public static Element TokenField<T>(Signal<IReadOnlyList<T>> values, IReadOnlySignal<IReadOnlyList<T>> items, Func<IReadOnlySignal<T>, Element> item,
    Func<T, string> textOf, TokenFieldOptions<T> options);                                                 // 13 巡目、問い 48〜50・68〜70

public sealed record MaskedTextBoxOptions
{
    public Signal<string>? Formatted { get; init; }        // 整形した文字（12 巡目の 2 つ目のシグナル）
    public char PromptChar { get; init; } = '_';           // 問い 56
    public bool HidePromptOnLeave { get; init; }           // 問い 56
    public bool AsciiOnly { get; init; }                   // 問い 55
    public bool Required { get; init; }                    // Field.Required と OR（問い 24）
    public Action<MaskRejection>? OnRejected { get; init; } // 問い 77。字を捨てるたびに呼ぶ
    public string? CurrencyCode { get; init; }             // `$` の通貨（ISO 4217）。null は `$` のまま。決定（PR #1507 の問い 1、https://github.com/YUKIKEDA/XylemUI/pull/1507#issuecomment-7901841678）
}

public readonly record struct MaskRejection(int Position, MaskRejectionReason Reason);   // 問い 77
public enum MaskRejectionReason : byte { DigitExpected, LetterExpected, AlphanumericExpected, SignedDigitExpected, AsciiExpected, InvalidInput, NoEditPosition }   // 問い 77。MaskedTextResultHint の失敗の値のうち、XylemUI の文法で起きるもの

public sealed record OtpFieldOptions
{
    public required Func<OtpSlot, Element> Slot { get; init; }     // 問い 51
    public IReadOnlyList<int>? Groups { get; init; }               // 問い 51。例は [3, 3]。和が length でなければ ArgumentException
    public Func<Element>? GroupSeparator { get; init; }            // 問い 51。a11y から外す
    public Func<Rune, bool>? Allow { get; init; }                  // 問い 53。null は数字だけ（DigitsOnly）
    public Action<string>? OnComplete { get; init; }               // 問い 54
    public Action<string>? OnSubmit { get; init; }                 // 問い 54 の「Enter は OnSubmit へ」。決定（PR #1507 の問い 8、https://github.com/YUKIKEDA/XylemUI/pull/1507#issuecomment-7901841678）
    public string? Placeholder { get; init; }                      // OtpSlot.Placeholder の元。決定（PR #1507 の問い 9、https://github.com/YUKIKEDA/XylemUI/pull/1507#issuecomment-7901841678）
}

public readonly record struct OtpSlot(int Index, Rune? Char, bool IsActive, bool HasFakeCaret, string? Placeholder);   // 問い 51

public sealed record MentionFieldOptions<T>
{
    public IReadOnlyList<char> Triggers { get; init; } = ['@'];                 // 問い 44。'#'・'/' も置ける
    public Func<string, int, TextSelection?>? FindWord { get; init; }          // 問い 44。文字とキャレットから語の範囲。null は既定の規則
    public Func<T, object?>? TagOf { get; init; }                               // 問い 46。範囲の tag（ID）
    public TextEditing? Editing { get; init; }                                  // 範囲を読む口（問い 45）
    // ここから下は実装の 5 つ目（PR #1499）で足した。PR #1499 の問い 2 で決定（下の「`@` の欄とトークンの欄の実装で決めた形」）
    public Func<string, T, bool>? Filter { get; init; }          // 引き金の字を含む語で絞る。null は絞らない
    public string? Placeholder { get; init; }
    public bool Multiline { get; init; }
    public TextDecorator? Decorate { get; init; }                // 問い 46 の飾りの口。Theme.Fluent の既定はメンションの色（問い 74）
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public float MaxDropDownHeight { get; init; } = 200;         // 正の数
    public Func<Element, Element>? Panel { get; init; }
    public ScrollBarOptions? ScrollBars { get; init; }
}

public sealed record TokenFieldOptions<T>
{
    public required Func<T, string> NameOf { get; init; }       // 問い 49。チップの a11y の名前
    public IReadOnlyList<char> Separators { get; init; } = [];  // 問い 50
    public TokenFromText<T>? FromText { get; init; }            // 問い 69、PR #1212 の問い 17。null は候補だけ
    // ここから下は実装の 5 つ目（PR #1499）で足した。PR #1499 の問い 2 で決定（下の「`@` の欄とトークンの欄の実装で決めた形」）
    public Func<string, T, bool>? Filter { get; init; }          // 欄の文字で絞る。null は絞らない
    public string? Placeholder { get; init; }
    public Func<IReadOnlySignal<T>, Element, Element>? Chip { get; init; }   // 値と消すボタンからチップの根。null は item と消すボタンの横の並び
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public float MaxDropDownHeight { get; init; } = 200;
    public Func<Element, Element>? Panel { get; init; }
    public ScrollBarOptions? ScrollBars { get; init; }
}

public delegate bool TokenFromText<T>(string text, out T value);   // PR #1212 の問い 17。false はチップにしない

// TextEditing（§4.7）に足す。問い 45
public void InsertAtomic(TextSelection range, string text, object? tag);
public IReadOnlySignal<IReadOnlyList<AtomicRange>> AtomicRanges { get; }
public readonly record struct AtomicRange(int Start, int Length, object? Tag);   // 形はPR #1212 の問い 16 で決定

public sealed record NumberBoxOptions   // 欄の名前と、Min・Max を null で「なし」にする形はPR #1212 の問い 4 で決定
{
    public double? Min { get; init; }                        // null は下限なし
    public double? Max { get; init; }
    public IReadOnlySignal<NumberBoxRange>? Range { get; init; }   // 変わる範囲（行 B5 の実装の 7 つ目、PR #1504 の問い 20）。Min・Max と一緒には渡せない
    public double Step { get; init; } = 1;                   // 正で有限でなければ init で ArgumentOutOfRangeException
    public double? LargeStep { get; init; }                  // null は Step の 10 倍（問い 35）
    public bool SpinButtons { get; init; } = true;           // 問い 36
    public bool Wrap { get; init; }                          // 問い 37
    public bool AcceptsExpression { get; init; }             // 問い 17
    public bool Required { get; init; }                      // Field.Required と OR（問い 24）
    public NumberFormatter? Formatter { get; init; }         // 問い 15。Decimal か Percent か Currency。null は窓のロケールの Decimal
    public Func<ReadOnlySpan<char>, double?>? Parse { get; init; }   // 問い 15。渡すと Formatter より先に使う
    public Func<double, string>? Format { get; init; }       // 問い 15
    public Func<NumberBoxButton, Element, Element>? SpinButton { get; init; }   // 増減のボタンの見た目（問い 36）
}

public enum NumberBoxButton : byte { Increase, Decrease }

public readonly record struct NumberBoxRange   // NaN の端と、Min が Max より大きい範囲は、作る時に ArgumentOutOfRangeException
{
    public NumberBoxRange(double? min, double? max);
    public double? Min { get; }
    public double? Max { get; }
}
```

- **変わる範囲と変わる選択肢（行 B5 の実装の 7 つ目、PR #1504 の問い 20 で入れることを決定（[2026-12-21](https://github.com/YUKIKEDA/XylemUI/pull/1504#issuecomment-7901897284)）。下の形の細部は PR #1504 の問い 22〜24 で決定（[2026-12-21](https://github.com/YUKIKEDA/XylemUI/pull/1504#issuecomment-7903490745)））:** PagerControl が、総数が変わっても欄を残すために足した。WinUI の NumberBox の `Minimum`・`Maximum` と ComboBox の項目は、出した後に変えられる（`NumberBox.cpp` 277〜293 行目、`PagerControl.cpp` 419〜440 行目）。Avalonia の `NumericUpDown` の `Minimum`・`Maximum` と `ComboBox` の `ItemsSource` も同じである
  - `NumberBoxOptions.Range` を渡すと、範囲の変化で、箱、文字の欄、打ちかけの文字、フォーカスは残る。値が新しい範囲の外なら範囲の中へ動かす（WinUI の `CoerceValue`、`NumberBox.cpp` 459〜476 行目）。`NumberBoxRange` は、NaN の端と、Min が Max より大きい範囲を、作る時に `ArgumentOutOfRangeException` で拒む（問い 23）。これは WinUI と違う。WinUI は Min と Max が逆になった時、片方をもう片方に寄せる（`NumberBox.cpp` 441〜457 行目の `CoerceMinimum`・`CoerceMaximum`）。XylemUI は、逆の範囲を作れないようにして、今の `Min`・`Max` の検査とそろえた。増減のボタン、Home と End、読み取り、誤りの文、a11y の範囲は新しい端を使う。`Min`・`Max` と一緒に渡すと `ArgumentException` を投げる
  - シグナルの選択肢を受ける `Select` は、選択肢の変化で、箱、値、フォーカスを残す。閉じた箱のキーと文字で探すことは、新しい選択肢をすぐ使う。開いている一覧は、開いた時の選択肢を閉じるまで保ち、行とその上のフォーカスを動かさない（問い 24）。これは WinUI と違う。WinUI の ComboBox は、項目の変化を開いている一覧にもそのまま出す。選ぼうとしている行が手の下で動かないことを取った

`SearchFieldOptions`・`PasswordFieldOptions`・`AutoCompleteOptions<T>`・`InfoLabelOptions`・`EditableLabelOptions` の欄は、下の各部品の項に書く。

**フォームの枠（実装の 1 つ目）**

- **`Field` が関係を付けるノード（問い 8 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** `Field` は Context の鍵 `FieldContext.Current` を置く。包んだ部品は、組み立ての時にそれを引き、自分のフォーカスするノード（NumberBox の欄、行 B12 の区切られた欄の根）を `Attach` で渡す。`Field` は、そのノードに labelled-by（ラベル）、described-by（下の「described-by の順」）、error-message、Invalid、`Required` を付ける。誰も `Attach` しなければ、`control` の要素そのものに付ける。Fluent v9 も、部品が `useFieldControlProps_unstable` で枠から引く形である（`react-field/library/src/components/Field/Field.types.ts` 55〜63 行目）。費用は、組み立ての時に Context を 1 回引くだけである（RadioGroup と同じ形）
  - 包んだ部品が `Attach` を 2 回呼んだ時と、2 つの部品が同じ `Field` に `Attach` した時は、`InvalidOperationException` を投げる（決定（[PR #1212 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））
  - `control` は関数で受け、`Field` が `FieldContext.Current` を置いた文脈の内側で呼ぶ（決定（[実装の 1 つ目の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349)））。Context は Scope の動的な文脈で（§2.13）、組み立て済みの `Element` では、部品が組み立ての時に引けない。Flutter の `FormField` も builder で子を作る（`widgets/form.dart` 538・859 行目）
  - `label` に `default(Element)` を渡すと、ラベル無しの `Field` になり、labelled-by を付けず、`FieldParts.Label` は `null` である（決定（[実装の 1 つ目の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349)））。Fluent v9 の `label` も省ける slot である（`Field.types.ts` 22 行目）
  - `Validation`・`Message`・`ReportProblem` のどれも無い `Field` は、見せるものが無いので知らせのノードを作らず、`FieldParts.Message` は `null` である（決定（[PR #1231 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7627600845)））
  - `Attach` と `ReportProblem` は、`control` の関数が走っている間に呼ぶ。`Field` を作り終えた後に呼ぶと `InvalidOperationException` を投げる（決定（[PR #1231 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7627600845)）。上の「組み立ての時に引く」による）
- **知らせの種類（問い 9 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** 誤りに加えて、警告・成功・種類の無い知らせを `IReadOnlySignal<FieldMessage?>` で持つ。Invalid と error-message は、誤りの時だけ付ける。`Field` は知らせのノードを関係を付けるノードの error-message にずっと持ち、Invalid だけを切り替える。木は Invalid の間だけ error-message を AccessKit に渡す（§4.4.1「error-message を渡す時」）ので、誤りの時だけ付けることは、支援技術から見て保たれる。誤りが出たり消えたりしても関係が変わらず、a11y の段で対象の地図を作り直さない（決定（[PR #1231 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7642583397)）。WAI-ARIA 1.2 §6.7 の "User agents MUST NOT expose aria-errormessage for an object with an aria-invalid value of false."）。Fluent v9 は `validationState?: 'error' | 'warning' | 'success' | 'none'` を持つ（`Field.types.ts` 86 行目）。Flutter・zed・Avalonia は誤りだけである
- **見せる誤りの選び方（問い 25 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** `Field` が見せる誤りは、次の順で最初にあるものである。1. 部品が `FieldContext.ReportProblem` で渡した誤り（NumberBox の「読めない」「範囲の外」、行 B12 の `DateInputProblem`、MaskedTextBox の未完了）。2. `FieldValidation.Error`（アプリの規則と、問い 24 の必須の誤り）。3. `FieldOptions.Message` が `Error` の時のその文。誤りが無ければ、`Message` の警告・成功・種類の無い知らせを見せる。部品は `ReportProblem` を何度でも呼べ、`Field` は呼ばれた順で最初の `null` でない誤りを見せる（決定（[実装の 1 つ目の問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349)）。範囲の欄は始まりと終わりの誤りを別々に渡せる）。部品の誤りがある間は、アプリの規則の誤りを見せない。読めない文字にはアプリの規則に渡す値が無いので、アプリが 2 つを合わせる形は採らない。Avalonia の `NumericUpDown` も、読めない値を部品の中で誤りにする（`NumericUpDown/NumericUpDown.cs` 1133〜1141 行目）
- **必須（問い 24 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** `FieldOptions.Required` は、関係を付けるノードに `SemanticsStates.Required` を付ける。空を自分で調べる部品（NumberBox、行 B12 の日付の欄、MaskedTextBox）は、`FieldContext.Required` と自分の options の `Required` を OR で読み、空の誤りを `ReportProblem` で渡す。`FieldValidation` は、`Field` が必須で値が空の時、規則を呼ばずに行 LC4 の新しい文言で誤りを作る。Flutter の `material_en.arb` に必須の文は無い（322・332・382 行目の誤りの文だけ）ので、文言は英語と日本語だけである。Fluent v9 の `required` は印と `aria-required` だけである（`Field.types.ts` 92 行目、`react-field/library/src/contexts/useFieldControlProps.ts` 107〜111 行目）が、それでは「必須の印があるのに空で通る」欄ができる
  - 空の判定: 値が `null` か、長さ 0 の `string`（決定（[PR #1212 の問い 8](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））。空白だけの文字は空にせず、アプリの規則で扱う
  - 文言: `PrimitiveStrings` の `fieldRequiredError`。英語 "This field is required."、日本語「この項目は必須です。」（決定（[実装の 1 つ目の問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625935900)））。欄の名前は labelled-by で読まれるので、文は欄を名指ししない。Checkbox や Select を包んだ `Field` でも意味が通る
- **`Field` の無い部品の誤り（決定（[PR #1212 の問い 15](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））:** 問い 25 は `Field` に包んだ部品を決めた。`Field` に包まれていない NumberBox・MaskedTextBox・行 B12 の欄は、部品の誤りがある間、自分の関係を付けるノードに Invalid だけを付け、文は出さない。文を見せたいアプリは `Field` で包む。行 B12 の欄の誤りは `Problem` のシグナルでもアプリに届く
- **検証の手助け（問い 23 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** アプリが作る `FieldValidation<T>` は、`Signal<T>` の値、規則 `Func<T, string?>`（`null` を返せば通る）、「いつ見せるか」の上書きを受ける。誤り（`IReadOnlySignal<string?>`）、`Validate()`、`Reset()` を持つ。`Field` に渡すと、近い `Form` に登録され、`Field` が破棄されると外れる。`TextEditing`（§4.7）と同じく、アプリが作った物を渡す形である。Flutter は値と検証の関数を `FormFieldState` に持つ（`widgets/form.dart` 477・579・639 行目）
  - 1 つの `FieldValidation` を 2 つの `Field` に渡すと、2 つ目の組み立てで `InvalidOperationException` を投げる（`TextEditing` と同じ）。`Field` が破棄されると外れ、次の `Field` に渡せる（決定（[PR #1231 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7627600845)））
  - `Validate()` は、包んだ `Field` に部品の誤りがあれば、規則が通っても `false` を返す（決定（[実装の 1 つ目の問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349)））。`Form` を使わない行 B7 の `PromptAsync` と行 B12 の欄が、読めない値で通らないためである
  - 規則が読んだシグナルは、検証を走らせ直さない。走らせ直すのは値の変化だけである
- **いつ見せるか（問い 11・26 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** 既定は「送った時」で、そこで誤りが出た欄は、その後は値が変わるたびに検証し直す。ほかに「打つたび」（値が変わるたび）と「離れた時」（関係を付けるノードからフォーカスが離れた時）を選べる。既定は `Form`（`FormState` の引数）に置き、`FieldValidation` の `timing` が上書きする。どちらも無ければ「送った時」である。「離れた時」に検証した欄は、その結果によらず、その後は値が変わるたびに検証し直す（決定（[実装の 1 つ目の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349)）。Flutter の `onUnfocus` は離れるたびにだけ検証する（`widgets/form.dart` 862〜875 行目）が、それでは直した値が次に離れるまで誤りのまま見える）。フォーカスが関係を付けるノードの中で動いた時と、窓が非アクティブになっただけの時は「離れた時」に数えない（決定（[PR #1231 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7627600845)））。Flutter の既定は `AutovalidateMode.disabled` で（`widgets/form.dart` 885〜909 行目）、`Form.autovalidateMode`（221 行目）と `FormField.autovalidateMode`（616 行目）の両方を持つ。この既定は、行 B7 の `PromptAsync`（[PR #1067 の問い 10](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461)）と同じ形である。ただし、値が変わっても、最後の検証が確かめた値と等しければ検証し直さない（§13.1「日付と時刻の組」の「フォーカスが離れた時と Enter の順」。決定（Issue #1280 のコメント 7652058475））
- **`Form`（問い 12 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** `Form(FormState state, Func<Element> content)` は、`content` の中の `Field` を Context で登録させる。`FormState.Validate()` は、登録された `FieldValidation` を木の順にすべて検証し、部品の誤りか規則の誤りを持つ最初の `Field` の、関係を付けるノードにフォーカスを移して `false` を返す。`Form` は Enter で送る動きを持たない。Enter は 1 行の欄の `OnSubmit` と行 B7 のダイアログの既定のボタンが受け持つ。Flutter の `Form` も送る動作を持たない（`widgets/form.dart` 318・331・360 行目）
  - `Validation` を渡していない `Field` も登録する。部品の誤りがあれば、`Validate()` は `false` を返し、その欄にフォーカスを移す（決定（[実装の 1 つ目の問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349)））。木の順は、関係を付けるノードの木の中の順で、根を共有しないノード（ポップアップの中）同士は登録の順にする（決定（[PR #1231 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7627600845)））
  - 入れ子の `Form` は、内の `Form` の `Field` を内の `FormState` だけに登録する（Context の近い方。決定（[PR #1212 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））
- **`Form` の外の `Field`（問い 27 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** `Form` の外でも、`Field` と `FieldValidation` は全部働く。外での「送った時」は、包んだ欄の送り（1 行の欄の Enter で `OnSubmit` が走った時）か、アプリが `FieldValidation.Validate()` を呼んだ時である。Enter では先に検証し、結果によらず `OnSubmit` を呼ぶ（決定（[実装の 1 つ目の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349)））。`Form` の中の欄の Enter は検証しない。Flutter の `FormField` も `Form` が無くても働く（`widgets/form.dart` 853 行目の `Form.maybeOf(context)?._register(this)`）。行 B7 の `PromptAsync` は、`Form` を使わず、本文の欄を `Field` と `FieldValidation<string>` で包み、肯定のボタンと Enter で `Validate()` を呼ぶ（§13.1「ダイアログとフライアウトの組」の「値を 1 つ聞くダイアログ」）
- **`Reset` と `ClearErrors`（問い 28 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** `FieldValidation` は作られた時の値を覚え、`Reset()` でそれを値のシグナルに書き戻し、誤りと「触った」状態（送った後に変わるたびに検証する状態、離れた時の状態）を消す。`FormState.Reset()` はすべての `FieldValidation` に同じことをする。`FormState.ClearErrors()` は値を変えずに誤りと「触った」状態だけを消す。部品が見つけた誤りは、`Reset` で値が書き戻されると部品が読み直して消す。Flutter の `FormState.reset` も `initialValue` に戻して触った状態を消し（`widgets/form.dart` 331〜337・685〜691 行目）、文字の欄は作られた時の文字を書き戻す（`material/text_form_field.dart` 390・432〜438 行目）。Flutter には `clearError` もある（`widgets/form.dart` 338〜349 行目）。`Reset()` と `ClearErrors()` は、最後の検証が確かめた値も忘れるので、その後の変化では値によらず検証し直す（§13.1「日付と時刻の組」の「フォーカスが離れた時と Enter の順」）
- **並べ方（問い 29 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** Primitive の `Field` は向きを持たない。ラベル・欄・補助の文・知らせを受けて並べる関数 `FieldOptions.Layout` で、外から並べる。`null` は縦に並べるだけの箱である。縦と横の向きは Theme.Fluent の Field が持つ。Fluent v9 は `orientation`（既定は vertical、`Field.types.ts` 71 行目）を持ち、横のラベルの幅 33% はスタイルの値である（`react-field/library/src/components/Field/useFieldStyles.styles.ts` 27〜38 行目）。zed は縦だけである（`crates/ui_input/src/input_field.rs` 176〜180 行目）
  - **`Layout` に渡す形（問い 59 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** Primitive が作った要素を `readonly struct FieldParts` で渡す。中身は `Label`・`Control`・`Message`・`Help`（`Control` のほかは `Element?`）、見せている知らせの種類のシグナル、`Required` である。labelled-by などの a11y の関係は Primitive が付けてから渡し、`Layout` は並べて包むだけにする。`Layout` が `null` なら、縦に［ラベル、欄、知らせ、補助の文］と並べる。Fluent v9 の Field も要素の slot で持ち（`react-field/library/src/components/Field/Field.types.ts` 16〜44 行目）、［label、子、validationMessage、hint］の順に並べる（`renderField.tsx` 23〜32 行目）。Flutter の `InputDecoration` も `Widget?` で受ける（`material/input_decorator.dart` 3010・3098・3224 行目）。文字とシグナルを渡してテーマが要素を作る形では、テーマを書き換えると labelled-by が黙って外れる
- **described-by の順（問い 30 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** described-by は［誤りでない知らせ（問い 9）、補助の文］の順にする。誤りは error-message だけで付け、described-by には入れない。Fluent v9 は `[validationMessageId, hintId, …]` の順である（`useFieldControlProps.ts` 96〜100 行目）。XylemUI の Windows の折り込みは、Invalid の時に error-message を先に、次に described-by を並べる（`src/XylemUI.Core/Accessibility/AccessibilityTree.cs` 1033〜1057 行目の `DescriptionOf`）ので、誤りを described-by にも入れると Windows で 2 回読まれる
- **読み上げ（問い 10 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** 知らせの文のノードは、ライブリージョンを polite（`SemanticsLive.Polite`）にする。`FormState.Validate()` で最初の誤りにフォーカスを移す時は、別に読み上げさせない。フォーカスの移動で、名前と説明（誤りの文）が読まれる。Flutter は `Form` の検証で assertive に読ませる（`widgets/form.dart` 386〜403・430〜435 行目）が、フォーカスを動かさない。XylemUI はフォーカスを移すので、assertive にすると同じ文が 2 回読まれる
- **ほかの部品への使い方（Grill の 10 巡目、Issue #917）:** `Field` は任意の部品を包み、Select・Checkbox・Slider・NumberBox・行 B12 の欄にも使う。行 B2a の部品が見出しを持たないのは、`Field` のラベルが受け持つからである（§13.1「選ぶ組」の「名前」）

**編集の通り道（実装の 2 つ目）**

- **formatter（Grill の 10 巡目、Issue #917。形は問い 7 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** すべての編集（打鍵、貼り付け、削除、元に戻す以外の命令、IME の確定、a11y の SetValue）は、欄の文字のシグナルに書く前に、`TextFieldOptions.Formatters` を順に通す。各 formatter は前の値と後の値（文字と選択、`TextEdit`）を受け、新しい値を返す。返した値の選択は、文字の長さに収める。変換中の文字には効かせず、確定の時に効かせる（§4.7 の `MaxLength` と同じ）。元に戻す履歴には、整形した後の編集を記録する。アプリが文字のシグナルに書いた値は通さない（Flutter も、controller に書いた値には formatter を掛けない）。Flutter は選択を持つ値を受け（`services/text_formatter.dart` 108 行目）、`List<TextInputFormatter>` を順に通す（`widgets/editable_text.dart` 1620 行目）。行 PP1 の `TextEditingValue(Text, Composition)` は選択を持たず、マスクの字を差し込んだ後のキャレットの位置を書けないので、使い回さない
  - **formatter の順（問い 53 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** 10 巡目の「`MaxLength` を最初の組み込みの formatter にする」は、「最初に作る組み込み」という意味にとどめる。formatter を並べる順は、欄ごとに決める。OTP の欄は「`DigitsOnly`（または `Allow`）、`MaxLength`」の順に並べ、貼った「123-456」は、数字でない字が落ちてから N 字で切られて「123456」になる。`MaxLength` を先に通すと「12345」になる。Radix も字を落としてから切る（`packages/react/one-time-password-field/src/one-time-password-field.tsx` 256〜275・383〜395 行目）。input-otp は切ってから、型に合わなければ全体を拒む（`packages/input-otp/src/input.tsx` 294〜298・346〜350 行目）
  - TextField では、`TextFieldOptions.MaxLength` を渡すと、欄が `TextFormatters.MaxLength` を `Formatters` の後に足して通す（決定（[PR #1212 の問い 9](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)）。Flutter も `LengthLimitingTextInputFormatter` をアプリの formatter の後に通す、`material/text_field.dart` 229〜230・1554〜1556 行目）
  - 費用: formatter を付けない欄と、`after` をそのまま返す formatter を付けた欄の 1 打は、口を足す前の main と同じ割り当てである。`TextEdit` は値の型で、`in` で渡すので、そのまま返す formatter は割り当てない。下の「測ること」の 1 で測る
- **組み込みの formatter（問い 34 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** `MaxLength`、文字ごとの述語で残す `Allow(Func<Rune, bool>)`、落とす `Deny(Func<Rune, bool>)`、`DigitsOnly` の 4 つである。`Allow` と `Deny` は、編集で入った文字だけを述語で調べ、落とした文字の分だけ選択を前へずらす。Flutter は正規表現で受ける `FilteringTextInputFormatter.allow`・`deny`（`services/text_formatter.dart` 269・273・299 行目）、`digitsOnly`（428 行目）、`LengthLimitingTextInputFormatter`（445 行目）を持つ。XylemUI の `src/` は `System.Text.RegularExpressions` を使っていないので、正規表現の形は下の「測ること」の 4 で NativeAOT の大きさを測ってから問い直した
  - **正規表現の形（決定（実装の 2 つ目の問い 10、[Issue #1151 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7647096028)））:** 正規表現を受ける多重定義は足さない。正規表現を使いたいアプリは、`Allow`・`Deny` の述語の中で `[GeneratedRegex]` の正規表現を呼ぶ。その書き方を `TextFormatters.Allow` の XML の文書に例として 1 つ載せる（文字をスタックの上で UTF-16 にして `IsMatch(ReadOnlySpan<char>)` に渡すので、割り当てない）。実行時に作る `new Regex(…)` は解析器とインタプリタを連れてきて、実行ファイルを 393 KB 大きくする（下の「測ること」の 4 の結果）。Flutter の `FilteringTextInputFormatter` は、編集の後の文字全体に `allMatches` で掛ける（`services/text_formatter.dart` 365 行目）。同じ形を足すと、入った文字だけを見る `Allow`・`Deny` と別の 2 つ目の絞り方になる。複数の文字にまたがる並びで絞ることは、アプリが自分の formatter で書く
- **内容で伸びる複数行の欄（問い 1 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** `MinLines`・`MaxLines` は、複数行の欄の高さを行の数で決める。間の行数では内容に合わせて伸び、`MaxLines` を超えたら縦にスクロールする。行の高さは欄の文字の行の高さ（§4.6）である。1 行の欄は 2 つを読まない。`MinLines` が 1 未満か、`MaxLines` が `MinLines` 未満なら、init アクセサーで `ArgumentOutOfRangeException` を投げる。Avalonia は `MinLinesProperty`・`MaxLinesProperty`（`TextBox.cs` 153・147 行目）、Flutter は `minLines`・`maxLines`（`widgets/editable_text.dart` 1327・1279 行目）で持つ。別の Primitive にすると、IME・formatter・a11y の口を 2 つの入口に持つことになる
  - 既定の値（決定（[実装の 2 つ目の問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646785764)））: 既定の `MinLines = 1`・`MaxLines = null` では、行の数の上下限を掛けず、欄は今までどおり行の高さになる。違いが出るのは、1 行の文字がすべて、スタイルのフォントより行の低い代替フォントで描かれる時だけである。Avalonia も、`MinLines` が 0 より大きい時だけ高さを計算する（`TextBox.cs` 2729 行目。既定は 0、153〜154 行目）。上下限を掛ける欄は、文字の形を作るたびにスタイルのフォントの 1 行を引く
- **欄の前後の付属物（問い 2 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** TextField の箱の中に、前と後の枠（`Leading`・`Trailing`）を置く。枠を押すと欄がフォーカスを取る（枠の中のフォーカスできるノードを押した時は、そのノードの規則のとおり）。見せるボタン・消すボタン・NumberBox の増減のボタンも、部品がこの枠に置く。Avalonia は `InnerLeftContent`・`InnerRightContent`（`TextBox.cs` 243・249 行目）で持ち、見せるボタンと消すボタンもここに入る（Fluent のテーマの `TextBox.xaml` 251〜255・273 行目）。Flutter は `prefix`・`suffix`・`prefixIcon`・`suffixIcon`（`material/input_decorator.dart` 633〜636 行目）、Fluent v9 は `contentBefore`・`contentAfter`（`react-input/library/src/components/Input/Input.types.ts` 24・27 行目）で持つ。任意の部品を包む `InputGroup` は持たない
  - 木の形（決定（[実装の 2 つ目の問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646393623)））: `Leading` か `Trailing` を渡した時だけ、役の無い外の箱に［前の枠、欄、後の枠］を横に並べて返す。どちらも無い欄の木は変えない。外の箱は押してもフォーカスを取らず（`.KeepsFocusOnPress()`）、枠を押すと欄にフォーカスを移す。欄を包む `Field` には、外の箱でなく欄を渡す（`FieldContext.Attach`）。Fluent v9 の Input も、root の中に［contentBefore、input、contentAfter］を並べる（`react-input/library/src/components/Input/renderInput.tsx` 14〜18 行目）
- **飾りの口（Grill の 10 巡目、Issue #917）:** 欄の文字から計算する飾り（マスクの空きの字、メンションの色）を書く口を `TextFieldOptions` に足す（Flutter の `buildTextSpan`）。3 巡目で、使う側が決まった。MaskedTextBox の空きの字は欄の文字に入れず、この口で描く（問い 56）。メンションは入れた文字のまま見せ、この口で色を付ける（問い 46）。飾りは、値を書いた後、欄が文字の葉を書き直す時に（同じ配送の中で、layout の前に）、確定した値と不可分の範囲から計算する（問い 47 の 5。文言は実装の 2 つ目の問い 11 で直した）。口の形は、`TextFieldOptions.Decorate`（`TextDecorator?` の委譲。`null` は飾りなし）にし、委譲は確定した文字と不可分の範囲と書き手を受ける。書き手は、文字の範囲に §4.8 の `SpanStyle` を付ける `Style(start, length, in SpanStyle)` と、値に入らない見せるだけの文字を置く `Ghost(index, string, in SpanStyle)` の 2 つを持つ。`Ghost` の文字は、キャレット・選択・当たり判定・IME の写し・a11y の値に入らない（決定（[PR #1212 の問い 14](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））。Flutter の `buildTextSpan` も、書いた後の値から呼ぶ（`widgets/editable_text.dart` 5955〜5960・6093〜6097 行目）
- **1 つの編集の順（問い 47 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** 1 つの編集を、次の順に通す。1. 不可分の範囲に触れる Backspace・Delete・単語の削除を、範囲の全体に広げる。2. formatter の列に通す。3. 差分で範囲をずらすか外す。4. 値を書く。5. 飾りは、値を書いた後、欄が文字の葉を書き直す時に（同じ配送の中で、layout の前に）、確定した値と範囲から計算する（文言は実装の 2 つ目の問い 11 で事実に合わせて直した。[Issue #1151 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7648963621)。文字の葉の書き手は Effect の中で走る）。formatter には押したキーが分からないので、範囲の扱いを組み込みの formatter にはしない。広げる前に formatter を通すと、formatter が範囲の一部だけを消す編集を見る。Flutter は formatter を値を書く前に通す（`widgets/editable_text.dart` 4713〜4729・4751 行目）。zed は範囲の判定を編集の手前で行う（`crates/editor/src/display_map/fold_map.rs` 1079〜1090 行目、`movement.rs` 39〜47・66〜73 行目、`editor.rs` 5248〜5293 行目）
- **キャレットと選択の端（決定（[実装の 2 つ目の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646393623)））:** キャレットと選択の端は、不可分の範囲の内側に止まらない。字や単語の単位で前へ動くと範囲の終わりへ、後ろへ動くと範囲の頭へ出る。押下は、近い方の端へ寄せる（同じ距離なら頭）。ダブルクリックの単語は、重なる範囲を含むまで広げる。ドラッグで動く端と行の上下の移動も、押下と同じく近い方の端へ寄せる（決定（[#1272 の問い A・B](https://github.com/YUKIKEDA/XylemUI/pull/1272#issuecomment-7650599373)）。Flutter・Avalonia・WinUI は、どれも押下と同じ当たり判定で着地点を決め、向きを見ない）。アプリが決めた選択は、文字を含む選択なら、切った範囲を含むまで外へ広げ（WinUI の `TextSelection` の正規化と同じ）、キャレットだけなら近い方の端へ寄せる（決定（同じ答え））。zed も fold の内側の位置を向きに応じて fold の端へ寄せる（`crates/editor/src/display_map/fold_map.rs` 1078〜1095 行目）
- **Ghost の描き方（決定（[実装の 2 つ目の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646393623)））:** `Ghost` の文字は、その位置の字の前に描き、その位置のキャレットは Ghost の前に立つ。Ghost の中の位置を押すと、Ghost の位置に移る。選択の中の Ghost は選択の色で描く。コピーには入らない。選択の頭の位置にある Ghost は選択に入れ、終わりの位置にある Ghost は入れない（決定（[#1272 の問い A・B](https://github.com/YUKIKEDA/XylemUI/pull/1272#issuecomment-7650599373)）。位置 p の Ghost は、選択 [s, e) で s ≤ p < e の時に選択の色で描く。Flutter・Avalonia・WinUI のインラインの要素と同じ半開区間で、選択の帯もそこで切れる）
- **a11y の SetValue（決定（[実装の 2 つ目の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646393623)））:** 支援技術の SetValue は、利用者の編集として文字の全体を置き換える。formatter（`MaxLength` を含む）を通し、元に戻す 1 回分にし、1 行の欄は最初の行だけを残す。Flutter も a11y の set text を利用者の編集として通す（`rendering/editable.dart` 1409〜1417 行目）
- **formatter の値の確かめ（決定（[PR #1272 の提案 1](https://github.com/YUKIKEDA/XylemUI/pull/1272#issuecomment-7649371657)））:** formatter が文字の null な値を返したら、欄は `InvalidOperationException` を投げ、文字を変えない。文字の外を指す選択は文字の長さに丸め、次の formatter には丸めた値を渡す
- **組み込みの formatter が見る「入った文字」（決定（[PR #1272 の提案 2](https://github.com/YUKIKEDA/XylemUI/pull/1272#issuecomment-7649371657)））:** `Allow`・`Deny`・`MaxLength` が見るのは、前と後の値の違う所である。共通の前の部分は、前と後のどちらの選択の始まりも越えない所で止め、共通の後の部分も、どちらの選択の終わりより前へは伸ばさない（`EditSpan.Of`）。同じ字の並ぶ所で打った字を、打った位置で見つけるためである
- **`InsertAtomic` の例外（決定（[PR #1272 の提案 3](https://github.com/YUKIKEDA/XylemUI/pull/1272#issuecomment-7649371657)））:** 欄に渡す前の `TextEditing` の `InsertAtomic` は `InvalidOperationException` を投げる。文字の外の範囲には `ArgumentOutOfRangeException`（ParamName は `range`）、空の文字には `ArgumentException`、null の文字には `ArgumentNullException` を投げ、どれも文字を変えない
- **`InsertAtomic` と formatter（決定（[実装の 2 つ目の問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646393623)））:** `TextEditing.InsertAtomic` は formatter を通さない。アプリが入れる範囲の文字を formatter が変えると、範囲と文字が合わなくなる。アプリの編集なので、候補の一覧を開く利用者の編集としては数えない（決定（[実装の 2 つ目の問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646785764)）。アプリが文字を書いた時と同じ扱いである。Flutter も、利用者の入力の道（`_formatAndSetValue`）だけで `onChanged` を呼び、controller に書いた値では呼ばない（`widgets/editable_text.dart` 4703・4764〜4766 行目）。数えると、候補を選んだ直後に一覧が開き直す）
- **整形した確定を入力メソッドに伝え直す（決定（[実装の 2 つ目の問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646785764)））:** 入力メソッドが確定した文字を formatter（`MaxLength` を含む）が変えたか拒んだ時は、入力メソッドの写し（確定した文字を入れた文字）と欄の文字の差分を伝える（§4.7「アプリが OS に伝えること」）。`MaxLength` で切った時だけでなく、formatter 全体に広げる。Flutter も、整形した後の値が入力メソッドの知る値と違えば送り直す（`widgets/editable_text.dart` 4016〜4025 行目の `_updateRemoteEditingValueIfNeeded`）。伝えないと、落とした字が入力メソッドの写しに残る

**検索の欄・AutoComplete・打てる ComboBox（実装の 5 つ目）**

- **検索の欄（問い 4 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** TextField の上に作る別の Primitive `SearchField` である。役は SearchBox で、`Trailing` に消すボタンを置く。消すボタンは Tab で止まらず、押すと文字を空にして欄にフォーカスを残す。Enter で `OnSubmit` を呼ぶ。Fluent v9 の消すボタンは `tabIndex: -1`（`react-search/library/src/components/SearchBox/useSearchBox.tsx` 143〜147 行目）、Avalonia は `Focusable=False`（`TextBox.xaml` 35〜38 行目）である。行 B2b が部品として使うので、`TextFieldOptions.Kind` の形は採らない
  - `SearchFieldOptions` は `Placeholder`・`OnSubmit`・`ReadOnly`（下の「検索の欄の細部」）・`Editing`（§4.7）と、消すボタンの見た目の口 `ClearButton`（`Func<Element, Element>?`）を持つ。消すボタンは欄にフォーカスがある間だけ出し（問い 65 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）、文字が空の間も隠す（決定（[PR #1212 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)）。Avalonia 12.1.4 の Fluent のテーマも、`:focus:not(TextBox:empty)` の時だけ出す。`src/Avalonia.Themes.Fluent/Controls/TextBox.xaml` 270 行目）
- **候補の一覧を付けた欄の役（問い 5 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)。行 PP1 の 1 巡目の 11 が残した問い）:** 一覧を付けた欄（AutoComplete、`.CandidateList` を付けた検索の欄）は役 ComboBox にし、Expanded・controls・active-descendant を持たせる（§7.3「ポップアップの 3 つの種類」の a11y）。一覧の無い検索の欄だけを SearchBox にする。APG は combobox の役を値の欄に付ける。外を Group にして中を Edit にする形（WinUI の `AutoSuggestBoxAutomationPeer_Partial.cpp` 75 行目、Avalonia の `AutoCompleteBoxAutomationPeer` 40 行目）は、開閉が Group に付き、行 PP1 で決めた欄の Expanded と controls の形とずれる
- **Esc（問い 6 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** 一覧が開いていれば、閉じるだけにする（行 PP1 の `TextField && candidates` の行）。閉じている検索の欄では文字を消す。AutoComplete では何もしない。何も消さない時（文字が空の検索の欄、閉じた AutoComplete）は止めずに外へ通し、行 B7 のダイアログの取り消しへ届ける。APG は、閉じている時に Esc で欄を消すことを「任意」としている。行は、検索の欄の部品の文脈の `escape`（§7「既定のキーと動作」の、変換していない欄の Esc）である
- **候補を選んだ時（問い 31 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** 検索の欄では、候補を選ぶと（Enter か押下）、`TextOf` で文字を書き、`onChoose` を呼び、続けて `OnSubmit(text)` も呼ぶ。AutoComplete と打てる ComboBox は、選ぶだけで送らない。WinUI の `AutoSuggestBox` も、Enter で選んだ候補を `SubmitQuery` に渡し（`AutoSuggestBox_Partial.cpp` 1149〜1157 行目）、`QueryText` と `ChosenSuggestion` を一緒に渡す（857〜872 行目）
- **一覧が開いている時の Tab（問い 32 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** AutoComplete・検索の欄・`@` の欄とも、Tab は候補を選ばずに一覧を閉じ、フォーカスを次へ進める。欄の文字は変えない。行 PP1 で、`TextOf` は選んだ時だけ書くと決めたので、結果は WinUI と同じになる。WinUI は Tab で打った文字に戻して閉じる（`AutoSuggestBox_Partial.cpp` 1127〜1146 行目）。Avalonia は Tab を扱わず、フォーカスを失った時に閉じる（`AutoCompleteBox/AutoCompleteBox.cs` 700〜748・765〜767 行目）。zed のエディタは Tab で候補を入れる（`assets/keymaps/default-windows.json` 844 行目）
- **検索の欄の細部（実装の 5 つ目の 1 つ目）:**
  - 消すボタンは、欄にフォーカスがあり文字が空でない間だけ出す。Flutter の `SearchAnchor` の消すボタンも、文字がある時だけ出る（`material/search_anchor.dart` 1048〜1054 行目）。パスワードの欄の見せるボタンと同じく、フォーカスの無い欄には出さない。名前は Flutter の `clearButtonTooltip`（「Clear text」、「テキストを消去」）で、行 LC4 の辞書に足す（`material_en.arb` 24 行目、82 言語）
  - 消すボタンと Esc は、すべて選んで後ろを消すユーザーの編集で文字を空にする。1 回の取り消しで戻る。Fluent v9 の `SearchBox` も、消すボタンで `onChange` を呼び、欄にフォーカスを戻す（`react-search/library/src/components/SearchBox/useSearchBox.tsx` 90〜99 行目）
  - 読み取り専用の欄（`SearchFieldOptions.ReadOnly`）と、変換している間は、消すボタンを隠し、Esc は文字を消さずに通す。変換中の Esc は欄と入力メソッドが受ける（PR #1482 のレビューの O1）
  - キーの行は、部品の文脈 `SearchField` の `escape` → `search::Clear` である（§7「既定のキーと動作」の表）。`TextField && candidates` の行より前に足すので、一覧が見えている間は `candidates::Close` が勝つ
  - `SearchFieldOptions` は `Placeholder`・`OnSubmit`・`ReadOnly`・`Editing`（`.CandidateList` に渡す `TextEditing`）と、消すボタンの見た目の口 `ClearButton`（`Func<Element, Element>?`）を持つ。`PasswordFieldOptions` と同じ形である
  - `.CandidateList` は、`Trailing` のある欄（`SearchField` が返す行）にも付けられる。一覧は行に付けて置き、行と同じ幅を最小の幅にする。WinUI の `Popup.PlacementTarget` と同じく、置く相手（内部の `PopupOptions.PlacementTarget`）とアンカーを分けるので、アンカーは中の欄のままで、Expanded・controls・active-descendant とキーは欄が持つ
  - `.CandidateList` を付けた欄は、役 ComboBox と内部の状態 `Editable` にし、AccessKit には `EditableComboBox` で渡す（§4.4.1 の役の表）。APG の combobox と同じく、文字は値で、名前にはたたまない。子の節も持たない
  - 候補を選んだ時の `OnSubmit(text)` は、`TextOf` が書いた文字を渡す。欄の送信は、欄の中の文字でなく文字の Signal を読む（同じバッチでアプリが書いた文字が、欄に届く前でも送られる）。ほかの時は、欄が見せる文字と同じである。利用者の編集は formatter と `MaxLength` を通してから Signal に書き、アプリが書いた文字はどちらも通さない（上の「formatter」）。違うのは変換中の文字だけで、それは Signal に入らない（PR #1482 のレビューの O2）
- **打てる ComboBox（問い 3 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** AutoComplete に「開くボタン」と「絞らない」設定を足して作る。Select は選ぶだけの部品のままにする。AutoComplete は行 PP1 の `CandidateList` の上に作るので、フォーカスと IME は欄に残る。Flutter も、選ぶだけの `DropdownButton` とは別に、文字の欄を持つ `DropdownMenu<T>` を置く（`material/dropdown_menu.dart` 176・366 行目）。Select に `Editable` を足す形（Avalonia の `ComboBox.IsEditableProperty`、`ComboBox.cs` 47 行目。WinUI の `ComboBox::IsEditable`、`ComboBox_Partial.cpp` 182 行目）は、formatter・IME・`TextEditing` の道を Select にもう 1 つ通すことになる
  - `AutoCompleteOptions<T>` は、`Placeholder`、`Filter`（`null` は絞らない。行 PP1 の `CandidateListOptions.Filter` に渡す）、`DropDownButton`（`bool`。開くボタンを `Trailing` に置く）、開くボタンの見た目の口 `DropDownButtonLook`（`Func<Element, Element>?`。検索の欄の `ClearButton` と同じ形）、行 PP1 の `Placement`・`MaxDropDownHeight`・`Panel`・`ScrollBars` を持つ。選んだ項目（下の「値」）は options でなく、`AutoComplete` の多重定義の引数 `Signal<T?> selected` で受け、値型用（`where T : struct`）と参照型用（`where T : class`）の 2 つにする。options の 1 つの欄では、制約の無い `T` の `T?` が値型で「無し」を表せない（決定（[実装の 5 つ目の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7886665752)）。Accordion の `Signal<TKey?> expanded` と同じ形）。開くボタンは Tab で止まらず、Alt+Down と F4 で一覧を全部開く（Select と同じキー）（決定（[PR #1212 の問い 6](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））
  - 開くボタンとキー（決定（[実装の 5 つ目の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7886665752)））: キーの行は、`DropDownButton` がオンの時だけ欄に足す部品の文脈 `EditableComboBox` の `alt-down`・`alt-up`・`f4` → `select::Toggle` で、閉じていれば一覧を全部開き、開いていれば閉じる。WinUI の `ComboBox` も、開いている時は Alt と矢印か F4 で閉じ、閉じている時は開く（`ComboBox_Partial.cpp` 2900〜2906・3098〜3103 行目）。全部を開いた一覧は、利用者の次の編集まで `Filter` を使わない（Flutter の `dropdown_menu.dart` 1098〜1112 行目）。開くボタンは役 Button で、名前は Fluent v9 と同じ「Open」/「開く」（新しい鍵 `openButtonLabel`。英語と日本語だけ。Fluent の `useComboboxExpandIconSlot.tsx` 56〜68 行目。Flutter の `DropdownMenu` のボタンは名前を持たない）。押すとフォーカスを欄へ移してから開く（Fluent の `useCombobox.tsx` 145〜186 行目）。一覧を置く相手の行（ボタンを含む）の押下は、種類 2 の「欄の押下」と同じく中として扱う（§7.3）ので、開いている時の押下は一覧を閉じるだけになる。打った文字に合う候補が無く、一覧が開いたまま隠れている時（行 PP1 の「0 件の時」）は、閉じているものとして扱い、最初の押下と Alt+Down で全部の候補を見せる（#1490 のレビューの B1）
  - 選んでも送らない（問い 31）。閉じている時の Esc は外へ通す（問い 6）
- **打てる ComboBox の値（問い 33 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** 値は、文字の `Signal<string>` と、選んだ項目の `Signal<T?>`（`AutoComplete` の多重定義の引数 `selected`。値型用と参照型用の 2 つ。上の「打てる ComboBox」）の 2 つである。文字が変わるたびに、`TextOf(項目)` が文字と Ordinal で一致する最初の項目を書き、無ければ `null` を書く。比べ方を Ordinal にするのは、`InvariantGlobalization` で動かすことと、行 LC2 の「並べ替えは Ordinal」に合わせるためである。Avalonia の `ComboBox` は、`IsEditable` の時に合う項目を `SelectedItem` に書き（`ComboBox.cs` 683〜712 行目）、比べ方は `CurrentCultureIgnoreCase` である。WinUI は `TextSubmitted` を出す（`ComboBox_Partial.cpp` 2529・4313 行目）。Flutter の `DropdownMenu` は、文字の controller と `onSelected(T?)` を別に持つ（`dropdown_menu.dart` 429・458 行目）

**NumberBox（実装の 3 つ目）**

- **値と確定（Grill の 12 巡目、Issue #927）:** 値は `Signal<double?>` で、Enter とフォーカスが離れた時に確定する。確定で読むのは、利用者が値の文字から変えた文字だけである。値の文字のままなら読まないので、書式より桁の多いアプリの値（Step 1 で 3.14159）や範囲の外のアプリの値は、Tab で通り過ぎても書いたままで、誤りにもならない。ただし、空の必須の欄の誤りは出す（PR #1403 のレビューの B1）。Fluent v9 も、blur で確定するのは打った後の文字だけである（`useSpinButton.tsx` 154〜157・186〜188・240〜245 行目）。WinUI はフォーカスが離れるたびに文字を読み直す（`NumberBox.cpp` 431〜433・478〜512 行目）が、既定の書式は値を丸めず、値を範囲に収めてから見せる（256 行目の `CoerceValue`）ので、この食い違いは起きない。解けない文字は消さずに残し、部品の誤り（問い 25）にして Invalid にする。役は SpinButton である。スクロールする箱の中では、ホイールはフォーカスがある時だけ値を変える（Avalonia の `ButtonSpinner.cs` 204 行目）
- **範囲の外（問い 13 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** 打った値が範囲の外なら、丸めずに部品の誤りにして Invalid にする。矢印・PageUp・PageDown・ホイール・増減のボタンで動かす時は、範囲で止める（`Wrap` の時は下の「端で回る」）。Avalonia は既定で丸めず、範囲の外を誤りにする（`NumericUpDown.cs` 47・724〜729・1211〜1223 行目）。APG は範囲の外で aria-invalid にすると書く。Fluent v9 は動かす時に範囲で止める（`react-spinbutton/library/src/components/SpinButton/useSpinButton.tsx` 128・135 行目）。WinUI の既定（`InvalidInputOverwritten`、`NumberBox.cpp` 459〜475 行目）と zed v1.25.3（`crates/settings_ui/src/components/number_field.rs` 502・730 行目）は範囲に丸めるが、12 巡目の「解けない文字は Invalid」と行 B12 の「範囲の外の日は Invalid」に揃える
- **解析と書式（問い 15・16 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)、[1 巡目の残り](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476450391)）:** 行 LC2 の `NumberFormatter`（Decimal・Percent・Currency）を `Formatter` で受ける。既定は窓のロケールの Decimal で、小数の桁は `Step` から決める（Fluent v9 も `step` から決める、`react-spinbutton/library/src/components/SpinButton/SpinButton.types.ts` 89〜92 行目）。`Parse` と `Format` の関数を渡すと、`Formatter` の代わりにそれを使う（単位付きの「12 px」や 16 進の欄）。WinUI は `INumberFormatter2`・`INumberParser` を差し替えられ（`NumberBox.cpp` 494〜497 行目）、Avalonia は `TextConverter` などを持つ（`NumericUpDown.cs` 53・59・89・102 行目）
  - 通貨（問い 16）: `NumberFormatter` に、通貨の書式の `TryParse` を足した（NumberBox の PR、§4.11「解析」）。前は `InvalidOperationException` を投げていた。Avalonia の `NumericUpDown` は、既定で `NumberStyles.Any`（`AllowCurrencySymbol` を含む）と今のカルチャの `NumberFormatInfo` で解析する（`NumericUpDown.cs` 53〜54・89〜90・1176 行目）。WinUI の `CurrencyFormatter` は `INumberParser` を実装し、NumberBox は formatter を parser として呼ぶ（`NumberBox.cpp` 494〜497 行目）。受ける記号は、ロケールの標準の記号・narrow の記号・ISO 4217 のコードで、記号は無くてもよく、位置はロケールのパターンの前か後ろである（決定（[PR #1212 の問い 10](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））
- **式（問い 17 で決定、[1 巡目の残り](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476450391)）:** `AcceptsExpression`（既定はオフ）を持つ。オンの時は、確定の時に四則と累乗と括弧の式を計算する。WinUI だけが持ち、既定は false である（`NumberBox.idl` 91〜92 行目）。Flutter 3.47.8 には数値の欄の部品そのものが無く、zed（`number_field.rs` は `parse::<T>()`）、Avalonia、Fluent v9 は持たない。文法は WinUI の `NumberBoxParser.cpp` のもの（12〜73 行目の字句、95〜107 行目の優先順位、182〜253 行目の計算）を写し、数は欄の解析（`Formatter` か `Parse`）で読む。0 で割った時と、計算できない式は、部品の誤り「読めない」にする（決定（[PR #1212 の問い 11](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））。式の解析の NativeAOT の大きさを下の「測ること」の 3 で測り、重すぎたら問い直す
- **キー（12 巡目と問い 14・35 で決定。修飾キーは [PR #1212 の問い 12](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046) で決定）:** WAI-ARIA APG の「Spinbutton Pattern」の Keyboard Interaction を元にする。部品の文脈は `NumberBox`（欄の `TextField` に足す）である

  | キー | 働き | 上流 |
  | --- | --- | --- |
  | Up・Down | `Step` だけ増減する。今の文字が読めればその値から、読めなければ今の値から動かす。Shift・Ctrl・Alt を見ない | APG の Up Arrow・Down Arrow。Fluent v9（`useSpinButton.tsx` 198〜203 行目）と WinUI（`NumberBox.cpp` 538〜547 行目）も修飾キーを見ない |
  | PageUp・PageDown | `LargeStep`（既定は `Step` の 10 倍）だけ増減する（問い 35）。修飾キーを見ない | APG の Page Up・Page Down（任意）。WinUI の `LargeChange` は決まった 10（`NumberBox.idl` 47〜52 行目）、Fluent v9 は `stepPage = 1`（`useSpinButton.tsx` 73〜74 行目）。`Step` が 0.1 の時に 10 では 100 刻みになる |
  | Home・End | Shift が無く、`Min`・`Max` がある時だけ、その値にする。無い時と Shift の時は欄の行の端へ移る（§4.9 のキーの表） | APG の Home・End（「最小があれば」）。Fluent v9 も Shift の無い時と min・max がある時だけ（`useSpinButton.tsx` 212〜217 行目）。WinUI は扱わない（`NumberBox.cpp` 533〜558 行目） |
  | Enter | 今の文字を確定する。止めない（行 B7 の既定のボタンへも届く） | 12 巡目 |
  | Esc | 確定していない文字があれば、今の値の文字に戻して止める。無ければ止めずに外へ通す（問い 14） | WinUI は Esc で `UpdateTextToValue` を呼ぶ（`NumberBox.cpp` 562〜575 行目）。Fluent v9 も Esc を扱う（`useSpinButton.tsx` 221 行目） |
  | ホイール | フォーカスがある時だけ `Step` だけ増減する | 12 巡目 |

  - Up・Down・PageUp・PageDown・Home・End で値を動かした時は、確定を待たずに値のシグナルに書き、欄の文字を書式で書き直す。読めない文字があったら、その誤りを消す
- **増減のボタン（問い 36 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** 既定で出す（`SpinButtons = true`）。ボタンは `Trailing` に置き、Tab で止まらず、押してもフォーカスを欄に残し（`.KeepsFocusOnPress()`、§4.9）、行 B1 の RepeatButton にする。見た目と置き方はテーマが `SpinButton` で決める。Avalonia は既定で出す（`ButtonSpinner.cs` 32〜33 行目）。WinUI の既定は `Hidden`（`NumberBox.idl` 83 行目）。APG は「ふつう、フォーカスできるのは文字の欄だけ」とする
- **端で回る（問い 37 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** `Wrap`（既定オフ）は、`Min` と `Max` が両方ある時だけ、端を越えた増減を反対の端へ回す。WinUI の `IsWrapEnabled` は既定 false である（`NumberBox.idl` 87〜89 行目、`NumberBox.cpp` 607〜622 行目）。Avalonia・Fluent v9・zed には見当たらない
- **a11y の値の文字（問い 38 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** 役 SpinButton の節に、数の値と範囲に加えて、書式で整えた文字（`50 %`、通貨の記号付き）を値の文字として出す。Fluent v9 は表示の値を `aria-valuetext` に入れ（`useSpinButton.tsx` 354〜356 行目）、APG は「数が分かりにくい時は `aria-valuetext` を付ける」とする。数だけでは、0.5 が画面の「50 %」と食い違う
- **小数の桁と丸め（決定（[実装の 3 つ目の問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7845529503)））:** 既定の書式（窓のロケールの Decimal）は、小数の桁の最小と最大を `Step` の小数の桁にする。`LargeStep` の桁のほうが多い時は、その桁にする（Step 1、LargeStep 0.5 なら 1 桁。PR #1403 のレビューの O4）。読んだ値と、矢印・ホイール・ボタンで動かした値は、その桁に丸める（中央は 0 から遠い側へ）。Fluent v9 も `step` から precision を求め（`useSpinButton.tsx` 83〜85 行目）、確定と増減で `precisionRound` を通す（249・255・256・277 行目）。WinUI の既定の formatter は `FractionDigits(0)` を最小に置くだけで値を丸めない（`NumberBox.cpp` 105〜113 行目）が、0.1 を足し続けた浮動小数の誤差が値に残る。`Formatter` や `Format` を渡した時も、値は `Step` の桁に丸める（通貨の欄は `Step = 0.01` にする）
- **空の欄からの増減（決定（[実装の 3 つ目の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7845529503)））:** 値が無く文字も読めない時、矢印・ホイール・ボタンは `Min`（無ければ 0）から 1 段動かし、範囲で止める。Fluent v9 と同じである（`useSpinButton.tsx` 126〜131 行目）。WinUI は値が NaN の時に何もしない（`NumberBox.cpp` 599〜606 行目）
- **端のボタン（決定（[実装の 3 つ目の問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7845529503)））:** `Wrap` で回らない時、値が `Max` 以上なら増やすボタンを、`Min` 以下なら減らすボタンを Disabled にする。WinUI（`NumberBox.cpp` 680〜708 行目）と Fluent v9（`useSpinButton.tsx` 312〜336 行目の `atBound`）も端で無効にする。値が無い時はどちらも使える
- **誤りの文言（決定（[実装の 3 つ目の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7845529503)））:** 読めない時は「Enter a number.」（「数値を入力してください。」）である。日付の「Invalid format.」は形式の誤りで、意味が違う。範囲の外は、行 B12 の `dateOutOfRangeError` と同じ並び（読んだ値、最小、最大）で、範囲の形ごとに 3 つの文にする: 「{value} is outside the range {min} to {max}.」（「{value} は範囲（{min}〜{max}）の外です。」）、「{value} is less than the minimum {min}.」（「{value} は最小値（{min}）より小さい値です。」）、「{value} is greater than the maximum {max}.」（「{value} は最大値（{max}）より大きい値です。」）。数は欄の書式で書く。空の必須の欄は §13.1「必須」の文である
- **キーの文脈の行（実装の 3 つ目）:** Up・Down・PageUp・PageDown は、Shift・Ctrl・Alt のすべての組み合わせの行を `NumberBox` の文脈に置く（修飾キーを見ない）。Home・End は修飾キーの無い行だけで、`Min`・`Max` が無い時は動作を受けず、キーマップが次の行（欄の行の端への移動）を試す。Esc は `numberbox::Revert`、パスワードの欄の Alt+F8 は `password::ToggleReveal` である。Enter は欄の `text::Submit` を NumberBox が先に受けて読み、止めずに外へ通す
- **型（12 巡目）:** 値を数の型の総称にする案に戻る時は、その前に NativeAOT のサンプルの大きさを、総称と `double` の 1 つの型で測る（`aot.mdc`）

**パスワードの欄（実装の 3 つ目）**

- **形（12 巡目）:** 見せるボタンで切り替える。見せている間も、コピーと IME は止めたままにする。Caps Lock の警告は持たない。部品は TextField（`Password = true`）の上の Primitive `PasswordField` で、`Trailing` に見せるボタンを置く（決定（[PR #1212 の問い 5](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））
- **戻す時機（問い 18 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** 欄がフォーカスを失ったら、伏せ字へ戻す。Avalonia は `OnLostFocus` で戻し（`TextBox.cs` 1165 行目）、WinUI は見せるボタンをフォーカスがある間だけ出す（`PasswordBox.cpp` 619〜627 行目）。zed は戻さない（`crates/ui_input/src/input_field.rs` 206〜225 行目）
- **a11y（問い 19 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** 見せている間も、役は PasswordInput（§4.4.1。Edit に内部の状態 `Password`）のままにし、値を出さない。WinUI の `PasswordBoxAutomationPeer` は `IsPasswordCore` がいつも TRUE で、値も出さない（`PasswordBoxAutomationPeer_Partial.cpp` 76〜85 行目）。Avalonia は伏せ字の時も値を出す（`Automation/Peers/TextBoxAutomationPeer.cs` 16 行目）が、それでは a11y の値からパスワードが読める
- **見せるボタンのキーとポリシー（問い 20 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** 見せるボタンは Tab で止まらない（Avalonia の `TextBox.xaml` 38・74〜76 行目の `Focusable=False`）。キーボードでは Alt+F8 で切り替える。WinUI は Alt+F8 を押している間だけ見せる（`PasswordBox_Partial.cpp` 349〜389 行目）が、切り替えに読み替える。Windows のグループポリシー `CredUI\DisablePasswordReveal` が立っていればボタンを出さず、Alt+F8 も受けない。WinUI もポリシーを読む（`PasswordBox.cpp` 584〜611 行目）。読むために、Core の内部の `IPlatformSettings` に値を 1 つ足す。読むのは窓を作る時と `WM_SETTINGCHANGE` の時である（決定（[PR #1212 の問い 5](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））
- **見せるボタンの名前（問い 39 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** 名前は「パスワードを表示」で固定し、状態は Pressed で伝える。行 LC4 の文言は英語と日本語だけである。APG のボタンのパターンは "it is critical the label on a toggle does not change when its state changes." と書く。zed のツールチップは状態で文を変える（`input_field.rs` 218 行目）
- **見せるボタンを出す条件（問い 40 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）:** 欄にフォーカスがあり、そのフォーカスの間に利用者が空から打ち始めた時だけ出す。前から入っていたパスワード（保存された値、アプリが書いた値）は見せられない。WinUI は、フォーカスを得た時に出せない状態にし（`PasswordBox.cpp` 574〜579 行目）、空から文字が入った時だけ出せるようにする（366〜378 行目）。Avalonia の「空でなく、1 行で、読み取り専用でなければ出す」（`TextBox.xaml` 251 行目）では、席を外した間に保存されたパスワードを他人が見られる

- **`PasswordFieldOptions`（決定（[実装の 3 つ目の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7845529503)））:** 検索の欄の `SearchFieldOptions` と同じ形で、`Placeholder`・`OnSubmit`・`MaxLength` と、見せるボタンの見た目の口 `RevealButton`（`Func<Element, Element>?`）を持つ。`TextFieldOptions` をそのまま渡す形は、アプリが `Password` や `Trailing` を上書きして部品を壊せるので採らない
- **見せるボタンの細部（実装の 3 つ目）:** 欄が空の間もボタンを隠す（検索の欄の消すボタンと同じ）。ボタンが隠れる時（フォーカスが離れた時、欄が空になった時、ポリシーが立った時）は文字も伏せる。フォーカスのある間にアプリが文字を書いたら、出せる状態を消す（WinUI はフォーカスを得た時だけ消す。`PasswordBox.cpp` 574〜579 行目）。窓が非アクティブになっただけでは、欄はフォーカスを持ったままなので伏せない。ポリシーは REG_DWORD の値だけを読み、値が無ければ許し、読めなければ前の値のままにする

**MaskedTextBox と OTP の欄（実装の 4 つ目）**

- **MaskedTextBox（12 巡目）:** マスクは、WinForms の文字の組と互換の自前の文法で読み、区切りの字は行 LC2 から取る。値は、生の文字と整形した文字の 2 つのシグナルにする。打鍵・貼り付け・IME の確定・a11y の SetValue は、上の formatter の道で整形する
  - 文法の字の表（問い 55 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）: WinForms の `MaskedTextProvider` の表をすべて写す。Avalonia もこの型を包む（`src/Avalonia.Controls/MaskedTextBox.cs` 304 行目。下の Avalonia の `MaskedTextBox.cs` も同じファイル）。大小の変換と `$` を除くと、12 巡目の「WinForms と互換」でなくなる。表は dotnet/runtime `v10.0.0` の `src/libraries/System.ComponentModel.TypeConverter/src/System/ComponentModel/MaskedTextProvider.cs` 304〜420・2160〜2340 行目である

    | 字 | 必須か | 受ける字 |
    | --- | --- | --- |
    | `0` | 必須 | 数字 |
    | `9` | 任意 | 数字か空白 |
    | `#` | 任意 | 数字・`+`・`-`・空白 |
    | `L` | 必須 | 英字 |
    | `?` | 任意 | 英字 |
    | `&` | 必須 | 表示できる字 |
    | `C` | 任意 | 表示できる字 |
    | `A` | 必須 | 英数字 |
    | `a` | 任意 | 英数字 |

    - 区切りの `.` `,` `:` `/` `$` は、行 LC2 の小数点・桁区切り・時刻の区切り・日付の区切り・通貨の記号に置き換える（316〜336・410〜420 行目）
    - `<` `>` `|` は大文字と小文字の変換（347〜357・2053〜2066 行目）、`\` はエスケープである。ほかの字は、文字そのもの（リテラル）である
    - 英字は Unicode の英字で、`AsciiOnly`（既定オフ）で ASCII に絞る
  - 空きの字（問い 56 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）: 既定は `_` で、フォーカスが無くても見せる。`HidePromptOnLeave`（既定オフ）で、フォーカスの無い間は隠す。空きの字は欄の文字に入れず、上の飾りの口の `Ghost` で描く。WinForms も既定で見せる（dotnet/winforms `v10.0.0` の `src/System.Windows.Forms/System/Windows/Forms/Controls/TextBox/MaskedTextBox.cs` 443〜444・887 行目。下の WinForms の `MaskedTextBox.cs` も同じファイル）。Avalonia も `HidePromptOnLeave` の既定は false である（`MaskedTextBox.cs` 21〜22 行目）。既定で隠すと、フォーカスの前に何を打つ欄かが見えない
  - 打鍵と Backspace（問い 57 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）: 打った字は、キャレットから先の最初の編集の位置に入り、キャレットはその後ろへ動く。次の文字そのものと同じ字（`/` など）を打つと、受けて進む（WinForms の `SkipLiterals` の既定 true）。合わない字は捨てる。挿入は、後ろの字を右へずらす。前が文字そのものの時、Backspace はキャレットだけを動かす。WinForms は `MaskedTextBox.cs` 1981・1988・1539〜1585 行目と `MaskedTextProvider.cs` 2176〜2185 行目である。Avalonia は文字そのものと同じ字の打鍵を拒む（`MaskedTextBox.cs` 389〜399・278〜285 行目）が、それでは日付を区切りまで打つ人の `/` が捨てられる。字を捨てた時の知らせは、下の問い 77 の項にある
  - 字を捨てた時の知らせ（問い 77 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）: `MaskedTextBoxOptions.OnRejected`（`Action<MaskRejection>?`）を、合わない字を捨てるたびに呼ぶ。貼り付けでは、捨てた 1 字ごとに呼ぶ。`MaskRejection` は位置と理由を持つ値の型で、理由は `MaskedTextResultHint` の失敗の値のうち XylemUI の文法で起きるもの（数字・英字・英数字・符号付きの数字・ASCII を待っていた、受けられない字、空きの位置が無い）である。音は鳴らさず、読み上げもしない。知らせたいアプリは、`Field` の `Message` か自分のライブリージョンで出す。WinForms は `MaskInputRejected` を既定のイベントにし（`MaskedTextBox.cs` 20・770〜779 行目）、引数は位置と理由で（同じフォルダーの `MaskInputRejectedEventArgs.cs` 11〜27 行目）、貼り付けでは捨てた 1 字ごとに出す（2204〜2206・2229〜2232 行目）。音の `BeepOnError` は既定が false である（265〜281・2056〜2070 行目）。理由の値は dotnet/runtime の `src/libraries/System.ComponentModel.TypeConverter/src/System/ComponentModel/MaskedTextResultHint.cs` 30〜54 行目にある。Avalonia は、`InsertAt` が失敗しても何も出さない（`MaskedTextBox.cs` 391〜394 行目）。部品が読ませると、1 打ごとに読み上げが割り込む
  - 貼り付け（問い 58 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）: 貼った文字を 1 字ずつ通す。文字そのものと同じ字・空白・空きの字は受けて進み、合わない字は飛ばして続ける。WinForms の既定（`MaskedTextBox.cs` 955・2275〜2290 行目）と Avalonia（`MaskedTextBox.cs` 211〜244 行目）も同じである。1 字でも合わなければ拒む形（`RejectInputOnFirstFailure`）では、「090-1234-5678」を「09012345678」の型に貼ると拒まれる
  - a11y の値（問い 41 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）: 空きの字（プロンプトの字）を除いた、整形済みの文字を出す。Avalonia は、空きの字 `_` と区切りを含めた `Text` をそのまま出す（`MaskedTextBox.cs` 22・34・294 行目、`Automation/Peers/TextBoxAutomationPeer.cs` 16 行目）が、それでは「03-12__」が下線の字ごとに読まれる
  - 埋まっていないマスク（問い 42 で決定、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)）: 埋まらないまま確定した時（Enter と離れた時）は、部品の誤り（問い 25）にして Invalid にする。空のままなら誤りにせず、問い 24 の必須の時だけ誤りにする。NumberBox の「解けない文字は Invalid」と行 B12 の「読めない日は Invalid」に揃える。Avalonia は印（`MaskCompleted`、`MaskedTextBox.cs` 25・28 行目）を出すだけで、誤りにするかはアプリが決める
- **OTP の欄（12 巡目）:** 1 つの文字の欄に、`MaxLength`・数字の formatter・枠の描画を載せる。a11y の節が 1 つで、貼り付けがそのまま働き、IME のクライアントも 1 つで済む。比べた 5 つ（Flutter・Avalonia・WinUI・zed・Fluent v9）には OTP の部品が無く、Flutter にあるのは `AutofillHints.oneTimeCode`（`services/autofill.dart` 355〜363 行目）だけなので、下は input-otp・Radix・shadcn/ui の版（上の 3 巡目の版）で読んだ
  - 枠を描く口（問い 51 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）: 欄の文字は見せず、枠ごとの関数 `Func<OtpSlot, Element>` で描く。`OtpSlot` は readonly struct で、`Index`、`Char`（`Rune?`）、`IsActive`、`HasFakeCaret`（アクティブで空）、`Placeholder` を持つ。組の区切り（`Groups`、例は `[3, 3]`）の間には要素を置き、a11y から外す。input-otp は透明な欄を描いた枠に重ね（`packages/input-otp/src/input.tsx` 377〜420・534〜555 行目）、枠の値は `packages/input-otp/src/types.ts` 1〜6 行目、`hasFakeCaret` は `input.tsx` 498 行目である。shadcn/ui は区切りを `role="separator"` にする（`apps/v4/registry/new-york-v4/ui/input-otp.tsx` 45〜46・59〜61・68〜71 行目）が、XylemUI の OTP の欄は 1 つの Edit のノードなので、区切りは読ませない（下の問い 75）。全体を描く 1 つの関数では、1 字ごとに全部の枠を作り直す
  - 埋まった枠での打鍵（問い 52 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）: 末尾でない所にキャレットがあれば、その 1 字を選んだ状態にし、打つと上書きする。フォーカスを得た時の選択は `[min(長さ, N−1), 長さ]` にする。input-otp と同じである（`input.tsx` 117〜154・313〜322 行目）。Radix は、全部埋まっている時に置き換えて次へ進む（`one-time-password-field.tsx` 325〜333 行目）。ふつうの欄の挿入では、3 字目を直すと後ろがずれる
  - 貼った符号（問い 53 で決定）: 上の「formatter の順」のとおり、`DigitsOnly`（`Allow` を渡せばそれ）を通してから `MaxLength` で切る
  - 埋まった時（問い 54 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）: 利用者の入力で N 字に達した時に `OnComplete(string)` を呼ぶ。自分からは送らない。Enter は、ふつうの欄と同じく `OnSubmit` へ届ける。input-otp も `onComplete` だけである（`input.tsx` 270〜282 行目）。Radix の `autoSubmit` は既定 false である（`one-time-password-field.tsx` 226・452〜465 行目）が、XylemUI の `Form` は送る動作を持たない（問い 12）
  - 組の区切りの a11y（問い 75 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）: 区切りは a11y の木から外し、a11y の値は区切りを含まない文字（「123456」）にする。input-otp は 1 つの `input` で、値は打った文字だけである（`packages/input-otp/src/input.tsx` 437 行目）。Radix は `role="group"` の中に 1 字に 1 つの `input` を並べ（`one-time-password-field.tsx` 497〜499 行目）、区切りの部品を持たない。区切りを役 Separator にすると、1 つの Edit の値の途中に別のノードを挟むことになる。値に区切りの字を入れると、欄の文字と a11y の値がずれる
  - 残りの字数（問い 76 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）: 位置（「6 桁中 3 桁目」）は入れず、残りの字数を欄の説明に入れる。文言は Flutter の `remainingTextFieldCharacterCount`（複数形あり）の鍵と訳を行 LC4 に足して使う（英語は「N characters remaining」、日本語は「残り N 文字（半角相当）」。`packages/flutter_localizations/lib/src/l10n/material_en.arb` 522〜543 行目、`material_ja.arb` 54〜55 行目）。説明の並びは、今の折り込み（Invalid の時の誤り、部品の説明、described-by。`src/XylemUI.Core/Accessibility/AccessibilityTree.cs` 1033〜1057 行目の `DescriptionOf`）のとおりである。Flutter の `TextField` は、`maxLength` がある時に残りの字数を読み上げの文にし（`material/text_field.dart` 1245〜1254 行目）、欄の下の字数の表示のノードの名前にする（`material/input_decorator.dart` 2569 行目）。XylemUI の OTP の欄には字数の表示が無いので、欄の説明に入れる。Radix は 1 字ごとの欄に `Character N of M` の名前を付ける（678 行目）が、XylemUI の欄は 1 つの Edit で、位置はキャレットの動きで読まれる。打つたびに説明が変わるので、Narrator と NVDA がフォーカスの時に読むことを、実装の 4 つ目で実機で確かめる
- **MaskedTextBox と OTP の欄の実装（実装の 4 つ目）で書いた形（問いの番号は PR #1507 の問いの番号。問い 1〜10 は、2026-12-21 にオーナーがすべて推奨の (a) に決定、[PR #1507 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1507#issuecomment-7901841678)）:**
  - 欄の文字（問い 56 の続き）: 欄の文字は、マスクの先頭から、埋まった最後の位置かキャレットが越えた文字そのものまでの位置で、文字そのものはその字、空いた編集の位置は空白である。その後ろの位置は `Ghost` で空きの字として描く。生の文字は編集の位置の字を埋まった最後の位置まで並べ、その前の空きを空白にする。整形した文字は同じ範囲を文字そのものごと出す。WinForms の `ToString` で空きの字を入れない時と同じである（`MaskedTextProvider.cs` 2563〜2665 行目）。a11y の値は整形した文字である（問い 41）
  - 編集の道（問い 57・58・77 の続き）: 1 つの formatter が、編集の入れた文字を、編集の始まりの位置から 1 字ずつ置く。置けない字は `OnRejected` に知らせて飛ばす。後ろの埋まった位置は、続く編集の位置へ動く。動いた先の位置がその字を受けないか、末尾を越える時は、その字を捨てる。1 字の編集で何も置けなければ、編集を拒む（WinForms の打鍵は文字も選択も変えない。`MaskedTextBox.cs` 1981〜2010 行目）。文字そのものだけを消す編集はキャレットだけを動かし、Backspace はその前へ、Delete はその後ろへ動かす。消した後の字が詰められない編集は拒み、`OnRejected` に知らせる（WinForms の Delete と Backspace、`MaskedTextBox.cs` 1531・1598 行目、`MaskedTextProvider.cs` 1552〜1612 行目）
  - 区切りの字（問い 1・2）: `$` は `MaskedTextBoxOptions.CurrencyCode` の通貨の、窓のロケールの記号にする。`null` なら `$` のままにする。WinForms は、時刻の区切り、日付の区切り、通貨の記号をカルチャから取る（dotnet/runtime の `src/libraries/System.ComponentModel.TypeConverter/src/System/ComponentModel/MaskedTextProvider.cs` 327・332・337 行目の `DateTimeFormat.TimeSeparator`・`DateTimeFormat.DateSeparator`・`NumberFormat.CurrencySymbol`）が、行 LC2 のロケールは自分の通貨を持たない。時刻と日付の区切りは、行 LC2 の `Hm` と `yMd` の型で 2 つの欄の間にある最初の文字そのものにする。.NET の `DateTimeFormatInfo` も、区切りを型から取る。行 LC2 は区切りの字を別に持たない
  - `#` の理由（問い 3）: `#` が受けない字の理由は `SignedDigitExpected` にする。この点は WinForms と違う。WinForms は `#`・`0`・`9` のどれにも `DigitExpected` を返す（同じファイルの 2234〜2250 行目）が、問い 77 の理由の値に符号付きの数字があり、それが起きるのは `#` だけである
  - アプリが書いた生の文字（問い 4）: 編集の位置へ順に置き、受けない字は捨てて、置いた生の文字をシグナルへ書き戻す。`OnRejected` は呼ばない（知らせるのは利用者の入力）。WinForms の `Text` の設定も、既定では 1 字ずつ通して捨てる（`MaskedTextBox.cs` 1160〜1187 行目）。書いた時に出ていた誤りは消す
  - 整形した文字のシグナル（問い 5）: 部品が書くだけで、アプリの書き込みは読まない
  - 引数（問い 6）: 編集の位置の無いマスクは `ArgumentException`、`PromptChar` が制御文字かサロゲートなら init で `ArgumentOutOfRangeException`、`CurrencyCode` が大文字の ASCII 3 字でなければ init で `ArgumentException` にする。WinForms も、入力に使えない字の `PromptChar` を拒む（`MaskedTextBox.cs` 896〜899 行目）
  - 未完了の文言（問い 7）: `maskIncompleteError` を、英語「Enter every required character.」、日本語「必要な文字をすべて入力してください。」にする。Flutter に同じ意味の文が無いので、英語と日本語だけである
  - OTP の欄の `OnSubmit` と `Placeholder`（問い 8・9）: Enter は、ふつうの欄と同じく `OtpFieldOptions.OnSubmit`（`Action<string>?`）へ届ける（問い 54）。`OtpFieldOptions.Placeholder` の書記素クラスターを、空の欄の枠ごとに 1 つずつ `OtpSlot.Placeholder` に渡し、欄のプレースホルダーとして a11y にも出す。input-otp の `placeholder` と同じである（`input.tsx` 434・491〜492 行目）。使えない欄の枠は、Fluent の Input の使えない時の値（透明の地、`colorNeutralStrokeDisabled`、`colorNeutralForegroundDisabled`）で描く（提案、Issue #1676、オーナーの確認待ち。Fluent に OTP の欄は無い）
  - OTP の欄の打鍵の種類（問い 10）: `Allow` が無い欄は、IME と画面のキーボードに数字の欄だと伝える（`TextInputKind.Number`）。input-otp の `inputMode` の既定も `numeric` である（`input.tsx` 23・432 行目）
  - OTP の欄の作り（問い 51 の続き）: 欄は透明にして枠の下に重ね、押下は枠が受ける。枠を押すと、欄にフォーカスを移し、その枠の字を選ぶ。字の無い枠ではキャレットを末尾に置く。枠ごとの状態を `Computed` で持ち、状態をキーにした `For` の 1 行で描くので、状態の変わった枠だけを作り直す

**`@` の欄とトークンの欄（実装の 5 つ目）**

- メンションは、文字そのものは本当の文字で持ち、その範囲をキャレットが飛ばし Backspace で一度に消す不可分の範囲にする（zed の crease の形。10 巡目）。トークンの欄のチップは欄の外の要素の並びで、行 B11 の消せるチップはこの欄のチップである（13 巡目）。zed のパスは `crates/` から書く
- **キャレットが語の外へ出た時（問い 43 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)。行 PP1 の 1 巡目の 7 が残した問い）:** 打鍵でない動き（矢印、欄の中の押下、Home・End）でキャレットが動いたら、一覧を閉じる。打鍵の後は、`@` の語を読み直して開け閉めする。zed は一覧を作った時のキャレットの位置を覚え（`editor/src/completions.rs` 349〜357 行目）、打鍵でない動きで位置が変わると隠す（`editor/src/selection.rs` 1631〜1659 行目）。打鍵はこの判定を通らず（`editor/src/input.rs` 485〜490 行目）、語を読み直す（`completions.rs` 397〜401・833〜846 行目）。Flutter の `RawAutocomplete`・Avalonia の `AutoCompleteBox`・WinUI はキャレットの動きでは閉じないが、3 つとも欄の文字の全体を絞る部品で、文字の中の `@` からは開かない。閉じないと、別の行へ移っても元の位置に一覧が残る
- **語の見つけ方（問い 44 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** 既定の規則を置き、`FindWord`（`Func<string, int, TextSelection?>`。文字とキャレットから語の範囲を返し、無ければ `null`）で差し替えられる。引き金の字は既定が `@` で、`#` と `/` も置ける（`Triggers`）。引き金の字が行の頭・空白・開き括弧（`(`・`[`・`{`）の後にあり、すぐ後が空白でない時に語が始まり、語は空白で終わる。zed の規則はアプリの側の `MentionCompletion::try_parse` にあり（`agent_ui/src/completion_provider.rs` 2082〜2159 行目）、行の頭・空白・`(`・`[`・`{` の後の一番右の `@` を選び（2087〜2111 行目）、知っている種類の後だけ空白を許す（2123〜2151 行目）。既定の規則だけでは `@file main.rs` のように空白を挟む語が書けず、関数だけではよくある形でもアプリが毎回書く
- **不可分の範囲の API（問い 45 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** 範囲は `TextEditing`（§4.7）に持たせる。アプリが `TextEditing.InsertAtomic(TextSelection range, string text, object? tag)` で入れ、`IReadOnlySignal<IReadOnlyList<AtomicRange>>` で読む。欄は編集のたびに範囲をずらす。範囲の頭が消える編集と、範囲に一部だけ重なる編集では、範囲を外し、文字はふつうの文字として残す。zed は範囲を crease で持ってずらし（`agent_ui/src/mention_set.rs` 1106〜1109・1140〜1141 行目、`editor/src/display_map/crease_map.rs` 138〜140 行目）、頭の字が消えると外す（`mention_set.rs` 104〜111 行目、`agent_ui/src/message_editor.rs` 566〜573 行目）。Flutter の本体にはメンションが無く、`PlaceholderSpan` は 1 字に数え（`painting/placeholder_span.dart` 51・64〜75 行目）、チップの欄の API の例は置き字を使う（`examples/api/lib/material/input_chip/input_chip.1.dart` 262〜313 行目。268 行目の `kObjectReplacementChar` の値は、名前と違って U+FFFE である）。置き字では、欄の `Signal<string>` と a11y の値に置き字が入り、「文字は本当の文字で持つ」に反する。アプリが文字から範囲を毎回求める形では、同じ名前の 2 人を見分ける ID を文字に埋めることになる。取り消し・やり直し、アプリが文字を書いた時、コピーと貼り付けでの範囲の扱いは、下の問い 71〜73 の項にある
- **取り消しとやり直し（問い 71 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）:** 取り消しで、範囲も元の `tag` のまま戻す。元に戻す 1 つの記録（§4.9「元に戻す」。編集そのものと前後の選択を持つ）に、その編集で外した範囲とずらした範囲を足す。範囲に触れない編集の記録は増えない。やり直しは、同じ記録から範囲を外し直す。`InsertAtomic` も元に戻す 1 回分にする。文字だけを戻すと、「@山田」が ID の無いふつうの文字になり、アプリが受け取る値が黙って変わる。zed は範囲の頭が見えなくなると mention を外し（`agent_ui/src/mention_set.rs` 104〜111 行目、`message_editor.rs` 566〜573 行目、見えるかは `text/src/anchor.rs` 149〜167 行目）、外した mention を戻す処理は `message_editor.rs` と `mention_set.rs` に見つからない
- **アプリが文字を書いた時（問い 72 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）:** アプリが文字のシグナルに書いたら、範囲をすべて外す。欄がキャレットを末尾に移し、元に戻す履歴を消すのと同じ時機である（§4.9「値の流れ」と「元に戻す」）。範囲を残して文字を変えたいアプリは、`TextEditing` の口（`InsertAtomic`）で編集する。zed の `MessageEditor::clear` も、文字を消すと同時に mention の crease をすべて外す（`agent_ui/src/message_editor.rs` 938〜955 行目）。同じ位置の文字が同じなら残す形では、同じ名前の別の人の文字を書いた時に前の ID が残る
- **コピーと貼り付け（問い 73 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）:** クリップボードに書くのはプレーンテキストだけである（§4.9「クリップボード」の `IClipboardBackend`）。欄は、プロセスの中に「最後にコピーした文字と、その中の範囲（`tag` ごと）」を 1 組だけ覚え、貼る文字がその文字と Ordinal で等しい時だけ範囲を戻す。戻せるのは、不可分の範囲を持つ欄に貼った時である。ほかのアプリから貼った文字と、別の文字に変わったクリップボードは、ふつうの文字として貼る。zed の GPUI は、Windows で文字のハッシュと付記を別の形式で置き（`gpui_windows/src/clipboard.rs` 27〜30・190〜196 行目）、ハッシュが文字と合う時だけ付記を使う（241〜249 行目）。この形をプロセスの中で行う。範囲を運ばないと、同じ欄の中でメンションを切り取って貼り直した時に ID が消える。アプリが範囲を文字に書き出す形（zed の `MessageEditor` の Markdown のリンク、`message_editor.rs` 1331〜1339・2023〜2030・1227〜1266 行目）は、書き出した文字が欄の文字に入り、問い 46 の「入れた文字をそのまま見せる」と合わない
- **メンションの見え方（問い 46 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** 入れた文字（「@山田」）をそのまま見せ、飾りの口（上の「編集の通り道」）で色を付ける。ID は範囲の `tag` に持つ。zed は Markdown のリンクを本当の文字として入れ（`agent_ui/src/completion_provider.rs` 566 行目）、fold の置き字の要素に置き換えて見せる（`mention_set.rs` 1123〜1127 行目、`editor/src/display_map/fold_map.rs` 572〜596 行目）が、それには文字の層に fold の仕組みが要り、IME の写しと a11y の値も見た目とずれる。ピルの見た目は行 RT1 で考える。色の Theme.Fluent の値は問い 74 である（下の「テーマ」）
- **チップの消し方（問い 48 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** 欄の頭で選択が空の時、Backspace か左で、最後のチップへフォーカスを移すだけにする。フォーカスのあるチップは Backspace か Delete で消える。消した後は、次のチップ、前のチップ、欄の順にフォーカスを移す。Fluent v9 の TagPicker と同じで、Backspace と左で最後のタグへフォーカスを移し（`react-tag-picker/library/src/components/TagPickerInput/useTagPickerInput.tsx` 152〜162 行目）、Delete と Backspace で消え（`react-tags/library/src/components/Tag/useTag.tsx` 49〜54 行目）、消した後のフォーカスは `react-tags/library/src/components/TagGroup/useTagGroup.ts` 106〜129 行目と `TagPicker.cy.tsx` 354〜360 行目のとおりである。1 回目ですぐ消す形（Flutter の例、zed）では、1 打で見ていない値が黙って消える
- **チップのキーと a11y（問い 49 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** 並びは役 ListBox、チップは役 ListItem（Selected）で、名前は `NameOf` の文字である。並びは Tab で 1 回だけ止まり、矢印でチップの間を動き、端では止まって回らない。最後のチップで右を押すと欄へ戻る。消すボタンは押せば消えるが、Tab で止まらず、a11y の木からも外す。消す操作はキー（問い 48）で行う。並びの名前は、「選んだ項目」（行 LC4 の新しい文言）と `Field` のラベルを合わせて付ける。Fluent v9 は並びを `role: 'listbox'`（`react-tag-picker/library/src/components/TagPickerGroup/useTagPickerGroup.ts` 42 行目）、タグを `role: 'option'` と `aria-selected` にし（`useTag.tsx` 57〜58・77〜78 行目）、矢印は回らず（`useTagPickerGroup.ts` 34〜38 行目）、右で欄へ戻り（49〜54 行目）、Tab では 1 回だけ止まり（`TagPicker.cy.tsx` 336〜344 行目）、消すアイコンは止まらない `span` である（`useTag.tsx` 102〜105 行目）。CommunityToolkit の消すボタンも `IsTabStop="False"` である（`components/TokenizingTextBox/src/TokenizingTextBoxItem.Token.xaml` 242〜257 行目）。Narrator が「選択済み」をどう読むかは、実装の 5 つ目で実機で確かめる
- **区切りの字（問い 50 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** Enter はいつも確定にする。`Separators`（既定は空）を設定すると、その字で、打った文字と貼った文字を分けてチップにする。Fluent v9 の TagPicker は区切りで分けず、打った文字をそのままは足さない（`useTagPickerInput.tsx` 111 行目の `freeform: false`。開いている時の Enter は 94〜103 行目）。打った文字を足す例も Enter だけで足す（`react-tag-picker/stories/src/TagPicker/TagPickerNoPopover.stories.tsx` 16〜21・55 行目）。Flutter の例も Enter だけである（`input_chip.1.dart` 117〜128 行目）。CommunityToolkit は既定が空白で、打った文字も貼った文字も同じに扱う（`components/TokenizingTextBox/src/TokenizingTextBox.Properties.cs` 62〜66 行目、`components/TokenizingTextBox/src/TokenizingTextBoxItem.AutoSuggestBox.cs` 213〜245 行目）が、既定で区切ると「山田 太郎」のような名前が黙って割れる。区切りをアプリの formatter に任せる形では、formatter が欄の外のチップを書けない。トークンの欄の値の型、候補に無い文字、一覧が開いている時の Enter は、下の問い 68〜70 の項にある
- **区切りの字の後の取り消し（[Issue #1512 の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1512#issuecomment-7903946239) で決定）:** 区切りの字でチップを足した編集は、取り消しとやり直しの履歴を消す。その編集そのものも取り消せない。Enter と候補の選択でチップを作った時（欄の文字を空にする書き込みで履歴が消える。§4.9「元に戻す」）と同じ扱いで、打鍵・貼り付け・IME の確定のどれも同じである。チップを作らなかった編集（`FromText` が `false` を返した部分だけの編集）は、今までどおり履歴に残る。CommunityToolkit の TokenizingTextBox はトークンを TextBox の外のリストに置いて取り消しの処理を持たず（`components/TokenizingTextBox/src/TokenizingTextBoxItem.AutoSuggestBox.cs` 245〜272 行目、`TokenizingTextBox.cs` 524・533 行目）、Fluent v9 の TagPicker のタグも取り消しの外の state である（`useTagPickerInput.tsx` 85 行目で欄を空にする）。Avalonia の `TextBox` は外から `Text` を書くと履歴を消す（`TextBox.cs` 672〜676・2643〜2648 行目）。文字だけを戻す形では、戻った文字とチップが同じ値で二重に出る。取り消しでチップも外す形は Flutter の例（`examples/api/lib/material/input_chip/input_chip.1.dart` 217〜227 行目。置き字の減りでチップを消す）だけで、上流の部品は持たない。決定（[Issue #1512 のコメント 7904742676](https://github.com/YUKIKEDA/XylemUI/issues/1512#issuecomment-7904742676)、PR #1515 の問い）: `FromText` が値を作ったが既に値のリストにある（足さなかった）部分も、チップを足した編集と同じに扱い、履歴を消す。Enter で同じ値を作った時も、欄を空にして履歴を消すからである
- **トークンの欄の値（問い 68 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）:** 値は、選んだ項目を並べた `Signal<IReadOnlyList<T>>` である。チップを足す時と消す時、部品は新しいリストを作って書く。並びは足した順で、既に入っている項目（`EqualityComparer<T>.Default` で等しいもの）はもう一度足さない。Fluent v9 の TagPicker は `selectedOptions` を選ぶたびにリスト全体で渡し（`react-tag-picker/library/src/components/TagPicker/TagPicker.types.ts` 24〜27・43・57 行目）、選んである項目をもう一度選んでもリストを変えない（`useTagPicker.ts` 90〜105 行目）。Flutter の例も `List<T> values` と `ValueChanged<List<T>> onChanged` を持つ（`input_chip.1.dart` 160・165 行目）。コールバックだけの形（CommunityToolkit のイベント、`components/TokenizingTextBox/src/TokenizingTextBox.Events.cs` 30〜45 行目）では、値を `FieldValidation<T>` と `Reset` に渡せない。SegmentedButton の `Signal<IReadOnlySet<T>>` と違って List にするのは、チップに順があるからである
- **候補に無い文字（問い 69 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）:** `TokenFieldOptions<T>.FromText`（`TokenFromText<T>?`）を渡した時だけ、打った文字をチップにする。既定の `null` では、候補から選んだ項目だけがチップになる。部品は前後の空白を除いた文字を渡し、空の文字では呼ばない。関数が `false` を返したら、チップにせず文字を欄に残す。関数の形は `bool TokenFromText<T>(string text, out T value)` で、.NET の `int.TryParse` と同じ try の形である（決定（[PR #1212 の問い 17](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7625149800)））。4 巡目の問いの `Func<string, T?>` は、`T` が値の型（`int`、enum）の時に `T?` が `T` そのものになり、`s => null` が CS0037 でコンパイルできなかった（設計の PR で型をコンパイルして見つけた）。try の形なら、どの `T` でも同じ規則で書け、値のリストに `null` が入らない。問い 50 の `Separators` で分けた文字も、この関数を通る。CommunityToolkit は、打った文字を `TokenItemAddingEventArgs` で渡し、アプリが拒むか項目を作る（`TokenizingTextBox.cs` 502〜516 行目、`TokenItemAddingEventArgs.cs` 26・29〜31 行目）。Fluent v9 の TagPicker の欄は `freeform: false`（`useTagPickerInput.tsx` 111 行目）で、打った文字を足すのはアプリである。いつでもチップにする形は、`T` が ID を持つ型の欄で使えない
- **一覧が開いている時の Enter（問い 70 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）:** 一覧が見えている間の Enter は、選んでいる候補をチップにし、欄の文字を空にして一覧を閉じる。一覧が見えていない時（閉じているか、0 件で隠れている時）の Enter は、`FromText` があれば打った文字をチップにする。どちらでもない時は止めずに外へ通す（問い 50、行 B7 の既定のボタン）。行 PP1 は、開いた時と絞り直した時に先頭の候補を選ぶ（§13.1「候補の一覧」の「選んでいる候補」）ので、打った文字を足したい人は Esc で一覧を閉じてから Enter を押す。Fluent v9 も、開いている時の Enter で選んでいる候補を選び（`react-combobox/library/src/utils/dropdownKeyActions.ts` 55〜57 行目、`useTriggerSlot.ts` 196〜201 行目）、TagPicker は欄の文字を空にして閉じる（`useTagPickerInput.tsx` 94〜103 行目）。CommunityToolkit は、選んだ候補があればそれを、無ければ打った文字を足す（`TokenizingTextBoxItem.AutoSuggestBox.cs` 144〜152 行目）が、一覧の見た目と違う結果を出す
- **`@` の欄とトークンの欄の実装で決めた形（実装の 5 つ目の 3 つ目、PR #1499）:** 「決定（PR #1499 の問い N）」の項は、PR #1499 の問い 1〜12 を、2026-12-21 にオーナーが推奨のとおりに決めたものである（[PR #1499 のコメント 7898976185](https://github.com/YUKIKEDA/XylemUI/pull/1499#issuecomment-7898976185)）。印の無い 10 は作者の提案である。問い 12 で、Theme.Fluent の見た目（メンションの色、チップ、golden）は、この PR の後の Theme.Fluent の PR（実装の 7 つ目）で入れると決まった
  1. 決定（PR #1499 の問い 1）: `MentionFieldOptions<T>.Filter` は、引き金の字を含む語（「@ya」）と候補を受ける。欄の文字の全体でなく語で絞るのは、語の外の文字が候補に関わらないためである。語の範囲は、行 PP1 の候補の一覧の `AnchorRange` にも渡し、一覧を語の下に置く
  2. 決定（PR #1499 の問い 2）: 上の options の record の、決定の後に足した欄（`Placeholder`・`Multiline`・`Decorate`・`Placement`・`MaxDropDownHeight`・`Panel`・`ScrollBars`、トークンの欄の `Filter`・`Chip`）は、AutoComplete の options（実装の 5 つ目の 2 つ目）と同じ口を、同じ名前と既定で持たせたものである
  3. 決定（PR #1499 の問い 3）: 候補を選ぶと、語を `textOf` の文字の不可分の範囲に置き換え、後ろが空白でなければ空白を 1 つ足し、キャレットを空白の後ろに置く。置き換えと空白は元に戻す 1 回分である。zed も選んだメンションの後に空白を足し（`agent_ui/src/completion_provider.rs` 566・583 行目の `format!("{} ", ...)`）、crease は空白を除いた長さにする
  4. 決定（PR #1499 の問い 4）: 既定の規則の語は、引き金の字から次の空白か不可分の範囲の頭までで、キャレットの後ろの字も含む。キャレットから前へ空白か不可分の範囲の終わりまで見て、一番右の引き金の字を選ぶ。選択が空でない時は語が無い。`FindWord` が文字の外の範囲やキャレットを含まない範囲を返した時は、語が無いとみなす
  5. 決定（PR #1499 の問い 5）: チップの役は `Roles.SelectedListBoxItem`（ListBoxItem、Selectable・Selected）で、並びは役 ListBox・Multiselectable・横向きである。Fluent v9 のタグは `role: 'option'` と `aria-selected`（`useTag.tsx` 57〜58・77〜78 行目）で、上の表の「ListItem（Selected）」をこの役で書いた
  6. 決定（PR #1499 の問い 6）: 並びの名前は「選んだ項目」（`selectedItemsLabel`。Flutter に同じ意味の鍵が無いので英語と日本語だけ）と、`Field` のラベルの葉の文字を空白でつないだものである。ラベルの文字は、組み立てた時と文言が変わった時に読む。ラベルの文字だけが後で変わっても、並びの名前は追わない
  7. 決定（PR #1499 の問い 7）: `Separators` は `FromText` がある時だけ働く。`FromText` が `false` を返した部分は区切りの字ごと欄に残り、最後の区切りの後ろの文字も残る。分けるのは formatter の道（§4.7）で、打鍵・貼り付け・IME の確定のどれも通る。一覧が見えていない時の Enter で `FromText` が無いか `false` を返した時は、`text::Submit` を欄に送り直し、`OnSubmit` が無ければ祖先へ通す
  8. 決定（PR #1499 の問い 8）: 最後のチップの右は欄へ戻り、ほかのチップの右は次のチップへ動く。上と下も左と右と同じに動く（Fluent v9 の `useTagPickerGroup.ts` 36 行目の `axis: 'both'`）。ここは Fluent v9 と違う。Fluent v9 は、どのチップでも右で欄へ戻す（同じファイルの 49〜54 行目）。XylemUI は、Issue #1151 の問い 49 の「最後のチップで右を押すと欄へ戻る」と、並びの中を矢印で動く形に合わせ、最後のチップの時だけ欄へ戻す。`axis: 'both'` と `memorizeCurrent` は写す。Tab の止まりは、最後にフォーカスのあったチップ（無ければ最初のチップ）である（`memorizeCurrent`、同じファイルの 37 行目）
  9. 決定（PR #1499 の問い 9）: 消すボタンの押下はフォーカスを動かさない。消したチップがフォーカスを持っていた時だけ、問い 48 の順でフォーカスを移す
  10. キーの文脈は、トークンの欄の文字が `TextField && TokenField`、チップの並びが `TokenChips` である（§7「既定のキーと動作」）
  11. 決定（PR #1499 の問い 10）: 並べ方。チップの並びと文字の欄は、折り返す 1 つの行に並ぶ。文字の欄は、チップの最後の行の残りを取り（最小 24 論理画素）、残りが足りなければチップの下の行に欄の幅で置く。文字の欄の幅は中身で変わらないので、1 打でチップを並べ直さない。Fluent v9 の TagPicker も、外側を `flexWrap: 'wrap'` にし（`TagPickerControl/useTagPickerControlStyles.styles.ts` 35 行目）、欄を幅 0・`minWidth: '24px'`・`flexGrow: 1` にする（`TagPickerInput/useTagPickerInputStyles.styles.ts` 31〜37 行目）。中身の幅で欄を置く形では、10 個のチップを持つ欄の 1 打の layout が 0 個の時より約 40 µs 長かった（`docs/benchmarks/b9-mention-token.md`）
  12. 決定（PR #1499 の問い 11）: `MentionField` と `TokenField` には、AutoComplete の `Signal<T?> selected` の多重定義を置かない。`@` の欄の選んだ項目は範囲の `tag` に、トークンの欄の選んだ項目は値のリストにあるためである

**情報ボタン付きのラベルとその場で編集できるラベル（実装の 6 つ目）**

- **情報ボタン付きのラベル（問い 21 で決定、[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476425737)）:** ラベルの後ろの情報ボタンを押すと、行 B7 の `Standard` の Flyout で `info` を開く。Fluent v9 の `InfoButton` は、`aria-label: 'information'` のボタンで `Popover` を開き、`openOnHover` は外している（`react-infolabel/library/src/components/InfoButton/useInfoButton.tsx` 59・72 行目）。Tooltip はフォーカスでは出さない決まり（§13.1「Tooltip」）なので、キーボードの利用者が読めない。ボタンの名前は行 LC4 の文言で、ボタンは `InfoLabel` を `Field` のラベルに置いた時も Tab で止まる。この部品は、行 B7 の実装の 2 つ目（Flyout）の後に入れる。`InfoLabelOptions` は、ボタンの見た目の口 `Button`（`Func<Element, Element>?`）と `FlyoutOptions` を持つ（決定（[PR #1212 の問い 7](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））
- **その場で編集できるラベル（問い 22 で決定、[1 巡目の残り](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476450391)）:** 編集は Enter・F2・主ボタンの 1 回の押下で始め（Space でも始めることは下の「実装の 6 つ目で書いた形」の (2) で決定）、Enter とフォーカスが離れた時に確定し、Esc で取り消す。編集の間は 1 行の TextField を出し、全体を選んでフォーカスを移す。確定は欄の文字を `text` に書き、取り消しは書かない。GTK 4.18.6 の `gtk/gtkeditablelabel.c` は、Enter（549〜557 行目）と主ボタンの 1 回の押下（195〜212 行目）で始め、編集中の Enter で保存し（231〜235 行目）、Escape で取り消し（560〜563 行目）、フォーカスが離れると 100 ms 後に保存する（295〜316 行目）。F2 の割り当ては無い。F2 は Windows の名前の変更の慣習で、Microsoft の「Windows のキーボード ショートカット」に "F2 | Rename the selected item." とある
  - 役: 編集していない間は役 Button で、名前は今の文字、押すと編集を始める。編集の間は欄の役 Edit である（決定（[PR #1212 の問い 7](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)）。`gtkeditablelabel.c` は役を書かない。`gtk_accessible_update_property` は 343 行目の右クリックのメニューの名前だけである）
  - Esc の行は欄の文脈の `escape`（§7「既定のキーと動作」）で、編集していない間は受けない
- **実装の 6 つ目で決めたこと（2026-12-21 にオーナーが問い 1〜5 をすべて推奨の (a) に決定、[Issue #1151 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7909185994)）:** 上流は Fluent v9 の `f9720c35`（`packages/react-components/` から書く）、GTK 4.18.6、libadwaita 1.7.0 で読んだ
  1. `EditableLabelOptions` は、見ている間のボタンの見た目の口 `Button`（`Func<Element, Element>?`。`InfoLabelOptions.Button` と同じ形）、編集中の 1 行の欄の設定 `Field`（`TextFieldOptions?`。formatter・`MaxLength`・プレースホルダーを渡せる。複数行の欄は `ArgumentException`。`OnSubmit` は Enter が `text` に書いた後にその文字で呼ぶ）、編集中かどうかを両向きに読み書きする `IsEditing`（`Signal<bool>?`。null は部品が持つ。true を書くと編集を始め、false を書くと Esc と同じく書かずに終える。`SplitPane.IsCollapsed` と同じ形）を持つ。GTK も `editing` を読み書きできる性質にし、false は書かずに終える（`gtk/gtkeditablelabel.c` 437〜442・511〜514 行目）。新しい項目を作った直後に名前の変更を始める用途に要る
  2. 情報ボタンの名前は、ラベルの文字と行 LC4 の「情報」（英語 "Information"）をつないだもので、NVDA は「メール 情報 ボタン」と読む。Fluent v9 の InfoLabel は `aria-labelledby` をラベルとボタン自身にする（`react-infolabel/library/src/components/InfoLabel/useInfoLabel.ts` 81 行目。ボタン自身の名前は `InfoButton/useInfoButton.tsx` 59 行目の `aria-label`）。部品はボタンの labelled-by にラベルとボタン自身を置き、Core は自分を指す labelled-by の所に部品の名前を入れる（WAI-ARIA の accname 1.2 の手順 2B）。自分を指す labelled-by は AccessKit に渡さない。公開の `.LabelledBy()` は今どおり自分を拒む。`Field` のラベルに置いた時、欄の名前はラベルの文字だけである（ボタンは役を持つので、ラベルの行の文字に入らない）
  3. その場で編集できるラベルの Theme.Fluent の見た目（Fluent v9 にも WinUI にも同じ部品は無い）: 見ている間は subtle のボタンの色（休み colorSubtleBackground、ホバー colorSubtleBackgroundHover、押下 colorSubtleBackgroundPressed、文字は colorNeutralForeground2 とそのホバー・押下。高コントラストは subtle のボタンと同じ。`react-button/library/src/components/Button/useButtonStyles.styles.ts` 190〜240 行目）と `borderRadiusMedium` の箱に、欄と同じ高さ・1 px の枠・文字・文字の前の余白で文字を置き、編集に入っても文字の位置が動かない。編集中は outline の `Fluent.TextField` を同じ大きさ（`InputSize`）で出す。退けた案は、飾りの無い文字と underline の欄（libadwaita の `src/stylesheet/widgets/_labels.scss` 86〜89 行目）である
  4. 編集を終えた後のフォーカス: Enter の確定と Esc の取り消しはボタンに戻す。フォーカスが離れて確定した時は、移った先に残す。GTK は終えるたびに自分にフォーカスを取り戻し（`gtkeditablelabel.c` 669 行目）、離れた時も 100 ms 後に取り返す（295〜316 行目）が、それでは Tab で次の欄へ進めない。`IsEditing` に false を書いた時も、フォーカスが欄にあればボタンに戻す
  5. Theme.Fluent の情報ボタンの Flyout は、`InfoLabelOptions.Flyout` が null の時、Fluent v9 のとおりボタンの上に始端をそろえて置く（`useInfoButton.tsx` 66 行目の `above-start`）。面は Fluent v9 の small の popover（余白 12）で文字は caption1、最大の幅は 264 である。Large のラベルは medium の popover（余白 16）で body1 である（`useInfoButton.tsx` 25〜29 行目、`InfoButton/useInfoButtonStyles.styles.ts` 99〜105・117〜122 行目、`react-popover/library/src/components/PopoverSurface/usePopoverSurfaceStyles.styles.ts` 53〜55 行目）。InfoLabel の Flyout は、Flyout やホバーカードと違って矢印を持つ。Fluent v9 の InfoButton は `withArrow` を true にする（`useInfoButton.tsx` 65〜71 行目。オーナーの決定は [PR #1533 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1533#issuecomment-7912631255)、[Issue #1547](https://github.com/YUKIKEDA/XylemUI/issues/1547)）。矢印は TeachingTip の三角と同じ描き方（塗りは板の上、影は板の下）と当たりの規則で、`PopupPlacedSide` の辺から描く（`Fluent.PopoverArrow.cs` を共有する）。高さは small の popover で 6、Large のラベルの medium の popover で 8 である（`usePopoverSurfaceStyles.styles.ts` 14〜18 行目）。矢印の高さの分だけ、Flyout をボタンから遠ざける。辺が `None` の置き方では、矢印を描かず、遠ざけもしない。Core の口は [Issue #1522](https://github.com/YUKIKEDA/XylemUI/issues/1522) で、実装は [PR #1526](https://github.com/YUKIKEDA/XylemUI/pull/1526) である
- **実装の 6 つ目で書いた形（作者の提案を、2026-12-21 にオーナーが 4 つとも書いたとおりに決定、[PR #1533 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1533#issuecomment-7910666012)）:** (1) `InfoLabelOptions` は `Button` と `Flyout`（`FlyoutOptions?`）を持ち、`Flyout` の `ShowMode` が `Transient` なら `ArgumentException` を投げる（設計が `Standard` の Flyout と決めたため）。(2) 情報ボタンとラベルのボタンは行 B1 のボタンのキーを持つので、Space でも押せる（情報ボタンは開き、ラベルは編集を始める。§7「既定のキーと動作」の `EditableLabel` の行）。(3) Theme.Fluent の情報ボタンは、Fluent v9 の値を写す。余白は spacingVerticalXS と spacingHorizontalXS（Large は spacingVerticalXXS）、上下はラベルの行から 2（Large は 1）はみ出し、背景は透明、文字は colorNeutralForeground2、ホバーと押下は透明のホバー・押下の背景とブランドのホバー・押下の文字、開いている間は選択の色である。アイコンは Info12・16・20 の regular で、ホバーと開いている間は filled である。高コントラストでは、休みは CanvasText、ホバー・押下・開いている間は Highlight の上の Canvas である（`useInfoButtonStyles.styles.ts` 20〜97 行目、`InfoLabel/useInfoLabelStyles.styles.ts` 14〜36 行目）。大きさは Theme.Fluent の列挙 `InfoLabelSize`（Small・Medium・Large）で選ぶ。(4) ラベルの行の文字は、Small が Caption1、Medium が Body1、Large が Subtitle2 である。Fluent v9 の Label の large は fontSizeBase400 と lineHeightBase400 に semibold で（`react-label/library/src/components/Label/useLabelStyles.styles.ts` 44〜47 行目）、Subtitle2 と同じ値である

**共通**

- **文言（行 LC4 に足すことは Grill の 6 巡目、Issue #910）:** 必須の誤り（問い 24）、パスワードを表示（問い 39）、NumberBox の誤り（読めない・範囲の外）と増減のボタンの名前、MaskedTextBox の未完了、検索の欄の消すボタンと開くボタンの名前、情報ボタンの名前、トークンの欄の並びの「選んだ項目」（問い 49）、OTP の欄の残りの字数（問い 76。Flutter の `remainingTextFieldCharacterCount`）を、それぞれを入れる PR で `PrimitiveStrings` に足す。Flutter に同じ意味のメッセージがあればその鍵と訳を使い、無ければ英語と日本語だけにする（§4.11「部品の文言」）
- **a11y の役（問い 5・19・22・49・51 と 12 巡目）:**

  | 部品 | 役 | 状態・関係 |
  | --- | --- | --- |
  | TextField、MaskedTextBox、OTP の欄 | Edit（複数行は MultilineTextInput） | MaskedTextBox の値は空きの字を除く（問い 41） |
  | パスワードの欄 | Edit（PasswordInput） | 値を出さない（問い 19） |
  | 検索の欄（一覧なし） | SearchBox | |
  | AutoComplete、打てる ComboBox、一覧を付けた検索の欄、`@` の欄 | ComboBox | Expanded・controls・active-descendant（問い 5、§7.3） |
  | NumberBox | SpinButton | 値・範囲・値の文字（問い 38） |
  | 増減・見せる・消す・開く・情報のボタン | Button（見せるボタンは Pressed） | |
  | トークンの欄のチップの並び | ListBox | 名前は「選んだ項目」と `Field` のラベル（問い 49）。`SizeOfSet` はチップの数（2026-12-21 にオーナーが決定、[PR #1499 のコメント 7900676753](https://github.com/YUKIKEDA/XylemUI/pull/1499#issuecomment-7900676753)） |
  | チップ | ListItem（Selected） | 名前は `NameOf`。消すボタンは木から外す（問い 49）。`PositionInSet` は並びの中の位置で、チップを足すか消すと付け直す（2026-12-21 にオーナーが決定、[PR #1499 のコメント 7900676753](https://github.com/YUKIKEDA/XylemUI/pull/1499#issuecomment-7900676753)。Fluent v9 の TagPicker のチップの並びは `role: 'listbox'` で（`useTagPickerGroup.ts` 42 行目）、ブラウザが option の位置と数を数える） |
  | OTP の欄の組の区切り | 木から外す | 値は区切りを含まない（問い 51・75）。残りの字数を説明に入れる（問い 76） |
  | その場で編集できるラベル | 編集していない間は Button、編集の間は Edit（決定（[PR #1212 の問い 7](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)）） | |
  | `Field` | 付けない | 関係を付けるノードに labelled-by・described-by・error-message・Invalid・Required（問い 8・30） |

- **見た目の口:** Primitives の部品は見た目を持たない（§13.1）。アプリが見た目を渡す所は、`Field` の `label`・`Help`・`Layout`、TextField の `Leading`・`Trailing`、NumberBox の `SpinButton`、パスワードの欄の `RevealButton`、検索の欄の `ClearButton`、AutoComplete の `item`・`Panel`、情報ボタン付きのラベルの `Button`・`info`、OTP の欄の `Slot`・`GroupSeparator`、TextField の `Decorate`、行 PP1 の候補の一覧の口である。知らせの文のノードは `Field` が作り、見た目は `Layout` が付ける
- **テーマ（問い 60〜67 で決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476861709)）:** Theme.Fluent は、各部品に Fluent v9 の値を写した見た目を被せ、実装の 7 つ目で入れる。行 B2a の「Fluent v9 の寸法と色を写す」に従う。Fluent v9 のパスは `packages/react-components/` の各パッケージの `library/src/components/` から書く
  - 候補の一覧の高さ（問い 60）: AutoComplete・検索の欄・`@` の欄に `MaxDropDownHeight = 374` を渡す。Avalonia の `AutoCompleteListMaxHeight`（`src/Avalonia.Themes.Fluent/Accents/BaseResources.xaml` 32 行目、`Controls/AutoCompleteBox.xaml` 33 行目）と WinUI の `AutoSuggestListMaxHeight`（`dxaml/xcp/dxaml/themes/generic.xaml` 28 行目）が 374 である。Fluent v9 の `80vh`（`Combobox/useComboboxStyles.styles.ts` 89 行目）は、窓の高さに比べる値を `PopupOptions` が持たないので採らない
  - `Field`（問い 61）: 縦のラベルは下の間 2 px（Large は 4）。横のラベルは 33% の列、右の間 12 px、上下の余白 6 px（Small は 4、Large は 9）。知らせと補助の文は上の間 2 px、文字は caption1。知らせのアイコンは 12 px、右の間 4 px で、色は誤りが `colorPaletteRedForeground1`、警告が `colorPaletteDarkOrangeForeground1`、成功が `colorPaletteGreenForeground1`（`Field/useFieldStyles.styles.ts` 17・29〜39・48〜120 行目、`Field/useField.tsx` 5・11〜14 行目）
  - 文字の欄（問い 62）: 高さは Small 24・Medium 32・Large 40、横の余白の合計は 8・12・18、付属物との間は 2 px（Large は 6）、角は 4 px。見た目の種類は outline（既定）・underline・filled-darker・filled-lighter の 4 つ。フォーカスは 2 px のブランドの下線を 200 ms と 50 ms で出し入れする。誤りは、フォーカスが無い間、枠を `colorPaletteRedBorder2` にする（`Input/useInputStyles.styles.ts` 16〜47・56〜59・63〜115・131〜133・145〜217 行目）。WinUI の値（最小の高さ 32、余白 10,5,6,6）は、行 B1 で写した Fluent v9 のボタンの寸法と合わない
  - 文字の欄の Compact（問い 63）: 高さを 24 にし、横の余白を Fluent v9 の Small の値にする。文字の大きさは変えない。WinUI の `controls/dev/dll/DensityStyles/Compact.xaml`（10〜11 行目）と Avalonia の Compact（`src/Avalonia.Themes.Fluent/DensityStyles/Compact.xaml` 5〜7 行目）も高さ 24 で、行 B1 の「Compact の辞書が値を持つ部品だけを変える」に従う
  - 増減のボタン（問い 64）: 末尾に縦に重ねて置く。列の幅は 24 px、列の間は 4 px、ボタンの高さは Medium が 16、Small が 12 で、字形は ChevronUp16Regular と ChevronDown16Regular（`SpinButton/useSpinButtonStyles.styles.ts` 25〜28・250〜323 行目、`SpinButton/useSpinButton.tsx` 402〜403 行目）。横に並べる形（WinUI の幅 32、Avalonia の幅 34）は、既定でボタンを出す（問い 36）と狭い欄で数字が切れる。Compact の時は、Fluent v9 の Small の値（ボタンの高さ 12、余白は上のボタンが 3,6,0,4、下のボタンが 0,6,3,4。`useSpinButtonStyles.styles.ts` 315〜323 行目）にし、列の幅と字形は Medium と同じにする（問い 80 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）。Medium の 16 のままでは 2 つで 32 になり、高さ 24 の欄に収まらない
  - 消すボタンと見せるボタン（問い 65）: どちらも Fluent v9 の SearchBox の消すボタンの形で、`Trailing` に置く背景の無いアイコンのボタンである。アイコンは Small 16・Medium 20・Large 24、色は `colorNeutralForeground3`、前との間は 4 px で、検索の欄の最大の幅は 468 px である（`SearchBox/useSearchBoxStyles.styles.ts` 20〜41・73〜110 行目）。ただし検索の欄の消すボタンと文字の間は、Fluent v9 のとおり `spacingHorizontalM`（12 px）である。フォーカスのある SearchBox は、文字の右の余白を 0 にし、消すボタンの左に 12 px の余白を置く（同 43〜46・73〜77・132〜137・166〜168 行目。2026-12-21 にオーナーが決定、[PR #1534 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1534#issuecomment-7910587305)）。見せるボタンの字形は、Fluent のアイコンの目と斜線の付いた目である
  - トークンの欄のチップ（問い 66）: 欄より 1 段小さく（Medium の欄で 20 px、Large の欄で 24 px）、並びの間は 4 px（Large は 6）、消すアイコンは DismissRegular、見た目は filled である（欄が filled-darker の時だけ outline。`react-tag-picker/library/src/utils/tagPicker2Tag.ts` 5〜16・31〜38 行目、`TagPickerGroup/useTagPickerGroupStyles.styles.ts` 23〜34 行目、`Tag/useTagStyles.styles.ts` 127〜136・250〜300 行目、`Tag/useTag.tsx` 126 行目）。欄と同じ大きさにすると行が伸びる
  - golden（問い 67）: 次の部品と状態を、明・暗・ハイコントラストで撮る。行 B2a と行 B3 と同じく状態ごとに撮り、誤りの枠と知らせの色を確かめる
    - TextField: 見た目の 4 種類と、休み・ホバー・フォーカス・Disabled・誤り・プレースホルダー・付属物・複数行・Compact
    - パスワードの欄: 伏せた時と見せた時。NumberBox: 増減のボタンと誤り。MaskedTextBox: 空きの字と、フォーカスの有無
    - 検索の欄: 消すボタン。AutoComplete: 開いた一覧。`@` の欄: メンションと一覧。トークンの欄: チップと、フォーカスのあるチップ。OTP の欄: 空・アクティブ・埋まった時・区切り
    - `Field`: 縦と横、誤り・警告・成功、必須。ラベル: 情報ボタン付きのラベル、その場で編集できるラベル（見ている時と編集中）
  - `Field` の向き（問い 78 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）: 既定は縦で、横は Theme.Fluent の Field の引数（`FieldOrientation.Horizontal`）で選ぶ。Fluent v9 の `orientation` の既定は `vertical`（`react-field/library/src/components/Field/Field.types.ts` 65〜71 行目、`useField.tsx` 28 行目）、WinUI の TextBox は見出しを欄の上の行に置き（`controls/dev/CommonStyles/TextBox_themeresources.xaml` 326〜335 行目）、zed もラベルを上に縦に並べる（`crates/ui_input/src/input_field.rs` 175〜181 行目）
  - `Layout` を上書きするアプリへの口（問い 79 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）: Theme.Fluent は、自分の並べ方を公開の関数 `Fluent.FieldLayout(FieldOrientation orientation, FieldSize size)`（`Func<FieldParts, Element>` を返す）で出す。Theme.Fluent の Field は、`FieldOptions.Layout` が `null` の時にこれを使う。アプリは自分の `Layout` の中でこれを呼び、結果を包むか、前後に要素を足せる。Fluent v9 も Field の描く関数とスタイルのフックを公開する（`react-field/library/src/index.ts` 1〜8 行目の `renderField_unstable`・`useFieldStyles_unstable`）。33%・12 px・2 px は Fluent v9 のスタイルの定数でトークンではないので、トークンだけでは写せない。`FieldOrientation`（Vertical・Horizontal）と `FieldSize`（Small・Medium・Large）は、Theme.Fluent が実装の 7 つ目で足す列挙で、`ButtonSize` と同じ形である
  - 実装の 7 つ目（1〜3 の部品）で決めた形（(1)〜(5) は PR #1488 の問い 2〜7 で、2026-12-20 にオーナーがすべて推奨のとおりに決定。[PR #1488 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1488#issuecomment-7887651575)。(6)・(7) は PR #1488 の本文の「実装で決めた細部」に作者が書いた提案で、PR #1488 のレビューの O1 で決定から分け、2026-12-21 にオーナーが 2 つとも推奨のとおりに決定。[PR #1495 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1495#issuecomment-7896995210)）: (1) 公開の列挙は `InputAppearance`（Outline・Underline・FilledDarker・FilledLighter）、`InputSize`（Small・Medium・Large）、`NumberBoxSize`（Small・Medium。Fluent v9 の SpinButton に Large は無い）で、`Fluent.TextField(text, options, appearance, size)` の引数の順は `Fluent.Checkbox` と同じ形である。`size` が `null` の欄は、囲む Theme.Fluent の `Field` の大きさを取る（`Input/useInput.ts` 23 行目）。NumberBox は取らない（`SpinButton/useSpinButton.tsx` 398 行目）。(2) 複数行の欄は Fluent v9 の Textarea の値を写す（最小の高さ 40・52・64、余白、根の下の余白 2、フォーカスの間の下の縁 `colorCompoundBrandStroke`。`Textarea/useTextareaStyles.styles.ts` 21〜22・136〜139・179〜198 行目）。最大の高さは `MaxLines` が決める。(3) フォーカスの下線の曲線は CSS の `ease` である。Fluent v9 は曲線を `transitionDelay` に書く（`Input/useInputStyles.styles.ts` 86〜108 行目）ので、ブラウザーはそれを捨てて既定の `ease` で動かす。(4) 見せるボタンと文字の間は、欄の付属物との間（Small・Medium は 4 = 2 + 2、Large は 12 = 6 + 6）で、問い 65 の 4 px は Large で 12 になる。(5) 増減のボタンを出さない NumberBox は、右の余白を左と同じにする。(6) オーナーが決定（PR #1495）: 誤りの枠は、部品が Invalid の時はいつも出す。つまり、`FieldContext` の内部の `ShowsError`（`Field` が見せる知らせが誤りか）と、NumberBox の読めない文字（`Field` の外でも）で出す。(7) オーナーが決定（PR #1495）: 増減のボタンは 1 px の枠の内側に置き（23 × 15、Small と Compact は 23 × 11）、字形は Fluent v9 の余白で置く位置に描く。Fluent v9 は枠を中身の上に重ねて描く
  - 実装の 4 つ目（MaskedTextBox と OTP の欄）で書いた見た目（問いの番号は PR #1507 の問いの番号。問い 11・12 は、2026-12-21 にオーナーが推奨の (a) に決定、[PR #1507 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1507#issuecomment-7901841678)）: (1) 問い 11: `Fluent.MaskedTextBox(mask, raw, options, appearance, size)` は `Fluent.TextField` と同じ箱で、未完了の間は `Field` の外でも誤りの枠を出す（NumberBox の (6) と同じ）。空きの字は文字の色で描く。WinForms も文字の色で描く。(2) 問い 12: Fluent v9 に OTP の部品は無いので、枠は shadcn/ui の形に倣い、Fluent の関数 `Fluent.OtpSlot(OtpSlot, InputSize)` と `Fluent.OtpSeparator(InputSize)` を出す。アプリは `OtpFieldOptions.Slot` と `GroupSeparator` にこれを渡す（shadcn/ui の `InputOTPSlot` と `InputOTPSeparator`。`input-otp.tsx` 38〜74 行目）。枠は文字の欄の高さ（24・32・40）の正方形で、outline の背景・枠・角を持ち、左右に `spacingHorizontalXXS` を置く。アクティブな枠の枠は `colorCompoundBrandStroke`、字は `colorNeutralForeground1`、プレースホルダーは `colorNeutralForeground4` である。空のアクティブな枠のキャレットは、細い線の幅で字の大きさの高さを持ち、文字の欄のキャレットと同じく OS の間隔で点滅する（shadcn/ui の `animate-caret-blink`。同 59〜63 行目）。区切りは `Subtract` のアイコンを `colorNeutralForeground3` で描く（同 68〜71 行目の `MinusIcon`）
  - メンションの色（問い 74 で決定、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148)）: 文字の色を `colorBrandForegroundLink` にし、背景は付けない。色は Theme.Fluent の既定の `Decorate` が `Style` で付ける。明では brand の 70、暗では brand の 100、ハイコントラストでは OS の `Hotlight`（LinkText）で（`src/XylemUI.Theme.Fluent/FluentTokens.g.cs` 897・1189・1481 行目）、HyperlinkButton と同じトークンである（`ButtonLooks.cs` 131〜136 行目）。Fluent v9 の本体にはメンションの部品が無く、v0 から移すための `StyledText` の `atMention` がこの色である（`react-migration-v0-v9/library/src/components/StyledText/StyledText.tsx` 21〜25 行目、`StyledText.styles.ts` 58〜60 行目）。「自分へのメンション」のような見分けは、アプリが自分の `Decorate` で付ける
  - 実装の 5 つ目（5a〜5c の部品）の見た目（Issue #1524。問い A〜F は 2026-12-21 にオーナーがすべて推奨の (a) に決定、[A〜D の記録](https://github.com/YUKIKEDA/XylemUI/issues/1524#issuecomment-7909402146)、[E・F の記録](https://github.com/YUKIKEDA/XylemUI/issues/1524#issuecomment-7909455200)）。値は Fluent v9 の `f9720c35` から写す
    - (A) 候補の一覧の選ばれた行: Fluent v9 の Option と同じく、2 px の `colorStrokeFocus2` の輪を角 `borderRadiusMedium` で描き、欄のフォーカスが輪を見せる間（最後の入力がキーボードの間）だけ出す。ポインターの下の行の背景は `colorNeutralBackground1Hover`、押した時は `colorNeutralBackground1Pressed` である（`react-combobox/library/src/components/Option/useOptionStyles.styles.ts` 32〜61 行目、react-aria の `useActiveDescendant.ts` 52〜65・97〜99 行目）。退けた案: いつも輪を出す、背景で示す（WinUI）
    - (B) AutoComplete の行にチェックの印を付けない（`react-tag-picker/library/src/components/TagPickerOption/useTagPickerOptionStyles.styles.ts` 53〜58 行目の `checkIcon: undefined`）。退けた案: 打てる ComboBox の形だけ付ける
    - (C) 検索の欄は、前に SearchRegular の虫眼鏡を `colorNeutralForeground3` で、Small 16・Medium 20・Large 24 の大きさで置く（`react-search/library/src/components/SearchBox/useSearchBox.tsx` 36〜38・107〜110 行目）。Primitives の `SearchFieldOptions` は、これを置く internal の口を持つ。退けた案: 付けない（WinUI の QueryIcon）
    - (D) トークンの欄の大きさは、専用の列挙 `TokenFieldSize`（Medium・Large）で受ける。既定は Medium で、`Field` の大きさは継がない。Medium は高さ 32 の欄に 20 px のチップ、Large は高さ 40 の欄に 24 px のチップである（`react-tag-picker/library/src/utils/tagPicker2Tag.ts` 5〜16 行目、`useTagPicker.ts` 123 行目）。32 と 40 は、枠を含む（border-box の）外の箱の最小の高さ（`TagPickerControl/useTagPickerControlStyles.styles.ts` 96・99 行目）である。入力の上下の余白 6 と 10（`TagPickerInput/useTagPickerInputStyles.styles.ts` 46〜52 行目）と上下 1 px の枠が加わるので、Fluent v9 と同じく、箱は 34 と 42 になる（PR #1534 のレビューの B1、2026-12-21 にオーナーが決定、[PR #1534 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1534#issuecomment-7910776171)）。退けた案: `InputSize` を使う、ExtraLarge も足す
    - (E) Theme.Fluent は `Fluent.CandidateList<T>(field, items, item, onChoose, CandidateListOptions<T> options)` を出す。中身は Primitive の `CandidateList` と同じで、Fluent の Listbox の箱と Option の行、高さ 374、Fluent の棒を被せる。アプリが渡した `Panel`・`ScrollBars`・高さは、そちらを使う。退けた案: 見た目の部品だけを出す、何もしない
    - (F) トークンの欄にも `MaxDropDownHeight = 374` を渡す（`react-tag-picker/library/src/components/TagPickerList/useTagPickerListStyles.styles.ts` 19 行目は Combobox と同じ 80vh）。退けた案: 既定の 200 のまま
    - 一覧の箱は Fluent v9 の Listbox の値で、最小の幅 160、余白 `spacingVerticalXS`・`spacingHorizontalXS`（枠の 1 px を引く）、背景 `colorNeutralBackground1`、枠 `colorTransparentStroke`、角 `borderRadiusMedium`、影 `shadow16` である。行は Option の値で、余白 `spacingVerticalSNudge`・`spacingHorizontalS`、アイコンとの間 `spacingHorizontalXS`、文字 body1 である（`Listbox/useListboxStyles.styles.ts`、`Option/useOptionStyles.styles.ts`）。AutoComplete の開くボタンは ChevronDownRegular を `colorNeutralStrokeAccessible` で描く（`Combobox/useComboboxStyles.styles.ts`）。トークンの欄の箱は TagPickerControl と TagPickerInput の値で、チップは `Tag/useTagStyles.styles.ts` の値である。`@` の欄の色は上の問い 74 である
    - 実装で決めた形（2026-12-21 にオーナーが決定。(1)・(2) は [PR #1534 のコメント 7910587305](https://github.com/YUKIKEDA/XylemUI/pull/1534#issuecomment-7910587305)、(3)〜(6) は [PR #1534 のコメント 7911049579](https://github.com/YUKIKEDA/XylemUI/pull/1534#issuecomment-7911049579)）: (1) (E) の関数は拡張メソッドにせず、`Fluent.CandidateList(field, ...)` と呼ぶ。Primitive の `CandidateList` と引数が同じなので、拡張メソッドにすると、両方の名前空間を使うファイルで `field.CandidateList(...)` が曖昧になる（CS0121）。(2) (A) の輪は、Fluent v9 の行の外 2 px でなく、行を包む上下 1 px の透明な枠の内側に描く。行の背景の上に描け、スクロールする箱に切られない。(3) 輪はキーの押下と欄の上のポインターの押下で付け外しし、一覧の上のポインターの動きでは外さない（tabster と同じ）。(4) トークンの欄は Fluent v9 の組み立てに合わせる。チップの群れ（TagPickerGroup）は、チップの間に縦にも横にも `spacingHorizontalXS`（Large は `spacingHorizontalSNudge`）を置き、上下に `spacingVerticalSNudge`（Large は `spacingVerticalS`）の余白を持つ（`TagPickerGroup/useTagPickerGroupStyles.styles.ts` 24〜31 行目）。群れと入力の間は横だけ `spacingHorizontalXXS` で、折り返した行の間は 0 である（`TagPickerControl/useTagPickerControlStyles.styles.ts` 30 行目の `columnGap`）。チップのある欄の高さは、群れが 20 + 6 + 6 = 32（Large は 24 + 8 + 8 = 40）で入力と同じなので、チップの無い時と同じ 34 と 42 である。(5) 検索の欄の余白は SearchBox の値にする。根の余白は枠から左右に `spacingHorizontalSNudge`・`S`・`MNudge`（Small・Medium・Large で 6・8・10。`SearchBox/useSearchBoxStyles.styles.ts` 20〜41 行目）、文字は虫眼鏡の後ろに `spacingHorizontalSNudge`（同 43〜46 行目）、消すボタンの前に上の問い 65 の 12 px である。決定 6 は左の余白だけだったが、作者が虫眼鏡と文字の間と、根の左右の余白に広げたことも、オーナーが認めた（[PR #1534 のコメント 7911138743](https://github.com/YUKIKEDA/XylemUI/pull/1534#issuecomment-7911138743)）。(6) 文字の欄の Compact（問い 63）は、トークンの欄には効かせない。Fluent v9 の TagPicker の大きさは medium・large・extra-large で、Compact は無い
- **options の record の `ToString`:** 上の options の record と `FieldMessage`・`TextEdit` は、§0.1「record の文字」の形の `ToString` を書く（行 TH3）
- **引数の確かめ:** null の関数・シグナル・要素は `ArgumentNullException`。`NumberBoxOptions` の `Step` が正で有限でない時、`LargeStep` が正で有限でない時、`Min` が `Max` より大きい時は、init アクセサーか部品の関数で `ArgumentOutOfRangeException`。`TextFieldOptions` の `MinLines`・`MaxLines` は上の「内容で伸びる複数行の欄」
- **スレッド:** 部品の関数と `FormState`・`FieldValidation<T>` のメソッドは UI スレッドで呼ぶ（§2.12）。ほかのスレッドから呼ぶと `InvalidOperationException` を投げる。formatter・規則・`Parse`・`Format` の関数も、部品が UI スレッドで呼ぶ
- **測ること（`bench` の規則のとおり、NativeAOT の Release で交互に 3 回以上、各側の最良）:**
  1. formatter の口の割り当て（Grill の 10 巡目の残り。問い 7 の答えで設計の PR で測る）: `input` の場面の `TextFieldCost`（`benchmarks/XylemUI.E2E/TextFieldCost.cs`）の 1 打で、formatter を付けない欄と、`after` をそのまま返す formatter を付けた欄の割り当てのバイト数を、口を足す前の main と口を足した枝で測る。合格は、3 つが同じバイト数であること（1 打は新しい文字列を作るので 0 にはならない。口が足す割り当てが 0 であること）。口を足した枝は設計の PR のための試作で、PR には入れない
     - 結果（設計の PR #1212 で測った。NativeAOT の Release、`input` の場面を交互に 3 回ずつ）: 1 打の割り当ては、main（`192fea98` にバイトを数える行だけを足した `d78534b9`）の formatter なしが 2,128 バイト、口を足した試作（`f052c985`）の formatter なしが 2,128 バイト、そのまま返す formatter ありが 2,128 バイトで、3 回とも同じだった。口が足す割り当ては 0 で、合格である。2,128 バイトのうち 2,024 バイトは、1 打で作る 1,001 字の新しい文字列である（.NET の文字列は 22 バイトに 1 字 2 バイトを足した大きさ）。残りの 104 バイトは、口を足す前からある分で、両側で同じだった。1 打の時間の中央値の最良は、main 128.5 µs、試作の formatter なし 127.8 µs、formatter あり 128.6 µs だった。試作の formatter の列は、`IReadOnlyList<TextFormatter>` を `foreach` でなく添字で回す（`foreach` は、インターフェースで受けた列の列挙子を箱に入れて割り当てる）。実装の 2 つ目も、この形で回す
     - 実装の 2 つ目の結果（NativeAOT の Release、場面 `text-edit` を main と交互に 3 回ずつ、`docs/benchmarks/b9-editing.md`）: 1,000 字の欄の 1 打の割り当ては、formatter なし・そのまま返す formatter ありのどちらも、main と同じ 2,128 B だった（合格）。最初の測定では 2,184 B で、取り消しの記録が範囲の参照を 2 つ増やし、打った文字を写していた。範囲を消した文字と入れた文字に持たせ、打った文字をそのまま持つように直した
  2. フォームの枠の費用: 100 個の `Field` と `FieldValidation` を持つ `Form` の組み立ての時間と割り当て、1 打で検証し直す欄の 1 打の割り当て（規則の返す文字のほかは 0）、`FormState.Validate()` 1 回の時間
     - 結果（実装の 1 つ目で測った。NativeAOT の Release、場面 `form` を 3 回、`docs/benchmarks/b9-form.md`）: 100 行の組み立ては 504.0 µs・925,048 B で、`Field` の無い同じ行（416.5 µs・625,040 B）より 1 行 3,000 B 多い。検証し直す 1 打の割り当ては、`Field` の無い行と同じバイト数で、枠が足す割り当ては 0 だった（合格）。a11y の木がある時、誤りが出る 1 打は、文字の変わる葉の a11y の名前と `Field` の節の説明の文字列（32 B ずつ）を作った（説明の 32 B は行 Q23 で無くした）。`FormState.Validate()` 1 回は 68.1 µs・824 B（木の順に並べる写しの配列）。a11y の木がある時、誤りが出る・消える 1 打の a11y の段は、木だけで約 24 µs かかった。知らせの葉の文字が変わると、役の無い祖先の owner（この場面では窓の根）の下を全部辿り直すためで、`Field` を使わずに文字だけを変える行にも同じだけ出た。行 Q23 で約 3 µs に直した（`docs/benchmarks/q23-a11y-part.md`）
  3. 式の解析（問い 17）: `AcceptsExpression` を使うサンプルと使わないサンプルの NativeAOT の実行ファイルの大きさの差（ILC の map で）。重すぎれば問い 17 を問い直す
     - 結果（実装の 3 つ目で測った。`docs/benchmarks/b9-password-number.md`）: `samples/Todo` に `AcceptsExpression` の NumberBox を置いた NativeAOT の `Todo.exe` は、式を計算する呼び出しのある時が 6,517,760 B、無い時が 6,510,080 B で、式の解析は +7,680 B（+0.12%）だった。`AcceptsExpression` は実行時の設定なので、NumberBox を使うアプリには、式を使わなくてもこの分が入る
  4. 正規表現（問い 34）: `System.Text.RegularExpressions` を使う formatter を足した時の NativeAOT の実行ファイルの増分。正規表現の形は、この値を持ってオーナーに問い直す
     - 結果（実装の 2 つ目で測った。`samples/Todo` の欄に数字だけを通す formatter を付け、NativeAOT の Release（win-x64）で発行した。警告はどれも 0）: formatter なしは 6,276,096 B である。文字ごとの述語（`'0'`〜`'9'`）の `Allow` は +4,608 B だった。述語の中で実行時の `new Regex("[0-9]")` を使うと +397,824 B（述語より +393,216 B）、同じ正規表現を `[GeneratedRegex]` で作ると +15,872 B（述語より +11,264 B）だった。この値を持ってオーナーに問い直し、正規表現の多重定義は足さないと決まった（上の「組み込みの formatter」の「正規表現の形」）
  5. NumberBox の矢印 1 回とホイール 1 回のフレームの割り当て（書式で書き直す文字のほかは 0）と、増減のボタンを押し続けた間のフレームの割り当て（繰り返しが打つフレームも、書式で書き直す文字のほかは 0。打たないフレームは 0）。書き直す文字列は `perf` の規則の例外で、Issue #1400 に書いた（オーナーの決定。入力欄の公開 API が `Signal<string>` なので、値を見せる文字は文字列になる）
     - 結果（実装の 3 つ目で測った。NativeAOT の Release、場面 `number-box` を 3 回、`docs/benchmarks/b9-password-number.md`）: 矢印 1 回とホイール 1 回のフレームの割り当ては、どちらも 40 B で、書式で書き直す 1 つの文字列（「100,001」）だけだった（合格）。増やすボタンを押し続けた 1,000 フレームでは、167 回の繰り返しがそれぞれ同じ 40 B の文字列を作り、ほかの割り当ては 0 だった（平均 6.68 B/フレーム = 167 × 40 B / 1,000。RepeatButton は 8 ms 早く打つので、16 ms のフレームでは 6 フレームごとに繰り返す）
  6. 候補の一覧を付けた欄の 1 打は、行 PP1 の「測ること」（§7.3）に従う
  7. 不可分の範囲と飾りの口（問い 45〜47）: 範囲を 10 個持つ `@` の欄の 1 打の割り当て（範囲をずらすのは割り当て 0）と、`Decorate` を付けない欄の 1 打が上の 1 の値と同じであること。実装の 2 つ目と 5 つ目で測る
     - 実装の 2 つ目の結果（同じ場面）: 範囲を 10 個持つ欄の先頭で打つ 1 打（10 個をずらす）、何も書かない飾りの口を付けた欄、10 個の範囲に色を付ける飾りの口を付けた欄の 1 打は、どれも 2,128 B で、`Decorate` を付けない欄と main と同じだった（合格）。5 つ目（メンションの欄）でも測る
     - 実装の 5 つ目の 3 本目の結果（NativeAOT の Release、場面 `mention-token` を 3 回、`docs/benchmarks/b9-mention-token.md`）: 範囲を 10 個持つ `@` の欄の語の無い 1 打は 312 B で、同じ範囲を持つ `TextField` の 1 打と同じだった（合格）。語のある 1 打は、絞り込みに渡す語の文字列 1 つ（「@user1」の 40 B）だけ多い。トークンの欄の 1 打は、1 行の欄の 1 打と同じ 136 B だった。10 個のチップを持つトークンの欄の 1 打の layout は、チップの無い欄より約 49 µs 長い。汚れていないチップを、`MeasureCache` の追い出しで測り直すためで、行 L17 の原因と同じである
  8. OTP の欄の 1 打のフレームの割り当て（問い 51）: 字の変わった枠だけを作り直し、ほかの枠の `Func<OtpSlot, Element>` を呼ばないこと
     - 結果（実装の 4 つ目で測った。NativeAOT の Release、場面 `masked-otp` を 3 回、`docs/benchmarks/b9-masked-otp.md`）: 6 枠の欄で、上書きの 1 打は字の変わった 1 枠だけ、Left と Right は選択の移った 2 枠だけで枠の関数が呼ばれた（合格）。素の箱を返す枠の 1 打の割り当ては 524.744 B で、同じ編集の TextField の 212.744 B に、作り直した 1 枠の 312 B（`For` が行を作り直す 272 B と、枠の状態の並びの 40 B）を足した値である。欄が足す割り当てはほかに 0 だった。1 打は 23.4〜24.5 µs で、その大半（15〜16 µs）は作り直した行の祖先の flex の行を測り直す Core のレイアウトの段である（欄の働きなしに同じ形の行を作り直す形も 15.6〜15.9 µs）。入れ子の flex で汚れていない兄弟を測り直すこの費用は、行 L17（[Issue #1361](https://github.com/YUKIKEDA/XylemUI/issues/1361)）が扱う。MaskedTextBox の 1 打は、同じ文字の TextField より 48 B（生の値の文字列）多いだけだった
- **確かめ方:** 入力は §12.4 のキーとポインタの注入で入れる
  - `XylemUI.Primitives.Tests`（文字に HarfBuzz の要るテストは、行 B7 と同じく `XylemUI.Desktop.Tests` に置く）: `Field` の関係（Attach の有無、described-by の順、誤りの時だけの error-message と Invalid）、見せる誤りの順（問い 25）、必須（問い 24）、「いつ見せるか」の 3 つと上書き、`Form` の検証と最初の誤りへのフォーカス、`Reset`・`ClearErrors`、`Form` の外の `Field`、formatter の道（打鍵・貼り付け・削除・IME の確定・SetValue のどれも通り、変換中は通らず、元に戻すが整形の後を戻す）、組み込みの 4 つ、formatter の順（OTP の「123-456」が「123456」になる）、1 つの編集の順（問い 47）、不可分の範囲のずれと外れ方（問い 45）、`@` の語の既定の規則（問い 44）とキャレットの動きで閉じること（問い 43）、MaskedTextBox の文法の字の表の各行・打鍵・Backspace・貼り付け（問い 55〜58）、OTP の欄の上書きと `OnComplete`（問い 52・54）、チップの消し方とキー（問い 48〜50）、トークンの欄の値と同じ項目を足さないこと（問い 68）、`FromText` の有無と `false` を返した時（問い 69、PR #1212 の問い 17）、一覧が見えている時と見えていない時の Enter（問い 70）、範囲の取り消しとやり直し・アプリが文字を書いた時・コピーと貼り付け（問い 71〜73）、OTP の欄の a11y の値と残りの字数の説明（問い 75・76）、`OnRejected` の理由と貼り付けで 1 字ごとに呼ぶこと（問い 77）、`FieldParts` の中身（問い 59）、`MinLines`・`MaxLines`、各部品のキーの表の各行（修飾キーを含む）、a11y の役の表の各行
  - IME（行 P02c のテストの形）: formatter とパスワードの欄の IME の停止
  - `XylemUI.Theme.Fluent.Tests` と golden: 実装の 7 つ目（メンションの色、`Field` の縦と横、`Fluent.FieldLayout`、NumberBox の Compact のボタン。問い 74・78〜80 を含む）
  - 費用（`XylemUI.E2E`）: 上の「測ること」
  - 実機: Narrator と NVDA で、`Field` の誤りの読み上げ（問い 10）、NumberBox の値の文字（問い 38）を、実装の 1 つ目・3 つ目でオーナーが確かめる。OTP の欄の残りの字数（問い 76）は、オーナーが手で確かめる代わりに、NVDA の ja と en のテスト（`tests/XylemUI.ScreenReader.Tests/SampleSpeechTests.cs` の `TextInput_OneTimeCode_ReadsTheCharactersRemaining`。`samples/TextInput` の「Code」の欄）で確かめる（2026-12-21 にオーナーが決定、[PR #1507 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1507#issuecomment-7901841678)）
    - チップの「選択済み」の読み方（問い 49）は、PR #1499 の問い 13 で、オーナーの手での確かめに代えて NVDA のテストで確かめると決まった（[PR #1499 のコメント 7898976185](https://github.com/YUKIKEDA/XylemUI/pull/1499#issuecomment-7898976185)）。`samples/TextInput` にチップ 2 つ（Apple と Banana）のトークンの欄「Fruits」を足し、`tests/XylemUI.ScreenReader.Tests` の `SampleSpeechTests.TextInput_MovingAmongTheChips_ReadsTheListNameAndTheSelectedChips` が、英語と日本語の NVDA で確かめる。チップの並びへ Tab で入ると並びの名前「選んだ項目 Fruits」（「Selected items Fruits」）とリストを読み、チップの間を動くと各チップを位置と一緒に「Apple 1の2」「Banana 2の2」（「Apple 1 of 2」「Banana 2 of 2」）と読み、「選択なし」（「not selected」）とは読まない。NVDA は、選べるリストの項目が選ばれている時は何も言わず、選ばれていない時だけ「選択なし」と言う（NVDA の `controlTypes/processAndLabelStates.py`）ので、これが選択済みの読み方である。テストは CI で走る
    - 問い 10 の結果（2026-12-12、[Issue #1151 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7645917259)）: オーナーが、実装の 1 つ目（PR #1231）のフォームの枠を使い捨ての見本で Narrator で確かめ、「問題ありませんでした」と報告した。確かめたのは、必須の読み上げ、補助の文、送信で誤りが出る時と最初の誤りの欄へフォーカスが移る時、規則の誤りと部品の誤りが出る時と消える時の 4 つである。NVDA はこの機械に入っていないので、NVDA での確認は行 Q27（[Issue #1253](https://github.com/YUKIKEDA/XylemUI/issues/1253)）でまとめて行う（オーナーが決定）
- **実装の PR の分け方（決定（[PR #1212 の問い 13](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)）。1 巡目のコメントの案に、2・3 巡目の問いを足した）:** どの PR も、入れる部品のキーと a11y を同じ PR に持ち、半分だけの機能を出さない（`scope` の規則）
  1. フォームの枠: `Field`・`FieldParts`・`Form`・`FormState`・`FieldValidation<T>`・`FieldContext`、必須、部品の誤り、「いつ見せるか」、`Reset`・`ClearErrors`、described-by、ライブリージョン（問い 8〜12・23〜30・59）。行 B7 の `PromptAsync` と行 B12 の欄が待つので、最初に入れる
  2. 編集の通り道: formatter と組み込みの 4 つ、formatter の順、飾りの口、`TextEditing` の不可分の範囲と 1 つの編集の順、範囲の取り消しとやり直し・アプリが文字を書いた時・コピーと貼り付け、`MinLines`・`MaxLines`、`Leading`・`Trailing`（問い 1・2・7・34・45〜47・53・71〜73）。問い 71〜73 は、範囲の API を公開するこの PR に入れる（決定（[実装の 2 つ目の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646393623)）。範囲の API だけを先に出すと、取り消しで範囲が戻らない半分の機能になる）
  3. パスワードの欄と NumberBox（12 巡目、問い 13〜20・35〜40）。通貨の `TryParse`（問い 16）もここで足す。行 B1 の RepeatButton の後
  4. MaskedTextBox と OTP の欄（問い 41・42・51〜58・75〜77）
  5. 検索の欄・AutoComplete と打てる ComboBox・`@` の欄・トークンの欄（問い 3〜6・31〜33・43・44・48〜50・68〜70）。行 PP1 の実装の 2 つ目の後。次の 3 つの PR に分ける（決定（[実装の 5 つ目の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7886665752)）。1 つの PR では大きすぎる）
     - 5a. 検索の欄と、`Trailing` のある欄への候補の一覧・一覧を付けた欄の役・選んだ時の送信（問い 4〜6・31・32。PR #1482）
     - 5b. AutoComplete と打てる ComboBox（問い 3・33。PR #1482 のレビューの任意の指摘 O1〜O3 もここで直す）
     - 5c. `@` の欄とトークンの欄（問い 43・44・48〜50・68〜70）
  6. 情報ボタン付きのラベルとその場で編集できるラベル（問い 21・22）。行 B7 の実装の 2 つ目の後
  7. Theme.Fluent（問い 60〜67・74・78〜80。行 B1 の実装の 5 つ目の後）。1〜3 の部品（TextField・パスワードの欄・NumberBox・`Field`）の見た目と golden を、先に 1 つの PR（枝 `feat/1151-fluent-inputs`）で入れる。4〜6 の部品の見た目と golden は、それぞれの部品の PR に Primitives と一緒に入れる（PR #1488 の問い 1 で、2026-12-20 にオーナーが推奨のとおりに決定。[PR #1488 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1488#issuecomment-7887651575)。4〜6 はまだマージされておらず、見た目の無い部品の PR を後で見た目だけ足す PR と分けると、部品ごとに 2 度 golden を撮ることになる）

**スクロールの組（行 B10。Grill の 12 巡目（Issue #927）と Issue #1310）:** §13.1「出す部品の範囲」の組 B10 の部品、ScrollBar と目盛り付きの ScrollBar である。比べた版は、WinUI 3 が `.repos/microsoft-ui-xaml` のコミット `3f2cbed9`、Avalonia が 12.1.4（テーマの XAML は作業木に無いので tag `12.1.4` のオブジェクトで読んだ）、Flutter が 3.47.8、zed が v1.25.3 である。WinUI のパスは `dxaml/xcp/dxaml/lib/` か `controls/dev/` から、Avalonia は `src/` から、Flutter は `packages/flutter/lib/src/` から、zed は `crates/` から書く。12 巡目で決まったことには「12 巡目」と書く。そのほかの項は、この設計が推奨した形を、設計の PR #1311 の問い 1〜16 でオーナーが選んで決めた。記録は Issue #1310 のコメント（https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7656151990 ）を正とし、オーナーはその内容を PR #1311 のコメントで確かめた（https://github.com/YUKIKEDA/XylemUI/pull/1311#issuecomment-7665329915 ）。決めた問いの番号を項ごとに書く。問い 1〜16 に無かった細部（A1〜A6）、実装の 2 つ目（PR #1317）の 9 点（B1〜B9）、3 つ目（PR #1329）の 11 点（C1〜C11）と、`.Pinned()` を公開にすること（D）は、2026-12-13 にオーナーがすべて推奨の (a) を選んで決めた（[Issue #1310 のコメント 7667342287](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7667342287)）。項ごとにその番号を書く。

- **決まったこと（12 巡目）:** 見えるスクロールバーはこの行の Primitives の部品で、Core のスクロールする箱（§3.4.1）は棒を描かない。部品は箱の `ScrollState` を読み書きする。Core には、中身と一緒に動かない重ねる場所と、「スクロールした」の知らせを足す。棒は既定で OS の設定に従い（Windows の `UISettings.AutoHideScrollBars` が真なら中身に重ねて隠れ、偽なら常に見せる）、アプリが棒ごとに選べる（zed の `ShowScrollbar::System`、`ui/src/components/scrollbar.rs` 43〜54・327〜337 行目）。棒は Tab で止まらず、キーでのスクロールは箱が持つ（§7「キーボードでのスクロール」）。a11y では役 ScrollBar の節を出し、RangeValue は読み取りだけである（§4.4.1 の表の ScrollBar の行。子の節は持たない）
- **重ねる場所（問い 1 で決定）:** スクロールする箱の子に印 `.Pinned()` を付けると、その子は中身と一緒に動かない。後で `.Absolute()` を呼ぶと印は外れ、ふつうの絶対位置の子に戻る（`.Pinned()` と `.Absolute()` は後に呼んだ方が勝つ。Issue #1574。オーナーが [PR #1591 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1591#issuecomment-7959378142) で決定）。印の子は絶対位置の子として layout し、置く元の箱は、枠線の内側の箱（padding の箱に、`ScrollbarWidth` の溝を足した箱）である。スクロールできる範囲（§3.4.1）には数えない。描く段では、ほかの子を −offset 平行移動した後に、平行移動せずに描く。ヒットは中身より上で、ホイールは今と同じく bubble で箱に届く。棒の上でホイールを回しても中身が動く（Avalonia の `ScrollBar` は、受けたホイールを箱の presenter に送り直す。`Avalonia.Controls/Primitives/ScrollBar.cs` 265〜283 行目）。棒のほかに、一覧の上に浮かぶ「末尾へ」のボタンも同じ印で置ける。比べた 4 つは、棒を箱の外の兄弟か、箱を包む親に置く。WinUI の `ScrollView` は、presenter を格子の 2 行 2 列に広げ、棒を右と下のセルに置く（`controls/dev/ScrollView/ScrollView.xaml` 162〜168 行目）。Avalonia は、テンプレートの `Grid` に presenter と 2 本の棒を並べる（`Avalonia.Themes.Fluent/Controls/ScrollViewer.xaml` 26〜51 行目）。Flutter は、子を包む `CustomPaint` の `foregroundPainter` で描く（`widgets/scrollbar.dart` 2268〜2271 行目）。zed は、棒をスクロールする要素の子に置き（`ui/src/components/scrollbar.rs` 268 行目）、一覧の飾りでは位置を `-scroll_offset` で打ち消す（同 282〜285 行目）。XylemUI では、12 巡目が場所を Core に置くと決めたので、包む親でなく箱の子にする。別の口（`.ScrollOverlay(...)`）で子と別の並びに持つ形は、問い 1 の代わりの案である
- **「スクロールした」の知らせ（問い 2 で決定）:** `ScrollState` に、位置を変えた入力の種類を渡す知らせ `Scrolled`（`ScrollSource`: ホイール、タッチとタッチパッドのパン、キー、棒、見える所まで動かすこと、アプリの `ScrollTo`）を足す。位置の Signal（`Offset`）だけでは、何が動かしたかが分からない。WinUI は、タッチのパンでは細い印（TouchIndicator）を、マウスでは棒（MouseIndicator）を出し分ける（`dxaml/xcp/dxaml/lib/ScrollViewer_Partial.cpp` 2723〜2728・14662〜14680 行目）。知らせは位置が実際に変わった時だけ出し、配る時に割り当てない
- **実装の 2 つ目で決めたこと（B1〜B9 で決定。番号は B の番号）:** 問い 1・2 が決めていない次の 9 点。PR #1317 が実装する。8 と 9 は挙動を変える（前の head と、印の無い絶対位置の子との違い）。「代わりの案」は退けた案である
  1. ドラッグ＆ドロップの間の端の自動スクロールは `App` で知らせる。Flutter の `EdgeDraggingAutoScroller` も、アプリの口と同じ `position.animateTo` で動かす（`widgets/scrollable_helpers.dart` 156・313 行目）。代わりの案は、種類（`DragDrop`）を足すこと
  2. 印の子にフォーカスが入っても、その親の箱は動かさない（印の子は中身と一緒に動かないため）。その外の祖先の箱は今までどおり動かす。WinUI の `ScrollPresenter` も、中身の下に無い対象の「見える所へ」の頼みを無視する（`controls/dev/ScrollPresenter/ScrollPresenter.cpp` 4402〜4425 行目）。代わりの案は、印の子でも親の箱を動かすこと
  3. タッチ・ペン・タッチパッドのパンの後の fling も `Pan` で知らせる。WinUI は慣性を操作の続きとして扱い、出す印（TouchIndicator）を変えない（`ScrollPresenter.cpp` 1017・1103 行目、`controls/dev/ScrollView/ScrollView.cpp` 938〜952・1008〜1022 行目）。Flutter の慣性の更新は指の情報を持たない（`widgets/scroll_activity.dart` 104〜109・584 行目）。代わりの案は、種類（`Fling`）を足すこと
  4. layout が縮んだ範囲に位置を戻す時、仮想化した一覧が測った後に位置を合わせ直す時、回る一覧がリングを付け替えて位置を戻す時（行は見えている所から動かない）は知らせない。Flutter の `correctPixels` も知らせない（`widgets/scroll_position.dart` 438〜440・698〜710 行目）。WinUI と Avalonia は、戻した位置でも知らせる（`ScrollPresenter.cpp` 5711〜5729 行目、Avalonia の `Avalonia.Controls/ScrollViewer.cs` 881〜897 行目）。代わりの案は、種類（`Layout`）を足して知らせること
  5. `Wheel` は、精密タッチパッドが `WM_MOUSEWHEEL` で送るスクロールを含む。DirectManipulation で来るタッチパッドのパンは `Pan` である。Flutter の Windows の窓も、`WM_MOUSEWHEEL` をマウスとして渡し（engine の `shell/platform/windows/flutter_window.cc` 781〜790 行目）、タッチパッドのパンは DirectManipulation から渡す（同じフォルダの `direct_manipulation.cc` 89 行目）。代わりの案は、`WM_MOUSEWHEEL` のうちタッチパッドから来たものを見分けて `Pan` にすること
  6. 支援技術の SetScrollOffset（行 AX4 の `WindowInput.ScrollTo`）は `App` で知らせる。WinUI の `ScrollPresenterAutomationPeer::SetScrollPercent` も、アプリと同じ `ScrollTo` の口で動かす（`controls/dev/ScrollPresenter/ScrollPresenterAutomationPeer.cpp` 113〜167 行目）。代わりの案は、種類（`Accessibility`）を足すこと
  7. 回る一覧（`LoopBlock`）の `ScrollToIndex` と、ドラッグや fling が行の間で止まった後に中央の行へ寄せる動きは `App` で知らせる。Avalonia の `DateTimePickerPanel` も、ジェスチャの終わりにアプリと同じ `Offset` を書いて寄せる（`Avalonia.Controls/DateTimePickers/DateTimePickerPanel.cs` 596〜604 行目）。代わりの案は、寄せを `Pan` の続きとすること
  8. **挙動を変える:** 両側の inset が auto の軸では、印の子の静的な位置を枠線の内側の箱の始まりにする（flex・block・grid のどれでも）。前の head は grid だけがそうで、flex と block は内容の箱の位置だった。代わりの案は、印の無い絶対位置の子と同じ静的な位置（flex と block は内容の箱）
  9. **挙動を変える:** スクロールしない親では `Pinned` は何もしない。layout（置く箱、静的な位置、範囲）と描く段のどちらも、親がスクロールする箱の時だけ印を扱う。スクロールしない親では、印の無い絶対位置の子と同じ所に置き、同じ順で描く。代わりの案は、どの親でも枠線の内側の箱に置き、最後に描くこと
- **棒が読むもの（問い 3 で決定）:** 棒は、位置・最大・見える大きさの 3 つの Signal と、位置を書く口を持つ小さなインタフェースを受ける。`ScrollState` はそれを実装する。描く関数で自分の中身を描く部品（行 DV1 の文書の表示、見える行だけを描くエディタ）は、layout が範囲を書く `ScrollState` を持てないので、自分で実装する。zed も、棒はインタフェース `ScrollableHandle` を読む（`ui/src/components/scrollbar.rs` 1086〜1104 行目）。WinUI と Avalonia の `ScrollBar` は値と最大と見える大きさを持つ範囲の部品で、箱から離しても使える（Avalonia の `ScrollBar.cs` 38〜41 行目の `ViewportSize`）
- **見せ方（問い 4・5 で決定）:** 棒ごとの設定 `ScrollBarVisibility` は、`System`（既定。OS の設定に従う）・`AutoHide`・`Always`・`Never` の 4 つである（zed の `ShowScrollbar` の 4 つと同じ）。どの値でも、`MaxOffset` が 0 の軸の棒は見せない（Avalonia の `ScrollBarVisibility.Auto` と同じ。`ScrollBar.cs` 189 行目）。隠れる棒（`AutoHide`、または OS の設定が真の `System`）は中身に重ね、場所を取らない。常に見せる棒は、その軸が `Scroll` のとき、`ScrollbarWidth`（§3.4.1）を棒の太さにして溝を取る。中身の幅は、スクロールできるかどうかで変わらない（zed の `with_stable_track_along`、`scrollbar.rs` 545 行目と、溝を取る条件の 363〜388 行目。CSS の `overflow: scroll`）。WinUI は常に見せる棒も中身に重ね（`ScrollView.xaml` 162 行目の presenter は 2 行 2 列に広がる）、Avalonia は自動で隠さない時だけ presenter を 1 つのセルに戻して場所を取る（`ScrollViewer.xaml` 69〜72 行目）。Windows の「スクロールバーを常に表示する」は a11y の設定なので、それを選んだ利用者の中身を棒で覆わない
- **隠れ方と広がり方（問い 9・10 で決定）:** Primitives の部品が、棒の 3 つの状態（隠れている、細い、広がった）と時間を持ち、テーマは状態を見た目にする。隠れる棒は、位置の変化と、箱の上でのマウスとペンの動きで細い形で出て、2 秒何もなければ隠れる（WinUI の `ScrollView.h` 382 行目の `s_noIndicatorCountdown` と `CommonStyles/ScrollBar_themeresources.xaml` 178 行目の `ScrollBarContractDelay`。箱の上でポインタが動くと出すのは `ScrollView.cpp` 588〜618 行目）。棒の上にポインタが 0.4 秒あると広がり、離れて 0.5 秒で細く戻る（同じ XAML の 188〜189 行目）。A1 で決定: ポインタが棒の上にある間とドラッグの間は隠れない。Avalonia は広がるまで 0.5 秒、戻るまで 2 秒（`ScrollBar.cs` 72〜79 行目）、zed は 1 秒で隠れ（`scrollbar.rs` 25 行目）、Flutter は 600 ms で消し始める（`widgets/scrollbar.dart` 44 行目）。時間は窓の時計（§2.14）で数える。A2 で決定: OS が動きを減らすよう求めている時（§6.0）は、テーマが消え方のアニメーションを付けない
- **押した時（問い 6〜8・11 で決定）:** つまみのドラッグは、つまみの中で押した点を保ち、ポインタの位置を溝の中の割合にして、そのときの最大の位置に掛ける（下の「仮想化した一覧」）。式は、位置 = (ポインタ − 溝の始まり − つまみの中で押した点) ÷ (溝の長さ − つまみの長さ) × 最大の位置で、0 と最大の位置の間に収める。溝を押すと、押した側へ 1 ページ動き、押している間は繰り返し、つまみがポインタに着いたら止まる（WinUI は溝の 2 つの `RepeatButton`、`ScrollBar_themeresources.xaml` 682・688 行目。Avalonia は `PART_PageUpButton` と `PART_PageDownButton`、`ScrollBar.cs` 31〜33・461〜469 行目）。1 ページは、キーの PageDown と同じく見える大きさの 0.8 倍である（§7「キーボードでのスクロール」、Flutter の `widgets/scrollable_helpers.dart` 445 行目。Flutter の棒も溝を押すとこの量だけ動く、`widgets/scrollbar.dart` 1850〜1885 行目。Avalonia の 1 ページは見える大きさの 1 倍、`ScrollViewer.cs` 428〜433 行目）。部品は両端に矢印の片を持ち、押すとキーの矢印と同じ 50 画素動いて、押している間は繰り返す（WinUI は広がった時に矢印を見せる。`ScrollBar_themeresources.xaml` 681〜703 行目。Avalonia の `SmallChange` は 16、`ScrollViewer.cs` 158 行目。Flutter と zed の棒には矢印が無い）。矢印を見せるかはテーマが決める。繰り返しの最初の遅れは行 B1 の RepeatButton と同じく OS のキーの繰り返しの遅れで、間隔は WinUI と同じ 50 ms である（同じ XAML の 681〜703 行目の `Interval="50"`）。棒はフォーカスを取らず、押してもフォーカスは元の所に残る（WinUI の `AllowFocusOnInteraction="False"`、同 681 行目。Avalonia の `FocusableProperty.OverrideMetadata<ScrollBar>(new(false))`、`ScrollBar.cs` 101 行目）。押すとポインタをキャプチャする（WinUI の `ScrollBar::OnPointerPressed`、`ScrollBar_Partial.cpp` 568〜601 行目） スナップを付けた箱（§3.4.1「スナップ」）では、つまみを離した時に近い方の境目へ跳ぶ（行 B4 の実装の 3 つ目の問い 56）。矢印と溝の 1 歩は、その向きの次の境目へ跳ぶ（PR #1420 の (a)）
- **つまみは変形で動かす（最小の長さは問い 7 で決定）:** 位置が変わるフレームでは、つまみのノードの `.Transform`（layout を変えない、§3.4.1「位置は描画とヒットテストでの平行移動」）だけを変える。つまみの長さは layout で決めず、描く段の値にする（行 R14。R14 の問い 1・2 はオーナーが推奨の (a)・(i) を選んで決定、[Issue #1419 のコメント 7860085322](https://github.com/YUKIKEDA/XylemUI/issues/1419#issuecomment-7860085322)）。棒は、長さ = max(最小の長さ, 見える大きさ ÷ (最大の位置 + 見える大きさ) × 溝の長さ)（行 R14 の前の `Height`・`Width` の割合と `MinHeight`・`MinWidth` の layout と同じ値）を、つまみのノードの描く大きさ（§5.0「描く大きさ」）に書く。書くのは、範囲（見える大きさか最大の位置）が変わった時（`Show` の効果）と、溝の長さが変わった時（溝の layout の後の知らせ）だけで、位置だけが変わるフレームでは計算しない（R14 の問い 2）。書き込みは描画とヒットテストの印だけを付けるので、範囲が変わるフレームでも棒の layout の pass は走らない。つまみの layout の長さは最小の長さのままで、押下の判定と位置の換算（上の「押した時」の式の「つまみの長さ」）は描く長さを使う。Flutter 3.47.8 も、範囲が変わると描き直すだけで（`packages/flutter/lib/src/widgets/scrollbar.dart` 523〜540 行目の `update`）、`paint` が `_setThumbExtent()` でつまみの長さを決め（653・669 行目、本体は 430〜468 行目）、押下の判定もその時の矩形で行う（619 行目の `_thumbRect`、790〜818 行目の `hitTestOnlyThumbInteractive`）。Flutter は描くたびに長さを計算するが、XylemUI は変わった時だけ計算する（R14 の問い 2）。WinUI `3f2cbed9` は長さを layout に書き（`dxaml/xcp/dxaml/lib/ScrollBar_Partial.cpp` 1496・1520 行目の `put_Width`・`put_Height`）、Avalonia 12.1.4 は arrange で決める（`src/Avalonia.Controls/Primitives/Track.cs` 212〜227・369〜389 行目）。XylemUI は、つまみをテーマとアプリの要素で受ける形（`ScrollBarOptions.Thumb`）とその疑似状態を保ったまま、Flutter と同じく layout を走らせない（R14 の問い 1）。つまみの要素に子がある時、子は描く長さでなく layout の長さ（最小の長さ）の箱の中に並ぶ。Fluent のつまみと素の箱のつまみは子を持たず、描く関数と見た目は描く大きさの箱に描く。目盛り付きの棒の影（下の「目盛り付きの ScrollBar の形」の 7）も、つまみと同じ長さを同じ口で書く。最小の長さは WinUI と同じ 30 画素である（`ScrollBar_themeresources.xaml` 181・183 行目。Flutter は 18、`widgets/scrollbar.dart` 40 行目。zed は 25、`scrollbar.rs` 930 行目）。A3 で決定: 値はテーマとアプリが `ScrollBarOptions.MinThumbLength` で変えられる
- **a11y と文言（問い 12 で決定）:** 棒の節は役 ScrollBar で、向き（AccessKit の orientation）と、読み取りだけの RangeValue（値は位置、最小は 0、最大は最大の位置）を持つ。既定の名前は WinUI と同じく向きの名前 "Vertical"・"Horizontal" で（`ScrollBarAutomationPeer_Partial.cpp` 154〜183 行目、`dxaml/xcp/dxaml/dllsrv/winrt/Microsoft.UI.Xaml.Common.rc` 129〜130 行目）、`PrimitiveStrings` に足して行 LC4 の辞書で訳す（Issue #910）。Avalonia の `ScrollBarAutomationPeer` は名前を付けない（`Avalonia.Controls/Automation/Peers/ScrollBarAutomationPeer.cs` 5〜28 行目）。WinUI は溝と矢印を名前付きのボタンの子として出す（同じ `.rc` の 181〜190 行目）が、§4.4.1 の表のとおり子の節は出さない。隠れている棒も a11y の木に残し、`Never` と、`MaxOffset` が 0 の棒は出さない
- **実装の 3 つ目で決めたこと（C1〜C11 で決定。番号は C の番号）:** PR #1329 が実装する。
  1. 隠れている棒はポインタを通す（ヒットしない）。a11y の木には残す。`Never` の棒の状態はいつも `Hidden` である
  2. 棒の太さ `ScrollBarOptions.Thickness` の既定は 12 で、常に見せる棒が取る溝の幅も同じ値にする（WinUI の `ScrollBarSize`、`CommonStyles/ScrollBar_themeresources.xaml` 180 行目）
  3. 見た目はアプリとテーマが、溝・つまみ・矢印の片ごとに `ScrollBarLook`（向きと、3 つの状態の Signal）を受ける関数で作る。`Arrow` が null なら矢印を置かない
  4. 日本語の既定の名前は「垂直」「水平」にする
  5. 縦と横の棒が両方見える間は、互いの端を棒の太さだけ短くし、角で重ねない
  6. `ScrollBars(this Element container, ScrollBarOptions?)` は、箱に縦と横の棒を印の子として付ける。2 本に同じ options を使い、箱に `ScrollState` が無ければ付け、どちらの軸も `Scroll` でなければ `ArgumentException` を投げる
  7. 箱の上でのマウスとペンの動きで隠れた棒を出し、タッチでは出さない（タッチのパンは `Scrolled` で出る）。単独の `ScrollBar` は `Scrolled` と自分の上のポインタでだけ出る
  8. つまみのドラッグは、ポインタが動いた時だけ位置を書く
  9. 溝と矢印は、押した時にまず 1 回動かし、その後に繰り返す（行 B1 の RepeatButton と同じ）
  10. 繰り返しは、ポインタが押した部分から出るか、つまみがポインタに着くと止まり、戻れば最初の遅れの後に続ける（RepeatButton と同じ）
  11. a11y の範囲の Step は 50、LargeStep は見える大きさの 0.8 倍（キーの量と同じ。読み取りだけなので値は動かさない）
- **目盛り付きの ScrollBar（問い 13 で決定）:** 1 つの部品が、印の並びとラベルの並びの両方を、どちらも任意で受ける。印は（始まりの位置, 終わりの位置, 種類）で、テーマが種類ごとの色で溝に描く。zed のエディタは、カーソル、git の差分、検索の結果、診断を色の付いた範囲として溝に描く（`editor/src/element.rs` 6311〜6331 行目）。ラベルは（位置, 中身）で、重なったラベルは隠す。WinUI の `AnnotatedScrollBar` は、ラベルを位置に置き、重なれば一番下を残して隠し（`controls/dev/AnnotatedScrollBar/AnnotatedScrollBar.cpp` 395〜454 行目）、ポインタの位置の詳しいラベルをアプリに尋ね（`AnnotatedScrollBar.idl` 16〜20・57 行目）、押すとその位置へ飛ぶ（`AnnotatedScrollBar.cpp` 743〜756 行目）。詳しいラベルは、Tooltip（行 P02d2）でなく、Slider の値の吹き出しと同じ一時のポップアップで出す（下の「目盛り付きの ScrollBar の形」の「詳しいラベル」。この項は前に「§13.1 の Tooltip で出す」と書いていて、Grill の 1 巡目の問い 6 で改めた）
- **目盛り付きの ScrollBar の形（Issue #1310 の Grill の 1〜3 巡目で決定）:** 問い 13 の部品の形は、2026-12-13 の 3 巡の Grill で決めた。オーナーはどの問いも推奨の案を選んだ。記録は、1 巡目が [Issue #1310 のコメント 7672947851](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7672947851)、2 巡目が [コメント 7673089905](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7673089905)、3 巡目が [コメント 7673511035](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7673511035) である。項ごとに巡と問いの番号を書く。WinUI の行は `controls/dev/AnnotatedScrollBar/` の `AnnotatedScrollBar.cpp`・`.h`・`.idl`・`.xaml`・`AnnotatedScrollBar_themeresources.xaml` のもので、ファイル名を `.cpp` のように略して書く。どの問いにも無かった 5 つの細部は、この項を書いた設計の PR #1378 で問い、2026-12-13 にオーナーがどれも推奨の (a) を選んだ（[PR #1378 のコメント 7673785515](https://github.com/YUKIKEDA/XylemUI/pull/1378#issuecomment-7673785515)）。その文の頭に「PR #1378 の問い N で決定」と書く
  1. 見せ方と場所（1 巡目の問い 1）: 既定では常に見せ、ラベルの列と棒の分の幅を取る。`AnnotatedScrollBarOptions.Bar` の既定は、`Visibility` が `Always` の `ScrollBarOptions` である。アプリは `Bar.Visibility` で見せ方を選べ、棒が隠れる時は印とラベルも一緒に隠れる。WinUI の `AnnotatedScrollBar` には隠れる状態が無い（`.xaml` 22〜104 行目）
  2. 状態（3 巡目の問い 7）: 見えている間は、いつも広がった形（`ScrollBarState.Expanded`）にする。細い形（`Thin`）と、0.4 秒で広がり 0.5 秒で戻る動きは持たない。隠れている時の状態は `Hidden` である。WinUI の `AnnotatedScrollBar` も状態を持たない（`.xaml` 22〜104 行目）
  3. つまみ（1 巡目の問い 2）: 普通の棒と同じく、見える大きさに比例させ、`Bar.MinThumbLength` を最小にする。WinUI はつまみを 30 × 3 の位置の印にする（`_themeresources.xaml` 35〜36 行目）が、それでは見えている割合が分からないので、ここは WinUI から外れる
  4. 位置の換算（2 巡目の問い 3）: 印とラベルの位置は、中身全体の長さ（最大の位置 + 見える大きさ）に対する割合を溝の長さに掛けて、溝の中の位置にする。zed の印も、行の番号に 1 行あたりの溝の長さを掛ける（`editor/src/element.rs` 10589 行目）。WinUI の式（`.cpp` 471 行目）は採らない
  5. 溝を押した時（1 巡目の問い 3、2 巡目の問い 4・5）: 押した位置へ飛び、離すまでそのままドラッグを続ける。飛んだ時は、つまみの上端（横の棒では始まりの辺）をポインタに合わせる。位置 = (ポインタ − 溝の始まり) ÷ (溝の長さ − つまみの長さ) × 最大の位置で、0 と最大の位置の間に収める（式は決定から導いた作者の細部）。続くドラッグも同じ式で、つまみの中で押した点は保たない。押せる範囲は、ラベルの列を含む部品の幅すべてである。普通の棒は溝の押下で 1 ページずつ動く（上の「押した時」）が、目盛り付きの棒は押すと飛ぶ。WinUI は押すと飛び（`.cpp` 743〜756 行目）、ドラッグを続け（704〜708 行目）、ポインタの位置をつまみの上端にする（752・706 行目）。押下はラベルの列を含む格子で受ける（`.xaml` 40〜46 行目、`.cpp` 230〜234 行目）。zed は押した点につまみの中央を合わせる（`editor/src/element.rs` 6279〜6299 行目）。GTK 4.18.6 は既定で飛び、Shift を押すと 1 ページずつ動く（`gtk/gtkrange.c` 1962〜2008 行目）
  6. ラベル（1 巡目の問い 4、2 巡目の問い 1・2）: 縦の棒では、ラベルの列を中身の側に置いて溝に寄せる。右から左の向きでは縦の棒が箱の左に来る（上の「右から左の棒の側」。PR #1377 が入れる、2 巡目の問い 17）ので、列も鏡にして溝の右に置く。列の幅は、最小 44（WinUI の `LabelsGridMinWidth`、`_themeresources.xaml` 37 行目）から最も長いラベルの幅までである。ラベルの上端を位置に合わせる（WinUI の `.xaml` 9〜17 行目）。横の棒では、ラベルの行を溝の中身の側（上）に置き、ラベルの始まりの辺を位置に合わせる。隠すラベルは WinUI の規則で、次の順に決める（`.cpp` 395〜454 行目。順は 422〜446 行目）。最後のラベルから前へ見ていき、まず、溝の長さの範囲からはみ出すラベルを隠す。はみ出すラベルは、最後のラベルでも隠す。次に、はみ出さないラベルのうち、前に残したラベルと重なるラベルを隠す。重なった時は、最後のラベルを残し、最初のラベルも、最後のラベルと重なる時のほかは残す。「最後を残す」は重なった時だけの規則である（はみ出しを先に見る順は、PR #1379 の O1 でオーナーが決定。[PR #1379 のコメント 7842415540](https://github.com/YUKIKEDA/XylemUI/pull/1379#issuecomment-7842415540)）。横の棒でも、ラベルの幅で同じ規則を使う。この計算は layout の時に、遅らせずに行う。WinUI は 50 ms と 500 ms 遅らせて計算する（`.cpp` 120・133・180・291〜322 行目）。PR #1379 の問い 1 で決定（[PR #1379 のコメント 7674977574](https://github.com/YUKIKEDA/XylemUI/pull/1379#issuecomment-7674977574)）: ラベルの列は、ラベルが無い時（`Labels` か `Label` が null）もいつも作り、縦の棒では幅を 44 以上にする。WinUI の `PART_LabelsGrid` もテンプレートにいつもある（`.xaml` 41〜45 行目）。影（7）と詳しいラベル（9）が出る範囲は、ラベルの有無に関わらずこの列を含む
  7. ホバーの影（2 巡目の問い 6、3 巡目の問い 2・5）: 影と詳しいラベル（下の 9）を出し入れする範囲は、溝とラベルの列を合わせた範囲である（WinUI の `PART_VerticalGrid`、`.xaml` 40 行目。ハンドラは `.cpp` 660・702・711 行目。PR #1378 でオーナーが決定、[PR #1378 のコメント 7842416354](https://github.com/YUKIKEDA/XylemUI/pull/1378#issuecomment-7842416354)）。ラベルの列はラベルが無くても作り、幅は 44 以上なので、この範囲はラベルの有無で変わらない（PR #1379 の問い 1、[PR #1379 のコメント 7674977574](https://github.com/YUKIKEDA/XylemUI/pull/1379#issuecomment-7674977574)）。ポインタがこの範囲に入ると影を出し、範囲の中にある間、押せばつまみが着く所に、つまみと同じ長さの影を描く。範囲から出ると消す。押している間とドラッグの間も消す。タッチでは出さない。下の 12 で取り消された押下の後も出さない。WinUI の影は 30 × 3 の線で（`.xaml` 74〜83 行目）、タッチでも出す（`.cpp` 637〜661 行目は、ポインタの種類によらず `ShowHoverVisuals` を呼ぶ）。PR #1378 の問い 2 で決定: 影の見た目は `AnnotatedScrollBarOptions.Ghost`（`Func<ScrollBarLook, Element>?`。null なら影を出さない）で受ける
  8. 印（1 巡目の問い 5、2 巡目の問い 7）: テーマが種類ごとの見た目を渡し、Primitives はすべての印を 1 つのノードの描く関数で矩形として描く。印ごとに要素は作らない。並べ方は zed と同じで（`editor/src/element.rs` 10556〜10620 行目）、位置の順に見て、同じ種類で隙間が 1 画素以内の印を 1 つの矩形につなぐ。最小の長さ・列・色は、テーマが種類ごとに決める。描く順は、溝、印、つまみである。PR #1378 の問い 1 で決定: 種類ごとの見た目は `AnnotatedScrollBarOptions.Mark`（`Func<int, ScrollMarkLook>?`。null なら印を描かない）で受ける。`ScrollMarkLook` は、色と、軸に交わる向きの始まりと長さ（溝の辺からの論理画素。テーマは列をこれで表す）と、軸の向きの最小の長さ（2 巡目の問い 7）を持つ。軸の向きの最大の長さ `MaxLength`（既定 `float.PositiveInfinity`）は作者の提案（オーナー未確認）で、Fluent の全幅の印の太さ 2（3 巡目の問い 3）を最小と最大の両方で表すために置いた。部品は、印の矩形を作り直す Effect の中でこの関数を呼ぶので、関数が読む Signal（テーマ）が変われば作り直す。ほかに作り直すのは、印の並び、溝の長さ、中身全体の長さが変わった時である（作り直す条件は作者の細部）。PR #1379 の問い 2 で決定（[PR #1379 のコメント 7674977574](https://github.com/YUKIKEDA/XylemUI/pull/1379#issuecomment-7674977574)）: 位置の順に並んでいない印は並べ直し、溝の端を越える印は溝の中へ寄せる。zed は渡された範囲を並べ直さず、溝の中へも寄せない（`editor/src/element.rs` 10589〜10603 行目）
  9. 詳しいラベル（1 巡目の問い 6、2 巡目の問い 8、3 巡目の問い 2）: ポインタが上の 7 の範囲（溝とラベルの列を合わせた範囲）に入るとすぐに出し、ポインタに付いて動かす。1 巡目の問い 6 の記録は「溝に入ったら」と書いているが、出し入れの範囲は PR #1378 のオーナーの決定（上の 7）による。ドラッグの間も出す。Tooltip（行 P02d2。400 ms 待ってから出し、どの押下でも隠れる）は使わず、Slider の値の吹き出し（上の「値の吹き出し」）と同じく、§7.3 の一時のポップアップ（`PopupOptions.IsTooltip`）で出す。中身は `AnnotatedScrollBarOptions.Detail`（`Func<IReadOnlySignal<double>, Element>?`。null なら出さない）で 1 度だけ作り、ポインタの下にある中身の位置を Signal で渡す。ポインタが動いても中身は作り直さない。WinUI は、ポインタが入った時（`.cpp` 637〜661 行目）と動くたび（663〜702 行目）にアプリに尋ね、中身を入れ替える（527〜569 行目）。縦の棒ではポインタの上に出し、横の位置は溝に中心を合わせる。はみ出す時は §7.3「置き場所」の反転とスライドで直す。タッチでは、指に隠れないように、ポインタより 22 上を基準にする（WinUI の `.h` 212 行目の `s_toolTipTouchOffset`、`.cpp` 655〜658 行目）。WinUI は `Placement="Top"` で出し（`.xaml` 46〜50 行目）、ツールチップの幅の半分だけずらす（`.cpp` 559〜566 行目）。PR #1378 の問い 3 で決定: 横の棒では、ポインタの位置に中心を合わせ、溝の上（中身の側）に出す。ポインタが上の 7 の範囲から出ると隠すが、押している間とドラッグの間は出したままにする（縦の棒でも同じとするのは作者の読みで、問い 3 の答えと[コメント 7842416354](https://github.com/YUKIKEDA/XylemUI/pull/1378#issuecomment-7842416354) は縦の棒について書いていない。WinUI も、マウスが格子から出ると隠す。`.cpp` 711〜741 行目）。WinUI の部品は縦の棒だけなので、横の棒の形は、この形を横に広げたものである
  10. キーと a11y（1 巡目の問い 7、3 巡目の問い 11）: 普通の棒と同じである。Tab で止まらず、役 ScrollBar の節を出し、ラベルと印は a11y の木に出さない。文言は足さず、名前は普通の棒の「垂直」「水平」を使う。WinUI も `IsTabStop` を偽にし（`.xaml` 5 行目）、ラベルと矢印を `AccessibilityView="Raw"` で木から外す（15・35・98 行目）。Flutter の棒は a11y の節を出さない（`widgets/scrollbar.dart` 846 行目）
  11. 矢印（1 巡目の問い 8、2 巡目の問い 9）: 1 回に動く量は、既定で見える大きさの 1/8 で、`AnnotatedScrollBarOptions.SmallChange` で変えられる。WinUI と同じ比である（`.h` 206 行目、`.cpp` 484〜490 行目、`.idl` 54 行目）。普通の棒の矢印は 50 画素で動く（上の「押した時」）が、目盛り付きの棒は WinUI に合わせる。押すとすぐに動き、繰り返しは普通の棒と同じである。WinUI は動きを許す設定の時に慣性で動かす（`.cpp` 944〜955 行目）が、普通の棒と §3.4 のキーのスクロールにそろえて、慣性は付けない
  12. 動かす前の知らせと取り消し（1 巡目の問い 9、2 巡目の問い 10、3 巡目の問い 5）: 部品は位置を書く前に、`AnnotatedScrollBarOptions.Scrolling`（`Func<double, AnnotatedScrollBarScrollKind, bool>?`）を、行き先の位置と種類（`Press`・`Drag`・`ArrowStart`・`ArrowEnd`）で呼ぶ。false が返ると、その動きを取り消す。渡す位置は 0 と最大の位置の間に収めておく。取り消しても、ドラッグと矢印の繰り返しは続き、次の動きでまた尋ねる。押した状態とポインタのキャプチャも続き、詳しいラベルは出したままにする。影は出さない（上の 7）。書いた後に出る `Scrolled` の種類は、今までどおり `ScrollSource.ScrollBar` である。WinUI は `Scrolling` の事象の `Cancel` で取り消す（`.idl` 6〜12・24〜29・56 行目、`.cpp` 922〜925・960〜974 行目）。WinUI の押下の処理も、尋ねた答えによらず押した状態にし、キャプチャを取る（`.cpp` 750〜765 行目）
  13. 使えない時（3 巡目の問い 8）: WinUI と同じにする。ラベルと印の色は変えず、つまみと矢印をテーマの使えない時の色にする。押下・ホバー・影・詳しいラベルは受けず、押している最中に使えなくなればキャプチャを離す（`.cpp` 151〜171 行目）
  14. 仮想化した一覧（3 巡目の問い 10）: `AnnotatedScrollBar(VirtualListState list, …)` の多重定義を足す。この形では、印とラベルの位置を行の番号として読み、layout のたびに、その行の中身の位置（測った長さか見積もり。§3.4「大きさのキャッシュ」）に直す。zed も、印を行の番号で持ち、1 行の長さを掛けて溝の位置にする（`editor/src/element.rs` 6372〜6399・10589 行目）。PR #1378 の問い 4 で決定: この多重定義では、詳しいラベルの Signal も行の番号（小数）で渡す。`Scrolling` には、どちらの形でも中身の位置を渡す
- **目盛り付きの ScrollBar の Theme.Fluent の見た目（Grill の 2・3 巡目で決定。記録は上の項と同じ）:** 値は WinUI `3f2cbed9` の `AnnotatedScrollBar` から写し、無い値は普通の Fluent の棒（PR #1374 の「Theme.Fluent の見た目」）にそろえる。設計と Grill に無かった 5 つの細部は、実装の 7 つ目の PR の問い 1〜5 で、2026-12-19 にオーナーがどれも推奨の (a) を選んで決めた（[Issue #1310 のコメント 7857658424](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7857658424)）。その文の頭に「PR 7 の問い N で決定」と書く。作者が決めた細部は「提案」と書く。実装は `src/XylemUI.Theme.Fluent/Fluent.AnnotatedScrollBar.cs` で、溝・つまみ・矢印・影の片は普通の棒の片（`Fluent.ScrollBar.cs`）を目盛り付きの棒の色で使う
  1. 入口（3 巡目の問い 9）: `Fluent.AnnotatedScrollBarOptions(visibility, style, marks, detail)` が、`Bar`・`Mark`・`Label`・`Detail`・`Ghost` を埋めた `AnnotatedScrollBarOptions` を返す。印の色は、名前付きの色（Brand・Danger・Warning・Success・Informative・Neutral）か、生の色で選ぶ。詳しいラベルの枠は Fluent が付け、アプリの `detail` は中身だけを作る。Primitives に枠の口（`DetailFrame`）は足さない。引数の型は PR #1378 の問い 5 で決めた（下の「公開する形」）。`marks[Kind]` がその種類の見た目で、列の数は `Column` の最大 + 1 である
  2. つまみと溝（2 巡目の問い 11、3 巡目の問い 7）: 形は普通の Fluent の棒の広がった形（見える太さ 6）で、溝はいつも塗る。色は WinUI の `AnnotatedScrollBar` と同じ Accent（`AccentFillColorDefault`。ハイコントラストでは Highlight。`_themeresources.xaml` 11・21・31 行目）である。PR 7 の問い 5 で決定: Accent は `colorCompoundBrandBackground`（明 `brand[80]`、暗 `brand[100]`、ハイコントラスト Highlight）で塗る。Fluent v9 の Slider と Switch がブランドの色の塗りに使うトークンである（fluentui `f9720c35` の `react-slider/library/src/components/Slider/useSliderStyles.styles.ts` 74〜75 行目、`react-switch/library/src/components/Switch/useSwitchStyles.styles.ts` 160 行目）。明の `brand[80]` は WinUI の AccentDark1 に近い（§13.2「ブランドの 16 段の作り方」）。暗の `brand[100]` は WinUI の AccentLight2 より暗い。つまみはポインタの下でも押しても色を変えない（WinUI も 1 つのブラシ、`.xaml` 84〜92 行目）。提案: 使えない時のつまみは、普通の棒と同じ `ControlStrongFillColorDisabled`（ハイコントラストでは GrayText）にする。WinUI の目盛り付きの棒には使えない時のつまみの色が無いので、無い値として普通の棒にそろえた。アプリの `ScrollBarStyle` は普通の棒と同じく効く
  3. 矢印（2 巡目の問い 14）: いつも見せる。Caret の Filled 12 を 8 画素で描き、色は `TextFillColorPrimary`、ポインタの下は `TextFillColorSecondary`、押した時は `TextFillColorTertiary`、使えない時は `TextFillColorDisabled` である（`_themeresources.xaml` 15〜19 行目。ハイコントラストは 26〜29 行目）。提案: この 4 色は、普通の棒と同じく WinUI の値を内部の色として写す（明 #E4000000・#9E000000・#72000000・#5C000000、暗 #FFFFFF・#C5FFFFFF・#87FFFFFF・#5DFFFFFF。`controls/dev/CommonStyles/Common_themeresources_any.xaml` 215〜218・5〜8 行目）。PR 7 の問い 1 で決定: 片は軸の向きに 16 で、交わる向きは溝と同じ太さ（12）にする。WinUI の矢印は最小 16 × 16（`_themeresources.xaml` 43〜44 行目）だが、44 以上ある格子の右に寄せた RepeatButton の大きさで、XylemUI の片は溝の列（Primitives が棒の太さにする）に置く。この項は前に「片の大きさは最小 16 × 16」と書いていた。PR 7 の問い 2 で決定: 片は普通の Fluent の棒の片と同じに描く。溝の色で塗って端を丸め（角 6）、押した時は字形を 0.875 倍にする。色だけを目盛り付きの棒の値にする。WinUI の矢印の地は透明（`_themeresources.xaml` 5 行目の `SubtleFillColorTransparent`）で、押しても縮まない
  4. ラベル（2 巡目の問い 12、3 巡目の問い 4）: 字は `body1`（14）、色は `colorNeutralForeground1` である（WinUI のラベルも `BodyTextBlockStyle`、`.xaml` 14 行目）。溝との隔たりは縦も横も 4 で、WinUI の Slider の外の目盛りの隔たりと同じである（`controls/dev/CommonStyles/Slider_themeresources.xaml` 413 行目）。横の棒のラベルの行の高さは、`body1` の行の高さ 20 である。提案: ラベルを作る関数（`AnnotatedScrollBarOptions.Label`）は棒の向きを受けないので、ラベルは縦の溝の側（右。右から左では左）と下の両方に 4 を空ける。縦の棒では下の 4 が、横の棒では横の 4 が、隣のラベルとの隔たりになり、重なりの規則（上の 6）はこの 4 を含む大きさで見る
  5. 詳しいラベル（2 巡目の問い 13）: Fluent のツールチップの見た目で、最大の幅 360、最小の高さ 40（`_themeresources.xaml` 38〜39 行目）、字は semibold である。PR 7 の問い 3 で決定: 字は `body1Strong`（14、semibold、行の高さ 20）にする。WinUI の詳しいラベルは `BaseTextBlockStyle`（`.xaml` 63 行目）で、`BodyTextBlockFontSize`（14）の SemiBold である（`controls/dev/CommonStyles/TextBlock_themeresources.xaml` 10〜13 行目）。枠は Slider の値の吹き出しと同じ Fluent のツールチップ（`colorNeutralBackground1`、`colorTransparentStroke` の縁 1、余白 4・11・6・11、角 `borderRadiusMedium`、`shadow8`）で、提案: 中身は高さの中央に置く（WinUI の `VerticalContentAlignment="Center"`、`.xaml` 53 行目）
  6. 影（3 巡目の問い 1）: WinUI と同じ `AccentFillColorDisabled` で塗る（暗 #28FFFFFF、明 #37000000。`controls/dev/CommonStyles/Common_themeresources_any.xaml` 38・248 行目、`.xaml` 81 行目）。ハイコントラストでは Window の色（同 468 行目）なので、背景と同じで見えない。提案: ハイコントラストでは影を描かない。Window の色で塗ると、見えないまま下の印を覆って消すからである。提案: 影の形はつまみと同じ（太さ 6、角 3）にする。WinUI も影とつまみが同じ形である（`.xaml` 74〜92 行目）
  7. 印（3 巡目の問い 3）: zed の形にする。列の幅は（溝の幅 − 縁 1）÷ 列の数を切り捨てた値で、列の間に隙間を空けない（zed の `editor/src/element.rs` 10565〜10568 行目は、列を 3 つに固定して同じ式で幅を出す）。全幅の印は太さ 2 である（zed の `LINE_MARKER_HEIGHT`、同 10397 行目）。ハイコントラストでは、どの種類も CanvasText で描き、種類は列で見分ける。つまみは印の上に描く。縁の 1 は中身の側にあり、列の印の軸の向きの最小の長さは zed の `MIN_MARKER_HEIGHT` の 5 である（同 10398・10565〜10577 行目）。PR 7 の問い 4 で決定: 名前付きの色は、Fluent v9 の Badge の ghost の文字の色にする（`react-badge/library/src/components/Badge/useBadgeStyles.styles.ts` 148〜172 行目）。Brand は `colorBrandForeground1`、Danger は `colorPaletteRedForeground3`、Warning は `colorPaletteYellowForeground2`、Success は `colorPaletteGreenForeground3`、Informative は `colorNeutralForeground3` である。Neutral は Badge に無いので、`colorNeutralForeground1`（Badge の important、同 155〜157 行目）にする。中立の地の上で読める色として作られた組である。ハイコントラストでは、アプリの生の色も CanvasText にする。提案: `marks` に無い種類の印は描かない
  8. golden（3 巡目の問い 6）: テーマごとに 1 枚（明・暗・ハイコントラスト）にする。1 枚に、縦の棒、ポインタの下の棒（影と詳しいラベル）、右から左の棒、横の棒、使えない棒をまとめる。PR #1374 の golden と同じ形である
- **目盛り付きの ScrollBar の測ること（2 巡目の問い 16 で決定）:** 1. ラベル 50 個・印 1 万個の棒を付けた箱をホイールでスクロールするフレームは、layout の pass が 0 回で、割り当てが 0 バイトである。2. 詳しいラベルをポインタで動かすフレームの割り当ては 0 バイトである。3. 印 1 万個をつなぎ直す時間は 1 ms 以下である。4. 普通の棒との描く段の時間の差を示し、5 % を超えたら原因を調べる
- **目盛り付きの ScrollBar の確かめ方（作者の判断。§12.1 の層）:** Primitives（ヘッドレス）: 押して飛ぶ位置と続くドラッグ、縦と横のラベルの重なりとはみ出し、印のつなぎ方、影の出し入れ（タッチで出ないこと）、詳しいラベルの出し入れと位置（タッチの 22）、矢印の 1/8 と `SmallChange`、取り消し、使えない時、a11y の木にラベルと印が無いこと、右から左の列の側、仮想化した一覧の行の番号。WARP: 上の golden。測ることの 1〜4 は NativeAOT の Release で測る（`.cursor/rules/bench.mdc`）
- **仮想化した一覧（問い 14 で決定）:** 棒は `VirtualListState.Scroll`（§3.4）をそのまま読む。位置と最大は見積もりを含み（§3.4「大きさのキャッシュ」）、行を測るとつまみが少し動く。ドラッグは、ポインタの位置の割合を今の最大の位置に掛けるので、ドラッグの途中で見積もりが変わっても、つまみはポインタの下に残る。zed は、溝の中のつまみの始まりの割合を最大の位置に掛ける（`scrollbar.rs` 1121〜1152 行目の `compute_click_offset`）。WinUI は、ドラッグの量を最大の位置に直して足していく（`ScrollBar_Partial.cpp` 1024〜1075 行目の `m_dragValue += offset`）ので、最大が変わるとつまみがポインタから離れる
- **棒を付ける部品（問い 15 で決定。形と範囲は実装の 5 つ目の PR の問い 1〜3 で決定、記録は [Issue #1310 のコメント 7672277094](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7672277094)）:** 軸が `Scroll` の箱を持つ Primitives の部品は、どれも自分の箱に `ScrollBars` で棒を付ける（問い 2）。ListBox、Tree、表、Select の一覧、CandidateList、複数行の TextField、ダイアログの本文、列の表示の横の軸である。表・格子の一覧・列のあるツリーのように行 B4 でこれから作る部品も、作る PR で付ける。回る一覧（RollingPicker）と TabStrip の帯は付けない（回る一覧は端が無く、WinUI の `LoopingSelector` にも棒が無い。帯の軸は `Hidden` で、送りのボタンで動く）。Flutter 3.47.8 も、デスクトップではスクロールする箱すべてに `RawScrollbar` を付ける（`widgets/scroll_configuration.dart` 160〜168 行目、`widgets/scrollable.dart` 1002〜1006 行目）。部品の options は `ScrollBarOptions? ScrollBars` を持ち、null なら既定（`System`、見た目なし）である。見せ方は `ScrollBars = new() { Visibility = ... }` で変え、Fluent の見た目は `Fluent.ScrollBarOptions(visibility)` を渡す（問い 1）。WinUI と Avalonia は、部品ごとに見せ方だけを attached property で受け、見た目はテーマのスタイルが一括で決める（WinUI `controls/dev/CommonStyles/ListBox_themeresources.xaml` 202 行目、Avalonia `Avalonia.Themes.Fluent/Controls/ListBox.xaml` 20〜21・35〜36 行目）。XylemUI には一括のスタイルが無く、見た目は `ScrollBarOptions` の関数で渡すので、options が `ScrollBarOptions` を受ける。複数行の TextField は縦の軸を `Scroll` にして棒を付け、ホイールでも動く（問い 3。前は `Hidden` で、ホイールで動かなかった）。1 行の欄は `Hidden` のままで、棒を付けない（Flutter の `widgets/editable_text.dart` 5933 行目の `scrollbars: _isMultiline`）。棒は a11y の節とドラッグという振る舞いを持つので、見た目だけのテーマに任せず、Primitives だけを使うアプリにも出す。仮想化した一覧の印の子（棒）は、行の範囲に関わらず一覧の子として a11y の木に出る。行を入れ子にする一覧（Tree）では、印の子が一覧の子で、行の節はその後に並ぶ（`AccessibilityNode.Outline` は子の後）。複数行の TextField の棒は a11y の木に出ない。欄の役割 `Edit` は子なしの役だからで（§4.4.1 の役の表）、支援技術は欄の値と位置で読む。WinUI の TextBox も、テンプレートの `ScrollViewer` を `AutomationProperties.AccessibilityView="Raw"` にして UIA の木から外す（`controls/dev/CommonStyles/TextBox_themeresources.xaml` 337 行目）
- **右から左の棒の側（問い 17 で決定。目盛り付きの ScrollBar の Grill の 2 巡目で、行の外で見つけた点。記録は [Issue #1310 のコメント 7673089905](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7673089905)）:** `ScrollBars` は、棒を作る所のロケール（`Localization.Locale`）の書字の向き（`Localization.DirectionOf`）を読み、右から左なら縦の棒を箱の左に、左から右なら右に置く。ロケールが変われば置き直す。横の棒はどちらでも下である。2 本が見える間の角は、右から左では左下になり、横の棒の始まりを縦の棒の太さだけ空ける。Flutter 3.47.8 も、縦の棒を書字の向きで左右に置き、横の棒は下に置く（`widgets/scrollbar.dart` 492〜498 行目の `_resolvedOrientation`）。つまみの位置と矢印の向きは鏡にしない。XylemUI のスクロールの位置は、向きに関わらず物理の左上からの値だからである（向きで layout を反転するのは行 P03b）。常に見える縦の棒の溝（`ScrollbarWidth`）も棒と同じ側に取る（問い 18 で決定。記録は [Issue #1310 のコメント 7673511035](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7673511035)）。右から左では、溝を箱の左に取り、中身は溝の後から始まり、棒は中身を覆わない。`ScrollBars` が書字の向きから内部の印 `LayoutStyle.ScrollbarGutterAtStart` を書き、Core の layout（Flex・Block・Grid）、スクロールの範囲（`MaxScrollOffsetOf`）、フォーカスを見せる位置、仮想化した一覧の重ねる子の置き場所がそれを読む（§3.4.1「スクロールバーの幅」）。見える範囲（`ViewportOf`）は大きさだけを返し、溝の幅は側に関わらず同じなので、変えなくてよい。Taffy 0.15.1 も、右から左の箱では溝を左に取る（`compute/block.rs` 505〜507 行目、`compute/flexbox.rs` 530〜531 行目）。問い 17 と問い 18 の退けた案は `docs/design-decisions.md` に書いた。行 P03b の「スクロールバーの側を向きで反転」のうち、棒の側と溝の側はこの決定で行 B10 に移った。行 P03b に残るのは、溝の側を箱の向き（`LayoutStyle.Direction`）から読むことである
- **OS の設定を読む（12 巡目で決まった部分。実装の 1 つ目）:** Windows の窓の層は、`UISettings` を `RoActivateInstance` で作り、`IUISettings5::get_AutoHideScrollBars` で読む（§13.2「WinRT の呼び方」と同じく、投影を使わず vtable で呼ぶ）。WinUI の `ScrollView` も `IUISettings5` で読み（`controls/dev/ScrollView/ScrollViewLightup.cpp` 29〜40・96〜99 行目）、zed も同じ値を読む（`gpui_windows/src/platform.rs` 1650〜1653 行目）。読めない時は前の値を保ち、最初は Windows の既定と同じ真にする（WinUI の古い `ScrollViewer` は、レジストリの `DynamicScrollbars` が無ければ真とする。`dxaml/xcp/dxaml/lib/DXamlCore.cpp` 4815〜4827 行目）。値は OS の設定のオブジェクト（§6.0「OS の設定」）の `AutoHideScrollBars` に足す（名前は問い 16 で決定）。Windows の「スクロール バーを常に表示する」を切り替えても、トップレベルの窓に `WM_SETTINGCHANGE` は届かない（オーナーが実機で確かめた。[PR #1314 のコメント 7666983171](https://github.com/YUKIKEDA/XylemUI/pull/1314#issuecomment-7666983171)）。そこで、変化は `IUISettings5::add_AutoHideScrollBarsChanged` で知る（オーナーが (a) を選んだ。[PR #1314 のコメント 7667398252](https://github.com/YUKIKEDA/XylemUI/pull/1314#issuecomment-7667398252)）。OS の設定のオブジェクトが、作られた時に handler を足し、捨てる時に `remove_AutoHideScrollBarsChanged` で外す。知らせは UI のスレッドでないスレッドで来るので、handler は UI のスレッドへ送り直すだけにし、UI のスレッドで `ReadAgain` が値を読み直す。値が変わった時だけ 1 回知らせる形は、ほかの値と同じである。WinUI も、UI のスレッドでないスレッドで受けて dispatcher へ送り直す（`controls/dev/ScrollView/ScrollViewLightup.cpp` 50〜64 行目、`dxaml/xcp/dxaml/lib/DXamlCoreLightup.cpp` 47〜78 行目）。`UISettings` か `IUISettings5` が無い OS（Windows 10 の 1903 より前）では handler を足さず、値はほかの設定を読み直す時（`WM_SETTINGCHANGE` など）にだけ変わる。レジストリの `HKCU\Control Panel\Accessibility` を見張る形（WinUI の古い `ScrollViewer`、`DXamlCore.cpp` 4736〜4760 行目）は採らない
- **測ること（閾値は A4 で決定）:** 1. 棒を付けた箱をホイールでスクロールするフレームは、layout の pass が走らず、割り当てが 0 である（§3.4.1 の契約）。2. `frames` の 1,000 個の箱を ScrollView に入れて毎フレーム位置を変える場面（§3.4.1「確かめ方」）に棒を付け、描く段の時間を棒の無い形と比べる。3. 隠れる棒が出る・隠れる・広がるフレームの割り当て。4. 1 万行の `VirtualFor` の一覧で、つまみをドラッグするフレームの段の時間。閾値: 1 と 3 は layout の pass 0 回と割り当て 0 バイト。2 は棒の有無の差を 5 対以上の交互の測定（`.cursor/rules/bench.mdc`）で示し、差が 1,000 個の箱で 5 % を超えたら原因を調べて直す。4 は、行を作るフレームは行を作る分を除いた割り当てが 0 バイト、行を作らないフレームは割り当て 0 バイトで、棒の layout は走らない（行 R14 の前は、つまみの長さが変わるフレームだけ走った。行を作る分の除き方は §3.4 の計測と行 B4 の測ることの 1 と同じ。PR #1374 のレビューの B2 で、オーナーが推奨の (c) を選んで決定、[PR #1374 のコメント 7842897116](https://github.com/YUKIKEDA/XylemUI/pull/1374#issuecomment-7842897116)）。行を作る分そのもの、つまり行ごとの枠組みの割り当てを減らす仕事は行 Q32（Issue #1384）にある
- **Theme.Fluent の見た目（実装の 4 つ目の PR の問い 1〜5 で決定。記録は [Issue #1310 のコメント 7669714737](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7669714737)）:** fluentui `1f59fc2` の Fluent v9 には ScrollBar の部品も棒の token も無いので、見た目は WinUI `3f2cbed9` の `controls/dev/CommonStyles/ScrollBar_themeresources.xaml`（以下、行番号はこのファイル）から写す。
  1. 形（問い 1）: `Fluent.ScrollBarOptions(visibility, style)` が、`Track`・`Thumb`・`Arrow` を埋めた `ScrollBarOptions` を返す。入口は Primitive の `.ScrollBars(...)` と `Primitive.ScrollBar(...)` のままで、Fluent の部品も自分の箱にこれを渡す。`ScrollBarStyle` はつまみ・溝・矢印の色をアプリが決める。使えない時の色の欄（`ThumbDisabled`・`TrackDisabled`・`ArrowDisabled`）も持ち、使えない棒では、設定した使えない時の欄が勝ち、設定していない欄はテーマの使えない時の色になる。普通の状態の欄（`Thumb`・`Track`・`Arrow`）は、使えない棒には効かない（PR #1374 のレビューの B1 の残りで、オーナーが推奨の (a) を選んで決定。[PR #1374 のコメント 7842897116](https://github.com/YUKIKEDA/XylemUI/pull/1374#issuecomment-7842897116)）。WinUI と同じ形である。Disabled の visual state は、つまみの Fill と矢印の Foreground を、使えない時の別のキー（`ScrollBarThumbFillDisabled` と `ScrollBarButtonArrowForegroundDisabled`、29・25 行目）のブラシへアニメーションで替え（402・419 行目と 252 行目ほか）、溝の Fill も Setter で `ScrollBarTrackFillDisabled` に替える（439〜440 行目）。アニメーションと Setter の値は元の値より強い（`dxaml/xcp/components/DependencyObject/ModifiedValue.cpp` 255〜281 行目、`dxaml/xcp/components/vsm/VisualStateSetterHelper.cpp` 73〜80 行目）。WinUI のアプリは、使えない時のキーを上書きして使えない時の色を替える。テーマの使えない時の色は、つまみと矢印が `ControlStrongFillColorDisabled`（ハイコントラストでは GrayText）である。溝も、つまみと矢印と同じ形にそろえ、使えない時はテーマの溝の色（明と暗では普通の時と同じ値）にする（作者の提案（オーナー未確認）。PR #1374 のレビューの B1）
  2. つまみ（問い 2・4）: 色は `ControlStrongFillColorDefault`（Light #72000000、Dark #8BFFFFFF。`Common_themeresources_any.xaml` 232・22 行目）で、使えない時は `ControlStrongFillColorDisabled`（233・23 行目）。見える太さは、幅 8 の箱（182 行目）を外へ 2 ずらし（177 行目）、透明な縁 6（185 行目）の半分を内に引いた形（`dxaml/xcp/core/core/elements/shape.cpp` 121〜122 行目）である。細い時は外の端から 3 画素内側の 2 画素の線、広がった時は箱が 12（180 行目）になり中央の 6 画素になる。端は丸い（角 3、190 行目）。広がりと戻りは 167 ms の曲線 `0,0,0,1`（173・176・587 行目）で動かし、出るのはすぐ、隠れるのは 83 ms（174 行目、455〜480 行目）で薄れる。広がるまでの 0.4 秒と戻るまでの 0.5 秒は Primitives の部品が数えるので、テーマは遅れを持たない。OS が動きを減らすよう求めている時は、どれも切り替えだけにする（A2）
  3. 溝（問い 3）: 広がった時だけ、83 ms で現れる。色は `AcrylicInAppFillColorDefaultBrush`（31 行目）の FallbackColor を不透明で塗る（Light #F9F9F9、Dark #2C2C2C、`controls/dev/Materials/Acrylic/AcrylicBrush_themeresources.xaml` 96・44 行目）。アプリ内の Acrylic（§13.2 で v1.x）が入ったら、そちらに替える。両端の丸み（角 6、702 行目の 2 倍）は矢印の片が描く
  4. 矢印（問い 5）: 同梱の Fluent System Icons の `CaretUp`・`CaretDown`・`CaretLeft`・`CaretRight` の Filled 12 を、8 画素（186 行目）で描く。片は軸の向きに 12 で、外の端から 4（195〜198 行目）を空ける。色は `ControlStrongFillColorDefault`、ポインタの下と押した時は `TextFillColorSecondary`（23・24 行目。Light #9E000000、Dark #C5FFFFFF は `Common_themeresources_any.xaml` 216・6 行目）、使えない時は `ControlStrongFillColorDisabled`。押した時は 0.875 倍（187 行目）で描く。広がった時だけ溝と一緒に現れる
  5. ハイコントラスト（60〜115 行目）: つまみと矢印は ButtonText、ポインタの下と押した時は Highlight、使えない時は GrayText で、溝は Window である（`dxaml/xcp/dxaml/themes/generic.xaml` の HighContrast の辞書）
  6. 確かめ方: WARP の golden（明・暗・ハイコントラストの各 1 枚に、隠れた・細い・広がった棒）と、細い時の 2 画素・広がった時の 6 画素を画素で確かめるテスト、動きを減らす時の切り替え、状態を巡るフレームの割り当て 0 を確かめるテスト（`tests/XylemUI.Theme.Fluent.Tests/FluentScrollBarTests.cs`）
  7. 測ることの 2 の結果（問い 6。2026-12-13 にオーナーが案 (a) に決定、[Issue #1310 のコメント 7671918619](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7671918619)）: 1,000 個の箱のスクロールで、棒の有無による描く段の差は +5.3 µs（6.6 %、6 回の中央値）で、閾値の 5 % を超えた。色の表引きをテーマの変わる時だけにした後の値である。飾りの無い棒の分が約 3.6 % で、残りの大半は矢印の字形を毎フレーム文字の経路で描き、字の atlas を引き直す費用である（`docs/benchmarks/b10-fluent-bars.md`）。矢印は WinUI と同じ字形のまま残し、この超過は原因の分かった値とする。字形の引き直しを省く仕事は行 R12（Issue #1373）に分け、その行が差を 5 % 以下にする
  8. 測ることの 4 の結果（PR #1374 のレビューの B2、[PR #1374 のコメント 7842897116](https://github.com/YUKIKEDA/XylemUI/pull/1374#issuecomment-7842897116)）: 1 万行の `VirtualFor` でつまみをドラッグする 1,000 フレームで、入力とフレームの段の割り当ては 0 バイト、行を作る段と layout の割り当ては、行の分（作った 54,751 行 × 1 行 576 バイト）を引いた残りが 0 バイトだった。棒の layout は走らなかった（つまみの長さは変わらない）。1 行 576 バイトのうち、JIT の内訳ではアプリの行のテンプレートに固有の分が約 3 割で、残りは Core がノードを作る分と `VirtualBlock` が行ごとに持つ分である。行は使い回さず（`docs/design-decisions.md` の P02e の決定）、枠組みの分を減らす仕事を行 Q32（Issue #1384）に分けた（`docs/benchmarks/b10-fluent-bars.md`）
- **確かめ方（§12.1 の層）:** Core（すべての OS）: `.Pinned()` の子が平行移動されず、範囲に数えられず、中身より上でヒットし、その上のホイールが箱を動かす。`Scrolled` が入力の種類ごとに 1 回出る。Primitives: ドラッグ、溝の押下の繰り返しとつまみでの停止、矢印、4 つの見せ方と `MaxOffset` が 0 の軸、隠れる時間（偽の時計）、フォーカスが動かないこと、a11y の節。Windows: `AutoHideScrollBars` を読めること（レジストリの値と比べる）。WARP: Theme.Fluent の棒の 3 つの状態の golden
- **実装の PR の分け方（A5 で決定）:** 4 つに分ける。1. OS の設定を読む（Platform と Core の内部。PR #1314）。2. Core の `.Pinned()` と `Scrolled`（PR #1317）。3. Primitives の ScrollBar と a11y と文言（PR #1329）。4. 目盛り付きの ScrollBar、仮想化した一覧の棒、既にある部品に棒を付けること。A5 の 4 つの中の割り振り（作者の判断）: Theme.Fluent の見た目と golden と、上の「測ること」の測定は 4 つ目に入れる。4 つ目は Theme.Fluent の棒（PR #1374）と、既にある部品に棒を付けること（5 つ目、PR #1377）に分けた。目盛り付きの ScrollBar は、Grill の 2 巡目の問い 15（作者の判断。前例は行 B2a の分け方と PR #1329・#1374）で、さらに 3 つに分ける。6. Primitives の目盛り付きの ScrollBar。7. その Theme.Fluent の見た目と golden。8. 列の表示（PR #1341）の横の軸の箱に棒を付けること（PR #1377 の「棒を付ける部品」が列の表示に残した仕事。PR #1407）

**公開する形（A6 と D で決定）:** PR #1317・#1329 が実装する形と、目盛り付きの ScrollBar の形である。作業用のプロジェクトで、Core の参照に対してコンパイルした。目盛り付きの ScrollBar の形は、Grill の 1〜3 巡目（上の「目盛り付きの ScrollBar の形」）で A6 の形から改めた。`Mark` は印ごとの要素から種類ごとの見た目に（1 巡目の問い 5）、`Detail` は位置ごとに作る要素から位置の Signal を受けて 1 度だけ作る要素に（1 巡目の問い 6）変え、`SmallChange`・`Scrolling`・`Ghost` と仮想化した一覧の多重定義を足した。改めた形も、作業用のプロジェクトで Primitives の参照に対してコンパイルした（`ScrollBarStyle` は PR #1374 の型で、まだ `main` に無いので仮の型を置いた）。

```csharp
// Core
public enum ScrollSource : byte { Wheel, Pan, Key, ScrollBar, BringIntoView, App }   // 問い 2

public interface IScrollable   // 問い 3。ScrollState が実装し、描く関数で中身を描く部品は自分で実装する
{
    IReadOnlySignal<Vector2> Offset { get; }
    IReadOnlySignal<Vector2> MaxOffset { get; }
    IReadOnlySignal<Size> Viewport { get; }
    event Action<ScrollSource>? Scrolled;   // 位置が変わった時だけ。配る時に割り当てない
    void ScrollTo(Vector2 offset, ScrollSource source);
}

// 重ねる場所の印（問い 1。公開は D で決定）。辺は Absolute（行 B11）と同じく物理の辺の論理画素で、null は auto。
// 置く元は枠線の内側の箱（padding の箱に溝を足した箱）。NaN と無限大は ArgumentOutOfRangeException
public static Element Pinned(this Element element, float? left = null, float? top = null, float? right = null, float? bottom = null);

// Primitives
public enum ScrollBarVisibility : byte { System, AutoHide, Always, Never }   // 問い 4
public enum ScrollBarState : byte { Hidden, Thin, Expanded }                  // 問い 9
public enum ScrollBarArrow : byte { Start, End }

public readonly record struct ScrollBarLook(SemanticsOrientation Orientation, IReadOnlySignal<ScrollBarState> State);

public sealed record ScrollBarOptions
{
    public ScrollBarVisibility Visibility { get; init; }                       // 既定 System
    public float Thickness { get; init; } = 12;
    public float MinThumbLength { get; init; } = 30;                           // 問い 7
    public Func<ScrollBarLook, Element>? Track { get; init; }                  // 溝
    public Func<ScrollBarLook, Element>? Thumb { get; init; }                  // つまみ
    public Func<ScrollBarArrow, ScrollBarLook, Element>? Arrow { get; init; }  // 矢印の片。null は矢印なし
}

public static Element ScrollBar(IScrollable scrollable, SemanticsOrientation orientation, ScrollBarOptions? options = null);
public static Element ScrollBars(this Element container, ScrollBarOptions? options = null);

// 目盛り付きの ScrollBar（問い 13。形は Grill の 1〜3 巡目。実装の 6 つ目）
public readonly record struct ScrollMark(double Start, double End, int Kind);   // 位置は中身の座標（仮想化した一覧の多重定義では行の番号）
public readonly record struct ScrollLabel(double Position, string Text);

// 印の種類ごとの見た目（1 巡目の問い 5、2 巡目の問い 7）。形は PR #1378 の問い 1。Cross* は溝の辺から軸に交わる向きの論理画素、
// MinLength・MaxLength は軸の向きの長さの範囲。MaxLength とその既定値は作者の提案（オーナー未確認）
public readonly record struct ScrollMarkLook(Color Color, float CrossStart, float CrossLength, float MinLength, float MaxLength = float.PositiveInfinity);

public enum AnnotatedScrollBarScrollKind : byte { Press, Drag, ArrowStart, ArrowEnd }   // 2 巡目の問い 10

public sealed record AnnotatedScrollBarOptions
{
    public ScrollBarOptions Bar { get; init; } = new() { Visibility = ScrollBarVisibility.Always };   // 1 巡目の問い 1
    public IReadOnlySignal<IReadOnlyList<ScrollMark>>? Marks { get; init; }
    public IReadOnlySignal<IReadOnlyList<ScrollLabel>>? Labels { get; init; }
    public Func<int, ScrollMarkLook>? Mark { get; init; }                     // 種類ごとの見た目。null は印なし（1 巡目の問い 5）
    public Func<ScrollLabel, Element>? Label { get; init; }                   // ラベル
    public Func<IReadOnlySignal<double>, Element>? Detail { get; init; }      // 詳しいラベル。1 度だけ作り、ポインタの下の位置を Signal で渡す（1 巡目の問い 6）
    public Func<ScrollBarLook, Element>? Ghost { get; init; }                 // ホバーの影。null は影なし（PR #1378 の問い 2。型は作者の細部）
    public double? SmallChange { get; init; }                                 // 矢印の量。null は見える大きさの 1/8（1 巡目の問い 8）
    public Func<double, AnnotatedScrollBarScrollKind, bool>? Scrolling { get; init; }   // 位置を書く前に尋ね、false で取り消す（2 巡目の問い 10）
}

public static Element AnnotatedScrollBar(IScrollable scrollable, SemanticsOrientation orientation, AnnotatedScrollBarOptions? options = null);
public static Element AnnotatedScrollBar(VirtualListState list, SemanticsOrientation orientation, AnnotatedScrollBarOptions? options = null);   // 3 巡目の問い 10

// XylemUI.Theme.Fluent（引数は 3 巡目の問い 9。型は PR #1378 の問い 5）
public enum ScrollMarkColor : byte { Brand, Danger, Warning, Success, Informative, Neutral }
public readonly record struct FluentScrollMark(ScrollMarkColor Color, int? Column = null, Color? Custom = null);   // Custom があれば生の色。Column が null なら全幅（欄は作者の細部）

public static partial class Fluent
{
    // marks[Kind] がその種類の見た目で、列の数は Column の最大 + 1
    public static AnnotatedScrollBarOptions AnnotatedScrollBarOptions(
        ScrollBarVisibility visibility = ScrollBarVisibility.Always, ScrollBarStyle? style = null,
        IReadOnlyList<FluentScrollMark>? marks = null, Func<IReadOnlySignal<double>, Element>? detail = null);
}
```

見た目を渡す場所は、溝・つまみ・矢印の片が `ScrollBarOptions` の 3 つの関数、印・ラベル・詳しいラベル・影が `AnnotatedScrollBarOptions` の 4 つの関数である。3 つの状態は、溝・つまみ・矢印の片・影の関数が `ScrollBarLook.State` で受ける。

**そのほかの組（行 B11。Grill は 6・12・13 巡目（Issue #910・#927・#931）と Issue #1309）:** §13.1「出す部品の範囲」の組 B11 の部品である。人のアイコン（Avatar）、重ねたアバター、人の表示（Persona と在席の印）、区切り線、Card、Chip、キーの表記で、どれもテーマだけに置く見た目の部品である。振る舞いを持つのは、重ねたアバターの「+N」で一覧を開く形だけで、それは Primitives に置く（13 巡目）。比べた版は Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3 で、Fluent v9 は microsoft/fluentui のコミット `1f59fc2`（§13.2「トークンの元」と同じ）、WinUI は microsoft-ui-xaml のコミット `3f2cbed9` である。どれも手元の `.repos/` で読んだ。

オーナーが決めたことは、決めた巡か問いを書く。設計の PR #1316 の問い 1〜19 は、2026-12-13 にオーナーがすべて推奨のとおりに決めた（[Issue #1309 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7656817005)）。その項に「問い N で決定」と書く。どの問いにも無かった細部は、この節を書いた設計の PR #1316 の提案で、項の頭に「提案」と書く。

**決まったこと**

- **見た目の API（12 巡目、Issue #927）:** 余白（margin）、絶対の位置と inset、並びの逆順、揃え、最小と最大の大きさを、公開の要素のメソッドにする（案 a）。重ねたアバターと在席の印に要る。zed v1.25.3 は、重ねたアバターを並びの逆順と負の余白で重ね（`crates/ui/src/components/facepile.rs` 70・78 行目）、在席の印を角に絶対の位置で置く（`crates/ui/src/components/avatar.rs` 232〜234 行目）。Theme.Fluent にだけ Core の内部を見せる形（案 b）は、ほかのテーマが同じ部品を作れないので採らない（`docs/design-decisions.md`「テーマが使える見た目の API、行 B11」）
- **チップの持ち主（13 巡目、Issue #931）:** この行のチップは見た目だけで、押す口を持たない（zed v1.25.3 の `Chip` も、ラベル・アイコン・色・ツールチップだけを持つ。`crates/ui/src/components/chip.rs` 14〜25 行目）。振る舞いを持つチップは、その振る舞いを持つ行に置く。

  | チップの形 | 持ち主の行 | 形 |
  | --- | --- | --- |
  | 見た目だけのチップ（ラベル、アイコン、色） | B11 | テーマの `Fluent.Chip` |
  | 絞り込みのチップ（押して選ぶ） | B1 | ToggleButton と SegmentedButton にテーマが被せる見た目（上の「ボタンの組」の「ほかの行で作るもの」） |
  | 消せるチップ | B9 | トークンの欄のチップ（上の「文字の入力の組」） |
  | 押せるカード | B1 | Button にテーマが被せる見た目 |
  | 重ねたアバターの「+N」で一覧を開く形 | B11 | 行 B7 の Flyout を使う Primitive（下の「「+N」の一覧」） |

- **人の色の組（PR #929）:** Avatar が名前から選ぶ色の組（Fluent の `personaSharedColors` の 28 色）は、この行が `tools/FluentTokensTool` に足す（§13.2「色の組」）。実装の 1 つ目（PR #1315）が、明・暗・ハイコントラストのそれぞれに 84 個（28 色 × `Background2`・`Foreground2`・`BorderActive`）を `FluentColors` に足した
- **文言（6 巡目、Issue #910）:** この行の部品の文言とその訳を、行 LC4 の辞書（`PrimitiveStrings`）に足す。テーマだけの部品の文言も、この辞書から読む。足す文言は下の「文言」

**Core に足す公開の要素のメソッド（問い 1〜5 で決定）**

§2.13 の `ElementExtensions` に足す。どれも layout の書き換え（`ChangeKind.Size`）で、UI スレッドから呼ぶ（`UiThreadOnly`）。長さは論理画素で、NaN と無限大は `ArgumentOutOfRangeException` を投げる。今の内部の欄（§3.2 の `LayoutStyle` の `Margin`・`Position`・`Inset`・`MaxWidth`・`MaxHeight` と、`FlexDirection` の `RowReverse`・`ColumnReverse`）に書くだけで、layout の算法は変えない。

```csharp
// Margin・Absolute・Reverse は問い 2〜4、MaxWidth・MaxHeight は 12 巡目（Issue #927）で決定
public static Element Margin(this Element e, float all);                                       // 負の値を許す（重ねたアバター）
public static Element Margin(this Element e, float horizontal, float vertical);
public static Element Margin(this Element e, float left, float top, float right, float bottom);
public static Element Absolute(this Element e, float? left = null, float? top = null, float? right = null, float? bottom = null);
public static Element Reverse(this Element e);            // Row と Column の並びを逆にする（row-reverse・column-reverse）
public static Element MaxWidth(this Element e, float width);
public static Element MaxHeight(this Element e, float height);
```

- **余白（問い 2 で決定）:** 4 辺の値を `LayoutStyle.Margin` に書く。`Padding` と同じ 3 つの多重定義にし、負の値を許す。Fluent v9 の重ねたアバター（stack）は、2 つ目からの項目に負の左の余白を付けて重ねる（`packages/react-components/react-avatar/library/src/components/AvatarGroupItem/useAvatarGroupItemStyles.styles.ts` 68〜71 行目、`calc(-1 * spacingHorizontalXS)` など）。zed v1.25.3 も `ml_neg_1` で重ねる（`facepile.rs` 78 行目）。Avalonia 12.1.4 の `Layoutable.Margin` も負の値を許す（`src/Avalonia.Base/Layout/Layoutable.cs` 115 行目）。Flutter 3.47.8 には余白の性質が無く、`Padding` と `Stack` で書く。`auto` の余白は持たない。中央や端への寄せは、公開済みの `JustifyContent`・`AlignItems` で書き、同じ置き方に 2 つの書き方を作らない
- **絶対の位置（問い 3 で決定）:** ノードを親の並びから外し（`Position.Absolute`）、与えた辺を `Inset` に書く。null の辺は auto である。基準は、いつも親の padding box である（問い 3 の外。§3.2「絶対配置の基準は親」の今の規則のまま）。Flutter 3.47.8 の `Positioned`（`packages/flutter/lib/src/widgets/basic.dart` 4894 行目）と同じく、1 つの呼び出しで位置と辺を受ける。在席の印は `Absolute(right: 0, bottom: 0)` で角に置く（Fluent v9 の `useAvatarStyles.styles.ts` 182〜185 行目。zed は `bottom(-border_width)`・`right(-border_width)` で、`avatar.rs` 232〜234 行目）。負の辺も許す（提案。問い 3 は呼び出しの形だけを問うた）。`.Absolute()` と `.Inset()` を分ける形（GPUI）は採らない。`Inset` だけを呼ぶと relative のずらしになり、意図と違う置き方を黙って許すからである
- **並びの逆順（問い 4 で決定）:** `Row` と `Column` の `FlexDirection` を `RowReverse`・`ColumnReverse` にする。Flex でない要素に呼ぶと、`JustifyContent` と同じく `InvalidOperationException` を投げる。GPUI は `flex_row_reverse`・`flex_col_reverse`（zed v1.25.3 の `crates/gpui/src/styled.rs` 160・174 行目）。`RowReverse(...)`・`ColumnReverse(...)` を `Elements` に足す形は採らない
- **最大の大きさ（12 巡目、Issue #927）:** `MaxWidth`・`MaxHeight` は、今の `MinWidth`・`MinHeight` と対で、枠の箱の最大を書く。CSS の `max-width`・`max-height`、Avalonia 12.1.4 の `MaxWidthProperty`・`MaxHeightProperty`（`Layoutable.cs` 97・109 行目）、GPUI の `max_w` と同じである。Persona の文字の列と Card の幅に使う
- **揃え（問い 1 で決定）:** この行の部品が要るのは、容器の揃え（`AlignItems`・`JustifyContent`、行 P02h1 で公開済み）だけである。zed の重ねたアバターも `items_center` だけを使う（`facepile.rs` 71 行目）。子の側の `AlignSelf` などは、行 P02h が持つと書かれている（§2.13「容器の揃え」）。B11 は揃えの口を足さず、`AlignSelf` などは行 P02h のままにする。12 巡目の決定の「揃え」は、公開済みの容器の揃えで満たす
- **辺の名前（問い 5 で決定）:** `Margin` と `Absolute` は、今の `Padding(left, top, right, bottom)` と同じく物理の辺で受ける。右から左の向きで反転させるかは、行 P03b が `Padding` と一緒に決める。Fluent v9 は CSS の `right` を右から左の向きで `left` に替えて使う（Griffel の自動の反転。`useAvatarStyles.styles.ts` 194〜198 行目のコメント）。Flutter 3.47.8 は、物理の辺の `Positioned` と、向きで読む `PositionedDirectional`（`basic.dart` 5142 行目）の両方を持つ。論理の辺（start・end）で受ける形は、`Padding` と辺の名前が食い違うので採らない

**Avatar（問い 6〜8 で決定。API の形は提案）**

```csharp
// XylemUI.Theme.Fluent。提案
public static partial class Fluent
{
    public static Element Avatar(AvatarOptions options);
    public static Element PresenceBadge(IReadOnlySignal<PresenceStatus> status, PresenceBadgeOptions? options = null);
    public static Element Persona(PersonaOptions options);
    public static Element AvatarGroup(IReadOnlyList<AvatarOptions> people, AvatarGroupOptions? options = null);
}

public sealed record AvatarOptions
{
    public string? Name { get; init; }                  // 頭文字、色、a11y の名前の元
    public string? Initials { get; init; }              // null は Name から作る（問い 7）
    public ImageSource? Image { get; init; }            // 読む間と読めない時は、頭文字かアイコンを見せる
    public int? Size { get; init; }                     // Fluent の 14 段（16〜128）のどれか。ほかは ArgumentOutOfRangeException。null は 32（Persona の中では Persona の大きさ）
    public AvatarShape Shape { get; init; }             // Circular（既定）・Square
    public AvatarColor? Color { get; init; }            // Neutral・Brand・Colorful・30 の名前の色。null は単独で Neutral、重ねたアバターの中で Colorful（PR 4 の問い 3）
    public string? IdForColor { get; init; }            // Colorful の色を Name でなくこの文字から選ぶ
    public IReadOnlySignal<AvatarActivity>? Activity { get; init; }   // null は Unset。Unset（既定）・Active・Inactive
    public AvatarActiveAppearance ActiveAppearance { get; init; }   // Ring（既定）・Shadow・RingShadow
    public IReadOnlySignal<PresenceStatus>? Presence { get; init; }   // null は在席の印を出さない
    public IReadOnlySignal<bool>? OutOfOffice { get; init; }           // null は false
}

public sealed record PresenceBadgeOptions
{
    public PresenceBadgeSize Size { get; init; } = PresenceBadgeSize.Medium;   // Tiny・ExtraSmall・Small・Medium・Large・ExtraLarge
    public IReadOnlySignal<bool>? OutOfOffice { get; init; }
}

public sealed record AvatarGroupOptions
{
    public AvatarGroupLayout Layout { get; init; }      // Spread（既定）・Stack・Pie
    public int Size { get; init; } = 32;                // Fluent の 14 段のどれか。全員と「+N」のボタンの大きさ
    public int MaxInline { get; init; } = 5;            // 1 以上。spread と stack で並べる数の上限（ボタンを 1 つに数える）
}

public sealed record PersonaOptions
{
    public string? Name { get; init; }                  // 1 行目の既定と Avatar の名前の既定
    public string? PrimaryText { get; init; }           // 1〜4 行目。null の行は置かない
    public string? SecondaryText { get; init; }
    public string? TertiaryText { get; init; }
    public string? QuaternaryText { get; init; }
    public AvatarOptions? Avatar { get; init; }         // 大きさ・名前・在席は Avatar の設定が先。無ければ Persona のもの
    public IReadOnlySignal<PresenceStatus>? Presence { get; init; }
    public IReadOnlySignal<bool>? OutOfOffice { get; init; }
    public bool PresenceOnly { get; init; }             // Presence が無いと ArgumentException
    public PersonaSize Size { get; init; } = PersonaSize.Medium;      // ExtraSmall・Small・Medium・Large・ExtraLarge・Huge
    public PersonaTextPosition TextPosition { get; init; }            // After（既定）・Before・Below
    public PersonaTextAlignment TextAlignment { get; init; }          // Start（既定）・Center
}
```

- **変わる状態はシグナルで受ける（PR #1392 の問い 1 で決定）:** `Activity`・`Presence`・`OutOfOffice` は、値でなくシグナルで受ける。値で受けると、状態が変わるたびに Avatar を作り直すことになり、下の「動き」の `Transition` が働かない。§13.1 の `ProgressOptions.State` と同じ形である。名前、頭文字、画像、大きさ、形、色は作る時の値で、変えるときは作り直す

- **写す元:** 値と形は Fluent v9 の `react-avatar`（`Avatar.types.ts`・`useAvatar.tsx`・`useAvatarStyles.styles.ts`）と `react-badge` の `PresenceBadge` である。大きさは 14 段（`Avatar.types.ts` 12 行目）、既定は 32（`useAvatar.tsx` 21 行目）
- **見せる順:** 画像があれば画像、読む間と読めない時は頭文字、頭文字も無ければ人のアイコン（Fluent の `useAvatar.tsx` 97〜133 行目）。画像は Core の `Image` の `ImageOptions.Loading`・`Error`（§5.0.4）で頭文字に替える。アイコンは同梱の `FluentIcons` の Person の字形。画像は Avatar の端まで覆い、頭文字とアイコンだけが `colorTransparentStroke` の細い枠を持つ（`useAvatarStyles.styles.ts` 60〜89 行目。ハイコントラストでだけ見える枠）。頭文字の大文字は `ToUpperInvariant` で作り、JavaScript の `toUpperCase` と違って 1 字が 2 字になる対応（ß を SS にするなど）は持たない（PR #1392 の問い 4 で決定）
- **色（提案）:** `Colorful` は、名前（`IdForColor` があればそれ）の UTF-16 の符号単位から Fluent と同じ値を計算し（`useAvatar.tsx` 233〜242 行目の `getHashCode`）、30 色（同じファイルの 200〜231 行目。人の 28 色と、状態の色の組の red と marigold）から選ぶ。同じ名前が Fluent の Web のアプリと同じ色になる。.NET の `string.GetHashCode` はプロセスごとに値が変わるので使わない。色の値は `ColorPalette{Color}Background2`・`Foreground2`・`BorderActive`（上の「人の色の組」）
- **在席の印の大きさ:** Avatar の大きさから Fluent と同じ段で選ぶ（`useAvatar.tsx` 184〜198 行目）。状態ごとの字形は Fluent と同じ表で選び（`usePresenceBadge.tsx` 25〜44 行目）、字形は同梱の `FluentIcons` にある（`Presence*` の 60 個）
- **在席の印と Avatar の隙間（問い 6 で決定）:** Fluent v9 は、印の周りの Avatar を丸く抜いて透明の隙間にする（`useAvatarStyles.styles.ts` 91〜110 行目の `badgeMask`、radial-gradient のマスク）。Core の描画には、形を抜く切り抜きもマスクも無い（`DrawingContext` は矩形と角丸の切り抜きだけ、`src/XylemUI.Core/Rendering/DrawingContext.cs` 123 行目）。zed v1.25.3 は、印に背景の色の枠を付けて隙間に見せる（`avatar.rs` 224〜238 行目）。決定は、Core に円を抜く切り抜きを足し、Fluent と同じ透明の隙間にすることである。抜く切り抜きは Core の新しい行 R11（Issue #1319）で入れ、Avatar の実装の前に置く。行を立てる前に測った費用は `docs/benchmarks/b11-badge-cutout.md` にある。200 個の Avatar では CPU のフレームの p95 が 1.105〜1.208 ms で、§11.3 の予算に収まった。1,000 個では Draw の段の中央値が 1.45〜1.50 ms になり、GPU への提出の内訳 1.0 ms を超えたので、その分け方と減らし方は行 R11 で測る。印に後ろの面の色の輪を描いて隙間に見せる形（zed）は、Mica の窓（§13.2「Mica と Acrylic」）や画像の上で輪の色が後ろと合わないので採らない
- **頭文字（問い 7 で決定）:** Fluent v9 の `getInitials`（`packages/react-components/react-avatar/library/src/utils/getInitials.ts` 44〜68・91〜120 行目）を写す。括弧の中と記号を除き、語が 2 つなら 1 つ目と 2 つ目、3 つなら 1 つ目と 3 つ目、4 つ以上なら 1 つ目の頭の字を大文字にする。大きさ 16 では 1 字だけにする（`useAvatar.tsx` 42 行目）。アラビア文字、ハングル、ひらがな、カタカナ、漢字で始まる名前と電話番号には頭文字を作らず、アイコンを見せる（`getInitials.ts` 32〜33・112〜117 行目）。右から左の向きでは 2 字を入れ替える（同 62〜65 行目）。向きは、窓が与える `Localization.Locale` から `Localization.DirectionOf` で読む（§4.11。実装の PR 3）。アプリは `Initials` で上書きできる。WinUI の規則（2 語以上なら最初と最後の語、`controls/dev/PersonPicture/InitialsGenerator.cpp` 84〜111 行目）は採らない
- **a11y（問い 8 で決定）:** Fluent v9 と同じく、Avatar を役 Image の 1 つの節にし、名前を `Name` にする（`useAvatar.tsx` 80〜88・145〜154 行目）。名前が無ければ頭文字を名前にし、頭文字も無ければ在席と活動の文だけを名前にする（PR #1392 の問い 3 で決定）。在席の印があれば、その状態の文（「available」など。`usePresenceBadge.tsx` 46〜55・99〜100 行目）を名前に入れる。`Activity` が `Active`・`Inactive` なら、その文も入れる（`useAvatar.tsx` 12〜15・156〜169 行目）。文を名前の後ろに足す順は提案である。画像、頭文字、アイコンの葉を a11y の木から外すことも提案である。役 Text（WinUI、`controls/dev/PersonPicture/PersonPictureAutomationPeer.cpp` 18〜20 行目）と、節を作らない形（Flutter の `CircleAvatar`）は採らない。在席の状態は絵からしか読めないからである
- **動き:** `Active` の輪と影、`Inactive` の縮みと薄さの切り替えは、Fluent の長さとカーブ（`useAvatarStyles.styles.ts` 47〜52・124〜128 行目。`durationUltraSlow`・`curveEasyEaseMax`）で `Transition`（§2.14）にする。動きを減らす OS の設定では動かさない。Fluent は、太さ ringWidth の枠の円の輪（`useAvatarStyles.styles.ts` 54〜57 行目）と影を、`margin` で外へ広げて動かす（同 45〜49 行目）。輪と影は、`Animation` の値を読む描画の関数で、顔の箱から外へ、今の余白の所に描き（影と同じく箱の外へ描く。余白の幅は描く輪と同じテーマの ringWidth から出す）、線の太さは動きの間も ringWidth のまま保つ。layout は走らない（PR #1392 の問い 2 の決め直しで決定）。輪が動く 200 個の Avatar で、描く段は輪の無い形より 116.8 µs（1 個あたり約 0.58 µs）、CPU のフレームは 196.8 µs 長く（6 回の中央値、NativeAOT）、動く間の割り当ては 0 バイトである（`docs/benchmarks/b11-avatar-halo.md`、PR #1392 のレビューの B1）

**Persona と在席の印（提案）**

- **Persona:** Avatar（または在席の印だけ）と 4 行までの文字を並べる。文字は `Name`（1 行目の既定）、2〜4 行目の任意の文字で、置き場所は後ろ（既定）・前・下、揃えは頭（既定）・中央、大きさは 6 段（Fluent v9 の `react-persona` の `Persona.types.ts` 49〜84 行目、`usePersona.ts` 18〜63 行目）。`PresenceOnly` では Avatar の代わりに在席の印だけを置く。Avatar の大きさ・名前・在席は、`PersonaOptions.Avatar` に渡した値が Persona の値に勝つ（Fluent の `usePersona.ts` 43〜52 行目で、Persona の値は Avatar の `defaultProps`。PR #1392 の問い 5 で決定）。Persona の根は役を持たない入れ物で、Avatar の節と文字の葉が並ぶ（Fluent の根も役の無い `div`）
- **PresenceBadge:** 単独でも置ける。状態は Fluent と同じ 8 つ（`PresenceBadge.types.ts` 4〜12 行目）と、`OutOfOffice` の組み合わせである。単独の印は役 Image の節で、名前は状態の文（`usePresenceBadge.tsx` 102〜107 行目）

**重ねたアバター（問い 9〜11・19 で決定）**

- **並べ方（問い 11 で決定）:** Fluent v9 の 3 つの形、spread（間を空ける）・stack（負の余白で重ねる）・pie（円の中に 3 人まで切り分ける）を持つ（`AvatarGroup.types.ts` 16 行目、既定は spread で `useAvatarGroup.tsx` 41 行目）。stack は各項目の周りに `colorNeutralBackground2` の輪を描く（`useAvatarGroupItemStyles.styles.ts` 58〜67 行目、`box-shadow` の広げ）。pie は項目を絶対の位置に重ね、矩形の切り抜きで切り分ける（同 88〜151 行目）。pie を除く形は採らない
- **溢れる人の数え方（問い 9 で決定）:** Fluent v9 は、数で分ける。`MaxInline`（既定 5）を超えたら、最後の `MaxInline - 1` 人を並べ、前の人たちを「+N」の一覧に入れる（`utils/partitionAvatarGroupItems.ts` 32〜38 行目）。pie は前の 3 人を描き、全員を一覧に入れる（同 25〜30 行目）。Core の `OverflowItems`（§13.1「収まらない項目」、`src/XylemUI.Core/Elements/ElementExtensions.Overflow.cs` 34 行目）は、幅で分ける。決定は Fluent の数で分ける形である。幅で分ける形と両方を持つ形は、窓の幅を変えるたびに「+N」の数が変わるので採らない
- **a11y:** 並びの根は役 Group（Fluent の `useAvatarGroup.tsx` 45 行目の `role: 'group'`）。各 Avatar は上の Avatar の節である
- **各人の設定（実装の PR 4 の問い 3 で決定、[Issue #1309 のコメント 7857631308](https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7857631308)）:** Fluent v9 の群れの項目は、大きさと形を受けず（`AvatarGroupItem/AvatarGroupItem.types.ts` 23 行目の `Omit<…, 'size' | 'shape'>`）、大きさは群れのもの、色の既定は colorful である（`useAvatarGroupItem.ts` 30〜31・42 行目）。`AvatarOptions.Color` を `AvatarColor?` にし、null は単独で Neutral、群れの中で Colorful にする。群れに渡した人の設定が `Size` を持つか `Shape = Square` なら、`ArgumentException` を投げる。渡されたまま使う形（群れの既定が灰色になる）と、群れでは Neutral を Colorful に読み替える形（群れの中で Neutral を書けない）は採らない
- **見た目（Fluent v9 の値のまま。実装の PR 4）:** spread の間と stack の重なりは大きさの段で選ぶ（`useAvatarGroupItemStyles.styles.ts` 58〜83・245〜263 行目。spread は 20 未満で `spacingHorizontalS`、32 未満で `MNudge`、64 未満で `L`、ほかは `XL`。stack は 24 未満で `XXS`、48 未満で `XS`、96 未満で `S`、ほかは `L` だけ重ねる）。stack の輪と pie の切れ目の幅は、56 未満で `strokeWidthThick`、72 未満で `Thicker`、ほかは `Thickest`（同 155〜157・236〜243 行目）。stack の輪は、外側の影（§5.0「影」。形の内側には描かない）の広げで描く。後ろの人ほど前の人の上に重なる（CSS の後の兄弟が上に描かれるのと同じ）。pie は大きさの円（`colorTransparentStroke` の上で、切れ目にこの色が見える）を角丸の切り抜きで切り、1 人なら全体、2 人なら左右の半分、3 人なら左の半分と、右の上下の 4 分の 1 に半分の大きさ（中心まわりの `Transform` の 0.5 倍）で置く。各切れは矩形の切り抜きで、切れ目の幅だけ離す（同 88〜127 行目）。pie の顔は角の無い四角である（同 41 行目）。右から左の向きの pie の切れ（同 128〜154 行目の `rtlSlices`）と、spread・stack の並びの反転は、余白と inset の反転と一緒に行 P03b が持つ（Issue #1309 の Out of scope）
- **「+N」のボタンの見た目（Fluent v9 の値のまま。実装の PR 4）:** 大きさの円で、`colorNeutralBackground1` の上に `colorNeutralForeground1`、枠は `colorNeutralStroke1` で、太さは 36 未満で `strokeWidthThin`、ほかは上の輪と同じ段である。文字の型は 24 以下で caption2Strong、28 以下で caption1Strong、40 以下で body1Strong、56 以下で subtitle2、96 以下で subtitle1、ほかは title3。ホバー・押下・開いている間は `…Hover`・`…Pressed`・`…Selected` の色で、フォーカスは `colorStrokeFocus2` の太さ `strokeWidthThick` の輪である（`useAvatarGroupPopoverStyles.styles.ts` 48〜184 行目）。pie のボタンは透明で中身を持たず、円の全体を覆う（`useAvatarGroupPopover.tsx` 36〜42 行目）。ボタンには名前と同じ文のツールチップを付ける（実装の PR 4 の問い 4 で決定、[Issue #1309 のコメント 7857631308](https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7857631308)。`useAvatarGroupPopover.tsx` 142〜147 行目、`renderAvatarGroupPopover.tsx` 23〜25 行目）。ツールチップを出さない形は採らない
- **一覧の見た目（Fluent v9 の値のまま。実装の PR 4）:** 各人は大きさ 24 の Avatar（`useAvatarGroupPopoverContextValues.ts` 13 行目）と、その 8（`spacingHorizontalS`）後ろの body1 の名前で、周りに 4（`spacingHorizontalXS`・`spacingVerticalXS`）を置く。名前は a11y の木から外す（Avatar の名前で読むので。`useAvatarGroupItem.ts` 95〜102 行目）。一覧は Popover の面で、幅 220、高さ 80〜220 の内容の箱（CSS の既定の content-box）に 8 の余白と 1 の `colorTransparentStroke` の枠、`borderRadiusMedium`、`colorNeutralBackground1`、shadow16 の 2 つの影で、高さを超えると縦に送る（`useAvatarGroupPopoverStyles.styles.ts` 22〜43 行目、`react-popover` の `usePopoverSurfaceStyles.styles.ts` 25〜34 行目）。一覧はボタンの上に、ボタンの中央に揃えて開く（`OverflowListOptions.Placement` に `new PopupPlacement(PopupAnchor.Top, PopupAnchor.Top)` を渡す）。Fluent v9 の Popover の既定が上・中央で（`react-popover/library/src/components/Popover/usePopover.ts` 267・268 行目）、`AvatarGroupPopover` は自分の置き場所を渡さない（`useAvatarGroupPopover.tsx` 109〜120 行目）。入らない時は `PopupAdjustment.All` で下へ反転する。面の入りの動き（下の「Flyout とホバーカードの面の動き」）は、行 B7 の Fluent の Flyout の実装が入れ、そのとき一覧もそれを使う

**「+N」の一覧（Primitives。13 巡目。形は問い 10・19 で決定）**

```csharp
// XylemUI.Primitives の Primitive。問い 19 で決定（重ねたアバター専用の AvatarGroupOverflow にはしない）。欄は実装の PR 4 の問い 2 で決定
public static Element OverflowList(this Element button, Signal<bool> isOpen, Func<Element> items, OverflowListOptions? options = null);

public sealed record OverflowListOptions
{
    public string? Name { get; init; }                  // ボタンの名前。null はボタンの中身で名付ける
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;
    public ShowMotion? Motion { get; init; }
}
```

- **ボタンにすること（実装の PR 4 の問い 1 で決定、[Issue #1309 のコメント 7857631308](https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7857631308)）:** `OverflowList` は渡された要素をボタンにする。フォーカスを取り、押下・Enter・Space・アクセスキーで一覧を開き、開いている時は閉じる。役 Button で、開閉の状態を持つ（`DropDownButton` が中身からボタンを作るのと同じ。Fluent v9 の引き金も素の `<button>` で、`PopoverTrigger` が押下で開閉を切り替え `aria-expanded` を付ける。`react-popover/library/src/components/PopoverTrigger/usePopoverTrigger.ts` 45〜49・74 行目）。アプリが `Primitive.Button` を作って渡し、Primitive は Flyout と a11y だけを付ける形は、押す口と役が分かれ、開閉の状態も読ませられないので採らない
- **欄と人の文（実装の PR 4 の問い 2 で決定、同じコメント）:** 欄は `Name`・`Placement`・`Motion` で、数を持たない。「さらに N 人を表示」と「+N」の文字は、テーマの `Fluent.AvatarGroup` が `PrimitiveStrings` から作る（Fluent でも、この文は人専用の `AvatarGroupPopover` が持つ。`useAvatarGroupPopover.tsx` 135〜147 行目）。`Fluent.AvatarGroup` は、窓のロケールに付いていくように、名前を `Name` でなく自分の a11y の情報（`Accessible` の `Computed`）で付ける。Primitive が付けるのは、面の名前「Overflow」と、役 List・ListItem である。`items` が作る節が役 List で、作った時のその子のうち、自分の役を持たないもの（テーマが一覧に置いたスクロールバーは除く）が役 ListItem になる。`Count` の欄を持ち Primitive が人の文を作る形は、汎用の Primitive が「人」を知ることになるので採らない

- **振る舞い:** `button` は押すと、行 B7 の `Flyout` で一覧を開く。開いている間はフォーカスを一覧の中に閉じ込め（提案。問い 10 と Issue #1462 は一覧の中で止まる所を問うた。Fluent v9 の `useAvatarGroupPopover.tsx` 114 行目の `trapFocus`）、Esc と外の押下で閉じてフォーカスをボタンに戻す（行 B7 の Flyout のまま）
- **a11y:** ボタンは役 Button で、名前は「さらに N 人を表示」（Fluent のツールチップの文が名前、`useAvatarGroupPopover.tsx` 142〜147 行目の `relationship: 'label'`）。一覧の面は名前「Overflow」の節で（同 135〜140 行目）、中身は役 List、各人は役 ListItem（同 128〜133 行目、`AvatarGroupItem` の `li`）。一覧は人の数を、各人は一覧の中の位置（1 から）を持つ（Issue #1462。Web では `ul` の中の `li` の位置と数をブラウザーが数えるが、AccessKit は数えず、数を入れ物の節から読む。PR #1453 の木の項目と同じ）。一覧は選ばないので、各人は `Selectable` を持たず、UIA の SelectionItem を出さない。前は役だけで選択の値の false を書き、NVDA が各人を「選択なし」と読んでいた（Issue #1473、§4.4.1「選択できる状態」）。Fluent v9 の人の `li` も `aria-selected` を持たない（fluentui `f9720c3` の `AvatarGroupItem/useAvatarGroupItem.ts` 77・86 行目）
- **一覧の中のフォーカス（問い 10 で決め、Issue #1462 の問い 1 でオーナーが推奨の案 A に改めた。[Issue #1462 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1462#issuecomment-7879907974)）:** 各人（`items` の節の子のうち、役 ListItem にしたもの）がフォーカスを取る。開くと最初の人にフォーカスが行き、上下の矢印で前後の人へ、Home と End で最初と最後の人へ動く。フォーカスを受けた人は、一覧のスクロールで見える所に出る（`Focus` が祖先のスクロールを動かす §7「キーの入力とフォーカス」の「見える所まで動かす（K1b）」の既存の動きによる。テストは `OverflowList_Keys_ScrollTheFocusedItemIntoView`）。端では回らず、キーは祖先へ渡す（問い 3 で決定。WinUI の ListView も、移った先が一覧の端の内側にある時だけキーを受ける。`dxaml/xcp/dxaml/lib/ListViewBase_Partial_Interaction.cpp` 3385〜3389 行目）。Tab で止まる所は一覧の中で 1 つで、最後にフォーカスを持った人である。一覧の中で Tab を押しても、その人に留まる。問い 10 の理由の「止まる所を増やさない」は、これで守られる。人のいない一覧では、これまでどおり面がフォーカスを取る
  - 比べ先: WinUI の ListView は、矢印・Home・End で項目から項目へフォーカスを動かす（同 809〜820 行目）。CommandBar のオーバーフローも、Up と Down で項目へフォーカスを動かす（`CommandBar_Partial.cpp` 2049〜2054 行目）。Avalonia 12.1.4 の `ListBoxItem` はフォーカスを取る（`src/Avalonia.Controls/ListBoxItem.cs` 31 行目）。Fluent v9 では面だけがフォーカスを取り（`tabIndex: 0`、`useAvatarGroupPopover.tsx` 138 行目）、各人は `li` でフォーカスを取らない（`useAvatarGroupItem.ts` 77・86 行目）。Web の読み上げは、ブラウズモードで項目を読める。UIA のアプリにはブラウズモードが無い。NVDA は、フォーカスのあるダイアログでは名前と文の子だけを読み、役 List の子を飛ばす（NVDA release-2026.3.2 の `source/NVDAObjects/behaviors.py` 111〜122・137 行目）。そのため、面にフォーカスを置く形では、開いても矢印を押しても各人が読まれなかった（Issue #1462）
  - 採らない形: 面だけがフォーカスを取る形（上の理由で、読み上げに各人が届かない。問い 1 の C、面の説明に名前を並べる形も、矢印では読まれない）。一覧がフォーカスを持ち、ActiveDescendant を各人の上で動かす形（ARIA の listbox。WinUI にも Avalonia にも無く、要素に ActiveDescendant を付ける口が要る。問い 1 の B）
- **キー（名前は提案。行 B5 の NavigationView のキーと同じ形）:** 一覧の節が文脈 `PrimitiveKeyBindings.OverflowListContext`（`"OverflowList"`）を名乗る。`up`・`down`・`home`・`end` は `overflowlist::FocusPrevious`・`FocusNext`・`FocusFirst`・`FocusLast` で（§7「既定のキーと動作」の表）、各人にフォーカスがある時だけ受ける。端と、各人以外にフォーカスがある時は、受けずに祖先へ渡す
- **フォーカスの見た目（Issue #1462 の問い 2 で、オーナーが推奨のとおりに決定。同じコメント）:** Primitive は見た目を持たない。Fluent のテーマは、各人の行に「+N」のボタンと同じ輪を描く。`colorStrokeFocus2` の太さ `strokeWidthThick` の内側の輪で、「+N」のボタンと同じく `FocusVisible`（フォーカスしていて最後の入力がキーボードの時。§2.13 の `PseudoState.FocusVisible`）で見せる。ポインタで押した時に輪を出さないのは新しい決まりではなく、テーマのフォーカスの輪がどれも従う既存の形である。Fluent v9 の一覧の項目はフォーカスを取らないので、見た目を持たない
- **ボタンの文字:** 「+N」、99 を超えたら「99+」（`useAvatarGroupPopover.tsx` 93 行目）。大きさ 24 未満ではアイコン（MoreHorizontal）にする（同 29 行目）

**区切り線（問い 12 で決定。形は提案）**

- **形:** 横と縦、中身（文字）を持てて、中身の位置は頭・中央（既定）・末尾、見た目は default・brand・strong・subtle、`Inset` で両端に余白を置く（Fluent v9 の `react-divider` の `Divider.types.ts` 15〜44 行目、`useDivider.ts` 13 行目）
- **a11y（問い 12 で決定）:** Fluent v9 は役 separator と向きを持ち、中身があればそれで名前を付ける（`useDivider.ts` 42〜50 行目）。Flutter 3.47.8 の `Divider` は意味の節を持たない（`packages/flutter/lib/src/material/divider.dart` に `Semantics` が無い）。`SemanticsRole.Separator` は Core にある。決定は役 Separator の節を作る形で、節を作らない形は採らない

**Card（問い 13・14 で決定。形は提案）**

- **形:** 見た目は filled（既定）・filled-alternative・outline・subtle、向きは縦（既定）・横、大きさは small・medium（既定）・large（Fluent v9 の `react-card` の `Card.types.ts` 54〜136 行目）。中の並びとして `CardHeader`（画像、題、説明、操作）・`CardPreview`・`CardFooter` を持つ。横向きの Card は、子を `Row` に並べ、最後の `CardHeader` か `CardFooter` に `.FlexGrow(1)` を書いて残りの幅を取らせる（Fluent v9 の `useCardStyles.styles.ts` 127〜130 行目の `flexGrow: 1`。行 L18、§2.13「伸び縮み」）
- **押せるカード:** 行 B1 の Button に被せる見た目である（13 巡目）
- **選べるカード（問い 13 で決定）:** Fluent v9 は、`selected`・`onSelectionChange` を渡すと、選択を持つ checkbox の input を作り、カードの押下と Enter で選択を切り替える（`useCardSelectable.ts` 53・82〜90・92〜119 行目）。その input は見えない（`useCardStyles.styles.ts` 395〜403 行目の `hiddenCheckbox`、496 行目で付ける）。右上の場所（同 388〜393 行目の `select`、489 行目）は、アプリが渡す `floatingAction` を置く所である。決定は、行 B2a の Checkbox に被せる見た目にすること（役 CheckBox）で、13 巡目の「押せるカードは Button に被せる」と同じ考え方である。行 B4 の格子の一覧の選択だけで作る形と、持たない形は採らない
  - **チェックボックスの箱（PR #1326 の問い Q1 で決定）:** 箱を描かない。選ばれていることは、カードの選択の背景と枠の色で見せる（Fluent の `hiddenCheckbox` と同じ）。右上に箱を描く形は採らない。決定の記録は https://github.com/YUKIKEDA/XylemUI/pull/1326#issuecomment-7665552104 と https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7665553285
  - **キー（PR #1326 の問い Q2 で決定）:** Space（行 B2a の Checkbox のキー）に加えて、カード自身にフォーカスがある時だけ Enter で切り替える（Fluent の `useCardSelectable.ts` 82〜90 行目）。中の部品にフォーカスがある時の Enter は、その部品のものである。Space だけで切り替える形は採らない。決定の記録は上の 2 つのコメント
  - **中の部品の押下（提案）:** カードの中のフォーカスできる節（ボタンなど）か、その中の節の押下では切り替えない。Fluent v9 も、押下の的がカードの中のフォーカスできる要素の中にあれば切り替えない（`useCard.ts` 62〜77 行目の `shouldRestrictTriggerAction`）
- **中にフォーカスできるものがある時（問い 14 で決定）:** Fluent v9 は、押せるカードの既定を `no-tab` にし、Tab でカードに止まり、中へは Enter と矢印で入る（`useCard.ts` 11〜16・80〜97 行目。tabster の groupper）。決定は、カードを入れ物のままにし、Tab が中の部品に順に止まる形である（Flutter 3.47.8 の `Card` も意味の入れ物だけ、`packages/flutter/lib/src/material/card.dart` 253〜267 行目）。Fluent の groupper を Primitive にする形は、カードごとに止まる所が 1 つ増え、カードの格子で Tab の回数が倍になるので採らない

**Chip（提案）**

- 見た目だけの部品で、Fluent v9 の消さない `Tag`（根が `span`、`useTag.tsx` 56 行目）を写す。見た目は filled（既定）・outline・brand、形は rounded・circular、大きさは extra-small・small・medium（`react-tags` の `utils/types.ts` 4〜6 行目）。アイコンか Avatar を頭に置け、2 行目の文字を持てる（`Tag.types.ts` 7〜34 行目）。a11y は文字の葉のままで、役を足さない。ツールチップは、アプリが §13.1 の `Tooltip` を付ける

**キーの表記（問い 15〜17 で決定）**

- **入力（問い 16 で決定）:** `KeyBinding`、`Keystroke`、動作（`IAction`）を受ける。動作は、§7 の `KeyBindingFor` とメニューのキーの表示（§7「メニュー」）と同じく、キーマップから今のフォーカスの割り当てを引き、キーマップの行やフォーカスが変わると付いていく。表示の文字は §7「キーの表示」の `ToDisplayString(PrimitiveStrings)` の名前で、1 つのキーを 1 つの箱にする。zed v1.25.3 の `KeyBinding` は、キーストロークのほかに、動作を受けてキーマップから今のフォーカスの割り当てを引く（`crates/ui/src/components/keybinding.rs` 84〜90・191〜209 行目）
- **見た目（問い 15 で決定）:** Fluent v9 にはキーの表記の部品が無い（`packages/react-components/` に該当の包みが無い）。WinUI はメニューの項目のキーを、caption の文字で 2 番目の文字の色にして並べる（`controls/dev/CommonStyles/MenuFlyout_themeresources.xaml` 31・392 行目）。zed v1.25.3 は、キーごとに枠の無い薄い色の文字を並べる（`keybinding.rs` 541〜561 行目）。GTK 4.18.6 は、キーごとに枠と下の影を持つ箱（keycap）にする（`gtk/theme/Default/_common.scss` 4349〜4365 行目）。決定はキーごとの箱（GTK の keycap の形）である。値は Fluent のトークンから作る（提案: `colorNeutralBackground1`、`colorNeutralStroke1`、`borderRadiusMedium`、caption1）。箱を持たず文字を並べる形は、メニューの項目が今の `ToDisplayString` の文字で既に出せるので採らない
- **行 B8 との境（問い 17 で決定）:** キーの箱は B11 が持ち、行 B8 のショートカットの入力と表示はそれを使う。行 B8 が持つ形は採らない
- **a11y（提案）:** 全体を 1 つの文字の節にし、名前を `ToDisplayString` の文字（「Ctrl+Shift+P」）にする。箱ごとの葉は木から外す

**文言（行 LC4 に足すもの。提案）**

- 在席の 8 つの状態と「不在（out of office）」（Fluent v9 の `usePresenceBadge.tsx` 46〜55 行目）
- `Active`・`Inactive` の文（`useAvatar.tsx` 12〜15 行目）
- 「+N」のボタンの名前「さらに {count} 人を表示」（Fluent の文は "View more people."、`useAvatarGroupPopover.tsx` 144 行目。数を入れる形にする）と、ボタンの文字「+{count}」、一覧の面の名前（"Overflow"、同 137 行目）。実装の PR 4 で、`avatarGroupMoreLabel`（英語は ICU の plural で "View # more person"・"View # more people"、日本語は「さらに # 人を表示」）、`avatarGroupCountLabel`（「+{count}」）、99 を超えた時の `avatarGroupCountOverLabel`（「{count}+」に 99 を入れる）、`overflowListLabel`（"Overflow"、日本語は「残りの項目」）の 4 つを足した
- 英語は Fluent の文、日本語は手で書く（§4.11「部品の文言」の、Flutter に対応する文が無いメッセージと同じ扱い）

**確かめ方（提案）**

- **Issue #1309 の Acceptance との対応:** Issue の Acceptance は「設計の PR で、オーナーの答えから書く」で、この節の項がそれに当たる。各実装の PR（下の「実装の PR」）は、自分が入れる部品と口の項（テスト、golden、費用）を Acceptance にする
- `XylemUI.Core.Tests`: 足した 7 つのメソッドが `LayoutStyle` の欄に書くこと、負の余白で重なること、`Absolute` の辺、`Reverse` の並び、最大の大きさ、引数の確かめ。Taffy の XML テスト（`tests/XylemUI.Core.Tests/Fixtures/Taffy/`）の margin・absolute・reverse の場面を、公開のメソッドで組み立てても同じ結果になること
- `XylemUI.Primitives.Tests`: `OverflowList` の開閉、フォーカスの閉じ込めと戻り、役と名前
- `XylemUI.Theme.Fluent.Tests`: 頭文字の規則の表（Fluent の `getInitials` のテストの例）、`Colorful` の色が Fluent と同じ値になること、在席の印の大きさと字形の表、各部品の a11y の名前、テーマの切り替えで色が付いていくこと
- golden: Avatar（画像・頭文字・アイコン、在席の印、Active の輪）、重ねたアバターの 3 つの形と「+N」、Persona の 3 つの置き場所、区切り線、Card の 4 つの見た目、Chip の 3 つの見た目、キーの表記を、明・暗・ハイコントラストで撮る
- 費用: 見た目だけの部品は、作る時と描く時のほかにフレームの経路を持たない。重ねたアバターの stack の輪（広げの影）と pie の切り抜きは、描く命令の数を golden の表示リストで確かめる。実装の PR 4 の `Layouts_DrawCommands_RingsAndCuts` で、3 人の spread に比べ、stack は影が 3 つ（1 人に 1 つ）増えるだけで、pie は形が 2 つ（円の `colorTransparentStroke` とボタンの `colorTransparentBackground`）、状態が 6 つ（3 つの切れ、円の切り抜き、半分に縮めた 2 つの顔の変形）増えることを固定した

**実装の PR（問い 18 で決定）**

1. 人の色の組（PR #1315。決まったことだけを入れた）
2. Core の公開の要素のメソッド（問い 1〜5 の答え。PR #1321）
3. Avatar・在席の印・Persona（問い 6〜8。行 R11 の後。PR #1392）
4. 重ねたアバターと「+N」の Primitive（問い 9〜11・19。PR #1424。実装の PR 4 の問い 1〜4 は[Issue #1309 のコメント 7857631308](https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7857631308)）
5. 区切り線・Card・Chip・キーの表記（問い 12〜17。PR #1326）

各 PR は、その部品の文言を行 LC4 の辞書に足す。

**日付と時刻の組（行 B12。Grill の 13 巡目、Issue #931 と、行 B12 の Grill の 1 巡目、Issue #1002 でオーナーが決定）:** Calendar、CalendarDatePicker、DatePicker、TimePicker、日付の範囲の選択、日付と時刻を 1 つで選ぶ欄とその範囲を出す。行番号を書いた比べ先は、Avalonia 12.1.4（`.repos/avalonia12`）と、AccessKit の `accesskit_windows` 0.35.1（`.repos/accesskit` の tag `accesskit_windows-v0.35.1`）だけである。同梱の accesskit-c 0.23.2 は `accesskit_windows` 0.35.2 を使うが、ここで引く `node.rs` の行は 0.35.2 でも同じである（§4.4.1「AX1 で足す形」）。スパイク S7（下の「スパイク」）で、次の比べ先も固定した版で読み、ファイルと行を書いた。Avalonia 12.1.4 のテーマの XAML（`src/Avalonia.Themes.Fluent/Controls`。作業木には無いが、`.repos/avalonia12` の tag `12.1.4` のオブジェクトにある）、Flutter 3.47.8（`.repos/flutter` の tag `3.47.8`）、Fluent UI React v9（`.repos/fluentui` のコミット `1f59fc2`。§13.2「トークンの元」と同じ。`packages/react-components/react-datepicker-compat`・`react-calendar-compat`）、WinUI 3 の文書（Microsoft Learn の「Calendar view」「Calendar date picker」「Date picker」「Time picker」「Date and time controls」の原稿。MicrosoftDocs/windows-dev-docs のコミット `a381231` の `hub/apps/develop/ui/controls/`）と WinUI 3 のソース（microsoft/microsoft-ui-xaml のコミット `63a885f`）、Windows Forms の `DateTimePicker` の文書（dotnet/dotnet-api-docs のコミット `ce24e14` の `xml/System.Windows.Forms/DateTimePicker.xml`）、Qt 6.10.3 の `QDateTimeEdit`（qt/qtbase の tag `v6.10.3` の `src/widgets/widgets/qdatetimeedit.cpp`）である。WAI-ARIA APG の「Date Picker Dialog」の例は Web で読んだので、ページの名前だけを書く。GPUI と zed v1.25.3 の `ui` には、日付と時刻の部品が無い（`crates/` に date や calendar の名前のファイルが無い）。設計の PR #1003 の本文の問い 0〜32 は、2026-12-05 にオーナーがすべて推奨のとおりに決めた（https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7430349762 ）。下では、その項に「決定（PR #1003 の問い N）」と書く。

- **範囲の選択と PR の分け方（1 巡目でオーナーが決定）:** 日付の範囲の選択は別の部品にせず、Calendar と CalendarDatePicker の選択のモードの 1 つにする。Avalonia も 1 つの `Calendar` の選択のモードで範囲を持つ（`src/Avalonia.Controls/Calendar/Calendar.cs` 438 行目の `SelectionMode`）。Flutter は別の関数（`showDateRangePicker`）を持ち、WinUI の CalendarView の選択のモード（`CalendarViewSelectionMode`）は None・Single・Multiple の 3 つで、範囲の値を持たない（learn.microsoft.com の「CalendarViewSelectionMode Enum」。手引きの「Calendar view」は "A user can select a single date or a range of dates." と書くが、範囲を表す型は無い）。日付と時刻の範囲は、始まりと終わりの 2 つの区切られた欄を並べる形にし、終わりが始まりより前なら Invalid にする。Flutter の範囲の文字の入力も、2 つの欄である。実装は、それぞれ単独でマージできる 4 つの PR に分け、設計の PR は 1 つにする。実装の 1 つ目は Calendar（月・年・10 年の表示と 4 つの選択のモード）、2 つ目は CalendarDatePicker（1 日と範囲）、3 つ目は区切られた欄（`DateTimeField` とその範囲）、4 つ目は回る列と DatePicker・TimePicker である。各部品のテーマ（`Fluent` の関数と見た目の record）とその golden は、部品を出す PR の後のテーマの PR で入れる（Calendar は PR #1150、区切られた欄は `Fluent.DateTimeField` の PR）。行 LC2 の `DateFormatter` に足す 2 つ（下の「誤り」の `WithMinimumYearDigits` と、「文字の解析の使い所」の `TryParse(out TimeOnly)`）は、それを初めて使う PR（前者は、4 桁の年を書く誤りの文が入る、行 B9 のフォームの枠とつなぐ PR（決定（実装の 2 つ目の問い 2、[Issue #1002 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7621638678)））、後者は 3 つ目の区切られた欄の PR）で入れる
  - 3 つ目と 4 つ目の順（決定（PR #1003 の問い 1）。1 巡目の順を入れ替えた）: TimePicker は区切られた欄で打てる部品なので（下の「TimePicker」）、回る列を先に入れると、TimePicker は打てないまま出ることになる（`scope.mdc` の「出す機能が半分」）。そこで区切られた欄を先にする
  - 3 つ目が公開するもの（決定（PR #1003 の問い 1））: `DateTimeField` と `DateTimeRangeField` で、どちらも区切られた欄のキーと a11y と誤りを全部持って出る。時刻だけの区切られた欄は、3 つ目では Primitives の内部の部品として作り、公開しない。4 つ目が、その欄に回る列のポップアップを足した TimePicker を、DatePicker と一緒に公開する。TimePicker は 4 つ目で全部の機能を持って初めて出る。時刻だけの欄を公開の `TimeField`（Qt の `QTimeEdit` に当たる）として出す形は採らない（`docs/design-decisions.md`「日付と時刻の部品（行 B12）」）
- **前に要る行:** 行 B1 の実装の 1 つ目（Core）が足す 2 つの印、行 B9 のフォームの枠（行 B9 の実装の 1 つ目。`FieldContext` の `Required` と `ReportProblem`、Invalid と誤りの文。下の「誤り」の「行 B9 の `Field` との結び方」）、行 LC4 の部品の文言、行 TH1 のテーマの土台。B1 の 2 つの印は、「フォーカスは取れるが Tab では止まらない」印 `.TabStop(bool)`（格子の日のセルと区切られた欄の区切りが使う）と、「使えないがフォーカスできる」印 `.FocusableWhenDisabled()`（使えない日のセルが使う。下の「使えない日とフォーカス」）である。どちらも行 B1 で決まった（設計の PR #997 の問い 11 と 12、Issue #996 のコメント、2026-12-05）。実装の 1 つ目（Calendar）は、行 B1 の実装の 1 つ目（Core）の後に入れる（決定（PR #1003 の問い 24））。UIA の Grid の選択（行 AX2）は待たない（13 巡目）。フォーカスを欄に残すポップアップ（行 PP1）は要らない（下の「開いた時のフォーカス」、1 巡目でオーナーが決定）
- **値の型（13 巡目）:** 日付が `DateOnly`、時刻が `TimeOnly`、日付と時刻が `Kind` の `Unspecified` な `DateTime`（時間帯を持たない壁時計の時刻）、範囲が `DateRange`（両端を含む）である。部品は `DateTime` の `Kind` を見ず、書く値の `Kind` は `Unspecified` にする
  - 決定（PR #1003 の問い 3）: `DateRange` は `XylemUI.Primitives` に置く、両端を含む `readonly struct` にする（下のコードの形）。`start` が `end` より後なら `ArgumentException` で、行 LC2 の `TryFormatRange` と同じ向きである。等しさは手で書く。ふつうの struct は `PrintMembers` を持たず、`ToString` は `ValueType` のもので、名前空間つきの型の名前（`"XylemUI.Primitives.DateRange"`）を返す。欄の名前と値を書かない点は、record の NativeAOT の文字（§0.1「record の文字」）と同じだが、文字は違い（record は名前空間の無い短い名前、`"FluentColors"`）、JIT でも値を書かない
  - 採らなかった案（`docs/design-decisions.md`「日付と時刻の部品（行 B12）」）は、§0.1「record の文字」の形（JIT では値、NativeAOT の発行では型の名前を返す `ToString`）の `readonly record struct` である。等しさをコンパイラが作り、手で書く 5 つのメンバー（`Equals` の 2 つ、`GetHashCode`、`==`、`!=`）が要らない。`Start` と `End` を get だけにすれば、`with` の式も両端を書き替えられず（init アクセサーが無い）、コンストラクターの確かめを抜けない。費用はどちらも小さい。行 TH1 の Counter の NativeAOT の map では、`readonly record struct` の `SystemAppearance` と `HighContrastColors`（`DateRange` より欄が多い）の `PrintMembers` と `ToString` が、2 つの型で合わせて 1,104 B（`PrintMembers` 774 B と `ToString` 330 B。`docs/benchmarks/th1-windows-host.md`、§13.2「OS の見た目」の「値の型の文字列」）だった。§0.1 の形の `ToString` なら、NativeAOT はそのうち `PrintMembers` を落とす（行 TH3 の記録 `docs/benchmarks/th3-record-switch.md`。型の名前を返すだけの形と同じ大きさ。行 TH2 の記録 `docs/benchmarks/th2-record-tostring.md` では、15 の型で `PrintMembers` が 25,163 B 減った）。行 TH2 がふつうの struct の形（形 B）を退けた理由のうち、`FluentColors` を読むたびに 1,128 B（`Color` の 4 B が 282 の欄）を写すことと、`HighContrastColors` を名前付きの引数で作れなくなることは、`docs/design-decisions.md` の TH2 が Issue #998 から引く理由で、TH2 の記録には無い。どちらも、8 B（`DateOnly` の 4 B が 2 つ）で、コンストラクターで作る `DateRange` には当たらない。残る理由の、15 の型で減った量の差（実行ファイルで形 B は 50,688 B、形 A は 61,440 B。TH2 の記録の値で、比べる側のコミットは形 B が `af9011a`、形 A が `a639245` と違う）は、`DateRange` 1 つでは測っていない

```csharp
// XylemUI.Primitives の Primitive に足す
public static Element Calendar(Signal<DateOnly?> selected, CalendarOptions? options = null);               // 1 日
public static Element Calendar(Signal<DateRange?> selected, CalendarOptions? options = null);              // 範囲
public static Element Calendar(Signal<IReadOnlySet<DateOnly>> selected, CalendarOptions? options = null);  // 飛び飛びの複数の日
public static Element Calendar(CalendarOptions? options = null);                                            // 選択なし
public static Element CalendarDatePicker(Signal<DateOnly?> value, CalendarDatePickerOptions? options = null);
public static Element CalendarDatePicker(Signal<DateRange?> value, CalendarDatePickerOptions? options = null);
public static Element DatePicker(Signal<DateOnly?> value, DatePickerOptions? options = null);
public static Element TimePicker(Signal<TimeOnly?> value, TimePickerOptions? options = null);
public static Element DateTimeField(Signal<DateTime?> value, DateTimeFieldOptions? options = null);
public static Element DateTimeRangeField(Signal<DateTime?> start, Signal<DateTime?> end, DateTimeFieldOptions? options = null);

// 両端を含む日付の範囲。ふつうの struct で、ToString は ValueType のもの（名前空間つきの型の名前）。PR #1003 の問い 3
public readonly struct DateRange : IEquatable<DateRange>
{
    public DateRange(DateOnly start, DateOnly end);   // start が end より後なら ArgumentException
    public DateOnly Start { get; }
    public DateOnly End { get; }
    public bool Contains(DateOnly date);
    public bool Equals(DateRange other);                // Equals(object) と GetHashCode も上書きする
    public static bool operator ==(DateRange left, DateRange right);
    public static bool operator !=(DateRange left, DateRange right);
}

// 日のセルの状態。1 バイトのビットで持ち、割り当てずに渡す
public readonly struct CalendarDayState
{
    public bool IsToday { get; }
    public bool IsWeekend { get; }
    public bool IsOutsideMonth { get; }   // 年の表示では年の外、10 年の表示では 10 年の外
    public bool IsDisabled { get; }
    public bool IsSelected { get; }
    public bool IsRangeStart { get; }
    public bool IsRangeMiddle { get; }
    public bool IsRangeEnd { get; }
}

public enum CalendarView : byte { Month, Year, Decade }
public enum CalendarButton : byte { Previous, Next, Title }
public enum PickerButton : byte { Confirm, Cancel }
public enum DateTimeSegment : byte { Year, Month, Day, DayPeriod, Hour, Minute, Second }

// 誤りの種類。EndBeforeStart は範囲の欄だけ（PR #1003 の問い 12）
public enum DateInputError : byte { Unreadable, OutOfRange, DisabledDay, Empty, EndBeforeStart }

// 欄が読んだ結果の誤り。Date は読めた日（OutOfRange・DisabledDay）で、ほかは null
public readonly struct DateInputProblem
{
    public DateInputError Kind { get; }
    public DateOnly? Date { get; }
}

public sealed record CalendarOptions
{
    public DateOnly? Min { get; init; }                                  // null は今日の 100 年前（PR #1003 の問い 2）
    public DateOnly? Max { get; init; }                                  // null は今日の 100 年後
    public Func<DateOnly, bool>? DayDisabled { get; init; }              // true の日は使えない。null はすべて使える
    public Signal<DateOnly>? DisplayMonth { get; init; }                 // 見せる月（日は 1 日）。null は部品が持つ
    public DayOfWeek? FirstDayOfWeek { get; init; }                      // null はロケールの既定
    public bool ShowWeekNumbers { get; init; }
    public int MonthCount { get; init; } = 1;                            // 並べる月の数。1〜3 でなければ init で ArgumentOutOfRangeException
    public Func<DateOnly, CalendarDayState, Element>? Day { get; init; } // null は日の数字だけ（見た目なし）
    public Func<CalendarView, DateOnly, CalendarDayState, Element>? PeriodCell { get; init; }   // 年と 10 年の表示のセル
    public Func<CalendarButton, Element, Element>? Button { get; init; }  // 部品が作った中身を受け、それを含む要素を返す
    public Func<DayOfWeek, Element>? WeekdayHeader { get; init; }
    public Func<int, Element>? WeekNumber { get; init; }
}

public sealed record CalendarDatePickerOptions
{
    public CalendarOptions? Calendar { get; init; }                      // ポップアップの Calendar。範囲と使えない日もここで、打った日もこの範囲と述語で確かめる
    public bool AllowTextInput { get; init; } = true;
    public bool Required { get; init; }                                  // 空を誤り Empty にする。包む行 B9 の Field の Required と OR で読む
    public Signal<DateInputProblem?>? Problem { get; init; }             // 部品が書く。範囲は 2 つの欄の先に見つけた誤り。文は行 B9 の Field へも渡す
    public Func<DateInputProblem, string>? Message { get; init; }        // null は行 LC4 の文
    public Func<Element, Element>? Field { get; init; }                  // 欄と開くボタンの並びを受け、それを含む要素を返す
    public Func<Element, Element>? Panel { get; init; }                  // ポップアップの見た目
    public ShowMotion? Motion { get; init; }
}

public sealed record DatePickerOptions
{
    public DateOnly? Min { get; init; }
    public DateOnly? Max { get; init; }
    public bool ShowDay { get; init; } = true;
    public bool ShowMonth { get; init; } = true;
    public bool ShowYear { get; init; } = true;
    public string MonthSkeleton { get; init; } = "LLLL";                 // "M"・"MMM"・"MMMM"・"LLL"・"LLLL" のほかは init で ArgumentException
    public Func<Element, Element>? Field { get; init; }
    public Func<Element, Element>? Panel { get; init; }
    public Func<Element, bool, Element>? Item { get; init; }             // 列の行。bool は選ばれている行か
    public Func<PickerButton, Element, Element>? Button { get; init; }
    public ShowMotion? Motion { get; init; }
}

public sealed record TimePickerOptions
{
    public int MinuteIncrement { get; init; } = 1;                       // 1〜59 でなければ init で ArgumentOutOfRangeException
    public bool ShowSeconds { get; init; }
    public bool? Use24HourFormat { get; init; }                          // null は Localization.Use24HourFormat
    public bool Required { get; init; }
    public Signal<DateInputProblem?>? Problem { get; init; }
    public Func<DateInputProblem, string>? Message { get; init; }
    public Func<DateTimeSegment, Element, Element>? Segment { get; init; }
    public Func<Element, Element>? Field { get; init; }
    public Func<Element, Element>? Panel { get; init; }
    public Func<Element, bool, Element>? Item { get; init; }
    public Func<PickerButton, Element, Element>? Button { get; init; }
    public ShowMotion? Motion { get; init; }
}

public sealed record DateTimeFieldOptions
{
    public DateOnly? Min { get; init; }                                  // 日付の範囲。時刻の下限と上限は持たない（下の「区切られた欄」の「範囲」）
    public DateOnly? Max { get; init; }
    public Func<DateOnly, bool>? DayDisabled { get; init; }
    public bool ShowSeconds { get; init; }
    public bool? Use24HourFormat { get; init; }
    public bool Required { get; init; }
    public Signal<DateInputProblem?>? Problem { get; init; }
    public Func<DateInputProblem, string>? Message { get; init; }
    public Func<DateTimeSegment, Element, Element>? Segment { get; init; }
    public Func<Element, Element>? Field { get; init; }
}
```

- **見た目の口（決定（PR #1003 の問い 4））:** §13.1 の決まり（見せる箇所ごとに、アプリが見た目を渡す所を書く）に沿って、上の `Func` の欄で受ける。日のセル（`Day`）、年と 10 年の表示のセル（`PeriodCell`）、前と次と見出しのボタン（`Button`）、曜日の見出し（`WeekdayHeader`）、週の番号（`WeekNumber`）、欄（`Field`）、ポップアップ（`Panel`）、回る列の行（`Item`）、確定と取り消しのボタン（`Button`）、区切り（`Segment`）である。Select の行と同じく（上の「一覧の見た目」）、部品は返った要素を包まず、その要素にフォーカスと押下を付ける。アプリは `.Hovered`・`.Focused`・`.Disabled` の `PaintStyle` を返す要素に付けられる。`Button` と `Field` は部品が作った中身（見出しの文字、欄と開くボタンの並び）を受け取り、それを含む要素を返す（Select の `Panel` と同じ形）。`null` は見た目なしの既定で、テーマ（下の「テーマ」）が既定の中身を渡す
- **スレッド:** 部品の関数は、ほかの `Element` を作る関数と同じく UI スレッドで呼ぶ（§2.12）。options の関数の欄（`DayDisabled`、`Day`、`Message` など）も、部品が UI スレッドで呼ぶ。`DateRange`・`CalendarDayState`・`DateInputProblem` は不変の値で、どのスレッドからも読める
- **多重定義:** `Calendar(null)` は、4 つの形のどれにも当たり、コンパイラがあいまいとする（CS0121）。options だけを渡す時は `Calendar(options: o)` と名前で書く。`CalendarDatePicker` も、値の型で 2 つの形を選ぶ
- **options と見た目の record の `ToString`（行 TH3、Issue #1004 でオーナーが決定）:** Primitives の options の record（上の 5 つ）も、テーマの見た目の record（下の `CalendarStyle`・`PickerStyle`）も、今ある `MenuOptions`・`DialogOptions`・`TooltipOptions`・`SelectOptions` や `ButtonStyle` と同じく、§0.1「record の文字」の `ToString`（JIT では値、NativeAOT の発行では型の名前）を書く

**Calendar:**

- **4 つの形（1 巡目でオーナーが決定）:** 選択のモードごとに関数を分ける。13 巡目の「選択のモードは 1 つの部品が持つ」は、この多重定義の組を 1 つの部品と読む。値の型がモードごとに決まり、Select・Slider と同じく型の付いた両方向のシグナルになる。Avalonia と WinUI は、1 つの型に列挙のモードと `SelectedDates` の集まりを持つ（Avalonia の `SelectionMode` は `Calendar.cs` 438 行目、`SelectedDates` は 658 行目）。1 日の形は、選んでいない時に `null` である。飛び飛びの複数の日の値は、行 B4 の選択の形と同じくキーの集合（`IReadOnlySet<DateOnly>`）で、選ぶたびに部品が新しい集合を書く
- **見せる月（1 巡目でオーナーが決定）:** `DisplayMonth` を渡すと、見せる月をアプリのシグナルで持てる（Avalonia の `DisplayDate`、`Calendar.cs` 757 行目）。行 SC1 の予定表の「見えている範囲を渡す」形と同じ向きである。次の細部は、PR #1003 の問いの外で、2026-12-05 にオーナーが決めた（Issue #1002 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7430503235 ）。部品は 1 日の日付を書き、アプリが書いた日の日は見ない。`Min` と `Max` の外の月を書いたら、近い方の端の月を見せる。`null` なら部品が持ち、最初は選ばれた日（範囲は始まり、複数の日は一番前の日）の月、選ばれていなければ今日の月を見せる
- **日のセル（1 巡目でオーナーが決定）:** `Day` は日と状態を受けて、セルの中身を返す。状態（今日、週末、月の外、使えない、選ばれた、範囲の始まり・中・終わり）は `CalendarDayState` のビットで、割り当てずに渡す。WinUI の日ごとの色の帯（`CalendarViewDayItem.SetDensityColors`、手引き「Calendar view」の原稿 `calendar-view.md` 119 行目の "You can show from 0 to 10 density bars for each day, and set the color of each bar."）や、行 SC1 の「予定のある日」の印は、アプリがこの関数で描く。テーマが既定の中身を渡し、Primitives の既定は日の数字（スケルトン `"d"`）だけである。状態が変わった時にセルを作り直すか、作ったセルの値だけを替えるかは、スパイク S6 で決める
- **使える日の範囲と使えない日（1 巡目でオーナーが決定）:** 最小と最大の日は `DateOnly` で、既定は今日の 100 年前と 100 年後である。WinUI の CalendarView と同じで、learn.microsoft.com の手引き「Calendar view」は "By default, the minimum date shown in the calendar view is 100 years prior to the current date, and the maximum date shown is 100 years past the current date." と書く（`MinDate`・`MaxDate` のプロパティの頁は既定を書かない）。「今日」は窓の時計で読む。範囲を持たないと、`y` が 1 つのロケールで打った `11/14/26` が 26 年として通り、「範囲の外として伝える」（§4.11「年の読み方」）が効かない。使えない日は述語 `Func<DateOnly, bool>?` で受ける（Flutter の `selectableDayPredicate` と同じ形）。Avalonia は範囲の集まりの `BlackoutDates` で受ける（`Calendar.cs` 900 行目）。述語がシグナルを読んだら、そのシグナルが変わった時に格子を作り直す。`Min` が `Max` より後なら、部品の関数が `ArgumentException` を投げる
  - 決定（PR #1003 の問い 2。1 巡目の「`DateOnly`」を直した）: 既定を表す形として `Min` と `Max` を `DateOnly?` にし、`null` を「今日の ±100 年」とする。record の欄は窓の時計を知らないので、`DateOnly` のままでは既定を値で書けない。採らなかった 2 つの案（`default(DateOnly)` を未設定と読む形、必須の引数にする形）と理由は `docs/design-decisions.md`「日付と時刻の部品（行 B12）」にある
  - `Min` と `Max` の端のキーと押下（決定（PR #1003 の問い 30））: 格子のフォーカスは `Min`〜`Max` の外へ動かさず、矢印・PageUp・PageDown・Home・End は、行き先が外なら端の日（`Min` か `Max`）で止まる。`Min` の月では前のボタンを、`Max` の月では次のボタンを Disabled にする。年と 10 年の表示も同じく、範囲の外の月と年のセルは押せない（`IsDisabled`）。比べた上流のこのふるまいは読んでいない
  - 範囲を作る時と、打った範囲を確かめる時は、範囲の中の日ごとに述語を呼ぶ。最も長い範囲は ±100 年の約 73,000 日（$200 \times 365.2425 \approx 73{,}049$）で、その回数の時間をスパイク S1 で測る
- **今日:** 窓の `TimeProvider` で読み、次の深夜にタイマーで読み直す（13 巡目）。Tooltip のタイマー（上の「出るまで」）と同じく、待つ間はフレームを回さない。ヘッドレスでは `TestTime` で進む
  - 決定（PR #1003 の問い 29）: 今日は `TimeProvider.GetLocalNow()` の日付である。次の深夜までの長さは、読んだ時の `LocalTimeZone` で求める。タイマーが来たら日付を読み直し、まだ変わっていなければ（時計を戻した時、時間帯や夏時間が変わった時）次の深夜を求め直してタイマーを置き直す。窓が活性になった時（§7「ウィンドウの活性化」）にも読み直す。非活性の間の時計の跳びと時間帯の変更は、これで次に使う時に直る。OS の時刻と時間帯の変更の知らせ（Windows の `WM_TIMECHANGE`）は読まない。読むなら行 PL1 の OS の設定（§6.0 の `IPlatformSettings`）に足すことになる
  - `TimeProvider` を読む Primitive は今は無く、Calendar が初めてである。`TestTime` の時間帯は UTC だけなので（`src/XylemUI.Testing/TestTime.cs` 50 行目）、夏時間の日を越えるテストは、`LocalTimeZone` を上書きしたテストの中の `TimeProvider` で行う。Linux と macOS の `TimeZoneInfo.Local` が `InvariantGlobalization` の下で読めるかは、行 SC1 の同じ前提として、そこで確かめる
  - ヘッドレス（決定（PR #1140 の問い 4、2026-12-07、オーナーが推奨のとおりに決定、[PR #1140 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1140#issuecomment-7475171907)））: 深夜のタイマーは次の深夜にいつも待っているので、`HeadlessApp.PumpAndSettle` が終わらない。アニメーションする画像（`HeadlessOptions.ImageAnimation`）と同じく、`HeadlessOptions.TodayTimer`（既定 false）を足し、false の間はタイマーを置かず、作る時と窓が活性になった時だけ今日を読む。深夜をまたぐテストは true にして `Pump` で時計を進める
  - タイマーを置くかは、Core の内部の印 `UiTree.WatchesMidnight`（既定 true）で決める。窓とアプリでは常に true で、`HeadlessApp` だけが `TodayTimer` の値を写す。公開の口は `HeadlessOptions.TodayTimer` だけである（公開の口は上の決定（問い 4）。内部の印の名前と置き場は作者の判断で、[答えの記録](https://github.com/YUKIKEDA/XylemUI/pull/1140#issuecomment-7475171907)に名前は無い）
  - 次の 3 つは提案である。`SynchronizationContext` の無いスレッドで作った Calendar はタイマーを置かない（Tooltip と同じ。タイマーのスレッドから signal を書かないため）。スコープが終わった後に届いた深夜の知らせは捨てる。窓が活性になった時に今日を読み直す（タイマーを置かない Calendar は、作る時とこの時だけ今日を読む）
- **格子（13 巡目）:** 月の格子は、曜日の見出しと常に 6 週である（Avalonia の `Calendar.cs` 231〜232 行目の 7 行と 7 列）。月の外の日は見せるが押せない。週の始まりはロケールの既定（`LocaleData.FirstDayOfWeek`）で、`FirstDayOfWeek` で上書きできる。週の番号は `ShowWeekNumbers` で出し、`LocaleData.WeekOfYear` で数える。週末は `LocaleData.WeekendStart` と `WeekendEnd` から決める
- **表示（13 巡目）:** 月・年・10 年の 3 つの表示を持ち、見出しのボタンを押すと上の表示へ移る。前と次のボタンは、月の表示では 1 か月、年の表示では 1 年、10 年の表示では 10 年動く
  - 決定（PR #1003 の問い 5）: 年の表示は 12 か月を 4 列 3 段、10 年の表示は 10 年と前後の 1 年の 12 年を 4 列 3 段に並べる（Avalonia の `Calendar.cs` 233〜234 行目の `RowsPerYear = 3`・`ColumnsPerYear = 4`）。WinUI の CalendarView は既定が 4×4 で、`SetYearDecadeDisplayDimensions` で段と列の数を変えられる（手引き「Calendar view」の原稿 `calendar-view.md` 98 行目の "By default, the year and decade views show in a 4x4 grid."。16 のセルに何を並べるかは、文書もソースも読んでいない）。前後の年（10 年の表示の端の 2 つ）は、月の外の日と同じく見せるが押せない（`IsOutsideMonth`）。年と 10 年の表示で Enter か Space を押すと、そのセルの下の表示へ移る（Avalonia の `ProcessEnterKey`、`Calendar.cs` 1965〜1983 行目）。年と 10 年の表示の格子も、月の格子と同じく段を a11y の木に出さず、12 のセルが格子の直下に並ぶ（下の「a11y」の Issue #1459 の決定）
- **範囲の作り方（13 巡目）:** 始まりを押してから終わりを押す形と、Shift＋押す・Shift＋矢印で作る。使えない日をまたぐ範囲は拒み、押した日から作り直す。終わりが始まりより前なら入れ替える
  - 決定（PR #1003 の問い 6）: 始まりを押した時に `DateRange(d, d)` を書き、部品は次の押下を終わりとして待つ。終わりを押した時に範囲を書く。CalendarDatePicker の範囲は、ここで閉じる。始まりだけの間に Esc で閉じた時は、`DateRange(d, d)` を残す。Flutter の `showDateRangePicker` は始まりより前を押すと範囲を捨てて新しい始まりにするが、13 巡目は入れ替えると決めた
- **使えない日とフォーカス（13 巡目）:** 使えない日にもフォーカスは止まり、月の端を越えると次の月へ動く。Flutter と Fluent UI React v9 は矢印で使えない日を飛ばし（Flutter の `_nextDateInDirection`、`calendar_date_picker.dart` 851〜867 行目は、`selectableDayPredicate` が true の日まで進む。Fluent の `CalendarGridDayCell.tsx` 81〜98 行目は、`findAvailableDate` で `restrictedDates` の外の日まで進み、無ければ逆の向きに探す）、APG の例には使えない日が無い。XylemUI は止めるので、読み上げで使えない日の位置も分かる
  - 作り方: 使えない日のセルは、行 B1 で決めた `.FocusableWhenDisabled()`（PR #997 の問い 12。§13.1「ボタンの組」の「使えないがフォーカスできる」）を付けた Disabled のノードにする。§7「Disabled（K1b）」は、Disabled のノードはフォーカスできないとする。a11y の Disabled も疑似状態の Disabled から読む（§4.4.1 の `AccessibilityInfo.States` の注。`SemanticsStates` に Disabled は無い）ので、Disabled にせず見た目だけを替える形では、a11y に Disabled が出ない。この印が無いと、13 巡目の決定のとおりには作れない。矢印などの格子のキーは、セルでなく祖先の格子のノードのハンドラが受ける。B1 の印は、付けたノード自身のクリックとキーのハンドラを呼ばないが、フォーカスがそのノードにある時のキーは、Disabled でない祖先のハンドラへ届くことを求める（行 B1 の実装の 1 つ目で、この場合のテストを足す）
  - 決定（PR #1003 の問い 24）: この印を前に要る行に挙げ、行 B12 の実装の 1 つ目（Calendar）は行 B1 の実装の 1 つ目の後に入れる。印が採られなかった時は矢印で使えない日を飛ばす形に替えるかを問い直すとしていたが、行 B1 が `.FocusableWhenDisabled()` を採ったので（PR #997 の問い 12）、問い直しは要らない

格子のキー（月の表示。年と 10 年の表示は右の列）。矢印はフォーカスだけを動かし、選択は変えない（13 巡目。APG と Flutter。Avalonia は矢印で選択も動かす、`Calendar.cs` 1844〜1845 行目）。「決定」と書いた所は PR #1003 の問い 7 で決まった。

| キー | 月の表示 | 年と 10 年の表示 |
| --- | --- | --- |
| 左右 | 前と次の日。月の端を越えると隣の月を見せる | 前と次の月か年 |
| 上下 | 前と次の週の同じ曜日 | 4 つ前と 4 つ後（1 段上と下） |
| Shift＋矢印 | 範囲のモードでは、動かした先の日までを範囲にする（13 巡目）。ほかのモードでは矢印と同じ | 矢印と同じ |
| Home・End | 決定: 今の週の最初と最後の日（APG）。Avalonia は月の 1 日と月末（`ProcessHomeKey`・`ProcessEndKey`、`Calendar.cs` 1984〜2031 行目） | 決定: 年の表示は 1 月と 12 月、10 年の表示は 10 年の最初と最後の年（Avalonia、`Calendar.cs` 1995〜2006・2032〜2043 行目） |
| Shift＋Home・End | 決定: 範囲のモードでは週の端までを範囲にする（Shift＋矢印と同じ規則）。ほかのモードでは Home・End と同じ | Home・End と同じ |
| PageUp・PageDown | 前と次の月の同じ日。無ければその月の末日（APG） | 前と次の年か 10 年 |
| Shift＋PageUp・PageDown | 前と次の年の同じ日（13 巡目）。決定: 範囲のモードでも年を動かし、範囲は広げない（APG）。Avalonia は Shift ありで選択を 1 か月動かして範囲を広げる（`ProcessPageDownKey`、`Calendar.cs` 2046〜2074 行目） | PageUp・PageDown と同じ |
| Ctrl＋Up・Down | 上の表示へ移る。月の表示の Ctrl＋Down は何もしない（13 巡目） | Ctrl＋Up で上、Ctrl＋Down で下の表示へ |
| Enter・Space | 1 日は選ぶ。範囲は始まりか終わりにする。複数の日は入れるか外す（13 巡目）。決定: なしのモードと使えない日では何もせず、処理済みにせず先へ流す | 下の表示へ移る（決定。上の「表示」） |
| Shift＋Enter・Space | 決定: 範囲のモードでは、範囲の始まりからフォーカスの日までを範囲にする（Shift＋押すと同じ）。ほかのモードでは Enter・Space と同じ | Enter・Space と同じ |
| Ctrl＋Home・End | 決定: 扱わない（APG の表に無い）。先へ流す | 同じ |
| Tab | 格子で 1 回だけ止まる（13 巡目。行 B1 の印）。決定: 格子に入る時は、選ばれた日、無ければ今日、それも見せる月に無ければ月の 1 日にフォーカスする | 同じ |

- **Tab で 1 回だけ止まる作り方（2026-12-05 にオーナーが決定。PR #1003 の問いの外。Issue #1002 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7430503235 ）:** 格子の日のセルのうち 1 つだけを `.TabStop(true)` にし、ほかは `.TabStop(false)` にする（行 B1 の印。§13.1「ボタンの組」の「フォーカスは取れるが Tab では止まらない」印）。フォーカスが格子の中にある間は、フォーカスのあるセルを `.TabStop(true)` にする。そうしないと、フォーカスのあるセルから押した Tab が、木の順で後ろにある `.TabStop(true)` のセルに止まり、格子の中で 2 回止まる。フォーカスが格子の外にある間は、上の表の Tab の行の推奨で格子に入る時のセル（選ばれた日、今日、月の 1 日の順）を `.TabStop(true)` にする。使えない日のセルも、`.FocusableWhenDisabled()` が Tab を受けるので、印を持てる。年と 10 年の表示のセルも同じにする
- **右から左:** 左右の入れ替えは、行 B2a と同じく行 P03b まで扱わない
- **a11y（13 巡目。行の扱いは Issue #1459 で直した）:** 格子は役 Grid、日は GridCell（`Selectable` を持つ。AccessKit は GridCell にいつも SelectionItem を出すので、UIA の読みは変わらない。§4.4.1「選択できる状態」）、曜日の見出しは ColumnHeader で出す（行 AX1）。週の行は a11y の木に出さない（役 None）。見出しとセルは格子の直下に、曜日の見出し、各週（週の番号の RowHeader、7 つの日）の順に並ぶ。年と 10 年の表示の格子も、段を出さずに 12 のセルを直下に並べる。UIA の Grid のパターンと、選ばれた項目が空になる問題は行 AX2 で解く
  - 決定（Issue #1459 の問い 1。オーナーが推奨の (a) を選んだ。[Issue #1459 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1459#issuecomment-7870379305)）: 13 巡目は週を役 Row で出していたが、名前の無い Row を AccessKit は UIA の DataItem に出す（§4.4.1 の役の表）ので、NVDA は格子に入った時と週を移るたびに、名前の無い「データ項目」を読んだ（#1449 の NVDA の確認で分かった）。比べ先はどれも行の節を持たない。WinUI 3f2cbed9 の CalendarView には行の peer が無く、CalendarView の peer が Table と Grid のパターンを自分で持ち（`dxaml/xcp/dxaml/lib/CalendarViewAutomationPeer_Partial.cpp` 22〜25 行目）、日の項目の peer が自分の列と行を計算で返す（`CalendarViewDayItemAutomationPeer_Partial.cpp` 236〜282 行目の `get_ColumnImpl` と 284〜332 行目の `get_RowImpl`）。Flutter 3.47.8 は日を `GridView.custom` の子に直に並べ、行の `Semantics` を持たない（`packages/flutter/lib/src/material/calendar_date_picker.dart` 1175 行目）。Avalonia 12.1.4 も日と月のボタンを 1 つの `Grid` の子に直に足す（`src/Avalonia.Controls/Calendar/CalendarItem.cs` 210・241 行目）。同梱の AccessKit の Windows の adapter には Grid・GridItem・Table のパターンが無い（`adapters/windows/src/node.rs` 790〜804 行目の `#[implement]` と 1332〜1531 行目の `patterns!`）ので、行を外しても、UIA で今出ている位置の情報は減らない。表の位置を出す時の扱いは §4.4.1「行 AX2 まで待つもの」に申し送った。行に名前（週の番号など）を付ける案 (b) は、比べ先に例が無いので採らなかった
  - 行はもともとフォーカスを取らないので、フォーカスは今までどおり日と月と年のセルだけに止まり、その名前も変わらない。テストは格子の節の a11y の子を読み、行の節が無いことと、見出しとセルの順と名前を確かめる（`XylemUI.Desktop.Tests` の `CalendarTests.Grids_PutNoRowBetweenTheGridAndItsCells`。日と見出しの文字に HarfBuzz が要るので、ほかの Calendar のテストと同じく Windows で走る）。Table の行は、フォーカスを取るので節に残し、セルの名前をつないだ名前を付けた（§13.1「Table」の「行の名前」、Issue #1460）。Table の見出しの行は、この決定と同じく節を出さない（PR #1475 でのオーナーの決定）
  - 決定（PR #1003 の問い 8）: 日のセルの名前は、日の数を先に置き、その後に曜日まで入れた日付の全体（スケルトン `"yMMMMEEEEd"`、41 個の中にある）を続ける。格子の中を動くたびに、変わる日の数が最初に読まれる。Flutter は日の数を先に置き、その後に日付の全体を続ける（`calendar_date_picker.dart` 1288〜1303 行目の `Semantics`。名前は 1295〜1296 行目の `'${localizations.formatDecimal(widget.day.day)}, ${widget.calendarDelegate.formatFullDate(widget.day, localizations)}$semanticLabelSuffix'` で、ロケールや文字の向きによらず日の数を最初に読ませるというコメントが 1289〜1294 行目にある）。Fluent UI React v9 の名前も、日の数・月の名前・年を `', '` でつないだ「5, March, 2025」の形で、日の数が先である（`react-calendar-compat` の `CalendarGridDayCell.tsx` 204〜209 行目。曜日は入らない）。2 つをつなぐ並びと区切りは、行 LC4 の文言（日の数と日付の 2 つの差し込み）にし、訳がロケールに合わせる。Flutter の区切りは、どのロケールでも `", "` である。選ばれた日は `Selected`、使えない日と月の外の日は Disabled にし、範囲と複数の日のモードでは格子を `Multiselectable` にする
  - 決定（PR #1003 の問い 9）: 今日は、Flutter の `currentDateLabel`（`calendar_date_picker.dart` 1231 行目で、今日なら `', '` と続けて名前の後ろに足す）と同じく名前の後ろに行 LC4 の文言「今日」を足す。AccessKit は `aria_current` の `Date` を UIA の AriaProperties の `current=date` に出す（`adapters/windows/src/node.rs` 466〜478 行目）。XylemUI の `AccessibilityInfo` は、行 B5 の実装の 3 つ目（PR #1284）から `Current` でこの値を持つ。名前に足せば今の木で伝わるので、§4.4.1「AX1 で足す形」の「公開の列挙型を行ごとに足さない」の例外（行 B1 の `Checkable`、§4.4.1「行の例外」）には当たらない。どちらが読まれるかをスパイク S4 で比べる。同梱の accesskit-c は `accesskit_node_set_aria_current` を持ち、値に DATE がある（`include/accesskit.h` 2193 行目と 157〜163 行目。行 B5 の設計が 0.23.2 で読み直し、§4.4.1「行の例外」に書いた）ので、上流の変更は要らない。行 B5 は「今のページ」（`current=page`）のために、この値を公開の `AccessibilityInfo` に足した（行 B5 の Grill の Q17、§4.4.1「行の例外」）。S4 で `aria-current` が要ると分かったら、`SemanticsCurrent.Date` を使い、行 B12 では別の公開の型を足さない
  - 決定（PR #1003 の問い 10）: 格子の名前は、見せる月の見出しの文字（スケルトン `"yMMMM"`）にする。AX1 には labelled-by の口が無いので、名前を直接書く。月の見出しの節は polite のライブリージョンにし（APG と同じ。Flutter は `SemanticsService.sendAnnouncement` で読ませる）、月が変わった時に読ませる。読まれるかはスパイク S4 で確かめる。曜日の見出しは短い名前を見せ、a11y の名前は広い名前にする（APG の `abbr`）

- **実装の 1 つ目で決めた細部（決定（PR #1140 の問い 1〜5、2026-12-07、オーナーが推奨のとおりに決定、[PR #1140 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1140#issuecomment-7475171907)））:** 設計が名前を決めていなかった所を、次のようにした。
  - 格子のキーの動作は `CalendarActions`（`calendar::Previous`・`Next`・`Up`・`Down`・`First`・`Last`・`PreviousPage`・`NextPage`・`PreviousYear`・`NextYear`・`UpperView`・`LowerView`・`Choose`）で、Shift つきは同じ動作の `Extend = true` である。文脈は `PrimitiveKeyBindings.CalendarContext`（`"Calendar"`）
  - 前と次のボタンの名前は、10 年の表示では「前の 10 年」「次の 10 年」、年の表示では「前の年」「次の年」（問い 5 で決定。行 LC4 の文言に足した。上の「文言」の一覧には無かった）。見出しのボタンの名前は、月と年の表示で「年を選ぶ」（Flutter の `selectYearSemanticsLabel`）。10 年の表示では上の表示が無いので、見出しのボタンを Disabled にし、見出しの文字を名前にする（問い 5 で決定。Avalonia 12.1.4 の `CalendarItem.cs` 778〜784 行目も、10 年の表示の見出しのボタンを使えなくする）
  - 今日の名前の後ろの「今日」は、日のセルの名前と同じつなぎの文言（`calendarDayLabel`）でつなぐ。週の番号の列の見出しは役 ColumnHeader、各週の番号は役 RowHeader である。行の節は無いので（上の「a11y」の Issue #1459 の決定）、各週の RowHeader は格子の直下で、その週の 7 つの日のセルの前に並ぶ
  - 格子の役 Grid の節を polite のライブリージョンにし、その名前（見せる月の見出しの文字）が変わった時に読ませる（上の問い 10 の「月の見出しの節」を、格子の節の名前で兼ねた。S4 で確かめる）。格子の中のセルと見出し（日、週の番号、曜日、年と 10 年の表示のセル）は、ライブの設定を off にする。AccessKit は設定の無い節に親の設定を当てる（`accesskit_consumer` の `node.rs` 906〜910 行目）ので、off にしないと、月を替えた時に名前の変わった約 50 のセルがそれぞれ読まれ、新しい月の見出しが埋もれた（Issue #1449、NVDA 2026.3.2）。WinUI の CalendarView も、項目の名前の変化には何も知らせない（microsoft-ui-xaml の `dxaml/xcp/dxaml/lib/CalendarView_Partial.cpp` 1338〜1368 行目は、前と次のボタンを押した時に見出しの名前を通知の事象で 1 回知らせるだけで、`CalendarView*.cpp` に名前の変化の事象もライブの設定も無い）
  - 格子の 42 のセルのノードは作ったまま残し、日か状態が変わったセルだけ、その中身（`Day` の要素）を作り直す。S6 で測ると（Issue #1002 の「Result」の「S1・S6」）、月を替える 1 フレームは中央値 1,866 µs・p90 2,977 µs、割り当ては 191,885 B、月の中の矢印は 10.5 µs で割り当て 0 だった。決定（問い 2）: この形を採り、`Day` は値を受けるままにする。割り当ての境（月の中の矢印は 0、月を替えるキーは割り当てあり）はテスト `Allocation_StartsWhereTheMonthChanges` が示す。日か期間が変わったセルは、a11y の節を新しい id で作り直す（§4.4.1「別のものを指すようになった節」）。名前を変えるだけでは、月を替えた時に、フォーカスのあったセルが新しい月の別の日として先に読まれた（PR #1456、NVDA 2026.3.2）。WinUI の項目は日付ごとに作られ（`CalendarViewGeneratorHost.cpp` 240〜253・292 行目）、Flutter は月と日を日付のキーで持つ（`calendar_date_picker.dart` 873〜876・1150〜1153 行目）。決定（[PR #1456 のオーナーのコメント](https://github.com/YUKIKEDA/XylemUI/pull/1456#issuecomment-7869643677)、案 A）: 42 のセルの UI ノードは残し、節だけを作り直す。S6 と同じ測り方で、月を替える 1 フレームの割り当ては 194,688 B から 213,168 B に増えた（作り直すセル 1 つにつき 440 B）。時間は、段階的なコンパイルを止めて測ると、中央値 789 µs から 839 µs だった（PR #1456 の本文）
  - 決定（問い 1）: 使えない日は述語 `DayDisabled` だけで受け、範囲の集まり（Avalonia の `BlackoutDates`）は受けない。S1 で、±100 年の 73,050 日に述語を呼ぶ時間は中央値 155.8 µs だった
  - 決定（問い 3）: 格子の節のライブリージョンと名前の後ろの「今日」が読まれるか（S4）は、オーナーが Narrator で聞く。サンプルを足す Fluent のテーマの PR で行う
  - `DateOnly` の端（0001-01-01 と 9999-12-31）: 格子は日の番号（`DayNumber`）で数え、0001-01-01 より前と 9999-12-31 より後に当たるセルは、10 年の表示の年 0 と年 10000 のセルと同じく、何も見せずフォーカスも取らない。その週の行がすべて端の外なら、週の番号のセルも隠す。前と次のボタン、キー、見せる月の丸めは、端で止まる
  - 週の番号: `FirstDayOfWeek` でロケールと違う曜日から行を始めた時は、行の中の、ロケールの週の始まりの曜日の日を `LocaleData.WeekOfYear` に渡し、その番号で行を呼ぶ（en-GB を日曜始まりにすると、2024-01-07 から始まる行は、その行の月曜 01-08 の週 2）
  - 範囲の起点: 部品が最後に書いた範囲を覚え、アプリがその後に別の範囲か `null` を書いていたら、起点と終わりの押下の待ちを捨てる。Shift＋押す・Shift＋矢印は、アプリが書いた範囲の始まりから伸ばす（範囲が無ければ押した日から始める）
  - テーマ（`Fluent.Calendar` と `CalendarStyle`）は、この行の次の PR で入れる。行 B1・B2a の Primitives と同じく、見た目のない部品を先に出す
- **Fluent のテーマの 1 つ目で決めた細部:** `Fluent.Calendar` の 4 つの形と `CalendarStyle` を、上の「テーマ」の決定のとおりに足した。決定が書いていなかった所を、次のようにした。「決定（問い N）」の項は PR #1150 の問い 1〜3 で、2026-12-07 にオーナーが推奨のとおりに決めた（[PR #1150 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1150#issuecomment-7476340359)）。印の無い 2 つの項は作者の提案である
  - 寸法（提案）は WinUI の `CalendarView`（microsoft-ui-xaml 3f2cbed の `CalendarView_themeresources.xaml`）から取る。日は 40×40 で周りに 1（244〜246 行目）で、`FluentSizes.CalendarDay` と `CalendarDayMargin` に足した。曜日と週の番号の見出しも同じ大きさにする。Compact は同じ値である（`DensityStyles/Compact.xaml` に CalendarView の値が無い）。年と 10 年の表示のセルは、月の表示の 7 段（見出しと 6 週）の高さを 3 段に分け、表示を替えても大きさが変わらない
  - 決定（問い 1）: 色は Fluent v9 の `react-calendar-compat`（fluentui `1f59fc2` の `useCalendarDayGridStyles.styles.ts`・`useCalendarPickerStyles.styles.ts`・`useCalendarDayStyles.styles.ts`）のトークンで書く。コミットは §13.2「トークンの元」と同じ `1f59fc2` で、`react-calendar-compat` はそこから PR #1150 が読んだ `f9720c3` まで変わっていない（`git diff 1f59fc2 f9720c3 -- packages/react-components/react-calendar-compat` が空）。テーマのほかの部品と同じく Fluent v9 の style を読み、WinUI の色の資源は Fluent 2 のトークンに無い名前なので使わない。選ばれた日は `colorBrandBackgroundInvertedSelected` と `colorBrandStroke1` の枠、範囲の間は枠なし、今日は `colorBrandBackground` と `colorNeutralForegroundOnBrand`、月の外は `colorNeutralForeground4`、使えない日は `colorNeutralForegroundDisabled`、ホバーと押下は `colorBrandBackgroundInvertedHover`・`Pressed` である。今日の日は、WinUI の今日と同じく日の円にする（`CalendarViewBaseItemChrome.cpp` 2102〜2115 行目。セルの短い辺の半分の角）
  - 決定（2026-12-23、オーナーが推奨のとおりに決定、[PR #1605 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1605#issuecomment-7973367777)）: ハイコントラストの今日の日は、円を `WindowText` で塗り、数字を `Window` にする。Fluent v9 の今日の印と同じである（`useCalendarDayGridStyles.styles.ts` 270〜275 行目）
  - 選んでいない日の枠: Fluent v9 の日に枠は無い（同じファイルの 218 行目）ので、枠の 1 px は色を付けずに残す。`colorTransparentStroke` はハイコントラストで `WindowText` になり、すべての日を四角で囲むためである（Issue #1598）
  - 決定（PR #1359 の問い、2026-12-13、オーナーが推奨のとおりに決定、[PR #1359 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1359#issuecomment-7669518637)）: 選んだ日は、ホバーでも押しても選んだ色のままにし、ホバーと押した見た目を重ねない。Fluent v9 の選んだ日は、`:hover`・hover の印・pressed の印でも `colorBrandBackgroundInvertedSelected` と `colorNeutralForeground1Static` のままである（fluentui `1f59fc2` の `useCalendarDayGridStyles.styles.ts` 119〜126 行目）。今日も同じく重ねない
  - 決定（問い 2）: 見出しは、見出しのボタンを左に、前と次のボタンを右に置く。WinUI（`CalendarView_themeresources.xaml` 680〜683 行目）、Fluent v9（`useCalendarDayStyles.styles.ts` の `monthComponents`）、Avalonia 12.1.4 の Fluent テーマ（`CalendarItem.xaml` 79〜98 行目）と同じである。見た目のない部品の並びが Tab と a11y の木の順でもあるので、Primitives の並び自体を見出し、前、次にした（Avalonia の Simple テーマは前、見出し、次、`CalendarItem.xaml` 69〜94 行目）。矢印は Fluent のアイコン（`ChevronLeft16Regular`・`ChevronRight16Regular`）で、ボタンは `IconButtonMedium` の正方形である
  - 決定（問い 3）: アプリが `CalendarOptions.Day` などを渡した時は、その中身がテーマの中身に替わる。セルの大きさとフォーカスの輪は、テーマのままである
  - セルのノードに見た目を置く口（提案）は、行 B1 の `SegmentedButton` と同じく Primitives の内部の多重定義（`Calendar(..., Action<Element, CalendarPart>)`）で、公開の API は増やさない

**CalendarDatePicker:**

- **欄（13 巡目）:** 欄の文字は、Enter とフォーカスが離れた時に行 LC2 の解析（`DateFormatter.TryParse`、`"yMd"`）にかける。読めない文字は残したまま Invalid にし、範囲の外の日と使えない日も丸めずに Invalid にする（行 B9 のフォームの枠）。閉じた時の欄は、1 日なら `"yMd"` の書式で値を書く
  - 決定（PR #1003 の問い 11）: 打てる形を既定にし、`AllowTextInput = false` で打てない形も持つ。WinUI の CalendarDatePicker は打てない（テンプレートの欄は `TextBlock` の `DateText` で、`TextBox` を持たない。microsoft-ui-xaml の `controls/dev/CommonStyles/CalendarDatePicker_themeresources.xaml` 218 行目）。Fluent UI React v9 の DatePicker は `allowTextInput` の既定が false である（`react-datepicker-compat` の `useDatePicker.tsx` 108 行目）。13 巡目は文字を解析すると決めたので、既定は打てる形にする
  - 範囲で、始まりの欄に文字があり終わりの欄が空の時に開くと、開く前の読みは始まりだけを読む（決定、2026-12-13、オーナーが推奨のとおりに決定、[Issue #1002 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7667212471)）。読めた始まりは `DateRange(始まり, 始まり)` として書き、カレンダーは終わりの押下を待つ（上の「範囲の作り方」の決定 6 で始まりを押した時と同じ）。開いている間、終わりの欄は空のままで Invalid にしない。閉じると、終わりの欄は値の終わりを書く。読めない始まりは、始まりの欄だけを Invalid にする。Enter とフォーカスが離れた時の読みは変えない。Flutter 3.47.8 の `showDateRangePicker` も、打つ形からカレンダーへ替える時は検証せず、始まりを残して終わりを空にする（`material/date_picker.dart` 1558〜1582 行目）。退けた形は `docs/design-decisions.md`「日付と時刻の部品（行 B12）」
  - カレンダーで始まりの日を押して終わりを待つ間も、終わりの欄は空にする。上の始まりだけを打って開いた道と同じ見え方である。Esc で閉じて `DateRange(d, d)` が残る時は、終わりの欄に d を書き、欄と値を揃える（決定、2026-12-13、オーナーが推奨のとおりに決定、[Issue #1002 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7668805612)）。Flutter 3.47.8 も、始まりを押すと終わりを null にし（`material/date_picker.dart` 2087〜2100 行目）、終わりが null の間は見出しの終わりの側に見本の文字を出す（1312〜1324 行目）。退けた形は同じく `docs/design-decisions.md`「日付と時刻の部品（行 B12）」
- **開閉（13 巡目）:** Alt＋Down と F4 で開く（Select と同じ）。1 日を選んだ時と、範囲の終わりを選んだ時に閉じる。Avalonia は Ctrl＋Down で開閉する（`src/Avalonia.Controls/CalendarDatePicker/CalendarDatePicker.cs` 796〜817 行目）
  - 残りの入り方と出方（決定（PR #1003 の問い 25））: 開くボタンの押下でも開く。Esc、Alt＋Up、開いている時の F4、開くボタンの押下でも閉じる。ポップアップは §7.3 のモーダルでないポップアップなので、外の押下、窓が非活性になった時、アンカーの祖先のスクロールで閉じる（§7.3「閉じ方」の「メニュー」と「ほかの閉じる時機」）。ほかのポップアップかモーダルのダイアログが開いた時も閉じる（§7.3「入れ子」の兄弟の規則）。フォーカスがポップアップと欄の外へ移った時（Tab で出た時を含む）も閉じる。アプリが値を書いた時は閉じない。選んで閉じた時と Esc・Alt＋Up・F4 で閉じた時は欄にフォーカスを戻す。外の押下でも戻す。押下は閉じるだけで後ろの部品に届かず、フォーカスを取る先が無いためである（`ConsumeOutsidePress`。行 B12 の実装の 2 つ目の問い 5 で、PR #1003 の問い 25 の「押した先にフォーカスがある」を直した）。フォーカスが外へ移った時は戻さない（移った先にフォーカスがある）。ポップアップの中の Tab は、前と次のボタン、見出しのボタン、格子の順に止まり、最後の後の Tab でポップアップを出て閉じる。APG の「Date Picker Dialog」は、ダイアログの中で Tab を回す（最後の後は最初へ戻る）。XylemUI はポップアップをモーダルにしないので（下の「ポップアップの a11y」）、回さない
- **開いた時のフォーカス（1 巡目でオーナーが決定）:** 開くと格子にフォーカスを移す（APG。Avalonia も開く時に `_calendar.Focus()` を呼ぶ、`CalendarDatePicker.cs` 693〜696 行目）。行 PP1 を待たない。Esc で閉じて欄に戻す。打ち直すには閉じる。Fluent UI React v9 は `disableAutoFocus` の既定が true で（`useDatePicker.tsx` 113 行目）、フォーカスを欄に残す
- **誤り（1 巡目でオーナーが決定）:** 誤りは 4 つの種類（読めない、範囲の外、使えない日、空）の列挙で出し、アプリが文を替えられる。範囲の外の文は、読めた日を 4 桁の年で入れる（作り方は下の問い 23 の決定）。Fluent UI React v9 の `DatePickerErrorType` は 3 つ（`invalid-input`・`out-of-bounds`・`required-input`。`DatePicker.types.ts` 240 行目。既定の文は `defaults.ts` 14〜17 行目）、Flutter は 2 つ（`invalidDateFormatLabel`・`dateOutOfRangeLabel`）で、どちらも読んだ年を見せない。`y` が 1 つの読み方（§4.11「年の読み方」）では、打った `26` が 26 年に読まれたことを、年を見せないと利用者が知れない。比べた上流より詳しくする理由はこれである
  - 誤りの型と欄（決定（PR #1003 の問い 27））: 列挙は `DateInputError`、読んだ結果は `DateInputProblem` である。部品は options の `Problem` に誤りを書き、行 B9 のフォームの枠に Invalid と文を渡す。空は `Required` の時だけ誤り `Empty` にする。文は `Message` があればそれで、無ければ行 LC4 の文言で作る
  - 行 B9 の `Field` との結び方（行 B9 の問い 24・25 で決定、[Issue #1151 の 2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476597521)。答えは [コメント 7476614424](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476614424)）: 日付と時刻の欄（CalendarDatePicker の欄、`DateTimeField`・`DateTimeRangeField`、TimePicker の欄）は、組み立ての時に行 B9 の `FieldContext.Current` を引く。`Field` に包まれていれば、関係を付けるノード（欄の役 Edit のノードか、区切られた欄の根）を `Attach` で渡し、「必須」は `FieldContext.Required` と自分の options の `Required` の OR で決める。誤りの文（上の `Message` か行 LC4 の文）は、`ReportProblem` で `Field` に渡す。部品の誤りがある間は、`Field` はアプリの規則の誤りよりそれを見せる（行 B9 の問い 25）。`Field` に包まれていない欄は、自分の options の `Required` だけを読み、欄のノードに Invalid だけを付ける（文はアプリが `Problem` から読む。決定（[行 B9 の設計の PR #1212 の問い 15](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)）。§13.1「文字の入力の組」の「`Field` の無い部品の誤り」）。範囲の欄の `EndBeforeStart` は、終わりの欄の誤りとして渡す。`Problem` のシグナルは、`Field` があっても無くても部品が書く（§13.1「文字の入力の組」の「フォームの枠」）
  - 4 桁の年の文の作り方（決定（PR #1003 の問い 23））: 今の書式は 4 桁の年を書けない。`DateFormatter` は `y` の欄を、パターンの欄の文字の数を最小の桁として書く（`src/XylemUI.Core/Localization/DateFormatter.cs` 585〜587 行目の `WriteNumber(ref writer, clock.Year, length)`）。`"yMd"` のパターンは `y` が 1 つなので（§4.11「年の読み方」）、26 年は「26」になり、`en` の 26 年 11 月 14 日は「11/14/26」である。行 LC3 の日付の差し込みは 41 のスケルトンだけを受け、任意のパターン（Flutter の `isCustomDateFormat`）はエラーにする（§4.11「日付の書式」）。そこで、行 LC2 の `DateFormatter` に `WithMinimumYearDigits(int digits)` を足す（§4.11 の `DateFormatter` の型）。返す書式は、もとの書式と同じパターンと表を持ち、`y` の欄だけを少なくとも `digits` 桁で書く。足りない桁はロケールの 0 の数字で埋める（数の欄は、ほかの欄もロケールの 0 から書く。同じファイルの 844〜847 行目）。UTS #35 第 4 部の欄の表で、`yyyy` が 2 年を「0002」と書くのと同じ桁の埋め方である（この直しの書き手は表を読み直していない）。解析は変わらず、数字をあるだけ読む
  - 部品は、作る時（とロケールが変わった時）に `"yMd"` の書式から 4 桁の書式を作り、誤りが変わった時だけ、読めた日と `Min`・`Max` をその書式で書く。フレームの経路では作らない。行 LC4 の範囲の外の文は、日付の差し込みでなく、部品が書いた 3 つの文字（日、最小、最大）の `string` の差し込みにする。日付の並び・区切り・数字はロケールの `"yMd"` のとおりで、`ja` は「0026/11/14 は範囲（1926/11/29〜2126/11/29）の外です」、`en` の日付は「11/14/0026」の並びになる。文の言い回しと範囲の両端のつなぎ方は、行 LC4 の訳が決める
  - 採らない案（同じ問い 23。`docs/design-decisions.md`「日付と時刻の部品（行 B12）」）: スケルトン `"yyyyMd"` を受ける形（Flutter の 41 個の外になり、行 LC3 の差し込みが受ける名前と、表の生成器の規則が変わる）。部品が年だけを別の文字で書く形（日付の中の年の位置と区切りが、ロケールのパターンと合わない）
  - 決定（PR #1003 の問い 12）: 範囲の欄（CalendarDatePicker の範囲と `DateTimeRangeField`）の「終わりが始まりより前」を、5 つ目の種類 `EndBeforeStart` にする。1 巡目は日付と時刻の範囲でこれを Invalid と決めたが、4 つの種類のどれにも当たらない。Flutter も範囲の誤りを別の文（`invalidDateRangeLabel`）にする
- **欄の見本（決定（PR #1003 の問い 13））:** 空の欄に見せる書式の見本（「yyyy/mm/dd」の類）は、CLDR の `"yMd"` のパターンから組み立て、並びと区切りをロケールのとおりにする。年・月・日の字は行 LC4 の文言にする。Flutter の `dateHelpText` は訳の値の 1 つの文で、WinUI の DatePicker は欄の名前（年・月・日）を見せる。CLDR の `dateFields` は行 LC2 に入っていないので使わない
- **範囲の画面（決定（PR #1003 の問い 14））:** 並べる月の数は `CalendarOptions.MonthCount`（既定 1、1〜3）で選ぶ。閉じた欄は、文字を打てるように始まりと終わりの 2 つの欄にする（Flutter の範囲の文字の入力と同じ）。行 LC2 の期間の書式（§4.11「期間の書式」）は、`AllowTextInput = false` の時の読むだけの表示に使う
- **a11y（決定（PR #1003 の問い 26））:** 使う役と状態は、どれも §4.4.1 にある（行 AX1 で入った Dialog・Button・Edit・Grid と、Selected・Expandable・Expanded）。足すものは無い
  - 欄は今の文字の欄（役 Edit）で、行 B9 のフォームの枠から labelled-by・described-by と、自分が `ReportProblem` で渡した誤りの Invalid と error-message を受ける（上の「誤り」の「行 B9 の `Field` との結び方」）。`Field` が無い時は、部品が欄に Invalid だけを付ける（決定（[行 B9 の設計の PR #1212 の問い 15](https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046)））。`AllowTextInput = false` の欄は `ReadOnly` の Edit にし、押下でも開く
  - 開くボタンは役 Button で、名前は行 LC4 の「カレンダーを開く」（下の「文言」）。開閉は Expandable と Expanded で出す。ボタンがポップアップのアンカーなら、疑似状態 `Open` から出る（§4.4.1「開閉できるアンカー」）。アンカーを欄と開くボタンの並びにする時は、部品がボタンに `SemanticsStates.Expandable` と `Expanded` を書き、`OnExpand`・`OnCollapse` で開閉を受ける
  - ポップアップの根は役 Dialog で、名前は行 LC4 の「日付を選ぶ」（Flutter の `datePickerHelpText` と同じ意味）である。`Modal` は付けない。§7.3 のモーダルでないポップアップで、外の押下で閉じ、フォーカスを移せば後ろの部品も使えるので、Modal と書くと、支援技術に後ろが使えないと伝えることになる。外の押下はポップアップを閉じるだけで、後ろの部品には届かない（`ConsumeOutsidePress`。Select・Flyout と同じで、Avalonia 12.1.4 の `Popup` も既定で届かない、`Popup.cs` 101〜102 行目。決定（PR の問い 5））。APG の「Date Picker Dialog」はダイアログをモーダルにする点が違う
  - 中の前と次のボタンと見出しのボタンは役 Button で、名前は行 LC4 の「前の月」「次の月」「年を選ぶ」の類（表示ごと）である。格子は上の Calendar の a11y のまま

- **実装の 2 つ目で決めた細部（決定（問い 1〜8、2026-12-11、オーナーが推奨のとおりに決定、[Issue #1002 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7621638678)））:** 設計が名前と形を決めていなかった所を、次のようにした
  - 欄は Primitives の `TextField`（役 Edit）で、Enter（`OnSubmit`）、フォーカスが欄の外へ移った時（開いたポップアップの中へ移った時は除く。開く前に読んである。作者の判断、PR #1359。読み直すと、始まりだけを読んで開いた範囲の空の終わりの欄が Invalid になる）、ポップアップを開く前に読む（Avalonia 12.1.4 の `TogglePopUp` も開く前に読む、`CalendarDatePicker.cs` 685〜698 行目）。読めた日は `"yMd"` で書き直す。読めない時と範囲の外・使えない日は、文字をそのまま残し、値を変えず、`Problem` に書き、欄に `SemanticsStates.Invalid` を付ける（問い 1）。`Required` なら欄に `SemanticsStates.Required` を付ける
  - 誤りの文（`Message` と行 LC4 の 5 つの文）は、見せる所が行 B9 のフォームの枠なので、その枠につなぐ PR で入れる（問い 2）。誤りの文だけが使う 4 桁の年の書式 `WithMinimumYearDigits` も、その PR で入れる（入れた。下の「行 B9 とつなぐ PR で決めた細部」）
  - 範囲の欄は 2 つで、名前は Flutter の `dateRangeStartLabel`・`dateRangeEndLabel`（問い 3）。2 つは一緒に読み、片方だけ空なら `Unreadable`、両方空なら値を `null` にする（問い 4。Flutter の `date_picker.dart` 3392〜3399 行目）。欄の間を移っても読まない。打った範囲に使えない日があれば、最初の使えない日で `DisabledDay` にする
  - 開くボタンはフォーカスを取らず（Avalonia の `CalendarDatePicker.xaml` 126 行目の `Focusable="False"`。問い 6）、Tab で止まらない（決定（問い 6 の問い直し、2026-12-11、[Issue #1002 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7621871975)））。APG の「Date Picker Dialog」（2026-12-11 に読んだ）は、開くのを「Choose Date」のボタンの Space・Enter だけにし、文字の欄から開くキーを書かない。そのボタンは HTML の button 要素で Tab で止まると読める（そう書いた文は無い）。選んだ後にボタンの名前を「Change Date, 日付」に替える。XylemUI は、別のボタンを持たない WinUI（microsoft-ui-xaml 3f2cbed の `dxaml/xcp/dxaml/themes/generic.xaml` 14975 行目の欄 `DateText` と 14983 行目の字形 `CalendarGlyph` は、1 つのコントロールの中の飾りで、止まる所は 1 つ）と、ボタンをフォーカスさせない Avalonia（`CalendarDatePicker.xaml` 126 行目）に合わせ、欄の Alt+Down・F4 と支援技術の Expand で開く。Tab の止まりは欄の 1 つで、欄の値は Edit が読まれるので、ボタンの名前は替えない。支援技術には `Expandable` と `Expanded` の役 Button で、`OnExpand`・`OnCollapse` で開閉する。ポップアップのアンカーは欄とボタンの並びで、ポップアップは外の押下を受け止める（`ConsumeOutsidePress`。Select・Flyout と同じ。問い 5）
  - 欄の Alt+Down・Alt+Up・F4 とポップアップの中の同じキーは Select の `select::Toggle`、ポップアップの端の Tab と Shift+Tab は `select::CloseAndFocusNext`・`CloseAndFocusPrevious` で、文脈は `PrimitiveKeyBindings.DatePickerContext`（`"DatePicker"`）と `DatePickerPopupContext`（`"DatePickerPopup"`）である（問い 8）。格子の後の Tab は閉じて欄の後ろへ、見出しの最初のボタンの前の Shift+Tab は閉じて欄へ移る
  - 開く時に、フォーカスが欄に無ければ先に欄へ移す。ポップアップは閉じる時に開いた時のフォーカスへ戻すので、ボタンの押下で開いても、Esc と選んで閉じた時に欄へ戻る
  - 欄の見本は、`DateFormatter` の内部の `Items`（パターンの欄と字）に、自前の文言 `dateFieldYearHint`・`dateFieldMonthHint`・`dateFieldDayHint`（英語と日本語は `yyyy`・`mm`・`dd`。Flutter の `ja` の `dateHelpText` も `yyyy/mm/dd`）を入れて作る。ロケールが変わると見本を書き直す。欄は作り直さず、行 B9 の `Field` が関係を付けたノードのまま残る（行 B9 とつなぐ PR で、作り直す形から改めた）
  - テーマ（`Fluent.CalendarDatePicker` と `PickerStyle`）は、行 B9 の実装の 7 つ目（Fluent の Input と Field）の後の PR で入れる（下の「行 B9 とつなぐ PR で決めた細部」の問い 1）

**DatePicker と TimePicker（回る列）:**

- **列（1 巡目でオーナーが決定し、PR #1003 の問い 0 で直した）:** ポップアップの中の回る列にする（13 巡目。列は `VirtualFor` と `VirtualListState.ScrollToIndex` で作る）。月・日・時・分・秒の列は端で回り（ループ）、年と午前午後の列は回らない。年の列は `Min` と `Max` の範囲の年だけを並べるので、回すと 2126 年の次が 1926 年になる。午前午後の列は 2 つの行しか無く、回すと上と下に同じ 2 つの名前が繰り返して並び、列を見ても端が分からない。午前午後を回さないのは、1 巡目の「年のほかはループ」を直したものである。Avalonia は列ごとの `ShouldLoop`（`DateTimePickerPanel.cs` 48〜49・113〜117 行目）を持ち、テーマの XAML で列ごとに立てる。Avalonia 12.1.4 の `src/Avalonia.Themes.Fluent/Controls/DatePicker.xaml` では月（180 行目）と日（191 行目）が `ShouldLoop="True"`、年（202 行目）が `False` で、`TimePicker.xaml` では時（221 行目）・分（233 行目）・秒（245 行目）が `True`、午前午後（257 行目）が `False` である。Avalonia の年の列も `MinYear`〜`MaxYear` の年だけを並べ、その既定は今日の年の ±100 年なので（下の「使える範囲」）、年を回さない理由は XylemUI と同じ向きである。WinUI の文書（手引き「Date picker」「Time picker」）は列が回るかを書いていないが、ソースは年の列（microsoft-ui-xaml の `dxaml/phone/lib/DatePickerFlyoutPresenter_Partial.cpp` 351 行目）と午前午後の列（`TimePickerFlyoutPresenter_Partial.cpp` 310 行目）に `put_ShouldLoop(false)` を書き、分の列は刻みが 0 の時だけ回さない（同じファイルの 1577 行目）。ほかの列は `ShouldLoop` を書かず、その既定値は読んでいない
  - 区切られた欄の午前午後の区切り（下の「キーと文字」）は、上下キーで 2 つを入れ替える
  - 決定（PR #1003 の問い 0）: 日の列は、いつも 1〜31 の 31 行で回す。存在しない日（2 月 30 日）は、確定のボタンを Disabled にする（下の「使える範囲」）。月と年の列を動かしても、日の列の長さを変えない
  - 確定と取り消しのボタンを持つ（WinUI と Avalonia。WinUI は microsoft-ui-xaml の `controls/dev/CommonStyles/DatePicker_themeresources.xaml` 305〜306 行目と `TimePicker_themeresources.xaml` 306〜307 行目の `AcceptButton` と `DismissButton`、Avalonia は `DatePickerPresenter.cs` 109〜113 行目の `_acceptButton` と `_dismissButton`）。列の順は、CLDR の `"yMd"` と `"jm"` のパターンの欄の順で決める（`ko` では午前午後が時の前に来る）。Avalonia は .NET の `ShortDatePattern` の中の `m`・`y`・`d` の位置で決める（`DatePicker.cs` 328〜376 行目）。ループの作り方は、スパイク S2 で決める。Avalonia は、ループする列に項目の 100 倍の高さを取り、その 50 周目から始める（`DateTimePickerPanel.cs` 442・446 行目）
- **列の書式:** 書式は行 LC2 のスケルトンで書き、.NET の書式の文字列は使わない（13 巡目）。日の列は `"d"`、年の列は `"y"` で、月の列は `MonthSkeleton` で選ぶ
  - 決定（PR #1003 の問い 15）: 1 巡目の「列の書式は 41 個のスケルトンから選ぶ引数にする」を、月の列だけの引数と読む。41 個のうち日だけの欄を持つのは `"d"`、年だけの欄を持つのは `"y"` だけなので、日と年の列に引数を置いても選べるものが無い。WinUI の `DayFormat` のように曜日を足す形（「5 (水)」）は、41 個のスケルトンに無い
- **キー（決定（PR #1003 の問い 16））:** 列の中で上下キーは 1 つ、PageUp・PageDown は 4 つ動かす（Avalonia の `DateTimePickerPanel.cs` 365〜387 行目）。Home・End は最初と最後の項目へ動かす（下の「実装の 4 つ目で決めた細部」の P7）。ループしない列は端で止まる。左右キーと Tab で列を移る。Enter で確定し、Esc で取り消して閉じる（Avalonia の `DatePickerPresenter.cs` 342〜366 行目。Avalonia の Tab はポップアップの中の次のものへ移る）
- **開閉（決定（PR #1003 の問い 16））:** 開くのは、欄の押下、Enter・Space（DatePicker）、Alt＋Down と F4 である。閉じるのは、確定、取り消し、Esc、外の押下、フォーカスが外へ移った時、ほかのポップアップかモーダルのダイアログが開いた時で、確定のほかは値を変えない。確定と取り消しと Esc は欄にフォーカスを戻す。開くと、今の値の行（値が無ければ今日か今の時刻）を列の真ん中に置き、最初の列にフォーカスする
- **使える範囲:** DatePicker の `Min`・`Max` は Calendar と同じ既定（今日の ±100 年）で、年の列はその範囲の年だけを並べる（WinUI の手引き「Date picker」は "By default, `MinYear` is set to 100 years prior to the current date and `MaxYear` is set to 100 years past the current date." と書く。Avalonia の `MaxYear`・`MinYear` は、プロパティの既定が `DateTimeOffset.MaxValue` と `MinValue` だが（`DatePicker.cs` 45〜46・51〜52 行目）、コンストラクターが今日の年の 100 年前の 1 月 1 日と 100 年後の 12 月 31 日を入れる（同じファイルの 116〜118 行目）。Avalonia は年の単位で、XylemUI は今日の日付から数える）。月と日の列の組み合わせで範囲の外になった日と存在しない日（2 月 30 日）は、確定の時に範囲の端か月末に寄せず、確定のボタンを Disabled にする（決定（PR #1003 の問い 16））。WinUI と Avalonia のふるまいは読んでいない
- **TimePicker（1 巡目でオーナーが決定）:** 時刻だけの区切られた欄（下の「区切られた欄」）を持ち、打てて、回る列のポップアップも開ける。引数は分の刻み（`MinuteIncrement`）、秒の有無（`ShowSeconds`）、12 時間か 24 時間か（`Use24HourFormat`。`null` は `Localization.Use24HourFormat` と §4.11「12 時間か 24 時間か」の規則）である。分の刻みが 1〜59 の外なら、Avalonia と同じく `ArgumentOutOfRangeException` を投げる（`TimePicker.cs` 115〜118 行目）。時の列は、12 時間なら 1〜12、24 時間なら 0〜23 である（Avalonia の `TimePickerPresenter.cs` 284〜286 行目）。決定（PR #1003 の問い 16）: 分の列は刻みの倍数だけを並べ、欄に打った分は刻みに丸めない（13 巡目の「丸めない」に合わせる）。WinUI は秒を持たず（テンプレートの欄は時・分・午前午後の 3 つ、`TimePicker_themeresources.xaml` 242・246・250 行目。手引き「Time picker」の原稿 `time-picker.md` 93 行目の例は `SelectedTime` の秒に "Seconds are ignored." と書く）、Avalonia は `UseSeconds` で持つ（`TimePicker.cs` 70 行目）
- **a11y（決定（PR #1003 の問い 26））:** 使う役と状態は、どれも §4.4.1 にある（Dialog・Button・ListBox・ListBoxItem と、Selected・Expandable・Expanded）
  - DatePicker の欄は、押すと開くボタン（役 Button）である。名前は行 B9 のフォームの枠のラベル（labelled-by）で、ラベルが無ければ中身の値の文字のたたみである。値の文字は `AccessibilityInfo.Value` にも書く。役 Button の節の値を Narrator と NVDA がどう読むかは、スパイク S4 で確かめる。開閉は、欄がポップアップのアンカーなので、疑似状態 `Open` から Expandable と Expanded で出る
  - TimePicker の欄は、下の「区切られた欄」の a11y（スパイク S3 で決める形）に、開閉の Expandable と Expanded を足したものである。アンカーでない節に付ける時は、部品が `SemanticsStates.Expandable`・`Expanded` を書き、`OnExpand`・`OnCollapse` で開閉を受ける
  - ポップアップの根は役 Dialog で、名前は行 LC4 の「日付を選ぶ」と「時刻を選ぶ」（Flutter の `datePickerHelpText`・`timePickerDialHelpText` と同じ意味）である。`Modal` は付けない（上の CalendarDatePicker の a11y と同じ理由）
  - 列は役 ListBox で、名前は行 LC4 の列の名前（年・月・日・時・分・秒・午前午後。下の「文言」）である。行は ListBoxItem で、どの行も `Selectable` を持ち（§4.4.1「選択できる状態」）、真ん中の位置の 1 行だけに `Selected` を付け、選んだ見た目もその行だけに出す。項目の少ない回る列（分の刻み 30 の 00 と 30 など）では、見えている行に同じ値が何度も出るが、選ばれる行はいつも 1 つである（決定（PR #1296 のレビューの B1、2026-12-12、オーナーが推奨のとおりに決定、[PR #1296 のコメント 7652402170](https://github.com/YUKIKEDA/XylemUI/pull/1296#issuecomment-7652402170)）。WinUI の列も真ん中の位置の行だけを選ぶ（3f2cbed9 の `dxaml/phone/lib/LoopingSelector_Partial.cpp` 1995〜2008 行目）。Avalonia 12.1.4 は値で比べ、同じ値の行をすべて選ぶ（`DateTimePickerPanel.cs` 515 行目））。列は `VirtualFor` で作るので、仮想化した並びの既定の役 List と ListItem（§4.4.1「部品の既定の役」）を、部品が `.Accessible` の役で ListBox と ListBoxItem に替える。UIA の SelectionItem は List の子に付かないためである（§4.4.1「選択」）。行の `PositionInSet` と列の `SizeOfSet` は、ループする列でも 1 周の中の位置と項目の数（月なら 1〜12 と 12）を部品が書き、100 周の高さの中の番号（上の「列」）を出さない
  - 確定と取り消しのボタンは役 Button で、名前は行 LC4 の「確定」「取り消し」（Flutter の `okButtonLabel`・`cancelButtonLabel`。この 2 つは行 B7 が足し、この行は使うだけである）である。確定のボタンは、範囲の外か存在しない日の組み合わせで Disabled になる（上の「使える範囲」）
  - 採らない案: 列を役 SpinButton にする形。SpinButton は UIA の RangeValue（数の値）を持つ役で（§4.4.1 の役の表）、月の名前の列の値が数として出る。ListBox なら、行の名前（「11 月」）がそのまま読まれ、Select の一覧と同じ役になる
- **実装の 4 つ目で決めた細部（スパイク S2 の答えと問い 3〜6。2026-12-12、オーナーが推奨のとおりに決定、[Issue #1002 のコメント 7646496854](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7646496854) と [7646513026](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7646513026)）:**
  - 列は Core の回る一覧（§3.4「回る一覧」、`VirtualOptions.Loop`）で作る（S2 の問い 1）。行 B14 で、見える行とその前後だけを作って使い回す形にし、a11y の木に載せるのは作った行だけにする（2026-12-23 にオーナーが決定、[Issue #1662](https://github.com/YUKIKEDA/XylemUI/issues/1662)）。提案（オーナーの確認待ち）: 前後に持つ行は 1 行ずつにする（ほかの提案と一緒に §3.4「行を使い回す列」）。a11y の差分の割り当て（Issue #1124）は別の PR で直し、列のスクロールの割り当て 0 は a11y の木ありで測る（S2 の問い 2）
  - DatePicker の欄は、見せる列（日・月・年）を列の順に、列ごとの書式で別々の文字として見せる。値が無い時は列の名前（行 LC4 の `dateTimeDayLabel`・`dateTimeMonthLabel`・`dateTimeYearLabel`）を見せる（問い 3。Avalonia の `DatePicker.cs` 382〜402 行目）。欄の値の文字（`AccessibilityInfo.Value`）は、見せる文字を空白でつないだものである
  - 行の高さは最初の行で測って固定し、列は 7 行ぶんの高さを持つ（問い 4）。7 は作者が選んだ数で、テーマの PR で WinUI の寸法を読んで合わせる。テーマの PR で 9 行にした（下の「テーマの PR で決めた細部（DatePicker と TimePicker）」の問い 3）。Primitives だけの既定は 7 のままである
  - ホイールは 1 刻み（Windows の 1 行ぶん以上の量）で 1 行動かし、タッチパッドの小さな量は行の長さまで足してから動かす。行の押下はその行を真ん中に置いて値にし、タッチのドラッグとフリングは止まった所で真ん中の行に合わせる（問い 5）
  - 誤りの文と行 B9 の `Field` とのつなぎ、テーマは、実装の 2 つ目と 3 つ目と同じく後の PR で入れる（問い 6）。テーマと、開いた DatePicker と TimePicker の golden は、CalendarDatePicker と区切られた欄のテーマと同じ、行 B9 の実装の 7 つ目の後の PR で入れる（[PR #1296 のレビュー](https://github.com/YUKIKEDA/XylemUI/pull/1296#issuecomment-7652391014)の B8）。CalendarDatePicker と区切られた欄のテーマとは別の、その次の PR にする（決定、2026-12-21、[Issue #1002 のコメント 7909368822](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7909368822)。下の「テーマの PR で決めた細部」の問い 1）
  - 決定（P2、2026-12-12、オーナーが推奨のとおりに決定、[Issue #1002 のコメント 7648426740](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7648426740)）: 真ん中の行が列の値である。キーは列を 1 行か 4 行動かし、値はスクロールの位置から決まる。行ごとに `Item` の見た目を選ばれた形とそうでない形の 2 つ作り、片方だけを見せる。行の 2 つの a11y の情報も項目ごとに 1 度だけ作るので、値が変わるスクロールも割り当てない
  - 決定（P3、同じコメント）: 年と午前午後の列も、回る一覧と同じ形（`ViewportRows`）で作り、両端に 3 行ぶんの余白を持つ。行を 1 度だけ作ることは、行 B14 で、見える行を使い回す形に替えた（§3.4「行を使い回す列」）
  - 決定（P4、同じコメント）: `ShowDay` などで隠した列の値は、開いた時の日付（値か今日）のものを使う。隠した日が月に無い時は月末にする（Avalonia の `DatePickerPresenter.cs` 541〜543 行目）
  - 決定（P5、同じコメント）: 刻みの倍数でない分（欄に打った 10:07 と刻み 15）は、開いた時にその前の倍数（00）の行を真ん中に置く
  - 決定（P6、同じコメント）: ポップアップの中の Alt＋Up・Alt＋Down・F4 は、CalendarDatePicker と同じく、値を変えずに閉じる。Tab はポップアップの中の次のもの（列、確定、取り消し）へ移り、取り消しの後の Tab は閉じて欄の後ろへ、最初の列の前の Shift+Tab は閉じて欄へ移る。キーは CalendarDatePicker と同じ `select::CloseAndFocusNext`・`CloseAndFocusPrevious` で、文脈は DatePicker の欄が `PrimitiveKeyBindings.PickerFieldContext`（`"PickerField"`、Enter と Space も開く）、TimePicker の区切りの欄が CalendarDatePicker と同じ `DatePickerContext`、列が `PickerColumnContext`（`"PickerColumn"`）、ポップアップが `PickerPopupContext`（`"PickerPopup"`）である
  - 決定（P7、同じコメント）: 列の Home と End は、回らない列（年と午前午後）では最初と最後の行へ、回る列では最初と最後の項目（1 日と 31 日、1 月と 12 月、0 時と 23 時など）へ、今いる周の中で動く。WinUI の列も Home と End で端の項目へ動く（3f2cbed の `dxaml/phone/lib/LoopingSelector_Partial.cpp` 562〜567・637〜656 行目）。Avalonia の列には無い（12.1.4 の `DateTimePickerPanel.cs` 365〜387 行目）。キーは `menu::SelectFirst`・`menu::SelectLast` で、文脈は `PickerColumnContext` である

**区切られた欄（`DateTimeField`、その範囲、TimePicker の欄）:**

- **形（13 巡目）:** 行 LC2 のつなぐ書式（`DateFormatter.FromSkeletons`、`"yMd"` と `"jm"`、秒は `"jms"`）の欄ごとに区切りを作る（Qt の `QDateTimeEdit`、Windows Forms の `DateTimePicker`）。区切りの間の文字（区切りの字、空白、「年」の字）は、パターンの文字そのものを見せる。区切りの間の文字はそれぞれ 1 つの葉なので、その終わりの空白（U+0020）は行末の空白になり、幅に入らずにぶら下がる（§4.1「折り返し」）。そのため、葉に置く時だけ空白を U+00A0（UAX #14 の GL で、改行の候補にならず、ぶら下がらない）に替え、同じ幅の空白として描く。替えないと、en の `, ` は `,` に、fr の日付と時刻の間の空白は幅 0 に詰まった（Issue #1538。直し方は、Core の §4.1 を変えて 1 行の葉の行末の空白を数える案 B と比べ、2026-12-21 にオーナーが推奨の案 A に決定、[PR #1544 のコメント 7912458058](https://github.com/YUKIKEDA/XylemUI/pull/1544#issuecomment-7912458058)。`docs/design-decisions.md`「日付と時刻の部品（行 B12）」）
- **a11y（スパイクの後で決めることは、1 巡目でオーナーが決定）:** §4.4.1 の役の表は DateInput・TimeInput・DateTimeInput を「子なし」の役にした（UIA の Edit で、Value と SetValue を持つ）。13 巡目は区切りごとに役 SpinButton を持つと決めた。この 2 つは両立しない。どちらにするかは、スパイク S3 で Narrator と NVDA の読み上げを確かめてから決める。比べる形は、(a) 欄全体を Group にして区切りを SpinButton の子にする、(b) 欄全体を DateTimeInput 1 つにして区切りを a11y に出さない、(c) §4.4.1 を直して DateInput の役に SpinButton の子を持たせる、の 3 つである。AccessKit は DateInput 系を UIA の Edit（`adapters/windows/src/node.rs` 79〜91 行目）に、SpinButton を Spinner（192 行目）に出す。決めた形は §4.4.1 の表と、この節に書く
  - 決定（スパイク S3 の後、2026-12-12、オーナーが推奨のとおりに決定、[Issue #1002 のコメント 7643323527](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7643323527)）: (a) にする。欄全体は役 Group で、`Required` と誤りの Invalid を持ち、範囲の 2 つの欄は `dateRangeStartLabel`・`dateRangeEndLabel` の名前を持つ。区切りは役 SpinButton で、名前は区切りの名前の文言（下の「実装の 3 つ目で決めた細部」）、値は区切りの文字（空なら見本の `yyyy`・`--` の類）、`Range` は区切りの数とその最小と最大（空なら最小。評価の部品が値の無い時に 0 を出すのと同じ）である。値と範囲は、Slider のつまみと同じく Core の内部の `IAccessibilityRange` で、a11y の木が節を書く時に読む。キーは区切りのノードに印を付けるだけなので、支援技術が読んでいない間は割り当てない（作者の提案）。支援技術の Increment と Decrement は、上下キーと同じく区切りを 1 つ動かす。§4.4.1 の DateInput 系の役は使わず、表は変えない。(b) は欄全体の値だけを読み、今どの区切りにいるかが分からない（Qt 6.10.3 の `QDateTimeEdit` は 1 つの SpinBox の節、`rangecontrols.cpp` 38〜39・79〜83 行目。WinForms v10.0.0 の `DateTimePicker` は 1 つの ComboBox の節、`DateTimePicker.DateTimePickerAccessibleObject.cs` 46〜51・72 行目）。(c) は §4.4.1 の「子なし」を変える必要がある
- **キーと文字（決定（PR #1003 の問い 17））:** Windows Forms と同じく、左右キーで区切りを移り、Tab は欄を出る。区切りは行 B1 の印で Tab では止まらず、欄全体が 1 回だけ止まる。Tab で欄に入る区切りは、区切られた欄を出す 3 つ目の PR でオーナーに問い（PR #1014 のレビュー）、Tab なら最初、Shift+Tab なら最後の区切りと決めた（下の「実装の 3 つ目で決めた細部」の問い 3）。上下キーで区切りの値を 1 つ増減し、端で回る（月・日・時・分・秒・午前午後。年は回らない）。数字を打つと区切りに入り、区切りの桁が埋まるか、次の数字がその区切りに入らなくなった時に次の区切りへ移る。Backspace と Delete は区切りを空にする。空の区切りは許し、どれかが空の欄は `Unreadable`、全部が空の欄は空（`Required` の時は `Empty`）にする。午前午後の区切りは、`DateNames.DayPeriod` の名前の最初の文字（`en` の `a`・`p`）でも選べる。値は、どの区切りかが変わった時でなく、Enter とフォーカスが欄を離れた時に確定する（CalendarDatePicker と同じ）。Qt 6.10.3 の `QDateTimeEdit` は形が違う。Tab と Shift+Tab で区切りを移り、最初と最後の区切りの先でだけ欄を出る（`qdatetimeedit.cpp` 1238〜1267 行目の `keyPressEvent` と 1366〜1382 行目の `focusNextPrevChild`）。左右キーは Ctrl を押した時だけ区切りを移り、押さなければ文字の中のカーソルを動かす（1224〜1236 行目）
- **文字の解析の使い所（決定（PR #1003 の問い 28））:** 区切られた欄は、打鍵を区切りごとに受け、文字の解析を通さない。行 LC2 の日時の文字の解析（`TryParse(DateTime)`、§4.11「日時の文字の解析」）は、欄全体の文字を受ける 2 つの道で使う。貼り付け（Ctrl+V）の文字と、a11y の SetValue の文字（スパイク S3 で、欄全体を Edit の DateTimeInput にする (b) か (c) に決めた時。§4.4.1 の役の表は DateInput 系に SetValue を持たせる）である。`DateTimeField` は `TryParse(DateTime)`、TimePicker の欄は `"jm"` の書式の時刻の解析を使う。時刻だけの解析は行 LC2 に無いので、`DateFormatter` に `TryParse(ReadOnlySpan<char>, out TimeOnly)`（`"jm"` と `"jms"` の書式だけ。ほかは `InvalidOperationException`、確保しない）を足す。`DateOnly` と `DateTime` の解析と同じ厳しい読み方である。TimePicker の欄で貼り付けと SetValue を受けない形は採らない（欄全体の文字を受ける道が `DateTimeField` と TimePicker で違うことになる）。読めない文字は欄を変えずに `Unreadable` にする
- **IME（決定（PR #1003 の問い 18））:** 欄を IME の相手（TextField）にしない。IME が on の時の全角の数字のキーも、数字として受ける（行 LC2 の解析も全角の数字を読む、§4.11「短い日付の解析」）。TSF の入力の種類を数字にした時のふるまいを、スパイク S5 で確かめる
- **日付と時刻の範囲（1 巡目でオーナーが決定）:** `DateTimeRangeField` は、始まりと終わりの 2 つの区切られた欄を並べる。終わりが始まりより前なら、終わりの欄を Invalid にする（上の `EndBeforeStart`、PR #1003 の問い 12）。入れ替えはしない
- **範囲（決定（PR #1003 の問い 31））:** `DateTimeFieldOptions.Min`・`Max` は日付の範囲（`DateOnly?`、既定は Calendar と同じ今日の ±100 年）で、時刻の下限と上限は持たない。範囲の外の誤りは、`y` が 1 つの読み方で年を読み違えたことを伝えるためのもので（§4.11「年の読み方」）、日付で足りる。時刻の範囲（営業時間など）は、アプリの検証として行 B9 のフォームの枠の誤りで出す。`DateTime?` の範囲は採らない（`DateInputProblem` に読めた日時の欄が要る）。比べた 2 つは日時の範囲を持つ。Qt 6.10.3 の `QDateTimeEdit::minimumDateTime`・`maximumDateTime` は `QDateTime` で、日付と時刻の部分が `minimumDate`・`minimumTime` に分かれて入る（`qdatetimeedit.cpp` 342〜350 行目）。Windows Forms の `DateTimePicker.MinDate`・`MaxDate` は `DateTime` で、"Gets or sets the minimum date and time that can be selected in the control." と書く（dotnet-api-docs の `DateTimePicker.xml` の `MinDate` は 1734・1756 行目、`MaxDate` は 1595・1617 行目）
- **ポップアップ（決定（PR #1003 の問い 19））:** `DateTimeField` はポップアップを開かない。カレンダーと時刻の列で選ばせたいアプリは、CalendarDatePicker と TimePicker を並べる。比べた 2 つはカレンダーを開ける。Windows Forms の `DateTimePicker` は、下向きの矢印を押すとカレンダーを開き（`DateTimePicker.xml` 66 行目の "a calendar that appears when you click the down-arrow next to the list"）、`ShowUpDown` を true にすると開かずに上下のボタンで区切りを変える（70 行目）。Qt の `QDateTimeEdit` は `calendarPopup` を立てると矢印のボタンでカレンダーを開く（`qdatetimeedit.cpp` 973〜981 行目）
- **実装の 3 つ目で決めた細部（決定（問い 3〜12、2026-12-12、オーナーが推奨のとおりに決定、[Issue #1002 のコメント 7642719853](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7642719853)））:** 設計が決めていなかった所を、次のようにした
  - Tab で欄に入る区切りは、Tab なら最初、Shift+Tab なら最後である（問い 3）。Qt 6.10.3 の `QDateTimeEdit::focusInEvent`（`qdatetimeedit.cpp` 1312〜1358 行目）も、Backtab で最後の区切りを選び、マウスでは区切りを変えない。作り方は、フォーカスが欄の外にある間は最初と最後の区切りを `.TabStop(true)` にし、中にある間はフォーカスのある区切りだけを `.TabStop(true)` にする
  - 午前午後の区切りは、午前と午後の名前が初めて違う位置の文字を、大文字と小文字を区別せずに受ける（問い 4）。`jm` に `a` を持つ CLDR 49 の 165 ロケールのうち 11（ak、ko、ko-KP、ms、ms-BN、ms-SG、ps-PK、so、so-DJ、so-ET、tr-CY）は、最初の文字が同じである。片方がもう片方の頭と同じ時（ak の AN と ANW）は、最初の文字で短い方を選ぶ
  - `ShowSeconds` の欄の貼り付けは秒まで読む（問い 5）。`DateFormatter` は `"yMd"` と `"jms"` をつないだ書式も解析する（§4.11 の `DateFormatter` の型）
  - `DateTimeRangeField` は、Enter と、フォーカスが 2 つの欄の外へ出た時に 2 つを一緒に読む（問い 6。CalendarDatePicker の範囲と同じ）。片方だけ空なら `Unreadable`、終わりが始まりより前なら終わりの欄に `EndBeforeStart` を付け、誤りのある間はどちらのシグナルも書かない
  - 空の区切りは、日付の区切りが行 LC4 の見本の文言（`dateFieldYearHint` など）、時刻と午前午後の区切りが `--` を見せる（問い 7）
  - 空の区切りの上下キーは、窓の時計の今の日時のその欄から始める（問い 8）
  - 日の区切りの上下キーは、月（2 月は年も）が埋まっていればその月の日数で回り、月が空なら 31、2 月で年が空なら 29 で回る。月を変えてその月に無い日になっても丸めず、確定の時に `Unreadable` にする（問い 9）。打つ時は月によらず 31 まで受ける
  - 誤りの文と行 B9 の `Field` とのつなぎ、テーマ（`Fluent.DateTimeField`）は、CalendarDatePicker と同じく後の PR で入れる（問い 10。上の「実装の 2 つ目で決めた細部」）。誤りの文とつなぎは行 B9 とつなぐ PR で入れ、テーマは行 B9 の実装の 7 つ目の後に入れる（下の「行 B9 とつなぐ PR で決めた細部」）。区切りの名前の文言はここから外し、3 つ目の PR に入れる（下の問い 13）
  - Ctrl+C と Ctrl+Insert は、すべての区切りが埋まって値になる時、欄の書式の文字をコピーする（問い 11）
  - キーは新しい公開の動作の型を足さず、文字の欄とスライダーの動作を文脈 `PrimitiveKeyBindings.DateTimeFieldContext`（`"DateTimeField"`）で使う（問い 12）。左右は `text::MoveLeft`・`MoveRight`、上下は `slider::Increase`・`Decrease`、Backspace と Delete は `text::DeleteBackward`・`DeleteForward`、Enter は `text::Submit`、Ctrl+V と Shift+Insert は `text::Paste`、Ctrl+C と Ctrl+Insert は `text::Copy` である
  - 決定（問い 15・16、2026-12-12、オーナーが推奨のとおりに決定、[PR #1240 のコメント 7646996674](https://github.com/YUKIKEDA/XylemUI/pull/1240#issuecomment-7646996674)）: 数字は、区切りの桁が埋まるか、0 を足すと最大を超える時に次の区切りへ移る。最大を超える数字は、その数字から打ち直す（月に 1 と 5 を打つと 5。問い 15）。最大に丸める Chromium の形（`date_time_numeric_field_element.cc` 134〜158・198 行目。月に 1 と 5 で 12）は、打っていない値が入るので採らない。年は 4 桁、ほかは 2 桁である（Qt 6.10.3 の `qdatetimeparser.cpp` 668〜673・703〜704 行目の `sectionMaxSize` と同じ）。左右キーは欄の端で止まり、範囲の 2 つの欄の間は移らない（2 つは別の Tab の止まりである。問い 16。Chromium の `date_time_edit_element.cc` 655〜676 行目も端で止まる）。数字の読み方は `DateFormatter` の解析と同じく、ロケールの数字・ASCII・全角を受ける
  - 決定（問い 13・14、2026-12-12、オーナーが推奨のとおりに決定、[PR #1240 のコメント 7646996674](https://github.com/YUKIKEDA/XylemUI/pull/1240#issuecomment-7646996674)）: 区切りの名前は、問い 10 が後の PR に回した文言から外し、区切られた欄を出す 3 つ目の PR に入れる（問い 13）。a11y の形 (a) の SpinButton は、名前が無いとどの区切りかが読まれない。Chromium も区切りを作る時に名前を付ける（`date_time_field_elements.cc` の `IDS_AX_*_FIELD_TEXT`）。名前は行 LC4 の文言 `dateTimeYearLabel`・`dateTimeMonthLabel`・`dateTimeDayLabel`・`timePickerHourLabel`・`timePickerMinuteLabel`・`dateTimeSecondLabel`・`dateTimeDayPeriodLabel` で、時と分は Flutter の `timePickerHourLabel`・`timePickerMinuteLabel` の訳を取り込む。範囲の 2 つの欄の名前は CalendarDatePicker と同じ `dateRangeStartLabel`・`dateRangeEndLabel` である（問い 14）。Flutter 3.47.8 の `material_en.arb` は 372・377 行目に時と分の名前を持ち、年・月・日・秒・午前午後の名前は持たない
  - 確定の時（Enter とフォーカスが欄を離れた時）に値を書くのは、区切りを編集した欄だけである（[PR #1240 のレビュー](https://github.com/YUKIKEDA/XylemUI/pull/1240)の B3 で直した）。区切りは欄の精度（`ShowSeconds` が無ければ分まで）しか見せないので、編集していない欄を読んで書くと、フォーカスが通り過ぎただけで、アプリが書いた秒やミリ秒を黙って捨てることになる。編集は、数字、午前午後の文字、上下キー、支援技術の Increment と Decrement、Backspace と Delete、貼り付けである。アプリが値を書いた時と、ロケールか時の形が変わって区切りを作り直した時は、編集していないことに戻す。誤りを出した欄は編集したままなので、次の確定でまた読む
  - 時刻だけの区切られた欄は TimePicker の欄で、日付の区切りを持たない。貼り付けは `TryParse(out TimeOnly)` で読む。3 つ目の PR では Primitives の内部の欄だったが、行 B12 の実装の 4 つ目で TimePicker に入れ、内部の口を外した。`XylemUI.Desktop.Tests` に Primitives の内部を見せる設定は残す。`DateTimeField` のテストが、期待する誤りを `DateInputProblem` の内部のコンストラクターで作るためである

**行 B9 とつなぐ PR で決めた細部（CalendarDatePicker と区切られた欄。決定（問い 1〜6、2026-12-12、オーナーがすべて推奨のとおりに決定、[Issue #1002 のコメント 7647650741](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7647650741)））:** 実装の 2 つ目の問い 2 と 3 つ目の問い 10 が後の PR に回した、誤りの文と行 B9 の `Field` とのつなぎを、この PR で入れた。

- **テーマ（問い 1）:** この PR は誤りの文と `Field` とのつなぎだけにし、テーマ（`Fluent.CalendarDatePicker`・`Fluent.DateTimeField`・`Fluent.DateTimeRangeField`・`PickerStyle` と、その golden）は、行 B9 の実装の 7 つ目（Fluent の Input と Field）の後の PR で入れる。Fluent v9 の DatePicker の根は Input で（fluentui 1f59fc2 の `react-datepicker-compat/library/src/components/DatePicker/useDatePicker.tsx` 8・411・485 行目）、必須も Field の文脈から読む（同じファイルの 152 行目）。欄の見た目を Fluent の Input と同じ値で持ち、`Field` の Fluent の並べ方と一緒に golden で撮るためである。ピッカー用に欄の枠を自前で書く形と、この PR で行 B9 の Fluent の Input を先に作る形は採らない
- **誤りの文（問い 2・3・6）:** 5 つの種類の文は次のとおりで、どれも行 LC4 の文言である
  - `Unreadable` は Flutter の `invalidDateFormatLabel`（"Invalid format."、Flutter 3.47.8 の `material_en.arb` 322 行目）を取り込む。時刻だけの欄（4 つ目の TimePicker）も同じ文にする（問い 6）。Flutter の時刻の入力の `invalidTimeLabel`（同じファイルの 382 行目）は取り込まない
  - `EndBeforeStart` は Flutter の `invalidDateRangeLabel`（"Invalid range."、327 行目）を取り込む
  - `OutOfRange` は自前の `dateOutOfRangeError`（"{date} is outside the range {min} to {max}."、日本語「{date} は範囲（{min}〜{max}）の外です。」）で、3 つの差し込みは、欄が `"yMd"` の書式に `WithMinimumYearDigits(4)` を掛けて書いた文字である（上の「誤り」の問い 23）
  - `DisabledDay` は自前の `dateDisabledError`（"This date can't be chosen."、「この日付は選べません。」）である。Flutter は使えない日にも `dateOutOfRangeLabel`（"Out of range."）を出す（`input_date_picker_form_field.dart` 233〜234 行目、`date_picker.dart` 3395〜3396 行目）が、範囲の中の日に「範囲外」と出ると、利用者が理由を取り違える
  - `Empty` は、行 B9 の必須の文 `fieldRequiredError`（"This field is required."、「この項目は必須です。」）を使う（問い 2）。同じ `Field` の中で、部品の必須とアプリの検証の必須が同じ文になる。Fluent v9 の DatePicker の必須の文は "Field is required"（`react-datepicker-compat/.../DatePicker/defaults.ts` 17 行目）である
  - 文は、`Field` に包まれている時だけ作り、`Problem` か行 LC4 の文言かロケールが変わった時に書く。フレームの経路では作らない。4 桁の年の書式は、ロケールごとに 1 回作る
- **関係を付けるノード（問い 4）:** 1 日の CalendarDatePicker と `AllowTextInput = false` の範囲は文字の欄（役 Edit）を、1 つの `DateTimeField` は区切りを持つ役 Group の節を `Attach` する。範囲の 2 つの欄（CalendarDatePicker の範囲と `DateTimeRangeField`）は、2 つを包む節を `Attach` し、`Field` に包まれている時だけその節を役 Group にする。`Field` のラベルがその Group の名前になり、Invalid・Required・error-message もその Group に付く。どちらの欄が悪いかは、今どおり部品がその欄に Invalid を付けて示す。Flutter の範囲の入力は、2 つの欄がそれぞれ誤りの文を持つ（`date_picker.dart` 3371〜3385・3465・3482 行目）が、`Field` の知らせの節は 1 つである。始まりの欄だけを `Attach` する形は、終わりの欄の `EndBeforeStart` の文が始まりの欄に読まれるので採らない
  - `Attach` した節は、ロケールが変わっても作り直さない。CalendarDatePicker の欄は見本だけを書き直し（Primitives の内部の `TextFieldOptions.PlaceholderSource`）、`DateTimeField` は、区切りを作り直す行を包む節を Group にする（1 つの欄の Group を、区切りの行からその外の節へ移した）
- **Enter と検証（問い 5）:** `Form` の外では、CalendarDatePicker と `DateTimeField` の Enter を「送った時」に数え、欄を読んで値を書いた後に `Field` の検証を走らせる。規則は今打った値を見る。そのため、ピッカーの中の文字の欄は `FieldContext.Current` を `null` にして作り、文字の欄が読む前に検証を走らせないようにする
- **フォーカスが離れた時と Enter の順（決定（[Issue #1280 のコメント 7651941143](https://github.com/YUKIKEDA/XylemUI/issues/1280#issuecomment-7651941143) と [7652058475](https://github.com/YUKIKEDA/XylemUI/issues/1280#issuecomment-7652058475)、2026-12-12、オーナー））:** 部品が文字を読んで値を書き、その後に `Field` の検証が 1 回だけ、読んだ値で走る
  - フォーカスが離れた時: CalendarDatePicker と `DateTimeField` は、`FocusOut` の読みを、`Field` が関係を付ける節（CalendarDatePicker は文字の欄かその 2 つを包む行、`DateTimeField` は区切りの行）に登録する。部品は組み立ての中で、`Field` の `FocusOut`（`ValidationTiming.OnBlur` の検証）より先に同じ節へ登録するので、読みが先に走る。見た目（`DateTimeFieldOptions.Field`・`CalendarDatePickerOptions.Field`）が包んでも順は変わらない
  - 1 回だけ: `FieldValidation<T>` は、最後の検証が確かめた値を覚える。値の変化でもう一度走らせる時（`Touched` か `ValidationTiming.OnChange`）、値がそれと等しい（`EqualityComparer<T>.Default`）なら規則を呼ばない。フォーカスの移りと Enter はリアクティブのバッチの中で送られ、値の変化の Effect はバッチの終わりに走るので、読み → 検証 → 値の変化の Effect の順になる。この比べ方が無いと、同じ値で規則が 2 回呼ばれる。`Reset` と `ClearErrors` は覚えた値を忘れ、次の変化では値によらず走る
  - 退けた形: 内側の節の `Field` の検証が先に走り、読む前の古い値を見て、読みの書き込みでもう一度走る形（[PR #1274](https://github.com/YUKIKEDA/XylemUI/pull/1274) までの動き）。一時的に古い値の誤りの文が付き、ライブリージョンで読まれうる。上流は、Avalonia の CalendarDatePicker が `OnLostFocus` で文字を読んで `SelectedDate` に書き、その書き込みでデータ検証を 1 回走らせる（12.1.4 の `CalendarDatePicker.cs` 422〜429・844〜846 行目）。Flutter の `AutovalidateMode.onUnfocus` は、フォーカスが離れた時に今の文字で 1 回検証する（3.47.8 の `widgets/form.dart` 862〜875 行目）。WinUI の CalendarDatePicker は文字を打てず、`OnLostFocus` は見た目の状態を直すだけで、値も検証も扱わない（3f2cbed の `calendardatepicker_partial.cpp` 831〜834 行目）
  - テストは、規則が見た値の並びを確かめる（`FieldValidationTests`、CalendarDatePicker と見た目が行を包む `DateTimeField` の blur と Enter のテスト）
- **必須:** 「必須」は `FieldContext.Required` と options の `Required` の OR である（上の「行 B9 の `Field` との結び方」）。`Field` だけが必須でも、空の欄は `Empty` になり、欄に `SemanticsStates.Required` が付く

**テーマの PR で決めた細部（CalendarDatePicker と区切られた欄。決定（問い 1〜4、2026-12-21、オーナーがすべて推奨のとおりに決定、[Issue #1002 のコメント 7909368822](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7909368822)））:** 上の「行 B9 とつなぐ PR で決めた細部」の問い 1 が後に回したテーマ（`Fluent.CalendarDatePicker`・`Fluent.DateTimeField`・`Fluent.DateTimeRangeField`・`PickerStyle` と、その golden）を、この PR で入れた。値は fluentui f9720c35 の Fluent v9 から取る（`react-datepicker-compat` の `DatePicker/useDatePicker.tsx` を D、`useDatePickerStyles.styles.ts` を P、`react-input` の `Input/useInputStyles.styles.ts` を I と書く）。

- **PR の分け方（問い 1）:** 2 つの PR に分ける。この PR は 3 つの部品と、`SelectedItem` を除いた `PickerStyle` である。次の PR で `Fluent.DatePicker`・`Fluent.TimePicker` と `PickerStyle.SelectedItem`、開いた 2 つの golden を足す。`SelectedItem` は回る列でしか使わないので、この PR に入れると何もしない値になる（`scope.mdc`）
- **欄:** CalendarDatePicker の欄は Fluent の `TextField` の outline の箱で、大きさは Fluent の `Field` の大きさに従う（D の 401〜415 行目は Input を根にする）。最後の欄の文字の後に、月のカレンダーの字形（`CalendarMonth20Regular`、D の 394 行目）を、Input の後ろの付属物と同じ 16・20・24 で置く。Fluent の字形に 16 の月は無いので、小さい欄では 20 を 16 で描く（決定、2026-12-21、オーナーが提案のとおりに決定、[PR #1529 のコメント 7911767809](https://github.com/YUKIKEDA/XylemUI/pull/1529#issuecomment-7911767809)）。箱と文字の上の矢印は手の形にする（P の 15〜21 行目）。欄の誤りの枠は、`Field` の外でも、読みが誤りを見つけた欄に出す（決定、2026-12-21、オーナーが提案のとおりに決定、[PR #1529 のコメント 7911767809](https://github.com/YUKIKEDA/XylemUI/pull/1529#issuecomment-7911767809)。行 B9 の `NumberBox` と `MaskedTextBox` と同じ）
- **範囲の 2 つの欄（問い 2）:** CalendarDatePicker の範囲（打てる時）と `DateTimeRangeField` は、欄ごとに Fluent の Input の箱を 1 つずつ描き、間を `spacingHorizontalS`（8）にする。CalendarDatePicker では、字形を終わりの箱に置く。Flutter 3.47.8 の範囲の入力も、2 つの `TextField` をそれぞれの枠で並べ、間を 8 にする（`material/date_picker.dart` 3453〜3489 行目、3472 行目の `SizedBox(width: 8)`）。2 つの欄と字形を 1 つの箱に入れる形は採らない（読んだ上流に、この形のものが無い）。`AllowTextInput = false` の範囲は、1 つの箱である
- **ポップアップの面（問い 3）:** ポップアップは Fluent v9 の popupSurface にする（`colorNeutralBackground1`、`shadow16`、`borderRadiusMedium`、1 px の `colorTransparentStroke` の枠、`body1`。P の 35〜45 行目）。中の Calendar は `Fluent.Calendar` の日のセルと見出しの見た目を使い、根の枠と背景は付けない。Fluent v9 の Calendar の根は枠も背景も持たない（`react-calendar-compat` の `Calendar/useCalendarStyles.styles.ts` 19〜42 行目）。ハイコントラストでは透明の枠が見える線になる。WinUI の形（Flyout の枠を 0 にし、中の CalendarView が自分の枠と角を持つ。microsoft-ui-xaml 3f2cbed の `controls/dev/CommonStyles/CalendarDatePicker_themeresources.xaml` 187〜203 行目）は採らない。`CalendarStyle.Background` は、ポップアップの中でも Calendar の根の背景になる
- **区切りの見た目（問い 4）:** Fluent v9 にも WinUI にも区切られた欄は無い。欄の箱は Fluent の Input の outline である。フォーカスのある区切りは、OS の文字の選択の色（`COLOR_HIGHLIGHT` と `COLOR_HIGHLIGHTTEXT`。Core の `TextEditingSettings`）にし、角を `borderRadiusSmall` にする。Fluent の `TextField` で選んだ文字と同じ色である。色はテーマと一緒に読み直す。空の区切りの見本（`yyyy`・`--`）は、Input の placeholder と同じ `colorNeutralForeground4` にする（I の 245〜252 行目）。ブランドの色にする形と、背景を付けずにフォーカスの輪だけにする形は採らない
- **`PickerStyle`（決定、2026-12-21、オーナーが提案のとおりに決定、[PR #1529 のコメント 7911767809](https://github.com/YUKIKEDA/XylemUI/pull/1529#issuecomment-7911767809)）:** 値は欄の箱に掛かり、範囲では 2 つの箱の両方に掛かる。`Hovered`・`Pressed`・`Disabled` は、テーマのその状態の見た目と置き換わる（重ねない。`SliderStyle` と同じ）。`Border` は休みの枠で、誤りの赤とフォーカスの線と outline の下の辺はテーマのままにする。`PanelBackground` はポップアップの面の背景である
  - 提案（オーナーの確認待ち、[PR #1626](https://github.com/YUKIKEDA/XylemUI/pull/1626)）: `Foreground` は、値の文字にだけ掛かる。値の無い所に出る文字（CalendarDatePicker の欄の見本、区切られた欄と TimePicker の空の区切り、空の DatePicker の列の名前）は、アプリが `Foreground` を渡しても、テーマの placeholder の色（`colorNeutralForeground4`）のままにする。アプリの色を当てると、空の欄と値のある欄が同じ色になり、見分けられない。`PickerStyle` を取らない Fluent の欄（TextField・PasswordField・SearchField・Select など）も、placeholder にこの色を直接当て、アプリが替える口は無い
- **Primitives の内部の口:** テーマは、Primitives の内部の options で見た目を付ける。CalendarDatePicker は欄ごとの `TextFieldDress`、開くボタンの中身（あると、ボタンを最後の欄の箱の中、文字の後に置く）、欄ごとの誤りのシグナル、開くたびに Calendar の options と部品を受ける口を持つ。`DateTimeField` は欄ごとの箱、区切りごとの見た目（空かどうかのシグナルを受ける）、欄ごとの誤りのシグナルを持つ。アプリの公開の見た目（`Field`・`Panel`・`Segment`）は、テーマの見た目を包む
- **golden:** `FluentDateTimeTests` の `fluent-date-pickers-*.png`（開いた 1 日のピッカー、範囲、打てない範囲、空、使えない、誤りのある `Field`）と `fluent-date-time-fields-*.png`（値、空、秒と 24 時間、使えない、終わりが前の範囲、誤りのある `Field`）を、明るい・暗い・ハイコントラストで撮る

**テーマの PR で決めた細部（DatePicker と TimePicker。決定（問い 1〜5、2026-12-22、オーナーがすべて推奨のとおりに決定、[Issue #1002 のコメント 7932394085](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7932394085)））:** 上の「テーマの PR で決めた細部（CalendarDatePicker と区切られた欄）」の問い 1 が次の PR に回した `Fluent.DatePicker`・`Fluent.TimePicker` と `PickerStyle.SelectedItem`、開いた 2 つの golden を、この PR で入れた。Fluent v9 には回る列の部品が無いので、形と寸法は WinUI（microsoft-ui-xaml 3f2cbed9 の `controls/dev/CommonStyles/DatePicker_themeresources.xaml` を W、`TimePicker_themeresources.xaml` を T、`dxaml/xcp/dxaml/themes/generic.xaml` を G と書く）から取り、色は Fluent v9 のトークンで書く。Avalonia 12.1.4 の Fluent テーマ（`src/Avalonia.Themes.Fluent/Controls/DatePicker.xaml`）も WinUI と同じ形と寸法である。

- **DatePicker の欄（問い 1）:** Fluent の Input の outline の箱にする（CalendarDatePicker と TimePicker の区切られた欄と同じ箱。大きさは Fluent の `Field` に従う）。日・月・年の文字は、WinUI の星の列（W の 241〜245 行目の 78*・132*・78*）のとおりに、枠の内側の幅全体から 2 本の線を除いた幅を分け（Input の左右の余白は取らない。文字の位置は各列の中で決める）、2 つ目と 3 つ目の前に 1 px の線（Fluent の Divider と同じ `colorNeutralStroke2`。react-divider の `useDividerStyles.styles.ts` 96・100 行目）を引く（W の 250〜251 行目）。月は列の始まりから 9 の所に左寄せ、ほかは中央に置く（W の 247〜249 行目、G の `DatePickerFlyoutPresenterMonthPadding`）。欄とポップアップは同じ幅を同じ割合で分けるので、2 本の線と月の文字は、欄とポップアップで同じ x に来る（言語の並びと書く向きによらない）。月の字下げは欄でもポップアップでも 9 にする。W の 248 行目の欄の月の `Margin` 1 は取らない（取るとポップアップの月と 1 ずれる）。字形は置かない。最小の幅は 296 である（G の 5946 行目）。TimePicker の区切られた欄の箱も、最小の幅を 242 にする（G の 5949 行目）。どちらの欄も、ポップアップと外の幅が揃う。WinUI のボタンの形と、Fluent の Dropdown（下向きの山形）の形は採らない。TimePicker の欄は区切られた欄で Input の箱に決まっているので、同じ箱にすると日付と時刻の部品が揃う。Fluent v9 の時刻の選びも Combobox で、Input 系の箱である（react-timepicker-compat の `useTimePicker.tsx` 14〜15・107 行目）。値が無い間、欄に出る列の名前（「Month」「Day」「Year」）は、Input の placeholder と同じ `colorNeutralForeground4` にする（I の 245〜252 行目。決定、2026-12-22、[Issue #1002 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7947721141)）。TimePicker の空の区切りは、区切られた欄の見た目（上の問い 4）で、同じ色である。ハイコントラストでは、このトークンも値の文字の `colorNeutralForeground1` も OS の WindowText なので、色は変わらない（WinUI も変えない。W の 55 行目）。WinUI の `HasNoDate` の `TextFillColorSecondaryBrush`（W の 25・224〜230 行目）に近い `colorNeutralForeground2` は採らない
- **選ばれた行（問い 2）:** WinUI と同じく、すべての列にまたがる 1 本の帯を、列の真ん中の行の後ろに置く（W の 293 行目、T の 289 行目の `HighlightRect`）。帯は高さ 40、左右 4 の inset、角 `borderRadiusMedium`、色 `colorBrandBackground`（WinUI の `AccentAAFillColorDefault`、W の 33 行目）で、行が回っても動かない。列の間の線は、WinUI と同じ重なりで帯の上に描く。WinUI では線（`FirstPickerSpacing`・`SecondPickerSpacing`）の `Canvas.ZIndex` が 10000、帯が 9999 である（W の 291〜293 行目、T の 289・294・296 行目）。帯の行でも線は切れずに通る。帯の上の行の文字は `colorNeutralForegroundOnBrand`（WinUI の `TextOnAccentAAFillColorPrimary`、W の 34 行目）で、その行には hover を付けない。ハイコントラストでは、帯を OS の Highlight にする（W の 63 行目と同じ）。帯の上の文字を OS の HighlightText にするのは XylemUI の選びで、WinUI の写しではない。WinUI のハイコントラストの `DatePickerFlyoutPresenterHighlightForegroundColor` は Transparent で（W の 64 行目）、文字の色を変えない。Highlight の帯の上で文字を読めるように HighlightText にする。ハイコントラストのトークンでは、Highlight は `colorSubtleBackgroundPressed`、HighlightText は `colorNeutralForeground1Selected` である。`PickerStyle.SelectedItem` の `Background` は帯、`Foreground` は帯の上の行の文字に掛かる。列ごとに選ばれた行に背景を付ける形は採らない（帯が列の間で切れ、回すと背景が行から行へ飛ぶ）
- **列の行（問い 3）:** 行の高さは 40（G の 5933・5936 行目、Avalonia の 32 行目）、列は 9 行（360）、確定と取り消しの行は 41（G の 5932・5935 行目）である。WinUI の面の `MaxHeight` は 398 で（W の 276 行目、Avalonia の 154・165 行目）、列に 357 しか残らず 8.9 行になり、端の行が切れて見える。真ん中の行を作るには行の数が奇数でなければならないので 9 にする。面の高さは 360＋41＋枠の 2 で 403 になり、WinUI の上限 398 より 5 高い。端の行を切らずに 9 行を全部見せるための、意図した違いである。行が 7 の形（280）は、WinUI の見える行の数（8.9）から遠い。上の「実装の 4 つ目で決めた細部」の問い 4 の 7 行は、この問いで 9 行に直した
- **確定と取り消しのボタン（問い 4）:** WinUI と同じく、列の下の 41 の行を左右の半分ずつに分け、上に 1 px の線（`colorNeutralStroke2`）を引き、字形だけのボタン（`Checkmark20Regular` と `Dismiss20Regular` を 16 で描く）を置く（W の 299〜306 行目、T の 306〜307 行目、Avalonia の 226〜250 行目）。色は Fluent の subtle の Button（`colorSubtleBackgroundHover`・`colorSubtleBackgroundPressed`、使えない時は `colorNeutralForegroundDisabled`）で、フォーカスの輪は `strokeWidthThick` の内側の輪である。読み上げの名前は、今の文言（「OK」「キャンセル」）のままにする。文字の Fluent のボタン（確定を primary にする形）は採らない
- **面と列の幅（問い 5）:** 面は、CalendarDatePicker と同じ Fluent の popupSurface（上の問い 3）にする。面の外の幅（枠を含む）は、WinUI の Flyout と同じく欄の外の幅で、少なくとも DatePicker が 296、TimePicker が 242 である（G の 5946〜5949 行目。Avalonia の 152〜153 行目の Width 296）。幅は開く時に欄の幅を読む。列は欄と同じ割合と線で分ける。TimePicker の列は等しく分ける（T の 283〜287 行目の `*`）。行の hover と press は `colorSubtleBackgroundHover` と `colorSubtleBackgroundPressed` にする（WinUI の `LoopingSelectorItemBackgroundPointerOver`・`Pressed` は一覧の hover の `SystemControlHighlightListLow`・`Medium`、G の 864〜865 行目）。列のフォーカスの輪は `strokeWidthThick` の内側の輪である。WinUI の acrylic と角 8（`OverlayCornerRadius`）は採らない
- **Primitives の内部の口:** テーマは、`DatePickerOptions` と `TimePickerOptions` の内部の `PickerLook` で見た目を付ける。列が見せる行の数、列ごとの見た目（列の種類と順番を受ける）、行の見た目（列の種類、文字、選ばれたかを受ける）、DatePicker の欄の文字の見た目（種類と順番を受ける。あると、文字の行を欄いっぱいに広げる）、ボタンの中身（あると、ボタンの名前を文言で付ける）、DatePicker の欄のフォーカスを持つノードを知らせる口である。DatePicker は、欄をフォーカスできるようにした後で、そのノード（アプリの `Field` が包めばその包み、無ければテーマの箱）を知らせる。テーマの Input の箱は、そのノードのフォーカスから下の線を描く。アプリが欄を包んだ時は、箱はフォーカスを持つノードの子になり、`FocusWithin` が付かない（この状態は、フォーカスのあるノードとその祖先に付く）。そこで箱の残りの 3 辺も、下の線と同じフォーカスの出入りから、Input の `:focus-within` の色（I の 131〜217 行目）に塗る。この色は、包まない時と同じく hover と press の枠の色より強い。これで、アプリが欄を包んでも、見た目の包む順（アプリがテーマを包む）を変えずに、フォーカスの見た目が揃う。TimePicker の欄には、`DateTimeField` と同じ内部の口（欄の箱、区切りの見た目、誤りのシグナル）を渡す。アプリの公開の見た目（`Field`・`Panel`・`Item`・`Button`）は、テーマの見た目を包む
- **golden:** `FluentRollingPickerTests` の `fluent-date-picker-*.png`（開いた DatePicker と、空の DatePicker）と `fluent-time-picker-*.png`（開いた TimePicker）を、明るい・暗い・ハイコントラストで撮る。テーマを明るいと暗いの間で切り替えても、開いたポップアップの見た目は割り当てない（`ThemeSwitch_WithThePopupOpen_AllocatesNothing`）。テーマを当てた列を、キーやホイールで 1 行ずつ回すフレームも割り当てない（`ThemedColumn_Turning_AllocatesNothing`）

**暦（1 巡目でオーナーが決定）:** グレゴリオ暦だけにする（§4.11「暦」、Avalonia、Flutter の本体、Fluent UI React v9）。和暦や仏暦のための行は、今は立てない。WinUI は `CalendarIdentifier` で Windows の暦を全部選べる（手引き「Date and time controls」の原稿 `date-and-time.md` 169 行目の "The XAML date controls support each of the calendar systems supported by Windows."）。Flutter の `CalendarDelegate` のような暦を差し替える口だけを置く形は採らない。表も解析もグレゴリオ暦だけなので、口だけを置くと出す機能が半分になる（`scope.mdc`）。

**文言（行 LC4 に足すもの。決定（PR #1003 の問い 20））:** CLDR から取るものは文言にしない。月・曜日・午前午後の名前（`DateNames`）、月と年の見出し（`"yMMMM"`）、日付の書式、期間の書式、週の始まり・週末・`minDays` である。行 LC4 のメッセージにするのは、前と次の月、前と次の年、見出しのボタン（「年を選ぶ」）、今日（セルの名前に足す）、日のセルの名前のつなぎ（日の数と日付の 2 つの差し込み）、週の番号の列の見出し、カレンダーを開くボタン、ポップアップの名前（「日付を選ぶ」「時刻を選ぶ」）、確定と取り消し、欄の見本の年・月・日の字、誤りの 5 つの文（範囲の外は、部品が 4 桁の年で書いた日・最小・最大の 3 つの `string` の差し込みを持つ）、年・月・日・時・分・秒・午前午後の列と区切りの名前である。Flutter に同じ意味の文があるのは、`previousMonthTooltip`・`nextMonthTooltip`、`currentDateLabel`、`selectYearSemanticsLabel`、`datePickerHelpText`・`timePickerDialHelpText`、`okButtonLabel`・`cancelButtonLabel`、`invalidDateFormatLabel`・`invalidDateRangeLabel`、`dateHelpText`、`timePickerHourLabel`・`timePickerMinuteLabel` である（`datePickerHelpText` と `timePickerDialHelpText` は、Flutter 3.47.8 の `material_localizations.dart` 426・440 行目にある）。ほか（前と次の年、日のセルの名前のつなぎ、週の番号の見出し、使えない日の誤り、差し込みのある範囲の外の文、年・月・日の列の名前）は英語と日本語だけになる（§4.11「部品の文言」）。範囲の外の文は差し込みを持つので、Flutter の `dateOutOfRangeLabel` とは別のキーにする。

**テーマ（決定（PR #1003 の問い 21））:** `XylemUI.Theme.Fluent` の部品は、Primitives の部品の引数に見た目の record を足した形にする（§13.2「アプリが重ねた見た目」）。セルの大きさ、列の幅と高さ、ポップアップの大きさは、WinUI の CalendarView・DatePicker・TimePicker の寸法を読んで、行 B1 と同じく手で書いた `FluentSizes` に足す。`Compact` の寸法も同じ時に読む。

```csharp
// XylemUI.Theme.Fluent の Fluent に足す。ほかの部品も、Primitives の引数に style を足した形
public static Element Calendar(Signal<DateOnly?> selected, CalendarOptions? options = null, CalendarStyle? style = null);
public static Element Calendar(Signal<DateRange?> selected, CalendarOptions? options = null, CalendarStyle? style = null);
public static Element Calendar(Signal<IReadOnlySet<DateOnly>> selected, CalendarOptions? options = null, CalendarStyle? style = null);
public static Element Calendar(CalendarOptions? options = null, CalendarStyle? style = null);
public static Element CalendarDatePicker(Signal<DateOnly?> value, CalendarDatePickerOptions? options = null, CalendarStyle? calendarStyle = null, PickerStyle? style = null);
public static Element CalendarDatePicker(Signal<DateRange?> value, CalendarDatePickerOptions? options = null, CalendarStyle? calendarStyle = null, PickerStyle? style = null);
public static Element DatePicker(Signal<DateOnly?> value, DatePickerOptions? options = null, PickerStyle? style = null);
public static Element TimePicker(Signal<TimeOnly?> value, TimePickerOptions? options = null, PickerStyle? style = null);
public static Element DateTimeField(Signal<DateTime?> value, DateTimeFieldOptions? options = null, PickerStyle? style = null);
public static Element DateTimeRangeField(Signal<DateTime?> start, Signal<DateTime?> end, DateTimeFieldOptions? options = null, PickerStyle? style = null);

public sealed record CalendarStyle
{
    public Paint? Background { get; init; }
    public Color? Foreground { get; init; }
    public float? Radius { get; init; }          // 日のセルの角
    public PaintStyle? Hovered { get; init; }
    public PaintStyle? Pressed { get; init; }
    public PaintStyle? Disabled { get; init; }
    public PaintStyle? Today { get; init; }
    public PaintStyle? Selected { get; init; }
    public PaintStyle? RangeMiddle { get; init; }
    public PaintStyle? OutsideMonth { get; init; }
    public Color? WeekendForeground { get; init; }
    public override string ToString();            // JIT では値、NativeAOT の発行では型の名前。§0.1「record の文字」
}

public sealed record PickerStyle
{
    public Paint? Background { get; init; }       // 欄（ここから Disabled まで、欄の箱だけに掛かり、ポップアップの行には掛からない）
    public Paint? Border { get; init; }
    public Color? Foreground { get; init; }
    public float? Radius { get; init; }
    public PaintStyle? Hovered { get; init; }
    public PaintStyle? Pressed { get; init; }
    public PaintStyle? Disabled { get; init; }
    public Paint? PanelBackground { get; init; }  // ポップアップ
    public PaintStyle? SelectedItem { get; init; } // 回る列の選ばれた行。Background は帯、Foreground は帯の上の行の文字（「テーマの PR で決めた細部（DatePicker と TimePicker）」の問い 2）
    public override string ToString();            // JIT では値、NativeAOT の発行では型の名前。§0.1「record の文字」
}
```

**スパイク（実装の前に行い、結果を Issue #1002 に書く）:** どのスパイクも、それが決めることを使う実装の PR の前に行う。S1・S4・S6 は実装の 1 つ目（Calendar）の前、S3・S5 は 3 つ目の区切られた欄の PR の前、S2 は 4 つ目の回る列の PR の前である。S7 は、決定を書いた文書の PR（Issue #1002）で済ませた。

- **S1（使えない日の述語）:** 最も長い範囲（±100 年の約 73,000 日）で述語を日ごとに呼ぶ時間を測る。範囲を作る押下のフレームの予算（§11.3）に入るかで、述語のままにするか、範囲の集まり（Avalonia の `BlackoutDates`）も受けるかをオーナーが決める
- **S2（回る列のループ）:** Avalonia の「100 倍の高さ」を `VirtualFor` の上に作る形と、Core に端で回る仮想の一覧を足す形を作り、スクロールのフレームの時間と割り当てを比べる。どちらで回るかを決める
- **S3（区切られた欄の a11y）:** 上の (a)・(b)・(c) の 3 つの形で欄を作り、Narrator と NVDA が値と区切りをどう読むかを確かめる。§4.4.1 の「子なし」を直すかを決める（済み、2026-12-12。結果は Issue #1002 の「Result」。NVDA はこの機械に無く、Narrator だけで聞いた。3 つの形とも読み上げに問題は無く、オーナーが (a) を選んだ。§4.4.1 は直さない）
- **S4（月の見出しと今日の読み上げ）:** 月の見出しの polite のライブリージョンが、AccessKit 0.35.1 の UIA で Narrator と NVDA に読まれるかを確かめる（AX1 は読み上げを確かめていない）。名前の後ろの「今日」と、`aria-current=date` の読まれ方も同じ時に比べる。ライブリージョンのままにするか、別の知らせ方が要るか、`aria-current` が要るかを決める。要るなら、行 B5 が公開の `AccessibilityInfo` に足す値の DATE を使う（上の Calendar の a11y、§4.4.1「行の例外」）。DatePicker の欄（役 Button）の値の読まれ方も、同じ時に確かめる（上の DatePicker と TimePicker の a11y）。NVDA 2026.3.2 は、Edge と Chromium の要素の外では AriaProperties の `current` を読まない（§13.1「ナビゲーションの組」の a11y の「NVDA の読み上げ」、Issue #1451）。NVDA は、`samples/Calendar` を CI で動かして確かめる（`SampleSpeechTests` の `Calendar_WalkedWithTheKeys_ReadsTheDaysWithoutTheRows` と、DatePicker の欄の値は `Calendar_Pickers_ReadTheirNamesAndValues`）。NVDA は DatePicker の欄の値を「Date ボタン 2000年 1月 5日 折りたたみ」と読む。Narrator で同じ 2 つを聞くことが残っている
  - 分かったこと（2026-12-23、PR #1649 の CI の NVDA）: ポップアップの回る列は、開いた時と左右で移った時に列の名前（「年 リスト」）だけを読み、今の値を読まない。上下で列を回しても何も読まない。フォーカスは列（ListBox）にあり、選ばれた行を支援技術に知らせる物が無い
  - 提案（オーナーの確認待ち）: 候補の一覧（`CandidateList`）と同じく、列に選ばれた行を active descendant として付け、行の文字を読ませる
- **S5（区切られた欄と IME）:** IME が on の時に、区切られた欄が数字を受ける形（TSF の入力の種類、全角の数字のキー）を確かめる。§4.7「入力の種類」の口で足りるかを決める（済み、2026-12-12。結果は Issue #1002 の「Result」。日本語 IME が on でも、区切りでは変換が始まらず、文字の欄では始まった。区切りは IME の相手にしないので、§4.7「入力の種類」の口は使わない。全角の数字は、ロケールの数字と ASCII と同じく数字として受ける）
- **S6（月の格子を作る費用）:** 月を替えるフレームで、42 のセルを作り直す形と、作ったセルの値だけを替える形の時間と割り当てを比べる。月を替えるフレームの割り当てを 0 にするかを、測った値でオーナーが決める
- **S7（出典の読み直し。済み、結果は Issue #1002 の「Result」）:** Web で読んだ主張を、固定した版で読み直して、ファイルと行か、Microsoft Learn の原文を書く。Fluent UI React v9 の `allowTextInput` と `disableAutoFocus` の既定、`DatePickerErrorType` の 3 つ、日のセルの名前（「5, March, 2025」、`CalendarGridDayCell`）、WinUI の 4×4 の年の表示、CalendarDatePicker に打てないこと、TimePicker に秒が無いこと、`CalendarIdentifier`、`SetDensityColors`、確定と取り消しのボタン、Windows Forms の `DateTimePicker`（上の「ポップアップ」）、Qt の `QDateTimeEdit` と Windows Forms の日時の範囲（上の「範囲」）、Avalonia のテーマの XAML の `ShouldLoop`（上の「列」）、Flutter の日のセルの名前（上の Calendar の a11y）である。どれも、上の各項に版とファイルと行を書いた。主張と違っていたのは 2 つで、WinUI の 4×4 の年の表示が前後の年の月を見せるという文（文書は 4×4 とだけ書き、16 のセルに何を並べるかは読んでいないので、その文を消した）と、WinUI の文書が列のループを書かないので 1 巡目の「年はしない（WinUI）」が確かめられていないとした文（ソースは年と午前午後の列を回さない。上の「列」）である。どちらも決まった答えは変えない。比べた実装が決まった答えと違う形を取る所（Qt の区切りの Tab、Windows Forms と Qt の日時の範囲とカレンダーのポップアップ）は、上の各項に書いた

**測ること（`XylemUI.E2E`。`open-ends.mdc` の決まりで段ごとの時間を書く。決定（PR #1003 の問い 22））:**

- 月の格子を作る時間と割り当て（42 のセル、7 つの見出し、週の番号）を、開いた時と月を替えた時で測る（S6）
- 格子の中の矢印のフレーム。割り当て 0。月を替えるフレームと合わせて、NativeAOT で場面 `calendar` が測る（`docs/benchmarks/b12-calendar.md`）
- ポップアップを開くフレーム（CalendarDatePicker、DatePicker、TimePicker）の時間
- 回る列のスクロールのフレーム。割り当て 0（S2）
- 「今日」のタイマーを待つ間に、フレームを回さないこと
- 範囲を作る時に使えない日の述語を呼ぶ回数と時間（最も長い範囲で。S1）
- NativeAOT の実行ファイルの大きさの増分（Gallery の外の見本で）

**確かめ方:** 入力は §12.4 のキーとポインタの注入で入れる。

- `XylemUI.Primitives.Tests`: 格子のキーの表の各行（年と 10 年の表示を含む）、4 つの選択のモード、範囲の作り方（入れ替え、使えない日をまたぐ範囲を拒むこと、Shift＋押す・Shift＋矢印）、使えない日でフォーカスが止まること、`Min`・`Max` と既定の ±100 年、`DisplayMonth`、今日のタイマー（`TestTime` で深夜を越える）、CalendarDatePicker の開閉の各道と戻す先、誤りの各種類、回る列のキーとループ、回る列の作る行の数（年の範囲を変えても変わらない）、矢印で端から端まで進んだ時の値と行の文字と位置、Home と End で真ん中の行の節が替わること、回しても列の幅が変わらないこと、押している間に回した行が Click にならないこと、確定と取り消し、区切られた欄のキーと誤り、a11y の役と名前と状態（格子、欄、開くボタンの Expandable と Expanded、ポップアップの Dialog、回る列の ListBox と Selected と 1 周の中の位置、確定と取り消しのボタン）、`Min`・`Max` の端のキーと前と次のボタン、窓が活性になった時の今日の読み直し、使えない日にフォーカスがある時の格子のキー
- `XylemUI.Core.Tests`: `WithMinimumYearDigits` の 4 桁の年（26 年、999 年、2026 年、ロケールの数字のロケール）、`TryParse(out TimeOnly)`
- `XylemUI.Desktop.Tests`（文字を使うので Windows）: 月・年・10 年の表示の格子の直下に行の節が無く、見出しとセルが順に並ぶこと（Issue #1459）、解析と書式を通す欄の文字、`ko` の列の順、12 時間と 24 時間
- golden: 月の表示の Calendar（今日・選ばれた日・範囲・使えない日・月の外）、開いた CalendarDatePicker、開いた DatePicker と TimePicker、区切られた欄の 1 枚ずつ（`HeadlessPixelTests`）。開いた DatePicker と TimePicker の golden は、回る列の見た目を足すテーマの PR（行 B9 の実装の 7 つ目の後。上の「実装の 4 つ目で決めた細部」の問い 6）で入れる。区切られた欄（`DateTimeField`・`DateTimeRangeField`）の golden は、見た目を足すテーマの PR（`Fluent.DateTimeField`。行 B9 の実装の 7 つ目の後、上の「行 B9 とつなぐ PR で決めた細部」の問い 1）で入れる。Calendar（PR #1140）と CalendarDatePicker（PR #1216）の前例のとおり、見た目の無い Primitives の欄の画像では文字の並びしか比べられないためである。開いた CalendarDatePicker と区切られた欄の golden は、テーマの PR で入れた（上の「テーマの PR で決めた細部」）。開いた DatePicker と TimePicker の golden は、その次の PR で入れた（上の「テーマの PR で決めた細部（DatePicker と TimePicker）」）。範囲・使えない日・月の外は、Fluent の Calendar の 1 枚にまとめた（`FluentCalendarTests` の `RangeAndDisabledDays_EachVariant_MatchesItsGolden`。明るい・暗い・ハイコントラスト）

**タイトルバー（行 TB1。Issue #995 の Grill の 1 巡目と 2 巡目でオーナーが決定。窓の側は §6.0.2）:** 自前のタイトルバーの窓（`WindowOptions.TitleBar = TitleBarKind.Custom`）の棒と、最小化・最大化・閉じるのボタンの振る舞いを、Primitives に置く（1 巡目の 2）。行 B5 の「タイトルバー（HeaderBar）」はこの部品である（1 巡目の 6）。窓を動かす所とボタンは、Core の領域の印（`WindowControlArea`、§6.0.2「領域の印」、1 巡目の 3）で示し、ボタンはクリックで窓を操作する（2 巡目の 3）。操作の口 `WindowControls`（§6.0.2「窓の操作と状態」）は設計の PR #1012 の問い 9 で、下の部品の形は同じ PR の問い 17 と 18 で決まった（2026-11-29 にオーナーが決定）。

```csharp
// XylemUI.Primitives。決定（PR #1012 の問い 17）
public static partial class Primitive
{
    // 棒: Drag の印、役 TitleBar、名前は窓の題（WindowControls.Title）。content は題・アイコン・アプリの部品と、下のボタンを並べたもの
    [UiThreadOnly] public static Element TitleBar(Element content);

    // ボタン: area の印（Minimize・Maximize・Close。Drag と範囲の外の値は ArgumentOutOfRangeException）、役 Button、名前は行 LC4 の辞書、
    // Tab で止まらず押してもフォーカスを取らない、クリックで WindowControls の Minimize・ToggleMaximize・Close
    [UiThreadOnly] public static Element TitleBarButton(WindowControlArea area, Element content);
}
```

- **形（決定（PR #1012 の問い 17））:** 棒とボタンを別の入口にし、テーマが並べる。見た目の付け所は、棒は返す要素、ボタンは返す要素とその疑似状態（Hovered・Pressed・Disabled）である（見た目のない部品は、画面の各部の見た目を付けられる所を言う。`.cursor/rules/design-docs.mdc` の最後の決まり）。1 つの入口でボタンを部品の中で作る形は、ボタンの中身と見た目を渡す引数が要り、ボタンの並び（右から左、行 P03b）や、アプリが棒にボタンを 1 つ足す形（全画面のボタン）を部品の引数で決めることになる。Avalonia のテーマの棒（`WindowDrawnDecorations`）は、ボタンをテンプレートの部品（`PART_CloseButton` など、`src/Avalonia.Controls/Chrome/WindowDrawnDecorations.cs` 21〜23 行目）として持ち、並びと見た目をテンプレートに任せる。ここでは C# のテーマの関数がテンプレートに当たる
- **振る舞い:**
  - 棒は `.WindowControlArea(WindowControlArea.Drag)` を付ける。棒の上の操作できる部品（検索の欄、メニューバー、タブ）は、1 巡目の 3 の歩きで、そのままクライアント領域になる
  - ボタンは印を付け、押下・ホバー・押した見た目は普通のボタンと同じ疑似状態で動く。木のポインタの入力に作り直されるためである（§6.0.2「クライアント領域でない所の入力」）。クリックは左ボタンだけで、キーと支援技術の Invoke も同じ操作を呼ぶ
  - ボタンはフォーカスできるノードにせず（Tab で止まらない）、今ある `.KeepsFocusOnPress()` を付けて、押しても今のフォーカスを動かさない（§6.0.2「a11y」、PR #1012 の問い 14 で決定）
  - 最大化のボタンは `IsMaximized` を読み、名前を「最大化」と「元に戻す」で切り替える（2 巡目の 5）。字形の切り替えはテーマが同じ値を読んで行う
  - 高さは部品のレイアウトで決まる（2 巡目の 6）。部品は高さを持たず、テーマかアプリが付ける
- **OS のタイトルバーの窓（決定（PR #1012 の問い 18））:** `WindowControls.TitleBar` が `System` の窓では、`TitleBarButton` は何も描かない（大きさ 0 の、a11y の木に入らないノードを返す）。OS のボタンと二重にならないためである。棒は描き、`Drag` の印はホストが読まないので、ただの見出しの箱になる。実装の PR 3 では、ボタンは中身を入れた箱に `LayoutStyle.Hidden`（CSS の `display: none` に当たる、レイアウトに場所を取らない値。部分木は描かれず、当たらず、フォーカスを取らず、a11y の木に入らない、`UiNode.HidesSubtree`）を付けて返し、クリックのハンドラと印は付けない。アプリが返った要素に付けた幅も、場所を取らない
- **全画面（行 MW1）:** 部品は何もしない。§6.0.2「全画面」のとおり、全画面の間はボタンがクライアント領域の普通のボタンとして働く
- **右から左（2 巡目の 6）:** ボタンを左上に置くかは、行 P03b で決める（Microsoft の「タイトルバーの変更」の頁、https://learn.microsoft.com/en-us/windows/apps/develop/title-bar 、は OS が右から左で左上をボタンのために取ると書く。2026-11-29 に読んだ）。それまでは、テーマは右から左でも右上に置く
- **文言（決定（実装の PR 3 の問い 1）、2026-12-06、[Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7452053075)）:** 「最小化」「最大化」「元に戻す」「閉じる」の 4 つの文言を、行 LC4 の辞書（`src/XylemUI.Primitives/l10n/primitives_en.arb`）に `minimizeButtonLabel`・`maximizeButtonLabel`・`restoreButtonLabel`・`closeButtonLabel` として足した。行 LC4 の規則（§4.11「部品の文言」の「同じ意味のメッセージ」）で Flutter の ARB を見ると、`closeButtonLabel`（`material_en.arb` 180 行目、説明は「閉じるボタンとメニュー項目の名前」）は同じ意味なので、`"x-xylem-flutter": "material"` の印を付けて Flutter の訳（ja は「閉じる」）を取り込む。最小化・最大化・元に戻すは Flutter に同じ意味のキーが無いので、自前のキーとして英語と日本語だけにする（日本語は Windows の OS のボタンの名前と同じ「最小化」「最大化」「元に戻す」）。ほかの言語の窓では英語に戻り、`@@x-xylem-untranslated` に載る。Avalonia はボタンの名前を英語の固定の文字にし（`src/Avalonia.Controls/Chrome/WindowDrawnDecorations.cs` 455〜478 行目）、GPUI（Zed の `crates/platform_title_bar`）は名前を付けない
- **確かめ方:** §6.0.2「確かめ方」の層 5

### 13.2 XylemUI.Theme.Fluent

**目標:** Microsoft の **Fluent 2 のデザイントークン**（色・角丸・余白・タイポグラフィ・モーション・エレベーション）に準拠する。モーションのトークンは、8 つの長さ（`durationUltraFast` 50 ms 〜 `durationUltraSlow` 500 ms）と 9 つの 3 次ベジェのカーブ（`curveAccelerate*`・`curveDecelerate*`・`curveEasyEase*`・`curveLinear`）で、Core の `Curve` と `TimeSpan` の定数として持つ（§2.14「カーブ」）。WinUI 3 とピクセル単位で同一の見た目は約束しない。**全OSで同じ見た目**にし、OS ごとにネイティブ風へ切り替えることはしない。トークンは C# の静的な値として持つ。テーマ（ライト・ダーク・ハイコントラスト）の値の形、鍵、切り替え方、部品がテーマに付いていく形は、下の「テーマの土台」に書く。テーマの鍵は既定値を持たない（§2.13「値が無い時」）。この節の前の版は「既定値を持つ」と書き、§2.13 と食い違っていた（行 TH1 で直した。Issue #868）。

**テーマの土台（行 TH1。行は B1・B2 の Grill の 1 巡目で立てた、Issue #860。形は Grill の 4 巡目と 5 巡目、Issue #868・#872 と、設計の Grill、Issue #879 でオーナーが決定）:** 部品の行 B1〜B12 が、同じ形でテーマの見た目を被せるための土台である。決まったことは次のとおりで、下の各項に、どの Issue で決めたかを書く。

- テーマの値は、1 つの不変のオブジェクトを丸ごと差し替える。密度とアクセントの色も、その欄である（Issue #868）
- OS の見た目（明暗、ハイコントラスト、アクセントの色）は、Core の型と鍵として、ウィンドウが根で置く。行 LC1 のロケールと同じ形である（Issue #868）
- 部品は、部品ごとに Effect を 1 つ持ってテーマの変更に付いていく（Issue #872）
- §13.2 の「テーマの鍵は既定値を持つ」を、§2.13 の「値がシグナルの鍵は既定値を持たない」に合わせて直す（Issue #868。上の段落で直した）
- 型と鍵の置き場所、根で置く方法、Windows の読み方、ハイコントラストとアクセントの色と密度、トークンの元、部品の関数の形、Core に足す API、根の箱と題名の棒、部分木の明暗、切り替えの動き、密度の切り替えの割り当て（Issue #879 の Grill でオーナーが決定。それぞれ下の項）

**行 TH1 の手順:**

1. **スパイク:** `UISettings` を、WinRT の投影を使わずに NativeAOT で作って読めるか（`RoActivateInstance` と手で書いた vtable）、`GetColorValue` の `Foreground`・`Accent`・`AccentLight1〜3`・`AccentDark1〜3` が返るかを確かめる。あわせて、明暗とハイコントラストを切り替えた時に届くウィンドウのメッセージを実機で確かめる。OS のアクセントの色から Fluent のブランドの 16 段を作る規則（下の「アクセントの色」）は、このスパイクで読んだ 7 つの色を見て決めた（Issue #899 の Grill でオーナーが決定。`docs/benchmarks/th1-accent-ramp.md`）。題名の棒は、属性 `DWMWA_USE_IMMERSIVE_DARK_MODE` の文書の値 20 で実際に暗く見えるかを確かめる。文書に無い値 19 は Windows 10 の 1809〜1909 のためのものだったので、§1 の最も古い Windows が Windows 11 になった今は試さない（Issue #897 でオーナーが決定）。済んだものは Issue #888 の `docs/benchmarks/th1-os-appearance.md` にある。結果を `docs/benchmarks/` に記録し、変わる所があれば設計を直してから実装に入る（Issue #879 の Grill でオーナーが決定）
2. **実装:** Core（`SystemAppearance`、`WindowAppearance`、アプリが付ける属性 `WindowThemeAttribute` と包みを書く口 `WindowRoot.SetWrapper`、ホストへの窓の口 `WindowSurface`（`SetBackdrop`・`SetDarkTitleBar`）、`BorderPaint`、`WidthFraction`・`HeightFraction`、`MinWidth`）、Desktop と Testing（`WindowSurface` を根で置き、塗る色と題名の棒をホストと Platform に渡す。`HeadlessOptions.RootWrapper`）、Platform.Windows（OS の見た目の読み方、題名の棒）、Generators（`WindowTheme` からモジュール初期化子を書く、XYLEM010・011）、Theme.Fluent（トークンの生成、`FluentTheme`、`FluentRoot`、`RequestForWindow`、`ProvideVariant`）、計測の場面
3. **計測:** 下の「採らなかった形」の場面を本物の部品で測り直す

**テーマの値（Issue #868。置き場所と名前は Issue #879 の Grill でオーナーが決定）:**

```csharp
// XylemUI.Theme.Fluent
public sealed record FluentTheme
{
    public ThemeVariant Variant { get; }                  // Create が決める
    public Density Density { get; }                       // Create が決める
    public Color? Accent { get; }                         // Create が決める。null は Fluent の既定の段
    public required FluentColors Colors { get; init; }    // 中立の色、ブランドの色、状態の色、枠線の色（別名のトークン）
    public required FluentSpacing Spacing { get; init; }  // 余白と隙間。密度で変わる
    public required FluentSizes Sizes { get; init; }      // 部品の高さと線の太さ。密度で変わる（ボタンの高さは §13.1「ボタンの組」の推奨で変わりうる）
    public required FluentRadii Radii { get; init; }      // 角丸
    public required FluentTypography Typography { get; init; }   // 文字の組（body1・caption1・title1 など）
    public required FluentShadows Shadows { get; init; }  // エレベーションの影。明暗で変わる

    public static Context<IReadOnlySignal<FluentTheme>> Current { get; }   // テーマの鍵。既定値なし
    public static FluentTheme Create(ThemeVariant variant, Density density, Color? accent, HighContrastColors? contrast = null);
    public static void RequestForWindow(IReadOnlySignal<FluentTheme>? theme);          // 下の「窓のテーマ」
    internal static IReadOnlySignal<FluentTheme> UseForControl();                      // 部品が引く。TryUse で引き、無ければ属性を名指しして投げる
    public static Element ProvideVariant(ThemeVariant variant, Func<Element> body);   // 下の「一部だけ別のテーマ」
    public override string ToString();                    // JIT では値、NativeAOT の発行では型の名前。§0.1「record の文字」
}

public enum ThemeVariant { Light, Dark, HighContrast }
public enum Density { Standard, Compact }
```

- **1 つのオブジェクト:** 切り替えは、新しい `FluentTheme` を鍵のシグナルに入れることである。トークンごとのシグナルは持たない（下の「採らなかった形」の A）。比べた 3 つでは、Flutter の `ThemeData` が 1 つの不変のオブジェクトで、密度と色の組を欄に持つ（Flutter 3.47.8 の `packages/flutter/lib/src/material/theme_data.dart` 1184 行目の `visualDensity`、1201 行目の `colorScheme`）。zed のテーマも 1 つのオブジェクトで、丸ごと差し替える（zed v1.25.3 の `crates/theme/src/theme.rs` 322〜337 行目の `GlobalTheme` と `update_theme`）。Avalonia は、明暗ごとの資源の辞書を名前で引き、部品の設定ごとに `DynamicResource` で結ぶ（Avalonia 12.1.4 の `src/Avalonia.Themes.Fluent/Controls/Button.xaml` 14〜19 行目）。密度は `FluentTheme` の `DensityStyle`（Normal と Compact）で、Compact の辞書を先に引く（`src/Avalonia.Themes.Fluent/FluentTheme.xaml.cs` 10〜13・72〜77 行目）
- **作り方:** 明暗、密度、アクセントの色は `Create` でしか決めない。`accent` が null なら、Fluent の既定のブランドの 16 段（`brandWeb`）をそのまま使う。`ThemeVariant.HighContrast` で `contrast` が null なら `ArgumentNullException` を投げる（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）。`Light` か `Dark` に `contrast` を渡すと `ArgumentException` を投げる。渡した色はどの欄にも入らず、黙って捨てることになるからである。`FluentRoot` が渡す `SystemAppearance.Contrast` はハイコントラストが off の間は null で、`ProvideVariant` はハイコントラストの親をそのまま置くので、どちらもここで投げない（PR #929 でオーナーが決定）。`accent` のアルファは読まず、赤・緑・青だけで 16 段を作る。theme designer も 16 進の 6 桁だけを読み（`packages/react-components/theme-designer/src/colors/palettes.ts` 148〜153 行目の `hex_to_sRGB`）、OS のアクセントの色は不透明である（PR #929 でオーナーが決定）。この 3 つから、色の段階、余白、部品の高さが決まるので、`with` で 1 つだけを書き換えると、欄の間が食い違う。アプリが色や角丸を変える時は、トークンの組を `with` で差し替える（Flutter の `ThemeData.copyWith` と同じ使い方。`theme_data.dart` 1484 行目）
- **密度（Issue #879 の Grill でオーナーが決定）:** `Standard` と `Compact` の 2 つで、既定は `Standard` である。Avalonia の Fluent と同じ数である。Flutter はデスクトップで既定を compact にし（`theme_data.dart` 3252〜3256 行目）、zed は 3 つ（`crates/theme/src/ui_density.rs` 21〜32 行目、間隔の比は 0.75・1.0・1.25、37〜42 行目）を持つ。Fluent 2 のトークンのパッケージは密度を持たないので（下の「トークンの元」）、`Compact` の余白と部品の高さは Theme.Fluent が決める。値は、行 B1 の設計で WinUI の Compact の寸法を読んでから決める（Issue #879 の Grill でオーナーが決定）。WinUI の Compact の辞書はボタンの値を持たず（§13.1「ボタンの組」の S1）、行 B1 はボタンを `Compact` でも変えないと決めた（2026-12-05、Issue #996 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7430478673。§13.1「ボタンの組」の「Compact の値」）。TH1 が持つのは、`Density` の型と、切り替えで値が入れ替わる仕組みまでである。部品の行が値を決めるまで、`Create` は `Compact` でも `Density` に `Compact` を持ち、余白と部品の大きさは `Standard` のものを使う（PR #929 でオーナーが決定。値の 1 つのオブジェクトを密度ごとに持つ形は、Avalonia の Compact の辞書と同じである）
  - **高さの置き場所（PR #929 のレビューの後でオーナーが決定し、PR #997 の問い 5 で改めた）:** `FluentSizes` は手で書いた型で、生成した線の太さ `FluentStrokeWidths`（欄 `StrokeWidths`）を持つ。部品の高さはトークンのパッケージに無い。ボタンの高さは欄にせず、余白・中身の行の高さ・枠の幅から決め、`FluentSizes` には、アイコンだけのボタンの正方形の大きさ（24・32・40）を欄として密度ごとに足す（PR #997 の問い 5 で、部品の高さを欄にする形を改めた。§13.1「ボタンの組」の「高さの置き場所」）。`Compact` の余白は、生成した `FluentSpacing` と同じ欄の別の値なので、部品の行が手で書く部分の型（生成した型はどれも `partial`）に `Compact` の値を足す。行 B1 のボタンは `Compact` で変えないので、行 B1 が足す値は無く、アイコンだけのボタンの正方形の欄は 2 つの密度で同じ値になる。どちらも道具の出力の形を変えない
- **アプリのトークン:** アプリが自分のトークンを足す時は、自分の鍵（`Context<IReadOnlySignal<MyTokens>>`）を作って置く。鍵はオブジェクトなので（§2.13「鍵は文脈のオブジェクト」）、型で引く表は要らない
- **名前:** 型を `Theme` でなく `FluentTheme` にするのは、`XylemUI.*` の名前空間の中では `Theme` が名前空間 `XylemUI.Theme` に当たるからである（`Text` と同じ CS0118、§2.13「名前空間 `XylemUI.*` の中から `Text` を呼ぶ」）。型と鍵は Theme.Fluent に置く。Core はデザインを持たない（§2.9.1）

**トークンの元（Issue #879 の Grill でオーナーが決定）:** microsoft/fluentui の `packages/tokens`（`@fluentui/tokens` 1.0.0-alpha.24、MIT。リポジトリの `LICENSE`）を、コミット `1f59fc2121f828b57713915f6aa035b4e77c7d47`（2026-10-30。§2.14 のカーブと同じコミット）に固定する。`packages/tokens` は、このコミットの後、2026-11-12 の `f9720c35` まで変わっていない（`git diff` で確かめた）。下の行は、どれも `packages/tokens/src/` からの道のりで、このコミットで読んだ。道具（`tools/FluentTokensTool`、`tools/FluentIconsTool` と同じ扱い、§5.0.4）が TypeScript の値の表を読み、C# の静的な値を生成して、生成したもの（`src/XylemUI.Theme.Fluent/FluentTokens.g.cs`）をリポジトリに置く。

| 入るもの | ファイルと行 | `FluentTheme` のどこへ |
| --- | --- | --- |
| 中立の色の段（`grey` の 2〜99） | `global/colors.ts` 6〜57 行目 | 別名のトークンが引く。直には欄にしない |
| ブランドの色の 16 段（`brandWeb` の 10〜160） | `global/brandColors.ts` 3〜20 行目 | アクセントの色が無い時の既定の段 |
| ハイコントラストの 8 色（`hcCanvas` など） | `global/colors.ts` 128〜142 行目 | OS の 8 色に置き換える（下の「OS の見た目からテーマを選ぶ」） |
| 明の別名の色（184 個、`colorNeutralForeground1` など） | `alias/lightColor.ts` 7〜192 行目（`generateColorTokens(brand)`） | `Colors`（`Light`） |
| 暗の別名の色（184 個） | `alias/darkColor.ts` 7〜192 行目 | `Colors`（`Dark`） |
| ハイコントラストの別名の色（184 個） | `alias/highContrastColor.ts` 17〜202 行目 | `Colors`（`HighContrast`） |
| 状態の色（成功・警告・危険）と色の組 | 色の元は `global/colorPalette.ts`（41〜49 行目の `statusSharedColors`、82〜86 行目の `mappedStatusColors`）。状態の名前と色の対応は `statusColorMapping.ts`（`src/` の直下。success は green、warning は orange、danger は cranberry）。明・暗・ハイコントラストの欄は `alias/lightColorPalette.ts`・`darkColorPalette.ts`・`highContrastColorPalette.ts` | `Colors` の状態の欄 |
| 余白（`spacingHorizontal*`・`spacingVertical*`、0〜32 px の 11 段） | `global/spacings.ts` 4〜44 行目 | `Spacing`（`Standard`） |
| 線の太さ（1〜4 px） | `global/strokeWidths.ts` 3〜8 行目 | `Sizes.StrokeWidths` |
| 角丸（0〜40 px と円） | `global/borderRadius.ts` 3〜15 行目 | `Radii` |
| 文字の大きさ・行の高さ・太さ | `global/fonts.ts` 3〜36 行目 | `Typography` が引く |
| 文字の組（`body1` から `display` までの 17 個） | `global/typographyStyles.ts` 7〜110 行目 | `Typography` |
| 影（`shadow2`〜`shadow64` とブランドの影） | `utils/shadows.ts` 6〜15 行目。色は別名の `colorNeutralShadowAmbient`・`colorNeutralShadowKey`（`alias/lightColor.ts` 184〜185 行目など） | `Shadows` |
| 組み立て方 | `utils/createLightTheme.ts`・`createDarkTheme.ts`・`createHighContrastTheme.ts` 11〜33 行目 | `Create` が同じ順に組む |

- **別名の色の作り方:** 明と暗の別名の色は、ブランドの段（`brand[80]` など）と中立の段を引く関数である（`alias/lightColor.ts` 7 行目の `generateColorTokens(brand)`、たとえば 124 行目の `colorBrandBackground: brand[80]`）。道具は、この関数を「どの段を引くか」の表として C# に写し、`Create` が、アクセントの色から作った 16 段に当てて色を決める。表は道具が作るので、手で写さない
- **ハイコントラスト:** 別名の色のほとんどは 8 つの色を引く（`alias/highContrastColor.ts` 4〜14 行目の import）。行の末尾のコメントが CSS のシステムの色の名前を持つ（`Canvas`・`CanvasText`・`Highlight`・`HighlightText`・`ButtonFace`・`ButtonText`・`GrayText`・`LinkText`。たとえば 41・43・77・134 行目）。道具はこの名前で、OS の 8 色（Windows の `COLOR_WINDOW`・`COLOR_WINDOWTEXT`・`COLOR_HIGHLIGHT`・`COLOR_HIGHLIGHTTEXT`・`COLOR_3DFACE`・`COLOR_BTNTEXT`・`COLOR_GRAYTEXT`・`COLOR_HOTLIGHT`）に当てる。8 色を引かないものは、決まった値のまま写す。透明（`'transparent'`。110・117・121 行目の `colorSubtleBackground`・`colorSubtleBackgroundInverted`・`colorTransparentBackground`）、幕の半透明の黒（132 行目の `colorBackgroundOverlay: blackAlpha[50]`）、影の 8 つの色（194〜201 行目の `rgba(...)`）である
- **使わないもの:** 文字の書体（`global/fonts.ts` 38〜44 行目の `fontFamilyBase` は Web の並び）は使わず、§13.2「フォントとアイコン」の OS のフォントにする。モーション（`global/durations.ts`・`curves.ts`）は明暗で変わらないので、テーマの値に入れず静的な値で持つ（§2.14「カーブ」）。Teams と Office の段（`brandTeams` など）と、Teams 用の別名（`alias/teamsDarkColor.ts`）は使わない
- **ファイルの置き場所（PR #929 でオーナーが決定）:** アイコンの JSON と同じ形にする（§5.0.4「フォントの置き場所」）。道具が読む 17 個のファイル（上の表のファイルと、`sharedColorNames.ts`）を、`vendor/versions.lock` に 1 つずつ、固定したコミットの `raw.githubusercontent.com` の URL と SHA-256 で書く。`vendor/build.ps1` が取って確かめ、`vendor/out/fluent/tokens` に `packages/tokens/src/` からの道のりのまま置く。TypeScript のファイルはリポジトリに入れず、生成したものだけを入れる
- **読み方:** 道具は、各ファイルを全部、行ごとに読む。どの行も、読む行（要素、別名の色、テンプレート、上書き、影、名前）か、どのファイルにもあってよい行（空の行、コメント、import）か、固定したコミットのファイルにある JavaScript の枠の行（読む関数ごとに一覧で持つ。`reduce` の呼び出しや `return Object.assign(acc, …)` など）でなければ止まる。読まないオブジェクト（`fonts.ts` の書体、ほかの製品のブランドの段）は、閉じる行まで丸ごと飛ばす。人の色の組とパレットの人の色のテンプレートは、PR #1315 から読む（下の「色の組」）。ほかに、184 個でない別名の色のファイル、明と名前の組が違う暗かハイコントラストの色、コメントの CSS のシステムの色と引く定数が合わない行でも止まる。新しいコミットで `Object.assign(colorStatusTokens, …)` のような文が足されても、黙って落とさないためである（PR #929 のレビュー）
- **欄の名前（PR #929 でオーナーが決定）:** 生成した型（`FluentColors`・`FluentSpacing`・`FluentStrokeWidths`・`FluentRadii`・`FluentTypography`・`FluentShadows`。どれも `sealed partial record`）の欄は、トークンの名前を PascalCase にしたものである（`colorNeutralForeground1` は `ColorNeutralForeground1`、`borderRadius2XLarge` は `BorderRadius2XLarge`、`body1` は `Body1`、`shadow4Brand` は `Shadow4Brand`）。Fluent の文書、TypeScript、C# で同じ名前になる。Fluent v9 のアプリも `tokens.colorNeutralForeground1` と書く（`packages/tokens/src/tokens.ts` 5 行目）。`borderRadius2XLarge` は、接頭辞を残さないと C# の名前にならない
- **値の型の文字列（Issue #998 でオーナーが決定）:** テーマの値の型は record のままにして、値の等しさと `with` を残す。テーマを比べる所（OS の見た目のシグナルは、値が変わった時だけ知らせる。下の「OS の見た目」の「置き方」）と、アプリがトークンの組を `with` で差し替える使い方（上の「作り方」）に要るからである。`ToString` は、行 TH2 では手で書いて型の名前だけを返す形にした（`FluentColors` の値なら `"FluentColors"`）。行 TH3 で、ほかの record と同じく §0.1「record の文字」の形にした（Issue #1004 の Grill の 2 巡目の決定 2）: JIT では値の文字、NativeAOT の発行では型の名前を返す。コンパイラが作る `ToString` は `PrintMembers` を呼び、どのコードも呼ばなくても NativeAOT が `PrintMembers` と欄の名前の凍った文字列を残す。§0.1 の形では switch が切れた枝しか残らないので、NativeAOT は行 TH2 の形と同じくそれを落とす（行 TH3 の試しの 86 の型で同じ大きさ。この 15 の型でも、行 TH3 の実装の PR で、ThemeFollow の実行ファイルが行 TH2 の形と同じ 5,521,408 B、map の差は `Nullable<HighContrastColors>.ToString` を中に展開するかの +9 B だった。`docs/benchmarks/th3-record-switch.md` の「実装」）
  - **当てる型:** トークンの 6 つの型、`FluentTheme`・`FluentSizes`・`FluentShadow`・`FluentTextStyle`・`ButtonStyle`、Core の `SystemAppearance`・`HighContrastColors`・`Color`・`BoxShadow` である。トークンの 6 つの `ToString` は、生成した型の手で書く部分（`src/XylemUI.Theme.Fluent/FluentTokens.ToString.cs`）に置き、道具の出力の形は変えない
  - **色を文字にする時:** 色の文字は、JIT では値の文字、NativeAOT の発行では `"Color"` で、構成によって違う。そこで、色を文字で比べるコード（テストの描画の命令の一覧など）は、`ToString` に頼らず、`Color.Packed` か各成分を自分で書式にする（Issue #998 で決め、行 TH3 の後も変えない）。xUnit の `Assert.Equal` が失敗した時の文とデバッガの値の表示（`ToString` を呼ぶ所）は、行 TH3 の後は JIT で値を出す
  - **測った効果:** 上の 15 の型に当てた後で、`samples/ThemeFollow` を NativeAOT の Release で発行し、main（`315c5f5` と同じコードの `a639245`）と比べた。実行ファイルは 5,645,312 B から 5,583,872 B（−61,440 B）、ILC の map は −59,690 B（`PrintMembers` −25,163、凍った欄の名前 −31,920、`ToString` −2,420、スタックトレースの対応表 −187）だった。`vendor/out` は main の `vendor/versions.lock` で作ったもの
  - **残っているもの:** 当てた後の map にも、ほかの record の `PrintMembers` と `ToString` が残る。公開の record で 14,236 B（`AccessibilityInfo`・`SpanStyle`・`ClipCommand`・`GlyphKey` ほか 31 の型）、internal の record で 27,236 B（`LayoutStyle` の 2,386 B ほか）で、どちらもメソッドのコードだけの数である。公開の型の多くは、テストやデバッグで文字として読まれる（`Rect`、`Size`、表示リストの命令など）。行 TH3 が、これらを含む出荷するアセンブリのすべての record に §0.1「record の文字」の形を当てると決め、当てた（Issue #1004）。当てた後の ThemeFollow の map では、XylemUI の `PrintMembers` は 0 B である
  - **採らなかった形:** ふつうの struct にして等しさを手で書く形と、参照で比べる形（`docs/design-decisions.md`「デザインシステム / Gallery」の TH2）
- **半透明の色（PR #929 でオーナーが決定）:** `rgba(...)` のアルファは、255 を掛けて最も近い整数に丸め、ちょうど半分は 0 から遠い方にする（`0.12` は 31、`0.5` は 128）。`'transparent'` は透明の黒、`'#00000000'` は 8 桁の 16 進として読む
- **色の組（PR #929 でオーナーが決定。人の色は行 B11 で足した）:** `Colors` に入る色の組は、状態の 7 色（`statusSharedColors` の red・green・darkOrange・yellow・berry・lightGreen・marigold。`colorPalette{Red,…}*` の 66 個）、人の 28 色（`personaSharedColors`、`global/colorPalette.ts` 51〜80 行目。`colorPalette{DarkRed,…}*` の 84 個）、状態の色（`colorStatus{Success,Warning,Danger}*` の 32 個）である。PR #929 は状態の色の組だけを入れ、人の 28 色は、それを使う部品と一緒に入れると決めた。その部品は §13.1 の行 B11 の人のアイコン（Avatar）で、Fluent v9 の Avatar は名前から選ぶ色にこの組を使う（`packages/react-components/react-avatar/library/src/components/Avatar/useAvatarStyles.styles.ts` 262〜478 行目に 90 個）。行 B11 の実装の 1 つ目（PR #1315）が、明・暗・ハイコントラストのそれぞれに 84 個（28 色 × `Background2`・`Foreground2`・`BorderActive`）を道具に足した（§13.1「そのほかの組」）
- **ライセンス（PR #929 でオーナーが決定）:** トークンの値は fluentui の MIT で、リポジトリの `LICENSE` を `src/XylemUI.Theme.Fluent/LICENSE-FluentUI.txt` に置いた（アイコンの `LICENSE-FluentSystemIcons.txt` と同じ形）。ブランドの 16 段の色の変換（`CieLab`）は、theme designer の `colors/csswg.ts` を写したもので、そのファイルの元は CSS Color 4 の見本のコード（`drafts.csswg.org/css-color-4/conversions.js`。W3C Software and Document License）と、色域に収める関数（Lea Verou の `css.land` の `lch/lch.js`。MIT）である。曲線の点の取り方（`BrandRamp`）は `colors/geometry.ts` を写したもので、そのファイルは関数の多くを three.js（MIT）から移したと書く。この 3 つの表示を `src/XylemUI.Theme.Fluent/LICENSE-ColorConversions.txt` に置く（§9。three.js は PR #929 のレビュー）

**テーマの鍵（Issue #868。根で置く方法は PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）:** `FluentTheme.Current`（`Context<IReadOnlySignal<FluentTheme>>`）は、既定値を持たない。置かれていない所で `Use` を呼ぶと、`Context` の `InvalidOperationException` を投げる（§2.13「値が無い時」）。Theme.Fluent の部品は `TryUse` で引き、値が無ければ、`[assembly: WindowTheme(typeof(FluentRoot))]` と `HeadlessOptions.RootWrapper` を名指しする文の `InvalidOperationException` を投げる。

- **根で置くもの（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）:** `XylemUI.Desktop` と `XylemUI.Testing` は Theme.Fluent を参照しない（§2.9.1 の依存の向き）。根の包みは、アプリが選んだ時だけ付く。アプリは自分のアセンブリに `[assembly: WindowTheme(typeof(FluentRoot))]` を書く。`WindowThemeAttribute` は Core の型で、渡す型は `public static Element Wrap(Func<Element> root)` を持つ。アプリ（出力が実行ファイルのアセンブリ）では、Source Generator が、既定のキーの行（§7「既定のキーと動作」の「既定の行を足す所」）と同じモジュール初期化子で `WindowRoot.SetWrapper(FluentRoot.Wrap)` を呼ぶ。呼ぶのは初期化子の最後で、既定のキーの行を登録した後である（Issue #907 でオーナーが決定）。`WindowRoot.SetWrapper` は Core の公開の口で、プロセスに 1 回だけ書ける（別の包みの 2 回目は `InvalidOperationException`。同じメソッドの 2 回目は下の「包みは 1 つ」）。包みは最初の窓が開く前に書く（モジュール初期化子が書く）。デスクトップの窓が `Mount` で包みを読むと（`XylemApp.OpenWindow` が窓ごとに 1 度 `WindowRoot.ReadWrapper` を呼ぶ）、読んだ印が付き、その後の `SetWrapper` は、包みが無かった時も、「包みは最初の窓より前に書く」と書いた `InvalidOperationException` を投げる。開いた窓が包まれないまま、テーマの値を読む部品が後で落ちるのを、書いた所で止めるためである。ヘッドレスのアプリは包みを読まないので、印を付けない。値と印は 1 つの不変の値にまとめて `Interlocked.CompareExchange` で入れ替え、どのスレッドのモジュール初期化子とも食い違わない（Issue #907 でオーナーが決定）。包みは、`Mount` が渡す「根の関数を走らせる関数」をちょうど 1 度呼ぶ。2 度目の呼び出しは、根の関数をもう 1 度走らせる前に `InvalidOperationException` を投げ（親の無いノードを木に残さない）、呼ばずに戻った包みは、戻った後で `Mount` が `InvalidOperationException` を投げる。どちらも、包みが投げた時と同じく、根の Scope を残さず `UiTree.Current` を戻す（Issue #907 でオーナーが決定）。読むのはデスクトップのホスト（`XylemApp.Run` の窓の `Mount`）だけで、ロケールと OS の見た目を置いた内側で包みを呼び、その中でアプリの根の関数を呼ぶ。`XylemApp.OpenWindow` が `WindowRoot.ReadWrapper()` を読んで窓の核の `Mount` に渡す配線は、行 TH1 の 2 つ目の PR が入れる。値を書く生成器（3 つ目の PR）より先に入るが、値が無い間は包まないので、Windows の振る舞いは変わらない（Issue #907 でオーナーが決定）。行 MW1 からは、`XylemApp.OpenWindow` と `Window` の要素で開いたどの窓の `Mount` も読む（§6.0.1「テーマの根の包み」）。Theme.Fluent を参照するだけ（アイコンだけを使う `benchmarks/XylemUI.E2E` など）では何も包まず、トークンとテーマの型はトリミングで落ちる
  - **前の決定を改めた:** Issue #879 の 1 巡目は、Theme.Fluent が自分の包みを属性で示し、参照するだけで登録される形と、包みを依存の順に重ねる形を決めていた。PR #882 のレビューで、参照だけで包むとアイコンだけを使うアプリも包まれてトークンが残ること、包みが 2 つあると窓の背景と題名の棒の持ち主が 2 つになることが分かり、オーナーが改めた（`docs/design-decisions.md`「デザインシステム / Gallery」の TH1 の Rejected）
  - **包みは 1 つ:** 窓の背景と題名の棒を持つ包みは 1 つである。アプリのアセンブリに `WindowTheme` が 2 つあれば、生成器がビルドのエラー XYLEM010 を出す。XYLEM010 は 1 つだけで、2 つ目の属性の場所に出し、文は名指されたすべての型を挙げる（Issue #907 でオーナーが決定）。属性は `AllowMultiple = true` にする。既定の `false` では 2 つ目がコンパイラの CS0579 になり、XYLEM010 の出る場面が無いからである（Issue #907 でオーナーが決定）。属性が 2 つの時は、どちらの `Wrap` も `SetWrapper` に渡さない。行 PL1 の XYLEM008 がどのホストも登録しないのと同じである（Issue #907 でオーナーが決定）。2 つのうち 1 つが無効な時は、両方の診断を出す。XYLEM010 は 2 つ目の属性の場所で両方の型を名指し、XYLEM011 は無効な方の属性の場所に出る（Issue #907 でオーナーが決定）。渡した型に `Wrap` が無ければ XYLEM011（エラー）である。`Wrap` は、static で、抽象でも仮想でもなく（インターフェースの `static abstract` と `static virtual` は、インターフェースの名前からは呼べない）、ジェネリックでなく、`Func<Element>` を値で 1 つ受けて `Element` を返し、アプリのアセンブリから呼べればよい。型は null 許容の注釈を見ずに比べる（`Func<Element>? root` も通す。PR #942 のレビュー）。引数が名前のある型でない属性（`typeof(T[])`、`null`）も、飛ばさずに XYLEM011 にし、XYLEM010 の数に入れる（PR #942 のレビュー）。アプリ自身の internal の型の internal の `Wrap` も通す。XYLEM007 の `AddDefaults` と同じ判定である（Issue #907 でオーナーが決定）。実行ファイルでないアセンブリに書いた属性は、何も起こさない。番号は `src/XylemUI.Generators/ActionTableGenerator.cs` の XYLEM001〜007 の続きで、XYLEM008 と 009 は行 PL1 のもの（PR #883）である。重ねる順は無い。同じメソッドの `SetWrapper` の 2 回目は、窓が読んだ後でも何もしない。アプリの実行ファイルを参照するテストの実行ファイルでは、両方に同じ `[assembly: WindowTheme]` があり、2 つのモジュール初期化子が同じ `Wrap` を書くためである。同じかどうかはデリゲートの等しさ（同じメソッドと同じ対象）で決める。別のメソッドの 2 回目（違うテーマを選んだ 2 つの実行ファイル）は、窓が読む前でも後でも `InvalidOperationException` を投げる（Issue #907 でオーナーが決定）
  - **ヘッドレスとテスト:** `HeadlessApp` は `WindowRoot.SetWrapper` の値を読まない。テストは `HeadlessOptions.RootWrapper`（`Func<Func<Element>, Element>?`、既定は null で包まない）で包みを渡す（`new HeadlessOptions { RootWrapper = FluentRoot.Wrap }`）。xUnit v3 のテストのプロジェクトも実行ファイルなので、生成器が書いた値がテストのプロセスに残っても、テストの結果は変わらない。生成器の振る舞い（1 つ、2 つ、`Wrap` が無い、ライブラリ）は `XylemUI.Generators.Tests` で確かめる
  - **比べた 3 つ:** どれも、アプリがテーマを選んで根に置く。Flutter はアプリが `MaterialApp` を書き、その `theme`・`darkTheme`・`highContrastTheme`・`themeMode`（`packages/flutter/lib/src/material/app.dart` 425・447・460・502 行目）から選んだテーマを、子の上に `Theme` か `AnimatedTheme` で置く（1019〜1020・1056〜1065 行目）。Avalonia はアプリの資源か書式に `FluentTheme` を書く（ControlCatalog の `samples/ControlCatalog/App.xaml` 32 行目）。zed はアプリの初期化で `theme::init` を呼び、テーマを置く（`crates/theme/src/theme.rs` 125〜145 行目）
- **`FluentRoot.Wrap` がすること:** ウィンドウの OS の見た目のシグナルを `SystemAppearance.Current.Use()` で引き、窓のテーマを作る `Computed` を、テーマの鍵に置く。窓のテーマは、アプリが窓に求めたテーマ（下の「窓のテーマ」）があればそれ、無ければ OS の見た目から作ったテーマである（下の「OS の見た目からテーマを選ぶ」）
- **窓のテーマ（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）:** アプリは、根の関数の中（またはその窓の木のハンドラや Effect の中）から `FluentTheme.RequestForWindow(IReadOnlySignal<FluentTheme>? theme)` を呼び、その窓のテーマを求める。値は窓ごとで、`FluentRoot.Wrap` が窓ごとに作る `Signal<IReadOnlySignal<FluentTheme>?>` に入る（Theme.Fluent の中の鍵で引く）。2 回目の呼び出しは前の値を置き換える。null を渡すと、OS の見た目から作ったテーマに戻る。包みの無い窓で呼ぶと、`WindowTheme` の属性を名指しする `InvalidOperationException` を投げる。求めたテーマは、根の箱の背景と文字の色、題名の棒、窓の中のすべての部品に効く。Avalonia の窓の `RequestedThemeVariant`（`src/Avalonia.Controls/TopLevel.cs` 401〜406 行目）に当たる。Avalonia も、求めた値が `Default` なら OS の値に戻る（`src/Avalonia.Base/Styling/ThemeVariant.cs` 87〜99 行目）
- **根の箱（Issue #879 の Grill でオーナーが決定）:** `FluentRoot.Wrap` は、アプリの根の要素を窓いっぱいの箱で包み、その箱の背景と文字の色を、部品と同じ Effect 1 つで窓のテーマ（下の「窓のテーマ」）に合わせる。窓いっぱいにするのは、Core の公開の `WidthFraction(1)` と `HeightFraction(1)` である（§2.13「割合の幅と高さ」。Core の内部を Theme.Fluent に見せない、Issue #907 でオーナーが決定）。箱の背景はトークン `colorNeutralBackground1`、文字の色は `colorNeutralForeground1` で、Fluent v9 の `FluentProvider` が根に塗る 2 つと同じである（microsoft/fluentui `1f59fc2` の `packages/react-components/react-provider/library/src/components/FluentProvider/useFluentProviderStyles.styles.ts` 13〜20 行目。Issue #907 でオーナーが決定）。ホストが木の前に塗る色（§2.13「木の後ろの色は白」）は、この箱の背景の色を使う。根の包みの Effect は、その色を `WindowSurface.SetBackdrop(Color)` でホストに知らせる。`WindowSurface` は Core の型で、ウィンドウが根で置く鍵 `WindowSurface.Current`（`Context<WindowSurface>`、既定値なし）で引く。デスクトップのホストは次のフレームからその色で塗り、ヘッドレスのホストは受けた値を持ってテストに見せる。行 TH1 の 2 つ目の PR の `WindowSurface` は、受けた最後の値を持つだけである。デスクトップのホストが背景の色と題名の棒を塗るのは 5 つ目の PR で、それまでデスクトップの窓は値を読まない（Issue #907 でオーナーが決定）。ヘッドレスでは、`HeadlessApp.Backdrop`（`Color?`、まだ受けていなければ null）と `HeadlessApp.DarkTitleBar`（`bool?`、同じ）が、最後に受けた値である。`HeadlessApp` がホストの状態をプロパティで見せるのと同じ形にする（PR #929 でオーナーが決定。行 TH1 の 2 つ目の PR）。Mica を使う窓（下の「Mica と Acrylic」）では、箱の背景を塗らない。同じ Effect は、箱の文字の色を `WindowSurface.SetForeground(Color)` で窓に知らせ、窓はポップアップの根の文字をこの色から始める（§13.1 の行 B6 の「Fluent のツールチップ」の「ポップアップの文字の色」）
- **題名の棒（Issue #879 の Grill でオーナーが決定）:** Windows では、窓のテーマが `Dark` なら `DwmSetWindowAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE, TRUE)` を、`Light` なら `FALSE` を設定する（learn.microsoft.com の「Support Dark and Light themes in Win32 apps」。この文書は属性の値を 20 とする）。値 20 はビルド 22000 から使えるので（learn.microsoft.com の「DWMWINDOWATTRIBUTE」）、§1 の最も古い Windows でいつも使える。文書に無い 19 で試し直す道は持たない（Issue #897 でオーナーが決定）。ハイコントラストでは、`COLOR_WINDOW` が暗ければ `TRUE` にする。暗いかは、根の箱の背景（ハイコントラストのテーマでは `colorNeutralBackground1` が OS の `Window` の色、上の「トークンの元」の「ハイコントラスト」）に、下の「Windows で読むもの」と同じ Microsoft の明るさの式を当て、$5G + 2R + B \le 8 \times 128$（1,024）なら暗とする。式は文書の `IsColorLight` の `((5 * G) + (2 * R) + B) > (8 * 128)` の否定で、ちょうど 1,024 は暗である（https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-windows-themes 。2026-11-21 に頁で確かめた。頁はこの式を前景の色に当て、前景が明るければ暗いモードと読む。ここでは同じ式を背景の色に当てる。Issue #907 でオーナーが決定）。題名の棒の明暗は、明と暗ではテーマの明暗（`Variant`）に従い、背景の色は見ない。ハイコントラストでだけ背景の色を見る。そのため、`with` で `colorNeutralBackground1` を白に差し替えた暗のテーマでも題名の棒は暗く、黒に差し替えた明のテーマでも明るい（`FluentRootTests.Wrap_ReplacedBackground_TheTitleBarFollowsTheVariant`。PR #950 のレビューの指摘）。`FluentRoot.Wrap` の Effect が `WindowSurface.SetDarkTitleBar(bool)` で明暗を知らせ、ホストが Platform のウィンドウに渡す。渡す口は、ウィンドウの段の契約 `IPlatformWindow` の `void SetDarkTitleBar(bool dark)` である（§6.0。PR #929 でオーナーが決定）。Avalonia も、窓の実装の口（`src/Avalonia.Controls/Platform/ITopLevelImpl.cs` 152 行目の `SetFrameThemeVariant`）で受け、Windows の実装が属性 20 を設定する（`src/Windows/Avalonia.Win32/WindowImpl.cs` 940〜955 行目）。この口は、行 PL1 の窓の契約の PR ではなく、行 TH1 の 5 つ目の PR（#986）で足した。根の箱の色は、窓の核が `WindowFrames` の背景の色として持つ
- **アプリが選ぶ時:** 明暗を OS によらず決める、密度やアクセントの色を変える、自分のトークンを使う、自分のハイコントラストのテーマを使う時は、アプリが自分のシグナルを作り、上の `FluentTheme.RequestForWindow` で窓に求める。`FluentTheme.Current.Provide(自分のシグナル, …)` は部分木だけのためのもので、その中の部品には効くが、窓の背景と題名の棒には届かない（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）。近い方が勝つ（§2.13）。ウィンドウの OS の見た目のシグナルに書き込む口は足さない。ロケールと同じく、OS の変更とアプリの書き込みのどちらが勝つかを決めることになるからである（§4.11「差し替え」）

**OS の見た目（Core。Issue #868。型と鍵の形は Issue #879 の Grill でオーナーが決定）:**

```csharp
// XylemUI.Core
public readonly record struct SystemAppearance(
    ColorScheme Scheme,              // 明か暗か
    bool HighContrast,               // ハイコントラストが on か
    Color? Accent,                   // OS のアクセントの色。読めなければ null
    HighContrastColors? Contrast)    // ハイコントラストが on の時の OS の色。off なら null
{
    public static Context<IReadOnlySignal<SystemAppearance>> Current { get; }   // 既定値なし。ウィンドウが根で置く
    public override string ToString();   // JIT では値、NativeAOT の発行では型の名前。§0.1「record の文字」
}

public enum ColorScheme { Light, Dark }

// Windows 10 と 11 が対応する 8 つのシステムの色（GetSysColor の文書の「Windows 10/11 system colors」）
public readonly record struct HighContrastColors(
    Color Window, Color WindowText, Color Hotlight, Color GrayText,
    Color Highlight, Color HighlightText, Color ButtonFace, Color ButtonText)
{
    public override string ToString();   // JIT では値、NativeAOT の発行では型の名前。§0.1「record の文字」
}
```

- **値の型の文字列（Issue #998 でオーナーが決定）:** `SystemAppearance` と `HighContrastColors` も record のままにする。`ToString` は行 TH2 で型の名前を返す形にし、行 TH3 で §0.1「record の文字」の形（JIT では値、NativeAOT の発行では型の名前）にした（上の「トークンの元」の「値の型の文字列」）。値の等しさは、`WindowAppearance` のシグナルが同じ値を知らせないために要る。`with` は、テストが 1 つの欄だけを変えた値を作るのに使う。Counter の NativeAOT の map では、この 2 つの型の record のメンバーが 2,985 B だった（`docs/benchmarks/th1-windows-host.md`）。そのうち `PrintMembers` と `ToString` が 1,104 B（774 B と 330 B）である

- **置き方:** 行 LC1 の `WindowLocale`（`src/XylemUI.Core/Localization/WindowLocale.cs`）と同じ形の internal の `WindowAppearance` を Core に置く。ホストがウィンドウごとに 1 つ作り、根の関数を `SystemAppearance.Current.Provide` で包み、OS が変わったら `Update` で入れ直す。シグナルは、値が変わった時だけ知らせる。`HighContrast` と `Contrast` が食い違う値（on で色が無い、off で色がある）は、値を受ける所（`WindowAppearance` を作る時と `Update`、窓の核の `Mount` と `SetSystemAppearance`、`HeadlessApp.StartAsync` の `HeadlessOptions.SystemAppearance` と `HeadlessApp.SetSystemAppearance`）で `ArgumentException` を投げる。食い違った値を通すと、`FluentTheme.Create` が `Light` か `Dark` に渡された色で投げ、原因から離れた所で止まるからである（Issue #907 でオーナーが決定）
- **Windows で読むもの（Issue #879 の Grill でオーナーが決定）:** 明暗は、WinRT の `UISettings.GetColorValue(UIColorType.Foreground)` の色が明るければ暗にする。明るさの式は Microsoft の文書のもの（`((5 * G) + (2 * R) + B) > (8 * 128)`。learn.microsoft.com の「Support Dark and Light themes in Win32 apps」、https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/ui/apply-windows-themes ）である。アクセントの色は `UIColorType.Accent` で読む（Avalonia も同じ、`src/Windows/Avalonia.Win32/Win32PlatformSettings.cs` 50〜51 行目）。ハイコントラストは `SystemParametersInfo(SPI_GETHIGHCONTRAST)` の `HIGHCONTRAST.dwFlags` の `HCF_HIGHCONTRASTON`（learn.microsoft.com の「HIGHCONTRASTW」）で読み、on の時は 8 つの色を `GetSysColor` で読む（`COLOR_WINDOW`・`COLOR_WINDOWTEXT`・`COLOR_HOTLIGHT`・`COLOR_GRAYTEXT`・`COLOR_HIGHLIGHT`・`COLOR_HIGHLIGHTTEXT`・`COLOR_3DFACE`・`COLOR_BTNTEXT`。learn.microsoft.com の「GetSysColor」は、Windows 10 以降ではほかの番号に対応しないと書く）。ハイコントラストの時の明暗は、`COLOR_WINDOWTEXT` が明るければ暗にする
- **WinRT の呼び方:** `UISettings` は、WinRT の投影（CsWinRT）を使わずに、`RoActivateInstance` と手で書いた vtable で呼ぶ（`.cursor/rules/interop.mdc`。Avalonia も自前の `NativeWinRTMethods.CreateInstance` で作る、同じファイルの 50 行目）。NativeAOT で動くことは、上の「行 TH1 の手順」の 1 のスパイクで確かめた（`docs/benchmarks/th1-os-appearance.md`）。作れない時は、明、アクセントの色なしとして読む（§11.2）。この道は古い Windows のためのものではない。`RoActivateInstance` は Windows 11 でも HRESULT で失敗を返しうる呼び出しで、OS の見た目を読めないだけでアプリを止めないためである
- **読み直す時（Issue #879 の Grill でオーナーが決定）:** ほかの設定と同じく、`WM_SETTINGCHANGE` のたびに読み直す。`WM_SYSCOLORCHANGE` と `WM_DWMCOLORIZATIONCOLORCHANGED` でも読み直す（`WM_DWMCOLORIZATIONCOLORCHANGED` は Issue #897 でオーナーが決定）。手順の 1 のスパイク（`docs/benchmarks/th1-os-appearance.md`）では、最初に届くメッセージは、明暗では `WM_SETTINGCHANGE`（lParam が `"ImmersiveColorSet"`）、ハイコントラストでは `WM_SYSCOLORCHANGE`、アクセントの色では `WM_DWMCOLORIZATIONCOLORCHANGED` だった。どれも、届いた時点で値はもう新しかった。アクセントの色の `"ImmersiveColorSet"` は、最初の `WM_DWMCOLORIZATIONCOLORCHANGED` の約 0.3 秒後（307・308・290 ms）に届く。DWM のメッセージで読み直さないと、アクセントの色の変化が約 0.3 秒遅れて見える
  - **同じ値はまとめる:** 1 回の切り替えで、メッセージは最大 10 個届く。読み直した値が前と同じなら何もしない（シグナルは値が変わった時だけ知らせる。上の「置き方」）
  - **`ColorValuesChanged` は使わない:** Microsoft の文書の例は `UISettings.ColorValuesChanged` で知るが、スパイクでは 31 回とも UI スレッドでないスレッドで呼ばれた。ウィンドウのメッセージだけで同じ変化がすべて分かる
- **macOS と Linux:** OS の見た目を読むのは、行 D6（Windows と macOS の OS 統合の Grill）と、その後の OS の行である。行 TH1 は Windows だけを読む（Issue #879 の Grill でオーナーが決定）。読まない OS のホストは、明、ハイコントラストなし、アクセントの色なしを置く
- **ヘッドレス:** OS を読まず、`HeadlessOptions.SystemAppearance`（既定は明、ハイコントラストなし、アクセントの色なし）を使う。テストは `HeadlessApp.SetSystemAppearance` で変える（`SetSystemLocales` と同じ形）
- **比べた 3 つ:** どれも、OS の見た目をデザインシステムより下の層に置く。Flutter は `MediaQueryData` の `platformBrightness` と `highContrast`（`packages/flutter/lib/src/widgets/media_query.dart` 481・652 行目）で、`highContrast` は iOS と Android でしか更新しないと書く（650〜651 行目）。zed は `SystemAppearance` をアプリに 1 つ持ち（`crates/theme/src/theme.rs` 159〜161・196〜201 行目）、ウィンドウの見た目が変わると入れ直してテーマを読み直す（`crates/workspace/src/workspace.rs` 2062〜2068 行目）。GPUI の `WindowAppearance` は明暗の 4 つだけで、ハイコントラストを持たない（`crates/gpui/src/platform.rs` 2740〜2761 行目）。Avalonia は `PlatformColorValues`（`src/Avalonia.Base/Platform/PlatformColorValues.cs` 26〜44 行目）で、Windows のハイコントラストを、配色の名前で明か暗に写すだけで、OS の色を持たない（`Win32PlatformSettings.cs` 54〜71 行目）。XylemUI は、要件 5（ハイコントラスト対応、§1）のために、OS の色を値に持つ

**OS の見た目からテーマを選ぶ（Issue #879 の Grill でオーナーが決定）:** `FluentRoot.Wrap` の `Computed` は、OS の見た目から次のように選ぶ。

- `HighContrast` が on なら、`ThemeVariant.HighContrast` にする。色は、トークンのハイコントラストの別名の色を、OS の 8 つの色に当てて作る（上の「トークンの元」の「ハイコントラスト」）。利用者の選んだ色を使うためである。アプリは、自分のハイコントラストのテーマのシグナルで包めば、それを使える
- そうでなければ、`Scheme` が暗なら `Dark`、明なら `Light` にする
- **アクセントの色:** OS のアクセントの色を使い、無ければ Fluent の既定のブランドの段（`brandWeb`）を使う。OS の色から 16 段を作る規則は、下の「ブランドの 16 段の作り方」に書く
- **ブランドの 16 段の作り方（Issue #899 の Grill でオーナーが決定）:** `Create` は、`accent` の 1 色をキーにして 16 段を作る。曲線は Fluent の theme designer のもの、各段の明度は `brandWeb` のものである。OS の 7 色のうち使うのは `Accent` だけで、`AccentLight1〜3`・`AccentDark1〜3` は読まない。計算の元は、microsoft/fluentui のコミット `1f59fc2`（上の「トークンの元」と同じ）の `packages/react-components/theme-designer/src/` である。下の行はこのディレクトリからの道のりで、このコミットで読んだ。値と確かめた結果は `docs/benchmarks/th1-accent-ramp.md` にある
  1. **色の空間:** CIE Lab で計算し、白は D50（$X_w = 0.96422$、$Y_w = 1$、$Z_w = 0.82521$）である。キーの sRGB（D65）は、成分を 255 で割って線形にし、XYZ にして、Bradford の行列で D50 に移してから Lab にする。出す時は逆の順にたどる（`colors/csswg.ts` 69〜130 行目の sRGB の線形化と行列、359〜384 行目の D65 と D50 の移し、388〜449 行目の Lab と LCH）
  2. **曲線:** キーの Lab を $(L_k, a_k, b_k)$ とする。Lab の中の 2 本の 2 次ベジェを使い、1 本目は黒 $(0, 0, 0)$ からキー、2 本目はキーから白 $(100, 0, 0)$ を結ぶ。制御点は、1 本目が $(L_k (1 - c_d), a_k, b_k)$、2 本目が $(L_k + (100 - L_k) c_l, a_k, b_k)$ で、$c_d = 2/3$、$c_l = 1/3$ とする（`colors/palettes.ts` 176〜193 行目の `curvePathFromPalette`。値は `utils/getBrandTokensFromPalette.ts` 27 行目の既定。PR #900 でオーナーが決定）。theme designer の画面の「Vibrancy」は、この 2 つを同じ値にする入力で、既定は 0 である（`Context/ThemeDesignerContext.tsx` 74〜80 行目、`components/Sidebar/Form.tsx` 103・116 行目）。0 は使わない。キーを `brandWeb` の段 80 にすると、0 ではキーより明るい段の彩度が早く落ち、`brandWeb` との色差（CIE76 の ΔE）が最大 18.7 になる。2/3 と 1/3 なら最大 10.9 である。色相のねじれ（画面の「Hue Torsion」）は 0 で、色相を回す段（`palettes.ts` 163〜168 行目）は省く。0 の時は、省いても結果は同じである（4,105 個のキーの 65,680 段で確かめた）
  3. **点:** 1 本ごとに $t = i / 24$（$i = 0, 1, \ldots, 24$）の 25 点を取り、2 本を続けて並べる。続けて同じ値の点は 1 つにする（`colors/geometry.ts` 51〜57・186〜205 行目。24 は `palettes.ts` 129 行目の、ねじれが 0 の時の値）
  4. **各段の明度:** 段 $s$ の目標は、`brandWeb` の段 $s$（`packages/tokens/src/global/brandColors.ts` 3〜20 行目）の 16 進を、1 の変換で Lab にした $L^*$ である。値は次のとおりで、道具がトークンと同じく固定したコミットの値から求め、生成した C# に定数として置く。定数は小数 10 桁に丸めて書く。`Math.Pow` と `Math.Cbrt` の最後の桁は数学のライブラリで違い、固定した `csswg.ts` を Node v22 で動かすと、16 の目標のうち 7 つで Windows と最後の桁が違った（段 80 は `44.14896900820197` と `…196`。PR #929 のレビュー）。どの目標も、小数 10 桁の 2 つの値の中間から 191 ulp 以上離れているので、どの数学のライブラリでも同じ 10 桁になり、生成したファイルは道具を動かした所に依らない。丸めは目標を最大 5×10⁻¹¹ 動かす。赤が 0・1・16・17・…・240・241 で緑と青がすべての 2,097,152 個のキー（33,554,432 段）で比べると、小数 6 桁に丸めた目標では 83 段の 16 進が変わり、小数 10 桁では 0 段だった（PR #929 のレビューの後の確かめ。numpy で写した同じ計算）。16 進が変わるのは、段の色の成分が `floor(256 x)` の境のごく近くにある時だけで、その数は目標を動かす大きさに比例する。10 桁の動きは 6 桁の 1 万分の 1 なので、すべてのキー（268,435,456 段）で変わる段は、見込みで 0.07 段である。すべてのキーで 0 であることは確かめていない。道具は、1 の変換に `colors/csswg.ts`（69〜130・359〜384 行目）と同じ行列の値を使う。よく使われる 7 桁の行列（Lindbloom の表）では、小数 4 桁目が変わる（段 80 は 44.1486 になる。PR #900 のレビュー）。段の取り出しの結果は変わらないが、定数のテストが記録の値と合わなくなる。10 は 6.8804、20 は 12.5995、30 は 17.6508、40 は 23.3234、50 は 28.6248、60 は 34.0902、70 は 38.4971、80 は 44.1490、90 は 54.0170、100 は 62.8844、110 は 67.6112、120 は 72.0205、130 は 77.9129、140 は 84.0472、150 は 89.5312、160 は 95.4287。theme designer は、この代わりに色相ごとの表（`colors/hueMap.ts` 36 行目）から目標を作る。青では $L^*$ が 0.9〜86.0 になり、暗の `colorBrandForeground1`（`brand[100]`）が `#292929` の上で対比 3.75 になる。そのため、theme designer は暗のこのトークンを `brand[110]` に替える（`utils/getOverridableTokenBrandColors.ts` 70〜75 行目）。XylemUI は、固定したトークンの対応（`brand[100]`）をそのまま使う
  5. **取り出し:** 段を 10 から 160 の順に進める。点の番号を、次の点の $L$ が目標以上になるまで進め、その 2 点の間を、目標の $L$ で Lab の 3 つの成分とも線形に補間する（`palettes.ts` 101〜117 行目）。目標はどれも 6.88〜95.43 で、0 と 100 の間にあるので、補間の分母は 0 にならない
  6. **色域と丸め:** sRGB の外に出た色は、$L$ と色相を保ち、$C$ を二分探索で縮めて縁に置く。幅 0.0001 まで探し、各成分が $-0.000005$〜$1.000005$ の内を中とする（`colors/csswg.ts` 736〜774 行目）。16 進には、各成分 $x$ を $\lfloor 256 x \rfloor$ にして、0 未満を 0、$x \ge 1$ を 255 にする（`palettes.ts` 135〜142 行目）。丸めのため、段の $L^*$ は目標から最大 0.35 ずれる
  - **色の無いキー:** 灰・黒・白のキーは、3 つとも同じ灰色の 16 段になる。$a_k$ と $b_k$ がほぼ 0 なので、曲線は $L^*$ の軸を通る。黒では 1 本目が 1 点に縮み、白では 2 本目を使わないが、どちらも上の手順のままで、特別な扱いは要らない
  - **対比:** Fluent の別名の色が組む 4 組がある。明と暗の `colorBrandBackground` とホバー（`brand[80]` と `brand[70]`）の上の白の文字、白の上の明の `colorBrandForeground1`（`brand[80]`）、`#292929` の上の暗の `colorBrandForeground1`（`brand[100]`）である。この 4 組は、`brandWeb` では 6.66・5.38・5.38・5.18 である。sRGB の各成分を 17 刻みにした 4,096 色と、測った青など 9 色のキーでは、最小が 6.35・5.23・5.23・4.90 だった。どれも WCAG 2.x の 4.5 を超える。明度は D50 の $L^*$ で揃え、WCAG の輝度は D65 の $Y$ なので、色の付いたキーでは 0.3 ほど動く
  - **ハイコントラスト:** ハイコントラストのテーマはブランドの段を使わない（`packages/tokens/src/utils/createHighContrastTheme.ts` 11 行目は引数を持たない）。OS がハイコントラストの間は、7 色が 1 色になる（`docs/benchmarks/th1-os-appearance.md` では、`COLOR_HIGHLIGHT` と同じ `#A1BFDE` になった）。その間にアプリが明か暗を求めると、その 1 色がキーになる。その時も段の明度は目標どおりで、白の文字と `brand[80]` の対比は 5.53 である
  - **OS の 6 段との違い:** 測った青（`#0078D4`）では、段 80 が `#006cc0` になる。WinUI が明のテーマで塗る AccentDark1（`#0067C0`）とほぼ同じで、ΔE は 4.1 である。OS の 6 段は、暗い側で紫へ、明るい側で水色へ色相が回る。この規則は回さないので、端の段は OS の色と離れる（AccentDark3 と段 20 の ΔE が 31.6、AccentLight3 と段 150 が 22.3）
  - **比べたもの:** theme designer は 1 色のキーから 16 段を作る（`utils/getBrandTokensFromPalette.ts` 26〜38 行目）。Avalonia 12.1.4 は、Windows の `UIColorType.Accent` だけを読み（`src/Windows/Avalonia.Win32/Win32PlatformSettings.cs` 51 行目）、6 段は HSL の明度をずらして作る（`src/Avalonia.Themes.Fluent/Accents/SystemAccentColors.cs` 129〜153 行目）。WinUI は 7 色を `UISettings` から読む（microsoft/microsoft-ui-xaml のコミット `9402930` の `dxaml/xcp/components/theminginterop/SystemThemingInterop.cpp` 244〜296 行目）。WinUI は、暗のテーマで AccentLight2 を塗り、その上の文字を黒にする（同じコミットの `controls/dev/CommonStyles/Common_themeresources_any.xaml` 12・125 行目）。Fluent v9 の暗のトークンは `brand[70]` の上に白を置くので、この組は写せない。Flutter 3.47.8 と zed v1.25.3 は、Windows のアクセントの色を読まない（Flutter は `engine/src/flutter/lib/ui/platform_dispatcher.dart` 1722 行目で `platformProvidesSystemColors` が false、GPUI は `crates/gpui_windows/src/util.rs` 160〜170 行目で `Foreground` だけを読む）。キーが 1 色なので、macOS と Linux のアクセントの色（1 色）でも同じ規則で作れ、全OSで同じ見た目になる
- Flutter の `MaterialApp` も、OS の明暗とハイコントラストからテーマを選ぶ（`packages/flutter/lib/src/material/app.dart` 995〜1011 行目）。Flutter はハイコントラストのテーマをアプリが渡す形で、XylemUI は OS の色から作る
- **切り替えの動き（Issue #879 の Grill でオーナーが決定）:** テーマの切り替えは、その場で変える。動きを付けない。Flutter は `MaterialApp` がテーマを動かして変える（`AnimatedTheme`）。動かす形が要る時は、別の行を立てて Grill から始める

**部品がテーマに付いていく形（Issue #872。部品の関数の形は Issue #879 の Grill でオーナーが決定）:** テーマの部品は、Theme.Fluent の静的なクラス `Fluent` の関数で、`XylemUI.Primitives` の見た目のない部品を作り、部品ごとの見た目の record を引数で受け、部品ごとに Effect を 1 つ作る。Effect はテーマのシグナルを読み、部品の見た目をすべて木の setter で書く。

```csharp
// XylemUI.Theme.Fluent（行 TH1 の時の形を示す抜粋。行 B1 の 5 本目で、Effect の中身を ButtonDress に移し、大きさごとの余白と最小の幅、
// つなぎ、Checked と Open も同じ Effect で書く形にした。§13.1「ボタンの組」）
public static class Fluent
{
    public static Element Button(Element content, Action onClick, ButtonAppearance appearance = ButtonAppearance.Standard, ButtonStyle? style = null)
    {
        IReadOnlySignal<FluentTheme> theme = FluentTheme.UseForControl();   // 作る時に 1 度だけ引く（§2.13「引ける所」）。無ければ属性を名指しして投げる
        Element centered = Elements.Row(content)                           // 中身を縦と横の真ん中に置く Row（下の「中身の位置」）
            .JustifyContent(JustifyContent.Center)
            .AlignItems(AlignItems.Center)
            .HeightFraction(1);
        Element button = Primitive.Button(centered, onClick)               // テーマを引いてから作る（下の「テーマを引く順」）
            .MinWidth(ButtonLooks.MinWidth);                                // 最小の幅 96 はどのテーマでも同じなので、作る時に 1 度だけ書く
        ButtonLooks? applied = null;
        _ = Effect.Create(() =>
        {
            ButtonLooks looks = ButtonLooks.Of(theme.Get(), appearance);   // テーマごとに 1 度作った見た目を返す。割り当てない
            FluentTextStyle label = theme.Get().Typography.Body1Strong;    // 太さ 600、大きさ 14、行の高さ 20（下の「文字のスタイル」）
            _ = centered                                                    // 中身の文字の葉が受け継ぐ（§3.2「容器が渡す文字のスタイル」）
                .FontWeight(label.Weight)
                .FontSize(label.FontSize)
                .LineHeight(label.LineHeight);
            _ = button
                .Background(style?.Background ?? looks.Background)        // アプリの record の値のある欄が勝つ
                .BorderPaint(style?.Border ?? looks.Border)
                .Foreground(style?.Foreground ?? looks.Foreground)
                .CornerRadius(style?.Radius ?? looks.Radius)
                .Hovered(style?.Hovered ?? looks.Hovered)
                .Pressed(style?.Pressed ?? looks.Pressed)
                .FocusVisible(looks.FocusVisible)                           // ButtonStyle に欄は無い（下の「TH1 のボタンの値」）
                .Disabled(style?.Disabled ?? looks.Disabled);
            if (applied is null || applied.Padding != looks.Padding || applied.BorderWidth != looks.BorderWidth)
            {
                // レイアウトの値（余白と枠の幅）は、部品が前に書いた値と比べ、変わった時だけ書く。ノードの今の値とは比べない。
                // button はアプリが受け取る要素なので、アプリがチェーンした寸法を明暗の切り替えで消さないためである（下の「アプリが重ねた見た目」）。
                // Border は幅と色を書き、色は上の BorderPaint が毎回書き直す
                _ = button
                    .Padding(looks.Padding.Horizontal, looks.Padding.Vertical)
                    .Border(looks.BorderWidth, style?.Border ?? looks.Border);
            }

            applied = looks;
        });
        return button;
    }
}
```

- **クラスの名前:** `Fluent.Button(...)` と、クラスの名前を付けて呼ぶ。`Primitive` と同じ名前の関数（`Button` など）を `using static` で並べると、C# は、省いた引数の無い方（`Primitive.Button(content, onClick)`）を黙って選ぶ（省略できる引数を埋める候補より、埋めない候補が良いとする規則）。そのため、`using static XylemUI.Theme.Fluent.Fluent;` は勧めず、例とテンプレートは `Fluent.` を付けて書く。`XylemUI.Theme.*` の名前空間の中では `Fluent` が名前空間 `XylemUI.Theme.Fluent` に当たるので、Theme.Fluent の外の `XylemUI.Theme.*` のコードは型の名前を名前空間から書く
- **テーマを引く順（Issue #907 でオーナーが決定）:** 部品の関数は、テーマを `UseForControl` で引いてから、見た目のない部品を作る。テーマが無くて投げる時に、親の無いノードを木に残さないためである（§13.2「根で置くもの」の、包みが根の関数を 2 度呼ぶ時と同じ考え）。引数の確かめ（null のハンドラ、範囲外の `ButtonAppearance`）も、ノードを作る前にする
- **Effect は部品に 1 つ:** 見た目の欄がいくつあっても、Effect は 1 つである。Effect は今の Scope が持ち、部品を消すと一緒に消える（§2.3）。最初の実行で見た目を書くので、作る時の書き方と切り替えの書き方は同じコードである
- **setter:** 塗りの setter（背景、枠の色、文字の色、角丸、疑似状態の見た目）は、同じ値なら何もせず、割り当てない（§2.13「Signal とノード」）。だから、明暗の切り替えは Paint の変更だけで、レイアウトは走らない。レイアウトの値（余白、高さ、枠の幅など）の setter も、同じ値なら何もせず、割り当てない（§2.13「スタイルのメソッドチェーン」）。だから部品は、内側のノードには、テーマの Effect の中でレイアウトの値を毎回書き、前の値を自分で覚えて比べない。密度を変えた時だけレイアウトが走る。アプリに返す要素だけは、部品が前に書いた値と比べる（下の「アプリが重ねた見た目」）。Issue #1559 の前は、レイアウトの setter がクロージャを渡す形で、同じ値でも新しいスタイルを書いていた。そのため、自分で比べていない 16 の部品が、明暗の切り替えのたびに割り当て（カレンダーは 1 回で 26,608 バイト）、レイアウトもやり直していた。比べていた部品の手書きの守りは、同じ PR（#1573）で、内側のノードの分を消した。アプリに返す要素と、アプリの関数に渡す要素（ボタン、InfoBadge、メニューの区切り、TextField の枠の行、NumberBox の上下のボタン）の守りは残した。同じ PR で main から入った時系列・キーと値の一覧・数値の強調も、返す要素は同じ形で比べ、空の状態と結果の画面の中のノードは毎回書く形にした。カードは、見た目（`CardLooks`）を Effect のたびに作っていたので、ほかの部品と同じく、テーマごとに 1 度だけ作る形に直した。部品の種類ごとの見た目（`ButtonLooks` など）は、テーマの値ごとに 1 度だけ作って持ち、Effect の中では作らない。切り替えで割り当てないためである（スパイクの場面も同じ形で 0 バイトだった）
- **密度の切り替えの割り当て（Issue #879 の Grill でオーナーが決定）:** 密度を変えて部品の寸法が変わると、レイアウトの値の setter が新しいスタイルを書き、レイアウトが走る。割り当ても起こりうる（違う値を書く時の新しいスタイルと、レイアウトの段の分）。Issue #1559 の前は、`Padding` などがスタイルを書き換える関数を渡していたので、同じ値でも呼ぶたびにクロージャを割り当てていた。いまは、値をデリゲートに包まずに渡し、同じ値なら割り当てない（§2.13「スタイルのメソッドチェーン」）。定常のフレームの経路ではないので許し、密度の切り替え 1 回のバイトを計測の記録に書く
- **足す Core の API（Issue #879 の Grill でオーナーが決定）:** 枠の色だけを書く `BorderPaint(this Element, Paint)`（`ChangeKind.Color`）を足す。`Border(width, paint)` は幅もレイアウトに書く。ただし、同じ幅なら何もしない（Issue #1559）。そのため部品は、内側のノードでは、枠の幅と色を `Border` で毎回書いてよく、明暗の切り替えではレイアウトの印が付かない。Issue #1559 の前は、同じ幅でも印が付いたので、部品は幅を変わった時だけ書いていた。ほかに Core に足すのは、アプリが付ける属性 `[assembly: WindowTheme(typeof(T))]`（`T` は `public static Element Wrap(Func<Element> root)` を持つ）と、生成したコードが包みを書く `WindowRoot.SetWrapper(Func<Func<Element>, Element>)`（1 回だけ書ける）、ホストへの窓の口 `WindowSurface`（`SetBackdrop(Color)`・`SetDarkTitleBar(bool)`、鍵 `WindowSurface.Current`。ポップアップの文字の色を知らせる `SetForeground(Color)` は行 B6 で足した）、`SystemAppearance` と `WindowAppearance` である（上の「テーマの鍵」と「OS の見た目」）。根の箱を窓いっぱいにする割合の幅と高さ `WidthFraction(this Element, float)`・`HeightFraction(this Element, float)` も足す（§2.13「割合の幅と高さ」。Core に `InternalsVisibleTo XylemUI.Theme.Fluent` を足す代わりに、Issue #907 でオーナーが決定）。ボタンの最小の幅のために、`MinWidth(this Element, float)` も足す（§2.13「最小の幅」。PR #950 のレビューの後、同じ考えで足した）
- **`Bind` との関係:** §2.13「Signal とノード」は `NodeProperty<T>` の `Bind` を、シグナルからノードへ書く経路とする。テーマの部品は、`Bind` を見た目ごとに使わず、1 つの Effect の中で setter を呼ぶ。`Bind` を見た目ごとに使う形は、下の A で、測って採らなかった
- **疑似状態の見た目:** 疑似状態の見た目（`.Hovered()` など）に、シグナルを受ける多重定義は足さない。部品の Effect が `PaintStyle` を書き直すからである（行 G1 にあった「擬似状態の見た目に Signal を受ける多重定義が要るか」（PR #356 のレビュー）に、行 TH1 が答えた。Issue #879 の Grill でオーナーが決定）。Checked などの状態は行 B1 で入れた（同じ決定）。親の状態で子の見た目を変える形（`group_hover`）は、行 P02d5 で `StateGroup` の口にした（§2.13「親の状態に従う子の見た目」、[Issue #1360 のコメント 7905121129](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7905121129)）
- **アプリが重ねた見た目:** アプリが部品の見た目を変える時は、部品の関数の引数（部品ごとの見た目の record。値のある欄が、テーマの値より勝つ）で渡す。部品の後にメソッドチェーンで付けた見た目は、次のテーマの切り替えで部品の Effect に上書きされる。チェーンした寸法（余白、幅と最小の幅、高さ、枠の幅）と、NumberBox の上下のボタンの角丸は、明暗とハイコントラストの切り替えでは残る。対象は、部品がアプリに返す要素と、アプリの関数に渡す要素である。いまは Fluent のボタン（`ButtonDress` を使う部品すべて）、`Fluent.InfoBadge`、`Fluent.MenuSeparator`、TextField の枠の行（`InputDress` を使う欄すべて）、NumberBox の `SpinButton` に渡す上下のボタン、`Fluent.Timeline`・`Fluent.TimelineItem`（と、その中のアプリの `Content`）・`Fluent.DescriptionList`・`Fluent.DescriptionItem`・`Fluent.Statistic` の返す要素がこれに当たる。空の状態と結果の画面は、返す根に寸法を書かないので、中のノードを毎回書く。テーマの値が変わる時（密度やトークンを変えて、部品の寸法が変わる時）は、部品の Effect に上書きされる。部品は、アプリに返す要素の寸法を、自分が前に書いた値と比べて、変わった時だけ書くからである。これは PR #1573 の前からの振る舞いで、同じ PR の後も変えていない（新しい決定ではない）。`ButtonStyle` などの record には寸法の欄が無いので、アプリが部品に寸法を与える道はチェーンである。Flutter のボタンも、部品の引数、部品の種類のテーマ、既定の順に引く（`packages/flutter/lib/src/material/button_style_button.dart` 382〜387 行目）。部品ごとの record の欄は、部品の行 B1〜B12 で決める
- **TH1 のボタンの見た目の種類（PR #929 でオーナーが決定）:** 行 TH1 の `ButtonAppearance` は `Standard` と `Primary` の 2 つである。Fluent v9 の `secondary`（既定）と `primary` に当たる（`packages/react-components/react-button/library/src/components/Button/Button.types.ts` 32 行目）。`Primary` はブランドの段を塗るので、アクセントの色から作った段が部品に届くことを、テストと golden で確かめられる。残りの `Outline`・`Subtle`・`Transparent` は行 B1 が足す
- **TH1 のボタンの値（Issue #907 でオーナーが決定）:** 値は Fluent v9 の medium のボタン（microsoft/fluentui `1f59fc2` の `packages/react-components/react-button/library/src/components/Button/useButtonStyles.styles.ts`）を、テーマの別名のトークンで読んだものである。
  - **ハイコントラスト:** 明・暗・ハイコントラストのどれでも、見た目は別名のトークンだけで決める。XylemUI のハイコントラストは、OS の 8 色を当てた別名のトークンだからである（上の「トークンの元」の「ハイコントラスト」）。Fluent の Web のボタンが持つ forced-colors の上書き（同じファイルの 83〜100・168〜185・371〜405 行目）は写さない。そのため、ハイコントラストの `Primary` のホバーは、トークンの組のまま `Highlight` の上に `ButtonText` になる。行 B1 で、上書きを `ButtonLooks` の `HighContrast` の時だけの値として写すと決め（PR #997 の問い 20。§13.1「ボタンの組」の「ハイコントラストの上書き」）、行 B1 の 5 本目で写した
  - **`Primary` の枠:** Fluent は `'transparent'` と書くが、トークン `colorTransparentStroke` を使う。明と暗では透明で、ハイコントラストでは `WindowText` になる。disabled の枠も同じトークンである。zed の Filled のボタンも、枠は透明である（zed v1.25.3 の `crates/ui/src/components/button/button_like.rs` 217〜219 行目）。`Standard` の disabled の枠は `colorNeutralStrokeDisabled` である
  - **最小の幅（PR #950 のレビューの指摘で入れた。`WidthFraction` と同じく公開の API にしたのは、実装した側の判断である）:** medium のボタンの base のクラスの `minWidth: '96px'`（同じファイルの 64 行目）を、Core の公開の `MinWidth(96)`（§2.13「最小の幅」）で書く。トークンではなくボタンのスタイルの定数で、どのテーマでも同じなので、Effect の外で、作る時に 1 度だけ書く（`ButtonLooks.MinWidth`）。行 B1 の 5 本目で、大きさごとの値（small は 64）になり、余白と同じく Effect の中で、変わった時だけ書く形にした。中身と余白と枠が 96 より狭いボタンは 96 になり、広いボタンはそのままである
  - **中身の位置（Issue #907 と #952 でオーナーが決定）:** Fluent のボタンは中身を縦と横の真ん中に置く。`Fluent.Button` は、中身を `Elements.Row(content).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center)` で包み、その `Row` をボタンの中身にする（行 P02h1、§2.13「容器の揃え」）。`Row` は Block の子なのでボタンの内容の箱の幅いっぱいになり、`HeightFraction(1)` で高さもいっぱいになる。高さの割合が効くのは、ボタンの高さが定まっている時（行がボタンを伸ばした時。Taffy の Chrome の fixture `blockflex_percentage_height_in_stretched_flex_item` と同じ）だけで、余白だけで高さが決まる時は `Row` の高さは中身の高さになり、縦に動く余地は無い。最小の幅 96 より狭い中身や、親が広げたボタンの中身は、横の真ん中に来る。ボタンごとにノードが 1 つ増える。初めは 1fr・auto・1fr の `Grid` で包んだが、Grid のレイアウトのコードが入り、ボタンを使う Counter が NativeAOT で 114,936 バイト（マップ）大きくなったので、Flex のコードで済む `Row` と、そのために先に入れた揃えの公開の口（行 P02h1）にした
  - **文字のスタイル（Issue #907 と #960 でオーナーが決定）:** medium のボタンの base のクラスの文字（同じファイルの 67〜69 行目、`fontWeightSemibold`・`fontSizeBase300`・`lineHeightBase300`。`FluentTypography.Body1Strong` の 14 / 20 / 600）は、TH1 では付けなかった。ボタンの中身は任意の要素で、TH1 の時の Core の文字のスタイルは葉ごとに持ち、容器から受け継がなかったからである。行 TS1 で、容器が下の文字の葉に渡す文字のスタイルを Core に足した（§2.13・§3.2「容器が渡す文字のスタイル」）。`Fluent.Button` は、中身を包む `Row`（上の「中身の位置」）に、テーマの `FluentTypography.Body1Strong` の太さ（600）、大きさ（14）、行の高さ（20 論理画素）を付ける。タイポグラフィはテーマの値（`FluentTheme.Typography`）なので、色と同じく、部品の Effect の中で、テーマが変わった時に書く。同じ値なら何も変わらない（§3.2「容器が渡す文字のスタイル」）。中身の文字の葉で、自分で欄を付けたものは、その欄だけ自分の値のままになる `ButtonStyle`（公開の 7 つの欄）は文字の欄を持たない。アプリがボタンの文字を変える時は、中身の文字の葉に自分で付ける。自分で付けた欄は受け継がない。
  - **focus-visible（PR #950 のレビューの指摘で入れた）:** Fluent の focus-visible の見た目（同じファイルの 105〜114 行目）は、枠の色 `colorStrokeFocus2`、枠の内側の 1 px の影（同じ色の inset の `box-shadow`）、外側の 2 px の透明な `outline` の 3 つである。TH1 は、Core の疑似状態 focus-visible（§7「キーとフォーカス」）に、枠の色 `colorStrokeFocus2` だけを `FocusVisible(PaintStyle)` で置く（明で黒、暗で白、ハイコントラストで OS の `Highlight`）。残りの 2 つは今の Core では描けない。疑似状態の見た目 `PaintStyle` は影を持たず（ノードの影 `BoxShadow` は inset を描けるが、状態ごとには変えられない）、Core には `outline` が無い。行 B1 は、内側の 1 px を `PaintStyle` の内側の輪として足し、外側の透明な `outline` は足さない（PR #997 の問い 19。理由は `docs/design-decisions.md`「ボタン（行 B1）」）。行 B1 の 5 本目で、focus-visible の見た目を、枠の色と幅 1（`strokeWidthThin`）の輪 `InnerRing(colorStrokeFocus2, 1)` にした（§2.13「内側の輪」）。ハイコントラストでは、枠を `Highlight`、輪を外側の `HighlightText` と内側の `Highlight` の 2 色にする（行 B1 の 5 本目の問い 8。2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439858559）。面は状態で `ButtonFace`、`Highlight`、`HighlightText` と変わるので、1 色の輪はどれかの面の上で消える。Fluent v9 の web（枠 `HighlightText` と outline `Highlight`）と WinUI（2 つのブラシ）も 2 色で描く。`ButtonStyle` には focus-visible の欄を足さず、アプリは変えられない（下の「公開の形」の 7 つの欄のまま）
  - **公開の形:** `ButtonStyle` は public の `sealed record` で、上のコードが使う 7 つの欄（`Background`・`Border`（`Paint?`）、`Foreground`（`Color?`）、`Radius`（`float?`）、`Hovered`・`Pressed`・`Disabled`（`PaintStyle?`））を持つ。これが TH1 の公開の形である。テーマごとの見た目 `ButtonLooks` は internal にし、公開の型を増やさない。行 B1 の 5 本目で `Checked`（`PaintStyle?`）と `IconColor`（`Color?`）を足し、9 つの欄になった（§13.1「`ButtonStyle` に足す欄」）
- **比べた 3 つ:** Flutter は、テーマが変わると `Theme.of` を引いた要素だけを作り直し、`State` は残す（`packages/flutter/lib/src/material/theme.dart` 232 行目の `updateShouldNotify`）。zed の部品は、描くたびにテーマから色を引く（`crates/ui/src/components/button/button_like.rs` 200〜229 行目）。どちらも部品の単位で付いていく。XylemUI の部品の関数は 1 度しか走らないので（§2.1）、その単位を Effect 1 つにした。Avalonia は、設定ごとに資源を結ぶ（上の `Button.xaml` 14〜19・48〜52 行目）。これは A に近い

**一部だけ別のテーマ（Issue #879 の Grill でオーナーが決定。`ProvideVariant` の細部は PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）:** `FluentTheme.Current.Provide(別のシグナル, body)` で包んだ所だけが、別のテーマになる（§2.13）。窓の背景と題名の棒には届かない（上の「アプリが選ぶ時」）。明るい画面の中の暗いカードのように、今のテーマの密度とアクセントの色のまま明暗だけを変える時は、`FluentTheme.ProvideVariant(ThemeVariant.Dark, body)` を使う。この関数は、今のテーマのシグナルを引き、明暗だけを変えた `Computed` を置く。メニューやダイアログの中身は、宣言した所のテーマを引くので（§2.13「ポップアップの中身は、宣言した場所の値を引く」）、足す仕組みは無い。Avalonia の `ThemeVariantScope`（`src/Avalonia.Controls/ThemeVariantScope.cs` 8・15〜28 行目）に当たる。

- **求められるのは明か暗だけ（Issue #907 でオーナーが決定）:** `ProvideVariant` が受けるのは `ThemeVariant.Light` と `Dark` だけで、`HighContrast` と範囲外の値は `ArgumentOutOfRangeException` を投げる。ハイコントラストの色は OS の 8 色からしか作れず、OS のハイコントラストが off の間は作れないからである。Avalonia の `ThemeVariant` も、Default・Light・Dark だけを持つ（`src/Avalonia.Base/Styling/ThemeVariant.cs` 20〜32 行目）。`body` が null なら `ArgumentNullException` を投げる
- **ハイコントラストの親:** 親のテーマが `HighContrast` なら、`ProvideVariant` は明暗を変えず、親のテーマをそのまま置く。利用者の選んだ色を、部分木で外さないためである
- **親と同じ明暗（Issue #907 でオーナーが決定）:** 親のテーマがすでに求めた明暗なら、`ProvideVariant` は親のテーマそのもの（`with` で差し替えたトークンの組を含む）を置く。作り直すテーマが無いので、下の「`with` の差し替えは運ばない」には当たらない
- **同じテーマを返す:** 親のテーマと明暗の組から作ったテーマは覚えておき、同じ組には同じインスタンスを返す。覚える表は `ConditionalWeakTable<FluentTheme, FluentTheme?[]>`（親のテーマを弱い鍵にし、明と暗の 2 つの欄。Issue #907 でオーナーが決定）で、親のテーマが使われなくなれば項目も消えるので、テーマを切り替え続けても増えない。同じインスタンスなので、部品の Effect はシグナルの値が同じなら走らない
- **`with` の差し替えは運ばない:** 作り直すテーマは、親の密度とアクセントの色と、求めた明暗から `Create` で作る。親が `with` で差し替えたトークンの組は運ばない。トークンを差し替えるアプリは、`ProvideVariant` でなく、自分で作ったテーマのシグナルを `Provide` で置く

**採らなかった形（Issue #872。測った値は `docs/benchmarks/th1-theme-follow.md`）:** 1,000 個のボタンを 4 つの形で作り、NativeAOT で測った。測った時の CPU の負荷は 77〜100% で、時間の絶対値は静かな PC より大きい。形の間の比と、数・バイトを読む。採った形（B、部品ごとに Effect 1 つ）は、切り替え 1 回が 1.4 ms、作る時の割り当てがボタン 1 つに 2.6 KB、生きている Scope が 1,002 だった。

- **A、見た目ごとのシグナル:** 見た目ごとに、テーマの `Computed` を `Bind` する（ボタン 1 つに Computed 8 個と Effect 8 個）。切り替え 1 回は 3.5 ms、作る時間は 11.0 ms（B は 3.6 ms）、作る時の割り当てはボタン 1 つに 8.0 KB、生きている Scope は 8,002 だった。作る時間は B の 3.0 倍、作る時の割り当ては 3.1 倍、切り替えは 2.6 倍である
- **C、描く時にトークンを引く:** ノードの塗りにトークンの番号を持ち、描く段で今のテーマの表から引く（Avalonia の `DynamicResource` や CSS の変数に近い）。描く段（`DrawNode`）のすべての塗りに、トークンかどうかの確認が入り、テーマを使わない木もその費用を払うので採らない（`.cursor/rules/perf.mdc`）。木を 1 度歩いて書き直す近い形（C'）は、切り替え 1 回が 1.2 ms で、B より 0.18 ms 短く、メモリはボタン 1 つに 320 バイト少なかった
- **D、部分木を作り直す:** 切り替え 1 回は 12.5 ms で、3.6 MB を割り当てた。フォーカス、欄の文字、スクロールの位置などの状態も失う
- 3 つの形（A・B・C'）の切り替えは 0 バイトで、ホバーのフレームは 4 つとも 0 バイトだった。ホバーのフレームの時間に、形の間の差は見えなかった
- 計測の記録（`docs/benchmarks/th1-theme-follow.md`）は、行 TH1 の 6 つ目の PR（#993）で main に入れた。spike の 4 つの形の場面は、ブランチ `spike/th1-theme-follow`（`a1cb375`）にだけある。main の `theme-follow` の場面（`benchmarks/XylemUI.E2E/ThemeFollowCost.cs`）は、本物の Theme.Fluent の部品で測り直したものである（上の「行 TH1 の手順」の 3）

**確かめ方（行 TH1 の実装）:**

- `XylemUI.Core.Tests`: `SystemAppearance.Current` はウィンドウの外の `Use` で投げる。`WindowAppearance.Update` は、値が変わった時だけシグナルを変える。窓の核の `Mount` が、ロケール、OS の見た目、`WindowSurface` の内側で包みを呼ぶ。`HighContrast` と `Contrast` の食い違いを投げる。包みが根の関数を 2 度呼ぶと 2 度目が投げ、呼ばずに戻ると `Mount` が投げ、どちらも根の Scope を残さない。包みが無いまま窓が読んだ後の `WindowRoot.SetWrapper` は投げる。`BorderPaint` は Color の変更だけを付け、同じ値では何もしない。`WidthFraction` と `HeightFraction` は親の内容の箱の割合の大きさになり、親の大きさが変わると付いていき、負、NaN、無限大を投げる。高さが auto の親の下では高さの割合が効かず、ノード自身の余白と枠は割合の中に入る。`MinWidth` は狭いノードを広げ、広いノードは変えず、負、NaN、無限大を投げる
- `WindowRoot` の値はプロセスに 1 つで戻せないので、テストは走る順に依らない形にする。1 つのテストのプロジェクトで値に触るのは、次の 1 か所だけにする（PR #882 のレビュー、Issue #907 でオーナーが決定）。`XylemUI.Core.Tests` は包みを書かず、1 つのテストが読んでから書く。`XylemUI.Testing.Tests` は 1 つのテストが書き、ヘッドレスの窓が読まないこと、同じメソッドの 2 回目が何もしないこと、別のメソッドが投げることを確かめる。`XylemUI.Desktop.Tests` は、生成器と同じくテストのアセンブリのモジュール初期化子で書き、窓が読んだ後に、同じメソッドが何もしないことと、別のメソッドが投げることを確かめる。「何も書かず、何も読んでいない時の 1 回目は通る」は `XylemUI.Testing.Tests`、「読んだ後の 1 回目は投げる」は `XylemUI.Core.Tests` と、別のプロセスで確かめる
- `XylemUI.Testing.Tests`（`HeadlessApp` を使う確かめ。`XylemUI.Core.Tests` は `XylemUI.Testing` を参照しないので、ここに置く。Issue #907 でオーナーが決定）: `HeadlessApp.SetSystemAppearance` で変えると、読んでいる所だけが走り直す。`HeadlessOptions.RootWrapper` の包みが、ロケールと OS の見た目の内側で呼ばれ、null なら包まない。`HeadlessApp` は `WindowRoot.SetWrapper` の値を読まず、読んだ印も付けない。包みが投げると `StartAsync` が `Free()` の道を通る。`WindowSurface` の塗る色と題名の棒の明暗を、ヘッドレスのホストが受けて見せる。`HeadlessOptions.SystemAppearance` の食い違いを投げる
- `XylemUI.Desktop.Tests`（行 TH1 の 2 つ目の PR）: `XylemApp.OpenWindow` の窓が `WindowRoot.ReadWrapper()` の包みを、ロケール、OS の見た目、`WindowSurface` の内側で呼ぶ。窓が読んだ後の `WindowRoot.SetWrapper` は、同じメソッドなら何もせず、別のメソッドなら投げる
- `XylemUI.Desktop.Tests`（Windows）: 読んだ値から `SystemAppearance` を作る写し（明るさの式、ハイコントラストの時の明暗、8 つの色）。`UISettings` が作れない時は明として読む。テーマの明暗で題名の棒の属性を設定すること
- 道具: 固定したコミットのトークンから生成した C# が、リポジトリに置いたものと同じであること（アイコンの道具と同じ確かめ方）。明・暗・ハイコントラストの別名の色が 184 個ずつ揃うこと。184 個でないファイルで止まること。読む関数ごとに、知らない行を 1 つ足したファイルで止まること。明度の目標が決まった桁で書かれ、生成したファイルが数学のライブラリの最後の桁に依らないこと
- 生き残る変異: ブランドの 16 段の手順 3 の「続けて同じ値の点は 1 つにする」を外す変異は、どの段の色も変えない（PR #929 の変異の確かめ）。どの目標の明度も、補間する 2 点のうち前の点の明度より厳しく大きいので、同じ値の点が補間の端になることが無いからである。手順は theme designer の `getPointsOnCurvePath` と同じに保つために残し、この変異を殺すテストは書かない
- `XylemUI.Generators.Tests`: アプリの `WindowTheme` 1 つでモジュール初期化子が `WindowRoot.SetWrapper` を呼ぶこと。2 つで XYLEM010、`Wrap` の無い型で XYLEM011、実行ファイルでないアセンブリでは何も書かないこと。属性の無いアプリ（Theme.Fluent を参照するだけ）では何も書かないこと
- `XylemUI.Theme.Fluent.Tests`: `Create` の明暗・密度・アクセントの色の組み合わせ。`accent` が null で `brandWeb` の段になること。ブランドの 16 段の作り方（上の「ブランドの 16 段の作り方」）が、`docs/benchmarks/th1-accent-ramp.md` の 7 つのキー（測った青、黄、赤、青緑、灰、黒、白）と `#0F6CBD` と `#A1BFDE` で、記録の 16 進と同じ段を返すこと。生成した 16 の明度の目標が記録の値と小数 4 桁まで同じであること（道具が `csswg.ts` の行列を使っていることの確かめ）。キーのアルファで段が変わらないこと。`HighContrast` で `contrast` が null なら投げること、`Light` と `Dark` に `contrast` を渡すと投げること。`Compact` の余白と大きさが、行 B1 まで `Standard` と同じであること。半透明の色が、アルファを丸めた値になること（`rgba(0,0,0,0.12)` が 31）。`RequestForWindow` で窓のテーマが変わり、根の箱と題名の棒（`WindowSurface` の値）と部品に効くこと、2 回目が置き換えること、null で OS のテーマに戻ること、窓ごとであること（2 つのヘッドレスのアプリ）、包みの無い窓で投げること。包みの無い窓で部品を作ると、属性を名指しする例外になること。部分木の `Provide` が窓の背景と題名の棒を変えないこと。`ProvideVariant` がハイコントラストの親をそのまま置くこと、同じ組に同じインスタンスを返すこと。ハイコントラストの色のトークンが OS の 8 つの色から来ること。根の箱の背景と文字の色がテーマに付いていくこと。部品ごとの record の値のある欄がテーマの値より勝ち、切り替えの後も勝つこと。`HeadlessOptions.RootWrapper` を渡したヘッドレスのアプリの中でテーマの鍵が引けること。近い `Provide` が勝つこと、`ProvideVariant`、ポップアップの中身が宣言した所のテーマを引くこと。OS の見た目を変えると、すべての部品の見た目が新しいテーマのものになること。切り替えの前後で、フォーカス、欄の文字、スクロールの位置が変わらないこと。明暗の切り替えでレイアウトが走らず、密度の切り替えで走ること。部品 1 つにつき Effect が 1 つであること（`Scope.LiveCount`）。ボタンが最小の幅 96 を持ち、それより広い中身では広がること。中身が横の真ん中に来て、行が伸ばしたボタンでは縦の真ん中にも来ること。1,000 個のボタンの割り当ての確かめで、どのボタンも窓の中にあること。focus-visible の見た目の枠の色が、明・暗・ハイコントラストで `colorStrokeFocus2` であること。`with` で背景を差し替えた明と暗のテーマで、題名の棒がテーマの明暗に従うこと
- 割り当て: 1,000 個のボタンの明暗の切り替えは 0 バイト。ホバーのフレームは 0 バイト（§11.3 の Zero-Alloc の場面）
- golden: ボタンを明・暗・ハイコントラストの 3 枚（WARP）
- 費用（`XylemUI.E2E`）: 上の `theme-follow` の場面を本物の部品で流し、作る時間と割り当て、生きている Scope、明暗の切り替え、密度の切り替え（時間とバイト）、ホバーのフレームを記録する
- 実機: 手順の 1 のスパイクの結果（NativeAOT の `UISettings`、届いたメッセージ、7 つのアクセントの色）を記録する。実装では、Windows で明暗とハイコントラストを切り替え、読んだ値、題名の棒、画面の変化を実装の PR に書く

**タイトルバーの見た目（行 TB1。部品は §13.1「タイトルバー」、窓の側は §6.0.2）:** Fluent の見た目を Theme.Fluent に置く（Issue #995 の Grill の 1 巡目の 2）。非活性の色はテーマのトークンで決める（2 巡目の 6）。下の値は、設計の PR #1012 の問い 19 で 2026-11-29 にオーナーが決定した。

```csharp
// XylemUI.Theme.Fluent。決定（PR #1012 の問い 19）
public static partial class Fluent
{
    // content は題とアプリの部品。部品はその後に最小化・最大化・閉じるのボタンを並べる
    [UiThreadOnly] public static Element TitleBar(Element content, TitleBarStyle? style = null);
}

public sealed record TitleBarStyle
{
    public TitleBarHeight? Height { get; init; }      // 棒の高さ。null は Compact（32）。決定（Issue #995、2026-12-22）
    public Color? Background { get; init; }           // 棒の背景。null は透明（根の箱か Mica が見える）
    public Color? Foreground { get; init; }           // 題とボタンの字形の色（活性）
    public Color? InactiveForeground { get; init; }   // 非活性の窓の色
    public PaintStyle? ButtonHovered { get; init; }
    public PaintStyle? ButtonPressed { get; init; }
    public PaintStyle? CloseHovered { get; init; }
    public PaintStyle? ClosePressed { get; init; }
}

public enum TitleBarHeight : byte { Compact, Expanded }  // 32 と 48。名前は WinUI の TitleBarCompactHeight・TitleBarExpandedHeight
```

- **大きさ:** 棒の高さは 32 論理画素で、アプリが `TitleBarStyle.Height` に `TitleBarHeight.Expanded` を渡すと 48 になる（決定、2026-12-22、[Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7947747934)。32 と 48 を選べる形にすることは同じ日の [Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7947453240) で決定）。ボタンの幅は 46、高さは棒いっぱいで、48 の時も幅は変えない。WinUI の `TitleBar` は、高さを `TitleBarCompactHeight` 32 と `TitleBarExpandedHeight` 48 の 2 つに持ち（microsoft-ui-xaml 3f2cbed9 の `TitleBar_themeresources.xaml` 77〜78 行目）、`Content`・`LeftHeader`・`RightHeader` のどれかがあれば 48 にする（`TitleBar.cpp` 433〜440 行目）。XylemUI の棒の中身は、題も含めて 1 つの要素なので、題だけか部品もあるかを部品が見分けられない。そのため、選ぶのはアプリである。検索の欄を置く `samples/TitleBar` は 48 を使う。WinUI の `TitleBar` はボタンを描かず、OS のボタンの高さはアプリが `AppWindowTitleBar.PreferredHeightOption` で選ぶ。48 の時の OS のボタンの幅は、行 TB1 の手での確認で見る。32 と 46 は、スパイクの GDI の窓と同じ値である。実装の PR で、この機械の OS のボタンの矩形（スパイクの項目 4、`DWMWA_CAPTION_BUTTON_BOUNDS` を 100% と 150% で）と比べ、違えばオーナーに聞く。高さも幅も、密度の `Compact` では変えない。棒の中身の箱は、ボタンが残した幅を取り、最小の幅を 0 にして（`MinWidth(0)`）、横にはみ出した中身だけを切る（`Overflow(Clip, Visible)`）。最小の幅を 0 にするので、中身の最小の幅より狭くても 0 まで縮む。縦は切らないので、32 px の棒より上や下へ出るフォーカスの輪や影は切れない（PR #1121 のレビュー）。`Overflow(Hidden, …)` にすると、片方の軸でもスクロールする箱になり、描くときに縦も切る（`WindowFrames.PushChildScopes`）。最小の幅は 0 になる（CSS Flexbox §4.5、`LayoutEngine.Flex.cs` の `MainScrolls`）が、縦に出た輪や影が切れるので採らない。狭い窓でもボタンは右端に残り、中身の側が切れる（決定（狭い幅の問い 1）、2026-12-06、[Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7456482977)）。WinUI の `TitleBar` は題を省略記号で切り（`TitleBar.xaml` 243 行目の `CharacterEllipsis`）、中身が入らないと題を畳み（`TitleBar.cpp` 174〜184 行目）、GPUI（Zed）は中身を `.overflow_x_hidden().w_full()` で包んでボタンを残す（`crates/platform_title_bar/src/platform_title_bar.rs` 338〜347 行目）。XylemUI の文字には省略記号がまだ無いので、題は折り返したまま切れる（省略記号は文字の系統の新しい行で入れる。狭い幅の問い 3）。窓の最小の幅は §6.0.2「最小の幅」
- **字形:** 同梱の Fluent UI System Icons の `FluentIcons.Subtract16Regular`（最小化）、`Maximize16Regular`（最大化）、`SquareMultiple16Regular`（元に戻す）、`Dismiss16Regular`（閉じる）を 10 論理画素で描く。どれも今の `src/XylemUI.Theme.Fluent/FluentIcons.g.cs`（7393・2680・11389・1555 行目）にある。Segoe Fluent Icons は同梱しないので（下の「フォントとアイコン」）、OS のボタンの字形とは形が違う。10 の大きさは、実装の PR で OS のボタンと並べて見て決め直す。12 px の字形は `Subtract12Regular` と `Dismiss12Regular`（`FluentIcons.g.cs` 7390・1552 行目）だけがあり、`Maximize12Regular` と `SquareMultiple12Regular` は無い。4 つの線の太さを揃えるため、16 px の組を 4 つとも使う（決定（PR #1012 の問い 19））。並べて見て 16 px の組を 10 に縮めた線が細すぎれば、2 つだけ 12 px にするかを問う
- **色:** 棒の背景は無し（透明）。題と字形は `colorNeutralForeground1`、非活性の窓では `colorNeutralForegroundDisabled`（`WindowControls.IsActive` を部品の Effect で読む。上の「Effect は部品に 1 つ」）。ボタンのホバーと押下は `colorSubtleBackgroundHover` と `colorSubtleBackgroundPressed` の上に、字形を `colorNeutralForeground1Hover` と `colorNeutralForeground1Pressed`（明と暗では `colorNeutralForeground1` と同じ値）にする。閉じるのホバーは `colorStatusDangerBackground3Hover`（明と暗で #B10E1C）、押下は `colorStatusDangerBackground3Pressed`（#960B18）で、字形は `colorNeutralForegroundOnBrand`（白）である。押下がホバーと同じ色にならないように、2 つのトークンを分けて使う。スパイクの閉じるのホバー（#E81123）と値が違うのは、トークンにすると、ハイコントラストで OS の色に替わるためである
- **ハイコントラスト:** ハイコントラストでは、ボタンと閉じるのホバーと押下の背景は、どれも `Highlight` になる（`FluentTokens.g.cs` の 1549・1550 行目と 1736・1737 行目）。普通のボタンの字形は `colorNeutralForeground1Hover`・`Pressed` が `HighlightText` になる（1457・1458 行目）ので、`Highlight` の上の `HighlightText` で読める。閉じるの字形の `colorNeutralForegroundOnBrand` は `ButtonText`（1503 行目）になり、`Highlight` の上で読めるとは限らない。明と暗で白、ハイコントラストで `HighlightText` になるトークンは無いので、ハイコントラストの間は、閉じるの字形を `HighlightText` に替える（行 B1 の「ハイコントラストの上書き」と同じ形。決定（PR #1012 の問い 19））。golden で、組み込みのハイコントラストのテーマの字形が背景と違う色であることを確かめる
- **文字（決定（実装の PR 3 の問い 3）、2026-12-06、[Issue #995 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7452053075)）:** 棒は中身の文字に `FluentTypography.Caption1`（12 px、行の高さ 16、太さ 400）を継がせる。葉が自分で付けた文字の様式は、そのまま残る。WinUI の `TitleBar` は題に `CaptionTextBlockStyle` を使う（microsoft-ui-xaml の `controls/dev/TitleBar/TitleBar.xaml` 238 行目）
- **Mica の窓:** 背景を塗らないので、棒の後ろにも Mica が見える（下の「Mica と Acrylic」）
- **確かめ方:** §6.0.2「確かめ方」の golden と層 5
- **sample（決定（実装の PR 3 の問い 2）、同じコメント）:** `samples/TitleBar` に、Fluent の棒の上に題と検索の欄を置いた窓を足した。棒は部品を持つので 48 の高さ（`TitleBarHeight.Expanded`）にする。Gallery のページは行 G1 が足す。`XylemUI.E2E` の `titlebar` の場面は素の箱の棒のまま変えない

**Mica と Acrylic:**
- **v1 で入れるもの**: ウィンドウ背景の **Mica**（Mica のウィンドウは背景が不透明でないので、文字は ClearType でなくグレースケールで描く。§5.0.3「ClearType」）。DWM のシステムバックドロップ（Windows 11 22H2 以降）を使い、フレームワーク側ではぼかしの描画をしない。対応しない環境（Windows 11 21H2・macOS・Linux）ではテーマの単色にフォールバックする（§11.2）。入れるのは行 TB1 で、Mica の窓だけを DirectComposition の premultiplied のスワップチェーンで描く（Issue #995 の Grill の 2 巡目でオーナーが決定。§5.2、§6.0.2「Mica の描き方」）。窓が Mica かは `WindowSurface.UsesMica` で読み、`FluentRoot.Wrap` はその窓で根の箱の背景を塗らない（決定（PR #1012 の問い 11）、§6.0.2）
- **v1.x に送るもの**: アプリ内の **Acrylic**（背後の UI をぼかす効果）。v1 の部品の範囲に要らないためである。レンダラは層を持てる形にしたので（§5.0「描く語彙とオフスクリーンの層」、D10 の Grill）、背景のぼかしはその上に乗せる。以前の理由「v1 の 1 パスのレンダラの前提が崩れる」は、D10 で 1 パスにこだわらないと決めたので取り下げた（Issue #54 の見直し）

**フォントとアイコン:** Segoe UI Variable と Segoe Fluent Icons は再配布できないため同梱しない。テキストは各 OS のシステム UI フォント（Windows: Segoe UI Variable、macOS: SF、Linux: fontconfig の sans）を指定し、Segoe UI Variable が無ければ、エンジンの既定のフォント（§4.5、Windows は `SPI_GETICONTITLELOGFONT` のフォント）に戻る。どのフォントにも無い文字は、OS のフォールバックと同梱フォント（§4.5）で描く。アイコンは MIT ライセンスの **Fluent UI System Icons** を同梱する（リポジトリの LICENSE を、固定した版のまま `src/XylemUI.Theme.Fluent/LICENSE-FluentSystemIcons.txt` に置いた。IC1。パッケージにも入れる。PR #925 でオーナーが決定）。フォント（Regular と Filled）の字形として描き、アプリが使う字形だけをビルドで残す。どのフォントにも使える `Icon` は Primitives に、Fluent のフォントと名前の一覧はこのテーマに置く（§5.0.4、行 IC1）。

### 13.3 XylemUI Gallery（マイルストーン G1）

WinUI 3 Gallery に相当するショーケースアプリ `samples/XylemUI.Gallery` を、v0.2 と v0.3 の間のマイルストーン **G1**（§10.4）とする。G1 は Windows のみで、`XylemUI.Primitives` と `XylemUI.Theme.Fluent` の最初の完成点を兼ねる。

**G1 の範囲:** §13.1「出す部品の範囲」の 12 の組（行 B1〜B12）の部品をすべて、組ごとの一覧と部品ごとのページで見せる（WinUI 3 Gallery と同じ作り）。左サイドバー（NavigationView）、大量リストの仮想化スクロール（§3.4）、ポップアップ（オーバーレイ実装、§7.3）、ダーク/ライトの切り替えを含む。別の行にした機能（編集できる表、予定表、文書とコードの表示、チャットの UI、ドッキング）のページは、それぞれの行で足す（D14 の Grill、Issue #169。もとは「基本入力（§13.1 の部品）」の 13 個だった）。

**役割:**
1. **ドッグフーディング**: フレームワークの全機能を1本の実アプリで使い、API の使いにくさを早く見つける
2. **E2E テスト**: Gallery 自体を第5層のテスト（§12.1）として CI で回す。Zero-Alloc ゲート（§11.3）のシナリオも Gallery のページで測る
3. **正解データ**: AI エージェントが XylemUI のコードを生成するときの、正しい書き方の見本として使う

配布サイズ・起動時間の訴求は、§11.3 の実測で数値が確定してから行う。
