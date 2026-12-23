## 12. テスト基盤（XylemUI.Testing）

ヘッドレスのアプリホスト・仮想クロック・入力の注入・スクリーンショットを、別パッケージ `XylemUI.Testing` として公開する。フレームワーク自身のテスト、アプリ開発者のテスト、AI エージェントによる生成と自己評価（§0）は、すべて同じ API を使う。製品のバイナリ（`XylemUI.Core`）には含めない。

**作る行:** 操作の土台（`HeadlessApp`、仮想の時計と `PumpAndSettle`、ポインタ・キーボード・フォーカスの注入、`Find` / `FindAll`、`AssertNoLeakedScopes`、`PerformanceAssert.DoesNotAllocate`、テスト用のフォント）は行 P02a、描画の土台（PNG、`SaveScreenshotAsync`、ゴールデン比較は `XylemUI.Testing` に、ウィンドウなしの WARP の描画と読み戻しは別のパッケージ `XylemUI.Testing.D3D11` に置き、`HeadlessOptions.Renderer` で差し込む、§12.3「差し込み」）は行 P02a2 で作る。テスト用のフォントは、`HeadlessApp` がどの OS でも文字を測れるように P02a に入れた。`XylemUI.Testing` は Windows だけの DirectWrite のフォント解決に頼れない（P02a の実装の前のオーナーの決定、Issue #460）。ほかの行の土台が要るものは、その行で足す。`app.Ime` は P02c（`ITextInputClient`、§4.7）、文字の入力の `app.Keyboard.Type` は P02b（`TextInputEvent`）、アクセシブル名での検索は P02g（§4.4）、アニメーションを待つことは AN1 である（P02a の Grill、Issue #456）。

**Core との関係:** `XylemUI.Testing` は Core と同じ版で出し、`InternalsVisibleTo` で Core の internal（`WindowInput`、`PointerInput`、`KeyInput`、`UiTree`、`WindowFrames`）を使う。これらを公開すると、Platform との間の内部の型が公開の API になるためである。テストのための公開の口を Core に置かない（`D3D11Renderer.ReadPixel` は S7 でサンプルの検査のために公開したが、P02a2 で公開の API から外す。ウィンドウなしの読み戻しは `XylemUI.Testing.D3D11` が持ち、レンダラのテストは internal の読み戻しを使う（§12.3「差し込み」）。HelloWindow の自己検査はテストへ移す）。`HeadlessApp` は、本物の窓と同じ窓の核（`WindowCore`、Core の internal）を使う（行 PL1、§6.0）。根の値（ロケール、テーマ）、`Mount`、最初のフレーム、閉じた時の後始末は、2 つのホストで同じコードになる。

**record の文字の確かめ（行 TH3、Issue #1004）:** 出荷するアセンブリの record がすべて §0.1「record の文字」の `ToString` を持つことを反射で確かめる助けがあり、出荷する 7 つのアセンブリのテストのプロジェクトがそれぞれ自分のアセンブリに当てる。助けは `XylemUI.Testing` でなく `tests/Shared` に置き、テストのプロジェクトにリンクする（PR #1020 の問い 5 でオーナーが決定、2026-11-29。`XylemUI.Testing` は `src/` の下で `IsAotCompatible` が付くため）。確かめる 3 つのこと、値を作れない型の扱い、並列のテストとの関係は §0.1 に書いた。

### 12.1 テストピラミッド（5層）

| 層                              | 内容                                                            | 実行するOS                  | プロジェクト              |
| ------------------------------- | --------------------------------------------------------------- | --------------------------- | ------------------------- |
| 1. Unicode 適合性               | UAX#9 / #14 / #29 の公式テストデータ（§8.13）                   | 全OS                        | `XylemUI.Text.Tests`      |
| 2. Core の単体テスト            | Reactive・Invalidation・Layout・Focus をレンダラなしで検証      | 全OS                        | `XylemUI.Core.Tests`      |
| 3. DisplayList スナップショット | `BuildDisplayList` の結果をテキストに直して比較。GPU を使わない | 全OS                        | `XylemUI.Core.Tests`      |
| 4. 画素のゴールデン画像         | WARP で描画して読み戻し、許容差つきで比較                       | Windows（v0.4 で Linux も） | `XylemUI.Rendering.D3D11.Tests`（今は画素を CPU の基準と比べる。ゴールデンの画像は第 5 層の Counter と Todo の 2 枚から始め、この層に置くゴールデンは描く語彙を足す行で足す） |
| 5. E2E                          | アプリを丸ごと `HeadlessApp` で動かす。今は Counter と Todo、G1 から Gallery（§13.3） | Windows（文字を整形する HarfBuzz を P04 / P06 まで Windows 向けにしか作らない） | `XylemUI.Desktop.Tests`（G1 で `XylemUI.Gallery.Tests` を足す） |

この 5 層のほかに、OS の API を直接確かめる `XylemUI.Platform.Windows.Tests`（本物のウィンドウを使うテストはここに置く）と、見た目のない部品の `XylemUI.Primitives.Tests` がある。

画素を使わずに検証できることは第3層で検証し、第4層は最小限にする。第3層は GPU にもフォントのラスタライズ結果にも依存しないため、全OSの CI で同じ結果になる。

### 12.2 仮想クロックと PumpAndSettle

フレームワーク内の時刻・タイマー・アニメーションの経過時間は、すべて .NET 標準の `TimeProvider` 経由で得る（§11.6 Invariant 15）。`DateTime.Now`・`Stopwatch`・`Task.Delay` の直接使用は Core では禁止する（アナライザで検出する）。テストでは `TimeProvider` を仮想クロック（`XylemUI.Testing` の `TestTime`。タイマー（`CreateTimer`）も持つ自前の実装で、テストの中にあった 4 つの写しを置き換える。Flutter の `fake_async`（`flutter_test` 3.47.8 の `pubspec.yaml` 28 行目）、GPUI の `TestScheduler`（zed v1.25.3 の `crates/scheduler/src/test_scheduler.rs`）も自前）に差し替え、`IFrameScheduler`（§2.11）もテスト用の実装に差し替える。実時間は一切進まない。フレームの時刻（§2.11）も `TimeProvider` から読むので、慣性の位置は、テストが進めた仮想の時間で決まる。

`PumpAndSettle()` は、次の4つがすべて空になるまで、仮想時間を進めながらフレームを離散的に回し続ける。

1. 予約済みのフレーム（`IFrameScheduler.RequestFrame`）
2. 実行中のアニメーション（ウィンドウのアニメーションの一覧、§2.14）
3. UI キュー（`UiMessage` と `SynchronizationContext` に積まれた `await` の継続、§2.12）
4. 予約済みのタイマー

`Task.Run` 等でスレッドプールに投げた処理は待たない。フレームワークの管理下にないためである。テストで待つ必要がある場合は、その `Task` をテストコードから明示的に `await` してから `PumpAndSettle()` を呼ぶ。無限アニメーション等で静止しない場合に備えて、反復の上限（既定 1,000 回、`HeadlessOptions.MaxIterations`。フレームもタイマーも 1 回と数える）を超えたら失敗させる。

**1 回の反復（P02a の Grill、Issue #456）:** UI キューを空にする。予約したフレームがあれば、時計を 1 フレーム分（`HeadlessOptions.FrameInterval`、既定 1/60 秒）進めて 1 フレーム回す。無ければ、次のタイマーの時刻まで時計を飛ばしてそのタイマーを動かす（GPUI の `advance_clock_to_next_timer` と同じ。zed v1.25.3 の `crates/scheduler/src/test_scheduler.rs` 442〜449 行目）。どちらも無く UI キューも空なら静止とする。上限を超えたら `InvalidOperationException` を投げ、残っている待ちの種類を書く。時間を決めて進める `Pump(TimeSpan)` も出す（Flutter の `pump(duration)`、`flutter_test` 3.47.8 の `lib/src/binding.dart` 2249〜2265 行目）。

**`FrameCallback`（行 XS1、§5.0.5。提案、オーナーの確認待ち）:** `Start` した `FrameCallback` は、`Stop` まで次のフレームを予約し続ける。そのため `PumpAndSettle` は静止にならず、反復の上限で失敗する。無限アニメーションと同じ扱いで、テストは `Pump(TimeSpan)` を使う。Flutter の `pumpAndSettle` も、終わらない時計があると例外になる（3.47.8 の `packages/flutter_test/lib/src/widget_tester.dart` 717 行目）。

**終わりの検査:** `DisposeAsync` のとき、予約したフレームかタイマーが残っていればテストを失敗させる（Flutter の「A Timer is still pending」と同じ。`lib/src/binding.dart` 2543 行目）。止め忘れたタイマーは、別のテストの時計を動かすためである。点滅するキャレットはタイマーを持ち続けるので、`HeadlessApp` の既定では点滅させない（`HeadlessOptions.CaretBlink`、§4.9）。無限に繰り返すアニメーションの画像もタイマーを持ち続けるので、既定では再生せず、最初のフレームを出す（`HeadlessOptions.ImageAnimation`、既定は false、§5.0.4「アニメーション」の「ヘッドレス」、行 IM1 の 3c）。

**隠した窓（行 IM1 の 3b、§2.11「隠した窓と最小化した窓のフレーム」）:** `SetVisible(false)`（§12.4）の後は、フレームを頼んでも予約されない。隠す前に予約されていたフレームは、次の反復で回り、何もせずに戻る。遷移の途中で隠すと、アニメーションの一覧（上の 2 つ目）は空にならない。`PumpAndSettle` は、一覧を、それが予約するフレームを通して見ているので、隠した窓では一覧が残っていても静止とする。予約したフレームもタイマーも残らないので、終わりの検査も通る。`SetVisible(true)` で、覚えていたフレームが予約され、次の `PumpAndSettle` が一覧を空になるまで回す。

```csharp
await using var app = await HeadlessApp.StartAsync(() => Counter());

app.Pointer.Click(app.Find("+1"));
app.PumpAndSettle();

Assert.Single(app.FindAll("clicks: 1"));   // 文字で探す（§12.5「鍵」）
```

### 12.3 ヘッドレス描画と PNG 出力

**方式（行 P02a2）:** Core〜v0.3 の間、画素を出すヘッドレス描画は **Windows の D3D11 WARP**（Microsoft 純正のソフトウェアラスタライザ）に限る。OS のウィンドウもスワップチェーンも作らず、オフスクリーンのレンダーターゲットに描いて CPU へ読み戻す。

**差し込み（P02a2 の Grill、Issue #464）:** 描画は別のパッケージ `XylemUI.Testing.D3D11`（`net10.0-windows`）から差し込む。`HeadlessOptions.Renderer` にそのレンダラを渡したアプリだけが画素を出し、渡さないアプリは描かずに動く（§12.4「土台」）。`XylemUI.Testing` は `net10.0` のままで、Windows の依存を持たない。GPUI のヘッドレスもレンダラを外から渡し（zed v1.25.3 の `crates/gpui/src/app/headless_app_context.rs` 1〜37 行目）、Avalonia 12.1.4 も、描く仕組みを別のパッケージから差し込む（`UseHeadlessDrawing` を切って Avalonia.Skia で描く、`src/Headless/Avalonia.Headless/AvaloniaHeadlessPlatform.cs` 110〜115 行目）。差し込む型は、`XylemUI.Testing` の公開の抽象クラス `HeadlessRenderer` で、渡すものは internal のメンバー（描き先の `IRenderTarget`、フレーム全体の読み戻し、グリフを描く `IGlyphRasterizer`）である。`XylemUI.Testing` は `XylemUI.Testing.D3D11` に `InternalsVisibleTo` で見せる（どちらも Core と同じ版で出す）。レンダラがあるとき、`HeadlessApp` はグリフに空の箱を返す今のラスタライザを、レンダラのものに置き換える。レンダラを渡していないアプリの `SaveScreenshotAsync` と `MatchesGoldenAsync` は、`InvalidOperationException` を投げる（PR #465 のレビュー）。v0.4 の lavapipe も、同じ形の別のパッケージにする。`D3D11Renderer` は、スワップチェーンの代わりにテクスチャへ描く internal の作り方を持つ。その `Present` は何もせず、読み戻しはフレーム全体を CPU に写す。グリフは Windows のレンダラと同じく DirectWrite で描く。公開の `D3D11Renderer.ReadPixel`（S7 でサンプルの検査のために公開した）は外し、レンダラのテストは internal の読み戻しを使う。HelloWindow の `--auto` の画素の検査はテストへ移し、フレームの時間の計測はサンプルに残す。WARP は Windows にしかないため、Linux / macOS では画素を出せない。v0.4（Linux 基盤、§10.4）で Linux の wgpu バックエンドができた時点で、lavapipe（CPU 上で動く Vulkan 実装）経由の Linux 対応を足す。

**フォント:** テストモードでは OS のフォント解決を使わず、**テスト用のフォント**（§4.5 の「テストのフォント」、Noto Sans JP の ASCII とテストで使う日本語のサブセット）だけで描く（テスト用の `IFontProvider`、`XylemUI.Testing` の `TestFontProvider`。フォントは `XylemUI.Testing` に埋め込み、文字が初めて出るときに開くので、文字の無い木は HarfBuzz の無い OS でも動く。行 P02a）。製品の同梱フォントは基本ラテン文字だけなので、Latin / CJK のゴールデンテストを描けない（PR #146 のレビュー）。CI イメージの更新で OS のフォントが変わると、WARP を使っていてもゴールデン画像がずれるためである。

**比較:** ゴールデン画像との比較は、チャンネルごとの差の許容値と、差のある画素数の上限の2つで判定する。`await app.MatchesGoldenAsync("counter.png")` は、合わなければ例外を投げ、実際の画像と差の画像を結果のフォルダに書く。ゴールデンはテストのプロジェクトの `Goldens/` に置き、環境変数 `XYLEMUI_UPDATE_GOLDENS=1` のときは比べずに書き直す（Flutter の `--update-goldens`、Zed の `UPDATE_BASELINE`）。ゴールデンの場所は、`XylemUI.Testing` が配る MSBuild の targets が、テストのプロジェクトのフォルダをテストのアセンブリの属性（`AssemblyMetadata`）に埋め込み、そこから読む。`[CallerFilePath]` は使わない。リポジトリの CI は `ContinuousIntegrationBuild` と `Deterministic` でソースのパスを `/_/` に書き換えるので、呼んだファイルのパスから元のフォルダに戻れないためである（PR #465 のレビュー）。属性に入るのはビルドしたマシンのテストのプロジェクトの絶対パスなので、ビルドしたマシンとは別のマシンでテストを走らせる形（ビルドの成果物を渡す）では見つからない。今の CI はビルドと実行が同じジョブである（PR #469 のレビュー）。ゴールデンは CI の Windows の画像（`windows-latest`）の WARP で作り、手元の Windows の版で合わないときの扱いは `CONTRIBUTING.md` に書く。環境変数が無く、ゴールデンも無いときは、作らずに失敗にする。CI で黙って通らないためである。合わなかったときの実際の画像と差の画像は、テストの出力のフォルダ（`AppContext.BaseDirectory`）の `GoldenFailures/` に書き、CI は失敗したジョブでそれを成果物に載せる。既定の許容差は、チャンネルごとに ±2、それを超える画素は 0 個で、呼ぶときに変えられる。Zed のアプリの比較は ±2 で 99 % の画素（zed v1.25.3 の `crates/zed/src/visual_test_runner.rs` 139 行目、784〜835 行目）、Flutter の `LocalFileComparator` は完全一致である（`flutter_test` 3.47.8 の `lib/src/_goldens_io.dart` 95〜108 行目）。WARP は同じ版なら同じ結果を出すので、超えてよい画素は 0 から始める。最初のゴールデンは Counter と Todo の 2 枚である（P02a2 の Grill）。WARP のバージョンや、グリフを描く DirectWrite のバージョンが変わった場合はゴールデン画像を更新する（§5.0.3）。

**PNG:** PNG の書き出しと読み込みは、BCL の `ZLibStream`（deflate）を使って自前で書く。RGBA 8bit・非インターレースの最小限の実装とし、追加の依存は持たない。読み込みは、行 T9 で色のグリフのために書いたマネージドのデコーダ（`XylemUI.Testing` の `PngDecoder`）で、3 つの OS で読む。製品の PNG は IM1 から Wuffs で読む（§5.0.4）が、Wuffs を含む shim を Linux と macOS で作るのは行 P04・P06 なので、それまでゴールデン画像はこのデコーダで読み、P04・P06 で Imaging に替えて消す（IM1 の Grill の Q11、Issue #743）

```csharp
app.PumpAndSettle();
await app.SaveScreenshotAsync("counter.png");   // AI エージェントはこの画像を見て UI を評価・修正できる
```

### 12.4 入力と IME のシミュレーション

入力は OS のウィンドウサーバーやマウスカーソルを使わず、§7 の統一イベント層（`PointerEvent` / `KeyEvent` / `TextInputEvent`）へ直接注入する。ヒットテスト・capture/bubble・ポインタキャプチャ・モーダル境界の規約（§7）は本番と同じ経路を通る。ドラッグ中にポインタがウィンドウ外へ出るケースも、座標を注入するだけで再現できる。注入の入口は、Platform が OS のメッセージを直した値を渡すのと同じ `WindowInput.Handle(in PointerInput)`（V1c。タッチパッドのパンの PanStart・PanUpdate・PanEnd も、I1c でここから入れる）、`Handle(in KeyInput)` とウィンドウの活性化の `SetActive(bool)`（K1、§7「キーの入力とフォーカス」）である。窓を隠した・最小化したという知らせは、Platform が渡すのと同じ `WindowFrames.SetVisible(bool)` から入れる（行 IM1 の 3b、§2.11「隠した窓と最小化した窓のフレーム」）。キーボードの注入（`app.Keyboard`）とフォーカス（下の `app.Focus`、`Element.Focus()` を包む）は、`XylemUI.Testing` を作る行 P02a で、この入口の薄い包みとして入れる。

**土台（P02a の Grill、Issue #456）:** `HeadlessApp` は OS のウィンドウもスワップチェーンも作らない。テスト用の `IPointerPlatform`（カーソルの形とキャプチャを覚えるだけ）、テスト用の `IFrameScheduler`（予約を 1 つ持ち、`PumpAndSettle` が回す）、`TestTime` で組む。Avalonia 12.1.4 の `Avalonia.Headless`（`src/Headless/Avalonia.Headless/HeadlessWindowImpl.cs`）と GPUI の `TestWindow`（zed v1.25.3 の `crates/gpui/src/platform/test/window.rs`）も、OS のウィンドウを作らない。`app.Pointer` は `Click(Element)`（矩形の中央）と、座標を取る `Down` / `Move` / `Up`、`app.Keyboard` は `Press(Key, KeyModifiers)` と `Down` / `Up`、`app.Focus(Element)` と `app.SetActive(bool)` を持つ。P02b で、`app.Keyboard.Type(string)`（`TextInputEvent` を注入する）、メモリに持つクリップボード `app.Clipboard`、`app.Pointer.Down` のクリックの回数（`clickCount`、ダブルクリックとトリプルクリック）を足す（§4.9）。P02d で、開いているポップアップの根の一覧 `app.Popups`（奥から手前の順、§7.3）と、ボタンを指定する `app.Pointer.Click(Element, PointerButton)`・座標を指定する `app.Pointer.Click(int x, int y, PointerButton)`（右クリックと、外の押下）を足す。`Find` と `FindAll` は、主の木の後に、開いているポップアップの根を奥から順に探す（P02d の 2 つ目の PR。1 つ目の PR は主の木だけを探していた）。行 IM1 の 3b で、`app.SetVisible(bool)` を足した。`SetActive` と同じ形で、`WindowFrames.SetVisible` を呼ぶ。`false` は窓を隠したか最小化したとき、`true` は戻したときに当たる。走っていない `HeadlessApp` で呼ぶと、ほかの口と同じく `InvalidOperationException` を投げる。どれも注入の後に UI キューを空にする。P02d2 で、`app.Keyboard.Press` の文字と数字のキーに、US 配列の文字（`KeyChar`、Shift で大文字、Control では無し）を付けた。Windows のキーのメッセージと同じで、メニューのアクセスキーはこの文字で比べる。行 B2a の実装の 1 つ目で、`OemPlus`（`=`、Shift で `+`）・`OemMinus`（`-`、Shift で `_`）とテンキーの `Add`（`+`）・`Subtract`（`-`）にも US 配列の文字を付けた。Checkbox は + と - を打った文字で受ける（§13.1「選ぶ組」の「キー」）。行 MW1 で、窓の一覧 `app.Windows`（`HeadlessWindow`）、コードから開く `app.OpenWindow`、窓ごとの `Close` と `SetActive`（窓の間のフォーカスの移動）、終わった時の `app.ExitCode` を足す。今の口は `StartAsync` が開いた窓に効く（§6.0.1「ヘッドレス」）。アプリの層のテスト（Counter と Todo）は、本物のウィンドウを使わずに `HeadlessApp` で書く。本物のウィンドウとメッセージループを確かめるテストは、Platform の層（`XylemUI.Platform.Windows.Tests`）に残す。

**IME:** 模擬するのは、IME からフレームワークへ届く**呼び出しの列**だけである。`app.Ime`（`HeadlessIme`、行 P02c）は、木の `ITextInputPlatform` で、`Compose(text, cursor, clauses)`・`Commit(text)`・`Cancel()` を、フォーカスのある欄の相手に流し込む。変換が無いときは選択を、あるときは変換中の範囲を置き換え、取り消しは変換の始めに置き換えた文字に戻す。相手の無いとき・伏せ字の欄・読み取り専用の欄への流し込みは `InvalidOperationException` を投げる（IME が無効、§4.7）。欄から受けた知らせ（`TextChanges`・`SelectionChanges`・`LayoutChanges`）を数え、`BoundsOf(start, end)` で候補の窓の位置を読める。フォーカスのある欄の文字の入力の相手（§4.7 の `ITextInputClient`）を、TSF の文書の口が呼ぶのと同じ順で呼び、変換中の文字の更新・文節・確定・取り消しを流し込む。本物の IME の変換エンジンや、OS の IME API との往復は対象外で、これらは手動の実機 QA（§11.4）で確認する。

```csharp
app.Focus(app.Find("name"));
app.Ime.Compose("にほんご", cursor: 4)
       .Compose("日本語", cursor: 3, clauses: [new(0, 3, DecorationStyle.Solid, Thick: true)])
       .Commit("日本語");
app.PumpAndSettle();
```

### 12.5 木の検索とリーク検査

`XylemUI.Testing` は、テストと AI エージェントが UI を操作・検査するための検索 API を持つ。Core の内部走査器（§2.6）の上に作り、Core には公開の検索 API を置かない。

```csharp
Element button = app.Find("+1");                       // テスト ID か文字で1つ探す。0件・複数件は失敗
IReadOnlyList<Element> items = app.FindAll("todo-item");  // 同じ鍵で、0 件以上を前順に返す
app.AssertNoLeakedScopes();                            // ScopeTracker（§2.3）で破棄されていない Scope がないことを確かめる
```

- `HeadlessApp` は起動時に `ScopeTracker.IsEnabled` を有効にし、`AssertNoLeakedScopes()` はウィンドウを閉じて `PumpAndSettle()` した後に、残っている Scope を生成スタックつきで報告する。行 MW1 からは、開いている窓（`app.Windows`、§6.0.1「ヘッドレス」）をすべて閉じた後に確かめ、アプリの根の Scope と、その下で窓の根の下に無いもの（アプリの始まりの関数が作った Effect など）は数えない。それらは `DisposeAsync` でアプリの根と一緒に破棄される（§6.0.1「Scope の持ち主とアプリの根」）
- 検索は前順（`FirstChild` / `NextSibling` の順）で、a11y の順序（§4.4）と同じ順に結果を返す
- **鍵（P02a の Grill、Issue #456）:** `Find(string)` は、テスト ID が一致するノードを探し、無ければ文字が一致する文字の葉（§3.2）を探す。テスト ID は Core のノードの属性 `.TestId(string)` で付け、付けたノードだけを持つ表（`UiTree` の `NodeHandle` から文字列への表、ノードを消すと消える）に入れる。付けないノードの費用は増えない。Flutter の `Key`（`find.byKey`、`flutter_test` 3.47.8 の `lib/src/finders.dart`）、Avalonia 12.1.4 の `Name`（`src/Avalonia.Base/Controls/NameScopeExtensions.cs` 20〜107 行目）、GPUI（zed v1.25.3）の `debug_selector`（`crates/gpui/src/elements/div.rs` 885 行目）に当たる。`FindAll(string)` は `Find` と同じ鍵で探し、0 件以上を前順に返す（例外にしない）。アクセシブル名と役（`SemanticsRole`）での検索は、行 P02g で `app.FindByRole(SemanticsRole role, string? name = null)` として足す。a11y の木を作り（`HeadlessApp` は最初の呼び出しで木を作り始める）、その前順に、役と、指定があれば名前の一致する節のノードを返す。節の役・名前・状態は `app.AccessibilityOf(Element)` で読む（P02g の Grill、Issue #620）。行 AX1 で、返す `AccessibilityNodeInfo` に、ライブの設定（`Inherit` を解いた後の値）・向き・深さ・位置・数（どれも 1 から数える）と、関係の相手（`LabelledBy`・`DescribedBy`・`Controls` は `IReadOnlyList<Element>`、`ErrorMessage` と `ActiveDescendant` は `Element` で、無ければ `default`。木に載らず落ちた相手は入れない）を足す。行 B5 で、今の項目（`Current`、`SemanticsCurrent`。無ければ None）を足す（実装の 3 つ目でオーナーが決定、[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7650118782)）。行 B2b で、開くポップアップの種類（`Popup`、`SemanticsPopup`。無ければ None）を足す（§4.4.1「行の例外」）。`IsExpanded` は、アンカーの疑似状態か `Expandable` の値で、開閉を持たないノードでは null である（§4.4.1「AX1 で足す形」）。行 AX4 で、表の番号（`RowIndex`・`ColumnIndex`、1 から数え 0 は無し）・数と広がり（`RowCount`・`ColumnCount`・`RowSpan`・`ColumnSpan`、0 は無し）・並び（`SortDirection`）・ショートカット（`KeyboardShortcut`）・アクセスキー（`AccessKey`、無ければ null）と、節が宣言するスクロールの操作（`ScrollActions`、ScrollUp・ScrollDown・ScrollLeft・ScrollRight・SetScrollOffset の組の値）を足す。どれも部品の値とアプリの値を合わせた後の、AccessKit に渡る値である（§4.4.1「AX4 で足す形」）。`AccessibilityInfo.Excluded` のノードとその子孫（`label` 無しの `Icon` など、§4.4.1「外すノード」）は a11y の木に出ないので、`FindByRole` では見つからない。テスト ID で探す。アイコンを描くテストのプロジェクトは、アプリと同じく Theme.Fluent の `.targets` を取り込み、道具がテストのアセンブリに残したフォントを書き足す（IC1、§5.0.4「埋め込み方」）。型を指定して中身を読む `Find<T>` は作らない。文字は文字で探して確かめる（Flutter の `find.text` と `findsOneWidget`、`flutter_test` 3.47.8 の `lib/src/finders.dart` 124〜623 行目と `lib/src/matchers.dart` 45〜165 行目）
- **未処理の例外（行 ER1、Issue #1069 の Grill の問い 7）:** `HeadlessSession` の UI スレッドが、スレッドを作る時に 1 度だけ `ErrorReporting.Handler` を集める口に替える。`HeadlessApp` はその UI スレッドで走り、口を替えない。テストの終わり（`[UiFact]`・`[UiTheory]` の終わり、`HeadlessSession.Run` の本体の終わり、`HeadlessApp.DisposeAsync`）に、取られていない報告が残っていればテストを失敗にする。予期した報告は `TakeExceptions()` で取る（§2.2.2「未処理の例外の行き先」）。テストが既定のハンドラの出力を読まずに済み、手でハンドラを差し替えなくても例外を見逃さない
- **スレッド:** Core の UI スレッドはプロセスで 1 つなので（§2.12）、`XylemUI.Testing` は UI スレッドを 1 つ持ち、テストの本体をそこで動かす口 `HeadlessSession.Run(Func<Task>)` を出す。xUnit v3 の `[UiFact]` / `[UiTheory]` は、その上の薄い別のアセンブリ `XylemUI.Testing.XUnit` に置く（Avalonia 12.1.4 の `src/Headless/Avalonia.Headless.XUnit/Avalonia.Headless.XUnit.csproj` 8・12 行目と同じ分け方）。テストの本体が UI スレッドで動くので、§12 の例は同期の呼び出しのまま書ける。このスレッドの `SynchronizationContext` は、UI キューの仕事を 1 つずつバッチ（§2.2.1）で包まない。テストの本体はキューの 1 つの仕事なので、包むと本体が終わるまで Effect が流れないためである。テストが `Set` したシグナルの Effect はすぐ流れる。アプリの中では `await` の継続が 1 つのバッチになるが、テストの中ではならない（Issue #460）。ほかのスレッドから渡されたテストの本体は 1 つずつ動く。`await` で待つ本体があっても、次の本体はそれが終わるまで待つ。追跡（`ScopeTracker`）と UI キューはプロセスに 1 つなので、2 つのテストの本体が UI スレッドの上で入り混じると、`AssertNoLeakedScopes` が他のテストの Scope を数えてしまう（PR #461 のレビュー）

---

