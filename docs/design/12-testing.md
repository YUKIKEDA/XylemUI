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

`Task.Run` 等でスレッドプールに投げた処理は待たない。フレームワークの管理下にないためである。絵のデコード（§5.0.4）も `PumpAndSettle` は待たない。絵を読んでいる間の部品を試せるようにするためである。画素を読み戻す時だけは待つ（§12.3「比較」）。テストで待つ必要がある場合は、その `Task` をテストコードから明示的に `await` してから `PumpAndSettle()` を呼ぶ。無限アニメーション等で静止しない場合に備えて、反復の上限（既定 1,000 回、`HeadlessOptions.MaxIterations`。フレームもタイマーも 1 回と数える）を超えたら失敗させる。

**1 回の反復（P02a の Grill、Issue #456）:** UI キューを空にする。予約したフレームがあれば、時計を 1 フレーム分（`HeadlessOptions.FrameInterval`、既定 1/60 秒）進めて 1 フレーム回す。無ければ、次のタイマーの時刻まで時計を飛ばしてそのタイマーを動かす（GPUI の `advance_clock_to_next_timer` と同じ。zed v1.25.3 の `crates/scheduler/src/test_scheduler.rs` 442〜449 行目）。どちらも無く UI キューも空なら静止とする。上限を超えたら `InvalidOperationException` を投げ、残っている待ちの種類を書く。時間を決めて進める `Pump(TimeSpan)` も出す（Flutter の `pump(duration)`、`flutter_test` 3.47.8 の `lib/src/binding.dart` 2249〜2265 行目）。

**`FrameCallback`（行 XS1）:** 登録がある間はフレームの時計が回る（§5.0.5）。`Start` した `FrameCallback` は、`Stop` まで次のフレームを予約し続ける。そのため `PumpAndSettle` は静止にならず、反復の上限で失敗する。無限アニメーションと同じ扱いで、テストは `Pump(TimeSpan)` を使う。Flutter の `pumpAndSettle` も、終わらない時計があると例外になる（3.47.8 の `packages/flutter_test/lib/src/widget_tester.dart` 717 行目）。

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

**絵のデコードを待つ（Issue #2399、オーナーの決定、[Issue #2399 のコメント 8299420306](https://github.com/YUKIKEDA/XylemUI/issues/2399#issuecomment-8299420306)）:** `MatchesGoldenAsync` と `SaveScreenshotAsync` は、画素を読み戻す前に、アプリの窓の要素が待っている絵のデコードが終わるまで、実時間で待つ（上限 30 秒。越えたら `InvalidOperationException`）。待つ間は UI キューを回し、デコードの結果を受け取る。終わったら、結果が頼んだフレームを、仮想の時計を進めずに 1 回回す。デコードはスレッドプールで走るので、待たないと、ゴールデンがデコードの速さで変わる（チャットの見本のゴールデンが、絵の無いフレームで落ちた。Issue #2399）。テストがデコードの関数を差し替える口（`ImageDecodeQueue.DecodeForTests`）はプロセス全体に効くので、差し替える試験は、自分の物でない読み込み元を、そのまま本物のデコード（`DecodeSource`）へ渡す。

**PNG:** PNG の書き出しと読み込みは、BCL の `ZLibStream`（deflate）を使って自前で書く。RGBA 8bit・非インターレースの最小限の実装とし、追加の依存は持たない。読み込みは、行 T9 で色のグリフのために書いたマネージドのデコーダ（`XylemUI.Testing` の `PngDecoder`）で、3 つの OS で読む。製品の PNG は IM1 から Wuffs で読む（§5.0.4）が、Wuffs を含む shim を Linux と macOS で作るのは行 P04・P06 なので、それまでゴールデン画像はこのデコーダで読み、P04・P06 で Imaging に替えて消す（IM1 の Grill の Q11、Issue #743）

```csharp
app.PumpAndSettle();
await app.SaveScreenshotAsync("counter.png");   // AI エージェントはこの画像を見て UI を評価・修正できる
```

### 12.4 入力と IME のシミュレーション

入力は OS のウィンドウサーバーやマウスカーソルを使わず、§7 の統一イベント層（`PointerEvent` / `KeyEvent` / `TextInputEvent`）へ直接注入する。ヒットテスト・capture/bubble・ポインタキャプチャ・モーダル境界の規約（§7）は本番と同じ経路を通る。ドラッグ中にポインタがウィンドウ外へ出るケースも、座標を注入するだけで再現できる。注入の入口は、Platform が OS のメッセージを直した値を渡すのと同じ `WindowInput.Handle(in PointerInput)`（V1c。タッチパッドのパンの PanStart・PanUpdate・PanEnd も、I1c でここから入れる）、`Handle(in KeyInput)` とウィンドウの活性化の `SetActive(bool)`（K1、§7「キーの入力とフォーカス」）である。窓を隠した・最小化したという知らせは、Platform が渡すのと同じ `WindowFrames.SetVisible(bool)` から入れる（行 IM1 の 3b、§2.11「隠した窓と最小化した窓のフレーム」）。キーボードの注入（`app.Keyboard`）とフォーカス（下の `app.Focus`、`Element.Focus()` を包む）は、`XylemUI.Testing` を作る行 P02a で、この入口の薄い包みとして入れる。 `Pointer.Click(部品)` が押すのは、描かれた箱の中心である。親のスクロールの位置と、部品と親の変形（`Transform`）も入れて求める（`TreeSearch.CenterOf`、Issue #1835）。

**土台（P02a の Grill、Issue #456）:** `HeadlessApp` は OS のウィンドウもスワップチェーンも作らない。テスト用の `IPointerPlatform`（カーソルの形とキャプチャを覚えるだけ）、テスト用の `IFrameScheduler`（予約を 1 つ持ち、`PumpAndSettle` が回す）、`TestTime` で組む。Avalonia 12.1.4 の `Avalonia.Headless`（`src/Headless/Avalonia.Headless/HeadlessWindowImpl.cs`）と GPUI の `TestWindow`（zed v1.25.3 の `crates/gpui/src/platform/test/window.rs`）も、OS のウィンドウを作らない。`app.Pointer` は `Click(Element)`（矩形の中央）と、座標を取る `Down` / `Move` / `Up`、`app.Keyboard` は `Press(Key, KeyModifiers)` と `Down` / `Up`、`app.Focus(Element)` と `app.SetActive(bool)` を持つ。P02b で、`app.Keyboard.Type(string)`（`TextInputEvent` を注入する）、メモリに持つクリップボード `app.Clipboard`、`app.Pointer.Down` のクリックの回数（`clickCount`、ダブルクリックとトリプルクリック）を足す（§4.9）。P02d で、開いているポップアップの根の一覧 `app.Popups`（奥から手前の順、§7.3）と、ボタンを指定する `app.Pointer.Click(Element, PointerButton)`・座標を指定する `app.Pointer.Click(int x, int y, PointerButton)`（右クリックと、外の押下）を足す。`Find` と `FindAll` は、主の木の後に、開いているポップアップの根を奥から順に探す（P02d の 2 つ目の PR。1 つ目の PR は主の木だけを探していた）。行 IM1 の 3b で、`app.SetVisible(bool)` を足した。`SetActive` と同じ形で、`WindowFrames.SetVisible` を呼ぶ。`false` は窓を隠したか最小化したとき、`true` は戻したときに当たる。走っていない `HeadlessApp` で呼ぶと、ほかの口と同じく `InvalidOperationException` を投げる。どれも注入の後に UI キューを空にする。P02d2 で、`app.Keyboard.Press` の文字と数字のキーに、US 配列の文字（`KeyChar`、Shift で大文字、Control では無し）を付けた。Windows のキーのメッセージと同じで、メニューのアクセスキーはこの文字で比べる。行 B2a の実装の 1 つ目で、`OemPlus`（`=`、Shift で `+`）・`OemMinus`（`-`、Shift で `_`）とテンキーの `Add`（`+`）・`Subtract`（`-`）にも US 配列の文字を付けた。Checkbox は + と - を打った文字で受ける（§13.1「選ぶ組」の「キー」）。行 XS1 で、`app.Pointer.Wheel(Vector2 delta, KeyModifiers modifiers)` を足す（[2026-12-25 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8068661269)）。今のポインターの位置でホイールを回し、`delta` はアプリが受け取る `PointerEvent.WheelDelta` と同じ論理画素で、下と右が正である。外部サーフェスで図を描くアプリが、ホイールでの拡大をテストするためである。Avalonia 12.1.4 の `MouseWheel` は位置も受けるが（`src/Headless/Avalonia.Headless/HeadlessWindowExtensions.cs` 111 行目）、ここでは `Down` と `Up` にそろえて受けない。行 MW1 で、窓の一覧 `app.Windows`（`HeadlessWindow`）、コードから開く `app.OpenWindow`、窓ごとの `Close` と `SetActive`（窓の間のフォーカスの移動）、終わった時の `app.ExitCode` を足す。今の口は `StartAsync` が開いた窓に効く（§6.0.1「ヘッドレス」）。アプリの層のテスト（Counter と Todo）は、本物のウィンドウを使わずに `HeadlessApp` で書く。本物のウィンドウとメッセージループを確かめるテストは、Platform の層（`XylemUI.Platform.Windows.Tests`）に残す。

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
- **モーダルの後ろ（Issue #1747）:** `FindByRole` と `AccessibilityOf` は、支援技術に見える物を答える。モーダルのポップアップが隠すノード（§4.4.1「モーダルの後ろ」）は `FindByRole` の結果に入らず、`AccessibilityOf` は `InvalidOperationException` を投げる。`Find` と `FindAll` は Core の木を探すので、後ろのノードも見つける
- **未処理の例外（行 ER1、Issue #1069 の Grill の問い 7）:** `HeadlessSession` の UI スレッドが、スレッドを作る時に 1 度だけ `ErrorReporting.Handler` を集める口に替える。`HeadlessApp` はその UI スレッドで走り、口を替えない。テストの終わり（`[UiFact]`・`[UiTheory]` の終わり、`HeadlessSession.Run` の本体の終わり、`HeadlessApp.DisposeAsync`）に、取られていない報告が残っていればテストを失敗にする。予期した報告は `TakeExceptions()` で取る（§2.2.2「未処理の例外の行き先」）。テストが既定のハンドラの出力を読まずに済み、手でハンドラを差し替えなくても例外を見逃さない
- **スレッド:** Core の UI スレッドはプロセスで 1 つなので（§2.12）、`XylemUI.Testing` は UI スレッドを 1 つ持ち、テストの本体をそこで動かす口 `HeadlessSession.Run(Func<Task>)` を出す。xUnit v3 の `[UiFact]` / `[UiTheory]` は、その上の薄い別のアセンブリ `XylemUI.Testing.XUnit` に置く（Avalonia 12.1.4 の `src/Headless/Avalonia.Headless.XUnit/Avalonia.Headless.XUnit.csproj` 8・12 行目と同じ分け方）。テストの本体が UI スレッドで動くので、§12 の例は同期の呼び出しのまま書ける。このスレッドの `SynchronizationContext` は、UI キューの仕事を 1 つずつバッチ（§2.2.1）で包まない。テストの本体はキューの 1 つの仕事なので、包むと本体が終わるまで Effect が流れないためである。テストが `Set` したシグナルの Effect はすぐ流れる。アプリの中では `await` の継続が 1 つのバッチになるが、テストの中ではならない（Issue #460）。ほかのスレッドから渡されたテストの本体は 1 つずつ動く。`await` で待つ本体があっても、次の本体はそれが終わるまで待つ。追跡（`ScopeTracker`）と UI キューはプロセスに 1 つなので、2 つのテストの本体が UI スレッドの上で入り混じると、`AssertNoLeakedScopes` が他のテストの Scope を数えてしまう（PR #461 のレビュー）

### 12.6 動いているアプリを調べる道具（行 D8）

人と AI エージェントが、動いているアプリの部品の木、箱、フレームの時間、描き直した理由を見て、入力を送るための道具である。パッケージは `XylemUI.DevTools`。オーナーが 2026-12-23 に Issue #171 で決めたのは、[1 巡目の 5 件](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7990885083)、[2 巡目の 6 件](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7991008783)、[名前の 3 件](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7992259218)（`XylemUI.DevTools`、`DevTools.Enable()`、`xylemui-devtools`）、[使い方の 4 件](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7993426224)である。下で「提案（オーナーの確認待ち）」と書いた物は、まだ決まっていない。「作り手の選択」は、使う人から見えない物である。

- **形:** アプリの中の画面と、外からつなぐ口の 2 つ。どちらも同じ 1 つの「調べる層」の上に載せるので、同じ物を見た時の数は食い違わない
- **できること:** 見ること、入力を送ること、配置と見た目の値を変えて試すこと（行 DT5、Issue #1744。下の「動いているアプリの値を変えて試す」）
- **動くビルド:** 開発中の実行（JIT）と、アプリが頼んだ発行だけ。普通の発行には残らない

#### 入れ方

```csharp
[STAThread]
private static int Main()
{
    DevTools.Enable();                       // XylemApp.Run の前に 1 回。すべての窓に効く
    return XylemApp.Run(App.Root, new WindowOptions("App"));
}
```

```csharp
// XylemUI.DevTools
public static class DevTools
{
    public static void Enable(DevToolsOptions? options = null);
}

public sealed record DevToolsOptions
{
    public Keystroke? OpenKey { get; init; }              // 画面を開くキー。既定は F12。null ならキーでは開かない
    public bool AllowConnections { get; init; } = true;   // false なら、外からの口を開けない
}
```

- **設定の名前:** 型は `DevToolsOptions`（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8017933693)）。2 つの項目の名前 `OpenKey`・`AllowConnections` は決定（[Issue #171 のコメント 7996498192](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7996498192)）。F12 と、それを変えられることは決まっている（[2 巡目の問い 10](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7991008783)）。`OpenKey` は、開く画面と一緒に行 DT4 で入れる
- **つなげるかの既定（[使い方の 4 件](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7993426224) でオーナーが決定）:** `DevTools.Enable()` だけの開発中のアプリに、端末と AI の道具がつなげる。つなげるのは、同じ PC の同じ利用者だけである
- 公開の型はこの 2 つだけで、木、フレーム、記録の型は internal である。アプリのコードが読む口ではないので、公開の契約にしない
- `Enable` は UI スレッドになるスレッドで呼ぶ。2 回目の呼び出しと、`XylemApp.Run` が始まった後の呼び出しは `InvalidOperationException` を投げる（途中から始めると、先に作った部品に作った場所が無い）
- `DevTools` は Core の内部を `InternalsVisibleTo` で読む（作り手の選択）。`XylemUI.Testing` と同じ形で、Core に公開の検索 API を置かない（§12.5）
- 比べたもの: Avalonia は窓に `AttachDevTools` を呼び、既定のキーは F12 である（11.3.0 の `src/Avalonia.Diagnostics/Diagnostics/DevToolsOptions.cs` 15 行目と `DevToolsExtensions.cs`）。GPUI は inspector を debug か専用の feature のビルドだけに入れる（zed v1.25.3 の `crates/gpui/src/inspector.rs`）。Flutter は口の登録を `!kReleaseMode` で囲む（3.47.8 の `foundation/binding.dart` 919〜936 行目）

#### 普通の発行から外す

- Core に機能のスイッチ `XylemUI.DevTools.IsSupported`（`[FeatureSwitchDefinition]`）を置く。Core の `buildTransitive` の targets が、発行の時に false の定数にし、ILC が、調べる層を呼ぶ枝と `XylemUI.DevTools` の中身を落とす。`XylemUIRecordValueTextSupport`（§0.1「record の文字」）と同じ仕組みである（作り手の選択）
- **道具を残す発行（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8017937045)）:** アプリが道具を残すには、発行に `XylemUIDevToolsSupport` を true で渡す（`dotnet publish -p:XylemUIDevToolsSupport=true`）。配る物に近い NativeAOT で時間を測るためである。頼んだ発行だけに残すことは決まっている（[1 巡目の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7990885083)）。設定の名前は、今ある `XylemUIRecordValueTextSupport` にそろえた
- スイッチが false の時の `DevTools.Enable` は何もしない。1 行をアプリに書いたままで発行できる
- JIT の発行（`PublishAot` でない `dotnet publish`）も配れる形なので、発行の runtimeconfig で同じスイッチを false にする。入力を受ける口が、配った物に残らないようにするためである。落とせるのは動きだけで、大きさは減らない

#### 調べる層

Core の中に、フレームの段と無効化の道から呼ぶ口を 1 つ置く。道具を入れない開発中の実行では、口は null で、段の境ごとに null かどうかを見るだけである。

- **いつも記録する物（道具を入れた時）:** 窓ごとに、フレームの合計。1 フレームに 1 つの struct で、番号、始まりの時刻、§2.10 の段ごとの時間（materialization と layout、layout の後の書き込み、a11y の木、表示リスト、グリフ、GPU への発行、Present）、UI スレッドの割り当てのバイト数、layout の回数、描いたかを持つ。長さを固定した輪の配列に置き、フレームの間は割り当てない。残す長さは 600 フレーム（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-7999130195)）。カクついた後に開いても、直前の 10 秒（60 Hz。144 Hz なら約 4 秒）が残る
  - **画面の更新間隔:** 窓が今ある画面の間隔も、フレームごとに持つ。窓を別の画面へ動かすと変わるからである。公開の型 `IFrameScheduler` に、読むだけのプロパティ `RefreshInterval`（`TimeSpan?`、既定は `null`）を足し、Windows では `Win32FrameScheduler` が持つ値を返す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1801#issuecomment-8018378270)）。`FramePresented` と同じく既定の実装を持つので、今ある実装は書き換えずに動く。`null` の時は「遅い」の印を付けない
- **フレームの外で画面を止めた時間（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-7998927014)）:** UI スレッドがフレームの外で走らせたアプリの処理も記録する。クリックの処理が 200 ms かかると、画面は 200 ms 止まるが、フレームの段には何も出ないからである
  - **測る場所:** OS とループが XylemUI を呼ぶ入口である。1 回の呼び出しを 1 つの単位とし、その中で走る handler、Effect、`SynchronousRenderGuard` が後へ回した callback をすべて含む。単位の中でもう 1 つの入口に入った時は、外側の 1 つだけを数え、フレームの中で入った時は数えない。アプリの handler を 1 つずつ測らないのは、handler を足した時に測り忘れるからである。入口は次の表がすべてで、Windows の `UnmanagedCallersOnly` の関数と、ループが直に呼ぶ関数を数え上げた

    | 入口 | ここを通って走るアプリのコード | 種類の名前（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8014214962)） |
    | --- | --- | --- |
    | 窓のメッセージ（`Win32Window.HandleMessage`） | ポインタ、タッチパッド、キー、`WM_CHAR` の文字 | `pointer`、`key`、`text` |
    | 同じ | UIA の操作（`WmAccessKitAction`）と、木を初めて渡す時（`WM_GETOBJECT`） | `accessibility` |
    | 同じ | 大きさ、倍率、アクティブ、OS の設定、タイトルバーのボタン、閉じる時の callback | `window` |
    | 終了の知らせを受ける隠し窓（`Win32SessionWindow`、§6.0.3） | サインアウトとシャットダウンの時に、閉じてよいかを聞く callback | `window` |
    | 翻訳の前に渡すキー（`Win32Window.DeliverKeyBeforeTranslate`） | キーとショートカット。窓の関数を通らない | `key` |
    | OLE の callback（`OleDropTarget` の 4 つ） | OS のファイルや、ほかの アプリからの drop | `drop` |
    | TSF の callback（`TsfTextStore`、`TsfEditSink`） | IME の文字と、選択の変化 | `text` |
    | DirectManipulation の callback | タッチパッドの状態の変化 | `pointer` |
    | UI スレッドの待ち行列の仕事 1 つ（`UiDispatcher.Drain`） | `await` の続き、タイマー、`UiMessage` の受け手、別のスレッドで受けた OS の知らせ（スクロールバーを隠す設定など） | `work` |

  - **単位にしない物:** フレームの中で走る物（動き、慣性のスクロール、端でのスクロール、描いた後の hover の見直し、layout の値を読む Effect）は、フレームの時間に入っている。最初の窓を開く前の処理は、止まる画面がまだ無いので測らない。フォントを読む callback（`FontDataOwner`、`TextAnalysisSource`、`GlyphIntercepts`）、ドラッグを続けるかを OS に答える `QueryContinueDrag`、COM の `AddRef` などは、アプリのコードを呼ばず、ほかの単位かフレームの中で走る
  - **引く時間:** 単位の中でフレームが走った時は、フレームの前と後を別の単位にし、フレームの時間はどちらにも入れない。入れると、同じ時間を 2 回数える。前の単位はそのフレームの、後の単位は次のフレームの「外」になる。単位の中から OS を待つ 4 か所（`DoDragDrop`、システムメニューの `TrackPopupMenu`、トレイのメニューの `TrackPopupMenuEx`、大きさを変えた後の `DwmFlush`）では時計を止める。その間に来た呼び出しは、別の単位として測る。大きさを変える OS の輪は `DefWindowProcW` の中で回り、`HandleMessage` の外なので、待つ時間は入らない
  - **道具の命令を分ける:** 道具の命令も `UiDispatcher` を通る。`DevToolsServer` は自分の仕事に印を付けて渡し、`Drain` は印のある仕事を単位にしない。道具の `await` の続きは UI スレッドの外で走るので、印が要るのは渡す仕事だけである。`tree` の a11y の木を作る時間も、答えを書く時間も入らない（作り手の選択）。道具が無ければ起きない時間で、入れると、調べるたびにアプリが遅く見えるからである
    - `click`・`type`・`press` が `WindowInput` に渡す入力は、アプリの handler を走らせるので、`DevToolsInput` が、人の入力と同じ種類の単位を開く。道具で押してから `frames` で遅さを見る、という使い方のためである（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8000767883)）
    - `screenshot` が頼んだフレームは、画素を読み戻す分だけ遅いので、印を付けてまとめに入れない（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8001257865)）。除いた枚数を書く
  - 前のフレームが終わってから次のフレームが始まるまでの、合計と、一番長い 1 つの長さと種類を、次のフレームの記録に入れる。割り当てない。処理が終わった時に、窓がフレームを頼んでいなければ、その窓の次のフレームには入れない（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8014214086)）。何秒も前の、画面を変えない処理のせいで、後の速いフレームに「遅い」の印が付くからである
  - フレームを頼まない処理は、次のフレームが来るまで記録に出ない。そこで、更新間隔を超えた処理だけを、別の輪の配列に 100 件まで残す（作り手の選択）。1 秒に 1 回止まるアプリでも 1 分以上前まで残り、1 件 32 バイトまでなので 4 KiB に収まるからである
  - OS やほかの部品が UI スレッドを使った時間は入らない。XylemUI の入口の内側だけを測るからで、`frames` の説明にもそう書く
- **「遅い」の印（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-7998931399)）:** 画面の更新間隔を超えたフレームに付ける。60 Hz なら 16.7 ms、144 Hz なら 6.9 ms である。比べる時間は、フレームの時間に、その前の一番長い処理 1 つを足した物である（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8000764939)）。押してから画面が変わるまで、利用者が続けて待つ時間だからである。合計は使わない。小さい仕事が何秒もかけて積もった時に、待っていないのに遅いと出るからである。GPU の時間は足さず、別の欄に示す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8001255556)）。CPU と GPU は並んで進むからである
- **頼まれた間だけ記録する物:** ノードごとの layout と描画の時間、描き直した理由、GPU の時間。頼みが終わると止め、記録を捨てる。GPU の時間は、D3D11 では今ある `GpuFrameTimer`（timestamp の query。結果を待って止まらない）を使い、数フレーム後に埋まる。測れなかったフレームは「無し」と出し、0 にしない
- **描き直した理由:** 無効化（§2.4）を 1 つ 1 件で、フレーム、ノード、変化の種類、書き換えたコードの場所を残す。長さを固定した輪の配列に置き、残す数は 4,096 件（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088094025)）で、あふれたら古い物から捨て、捨てた数を出す。まだ木に付いていないノードの変化は残さない。初めて描く物で、描き直しではないからである。付いた所は、親の「子の変化」に出る
  - 書き換えた場所は、`Signal.Set` の呼び出しのスタックである。無効化は、ふつう Effect の中で起き、Effect は batch の終わりに走る（§2.2.1）ので、無効化の所のスタックには書いた行が無い。そこで、`Set` が読み手に印を付ける間（Computed を通っても同じ呼び出しの中で届く）、待ち行列に入った Effect と、その `Set` の番号を結び、Effect が走る間に起きた無効化に、その番号を付ける。1 つの Effect を 2 つの `Set` が起こしたら、両方を残す（1 つの Effect に、新しい物から 16 個まで。作り手の選択）
    - Computed は、もう印の付いた物では読み手へ進まない（§2.2）。そのままだと、batch の中の 2 つ目の `Set` が Effect に届かない。記録の間だけ、`Set` 1 回につき 1 度は進む。普段の印の付け方は変えない
    - `ListSignal` の書き換えは、読み手に印を付ける前に、行を直接変える（§3.4）。書き換えの始めから終わりまでを 1 つの書き込みと数え、その間の無効化にも同じ場所を付ける
    - アプリの行が無い書き込み（XylemUI の部品の中の Effect が、別の Signal を書いた時）には、その Effect を起こした書き込みを引き継ぐ。直す行は、そちらだからである
  - Effect を通らない無効化には、呼び出しのスタックを直に付ける
  - アプリのコードは、スタックを上から見て、XylemUI のアセンブリ、`System.*`、生成器が書いたコード（`XylemUI.Generated`）の外にある最初のフレームである。`UiDispatcher.Drain`、`WindowFrames.RunFrame`、`WindowInput.Handle`、窓のメッセージの受け口、`XylemApp.Run` より下は見ない。`XylemApp.Run` を呼んだ行が、どの変化にも出てしまうからである。ラムダや非同期のメソッドは、それを書いたメソッドの名前で出す
    - **最適化したコードの行:** 行とメソッドが正しく出るのは、最適化しないビルド（Debug）のアプリである。最適化したコードでは、.NET が呼び出しの場所をおおよそでしか覚えず、小さいメソッドは呼んだ側に入るので、近くの行や、呼んだ側のメソッドの名前になることがある。Release のテストで、48 行目と 49 行目の書き込みが 46 行目と 48 行目と出た。例外のスタックの行も同じである
  - アプリの行が無い時は、代わりに出どころの名前を出す。`animation`（動きと変わり目）、`scroll`、OS が持って来た物の種類（`frames` の「外」と同じ `pointer`・`key` など）、`frame`（フレームの中で、ほかのどれでもない物）である
  - **窓全体の描き直し:** ノードを 1 つも無効にせず、窓を全部描き直すことがある。この時は、理由には原因の名前を出し、OS のフォントの変化（§4.5）は `fonts`、失った GPU デバイスの作り直し（§5.0.2）は `device` とする（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8084160989)）。記録は、窓の根のノードの 1 件で、変化の種類は `window` である（`changes` に出る名前。[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088409330)）。閉じたポップアップは、閉じたコードの行が理由になる。道具の画面の写しのための描き直しは、アプリの変化ではないので残さない
  - スタックを取るのは、頼まれた間だけである。頼んでいない間に足されるのは、`Signal` の書き込み、Effect の実行、無効化の所で static を 1 つ読むことだけで、普通の発行ではそれも消える
- **理由の記録の始めと終わり:** 始めと終わりを別に頼む（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8068486374)）。記録は、始めを頼んだ口に結び付ける
  - 口が閉じたら、アプリが記録を止めて捨てる。相手のプログラムが落ちても、止め忘れても、アプリは遅いままにならない。アプリが先に終わった時は、終わりの頼みが `no_connection` で失敗する
  - 口が開いたままでも、5 分で自動で止まる（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8082268191)）。それまでの記録は、終わりを頼まれるまで残し、答えの `reachedLimit` で知らせる
  - 1 つのアプリで同時に動く記録は 1 つで、2 つ目の始めは `failed` にする。`frames` の `details` と同じである（作り手の選択）
  - 窓ごとの記録である。ほかの窓の変化は入れない
- **部品と、作ったコードの行:** 行は、開発用のビルドの時に、コードに入れる（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8082085244)）。XylemUI の生成器が、部品を作る呼び出しごとに `[InterceptsLocation]` の関数（interceptor）を書く。道具が動く間、その関数は、行を覚えてから元の関数を呼び、戻る時に元へ戻す。ノードは、作られた時に覚えていた一番内側の行を、自分の場所にする。ノードを作るたびにスタックを取る形は、試すと、10,002 個のノードを作る時間が 13〜25 ms から 369〜1,019 ms になったので、やめた。ビルドで入れる形は 15〜43 ms から 16〜25 ms で、差は見えない（どちらも [#1899 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8082085244)）
  - 行を持つ呼び出しは、ほかのアセンブリの、拡張メソッドでない静的メソッドで、`Element` を返す物である。`Box()`、`Button(...)`、`Fluent.Card(...)`、部品のライブラリの関数が入る。アプリの関数が中で部品を作る時は、その関数の中の行になる。拡張メソッドは、受け取った部品を返すので、入れない。宣言の戻り値が型引数の `T` で、呼び出しの時だけ `Element` になる物（一覧から部品を探す関数など）も、部品を作らないので入れない。部品への参照を返す物と、ポインタを受ける物は、差し替えられないか、アプリに unsafe を求めるので、入れない
  - **行が分からない部品:** 次の部品には行が無い。`tree` の答えには `madeAt` を出さない
    - XylemUI の関数を、呼ばずにそのまま渡した時（`Show(open, Elements.Box)`、`items.Select(Elements.Box)`）。呼び出しの式が無く、差し替える所が無いからである。外側に行を持つ呼び出しがあれば、その行になる。ラムダ（`() => Box()`）で書けば、行が出る。アプリの関数をそのまま渡した時は、その関数の中の行が出る
    - 部品が、後から自分で作ったノード（一覧をスクロールして作られた行の枠など）。中のアプリの部品には行がある。部品を作った時に一緒に作られたノードは、アプリがその部品を作った行になる
    - ジェネリックな型の静的メソッドが作った物、開発用でないビルドのライブラリの中で作られた物（呼んだ側が開発用のビルドなら、呼んだ行になる）
  - **入れるビルド:** 最適化しないビルド（Debug。`dotnet run` と `dotnet watch` のふつうの形）で、発行でない物だけに入れる。入れる文字には、ソースのファイルの完全なパスがあり、配るアプリに残してはいけないからである。プロジェクトのプロパティ `XylemUICreationPlaces` に `true` か `false` を書けば、それに従う（プロパティの名前は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088094409)）。ふつうの発行は、生成器が何も書かないので、関数もパスも残らない。`true` にして NativeAOT で発行しても、道具の口のスイッチで ILC が消す。`dotnet build -c Debug` で作った物をそのまま配れば、行も残る。パスを書き換えるビルド（`PathMap`、`ContinuousIntegrationBuild`）では、`[CallerFilePath]` と同じに、書き換えた後のパス（`/_/src/…`）が出る
  - ビルドへは、コンパイラの機能の名前（`Features`）で伝える。生成器は、木のノードを見る時に、意味を調べる前にこれを見るので、ほかのビルドは遅くならない（作り手の選択）
  - 差し替える関数の名前は、呼び出しのあるメンバー（引数の型まで）、呼ぶ関数、その中での順番で決め、行では決めない。ホットリロードは、変えていないメソッドを作り直さないので、行で名付けると、別の呼び出しの行が出る（#1752 と同じ）
- **選んだ部品の覚え方:** ノードの番号と世代のほかに、作った場所と、同じ場所で作られた兄弟の中の順を持つ。作り直した木（行 H1 のホットリロード、`Show` の作り直し）で、同じ部品を選び直せる
- **数えない物:** 道具の画面の窓、窓に重ねる枠とグラフは、木、検索、フレームの合計、記録に入れない。重ねる物を描く時間は、別の段「道具」として出す。フレームの合計と「遅い」の比べ方からは引く（行 DT4c で直した）

フレームの時間で比べたもの:

| | 残す量 | 「遅い」の線 | フレームの外の処理 |
| --- | --- | --- | --- |
| Flutter の DevTools（6c6d9a55、`packages/devtools_app/lib/src/screens/performance/panes/flutter_frames/`） | 決まった上限は見つからない（`flutter_frames_controller.dart`） | 画面の更新間隔。ビルドとラスターを別々に比べる（`flutter_frame_model.dart` 117〜138 行目） | フレームの記録（`FrameTiming`）には入らない |
| Avalonia 12.1.4 | グラフは 360 フレーム（`Rendering/Composition/Server/CompositionTargetOverlays.cs` 65 行目） | 1000/60 ms に固定（同じ行） | 入力の時間を計器に出す（`Diagnostics/Diagnostic.Consts.cs` 21 行目の `avalonia.ui.input.time`） |
| GPUI（zed v1.25.3、feature `profiler`、`crates/gpui/src/profiler.rs`） | 仕事の記録を 16 MiB まで（403〜408 行目） | 無い。長かった 5 件を出す（427・434 行目の `longest_poll_times`） | 仕事 1 つずつの時間と、コードの場所 |

ほかに比べたもの: Flutter はフレームの時間をいつもアプリに渡す（3.47.8 の `scheduler/binding.dart` 273〜283 行目）。Avalonia は、段の時間と数を `System.Diagnostics.Metrics` に出す（12.1.4 の `src/Avalonia.Base/Diagnostics/Diagnostic.Metrics.cs` 22〜56 行目）。GPUI は、部品を作った場所を部品ごとに持つ（`crates/gpui/src/element.rs` 69〜70 行目）。

#### 外からの口

- **口:** 同じ利用者だけがつなげる OS の口。入力を送れるので、口を開けた人はアプリを操作できるからである。TCP のポートは使わない
  - Linux と macOS では Unix ドメインソケットになる。.NET の `NamedPipeServerStream` に `PipeOptions.CurrentUserOnly` を付け、相手の利用者を .NET が確かめる（.NET 10.0.0 の `src/libraries/System.IO.Pipes/src/System/IO/Pipes/` の `NamedPipeServerStream.Unix.cs` 107〜119 行目）
  - Windows では名前付きパイプを自分で作り、持ち主と許可の一覧を、利用者の SID だけにする。.NET の `CurrentUserOnly` は使わない。.NET は `WindowsIdentity.User` ではなく `Owner` に許し（同じフォルダーの `NamedPipeServerStream.Windows.cs` 102〜123 行目）、管理者として動くアプリでは `Owner` が Administrators の組になるので、ほかの管理者もつなげてしまう
  - つなぐ側も、口の持ち主が自分の SID かを自分で確かめ、別の利用者が同じ名前で開けた口にはつながない。.NET の印は、つなぐ側でも `Owner` と比べる（`NamedPipeClientStream.Windows.cs` 204〜215 行目）
  - **管理者として動くアプリ（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8019754973)）:** 同じ利用者でも、管理者として動いていないプログラムはつなげない。口に、アプリの整合性レベルの印を付け、低いレベルからの読み書きを Windows に断らせる。印の無い物は「中」として扱われ（[Mandatory Integrity Control](https://learn.microsoft.com/windows/win32/secauthz/mandatory-integrity-control)）、普通のプログラムも「中」なので、印が無いと、口を通して管理者のアプリを操作できるおそれがある。普通に動くアプリには、管理者の端末からもつなげる。断られた時、端末と AI の道具は、アプリが管理者として動いているなら端末も管理者として開くよう、誤りの文で伝える
  - Windows の名前付きパイプは、ほかの機械からもつなげる。許可の一覧は利用者だけを見るので、つながった相手の機械を `GetNamedPipeClientComputerName` で確かめ、ほかの機械なら閉じる
  - 名前は `xylemui-devtools-<プロセスの番号>`。`apps` は、この名前の口を探し、答えた物だけを並べる。落ちたアプリが残した口は、つながらないので出ない
- **話し方:** 1 行に 1 つの JSON（UTF-8）で、頼みと答えを番号で結ぶ。書くのは `Utf8JsonWriter`、読むのは `Utf8JsonReader` で、リフレクションを使わない（作り手の選択。§0 の NativeAOT）
  - つなぐと、アプリが先に、話し方の版、XylemUI の版、アプリの名前、プロセスの番号、窓の一覧、使える命令の一覧を送る（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8018050810)）
  - 知らない命令、壊れた JSON、1 MiB を超える 1 行には、誤りの答えを返す。長すぎる行の後は、口を閉じる。1 MiB は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8018048904)した。長い文字を打つ頼みには足り、壊れた相手がメモリを使い切る前に止まる大きさとして選んだ
  - 頼みは `{"id":1,"command":"find","key":"保存"}`、答えは `{"id":1,"result":…}` か `{"id":1,"error":{"code":"not_found","message":"…"}}` である（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8016084847)）
  - 命令に無い欄は誤りにする（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8016085299)）。書き間違いに、別の答えを返さないためである
  - 誤りの種類は `bad_json`、`bad_request`、`unknown_command`、`line_too_long`、`not_found`、`ambiguous`、`covered`（押す所に別の物が重なっている）、`not_shown`（窓かノードが見えていない）、`failed` の 9 つで、名前で返す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8017939831)）。つなぐ側のプログラムが、説明の文を読まずに分けて扱えるようにするためである
  - ノードの番号は、番号と世代をつないだ文字（例: `42.7`）で渡す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8017940896)）。消えたノードの番号を、後で別のノードが使っても、取り違えないためである
  - **答えの中身:** 木は平らな一覧で返す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1856#issuecomment-8017938117)）。 `tree`・`find_all`・`find_by_role` は `{"window":1,"nodes":[…]}`、`find` は `{"window":1,"node":{…}}` を返す。ノードは番号 `id` と箱 `box` を持ち、あれば `parent`・`text`・`testId`・`role`・`name`・`hidden`・`madeAt` も持つ。`madeAt` は部品を作ったコードの場所で、`file`・`line`・`method` を持つ（名前は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088408545)）。1 つのノードの番号で `tree` を頼むと、そのノードに `layout` と `look` が加わる。無い値は欄ごと書かない。木を入れ子にせず親の番号で表すのは、深い木でも、1 つのノードをそのまま取り出せるようにするためである
  - 命令は後から足せる。頼みに答える形のほかに、アプリから知らせる形（例: 作り直しが終わった）の場所を空けておく。行 H1 と DT5 が使う
- **走る所:** 読み書きは口のスレッドで行い、命令は UI スレッドのキュー（§2.12）に入れて、フレームとフレームの間に走らせる。1 つの命令は 1 つのバッチである。フレームの途中の木は見えない
  - 口は、専用のスレッドで接続を待つ（作り手の選択）。道具は 1 秒でつながらないと「アプリが無い」と答えるので、スレッドプールの上で待つと、アプリがプールをふさいでいる間は見つからなくなる。.NET の `WaitForConnection` は、非同期の口では待ちの終わりをプールで受けるので、Windows では `ConnectNamedPipe` の終わりを直に待つ。ほかの OS は .NET の待ちのままで、ふさがっている間はつながらない
  - 初めのあいさつは、この専用のスレッドで書く。その後の命令の読み書きは、プールが空くまで進まないことがある

検索（`TreeSearch`）と、キーと文字の入力を作る所（`UsKeyboard`）は Core の `Inspection` に置き、`XylemUI.Testing` と道具が同じコードを使う。命令の名前も `XylemUI.Testing` にそろえる。AI が試した手順を、そのままテストに写せる。

| 命令 | `XylemUI.Testing` | すること |
| --- | --- | --- |
| `apps` | — | 動いているアプリの一覧。ほかの命令は、アプリが 2 つ以上ある時に相手を選ぶ |
| `tree` | — | 木。ノードごとに番号、親、箱（窓の座標）、文字、テスト ID、役と名前、作った場所。1 つのノードを頼むと、レイアウトと見た目の値も出す |
| `find`・`find_all` | `Find`・`FindAll` | テスト ID か文字で探す。規則は §12.5 の「鍵」 |
| `find_by_role` | `FindByRole` | 役と名前で探す |
| `click` | `Pointer.Click` | ノードの真ん中か、窓の座標を押す |
| `press` | `Keyboard.Press` | キーを押して離す |
| `type` | `Keyboard.Type` | 文字を打つ |
| `screenshot` | `SaveScreenshotAsync` | 窓の PNG |
| `frames` | `last`、または `details` と `seconds` | 既定はまとめと遅い 5 枚。`last` で 1 枚ずつの表。`details` は、頼んだ秒数だけノードごとの時間と GPU の時間を記録して返す |
| `invalidations_start`・`invalidations_stop` | — | 描き直した理由の記録を始め、終えて結果を出す。端末では `invalidations` の 1 つにまとまる |

- 入力は、窓の核の `WindowInput` に渡す。`XylemUI.Testing` と同じ入口で、当たり判定、モーダルの遮り、フォーカスの規則も同じである。OS の入力は作らないので、ほかのアプリには届かず、窓が前に無くても動く。非活性の窓では、窓が覚えているフォーカスのノードにキーを配る
- `click` は、ノードの真ん中に別の物が重なっている時、押さずに、重なっている物を答える（`covered` とその番号。[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1884#issuecomment-8066176832)）。ボタンの中の文字のように、自分ではポインタを受けないノードは、それを囲む、受けるノードを押す。真ん中は変形（`Transform`）も入れて数える
- `click` は、非活性の部品を、人が押した時と同じに押し、答えに `disabled` を付ける（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1884#issuecomment-8066177897)）
- `click` は、真ん中がスクロールの外にあるノードを、見える所までスクロールしてから押し、答えに `scrolled` を付ける（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1884#issuecomment-8066178954)）
  - 動かし方（提案、オーナーの確認待ち）は、フォーカスや支援技術が使う「見える所へ動かす」（§7 の Bring into view）と同じである。ノードを囲むスクロールの容器を内側から順に、全体が見える最小の距離だけ、動きを付けずに動かす。容器より大きいノードは、真ん中が見える所まで動かす。真ん中がもう見えていれば動かさない
  - 動かした後に、重なりをもう一度調べる。上に残る見出しなどが重なれば、押さずに `covered` を返し、文にスクロールしたことを書く。モーダルの後ろのノードは、動かしても押せないので、動かさずに `covered` を返す
  - 動かした後は、次のフレームの頼みが無くなるか 1 秒たつまで待ってから押す。動き続ける画面では、押した後の待ちと合わせて 2 秒かかる
  - 仮想化した一覧（§3.4）で、まだ作っていない行にはノードが無いので、`not_found` を返す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1884#issuecomment-8068136296)）。範囲の外でも、フォーカスがあるなどで残している行は、スクロールして押す
- `click` は、隠れているノード、大きさの無いノード、スクロールしない箱に切られて真ん中が見えないノードを、押さずに `not_shown` を返す。隠れているか最小化した窓でも同じである（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1884#issuecomment-8068135740)）
- 欄は、`click` が `node`・`key`・`x` と `y`（窓の座標、論理ピクセル）のどれか 1 つ、`press` が `stroke`（`ctrl-s` のキー割り当ての書き方と、`Ctrl+S` の両方。[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1884#issuecomment-8068136885)）、`type` が `text` である。`press` の文字のキーは、US 配列で探す（**提案、オーナーの確認待ち**）。答えは、`click` が押した点と当たったノード、`press` と `type` が、部品が受けたか（`handled`）である（**提案、オーナーの確認待ち**）
- 役と名前は、支援技術と同じ木（§4.4.1）から読む。支援技術が動いていない窓では、木を見る命令（`tree`、`find`、`find_all`、`find_by_role`）がその木を作る。作った木は、1 秒の間これらの命令が来ない時、つながるプログラムが無くなった時、`frames` の `details` を測り始める時に捨てる（1 秒は作り手の選択）。残すと、後の layout のフレームに a11y の木の時間が加わる。命令のたびに捨てると、続けて送る時に毎回作り直す。道具の窓（DT4a）も、開いている間だけ持ち、閉じる時に捨てる。道具の窓と命令の両方が読む木は、両方が終わった時に捨て、支援技術がつながった木は捨てない
- 入力の命令は、起きたフレームが終わり、次のフレームの頼みが無くなるか 1 秒たつまで待ってから答える（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-8065817269)）。Flutter の道具は止まるまで待ち、動き続けるアプリでは時間切れになる（Flutter 3.50.4 の `packages/flutter_driver/lib/src/driver/driver.dart` 779〜782 行目）。続けて `find` を呼んでも、前の木を見ない。1 秒で落ち着かなければ、答えの `settled` を false にする。終わらないアニメーションがある画面では、入力のたびに 1 秒待つ。入力でアプリが終わる時（最後の窓の「閉じる」を押した時など）も、答えを返してから口を閉じる。`settled` は true にする（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1962#issuecomment-8085060000)）。答えを読まない相手のために、アプリの終わりが待つのは 0.5 秒まで（作り手の選択）
- **`click`（[使い方の 4 件](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7993426224) でオーナーが決定）:** 2 巡目で選んだ名前の一覧には無かったが、足す。テストの `Press` はキーを押す命令なので、ボタンをポインタで押す命令が要る。名前は、テストの `Pointer.Click` にそろえた
- `screenshot` は、窓とポップアップを 1 フレーム描き直し、Present の前に写す。Present の後のバックバッファは中身が決まっておらず、前の表示リストだけを描き直すと、その間に手放した画像を指すことがあるからである。答えは PNG を base64 にした文字で、ファイルに書くのは道具の側である。アプリは、ほかのプログラムが言う場所に書かない（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1884#issuecomment-8068137415)）。Mica の窓では、後ろの素材は写らず、透けた画素になる。PNG の書き手（`PngWriter`）は、Core の `Inspection` にあり、`XylemUI.Testing` と同じ物を使う。描けなかったフレーム（GPU の上限を超えたもの）では、`not_shown` を返す（**提案、オーナーの確認待ち**）
  - 隠れているか最小化した窓も、窓を出さずに描いて返す。最小化した窓は、元に戻した時の大きさで描く（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1884#issuecomment-8066328574)）
  - その大きさは、窓が最後に見えていた時の大きさである。一度も表示していない窓では、作った時の大きさである。最小化の `WM_SIZE` では、木の大きさもバックバッファの大きさも変えないので、`GetWindowPlacement` は読まない。その通常の矩形は、最大化から最小化した窓では、元に戻した時の大きさと違う
  - 命令の中で 1 フレームを走らせ、バックバッファに描いて読み、Present しない。`ShowWindow` もフォーカスの移動もしない。アニメーションは、その時刻まで進む。描いた変化はまだ誰も見ていないので、窓が見えた時に全部を描き直す。写しを頼まれていないフレームには、何も足さない
- **`apps` を入れる（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-8065817753)）。** アプリが 2 つ以上動く時に、相手を選ぶために要る

#### 端末と AI から使うコマンド

コマンドの名前 `xylemui-devtools` は決まっている（[名前の 3 件](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7992259218)）。出力の既定と、アプリが 2 つ以上ある時の動きも、[使い方の 4 件](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7993426224) でオーナーが決めた。この節で「決定」と書いていない物は、**提案（オーナーの確認待ち）** である。

- **配り方:** .NET tool。パッケージの名前は `XylemUI.DevTools.Cli`（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1900#issuecomment-8068936863)）。端末と MCP の両方が入るので、`Mcp` とは付けない。アプリの依存には入らない
- **形:** 上の表の命令が、同じつづりの副命令になる。`mcp` は、標準入出力の MCP のサーバーを始める。端末でも MCP でも、名前が 1 つで済む

```text
xylemui-devtools apps
xylemui-devtools tree [--node <番号>] [--depth <段>]
xylemui-devtools find <テスト ID か文字>
xylemui-devtools find_all <テスト ID か文字>
xylemui-devtools find_by_role <役> [--name <名前>]
xylemui-devtools click <番号 | テスト ID か文字> | --at <x>,<y>
xylemui-devtools press <キー>                      # 例: Ctrl+S
xylemui-devtools type <文字>
xylemui-devtools screenshot [--out <ファイル>]
xylemui-devtools frames [--last <数>]
xylemui-devtools frames --details --for <秒> [--top <数>]
xylemui-devtools invalidations --for <秒>
xylemui-devtools mcp

すべての副命令: [--app <プロセスの番号 | アプリの名前>] [--window <窓の番号>] [--json]
`--` の後ろは、`--` で始まっていても文字として読む（例: type -- --json）
```

- **相手のアプリ:** 1 つだけ動いていれば、それを使う。2 つ以上なら、一覧を出して止まり、`--app` で選ばせる（決定）。`--app` の無い時は、環境変数 `XYLEMUI_DEVTOOLS_APP` を読む（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-8065818266)）。同じ名前のアプリが 2 つある時は、番号で選ぶ。数字だけの値は、プロセスの番号と読む。番号で選んだ時は、その番号の口だけにつなぐ（作り手の選択、Issue #2012）。ほかのアプリが止まっていても、待たされないためである。その口が無いか、答えない時だけ、ほかの口にもつなぎ、選べるアプリの一覧を誤りに付ける
- **`click` の相手:** `42.7` の形はノードの番号と読む。その形の文字を持つノードは、`find` で番号を調べて押す
- **出力:** 既定は人が読む文字（決定）で、木は字下げで、一覧は表で出す。`--json` を付けると、答えを 1 つの JSON で標準出力に出す。失敗も JSON で出す。文字の形は変わることがあるので、スクリプトは `--json` を使う。`--json` の無い時の誤りの文は、標準エラーに出す
- **終わりの番号（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-8065818837)）:** 0 は成功、1 は命令の失敗（見つからない、2 つ以上見つかった、押す所に別の物が重なっている）、2 は書き方の誤り、3 はつなぐ相手が決まらない（動いていない、2 つ以上ある、つながらない、話し方の版が違う）。道具が出す誤りの種類は `usage`、`no_app`、`many_apps`、`refused`（アプリが断った。管理者として動くアプリか、別の利用者のアプリ）、`no_connection`、`other_protocol`、`cannot_write` で、ほかはアプリの答えのままである。アプリが 30 秒答えなければ `no_connection` にする（作り手の選択）
- **1 回ごとにつなぐ:** 副命令は、つないで、1 つ頼み、終わる。ノードの番号は世代を含むので、次の回でも使え、消えたノードなら失敗になる。記録は口がつながっている間だけなので、端末の `invalidations` は、`--for` の秒だけ記録して結果を出す。端末の側が、始めを頼み、待ち、終わりを頼むので、待つ間に Ctrl+C で止めると、口が閉じて記録も止まる。`--for` は `frames` と同じ 1〜60 である（作り手の選択）。MCP も呼び出しごとにつなぐが、`invalidations_start` の口だけは、`invalidations_stop` まで開けておく。止めずにもう一度始めると、前の記録を捨てて始め直す（作り手の選択）
- **`tree` に出す、作ったコードの場所:** 行の終わりに `from ファイル:行 メソッド` と書く（例: `from Views\Editor.cs:41 Editor.Toolbar`。[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088408949)）
- **`invalidations` の中身:** 書き換えたコードの 1 行を 1 件にする。描き直した部品の数と、部品の例を付ける（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8068485063)）。多い順に並べ、例は 3 つまで出す（作り手の選択）
  - 端末では、ファイルの場所を今のフォルダーから書く。フォルダーの外の物は、完全なパスで書く。JSON と MCP は、いつも完全なパスである（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8068485560)）
  - 答えは `window`、`seconds`（記録した長さ）、`dropped`（捨てた数）、`reasons` を持つ。理由は、起きた順に全部ではなく、コードの行ごとに 1 件にまとめる（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088094750)）。1 件は、`file`・`line`・`method`（アプリの行が無い時は `source`）、`writes`（書いた回数）、`nodes`（描き直したノードの数）、`frames`（描き直したフレームの数）、`changes`（変化の種類ごとの数）、`examples`（ノードの番号、テスト ID、文字）である（欄の名前は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088409684)）

```text
src\Todo.cs:42 App.Todo.Toggle: 1 write, 200 nodes in 1 frame (paint 200)
  42.7 #row "牛乳を買う"
  43.1 #row "本を返す"
  44.1 #row "切符を取る"
(animation): 18 writes, 1 node in 18 frames (paint 18)
```

- **`frames` の中身（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-7998929391)）:** 何も指定しない時は、まとめと、遅かった 5 枚を出す。まとめは、段ごと、フレームの合計、フレームの外の処理の、中央の値・95 % の値・最大と、割り当ての最大、更新間隔を超えた枚数である。5 枚は、「遅い」の印と同じ時間で、長い順に並べる。全部の表は `--last <数>` で出し、新しい物を後に置く
  - 描かなかったフレーム（layout だけで終わったもの）も記録には残すが、まとめの値には入れない（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8000770465)）。すぐ終わる物が多く混ざると、中央の値が下がり、描く時の遅さが見えなくなるからである。除いた枚数を書く
  - 更新間隔を超えたフレームの外の処理は、始まりの時刻、種類、長さを、長い順に 5 件まで出す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8000772737)）
- **`frames` の答えの形:** 項目の名前は短い物にする（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8014298394)）。時間はミリ秒の数で、名前に単位を付けない（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8001261168)）。単位は説明に書く。無い値は欄ごと書かない。`window`、`interval`（画面の更新間隔）、`summary`（段の名前ごとの `p50`・`p95`・`max`、`frames`、`slow`、`notDrawn`、`detailed`、`captured`、`toolsOnly`）、`frames`（1 枚ごとの `number`、`start`、`total`、段の名前ごとの時間、`outside` の `total`・`longest`・`kind`、`allocated`、`layouts`、`gpu`、`slow`）、`work`（フレームの外の長い処理の `start`・`kind`・`duration`）を持つ。`details` では `nodes`（ノードの番号、テスト ID、`self`、`total`、`count`、`max`、`share`）が加わる
  - 重ねる物を描く段の名前は `tools`、そのためだけのフレームの印は `toolsOnly` で、まとめに入れない（名前は[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8112605015)。行 DT4b）
- **ノードごとの時間:** `--for` の秒だけ記録し（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-7999128781)）、自分だけの時間が長い順に 20 個を出す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-7999131608)）。`--top <数>` で変えられる。端末は 1 回ごとに口を閉じるので、始めと終わりを別の命令に分けると、記録を止める物が無くなる
  - 自分だけの時間は、そのノードの layout と描画の時間から、子の分を引いた物である。1 つのノードに、測った間の合計、回数、最大の 1 回を出し、全体に占める割合も付ける
  - 記録の間は、ノードごとに時計を読むので、フレームが遅くなる。その間のフレームには印を付け、まとめに入れない（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8001257865)）。`--for` は 60 秒まで（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8001258683)）で、1 秒からの整数だけを受け、ほかは断る（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1802#issuecomment-8014297832)）
- `screenshot` は、`--out` が無ければ、今のフォルダーに時刻の付いた名前（`xylemui-20261224-093015.png`）で書き、その名前を出す。同じ名前があれば、番号を付けて別のファイルにする。`--out` のファイルは上書きする
- **MCP（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-7997449475)）:** 公式のパッケージ `ModelContextProtocol.Core` 2.5.0 を使う（取得も[決定](https://github.com/YUKIKEDA/XylemUI/issues/1771#issuecomment-7997450193)）。参照するのは `XylemUI.DevTools.Cli` だけで、アプリとアプリのパッケージには入らない（§0 の表）
  - 上の表の命令が、`apps` も含めて 1 つずつ MCP の道具になる。引数は、口の頼みの欄と `app` である。答えは、`--json` と同じ JSON を、構造のある中身（`structuredContent`）と文字の両方で返す。違うのは 2 つで、`apps` は一覧を `apps` という欄に入れ（古い版の相手は、物の形しか受けない）、`screenshot` は画像を直に返してファイルを書かない。失敗は `isError` と、`--json` と同じ誤りである（作り手の選択）
  - `xylemui-devtools mcp --app <相手>` と環境変数は、`app` の無い呼び出しの相手になる

比べたもの:

| | 相手の選び方 | 機械が読む形 | 失敗 |
| --- | --- | --- | --- |
| `adb`（Android 10 のソース） | `-s` か環境変数 `ANDROID_SERIAL`（`adb/client/commandline.cpp` 87 行目）。2 つ以上なら `more than one device/emulator` で失敗（`adb/transport.cpp` 891 行目） | 共通の形は無い | |
| `flutter` 3.47.8 | `-d`（`runner/flutter_command_runner.dart` 105 行目）。2 つ以上なら指定を求める（`base/user_messages.dart` 180〜184 行目） | 副命令ごとの `--machine` | 書き方の誤りは 64、ほかは 1（`packages/flutter_tools/lib/runner.dart` 197〜211 行目） |
| `playwright-cli` 0.1.27（README） | `-s` か環境変数 `PLAYWRIGHT_CLI_SESSION` | どの副命令も `--json`。失敗も JSON | |

指定か環境変数で相手を選ぶ形は `adb` と `playwright-cli` に、2 つ以上ある時に止まる形は `adb` と `flutter` に合わせ、機械が読む形は `playwright-cli` に合わせた。

#### 動いているアプリの値を変えて試す（行 DT5）

アプリを止めず、コードも書き換えずに、1 つの部品の配置と見た目の値を変えて、結果を画面で見る。道具で変えた値を「試した値」、アプリのコードが書いた値を「アプリの値」と呼ぶ。オーナーが 2026-12-26 に Issue #1744 で決めた。

- **使える人とビルド:** ほかの命令と同じである（上の「外からの口」と「普通の発行から外す」）。端末と MCP の両方から使える。道具の画面からも試せるようにする（下の「画面」、行 DT6）。これは、AI がもう入力を送れること（[Issue #171 の 1 巡目の問い 4](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7990885083)）と、端末の命令が同じ名前で MCP の道具になること（上の「端末と AI から使うコマンド」）から導いた。端末の命令は AI も動かせるので、MCP だけ断っても守れる物が無い
- **変えられる値（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087251788)）:** 余白、すき間、大きさ、並べる向きとそろえ方、色、枠、角の丸み、影、透明度、文字の大きさと太さ。文字の中身、無効の印、クリックの処理は変えられない。アプリの状態と動作を変える物で、見た目の調整ではないからである

  | 種類 | 名前（部品に書くメソッドの名前と同じ。大文字と小文字は区別しない。[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087574852)） |
  | --- | --- |
  | 余白とすき間 | `Padding`、`Margin`、`Gap` |
  | 大きさ | `Width`、`Height`、`MinWidth`、`MinHeight`、`MaxWidth`、`MaxHeight`、`WidthFraction`、`HeightFraction`、`FlexGrow`、`FlexShrink`、`FlexBasis` |
  | 向きとそろえ方 | `Direction`、`AlignItems`、`AlignSelf`、`AlignContent`、`JustifyContent`、`JustifyItems`、`JustifySelf` |
  | 見た目 | `Background`、`Foreground`、`Border`、`BorderPaint`、`CornerRadius`、`Shadow`、`Opacity` |
  | 文字 | `FontSize`、`FontWeight` |

  - `Direction` だけは、同じ名前のメソッドが無い。向きは `Row` と `Column` で決まるからである。一覧の貼れる形も、`Row` か `Column` で出す
  - 値の書き方は、メソッドの引数と同じである（`Padding` に `12, 8`）。色は `#RRGGBB` か `#RRGGBBAA`、列挙は名前で書く。グラデーションは、今の値としては見せるが、試せるのは 1 つの色だけである（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087575143)）
  - 範囲と形は、部品に書く時と同じ検査で確かめる。合わない値は書かず、`bad_request` で理由を返す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)）
- **アプリが同じ値を書いた時（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087251155)）:** 試した値を見せ続ける。アプリの値は裏で新しくし、取り消すと、その最新の値に戻す。道具には両方の値を出す
  - アプリの値は、木の setter で別に持つ。`Padding` などは、今の `LayoutStyle` を読み、一部だけを変えて書き戻す（§3）。試した値を混ぜたまま読ませると、試した値がアプリの値として書かれてしまうので、書く側にはアプリの値を読ませる
  - layout と描画は、試した値を重ねた後の値を、今と同じ場所から読む。段には枝を足さない（作り手の選択）
- **状態ごとの見た目（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087320917)）:** 乗せた時（`Hovered`）や押した時（`Pressed`）の `PaintStyle` は、`state` を付けて変える。頼むと、その部品を、その状態の見た目に見せ続ける。見た目だけの話で、handler は走らず、支援技術の状態も、フォーカスも変わらない。`state` を付けずに背景を変えた時は、アプリが `Background` を書いた時と同じで、乗せた時の色がある部品では、乗せるとその色になる
- **どの部品に効くか（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087320621)）:** 頼んだ 1 つの部品に効く。`all` を付けると、同じ行のコードが作った、同じ窓の部品すべてに効き、答えに数を出す。後からその行が作った部品にも効く。作った行が分からない部品では `all` を使えず、`failed` で理由を返す
  - 1 つの行がノードを 2 つ以上作る時は、頼んだノードと同じ位置のノードに効く。ボタンの中の文字に頼めば、同じ行のボタンの文字だけが変わる（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)）
  - `all` で変えた後に 1 つの部品を別に変えると、その部品だけが新しい値になり、取り消すと `all` の値に戻る。`all` の値は、効いているどの部品から取り消しても、全部から外れる。ここまでは[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)した。後から `all` で変えると、1 つずつの値と入れ替わる（作り手の選択）
- **部品が作り直された時（「[アプリが終わるまで残す](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087321287)」という決定から導いた）:** 部品が木から消えても、試した値は覚えておき、同じ部品が作り直されたら付け直す
  - **一覧の行でない部品:** 閉じたダイアログや、`Show` で消した部品である。上の「選んだ部品の覚え方」で同じ部品を選び直す。消えている間は値を覚えておき、アプリの値がその間に変わっていても、付け直した後のアプリの値は新しい物になる。ホットリロードで作り直された時は、下の「ホットリロードの後」の決まりに従う
  - **一覧の行の中の部品（`For` と `VirtualFor`）:** 行を、位置ではなく項目のキーで見分ける。仮想化した一覧で、スクロールして消えた行が戻ると、同じ項目の行に付け直す。項目が一覧から無くなった時は外し、`style_changes` の「外した値」に出す
  - **見分け方:** 根からその部品までの道で見分ける。行は項目のキー、ほかのノードは、作った呼び出しと、同じ呼び出しが作った兄弟の中の順である。どのノードにも作った行が無いポップアップは、ほかのポップアップと見分けられないので、消えた時に外す（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)）
- **ホットリロードの後（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087251490)）:** コードで変えた値だけを外し、ほかは残す
  - 作り直す直前のアプリの値と、作り直した後のアプリの値を比べ、違えば外す。コードに書いた値が試した値と同じなら、画面は変わらない。Signal の値はホットリロードで残る（§2.13）ので、値が違うのは、ふつうコードを変えた時である
  - 同じ部品が見つからない時も外し、そのことを一覧に出す。上に行を足しただけでは見失わないように、部品は、行ではなく、行を持つ関数の名前の元（呼び出しのあるメンバー、呼ぶ関数、その中での順番）で探す（作り手の選択）
  - 作り直す時に木に無い部品（閉じたダイアログや、スクロールで消えた行）は、外さずに残し、次に作られた時に比べる（作り手の選択）
- **いつ消えるか（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087321287)）:** 取り消すか、アプリが終わるまで残る。端末の命令は 1 回ごとに口を閉じるので、口が閉じても消さない。忘れたままにしないように、`tree` と `screenshot` の答えに、試した値の数を出す。0 の時は書かない
- **コードへの移し方（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087252146)）:** 道具はソースを書き換えない。変えた値の一覧を出し、直すのは人か AI である。1 件は、部品を作ったファイルと行、アプリの値、試した値、貼れる形（`.Padding(12, 8)`）を持つ。1 つの行が一覧の全部の部品を作ることや、値がテーマや計算から来ることがあり、どこを直すかは道具には決められない。ファイルのパスの形は `invalidations` と同じで、端末では今のフォルダーから、JSON と MCP では完全なパスである
  - 行は、部品を作った呼び出しの行である。`.Padding(...)` を書いた行とは違うことがある。作った行が無い部品（NativeAOT で道具を残した発行など）では、行を出さない

命令（名前は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087321618)。欄の名前は作り手の選択）:

| 命令 | 欄 | すること |
| --- | --- | --- |
| `styles` | `node`、`state` | 部品の、変えられる値の一覧。名前、アプリの値、試した値 |
| `set_style` | `node`、`name`、`value`、`state`、`all` | 値を試す。答えは、変えた部品の数 `nodes`、アプリの値 `app`、試した値 `tried` |
| `unset_style` | `node`、`name`、`state`。どれも無ければ全部 | 試した値を取り消す。答えは、取り消した数 `unsetValues` |
| `style_changes` | — | 値を試している部品 `parts` と、道具が外した値 `droppedValues` の一覧。コードに移すための形。`droppedValues` は 100 件までで、全部を取り消すと消える（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)） |

```text
xylemui-devtools set_style 42.7 Padding "12, 8"
xylemui-devtools style_changes

src\Todo.cs:42 App.Todo.Row  42.7 #row
  Padding  8 -> 12, 8   .Padding(12, 8)
```

- `unsetValues`、`parts`、`droppedValues` の名前は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095636642)した。`invalidations` の答えの `changes` と `dropped` は、中身が違うので同じ名前を使わない
- `parts` の 1 件は、`all` の時に `all` と部品の数 `nodes` を、今は木に無い時に `shown`（`false`）を持つ。`droppedValues` の 1 件は、理由 `reason` を持つ。`code_changed`（コードが別の値を書くようになった）、`not_found`（同じ部品が見つからない）、`item_gone`（項目が一覧に無い）のどれかである（理由の形は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)）
- `tree` と `screenshot` の答えの、試した値の数は `triedValues` である（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)）。`styles` の `tried` は値なので、数には同じ名前を使わない
- 値を変える 2 つの命令は、入力の命令と同じに、次のフレームが落ち着くまで待ってから答える。続けて `screenshot` を撮ると、変えた後の画面が写る（作り手の選択）
- **費用:** 値を書く所の枝は `XylemUI.DevTools.IsSupported` で囲み、普通の NativeAOT の発行には残さない。道具を入れない開発中の実行に足されるのは、値を書くたびに static を 1 つ読むことだけで、割り当ては無い

比べたもの:

| | アプリが値を書いた時 | 変えられる値 | コードへの移し方 |
| --- | --- | --- | --- |
| Chrome（devtools-frontend 15245625 と[公式の手引き](https://developer.chrome.com/docs/devtools/changes)） | 読んでいない | CSS のすべて。`:hover` などは、[その状態を保って](https://developer.chrome.com/docs/devtools/css/reference)変えられる（`front_end/panels/elements/ElementStatePaneWidget.ts` 220 行目） | Changes の画面で差分をコピーする。Workspaces なら、ファイルに直に書く |
| Flutter 3.50.4 | 次の作り直しで、アプリの値に戻る（`widgets/basic.dart` 5494〜5505 行目） | 動いているアプリでは flex の値（`widgets/widget_inspector.dart` の 2385・2403・2421 行目の 3 つの関数） | エディターの画面が、コードの引数を書き換える（devtools 7dc4b4f3 の `property_editor_controller.dart` 145〜159 行目） |
| Avalonia 12.1.4 | つないだ元の次の値が、直に書いた値を上書きする（`PropertyStore/LocalValueBindingObserverBase.cs` 53〜63 行目）。道具のコードは公開のリポジトリに無く、読んでいない | [公式の手引き](https://docs.avaloniaui.net/tools/developer-tools/mcp)の `set-prop` でプロパティを、`pseudo-class` で状態を変える | 手引きに記述が無い |
| GPUI（zed v1.25.3） | 選んでいる部品では、描くたびに道具のスタイルで置き換える（`crates/gpui/src/elements/div.rs` 2217〜2232 行目）。別の部品を選ぶと消える（`crates/gpui/src/inspector.rs` 103〜114 行目） | `div` の普段のスタイル（同 `div.rs` 1857〜1870 行目） | 手で移す。コードの書き換えは今後の案（`crates/inspector_ui/README.md`） |

#### 画面

行 DT4。オーナーが 2026-12-26 に [Issue #2029](https://github.com/YUKIKEDA/XylemUI/issues/2029) で 2 巡の 15 件と、名前などの 5 件を決めた。

**道具の窓**

- 道具の画面は、もう 1 つの窓に出す。アプリの大きさと配置が変わらず、道具を描く時間がアプリの数字に混ざらない。GPUI は、アプリの窓の右側に出してアプリの幅を狭める（`crates/gpui/src/window.rs` 3678〜3684 行目）。Avalonia は別の窓である
- F12 で開き（[2 巡目の問い 10](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7991008783)）、もう一度押すと閉じる。キーは `OpenKey` で変えられる。アプリがそのキーに割り当てた動作より、道具が先に取る。道具の窓を閉じても、アプリは終わらない。アプリの最後の窓が閉じたら、道具の窓も閉じる
  - 開いている間は、アプリのどの窓で押しても、道具の窓で押しても閉じる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088320411)）
  - 押したキーも、離したキーも、アプリに渡さない（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8110967943)）。キーを押し続けた時の繰り返しでは、開閉しない。最初の 1 回だけ動く（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8111386768)）
- **開いた直後（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088321123)）:** アプリでフォーカスのあった部品を選ぶ。無ければ、F12 を押した窓を選ぶ
- **色（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088320747)）:** OS の設定（明るい、暗い、ハイコントラスト）に合わせる。アプリが自分のテーマを変えても、道具の色は変わらない
- **位置と大きさ（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088320046)）:** 閉じた時に覚え、アプリを起動し直しても同じ所に出す。覚えた所が今の画面の外なら、見える所に出す。利用者ごとのフォルダーに、小さなファイルを 1 つ書く。書くのは、道具の窓を閉じた時（アプリが終わって閉じる時も含む）だけである。最大化していたことも覚える（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)）。読めないファイルは無い物として扱い、書けなくても、道具もアプリも動き続ける（作り手の選択）
- **文言（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088434770)）:** 英語だけにする。端末の道具の出力と同じ言葉で読めるからである。窓の題は `XylemUI DevTools` である（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)）。開けない時や、部品が消えた時の理由の文も、英語で出す（例: `No editor is running. Copied <file:line>.`。[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8110967943)）
- 画面は、XylemUI の部品（Theme.Fluent）で作る。`XylemUI.DevTools` は `XylemUI.Theme.Fluent` を参照する。そのため、JIT で動かすアプリの出力フォルダーに、その dll が入る（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8110967943)）。テーマの包みは、アプリが自分のアセンブリに書いた `[assembly: WindowTheme]` だけで選ばれる（§13.2「根で置くもの」）ので、参照を足してもアプリの窓の見た目は変わらない。道具の窓は、アプリの包みを使わず、いつも `FluentRoot.Wrap` で包む
- **アプリの窓に数えない（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)）:** 道具の窓は、アプリの窓の一覧に入れない。`XylemApp.Windows` に出ず、`QuitMode` の「最後の窓」にも、アプリやセッションの終わりを聞く相手にも数えず、`XylemApp.OnAction` の受け手も働かない。根の Scope は、アプリの根の子にしない。アプリの根に置いた値が、道具に届かないようにするためである。ホットリロードの作り直しにも入れないので、アプリを作り直しても道具の画面は残る

**画面にある物**

4 つある: 木と検索、選んだ部品の値と作った場所、フレームのグラフ、描き直した理由の一覧。どれも「調べる層」と「外からの口」の命令と同じ数を出す。

- **木（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088220735)）:** 初めは、アプリのコードが作った部品だけを出す。ボタン 1 つで、XylemUI が中に作った部品も出す
  - 「アプリのコードが作った部品」は、行を持つ呼び出し（行 DT3 の interceptor が差し替える呼び出し）が返した部品である。中のノードも同じ行を持つので、行があるかでは分けられない。interceptor が、返した部品に印を付ける（作り手の選択）。窓の根とポップアップの根は、いつも出す
  - 隠したノードの下にアプリが作った部品がある時は、その部品を、出している一番近い先祖の下に置く
  - 作った行を入れていないビルド（Release や、道具を残した NativeAOT の発行）では、分けられないので、全部を出し、ボタンを使えなくする
- **窓が 2 つ以上ある時（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088222479)）:** 1 つの木に、開いている全部の窓を並べる。持ち主のある窓も並ぶ。フレームのグラフは、選んだ部品の窓の物である
- **木を新しくする時（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088321530)）:** アプリの木が変わったら、自動で新しくする。1 秒に 5 回までである。変わっていなければ何もしない。選んだ部品と、開いた枝は保つ。選んだ部品が消えたら、「選んだ部品の覚え方」で選び直し、見つからない間は、消えたことを出す
  - 木は、見えている行の分だけ部品を作る（§3.4）。値の欄も、同じ上限で新しくする（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)）。グラフも同じである（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）
- **検索:** `find_all` と同じ鍵（テスト ID か文字）で探す。Enter を押した時に探し、もう一度押すと次へ進む（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2033#issuecomment-8090206704)）。打っている間は、木の開き方と選択は変わらない。何番目の結果か（`1 of 3`）を欄の横に出し、無ければ `No part` と出す。最後の次は、最初へ戻る。隠している中の部品に当たった時は、中の部品も出す形に切り替えて選ぶ（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)）。フォーカスは欄に残るので、読み上げソフトには、結果と、見つけた部品の行の文字を知らせる（例: `1 of 3, Button "Save" #save`。[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)）
- **見た目（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2033#issuecomment-8090206369)）:** 左が木、右が選んだ部品の値で、幅は半分ずつである。窓は 1000×700 で開く。作った場所は `ファイル:行` のリンクにし、作ったメソッドの名前は、その下の行に薄い字で出す
  - 木の行は、種類、名前か文字、`#テスト ID` の順である（例: `Button "Save" #save`。[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)）。役の無い部品は、配置の種類（`Column`、`Row` など）で呼ぶ（導いた。上の「見た目」で見せた画像がこの形である）
  - 値の名前と順は、端末の `tree` と同じである（導いた。「どれも命令と同じ数を出す」から）。値が無い所は `?` と出し、左右の区画は 160 より狭くならない（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8110967943)）
- **作った場所を押した時（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088319210)）:** エディターで、その行を開く。環境変数（下の「名前」）があればそのプログラムを使い、無ければ、動いている Visual Studio、VS Code、Rider などを探す。見つからないか、開けなければ、場所（ファイルと行）をクリップボードに写し、そう出す。環境変数にするのは、使うエディターが、アプリではなく開発者ごとに違うからである
  - 探すのは、押した時だけである。動いているエディターが 2 つ以上あれば、Visual Studio、VS Code、VS Code Insiders、VSCodium、Cursor、Rider の順で使う。環境変数のプログラムが動かなければ、ほかは試さず、理由を出して場所を写す。行の渡し方を知らないプログラムには、ファイルだけを渡す。バッチファイル（`.cmd` と `.bat`）は動かさず、理由を出す（ここまで、[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)）。シェルは通さず、引数の一覧で渡す。パスの中の文字が、命令として読まれないようにするためである
- **値を試す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088222841)）:** 値の欄に打つと、`set_style` と同じ仕組みで、アプリの見た目が変わる。取り消しと、`style_changes` の一覧も画面に出す。行 DT6 で入れる。形は、下の「画面で値を試す」にある
- **描き直した理由（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088223192)）:** 画面の「記録」のボタンを押した時に始まり、もう一度押すと終わって、結果が出る。対象は、選んだ部品の窓である。端末や AI の記録が動いている間は、始められないことを出す（1 つのアプリで同時に動く記録は 1 つ、という行 DT3 の決まり）。5 分で止まることも、道具の窓を閉じたら止めて捨てることも、口の記録と同じである

**フレームのグラフの形（行 DT4c）**

道具の窓の中のグラフと、アプリの窓に重ねるグラフは、同じ棒を使う。出すのは、`frames` のまとめに入るフレームだけである（導いた。「どれも命令と同じ数を出す」から）。

- **棒（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）:** 1 フレームに 1 本で、2 つに積む。下がフレームの時間、上がその前の一番長いアプリの処理 1 つである。足した高さが「遅い」の印と同じ時間なので、棒が線を超える時と、印が付く時が一致する
  - 青がフレーム、灰色がアプリの処理、赤が遅いフレームである（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）。遅い棒も、下を濃い赤、上を薄い赤にして、どちらが長いかを見せる（作り手の選択）
- **縦の目盛り（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）:** 画面の更新間隔の 2 倍で固定する。1 枚だけ長いフレームが来ても、ほかの棒と線が動かないからである。超えた棒は上の端で切り、切った印を付ける。更新間隔の高さに線を 1 本引く。間隔が分からない時は 33.3 ms までとし、線は引かない（作り手の選択）
- **道具の窓のグラフ:** 下の端に幅いっぱいで、初めの高さは 160 である。境目をドラッグすると変わる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）。96 より低くはならない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8283752973)）
  - 残している 600 枚の全部を出し、見えきらない分は横にスクロールする（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）。右端に居る間は新しいフレームに付いていき、ほかの所に居る間は、見ている棒が動かない（作り手の選択）
  - 更新は 1 秒に 5 回までで、変わっていなければ 0 回である（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）
  - 棒を押すと、そのフレームを選び、流れを止めて `Pause` を入れる。下に、段ごとの時間、アプリの処理、GPU、割り当て、layout の回数を出す。`Pause` を切ると、今に戻る。止まるのは表示だけで、記録は続く（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）。別の窓の部品を選ぶと、止めていたのも終わる（作り手の選択）
  - 棒にポインタを乗せると、番号と時間を出す。←と→、Home、End で選び、Esc で選ぶのをやめる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8283752973)）
  - 支援技術には、名前 `Frames` のスライダーとして出し、値は `Frame 1234, 18.4 ms, slow` の形にする（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8283752973)）
  - ハイコントラストでは、システムの色だけを使い、遅い棒の下に印を付ける（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8283752973)）
- **重ねるグラフ:** 選んだ部品の窓の右上に、360×64 で出す。新しい 120 枚を、暗い半透明の地に描く。95 % の値と最大を文字で付ける（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）。色は、枠と同じに、どのテーマでも同じである（作り手の選択）
  - 窓が狭い時は、古いフレームから省く（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8283752973)）
  - ポップアップより手前に描く。文字は、棒の高さの値で、1 秒に 5 回まで新しくする（作り手の選択）
  - 出す時、消す時、別の窓へ移る時だけ、「道具」の印のフレームを 1 つ頼む。描いている途中のフレームの時間はまだ決まらないので、出るのは 1 つ前のフレームまでである（導いた。「自分ではフレームを頼まない」から）
- **文言（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8282807222)）:** 見出しは `Frames`、ボタンは `Pause`、フレームが無い時は `No frames yet` である。フレームの前のアプリの処理は `Before the frame` と出す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2299#issuecomment-8283752973)）

比べたもの:

| | Chrome（devtools-frontend 15245625 の `TimelineFlameChartDataProvider.ts`。記録した後に見る） | Flutter（DevTools 7dc4b4f3 の `flutter_frames_chart.dart` と、Flutter 737ba8f8） | Avalonia 12.1.4（重ねるグラフだけ） |
| --- | --- | --- | --- |
| 棒 | 1 フレームに箱 1 つ（954〜983 行目） | UI とラスターの 2 本（535〜595 行目） | 折れ線（`FrameTimeGraph.cs` 112〜133 行目） |
| 数 | 記録した分 | 道具の側は全部を横スクロール（313〜317 行目）。重ねる側は 120（`stopwatch_dl.cc` 18 行目） | 360（`CompositionTargetOverlays.cs` 65 行目） |
| 縦 | 時間は箱の幅 | 更新間隔の 2 倍で切る（225〜231 行目）。重ねる側は 3 倍（`stopwatch_dl.cc` 33〜36 行目） | 一番長い物に合わせる（`FrameTimeGraph.cs` 97 行目） |
| 止める | 読んでいない | Pause と Resume（416〜431 行目） | 読んだ所には無い |
| 重ねる場所 | ブラウザーが描く（`OverlayModel.ts` 263・264 行目） | 上の端に幅いっぱい（`app.dart` 1745 行目） | 右上に 360×64（`CompositionTargetOverlays.cs` 156・157 行目） |

**描き直した理由の一覧の形（行 DT4d）**

中身は `invalidations` の結果と同じで、並びも同じである（導いた。「どれも命令と同じ数を出す」から）。

- **置き場所（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8285150432)）:** 右半分の `Values`、`Changes` の横の、3 つ目の切り替え `Redraws` である。記録のボタンは、その切り替えの一番上に置く（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2330#issuecomment-8287725080)）
- **記録の対象:** 始めた時に選んでいた部品の窓である。記録の間に別の窓の部品を選んでも、変わらない（導いた。「対象は、選んだ部品の窓」から）。結果の上に、窓の名前、記録した秒、変化の数を出す（例: `Window "Main": 12.3 s, 340 changes`。[決定](https://github.com/YUKIKEDA/XylemUI/issues/2330#issuecomment-8287725080)）
- **記録の間（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8285150432)）:** 経った秒と変化の数だけを出し、一覧は出さない。例は `Recording… 12 s, 340 changes` である（文の形は記録中の絵で[決定](https://github.com/YUKIKEDA/XylemUI/issues/2330#issuecomment-8287725080)）。秒は 1 秒ごとに新しくする（作り手の選択）
- **1 件の形（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8285150432)）:** 2 行と、部品の例を 3 つまで並べる
  - 1 行目は、`ファイル:行` のリンクと、書いたメソッドの名前である。アプリの行の無い変化は、`From XylemUI: animation` のように、何がしたかを出す（作り手の選択）
  - 2 行目は、書いた回数、部品の数、フレームの数、種類ごとの変化の数である。例は `12 writes, 30 parts, 8 frames: layout 20, paint 10` である（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2330#issuecomment-8287725080)）
- **押した時（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8285150432)）:** 場所を押すと、木の「作った場所」と同じ決まりでエディターを開く。開けない時の知らせは、この切り替えの中に出す（作り手の選択）。部品の例を押すと、木でその部品を選ぶ。今は無い部品には `not shown now` と出し、押せなくする
- **残す長さ（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8285150432)）:** 結果は、次の記録を始めるまで残す。消すボタンは置かない。道具の窓を閉じると捨てる
- **文言（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8285150432)）:** 端末や AI の記録が動いている時は `A recording from the terminal or an agent is running`、5 分で止まった時は `Stopped after 5 minutes`、古い変化を捨てた時は `Dropped 120 older changes`、1 件も無い時は `No part was drawn again` である
- **読み上げ:** 記録を終えた時に、`Recorded 12 lines of code, 340 changes` を 1 度知らせる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2330#issuecomment-8287725080)）
- **キー:** 記録を始めるキーは付けない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2330#issuecomment-8287725080)）。アプリのキーとぶつからないからである

比べたもの:

| | Flutter DevTools（9636171a の `rebuild_stats.dart`） | React DevTools（599f5cd0 の `Profiler/`） | Avalonia（11.3.0） |
| --- | --- | --- | --- |
| 始めと終わり | 数える切り替え 1 つ（126 行目） | 1 つのボタン、`Start profiling` と `Stop profiling`、Ctrl+E（`RecordToggle.js` 36 行目） | 理由の一覧は無い。描き直した四角を重ねる切り替え（`MainViewModel.cs` 118〜121 行目） |
| 記録の間 | 表が変わり続ける | 「記録中」の画面だけ（`Profiler.js` 127・128 行目） | — |
| 1 件 | 部品、回数、`file:line` の 1 行（80〜90 行目）。回数の多い順（186 行目） | 部品ごとの「Why did this render?」（`WhatChanged.js` 59〜142 行目） | — |
| 押した時 | エディターで開く（230 行目） | 読んでいない | — |
| 消す | Clear（118 行目） | Clear。記録中は押せない（`ClearProfilingDataButton.js` 32〜34 行目） | — |

**画面で値を試す（行 DT6）**

試した値の仕組みは、上の「動いているアプリの値を変えて試す」（行 DT5）のままである。端末や AI が変えた値も、画面で変えた値も、同じ 1 つの一覧に入る。

- **値を書く所（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8111007970)）:** 選んだ部品の値の上に「Style」の組を置く。1 行に 1 つの値を、コードに書く名前（`Padding`、`Background` など）と欄で出す。名前と順は、命令の `styles` と同じである。欄には、試した値があればそれを、無ければアプリの値を出す。アプリが値を書いていなければ空にする。下の「Values」は、今までどおり見るだけである
  - 試した値がある行は、名前を濃い字で出す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2166#issuecomment-8112999669)）
- **効く時（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8111007970)）:** 打つたびに効く。Esc で、打つ前に戻る。打つ前に別の値を試していれば、その値に戻る。読めない間は、最後の正しい値のままにして、欄の下に理由を出す。理由の文は `set_style` の誤りと同じである
  - 読めない文字を残して欄を離れると、その文字を消し、効いている値を出す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2166#issuecomment-8111562796)）。Enter を押すか、欄を離れると、その値に決まり、その後の Esc では戻らない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2166#issuecomment-8112999669)）
  - 欄を空にすると、試した値を外し、アプリの値で描く（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2166#issuecomment-8111562796)）
- **状態（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8111007970)）:** `Normal`、`Hovered`、`Pressed` の切り替え 1 つで、どの見た目の値を出すかを選ぶ。値を試すと、その部品を、その状態の見た目に見せ続ける（DT5 の「状態ごとの見た目」）
- **同じ行の部品すべてに効かせる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2166#issuecomment-8111562796)）:** チェックボックス「All parts of this line」を入れてから打つと、命令の `all` と同じに効く。別の部品を選ぶと切れる。入れたままだと、次の部品で、見えない所まで変えてしまうからである。作った行が分からない部品では使えない（作り手の選択）
- **変えた値の一覧（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8111007970)）:** 右半分の上で「Values」と「Changes (3)」を切り替える。数は、試している値の数である。0 の時は数を出さない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2166#issuecomment-8112999669)）
  - 中身と順は `style_changes` と同じで、部品の行の下に、値を `Padding  4 → 16` の形で並べる。1 件ずつ、または全部を元に戻せる。1 件か全部を、コードとしてコピーできる。全部のコピーでは、部品ごとに、作った `ファイル:行` をコメントで付ける
  - 部品の行を押すと、木でその部品を選ぶ。今は木に無い部品は選べず、`not shown now` と出す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2166#issuecomment-8112999669)）
  - 道具が自分で外した値も、理由を付けて下に出す。「Undo all」で消える。命令の `unset_style` を条件なしで頼んだ時と同じである
- 道具の窓を閉じても、試した値は残る。アプリが終わるまで残すという DT5 の決定から導いた

比べたもの:

| | Chrome（devtools-frontend 15245625） | Avalonia 11.3.0 |
| --- | --- | --- |
| 効く時 | 打つたび。Enter か Tab で決まり、Esc で戻る（`StylePropertyTreeElement.ts` 3680〜3830 行目） | Enter か、欄を離れた時。Esc で戻る（`CommitTextBox.cs`） |
| 変えた値の一覧 | 別の画面にある（`ChangesView.ts`） | 読んだ所には無い |

**アプリの窓に重ねる物**

- 選んだ部品の枠と、フレームのグラフの 2 つ。アプリの表示リストの一番後に描く。ポインタは受けない。グラフは、アプリがフレームを描く時だけ書き直し、自分ではフレームを頼まない（頼むと、止まっているアプリが動き続ける）
  - 重ねる物は、自分の表示リストを持つ。アプリの表示リストには足さず、作り直しも頼まない。部品がポップアップの中なら、そのポップアップの表示リストの後に描く（作り手の選択）
  - 枠は、選ぶ物を変えた時と、消す時に、フレームを 1 つ頼む。そのフレームは、`screenshot` のフレームと同じに、印を付けてまとめに入れない（作り手の選択）。スクロールやアニメーションで部品が動いた時は、アプリが描くそのフレームで付いていく
- **枠（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088221735)）:** 外の余白（`Margin`）、内の余白（`Padding`）、中身を、薄い色で塗り分ける。部品の変換（回転や拡大）に付いていく。スクロールの箱に切られた所も、切らずに出す（作り手の選択）
  - 一部が隠れた部品にも出し、見えない部品と大きさ 0 の部品には出さない。色はどのテーマでも同じである（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）。窓とポップアップの根は、全体を覆うので、選んでも枠を出さない（作り手の選択）
  - 枠線（`Border`）の所は塗らず、アプリの線が見えるままにする。`auto` の余白は、決まった幅が無いので塗らない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8112605015)）
  - `screenshot` の絵には、枠も名前も入れない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）。絵を取るフレームは、重ねる物なしで 1 度描いて読み、画面へは重ねた物をもう 1 度描いて出す
- **グラフ（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088222136)）:** 初めは出さない。道具の窓のボタンで出し入れする。道具の窓の中のグラフは、いつもある。道具の窓を閉じると、枠もグラフも消える

**画面で選ぶ**

- この間は、ポインタの下の部品に枠を出し、押すと選ぶ。枠のそばに、部品の名前と大きさを出す（例: `Button "Save" 96×32`。[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）
- 選ぶのは、左ボタン、タッチ、ペンである。この間、クリックもホイールもアプリに届かず、マウスの形は矢印のままである。キーは、終わらせる物のほかはアプリに届く（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）。始めた時にアプリで続いていた押下は、取り消す（作り手の選択）
- 道具の窓のボタンか、アプリの窓での Ctrl+Shift+C で始まる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088221387)）。このキーは、道具の窓でも効く（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）。キーが効くのは、道具の窓が開いている間だけで、アプリが同じキーに付けた動作より先に取る。閉じている間は、アプリの動作が働く
- 1 つ選ぶと終わる。Alt を押しながら選ぶと続く（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088221052)）。Esc、同じキー、同じボタンで、選ばずに終わり、前の枠に戻る（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）
- 選んだ後は、道具の窓を前に出すだけで、フォーカスはアプリに残す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）。フォーカスを移すと、選んだ部品のあるメニューが閉じるからである。Alt で続ける間は、道具の窓を動かさない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）
- 選べるのは、見えている部品である（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）。クリックの当たり判定（§7）は使わない。押せない文字や箱はそれに入らないので、後ろの物が選ばれるからである。フレームが描いた全部のノードの領域を、別の表示リストに書いて探す。ダイアログの後ろの部品と、アプリが描いたタイトルバーの部品も選べる
  - その点で何かを描いているノードのうち一番手前の物を探し、その中で一番深いノードから、木に出している一番近い先祖を選ぶ。中の部品を出していれば、中の部品を選ぶ（作り手の選択）
  - 選んだ押下の、離した時の入力も、アプリに渡さない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8112605015)）
- **開いた物を閉じない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088319631)）:** 道具の窓に切り替えを置く。入れている間は、窓が前でなくなっても、外を押しても、メニューなどのポップアップを閉じない（§7.3「閉じ方」）。項目を選んだ時、Esc、アプリのコードが閉じる時は、普段のとおりに閉じる。切るか、道具の窓を閉じると、普段の決まりに戻る
  - ツールチップにも効く。道具の窓を開くたびに、切から始まる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8096932858)）
  - 切った時に開いている物は、その場では閉じず、次に普段のきっかけが来た時に閉じる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2115#issuecomment-8112605015)）

**アプリの数字に混ぜない**

- 道具の窓も、アプリと同じ UI スレッドで動く。道具の窓への入力、道具の窓のフレーム、木を読む仕事は、`UiWork` の単位にしない（「フレームの外で画面を止めた時間」の、道具の命令と同じ扱い）。ただし、その間はアプリのフレームを始められないので、道具を開くと、アプリのフレームの始まりは遅れることがある。木とグラフの更新に上限を付けるのは、このためでもある
- **費用:** Core に足す枝は、キーを受ける所、ポインタを受ける所、ポップアップを閉じる所、重ねる物を描く所の 4 つで、どれも `XylemUI.DevTools.IsSupported` で囲む。普通の発行には残らず、道具を入れない開発中の実行に足されるのは、null の確かめだけである

比べたもの（Avalonia は 11.3.0 の `src/Avalonia.Diagnostics/Diagnostics/`。12.1.4 の公開のリポジトリには、道具のコードが無い）:

| | Chrome（devtools-frontend 15245625） | Flutter（DevTools 7dc4b4f3 と Flutter 737ba8f8） | Avalonia 11.3.0 |
| --- | --- | --- | --- |
| 木に初めに出す物 | ブラウザーが作った中身は隠す（`front_end/ui/settings/ElementsSettings.ts` 7〜12 行目） | アプリの外で作られた部品は隠し、ボタンで出す（`inspector_controller.dart` 268 行目、`inspector_controls.dart` 114〜133 行目） | 論理の木と見た目の木を、別のタブに出す（`Views/MainView.xaml` 268・269 行目） |
| 画面で選ぶ | 1 つで終わり、Alt の時は続く（`InspectElementModeController.ts` 134〜138 行目）。Ctrl+Shift+C（`elements-meta.ts` 521 行目） | 選んでも終わらない（`widget_inspector.dart` 3050〜3061 行目） | Ctrl+Shift を押している間に、ポインタの下の部品を選ぶ（`HotKeyConfiguration.cs` 20 行目） |
| 枠 | 読んでいない | 読んでいない | 外の余白、内の余白、中身を 3 色で塗る（`Controls/ControlHighlightAdorner.cs` 20〜25 行目） |
| 重ねるグラフ | FPS の表示は、初めは切れている（`front_end/core/sdk/SDKSettings.ts` 140〜145 行目） | ボタンで出す（`service_extensions.dart` 267〜276 行目） | メニューで選んで出す（`Views/MainView.xaml` 77〜109 行目） |
| 窓が 2 つ以上ある時 | 読んでいない | 読んでいない | 全部の窓を木に並べ、道具の窓は除く（`ViewModels/VisualTreeNode.cs` 191〜201 行目） |
| 木を新しくする時 | 読んでいない | 1 秒に 5 回まで（`inspector_controller.dart` 222 行目）。画面の移動の後の自動の更新は、初めは切れている（`_inspector_preferences.dart` 91〜98 行目） | 読んでいない |
| 作った場所を押した時 | 読んでいない | 選んだ部品のファイルと行を、エディターの拡張に知らせる（`widget_inspector.dart` 1640〜1653 行目） | 読んでいない |
| 開いた物を閉じない | 読んでいない | 読んでいない | Ctrl+Alt+F（`HotKeyConfiguration.cs` 25 行目） |
| 色 | 初めはシステムに合わせる（`front_end/ui/settings/MainSettings.ts` 7〜12 行目） | 初めは暗い（`devtools_app_shared/lib/src/ui/theme/theme.dart` 15 行目） | 設定で選べる（`DevToolsOptions.cs` 49 行目） |

エディターの探し方は、launch-editor（a9827c9b）が、設定、環境変数、動いているエディターの順に探す（`packages/launch-editor/guess.ts` 61〜115 行目）。

**名前**

どれも、使う開発者から見える名前である。5 つのボタンの名前は、押すと何が起きるかを言う（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088445753)）。

| 物 | 名前 |
| --- | --- |
| エディターの設定（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088433835)） | 環境変数 `XYLEMUI_DEVTOOLS_EDITOR`。相手のアプリを選ぶ `XYLEMUI_DEVTOOLS_APP` とつづりがそろい、開発者ごとに決められる |
| 位置と大きさを覚える単位（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088434153)） | すべてのアプリで 1 つ。新しいアプリでも、いつもの所に開く |
| そのファイル（この PC の中だけに置くことは[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8094556016)。フォルダーとファイルの名前も[決定](https://github.com/YUKIKEDA/XylemUI/pull/2089#issuecomment-8110967943)） | `%LOCALAPPDATA%\XylemUI\DevTools\window.json`。書いた PC の画面に合わせた値なので、PC の間で写されない LocalAppData に置く |
| 公開の設定（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088434455)） | `DevToolsOptions` に足すのは `OpenKey` だけ。「画面で選ぶ」のキーは、アプリから変えられない |
| 中の部品も出すボタン | `Show library parts` |
| 画面で選ぶボタン | `Select in app` |
| 開いた物を閉じない切り替え | `Keep popups open` |
| アプリに重ねるグラフのボタン | `Graph over app` |
| 描き直した理由の記録のボタン | `Record redraws`。動いている間は `Stop`（作り手の選択） |

**実装の分け方**

行 DT4 を 4 つの行に分ける（`docs/roadmap.md`）。

| 行 | 入れる物 | 前に要る行 |
| --- | --- | --- |
| DT4a | `OpenKey` と F12、道具の窓、全部の窓の木と検索、選んだ部品の値と作った場所 | DT3 |
| DT4b | 枠、画面で選ぶ、開いた物を閉じない | DT4a |
| DT4c | フレームのグラフ（道具の窓の中と、アプリの窓に重ねる物） | DT4b（重ねる物を描く所） |
| DT4d | 描き直した理由の記録と一覧 | DT4a |

#### 実装の順（PR と行）

| 行 | アプリの作者ができるようになること | 前に要る行 |
| --- | --- | --- |
| DT1 | 端末と AI から、木を見て、探して、押して、打って、画面を撮る | — |
| DT2 | 直前のフレームの時間と割り当てを見て、どの部品と段が遅いかを調べる | DT1 |
| DT3 | 描き直した理由を、書き換えたコードの行まで見て、部品を作った行を知る | DT1 |
| DT4 | F12 で画面を開き、同じ物を目で見て選ぶ | DT1〜DT3、MW1 |
| DT5 | 動いているアプリの値を変えて試し、変えた値の一覧をコードに移す（Issue #1744） | DT1、DT3（作った行） |
| DT6 | 道具の画面の値の欄から値を試し、変えた値の一覧を画面で見る | DT4a、DT5 |

#### 測ること

合格の線は作り手の選択である。

| PR | 測ること | 合格 |
| --- | --- | --- |
| DT1 | 普通の NativeAOT の発行の大きさを、この PR の前と比べる。ILC の map に `XylemUI.DevTools` の型と、調べる層のコードが無いこと | 差は 4 KiB まで。map に 0 件 |
| DT1 | `XylemUIDevToolsSupport` を true にした発行の大きさの差 | 数を書く |
| DT1・DT2・DT3 | 道具を入れない開発中の実行の、1 フレームの時間と割り当て（`XylemUI.E2E` の `frames`、前と後） | 時間の差は測る誤差の中、割り当て 0 |
| DT2 | 道具を入れて何も頼まない時の、1 フレームの時間と割り当て | 1 フレームに 5 µs まで、割り当て 0 |
| DT2 | 道具を入れて何も頼まない時の、入口の呼び出し 1 回に足される時間 | 1 つに 1 µs まで、割り当て 0 |
| DT2 | 普通の NativeAOT の発行の大きさを、この PR の前と比べる。ILC の map に、記録のコードが無いこと | 差は 4 KiB まで。map に 0 件 |
| DT2 | ノードごとの時間を頼んだ時の、10,000 個の場面の 1 フレームの時間 | 数を書く |
| DT3 | 10,000 個のノードを作る時間と、場所の表のメモリ。記録ありと無し | 上の「部品と、作ったコードの行」の線 |
| DT3 | 理由の記録の間の、`Signal.Set` 1 回の時間 | 数を書く |
| DT4b・DT4c | 枠とグラフを出した時の、「道具」の段の時間と、ほかの段の時間の差 | ほかの段の差は測る誤差の中 |
| DT4a〜DT4d | 道具を入れない開発中の実行と、道具を入れて窓を開かない実行の、1 フレームの時間と割り当て（前と後） | 時間の差は測る誤差の中、割り当て 0 |
| DT4a〜DT4d | 普通の NativeAOT の発行の大きさを、この PR の前と比べる。Fluent を使うアプリと使わないアプリで、ILC の map に、画面のコードと、画面のためだけに入る Theme.Fluent の型が無いこと | 差は 4 KiB まで。map に 0 件 |
| DT4a | 10,000 個の部品の木を、道具の窓が 1 回新しくする時間 | 数を書く |
| DT5 | 道具を残した発行で、道具が動いていない時の、1,000 個のボタンのテーマの切り替え（`theme-follow`。部品の見た目を書き直す）と、1 フレームの時間と割り当て（`card-hover`）（前と後）。普通の発行には、足した枝が無い | 時間の差は測る誤差の中、割り当て 0 |
| DT5 | 普通の NativeAOT の発行の大きさを、この PR の前と比べる。ILC の map に、試した値のコードが無いこと | 差は 4 KiB まで。map に 0 件 |

#### テスト（文ごと）

- **入れ方（DT1）:** `Enable` の 2 回目と、`Run` の後の呼び出しが例外になる。`AllowConnections` が false なら口が無い。スイッチが false の発行の exe を動かし、`Enable` を呼んでも口が開かない。JIT の発行でも同じ
- **口（DT1）:** 自分の利用者でつながる。知らない命令、壊れた JSON、1 MiB を超える行に、誤りが返り、アプリは動き続ける。ほかの機械の名前を返す偽の口で、閉じることを確かめる。つないだまま相手が落ちても、アプリは動き続け、次の相手がつながる。落ちたアプリの口は `apps` に出ない。別の利用者を断ることは、CI で 2 人目の利用者を作れるかを DT1 で確かめ、作れなければ、Windows では口の持ち主、許可の一覧、整合性レベルの印を、ほかの OS では `CurrentUserOnly` の印を確かめる。Windows では、低い整合性レベルのプログラムを断ることも確かめる
- **命令（DT1）:** 1 つの木に、`XylemUI.Testing` の口と道具の命令を並べて当て、同じ結果になる（`find`・`find_all`・`find_by_role`・`click`・`press`・`type`）。モーダルの後ろのボタンは `click` で押せない。重なった物がある時の `click` は、押さずにその物を答える。`click` の後の `find` が新しい木を見る。フレームの途中に命令が走らない
- **端末（DT1）:** 副命令ごとに、文字と `--json` の出力、終わりの番号（0〜3 のそれぞれ）を確かめる。アプリが 0、1、2 つの時と、同じ名前が 2 つの時に、相手の決まり方を確かめる。環境変数と `--app` の両方がある時は `--app` が勝つ。消えたノードの番号は 1 で終わる。`mcp` の答えが `--json` と同じ中身になる
- **フレーム（DT2）:** 段の時間の和が、フレームの時間を超えない。600 を超えると古い物から消える。動くフレーム 1,000 回で、道具を入れても割り当てが 0 バイト。GPU の時間が無いフレームは「無し」と出る。頼みを終えると、記録が止まる。30 ms かかるクリックの処理が、次のフレームの「外」に種類付きで出て、60 Hz では「遅い」になる。フレームを頼まない 30 ms の仕事も、長い処理の一覧に出る。小さい仕事が合計で更新間隔を超えても、1 つずつが短ければ「遅い」にならない。処理の中で走ったフレームの時間は、外の時間に入らない。道具の `tree` と `find` を 30 ms かかる木で呼んでも、外の処理に出ない。道具の `click` が走らせた 30 ms の handler は `pointer` で出る。`screenshot` のフレームは、まとめに入らない。UIA の操作、OS からの drop、窓を閉じる時の callback が、それぞれの種類で出る。`DoDragDrop` を待つ時間は出ず、その間の drop の handler は出る。Windows の `UnmanagedCallersOnly` の関数は、単位を開くか、開かない物の一覧にあるかのどちらかで、どちらでもない関数があるとテストが落ちる。更新間隔が 6.9 ms の画面では、10 ms のフレームに印が付き、60 Hz では付かない。間隔を知らない時は印が無い。既定の答えは 5 枚まで、`--last 3` は 3 枚、`--top 1` は 1 個を出す。自分だけの時間に、子の時間が入らない
- **理由（DT3）:** `Set` の行が出る。Computed を 1 つ挟んでも、batch の中の 2 つの `Set` でも出る。アニメーションとスクロールは種類が出る。4,096 件を超えると捨てた数が出る。頼まない間はスタックを取らない（取った回数が 0）
- **場所（DT3）:** 部品を作った行が出る。アプリの関数を 1 つ挟んだ時は、その関数の中の行が出る。XylemUI の関数をそのまま渡した時は、行が無い。発行用のビルドと Release のビルドでは、生成器に行を頼まない。生成器は、引数のどの形の関数も差し替え、変えていないメソッドの関数の名前を変えない。消したノードの番号を別のノードが使っても、前の場所が出ない。作り直した木で、同じ部品を選び直せる
- **画面、窓（DT4a）:** F12 で開いて閉じる。変えたキーで開き、null ならキーでは開かない。アプリが F12 に付けた動作は働かず、離したキーも届かない。押し続けても 1 回だけ開く。道具の窓のノードが、木、検索、フレームの数に入らない。道具の窓が `XylemApp.Windows` に出ず、最後のアプリの窓を閉じると、道具の窓が開いていてもアプリが終わる。明示の `QuitMode` では、道具の窓だけが閉じてアプリは続く。`XylemApp.OnAction` の受け手が、道具の窓のキーで働かない。アプリのテーマを変えても道具の色は変わらず、OS の設定を変えると変わる。窓を別の所へ動かして閉じると、次は同じ所に開き、画面の外の値なら見える所に開く。壊れたファイルと書けないフォルダーでも開く。ホットリロードの後も道具の窓が残る
- **画面、木（DT4a）:** Fluent のボタンを含む木で、初めはボタンが 1 行で出て、切り替えると中のノードが出る。隠したノードの下の、アプリの部品が出る。1 つの行が自分を呼ぶ関数で入れ子になっても、全部の部品が出る。行の無いビルドでは全部が出る。窓を 2 つ開くと両方が並び、閉じた窓は消える。木を 1 秒に何回変えても、新しくするのは 5 回までで、変わらなければ 0 回である。検索の結果が `find_all` と同じで、中の部品に当たると、中も出る。値の欄が、`tree` に番号を付けて頼んだ答えと同じ
- **画面、作った場所（DT4a）:** 環境変数のプログラムに、ファイルと行が渡る。空白と `&` を含むパスが、1 つの引数のまま届く。無い時は、動いているエディターを使い、どれも無ければクリップボードに入る。プログラムの起動は、テスト用の口に差し替えて確かめる
- **画面、重ねる物（DT4b、グラフは DT4c）:** 枠とグラフがポインタを受けない。枠の 3 色の箱が、`Margin` と `Padding` の値と合い、回した部品にも合う（golden）。スクロールすると、同じフレームで付いていく。枠を出しても、アプリの表示リストは作り直されない。グラフは初めは出ず、ボタンで出る。止まっているアプリで、グラフを出したままフレームの数が増えない。枠のためのフレームが、まとめに入らない。道具の窓を閉じると両方が消える
- **画面、選ぶ（DT4b）:** 押した部品が、押せない文字でも選ばれ、アプリのクリックも、押下と離した知らせも、ホイールも届かない。ダイアログの後ろの部品も選べる。道具の窓は前に出るが、アプリの窓が前面のままである。1 つで終わり、Alt では続く。Esc では選ばずに終わる。Ctrl+Shift+C は、道具の窓が開いている間だけ効き、閉じるとアプリの動作が働く。メニューの項目も選べる。「開いた物を閉じない」を入れると、窓が前でなくなっても、外を押してもメニューが残り、Esc では閉じ、切ると普段に戻る
- **画面、数字と理由（グラフは DT4c、理由は DT4d）:** グラフの数が `frames` と同じで、選んだ部品の窓の物に変わる。道具の窓への 30 ms かかる入力が、アプリの「外」に出ない。「記録」を押すまでスタックを取らず、押して止めると、`invalidations` と同じ結果が出る。端末の記録の間は始められない。5 分で止まる。道具の窓を閉じると止まる
- **画面で値を試す（DT6）:** 値の欄に打つと、`set_style` と同じ画素になり、一覧が `style_changes` と同じになる。合わない値では、理由が出て、アプリは変わらない。取り消すと元に戻る。1 文字打つごとに値が変わる。Esc で、1 つの部品の値も `all` の値も、打つ前に戻る。欄を離れると、読めない文字が消える。欄を空にするとアプリの値になる。`Hovered` を選んで打った色が、ポインタを乗せていない部品に出る。別の部品を選ぶと `all` が切れ、作った行の無い部品では使えない。一覧から 1 件と全部を戻し、コピーし、部品を選べる。外れた値の理由が出る。道具の窓を閉じて開いても、値が残る
- **値を試す（DT5）:** 表の名前ごとに、値を変え、同じ値をコードに書いた時と、箱も、描画が読むノードの値も同じになり、取り消すと元に戻る。試した後にアプリが Signal で同じ値を書いても画面は変わらず、取り消すとアプリの新しい値になる。`Padding` を試した後に、アプリが `Margin` だけを書いても、試した `Padding` がアプリの値にならない。範囲の外の値は書かずに断る
- **値を試す、作り直し（DT5）:** 2 つの値を試し、1 つをコードに書いてホットリロードすると、その 1 つだけが外れる。上に行を足しただけでは外れない。`Show` を閉じて開くと、付け直される。`VirtualFor` の行をスクロールで消して戻すと、同じ項目の行だけに付け直される。項目を一覧から消すと外れ、`style_changes` に出る。`all` は、後から作った部品にも効く
- **値を試す、一覧（DT5）:** ファイルと行、アプリの値、試した値、貼れる形が出る。貼れる形をコンパイルして部品に書くと、同じ値になる。`tree` と `screenshot` の答えに、試した値の数が出る。口を閉じても残る。`state` で見せている間、handler は走らず、支援技術の状態は変わらない

---
