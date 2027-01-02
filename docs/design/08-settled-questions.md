## 8. 未決定事項の決着（第2ラウンド）

以下の項目は決定済みである。

### 8.1 `Show`のdispose猶予期間 — §2.7
`exit: TimeSpan?`パラメータを追加。省略時（`null`）は条件がfalseになった瞬間に即disposeする。値を指定した場合のみサブツリーを維持しつつアニメーション補間を継続し、期間終了後にdisposeする。D7 の Grill（Issue #166）で、この引数は `motion: ShowMotion?`（長さ・カーブ・プリセット）にした。`Show` は部分の根のノードの出ている度合いを動かし（AN1 で、子の木を包むノードを足す D7 の形から改めた）、退場の長さは `motion` の長さである（§2.14「`Show` の登場と退場」）。V3 の `Show` は `exit` を持たず、いつも即 dispose した。`motion` は行 AN1 で足した（D7 の前の文言は「`exit` は、アニメーションの API を決める行 D7 と、それを入れる行で足す」、V3 の Grill、Issue #363）。

### 8.2 Signal読み取りのAPI形状 — §2
`signal.Get()` / `signal.Set(v)`の明示的メソッドを採用する。MoonBit 版では「演算子オーバーロード的な糖衣構文のサポート有無を前提にしない」ことが理由だった。C# ではプロパティ（`signal.Value`）が通常の言語機能として使えるが、それでもメソッドを採る。getter に依存登録という副作用があるため、プロパティにするとデバッガのウォッチ・データヒント・`DebuggerDisplay` の評価が getter を呼び、ブレークポイントで止まっている Computation に意図しない依存を登録してしまうからである（デバッガはメソッドを自動評価しない）。暗黙の型変換演算子（`Signal<T>` → `T`）も同じ理由で定義しない。

### 8.3 縦書き（vertical writing mode） — §3/§4
「後回し＝要件から外す」ではなく、a11yと同じく設計に今フックだけ組み込み実装順序のみ後にする。`LayoutStyle`に`WritingMode`（`HorizontalTb` / `VerticalRl` / `VerticalLr`）を追加。HarfBuzzの`vert`フィーチャーと垂直メトリクス(vhea/vmtx)により、シェーピング自体は§4方針の範囲内で対応可能。`vrt2` は使わない（行 P03c の Grill、Issue #2487）。HarfBuzz は縦のバッファに `vert` だけを掛け（`src/hb-ot-shape.cc`）、OpenType の機能の登録簿は `vrt2` を `vert` と一緒に使うことを禁じ、CSS Writing Modes 4 §5.1.2 も `vrt2` を使わない。Flex/Blockのmain/cross軸入れ替えロジックは水平レイアウト確立後に着手。配置は §3.6、文字は §4.15。

### 8.4 改行アルゴリズム（UAX#14） — §4.3
BiDi(UAX#9)と同じ判断基準で自前実装する。UAX#14 は改行可能位置だけを決める。v1 のハイフンは明示的 soft hyphen のみ。辞書ハイフネーションは v2 以降（§4.1）。

### 8.5 D3D11とMetalのdamage tracking整合 — §5
GPU描画コマンドとPresentは毎フレーム画面全体に対して行う。DamageRegion（§5.0）はフレームスキップ判定と任意のOS DirtyRect通知に使う。詳細は§5.0.1。

### 8.6 SDL3トレイのWaylandフォールバック — §6
トレイ作成をベストエフォートとして扱い、失敗を実行時検知してもアプリの動作は継続する。トレイの機能はメインウィンドウ内のメニュー項目として同等の代替導線を必ず用意することを設計上義務付ける。

### 8.7 LinuxのIME候補ウィンドウ位置制御 — §6
SDL3のテキスト入力矩形指定APIが内部的にXIM/`text-input-v3`を経由してIBus/Fcitxへ位置情報を渡す仕組みを持つため、これを一次経路として採用する。IBus/Fcitxへの直接リンクは不要。

### 8.8 カスタムタイトルバーとOSスナップ機構の統合 — §6
Windows は、`WS_OVERLAPPEDWINDOW` のまま `WM_NCCALCSIZE` で上の辺だけを消し、`WM_NCHITTEST` に木の領域の印（Drag・Minimize・Maximize・Close）で答える。スナップレイアウトは最大化の印に `HTMAXBUTTON` を返すことで出す。`DwmExtendFrameIntoClientArea` で DWM の枠をクライアント領域に広げ、タイトルバーとボタンを DWM に描かせる形は採らない（GPUI と同じ。GPUI はこの関数を呼ばない。行 TB1 の Grill、Issue #995。形は §6.0.2）。Mica の窓で、素材をクライアント領域に透かすためだけに余白 -1 で呼ぶことは、§6.0.2「Mica の描き方」の代わりの手として残す（スパイクの GDI の窓は -1 で呼んだ。GPUI は `WS_EX_NOREDIRECTIONBITMAP` と DirectComposition で、呼ばずに出す）。macOS は `titlebarAppearsTransparent` + フルコンテンツビュー（行 P06）という、両OSで公式に文書化された解法を採用する。「継続対応が必要なリスク」ではなく「標準的な実装パターン」として扱い、OSメジャーアップデート時の通常保守に含める。

### 8.9 capture/bubbleハンドラ登録APIのシグネチャ — §7
```csharp
public enum EventPhase { Capture, Bubble }

public static class ElementExtensions
{
    public static Element On(this Element e, PointerEventKind kind, EventPhase phase, PointerHandler handler);
    public static Element OnClick(this Element e, Action handler);   // On(PointerEventKind.Click, EventPhase.Bubble, ...) と同じ
}

public delegate void PointerHandler(in PointerEvent e);
```
V1d の Grill（Issue #335）で、上の形にした。前の形は、ジェネリックの `On<TEvent>(EventType<TEvent>, EventPhase, EventHandler<TEvent>)` と `public delegate void EventHandler<TEvent>(in TEvent e)` だった。`EventHandler<TEvent>` は、implicit usings で見える `System.EventHandler<TEventArgs>` と名前がぶつかるのでやめた。V1 の入力はポインタだけなので、種類は `PointerEventKind` で選ぶ。キーボードのハンドラ（`KeyHandler`）は、行 K1 で同じ形の多重定義として足す。`OnClick` は引数を取らない `Action` で、Flutter の `onPressed: VoidCallback`（`material/button_style_button.dart` 107 行目）と同じ形である。GPUI の `on_click` は `ClickEvent` を受け（`gpui/src/elements/div.rs` 1590 行目）、Avalonia の `Click` は `EventHandler<RoutedEventArgs>` である（`Avalonia.Controls/Button.cs` 123〜128 行目）。イベントの値が要るときは `On(PointerEventKind.Click, ...)` を使う。
登録は当該ノードの`Scope`（§2.3）にクリーンアップ関数として紐づき、ノード破棄時に自動解除される。C# の `event` キーワード（`+=` / `-=`）は使わない。解除をScope に紐づけられず、フェーズも指定できないためである。

### 8.10 タッチ/ペン入力の正規化 — §7
W3C Pointer Events同様、マウス・タッチ・ペンを単一の`PointerEvent`（`PointerType: Mouse | Touch | Pen | Touchpad`、Pen限定で圧力・傾き等。Touchpad は I1c のパンの PanStart・PanUpdate・PanEnd だけに付く）に統一する。ChromiumもFlutterも同じ設計。マルチタッチジェスチャー認識（§7でオプション拡張と位置づけ済み）はこの統一ポインタイベント列を`PointerType`でフィルタして上位に構築する。形は §7「タッチとペン」（I1 の Grill、Issue #384）で決めた。値の約束は W3C Pointer Events に合わせ、圧力はマウスとタッチでも押している間 0.5 にし、傾きとひねりはペンだけが持つ。ジェスチャーの認識（長押し・ピンチ・タッチパッドのピンチ）と、スクロールする箱の拡大は、行 I2 で組む。形は §7「ジェスチャー」（I2 の Grill、Issue #1803）で決めた。`PointerInput` に欄を足さず、タッチパッドのピンチの量は Wheel と PanUpdate と同じ `Delta` に入れる。

### 8.11 fontconfigの静的/動的リンク — §4.5
Linuxのみ動的リンクとする。fontconfigの正当性はユーザー実機の実際のフォント・設定ファイル(`/etc/fonts`等)と一致する必要があり、静的同梱は実機の状態と乖離するリスクがある。§4.5で「フォールバック解決自体はOSに委譲する」と決めた判断の自然な帰結。`libfontconfig`は`libc`/`libX11`同様、ほぼ全Linuxデスクトップに標準で存在する共有ライブラリであり、許容範囲内の動的依存として扱う（Linuxに限り完全な単一静的バイナリは成立しない。配布形態は§0）。P/Invoke 先は `NativeLibrary.SetDllImportResolver` で `libfontconfig.so.1` を解決する。

### 8.12 同梱フォントのサブセット範囲 — §4.5
同梱フォントは `.notdef`（幅 1 em の矩形）と基本ラテン文字（U+0020–007E）だけで、OS のフォールバックがどのフォントも返さなかったときの終点にだけ使う（§4.5、F1 の Grill、Issue #145）。日本語・中国語・韓国語・キリル文字・絵文字は OS のフォントで描き、漢字の字形（Han unification）は、`IFontProvider` に渡す言語で OS が選ぶ（§4.5）。以前の決定（ラテン / キリル / ギリシャ文字＋基本絵文字＋日本語の CJK 統合漢字を同梱）は、配布物の目安（§11.3、5 MB 以下）を超え、比べる相手のどれも同梱しないので改めた（`docs/design-decisions.md`）。

### 8.13 UAX#9自前実装の適合性テスト — §4.2
Unicode公式の`BidiCharacterTest.txt`・`BidiTest.txt`をCIテストスイート（`tests/XylemUI.Text.Tests`）に組み込み、適合をBiDi実装完了の受け入れ基準とする。§8.4で改行アルゴリズム(UAX#14)、§4.1でグラフェムクラスタ検出(UAX#29)も自前実装を決めたため、同様に`LineBreakTest.txt`・`GraphemeBreakTest.txt`も適合性テストとして組み込む。テストデータ1行を1ケースとして xUnit の `[Theory]` で回す。BiDi の 2 つのファイルは合わせて 582,553 行あるので、ファイルごとに 1 つのテストで全行を調べ、違った行を並べて示す（行 P03a）。

**Unicodeバージョンの固定**: UAX#9/#14/#29の自前実装が参照するUnicodeデータテーブル（`tools/UnicodeTableGen`の生成元）は、特定のUnicodeバージョン（Unicode 18.0.0。公開は 2026 年 9 月 16 日、T1 の Grill、Issue #280）に固定し、リポジトリの `vendor/versions.lock` に記録してCIで検証する。「UAX#9アルゴリズム自体」よりも「Unicodeプロパティテーブルの更新作業」の方が長期的な保守負担になりやすいため、バージョンを曖昧にせず明示的に管理する。.NET ランタイムが内蔵する Unicode データ（`char.GetUnicodeCategory`、`Rune`、`StringInfo`）のバージョンとは独立に管理し、テキストパイプラインの判定にはそれらを使わない。

### 8.14 解決済み事項（第1ラウンド、参考）

- Grid実装のカバー範囲 → §3.3で決着
- wgpu-native採用によるLinuxのメモリフットプリント増大 → §5.3で決着

---

