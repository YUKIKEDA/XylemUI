# 設計判断（却下した代替案）

現行仕様は [design.ja.md](./design.ja.md) のみを正とする。
ここには「今は採用していない案」と、それを捨てた理由だけを残す。MoonBit 版から引き継いだ判断と、C# 版で新たに決めた判断の両方を含む。

形式:

```text
Decision: 採用した契約
Reason: なぜそれか
Rejected: 捨てた案
```

---

## 言語 / ランタイム

Decision:
  C# / .NET 10。リリースは NativeAOT、開発時は JIT（デバッガ・Hot Reload）。
  フレームワーク本体は trim / AOT 警告ゼロ。定型コードは Source Generator で生成する。
  フレームワーク本体はカルチャ依存 API を使わず、アプリは InvariantGlobalization で動く。

Reason:
  NativeAOT なら .NET ランタイムのインストールを要求せず、同梱ランタイムも数MB規模で済む。
  JIT 開発と AOT リリースで挙動を揃えるには、リフレクション依存を最初から持たないのが一番安い。
  ICU を外せば Linux で libicu を要求しない。

Rejected:
  - MoonBit で書き続ける（GC 特性・FFI・ツールチェーンの不確実性が大きく、エコシステムも小さい）
  - フレームワーク依存（ランタイム同梱なし）の配布を既定にする
  - リフレクションベースのバインディング / シリアライザ
  - .NET の既存 UI スタック（WPF / WinForms / WinUI / MAUI / Avalonia）の上に載せる

---

## 外部依存

Decision:
  外部依存は「性能の最適化を手元に置けない」「単一バイナリの障壁」「AOT の障壁」のどれにも当たらなければ使ってよい（設計書 §0 の4条件）。
  性能上の理由が実測で出たときに自作へ置き換える。依存の型は公開 API に出さない。

Reason:
  依存を避けること自体には価値がない。避けたいのは最適化の自由・単一バイナリ・AOT を失うこと。
  公開 API に出さなければ、後から自作に置き換えても利用者に影響しない。

Rejected:
  - 外部依存を原則禁止し、すべて自作する（性能の制御は 3 つ目の条件が守るので、禁止しても得るものが無い。OpenType と Unicode の改定に追いつけず、正しさで比べる相手と並べなくなる。Flutter・Avalonia・GPUI も外部の整形とテキストの部品に依存する。D3 の Grill、Issue #441）
  - 条件を確かめずに依存を足す（AOT 警告や追加 DLL は後から外すのが難しい）

---

## ネイティブの DLL の C ランタイム（Issue #2204）

Decision（AccessKit の DLL は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2204#issuecomment-8114702037)。設計書 §9 と §4.4.1）:
  JIT のアプリの隣に置く DLL は、Visual C++ のランタイムを中に持ち、UCRT だけを Windows から使う。`accesskit.dll` は、同じ release の zip の静的ライブラリからリンクする。

Reason:
  Visual C++ のランタイムは Windows の部品ではなく、入れたばかりの Windows には無い。JIT の発行も配れる形（§12.6）なので、DLL も Windows の部品だけで動かす。.NET の NativeAOT も、exe をこの形でリンクする。SkiaSharp・HarfBuzzSharp・Avalonia の ANGLE の DLL も、このランタイムを読まない。

Rejected:
  - DLL を動的な CRT（`/MD`）で作る（S8a から Issue #2204 までの形）。`VCRUNTIME140.dll` の無い PC では、`harfbuzz.dll` を読み込めず、文字が出ない。S8a は、静的ライブラリを `/MT` にする理由（`LNK2038`）だけを確かめ、DLL を `/MD` にする理由は残していなかった
  - AccessKit の zip の DLL をそのまま使い、`vcruntime140.dll` をアプリの隣に置く。配るファイルが増え、Microsoft の再頒布の条件が付く
  - AccessKit の zip の DLL をそのまま使い、何も足さない。ランタイムの無い PC では、JIT のアプリが読み上げソフトとつながらない

---

## Reactive

Decision:
  スケジューラはトポロジカル Depth の昇順。再評価のたびに Depth を 0 から再構築する。Computed は lazy（Effect 実行前に pull）。
  依存元（`Sources`）は `ReactiveNodeId`（Signal と Computation）。
  Depth は実行順序のヒント。正しさは Version と pull。
  `MaxFlushIterations` は stabilization 回数の上限であり、循環検出ではない。超えたら debug・release とも診断用の例外を `ErrorReporting` に出どころ `Stabilization` で渡して flush を打ち切る（行 ER1 の前はハンドラ `ReactiveRuntime.UnhandledExceptionHandler`）。
  依存追跡はランタイム追跡。Signal の API は `Get()` / `Set()` のメソッド。
  依存辺は SolidJS 方式のスロット配列（両端に相手側の位置を持ち、末尾との入れ替えで O(1) 削除、配列は再利用）。
  再評価では前回と同じ順に同じ依存を読む間は辺を残し、食い違った位置から先だけ付け替える。
  `Set` は比較器で等しければ何もしない。強制通知の API は持たない。
  Effect の例外はハンドラ（行 ER1 から `ErrorReporting`）に渡して flush を続け、購読は止めない。Computed の例外は保持して `Get` で投げ直す。
  辺は相手のオブジェクトの参照と、読んだときの `Version` を持つ。dirty な Computation は依存を順に最新にし、`Version` が変わったときだけ再実行する。Computed は結果が等しければ `Version` を進めない（S6a）。
  Effect の queue は深さ別のバケット。安定しなかったときに残った Effect は次の flush に回す。
  Computed は Scope に持たせない。最後の読み手が外れたら上流の `Observers` から自分を外し、`Sources` と版は残す。読み手のいない `Get` は全体の版で先に確かめる（S9）。

Reason:
  グラフ全体のソートは 10 万 Signal 更新で破綻する。動的依存では Depth が増減する。
  Computed → Computed の辺を `SignalId` だけでは表せない。
  Source Generator は既存メソッド本体を書き換えられず、Svelte 方式のコンパイル時解析には使えない。本体を書き換える IL の書き換えは、Hot Reload（Roslyn の差分を元の IL に当てる）とずれ、比べた 3 つも依存をコンパイル時に解析しない。
  プロパティにするとデバッガのウォッチ・データヒントが getter を評価し、意図しない依存を登録する。
  読まれない Computed が Signal から参照され続けると、GC に回収されず、`Set` のたびに dirty にされる（Preact・Vue 3.5・MobX・Angular も外す）。

Rejected:
  - dependents 数の少ない順（被依存数と深さは無関係）
  - Depth 増加だけ伝播し、減少は放置
  - `PendingDependencies` カウンタ（increment/decrement の時点が閉じない）
  - Depth 減少を dependents 全体へトポロジカル伝播（再評価時の再構築で足りる）
  - Depth を正しさの根拠にする
  - 上限超過を「循環検出」と呼ぶ
  - 上限超過を debug で `Debug.Fail` にする（.NET ではデバッガが無いとプロセスが終わり、テストで確かめられない。アプリ側の循環であり不変条件違反ではない）
  - Computed を batch 終了時に一括 push 評価する
  - Source Generator / Interceptors によるコンパイル時の依存解析、IL の書き換え（Fody、Mono.Cecil）による依存解析（Hot Reload とずれる。Flutter・Avalonia・GPUI のどれも依存をコンパイル時に解析しない。誤りを見つける道具は Roslyn のアナライザーとして行 A1 で配る。D3 の Grill、Issue #441）
  - `signal.Value` プロパティ、`Signal<T>` → `T` の暗黙変換演算子
  - `INotifyPropertyChanged` / `DependencyProperty` 方式の変更通知
  - 「現在の computation」を `[ThreadStatic]` にする（Core は UI スレッド専用なので不要）
  - 依存辺を R3 の侵入型リスト（購読ノード自体が購読）で持つ（辺は再評価のたびに変わりうるので、ノードの確保かプールが要る。長く生きる購読向き）
  - 依存辺を `List` で持つ（削除が O(n)）
  - 再評価のたびに全購読を外して張り直す（定常状態でも辺の付け替えが毎回起きる）
  - 同じ値の `Set` でも通知する／強制通知の API を持つ
  - 辺を `ReactiveNodeId` で持ち、表を引いて相手を得る（Signal と Computation が class なので、参照を持てば表が要らない）
  - dirty になった Computation を、依存の `Version` を比べずに必ず再実行する（等しい結果の Computed の読み手まで再実行される）
  - Effect の queue を `PriorityQueue<Effect, uint>` にする（1,000 Effect の fan-out で 28.3 µs。バケットは 18.3 µs）
  - 安定しなかったときに残った Effect を queue から捨てる（`Queued` のまま捨てると、dirty の伝播が止まって二度と実行されない）
  - Effect の例外で購読を止める（Rx の OnError と同じ。一度の失敗で UI が更新されなくなる）
  - Computed の例外を握りつぶして前回の値を返す（壊れた値が静かに伝わる）
  - Computed を Scope に持たせる（Solid。Scope が生きている間、読まれない Computed も dirty にされる）
  - 依存の辺を弱参照で持つ（Angular の一部の解説。辺ごとに確保が要り、GC の負担が増える）
  - 読み手のいない Computed を `Get` のたびに計算し直す（MobX の既定。依存が変わっていなくても計算する）

---

## 未処理の例外（行 ER1）

Decision（行 ER1 の Grill の 1 巡目、2026-12-05 にオーナーが決定。Issue #1069 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7437730425 ）:
  フレームワークが捕まえて続ける例外は、1 つの口 `ErrorReporting` に、例外と出どころと持ち主の名前を持つ `ErrorReport` で渡す。既定のハンドラは標準エラーと Trace に書き、最初の 1 件は全文、2 件目からは 1 行にする。報告の後も続け、デバッガが付いている時だけ止める。投げた Effect が書いた値は戻さない。組み立てで投げた所には誤りのノードを置く（デバッガが付いていれば例外の文を出す赤い箱、そうでなければ場所を取らない `Hidden` のノード。`Show` と `For` もそろえる）。Debug と Release の違いは `Debugger.IsAttached` で決め、アプリが上書きできる。テストは報告を集め、`TakeExceptions()` で取らなければ失敗にする。同じ出どころの同じ場所（ノード、ノードの無い出どころでは Effect・受け手・登録）が投げた同じ型の例外は 1 回だけ報告する（鍵は出どころ + 場所 + 型）。不変条件の違反は捕まえない（設計書 §2.2.2「未処理の例外の行き先」）。名前と形（`ErrorReporting`・`ErrorReport`・`ExceptionSource`、`DebugMode` 1 つ、`UiDispatcher.Drain()`）は、実装の問い E1〜E10 でオーナーが決定（Issue #1069 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7438622558 ）。`ExceptionSource` の問い 1 の外の値（`Cleanup`・`Stabilization`・`Message`・`Dispatch`）、出どころごとの鍵と記録を消す時機、既定のハンドラの文、テストの失敗の形などの細部は、設計の提案で、オーナーの決定ではない（設計書 §2.2.2）。`Handler` に null を書くと `ArgumentNullException` を投げること、UI スレッドの外の例外を .NET の既定のままにすることは、実装の問い E11・E12 でオーナーが決定（Issue #1069 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7439111707 ）。標準エラーへ `ConsoleTraceListener` ではなくプラットフォームのホストの書き手で書くことは、実装の問い E13 でオーナーが決定（Issue #1069 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7440744586 ）。

Reason:
  行 ER1 の前は、口が 2 つあり、どちらも既定は Trace だけで、コンソールにもテストにも出なかった。行 B1 の実装の 5 つ目では、部品の Effect が Gap を書いた後に投げ、Padding と枠を書かないまま、どこにも知らせなかった。Flutter は 1 つの口でコンソールに書き、build の例外を `ErrorWidget` に置き換え、flutter_test は取らなかった例外でテストを失敗にする。

Rejected:
  - 口を 2 つのままにする（`ReactiveRuntime.UnhandledExceptionHandler` と `Win32MessageLoop.CallbackExceptionHandler`）（アプリが片方だけを替えると、もう片方の例外が見えない。Flutter の `FlutterError.onError` も、Avalonia 12.1.4 の `Dispatcher.UnhandledException`（`src/Avalonia.Base/Threading/Dispatcher.Exceptions.cs` 24 行目）も、口は 1 つ。行 ER1 の Grill の問い 1）
  - 既定のハンドラを Trace だけにする（Trace の既定のリスナーは OutputDebugString に書くだけで、コンソールにもテストにも出ない。Flutter の `dumpErrorToConsole` は、どのモードでもコンソールに書く（`packages/flutter/lib/src/foundation/assertions.dart` 1012〜1043 行目）。問い 2）
  - 既定で落とす（Avalonia の既定。ハンドラが無ければ捕まえない、`Dispatcher.Exceptions.cs` 66 行目。GPUI は確かめていない）（部品の Effect 1 つの例外で、アプリ全体が終わる。Flutter のアプリは build と layout の例外で落ちない。ここまでの §2.2.2・§2.4.1・§5.0・§7 の決まりとも食い違う。問い 2 と 3）
  - デバッガが無くても `Debugger.Break` か `Debug.Fail` で止める（止める相手がいない。デバッガの無い `Debugger.Break` が .NET 10 と NativeAOT でどう動くか（プロセスが終わるか、JIT デバッガの窓が出るか）は確かめていない。問い 3 は「デバッガが付いている時だけ止める」で、`DebugMode` に true を書いても、デバッガの無いプロセスは止めない）
  - 投げた Effect が書いた欄を前の値へ戻す（比べた先にこの形は無い。Solid v1.9.16 も、境界が無ければ投げ直すだけで戻さない、`packages/solid/src/reactive/signal.ts` 1763〜1776 行目。戻すには、例外の無い実行でも書き込みを記録することになり、フレームの経路の割り当てが増える。問い 4）
  - `Show` の中身の例外を呼び出し元へ投げ、`For` の投げた行を空の `Hidden` の行にする（V3a の形、PR #369）（`Show` の例外は、木を作っている外側まで届いて窓の中身ごと作れなくなる。空の行は失敗を画面から隠す。Flutter は投げた所を `ErrorWidget` に置き換える（`packages/flutter/lib/src/widgets/framework.dart` 5838・5857 行目）。問い 5）
  - 誤りを出す所を、アプリが置く境界（Solid の ErrorBoundary）だけにする（境界を置かないアプリでは、失敗が画面のどこにも出ない。境界はアプリが要るなら後から足せる。問い 5）
  - Debug と Release の違いを、アプリが `#if DEBUG` で設定する（設定しないアプリでは、デバッガを付けても赤い箱が出ない。アプリの構成をリフレクションで読むことは `aot.mdc` が許さない。問い 6）
  - テストでハンドラを手で差し替える（行 ER1 の前のテスト 16 個。Core.Tests 8、Desktop.Tests 1、Text.Tests 3、Platform.Windows.Tests 4）（差し替えないテストは例外を見逃す。行 B1 の実装の 5 つ目がそうだった。flutter_test は `takeException` で取らなかった例外でテストを失敗にする（`packages/flutter_test/lib/src/binding.dart` 1633・1774〜1794 行目）。問い 7）
  - 同じ例外を毎回報告する（フレームごとに投げるノードが、60 Hz で同じ全文を書き続け、ほかの報告が埋もれる。問い 8）
  - `InvariantViolationException` も捕まえて続ける（壊れた内部の状態のまま走り続ける。設計書 §0.1 のとおり止める。問い 9 で確かめた）
  - 口を `ReactiveRuntime.UnhandledExceptionHandler` のまま残し、型だけを `Action<ErrorReport>` にする（layout、描画、窓の手続きも渡すので、反応系の型の下では名前が中身と合わない。実装の問い E1）
  - 赤い箱と `Debugger.Break` を別々の切り替えにする（分ける要件が無い。Flutter も debug の 1 つの区別で ErrorWidget の中身を変える。問い E2）
  - 同じ例外の鍵に例外の型を入れない（違う型の例外は新しい情報なのに報告されなくなる。§2.4.1 の layout の決まりとも食い違う。問い E5）
  - Debug でない時の誤りのノードを 0×0 の箱にする（flex の中で gap を 1 つ取り、並びがずれる。問い E6 と E8）
  - 既定のハンドラを `Console.Error` で書き、`BannedSymbols.txt` に例外を足す（ホストの書き手で同じ所に書けるので、禁止の一覧を緩めずに済む。問い E7）
  - 既定のハンドラを `System.Diagnostics` の `ConsoleTraceListener`（`useErrorStream: true`）で標準エラーに書く（E7 で一度選んだ。`Console.Error` を開く道が Console と文字コードの表を持ち込み、Counter の NativeAOT の実行ファイルが約 57 KB 増えた。報告は例外の道でしか使わない。プラットフォームのホストが渡す書き手で書く。実装の問い E13、Issue #1069 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7440744586 ）
  - `UiDispatcher.Drain` の `Action<Exception>` の引数を残す（口が 1 つになり、引数は使われない。問い E10）
  - 誤りのノードを `For` と `Show` だけに置く（ポップアップの中身や窓の根の中身で投げると、扱いが所によって変わる。窓の根では窓の中身ごと作れなくなる。問い E3）
  - `Owner` をいつも null にし、例外のスタックだけに任せる（Effect や部品の名前は、スタックより早く投げた所を指す。`ScopeTracker` が見せる名前と同じなので、どこで投げたかを例外の外から辿れる。問い E4）
  - `ImageBlock` の部品（読み込み中や失敗の時の要素）も組み立てとして囲む（部品は Effect の中で作るので、投げれば出どころ `Effect` で報告される。囲むと、同じ例外の行き先が 2 つになる。問い E9）
  - `Handler` に書いた null を「報告を捨てる」の意味にする（Flutter の `FlutterError.onError` は null で誤りを捨てる。`FlutterError.reportError` は `onError?.call(details)` と呼ぶだけである（Flutter 3.38.0 の `packages/flutter/lib/src/foundation/assertions.dart` 1202〜1204 行目）。null を書いて報告が黙って消えるのは、行 ER1 が直した「例外が誰にも知らされずに消える」の再来になる。捨てたいアプリは `_ => { }` を書けば、捨てることがコードの上に見える。問い E11）
  - UI スレッドの外の例外（ほかのスレッド、`TaskScheduler.UnobservedTaskException`、`AppDomain.UnhandledException`）も、新しい行で `ErrorReporting` に渡す（Flutter は `PlatformDispatcher.onError` で非同期の誤りを集める（ファイルと行は確かめていない）。`AppDomain.UnhandledException` は受け取っても続けられず、`UnobservedTaskException` は GC の終了処理で上がるので時機が決まらず持ち主も分からない。続けられない例外を、続ける口に混ぜることになる。Avalonia 12.1.4 の口も、UI スレッドの `Dispatcher` の `Dispatcher.UnhandledException` である（`Dispatcher.Exceptions.cs` 24 行目）。問い E12）

---

## Invalidation / Layout

Decision:
  dirty な境界を `LayoutRequest` の worklist に載せ、局所 layout する。
  `SelfDirty.Layout || SubtreeDirty.Layout` ならそのノードの algorithm を実行する。
  LayoutPass は Signal を読まない。ネストした境界は Boundary barrier で内部へ潜らない。
  `MaxLayoutIterations` を超えたら、Reactive と同じく診断用の例外を `ErrorReporting` に出どころ `Stabilization` で渡して打ち切る。
  親は clean で `LayoutCacheKey` が等しい子の中へ入らない（Boundary barrier を兼ねる）。layout 中の Signal の `Get` / `Set` は不変条件違反。Computed の中の `Set` は例外（S6b）。
  `Auto` の幅は使える幅いっぱい、高さは内容。Block はマージンを相殺しない。Flex の shrink は係数 × 仮の大きさの比。
  Block / Flex の意味と既定値は CSS（Chrome の結果、Taffy と同じ）。入力は Taffy の `LayoutInput`。Taffy の XML テストを基準にし、計測のキャッシュの数は測って決める（L1 の Grill）。
  測るだけの実行は何も書かず、キャッシュを layout の実行と別に持つ。
  測るだけの実行は、dirty なノードでも計測のキャッシュを読む。dirty にする経路はどれもキャッシュを捨てるので、残っている項目はその pass で測ったものである（L15、Issue #1217）。
  根から辿れないノードは layout root を作らない。計測関数の例外は報告して続け、その要求は次の pass に回す。
  Binding は `NodeProperty<T>` 記述子（ChangeKind を持つ）経由で UiNode に書く。
  内容の幅（min と max）は Chromium の `ComputeMinMaxSizes` と同じく 1 回で求め、交差軸の大きさに依存しない限りノードに 1 つだけ持つ。計測関数は大きさとベースラインの関数と、内容の幅の関数に分ける（L4、Issue #97）。
  内容が変わったノードは、前回の入力で layout し直し、親が読んだもの（大きさ・計測・内容の幅・ベースライン）が変わったときだけ親へ伝える（L5、Issue #108）。
  絶対配置の基準はいつも親。表示しないノードは、アルゴリズムとは別のフラグ（L2、Issue #120）。
  min / max にも、幅と同じ長さの種類（内容の大きさ・`FitContent(長さ)`・`Stretch`）を書ける。期待値の無いものは、Taffy の gentest で Chrome から作る（L3、Issue #129）。
  flex の項目の基準の大きさは、前回の容器の実行の結果を、手順が読む容器の値と一緒に項目の計測のキャッシュに持ち、値が同じなら使う（L4、Issue #101）。

Reason:
  ルートから `SubtreeDirty` を降りる走査は、境界で伝播が止まると内側へ到達できない。
  子の intrinsic size 変化は親の flex/grid を解き直す必要がある。
  layout 中の Signal 読みは一方向フローを壊す。

Rejected:
  - ルート固定の単一走査
  - `SelfDirty` があるノードだけ algorithm を実行
  - `LastAvailableSpace` を layout root の制約源として無条件使用
  - 固定配列を `Clear()` する走査（pass 中の新規 dirty を消す）
  - 開発者が「信じて」の旗で Layout Boundary を立てる（WPF の形。誤った宣言で結果が狂う。手で置く境界は、中身を無いものとして測る CSS の containment として行 L11 で足す。D3 の Grill、Issue #441）
  - `NodeVersions.Layout` を「自身の再計算」と「子孫 rect 変化」の両方に使う
  - 同一ノードの enqueue を無視して MaterializationChanged を落とす
  - 親境界の再帰が子境界の隔離を突き抜ける
  - 実験の前に `LayoutCacheKey.DescendantLayout` の扱いを決める（比べた 4 つは子孫の版を持たない。鍵から外せるかを行 L12 で無作為のテストとミュータントで確かめ、同じならば外し、違えば大きさと位置に分ける。D3 の Grill、Issue #441）
  - WPF / Avalonia の Panel ごとの Measure/Arrange（並べ方がパネルごとに分かれ、内容に合わせる大きさの意味がパネルで違い、外の正解が無い。D4、Issue #104）
  - Flutter の箱の制約に切り替える（最初の layout と 1 か所の変更で最も速いが、Chrome の結果による検証を失い、内容に合わせる大きさを高くつく問い合わせに追い出す。D4、Issue #104）
  - CSS のサブセットに加えて、Flutter の `Row` / `Column` に当たる簡単な並べ方を選べるようにする（同じ見た目に 2 つの意味を持ち込む。`min-width: 0` で計算は減る。D4、Issue #104）
  - 制約ベース（Cassowary / Auto Layout）（1 万ノードの実測が無く、曖昧な制約の結果を予測しにくい。D4、Issue #104）
  - `LayoutRoots` のソートに毎回ラムダを渡す（キャッシュ済みの `Comparison<T>` を使う。`IComparer<T>` を `List<T>.Sort` に渡すと、ソートのたびにデリゲートを作る）
  - 計算された境界の資格が変わったときに親を dirty にして修復する（親が子を layout するたびに書き直されるので、古い値で止まらない）
  - `ParentLayoutChanged` の要求（親が子を直接 layout する）
  - 親の無いノードをすべて根と見なす（取り付ける前の `SetStyle` が根になり、pass が不変条件違反になる）
  - layout 中の例外で pass を止め、残りの要求を捨てる
  - キャッシュを1つにし、測る実行でもノードに書く（Flex の子が毎フレーム外れる。1 万ノードの1か所の変更で 1,605 µs、分けると 21.1 µs）
  - 高さの内容の keyword（min-content・max-content・fit-content）を、列のフレックスの主軸でだけ数え、ブロック・行の交差軸・絶対配置・グリッドでは初期値にする（Chrome は、どこでも箱を並べた時の中身の高さにする。高さ 30 の子を持つ height 10 の Block で、Chrome は 30、この形は 10。Issue #1820）
  - Flex の既定を Flutter の `Row` / `Column` に合わせる（center 揃え、自動の最小サイズなし。Chrome の期待値をテストに使えず、CSS の知識で予測できない。L1 の Grill）
  - 内容の大きさを、最小・最大の制約とは別の、交差軸の大きさをキーにした問い合わせで求める（Flutter の `getMinIntrinsicWidth` など。入れ子の各段が違う大きさで問い合わせると計算し直し、深い木で計算量が 2 乗になりうる。L1 の Grill。依存しない限りノードに 1 つだけ持つ Chromium の方式は、各ノードを 1 回だけ計算するので L4 で採った。Issue #97）
  - 内容の幅を Taffy の方式のまま測り、キャッシュのキーだけを工夫する（min と max を別々に測る形が残り、Chromium の回数に届かない。Issue #97）
  - 計測関数を 1 つのまま、`MeasureResult` に min / max と依存の印を足す（1 つの関数が 2 つの意味の結果を返す。Issue #97）
  - 子の大きさが変わらなかったときに親の flex を解き直さない仕組みを先に入れる（幅が変わる場面に効かない。測ってから決める。Issue #97）
  - 基準の大きさの前回の結果を、項目の `UiNode` に持つ（ノードが 528 から 656 バイトになり、幅の変更が 11〜14 % 遅くなった。計測のキャッシュに移した。Issue #101）
  - 基準の大きさの前回の結果を、実行の種類で分けずに 1 つだけ持つ（容器が 1 回の pass で測られて layout され、互いに上書きして一度も使われなかった。Issue #101）
  - 内容が変わった子の、本番の layout の大きさだけを比べて親で止める（Avalonia の `DesiredSize` と同じ。親が別の入力で測った大きさ・内容の幅・ベースラインが変わっても止まり、結果を誤る。L5 の Grill、Issue #108）
  - 内容が変わっても、今のまま印を付けた時点で境界まで上へ伝える（大きさが変わらない変更でも親を解き直す。L5 の Grill、Issue #108）
  - 絶対配置の基準を CSS どおり最も近い positioned の祖先にする（GPUI の Taffy 0.9.0 と、Zed が出荷する 0.13.0・Flutter・Avalonia はそろって親を基準にする。Taffy 0.15 は CSS どおりにした。祖先をたどる処理と無効化が増える。L2 の Grill、Issue #120）
  - 絶対配置の子を構造の境界にして、親は絶対配置の子の配置だけをやり直す（費用を測る前に仕組みを足さない。Flutter・Avalonia は親を解き直す。L2 の Grill、Issue #120）
  - 表示しないノードを Taffy の `Display::None` のように `LayoutAlgorithm` の 1 つにする（表示するかどうかと layout の方式は、別々の Signal につなぐ別々の性質である。保持する木の Avalonia の `IsVisible` と Flutter の `Offstage` も分けて持つ。GPUI はスタイルをフレームごとに作り直すので 1 つにできる。L2 の Grill、Issue #120。理由は D3 の Grill、Issue #441 で書き直した。場所を取ったまま描かない形は行 L13）
  - `flex-wrap: balance` を L2 に入れる（CSS の草案で、Flutter・Avalonia・GPUI のどれも持たない。行 L6 に置いた。L2 の Grill、Issue #120）
  - 計測のキャッシュを、初めて保存するときに確保する（L1a の場面では測られるノードが 10,100 あり 12.5 MB が 7.8 MB にしか減らず、最初の layout が 15〜48 % 遅くなった。数を 9 から 4 にして 5.9 MB にした。Issue #101）
  - 今の最小・最大の制約に min-content の印を足す（`%` の基準と、親が決めた寸法を表せない。L1 の Grill）
  - 長さを1つの型にして、書けない値（`padding: auto`）を実行時に検査する（L1 の Grill）
  - 計測のキャッシュの数を測らずに決める（Taffy の 9 をそのまま、または今の 1 のまま。L1 の Grill）
  - L1 を1つの PR にする（レビューできる大きさを超える。L1a と L1b に分けた）
  - 計算された境界を「親が両軸の寸法を決めた」だけで決める（自動の最小サイズ・wrap・baseline で、子の中の変更が兄弟に届かない。PR #75 のレビュー）
  - 計算された境界を根だけにする（固定サイズの行の中の変更が毎回根からの再計算になる。親が内容を読んだら印を付ける Flutter の方式にした）
  - 境界になれる条件をアルゴリズムごとに宣言する（宣言を間違えると結果が誤る）
  - 内容を読んだ印を、親の layout の実行のたびに消して付け直す（キャッシュに当たった実行で印が消え、子の中の変更が親に届かない。PR #75 の再レビュー）
  - キャッシュに当たるたびに印を付け直す（命中の経路で子を辿り、N 個の結果のうち別の結果が読んだ子の印を消しうる。Issue #76）
  - 印を消さない（親が子を読まなくなっても、伝播が上がり続ける。Issue #76）
  - レイアウトに効くボーダーの幅を持たず、枠を padding で表す（描画の幅とレイアウトの幅をアプリが合わせることになる。GPUI・Avalonia・Flutter はボーダーの幅がレイアウトに効く。Issue #80）
  - CSS の既定値の動き（`align-items: stretch` など）も L1b に回す（L1a で Taffy の XML テストがほとんど通らない。Issue #80）
  - min / max に内容の大きさを書けるようにする（GPUI・Flutter・Avalonia に無く、Chrome の期待値で確かめられない。行 L3 に残した。Issue #83。L3 で、期待値を Chrome から作って入れることにした。Issue #129）
  - 絶対配置の子を layout の境界にして、中の変更では親が絶対配置の子の配置だけをやり直す（無効化の規則（§2.4.1）を変え、Flutter・Avalonia に同じ仕組みが無い。子の大きさが変わると `right`・`bottom` や揃えで位置も変わるので、親の側の処理は要る。clean で前回と同じ入力の子を飛ばす方式にした。L7 の Grill、Issue #137）
  - `fit-content(長さ)` を L3 で入れる（Chrome 155 は `width`・`max-width`・`flex-basis` の値として受け付けず、宣言ごと捨てる。MDN の互換データでも Chrome と Safari は未対応で、Firefox は 91 から設定フラグの後ろにあるだけ。外の正解で確かめられず、Flutter・Avalonia も持たない（GPUI は、Zed が出荷する Taffy 0.13.0 が持つと行 L9 で分かったが、外の正解が無いことは変わらないので外したままにした。オーナー決定、Issue #139）。出荷するブラウザが対応したら決め直す。L3 の実装でオーナー決定、Issue #133）
  - `flex-basis: content` を L3 で入れる（Taffy の XML テストの 2 件は `overflow` も使い、V2 まで外の正解で確かめられない。行 V2 に移した。L3 の Grill、Issue #129）
  - L1a の性能を S6b の簡略な flex と比べる（CSS の手順は葉 1 つにつき 4〜9 回計算し、Taffy も同じ回数。比べる相手は Flutter・Avalonia・GPUI にした。Issue #82）
  - 計測のキャッシュを `UiNode` の中に持つ（ノードが 1,160 バイトになり、最初の layout と幅の変更が外の配列より遅かった。Issue #82）
  - キャッシュのキーに 64 ビットのハッシュを持たせて先に比べる（差がばらつきの中。Issue #82）
  - あふれたときの揃え方（`safe` / `unsafe`）を持たない（CSS どおりの意味にそろえる L1 の決定に合わない。Issue #88）
  - `text-align`（`-webkit-left` など）でブロックの子を寄せる（CSS の歴史的な挙動。`justify-self` で揃える。Issue #88）
  - ブロックの子の揃え（`justify-self`）を持たず、`auto` のマージンだけにする（Avalonia・Flutter はどの子も揃えられる。Issue #88）
  - キャッシュのキーに `ParentSize` を常に入れる／入れない（常にだと `%` を使わないノードまで外れ、入れないと前提が外れたときに古い結果を返す）
  - Computed の中の `Set` を debug だけで検出する／不変条件違反にする（アプリの誤りなので、どの構成でも例外にする。オーナー決定）
  - dirty なノードの計測のキャッシュを読まない（L15 の前の形。新しい部分木の最初の layout で、親が同じキーで問い合わせるたびに子を計算し直し、入れ子の段ごとに回数が増えた。行 B2a の Checkbox は 1 個あたり 71 回測られ、読むようにして 30 回になった。Issue #1217）
  - dirty なノードでは、今の pass で測った項目だけを読む（項目に pass の印を付ける案 (B)）。dirty にする経路がどれもキャッシュを捨てるので、印が守るものは無く、項目が大きくなり、比べる値が増える。オーナーが案 (A) に決めた（Issue #1217）

## 高さの倍率（行 L14）

Decision（行 L14 の Grill。2026-12-12 にオーナーが 6 つの問いすべてを推奨のとおりに決定。Issue #1281 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7650265980 と https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7650422289 ）:
  `LayoutStyle.HeightFactor`（0〜1、既定 1、範囲外と NaN は init で例外）を、中身から求めた高さにだけ掛ける。測る時にも掛ける。中身は高さが auto の時と同じに並べ、切らない。
  中身は自分の `MinHeight`・`MaxHeight` の中で並べ、外すのは親が渡した高さだけである（#1300 のレビューの Q1 の (a)。Issue #1281 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7653122044 ）。
  倍率を掛けた高さも、padding と border の和より小さくしない（#1300 のレビューの Q2 の (a)。Issue #1281 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7653538267 ）。
  自分の `MinHeight`・`MaxHeight` は倍率の後でもう一度挟み、自分の決まった高さと親が渡した高さは倍率に勝つ。internal だけで、公開のメソッドは持たない。設計書 §3.2「高さの倍率」。

Reason:
  Flutter の `Align` と同じく、外の制約が倍率の後で勝つ（`rendering/shifted_box.dart` 483〜489 行目）。列の flex が測った高さと layout した高さが一致し、倍率が 1 回だけ掛かる。
  中身は親の高さで押し縮められず、上に揃ったまま現れる。使う部品（行 B3 の Expander・Accordion）は、internal が見える Primitives にある。

Rejected:
  - 算法の結果の高さに毎回掛ける（行 B3 の設計の PR #1091 の試作）。列の flex は測った高さ（中身 × 倍率）を既知の高さとして渡して layout し直す（`LayoutEngine.Flex.cs` の最後の layout）ので、そこでもう一度掛かり、中身 × 倍率² になる。行 L14 のテスト（実装の PR #1300 の `tests/XylemUI.Core.Tests/LayoutHeightFactorTests.cs`、`[Fact]` 12 と `[InlineData]` 15 の 27 件）は、この形では 27 のうち 17 が落ちる（通る 10 は、0・1・例外 5 つ・Viewbox・aspect-ratio・最大の下の倍率 1 で、どれも倍率が 2 回掛かる場面を通らない）
  - 自分の `Height`・`MinHeight`・`MaxHeight` を含む最後の高さに掛け、親が渡した高さを外側の高さとして、中身を「渡された高さ ÷ 倍率」で並べる（問い B の (A)）。flex の親は子の `Height`・`MinHeight`・`MaxHeight` を、子を測らずにスタイルから読む（`LayoutEngine.Flex.cs` の項目を作る所）。固定の高さの子に倍率を効かせるには、各親の側でも掛けることになる。Flutter の形とも違う
  - 親が高さを渡した時は、倍率を掛けずにその高さで中身を並べる。中身が flex の列なら、子が縮められる。「中身は算法が置いたまま」（1 巡目の 4）に反する
  - 中身を並べる時に、自分の `MinHeight`・`MaxHeight` も外す（Q1 の (b)。#1282 で一度設計に書いた形）。`MaxHeight` が 50 で中身が 300 の本体は高さが min(300 × t, 50) になり、t が 1/6 を超えた所で開き終わって見える。縮む flex の列では、t = 0.999 と 1 の間で子の置き場所が飛ぶ。設計は「Flutter の `loosen()` と同じ」と書いたが、`loosen()` は最大を残す（`rendering/box.dart` 215〜218 行目）
  - 最大だけ残し、最小は外す（Q1 の (c)。Flutter の `loosen()` と同じ形）。倍率 1 の道は最小を残すので、`MinHeight` を持つ列で `FlexGrow` の子が、t = 0.999 と 1 の間で伸び縮みする
  - 倍率 0 なら、padding と border があっても高さを 0 にする（Q2 の (b)）。列の flex は項目の大きさを padding と border の和より小さくしない（`LayoutEngine.Flex.cs` の仮の大きさ）ので、flex と grid の項目の下限で、倍率を持つ項目だけを例外にすることになる。CSS の箱の規則から外れ、算法 3 つに枝が増える。0 まで閉じる部品は、Flutter の `Expansible` と同じく padding を内側の箱に置けば足りる
  - 幅の倍率も足す（Flutter の `widthFactor`）。使う部品が無い。要る部品が出たら、その行で足す（1 巡目の 1）
  - Flutter と同じく 0 以上で上限を置かない、または試作のとおり 0 を「指定なし」にする（1 巡目の 2）
  - 配置だけに掛け、測る時には掛けない。親が測った高さと layout した高さが食い違う（1 巡目の 3）
  - 倍率が 1 より小さい間は自動で切る、または揃える位置の性質も足す（1 巡目の 4）。切るのは Flutter でも別の部品（`ClipRect`、`widgets/expansible.dart` 465〜467 行目）である
  - 公開のメソッド `.HeightFactor(float)` と、シグナルを取る形を足す（問い A の (b)）。使う部品は Primitives にあり、アプリに公開するかは、要る行が出た時にその行の Grill で決める

---

## Arena / Identity

Decision:
  `Handle<T>(int Index, ulong Generation)`。`NodeHandle` / `ScopeHandle` は global using の別名。
  `UiNode` は struct としてアリーナ配列に置き、`GetRef` で `ref` を返す。
  ソフト文脈の stale は `TryGet` の false、内部リンクの stale は `Invariant.Fail`。
  `ref` はスロット確保を伴う処理をまたいで保持しない。リンクを値コピーしてから再帰し、`ref` を取り直して書き戻す。
  ノードを生成しない pass は `ForbidAllocation()` の中で走り、確保は debug・release とも不変条件違反。確保を伴う処理は `GrowthCount` を比べる。
  `Invariant.Fail` は debug では `InvariantViolationException` を投げ、release では `Environment.FailFast`。
  `NativeHandleTable`（Platform、オブジェクト参照の表）と `Arena<T>`（Core、値型の格納）は統合しない。
  スロットの世代は 1 から始め、`default(Handle<T>)` を「リンクなし」にする。保存するリンクは `Nullable` にしない。

Reason:
  クラスのポインタ木はどこか1本の参照漏れで部分木全体が生き残る。GC の走査対象も増える。
  単なる `int` は ABA 問題を起こす。
  アリーナ配列が再確保されると古い `ref` への書き込みは黙って失われる。

Rejected:
  - `class UiNode` + `List<UiNode> Children` のポインタ木
  - generation なしの index
  - オーバーフロー間近スロットの永久リタイア（ulong で足りる）
  - `TryGet` で毎回 UiNode 全体をコピーして書き戻す（大きな struct のコピーが重い）
  - `ref` をローカルに保持したまま子へ再帰する
  - 最初から UiNode のサブ構造体を SoA 化する（ベンチマークで必要になってから）
  - 再確保の検出を debug の `GrowthCount` 比較だけにする（比べ忘れた箇所を守れない。S2 で書き込みが黙って失われることを再現した）
  - `Invariant.Fail` の debug 側を `Debug.Fail` にする（デバッガがないとプロセスが終わり、テストで確かめられない）
  - 保存するリンクを `Nullable<Handle<T>>` にする（16 → 24 バイト、ノードごとに3本）
  - `Handle<T>.None` の静的プロパティ（CA1000。`default` で足りる）
  - `NativeHandleTable` を `Arena<T>` の上に作る（格納するものとアセンブリが違い、Platform は Core の internal を見られない）

---

## Scope cleanup

Decision:
  v1 の cleanup はクロージャ（`Action`）のまま。C# 版の S9 で確定した（1 万件で 16.6 ms の 1.8〜1.9 %、毎フレーム 1,000 の Scope で Gen0 は 600 フレームに 7 回）。
  破棄順は子 LIFO → 自身の cleanup LIFO。本体は ScopeArena。子は兄弟の双方向リスト、cleanup は `Arena<CleanupEntry>` 上の片方向リストで、どちらも新しい物が先頭（S9）。
  今の Scope は UI スレッド専用の static で暗黙に持つ。`Scope.Create` / `Scope.OnCleanup` / `Scope.Dispose`（S9）。
  Effect は所有者。再実行の前と破棄で、子と後始末を片付ける（S9）。
  Scope の外の Effect は許し、`Dispose` で止める。`ScopeTracker` が所有者のない Effect も一覧にする（S9）。
  cleanup が例外を投げても残りを実行し、最後に `AggregateException` で報告する。
  破棄の途中の Scope への `OnCleanup` と、Computed の計算中の `Dispose` は `InvalidOperationException`（Issue #1166 でオーナーが決定）。
  ファイナライザは後始末に使わない。

Reason:
  MoonBit 版では絶対コスト（1 万件で約 0.40ms / 16.6ms の 2% 台）がフレーム予算を食っていなかった。
  「ID が約 6 倍速い」は相対比較であり、切替条件ではない。
  C# ではキャプチャするラムダがクロージャとデリゲートの2つを確保するので、アロケーション量と Gen0 回収も測る。
  詳細と再検討条件は [adr/0001-scope-cleanup-closures.md](./adr/0001-scope-cleanup-closures.md)。

Rejected:
  - 測る前に `CleanupKind` / `ResourceHandle` に切り替える
  - 相対性能（ID が N 倍）だけで採用を決める
  - cleanup の最初の例外で破棄を打ち切る
  - `ScopeData` が cleanup と子を `List` で持つ（Scope を作るたびに `List` を確保する。S9）
  - Scope を全部のコンポーネント関数に引数で渡す（Solid・Vue・Svelte 5 は作ったときの文脈を所有者にする）
  - Effect の子と後始末を破棄のときだけ片付ける（再実行のたびに前の部分木が残る）
  - Scope の外で Effect を作ると例外にする（アプリの状態を Scope の外に置けない）
  - cleanup の例外を debug で `Debug.Fail` にする（デバッガが無いとプロセスが終わる）
  - ファイナライザ / `SafeHandle` の解放タイミングに後始末を任せる（実行時期・スレッドが不定）
  - 破棄の途中の Scope への `OnCleanup` を、走らせずに捨てる（Solid 1.9.16。`packages/solid/src/reactive/signal.ts` 1731〜1734 行目の `cleanNode` は、配列を後ろから走らせ、終わりに null にするので、途中で足した物は走らない。誤りが黙って消える。Issue #1166）
  - 破棄の途中の Scope への `OnCleanup` を、受け入れて同じ破棄の中で走らせる（#1166 の前の形。自分をまた登録する後始末が終わらない）
  - 破棄を `Batch` で包まない（#2116 の前の形。SolidJS の `createRoot` の破棄も包まない、`packages/solid/src/reactive/signal.ts` 172 行目）。破棄の途中の `Set` が、まだ捨てていない兄弟の Effect をその場で走らせ、外れたノードを読ませる
  - ポップアップを閉じる所だけを `Batch` で包む（#2116）。`Scope.Dispose` はほかの所とアプリからも呼ばれ、同じ形が残る
  - Computed の計算中の `Dispose` を通す（#1166 の前の形。計算は副作用を持たない、という決まりの中で、破棄だけが通っていた）

---

## Materialization

Decision:
  Key reconciliation（`For`）と Viewport reconciliation は別パイプライン。
  仮想化は Layout より前。v1 a11y は Active なノードだけ。
  Released のみ dispose。Cached は保持し、測るために layout するが描かない。
  CacheExtent の外でも、フォーカス・キャプチャ・D&D の元・KeepAlive の行は捨てずに持つ（layout も描画もしない）。
  行の同一性はキー。位置は（最初に見える行のキー, ずれ）で持つ。入れ物は使い回さない（P02e の Grill、Issue #606）。
  仮想化境界のキーボード移動は内部の `IVirtualizedFocusHost`。作るのは CacheExtent 1 つ分まで。

Reason:
  ペイントだけ間引いても `LayoutPass` が全件走査するなら仮想化ではない。
  2 種の reconciliation を混ぜると仮想化 List が破綻する。
  ツリー順フォーカスだけでは未 materialize 要素へ進めない。
  キーで持てば、上に項目が足されても行の状態とフォーカスが残る（比べた 3 つは番号で持つ）。

Rejected:
  - 仮想化をペイント層の責務にする
  - `For` の create/reuse/move/remove を viewport 更新に流用する
  - identity を index で管理する（Flutter・Avalonia・GPUI の形。Flutter は `findChildIndexCallback` が無いと挿入で状態がずれる、`widgets/scroll_delegate.dart` 208〜211 行目）
  - 画面外ノードを即座に dispose する
  - 入れ物を使い回す（Avalonia の recycle pool。項目に結び付いていない状態が別の項目に残る）
  - CacheExtent を見える長さの倍数にする（Avalonia の CacheLength、既定 0。画素で決めた Flutter の既定 250 に合わせた）
  - 位置を画素だけで持つ（Flutter。上の行の見積もりが実測で変わると、先頭へ戻したときにずれる）
  - フォーカスを持つ行を常に Active にし、画面に戻す（ホイールで離れた位置を勝手に戻す。比べた 3 つはしない）
  - Tab の先の行を、フォーカスできるノードが見つかるまで作る（フォーカスできない 1 万行で、1 回のキーが全部を作る）
  - フォーカスが Cached のまま a11y から外れる状態
  - `ForOp<T>` を record class にする（リスト更新のたびに大量に確保される）

Decision（画面から消えた一覧。2026-12-23 にオーナーが推奨の案を選んで決定。記録は [PR #1706 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1706#issuecomment-7986780966)）:
  画面から消えた一覧の `VirtualListState` の `ScrollToIndex` などは、`InvalidOperationException` を投げる。

Reason:
  一覧を作る前に呼んだ時と同じ扱いになる。Flutter 3.47.8 の `ScrollController.jumpTo` も、つながっていない時に assert で止まる（`scroll_controller.dart` 239〜240 行目）。

Rejected:
  - 何もしない（呼んだ側は、動かなかったことに気づけない）

---

## Text

Decision:
  Pass1 概算幅 → 改行 → Pass2（unsafe-to-break 込み再シェーピング）。
  Pass2 で溢れても Pass1 に戻らない。
  フォント解決の単位は grapheme cluster。
  v1 のハイフンは UAX#14 + soft hyphen のみ。
  テキスト位置は UTF-16 コード単位。UAX#9/#14/#29 は自前実装し、Unicode バージョンを固定する。
  `XylemUI.Text` は Core と別のパッケージのまま、版は Core と同じにする（D3 の Grill、Issue #441）。Core は `InternalsVisibleTo` で Text の内部の型を使うので、版の違う 2 つの組み合わせは公開 API の検査に掛からずに壊れる。Avalonia もすべてのパッケージを 1 つの版で出す。

Reason:
  結合筆記体は改行位置が決まらないと正しい字形にならない。
  Pass1⇄Pass2 の相互ループは振動しうる。
  ZWJ / 結合文字は codepoint 単位でフォントを切ると壊れる。
  UAX#14 はハイフネーション辞書ではない。
  `string`、HarfBuzz の UTF-16 入力、Windows / macOS の IME・a11y API が UTF-16 で揃う。
  .NET 内蔵の Unicode データはランタイムのバージョンに従って変わり、バージョン固定と両立しない。

Rejected:
  - `XylemUI.Text` の版を Core と分ける（理由は日程だけだった。`InternalsVisibleTo` でつながる 2 つが黙って壊れ、利用者に組み合わせの表を負わせる。Flutter・Avalonia・GPUI のどれもテキストを中心と別の版にしない。D3 の Grill、Issue #441）
  - 段落全体をシェーピングしてから切る
  - Pass2 溢れ時に改行位置を再計算する
  - FriBidi（配布方針と LGPL 再リンク条件の相性確認コスト）
  - 「a11y 読み上げ順 = BiDi 論理順」
  - `ResolveFont(CodepointRange)`
  - v1 で辞書ハイフネーション
  - テキスト位置を UTF-8 バイトや codepoint 数で持つ
  - 本番経路で `StringInfo` / `Rune` / `char.GetUnicodeCategory` を使う
  - 行の境界で整形をやり直さず、1 回の整形の結果をクラスタの境界で切る（Avalonia・Flutter・GPUI と同じだが、行末と行頭の字形と、改行した行のソフトハイフンが正しくならない。T1 の Grill）
  - 小書きの仮名（CJ）を、CSS の `line-break: normal` のように行頭に置ける種類に仕立てる（UAX#14 の既定と Avalonia は strict で、適合のテストに例外が出る。T1 の Grill）
  - 行より広い語を切らずにはみ出させる（CSS の `overflow-wrap: normal`。Avalonia の `Wrap` と skparagraph は切る。T1 の Grill）
  - 内容の幅の最大に行末の空白を含める（skparagraph と同じだが、CSS では折り返す空白は行末で幅に入らない。T1 の Grill）
  - 改行の候補を、手書きの規則で見つける（GPUI。日本語の禁則が無く、強制改行は `\n` だけ。T1 の Grill）
  - 折り返しの型を、使う側が決まる前に公開にする（Flutter・Avalonia・GPUI は公開だが、`Text` の部品が決まる行 V1d まで約束を作らない。T1b の Grill）
  - HarfBuzz の切ると危ない印を、公開の `ShapedGlyph` に持つ（T1b で採ったが、D3 の Grill、Issue #441 で改めた。比べた 3 つはどれも印を公開せず、公開の描画の入力では印に意味が無い。内部の型に移すのは行 T16）
  - 改行した行のソフトハイフンを描かない（Avalonia・GPUI と skparagraph の既定。v1 の要件に反する。T1b の Grill）
  - 行に収まるかの判定に、ソフトハイフンの幅を入れない（skparagraph。行の幅を超えることがある。T1b の Grill）
  - 文字の葉を 1 行だけにして先に入れ、T1 で折り返しを足す（折り返さない `Text` は要件の半分で、計測関数とキャッシュを作り直すことになる。V1 の Grill）
  - V1 を 1 つの Issue にする（設計の判断が十数点あり、1 つの PR が大きくなりすぎる。V1 の Grill）
  - V1 を描画と入力の 2 つに分ける（文字のキャッシュの測定が描画の行に埋もれる。V1 の Grill）
  - T1 を V1a に入れる（Unicode の表の生成と改行の実装に、文字の葉とキャッシュが加わり、1 つの PR が大きくなりすぎる。V1 の Grill）
  - 文字の色を `TextStyle` に入れない（V1a で採ったが、D3 の Grill、Issue #441 で改めた。比べた 3 つは色を文字のスタイルに持ち、XylemUI の公開の `SpanStyle` も色を持つ。挙げた理由の比べの費用は測っていなかった。公開の `TextStyle` に `Color?` を足し、中では layout の鍵と色に分けるのは行 T15）
  - 文字の葉ごとに closure の `MeasureFunc` を作る（10,101 個の葉で 10,101 個の closure になり、呼ぶたびに間接呼び出しと handle からのノードの引き直しが入る。V1a の Grill）
  - 文字の葉の状態を `UiNode` に struct で埋め込む（文字の葉でないノードも約 72 バイト大きくなる。V1a の設計）
  - 整形の道具（`TextShaper`・`LineBreaker`・`IFontProvider`）をウィンドウごとに持つ（同じフォントをウィンドウの数だけ開く。比べた 3 つはアプリで共有する。V1a の Grill）
  - 描画のたびに、確定した幅で折り返しを測り直す（`LineBreakCache` が確定した幅の項目を上書きしうるため。描画のたびに折り返しをやり直すことになる。V1a の Grill）
  - 行の高さを大きさ × 1.618 に固定する（GPUI。フォントの lineGap を読まず、フォントによって行が詰まりすぎたり空きすぎたりする。V1a の Grill）
  - 倍率を指定した行で、ascent と descent を同じ比で伸ばす（Flutter の既定。倍率を上げるほど文字が行の下へ寄る。V1a の Grill）
  - 計測の例外を毎回報告する（GPUI。リサイズのたびに同じ例外が並ぶ）、2 回目から 1 行の要約にする（Flutter。同じノードの同じ例外では新しい情報が無い。V1a の Grill）
  - DirectWrite / Core Text にレイアウトまで全面委譲する（caret geometry を共通化できない）
  - 同梱フォントに CJK 統合漢字の基本範囲・絵文字・キリル / ギリシャ文字を入れる（約 2 万字で数 MB になり、配布物の目安 5 MB を超える。Flutter・Avalonia・GPUI のどれも CJK のフォールバック用のフォントを同梱せず、Windows は日本語と絵文字のフォントを必ず持つ。`.notdef` と基本ラテン文字だけの終点用のフォントにした。F1 の Grill、Issue #145）
  - フォントを同梱せず、`.notdef` の矩形をエンジンが描く（OS にフォントが無い環境で、フォールバックが終わらない。豆腐が、切り抜き・変換・ClearType・キャレットを、ふつうのグリフと同じ経路で通らない。比べた 3 つも箱を描かず、フォントの `.notdef` を使う。同梱するフォントのファイルは 14,416 バイト。F1 の Grill。理由は D3 の Grill、Issue #441 で書き直した）
  - フォールバックを grapheme cluster ごとに解くため、UAX#29（行 T1）を F1 より先に入れる（GPUI と同じく DirectWrite に範囲ごとに任せ、cluster を切らないことはテストで確かめる。F1 の Grill）
  - DirectWrite のラスタライザが、`Measure` した解析と色のグリフの画素を、`Rasterize` するまでキーごとに保つ（アトラスはフレームの新しいグリフをすべて測ってから描くので、今の形では解析をほとんど作り直す。それでも新しいグリフ 431 個を 1 本で描く時間は、保つ形で 38.3〜43.4 ms、今の形で 38.9〜43.8 ms、絵文字 64 個は 16.1〜26.8 ms と 17.8〜29.5 ms で変わらなかった。5 プロセスずつ、行 T5）

Decision（Issue #1714。設計書 §4.5「編集した時に OS に尋ねる段落」。内部の選択（アプリから見える違いは無い）。オーナーに聞いた決定ではない）:
  内容だけが変わった葉は、前の内容と比べて、初めと終わりの同じ段落のフォントの run を前の結果から取り、間の段落だけを OS に尋ねる。

Reason:
  1 文字の入力で尋ねるのは 1 段落で、前の内容と run は `ShapingResult` が元から持つので、葉のメモリは増えない。アプリから見える違いが無いのは、OS に段落を 1 つずつ渡した run が、全体を渡した run と同じだからである（`Split_ByParagraph_GivesTheRunsOfTheWholeText`、`SplitEdited_RandomEdits_EqualASplitOfTheWhole`）。

Rejected:
  - 段落ごとに、文字列を鍵にして run を持つ（GPUI の `LineLayoutCache` の形）。1 文字の入力で尋ねるのは同じ 1 段落で、段落ごとに約 80〜100 バイト、10,000 行の欄で約 0.8〜1 MB 増える（鍵と run の大きさからの見積もり）。効くのは、すべて置換のように離れた所を 1 度に変える時で、それは操作 1 回の 1 フレームである

リッチテキスト（D9 の Grill、Issue #417、設計書 §4.8）:

Decision:
  1 つのテキストの葉の中で、範囲ごとに Flutter の `TextStyle` と同じ組（色・背景・書体・大きさ・字間・言語・装飾・影・OpenType の機能）とリンクを持ち、インラインオブジェクトを子として行に置く。葉はレイアウトの範囲と描画の範囲の 2 つの平らな並びを、範囲を持つ葉だけが別の参照の先に持つ。書き方は書き手の入れ子のスコープ（`w.Style`・`w.Link`・`w.Inline`）。範囲のスタイル・装飾・リンクは行 T12（P02 の前）、インラインオブジェクトは行 T13、文字の影は行 T14、波線は行 R5。

Rejected:
  - リッチテキストを要件にしない（スタイルの違う文字を別のノードで並べる。改行・BiDi・選択がノードの境界をまたげない。比べた 3 つはどれも混在スタイルを持つ）
  - 3 つが共通に持つもの（色・背景・太さ・斜体・書体・下線・取り消し線）だけにする（Flutter の組の大きさ・字間・上線・線の形・影・機能が欠ける）
  - リンクを持たず、文の中のボタンで作る（Avalonia。インラインオブジェクトが要り、a11y でリンクとして読まれない）
  - インラインオブジェクトを持たない（GPUI。文の中のアイコンやバッジ、Markdown の行の中の画像が置けない）
  - 範囲ごとに 1 つのスタイルを持つ（Flutter・Avalonia・GPUI の形。描画だけの変更でもレイアウトし直す。V1a で色を `TextStyle` から外したのと同じ考え）
  - 1 つの行にまとめて P02 の前に入れる（インラインオブジェクトはレイアウトとのつながりが大きく、範囲のスタイルと別に確かめる）、v1.x に送る（IME の下線が同じ範囲の仕組みを使う）
  - 範囲の物の木を渡す（Flutter の `TextSpan`。作り直すたびに物を割り当てる）、文字列と（範囲, スタイル）の並びを別に渡す（GPUI。範囲を数えるのが利用者の仕事になる）
  - 範囲の並びと押された範囲の番号を 1 つのハンドラで受ける（GPUI の `on_click`。書き手のスコープと揃わない）
  - 下線の位置を行の高さから計算する（GPUI。フォントの下線の位置と太さを使わない）
  - 下線と字形の重なりを空けない（Flutter の既定の `kThrough`。Avalonia は空ける。そのコメントは、計算を Chrome から取ったと書く）
  - インラインオブジェクトをテキストの外に置き、位置だけを読む（zed の Markdown の画像。当たり判定・フォーカス・a11y が文章と結びつかない）
  - インラインオブジェクトの子を書き手の中で作り、位置で突き合わせる（Flutter の `WidgetSpan`。XylemUI には突き合わせの仕組みが無く、書き直しのたびに子を作り直して状態を失う。Issue #431）
  - 空きの下に、周りの範囲の装飾を描く（Flutter。下線の範囲に置いたボタンの下を線が通る。Avalonia と CSS の inline-block は描かない。Issue #431）、背景も描かない（Avalonia。CSS と Flutter は描く。Issue #431）
  - すべての葉に範囲の並びを持たせる（1 万の葉の場面で、範囲を持たない葉も大きくなる）

文字の影（行 T14、Issue #1799、設計書 §4.8「文字の影」）:

Decision（問い 1〜12。2026-12-23 にオーナーがセッションで、すべて推奨の案を選んで決定。記録は [問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999551361)、[問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999555265)、[問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999558309)、[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999563026)、[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999886830)、[問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999889309)、[問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999891209)、[問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999895208)、[問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999896479)、[問い 10](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999900773)、[問い 11](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8000694225)、[問い 12](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8000695653)）:
  文字と装飾の線に、影をいくつでも付けられる。字形を 1 つずつぼかした絵をアトラスに置いて描く。影は文字の色と同じ所に書け、受け継ぐ。先に書いた影が上に重なる。ハイコントラストと選択した文字では描かない。色・位置・ぼかしのすべてが遷移し、ぼかしの大きさに上限は無い。内側に書いた影は受け継いだ影を置き換え、空の並びは影を消す。絵文字の影は影の色 1 つで描く。

Reason:
  字形ごとの絵は文字と同じ命令で描け、層を使わない（層は 1 つで GPU が約 8 µs かかる、行 Q4）。同じ字の影は 1 枚の絵を使い回せる。

Rejected:
  - 文字の並びの全体を層に描いてぼかす（問い 1。Flutter の Impeller の形、`impeller/entity/contents/text_shadow_cache.h` 18〜30 行目。重なる所の濃さは正しいが、文字が変わるたびに全体をぼかし直し、層の費用もかかる）
  - 影を 1 つだけにする（問い 2。縁取りと光彩を重ねる見た目が作れない）
  - 文字だけに影を付け、線には付けない（問い 3。Flutter の形。下線だけが浮いて見える）
  - 範囲と文字の部品だけに書けるようにする（問い 4。画像の上に置く文字の束に、部品ごとに書くことになる）
  - ハイコントラストで消すかをアプリに任せる（問い 5。書き忘れると、文字の縁がにじんで読みにくい）
  - 選択した文字にも影を残す（問い 6。選択の背景の上に影が載り、文字の色との差が減る）
  - 色と位置だけを動かし、ぼかしは途中で切り替える（問い 7。ぼかしの変化が 1 フレームで跳ぶ。試作でぼかしを動かす費用が大きければ、数字と一緒に聞き直す）
  - 影の並びを `TextShadow[]` で受ける（問い 8。渡した後に中身を変えられ、変わったことに気づけない）
  - 後に書いた影を上に描く（問い 9。Flutter の形。CSS の値を写すと、重なりが逆になる）
  - ぼかしの大きさに上限を付ける（問い 10。上限を超えた値の見た目が、書いた値と変わる）
  - 受け継いだ影と内側の影を重ねる（問い 11。内側の文字だけ影を変えることができない）
  - 絵文字の影を絵文字の色のまま描く（問い 12。影が、ぼけた絵文字に見える）
  - 影にも、文字の色に合わせたガンマとコントラストの補正を掛ける（[問い 13](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8016084403)。黒地の白い影は、ぼかすほど濃さの合計が増える。20 px の 1 行を CPU で計算すると、ぼかし 2 で 1.56 倍になった）
  - 影の数が違う並びの間の遷移で、足りない側の影の位置とぼかしを 0 から広げる（[問い 14](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8066329677)。Flutter 3.50.4 の形、`engine/src/flutter/lib/ui/painting.dart` 8747〜8749・8795〜8813 行目。増える影が文字の下から広がり、途中の段ごとにぼかしの絵が要る）
  - 描く関数の影を `DrawText` の引数で渡す（[問い 15](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8066410393)。同じ `TextLayout` を場所ごとに違う影で描けるが、影を付ける時は色も必ず書くことになる。Flutter と Skia の段落は、どちらも書式に書く）
  - 波線を、範囲のスタイルの行の中で専用の命令にする（行 R5 の曲線と同じ物を 2 度作る）、円弧をつないで描く（Flutter の 2 次ベジェと形が違う）
  - 文字の影を、範囲のスタイルの行の中で層とぼかしで描く（ぼかし方は行 T14 で別に決めた。下の「文字の影」）
  - リンクの a11y を `SemanticsTree` の行まで出さない（P02g の UIA の provider が、テキストのノードの子の部分として出せる）
  - リンクの範囲を Tab の順に入れ、Enter で押す（Issue #423。Flutter・Avalonia・GPUI のどれも、文の中のリンクにフォーカスを持たせない。フォーカスの対象がノードでなく範囲になり、K1 のフォーカスの仕組みを変える）
  - 字形との交わりを、グリフのアトラスの面と同じ寿命で覚える（Issue #423。アトラスの鍵がサブピクセルの段・塗りの種類・色を含み、同じ字形の交わりを何度も持つ）、覚えずに描くたびに輪郭から求める（XylemUI の下には、交わりを覚える Skia が無い）
  - アプリのフォントを持たず、OS のフォントだけを探す（Flutter・Avalonia・GPUI は、どれもバイト列からアプリのフォントを登録できる。ブランドの書体もアイコンのフォントも描けない。IC1 の Grill の Q6、Issue #708）
  - 登録したフォントを消す口を持つ（Avalonia の `RemoveFontCollection`。GPUI と Flutter は持たず、消す要件が無い。消すと、そのフォントを持つ測った文字とアトラスの字形を捨て直すことになる）
  - 登録の前に測った文字を測り直さない（測った文字が、登録の前に選んだ OS のフォントのまま残る。GPUI は登録で行の layout のキャッシュを捨てる）
  - OS のフォントの変化に付いていかず、起動し直すまで作った時の集まりを使う（WinUI と Chromium のブラウザーのプロセスの形。Issue #1750 でオーナーが「付いていく」に決定。新しいフォントは、アプリを起動し直すまで一覧にも描画にも出ない。Flutter 3.47.8 は付いていく。§4.5「OS のフォントの変化」）
  - 変化を窓の `WM_FONTCHANGE` で知る（Flutter のひな形の形。窓が 1 つも無い間は受けられない。DirectWrite の期限切れのイベントは、窓によらず、フォントの更新でも立つ。内部の選択、Issue #1750 のコメント）
  - 毎フレームか、時間ごとに `GetSystemFontCollection` の `checkForUpdates` で確かめる（何も変わらない間も OS に尋ねる。イベントを待つ形は、変わるまで何もしない）
  - `IFontProvider.FontsChanged` を必須にせず、書かない提供元には変化が無いものとする（既定の実装を持つメンバーにする形。Issue #1750 でオーナーが「必須にする」に決定、https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7993573716 。`FontFamilies` も必須で、Skia と Avalonia も一覧の口を必ず実装させる。§13.1「フォントの選択」）
  - 変化の時に、開いていたフォントをすぐに閉じる（前のフレームの表示リストがそのフォントのグリフを指しうる。退いたフォントは、すべての窓が次のフレームを描いた後に閉じる）
  - アプリが持ち続ける `TextLayout` を、アプリが組み直すまで古いフォントで描く（Skia の参照の数で面を生かす形。Flutter のアプリの `TextPainter` は、`systemFonts` を聞いて組み直すまで古いままである。同じ窓で木の文字と描画関数の文字のフォントが食い違い、`TextLayout` に `Dispose` が無いので閉じる時が GC に依る。Issue #1750 でオーナーが「描く時に組み直す」に決定、https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7994247635）
  - OS から消されたフォントを、アプリが終わるまで開いておく（メモリが残り、写像したファイルを OS が消せないことがある。Issue #1750 でオーナーが「描き直したら閉じる」に決定、https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7994247635）
  - 起動中に入ったフォントを、代わりの文字には次の起動から使う（集まりだけ取り直し、フォールバックは作った時のまま。Issue #1750 でオーナーが「すぐ使う」に決定、https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7994247635）

---

## DisplayList / GPU

Decision:
  dirty フレームは DisplayList / 頂点バッファを全体線形再構築。SoA の再利用バッファ。
  定常状態は allocation-free。不足時のみ grow。
  頂点データは、`Map(WRITE_DISCARD)` した頂点バッファを unmanaged struct の `Span` として直接書く（S7。中間の配列もコピーも無い）。
  フレームクロックはスワップチェーンの待機オブジェクト。スワップチェーンの前は waitable timer。最後のフレームが Present しなかったら、次のフレームは、いつ頼まれても、待機オブジェクトの代わりに waitable timer（16 ms）を待つ。Present したフレームで待機オブジェクトに戻す。Core は Present したら `IFrameScheduler.FramePresented` を呼ぶ（I1c の Grill、Issue #400）。待機オブジェクトには 50 ms のタイムアウトを付け、切れたらフレームを回す（Present したのに鳴らない場合も止まらない）。
  待機オブジェクトを待たずに出した Present（同期のリサイズの経路、タイムアウトで回したフレーム）の分は、スケジューラが Present した数と待った数の差で数え、待機オブジェクトが鳴ったときにその差が 0 以上なら、フレームを回さずに待ち直す（R3 の Grill、Issue #675。直しの PR で、待つ前にタイムアウト 0 で受け取る形から改めた。余った合図は次の vblank まで来ない。Issue #679）。待ち直した直後の待ちがタイムアウトしたら、数えた余りが待機オブジェクトの溜めた合図（上限 40）より多かったとして 0 に戻し、そのタイムアウトのフレームの Present は数えない（Issue #679、PR #680 のレビュー）。
  同期のリサイズの Present の後の `DwmFlush` が戻ったら、余りが 0 より大きい間、待機オブジェクトをタイムアウト 0 で待ち、鳴った数だけ余りを減らす（行 RS1、Issue #1104 の問 7）。
  Frame-in-flight pool。GPU 完了前のスロット再利用は禁止。
  GPU 描画と Present は画面全体。D3D11.0 は Event Query 必須。
  Fine-grained は UI/Layout に限定。Paint は v1 では coarse。
  GPU リソースの破棄は状態機械経由のみ。`Dispose` は CPU 側の論理参照を手放すだけ。
  本番のシェーダーはビルド時にコンパイルして埋め込む。
  グリフは Windows で DirectWrite、macOS で Core Text、Linux で FreeType でラスタライズする。シェーピングは HarfBuzz。
  グリフの横の位置は ¼ 画素の 4 段階（縦は 1）。ヒンティングは DirectWrite の推奨、Linux は FreeType の light。
  ガンマとコントラストは、グリフの画素のシェーダで文字の色を使って補正する（Windows は OS の設定、ほかは 1.8 と 1.0）。
  Windows では、設定が ClearType で、ウィンドウが不透明で、画素の並びが RGB か BGR のときだけ、ClearType で描く（RGBA の別のアトラスとデュアルソースのブレンド）。

Reason:
  汚れたフレームは、表示リストと頂点バッファを全体で作り直し、全画面を描いて Present する（D16 の Grill で決め直した、Issue #629）。Windows では Flutter と GPUI も全画面を描き、Flutter・Avalonia・GPUI のどれも Present は全画面である（設計書 §5.0.1）。
  Flutter・Avalonia・GPUI は、Windows と macOS では OS のラスタライザで描き、横に ¼ 画素の 4 段階のサブピクセル位置を持つ（T4 の Grill、Issue #157。設計書 §5.0.3）。
  単純な A/B ダブルバッファは GPU が 2 フレーム遅延すると未完了バッファを踏む。
  `ID3D11Fence` は 11.3 以降。
  `Dispose` で即座に GPU リソースを破棄すると、GPU が実行中のフレームで use-after-free になる。
  待たずに出した Present が 1 回あると、待機オブジェクトに合図が 1 つ余り、その後のフレームは毎回 1 つ先に Present されて、表示まで 1 リフレッシュ長くなる。`frames --tree` は作るときの同期のリサイズの経路で 1 回待たずに Present していて 32.6〜32.7 ms、測り始める前に 1 回余計に待つと 16.0〜16.1 ms だった（Issue #675、`docs/benchmarks/r3-latency.md`）。

Rejected:
  - 箱の見た目も利用者の描く関数で書かせる（比べた 3 つはフレームワークが描く。V1b の Grill、Issue #308）
  - 描く関数に親からの相対座標を渡す（Flutter の offset。表示リストの命令とヒット領域は絶対座標の論理座標で受け取るので、関数の中で足し直すことになる。V1b の Grill）
  - 箱の見た目を `UiNode` に struct で埋め込む（見た目の無いノードも約 104 バイト大きくなる。V1b の Grill）
  - 箱の見た目を、呼び出し側が作った `NodeVisual` を渡して変える（変更のたびに実体を作って割り当て、書き換えても印が付かず、分け合いも防げない。PR #309 のレビュー）
  - 枠線の幅を、`LayoutStyle.Border` とは別に描画の状態にも持つ（2 か所の幅が食い違うと、枠線の太さと中身の位置がずれる。PR #309 のレビュー）
  - 枠線を子の後に描く（GPUI。Flutter・Avalonia・CSS は子の前に描く。V1b の Grill）
  - フレームを動かす型を Platform の側に置く（layout と描画の段の順は OS によらない。V1b の Grill）
  - 待たずに出す Present の前に、必ず待機オブジェクトを待つ（同期のリサイズの描画が最大 1 リフレッシュ遅れる。R3 の Grill、Issue #675）
  - 数えた余りを、上限なしにそのまま待ち直す（溜まる合図は 40 で頭打ちになり、長いリサイズのドラッグの後は約 16 fps のまま戻らなかった。Issue #679、PR #680 のレビュー）
  - 待機オブジェクトが鳴ったときに、フレーム統計で表示を待つ Present を読んで待ち直す（鳴った時点では統計が遅れていて、普段の状態でも待ち直してしまった。Issue #679）
  - Present した直後に、すぐ取れる合図をすべて取る（余った合図はまだ来ておらず、リサイズの後は後のフレームの合図まで取って 3 リフレッシュになった。Issue #679）
  - 同期のリサイズの `DwmFlush` の後の余りを直さず、長いドラッグの後の 1 フレームの 50 ms の遅れを書いておく（`DwmFlush` で合図がドラッグの間に来て 40 で頭打ちになり、`wm-size 600 --resizes 100` の 3 回とも 1 フレームがタイムアウトで回った。行 RS1、Issue #1104 の問 7）
  - 余りの上限を 40 にする（40 は文書に無く、この機械で測った値である。Issue #1104 の問 7）
  - 待機オブジェクトをやめ、GPUI のように `Present(0, 0)` で出す（MPO で Present から表示まで 1 リフレッシュという今の結果を捨て、フレームの時計を作り直すことになる。R3 の Grill）
  - 遅く描き始める時刻を、DWM の `DwmGetCompositionTimingInfo` の vblank から決める（主ディスプレイの時刻を返し、測る機械では 59 Hz の仮想モニタの時刻だった。取りこぼしが 590 フレームで 87〜276 回。スパイク #687、Issue #690）
  - 遅く描き始める時刻を、待機オブジェクトが鳴った時刻から 1 周期を数えて決める（鳴る時刻のずれが描き始めに乗り、余裕 4 ms でも取りこぼしが 590 フレームで 0〜16 回。スパイク #687、Issue #690）
  - 遅く描き始める余裕を、直前のフレームの描く時間から決める（取りこぼしの原因は待ちのタイマーの遅れと表示の側の遅れで、前のフレームのコールバックは 0.09〜0.78 ms だった。スパイク #698、R3 の Grill）。2027-01-02 に改めた（下の「遅く描き始める余裕（Issue #2348）」）
  - 遅く描き始める待ちの遅れに、UI スレッドの優先度を上げるかスピンで待つ尾で手当てする（優先度では取りこぼしが変わらず、スピンは CPU を使い続ける。PR #695、R3 の Grill）
  - 静止の画面のキーの後にアニメーションが続くと分かっているときは、キーのフレームも遅く描き始める（行 R9 の案 (b)）。#694 で測った、静止のキーのフレームは待たないほうが速い形を崩す。静止のキーのフレームを遅く描き始めた版は、入力から表示までの中央値が 17.8・14.0・16.6 ms で、待たない形の 14.9・13.2・14.8 ms より長かった（`docs/benchmarks/r3-late-start.md`）。また、スケジューラがキーのフレームを描き始める時には、そのコールバックが次のフレームを頼むか（アニメーションが続くか）はまだ分からない。オーナーが (a) に決めた（PR #1100 の問 8、[Issue #996 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7457042698)、Issue #1109）
  - 合成の間、待たずに描いたフレームの次のフレームを、古いフレーム統計から外挿したリフレッシュに合わせて遅く描き始める（行 R9 の問 1 の案 (B)。Flutter の Windows の組み込みに近い）。1 秒の判定を外すだけで済むが、DWM が窓を合成している間は統計がほとんど進まず、静止の間は止まる。設計の PR の測定では、統計が 526 ms 前のまま外挿して 13.1 ms 後に Present した回が、33.3 ms の表示の間隔になった。オーナーが (D)（(A) と (C) を測ってから決める）に決め、(B) は測らない（PR #1115 の問 1、[Issue #1109 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1109#issuecomment-7458435064)、Issue #1109）
  - 全画面の保持テクスチャに dirty rect だけを描き、全体を転送する（Avalonia の形。Issue #629 の spike で、転送が毎フレーム約 0.05〜0.07 ms 乗り、`frames --tree` では dirty が 1 % でも GPU が 0.126 ms で、今の形の 0.074 ms より長かった。D16 の Grill）
  - 全画面を描いて `Present1` に dirty rect を渡す（同じ spike で GPU の時間は変わらず、Present の呼び出しが約 0.01 ms 長かった。DWM の側の費用は測っていない。D16 の Grill）
  - `FLIP_DISCARD` のバックバッファに、dirty rect だけを直にシザーで描く（バックバッファに前のフレームが残らず、描かなかった所に古い内容が出る。`FLIP_SEQUENTIAL` と `Present1` の dirty rect の形は却下していない。行 R7 で決める）
  - 頂点バッファの中の部分を、その場で差分で書き換える（測っていない。変わらない部分木の描き直しを省く形は、前のフレームの範囲を写す形として行 R6 で測って決める。前の却下理由の「過剰設計」「コード量」は手間の理由、「線形書き出しは 0.1〜0.3 ms で差分追跡を下回る」は未測定の仮説だったので消した。D16 の Grill）
  - `PaintCommand` の record を毎フレーム生成する
  - GlyphRun の入れ子配列を毎フレーム new
  - 固定容量で DisplayList を打ち切る（黙って誤ったフレームを描き、ヒット領域も落とす。Flutter・Skia・GPUI・Avalonia はどれも広げる。GPU のバッファの上限と診断は行 R1。D3 の Grill、Issue #441）
  - Windows で D3D12 / Vulkan を第一選択
  - Linux で blade（薄い Vulkan）へ回帰
  - Silk.NET / Vortice.Windows などの GPU 抽象・ラッパーへの依存（宣言だけの TerraFX は採用、Interop の節）
  - 本番でランタイムの `D3DCompile` を使う（下の「前もって作るシェーダー」）
  - グリフアトラスを満杯で全消去する／Impeller のように拡大して最大なら作り直す（作り直すフレームでまとめてラスタライズし直し、フレーム予算を超える）
  - GPUI のようにアトラスのページを足し続け、自動では追い出さない（メモリが増え続ける）
  - D3D11 で Event Query の `IGpuSync` と FrameResourcePool を持つ（ランタイムが順序と寿命を保証する。Metal / wgpu で要る）
  - 頂点データを managed の struct 配列に書いてからマップしたバッファへ `CopyTo` する（マップしたメモリに直接書けば、配列もコピーも要らない）
  - 「スワップチェーンのクロックで割り当てたフレームは必ず Present する」を契約にするだけ（守らないと黙って描画が止まる）
  - 頂点バッファに 4 頂点ずつ書く（インスタンスごとに矩形 1 つ、頂点シェーダが `SV_VertexID` から隅を作る）
  - どの OS でも FreeType でグリフをラスタライズする（3 つとも Windows と macOS では OS のラスタライザで描き、フォントの `gasp` 表とヒントが効く。T4 の Grill）
  - グリフの位置を整数の画素に丸める（3 つとも横に 4 段階のサブピクセル位置を持つ。T4 の Grill）
  - ヒントのあるフォントを、DirectWrite のラスタライザを使わず、輪郭（`GetGlyphRunOutline`）から自前で端数の大きさに描く（DirectWrite は最も近い整数の大きさで描くが、GPUI・Flutter・Avalonia も同じに描き、Windows の他のアプリとも見た目が合う。大きな仕事になる。T10、Issue #215）
    - 行 T3 で図形として描く、プロットより大きい文字には当てはまらない（下の「プロットより大きい文字」）
  - ヒントのあるフォントの送り幅を、描かれる整数の大きさに合わせて丸める（グリフと送り幅は合うが、丸めた大きさで行が伸び縮みし、T4 で避けたレイアウトのずれが戻る。T10、Issue #215）
  - FreeType の full のヒンティング（横も画素に合わせるので、サブピクセル位置と打ち消し合う）と、ヒンティングなし（100 % の画面で横線がぼやける。T4 の Grill）
  - Skia のように、ラスタライズのときに文字色の明るさ別の表を掛ける（アトラスが暗い色用と明るい色用に増え、色を 2 段階に丸める。T4 の Grill）
  - 初めて出るグリフを、今のまま UI スレッドで 1 つずつ描く（GPUI と同じ。最悪のフレームが 431 グリフで 42 ms。4 本のワーカーで 16 ms になる。T5 の Grill）
  - 描けていないグリフを空けて、後のフレームで埋める（UI スレッドは止まらないが文字が後から現れ、比べた 4 つのどれもしない。T5 の Grill）
  - 新しいグリフを `DrawText` の呼び出しごとにまとめる（1 回の呼び出しは数グリフのことが多く、並べる効果が出ない。フレーム全体でまとめる。T5 の Grill）
  - フレームワークが裏で行う仕事（グリフの描画、シェーダのコンパイル）に .NET のスレッドプールを使う（アプリの仕事で埋まると、フレームが待たされる。グリフのワーカーは T5 の Grill、シェーダの変種のコンパイルは PR #268 のレビュー）
  - 1 つのラスタライザをワーカーで共有する（ラスタライザは作業領域を持ち、ロックで直列になる。スレッドごとに 1 つ作る。T5 の Grill）
  - 色のフォントのグリフは、今のまま `DrawText` の中で 1 つずつ描く（作りは簡単だが、初めての絵文字は単色の約 5 倍かかり、絵文字の多いフレームが遅いまま。T5 の Grill）
  - グレースケールの補正を Flutter に合わせる（Impeller は Windows で、どの色の文字にも Skia の黒の文字の表を決め打ちの値で掛け、シェーダで文字の輝度の指数を掛ける。Windows の文字の設定を読まず、GPUI と同じ画素でなくなる。Flutter の白地の縦線の誤差が小さいのは、縦線が薄いためだった。行 T7、Issue #195、PR #196 でオーナー決定）
  - `XylemUI.Text` から DirectWrite を直接呼ぶ（`Text` を Windows の TFM に分けることになる。`IGlyphRasterizer` を `Text` に置き、Windows の実装を Platform.Windows に置いた。T4 の Grill）
  - 色のグリフを Direct2D で、COLRv1 のペイントの木を含む OS のすべての形式で描く（T6 の Grill で一度採った。実装して測ると、COLRv1 は初めて出る絵文字 1 つに 4〜4.6 ms（COLRv0 の 10〜30 倍）、Direct2D と WIC でプライベートメモリが 8.5 MB 増え、§11.3 の目安の 64 MB を超えた。比べた 3 つはどれも画面では COLRv0 だった。行 T9 で、速さとメモリの目途が立ってから入れる。PR #192 で Q11）
  - 色のグリフを Direct2D で、COLRv1 を除く形式で描く（COLRv0 で 0.14〜0.46 ms だが、Direct2D と WIC で 8.5 MB 増える。COLRv0 の層は DirectWrite のカバレッジを CPU で重ねれば描け、増えるのは 0.2〜0.4 MB。PR #192 で Q11）
  - 色の層を GPU で重ねて CPU に読み戻す（GPUI。描くたびに GPU の往復があり、レンダラとラスタライザの間に GPU の連絡が要る。CPU で重ねれば、ラスタライザがアトラスに直接書く今の形のままになる。T6 の Grill）
  - 色のグリフのために、UI スレッドで COM（OLE）を T6 で初期化する（PR #188 のレビューの後に Q8 で決めたが、Q11 で WIC を使わなくなった。UI スレッドの STA は、それを使う最初の行（クリップボード・ドラッグアンドドロップ・UIA の P02b・DD1・P02g）で入れる）
  - COLRv1 のペイントの木を自分で描く（Skia。グラデーション・変換・合成のモードを持つ大きな仕事で、Direct2D が同じものを描く。T6 の Grill）
  - T9 で COLRv1 も描く（Chromium と同じ。比べた 3 つは Windows の出荷されたビルドで描かず、Windows のフォントにも COLRv1 だけのグリフが無い。v1.x の行 T11 にした。T9 の Grill）
  - T9 をまるごと v1.x に送る（Flutter と Avalonia は PNG のビットマップを描けるが、XylemUI では輪郭の無い CBDT のフォントが何も表示されない差が残る。T9 の Grill）
  - PNG のグリフを WIC で読む（最初の 1 回が 3.7〜4.0 ms で、それがフレームにかかり、COM が要る。2 回目からも自前の 2 倍。T9 の Grill）
  - PNG のグリフを最近傍で縮める（Skia と同じ。109 ppem から 16〜24 px に縮めると、ふちがギザギザになり細部が欠けた。T9 の Grill）
  - 色のグリフにも ¼ 画素の 4 段階を作る（Skia。1 画素 4 バイトの大きいグリフでアトラスが最大 4 倍になる。GPUI は整数の画素に置く。T6 の Grill）
  - カラー絵文字を T4 に入れる（RGBA のアトラスと色の層の経路が要る。行 T6 にした。T4 の Grill）
  - Windows で ClearType を使わない（Flutter と同じ。GPUI と Avalonia が使い、Windows の他のアプリに合わない。T2 の Grill）
  - Windows の設定を読まずにいつも ClearType で描く（Avalonia と同じ。利用者が切った設定に従わない。T2 の Grill）
  - Windows の「スクリーン フォントの縁を滑らかにする」を切った設定に従わない（GPUI・Flutter・Avalonia と同じ。利用者が切った設定に従わず、Chromium・Firefox・WPF と違う。T8 の Grill）
  - 縁を滑らかにしない設定でグレースケールで描く（WPF の既定。WPF は自分の文字配置で白黒を描けないためで、XylemUI の形では描けた。T8 の Grill）
  - 白黒のグリフにも ¼ 画素の 4 段階を作る（白黒は ¼ 画素を表せず、試作で位置の誤差が変わらなかった。アトラスのグリフが最大 4 倍。T8 の Grill）
  - 白黒のとき `GDI_CLASSIC` の丸めた送り幅にする（Chromium・Firefox は Skia でこうなる。文字の間隔はそろうが、ずれが行の中で足し合わさり、設定を切り替えるとレイアウトが変わる。XylemUI は間隔が 1 画素の幅でばらつくことを受け入れた。T8 の Grill、PR #200 のレビュー）
  - 白黒のグリフの形を `GDI_CLASSIC` の測定モードで描く（送り幅は変えず、形だけ。Skia と Firefox の組み合わせだが、試作で 3 つの倍率の 12〜20 px で画素が 1 つも変わらなかった。PR #200 のレビュー）
  - 白黒のときも絵文字の層はなめらかに描く（Skia は白黒のとき層もアンチエイリアスしない。T8 の Grill）
  - ClearType のグリフを R8 のアトラスに横 3 倍で入れる（色ごとのカバレッジを読むたびに 3 つのテクセルを読み、ページの形がグレースケールと混ざる。GPUI と同じく RGBA の別のアトラスにした。T2 の Grill）
  - ClearType のページをグレースケールと同じ 1024 px にする（1 枚 4 MB で、1 行のテキストのためにアイドルのプライベートメモリが 9.5 MB 増え、§11.3 の目安の 64 MB を超えた。一辺を半分にして 1 枚のバイト数をそろえ、枚数の上限を 4 倍にした。T2 のレビュー、Q10）
  - ClearType のカバレッジを Skia のように 1 画素 2 バイト（565）で持つ（メモリは半分になるが、色の精度が 5〜6 ビットに落ち、GPUI と同じ画素にならない。T2 のレビュー、Q10）
  - サブピクセル AA（行 T2）を T4 に入れる（デュアルソースのブレンドと RGB のアトラスが要る、別の大きさの仕事。T4 のすぐ後の行にした。T4 の Grill）
  - グループの不透明度を、命令ごとのアルファに掛けるだけにする（GPUI と Avalonia の既定。子が重なる所の色が正しくない。D10 の Grill）
  - 影を、層でぼかして描く（Avalonia は Skia の画像フィルタで、影ごとに層を作る。角丸の矩形の影はシェーダで解析的に描ける。D10 の Grill）
  - 層のテクスチャを毎フレーム作る（試作で、層 1 つにつき CPU が 5〜6 µs 増え、10 個の p95 が 213〜224 µs だった。プールで使い回す。D10 の Grill）
  - 生の GPU に触れる描画の口を、公開の拡張点にする（Avalonia の Skia のリースは `[Unstable]`。GPU を直接使う描画は行 D11 に任せる。D10 の Grill）
  - 描いた命令からヒット領域を作る（Avalonia。判定が描いた命令の数に比例し、背景を描かない部品が当たらない。`DrawingContext.HitRegion` で明示する。R4e の Grill）
  - 自分で描く部品の当たりを、いつもレイアウトの矩形にする（Flutter の `CustomPainter.hitTest` の既定。丸いボタンや描いた形の外に当たる。R4e の Grill）
  - すべてのノードがヒット領域を書く（Flutter は木のすべての箱を試す。一覧が長くなり、飾りのノードが後ろへのポインタを遮る。ハンドラ・ホバー・カーソルを持つノードだけが書く。R4e の Grill）
  - 利用者の描く関数を、無効にされたときだけ呼んで命令を取っておく（Avalonia、Flutter。ノードごとに命令の置き場が要り、§5.0.1 の全体線形再構築と食い違う。R4e の Grill）
  - ヒットテストの項目ごとに、クリップと変換の逆を写して持つ（§7 の最初の案。写す量が多く、上限を超えたクリップの層を組み立て直す。表示リストの状態の番号を持つ。R4e の Grill）
  - ヒットテストの一覧を、`DisplayList` と別のオブジェクトにする（描画と同じ状態の記録で判定するから、角丸や回転した切り抜きでも画素と一致する。分けると状態の記録を写すことになる。GPUI は分けるが矩形で判定する。描画のスレッド、描画のキャッシュ、測って分かる同じフレームのホバーのどれかが来たら考え直す。R4e の Grill。理由は D3 の Grill、Issue #441 で書き直した）
  - 縦と横の倍率が違う変換の中の形を、ほかの形と同じ画素シェーダで描く（回しただけの形も、GPU を使わない描画で 20〜27 % 遅くなった。倍率が違う状態だけが使う組に分けた。Issue #1886）
  - 2 組のシェーダの形が交互に並ぶ所で、重ならない形を並べ替えて 1 つの描く命令にまとめる（GPUI は全部の形を木に入れて重なりを調べ、順番を付けて並べ替える。zed v1.25.3 の `crates/gpui/src/bounds_tree.rs` と `scene.rs`。今は命令を書いた順のまま GPU のバッファへ 1 度で書くので、どの画面でも形ごとの仕事が増える。交互に並ぶ部品は無い。1 回の切り替えは Intel N100 で約 7 µs。Issue #1886）
  - 1 秒待った後に、倍率が違う組のシェーダへ、1 フレームに 1 種類ずつ替える（GPU を使わない描画の一番長いフレームが短くならない。Intel N100 で、2 種類を一度に替えると 31.1 ms、1 種類ずつでも 32.0 ms だった。起動の時に作ったシェーダ 2 つを初めて使うフレームも 29.3 ms かかる。Issue #1886）

---

## プロットより大きい文字（行 T3）

Decision（行 T3。Grill の 1 巡目で、2026-12-23 にオーナーが 4 つの問いを決定し、続けて 5 つ目も決定、Issue #1812。設計書 §5.0.3「プロットより大きい文字」）:
  アトラスのプロット（256 画素）に入らない文字は、輪郭を図形として塗る（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8000875204)）。縁に ClearType を付けない（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8000876515)）。描き方は文字の大きさで替え、小さい文字にある極端に長い 1 字は、その字だけを替える（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8000881563)）。形で作られた絵文字は形のまま塗り、PNG の絵文字は伸ばす（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8000883641)）。Windows で文字の縁の滑らかさを切っている時は、大きい文字も滑らかにしない（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8001222048)）。

Reason:
  Skia と Impeller が、大きい文字をパスで描く。輪郭は大きさによらず 1 つなので、大きさごとの絵を文字のアトラスに持たずに済む。行 R5 の図形の塗りを使える。

Rejected:
  - 1 文字ずつ、実寸の絵を別のテクスチャに作る（GPUI。アトラスのテクスチャを、入る大きさまで 16,384 画素を上限に大きく作る、`crates/gpui_windows/src/directx_atlas.rs` 159〜176 行目。1,000 × 1,000 画素の 1 文字で、グレースケール 1 MB、ClearType 4 MB になり、拡大が動く間は毎フレーム絵を作り直して送る。Issue #1812 の問い 1）
  - 大きい文字の縁にも ClearType を付ける（図形の塗りに、色ごとに縁を計算する仕組みが要る。Skia も Impeller も、パスの文字には付けない。Issue #1812 の問い 2）
  - プロットに入らない字だけを図形にする（「Wi」のような単語の中で、縁の見え方が字ごとに変わる。Issue #1812 の問い 3）
  - 大きい絵文字を、254 画素の絵から伸ばす（500 画素で約 2 倍に伸び、縁がぼける。Skia も、形で描けない物だけをこう描く。Issue #1812 の問い 4）
  - 滑らかさを切った設定の時も、大きい文字だけはいつも滑らかにする（利用者が切った設定に、文字の大きさによって従わないことになる。Skia も、フォントの設定から決める。Issue #1812 の 5 つ目の問い）
  - 距離場（SDF）の絵から描く（Skia では、使う設定の時だけ働き、上限の 324 画素（Mac は 256、Android は 384）を超えるとパスで描く。`src/text/gpu/SubRunControl.cpp` 32 行目付近と `src/text/gpu/SkChromeRemoteGlyphCache.cpp` 535〜549 行目。大きい文字のために、図形の描き方が結局要る）

---

## Interop / Platform

Decision:
  macOS/Windows は OS API 直叩き。Linux は SDL3 + wgpu + 機能別バックエンド。
  C API は `LibraryImport`。Windows の宣言は TerraFX.Interop.Windows を使う。
  消費側の COM（D3D11 / DXGI / DirectWrite）は vtable を unmanaged 関数ポインタで直接呼び、参照カウントを自分で管理する。
  OS から呼ばれる COM は、`[UnmanagedCallersOnly]` の関数の vtable を持つネイティブの構造体（F1 の `IDWriteTextAnalysisSource`）。UIA プロバイダと `IDropTarget` は、その行で作り方を測って決める（§4.4.1）。
  macOS は Obj-C ランタイムを P/Invoke。中継層（shim）は、P/Invoke で書けない API（C のマクロ、`static inline`、可変長の引数、block）だけの例外で、どの OS も同じ規則で判断する（D3 の Grill、Issue #441、行 P06 で決める）。
  OS 側には世代付きの整数IDだけを渡す（`NativeHandleTable`）。
  Core の型は UI スレッドでのみ操作する。公開 API の入口でスレッド ID を検査する。
  ワーカーからは `IUiDispatcher` / 独自 `SynchronizationContext` で UI スレッドへ戻る。
  キューは `ConcurrentQueue`（メッセージと継続を同じキューに積む）。ループは開始時と毎反復の待機の前に取り出し、取り出しは呼んだ時点の件数だけ実行する。同期描画の中では取り出さない。
  `[UnmanagedCallersOnly]` の境界で全例外を捕捉する。
  Windows の IME は TSF（P02c の Grill で決め直した、Issue #506、下の「IME」の節）。
  Vsync 待機中も OS メッセージを多重待機する（Windows: `MsgWaitForMultipleObjectsEx`）。
  同期リサイズ描画は `WM_SIZE` だけで行い、ガード（Core の `SynchronousRenderGuard`、深さで数える）の中で走らせる。入れ子のリサイズはその場では描かず、最新サイズを区間の後に1回描く。アプリのコールバックは描画の後まで遅らせて順に実行する。
  同期リサイズ描画が Present したら `DwmFlush` で合成の回まで待つ（行 RS1、PR #1082 の問い 1・2）。不透明の窓の hwnd のスワップチェーンは `DXGI_SCALING_NONE` で作り、`SetBackgroundColor` に木の後ろの色を渡す（行 RS1、Issue #1104 の問 6）。

Reason:
  Linux の Wayland/X11/D-Bus/AT-SPI を個人が全部直叩きするのは非現実的。
  RCW の解放はファイナライザ任せで、`ResizeBuffers` の前にビューを全て Release する契約を守れない。
  .NET GC はオブジェクトを移動する。長期のピン留めはヒープを断片化させる。
  解放済み `GCHandle` の使用は未定義動作で、stale を検出できない。
  TerraFX は Windows SDK のヘッダから宣言を生成するので、手で書いた宣言の誤り（構造体の配置、vtable の順）が入らない。ランタイムの抽象層を持たず、未使用分はトリミングで消える。
  Win32 ウィンドウはスレッドアフィン、AppKit はメインスレッド専用、Core の型はロックを持たない。
  マネージド例外がネイティブ境界を越えるとプロセスが終了する。
  `CVDisplayLink` はメインスレッドで呼ばれない。
  UI スレッドでの `DwmFlush` は入力遅延を悪化させる。フレームの時計には使わず、同期のリサイズの Present の後に 1 回だけ待つ（伸びた絵を出さないため。行 RS1）。

Rejected:
  - Linux の OS 統合を SDL3 が全部吸収するという前提
  - macOS の frame clock に `CVDisplayLink` を直接繋ぐ
  - マネージドオブジェクトのアドレスやピン留めポインタを `GWLP_USERDATA` に渡す
  - `GCHandle.ToIntPtr` を OS 側の ID として使う
  - Windows のクリップボードを `OpenClipboard(NULL)` で開き、所有の窓を持たない（Microsoft の「OpenClipboard function」のページは、その後の `EmptyClipboard` が所有者を `NULL` にし、`SetClipboardData` が失敗すると書く。Windows 11 build 26300 では、`SetText` の所有の窓の確かめを外した変異でも成功したが、1 台の動きでなく文書の契約に従う。PR #1368）
  - `[ComImport]` の RCW で D3D11 を呼ぶ
  - Windows / Linux に C/C++ の中間 shim を既定で置く（性能でも NativeAOT でも利点が無く、ABI がもう 1 つ増える。Avalonia の Win32・X11・Wayland と GPUI の 3 つの OS は、中継層を置かずに OS を直に呼ぶ。D3 の Grill、Issue #441）
  - Core をスレッドセーフにする（全操作にロック）
  - `PostMessage` の `LPARAM` にマネージド参照を詰める
  - キューを `Channel<T>` にする（非同期の読み手がいない。UI スレッドのループが同期で取り出す）
  - メッセージと `await` の継続を別のキューにする（両者の順序が保てない）
  - 取り出しで、実行中に積まれたものまで実行する（すぐ完了する継続が続くと取り出しが終わらない）
  - 同期リサイズ中に application callback / 新規モーダルループ / `await` 継続の実行を許可する
  - 同期リサイズ中のアプリのコールバックを捨てる（クリックや `Closed` を失う）
  - 入れ子のリサイズを捨てて、次のリサイズか次のフレームに任せる（モーダルループの中ではフレームが来ず、最終サイズが描かれない）
  - `WM_EXITSIZEMOVE` で必ず1回描く（モーダルループの外のリサイズ、たとえば別ウィンドウの描画中のリサイズを拾えない）
  - `WM_SIZING` で描画する（ウィンドウとスワップチェーンはまだ古いサイズ）
  - 不透明の窓のスワップチェーンを `DXGI_SCALING_STRETCH` のままにする（`DwmFlush` の後も、ドラッグの間の画面の絵の 7〜33 % が 1 段伸び、文字が伸び縮みした。行 RS1、Issue #1104 の問 6）
  - `DXGI_SCALING_NONE` にして背景の色を渡さない（遅れて出た絵の右端と下端が黒い帯になった。Issue #1104 の問 6）
  - ガードを Platform に置く（Core の Effect や `await` 継続も同じ判定を使う）
  - `UiMessage` を領域（画像・ファイル・フォント）ごとの基底の型に分ける（型が増えるだけで配り方は変わらない。Avalonia と GPUI も作業の結果を領域の型に分けない。直すのは 1 つの `MessageHandler` を取り合う受け手で、型ごとの登録（`On<T>`）を行 U1 で入れる。D3 の Grill、Issue #441）
  - Tmds.DBus 等のマネージド D-Bus 実装への依存（AT-SPI と通知だけには過大）
  - Win32 / COM の宣言をすべて手書きする（構造体の配置や vtable の順の誤りを、生成された宣言のように防げない）
  - 「外部 DLL ゼロ」を Linux にも約束する（fontconfig / libdbus-1 / glibc は動的依存）
  - OS から呼ばれる COM を source-generated COM（`[GeneratedComClass]`、`StrategyBasedComWrappers`）で書く（インターフェースの属性をリフレクションで読み、NativeAOT のリフレクションの実行時がリンクされて、実行ファイルが 0.43 MB 増えた。F1、Issue #150）
  - Windows の DPI 認識を、アプリのマニフェストだけで宣言する（GPUI。XylemUI はライブラリなので、アプリの .csproj の設定次第になる。`Win32Window` が最初のウィンドウの前に `SetProcessDpiAwarenessContext` を呼ぶ。W1 の Grill、Issue #231）
  - 表示リストが画素の座標を受け取り、倍率を掛けるのは作る側に任せる（倍率を掛ける場所が呼び出しごとに散る。§6.1.1 の「表示リストで画素に合わせる」と合わない。W1 の Grill）
  - 2 つの画素のちょうど中間の辺を、偶数の画素へ丸める（W1 の形で、Avalonia 12.1.4 の `LayoutHelper.RoundLayoutValue` も同じ。画素で割り切れる箱も、置く場所で大きさが変わる。150 % で幅 2 の箱が 2・3・4 画素のどれかになる）、ゼロに近い方へ丸める（GPUI v1.25.3 の `round_half_toward_zero`。WinUI、Chromium と 1 画素ずれ、0 をまたぐ箱の大きさが変わる）、ゼロから遠い方へ丸める（0 をまたぐ箱の大きさが変わる。箱の辺に使う実装は、比べた中に無い）。行 W2、2026-12-23 にオーナーが決定、[Issue #247](https://github.com/YUKIKEDA/XylemUI/issues/247)
  - 中間を大きい方へ丸める計算を、`Floor(x + 0.5f)` にする（命令は 2 つ減るが、2²³ を超える奇数で 1 画素ずれる。行 W2）
  - 中間のすぐ下の値を、許す幅なしで丸める（WinUI と GPUI の形。125 % で、float の最後の桁だけが違う 56.5 と 56.499996 が別の画素になり、スクロールする間に文字が箱に対して 1 画素行き来する。行 W2）
  - 1.5 画素の枠を 1 画素で描く（GPUI は中間をゼロに近い方へ、Chromium は切り捨てる。Issue #247 で決めた辺の丸めと、WinUI と違う）。行 W3、2026-12-23 にオーナーが決定、[Issue #1779](https://github.com/YUKIKEDA/XylemUI/issues/1779)
  - 線の太さをそろえるために、レイアウトの全部の大きさを画素に合わせる（GPUI は書いた長さを、WinUI は測った大きさを丸める。すべての配置が倍率で変わる。線の部品で太さを丸めれば、線はそろう。行 W3、同じ決定）
  - 枠は描く太さだけを丸め、中身は丸めない太さの内側に置く（150 % では、枠に接して地を塗る子が、置く場所の半分で枠の 1 画素を隠す。WinUI・Avalonia・GPUI は中身も丸めた枠の内側に置く）、太さ 0.4 の枠や線を 0 画素にする（WinUI と Avalonia。線が消える）。行 W3、[Issue #1779 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-7995337379)
  - 区切り線の太さだけを描く時に丸め、レイアウトでは論理座標のままの場所を取る（太さ 1 の線の箱は、150 % では置く場所の半分で 1 画素の場所しか持たない。2 画素の線は前か後の兄弟に重なり、切り抜きの端では 1 画素になる。どの辺にそろえても消えない。行 W3、2026-12-23 にオーナーが決定、[Issue #1779 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-7996809476)）
  - 線の印を Core の内部に置き、`Theme.Fluent` に Core の内部を見せる（公開の API は増えないが、アプリや別のテーマが作る線は、125 % や 150 % で太さが場所によって変わったままになる。行 W3、オーナーが決定、[Issue #1779 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-8014176707)）
  - 描く関数の中の線を、印を付けた要素に作り替える（公開の API は増えないが、`Slider` は目盛り 1 つごとに要素が 1 つ増え、レイアウトと描く段の費用が目盛りの数だけ増える）、描く関数の中の線をそろえない（`Slider` の目盛りや `Tabs` の選択の線の太さが、125 % や 150 % で場所によって変わったままになる）。行 W3、オーナーが決定、[Issue #1779 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1779#issuecomment-8014254492)

---

## プラットフォームの契約

Decision（行 PL1 の Grill の 5 巡目でオーナーが決定、Issue #872。設計書 §6.0）:
  Core に、アプリの段（`IPlatformApp`）とウィンドウの段（`IPlatformWindow`）の 2 段の契約を置く。internal のまま `InternalsVisibleTo` で見せ、公開の境界は行 C0 で決める。
  レンダラとフレームの時計は OS のホストの中で組にする。ループ（`Run`・`Quit`・`Wake`）はホストが持つ。
  スケジューラの契約はウィンドウごと、Windows の実装はループごと。OS の設定はアプリの段の 1 つのオブジェクトで、文字の描き方だけウィンドウごと。
  フォントの提供者は UI スレッドに 1 つ。契約はインターフェースと sealed の実装で、前後を測る。ホストはビルド時に RID で選ぶ。
  `HeadlessApp` と本物の窓は、1 つの窓の核（`WindowCore`）を共有する。範囲は Windows が今持つ機能だけ。`UiDispatcher.Current` を Core に足す。
  形（Issue #877 の Grill でオーナーが決定）: Windows のホストは `XylemUI.Platform.Windows` に置き、Rendering.D3D11 を参照する。ホストは属性で名乗り、アプリの Source Generator が登録する。Desktop とホストは `net10.0`。
  クリップボードはアプリの段、IME と a11y は窓の段。ホストは sealed の `WindowCore` にデリゲートを結ぶ。OS の設定のイベントは 1 つ。2 つ目の `OpenWindow` は例外。
  `HeadlessApp` は部品を `IPlatformWindow` にまとめる。`UiDispatcher.Current` は `IUiDispatcher` 型で（PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定。Issue #877 の `UiDispatcher` 型を改めた）、前の値に戻す。ホストの登録は `PlatformHostRegistry`、ホストが 2 つと `Register` の無い型は Generator の診断（XYLEM008・XYLEM009）。`Win32MessageLoop` は静的のまま。

Reason:
  `XylemUI.Desktop` が Windows の型を直に作り、macOS と Linux のホストを差し込む口が無い（行 P04 と P06 の調査）。
  契約のメンバーの引数と戻り値には Core の internal の型がある。C# は、公開のインターフェースが internal の型を見せることを許さない。
  フレームの時計は、Windows ではスワップチェーンに、macOS と Wayland では窓にある。組にしたホストの外には、描き先とスケジューラだけを見せられる。
  Flutter・Avalonia・GPUI は、どれも 2 段で、どれも動的な呼び出しで呼ぶ。契約を通る呼び出しは、フレームか OS の知らせ 1 つに 1 回である。
  行 PL1 の前は、`DesktopWindow` と `HeadlessApp` が `Mount` と根の値を 2 つずつ持ち、行 LC1 と TH1 の根の値をそれぞれに書くことになった。

Rejected:
  - アプリの段の 1 つの `IPlatform` に窓・クリップボード・ダイアログ・スケジューラ・IME・a11y・フォントを並べる（設計書の旧版 §6.0。IME と a11y の adapter は窓に結び付き、ループ・起床・レンダラ・OS の設定が無かった）
  - 契約をいま公開にする、または行 C0 を待つ（メンバーの引数と戻り値に Core の internal の型がある。公開の境界は C0 で決める）
  - 抽象の基底クラスで契約を書く（呼び出しの重さはインターフェースと同じで、単一継承の制約が付く）
  - 静的抽象メンバーの総称のホスト（`XylemApp.Run<THost>()`。呼び出しは特殊化されるが、アプリのコードが OS のホストの型を名指しし、ホストに触れる型がすべて総称になる。3 つのどれもこの形を採らない）
  - 描き先を作る契約をホストと別に持つ（Avalonia の `IPlatformRenderInterface`。OS ごとにレンダラは 1 つで（§5.2）、時計の元が 2 つの契約に分かれる）
  - `IRenderTarget` に `Resize` と時計の取り出しを足して、`XylemUI.Desktop` が組にする（時計の取り出しは、時計が窓にある macOS と Wayland で意味を持たない）
  - OS によらない共通のループを `XylemUI.Desktop` に置き、OS ごとには待つ関数だけを持つ（macOS では `[NSApp run]` がループを持ち、フレームは `CADisplayLink` から来る。3 つとも、ループはプラットフォームが持つ）
  - OS の設定を窓ごとに持ち続ける（3 つとも OS の設定はアプリの段に置く。行 LC1・TH1 の値が窓ごとに増える）
  - ホストを実行時に OS で選ぶ（Avalonia の `AppBuilderDesktopExtensions.cs` 20〜33 行目。すべてのホストのコードがバイナリに入りうる）
  - アプリが OS のホストを名指しする（`XylemApp.Run(new WindowsPlatform(), …)`。アプリのコードが OS によらなくならない）
  - `HeadlessApp` を本物の窓と別のまま保つ（Flutter はエンジンの上の binding でテストする。根の値と `Mount` が 2 つのまま残る）
  - 2 つ目の窓を作る口を行 PL1 で入れる（呼ぶ所が無い。行 MW1 で決める）
  - ダイアログの契約（`IDialogBackend`）を置く（実装が無い。行 D6）
  - `PlatformKind` と `PlatformWindowHandle` を残す（使う所が無い。ヘッドレスとテストのホストに OS の種類が無い）
  - Windows のホストを新しいプロジェクト（`XylemUI.Desktop.Windows`）に置き、Platform は Rendering を参照しない向きを保つ（プロジェクトと `InternalsVisibleTo` の辺が 1 つずつ増える。GPUI の `gpui_windows` も窓とレンダラを 1 つの crate に持つ。Issue #877 の Grill）
  - ホストのアセンブリ自身の `[ModuleInitializer]` で登録する（参照されないアセンブリでは走らない。同じ Grill）、アプリが登録の 1 行を書く（アプリのコードが OS を名指しする。同じ Grill）
  - ホストを `net10.0-windows` のまま残す（ホストを参照するアプリも `-windows` になり、アプリのプロジェクトが OS によらなくならない。同じ Grill）
  - クリップボードを窓ごとに持ち続ける（クリップボードは OS に 1 つ。GPUI と Avalonia はアプリの段。同じ Grill）
  - OS から窓の核への知らせのインターフェースを Core に置く（Flutter の `WindowBindingHandlerDelegate` の形。偽物は 1 つのクラスで書けるが、知らせごとにインターフェースの呼び出しが 1 段増える。同じ Grill）
  - OS の設定の値ごとにイベントを持つ（今の `Win32Window` の形。値が増えるたびにイベントと購読が増える。同じ Grill）
  - ラスタライザの工場を窓（レンダラ）から出す（OS ごとにレンダラは 1 つで、アプリの段で足りる。同じ Grill）
  - 窓が開いている間の 2 つ目の `OpenWindow` を許す（スケジューラの時計が黙って置き換わる。同じ Grill）
  - 窓の核に、ヘッドレスの部品を直に受ける別のコンストラクタを置く（窓の核の入口が 2 つになる。同じ Grill）
  - `UiDispatcher.Current` を具体の型 `UiDispatcher` にする（公開の静的なメンバーから、どのワーカーも `Drain` を呼べてしまう。取り出しと `SynchronizationContext` は、ホストが自分の参照で使う。Issue #877 の Grill で一度採ったのを、PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定 で改めた）、2 度目の差し込みを例外にする（Avalonia の形。`XylemUI.Desktop.Tests` は本物のループをヘッドレスの UI スレッドの上で回す。同じ Grill）
  - `Win32MessageLoop` をインスタンスにする（UI スレッドはプロセスに 1 つで、テストとベンチマークの呼び出しが変わるだけ。同じ Grill）
  - E2E の場面を Windows の部品の上に残す（動かしたコードの `WM_SIZE` の経路を測る場面が無いまま残る。同じ Grill）

---

## 複数ウィンドウ

Decision（行 MW1。Grill の 8 巡目でオーナーが決定、Issue #914。設計書 §6.0.1）:
  一番上の窓の根の Scope は 1 つのアプリの根の Scope の子、持ち主のある窓の根は開いた側の Scope の子。アプリの `Provide` はアプリの根、ロケールと OS の見た目は窓の根。
  Q25 が持ち主のある窓に並べた 3 つは、Scope の親の規則に従うが、作り方が違う。浮いたパネルは `Window` の要素（自分の窓の核と木を持つ）、窓のポップアップは行 P10 で持ち主の木の中の根、ダイアログを窓に出すかは行 B7 の問い（設計書 §6.0.1。行 B7 の Grill の 1 巡目の 5 で、窓に出さないと決まった、Issue #1065）。
  D3D11 のシェーダと状態はデバイスの共有の物に置き、2 つ目の窓でコンパイルしない。窓ごとの時計は、窓ごとのタイマーと 50 ms の期限を持ち、ループは最も早い期限で待つ（PR #921 のレビュー）。
  D3D11 のデバイスはプロセスに 1 つ、スワップチェーンは窓ごと。グリフアトラスも全部の窓で 1 つ（測ってから 2026-12-26 にオーナーが決定。下の「全部の窓で 1 つのグリフアトラス」）。
  一番上の窓は `XylemApp.OpenWindow` が返す `WindowHandle`（`Close`・取り消せる `Closing`・`Closed`）、持ち主のある窓は宣言する要素 `Window(Signal<bool> isOpen, …)`。持ち主を閉じると持ち主のある窓を先に閉じる。UI スレッドだけから呼ぶ。
  終わり方はモード（最後の窓・明示だけ）で、既定は macOS で明示、ほかで最後の窓。
  別の窓に出したポップアップの節は持ち主の窓の AccessKit の木に入れる。DD1 のドラッグはアプリの段に移す。`HeadlessApp` は窓の一覧、開く・閉じる、窓の間のフォーカスを持つ。
  設計の PR で（PR #921 でオーナーが決定）: 持ち主のある窓はロケールと OS の見た目を受け継ぐ。アプリの根の値は始まりの関数の中の `XylemApp.Provide`。`Run` の外の `OpenWindow` は投げる。時計は窓ごと。`Quit` は全部か無しか。アプリの段の動作は `XylemApp.OnAction`。モーダルの窓は行 B7、OS の終了は行 D6 の問い。開く時の位置と状態を持つ。持ち主のある窓の閉じる問いは `OwnedWindowOptions.Closing`。

Reason:
  別ウィンドウのポップアップは開いた側の Context を引く（設計書 §7.3 の Q1、§2.13「ポップアップの中身は、宣言した場所の値を引く」）。窓を独立させると、この約束が窓のポップアップで破れる。
  ハンドラの中から開いた一番上の窓の根を、そのハンドラの Scope の子にすると、ハンドラを登録した部分が作り直されたときに窓まで消える。アプリの根の子にすれば、どこから開いても同じ寿命になる。
  GPUI（`globals_by_type`、zed v1.25.3 の `crates/gpui/src/app.rs` 871 行目）と Avalonia（`Application` の資源）は、アプリ全体の値の置き場を持つ。
  GPUI はデバイスをプラットフォームに 1 つ持つ（`crates/gpui_windows/src/platform.rs` 100・319 行目）。2 つ目の窓を開く時に、もう 1 度シェーダを作らないことが要件である。今の `D3D11Renderer` は、シェーダ・入力の並び・サンプラー・ブレンドの状態をレンダラごとに作る（`src/XylemUI.Rendering.D3D11/D3D11Renderer.cs` 181〜198 行目）ので、デバイスを共有するだけでは足りず、これらをデバイスに 1 つの `D3D11DeviceResources` に移す（PR #921 のレビュー）。共有できるのは、同じデバイスの子だからである。
  macOS のアプリは窓が無くても動き続けるのが習わしで、GPUI の `QuitMode`（`app.rs` 457〜466 行目）と Avalonia の `ShutdownMode` はモードで選ぶ。
  フォーカスを取らないポップアップの窓に adapter を持たせると、その窓はフォーカスのイベントを出せず、メニューを動いても Narrator が黙る。Avalonia はポップアップの根の peer を `Popup` の peer の子にする（12.1.4 の `src/Avalonia.Controls/Automation/Peers/PopupAutomationPeer.cs` 18〜22 行目）。
  ドッキング（行 DK1）でパネルを別の窓へ動かすには、窓をまたぐドラッグが要る。GPUI の `active_drag` はアプリの段にある（`app.rs` 822 行目）。

Rejected:
  - 一番上の窓も持ち主のある窓も、根の Scope を独立させる（Q25 の案 a。窓のポップアップが開いた側の Context を失い、§7.3 の Q1 と食い違う。アプリ全体の値を置く所が無く、アプリの中の言語の切り替えを窓ごとの根の関数に配ることになる）
  - 一番上の窓も宣言する要素だけで開く（Q27 の案 b。Flutter の実験の `RegularWindow`、`packages/flutter/lib/src/widgets/_window.dart` 1551 行目の形。一番上の窓は開いた側より長く生きることが多く、要素の持ち主の Scope に寿命を縛ると、開いた部分を閉じた時に窓も消える）
  - 持ち主のある窓も命令で開く（Q27 の案 a だけ。Avalonia の `Window.Show(owner)`、`src/Avalonia.Controls/Window.cs` 939 行目の形。開閉を Signal で持つ `Popup` と `Dialog` の形と揃わず、開いた側の Scope が破棄された時に閉じる仕組みをアプリが書くことになる）
  - 別の窓に出したポップアップごとに AccessKit の adapter と木を持つ（Q29 の案 b。Flutter 3.47.8 はビューごとに a11y の橋を持つ（`engine/src/flutter/shell/platform/windows/flutter_windows_view.h` 511 行目）。フォーカスを取らない窓はフォーカスのイベントを出せず、メニューを動いても読み上げない）
  - 持ち主のある窓の根で、ロケールと OS の見た目を置き直す（MW1-a。PR #921 でオーナーが決定。部分木を `Localization.Provide` で包んだ所から開いたダイアログが、その部分木でなく窓のロケールで出て、同じ所から開いたポップアップ（§2.13「ポップアップの中身は、宣言した場所の値を引く」）と食い違う）
  - アプリの根に値を置く口を、ほかの形にする（MW1-b。同じ PR）: `Context<T>.Provide(T, Action)` の多重定義で始まりの関数を包む（値はその Provide の Scope に置かれ、後でハンドラから開いた一番上の窓の根はアプリの根の子なので、その値を引けない）、いつでも呼べる文の形の `Provide`（Context の値は Scope を作る時に親のリストの頭を写すので、先に開いた窓に届かず、書く順で結果が変わる。§2.13 が文の形を退けた理由と同じ）、`AppOptions` に値の一覧を持たせる（鍵ごとに型の違う値を 1 つの一覧に入れるには箱に入れる型が要り、`Context<T>` と値の型の一致をコンパイラが確かめない）
  - `XylemApp.Run` の前の `OpenWindow` を許す（MW1-c。同じ PR。Avalonia はライフタイムを作る前の `Window.Show` を許す。XylemUI では、走る前の窓にはフレームの時計もディスパッチャ（§2.12）も無く、アプリの根の Scope もまだ無い。GPUI も `Application::run` のコールバックの中でだけ窓を開ける）
  - すべての窓を 1 つの時計で回す（MW1-d。同じ PR。GPUI の `DwmFlush` のスレッド（zed v1.25.3 の `crates/gpui_windows/src/vsync.rs` 30〜59 行目）、Flutter のエンジンの vsync、Avalonia の描く時計（`Win32Platform.cs` 88 行目）の形。設計書 §2.11 の「遅く描き始めるフレーム」は、Present から表示までと入力から表示までを縮めるために、窓のスワップチェーンのフレーム統計（`GetFrameStatistics` の `SyncQPCTime` と `SyncRefreshCount`）から次のリフレッシュの時刻を求め、その 4 ms 前まで待つ。主ディスプレイの時刻を返す `DwmGetCompositionTimingInfo` は、測る機械で 59 Hz の仮想モニタの時刻になり、60 Hz のパネルの上の窓と合わず、取りこぼしが 590 フレームで 87〜276 回に増えたので退けた。1 つの時計では、リフレッシュレートの違うモニタの窓の 1 つでこの測った契約が守れない。`DwmFlush` で待つ GPUI の時計も、主ディスプレイの合成の時計である）
  - `XylemApp.Quit` で、取り消さなかった窓から閉じる（MW1-e。同じ PR。Avalonia の `TryShutdown`、`ClassicDesktopStyleApplicationLifetime.cs` 201〜211 行目は、取り消さなかった窓を順に閉じ、1 つでも残れば終わりを取り消す。利用者には、終わらないまま一部の窓だけが消えたアプリが残る）、窓に聞かずに終える（GPUI の `quit`、`crates/gpui/src/app.rs` 1231〜1233 行目。保存していない文書の窓が、問いを出せずに消える）
  - アプリの段の動作のハンドラを持たない（MW1-f。同じ PR。どの窓でも効くショートカットを、アプリが窓ごとの根に同じハンドラで付けることになり、付け忘れた窓、たとえば持ち主のある窓で効かない。GPUI は `cx.on_action` を持つ、`app.rs` 2621〜2635 行目）
  - 窓の位置と状態を `WindowOptions` に持たない（MW1-h。同じ PR。行 DK1 の浮いた窓を、前の位置と最大化の状態で開き直せない。持ち主のある窓を持ち主の上に出せない。GPUI の `WindowOptions.window_bounds`（`crates/gpui/src/platform.rs` 2491〜2495 行目）と Avalonia の `Window.Position`・`WindowState`（`Window.cs` 533・435 行目）は持つ）
  - 窓の位置を論理画素の画面の座標で持つ（GPUI の `Bounds<Pixels>` の形。倍率の違うモニタが並ぶと、論理画素の画面の座標は 1 つに決まらない。Avalonia の `Window.Position` は物理画素の `PixelPoint`、`Window.cs` 533 行目。PR #921 でオーナーが決定）
  - 開いた後の位置と状態を読む口を持たない（行 DK1 が浮いた窓の位置を次の起動で戻せない。同じ PR）、全画面を状態に入れない（GPUI の `WindowBounds::Fullscreen` と Avalonia の `WindowState.FullScreen` は持ち、持たないとアプリが Win32 を直に呼ぶ。同じ PR）
  - `XylemApp.OnAction` に `can` を持たせない（メニューとコマンドパレットが、アプリの段の動作を今受けられるかを問えず、受けられない動作の項目が Enabled に見える。行 B1 の `OnActionsOf<T>` は `can` を持つ。同じ PR）
  - 持ち主のある窓の閉じる問いを、窓のハンドルのイベントで受ける（MW1-i。同じ PR。持ち主のある窓は宣言する要素で開き、アプリは `WindowHandle` を持たないので、イベントを付ける相手が無い。`Window` の要素からハンドルを返すと、宣言の形と命令の形が混ざる）

Decision（持ち主のある窓が持つ窓の最小化。[2027-01-02 にオーナーが推奨のとおりに決定](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8305506418)。設計書 §6.0.1「Win32 の持ち主のある窓」、Issue #2537）:
  窓 A が B を、B が C を持つ時、A を最小化すると C も一緒に隠し、戻すと一緒に出す。

Reason:
  利用者は A を片付けたので、A の中から開いた窓だけが画面に残るのは意外な動きになる。掛かりは、最小化と復元の時の OS の呼び出しだけで、フレームには無い。

Rejected:
  - Windows のまま、C を残す（読んだ 3 つは、どれも最小化を OS に任せ、持っている窓を自分では隠さない。WPF v10.0.0 の `Window.cs` 5008 行目の `WmShowWindow` は自分の `Visibility` を書き換えるだけ、Avalonia 12.1.4 の `src/Avalonia.Controls/Window.cs` 680 行目の `HandleWindowStateChanged` は描画を止めるだけ、Qt 6.10.0 の `qwindowswindow.cpp` 2602 行目も描画を止めるだけである。動かしては確かめていない）

Decision（窓の大きさの範囲。2026-12-27 と 2027-01-02 にオーナーがすべて推奨のとおりに決定。[書き方と最大](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8120140150)・[固定の窓](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8120199010)・[開く大きさと最大化](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8285030404)・[開いた後の変更](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8285092860)。設計書 §6.0.1「窓の大きさの範囲」）:
  最小と最大を 1 つの値 `WindowSizeLimits` で渡し、開いた後も変えられる。最大化は最大の大きさで止まる。最小と最大が同じ窓は、最大化のボタンが灰色で押せない。

Reason:
  1 つの値なら、最小と最大の食い違いを 1 か所で調べられる。範囲の外の大きさを残さなければ、利用者が端に触れた時に窓の大きさが急に変わらない。

Rejected:
  - 欄を 1 つずつ並べる（Avalonia の `MinWidth`・`MinHeight`・`MaxWidth`・`MaxHeight` の形）
  - 最小だけを決められるようにする（GPUI の `window_min_size` の形）
  - 窓の中身が収まる大きさから、最小を自動で決める（GTK の形）
  - 固定の窓の最大化のボタンを、押せる見た目のまま残す（押しても何も起きないボタンになる）
  - 開いた後に範囲を変えても今の大きさのまま残し、利用者が次に端を引いた時に合わせる（端に触れた時に、窓の大きさが急に変わる）
  - 最大化している窓が固定になった時、元に戻すボタンもすぐ灰色にする（利用者が窓を元の大きさに戻せなくなる。上流の動きは調べていない）

---

## タイトルバー（行 TB1）

Decision（行 TB1。Grill の 1 巡目と 2 巡目、設計の PR #1012 の問い 1〜27、実装の PR #1066 の問い 1〜7 とレビューの B2・O3・O4 でオーナーが決定、Issue #995。設計書 §6.0.2・§13.1・§13.2）:
  窓ごとに `WindowOptions` で選び、既定は OS のタイトルバー。アプリの木が描き、Core の 4 つの領域の印（Drag・Minimize・Maximize・Close）で `WM_NCHITTEST` に答える。`WS_OVERLAPPEDWINDOW` のまま `WM_NCCALCSIZE` で上の辺を消す。
  `WM_NCHITTEST` のたびに、メッセージの点で最後の表示リストを試す。棒の右クリックのシステムメニューはホストが出す。Mica の窓だけを DirectComposition の premultiplied のスワップチェーンで描く。
  Fluent の棒の高さは、既定の 32 と、アプリが `TitleBarStyle.Height = TitleBarHeight.Expanded` で選ぶ 48 の 2 つにする。ボタンは幅 46 のまま、棒の高さいっぱいにする（2026-12-22 にオーナーが決定、Issue #995 のコメント https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7947453240 と https://github.com/YUKIKEDA/XylemUI/issues/995#issuecomment-7947747934 。PR #1012 の問い 19 の「棒の高さ 32」を改めた。設計書 §13.2「大きさ」）

Reason:
  スパイク（`docs/benchmarks/tb1-title-bar.md`、PR #1010）で、`WM_NCHITTEST` は窓の上でマウスを動かす間に最大 109 回/秒、1 万個の当たりの一覧を後ろから試す答えは実際のメッセージの中で p50 10.6 µs、p99 25.9 µs、0 B だった。点の分の当たりを、そのたびに求めて足りる。
  同じスパイクで、`HTCAPTION` の上の右クリックでは、`WM_NCRBUTTONUP` が届いても `DefWindowProc` はメニューを出さず、窓が `GetSystemMenu` と `TrackPopupMenu` を呼ぶと出た。
  同じスパイクで、`DWMWA_SYSTEMBACKDROP_TYPE` を 2 にした GDI の窓は Mica の素材を出したが、透明度を持たない GDI の文字とボタンは、その上で読めなかった。
  棒の高さ: 検索の欄を置いた sample を動かしたオーナーが「少し小さい」と答えた。WinUI の `TitleBar` は、題だけの時は 32、中身がある時は 48 にする（microsoft-ui-xaml 3f2cbed9 の `controls/dev/TitleBar/TitleBar_themeresources.xaml` 77・78 行目、`TitleBar.cpp` 433〜440 行目）。2 つの名前から選ぶ形なら、決めた 2 つの高さのほかの値を書けない

Rejected:
  - `WM_NCHITTEST` に、最後のマウスの事象の当たりを使い回して答える（2 巡目の 1。GPUI の形、zed v1.25.3 の `crates/gpui/src/window.rs` 2050〜2065 行目が `mouse_hit_test` を読む。メッセージの点でなく 1 つ前のマウスの事象の位置で答えるので、`WM_NCHITTEST` が同じ位置の移動より先に来る時は 1 回古い。スパイクの数では、点ごとに試しても、最大の秒の 109 回/秒 × p50 10.6 µs で 1 秒に 1.16 ms、1,000 Hz のマウスの動きがまとまらずに届くとした上限でも 1 秒に 10.6 ms（1.06%）である（スパイクの記録の「2. 1 回の答えの時間と割り当て」）。使い回す理由になる費用が無い）
  - 棒の右クリックのシステムメニューを `DefWindowProc` に任せる（2 巡目の 2。GPUI と 1 巡目の 5 の形。スパイクで、上の辺を消した `WS_OVERLAPPEDWINDOW` の窓では `DefWindowProc` がメニューを出さなかった）
  - すべての窓を今 DirectComposition のスワップチェーンに移す（2 巡目の 4。GPUI は DirectComposition が使える時は常に使う、`crates/gpui_windows/src/directx_renderer.rs` 135・174 行目。Mica を使わない窓では、Present から表示までの遅れ、起動の時間、メモリ、待てるスワップチェーンの時計（設計書 §2.11 の S7）への影響を測っていない。行 TB1 の Mica の PR で測ってから決める。PR #1082 が測り、不透明の窓を DirectComposition で描くと入力から画面までが p50 で約 11.5 ms 延びたので、Issue #995 の問い 6 で移さないと決めた（2026-12-06）。設計書 §6.0.2「すべての窓を DirectComposition にするか」）
  - Mica の窓を今の不透明のスワップチェーン（`CreateSwapChainForHwnd`、`DXGI_ALPHA_MODE_UNSPECIFIED`）のまま描く（2 巡目の 4。どの比べた実装も使っていない。スパイクで、透明度を持たない描き方（GDI）では Mica の上の文字とボタンが読めなかった。アルファを持たない不透明のスワップチェーンも同じで、描いた画素の透明度を DWM に渡せない、とスパイクの記録の「設計への意味」は読む。D3D11 の flip のスワップチェーンでは試していない）
  - 行 MW1 の実装を行 TB1 より先に入れる（設計の PR #1012 の問い 24、2026-11-29 にオーナーが決定）。§13.3 の「別の行にした機能のページはそれぞれの行で足す」を読めば、G1 は行 TB1 を待たず、順は決まらない。採らないのは、G1 が §13.1 の表の 12 の組をすべて見せ、ナビゲーションの組はタイトルバーを含むので、行 TB1 の部品を欠いた Gallery は Primitives と Theme.Fluent の完成点にならないためである。順は行 TB1 → 行 G1 → 行 MW1
  - 実装の PR 1 の間から、Windows のホストが `TitleBarKind.Custom` を受ける（実装の PR #1066 の問い 1、2026-12-05 にオーナーが決定）。受けると `TitleBar` は `Custom` と答えるのに OS のタイトルバーが残り、PR 3 の棒の部品がボタンを二重に出す。WinUI の `AppWindowTitleBar.IsCustomizationSupported()`、GPUI の `WindowDecorations`、Avalonia の `ExtendClientAreaToDecorationsHint` も、頼んだ形と実際の形を分けて答える。受けるのは、`WM_NCCALCSIZE` と `WM_NCHITTEST` で答えられる PR 2 からである
  - Tooltip のハンドラのうち、押下と離しの 2 つだけに「操作に数えない」の印を付ける（実装の PR #1066 の問い 2）。今効くのはこの 2 つだが、操作に数える種類が後で増えると、Tooltip を付けた棒の文字がクライアント領域に変わる。Tooltip はどのハンドラでもアンカーの操作を自分のものにしない（WinUI の `ToolTipService` と Avalonia の `ToolTip` も見るだけ）ので、6 つすべてに付ける
  - ヘッドレスの `ToggleMaximize` を Windows と同じく積み、後で状態を変える（実装の PR #1066 の問い 3）。ヘッドレスには OS のメッセージの列が無く、積む先を足すとテストが読む前に列を回す手順が要る。Avalonia.Headless の `WindowState` の書き込みもその場で値が変わる
  - モーダルのポップアップが開いている間、棒の `Drag` だけを通す形と、今の歩きのまま棒とボタンを遮る形（設計の PR #1012 の問い 25）。OS のタイトルバーの窓では、窓の中のモーダルが開いていても OS の棒で窓を動かし、最小化し、閉じられるので、モーダルの背景に当たった時は窓の表示リストを試し直して、4 つの印を返す
  - 同期の描画の最中に来た `WM_ACTIVATE` の知らせを、その場で核に渡す（実装の PR #1066 の問い 5 を、レビューの B2 の訂正の後に決め直した。2026-12-05 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1066#issuecomment-7437506880）。この PR から活性の知らせは `WindowControls.IsActive` の Signal を書き、ポップアップを閉じるので、核がフレームの中にいる間に木が変わる。`WM_SIZE` の最大化と同じく `SynchronousRenderGuard.RunOrDefer` で待たせる。問い 5 は、活性の知らせが既に待っているという誤った前提で決めていた
  - モーダルの根に当たったら、点が内容の箱の中でも背景とみなして窓の棒に通す（実装の PR #1066 のレビューの O3、2026-12-05 にオーナーが決定）。窓を埋めるモーダル（`PopupPlacement.Fill`）では内容を入れる箱が押下を受けないので、当たりを持たないダイアログの面の押下が、棒の下でドラッグや閉じるになる。内容の箱の外だけを背景とする
  - `ToggleMaximize` を呼んだ時に `IsZoomed` を読み、`SC_MAXIMIZE` か `SC_RESTORE` を積む（実装の PR #1066 のレビューの O4、2026-12-05 にオーナーが決定）。ループが走る前に 2 回呼ぶと 2 回とも最大化になり、最小化している窓では `IsZoomed` で前の状態を読めない。窓が自分に要求を積み、処理する時に状態（最小化している時は配置の `WPF_RESTORETOMAXIMIZED`）を読んで決める
  - 題と中身を分けて受け、中身があれば部品が自分で 48 に変える（WinUI の `TitleBar` の形、`TitleBar.cpp` 433〜440 行目。Issue #995 のコメント 7947453240 の選択肢）。今の `Fluent.TitleBar` の中身は題も含めて 1 つの要素なので、題と中身を分ける公開の形の変更が要る。決めたのは、アプリが選ぶ形である
  - いつも 32 のまま（PR #1012 の問い 19 の値。同じコメントの選択肢）。検索の欄などを置いた棒が WinUI より低く、オーナーが「少し小さい」と見た
  - `Height = 48` のように数値で書く（Issue #995 のコメント 7947747934 の選択肢）。32 と 48 のほかの値も書けてしまい、決めた 2 つの高さに留まらない。名前は WinUI の `TitleBarCompactHeight` と `TitleBarExpandedHeight` に合わせた

---

## URI を開く口（行 PL2）

Decision（行 PL2 の Grill の 1 巡目と 2 巡目でオーナーが決定、Issue #1064 の Grill の記録 https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7437794232 。問い 12 と 13 は、その後のコメントで決定。設計書 §6.0「URI を開く口」・§4.8・§13.1）:
  アプリの段の `IPlatformApp` に `Task<bool> LaunchUriAsync(Uri uri)` を足す。相対の URI と `file:` は OS に渡さずに `false` を返し、OS が開けなかった時も投げずに `false` を返す。アプリと部品には、公開の `IUriLauncher` を Reactive Context の鍵 `UriLauncher.Current` で渡す（行 PL3 で、ファイルを開く口と選んで示す口を足し、名前を `ILauncher` と `Launcher.Current` に改めた。下の「ファイルを開く口と選んで示す口（行 PL3）」）。
  Windows は TerraFX の `ShellExecuteExW` を直に呼ぶ。呼ぶたびに `SetApartmentState(ApartmentState.STA)` で COM の STA にした新しいスレッドで呼び、UI スレッドでは呼ばない（問い 13）。 HyperlinkButton と文の中のリンクは、URI を受ける多重定義を持つ。ファイルとフォルダを開く口は行 PL3 に分ける。扱うアプリの無いスキームは OS に任せ、「アプリの選択」の窓が出て `true` を返す（設計の PR #1071 の問い 12、https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438618960）。

  `System.Diagnostics.Process` と `ProcessStartInfo` を、`src/` のすべてのライブラリで禁じる（`XylemUI.Platform.*` と `XylemUI.Testing` も含む）。新しい `BannedSymbols.Library.txt` に載せ、`Directory.Build.props` で `src/` のすべてのプロジェクトに付ける。`tests/` と `benchmarks/` は禁じない。道具や別のプロセスを起こすのに使っているからである（設計の PR #1071 の問い 14、https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7439111389）。

Reason:
  比べた 4 つ（Avalonia 12.1.4、GPUI（zed v1.25.3）、Flutter 3.47.8 と url_launcher 6.3.3、WinUI）は、どれも URI を開く口をアプリに開いている。Avalonia（`ILauncher.LaunchUriAsync`）と WinUI（`Launcher.LaunchUriAsync`）は `bool` の非同期の結果で、失敗を例外にしない。`file:` を拒むのは WinUI の `HyperlinkButton.NavigateUri` と `Hyperlink.NavigateUri` の形で、ShellExecute はファイルのパスや実行ファイルも開くので、URI だけを受ける口からファイルを開けないようにする。
  スパイク（Issue #1064、NativeAOT Release）で、UI スレッドの上の `ShellExecuteExW` は、プロセスで 1 回目が中央値 308.8 ms、2 回目からが中央値 9.45 ms 止めた。スレッドを作る形で UI スレッドが止まるのは、1 回目が 0.94〜2.20 ms、2 回目からが中央値 0.223 ms だった。

Rejected:
  - 値を返さない（GPUI の `open_url`、`crates/gpui/src/app.rs` 1809〜1811 行目）。HyperlinkButton の外で開くアプリが、開けなかったことを知れない
  - OS の失敗を例外にする（url_launcher_windows 3.1.7 は `SE_ERR_NOASSOC` のほかを `PlatformException` にする、`url_launcher_plugin.cpp` 126〜139 行目）。呼ぶ側の `Link` も捕まえて `false` に揃えている（url_launcher 6.3.3 の `lib/src/link.dart` 123〜130 行目）
  - 絶対の URI なら何でも開く（Avalonia の `BclLauncher` は `IsAbsoluteUri` だけを見る、`src/Avalonia.Base/Platform/Storage/FileIO/BclLauncher.cs` 14 行目。GPUI も空かどうかだけを見る）。`file:///…/x.exe` を開くと、プログラムが動く
  - `http`・`https`・`mailto` だけを許す。`ms-settings:` やアプリ独自のスキームを開けず、比べた 4 つのどれにも無い制限である
  - アプリが許すスキームを狭める許可リストを持つ。比べた 4 つのどれも持たない（Issue #1064 の問い 4 でオーナーが決定）
  - ファイルとフォルダを開く口を同じ行で入れる（Avalonia の `LaunchFileAsync`）。引数がパスか保存場所の型になる別の機能で、行 PL3 に分けた
  - 契約を internal のままにし、部品だけが `UiTree` から引く（今のクリップボードの形）。アプリが自分のボタンやメニューから開けない
  - 静的な差し込み口や公開の静的なメソッドにする（WinUI の `Launcher`、Flutter の `launchUrl`）。テストが偽物を木の一部にだけ置けず、並列のテストとぶつかる
  - `Process.Start`（`UseShellExecute = true`）で開く（Avalonia の形）。`Process` は NativeAOT の実行ファイルに約 286 KB を足した（F1 の map、`.cursor/rules/aot.mdc`）
  - `Process` を禁じず、設計とレビューで止める（問い 14 の (b)）。分析器が止めないので、`ShellExecuteExW` の代わりに `Process.Start` を書く道が残る
  - `Process` を今の `BannedSymbols.txt`（エンジンだけ）に足す（問い 14 の (c)）。この表は `XylemUI.Platform.*` と `XylemUI.Testing` を外すので、起動のコードを書く所のホストが外れたままになる
  - HyperlinkButton が開いた結果を受ける `Action<bool>` を持つ（比べた 4 つのどれにも無い）。結果を見たいアプリは `Launcher.Current`（行 PL2 の名前は `UriLauncher.Current`）を自分で呼ぶ
  - HyperlinkButton に押したことの印（Avalonia の `:visited`）を付ける。WinUI の HyperlinkButton も持たない（宣言するプロパティは `NavigateUri` だけで、見た目の状態は `Normal`・`PointerOver`・`Pressed`・`Disabled` の 4 つ）
  - 扱うアプリの無いスキームを、先に `HKEY_CLASSES_ROOT\<scheme>` の `URL Protocol` の値で調べ、無ければ窓を出さずに `false` を返す（url_launcher_windows 3.1.7 の `canLaunchUrl` の形、`url_launcher_plugin.cpp` 84〜101 行目）。Windows が「アプリの選択」の窓で扱うアプリを選ぶ道を消し、パッケージのアプリが登録したプロトコルがそこに出るかを確かめていない。比べた 3 つの `ShellExecute` の呼び出しは、窓を出して成功を返す形である（設計の PR #1071 の問い 12、https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438618960）
  - UI スレッドで同期に呼ぶ（Avalonia の `BclLauncher` と url_launcher_windows の形）。上のとおり、2 回目からでも中央値 9.45 ms、最大 16.45 ms 止め、1 回目は約 300 ms 止める
  - スレッドプールで呼ぶ（GPUI の形、`crates/gpui_windows/src/platform.rs` 791〜797 行目）。そのスレッドで COM を STA に初期化できず、Microsoft Learn の `ShellExecuteW` の勧めに外れる
  - ランタイムが初期化しないネイティブのスレッドを `CreateThread` と `UnmanagedCallersOnly` で作り、その上で `CoInitializeEx(COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE)` を呼ぶ。.NET のスレッドは走り出す時に MTA に初期化されて、この呼び出しが `RPC_E_CHANGED_MODE` で失敗するので、印を付けるにはこの形しかない。`COINIT_DISABLE_OLE1DDE` は OLE1 の DDE サーバーとの互換だけに効き、URI を開く流れには関わらない。逆 P/Invoke でランタイムにつなぐ経路とその検証が増える。`SetApartmentState(ApartmentState.STA)` の .NET のスレッドにした（.NET の `Process` と同じ形。設計の PR #1071 の問い 13、https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7438784395）
  - STA のスレッドを 1 つ持ち続けて使い回す。呼ばない間もスレッドとそのスタックを持ち、作るたびに UI スレッドが払うのは中央値 0.223 ms だった

## ファイルを開く口と選んで示す口（行 PL3）

Decision（問い 1〜10 は行 PL3 の Grill の 1 巡目でオーナーが決定、Issue #1093 の Grill の記録 https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7454487130 。問い 11〜25 は設計の PR #1098 の 2 巡目で、2026-12-06 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455055120 。設計書 §6.0「ファイルを開く口と選んで示す口」・§2.13）:
  行 PL2 の `IUriLauncher` に `Task<bool> LaunchFileAsync(string path)`（ファイルとフォルダを OS の既定のアプリで開く）と `Task<bool> RevealPathAsync(string path)`（親のフォルダを開いてその項目を選ぶ）を足し、名前を `ILauncher` と鍵 `Launcher.Current` に改める（問い 1・3）。パスは `string` の完全修飾のパスで、`Path.IsPathFullyQualified` が `false` なら OS に渡さずに `false` を返す（問い 2）。選ぶのは 1 つのパス（問い 4）。実行ファイルも拒まない（問い 5）。開く動詞は `NULL`（既定の動詞、問い 6）。
  Windows は、呼ぶたびに `SetApartmentState(ApartmentState.STA)` の新しいスレッドで、`ShellExecuteExW` か `SHParseDisplayName`・`SHOpenFolderAndSelectItems`・`ILFree` を呼ぶ（問い 7）。選ぶ呼び出しが失敗し、パスがある時は、親のフォルダを開くだけにする（問い 8）。macOS は `NSWorkspace` の `openURL:configuration:completionHandler:` と `selectFile:inFileViewerRootedAtPath:`、Linux は `xdg-open` と、v0.5 からポータルの `OpenFile` と `OpenDirectory`（問い 9）。テストはオーナーの画面に窓を出さず、本物の `SHOpenFolderAndSelectItems` は実装の PR で 1 回だけ手で確かめる（問い 10）。
  設計の PR #1098 の 2 巡目: 関連付けの無いファイルは OS に任せ、戻り値は実装の PR の手での確かめで読む（問い 11）。どちらも `Task<bool>` で、失敗は投げずに `false`、投げるのは `null` と UI スレッドの外から呼んだ時だけ（問い 12）。Linux で選べない時はフォルダでも親を開く（問い 13）。`HeadlessLauncher` はメソッドごとの一覧 `LaunchedFiles`・`RevealedPaths` に記録し、3 つのメソッドで 1 つの `Result` を返す（問い 14・15・25）。拒む判定は Core の 1 つの関数（問い 16）で、パスがあるかは先に調べない（問い 17）。開く口は `SEE_MASK_FLAG_NO_UI` と `SW_SHOWNORMAL`（問い 18・19）、示す口は完全な PIDL を 1 つ作って `cidl` を 0 にし（問い 20）、ドライブの根で選べなければ `false`（問い 21）。macOS の示す口は .NET のスレッドプールで呼ぶ（問い 22）。テストの扱い手は `rundll32.exe kernel32.dll,GetCurrentProcessId`、継ぎ目は関数を受ける internal の多重定義（問い 23・24）。
  設計の PR #1098 の 3 巡目（行 PL2 の節に残っていた「提案」。2026-12-06 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962 ）: `LaunchUriAsync` の動詞は `open` のまま（問い 27）。起動のスレッドは背景のスレッド（問い 28）。Linux の `xdg-open` には、Wayland で活性化のトークン（`XDG_ACTIVATION_TOKEN`）を渡す（問い 29）。根に置く `ILauncher` はホストと別の `PlatformLauncher`（問い 30）。`HeadlessApp.Launcher` が `HeadlessLauncher` を持って根に置く（問い 31）。

Reason:
  比べた 4 つ（Avalonia 12.1.4、GPUI（zed v1.25.3）、Flutter 3.47.8 と url_launcher 6.3.3、WinUI）は、どれも URI とファイルを 1 つの口に並べる。GPUI は `reveal_path(&Path)` と `open_with_system(&Path)` で文字列のパスを受け、示すのは 1 つのパスで、選べなければ親のフォルダを開く（`crates/gpui_windows/src/platform.rs` 1490〜1529 行目）。ShellExecute は、パスの無い名前を今のディレクトリから探し、URI の文字列も開くので、完全修飾のパスに絞る。
  設計の前のスパイク（Issue #1093、`docs/benchmarks/pl3-design.md`）で、UI スレッドの上の呼び出しは 開く口（`ShellExecuteExW`）が 2 回目からでも中央値 48.1 ms、示す口（`SHOpenFolderAndSelectItems`）が新しい窓を開く 2 回目からで中央値 378.0 ms、UI スレッドを止めた。スレッドを作る形で UI スレッドが止まるのは、2 回目からの中央値で 0.341 ms（開く口）と 0.663 ms（示す口）だった。

Rejected:
  - `IUriLauncher` の名前のまま、メソッドを足す（問い 1 の (b)）。URI でない物を開くのに、型の名前が「URI」になる
  - 別の公開のインターフェース（`IFileLauncher`）と別の鍵を足す（問い 1 の (c)）。比べた 4 つのどれも、OS の同じ仕組み（Windows では ShellExecute）を 2 つの口に分けず、窓が根で置く鍵が 2 つになる
  - `FileSystemInfo`（`FileInfo` と `DirectoryInfo`）で受ける（問い 2 の (b)、Avalonia の拡張メソッドの形、`src/Avalonia.Base/Platform/Storage/ILauncher.cs` 43〜68 行目）。呼ぶたびにオブジェクトを割り当て、Avalonia の拡張は `false` にする前に `Exists` で OS に問い合わせる
  - `file:` の `Uri` で受ける（問い 2 の (c)、url_launcher の形）。行 PL2 の問い 4 で `LaunchUriAsync` は `file:` を拒むと決めたので、同じ型で別のメソッドにすると、どちらで開くかを型が区別しない
  - 保存場所の型を新しく作る（問い 2 の (d)、Avalonia の `IStorageItem`、WinUI の `IStorageFile`）。行 D6 のファイルダイアログが返す型と一緒に決める物で、この行で先に決めると、行 D6 の選択肢を狭める
  - ファイルとフォルダを `LaunchFileAsync` と `LaunchFolderAsync` に分ける（問い 3 の (b)、WinUI の形）。呼ぶ前にどちらかを OS に問い合わせる処理が要り、GPUI と Avalonia は分けない
  - 名前を `LaunchPathAsync` にする（問い 3 の (c)）。比べた 4 つのどれにも無い名前になる
  - 選んで示すパスの一覧を受ける（問い 4 の (b)、WinUI の `FolderLauncherOptions.ItemsToSelect`、`SHOpenFolderAndSelectItems` の `apidl`、macOS の `activateFileViewerSelecting(_:)`）。`SHOpenFolderAndSelectItems` と WinUI は 1 つのフォルダの中の項目だけを選び、macOS は複数の窓を開くことがあり（Apple の文書、「opens one or more windows」）、ポータルの `OpenDirectory` は 1 つずつしか示せない。別のフォルダの項目が混ざった時の決まりが OS ごとに違う
  - `AssocIsDangerous` が TRUE を返す種類を、OS に渡さずに `false` にする（問い 5 の (b)、WinUI の `LaunchFileAsync` の形）。Avalonia、GPUI、url_launcher は拒まず、エクスプローラのダブルクリックで開ける物を開けなくなる。ファイルの一覧を持つアプリ（zed の「既定のアプリで開く」、`crates/project_panel/src/project_panel.rs` 4162〜4166 行目）が、利用者の意図した操作をできない。危険な種類には、ShellExecuteEx のゾーンの確認が残る
  - 既定は拒まず、拒むかをアプリが選ぶ引数を足す（問い 5 の (c)）。比べた 4 つのどれにも無い引数になる
  - 動詞を `open` にする（問い 6 の (b)、GPUI と url_launcher_windows の形）。`open` と既定の動詞が違う種類では、ダブルクリックと違う操作になる
  - UI スレッドで同期に呼ぶ（問い 7 の (b)、Avalonia の形）。設計の前のスパイクで、開く口は 2 回目からでも中央値 48.1 ms、示す口は新しい窓を開く呼び出しで中央値 378.0 ms 止めた（`docs/benchmarks/pl3-design.md`）
  - 示す口だけ UI スレッドで呼ぶ（問い 7 の (c)、WinUI の `LaunchFolderPathAsync` は ASTA の UI スレッドから呼ぶ決まり）。`SHOpenFolderAndSelectItems` は、UI スレッドで新しい窓を開く呼び出しが 313.2〜758.8 ms 止めた
  - 関連付けの無いファイルを、先に `AssocQueryStringW` で調べて `OpenWith.exe` なら `false` にし、OS に渡さない（設計の PR #1098 の問い 11）。行 PL2 の問い 12 で退けた、URI のスキームを先に調べる形と同じで、Windows が「このファイルを開く方法を選んでください」の窓で扱うアプリを選ぶ道を消す。Avalonia 12.1.4 の `BclLauncher.LaunchFileAsync` も調べずに渡す（`src/Avalonia.Base/Platform/Storage/FileIO/BclLauncher.cs` 22〜36 行目）
  - 何も返さない（設計の PR #1098 の問い 12 の (b)、GPUI の `reveal_path`・`open_with_system`、zed v1.25.3 の `crates/gpui/src/platform.rs` 454・455 行目）。アプリが失敗を利用者に知らせられず、macOS の `BOOL` と Windows の `HRESULT` を捨て、同じ `ILauncher` の `LaunchUriAsync` と決まりが違う
  - OS の失敗を例外にする（設計の PR #1098 の問い 12 の (c)、url_launcher_windows 3.1.7 の `windows/url_launcher_plugin.cpp` 126〜139 行目）。呼ぶたびに `try` が要り、行 PL2 の問い 2 で URI について同じ形を退けたので、1 つのインターフェースに 2 つの決まりが混ざる
  - Linux で選べない時、フォルダならそのフォルダ自身を開く（設計の PR #1098 の問い 13 の (b)、GPUI の `crates/gpui_linux/src/linux/platform.rs` 1204〜1208 行目）。ポータルの代わりの形と違い、選べない時だけ示したフォルダの中が見えて、ほかの OS と見え方がそろわない
  - ヘッドレスで、3 つのメソッドの呼び出しを 1 つの一覧に呼んだ順に記録する（設計の PR #1098 の問い 14 の (b)）。行 PL2 の `Launched` の形を変えるか同じ URI を 2 か所に記録することになり、今のテストでメソッドをまたいだ順を要る物は無い
  - ヘッドレスで、ファイルの 2 つのメソッドを記録しない（設計の PR #1098 の問い 14 の (c)、Avalonia の `NoopLauncher`、GPUI の `unimplemented!()`）。層 5 のテストが、アプリが正しいパスで呼んだことを確かめられない
  - ヘッドレスの返す値をメソッドごとに分ける（設計の PR #1098 の問い 15 の (b)）。欄が 3 つになり、今の部品とテストで、メソッドごとに違う値を要る物は無い
  - パスを拒む判定を起動の口の実装ごとに書く（設計の PR #1098 の問い 16 の (b)、Avalonia の `BclLauncher.CanOpenFileOrDirectory`、`BclLauncher.cs` 38 行目）か、ヘッドレスでは拒まない（同 (c)）。本物のホストとヘッドレスで拒むパスがずれても、テストが見つけられない
  - パスがあるかを先に `File.Exists`・`Directory.Exists` で調べる（設計の PR #1098 の問い 17 の (b)、Avalonia の `ILauncher.cs` 43〜68 行目）。OS は無いパスを窓を出さずに断り（スパイクで `0x80070002`、11.9 ms）、調べた後に消えるファイルでは OS の答えの道が残る
  - 開く口に `SEE_MASK_FLAG_NO_UI` を付けず、Windows に誤りの窓を出させる（設計の PR #1098 の問い 18 の (b)）。問い 12 の `false` と、アプリの知らせが二重になりうる。.NET の `Process` の既定（Avalonia）は付ける
  - `nShow` を `SW_SHOWDEFAULT` にする（設計の PR #1098 の問い 19 の (b)、GPUI の `crates/gpui_windows/src/platform.rs` 1477 行目）。アプリを起こしたプログラムの `STARTUPINFO` に、開いた先の見え方が引きずられる
  - 親のフォルダと項目を別々に PIDL にして渡す（設計の PR #1098 の問い 20 の (b)、GPUI の `platform.rs` 1490〜1529 行目）。解析と放す PIDL が 2 つになり、親の無いパスで呼べない。複数の項目は問い 4 で退けた
  - ドライブの根で選べない時に、根そのものを開く（設計の PR #1098 の問い 21 の (b)）。根だけ「中」を見せ、比べた中にこの形は無い。GPUI は何も開かない。問い 21 の前提（根では選ぶ呼び出しが失敗する）は、実装の PR #1102 の手での確かめで実測と違った（「PC」が開いて `C:` を選び、`true`）。問い直しでは、根そのものを開く形（同 (c)）を再び退けた（[決定](https://github.com/YUKIKEDA/XylemUI/pull/1102#issuecomment-7459247344)、(a) シェルに任せる）
  - 親の無いパスは OS に渡さず、何も開かずに `false` を返す（実装の PR #1102 の問い 21 の問い直しの (b)。GPUI の `open_target_in_explorer` と同じ結果）。根は OS が「PC」で選べた（実測）ので、OS が示せる物を入口で断ることになる。判定が 1 つ増え、`false` が「OS が断った」と「XylemUI が断った」の 2 つの意味を持つ。GPUI の結果は、親と項目を別々に PIDL にする作り（問い 20 で退けた）から来ている
  - macOS の示す口を、呼ぶたびに新しいスレッドで呼ぶ（設計の PR #1098 の問い 22 の (a)）か、UI スレッドで呼ぶ（同 (c)）。新しいスレッドを作る理由（COM の STA）は macOS に無く、UI スレッドは Finder の窓を開く間止まる
  - テストの扱い手を、受け取ったパスを書くテストの実行ファイルにする（設計の PR #1098 の問い 23 の (b)）か、本物の `ShellExecuteExW` を呼ばない（同 (c)）。前者は作って置く物が増え、後者は TerraFX の呼び出しの書き方の誤りを見つけられない
  - テストの継ぎ目を、OS の呼び出しをまとめた internal のインターフェースにする（設計の PR #1098 の問い 24 の (b)、url_launcher_windows の `windows/system_apis.h` 9〜35 行目）。行 PL2 の `Start` の関数の形と 2 つの形が並ぶ
  - ヘッドレスの一覧の名前を `LaunchedFiles` と `Revealed` にする（設計の PR #1098 の問い 25 の (a)）。`Revealed` にメソッドの名詞（Path）が無く、テストを書く人がメソッドから欄を探しにくい
  - `LaunchUriAsync` の動詞を `NULL` にする（設計の PR #1098 の 3 巡目の問い 27 の (b)。決定は (a)（3 巡目の問い 27。コメント https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962 ）、Avalonia の `BclLauncher.cs` 62〜72 行目）。URI を ShellExecute に直に渡す GPUI（`crates/gpui_windows/src/platform.rs` 1468〜1488 行目）と url_launcher_windows は `open` で、ファイルで `NULL` にした理由（種類ごとの既定の動詞）は URI に当たらない
  - 起動のスレッドを前のスレッドにする（設計の PR #1098 の 3 巡目の問い 28 の (b)。決定は (a)（3 巡目の問い 28。コメント https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962 ））。OS の呼び出しが長く止まると、アプリの終わりがそれだけ遅れ、終わる前に積んだ結果は走らない（§2.12）
  - Linux の `xdg-open` に活性化のトークンを渡さない（設計の PR #1098 の 3 巡目の問い 29 の (b)。決定は (a)（3 巡目の問い 29。コメント https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962 ）、Avalonia の `BclLauncher.cs` 44〜58 行目）。コンポジタによっては開いた窓が前に出ない。GPUI は渡す（`crates/gpui_linux/src/linux/platform.rs` 1128〜1137 行目）
  - ホストが `ILauncher` も実装し、ホストそのものを根に置く（設計の PR #1098 の 3 巡目の問い 30 の (b)。決定は (a)（3 巡目の問い 30。コメント https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962 ））。アプリが `IDisposable` に変えてホストを捨てられ、GPUI と Avalonia も起動の口をホストと分ける
  - `HeadlessApp` に起動の口を持たせず、テストが `Provide` で置く（設計の PR #1098 の 3 巡目の問い 31 の (b)。決定は (a)（3 巡目の問い 31。コメント https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7455148962 ））。置き忘れたテストでは `Launcher.Current` の `Use` が投げ、GPUI と Avalonia のテストの場は何も置かずに起動の口が働く
  - 選べなければ `false` を返し、何も開かない（問い 8 の (b)）。比べた中で、この形をとるものは無い。GPUI もポータルも、親のフォルダを開く
  - macOS の開く口を `open` のプロセスにする（問い 9 の (b)、GPUI の `crates/gpui_macos/src/platform.rs` 1043〜1061 行目、Avalonia の `BclLauncher.cs` 60〜74 行目）。`Process` は禁じてあり、結果も「プロセスが起きた」ことしか分からない
  - Linux の示す口を v0.4 では出さず（`false` を返し）、v0.5 から入れる（問い 9 の (c)）。GPUI もポータルも、選べない時は親のフォルダを開く形で、何もしない形はとらない
  - 示す口でパスの形をそろえない（実装の PR #1102 の問 1 の (a)。決定は (b)、https://github.com/YUKIKEDA/XylemUI/issues/1093#issuecomment-7456642255 ）。CI の runner で `SHParseDisplayName` は `/` の区切りと `\\?` 付きのパスを解析せず、開く口は同じパスを開いたので、同じ `ILauncher` の 2 つのメソッドで同じパスの結果が食い違う。両方の口の入口でそろえる（同 (c)）は、開く口が今のまま開くので変える理由が無い
  - パスの形の振る舞いを期待値として固定せず、ホストがパスを変えずに渡すことだけを確かめる（実装の PR #1102 の問 2 の (b)）。Windows の版で OS の振る舞いが変わっても、テストが見つけられない
  - レジストリに書くテストを手元のゲートでも走らせる（実装の PR #1102 の問 3 の (a)）か、レジストリに書かない形に作り直す（同 (c)）。前者は開発者の機械のファイルの関連付けに触れ、後者は本物の `ShellExecuteExW` が種類の扱い手で開く道を確かめられない
  - テストで本物の `SHOpenFolderAndSelectItems` を呼び、`IShellWindows` で開いたエクスプローラの窓を探し、`IFolderView` で選んだ項目を確かめてから閉じる（問い 10 の (a)）。`./build.ps1` のテストのたびに、オーナーの画面にエクスプローラの窓が出る。オーナーは、テストでオーナーの画面に窓を出さないと決めている

---

## アプリから使うクリップボード（行 PL4）

Decision（[Issue #2090 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2090#issuecomment-8096779318) と [PR #2113 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034) でオーナーが決定。設計書 §6.0「アプリから使うクリップボード」）:
  `IClipboardBackend` を `IClipboard` に改め、鍵 `Clipboard.Current` でアプリに渡す。画像は `SetImage(image, text, html)` と `ClipboardImage.FromPixels` で書き、コピーした時にすぐ書く。

Why:
  WinUI・Avalonia・Flutter・GPUI のどれにも、アプリから文字を書く口がある。画像は WinUI・Avalonia・GPUI にある。形を `Launcher.Current` にそろえると、テストが木の一部に偽物を置ける。

Rejected:
  - 名前を `IClipboardBackend` のままにする。アプリの作り手が使う型の名前として、内部の裏側に見える
  - `SetImage` が `ImageSource` を受ける。`ImageSource` はファイルや埋め込みのリソースも指すので、`SetImage` が UI スレッドでファイルを読むことになる。自分で描いた画素も渡せない
  - 貼られた時に初めて画像を作る（Avalonia の形、`ClipboardImpl.cs` 71 行目と `OleDataObjectHelper.cs` 370〜451 行目）。Windows では、`WM_RENDERFORMAT` の時に UI スレッドで作ることになり、貼る側のアプリも待つ。アプリが終わる時は、残りの形を全部作ってから終わる。形はどれも元の画素から作れるので、先に書く費用は、その分のメモリと時間だけである

## 開発者向け API

Decision:
  スタイルは `Element` の拡張メソッドで、ノードに直接書き込む。Signal 版は Binding 層に繋ぐ。
  疑似状態はノードのビットフラグ。疑似状態で変えられるのは Paint 系のプロパティだけ（`PaintStyle` 型で強制）。
  Context はノード作成時に1度だけ解決する静的な仕組み。変化させたい値は Signal を Provide する。
  MVVM 互換レイヤーは v1 では提供しない（D3 の Grill、Issue #441、オーナーが決定）。v1.0 の後の行 MV1 で作る。
  `Text` は `Func<string>`（簡便版）と `TextBuilder`（ノードの char バッファへ直接書く、補間文字列ハンドラ付き）の2つ。
  Block は margin collapsing・float・inline formatting context を持たず、常に border-box。

Reason:
  チェーンごとに中間オブジェクトを作るとアロケーションが増える。
  疑似状態でレイアウトが変わると、ホバーのたびに Layout が走る。
  Context の値に変更通知を持たせると、Reactive graph とは別の伝播経路ができる。
  CSS の歴史的挙動は人間にも AI にも結果を予測しにくくする。
  MVVM は要件に無い。Flutter と GPUI も MVVM の層を持たない。利用者は、`PropertyChanged` を購読して `Signal.Set` を呼べば、公開の API だけでつなげる。

Rejected:
  - XAML / CSS / スタイル文字列
  - 疑似状態ごとに Signal を作る
  - 疑似状態でサイズ・パディングを変えられるようにする
  - Context の値そのものを reactive にして子孫へ通知する
  - `INotifyPropertyChanged` / CommunityToolkit.Mvvm との互換レイヤーを v1 に入れる（要件に無く、本体の作業を遅らせる。利用者は公開の API でつなげる。D3 の Grill、Issue #441）
  - テキストを `Func<string>` だけで更新する（頻繁に変わるテキストが毎回 string を確保する）
  - ZString をテキストの書き込みに使う（ビルダーが自分のバッファを持つのでノードのバッファへのコピーが残る。.NET 6 以降は補間文字列ハンドラで同じことができる）
  - Core に公開の木の検索 API を持つ（アプリは `Element` を保持しており不要。検索は `XylemUI.Testing` に置く）
  - CSS の margin collapsing / float / inline formatting context の再現


---

## ホットリロード（行 H1 の Grill、Issue #1752）

Decision（問い 1〜4・6・7 と、戻す場所と乗せている印は 2026-12-23 にオーナーが推奨の案を選んで決定。記録は Issue #1752）:
  書き換えた後も、コンポーネント関数の中で作った Signal を残す。同じ Signal は、作るメソッド・変数の名前・型のキーで見分け、生成器のインターセプターが付ける（Release では `MetadataUpdater.IsSupported` の外の枝だけが残る）。名前か型が合わない Signal だけを初めの値で作り直す。更新のたびに窓の根から作り直し、フォーカス・キャレット・スクロールを残し、作り直しの途中の例外では前の画面を残す。
  初めの値だけを書き換えた時も、今の値を残す（2026-12-23 にオーナーが推奨の案を選んで決定。記録は [Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7993572659)）。XylemUI の部品の中の Signal（開いた一覧など）も、同じキーで残す（2026-12-23 にオーナーが推奨の案を選んで決定。記録は [Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7994084724)）。
  Effect と Computed は作り直す。テーマの値は式の本体のプロパティで書く。キーには木の中の場所（Scope のキーと回数）を足し、変数に入れない呼び出しにも名前を決め、インターセプターのメソッドはキーで名付ける（どれも内部の選択。§2.13 の 2 つの表）。

Reason:
  書き換えるたびに画面が初めの状態に戻ると、深い画面を直すたびにたどり直すことになる。Flutter は `State` を残す（3.47.8 の `framework.dart` 5955〜5958 行目）。
  Hot Reload が渡すのは型だけで、普通のメソッドの呼び出しはフレームワークから見えないので、部分木では取りこぼす。
  名前のキーなら、作者は何も書かず、Signal を足しても並べ替えてもずれない。React は左辺の名前（`ReactFreshBabelPlugin.js` 423〜425 行目）、Compose は名前の道筋（`DurableFunctionKeyTransformer.kt` 134〜138 行目）で見分ける。
  ホットリロードのコードは `MetadataUpdater.IsSupported` で囲む。インターセプターは部品のパッケージのために Release でも書き、NativeAOT ではその枝の中身が exe に残らない（Issue #1752 のスパイク。インターセプターごと畳まれることは行 H1a で確かめる）。

Rejected:
  - コンポーネント関数のローカルな Signal を残さない（前の設計。理由が仕組みの規模で、要件と比べていなかった。Issue #54）
  - 関数の中で `Signal.Create` を呼んだ順番で見分ける（React のフックの形）。前に 1 つ足すと後ろがずれ、型が同じなら別の値が黙って入る。React は初めの値のソースもシグネチャに入れてずれを見つける（同 428〜436 行目）が、実行時の C# からはソースが読めない
  - 初めの値を書き換えたら、新しい初めの値にする（React の形、同 428〜436 行目）。Flutter は `State` を残し、値を試しながら直す途中で、入力した値が消える
  - 部品の中の状態を残さず、初めの状態に戻す（オーナーの決定で却下）。開いた一覧を直すたびに開き直すことになる。Flutter は、アプリとライブラリのウィジェットを区別せずに `State` を残す
  - 生成器が Debug のビルドでだけインターセプターを書く。部品のパッケージは Release でビルドするので、部品の中の Signal にキーが付かない。本体を `MetadataUpdater.IsSupported` で囲めば、どの構成で書いても NativeAOT の exe には残らない（Issue #1752 のスパイク）
  - Scope を、その中身を作るデリゲートのメソッドで見分ける。書き換えたラムダは `<Root>b__3#4` のように名前の変わるメソッドになり、合わなくなる（Issue #1752 のスパイク）
  - `For` の行を、並びの中の位置で見分ける。並べ替えると、別の行の Signal を受け取る。項目のキーで見分ける
  - キーをメソッド・変数・型だけにする。同じ関数を 2 か所で呼ぶと、両方が同じ Signal を受け取った（Issue #1752 のスパイク）
  - 作者が書くキー（`Signal.Create(0, key: "count")`）。書いた Signal しか残らず、書き忘れると黙って初めの値に戻る
  - `[CallerFilePath]`・`[CallerLineNumber]` を `Signal.Create` の省略できる引数にする。行の番号は書き換えでずれ、Release でも引数を渡し、パスの文字列が exe に残る
  - インターセプターのメソッドの名前を、呼び出しのリストの順番で付ける。書き換えていないメソッドの IL が前の名前を呼び続け、別の場所の Signal を受け取った（Issue #1752 のスパイク）
  - 合わない Signal があると、その関数の Signal をすべて捨てる（React の形、`ReactFreshRuntime.js` 145〜176 行目）。XylemUI の Signal は互いに独立した値で、1 つ変えただけで隣の入力まで消す理由が無い
  - 変わった型の関数から作った `Show`・`For` の部分木だけを作り直す。届くのは型だけで、別の型の子の関数の書き換えを取りこぼす
  - 前の Effect を残す。書き換えた本体を走らせないことがあり、替わったメソッドの前のデリゲートは呼べなくなる
  - 作り直しの途中の例外で、その部分に赤いエラーの表示を出す（Flutter の ErrorWidget の形）。前の画面を触れなくなり、エラーの道が 2 つになる
  - フォーカス・キャレット・スクロールを、キーを付けた部品にだけ戻す（オーナーの決定で却下、[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810103)）。キーを書いていない部品では、どれも戻らない。一覧の行は項目のキーで、ほかは並びの順で探す
  - フォーカスなどを、ノードの番号で覚えて戻す。作り直すとノードの番号が変わるので、戻せない
  - ポインタを乗せている見た目を、次にポインタを動かすまで戻さない（オーナーの決定で却下、[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810773)）。動かすまで、乗せた見た目が出ない
  - 押している途中の押下を、作り直した後も続ける。押した時のノードが作り直しで無くなる
  - 窓の根の Scope を、窓の一覧の中の位置で見分ける。前の窓を閉じると後ろの窓の位置がずれ、別の窓の Signal を受け取る。閉じた窓の番号を使い直さない通し番号にする
  - テーマの値を `const` と `static readonly` のまま書く。書き換えるたびに `dotnet watch` が起動し直し、状態がすべて消える
---

## 止まれないバネ（Issue #1162）

Decision（PR #1720 のレビューの B1 でオーナーが決定）:
  剛性・減衰・質量のどれかが 0 以下か、有限でない値のバネを `Fling` と `SpringTo` に渡すと、`ArgumentOutOfRangeException` を投げ、何も始めない。減衰が 0 のバネも、これに当たる（設計書 §2.14「バネの進め方」）。

Reason:
  減衰が 0 のバネは止まらずに揺れ続け、目標で静止しない。アニメーションは時計の一覧に残り、フレームを予約し続け、`PumpAndSettle` も終わらない。

Rejected:
  - 減衰が 0 のバネを受け付ける（Flutter 3.47.8 の形。`SpringDescription` の作り方は値を確かめず（`packages/flutter/lib/src/physics/spring_simulation.dart` 27 行目）、減衰が 0 なら `_UnderdampedSolution` の減り方 `r` が 0 になり、揺れが減らない（同 362〜369 行目）。GPUI は減衰を有限で 0 以上と決める（zed v1.25.3 の `crates/gpui/src/spring.rs` 10〜11 行目））（止まらない動きで、上の理由のとおりフレームを予約し続ける）

---

## 入力

Decision:
  マウスは `WM_MOUSE*` で受け、押したときに当たったノードへ暗黙にキャプチャする。経路は当たったノードから木の親をたどって作り、capture と bubble で配る。Click は、離した点が押したノードかその子孫に当たるときだけ送る。Hovered は当たったノードと祖先に、Pressed は押したノードと祖先に立てる。不透明度と変換は `NodeVisual` に持ち、変換の原点はノードの中心（V1c の Grill、Issue #318）。

Rejected:
  - マウスを `WM_POINTER` で受ける（Flutter。Avalonia と GPUI は `WM_MOUSE*`。タッチとペンを本式に受ける行 I1 で `WM_POINTER` を足す）
  - 左ボタンだけでキャプチャする（Flutter。Avalonia と GPUI はどのボタンでも取る。右ボタンで押したまま外へ出ると Up を取りこぼす）
  - 動いた距離で Click を取り消す（Flutter の 18 論理画素。マウスでは、押したボタンの上で少し動いて離しても Click にならない。Avalonia と GPUI は離した点で決める）
  - Click の回数を自前の時間で数える（Flutter の 300 ms。OS のダブルクリックの設定に従わない）
  - 遮る印の当たったノードで、祖先も遮る（GPUI の `BlockMouse`。経路を木で作るので、祖先のハンドラに届かなくなる）
  - 不透明度と変換を別のノードにする（Flutter の `Opacity`・`Transform`。疑似状態の `PaintStyle` が同じノードの値を重ねられない）
  - 変換の原点を左上にする（Flutter の `RenderTransform` の既定。ホバーで拡大すると右下へずれる。Avalonia と CSS は中心）
  - 毎フレーム末尾でカーソルを OS に反映する（ヒットの結果が変わったときだけ反映する。GPUI も変わったときに反映する）
  - 文字の色を文字の葉だけに持つ（V1b の `TextLeaf.Color`。ボタンの Hovered で子の文字の色を変えられない。比べた 3 つとも文字の色を受け継ぐ）
  - 文字の葉の自分の色も `NodeVisual.Foreground` に持つ（色を持つ文字の葉ごとに `NodeVisual` が要り、1 万の葉で 1.5〜3.4 MB。PR #319 のレビューでオーナーが決定）
  - Hovered と Pressed の `PaintStyle?` を `NodeVisual` に直接持つ（背景を持つだけのノードも約 200 バイトずつ払う。別の class `PseudoStyles` にした。PR #319 のレビューでオーナーが決定）

---

## キーボードとフォーカス

Decision:
  キーのイベントは、フォーカスしたノード（無ければ根）から capture と bubble で配り、止めたものは OS に渡さない。Tab の順は `TabIndex`（既定 0）と木の順で、端で戻る。左ボタンの Down で、フォーカスできる最も近い祖先にフォーカスする。輪（FocusVisible）は、最後の入力がキーボードのときに見せる。Disabled は子孫に受け継ぐ。ボタンは Enter の Down と Space の Up で Click にする。スクロールする箱は、止められなかった矢印・PageUp・PageDown・Home・End で動く（K1 の Grill、Issue #351）。

Rejected:
  - bubble だけで配る（Flutter。モーダルのフォーカストラップとショートカットに capture が要る、§7。ポインタと形がそろわない）
  - Tab の順を位置から読む順にする（Flutter の `ReadingOrderTraversalPolicy`。§7.1 の木の順。Avalonia と GPUI も木の順）
  - `TabIndex` の既定を `int.MaxValue` にする（Avalonia。値を付けたノードが付けないノードより先になる。GPUI の既定 0 にした）
  - ボタンを押してもフォーカスしない（Flutter、zed の Button。Avalonia は押した要素にフォーカスする）
  - Tab と方向キーで来たフォーカスだけに輪を見せる（Avalonia の `:focus-visible`。マウスでフォーカスした後にキーを押しても輪が出ない）
  - Disabled を部品ごとの印にして受け継がない（Flutter、zed。容器を Disabled にしても中の部品が動く）
  - ボタンの Enter と Space を Down と繰り返しのたびに Click にする（Flutter。Space を押したまま外す取り消しができない）
  - ボタンの Enter と Space を Up で Click にする（GPUI。Enter を押してすぐ動かない）
  - キーでスクロールしない（GPUI）、PageUp と PageDown だけにする（Avalonia）
  - K1 でスコープの積み重ねとモーダルを入れる（使うダイアログとポップアップが行 P02d で、K1 には確かめる相手が無い）
  - K1 でキーの組み合わせから動作への仕組みを入れる（Flutter の `Shortcuts`、Avalonia の `KeyBindings`、GPUI の keymap。行 K2 にした）

---

## `Show` と `For`

Decision:
  `Show` と `For` は包む箱を木に足さず、行と中身を layout の親の直接の子にする。`Show` は中身か空の `Hidden` のノードを同じ位置に入れ替え、`For` は子を持たない箱への拡張メソッドにする。同じキーの値が変わったら、行を使い回して項目の Signal に書く。差分は Vue の 5 段と最長増加部分列。`For` が行の並びを持ち、前の兄弟を渡す。`Show` は `exit` を持たない（V3 の Grill、Issue #363）。

Rejected:
  - 包む箱を返す（その箱が flex の項目になり、中身の `flex-grow` や margin が外の列に効かない。比べた実装はどれも箱を足さない）
  - layout に `display: contents` を足す（一覧を兄弟と混ぜられるが、木を 1 つしか持たないので、contents を使わない木も含め、layout・描画・ヒット・Tab・範囲の走査・無効化が子ごとに確かめを払う。Flutter は要素の木と描画の木を分けてこれを避ける。Taffy に無く、テストを写せない。一覧を兄弟と混ぜる部品が要るようになったら、費用を測って決め直す）
  - 同じキーで値が変わったら行を作り直す（SolidJS の `For`。済みの印を付けるたびに行のフォーカスが外れる）。使い回して古い値のまま（項目が変わっても行が直らない）
  - `UiNode` に `PrevSibling` を持たせる（`NodeHandle` は 16 バイトで、すべてのノードが 576 → 592 バイトになる。V2 では 8 バイトの増加が、木全体の layout の 3〜8 % の伸びの約半分だった）
  - 全行の `NextSibling` を 1 回で書き直す（1 行足すだけでも 1 万行のノードすべてに触る）。udomdiff の形（SolidJS。動かす数が最小になる保証が無い）
  - 行の Scope を、項目を読む Effect の中で作る（Effect は作り直す前に中の Scope を破棄するので、項目が変わるたびに全行が消える、§2.3）
  - V3 の `Show` に `exit` を入れる（§2.7 の `exit` の契約は、退場の間に opacity と transform を補間することで、補間する仕組みが無いと満たせない。その API は行 D7 が決める。時間だけ待ってから消す形は、補間しないので契約を満たさない）
  - TODO の打ち込む欄を V3 で入れる（打ち込む欄の要件には IME での入力が入り、その方式（IMM32 か TSF）は行 P02c で要件から比べ直す。IME の無い欄は日本語を打てず、要件を満たさない）

---

## 部品の API

Decision:
  部品の関数は引数を取らず、ウィンドウの host が根の関数を呼ぶ間だけ UI スレッドの「今の木」に要素を作る。Core には `Element` と `Box`・`Column`・`Row`・`Text` を置き、`Button` は `XylemUI.Primitives` に見た目の無い部品として置く。Signal とノードは `NodeProperty<T>` と `Bind` の 1 つの経路でつなぐ。描く関数の例外は報告して描き続ける（V1d の Grill、Issue #335）。

Rejected:
  - 文脈を引数で渡す（Flutter の `BuildContext`、GPUI の `window`・`cx`。§2.13 の引数の無い部品の関数の書き方を変える）
  - Reactive Context の鍵を型にする（`UseContext<T>()`。同じ型の値を 2 つ置けない。Flutter と GPUI は型を鍵にし、ぶつからないように非公開の型を作る。RC1 の Grill、Issue #827）
  - Reactive Context の値を、文として置く（`ProvideContext(value);` の後に子を作る。同じ Scope で先に作った要素に効かず、書く順で結果が変わる。同じ Grill）
  - Reactive Context の値を、要素の拡張メソッドで置く（要素を作った後に呼ぶので、その子に届かない。同じ Grill）
  - Computed に、作られた時の Scope を捕まえさせて、その中の `Use` を宣言した所から引く（SolidJS の形。Computed は Scope が破棄された後も生きるので、引く先が無くなる場合がある。Computed ごとに欄と Scope の切り替えが増える（測っていない）。Issue #838 の Grill）
  - Computed の中の `Use` をそのまま通す（読んだ側の Scope から引き、結果がキャッシュされるので、最初に読んだ所で値が決まる。同じ Grill）
  - 値がシグナルの鍵に、遅れて作る既定値を持たせる（`Context<T>(Func<T>)`。シグナルがプロセスに 1 つになり、ウィンドウとテストの間で共有される。比べた 3 つに無い。同じ Grill）
  - Reactive Context の値を、Scope ごとのリストに置き、引く時に親を 1 つずつ上がる（深さ 100 で 268 ns。採った形は深さに依らず約 8.8 ns。`docs/benchmarks/rc1-context.md`、Issue #838）
  - Reactive Context の値を、Scope には印だけを持って別の表に置く（Scope の大きさは変わらないが、引くたびに親を上がって表を引き、深さ 100 で 405 ns。同じ計測）
  - ボタンを Core に置く（§2.9.1 の「Core は部品を持たない」に反する。比べた 3 つも土台の層にボタンを持たない）
  - 描く関数の例外でアプリを落とす（Avalonia の既定、GPUI。1 つの部品の誤りで画面がすべて止まる）
  - V1d で `group_hover` の相当を入れる（V1 は文字の色の受け継ぎで足りる。テーマの部品が要る行 G1 で決める）
  - V1d で Core の公開の境界を作る（行 C0 で、Core の抽出と一緒に決める）
  - ハンドラの型を `EventHandler<TEvent>` にする（§8.9 の前の形。`System.EventHandler<TEventArgs>` と名前がぶつかる）

---

## ボタン（行 B1）

Decision（Grill の 7 巡目、Issue #912）:
  動作の基底の型にハンドラを 1 つ付ける `OnActionsOf<T>(handler, can, phase)` を、`can` を持ったまま Core の公開の API にする。B1 の新しいキーは、一点のキーをキーマップの行と動作に、押して離すキーを部品のハンドラにする。SplitButton は Tab で 1 回だけ止まる。長押しで働くボタンは Qt の `DelayButton` の形にする。HyperlinkButton は行 PL2 の URI を開く口を使う。副題付きのボタンは副題を説明に入れる。

Decision（Grill の 10 巡目、Issue #917）:
  SplitButton の a11y は、主の操作の Invoke を持つ節と、メニューを開閉する節の 2 つにする。1 つの節が両方を持つ形を上流に頼み、入ったら 1 つの節に戻す。

Decision（Grill の 11 巡目、Issue #918）:
  2 つの節は、開閉を持つ親の節の子に、主の操作（Invoke）のボタンを置く形にする。上流が 1 つの節に両方を許したら、親の節に Invoke を付ける。

Decision（Issue #996）:
  RepeatButton の既定の遅れと間隔は、WPF と同じく OS のキーの繰り返しの設定（`SPI_GETKEYBOARDDELAY`・`SPI_GETKEYBOARDSPEED`）から取り、読めない OS は 300 ms と 100 ms を使う。長押しで働くボタンは、自分の `Delay`（既定 3000 ms）を窓の時計で数え、Tooltip と判定を分け合わず、押されている間は自分の Tooltip を出さない。

Decision（設計の PR #997 の問い 1〜30、2026-12-05 にオーナーが決定。Issue #996 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7430321447）:
  PR #997 が勧めとして問うた 30 の問いを、すべて勧めのとおりに決めた（設計書 §13.1「ボタンの組（行 B1）」）。採らない案のうち理由を残すのは、DropDownButton の `has_popup`（問い 17）と、focus-visible の外側の透明な `outline`（問い 19）である。

Decision（PR #1038 の読み物の後、2026-12-05 にオーナーが決定。Issue #996 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7430478673）:
  長押しで働くボタンの既定は 3000 ms のままにし、出どころを Qt の文書の既定とする（Qt のコードの既定は 300 ms だが、クリックとほとんど区別がつかず、取り消せない操作を確かめる部品の目的に合わない）。ボタンは密度 `Compact` でも余白と大きさを変えない（WinUI と同じ）。

Decision（PR #1061 の問い 1〜5、オーナーが決定。https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7435407296 ）:
  DropDownButton と SplitButton のポップアップは外の押下をいつも取る。SplitButton と ToggleSplitButton は開く部分の中身 `arrow` を受ける。開く部分の説明 "Show menu" は、行 B1 の 8 本目が行 LC4 の辞書に足し、SplitButton と ToggleSplitButton の親の節と DropDownButton の節の説明に入れた。アプリの `isOpen` の書き込みと支援技術の Expand で開いた時はフォーカスを動かさない。SegmentedButton の区画は Enter を受けない（設計書 §13.1「DropDownButton と SplitButton」と「キー」）。

Decision（PR #1061 の 2 回目の問い 1・2、オーナーが決定。https://github.com/YUKIKEDA/XylemUI/pull/1061#issuecomment-7436323946 ）:
  1 つだけ選ぶ SegmentedButton で、アプリが複数の値の集合を書いた時、選ばれた区画の押下はその区画だけの集合を書く。SplitButton と ToggleSplitButton のルートの名前は、主の部分を `LabelledBy` で指して取る。ToggleSplitButton の疑似状態 Checked は、ルートと 2 つの部分の 3 つに付ける（設計書 §13.1「ボタンの組」と「トグルの状態」）。

Decision（Issue #1450、PR #1454 のオーナーの決定、https://github.com/YUKIKEDA/XylemUI/pull/1454#issuecomment-7868348619 ）:
  ToggleSplitButton では、フォーカスを持つ親の節も中の主の部分も、トグルの状態を持つ（Fluent v8 の形、fluentui `f9720c35` の `packages/react/src/components/Button/BaseButton.tsx` 251・633 行目）。親は Toggle と ExpandCollapse の両方を出す（設計書 §13.1「SplitButton と ToggleSplitButton の a11y」）。

Decision（Issue #1707、PR #1721 のオーナーの決定、https://github.com/YUKIKEDA/XylemUI/pull/1721#issuecomment-7988471219 ）:
  同じボタンを Space とポインタで重ねて押した時は、先に押した方だけが効く。Button のほか、RepeatButton と HoldButton も同じである。WinUI `3f2cbed9` も、ポインタを捕まえている間の Space を無視し（`ButtonBaseKeyProcess.h` の `KeyDown`）、Space が押されている間のポインタの離しで Click を起こさない（`ButtonBase_Partial.cpp` 757 行目）。

Reason:
  動作を今受けられるかを、Flutter（`Action.isEnabled`、3.47.8 の `packages/flutter/lib/src/widgets/actions.dart` 267 行目）と Avalonia（`ICommand.CanExecute`、12.1.4 の `src/Avalonia.Controls/Button.cs` 205・371 行目が読む）は、どのパッケージの部品にも公開する。B1 の部品だけが内部の口を使うと、ほかのパッケージの部品は同じ部品を同じ費用で作れない。
  ToggleSplitButton の親にもトグルの状態を持たせるのは、スクリーンリーダーがフォーカスのある親を読むからである。子だけが状態を持っていた時、NVDA 2026.3.2 は Space で変わった状態を読まなかった（Issue #1450）。WinUI の `ToggleSplitButtonAutomationPeer` も、フォーカスを持つ 1 つの節に Toggle と ExpandCollapse を出す（microsoft-ui-xaml `3f2cbed9` の `controls/dev/SplitButton/ToggleSplitButtonAutomationPeer.cpp` 19〜28 行目）。

Rejected:
  - `OnActionsOf<T>` を内部のままにする（案 a）（ほかのパッケージの部品は動作の型ごとに `OnAction<T>` を付けるしかなく、KM2b で測った費用を払う。文字の欄 1 個の割り当てが 5.3 KB から 19.9 KB になり、メニューバーのメニューを開くフレームが約 11 µs 延びた（設計書 §7「部品のキー」、`docs/benchmarks/km2b-part-keys.md` 86 行目）。「今受けられるか」も答えられない。Grill の 7 巡目、Issue #912）
  - `OnActionsOf<T>` を `OnAction<T>` に統合し、派生の型も受けるかを引数で選ぶ（案 c）（既にある公開の `OnAction<T>` の意味が引数 1 つで、型ちょうどの照合と派生の型も受ける照合に分かれる。2 つの名前なら、どちらの照合かを名前で読める。同じ Grill）
  - `OnActionsOf<T>` を内部のままにし、`OnAction<T>` に `can` だけを足す（案 d）（ほかのパッケージの部品は「今受けられるか」を答えられるが、基底の型に 1 つのハンドラを付ける形は使えず、上の KM2b の費用を払い続ける。同じ Grill）
  - B1 の新しいキーを全部キーマップの行と動作にする（RepeatButton と長押しで働くボタンの Space は、押した時と離した時の 2 つの時点が要り、動作は 1 つの時点しか持たない。上の「ショートカットと動作」で、ボタンの Enter と Space を行にしなかったのと同じ理由。同じ Grill）
  - B1 の新しいキーを全部部品のハンドラにする（利用者がキーを替えられず、`KeyBindingFor` がメニューやツールチップに出せない。同じ Grill）
  - SplitButton の F4 と Alt+Down を、Avalonia と同じく離した時に働かせる（Avalonia 12.1.4 の `src/Avalonia.Controls/SplitButton/SplitButton.cs` 367〜392 行目は `OnKeyUp` で開く。キーマップの行は押した時に働き、XylemUI の Select の `f4` と `alt-down` の行も押した時に開く（`src/XylemUI.Primitives/PrimitiveKeyBindings.cs` 72・73 行目）。同じ Grill）
  - SplitButton を、主の操作とメニューを開く部分の 2 つの要素にし、それぞれを Tab の止まりにする（zed v1.25.3 の `crates/ui/src/components/button/split_button.rs` は 50〜54 行目で `left` と `right` を持ち、87〜95 行目で別々の子に置く。左のボタンは、アプリが `tab_index` を付けた時だけ Tab で止まる（`crates/ui/src/components/button/button_like.rs` 494・547 行目で既定は `None`、789〜792 行目で値がある時だけ `tab_stop`）。右は任意の要素で、ふつうはメニューを開くボタンを置く（`split_button.rs` 45〜46 行目）。1 つの部品を Tab で 2 回通り、a11y の木に Button が 2 つ並ぶ。Avalonia 12.1.4 の Fluent は全体を `Focusable="True"`（`src/Avalonia.Themes.Fluent/Controls/SplitButton.xaml` 131 行目）、中の 2 つのボタンを `Focusable="False"`（161・185 行目）にして 1 回だけ止まる。同じ Grill）
  - 長押しを、Button の長押しのコールバックにする（案 b、Flutter 3.47.8 の `onLongPress`、`packages/flutter/lib/src/material/button_style_button.dart` 116 行目）（押している間の進み具合をテーマが描けない。支援技術は押し続けられないので、長押しの操作を UIA の Invoke から呼べない。同じ Grill）
  - 長押しのコールバックと `DelayButton` の形の両方を持つ（案 c）（同じことに 2 つの形ができ、コールバックの側には上の支援技術の問題が残る。同じ Grill）
  - URI を開く口の行を作らず、HyperlinkButton は `onClick` だけを持ち、開くのはアプリに任せる（「開く」を持たない半端な部品になる。`scope.mdc`。Avalonia 12.1.4 の `HyperlinkButton` はクリックの後に自分で開き（`src/Avalonia.Controls/HyperlinkButton.cs` 77〜94 行目、86 行目の `Launcher.LaunchUriAsync`）、zed v1.25.3 の `ButtonLink` も自分で開く（`crates/ui/src/components/button/button_link.rs` 74 行目の `cx.open_url`）。同じ Grill）
  - 副題付きのボタンを、テーマの 2 行の配置だけにする（案 b）（名前のたたみで、名前に副題まで入る。Fluent 2 の React の `CompoundButton` はこの形で、副題（`secondaryContent`）をボタンの中に置き（fluentui のコミット `f9720c35` の `packages/react-components/react-button/library/src/components/CompoundButton/renderCompoundButton.tsx` 20〜23 行目）、説明の関係を付けない（`useCompoundButton.ts` 24〜35 行目）。XylemUI は名前を操作を見分ける短い名にし、副題は `AccessibilityInfo.Description` に分けるので、Fluent と違う。同じ Grill）
  - SplitButton の a11y を、開閉を持つ 1 つの節にする（7 巡目の形）（`accesskit_consumer` 0.39.1 は開閉を持つ節に Invoke を付けない（`accesskit_consumer/src/node.rs` 661〜668 行目の `supports_expand_collapse`、670〜685 行目の `is_invocable`）。支援技術から主の操作を呼べない。UIA の「SplitButton Control Type」のページは Invoke と ExpandCollapse の両方を Required にしている。Grill の 10 巡目、Issue #917）
  - 上流が 1 つの節に Invoke と ExpandCollapse を許すまで、SplitButton を出さずに待つ（Chromium も同じ規則で（`ui/accessibility/ax_node_data.cc` の `AXNodeData::IsInvocable`、コミット `0272ce59`）、上流がいつ変わるかは決まっていない。2 つの節なら今の AccessKit で両方の操作を出せる。同じ Grill）
  - SplitButton の 2 つの節を兄弟に並べる（UIA の「SplitButton Control Type」のページ（Microsoft Learn、2025-07-14 の版）の木は、1 つの SplitButton の節が Invoke と ExpandCollapse を持ち、その下に Button を 1 つか 2 つ置く形で、兄弟の 2 つの節は文書の形ではない。親と子なら、上流が両方を許した時に親へ Invoke を付けるだけで文書の形になる。Grill の 11 巡目、Issue #918）
  - RepeatButton の既定の遅れと間隔を、Avalonia と同じ決まった 300 ms と 100 ms にする（7 巡目の形。Avalonia 12.1.4 の `src/Avalonia.Controls/RepeatButton.cs` 15〜22 行目）（Enter を押し続けた時は OS のキーの繰り返しに任せると決めたので、ポインタとキーで繰り返しの速さがずれる。WPF は OS のキーの繰り返しの設定から取る（dotnet/wpf の `RepeatButton.cs`。行番号は固定したコミットで要確認）。300 ms と 100 ms は、設定を読めない OS の値として残す。Issue #996）
  - RepeatButton の既定を WinUI と同じ 250 ms と 250 ms にする（learn.microsoft.com の `RepeatButton.Delay`・`Interval`）（上と同じく、Enter の繰り返しとずれる。Issue #996）
  - 押したままポインタが RepeatButton の外に出ても繰り返しを続ける（7 巡目の形。Avalonia 12.1.4 の `src/Avalonia.Controls/RepeatButton.cs` 100〜118 行目）（比べた 4 つのうち続けるのは Avalonia だけである。WinUI は刻みでポインタが外なら止め、戻るとタイマーを遅れから始め直す（microsoft-ui-xaml のコミット `63a885f` の `dxaml/xcp/dxaml/lib/RepeatButton_Partial.cpp` 550〜578・309〜335・530〜548 行目）。WPF は外では `IsPressed` が false になってクリックしない（dotnet/wpf `ae7ab9b` の `RepeatButton.cs` 135〜145 行目、`ButtonBase.cs` 146〜160・503〜513 行目）。Qt Quick は外に出ると繰り返しを止める（qtdeclarative v6.12.1 の `src/quicktemplates/qquickabstractbutton.cpp` 170〜180 行目）。続けると、外へ動かしてクリックを取り消す XylemUI のボタンの規則（PR #1055 の問い 1）と違い、外へ逃げても止められない。行 B1 の S2 の後、2026-12-06 にオーナーが WinUI の形に決めた。Issue #996 のコメント 7453033437）
  - 長押しで働くボタンの判定を、Core の長押しの判定（`src/XylemUI.Core/Input/WindowInput.DragDrop.cs` 17 行目の 500 ms）にそろえる（7 巡目の形）（その判定はドラッグの元の上のタッチとペンだけに働く、手振りを見分ける閾値で、マウスと Space でも押し続ける部品とは意味が違う。Qt の `DelayButton` の `delay` の既定は 3000 ms である（doc.qt.io）。Issue #996）
  - 長押しで働くボタンと Tooltip が、1 つの長押しの判定を分け合う（Tooltip の判定はタッチとペンの 500 ms、ボタンの判定はどのポインタと Space でも 3000 ms で、数える長さも働く入力も違う。ボタンは押されている間、自分の Tooltip を出さない。Issue #996）
  - DropDownButton に AccessKit の `has_popup` を付ける（調べ物の形）（Core の `SemanticsStates` には has_popup に当たる状態が無い。AccessKit の Windows の adapter は、`has_popup` を AriaProperties の `haspopup` の文字に書き（`accesskit_windows` 0.35.1 の `adapters/windows/src/node.rs` 485〜498 行目）、ExpandCollapse を付ける理由の 1 つにするだけである（`accesskit_consumer` 0.39.1 の `accesskit_consumer/src/node.rs` 661〜668 行目の `supports_expand_collapse`）。DropDownButton はアンカーの開閉ですでに ExpandCollapse を持つので、足して Windows で増えるのは `haspopup` の文字だけである。設計の PR #997 の問い 17）
  - Fluent の Web の focus-visible の外側 2 px の透明な `outline`（microsoft/fluentui `1f59fc2` の `packages/react-components/react-button/library/src/components/Button/useButtonStyles.styles.ts` 109 行目）を、Core の `outline` として足す（Fluent の Web がこれを置くのは、forced-colors のブラウザが透明の線を見える色で描くためである。XylemUI のハイコントラストは、`colorStrokeFocus2` を OS の色（Issue #1814 から `WindowText`。前は `Highlight`）に当てたトークンで描き、透明の線を色に変える仕組みを持たないので、どのテーマでも何も描かない線になる。設計の PR #997 の問い 19）
  - 開くボタンのポップアップに、外の押下を下へ渡させる（`PopupOptions.ConsumeOutsidePress` をアプリに任せる）（渡すと、外の押下で閉じた後に同じ押下がボタンに届いて開き直し、開いている時にボタンを押しても閉じられない。Avalonia の Flyout の既定（`OverlayDismissEventPassThrough = false`）、WinUI の Flyout の light dismiss、XylemUI の Select とメニューバーも渡さない。PR #1061 の問い 1）
  - SplitButton の開く部分を中身の無い箱に固定する（テーマが矢印を置けない。WinUI と Avalonia のテンプレートは開く部分（`SecondaryButton`）に中身を置く。PR #1061 の問い 2）
  - 開く部分の説明を行 B1 で先に足す（組み込みの文言の辞書 `PrimitiveStrings` は行 LC4 が作り、開く部分は a11y の木から外しているので、今は読まれる所が無い。PR #1061 の問い 3）
  - アプリの `isOpen` の書き込みと支援技術の Expand で開いた時に、キーで開いた時と同じくポップアップの最初のノードへフォーカスを移す（アプリの書き込みは利用者のキーの操作ではなく、入力先が利用者の知らないうちに変わる。支援技術は Expand の後に自分でフォーカスを動かす。PR #1061 の問い 4）
  - SegmentedButton の区画で Enter を受ける（設計書のキーの表は Space だけを挙げ、行 B2a のラジオとチェックボックスも Enter を既定のボタンへ渡す。APG のラジオグループのキーの表にも Enter は無い。PR #1061 の問い 5）
  - 1 つだけ選ぶ SegmentedButton で、アプリが書いた複数の値の集合の選ばれた区画の押下を、何もしないままにする（空を許さない設定では、利用者が押下で 1 つに戻せない。PR #1061 の 2 回目の問い 1）
  - SplitButton のルートの名前を、名前のたたみで主の部分から取る（Core のたたみは役を持たない子孫だけを読み、主の部分は役 Button を持つので、主の部分の文字が入らない。UIA の「SplitButton Control Type」の木では、親の名前は主のボタンの文字と同じである。PR #1061 の 2 回目の問い 2）
  - ToggleSplitButton の疑似状態 Checked を、主の部分だけに付ける（WinUI の ToggleSplitButton の Checked の見た目の状態と、Avalonia の Fluent の `:checked` は、2 つの部分の色をともに変える。部分ごとに疑似状態が無いと、テーマが開く部分の色を選べない。PR #1061 の 2 回目の問い 2）
  - 長押しで働くボタンの既定を、Qt のコードの既定の 300 ms にする（qtdeclarative v6.12.1 の `src/quicktemplates/qquickdelaybutton.cpp` 58 行目。文書の注釈の 136〜141 行目は 3000 ms と書く）（300 ms はクリックとほとんど区別がつかず、取り消せない操作を確かめるという部品の目的に合わない。2026-12-05、Issue #996）
  - 密度 `Compact` で、Avalonia と同じくボタンの余白を 6,4 に縮める（Avalonia 12.1.4 の `src/Avalonia.Themes.Fluent/DensityStyles/Compact.xaml` 26 行目。標準は `Accents/BaseResources.xaml` 17 行目の 8,5,8,6）（Fluent 2 のトークンのパッケージは密度を持たず、Fluent を Windows のデスクトップで出す WinUI の Compact の辞書はボタンの値を持たない（microsoft-ui-xaml `63a885f` の `controls/dev/dll/DensityStyles/Compact.xaml` 1〜24 行目）。6,4 は Avalonia が独自に決めた値で、Fluent の出どころが無い。2026-12-05、Issue #996）
  - Fluent.Switch を、ToggleButton と同じボタンの形（中身と枠の箱の Checked の見た目）で描く（Fluent v9 の Switch、WinUI の ToggleSwitch、Avalonia の ToggleSwitch はどれも溝とつまみで描き、ボタンの形の Switch は Fluent に出どころが無い。見た目の種類と形の引数も、溝とつまみには当たらない。行 B1 の 5 本目の問い 1、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）
  - Fluent.HyperlinkButton に、Fluent v9 の Link と同じくホバーで下線を引く（WinUI 3 の HyperlinkButton は下線を引かず、Button の余白と大きさで、ホバーで背景を塗る。デスクトップの部品の形に合わせた。行 B1 の 5 本目の問い 2、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）
  - Fluent.HyperlinkButton に、Avalonia の HyperlinkButton と同じくいつも下線を引く（上と同じく WinUI 3 の形に合わせた。行 B1 の 5 本目の問い 2、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）
  - Fluent.SegmentedButton の選んだ区画に、Flutter の `SegmentedButton` と同じくチェックの字形を置く（Fluent 2 にチェックを置く区画の部品は無く、ButtonGroup と ToggleButton の checked の見た目で足りる。字形を置くと区画の幅が選びで変わる。行 B1 の 5 本目の問い 3、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）
  - SplitButton と SegmentedButton の部分のノードをテーマに渡す口を、今、公開の API にする（公開の境界は行 C0 で決める。Core→Primitives の `InternalsVisibleTo` と同じく、それまでは Primitives の internal を Theme.Fluent に見せる。行 B1 の 5 本目の問い 4、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）
  - 辺ごとの枠と角ごとの角丸を、Core の internal を `InternalsVisibleTo` で Theme.Fluent に見せて書く（行 TH1 の `WidthFraction` と同じく、Core の内部を Theme.Fluent に見せず、公開の API にする。アプリのボタンの組も同じ口で書ける。行 B1 の 5 本目の問い 5、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）
  - CompoundButton の上下で違う余白を、公開の `Padding(left, top, right, bottom)` を足さず、Theme.Fluent の中だけで書く（Core の internal を見せることになり、上と同じ理由で採らない。辺ごとの余白は Avalonia の `Thickness`、Flutter の `EdgeInsets.fromLTRB`、GPUI の `pt`・`pb` などのとおりアプリにも要る。2026-12-05、オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）
  - 長押しで働くボタンの進み具合を、面を左から塗る帯で描き、帯の上のラベルの色をそのままにする（Qt の Universal の DelayButton の形。帯の上のラベルが、明るい色で約 2.6:1、ハイコントラストで約 1.3:1 になった。PR #1072 のレビューの必須 2）
  - 同じく、ラベルを 2 回描き、帯の上を切り抜いて別の色で描く（Qt の Basic と Fusion の DelayButton の `ClippedText` の形。Qt でも文字にしか効かず、任意の Element の部分木を切り抜いて色を替えて 2 回描く仕組みが Core に要る。オーナーへの問いの案 (A)、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439111984）
  - 同じく、帯を薄い色（`colorBrandBackground2`）にしてラベルの色を保つ（ハイコントラストには、`ButtonText` とのコントラストを保ち、`ButtonFace` と見分けられる OS の色が無い。オーナーへの問いの案 (C)、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439111984）
  - Primary の長押しで働くボタンの進み具合の棒を、見た目によらず `colorNeutralForeground1` で塗る（ブランドの色の進み具合という Fluent の見た目から離れる。採ったのは、面がブランドの色の Primary でだけ `colorNeutralForegroundOnBrand` で塗る形。行 B1 の 5 本目の問い 7、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439858559）
  - ハイコントラストのフォーカスの表示を、見た目ごとに 1 色を変えて描く（Checked と Open は状態で面が変わるので、どの 1 色もどれかの面の上で消える。採ったのは、`InnerRing` の 2 色の輪。行 B1 の 5 本目の問い 8 の案 (a)、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439858559）
  - 同じく、外側に輪郭（`outline`）を描く（外の輪郭を描かないことは PR #997 の問い 19 で決まっている。行 B1 の 5 本目の問い 8 の案 (b)、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439858559）
  - ハイコントラストの 2 色の輪を、外 `HighlightText`・内 `Highlight` のままにする（Issue #1814 で外 `WindowText`・内 `Window` に改めた。内の色は [Issue #1814 のコメント 8013713079](https://github.com/YUKIKEDA/XylemUI/issues/1814#issuecomment-8013713079) で決定。`HighlightText` の輪は、選んだ行の地の外の窓の上で見えない。[PR #1813 のコメント 8000971747](https://github.com/YUKIKEDA/XylemUI/pull/1813#issuecomment-8000971747)）
  - フレームの時計で動く RepeatButton を、時機を過ぎた最初のフレームで呼ぶ（早めの許しを置かない。WinUI と Avalonia の「早く呼ばない」形）（フレームの時刻は vblank の揺れで時機のわずか手前に来ることがあり、60 Hz で 33 ms の間隔が 3 フレーム後の 50 ms に揺れる。オーナーが引っかかりとして見た揺れが戻る。WinUI と Avalonia はタイマーで数えるので、この揺れを持たない。PR #1122 の問 15、2026-12-07 にオーナーが (a) に決めた。[PR #1122 のコメント 7468163567](https://github.com/YUKIKEDA/XylemUI/pull/1122#issuecomment-7468163567)）
  - 同じく、次の時機を前の時機に間隔を足して決める（`_due += interval`）（平均の速さは間隔どおりになるが、フレームが落ちた後に遅れを取り戻そうとして続けて呼ぶ。WinUI は刻みの後に SetTimer を掛け直し（microsoft-ui-xaml `63a885f` の `dxaml/xcp/dxaml/lib/TimelineTimer.cpp` 86〜107 行目）、Avalonia は `DueTimeInMs = Now + interval` とする（`src/Avalonia.Base/Threading/DispatcherTimer.cs` 288〜312 行目）。どちらも遅れを取り戻さない。同じ問 15）
  - ToggleSplitButton を、WinUI と同じく中の主の部分を読み上げの対象から外し、1 つの節にする（WinUI の `SplitButton.xaml` 227 行目の `AccessibilityView="Raw"`）。外すと、名前を主の部分から `LabelledBy` で取る今の仕組みと、SplitButton との組み立ての対称が変わる。Fluent v8 は外側と中の両方に `aria-pressed` を付けるので、今の 2 つの節のまま親にも状態を持たせれば足りる。Issue #1450、PR #1454 のオーナーの決定、https://github.com/YUKIKEDA/XylemUI/pull/1454#issuecomment-7868348619 ）
  - Space とポインタで重ねて押した時、それぞれの押下を 1 回と数える（Avalonia 12.1.4 の `src/Avalonia.Controls/Button.cs` 333〜347 行目と 439〜454 行目。`OnKeyUp` は `IsPressed` を見ずに `OnClick` を呼ぶので、2 回になり得る）（送信や削除のボタンが、重ね押しで 2 回動く。Issue #1707、PR #1721 のオーナーの決定、https://github.com/YUKIKEDA/XylemUI/pull/1721#issuecomment-7988471219 ）

---

## 選ぶ部品（行 B2a）

Decision（行 B2a の Grill の 1 巡目と 2 巡目、Issue #1043。2026-12-05 にオーナーがすべて推奨のとおりに決定）:
  Checkbox は `Signal<bool>` と `Signal<bool?>`（`null` が mixed）の 2 つの多重定義で、3 状態の時は 未選択 → 選択 → mixed → 未選択 と回り、3 状態でない時にアプリが書いた mixed から押すと選択になる。キーは Space と、Win32 と同じ文字の + = -（3 状態でない時だけ）で、Enter は受けない。ラジオは最も近い祖先の `RadioGroup<T>` を Reactive Context で引き、選んだラジオを押しても外れない。Slider は `Step` 1 つで値の合わせと矢印の量を兼ね、範囲の外の値は切って見せてシグナルを書き換えず、つまみの押下では跳ばずにずれを保ち、ホイールは受けず、変更の終わりの知らせだけを持つ。値の吹き出しはテーマの `Fluent.Slider` が `showValueTip` で出すかを決め、中身を Primitives の `SliderOptions.ValueTip` に渡し、Primitives が一時のポップアップで出す（2 巡目の 8 を、設計の PR #1047 の問い 4 で改めた）。評価は `double?`（`null` が未評価）で、役 Slider にする。見本から選ぶは 1 行でも格子でも RadioGroup と RadioButton にする。つまみは Qt Quick の `Dial` の既定にそろえる（設計書 §13.1「選ぶ組」）

Reason:
  両方向のシグナルの部品がアプリの書いた値を書き戻すと、同じシグナルを読む別の部品の値まで変わる。値に合う選択肢が無い時に書き換えない規則は、Select と同じである。つまみをつかんだだけで値が跳ぶと、刻みの細かいスライダーで値が変わる。スクロールの途中でスライダーの上を通ったホイールが値を変えないようにする。同梱の AccessKit では、Grid の選ばれた項目が空になる

Rejected:
  - Checkbox の値を列挙（zed の `ToggleState`、gpui-component の `CheckboxState`）にする（比べた 6 つのうち WinUI・Avalonia・Flutter・Fluent v9 の 4 つが bool に mixed を足した形で、2 状態の多重定義なら mixed を書けないことが型で決まる。1 巡目の 1）
  - Checkbox が Enter でも切り替わる（Avalonia、Flutter、gpui-component）（フォームの中のチェックボックスが Enter を取ると、行 B7 の既定のボタンに Enter が届かない。WinUI の CheckBox も受けない（microsoft-ui-xaml `63a885f3d6` の `dxaml/xcp/dxaml/lib/CheckBox_Partial.cpp` 27 行目）。1 巡目の 2）
  - Checkbox の + と - を、WinUI と同じくテンキーのキー（`VirtualKey_Add`・`VirtualKey_Subtract`、`CheckBox_Partial.cpp` 48〜66 行目）だけで受ける（テンキーの無いキーボードと、+ が Shift の要る配列で効かない。Win32 の標準のチェックボックスは文字で受ける。2 巡目の 3）
  - mixed を疑似状態のビットにする（mixed を使うのは Checkbox だけで、印はどのみち中身の字形を替える。疑似状態の 16 ビットを部品 1 つのために使わない。2 巡目の 4）
  - ラジオの組を名前の文字列で窓全体から作る（WinUI と Avalonia の `GroupName`）（ダイアログを 2 つ開いた時に、名前が重なると組が混ざる。1 巡目の 3）
  - 選んだラジオを押すと外れる（Flutter の `RawRadio.toggleable`）（選んだものを押しても外れない部品の役が RadioButton である。外したいアプリは SegmentedButton の `AllowEmpty` を使う。1 巡目の 3）
  - 値に合うラジオが無い時に、シグナルを最初のラジオや `null` に書き換える（アプリが選択肢を後から足す時に、アプリの値が消える。2 巡目の 5）
  - RadioGroup が見出しの引数を持つ（WinUI の `RadioButtons.Header`）（ラベルの要るすべての部品に同じ引数が要る。ラベルは行 B9 のフォームの枠が受け持つ。2 巡目の 6）
  - Slider の値の合わせと矢印の量を 2 つの欄に分ける（WinUI の `StepFrequency` と `SmallChange`）（矢印で刻みの途中の値に止まる状態ができる。1 巡目の 5）
  - 範囲の外の値をシグナルに切って書き戻す（WinUI の `dxaml/xcp/core/core/elements/RangeBase.cpp` 50〜61 行目、Avalonia 12.1.4 の `src/Avalonia.Controls/Primitives/RangeBase.cs` 18〜31 行目、gpui-component）（同じシグナルを読む別の部品の値が変わり、範囲を後から広げるアプリで値が切られて消える。2 巡目の 7）
  - つまみの押下で押した点へ跳ぶ（Flutter 3.47.8 の既定の `tapAndSlide`、`packages/flutter/lib/src/material/slider.dart` 1599〜1602 行目）と、動かした時に中心をポインタへ合わせる（Avalonia 12.1.4 の `src/Avalonia.Controls/Slider.cs` 344〜356 行目、gpui-component `e7b13434` の `crates/base/src/slider.rs` 421〜440 行目）（つまみの端をつかむと、最大でつまみの半分の幅だけ値が跳ぶ。2 巡目の 1）
  - Slider がホイールを受ける（Qt の `QAbstractSlider`）（設定の画面を縦にスクロールしている途中で、スライダーの上を通ると値が変わる。1 巡目の 7）
  - 変更の始まりの知らせ（Flutter の `onChangeStart`）を持つ（アプリが値のシグナルを持つので、終わりの知らせで前の値と比べられる。1 巡目の 6）
  - 変更の終わりをドラッグの終わりだけに出す（キーと支援技術で変えた値の確定が漏れる。1 巡目の 6）
  - 値の吹き出しを Primitives の Tooltip（行 P02d2）で出す（400 ms 待ってから出し、どの押下でも隠れるので、押している間に出し続けられない。2 巡目の 8）
  - 目盛りに値を合わせる（WinUI の `SnapsTo=Ticks`）（値の合わせは `Step` が受け持つ。2 巡目の 9）
  - 対数などの写像を持つ（gpui-component の `ValueMapping`、`crates/base/src/slider.rs` 241〜262 行目）（UIA の SmallChange と LargeChange は値の上で一定の量なので、写像があると正しい刻みを支援技術に出せない。2 巡目の 10）
  - 範囲のスライダーで、キーが終わりのつまみだけを動かす（gpui-component）（キーボードと支援技術で始まりの値を動かせない。1 巡目の 9）
  - 範囲のつまみの間に最小の隔たりを持つ（Flutter の `minThumbSeparation`）と、片方だけを使えなくする（Fluent v9 の `startDisabled`・`endDisabled`）（比べた中で 1 つずつしか持たない。2 巡目の 11）
  - 評価を RadioGroup と RadioButton にする（Fluent v9 と APG）（0.5 の刻みでは 10 個の節になり、未評価を支援技術から作れない。役 Slider なら RangeValue の SetValue で 0 から最大までを書ける。1 巡目の 10）
  - 評価のキーを端で回す（Fluent v9 と APG）（最大の次が最小になり、評価の意味に合わない。1 巡目の 10）
  - WinUI の `InitialSetValue` を持つ（`null` からの最初の矢印を一番小さい値にすれば、WinUI の既定（1）と同じになる。2 巡目の 12）
  - みんなの評価を持たず、アプリが読むだけの評価を重ねる（2 つの部品と 2 つの a11y の節になり、今の数が自分の評価か平均かが文で伝わらない。2 巡目の 13）
  - 見本の格子を役 Grid と GridCell にする（Fluent v9）（同梱の AccessKit では Selection の選ばれた項目がいつも空になる。1 巡目の 11）
  - 空の見本を Primitives に持つ（Fluent v9 の `EmptySwatch`）（選べない飾りで、選ぶ部品の振る舞いが要らない。2 巡目の 16）
  - つまみの値の合わせを Qt Quick の `snapMode` で選ぶ（Slider と同じ `Step` で同じ値になるようにそろえる。2 巡目の 17）

Rejected（設計の PR #1047 の問い。2026-12-05 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7432050934 ）:
  - `RadioGroup<T>` と `SwatchPicker<T>` を Select と同じ `Signal<T>` にし、アプリが `T` に `Size?` を選ぶ（`Radio(Size.Small, …)` の型の引数は `Size` に推論され、`Size?` の組と合わないので、組の外のラジオの例外になる。問い 1）
  - 変更の終わりを `Action<double>` と、範囲のための `Action<SliderRange>` の 2 つの欄にする（欄が 2 つになり、どちらを使うかが値の型で分かれる。アプリは自分のシグナルから値を読める。問い 2）
  - Slider と Dial に `Element content` の引数を足す（溝とつまみを分けて受けないと、つまみだけを変換で動かせず、値の変化でレイアウトが走る。問い 3）
  - 値の吹き出しを、テーマがスライダーの部分木の中に描く（スクロールする箱の切り取りで欠ける。WinUI はポップアップで出す）と、`PopupOptions.IsTooltip`（行 PP1 の実装の 1 つ目までの名前は `IsTransient`）を公開にしてテーマが開く（Core の公開の API が増え、時間の規則がテーマごとに分かれる）（問い 4）
  - 目盛りが 20 論理画素より詰まる時に 1 つも描かない（2 巡目の 9 の決定。スライダーを縮めると目盛りがすべて消える。WinUI の文書は一部を描かないと書く。問い 5 で改めた）
  - `RatingItemStates` に Disabled と押下のビットを足す（星の要素の疑似状態 `.Disabled`・`.Pressed(PaintStyle)` で同じ見た目を付けられ、ビットが二重になる。問い 6）
  - 評価の UIA の種類の名前のために、公開の `AccessibilityInfo.RoleDescription` を足す（部品 1 つのために Core の公開の型が増える）と、種類の名前を替えない（Narrator が WinUI の評価と違う種類で読む）（問い 7）
  - 見本の格子の上下を端で止める（Fluent v9 の tabster 8.8.1 の `grid-linear`）（端で回る決定（Issue #860）と、格子の縦だけが合わなくなる。問い 10）
  - ドラッグの途中で Disabled になるか捕まえを失った時に、変更の終わりを出さずにドラッグを捨てる（値は変わっているのに確定の知らせが漏れる。問い 11）
  - 読むだけの評価もフォーカスを受ける（押下もキーも受けない部品に Tab が止まる。問い 12）

Rejected（PR #1047 のレビューの後に足した形と問い。問い 13〜16 は 2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1047#issuecomment-7432234351 ）:
  - つまみに値の吹き出しの欄 `DialOptions.ValueTip` を足す（2 巡目の 8 は Slider だけを決めたので、決定を越える。値を見せたいアプリは `Face` の中に描く）
  - Slider のほかの部品の欄の誤った値（NaN の角度、0 個の星、負の列の数、重なる見本）を受けて、部品の中で切る（誤りが描いた後まで見つからない。行 B1 と Slider は init で投げる。問い 13）
  - テーマがアプリの書いた `Track`・`Thumb`・`ValueTip`・`Face` を自分の要素で置き換える（アプリが溝だけを替えたい時に、テーマの部品を使えなくなる。問い 14）
  - つまみの Small を Medium と同じ 64 論理画素にする（`SliderSize` の Small を選んでも、つまみだけ小さくならない。問い 15）
  - 値の吹き出しのつまみからの隔たりを入れ方によらず 1 つにする（タッチでは指が吹き出しを隠す。WinUI はタッチで 44 論理画素離す。問い 16）

Rejected（実装の 1 つ目の PR #1052 の問い。2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1052#issuecomment-7433781667 ）:
  - `RadioGroup<T>` の中身を Issue #1043 の本文の 3 のとおり `Element content` で受け、組が作られた時に部分木のラジオを拾う（`RadioGroup(sel, Row(Radio(…)))` ではラジオが組より先に作られるので、Reactive Context で組を引けず、組の外の例外を出せない。中身の `For` が後から作るラジオも拾えない。中身は `Func<Element>` で受け、組が鍵を置いてから呼ぶ。問い 1）
  - 見本から選ぶの格子の上下を、ラジオの文脈 `RadioGroup` の行に足す（ラジオの組の上下は前後に動くので、同じ文脈では格子の列の数だけ動く行を置けない。見本から選ぶは実装の 3 つ目の PR で自分の文脈と動作を持つ。問い 2）
  - Checkbox の + を Shift で打つ配列を、`XylemUI.Desktop.Tests` の本物の窓の配列で確かめる（部品は `KeyEvent.KeyChar` しか読まず、テストの機械の配列で結果が変わる。US 配列の写しをヘッドレスのキーボードに持たせ、`XylemUI.Primitives.Tests` で確かめる。問い 3）

Rejected（実装の 2 つ目の PR #1056 の問い 1〜6。2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1056#issuecomment-7434347270 ）:
  - つまみの値が変わるたびに、部品が `AccessibilityInfo` を作り直して `SetPartAccessibility` に渡す（ドラッグの 1 回の移動ごとに record を 1 つ割り当て、「測ること」の 1 の割り当て 0 を満たせない。a11y の木が節を書く時にだけ範囲を読む internal の口 `IAccessibilityRange` にする。問い 1）
  - つまみの置き直しを、根の大きさを読む効果やレイアウトの知らせの公開の API で行う（効果は大きさの変化で走らず、公開の API はこの行の決定を越える。ドラッグの途中で使えなくなったことも、使えないノードにポインタの知らせが届かないので部品には分からない。internal の口 `INodeWatcher` にする。問い 2）
  - つまみの全体の名前に、根の LabelledBy の相手の文字を追う（a11y の木の名前の規則を部品の中でもう一度作ることになる。アプリが `Slider` の返す要素に付けた `AccessibilityInfo.Name` だけを使う。問い 3）
  - ペンの吹き出しを、タッチと同じ 44 論理画素離す（WinUI はタッチでない押下をすべて Mouse の入れ方にし、`Slider_Partial.cpp` 512〜518 行目、ペン先は指ほど吹き出しを隠さない。マウスと同じ 20 にする。問い 4）
  - 窓に収まらない吹き出しを、反対の側へ返さずに窓の中へずらすか、切る（ずらすとつまみに重なり、切ると値が読めない。§7.3 のほかのポップアップと同じく返す。問い 5）
  - アクションの名前を、部品ごとの名前（`range-slider::` など）や、向きの名前（`slider::Right`）にする（範囲のスライダーも同じ文脈と動作を使い、`IsDirectionReversed` で向きと増減が分かれる。`slider::Increase` などの 6 つにする。問い 6）

Rejected（実装の 2 つ目の PR #1056 のレビュー。O4 は 2026-12-05 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1056#issuecomment-7434488481 ）:
  - 値の吹き出しの中身を `Func<Element>?` で受ける（範囲のスライダーの 2 つのつまみに同じ関数が呼ばれ、中身がどちらのつまみのものか分からない。`Thumb` と同じく `Func<SliderThumb, Element>?` にする。O4）
  - 変更の終わりを、ドラッグでは見た目の値で、キーと支援技術ではシグナルが変わったかで決める（範囲の外のアプリの値を利用者が端へドラッグして戻すと、シグナルは変わったのに終わりが出ない。どの道でも、シグナルの値が始まりの時と違うかで決める。O2）
  - 刻みに合わせる丸めを `Math.Round` の既定（偶数への丸め）にする（刻みのちょうど中間の押下が、位置によって上と下に交互に分かれる。最小から遠い方にする。O3）
  - 見張りの表と一覧を `UiTree` の欄に直に置く（多くのものが持つクラスに欄を足すと、使わない時も最初のレイアウトなどが遅くなることがある。a11y の表と同じく 1 つの物にまとめる。B1）
  - 使えない状態の知らせを、1 つの共有の一覧に写して回す（知らせの中でアプリがほかのノードを使えなくすると、入れ子の回りが一覧を書き換え、外の回りが例外を投げる。B4）
  - つまみの a11y の矩形を変換の外に置いたまま、行を分けて後に回す（AT から見えるつまみが値によらず溝の始まりに残る。Core の `BoundsOf` に変換を折り込む。B5）

Rejected（実装の 3 つ目の PR の問い 1。2026-12-06 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1043#issuecomment-7453033213 ）:
  - 評価の星の中身を `Func<RatingItem, Element>` のまま、星の `RatingItem` が変わるたびにその星の `item` を呼び直して要素を作り直す（キーとホバーのたびに変わった星の数だけ要素を割り当て、「測ること」の 2 の割り当て 0 を満たせない。Fluent v9 の `RatingItem` は index だけを受け、値とホバーを Context から読み直す、`react-rating/library/src/components/RatingItem/useRatingItem.tsx` 21・43〜49 行目）
  - 型はそのままで、星ごとに `(Fill, States)` の組ごとの要素を作り置き、表示を切り替える（作り置きがアプリの書く半端な値の数だけ増え、切り替えのたびに子を付け外す）

Rejected（実装の 3 つ目の PR で決めたこと）:
  - 評価に `rating::` の動作を足す（評価は支援技術にはスライダーで、矢印と Home・End の意味はスライダーの動作と同じ。文脈 `Rating` の行でスライダーの動作を使えば、アプリが評価だけのキーを替える口も残る）
  - 評価に PageUp・PageDown の行を持つ（APG の「Rating Slider」の例は 2 刻み動かすが、WinUI の `RatingControl.cpp` 1013〜1028 行目の `OnKeyDown` は持たず、2 巡目の 12 も決めていない）
  - 見本から選ぶの上下に、ラジオの文脈 `RadioGroup` の行を使う（1 行の時は前後で同じだが、格子では列の数だけ動くので、動作が違う。PR #1052 の問い 2 のとおり、自分の文脈と上下の動作を持つ）
  - 見本の `NameOf` を、選ばれ方が変わるたびに呼ぶ（矢印のたびに名前の文字列と a11y の record を割り当てる。作る時に 1 度だけ呼び、選ばれた時と選ばれない時の 2 つの情報を作り置く）

## 選ぶ組の残り（行 B2b）

Decision（行 B2b の Grill の 1 巡目、Issue #1595。2026-12-23 にオーナーが決定）:
  5 つとも Gallery の前に作る。ColorPicker は部分（色の面、スライダー、16 進の欄、数値の欄）に分け、テーマが既定の並びも出す。値は HSV で持ち、RGB との変換も出す。色の面は四角だけで、横が彩度、縦が明度である。キーは 1 ずつと、Ctrl で決まった量（彩度と明度は 10、色相は 30）で、回るのは色相だけである。16 進の欄は透明度を後ろに書いて読み、数値の欄も出す。読み上げは色の名前と数値で、名前の表は XylemUI が持ち、英語と日本語だけに訳す（決定（8））。Cascader に複数を選ぶ形は作らない（決定（8））。TreeSelect で複数を選んだ時に箱に出すものは 3 通りで、既定は下の項目だけである。Cascader は既定で一番下まで進んだ時に決まり、設定で途中の段も決められる。FontPicker は Select の形で、名前は Qt の形で描き、出す名前は画面の言語、値は英語の名前である。絞り込みはアプリが条件の関数を渡す。ファミリーの一覧は `IFontProvider` の必須のメンバーで読む（設計書 §13.1「選ぶ組の残り」、§4.5）。TreeSelect の開く一覧はツリーとして伝え、検索は合った項目の親と下の項目を残し、検索の欄は複数の時だけ既定で出す。Cascader の一覧は ColumnView で、次の列は既定でクリック、設定でホバーで開き、検索の結果は道筋を 1 列に並べる。Transfer は既定で両方向、設定で片方向で、一覧は見える行だけを作る ListBox である（決定（4）の最後の問いでまとめて聞いた 7 つは決定に数えず、決定（6）で 1 つずつ聞き直した）

Reason:
  値を RGB で持つと、灰色や黒を入れた時に色相が消え、色相のスライダーが赤へ戻る。部分に分けると、アプリは要る部分だけを並べられ、使わない部分のコードが NativeAOT の実行ファイルに残らない。透明度を後ろに書くのは、CSS と行 B2a の SwatchPicker と同じで、同じアプリの中で 2 つの書き方が混ざらない。名前の表を XylemUI が持つと、すべての OS で同じ名前を読み、部品の文言と同じ言語に訳せる

Rejected:
  - ColorPicker を 1 つの完成した部品にし、要らない部分を設定で隠す（WinUI の `Is*Visible`、`microsoft-ui-xaml` `63a885f3d6` の `controls/dev/ColorPicker/ColorPicker.idl` 15〜30 行目）（隠した部分のコードも実行ファイルに残り、並べ方を変えるアプリは部品を作り直すことになる。問い 2）
  - 値を RGB で持つ（WinUI。`ColorPicker.cpp` 310〜321 行目で RGB から HSV を作り直し、`controls/dev/Common/ColorConversion.cpp` 74〜78 行目で灰色の色相を 0 にする）（灰色を外から入れると、色相が赤に戻る。問い 3）
  - 色の面に輪の形と、軸の組み合わせを選ぶ設定を持つ（WinUI の `ColorSpectrumShape`・`ColorSpectrumComponents`、`ColorPicker.idl` 43〜46 行目）（Fluent v9 は四角だけで、輪と 6 つの組み合わせはキーと読み上げの形を 6 倍にする。問い 4）
  - Ctrl と矢印で、色の名前が変わる所まで飛ぶ（WinUI の `controls/dev/ColorPicker/ColorHelpers.cpp` 89〜90 行目と 106 行目からの `FindNextNamedColor`。Avalonia 12.1.4 は画面の言語が英語の時だけ飛び、ほかの言語では 30 と 10 の決まった量で動く。`src/Avalonia.Controls.ColorPicker/Helpers/ColorPickerHelpers.cs` 334 行目と 349〜403 行目、`ColorHelper.cs` 53〜56 行目）（1 回で動く量が名前の範囲の幅で変わり、名前の範囲の途中で止まる。言語でキーの動きが変わる。決定（5）の 7'）
  - 矢印で 1% ずつだけ動く（Fluent v9、`useColorArea.ts` 108〜152 行目）（色相の 360 度を端から端まで動かすのに 360 回押すことになる。問い 7）
  - 16 進の欄で透明度を前に書く（WinUI の `ColorConversion.cpp` 295〜307 行目の `#%08X`、Avalonia の既定 `ColorView.Properties.cs` 51 行目）（CSS と行 B2a の SwatchPicker が後ろに書くので、同じアプリの中で 2 つの書き方が混ざる。問い 6b）
  - 16 進の欄で 6 桁と 8 桁だけを読む（CSS と Avalonia 12.1.4 の `ColorToHexConverter.cs` 225〜237 行目は 3 桁と 4 桁も読むので、写した短い書き方が読めない。決定（7）の 6a）
  - 16 進の欄だけを出し、数値の欄を作らない（Fluent v9 は色の面とスライダーだけ）（数で色を合わせたい時に、16 進を手で計算することになる。問い 5）
  - 色の名前を Windows の `ColorHelper.ToDisplayName` から取る（WinUI の `ColorDisplayNameHelper_Partial.cpp` 11〜19 行目）（Windows のほかでは使えず、表が公開されていないので、どの色がどの名前になるかを XylemUI が決められない。決定（5）の 8'）
  - 色の名前を読ませず、数値だけを読ませる（Fluent v9 は値の文字を付けない）（数値だけでは、目で色を見られない人に色が伝わらない。問い 8）
  - TreeSelect で複数を選んだ時、親にまとめて出すのを既定にする（Ant 5.29.3 の `SHOW_PARENT`）（Ant の既定は `SHOW_CHILD` で、下の項目だけを出すと、どの項目を選んだかが箱の中で見える。問い 9）
  - 箱に出す形を下の項目だけに固定し、選べないようにする（親を 1 つ選んだことを 1 つのトークンで見せたいアプリが作れない。問い 9）
  - Cascader で一番下だけを選べるようにする（途中の段で決めたいアプリ（県だけを選ぶなど）が作れない。問い 13）
  - FontPicker を、検索・一覧・大きさ・見本をまとめた大きな面にする（GTK の `gtk/gtkfontchooserwidget.c`）（フォームの 1 つの欄として置けない。大きさと見本は、アプリが要る時に別に並べられる。問い 18）
  - フォントの名前を、いつもそのフォントで描く（GTK 4.20.2 の `gtk/gtkfontchooserwidget.c` 672〜700 行目で、行の文字にそのフォントの属性を付ける）（記号のフォントや、ラテン文字を持たないフォントで、名前が読めなくなる。問い 19）
  - 出す名前も値も英語にする（日本語の画面で「メイリオ」が「Meiryo」と出る。問い 21）
  - 絞り込みを、等幅や文字体系の決まった設定として持つ（Qt 6.10.1 の `QFontComboBox::FontFilters`、`qfontcombobox.cpp` 294〜318 行目）（決まった設定で表せない条件（アプリが同梱したフォントだけなど）が書けない。条件の関数なら、等幅も文字体系も書ける。問い 22）
  - ファミリーの一覧を、既定で空の一覧を返すメンバーにする、または別の公開の型にする（XylemUI はまだ版を出していないので、必須にしても困るアプリが無い。既定で空にすると、実装し忘れた provider の FontPicker が何も出さない。Skia の `SkFontMgr.h` 152〜153 行目と Avalonia の `IFontManagerImpl` も必須にする。問い 20）
  - TreeSelect の開く一覧を、普通の一覧として伝える（Ant。rc-select v14.16.8 の `Input.tsx` 74〜76 行目の `aria-haspopup` は listbox）（APG は、開くものがツリーなら `aria-haspopup="tree"` と書く。`combobox-pattern.html` 410〜411 行目。問い 10）
  - TreeSelect の検索で、合った項目の親だけを残す、または合った項目だけを 1 列に並べる（下の項目を探すために、合った親を開くことができなくなる。1 列に並べると、同じ名前の項目がどこにあるかが分からない。問い 11）
  - Cascader の開く一覧を、メニューの形で作る（rc-cascader v3.34.0 の `Column.tsx` 105 行目の menu）（行 B4 の ColumnView と別のキーと読み上げを作ることになる。問い 12）
  - Cascader の検索の結果を、列のまま絞り込む（どの道筋に合ったかが 1 目で分からない。問い 15）
  - Transfer の一覧で項目をすべて作り、多い時はページに分ける（Ant 5.29.3 の `ListBody.tsx` の `Pagination`）（行 B4 の ListBox は見える行だけを作るので、ページ送りが要らない。問い 17）
  - 色の名前を、部品の文言のすべての言語に訳す（訳は Flutter から取っていて、Flutter に色の名前が無い。確かめられない 80 の言語の訳を持つことになる。決定（8）。§4.11「部品の文言」と同じ）
  - Cascader に複数を選ぶ形を作る（Ant 5.29.3 の `cascader/index.en-US.md` 27 行目）（ツリーから複数を選ぶ場面は TreeMultiSelect が受け持ち、同じ働きの部品が 2 つになる。決定（8））
  - 16 進の欄を、1 文字打つたびに色にする（WinUI の `ColorPicker.cpp` 963〜1003 行目）（3 桁を読むので、6 桁を打つ途中で色が飛ぶ。数値の欄の NumberBox は Enter と離れた時に読むので、欄で動きが変わる。決定（9））
  - 色の名前を CSS の名前付きの色の最も近いものにする（Avalonia 12.1.4 の `ColorHelper.cs` 63 行目から）（約 140 の文言になり、「PapayaWhip」のような名前は訳しても色が伝わらない。決定（9））
  - テーマの既定の並びで、16 進の欄と数値の欄を出さない（Fluent v9）（数で色を合わせたいアプリが、自分で欄を並べることになる。決定（9））
  - Transfer に「すべて移す」ボタンを置き、見出しのチェックを置かない（MUI v7.3.11 の `TransferList.tsx` 107〜137 行目）（絞り込んだ一部だけを選んで移せず、ボタンが 4 つになる。決定（9））
  - Fluent の Transfer の移すボタンに、矢印と文字を出す（Ant の `operation.tsx` 38〜56 行目の `rightArrowText`）（オーナーが矢印だけに決定。Issue #1595 のコメント 7976315851）
  - Fluent の Transfer の 2 つの一覧を、幅が狭い時に縦に並べる（左右のまま半分ずつにすることに決定。同じコメント）
  - Fluent の Transfer の数を、チェックの外の文字にする（Ant の `list.tsx` 285〜290 行目）（Fluent の Checkbox は文字を押せる範囲に含めるので、外に置くと、文字の無い Checkbox の 8 の余白が数の前に残る。数を押してもすべてをチェックするのは、数がチェックの対象を書いた文字だからである。オーナーが決定、PR #1705 のコメント 7994292424）
  - Fluent の Transfer の片方向の右の行に、選んだ地と左の棒を出す（Enter で消す相手を決めるだけの選択で、選んだことに意味が無い。提案）
  - Fluent の Transfer の空の一覧に、Ant の Empty の絵を出す（Fluent v9 に空の一覧の絵が無い。文字だけにする。オーナーが決定、PR #1705 のコメント 7994292424）
  - Fluent の Transfer の片方向の右の行の削除のボタンを、ポインタを乗せた行だけに出す（キーと読み上げでは見えない物になる。いつも出す。オーナーが決定、PR #1705 のコメント 7994292424）
  - Fluent の Transfer の枠を `colorNeutralStroke2` に薄くする（オーナーが決定、PR #1705 のコメント 7994292424。今の濃さ `colorNeutralStroke1` のまま）
  - Cascader の検索の結果を最大 50 件にする（Ant）（51 件目から先が出てこない。XylemUI の一覧は見える行だけを作るので、上限が要らない。決定（9））
  - FontPicker の一覧に、アプリが登録したフォントも入れる（決定（9）で OS のものだけに決定。Avalonia の `IFontManagerImpl` の一覧も OS のものだけである）
  - 色の面のキーで、色相・彩度・明度の 3 つとも端から反対の端へ回す（WinUI の `ColorSpectrum.cpp` 204 行目）（決定（10）で色相だけに決定。彩度と明度は輪ではないので、回ると白から黒へ飛ぶ）
  - ツリーの Select で検索している間も、閉じている枝を閉じたままにする（決定（10）で、検索の間は全部開き、検索を消すと前の開き方に戻すと決定。閉じたままでは、合った項目が閉じた枝の中に隠れる）
  - 色の名前の「明るい」「暗い」を、色の名前と差し込みで組み合わせる（ロシア語・ポーランド語・ドイツ語などで、形容詞の語尾が名詞の性で変わり、1 つの差し込みの文で書けない。29 の名前を 1 つずつのメッセージにする。提案）

## スクロール

Decision:
  スクロールする箱の layout は CSS の `overflow` の意味（Taffy）にし、子は箱の内容領域で layout する。位置の変化は layout をやり直さず、描画とヒットテストで子を平行移動する（`ChangeKind.TransformProp`）。ホイールは論理画素（1 ノッチは Windows の行数 × 100/3）で、当たったノードから配り、位置が変わった箱が止める。位置はアプリが読み書きできる `ScrollState` に持つ（V2 の Grill、Issue #343）。

Rejected:
  - スクロールの軸で子に無限の空きを渡す（Flutter・Avalonia。Taffy の Chrome の比べを基準にできない）
  - 位置が変わるたびに arrange し直す（Avalonia。§3.4.1 の契約に反し、スクロールのたびに layout が走る）
  - ホイールの 1 ノッチを 50 画素にして設定を読まない（Avalonia。Windows の行数の設定が効かない）
  - ホイールを行で渡し、受け手に行の高さを掛けさせる（GPUI。利用者のハンドラが行の高さを知る必要がある）
  - ホバー中のスクロールする箱すべてに量を配る（GPUI。内側と外側が同時に動く）
  - 位置の Signal だけを受ける `.ScrollOffset(signal)`（ホイールが書く先と、最大値を読む口が無い）
  - V2 で見えるスクロールバーを作る（3 つとも中身に重ねる別の部品。行 B10 で部品として作る。D14 の Grill で §13.1 の表が B10 に置いた）

Decision（行 B10、Grill の 12 巡目、Issue #927）:
  見えるスクロールバーの決定と、退けた案は「スクロールの組（行 B10）」の節にまとめた。

---

## タブの中身とキー（行 B3）

Decision（Grill の 9 巡目、Issue #916）:
  タブの中身は、初めて選ばれた時に作り、以後は `Hidden` で隠して保ち、隠している間は中身の Scope を止める（`Scope.Pause`）。タブの帯の中は、矢印でフォーカスと選択が一緒に動く。タブは、閉じる要求、ドラッグとキーでの並べ替え、あふれた時のスクロールを持つ。

Reason:
  XylemUI の部品の状態は Scope とノードにあるので、出さないタブを捨てると、スクロールの位置や欄の文字も消える。隠したタブの Scope を止めないと、そのタブが読むシグナルが変わるたびに Effect が走る。APG は、中身がすぐ出るなら自動の選択を勧める。中身は初めて選んだ後は保つので、2 回目からはすぐ出る。行 DK1 のドックは閉じる・並べ替え・あふれを使うので、B3 が持たなければ DK1 が同じものを作る。

Rejected:
  - 選んだタブの中身だけを出し、切り替えるたびに作り直す（Avalonia 12.1.4 の TabControl は、選ばれたタブの中身だけを 1 つの presenter に出し、切り替えの後で前の presenter の中身を外す（`src/Avalonia.Controls/TabControl.cs` 484〜485 行目）。スクロールの位置・欄の文字・取り消しの履歴を失う。Grill の 9 巡目、Issue #916）
  - zed の形を写す（zed v1.25.3 の `Pane` は、選んだ項目だけを木に出す（`crates/workspace/src/pane.rs` 4611〜4617 行目）。GPUI では状態がエンティティにあるので、出さない項目も状態を保つ。XylemUI の状態は Scope とノードにあるので、同じ形は上の作り直す形になる。同じ Grill）
  - 初めから全部のタブを作って隠す（Flutter 3.47.8 の `IndexedStack` の形で、大きさは最も大きい子に合わせる（`packages/flutter/lib/src/widgets/indexed_stack.dart` 23〜24 行目）。一度も開かないタブの分まで、作る時間とメモリを払う。同じ Grill）
  - 作った後に隠すが、Scope は止めない（隠したタブの Effect が、時計の文字や流れるログのように読むシグナルが変わるたびに走る。止める形との差は、2,000 ノードのタブを 20 個保って、行 B3 の設計の PR で測る。同じ Grill）
  - WinUI の手動の選択（矢印はフォーカスだけを動かし、Space か Enter で選ぶ。矢印は端で回らない。Microsoft Learn の「Tab view」の Keyboard navigation、2026-11-14 に読んだ）（タブを 1 つ見るのにキーが 2 つ要る。APG は中身がすぐ出るなら自動を勧め、Avalonia 12.1.4 の TabControl は方向キーでフォーカスが移った時に選ぶ（`src/Avalonia.Controls/TabControl.cs` 240〜242 行目、`src/Avalonia.Controls/Primitives/TabStrip.cs` 33〜41 行目も同じ）。同じ Grill）
  - 閉じる要求・並べ替え・あふれた時のスクロールを B3 に入れない（Avalonia 12.1.4 の形。`TabControl.cs`・`TabItem.cs`・`Primitives/TabStrip.cs` とテーマに閉じる・並べ替えの口が無く、あふれたタブは `WrapPanel` で次の段へ折り返す（`TabControl.cs` 87〜88・96 行目、`src/Avalonia.Themes.Fluent/Controls/TabStrip.xaml` 27〜30 行目）。WinUI は `IsClosable` と `TabCloseRequested`、`CanReorderTabs`、あふれた時のスクロールのボタンを持つ（Microsoft Learn の「Tab view」）。zed v1.25.3 は、キーでの並べ替え（`assets/keymaps/default-windows.json` 505〜506 行目の `pane::SwapItemLeft`・`SwapItemRight`）と、帯のスクロール（`crates/ui/src/components/tab_bar.rs` 133 行目）と、選んだタブを見える所へ動かすこと（`crates/workspace/src/pane.rs` 1510〜1514 行目）を持つ。B3 が持たないと、行 DK1 と文書のタブを使うアプリが、それぞれ同じものを作る。同じ Grill）

---

## 入れ物の組の細部（行 B3）

Decision（行 B3 の Grill の 1 巡目と 2 巡目、2026-12-06 にオーナーが 26 の問いすべてを推奨のとおりに決定。1 巡目は Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7453152839 、2 巡目は https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7453367514 ）:
  Tabs は帯（`TabStrip`）と中身（Stack）に分け、1 つの `Signal<TKey>` を分け合う。Switcher は部品を作らない。Stack は、高さが決まっていれば子をその高さに広げ、決まっていなければ今の子の大きさになり（[2026-12-26 に変更](https://github.com/YUKIKEDA/XylemUI/issues/2003)）、切り替えの動きの既定を持たない。一覧に無いキーは部品が選び直してシグナルに書き戻す。キーで選択が変わったら、新しいタブで最後にフォーカスのあったノードへ戻す。帯は前と後ろの口を持ち、「追加」のボタンは持たない。中ボタンで閉じる要求を出す。SplitView の大きさは区画ごとの `Signal<double>` と最小・最大。区切りの主の区画は前の区画がたためればそれ、無ければ後ろ。ドラッグは最小で止める。ダブルクリックは両側の区画を最初の大きさに戻す。当たりは線より広く、区画に重ねる。GridSplitter は作らない。Expander は下と上の向き、見出しのレベルを任意に持ち、取り消しの口を持たない。1 つだけ開く Accordion は閉じられることを既定にする。Stepper は段の状態を持つ帯で、中身は Stack、ボタンは持たない。Viewbox ははみ出す時に切り抜く。テーマは部品ごとに Fluent v9・WinUI・Fluent 2 のトークンから写す（1 巡目）。実装は 7 つの PR。Ctrl+Tab の組は Tabs の根の文脈。帯は Enter・Space を受けない。区切りの矢印は向きに沿った 2 つで 10 論理画素。区切りの値と Home・End は主の区画で決める。Stepper は手動の選択。閉じるボタンの名前は `closeButtonLabel`。スクロールのボタンには WinUI の 2 つの文。Stepper の済みと誤りは説明で読ませる。ほかの 4 つの所には文言を足さない。測ることを 9 つ足す（2 巡目）。

Reason:
  比べた 4 つ（Flutter、Avalonia、Fluent v9、WinUI）とも帯と中身を分けられ、中身の保ち方と Scope の止め方を Stack の 1 か所に置けば、Tabs・Stack・Stepper・行 B5 が同じ動きになる。隠した子を layout しないことは §11.3 の何もしないフレームの予算を守る。何も選ばない状態を持たないという 8 巡目の決定と UIA の必須の選択を守れるのは、部品が選び直す形だけである。区画ごとのシグナルなら、ドラッグは 2 つの `double` を書くだけで割り当てない。「画素で保つ」区画があるので、等分に戻すと横の道具の区画が大きくなりすぎる。キーと a11y は APG の Tabs・Window Splitter と、Stepper では MUI と同じ形である。

Rejected:
  - Tabs を 1 つの部品にし、Stack と Switcher を別に作る（中身の保ち方と Scope の止め方を 2 か所に持つ。1 巡目の 1）
  - Tabs を 1 つの部品にし、中身を出さない設定を持たせる（同じ 1 巡目の 1。帯だけを使う行 B5 が、中身の無い Tabs を使うことになる）
  - Stack の大きさを、作った子のうち一番大きい子に合わせる（Flutter 3.47.8 の `IndexedStack`、`packages/flutter/lib/src/widgets/indexed_stack.dart` 23 行目。隠した子も毎回 layout することになる。1 巡目の 2）
  - 高さが決まっている Stack でも、子を中身の高さのままにする（2026-12-26 にオーナーが却下、[Issue #2003](https://github.com/YUKIKEDA/XylemUI/issues/2003)。はじめの決定はこの形だった）。NavigationView の頁に長い一覧を置くと、下へはみ出して、スクロールできない。WinUI の NavigationView と Flutter の `Overlay` は、中身を残りの高さに広げる。Tabs と Stepper でも、同じ理由で却下した（[答え](https://github.com/YUKIKEDA/XylemUI/issues/2003#issuecomment-8086442629)）
  - 一覧に無いキーの時、何も選ばれていない状態で見せる（行 B2a の RadioGroup の形）（UIA の Tab の必須の選択に反し、中身の出ない Tabs が画面に残る。1 巡目の 3）
  - キーで選択が変わった時、いつも中身の最初のフォーカスできるノードへ動かす（WinUI の `TabView.cpp` 984〜1000 行目）（エディタのタブを行き来するたびにフォーカスが先頭へ戻る。1 巡目の 4）
  - キーで選択が変わった時、帯の選ばれたタブへ動かす（中身で作業していた利用者が、毎回中身へ戻る操作をする。1 巡目の 4）
  - 「追加」のボタンと追加の要求を部品が持ち、矢印でボタンへ動ける（WinUI の `IsAddTabButtonVisible` と `TabView.cpp` 1578〜1590 行目）（tablist の中に tab でない要素が入り、APG の形から外れる。1 巡目の 5）
  - 閉じる手段を閉じるボタンだけにする（Avalonia 12.1.4 は閉じる操作を持たない）（WinUI の `TabViewItem.cpp` 418〜425・449〜459 行目と zed v1.25.3 の `crates/workspace/src/pane.rs` 2942〜2944 行目が中ボタンで閉じる。1 巡目の 6）
  - SplitView に全部の区画の大きさを 1 つのシグナル（写像か配列）で渡す（ドラッグで動くたびに新しい集まりを割り当て、§11.3 の「フレームの中で割り当てない」に反する。1 巡目の 7）
  - SplitView 全体で主の区画を 1 つ決める（N 個の区画で、主の区画に接しない区切りの Enter が働かない。1 巡目の 8）
  - 区切りの Enter でいつも前の区画をたたむ（右の道具の区画をたためない。1 巡目の 8）
  - ドラッグで最小を超えて縮めるとたたむ（比べた中にこの形は無い。Avalonia 12.1.4 は最小と最大の間に切り（`src/Avalonia.Controls/GridSplitter.cs` 743 行目）、zed v1.25.3 は最小より小さい区画を縮めない（`crates/workspace/src/pane_group.rs` 858〜860 行目）。1 巡目の 8）
  - 区切りのダブルクリックで全部の区画を等分にする（zed v1.25.3 の `pane_group.rs` 1559〜1561 行目）（「画素で保つ」区画が窓の幅の何分の 1 にもなる。1 巡目の 9）
  - 区切りのダブルクリックで何もしない（Avalonia 12.1.4 の `GridSplitter.cs` に扱いが無い）（大きく戻す操作がキーの Home・End だけになる。1 巡目の 9）
  - 区切りのノードの箱をそのまま当たりにする（Avalonia 12.1.4 の `GridSplitter` は `Thumb` の派生、`GridSplitter.cs` 23 行目）（細い線のままでは掴みにくい。zed は線より広い当たりを重ねる。1 巡目の 9）
  - Grid の track を書き換える区切りを別に作る（Avalonia 12.1.4 の `GridSplitter`）（SplitView と同じ機能で、キーと a11y を 2 か所に持つ。§13.1「同じ機能は 1 つに数える」。1 巡目の 10）
  - Expander を上下左右の 4 つの向きにする（Avalonia 12.1.4 の `Expander.cs` 17〜37 行目）（横に開いて場所を取る区画は、SplitView のたたむ動きと行 B5 の NavigationView が持つ。1 巡目の 11）
  - Expander に開く前に取り消す口を持たせる（Avalonia 12.1.4 の `Expanding`・`Collapsing`、`Expander.cs` 81〜98 行目）（開け閉めは両方向のシグナルなので、止めたいアプリは書かれた値を読んで戻せる。WinUI の `ExpanderExpandingEventArgs` も何も持たない。1 巡目の 11）
  - 1 つだけ開く Accordion で、開いている見出しを押しても閉じない形を既定にする（Fluent v9 の `collapsible` の既定 false、`useAccordion.ts` 55〜56 行目）（`Signal<TKey?>` は全部が閉じた状態を値として持て、Flutter 3.47.8 の `ExpansionPanelList.radio` も閉じる（`material/expansion_panel.dart` 358 行目）。閉じない形は設定で残す。1 巡目の 12）
  - Stepper が中身と「次へ」「取り消し」のボタンを持つ（Flutter 3.47.8 の `Stepper`、`material/stepper.dart` 285・290 行目）（どの段で何を確かめるかはアプリごとに違う。1 巡目の 13）
  - Stepper を見せるだけにし、キーも a11y の選択も持たせない（Flutter の `Stepper` は Semantics を付けない）（キーと a11y を持つ MUI v9.6.0 の形より劣る。1 巡目の 13）
  - Viewbox で、はみ出す中身を切り抜かない（Flutter 3.47.8 の `FittedBox` の `clipBehavior` の既定 `Clip.none`、`widgets/basic.dart` 2114 行目）（同じ `ImageFit` を使う `Image` と動きが違う。1 巡目の 14）
  - `ImageFit` に `fitWidth`・`fitHeight` を足す（Flutter の `BoxFit`、`painting/box_fit.dart` 50・58 行目）（`Contain` と違う結果になるのは箱の高さが幅に対して足りない時だけで、縦に流す入れ物の中では同じになる。Avalonia の `Stretch` と CSS の `object-fit` も持たない。1 巡目の 14）
  - Tabs のテーマを Fluent v9 の `TabList` の形だけにする（行 DK1 と文書のタブには、閉じるボタンと幅の形を持つ WinUI の `TabView` の形が要る。1 巡目の 15）
  - 実装の 2 つ目と 3 つ目（帯と、閉じる・並べ替え）を 1 つにする（1 つの PR に帯・Stack・閉じる・並べ替え・ドラッグが入り、レビューの単位が大きくなる。WinUI と Avalonia も、選ぶだけの帯と閉じる帯を別に持つ。2 巡目の 1）
  - 部品ごとの PR にテーマの見た目も入れる（Fluent の値の写し方が 5 つの PR に分かれ、golden も PR ごとに作り直す。2 巡目の 1）
  - Ctrl+Tab の組を帯の文脈に置く（エディタのタブで、先に帯へフォーカスを動かす必要がある。WinUI の TabView と zed の `Pane` は中身からも働く。2 巡目の 2）
  - 単独の `TabStrip` に「Ctrl+Tab を受けるノード」を指す口を設ける（比べた中にこの口は無く、WinUI の SelectorBar もキーを持たない。2 巡目の 2）
  - 帯の Enter・Space を受けて何もしない（ダイアログの既定のボタンへ届かない。行 B1 の SegmentedButton も祖先へ渡す。2 巡目の 3）
  - Tabs の既定に Ctrl+W と Alt+1〜9・Alt+0 を足す（zed v1.25.3 の `assets/keymaps/default-windows.json` 493〜502・508 行目）（ワークスペースのキーで、設定の画面のような Tabs でも画面の一部を閉じる要求になり、Alt+数字がアクセスキーと同じ層に入る。行 DK1 の Grill で決める。2 巡目の 3）
  - 区切りで Shift+矢印か PageUp・PageDown で大きく動かす（APG にも比べた 4 つにも無く、修飾キーの無いものだけを受ける規則の新しい例外になる。2 巡目の 4）
  - 区切りで 4 つの矢印をどれも受ける（Avalonia 12.1.4 の `GridSplitter.cs` 553〜564 行目）（横の区切りが左右の矢印も受け、外のスクロールする箱へキーが届かない。2 巡目の 4）
  - 区切りの Home・End と値を画面の位置で決める（主の区画の名前で読む値が、主の区画の大きさと逆に動く。2 巡目の 5）
  - SplitView の文脈に F6・Shift+F6 を置く（入れ子の時に内側の SplitView が F6 を取り、zed の「窓全体の領域を巡る」形と合わない。2 巡目の 5）
  - Stepper を自動の選択にする（矢印で通った段ごとに選択のシグナルが書かれ、アプリの確かめが走る。MUI v9.6.0 は手動。2 巡目の 6）
  - 閉じるボタンに WinUI の文（"Close Tab"、Tooltip は "Close tab (Ctrl+F4)"）を使う（`TabView/Strings/en-us/Resources.resw` 128〜137 行目）（英語と日本語しか持てず、キーを変えた時に Tooltip が嘘になる。2 巡目の 7）
  - 閉じるボタンに Tooltip を持たせない（WinUI と zed の両方にある案内を失う。2 巡目の 7）
  - 帯のスクロールのボタンに Tooltip を持たせない（矢印だけのボタンの意味を、ポインタで探る人に伝えない。2 巡目の 8）
  - Stepper の誤りを AccessKit の `invalid` で伝え、済みは伝えない（UIA の IsDataValidForForm への写しがまだ無く（行 AX2）、Windows では何も読まれない。2 巡目の 9）
  - Stepper の状態を読ませない（Flutter と MUI の形）（見た目の印だけが伝える情報が残る（WCAG 1.3.1）。2 巡目の 9）
  - Flutter と同じく `tabLabel`（"Tab $tabIndex of $tabCount"）と開閉の文を足す（Narrator が文と UIA の性質の両方を読む。2 巡目の 10）
  - 測ることを、タブの切り替え、帯と Stepper の矢印、区切りのキーだけにする（Viewbox の窓の大きさの変更、あふれた帯、2 つの動きが重なる時の段の時間を測らずに残す。2 巡目の 11）

Decision（行 B3 の Grill の 3 巡目と、設計の PR #1091 の本文の問い 1〜3、2026-12-06 にオーナーがすべて推奨のとおりに決定。Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454382981 ）:
  Expander の高さは、Core に足す倍率の layout の性質（行 L14 の `LayoutStyle.HeightFactor`）で動かす。区切りは役 Separator と `Range` とハンドラを保ち、AccessKit に `Role::Splitter` を読み取り専用を許す役に足す直しを行 AX2 で出す。区切りのドラッグ中は毎回並べ直す形を保ち、予算を超えた layout の費用は行 M1b で比べる相手と比べてから直す所を決める。PR #1091 の問い 2・3 の、並べ替えの要求 `MoveRequested(item, newIndex)` と `Elements.Viewbox(content, fit = ImageFit.Contain)` は設計書のとおり。同じコメントの問い 1（API の形）は代わりの案を示していなかったので決定として扱わず、Issue #1089 の 4 巡目で分けて聞き直した（PR #1091 のレビューの必須 B1。下の 4 巡目の Decision）

Reason:
  2 つの高さの動かし方は、設計の PR の測定で費用が同じだった（`docs/benchmarks/b3-design.md`）。倍率の形は layout の結果を読み戻さず、開いている間に中身が変わっても遅れない。高さが動く相手のうち、layout の木を持つ Flutter（3.47.8 の `widgets/expansible.dart` 364〜467 行目）が倍率の形である。区切りの値は APG の Window Splitter の形で、上流の 1 行の直し（AccessKit の issue #866）で Windows でも書ける。ドラッグの layout の費用は、幅が変わった 1,000 の行の layout で、窓の幅の変更と同じ種類だった

Rejected:
  - Expander の中身を切り抜く箱の `Height` を、前のフレームの layout の結果から毎フレーム書く（Fluent v9 の `Collapse` が `scrollHeight` まで `maxHeight` を動かす形に近い）（中身の高さが途中で変わると 1 フレーム遅れ、開き終えた時に書いた高さを外す必要がある。3 巡目の 1）
  - Expander の高さを一度に変え、中身の変形だけを動かす（WinUI の `Expander.xaml` の `TranslateY`）（下の区画が跳ぶ。3 巡目の 1）
  - 区切りの役を Slider にする（今すぐ書けるが、支援技術が区切りをスライダーと読み上げ、どの相手もしない。3 巡目の 2）
  - 区切りの `Range` とハンドラを外す（Avalonia 12.1.4 の `GridSplitter` と Windows Community Toolkit の `SizerAutomationPeer` の形）（上流の 1 行の直しで届く APG の形を自分から捨てる。3 巡目の 2）
  - 区切りの `Range` を読み取り専用の値として出し、上流には何もしない（同じ理由。3 巡目の 2）
  - 区切りに、離すまで線だけを描く設定を足す（Avalonia 12.1.4 の `GridSplitter.ShowsPreview`、`GridSplitter.cs` 40〜41 行目）（費用の元の行の layout を直さず、窓の縁を引く時は同じ費用が残る。比べる相手と比べた後に要れば足せる。3 巡目の 3）
  - 区切りのドラッグ中だけ並べ直しを間引く（区画の端がポインタから遅れ、どの相手もしない。3 巡目の 3）
  - 並べ替えで、部品が一覧のシグナルを自分で書き換える（WinUI の `TabView` は、ドラッグで並べ替えた時に `TabItemsSource` の集まりを自分で書き換える。microsoft-ui-xaml `63a885f3d6` の `controls/dev/TabView/TabView.cpp` 1871〜1872 行目）（一覧はアプリのシグナルで、部品が書くと、アプリの持つ順と部品の書いた順が 2 か所になる。閉じることを要求で出す 9 巡目の決定とも合わない。PR #1091 の問い 2）
  - 並べ替えの要求を、動かした項目と前後の項目の組で出す（新しい位置の数だけで足り、ドラッグとキーの両方で同じ形になる。PR #1091 の問い 2）
  - Viewbox に、縮めるだけか大きくもするかの引数を持たせる（Avalonia 12.1.4 の `Viewbox.StretchDirection`）（縮めるだけの形は `ImageFit.ScaleDown` で表せ、`Image` と同じ言葉で足りる。PR #1091 の問い 3）
  - Viewbox を `ImageFit` でなく、新しい列挙で受ける（同じ意味の言葉が 2 つになる。8 巡目で `ImageFit` を使うと決めた。PR #1091 の問い 3）

Decision（行 B3 の Grill の 4 巡目、2026-12-06 にオーナーが 8 つの問い（8 は 8-1〜8-4）すべてを推奨のとおりに決定。Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454617437 ）:
  Tabs は帯の `TabStripOptions<T>? strip` と中身の `StackOptions? stack` を別々の引数で受ける（引数名 `stack` は 5 巡目でオーナーが決定、Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454654616 ）。見た目の関数には状態を `TabLook<T>`・`StepLook<T>` で渡す（欄はシグナル。`TabLook<T>` は実装の 2 つ目、`StepLook<T>` は実装の 4 つ目でオーナーが決定、設計書 §13.1「見た目の関数に渡す状態」）。閉じるボタンは部品が作り、中身のアイコンを `TabStripOptions.CloseButton` で受ける。帯と組んだ Stack の中身は TabPanel にし、単独の Stack には役を付けない。区切りの線と当たりの幅は `SplitViewOptions.Splitter` と `HitThickness` で受ける。Accordion は 3 つの多重定義のまま。閉じた Expander と Accordion の中身は初めて開いた時に作り、閉じ終えたら `Hidden` と `Scope.Pause` にする。区画が 1 つの SplitView は区切りを作らない。Expander を開いても外のスクロールを動かさない。Stack が作った子は一覧から消えた時に捨て、外の Scope が持つ中身は捨てない。`KeyboardStep` と `HitThickness` は論理画素で持つ

Reason:
  各部品の options をそのまま受ければ欄が重ならない（Flutter 3.47.8 の `TabBar` と `TabBarView`）。段の番号と状態と閉じるボタンは疑似状態で表せない（zed v1.25.3 の `crates/ui/src/components/tab.rs` 35〜36 行目も状態を値で受ける）。閉じるボタンの a11y の名前と Tooltip を部品の 1 か所が保証する（zed の `crates/workspace/src/pane.rs` 3021 行目）。`SemanticsRole.TabPanel` は行 AX1 からあり、Flutter の `TabBarView` も各ページを tabPanel の役で包む（`material/tabs.dart` 2376 行目）。閉じた中身の隠し方は Flutter の `Expansible`（`widgets/expansible.dart` 454〜459 行目）と同じで、Tab とナレーターが見えない中身に届かない。端の場合は、比べた相手の形（zed の `pane_group.rs` 52・69〜77 行目と `pane.rs` 2135 行目、Avalonia 12.1.4 の `GridSplitter.cs` 46〜47 行目、Windows Community Toolkit `73f0834` の `SizerBase.Properties.cs` 74〜75 行目）に合わせた

Rejected:
  - Tabs を `TabStripOptions<T>` だけで受ける（中身の切り替えの動きを Tabs から渡せない。4 巡目の 1）
  - Tabs 用の `TabsOptions<T>` に帯の欄と中身の欄を並べる（Avalonia の `TabControl`、WinUI の `TabView` の形）（帯の欄が 2 つの record に重なり、片方に足し忘れる。4 巡目の 1）
  - 見た目の関数に項目だけを渡し、状態は疑似状態で付ける（XylemUI の `SegmentedButton`・`Select`、Avalonia 12.1.4 の `TabItem.cs` 16 行目の `:selected`）（段の番号と状態と閉じるボタンを渡す口が別に要る。4 巡目の 2）
  - 閉じるボタンをテーマが作り、部品は閉じる処理と名前を渡す（WinUI の `TabView.xaml` 576 行目のテンプレートの `CloseButton`）（テーマごとに a11y の名前と Tooltip を付け直し、付け忘れを部品が防げない。4 巡目の 3）
  - 閉じるボタンを部品が `tab` の要素の後ろに自分で並べる（テーマが置き場所を選べない。4 巡目の 3）
  - Stack の中身をいつも Group にする（`SemanticsRole` に tabpanel が無いという誤った事実の上の案だった。4 巡目の 4）
  - 単独の Stack の中身も TabPanel にする（指すタブの無い tabpanel ができる。Flutter の `IndexedStack` も役を付けない。4 巡目の 4）
  - 区切りの見た目の口を持たず、線と当たりを定数にする（zed の `pane_group.rs` 22・1161 行目）（Fluent の線の色と太さ、ハイコントラストの上書きを入れられない。4 巡目の 5）
  - 区切り全体を差し替える口にする（Avalonia 12.1.4 の `GridSplitter` のテンプレート）（当たりとキーと a11y を部品が保証できない。4 巡目の 5）
  - Accordion のいくつも開く形を別の名前にする（Flutter の `ExpansionPanelList.radio`、`material/expansion_panel.dart` 213 行目）（名前が 2 つになり、シグナルの型で形が分かるので要らない。4 巡目の 6）
  - Accordion をいつも集合のシグナルで受け、`Multiple` で切り替える（Fluent v9 の `multiple`、`Accordion.types.ts` 42 行目）（1 つだけ開く形でもアプリが集合を持ち、1 巡目の 12 の `Signal<TKey?>` と合わない。4 巡目の 6）
  - 閉じた中身を部品を作った時に作る（Flutter の `Expansible` の既定、`widgets/expansible.dart` 263 行目）（開かれない中身まで作る。4 巡目の 7）
  - 閉じた中身を隠さず、倍率 0 で切り抜くだけにする（Tab とナレーターが高さ 0 の中身に届く。4 巡目の 7）
  - 区画が 1 つの SplitView の端に区切りを置く（動かしても何も分けず、a11y の値の指す相手がいない。4 巡目の 8-1）
  - Expander を開き終えた時に、中身が見えるように外のスクロールを動かす（比べた 5 つのどれもしない。長い中身を開くたびに見出しが流れる。4 巡目の 8-2）
  - Stack が作った子を、Stack の Scope が終わるまで保つ（閉じたタブの数だけメモリが増える。状態を残したいアプリは中身の Scope を自分で持てる。4 巡目の 8-3）
  - `KeyboardStep` と `HitThickness` を物理画素で持つ（DPI が高いほど一歩と当たりが小さくなる。4 巡目の 8-4）

---

## Expander と Accordion の細部（行 B3 の実装の 5 つ目）

Decision（PR #1331 のレビューの B1 から出た P1〜P4。2026-12-13 にオーナーが 4 つとも推奨の (a) に決定。Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7667112566 ）:
  開け閉めの途中で向きが変わると、今の倍率から、新しい向きの長さに残りの距離の割合を掛けた長さで戻る（P1）。Accordion の見出しは、同じキーの項目の新旧が `EqualityComparer<T>.Default` で違う時だけ作り直す（P2）。いくつも開く形の集合に項目に無いキーがあっても、書き換えず何も開かない（P3）。Expander と Accordion の見出しの中のアクセスキーは、見出しを押して開け閉めする（P4）。§13.1「入れ物の組」の「実装の 5 つ目の P1〜P4」

Reason:
  P1 は跳ばずに、戻る距離に見合った時間で戻る（Flutter 3.47.8 の `animation/animation_controller.dart` 652〜666 行目）。P2 は値の変わらない区画の見出しを作り直さないので、一覧の一部が変わった時の費用が小さく、record の項目も値で比べられる。P3 は Fluent v9 と Flutter と同じで、1 つだけ開く形の問い 3 とそろう。P4 は WinUI・Avalonia・GTK の 3 つがそろってこの動きである

Rejected:
  - 向きが変わったら、新しい向きの動きを端から全部やり直す（WinUI 3f2cbed9 の `controls/dev/Expander/Expander.xaml` 43・56 行目の `DiscreteDoubleKeyFrame KeyTime="0"`）（途中の位置から端へ跳ぶ。P1）
  - 向きが変わったら、今の倍率から、新しい向きの長さを全部使って戻る（少し戻すだけでも、全部の長さがかかる。P1）
  - 一覧が変わるたびに、残る区画すべての見出しを作り直す（Flutter 3.47.8 の `material/expansion_panel.dart` 395 行目は build のたびに `headerBuilder` を呼ぶ）（値の変わらない区画も作り直す。P2）
  - 項目の参照が違う時だけ見出しを作り直す（値の同じ record を作り直した一覧で、すべての見出しを作り直す。P2）
  - いくつも開く形で、項目に無いキーを集合から外して書き直す（キーが一覧に戻った時に開かなくなり、問い 3 の 1 つだけ開く形と動きが違う。P3）
  - 見出しのアクセスキーで見出しにフォーカスを移すだけにする（Primitives の、ホストの無いアクセスキーの既定）（WinUI・Avalonia・GTK のどれとも違う。P4）

---

## 行 B3 のテーマ（実装の 7 つ目）

Decision（2026-12-13 にオーナーがすべて推奨のとおりに決定。Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668457130 ）:
  実装の 7 つ目を 2 つの PR に分ける。7a は Tabs の帯の 2 つの形、Stepper、区切りで、7b は Expander、Accordion、GroupBox、測ること 8・9、Narrator である。公開 API と値の表は、7a の最初のコミットで §13.1 に書く（Q0）。下線の形と文書のタブは別の関数にする（Q1）。下線の選んだ印は前のタブから滑らせる（Q2）。Accordion は大きさ 4 種と印の位置 2 つを写し（Q3）、高さだけを 200 ms・(0.8, 0, 0.2, 1) で動かす（Q4）。Expander の印は下向きの字を回す（Q5）。GroupBox は Card の outline の形の枠にする（Q6）。Stepper は番号の丸と名前を線でつなぐ（Q7）。区切りの当たりの幅は 8 にする（Q8）。WinUI から写す部品の色は Fluent 2 のトークンに置き換える（Q10）。

Reason:
  見積もりは合わせて 4,500〜5,500 行で、1 回のレビューで読める大きさを超える。設計の Issue を作らずに、B3 の前の PR と同じく設計を PR の docs に書く。下線のタブと文書のタブは、上流でも別の部品で、受ける設定が重ならない。上流と同じ見た目にするため、印の動き・大きさ・印の位置は上流を写す。不透明度の動きは、Primitives の `ExpandMotion` に欄を足すほどの違いがない。GroupBox の役（中身を箱で区切る）に合うのは枠の形である。区切りの当たりは、区画の端のスクロールバーを奪わず、マウスでつかめる幅にする。テーマ全体の色を 1 つのトークンの組で決めれば、ブランドの色とハイコントラストの上書きがそのまま効く（Calendar の問い 1 と同じ）。

Rejected:
  - 実装の 7 つ目を 1 つの PR のままにする（1 回のレビューで読み切れない）
  - 設計だけの PR を先にマージする（設計の Issue を作れず、B3 の前の PR の形とも違う。Q0）
  - 1 つの関数で、タブの帯の形を列挙で選ぶ（2 つの形の設定が重ならず、使わない引数が残る。Q1）
  - 選んだ印を滑らせず、新しいタブにすぐ移す（react-tabs の `useTabAnimatedIndicator.styles.ts` 23〜28 行目の動きと違う。Q2）
  - Accordion の大きさを Medium、印の位置を Start だけにする（`AccordionHeader.types.ts` 5〜6 行目の設定の一部が使えない。Q3）
  - Accordion の開け閉めで、不透明度も動かす（Primitives の `ExpandMotion` に欄を足すことになる。Q4）
  - Expander の印の字を、開け閉めの始まりに一度に替える（WinUI の Lottie の動き、`Expander_themeresources.xaml` 281〜287 行目から遠い。Q5）
  - GroupBox を見出しの文字だけにする、または見出しの後ろに線を引く（中身の範囲が見えない。Q6）
  - Stepper に番号の丸を使わず、下線のタブに状態の字を添える（段の番号と状態が一目で読めない。Q7）
  - 区切りの当たりの幅を 16 にする（Fluent の `useTableResizeHandleStyles.styles.ts` 23〜24 行目。両側の区画に 8 ずつ重なり、端のスクロールバーを奪う。Q8）
  - 区切りの当たりの幅を 4 にする（zed の `pane_group.rs` 22 行目。マウスでつかみにくい。Q8）
  - WinUI の色の資源（`Common_themeresources_any.xaml`）を Theme.Fluent に足して使う（トークンの組が 2 つになり、ブランドの色とハイコントラストの上書きが効かない。Q10）
  - 文書のタブの `Compact` で、選ばれていないタブの label を幅 16 で切り取る（label がアイコンを先頭に置く約束が要り、約束を破った label は文字の端が出る。WinUI は文字の ContentPresenter だけを畳む、`TabView.xaml` 484〜490 行目。2026-12-13 にオーナーがアイコンだけを残す形に決定、https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668631744 ）
  - 文書のタブの `Compact` で、選ばれていないタブの label 全体を隠す（アイコンも消え、WinUI の 16 のアイコンの列が残らない。同じ決定）
  - 文書のタブのアイコンの大きさ 16 と文字までの間 10 を、テーマが書かず XML docs に書くだけにする（値の表の 2 行がテーマで効かない。WinUI の IconBox は 16 に収めて Margin 0,0,10,0 を書く、`TabView_themeresources.xaml` 246〜247 行目。同じ決定）

## 行 B3 のテーマ: 下線のタブのアイコン（実装の 7a）

Decision（2026-12-13 にオーナーが B に決定。Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668579456 ）:
  Primitives に internal の目印を 1 つ足し、`Primitive.Icon` で作ったノードを見分ける。下線のタブは、選ばれたタブのアイコンを `colorCompoundBrandForeground1` に、文字を `colorNeutralForeground1` にし、アイコンと文字の間に大きさの間を置く。

Reason:
  公開 API の `label` はタブの中身を 1 つのノードで返すので、テーマはどのノードがアイコンかを知れない。上流は icon と content を別のスロットに持ち、選ばれたタブのアイコンだけをブランドの色にする（react-tabs の `useTabStyles.styles.ts` 158〜177 行目）。目印があれば、上流と同じ見た目になる。

Rejected:
  - A: テーマはタブ全体の文字の色だけを書き、アイコンは文字と同じ色にする（選ばれたタブのアイコンがブランドの色にならず、上流と違う）
  - C: テーマは間も色の区別も書かず、アプリに任せる（どのアプリも同じ見た目を自分で作ることになる）

## 行 B3 のテーマ: ハイコントラストの選ばれたタブのアイコン（Issue #1540）

Decision（2026-12-21 にオーナーが、問いに対して推奨の A を選んだ。Issue #1540 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1540#issuecomment-7911477952 ）:
  ハイコントラストで、transparent と subtle の見た目の選ばれたタブのアイコンは、タブのホバーと押下の間だけ `HighlightText`（`colorNeutralForeground1Hover`・`…Pressed`）にする。休みの時は `colorCompoundBrandForeground1`（`Highlight`）のままにする。

Reason:
  上流（microsoft/fluentui `f9720c35`）のトークンの組のままでは、ホバーと押下の背景もアイコンも `Highlight` になり、アイコンが消える（`highContrastColor.ts` 52〜53・111〜112・122〜123 行目、`useTabStyles.styles.ts` 93〜98・120〜125・158〜167 行目）。上流はこの 2 つの見た目に forced-colors の上書きを持たない。上流が Highlight で塗るタブ（filled-circular）の forced-colors のホバーは、文字とアイコンを `HighlightText` にする（`useTabStyles.styles.ts` 255〜268 行目）。WinUI の TabView のハイコントラストも、ホバーと押下は Highlight の上に HighlightText である（`DocumentTabLooks` に写したもの）。上流から外れるのは前景が見えなくなる 2 つの状態だけで、休みの時は上流のトークンのままである。

Rejected:
  - B: ブラウザーの強制色を写し、ハイコントラストの transparent と subtle のタブのホバーと押下で背景を Highlight にせず、Highlight の指示線（`useTabStyles.styles.ts` 359〜366 行目。灰色なのは、強制色でない時の 346〜358 行目）だけで示す（選ばれていないタブのホバーも変わり、見た目をトークンで決める §13.2 の方針から外れる。Chromium の強制色の振る舞いは確かめていない）
  - C: ハイコントラストでは、選ばれたタブのアイコンにブランドの色を付けず、いつも文字の色にする（休みの時も上流のトークンの値から外れる）

## 行 B3 のテーマの Stepper と区切り（実装の 7a）

Decision（2026-12-13 にオーナーが 4 問とも推奨のとおりに決定。Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668579456 と https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7668631744 ）:
  段をつなぐ線は、段の節点の中に絶対配置で置く。段の節点は丸と名前だけを流れに入れ、フォーカスの輪はそれだけを囲む。線は長さ 16 の固定で、段の後ろの余白（8、線、8）に描き、最後の段には出さない（Q-a）。ハイコントラストの誤りの段は、Canvas の塗りに ButtonText の枠と「!」を描く（Q-b）。区切りの線は layout では strokeWidthThin のまま幅を変えない。ドラッグ中とフォーカス中の strokeWidthThick の線は、その上に中心をそろえて描き、両側の区画に 0.5 ずつはみ出させる（Q-c）。段の節点には、四辺に spacingHorizontalXS（4）の余白と borderRadiusMedium の角丸を付け、段と線の間の 8 は節点の端から測る（Q-d）。

Reason:
  Primitives の Stepper では、`step` の返す要素がそのままフォーカスを取る段の節点になる（`TabStrip.cs` 586〜604 行目）ので、線は段の中に置くしかない。Flutter の横の Stepper は、フォーカスがアイコンと名前だけを囲む（`material/stepper.dart` 885〜911 行目）。線の長さ 16 は、Flutter の `_buildLine`（480〜484 行目）である。トークンのままでは、誤りの段の塗り（WindowText）と「!」（ButtonText）が黒の HC で同じ白になる。CSS の forced-colors は背景を Canvas に、文字を CanvasText にし、Fluent の Badge は HC でも見えるように透明な枠を持つ（`useBadgeStyles.styles.ts` 29〜30 行目）。zed は区切りの線を区画の端に重ねて描く（`pane_group.rs` 1336〜1341・1546〜1549 行目）。この形なら、押した時とフォーカスが移った時に、区画が動かず、layout も走らない。輪は InnerRing なので、余白が 0 だと幅 2 の輪が丸と文字に重なる。

Rejected:
  - 線を段の中の流れに入れ、flex-grow で帯の幅いっぱいに伸ばす（フォーカスの輪が線まで囲む。テーマが Stepper の根から帯の list をたどることになる。Q-a）
  - 伸ばす線を、輪で囲まずに描く（祖先のフォーカス表示の状態を部品の見た目に渡す機能が Core に要る。Q-a）
  - 誤りの段を、WindowText の塗りに Canvas の「!」で描く（forced-colors の描き方と逆になる。Q-b）
  - 区切りの layout の幅を、ドラッグ中とフォーカス中に 1 から 2 にする（押した時とフォーカスが移った時に、区画が 1 px 動き、layout が 1 回走る。Q-c）
  - 段の節点の余白を 0 にする（輪が丸と文字に重なる。Q-d）
  - 段の節点に、下線のタブの medium の余白（spacingVerticalM・spacingHorizontalMNudge）を付ける（段の高さが 48 になる。Q-d）

## 行 B3 のテーマ: 上流と違う所（実装の 7a）

Decision（2026-12-13 にオーナーが D1〜D4 を 4 つとも (a) に決定。Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7669766915 ）:
  下線の印は幅を動かして端の丸みを保つ（D1）。円の形のタブの内側の輪は上流と同じく太さ 1 にする（D2）。親のホバーと押下に従う子の色は、Core に口を足す行 P02d5（Issue #1360）で写し、7a は子を休みの時の色で出す（D3）。下線のタブのアイコンの大きさ 20 と 24 はテーマが書く（D4）。

Reason:
  始まりと終わりの印は上流と同じで、端が楕円になるのは CSS の transform の副作用である（D1）。内側の輪の太さの違いは見て分かる（D2）。親の状態で子の見た目を変える口は他の部品にも効くので、別の行で設計する（D3）。文書のタブでアイコンの大きさをテーマが書く決定と同じ形にする（D4）。

Rejected:
  - 印を `scaleX` と同じく端ごと伸ばす（react-tabs の `useTabAnimatedIndicator.styles.ts` 36〜49・88〜109 行目。印の節点に伸縮の変形が要る。D1）
  - 円の形のタブの内側の輪も太さ 2 にする（`useTabStyles.styles.ts` 327〜341 行目の太さ 1 と違う。D2）
  - 親の状態に従う子の色を写さない（上流との差が残る。D3）
  - 7a の中で Core に口を足す（7a が Core の設計を含んで大きくなる。D3）
  - アイコンの大きさをアプリ任せにして XML docs に書く（どのアプリも同じ大きさを自分で書くことになる。D4）

## 行 B3 のテーマ: Stepper の選ばれた段の名前（実装の 7a）

Decision（2026-12-13 にオーナーが (3) に決定。Issue #1089 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7669811584 ）:
  選ばれた段の名前の太さは変えず、色だけを変える（Flutter の `material/stepper.dart` 680〜693 行目と同じ）。

Reason:
  Fluent v9 には Stepper が無く、写す元は Flutter である。太さを変えなければ、選ぶたびに後ろの段がずれず、選択の 1 フレームの layout も見た目のない Stepper と同じ 11 ノードで済む（JIT の目安。太くすると 129 ノード）。

Rejected:
  - 選ばれた段の名前を body1Strong にする（選ぶたびに後ろの段が太字の幅の差だけずれ、layout が 129 ノードに広がる）
  - react-tabs の `reserveSelectedTabSpace`（`TabList.types.ts` 53〜60 行目、`useTabStyles.styles.ts` 755〜769 行目）の形で、太い名前の幅を前もって取る（段はずれないが、layout が 290 ノードに増え、`label` を段ごとに 2 回呼ぶ）

## 部分木のつなぎ替え（行 RP1）

Decision（Grill の 9 巡目、Issue #916）:
  生きた部分木を Scope ごと別の親へ移す Core の操作を、行 RP1 として行 DK1 の実装の前に作る。移した後も、フォーカス、ポインタのキャプチャ、IME の変換、a11y の節の ID を保つ。

Reason:
  行 DK1 のパネル（端末やエディタ）は、グループや窓の間を動く。Flutter 3.47.8 は `GlobalKey` を持つ widget の部分木をつなぎ替え（`packages/flutter/lib/src/widgets/framework.dart` 122〜124 行目）、Avalonia 12.1.4 は親から外したコントロールを別の親に入れ直す（`src/Avalonia.Base/Visual.cs` 677〜681 行目）。どちらも、移した部分の状態を保つ。

Rejected:
  - パネルを動かすたびに作り直す（案 a）（端末やエディタのパネルが動くたびに、スクロールの位置と取り消しの履歴を失う。作り直す形とつなぎ替える形の時間と割り当ては、1,000 ノードと 10,000 ノードのパネルで行 RP1 が測る。Grill の 9 巡目、Issue #916）
  - 鍵で見つけて移す（Flutter の `GlobalKey` の形）、または命令で移す（移せる中身は物で持ち、`Place()` で置く。Issue #1897）
  - 置かれていない中身を、フレームの終わりに捨てる（パネルを一時的に閉じただけで状態を失う。Issue #1897）
  - フレームの終わりにも 2 か所にある時、後から置いた方に出す（アプリの誤りが見えなくなる。Issue #1897）
  - 移した先のテーマと言語に合わせる（Issue #1897）
  - どこにも置かれていない間も Effect を動かし続ける（見えないパネルの更新が毎回走る。PR #1908）
  - 作った所が終わったら、別の所に置かれている中身も捨てる（見えているタブが、別の窓や区画を閉じただけで消える。Issue #1897）
  - `Place()` が中身の根をそのまま返す（親の入れ物は、受け取ったノードを覚えて自分の設定を書く。`Stack` は隠したページに `Hidden` を、Grid は子にマスの番号を書き、`Show` は覚えたノードを次の部品と取り替える。根をそのまま渡すと、移した先でも前の `Hidden` とマスが残り、前の入れ物は自分の子でないノードを取り替えようとする。置き場所ごとの箱を返す形なら、設定は箱に残る。2026-12-26 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1945#issuecomment-8071998446）

独立した窓の間の移動（2026-12-26 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1908#issuecomment-8071118929）:
  アプリ全体で 1 つの `UiTree` を持ち、窓はその木の根の 1 つにする。

Reason:
  移した中身の番号と状態がそのまま残り、窓が 1 枚のアプリのフレームの時間は今と幅が重なる（描き直し 1.64 ms、今は 1.65 ms。`docs/benchmarks/rp1-window-trees.md`）。

Rejected:
  - 窓ごとの木のまま、番号を引く共通の表を足す（中身を移さない、窓が 1 枚のアプリでも、フレームの時間の中央値が 5〜13 % 長い。窓を閉じた後に残るメモリは 1.2 MB で、選んだ形の 19.6 MB より少ない）
  - 窓をまたぐ時だけ作り直す（移した中身の状態を失う。残るメモリは 1.1 MB）
  - 1 つの木のアリーナを 64 個ずつに区切り、空いた区切りを手放す（残るメモリは 9.8 MB に減るが、窓が 1 枚でも、1,000 個の色を書く時間が 45 µs から 60 µs へ、全部の並べ直しが 13 % 長くなる）

1 つの木の作り方（行 RP1 の PR 2 の設計、PR #1982。上の決定と今のコードから導いた。契約は §2.7「アプリで 1 つの木」）:
  並べた後の処理の表と、窓に 1 つの値は窓が持ち、ノードから引くだけの表は木が持つ。時計は窓ごとに残す。画像のキャッシュも、この時は窓ごとに残した（2027-01-02 に、アプリに 1 つへ替えた。下の「別の窓へ移す時の動き」）。窓の番号は、その窓のノードがすべて解放されてから返す。

Reason:
  1 つの窓のフレームが、ほかの窓の分を回さない。部分木が窓を移る時に動かす行も少ない。

Rejected:
  - 並べた後の処理の表を木に残し、回る時に窓で絞る（窓が増えるほど、どの窓のフレームも、ほかの窓の行の数だけ長くなる）
  - 部品の表を、全部窓に移す（ノードから引くだけの表の行も、部分木が窓を移るたびに探して移すことになる）
  - アプリに 1 つの時計にする（Flutter と Avalonia の形。窓ごとに更新の間隔が違い、隠れた窓は止まる決まり（§2.11）に合わない）
  - 窓の番号に世代を付け、閉じた時にすぐ返す（どのノードも世代の分だけ大きくなる。生きたノードがある間は返さなければ、世代は要らない）
  - 別の窓で作った要素を子にした時、黙って移す（要素の Scope は作った窓の物なので、その窓を閉じた時に中身が消える）

別の窓へ移す時の動き（2027-01-02 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8299408704 と https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8299419991 と https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8300755865。契約は §2.7「別の窓へ移す時」）:
  フォーカスは中身に付いていき、元の窓が前に出ていた時は先の窓を前に出す。押している途中の操作は取り消す。画像は途切れずに出す。中身から開いた窓は、持ち主が先の窓に替わり、ポップアップは閉じる。作った窓を閉じた後のテーマは、今いる窓に従う。先の窓が前に出ていて利用者がそこで入力している時は、打っている欄のフォーカスを残す。中身から開いたモーダルの窓とダイアログは、答えるまで元の窓に残す。画像のキャッシュはアプリに 1 つにする。最初の決定（Grill の 9 巡目）の「ポインタのキャプチャ、IME の変換、a11y の節の ID を保つ」は、同じ窓の中で移す時だけに当たる。

Reason:
  入力の途中で中身を移しても、そのまま打ち続けられる。押している途中の操作を続けると、途中で座標の基準が別の窓に替わる。変換は OS の側で窓ごとの入力の相手に結び付くので、確定してから移す。画像のキャッシュがアプリに 1 つなら、移しても画像の側は何も替わらず、同じ画像を出す窓が増えてもデコードとメモリは増えない。Flutter も 1 つである（`packages/flutter/lib/src/painting/binding.dart`）。

Rejected:
  - フォーカスは付いていくが、先の窓を前に出さない（次に打った文字が、元の窓へ行く）
  - 移した時にフォーカスを外す（Avalonia の形。打ち続けるには、先の窓の欄を選び直すことになる）
  - 押している途中の操作を、先の窓で続ける（Flutter の形。座標の基準が途中で替わる）
  - 画像を先の窓で読み直す（読み込みが済むまで、絵が消える）
  - 中身から開いた窓の持ち主を、元の窓のままにする（元の窓を閉じると、先の窓で使っている中身の窓まで閉じる）
  - 打っている欄からも、移ってきた中身がフォーカスを取る（アプリが裏の窓から部品を引き取っただけで、次に打った文字が別の欄へ行く）
  - 中身から開いたモーダルの窓を、先の窓へ一緒に移す（先の窓が突然使えなくなる）
  - 画像のキャッシュを窓ごとのままにし、移す時にテクスチャを手渡す（同じ動く画像が 2 つの窓に分かれると、デコーダを 2 つに分け、新しい方を今のフレームまで進めることになる）
  - 作った窓を閉じた後も、閉じた時のテーマを保つ（OS の明るい・暗いを替えても、移した中身だけが前の色で残る）

---

## ドッキング（行 DK1）

Decision（Grill の 13 巡目、Issue #931）:
  配置は、葉がタブのグループの N 分岐の分割の木で、文書の区画を区別し、子が 1 つの節をたたみ、窓全体の端に置く的を持つ（案 c）。深さ 4 で 20 パネルの layout の費用を測って確かめる。配置は `Signal<DockLayout>`（不変の木）と ID で引くパネルの定義で持ち、保存は配置のデータを返してアプリが書く。浮いたパネルは同じ `UiTree` の別の根を持つ OS の窓にし、浮かせる機能を最初から入れる。実装は行 MW1 の実装と行 RP1 の後。

Reason:
  zed v1.25.3 は、中央の N 分岐の木（`crates/workspace/src/pane_group.rs` 296〜299・648〜653 行目）と 3 つのドック（`crates/workspace/src/dock.rs` 324〜328 行目）を組み合わせる。道具のパネルを窓の端に置いたまま、文書の区画を自由に分けられるのは、この形である。

Rejected:
  - 窓全体を 1 つの分割の木にし、文書の区画を区別しない（案 a）（道具のパネルを窓の端に置いたまま文書を並べ替えることができない。zed v1.25.3 も、木は中央だけで、端はドックである。Grill の 13 巡目、Issue #931）
  - 中央の区画の周りに決まった数のドックの場所を置く（案 b。Qt の `QMainWindow` の 4 つの場所（DK1 の調査が Qt の文書で読んだ）、zed v1.25.3 の `DockPosition` の左・下・右）（入れ子を許さないと、文書の区画を 4 つに分けるような配置を表せない。同じ Grill）
  - 配置の保存をフレームワークが持ち、ファイルに書く（zed v1.25.3 は配置を自分の SQLite のデータベースに書く（`crates/workspace/src/persistence/model.rs` 9 行目の `sqlez`、179〜232 行目の `Column` と `Bind`））（どこに何の形式で置くかはアプリが決めることで、フレームワークがファイルの入出力を持つことになる。データを返してアプリが書き、読み戻しでは版の違うデータと知らないパネルを落とす。同じ Grill）
  - 浮かせない DK1 を先に出す（行が名指すドッキングの機能が欠ける。Qt と Dock は浮かせる（DK1 の調査が文書で読んだ）。zed v1.25.3 の `crates/workspace/src` には、パネルを別の窓へ切り離す動作が無い（`MoveToNewWindow`・`move_to_new_window`・`tear_off`・`float` を grep した）。浮いたパネルは行 MW1 の複数ウィンドウと行 RP1 のつなぎ替えの上に作るので、DK1 の実装をその後に置く。同じ Grill）


Decision（行 DK1 の Grill、Issue #2060。1 巡目の 13 問、2 巡目の 29 問、設計を書く時の問い。どれも 2026-12-26 にオーナーが推奨の案で決めた）:
  部品は `Dock(layout, options)` で、パネルは文字の ID で引く `DockPanel`（配置が ID から定義を返す関数を持つ）（`Kind` で文書と道具を分ける）である。落とす先は薄い色の面で見せ、道具は文書の区画にも入れ、端へ畳め、閉じても場所を覚える。浮いた窓は分けた木を持てる。閉じた後は直前に見ていたタブを選び、最後のタブを閉じた区画は消す。Ctrl+W、Alt+1〜9・Alt+0、F6・Shift+F6、Ctrl+Alt+矢印をドックの中に付ける。配置は種類ごとの型の不変の木で、7 つのメソッドが新しい配置を返し、JSON の文字列に 2 つの版を付けて保存する。設計書 §13.1「ドッキング」。

Reason:
  Visual Studio、VS Code、Qt、Dock、AvalonDock を読み、利用者が見て操作する形と、アプリが配置を書いて読む形を、1 つずつ決めた。どの問いも、根拠と上流の版は設計書の各項と `#2060` のコメントにある。

Rejected:
  - 落とす先に方位の印（guide diamond）を出す（Visual Studio、Dock、AvalonDock の形）（小さな印の外では何も起きず、タッチとペンでは印に合わせにくい。問い 1）
  - 道具と文書を混ぜない（zed の形）。どちらへも入れる（問い 2。混ぜないと端末を大きく見られない。どちらへもだと、文書の区画を区別した 13 巡目の決定の意味が薄れ、文書を開く先が分からなくなる）
  - 道具を端へ畳まない（問い 3）。閉じた道具の場所を覚えない（問い 4）
  - 浮いた窓に区画を 1 つだけ入れる、パネルを 1 つだけ入れる（問い 5。別の画面へ出した窓の中で、もう一度分けられない）
  - 閉じた後に「次、無ければ前」を選ぶ（ドックの外の Tabs の決まり）（問い 6。文書を行き来する時、直前の文書に戻れない。VS Code の `focusRecentEditorAfterClose` と zed の既定も直前のタブ）
  - 最後のタブを閉じた区画を空のまま残す（問い 7。空の区画が増えていく。VS Code の `closeEmptyGroups` も消す）
  - Ctrl+W と Alt+数字の片方だけ、または付けない。F6 で区画を巡らない（問い 8・9）
  - パネルをマウスでしか動かせない（問い 10。キーだけの利用者が配置を変えられない）
  - 浮かせる近道を置かない（問い 11）。パネルごとの制限を持たない、組の名前（Dock の `DockGroup`）を持つ（問い 12。組は、ドックを 2 つ置けば作れる）
  - 区画を一時的に広げない（問い 13）
  - 名前 `DockSite`・`DockingManager`（2-1）、ID をアプリの型 `TKey` にする（2-2。保存の時に文字との行き来をアプリが書くことになる）、文書と道具を別々の型にする、`Anchorable` の名前（2-3）、題名を `string` にする（2-4。題名が変わるたびに定義を作り直す）
  - 制限を `IsClosable` の形にする（2-5。`TabStripOptions.IsClosable` は項目ごとの関数で、形が違う）、端を左・右・下の 3 つにする（2-6。Visual Studio、Qt、Dock、AvalonDock は 4 つ）
  - 節を 1 つの型 `DockNode` と `Kind` で表す（2-7。分ける節にタブの欄があるような、ありえない形が作れる）、配置を変える関数を静的な `DockLayouts.Move(layout, …)` にする（2-8）
  - 区画に ID を付けて落とす先を指す（2-9。区画は消えたりできたりするので、アプリがその ID を追い続けることになる）、新しい文書をいつも左上の区画に開く（2-10）
  - 保存をバイト列にする（Qt の `saveState` の形）（2-11。人が読めず、アプリの設定ファイルに入れにくい）、版をフレームワークの形の版だけにする（2-12。アプリがパネルの組み方を変えた時に、古い配置を捨てられない）
  - 最近使った順を保存しない（2-13）、端の大きさも割合で保つ（2-14。窓を広げても文書の幅が増えない）
  - キーの動作を `TabsActions` に足す（2-15。ドックだけのキーだと分からない）、Ctrl+Alt+矢印の先に区画が無い時に何もしない（2-16）
  - 区画を広げる操作に既定のキーを付ける（Ctrl+Shift+M、VS Code の Ctrl+K Ctrl+M）（2-17。中身が同じキーを使うと、パネルによって広がったり広がらなかったりする）
  - 浮いた窓を細い道具の窓の枠にする、タイトルバーの中にタブの帯を入れる（2-18）。OS の閉じるボタンで中のパネルを元の窓へ戻す（2-19。閉じるボタンが閉じる意味でなくなる）。浮いた窓を決まった大きさで出す（2-20）
  - 落とす先を灰色の面にする、ブランドの色を 30 % の濃さで塗る（2-21。下の中身の色と混ざる）。タブの間に縦の線を出す、ほかのタブを横へずらす（2-22。同じ帯の中の並べ替えと違う動きになる）
  - フォーカスのある区画を枠で囲む、見せ分けない（2-23。枠は中身の端を隠し、分ける線と重なる）。道具の区画を Visual Studio の題名の帯と下のタブの形にする、文書と同じ形にする（2-24。文書と道具を見分けられない）
  - 畳んだ道具をアイコンだけで見せる（2-25）。ポインタが外へ出て 1 秒で隠す（2-26。読んでいる途中の出力が消える）
  - 動かした結果を読み上げない（2-27。キーで動かした時、どこへ動いたかを知る手段が無い）。メニューを閉じる・浮かせる・移す だけにする（2-28）。区画の最小の大きさを決まった 100 にする（2-29）
  - 文書の無い文書の区画をいつも空にする、広げる操作を利用者だけにする、アプリが `MovableContent` を渡す、F6 を画面の左上から巡る、文書の区画に広げるボタンを置かない、メニューを「フロート」「ドッキング」「区画の最大化」の言葉にする、項目を `Pinned`・`Closed` の名前にする（設計を書く時の 7 問）
  - 分けるとまとめるの境を外側の 3 分の 1 にする、「移動」で隣に区画が無い時に「新しい区画」と別の言葉で出す、フォーカスの無い区画の印を `colorNeutralForeground3` にする、制限で使えないボタンを灰色で残す（設計を書く時の最後の 4 問。最後のボタンは、消しても並びが崩れない）
  - パネルの定義を、定義の要るメソッドが毎回受け取る（`layout.Close(id, panels)`）（呼ぶたびに同じ関数を書き、違う関数を渡すと配置と画面が食い違う）。開く時に種類を書く（`Open(id, target, kind)`）（同じ事を定義と `Open` の 2 か所に書き、置けない所に置いても例外にならない）。`Dock(layout, panel, options)` の `panel` と `FromJson` の `known` を持つ形（配置が文書か道具かを知らず、`Close`・`Show`・`Open`・`Move` が決まったとおりに動けない）（https://github.com/YUKIKEDA/XylemUI/issues/2060#issuecomment-8091271777）
  - 外れた区画の割合を、隣の区画だけが受け取る（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2137#issuecomment-8111025311)、PR #2137。残りの区画どうしの比が変わり、どの区画が広がるかが、外れた区画の位置で決まる。オーナーは比例して分ける形を選んだ。ほかの製品とは比べていない）
  - 窓の端の的をタブの帯の上でも優先する（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2181#issuecomment-8119920068)。上に並ぶタブを、ドラッグで並べ替えられなくなる）
  - 落とした後もフォーカスを元の所に残す（同じ決定。VS Code と AvalonDock は落とした物へ移す）
  - 広げている間も「区画を広げる」のまま、オンの印を出す（同じ決定）
  - 続けて閉じたパネルを 1 つずつ全部読む、数だけを文にして読む（同じ決定）
  - 文書のタブに、使っている区画の印を足さない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2181#issuecomment-8285502987)。文書どうしを並べた時に、どちらを使っているか分からない）
  - 端から滑り出た道具を、中身だけにする（同じ決定。端へ戻すには、畳んだ名前を右クリックするしかない）
  - パネルの中身に、中身が要るだけの大きさを渡す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2181#issuecomment-8301773559)。高さや幅を決めた箱は縮まずに切れるが、広い箱が 1 つあると文も区画の外まで伸びて読めず、`Column` の中の `ScrollView` は全部の高さに伸びてスクロールできない。線のドラッグでは中身を何度も測り、10,000 ノードで 1 フレームの layout が 6,009 回から 51,092 回になる）

---

## 一覧と表（行 B4）

Decision（Grill の 9 巡目、Issue #916）:
  読むだけの表（行 B4）と編集できる表（行 DG1）を、1 つの列と行の形にする。格子の一覧（GridView）は、行 P02e2 のタイルの仮想化の上に作る。B4 の表は列の幅の変更と行の選択を持ち、見出しを押しての並べ替えは DG1 に置く。選択は Single・Multiple・Extended・None のモードと、アプリが持つキーの `SelectionModel<TKey>` で持つ。

Reason:
  表を 2 つに分けると、列の定義・選択・a11y の形が 2 つずつになる。仮想化した一覧は行をキーで見分けるので、選択と範囲の起点もキーで持つ。Win32 のリストボックスは、1 つを選ぶ（既定）、押すたびに切り替える（`LBS_MULTIPLESEL`）、Shift と組み合わせて選ぶ（`LBS_EXTENDEDSEL`）、選ばない（`LBS_NOSEL`）の 4 つを持つ（Microsoft Learn の「List Box Styles」、2026-11-14 に読んだ）。

Rejected:
  - 読むだけの表と編集できる表を、別の部品にする（DG1 の調査の案 b）（Avalonia 12.1.4 は、読むだけの表を `TableView : ListBox` にし（`src/Avalonia.Controls/TableView.cs` 15〜17 行目）、DataGrid は本体のリポジトリの外にある（12.1.4 のリポジトリに `DataGrid` の名のファイルは無い）。列・選択・a11y の形が 2 つずつになり、読むだけの表から編集できる表へ移るアプリは書き直す。Grill の 9 巡目、Issue #916）
  - 仮想化しない GridView を B4 で出す（仮想化した ListBox と食い違う半端な部品になる（`scope.mdc`）。Flutter 3.47.8 の `RenderSliverGrid` は、見える範囲の最初の番号から子を作り、外へ出た子を捨てる（`packages/flutter/lib/src/rendering/sliver_grid.dart` 561・607・616 行目）。同じ Grill）
  - 見出しを押しての並べ替えを B4 の表に入れる（Avalonia 12.1.4 の TableView は、見出しのドラッグでの幅の変更を持ち（`src/Avalonia.Controls/TableViewColumnHeader.cs` 55〜67 行目）、並べ替えを持たない（`TableView*.cs` と `Presenters/TableView*.cs` に sort の語が無い）。zed v1.25.3 の `Table` も幅の変更だけを持つ（`crates/ui/src/components/data_table.rs` に sort の語が無い）。Flutter 3.47.8 の `DataTable` は並べ替えの印と知らせを持ち、並べ替えるのはアプリである（`packages/flutter/lib/src/material/data_table.dart` 32 行目の `DataColumnSortCallback`）。並べ替えの順を誰が持つかは絞り込みと同じ問いで、行 DG1 の Grill で決める。B4 は見出しに印の場所を残す。同じ Grill）
  - 選択を番号で持つ（Avalonia 12.1.4 の `SelectionModel` は番号の範囲で選ぶ（`src/Avalonia.Controls/Selection/SelectionModel.cs` 248 行目の `SelectRange(int start, int end)`）。項目を足したり並べ替えたりすると、選んだ行がずれる。同じ Grill）
  - モードを Avalonia の印の組み合わせにする（Avalonia 12.1.4 の `SelectionMode` は Single・Multiple・Toggle・AlwaysSelected の印を組み合わせる `[Flags]` の列挙である（`src/Avalonia.Controls/SelectionMode.cs` 8〜29 行目）。Multiple だけなら Ctrl で切り替え Shift で範囲、Toggle を足すと押すたびに切り替える（`src/Avalonia.Controls/Primitives/SelectingItemsControl.cs` 814〜816 行目）。選ばない形を持たないので、Win32 の `LBS_NOSEL` に当たる、見せるだけで選ばない一覧を表せない。同じ Grill）
  - 範囲を広げるかを、動作の中で今の Shift から読む（zed v1.25.3 の project panel は `menu::SelectNext` の中で `window.modifiers().shift` を読む（`crates/project_panel/src/project_panel.rs` 34・3244・3289 行目）。利用者が Shift の付いたキー（`shift-j`）を「次へ」に割り当てると、範囲が広がる。動作は割り当てたキーと切り離されているべきなので、範囲を広げる版を別の動作にする。Grill の 10 巡目、Issue #917）
  - 作った範囲の外の行へは、次のフレームでフォーカスする（案 B）（キーを押したフレームでは前の行にフォーカスが残り、押下と見た目が 1 フレームずれる。Avalonia 12.1.4 はその場で作って並べる（`src/Avalonia.Controls/VirtualizingStackPanel.cs` 635 行目の `ScrollIntoView` が、673・686・694 行目で layout の pass を回す）。同じ Grill）
  - ツリーを、節ごとに子の一覧を入れ子にして作る（Avalonia 12.1.4 の TreeView の形で、`TreeViewItem` の子の入れ物は `StackPanel` なので仮想化しない（`src/Avalonia.Controls/TreeViewItem.cs` 59〜60・78 行目））（入れ子の一覧は仮想化できない。見えている節を 1 つの一覧に平らにする形だけが仮想化でき、Flutter 3.47.8 の `TreeSliver` もそうする（`packages/flutter/lib/src/widgets/sliver_tree.dart` 974 行目の `_SliverTree extends SliverVariedExtentList`）。同じ Grill）
  - PropertyGrid を、型のプロパティをリフレクションで読んで作る（Windows Forms の `PropertyGrid` の形。NativeAOT で使えない（`aot.mdc`）。アプリが記述の一覧を渡す。同じ Grill）

## 一覧とデータの組の細部（行 B4）

Decision（行 B4 の Grill の 1 巡目と 2 巡目、2026-12-06 にオーナーが 36 の問いすべてを推奨のとおりに決定。1 巡目は Issue #1095 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7454538736 、2 巡目は https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7454781311 ）:
  選択はアプリが持つ自分の型 `SelectionModel<TKey>` で、「全部選ぶ」を補集合で持つ。消えたキーは選択から外し、閉じた節の中の選択は残す。Tab で入る時は最後にフォーカスがあった行へ行く。Single に `SelectionRequired` を持つ。None の一覧は List と ListItem にする。開く動作 `OnInvoke` と並べ替えの要求 `OnMove` を持つ。マウスは押した時に選び、選ばれた行を修飾キーなしで押した時は離した時に置き換える。右押しは選ばれていない行だけを選び直す。囲んで選ぶ。三つの状態のチェックを持つ。列のあるツリーは表の行の元をツリーにする。表の箱は縦と横にスクロールし、列を仮想化する。ホイールは軸ごとに渡す。FlipView は横の `VirtualFor` とスナップの上に作る。Miller columns はツリーの受け方で道筋をキーの列で持つ。行 AX4 を表の実装より前に入れる。キーは WinUI の ItemsView の Extended の形で、一覧は Esc を受けず、ツリーは APG の Treeview にする。グループの見出しを上に残し、ツリーの祖先を上に残す設定を持つ。平らにしたツリーの a11y は入れ子にする。実装は 13 の PR に分ける。設計書 §13.1「一覧とデータの組」。

Reason:
  比べた 4 つ（Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3、WinUI `63a885f3d6`）と TreeDataGrid `914572f`・Toolkit の DataGrid `winui-7.1.2` の形を、フレームの経路の割り当て 0、項目の数によらない費用、支援技術が読む値（兄弟の中の位置と数、深さ、行と列の番号）で比べた。キーで行を見分ける §3.4 の決まりの上で、番号で持つ比べ先と同じ費用を得る形を選んだ。各問いの理由は Issue のコメントにある。

Rejected:
  - 選択を前例の `Signal<IReadOnlySet<TKey>>` にする（10 万件の「全部選ぶ」で、キーの数の集合を作る。設計の PR で測った、`docs/benchmarks/b4-design.md`。1 巡目の 2）
  - 選択をいつも明示したキーの集合にし、補集合を持たない（同じく「全部選ぶ」が項目の数に比例する。1 巡目の 2）
  - 消えたキーを選択に残し、アプリが外すか、見る時に数えない（zed v1.25.3 の project panel の形、`crates/project_panel/src/project_panel.rs` 4120〜4126 行目）（`Count` と支援技術の選ばれた数が、見えている行と食い違う。1 巡目の 3）
  - Tab で入る時はいつも最初の選ばれた行へ行く（APG の Listbox の文）（Ctrl+矢印でフォーカスだけを動かした位置へ戻れない。WinUI の ItemsView も zed も選択と別に今の行を持つ。1 巡目の 4）
  - Single をいつも必須にするか、必須の設定を持たない（必須かどうかを UIA の IsSelectionRequired に正しく出せない。1 巡目の 5）
  - モードが None の一覧も ListBox・ListBoxItem にする（選べない一覧が選べる一覧として読み上げられる。1 巡目の 6）
  - 開く動作を持たず、アプリが行の中にハンドラを付ける（Enter と支援技術の Invoke がアプリごとに違い、選択の押下と重なる。1 巡目の 7）
  - いつも押した時に選ぶ、またはいつも離した時に選ぶ（前者は選ばれた複数の行をまとめてドラッグできず、後者は離すまで選択が見えない。1 巡目の 8）
  - 右押しで選択を変えない（メニューが働く先と見えている選択が食い違う。1 巡目の 9）
  - 囲んで選ぶ形を入れない（GTK 4 と Qt が一覧の機能として持つ。§13.1 は比べた中に無いことで部品を絞らない。1 巡目の 10）
  - 並べ替えでいつも 1 行だけを動かすか、部品が書ける一覧のシグナルに並べ替えた一覧を書く（前者は WinUI の ListView の複数の行のドラッグに劣り、後者は項目を持つのがアプリという形に反する。1 巡目の 11）
  - ツリーの節を閉じた時に、子孫の選択を外すか、フォーカスを一覧の外へ出す（開き直した時に選択が消える。フォーカスが a11y の木に無いノードに残らないようにするには、閉じた節へ移せば足りる。1 巡目の 12）
  - 三つの状態のチェックを持たず、アプリが行ごとに書く（WinUI の TreeView が持つ動きで、インストーラーの機能の選択などでよく使う。1 巡目の 13）
  - 列のあるツリーを、ツリーに列を足した別の部品にする（列の定義と幅の状態が 2 つになり、表を 1 つの形にした 9 巡目の決定と食い違う。1 巡目の 14）
  - 表の横のスクロールを、縦の `VirtualFor` の箱を横の箱で包んで作る（固定の区画ごとに縦の箱が分かれ、縦の位置を合わせ続けることになる。Avalonia の TableView と WinUI の DataGrid は 1 つの面で縦と横を持つ。費用は `docs/benchmarks/b4-design.md`。1 巡目の 15）
  - 列の幅のドラッグで、いつも表の幅を保って隣の列と分け合う（ファイルの一覧や表計算のような表に合わない。zed は両方を持つ。1 巡目の 16）
  - 読むだけの表でセルにフォーカスを置く（セルの間を矢印で動くのは APG の Grid のパターンで、行 DG1 の編集できる表と一緒に入れる。1 巡目の 17）
  - FlipView を行 B3 の Stack の上に作り、切り替えの動きを持たせる（Avalonia 12.1.4 の Carousel の既定に近い形。Carousel は `IsSwipeEnabled` が false の既定では `PageTransition` で移り、`Carousel.cs` 17〜24 行目、スワイプを有効にすると `VirtualizingCarouselPanel` が指に付いて動かす）（指に付いて動く途中の 2 ページを同時に見せられない。1 巡目の 18）
  - Miller columns を、列ごとに独立した ListBox にしてアプリがつなぐ（列の間のつながりが支援技術に読めない。1 巡目の 19）
  - 表を先に入れ、行と列の番号と数は行 AX4 で後から足す（a11y の役を持つが位置を持たない半端な部品になる、`scope.mdc`。1 巡目の 20）
  - 実装の部品の PR をまとめて 9 つにするか、部品の PR にテーマの見た目も入れる（前者は表と行 AX4 を待つ間ツリーも出せず、後者は Fluent の値の写し方と golden が 10 の PR に分かれる。2 巡目の 1）
  - Ctrl+A を、全部が選ばれていれば全部を外す動きにする（WinUI の古い ListView の形）（WinUI の ItemsView と Avalonia が採っていない。2 巡目の 2）
  - Extended でも APG の推奨の形にし、Space で切り替える（Extended のマウスの動きとキーが食い違う。2 巡目の 2）
  - 一覧で Esc を受けて選択を戻すか全部外す（zed v1.25.3 の project panel の形、`crates/project_panel/src/project_panel.rs` 2405〜2410 行目）（ダイアログの中の一覧で Esc の働く先が選んだ数で変わる。zed の Esc はダイアログに置かれない部品のキーである。2 巡目の 3）
  - ツリーのキーを Avalonia の形（テンキーの `*` で部分木を開く）か zed の形（Ctrl+左右で全部を開け閉め）にする（`*` の意味が APG と逆になり、Ctrl+左右は大きなツリーで全部の節を読み込む。2 巡目の 4）
  - 列のあるツリーの左右を APG の Treegrid の行の形にするか、平らな表の左右で列 1 つ分ずつスクロールする（前者は深い子から親へキーで戻れず、後者は比べた中に無い。2 巡目の 5）
  - 表の見出しを Tab で止めず、行のメニューに列ごとの「幅を変える」を並べるか、見出しを列ごとに Tab の止まりにする（前者は列が多いとメニューが長くなり、後者は列が 50 あると Tab を 50 回押す。2 巡目の 6）
  - 列を仮想化せず、全部の列のセルを作って見える範囲の外を layout も描画もしない（Toolkit の DataGrid の形）か、全部を layout して描く（作るセルの数が行の数 × 列の数になり、縦のスクロールの費用が列の数に比例する。2 巡目の 7）
  - ホイールを今のまま（位置が変われば止める）にするか、大きい方の軸だけを使う（Flutter と Avalonia の形）（列で階層を見せる一覧で、斜めのスクロールが縦にしか効かない。2 巡目の 8）
  - グループの見出しを上に残さないか、持たずにアプリが見出しの行を項目に混ぜる（前者は長いグループの中でどのグループにいるかが消え、後者は見出しがキーの移動と「全部選ぶ」の対象になる。2 巡目の 9）
  - ツリーの祖先を上に残すのを既定にするか、持たない（前者は部品としてのツリーを持つ WinUI・Avalonia・Flutter と既定の見た目が違い、後者は zed の形をアプリが作れない。2 巡目の 10）
  - 平らにしたツリーの a11y を平らなまま、`Level` と兄弟の位置を書くか、`Level` だけを書く（Flutter 3.47.8 の `TreeSliver` の形、`packages/flutter/lib/src/widgets/sliver_tree.dart` 718〜724 行目）（AccessKit の数は入れ物から読まれるので、位置と数が違う組で読まれるか、兄弟の数が読めない。2 巡目の 11）
  - FlipView のボタンを持たない（Avalonia の Carousel）か、WinUI の "Previous"・"Next" を英語と日本語だけで持つ（前者はポインタだけの利用者がめくれず、後者は 80 の言語で英語が出る。2 巡目の 12）
  - PropertyGrid に名前の順への並べ替えと入れ子の項目を足すか、検索と「既定に戻す」を持たない（前者は比べたどれにも無く記述の一覧を木に変え、後者は項目の多い設定で探す手段がスクロールだけになる。2 巡目の 13）
  - 設定の行を横に並べる配置だけにする（狭い窓で題と部品が重なり、別のページへ移る行をアプリが組む。2 巡目の 14）
  - ツリーの開閉の印と選んだ数に Flutter の文言を足す（UIA の性質と文言で同じことを二重に読ませる。2 巡目の 15）
  - 測ることを矢印・表のスクロール・a11y の 3 つだけにする（囲み、上に残す行、チェック、列の幅、スナップの段が時間を測っていない段として残る、`open-ends.mdc`。2 巡目の 16）

Decision（行 B4 の設計の PR #1112 のレビューから出た 3 巡目、2026-12-06 にオーナーが 22 の問いすべてを推奨のとおりに決定。問いは Issue #1095 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457302272 、答えは https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843 ）:
  `SelectionModel<TKey>` は版のシグナル 1 つで変化を知らせ、モードを持つ。範囲は番号で受けてキーで持ち、名前は Avalonia の 7 つに `Toggle` と `Anchor` を足す。起点は `TryGetAnchor`、並べ替えの行き先は `MoveTarget<TKey>(Before, AtEnd)` で渡す。選ばれた行は疑似状態 `Selected` と見え方の record の両方で渡す。開いた節とチェックの集合は `Signal<IReadOnlySet<TKey>>` で、読み込んでいない子は親のチェックを受け継ぐ。列のキーは型の引数 `TColumnKey`、幅は `ColumnWidth`（固定・比率・中身に合わせる）を列ごとの `Signal<ColumnWidth>` で持ち、最小と最大は列の欄にする。仮想化する軸は `VirtualOptions.Axis`、列の仮想化は表が持つ列の範囲を各行が読む形、上に残す行は `VirtualOptions.StickyParent`、スナップは箱の設定 `ScrollSnap` で間隔の倍数に揃える。FlipView の今のページは `Signal<TKey>`。行の文字の関数は ListBox と表で任意、ツリーで必須。並べ替えは ListBox の設定 `OnMove`、グループのキーは `TGroupKey`。PropertyGrid の項目は `Reset` と `IsDefault` を持つ。`VirtualListState` に `FocusIndex`・`PositionOf`・`IndexAt` を足す。外側の bubble のハンドラには使い残した量を `WheelDelta` として渡し、capture は元の量を見る。行 V2D は B4 の列の仮想化の上に残りを足す行にし、比べる測定は B4 の実装の 7 つ目に移す。

Reason:
  1 巡目と 2 巡目で決めた形（キーで見分ける、割り当て 0、項目の数によらない費用）を公開の型に写した時に、比べた 4 つと TreeDataGrid の形と比べて、口の数と費用で劣らない方を選んだ。各問いの理由は Issue の問いのコメントにある。

Rejected（3 巡目）:
  - 選択の変化をキーごとのシグナルで知らせる（行を作るたびにキーの表に足して外す仕事と行ごとの記憶が要り、「全部選ぶ」では同じ数が走る。3 巡目の 1）
  - 版のシグナルに加えて変わったキーの一覧を知らせる（知らせごとに一覧を作るので、Shift+下のフレームで割り当てが出る。a11y は AccessKit が木の差から知らせを作る。3 巡目の 1）
  - 選択のモードを部品の設定に持ち、モデルはキーの集合にする（書き込みと部品の書き戻しで知らせが 2 回出て、画面に出す前はモデルがモードに合わない。3 巡目の 2）
  - モードをモデルと部品の両方に持つ（Avalonia の形）（食い違いを確かめる決まりと例外が要る。3 巡目の 2）
  - 範囲をキーの組で渡すか、キーの組と番号の両方の口を持つ（前者は範囲のたびに並びを頭からたどり、後者は同じ動きの口が 2 つになる。3 巡目の 3）
  - 選ばれた行を疑似状態だけで渡すか、見え方の record だけで渡す（前者はテーマが選んだ行で中身を変えられず、後者は塗りだけの変化にも行ごとに Effect が要る。3 巡目の 4）
  - 開いた節の集合を変わったキーを知らせる自分の型にするか、節ごとのシグナルをアプリが渡す（前者は同じ「開いているもの」を表す Accordion と型が違い、後者は全部を閉じる・保存するのにアプリが全部の節をたどる。3 巡目の 5）
  - チェックの集合を `SelectionModel<TKey>` にする（補集合が効くのは「全部」だけで、データであるチェックを選択の名前の口で読み書きする。3 巡目の 6）
  - 列のキーを `string` にするか、列の定義のインスタンスを同一性にする（前者は作るセルごとに文字の比べが走り、後者は列の定義を作り直すと幅と並べ替えの状態が失われる。3 巡目の 7）
  - 列の幅を Toolkit の `DataGridLength` の 5 つの種類にするか、別々の欄にする（前者は作った行だけを測る XylemUI で違いが見出しを入れるかだけになり、後者は 2 つの欄を同時に入れた時の意味が要る。3 巡目の 8）
  - 列の幅を表が持つ状態の型にするか、値と `OnWidthChanged` で知らせる（前者は列を出し入れした時に表の中身を合わせる決まりが要り、後者はドラッグのフレームごとにアプリが列の並びを書き直す。3 巡目の 9）
  - 両方がスクロールする時はいつも縦を仮想化するか、交差軸もスクロールする形を別の要素にする（前者は横に仮想化して縦にもスクロールする箱を作れず、後者は §3.4 の決まりを 2 つの要素に書く。3 巡目の 10）
  - 列の仮想化を、2 軸の viewport がセルを直接作る形にするか、行ごとに横の `VirtualFor` を入れ子にする（前者は Row の節・行のフォーカス・行の見た目を viewport が別に作り、後者は行の数だけ横の状態を持つ。3 巡目の 11）
  - 上に残す行を行の印にするか、Core に口を足さず部品が見出しの写しを描く（前者は作る範囲の外へ出た見出しが分からなくなり、後者は押した時の移動と範囲の外の見出しを部品ごとに作る。3 巡目の 12）
  - 止まる位置を子に尋ねるか、間隔と子に尋ねる形の両方を持つ（作っていない行の位置は見積もりで、外れるとずれる。B4 に大きさの違う行の端に揃える要件は無い。3 巡目の 13）
  - FlipView の今のページを番号にするか、番号を読むだけのシグナルも出す（前者は前にページが足されると見ているページが変わり、後者はページの印の部品が B4 に無く使う所が無い、`no-dead-code`。3 巡目の 14）
  - 行の文字の関数をどの部品でも必須にするか、どの部品でも任意にする（前者は絵だけの一覧にも書かせ、後者はツリーで作っていない祖先の節が名前なしで読まれる。3 巡目の 15）
  - 並べ替えのできる一覧を別の部品にする（ListBox と同じ機能の部品が 2 つになる。3 巡目の 16）
  - グループのキーを `object` か `string` にする（前者は値の型で箱詰めの割り当てが出て、後者は文字にする割り当てが出て見出しを変えるとキーが変わる。3 巡目の 17）
  - PropertyGrid の「既定に戻す」をいつも出すか、全体に 1 つだけ持つ（前者は押しても変わらないボタンと Tab の止まりが増え、後者は 1 つだけ戻せない。3 巡目の 18）
  - `VirtualListState` を Avalonia の形（作った行を返す）か GPUI の形（作ってある行の矩形だけ）にする（前者は Core の内部のノードを公開し、後者は作っていない行の位置が引けず画面の高さで動く PageDown を作れない。3 巡目の 19）
  - 使い残した量を別の欄に持つか、外側のハンドラに渡さない（前者は今の `WheelDelta` を読むハンドラが内側の使った軸でも動き、V2 で退けた形になる。後者は自分でスクロールを作る外側のハンドラが残りの軸を受け取れない。3 巡目の 20）
  - 「無い」を `TKey?` の 2 つの多重定義で表すか、行き先と起点を番号で持つ（前者は B4 の公開の口が倍になり、後者は §3.4 のキーで見分ける決まりに反する。3 巡目の 21）
  - 行 V2D を B4 の前に入れるか、B4 と V2D に列の仮想化を別々に作る（前者は B4 の表が要らない行 Q15 を待ち、後者は仕組みが Primitives と Core に 2 つできる。3 巡目の 22）

Decision（行 B4 の実装の 1 つ目、Core の一覧（PR #1123）で出た 4 つの問い、2026-12-07 にオーナーが推奨のとおりに決定。問 14〜16 は Issue #1095 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457613081 、問 17 は https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7459068871 ）:
  `VirtualListState.FocusIndex` は `bool` を返し、行を作って行の中の最初のフォーカスできるノードにフォーカスできたら true、できない行はスクロールだけして false にする。平らにしたツリーの a11y の入れ子は、`VirtualOptions.AccessibleParent`（項目の a11y の親の番号）と `VirtualOptions.AccessibleItem`（行を作っていない祖先の節の値）で受け、位置と数と深さは部品が数える。上に残す行は元の行のノードそのもので、作る範囲の外なら作って並べ、描画とヒットの段で平行移動する。`AccessibleParent` を持つ一覧の節には `ClipsChildren` を付けない。設計書 §13.1「一覧とデータの組」、§4.4.1「平らに並べたツリー」。

Reason:
  `Element.Focus()` と Avalonia の `InputElement.Focus()` が `bool` を返し、ListBox は false を見て使えない行を飛ばせる。兄弟の中の位置と数を知るのは部品で、WinUI の TreeView の peer も部品の木から数える（`controls/dev/TreeView/TreeViewItemAutomationPeer.cpp` 110〜161 行目）。WinUI は見出しの要素そのものを留め（`dxaml/xcp/dxaml/lib/ModernCollectionBasePanel_StickyHeaders.cpp` 28〜37 行目）、Flutter の `PinnedHeaderSliver` も見出しのウィジェットそのものを留める。AccessKit は、`ClipsChildren` の親の枠の外にある節を部分木ごと外す（accesskit_consumer 0.39.1 の `src/filters.rs` 65〜80 行目）。各問いの理由は Issue のコメントにある。

Rejected（実装の 1 つ目）:
  - `FocusIndex` を `void` にし、フォーカスできない行では `InvalidOperationException` を投げる（使えない行という普通の場面で例外を使う。問 14 (b)）
  - `FocusIndex` が作った行を返す（Avalonia 12.1.4 の `VirtualizingStackPanel.ScrollIntoView(int)` は `Control?` を返す）（内部のノードを公開の型で出す形で、3 巡目の 19 (b) で退けた形と同じになる。問 14 (c)）
  - 親の番号の関数だけを受け、兄弟の中の位置と数と深さは Core が数える（子が 1 万の節では、行ごとに最大 1 万回の呼び出しになる。子の数を知るのは部品である。問 15 (b)）
  - 平らにしたツリーの a11y を入れ子にせず平らなままにする（Flutter 3.47.8 の `TreeSliver` の形）（2 巡目の 11 の決定に反する。問 15 (c)）
  - 上に残す行に、写しの行をもう 1 つ作る（zed v1.25.3 の `sticky_items` の形）（同じキーの行が 2 つでき、フォーカスとホバーの状態が分かれ、行を作る費用が 2 倍になる。問 16 (b)）
  - 入れ子の a11y の木で、子を持つ節の矩形を子孫の矩形の和にして、`ClipsChildren` の絞り込みに残す（Narrator の強調の枠が、見えていない子孫まで広がる。問 17 (b)）
  - AccessKit の上流で絞り込みを直す（上流の版が入るまで、ビューポートより上の祖先とその見えている行が UIA から消えたままになる。問 17 (c)）

Decision（同じ PR の問 18、2026-12-07 にオーナーが推奨のとおりに決定。PR #1123 のコメント https://github.com/YUKIKEDA/XylemUI/pull/1123#issuecomment-7468163988 ）:
  `VirtualListState.PositionOf` は番号 0 から項目の数までを受け（項目の数は最後の行の終わり）、外は `ArgumentOutOfRangeException` を投げる。`IndexAt` は空の一覧で -1 を返し、NaN と無限大で `ArgumentOutOfRangeException` を投げ、有限の位置は 0 から最後の行までに丸める。設計書 §13.1「一覧とデータの組」。

Reason:
  PageDown や「最後まで送る」処理は終わりの位置を使う（Flutter 3.47.8 の `computeMaxScrollOffset` も `childCount * itemExtent`、`packages/flutter/lib/src/rendering/sliver_fixed_extent_list.dart` 216 行目付近）。それより外の番号は呼び出し側の誤りで、WinUI の `ItemsView::StartBringItemIntoView` も投げる（microsoft-ui-xaml 63a885f3d6 の `src/controls/dev/ItemsView/ItemsView.cpp` 2239〜2241 行目）。空の一覧の -1 は、WinUI の `TryGetItemIndex`（同じファイルの 90〜111 行目）と Avalonia 12.1.4 の `VirtualizingStackPanel.FirstRealizedIndex`（171 行目）の慣例に合う。

Rejected（問 18）:
  - 範囲の外を丸め、例外を投げない（zed v1.25.3 の `ListState::scroll_to` は `item_count` に丸める、`crates/gpui/src/elements/list.rs` 660〜674 行目）（誤った番号や NaN が行 0 や最後の行に化け、呼び出し側の誤りが見えなくなる。問 18 (b)）
  - 引数を調べない（Flutter 3.47.8 の `indexToLayoutOffset` と `getMinChildIndexForScrollOffset`、`sliver_fixed_extent_list.dart` 68〜128 行目）（Flutter では NaN が `floor()` の例外になるが、C# の `(int)` 変換は黙って決まらない値を返す。範囲の外の番号は見積もりの外挿で、ありもしない位置を返す。問 18 (c)）

Decision（行 B13 の問い 1・2、2026-12-12 にオーナーが推奨のとおりに決定。Issue #1229 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1229#issuecomment-7642646513 ）:
  入れ子にする一覧の位置と数は、`VirtualOptions.AccessiblePlace`（項目の a11y の親の中での位置）と `VirtualOptions.AccessibleCount`（項目の a11y の子の数。-1 はリストの節）で部品が int で返し、Core が位置を項目の節に、数を入れ物の節に書く。問 15 の「Core は書かない」をこの形に変えた。グループの一覧は件数を Group の節に、位置を項目の節に書く。設計書 §4.4.1「位置と数の口」、§13.1「グループの見出し」。

Reason:
  位置と数を `AccessibilityInfo`（変えられない型、1 つ 128 B）で渡すと、部品が位置ごと、選ばれているかごとに記録を持つことになり、行 B4 の 4b のグループの一覧は、512 件より大きいグループでキーの 1 歩ごとに 128〜384 B を割り当てた（`docs/benchmarks/b4b-listbox.md`）。int なら記録は要らない。WinUI も記録を持たず、UIA に問われた時にパネルのグループの情報から計算する（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/ItemsControlAutomationPeer_Partial.cpp` 1011〜1102 行目）。AccessKit の Windows の adapter は、項目の数を項目からでなく、数を持つ最も近い祖先から読む（accesskit-v0.25.1 の `adapters/windows/src/node.rs` 689〜693 行目、`accesskit_consumer/src/node.rs` 629〜641 行目）。そのため、項目に書いた件数は UIA に出ていなかった。

Rejected（行 B13）:
  - Primitives の中だけで直し、作った行が使っている間だけ位置の記録を数えて残す（新しい位置の行を作るたびに記録 2 つ、256 B を割り当て、記録を数える仕組みが一覧とツリーのそれぞれに要る。WinUI にこの形は無い。問い 1 (B)）
  - 行ごとに選ばれた時と選ばれていない時の記録を持つ（TabStrip の形）（小さいグループでも、行を作るたびに 256 B 増える。問い 1 (C)）
  - 件数を Group の節へ移すのを別の Issue にする（記録の形が数の書き場所を決めるので、同じ所を 2 回書き直す。問い 2 (b)）

Decision（行 B4 の実装の 2 つ目（PR #1393）の列の仮想化の問い 1。2026-12-19 にオーナーが推奨の (A) に決定。記録は PR #1393 のコメント https://github.com/YUKIKEDA/XylemUI/pull/1393#issuecomment-7845408190 ）:
  列の範囲は、Core の公開の型 `VirtualColumns` が持つ。表が作り、`VirtualFor` の箱の `ScrollState` の横の位置と見える幅を読む。列の幅は Fenwick 木に持ち、`Range`（見える列と前後の `CacheExtent` の列）、`PositionOf`、全体の幅を出す。範囲は表で 1 回だけ引き、範囲が変わらない横のスクロールでは何も書かない。設計書 §13.1「列の仮想化」。

Reason:
  3 巡目の 11 で「表が持つ列の範囲を各行が読む」形に決めた。範囲を 1 回だけ引けば、行の数によらず横のスクロールの費用が決まる。Avalonia の TreeDataGrid は、各行の `TreeDataGridCellsPresenter` が、表が共有する列から自分で範囲を引き（Avalonia.Controls.TreeDataGrid 914572f の `src/Avalonia.Controls.TreeDataGrid/Primitives/TreeDataGridColumnarPresenterBase.cs` 31 行目）、その引き方は列を頭から順にたどる（`Models/TreeDataGrid/ColumnList.cs` 30〜46 行目）。

Rejected（列の仮想化の問い 1）:
  - `VirtualOptions.Columns` に置き、`VirtualFor` が行へ配る（行の `render` が列を受け取る口が要り、箱の外の見出しの行は同じ口を使えない。(B)）
  - 各行が共有の幅から自分で範囲を引く（TreeDataGrid の形）（3 巡目の 11 の「表が持つ範囲」に反し、横のスクロールの費用が作った行の数に比例する。(C)）

Decision（同じ PR の問い 2。同じコメント）:
  行のセルの入れ物は `row.VirtualCells<TColumn, TColumnKey>(columns, items, key, render)` である。セルは列のキーで見分け、それぞれ自分の Scope で作る。横にスクロールしても、残る列のセルは作り直さない。

Reason:
  §3.4 は行の同一性を番号でなくキーで持つ。列の並びを替えた時と、範囲が動いた時に、残る列のセルの状態とフォーカスが残る。

Rejected（問い 2）:
  - 番号で受ける `Func<int, Element>`（範囲が動くと同じ列のセルが別の番号になり、§3.4 のキーで見分ける決まりに合わない）

Decision（同じ PR の問い 3。同じコメント）:
  Core は列の幅を画素で受ける。固定・比率・中身に合わせるの 3 つの種類は、Primitives の表が画素に解く。layout の後、作ったセルの内容の最大幅を、列ごとに `VirtualColumns` から読めるようにする。値が変わった時だけ、読み手が走り直す。口の名前と、測る幅の細部は、下の「列の仮想化の細部」で決めた。

Reason:
  「中身に合わせる」の列は作ったセルだけを測る（9 巡目）。測るのは layout なので、Core が測って渡せば測る経路は 1 つで済む。TreeDataGrid も、セルの測った幅を列に返す（`Models/TreeDataGrid/ColumnList.cs` 23〜28 行目の `CellMeasured`）。幅は `CommitActualWidths` で確定する（`Primitives/TreeDataGridColumnarPresenterBase.cs` 40 行目）。

Rejected（問い 3）:
  - Primitives が自分でセルを測る（Core の layout の結果を部品が読み直すことになり、測る経路が 2 つになる）

Decision（同じ PR の問い 4・5・6。同じコメント）:
  列の前後に作る長さは、箱の `VirtualOptions.CacheExtent` を使う（問い 4）。箱の外の見出しの行も、同じ `VirtualColumns` で `VirtualCells` を使い、本体と同じ範囲の列だけを作る（問い 5）。`ScrollAxis` の名前と値は、提案のまま `ScrollAxis { Vertical, Horizontal }` にする（問い 6）。

Reason:
  設計書の「前後の `CacheExtent` の列」の文言どおりで、行と列の作る範囲の決まりが 1 つになる。TreeDataGrid の見出しも、セルと同じ列の基底で仮想化する（`TreeDataGridColumnarPresenterBase` はセルと見出しの基底である）。

Rejected（問い 4・5）:
  - 列だけの値を別に持つ（同じ箱に、行と列で別の長さの設定が 2 つできる。問い 4）
  - 見出しは全部の列を作る（100 列の表で見出しだけが全部の列のノードと layout を持つ。問い 5）

Decision（列の仮想化の細部。#1393 のマージの後、オーナーが推奨どおりに決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7859062223)）:
  列の範囲は、箱の内容の箱の始め（箱の左の padding を引いた位置）からの横の位置で引く。表で 1 回だけ引く形は変えない。

Reason:
  行は箱の padding の内側から始まる。TreeDataGrid は、各 presenter が自分の箱で切った effective viewport から範囲を引き、padding の分のずれを持たない（Avalonia.Controls.TreeDataGrid 914572f の `src/Avalonia.Controls.TreeDataGrid/Primitives/TreeDataGridPresenterBase.cs` 450〜452 行目）。

Rejected:
  - 箱の padding の箱の始めから引く（#1393 の実装。範囲が padding の分だけずれ、ずれを `CacheExtent` で吸う）
  - 行ごとに自分の位置から引く（表で 1 回だけ引く、という問い 1 の決定に反する）

Decision（同じコメント）:
  隠れたセルは幅 0 を測ったことにする。全部のセルが隠れた列は 0 になる。

Reason:
  Avalonia の見えない要素の DesiredSize は 0 で（Avalonia 12.1.4 の `src/Avalonia.Base/Layout/Layoutable.cs` 546・620〜623 行目）、TreeDataGrid はその DesiredSize をそのまま列に返す（`Primitives/TreeDataGridCellsPresenter.cs` 71〜75 行目）。Flutter の Offstage も、最大の固有の幅を 0 にする（`packages/flutter/lib/src/rendering/proxy_box.dart` 3864〜3867 行目）。

Rejected:
  - 隠れたセルを測らず、全部隠れた列を NaN にする（#1393 の O1 の直しの形。上流のどれとも違い、「測って 0」と「作っていない」を混ぜる）

Decision（同じコメント）:
  次の 4 つは #1393 の形のまま決めた。測る幅にセルの margin を含める。作ったセルが無い列は NaN にする。行の幅は列の幅の和に行の padding を足した値にする。行の高さは最も高いセルにする。

Reason:
  Avalonia と WinUI の DesiredSize は margin を含む（`Layoutable.cs` 605〜606 行目、microsoft-ui-xaml の `dxaml/xcp/core/core/elements/framework.cpp` 1788〜1789 行目）。TreeDataGrid の列の幅は、測るまで NaN である（`Models/TreeDataGrid/IColumn.cs` 14〜16 行目）。Flutter の表の幅は列の幅の和で（`packages/flutter/lib/src/rendering/table.dart` 1295 行目）、行の高さは最も高いセルである（同 1298〜1318 行目）。

Rejected:
  - margin を含めず、内容の箱の幅だけを測る
  - 作ったセルが無い列を 0 にする（「測って 0」と「まだ測っていない」を見分けられない）
  - 比率の列で見える幅まで行を広げる（Core は画素の幅だけを受ける。比率を解くのは Primitives の表である。問い 3）
  - 一覧が決める同じ高さに行をそろえる

Decision（同じコメント）:
  口の名前は `Count`・`SetWidths`・`SetWidth`・`WidthOf`・`MeasuredWidth` にする。

Reason:
  TreeDataGrid の列の集まりも `IReadOnlyList` の `Count` を持ち、測った幅を返す口は `CellMeasured` である（`Models/TreeDataGrid/IColumns.cs` 29 行目）。`SetWidth`・`WidthOf` は、問い 1 で決めた `PositionOf` と、`VirtualListState` の `PositionOf`・`IndexAt` の並びに合わせる。

Rejected:
  - TreeDataGrid の `SetColumnWidth(int, GridLength)` と `ActualWidth`（`IColumns.cs` 60 行目、`IColumn.cs` 16・34 行目）。`ActualWidth` は比率などを解いた後の幅で、画素の幅だけを持つ Core には当たるものがない
  - Avalonia と WinUI の DesiredSize に揃えた `DesiredWidth`

Decision（行 B4 の実装の 3 つ目（Core のスナップ）の問い 52〜58。2026-12-19 にオーナーがすべて推奨のとおりに決定。記録は Issue #1095 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7857471337 。記録に無かった細部は、2026-12-19 に PR #1420 の (a)〜(e) でオーナーがすべて推奨のとおりに決定。記録は https://github.com/YUKIKEDA/XylemUI/pull/1420#issuecomment-7861889727 ）:
  `ScrollSnap` の箱は、スクロールするすべての軸で、間隔の倍数と範囲の端に止まる（問い 58）。ホイールの 1 ノッチはその向きの次の境目へアニメーションなしで跳び（問い 52）、同じ向きのホイールは前のホイールから 200 ms 以内なら動かさずに受け取る（問い 53）。タッチとタッチパッドで離した時は、多くても 1 ページを、§7 の流す条件で向きを決めて、Flutter の既定のばねで動く（問い 54・55）。キーの 1 行と 1 ページは次の境目へ跳び、スクロールバーのつまみは離した時に近い方の境目へ跳ぶ。アプリと BringIntoView は揃えない（問い 56）。間隔が null の軸は、見える大きさが変わってもページの番号を保つ（問い 57）。形は §3.4.1「スナップ」にある。
  PR #1420 の (a)〜(e): 支援技術の 1 行と 1 ページ、スクロールバーの矢印と溝の 1 歩も次の境目へ跳び、支援技術の SetScrollOffset とドラッグ中の端の自動スクロールは揃えない。ばねは、ホイール、キー、押下、BringIntoView で止まり、押下はばねを捕まえ、`CaptureLost` では近い方の境目へ動く。次の境目は今の位置から物理の 1 画素（$1/s$ 論理画素。ばねが止まる距離と同じ）より先の境目にする。見える大きさが 0 の間は、ページの番号を覚えておく（Flutter の `_cachedPage`）。§13.1「測ること」の 9 では、ページを作るフレームに `VirtualFor` の 1 ページ分だけの割り当てを認め、スナップが足す割り当ては 0 にする。

Reason:
  FlipView のページは、ホイールでもタッチでも 1 枚ずつめくれる。WinUI の FlipView はホイールの 1 回で 1 ページめくり（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/FlipView_Partial.cpp` 717〜728 行目）、ScrollPresenter はホイールのような impulse の慣性で今の点を飛ばして隣へ進む（`controls/dev/ScrollPresenter/SnapPoint.cpp` 624〜676 行目）。Avalonia 12.1.4 もホイールを向きの次の点へ送る（`src/Avalonia.Controls/Presenters/ScrollContentPresenter.cs` 791・1055〜1056・1078〜1079 行目）。離した時の形は Flutter 3.47.8 の `PageScrollPhysics`（`packages/flutter/lib/src/widgets/page_view.dart` 590〜620 行目）と WinUI の `MandatorySingle`（`controls/dev/CommonStyles/FlipView_themeresources.xaml` 94・297 行目）で、閾値は Core がもう持つ流す条件にそろえ、閾値を 2 つ持たない。

Rejected（問い 52〜58）:
  - ホイールの量だけ動かしてから近い境目に丸める（Flutter の形。`widgets/scroll_position_with_single_context.dart` 210〜236 行目の `pointerScroll` が `goBallistic(0)` を呼び、`page_view.dart` 590〜598 行目が丸める）（1 ノッチの 100 論理画素は、幅が 200 を超えるページで元のページへ戻り、ホイールでめくれない。問い 52 (B)）
  - ホイールのたびに次の境目へ動く（Avalonia の形、`ScrollContentPresenter.cs` 791 行目）（ホイールのメッセージで来るタッチパッドのひと払いが、何十ページも飛ぶ。問い 53 (B)）
  - ホイールの量を溜め、半ページを越えたら動く（比べた中に無い形で、マウスの 1 ノッチが幅の広いページをめくれない。問い 53 (C)）
  - 慣性の止まる位置に近い境目へ動き、何ページも飛べる（Avalonia の形、`ScrollContentPresenter.cs` 655〜671・699〜731 行目。指を離した時は 693 行目でアニメーションなしで跳ぶ）（FlipView の 1 枚ずつめくる動きにならない。問い 54 (B)）
  - 閾値を Flutter の許容 $1/(0.05 \cdot s)$ か Avalonia の 800 にする（Core の流す条件と別の閾値ができ、流れる箱とスナップの箱で同じ払いの扱いが変わる。問い 55 (B)・(C)）
  - ホイールとパンだけを揃える（キーの PageDown（見える大きさの 0.8 倍）とスクロールバーで、境目の途中に止まる。問い 56 (B)）。すべての動きを揃える（WinUI の `ScrollTo` の既定、`controls/dev/ScrollPresenter/ScrollingScrollOptions.h` 22 行目）（アプリの `ScrollTo` と、フォーカスの見せる動きで、頼んだ位置へ行かない。問い 56 (C)）
  - 見える大きさが変わっても位置を保つ（窓の大きさを変えると、次のスクロールまでページの境目の途中に止まる。Flutter は `_PagePosition.applyViewportDimension`（`page_view.dart` 468〜493 行目）でページを保つ。問い 57 (B)）
  - 軸ごとに揃えるかを選ぶ（Avalonia の `HorizontalSnapPointsType`・`VerticalSnapPointsType`、`ScrollContentPresenter.cs` 56〜63 行目）（3 巡目の 13 で決めた口 `ScrollSnap(float? interval)` は軸を受けない。問い 58）
  - 支援技術の 1 歩とスクロールバーの矢印と溝を揃えない（WinUI の ScrollPresenter の支援技術、`controls/dev/ScrollPresenter/ScrollPresenter.cpp` 146〜154 行目の `SnapPointsMode::Ignore`。Avalonia は `SnapOffset` をジェスチャとホイールからだけ呼ぶ、`ScrollContentPresenter.cs` 693・731・791 行目）（スクリーンリーダーとスクロールバーの 1 歩が、ページの途中で止まる。PR #1420 の (a)）。歩いた後に近い境目へ丸める（Flutter の形、`widgets/scrollbar.dart` 1883〜1887 行目、`widgets/page_view.dart` 590〜598 行目）（矢印の 50 論理画素が、幅 100 を超えるページで元のページへ戻る。PR #1420 の (a)）
  - 押した瞬間に近い境目へアニメーションなしで跳んでからドラッグに入る（Avalonia の形、`Avalonia.Base/Input/GestureRecognizers/ScrollGestureRecognizer.cs` 157〜167・243〜260 行目と `ScrollContentPresenter.cs` 688〜693 行目）（指の下のページが、置いた時に跳ぶ。§7 の流す動きの受け止め方と規則が 2 つになる。PR #1420 の (b)）
  - 境目にいるとみなす余裕を 0.5 論理画素に固定する、または持たない（Avalonia は持たず、WinUI は 0.00001、`SnapPoint.h` 117 行目）（固定の値は倍率で物理の画素との関係が変わり、ばねの止まる距離と 2 つの許容値になる。持たないと、float の誤差で境目のわずか手前に残った箱が、1 ノッチでわずかしか動かない。PR #1420 の (c)）
  - 見える大きさが 0 の間はページを覚えない（窓の最小化やパネルを畳んだ後に、ページの途中で戻る。Flutter の `_cachedPage`、`page_view.dart` 478〜488 行目、WinUI の FlipView の `SetOffsetToSelectedIndex`、Avalonia の Carousel の `SelectedIndex` は、どれもページを保つ。PR #1420 の (d)）
  - 測ること 9 で、ページを作るフレームの割り当てに上限を決めない、または例外を設けず 0 にする（上限が無いと、スナップが足す割り当てが 0 だと確かめられない。ページを作る費用は `VirtualFor` 自身のもので、スナップの行の受け入れではない。PR #1420 の (e)）

---

## 編集できる表（行 DG1）

Decision（Grill の 13 巡目、Issue #931）:
  行は `IReadOnlySignal<IReadOnlyList<T>>` とキーの関数で受け、列は型付きの定義にし、描くだけの列も許す。並べ替えと絞り込みは表が持つ見え方で行い、元の一覧は並べ替えずに表示の順の索引だけを作る。アプリが自分で並べ替える上書きの口も持つ（案 c）。並べ替えは安定で、比べ方は列の型で決め、文字は Ordinal で比べる。

Reason:
  行の同一性はキーで持つ（`VirtualFor` と同じ。設計書 §3.4）。並べ替えと絞り込みはこの行の名前に入っている機能なので、表が持たなければアプリごとに書くことになる。zed v1.25.3 の表も、元のデータを並べ替えず、表示の行から元の行への対応 `DisplayToDataMapping` を作る（`crates/tabular_data_preview/src/table_data_engine.rs` 82 行目）。

Rejected:
  - 数とインデックスで行を引くデータ源（Flutter 3.47.8 の `DataTableSource` の `getRow(int index)` と `rowCount`、`packages/flutter/lib/src/material/data_table_source.dart` 50・64 行目）（キーを持たないので、行を足すと選択とフォーカスがずれる。P02e が番号で行を見分ける形を退けたのと同じ理由である。要るなら別の行にする。Grill の 13 巡目、Issue #931）
  - 並べ替えと絞り込みをアプリに任せ、アプリが元の一覧を並べ替えて書き直す（案 a。Flutter 3.47.8 の `DataTable` は並べ替えの印と知らせだけを持つ（`packages/flutter/lib/src/material/data_table.dart` 32 行目の `DataColumnSortCallback`））（どのアプリも並べ替え・絞り込みを書き直すことになる。アプリが持ちたい時（サーバーで並べる時）は、上書きの口で渡す。同じ Grill）
  - 安定でない並べ替え（.NET の `Array.Sort` と `List<T>.Sort` は安定でない）（同じ値の行が、見出しを押すたびに並びを変える。元の位置で順を決める。同じ Grill）
  - 表示した文字で比べる（zed v1.25.3 は、セルの表示の文字をバイトの順で比べる（`crates/tabular_data_preview/src/table_data_engine/sorting_by_column.rs` 38〜41 行目））（数の列で「10」が「9」より前に来る。列の型の比べ方で比べる。同じ Grill）

Decision（PR #1937、オーナーが 2026-12-27 に決めた。[PR #1937 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1937#issuecomment-8114361496)）:
  表が受ける列の共通の型は、インターフェイス `IDataGridColumn<T, TColumnKey>` にする。`TableColumn` と `DataGridColumn` がこれを持ち、編集のメンバーは internal で、アプリは自分の列の型を作らない（§13.1「編集できる表」）。

Reason:
  今の `TableColumn` の一覧が、共変でそのまま渡せる。読むだけの表から編集できる表に移るアプリは、呼び出しを変えなくてよい。

Rejected:
  - 抽象の基底の class `DataGridColumnBase`（Windows Community Toolkit の `DataGridColumn.cs` 27 行目は抽象の class）（今の `TableColumn` は基底を持たないので、その一覧がそのまま渡せなくなる）

Decision（行 DG1a、オーナーが 2026-12-27 に決めた。[Issue #1822 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8115301048)）:
  テーマとアプリが既定の編集の部品を差し替える所は、`DataGridOptions` の `NumberEditor`・`DecimalEditor`・`DateEditor`・`DateTimeEditor` と、チェックボックスの列の `CheckCell` にする（`TextEditor` と同じ形）。`decimal` の数の欄は、`Primitive.NumberBox(Signal<decimal?>, NumberBoxOptions?)` と `Fluent.NumberBox(Signal<decimal?>, ...)` の重ねで、設定は同じ `NumberBoxOptions` である。`double` で読み書きする `Parse` と `Format` は、`decimal` の欄では `ArgumentException` にする（§13.1「列の型ごとの既定の編集の部品」「NumberBox」）。

Reason:
  型ごとの口は、今の `TextEditor` と同じ形にそろい、アプリは差し替えたい型の口だけを書けばよい。重ねにすると、今の `double` の数の欄の呼び出しが変わらない。

Rejected:
  - 既定の部品を差し替える口を、1 つの `Func<Type, ...>` にまとめる（型の数だけ、分岐がアプリに要る）
  - 既定の部品をテーマの側だけに持つ（アプリが既定の部品を変えられない）
  - 型引数を持つ `NumberBox<TNumber>` と `NumberBoxOptions<TNumber>`（設定を型ごとに書けるが、今の `double` の呼び出しの形が変わる）
  - 別の部品 `DecimalNumberBox`（Avalonia の `NumericUpDown` に近いが、部品の数が増える）

Decision（行 DG1i、オーナーが 2026-12-27 に決めた。[Issue #1822 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8116220848)）:
  見出しで列を動かす間は、つかんだ見出しがポインタについて動き、ほかの見出しが 200 ms でずれて場所を空ける（TV の形）。ドラッグが端を越えたら表を横にスクロールする。行の詳細には、窓の背景より一段濃い面を敷き、選択とポインタの色はセルの所だけに付ける。詳細を開け閉めする UI は表に持たない（§13.1「追加の機能」）。

Reason:
  TV は WinUI のいちばん新しい表で、ListBox の並べ替え（`MoveTransition`）とも同じ見え方になる。端のスクロールが無いと、列の多い表で遠くへ動かせない。詳細の面は、どこまでが詳細かを見分けるためで、WCT と Av も同じ面を敷く。

Rejected:
  - ドラッグ中に、見出しの写しと落とす位置の幅 2 の線を出し、ほかの見出しを動かさない（WCT の `DataGridColumnHeader.cs` 909〜940 行目と Av）（XylemUI の一覧の並べ替えと見え方がそろわない）
  - TabStrip の形の、写しと drag-over の印（列の間のどこに落ちるかが見えない）
  - 見出しがスクロールしたらドラッグをやめる（TV の `TableView_ColumnReorder.cpp` 452 行目）（列の多い表で、遠くの位置へ動かせない）
  - 動かす要求を ListBox の `OnMove(keys, MoveTarget)` の形にする（列は 1 つずつ動くので、一覧と行き先の型が要らない）
  - WCT と Av の `CanUserReorderColumns` と動いた後の event（表が自分で並べ替える形で、順をアプリの一覧が持つ決定と合わない）
  - `TableColumn` にも `CanMove` を持たせる（読むだけの表は列を動かさないので、使わない設定になる）
  - 詳細に面を敷かない、または選んだ行の色を詳細にも掛ける（どこまでが詳細か見分けにくい）
  - 詳細の読み上げの節に名前を付けない（WCT の形）（中に入った時に、何のまとまりかが読まれない）
---

## 並びの一部の差し替え（行 P02e3）

Decision（Grill の 1〜3 巡目、Issue #1277。答えは [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1277#issuecomment-7652160760) と [2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1277#issuecomment-7652237132) と、設計の PR #1297 の [3 巡目](https://github.com/YUKIKEDA/XylemUI/pull/1297#issuecomment-7655910814)）:
  Core に `ListSignal<T, TKey>`（`Signal.CreateList(items, key)`）を足す。項目とキーと変化を持つシグナルで、操作は範囲の差し替え `Splice(start, removeCount, items)` と全体の置き換え `Set(items)` の 2 つである。キーと位置は要約を持つ B+ 木（zed の `SumTree` の形）に持ち、キーから番号への表は型の 1 つだけにする。`VirtualFor`・`For`・ListBox（グループのあるものを含む）は key の引数の無い別の overload で受け、ツリーは `roots` と `children` で受ける。差し替えはその場で当て、消えたキーの後始末だけを batch の終わりに行う。同じキーは操作ごとに確かめて `InvalidOperationException` を投げ、並びを変えない。ツリーが書く開いた節の集合とチェックの集合は、構造を共有する持続的な集合（HAMT）にする。`Get()` は自分を返し、`ListSignal` は `IReadOnlyList<T>` と構造体の列挙子と版の番号を持ち、`IndexOf` を公開する。キーから葉への表は 85,000 バイト未満の区画に分けた線形 hash にし、要約の木は `ListSignal`（項目の数）と `VirtualFor`（測った長さ）の 2 つにする。batch の中で外して足し直した行の測った長さは batch の中だけの表で戻し、基準の行のキーが外されたら batch の終わりに基準を決める。ツリーは読んだ節ごとのオブジェクトと、節ごとに子の並びを読む Effect を持つ。グループのある ListBox の行の木は項目のキーを持たず、`IndexOf` と項目の数の要約で写す。設計書 §3.4「並びの一部の差し替え」と §13.1「一覧とデータの組」の「大きいツリーの開け閉め」。

Reason:
  項目の Signal で渡す形は、変化のたびに並び全体を渡し直すので、費用が行の数に比例し、ツリーは約 17,000 行で §11.3 の入力の予算 0.5 ms に届く（`docs/benchmarks/b4f-tree.md`）。WinUI（`controls/dev/Repeater/ViewManager.cpp` 407〜537 行目）、Avalonia 12.1.4（`src/Avalonia.Controls/VirtualizingStackPanel.cs` 344〜385 行目）、GPUI（zed v1.25.3 の `crates/gpui/src/elements/list.rs` 503〜549 行目）は、どれも変化を範囲で受け、その場で番号を直す。WinUI の TreeView の平らな並びは、キーの表を並び自身に持つ（`dxaml/xcp/inc/indexed_list.h` 20〜23・69 行目、`controls/dev/TreeView/ViewModel.h` 34 行目）。

Rejected（1 巡目）:
  - 口を internal にして Primitives の部品だけが使う（アプリの大きな一覧の書き換えは行の数に比例したまま残る。ListBox は 1 万件の書き換えで入力の段が 159.3〜171.6 µs（`docs/benchmarks/b4e-move.md`）。比べた 3 つは公開している。問い 1）
  - 任意の並びが実装する変化の知らせのインターフェース（.NET の `INotifyCollectionChanged` の形）（知らされた変化が中身と合うかを Core が確かめられない。前例の TreeDataGrid は変化ごとに事象の引数と `ListSpan` を作る（`HierarchicalRows.cs` 318〜324・333〜353 行目、`914572f`）。問い 2）
  - GPUI の形で、アプリが自分の並びを渡したまま `VirtualListState` に範囲と数だけを知らせる（正本が 2 つになり、数がずれても気づけない。問い 2）
  - Flutter の形で、数と「番号の項目」「キーの番号」を返す関数を渡す（`widgets/scroll_delegate.dart` 517〜541 行目）（測った長さをキーで覚える累積の和は、行がどこへ動いたかを知らないと O(n) で作り直す。問い 2）
  - `INotifyCollectionChanged` の 5 つの操作（Add・Remove・Replace・Move・Reset）（Move と Replace は範囲の差し替えで表せる。Avalonia と WinUI も移動を外して足すこととして扱う。問い 3）
  - 差し替えを記録して Materialization でまとめて当てる（それまで `FocusIndex`・`PositionOf`・`IndexAt` が古い番号で答える。問い 4）
  - 変化の範囲を 1 つの覆う範囲にまとめる（離れた 2 つの変化で間の全部を作り直す。問い 4）
  - WinUI の `indexed_list` の形（64 個までのブロックと始めの位置の目録）（差し込みが O(64 + ブロックの数) で、n に比例する項が残る。設計の PR で B+ 木と並べて測った。どちらも予算に収まり、問い 26 で B+ 木のままにすると決めた。問い 5・26）
  - 平らな配列を memmove でずらし、累積の和を O(n) で作り直す（費用が行の数に比例し、受け入れに合わない。TreeDataGrid の `List<T>.InsertRange` の形。Flutter の TreeSliver はずらさず、開け閉めのたびに平らな並びを空にして全部を入れ直す（`widgets/sliver_tree.dart` 626〜635 行目）ので、こちらも行の数に比例する。問い 5）
  - 開いた節の集合の写しと全部の差を残し、受け入れを「変わった行の数と開いた節の数に比例」に書き直す（開いた節が多い木で予算を外れる。問い 6）
  - 開いた節の集合の公開の型を決め直す（3 巡目の 5 で退けた形に戻る。問い 6）
  - 子の並びと根の並びの変化を別の行にするか、行の数に比例したまま限界として書く（WinUI の TreeView（`ViewModel.cpp` 1311〜1390 行目）と TreeDataGrid（`HierarchicalRows.cs` 300〜430 行目）は子の変化をその範囲だけで直す。問い 7）
  - 受け入れの場面を 11,000 と 100,000 行だけ、または 11,000 と約 20,000 行にする（費用が行の数で変わらないことを示せない。問い 8）
  - 行の外の割り当てを 0 にする（外した葉を持ち続ける。問い 9）
Rejected（2 巡目）:
  - 並びはキーを持たず、同じキーの関数を渡した使い手で表を共有する（同じ意味の別のラムダで表が 2 つになる。比べた中に前例が無い。問い 10）
  - 使い手がそれぞれ表を持つ（hash の時間とメモリが 2 倍になる。問い 10）
  - 今の `items` の引数で型を見分ける（渡した key が並びのキーと同じかを実行時に確かめることになり、キーを決める所が 2 つになる。Avalonia の `ItemsSourceView.SetSource`（`ItemsSourceView.cs` 268〜287 行目）と WinUI の `InspectingDataSource`（`InspectingDataSource.cpp` 162〜200 行目）は 1 つの引数で型を見分けるが、キーの引数を持たない。問い 11）
  - `For` を外す、または `VirtualFor` と ListBox だけにしてほかを別の行にする（Avalonia の仮想化しない一覧も範囲の変化を受ける（`Presenters/PanelContainerGenerator.cs` 43〜120 行目）。問い 12）
  - 同じキーを batch の終わりに確かめて batch の操作を全部戻すか、`ErrorReporting` に知らせて操作だけを捨てる（前者は操作の記録が要り、その場で当てる問い 4 と合わない。後者は書いた側が失敗をその場で知れない。問い 13）
  - 型の名前を `KeyedList<T, TKey>`（コンストラクタ）か `ListState` にする（前者はシグナルであることが名前から読めず、後者は項目を持たない GPUI の `ListState` と `VirtualListState` に紛らわしい。問い 14）
  - `InsertRange`・`RemoveRange` の包みを足すか、WinUI の `InsertAt`・`RemoveAt`・`ReplaceAll` にする（前者は同じ働きの口が 3 つになり、後者は 1 つずつの操作で、開け閉め 1 回を範囲 1 つで渡す問い 3 と合わない。問い 15）
Rejected（3 巡目）:
  - `IndexOf` を internal にする（WinUI の平らな並び（`controls/dev/TreeView/ViewModel.cpp` 643〜653 行目）と Avalonia の `ItemsSourceView.IndexOf`（`ItemsSourceView.cs` 148 行目）は公開している。問い 16）
  - batch の中で外して足し直した行の測った長さを捨て、見積もりに戻す（GPUI の `splice` の形、`list.rs` 526〜529 行目。スクロールの高さが並び全体を渡し直した時と違う。問い 17）
  - 基準の行のキーが外されたら、外した範囲の始めにずれ 0 で置く（GPUI の形、`list.rs` 537〜548 行目。並び全体を渡し直した時と番号が違う。問い 18）
  - ツリーの今の先行順の配列に要約の B+ 木を重ね、子の並びを 1 つの Effect で読む（子の並び 1 つの変化で、読んだ節の数に比例する費用になり、問い 7 と合わない。問い 19）
  - 開いた節の集合を、前の集合と変えたキーの鎖にして長くなったら `HashSet` に畳む（引く費用が鎖の長さに比例する。`TKey` に順序が無いので平衡二分木の持続的な集合は作れない。問い 20）
  - グループのある ListBox の行の木がすべての行のキーを hash に持つ（項目のキーの表がアプリの `ListSignal` の表と合わせて 2 つになり、問い 10 で退けた形になる。問い 21）
  - チェックの集合の写しを別の行にする（開いた節の集合と同じ種類の写しで、仕組みも同じ。問い 22）
  - `Get()` が版ごとに読み取り専用の窓のオブジェクトを返す（変化ごとに 1 つ割り当てる。Avalonia の `ItemsSourceView` も元の並びをそのまま持って読む（`ItemsSourceView.cs` 268〜287 行目）。問い 23）
  - キーから葉への表を HAMT にするか、`Dictionary` にする（HAMT は差し替えごとに O(log n) の割り当てがあり、引くのに数段たどる。`Dictionary` は 11,000 行で約 264 KB の entries の配列が LOH に入り、容量を越えると O(n) で作り直す（WinUI の `indexed_list.h` 448・618 行目の `std::unordered_multimap` と同じ）ので、問い 9 と合わない。問い 24）
  - 要約の木を 1 つにし、表示ごとの要約の枠を持たせる（同じ並びを 2 つの一覧で見せると枠が増える。GPUI が 1 つの木に高さも持つのは `ListState` が項目を持たないから（`list.rs` 292〜299・503 行目）。問い 25）
  - 測定を受けて `indexed_list` の形に変える（100 万行で区画の配列と区画の Fenwick 木（それぞれ約 125 KB）が LOH に入り、問い 9 と合わない。差し替えは B+ 木が 3〜43 倍速く、読みの遅れは 1 回 18〜208 ns で予算の 0.05 % 未満（`docs/benchmarks/p02e3-structure.md`）。問い 26）
  - `Set` で前の並びと中身を比べ、同じなら知らせない（比べるのが O(n) になる。Flutter の `ValueNotifier` も、値を差し替える時は等号で比べるだけで一覧の中身までは比べない、`packages/flutter/lib/src/foundation/change_notifier.dart` 559 行目。提案 A）
  - ツリーが開いた節の子孫の行を、公開の `Splice` に配列で渡して書く（見えている子孫が約 10,000 を越えるとその配列が LOH に入る。提案 B）
Rejected（実装の PR #1312、[P1](https://github.com/YUKIKEDA/XylemUI/pull/1312#issuecomment-7665942014)）:
  - ツリーの行の `ListSignal` も、ほかと同じくキーから葉への表を持つ（ツリーは節を節の表に持つので表が 2 つになり、1 万の子を開け閉めする歩の時間の約 25 % が表の引き・足し・消しだった。`docs/benchmarks/p02e3-list-signal.md`）

---

## タイルの格子と GridView（行 P02e2、行 B4 の実装の 12）

Decision（行 P02e2 の Grill の 1 巡目と 2 巡目、Issue #1503。2026-12-21 にオーナーがすべて推奨のとおりに決定。答えは [Issue #1503 の本文](https://github.com/YUKIKEDA/XylemUI/issues/1503) と [コメント 7900436409](https://github.com/YUKIKEDA/XylemUI/issues/1503#issuecomment-7900436409)）:
  同じ大きさのタイルの格子は、`VirtualFor` の並べ方の 1 つ（`VirtualOptions.Tiles`）にする。段の中の数は固定か、タイルの最小の長さから floor で数えて最大の数で抑える。タイルの長さはアプリが渡し（固定の長さか縦横の比）、測らない。縦と横の両方を持ち、段を占める項目（グループの見出し）を持つ。余りは既定で伸ばし、伸ばさずに揃える形も持つ。間隔は主軸と交差軸で別にする。番号の API は項目の単位のままにする。段の中の数が変わるリサイズは、作ったタイルを残して置き直す。設計は §3.4「タイルの格子」

Decision（行 B4 の GridView の G1〜G9、Issue #1095。2026-12-21 にオーナーがすべて推奨のとおりに決定。答えは [コメント 7900344140](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7900344140) と [7900436737](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7900436737)）:
  役は ListBox と ListBoxItem。段に沿った矢印は番号の ±1 で段の端を越え、段をまたぐ矢印は段の中の数だけ動き、欠けた最後の段では最後の項目へ動き、始めの位置を覚える。Home・End は最初と最後、PageUp・PageDown は見えている段の数だけ動く。文脈は `GridView` と `GridView horizontal` で、`list::SelectAbove`・`SelectBelow` を足す。グループの中で位置と数を数える。囲んで選ぶ時は、作っていないタイルも含めて四角と重なるタイルを選ぶ。並べ替えは実装の 12 番目に入れる。設計は §13.1「GridView」

Reason:
  WinUI の ItemsRepeater は Layout を替えて格子にし（`controls/dev/Repeater/ItemsRepeater.idl` 434 行目）、GTK の GridView は ListView と同じ `GtkListBase` の上にある（`gtk/gtkgridview.c` 1091〜1092 行目）。同じ並べ方の 1 つにすれば、ListBox の選択・フォーカス・`ListSignal`・上に残る行が、そのまま格子でも使える。GridView の役は、WinUI（`GridViewAutomationPeer_Partial.cpp` 66〜68 行目）、WinUI の ItemsView、Avalonia と同じ List で、同梱の AccessKit では Grid にすると Grid のパターンが無く選択も空になる

Rejected（P02e2）:
  - 格子を別の Core の要素にする（選択・`FocusIndex`・`ListSignal`・上に残る行の口が 2 つになる。P1 の (b)）
  - Primitives が項目を段ごとに束ね、段を `VirtualFor` の 1 行にする（段のキーが段の中の数で変わるので、リサイズのたびに全部の段を作り直す。フォーカスと a11y と選択の番号が段の単位になる。P1 の (c)）
  - Flutter の `SliverGridDelegateWithMaxCrossAxisExtent` の、最大の長さで割って切り上げる数え方（`rendering/sliver_grid.dart` 504〜508 行目。WinUI と GTK は最小の長さから切り捨てて、最大の数で抑える。P2 の (b)）
  - タイルの大きさを最初の項目を測って決める（WinUI の `UniformGridLayoutState.cpp` 58〜61 行目。最初の項目がほかと違うと崩れ、測るためだけにタイルを作る。P3 の (b)）と、段ごとに一番高いタイルに合わせる（GTK。位置を割り算で求められない。P3 の (c)）
  - 縦の格子だけにする（Flutter・WinUI・GTK は両方を持つ。P4 の (b)）
  - グループごとに格子を作り、外の `VirtualFor` に入れ子にする（矢印・囲んで選ぶこと・「全部選ぶ」が入れ子の一覧をまたぐ。P5 の (b)）と、段を占める項目を持たない（§13.1 は GridView に上に残る見出しを持たせると決めている。P5 の (c)）
  - 大きさの違うタイルとメイソンリーを、この行に入れるか、範囲の外にする（この行は同じ大きさのタイルの行として決まった。行 P02e4 に分けた。P6）
  - 余りを伸ばすだけにする、または揃えるだけにする（P7。WinUI は両方を選べる、`ItemsRepeater.idl` 88〜105・448〜451 行目）
  - 間隔を箱の `.Gap()` の 1 つの値にする（P8。Flutter と WinUI は主軸と交差軸で別に持つ）
  - 段と段の中の位置という 2 次元の位置を公開の API に出す（P9）
  - 段の中の数が変わったら、作ったタイルを作り直す（P10）
Rejected（設計の PR #1505 の提案 1〜13。2026-12-21 にオーナーがすべて推奨のとおりに決定、[PR #1505 のコメント 7900628109](https://github.com/YUKIKEDA/XylemUI/pull/1505#issuecomment-7900628109)）:
  - `MaxColumns` の既定を 7 にする（GTK の `DEFAULT_MAX_COLUMNS`、`gtk/gtkgridview.c` 42 行目。上限は用途でアプリが決める。WinUI の既定は上限なしの -1。提案 2）
  - 受けない組み合わせを黙ってどちらかで優先する（間隔や長さの元が 2 つになり、どちらが効くかがアプリから見えない。提案 3）
  - Alt と段をまたぐ矢印で、WinUI と同じく番号を 1 つだけ動かす（`ListViewBaseItem_Partial.cpp` 2095〜2129 行目。Alt+上と上で動く先が違う。提案 11）
  - GridView の設定を `GridViewOptions` として別に作る（選択・開く動作・並べ替え・囲みの見た目が ListBox と同じで、record が 2 つになる。提案 10）

Rejected（段のキャッシュの作り、実装の PR #1510。2026-12-21 にオーナーが区間の B+ 木に決定）:
  - 区間を Fenwick の配列に置く（番号と位置の行き来は O(log g) だが、見出しの差し入れと取り除きのたびに配列を作り直すので O(g) になり、見出しが多いと大きな配列が LOH に入る）
  - `LengthTree` の作りを写した、区間のための別の B+ 木を書く（同じ木の作りが 2 つになる。要約を型の引数にした共通の木 `SummedTree` を、`LengthTree` と区間の木の両方が使う）

Rejected（GridView）:
  - 役を Grid と GridCell にする（GTK の形、`gtkgridview.c` 1224 行目。同梱の AccessKit では UIA の DataGrid になって Grid のパターンが無く、選択も空になる。段の中の数が幅で変わるので、行と列の番号には意味が無い。G1）
  - 段の端で止まる（APG の格子の形。確かめていない。WinUI・GTK・Avalonia は次の段へ進む。G2）
  - 欠けた最後の段で動かない（古い WinUI の ItemsWrapGrid、`WrappingLayoutStrategyImpl.cpp` 500〜504 行目）と、最初の段へ回る（見本の格子の形。ListBox は端で回らない）（G3）
  - 並べ替えを GridView に入れない（WinUI の GridView は並べ替えを持つ。G4）
  - 動くたびに番号から位置を求め、始めの位置を覚えない（ItemsWrapGrid と GTK。欠けた段を通ると位置が変わる。G5）
  - GridView を `ListBox` の文脈の行で受ける（1 つの文脈で、上下が 1 つ動く意味と段の中の数だけ動く意味の 2 つを持つ。G7）

---

## FlipView の地の色と端の矢印（行 B4 の実装の 13e）

Decision（2026-12-23 にオーナーが決定。地は [Issue #1095 のコメント 7993915009](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)、ハイコントラストの端の矢印は [Issue #1095 のコメント 7998705418](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7998705418)。設計書 §13.1「FlipView の値」と「WinUI から写す部品の色」の表）:
  WinUI の `SolidBackgroundFillColorBase`（FlipView の地）は、窓の地と同じ `colorNeutralBackground1` に写す。ハイコントラストで端の使えないボタンの矢印は GrayText にする。

Reason:
  `SolidBackgroundFillColorBase` は、WinUI の窓の土台の層の色である。XylemUI のテーマは、窓の土台（`FluentRoot` の根の箱と、Mica を使えない時の単色）をすでに `colorNeutralBackground1` で塗る（Fluent v9 の `FluentProvider` と同じ）。同じ役の色を別のトークンにすると、FlipView の地が窓の地と食い違う。

Rejected:
  - `colorNeutralBackground3`（Light #F5F5F5、Dark #141414）。Fluent の層の名前からは近いが、窓の地と違う色になる。暗は WinUI（#202020）より暗い
  - `colorNeutralBackground2`（Light #FAFAFA、Dark #1F1F1F）。暗は WinUI に近いが、窓の地と違う色になる
  - WinUI の値（Light #F3F3F3、Dark #202020）をそのまま描く。ブランドの色とトークンの上書きが効かない
  - ハイコントラストの端の矢印を、WinUI の `ControlStrongFillColorDisabledBrush` のとおり ButtonFace にする（`Common_themeresources_any.xaml` 449 行目）。ButtonFace のボタンの地の上で、矢印が見えなくなる

## 揃えた段のタイル（行 P02e4）

Decision（行 P02e4 の Grill、Issue #1554。2026-12-22 にオーナーが問い 1〜8 をすべて推奨のとおりに決定。答えは [Issue #1554 の本文](https://github.com/YUKIKEDA/XylemUI/issues/1554)）:
  段の主軸の長さをそろえ、項目ごとの縦横の比で交差軸の長さを決める形だけを、この行で出す。メイソンリーは名前のある別の行 P02e5 にする。設計は今、実装は v1 の部品の行の後である。段は、WinUI の普通の道と同じく、見える所の周りの範囲だけでならし、その外は 1 段あたりの平均の数で見積もる。比はアプリが関数で返し、返さない項目は作った時に測り、まだ作っていない項目は平均にする。`VirtualOptions` に `Tiles` と並ぶ欄を足す。縦と横の両方の向きと、段を占める見出しを持つ。段の幅の余りは、既定で広げて埋め、最後の欠けた段は広げない。項目ごとの最小と最大の長さを受け、項目を段に固定する命令は出さない。形は設計書 §3.4「揃えた段のタイル」。型と欄の名前、既定、問いに無い細部は、設計の PR #1555 の提案 1〜13 と、レビューの B3 から足した GridView の問い C〜F として、2026-12-22 にオーナーに 1 つずつ尋ね、オーナーがどれも推奨のとおりに決めた（提案 1・2・12 は [PR #1555 のコメント 7947720455](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947720455)、ほかは [PR #1555 のコメント 7947681175](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947681175)）。

Reason:
  揃えた段を仮想化して持つのは、読んだ上流では WinUI の `LinedFlowLayout`（microsoft-ui-xaml `3f2cbed9`、`controls/dev/Repeater/ItemsRepeater.idl` 557 行目）だけである。WinUI の速い道は、幅が変わるたびに全部の項目を並べ直し、項目がある数を越えると利点が消える（`controls/dev/Repeater/LinedFlowLayout.cpp` 5756〜5761 行目）。100 万項目と、行を作らないフレームの割り当て 0 B は、変えない条件である。仮想化したメイソンリーは、WinUI、Flutter 3.47.8 の本体、Avalonia 12.1.4、GTK 4.18.6 のどれにも無かったので、CSS の仕様を読んでから別の行で決める。

Rejected（問い 1〜8）:
  - 揃えた段とメイソンリーを、この行で一緒に出す（メイソンリーには比べる上流が無い。問い 1）
  - メイソンリーを入れない（写真の一覧と並ぶよく使われる形で、CSS が仕様を作っている。問い 1）
  - すぐに実装まで進める、または v1.0 の後にする（問い 2）
  - WinUI の速い道だけを持つ（全部の項目を前から 1 度見るので、幅が変わるたびに O(N) で並べ直す。`LinedFlowLayout.cpp` 5760 行目。問い 3）
  - 速い道と普通の道の両方を持つ（全部の比が分かる時だけ速い道にする WinUI の形。100 万項目では速い道の利点が消えるので、2 つ目の道を持つ理由が無い。問い 3）
  - 比を関数だけで受ける、または測るだけにする（関数の無い項目が並べられない、または比が分かっているアプリにも測らせる。問い 4）
  - 比を WinUI と同じく、範囲を示す事象で配列として受ける（`ItemsRepeater.idl` 542〜550 行目。事象のたびに配列を作るので、0 B を守れない。`LinedFlowLayout.h` 783〜784 行目。問い 4）
  - 今の `TileLayout` に欄を足す（同じ欄の意味が形ごとに変わる。問い 5）
  - 新しい要素にする（選択・`FocusIndex`・`ListSignal`・上に残る行の口が 2 つになる。上の P02e2 の P1 と同じ理由。問い 5）
  - 見出しだけを持つ、または向きも見出しも持たない（WinUI の `LinedFlowLayout` の形。同じ大きさのタイルの格子と範囲がそろわない。問い 6）
  - 余りの既定を、WinUI と同じく広げない `None` にする（`LinedFlowLayout.h` 22〜23 行目。同じ大きさのタイルの格子の既定（P7）とそろわない。問い 7）
  - 項目を段に固定する命令（`LockItemToLine`、`LinedFlowLayout.cpp` 56 行目）も出す、または最小と最大の長さも出さない（問い 8）

Rejected（PR #1555 の提案と問い C〜F。提案 1・2・12 は [PR #1555 のコメント 7947720455](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947720455)、ほかは [PR #1555 のコメント 7947681175](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947681175)）:
  - 段の長さを省略できるようにし、省略した時は項目から決める（WinUI の `LineHeight` の NaN、`LinedFlowLayout.h` 26 行目。提案 1）
  - `Lines` と `Tiles` を両方渡された時に `Lines` を優先する（渡し間違いが黙って通る。提案 2）
  - 比を番号ごとの配列に持つ（`ListSignal` の一覧の `LengthTree` は段を占める項目の長さも同じ木に書くので平均が崩れ、関数で比を渡すアプリにも 1 項目ごとのメモリが要る。提案 3）
  - 比の変わったことを、変わった範囲を渡して知らせる、または一覧の項目を差し替えて知らせる（`ListSignal.Set` は一覧全体の入れ替えで、同じキーを戻す `Splice` は古い長さを戻し、`ListSignal` でない一覧には口が無い。提案 5）
  - PageUp と PageDown で、並べた範囲の中で止まる（画面の数だけ動かない。問い C）
  - 画面の外へ流れたフォーカスから、見積もりの位置で行き先を選ぶ（分けた後に段が変わり、別の段へ跳ぶ。問い D）
  - 並べる範囲の外まで届いた囲みを、見積もりの位置で選ぶ、または並べた範囲に限る（見積もりは分けた後に変わり、限ると囲んだのに選ばれないタイルが出る。問い E）
  - 並べ替えの途中で、差し込みの印だけを出す（1 つ動かすと後ろの段の分け方が変わり、置いた後の形が見えない。問い F）
  - 始めの比の平均に下限を付けない（読み込み中の小さな比で、作ってすぐ捨てる行が出る。提案 4）
  - 段を分ける範囲を作る範囲だけにする、または決まった項目の数にする（スクロールのたびに分け方が揺れる、または画面の大きさに合わない。提案 6）
  - 段を 1 回で決める、またはむらが最小になる分け方を探す（1 回ではむらが残り、最小を探すと範囲の項目の数に対して時間が読めない。提案 7）
  - ならしの配列を毎回作る（行を作らないフレームの割り当て 0 B を守れない。提案 8）
  - 1 段あたりの平均の数を丸めずに使う、または見出しも平均に混ぜる（少しの揺れで遠くの項目の段の番号が変わり、見出しを混ぜると平均が崩れる。提案 9）
  - スクロールのたびに見えている段も分け直す、または幅が変わるまで一切変えない（見えている段が動く、または比の変化と `Splice` が映らない。提案 10）
  - 幅が変わった時に、スクロール量を 1 段あたりの平均の数の比で直す（WinUI の形。見えている最初のタイルの位置が動く。提案 11）
  - 揃えた段を並べるだけの一覧に限り、GridView では使えなくする（写真の一覧は選択とキーの移動を要る。提案 12）
  - 比を関数で返す形だけで測る（測る形の、作るたびに測り直す時間が測られない。提案 13）

Rejected（実装の前の残り、Issue #1554。2026-12-22 にオーナーが推奨のとおりに決定、[Issue #1554 のコメント 7949209287](https://github.com/YUKIKEDA/XylemUI/issues/1554#issuecomment-7949209287)）:
  - 並べ替えの置く位置を、見せている並びで読み、空けた場所の中にいる間は変えない（組み直しで空けた場所が別の段へ移ると、また動き得る）
  - 見せている並びで読み、前の位置から動いた向きで直して、300 ms 待ってから並びを動かす（WinUI の GridView、`dxaml/xcp/components/livereorderhelper/lib/LiveReorderHelper.cpp` 80〜103 行目と `ListViewBase_Partial_Reorder.cpp` 50〜51 行目。同じ大きさのタイルの形で、組み直しのある段では 300 ms ごとに行き来が続き得る）
  - `Lines` の無い一覧で `InvalidateAspectRatios()` を呼んでも何もしない（呼び間違いが黙って通る）

Rejected（ドラッグの間に一覧が変わった時、Issue #1554 と #1568。2026-12-22 にオーナーが推奨のとおりに決定、[PR #1567 のコメント 7949797167](https://github.com/YUKIKEDA/XylemUI/pull/1567#issuecomment-7949797167)）:
  - マウスを動かすまで待つ（今の一覧の動き。離すと、見えていた場所と違う所に入ることがある）
  - ドラッグを取り消す（Flutter の `reorderable_list.dart` 796〜799 行目の形。アプリの更新のたびに操作が切れる）

Rejected（ドラッグの間のスクロール、Issue #1568。2026-12-23 にオーナーが推奨のとおりに決定、[PR #1577 のコメント 7956320705](https://github.com/YUKIKEDA/XylemUI/pull/1577#issuecomment-7956320705)）:
  - マウスが動くまで待つ（ホイールや見えている行を保つスクロールの後に、見えていた場所と違う所に入ることがある。WinUI の ListView には、スクロールだけの時に当て直すコードが見つからない）

Rejected（作者の選択。オーナーには聞いていない）:
  - 動かす前の並びをドラッグの始めに写して残す（今の一覧は layout の位置をそのまま読む。写しはスクロールで外へ出た段を作れず、写しの分だけ割り当てが増える）

---

## メイソンリー（行 P02e5）

Decision（行 P02e5 の Grill、Issue #1788。2026-12-23 にオーナーが 8 問をすべて推奨のとおりに決定。答えは [Issue #1788 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998083437) から 8 件）:
  列の幅をそろえ、一番低い列に置く。差が許容（既定 16）の中の列は同じ高さとみて順に選ぶ。長さの関数があれば行を作らずに先頭から正確に置き、無ければ跳んだ先から並べ、先頭で列がずれたら並べ直す。Tab と読み上げは番号の順、矢印は 4 つの向きとも画面で近いタイル。挿入・削除では後ろを全部並べ直す。全部の列を占める項目だけを持ち、縦と横の両方を持つ。

Reason:
  仮想化したメイソンリーは、読んだ上流では WCT の `StaggeredLayout`、flutter_staggered_grid_view 0.8.0、Android の `StaggeredGridLayoutManager`、Compose の `LazyStaggeredGrid` にある。WinUI、Flutter の本体、Avalonia、GTK、GPUI には無い。CSS Grid 3 の `fit-tolerance`（csswg-drafts `f0329ecf`、`css-grid-3/Overview.bs` 788〜870 行目）は、ほぼ同じ高さの列の間で読む順が跳ね返るのを減らす。先頭から全部を作る WCT の形（`StaggeredLayout.cs` 222〜282 行目）は、100 万項目の末尾へ跳ぶと 100 万行を作る。

Rejected（Grill の 8 問）:
  - いつも一番低い列に置く（WCT と flutter_staggered_grid_view の形。ほぼ同じ高さの列の間で順が跳ね返る）、またはいつも順に回る（CSS の `infinite`。列の長さが大きく離れる）
  - いつも先頭から並べる（遠くへ跳ぶと前の全部を作る）、またはいつも跳んだ先から並べる（長さの分かるアプリでも、戻るとタイルが列の間で動き、スクロールバーが見積もりになる）
  - 列ごとに幅を決められる（CSS の `grid-template-columns`。仮想化した上流のどれにも無く、長さの関数が幅を 1 つで受けられない）
  - 見た目の順で Tab と読み上げを進める（長さが変わると順が変わり、画面に入るたびに位置で並べ直す費用がかかる）
  - 左右の矢印で番号の前後へ動く（番号の次は、隣の列の離れた高さにあることが多く、押した向きと動く向きが食い違う）
  - 挿入・削除の後ろの列を保つ（前の長さで後ろの位置が決まるので、保った列と前の変化が食い違う）
  - 2 列や 3 列にまたがるタイル（CSS の `span n`。読む順が後戻りする、`Overview.bs` 262〜300 行目の例）
  - 縦だけにする（WCT の形。タイルの格子と揃えた段の向きとそろわない）

---

## 文書とコードの表示、チャット（行 DV1・CT1）

Decision（Grill の 13 巡目、Issue #931）:
  DV1 の大きな文字は、固定の大きさの塊の rope で持ち、塊ごとの要約で行と UTF-16 の位置を引く。1 千〜1 千万文字で `string` と比べて測って確かめる。行 B9 の欄の公開の型は `Signal<string>` のまま。文書の表示は、ブロックの木の文書の形を持ち、最初の作り手を Markdown にする（案 b）。行 CT1 のメッセージと行 RT1 の編集も同じ形を使う。CT1 の古いメッセージは、アンカーを保つ前への追加で上に足す（案 a）。この形は行 P02e で `VirtualFor` に入っている。

Reason:
  zed v1.25.3 の `Rope`（`crates/rope/src/rope.rs` 26 行目）は、塊の大きさの上限を `MAX_BASE` で決め（`crates/rope/src/chunk.rs` 14・32 行目）、要約の `TextSummary` に UTF-16 の長さと行の数を持つ（`rope.rs` 1280〜1291 行目）。文書の形を 1 つにすれば、DV1・CT1・RT1 が同じ描き方と位置の扱いを使える。

Rejected:
  - 大きな文字も `string` 1 つで持つ（Flutter 3.47.8 の `TextEditingValue.text`（`packages/flutter/lib/src/services/text_input.dart` 1006 行目）と Avalonia 12.1.4 の `TextBox.Text`（`src/Avalonia.Controls/TextBox.cs` 635 行目）は `string`）（1 打ごとに文字全体を作り直し、行の位置も初めから数え直す。費用は 1 千万文字までで測って確かめる。Grill の 13 巡目、Issue #931）
  - Markdown を、文書の形を通さずに直に要素にする（案 a。zed v1.25.3 は Markdown を、元の文字の範囲を付けた事象の平らな列 `ParsedMarkdown` に解析し（`crates/markdown/src/markdown.rs` 1489〜1491 行目）、そこから GPUI の要素を作る）（形が Markdown に結び付き、CT1 のメッセージや RT1 の編集、ほかの作り手が同じ形を使えない。同じ Grill）
  - 上に足した時の位置を、アプリが自分で直す（案 c）（足した行の大きさが分かるのは layout の後なので、アプリが直すと 1 フレームずれる。文書の順と、Tab と a11y の順（§7.1）を正しく保つには、`VirtualFor` が基準の行をキーで追う必要がある。GPUI の `ListState::splice` も、基準の項目より上を入れ替えると基準の番号をずらす（zed v1.25.3 の `crates/gpui/src/elements/list.rs` 503・545〜546 行目）。同じ Grill）


Decision（下にそろえる一覧、行 CT1。2026-12-24 にオーナーが Grill の 1 巡目をすべて推奨のとおりに決定、[Issue #1853 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8014682893) ほか。設計書 §3.4「下にそろえる一覧」）:
  `VirtualFor` の一覧は、いちばん下にいる間、新しい行と伸びる最後の行に付いていく。上へ少しでも動かすと止まり、下から 1 論理画素以内に戻ると再開する。伸びる最後の行は下の端を見せる。短い一覧は下に寄せる。外から Tab で入るといちばん新しい行に移る。新しく最後に来たメッセージは、アプリが何も呼ばなくても、一覧の通知（行 AX5 の `Announcer`）で 1 回読む。伸びている途中のメッセージは、アプリが付けた印が外れた時に読む。「新しいメッセージ」のボタンはアプリが作り、一覧は付いていっているかと下に足された数を知らせる。

Reason:
  読んでいる所が勝手に動かず、戻れば自動で付いていく（GPUI の `list.rs` 938〜940・1209〜1217 行目、WinUI の `KeepLastItemInView`）。読み上げを行の `Live` にすると、仮想化した一覧がスクロールで作り直した古い行と、流れて伸びる行を、そのたびに読み直す（AccessKit の `adapters/windows/src/adapter.rs` 254〜262・310〜321 行目）。

Rejected:
  - 1 行より多く離れた時だけ止める（少し動いただけで、読んでいる所が新しい行で下へ戻る）
  - 伸びる最後の行を、画面より高くなったら行の頭で止める（GPUI の `scroll_to_end` は下の端を見せる、`list.rs` 597〜602 行目）
  - 短い一覧を上に寄せ、埋まってから下に付ける（新しい物の出る位置が、数によって変わる）
  - Tab で入った時に、ほかの一覧と同じく最初の行に移る（いちばん新しい行まで、全部の行をたどる。WinUI の `ListViewBase_Partial.cpp` 2097〜2115 行目は最後の項目に移る）
  - 読み上げを、一覧の役 Log の読み上げ領域に任せる（上の理由。作る範囲の外の行は節が無く、読めない）
  - 自動では読まず、アプリが行 AX5 の命令か一覧の口で読ませる（呼び忘れると、画面を見ない人が新しいメッセージを全部聞き逃す。オーナーは自動で 1 回読む形を選んだ）
  - 「新しいメッセージ」のボタンを、テーマの部品として持つ（チャットだけの部品を作らない決定、Issue #868）
  - 名前を GPUI に合わせ、寄せ方を `Alignment.Bottom`、付いていく形を `FollowTail`・`IsFollowingTail` にする（今の名前は、Avalonia の `ScrollViewer.ScrollToEnd`（`src/Avalonia.Controls/ScrollViewer.cs` 453 行目）と同じく End で書き、XylemUI にはまだ Tail の語が無い。オーナーは今の名前を選んだ、[Issue #1853 のコメント 8016692287](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8016692287)）
  - 前の最後の項目が無くなったら、別の会話に替わったとして読まない（「入力中」の行を本文に差し替えた時と、仮の鍵を替えた時に、新しい答えを読まない）
  - 付いていく時に、なめらかに動かす（§3.4.1「滑らかなスクロール」のとおり、XylemUI のスクロールはなめらかに動かさない。GPUI も layout のたびに端へ置き直す、`list.rs` 1043〜1049 行目）
---

## 文字の入力の部品（行 B9）

Decision（Grill の 10 巡目、Issue #917）:
  すべての編集を、Flutter の formatter の形の 1 つの公開の口に通す。変換中の文字には効かせない。フォームの枠は、任意の部品を包む `Field(label, control, help, error)` にする。

Decision（Grill の 12 巡目、Issue #927）:
  NumberBox の値は `Signal<double?>` にし、Enter とフォーカスが離れた時に確定し、解けない文字は残して Invalid にする。MaskedTextBox のマスクは自前の文法で読み、区切りの字は行 LC2 から取る。パスワードの欄は見せるボタンで切り替え、Caps Lock の警告は持たない。OTP の欄は、1 つの文字の欄に `MaxLength`・数字の formatter・枠の描画を載せる。

Reason:
  数値の欄・型のある欄・1 文字ずつの欄・トークンの欄は、どれも編集が欄に入る前に見る必要がある。前と後の値を受けて新しい値を返す形だけが、マスクの字の差し込みやキャレットの移動まで書ける（Flutter 3.47.8 の `TextInputFormatter.formatEditUpdate`、`packages/flutter/lib/src/services/text_formatter.dart` 108 行目）。

Rejected:
  - 部品ごとに入力の口を上書きする（Avalonia 12.1.4 の形。`MaskedTextBox` は打鍵を `OnTextInput`（`src/Avalonia.Controls/MaskedTextBox.cs` 363 行目）で、貼り付けを別にキーの処理（211 行目）で上書きし、`NumericUpDown` は打鍵を絞らず、確定の時に解析する（`src/Avalonia.Controls/NumericUpDown/NumericUpDown.cs` 1176 行目）。部品ごとに打鍵・貼り付け・IME の確定・a11y の SetValue の道を作り直すことになり、1 つでも漏れると数値の欄に数字でない文字が入る。アプリが自分の欄（電話番号など）を作れない。Grill の 10 巡目、Issue #917）
  - 欄の飾りの設定にラベル・補助の文・誤りを持たせる（Flutter 3.47.8 の `InputDecoration` の `labelText`・`helperText`・`errorText`、`packages/flutter/lib/src/material/input_decorator.dart` 3018・3110・3237 行目）（文字の欄にしか使えず、Select・Checkbox・Slider・NumberBox が同じ枠を使えない。同じ Grill）
  - NumberBox の値を `decimal?` にする（Avalonia 12.1.4 の `NumericUpDown`、`src/Avalonia.Controls/NumericUpDown/NumericUpDown.cs` 108 行目）（行 B2a のスライダーの値は `double` なので、同じ値を 2 つの部品に渡すたびに型を変えることになる。Grill の 12 巡目、Issue #927）
  - NumberBox の値を数の型の総称にする（zed v1.25.3 の `NumberField<T: NumberFieldType>`、`crates/settings_ui/src/components/number_field.rs` 28・258 行目）（値の型ごとに NativeAOT がコードを作るので、実行ファイルが大きくなる（`aot.mdc`）。この案に戻る時は、その前に NativeAOT のサンプルの大きさを測る。同じ Grill）
  - MaskedTextBox を、BCL の `MaskedTextProvider` を包んで作る（Avalonia 12.1.4 の形。`src/Avalonia.Controls/MaskedTextBox.cs` 304 行目で、`Culture`（既定は `CultureInfo.CurrentCulture`、18〜19 行目）を渡して作る）（XylemUI のアプリは `InvariantGlobalization` で動かせる（設計書 §0.1）。その下ではカルチャが不変のカルチャになり、ロケールの区切りを出せない。区切りは行 LC2 の CLDR の表から取る。NativeAOT で警告が出ないかも確かめていない。同じ Grill）
  - パスワードの欄に Caps Lock の警告を持つ（比べた 3 つとも持たない。Avalonia 12.1.4 の `src/Avalonia.Controls` と Fluent のテーマ、zed v1.25.3 の `crates/ui_input` と `crates/ui/src` に Caps Lock の語が無く、Flutter 3.47.8 の `material` と `widgets` にはアイコンの名前しかない）（持つには、Core と Platform にロックキーの状態を読む口が要る。今の `Key.CapsLock` はキーの名前で、状態は読めない。同じ Grill）
  - OTP の欄を、1 文字の欄を N 個並べて作る（案 ii）（貼り付けた符号を部品が N 個の欄に分ける必要があり、a11y の節も IME のクライアントも N 個になる。同じ Grill）

Decision（行 B9 の Grill の 1 巡目と 2 巡目の問い 1〜42、2026-12-07 にオーナーがすべて推奨のとおりに決定。Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476450391 、https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476466599 、https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476614424 ）:
  `Field` は Context の鍵で部品にフォーカスするノードを渡させ、誤りのほかに警告・成功・種類の無い知らせを持ち、誤りを polite で読ませる。検証はアプリが作る `FieldValidation<T>` で、「いつ見せるか」の既定は送った時、`Form` が既定を持ち欄が上書きする。`Field.Required` は印と必須の誤りの両方を作り、部品が見つけた誤りはアプリの規則の誤りに勝つ。`Form` は Enter で送らず、`Reset` は作った時の値に戻す。formatter は選択を持つ `TextEdit` を受けて並べて通し、組み込みは `MaxLength`・`Allow`・`Deny`・`DigitsOnly` である。複数行の欄は `MinLines`・`MaxLines` で伸び、欄は箱の中に前と後の枠を持つ。打てる ComboBox は AutoComplete の設定で作り、値は文字と項目の 2 つのシグナルにする。検索の欄は別の Primitive で、一覧を付けた欄は役 ComboBox である。NumberBox は打った値を範囲に丸めず、通貨の解析と式の計算（既定はオフ）を持つ。パスワードの欄はフォーカスを失うと伏せ字に戻り、見せる間も役と値を変えない（設計書 §13.1「文字の入力の組」）。

Reason:
  部品の誤り（読めない文字）にはアプリの規則に渡す値が無い。フォーカスを移す XylemUI では、assertive の読み上げは同じ文を 2 回読ませる。Select に打てる形を足すと、formatter・IME・`TextEditing` の道を 2 つ持つことになる。

Rejected:
  - 複数行の伸びる欄を別の Primitive（`AutoGrowTextArea`）にする（IME・formatter・a11y の口を 2 つの入口に持つことになる。Avalonia 12.1.4 は `TextBox` の `MinLinesProperty`・`MaxLinesProperty`（`src/Avalonia.Controls/TextBox.cs` 153・147 行目）で持つ。問い 1）
  - 任意の部品を包む `InputGroup(before, control, after)` で欄の前後の付属物を持つ（Avalonia 12.1.4 の `InnerLeftContent`・`InnerRightContent`（`TextBox.cs` 243・249 行目）、Flutter 3.47.8 の `prefix`・`suffix`（`packages/flutter/lib/src/material/input_decorator.dart` 633〜636 行目）、Fluent v9 の `contentBefore`・`contentAfter` は、どれも欄の箱の中の枠である。問い 2）
  - Select に `Editable` を足して打てる ComboBox にする（Avalonia 12.1.4 の `ComboBox.IsEditableProperty`、`src/Avalonia.Controls/ComboBox.cs` 47 行目。WinUI の `ComboBox::IsEditable`）（Select の値は項目の `T`、打てる形の値は自由な文字で、formatter・IME・`TextEditing` の道を Select にもう 1 つ通すことになる。問い 3）
  - 検索の欄を `TextFieldOptions.Kind = Search` にする（行 B2b が検索の欄を部品として使うので、欄の設定を行 B2b が自分で組み立てることになる。問い 4）
  - 一覧を付けた検索の欄を、外を Group、中を Edit にする（WinUI の `AutoSuggestBoxAutomationPeer`、Avalonia 12.1.4 の `AutoCompleteBoxAutomationPeer`）（開閉が Group に付き、行 PP1 で決めた欄の Expanded と controls の形とずれる。問い 5）
  - Esc で一覧を閉じ、打った文字に戻す（WinUI の `AutoSuggestBox_Partial.cpp` 634〜641・1134〜1146 行目）（APG は、閉じている時に Esc で欄を消すことを「任意」とする。一覧が開いていれば閉じるだけにし、何も消さない時は外へ通して行 B7 のダイアログの取り消しへ届ける形を採った。問い 6）
  - formatter が行 PP1 の `TextEditingValue(Text, Composition)` を受ける（選択を持たないので、マスクの字を差し込んだ後のキャレットの位置を書けない。問い 7）
  - formatter を 1 つだけ持つ（組み込みの `MaxLength` とアプリの formatter を、部品が合成し直すことになる。Flutter 3.47.8 は `List<TextInputFormatter>` を順に通す、`packages/flutter/lib/src/widgets/editable_text.dart` 1620 行目。問い 7）
  - `Field` の関係を、いつも `control` の要素に付ける（NumberBox や行 B12 の区切られた欄では、外の箱とフォーカスするノードが違い、誤りが役 SpinButton や Edit の節に付かない。問い 8）
  - `Field` の知らせを誤りだけにする（Flutter・zed・Avalonia の形）（Theme.Fluent が、Fluent v9 の警告と成功の Field を作れない。問い 9）
  - 誤りの文を assertive で読ませる、または `Form` の検証の時だけ assertive にする（Flutter 3.47.8 の `packages/flutter/lib/src/widgets/form.dart` 386〜403・430〜435 行目）（打つたびに検証する設定では 1 打ごとに読み上げが割り込み、XylemUI は最初の誤りへフォーカスを移すので同じ文が 2 回読まれる。問い 10）
  - 「いつ見せるか」の既定を打つたびか離れた時にする（行 B7 の `PromptAsync` の形と既定がずれる。問い 11）
  - `Form` が `onSubmit` を受けて Enter に割り当てる（Enter は 1 行の欄の `OnSubmit` と行 B7 の既定のボタンが受け持つので、3 つ目の持ち主ができる。Flutter 3.47.8 の `Form` も送る動作を持たない。問い 12）
  - NumberBox の打った値を範囲に丸める（WinUI の既定 `InvalidInputOverwritten`、`controls/dev/NumberBox/NumberBox.cpp` 459〜475 行目。zed v1.25.3 の `crates/settings_ui/src/components/number_field.rs` 502・730 行目）、または設定で選べるようにする（打った値と違う値が黙って入る。12 巡目の「解けない文字は Invalid」と行 B12 の「範囲の外の日は Invalid」に揃える。問い 13）
  - NumberBox が Esc を扱わない（Invalid の文字を戻す手がキーボードに無い。問い 14）
  - NumberBox の解析を `NumberFormatter` だけ、または関数の口だけにする（`NumberFormatter` だけでは、単位付きの欄（「12 px」）や 16 進の欄が書けない。WinUI は `INumberFormatter2`・`INumberParser` を差し替えられ、Avalonia 12.1.4 は `TextConverter` などを持つ。問い 15）
  - 通貨の `TryParse` を足さず、通貨の欄はアプリが関数の口で書く（WinUI と Avalonia 12.1.4 は通貨の記号を読む。問い 16）
  - 式の計算を持たない（WinUI の `AcceptsExpression` に並ばない。NativeAOT の大きさを測って重ければ問い直す。問い 17）
  - その場で編集できるラベルを GTK のまま F2 なしにする、またはダブルクリックで始める（F2 は Windows の名前の変更の慣習で、ダブルクリックは確かめたどの実装とも合わない。問い 22）
  - 見せたパスワードを、フォーカスを失っても戻さない（zed v1.25.3 の `crates/ui_input/src/input_field.rs` 206〜225 行目）（席を外した間に見えたままになる。問い 18）
  - 見せている間のパスワードの欄を、ふつうの Edit にして値を出す（Avalonia 12.1.4 の `TextBoxAutomationPeer`）（見せている間もコピーを止めると決めたのに、a11y の値からパスワードが読める。問い 19）
  - 見せるボタンを Tab で止め、Alt+F8 とポリシーを持たない（Avalonia 12.1.4 の見せるボタンは `Focusable=False` で、WinUI は Alt+F8 とポリシー `CredUI\DisablePasswordReveal` を持つ。問い 20）
  - 情報ボタンでホバーカードか Tooltip を開く（Tooltip はフォーカスで出さないので、キーボードの利用者が読めない。Fluent v9 の `InfoButton` も `openOnHover` を外した `Popover` を開く。問い 21）
  - 検証を、`Field` に値と規則を直接渡す形、または規則を組み合わせる関数だけにする（前者は `Form` の外で 1 つの欄を検証するハンドルが別に要り、後者は「離れた時」と「送った時」の時機を部品が知れない。問い 23）
  - `Field.Required` を印だけにする（Fluent v9 の `required`）、または部品の options の `Required` だけにする（印と誤りがずれると、必須の印があるのに空で通る欄ができる。問い 24）
  - 部品の誤りとアプリの誤りを、アプリが合わせて渡す、または並べて見せる（読めない文字にはアプリの規則に渡す値が無く、合わせる処理をアプリが毎回書く。問い 25）
  - 「いつ見せるか」を欄だけ、または `Form` だけに置く（`Form` だけでは、1 つの欄だけ打つたびに見せる場面（パスワードの強さ）を書けない。問い 26）
  - `Form` の外の `Field` で投げる、または渡された誤りを見せるだけにする（行 B7 の `PromptAsync` は `Form` を使わずに欄に誤りを付ける。Flutter 3.47.8 の `FormField` も `Form` が無くても働く。問い 27）
  - `Reset` で誤りと状態だけを消し値はアプリが戻す、または欄ごとに戻す関数を渡す（Flutter 3.47.8 の `FormState.reset` は `initialValue` に戻す。問い 28）
  - Primitive の `Field` が `Orientation` を持つ（Fluent v9 の横のラベルの幅 33% のような寸法を、見た目の無い Primitive が持つことになる。問い 29）
  - described-by を［補助の文、知らせ］の順にする、または誤りも described-by に入れる（Fluent v9 は知らせを先に置き、XylemUI の Windows の折り込みは error-message を先に読むので、誤りが 2 回読まれる。問い 30）
  - 検索の欄で候補を選んでも送らず、もう 1 回の Enter で送る（WinUI の `AutoSuggestBox` は選んだ候補で `QuerySubmitted` を出す。問い 31）
  - 一覧が開いている時の Tab で候補を入れる（zed のエディタの形。`@` の欄だけでも 3 つとも）（PP1 で `TextOf` は選んだ時だけ書くと決め、Tab は WinUI と同じくフォーカスを進めるだけにする。問い 32）
  - 打てる ComboBox の値を文字だけ、または確定の時の `OnTextSubmitted` だけ（WinUI）にする（Avalonia 12.1.4 は合う項目を `SelectedItem` に書き（`src/Avalonia.Controls/ComboBox.cs` 683〜712 行目）、Flutter 3.47.8 の `DropdownMenu` は文字と `onSelected` を別に持つ。問い 33）
  - 組み込みの `Allow`・`Deny` を正規表現で受ける（Flutter 3.47.8 の `FilteringTextInputFormatter`）、または `MaxLength` だけにする（XylemUI の `src/` は `System.Text.RegularExpressions` を使っておらず、NativeAOT の大きさを測ってから問い直す。問い 34）
  - PageUp・PageDown の量を決まった 10（WinUI）か `Step` と同じ（Fluent v9 の `stepPage = 1`）にする（決まった 10 では、`Step` が 0.1 の時に PageUp で 100 刻み動く。`Step` の 10 倍は、既定の `Step` 1 で WinUI と同じ量である。問い 35）
  - 増減のボタンを既定で出さない（WinUI の既定 `Hidden`）（Avalonia 12.1.4 は既定で出す。問い 36）
  - 端で回る設定を持たない（WinUI の `IsWrapEnabled`（既定 false）がある。Avalonia 12.1.4・Fluent v9・zed v1.25.3 には見当たらない。問い 37）
  - NumberBox の a11y の値を数だけ、またはアプリが渡した時だけにする（0.5 を「0.5」と読ませると画面の「50 %」と食い違う。問い 38）
  - 見せるボタンの名前を「表示」と「非表示」で変える（zed のツールチップ）（APG は、切り替えのボタンの名前を状態で変えないことを "critical" と書く。問い 39）
  - 見せるボタンを、空でなく 1 行で読み取り専用でなければ出す（Avalonia 12.1.4 の Fluent のテーマ）か、いつも出す（席を外した間に、保存されたパスワードを他人が見られる。問い 40）
  - MaskedTextBox の a11y の値に、空きの字を含める（Avalonia 12.1.4）（「03-12__」が下線の字ごとに読まれる。問い 41）
  - 埋まっていないマスクを、印（Avalonia 12.1.4 の `MaskCompleted`）を出すだけにする（NumberBox と行 B12 の「読めない値は Invalid」と揃わない。問い 42）

Decision（行 B9 の Grill の 3 巡目の問い 43〜67、オーナーがすべて推奨のとおりに決定。Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7621615222 ）:
  `@` の欄は打鍵でない動きで一覧を閉じ、語は既定の規則と差し替えの関数で見つける。メンションは `TextEditing` が持って編集でずらす不可分の範囲で、文字のまま飾りの口で色を付ける。1 つの編集は、範囲に広げる、formatter、範囲をずらす、値を書く、の順に通す。`MaxLength` は「最初に作る組み込み」で、formatter の順は欄ごとに決める。チップは 1 回目でフォーカスを移し 2 回目で消し、並びは ListBox で、区切りの字は既定で空。OTP の欄は枠ごとの関数で描き、埋まった枠を上書きし、埋まると `OnComplete` だけを呼ぶ。MaskedTextBox は WinForms の文法の字をすべて写し、空きの字を既定で見せ、打鍵と貼り付けは WinForms の既定の形にする。`Field` の `Layout` には作った要素を `FieldParts` で渡す。Theme.Fluent は Fluent v9 の値を写し、候補の一覧の高さは 374 にする（設計書 §13.1「文字の入力の組」）。

Reason:
  比べた UI フレームワークのうち、文字の中の `@` から一覧を開くのは zed だけで、zed の形（crease、打鍵でない動きで閉じる）に寄せた。`MaxLength` を先に通すと、OTP の欄に貼った「123-456」が「12345」になる。行 B2a で、Theme.Fluent は Fluent v9 の寸法と色を写すと決めている。

Rejected:
  - キャレットが `@` の語の中にある間は開いたままにするか、キャレットの動きでは閉じない（語の中で左へ動くたびに候補が変わるか、別の行へ移っても元の位置に一覧が残る。問い 43）
  - `@` の語の見つけ方を既定の規則だけ、または関数だけにする（空白を挟む語が書けないか、よくある形でもアプリが毎回書く。問い 44）
  - 不可分の範囲をアプリが文字から毎回求めるか、置き字（U+FFFC）で持つ（同じ名前の 2 人を見分ける ID を文字に埋めるか、欄の値と a11y の値に置き字が入る。問い 45）
  - メンションを部品の要素（ピル）に置き換える（zed v1.25.3）（文字の層に fold の仕組みが要り、IME の写しと a11y の値が見た目とずれる。問い 46）
  - 範囲を広げる前に formatter を通すか、範囲の扱いを組み込みの formatter にする（formatter が範囲の一部だけを消す編集を見るか、押したキーが分からない。問い 47）
  - チップを 1 回目ですぐ消す（Flutter の例、zed）か、1 回目で選んで 2 回目で全部消す（CommunityToolkit）（1 打で見ていない値が黙って消える。問い 48）
  - チップの並びを List と子の Button、または Toolbar と Button（Fluent v9 の TagGroup）にする（Tab の止まりが増えるか、値の集まりであることが支援技術に伝わらない。問い 49）
  - 既定で `,`・`;` か空白（CommunityToolkit）で区切るか、区切りをアプリの formatter に任せる（「山田 太郎」が黙って割れるか、formatter が欄の外のチップを書けない。問い 50）
  - OTP の欄を全体を描く 1 つの関数か、飾りの口で描く（1 字ごとに全部の枠を作り直すか、文字の送りと枠の幅を合わせる計算をテーマが持つ。問い 51）
  - 埋まった OTP の欄でふつうの欄の挿入をする（3 字目を直すと後ろがずれる。問い 52）
  - `MaxLength` を先に通すか、切ってから型に合わなければ全体を拒む（input-otp）（「123-456」が「12345」になるか、貼り付けが拒まれる。問い 53）
  - 埋まった OTP の欄で `OnSubmit` を呼ぶか、`AutoSubmit`（Radix）を持つ（XylemUI の `Form` は送る動作を持たない。問い 54）
  - MaskedTextBox の文法から大小の変換と `$` を除く（WinForms と互換でなくなる。問い 55）
  - 空きの字を既定で隠すか、いつも見せる（フォーカスの前に何を打つ欄かが見えないか、隠す設定が無くなる。問い 56）
  - 文字そのものと同じ字の打鍵を拒む（Avalonia 12.1.4）か、Backspace で文字そのものを飛び越えて消す（日付を区切りまで打つ人の `/` が捨てられる。問い 57）
  - 型のある欄への貼り付けを、1 字でも合わなければ拒む（「090-1234-5678」が拒まれる。問い 58）
  - `Layout` に文字とシグナルを渡してテーマが要素を作るか、要素を作る関数を渡す（テーマを書き換えると labelled-by が黙って外れるか、口が 1 段深くなるだけ。問い 59）
  - 候補の一覧の高さを Fluent v9 の `80vh` か Primitive の既定の 200 にする（窓の高さに比べる値を `PopupOptions` が持たない。問い 60）
  - `Field` と文字の欄の値を WinUI か Avalonia から取る（行 B1 で写した Fluent v9 のボタンの寸法と合わない。問い 61・62）
  - 文字の欄の Compact を WinUI の値にするか、変えない（左の余白 2 が Fluent v9 の寸法から外れるか、行 B1 の決まりと合わない。問い 63）
  - 増減のボタンを横に並べる（WinUI・Avalonia）（既定でボタンを出すと、狭い欄で数字が切れる。問い 64）
  - 消すボタンと見せるボタンを WinUI の寸法にする（別の寸法の系が混ざる。問い 65）
  - チップを欄と同じ大きさにする（行が伸びる。問い 66）
  - golden を部品ごとに休みとフォーカスだけにする（誤りの枠と知らせの色が確かめられない。問い 67）

Decision（行 B9 の設計の PR #1212 の問い 1〜16、2026-12-11 にオーナーがすべて推奨のとおりに決定。PR #1212 のコメント https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7622008046 ）:
  `Field` は `Field(label, control, FieldOptions?)` で、公開の `FieldContext` を置く。組み込みの formatter は静的クラス `TextFormatters` に入れ、TextField の `MaxLength` はアプリの `Formatters` の後に通す。検索の欄の消すボタンは、文字が空の間も隠す。NumberBox の `Min`・`Max` は `double?` で、通貨は記号の有無と位置を緩く読み、0 で割った式は「読めない」誤りにし、増減のキーは修飾キーを見ない。パスワードの欄は別の Primitive `PasswordField`。打てる ComboBox の開くボタンは Tab で止まらず Alt+Down と F4 で開く。その場で編集できるラベルは、編集していない間は役 Button。必須の「空」は `null` か長さ 0 の文字。飾りの口は、`Style` と `Ghost` を持つ ref struct の書き手を受ける `TextDecorator`。`Field` の無い部品は Invalid だけを付ける。3 巡目の部品は `MaskedTextBox`・`OtpField`・`MentionField<T>` の別の Primitive にする。実装は 7 つの PR に分ける（設計書 §13.1「文字の入力の組」）。

Reason:
  問い 56 で空きの字を値に入れないと決めたので、飾りの口は値と違う見せる文字を書ける必要がある。`@` の欄は、欄の文字の全体でなく語を絞る点で AutoComplete と振る舞いが違う（問い 43・44）。

Rejected:
  - `Field(label, control, help, error)` の 4 つの位置の引数にする（10 巡目の記録の形）（枠の受けるものが、問い 9・23・24・29 で 7 つに増えた。PR #1212 の問い 1）
  - 組み込みの formatter を Flutter の名前のクラスに分ける（問い 34 の 4 つを 3 つのクラスに分けることになる。PR #1212 の問い 2）
  - 検索の欄の消すボタンを、フォーカスがあれば空でも出す（押しても何も起きないボタンが出る。Avalonia 12.1.4 の Fluent のテーマも `:focus:not(TextBox:empty)` の時だけ出す。PR #1212 の問い 3）
  - NumberBox の `Min`・`Max` を無限大を既定にした `double` にする（WinUI）（APG の Home・End の「最小があれば」を型で書けない。PR #1212 の問い 4）
  - パスワードの欄を `TextFieldOptions.Reveal` で作る（Avalonia 12.1.4）（見せるボタン・Alt+F8・ポリシーの状態はパスワードの欄だけのもの。PR #1212 の問い 5）
  - 打てる ComboBox の開くボタンを Tab で止め、キーを持たない（Select と CalendarDatePicker のキーと揃わない。PR #1212 の問い 6）
  - その場で編集できるラベルを、編集していない間 `ReadOnly` の Edit にする（「編集できない」と読まれ、Enter で編集を始める動きと食い違う。PR #1212 の問い 7）
  - 空白だけの文字も必須の「空」にする（空白だけの値を通す欄がある。PR #1212 の問い 8）
  - TextField の `MaxLength` をアプリの `Formatters` の前に通す（字を落としたり差し込んだりした後の長さで切れない。PR #1212 の問い 9）
  - 通貨の記号を、標準の記号だけ、パターンの位置でだけ受ける（Avalonia 12.1.4 の `NumberStyles.Any` より狭く、§4.11 の緩い読み方と揃わない。PR #1212 の問い 10）
  - 0 で割った式を値なしにする（WinUI）（空の欄の意味と重なり、黙って空になる。PR #1212 の問い 11）
  - 修飾キーがある時の増減のキーを欄の編集のキーにする（Fluent v9 と WinUI と違う。PR #1212 の問い 12）
  - 実装の PR を、1 巡目の案のまま 2・3 巡目の問いを割り振らずに分ける（PR #1212 の問い 13）
  - 飾りの口を、Flutter の `buildTextSpan` のように見せる文字の全体を返す形にするか、空きの字とメンションの色の口を別に持つ（見せる文字と値の位置がずれるか、飾りのたびに口が増える。PR #1212 の問い 14）
  - `Field` の無い部品には Invalid も付けない（Avalonia 12.1.4 の `NumericUpDown` は包む枠が無くても読めない値を誤りにする。PR #1212 の問い 15）
  - `@` の欄を AutoComplete の `Mention` の設定にする（語を絞る振る舞いと `TextEditing` の範囲を AutoComplete に持ち込む。PR #1212 の問い 16）

Decision（行 B9 の Grill の 4 巡目の問い 68〜80、2026-12-11 にオーナーがすべて推奨のとおりに決定。Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624109143 。問いは https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7624079148 ）:
  トークンの欄の値は `Signal<IReadOnlyList<T>>` で、足した順に並べ、同じ項目は足さない。打った文字は `TokenFieldOptions<T>.FromText` を渡した時だけチップにし、`FromText` は try の形の delegate `bool TokenFromText<T>(string text, out T value)` で、`false` ならチップにしない（PR #1212 の問い 17、2026-12-11 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1212#issuecomment-7625149800 ）。一覧が見えている間の Enter は選んでいる候補を、見えていない時の Enter は打った文字を足す。`@` の欄の範囲は、取り消しで `tag` ごと戻し、アプリが文字を書いたらすべて外し、コピーした文字と同じ文字を貼った時だけプロセスの中で戻す。Theme.Fluent のメンションは `colorBrandForegroundLink` の文字で、背景を付けない。OTP の欄の区切りは a11y の木から外し、値は区切りを含まず、残りの字数を説明に入れる。MaskedTextBox は字を捨てるたびに `OnRejected` を呼び、音も読み上げも出さない。Theme.Fluent の `Field` は既定が縦で、並べ方を `Fluent.FieldLayout` で公開する。NumberBox の Compact のボタンは Fluent v9 の Small の高さ 12 にする（設計書 §13.1「文字の入力の組」）。

Reason:
  チップには順があり、値を 1 つのシグナルにすると `FieldValidation<T>` と `Reset` に渡せる。行 PP1 は一覧を開くと先頭の候補を選ぶので、一覧が見えている間の Enter は候補を足すのが見た目と読み上げに合う。範囲の `tag` はアプリが付けた ID で、取り消しやコピーで文字だけが戻ると、アプリが受け取る値が黙って変わる。XylemUI のクリップボードはプレーンテキストしか扱わないので、zed の GPUI の「文字のハッシュが合う時だけ付記を使う」をプロセスの中で行う。OTP の欄は 1 つの Edit のノードなので、区切りを別のノードにすると値の途中にノードを挟む。`FromText` を try の形にしたのは、4 巡目の問いの `Func<string, T?>` を設計の PR でコンパイルしたところ、`T` が値の型の時に `T?` が `T` そのものになり、`s => null` が CS0037 でコンパイルできなかったからである。

Rejected:
  - トークンの欄の値を、足す時と消す時のコールバックだけにする（CommunityToolkit のイベント）か、部品が変える可変のコレクションにする（CommunityToolkit の `ItemsSource`）（前者は `FieldValidation<T>` と `Reset` に渡せず、後者は変わったことがシグナルの道を通らない。問い 68）
  - 打った文字をいつもチップにする（`T` を `string` に限る）か、候補だけにする（前者は ID を持つ型の欄で使えず、後者はタグやメールの宛先の欄が作れない。問い 69）
  - `FromText` を `Func<string, T?>` のまま、値の型の欄ではアプリが `T` を `Nullable<T>` で包むか、`TokenField<T>` に `where T : class` を付ける（前者は値のリストに `null` が入り得、後者は `int` や enum の欄が作れない。PR #1212 の問い 17）
  - 打った文字がどの候補とも一致しなければ、一覧が見えていても打った文字を足す、または一覧に「「…」を足す」の行を部品が置く（前者は一覧で選んでいる行と結果が食い違い、後者は一覧の中身をアプリの `items` でなく部品が足す。問い 70）
  - 取り消しで文字だけを戻し、範囲は戻さない（zed v1.25.3 には外した mention を戻す処理が見つからない）（「@山田」が ID の無いふつうの文字になる。問い 71）
  - アプリが文字を書いた時、同じ位置の文字が同じなら範囲を残すか、差分でずらして残す（同じ名前の別の人の文字を書いた時に前の ID が残る。問い 72）
  - 範囲を運ばずいつもふつうの文字にするか、アプリが範囲を文字に書き出す関数と読む関数を渡す（zed の Markdown のリンク）（前者は同じ欄の中の切り取りと貼り直しで ID が消え、後者は書き出した文字が欄の文字に入り問い 46 と合わない。問い 73）
  - メンションを `colorBrandForeground1` の文字と `colorBrandBackground2` の背景にするか、枠の付いたピルにする（zed）（前者は Fluent v9 に前例が無く選択の色と重なり、後者は行 RT1 で考えると決めている。問い 74）
  - OTP の欄の区切りを役 Separator のノードにする（shadcn/ui）か、値に区切りの字を入れる（前者は 1 つの Edit の値の途中にノードを挟み、後者は欄の文字と a11y の値がずれる。問い 75）
  - OTP の欄の説明にキャレットの位置「6 桁中 3 桁目」を入れる（Radix）か、何も入れない（input-otp）（Radix は 1 字が 1 つの欄だから位置を名前にできる。何も入れないと何桁の欄かが伝わらない。問い 76）
  - 字を捨てた時に部品が polite で読ませるか、知らせない（Avalonia 12.1.4）（前者は 1 打ごとに読み上げが割り込み、後者はアプリが欄の下に知らせを出せない。問い 77）
  - Theme.Fluent の `Field` の既定を横にする（比べた Fluent v9・WinUI・zed のどれとも違い、33% の列が狭い窓で欄を細くする。問い 78）
  - `Field` の寸法を公開の record にするか、何も足さない（前者は知らせの種類ごとのアイコンと色の選び方をアプリが書き直し、後者は 33%・12 px・2 px をアプリが手で写す。問い 79）
  - NumberBox の Compact のボタンを Medium の 16 のままにするか、欄の高さに合わせて伸ばす（WinUI）（前者は 2 つで 32 になり高さ 24 の欄に収まらず、後者は縦に重ねる形で Fluent v9 に無い寸法になる。問い 80）

Decision（行 B9 の実装の 1 つ目（フォームの枠）の問い 1〜8、2026-12-12 にオーナーがすべて推奨のとおりに決定。問い 1〜7 は Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349 、問い 8 は https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625935900 ）:
  `Field` は `control` を関数 `Func<Element>` で受け、`FieldContext` の文脈の内側で部品を作る。`default(Element)` のラベルはラベル無しで、labelled-by を付けない。`Form` の外では、1 行の欄の Enter で先に検証し、結果によらず `OnSubmit` を呼ぶ。「離れた時」に検証した欄は、その後は値が変わるたびに検証し直す。すべての `Field` が `Form` に登録され、部品の誤りがあれば `FormState.Validate()` は `false` を返してその欄にフォーカスを移す。`FieldValidation.Validate()` は、包んだ `Field` に部品の誤りがあれば、規則が通っても `false` を返す。`ReportProblem` は 1 つの `Field` に何度でも呼べ、呼んだ順で最初の `null` でない誤りを見せる。必須の誤りの文言は、英語 "This field is required."、日本語「この項目は必須です。」。ただし、「離れた時」に検証した欄も含め、最後の検証が確かめた値への変化では検証し直さない（2026-12-12、Issue #1280 のコメント 7652058475。設計 §13.1「日付と時刻の組」の「フォーカスが離れた時と Enter の順」）

Reason:
  Context は Scope の動的な文脈なので、組み立て済みの `Element` を受けると、包んだ部品が組み立ての時に `FieldContext.Current` を引けない（`Context.Provide` は `Func<Element>` の本体の内側だけに値を置く）。Flutter の `FormField` は builder で子を作り（`widgets/form.dart` 538・859 行目）、Fluent v9 は Provider の内側で子を描く（`renderField.tsx` 15〜24 行目）。部品の誤り（読めない値）がある欄を `Form` と `Validate()` が通すと、問い 25 の「部品の誤りが勝つ」が送る時に崩れる。必須の文言は欄を名指しせず（名前は labelled-by で読まれる）、Checkbox や Select を包んだ `Field` でも意味が通る形にした。

Rejected:
  - `control` を `Element` のまま受け、部品が木に付いた後で祖先の `Field` を探すか、両方の多重定義を持つ（前者は組み立ての時に引けず関係が 1 フレーム遅れ、後者は同じことに道が 2 つできる。問い 1）
  - ラベルを必須にする（Fluent v9 の `label` は省ける slot、`Field.types.ts` 22 行目。`FieldParts.Label` の `Element?` が意味を持たない。問い 2）
  - `Form` の外で、誤りがあれば `OnSubmit` を呼ばない（Enter の持ち主は `OnSubmit` のまま、問い 12。問い 3）
  - 離れるたびにだけ検証する（Flutter の `onUnfocus`、`widgets/form.dart` 862〜874 行目）（直した値が次に離れるまで誤りのまま見える。問い 4）
  - `Validation` を渡した `Field` だけを `Form` に登録する（読めない値の NumberBox が `Form` を通る。問い 5）
  - `FieldValidation.Validate()` が規則の結果だけを返す（`Form` を使わない行 B7 の `PromptAsync` や行 B12 の欄が、読めない値で通る。問い 6）
  - `ReportProblem` の 2 回目を例外にする（範囲の欄が始まりと終わりの誤りを別々に渡せない。問い 7）
  - 必須の文言を指示の形「値を入力してください。」か、短い「必須」にする（前者は入力でない部品の `Field` に合わず、後者は読み上げで必須の印と区別しにくい。問い 8）

Decision（PR #1231 の問い 3、2026-12-12 にオーナーが決定。PR #1231 のコメント https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7642583397 ）:
  `Field` は error-message の関係を付けたままにし、Invalid だけを切り替える。Core は error-message を、節が Invalid の間だけ AccessKit に渡す（WAI-ARIA 1.2 §6.7: "User agents MUST NOT expose aria-errormessage for an object with an aria-invalid value of false."）。

Reason:
  誤りが出るたびに関係を付け外しすると、行 AX3 の対象の地図が作り直され（誤りの切り替え 5,680 回で 4,260 回）、誤りが出る 1 打ごとに 120 B を割り当て、100 欄の場面で a11y の段が 30〜65 µs 長くなった（`docs/benchmarks/b9-form.md`）。

Rejected:
  - Core が、名指しする関係の無くなった対象の空のリストを、ノードが消えるまで残す（行 AX1 の「何も残さない」形と、そのテストを変える）
  - 今のままにして、数を Q 系の行に分ける（フレームの経路の割り当て 0 の要件に反したまま出す）

Decision（PR #1231 の問い 2、2026-12-12 にオーナーが決定。PR #1231 のコメント https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7627600845 ）:
  設計の「組み立ての時に」から実装で選んだ 5 つの形をそのまま決める。`Attach` と `ReportProblem` は組み立て終えた後に呼ぶと `InvalidOperationException`。`Field` が破棄されると `FieldValidation` は外れ、次の `Field` に渡せる。`FormState.Validate()` の木の順で、根を共有しない欄同士は登録の順。窓が非アクティブになっただけの時と、関係を付けるノードの中でのフォーカスの移動は「離れた時」に数えない。見せるものが無い `Field` は知らせのノードを作らない。

Decision（行 B9 の実装の 2 つ目（編集の通り道）の問い 1〜6、2026-12-12 にオーナーがすべて推奨のとおりに決定。Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646393623 ）:
  問い 71〜73（範囲の取り消しとやり直し、アプリが文字を書いた時、コピーと貼り付け）は、範囲の API を公開する実装の 2 つ目で入れる。キャレットと選択の端は不可分の範囲の内側に止まらず、前へ動けば終わりへ、後ろへ動けば頭へ、押下は近い方の端へ寄る。`Ghost` の文字はその位置のキャレットの後ろに描き、選択の中では選択の色で描くがコピーには入らない。a11y の SetValue は利用者の編集として formatter を通し、元に戻す 1 回分にする。`InsertAtomic` は formatter を通さない。`Leading`・`Trailing` を渡した時だけ、役の無い外の箱に［前の枠、欄、後の枠］を並べる（設計書 §13.1「編集の通り道」）。

Reason:
  範囲の API だけを先に出すと、取り消しで範囲が戻らず、半分の機能になる。zed v1.25.3 も fold の内側の位置を向きに応じて端へ寄せる（`crates/editor/src/display_map/fold_map.rs` 1078〜1095 行目）。MaskedTextBox の空きの字では、打つ位置が空きの字の前にある。Flutter 3.47.8 も a11y の set text を利用者の編集として通す（`rendering/editable.dart` 1409〜1417 行目）。役 Edit は a11y の子を持たない（`AccessibilityTree.HasNoChildren`）ので、枠のボタンを欄の中に置くと読めない。Fluent v9 の Input も root の中に［contentBefore、input、contentAfter］を兄弟に並べる（`react-input/library/src/components/Input/renderInput.tsx` 14〜18 行目）。

Rejected:
  - 問い 71〜73 を設計の分け方のとおり実装の 5 つ目で入れ、2 つ目の間は問い 72 だけを先に入れる（公開した範囲が、取り消しで黙って消える。問い 1）
  - 矢印の移動だけ範囲を飛ばし、押下では範囲の中にもキャレットを置ける（中に置いたキャレットで打つと範囲の一部が変わり、範囲が外れる。問い 2）
  - キャレットを `Ghost` の後ろに描く（MaskedTextBox の空きの字で、打つ位置が空きの字の後ろに見える。問い 3）
  - a11y の SetValue でも、アプリが書いた時と同じく元に戻す履歴を消す（利用者の編集が 1 回の取り消しで戻らない。問い 4）
  - `InsertAtomic` も formatter に通す（formatter が範囲の文字の一部を落とすと、範囲と文字が合わなくなる。問い 5）
  - `Leading`・`Trailing` が無くても、いつも外の箱を作る（今の欄の木と、`Field` に渡る control の形が変わる。問い 6）

Decision（行 B9 の実装の 2 つ目の問い 7〜9、2026-12-12 にオーナーがすべて推奨のとおりに決定。Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646785764 ）:
  `InsertAtomic` は候補の一覧を開く利用者の編集に数えない。入力メソッドの確定を formatter が変えたか拒んだ時は、formatter 全体で入力メソッドに伝え直す。既定の `MinLines = 1`・`MaxLines = null` では行の数の上下限を掛けない（設計書 §13.1「編集の通り道」「内容で伸びる複数行の欄」）。

Reason:
  Flutter 3.47.8 は利用者の入力の道だけで `onChanged` を呼び（`widgets/editable_text.dart` 4764〜4766 行目）、整形した値が入力メソッドの知る値と違えば送り直す（同 4016〜4025 行目）。Avalonia 12.1.4 は `MinLines` が 0 より大きい時だけ高さを計算する（`TextBox.cs` 2729 行目）。

Rejected:
  - `InsertAtomic` を利用者の編集に数える（候補を選んだ直後に一覧が開き直し、`@` の欄が毎回閉じ直す。問い 7）
  - `MaxLength` で切った時だけ伝え直す（`DigitsOnly` などで落とした字が入力メソッドの写しに残る。問い 8）
  - 複数行の欄にはいつも上下限を掛ける（文字の形を作るたびにスタイルのフォントを引き、既定の欄の費用が増える。問い 9）

Decision（行 B9 の実装の 2 つ目の問い 10、2026-12-12 にオーナーが推奨のとおりに決定。Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7647096028 ）:
  組み込みの formatter に正規表現を受ける多重定義は足さない。正規表現を使いたいアプリは、`Allow`・`Deny` の述語の中で `[GeneratedRegex]` の正規表現を呼ぶ。その書き方を `TextFormatters.Allow` の文書に 1 つ載せる（設計書 §13.1「組み込みの formatter」）。

Reason:
  `samples/Todo` を NativeAOT で発行して比べると、文字ごとの述語は +4,608 B、述語の中の `[GeneratedRegex]` は +15,872 B、実行時の `new Regex` は +397,824 B だった（§13.1「測ること」の 4）。数字や英字で絞る主な使い方は、文字ごとの述語で足りる。

Rejected:
  - Flutter 3.47.8 の `FilteringTextInputFormatter` と同じく、`Allow(Regex)`・`Deny(Regex)` を足し、編集の後の文字全体に `allMatches` で掛ける（`services/text_formatter.dart` 269・273・365 行目）。入った文字だけを見る `Allow`・`Deny`（問い 34）と別の、2 つ目の絞り方になり、選択を付け直す処理も別に要る。実行時の `Regex` を渡すと、アプリが気付かずに 393 KB を払う
  - `Allow(Regex)` を足し、入った文字に 1 つずつ掛ける（1 文字ごとに文字列を作って割り当て、複数の文字にまたがるパターンの意味も効かない）

Decision（行 B9 の実装の 2 つ目の問い 11・12、2026-12-12 にオーナーが推奨のとおりに決定。Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7648963621 と https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7649045593 ）:
  「1 つの編集の順」の 5 の文言を事実に合わせ、飾りは値を書いた後、欄が文字の葉を書き直す時に（同じ配送の中で、layout の前に）計算すると書く。欄を作る割り当ての +88 B と、文字の葉 1 つあたりの +8 B（行の上下限）は、このまま許す（`docs/benchmarks/b9-editing.md`）。

Reason:
  文字の葉の書き手は Effect の中で走る（`src/XylemUI.Core/Elements/Elements.cs` 137〜160 行目）。増える大きさは欄を作る時だけのもので、1 打の割り当てと時間は main と同じだった。

Rejected:
  - 飾りを layout が文字を求めた時に計算する（文字の葉の仕組み（§2.13）を変える。問い 11）
  - `TextEditor` の参照 4 つを、設定された時だけ作る 1 つの物にまとめる（編集のたびに参照を 1 つ多くたどり、減るのは 24 B。問い 12）
  - 行の上下限を `UiTree` の横の表に置く（すべての葉が layout のたびに表を引く。問い 12）

Decision（行 B9 の実装の 3 つ目の問い 1〜5、2026-12-19 にオーナーがすべて推奨のとおりに決定。Issue #1151 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7845529503 ）:
  `PasswordFieldOptions` は `Placeholder`・`OnSubmit`・`MaxLength` と見せるボタンの見た目の口 `RevealButton`（`Func<Element, Element>?`）を持つ（問い 1）。NumberBox の誤りの文は、読めない時が「Enter a number.」（「数値を入力してください。」）、範囲の外が `dateOutOfRangeError` と同じ並びの 3 つの文（両端、最小だけ、最大だけ）である（問い 2）。既定の書式の小数の桁は `Step` の桁で、読んだ値と動かした値をその桁に丸める（問い 3）。値が無く文字も読めない時の増減は `Min ?? 0` から動かす（問い 4）。`Wrap` で回らない時、端のボタンを Disabled にする（問い 5）。

Reason:
  Fluent v9 の SpinButton は step から precision を求めて確定と増減で丸め（`useSpinButton.tsx` 83〜85・249・255〜256 行目）、null から `min ?? 0` で始め（126〜131 行目）、端でボタンを無効にする（312〜336 行目）。WinUI も端で無効にする（`NumberBox.cpp` 680〜708 行目）。丸めないと 0.1 を足し続けた浮動小数の誤差が値に残り、既定の書式が見せる値と食い違う。`PasswordFieldOptions` を `SearchFieldOptions` と同じ形にすると、アプリが `Password` や `Trailing` を上書きして部品を壊せない。日付の「Invalid format.」は形式の誤りで、数の欄の誤りと意味が違う。

Rejected:
  - `TextFieldOptions` をそのまま渡し、`RevealButton` だけを足す（Avalonia・Flutter の形。問い 1）
  - 読めない時に Flutter の `invalidDateFormatLabel` を使い回す（問い 2）
  - 小数の最小だけを `Step` の桁にし、値を丸めない（WinUI の既定の formatter、`NumberBox.cpp` 105〜113 行目。問い 3）
  - 値が無い時の増減で何もしない（WinUI の `StepValue`、`NumberBox.cpp` 599〜606 行目。問い 4）
  - 端でもボタンを使えるままにする（問い 5）

Decision（Issue #1776、2026-12-23 にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/issues/1776 の本文とコメント 8014855673・8014856530・8015168936）:
  AutoComplete で合う候補が 0 件の時は、一覧を隠さず、選べない「一致する検索結果はありません」の行を出し、Polite で 1 回読む。アプリが候補を読み込んでいる間は、0.4 秒待ってから「読み込み中」の行を出し、読み込みが終わるまで「見つかりません」を出さない。2 つの行は候補の行と同じ形で、Fluent v9 の選べない Option の見た目にする（設計書 §13.1「検索の欄・AutoComplete・打てる ComboBox」）。

Reason:
  何も出さないと、打った文字に合う候補が無いのか、一覧がまだ開いていないのかを、見ても聞いても区別できない。Fluent v9 の Combobox は `useComboboxFilter` で選べない Option を出し、MUI の Autocomplete も `noOptionsText` を出す。読み込み中に「見つかりません」を出すと、誤った知らせになる。

Rejected:
  - 0 件の時は一覧の中身を隠し、何も出さない（行 PP1 の「0 件の時」のまま。WinUI の AutoSuggestBox と Ant Design の AutoComplete の既定）（上の Reason のとおり、区別できない）
  - 「見つかりません」を、TreeSelect と PropertyGrid の一覧の外の文と同じ見た目にする（AutoComplete では、行は候補の一覧の中にあり、Fluent v9 の Combobox も候補の行の形で出す。Issue #1776 のコメント 8014856530）
  - 「読み込み中」の行をすぐ出す（Fluent v9 の Spinner の `delay` の既定の 0）（短い読み込みで行がちらつく。Issue #1776 のコメント 8015168936）
  - 「読み込み中」の行に、出てからの最短の時間を付ける（届いた候補を見せるのを遅らせる。MUI の Autocomplete と Fluent v9 の Spinner も持たない）
  - 行が出ている間は、選べる候補が無いので旗 `candidates` を下ろす（Esc が見えている一覧を閉じずに、奥のダイアログの取り消しへ届く。PR #1861 のレビューの B1）
  - 2 つの行の文字を、Fluent v9 の選べない Option と同じ `colorNeutralForegroundDisabled` にする（地との比がライトで 1.88:1、ダークで 2.18:1 で、知らせの文字が読めない。PR #1861 のコメント 8017207972）

---

## 日付と時刻の部品（行 B12）

Decision（Grill の 13 巡目、Issue #931）:
  値の型は、日付が `DateOnly`、時刻が `TimeOnly`、日付と時刻の欄が `Kind` の `Unspecified` な `DateTime`（壁時計の時刻）、範囲が `DateRange`（両端を含む）である。月の格子は常に 6 週を出す。Calendar は月・年・10 年の 3 つの表示と、1 日・範囲・飛び飛びの複数の日・なしの選択のモードを持つ。格子の矢印はフォーカスだけを動かし、a11y は役 Grid・GridCell・ColumnHeader で出す（週の行の役 Row は、下の Issue #1459 の決定で外した）。DatePicker と TimePicker はポップアップの中の回る列にし、書式は行 LC2 のスケルトンで書く。打った日付は Enter とフォーカスが離れた時に解析し、解けない日・範囲の外の日・使えない日を Invalid にする。

Decision（行 B12 の Grill の 1 巡目、Issue #1002）:
  Calendar は選択のモードごとの関数の組（`Calendar(Signal<DateOnly?>)`・`Calendar(Signal<DateRange?>)`・`Calendar(Signal<IReadOnlySet<DateOnly>>)`・`Calendar()`）にする。CalendarDatePicker を開くと格子にフォーカスを移し、Esc で欄に戻す。最小と最大の既定は今日の ±100 年で、使えない日は述語で受ける。誤りは 4 つの種類の列挙で出し、範囲の外の文は読んだ日を 4 桁の年で入れる。暦はグレゴリオ暦だけにする（設計書 §13.1「日付と時刻の組」）。

Decision（行 B12 の設計の PR #1003 の問い 0〜32、2026-12-05 にオーナーがすべて推奨のとおりに決定。Issue #1002 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7430349762 ）:
  回る列は年と午前午後を回さず、月・日・時・分・秒を回す。実装の PR は、Calendar、CalendarDatePicker、区切られた欄（`DateTimeField`・`DateTimeRangeField`）、回る列と DatePicker・TimePicker の順にし、Calendar の PR は行 B1 の実装の 1 つ目（`.TabStop(bool)` と `.FocusableWhenDisabled()`）の後に入れる。`Min`・`Max` は `DateOnly?` で、`null` を今日の ±100 年とする。`DateRange` は Primitives のふつうの `readonly struct` にする。年と 10 年の表示は 4 列 3 段にする。CalendarDatePicker の欄は打てる形を既定にする。誤りは `EndBeforeStart` を足した 5 つの種類で、範囲の外の文は `DateFormatter.WithMinimumYearDigits(4)` の書式で書いた 3 つの文字を差し込む。`DateFormatter` に `TryParse(ReadOnlySpan<char>, out TimeOnly)` を足す。回る列は役 ListBox、ポップアップは `Modal` の無い Dialog にする。`DateTimeField` の範囲は日付だけで、ポップアップを開かない（設計書 §13.1「日付と時刻の組」。ポップアップは行 B12a で改めた。下の「日付と時刻の欄のカレンダーのボタン（行 B12a）」）。

Reason:
  時間帯を持たない型なら、日付の部品に夏時間の曖昧さが入らない。行と列の位置は、格子の役でしか支援技術に伝わらない。XylemUI のアプリは `InvariantGlobalization` で動かせる（設計書 §0.1）。

Rejected:
  - 部品ごとに値の型を変える（Avalonia 12.1.4 は、`Calendar` が `DateTime?`（`src/Avalonia.Controls/Calendar/Calendar.cs` 531〜532 行目）、`DatePicker` が `DateTimeOffset?`（`DateTimePickers/DatePicker.cs` 96〜97 行目）、`TimePicker` が `TimeSpan?`（`DateTimePickers/TimePicker.cs` 76〜77 行目））（同じ日付を部品から部品へ渡すたびに型を変えることになり、`DateTimeOffset` は時間帯の差を持ち込む。Grill の 13 巡目、Issue #931）
  - 月の格子の週の数を月ごとに変える（Flutter 3.47.8 は月の日だけを並べ、1 日より前は空の箱にし（`packages/flutter/lib/src/material/calendar_date_picker.dart` 1134〜1137 行目）、高さだけを 6 週分に取る（39 行目の `_maxDayPickerRowCount`））（月の外の日を見せられず、格子の行の数が月ごとに変わる。Avalonia 12.1.4 は、曜日の見出しと 6 週の 7 行を常に持つ（`Calendar.cs` 231〜232 行目）。同じ Grill）
  - 日と年の 2 つの表示にする（Flutter 3.47.8 の `DatePickerMode` は `day` と `year` だけで（`packages/flutter/lib/src/material/date.dart` 432〜438 行目）、年を選ぶと日の表示に戻る（`calendar_date_picker.dart` 296〜318 行目））（月を選ぶ表示が無く、遠い月へは、年を選んだ後に 1 か月ずつ動くことになる。Avalonia 12.1.4 の `CalendarMode` は月・年・10 年の 3 つである（`Calendar.cs` 23〜42 行目）。同じ Grill）
  - 格子を、選べるボタンの一覧として a11y に出す（Avalonia 12.1.4 は日のボタンを `ButtonAutomationPeer` にし（`src/Avalonia.Controls/Automation/Peers/CalendarDayButtonAutomationPeer.cs` 9 行目）、Flutter 3.47.8 は日ごとに `button` と `selected` の意味の節を作る（`calendar_date_picker.dart` 1288〜1302 行目））（行と列の位置を伝えないので、読み上げで何曜日の列か、何週目かが分からない。同じ Grill）
  - 列の書式を .NET の書式の文字列で受ける（Avalonia 12.1.4 の `DayFormat` は既定が `"%d"`（`DatePicker.cs` 33〜34 行目））（`InvariantGlobalization` の下では、書式は不変のカルチャになり、ロケールの月の名前や数字を出せない。行 LC2 のスケルトンで書く。同じ Grill）
  - 範囲の外の日や使えない日を、打った後に範囲の中へ丸める（打った値と違う日が黙って入り、利用者が誤りに気づかない。Flutter 3.47.8 の `InputDatePickerFormField` も、範囲の外の日を誤りの文で知らせる（`packages/flutter/lib/src/material/input_date_picker_form_field.dart` 219〜234 行目）。同じ Grill）
  - Calendar を 1 つの関数にし、選択のモードの列挙と選択の集まりを渡す（Avalonia 12.1.4 の `SelectionMode`（`src/Avalonia.Controls/Calendar/Calendar.cs` 438 行目）と `SelectedDates`（658 行目）、WinUI の CalendarView の `SelectionMode` と `SelectedDates`）（値の型がモードで決まらず、1 日のモードのアプリも集まりを読み書きすることになる。モードと値の型が食い違う組（範囲のモードに 3 つの飛び飛びの日）も書けてしまう。モードごとの関数なら、Select・Slider と同じく型の付いた両方向のシグナルになる。行 B12 の Grill の 1 巡目、Issue #1002）
  - CalendarDatePicker を開いた時に、フォーカスを欄に残して矢印で格子を動かす（Fluent UI React v9 の DatePicker の `disableAutoFocus` の既定 true）（フォーカスを欄に残すポップアップ（行 PP1）が要り、格子の Grid・GridCell の役にフォーカスが無いので、読み上げで今の日が伝わらない。APG の Date Picker Dialog の例も、Avalonia 12.1.4 も、開くと格子にフォーカスを移す（`src/Avalonia.Controls/CalendarDatePicker/CalendarDatePicker.cs` 693〜696 行目）。同じ Grill）
  - 最小と最大の日に既定を持たない（Avalonia 12.1.4 の `DisplayDateStart`・`DisplayDateEnd`（`src/Avalonia.Controls/Calendar/Calendar.cs` 837・944 行目の `DateTime?`）と Fluent UI React v9 の `minDate`・`maxDate` は、置かなければ範囲が無い）（`y` が 1 つのロケールで打った `11/14/26` が 26 年として通り、Grill の 13 巡目の「範囲の外として伝える」が効かない。WinUI の CalendarView の `MinDate`・`MaxDate` の既定は今日の ±100 年である。同じ Grill）
  - 範囲の外の誤りの文を、読んだ日を入れない固定の文にする（Flutter 3.47.8 の `dateOutOfRangeLabel`「Out of range.」、Fluent UI React v9 の `out-of-bounds` の既定の文「Date is out of bounds」）（`y` が 1 つの読み方では、打った `26` が 26 年に読まれたことを、年を見せないと利用者が知れない（設計書 §4.11「年の読み方」、PR #884 のレビュー）。同じ Grill）
  - 暦を差し替える口（Flutter 3.47.8 の `CalendarDelegate`）を持つ（本体は `GregorianCalendarDelegate` だけで、ほかの暦は説明に挙げるだけである。行 LC2 の書式の表も解析もグレゴリオ暦だけなので、口だけを置くと出す機能が半分になる（`scope.mdc`）。和暦や仏暦が要件になれば、ロードマップの行として立てる。同じ Grill）
  - 回る列の午前午後の列を回す（1 巡目の「年のほかはループ」のまま）（2 つの行しか無い列を回すと、上と下に同じ 2 つの名前が繰り返して並び、列を見ても端が分からない。Avalonia 12.1.4 のテーマ（`src/Avalonia.Themes.Fluent/Controls/TimePicker.xaml` 257 行目の `ShouldLoop="False"`）も WinUI 3（microsoft/microsoft-ui-xaml `63a885f` の `dxaml/phone/lib/TimePickerFlyoutPresenter_Partial.cpp` 310 行目）も回さない。設計の PR #1003 の問い 0、2026-12-05 にオーナーが決定、Issue #1002）
  - 実装の PR を 1 巡目の順（3 つ目に回る列と DatePicker・TimePicker、4 つ目に区切られた欄）で出す（TimePicker は区切られた欄で打てる部品なので、3 つ目の TimePicker が打てないまま出る（`scope.mdc` の「出す機能が半分」）。同じ PR の問い 1）
  - 時刻だけの区切られた欄を、公開の `TimeField`（Qt の `QTimeEdit` に当たる）として 3 つ目の PR で出す（ポップアップの要らないアプリが使える利点はあるが、1 巡目の「TimePicker は打てる区切られた欄で、回る列も開く」と同じ欄を、もう 1 つの公開の部品として持つことになる。同じ問い 1）
  - `Min`・`Max` を `DateOnly` にし、`default(DateOnly)` を未設定と読む（1 年 1 月 1 日を本当の最小にしたいアプリが書けない。同じ PR の問い 2）
  - `Min`・`Max` を必須の引数にする（Flutter 3.47.8 の `showDatePicker` の `required` の `firstDate`・`lastDate`、`packages/flutter/lib/src/material/date_picker.dart` 199〜200 行目）（既定を持たないことになり、1 巡目の「既定は今日の ±100 年」と合わない。同じ問い 2）
  - `DateRange` を行 TH2 の形 A の `readonly record struct`（`Start`・`End` は get だけ）にする（等しさをコンパイラが作る利点はあるが、使わない `PrintMembers` を作り、NativeAOT がそれを落とすのは §0.1「record の文字」の形の `ToString` を書いた時だけである。ふつうの struct は初めから持たない。設計書 §13.1「日付と時刻の組」の「値の型」。同じ PR の問い 3）
  - 年と 10 年の表示を 4×4 にする（WinUI 3 の CalendarView の既定。手引き「Calendar view」は "By default, the year and decade views show in a 4x4 grid." と書く）（12 か月と、10 年に前後の 1 年を足した 12 年が、ちょうど 4 列 3 段に入る。Avalonia 12.1.4 も 4 列 3 段（`src/Avalonia.Controls/Calendar/Calendar.cs` 233〜234 行目）。同じ PR の問い 5）
  - CalendarDatePicker を、打てない欄を既定にする（WinUI 3 の CalendarDatePicker は打てず、Fluent UI React v9 の `allowTextInput` の既定は false（microsoft/fluentui `1f59fc2` の `packages/react-components/react-datepicker-compat/library/src/components/DatePicker/useDatePicker.tsx` 108 行目））（Grill の 13 巡目が欄の文字を解析すると決めたので、既定は打てる形にし、`AllowTextInput = false` も持つ。同じ PR の問い 11）
  - 4 桁の年の文のために、スケルトン `"yyyyMd"` を受ける（Flutter の 41 個の外になり、行 LC3 の差し込みが受ける名前と、表の生成器の規則が変わる。同じ PR の問い 23）
  - 4 桁の年の文のために、部品が年だけを別の文字で書く（日付の中の年の位置と区切りが、ロケールのパターンと合わない。同じ問い 23）
  - CalendarDatePicker のポップアップの中で Tab を回す（WAI-ARIA APG の「Date Picker Dialog」）（APG はダイアログをモーダルにするが、XylemUI のポップアップは §7.3 のモーダルでないポップアップで、後ろも使えるので、最後の後の Tab でポップアップを出て閉じる。同じ PR の問い 25）
  - ポップアップの根（この時は役 Dialog。Issue #2408 で Group にした）に `Modal` を付ける（APG）（フォーカスを後ろの窓へ移せば後ろの部品も使えるので、Modal と書くと支援技術に後ろが使えないと伝えることになる。外の押下はポップアップを閉じるだけで後ろには届かない（`ConsumeOutsidePress`。行 B12 の実装の 2 つ目の問い 5）。同じ PR の問い 26）
  - 回る列を役 SpinButton にする（SpinButton は UIA の RangeValue（数の値）を持つ役で、月の名前の列の値が数として出る。ListBox なら行の名前（「11 月」）がそのまま読まれ、Select の一覧と同じ役になる。同じ問い 26）
  - TimePicker の欄で、貼り付けと a11y の SetValue を受けない（欄全体の文字を受ける道が `DateTimeField` と TimePicker で違うことになる。`DateFormatter` に `TryParse(ReadOnlySpan<char>, out TimeOnly)` を足す。同じ PR の問い 28）
  - `DateTimeField` の範囲を `DateTime?` にする（Qt 6.10.3 の `QDateTimeEdit::minimumDateTime` と Windows Forms の `DateTimePicker.MinDate` は日時の範囲を持つ）（範囲の外の誤りは、`y` が 1 つの読み方で年を読み違えたことを伝えるためのもので、日付で足りる。日時にすると `DateInputProblem` に読めた日時の欄が要る。時刻の範囲（営業時間など）は、アプリの検証として行 B9 のフォームの枠の誤りで出す。同じ PR の問い 31）
  - `DateTimeField` がカレンダーのポップアップを開く（Windows Forms の `DateTimePicker` は下向きの矢印でカレンダーを開き、Qt の `QDateTimeEdit` も `calendarPopup` で開ける）（カレンダーと時刻の列で選ばせたいアプリは、CalendarDatePicker と TimePicker を並べる。同じ PR の問い 19）
  - `DisplayMonth` に `Min`・`Max` の外の月を書いたら `ArgumentOutOfRangeException` にする（アプリの誤りはすぐ分かるが、シグナルの書き手に範囲を知らせる必要があり、範囲を変えた時に前の値が外へ出る。近い方の端の月を見せる形にした。2026-12-05、Issue #1002 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7430503235 ）
  - 格子の箱に Tab を止め、入ったら中のセルにフォーカスを渡す（印を移さずに済むが、Core にフォーカスを子へ渡す口が要る。行 B1 の `.TabStop(bool)` で、セルの 1 つに印を持たせる形にした。同じコメント）
  - CalendarDatePicker と区切られた欄のテーマを、行 B9 の Fluent の Input と Field より先に入れ、欄の枠をピッカー用に自前で書く（Fluent v9 の DatePicker の根は Input で、fluentui 1f59fc2 の `react-datepicker-compat/library/src/components/DatePicker/useDatePicker.tsx` 411・485 行目）（Input の同じ値を 2 か所に持つことになり、見た目がずれうる。`Field` の誤りの文の見た目も golden に入らない。行 B9 とつなぐ PR の問い 1、2026-12-12、Issue #1002 のコメント 7647650741）
  - 使えない日の誤りに、Flutter の `dateOutOfRangeLabel`（"Out of range."）を使う（Flutter 3.47.8 の `input_date_picker_form_field.dart` 233〜234 行目）（範囲の中の日に「範囲外」と出て、利用者が理由を取り違える。同じ PR の問い 3）
  - 空の誤りに、日付の欄の自前の文を足す（同じ `Field` の中で、部品の必須とアプリの検証の必須の文が違って見える。行 B9 の `fieldRequiredError` を使う。同じ PR の問い 2）
  - 範囲の 2 つの欄のうち、始まりの欄を `Field` に `Attach` する（終わりの欄にラベルも誤りの文も付かず、終わりの欄の `EndBeforeStart` の文が始まりの欄に読まれる。2 つを包む Group を `Attach` する。同じ PR の問い 4）
  - 日付の欄の Enter で、欄を読む前に `Field` の検証を走らせる（文字の欄と同じ順）（規則が今打った値でなく前の値を見る。同じ PR の問い 5）
  - 時刻だけの欄の読めない文を、Flutter の `invalidTimeLabel`（"Enter a valid time"、`material_en.arb` 382 行目）にする（設計の 5 つの文から外れる。「形式が無効です。」は時刻にも当たる。同じ PR の問い 6）
  - フォーカスが離れた時、`Field` の検証（`ValidationTiming.OnBlur`）を部品の読みより先に走らせたままにし、その順を決定として書く（1 回のフォーカスの移りで規則が 2 回呼ばれ、1 回目は読む前の古い値を見る。古い値の誤りの文が一時的に付き、読み上げられうる。読みを先にし、検証を 1 回にした。2026-12-12、Issue #1280 のコメント 7651941143）
  - 読みを先にした後、同じ値での 2 回目の検証（バッチの終わりの値の変化の Effect）を残す（規則が同じ値で 2 回呼ばれ、非同期や重い規則で無駄になる。`FieldValidation<T>` が最後に確かめた値と比べる形にした。同じ Issue のコメント 7652058475）
  - 範囲で始まりだけを打って開いた時、開く時は欄の誤りを書かず、打った始まりも値に入れない（開くことは確定ではないので規則は単純だが、打った始まりがカレンダーに出ず、格子で選び直すことになる。2026-12-13 にオーナーが (a) の「始まりだけ取って待つ」に決めた、[Issue #1002 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7667212471)）
  - 範囲で始まりだけを打って開いた時、今までどおり両方を読み、空の終わりの欄を Invalid にしたまま開いて、そう設計に書く（誤りでない途中の入力に、支援技術が Invalid を読む。Flutter 3.47.8 の `showDateRangePicker` は打つ形からカレンダーへ替える時に検証しない、`material/date_picker.dart` 1558〜1582 行目。同じ決定）
  - カレンダーで始まりの日を押して終わりを待つ間も、終わりの欄に始まりの日を出す（始まりだけを打って開いた道と見え方が違い、Flutter 3.47.8 は始まりを押すと終わりを null にする、`material/date_picker.dart` 2087〜2100 行目。2026-12-13 にオーナーが「待つ間は空、閉じたら書く」に決めた、[Issue #1002 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7668805612)）
  - 終わりを待つ間も、Esc で閉じた後も、終わりの欄を空にする（値は `DateRange(d, d)` なのに欄が空になり、次にフォーカスが出た時の読みで終わりの欄が Invalid になる。同じ決定）
  - Fluent の Calendar で、選んだ日を押した時に押した見た目（`colorBrandBackgroundInvertedPressed`）を出す（選んだ日の押下も働くので受けたことは見えるが、Fluent v9 は選んだ日の `:hover`・hover の印・pressed の印を `colorBrandBackgroundInvertedSelected` のままにする、fluentui `1f59fc2` の `useCalendarDayGridStyles.styles.ts` 119〜126 行目。2026-12-13 にオーナーが (a) の「Fluent v9 に合わせる」に決めた、[PR #1359 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1359#issuecomment-7669518637)）

Decision（Issue #1459 の問い 1。オーナーが推奨の (a) を選んだ。https://github.com/YUKIKEDA/XylemUI/issues/1459#issuecomment-7870379305 ）:
  月・年・10 年の 3 つの格子で、行を a11y の木に出さない（役 None）。見出しとセルは格子の直下に並ぶ（設計書 §13.1「Calendar」の a11y）。

Reason:
  名前の無い役 Row は UIA の名前の無い DataItem になり、NVDA が週を移るたびに読んだ。WinUI 3f2cbed9・Flutter 3.47.8・Avalonia 12.1.4 のカレンダーはどれも行の節を持たない。同梱の AccessKit には Grid・GridItem・Table のパターンが無く、行を外しても UIA に出ている位置の情報は減らない。

Rejected:
  - 週の行に名前（週の番号や「n 週目」）を付けて Row のまま出す（比べ先に例が無く、週を移るたびに日の前に行の名前が読まれる。同じ決定の案 (b)）

Decision（行 B12 のテーマの PR の問い 1〜4、2026-12-21、オーナーがすべて推奨のとおりに決定。Issue #1002 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7909368822 ）:
  テーマを 2 つの PR に分け、1 つ目は CalendarDatePicker と区切られた欄と `SelectedItem` を除いた `PickerStyle`、2 つ目は DatePicker と TimePicker と `SelectedItem` にする。範囲の 2 つの欄は、欄ごとに Fluent の Input の箱を描き、間を 8 にする。CalendarDatePicker のポップアップは Fluent v9 の popupSurface で、中の Calendar は根の枠と背景を持たない。区切られた欄のフォーカスのある区切りは OS の文字の選択の色、空の区切りは placeholder の `colorNeutralForeground4` にする（設計書 §13.1「テーマの PR で決めた細部」）。

Reason:
  `SelectedItem` は回る列でしか使わないので、1 つ目の PR に入れると何もしない値になる。Flutter 3.47.8 の範囲の入力は、2 つの欄をそれぞれの枠で 8 離して並べる。Fluent v9 の Calendar の根は枠も背景も持たず、DatePicker の popupSurface が面になる。区切られた欄は Fluent v9 にも WinUI にも無いので、Fluent の `TextField` の選んだ文字と同じ色にそろえる。

Rejected:
  - 1 つの PR に DatePicker と TimePicker のテーマも入れる（設計書の元の文のとおりだが、PR が大きくなる。同じ問いの B）
  - 範囲の 2 つの欄と字形を、1 つの Input の箱に入れる（欄の間が区切りの字だけになり、読んだ上流にこの形のものが無い。問い 2 の B）
  - Fluent の Calendar の根を WinUI の形のまま枠と背景ごと使い、ポップアップは影だけを足す（WinUI の CalendarDatePicker の Flyout の形。色を Fluent v9 から取る決まりと合わず、枠が二重の見え方になる。問い 3 の B）
  - フォーカスのある区切りをブランドの色（`colorBrandBackground` と `colorNeutralForegroundOnBrand`）にする（Fluent の `TextField` の選択の色と違って見える。問い 4 の B）
  - 区切りに背景を付けず、フォーカスの輪だけにする（キーで動かしている区切りが、ポインタで入った時に見えない。問い 4 の C）

Decision（行 B12 のテーマの 2 つ目の PR の問い 1〜5、2026-12-22、オーナーがすべて推奨のとおりに決定。Issue #1002 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7932394085）:
  DatePicker の欄は Fluent の Input の outline の箱で、日・月・年を WinUI の 78*・132*・78* で分けて線で区切る。開いた列は 9 行の 40 で、すべての列にまたがる `colorBrandBackground` の帯を真ん中の行の後ろに置く。確定と取り消しは字形だけのボタンで、面は CalendarDatePicker と同じ Fluent の popupSurface で、幅は欄の幅である。

Reason:
  Fluent v9 には回る列の部品が無く、WinUI と Avalonia の Fluent テーマが同じ形と寸法を持つ（WinUI 3f2cbed9 の `DatePicker_themeresources.xaml` 238〜306 行目、`generic.xaml` 5931〜5949 行目）。TimePicker の欄は区切られた欄で Input の箱なので、DatePicker の欄も同じ箱にすると揃う。行の数は奇数でないと真ん中の行が無いので、WinUI の 8.9 行に近い 9 にし、面は WinUI の上限 398 より 5 高い 403 になる。

Rejected:
  - DatePicker の欄を WinUI のボタンの形（Fluent の Button の secondary）にする（TimePicker の欄と見た目が分かれる。同じ決定の問い 1）
  - DatePicker の欄を Fluent の Dropdown の形にし、下向きの山形を足す（WinUI にも Avalonia にも字形が無い。同じ決定の問い 1）
  - 列ごとに選ばれた行に背景を付ける（帯が列の間で切れ、回すと背景が行から行へ飛ぶ。同じ決定の問い 2）
  - WinUI の 398 に合わせて端の行を切る形と、7 行（280）のままの形（同じ決定の問い 3）
  - 確定と取り消しを文字の Fluent のボタンにする（同じ決定の問い 4）
  - WinUI の acrylic と角 8（`OverlayCornerRadius`）の面（CalendarDatePicker の面と分かれる。同じ決定の問い 5）

Decision（ハイコントラストの今日の日。2026-12-23、オーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1605#issuecomment-7973367777 ）:
  ハイコントラストのカレンダーでは、今日の日の円を `WindowText` で塗り、数字を `Window` にする（設計書 §13.1「日付と時刻の組」）。

Reason:
  Fluent v9 の今日の印と同じ見た目である（`useCalendarDayGridStyles.styles.ts` の `useDayTodayMarkerStyles`）。

Rejected:
  - 今日の日を線の円で囲む（同じ決定の選択肢。Fluent v9 の見た目と違う）

Decision（PR #1544 の直し方。オーナーが推奨の案 A を選んだ。https://github.com/YUKIKEDA/XylemUI/pull/1544#issuecomment-7912458058 ）:
  区切られた欄の区切りの間の文字は、葉に置く時だけ空白（U+0020）を U+00A0 に替える。Core の §4.1「折り返し」（行末の空白は幅に入れずぶら下げる）は変えない（設計書 §13.1「区切られた欄」の「形」）。

Reason:
  区切りの間の文字はそれぞれ 1 つの葉なので、終わりの空白はその葉の行末になり、幅に入らなかった（en の `, ` が `,` に、fr の日付と時刻の間の空白だけの葉が幅 0 に。Issue #1538）。U+00A0 は UAX #14 の GL で、ぶら下がらない。

Rejected:
  - 案 B: Core で、1 行の葉の行末の空白を幅に数える（Avalonia 12 の `TextBlock.MeasureOverride` が `WidthIncludingTrailingWhitespace` を返すのと同じ形、`src/Avalonia.Controls/TextBlock.cs` 855 行目）（§4.1 を変えることになり、ほかのすべての文字の葉の幅にも影響する。同じ決定）

Decision（行 B14。a11y の木に載せる行は、2026-12-23 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1662 。`Item` の行の使い回し、列の幅、押している間に項目が替わった時の 3 点は、同じ日にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1713#issuecomment-7987552455 。前後の行の数も、同じ日にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1713#issuecomment-7995414292 。使い回す列の範囲と跳んだ後の行は、内部の選択で、オーナーに聞いた決定ではない）:
  DatePicker と TimePicker の回る列は、見える行と前後の 1 行ずつだけを作り、項目の Signal を書き直して使い回す。a11y の木に載せるのは、作った行だけにし、項目の数と 1 周の中の位置は今と同じに出す。`Item` が作った行も使い回す。列の幅は回しても変えない。押している間に行の項目が替わったら、何も選ばない（設計書 §3.4「行を使い回す列」）。

Reason:
  DatePicker を開くフレームの約 3 ms と約 1 MB の大半は、見えない行を作って並べる分である（`docs/benchmarks/b12-pickers.md`）。ほかの長い一覧（`VirtualFor`）も、見えている行だけを木に載せ、数と位置を伝える（§3.4.2）。

Rejected:
  - 2026-12-12 の決定 P1 のまま、列のすべての行を並べて木に残す（年の列だけで 201 行を作る）
  - 見える行だけを作り、見えない行も木に載せる（WinUI の形。3f2cbed9 の `LoopingSelectorAutomationPeer_Partial.cpp` 135〜180 行目。見えない行も支援技術から直接探せるが、201 行ぶんの情報を作る。Issue #1662 の選択肢）
  - 範囲の外の行を、作ったまま layout と a11y の木から外す（1 歩が 16 µs から 66 µs に延び、木ありで 1,024 B を割り当て、開く時間も縮まなかった。P1 の時の測定）
  - 範囲を出た行を捨てて作り直す（1 歩に、木ありで 3,312 B。スパイク S2）
  - WinUI のように、見える長さの半分ずつを前後に持つ（作る行が約 2 倍になる。位置が動いたフレームの中で行を書き直すので、先に作っておく必要が無い）
  - アプリの `VirtualOptions.Loop` の一覧でも行を使い回す（アプリの行が中に持つ状態が、別の項目に残る）
  - 輪の長さを項目の数の倍数にそろえる（31 日の列では 31 行を作ることになる）
  - `Item` の行を項目ごとに作る（Flutter の形。`Item` の中の状態は項目に付いたままになるが、回すたびに行を作る。同じ決定の選択肢）
  - 押している間に項目が替わった時、離した時の項目を選ぶ（WinUI の `OnItemTapped` は、離した時に行が持つ番号へ動く。押したのと違う項目が選ばれる。同じ決定の選択肢）
  - 列の幅を、見えている行に合わせて変える（回すたびに列と隣の列が動く。同じ決定の選択肢）
  - 列の幅を、見た行の中で一番広いものまで広げるだけにする（初めて広い文字が出た時に、列が動く）
  - 列の幅を、一番長い文字の項目だけを測って決める（字ごとに幅が違うので、一番広い項目とは限らず、回すと文字が列からはみ出すことがある）
  - 回る列の行への ScrollIntoView（UIA の ScrollItem）で、頼まれた行を真ん中へ回す（WinUI 3f2cbed9 の `dxaml/phone/lib/LoopingSelectorItemAutomationPeer_Partial.cpp` 276〜299 行目と `LoopingSelector_Partial.cpp` 2306〜2325 行目）（真ん中の行が値なので、見せるだけの頼みで値が変わる。読み上げソフトが行を順にたどると、2000 年が 1990 年になる。Issue #1934 の終わりの条件「開いた時、ナレーターが動いている時も、今の値が真ん中にある」から導いた。設計書 §3.4「行を使い回す列」）

---

## 日付と時刻の欄のカレンダーのボタン（行 B12a）

Decision（Issue #2289、2026-12-26 にオーナーがすべて推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/2289#issuecomment-8121179693 、https://github.com/YUKIKEDA/XylemUI/issues/2289#issuecomment-8121231698 、PR #2293 のレビューで挙がった 7 点は https://github.com/YUKIKEDA/XylemUI/issues/2289#issuecomment-8282269502 ）:
  `DateTimeField` と `DateTimeRangeField` は、既定でカレンダーのボタンを持ち、カレンダーだけを開く。日を選ぶと、日付の区切りだけを書き換えて時刻を残す。時刻が空なら、空のまま最初の空の時刻の区切りへフォーカスを移し、その時は読まない。範囲の欄は、両側に 1 つずつボタンを持ち、それぞれ 1 日を選ぶ。足す名前は `ShowCalendarButton`・`Calendar`・`Panel`・`Motion` で、`Calendar` の `Min`・`Max`・`DayDisabled` は `ArgumentException` にする（設計書 §13.1「カレンダーのボタン（行 B12a）」）。

Rejected:
  - `DateTimeField` はポップアップを開かず、カレンダーで選ばせたいアプリは CalendarDatePicker と TimePicker を並べる（行 B12 の設計の PR #1003 の問い 19 の決定。予定表の標準の入力の画面で、時刻つきの予定の日付をカレンダーから選べない。行 SC5 で、後の PR で足すと決めた）
  - カレンダーと時刻の列を 1 つの面に並べる（Chromium の `datetime-local`、chromium `3a467fc6` の `third_party/blink/renderer/core/html/forms/resources/datetimelocal_picker.js` 26〜36 行目）（時刻は欄の区切りで打てる。同じ区切られた欄の Qt と Windows Forms は、カレンダーだけを開く。同じ問いの選択肢）
  - 日を選んだ時に、時刻を 0:00 にする（打ってある時刻が消える。Chromium・Qt・Fluent UI React v9 の見本は時刻を残す。同じ問いの選択肢）
  - 時刻が空の時に、今の時刻か 0:00 を入れる（Chromium は今の時刻を列に出す、`res/time_picker.js` 393〜397 行目）（利用者が選んでいない時刻を、値に入れることになる。同じ問いの選択肢）
  - 範囲の欄のボタンを 1 つにし、始まりと終わりの 2 日を 1 つのカレンダーで選ぶ（1 日の予定でも同じ日を 2 回押すことになる。各側は自分の時刻を持つ。同じ問いの選択肢）
  - ボタンを、アプリが指定した時だけ出す（Qt の `calendarPopup` の既定）（予定表の標準の入力の画面などが、毎回指定することになる。同じ問いの選択肢）
  - 開く時に、CalendarDatePicker と同じく欄を読む（空の時刻が、日を選ぶ前に誤りになる。2026-12-26 のオーナーの答え https://github.com/YUKIKEDA/XylemUI/issues/2289#issuecomment-8282269502 ）
  - 開いた時に、フォーカスを欄の区切りに残す（日を選ぶには、先にカレンダーへ移る操作が要る。同じ答え）
  - 開いたままフォーカスが欄の外へ移った時に、欄を読まない（打った区切りが値にならないまま残る。同じ答え）
  - Esc で閉じた時も欄を読む（Fluent UI React v9 の DatePicker の動き。時刻が空なら、閉じた途端に誤りが出る。同じ答え）
  - 範囲の欄で、日を選んだ側の区切りが埋まれば読む（終わりが空の間は、選んだ直後に `Unreadable` の誤りが出る。同じ答え）
  - 開いた時に、打ってある日付を見せず、値の日か今日を見せる（打ちかけの日付から選び直せない。同じ答え）
  - 範囲の欄で、空の終わりのカレンダーを今日の月で開く（始まりが先の月だと、月を送る操作が要る。同じ答え）
  - 外の押下を、カレンダーを閉じた上で押した先へも届ける（Fluent UI React v9 の DatePicker の形。ほかの日付の部品と §7.3 の表は、閉じるだけで届けない。1 回の押下で閉じることと押した先の動作が同時に起きる。2027-01-02 のオーナーの答え https://github.com/YUKIKEDA/XylemUI/issues/2289#issuecomment-8284296075 ）
  - 外の押下で閉じた時に、欄を読まない（フォーカスが区切りへ戻るので、打った日時が値にならないまま残る。同じ答え）

---

## ダイアログとフライアウト（行 B7）

Decision（行 B7 の Grill の 1 巡目、2026-12-05 にオーナーが 20 の問いすべてを推奨のとおりに決定、Issue #1065）:
  結果は `await` で受ける。汎用の `ShowAsync<T>` はボタン `DialogButton<T>`（ラベル・値・種類）を並べ、便利な関数 `MessageAsync`・`ConfirmAsync`（`Task<bool>`）・`PromptAsync`（`Task<string?>`）を持つ。閉じられた時と持ち主が消えた時は、例外にせず取り消しのボタンの値で `Task` を終える。開く口は組み立てる時に `Dialogs.Use()` で取る `DialogHost` である。ダイアログは窓の中のモーダルで、重ねられ、Esc は一番上だけを閉じる。持ち主を使えなくする持ち主のある窓は、行 MW1 の実装の 3 つ目の `OwnedWindowOptions.IsModal` にする。ボタンの順は実行している OS の順（Qt の表）で、種類は肯定・否定・取り消しの 3 つと壊す操作の印である。進み具合のダイアログは行 B6 へ移す。About はアプリが渡す record で作る。文言は Flutter の 8 つの鍵で、「はい」「いいえ」は持たない（設計書 §13.1「ダイアログとフライアウトの組」）。

Decision（設計を書く時の問い A1・A2、2026-12-05 にオーナーが推奨のとおりに決定。問い・選択肢・推奨・答えは Issue #1065 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290 ）:
  A1: `dialog::Confirm` は、フォーカスしたノードが Enter で押されるボタン（Primitives が `UiTree` ごとの表に登録する）の時に `CanRun` が false を返す。フォーカスしたボタンが既定のボタンに勝つ。A2: `Primitive.DialogTitle(Element)` と `Primitive.DialogDescription(Element)` が、Context を通して根の labelled-by と described-by を付ける。題が無い時は行 LC4 の「Dialog」「Alert」を名前にする。Flyout・Drawer・Popconfirm も同じ口を使う。

Decision（スパイクの後の問い 1・2、2026-12-05 にオーナーが推奨のとおりに決定。同じコメント）:
  問い 1: Drawer の辺は `Start`・`End`・`Bottom` の 3 つにし、上の辺は持たない。上から出すパネルは、要るアプリが出てきた時に足す。問い 2: 重ねたダイアログでは、一番下のモーダルのダイアログだけが背景を塗り、上のダイアログの背景は透明にする。押下は透明な背景でも遮る（設計書 §13.1「ダイアログとフライアウトの組」）。

Decision（設計の PR #1067 の問い 1〜11、2026-12-05 にオーナーがすべて推奨のとおりに決定。Issue #1065 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437587461 ）:
  取り消しのボタンが無い時の閉じた値は `DialogRequest<T>.DismissValue`。取り消しか既定のボタンが 2 つ以上か、ボタンが 0 個なら `ArgumentException`。Fluent の Drawer は `Full` を持つ。窓の端との余白の既定は 4 辺とも 24 px。ホバーカードは役 Group、ボタンの並びは役なし。ホバーカードは窓に 1 つ。About のライセンスは重ねたダイアログで開く。`PromptAsync` は肯定を押した時に検証し、肯定のボタンを使えなくしない。フォーカスできるものの無い Flyout は内容の箱にフォーカスを置く（設計書 §13.1「ダイアログとフライアウトの組」）。

Decision（実装の 2 つ目の PR #1137 の問い 1〜4、2026-12-07 にオーナーがすべて推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1137#issuecomment-7474055367）:
  問い 1: `Transient` の Flyout は押下を届け、アンカーへの押下で閉じた時は、同じクリックの間の `isOpen = true` で開き直さない（WinUI の `Button_SuppressFlyoutOpening`）。問い 2: Popconfirm のボタンは `DialogPresenter.Current.Button` で作る。問い 3: `FlyoutOptions.ShowMode` は実装の 4 つ目で `Transient` と一緒に足す。問い 4: 並びを持つ Flyout も、Esc で並びの中身に関わらず閉じる。

Decision（設計の PR #1396 の問い 1〜3（スパイク S4 の残り）、2026-12-19 にオーナーがすべて推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1396#issuecomment-7845773448）:
  問い 1: Fluent のテーマは、壊す印（`IsDestructive`）のボタンの色を変えない。壊す印のボタンも、既定なら `Primary`、ほかは `Standard` で、壊す印が働くのは最初のフォーカスだけである。問い 2: `Fluent.Flyout` の面の大きさは Fluent v9 の既定の medium（余白 16 px）の 1 つで、大きさの引数を持たない。問い 3: Flyout とホバーカードの面は、Fluent v9 のとおり出の動きを持たず、閉じたらすぐ消える。

Decision（スクロールできなくなった箱のフォーカス、オーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/2271#issuecomment-8281712424）:
  長いダイアログのスクロールの箱がフォーカスを持つ間に、中身が全部入ってスクロールできなくなったら、利用者がフォーカスを動かすまで箱が持ち続ける（設計書 §13.1 のダイアログの「長い中身」）。スクロールできる間だけフォーカスを取る、という PR #1264 の問い 7 の例外である。同じ場面は上流に無い。近い場面（フォーカスのある物が、フォーカスを受けなくなった時）では、WinUI は残し（microsoft-ui-xaml `5864dd48` の `controls/dev/TabView/TabView.cpp` 1496〜1514 行目は、`IsTabStop` を true にして `Focus()` を呼び、false に戻す）、Avalonia 12.1.4 の `InputElement.OnPropertyChanged` も `Focusable` の変化では動かさない（`src/Avalonia.Base/Input/InputElement.cs` 972〜1003 行目）。どれもソースを読んだもので、動かしてはいない

Reason:
  ボタンの値を型で受ければ、3 つより多いボタンも、アプリの列挙の値もそのまま返せる。閉じたことは利用者の正しい操作で、例外にすると `ConfirmAsync` を呼ぶたびに try が要る。窓の中のモーダルは、Flutter と GPUI が安定版で出荷している形で、WinUI の `ContentDialog` の既定でもある。モーダルが遮るのは持ち主の窓の中身なので、フォーカスの閉じ込め（設計書 §7.2）と a11y の木が 1 つの木に収まる。キーマップはキーのハンドラより先に試すので（設計書 §7「キーと文字の入力の順」）、A1 の除外が無いと、ダイアログの Enter の行が、フォーカスしたボタンより先に既定のボタンを押す。WinUI（`ContentDialog_Partial.cpp` 1772〜1789 行目）と Avalonia（`Button.cs` 307・699 行目）は、フォーカスしたボタンが自分の Enter を受ける。

Rejected:
  - 結果を WinUI の `ContentDialogResult`（`None`・`Primary`・`Secondary` の 3 つ）に固定する（ボタンが 4 つ以上のダイアログと、アプリの値を返すダイアログが書けない。Avalonia 12.1.4 の `ShowDialog<TResult>`（`src/Avalonia.Controls/Window.cs` 1168 行目）と Flutter 3.47.8 の `showDialog<T>`（`packages/flutter/lib/src/material/dialog.dart` 1622 行目）は型を持つ。行 B7 の Grill の 1 巡目の 1、Issue #1065）
  - 結果をボタンの番号で返す（zed v1.25.3 の `Window::prompt` は `oneshot::Receiver<usize>` を返す、`crates/gpui/src/window.rs` 6667 行目）（ボタンの並びを変えると、呼ぶ側の番号の比較が黙って壊れる。OS ごとに順を変える（1 巡目の 8）と、番号は表示の位置とも合わない。同じ問い 1）
  - 閉じられた時に `TaskCanceledException` で終える（`ConfirmAsync` を呼ぶたびに try が要り、Esc という正しい操作が例外の道になる。Avalonia の `ShowDialog` も、閉じられたら `default` で終える（`Window.cs` 1111 行目）。同じ Grill の 3）
  - 開く時に `Element` か窓のハンドルを渡す（Avalonia の `ShowDialog(Window owner)`）（ハンドラの中では木の位置が分からず、Context の値（テーマ、ロケール）を引けない。組み立てる時に `Dialogs.Use()` で今の Scope に結び付ける。同じ Grill の 2）
  - 一度に 1 つのダイアログだけを開く（WinUI は 2 つ目で `ERROR_CONTENTDIALOG_MULTIPLE_OPEN` を返す、`ContentDialog_Partial.cpp` 650〜652・738〜740 行目。zed の `ModalLayer` は新しいモーダルで古いものを置き換える、`crates/workspace/src/modal_layer.rs` 146・152 行目）（ダイアログの中の「詳しく」から確認を開く、という重ねる使い方が書けない。Flutter の `showDialog` はルートとして積む。同じ Grill の 6）
  - ダイアログを既定で OS の窓に出す（Avalonia の `Window.ShowDialog`）か、P10 の別ウィンドウの既定に含める（モーダルが遮るのは持ち主の窓の中身で、別の OS の窓にすると、フォーカスの閉じ込めと a11y の木が 2 つの窓にまたがる。Flutter と GPUI の安定版は窓の中で出荷している。WinUI の `ContentDialog` も、窓に出すのは `UnconstrainedPopup` の時だけである（`ContentDialog_Partial.cpp` 670 行目）。持ち主を使えなくする窓は、行 MW1 の `OwnedWindowOptions.IsModal` として別に持つ。同じ Grill の 5）
  - Esc を、背景の押下で閉じる時だけ効かせる（Flutter 3.47.8 の `_DismissModalAction` は `barrierDismissible` の時だけ働く、`packages/flutter/lib/src/widgets/routes.dart` 975〜990 行目）（取り消しのボタンがあるのに、Esc で押せないダイアログができる。WinUI と Avalonia は Esc で取り消しのボタンを押す。同じ Grill の 4）
  - Esc で、取り消しのボタンが無くてもいつも閉じる（WinUI は閉じるボタンが無くても `None` で閉じる、`ContentDialog_Partial.cpp` 1758〜1770・2074〜2104 行目）（肯定と否定だけの問い（保存するか）を Esc で抜けると、アプリはどちらでもない値を受ける。取り消しが無い時は、ボタンが 1 つのメッセージだけそのボタンを押す。同じ問い 4）
  - Enter を、ボタンの `button::Press` のキーマップの行に移し、ダイアログの行より深くする（A1 の (b)）（B1 で決めたボタンの Enter と Space のハンドラの形を変え、ボタンのほかの文脈の行と順を作り直すことになる。A1、2026-12-05 にオーナーが決定）
  - ダイアログの名前を `DialogOptions.Label` の文字列で受ける（A2 の別案）（画面の題と名前を 2 か所に書くことになり、翻訳で食い違う。WinUI の `ContentDialog.Title` と Flutter の `AlertDialog` の `title`・`content` は、画面の題をそのまま名前にする。A2、同じ日）
  - WinUI の最小と最大の大きさ（320×184 と 548×756、`ContentDialog_themeresources.xaml` 12〜15 行目）を Primitives の既定にする（Primitives は見た目を持たない。テーマは Fluent v9 の値（最大の幅 600 px）を持つ。同じ Grill の 9）
  - ホバーカードを、ポインタがカードから 100 px 離れたら閉じる（Avalonia 12.1.4 の `PopupFlyoutBase`、`src/Avalonia.Controls/Flyouts/PopupFlyoutBase.cs` 346〜349 行目）（離れる距離が見た目の大きさに依らず、カードとアンカーの間の隙間を通る時に閉じうる。Fluent v9 の `mouseLeaveDelay` 500 ms（`usePopover.ts` 95 行目）と同じく、両方から離れて時間で閉じる。同じ Grill の 13）
  - Flyout を、アンカーの押下で部品が開く（Avalonia の `Button.Flyout`）（押下・右クリック・キーのどれで開くかを部品が決めることになる。アプリが `isOpen` を書く形なら、Select・Menu と同じく開く時機をアプリが選ぶ。同じ Grill の 15）
  - 「はい」「いいえ」の文言を持つ（Flutter の `MaterialLocalizations` に無いので、設計書 §4.11 の規則で英語と日本語だけになり、ほかの言語のアプリに英語の「Yes」「No」が混ざる。ボタンには動作の名前（「保存」「削除」）をアプリが書く。同じ Grill の 17）
  - 背景の名前に `modalBarrierDismissLabel` を使う（背景は a11y の木に節を出さず、Esc と取り消しのボタンで閉じられる。同じ問い 17）
  - `await` の API を Theme.Fluent だけに置く（テーマを使わないアプリが結果を受けられない。振る舞いは Primitives に置き、見た目は Context の `DialogPresenter` で受ける。同じ Grill の 18）
  - 進み具合のダイアログを行 B7 に残す（進み具合のダイアログの振る舞い（値と不定、動きを減らす時の決まり、役 ProgressBar）は行 B6 の ProgressBar のもので、行 B7 の Dialog に足す振る舞いが無い。部品は、振る舞いを持つ部品の行に置く。同じ Grill の 16 の (b)）
  - Drawer を 4 辺に置ける形にする（行 B7 の Grill の 1 巡目の 14 の形）（使う例が無いまま上の辺の置き場所・動き・テーマの値を持つことになる。Fluent v9 の Drawer の位置は start・end・bottom だけで（microsoft/fluentui `1f59fc2` の `packages/react-components/react-drawer/library/src/shared/DrawerBase.types.ts` 44 行目）、Flutter 3.47.8 は `Drawer`・`endDrawer` と下の bottom sheet、WinUI の `SplitView` は左右だけである。スパイクの後の問い 1、2026-12-05 にオーナーが決定）
  - 重ねたダイアログが、それぞれ自分の背景を塗る（Flutter 3.47.8 の `showDialog` は、ルートごとに色の付いた `ModalBarrier` を描く）（重ねるたびに後ろが 2 重、3 重に暗くなり、下のダイアログまで見えにくくなる。Fluent v9 は入れ子のダイアログの背景を透明にする（`react-dialog/library/src/components/DialogSurface/useDialogSurfaceStyles.styles.ts` 71・88 行目）。スパイクの後の問い 2、同じ日）
  - Popconfirm がフォーカスを取らない形（`FlyoutShowMode.Transient`）を受ける（フォーカスが動かないので、キーボードでボタンへ届かない。Grill の 11 巡目は、フォーカスを取る形にボタンの並びを載せると決めた。`PopconfirmOptions` は `ShowMode` を持たない。設計の PR #1067 の問い 9、2026-12-05 にオーナーが決定）
  - 取り消しのボタンを `ShowAsync` で必須にする（ボタンが 1 つのメッセージが書けなくなる。Avalonia の `ShowDialog` は `default` で終える、`Window.cs` 1111 行目。PR #1067 の問い 1）
  - 同じ種類の取り消しか既定のボタンが 2 つある時に、黙って最初のものを使う（Esc と Enter の行き先が、渡した順という見えない規則で決まる。WinUI は種類ごとに枠が 1 つで、2 つ持てない。問い 2）
  - 窓の端との余白を Flutter の横 40・縦 24 にする（`packages/flutter/lib/src/material/dialog.dart` 32 行目）（`Margin` を辺ごとの型にすることになる。Fluent v9 の面の余白 24 px と同じ値を 4 辺に使う。問い 4）
  - ホバーカードに役を付けない（Fluent v9 の `PopoverSurface` は、フォーカスを閉じ込めない時に group を付ける、`react-popover/library/src/components/PopoverSurface/usePopoverSurface.ts` 57 行目。問い 5）
  - ボタンの並びを役 Group にする（Fluent v9 の `DialogActions` は役を持たず、Flutter の `OverflowBar` も意味の節を足さない。読み上げに名前の無い入れ物が 1 つ増える。問い 6）
  - About のライセンスを、ページの積み重ね（行 NS1）を待ってページで開く（Flutter の `showLicensePage`、`packages/flutter/lib/src/material/about.dart` 295〜310 行目）（About のために行 NS1 を待つことになり、重ねたダイアログで同じ一覧を見せられる。問い 8）
  - `PromptAsync` で、誤りのある間は肯定のボタンを使えなくする（Avalonia の DataValidation、WinUI の `ContentDialog.IsPrimaryButtonEnabled`）（使えないボタンは理由を伝えられず、キーボードの利用者には押せない理由が分からない。Flutter の `TextFormField` の既定 `AutovalidateMode.disabled` も、送るまで誤りを出さない（`packages/flutter/lib/src/material/text_form_field.dart` 215 行目）。問い 10）
  - フォーカスできるものの無い Flyout で、フォーカスを動かさない（フォーカスが Flyout の外に残り、Tab が Flyout の中を回らない。問い 11）
  - About の欄を、アセンブリの属性（`AssemblyProductAttribute` など）から読む（NativeAOT ではリフレクションを使わない（`aot.mdc`）。Flutter の `showAboutDialog` も値を引数で受ける、`packages/flutter/lib/src/material/about.dart` 71〜73 行目。同じ問い 16 の (c)）
  - 使えない取り消しのボタンの時、Esc と背景の押下でダイアログを閉じる（WinUI の `ExecuteCloseAction` は閉じるボタンが使えなければ `None` で閉じる、microsoft-ui-xaml `061fb6b0` の `dxaml/xcp/dxaml/lib/ContentDialog_Partial.cpp` 2074〜2104 行目）（`Enabled` はアプリが取り消しを止める唯一の口で、閉じれば `await` が取り消しの値で終わった後も処理が続く。PR #1107 の問い 2）
  - 見た目の無い Primitives の `Margin` の `null` に、Flutter の Material の 40・24 を持たせる（見た目の値が Primitives に入る。Flutter も widgets 層の `RawDialogRoute` は余白を持たない。PR #1107 の問い 3）
  - `await` の形のダイアログを、アプリが木に置いたホストか、フォーカスのあるノードに開く（ホストは置く API が要り、フォーカスのノードは木から外れるとダイアログが閉じる。Flutter・WinUI・zed の既定は窓全体。PR #1107 の問い 4）
  - 面を Core の内部の印で探す、または背景を根が塗って面を最初の子にする（印は点ごとに子を歩き、根が塗る形は面と別の背景の動きと両立しない。PR #1107 の問い 5）
  - `DialogTitle`・`DialogDescription` が中身を役のある箱で包む、または Core が木に無いノードとの関係を子孫に置き換える（包めば節が 1 つ増え、置き換えはすべての関係の作り方を変える。APG は見出しの要素そのものを指す。PR #1107 の問い 6）
  - 面と背景を、ポップアップの枠の動き 1 つの時計で別の曲線で動かす（Flutter の `buildModalBarrier`）（長さの違う動きを区間の曲線に直す必要がある。PR #1107 の問い 7）
  - `await` の形の見た目の値を、テーマだけ（WinUI）か、呼ぶ所だけで受ける（テーマだけでは呼ぶ所で変えられず、呼ぶ所だけではテーマが既定を持てない。PR #1107 の問い 8）
  - 閉じ始めた一番下のダイアログが、いつも塗りを持ったまま消える、またはいつもすぐ外す（前は引き継ぐ時に窓が 2 重に暗くなり、後は最後の 1 つが閉じる時に急に明るくなる。PR #1107 の問い 9）
  - 1 つのダイアログの 2 つ目のボタンの並びで例外を投げる、または後の並びが勝つだけにする（`Show` は新しい部分を作ってから古いものを破棄するので例外では入れ替えが壊れ、後が勝つだけでは後の並びが消えた時にキーが効かなくなる。PR #1107 の問い 10）
  - 自前のタイトルバーの窓で、ダイアログの背景の上ではドラッグを止め、キャプションのボタンだけを効かせる（WinUI の `ContentDialog`、microsoft-ui-xaml `061fb6b0` の `dxaml/xcp/dxaml/lib/ContentDialog_Partial.cpp` 1052・1127・1438 行目）（自前の棒の窓だけが、OS のタイトルバーの窓と違ってダイアログの間に動かせなくなる。PR #1107 の問い 11、https://github.com/YUKIKEDA/XylemUI/pull/1107#issuecomment-7459174910）
  - `Transient` の Flyout で、押下が自分のアンカーに当たる時だけ下へ届けない（Avalonia 12.1.4 の flyout は既定で押下を届けない、`src/Avalonia.Controls/Primitives/Popup.cs` 101 行目）（アンカーだけが「届ける」の例外になり、アンカーのボタンの押した見た目と `onClick` が消える。PR #1137 の問い 1）
  - `Transient` の Flyout のアンカーを Flyout の中として扱い、押下で閉じない（Flutter 3.47.8 の `RawMenuAnchor` はアンカーをメニューと同じ `TapRegion` の組に入れる、`packages/flutter/lib/src/widgets/raw_menu_anchor.dart` 847〜850 行目）（行 PP1 の問い 4 で Core に採らなかった形で、アプリが `onClick` で必ず開閉を切り替える必要がある。同じ問い 1）
  - Popconfirm のボタンの見た目を `PopconfirmOptions.Button` で受ける、または Primitives ではいつも `Primitive.Button` で作る（前者は PR #1067 の問い 9 の options の形を変え、後者はテーマを使わないアプリの Popconfirm と `await` のダイアログでボタンの出どころが分かれる。PR #1137 の問い 2）
  - 実装の 2 つ目で `FlyoutOptions.ShowMode` を `Transient` まで入れる（`Transient` の形が問い 1 の答えで決まる前に出すことになる。PR #1137 の問い 3）
  - 並びを持つ Flyout の Esc で、ダイアログと同じく取り消しのボタンを押す（取り消しの無い並びの Flyout が Esc で閉じなくなり、「閉じ方」の表の Flyout の行と食い違う。PR #1137 の問い 4）
  - 壊す印のボタンを、Fluent v9 のトークン `colorStatusDangerBackground3` で赤く塗る（PR #1396 の問い 1 の (b)）（Fluent v9 の Button の `appearance` は secondary・primary・outline・subtle・transparent の 5 つだけで（microsoft/fluentui `1f59fc2` の `packages/react-components/react-button/library/src/components/Button/Button.types.ts` 32 行目）、`react-button`・`react-dialog`・`react-popover` の `library/src` に `danger`・`destructive` の語が無い。WinUI の `ContentDialog` も既定のボタンを `AccentButtonStyle` にするだけである（microsoft-ui-xaml `3f2cbed9` の `dxaml/xcp/dxaml/themes/generic.xaml` 8517〜8533 行目）。出典の無い見た目と、そのハイコントラストの上書きを作ることになる）
  - 壊す印のボタンを、既定であっても `Primary` にしない（PR #1396 の問い 1 の (c)）（Fluent v9 にも WinUI にも無い規則である。壊す確認で一番害の少ないボタンに最初のフォーカスを置く規則（APG）は、色とは別に働く）
  - `Fluent.Flyout`・`Fluent.HoverCard`・`Fluent.Popconfirm` に大きさ（Fluent v9 の small 12・medium 16・large 20 の余白、`react-popover/library/src/components/PopoverSurface/usePopoverSurfaceStyles.styles.ts` 53〜57 行目）の引数を足す（PR #1396 の問い 2 の (b)）（§13.1 の署名に無い引数を、使うアプリの無いまま持つことになる。余白を変えたいアプリは `content` に書ける）
  - Flyout とホバーカードの面に、入りを逆にした出の動きを足す（PR #1396 の問い 3 の (b)）（Fluent v9 の `PopoverSurfaceMotion` は `exit: []` で、すぐ消す（`react-popover/library/src/components/Popover/PopoverSurfaceMotion.ts` 21〜41 行目）。出典の無い時間と曲線を決めることになる）
  - Fluent の Popconfirm の本文とボタンの並びの間を置かず、アプリが `content` の中で決める（#1429 のマージ後の問いの (b)、https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7862942406）（Primitives の Popconfirm の形を使うアプリごとに間が変わり、Fluent のダイアログの本文と並びの間 `DIALOG_GAP` 8 px と揃わない）
  - Fluent の Popconfirm の本文とボタンの並びの間の出典を、Ant Design の popconfirm の message の `marginXS` 8 px にする（同じ問いの (c)）（値は同じだが、Fluent のテーマの値の出典を Fluent v9 の外に取ることになる。Fluent v9 の中の `react-dialog/library/src/contexts/constants.ts` 4 行目の `DIALOG_GAP` で足りる）
  - `Fluent.Flyout`・`Fluent.Popconfirm`・`Fluent.HoverCard` を拡張メソッドのままにし、静的な呼び方をドキュメントで案内する、または名前を変える（#1429 のマージ後の問いの (c)・(b)）（前者は Primitives と両方の名前空間を using したファイルで `anchor.Flyout(…)` が CS0121 で曖昧になり、後者は §13.1 の部品の名前が Primitives とテーマで食い違う）
  - 題の無い Flyout と Popconfirm を、今までどおり既定の「Dialog」（`dialogLabel`）で呼ぶ（https://github.com/YUKIKEDA/XylemUI/pull/1443#issuecomment-7866329251）（NVDA が役と同じ言葉を続けて読み（「ダイアログ ダイアログ Saved to the cloud.」）、どの Flyout が開いたかを伝えない）
  - 題の無い Flyout と Popconfirm に名前を付けない（Fluent v9 の popover の面は役だけを付ける、microsoft/fluentui `1f59fc2` の `react-popover/library/src/components/PopoverSurface/usePopoverSurface.ts` 57〜58 行目）（同じコメント）（ARIA 1.2 は役 dialog に名前を求め（「Accessible Name Required」）、読み上げは「ダイアログ Saved to the cloud.」でどの Flyout かを伝えない）
  - スクロールできなくなった箱のフォーカスを外す（Chromium は、スクロールできる間だけ Tab で止まる箱を持ち、フォーカスできなくなった要素の `blur()` を呼ぶ。chromium `4d7466f1` の `third_party/blink/renderer/core/dom/element.cc` 9540〜9561 行目と `document.cc` 3419〜3439 行目）（XylemUI では次の Tab が先頭から始まり、読み上げソフトの今いる所も無くなる。https://github.com/YUKIKEDA/XylemUI/issues/2271#issuecomment-8281712424）
  - スクロールできなくなった箱のフォーカスを、既定のボタンへ移す（Flutter 3.47.8 は、フォーカスを受けなくなったノードから、スコープで前にフォーカスのあったノードへ移す。`packages/flutter/lib/src/widgets/focus_manager.dart` 549〜559・949〜959 行目）（本文を読んでいた利用者の Enter が、ダイアログのボタンを押してしまう。同じ決定）

---

## ナビゲーション・知らせ・ダイアログ・メニューの部品（行 B5〜B8）

Decision（Grill の 11 巡目、Issue #918）:
  NavigationView は表示のモードを持つ 1 つの部品にし、ページの積み重ねは別の行 NS1 にする。窓の中の通知は 1 つずつ出す。ProgressBar と ProgressRing は 1 つの Primitive、Meter は別の Primitive にする。ダイアログのボタンは種類を知って OS ごとの順に並べる。Drawer はモーダルの重ねるパネルだけにする。ホバーで出るカードは Flyout のフォーカスを取らない形にする。Overflow は layout の同じパスで収まらない最初の項目を決める。

Decision（Grill の 12 巡目、Issue #927）:
  CommandBar の項目は、動作とコールバックの両方の形で受け、主と副を分ける。コマンドパレットは、登録された動作を `CanDispatch(action, from)` で絞り、題名は行 LC3 の辞書から読み、あいまい検索は自前で書いて 1 打ごとの割り当てを 0 にする。絵文字の選択は、Unicode と CLDR のデータを同梱する自前の部品にする。

Rejected:
  - NavigationView を、横に細く並べる部品と引き出しの部品の 2 つにする（Flutter 3.47.8 の `NavigationRail`（`packages/flutter/lib/src/material/navigation_rail.dart` 68 行目）と `NavigationDrawer`（`material/navigation_drawer.dart` 54 行目）の形）（窓の幅で表示を切り替えるアプリが、選択と項目を 2 つの部品に渡し直す。1 つの部品の表示のモードにすれば、選択と項目は 1 つのまま。Grill の 11 巡目、Issue #918）
  - ページの積み重ねを NavigationView に入れる（項目を選ぶナビゲーションと、戻るボタンの履歴という 2 つの機能が 1 つの部品に混ざる。Flutter 3.47.8 の `Navigator`（`packages/flutter/lib/src/widgets/navigator.dart` 1583 行目）と Avalonia 12.1.4 の `NavigationPage`（`src/Avalonia.Controls/Page/NavigationPage.cs` 38 行目）も、ナビゲーションの部品とは別の型である。同じ Grill）
  - 通知を既定で 5 個まで積む（Avalonia 12.1.4 の `WindowNotificationManager.MaxItems` の既定 5、`src/Avalonia.Controls/Notifications/WindowNotificationManager.cs` 46 行目）（Flutter 3.47.8 の SnackBar は待ち行列で 1 つずつ出し（`packages/flutter/lib/src/material/scaffold.dart` 198〜199 行目）、zed v1.25.3 の `ToastLayer` も 1 つだけを持つ（`crates/workspace/src/toast_layer.rs` 99 行目）。同じ Grill）
  - ProgressBar と ProgressRing を 2 つの Primitive にする（値と不定の振る舞いと a11y は同じで、違うのは見た目だけである。Flutter 3.47.8 も `LinearProgressIndicator` と `CircularProgressIndicator` に共通の基底 `ProgressIndicator` を持つ（`packages/flutter/lib/src/material/progress_indicator.dart` 49・414・863 行目）。同じ Grill）
  - 進み具合と Meter を 1 つの Primitive にする（APG は、作業の進み（progressbar）と、範囲の中の測った値（meter）を別の役にする。役が違うので a11y が分かれる。同じ Grill）
  - ダイアログのボタンの順をアプリに任せる（Flutter 3.47.8 の `AlertDialog` は、ボタンを `OverflowBar` で末尾に寄せるだけで（`packages/flutter/lib/src/material/dialog.dart` 890〜891 行目）、順はアプリが書いた順になる。OS ごとに肯定と取り消しの位置が違うので、アプリごとに OS を見て並べ替えることになる。同じ Grill）
  - Drawer に、場所を取る横のパネルの形も持たせる（場所を取る横のパネルは、行 B3 の SplitView と行 B5 の NavigationView の細い形がすでに持つ。同じ機能を 2 か所に置かない（§13.1「同じ機能は 1 つに数える」）。Flutter 3.47.8 の `Drawer` は、重ねて出し、後ろの読み上げを止め（`packages/flutter/lib/src/material/drawer.dart` 708 行目の `BlockSemantics`）、フォーカスのスコープを持つ（727 行目）。同じ Grill）
  - ホバーで出るカードを Tooltip の一種にする（Tooltip はフォーカスでは出さない（§13.1）。カードは中に操作を持てるので、キーボードの利用者も開けて、中へフォーカスを入れられる必要がある（WCAG 2.2 の 1.4.13）。zed v1.25.3 の GPUI の `hoverable_tooltip` は、隠すまで 500 ms 待つ（`crates/gpui/src/elements/div.rs` 54 行目の `HOVERABLE_TOOLTIP_HIDE_DELAY`）。同じ Grill）
  - Overflow を、項目の幅を固定の値で見積もって決める（Avalonia 12.1.4 の `CommandBar` は、ラベルの位置ごとの固定の幅（既定 70・102・42、`src/Avalonia.Controls/CommandBar/CommandBar.cs` 76〜89 行目）に項目の数を掛けて比べる（683〜699 行目）。訳した文言で幅が変わる項目で誤る。同じ Grill）
  - Overflow を、layout の後に収まらない位置をシグナルへ書いて決める（案 b）（書いた後に 2 回目の layout が要る。Flutter 3.47.8 の text selection toolbar は、子を順に測りながら収まらない最初の位置を同じ layout で決める（`packages/flutter/lib/src/material/text_selection_toolbar.dart` 430・442・499〜500 行目）。案 a と案 b の差は、20 項目のツールバーで窓の大きさを変えるフレームで測って確かめる。仕組みと計測は行 B5 に移した（行 B5 の Grill の Q12、Issue #1258）。同じ Grill）。行 B5 の `LayoutSizeState`（Q19）は layout の後にシグナルへ書く同じ形だが、収まる数のように layout の中で決められることには使わず、木の形を変える時だけに使い、2 回目の layout は区分をまたぐフレームだけで走る（下の「ナビゲーションの組の細部（行 B5）」）
  - CommandBar に副の項目を持たせず、すべてを主の項目にして、収まらない分だけをメニューへ逃がす（副の項目は窓の幅によらずメニューに入る。分けないと、アプリはあまり使わない操作を常にメニューに置けない。Avalonia 12.1.4 の `CommandBar` も `PrimaryCommands` と `SecondaryCommands` を分けて持つ（`src/Avalonia.Controls/CommandBar/CommandBar.cs` 28〜35 行目）。Grill の 12 巡目、Issue #927）
  - コマンドパレットのあいまい検索に、外のライブラリを使う（zed v1.25.3 は、外の crate `nucleo` を包む自分の crate の `fuzzy_nucleo::match_strings_async` を使う（`crates/command_palette/src/command_palette.rs` 618〜620 行目、`crates/fuzzy_nucleo/Cargo.toml` 17 行目））（パレットへの打鍵はフレームの経路なので、照合の時間と割り当てを XylemUI が制御できる必要がある（`dependencies.mdc` の 3、`perf.mdc`）。500 個の動作で 1 打の時間と割り当てを測る。同じ Grill）
  - 1 打ごとに照合の候補の一覧を作り直す（zed v1.25.3 は、打つたびに候補の `Vec` を作る（`command_palette.rs` 612〜615 行目））（フレームの経路で割り当てる。候補は開いた時に 1 回だけ作り、1 打では割り当てない。同じ Grill）
  - 絵文字の選択を、OS の絵文字のパネルを開くだけにする（zed v1.25.3 の GPUI は OS の文字の一覧を開く口 `show_character_palette` を持ち、既定は何もしない（`crates/gpui/src/platform.rs` 1299 行目）。実装は macOS にだけある（`crates/gpui_macos/src/window.rs` 1935 行目））（開けるかが OS ごとに変わり、検索の名前を行 LC4 の言語でそろえられない。同じ Grill）

---

## ナビゲーションの組の細部（行 B5）

Decision（行 B5 の Grill の 1 巡目と 2 巡目、2026-12-12 にオーナーが 28 の問いすべてを推奨のとおりに決定。1 巡目は Issue #1258 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7646496579 、2 巡目は https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7646743950 。TabOverview の絵の仕組みの 3 巡目（問い 29〜32）も、同じ日にスパイク #1259 の Result を前提にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7648067960 。その後の細部、設計の PR #1267 の問い A〜I と J〜L も、同じ日にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1267#issuecomment-7648334849 と https://github.com/YUKIKEDA/XylemUI/pull/1267#issuecomment-7648603292 。設計の 3 つ目の PR #1352 の問い 1〜8（行 LC3 の要素の差し込み、上の形の置き方、TabOverview のポインタと a11y、中身のスワイプ）も、2026-12-13 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7668842122 。そのうち問い 3・4・7・8 の (a) は、代わりの案を示した点だけの答えとし（https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669036193 ）、残りの点を問い 9〜19 として聞き直して、同じ日にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669112768 。問い 7 に作者が足した TabOverview の閉じる口の細部も、問い 1〜6-2 として聞き直し、同じ日にオーナーがすべて推奨の (a) を選んだ、https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554 ）:
  NavigationView は既定の Auto で、部品自身の幅（Core の `LayoutSizeState`）で左・細い形・最小を選ぶ。細い形で開いたペインは Drawer として重ね、左の形で閉じると細い帯に縮む。中身は Stack で出し、項目は Tree の受け方、選択は null を許す。子を持つ項目は選んで開け閉めし、閉じた祖先に「今のページ」を付ける。上の形のあふれは「その他」のメニューへ移し、選んだ項目を帯に残す。収まらない子を同じ layout のパスで隠す Core の仕組みは行 B5 で作る。BreadcrumbBar は根から隠し、最後の項目も押せる。PipsPager と PagerControl の役は List で、矢印はフォーカスだけを動かす。公開の `AccessibilityInfo` に AccessKit と同じ 7 つの値の `Current` を足す。大きさを書いた後の木の変化は同じフレームで layout し直す（上限 10）。テーマの寸法は Fluent v9 が先。Pivot と SelectorBar は部品を作らない。中身のスワイプは、測った後に `StackOptions.Swipe` として入れ、ドラッグの始めに隣のページを見せて Scope を戻す（PR #1352 の問い 4）。受けるのはタッチとペンで、半分を越えるか払う速さが閾値を越えたら進み、既定は切る（問い 11〜13）。PagerControl の欄の a11y の名前は変わらない「Page」で、番号は欄の値で読み、総数が分からない時は別の鍵「Page {page}」を使う（問い 9・10）。PagerControl の欄は、行 LC3 の `Element` の差し込みで 1 つの文の中に置く（同じ PR の問い 2・3）。上の形の帯は WinUI と同じ並びで、下の項目は右の別の一覧に置いてあふれさせず、見出しと区切りは項目と同じくあふれのメニューへ移る（問い 5-1〜6-6）。TabOverview は libadwaita の形で、各タブの絵は一覧を開いている間だけ持ち、開いた時にフレームごとに約 4 ms ずつ、見える枠から、500 × 281 論理 px × 倍率でミップ無しに描く。絵は `TextureCache` のレンダラが描く画像の枠に、`IRenderTarget` の部分木を描く口で描き、一覧は `DrawImage` で出す。カードは中ボタンと閉じるボタンで閉じ、新しいタブのボタンは探している間は隠す（問い 7・8）。閉じる口は行 B3 の帯と同じ名前と型で、フォーカスのあるカードの Delete でも閉じ、閉じた後は選び直したタブのカードへフォーカスを動かし、一覧の中の Ctrl+F4 は受けない（#1258 の TabOverview の問い 1〜6-2）。カードは押して同じカードで離すと選んで閉じ、文脈のメニューはアプリが行 B7 の ContextMenu で付け、ドラッグはしない。探す欄は行 B9 の `SearchField`、新しいタブのボタンの名前は「New tab」、アイコンは `CreateTabIcon` で受ける（問い 14〜19）。選んだタブは一覧のフレームごとに描き直し、隠したタブは Scope を止めたまま描き、一度も選んでいないタブは題名のカードのままにする。絵の大きさは libadwaita と同じく中身の区画の比から出す。設計書 §13.1「ナビゲーションの組」、§3.4.1「layout が出す値を Signal に書く時」、§4.4.1「行の例外」。

Reason:
  WinUI `3f2cbed9`、Fluent v9 `1f59fc2`、Avalonia 12.1.4、Flutter 3.47.8、GTK 4.18.6、libadwaita 1.7.0、accesskit-c 0.23.2 の形を、利用者の読み上げ（UIA の役とパターン）、窓の幅を変えるフレームで古い形が出ないこと、フレームの経路の割り当て 0 で比べた。各問いの理由は Issue のコメントにある。

Rejected:
  - 窓の幅でモードを切り替える（ほかのパネルと並べた時に、部品の幅と閾値がずれる。Q1 の (b)）
  - Auto を持たず、アプリがモードのシグナルを渡す（Flutter の `NavigationRail.extended`、`packages/flutter/lib/src/material/navigation_rail.dart` 143 行目）（幅で切り替えるアプリが、どれも同じ幅の読み取りと閾値を書くことになる。WinUI の既定は Auto。Q1 の (c)）
  - 細い形でもペインを開くと中身を押す（WinUI は細い形を `CompactOverlay` で重ね、左の形だけを `CompactInline` で押す、`controls/dev/NavigationView/NavigationView.cpp` 3180〜3186 行目。Q2 の (b)）
  - ペインの幅を変えられないか、既定で変えられる（前者はエクスプローラーのように幅を変えるアプリが作れない。WinUI は幅の値だけを持ち、ドラッグで変えない（`NavigationView.idl` 195〜200 行目）ので、既定は変えられない形にする。Q3 の (b)・(c)）
  - 1 つの `content: Element` を受け、アプリが入れ替える（WinUI の 1 つの `ContentPresenter`、`NavigationView.xaml` 405 行目）（中身の保ち方と Scope の止め方をアプリが組み、行 B3 の Stack と動きがずれる。Q4 の (b)）
  - 組み込みの「設定」の項目を持つ（WinUI の `IsSettingsVisible`、`NavigationView.idl` 189〜190 行目）（設定の項目のキーが `TKey` の外になり、`Signal<TKey?>` で選択を持てない。Q5 の (b)）。下の項目を持たず、下の口だけにする（下の一覧の項目に選択とキーが届かない。Q5 の (c)）
  - いつも 1 つ選ぶ（一覧の外の画面を出している時に偽の選択を置くことになる。WinUI も選択を必須にしない、`NavigationViewAutomationPeer.cpp` 34〜36 行目。Q6 の (b)）
  - 子を持つ項目の押下は開け閉めだけで選ばない（Fluent v9 の `NavCategoryItem`）（親が自分のページを持つ形（「設定 > 表示」の「設定」）が作れない。Q7 の (b)）
  - 細い形と上の形の子を、ペインを開いてその場で開く（上の形にはペインが無く、細い形では子を選ぶたびにペインを開け閉めする。Q8 の (b)）
  - 項目を Tree と TreeItem にし、左右で開け閉めする（WinUI は ListItem のままで、Windows の利用者の慣れた読み方と変わる。Q9 の (b)）。Navigation と Button に `aria-current` だけを付ける（Fluent v9）（SelectionItem が無く、UIA で選択を読めない。Q9 の (c)）
  - 上の形のあふれで、順を保ち「その他」を選んだ印にする、または帯の中でスクロールする（前者は選んだ項目が帯に見えず、後者は項目の数が一目で分からない。WinUI も Fluent v9 もメニューへ逃がす。Q10 の (b)・(c)）
  - 戻るボタン（WinUI の `IsBackButtonVisible`・`BackRequested`、`NavigationView.idl` 244〜248 行目）を持つ（戻る履歴を NavigationView に入れることになり、11 巡目で退けた。Q11 の (b)）
  - Overflow の仕組みを行 B8 で作り、BreadcrumbBar と上の形は B8 を待つ（CommandBar の向きだけで仕組みを決め、先頭から隠して最後を残す BreadcrumbBar の形が Core の口に入らないおそれがある。Q12 の (b)）
  - BreadcrumbBar で根を残し 2 つ目から隠す（Fluent v9 の `overflowIndex` 1）（根の名前が長いと、今の場所に近い項目が先に隠れる。Q13 の (b)）
  - BreadcrumbBar の最後の項目を `aria-disabled` にして押せなくし、項目ごとに Tab で止める（Fluent v9 の既定）（最後を押して読み直す使い方ができず、ほかの帯の 1 つの Tab の止まりとずれる。Q14 の (b)）
  - PipsPager の矢印で選ぶ（Avalonia 12.1.4 の `src/Avalonia.Controls/PipsPager/PipsPager.cs` 294〜319 行目）（1 つ動くたびにページが替わり、重いページでは押し続ける間ずっと読み込みが走る。Q15 の (b)）。役を Menu にする（WinUI）（点は MenuItem ではなく、「メニュー」と読まれる。Q15 の (c)、Q16）
  - PagerControl を NumberBox と番号の列だけにする（ページの少ない時の Select の形が無くなる。WinUI は 4 つの形を持つ。Q16 の (b)）
  - 「今のページ」を Page だけ、または bool にする（行 B12 の Date と行 B3 の Step が使えず、§4.4.1 は公開の列挙を行ごとに足さない。Q17 の (b)・(c)）
  - TabOverview を、絵の無いカードの格子か、探せる一覧のポップアップにする（前者は §13.1 が D14 で挙げた `AdwTabOverview` の形でなく、後者はタブを探す別の部品になる。Q18 の (b)・(c)）
  - ノードから引く `IReadOnlySignal<Size> Element.LayoutSize()`（シグナルの寿命がノードに縛られ、作り直したノードでは取り直しになる。アプリがノードより前に受け取れない。Q19 の (b)）。閾値の区分だけを書く `Element.WidthBreakpoints(...)`（大きさそのものを要る使い方に別の口が要る。`Computed` で区分にすれば、またぐまで下流は動かない。Q19 の (c)）
  - 大きさを書いた後の木の変化を、次のフレームで layout する（今の `ScrollState` の形）（またぐフレームで、古いモードが新しい幅のまま 1 フレーム出る。仮想化の一覧で「1 フレームずれる」形も退けた。Q20 の (b)）。Flutter の `LayoutBuilder` のように layout の中で子を作る（layout の中の Signal の読み書きを不変条件の違反にする規則と、§3.4.1 の layout の後に書く規則に反する。Q20 の (c)）
  - モードが替わっても開閉に触らない（細い形で閉じたまま広げると、左の形なのに閉じている。細くすると Drawer が開いたまま重なる。Q21 の (b)）。開閉を部品の中だけに持つ（アプリが開閉を覚えて戻せず、ほかの操作から開けない。Q21 の (c)）
  - テーマの寸法をすべて WinUI から写す（開いたペイン 320、点 12 × 24）（行 B1 で写した Fluent v9 のボタンや文字の欄と寸法がそろわない。Q22 の (b)）
  - 開閉のボタンの名前を開閉で替える（WinUI の "Open Navigation"・"Close Navigation"）（閉じる方の文が Flutter に無く、82 言語の訳を自前で持つか英語に落とす。Q23 の (b)）
  - PagerControl の文を「Page」と「of」の 2 つの鍵にする（WinUI）（語順の違う言語で正しい語順を作れないことがある。Q24 の (b)）
  - Pivot を別の部品にし、WinUI の Pivot の振る舞い（`IsHeaderItemsCarouselEnabled`、`IsLocked`、項目の読み込みのイベント）を持たせる（中身の保ち方と Scope の止め方が Stack の外にもう 1 つでき、§13.1「同じ機能は 1 つに数える」に反する。Q25 の (b)）
  - 中身のスワイプを Pivot だけに入れる（同じ機能が Stack の外に 1 か所できる。Q26 の (c)）。測らずに入れないと決める（タッチの利用者が、Flutter と WinUI の Pivot でできるページ送りをできない。Q26 の (b)）
  - TabOverview の格子を役 Grid にする（列の数が窓の幅で 2〜8 列に替わり、行と列の番号が意味を持たない。libadwaita 1.7.0 の `src/adw-tab-grid.c` 39〜40 行目。Q27 の (b)）。libadwaita の並べ替えのキーも入れる（並べ替えは行 B3 の `TabStrip` の機能で、入れるなら B3 の帯のキーを読み直してから。Q27 の (c)。問いは Ctrl＋矢印と書いたが、libadwaita 1.7.0 は Shift＋矢印である、`adw-tab-grid.c` 959〜972 行目）
  - PipsPager を横だけにする（縦のカルーセルや縦の一覧の横に置けない。Q28 の (b)）
  - TabOverview の絵を、libadwaita と同じくページがある限り持つ（libadwaita 1.7.0 の `src/adw-tab-view.c` 1350〜1352 行目の dispose でだけ捨てる）（100 % の 20 枚で GPU のメモリが 11.3 MB（アダプタの数えで 15.2 MB）増え、プライベートメモリもアダプタの数えと 1 % 以内で同じだけ増える。§11 のアイドルのプライベートメモリの目安 64 MB（今 57.1〜59.4 MB、`docs/design/11-acceptance.md` 148 行目）を超える。スパイク #1259。Q29 の (b)）。枚数かバイトの上限を付けた LRU で持つ（上限が 5 MB を超えると同じ目安を超え、5 MB では 100 % でも 8 枚ほどしか持てない。Q29 の (c)）
  - TabOverview の絵を、開いたフレームで全部描く（隠したタブの layout を除いて、1 枚 0.64〜0.88 ms で、20 枚で 13.0〜17.0 ms、50 枚で 32〜44 ms。120 Hz の 8.33 ms にも 60 Hz の 16.7 ms にも収まらない。libadwaita はこの形、`adw-tab-view.c` 4728〜4741・2217〜2252 行目。Q30 の (b)）。タブを替えるフレームで、離れるタブの絵を取る（1 枚の増分は 0.64〜0.69 ms で収まるが、一覧を閉じている間も絵を持つことになり、Q29 の (a) と両立しない。Q30 の (c)）
  - TabOverview の絵を、一覧の枠の物理 px の大きさに直接描く（枠の大きさは窓の幅で 2〜8 列に替わるたびに変わり（`src/adw-tab-grid.c` 39〜40 行目）、描き直しが要る。画質は測っていない。Q31 の (b)）。ページと同じ大きさで取り、ミップで縮めて描く（PSNR は 26.0〜28.4 dB で最も良いが、1 枚 11.1〜44.2 MB、開いている間 20 枚で 221〜885 MB。Q31 の (c)）
  - TabOverview の絵に、`LayerPool` の層を持ち越す（`LayerPool` は不透明度のグループの層をフレームからフレームへ貸す仕組みで、120 フレーム使わない層を捨て（`src/XylemUI.Rendering.D3D11/LayerPool.cs` 5〜16・33 行目）、上限の 32 MB（`D3D11Renderer.cs` 126 行目）を一覧の絵と分け合うことになる。Q32 の (b)）。絵を持たず、一覧のフレームごとに各ページの部分木を描き直す（GTK 4.18.6 の `GtkWidgetPaintable`、`gtk/gtkwidgetpaintable.c` 79〜110 行目）（20 タブで表示リストを作るだけで 11.4〜11.9 ms、GPU 1.9〜2.4 ms。Q32 の (c)）
  - 設計の PR #1267 の問い A〜I で退けた形（https://github.com/YUKIKEDA/XylemUI/pull/1267#issuecomment-7648334849 ）: 一覧を開いている間、選んだタブの絵を開いた時の 1 回だけにする（Q18 の「選んだタブだけ毎回描く」と食い違う。問い A の (b)）。選んだタブを、部分木が変わったフレームだけ描き直す（Core に部分木ごとの変更の印が無く、新しく足すことになる。libadwaita は子の `invalidate-contents` で描き直す、`src/adw-tab-view.c` 1379〜1382 行目。問い A の (c)）。隠したタブを描くフレームだけ Scope を動かす（費用を測っていない。止めたまま描く形は 1 枚 約 0.96 ms と測った。問い B の (b)）。一度も選んでいないタブを、描くために作る（アプリのコードが走り、1 枚で 5 ms を超え 1.59 MB を割り当てる。問い C の (b)）。絵を 500 × 281 に収めて余白を付ける、または 500 × 281 で切り抜く（中身の区画が 16:9 でない時に、余白か欠けが出る。libadwaita は比から出す、`adw-tab-view.c` 1138〜1160 行目。問い D の (b)・(c)）。開いている間に窓の大きさか倍率が変わっても、開き直すまで絵を替えない（一覧を開いている間ずっと古い絵が出る。libadwaita は描き直す、同 1196〜1220・1231〜1236 行目。問い E の (b)）。開いた時に決めた順のまま描く（スクロールして見えた枠が、後の枠を待つ。問い F の (b)）。1 フレームに決まった枚数（p95 から 3 枚）を描く（1 枚の時間は機械とページで変わる。問い G の (b)）。画像の番号のシグナルをカードの見た目に渡し、見た目の側で描く（どのアプリの見た目も、枠を箱に合わせて描く同じコードを書くことになる。libadwaita も部品の中の `GtkPicture` に描く、`src/adw-tab-thumbnail.c` 599〜601 行目。問い H の (b)）。設計の 3 つ目の PR に回した残り（LC3 の口、Q1・Q19 の試作の計測、Q26、PR #1262 のレビューの残り）も PR #1267 に足す（問い I の (b)）
  - 同じ PR の問い J〜L で退けた形（https://github.com/YUKIKEDA/XylemUI/pull/1267#issuecomment-7648603292 ）: 箱と比の違う絵を、箱に収めて余白を付ける（カードごとに余白が出て、libadwaita の覆う形（`src/adw-tab-view.c` 1001〜1033 行目）と違う。問い J の (b)）。寄せをアプリが決める口を公開の API に足す（libadwaita のページごとの `thumbnail-xalign`・`thumbnail-yalign` に当たり、公開の API が 1 つ増える。問い J の (c)）。絵の要素を役 Image にし、名前を題名にする（題名がカードの ListItem と合わせて 2 度読まれる。問い K の (b)）。大きさが変わった時に古い絵を先に捨て、描き直すまで題名のカードを出す（問い E の「描き直すまでは古い絵を縮めて出す」を変えることになる。問い L の (b)）
  - 設計の PR #1262 の問い 2〜10 で退けた形（2026-12-12 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647053943 ）: 選んだキーが一覧から消えた時に隣を選ぶ（null を持たない行 B3 の規則を当てることになり、アプリの知らないうちにページが替わる。問い 2 の (b)）。隠れた項目のフォーカスを外す（キーボードの利用者が場所を見失う。問い 3 の (b)）。`ScrollState` の範囲を同じフレームの繰り返しに入れない（同じ batch で書く `LayoutSizeState` と 1 フレームずれる。問い 4 の (b)）。BreadcrumbBar の矢印を端で回す（WinUI の `controls/dev/Breadcrumb/BreadcrumbBar.cpp` 441 行目のループは端で終わる。問い 5 の (b)）。PipsPager の日本語名を WinUI の ja-JP の「ポケットベル」にする（意味が違う。問い 6 の (b)）。区分をまたぐ計測をこの PR に試作を入れて出す、または実装でだけ出す（文書の PR にコードが混ざる。Grill の「設計の PR で測る」から外れる。問い 7 の (b)・(c)）。D14 を守って Q26 を取り消す（問い 8 の (b)）。LC3 の口の形をこの PR で書く（この PR が遅れる。問い 9 の (b)）。実装の PR をもっと大きくまとめる（Core と部品の変更が 1 つのレビューに混ざる。問い 10 の (b)）
  - 設計の 3 つ目の PR #1352 の問い 1〜8 で退けた形（2026-12-13 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7668842122 ）: Q1・Q19 の区分をまたぐフレームを、実装の 1 つ目（PR #1283）が本物のコードで測った後に、使い捨ての試作でもう一度測る（試作の数は、同じ場面を本物のコードで測った数より確かでない。問い 1）。PagerControl の文を、実行時に部分（文字と差し込みの番号）の並びにして返し、部品が文字の葉と欄を Row に並べる（文字の葉が分かれ、行の折り返しと選択が文の途中で切れる。問い 2）。`Element` の差し込みの文字列の版を作らない（文字列しか受けない所（a11y の名前やツールチップ）で同じ文を使えなくなる。どの文にも 2 つの版があるという XYLEM140 の規則が、この型だけ成り立たない。問い 3）。`Element` の差し込みを `plural`・`select` の中にも許す（訳が枝ごとに欄を置き忘れても、ビルドで止められない。問い 3）。問い 5・6 は、いくつかの点を 1 つの (a) にまとめていたので、下の問い 5-1〜6-6 に分けて聞き直した（PR のレビューの B-N1）。TabOverview に閉じる口を持たせない（行 B3 の帯で閉じられるタブを、一覧で閉じられない。libadwaita は中のボタンと閉じるボタンで閉じる（`src/adw-tab-grid.c` 2997〜3005 行目、`src/adw-tab-thumbnail.ui` 37〜49 行目）。問い 7）。新しいタブのボタンを、探している間も見せる（libadwaita は隠す、`src/adw-tab-overview.c` 817〜820 行目。問い 8）。中身のスワイプで、ドラッグの間は隣のページの Scope を止めたまま描き、離して進む時に戻す（ドラッグの間に古い中身が出て、離した時に中身が跳ぶ。費用は `commit` に移るだけで和は変わらない、`docs/benchmarks/b5-swipe.md`。WinUI の Pivot と Avalonia の Carousel は生きた隣を見せる。問い 4）
  - 設計の 3 つ目の PR #1352 の問い 9〜19 で退けた形（2026-12-13 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669112768 。問い 3・4・7・8 の (a) は複数の点を 1 つにまとめていたので、代わりの案を示さなかった点を分けて聞き直した、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7669036193 ）: 総数が分からない時の文を、1 つの鍵の中で `select` で分ける（`Element` の差し込みを `select` の中に置けない。問い 9）。欄の a11y の名前を、今のページを入れた文にする（ページを替えるたびに名前が変わり、値と二重に読まれる。WinUI は「Page」、`PagerControl.cpp` 129・140 行目。問い 10）。スワイプをタッチだけにする、またはマウスでも受ける（§7 のスクロールのドラッグと装置がずれる。問い 11）。Avalonia の 0.25 の距離と 800 の速さで進める（§7 の速さの測り方と流す条件を使えない。問い 12）。スワイプを既定で入れる（ページの中のタッチで描く面で、アプリが知らないうちにページが替わる。問い 13）。カードの 1 回目の押下は選ぶだけにする（GTK の `GtkGridView` の既定。TabOverview は libadwaita の形にすると Q18 で決まっている。問い 14）。部品がカードのメニューの項目を持つ（zed の形。帯と一覧で同じ項目をアプリが 1 回で定義できない。問い 15）。カードを別の窓や帯へドラッグする（行 DK1・DD1 が帯で持つ機能の 2 か所目になる。問い 16）。探す欄をふつうの文字の欄にする（支援技術に検索の欄と伝わらない。問い 17）。ボタンの名前を WinUI の "Add New Tab" にする（問い 18）。ボタンのアイコンをテーマが決まった形で描き、口を持たない（行 B3 の `CloseButton` の口と形がずれる。問い 19）
  - 設計の 3 つ目の PR #1352 の問い 5・6 を 1 点ずつに分けた問い 5-1〜6-6（2026-12-13 にオーナーがすべて推奨の (a) を選んだ、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7670888104 。上流の行は WinUI 3f2cbed9 の `controls/dev/NavigationView/` で、記録を書いたエージェントが開いて確かめた）。推奨の理由は、Windows の利用者が知っている WinUI の上の形にそろえることと、左の形との対応（a11y と Tab の止まり、Q9）である
    - 問い 5-1 帯の並び: 決定は WinUI と同じ並びで、「その他」は隠れた項目のすぐ右に置く（`NavigationView.xaml` 227〜280 行目の列の順。メニューは 241 行目の `BottomEdgeAlignedRight` で、ボタンの下に開く）。退けた案は、「その他」を帯の右端に置く CommandBar の形（ボタンの位置は動かないが、隠れた項目から離れ、NavigationView として WinUI と違う）
    - 問い 5-2 下の項目の置き場所: 決定は、帯の右端に主の一覧とは別の一覧として置く（`NavigationView.xaml` 280 行目の `TopFooterMenuItemsHost`、`NavigationView.cpp` 924〜926 行目）。退けた案は、主の一覧の末尾に続ける（左の形の別の一覧（`NavigationView.xaml` 381 行目）との対応が崩れ、一覧ごとに 1 つの Tab の止まり（Q9）を分けられない）
    - 問い 5-3 下の項目のあふれ: 決定は、あふれさせない（`NavigationView.cpp` 4524〜4541 行目は主の一覧の項目だけを移す）。退けた案は、主の項目を移し終えたら下の項目も移す（WinUI と違い、設定やアカウントのような下の項目がいつも帯にあるという形が崩れる）
    - 問い 6-1 見出しを帯に出すか: 決定は、文字のまま出す（`NavigationViewItemHeader.cpp` 67 行目。`TopMode` は余白だけを変える）。退けた案は、上の形では隠す（左の形で読める群の名前が上の形で消える）
    - 問い 6-2 帯の見出しの余白: 決定は `12,0`（`NavigationView_themeresources.xaml` 230 行目）。退けた案は、左の形と同じ `16,0`（同 229 行目。Fluent の上の形の見た目と違う）
    - 問い 6-3 区切りの向き: 決定は、帯では縦、「その他」のメニューでは横（`NavigationViewItemSeparator.cpp` 25〜27 行目）。退けた案は、メニューの中だけに出す（帯の上で群の境が見えない）
    - 問い 6-4 縦の区切りの寸法: 決定は、幅 1、高さ 24、余白 `3,0,4,0`（`NavigationView.xaml` 591〜594 行目、`NavigationView_themeresources.xaml` 224・249 行目）。退けた案は、高さを帯いっぱいにする（Fluent の見た目と違う）
    - 問い 6-5 あふれる時の見出しと区切り: 決定は、項目と同じく並びの順に「その他」へ移す（`NavigationView.cpp` 4524〜4541 行目は型を見ず、添字と幅で選ぶ）。退けた案は、帯に残す（帯の幅を取り続ける）と、帯からもメニューからも消す（メニューの中で群の境と名前が消える）
    - 問い 6-6 見出しと区切りの置き方: 決定は、主の一覧と下の一覧のどちらでも、項目の並びの中のその位置に置く（`NavigationView.xaml` 232 行目の 1 つの `ItemsRepeater` に同じデータで並べる）。退けた案は、主の一覧だけで受ける（左の形では下の一覧にも置けるので、左と上で形が変わる）
  - TabOverview の閉じる口（問い 1〜6-2）。設計の 3 つ目の PR #1352 の問い 7 の答えに作者が足した細部（行 B3 に合わせた作者の提案）を、#1352 の再レビューの注記のとおり点ごとに聞き直した。2026-12-13 にオーナーが 8 問とも推奨の (a) を選んだ（https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7671083554 ）。上流の主な行（WinUI の `TabView.idl` 219 行目、`TabView.xaml` 576 行目、`TabViewItem.cpp` 251〜258・457〜459 行目、libadwaita 1.7.0 の `adw-tab-thumbnail.ui` 38 行目、`adw-tab-grid.c` 3474〜3487・2015〜2016 行目）は、記録を書いたエージェントが開いて確かめた。推奨の理由は、行 B3 の帯の閉じる口と、WinUI と libadwaita の形にそろえることである。下の各問いの退けた案の理由は作者の整理で、オーナーの表と行 B3 の帯から作者がまとめた（オーナーが決めたのは各問いの案である）
    - 問い 1 閉じる口の名前と型: 決定は、行 B3 と同じ `IsClosable`（`Func<T, bool>`）・`CloseRequested`（`Action<T>`）・`CloseButton` で、両方がある時だけ要求を出し、項目を消すのはアプリ（WinUI の `TabView.idl` 219 行目の `IsClosable` と 124 行目の `TabCloseRequested`、libadwaita の `adw_tab_view_close_page`、行 B3 の `TabStripOptions<T>`）。退けた案は、Fluent の `Dismissible`・`DismissRequested`・`DismissIcon`（b）と、Flutter の `onDeleted` の形（c）（どちらも行 B3 の帯の口と名前がそろわない）
    - 問い 2 公開の形: 決定は、`TabOverviewOptions<T>` に 3 つの口を足し、`TabCardLook<T>` に `IReadOnlySignal<bool> IsClosable` と `Element? CloseButton` を渡す（行 B3 の `TabLook<T>` と同じ形。libadwaita のカードもピン留めを `pinned` で持つ）。退けた案は、Tabs の `TabStripOptions<T>` を使い回す（b、libadwaita の形）と、`TabCardLook<T>.IsClosable` を外す（c。行 B3 の `TabLook<T>` と形がずれる。libadwaita のカードも `pinned` を持つ）
    - 問い 3 フォーカスのあるカードの Delete: 決定は、閉じる要求を出し、閉じられない時と口が無い時はキーを祖先へ渡す（行 B3 の帯の Delete）。退けた案は、受けない（b、libadwaita と WinUI の形。帯では Delete で閉じられるタブを、一覧では閉じられない）と、Delete と Backspace の両方で閉じる（c、Fluent v9 の消せる Tag の形。fluentui の `useTag.tsx` 51 行目は Delete と Backspace のどちらでも消す。行 B3 の帯の閉じるキーは Delete だけで、帯とずれる）
    - 問い 4-1 閉じるボタンの Tab: 決定は、止まらず、a11y の木には子の Button として残す（WinUI の `TabView.xaml` 576 行目の `IsTabStop="False"`、libadwaita の `adw-tab-thumbnail.ui` 38 行目の `can-focus` False）。退けた案は、止まる（b、Flutter の Chip と Fluent の InteractionTag の形。WinUI と libadwaita のタブの閉じるボタンと違い、カードごとに Tab の止まりが 1 つ増える）
    - 問い 4-2 閉じるボタンの名前: 決定は、行 B3 と同じ `closeButtonLabel`（「Close」・「閉じる」。Flutter の `closeButtonLabel` の訳）。退けた案は、新しい鍵「Close tab」・「タブを閉じる」（b。WinUI の `Resources.resw` 128〜129 行目の形だが、行 B3 の帯と名前がずれる）
    - 問い 5 閉じられないタブ: 決定は、閉じるボタンを `Hidden` にし、中のボタンと Delete でも要求を出さない（WinUI の `TabViewItem.cpp` 251〜258 行目で Collapsed にし、457〜459 行目で中のボタンでも `IsClosable` を確かめる）。退けた案は、要求は出してアプリが断る（b、libadwaita の形。`IsClosable` を持つ行 B3 の帯と動きがずれる）と、Disabled で見せる（c。WinUI は隠す）
    - 問い 6-1 閉じた後のフォーカス: 決定は、選び直したタブのカードへ動かす（行 B3 の閉じた後のフォーカス。libadwaita の `adw-tab-grid.c` 2015〜2016 行目も、フォーカスのあるタブのページが外れると選んだタブへ動かす）。退けた案は、格子の上の隣のカードへ動かす（b。行 B3 とも libadwaita とも違う）
    - 問い 6-2 一覧の中の Ctrl+F4: 決定は、受けず、Delete で足りるとする（libadwaita の格子と一覧のキーに閉じるキーは無い、`adw-tab-grid.c` 3474〜3487 行目）。退けた案は、選ばれたタブを閉じる（b、行 B3 の Tabs と WinUI の形。libadwaita の格子と一覧には閉じるキーが無く、一覧で閉じるキーは Delete で足りる）
  - 実装の 8 つ目の PR の TabOverview の問い 1〜8 で退けた形（問い 1〜6 は https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7934101357 、問い 7・8 は https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7934141903 ）:
    - 問い 1 絵を取る相手: `child` の中で最初に見つかった Stack から取る（入れ子の時に取り違える）、libadwaita のように引数で渡す（公開の引数が 1 つ増える）
    - 問い 2 列の数とカードの幅: `TabOverviewOptions` に `TileLayout` を足し、アプリが渡せるようにする
    - 問い 3 開いた時のフォーカス: 探す欄へ動かす
    - 問い 4 探す時の比べ方: 今の文化で比べる（Avalonia の AutoCompleteBox、`AutoCompleteBox.cs` 1885〜1887 行目）。ほかの部品と比べ方が分かれる
    - 問い 5 絵の背景: 透明にする（ClearType の文字は、透明の上では正しく混ざらない）
    - 問い 6 タブが 0 個の時の Esc: `CreateTab` を呼んでから閉じる（libadwaita の形）
    - 問い 7 相手が無い時: 例外を投げる（中身を後から作るアプリで使えない）、開かない（libadwaita の形）
    - 問い 8 相手が 2 つ以上ある時: いちばん広いものから取る（窓の幅で相手が替わる）、例外を投げる（本文と横のパネルを一緒に切り替える画面で使えない）
  - 実装の 8 つ目の PR の TabOverview の問い 9（閉じた後の GPU のメモリ、2026-12-22 にオーナーが「放した後に `Flush` を 1 回」に決定、https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947158083 。同じ日の前の答え「絵を放すまでにする」は、誤った測定を前提に聞いたもので無効）で退けた形。数字は、窓を出さずに 20 タブを 60 回開閉した時の増え方で、100・150・200 % の順（`docs/benchmarks/b5-tab-overview.md`。決めた形は 25・44・75 MB で止まり、命令は中央値 0.08〜0.11 ms、最大 0.59 ms）:
    - 放した後に `IDXGIDevice3::Trim` を呼ぶ（13・18・25 MB で止まるが、中央値 0.46〜3.05 ms、最大 9.7 ms かかり、120 Hz の 1 フレーム 8.33 ms を超える）
    - 絵を放すだけにする（開閉の間に 20 フレームを置いても最大 145〜150・280・525 MB まで増える。間を置かないと 238〜245・464〜490・825〜875 MB）
    - 放さずに、次に開く時に使い回す（増え方は `Flush` と同じだが、閉じている間も絵を持ち、Q29 の決定に反する）
  - 実装の 9c（TabOverview の Fluent の見た目）で退けた形（2026-12-23 にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7973513013 と https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7973554787 ）
    - カードを、閉じるボタンを絵の右上に重ねる libadwaita の形（`adw-tab-thumbnail.ui`）にする
    - 選んだタブのカードを、Fluent の選んだ見た目だけで示す、または印を付けない
    - 地を、カードと同じ colorNeutralBackground1 にする
    - 新しいタブのボタンに ＋ だけを出す
    - アプリがカード全体を渡す（`DocumentTabStrip` と同じく、題名とアイコンだけを受け取る）
  - 実装の 9c の残りの見た目で退けた形（2026-12-23 にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/pull/1696#issuecomment-7985422034 と https://github.com/YUKIKEDA/XylemUI/pull/1696#issuecomment-7985566481 ）
    - 閉じるボタンの × を 20 にする（Fluent v9 の Small のアイコンだけのボタン、`useButtonStyles.styles.ts` 526〜529 行目）
    - タブが無い時と見つからない時に、大きなアイコンも出す（libadwaita の `adw-tab-overview.ui` 91〜116 行目）
    - フォーカスの輪をカードの外側に描く（libadwaita の `_tab-view.scss` 171〜173 行目）
    - 画面の端の余白 16 と上下の間 12 を、もっと詰める
    - ハイコントラストの閉じるボタンの枠を、ポインタが乗った時だけ出す（WinUI のタブ、`TabView_themeresources.xaml` 217〜219 行目）
  - 実装の 8 つ目の PR で出た 4 つの選択（2026-12-22 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947738634 ）とアクションの名前（https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947748519 ）で退けた形:
    - 探して選んだタブのカードが無い時に、フォーカスを探す欄に残す
    - 子が入れ替わる動きの間も、まだ用意できていない絵を描く
    - `Flush` を閉じた時だけに限る
    - `CreateTabIcon` の指定を必須にする
    - 動くアクションの名前を `Left`・`Right`・`Up`・`Down` にする
  - スワイプを離して元へ戻り、中身だけができたタブを、選ばれるまで題名のカードのままにする（2026-12-22 にオーナーが絵を出す形に決定、https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7948858948 。題名だけにするのは描く中身が無いためで、このタブには中身がある）
  - `AccessibilityInfo.Current`・`Live`・`Orientation` の名前の無い値を、Platform の層で書かずに捨てるか、検査せずに native へ渡す（AccessKit の `AriaCurrent` などは `#[repr(u8)]` の enum で（`.repos/accesskit` の tag `accesskit_windows-v0.35.2` の `accesskit/src/lib.rs` 537〜546 行目）、範囲の外は Rust の未定義動作になる。捨てる形は、誤った値がアプリに知らされない。実装の 3 つ目でオーナーが init の `ArgumentOutOfRangeException` に決定、https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7650118782 ）
  - `XylemUI.Testing` の `AccessibilityNodeInfo` に `Current` を足さず、テストが Core の internal で読む（公開のテストの API とエージェントが今のページや段を読めない。同じ決定）

Known inconsistency（PR #1262 のレビュー、2026-12-12）:
  BreadcrumbBar の左右（PR の問い 5）と、NavigationView の左の形の上下（P20、PR の問い 1）は、端で回らない。WinUI に合わせた形である（`controls/dev/Breadcrumb/BreadcrumbBar.cpp` 441 行目のループは端で終わり、`NavigationView/NavigationView.cpp` 3282〜3287 行目の `FocusNextDownItem`・`FocusNextUpItem` も端で止まる）。ほかの組は端で回る。行 B1 の RadioGroup（設計書 §13.1 の 362 行目、問い 13）、行 B3 の Tabs・Stepper・SegmentedButton（665・1013・1017・1020 行目）である。Fluent v9 の `NavDrawerBody` と `Breadcrumb` の矢印も回る（`react-nav/library/src/components/NavDrawerBody/useNavDrawerBody.ts` 23〜25 行目、`react-breadcrumb/library/src/components/Breadcrumb/useBreadcrumb.ts` 74〜75 行目の `circular: true`）。問い 5 を聞いた時、(b) の欠点に「行 B3 の帯と同じにならない」と書いたが、B3 の帯は回るので、この理由は誤りだった。決定は WinUI の行に基づく。この訂正を添えて問い直し、2026-12-12 にオーナーが「(a) 回らないままにする」と答えた（https://github.com/YUKIKEDA/XylemUI/pull/1262#issuecomment-7647630891 ）。B1・B3 と Fluent v9 にそろえて回す形（問い直しの (b)）は退けた

Decision（実装の 4 つ目の PR #1394 の問い 1〜10。2026-12-19 にオーナーがすべて推奨のとおりに決定、記録は https://github.com/YUKIKEDA/XylemUI/pull/1394#issuecomment-7845527189 。問い 5 は PR の初めの形を直した）:
  NavigationView の項目の位置と数は、見出しごとの組で数え直す。見出しとその後の項目を役 Group の箱に入れ、箱が数を持つ。最小の形へ移るといつも閉じ、初めの形が細い形か最小の形なら閉じて始め、アプリの初めの false は「利用者が閉じた」に数える。Drawer の子を持たない項目は、`SelectsOnInvoked` が false でも Drawer を閉じる。矢印は端で止まって祖先へ渡す。選択の有無は木全体を先に読んで決める。`Resizable` の区切りはペインをたためる区画にして、ペインの幅を読ませる。帯の子の Flyout は項目を包む役の無い箱に付ける。Flyout の面の見た目の口とペインの状態を look に入れるかは、実装の 9 つ目で決める。`docs/design/13-design-system.md` §13.1「ナビゲーションの組」の「見出しごとの組」と「実装の 4 つ目の細部」に書いた。

Reason:
  WinUI `3f2cbed9` の動きに合わせ、Windows の読み上げとペインの開閉を WinUI の利用者が慣れた形にする。数を入れ物に書くのは、AccessKit が数を入れ物から読むため（accesskit `ce8164b` の `accesskit_consumer/src/node.rs` 629〜641 行目）である。

Rejected:
  - 見出しをまたいで、一覧の全部の項目を 1 つの組として数える（PR #1394 の初めの形）（WinUI の peer は見出しで数を 0 に戻す（`controls/dev/NavigationView/NavigationViewItemAutomationPeer.cpp` 279〜310 行目）。問い 5）
  - 見出しの組の数を、入れ物ではなく各項目の `SizeOfSet` に書く（§4.4.1 は数を入れ物に書き、AccessKit も入れ物から読むので、項目に書いた数は UIA に届かない。問い 5）
  - 最小の形へ移る時、開閉に触らない（最小の形で開いたままだと、幅が狭まった瞬間に Drawer が中身に重なる。WinUI の `UpdateAdaptiveLayout` は最小の形で必ず閉じる、`NavigationView.cpp` 1698〜1701 行目。問い 1）
  - 初めの形が細い形か最小の形でも、`PaneOpen` の初めの値のまま始める（起動した直後に Drawer が開いて中身を覆う。WinUI は初めの非強制の更新で閉じる、同 1679〜1684 行目。問い 2）
  - Drawer の子を持たない項目を、選んだ時だけ閉じる（`SelectsOnInvoked` が false の項目は押しても Drawer が残り、利用者が Esc を押すことになる。WinUI は選択によらず閉じる、同 5390〜5396 行目。問い 3）
  - 端で止まった矢印のキーを、部品が受けて捨てる（祖先のスクロールや外側の部品のキーが働かない。問い 4）
  - 選択の有無を、作った項目だけで決める（閉じた節の中の選択が、節を開くまで「無い」になり、選択が null に書き換わる。WinUI は `SearchEntireTreeForIndexPath` で木全体を探す。問い 6）
  - 区切りの区画を、たためない区画のままにする（区切りが後ろの区画（中身）を主にし、範囲が中身の幅になり、Home が中身を最小にしてペインを最大に広げる。問い 7）
  - 最小の形の開閉のボタンを、中身の上の帯に置く（中身の高さが減り、ペインの無い最小の形で帯だけが残る。WinUI は中身の左上に重ねる。問い 8）
  - 帯の子の Flyout を項目そのものに付ける（Flyout の基点は Flyout が開いている間だけ開いていると読まれ、開いたペインで子を開いた項目が閉じていると読まれる。問い 9）
  - Flyout の面の見た目の口と、ペインの状態を `NavigationItemLook` に入れることを、この PR で決める（Fluent の見た目を作る前に、どの状態が要るか分からない。問い 10）

Decision（Issue #1451。2026-12-19 にオーナーが (a) に決定、記録は https://github.com/YUKIKEDA/XylemUI/issues/1451#issuecomment-7867191304 ）:
  NavigationView の項目は、今のまま SelectionItem と AriaProperties の `current=page` を出し、NVDA 2026.3.2 が「現在のページ」と読まないことを受け入れる。

Reason:
  WinUI 3f2cbed9 は選択だけを出し（`controls/dev/NavigationView/NavigationViewItemAutomationPeer.cpp` 47〜80 行目）、Fluent v9 は `aria-current` を出す（`react-nav/library/src/components/NavItem/useNavItem.ts` 66 行目）。XylemUI は両方を出している。NVDA 2026.3.2 が AriaProperties の `current` を読むのは Edge と Chromium の要素だけで（`source/NVDAObjects/UIA/web.py` 395〜408 行目、`source/NVDAObjects/UIA/__init__.py` 1293〜1345 行目）、XylemUI でも WinUI でも「選択」とだけ読む（設計書 §13.1「ナビゲーションの組」の a11y の「NVDA の読み上げ」）。

Rejected:
  - 名前か ItemStatus に「現在のページ」を足す（WinUI も Fluent v9 も足さない。`current` を読む読み上げソフトでは二重に読まれ、名前に状態が混ざる。Issue #1451 の (b)）
  - FrameworkId などを Chrome に見せかけて、NVDA の `UIAWeb` の道に乗せる（偽りの値で、NVDA のほかの扱いも変わる。Issue #1451 の (c)）

---

Decision（NavigationView と BreadcrumbBar の Fluent の見た目、行 B5 の実装の 9a、2026-12-22 にオーナーが問い 1〜12 を推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7947844816 と https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7948040131 ）:
  左の形は Fluent v9 の react-nav の値、上の形は WinUI の値で描く。細い帯の項目は開いた時と同じ高さ 40 で、見出しも高さを残す。上の帯の印は 600 ms で伸びながら滑る。項目の置き場所は `NavigationItemLook.Placement` の 5 つの値で知らせ、子の Flyout と「その他」の面は `NavigationViewOptions.FlyoutPanel` で包む。面と項目の色は `Fluent.Menu` と同じにする。アイコンは線と塗りの 2 つを受ける。ハイコントラストは、選んだ項目の地を Highlight で塗り、印を地の内側に置く。3 段目より深い項目は 1 段ごとに 36 字下げする。設計書 §13.1「ナビゲーションの組」の「テーマ」。

Reason:
  Q22 の「Fluent v9 を先に写し、無いものだけ WinUI から写す」に沿う。細い帯の高さと見出しは、ペインを開け閉めしても項目が上下に動かないことを優先した。

Rejected:
  - 細い帯の項目を WinUI の寸法（36、アイコン 16、印 3 × 16）にする（問い 1）
  - 上の帯の印を、左の形と同じくその場で現す（問い 2）
  - 行の間を詰めた形を持たない（問い 3）
  - 置き場所を、はい・いいえの知らせ 2 つで渡す（問い 4）
  - 面で包む関数を足さない（問い 5）
  - 選んだ時のアイコンの切り替えをアプリに任せる（問い 6）
  - ハイコントラストで、印に枠を付けるだけにする（Fluent v9 の形。問い 7）
  - パンくずの「…」の一覧に WinUI の専用の色を写す（問い 8）
  - 子の Flyout と「その他」を、左のペインと同じ灰色にする（問い 9）
  - ハイコントラストの印を地の外側に置いたまま、強調色で塗る（問い 10）
  - 細い帯で、見出しを高さごと無くす（WinUI の形。項目が上下に動く。問い 11）
  - 3 段目より深い項目を 1 段ごとに 31 字下げする（WinUI の値。問い 12）

Decision（NavigationView のハイコントラストのホバー、押下、無効。2026-12-23 にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7957332174）:
  ポインタを重ねた項目と押している項目は、地を Highlight で塗る。無効な選択中の項目の印は GrayText にする。

Reason:
  ホバーと押下は WinUI と同じ形である。印は、塗らない地の上で見えなくなるのを避ける（問い 10 と同じ理由）。

Rejected:
  - ホバーと押下で地を塗らない
  - 無効な選択中の項目の印を、WinUI と同じ HighlightText のままにする（地が透明なので、見えないことがある）

Decision（BreadcrumbBar のハイコントラストのホバーと、9a の公開の名前。2026-12-23 にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7957714676）:
  ハイコントラストで重ねた項目は、subtle のボタンと同じく、地を塗って太さ 1 の枠を付ける。`NavigationDensity`・`BreadcrumbSize` の値と、ほかの公開の名前は、設計書 §13.1「ナビゲーションの組」の表のとおりに出す。

Rejected:
  - 重ねた項目の文字の色だけを変える（WinUI の形）
  - 既定の大きさだけを出す

Decision（ペインの 2 つの一覧の高さと線。2026-12-22 にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7954643707）:
  高さの分け方は WinUI と同じで、`PaneFooter` の高さを引く。線は高さを取らず、口の名前は `FooterSeparator`。`ScrollBars` を公開する。

Rejected:
  - 線の口の名前を `FootDivider` にする
  - 線に高さを取らせる（線を出したことで収まらなくなり、消すと収まる高さができる）
  - WinUI の計算のまま、`PaneFooter` の高さを引かない（合計がペインの高さを超え、届かない項目ができる）
  - `ScrollBars` を公開しない

Decision（PipsPager と PagerControl とステータスバーの Fluent の見た目、行 B5 の実装の 9b。2026-12-22 にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7950336670 と https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7955396904 ）:
  今のページの点は既定で文字の色にし、引数でブランドの色に替えられる。ハイコントラストの点は WinUI の形（選んだ点・ホバー・押下は、枠を Highlight で塗って点を HighlightText にする）。ステータスバーは地の色つきで小さい文字。選択欄は、単独の部品 `Fluent.Select` として先に作る。

Rejected:
  - 点の色を選ぶ型の名前を `PipsPagerColor` にする（Fluent v9 の CarouselNav は `appearance` と呼ぶ。2026-12-23 にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7959799728 ）
  - 今のページの点を、文字の色だけ、またはブランドの色だけにする
  - ハイコントラストの点の色を変えず、幅と濃さだけで選択を示す（Fluent v9 に近い形）
  - ハイコントラストで、枠を塗らずに点だけを強調色にする
  - ステータスバーに地の色を付けない、または本文の文字（body1、高さ 29）にする
  - 選択欄を PagerControl の中だけに作る

## メニューとツールバーの組の細部（行 B8）

Decision（設計の PR #1327 の問い 1〜12。2026-12-13 にオーナーがすべて推奨のとおりに選んだ。記録は https://github.com/YUKIKEDA/XylemUI/pull/1327#issuecomment-7665148883 ）:
  CommandBar の項目はデータ（`CommandBarItem`）で受け、部品が帯のボタンとメニューの項目を作る。項目に優先の値（既定 0）を付け、値の小さい項目から隠し、行 B5 の `OverflowKeep` も残す（問い 1'b）。帯は端で回り（行 B5 の BreadcrumbBar と NavigationView は回らないので、Known inconsistency を下に書く）、Tab で入る所は最後にフォーカスした項目。メニューのチェックとラジオは `Signal<bool>` と `Signal<T>` で受ける。パレットは zed の形で名前空間と型を隠し、Core の `focus`・`popup`・`scroll` を既定で隠す。題名は動作の属性で辞書のメッセージを名指す。採点は nucleo の形。最近使った項目は最後に使った順。絵文字は英語の注記でも探し、肌の色は絵文字ごとに選ぶ。メニューバーはデータで書き、窓の中の MenuBar も macOS への書き出しも同じデータから作る。実装の PR は 8 つ。
  答えはオーナーがセッションで選び、エージェントが Issue #1324 と PR #1327 に書き起こした。問い 1・3・7 は、前提に誤りのある版（head afd92c41）で答えを得た。問い 1 は案 a の欠点（行 B5 の `OverflowKeep` に触れていなかった）、問い 3 は行 B5 の前例、問い 7 は 12 巡目の却下との関係を、PR #1327 のレビューの後に直した。問い 1 と問い 3 は直した前提で聞き直し（問い 1' と 3'）、2026-12-13 にオーナーが推奨の 1'b（優先の値を足し、`OverflowKeep` も残す。既定 0）と 3'a（端で回る）を選んだ（[PR #1327 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1327#issuecomment-7666018096)、Issue #1324 にも同じ記録がある）。問い 7 は、規則を読む後の段取りがあるので聞き直していない。

Rejected:
  - 項目ごとのあふれる順を持たず、端から連続して隠す（行 B5 の `OverflowKeep` で「隠さない」は選べるが、値は 2 つ（隠す・隠さない）で、隠す項目の間の順は位置だけで決まる。保存を端に置いて保つと、狭い窓でも残すしかなく、編集の項目より後に隠すとは書けない。WinUI `3f2cbed9` の `DynamicOverflowOrder`（`dxaml/xcp/dxaml/lib/CommandBar_Partial.cpp` 2853〜2918 行目）、Avalonia 12.1.4（`src/Avalonia.Controls/CommandBar/CommandBar.cs` 714〜721 行目）、Fluent v9 `1f59fc2`（`packages/react-components/priority-overflow/src/types.ts` 25〜28 行目）がどれも持つ。問い 1）
  - `OverflowKeep` を優先の値に吸収する（問い 1'b で残すと決めた。例えば最大の値を「隠さない」とする）（行 B5 の NavigationView の選んだ項目と BreadcrumbBar の最後の項目は状態で変わる固定で、シグナルの 2 値で書く方が合う。Fluent v9 も `priority` と別に `pinned` を持つ（`priority-overflow/src/types.ts` 40〜45 行目）。PR #1327 のレビューの B1）
  - あふれる順を WinUI の形（正の値の項目を先に移し、0 の項目は端から）にする（0 と正の値で規則が 2 つになる。問い 1）
  - あふれる順を Avalonia 12.1.4 の形（値の小さい項目を残す）にする（Theme.Fluent の写す元の Fluent v9 と逆の意味になる。問い 1）
  - CommandBar の項目ごとに、帯の要素とメニューの要素の 2 つの関数をアプリが渡す（名前・使えるか・キーの表示が 2 つの形で食い違いうる。書き出しに使えない。問い 2）
  - CommandBar の項目を、置き場所を引数にした 1 つの関数で受ける（WinUI の `IsInOverflow` を引数にした形）（題名が要素の中にあり、書き出しとパレットの題名に使えない。問い 2）
  - 帯の矢印を端で止める（WinUI の `CommandBar_Partial.cpp` 1175 行目）（同じ役 Toolbar の行 B1 の SegmentedButton は回り、Fluent v9 の Toolbar も回る（`packages/react-components/react-toolbar/library/src/components/Toolbar/useToolbar.ts` 145〜149 行目）。問い 3。行 B5 の BreadcrumbBar と NavigationView は WinUI に合わせて止める（上の「Known inconsistency（PR #1262 のレビュー）」）が、CommandBar は役 Toolbar の行 B1 にそろえた）
  - メニューのチェックとラジオを、項目ごとの `IsChecked` と文字の `GroupName` で束ねる（採った形の欠点は、項目ごとの `IsChecked` を読み書きする形が書けないことで、アプリは値のシグナルから読む。WinUI の `controls/dev/RadioMenuFlyoutItem/RadioMenuFlyoutItem.idl` 12〜13 行目、Avalonia 12.1.4 の `src/Avalonia.Controls/MenuItem.cs` 78〜91 行目）（束ねる鍵に型の検査が無く、選んだ値をアプリが項目ごとに読む。問い 4）
  - メニューが名前ごとの値の一覧を持つ（Fluent v9 の `checkedValues`、`packages/react-components/react-menu/library/src/components/MenuList/MenuList.types.ts` 23・47 行目）（値が文字に限られる。問い 4）
  - パレットに外す口を持たない（キーで動く Core の `focus::Next` などが、コマンドとして並ぶ。問い 5）
  - パレットに出す動作に、動作の属性で印を付ける（印を付け忘れた動作が黙って出ない。問い 5）
  - 動作の題名を、アプリがパレットに渡す関数で読む（抜けをビルドで見つけられず、書き出しにも別に渡す。問い 6）
  - 動作の題名の ARB の鍵を、動作の名前から決める規約にする（動作の名前を変えると、題名が黙って人の読める形に落ちる。問い 6）
  - あいまい検索の採点を zed v1.25.3 の `fuzzy` crate の形にする（12 巡目が退けた「nucleo のライブラリを使う」とは別で、採った形は nucleo の採点規則を自前のコードに写すもので、ライブラリには頼らない）（`crates/fuzzy/src/matcher.rs` 8〜10・73 行目）（zed の今のパレットは nucleo を使う（`crates/command_palette/src/command_palette.rs` 618〜627 行目）。問い 7）
  - 最近使った項目を使った回数の順に並べる（使い始めた操作がなかなか上に来ない。zed v1.25.3 も使った時刻を先に比べる（`command_palette.rs` 218〜222 行目）。問い 8）
  - パレットの候補を、画面に出す題名だけに照らす（日本語の題名の動作を、IME を切り替えないと探せない。VS Code は訳した題名と英語の題名の両方に照らす（`commandsQuickAccess.ts` 94〜104 行目）。設計の PR #1562 の問い 13-5、https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7948838544 ）
  - 長さの減点を zed と同じ UTF-8 のバイト数で数える（かなと漢字が 1 字 3 になり、日本語の題名だけが重く減点される。問い 13-1）
  - 同じ点の項目を zed と同じ名前の逆順に並べる（zed の `Ord` の比べ方と並びの反転が重なった結果で、意図した順と読めない。問い 13-2）
  - nucleo の 1 字の問いの癖（ASCII でない字を含む候補で、前の字の種類を合った字の所でしか読み直さない）を写す（`ça a` の 2 つ目の `a` が語の頭の加点を失う。問い 13-4）
  - パレットをほかのダイアログと同じく窓の中央に開く（zed は上寄せ（`modal_layer.rs` 317 行目の `top_20()`）で、打つ間に一覧が伸びても欄が動かない。問い 13-7）
  - 行を選んだ時に、動作を配ってから閉じる（動作がダイアログの中のノードから配られ、`CanDispatch` で絞った相手と違うノードが受けることがある。問い 13-7）
  - 一覧の上下キーを、zed のピッカーと同じく端で反対の端へ回す（`crates/picker/src/picker.rs` 923・950 行目。XylemUI の候補の一覧は端で止まり、規則を 1 つにする。問い 13-8）
  - 合う動作が無い時の専用の文 `commandPaletteNoMatches` を足す（同じ意味の `noResultsFound` が既にある。問い 13-9）
  - パレットの欄に zed の文 "Execute a command..." を出す（問い 13-9）
  - パレットの行に、題名と動作を固定の値で渡す（打って候補が変わるたびに行を作り直し、1 打の割り当てが 0 にならない。合った字の位置も渡さないので、強調を見た目の側で作れない。https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7949304971 ）
  - パレットの行の値を、行全体の 1 つのシグナルで渡す（選んでいるかだけが変わっても、行のすべての値を読み直す。同じコメント）
  - 合った字の位置を、1 打ごとに新しい一覧で渡す（1 打の割り当てが 0 にならない）。同じ一覧を書き換えて、ふつうの比べ方のシグナルに入れる（同じ物は等しいので、題名が同じで位置だけが変わった時に、強調が追いつかない）
  - アクセントの正規化を `string.Normalize(NormalizationForm.FormD)` で行う（`InvariantGlobalization` の下では ASCII でない字を分けず、`fe` が `café` に合わない。https://github.com/YUKIKEDA/XylemUI/pull/1562#issuecomment-7949145773 ）
  - パレットの検索でアクセントを区別する、または正規化のために `InvariantGlobalization` を変える（オーナーが、表を作る案を選んだ。同じコメント）
  - 絵文字を今の言語の注記だけで探す（訳の短い言語で見つからない絵文字が出る。英語の注記は行 LC4 の言語として同梱するので、両方で探してもデータは増えない。GTK 4.18.6 も両方で探す（`gtk/gtkemojichooser.c` 911〜917 行目）。問い 9）
  - 絵文字の肌の色を部品全体で 1 つ選ぶ、または違いを出さない（絵文字ごとに変えられない。GTK 4.18.6 は絵文字ごとに出す（`gtkemojichooser.c` 497〜531 行目）。問い 10）
  - 描けない絵文字も一覧に出す（Windows の国の旗が「JP」のような 2 文字に、フォントに無い絵文字が四角になる。GTK 4.18.6 も出さない（`gtkemojichooser.c` 610〜616 行目）。Issue #1324 の「描けない絵文字」）
  - 絵文字の検索で、どの文字でも語の始まりだけに合わせる（GTK 4.18.6 の `match_tokens`、`gtkemojichooser.c` 852〜876 行目）（日本語の名前は語を空白で分けないので、「振る」で「手を振る」が見つからない。Issue #1324 の「絵文字の検索の合わせ方」）
  - 絵文字の組を `emoji-test.txt` のとおり 9 組にする（最初の 2 組を別々に指す各言語の名前が CLDR に無く、英語のままになるか、手で訳すことになる。Issue #1324 の「絵文字の一覧の組と見出し」）
  - 選んだ絵文字を、すぐに「最近使ったもの」へ載せる（GTK 4.18.6 の `gtkemojichooser.c` 446〜447 行目）（一覧を開いたまま続けて選ぶと、並びがずれて、見えていたものと違う絵文字を押しうる。Issue #1324）
  - macOS への書き出しを、今の要素の MenuBar から a11y の名前で読む（名前が中身の文字をたたんだもので、題名として正しいとは限らない。問い 11）
  - 窓の中のメニューと OS のメニューを別の型で持つ（Flutter 3.47.8 の `PlatformMenuBar`、`packages/flutter/lib/src/widgets/platform_menu_bar.dart` 453 行目。Avalonia 12.1.4 の `NativeMenu`、`src/Avalonia.Controls/NativeMenu.cs` 10 行目）（アプリが同じメニューを 2 回書く。zed v1.25.3 は 1 つのデータから両方を作る（`crates/gpui/src/platform/app_menu.rs` 4〜12・76〜107 行目、`crates/title_bar/src/application_menu.rs` 55・126〜147 行目）。問い 11）
  - 実装の PR を 4 つにまとめる（待つ行がそれぞれ違い、まとめると一番遅い行まで出せない。問い 12）
  - Theme.Fluent のメニューの項目の押下を、ハイコントラストでも明・暗と同じトークン `colorNeutralBackground1Pressed` にする（Fluent v9 `1f59fc2` は forced colors の中で `:hover` だけを Highlight にし（`packages/react-components/react-menu/library/src/components/MenuItem/useMenuItemStyles.styles.ts` 72〜83 行目）、`:hover:active` の色を forced colors で書いていない（同 62〜69 行目）ので、押している間もホバーの Highlight が続くと読む。押下は Highlight と HighlightText にすると、2026-12-13 に PR #1354 でオーナーが決定。採った形は、押下の色もハイコントラストの色の組（Highlight と HighlightText）の中に収まり、利用者が選んだ強制色から外れない。退けた形は、押している間だけトークンの色が出て、強制色から外れる。https://github.com/YUKIKEDA/XylemUI/pull/1354#issuecomment-7668980799 ）
  - CommandBar の「その他」のメニューの幅を WinUI の 160〜480 にする（microsoft-ui-xaml `3f2cbed9` の `controls/dev/CommonStyles/CommandBar_themeresources.xaml` 5・7 行目。タッチの最小 240 と高さの上限 198 も付く）（Theme.Fluent の写す元は Fluent v9 で、ほかのメニューの面（138〜300）と幅がそろわなくなる。行 B8 の実装の 3 つ目の問い A。2026-12-19 にオーナーが推奨の a（Fluent v9 の 138〜300）を選んだ。記録は https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7847659965 ）
  - どの項目を隠したかを、`OverflowState` に「何番目の子を隠したか」を読む口（`IsHidden(int)`）を足して読む（隠す数が変わらないまま隠す子が入れ替わると、`HiddenCount` が変わらず知らせが来ない。知らせるには版の番号が別に要る。採った子ごとの `IReadOnlySignal<bool>` は、WinUI の `ICommandBarElement.IsInOverflow`（`dxaml/xcp/dxaml/idl/winrt/controls/microsoft.ui.xaml.controls.controls2.idl` 633 行目）と Fluent v9 の `useIsOverflowItemVisible` と同じ形である。採った形の欠点は、子ごとに状態の型を 1 つ作ることである。同じ問い B-1）
  - 優先の値をシグナルで受ける（値を変える用途が WinUI の `DynamicOverflowOrder`（同 634 行目）にも Fluent v9 の `priority` にも無く、layout が読む印へ写す Effect が項目ごとに要る。同じ問い B-2）
  - 優先の値が同じ項目を、WinUI の形でまとめて隠す（microsoft-ui-xaml `3f2cbed9` の `dxaml/xcp/dxaml/lib/CommandBar_Partial.cpp` 2984〜3026 行目は、同じ値の項目を、収まった後も同じループで移し続ける。Learn の `AppBarButton.DynamicOverflowOrder` のページも「Elements with the same value move in and out of the overflow area at the same time.」と書く）（1 つずつ隠せば収まる幅でも、組の全部が隠れる。Fluent v9 `1f59fc2` の `packages/react-components/priority-overflow/src/overflowManager.ts` 93〜96 行目と Avalonia 12.1.4 の `src/Avalonia.Controls/CommandBar/CommandBar.cs` 719〜721 行目は、端から 1 つずつ隠す。採った形の欠点は、同じ値の組がいっしょに出入りすると書けないことである。B8 の残り 1 の問い 2。2026-12-21 にオーナーがセッションで推奨を選んだ。記録は https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7905026486 ）
  - 区切り（`CommandBarSeparator`）にも優先の値を効かせる（WinUI の `AppBarSeparator` は値を持ち（Learn の例は `appBarSeparator1.DynamicOverflowOrder = 2`）、動かす項目の前後の区切りも一緒に移す（`CommandBar_Partial.cpp` 3007〜3017 行目））（区切りを出すかが、両隣の項目と自分の値の 2 つの規則で決まる。Avalonia の `TrimOrphanedSeparatorsFromVisibleCommands`（`CommandBar.cs` 884 行目から）と Fluent v9 の divider（`overflowManager.ts` 139〜158 行目）は、両隣の項目だけで決める。採った形では、`CommandBarSeparator` が受け継ぐ `OverflowPriority` が効かず、そのことを XML doc に書く。同じ問い 3）
  - 区切りに付けた `OverflowKeep` を効かせ、区切りを「隠さない」項目として扱う（行 B8 の実装の 3 つ目までの layout がそうしていた。`LayoutEngine.FlexOverflow.cs` の `DecideByPriority` は、区切りの印より先に「隠さない」の印を見ていた）（両隣の項目が隠れても区切りだけが残り、区切りが項目の幅を取る。問い 3 で決めた「両隣に見えている項目がある時だけ見せる」と食い違う。採った形の欠点は、区切りをいつも見せる書き方が無いことである。2026-12-21 にオーナーがセッションで推奨の「区切りでは効かせない」を選んだ。記録は https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7906157425 ）

Decision（動作の題名の細部。2026-12-22 にオーナーが 4 つとも推奨のとおりに決定。記録は https://github.com/YUKIKEDA/XylemUI/pull/1561#issuecomment-7948746984 ）:
  同じアセンブリの辞書に無いメッセージと、差し込みの要るメッセージの誤りは、C# のコンパイラに任せる（CS0117 と CS0428）。XYLEM033〜035 はビルドの誤りにする。人の読める形の頭に空白を入れない。口は `ActionRegistry.Title<TAction>(Func<string>)` と `ActionRegistry.TitleOf(string)` にする（§13.1「コマンドパレット」の「題名」。前者は Issue #1604 で、総称でない `Title(Type, Func<string>)` に変えた）。下の退けた理由は、記録に無いのでエージェントが書いた

Rejected:
  - 動作の表の生成器が雛形の ARB を自分で読み、同じアセンブリの誤りも属性の所に自前の番号で出す（メッセージの鍵からメンバーの名前を作る規則を、2 つの生成器が持つことになる）
  - XYLEM033〜035 を警告にする（題名が黙って人の読める形に落ちたアプリを出荷できる）
  - 同じ単純名の辞書が 2 つ以上あって決まらない時（XYLEM036）と、書いた名前の辞書が見つからない時（XYLEM034）を、警告にする（警告は見落としやすく、題名が人の読める形に落ちる。同じ日にオーナーがどちらもエラーに決定。記録は https://github.com/YUKIKEDA/XylemUI/pull/1561#issuecomment-7951478859 ）
  - 大文字で始まる名前の頭に空白を 1 つ入れる（題名の頭がほかの項目とそろわない）
  - `ActionRegistry.Register` に題名の引数を足す（題名の無い動作も通る登録の口が、題名を受ける形になる）

Known inconsistency（PR #1327 のレビューの B4、2026-12-13）:
  CommandBar の帯の左右（問い 3）は端で回り、行 B5 の BreadcrumbBar の左右と NavigationView の左の形の上下は端で回らない（上の「Known inconsistency（PR #1262 のレビュー）」）。CommandBar は役 Toolbar で、同じ役の行 B1 の SegmentedButton と Fluent v9 の Toolbar に合わせた。問い 3 を聞いた時、推奨は行 B5 の前例を引いていなかった。b（WinUI に合わせて止める）を採れば行 B5 と同じになるが、同じ役 Toolbar の SegmentedButton と食い違う。CommandBarFlyout の左右は WinUI と同じく端で止め、上下は回す（提案。WinUI の `CommandBarFlyout/CommandBarFlyoutCommandBar.cpp` 1215〜1219 行目）。

---

## ページの積み重ね（行 NS1）

Decision（行 NS1 の Grill の 1 巡目、2026-12-13。オーナーが 12 の問いすべてを推奨のとおりに決定。記録は Issue #1325 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665019495 で、エージェントの書き起こし。PR #1328 のレビューで問い直した問 13〜16 も同じ日に推奨のとおりに決定。記録は https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665329032 。2 つの記録が書き起こしのとおりだという確認はエージェントの申告で、オーナーが申告の形で足りると決めた。束ねた問 16 を分けた問 17〜21 も同じ日に推奨のとおりに決定。記録は https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665555556 ）:
  ページの一覧を `Signal<IReadOnlyList<T>>` で受け、行 B3 の `Stack` の上に作る。下のページは隠して Scope を止めて保つ。Alt+←・`Key.BrowserBack`・マウスの XButton1 で戻り、進む履歴は持たない。戻るボタンは別の部品 `BackButton` で、戻れない時は見せたまま使えない。ページは戻るのを止める口を持ち、結果は返さない。フォーカスは進むと中へ、戻ると元へ移す。入れ子では最も近い PageStack が受け、一覧が 1 つなら外へ渡す。止める口が止めた時は、その関数を呼んで外へは渡さない（問 13）。止めている間も戻るボタンは使え、押すと止めた口の関数を呼ぶ（問 14）。ページの外の戻るボタンは、アプリが作る `PageStackLink` で PageStack とつなぐ（問 15）。進むか戻るかは Flutter の `DefaultTransitionDelegate` と同じに見分け、並び替えだけなら動かない（問 17）。最初に見せるページはフォーカスを取らない（問 18）。実装は 4 つの PR に分ける（問 19）。公開の名前は `PageStack`・`GuardBack`・`BackButton`・`PushMotion`／`PopMotion`・`pagestack::GoBack`・文脈 `PageStack`・キー `back`・`PageStackLink`（問 20）。空の一覧は何も見せず戻れない（問 21）。動きは進むと戻るで別々に受け、PageStack は a11y の役を持たない（§13.1「ページの積み重ね」）。

Rejected:
  - 命令の形の `PushAsync`・`PopAsync`、または宣言と命令の両方を出す（Avalonia 12.1.4 の `src/Avalonia.Controls/Page/NavigationPage.cs` 892・953 行目、Flutter 3.47.8 の `Navigator.push`、`packages/flutter/lib/src/widgets/navigator.dart` 2336 行目）（履歴が部品の中に隠れ、NavigationView の選択と違う持ち方になる。保存と復元に別の口が要る。問 1）
  - 下のページを捨てて、戻る時に作り直す、またはページごとに選ばせる（WinUI の Frame の既定、`dxaml/xcp/dxaml/lib/NavigationCache.cpp` 79・102 行目）（戻るとスクロールや入力の途中が失われる。行 B3 の `Stack` が隠して止める形をすでに持つ。問 2）
  - 戻る入力を Alt+← だけにする、または Backspace を足す（マウスの戻るボタンとブラウザーの戻るキーが効かない。Backspace は文字の入力と衝突する。問 3）
  - 進む履歴を持つ（WinUI の `Frame_Partial.cpp` 278 行目の `GoForwardImpl`）（ページの積み重ねは閲覧の履歴ではない。Flutter の Navigator と Avalonia の NavigationPage も持たない。問 4）
  - PageStack が戻るボタンと題の帯を持つ（Avalonia の `PART_NavigationBar`・`PART_BackButton`、`NavigationPage.cs` 25〜26 行目）（NavigationView の `PaneHeader` に置けなくなる。帯の形をアプリが変えられない。問 5）
  - 戻れない時に戻るボタンを隠す、または設定にする（Flutter の `packages/flutter/lib/src/material/app_bar.dart` 1013 行目、Avalonia の `NavigationPage.cs` 2065〜2067 行目）（隠すと題や周りの部品の位置が動く。NavigationView と並べた時に WinUI と違う見え方になる。問 6）
  - 戻るのを止める口を、移る前のイベントで取り消す形にする、または持たない（Avalonia の `NavigatingFromEventArgs.Cancel`、`NavigationPage.cs` 905〜908 行目）（持たなければ、保存していない入力を失う。イベントの形は、今戻れるかを前もって渡せない。理由はこの PR で足した推論で、上流では確かめていない。問 7）
  - 進むと `Task<T?>` を返し、戻る時の値で終える（Flutter の `Navigator.push` と `pop`、`navigator.dart` 2336・2806 行目）（宣言の形では、一覧をアプリが書くので、結果もアプリの状態で持てる。問 8）
  - 進むと戻るでフォーカスを移さない（キーボードの利用者が、見えない下のページにフォーカスを残す。理由はこの PR で足した推論で、上流では確かめていない。問 9）
  - 入れ子で最も近い PageStack だけが受ける（Flutter の `maybePop`、`navigator.dart` 2756〜2757 行目）（内の PageStack が根のページの時、外へ戻れない。理由はこの PR で足した推論で、上流では確かめていない。問 10）
  - 進むと戻るで同じ 1 つの動きにする（Fluent と WinUI のページの遷移は、向きで動きが違う。理由はこの PR で足したもので、上流では確かめていない。問 11）
  - 止める口が止めた時に、外の PageStack へ渡す、または関数を呼んだうえで外へも渡す（問 10 の答えの元の文言）（内のページが保存していない入力を理由に止めている間に外が戻り、内のページごと入力が失われる。Flutter の `maybePop` は止めた時に消費する、`packages/flutter/lib/src/widgets/navigator.dart` 5611〜5613 行目。問 13）
  - 止めている間は戻るボタンを使えない状態にする（WinUI の `IsBackEnabled`、`controls/dev/NavigationView/NavigationView.idl` 246 行目）（利用者が、止めた理由を聞くダイアログを出せない。Flutter の `BackButton` は止めていても使える、`material/action_buttons.dart` 189・196 行目。問 14）
  - ページの外の戻るボタンを、Context だけで探す、または Context を広く置く包み `PageStackScope` を足す（Context だけでは NavigationView の `PaneHeader` に置けない。包みは、アプリの木の形を PageStack のために変えさせる。理由はこの PR で足した推論で、上流では確かめていない。問 15）
  - 進むか戻るかを、新しい最後のページが前の一覧にあったかだけで決める、一覧の長さで決める、またはアプリが向きを渡す（前の 2 つは、並び替えや「[a,b,c] から [a,d]」で Flutter と違う動きになる。向きを渡す形は API が 1 つ増える。Flutter は `packages/flutter/lib/src/widgets/navigator.dart` 1228〜1229・1261〜1262 行目。問 17）
  - 最初に見せるページがフォーカスを取る（ほかの場所のフォーカスを奪うことがある。Flutter の `didAdd` の `setFirstFocus` は、囲む FocusScope にフォーカスがある時だけ効く、`packages/flutter/lib/src/widgets/routes.dart` 1697〜1700 行目。問 18）
  - 実装を Issue の元の 3 つ（PageStack と `GuardBack` とキー、BackButton と文言、Fluent）、または Primitives 1 つと Fluent 1 つに分ける（止める口と戻るボタンを別々にレビューできない。問 19）
  - 名前を Flutter・Avalonia・WinUI に合わせる（`Navigator`・`NavigationPage`・`Frame`、`PopScope`、`ForwardMotion`／`BackMotion`、`pagestack::Pop`、キー `browserback`、`PageStackController`）（Primitives の `Stack` と zed のキーの名前に合わせた形を選んだ。問 20）
  - 空の一覧を誤りとして報告する（Flutter の `navigator.dart` 3807 行目）（行 B3 の `Stack` は選んだキーが無ければ何も見せず、NavigationView の中身を空にする場面で落ちない。問 21）
  - 戻るキーの割り当てを 0 にするため、使い回す一覧のビューの型を足す（アプリが持つ古い一覧の中身が変わり、一覧を値として持つ約束が崩れる。オーナーが推奨の (a) を選んだ。https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7665903039 。例外は Issue #1343）
  - ページの変化をライブリージョンで読ませる（フォーカスの移動で新しいページが読まれ、2 回読まれる。理由はこの PR で足した推論で、上流では確かめていない。問 12）

Decision（実装の PR #1395 の問い 1・2、2026-12-19。オーナーがどちらも推奨のとおりに決定。記録は https://github.com/YUKIKEDA/XylemUI/pull/1395#issuecomment-7845527976 ）:
  1 つの `PageStackLink` を持つ PageStack が同時に 2 つ以上ある時は、最後に作ったものが持ち、それが捨てられると、残りのうち最後に作ったものが持ち直す。戻るボタンは文言 `backButtonTooltip`（"Back"／「戻る」）をツールチップに出す（§13.1「ページの積み重ね」の「戻るボタン」）。

Rejected:
  - 1 つのリンクを持つ 2 つ目の PageStack を例外にする（Flutter 3.47.8 の GlobalKey の重複、`packages/flutter/lib/src/widgets/framework.dart` 3248〜3254 行目）（`Show` と行 B3 の `Stack` は新しい部分を作ってから古い部分を捨てる、`src/XylemUI.Core/Elements/ShowBlock.cs` の `Build`。差し替えるだけで例外になる。問い 1）
  - 戻るボタンにツールチップを出さず、名前だけにする（WinUI は `controls/dev/NavigationView/Strings/en-us/Resources.resw` 144〜146 行目の `NavigationBackButtonToolTip` を、Flutter は `packages/flutter/lib/src/material/action_buttons.dart` 54 行目の `tooltip` を出す。問い 2）

Decision（行 NS1 の 4 つ目の PR（Theme.Fluent）の問い 1〜3、2026-12-19。オーナーがすべて推奨の (a) に決定。記録は https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7857330288 ）:
  戻るボタンは Fluent v9 の `Hamburger` の形（透明、アイコンだけ、Medium の 32 × 32、`ArrowLeft20Filled`）にする。動きは、進む時が `ShowMotion.FadeSlide(0, 140, durationSlow, curveDecelerateMax)`、戻る時が `ShowMotion.Fade(durationSlow, curveDecelerateMax)` で、WinUI の 150 ms の出る動きと待ちは写さない。入口は `Fluent.PageStack` と `Fluent.BackButton` である（§13.1「ページの積み重ね」の「Fluent の見た目と動き」）。

Rejected:
  - 戻るボタンを subtle の見た目と `ArrowLeft20Regular` にする（Fluent v9 のナビゲーションの部品の戻る形は `Hamburger` で、`react-nav/library/src/components/Hamburger/useHamburger.tsx` 18 行目が transparent で 20 の filled のアイコンだけを渡す。問い 1 の (b)）
  - 戻るボタンを WinUI の `NavigationBackButton` の形（40 × 36、グリフ 16）にする（`controls/dev/NavigationView/NavigationBackButton.xaml` 6〜18 行目、`NavigationBackButton_themeresources.xaml` 5・14・15 行目）（Fluent のアイコンに `ArrowLeft16` が無く、テーマのほかのボタンの大きさとも合わない。問い 1 の (c)）
  - Core の `ShowMotion` に待ちと出る時の値を足し、WinUI の出るページの 150 ms と入るページの待ちを写す（`dxaml/phone/lib/ThemeTransitions.cpp` 3179〜3186 行目）（Core の設計の PR が先に要り、行 NS1 の中で終わらない。問い 2 の (b)。後に設計の PR #1409 の問い 5 で、出の時間は §2.14「`ShowMotion` を広げる」（行 B7）で Core に足し、入りの遅れは行 NS1 の PR で足して、150 ms を行 NS1 の次の PR で写すと決まった。https://github.com/YUKIKEDA/XylemUI/pull/1409#issuecomment-7858047461 ）
  - 動きの値だけを `FluentMotions` に出し、アプリが `PageStackOptions` を組む（アプリごとに組み方がずれ、テーマの部品の入口がほかの部品と揃わない。問い 3 の (b)）

Decision（行 NS1 の 5 つ目の PR の問い 1〜3、2026-12-19。オーナーがすべて推奨のとおりに決定。記録は https://github.com/YUKIKEDA/XylemUI/issues/1325#issuecomment-7859996020 。前の 4 つ目の PR の問い 2 の (a)（150 ms を写さない）は、設計の PR #1409 の問い 5（https://github.com/YUKIKEDA/XylemUI/pull/1409#issuecomment-7858047461 ）で置き換わった）:
  WinUI の 150 ms を写す。進む時は `PushMotion` に `.Exit(durationFast, (0.7, 0, 1, 0.5))` を付け、見えていたページが 150 ms で出てから新しいページが入る。戻る時は、下のページが `PageStackOptions.PopDelay`（Fluent では durationFast）だけ待ってから入る。不透明度とずれを別々に動かす口は足さず、WinUI との違いを設計に書く。戻る時の去るページの 150 ms の滑りは写さない（§13.1「ページの積み重ね」の「Fluent の見た目と動き」）。

Rejected:
  - 入りの遅れを行 B3 の `StackOptions` に一般の口として足す（Stack はタブやステッパーとも共有していて、広げる範囲が大きい。問い 1）
  - 不透明度とずれに別々の時間と曲線を持つ口を足し、進む時の去るページを不透明度だけで消し、入るページの不透明度を 150 ms で跳ばす WinUI の形まで写す（`dxaml/phone/lib/ThemeTransitions.cpp` 3193〜3207 行目）（口が 1 つの部品のために増える。問い 2）
  - 戻る時に、取り除いたページを出る間だけ残し、WinUI の 150 ms の滑り（同じファイルの 3208〜3216 行目）を写す（取り除いたページの Scope をすぐ捨てる問 17 を変えることになる。問い 3）

---

## 状態と知らせの組の細部（行 B6）

Decision（設計の PR #1303 の問い 1〜18。2026-12-13 にオーナーがすべて推奨の (a) に決定、https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744 ）:
  通知の既定の表示時間は OS の設定（Windows の `SPI_GETMESSAGEDURATION`。読めない時は 5 秒）。止めた後の再開では最低 800 ms を残し、窓が非アクティブの間と、モーダルの後ろにある間は時間を止める。置き場所の既定は右下。開く口は `Toasts.Use()` の `ToastHost.Show`。同じ `Key` の通知は足さない。重さ `InfoSeverity` を InfoBar と共有し、警告は Alert、成功は Status。操作を走らせる既定のキーは足さない。進み具合は `ProgressState` を持ち、不定・一時停止・誤りを名前の前の文言で知らせる。Meter は範囲と Low・High・Optimum を持つ。TeachingTip は対象の無い形を持ち、役は Dialog（Modal なし）。進み具合のダイアログは `DialogHost.ProgressAsync` で、待たずに開く。実装の PR は 6 つ。設計書 §13.1「状態と知らせの組」、§6.0 の `IPlatformSettings.MessageDuration`、§7.3「ポップアップの 3 つの種類」。

Reason:
  WinUI `3f2cbed9`、Fluent v9 `1f59fc2`、Avalonia 12.1.4、Flutter 3.47.8、zed v1.25.3、GTK 4.18.6、Qt v6.12.1 の形を、読み上げ（UIA の役とライブリージョン）、通知を読む時間の利用者の設定（WCAG 2.2 の 2.2.1）、見えるものと操作できるものの一致（§7.3）で比べた。各問いの行は設計書の節と PR #1303 の本文にある。

Rejected:
  - 通知の既定の表示時間を決まった値にする: Fluent v9 の 3 秒（`react-toast/library/src/state/vanilla/createToaster.ts` 30 行目）、Flutter の 4 秒（`material/snack_bar.dart` 29 行目）、zed の 10 秒（`crates/workspace/src/toast_layer.rs` 15 行目）（OS の「通知を表示する時間」は、読むのに時間の要る利用者のための設定で、決まった値はそれを無視する。WinUI の ToolTip もこの設定を読む、`dxaml/xcp/dxaml/lib/ToolTipService_Partial.cpp` 449〜459 行目。問い 1 の (b)〜(d)）
  - 再開した時に残りの時間のまま続ける（ポインタを離した直後に消えて読み終えられない。zed は `MINIMUM_RESUME_DURATION` で 800 ms を残す、`toast_layer.rs` 16 行目。問い 2 の (b)）
  - 窓が非アクティブの間も時間を進める（Fluent v9 の既定 `pauseOnWindowBlur: false`、`createToaster.ts` 28 行目。Flutter と zed も止めない）（利用者が別の窓にいる間に消え、読む機会が無い。問い 3 の (b)）
  - モーダルの中から出した通知をモーダルの層に置く、または通知をいつもモーダルより手前に置く（手前に置くと、見えるのに操作できない通知になり、§7.3「重なり」の見えるものと操作できるものを一致させる規則と合わない。Flutter も、SnackBar の時間を Scaffold の route が一番上の間だけ数える、`material/scaffold.dart` 616〜627 行目。問い 4 の (b)・(c)）
  - 置き場所の既定を下の中央（zed、`toast_layer.rs` 232〜240 行目）か右上（Avalonia、`Notifications/WindowNotificationManager.cs` 29〜30 行目）にする（テーマの Fluent v9 の既定 `bottom-end` と合わない。どれも `ToastHostOptions.Placement` で選べる。問い 5 の (b)・(c)）
  - 通知を宣言の形 `Toast(Signal<bool> isOpen, …)` にする（置いた部品どうしで、窓に 1 つの待ち行列を共有できない。問い 6 の (b)）
  - 同じキーの通知の中身を置き換える（Fluent v9 の `updateToast`、`createToaster.ts` 75〜84 行目）、またはキーを持たない（キーが無いと、同じ誤りを繰り返し出すたびに 1 つずつ出す待ち行列が伸びる。Fluent v9 は同じ `toastId` の通知を足さない、`createToaster.ts` 105〜110 行目。問い 7 の (b)・(c)）
  - 通知に重さを持たせず、いつも Status にする（Flutter の SnackBar はライブリージョンの真偽だけ、`material/snack_bar.dart` 828〜830 行目）（InfoBar と同じ重さの規則（問い 9）を通知に当てられない。Fluent v9 の Toast は `intent` を持つ、`useToastContainer.ts` 14〜19 行目。問い 8 の (b)）
  - 警告と成功をどちらも Status にする、または情報だけを Status にする（Fluent v9。`react-message-bar/library/src/components/MessageBar/useMessageBar.ts` 22〜23 行目、`react-toast/library/src/components/ToastContainer/useToastContainer.ts` 14〜19 行目）（WinUI の InfoBar は誤りと警告を `ImportantAll`、情報と成功を `CurrentThenMostRecent` で知らせる、`controls/dev/InfoBar/InfoBarAutomationPeer.cpp` 45〜56 行目。問い 9 の (b)・(c)）
  - 通知の操作を走らせる既定のキーに zed の `shift-alt-enter` を足す（`assets/keymaps/default-windows.json` 654 行目）（中へは §7.3 の Tab と F6 で入れる。既定の行を増やすと、アプリのキーと重なりうる。問い 10 の (b)）
  - 進み具合に一時停止と誤りの状態を持たせない（色だけでは読み上げに伝わらない。WinUI の ProgressBar は `ShowPaused`・`ShowError` を名前に出す、`controls/dev/ProgressBar/ProgressBarAutomationPeer.cpp` 42〜63 行目。問い 11 の (b)）
  - 不定の時に `Range` を書かないだけにする（Fluent v9、`react-progress/library/src/components/ProgressBar/useProgressBar.tsx` 83〜85 行目）（役と名前だけが読まれ、不定であることが伝わらないと見ている。Narrator では未確認で、確かめることは行 B6 に残す。WinUI は名前の前に状態の文言を付ける、`ProgressBarAutomationPeer.cpp` 57〜59 行目。問い 12 の (b)）
  - Meter に範囲だけを持たせる、または 0〜1 だけにする（行 CH1 のゲージが色の帯を要る。行 CH1 は 2026-12-24 に取りやめたが、区切りは GTK と同じく Meter に残す。GTK の `GtkLevelBar` は low・high・full の区切りを持つ、`gtk/gtklevelbar.c` 1052〜1054 行目。問い 13 の (b)・(c)）
  - TeachingTip の対象を必須にする（WinUI の `Target` は省ける、`controls/dev/TeachingTip/TeachingTip.idl` 104 行目。問い 14 の (b)）
  - TeachingTip の役を WinUI の形（light dismiss がオンなら Window、オフなら Pane、`controls/dev/TeachingTip/TeachingTipAutomationPeer.cpp` 17〜26 行目）にする（同じ部品の役が設定で変わる。WinUI が開いた時に出す通知のイベントは、XylemUI では行 AX5 まで出せない。問い 15 の (b)）
  - 進み具合のダイアログを宣言の形 `ProgressDialog(isOpen, value, onCancel)` にする（閉じる時と取り消しを、アプリが毎回つなぐことになる。問い 16 の (b)）
  - 進み具合のダイアログを Qt と同じく既定で 4,000 ms 待ってから出す（`qprogressdialog.cpp` 32・710〜720 行目）（待つ間はモーダルが無く、利用者が作業の途中の窓を操作できる。問い 17 の (b)）
  - 実装を Primitives の 1 つと Theme.Fluent の 1 つの PR にまとめる（部品ごとに前に要る行が違い、全体が行 B7 の実装の 4 つ目を待つ。問い 18 の (b)）

Decision（設計の PR #1303 の問い 19〜22。2026-12-13 にオーナーが 1 問ずつ推奨の (a) に決定、https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7655075840 ）:
  `ProgressDialogOptions` は `Message`・`CancelLabel`・`Dialog` を持つ。取り消しを押すと `CancellationToken` を取り消し、ボタンを使えなくし、作業が終わるまで開いたままにする。作業の例外はダイアログを閉じてから返す `Task` に載せ、`OperationCanceledException` は取り消し済みにする。§13.1 の「型の細部」は、書いたとおりに決める。

Reason:
  取り消しの後も作業が終わるまで窓に操作を届かせない（問い 17 と同じ）。作業の例外の中身を、`await` した側がそのまま受ける。

Rejected:
  - 取り消しのボタンを持たない形を選べる `Cancelable` を足す（問い 16 の「取り消しで `CancellationToken` を取り消す」を選べる形に広げる。問い 19 の (b)）
  - 取り消しを押すとすぐ閉じ、作業は裏で終わらせる（作業が終わる前に窓を操作できる。問い 20 の (b)）
  - 作業の例外を飲み込み、結果の値（終わった・取り消した・失敗した）を返す（例外の中身を失う。問い 21 の (b)）
  - 型の細部を項ごとに問う、または決めずに実装の PR で問う（方針から外れる項が無く、実装の PR が細部を待たずに進める。問い 22 の (b)・(c)）

Decision（実装の PR #1391 の問い 1〜4。2026-12-19 にオーナーが 4 つとも推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1391#issuecomment-7845185406 ）:
  InfoBar の部品（題・本文・操作・閉じるボタン）は、作る時に 1 回だけ作り、閉じている間も残して根を `Hidden` にする。閉じるボタンは中身の無いボタンで、字形はテーマの `Panel` が描く。`Panel` が null の時は、WinUI のテンプレートの順に、塗りの無い 1 行に並べる。閉じた時は節を黙って外し、読み上げない。閉じた時の読み上げは、行 AX5 で命令で読ませる口を決める時に決め直す。設計書 §13.1「状態と知らせの組」の「InfoBar」。

Reason:
  WinUI（`3f2cbed9`）の InfoBar は、テンプレートを残したまま閉じる時に a11y の木から外し（`controls/dev/InfoBar/InfoBar.cpp` 215〜216 行目）、題・本文・操作・閉じるボタンをこの順に置く（`controls/dev/InfoBar/InfoBar.xaml` 113〜115・127 行目）。返す要素がいつも同じノードなので、アプリが付けた `.Margin` などが開閉で消えない。Primitives は字形のフォントを持たない。XylemUI には命令で読ませる口も UIA の通知のイベントも無く（AccessKit の Windows の adapter が出さない。§4.4.1「ライブリージョン」）、節を外しても読み上げのイベントは出ない。Fluent v9（`1f59fc2`）の MessageBar も、出た時にだけ読ませる（`react-message-bar/library/src/components/MessageBar/useMessageBar.ts` 36〜42 行目）。

Rejected:
  - 開くたびに部品を作る（返す要素が開閉で替わり、アプリが付けた設定が残らない。WinUI もテンプレートを残す。問い 1）
  - 閉じるボタンの字形を Primitives が描く（Primitives は字形のフォントを持たない。問い 2）
  - `Panel` が null の時に、縦に積むなど WinUI のテンプレートと違う並びにする（問い 3）
  - WinUI と同じく、閉じた時に訳した知らせ（「InfoBar dismissed」）を読ませる（WinUI は UIA の通知のイベントで出す。`InfoBar.cpp` 208〜212 行目、`InfoBarAutomationPeer.cpp` 33〜43 行目、`Strings/en-us/Resources.resw` 128〜130 行目。XylemUI にはその口が無い。行 AX5 で決め直す。問い 4 の (a)。行 AX5 で、この形を取ることになった、§4.4.1「命令で読ませる口」）


Decision（実装の PR #1726 の問い。2026-12-23 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1726#issuecomment-7989298024 ）:
  Fluent の InfoBar を狭い幅で折り返した時は、本文をいつも題の下の行から始める。題の行に入る短い本文でも同じである。

Reason:
  題が見出しとして読め、本文の行の頭がそろう。WinUI（`3f2cbed9`）も、入らない時は題・本文・操作を縦に並べる（`controls/dev/InfoBar/InfoBarPanel.cpp` 69〜75・93〜110 行目）。

Rejected:
  - 本文を題に続ける（Fluent v9。題は後ろに空白を付けた文字で、本文と同じ行に続く、`useMessageBarTitleStyles.styles.ts` 15〜20 行目）（題と本文の境が行の途中に来て、題が見出しとして読みにくい）

Decision（実装の PR #1418 の問い 1〜5。2026-12-19 にオーナーが 5 つとも推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7860172134 ）:
  `ToastHost.CloseAll` は窓の待ち行列の全部を閉じる。`ToastHandle.Closed` は、通知が消える動きを終えて消えた時に終わる。操作のボタンは、先に操作を走らせてから通知を閉じる。次の通知は、前の通知が消える動きを終えた後に出す。`SPI_GETMESSAGEDURATION` が 0 秒を返した時は、読めなかった時と同じく前の値（初めは 5 秒）を使う。設計書 §13.1「通知（Toast）」。

Reason:
  Flutter 3.47.8、Fluent v9（`f9720c35`）、Avalonia 12.1.4 のどれと揃うかで選んだ。待ち行列を持つ単位で全部を閉じるのは 3 つとも同じ（`material/scaffold.dart` 463〜472 行目、`react-toast/library/src/state/vanilla/createToaster.ts` 96〜99 行目、`Notifications/WindowNotificationManager.cs` 190〜194 行目）。閉じた知らせを消える動きの後に出すのは Flutter（`scaffold.dart` 440 行目）と Avalonia（`WindowNotificationManager.cs` 148〜152 行目、`NotificationCard.cs` 160〜167 行目）。先に操作を走らせるのは 3 つとも同じ（`material/snack_bar.dart` 153〜154 行目、`components/ToastTrigger/useToastTrigger.ts` 31〜33 行目、`WindowNotificationManager.cs` 154〜158 行目）。前の通知が消えてから次を出すのは Flutter（`scaffold.dart` 396〜406 行目）と Fluent v9（`components/ToastContainer/useToastContainer.ts` 131〜135 行目）。0 秒は、通知に OS の値を使う上流が無く、0 秒で消える通知は WCAG 2.2 の 2.2.1 に反する。

Rejected:
  - `CloseAll` が、その `ToastHost` が出した通知だけを閉じる（窓の待ち行列を空にする口が無くなる。上流の 3 つと違う。問い 1 の (b)）
  - `Closed` を、通知が閉じ始めた時に終える（行 B7 の `DialogHost` の `Task` と同じ形だが、Flutter と Avalonia と違う。Fluent v9 は閉じ始めにも知らせる、`createToaster.ts` 112〜121 行目。問い 2 の (a)）
  - 操作のボタンで、先に通知を閉じてから操作を走らせる（行 B7 の Popconfirm の順だが、上流の 3 つと逆。問い 3 の (a)）
  - 前の通知が閉じ始めたらすぐ次を出す（2 つが重なって見える時間がある。Flutter と Fluent v9 と違う。問い 4 の (b)）
  - 0 秒をそのまま使う（WinUI の ToolTip の扱い、`dxaml/xcp/dxaml/lib/ToolTipService_Partial.cpp` 449〜458 行目。出た通知がすぐ消える）、または 0 を「自動で閉じない」とみなす（Avalonia の `Expiration` の Zero、`Notifications/Notification.cs` 26 行目。ただしアプリが渡す値で、OS の値ではない）（問い 5 の退けた 2 つの案）

Decision（Fluent のツールチップ。2026-12-19 にオーナーが問い 1〜3 と Q1〜Q3 をすべて推奨のとおりに決定。記録は [Issue #1302 のコメント 7862706560](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7862706560) と [7862769005](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7862769005)）:
  Fluent v9 のツールチップの板を、行 B6 の実装の 6 つ目を待たずに別の PR で入れる。Slider の値の吹き出しと AnnotatedScrollBar の説明の板を 1 つにまとめ、IconButton と CommandBar のツールチップをそれで包む。公開の口は静的な `Fluent.Tooltip(Element anchor, Func<Element> content, TooltipOptions?)` と `Fluent.Tooltip(Element anchor, string text, TooltipOptions?)` である。ポップアップの根の文字は、`FluentRoot` が `SetBackdrop` と同じ所で渡す `WindowSurface.SetForeground(Color)` の色から始める。`inverted` の見た目は持たない（設計書 §13.1 の行 B6「Fluent のツールチップ」、§5.0「文字の色」）。
Reason:
  PR #1432 の PageStack の見本で、戻るボタンのツールチップが板なしの暗い文字で出た。IconButton が板の無い文字を Primitives の `Tooltip` に渡し、ポップアップの根が黒から始まるためである。WinUI の ToolTip と Fluent v9 の Tooltip（`react-tooltip/library/src/components/Tooltip/useTooltipStyles.styles.ts` 18〜37 行目）は、アプリの中身をテーマの板で包み、中身に文字も要素も受ける（`Tooltip.types.ts` 11〜13 行目）。Fluent v9 のポータルの土台はプロバイダーのクラスを持ち（`react-portal/library/src/components/Portal/usePortalMountNode.ts` 248・255 行目）、ポップアップの文字はテーマの色になる。色を窓に 1 つにするのは、背景の色（`SetBackdrop`）と同じ形で、Core に足す口が 1 つで済むためである。
Rejected:
  - 板を行 B6 の実装の 6 つ目まで待つ（その間、IconButton と CommandBar と PageStack のツールチップが読めない。問い 1）
  - アプリに板を付ける公開の口を持たない（アプリのツールチップだけがテーマの見た目にならない。WinUI と Fluent v9 は持つ。問い 2）
  - ポップアップの土台に文字の色を付けない（アプリの中身が色を持たない時、暗いテーマで黒い文字になる。Fluent v9 のポータルと違う。問い 3）
  - ポップアップの文字の色を、アンカーの解決した文字の色から引き継ぐ（塗りのボタンのツールチップが白い文字になる。Q1）
  - 板だけを返す `Fluent.TooltipFrame` を公開し、アプリが Primitives の `Tooltip` に渡す（呼ぶたびに 2 つを組み合わせる手間が残る）、または拡張の `x.FluentTooltip`（拡張の `Tooltip` は Primitives の名前とぶつかり、別の名前は WinUI と Fluent v9 の名前から外れる）（Q2）
  - Fluent v9 の `inverted` の見た目を `TooltipAppearance` で持つ（WinUI の ToolTip には無い。Q3）

Decision（Primitives が作るツールチップの板。2026-12-19 にオーナーが (a) に決定。記録は [Issue #1302 のコメント 7863042019](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7863042019)）:
  Primitives に `Primitive.TooltipFrame`（中身を包む関数の Context、既定は null）を足し、`Tooltip` は呼んだ所の値で中身を包む。`FluentRoot.Wrap` が Fluent の板を配る。戻るボタン・コマンドバーの「その他」・タブの帯の閉じるボタンとスクロールのボタンのツールチップも、同じ PR で板に載る（設計書 §13.1「Tooltip・Select・メニューのアクセスキー」の「テーマの見た目」）。
Reason:
  Primitives には、板の無い文字で自分のツールチップを作る所が 4 つあり（`PageStack.cs` 115 行目、`CommandBar.cs` 367 行目、`TabStrip.cs` 838・893 行目）、Theme.Fluent からは包めない。WinUI は、ToolTip でない中身をいつもテーマの ToolTip で包む（`dxaml/xcp/dxaml/lib/ToolTipService_Partial.cpp` 537〜571 行目の `ConvertToToolTip`）。
Rejected:
  - 部品ごとの options に、ツールチップの中身の口を足す（口が 4 つ増え、アプリが Primitives の `Tooltip` で作るツールチップには効かない。(b)）
  - この PR では扱わず、行に分ける（症状の元の戻るボタンが直らず、半分の修正になる。(c)）

Decision（残りの 5 つのテーマだけの部品。設計の PR #1525 の問い 1〜19。2026-12-21 にオーナーがすべて推奨の (a) に決定、https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7909574367 ）:
  空の状態・結果の画面・数値の強調・時系列・キーと値の一覧は、Fluent v9 の token だけで組み、並びの形は一番近い上流から取る。空の状態と結果の画面は 1 つの並びを分け合い、入口を `Fluent.EmptyState` と `Fluent.Result` の 2 つにする。根は役 Group で、題で名前、説明で説明を付け、出た時に読ませる口は持たない。数値の強調は文字と `decimal` の 2 つの形で、前・値・後を 1 つの文字の葉にまとめ、値に `tnum` を付ける。時系列とキーと値の一覧は、今の役の List と ListItem にする。5 つを 1 つの Theme.Fluent の PR に入れる。設計は §13.1 の行 B6「残りの 5 つのテーマだけの部品」

Reason:
  Fluent v9（`f9720c35`）、Avalonia 12.1.4、Flutter 3.47.8 には 5 つのどれも無く、WinUI は TableView の空の状態の見本、libadwaita は `AdwStatusPage` と property row、Ant Design 6.7.4 は 5 つすべてを持つ。値は Fluent の部品と並べて浮かない token で揃え、並びの形だけを上流から写した。AccessKit の Windows の adapter は `DescriptionList`・`Term`・`Definition` を UIA の List・ListItem・Group にするので（`adapters/windows/src/node.rs` 128・129・201 行目）、今の役で作る木と UIA の制御の種類が同じになる

Rejected:
  - Ant Design の値をそのまま写す（Ant の token は Fluent の token と別の体系で、色や型の段が Fluent の部品と食い違う。問い 1 の (b)）、Fluent 2 のウェブの指針のページから取る（コードが無く、値を確かめられない。問い 1 の (c)）
  - 空の状態と結果の画面を 1 つの `Fluent.StatusPage` にする（結果の画面の重さが空の状態にも付く。問い 2 の (b)）、別々に作る（同じ並びが 2 つに分かれる。問い 2 の (c)）
  - Core の `SemanticsRole` に `DescriptionList`・`Term`・`Definition` を足す（Windows で今の役と違うのは LocalizedControlType だけで、§4.4.1 の「今の木で正しく出せない」時に当たらない。問い 3 の (a)）、表にする（NVDA が行と列の番号を読み、2 列だけの組には冗長。問い 3 の (c)）、役を付けない（組の境目が伝わらない。問い 3 の (d)）
  - `Result` を `ResultPage`、`DescriptionList` を `PropertyList` にする（§13.1 の一覧の元の名前から離れる。問い 4 の (b)）
  - 空の状態と結果の画面に役を付けない（ボタンにフォーカスが入った時に、何の画面かが読まれない。問い 5 の (b)）、役 Status のライブリージョンにする（どの上流も読ませず、画面を出すたびに読み上げが割り込む。問い 5 の (c)）
  - 出た時に題を読ませる `Announce` を持つ（行 AX5 の口より先に、部品が Core の口を決めることになる。問い 6 の (b)）
  - 小さい形を足す（Fluent に元の値が無い。問い 7 の (b)）、libadwaita の値を写す（Fluent の型の段に無い大きさになる。問い 7 の (c)）
  - 既定の文言を持ち、行 LC4 に足す（空の理由を伝えない文言が既定になる。問い 8 の (b)）
  - 結果の画面に 403・404・500 の絵を持つ（Fluent v9 に元の絵が無い。問い 9 の (b)）、重さで役を Status と Alert に変える（場所を取る画面が出るたびに読まれ、問い 6 と食い違う。問い 9 の (c)）
  - 数値の強調で文字のシグナルだけを受ける（ロケールの書式をアプリが毎回組む。問い 10 の (b)）、秒読みを足す（時計を持つ部品になる。問い 10 の (c)）
  - 数値の強調の根を役 Group にする（NVDA がラベルを 2 回読む。問い 11 の (b)）、前と後を別の要素にする（読み上げが 3 つに分かれる。問い 11 の (c)）
  - 値の大きさの選びを持つ（どの上流にも段が無い。問い 12 の (b)）、`tnum` を付けない（値が変わるたびに幅が揺れる。問い 12 の (c)）
  - 増減の矢印と色を部品が持つ（どの上流にも無く、矢印の読み上げを決めることになる。問い 13 の (b)）
  - 時系列を役 Feed か Log にする（どの上流も使わない。問い 14 の (b)）、役を付けない（項目の数と境目が伝わらない。問い 14 の (c)）
  - 時系列が一覧のシグナルを直接受ける（固定の数の項目を書きにくく、`For` と二重の口になる。問い 15 の (b)）、時刻を `DateTimeOffset` で受けて部品が書く（相対の時刻の書式が Core に無い。問い 15 の (c)）
  - 左右に互い違いの形と横の形を足す（読み順と見た目の並びが離れる。問い 16 の (b)）
  - キーと値の一覧に 1 行に N 組の `column` を足す（一覧の読み順と見た目の並びが合わない場面が出る。問い 17 の (b)）、縦の形だけにする（広い窓で縦に長くなる。問い 17 の (c)）
  - 値を文字だけにする（値の位置にリンクやボタンを置けない。問い 18 の (b)）、部品が値ごとに写すボタンを持つ（どの上流にも無い。問い 18 の (c)）
  - 部品ごとに 5 つの PR に分ける（空の状態と結果の画面は並びを分け合うので、同じ並びを 2 度レビューする。問い 19 の (b)）

Decision（実装で見つかった細部 D1〜D8 と文字の揃え方。2026-12-21 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7909778387 。D7 は https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7909811619 で決め直した）:
  題と説明の中央揃えは、Core の文字の葉に行の揃え方（Start・Center・End、Issue #1527）を足して作る。D1〜D8 の値は §13.1 の行 B6「実装で見つかった細部」のとおり。DescriptionList の横の形のキーの列は、行 P02f2 の subgrid（Issue #1528）で一番長いキーの幅に揃える

Reason:
  今の Core の文字の葉には行の揃え方が無く、問い 7 の「中央揃えで折り返す」を作れない（Flutter の `TextAlign`、Avalonia の `TextBlock.TextAlignment` は持つ）。§3.3「subgrid」は、兄弟のグリッドの列をそろえる用途に subgrid を採ると決めている

Rejected:
  - 文字の箱を中央に置くだけにする（折り返した 2 行目から左に寄る）、問い 7 を始まり揃えに変える（決めた見た目が欠ける）
  - D7 で、部品の中でキーの幅を測り、各キーの最小の幅に書いて同じフレームで layout をやり直す（subgrid と二重の仕組みになり、組の数やキーが変わるたびに layout が 2 回走る）、固定の幅にする（どの上流にも既定の値が無い）

Decision（DescriptionList の API の段取り。2026-12-21 にオーナーが推奨の (a) に決定、https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7910082941 ）:
  実装の 7 つ目は上に置く形だけを入れるので、`Fluent.DescriptionList(params ReadOnlySpan<Element> items)` とし、`DescriptionListOptions` を持たない。横の形の PR（Issue #1528 の後）が `DescriptionListOptions { Layout }` を足し、既定を横の形にする

Reason:
  まだ作れない横の形の値を先に出さない（`scope`）。リリースの前なので、上に置く形を使う側の書き換えは小さい

Rejected:
  - 今 `Layout` を足し、値を上に置く形だけにして既定もそれにする（後の PR で既定が変わり、値の 1 つしか無い enum を出す。(b)）

Decision（DescriptionList の横の形の 3 つの問い。2026-12-23 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7976285435 ）:
  名前の列の幅に、アプリが `DescriptionListOptions.MaxKeyWidth` で上限を付けられる。既定は上限なしで、上限より長い名前は折り返す。幅が狭くても、上に置く形へ自動では替えない。名前と値は、1 行目の文字の下端（baseline）をそろえる

Reason:
  とても長い名前が 1 つあると、値の列が狭くなる。Ant Design も既定の幅を持たず、アプリが名前のスタイルで決める。Ant Design と Fluent v9 の Field は、どちらも幅で形を替えない。下端をそろえると、値がボタンでも名前がボタンの文字と並ぶ（Fluent v9 の Field も、ラベルを入力欄の文字に合わせる）

Rejected:
  - 上限を指定できない（長い名前があるアプリは、名前を短くするか、上に置く形を使うしかない）
  - 決めた幅より狭ければ、上に置く形へ自動で替える（境の幅が上流に無い）
  - 上端をそろえる（Ant Design の枠なしの形。値がボタンの時、名前がボタンの文字より上にずれる）
---

## タッチとペン

Decision:
  タッチとペンは `WM_POINTER*` で受け、マウスは `WM_MOUSE*` のまま、OS が作るマウスのメッセージは捨てる。ポインタごとに番号とキャプチャを持ち、ホバーはマウスとペンだけがデバイスごとに持つ。ペンは W3C Pointer Events の値（圧力 0〜1、傾き、ひねり、消しゴム、裏返し、バレルは右ボタン）と、読まれたときに作る途中の点を持つ。タッチのドラッグとタッチパッドのパンは、同じ式（Flutter の `ClampingScrollSimulation`）の慣性で流し、タッチパッドは DirectManipulation で受けて OS の慣性を捨てる（I1 の Grill、Issue #384）。

Rejected:
  - `EnableMouseInPointer` でマウスも `WM_POINTER` で受ける（3 つとも呼ばず、マウスを `WM_MOUSE*` で受ける。比べる相手に、マウスを `WM_POINTER` で受ける形の基準が無い）
  - タッチとペンを、OS が作るマウスのメッセージのまま受ける（GPUI。圧力・傾き・複数の指が届かない）
  - ホバーを 1 つだけ持つ（Avalonia。ペンを近づけている間、マウスのホバーが消える）
  - タッチでも Enter と Leave を送る（W3C。指の下で Hovered の見た目が立つ。Flutter と Avalonia はタッチを外す）
  - ペンのバレルを別の印にする（Avalonia）か、別のボタンにする（Flutter）。右ボタンにすれば、右クリックのメニューがペンでも動く（W3C）
  - タッチパッドの OS の慣性をそのまま渡す（GPUI。タッチのドラッグと流し方が変わる）
  - タッチパッドをホイールのメッセージだけで受ける（Avalonia。パンの始まりと終わりが分からず、慣性が無い）
  - DirectManipulation の `Update` をタイマーで回す（Flutter。触れていない間も回る）か、描くたびにだけ呼ぶ（GPUI。要るときだけ描く XylemUI では、触れていない間に止まる）
  - 複数の指のジェスチャーを I1 に入れる（行 I2 で、統一したポインタの上に組む）

I1b の細部（I1b の Grill、Issue #392）:

Rejected:
  - 慣性のフレームの時刻を、アニメーションの API を決める行 D7 まで待つ（I1b が D7 の後になる。フレームの始めに `TimeProvider` から読む内部の時刻を足せば、D7 はそれを使える）
  - 閾値を、スクロールの軸によらず直線の距離で測る（Flutter と Avalonia は軸に沿って測る。横の箱の中で縦に動かすと、横の箱が先に動き出しうる）
  - 閾値を越えたとき、それまでの 18 を一度に動かす（Flutter の `DragStartBehavior.down`。内容が跳ぶ。Flutter のスクロールの既定と Avalonia は、越えた点から動かす）
  - 速さに、move の途中の点（Win32 の履歴）も入れる（Flutter は move のイベントごとに 1 点で、20 点の窓が短くなり、Flutter と数字が変わる）
  - 流れている間の押下を、流れを止めた上で中のノードにも届ける（Flutter は届けない。止めるつもりで触れた所の Click が出る）
  - 2 本の指の動きの平均で動かす（Flutter の Apple の既定 `averageBoundaryPointers`。Windows での Flutter の既定は、最後に下りた指）
  - タッチだけでスクロールし、ペンではしない（Flutter と Avalonia はペンでもスクロールする。描く部品は、閾値を越えた move を止めて自分で取る）
  - 中のノードのハンドラが move を止めても、箱がドラッグを取る（スライダーや描く面が、スクロールの箱の中で使えない）

I1c の細部（I1c の Grill、Issue #400）:

Rejected:
  - COM を MTA のまま `CoInitializeEx(MULTITHREADED)` で初期化する（比べる 3 つはどれも UI スレッドを STA にする。後のクリップボード・ドラッグアンドドロップ・UIA も STA が要る）
  - DirectManipulation を作れなかったら、ウィンドウを作るのに失敗する（GPUI。タッチパッドはホイールのメッセージで動き続けられる）
  - パンを、段（始まり・途中・終わり）の付いた Wheel として渡す（GPUI。閾値・箱の固定・慣性でホイールと違う動きをするので、ホイールのハンドラが別の意味の量を受け取る）
  - パンをハンドラに見せず、スクロールだけにする（中のノードが、パンを止めて自分で使えない）
  - タッチパッドは閾値なしで動かす（GPUI。Flutter はタッチと同じ 18 を使う）
  - パンのイベントごとに、カーソルの下でヒットテストし直す（GPUI。慣性の途中で別の箱に移り、重なった箱がすべて同じ量を受ける）
  - タッチパッドのパンと慣性の間も、タッチと同じく中への入力を止める（Flutter はトラックパッドで止めない、`scroll_activity.dart` 538 行目。慣性の間もマウスのクリックが中に届く）
  - OS の慣性の変換も、パンとして渡す（GPUI。タッチのドラッグと流し方が変わる）
  - 構成に `SCALING` を入れる（Flutter と GPUI。拡大は行 I2 で、受けても使わない値を I1c で入れない）
  - `RAILS_X`・`RAILS_Y` を付ける（GPUI と Chromium。両方の軸の箱は、I1b と同じくベクトルで動かす）
  - viewport を 1000 × 1000 で固定する（GPUI。Flutter はクライアントの大きさに合わせる）
  - 指を止めている間の `Update` を、待機オブジェクトの 50 ms のタイムアウトのまま回す（指が動き出した最初の量が最大 50 ms 遅れる。§2.11「Present しないフレーム」）
  - 接触の間のホイールが届くかを実機で確かめてから、捨てるかを決める（Q11、Issue #405。オーナーの機械にタッチパッドが無い。必ず捨てれば、どちらでも動く）
  - Windows の「スクロールの方向」の設定値を読んで、平行移動の向きを合わせる（Q11。Flutter と GPUI は読まない。設定が平行移動に効くなら、向きが二重に反転する）
  - I1c の実装の前に実機で確かめる（Q11。オーナーは行 G1 の Gallery の後でよいとした。今は環境を用意する手間が増える）
  - `SetContact` から READY に戻るまでフレームを回す（Q12、Issue #407。2 本指を置いただけで動かさないと RUNNING にならず、止まらない。Chromium は操作の始まりから終わりの通知の間だけ回す）
  - `SetContact` から回し、状態が変わらないまま一定のフレーム数がたったらやめる（Q12。数に根拠が無く、止めた後に指が動くと、最初の量が遅れる）
  - `PointerInput` に `PanDelta` の欄を足す（Q13、Issue #407。72 バイトになり、I1a で決めた 64 バイトを超える。1 つの入力はホイールかパンのどちらかなので、`Delta` の 1 つの欄で足りる）
  - `PointerInput` のほかの欄（`ClickCount`・`HistoryCount`）を小さくして 64 に収める（Q13。I1a で決めた型を変える）

---

## ポップアップ

Decision:
  `IPopupHost` で出す先を抽象化し、ウィンドウ内オーバーレイと別 OS ウィンドウの2実装を持つ（Avalonia と同じ構造）。
  v0.2 / G1 はオーバーレイのみで、ダイアログもウィンドウ内のモーダルにする。v1.0 までに 3 つの OS の別ウィンドウ実装を足し、デスクトップの既定にする（D3 の Grill、Issue #441）。macOS は行 P06、Linux は行 P04 と P05 で入れる。
  ポップアップは独立した描画ルート（レイアウトの根・DisplayList・FocusScope）。Reactive graph・ScopeArena・木のアリーナは共有（P02d の Grill、Issue #547、設計書 §7.3）。
  開閉は `Show` と同じ宣言の形（`Popup(isOpen, render)`）。キーはポップアップの根から開いた側へ伝え、ポインタは根で止める。後ろへ通す印は `HitTestVisible(false)`。
  Tooltip はポインタの位置に 400 ms で出し、Select は Avalonia の `ComboBox` のキーで動き、メニューのアクセスキーは `_` の印と Windows のキーボードの合図の設定に従う（P02d2 の Grill、Issue #559、設計書 §13.1）。

Reason:
  Flutter / GPUI はウィンドウ内に留まるが、WPF / Avalonia / WinUI 3 / Qt は最終的に別ウィンドウに行き着いている。
  独立した描画ルート: 比べた 3 つとも、ポップアップのレイアウトを開いた側から切り離す（Flutter は窓の大きさの tight な制約、GPUI は `layout_as_root` と `prepaint_as_root` で自分を根にして測る）。別ウィンドウを出荷している Avalonia は、別ウィンドウを完全に独立した TopLevel にする。
  v0.2 はオーバーレイだけ: 安定版の Flutter と GPUI は、メニューもダイアログもウィンドウ内で出荷している。別ウィンドウには、グリフアトラスを共有するかという行 P10 の決定が要った（行 MW1 で 2026-12-26 にオーナーが決定）。

Rejected:
  - オーバーレイだけで v1.0 を出す（メニューがウィンドウ端で切れる）
  - v0.2 から別ウィンドウ実装を必須にする（安定版の Flutter と GPUI はウィンドウ内で出荷し、別ウィンドウには行 P10 のグリフアトラスの決定が要る。この項の前の版は、理由を「v0.2 が膨らむ」としていた。Issue #365、#547）
  - macOS と Linux の別ウィンドウを v1.x に送る（メニューがウィンドウ端で切れる理由は、どの OS にも当てはまる。Avalonia は 4 つのバックエンドすべてで別ウィンドウを持ち、Flutter も 3 つのデスクトップに同時に入れた。D3 の Grill、Issue #441）
  - オーバーレイをメインツリーの最上位の子として実装する（3 つとも、ポップアップのレイアウトを開いた側から切り離し、別ウィンドウの Avalonia は独立したルートにする。この項の前の版は、理由を「別ウィンドウ化で作り直しになる」としていた。Issue #365、#547）
  - 主の木とポップアップを 1 つの表示リストに書く（比べた 3 つの形。XylemUI は表示リストを全部作り直すので、メニューの中のホバーでも主の木のリストを作り直す。P02d の Q15）
  - 当たっても後ろも試す印（Flutter の `translucent`。1 回の押下に当たり先が 2 つできると、押したときの暗黙のキャプチャをどちらに付けるかが決まらない。P02d の Q5）
  - ポップアップの中のポインタのイベントを開いた側へ伝える（Avalonia。開いた側の Click が、メニューの項目の押下でも走る。Flutter と GPUI は伝えない。P02d の Q14）
  - 外を押したときの押下を、既定で消費する（Avalonia の flyout。Flutter の `MenuAnchor`・Avalonia の `ContextMenu`・GPUI は下へ届ける。`ConsumeOutsidePress` で選べる。P02d の Q4）
  - モーダルの背景を押したら既定で閉じる（GPUI の `ModalLayer`、`workspace/src/modal_layer.rs` 288〜330 行目。Avalonia の `ShowDialog` は持ち主の窓を OS の側で使えなくし、外を押しても閉じない。`DismissOnBackdropPress` で選べる。P02d の Q4）
  - 最初に描く前のモーダルも、外の押下で閉じる（WinUI の light dismiss の `Popup`。描いたかどうかを見ずに当たり、押下で閉じる。`dxaml/xcp/core/core/elements/Popup.cpp` 5171〜5191・5342〜5351 行目、3f2cbed9）。最初の描画が遅い時に、開いたダイアログが一度も見えずに消える（[PR #1734 でオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1734#issuecomment-7990139213)）
  - 右クリックのメニューで、使えない項目を出さない（Flutter。Avalonia は灰色で出す。項目の位置が開くたびに変わる。P02d の Q7）
  - 部品に既定の見た目を付ける（§13.1 の見た目を持たない部品の方針に反する。見た目は Theme.Fluent で付ける。P02d の Q7）
  - Tooltip を待たずに出す（Flutter の既定、`material/tooltip.dart` 394 行目）。ポインタが通り過ぎるだけで出る。Avalonia は 400 ms、GPUI は 500 ms 待つ。P02d2 の Q2
  - Tooltip をアンカーの下に出す（Flutter、`material/tooltip.dart` 389 行目）。Avalonia と GPUI はポインタの位置に出す。P02d2 の Q4
  - Tooltip を Esc で消さない（比べた 3 つ）。WCAG 1.4.13 は、ポインタを動かさずに消せることを求める。P02d2 の Q3
  - Select を開くとき、選ばれている項目を箱に重ねる（Flutter の `DropdownButton`、`material/dropdown.dart` 597〜598 行目）。Avalonia と Flutter の `DropdownMenu` は箱の下に開く。P02d2 の Q9
  - 開いた Select の上下キーを端で回す（zed のメニューと Flutter の `DropdownMenu`）。Avalonia と Flutter の `DropdownButton` と Windows のリストは端で止まる。P02d2 の Q8
  - メニューバーの Esc で、前のフォーカスへ戻さない（Avalonia、`DefaultMenuInteractionHandler.cs` 496〜506 行目）。Windows の標準と zed は戻す。P02d3 の Q3
  - 選んでいない間のメニューバーを Tab で止める（Avalonia はバー全体で 1 つ、zed は項目ごと）。Windows の標準と Flutter は止めない。P02d3 の Q6
  - F10 で最初のメニューを開く（zed、`default-windows.json` 662 行目）。Windows の標準は、Alt と同じく選んだ状態にするだけで開かない。P02d3 の Q2
  - 相手の無い `AccessText` のキーを何もしないままにする（Avalonia、`AccessKeyHandler.cs` 382 行目）。キーが黙って効かない。フォーカスできる祖先にフォーカスを移す。P02d3 の Q7
  - アプリ内のドラッグも OLE の `DoDragDrop` を通す（Avalonia、`Win32Platform.cs` 132〜133 行目）。`DoDragDrop` は終わるまで戻らず、型付きの値を運ぶにも OLE のデータオブジェクトを包むことになる。アプリ内は XylemUI のポインタの経路で行う（Flutter と GPUI）。DD1 の Q2、Issue #594
  - D&D で運ぶものを、形式付きのデータだけにする（Avalonia の `IDataTransfer`）。アプリ内は型付きの値で運び、OS のファイルと文字も型付きの値（`DroppedFiles`・`DroppedText`）として同じ API で受ける（Flutter と GPUI）。DD1 の Q3
  - どこにも落とさなかったドラッグを、ドラッグ元に知らせずに捨てる（GPUI、`window.rs` 5974〜5978 行目）。ドラッグ元が、運んだ値を元に戻すかを決められない。DD1 の Q8
  - ドラッグ中の像を持たず、カーソルだけにする（Avalonia）。運んでいるものが見えない。アプリ内は `Preview` の像を描き、OS への持ち出しだけカーソルにする。DD1 の Q6・Q14
  - キーボードだけで行う D&D を入れる。比べた 3 つとも持たない。DD1 の Q12
  - 開いているアンカーの印を、部品ごとの疑似状態にする（Avalonia の `:open`・`:dropdownopen`・`:flyout-open`）。部品ごとに名前と付け外しの場所が違い、新しい部品のたびに足す。Core のポップアップの仕組みがアンカーに `Open` を付ければ、すべての部品に一度で効く（GPUI の形）。P02d4 の Q1、Issue #588
  - 開いているかをアプリが読んで見た目を作る形だけにする（Flutter の `MenuController.isOpen`）。XylemUI のメニューバーの項目とコンテキストメニューは、開閉の Signal を部品の中に持つので、アプリから読めない。P02d4 の Q1
  - `Open` を、出ていく動きの終わりまで残す。閉じたメニューの項目が、しばらく開いたままに見える。P02d4 の Q3
  - 窓全体のアクセスキーをモーダルで絞らない（Avalonia）。ダイアログの外のボタンがキーで押される。P02d3 の Q9
  - アクセスキーの下線を Alt を押している間だけ見せ、開いたメニューでも Alt+文字を求める（Flutter、`material/menu_anchor.dart` 3134〜3139・3171〜3173 行目）。Windows の標準のメニューは、Alt を離しても合図を残し、開いたメニューでは文字だけで選ぶ。P02d2 の Q12・Q13

---

## ポップアップが置かれた辺を読む口（行 B6）

Decision（Issue #1522、2026-12-21 にオーナーが 4 問とも推奨のとおりに決定。名前と細部は、設計の PR #1523 の提案 1〜6 を同じ日にオーナーが決定。https://github.com/YUKIKEDA/XylemUI/pull/1523#issuecomment-7910427009 ）:
  ポップアップの中身は、中身を作っている間に `PopupPlacedSide.Read()` でハンドルを取り、`Draw` の関数で `Side`（`PopupSide`）と `AnchorAt` を読む。値は置き場所を求める時に書き、同じフレームの表示リストに入る。角と角の置き方と、どちらの軸でも外にない置き方は `None` にする。

Reason:
  反転したフレームで、三角が同じフレームに正しい辺へ出る。フレームでは浮動小数 1 つと enum 1 つを書くだけで、確保も作り直しも layout も増えない。Fluent v9 の矢印も layout に関わらず、置いた側の属性と辺に沿った位置で置く（`1f59fc2` の `react-positioning/library/src/createArrowStyles.ts` 73〜74・103〜119 行目、`utils/writeArrowUpdates.ts` 12〜17 行目）。ずらしの後もアンカーを指すには、辺だけでなく辺に沿った位置が要る。

Rejected:
  - 読むだけのシグナルに書き、中身が作り直しと layout で三角を動かす（反転した最初のフレームは前の辺で描かれ、作り直しと layout が 1 回増える。問い 1）
  - 読み口を足さず、`PopupOptions` に置いた後に呼ばれるコールバックを足す（Fluent v9 の `onPositioningEnd`、`createPositionManager.ts` 151〜162 行目。部品がコールバックから描く値を自分で持ち直す。問い 4）
  - 辺だけを返し、三角をいつも辺の真ん中に描く（XylemUI の置き場所はずらすので、三角がアンカーを指さなくなる。WinUI はずらさず 12 の置き方から選ぶ。microsoft-ui-xaml `3f2cbed9` の `controls/dev/TeachingTip/TeachingTip.idl` 24〜40 行目。問い 2）
  - 両方の軸で外にある置き方では、縦の軸の辺にする（角で触れるだけのポップアップの三角は、アンカーを指さない。問い 3）

---

## TeachingTip の指す三角（行 B6、PR #1549）

Decision（2026-12-22 にオーナーが PR #1549 の提案 1〜4 を決定。[PR #1549 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1549#issuecomment-7932953305)、[決定の記録](https://github.com/YUKIKEDA/XylemUI/pull/1549#issuecomment-7933316754)）:
  三角は Fluent v9 のポップオーバーの中くらいの矢印（高さ 8）で、中心を板の枠の内側の端に置く。辺が無い置き方では描かず、8 も足さない。三角は板の一部で、押すと板を押したことになる。塗りは板の上、影は板の下に描く。設計書 §13.1「状態と知らせの組」。

Reason:
  Fluent v9 の矢印は、位置を板の padding box から数え、`::before` で外の半分に切り、板と矢印の全体に drop-shadow を掛ける（`react-positioning` の `createArrowStyles.ts` 73〜139 行目）。WinUI の `TailPolygon` は板と同じ入れ物の中にあり、押せる（`TeachingTip.xaml` 353 行目）。

Rejected:
  - 三角の中心を板の枠の外の端に置く（Fluent より 1 外に出る。PR #1549 の提案 1）
  - 三角が無い置き方でも、いつも 8 遠ざける（指すものが無いのに板が対象から離れる。PR #1549 の提案 2）
  - 三角を押しても板を押したことにせず、下の部品に届ける（light dismiss がオンの時に三角を押すと閉じる。WinUI とも Fluent とも違う。PR #1549 の提案 3）
  - 三角を、板より先に、板を包む箱の描く関数だけで描く（板が三角の上に描かれる。板の key の影が三角に掛かり、高コントラストでは板の枠の線が三角の根元を横切る。PR #1549 のレビューの B1）
  - 三角の影を、塗りと同じ正方形の大きさで切り抜く（影のぼかしが切り抜きの端で途切れ、先の周りに四角い段が出る。PR #1549 の再レビューの任意の指摘）

---

## ポップアップの種類と候補の一覧（行 PP1）

Decision（行 PP1 の Grill の 1 巡目、Issue #1094。2026-12-06 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454538191 ）:
  ポップアップの種類を公開の `PopupOptions` の 1 つの列挙で選ぶ。種類 1（フォーカスを取らない）は、何も閉じず、ほかのポップアップの開閉で閉じず、light dismiss のスイッチ（既定はオフ）で 4 つの閉じる時機をまとめて選ぶ。キーボードでは Tab と F6 の両方で中へ入れ、アンカーが一番上のモーダルの外ならそのモーダルの後ろに重ね、アンカーに `Open` を付けない。種類 2（フォーカスを欄に残す）はスコープを積まず、中のノードはフォーカスを取らない。欄の押下は中とし、フォーカスを失うと閉じ、キーは欄の文脈の旗と既定のキーマップの行で配る。欄の箱にも欄の文字の範囲にも置ける。欄は、変換中の文字を含む読み取り専用のシグナルを持つ。見た目の無い候補の一覧の部品は、行 B9 から行 PP1 に移した。設計は `docs/design/07-input.md` §7.3「ポップアップの 3 つの種類」、`docs/design/13-design-system.md` §13.1「候補の一覧」、§4.7「変換中の文字を含むシグナル」にある。

Reason:
  比べた 4 つ（Flutter 3.47.8、Avalonia 12.1.4、zed v1.25.3、WinUI の `63a885f3d6`）は、どれもフォーカスを取らない形と欄に付く一覧を、アプリが作れる形で持つ。通知やヒントがほかのポップアップの開閉で消えないのは、zed・WinUI・Avalonia で同じである。候補の一覧でフォーカスを欄に残し、フォーカスを失った時に閉じる点は、4 つとも同じである。変換中の文字で絞るのは Flutter・zed・WinUI で、確定まで絞らないのは Avalonia だけである。

Rejected:
  - 種類を公開の bool 2 つ（スコープを積むか、ほかのポップアップに閉じられるか）で選ぶ（意味の無い組み合わせを作れ、テストの組が増える。Avalonia の `Popup` は個別の bool だが、XylemUI は Flyout で Avalonia の `FlyoutShowMode` の列挙の形を採った。1 巡目の 1）
  - 種類を internal のままにし、Primitives の部品だけが使う（アプリが通知や候補の一覧を Core の上に作れない。比べた 4 つとも公開している。1 巡目の 1。行 B2a が「`IsTransient`（今の `IsTooltip`）を公開にしてテーマが開く形」を採らなかった理由（時間の規則がテーマごとに分かれる）は、時間の規則を持たないこの 2 つの種類には当てはまらない）
  - 種類 1 どうしを兄弟の規則で閉じ合う（同じ親の通知と TeachingTip とホバーカードが互いを閉じ、通知が出るとホバーカードが消える。1 巡目の 2）
  - 種類 1 が開く時に Tooltip を閉じる（アプリの操作と関係なく出る通知で、読んでいる Tooltip が消える。1 巡目の 2）
  - 種類 1 の 4 つの閉じる時機を別々の値で選ぶ（比べた相手に、別々に選ぶ形が無い。Avalonia と WinUI は 1 つの `IsLightDismissEnabled` でまとめる。1 巡目の 3）
  - 種類 1 も今のメニューと同じく 4 つの時機で閉じる（操作のある通知が Alt+Tab や欄の Esc で消え、行 B6 の「操作のある通知は自動で消さない」と食い違う。1 巡目の 3）
  - 種類 1 へ Tab だけで入る（Flutter の形。窓の根に近いアンカーの通知は Tab の順の端になり、遠い。1 巡目の 4）
  - 種類 1 へ F6 だけで入る（WinUI の TeachingTip の形。F6 を知らない利用者は届かない。1 巡目の 4）
  - 種類 1 の重なりを開いた順のままにする（窓の根にアンカーのある通知がダイアログの背景より手前に出て、見えて押せるのに `IsModal` でフォーカスできない。1 巡目の 5）
  - 種類 1 をいつも一番手前に置く（モーダルの間も後ろの通知を操作でき、`IsModal` の約束と食い違う。zed と Avalonia は、モーダルの外の通知をモーダルの後ろに置く。1 巡目の 5）
  - 種類 2 の中の行をフォーカスできるようにし、押した時だけ欄に戻す（押した瞬間に変換が確定し、IME の写しと欄がずれる場面が増える。4 つとも、キーボードではフォーカスを欄に残す。1 巡目の 6）
  - 種類 2 を欄の押下でも閉じる（zed の形。1 行の AutoComplete の欄を押してキャレットを動かすたびに一覧が消える。Flutter は欄と一覧を 1 つの押下の組にする。1 巡目の 7）
  - 種類 2 の外の押下を消費する（Avalonia の light dismiss の一覧の形。一覧が開いている間に別の欄を押しても、その欄にフォーカスが移らない。1 巡目の 7）
  - 種類 2 のキーを、部品が欄の capture のハンドラで直接見る（Avalonia と WinUI の形。アプリがキーを付け替えられず、キーの表示にも出ない。XylemUI のキーマップは zed の形で、zed は文脈の名前を足して配る。1 巡目の 8）
  - 候補を確定した文字だけで絞る（Avalonia の形。日本語・中国語・韓国語の利用者は、確定するまで候補が変わらない。Flutter・zed・WinUI は変換中の文字で絞る。1 巡目の 9）
  - 変換中は候補の一覧を隠す（確定まで絞れないうえに、変換のたびに一覧が消えて出直す。1 巡目の 9）
  - 種類 2 を欄の箱だけに置き、`@` の欄はアプリが `AnchorRect` を書き直す（打つたびにアプリが位置を求め、`PopupPlacement` を作り直す。zed の補完の一覧はキャレットに置く。1 巡目の 10）
  - 種類 1 のアンカーにも `Open` を付ける（通知のアンカーや TeachingTip の相手が、読み上げで開閉できる節に見える。1 巡目の 11）
  - 種類 2 のアンカーにも `Open` を付けない（一覧が開いているかを欄が伝えない。Avalonia の `AutoCompleteBoxAutomationPeer` と WAI-ARIA の combobox の型は、欄に開閉を付ける。1 巡目の 11）
  - Core の 2 つの種類だけを作り、候補の一覧は行 B9 で作る（IME と両立するかを行 B9 まで確かめられず、片方だけの機能になる（`scope.mdc`）。1 巡目の 12）

Decision（行 PP1 の設計の PR #1097 の 2 巡目、2026-12-06 にオーナーが問い 1〜15 をすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344 ）:
  種類は `PopupOptions.ShowMode` の `PopupShowMode { Standard, Transient, Attached }` で選び、Tooltip の internal の印は `IsTooltip` に改める。light dismiss は `bool IsLightDismissEnabled` で、`Transient` だけが読む。F6 は `f6` と `shift-f6` の両方を `popup::ToggleFocus` にする。種類 1 の中身は、アンカーの部分木の後に Tab の順に挟む。種類 2 は旗 `candidates` と今の `menu::` の動作で、Esc だけを `candidates::Close` にする。変換中の文字を含むシグナルは、アプリが作る `TextEditing` で受ける。`MaxLength` を超えた変換中の文字は切らずに見せる。範囲に置く形は `PopupOptions.AnchorRange` にする。候補の一覧は欄に付ける `CandidateList<T>` で、元の一覧と絞る関数を受け、行と `Panel` の見た目の口を持つ。0 件の時は開いたまま隠し、打った時に開き、先頭の候補を選ぶ。行 B6 の通知は窓の主の根をアンカーにする。

Rejected（2 巡目）:
  - 種類の列挙を `PopupOptions.Focus` の `PopupFocus { Scope, None, KeepAnchor }` にする（種類が決めるのはフォーカスだけでなく閉じ方・重なり・`Open` もなので、名前が中身より狭い。行 B7 の `FlyoutShowMode` と語がそろわない。問い 1）
  - 種類の列挙を使う場面の名前 `PopupKind { Menu, Overlay, Suggestions }` にする（Dialog も Select も `Menu` になる。問い 1）
  - light dismiss を今の `DismissOnOutsidePress` に兼ねさせる（同じ名前が、種類によって 1 つの時機か 4 つの時機かに変わる。問い 2）
  - light dismiss を列挙の値に分ける（`Transient` と `TransientLightDismiss`）（列挙の値がフォーカスと閉じ方の 2 つの軸の積になる。問い 2）
  - F6 を `f6` だけにする（Shift+F6 では届かない。WinUI の TeachingTip は修飾キーを見ない、`controls/dev/TeachingTip/TeachingTip.cpp` 1170〜1188 行目。問い 3）
  - F6 で開いている種類 1 を順に回る（1 巡目の 4 の決定より広く、比べた相手にポップアップの間を回る形が無い。問い 3）
  - 種類 1 の中身をアンカーのノードの直後（子孫より前）に挟む（窓の根をアンカーにする通知が、Tab の順の初めに入る。問い 4）
  - 一覧の動作を新しい `candidates::SelectNext` などに分ける（zed の `editor::ContextMenuNext` の形。同じ働きの動作が 2 組になる。問い 5）
  - 欄に別の部品の文脈 `Candidates` を名乗らせる（1 つのノードの部品の文脈が 2 つになる。問い 5）
  - 変換中の文字を含む値を、アプリが作る `Signal<TextEditingValue>` で受ける（書ける型なのに書いても効かない。問い 6）
  - 変換中の文字を `Action<string>` の知らせで渡す（Avalonia と WinUI の `TextChanged` の形。アプリが自分でシグナルに写し、変換中の範囲も渡らない。問い 6）
  - `MaxLength` を超えた変換中の文字を、シグナルでは切って見せる（Flutter の Windows の既定の形。欄に見えている文字と候補を絞る文字が食い違う。問い 7）
  - 種類 2 をキャレットだけに置ける列挙にする（zed の `ContextMenuOrigin::Cursor`。`@` の欄で、打つたびに一覧が右へ動く。問い 8）
  - 範囲に置く形を、候補の一覧の中だけの internal の形にする（アプリが Core の上に作る一覧が範囲に置けない。問い 8）
  - 候補を、打つたびにアプリの関数が返す列にする（Flutter の `optionsBuilder`、`widgets/autocomplete.dart` 281 行目。1 打ごとに列を作って割り当てる。問い 9）
  - アプリが候補の一覧のシグナルを打つたびに書き直す（WinUI の `TextChanged` の中で `ItemsSource` を差し替える形。1 打で割り当てる。問い 9）
  - 一覧全体を作る関数 1 つを見た目の口にする（Flutter の `optionsViewBuilder`、`widgets/autocomplete.dart` 253 行目。絞り直すたびに一覧を作り直す。問い 10）
  - 0 件で一覧を閉じる（Flutter の 425 行目、Avalonia の `AutoCompleteBox.cs` 1529〜1533 行目。次の 1 打で中身を作り直して割り当てる。問い 11）
  - 通知の置き場の要素をアプリが置く（置き忘れると通知が出ない。Avalonia の `WindowNotificationManager` と zed は、通知を窓の層に自分で置く。問い 12）
  - フォーカスが入った時にも候補の一覧を開く（Flutter の形。検索の欄と `@` の欄で、フォーカスを入れるたびに一覧が出る。問い 13）
  - 候補の一覧をアプリが `IsOpen` を書いた時だけ開く（打つたびにアプリが開ける処理を書く。問い 13）
  - 開いた時にどの候補も選ばない（WinUI の AutoSuggestBox、`dxaml/xcp/dxaml/lib/AutoSuggestBox_Partial.cpp` 485〜494 行目。候補を選ぶのに必ず下を 1 回押す。問い 14）
  - 欄も作る 1 つの部品 `Autocomplete<T>` にする（Avalonia の `AutoCompleteBox` と WinUI の `AutoSuggestBox` の形。行 B9 の 3 つの欄の作り方が違い、欄の options を部品ごとに通し直す。問い 15）
  - 候補の一覧の名前を `Suggestions` や `RawAutocomplete` にする（行 B9 の AutoComplete と重なるか、3 つの欄のどれかにしか当てはまらない。問い 15）

Decision（行 PP1 の設計の PR #1097 のレビューから出た 3 巡目、2026-12-06 にオーナーが問い 16〜24 をすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7455108134 ）:
  種類 2 の一覧は、アンカーの祖先のスクロールでは閉じずに欄に付いて動き、欄が見える範囲から全部出たら開いたまま隠す。窓の非アクティブ化では閉じる。同じアンカーの後の種類 1 は、ポップアップの層の順に Tab の順に挟む。候補を選んだ時は、`onChoose` を必須のまま、`CandidateListOptions<T>.TextOf` を渡せば部品が欄の文字を置き換える。一覧の既定は `PopupPlacement.Below` と `MaxDropDownHeight = 200`。`IsModal` を `Standard` 以外と組むと `Open` が `ArgumentException` を投げる。`Selected` の見た目は `RareStyles` の 4 つ目の欄に置く。IME の候補窓が重なっても一覧は動かさない。
Rejected（3 巡目）:
  - 種類 2 をアンカーの祖先のスクロールで閉じる（メニューの規則。比べた 4 つのどれとも違い、打ち直すまで一覧が戻らない。問い 16）
  - 種類 2 をスクロールの後も開いた所に残す（Avalonia の形。欄から離れた所に一覧が残る。問い 16）
  - 種類 2 を窓の非アクティブ化の後も開いたまま残す（WinUI の形。窓の外へ出た後も、選んでいる候補とキーの旗が残る。問い 17）
  - 同じアンカーの後の種類 1 を、画面の位置の順に挟む（Flutter の形。Flutter は Tab の全体が位置の順で、XylemUI は木の順なので、ポップアップの間だけ別の規則になる。問い 18）
  - 同じアンカーの後の種類 1 を、新しい順に挟む（比べた先が無い。問い 18）
  - 候補を選んだ時の欄の文字を、いつもアプリが書く（いちばん多い置き換えでも、アプリが毎回書く。問い 19）
  - 候補を選んだ時の欄の文字を、いつも部品が書く（Flutter と Avalonia の形。`@` の欄のように一部だけを置き換える欄で、部品の書き込みをアプリが書き直す。問い 19）
  - `MaxDropDownHeight` の既定を 374 にする（Fluent のテーマの値なので、行 B9 の Theme.Fluent が渡す。問い 20）
  - `MaxDropDownHeight` の既定を上限なしにする（1,000 件で窓いっぱいの一覧になる。問い 20）
  - 一覧を欄の上と下の広い方に置く（WinUI の形。下に入るのに上に出ることがあり、他の部品と違う。問い 21）
  - 一覧を下だけに置き、反転しない（Flutter の既定。窓の下の端の欄で一覧が切れる。問い 21）
  - `Standard` 以外の `IsModal` を黙って読まない（書いたことが効かないのに、アプリが気づけない。問い 22）
  - `Standard` 以外の `IsModal` で、外を断りフォーカスは動かさない（種類 1 ではフォーカスの行き場が無く、種類 2 では欄そのものが操作できない。問い 22）
  - `Selected` の見た目を、`PseudoStyles` から指す別の箱に置く（参照 1 つ分で `PseudoStyles` の上限 344 バイトを超える。問い 23）
  - `Selected` の代わりに Checked のビットと見た目を使い回す（2 巡目の問い 10 の名前を変え、チェックの付いた行を選ぶ一覧で 2 つを分けられない。問い 23）
  - IME の候補窓を避けて一覧を動かす（WinUI の形。3 つの OS で候補窓の矩形を受ける口が要り、行 P02c の IME の口を広げる。問い 24）

---

## モーダルの後ろと支援技術（Issue #1747）

Decision（2026-12-23 にオーナーが推奨の案を選んで決定。記録は [Issue #1747](https://github.com/YUKIKEDA/XylemUI/issues/1747)）:
  モーダルのポップアップが開いている間、その後ろを支援技術に見せず、操作も届けない。例外は 2 つで、自前のタイトルバーの最小化・最大化・閉じるのボタンは見せて押せ、後ろの Toast と TeachingTip は文を出た時に読み上げてボタンを見せない。設計書 §4.4.1「モーダルの後ろ」。

Reason:
  画面を見る人は、後ろの部品を押せない。読み上げの利用者も、同じ範囲を動く。窓のボタンは、ポインタではモーダルの間も押せる。知らせは、背景を透かして見える時に、読み上げでも届ける。

Rejected:
  - 後ろを読めるままにして、操作だけを断る。押しても動かない部品が並ぶ
  - 窓のボタンも見せない。OS のタイトルバーの窓と違い、ポインタとも違う
  - 後ろの Toast を、モーダルが閉じた時に読み上げる。見えている知らせが後から届く
  - 後ろの Toast のボタンも見せて、操作だけを断る。押しても動かない

Decision（内部の選択。作り手が決めた）:
  窓の中身を 1 つの入れ物の節に入れて AccessKit に渡し、隠す時はその節に `hidden` を付ける。

Rejected:
  - 後ろの節を木から外し、閉じた時に加え直す。費用が中身の大きさに比例し、後ろのライブリージョンを adapter がすべて読み直す
  - 窓の子の 1 つずつに `hidden` を付ける。窓の直の子のライブリージョンを、閉じるたびに adapter が読み直す

## テスト基盤

Decision:
  テスト用 API は別パッケージ `XylemUI.Testing`。AI エージェントも同じ API を使う。
  時刻とタイマーはすべて `TimeProvider` 経由。`PumpAndSettle` はフレーム・アニメーション・UI キュー・タイマーが空で静止とみなす。
  画素のヘッドレス描画は Core〜v0.3 は Windows + WARP のみ。v0.4 で Linux（lavapipe）を足す。
  テストモードでは同梱フォントだけで描く。PNG は `ZLibStream` で自前実装。
  IME はイベント列のシミュレーションのみ。
  `ScopeTracker`（既定で無効）で生きている Scope を記録し、`AssertNoLeakedScopes()` でテストの終わりに確かめる。
  テストは5層（Unicode / Core 単体 / DisplayList スナップショット / WARP ゴールデン / Gallery E2E）。
  PR を落とすのは正しさと Zero-Alloc（ウォームアップ後、5シナリオ）だけ。時間系ベンチマークは記録のみ。
  タイピングレイテンシは CI では「入力注入→Present 発行」の代理指標。Input-to-photon は実機で、`SendInput` で注入してから、画素の変わったデスクトップの画像を DWM が Present するまで（Desktop Duplication）を直接測り、4 つのフレームワークを比べる（R3 の Grill、Issue #667）。
  P02a で操作の土台、P02a2 で描画の土台を作る。`XylemUI.Testing` は UI スレッドを 1 つ持ってテストの本体をそこで動かし、xUnit v3 の属性は `XylemUI.Testing.XUnit` に分ける。OS のウィンドウを作らない。`Find` はテスト ID か文字で探す。Core の internal は `InternalsVisibleTo` で使う。`DoesNotAllocate` は背景の GC が重なった区間をやり直す（P02a の Grill、Issue #456）。

Reason:
  `Thread.Sleep` / 実時間に依存するテストはタイミングでぶれる。
  WARP は Windows にしかない。Linux の描画バックエンドは v0.4 まで存在しない。
  OS フォントは CI イメージの更新で変わり、ゴールデン画像がずれる。
  共有 CI ランナーの時間の揺れでは、時間で PR を落とすと誤検出だらけになる。確保バイト数は決定論的に測れる。
  Core の UI スレッドはプロセスで 1 つで、xUnit はテストをいろいろなスレッドで動かす。Avalonia もテストの本体を UI スレッドで動かす属性を、ランナーごとのパッケージに分けている。
  Avalonia の `Avalonia.Headless` と GPUI の `TestWindow` は OS のウィンドウを作らない。本物のウィンドウの開け閉めは、アプリのテストを遅くし、Q5 のハング（`D3D11Renderer.Dispose`）の経路にもなった。
  利用者のテストのプロジェクトでは並行 GC を切れない。

Rejected:
  - Linux Docker で WARP を使ったヘッドレス描画（WARP は Windows 専用）
  - スレッドプールの全タスクの完了まで PumpAndSettle で待つ（フレームワークの管理外）
  - 本物の IME 変換エンジンをテストで動かす
  - 時間系ベンチマークで PR を失敗させる
  - PNG のために画像ライブラリへ依存する
  - 行 P02a を、行の文言の 3 項目（`app.Keyboard`・`app.Focus`、readback の移動、`DoesNotAllocate`）だけにする（置き場の `XylemUI.Testing` と §12 の土台が無く、半端な機能になる）
  - `app.*` の呼び出しごとに UI スレッドへ渡す（`Element` を読むたびに渡すことになる）、コールバックで包む（§12 の例を同期で書けない）
  - アプリのテストで本物のウィンドウを使い続ける
  - アクセシブル名だけで探す（名前を持つ a11y の木は P02g まで無い）
  - `WindowInput`・`PointerInput`・`KeyInput` を公開してテストから使う（Platform との間の内部の型が公開の API になる）
  - リポジトリのテストだけ並行 GC を切ったままにする（利用者と条件が違い、やり直しの仕組みを CI で確かめられない）
  - `XylemUI.Testing` を `net10.0` と `net10.0-windows` の 2 つの形にして、Windows の形から D3D11 を参照する（Windows の依存がテスト基盤の中に入り、v0.4 の lavapipe でまた形を足すことになる。GPUI と Avalonia はレンダラを外から差し込む。P02a2 の Grill、Issue #464）
  - ゴールデンを完全一致だけで比べる（設計書 §12.3 が許容差と画素数の 2 つで決めている。Zed は ±2 を許す）
  - Input-to-photon を CPU frame time・GPU execution time・Present latency の合算で測る（入力が OS のキューで待つ時間と、次のフレームまで待つ時間が入らない。R3 の Grill、Issue #667）
  - Input-to-photon を「Present から表示まで」で判定する（Present を遅らせるだけで短くなり、入力を読む時刻も遅らせない限り、使う人には何も変わらない。R3 の Grill）
  - 入力をウィンドウへ `PostMessage` で直に送る（OS の入力のキューを通らず、フレームワークによって受け取る経路が違う。R3 の Grill）

---

## 動いているアプリを調べる道具（行 D8）

Decision（2026-12-23 にオーナーが推奨の案を選んで決定。記録は [Issue #171](https://github.com/YUKIKEDA/XylemUI/issues/171)）:
  アプリの中の画面と外からの口を、1 つの調べる層の上に作る。開発中と、頼んだ発行だけで動く。パッケージ `XylemUI.DevTools` と `DevTools.Enable()` の 1 行で入れる。見ることと入力を送ることができる。設計書 §12.6。

Rejected:
  - アプリの中の画面だけ: AI のループ（§0）が使えない
  - 外からの口と、別のアプリの画面: 配る物が増える
  - 開発中の実行だけ: 配る物に近い NativeAOT で時間を測れない
  - いつも入れておく: 普通の発行に、入力を受ける口と大きさが残る
  - 何も書かずに入る: 使わないアプリに通信と画面のコードが入る
  - PC 内のポートと合い言葉: 合い言葉を渡す手順が増え、OS の権限で守れない
  - 記録をすべて頼んだ時だけにする: カクついた後に開いても、何も残っていない
  - 記録をすべていつもする: 調べていない時も遅くなる
  - 描き直した理由を部品と種類だけにする: 直す行が分からない
  - 描き直した理由に、状態に付けた名前を出す: アプリが状態に名前を書く手間が要る
  - 部品の場所を、はじめからビルドの時に埋め込む: 開発中の記録で足りるかを先に測る。遅すぎれば比べ直す
  - 道具の画面をアプリの窓の右側に出す: アプリの大きさと配置が変わる
  - 道具の画面をアプリの上に重ねる: アプリの一部が見えない
  - 命令の名前を、ほかの開発者ツールにそろえる: 試した手順をテストに写す時に、名前を直す
  - `click` を足さず、フォーカスを移して Enter を送る: ポインタで押した時の動きを試せない
  - 端末の出力をいつも JSON にする: 人が読みにくい
  - アプリが 2 つ以上なら、最後に使ったアプリを相手にする: 違うアプリに入力を送ることがある
  - 外からの口を、アプリが頼むまで閉じておく: `DevTools.Enable()` の 1 行だけでは、端末と AI から使えない
  - MCP の通信を手で書く（行 DT1、Issue #1771 で決定）: 足りる分（道具の一覧と呼び出し）は小さいが、版が変わるたびに、古い版の相手とも話せるように自分で追う。公式のパッケージは道具だけに入り、アプリを大きくしない

Decision（フレームと部品の時間、行 DT2。2026-12-24 にオーナーが推奨の案を選んで決定。記録は [Issue #1771](https://github.com/YUKIKEDA/XylemUI/issues/1771) と [PR #1802](https://github.com/YUKIKEDA/XylemUI/pull/1802) のコメントで、設計書 §12.6 の各項からたどれる）:
  フレームの外の処理も記録する。`frames` の既定はまとめと遅い 5 枚。「遅い」は画面の更新間隔を超えたもの。ノードごとの時間は秒数を書いて頼み、長い順に 20 個。直前の 600 フレームを残す。
  「遅い」は、フレームの時間に、直前の一番長い処理 1 つを足して比べる。道具の `click`・`type` で動いたアプリの処理も記録する。描かなかったフレームは、まとめの値に入れない。描き直しにつながらなかった長い処理は、既定の出力に 5 件まで出す。
  GPU の時間だけでは「遅い」にしない。`screenshot` と `--details` で遅くなったフレームは、まとめの値に入れない。`--for` は 60 秒まで。JSON の時間はミリ秒で、名前に単位を付けない。

Rejected（オーナーが選ばなかった案）:
  - フレームの中だけを記録する: クリックの処理で止まった時間が、どこにも出ない
  - `frames` の既定を、全部のフレームの表にする: 600 行から遅い所を探すことになる。表は `--last` で出せる
  - 「遅い」を、いつも 16.7 ミリ秒で決める: 更新間隔の違う画面で、落ちたフレームと合わない
  - ノードごとの時間を、始めと終わりの 2 つの命令で頼む: 端末は 1 回ごとに口を閉じるので、止め忘れると アプリが遅いままになる
  - 直前の 360 枚を残す（Avalonia のグラフの数）: 60 Hz で 6 秒しか残らない
  - ノードの一覧に、記録した物を全部出す: 長い物が埋もれる
  - 「遅い」を、フレームの時間だけで決める: クリックの処理が 200 ms 止めても、フレームが速ければ印が付かない
  - 道具が送った入力を記録から外す: 道具で押して遅さを調べることができない
  - 描かなかったフレームもまとめに入れる: すぐ終わる物が中央の値を下げ、描く時の遅さが見えない
  - 描き直しにつながらなかった長い処理を、頼んだ時だけ出す: 画面が止まった原因に気付きにくい
  - 「遅い」に、GPU の時間を足す: CPU と GPU は並んで進むので、待つ時間より長くなる
  - GPU の時間だけが長い時も「遅い」にする: 印を見ただけでは、UI スレッドと GPU のどちらが遅いか分からない
  - 道具のせいで遅くなったフレームも、まとめの値に入れる: アプリの本来の速さより遅く出る
  - `--for` に上限を付けない: 書き間違えると、アプリが遅いまま長く残る
  - JSON の名前に単位を付ける（`totalMs`）: 全部がミリ秒なので、名前が長くなるだけである

Rejected（作り手の案。採った形は、設計書 §12.6 の作り手の選択）:
  - 「遅い」に、フレームの外の処理の合計を足す: 短い仕事が何秒もかけて積もると、待っていないのに印が付く
  - 「遅い」の線を 1000/60 ms に固定する（Avalonia）: 144 Hz の画面で落ちたフレームが見えない
  - アプリの handler を 1 つずつ測る: handler を呼ぶ所が増えた時に測り忘れ、間で走る Effect も入らない
  - `WindowInput.Handle` と `UiDispatcher` だけを測る: UIA の操作、OS からの drop、IME、窓の callback が入らない
  - ループの 1 周を測る: 大きさを変える間やドラッグの間は OS の輪が回り、1 周が終わらない。OS を待つ時間も入る
  - 道具の命令も アプリの仕事として残す: `tree` を呼ぶたびに、アプリが遅いように見える

Decision（描き直した理由と、部品を作ったコードの行、行 DT3。2026-12-25 と 2026-12-26 にオーナーが推奨の案を選んで決定。記録は [Issue #1899](https://github.com/YUKIKEDA/XylemUI/issues/1899) のコメントで、設計書 §12.6 の各項からたどれる）:
  理由は、書き換えたコードの 1 行を 1 件にまとめる。端末は今のフォルダーからの場所を書く。AI の道具は、始めと終わりを別に頼む。止め忘れた記録は 5 分で止まる。
  窓全体の描き直しには、原因の名前（`fonts`、`device`）を出す。部品を作ったコードの行は、開発用のビルドの時に入れる。
  記録は 4,096 件まで残す。名前は、欄の `madeAt`、変化の種類の `window`、プロパティの `XylemUICreationPlaces`、数の `writes`・`nodes`・`frames` にする。

Rejected（オーナーが選ばなかった案）:
  - 描き直した部品 1 つを 1 件にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8068485063)）: 1 行の書き換えで 200 個が変わると、同じ理由が 200 回並ぶ
  - 端末でも、いつも完全なパスを書く（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8068485560)）: 行が長くなり、読みにくい
  - AI の道具で、記録を秒数で頼む（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8068486374)）: 待つ間、AI は同じ呼び出しの中で操作を送れない
  - 頼まれるまで記録を止めない（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8082268191)）: 止め忘れると、アプリが遅いままになる
  - 窓全体の描き直しを、どれも `(window)` と出す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8084160989)）: フォントの変化か、GPU デバイスの作り直しかが分からない
  - 部品を作ったコードの行を、動いている時にスタックから調べる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1899#issuecomment-8082085244)）: 10,002 個の部品を作る時間が 13〜43 ms から 369〜1,019 ms になった
  - 記録を 65,536 件まで残す（[問い](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088094025)）
  - 起きた順に、全部を 1 件ずつ返す（[問い](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088094750)）
  - プロパティの名前を `XylemUITrackElementCreation` にする（[問い](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088094409)）
  - 作った場所の欄を、Flutter 3.50.4 と同じ `creationLocation` にする（[問い](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088408545)）
  - 端末の場所を `ファイル(行)` と書く（[問い](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088408949)）: `invalidations` の行と形が変わる
  - 窓全体の描き直しの種類を `redraw` にする（[問い](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088409330)）: ほかの種類も描き直しなので、見分けにくい
  - 数の欄を `writeCount`・`nodeCount`・`frameCount` にする（[問い](https://github.com/YUKIKEDA/XylemUI/pull/1984#issuecomment-8088409684)）

Decision（動いているアプリの値を変えて試す、行 DT5。2026-12-26 にオーナーが推奨の案を選んで決定。記録は [Issue #1744](https://github.com/YUKIKEDA/XylemUI/issues/1744) のコメントで、設計書 §12.6 の各項からたどれる）:
  試した値は、取り消すかアプリが終わるまで見せ続ける。ホットリロードの後は、コードで変えた値だけを外す。変えられるのは配置と見た目の値で、乗せた時と押した時の見た目も試せる。
  1 つの部品に効き、`all` を付けると同じ行のコードが作った部品すべてに効く。コードへは、変えた値の一覧を見て人か AI が移す。

Rejected（オーナーが選ばなかった案）:
  - アプリが同じ値を書いたら、アプリの値に戻す（Avalonia と Flutter の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087251155)）: 値がアニメーションや Signal から来る部品では、試した値がすぐ消える
  - ホットリロードの後に、全部消す、または全部残す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087251490)）: 全部消すと、1 つ直すたびに残りを試し直す。全部残すと、直したコードの値が画面に出ない
  - 最初は余白、色、大きさだけにする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087251788)）: 並べ方や枠を試すには、コードを直すしかない
  - 道具がコードを書き換える（Flutter のエディターの画面の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087252146)）: 1 つの行が一覧の全部の部品を作る時や、値がテーマや計算から来る時に、直す所を道具が決められない
  - 一覧の 1 行を変えると、いつも全部の行を変える（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087320621)）: 1 つだけを見比べられない
  - 普段の見た目だけを試せるようにする（GPUI の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087320917)）: 乗せた時の色は、コードを直して確かめることになる
  - 5 分使わなければ消す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087321287)）: 見比べている間に消える
  - 命令の名前を `props`・`set_prop`・`unset_prop`・`prop_changes` にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087321618)）
  - 値の名前を、小文字とハイフン（`corner-radius`）で書く（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087574852)）: コードの名前と 2 通りになる
  - グラデーションも試せるようにする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8087575143)）
  - 道具が値を外した理由を、英語の文で返す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)）: 文を直すと、それを見分けるスクリプトが動かなくなる
  - `tree` と `screenshot` の、試した値の数を `tried` にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095597445)）: `styles` の `tried` は値で、同じ名前が値と数の 2 つを指す
  - `unset_style` の数を `values`、`style_changes` の 2 つの一覧を `changes` と `dropped` にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/1744#issuecomment-8095636642)）: ほかの答えの同じ名前と、数か一覧かが違う

## デザインシステム / Gallery

Decision:
  依存方向は Core ← Primitives（見た目のない部品）← Theme.Fluent。Core に部品は置かない。
  Fluent 2 のデザイントークンに準拠し、全 OS で同じ見た目。WinUI 3 とのピクセル一致は約束しない。
  v1 は Mica のみ（Windows 11 22H2+、他は単色）。アプリ内 Acrylic は v1.x。
  テキストは各 OS のシステム UI フォント、アイコンは Fluent UI System Icons を同梱。
  G1: XylemUI Gallery（Windows のみ）を v0.2 と v0.3 の間のマイルストーンにする。

Reason:
  部品を Core に入れると、特定のデザインと Core が結びつき、Core を軽く保てない。
  アプリ内の Acrylic は、v1 の部品の範囲に要らない。レンダラは層を持てる形にしたので、背景のぼかしはその上に乗せる（D10 の Grill、Issue #167。以前の「1 パスのレンダラの前提が崩れる」は取り下げた）。
  Segoe UI Variable / Segoe Fluent Icons は再配布できない。

Rejected:
  - Headless Primitives を Core に入れる
  - OS ごとにネイティブ風の見た目へ切り替える
  - v1 でアプリ内 Acrylic を実装する
  - Segoe UI Variable / Segoe Fluent Icons の同梱
  - 実測前に「15MB」「10ms 起動」を訴求する

Decision（出す部品の範囲、D14 の Grill、Issue #169）:
  デスクトップのアプリでよく使う部品を網羅する（設計書 §13.1 の 12 の組）。G1 の前に入れ、G1 はその全部を見せる。
  編集できる表・予定表・文書とコードの表示・チャットの UI・ドッキングは、それぞれの行で G1 の後に始める。

Reason:
  G1 は WinUI 3 Gallery に相当するショーケースで、その Gallery は 19 の組で 126 ページを持つ。13 個の部品では相当しない。
  比べた相手のどれかが持たない部品も、デスクトップのアプリには要る（オーナーが決定）。

Rejected:
  - 比べた 3 つのうち 2 つ以上が本体に持つ部品だけを出す（エージェントの最初の案。どれか 1 つだけが持つ SplitView・数値の欄・色の選択が落ちる）
  - 13 個のほかの部品を G1 の後に入れる（Gallery が部品の揃わないまま完成になる）
  - タッチとモバイルが前提の形: 下から出るシート、下のナビゲーションバー、引いて更新、横に払う操作、回す選択、SemanticZoom（モバイルは v1 の対象外、設計書 §0）。中身のタッチのスワイプは、後の行 B5 の Q26 で、費用を測ってから Stack の設定として入れるかを決めることにした（設計の PR #1262 の問い 8）
  - Web のページに特有の形: 目次の追従（Anchor）、固定（Affix）、浮くボタンと「先頭へ戻る」、サイト用のナビゲーションメニュー、読み込み続ける記事の列（Feed）、透かし
  - 用途の狭いもの: QR コード、LCD 風の数字、音量と錠のボタン、アプリの選択、レコードを送る帯（BindingNavigator）、元に戻す履歴の一覧、付箋、起動時の画面、「これは何？」のヘルプ、画像の置き場
  - MDI（窓の中の子窓。ドッキングの行 DK1 で置き換える）
  - OS が持つ機能を包むもの: 印刷のダイアログ。WebView・動画・地図・インク・カメラ・音・OS の通知・JumpList・トレイのアイコンは、部品の範囲でなく、行 D11・D12 と、要るときの別の行で決める（JumpList は行 PL7、サムネイルツールバーは行 PL8、メディア制御は行 PL9、動画・音・カメラは行 MD1〜MD3、インクは行 IK1）
  - レイアウトの道具を部品に数える: 比率を保つ枠、高さが不揃いな格子、重ねる入れ物、幕（Dialog の一部）
  - 部品でない WinUI 3 Gallery のページ（Fundamentals・Design・Accessibility・Motion・Windowing・System・Shell）を部品の範囲に入れる（Gallery のページとしては G1 の設計で扱う）

Decision（テーマの土台、行 TH1。Grill の 4 巡目と 5 巡目でオーナーが決定、Issue #868・#872）:
  テーマの値は 1 つの不変のオブジェクト（`FluentTheme`）で、丸ごと差し替える。密度とアクセントの色も、その欄。
  OS の見た目（明暗、ハイコントラスト、アクセントの色）は Core の型と鍵（`SystemAppearance`）で、ウィンドウが根で置く（行 LC1 のロケールと同じ形）。
  テーマの部品は、部品ごとに Effect を 1 つ持ち、テーマのシグナルを読んで、見た目を木の setter で書く。
  テーマの鍵は既定値を持たない（§2.13 に合わせ、§13.2 の「既定値を持つ」を直した）。
  型と鍵は Theme.Fluent。根では、アプリが `[assembly: WindowTheme(typeof(FluentRoot))]` で選んだ時だけ、生成したモジュール初期化子が書いた 1 つの包みが置く。テストは `HeadlessOptions.RootWrapper` で渡す。アプリは `FluentTheme.RequestForWindow` で窓ごとのテーマを求める（PR #882 のレビューの後、Issue #879 の Grill でオーナーが決定）。トークンは microsoft/fluentui の `packages/tokens`（コミット `1f59fc2`）から生成する。ハイコントラストは OS の 8 色から作る。密度は `Standard` と `Compact`。切り替えはその場で変える（Issue #879 の Grill でオーナーが決定）。

Reason:
  1,000 個のボタンを NativeAOT で測った（`docs/benchmarks/th1-theme-follow.md`。CPU の負荷 77〜100% の下なので、形の間の比と、数・バイトを読む）。部品ごとに Effect 1 つの形は、切り替え 1 回が 1.4 ms、作る時の割り当てがボタン 1 つに 2.6 KB、生きている Scope が 1,002 で、切り替えもホバーも 0 バイトだった。
  Flutter の `ThemeData` と zed のテーマも、1 つのオブジェクトを丸ごと差し替える。比べた 3 つとも、OS の見た目をデザインシステムより下の層に置く。

Rejected:
  - 見た目ごとにテーマの `Computed` を `Bind` する（ボタン 1 つに Computed 8 個と Effect 8 個。切り替え 3.5 ms、作る時間 11.0 ms 対 3.6 ms、作る時の割り当て 8.0 KB 対 2.6 KB、生きている Scope 8,002 対 1,002。部品ごとに Effect 1 つの形の 2.6〜3.1 倍。TH1 の Grill の 5 巡目、Issue #872）
  - 描く時にトークンを引く（ノードの塗りにトークンの番号を持ち、描く段で今のテーマの表から引く。Avalonia の `DynamicResource` に近い。描く段のすべての塗りに確認が入り、テーマを使わない木もその費用を払う。近い形の「木を 1 度歩いて書き直す」は、切り替えが 1.2 ms で、部品ごとに Effect 1 つより 0.18 ms 短いだけだった。同じ Grill）
  - テーマが変わったら部分木を作り直す（切り替え 12.5 ms、1 回に 3.6 MB を割り当てる。フォーカス、欄の文字、スクロールの位置を失う。同じ Grill）
  - トークンごとにシグナルを置く（テーマの値を 1 つのオブジェクトにすると決めた。Issue #868）
  - テーマの鍵に既定値を持たせる（§2.13 の「値がシグナルの鍵は既定値を持たない」と食い違う。遅れて作る既定値のシグナルは、ウィンドウとテストの間で共有される。Issue #838・#868）
  - アプリが根の関数をテーマで手で包む（包み忘れが実行時まで見つからない。アプリは属性で選び、包むのは生成したコード。Issue #879 の Grill でオーナーが決定）
  - Theme.Fluent が自分の包みを属性で示し、参照するだけで登録する（Issue #879 の 1 巡目の決定。アイコンだけを使うアプリ、たとえば `benchmarks/XylemUI.E2E` も包まれ、トークンとテーマの型がトリミングで落ちない。PR #882 のレビューの後、同じ Grill でオーナーが改めた）
  - 登録した包みを依存の順に重ねる（Issue #879 の 1 巡目の決定。包みが 2 つあると、窓の背景と題名の棒の持ち主が 2 つになる。2 つの属性はビルドのエラー XYLEM010 にした。同じ）
  - 登録をプロセスに 1 つの表に置き、ヘッドレスのテストも読む（テストの間で残り、テストがアプリの登録に依る。テストは `HeadlessOptions.RootWrapper` で渡す。同じ）
  - 部分木の `FluentTheme.Current.Provide` で窓の背景と題名の棒も変える（部分木の値が窓の持ち物を変え、2 つの部分木が違う値を置くと決まらない。窓のテーマは `RequestForWindow` で求める。同じ）
  - ハイコントラストを明か暗に写すだけにする（Avalonia の Windows の形。利用者の選んだ色を使えず、要件 5 に届かない。Issue #879 の Grill でオーナーが決定）
  - テーマの切り替えを動かす（Flutter の `AnimatedTheme`。TH1 ではその場で変える。動かす形は、要るなら別の行で Grill から始める。同じ Grill）
  - Theme.Fluent の部品の関数を `using static` で `Primitive` と並べて呼ぶ形を勧める（同じ名前の `Button` で、C# は省いた引数の無い `Primitive.Button` を黙って選ぶ。`Fluent.Button` と名前を付けて呼ぶ。同じ Grill）
  - テーマの型と鍵を Core に置く（Core はデザインを持たない、設計書 §2.9.1。同じ Grill）

Decision（ブランドの 16 段の作り方、行 TH1。Issue #899 の Grill でオーナーが決定）:
  OS のアクセントの色（`Accent` の 1 色）をキーにして、Fluent の theme designer の曲線（Lab の 2 本の 2 次ベジェ、制御点 2/3 と 1/3、ねじれ 0）で 16 段を作る。各段の明度は、theme designer の色相ごとの表でなく、`brandWeb` の各段の $L^*$ にする（設計書 §13.2「ブランドの 16 段の作り方」）。

Reason:
  明度を `brandWeb` に揃えると、Fluent の別名の色が組む 4 組の対比が、色相によらず `brandWeb` とほぼ同じになる。4 組は、ブランドの背景とホバーの上の白の文字、白の上の明の `colorBrandForeground1`、`#292929` の上の暗の `colorBrandForeground1` である。4,105 個のキーで最小 4.90 だった（`docs/benchmarks/th1-accent-ramp.md`）。キーが 1 色なので、ハイコントラストで OS の 7 色が 1 色になっても壊れず、1 色しか返さない macOS と Linux でも同じ規則になる。theme designer も 1 色のキーから作り、Avalonia も `Accent` だけを読んで残りを作る。

Rejected:
  - OS の 7 色を、明度の近い段にそのまま置き（AccentDark3 → 20、Dark2 → 50、Dark1 → 80、Accent → 90、Light1 → 100、Light2 → 130、Light3 → 150）、残りを Lab で補間する。測った青でも、`#292929` の上の暗の `colorBrandForeground1`（段 100 の Light1 `#0091F8`）が 4.44 で、WCAG の 4.5 に届かない。ハイコントラストで 7 色が `#A1BFDE` の 1 色になると、段がほぼ 1 色になり、白の文字とブランドの背景が 1.91 になる。WinUI は暗のテーマで AccentLight2 を塗り、その上の文字を黒にする。Fluent v9 の暗のトークンは白の文字なので、この組も写せない。ほかのアクセントで OS が返す 6 段の対比は、XylemUI が決められない（Issue #899 の Grill）
  - OS の 7 色を折れ線の点にし、各段の明度だけを `brandWeb` に揃える。対比は守られ、測った青では 4 組とも 0.1 以内で `brandWeb` と同じだった。一方で、`SystemAppearance.Accent` と `FluentTheme.Create` の `accent` を 7 色の値に変える必要がある。1 色しか返さない macOS と Linux では別の規則が要り、同じアクセントの色が OS ごとに違って見える（設計書 §13.2 の「全OSで同じ見た目」）。同じ Grill
  - theme designer の計算をそのまま使う（明度は `colors/hueMap.ts` の色相ごとの表）。測った青で、明度が L\* 0.9〜86.0 になり、`#292929` の上の暗の `colorBrandForeground1`（`brand[100]`）が 3.75 だった。theme designer 自身はこのトークンを `brand[110]` に替えるが（`utils/getOverridableTokenBrandColors.ts` 70〜75 行目）、それでも 4.48 で、固定したトークンの対応とも違う。段 160 も `brandWeb` の L\* 95.4 より暗い。同じ Grill
  - 制御点を theme designer の画面の既定（Vibrancy 0、つまり 0 と 0）にする。キーを `brandWeb` の段 80 にすると、キーより明るい段の彩度が早く落ちる。`brandWeb` との色差は最大 ΔE 18.7 で、2/3 と 1/3 の 10.9 より大きい。同じ Grill

Decision（テーマの値の型の文字列、行 TH2。Issue #998 でオーナーが決定）:
  テーマの値の型（トークンの 6 つの型、`FluentTheme`・`FluentSizes`・`FluentShadow`・`FluentTextStyle`・`ButtonStyle`、Core の `SystemAppearance`・`HighContrastColors`・`Color`・`BoxShadow`）は record のままにし、`ToString` を手で書いて型の名前を返す（形 A。設計書 §13.2「値の型の文字列」）。

Reason:
  コンパイラが作る `ToString` は `PrintMembers` を呼び、どのコードも呼ばなくても NativeAOT が欄の名前の凍った文字列と一緒に残す。手で書いた `ToString` はそれを呼ばないので、NativeAOT が落とす。15 の型に当てて、ThemeFollow の実行ファイルが 61,440 B、ILC の map が 59,690 B 減った（`docs/benchmarks/th2-record-tostring.md`。Issue #998 の 8 つの型だけの試しでは 58,368 B と 57,374 B）。値の等しさと `with` は残る。OS の見た目のシグナルが同じ値を知らせないことと、アプリがトークンの組を `with` で差し替えることに要る。

Rejected:
  - ふつうの struct にして、等しさを手で書く（形 B）。減るのは 50,688 B で、形 A より少ない。`HighContrastColors` を名前付きの引数で作る書き方が使えなくなる。`FluentColors` は 1,128 B の struct になり、`FluentTheme.Colors` を読むたびにその全体を写す。Issue #998
  - record をやめて参照で比べる（形 C）。`with` が使えなくなり、テーマの比べが値でなくオブジェクトの同一性になる。同じ値を作り直したテーマも別のものとして知らせる。Issue #998

  行 TH3 が、この 15 の型の `ToString` を下の TH3 の形（JIT では値、NativeAOT の発行では型の名前）に改めた（Issue #1004 の Grill の 2 巡目の決定 2）。record のままにすることと、形 B・形 C を採らないことは変わらない。

Decision（record の文字、行 TH3。Issue #1004 の Grill の 1 巡目と 2 巡目でオーナーが決定）:
  出荷する 7 つのアセンブリのすべての record の `ToString` は、feature switch `XylemUI.RecordValueText.IsSupported` で分け、JIT では値の文字、NativeAOT の発行では型の名前を返す。switch は XylemUI.Core のパッケージの targets が NativeAOT の発行の時だけ切る。抜けは反射の確かめの助けで止め、出荷する各アセンブリのテストのプロジェクトが当てる（設計書 §0.1「record の文字」）。

Reason:
  コンパイラの `ToString` は仮想なので、どのコードも呼ばなくても NativeAOT が `PrintMembers` と欄の名前の凍った文字列を残す。switch を切った ThemeFollow は 62,464 B 小さく、いつも型の名前を返す形と同じ大きさだった（`docs/benchmarks/th3-record-switch.md`）。record を文字として読むのは xUnit の失敗の文とデバッガで、JIT ではそこで値が出る。

Rejected:
  - いつも型の名前を返す（行 TH2 の形 A を全部の record に当てる）。NativeAOT の大きさは switch の形と同じ（ThemeFollow で同じ 5,521,408 B、map の差 +64 B）で、テストの失敗の文とデバッガで値が出ない（`Expected: Rect / Actual: Rect`）。Flutter・Avalonia・GPUI の幾何と色の型は、デバッグで値を出す。Issue #1004 の 1 巡目
  - 値を書く短い `ToString` を手で書く（Avalonia 12.1.4 の `src/Avalonia.Base/Rect.cs` 576〜583 行目の `"{0}, {1}, {2}, {3}"`、Flutter 3.47.8 の `engine/src/flutter/lib/ui/geometry.dart` 933 行目の `Rect.fromLTRB(…)`）。どのビルドでも値が出るが、仮想なので NativeAOT がすべての型の書式のコードを残す。量は測っていない。同じ巡
  - コンパイラの `ToString` のまま残す。ThemeFollow で 62 KB（`PrintMembers` 29,565 B、凍った文字列 14,160 B ほか）が残る。同じ巡
  - 抜けをアナライザーで止める（リポジトリだけのアナライザーのプロジェクトを新しく作るか、`XylemUI.Analyzers` に足す）。見るのは構文で、ILC が枝を畳める形か（switch を static の欄に覚えていないか、属性が付いているか）を確かめられない。反射の助けは、JIT で switch の両方の枝を走らせて振る舞いを確かめる。Issue #1004 の 2 巡目
  - `ToString` を生成器で書く。全 record に `partial` が要り、付け忘れを止める診断が別に要る。今の `XylemUI.Generators` は Core・Text・Imaging では走らず（`Directory.Build.props` の生成器の条件）、7 つのアセンブリの record は 166 で、行 TH2 の 15 の型を除いた 151 のうち 135 がその 3 つにある（Core 116、Text 22、Imaging 1 の 139 から、行 TH2 の Core の 4 つを除く）。同じ巡
  - record をふつうの struct や class にする（行 TH2 の形 B と同じ理由。値の等しさと `with` をコンパイラが作らなくなる）。Issue #1004 の 1 巡目
  - `LayoutAlgorithm` の基底の `ToString` に `sealed` を付ける（1 巡目の決定 4）。減るのは 34 B だけで、NativeAOT の文字が派生の名前でなく `"LayoutAlgorithm"` になる。2 巡目で改めた
  - switch のクラスを公開する。アプリが自分の record に使えるが、公開の API が増え、アプリの record の文字はアプリが決めるという線（`UiMessage` の派生の扱い）と合わない。switch を切った既定では大きさは同じ。2 巡目
  - switch を各アプリが切る。書き忘れたアプリは ThemeFollow で 62 KB を余分に持つ。.NET の `EventSourceSupport`・`DebuggerSupport` も、枠組みの targets が NativeAOT の既定を決める。2 巡目
  - switch を `PublishAot` を条件にした `ItemGroup` で切る。ビルドの `runtimeconfig.json` にも入り、JIT でも値の文字が消える。`_IsPublishing` を足すと `msbuild -t:Publish` では効かない。同じ巡

Decision（入れ物の組の前半、行 B3。Grill の 8 巡目でオーナーが決定、Issue #914）:
  Viewbox は Core の要素（変形と layout のノード）、Stack と Switcher は B3 の Primitives。
  SplitView の大きさは区画ごとの重みと、区画ごとの「窓の大きさが変わっても画素で保つ」印で持つ。
  Tabs の選択はキーの付いた一覧と `Signal<TKey>` で持ち、何も選ばない状態を持たない。選ばれたタブを閉じた後は、次、無ければ前のタブを既定にし、閉じる操作は要求として出す。

Reason:
  D14 は「比率を保つ枠」と「重ねる入れ物」を、レイアウトの道具として部品に数えなかった（上の「出す部品の範囲」の Rejected）。Viewbox は中身を縮める変形で、比率を保つだけの枠とは違う。Stack と Switcher は、どれを見せるかの選択と a11y を持ち、重ねるだけの入れ物と違う。
  重みだけでは、横の道具の区画が窓の大きさに合わせて伸び縮みする。GtkPaned は `resize-start-child` で、窓に合わせて変わる区画を選ばせる。
  UIA の Tab の制御の種類は選択が必須で（Microsoft Learn の「Tab Control Type」の Required Control Patterns の表、IsSelectionRequired が TRUE で「Tab controls always require that a selection be made」）、Avalonia の TabControl も `SelectionMode.AlwaysSelected`（12.1.4 の `TabControl.cs` 95 行目）。APG、WinUI、zed の `Neighbour` は、閉じたタブの次を選ぶ。

Rejected:
  - Viewbox を Primitives の部品にする（Image と ScrollView と同じく layout と変形のノードで、Core の要素が持つ。言葉は `ImageFit` を使う）
  - SplitView の大きさを重みだけで持つ（zed の `flexes`、Dock の `Proportion` だけの形。横の道具の区画が窓に合わせて伸びる）
  - Tabs の選択をインデックス（`Signal<int>`）で持つ（Flutter の `TabController.index`、WinUI と Avalonia の `SelectedIndex` の形。前のタブを閉じたり並べ替えたりすると選択がずれ、行 DK1 のグループの間の移動に使えない）
  - 選ばれたタブを閉じた後、最近使った順で選ぶのを既定にする（zed v1.25.3 の既定、`assets/settings/default.json` 1511 行目の `"activate_on_close": "history"`。部品が選んだ履歴のキーの一覧を持つことになる。行 DK1 の選択肢にする）

Decision（テーマが使える見た目の API、行 B11。Grill の 12 巡目、Issue #927）:
  余白（margin）、絶対の位置と inset、並びの逆順、揃え、最小と最大の大きさを、公開の要素のメソッドにする（案 a）。

Reason:
  重ねたアバターと在席の印は、テーマだけに置く見た目の部品で（§13.1）、これらの API が要る。zed v1.25.3 は、重ねたアバターを並びの逆順と負の余白で重ね（`crates/ui/src/components/facepile.rs` 70・78 行目）、在席の印を角に絶対の位置で置く（`crates/ui/src/components/avatar.rs` 232〜234 行目）。今の公開の要素のメソッドには、どれも無い。

Rejected:
  - Theme.Fluent にだけ Core の内部を見せる（案 b）（ほかのテーマが同じ部品を作れない。見た目はテーマかアプリが被せる（§13.1）。今、Core が内部を見せているのは `XylemUI.Primitives` と `XylemUI.Theme.Fluent.Tests` で、`XylemUI.Theme.Fluent` には見せていない（`src/XylemUI.Core/XylemUI.Core.csproj` 74・78 行目）。Grill の 12 巡目、Issue #927）

Decision（チップの持ち主、行 B11。Grill の 13 巡目、Issue #931）:
  B11 のチップは見た目だけにする。絞り込みのチップは行 B1 の ToggleButton と SegmentedButton の見た目、消せるチップは行 B9 のトークンの欄、押せるカードは行 B1 の Button に被せる見た目、重ねたアバターの「+N」で一覧を開く形は行 B7 の Flyout を使う Primitive にする。

Reason:
  振る舞いを持つ形は、その振る舞いを持つ行に置く（§13.1「同じ機能は 1 つに数える」）。zed v1.25.3 の `Chip` も、押す口を持たない見た目だけの部品である（`crates/ui/src/components/chip.rs` 14〜25 行目）。

Decision（行 B11 の設計の PR #1316 の問い 1〜19、2026-12-13 にオーナーがすべて推奨のとおりに決定。Issue #1309 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7656817005 ）:
  B11 は揃えの口を足さない。`Margin` は `Padding` と同じ 3 つの多重定義で負の値を許し、`Absolute(left, top, right, bottom)` は 1 つの呼び出し、並びの逆順は `.Reverse()`、辺は物理の辺で受ける。在席の印の隙間は Core に足す円を抜く切り抜きで作る。頭文字は Fluent v9 の `getInitials`、Avatar は役 Image の節。重ねたアバターは数で溢れを分け、spread・stack・pie を持ち、「+N」は汎用の `Primitive.OverflowList` で、一覧の面だけがフォーカスを取る。区切り線は役 Separator。選べるカードは行 B2a の Checkbox に被せる見た目で、カードは入れ物のまま。キーの表記はキーごとの箱で、動作も受けてキーマップから引き、行 B8 はそれを使う。実装は 5 つの PR（設計書 §13.1「そのほかの組」）。

Reason:
  B11 の部品が要るのは公開済みの容器の揃えだけで、zed の重ねたアバターも `items_center` だけを使う。Mica の窓と画像の上では、背景の色の輪が後ろと合わない。テーマは Fluent v9 の値と形を写す。

Rejected:
  - B11 が `AlignSelf` だけを足す（B11 の部品が使わない口を足し、行 P02h の組を割る。問い 1）
  - `auto` の余白を持つ（同じ置き方に 2 つの書き方ができる。問い 2）
  - `.Absolute()` と `.Inset()` を分ける（`Inset` だけで relative のずらしを黙って許す。問い 3）
  - `RowReverse(...)`・`ColumnReverse(...)` を足す（並びの関数が 4 つになる。問い 4）
  - 論理の辺（start・end）で受ける（`Padding` と辺の名前が食い違う。別の名前の口を行 P03b4 で足す。問い 5）
  - 印に後ろの面の色の輪を描く（zed。Mica と画像の上で色が合わない。問い 6）
  - WinUI の頭文字の規則（最初と最後の語。テーマは Fluent v9 を写す。問い 7）
  - Avatar を役 Text にする（WinUI）か、節を作らない（Flutter）（在席の状態が絵からしか読めない。問い 8）
  - 幅で溢れを分ける、または両方を持つ（幅を変えるたびに「+N」の数が変わる。問い 9）
  - 「+N」の一覧で各人がフォーカスを取る（押す口の無い所に止まる所が増える。問い 10。Issue #1462 で覆した。下の「「+N」の一覧の中のフォーカス」）
  - pie を除く（Fluent v9 の部品がそろわない。問い 11）
  - 区切り線の節を作らない（Flutter、zed。中身のある区切り線が見出しの役を失う。問い 12）
  - 選べるカードを行 B4 の格子の一覧の選択だけで作る、または持たない（単独の選べるカードが作れない。問い 13）
  - Fluent の groupper を Primitive にする（カードの格子で Tab の回数が倍になる。問い 14）
  - キーの表記を文字だけで並べる（WinUI、zed。今の `ToDisplayString` で既に出せる。問い 15）
  - キーの表記が `KeyBinding` と `Keystroke` だけを受ける（利用者がキーを変えても付いていかない。問い 16）
  - キーの表記を行 B8 が持つ（見た目が 2 つになる。問い 17）
  - 実装を 3 つの PR にする（1 つの組の golden と a11y を PR ごとに見られない。問い 18）
  - 重ねたアバター専用の `AvatarGroupOverflow`（Primitives は見た目と用途を持たない。問い 19）

Decision（抜く切り抜き、行 R11。設計の PR #1334 の問い 1〜6、[PR #1334 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1334#issuecomment-7665548802)）:
  角丸の矩形（円を含む）の内側を消す切り抜きを、`DisplayList` と `DrawingContext` の `PushClipOut` と、要素の `ClipOut` で足す。角丸の切り抜きと同じ `MaxRoundedClips`（2）の枠を使い、抜いた範囲はヒットテストでも外れる。費用は内訳を分けて測り、大きいものから減らす（§5.0「抜く切り抜き」）。

Reason:
  行 B11 の Avatar の在席の印の周りを、Fluent v9 と同じ透明の隙間にするため（行 B11 の問い 6）。距離の符号を反転するだけで画素シェーダを変えずに描け、Avatar 200 個で CPU のフレームの p95 が §11.3 の予算に収まった（`docs/benchmarks/b11-badge-cutout.md`）。

Rejected:
  - `PushClip` に演算の引数（`ClipOp`）を足す（問い 1 の b。Skia の `clipRRect(rrect, op, doAntiAlias)`、`include/core/SkCanvas.h` 1075 行目と同じ形）（今の `PushClip` の呼び出しすべてに既定の引数が入る。Flutter 3.47.8 の dart:ui も `clipRRect` に演算を持たせない。`engine/src/flutter/lib/ui/painting.dart` 7093 行目）
  - 要素の口を足さず、Avatar を描く関数 1 つで描く（問い 2 の b）（`DrawingContext` に画像を描く命令を公開し、画像の読み込み中と失敗の時の切り替え（§5.0.4）を Avatar の中で書き直すことになる）
  - 要素の口だけにする（問い 2 の c）（描く関数で抜く形が書けない）
  - `MaxRoundedClips` を 3 に上げる（問い 3 の b）（状態を持つ命令すべてで、状態の行の書き込みと `BeginState` のループが 1 回分増える。R4d で 2 に決めた測定の前提が変わる）
  - 画像に角の半径を持たせ、画像の Avatar で角丸の切り抜きを使わない（問い 3 の c。GPUI の `paint_image`、zed v1.25.3 の `crates/gpui/src/window.rs` 5053〜5057 行目）（画像のシェーダに距離の計算が入る。別の行の仕事である）
  - 描画だけを抜き、ヒットテストは抜かない（問い 4 の b）（今の角丸の切り抜きはヒット領域も切る。Flutter 3.47.8 の `RenderClipPath.hitTest` も切り抜きの外を当てない。`packages/flutter/lib/src/rendering/proxy_box.dart` 2009〜2016 行目）
  - 1,000 個の場面で Draw の段の中央値を 1.0 ms 未満にすることを完了の条件にする（問い 5 の b）（抜く切り抜きの無い形がすでに 0.95〜0.96 ms で、増えをほぼ 0 にする必要がある。状態の中と外で同じシェーダを使う形は、R4d で状態の無い命令の GPU も延ばした）
  - 任意の道（path）も抜く（問い 6 の b）（Core に道を描く命令がまだ無い。Issue #1319 の範囲の外）
Decision（抜く切り抜きの実装の細部、行 R11 の PR #1353 の問い 1〜4。オーナーが推奨のとおりに決定、[PR #1353 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1353#issuecomment-7669152229)）:
  抜く印は `ClipCommand.Scale` の符号で持つ（問い 1）。描く段は変換、抜く切り抜き、不透明度の順に積む（問い 2）。状態の外の形か影 1 つを、次の状態の描画に空の状態で入れる（問い 3）。値は `NodeVisual` の参照 1 つで持ち、`NodeVisual` は 200 バイトになる（問い 4）（§5.0「抜く切り抜き」の「実装」の項）。

Reason:
  `ClipCommand` は 64 バイトのままで、レンダラもシェーダも変えない。不透明度 0 のノードでも当たりを切れる。1,000 個の Avatar で描く回数が 3,002 回から 2,003 回に、Draw の段の中央値が 1.46 ms から 1.01 ms になった（`docs/benchmarks/r11-clip-out.md`）。

Rejected:
  - 演算を別のフィールドで持つ（問い 1 の b。Skia の `SkClipOp`、`include/core/SkClipOp.h` 14 行目）（`ClipCommand` が 64 バイトを超え、レンダラが状態の行に書く時に符号へ直す処理が要る）
  - 不透明度の内側に積む（問い 2 の b）（画素は同じで、層が要る時の層の大きさだけが変わる）
  - 2 つ以上続く形と角の無い矩形の塗りも入れる（問い 3 の b）（状態の中の塗りは矩形の覆いを計算するので、画素の一致を別に確かめる必要がある）
  - 変換と抜く切り抜きを、まれな値の class に移す（問い 4 の b）（変換を持つノードの描く段に参照が 1 つ増える）

Decision（選べるカードの箱とキー、行 B11 の実装の 5 つ目の PR #1326 の問い Q1・Q2、2026-12-13 にオーナーがすべて推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1326#issuecomment-7665552104 、Issue #1309 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7665553285 ）:
  選べるカードはチェックボックスの箱を描かず、選択の背景と枠の色で選ばれていることを見せる（Q1）。Space に加えて、カード自身にフォーカスがある時だけ Enter で切り替える（Q2）。

Reason:
  Fluent v9 は選択を持つ checkbox の input を見えなくし（`useCardStyles.styles.ts` 395〜403 行目の `hiddenCheckbox`、496 行目）、右上の `select`（388〜393 行目、489 行目）はアプリが渡す `floatingAction` を置く所である。Enter で切り替え（`useCardSelectable.ts` 82〜90 行目）、押下やキーの的が中のフォーカスできる要素の中にあれば切り替えない（`useCard.ts` 62〜77 行目）。

Rejected:
  - 右上にチェックボックスの箱を描く（Fluent v9 は箱を描かない。右上は `floatingAction` の場所。問い Q1）
  - Space だけで切り替える（Fluent v9 の Enter で切り替える振る舞いと違う。問い Q2）

Decision（横向きの Card の残りの幅、行 B11 の実装の 5 つ目の PR #1326 の問い Q3、2026-12-13 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1326#issuecomment-7670807513 ）:
  Core に公開の flex-grow を足す設計の PR を先に出し、入ったら横向きの Card を `Row` にして Grid を外す（行 L18、Issue #1365）。PR #1326 は横向きの Card の Grid を残し、行 L18 の実装が外す。

Reason:
  横向きの Card は、最後の CardHeader か CardFooter に残りの幅を取らせる（Fluent v9 `f9720c3` の `useCardStyles.styles.ts` 127〜130 行目の `flexGrow: 1`）。Core の `FlexGrow` は `LayoutStyle` が `internal readonly record struct`（`src/XylemUI.Core/Layout/LayoutStyle.cs` 10 行目）なので公開の口が無く、PR #1326 は Grid の残りの幅の列で書いた。Grid を使う部品は、縦の Card と区切り線だけを使うアプリにも Grid の layout のコードを持ち込み、NativeAOT の実行ファイルが 94,720 B 増えた（PR #1326 の本文の Risk）。比べた実装はどれも項目を伸ばす口を公開する（Flutter 3.47.8 の `Expanded`、`packages/flutter/lib/src/widgets/basic.dart` 6021 行目。zed v1.25.3 の `flex_grow`、`crates/gpui/src/styled.rs` 224 行目）。

Rejected:
  - 横向きの Card を Grid のままにし、実行ファイルの増えを受け入れる（Card を使うどのアプリにも Grid のコードが残る。アプリが項目を伸ばす口も無いまま。問い Q3 の b）

Decision（公開の伸び縮み、行 L18 の設計、Issue #1365。2026-12-22 にオーナーが問い 1〜4 を推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7954672308 ）:
  `.FlexGrow(float)`・`.FlexShrink(float)`・`.FlexBasis(float?)` の 3 つを、CSS の名前の要素のメソッドとして公開する。`.FlexGrow` は grow だけを書き、basis は auto のまま。Spacer は足さない（§2.13「伸び縮み」）。同じ日に、問い 2 で示した「伸びる子が 1 つなら basis の auto と 0 は同じ大きさ」という前提が、中身が入る時だけの話だと分かり（PR #1579 のレビューの B1）、誤りを伝えて聞き直した。答えは「`.Flex(n)` も足す」で、grow n・shrink 1・basis 0 をまとめて書く `.Flex(n)` も公開する（https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7955014347 ）。

Reason:
  揃えのメソッドを CSS の名前で 1 つずつ公開した決定（行 P02h1・P02h）と同じ形になり、GPUI の `flex_grow`・`flex_shrink`・`flex_basis`（zed v1.25.3 の `crates/gpui/src/styled.rs` 217・224・245 行目）とも並ぶ。grow だけを書く形は CSS の `flex-grow` の意味のままで、Fluent の横向きの Card の `flexGrow: 1` もこの形である。部品の中でも shrink 0 が 8 つの部品で使われ、アプリにも縮めない口が要る。

Rejected:
  - まとめて書く 1 つのメソッド `.Flex(grow, shrink, basis)` だけにする（CSS の `flex`。揃えのメソッドの形とそろわない。問い 1）
  - 短い名前 `.Grow`・`.Shrink`・`.Basis` にする（作者が問いを作る前に退けた案で、問い 1 の選択肢には入れていない。CSS の名前とずれ、部品の中の `ThemeLayout.Grow` は `MinWidth` 0 も書くので、同じ名前で意味が違う口になる）
  - 3 つだけにし、中身が入りきらない時の違いは設計と XML ドキュメントに書く（聞き直しの選択肢の 1 つ。横のラベルを縮めずに残りを取る形を、`.FlexGrow(n).FlexShrink(1).FlexBasis(0)` と 3 つ書かないと作れない）
  - `.FlexGrow(n)` が basis 0 も書く（問い 2 と聞き直しの選択肢。CSS の `flex-grow` と同じ名前で動きが違う）
  - shrink を今は公開せず、名前のある行に分ける（部品の中で使っている口を、アプリだけが書けない。問い 3）
  - `Elements.Spacer(float flex = 1)` を足す（Flutter の `Spacer` の形。`Box().FlexGrow(1)` と同じで、CSS・GPUI・Avalonia・WinUI は持たない。問い 4）

Decision（Avatar の変わる状態、行 B11 の実装の 3 つ目の PR #1392 の問い 1、2026-12-19 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1392#issuecomment-7845353154 ）:
  `AvatarOptions` の `Activity`・`Presence`・`OutOfOffice`（と `PersonaOptions`・`PresenceBadgeOptions` の同じ欄）は、値でなくシグナルで受ける。

Reason:
  値では状態が変わるたびに Avatar を作り直すので、輪と縮みの `Transition`（§13.1「動き」）が働かない。前例は §13.1 の `ProgressOptions.State`。

Rejected:
  - 値で受ける（設計の提案の形。状態の切り替えが動かない。問い 1）

Decision（Active の輪の広がり、行 B11 の実装の 3 つ目の PR #1392 の問い 2、2026-12-19 にオーナーが決め直した。https://github.com/YUKIKEDA/XylemUI/pull/1392#issuecomment-7845801543 。前の記録 https://github.com/YUKIKEDA/XylemUI/pull/1392#issuecomment-7845353154 の (c) を置き換える）:
  輪と影は、`Animation` の値を読む描画の関数で描く。描画の関数は、顔の箱から外へ、今の余白の所に影と太さ ringWidth の輪を描き（余白の幅も同じ ringWidth から出す。PR #1392 のレビューの O2）、値かテーマが変わると描画の関数を差し替えて描き直す（`Fluent.ScrollBar` の形）。動きは 500 ms（`durationUltraSlow`）で、Active へは `curveEasyEaseMax`、ほかへは `curveDecelerateMin`。不透明度は今の `Transition` のまま。動きを減らす OS の設定では終わりに飛ぶ。

Reason:
  Fluent v9 の輪は、太さ ringWidth の枠の円である（fluentui `1f59fc2` の `packages/react-components/react-avatar/library/src/components/Avatar/useAvatarStyles.styles.ts` 54〜57 行目）。広がる間も線の太さは変わらず、動くのは疑似要素の `margin` だけである（同 45〜49 行目、500 ms）。前の決定は「輪は塗りの円なので、拡大と見た目は同じ」という誤った前提の上にあった。描画の関数は Fluent と同じ見た目で、layout は走らない。`Animation`（`src/XylemUI.Core/Animation/Animation.cs` 76・109 行目）と描画の関数の差し替え（`src/XylemUI.Theme.Fluent/Fluent.ScrollBar.cs` 94〜97 行目）は、Core に足すものが無い。

Rejected:
  - (b) 輪の節の `Absolute` を毎フレーム書き直す（見た目は同じだが、動きの間は layout が走る。問い 2）
  - (c) 拡大の `Transform` で動かす（PR #1392 の最初の形。動き始めの線が細い。大きさ 32 で 1.6 px、96 で約 3.43 px。問い 2）
  - Core の `Transition` に余白を足す行を立てる（Core に足さずに同じ見た目にできる）

Decision（名前も頭文字も無い Avatar の a11y の名前、行 B11 の実装の 3 つ目の PR #1392 の問い 3、2026-12-19 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1392#issuecomment-7845353154 ）:
  名前も頭文字も無い Avatar は、在席と活動の文だけを名前にする（無ければ空）。

Reason:
  Fluent v9 はこの場合 `aria-label` を付けない。在席と活動は絵からしか読めない（§13.1「a11y」の理由）。

Rejected:
  - 名前を空のままにする（在席の状態が支援技術に届かない。問い 3）

Decision（頭文字の大文字、行 B11 の実装の 3 つ目の PR #1392 の問い 4、2026-12-19 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1392#issuecomment-7845353154 ）:
  頭文字は `ToUpperInvariant` で大文字にし、1 字が 2 字になる対応（ß を SS にするなど）は持たない。

Reason:
  1 字が 2 字になると、頭文字が 3 字以上になりうる。

Rejected:
  - 特殊な対応表を足して JavaScript の `toUpperCase` と同じにする（問い 4）

Decision（Persona と Avatar の大きさ、行 B11 の実装の 3 つ目の PR #1392 の問い 5、2026-12-19 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1392#issuecomment-7845353154 ）:
  `AvatarOptions.Size` は `int?` にする。null は「渡していない」で、Avatar だけなら 32、Persona の中なら Persona の `Size` の大きさになる。アプリが Avatar に大きさを渡した時は、Persona の `Size` に勝つ。

Reason:
  Fluent v9 の Persona は、自分の大きさを Avatar の `defaultProps` として渡すだけで、Avatar の slot に渡した size が勝つ（`packages/react-components/react-persona/library/src/components/Persona/usePersona.ts` 43〜52 行目）。名前と在席も同じ順にする。作りやすさは理由にしない。

Rejected:
  - Persona の `Size` がいつも勝つ（PR #1392 の最初の形。`int` の既定 32 では渡したかどうかを区別できなかった。問い 5）

Decision（「+N」のボタン、行 B11 の実装の 4 つ目の PR の問い 1、2026-12-19 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7857631308 ）:
  `Primitive.OverflowList` は渡された要素をボタンにする。フォーカスを取り、押下・Enter・Space で一覧を開閉し、役 Button で開閉の状態を持つ。

Reason:
  `DropDownButton` が中身からボタンを作るのと同じ形で、Fluent v9 の引き金も素の `<button>` に `PopoverTrigger` が開閉と `aria-expanded` を付ける（`packages/react-components/react-popover/library/src/components/PopoverTrigger/usePopoverTrigger.ts` 45〜49・74 行目）。

Rejected:
  - アプリが `Primitive.Button` を作って渡し、`OverflowList` は Flyout と a11y だけを付ける（押す口と役が分かれ、開閉の状態を読ませられない。問い 1 の b）

Decision（`OverflowListOptions` の欄、行 B11 の実装の 4 つ目の PR の問い 2、2026-12-19 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7857631308 ）:
  欄は `Name`・`Placement`・`Motion` で、数を持たない。「さらに N 人を表示」と「+N」の文字は、テーマの `Fluent.AvatarGroup` が `PrimitiveStrings` から作る。

Reason:
  Fluent v9 でも、この文は人専用の `AvatarGroupPopover` が持つ（`packages/react-components/react-avatar/library/src/components/AvatarGroupPopover/useAvatarGroupPopover.tsx` 135〜147 行目）。汎用の Primitive は「人」を知らない。

Rejected:
  - `Count` の欄を持ち、Primitive が人の文を作る（問い 2 の b）

Decision（重ねたアバターの中の各人の設定、行 B11 の実装の 4 つ目の PR の問い 3、2026-12-19 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7857631308 ）:
  `AvatarOptions.Color` を `AvatarColor?` にし、null は単独で Neutral、重ねたアバターの中で Colorful にする。重ねたアバターに渡した人の設定が `Size` を持つか `Shape = Square` なら `ArgumentException` を投げる。

Reason:
  Fluent v9 の群れの項目は大きさと形を受けず、色の既定は colorful である（`react-avatar/library/src/components/AvatarGroupItem/AvatarGroupItem.types.ts` 23 行目、`useAvatarGroupItem.ts` 30〜31・42 行目）。

Rejected:
  - 渡されたまま使う（群れの既定が灰色になり、Fluent と違う。問い 3 の b）
  - 群れでは Neutral を Colorful に読み替える（群れの中で Neutral を書けない。問い 3 の c）

Decision（「+N」のツールチップ、行 B11 の実装の 4 つ目の PR の問い 4、2026-12-19 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7857631308 ）:
  テーマは「+N」のボタンに、名前と同じ文の `Primitive.Tooltip` を付ける。

Reason:
  Fluent v9 の `AvatarGroupPopover` は、引き金を同じ文のツールチップで包む（`useAvatarGroupPopover.tsx` 142〜147 行目、`renderAvatarGroupPopover.tsx` 23〜25 行目）。

Rejected:
  - ツールチップを出さない（問い 4 の b）

Decision（「+N」の一覧の中のフォーカス、Issue #1462 の問い 1〜3、2026-12-20 にオーナーが推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/issues/1462#issuecomment-7879907974 ）:
  一覧の各人がフォーカスを取る。開くと最初の人にフォーカスが行き、上下の矢印と Home・End で動き、端では回らない。Tab で止まる所は一覧の中で 1 つのまま。フォーカスの見た目は「+N」のボタンと同じ `colorStrokeFocus2`・`strokeWidthThick` の内側の輪である。問い 10 の「各人がフォーカスを取る形は採らない」を覆す。

Reason:
  面だけがフォーカスを取ると、NVDA は面の名前だけを読み、役 List の子を飛ばす（NVDA release-2026.3.2 の `source/NVDAObjects/behaviors.py` 111〜122・137 行目）。UIA のアプリにはブラウズモードが無いので、矢印でも各人が読まれない。WinUI の ListView（`ListViewBase_Partial_Interaction.cpp` 809〜820・3385〜3389 行目）と Avalonia 12.1.4 の `ListBoxItem`（`ListBoxItem.cs` 31 行目）は、項目がフォーカスを取る。Tab で止まる所は増えないので、問い 10 の理由は守られる。

Rejected:
  - 一覧がフォーカスを持ち、ActiveDescendant を動かす（ARIA の listbox。WinUI と Avalonia に無く、要素に ActiveDescendant を付ける口が要る。問い 1 の B）
  - 問い 10 のまま、面の説明に名前を並べる（矢印では読まれない。問い 1 の C）
  - Fluent の一覧の Option の見た目にする（問い 2）
  - 端で反対の端へ回る（問い 3）

Decision（チャートの置き場、行 CH1。Grill の 13 巡目、Issue #931。2026-12-24 に取りやめた。すぐ下の「チャートを作らない」）:
  チャートは、ほかの部品と同じく Primitives とテーマに置く。ゲージは行 B6 の Meter の見た目、スパークラインは行 B6 の「数値の強調」と同じくテーマだけの部品にする。

Rejected:
  - チャートを別のアセンブリにする（案 a）（使わないコードは NativeAOT が落とすので、実行ファイルの大きさの理由が弱い。別にするなら、その前に Gallery の実行ファイルで大きさを測る。Grill の 13 巡目、Issue #931）


Decision（チャートを作らない。2026-12-24 にオーナーが決定、[Issue #1845 のコメント 8014404726](https://github.com/YUKIKEDA/XylemUI/issues/1845#issuecomment-8014404726)）:
  XylemUI はチャートを作らず、ロードマップの行 CH1 を消す。次の決定は使わない: ゲージを行 B6 の Meter の見た目にする決定（Grill の 11 巡目、Issue #918。ゲージも作らないことは、2026-12-24 にオーナーが「消す」と答えた、[PR #1852 のコメント 8015742707](https://github.com/YUKIKEDA/XylemUI/pull/1852#issuecomment-8015742707)。HyperPlot にもゲージの記述は無い）、チャートの置き場とスパークラインの決定（Grill の 13 巡目、Issue #931、すぐ上）、行 CH1 の Grill の 1 巡目の 4 件（種類の範囲、種類ごとの部品、凡例で強調、矢印キー。Issue #1845）。
  Meter（行 B6）、描く関数の a11y の子の節（`AccessibleChildren`、行 AX1）、日付の期間の書式（行 B12 と SC1 が使う）は、ほかの行のためにあるので残す。

Reason:
  オーナーの答え「やっぱりチャートは不要で進めてください」（2026-12-24、[Issue #1845 のコメント 8014404726](https://github.com/YUKIKEDA/XylemUI/issues/1845#issuecomment-8014404726)）。

Rejected:
  - 行 CH1 の Grill を続け、チャートを Primitives とテーマに置く（Issue #931 の決定。オーナーが取りやめた）
  - ゲージだけを Meter の見た目として残す（オーナーが「消す」と答えた、PR #1852 のコメント 8015742707。Fluent でもゲージはチャートのパッケージに入る）
---

## アクセシビリティ（UIA）

Decision:
  a11y の情報（`AccessibilityInfo`）は UiTree の表に置き、役を持つノードから別の a11y の木を作る（P02g の Grill、Issue #620）。
  木は最初の `WM_GETOBJECT` で作り始め、印の付いた節だけを layout の後に直して渡す。
  UIA は AccessKit（C の bindings の release の静的ライブラリ）に任せ、変わった節だけを `TreeUpdate` で渡す（spike S10、Issue #623）。

Reason:
  S10 で、静的 CRT の NativeAOT にリンクでき（+253 KB）、本物の UIA のクライアントが読み、TextPattern と変わった節だけの更新を持つことを確かめた。
  UIA のパターン・イベント・スレッド・TextPattern を自分で書く量が無くなり、GPUI と同じ実装の上に立つ。

Rejected:
  - 手書きの vtable で UIA を全部書く（値を箱に入れずに返せるが、パターン・イベント・TextPattern を全部書く。Grill の Q1 で一度これに決めたのは、AccessKit に出来合いの Windows のライブラリが無いという誤った前提による。PR #621 のレビュー）
  - source-generated COM（Avalonia の形。F1 で実行ファイルが 0.43 MB 増え、値を `object` に箱詰めする）
  - AccessKit をソースから作る（Rust のツールチェーンを vendor のビルドに足す。release の静的ライブラリで足りる）
  - 毎フレーム木を全部作って渡す（GPUI の形。変化の無いフレームにも木の大きさに比例する費用がかかる）
  - MSAA の `IAccessible` を返す（Flutter の Windows の既定。UIA のクライアントは代理を通して読む）
  - 操作の要求を、鍵つきの共有のキューで UI スレッドへ渡す（窓の HWND への `PostMessage` なら、鍵が要らず、Windows のメッセージの順に乗る。Issue #637）
  - 範囲の外の行に、UIA の IsOffscreen が true になる矩形を書く（AccessKit は IsOffscreen を出さず、子を切る親の外の節を木から外す。Issue #637）
  - スクロールの操作（ScrollUp など）を持つ（accesskit_windows 0.35.1 に UIA の Scroll のパターンが無く、届かない。Issue #637。Grill の 7 巡目で覆した: macOS と Linux の adapter が読み、Windows も上流に Scroll のパターンが入れば読むので、行 AX4 で上流を待たずに書く。Issue #912。行 AX4 で前提を直した: 同梱の accesskit_macos 0.27.2 と accesskit_atspi_common 0.21.1 はスクロールの操作を送らない。それでも書くことは、行 AX4 の問い 1 でオーナーが決めた（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7652058231)、設計書 §4.4.1「AX4 で足す形」））
  - Select の一覧を `List` のままにする（UIA の Selection が付かない。Issue #637）

Decision（行 AX1、Grill の 5 巡目、Issue #872）:
  部品の行が使う役・状態・関係・ライブリージョンを 1 回で足す（設計書 §4.4.1「AX1 で足す形」）。同梱の AccessKit が UIA に運べるものと、XylemUI の側の代替までにし、上流の変更が要るものは行 AX2 に送る。
  役は調査の A と B を足し、`ListBox`・`ListBoxItem`・`SearchBox`・日付の入力は公開の役にする。`SemanticsStates` は `ushort` に広げる。クリックのほかの操作はハンドラで受ける。関係は `Element` で指し、active-descendant は Signal で渡す。ライブリージョンは宣言だけにする。

Reason:
  部品の行ごとに公開の列挙型を足すと、v1.0 で固める前に形がばらばらになる。accesskit_windows 0.35.1 に無いパターンとプロパティは、XylemUI の側では作れない（provider は AccessKit が持つ）。

Rejected:
  - 調査の A（部品の行が要る役）だけを足し、B は DV1・CT1・CH1 の設計の PR で足す（行ごとに列挙型を足すことになる。Issue #872）
  - AccessKit の役の全部（180 余り）を写す（多くは UIA の Group になり、使われない公開の面が増える）
  - ListBox と日付の入力を、パスワードの欄と同じく部品の内部の状態にする（アプリが選べる一覧や検索の欄を自分で作れない。P02g では内部にしていた。Issue #872）
  - 開閉を、ポップアップのアンカーのように疑似状態 `Open` の登録から読む（開閉するノードごとに登録の呼び出しが要る。ツリーの項目は開閉をデータで持つ。Issue #872）
  - 数値の操作を、双方向の Signal で受ける（押し終わりの知らせなど、確定の時に処理したい部品が間に入れない。Issue #872）
  - 増やす・減らすを、部品のキーの経路（↑↓）に送る（向きと RTL と、アプリが変えられるキーの割り当てに左右される。Issue #872）
  - ステップを `SemanticsRange` の外の欄にする（範囲と一緒に変わる値で、別にすると片方だけ変える誤りを作れる。Issue #872）
  - 関係を `AccessibilityInfo` の `Element` の欄にする（欄 1 つで 24 バイトになり、`Over` が作る記録ごとに増える。相手が複数だと配列の割り当てが要る。Issue #872）
  - 関係を、後で結ぶ鍵の物（`AccessibilityKey`）で指す（公開の型が 1 つ増え、宙に浮いた鍵の扱いが要る。`Element` は両方を作った後に呼べば足りる。Issue #872）
  - 関係を文字列で指す（Flutter の `identifier`。重なっても黙って誤り、テスト ID に 2 つ目の意味が付く。Issue #872）
  - active-descendant を選ばれた子の側で宣言する（GPUI の形。ポップアップの中の候補は欄の子孫でないので指せない。Issue #872）
  - described-by・error-message・invalid を AccessKit に書くだけにする（accesskit 0.25.1 ではどの OS の adapter も読まず、Windows では何も伝わらない。Issue #872）
  - 命令でその場に読ませる口（announce）を、窓ごとの隠したライブの節の名前を書き換えて作る（AccessKit の通知のイベントが要る形の代わりで、通知のイベントは行 AX5 で決める。Issue #872。行 AX5 は Grill の 7 巡目で行 AX2 から分けた、Issue #912）
  - ライブリージョンの atomic の印を持つ（Windows の adapter は AriaProperties にしか書かない。Status と Alert の名前のたたみで、知らせの全部が読まれる。Issue #872）
  - 深さと位置を AccessKit と同じく 0 から数える（UIA・ARIA・Avalonia は 1 から数え、アプリが 1 を足し忘れる。Issue #872）
  - 数を項目に付ける（ARIA の形。AccessKit は入れ物から読み、同じ親の中で組の違う兄弟を表せない。Issue #872）
  - 表の番号・数・並びを、UIA に出ないまま先に公開の欄にする（行 AX2 で表のパターンと一緒に入れる。Issue #872。Grill の 7 巡目で覆した: 上流の表の変更を待つ日が決まらないので、上流を待たない欄は行 AX4 で先に入れ、macOS と Linux の adapter が読む。Issue #912。行 AX4 で前提を直した: 同梱の accesskit_macos 0.27.2 と accesskit_atspi_common 0.21.1 は番号・数・並びを読まない。それでも先に入れることは、行 AX4 の問い 1 でオーナーが決めた（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7652058231)、設計書 §4.4.1「AX4 で足す形」））
  - 名前を ARIA の順（labelled-by をアプリの名前より先）や、部品の名前を labelled-by より先にする順で決める（アプリが書いた 2 つは部品の既定より先に来る。アプリの名前を先にするのは Avalonia の `ControlAutomationPeer.GetNameCore` と同じ。PR #881 のレビューの後、Issue #878）
  - 見出しの深さを、AriaProperties の `level` に合わせて 1 を引かずに渡す（UIA の Level が 1 大きくなる。上流の食い違いは行 AX2 で直す。PR #881 のレビューの後、Issue #878）
  - SearchBox と日付の入力の文字の SetValue を受けない（UIA が書ける Value を見せたまま捨てる。PR #881 のレビューの後、Issue #878）
  - 関係を相手の側からも結べるようにする（`label.Labels(field)`。`Element` は両方を作った後に呼べるので、形が 2 つになるだけである。Issue #878）
  - アンカーでもハンドラも無い `Expandable` のノードの Expand を Click に読み替える（開閉と押す操作は別で、誤った操作を黙って配る。Debug のビルドで不変条件の失敗にする。Issue #878）
  - error-message の相手の無い `Invalid` を、Windows で名前か説明に部品の文言を足して伝える（名前が変わるとイベントが出て、行 LC4 の文言に頼ることになる。行 AX2 で IsDataValidForForm を出す。Issue #878）
  - Windows で、増減のハンドラだけを持つノードの数値の SetValue を捨てて読み取り専用にする（UIA の RangeValue には増減が無く、Windows では値を動かせなくなる。Issue #878）

Decision（行 AX2、Grill の 7 巡目、Issue #912）:
  上流の AccessKit への変更は、オーナーが書いて出す issue とコメントで、見出し、ランドマーク、フォームと関係のプロパティ、表、スクロールの順に進める。今はフォークしない。上流を待たずに書けるものは行 AX4、通知のイベントは行 AX5 に分ける。

Reason:
  AccessKit は外の人のプルリクエストを受けず、issue で計画を出した人に repository の membership を与える（上流の main の `CONTRIBUTING.md` の「Making a Pull Request」、2026-11-14 に `gh api` で読んだ）。上流の版を待つ日は XylemUI が決められないので、待たない部分を待つ部分から分ける。

Rejected:
  - AccessKit を今フォークし、足りないパターンとプロパティを自分で足す（`vendor/build.ps1` が accesskit-c をソースから作ることになり、Rust のツールチェーンと cargo と CMake を、Windows のほかに Linux の x64 と arm64、macOS の arm64 と x64 のビルドに足す。`dependencies.mdc` の 5。上の「AccessKit をソースから作る」を退けた理由もそのまま残る。accesskit-c は ABI を保たないので、上流の版ごとのリベースで `AccessKit.cs` の役と操作の番号と `ActionRequest` の配置を見直す。見出しと表の issue に上流が答えない時に決め直す日はオーナーが決めるが、まだ決めていない。Issue #912）
  - 表のパターンの自分のパッチを上流に出す（上流は外の人のプルリクエストを受けない。表は上流の #10（consumer の表の情報）と #29（UIA の表のパターン）に既に計画があり、競う案を出すと、上流が受ける計画が 2 つに分かれる。#10 と #29 の計画を支え、#10 のコメントが問う点には、先頭の列の見出しの行を行の数に入れない（同じコメントが、UIA・AppKit・AT-SPI は列の見出しをデータの行でなく見出しの項目として出すと書く）と答える。同じ Grill）

---

## Grid

Decision:
  Taffy 0.15.1 の Grid を移植し、§3.3 の範囲に名前付きの線を足す。API は型付きの C#（`Grid(columns, rows, children)`、`Track`、`.GridColumn`・`.GridRow`）。受け入れは Taffy の XML テスト `grid`・`gridflex`・`blockgrid`（P02f の Grill、Issue #645）。
  subgrid は行 P02f2 で、Chrome から作った fixture で入れる。

Reason:
  Taffy は Chrome の結果の XML テストを 610 件持ち、Flex と同じ移植と確かめ方がそのまま使える。
  兄弟のグリッドの列をそろえる用途（Avalonia の `SharedSizeGroup`）は、CSS の形では subgrid が持つ。

Rejected:
  - `grid-template-areas`（領域の並びを文字列で書く形で、§1 の「スタイル文字列を持たない」に当たる。名前を付けた置き場所は C# の値でできる。前の版は手間を理由にしていた。Issue #645）
  - `SharedSizeGroup` の形（Avalonia。同じことは subgrid でできる。Issue #645）
  - トラックの並びを文字列で受ける（Avalonia の `GridLength.Parse` の `"Auto,*,2*"`。§1 に反する。Issue #645）
  - subgrid を採らない（前の版の理由は「複雑」で、手間だけだった。Issue #645）
  - subgrid を P02f の中で入れる（Taffy に移植の元が無く、受け入れの基準が 2 つになる。Issue #645）
  - 子の名前付きの線を 4 バイトにして、名前の番号と何本目かを直接持つ（すべてのノードが 8 バイト増え、592 から 600 バイトになる。2 バイトの空いた値を表の番号にすれば、同じ情報を大きさを変えずに持てる。Issue #653）
  - 名前付きの線を使う子だけ、ノードをキーにした別の表に持つ（置き場所を決める pass のたびに、子ごとに表を引く。Issue #653）
  - 子の名前付きの線を `GridLine.Named(name)` だけにする（n 番目の線と名前までの span を表せず、それを使う Taffy の XML テストを外すことになる。Issue #653）

Decision（行 P02f2、PR #1532 の問い 1〜11。2026-12-21 にオーナーがすべて推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7910181887 ）:
  subgrid は `Track.Subgrid(lineNames)` をトラックの並びのただ 1 つの値にして書き、列と行のどちらにも置ける。線の名前・gap・数と置き場所・余白と仮の子・baseline・subgrid にならない時は CSS Grid 2 §9 のとおりにする。ただし、Chrome 159 が仕様と違う 2 点（span が自動の subgrid は span 1、subgrid にならない軸は `AutoColumns`・`AutoRows` を使わない）は、`testing.mdc` のとおり Chrome に合わせる（実装の PR の fixture で見つけ、2026-12-21 にオーナーが承認、https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7913174434 ）。空の辺のトラックの仮の子は、仕様と Chrome のとおり足す（問い 6 の (a)。2026-12-22 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7933379913 ）。同じ承認で「Chrome は足さない」としていたのは、辺のトラックが固定の 5px の fixture から読んだ誤りだった。仮の子は内容で決まるトラックにしか効かず、その fixture ではどちらの形でも結果が同じになる。辺を `auto` にした fixture では、Chrome は空の辺のトラックに padding の分の大きさを与えた。subgrid 自身の結果はキャッシュに持たない。期待値は今の stable の Chrome で作り直した `xylemui.xml`（設計書 §3.3「P02f2 で入れる形」）。

Reason:
  基準は CSS Grid 2 と Chrome の結果で、移植の元は無い。CSS と同じ意味にすれば、Chrome の fixture で全部を確かめられる。

Rejected:
  - 印の `Track.Subgrid` を並びの先頭に置き、後ろに `Track.Line` を並べる（決まりが並びの全体に散り、間違いが `Grid` に渡すまで分からない。問い 1）
  - 別の入口 `Subgrid(axes, children)`（グリッドを作る入口が 2 つになる。問い 1）
  - 列だけに置ける（`SharedSizeGroup` の行の用途に届かない。問い 2）
  - 名前だけの繰り返しを持たない、または subgrid の中で名前を使わない（CSS の値が書けず、Chrome と結果が違う。問い 3）
  - subgrid の gap をいつも無視する、または既定を 0 のままにする（Chrome と結果が違う。問い 4）
  - span が自動の subgrid を親の残りのトラックすべてにまたがらせる（CSS に無い既定。問い 5）
  - subgrid の余白をトラックの計算に入れない（辺のトラックが足りず中身がはみ出す。問い 6）
  - 辺の子に余白を足すだけで、空の辺のトラックに仮の子を足さない（問い 6 の (b)。2026-12-21 に「Chrome は足さない」として一度選んだが、根拠の fixture は辺のトラックが固定の 5px で見分けられなかった。辺を `auto` にすると Chrome 159 は仮の子を足すので、2026-12-22 に (a) に戻した。https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7933379913 ）
  - 仮の子を、仕様の文のとおり、辺にいちばん近い子のあるトラックの子を span の数ごとに写し、span を辺まで伸ばして作る（Chrome 159 と結果が違う。辺のトラックが固定の 5px の fixture `subgrid_padding_empty_edge_track` で、親が Chrome の 70 でなく 90 になる）
  - 中身が空の subgrid は辺の余白をトラックに入れない（CSS Grid 2 §9 の文は「空でない subgrid」にだけ仮の子を足す。Chrome 159 は空でも入れるので、オーナーが Chrome に合わせた。https://github.com/YUKIKEDA/XylemUI/pull/1543#issuecomment-7934862154 ）
  - subgrid の中だけで baseline を揃える（隣の組と baseline がずれる。問い 7）
  - subgrid になれない時に例外を投げる（CSS で正しい木が例外になる。問い 8）
  - 親のトラックの世代を鍵にして subgrid の結果をキャッシュに持つ（subgrid ごとに鍵が増える。実装の PR で 1 か所の変更を測り、差が大きければ問い直す。問い 9）
  - subgrid の最小と最大の寄与を 1 回の layout で出し、測る回数を減らす（入れ子の深さで倍になることは止まらない。PR #1543 の決定の選択肢 2）
  - subgrid の測定を親の 1 回の走りの中だけで使い回す今の形を保ち、文書に書く（入れ子が 1 段深くなるごとに計算がほぼ 2 倍になる。5 段の 250 組で 1 か所の変更が 40.7 ms。PR #1543 の決定の選択肢 3）
  - subgrid の fixture を別のファイルに分け、今の 60 件を Chrome 157 のまま残す（Chrome の版が 2 つになる。問い 10）
  - main との比較だけを測る（subgrid の速さと Avalonia との差が分からない。問い 11）

---

## 揃えの公開の口（行 P02h）

Decision（行 P02h の Grill、Issue #1563。2026-12-22 にオーナーが問い 1〜10 をすべて推奨のとおりに決定。問い 1〜8 は Issue の本文、問い 9・10 は [Issue #1563 のコメント 7949019506](https://github.com/YUKIKEDA/XylemUI/issues/1563#issuecomment-7949019506)。null と `Safe` は [PR #1565 のコメント 7949382265](https://github.com/YUKIKEDA/XylemUI/pull/1565#issuecomment-7949382265)、既定の値の名前は [PR #1565 のコメント 7949471435](https://github.com/YUKIKEDA/XylemUI/pull/1565#issuecomment-7949471435)）:
  `.AlignSelf`・`.JustifySelf`・`.JustifyItems`・`.AlignContent` を CSS の名前の拡張メソッドで足し、値は今の公開の `AlignItems` と `JustifyContent` を使い回す。子の揃えは null で親に従う。6 つのメソッドが 2 つ目の引数 `OverflowAlignment`（`Default`・`Safe`）を受け、`Safe` は位置の値にだけ付けられる。容器の欄は受けない容器で投げ、子の欄はどこでも受ける。`Start`・`End` は書字の向きの端である。形は設計書 §2.13「子の揃え、段の揃え、はみ出した時」。

Reason:
  P02h1 の 2 つのメソッドと同じ形で、GPUI の `self_*`・`content_*` と、Taffy の欄と型の組み分けにそろう。`safe` の付け方と組み合わせの決まりは CSS Box Alignment の文法と同じで、XML テストの基準の Chrome と比べられる。

Rejected:
  - 子の側の `.HorizontalAlignment()`・`.VerticalAlignment()`（WinUI と Avalonia の形。Flex の主軸がどちらかで CSS の欄との対応が変わる。問い 1）
  - `Row` などの引数で受ける（Flutter の形。並び方をメソッドチェーンで付ける今の形に合わない。問い 1）
  - 口ごとに enum を作る（型が 4 つ増え、Taffy・GPUI の使い回しと違う。問い 2）
  - 子の揃えを外す別のメソッド、または外せないこと（Signal から書く Effect で親に戻せない。問い 3）
  - `safe` を enum の値として足す（値が倍近くになり、`Normal` などとの意味の無い組が生まれる）、または今回も出さない（中央に寄せた中身の始めが切れたままになる。問い 4）
  - どれも何もしない（P02h1 の決定を変え、`Box` に書いた容器の揃えが黙って効かない）、またはどれも投げる（子を付ける順や親が変わる時で例外になったりならなかったりする。問い 5）
  - `Start`・`End` をいつも左と右にする（行 P03b の後、アプリが自分で左右を入れ替えることになる。問い 6）
  - `Left`・`Right` の値を出す（要る場面がまだ無い。問い 7）
  - `place-items` などの縦横をまとめる口（GPUI も持たない。問い 8）
  - `OverflowAlignment` に本当の `Unsafe` も足し、Taffy と同じく `Default`・`Unsafe`・`Safe` の 3 つにする（問い 9 と、名前を決め直した [PR #1565 のコメント 7949471435](https://github.com/YUKIKEDA/XylemUI/pull/1565#issuecomment-7949471435)。内部の欄を広げ、絶対配置の道に分岐を足すことになり、アプリには何も書かない時との違いが分かりにくい）
  - 既定の値の名前を `Unsafe` のままにし、絶対配置の子の動きを文書で断る（名前を決め直した [PR #1565 のコメント 7949471435](https://github.com/YUKIKEDA/XylemUI/pull/1565#issuecomment-7949471435)。絶対配置の子は、両側の inset を持つ軸で含むブロックの中に寄るので、CSS の `unsafe` を知るアプリには名前と動きが違って見える）
  - `Safe` を組み合わせられない値と一緒に受けて捨てる、またははみ出した時に始めに寄せる（書き間違いが黙って通る、または CSS にも Chrome にも無い動きになる。問い 10）
  - null と `Safe` の組を受けて `Safe` を無視する（2026-12-22 にオーナーが例外に決定、[PR #1565 のコメント 7949382265](https://github.com/YUKIKEDA/XylemUI/pull/1565#issuecomment-7949382265)。親に従う時の `Safe` に意味は無く、書き間違いが黙って通る）

---

## 右から左のレイアウト（行 P03b）

Decision（Grill の 13 巡目、Issue #931）:
  右から左の向きは layout が解く（案 a）。Flex の主軸、論理の端、揃え、スクロールバーの側を向きで反転させ、文字と画像は映さない。

Reason:
  Flutter 3.47.8 は、右から左の時に Flex の主軸を反転させ（`packages/flutter/lib/src/rendering/flex.dart` 855〜866 行目の `_flipMainAxis`）、Taffy 0.15.1 も layout で向きを解く（`src/compute/flexbox.rs` 753〜760 行目）。XylemUI の layout は Chrome の結果を基準にしており（設計書 §3.2「Block / Flex の意味」）、Taffy の XML テストの右から左の期待値をそのまま合否に使える。

Rejected:
  - 描く時に部分木を −1 の変形で映し、文字と画像を外す（案 b。Avalonia 12.1.4 は向きの違う部分木に `new Matrix(-1.0, 0.0, 0.0, 1.0, visual.Bounds.Width, 0)` を積み（`src/Avalonia.Base/Rendering/ImmediateRenderer.cs` 56 行目、`src/Avalonia.Base/Visual.cs` 797〜818 行目）、`TextBlock` と `Image` は `BypassFlowDirectionPolicies` で外れる（`src/Avalonia.Controls/TextBlock.cs` 383 行目、`Image.cs` 90 行目））（layout が左から右のままなので、Chrome の右から左の期待値を合否の基準に使えない。文字・画像・描く関数ごとに外す印が要り、ヒットテストも反転させる必要がある。Grill の 13 巡目、Issue #931）

Decision（行 P03b の Grill の 1 巡目、2027-01-02 にオーナーが決定。[記録 1](https://github.com/YUKIKEDA/XylemUI/issues/163#issuecomment-8302271692)、[記録 2](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302279879)）:
  向きは要素に付け、中の要素が受け継ぐ。既定の向きは、言語と文字の種類から決める。`left`・`right` は右から左でも入れ替えず、始まりと終わりで書く口を足す。表と予定表は左右を反対にする。Slider・進み具合の棒・Switch の最小とオフは右の端にする。横のスクロールの位置は、右の端を 0 にする。自前のタイトルバーのボタンは左上へ移す（設計書 §3.5）。

Reason:
  `left` がいつも画面の左なのは、CSS と Flutter の形である。Flutter は、表の列（`rendering/table.dart` 1337〜1344 行目）、Slider（`material/slider.dart` 1561 行目）、横のスクロールの軸（`widgets/basic.dart` 4573〜4583 行目）を、どれも向きで反転する（Flutter 3.50.4）。同じ言語でも、`uz-Arab` のように文字の種類で向きが変わる物がある。タイトルバーは、Windows が右から左の言語で左上をボタンに使う。

Rejected:
  - 画面の一部の向きを、囲む関数で渡す（要素に付ける形を選んだ）
  - 言語の 6 つの一覧だけで既定の向きを決める（`sd-Deva` が右から左に、`uz-Arab` が左から右になる）
  - `Padding` などの `left` と `right` を、右から左で入れ替える（名前と画面の側が食い違う）
  - 表だけを反対にする、または表も予定表も左から右のままにする（画面のほかの部分と、読む向きが食い違う）
  - Slider などの最小を左の端のままにする（読み始めの側と、最小の側が食い違う）
  - 横のスクロールの位置を、いつも左の端から数える（右から左の画面を開いた時の位置が、中身の幅で変わる）
  - 自前のタイトルバーのボタンを右上のままにする（Windows の右から左の窓と食い違う）

Decision（行 P03b の Grill の 2 巡目、2027-01-02 にオーナーが決定。[記録 3](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302371906)）:
  口の名前は `.Direction(Direction.Rtl)` と、`PaddingDirectional`・`MarginDirectional`・`AbsoluteDirectional`・`PinnedDirectional` にする。`PopupPlacement.Right` は画面の右のままで、始まりと終わりの値を足す。言語と `.Direction` は、近い方に従う。ドックの左右は変えない。列の幅のキーは、つまみを画面の向きへ動かす。戻るキーは Alt+← のままにする。向きのあるアイコンは、配布元の印で自動で裏返す（設計書 §3.5）。

Reason:
  `Direction` は、もう公開の型である。別の型を足すと、同じ意味の型が 2 つになる。Chromium は、表の列の幅のキーを右から左で入れ替え（`ui/views/controls/table/table_view.cc` 847〜861 行目）、戻るキーは入れ替えない（`chrome/browser/ui/accelerator_table.cc` 143 行目）。アイコンは、配布元の `metadata.json` が、裏返す物に `directionType` の `mirror` を書いている。

Rejected:
  - `.Direction(LayoutDirection.RightToLeft)`、`.FlowDirection(FlowDirection.RightToLeft)`（今ある公開の型と、意味の重なる型が増える）
  - `PaddingInline` などの CSS の名前
  - `.Padding(start: …)` のように、同じ名前で始まりと終わりを受ける（C# では、型の並びが同じ 2 つの形を並べて置けない）
  - `PopupPlacement.Right` を右から左で左に入れ替える（WinUI の `FlyoutBase_partial.cpp` 230〜241 行目と、Avalonia の形。`left`・`right` をいつも画面の側にする決定と食い違う）
  - `.Direction` がいつも言語より強い（右から左の画面に置いた日本語の部分まで、右から左になる）
  - ドックの左に置いたパネルを、右から左で右へ移す
  - 列の幅のキーを、いつも Alt+→ で広げる（つまみが列の左の端にあるので、キーと逆の向きへ動く）
  - 戻るキーを、右から左で Alt+→ にする
  - 裏返すアイコンの印を、全部、部品とアプリが付ける

Decision（行 P03b の Grill の 3 巡目、2027-01-02 にオーナーが決定。[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302635358)）:
  点に置くメニューは、右から左では左下へ開く。`NavigationViewMode.Left` のように名前に左右の入った部品の形と、色を選ぶ面は、反対の側になる。`Localization.Locale.Provide` で言語だけを渡した所も、並びの向きが変わる。アイコンの欄は `MatchDirection`、要素の向きを読む `DirectionOf` はシグナルを返す（設計書 §3.5）。

Reason:
  サブメニューと、色の面のすぐ下のスライダーは、右から左で向きが変わると決まっており、それとそろえる。言語だけを渡した所でも、文字の寄せ方と縦の棒は今も変わる。

Rejected:
  - 点に置くメニューを、いつも右下へ開く（Flutter の `MenuAnchor` の形。サブメニューと逆の向きになる）
  - 名前のとおり、画面の左右のままにする（右から左の画面でも、ナビゲーションが左端に残る）
  - 色の面はそのままにする（すぐ下のスライダーと向きが逆になる）
  - 言語だけを渡した所は、文字と書式だけを変える（文字は右に寄り、並びは左から右のままになる）
  - 欄の名前を `MirroredWhenRightToLeft` にする（WinUI の `FontIcon` の名前）
  - 向きを、その時の値だけで返す（言語を替えても、自分で描く絵が古いまま残る）

Decision（作る順。導いた。PR #2478 のレビューの B1）:
  行 P03b9 の最後の PR まで、ロケールは並びの向きを変えず、今ロケールに従う文字の寄せ方と棒の側は、今の経路のまま残す。切り替えと、今の経路を消すことを、同じ PR で行う（設計書 §3.5「途中の段」）。

Rejected:
  - 行 P03b1 で、文字の葉と溝を新しい向きのビットだけから読む（ロケールがビットを立てるまで、アラビア語の画面の右寄せと左の棒が失われる）
  - 行 P03b1 から、ロケールがビットを立てる（Flex と Block だけが先に反転し、Grid、キー、スクロールが左から右のまま残る）

---

## 画像とアイコン

Decision:
  PNG・JPEG・WebP・GIF・BMP・ICO を読み、GIF と WebP のアニメーションを再生する。デコーダは形式ごとに分け、PNG・GIF・BMP は Wuffs、JPEG は libjpeg-turbo、WebP は libwebp にする（行 S11 の spike、Issue #730）。EXIF の向きを当て、ICC は skcms で sRGB に直す。アイコンは Fluent UI System Icons のフォントの字形として描き、使う字形だけをビルドで残す（D13 の Grill、Issue #165、§5.0.4）。

Reason:
  Flutter と Avalonia は、どの OS でも同じ組のデコーダで読む。画像は信頼できない入力で、Wuffs はメモリ安全に読み、PNG では libpng より 1.3〜1.6 倍速い。JPEG と WebP は、libjpeg-turbo と libwebp が Wuffs より 1.25〜2 倍速い（S11）。アイコンをフォントで描けば、文字の経路で描け、新しい依存が要らない（Flutter と同じ）。フォントは、アプリのフォントの口（§4.5、IC1 の Grill の Q6）で登録する。

Rejected:
  - Wuffs に統一する（実行ファイルは分ける組より 499,712 バイト小さいが、JPEG が 1.25〜1.5 倍、WebP が 1.3〜2 倍遅い。Flutter と Avalonia は JPEG と WebP を libjpeg-turbo と libwebp で読む。S11、Issue #730）
  - Skia と同じ組（libpng・libjpeg-turbo・libwebp、GIF は Wuffs）にする（PNG が Wuffs より 1.3〜1.6 倍遅く、libpng はメモリ安全でない。実行ファイルも分ける組より 75,264 バイト大きい。S11）
  - 大きさを指定しない画像の箱を、画像が来るまで固定の大きさにし、来ても変えない（アプリが毎回大きさを指定することになる。比べた 3 つのどれもそうしていない。Flutter と HTML と Avalonia は、画像が来るまでは 0 で、来たら画像の大きさで置く。IM1 の Grill の Q12、Issue #745）
  - 画像のテクスチャを描画の命令の中で作る（フレームの経路のアップロードの位置が散る。グリフのアトラスと同じく、描画の前に 1 か所でアップロードする。Q14）
  - 1b を 1 つの PR にする（レンダラの変更と Core の非同期の経路で、確かめ方が違う。Q15）
  - デコードの目標の大きさを論理ピクセルで指定させ、窓の倍率を掛ける（倍率の違うモニタへ窓を移すとデコードし直す。Flutter も Avalonia も画素で指定する。IM1 の Grill の Q16、Issue #753）
  - 目標の大きさへ GPU で縮める（Flutter の普通の形。元の大きさでアップロードすることになり、一辺 4,096 画素で 8.3 ms。Q18）
  - 縮めるのを bilinear だけにする（Flutter の CPU の形。大きく縮めると模様が出る。Q18）
  - テクスチャの上限を超える画像を描かない（GPUI。Q19）、辺ごとに上限へ抑える（Flutter。比が崩れる。Q19）
  - premultiply した 8 ビットの画素を skcms で変換し直す（アルファの小さい画素で精度が落ちる。Skia は premultiply していない値で変換する。IM1 の Grill の Q23、Issue #759）
  - ICC を shim の C で読む（1a で、境界をマネージドで確かめる形に決めた。Q23）
  - iCCP の無い PNG の cHRM と gAMA を読まず sRGB とする（Blink。Flutter の Skia は読む。Q24）
  - 広い色域（F16 など）で出す（D3D11 のスワップチェーンが 8 ビットの BGRA。Q27）
  - skcms を GitHub の `google/skcms` や `skia.googlesource.com/skcms` の archive から取る（前者は 2025-10 で止まって Skia の使う commit が無く、後者は同じバイト列の保証が無い。Q28）
  - skcms を MSVC で作る（skcms は MSVC では SIMD を持たない portable の道になり、1,220 万画素の P3 から sRGB への変換が 1 画素 39.5〜41.4 ns、clang-cl では 6.3〜6.6 ns。IM1 の Grill の Q31、Issue #761）
  - Visual Studio の「C++ Clang ツール」の部品を開発の機械と CI に入れる（開発の機械にも CI にも何も入れない決まりに反する。Q31）
  - skcms の変換を C# で書き直す（ネイティブは増えず、ICC をマネージドで読めるが、CMYK などの表の補間まで skcms と同じ結果にする手間が大きく、速さを測っていない。Q31）
  - 画像のキャッシュを窓ごとに持つ（IM1 の Grill の Q32、Issue #765 で選んだ形。`ImageHandle` とテクスチャが窓の `TextureCache` とレンダラの物で、ほかの窓では描けなかった。行 MW1 でデバイスがアプリに 1 つになり、この理由は無くなった。窓ごとでは、同じ画像を窓の数だけデコードして持ち、別の窓へ移した部品の画像が途切れる。[2027-01-02 にオーナーが、アプリに 1 つへ替えた](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8300755865)。§5.0.4「範囲と鍵」）
  - キャッシュに上限を付けない（GPUI の `RetainAllImageCache`。アプリが外すまで、デコードした画像を持ち続ける。Q33）
  - フレームの時間が 10 ms 以下のアニメーションを 100 ms に上げる（ブラウザの形。Flutter も GPUI も上げない。Q34）
  - アニメーションのフレームごとに新しいテクスチャを作る（フレームのたびにテクスチャの確保と解放が走る。同じテクスチャへ書けば `ImageHandle` が変わらず、表示リストも変わらない。Q36）
  - キャッシュの上限に、出ていない画像だけを数える（生きている画像の合計が「出ている分 + 上限」まで増える。Q40）
  - アニメーションの項目を、最初のフレームの大きさだけで数える（Flutter の形。縮めない項目は幅 × 高さ × 4 の 4 つ分とファイルを持つので、実際のメモリが上限の 4 倍を超えうる。Q41）
  - アニメーションの画像が出ている間、毎フレーム次のフレームを頼む（GPUI の形。フレームの時間が長い画像でも、UI スレッドが毎フレーム起きる。Q42）
  - アニメーションの画像に目標の大きさを当てない（Flutter の形。フレームごとのアップロードと mipmap の費用は、テクスチャの大きさに比例する。Q43）
  - 見えない窓のアニメーションの画像だけを止める（遷移やキャレットのフレームが残る。Flutter・GPUI・Avalonia は、窓かアプリのフレームごと止める。Q44）
  - IM1 の 3 つ目を 1 つか 2 つの PR にする（キャッシュ、窓のフレーム、アニメーションは、触る層も確かめ方も違う。Q44）
  - 隠した窓と最小化した窓を、今の状態（`IsWindowVisible(hwnd) && !IsIconic(hwnd)`）で決める（GPUI の可視性の知らせの形、`crates/gpui_windows/src/window.rs` 257〜268 行目。GPUI はこの状態を観察者への知らせに使うだけで、フレームは止めない。フレームを止める条件にすると、一度も表示していない窓が 1 フレームも描けず、テストとベンチマークの窓が描けなくなる。GPUI と同じに `WM_SHOWWINDOW` と `WM_SIZE` で読み、次の回に反映しても、`WM_SHOWWINDOW` は送られない場合があり、元に戻すときの `WM_SIZE` の同期の描画は反映より先に来る。Q45）
  - 窓を隠したことを `WM_SHOWWINDOW` で読む（Flutter と GPUI の形。`SW_SHOWNORMAL` で表示するときと、最大化か最小化の指定で作った窓には送られない。Q45）
  - `HeadlessApp` でもアニメーションの画像を既定で再生する（無限に繰り返す画像がタイマーを持ち続け、`PumpAndSettle` が静止せず、終わりの検査にも掛かる。Flutter の `pumpAndSettle` はタイマーを見ないが、この設計の `PumpAndSettle` はタイマーも待つ。Q46）
  - アニメーションの WebP のフレームを sRGB に直さない（Flutter の Impeller の形。同じファイルの色が、静止画とアニメーションで変わる。Q47）
  - アニメーションのフレームを、変換してから重ねる（Skia の形。合成の済んだキャンバスを返す `WebPAnimDecoder` では取れない。値が違うのは、半透明で重ねた画素だけ。Q47）
  - デコーダを Text に置く（文字と画像は別の信頼できない入力の経路で、ネイティブのライブラリも別。Text は Core から独立したまま保つ。IM1 の Grill の Q7、Issue #739）
  - 3 つのライブラリを C# から直に P/Invoke する（Wuffs の C の API は形式ごとに呼び方が違い、大きな構造体を持つ。C# の側に形式ごとの手順が増える。Q8）
  - NASM を使わずに libjpeg-turbo を作る（SIMD が外れ、JPEG のデコードが遅くなる。S11 の速さも NASM の SIMD 付きで測った。Q9）
  - IM1 の 1 つ目の PR でデコーダと表示を一緒に入れる（表示はレンダラの大きな変更で、1 つの PR のレビューが重い。Q10）
  - `Label` の無い画像を、名前の空の画像の節として出す（Flutter の `Image` の既定。UIA では「イメージ」とだけ読まれ、何の画像か伝わらない。IM1 の Grill の Q2、Issue #737）
  - デコードの数に上限を付けない（大きな写真を同時に開くとメモリが一度に膨らむ。Q3）
  - Wuffs の PNG のチェックサムを確かめない（速いが、libpng と T9 が断る壊れた PNG を黙って読む。Q4）
  - 12 ビットの JPEG を読む（Skia の JPEG のデコーダも 8 ビットだけ。医療などの限られた用途。Q5）
  - 行 T9 の自前の PNG のデコーダを画像にも使う（libpng より 2.6〜3.5 倍遅い。S11）
  - OS のデコーダ（WIC・ImageIO）を主に使う（Windows の WIC は WebP を Store の拡張機能で読むので、どの PC でも読めるとは限らない。EXIF の向きと色の変換も呼ぶ側が書く。Issue #165）
  - HEIF と AVIF を v1 に入れる（Flutter は OS のデコーダでだけ読み、WIC では拡張機能が要る。行 IM2、v1.x）
  - SVG の画像を v1 に入れる（Flutter と Avalonia は本体で読まない。行 IM3、v1.x）
  - アニメーションの全フレームを先にデコードする（GPUI の形。長いアニメーションでメモリが一度に膨らむ）
  - ネットワークから読む（HTTP のクライアントとキャッシュは画像とは別の要件。Avalonia も本体に持たない）
  - 画像をアトラスに入れる（GPUI の形。大きな写真で空きを無駄にし、1 枚ずつ追い出せない）
  - アイコンを SVG のマスク（GPUI）や図形のパス（Avalonia）で描く（SVG の描画か、パスの描画の依存が要る。フォントは今の文字の経路で描ける）
  - Fluent の Resizable のフォントを使う（20 px の字形を 1 つだけ持ち、小さい大きさで線が細る。使う字形だけを残すので、元のフォントの大きさは理由にならない。IC1 の Grill、Issue #704）
  - アイコンの文字のコードを `const int` で置く（使う側の IL に数が埋め込まれ、どのアイコンを使ったかをビルドで見つけられない。IC1 の Grill）
  - 飾りのアイコンだけを、部品の内部の印で読み上げの木から外す（飾りの画像や区切りも外したい。Flutter の `ExcludeSemantics` と Avalonia の `AccessibilityView.Raw` は公開の口。IC1 の Grill の Q9、Issue #720）
  - 右から左で反転する欄を、反転を決める元の無いうちから `IconGlyph` に持つ（欄があっても何も起きず、半分だけの機能になる。行 P03b で足す。IC1 の Grill の Q10）
  - `IconGlyph` に大きさを持たせず、`Icon` の既定を 24 にする（Flutter の形。Fluent は大きさごとに字形を描き分けるので、`add_16` が 24 で描かれる。Q11）
  - Fluent のフォントを、アプリが起動で呼ぶ口（`FluentTheme.Install()`）で登録する（呼び忘れるとアイコンが豆腐になり、使わないアプリも登録する。Q12）
  - Fluent の 2 つの TTF（合わせて 5.4 MB）をリポジトリに入れる（大きなバイナリが git の履歴に残り、版の更新ごとに増える。`vendor/versions.lock` の 1 行で固定できる。Q13）
  - アイコンの名前の一覧のプロパティを `{ get; } = new(...)` の初期化子で書く（静的コンストラクタが 19,683 個をすべて作り、NativeAOT で使わないものを削れない。式の本体なら削れる。spike #716）
  - アイコンだけが `Font` を直に持ち、ファミリーの名前で探さずに 1 文字を描く内部の経路（アプリのフォントは比べた 3 つが持つ機能で、XylemUI に欠けていた。内部の口にすると、アプリの書体のために同じ口をもう一度作る。IC1 の Grill の Q6、Issue #708）
  - 残したフォントを、ソースジェネレータがバイト列の C# のコードとして出す（ジェネレータはコンパイラの中で動き、ネイティブの HarfBuzz を呼べないので、フォントを削る処理を C# で書き直すことになる。IC1 の Grill の Q7）
  - Fluent のフォントの字形を全部入れる（Regular と Filled で 5.4 MB になり、M1a の配布物の目標 5 MB を超える。IC1 の Grill の Q7）
  - `label` のあるアイコンに役を付けず、名前だけを出す（Flutter の `semanticLabel` の形。UIA では、役の無い名前は何の要素か伝わらない。IC1 の Grill の Q8）
  - 色を直さない（Avalonia・GPUI の形。スマートフォンの写真の Display P3 が違う色で出る）

---

## ショートカットと動作

Decision（K2 の Grill、Issue #805）:
  名前を持つ動作と、キーの並びから動作へのキーマップに分ける（設計書 §7「ショートカットと動作」）。
  動作のハンドラはフォーカスから根へたどる。順はキーマップ、キーのハンドラ、文字の入力。
  K1 の既定のキー（Tab・Enter と Space・Esc・スクロール・欄の編集）を、既定のキーマップと動作に載せ直す。

Decision（行 K3、Grill の 12 巡目、Issue #927）:
  ショートカットの入力のために、フォーカスしたノードがキーを生で受ける「捕まえる」モードを Core に足す。モードの間は、キーマップ、アクセスキー、Alt のメニューバーを飛ばす。

Decision（行 K3 の設計、[Issue #1637 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1637#issuecomment-7977866013)）:
  Esc を続けて 3 回押すと、時間の制限なしにモードを抜ける。Tab、Alt+F4、Alt+Space は記録する。ほかの窓へ移ると終わる。

Decision（修飾キーだけの押下、[Issue #1637 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1637#issuecomment-7978025528)）:
  Alt や Shift だけの押下は記録しない。押している間だけ見せ、離すと消す。12 巡目の「Alt だけの押下も記録する」という目的を、この決定で替えた。

Reason:
  名前があると、利用者が書き換えられるキーマップと、メニューやツールチップへのキーの表示を、同じ表から出せる（GPUI）。
  既定のキーを表に置くと、アプリが差し替えられる（Flutter）。

Rejected:
  - 動作を型だけで持ち、名前を持たない（Flutter の `Intent`。利用者のキーマップを文字列で書けない）
  - キーとコマンドの組だけを持ち、動作の仕組みを持たない（Avalonia の `KeyBinding` と `ICommand`。メニューの表示と登録が別になり、既定のキーが各部品に直書きになる）
  - 最も近い対応が無効なら、外側の対応を試さずに終わる（Flutter の `Actions.invoke`。外側のハンドラに届かない）
  - メニューのキーの表示を、登録と別に持つ（Flutter の `MenuItemButton.shortcut`、Avalonia の `MenuItem.InputGesture`。表示と実際の割り当てが食い違う）
  - 論理キーだけで照合する（Avalonia。記号は配列で位置が変わる）
  - 続けて押す形を持たない（Flutter、Avalonia。エディタ系のアプリでよく使い、後から足すと照合の作りが変わる）
  - 設定ファイルの形式と読み込みをフレームワークが持つ（GPUI は表と API だけを持ち、ファイルは zed の側にある）
  - ボタンの Enter と Space を、キーマップの行と動作に載せ直す（K2 の最初の決定。Space は押下と解放の 2 つの時点が要り、動作は 1 つの時点しか持たない。GPUI も要素に組み込む。KM2 の Grill で変えた、Issue #812）
  - 既定の行を、キーのハンドラの後で引く（Flutter は既定の `Shortcuts` を根に置く。キーマップを 2 か所で引くことになる。キーのハンドラで Tab や矢印を止めていた所は、文脈の行に直す。KM2 の Grill）
  - 既定の行を、アプリが起動のコードで手で足す（呼び忘れが実行時まで見つからない。Source Generator がモジュール初期化子から呼ぶ。KM2 の Grill）
  - メニューのキーの表示と有効・無効を、アプリが項目ごとに渡す（表示と割り当てが食い違う。項目は動作を指す。KM2 の Grill）
  - 文字の欄が、Space と Enter を止める割り当てを自分で持つ（Flutter。利用者が素の文字のキーを割り当てると、欄ごとに止める行が要る。文字を受ける欄では文字になるキーを先に文字の入力へ送る規則にした。KM1b の Grill）
  - 引数のある動作を、アプリが起動時に 1 つずつ登録する関数で作る（書き忘れが実行時まで見つからない。Source Generator がプロパティごとの設定を生成する。KM1b の Grill）
  - ショートカットの入力の部品が、自分の文脈の行で全部のキーを記録の動作に割り当てる（キーと修飾キーの組を 1 つずつ行に書くことになる。修飾キーだけの押下はどの行にも当たらないので、押している修飾キーも見せられない。Grill の問いはこれを zed の形としたが、zed v1.25.3 の `KeystrokeInput` は、動作を配る前に呼ばれる横取りの口 `intercept_keystrokes`（`crates/gpui/src/app.rs` 2579〜2583 行目）を中の要素にフォーカスがある間だけ付けて記録し（`crates/keymap_editor/src/ui_components/keystroke_input.rs` 343〜350 行目）、文脈の行（`assets/keymaps/default-windows.json` 1456〜1461 行目）は記録を始める・止める・消す動作にだけ使う。捕まえるモードは、この横取りの口と同じ役をする。Grill の 12 巡目、Issue #927）
  - 記録の間、Tab と Shift+Tab は記録せず、いつもどおり次の欄へ移って抜ける（PowerToys v0.103.3551 の `src/settings-ui/Settings.UI/SettingsXAML/Controls/ShortcutControl/ShortcutControl.xaml.cs` 500〜526 行目の形。既定のキーマップにもある `tab` と `shift-tab` を、画面で設定し直せない。行 K3 の設計、Issue #1637）
  - 記録の間の Alt+F4 で、いつもどおり窓を閉じる（Flutter は `WM_SYS*` を必ず OS に渡す。利用者が Alt+F4 を割り当てられず、設定の途中で窓が閉じる。行 K3 の設計、Issue #1637）
  - 修飾キーだけの押下を記録し、割り当てられないことをアプリに伝える（利用者は、記録できたのに使えないと言われる。行 K3 の設計、Issue #1637）
  - キーマップに、修飾キーだけの割り当てを足す（GPUI の形。zed v1.25.3 の `crates/gpui/src/platform/keystroke.rs` 191〜209 行目が `shift` だけの文字を読み、`crates/gpui/src/window.rs` 6019〜6048・6100〜6104 行目が、離した時にキーマップで引く。オーナーが選ばなかった。行 K3 の設計、Issue #1637）
  - キーを生で受ける口を、窓やアプリの全体に付ける（GPUI の `intercept_keystrokes`、Flutter の `addEarlyKeyEventHandler`。消し忘れると、キーを止め続ける。フォーカスしたノードに付ければ、フォーカスが離れた時に必ず終わる。行 K3 の提案、Issue #1637）
  - 記録を止めるキーを、欄の文脈の既定の行にする（モードの間はキーマップを引かない。引いても、利用者やアプリが行を外すと、キーボードだけでは抜けにくくなる。行 K3 の提案、Issue #1637）
  - 低いレベルのキーボードのフック（`WH_KEYBOARD_LL`）で、Windows キーを含む組も受ける（OS が予約する組である。GPUI・Flutter・Avalonia の Windows の層にもフックは無い。行 K3 の提案、Issue #1637）
  - ショートカットの入力で、4 つ目のキーを無視する（打ち直すのに、消すか止めるかが要る。行 K3 の提案、Issue #1637）
  - ショートカットの入力で、4 つ目のキーを最後のキーと入れ替える（押したキーが 1 つ目になるのか最後になるのか、利用者に見分けにくい。調べた VS Code・PowerToys・zed に、この形は無い。行 K3 の提案、Issue #1637）
  - ショートカットの入力で、4 つ目のキーで空にし、そのキーは記録しない（zed。押したキーが出ない。オーナーが選ばなかった。行 K3 の設計、Issue #1637）

---

## 外部サーフェス

Decision（D11 の Grill、Issue #162）:
  アプリが描いたテクスチャ（共有ハンドル）と CPU の画素バッファを、UI の木の矩形に出す口を持つ（設計書 §5.0.5）。Windows の実装は v1.0（行 XS1）。
  最新の 1 枚だけを出す。リサイズ中は古いフレームを拡縮する。入力は普通のノードとして UI スレッドで渡す。アプリが知らせたときだけ UI のフレームを頼む。
  ここまでは Grill の 1 回目でオーナーが決定した。デバイスを貸さないことと、同期（種別つきで、v1.0 はキー付きミューテックスだけ）は 2 回目の案で、設計の PR #804 のマージで決定とした。

Reason:
  Flutter と Avalonia は Windows で持つ。Core の公開 API を固める前に、実装で契約を確かめる。
  最新の 1 枚だけを出す形と、拡縮する形は、Flutter と Avalonia の両方と同じである。

Rejected:
  - 全フレームを順に出す（FIFO。Flutter も Avalonia も最新の 1 枚だけを持つ。アプリの遅れが UI のフレームに溜まる）
  - リサイズで、新しい大きさのフレームが来るまで待つ（同期リサイズの中でアプリを待つことになる）
  - ネイティブのウィンドウメッセージをそのまま通す（子ウィンドウの形。上に重ねた UI と入力の順が崩れる。子ウィンドウの形は行 D12 で決める）
  - カメラやシーンの描画 API を契約に入れる（比べた 3 つのどれも持たない）
  - 設計だけを v1.0 の前に決め、実装を v1.x に送る（Issue #162 の最初の推奨。Flutter と Avalonia は Windows で持ち、実装で確かめないまま公開 API を固めることになる）
  - XylemUI のデバイスをアプリに貸す（レンダラの外に GPU の型が出て、デバイスの作り直しでアプリの資源が無効になる。Flutter が公開するのもアダプタだけである。費用は測っていないので、行 XS1 の spike が予算に収まらなければ諮り直す）
  - 同期なしで共有テクスチャを読む（Flutter の形。アプリが描いている途中のテクスチャを読むことを防げない）
  - 同期をキー付きミューテックスの 1 種類に固定した契約にする（D3D12 と Vulkan のアプリが、共有のフェンスやセマフォを足せなくなる。種別つきにして、後の行で足す。PR #804 のレビュー）

Decision（行 XS1、Grill の 13 巡目、Issue #931）:
  アプリは共有ハンドルを 1 回取り込み、フレームごとに「更新」を呼んで、毎フレーム割り当てない完了の知らせを受ける（案 b）。「更新」は、どのスレッドからも呼べる 2 つ目の公開の口になる。外部サーフェスは既定で役 Image、アプリが指定した時だけ役 Pane でフォーカスを取る。フレームに合わせた口は、登録の間ずっと回す形と 1 回だけの形の両方を持つ。窓が隠れたことは、UI スレッドのシグナルと、描くスレッドが読めるスレッド安全な値で伝える。

Reason:
  Avalonia 12.1.4 は、取り込み（`ICompositionGpuInterop.ImportImage`、`src/Avalonia.Base/Rendering/Composition/CompositionExternalMemory.cs` 32〜33 行目）と、フレームごとの更新（`UpdateWithKeyedMutexAsync`、`CompositionDrawingSurface.cs` 15〜26 行目。返す `Task` は、アプリが画像を捨ててよくなった時に終わる）を分ける。この形なら、UI のフレームはアプリのコードを呼ばない。

Rejected:
  - 描く時にアプリのコールバックを呼んでテクスチャを受け取る（案 a。Flutter の Windows の GPU サーフェスは、描く時に望む大きさを渡してアプリのコールバックを呼ぶ（`engine/src/flutter/shell/platform/common/public/flutter_texture_registrar.h` 120〜127 行目））（XylemUI では描くのは UI スレッドなので、アプリのコールバックの時間と割り当てが UI のフレームに入り、XylemUI が測れない。コールバックが待つと「UI のフレームはアプリを待たない」（設計書 §5.0.5）と食い違う。Grill の 13 巡目、Issue #931）
  - 完了の知らせを更新ごとの `Task` で返す（Avalonia の形）（毎フレーム割り当てる（`perf.mdc`）。プールしたコールバックか世代の数にする。同じ Grill）

Decision（行 XS1 の公開の形、Issue #1754 の[オーナーの決定 6 件](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7992584463)）:
  持ち主の型は `ExternalSurface`、要素は `ExternalSurfaceView`。使い終わりは、「更新」が返す番号と、読むだけの番号で伝える。取り込み（`Import`）は、どのスレッドからでも呼べる 3 つ目の例外にする。GPU の喪失は、作り直しの後に UI スレッドで `Lost` の関数を 1 回呼んで伝え、その前に来た「更新」は捨てる。フレームに合わせて呼ぶ口は、1 つの型 `FrameCallback`（`Start`・`Stop`・`RequestNext`）にする。`FrameCallback` は動きを減らす設定で止めず、設定をアプリが読めるようにする。

Reason:
  アプリのコードの時間を XylemUI の仕事に入れず、フレームごとの割り当てを 0 にし、アプリの間違いでない出来事を例外にしない（設計書 §5.0.5「公開の形」）。

Rejected:
  - 要素を `Texture`、持ち主を `TextureSource` にする（Flutter の部品の名前。アプリの描画エンジンが持つ `Texture` という型と、名前がぶつかりやすい）
  - 使い終わるたびに、アプリの関数を呼ぶ（Flutter の画素のバッファの形、`engine/src/flutter/shell/platform/common/public/flutter_texture_registrar.h` 63〜66 行目。XylemUI のスレッドの上でアプリのコードが動き、その間、次の仕事が止まる）
  - 取り込みを UI スレッドだけにする（大きさが変わるたびに、アプリが UI スレッドへ仕事を回して待つ。その間、引き伸ばした古い絵が長く出る）
  - 喪失を `IsLost` の状態と、「更新」の例外で伝える（Avalonia 12.1.4 の `CompositionExternalMemory.cs` 57 行目と `Server/ServerCompositionDrawingSurface.cs` 28〜32 行目。受け忘れたアプリが、描くスレッドの例外で落ちる）
  - フレームに合わせて呼ぶ口を、ずっと呼ぶ `Ticker` と 1 回だけの `RequestFrame(関数)` の 2 つに分ける（Flutter と Avalonia の形。関数をその場で書くと、呼ぶたびに割り当てる）
  - 動きを減らす設定で、ずっと呼ぶ形を止める（3D の操作や動画まで止まる）
  - 大きさの指定が無い部品を、最初に届いた絵の大きさにする（アプリは部品の大きさを読んで絵を作るので、互いに待つ。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998032378 ）
  - 閉じた後に来た「更新」を例外にする（閉じる順番が少しずれただけで、アプリの描くスレッドが落ちる。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998033253 ）
  - 違うアダプターのテクスチャを、例外にせず何も出さない（絵が出ない理由が、ログを見ないと分からない。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998034011 ）
  - 1 つの `ExternalSurface` を 1 か所だけに出す（写しと鍵のやり取りが、場所の数だけ増える。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998035079 ）
  - 動きを減らす設定を `SystemAppearance` に足す（テーマが色を選ぶために読む値なので、動きの設定の変化が色を読む側にも伝わる。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998163725 ）
  - `Lost` に新しいアダプターの LUID を付ける（`AdapterLuid` と、同じ番号を読む所が 2 つになる。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998165609 ）
  - 絵を渡す関数の名前を `Present` にする（DirectX の `Present` は描いた絵を画面に出す。ここでは途中の絵を飛ばす。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998167835 ）
  - 描くスレッドが読む値を、1 つの関数でまとめて返す（見えているかと大きさは、別々に使う。少し古い組み合わせを読んでも、次のフレームで直る。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998169389 ）
  - 新しい組を取り込んだ時に、前の組を自動で手放す（使う物をいつもまとめて渡すことになり、1 枚ずつ増やしたり減らしたりできない。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8000148799 ）
  - 喪失の直後の取り込みを、専用の例外にする（WinUI の `SurfaceImageSource` は `E_SURFACE_CONTENTS_LOST` を返す。正しいアプリでも起きることなので、取り込みのたびに例外を受けるコードが要る。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8000150515 ）
  - 「新しいフレーム」の知らせを、「更新」とは別の関数にする（絵を渡さずに知らせだけを送る場面が無く、知らせを忘れると絵が出ない。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8000152528 ）
  - フレームを描く間、鍵を持ってアプリのテクスチャを直に読む（休まず描く重いアプリで、UI のフレームが 402〜425 ms 遅れた。`docs/benchmarks/xs1-external-surface.md`）
  - UI のフレームの始めに写し、GPU の描画の終わりはアプリが待つ（Avalonia に近い形。GPU のメモリーは絵 1 枚分で済み、遅れも小さい。待ち忘れたアプリでは、UI のフレームが 20〜21 ms になる。https://github.com/YUKIKEDA/XylemUI/pull/1792#issuecomment-8013755154 ）
  - 1 枚だけを渡し、後は「描いた」と知らせるだけの形を別に足す（Flutter の形。使い方が 2 通りになる。https://github.com/YUKIKEDA/XylemUI/pull/1792#issuecomment-8013755616 ）
  - 放した物を「更新」に渡した時、何もせずに捨てる（絵が更新されないだけなので、作者が間違いに気づきにくい。https://github.com/YUKIKEDA/XylemUI/pull/1792#issuecomment-8013756036 ）
  - 画面の倍率を、窓の倍率を読む別の口で渡す（Avalonia の `TopLevel.RenderScaling`、Flutter の `devicePixelRatio`。絵の大きさと倍率が別々に届き、描くスレッドが読む口も別に要る。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8014649243 ）
  - 描くテストで、写しの終わりをテストのコードが待つ（待つコードが各テストに要り、忘れると、絵が出るかどうかが回によって変わる。https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8014651253 ）
  - 止め忘れた `FrameCallback` を、作った画面が閉じた時にエラーで知らせる（Flutter 3.50.4 の `Ticker` の形、`packages/flutter/lib/src/widgets/ticker_provider.dart` 360〜374 行目。https://github.com/YUKIKEDA/XylemUI/pull/1872#issuecomment-8019830270 ）
  - 動いている `FrameCallback` の `Start` をエラーにする（Flutter 3.50.4 の `packages/flutter/lib/src/scheduler/ticker.dart` 185〜196 行目。https://github.com/YUKIKEDA/XylemUI/pull/1872#issuecomment-8019830791 ）

---

## ローカライズ

Decision（D15 の Grill、Issue #170）:
  アプリの文言のローカライズを要件にする（設計書 §4.11）。
  ARB のメッセージ（ICU MessageFormat 1 の範囲と `selectordinal`）から、Source Generator が型付きのメソッドを生成する。
  ロケールは Signal として Context に置く。数値と日付の書式は、CLDR から作った表で出す。`InvariantGlobalization=true` は保つ。
  部品は英語の文言を辞書から読み、翻訳は別のパッケージに持つ。

Reason:
  Flutter は枠組みを本体に持つ。部品の組 B12（Calendar など）は、月と曜日の名前と週の始まりが要る。
  不変モードのもとでは、.NET の書式は不変カルチャになり、ほかのカルチャは既定で作れない。外すと Linux に `libicu` が要る（§0.1、§6.3）。

Rejected:
  - .NET の `ResourceManager`（.resx）で辞書を持つ（不変モードのもとではカルチャを作れず、言語を選べない。Avalonia の公式の手順は、実行中にカルチャを変えても `x:Static` の表示が更新されないと書いている。差し込みの型と複数形を書く場所も無い）
  - 辞書を持たず、ロケールの Signal だけを出す（Flutter の `gen-l10n` に届かない）
  - 書式を OS の API で出す（Windows の `GetDateFormatEx` など。Linux に相当する API が無く、OS ごとに結果が変わる）
  - 不変モードを外して BCL と ICU で書式を出す（Linux に `libicu` を要求する）
  - LDML 第 9 部の新しい MessageFormat（比べた相手は使っていない。ICU MessageFormat 1 の構文と互換でないと仕様が書いていて、既存の ARB を読めない）
  - 実行時にメッセージの構文を解釈するライブラリ（解釈のたびに確保が起きる。生成したメソッドなら起きない）
  - 翻訳漏れをいつもビルドのエラーにする（Flutter は基準のロケールの文に落として報告する。警告にして、重さをアプリが選ぶ）
  - グレゴリオ暦のほかの暦（和暦など）を v1 に入れる（Flutter の `intl` も Avalonia の Calendar もグレゴリオ暦だけで描く。要るなら別の行にする）
  - Flutter に対応する文が無いメッセージを、エージェントが 82 言語に訳す（訳を確かめられる人がいない。英語と日本語だけを持ち、ほかは英語に落とす）
  - 部品の文言を C# やテーマに英語で直に書く（Avalonia の `ToggleSwitch` の `"Off"`。アプリが訳せない）
  - 廃止された言語コードと地域コードを読み替えない（GPUI。設定ファイルの `iw` が、アプリの宣言した `he` に一致しない。LC1 の Grill の 2 ラウンド目、Issue #835）
  - 読み替えを getter で行い、元の値を欄に残す（Flutter の `Locale`。欄の値と、等しさやタグの文字列が食い違う。作る時に 1 度だけ読み替える。同じ Grill）
  - 読み替えの表を Flutter から写す（2019-02-27 の登録簿のまま更新されていない。今の IANA の登録簿からツールで作る。同じ Grill）
  - `Locale.Parse` が、形の誤ったタグで黙って `und` を返す（壊れた設定と、意図した `und` を見分けられない。`Parse` は例外、`TryParse` は `false`。同じ Grill）
  - タグを検査しない（Flutter の `Locale`。壊れた値がそのまま解決に入る。同じ Grill）
  - 拡張言語を読んで捨てる（`zh-yue` を `zh` にする。広東語が中国語の全体に変わる。RFC 5646 §3.1.7 は `yue` と同じタグとして扱うべきだと書く。PR #836）
  - タグのコードが登録簿にあるかを見る（Flutter も見ない。登録簿が新しくなるたびに、読めるタグが変わる。構文だけを見る。同じ Grill）
  - OS の地域の書式のロケール（Windows の `GetUserDefaultLocaleName`）を、書式の 2 つ目のロケールとして持つ（アプリが宣言していないロケールの表まで要る。OS からは 24 時間表示かどうかだけを取る。LC2 の Grill、Issue #853）
  - BCP 47 の `-u-` 拡張（数字の種類、12 時間か 24 時間か、暦）で書式を変える（`Locale` は 3 つの欄のまま。LC2 の Grill の 2 巡目、Issue #860）
  - ロケールに合わせた並べ替えを行 LC2 に入れる（複数形・数値・日付と独立で、照合の表が大きい。行 CL1 に分ける。LC2 の Grill、Issue #853）
  - 表を作るツールが、アプリの宣言したロケールの分だけ表を出す（spike の形 (a)。全部を入れて参照しない分を NativeAOT に落とさせる形 (b) と、ロケール 1 個でも 10 個でも実行ファイルが 1 バイトも違わなかった（`docs/benchmarks/lc2-cldr-size.md`）。(a) では、アプリのビルドに CLDR のデータとツールが要るようになり、アプリごとに違う表ができる。CLDR のスパイク（PR #870）の後でオーナーが決定）
  - ロケールの名前から表を引く辞書（`CldrLocales.Find("ja")`）を置く（辞書が全部のロケールを参照し、NativeAOT が 1 つも落とせない。全部が要るアプリは `CldrLocales.All` で、そう書く。同じ決定）
  - 地域から文字体系を補う推定を入れない（Flutter の本体。OS が `zh-TW` で、アプリが `zh-Hans`・`zh-Hant` の順に宣言すると `zh-Hans` を選ぶ。表は +80,384 バイト。CLDR のスパイク（PR #870）の後でオーナーが決定）
  - 推定した文字体系を、解決の「OS の言語が文字体系を書いている時」の手順にも使う（OS の `fr-CA` が `fr-Latn-CA` になり、言語と文字体系の一致で `fr` をすぐ返す。LC1 の結果では `fr-FR` だった）
  - 推定した文字体系の違う対応ロケールを候補から外す（OS が `zh-TW` だけで、アプリが `en`・`zh-Hans` を宣言すると、`zh-Hans` でなく `en` になる）
  - アプリが何も宣言しない時に、OS の言語の表を黙って入れる（宣言しないアプリにも全部の表が残る。`root` の表で出す）
  - 複数形の区分を `double` で選ぶ（見える小数の桁が決まらない。英語の `1` と `1.0` は区分が違う。`decimal` の桁を見える桁にする）
  - 通貨の名前を入れる（出す部品の行が無い。記号の標準と narrow の形だけを入れる。Issue #880 の Grill でオーナーが決定）
  - 時間帯の名前（metazone）を入れる（出す部品の行が無い。`gmtFormat` で GMT からの差を出す。UTS #35 第 4 部が、名前の無い時に落ちる先と同じ形である。同じ Grill）
  - 最初の週の最小の日数の値だけを出し、週の番号の関数を出さない（値だけでは週の番号を出せず、部品ごとに数え方が分かれる。`scope.mdc`。同じ Grill）
  - 書式の `y` が 1 つの時も、2 桁の年を今の前後 100 年の窓に入れる（Flutter が固定する `intl` 0.20.3 は、`yy` の時だけ窓に入れ、`y` では書いたとおりの年にする。同じ `intl` を読んでから決める、と同じ Grill でオーナーが決定）
  - LC3 の辞書を、アセンブリに 1 つにして MSBuild のプロパティから読む（案 A）か、AdditionalFiles の項目のメタデータで組に分ける（案 B）（名前の誤りが MSBuild の中で黙って通る。値をコンパイラに渡す `buildTransitive` の props をパッケージに足す必要があるが、今の `XylemUI.Core` のパッケージは props を持たない。A は 1 つのアセンブリに辞書を 1 つしか置けない。アセンブリの属性で宣言すれば、C# の型で検査され（§0 の 1「UI の誤りはコンパイルエラー」）、KM1a の生成器（`src/XylemUI.Generators/ActionTableGenerator.cs` 96 行目の `ForAttributeWithMetadataName`）と同じ読み方になる。Grill の 6 巡目でオーナーが決定、Issue #910）
  - LC3 の辞書を、Flutter の `l10n.yaml` に当たる設定ファイルで宣言する（案 C）（Flutter 3.47.8 は 1 つの `l10n.yaml` から `arb-dir`・`template-arb-file` などを読み、1 つの辞書を作る。`packages/flutter_tools/lib/src/localizations/localizations_utils.dart` 506〜534 行目。設定が C# の型で検査されず、生成器が C# のほかに設定の形式を 1 つ読むことになる。同じ Grill）
  - ARB のロケールを `@@locale` だけから取る（案 A）（Flutter の部品の訳の 116 個の `material_*.arb` は、どれも `@@locale` を持たず、ロケールをファイル名に書く。`material_en_GB.arb` などをそのまま読めない。同じ Grill）
  - ARB のロケールの `_` をエラーにする（案 C）（同じ 116 個のファイル名が `_` を使う。Flutter の gen-l10n も、ファイル名から読んだロケールを `_` の形に直してから `@@locale` と比べる。`gen_l10n_types.dart` 647・655・664 行目。同じ Grill）
  - `plural` の `=0`・`=1`・`=2` を、区分の `zero`・`one`・`two` に読み替える（Flutter 3.47.8 の gen-l10n は、`gen_l10n.dart` 249〜259 行目の表でこう読み替え、ほかの `=N` は 1306〜1320 行目でエラーにする。区分は数そのものではない。CLDR 49 の複数形の規則では、ラトビア語の `zero` は 10・11〜19・20 なども含み、`one` は 21・31 なども含む（`cldr-core/supplemental/plurals.json` の `lv`）。読み替えると、`=0` に書いた文が 10 にも出て、ICU を使う翻訳ツールと結果が変わる。任意の `=N` を、区分より先に完全一致で見る。ICU の細部は LC3 の設計の PR で ICU User Guide を読んで書く。同じ Grill）
  - メッセージのエスケープを持たない（案 A、Flutter 3.47.8 の既定）（文字の部分は `[^{}]+` で、`{` と `}` を文字として書けない。`message_parser.dart` 186 行目。同じ Grill）
  - Flutter の `use-escaping` の規則にする（案 C）（`'...'` を引用にし、対になる `'` の無い `'` は「Unmatched single quotes」のエラーになる。`message_parser.dart` 184・249〜275・322 行目。"l'utilisateur" が書けず、`'` を 2 つ含む文では間の文字が引用になって `'` が消える。ICU の標準の apostrophe の規則なら、フランス語の `'` と文字としての括弧の両方を書ける。同じ Grill）
  - 生成する API を、ロケールを引数で渡す静的メソッドにする（案 B）（呼ぶ所ごとにロケールのシグナルを引いて渡すことになり、呼ぶたびにロケールで分岐する。ロケールごとの不変のオブジェクトなら、ロケールが変わった時に 1 度だけ選ぶ。同じ Grill。決める前に測る数（ロケールを切り替えたフレームと、毎フレーム変わる複数形の文字の割り当て）は、LC3 の設計の PR に書く）
  - 生成する API を、中で Context を読む静的メソッドにする（案 C）（Computed の中の `Use` は例外を投げる（§2.13「引ける所」）。`Accessible(IReadOnlySignal<AccessibilityInfo>)` に渡す名前を Computed で作れず、`await` の後でも呼べない。呼ぶたびに鍵を引く。同じ Grill）
  - 翻訳のパッケージを、アプリが起動時に明示で渡す（案 B、Flutter の `localizationsDelegates`）（パッケージの全部の訳を 1 つで渡す口は、全部のロケールを参照し、NativeAOT が落とせない。宣言したロケールの分だけを渡すには、アプリが `SupportedLocales` と同じ一覧をもう 1 度書くことになる。Flutter 3.47.8 の `getMaterialTranslation` は、1 つの switch で全部の言語のクラスを参照する（`packages/flutter_localizations/lib/src/l10n/generated_material_localizations.dart` 46711〜46985 行目）。モジュールの初期化子での登録なら、アプリの生成器が宣言したロケールの分だけを登録する。116 ロケールと宣言したロケールだけの大きさを測って確かめる。同じ Grill）
  - 翻訳のパッケージが、Primitives の ARB を自分の ARB と一緒に作り直す（案 C）（Primitives の英語の ARB を翻訳のパッケージがもう 1 度コンパイルし、同じ文言の型が 2 つのアセンブリにできる。Primitives はパッケージを参照しないので、パッケージの型を Context の鍵で受け取る口が別に要る。同じ Grill）
  - わざと英語に落とすメッセージを、英語の文を訳のファイルに写して書く（案 A）（Flutter 3.47.8 の `material_ps.arb` は、パシュトー語に訳の無い文を英語で持つ（16 行目の `"firstPageTooltip": "First page"`、`README.md` 199〜201 行目）。訳の漏れと区別できず、どれが英語に落ちるかの一覧（G1）が消える。同じ Grill）
  - 英語に落とすことを、テンプレートの `@key` に書く（案 C）（テンプレートは Primitives にあり、翻訳のパッケージの言語の一覧を Primitives が知ることになる。同じ Grill）
  - 翻訳漏れの警告を、診断の番号ごと消す（案 D）（本当の漏れも消える。同じ Grill）
  - 部品の文言の上書きを、メッセージごとにする（案 B）（生成器が、アプリの辞書と部品の辞書の 2 つを見て合わせる必要がある。基底を継いだクラスを鍵で渡す形なら、型で検査され、実行時にキーで引かない。Flutter 3.47.8 も、`MaterialApp` がアプリの渡した delegate を英語の既定より前に並べ、型ごとに最初の 1 つを使うことで上書きする（`packages/flutter/lib/src/material/app.dart` 930〜940 行目、`widgets/localizations.dart` 57〜66 行目）。同じ Grill）
  - 部品の文言を、実行時に文字列のキーで引く（案 C、Avalonia 12.1.4）（Avalonia は `src/Avalonia.Themes.Fluent/Strings/InvariantResources.xaml` の英語の文をキーで持ち、`Controls/TextBox.xaml` 25 行目の `DynamicResource` で引く。キーの誤りがビルドで見つからず、引くたびに文字列のキーで探す。同じ Grill）
  - LC4 の上書きのクラスが文字列の版だけを上書きした時に、基底の書き手の版が文字列の版を呼ぶ（案 B）（基底は上書きされたかを知れないので、上書きしていない文まで書き手の版が文字列を作り、雛形のロケールで書き手の版の確保 0 が崩れる。両方の上書きを求め、片方だけならビルドのエラーにする。Issue #982 の Grill の 6 巡目でオーナーが決定）
  - 仮想のメンバーを書き手の版だけにし、文字列の版を書き手の版から作る（案 C）（文字列を作るのに Core の公開の書き手が要り、今の `NodeTextWriter` のコンストラクターは internal である。設計の「引数のある文は `virtual` のメソッド」の形とも違う。同じ Grill）
  - `currency` と `simpleCurrency` で `name` を書かない時に、決まった通貨（`USD` など）に落とす（XylemUI の表はロケールの既定の通貨を持たず、利用者に違う通貨が出る。エラーにする。同じ Grill）
  - 表に無い `optionalParameters` の名前を黙って捨てる（書き間違い（`decimalDigit`）の桁が効かないまま通る。エラーにする。同じ Grill）
  - 型が日付で `format` を書かない差し込みに、既定のスケルトン（`yMd`）を選ぶ（時刻を持つ `DateTime` の時刻が黙って消える。Flutter も日付の書式を要るものとする。エラーにする。同じ Grill）
  - 行 LC4 が、使う部品の無い Flutter のメッセージを先に全部（material・widgets・cupertino の 203 個）入れる（XylemUI での使われ方が無いメッセージは、「同じ意味」を決められない。部品の文言は、その部品の行が足す。Issue #1058 の Grill の問い 1）
  - 行 LC4 を、文言を持たない仕組みだけで出す（上書きも登録も使う人がいない。行 LC4 の前に main で利用者に見えた英語は、Core の `Keystroke.ToDisplayString` のキーの名前だった。同じ問い）
  - キーの名前を、Core に置く 2 つ目の辞書から読む（フレームワークの辞書と上書きの鍵が 2 つになる。Flutter は、表示を material の `_LocalizedShortcutLabeler` が `MaterialLocalizations` から組み立てる。`packages/flutter/lib/src/material/menu_anchor.dart` 2484・2535 行目。同じ Grill の問い 2）
  - Core が英語の既定の名前を持ち、名前の表を引数で受ける（Avalonia 12.1.4 の `KeyGestureFormatInfo` の形。`src/Avalonia.Base/Input/Platform/KeyGestureFormatInfo.cs` 20〜24・61〜64 行目。英語にしかならない公開の表示が Core に残る。同じ問い）
  - Flutter の鍵に当てたメッセージに、XylemUI が選んだ英語を使う（訳は Flutter の英語から作られている。`keyboardKeyPageUp` は英語が "PgUp"、フランス語が "PgPréc" で、"Page up" を選ぶと英語だけ略さない。同じ Grill の問い 3）
  - Flutter の鍵に当てたメッセージに、独自の鍵の名前を付ける（Flutter の `MaterialLocalizations` と同じ名前で引けず、名前から対応が読めない。同じ Grill の問い 4）
  - Flutter の ARB を material だけから取る（widgets の "Not selected"（`radioButtonUnselectedLabel`）のように、Flutter に訳のある意味が英語と日本語だけになる。同じ Grill の問い 5）
  - `ps` の ARB の英語の写しを、訳として取り込む（Flutter の README 191〜201 行目のとおり、新しい文は英語のまま入っている。G1 の英語に落ちる一覧に出ない。同じ Grill の問い 6）
  - 上書きの鍵を、`PrimitiveStrings` にだけ手で置く（ほかのライブラリの辞書の文言を、アプリが替えられない。Flutter の上書きは型ごとの汎用の仕組みである。`packages/flutter/lib/src/widgets/localizations.dart` 57〜66 行目。同じ Grill の問い 7）
  - Flutter と同じく、アプリが翻訳のパッケージの参照を足す（足し忘れると、日本語を宣言したアプリの部品が黙って英語になる。宣言しないロケールは実行ファイルに残らないので、参照を足させる理由が無い。同じ Grill の問い 8）
  - 翻訳のパッケージの名前を `XylemUI.Localizations` にする（Flutter の `flutter_localizations` は 3 つの組を 1 つに持つが、`MessageTranslations` は 1 つの基底を参照するので、訳すライブラリごとに 1 つになる。同じ Grill の問い 9）
  - キーの表示の口を、`PrimitiveStrings` に手で足すメンバーにする、またはジェスチャーを引数に取る別の型の静的なメソッド（`KeyDisplay.Format(binding, strings)` の形）にする（前者は辞書の基底に ARB から来ないメンバーを混ぜる。後者は、呼び手がジェスチャーのほかに別の型の名前を知る必要がある。採った拡張も静的なクラスに置くが、呼び手からはジェスチャーのメソッドに見える。Avalonia の `KeyGesture.ToString(format, IFormatProvider)` のように、ジェスチャーのメソッドが名前の表を受ける形にする。同じ Grill の問い 10）
  - 修飾キーの順を Ctrl、Alt、Shift、Win のままにする（WinUI の `VirtualKeyModifiers` の値の順という理由で決めたが、WinUI のコードは Ctrl、Alt、Win、Shift の順に足す。microsoft-ui-xaml の 42ebcfc8、`dxaml/xcp/dxaml/lib/KeyboardAccelerator_Partial.cpp` 106〜123 行目。同じ Grill の問い 11）
  - Flutter と同じく、Enter と矢印を記号（↵ ← → ↑ ↓）で出す（`menu_anchor.dart` 2489〜2496 行目。WinUI は名前のあるキーをすべて訳す語の資源にしていて（`KeyboardAccelerator_Partial.cpp` 196〜378 行目）、記号では Windows の標準のメニューと同じ見え方にならない。同じ Grill の問い 12）
  - ロケールのクラスを `internal` のままにする（上書きは基底を継ぐしかなく、`ja` の窓で 1 つの文を替えると、ほかの文がすべて英語になる。Flutter はロケールのクラスを公開している。`generated_material_localizations.dart` 22617 行目。同じ Grill の問い 13）
  - 上書きの関数に、すべての表でオブジェクトを返させる（日本語だけを替えたいアプリも、ほかのロケールのオブジェクトを自分で作ることになる。Flutter の delegate は、`isSupported` が `false` のロケールを次の delegate に譲る。同じ Grill の問い 14）
  - 行 LC4 を 1 つの PR にする（取り込みの道具と 82 言語の訳を、キーの表示と上書きと一緒にレビューすることになる。単独でマージでき、出した機能が半分にならない 3 つに分ける。同じ Grill の問い 15）
  - 継がれないロケールのクラスを `sealed` にする（`PrimitiveStringsJa` のように継がれないロケールをアプリが継げず、日本語を残して 1 つの文だけを替えられない。Flutter の `MaterialLocalizationJa` も継げるクラスである。`generated_material_localizations.dart` 22617 行目。決定（[PR #1059 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））
  - 翻訳のパッケージに `XylemUI.Theme.Fluent` を依存させる（Fluent のテーマを使わずに Primitives の部品を使うアプリ（サンプルの Todo と Counter）は、テーマを参照しないので、部品が黙って英語になる。Grill の問い 8 で退けた形である。どのアプリも参照する `XylemUI.Desktop` を依存させる。[PR #1059 のレビュー](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434934471) の B1、決定（[PR #1059 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7435407551))）
  - Flutter に対応する文が無いメッセージの手書きの訳を、道具のフォルダの別のファイルに置き、道具が翻訳のパッケージの ARB に合わせる（1 つのロケールの訳が 2 か所に分かれ、アプリの ARB と同じ形で読めない。翻訳のパッケージの ARB に手で書き、道具は `x-xylem-flutter` の鍵と `@@x-xylem-untranslated` だけを書き直す。決定（[PR #1059 の問い 6](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7435407551)））
  - 名前の一覧に無いキー（`OemComma` などの OEM キー）を、`Key.ToString()` の列挙の名前（"OemComma"）のまま出す、または US 配列の文字を固定の表で出す（前者は利用者に意味が通じない。後者は日本語の配列などで刻印と違う文字になる。WinUI は `MapVirtualKeyW(MAPVK_VK_TO_CHAR)` で今の配列の文字にする。`KeyboardAccelerator_Partial.cpp` 138〜160 行目。決定（[PR #1059 の問い 7](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7435407551)））
  - OEM キーの文字を読む口を `IPlatformSettings` に置き、配列の切り替えを `PlatformSettingsChanges` の印で知らせる（配列を替えた直後に表示も変わるが、WinUI に無い動きのために設定の印と OS の通知の読み取りが増える。`IPlatformSettings` は OS が変えた時に知らせる値の置き場で、これは表示を組み立てる時に引く問い合わせである。WinUI も表示の文字列を求める時に `MapVirtualKeyW` を呼ぶ。`KeyboardAccelerator_Partial.cpp` 138〜160 行目。`IPlatformApp` に `Rune KeyCharacter(Key key)` を足す。決定（[PR #1059 の問い 8](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7436324240)））
  - Flutter の鍵との対応を、別の対応表のファイルに書く（Flutter に当てたメッセージの鍵は Flutter の鍵と同じなので、表は取り込み元の組しか持たない。雛形の ARB の `@鍵` の独自の属性に書けば、メッセージと対応が 1 か所にある。Flutter も `@鍵` に `x-flutter-type` を置く。決定（[PR #1059 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））
  - 日本語の矢印のキーの名前を記号（「←」「→」「↑」「↓」）にする（Grill の問い 12 で、WinUI にそろえて Enter と矢印を記号でなく語のメッセージにした。日本語だけ記号にすると、その理由に反する。「左」「右」「上」「下」の語にする。決定（[PR #1059 の問い 5](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））
  - 文字を読む口に何も置かれていない時に、名前の無いキーを表示から省く（WinUI の形。`KeyboardAccelerator_Partial.cpp` 161〜167 行目。修飾キーだけが残り、どのキーで動くのかが読めない）、または US 配列の文字を固定の表で出す（口が空なのはホストもヘッドレスのアプリも無い時で、その時の配列は分からない。刻印と違う文字を出すより、英語の名前のほうが誤らない。Flutter も英語の `keyLabel` に落とす。`menu_anchor.dart` 2578 行目。決定（[PR #1063 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1063#issuecomment-7438875171) の問い 2））
  - テンキーの数字と演算子を、名前の無いキーとして今の配列の文字（`1`、`*`）で出す（上の段の数字や記号と同じに見え、どのキーで動くのかが読めない。WinUI はテンキーの数字に "Num 0"〜"Num 9" の資源を持ち（`KeyboardAccelerator_Partial.cpp` 327〜336 行目、`Microsoft.UI.Xaml.Common.rc` 382〜391 行目）、`MapVirtualKeyW` に回すのは資源の無いキーだけである。Flutter の material も `keyboardKeyNumpad1`（英語 "Num 1"、日本語「テンキー 1」）などで引く。`menu_anchor.dart` 2629〜2648 行目。決定（[PR #1063 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1063#issuecomment-7438875171) の問い 1））
  - 取り込みの道具が、Flutter の地域・文字体系のファイルを全文のまま写す（XylemUI の生成器はファイルにある鍵をすべて上書きするので、地域ごとに言語と同じ文の上書きが実行ファイルに残り、ARB を読んでも違いが分からない。Flutter の生成器は言語のクラスと違う値だけを上書きする。`MaterialLocalizationEnAu` は 26 個。決定（[Issue #1058 の実装の 2 つ目の問い 1〜3](https://github.com/YUKIKEDA/XylemUI/issues/1058#issuecomment-7438628511)）の問い 1）
  - 地域・文字体系のファイルの `@@x-xylem-untranslated` に、そのファイルに無い鍵をすべて挙げる（言語のファイルが訳した鍵まで英語に落ちると挙がり、`UntranslatedFor` が事実と食い違う。同じ決定の問い 2）
  - `zh_HK`・`zh_TW` だけを Flutter のファイル名どおりに写す（`zh-Hant` と `zh-MO` が、束を探す順で `zh` の簡体字に落ちる。Flutter は `localizations_utils.dart` 138〜185 行目で、最初の Hant の地域から `zh_Hant` を補う。同じ決定の問い 3）
  - 未翻訳の一覧を、ビルドやテストの時だけ en との差で求め、生成したコードに入れない（`UntranslatedFor` は実行時に一覧を返すので、リフレクションを使わずに作るには生成したコードに要る。Issue #1518）
  - `.gitattributes` のマージドライバーで一覧の衝突を解く（ドライバーはクローンごとに `git config` が要り、GitHub の PR のマージの判定と CI のマージでは動かない。`merge=union` は 1 行の JSON の配列を壊す。Issue #1518）
  - 一覧を 1 鍵 1 行にして並べる（鍵は雛形の末尾に足されるので、末尾の行どうしで衝突が残る。Issue #1518）
  - ビルドのたびに取り込みの道具を回し、一覧を `obj` に書く（生成器がすでに雛形と全訳を読んでいるのに、別のプロセスと MSBuild のターゲットが増える。Issue #1518）

---

## スコープ外

Decision:
  Web（Wasm）とモバイル（iOS / Android）は v1 の non-goal。守るのは「Core が OS の型を参照しない」だけ。

Rejected:
  - 「アーキテクチャを一切壊さずにモバイル / Web へ展開できる」という保証を書く

---

## 目標 / スコープ

Decision:
  Vision は Flutter / Avalonia / GPUI 級のまま。Engineering Requirement は §11 の Acceptance で切る。
  a11y は、ノードの上で書き、そこから別の木を作る（GPUI の形）。支援技術がつながっている間だけ作る。行 P02g で UIA の provider と一緒に入れる（D3 の Grill、Issue #441）。

Rejected:
  - Vision を副次目標に格下げする
  - v1.0 終了条件を「Flutter 級」の一言にする
  - a11y を UiNode 1:1 のまま v1.0 を出し、別の木を v1.1 に送る（比べた 3 つはどれも別の a11y の木を持つ。公開の `AccessibilityInfo` を v1.0 で固めた後に変えると破壊的な変更になる。v1.1 に送る理由は、v1.0 の終了条件を作ることだけだった。D3 の Grill、Issue #441）

---

## 対応する Windows の最も古い版

Decision:
  Windows 11（ビルド 22000）（設計書 §1、Issue #897 でオーナーが決定）。Windows 11 より前の版のためだけの手順と道は設計に置かない。

Reason:
  古い版には対応しなくてよい。1809 は一般のサポートがもう終わっている（どちらもオーナーの判断）。
  この決定で、Windows 10 のすべての版と、Windows 10 を元にした LTSC の版（LTSC 2019 を含む）が外れる。比べた実装（.NET 10・Flutter・Zed・Avalonia）はどれも Windows 10 で動くので、XylemUI はそれより狭い。

Rejected:
  - Windows 10 1809（ビルド 17763）を最も古い版のままにする（T4 の決定。LTSC 2019 の利用者を残すためだった。この版のために、行 TH1 は 1809 での確認と、文書に無い題名の棒の属性 19 を試し直す道を持っていた）

---

## アニメーション

Decision:
  宣言の形は、値の変化に追う遷移（描画の値だけ）と、値をシグナルとして出す外から動かすアニメーション（バネの `Fling` を含む）の 2 つ。UI スレッドだけで動かし、ウィンドウの一覧が空でない間だけフレームを予約する。時刻はフレームの時刻。カーブは 3 次ベジェで、Fluent のトークンはテーマに置く。OS の「動きを減らす」設定に従う。`Show` の登場と退場は、包むノードの不透明度と位置を `Show` が動かす（D7 の Grill、Issue #166、設計書 §2.14）。


Decision（`ShowMotion` を広げる形、設計の PR #1409 の問い 1〜6、2026-12-19 にオーナーがすべて推奨のとおりに決定。https://github.com/YUKIKEDA/XylemUI/pull/1409#issuecomment-7858047461 ）:
  `ShowMotion` は `sealed class` のまま、元を変えずに新しい動きを返す `Scale(outScale)`・`Exit(duration, curve)`・`WithoutExit()` と、作り方 `FadeSlideBySize` を足す。途中で向きが変わった時は、端に着くまで走っている曲線のまま戻す。Drawer のずれは自分の大きさの割合で持つ。ポップアップの動きのずれは、置き場所が反対側に回した軸で、いつも符号を反す（API は足さない）。入りの遅れは足さず、行 NS1 の PR で足す。Drawer の影は別に動かさず、不透明度と一緒に現れて消える。

Reason:
  Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）は、どれも UI スレッドで動かす仕組みを主に持ち、フレームは動いている間だけ予約し、時刻はフレームの時刻である。要件 7 の「ジェスチャー追従」には、値を外から動かす形が要る。疑似状態は描画の値しか変えない（Invariant 14）。Fluent 2 のカーブはどれも 3 次ベジェで、Fluent の部品は 1 区間の動きしか使わない。

Rejected:
  - キーフレームを v1 に入れる（Fluent の部品に要らない。要るようになったら行を足す）
  - 遷移で layout のプロパティも動かす（疑似状態が layout を無効にしない決まりと合わない。layout を動かすときは、外から動かすアニメーションのシグナルを結ぶ）
  - 描画スレッドでアニメーションを動かす（Avalonia の Composition 相当。木の写しを描画スレッドに持つことになり、§5.0.1 の 1 つの木を描き直す前提が変わる）
  - 途中で目標が変わったとき、残りの距離に応じて長さを縮める（Flutter の `animateTo` の形。implicit の遷移は、Flutter も Avalonia も長さを初めからにする）
  - `Show` の退場で、子の Effect に動きを書かせる（退場の間は子の購読を切る §2.7 の決まりと合わない）
  - `Show` の部分を包むノードを足して、その不透明度と位置を動かす（D7 の文言。V3 で `Show` は箱を木に足さないと決め、足すと layout が変わる。AN1 で、部分の根のノードに使う人の値とは別の「出ている度合い」を持たせる形にした、Issue #475）
  - `ShowMotion` を `sealed record` にして、`OutScale`・`ExitDuration`・`ExitCurve`・`HasExit` を `init` の欄で受ける（PR #1409 の問い 1 の (b)）（型を class から record に変え、等しさの意味も変わる。今の `ShowMotion` と `Curve` は作り方だけを公開する）
  - 途中で向きが変わった時に新しい向きの曲線へ替え、曲線の逆関数で度合いを置き直す（問い 2 の (b)）（逆関数が要る。Flutter 3.47.8 の `CurvedAnimation` は、端に着くまで曲線を替えずに値の跳びを避ける、`packages/flutter/lib/src/animation/animations.dart` 400〜434 行目）
  - Drawer のずれを窓の大きさの割合で持つ（問い 3 の (b)）（small の Drawer が窓の幅だけ遠くから入る。Fluent v9 は Drawer 自身の大きさの分だけ動かす、microsoft/fluentui `1f59fc2` の `packages/react-components/react-drawer/library/src/shared/drawerMotions.ts` 24〜45 行目）
  - 置いた側に合わせて向きを反すのを、`ShowMotion` の印を付けた動きだけにする（問い 4 の (b)）（反対側に回ったのに元の向きから滑り込むのは、どの部品でも誤りである。Fluent v9 の Popover はいつも置いた結果から向きを作る、`react-popover/library/src/components/Popover/PopoverSurfaceMotion.ts` 4〜6・28〜34 行目）
  - 入りの遅れ（Fluent v9 の presence の `delay`）を、行 B7 で足す（問い 5 の (a)）（行 B7 に使い手が無い。行 NS1 の PR が、WinUI のページの遷移を写す時に足す）
  - `ShowMotion` に影の度合いを足し、Drawer の影を 0 から `shadow64` へ動かす（問い 6 の (b)。Fluent v9 の `drawerMotions.ts` 86〜101 行目）（描く値を 1 つ増やす。違いは動きの間の影の濃さだけである）

Decision（グラデーションの遷移、行 AN2、2026-12-23（UTC）にオーナーがすべて推奨のとおりに決定。[種類](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7997949095)・[点の色](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7998082410)・[色の点](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7997950757)・[色空間](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7997952971)・[角度](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7997954090)）:
  種類か色空間が違う 2 つは重ねて入れ替える。色の点は、数が同じなら順番どおりに組にして位置も動かし、違えば両方の位置を合わせて色だけを混ぜる。点の途中の色は、グラデーションの中と同じく、その色空間でアルファを掛けて混ぜる。単色どうしの遷移の混ぜ方（sRGB、アルファを掛けない）は変えない。角度は書いた数のとおりに動かす。

Reason:
  重ねると、途中で後ろが余分に透けず、急に変わる所も無い。位置を動かすと、光の帯などが滑らかに動く。角度を数のとおりにすると、1 周する動きも、近い方へ回る動きも書ける。

Rejected:
  - 種類が違う時、前を消してから次を出す（Flutter 3.47.8 の `gradient.dart` 347 行目。真ん中で完全に透明になり、後ろが見える）
  - 種類が違う時、長さの半分で切り替える（Avalonia 12.1.4 の `GradientBrushAnimator.cs` 64〜65 行目。急に変わる）
  - いつも両方の位置を合わせて色だけを混ぜる（Flutter の 45〜66 行目。位置を変えても、帯が動かずに消えて別の場所に出る）
  - いつも順番どおりに組にし、足りない分は最後の点を繰り返す（Avalonia の 98〜121 行目。数が違うと、余った点が端から広がるように動く）
  - 色空間が違う時、色空間だけを半分で切り替える（Flutter が `tileMode` を扱う形、548 行目。真ん中で色が飛ぶ）
  - 点の途中の色を、今の単色の遷移と同じく、sRGB でアルファを掛けずに混ぜる（Flutter の `Color.lerp` の形。透明な黒へ変わる途中が黒ずみ、グラデーションの中の塗り方ともそろわない）
  - 角度をいつも近い方へ回す（1 周する動きが書けない）
  - フレームごとに新しい `GradientBrush` を作る（フレームの経路で確保する）
  - 塗りの命令を 2 回重ねて入れ替える（半透明の色で、途中の濃さがずれる）
  - 重ねる層の数に上限を置き、超えたら割合の小さい層を捨てる（捨てた時に色が飛ぶ。種類と色空間の組ごとに 1 つの層なら、多くても 6 つで、捨てる層が無い）
  - グラデーションを重ねる所だけを別のシェーダに分け、最初に使う時に作る（NVIDIA で 1 回だけ増える約 1.8 MB を、使わないアプリから無くす見込みの形。変化が始まる最初のフレームにシェーダを作る時間が入り、変化の間は描く命令も分かれる。1 回だけで増え続けないので、残すことにした。2027-01-01 の[決定](https://github.com/YUKIKEDA/XylemUI/issues/2227#issuecomment-8282354297)。Flutter の Impeller は種類ごとにシェーダを分け、GPUI は 1 つのシェーダの中で描く）

---

## 文字の入力

Decision:
  `Primitive.TextField`（1 行と複数行）を、双方向の `Signal<string>` と任意の `Signal<TextSelection>` で入れる。`WM_KEYDOWN` と `WM_SYSKEYDOWN` を `TranslateMessage` の前に配り、止めたキーは翻訳しない。AltGr は修飾キーを外した `ToUnicodeEx` と比べた `PrefersCharacter` で見分ける。キャレットの点滅と幅は Windows の設定から読み、`TimeProvider` のタイマーで切り替える。クリップボードは同期でプレーンテキストだけ、やり直さない。元に戻すは 300 ms 未満の続く編集をまとめる。押してもフォーカスを移さない印 `.KeepsFocusOnPress()` を足す（P02b の Grill、Issue #481、設計書 §4.9）。

Reason:
  Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読み、問いごとに比べた。翻訳の前に配る GPUI の形は、印の状態を持たず、SYS のキーもまとめて扱える。Windows のクリップボードは同期で開くので、非同期の API は要らない。キャレットの点滅と太さは Windows のアクセシビリティの設定で、XylemUI は「動きを減らす」設定と同じく OS のアクセシビリティの設定に従う。

Rejected:
  - 範囲をまたぐ静的な文字の選択（`SelectionArea`）を P02b に入れる（Flutter でも欄の選択とは別の仕組みで、互いに依らない。行 P02b2 に分けた）
  - 文字と選択を 1 つのコントローラーに持つ（Flutter の `TextEditingController`。文字だけを結ぶアプリも選択を扱うことになる。Avalonia と同じく、シグナルを 2 つに分けた）
  - 止めた Down の後の `WM_CHAR` を、印で無視する（Avalonia の `_ignoreWmChar`。印の状態を持ち、`WM_SYSKEYDOWN` では立てない）
  - キーの Down を次の `WM_CHAR` まで持ち、まとめて送る（Flutter の `keyboard_manager.cc`。キーの配送が文字のメッセージを待つことになる）
  - AltGr で、偽の Ctrl の Up を作る（Flutter。K1 は 2 つの Down をそのまま配ると決めた。欄は `PrefersCharacter` で見分ければよい）
  - 1 つの `WM_CHAR` を 1 文字の文字列にする（Avalonia。絵文字が 2 つのイベントに分かれる）
  - キャレットの点滅を決まった 500 ms にする（3 つとも。Windows の「テキストカーソル」の設定に従わない）
  - キャレットの幅を 2 にする（Flutter と zed。Windows の「テキストカーソルの太さ」に従わない）
  - キャレットの点滅をアニメーションの一覧で動かす（一覧は空でない間、毎回の垂直同期でフレームを予約する）
  - 単語の境界を、文字の種類で歩いて決める（Avalonia の `StringUtils`。サロゲートを扱わず、UAX #29 と違う）
  - 3 回のクリックで、いつも全体を選ぶ（Avalonia）、または行を選ぶ（zed）（Flutter の Windows の、1 行は全体、複数行は段落にした）
  - クリップボードの API を非同期にする（Flutter と Avalonia。Windows のクリップボードは同期で開く）
  - 開けないクリップボードを、待ちながらやり直す（Avalonia の 100 ms おきに 10 回。UI スレッドが止まる）
  - 1 行の欄への貼り付けで、`\n` だけを取り除く（Flutter。2 行が間に何も挟まずにつながる）
  - IME が指定した範囲を、書記素の境界まで広げる（2026-12-23 にオーナーが推奨の案を選んで決定。記録は [PR #1710 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1710#issuecomment-7987553357)。IME の持つ写しと欄の文字がずれる。Chromium も Avalonia 12.1.4 も広げない）
  - IME が指定した範囲の端がサロゲートの組の途中にある時、書き換えを断る（Chromium の `ui/gfx/render_text.cc`、bd1ea5fd、`SelectRange` 867〜883 行目と `IsValidLogicalIndex` 1195〜1207 行目。IME は書いたつもりなので、断っても写しとずれ、入れた文字も失う。同じ決定で、組の全体に広げる方を選んだ）
  - 元に戻すを、500 ms に 1 回までの保存にする（Flutter）、または 7 文字ごとの保存と 10 の上限にする（Avalonia）
  - 元に戻すの記録に、文字全体の写しを持つ（長い複数行の欄で、まとまりごとに文字全体を持つことになる）
  - 1 行の欄の Enter で、フォーカスを手放す（Flutter。Todo で続けて項目を足せない。Avalonia と zed はフォーカスを残す）
  - フォーカスを失ったときに選択を消す（Avalonia の `ClearSelectionOnLostFocus`。Flutter は消さない）
  - 欄の外を押したら、欄がフォーカスを手放す（Flutter のデスクトップ。何も無い所を押してもフォーカスを外さない §7 の決まりと合わない）
  - `Primitive.Button` の既定で、押してもフォーカスを移さない（zed。Windows では、押したボタンがフォーカスを取るのがふつうの動きである）
  - 選択した文字の色を変えない（Flutter。Windows の濃い選択色の上で、黒い文字が読みにくい）
  - 行の上端と高さを、レイアウトが `LaidLine` か行の結果に書く（P02b の Grill の Q16。行の結果を大きくするだけで、使わないフィールドでも、`resize-text` の折り返す 1 万の葉の最初のレイアウトが 71〜76 ms になった。main は 59〜61 ms。オーナーが、TextField が自分の葉の上端を持つ形に改めた）

---

## 範囲をまたぐ文字の選択

Decision:
  `Primitive.SelectionArea` が包む部分木の中の文字の葉をまたいで選ぶ（設計書 §4.10、P02b2 の Grill、Issue #495）。文字の葉が選択の範囲を持ち、描く段が矩形と文字の色を描く。欄もこの描き方に移る。葉は木の順に並べ、コピーは葉と葉の間を改行でつなぐ。Ctrl+A・Ctrl+C・Ctrl+Insert を扱い、領域がフォーカスを失うと選択を消す。ドラッグが端を越えると、いちばん近いスクロールの箱を越えた距離 × 30 の速さでスクロールする。

Reason:
  Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読み、問いごとに比べた。範囲をまたいで選べるのは Flutter の `SelectionArea` と zed のマークダウンの文書だけで、どちらも文字を描く部品が自分の選択を描く。アプリが書く静的な文字には、欄のように範囲のスタイルで書き直す形が使えない。

Rejected:
  - 文字ごとに `.Selectable()` を付け、その中だけを選ぶ（Avalonia の `SelectableTextBlock`。複数の葉をまたげない）
  - 静的な文字をいつも選べるようにする（ブラウザの形。ボタンの文字を押しても選択が始まる）
  - 静的な文字だけが葉の選択を使い、欄は範囲のスタイルで書き直したままにする（仕組みが 2 つになり、欄は選択が変わるたびに葉の文字を書き直し続ける）
  - 領域が文字の上に矩形を重ねて描く（選んだ文字の色を変えられない）
  - 選び始めるたびに、葉を画面の位置で並べ直す（Flutter。選び始めるたびにすべての葉を並べ替え、3 px の重なりで同じ行とみなす目安を持つ）
  - 4 回のクリックで全体を選ぶ（zed）、3 回で全体を選ぶ（Avalonia）（Flutter の Windows の、回数を 3 で止めて段落を選ぶ形にした）
  - Shift+矢印・Shift+Home・Shift+End で選択を広げる（Flutter。キャレットの無い文字の上で葉をまたいで上下へ移る仕組みが要る。Avalonia と zed も広げない）
  - 外を押したときに消し、フォーカスを失っても残す（zed。フォーカスを持たない領域が Ctrl+C を受けられない）
  - 葉と葉の間に何も入れずにつなぐ（Flutter。並んだ短い文字が 1 語につながる）
  - 右クリックのメニューを P02b2 で入れる（ポップアップは行 P02d。欄のメニューと一緒に入れる）
  - ドラッグで端を越えてもスクロールしない（Avalonia。見える範囲より先を選べない）

---

## IME

Decision:
  Windows の IME は TSF でつなぐ（設計書 §4.7、P02c の Grill、Issue #506）。欄が Core の「文字の入力の相手」（`ITextInputClient`、文字・選択・変換中の範囲・範囲の位置・置き換え）を実装し、TSF の文書の口（`ITextStoreACP2`）はこれに読み替える。変換中の文字は欄の中に、文節ごとの下線で描く。変換中にフォーカスが移ったら確定する。IME は文字を受け付ける部品にフォーカスがある間だけ有効にする。タッチキーボードは、指かペンで欄にフォーカスが入ったら `InputPane.TryShow` で出す。

Reason:
  要件に挙げた再変換・周辺の文字・タッチキーボードを、すべて満たせるのは TSF だけである。IMM32 でも `WM_IME_REQUEST` で再変換と周辺の文字は扱えるが、タッチキーボードの予測と自動修正、入力の種類の通知、候補の窓を欄にそろえることは TSF の文書の口の側にしかない。Chromium は 2019 年に TSF を既定にし、2024 年に IMM32 を消した。WPF も TSF の文書の口を持つ。比べた 3 つの UI フレームワーク（Flutter・Avalonia・GPUI）は IMM32 だが、どれも再変換と周辺の文字に答えない。

Rejected:
  - IMM32 でつなぐ（Flutter・Avalonia・GPUI。タッチキーボードの予測と自動修正、入力の種類、候補の窓をそろえることが届かない。この節の前の版は、理由を工数としていた。Issue #54）
  - IMM32 で `IMR_RECONVERTSTRING` と `IMR_DOCUMENTFEED` にも答える（再変換と周辺の文字は届くが、タッチキーボードの機能が届かない）
  - アプリから OS へ変換の状態を押し付ける口（この節の前の版の `ITextInputBackend`。TSF は OS が文書を読みに来る形で、向きが逆）
  - 変換の状態をノードに持たせる（この節の前の版の `ImeCompositionState`。持つのは欄だけで、ノードの大きさは要らない）
  - 変換中の文字を IME の窓に任せる（比べた 5 つとも欄の中に描く）
  - 変換中の文字を下線 1 本で描く（Flutter・Avalonia・GPUI。変換中の文節が分からない）
  - 変換中にフォーカスが移ったら取り消す（Flutter。打った文字が消える）
  - タッチキーボードを TSF に任せて出す（Chromium は出たり消えたりが揃わず、2020 年に外した）
  - 変換中の文節を太い実線、ほかの文節を細い実線と決めて描く（P02c の Grill の最初の形。Google 日本語入力が示す点線を捨てる。Chromium と WPF は IME が示す線の形と太さで描く、スパイク #510、Issue #514）
  - 隣り合う文節の下線の間を空けない（同じ形の文節が隣り合うと区切りが見えない。Blink と WPF は空ける、Issue #518）
  - 変換中も `MaxLength` で打つたびに切る（Flutter の Windows の既定。Avalonia・WPF・Blink は確定のときに切る、Issue #518）
  - 確定した文字を、直前に打った文字と同じ元に戻すの 1 回分にまとめてよいとする（Blink・Avalonia。WPF と zed は 1 回の変換を 1 回分にまとめる、Issue #518）

---

## スクロールの組（行 B10）

Decision（Grill の 12 巡目、Issue #927）:
  ScrollBar は行 B10 の Primitives の部品で、`ScrollState` を読み書きする。Core は棒を描かず、中身と一緒に動かない重ねる場所と「スクロールした」の知らせを足す。既定の見せ方は OS の設定（Windows の `UISettings.AutoHideScrollBars`）に従い、棒ごとに変えられる。棒は Tab で止まらず、a11y の役は ScrollBar で、読み取りだけの RangeValue を持つ。

Decision（設計の PR #1311 の問い 1〜16、オーナーが推奨の案をすべて選んで決定。Issue #1310 の https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7656151990 が記録で、オーナーが PR #1311 の https://github.com/YUKIKEDA/XylemUI/pull/1311#issuecomment-7665329915 で、その答えのとおりと確かめた）:
  重ねる場所は子の印 `.Pinned()`、知らせは `ScrollState.Scrolled`（入力の種類 `ScrollSource` 付き）、棒は位置・最大・見える大きさと位置を書く口を持つ小さなインタフェースを読む。見せ方は `ScrollBarVisibility { System, AutoHide, Always, Never }` で、`Scroll` の軸はいつも溝を取る。溝の押下は見える大きさの 0.8 倍ずつ繰り返し、矢印は 50 画素、つまみの最小は 30 画素、繰り返しの最初は OS のキーの遅れで間隔は 50 ms。Primitives が 3 つの状態と WinUI の時間（2 秒・0.4 秒・0.5 秒）を持ち、位置の変化と箱の上のマウス・ペンの動きで出す。棒はフォーカスを取らない。既定の名前は "Vertical"・"Horizontal"。目盛り付きの ScrollBar は印とラベルの両方を任意で受ける。仮想化した一覧の棒は見積もりを含む位置を読み、ドラッグはポインタの割合を今の最大に掛ける。スクロールする箱を持つ Primitives の部品は自分で棒を付ける。OS の設定は `IPlatformSettings.AutoHideScrollBars` と `PlatformSettingsChanges.AutoHideScrollBars = 128`（設計書 §13.1「スクロールの組」、§6.0）。


Decision（問いに無かった細部 A1〜A6、実装の PR #1317 の 9 点 B1〜B9、PR #1329 の 11 点 C1〜C11、`.Pinned()` の公開 D。2026-12-13 にオーナーがすべて推奨の (a) を選んで決定。https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7667342287 ）:
  棒はポインタが上にある間とドラッグの間は隠れず、動きを減らす時は消え方を動かさず、つまみの最小は `MinThumbLength` で変えられる。測ることの閾値と 4 つの実装の PR の分け方は設計書のとおり。知らせの種類は、ドラッグ＆ドロップの端の自動スクロール・支援技術の SetScrollOffset・回る一覧の `ScrollToIndex` と寄せが `App`、fling が `Pan`、精密タッチパッドの `WM_MOUSEWHEEL` が `Wheel` で、clamp・合わせ直し・リングの付け替えは知らせない。印の子にフォーカスが入っても親の箱は動かさない。印の子の静的な位置は枠線の内側の箱の始まりで、スクロールしない親では印は何もしない。ScrollBar の 11 点は PR #1329 の実装のとおり。`.Pinned()` は、行 B11 の `Absolute` と同じ辺の形で公開にする（設計書 §13.1「スクロールの組」）。
Reason:
  12 巡目: 比べた 3 つとも、スクロールする箱は棒を描かず、棒は別の部品である（Flutter 3.47.8 の `packages/flutter/lib/src/widgets/scrollbar.dart` 2268〜2271 行目、Avalonia 12.1.4 の `src/Avalonia.Themes.Fluent/Controls/ScrollViewer.xaml` 46・49 行目、zed v1.25.3 の `crates/ui/src/components/scrollbar.rs` 105 行目の `WithScrollbar`）。部品にすれば、テーマが棒の見た目を被せられる（§13.1）。
  比べた 4 つ（WinUI `3f2cbed9`、Avalonia 12.1.4、Flutter 3.47.8、zed v1.25.3）の形と値のうち、XylemUI の分担（Core は描かない、テーマは見た目だけ）と既にある規則（§7 のキーの量、行 B1 の RepeatButton、§3.4.1 の `ScrollbarWidth`）に合うものを選んだ。上流の行は設計書 §13.1「スクロールの組」と PR #1311 の本文に書いた。

Rejected:
  - ポインタが棒の上にある間とドラッグの間も、2 秒で隠す（つかんでいる棒が消える。A1）
  - 動きを減らす時も、消え方をアニメーションにする（§6.0 の設定に従わない。A2）
  - つまみの最小を 30 に固定する（テーマが細い棒や大きい画面に合わせられない。WinUI もリソースで上書きできる。A3）
  - 測ることの閾値をオーナーが別に決める（A4）
  - 実装の PR を 4 つと違う形に分ける（A5）
  - 公開する形を変える（A6）
  - ドラッグ＆ドロップの端の自動スクロールに種類 `DragDrop` を足す（Flutter の `EdgeDraggingAutoScroller` もアプリと同じ `animateTo` で動かす。B1）
  - 印の子にフォーカスが入ったら親の箱を動かす（印の子は中身と一緒に動かないので、動かしても見え方が変わらない。B2）
  - fling に種類 `Fling` を足す（WinUI は慣性を操作の続きとし、出す印を変えない。B3）
  - clamp・合わせ直し・リングの付け替えを種類 `Layout` で知らせる（WinUI と Avalonia の形。利用者が動かしていないのに棒が出る。B4）
  - 精密タッチパッドの `WM_MOUSEWHEEL` を見分けて別の種類にする（Flutter の Windows の窓もマウスとして渡す。B5）
  - 支援技術の SetScrollOffset と、回る一覧の `ScrollToIndex` と寄せに別の種類を足す（WinUI の a11y もアプリと同じ口で動かす。B6・B7）
  - 印の子の静的な位置を、印の無い絶対位置の子と同じく layout ごとに変える（flex と block で棒の位置が内容の箱にずれる。B8）
  - スクロールしない親の下の印を誤りにする（箱の設定を後で変える部品が、そのたびに誤りを避ける必要がある。B9）
  - 隠れた棒がポインタを受ける、または a11y の木から外す（見えない棒が中身の端の押下を奪う。木から外すと支援技術が範囲を読めない。C1）
  - 溝をつまみより細くする（C2）
  - 矢印を常に置き、テーマが隠す（使わない矢印のノードが残る。C3）
  - 日本語の名前を「縦」「横」にする（C4）
  - 縦横の 2 本が見える時、片方を角まで伸ばす（C5）
  - どちらの軸もスクロールしない箱への `ScrollBars` を何もしない（付けたつもりの棒が出ない誤りに気付けない。C6）
  - タッチでも箱の上の動きで棒を出す（タッチは動き自体がパンで、`Scrolled` で出る。C7）
  - ドラッグの位置をフレームごとに書く（ポインタが止まっていても書き続ける。C8）
  - 押した時は繰り返しが始まるまで動かさない（行 B1 の RepeatButton と違う。C9）
  - 繰り返しの止め方と続け方を棒だけの決まりにする（C10）
  - a11y の Step と LargeStep を WinUI の値にする（キーと矢印で動く量と、支援技術に見せる量がずれる。C11）
  - 設定の変化を、レジストリの `HKCU\Control Panel\Accessibility` を見張って知る（WinUI の古い `ScrollViewer` の形、`dxaml/xcp/dxaml/lib/DXamlCore.cpp` 4736〜4760 行目）。切り替えても `WM_SETTINGCHANGE` は届かず（オーナーが実機で確認、PR #1314 のコメント 7666983171）、オーナーは `IUISettings5::add_AutoHideScrollBarsChanged` を選んだ（PR #1314 のコメント 7667398252）
  - `.Pinned()` を internal のままにし、公開の時期を別の行で決める（行 B11 で `Absolute` が公開になり、PR #1317 で決めた公開の条件がそろった。D）
  - Core のスクロールする箱が棒を描く（Core に部品を置かない（§13.1）規則に反し、テーマが棒の見た目を変えられない。比べた 3 つも箱では描かない。Grill の 12 巡目、Issue #927）
  - OS の設定を読まず、いつも重ねて隠す（Flutter 3.47.8 と Avalonia 12.1.4 は読まない。どちらのリポジトリにも `AutoHideScrollBars` の語が無い）（「常にスクロールバーを表示する」は Windows の a11y の設定で、従わないと、それを選んだ利用者にも隠れる棒を出す。zed v1.25.3 は `ShowScrollbar::System` で読む（`crates/ui/src/components/scrollbar.rs` 43〜54・327〜337 行目、`crates/gpui_windows/src/platform.rs` 1652 行目）。同じ Grill）
  - 棒を Tab で止める（キーでのスクロールは箱が持つので、棒で止まると Tab の止まりが増えるだけになる。Avalonia 12.1.4 の `ScrollBar` は既定で `Focusable` が偽（`src/Avalonia.Controls/Primitives/ScrollBar.cs` 101 行目）、Flutter 3.47.8 の `widgets/scrollbar.dart` と zed v1.25.3 の `scrollbar.rs` にもフォーカスを取る所が無い。同じ Grill）
  - 棒に a11y の節を出さない（Flutter 3.47.8 は `semanticsBuilder` を null にし（`packages/flutter/lib/src/widgets/scrollbar.dart` 846 行目）、zed v1.25.3 の `scrollbar.rs` に役の語が無い）（Avalonia 12.1.4 は `ScrollBarAutomationPeer` で ScrollBar の種類を出す（`src/Avalonia.Controls/Automation/Peers/ScrollBarAutomationPeer.cs` 18 行目）。役 ScrollBar は行 AX1 が入れた。同じ Grill）
  - 重ねる場所を箱の別の口 `.ScrollOverlay(Func<Element>)` にする（子と別の並びを、ノードから引く表に持つことになる。印なら費用はノードの 1 ビットで、「末尾へ」ボタンにも使える。問い 1）
  - 新しい知らせを足さず、`ScrollState.Offset` の Signal を知らせとする（入力の種類が分からず、WinUI のようにタッチとマウスで出し分けられない（`dxaml/xcp/dxaml/lib/ScrollViewer_Partial.cpp` 2723〜2728 行目）。問い 2）
  - 棒が `ScrollState` だけを受ける（描く関数で自分の中身を描く部品は layout が範囲を書けず、棒を付けられない。問い 3）
  - 表示（Auto/Visible/Hidden/Disabled）と自動で隠すかの bool を別に持つ（WinUI・Avalonia。組み合わせの意味が重なる。zed の `ShowScrollbar` の 4 つで足りる。問い 4）
  - 常に見せる棒を重ねて場所を取らない（WinUI。「スクロールバーを常に表示する」を選んだ利用者の中身の端を棒が覆う。問い 5）
  - スクロールできる時だけ溝を取る（できる・できないの境で中身の幅が変わり、layout をやり直す。問い 5）
  - 溝の押下で 1 ページを見える大きさの 1 倍にする（Avalonia。キーの PageDown の 0.8 倍とずれる。問い 6）
  - 溝の押下でつまみの中央を押した点へ飛ばす（zed、WinUI の `AnnotatedScrollBar`。Windows の棒の押下は 1 ページずつ動く。問い 6）
  - 矢印を持たず、つまみの最小を 18（Flutter）か 25（zed）にする（Windows の棒は矢印を持ち、最小は 30。問い 7）
  - 繰り返しの間隔も OS のキーの繰り返しにする（行 B1 の RepeatButton の既定のまま。WinUI の棒の矢印は 50 ms。問い 8）
  - 隠れ方の時間を Avalonia（0.5 秒・2 秒）、zed（1 秒）、Flutter（600 ms）の値にする（Windows の棒の値は WinUI の値。問い 9）
  - 隠れた棒を位置の変化だけで出す（zed。マウスを箱に載せても棒が出ず、つかめない。問い 10）
  - 押すと棒がフォーカスを取り、PageUp・PageDown を受ける（Avalonia。棒を押すと文字の欄などのフォーカスが外れる。問い 11）
  - 名前を付けず、役と向きだけにする（Avalonia。読み上げで棒を見分けにくい。問い 12）
  - 目盛り付きの ScrollBar を WinUI の `AnnotatedScrollBar` の形だけ、または zed のエディタの印だけにする（どちらかの使い方が作れない。問い 13）
  - 仮想化した一覧のドラッグで、動かした量を足していく（WinUI の `m_dragValue += offset`。見積もりが変わると、つまみがポインタから離れる。問い 14）
  - 仮想化した一覧のつまみを項目の番号の割合で描く（行の高さが違うと、位置とつまみが合わない。問い 14）
  - Primitives の部品は棒を付けず、テーマの部品だけが付ける（WinUI のテンプレートの形。Primitives だけを使うアプリに a11y の節とドラッグが出ない。問い 15）
  - OS の設定を `ScrollBarSettings` の record にまとめる（今読む値は 1 つで、ほかの設定と同じく bool で足りる。問い 16）

Decision（右から左の棒の側。目盛り付きの ScrollBar の Grill の 2 巡目の問い 17。2026-12-13 にオーナーが推奨の (a) を選んで決定。記録は [Issue #1310 のコメント 7673089905](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7673089905)）:
  `ScrollBars` は棒を作る所のロケールの書字の向きを読み、右から左なら縦の棒を箱の左に置く。横の棒は下のままで、2 本の角は左下になる（設計書 §13.1「右から左の棒の側」）。
Reason:
  Flutter 3.47.8 は、縦の棒を書字の向きで左右に置く（`widgets/scrollbar.dart` 492〜498 行目の `_resolvedOrientation`）。右から左の画面では、行の始まりが右にあり、棒が右にあると始まりの文字と重なる。
Rejected:
  - 今のまま、向きに関わらず縦の棒を右に置き、反転は行 P03b に任せる（行 P03b まで、右から左の画面で棒が行の始まりの側に残る。問い 17）

Decision（右から左の溝の側。実装の 5 つ目の PR の問い 18。2026-12-13 にオーナーが推奨の (a) を選んで決定。記録は [Issue #1310 のコメント 7673511035](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7673511035)）:
  常に見える縦の棒の溝（`ScrollbarWidth`）も棒と同じ側に取る。Core の `LayoutStyle` の内部の印 `ScrollbarGutterAtStart` を `ScrollBars` が書字の向きから書き、Flex・Block・Grid の layout、スクロールの範囲、フォーカスを見せる位置、仮想化した一覧の重ねる子が読む（設計書 §13.1「右から左の棒の側」、§3.4.1「スクロールバーの幅」）。
Reason:
  Taffy 0.15.1 は、右から左の箱では溝を左に取る（`src/compute/block.rs` 505〜507 行目、`src/compute/flexbox.rs` 530〜531 行目、`src/compute/grid/mod.rs` 676 行目）。棒だけを左に移すと、常に見える棒が中身を覆う。
Rejected:
  - 溝は行 P03b まで右に残す（右から左の画面で、左の棒と右の空いた溝が並び、左の棒が中身を覆う。問い 18 の (b)）
  - 右から左では、常に見える棒も中身に重ねる（常に見える棒は中身を覆わないという問い 5 の決まりを、右から左でだけ破る。問い 18 の (c)）

Decision（実装の 5 つ目の PR の問い 1〜3、既にある部品に棒を付けること。2026-12-13 にオーナーが 3 問とも推奨の (a) を選んで決定。記録は [Issue #1310 のコメント 7672277094](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7672277094)）:
  部品の options は `ScrollBarOptions? ScrollBars` を持つ。軸が `Scroll` の箱を持つ Primitive は、ダイアログの本文と列の表示の横の軸を含め、どれも棒を付ける。複数行の TextField は縦の軸を `Scroll` にして棒を付ける。
Reason:
  XylemUI の棒の見た目は `ScrollBarOptions` の関数で渡すので、見せ方だけを受ける口では Fluent もほかのテーマも見た目を付けられない。Flutter 3.47.8 はデスクトップでスクロールする箱すべてに棒を付け（`widgets/scroll_configuration.dart` 160〜168 行目）、棒が無いとホイールの無いポインタでは本文の下に届かない。複数行の欄は、Avalonia 12.1.4 の TextBox と Flutter の複数行の欄と同じく、ホイールでも動くべきである。
Rejected:
  - 部品の options に `ScrollBarVisibility` だけを足し、見た目は Theme.Fluent が internal の口で入れる（Fluent 以外のテーマとアプリが見た目を付けられない。問い 1）
  - 棒を付ける部品を問い 15 の一覧に限る（ダイアログの本文と列の表示の横の軸に棒が無く、ホイールの無いポインタで届かない。WinUI の ContentDialog は本文の棒を Disabled にする、`controls/dev/CommonStyles/ContentDialog_themeresources.xaml` 232 行目。問い 2）
  - 複数行の TextField の縦の軸を `Hidden` のままにし、`ScrollBars` が `Hidden` の軸にも棒を付ける（棒では動くがホイールでは動かない。WinUI の TextBox は既定で棒を隠す、`controls/dev/CommonStyles/TextBox_themeresources.xaml` 189〜190 行目。問い 3）

Decision（目盛り付きの ScrollBar の Grill の 1〜3 巡目。2026-12-13 にオーナーがどの問いも推奨の案を選んで決定。記録は [Issue #1310 のコメント 7672947851](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7672947851)（1 巡目）、[コメント 7673089905](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7673089905)（2 巡目）、[コメント 7673511035](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7673511035)（3 巡目））:
  目盛り付きの ScrollBar は、既定で常に見え、いつも広がった形で、つまみは見える大きさに比例する。溝を押すとつまみの上端がポインタに来る位置へ飛び、離すまでドラッグを続ける。ラベルは WinUI の重なりの規則で layout の時に隠し、印は種類ごとの見た目で 1 つのノードにまとめて描く。詳しいラベルは Slider の値の吹き出しと同じ一時のポップアップで、すぐ出してポインタに付ける。矢印は見える大きさの 1/8 で、位置を書く前にアプリが取り消せる。Theme.Fluent は WinUI の `AnnotatedScrollBar` の値（Accent のつまみ、ツールチップの寸法、影の色）を写す（設計書 §13.1「スクロールの組」の「目盛り付きの ScrollBar の形」と、それに続く 3 つの項）。
Reason:
  目盛り付きの棒は、長い中身の目次として使う。見えている割合と、押せば行ける所が分かる形を、WinUI `3f2cbed9` の `controls/dev/AnnotatedScrollBar/`、zed v1.25.3 のエディタの棒、Flutter 3.47.8 の棒から選んだ。キー・a11y・矢印の動き・`Scrolled` は、普通の棒（PR #1329）とそろえた。上流の行は設計書の各項に書いた。
Rejected（理由は作者の整理。3 巡の記録にあるのは退けた案と上流の行で、理由は無い）:
  - 普通の棒と同じく、既定で自動で隠す（ラベルと印は目次として見えていてこそ役に立つ。1 巡目の問い 1）
  - WinUI のまま、見せ方を選べなくする（WinUI の `AnnotatedScrollBar` には隠れる状態が無い（`AnnotatedScrollBar.xaml` 22〜104 行目）。アプリが隠したい時に隠せない。1 巡目の問い 1）
  - つまみを WinUI の 30 × 3 の位置の印にする（`AnnotatedScrollBar_themeresources.xaml` 35〜36 行目。見えている割合が分からない。1 巡目の問い 2）
  - 溝の押下で 1 ページずつ動く（普通の棒の形。目次の位置へ一度で行けない。1 巡目の問い 3）
  - 押すと飛び、Shift でページずつ動く（GTK 4.18.6 の `gtk/gtkrange.c` 1962〜2008 行目は既定で飛び、Shift でページ。Windows の棒にこの切り替えは無い。1 巡目の問い 3）
  - 重なったラベルのうち、先のラベルを残す（一番下のラベルが隠れ、中身の終わりの目印が無くなる。WinUI は一番下と最初を残す、`AnnotatedScrollBar.cpp` 395〜454 行目。1 巡目の問い 4）
  - アプリがラベルの優先度を渡す（WinUI の規則で足り、公開の型が増える。1 巡目の問い 4）
  - 印ごとに要素を作る A6 の署名のまま（印 1 万個でノードが 1 万個になる。zed は 1 つの要素の中で矩形として描く、`editor/src/element.rs` 10556〜10620 行目。1 巡目の問い 5）
  - 詳しいラベルを行 P02d2 の Tooltip で出す（400 ms 待ってから出し、どの押下でも隠れるので、ドラッグの間に出ない。1 巡目の問い 6）
  - ラベルを a11y の木の子の節にする、または棒がフォーカスを取り矢印のキーでラベルの間を動く（普通の棒と違う形になる。WinUI もラベルを木から外し、Tab で止まらない、`AnnotatedScrollBar.xaml` 5・15 行目。1 巡目の問い 7）
  - 矢印の量を普通の棒と同じ 50 画素にする（長い中身では動きが小さすぎる。WinUI は見える大きさの 1/8、`AnnotatedScrollBar.h` 206 行目。1 巡目の問い 8）
  - 動かす前の知らせを持たない（WinUI の `Scrolling` の事象（`AnnotatedScrollBar.idl` 24〜29・56 行目）にあたる、アプリが移動を止める口が無くなる。1 巡目の問い 9）
  - 縦のラベルの列をいつも溝の左に置く、またはアプリが辺を選ぶ（右から左の向きで列が中身の外に出る。辺を選ぶ口は使い道に比べて増える型が多い。2 巡目の問い 1）
  - 横の棒のラベルを溝の下に置く、または横の棒では印だけにする（下に置くと中身から離れる。印だけでは縦と横で使える形が違う。2 巡目の問い 2）
  - 位置の換算を WinUI の式（`AnnotatedScrollBar.cpp` 471 行目）か、つまみと同じ式にする（中身全体の割合でないと、印とラベルが中身の中の場所と合わない。zed は中身全体の割合、`editor/src/element.rs` 10589 行目。2 巡目の問い 3）
  - 飛んだ時につまみの中心をポインタに合わせる（zed の `editor/src/element.rs` 6279〜6299 行目、GTK。ラベルの上端を位置に合わせるので、つまみの上端を合わせると押したラベルの所から見える。WinUI は上端、`AnnotatedScrollBar.cpp` 752 行目。2 巡目の問い 4）
  - 押せる範囲を溝だけにする（ラベルを押してもその位置へ行けない。WinUI はラベルの列を含む格子で受ける、`AnnotatedScrollBar.xaml` 40〜46 行目。2 巡目の問い 5）
  - ホバーの影を出さない、または WinUI の 30 × 3 の線にする（出さないと押す前に行き先が分からない。線ではつまみの長さと合わない。2 巡目の問い 6）
  - 印を列なしで全幅に描く、または列を 3 つに固定する（全幅では種類が重なって見分けられない。3 つに固定すると種類の数に合わせられない。2 巡目の問い 7）
  - 詳しいラベルを中身の側に出す（ポインタの横に出ると、ラベルの列と重なる。WinUI はポインタの上、`AnnotatedScrollBar.xaml` 46〜50 行目。2 巡目の問い 8）
  - 矢印を WinUI の慣性で動かす（`AnnotatedScrollBar.cpp` 944〜955 行目。普通の棒と §3.4 のキーのスクロールはすぐ動く。2 巡目の問い 9）
  - 取り消しの知らせの種類を `ScrollSource` に足す、または位置だけを渡す（`ScrollSource` は書いた後の知らせで、書く前に尋ねる口と意味が違う。位置だけではドラッグと押下を分けられない。2 巡目の問い 10）
  - Fluent のつまみの形も色も普通の棒のままにする（Accent でないと、普通の棒と見分けられない。WinUI の `AnnotatedScrollBar` は Accent、`AnnotatedScrollBar_themeresources.xaml` 11 行目。2 巡目の問い 11）
  - Fluent のラベルの字を `caption1`（12）にする（WinUI のラベルは `BodyTextBlockStyle`、`AnnotatedScrollBar.xaml` 14 行目。2 巡目の問い 12）
  - Fluent の詳しいラベルを最大の幅 240・字 12 にする（WinUI は最大の幅 360・最小の高さ 40、`AnnotatedScrollBar_themeresources.xaml` 38〜39 行目。2 巡目の問い 13）
  - Fluent の矢印を広がった時だけ見せる（目盛り付きの棒はいつも広がった形なので、広がる時が無い。2 巡目の問い 14）
  - 測ることをオーナーが別に決める（2 巡目の問い 16）
  - 影のハイコントラストの見た目を GrayText の縁にする（WinUI は Window の色で、ハイコントラストでは影を見せない、`controls/dev/CommonStyles/Common_themeresources_any.xaml` 468 行目。3 巡目の問い 1）
  - タッチでも影を出す（WinUI の形、`AnnotatedScrollBar.cpp` 637〜661 行目。タッチでは押した時に出て、押している間は消すので、出る時が無い。3 巡目の問い 2）
  - Fluent の印の列の間に 1 画素空ける、またはハイコントラストで種類ごとに OS の色を使う（溝が細く、隙間の分だけ印が細くなる。ハイコントラストの OS の色は種類を表す色でない。3 巡目の問い 3）
  - ラベルと溝の隔たりを 0 にする、または横のラベルを中心で合わせる（隔たりが無いとラベルが溝に付く。中心で合わせると縦のラベルの上端を合わせる形とずれる。3 巡目の問い 4）
  - 取り消した時に押下を終え、ホバーの見た目に戻す（WinUI は取り消しても押した状態とキャプチャを保つ、`AnnotatedScrollBar.cpp` 750〜765 行目。3 巡目の問い 5）
  - golden を状態ごとに約 15 枚にする（PR #1374 はテーマごとに 1 枚にまとめた。3 巡目の問い 6）
  - 普通の棒と同じく細い形と広がった形を持つ（WinUI の `AnnotatedScrollBar` に状態が無い、`AnnotatedScrollBar.xaml` 22〜104 行目。3 巡目の問い 7）
  - 使えない時にラベルも薄くする（WinUI はラベルの色を変えない、`AnnotatedScrollBar.cpp` 151〜171 行目。3 巡目の問い 8）
  - Fluent の入口で印の色を生の色だけにする、または Primitives に詳しいラベルの枠の口 `DetailFrame` を足す（生の色だけではテーマの明・暗・ハイコントラストに合わない。枠はテーマの見た目で、Primitives の口は要らない。3 巡目の問い 9）
  - 仮想化した一覧の位置を Core が行の番号から返す口を足す、または今のまま中身の座標だけを受ける（Core の公開の口が増える。中身の座標だけでは、測っていない行の位置をアプリが知らない。3 巡目の問い 10）
  - 目盛り付きの棒の文言（種類の名前）を足す（普通の棒の「垂直」「水平」で足りる。3 巡目の問い 11）

Decision（設計の PR #1378 の問い 1〜5、目盛り付きの ScrollBar の Grill に無かった細部。2026-12-13 にオーナーが 5 問とも推奨の (a) を選んで決定。記録は [PR #1378 のコメント 7673785515](https://github.com/YUKIKEDA/XylemUI/pull/1378#issuecomment-7673785515)）:
  印の種類ごとの見た目は `ScrollMarkLook`（色、軸に交わる向きの始まりと長さ、軸の向きの最小の長さ）で、テーマが返す。軸の向きの最大の長さ `MaxLength`（既定 `float.PositiveInfinity`）は作者の提案（オーナー未確認）で、この決定に含まない。ホバーの影の見た目は `AnnotatedScrollBarOptions.Ghost` で受ける。横の棒の詳しいラベルは、ポインタに中心を合わせて溝の上に出し、溝とラベルの列を合わせた範囲から出ると隠す（押している間とドラッグの間は出したまま。この範囲は下の 2026-12-18 の Decision で決めた）。仮想化した一覧の多重定義では、詳しいラベルに行の番号（小数）を、`Scrolling` に中身の位置を渡す。Fluent の入口の `marks` は `IReadOnlyList<FluentScrollMark>` で、列の数は `Column` の最大 + 1 である（設計書 §13.1「目盛り付きの ScrollBar の形」の 7・8・9・14 と「Theme.Fluent の見た目」の 1）。
Reason:
  列の幅と縁の決め方（Fluent の「溝の幅 − 1 を列の数で割る」）をテーマに残せ、Primitives は矩形を描くだけで済む。§13.1 は、部品が画面に出す部分ごとに見た目の口を持つと決めている。横の棒の詳しいラベルは、WinUI の縦の棒の形（`controls/dev/AnnotatedScrollBar/AnnotatedScrollBar.cpp` 711〜741 行目）を横に広げた。3 巡目の問い 9 の 4 つの引数のまま、列の数が決まる。
Rejected（理由は作者の整理。記録 7673785515 にあるのは退けた案だけで、理由は無い）:
  - 列の番号と列の数を Primitives が持ち、列の幅を Primitives が計算する（列の幅と縁の決め方がテーマごとに変えられない。PR #1378 の問い 1）
  - ホバーの影を `Thumb` の関数で作る（影とつまみは出る時と所が違い、1 つの関数では見た目の口が部分ごとに分かれない。PR #1378 の問い 2）
  - 横の棒の詳しいラベルの横の位置を溝に中心で合わせる（横の棒ではポインタが溝に沿って動くので、ラベルがポインタから離れる。PR #1378 の問い 3）
  - 仮想化した一覧の多重定義で、詳しいラベルにも中身の位置を渡す（印とラベルは行の番号で受けるので、アプリが位置を行に直す手間が残り、測っていない行の位置は見積もりでずれる。PR #1378 の問い 4）
  - Fluent の入口の `marks` を `Func<int, FluentScrollMark>` にし、列の数を別の引数で渡す（3 巡目の問い 9 の 4 つの引数から外れ、関数からは列の最大が分からない。PR #1378 の問い 5）

Decision（行 B10 の実装の 7 つ目の PR の問い 1〜5、目盛り付きの ScrollBar の Fluent の見た目の細部。2026-12-19 にオーナーが 5 問とも推奨の (a) を選んで決定。記録は [Issue #1310 のコメント 7857658424](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7857658424)）:
  矢印の片は軸の向きに 16、交わる向きは溝の太さ（12）で、普通の Fluent の棒の片と同じく溝の色で塗って端を丸め、押すと字形を 0.875 倍にする。詳しいラベルの字は `body1Strong`（14、semibold）。印の名前付きの色は Fluent v9 の Badge の ghost の文字の色で、Neutral は `colorNeutralForeground1`。つまみの Accent は `colorCompoundBrandBackground`（設計書 §13.1「目盛り付きの ScrollBar の Theme.Fluent の見た目」の 2・3・5・7）。
Reason:
  WinUI `3f2cbed9` の矢印の最小 16 × 16（`controls/dev/AnnotatedScrollBar/AnnotatedScrollBar_themeresources.xaml` 43〜44 行目）は、44 以上ある格子に置く RepeatButton の大きさで、XylemUI の片は Primitives が棒の太さにする溝の列にある。片の描き方は、3 巡目の問い 7 の「いつも広がった形」を普通の Fluent の棒の広がった形として読む。詳しいラベルの字は WinUI の `BaseTextBlockStyle`（`AnnotatedScrollBar.xaml` 63 行目、`controls/dev/CommonStyles/TextBlock_themeresources.xaml` 10〜13 行目）である。Badge の ghost の文字の色は、中立の地の上で読める色の組である（fluentui `f9720c35` の `react-badge/library/src/components/Badge/useBadgeStyles.styles.ts` 148〜172 行目）。`colorCompoundBrandBackground` は Fluent v9 の Slider と Switch がブランドの色の塗りに使うトークンで、ハイコントラストでは WinUI と同じ Highlight になる（`useSliderStyles.styles.ts` 74〜75 行目、`useSwitchStyles.styles.ts` 160 行目）。
Rejected（理由は作者の整理。記録にあるのは退けた案だけで、理由は無い）:
  - 片を 16 × 16 にし、Primitives のセルを溝より 4 広げてラベルの側へはみ出させる（矢印が溝の列から外れ、普通の Fluent の棒の広がった形とそろわない。問い 1 の (b)）
  - この棒だけ `Thickness` を 16 にする（広がったつまみの見える太さが 10 になり、2 巡目の問い 11 の 6 から外れる。問い 1 の (c)）
  - 片の地を WinUI のとおり透明にし、押しても縮まない（溝の両端が四角く残り、普通の Fluent の棒の広がった形とそろわない。`_themeresources.xaml` 5 行目、72〜78 行目。問い 2 の (b)）
  - 詳しいラベルの字を 12 の semibold（`caption1Strong`）にする（WinUI の字は 14 で、2 巡目の問い 13 で退けた案 (b) も字 12 だった。問い 3 の (b)）
  - 印の名前付きの色を Badge の filled の地の色にする（`useBadgeStyles.styles.ts` 111〜141 行目。Informative の `colorNeutralBackground5` は明で #EBEBEB で、明るい溝 #F9F9F9 との WCAG の対比は 1.13 しかない。問い 4 の (b)）
  - 暗のつまみに、WinUI の AccentLight2 に近いブランドの段を内部の色として選ぶ（その段を使う意味のトークンが Fluent v9 に無い。問い 5 の (b)）

Decision（目盛り付きの ScrollBar の 2 つの細部。2026-12-18 にオーナーがどちらも推奨の (a) を選んで決定。記録は [PR #1378 のコメント 7842416354](https://github.com/YUKIKEDA/XylemUI/pull/1378#issuecomment-7842416354) と [PR #1379 のコメント 7842415540](https://github.com/YUKIKEDA/XylemUI/pull/1379#issuecomment-7842415540)）:
  詳しいラベルと影は、溝とラベルの列を合わせた範囲に入ると出し、その範囲から出ると隠す。ラベルの列はラベルが無くても作るので、範囲はラベルの有無で変わらない（PR #1379 の問い 1、[PR #1379 のコメント 7674977574](https://github.com/YUKIKEDA/XylemUI/pull/1379#issuecomment-7674977574)）。隠すラベルは、溝の長さの範囲からのはみ出しを先に見て、はみ出すラベルは最後のラベルでも隠す。「最後のラベルを残す」は重なった時だけの規則である（設計書 §13.1「目盛り付きの ScrollBar の形」の 6・7・9）。
Reason:
  WinUI `3f2cbed9` は、溝とラベルの列を 1 つの格子 `PART_VerticalGrid`（`controls/dev/AnnotatedScrollBar/AnnotatedScrollBar.xaml` 40 行目）に置き、その格子の入る・動く・出るで影と詳しいラベルを出し入れする（`AnnotatedScrollBar.cpp` 660・702・711 行目）。押せる範囲（2 巡目の問い 5）とも同じ範囲になる。ラベルを隠す順も、WinUI ははみ出しを先に見る（`AnnotatedScrollBar.cpp` 422〜446 行目）。
Rejected（理由は作者の整理。2 つの記録にあるのは退けた案だけで、理由は無い）:
  - 詳しいラベルと影を溝に入った時だけ出し、溝から出たら隠す（1 巡目の問い 6 の文言のまま。ラベルを押すとその位置へ飛ぶのに、ラベルの上では行き先の影と詳しいラベルが出ない。WinUI の範囲とも違う。PR #1378 のオーナーの判断）
  - はみ出す最後のラベルを溝の中へずらして残す（ずらしたラベルは、そのラベルの位置を指さなくなる。WinUI ははみ出すラベルを最後でも隠す。PR #1379 の O1 のオーナーの判断）

Decision（実装の 4 つ目の PR の問い 1〜5、Theme.Fluent の棒の見た目。2026-12-13 にオーナーが 5 問とも推奨の (a) を選んで決定。記録は [Issue #1310 のコメント 7669714737](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7669714737)）:
  `Fluent.ScrollBarOptions(visibility, style)` が溝・つまみ・矢印を埋めた `ScrollBarOptions` を返す。つまみは WinUI の `ControlStrongFillColorDefault`、溝は in-app Acrylic の FallbackColor、つまみの太さは縁を引いた見える太さ（細い時 2 画素、広がった時 6 画素）、矢印は同梱の Fluent System Icons の Caret の Filled 16 を 16 画素で描き、WinUI の Segoe の矢印を 8 で描いた大きさにする（設計書 §13.1「スクロールの組」の「Theme.Fluent の見た目」。決定、[Issue #1795 のコメント 8302975721](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8302975721)）。
Reason:
  fluentui `1f59fc2` の Fluent v9 には ScrollBar の部品も棒の token も無い。Windows のアプリの棒に合わせるため、WinUI `3f2cbed9` の `ScrollBar_themeresources.xaml` の値を写した。入口を Primitives の 2 つのままにすると、Fluent の部品が自分の箱に棒を付ける時も同じ口を使える。
Rejected:
  - `Fluent.ScrollBars` と `Fluent.ScrollBar` の 2 つの入口を足す（Primitives の入口と同じことをする口が 2 つ増える。問い 1）
  - FluentRoot が Context で棒の既定の見た目を配る（Primitives に、テーマの既定を受ける新しい口が要る。問い 1）
  - つまみを Fluent v9 の `colorNeutralStrokeAccessible` で塗る（不透明で、Windows の棒より濃い。問い 2）
  - 広がった時の溝を Fluent v9 の `colorNeutralBackground1` で塗る（WinUI の溝の色と違う。問い 3）
  - 広がった時も溝を塗らない（WinUI は広がった時に溝を塗る。問い 3）
  - つまみを XAML の幅のまま 8 と 12 で塗る（WinUI は透明な縁 6 を引くので、見える太さは 2 と 6 である。問い 4）
  - 矢印を Segoe Fluent Icons で描き、無い OS では Fluent System Icons にする（OS によって形が変わる。問い 5）
  - 矢印をパスで描く（同梱のアイコンの字形で足りる。問い 5）
  - 測ることの 2 の超過（+5.3 µs、6.6 %）を消すため、矢印を角を丸めた三角の図形で描く（問い 5 の決定と、矢印を字形で描く WinUI の `ScrollBar_themeresources.xaml` 186・258 行目から外れる。問い 6。2026-12-13 にオーナーが (a) の「字形のまま、超過は説明した値とし、行 R12 に分ける」に決定、[Issue #1310 のコメント 7671918619](https://github.com/YUKIKEDA/XylemUI/issues/1310#issuecomment-7671918619)）
  - 字形を 1 度だけ並べ、毎フレームは `DrawingContext.GlyphRun` で描く形に `GlyphText` を変える（減るのは約 1 µs の見込みで 5 % を下回るか分からず、チェックボックスと評価の golden がずれるおそれがある。同じ決定）

Decision（行 R14、つまみの長さを描く段の値にする。2026-12-19 にオーナーが問い 1・2 とも推奨の案を選んで決定。記録は [Issue #1419 のコメント 7860085322](https://github.com/YUKIKEDA/XylemUI/issues/1419#issuecomment-7860085322)）:
  つまみの長さは layout で決めない。Core に internal の口 `UiTree.SetDrawnSize` を足し、ノードの描く大きさを置く。描く段・ヒットテスト・a11y の矩形がそれを使い、書き込みは描画とヒットテストの印だけを付ける（問い 1 の (a)）。つまみの子は layout の長さで並ぶ。棒は、範囲が変わった時と溝の長さが変わった時にだけ長さを計算して書く（問い 2 の (i)）（設計書 §13.1「スクロールの組」の「つまみは変形で動かす」、§5.0「描く大きさ」）
Reason:
  範囲が変わる歩で `SetStyle` がつまみの割合を書き直し、layout の pass が走っていた。行 B4 の `columnview` の場面では、残りの段が約 2 µs 長い（NativeAOT、`SizeLikeThumb` を空にした版と交互に 3 回ずつ。Issue #1419）。Flutter 3.47.8 は、範囲が変わると描き直すだけで、`paint` の中でつまみの長さを決める（`packages/flutter/lib/src/widgets/scrollbar.dart` 523〜540・653・669 行目、`_setThumbExtent` は 430〜468 行目）。押下の判定もその矩形で行う（790〜818 行目）。WinUI `3f2cbed9`（`dxaml/xcp/dxaml/lib/ScrollBar_Partial.cpp` 1496・1520 行目）と Avalonia 12.1.4（`src/Avalonia.Controls/Primitives/Track.cs` 212〜227・369〜389 行目）は layout で決める。(a) は (b) と同じく layout の pass を 0 回にし、テーマとアプリがつまみを要素で渡す形と、その疑似状態を保つ
Rejected:
  - Flutter の形で、棒が自分の描く関数でつまみを描き、`ScrollBarOptions.Thumb` を描く関数の型にする（公開の API が変わり、テーマはつまみを要素と疑似状態で作れない。§13.1 の headless な部品の契約から外れる。問い 1 の (b)）
  - スタイルの書き込みを残し、つまみの部分木だけを lay out する（受け入れの「範囲が変わるフレームで棒の layout の pass が走らない」を満たさない。問い 1 の (c)）
  - 描くたびに長さを計算する（Flutter の形。位置だけが動くフレームでも計算し、Core の描く段から部品を呼ぶ口が要る。問い 2 の (ii)）

Decision（行 R14 の細部。2026-12-19 にオーナーが (f)・(g) とも推奨のとおりに決定。記録は [PR #1421 のコメント 7861890404](https://github.com/YUKIKEDA/XylemUI/pull/1421#issuecomment-7861890404)）:
  描く大きさを置いたノードでは、ノード自身の箱を読む所がすべて描く箱を読む。影・背景と枠線・描く関数に渡す箱・変換の中心・ノードの中身の切り抜き・抜く切り抜き・ヒット領域・a11y の節の矩形である（(f)）。`SetDrawnSize` の NaN の軸は layout のままで、両方 NaN で外す（(g)）（設計書 §5.0「描く大きさ」）
Reason:
  比べた 3 つとも、1 つのノードの箱は 1 つである。Flutter 3.47.8 のつまみは 1 つの `_thumbRect` で描き、押下を判定する（`packages/flutter/lib/src/widgets/scrollbar.dart` 619・648・790〜818 行目）。Avalonia 12.1.4 は、合成の大きさ・`ClipToBounds`・変換の原点を `Bounds` から取る（`src/Avalonia.Base/Visual.Composition.cs` 137〜141・164 行目）。NaN を「layout が決める」とするのは、WinUI（`3f2cbed9` `dxaml/xcp/core/core/elements/framework.cpp` 30〜31 行目）と Avalonia（`src/Avalonia.Base/Layout/Layoutable.cs` 79〜86 行目）の Width・Height と同じ慣習で、Flutter の `SizedBox` も軸ごとに null を受ける（`packages/flutter/lib/src/widgets/basic.dart` 2777・2798 行目）
Rejected:
  - 描く箱を読むのを、描く・ヒットテスト・a11y の矩形だけにし、変換の中心と 2 つの切り抜きは layout の箱のままにする（中心で拡大するつまみや角丸で切るつまみが、描く長さと違う箱で崩れる。(f)）
  - 長さの軸だけを渡す口 `SetDrawnLength(axis, length)` と、外す口 `ClearDrawnSize` に分ける。両方の軸を必ず渡し、外すのは別の口にする（後者は、横の太さが layout で変わるたびに棒が書き直す。どちらも軸ごとの「置かない」を表す慣習から外れる。(g)）

## Pinned の後に Absolute を書いた時（Issue #1574）

Decision（2026-12-23 にオーナーが推奨の「後に書いた方だけ」を選んで決定。記録は [PR #1591 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1591#issuecomment-7959378142)）:
  `.Pinned()` と `.Absolute()` は、後に呼んだ方だけが効く。`.Absolute()` は、`.Pinned()` が付けた印を外す（設計書 §2.13 の API のコメント、§13.1「スクロールの組」）。

Reason:
  CSS では、2 つは同じ `position` の値（`sticky` と `absolute`）なので、後に書いた方だけが効く。PR #1591 の前は、`.Pinned()` の後に `.Absolute()` を呼んでも印が残り、子はスクロールしても動かなかった。

Rejected:
  - 両方を効かせる（印を残したまま、`.Absolute()` の辺で置く）。PR #1591 の前の振る舞いで、`.Absolute()` を後に書いても、スクロールで動かない子のままになる
  - 例外にする（印のある要素への `.Absolute()` を誤りとして投げる）

## 表の列の幅をキーボードで変える（行 B4 の実装の 7）

Decision（実装の 7 つ目の問い 10・12。2026-12-19 にオーナーが推奨の案を選んで決定。https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7861582584 と https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7861616183 ）:
  表の見出しは、列のメニューの「列の幅を変更」のモードに加えて、Alt+左右で列の幅を `KeyboardStep` ずつ変える。Alt+Shift+左右と、モードの中の Shift+左右は `KeyboardStep` の 4 倍で変える（設計書 §13.1「表」）。

Reason:
  2 巡目の 6 を決めた時、設計書は「比べた 4 つはどれもキーボードで幅を変えられない」と書いた。WinUI の TableView（microsoft-ui-xaml `3f2cbed9`）は、見出しの Alt+左右で幅を変える（`TableView_Keyboard.cpp` 224・257 行目）ので、この文は誤りだった。メニューだけでは、幅を 1 歩変えるのにメニューを開いて項目を選び、モードに入る手間が要る。WinUI の 4 倍の歩幅は `ResizeGripper.cpp` 20 行目の定数である。

Rejected:
  - 列のメニューのモードだけで幅を変える（2 巡目の 6 の形。上流の WinUI にある近道を持たない。問い 10）
  - Shift の版を置かない（広い列を変えるのに、同じキーを何度も押すことになる。WinUI は 4 倍の版を持つ。問い 12）

## 表の行の名前（Issue #1460）

Decision（2026-12-20 にオーナーが推奨の「WinUI 式」と「訳文に足す、ja は「、」」を選んで決定。記録は [Issue #1460 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1460#issuecomment-7880767708)）:
  表の行は、行に与えた名前（アプリの名前、labelled-by、部品の名前）があればそれを、無ければ作ったセルの名前を列の順に `PrimitiveStrings.TableCellSeparator`（英語 ", "、日本語「、」）でつなぎ、空のセルを飛ばしたものを名前にする。アプリは `TableOptions.RowName`（項目から行の名前を返す関数。`null` か空ならセルをつなぐ）で行に名前を付けられる。見出しの行は a11y の木に節を持たず、列の見出しは表の直下に並ぶ（設計書 §13.1「Table」の「行の名前」、§4.4.1「行の名前」）。RowName と見出しの行の扱いは、2026-12-20 にオーナーが推奨の「オプションに足す」と「出さない」を選んで決めた（[PR #1475 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1475#issuecomment-7882562190)）。

Reason:
  行にはフォーカスが止まるが、名前の無い役 Row は UIA の名前の無い DataItem になり、NVDA が行を移るたびに名前の無い「データ項目」を読む。WinUI の TableView（microsoft-ui-xaml `3f2cbed9` の `controls/dev/TableView/TableViewRowAutomationPeer.cpp` 492〜573 行目）も、行にフォーカスを置き、明示の名前を優先し、無ければ見える列のセルの文字をつなぐ。

Rejected:
  - 行に名前を付けない（Fluent v9 の DataGrid は既定でセルにフォーカスを置く。fluentui `1f59fc2` の `react-table/library/src/components/DataGrid/DataGrid.types.ts` 17・27〜31 行目。Flutter 3.47.8 の `packages/flutter/lib/src/rendering/table.dart` 708〜714 行目も行の節に label を付けない。XylemUI の表はセルでなく行にフォーカスを置くので、行を移るたびに名前の無い項目が読まれる）
  - 最初の列のセルの文字だけを名前にする（ほかの列の文字が行を移っても読まれない）
  - 見出しの行を役 Row のまま出す（AccessKit が UIA の名前の無い DataItem にし、NVDA が表に入るたびに名前の無い「データ項目」を読む。WinUI の TableView は見出しの行の peer を持たず、列の見出しの `TableViewColumnHeaderAutomationPeer` だけを持つ）
  - 見出しの行に名前を付ける（列の見出しの名前と同じ文字が、行と列の見出しで 2 回読まれる）
  - 行に名前を付ける公開の口を置かない（設計の「与えた名前が勝つ」を、アプリが使えない。WinUI ではアプリの `AutomationProperties.Name` が勝つ。`TableViewRowAutomationPeer.cpp` 504〜508 行目）
  - 区切りを WinUI の日本語と同じ「,」にする（日本語の文の区切りは「、」で、`calendarDayLabel` の「{day}、{date}」とも合わない）

## 選択の入れ物の必須（Issue #1447）

Decision（2026-12-19 にオーナーが推奨の A を選んで決定。記録は [Issue #1447 のコメント 7867190879](https://github.com/YUKIKEDA/XylemUI/issues/1447#issuecomment-7867190879)）:
  タブの帯（Tabs と Stepper の帯）と、`SelectionRequired` の ListBox は、a11y に `SemanticsStates.Required` を付けない。`Required` は欄の必須（UIA の IsRequiredForForm）だけに使う。UIA の IsSelectionRequired は当面 false になり、それを別の値として持たせる提案を AccessKit に出すことを行 AX2 に加える。部品が選んだ項目を外さない動き（Tabs の選び直し、`SelectionRequired`）は変えない（設計書 §4.4.1 の UIA の試験の項、§13.1 の a11y の表）。

Reason:
  AccessKit の Windows の adapter は、1 つの `is_required` を IsRequiredForForm（`adapters/windows/src/node.rs` 1323 行目）と IsSelectionRequired（同 1418 行目）の両方に出す（AccessKit の main の ce8164b で読んだ）。そのため帯にフォームの必須が付き、NVDA 2026.3.2 は Containers の 3 つの帯を「タブコントロール 必須」と読んだ。AT-SPI でも同じ値は STATE_REQUIRED になる（`adapters/atspi-common/src/node.rs` 323 行目）。Fluent v9 の TabList が付けるのは role と `aria-orientation` だけで（`react-tabs/library/src/components/TabList/useTabList.ts` 127〜128 行目）、この形と同じになる。WinUI の TabView は IsSelectionRequired を true にし（`controls/dev/TabView/TabViewAutomationPeer.cpp` 43〜46 行目）、IsRequiredForForm は既定の false である。AccessKit 0.23.2 では、この組を書けない。上の行 B4 の決定が「必須の設定を持たない」を退けた理由（必須かどうかを IsSelectionRequired に出せない）は、行 AX2 まで a11y では満たせないが、外せない選択の動きのために `SelectionRequired` は残す。

Rejected:
  - Windows で AccessKit の UIA の要素をすべて COM で包み、選択の入れ物の IsRequiredForForm だけを false に書き換える（WinUI と同じ値になるが、ナビゲーションが返す要素も包むので、UIA の呼び出しごとに中継が 1 段増え、包むオブジェクトの割り当ても出る。案 B）
  - AccessKit が 2 つを分けるまで `Required` を付けたままにする（それまで支援技術の利用者が、どのタブの帯でも「必須」と誤って聞く。案 C）

## 選択できる状態（Issue #1473）

Decision（2026-12-20 にオーナーが推奨の「『選べる』状態を足す」を選んで決定。記録は [Issue #1473 のコメント 7881522345](https://github.com/YUKIKEDA/XylemUI/issues/1473#issuecomment-7881522345)）:
  公開の `SemanticsStates.Selectable` を足す。部品が選択のモードから付け、Windows は `Selectable` か `Selected` を持つ節にだけ選択の値を書く（設計書 §4.4.1「選択できる状態」）。

Reason:
  選べない一覧（OverflowList、モードが None の ListBox とツリー）の項目にも選択の値の false が書かれ、NVDA が「選択なし」と読んでいた。WinUI はモードが None なら SelectionItem を出さない（microsoft-ui-xaml `3f2cbed` の `ListViewBase_Partial_Selection.cpp` 599〜607 行目、`SelectorItemAutomationPeer_Partial.cpp` 76〜94 行目）。Fluent v9 も選択のモードがある時だけ `aria-selected` を書く（fluentui `f9720c3` の `react-list/library/src/components/ListItem/useListItem.tsx` 163・262〜265 行目）。

Rejected:
  - 役だけで決める（ListItem には選択の値を書かない）。NavigationView の項目は選べるのに役が ListItem なので選択の値が消え、モードが None のツリーは TreeItem のままなので「選択なし」が残る
  - 役で決める今の形のまま（Avalonia 12 の `ListItemAutomationPeer.cs` 8〜16 行目と同じく、いつも SelectionItem を出す）。選べない項目が「選択なし」と読まれ続ける

## 列のあるツリーの形（行 B4 の実装の 8）

Decision（実装の 8 つ目の問い 1〜5。2026-12-20 にオーナーが推奨の案を選んで決定。記録は PR #1483 のコメント）:
  列のあるツリーの行は、ツリーと同じキーの文脈 `ListBox tree` を使い、根は `Table`、見出しは `TableHeader` の文脈である（問い 1）。開閉の印を置く列は `TableOptions.ExpanderColumn`（`ColumnChoice<TColumnKey>`）で選び、選んでいない時と、どの列も持たないキーの時は最初の列にする（問い 2）。字下げと開閉の印はアプリかテーマが `TableOptions.Expander`（`Func<TreeRowLook<T>, Element>?`）で作る（問い 3）。`TableOptions.TextOf` を渡すと `ArgumentException` にする（問い 4）。行の箱は List の節のまま残し、RowGroup の役は行 AX9 で決める（問い 5。設計書 §13.1「列のあるツリー」）。

Reason:
  Avalonia の TreeDataGrid（`914572f`）は、行のキーをツリーの選択の型で受け（`Selection/TreeDataGridRowSelectionModel.cs` 478〜502 行目）、字下げと開閉の印をテーマのテンプレートで作る（`Themes/Generic.axaml` 224〜247 行目、`Converters/IndentConverter.cs` 15 行目）。Primitives は見た目を持たないので、字下げの幅は見た目の側が決める。`TColumnKey?` は値の型のキーで「選んでいない」を持てないので、`MoveTarget<TKey>` と同じく印つきの値にした。打って探す文字は節から読むので、2 つ目の入り口を黙って捨てない。

Rejected:
  - `TreeTable` という新しいキーの文脈（束ねるキーがツリーと同じになる。問い 1）
  - 列を選ぶ述語 `Func<TableColumn<T, TColumnKey>, bool>`（行ごと、列ごとに呼び出しが要る。問い 2）
  - `Indent` の幅を受けて部品が字下げの箱を作る（見た目の値を Primitives が持つことになる。問い 3）
  - `TableOptions.TextOf` を黙って無視する（渡した関数が使われないことに気づけない。問い 4）
  - 行の箱の役を None にする（箱が a11y の木から外れ、根の行の入れ子と根の数が切れる。試して確かめた。問い 5）

## 一覧とツリーの行のフォーカスの輪の場所（Issue #1800）

Decision（2026-12-23 にオーナーが決定、[Issue #1800 のコメント 7999611479](https://github.com/YUKIKEDA/XylemUI/issues/1800#issuecomment-7999611479)。設計書 §13.1「ListBox と GridView の値」と「ツリーの値」の「フォーカスの輪」）:
  一覧（ListBox）・ツリー・TreeSelect・TreeMultiSelect の行のフォーカスの輪は、行の端から 1 内側に、地の外を囲んで描く。ツリーの輪も、縦を含めて行の端から 1 内側にする（[PR #1813 のコメント 8000977016](https://github.com/YUKIKEDA/XylemUI/pull/1813#issuecomment-8000977016)）。列で階層を見せる一覧も、13a の行を使うので同じになる。表は変えない。

Reason:
  輪を地の内側に描くと、選んでフォーカスのある行で、輪（太さ 2）が地の始まりの棒（幅 3）のうち 2 を覆い、キーボードで動く人に、その行が選んだ行かが見えにくい。WinUI は輪を項目の端から 1 内側に描き（`ListViewItem_themeresources.xaml` 248 行目の `FocusVisualMargin`）、地は 4 の内側（`ListViewBaseItemChrome.cpp` 79 行目）、棒は 4〜7（58 行目）なので、輪は棒を覆わない。

Rejected:
  - 今のまま地の内側に描く（Issue #1095 のコメント 7973535635 の前の形）。棒が 1 しか見えない
  - ツリーの輪を、WinUI の TreeViewItem と同じく行の上下へ 1 はみ出して描く（`TreeViewItem.xaml` 11 行目の `FocusVisualMargin` の `0,-1,0,-1`）。一覧の箱が行の外を切り抜くので、最初と最後の行の輪が欠ける
  - 表も同じ時に変える。表には棒が無く、選択の枠に輪が重なる別の形なので、表のフォーカスの輪の提案と一緒に決める
  - 輪を置く距離を、WinUI の `FocusVisualMargin`（`Thickness`、`microsoft.ui.xaml.coretypes.idl` 2498 行目）と同じく、4 辺をまとめた 1 つの値で持つ。今の使い道は、一覧の行（4 辺とも 1）と列で階層を見せる一覧の行（左 9・右 3・上下 1）で、どちらも上と下が同じなので、`InnerRing` の `Inset` と左右の上書き（`InsetLeft`・`InsetRight`）にした（[オーナーの答え](https://github.com/YUKIKEDA/XylemUI/pull/1813#issuecomment-8298982469)）

## 列で階層を見せる一覧の見た目（行 B4 の実装の 13d）

Decision（2026-12-23 にオーナーが決定、[Issue #1323 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1323#issuecomment-7982251128)。設計書 §13.1「列で階層を見せる一覧の値」）:
  Fluent の見た目は、WinUI で作られた Files アプリの列の表示に合わせる。列の幅は 200、列の右に太さ 1 の線、列の中の左右の余白は 8、子を持つ行の右端に 12 の山形の印。道筋の最後の節の行（今の行）は地と左の短い棒、途中の行は地だけにする。行の高さは Files の列の表示の既定（Small）と同じ 32 にする（[Issue #1095 のコメント 7997835024](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7997835024)）。途中の行のホバーと押下は選んだ行と同じにし、ハイコントラストの途中の行は選んだ行と同じ Highlight の地にする（[Issue #1095 のコメント 7993915009](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)）。ハイコントラストの列の線は WindowText にする（[Issue #1095 のコメント 7998703825](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7998703825)）。高さのほか（地・色・フォーカスの輪）は 13a の一覧の行で、Files に合わせる決定と、13a の問い 1・2 の決定（[Issue #1095 のコメント 7947455628](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7947455628)）に従う。

Reason:
  WinUI にも Fluent v9 にもこの部品は無い。Files は WinUI の `ListViewItem` で列を作るので、行の見た目が 13a とそろう（`ColumnsLayoutPage.xaml` 17〜23 行目、`ColumnLayoutPage.xaml` 196・350〜358 行目）。途中の行の見せ方も Files と同じである（`ColumnLayoutPage.xaml` 150〜152 行目の `PathTracedRowStyle`）。

Rejected:
  - 手本を置かず、今の一覧を並べる（幅は前の提案の 220、線と印の値は提案で決める）。値の出所が無い
  - Qt の `QColumnView`。描き方を OS のスタイルに任せ、Fluent の値を持たない
  - 道筋の行をすべて同じ選んだ見た目にする。公開の API は増えないが、どの行が今の行かが見えない
  - 行の高さを、13a の一覧の行と同じ 40 にする。Files の列の表示の既定は 32 で（`LayoutSizeKindHelper.cs` 145〜162 行目、`LayoutSettingsService.cs` 354 行目）、40 は Files で Large を選んだ時の高さである
  - ハイコントラストの列の線を、表の線と同じ GrayText にする。Files の線のブラシ `DividerStrokeColorDefaultBrush` は、ハイコントラストで WindowText である（WinUI の `Common_themeresources_any.xaml` 483 行目）

## PropertyGrid と設定の行の形（行 B4 の実装の 11）

Decision（実装の 11 番目の PR #1496 の問い 1〜13。2026-12-21 にオーナーがすべて推奨の案を選んで決定。記録は [PR #1496 のコメント 7897228475](https://github.com/YUKIKEDA/XylemUI/pull/1496#issuecomment-7897228475)）:
  PropertyGrid の行はフォーカスを取らず、一覧は Tab の止まりを持たず、Tab は「既定に戻す」ボタンと編集の部品を項目の順にたどる（問い 1）。a11y は List・Group・ListItem（問い 2）。検索は空白で分けた語を、名前・説明・分類の語の先頭と比べる（問い 3）。検索の欄は名前だけを持ち Placeholder を出さない（問い 4）。合う項目が無い時の文は Polite の live の領域（問い 5）。「既定に戻す」ボタンは名前の直後に置き、隠れる時はフォーカスを編集の部品へ移す（問い 6）。編集の部品は行ごとに 1 度だけ作る（問い 7）。`ListSignal` の入口は差し替えを変わった行の数に比例させる（問い 8）。設定の行は `Fluent.SettingsCard` と `Fluent.SettingsExpander`（問い 9）、色は行 B3 の Expander と同じ対応（問い 10）、子の行を開く行の見出しの部品を押しても開かず、見出しのボタンと部品の名前はどちらも題（問い 11）。ボタンの印は実装の 13 番目でテーマが付ける（問い 12）。「既定に戻す」ボタンは項目が `Reset` を持つ間だけ作り、後から持った時に作る（問い 13。設計書 §13.1「PropertyGrid」）。

Reason:
  zed の設定の画面は、行にフォーカスを置かず Tab で次の項目を作ってフォーカスを置く（`settings_ui.rs` 4033〜4118 行目）。Toolkit の SettingsCard も Tab の止まりにならない（`SettingsCard.xaml` 129 行目）。zed は行を名前付きの Group にせず（1421〜1424 行目）、リセットのボタンを名前の後に置く（1430〜1448 行目）。作って隠しておくボタンは、`propertygrid` の場面で `Reset` を持たない項目の 1 行に 4,616 B を足していた（NativeAOT。15,424 B から 10,808 B に減った）（`docs/benchmarks/b4k-property-grid.md`）。

Rejected:
  - 行がフォーカスを取り、矢印で行を動く WinForms の PropertyGrid の形（Tab が編集の部品に届くまでに行を挟む。問い 1）
  - 行を名前付きの Group にする（題が行と部品の 2 度読まれる。問い 2）
  - 部分一致で比べる（打った語が語の途中に合い、絞り込みが効かない。問い 3）
  - 検索の欄に名前と同じ文を Placeholder で出す（Flutter の `material/search.dart` 649 行目の形。読み上げが 2 度になる。問い 4）
  - 合う項目が無い時の文に読み上げの印を付けない（zed の `settings_ui.rs` 3568〜3578 行目の形。打った人に結果が届かない。問い 5）
  - 「既定に戻す」ボタンを編集の部品の後に置く（問い 6）
  - 項目が変わるたびに編集の部品を作り直す（入力の途中のフォーカスと状態が消える。問い 7）
  - `Reset` を持たない項目でもボタンを作って隠しておく（`Reset` を持たない項目の 1 行に 4,616 B。問い 13）

## PropertyGrid の行の見た目（行 B4 の実装の 13f）

Decision（2026-12-23 にオーナーが決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7983177074)。設計書 §13.1「PropertyGrid の値」）:
  PropertyGrid の項目の行は、設定の行（`Fluent.SettingsCard`）と同じ形にする。分類の見出しは、Toolkit の設定の画面の例の節の見出し（BodyStrong、余白 `1,30,0,6`、線は無い）にする（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7991705226)）。見出しはスクロールしても上に残さず、部品が一覧の `StickyGroupHeaders` を切る。「既定に戻す」ボタンは Subtle の形で、ポインタを乗せると薄い地を出す。検索の欄と一覧の間は 12（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7993915009)）。

Reason:
  WinUI にも Fluent v9 にも PropertyGrid は無い。PropertyGrid の機能は zed の設定の画面を手本にしており（設計書 §13.1「PropertyGrid」）、同じテーマの中の設定の行と見た目がそろう。

Rejected:
  - 区切り線のある平らな 2 列の行（WinForms の PropertyGrid の形）。Fluent にも WinUI にも値の出所が無い
  - 分類の見出しを、13a の一覧のグループの見出しにそろえる（設定の画面の見た目から外れる。7991705226）
  - 分類の見出しを、ListBox の既定のとおり上に残す（上の 30 を含めた高さ 56 の帯が、下を流れる行を隠す。Toolkit の例と Windows 11 の設定の画面は残さない。7993915009）
  - 「既定に戻す」ボタンを、ポインタを乗せても地を出さない Transparent の形にする（押せることが見えにくい。7993915009）

## 親の状態に従う子の見た目（行 P02d5）

Decision（1 巡目の問い 1〜11、2 巡目の問い 12・13、PR #1517 の問い 14〜22。2026-12-21 にオーナーがすべて推奨の案を選んで決定。記録は [Issue #1360 のコメント 7905121129](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7905121129)、[7905178312](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7905178312)、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)、[7905362754](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905362754)）:
  親は `.StateGroup(StateGroup)` で印を付け、子は `.GroupHovered(StateGroup, PaintStyle)` など 9 つで「同じ鍵の一番近い祖先がその状態の間」の見た目を持つ。鍵は参照で比べ、Disabled を除く 9 つの状態を 1 つずつ持ち、どの深さでも読み、同じ状態の子自身の見た目のすぐ下に重ねる。描く段で、グループの見た目を持つ子だけが祖先をたどる（引き込み）。印の節は当たりを書く。公開の API である。Fluent のタブの 2 つの件と、Checkbox・Radio・Slider の根のホバーをこの口で写す（設計書 §2.13「親の状態に従う子の見た目」）。

Reason:
  GPUI の `group` と `group_hover`・`group_active`（zed v1.25.3 の `crates/gpui/src/elements/div.rs` 773〜776・852〜861・1570〜1582 行目）と同じ形で、見た目を持つ子だけが費用を払う。XylemUI は見た目を描く段で重ねて解くので、その形のまま入る。CSS（Fluent v9 の react-tabs `useTabStyles.styles.ts` 158〜177 行目）、Avalonia（12.1.4 の `TabItem.xaml` 64・69〜71 行目、`DescendentSelector.cs` 38〜70 行目）、GTK（4.18.6 の `_common.scss` 1486〜1491 行目）も、親のどの状態でも、どの深さの子でも変えられる。

Rejected:
  - 親の状態の見た目が、子の要素と見た目の組を持って書く（WinUI の `TabView.xaml` 315〜334 行目の `Setter Target`。木の付け外しのたびに相手を保つ。問い 1）
  - 親の状態をシグナルで見せ、テーマの Effect が子の見た目を書き直す（Flutter の `button_style_button.dart` 324〜327・396〜402 行目の形。ホバーのたびに反応の流れと Effect が走り、描く段で済む話がフレームの外の仕事になる。問い 1）
  - 文字の名前で名指す（GPUI の `SharedString`、CSS の class。フレームの経路で文字を比べ、部品どうしで名前がぶつかる。問い 2）
  - 名前を持たず、一番近い印の祖先に決める（印を持つ部品が入れ子になると、近い方を取り違える。問い 2）
  - Hovered と Pressed だけを伝える（GPUI の hover・active。Avalonia と GTK の `:selected`・`:checked` で子を変える形を写せない。問い 3）
  - 状態の重ね（Avalonia の `^:selected:pointerover`）を持つ（テーマの Effect が選択に合わせて見た目を差し替えれば足りる。問い 3）
  - 直の親だけを読む（GTK のテーマの `>`。タブのアイコンはタブから 2〜3 段下にある。問い 4）
  - グループの見た目を、子自身の見た目の全部の下か、全部の上に置く（GPUI の `div.rs` 3438〜3456・3515〜3521 行目は同じ状態の自分の見た目のすぐ下。問い 5）
  - 押し出し: グループが子の一覧を持ち、子の `PseudoState` に写しのビットを立てる（9 つの状態が空きの 6 ビットに入らない。子の一覧を付け外しのたびに保つ。問い 6）
  - 描く段の歩みがグループの状態を積む（すべての節で分岐が 1 つ増える。問い 6）
  - 印の節に当たりを書かせない（ハンドラの無い印の節は、子の無い余白でホバーにならない。GPUI の `div.rs` 2578〜2580 行目は group の hitbox を積む。問い 7）
  - internal にし、Primitives の内部の口から使う（GPUI・Avalonia・CSS はアプリが書ける。Issue #907 は Theme.Fluent に Core の内部を見せない。問い 8）
  - タブの描く関数が、アイコンと閉じるボタンの位置に描く（アイコンは字形の節で、閉じるボタンは自分の当たりとホバーを持つ部品である。問い 9）
  - Todo の消すボタンも P02d5 で写し、`PaintStyle` に「見える」の欄を足す（見えない間は当たらない欄が要る。GPUI の `visible_on_hover` と `div.rs` 2535〜2537 行目。行 G1 に残した。問い 10）
  - P02d5 はタブの 2 つだけにし、Checkbox と Slider は G1 が写す（形は 1 つの決定で、G1 に「決める」を残すと同じ口を 2 度決める。問い 10）
  - golden だけで確かめる（深さ、一番近い祖先、順、数は golden で分からない。問い 11）
  - 印を `.Group` と名付ける（a11y の役 `SemanticsRole.Group` と読み違える。問い 12）
  - 状態の公開の enum を足し、1 つのメソッドで受ける（`.WhenGroup(StateGroup, GroupState.Hovered, PaintStyle)`。ほかの状態の口と形がそろわない。問い 12）
  - Checkbox の箱と Slider のつまみの節だけを根に従わせ、描く関数で描く印と進みは自分の部分のホバーのままにする（Fluent では、ラベルの上で印・溝・つまみが一緒に変わる。`useCheckboxStyles.styles.ts` 39〜80 行目、`useSliderStyles.styles.ts` 72〜83 行目。問い 13）
  - CompoundButton の副題とアイコンの色、Switch のつまみの根のホバーを、行 B1 の「Fluent と違う所」に残す（同じ口で写せる。`useCompoundButtonStyles.styles.ts` 21〜35 行目、`useSwitchStyles.styles.ts` 132〜178 行目。問い 19）
  - 付け外しのたびに部分木を歩いて、グループの見た目を持つ子孫を数え直す（グループを使わない木も付け外しで払う。問い 20）
  - `DrawResolved` に入る検査で、`GroupStyles` の参照を null と比べる（`PseudoStyles` の印より読む所が 1 つ多い。問い 21）
  - Subtle のアイコンの色を CompoundButton だけに写す（上流では Button の規則で、Subtle の Button も CompoundButton も同じ色になる。`useButtonStyles.styles.ts` 205〜206・220〜221 行目。問い 22）

## 行の揃え方（Issue #1527）

Decision（2026-12-21 にオーナーが推奨の「Core に行の揃え方を足す」を選んで決定。記録は Issue #1527）:
  Core の文字の葉に、行の揃え方（Start・Center・End）を足す。右から左の時は Start と End が入れ替わる。形は設計書 §4.12。

Reason:
  行 B6 の空の状態と結果の画面の題と説明は、中央揃えで折り返す（PR #1525 の問い 7）。今の Core と Text には、行を揃える型が無い。libadwaita 1.7.0 の `AdwStatusPage` も、題と説明を `justify center` にする（`src/adw-status-page.ui` 42・57 行目）。

Rejected:
  - 文字の箱を中央に置くだけにする（折り返した 2 行目から始まりに寄り、半分だけの形になる）
  - 行 B6 の問い 7 を始まり揃えに変える（どの上流とも違う）

Decision（設計の PR #1530 の問い 1〜10。2026-12-21 にオーナーがセッションで、すべて推奨の案を選んで決定。[記録](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)）:
  §4.12 の値・向き・基準の幅・行末の空白・箱より広い行・公開の口・印・`TextLayout`・TextField の形。

Rejected:
  - 左右で決まる値（Left・Right）も持つ（部品が Left を書くと、右から左の画面で反転しない。WinUI と Fluent v9 も持たない。問い 1）
  - 語の間（空白）だけを広げる Justify を今入れる（空白の無い日本語の行で両端が揃わない。行 T19 で決めた。上流がこの形だとしたのは誤りで、下の「両端揃え」で直した。問い 2）
  - Justify を入れない（Intentionally out of scope。比べた上流のすべてが持つ。問い 2）
  - 葉の向きを書く口（`.TextDirection`）を今足す（行 P03b のノードの向きと口が 2 つになる。問い 3）
  - 中身の最初の強い文字で向きを決める（BiDi の段落の向きの決め方 UAX #9 の P2・P3 がまだ無い。問い 3。行 P03a で、並びの向きはこの形に変えた。寄せる向きは変えていない。下の「右から左の文字」）
  - 折り返しの幅（`LineBreakCache` の鍵）の中で揃える（伸ばした箱で 1 行の文字が中央に来ない。問い 4）
  - 右に寄せる時だけ行末の空白を揃える幅に入れる（空白で終わる行の文字が、ほかの行より内側に寄る。問い 5）
  - 箱より広い行をいつも左の辺に置く（右から左で、始まりが右の辺の外に出る。問い 6）
  - 箱より広い行も揃え方のとおりに置く（始まりも終わりも切れることがある。問い 6）
  - 文字の葉だけに効く口にする（容器に書いても下の葉が受け継がない。問い 7）
  - 名前を Flutter の `TextAlign` にする（Avalonia・WinUI・`PersonaTextAlignment` と名前がそろわない。問い 7）
  - 描画の印だけを付ける（インラインオブジェクトを描画の段で置き直す口が要る。問い 8）
  - `TextLayout` の基準を `LayoutText` に渡した最大の幅にする（返す箱の幅と揃える幅が違う。問い 9）
  - `TextLayout` に揃え方を付けない（描く関数の文字だけ揃えられない。問い 9）
  - 欄の葉はいつも Start にする（容器に書いた揃え方が欄の中だけ効かない。問い 10）

Decision（PR #1550 のレビューの B2 への答え。2026-12-22 にオーナーがセッションで推奨の「いつも中央」を選んで決定。[記録](https://github.com/YUKIKEDA/XylemUI/pull/1550#issuecomment-7933316041)）:
  `Icon` は自分で中央に揃え、受け継いだ揃え方にも右から左の言語にも左右されない（§4.12「受け継ぎ」）。

Rejected:
  - 文字と同じく受け継ぐ（箱が絵より広いアイコンが、容器の揃え方と右から左の言語で左右に動く。WinUI の `FontIcon` は `TextAlignment.Center`、`dxaml/xcp/core/core/elements/icon.cpp` 356〜357 行目。Flutter の `Icon` は `Center`、`packages/flutter/lib/src/widgets/icon.dart` 354 行目）

Decision（PR #1550 のレビューの任意の指摘への答え。2026-12-22 にオーナーがセッションで推奨の「いまのまま」を選んで決定。[記録](https://github.com/YUKIKEDA/XylemUI/pull/1550#issuecomment-7947481066)）:
  右に寄せた 1 行の欄で文の終わりに空白を打った時、キャレットは内容の箱の端に収めたまま動かさない（§4.12「行末の空白」、問い 5 の決定のとおり）。

Rejected:
  - 欄では行末の空白も揃える幅に数える（Avalonia の形。右に寄せる時は空白を含む幅で置く、`src/Avalonia.Base/Media/TextFormatting/TextLineImpl.cs` 1466〜1467 行目、11.3.0）（欄と欄でない文字で、同じ揃え方の行の置き方が変わる。問い 5 で退けた「右に寄せる時だけ行末の空白を揃える幅に入れる」と同じく、空白で終わる行の文字がほかの行より内側に寄る）

### 両端揃え（行 T19、Issue #1787）

Decision（問い 1〜9。2026-12-23 にオーナーがセッションで、すべて推奨の案を選んで決定。記録は [問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997541721)、[問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997542332)、[問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997543195)、[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997543950)、[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997605739)、[問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997606445)、[問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997607190)、[問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997607826)、[問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997717886)）:
  `TextAlignment.Justify` を足し、語の間と日本語の字の間を等しく広げる。最後の行、強制改行で終わる行、「…」で切った行は始まりに寄せる。形は設計書 §4.12「両端揃え」。

前提の訂正:
  行 T18 の問い 2 と行 T19 の題は、SkParagraph と Avalonia が語の間だけを広げるとした。読んだ版では、SkParagraph（`fae1d2bd`）が漢字の前後を、Avalonia（`2d79ba55`）が折り返せる所をすべて広げる。空白の無い日本語の行も、この 2 つで広がる。

Rejected:
  - JLREQ の順と限りで配る（問い 1。和欧の間の四分アキが前提で、XylemUI にはまだ無い。1 か所の広がりも大きくなる）
  - 折り返せる所だけを広げる（問い 2。小さい仮名の前だけ詰まり、語の中の間隔がそろわない）
  - 句読点と括弧の前後も広げる（問い 2。句読点が前の字から離れる）
  - 最後の行も広げる指定を足す（問い 3。要る場面が見出しなどに限られる）
  - 約物の空きを詰める調整も一緒に入れる（問い 4。折り返す位置が変わり、揃え方によらない。行 T22）
  - 広がりに上限を付ける（問い 5。段落の途中に、端の揃わない行が混ざる）
  - 広げる場所を選ぶ口を足す（問い 6。文字の種類で決まり、後から足せる）
  - 入力欄では効かせない（問い 7。ほかの揃え方と決まりが分かれる）
  - 「…」で切った行も広げる（問い 8。見えている最後の行だけ、最後の行の決まりと違う）
  - 「々」などの繰り返しの記号と「・」「：」「；」「〜」を、どれも折り返せる後だけ広げる（問い 9。「人々」の 2 字だけが詰まり、「ア・イ」の中黒が左の字に寄る）
  - 行の頭の空白（字下げ）も広げる（問い 10、[PR #1819 の記録](https://github.com/YUKIKEDA/XylemUI/pull/1819#issuecomment-8001221347)。字下げの幅が、行の長さによって変わる）

## 省略記号で切る（行 T17）

Decision（行 T17 の Grill、2026-12-22 にオーナーが 8 問すべて推奨の案を選んで決定。[Issue #1105 のコメント 7948999848](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7948999848)）:
  入らない文字を「…」で切る。位置は末尾・先頭・中央、単位は書記素、行の上限を付けられ（無ければ 1 行）、強制改行の後に続きが隠れる時も記号を付ける。切る葉の自動の最小の幅は 0。切れたかどうかをアプリと部品が読め、吹き出しは部品が付ける。容器から受け継ぎ、入力欄には効かない。最初に使う部品はタイトルバーの題と文書のタブのラベル。形は設計書 §4.13。

Reason:
  行 TB1 の実機の確かめで、狭い窓のタイトルバーの題を切る手段が無いと分かった（Issue #995 の問 3）。今は、題とタブのラベルが箱の切り抜きで字の途中で切れる。比べた上流（WinUI、Avalonia 12.1.4、Flutter 3.47.8、GPUI、Fluent v9）は、どれも省略記号で切る口を持つ。

Rejected:
  - 末尾だけを持つ（ファイルのパスや名前の、後ろの大事な部分が消える。GPUI は 3 つを持つ。問い 1）
  - 末尾・先頭・中央に、パスの区切りで切る形を足す（Avalonia の `PathSegmentEllipsis`。パスの部品の行で問えば足りる。問い 1）
  - 文字か語かを選べる（WinUI の 1.8 の部品で語の形を使うものは無く、Avalonia の語の形は最初の語が入らないと「…」だけになる。問い 2）
  - 1 行だけにする（説明文を 2 行で止められない。WinUI、Avalonia、Flutter、GPUI のすべてが行の上限を持つ。問い 3）
  - 最後に見える行が強制改行で終わる時は記号を付けない（SkParagraph の形。続きが隠れていることが分からない。問い 4）
  - 切る文字の最小の幅をアプリが書く（設計書 §3 の前の形。書き忘れると切られずに親を押し広げる。問い 5）
  - 切れた文字に、いつも自動で吹き出しを出す（どの上流もしない。タブのように、切れていなくても出す部品と形が分かれる。問い 6）
  - 切れたことを知らせる口を持たない（全文を見る手段を部品が作れない。WinUI は `IsTextTrimmed` を持つ。問い 6）
  - 書いた文字の葉だけに効く（容器に書いても下の葉が受け継がない。Flutter の `DefaultTextStyle` と Avalonia は受け継ぐ。問い 7）
  - 最初はタイトルバーだけで使う（文書のタブのラベルも、同じく字の途中で切れている。問い 8）
  - 最初に一覧の行とメニューの項目でも使う（WinUI のメニューの項目は `Clip` で、切り方は部品ごとに違う。それぞれの行で決める。問い 8）

Decision（設計の PR の問い 9。2026-12-22 にオーナーが推奨の案を選んで決定。[Issue #1105 のコメント 7949145023](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7949145023)）:
  先頭と中央で切る形は 1 行だけ。2 行以上の上限と一緒に書くと `ArgumentException`。末尾は何行でも使える。

Rejected:
  - 先頭と中央も複数行で切る（文章全体の先頭か中央から隠し、残りを上限の行数に折り返す。読んだ上流に、この形を持つものが無い。問い 9）
  - GPUI と同じにする（先頭は行の幅 × 行数を 1 行の幅として切り、中央は行数を見ない。`line_wrapper.rs` 370〜381 行目。折り返した後の行数が上限を超えることがある。問い 9）

Decision（設計の PR #1566 のレビューの B3。2026-12-22 にオーナーが推奨の案を選んで決定。[PR #1566 のコメント 7949381654](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949381654)）:
  切る位置と行数の上限を 1 つの口 `.TextTrimming(value, maxLines)` にまとめ、1 つの値として受け継ぐ。切れたかどうかは、状態を付けて読む（`.TextTrimmed(state)` と `state.IsTrimmed`）。

Rejected:
  - 位置と行数を 2 つの口に分ける（`.TextTrimming(...)` と `.MaxLines(...)`。WinUI、Avalonia、Flutter、GPUI の形。外の箱と内の箱に分けて書くと、先頭か中央と 2 行以上の組み合わせが葉で初めて出会い、例外を layout か解く時に投げることになる。`TextFieldOptions.MaxLines` と、同じ名前で意味の違う口が並ぶ）
  - 切れたことを関数で知らせる（`.OnTextTrimmedChanged(関数)`。`LayoutSizeState` と `ScrollState` の、付けて読む形とそろわない）

Decision（設計の PR #1566 のレビューの B2。2026-12-22 にオーナーが推奨の案を選んで決定。[PR #1566 のコメント 7949438515](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949438515)）:
  先頭か中央で切る文字は、強制改行を空白として数え、全体を 1 行につないで、その行の先頭か中央を切る。「…」は実際に文字を隠した所に 1 つだけ出て、つないだ行が収まれば出ない。

Rejected:
  - 最初の行を、指定の位置で切る（Avalonia の `CollapseForTruncation` の形。隠れているのは後ろの行なのに、「…」が前か中ほどに出る）
  - 最初の行を、末尾で切る（先頭と中央の指定が効かない時がある）
  - 幅で使い分ける（最初の行が収まらない時だけ指定の位置で切る。見た目が、幅によって先頭と末尾で入れ替わる）

Decision（設計の PR #1566 の提案のうち 4 点。2026-12-22 にオーナーが推奨の案を選んで決定。[PR #1566 のコメント 7949547282](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949547282)）:
  中央で切る時は、前に 2/3、後ろに 1/3 を残す。「…」を含めて選んでコピーすると、隠れた部分も含む元の文字が入る。「…」の記号は替えられない。「…」の直前に残った空白は、そのまま残す。

Rejected:
  - 中央で前後を半分ずつ残す（GPUI の `TruncateMiddle` は前に 2/3。題やパスの始まりで何の文字かが分かる）
  - 見えているままをコピーする（WinUI と Avalonia は元の文字を返す。「…」の字が貼られる）
  - 記号を替えられる（Avalonia と GPUI の形。WinUI と Flutter の `Text` は替えられず、替えたい要件はまだ無い）
  - 「…」の直前の空白を取り除く（GPUI は、末尾で切る時だけ、空白と ASCII の句読点を除く。`line_wrapper.rs` の `truncate_line` の End の枝、337〜340 行目。SkParagraph は残す。英語だけの規則で、ほかの書字では句読点の扱いが分かれる）

Decision（Core と Text の実装の PR の問い 1〜4。2026-12-22 にオーナーが 4 問すべて推奨の案を選んで決定。[Issue #1105 のコメント 7952058990](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7952058990)）:
  右から左の葉でも、行 P03a まで「…」を論理の順に置く（並べ替えは行 P03a）。切って外したインラインオブジェクトは、a11y の木とフォーカスの順に残し、矩形を「…」の矩形にする。`TextLayout.SetTrimming` は向きを受け取らず、向きは `SetAlignment` だけが決める。`TextTrimmedState.IsTrimmed` は、付けたノードの部分木の文字の葉のどれかで決め、状態は別のノードへ移せる。

Rejected:
  - bidi の無いまま、右から左の葉では「…」を見た目の左に置く（今は右から左の文字も左から右に並ぶので、文字の並びと記号が食い違う。CSS と WinUI も、並べ替えは bidi の段の上で行う。問い 1）
  - 外したインラインオブジェクトを、隠したノードと同じく a11y とフォーカスからも外す（CSS の `text-overflow` で隠れた子は a11y の木に残り、フォーカスも受ける。ノードの `Hidden` とは別の印が要るが、`UiNode` の `_flags` に空きが無い。問い 2）
  - 外したインラインオブジェクトの矩形を、前の layout の位置のまま残す（読み上げソフトに、描いていない所の矩形が渡る。問い 2）
  - `TextLayout.SetTrimming` に向きの引数を残す（`SetAlignment` と同じ値を 2 つの口が書き、後に呼んだ方が勝つ。Flutter の `TextPainter` の `textDirection` は 1 つ。問い 3）
  - 状態を文字の葉にだけ付けられるようにし、ほかのノードでは例外にする（WinUI の `IsTextTrimmed` は `TextBlock` 1 つの値だが、タイトルバーとタブは文字を箱で包むので、部品は包む箱に付けたい。1 つの葉に付ける形も部分木の形に含まれる。問い 4）

## a11y の名前のバッファー（Issue #1535）

Decision（2026-12-22 にオーナーが推奨の「B: バッファーに持つ」を選んで決定。記録は [Issue #1535 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1535#issuecomment-7933896695)）:
  a11y の木が文字から組む名前（中身のたたみ、labelled-by の相手の文字、子の名前のつなぎ）は、節ごとに使い回す `char` のバッファーに写して持ち、前の名前と文字で比べる。文字列で渡された名前は文字列のまま持つ。`AccessibilityNode.Name` は、読まれた時に作る文字列の property のまま残す。Windows の経路はバッファーの文字を読む。説明とリンクの名前は文字列のまま（設計書 §4.4.1「Windows での折り込み」の「名前のバッファー」）。

Reason:
  仮想化した候補の一覧をスクロールすると、見えている行のすべてに別の候補が入り、行の名前が毎回変わる。名前を文字列で持つと、18〜19 文字の候補 30 個で Down・Up の 1 回に平均 461 B を割り当てた（headless の JIT Release）。試作では、行を文字列の signal で書いても TextBuilder で書いても 0 B になった。WinUI はフレームの中で名前を作らず、UIA に聞かれた時に作る（`FrameworkElementAutomationPeer_Partial.cpp` 440〜472 行目）。AccessKit は先に渡す形なので、文字列を作らずに変わったかを決めて渡す形が、それに当たる。

Rejected:
  - A: 文字の葉が、文字列から書かれた時にその文字列を持ち、名前が葉 1 つだけの時はその文字列を名前にする（Avalonia の `TextBlockAutomationPeer.GetNameCore` が部品の文字列を返す形、29 行目）。文字列の signal で書いた行は 0 B になったが、TextBuilder で書いた行は 461 B のままだった。`Text(Func<string>)` の説明は、よく変わる文字に TextBuilder を勧めている（`Elements.cs` 104〜105 行目）。葉が 2 つ以上の名前、labelled-by の名前、つないだ名前にも効かない。`TextLeaf` が 144 B から 152 B になり、アプリが手放した最後の文字列も生き続ける
  - C: コードを変えず、名前が変わった時の割り当てを §11.3 の例外として書く（a11y の木がある間、スクロールのたびに数百 B を割り当て、フレームの経路で割り当て 0 の規則に例外ができる）
  - 名前を聞かれた時に作る（WinUI の形）。AccessKit は、更新する節の値を全部載せて先に渡す形で、名前だけを後から渡す口が無い（`accesskit/src/lib.rs` 3209〜3214 行目）

## 命令で読ませる口（行 AX5、Issue #1768）

Decision（2026-12-23 にオーナーが問い 1・2・4・5 で推奨の案を選んで決定。記録は [Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7994726410)）:
  画面に出ない知らせを読ませる口を窓ごとに持ち、重さは普通と重要の 2 つにする。前面に無い窓からも出す。アプリは、窓の根が置く鍵 `Announcer.Current` を、部品を作る時か `await` の前に引いておき、後で `Announce` を呼ぶ（2026-12-23 にオーナーが推奨の案を選んで決定。記録は [Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997010199)）。普通の知らせが続けて出た時は順に全部読ませ（UIA の All。[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997127720)）、重要の写し方と Kind は Core-AAM に従う。部品は WinUI と同じ 7 つの場面で読ませる（[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997128621)）。macOS の分は行 P06、Linux（AT-SPI）の分は行 P04 で出す（2026-12-26 にオーナーが推奨の案を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8091832020)。2026-12-23 の「同じ行で出す」を置き換える）。閉じた窓への知らせは何もしない（[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997130071)）。型と鍵の名前は `Announcer.Current`・`IAnnouncer.Announce`・`AnnouncePriority` の `Normal` と `Important` である（2026-12-26 にオーナーが推奨の案を選んで決定。[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8088126048)）。導いた: 聞く client がいない時は出さない（読む相手がいないので、利用者に見える違いが無い）。次は作者の提案: InfoBar の Live を Off にすること（NVDA と Narrator で確かめる）。部品は、WinUI が通知を出す場面だけを通知の口に移し、画面に出る文字はライブリージョンのままにする。Windows では、今は知らせごとに見えないライブの節を 1 つ足して読ませ、AccessKit に通知の口が入ったら UIA の通知のイベントに替える（問い 3。2026-12-26 にオーナーが推奨の案を選んで決定。[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8089185882)）。

Reason:
  Flutter は、窓を取らない口を複数の窓と両立しないとして非推奨にした。ARIA の重さは 2 つで、Core-AAM が UIA・AT-SPI・macOS への写し方を決めている。WinUI は場面ごとに Kind と Processing を選んで通知を出す（§4.4.1「命令で読ませる口」）。

Rejected:
  - アプリに 1 つの静的な口（Flutter の `SemanticsService.announce` の形。Flutter は 3.35 の後に非推奨にした。問い 1）
  - UIA の 5 つの Processing をアプリがそのまま選ぶ（Windows にしか無い区別で、AT-SPI と macOS に写せない。問い 2）
  - Chromium の、途中を切るかの指定（`interrupt`）を持つ（Chromium でもまだ実験のフラグの下にあり、ARIA に無い。問い 2）
  - 前面に無い窓の知らせを捨てる（同じアプリのほかの窓の知らせが届かなくなる。WinUI と Chromium は見ない。問い 4）
  - 部品の知らせをすべて通知の口に移す（画面に出る文字は、ライブリージョンなら出た節と読みが一致する。問い 5）
  - 部品を移さず、ライブリージョンだけで読ませる（閉じた InfoBar のように、消えた物を読めない。問い 5）
  - static の `Announcer.Announce` が、今の Scope から窓を見つける（オーナーの決定で却下、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997010199)）。`await` の後の継続には今の Scope が無く、主な使い方の「保存が終わった」知らせで投げる。ファイルのダイアログ・起動の口の鍵と形が分かれる
  - 普通の知らせを、新しい物だけ読ませる（UIA の MostRecent。オーナーの決定で却下、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997127720)）。続けて出た「コピーしました」の前の物が捨てられ、Core-AAM の写し方とも違う
  - 部品の知らせを、InfoBar の開閉と TeachingTip だけにする（オーナーの決定で却下、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997128621)）。WinUI が読ませるペインの開閉・`MaxLength`・Calendar・Table の列の幅が読まれない
  - macOS と AT-SPI の分を行 AX5 で出す（2026-12-23 に一度選び、2026-12-26 にオーナーの決定で置き換えた、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8091832020)）。その 2 つの OS で窓を出す土台がまだ無いので、土台ができるまで行 AX5 を閉じられない
  - 閉じた窓への知らせで `ObjectDisposedException` を投げる（オーナーの決定で却下、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997130071)）。`await` の後に窓が閉じていることがあり、アプリが毎回確かめることになる。閉じた後の `WindowHandle.SetState` も何もしない
  - Windows で、AccessKit に通知の口が入るのを待つ（オーナーの決定で却下、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8089185882)）。入るまで知らせが読まれない
  - Windows で、見えないライブの節のままにし、AccessKit に頼まない（同じコメントで却下）。MostRecent などの区別を伝えられない
  - Windows で、窓のホストの provider、XylemUI が作る provider、子の窓の provider から通知のイベントを出す（CI の NVDA にイベントが来なかった。§4.4.1「Windows での届け方」の表）
  - 型と鍵の名前を `Notifier` にする（オーナーの決定で却下、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8088126048)）
  - Windows で、隠した alert の節で `EVENT_SYSTEM_ALERT` を出す（Flutter の Windows の形、`flutter_windows_view.cc` 876〜884 行目。隠したライブの節を却下したのと同じ形で、上の「アクセシビリティ（UIA）」の節）

## 候補の一覧の位置と数（Issue #1611）

Decision（作り手の案。内部の作りで、公開 API は変わらない）:
  候補の一覧と Select の一覧の行の位置と、一覧の数は、部品が Core の内部の口に int で渡す（設計書 §4.4.1「深さ・位置・数」）。

Reason:
  候補の一覧は、見える分の行を使い回す。スクロールで 1 行進むたびに、すべての行の位置が変わる。

Rejected（作り手が退けた案）:
  - 行ごとに `AccessibilityInfo` を作り直して渡す。変えられない型なので、スクロールのたびに見えている行の数だけ割り当て、フレームの経路で割り当て 0 の規則に反する

## デバイスの喪失からの復帰（行 R1）

Decision（20 をオーナーが推奨のとおりに決定。4 つは 2026-12-22（[Issue #1583 のコメント 7955847832](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7955847832)）、16 は 2026-12-23（[コメント 7959469056](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7959469056)、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562) と [コメント 7957604414](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7957604414) と [コメント 7958598921](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958598921)）。ほかは設計の PR の提案で、オーナーの確認待ち）:
  D3D11 のデバイスを失ったら、デバイスと GPU の資源を作り直し、窓を描き直して続ける（設計書 §5.0.2「デバイスの喪失からの復帰」）。
  - 決定: 画像はデコードし直す。作り直しは 0.35 秒待ってから 5 回まで試し、だめなら WARP にする。内部のエラーなどが 10 秒以内の間隔で続いて 5 回を超えた時も、WARP にする。WARP でも描けなければ、知らせて `Run` を例外で終える。ハードウェアが戻ったら自動で戻す（WARP だけにした時を除く）。インスタンスのバッファの上限（256 MB の予定）を超えたフレームは、描かずに前の絵を残して知らせる。
  - 決定（2026-12-23）: `useWarp` の時はハードウェアに戻さない。画像をデコードし直す間は読み込み中の見た目にする。アニメーションは最初のフレームから再生し直す。戻れたことはアプリに知らせず、Trace に書く。
  - 決定（2026-12-23、コメント 7958598921）: WARP の上で喪失が前の喪失から 10 秒以内に続いて 5 回を超えたら終える。作る時の WARP への切り替えを、レンダラ全体の作成の失敗まで広げる。Mica の窓を作り直せなければ、透けない窓で続ける。
  - 決定（2026-12-23、コメント 7958999562）: 喪失のイベントと、どの呼び出しの結果でも見つける。試しの間は 0.1 秒にし、UI スレッドを寝かせない。同じレンダラの中身を入れ替える。作り直したら窓の全体を描き直す。上限はバッファごとに掛ける。メモリ不足で伸ばせなかったフレームは、前の絵を残して次のフレームで試す。テストは内部の失敗の口で行う。
  - 決定（2026-12-23、コメント 7959469056）: タブの一覧の絵は描き直す。大きさを決めていない画像は、読み込み中も前の大きさを保つ。
  - 提案: 喪失を見つけたフレームは捨てる。`GetDeviceRemovedReason` の値で数える。失った間のレンダラは呼ばれた事柄を覚えるだけにする。`Flush` してから新しいスワップチェーンを作る。シェーダのバイトコードを持つ。木の絵は、ハンドルを放してから描き直す。読み込み中の画像の節は葉のまま前の自然な大きさを返し、`Loading` の中身は流れに入らない子として置く。`_background` と数えを戻す。テストの口は `HResults` の喪失と作成の 2 つにし、本物の喪失は D3D11On12 の spike で調べる。

Reason:
  - 今は作り直す所が無く、窓が黒いまま、または古い絵のままになる。
  - 回数と WARP への切り替えは、GPUI の 5 回と、WinUI の数え方（`windowsgraphicsdevicemanager.cpp` 349〜387 行目）に揃えた。
  - 画像をデコードし直すのは WinUI と同じ形で、§5.0.4 の「送ったら画素を捨てる」とメモリの予算をそのまま保てる。
  - 喪失のイベントは WinUI と同じで、止まっている窓でも喪失したその時に気づき、フレームの中の費用が増えない。
  - 中身を入れ替えるのは GPUI と同じで、`WindowFrames` とホストの包みを張り直さずに済む。

Rejected:
  - 画像の CPU の画素を持ち続ける（GPUI の `RenderImage`、Avalonia の CPU のビットマップ）。画像のメモリがほぼ 2 倍になり、IM1 の決定（§5.0.4）を変える。
  - 終わらせずに試し続ける。直らない GPU の上で、何も描かない窓が残り続ける。
  - WARP を使わない（GPUI は WARP の名前での切り替えを持たず、作れなければ panic する）。ハードウェアのデバイスが戻らない間、アプリを続けられない。
  - WARP に移った後、次の起動まで戻さない。ドライバーの更新の後も、CPU で描き続けることになる。
  - 上限を超えたフレームを上限まで描き、残りを捨てる。間違った絵を出す。
  - 上限を超えたフレームを分けて全部描く。設計書の「上限を置き、超えたら診断に知らせる」（§5.0、D3 の Grill、Issue #441）を変える。
  - 毎フレーム、または vsync ごとに `GetDeviceRemovedReason` を見る（GPUI、`platform.rs` 463〜476 行目）。XylemUI には vsync のスレッドが無く、フレームの中で呼び出しが 1 つ増える。
  - 呼び出しの結果だけで見つける（Avalonia）。止まっている窓が、次の入力まで黒いまま残る。
  - 待ちと間隔のために、スレッドを寝かせる（GPUI の `std::thread::sleep`）。UI スレッドが止まり、入力も止まる。
  - ホストがレンダラを捨てて作り直す。`WindowFrames` の的、ホストの包み、テストの包みを張り直すことになる。
  - 上限で落としたフレームを、`Draw` から例外で伝える（PR #1615 の提案の、退けた形）。ホストごとに `Present` を飛ばす処理が要る。そのうえ、例外がスケジューラの `catch` に落ちるので、同じ知らせを繰り返さない形にできない。
  - 落ちた絵を、自分でフレームを頼んで次のフレームで試す（PR #1615 の提案の、退けた形）。上限を超える絵は何度描いても超え、選んでいないタブの絵は描くたびに次のフレームを頼むので、フレームが止まらなくなる。
  - 喪失から戻れた時も `ErrorReporting` に知らせる。戻れたことはアプリが手を打つ事柄ではなく、GPUI と WinUI も記録に書くだけである。
  - 行 R1 で、アプリに公開のイベントを足す。今のアプリの絵は CPU の表示リストから描くので、知らせる相手が無い。外部サーフェスの知らせは行 XS1 が作る。
  - テストで `dxcap -forcetdr` やデバイスの無効化を使う。マシン全体に効き、管理者の権限が要るので、ゲートでは走らせられない。
  - 表示リストが、テクスチャの無い画像を飛ばす（デコードし直す間、ハンドルを保つ形）。`WriteImage` の invariant を緩めることになり、ハンドルを放した後に描く、表示リストを書く側の誤りを見つけられなくなる。
  - アニメーションの項目が持つバッファを、新しいデバイスへ送り直す。ワーカーがそのバッファに書いている時があり、§5.0.4「デコーダの持ち主と寿命」の「ワーカーと UI スレッドが同時に触らない」に反する。
  - 止まったフレームからアニメーションを続ける。そのフレームまでのデコードを繰り返すことになり、最初から再生する形より遅く、合成の状態も元に戻せない。
  - 喪失を見つけた呼び出しの結果で数える（WinUI、`xcpcore.cpp` 8852〜8860 行目）。TDR では呼び出しが `DEVICE_REMOVED` を返し、ハングを数えられない。
  - WARP の上で喪失が続いても、作り直し続ける。WARP で描けないプロセスが、終わらずに残り続ける。オーナーの決定は「WARP でも描けなければ終える」である。
  - 失った間も、レンダラが呼ばれた事柄をそのまま D3D11 に渡す。`Resize` が放した描き先を放し直し、失ったデバイスで `ResizeBuffers` を呼ぶことになる。
  - 上限を、すべてのバッファの合計に掛ける。GPUI はバッファごとに掛け（`directx_renderer.rs` 1130〜1147 行目）、合計に掛けると、どのバッファが伸びたかで上限に届くフレームが変わる。
  - タブの一覧の絵のハンドルを保ったまま「まだ描いていない」に戻す。`Thumbnail` はハンドルの無い時だけ画像を描かないので、表示リストがテクスチャの無い画像を描く。
  - 読み込み中の間は、画像の比だけを保つ。大きさを決めていない画像は、葉の 0×0 か `Loading` の中身の大きさになり、layout が動く。
  - 読み込み中の間、決めていない向きに前の画像の画素の大きさを入れる。幅 200 を決めた 400×200 の画像が 200×200 になり、layout が動く。
  - 読み込み中の間、両方とも決めていない画像に前の箱の内容の幅を style で入れる。style の大きさは padding と border を含み、`FlexGrow` は入れた幅に伸びを足し、`Measure` の 0×0 は自動の最小を下げるので、前の箱と同じ大きさにならない。
  - 要素が出していない項目もデコードし直す。出す要素が無いのに、デコードの手間とメモリを使う。

## 拡大が動く文字（行 R13、Issue #1397）

Decision（問い 1 と問い 4。2026-12-23 にオーナーがセッションで、推奨の案を選んで決定。記録は [問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1397#issuecomment-8001077474)、[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1397#issuecomment-8001078766)）:
  拡大率が前のフレームから変わった変換の中の文字は、段に丸めた拡大率で描いた絵を縮めて描き、止まったら正しい大きさで描き直す（設計書 §5.0.3「拡大が動く文字」）。
  - 作り手の選択: 段は 2 の ¼ 乗ごとで、1 つ上の段で描く。止まった時は、Issue の終わりの条件（止まった文字の golden が変わらない）のとおり正しい大きさに戻す。
  - 拡大率が最後に変わってから 300 ms 変わらなければ、止まったとみなす（2026-12-23 にオーナーが推奨の案を選んで決定。記録は [PR #1824 のコメント 8014253978](https://github.com/YUKIKEDA/XylemUI/pull/1824#issuecomment-8014253978)）。絵の縮みは状態の文字の拡大率で表す。行 T14 と行 T3 が絵を伸ばすための命令の種類は、ここで 1 度だけ決める。

Reason:
  - 拡大率は `GlyphKey.PixelSize` に入るので、動く間は毎フレーム新しいグリフを描く。新しいグリフは 1 つ約 13 µs で、画面いっぱいの 2,947 字では約 38 ms（測った値を掛けた計算）になる。
  - WinUI も、変換が動く間は文字の絵を作り直さない（`hwrealization.cpp` 17〜37・199〜220 行目）。Chromium も、変換のアニメーションの間は絵を伸び縮みさせ、終わったら描き直す（`picture_layer_impl.cc` 1283〜1302 行目）。
  - ピンチの拡大（#1803）とアプリが書き換える拡大は、XylemUI の遷移ではない。拡大率が変わったかで見るので、どれにも上限が効く。

Rejected:
  - 毎フレーム、その大きさで描き直す（問い 1。Flutter の Impeller は拡大率を 1/200 に丸めて描き直す、`text_frame.cc` 49〜64 行目。ピンチでは毎フレーム全部の字が新しくなり、ヘッドレスで数えると 1〜4 倍で 61 通りだった）
  - XylemUI の遷移とピンチの間だけを動いているとみなす（問い 4。WinUI の `isTransformAnimating` の形。アプリが毎フレーム書き換える拡大では、40,000 フレームで 80,000 回描いた）
  - 前のフレームと同じ拡大率なら止まったとみなす（#1824 の最初の案。拡大率の変わり方がフレームより疎いと、間のフレームで止まったとみなし、拡大率ごとに正しい大きさのグリフを描く。120 Hz の画面で 60 Hz の入力、30 Hz のタイマーで起きる）
  - 止まったとみなすまでをフレームの数で数える（画面のリフレッシュレートで、待つ時間が変わる）
  - 止まったとみなすまでを 100 ms や 500 ms にする（100 ms は、10 Hz で変わる拡大が止まったとみなされやすい。500 ms は、柔らかい文字が長く残る。Firefox は 300〜400 ms）
  - 動きの最大の拡大率で 1 枚だけ描く（作り手が退けた案。Chromium の `MaximumAnimationToScreenScale` の形。行き先の分からないピンチには使えない）
  - 止まった後も段の絵のまま描く（作り手が退けた案。0.9 倍のような止まった拡大の文字が、ずっと柔らかい。Issue の終わりの条件に反する）
  - この行のために、グリフ 1 つごとに描く大きさとテクセルの大きさを分ける命令を使う（作り手が退けた案。段の拡大率は本当の拡大率以上なので、状態の文字の拡大率と今の双線形の読み方で、位置を粗くせずに縮めて描ける）
  - 伸ばして描くグリフ（行 T14 と行 T3）のために、すべての `GlyphInstance` を 28 バイトから 36 バイトに広げる（作り手が退けた案。伸ばさない文字まで 1 字 8 バイト多く書いて送る。伸ばすグリフだけの命令の種類を足す）

## 文字の範囲（行 P02g2）

Decision（2026-12-23 にオーナーが決定。付ける対象、パスワードの欄、外からの選択は [Issue #1594 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7958486358)、1 文字、単語、位置と幅、長い文章、変換中の文字、読み取り専用の欄、右から左の文字は [2 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7959241210)、空の欄は [3 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7959372246)、名前にたたまれる文字の葉は [4 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7959463204)）:
  欄と文字の葉は、AccessKit の `TextRun` の節を子に持ち、UIA の TextPattern を出す。付けるのは入力欄とすべての文字の葉で、入力欄を先に作り、文字の葉は費用を測ってから続ける。1 文字はキャレットが 1 回で進む単位、単語は欄の Ctrl+←・Ctrl+→ と同じ規則にし、文字の位置と幅も書く。見えていない行も含めて全部の行を出す。パスワードの欄は、伏せ字とキャレットを出す。変換中の文字は見えているとおりに含める。読み取り専用の欄も範囲と選択を出し、外からの選択は、欄にフォーカスがある時だけ受ける。空の欄は空の run を 1 つ出す。右から左の文字は、行 P03 まで左から右のまま書く（設計書 §4.4.1「P02g2 で入れる形」）。run の切り方、run の id、スクロールの出し方は、spike の数字で決める。

Reason:
  WinUI は TextBox だけでなく `TextBlock` と `RichTextBlock` にも TextPattern を付ける（`TextBlockAutomationPeer_Partial.cpp` 66〜68 行目）。AccessKit は、run が無いと TextPattern を出さない（`accesskit_consumer/src/text.rs` 1402〜1406 行目）。文書の範囲も、木にある run だけから作る（同 1416〜1431 行目）。AccessKit は run の文字を伏せないので、伏せ字は欄が書く。Flutter は、選択を変える口をフォーカスのある時だけ出す（`rendering/editable.dart`）。

Rejected:
  - 付ける対象を入力欄だけにする、または入力欄と選べる文字の領域（SelectionArea）だけにする。WinUI は文字だけの `TextBlock` にも付ける
  - パスワードの欄で run を出さず、伏せた値だけを出す。キャレットの位置と選択が読み上げソフトに伝わらない
  - 伏せ字を UTF-16 の長さの数だけ並べる（Flutter の `obscuringCharacter * plainText.length`。作り手が退けた案で、オーナーには示していない）。run の文字の番号とキャレットの位置の単位がずれる
  - 外からの選択を、フォーカスが無い欄でも受ける形。受けた時に欄へフォーカスも移す形（作り手が退けた案で、オーナーには示していない）
  - 1 文字をコードポイントにする。AccessKit は 1 文字を選べる最小の単位とし（`accesskit/src/lib.rs` 2337〜2340 行目）、欄のキャレットは書記素のまとまりで進む
  - 単語の始まりを渡さない形と、単語の境を UAX #29 で求める形（後者は作り手が退けた案で、オーナーには示していない）。AccessKit は、欄の動きと合わせるよう求めている（`lib.rs` 2357〜2384 行目）
  - 文字の位置と幅を渡さない。拡大鏡がキャレットを追えず、読み上げの強調も出ない（`lib.rs` 2389〜2424 行目）
  - 見えている行だけの run を出す。全文を読む命令が途中で切れる
  - 確定した文字だけを run に出す。画面に描いた文字と、読み上げる文字が違ってしまう
  - 読み取り専用の欄で、文字だけを伝え、選択を伝えない
  - 空の欄で run を出さない。TextPattern が出ず、文書の始まりも求められない
  - Button・ListItem などの名前にたたまれる文字の葉も Label の節にして run を付ける。ボタンの名前を読んだ後に、中の文字がもう一度読まれる
  - 右から左の向きを、この行で run に書く。行 P03a より前に、ここだけ向きを持つことになる
  - run を段落ごとに 1 つにする（作り手が退けた案。問い 2 は内部の作り）。UIA の 1 行ずつの読み上げが、段落ごとになる
  - run の id を行の番号から作る（作り手が退けた案。問い 7）。Enter の時間は鍵の id と同じ桁だったが、下の run のすべての文字が変わったことになり、adapter が TextChanged を出す
  - スクロールのたびに run の変形を全部書き直す（作り手が退けた案。問い 8）。1 万行の欄で、1 行のスクロールが 6〜12 ms かかった。入れ物の節を置くと 9〜28 µs になった（spike `spike/p02g2-textruns`、設計書 §4.4.1「run の形」）
  - 見える所まで動かす要求で、欄より長い run の始まりをいつも見せる（問い 12）。AccessKit は、run の中のどの文字かを知らせない。run の途中を読んでいる時も、求められるたびに始まりへ戻る。Flutter に入っている Chromium のコードは、範囲を左上にそろえるが、範囲の文字を知っている（`ax_platform_node_textrangeprovider_win.cc` 1020〜1057 行目）。オーナーは「見えていれば動かさない」を選んだ（[2026-12-27 の決定](https://github.com/YUKIKEDA/XylemUI/issues/2085#issuecomment-8116960501)）

## 色の選択のテーマ（行 B2b）

Decision（2026-12-23。見本の箱と不透明度の既定は、オーナーが決定（17）で決めた。[Issue #1595 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7974525929)）:
  `Fluent.ColorPicker` は、既定で見本の箱を出し、不透明度のスライダーと欄は出さない。不透明度を出さない時も、値の透明度はそのまま残す。16 進の欄で打った 3 桁と 6 桁は、今の透明度を残す。4 桁と 8 桁も色だけを読み、透明度の桁を捨てて今の透明度を残す（[2026-12-23 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)「色だけを読む」）。

Reason:
  スライダーと色の面は、値の透明度を変えない（WinUI も値の透明度を持ち続ける。`ColorPicker.cpp` 319 行目）。16 進の欄だけが透明度を 1 にすると、アプリの透明度が、利用者が打った時だけ消え、引いた時には消えない。

Rejected:
  - 不透明度を出さない時に、16 進の欄で打った色を不透明にする（WinUI の形。`ColorPicker.cpp` 990 行目で 6 桁として読み、1001 行目で透明度を 1 にする）。テーマから Primitive の欄に internal の設定を渡して切り替える案も、この形と一緒に退けた
  - 不透明度を出さない時に、16 進の欄に入れた 4 桁と 8 桁を読めない文字として扱い、今の色の文字に戻す。貼り付けた色が丸ごと捨てられる。オーナーは「色だけを読む」を選んだ（[2026-12-23 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)）
  - 色の面と、RGB と HSV を切り替える欄を、読み上げで「色」/ Color と「色の表し方」/ Color format と呼ぶ。WinUI の ColorPicker と違う言葉になる。「カラー ピッカー」/ Color picker と「カラー モデル」/ Color model をオーナーが選んだ（[2026-12-23 の決定](https://github.com/YUKIKEDA/XylemUI/pull/1632#issuecomment-7979978462)）

## 色の選択・TreeSelect・Transfer・ShortcutInput・表の細部（行 B2b と行 B4、2026-12-23）

Decision（オーナーが推奨の案を選んで決定。記録は [Issue #1595 のコメント 7994891644](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994891644)、[Issue #1595 のコメント 7994938836](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7994938836)、[Issue #1595 のコメント 7995314811](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7995314811)、[Issue #1095 のコメント 7995362930](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7995362930)、[PR #1576 のコメント 7996899752](https://github.com/YUKIKEDA/XylemUI/pull/1576#issuecomment-7996899752)、[PR #1679 のコメント 7996960133](https://github.com/YUKIKEDA/XylemUI/pull/1679#issuecomment-7996960133)）:
  - 色の面の既定の大きさは 300 × 300 で、単体で置く `Fluent.ColorArea` は、アプリがそれより小さくできる。`Fluent.ColorPicker` の中では 300 が下限のまま。
  - TreeSelect で検索の間に親をチェックすると、検索で隠れた子孫にもチェックを付ける。
  - 不透明度の欄は数だけを書き、「%」を付けない。
  - ShortcutInput は、指定が無ければ、続けて押すキーを 3 つまで記録する。
  - TreeSelect を開いた時、値が閉じた節の下にあれば、祖先を開いて値の行を見せる。
  - 色の名前は、彩度 15% 未満の色を、明度の 15・40・65・85% で黒・暗い灰色・灰色・明るい灰色・白に分ける。
  - Transfer で、見えている項目に使えるものが無い一覧では、「すべて」のチェックを押せなくする。
  - 表の列の幅のつまみをドラッグしている間の線は、Fluent 2 の太い線の `colorNeutralStrokeAccessible` で描く。
  - 「…」で切る時は、「…」の幅を空けて、入るだけ多くの文字を残す。
  - ShortcutInput の Fluent の見た目は、検索の欄と同じ箱で、右端にボタンを 1 つ出す今の形にする。
  - 使えない色の部品は、つまみだけを灰色にし、色の面とレールの色は残す（[Issue #1595 のコメント 7995415039](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7995415039)）。
  - 開いているメニューバーの項目にポインタが乗っても、地は開いている時の色のままにする（[Issue #1324 のコメント 7995413524](https://github.com/YUKIKEDA/XylemUI/issues/1324#issuecomment-7995413524)）。
  - 「…」で切った文字では、「…」を、隠れた範囲の全体として選べる 1 つの文字として扱う（[PR #1576 のコメント 7995415737](https://github.com/YUKIKEDA/XylemUI/pull/1576#issuecomment-7995415737)）。

  - 色の面で Home と End を押すと、彩度を 0 と 100 にし、明度と色相は変えない（[Issue #1595 のコメント 7996898052](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7996898052)）。
Reason:
  - Ant Design の TreeSelect は、絞る前の木の全体でチェックをつなぐ（rc-tree-select v5.27.0 の `TreeSelect.tsx` 228 行目）。
  - Fluent v9 の 300 は最小の大きさで（`useColorAreaStyles.styles.ts` 33〜34 行目）、狭い場所に置けない。
  - 不透明度は 0〜100 の数で、「%」を欄の文字に入れると、打つ時の決まりが NumberBox の規則から外れる。
  - zed のキーを記録する欄も 3 つまでである（`keystroke_input.rs` 71 行目）。
  - 祖先を開かないと、値の行が見えない。
  - 灰色の区切りは、どの上流にも無い。
  - 「すべて」を押して働く相手は、見えている項目だけである。
  - WinUI のつまみの線は `ControlStrongStrokeColorDefault`（`ResizeGripper_themeresources.xaml` 15 行目）で、Fluent 2 の太い線に当たる。
  - 「…」の幅を空ける形: 最後に見える文字が「…」に隠れない。Avalonia の `TextEllipsisHelper.cs` 24・38 行目も、記号の幅を先に引いて文字を測る。
  - ShortcutInput: Fluent v9 と WinUI にこの部品は無く、オーナーはライトとハイコントラストの golden を見て決めた。
  - 使えない色の部品: Fluent v9 には使えない時の見た目が無く、WinUI はつまみを `ControlStrongFillColorDisabled` で塗る（`ColorPicker_themeresources.xaml` 8 行目）。`Fluent.Slider` の使えない時と同じ形になる。
  - 開いているメニューバーの項目: §2.13 の疑似状態を重ねる順に従い、メニューのアンカーや選択の箱の Open とそろえる。WinUI の `MenuBarItem.cpp` は、押下とホバーを開いているより先に見る。
  - 「…」で切った文字: コピーで隠れた部分も含めることは決定済みで、選ぶ範囲もそれにそろう。

  - 色の面の Home と End: 横の軸の両端へ動かす形は、行 B2a の Slider の Home と End が最小と最大へ動くのと同じである。
Rejected:
  - 色の面の 300 を最小にする（Fluent v9）。
  - 検索で見えている子だけにチェックを付ける。
  - 不透明度の欄に「%」を付ける（WinUI の `ColorPicker.cpp` 624 行目）。
  - ShortcutInput の既定を、2 つまでか 1 つだけにする。
  - TreeSelect を開いた時に祖先を開かず、最初の行に置く（rc-tree-select の `OptionList.tsx` 97〜102 行目）。
  - 灰色の区切りを 15・38・62・85% にする。
  - Transfer の「すべて」を、隠れた項目も数えて押せるままにする（Ant 5.29.3 の `transfer/list.tsx` 265 行目）。
  - つまみの線を、ふつうの線の `colorNeutralStroke1` にする。
  - 「…」を、箱の幅いっぱいに残した文字の末尾に重ねる。
  - ShortcutInput を zed に近い形にする（箱の中に記録中の印といくつかのボタン。`keystroke_input.rs` 478・530〜532 行目）。
  - 使えない色の部品の全体を薄くする。
  - 開いているメニューバーの項目にポインタが乗ったら、乗っている時の色に変える（WinUI）。
  - 「…」を選べない場所にする。
  - 色の面の Home と End で、横に大きな刻みの 1 回分だけ動かす（React Aria の `xChannelPageStep`、`adobe/react-spectrum` `5b5b089cd8` の `packages/react-aria/src/color/useColorArea.ts` 143〜164 行目）。
  - 色の面で Home と End を受けない（WinUI の `ColorSpectrum.cpp` 92〜97 行目と Fluent v9 の `useColorArea.ts` 113〜135 行目は、矢印のほかのキーを受けない）。

Decision（道具の画面、行 DT4。2026-12-26 にオーナーが推奨の案を選んで決定。記録は [Issue #2029](https://github.com/YUKIKEDA/XylemUI/issues/2029) のコメント。設計書 §12.6「画面」）:
  木は、初めはアプリのコードが作った部品だけを出し、全部の窓を並べる。「画面で選ぶ」は Ctrl+Shift+C でも始まり、1 つ選ぶと終わる（Alt の時は続く）。枠は余白の色を分ける。アプリに重ねるグラフは、初めは出さない。描き直した理由は、ボタンを押した時だけ記録する。値は画面からも試せる（行 DT6）。
  作った場所を押すとエディターで開く。開いたメニューを閉じない切り替えを置く。道具の窓の位置と大きさを覚え、色は OS の設定に合わせる。F12 は、どの窓で押しても開くか閉じるかで、開いた直後はフォーカスのあった部品を選ぶ。木は自動で、1 秒に 5 回まで新しくする。
  エディターは環境変数 `XYLEMUI_DEVTOOLS_EDITOR` で決める。窓の位置と大きさは、すべてのアプリで 1 つ覚える。公開の設定に足すのは `OpenKey` だけにする。文言は英語だけにし、ボタンの名前は `Show library parts`、`Select in app`、`Keep popups open`、`Graph over app`、`Record redraws` にする。

Rejected（オーナーが選ばなかった案）:
  - 木に、初めから全部の部品を出す: 木が深くなり、自分の書いた部品を探しにくい（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088220735)）
  - 「画面で選ぶ」を、もう一度押すまで続ける: 終え忘れると、アプリのボタンが効かないように見える（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088221052)）
  - 「画面で選ぶ」を、道具の窓のボタンだけで始める: ボタンを押しに行く間に、開いたメニューが閉じる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088221387)）
  - 枠を外側の線だけにする: 余白を数字で読むことになる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088221735)）
  - アプリに重ねるグラフを、初めから出す: グラフの下が見えない（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088222136)）
  - 窓を 1 つずつ切り替えて木に出す: 探す部品がどの窓にあるかを、先に知っている必要がある（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088222479)）
  - 画面は見るだけにし、値は端末か AI から試す: 目で見ながら何度も変えられない（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088222841)）
  - 描き直した理由を、一覧を開いている間はいつも記録する: 記録の遅さが、フレームの数字に混ざる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088223192)）
  - 作った場所は、押すとコピーするだけにする: 毎回自分で開くことになる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088319210)）
  - メニューを開いたままにする切り替えを置かない: 道具の窓を押すと閉じ、中の値を見ながら直せない（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088319631)）
  - 道具の窓を、いつも決まった大きさで出す: アプリを起動し直すたびに動かすことになる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088320046)）
  - 別の窓で F12 を押すと、道具の窓を前に出す（Avalonia の形）: 押す窓によって動きが変わる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088320411)）
  - 道具の窓を、いつも暗い色にする: ハイコントラストに合わない（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088320747)）
  - 開いた直後は何も選ばない: いつも自分で選ぶ所から始まる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088321123)）
  - 木を「更新」のボタンで新しくする: もう無い部品が木に残って見える（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088321530)）
  - エディターを `DevToolsOptions.Editor` で決める: アプリのコードに書くので、同じアプリを作る人の全員に同じ物が効く（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088433835)）
  - 位置と大きさを、アプリごとに覚える: アプリごとに 1 度は動かすことになる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088434153)）
  - 「画面で選ぶ」のキーを変える `PickKey` を足す: アプリが Ctrl+Shift+C を使っていても試せるが、公開の設定が 1 つ増える（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088434455)）
  - 文言を OS の言葉に合わせる: 文言の組を言葉ごとに持つことになる（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088434770)）
  - ボタンの名前を `Show all`、`Pick`、`Freeze popups`（Avalonia の呼び方。`Views/MainView.xaml` 300 行目）、`Show overlay`、`Record` にする: 押すと何が起きるかを、名前が言わない（[コメント](https://github.com/YUKIKEDA/XylemUI/issues/2029#issuecomment-8088445753)）

## 色のスライダー・トレイ・通知・開発者の道具の名前（2026-12-23）

Decision（オーナーが推奨の案を選んで決定。記録は [Issue #1595 のコメント 7996461398](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7996461398)、[Issue #164 のコメント 7996495756](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7996495756)、[Issue #164 のコメント 7996496481](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7996496481)、[Issue #171 のコメント 7996498192](https://github.com/YUKIKEDA/XylemUI/issues/171#issuecomment-7996498192)）:
  - 色のスライダーが動かすもの（色相・彩度・明度・不透明度）の型は `HsvChannel` にする。
  - トレイのアイコンは、関数 `SetIcon(icon, highContrastIcon)` と `SetToolTip` で変える。
  - 通知の型の名前は `AppNotification` と `NotificationActivation` にする。
  - 開発者の道具の設定の 2 つの項目は `OpenKey` と `AllowConnections` にする。

Reason:
  - `ColorChannel` は 4 つ、`ColorComponent` は赤・緑・青も含む 7 つで、名前だけでは見分けられない。WinUI はスライダーの側を `ColorPickerHsvChannel` と呼ぶ（`ColorPickerSlider.idl` 11 行目）。
  - `SetIcon` は、ふつうの絵とハイコントラストの絵を一度に受け取る。
  - Windows App SDK も `AppNotification` と `AppNotificationActivatedEventArgs` である（`AppNotifications.idl` 13・83 行目）。XylemUI の受け口の名前は `NotificationActivated` である。
  - F12 のキーを、Avalonia の `Gesture` の語ではなく、何をするキーかで呼ぶ。

Rejected:
  - スライダーで動かすものの型を `ColorChannel` のままにする。
  - トレイのアイコンをプロパティ `Icon` と `ToolTip` で変える（Avalonia の `TrayIcon.cs` の `Icon` と `ToolTipText`）。
  - 通知の 2 つの型の両方に App を付ける。
  - 開いて閉じるキーの項目を `Gesture` にする（Avalonia 11.3.0 の `DevToolsOptions.cs` 15 行目）。

## OS の統合（行 D6）

Decision（2026-12-23 にオーナーが決定。問い 1〜8 は [Issue #164 のコメント 7975442041](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7975442041)、問い 9〜12 は [コメント 7975609777](https://github.com/YUKIKEDA/XylemUI/issues/164#issuecomment-7975609777)）:
  Windows の v1.0 に、ファイルのダイアログ、OS の終了の問い合わせ、トレイ、通知を入れる（設計書 §6.0.3）。
  - ダイアログは窓ごとの `FileDialogs.Current` から呼び、パスの文字列を返す。項目は Windows App SDK のピッカーの組。アプリは `CancellationToken` で閉じられ、その時は `OperationCanceledException` で終わる。同じ窓の 2 つ目は、1 つ目が閉じるまで待つ。
  - サインアウトとシャットダウンでは、窓の `Closing`（理由 `OSShutdown`）に聞き、取り消したら止める理由を OS の画面に出す。
  - トレイは `XylemApp.AddTrayIcon` で足し、持ち手の `Remove()` で消す。メニューは Windows のメニューで出す。
  - 通知はアプリが渡す `AppId` で出し、アプリが閉じた後に押されたらアプリを起動して伝える。登録は HKCU に書き、消す口を持つ。
  - 行 PL3 が行 D6 に任せた保存場所の型（上の「ファイルを開く口と選んで示す口（行 PL3）」の Rejected の 5 つ目）は、型を作らずパスの文字列にした。

Reason:
  - 要件はトレイと通知を挙げている（`01-requirements.md` 10 行目）。
  - パスの文字列は、すでにある `ILauncher.LaunchFileAsync(string)` とそろう。Windows App SDK のピッカーも、結果は `Path` だけである（`Microsoft.Windows.Storage.Pickers.idl` 188f36c9 の 33〜35 行目）。
  - ダイアログを別のスレッドで出すのは、Avalonia、Windows App SDK、GPUI の 3 つとも同じで、開いている間もほかの窓のフレームが止まらない。
  - 同じ窓の 2 つ目を待たせるのは GPUI と同じで（`crates/gpui_windows/src/dialog.rs` 99〜108 行目）、重なったモーダルループが持ち主を使えるように戻してしまうのを防ぐ。
  - `AppId` をアプリが渡すのは GPUI と同じで、実行ファイルを動かしても同じアプリのままでいられる。

Rejected:
  - 4 つのうちダイアログと OS の終了だけを v1.0 に入れる（問い 1 の (b)）。要件のトレイと通知が v1.0 に入らない。
  - 専用のファイルの型（Avalonia の `IStorageFile`、WinUI の `StorageFile`）で返す（問い 2 の (b)）。`LaunchFileAsync` に渡す時にパスへ戻すことになり、呼ぶたびに型を割り当てる。
  - 項目を GPUI の最小の組にする（問い 3 の (b)）。GPUI の保存のダイアログは種類を「All files」しか持たない（`crates/gpui_windows/src/platform.rs` 1612 行目）ので、種類の絞り込みや既定の拡張子を書けない。
  - OS の終了で、聞くだけにして理由を出さない、または聞かない（問い 4 の (b) と (c)）。聞かないと、保存していない書類が黙って失われる（GPUI は聞かずに 1 を返す、`platform.rs` 1198〜1199 行目）。理由が無いと、利用者は OS の画面で、なぜ止まったかが分からない。
  - 呼ぶ時に窓を渡す、または今の活性の窓を持ち主にする（問い 5 の (b) と (c)）。窓を渡す形は、部品が自分の窓の持ち手を持たないので書けない。活性の窓は、ほかの窓が前に出た時に違う窓が持ち主になる。
  - アプリの側からダイアログを閉じられない（問い 6 の (b)）。ダイアログを開いたまま画面を閉じたいアプリ（時間切れ、ほかの操作で状況が変わった時）が書けない。
  - トレイのメニューを XylemUI で描く（問い 7 の (b)、Avalonia の `TrayPopupRoot`、`TrayIconImpl.cs` 223〜246 行目）。窓をもう 1 つ作って位置と活性を自分で扱うことになり、読み上げとキー操作を OS のメニューと同じにするには行 P10 の別ウィンドウのポップアップが要る。
  - 閉じた後に押された通知で何もしない、または登録をアプリに任せる（問い 8 の (b) と (c)）。何もしないと、通知センターに残った通知が押しても動かない。アプリに任せると、どのアプリも同じ COM とレジストリの手順を書くことになる。
  - アプリが閉じた時に null を返す（問い 9 の (b)、Windows App SDK の `FileOpenPicker.cpp` 148 行目）。.NET の `CancellationToken` の決まりと違い、利用者が閉じたのかアプリが閉じたのかを区別できない。
  - 同じ窓の 2 つ目をすぐ投げる、または両方開く（問い 10 の (b) と (c)。両方開くのは Avalonia の形、`Win32StorageProvider.cs` 109〜115 行目）。投げる形は、アプリが自分で待つ処理を書くことになる。両方開くと、先に閉じたダイアログが持ち主を使えるように戻す。
  - 通知の ID を実行ファイルのパスから作る（問い 11 の (b)、Windows App SDK の `AppNotificationUtility.cpp` 54〜94 行目）。実行ファイルを動かすと別のアプリになり、古いキーが残る。
  - トレイのアイコンを窓の木の中の要素にする（問い 12 の (c)）。トレイは窓が 1 つも無いアプリ（`QuitMode.Explicit`）のためにもあり、窓と一緒に消えては困る。
  - トレイのアイコンをアプリの設定の一覧で書く（問い 12 の (b)、Avalonia の `TrayIcon.Icons` を `Application` に付ける形、`src/Avalonia.Controls/TrayIcon.cs` 14〜51 行目）。一覧を変えて足し消しする形と、持ち手で消す形の 2 つの道ができ、`OpenWindow` と形がそろわない。
  - `AppId` のある `Run` の起動のたびに、通知の登録を書く（設計の PR #1627 の初めの版）。`RemoveNotificationRegistration` で消しても、次の起動で戻る（PR #1627 のレビューの B2）
  - 消したことを覚え、アプリが戻すまで `ShowNotification` が false を返す（提案、オーナーの確認待ち）。止めている間に出さないことは、アプリが `ShowNotification` を呼ばなければ守れる。覚えた物を消す口がもう 1 つ要る。Windows App SDK の、レジストリから COM のサーバーとアプリの ID を消す `UnregisterAll`（`AppNotificationManager.cpp` 275 行目）も、消したことを覚えず、アプリが次に `Register` を呼べば登録し直す
  - 通知の工場を `REGCLS_AGILE` で登録し、`Activate` を COM のスレッドで受ける（Windows App SDK の形、`AppNotificationManager.cpp` 195〜207 行目）。Windows App SDK は起動の時に主のスレッドを止めて引数を待つので、別のスレッドで受ける必要がある。XylemUI は待たないので、UI スレッドで受け、スレッドを渡す手間を省く
  - 通知を CsWinRT で呼ぶ（提案）。呼び出しは短く書けるが、実行ファイルが MB の単位で増え、COM を TerraFX の vtable で呼ぶ決まり（`.cursor/rules/interop.mdc`）とも違う。
  - トレイのアイコンを `NIF_GUID` で区別する（提案）。Learn の `NOTIFYICONDATAW` は、GUID の登録が実行ファイルのパスに結び付くと書き、1 つのファイルの実行ファイルは利用者が動かせる。

## 使わない部品の動作の登録（Issue #1604）

Decision（2026-12-23 にオーナーが決定。形は [Issue #1604 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1604#issuecomment-7973612270)、アプリに見える細部の 4 点は [2 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1604#issuecomment-7973895244)、アプリが受ける部品の動作と `TryCreate` は [3 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1604#issuecomment-7974822379)）:
  部品の動作の作る関数・引数・既定のキーは、その部品を初めて作る時に登録する。名前の表は全部持つので、設定ファイルの打ち間違いは今と同じく誤りになり、まだ出ていない部品の行は、その部品が出た時に効く。既定の行の順位はビルドの時に決め、部品を作る順に依らない。動作の表は、型ごとの総称の関数を使わない形にする（§7「使わない部品の動作を exe に入れない」）。

Reason:
  今は Primitives の動作 178 個のすべてが exe に入り、見本 Buttons（コミット dd4b01fd の NativeAOT の map）で約 140 KB、exe の約 2 % になる。Buttons が使う動作は 12 個である。GPUI は、リンクした動作をすべて登録する（zed 8dd255c3 の `crates/gpui/src/action.rs` 282〜291 行目）。Rust はリンクする crate を選べるので、使わない動作は crate ごと入らない。Avalonia は名前の表を持たず、コントロールのキーは各コントロールの `OnKeyDown` にある（avalonia12 2d79ba55 の `src/Avalonia.Controls/ListBox.cs` 135 行目、`TextBox.cs` 1398 行目）ので、使わないコントロールのキーは型ごと落ちる。

Rejected:
  - A: 今のまま全部を登録する。使わない部品の動作が exe に残る
  - B: 名前の表も、部品を初めて作る時に登録する。見積もりで約 130 KB 減るが、まだ出ていない部品の名前を書いた設定ファイルの行が、打ち間違いと見分けられない
  - D: 全部を登録したまま、総称でない形にして小さくするだけにする。見積もりで約 53 KB しか減らず、使わない部品の動作は残る
  - まだ作っていない部品の動作の行の、引数の打ち間違いを、部品が出た時に調べて誤りの報告の口から知らせる。設定ファイルを読んだ時に分からない
  - `KeyBinding.ActionName` を足さず、`Action` の null だけで済ませる。キーの設定の画面が、まだ出ていない部品の行の名前を出せない
  - 既定の行を、部品が出る前から名前だけで `Keymap.Bindings` に並べる。名前の表が大きくなり、既定のキーを部品を初めて作る時に登録する決定とも合わない
  - 外のライブラリにも、部品を初めて作る時に登録する仕組みを公開する
  - アプリが自分のノードで受ける部品の動作の組を、アプリが呼び出しで登録する。呼び忘れても誤りにならない（[#1617 のレビューの後の記録](https://github.com/YUKIKEDA/XylemUI/issues/1604#issuecomment-7974822379)）
  - `text` の組だけを、モジュール初期化子で全部の時と同じく登録する。どのアプリにも入り、ほかの組には同じ問題が残る
  - まだ作っていない部品の動作を `TryCreate` で作ろうとした時に、例外を投げる。パレットが開くたびに、まだ作っていない部品の名前の数だけ例外を受ける
  - 組を見つけるメソッド `IAction.RegisterGroup` を公開にする（PR #1644 の最初の形。IntelliSense から隠すだけ）。呼ぶのは Core だけで、実装するのは Core の内部を見られる Primitives だけなので、`internal static virtual` で足りる。公開にすると、アプリから見える API が 1 つ増え、アプリの動作の型が実装しても何の意味も持たない

## ツリーの選べない節のチェック（行 B4、Issue #1095）

Decision（2026-12-23 にオーナーが決定。[Issue #1095 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7978198125)）:
  ツリーのチェックをつなぐ時（`LinkChecks`）、親を切り替えても、選べない節（`IsEnabled` が `false`）のチェックは変えない。選べない節の下にも届かない。親の状態は選べる子だけで数え、選べない節と、読んだ子がすべて選べない節は、その節のキーが集合にあるかで決める。`IsEnabled` がシグナルを読む時は、読んだ節ごとに子の値を追い、変わったらチェックの状態を計算し直す。開いたことのある節を開き閉じしても、読み直さない。ツリーから選ぶ Select（#1606）と同じ規則である。

Reason:
  Ant Design の Tree と TreeSelect は、選べない子を飛ばす（rc-tree v5.13.1 の `src/utils/conductUtil.ts`。付ける時は 47〜53 行目、外す時は 119〜131 行目、親の状態は 58〜89・135〜162 行目）。選べないと示した節が、親の操作で変わってしまうことがない。

Rejected:
  - 選べない子も親と一緒に変える（WinUI の TreeView。`ViewModel.cpp` 1111〜1135 行目の `UpdateSelectionStateOfDescendants` が子孫をすべて変え、1158 行目からの `SelectionStateBasedOnChildren` がすべての子を数える。つなぐ計算をする `TreeViewNode` に、選べるかの印が無い（`TreeView.idl` 26〜44 行目））。選べないと示した節のチェックが、利用者の操作で変わる
  - `IsEnabled` の変化を、ツリー全体で 1 つの Effect が、読んだすべての節を回って追う（#1646 の最初の形）。開き閉じのたびに、読んだ全部の節の `IsEnabled` を呼ぶ

## アプリのメニューのデータ（行 B8 の実装の 6 つ目、Issue #1324）

Decision（提案（オーナーの確認待ち）、PR #1645。設計書 §13.1「アプリのメニューのデータ」）:
  アプリのメニューを、項目の record（`AppMenuAction`・`AppMenuCommand`・`AppSubmenu`・`AppMenuSeparator`）で書く。窓の中のメニューバー、トレイのメニュー、macOS のメニューバーは同じデータから作る。
  動作のある項目は、メニューを開いた時の `CanDispatch` だけで使えるかを決める。動作の無い項目とサブメニューは `Enabled`（既定 true）で決める。
  トレイは、アプリの段の `XylemApp.OnAction` の受け手に聞く（後に行 D6 の PR #1912 で替えた。今は、最後に前面になった窓の木のフォーカスから聞き、窓が無ければアプリの段に聞く。§6.0.3「トレイ」の「メニュー」と、下の「トレイのアイコンの 3 つの振る舞い」）。アプリが書いた題名は `_` の印でアクセスキーを持ち、動作から取った題名は印を持たない。

Reason:
  今の `MenuItem(IAction, …)` と `SubmenuItem(…, enabled)` と同じ決まりにすれば、動作のある項目が「使えない」を言う道は `OnAction` の `can` だけになる（Issue #818 の決定）。
  トレイのメニューを出す時、アプリの窓にはフォーカスが無く、窓が 1 つも無いこともある。

Rejected:
  - データの `Enabled` と動作の `CanDispatch` を両方使い、両方が true の時だけ使える形（Avalonia 12.1.4 の `NativeMenuItem.cs` 140〜148・166〜172 行目、WinUI の `MenuFlyoutItem_Partial.cpp` 652〜666 行目）。動作のある項目が「使えない」を言う道が 2 つになり、`OnAction` の `can` と食い違う
  - 呼ぶ物があれば使える形（Flutter 3.47.8 の `platform_menu_bar.dart` 400・718・821 行目）。受け手の無い動作の項目が、使える見た目のまま何もしない
  - データにキーを書く形。キーマップと食い違った時に、どちらも正しく見える
  - トレイの `CanDispatch` を、最後に使った窓のフォーカスから聞く形。同じ項目が、どの窓を最後に使ったかで使えたり使えなかったりする（この時は退けたが、後に行 D6 の PR #1912 でこの形にした。§6.0.3「トレイ」の「メニュー」）
  - 小文字の引数の positional record（`record AppMenuAction(IAction action)`）。引数も公開の property になる。`CommandBarItem` と同じく、コンストラクターを書く形にした（PR #1645 のレビュー）

## 表の選んだ行の見た目（行 B4 の実装の 13c）

Decision（2026-12-23 にオーナーが推奨の案を選んで決定。記録は [Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7977088267)）:
  表と列のあるツリーの選んだ行は、行の地（横 3・縦 2 の内側、角 4）を薄い色にし、同じ所に太さ 1、角 4 のブランド色の枠を 83 ms で出す。一覧とツリーは、前の決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7947455628)の問い 1）のまま、薄い地と左の短い棒である（設計書 §13.1「表と列のあるツリーの値」）。

Reason:
  手本に決めた WinUI の TableView（`3f2cbed9`、まだ試験提供の部品）は、選んだ行を左の棒ではなく、行を囲む細い枠で示す（`controls/dev/TableView/TableView.xaml` 382〜401・561〜568 行目）。前の決定の問いでは、この違いを伝えていなかったので、もう一度聞いた。

Rejected:
  - 薄い地と左の短い棒（一覧とツリーと同じ形。前の決定の問い 1 の形を表にもそのまま使う）。表の手本の TableView に棒は無い

Decision（行の高さの中の線。2026-12-23 にコーディネーターが決めた内部の選択で、行の間隔は WinUI と同じ。設計書では提案（オーナーの確認待ち）として書く）:
  行と見出しの行の下の線は、行の高さの中に入れ、その 1 を下の余白から引く（6 + 20 + 5 + 1 = 32）。横の線が無い時は下の余白も 6 のままにする。

Reason:
  WinUI の行の MinHeight 32 は下の枠線を含み（`TableView.xaml` 289〜290 行目）、文字のセルは 5 + 19 + 7 + 1 = 32 になる。XylemUI の body1 は行の高さが 20 で、枠線を足すだけだと間隔が 33 になる。

Rejected:
  - 線を、行の下端に重ねた絶対位置の子で描く。作る行のたびにノードが 1 つ増え、スクロールの道で作る
  - 枠線を足したまま、間隔を 33 にする。WinUI より 1 だけ広い
  - 文字のセルの余白（上 5・下 7）を使う。セルが文字かどうかを表が知る口が要り、公開の API が増える

## 多段の Select の Fluent の見た目（行 B2b）

Decision（列の幅と高さは 2026-12-23 にオーナーが決定。[Issue #1595 のコメント 7977716027](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7977716027)、[同 7977640107](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7977640107)。道筋の項目の形は提案（オーナーの確認待ち））:
  列の幅は、列の中のいちばん広い文字に行の余白と印を足した幅で、138〜300 に収める。幅を変えるつまみは出さない。列の高さは 180 で、窓が低い時は Select の一覧の上限にする。開いている道筋の項目は、ツリーの選んだ行の地と棒で描く。

Reason:
  Ant Design の Cascader も、Fluent v9 のメニュー（MenuPopover の 138〜300）も、列の幅が文字に合う。見える行だけを作る一覧では作っていない行の幅が分からないので、項目の文字を Core の `UiTree.TextWidth` で 1 つずつ測る。道筋の項目は、v9 のメニューの開いた項目の色（ホバーと同じ colorNeutralBackground1Hover）では、ホバーとフォーカスと見分けられない。ハイコントラストでは、Hover・Pressed・Selected の 3 つがすべて Highlight になる。

Rejected:
  - 列の幅を 138 で固定する。測る時間はかからないが、長い文字の行が多く切れる
  - 列の幅を今の ColumnView のまま 220 で固定し、つまみを残す。Ant と Fluent のどちらの見た目とも違う
  - 作った行の幅だけで列の幅を決める。スクロールで行が作られるたびに列の幅が変わる
  - 列の高さを、いちばん長い列に合わせて窓の高さの 80 % まで伸ばす（Fluent の Select の一覧の形）
  - 道筋の項目を、v9 のメニューの開いた項目と同じ地の色だけで描く。ホバーとフォーカスと見分けられない
  - 多い項目の列でも、すべての文字を測る（B）。正確だが、10,000 件の列を開くのに 1 フレームを大きく超える（計測は設計の「多段の Select の Fluent の見た目」）
  - 見えている行と前後の数十件だけを測る（C）。スクロールで新しい行が出るたびに列の幅が変わる
  - 文字の種類ごとの決まった幅（漢字とかなは 1 em、ラテン文字は 0.6 em）で見積もる。フォントの本当の送り幅と比べて順位を外しやすく、送り幅を読む費用は 1 文字に 1 度だけである

---

## 長さの限りが無い場所の一覧（Issue #2400。Issue #1188 の項目 5a と PR #1724 の決定を置き換えた）

Decision（2027-01-02 にオーナーが推奨の案を選んで決定。記録は [Issue #2400 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2400#issuecomment-8297414414)）:
  長さも上限も持たない一覧の箱を、長さの決まらない親（スクロールする列の中など）に置くと、周りの箱を通して見える行と、その前後の `CacheExtent` の行だけを作る。

Reason:
  全部の行を作る形は、10 万行の一覧を何も知らせずに遅くする。Avalonia 12.1.4 の `VirtualizingStackPanel` と WinUI の ItemsRepeater（`ViewportManager.cpp`）も、外側も含めて見えている範囲の行だけを作る。

  前の決定がこの形を退けた理由は、箱の長さが見積もりのままで、一覧の下の物の位置がスクロールのたびに動くことだった。今の形は、測って変わった分だけ周りの箱のスクロールの位置を動かすので、見えている物は動かない。

Rejected:
  - 全部の行を作る（2026-12-23 の決定、PR #1724。Flutter 3.47.8 の `shrinkWrap` の viewport の形、`rendering/viewport.dart` 2105・2117・2156・2185 行目）。行の数だけ時間とメモリがかかる
  - 全部の行を作り、開発中に知らせるだけにする（Flutter は、長さの限りの無い viewport を開発中のエラーにする）。アプリが直すまで遅いままである
  - 見える行だけを作り、開発中にも知らせる。速さの問題が残らないので、知らせる物が無い
  - 一覧の周りの物がどう動いても補う（Avalonia の `ScrollContentPresenter.cs` 458〜530 行目の形）。アプリが上の部品を伸ばした時に、一覧のあるページだけが、ほかのページと違う動きになる（内部の選択）

---


Decision（端の罫線、フォーカスの輪、表の見た目の 4 つ。2026-12-23 にオーナーが推奨の案を選んで決定。記録は [Issue #1095 のコメント 7994914944](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7994914944)。問いと WinUI の行は Issue #1751）:
  最後の列の縦の線と最後の行の下の線は、WinUI と同じく、外の枠に重なる時だけ引かない（問い 1）。フォーカスの輪は行の地の周りに描く（問い 2）。アプリが選べる見た目は、高さ・罫線・しま模様・外枠なしの 4 つにする（問い 3）。

Reason:
  WinUI の TableView（`3f2cbed9` の `controls/dev/TableView/TableView.cpp` 1742〜1845 行目）は、レイアウトの後の位置で枠に重なるかを確かめ、届かない線は引く。前の XylemUI は、届かない最後の列の線を省き、枠と並んで二重になる最後の行の線を引いていた。

Rejected:
  - 今のまま（最後の列の線をいつも省き、最後の行の線をいつも引く。問い 1）
  - フォーカスの輪を行の端まで広げる（WinUI の `FocusVisualMargin` の形。一覧とツリーの輪とそろわない。問い 2）
  - しま模様の色もアプリが選べる（問い 3）
  - 届いたかを、行の位置をレイアウトの後に読んで決める（WinUI の形）。作った行のすべてを毎回たどることになる。XylemUI は列の幅・スクロールの位置・表示域・一覧の行の位置から計算し、届く行が替わった時に 2 つの行だけを起こす（部品の中の選び方、提案）
  - 省いた線の太さを 0 にする。線が切り替わるたびに行の高さか中身の位置が 1 動く
## アナライザー XYLEM120 の `await using`

Decision（Issue #1186、PR #1694 でオーナーが決定: https://github.com/YUKIKEDA/XylemUI/pull/1694#issuecomment-7986779292 ）:
  `await using` を、資源の終わりで `DisposeAsync` を await するものとして数える。文の後と、宣言を含むブロックが閉じた後に書いた呼び出しを知らせる（設計書 §2.2「アナライザー」）。
Reason:
  `await using (Open()) { } _ = Box();` の `Box()` は、`DisposeAsync` を await した後の継続で走る。継続には今のスコープが無いので、要素の生成は `InvalidOperationException` を投げる。数えないと、この誤りがビルドで見つからない。
Rejected:
  - `await using` を数えない（A1 の実装の Grill、Issue #850 の形。「破棄はスコープの終わりに走る」としていたが、スコープの終わりは `await` で、その後に書いた呼び出しは継続で走る）

---

## 一覧の行の最小と最大（2026-12-23 のオーナーの決定）

Decision（2026-12-23 にオーナーが推奨の案を選んで決定）:
  見える行だけを作る一覧（VirtualFor）の行とタイルは、自分に書いた最小と最大を、両方の軸で効かせる（設計 §3.4「行の並べ方」「タイルの長さ」）。
Reason:
  CSS のブロックの子とグリッドの項目は、伸ばした大きさを自分の min と max に収める。決める前の XylemUI では、行の種類によって効いたり効かなかったりした（Box と縦の Flex は幅を効かせ、横の Flex は効かせなかった）。
Rejected:
  - Flutter の形にする。`SliverList` は交差軸を固定した制約（tight）で子を layout し（Flutter 3.47.8 の `rendering/sliver_list.dart` 55 行目の `asBoxConstraints`、`rendering/sliver.dart` 488〜502 行目で、交差軸の最小と最大がどちらも交差軸の長さ）、子は自分の幅を選べない。XylemUI の行は CSS の style を持ち、ほかの所では min と max が効くので、一覧の中だけ効かないと予測しにくい

---

## 測るだけの実行の baseline（Issue #1161）

Decision（内部の選択。アプリから見える違いは無い。オーナーに聞いた決定ではない）:
  測るだけの実行が、大きさと一緒に最初の baseline を返し、計測のキャッシュの項目に持つ（設計 §3.2「測るだけの実行の baseline」、やり方 A）。
Reason:
  baseline を読むために子を本番の layout にすると、測るだけの実行が子の位置と dirty の印を変える。項目の空いた 4 バイトに置けるので、メモリは増えない。
Rejected:
  - B: 今のまま子を本番の layout にし、その後で子の位置と dirty の印を元に戻す。戻す値を子ごとに持つ必要があり、子の子も本番の layout で動くので、戻す範囲が木の深さに比例する

---

## ネイティブの部品の置き方（行 D12）

Decision（Issue #172 の Grill。2026-12-23 にオーナーが 8 つとも決定: https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7993550979 ）:
  Windows の WebView は、WebView2 を visual の形（`CreateCoreWebView2CompositionController`）で作り、窓の DirectComposition の木に置く。WebView の上に描くのは、窓の中に描くポップアップの層だけ。窓は、WebView を初めて置いた時に自動で DirectComposition に移す（「不透明の窓は移さない」（Issue #995 の問い 6）の唯一の例外）。切り抜き・変形・不透明度は画像と同じにすべて効かせる。WebView にフォーカスがある間もアプリのショートカットを効かせる。HWND を持つほかの部品の汎用の口は今は公開しない。ローダーは公式の静的ライブラリ。頁の a11y は AccessKit の上流に変更を出す（設計書 §5.0.6）。
Reason:
  XylemUI はポップアップ（メニュー、吹き出し、ダイアログ、選択の箱の一覧）を窓の中に描く（§7.3、行 P10 の後も窓の中の形は残る）。子の窓に置くと、Avalonia（avalonia-docs `docs/app-development/native-interop.md` 99〜107 行目）と gpui-component（v1.1.0 の `crates/webview/README.md` 14 行目）と同じく、WebView の上でメニューが開けない。WebView2 には頁の絵をテクスチャで渡す公開の口が無い（REF `icorewebview2.md` 1425〜1431 行目の `CapturePreview` は PNG と JPEG だけ）ので、写す形は Windows.Graphics.Capture（jnschulze/flutter-webview-windows@ed81bbe の `windows/texture_bridge.cc` 20 行目）か文書に無い API（Avalonia.Controls.WebView 12.1.2 の `Win/WebView2/WebView2CompAdapter.cs` 22〜27 行目）に頼り、絵が遅れ、写す費用を毎フレーム払う。visual の形は WinUI 3 がいつも使う形である（microsoft-ui-xaml@316f5db7 の `controls/dev/WebView2/WebView2.cpp` 917〜931 行目）。
Rejected:
  - 子の窓（HWND）に置く（Avalonia の既定、gpui-component と wry。上の理由。祖先の切り抜きも窓の形で切る手間が要り、Avalonia は切らない（`src/Avalonia.Controls/NativeControlHost.cs` 146〜169 行目））
  - 絵を写してテクスチャにし、外部サーフェス（§5.0.5）に載せる（Flutter の外部パッケージと Avalonia の `ExperimentalOffscreen`。上の理由。キーと日本語入力は結局 WebView2 の窓に行く）
  - WebView より後に描く物をすべて上に描く（WinUI の見え方。WebView の数だけ絵を分け、WebView のある窓で毎フレーム描き分けるので、GPU の時間とメモリがいつも増える。上に要る UI のほとんどはポップアップ）
  - 窓を作る時に、アプリが `WindowOptions` で DirectComposition を指定する（アプリに新しい選択を求め、指定し忘れると WebView が出ない）
  - 切り抜きと位置だけを効かせる（外部サーフェスの「描く形」（§5.0.5）の、画像と同じに効く線から外れる）
  - WebView にフォーカスがある間、キーをすべて頁に渡す（メニューバーとコマンドのショートカットが、頁を押しただけで効かなくなる）
  - HWND を持つ部品を置く汎用の口を今公開する（visual を持たない HWND は子の窓にしか置けず、ポップアップの下になり切り抜きも効かない制限つきの口になり、後で直すと互換を壊す）
  - WebView2 の COM を source-generated COM（`[GeneratedComInterface]`、`[GeneratedComClass]` と `StrategyBasedComWrappers`）で宣言する（行 F1 と同じ理由。インターフェイスの属性をリフレクションで読み、F1 では実行ファイルが 0.43 MB 増え、値を `object` に箱詰めした。上の「OS から呼ばれる COM を source-generated COM で書く」と「source-generated COM（Avalonia の形）」、`.cursor/rules/interop.mdc` 23 行目。設計書 §5.0.6 の 11）
  - NuGet の .NET の包み `Microsoft.Web.WebView2.Core` で COM を呼ぶ（2026-12-23 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7999008541 。行 NV0 で、包みを使う exe は NativeAOT で発行できたが、ILC が包みの中に IL2104・IL3000・IL3002 を出し、走らせると環境を作る最初の呼び出しが「COM Interop requires ComWrapper instance registered for marshalling.」の `NotSupportedException` を投げた。動かすには `ComWrappers.RegisterForMarshalling` の COM ラッパーを書き、包みが型を変える先のインターフェイスをすべて実装し、handler ごとに vtable を作る。包み 1.0.3912.50 には `ICoreWebView2` で始まる名前が 443 個、うち handler が 89 個ある。試作は、関数ポインターと `[UnmanagedCallersOnly]` の handler で自分で宣言し、7 つのインターフェイス、429 行で足りた。Microsoft の公式の NativeAOT の対応は検索で見つからず、WebView2Feedback の issue の一覧は読んでいない。Avalonia も包みを使わず COM を直に呼ぶ。設計書 §5.0.6 の 11）
  - ローダーを C# で書き直す（公式のローダーのソースは無く、書き直した例の jchv/OpenWebView2Loader@fb3a1687 は文書に無い `EmbeddedBrowserWebView.dll` の出口を呼ぶ（`Source/WebView2Loader.cpp` 633〜665 行目）。ランタイムの更新で壊れうる）
  - `ClipOut` の中の頁を出さない（2026-12-27 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8115300356 。くり抜けないので全体を見せる。出さない形は、見た目の誤りは無いが、頁が使えなくなる）
  - 薄くなる箱の中で重なる 2 つの頁を、下の頁が透けないようにまとめて薄くする（同じ決定。箱ごとに visual をまとめ、出入りのたびに木を組み替えることになる。起きるのは、重なった頁が薄くなる間だけである）
  - 頁の中身を窓の UIA の木に入れるために、子の窓（HWND）に置く形へ戻す（2026-12-25 にオーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8068834557 。visual の形を選んだ時の「provider をノードの下に置けば頁が木に入る」という前提は、行 NV0 の測りで成り立たなかった。WinUI 3 の `WebView2` も、頁を窓の木に入れず、ブラウザーのプロセスの別の最上位の要素に出す。子の窓にすると、頁は窓の木の子として入るが、上の理由のとおり、メニューとポップアップを頁の上に開けず、角の丸みと不透明度も効かない。NVDA は visual の形でも頁を読んだ。ナレーターが読めない時は改めて伺う。設計書 §5.0.6 の 8 の「前提の訂正」と 12）
  - XylemUI の中で AccessKit の根を包む provider を持つ（根の provider は外に出ない作りで、`accesskit_windows` 0.35.1 の `adapters/windows/src/adapter.rs` 618〜626 行目。`WM_GETOBJECT` の答え方から書き直し、AccessKit を上げるたびに確かめる。同じ問題は macOS にもある、AccessKit の issue #859）

## ネイティブの部品の上に出すポップアップの層（行 NV1、Issue #1809）

Decision:
  部品の上のポップアップは、1 つずつ、描く範囲だけの大きさの `IDCompositionSurface` で見せる（§5.0.6「ポップアップの層の持ち方」）。層の絵、置く場所、大きさ、下の暗幕を、1 回の `Commit` で出す。
Reason:
  1 回の `Commit` の変更は、必ず同じ 1 フレームに出る（Microsoft Learn の「Basic concepts (DirectComposition)」）。ダイアログの暗幕は、層の絵と、その外側の 4 枚の visual に分かれるので、別のフレームに出ると境目に段差が見える。大きさを範囲だけにするのは、下の測った値による。Iris Plus のノート PC（60 Hz）の 3840×2160 の窓で、2027-01-02 に、3 つの形を同じ試作（NativeAOT）で測った。
Rejected:
  - 層を窓と同じ大きさにする（メニューを 1 つ開いている間の `Present` が、中央値 16.4 ms、最大 33.6 ms かかり、2,400 枚のうち 8 枚のフレームが落ちた。範囲だけの層では 0.5 ms と 0.9 ms で、落ちたフレームは無い。GPU のメモリは 66 MB から 195 MB になる。範囲だけの層では 74 MB）
  - 層を、ポップアップごとの透明のスワップチェーンにする（`Present` には、`Commit` と同時に出る保証が無い。段差は、薄くなる暗幕を約 2,400 枚読んでも、どちらの形でも 1 枚も無かった。落ちたフレームも、どちらも 0 枚だった。だから、退ける理由は測った値ではなく仕様である。開くフレームの描く時間は、中央値で 1.6〜3.0 ms と、面の 0.7〜1.7 ms より長い。GPU のメモリは 69〜74 MB と、面の 74〜85 MB より少ない）

---

## XylemUI Gallery の作り（行 G1、Issue #1795）

Decision（2026-12-23 にオーナーが決定、[Issue #1795 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8001030936) ほか。設計書 §13.3「G1 の実装の Grill」）:
  見本のコードは動いているコードそのものをビルドの時に取り出す。実行ファイルの最初の大きさを記録して守る。一覧の行のボタンはマウスかフォーカスの間だけ見せ、見えない間は押せず支援技術にも出さない。検索の欄はタイトルバーに置き、Ctrl+F で入る。テーマはアプリ全体を設定で、1 つのページの見本だけを見出しのボタンで替える。日本語と英語を再起動せずに替える。アプリ全体の向きを右から左に替えられる。NativeAOT の単一の exe を GitHub の Releases に置き、署名しない（[コメント 8014499899](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8014499899)）。フォーカスで見せる行のボタンは、見えない間も Tab の順に残す（[コメント 8014500308](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8014500308)）。選んだテーマと言語を覚え、次に開いた時もそれで始める（[コメント 8014805856](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8014805856)）。ホームに「最近見た見本」と「お気に入り」を置く（[コメント 8014911975](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8014911975)）。

  2 巡目（PR #1821 の提案、[コメント 8016692788](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8016692788)〜[8016786072](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8016786072)）: 左に組ごとのナビゲーション、右にページを置く。見本のコードは畳んでおく。検索で候補を選ばずに Enter を押すと結果のページを開く。見本だけのテーマは、ページを離れると戻す。右から左は言語と別に切り替える。お気に入りは星のボタンで付け外し、最近見た見本は 8 件まで。行に乗っている間だけ見せるボタンは、状態の見た目の `Visibility?` で書く。設定のファイルが壊れていたら、読めない欄だけを黙って既定にして始める。終わりの条件に、タッチとペンの実機の確認を入れる。
Reason:
  見本帳の役は、部品を試すことと、正しい書き方の見本になること（§13.3「役割」）である。手で書き写したコードは動くコードとずれる。タイトルバーの検索は、ナビゲーションを畳んでも使える（WinUI Gallery の `MainWindow.xaml` 24〜62 行目）。見本だけのテーマは、周りと違うテーマで部品を見比べられる（WinUI Gallery の `ItemPage.xaml.cs` 160〜181 行目）。言語と向きの切り替えは、部品の訳と右から左の見た目を 1 か所で確かめられる。

Rejected:
  - 見本のコードを別に手で書いた文字で持つ。動くコードとずれても気づけない
  - 大きさをほかの見本帳と比べて目標にする。入っている部品と画像が枠組みごとに違う。比較は中身をそろえた M1a の場面でする
  - 行のボタンをマウスの間だけ見せる。キーボードで動く人がボタンに届かない
  - 見えない行のボタンを Tab の順から外す。次の行から Shift+Tab で戻ると、前の行のボタンを飛ばす。Fluent v9 の表の行のボタンも `opacity` で隠すだけで、Tab で届く（`useTableCellActionsStyles.styles.ts` 21・26 行目）
  - テーマと言語を覚えず、毎回既定で始める。使う人が開くたびに選び直す。WinUI Gallery はテーマを保存する（`Helpers/ThemeHelper.cs` 63・69 行目）
  - ホームを 12 の組のタイルだけにする（よく試す部品へ毎回ナビゲーションをたどる。WinUI Gallery のホームは両方を持つ、`Pages/HomePage.xaml` 70〜106 行目）
  - MSIX にして Microsoft Store で配る（WinUI Gallery の形の 1 つ、`WinUIGallery.csproj` 46〜57 行目）。XylemUI の配布の要件は単一のバイナリで、アプリの作り手が受け取る物と同じ形で試せない
  - 検索の欄を左のナビゲーションの上に置く（Avalonia の ControlCatalog、`MainView.xaml` 170〜182 行目）。ナビゲーションを畳むと見えない
  - テーマをアプリ全体の 1 つだけにする（flutter/samples の `material_3_demo`、`home.dart` 141〜148 行目）。周りと違うテーマで見本を見比べられない
  - 言語を OS に従うだけにする（WinUI Gallery の形）。訳とロケールが替わった時の整形し直しを、Gallery で試せない
  - 右から左の切り替えを持たない（WinUI Gallery の形）。右から左の見た目のずれを、部品ごとに 1 か所で見つけられない
  - ナビゲーションに部品を 1 つずつ並べる（12 の組の中で部品を探せない。WinUI Gallery も組ごとに畳む）
  - 見本のコードを最初から開いて見せる（見本がページの下へ押し出され、見比べにくい。WinUI Gallery も「Source code」を畳む）
  - 検索の Enter で、最初の候補のページを開く（打った文字で何が見つかったかが分からない。WinUI Gallery は結果のページを開く）
  - 見本だけのテーマを、ページを離れても残す（ほかのページの見本が、使う人の選んだテーマと違って見える）
  - 右から左を言語から決める（日本語と英語はどちらも左から右で、右から左を試せない）
  - 最近見た見本の数を決めず、全部を並べる（ホームが長くなり、組のタイルが下へ押し出される）
  - 行のボタンを見せる専用の口を作る（GPUI の `visible_on_hover` の形。状態の見た目に足せば、グループの見た目と同じ道で書ける）
  - 設定のファイルが壊れていたら、誤りを出す（使う人には直せず、開くたびに出る）
  - 終わりの条件から、タッチとペンの実機の確認を外す（画面の外のテストでは、実機の指とペンの動きを確かめられない）

---

## 編集できる表の操作（行 DG1、Issue #1822）

Decision（2026-12-24 にオーナーが決定、[Issue #1822 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8013630460) ほか 8 つ。設計書 §13.1「編集できる表」）:
  編集は F2 か今のセルの 2 度目の押下で始め、文字キーでは始めない。誤った値は、直すか Esc を押すまでそのセルに残す。表が見出しに絞り込みの操作を持ち、値の一覧だけを出す。行のグループと列の固定を v1 に入れ、どちらもアプリが決める。選ぶのは行で、編集のための今のセルを 1 つ持つ。

  3 巡目と 4 巡目（[コメント 8014899102](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8014899102)〜[8015036026](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8015036026)）: 編集できる表は読み上げにデータグリッドとして見せる。確定した行は今の並べ替えと絞り込みで置き直す。Enter は下へ、Tab は次の編集できるセルへ動く。編集の部品は値の型で選ぶ。見出しは昇順と降順を交互にし、Shift で並べ替えの列を足す。固定の列が表より広い時は固定を一時外す。グループの見出しに行の数を出す。
  5 巡目（[コメント 8015293529](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8015293529)〜[8015294467](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8015294467)）: 編集できる表は `Table` と別の部品 `DataGrid` にする。Home と End は行の中の端へ、Ctrl+Home と Ctrl+End は最初と最後の行へ動く。アプリは今のセルを読み書きでき、書くとそこへスクロールする。
  6 巡目（[コメント 8016203920](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8016203920)）: 編集の途中に並べ替えか絞り込みをすると、先に確定する。確定できなければ何もせず、値はセルに残る。スクロールで出た行は、打った値を残す。
  7 巡目（[コメント 8016568816](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8016568816)〜[8016646000](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8016646000)）: 絞り込みの値の一覧の上に探す欄を置く。ほかのセルを押すと確定して動く（誤った値なら動かない）。チェックボックスは 1 回で切り替えて確定する。絞り込みで消えた行の今のセルは次の行の同じ列へ、無ければ前の行へ動く。行の端の左右は動かない。並べ替えはグループの中だけで行う。
  編集の公開の形（2026-12-25、[Issue #931 のコメント 8068583049](https://github.com/YUKIKEDA/XylemUI/issues/931#issuecomment-8068583049)〜[8068584343](https://github.com/YUKIKEDA/XylemUI/issues/931#issuecomment-8068584343)）: 編集できる列は値の型を持つ列の型で書き、描くだけの列は `TableColumn` のままにする。確定の関数は、拒む時に理由の文を返す。理由の文は編集中のセルの近くに出す。編集の部品はアプリが自由に差し替えられ、差し替えない列は型ごとの既定の部品を使う。
Reason:
  WinUI の表（Windows Community Toolkit の DataGrid、TableView）を使う人が知っている形で、矢印で動く途中のキーや日本語の入力の最初の字が値を消さない。誤った値を前の値に戻すと、打った文字が消える。絞り込みの操作を表が持てば、アプリが作らなくても使う人が絞れる。

Rejected:
  - 文字キーで編集を始め、打った字で値を置き換える（表計算ソフトの形）。動く途中のキーで値が消える
  - 誤った値を前の値に戻して知らせる。打った文字が消え、どこが誤りかをその場で直せない
  - 絞り込みを条件の関数だけにし、操作の部品をアプリに任せる（TableView、DataGrid、Fluent v9 の形）。アプリごとに作り直しになる
  - 数と日付の絞り込みに条件の欄を出す。列ごとに操作が変わる。条件はアプリの関数で絞れる
  - グループと固定を別の行に回す。横に長い表で名前の列が流れ、グループで畳めない
  - 使う人が列を固定する、見出しをドラッグしてグループにする。どの列が残るか、何でまとまるかがアプリの意図と離れる
  - セルと範囲を選ぶ（表計算ソフトの形）。1 行が 1 つのデータの表で、使う人は行で選ぶ
  - 読むだけの表と同じ「表」の役で見せる（セルで編集するのに、セルが読み上げの単位にならない。WCT の DataGrid は DataGrid の種類、`Automation/DataGridAutomationPeer.cs` 161 行目）
  - 確定した行をその場に残す（並び順の印と見た目が合わなくなる。Avalonia は入れ直す、`Collections/DataGridCollectionView.cs` 1497〜1500 行目）
  - Enter と Tab は確定だけにして動かない（続けて入力する時に、毎回矢印が要る）
  - どの型も文字の欄で直す（日付を形の決まった文字で打たせ、DatePicker の a11y と解析が使えない）
  - 昇順・降順・並べ替えなしの 3 つを回る（TableView の `AscendingDescendingNone`。既定ではない）
  - いつも 1 つの列で並べ替える（同じ値の行の順を決められない）
  - 固定の列が表より広くても固定のままにする（WCT の形。残りの列へ動けない）
  - グループの見出しに名前だけを出す（畳んだグループの大きさが分からない）
  - `TableOptions.Editable` で読むだけの表を切り替える（編集だけの設定が読むだけの表の設定に混ざる。WinUI も TableView と DataGrid を分ける）
  - Home と End を一覧と同じに最初と最後の行へ動かす（データグリッドとして読み上げに見せるのに、APG と WCT の表のキーと違う）
  - 今のセルを表の中だけで持つ（アプリが誤りのセルや探したセルへ動かせず、開き直した時に戻せない）
  - セルの 1 つ 1 つに本当のフォーカスを置く（読み上げで聞こえることは同じで、セルごとにフォーカスの節が要る。B4 の行にフォーカスを置く決まりとも違う）
  - 編集の途中の行が見えなくなる時に、編集を取り消す（打った値が、気づかないうちに消える）
  - 今の `TableColumn` に編集の欄を足し、値を `object` で持つ（値の型が消え、数や日付の値が box される。NativeAOT で型ごとの既定の部品を選べない）
  - 確定の関数を可否の `bool` にし、理由の文を別の関数で渡す（拒む所と理由の文が 2 か所に分かれ、同じ判定を 2 度書く）
  - 理由の文を表の下のまとめの欄に出す（どのセルの誤りかが離れて見える。WCT の既定のテンプレートも、まとめの欄 `ValidationSummary` を外している、`DataGrid.xaml` 433 行目）
  - 編集の部品を、用意した種類（文字、数、日付、チェック）から選ぶだけにする（色や候補の一覧のような部品を、アプリが使えない。WCT には `DataGridTemplateColumn` の `CellEditingTemplate` がある）
  - F2 で始めた時も全部を選ぶ（[Issue #1822 のコメント 8066283374](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8066283374) の選ばなかった案。F2 で今の値を少し直す時に、打った字が値を消す。WCT は F2 で末尾に置く、`DataGridTextColumn.cs` 263〜273 行目）
  - 受け付けられない値で、行の地も薄い赤にする（[コメント 8066284262](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8066284262) の選ばなかった案。どのセルが誤りかが行の色に紛れる。WCT の形、`DataGrid.xaml` 639〜660 行目）
  - 編集の途中でフォーカスが表の外へ出た時に取り消す（[コメント 8066284800](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8066284800) の選ばなかった案。ほかの欄を押しただけで、打った値が消える。WCT は確定する、`DataGrid.cs` 5782〜5788 行目）
  - Ctrl+C で今のセルの値だけを写す（[コメント 8066285312](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8066285312) の選ばなかった案。行で選ぶ表で、選んだ行を表計算ソフトへ写せない。WCT は選んだ行を写す、`DataGrid.cs` 6788〜6830 行目）
  - 編集中の欄を、セルの中の小さな欄（高さ 32 の欄を余白の内側に置く）にする（[PR #1937 のコメント 8086111458](https://github.com/YUKIKEDA/XylemUI/pull/1937#issuecomment-8086111458) の選ばなかった案 A と B。行が 32 から 44 に伸び、下の行が動く）
  - 編集中の欄を、線の無い欄にする（同じコメントの選ばなかった案 C。どのセルを編集中かが、輪だけでしか分からない）
  - 折り返して高くなった行を、編集中は 1 行の欄に合わせて縮める（[コメント 8086111827](https://github.com/YUKIKEDA/XylemUI/pull/1937#issuecomment-8086111827) の選ばなかった案。92 から 32 に縮み、下の行が上に飛ぶ）
  - ハイコントラストで、誤った値の枠を太さ 1 にする（[コメント 8086112169](https://github.com/YUKIKEDA/XylemUI/pull/1937#issuecomment-8086112169) の選ばなかった案。色が罫線と同じなので、罫線と見分けられない）
  - 編集の欄を行の高さに収める（[コメント 8066329112](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8066329112) の選ばなかった案。行の低い表で、高さ 32 の日付の選択などの欄が切れる。WCT の行は中身に合わせて伸びる、`DataGrid.cs` 1767〜1772 行目）

---

## 編集できる表のコピー（行 DG1f、Issue #2331）

Decision（2026-12-26 にオーナーが決定、[Issue #2331 のコメント 8285285821](https://github.com/YUKIKEDA/XylemUI/issues/2331#issuecomment-8285285821) と [8285307519](https://github.com/YUKIKEDA/XylemUI/issues/2331#issuecomment-8285307519) の 6 つ。設計書 §13.1「編集できる表」「表のコピー」）:
  1 行も選んでいない時は今のセルを写す。数は全部の桁を写す。値を持たない列は空のセルにし、列の `CopyText` で文字を渡せる。タブか改行のあるセルと `"` で始まるセルだけを `"` で囲む。クリップボードには文字だけを置く。動作は `text::Copy` を使う。
Reason:
  表計算に貼った時に、行と列と値が崩れない。何も起きないコピーは、前にコピーした物を気づかずに貼らせる。`text::Copy` なら、アプリの「コピー」1 つで表も文字の欄も写せる。
Rejected:
  - 1 行も選んでいない時は何もしない（WCT、`DataGrid.cs` 6797 行目。Avalonia、6098 行目）。選べない表では、いつも何も写せない
  - 数を見た目の桁で写す（AG Grid）。写した先で桁が落ちる
  - 値を持たない列を飛ばす。列の位置が画面とずれる
  - 値を持たない列を空にするだけで、`CopyText` を足さない。ボタンや絵の列の意味を、アプリが写せない
  - いつも全部のセルを囲む（Avalonia、6065〜6088 行目）。文字の編集に貼ると `"` だらけになる
  - タブと改行をそのまま写す（WCT、6352〜6362 行目）。貼った先でセルが割れる
  - タブを空白に変える（WPF の `DataGridClipboardHelper.cs`）。セルの文字が変わる
  - HTML の表も置く（WPF）。主な行き先の表計算には、文字だけで貼れる
  - 表だけの動作 `datagrid::Copy` を足す。アプリの「コピー」のメニューが、表と文字の欄で 2 つに分かれる

---

## 編集できる表の追加の機能（行 DG1g、Issue #1822）

Decision（2026-12-26 にオーナーが決定、[Issue #1822 のコメント 8088014485](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8088014485)〜[8088229631](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8088229631) の 9 つ。設計書 §13.1「編集できる表」「追加の機能」）:
  列の順は、表が要求を出してアプリの列の一覧が持つ。列は `CanMove` を持ち、偽の列はつかめないが、ほかの列の移動では一緒にずれる。行の詳細は WCT の形（3 つの見せ方、既定は選んだ行だけ）で、行のキーで覚え、Tab はセルの中の部品の後に詳細の中の部品へ進む。行ごとに直せるかは列の `CanEdit` に書く。列を隠すのは、アプリが一覧から外すことで、外れた列の並べ替えと絞り込みは解く。編集中の列が外れた時は、確定し、拒まれたら取り消す。
Reason:
  順と見えるかの正本をアプリの一覧 1 つにし、表が前もって可否を知ることで、Tab の行き先と読み上げと動きが食い違わない。TableView も順をアプリの `Columns` に書き戻し、WCT と Avalonia は列ごとの可否と行の詳細を同じ形で持つ。
Rejected:
  - 表が順のシグナルを持つ（WCT の `DisplayIndex`）。正本が 2 つになり、列を足した時の入る位置の決まりが要る
  - 列ごとの「動かせない」を持たない（TableView の形）。要求を無視された列の見出しにも「動かせる」と出る
  - `CanMove` が偽の列の位置を保つ（ほかの列が越えられない）。上流の `CanUserReorder` はつかめないだけを意味し、位置を保つ列は固定の列で書ける
  - 行の詳細を持たない（TableView）。WCT と Avalonia の表から移すアプリに足りない
  - 詳細の高さの見積もりを分ける（WCT の `RowDetailsHeightEstimate`）。XylemUI は作った行を測る
  - 詳細の中の部品へは押下だけで届く（WCT の `TabNavigation=Once`）。キーだけでは届かない
  - 編集を始める直前に取り消せる知らせ（WCT の `BeginningEdit`）。F2 では止まるのに、Tab の行き先と読み上げは編集できるセルとして扱う
  - 列に見えるかのシグナルを持つ（TableView の `Visibility`）。一覧から外すことと同じことを 2 つの方法で書ける
  - 外した列の並べ替えと絞り込みを、キーで覚えて残す。見えない列で並び、絞られている理由が画面から分からない
  - 編集中の列が外れた時、拒まれた間はその列を残す。一覧が正本という決まりとずれる

## 任意のパスの描き方（行 R5）

Decision（オーナーが決定: https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8013895594 、最大の差を測り直した後の答え: https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8082076851 ）:
  線を升に分けて GPU に渡し、シェーダで覆う割合を計算する。自分と重なる画素は 32 点を調べる（設計書 §5.0「任意のパスの API」）。
Reason:
  重ならない形の縁は、本当の面積とほとんど変わらない（最大 2/255）。重なる縁も、試作の場面では、95 % の画素が今の直線の差（9.7/255）に収まった（上限ではない。設計書 §5.0「縁の滑らかさ」の 2026-12-26 の訂正）。1 万点の折れ線で、CPU は 2.3 ms、GPU は 3.9 ms だった（試作 e96be884f、1920 × 1200、1 台の PC）。
Rejected:
  - CPU で覆う割合を作り、テクスチャに置く（重なる縁の差が、1 万点の折れ線の 95 % 点で 115/255。CPU は 5.5 ms）
  - グラデーションの色を `?:` で選ぶ（コンパイラーが単色の形でも色を計算する）。`[branch]` の分岐に入れる前と後で、GPU の時間は、曲線の図形が 0.092 ms → 0.059 ms、1 万点の線と面が 4.341 ms → 4.368 ms だった（単色、RTX 3060 Ti、5 回の中央値）。前者の 36 % の得が、後者の 0.6 % の損より大きいので、分岐を選んだ
  - 同じ形で、重なりを正しく数えるために 1 画素を 16 本の線で走査する（差は 95 % 点で 5.3/255 だが、1,000 点でも CPU が 28 ms かかり、1 フレームを超える）
  - ステンシルで塗ってから覆う（1 画素に 4 点。重ならない形の縁も、差が 95 % 点で 45〜50/255）
  - 形を CPU で三角形に分け、4 倍の MSAA のテクスチャに描く（GPUI v1.25.3 の形。`crates/gpui/src/path_builder.rs` 257〜330 行目の lyon の分割と、`crates/gpui_windows/src/directx_renderer.rs` 29 行目の `PATH_MULTISAMPLE_COUNT = 4`）。1 画素に 4 点なので、縁の濃さは 5 段階しか無い。オーナーは「GPUI・Flutter と同じ 5 段階」でなく「今の線や円と同じ」を選んだ（https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-7990362366 ）。三角形に分ける時間は測っていない。同じ 4 点の、すぐ上のステンシルの試作は、重ならない縁の差が 95 % 点で 45〜50/255 だった
  - 太い線を、中心の線からの距離で描く（重なる折れ線の差が、1,000 点の 95 % 点で 76/255）
  - 重なる画素を 16 点で調べる（GPU は 2.2 ms に減るが、差が 1 万点の 95 % 点で 15/255 になり、今の直線を超える）
  - 重なる画素を 64 点で調べる（最大の差は約 16.4/255 で、32 点の 26.8/255 より小さい。1 万点の線の GPU の時間は、32 点の 2.85 ms に対して 4.72 ms かかる。オーナーは「32 点と、置き方の直し」を選んだ。https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8082076851 ）
  - 重なる画素を 48 点で調べる（作り手の選択。直しの後の最大の差は、細い輪で 21.2/255、`EvenOdd` の星形で 19.1/255 で、32 点の 26.8 と 24.3 より小さいが、18/255 には収まらない。調べる点は 1.5 倍になる。18 に収まるのは 64 点だった。設計書 §5.0「縁の滑らかさ」）
  - 32 点を、ビットを逆にした順の列に置く（まっすぐな縁 1 本の差が、角度によって最大 31.9/255。同じ点の数で、探した並びは 18.8/255。作り手の選択）
  - 点の列をそのまま描く命令（折れ線の `DrawPolyline`、面の `FillArea`、NaN の点で線を切る決まり）と、点を減らす関数（`PointReduction.MinMax`）を持つ。使う相手はチャートだったが、オーナーがチャートを XylemUI で作らないと決めた。聞いた時の答えは「チャート系はhyperplotというライブラリを作成しているのでそれを利用するつもりです」（https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014468236 ）。ほかの用途の折れ線は、`PathBuilder` で作る
  - 任意の形の切り抜きを、描く関数の中だけに限る（子を持つ部品を切り抜けない。Flutter の `ClipPath` と Avalonia の `Visual.Clip` は、どの部品にも付けられる。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014804193 ）
  - 毎フレーム変わる形を、`Build` で毎回作る（フレームごとに確保する。Flutter の `Path` は `reset` で使い回せる。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014805048 ）
  - 切り抜いた要素自身のフォーカスの輪も、形で切る（Avalonia の既定。形によっては、キーボードで移った所が一部しか見えない。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014934154 ）
  - 要素の切り抜きを、決まった形だけにする（Avalonia の `Clip`。大きさが変わる要素では、アプリが大きさを調べて形を作り直すことになる。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014933674 ）
  - 毎フレーム変わる形を、`PathBuilder` のまま描く命令に渡す（描く・切り抜く・当たり・長さの関数に、組み立て役を受け取る版がそれぞれ要る。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014934657 ）
  - 影をぼかす層を作れない時に、CPU でぼかし直す（Skia の `GrBlurUtils.cpp` 1449〜1477 行目。CPU で作った絵にもテクスチャが要り、メモリが足りなければ同じく失敗しうる。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8086979787 ）
  - 同じ時に、影をぼかさずに描く（薄い影のはずの所に、濃い縁の形が出る。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8086979787 ）
  - 円弧を、SVG と同じ「終わりの点と半径」だけで書く（設計の最初の案。扇形を書くアプリが、終わりの点を自分で計算することになる。Flutter は `arcTo` と `arcToPoint` の両方を持つ。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016354773 ）
  - 始まりの点を決めずに引いた線を、(0, 0) から始める（Skia の `SkPathBuilder.h` 1030〜1037 行目の `ensureMove`。書き忘れると、左上から余分な線が出る。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016352923 ）
  - 間違いのある SVG の文字列を、間違いの手前まで描く（SVG の表示の決まり。書き間違いに気付けない。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016351791 ）
  - 要素の切り抜きを、`Clip` の 1 つの名前にする（決まった形と、大きさから作る形が、名前で見分けられない。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016350247 ）
  - 書きかけの輪郭と円弧をつなぐかどうかを、引数で選ぶ（Flutter 3.47.8 の `painting.dart` 3003 行目の `forceMoveTo`。離したい時は `MoveTo` を先に書けば足りる。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016661388 ）
  - 長さと位置を、輪郭ごとに分けて数える（Flutter 3.47.8 の `painting.dart` 3604〜3608 行目の `PathMetric`。輪郭が 1 つの形でも、輪郭を選ぶ手間が要る。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016660487 ）
  - 長さの範囲の外の位置に、端の点を返す（Flutter 3.47.8 の `painting.dart` 3714 行目。計算の間違いに気付けない。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016660951 ）
  - 波線の周期を、太さによらず 6 px で一定にする（Chromium のつづりの誤りの波線、`text_decoration_info.cc` 136〜137 行目。太い線では波が潰れる。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016646448 ）
  - 切り抜いた要素の読み上げの矩形を、形を囲む矩形まで縮める（小さな形では、枠も小さくなる。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016646898 ）
  - 切り抜きの形を書き直すだけで描き直す（形が、使っている要素を覚えることになる。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016662333 ）
  - 形の組み立てを、`Open` で書き始める（Avalonia 12.1.4 の `StreamGeometry.cs` 59 行目。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016691810 ）
  - 切り抜きの層を作れない時に、中の絵を描かない（中身が消える。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016085760 ）
  - 型の名前を `Path` にする（`System.IO.Path` とぶつかる）、`VectorPath` にする（https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-7991789342 ）
  - パスのシェーダの用意が終わるまでの約 1 秒も、大きい形の重なる画素を 32 点で調べて正確に塗る（1,000 点の線で 12.3〜12.8 ms、95 % 点で 18.0 ms まで。軽い塗り方は 3.3〜3.4 ms。Core i7-1065G7 の PC、3 回。軽い塗り方では、線が自分と重なる縁が、その間だけ少し濃く見える。オーナーが決定、https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8110967638 ）
  - パスのシェーダの用意ができたかを、1 画素の試し描きと問い合わせで調べる（作り手の選択。同じ PC で、試し描きの呼び出し自体が 125〜131 ms 止まった。代わりに 1 秒待つ）

---

## 形どうしの計算と変換（行 R15、Issue #1743）

Decision（オーナーが決定: https://github.com/YUKIKEDA/XylemUI/issues/1743#issuecomment-8296908822 、名前: https://github.com/YUKIKEDA/XylemUI/issues/1743#issuecomment-8296982488 ）:
  2 つの形から `Combine` で 1 つの形を作る。計算は、合わせる・重なりだけ・引く・重なりを除く、の 4 つで、`PathOperation` の値で渡す。結果は曲線のまま残す。形の変換 `Transform` も持つ。どちらにも、前に作った形へ書き直す `Into` の付くメソッドを持つ（設計書 §5.0「形どうしの計算と変換」）。
Reason:
  図形を編集するアプリは、合わせた形の輪郭に線を引き、後から拡大する。曲線のままなら、拡大しても滑らかである。ドラッグの間は形が毎フレーム変わるので、行 R5 の「毎フレーム変わる形を確保 0 で描く」に、計算の結果も入れる。計算の種類を値で渡すと、使う人が選んだ計算をそのまま渡せる。Flutter 3.47.8 の `Path.combine`（`painting.dart` 3157 行目）と Avalonia 12.1.4 の `CombinedGeometry` も、種類を列挙型で受け取る。
Rejected:
  - 計算ごとにメソッドを分ける（`Union`・`Intersect`・`Except`・`Xor` と、それぞれの `Into`）。種類を選ばせるアプリに分岐が要り、メソッドが 8 つになる
  - 計算を、合わせる・重なりだけ・引く、の 3 つにする。重なりを除く計算は、Flutter・Avalonia・WPF・Win2D のどれにもある
  - 結果を短い直線に替える。後から拡大すると角が見える
  - 結果をいつも新しい形にする。毎フレーム変わる形で、フレームごとに確保する
  - 変換を別の行にする。ずらした形どうしを合わせるアプリが、全部の点を計算し直すことになる
  - Flutter の `reverseDifference`（2 つ目から 1 つ目を引く）を持つ。2 つの形を入れ替えれば同じ結果になる（導いた）

## ジェスチャーとスクロールする箱の拡大（行 I2）

Decision（Issue #1803 の Grill。2026-12-23 と 2026-12-24 にオーナーが 15 個とも推奨の案を選んで決定）:
  長押しはタッチとペンだけで、成立した後の動きも知らせ、`ContextMenu` を開く。2 本の指のピンチとタッチパッドのピンチは同じイベントで届け、回した角度も持つ。スクロールとピンチは、閾値を先に超えた方にする。拡大はスクロールする箱の `.Zoom(下限, 上限)` で付け、倍率は `ScrollState` が持つ。Ctrl のホイールと Ctrl+プラス・Ctrl+マイナス・Ctrl+0 で拡大する。キーは決まった段の表で上げ下げする。2 本目の指が下りたら、移動と拡大を一緒に行い、中身は指の中心に付いて動く。指を離した後も拡大は勢いで続く。ドラッグもメニューもある物は、さらに 500 ms 動かなければメニューを開く。UIA の Zoom は上流の AccessKit を待つ（設計書 §7「ジェスチャー」）。
Reason:
  Flutter と WinUI が同じ形を持ち、決定ごとに読んだ行を §7 に書いた。`PointerInput` は 64 バイトに保つ（行 I1c と同じ理由）ので、タッチパッドのピンチの量は今の `Delta` に入れる。
Rejected:
  - 長押しの後に動いたら取り消す（Avalonia は Holding の後に 4 px で Canceled、`Gestures.cs` 160〜182 行目。GTK もドラッグの閾値で終える。長押しの後に動かす使い方ができない）
  - 長押しではメニューを開かず、アプリが長押しのイベントで開く（Avalonia の `Control` の形、`Control.cs` 467〜478 行目。タッチで右クリックのメニューが出ない）
  - マウスのボタンの押しっぱなしでも長押しを出す（Avalonia の `IsHoldWithMouseEnabled` の既定は false、`InputElement.Gestures.cs` 20 行目）
  - タッチパッドのピンチと画面のピンチを別のイベントにする（GPUI と Avalonia の形。アプリが同じ拡大を 2 回書く）
  - 2 本目の指が下りたらすぐ拡大にする（2 本の指でのスクロールができなくなる）
  - 操作の全体を、先に閾値を超えた方だけにする（#1817 の最初の形。始まったスクロールに 2 本目の指が加わってもピンチにせず、タッチパッドは倍率とパンのどちらか一方だけを配った。Flutter の認識器は指が増えると始め直し（`scale.dart` 677〜680 行目）、Chromium はスクロールの中でピンチを始め（`gesture_provider.cc` 278〜284 行目）、WinUI は位置と拡大を 1 つの source に入れる。写真を見る所で、移動しながらの拡大ができない）
  - ドラッグもメニューもある物で、動かさずに離した時にメニューを開く（Avalonia の Holding の後の RightTapped、`Gestures.cs` 127〜131 行目。指を当てたままメニューが出ない）
  - 指を離したら拡大を止める（#1817 の最初の形。Flutter の `InteractiveViewer` は倍率を流す、`interactive_viewer.dart` 855〜876 行目）
  - Ctrl+プラスと Ctrl+マイナスを、1 回ごとに 1.25 倍と 1/1.25 倍にする（#1817 の最初の形。読んだ実装に例が無い。Chromium は段の表、`page_zoom.cc` 13〜15 行目）
  - 拡大を専用の部品にする（Flutter の `InteractiveViewer` の形。スクロールと拡大の範囲と位置を 2 つの箱で合わせる手間が要る）
  - 拡大のオンとオフと、下限・上限を別の値にする（WinUI の `ZoomMode`・`MinZoomFactor`・`MaxZoomFactor`。1 つの修飾子で足りる）
  - Ctrl が無くてもホイールで拡大する（Flutter の `InteractiveViewer`、`interactive_viewer.dart` 930〜936 行目。拡大できる箱がホイールでスクロールできなくなる）
  - 回す角度を知らせない（Flutter・Avalonia・GTK はどれも知らせる）
  - 拡大のキーを付けず、アプリがボタンを置く（WinUI の `ScrollView` の形。2 本の指の操作に、1 本やキーの代わりが無くなる。WCAG 2.5.1・2.1.1）
  - XylemUI が AccessKit を直して同梱し、UIA の Zoom を今出す（同梱の AccessKit に拡大の操作も Transform のパターンも無い。直すには Rust のツールチェーンが要り、release の zip から取る今の決定、設計書 §4 の「取り込み方」を変える）
  - タッチパッドのピンチの倍率と角度に `PointerInput` の欄を足す（72 バイトになり、NativeAOT のコピーが Memmove の呼び出しになる。`docs/benchmarks/i1a-touch-pen.md`）

---

## コードの欄と Markdown の表示の操作（行 DV1、Issue #1841）

Decision（2026-12-23 にオーナーが決定、[Issue #1841 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1841#issuecomment-8014119146) ほか 7 つ。設計書 §13.1「文書とコードの表示」）:
  色分けは、アプリが 1 行ずつ渡す形で書く。コードの欄の Tab は字下げで、Ctrl+M で切り替える。検索の欄は部品が持つ。文書の Ctrl+C は見えている文字を写す。Markdown は Markdig で読み、よく使う HTML のタグだけを効かせる。20 MB か 30 万行を超えたら色分けをやめる。コピーのボタンは乗せた時だけ出す。

Reason:
  1 行ずつなら、1 打の後に計算し直すのは、状態が元に戻る行までで済む。検索やコピーを部品が持てば、アプリごとに作り直さない。CommonMark の細かい決まりを自分で追わずに済み、Markdig の型を公開の API に出さないので後で替えられる。

Rejected:
  - 色分けを全体を 1 度に渡す形（zed の形）。1 打ごとに全体を読む道具が要る。文法の全体を読む口は行 CE1 で別に決める
  - コードの欄でも Tab で次の部品へ移る。字下げに別のキーが要り、コードを書く人の手が止まる
  - 検索の欄をアプリに任せる。見つけた所の印と件数を、アプリごとに作ることになる
  - Ctrl+C で元の Markdown を写す。見えていない記号が貼られる。右クリックの別の命令で写せる
  - Markdown の読み取りを自分で書く。仕様の例だけで 652 個あり、表などの追加の記法も保守し続ける
  - HTML のタグを全部、文字のまま見せる。普通の readme が崩れて見える
  - どの大きさでも色を付ける。末尾の色は、そこまでの全部の行を計算し終えるまで出ない
  - コピーのボタンをいつも出す。短いコードの右端に重なる

Decision（2026-12-24 にオーナーが決定、[PR #1859 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1859#issuecomment-8018335735) ほか 7 つ。設計書 §13.1「文書とコードの表示」）:
  部品の名前は `CodeField` と `DocumentView`、Markdown を読む機能は別のパッケージ `XylemUI.Markdown` に入れる。長い行は既定で折り返さず横にスクロールし、10,000 文字の先は描かずに「…」を出す。行番号は既定で出す。文書のリンクは、既定では Web とメールだけを開く。段落の間は改行 1 つで写す。画像はアプリが渡す。

Reason:
  Markdown を使わないアプリに Markdig への依存が付かない。外から来た文書を開いただけでは、外と通信せず、手元のファイルやほかのアプリも開かない。長い行と行番号の既定は zed と同じで、アプリが変えられる。

Rejected:
  - Markdown を今の XylemUI の中に入れる。使わないアプリにも依存が付く
  - 長い行を既定で折り返す。zed と VS Code の既定と違う
  - 10,000 文字を超えた行も全部描く。圧縮した JSON の 1 行で描画が重くなる
  - リンクを何も開かない、またはすべて開く。前は、普通のリンクにもアプリのコードが要る。後は、文書が手元のファイルやほかのアプリを開ける
  - 段落の間に空の行を入れて写す。貼った文字に空の行が増える
  - 部品が画像を自分で読む。文書を開いただけで外と通信する
  - `CodeEditor` と `MarkdownView` の名前。`CodeEditor` は、行 CE1 の本格的なコードエディタとぶつかる

Decision（2026-12-26 にオーナーが決定、[Issue #2076 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2076#issuecomment-8092631445)と[次のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2076#issuecomment-8092722136)。設計書 §13.1「Markdown」）:
  `MarkdownDocument` のコンストラクタは、10,000 文字までをその場で読み、長い文は背景で読む。「Markdown としてコピー」は文書の形から選んだ範囲だけを書き、切った記号は端で閉じる。段落の中の改行 1 つは空白で見せ、コンストラクタの引数 `softBreaksAsLineBreaks: true` で改行にする。`InlineImage` に省略できる `Width` と `Height` を足し、HTML の img から読む。

Reason:
  短い文は 1 フレーム目から中身が出てちらつかず、長い文でも画面が止まらない（1 万文字で約 0.65 ms、100 万文字で約 230 ms）。選んだ文字だけに記号が付くので、貼った先で崩れない。空白の既定は CommonMark の HTML の見え方と同じで、flutter_markdown 0.7.6 も同じ既定を持ち、設定で改行にできる。大きさを文書の形が持てば、HTML で書いた大きさが効く。

Rejected:
  - いつもその場で読む。100 万文字では約 230 ms 画面が止まる
  - いつも背景で読む（前の設計）。短い文でも、表示した直後の 1 フレームは中身が空になる
  - 元の Markdown をそのまま切り取る。「**とても大事**」の「大事」が「大事**」になり、貼った先で崩れる
  - 選んだ範囲がかかるブロックの全体を写す。記号は割れないが、選んでいない文も入る
  - 改行 1 つをいつも空白で見せる。チャットの UI で、打った改行が消える
  - 改行 1 つをいつも改行で見せる。CommonMark の普通の見え方と違い、元の文の折り返しがそのまま出る
  - 設定の名前 `softLineBreak`（flutter_markdown の名前）。true が何を意味するか名前で分からない
  - 設定を列挙型 `SoftBreak` にする。2 つしか値の無い型が増える
  - HTML の img の width と height を今は読まない。HTML で書いた大きさが効かない

Decision（2026-12-26 にオーナーが決定、[Issue #2076 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2076#issuecomment-8093900055)。設計書 §13.1「Markdown」）:
  `LinkClicked` を渡さない時、「#見出し」のリンクはその見出しへ移り、見出しの名前と同じ名前の扱いは GitHub に合わせる。大きさの書いてある画像は読み終わる前から場所を空け、片方だけの大きさは縦横の比から決め、単位は HTML の width と同じにする。「Markdown としてコピー」は元の記号で書く。読み終わりを知らせる公開の口は足さない。

Reason:
  README の目次のリンクが、アプリのコードなしで動く。GitHub で書いた README のリンクが、そのまま合う。先に場所を空ければ、画像が読めた時に下の文がずれない。読み終わりは `Document.Version` で分かる。

Rejected:
  - 「#見出し」のリンクを、既定では何もしない。目次のリンクごとにアプリのコードが要る
  - 見出しの名前を XylemUI の決まりで作る（たとえば記号を残す）。GitHub で書いた README の目次のリンクが合わなくなる
  - 同じ名前の見出しを、文書の最初の 1 つにだけ結ぶ。2 つ目からの見出しへのリンクが作れない
  - 画像が読めてから場所を取る。読めた時に、下の文がずれる
  - 読み終わりを知らせる `Task` や signal を公開で足す。`Document.Version` と同じことを知らせる口が 2 つになる

Decision（2026-12-26 にオーナーが決定、[Issue #2076 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2076#issuecomment-8093985182)。設計書 §13.1「Markdown」）:
  「#見出し」のリンクで移る時は、見出しの上の端を見えている範囲の上の端に、アニメーションなしで合わせる。フォーカスは見出しへ移し、見出しは Tab の順には入れない。

Reason:
  移った先の見出しが、いつも同じ所に出る。ブラウザーも、文書の中のリンクで読み始めの位置を移すので、スクリーンリーダーの利用者が移った先から読み続けられる。

Rejected:
  - 見出しを見えている範囲の真ん中に出す。見出しの前の文が見えるが、見出しの後の本文が半分しか見えない
  - スクロールにアニメーションを付ける。長い文書では、移るまでに時間がかかる
  - フォーカスを動かさない。スクリーンリーダーは、リンクの所から読み続け、移った先の見出しを読まない
  - 見出しを Tab の順に入れる。Tab で、文書のすべての見出しを通ることになる

Decision（2026-12-27 にオーナーが決定、[Issue #2076 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2076#issuecomment-8118160291)。設計書 §13.1「Markdown としてコピー」）:
  「Markdown としてコピー」は、大きさ（`Width` と `Height`）を持つ画像を `<img src alt width height>` で書く。大きさの無い画像は `![代わりの文字](番地)` のままである。

Reason:
  画像の大きさは HTML の img からしか来ないので、HTML で書き戻せば、元の文の大きさが残り、読み直すと同じ文書になる。Markdown の画像の書き方には大きさを書く所が無く、標準の書き方で大きさを残せるのは `<img>` だけである。Typora も、大きさを変えた画像を `<img>` で書く。

Rejected:
  - いつも `![代わりの文字](番地)` で書き、大きさを捨てる（prosemirror-markdown の `src/to_markdown.ts` と turndown の `src/commonmark-rules.js` の形）。どこに貼っても画像として出るが、読み直すと画像はもとの大きさで出る
  - super_editor の `![代わりの文字](番地 =幅x高さ)` で書く（`super_editor_markdown` の `document_to_markdown_serializer.dart`）。ほかの Markdown のアプリはこの形を読めない

---

## 予定表の表示と操作（行 SC1、Issue #1915）

Decision（2026-12-25 にオーナーが決定、[Issue #1915 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1915#issuecomment-8069019453) ほか 14。設計書 §13.1「予定表」）:
  日・週・月に、平日だけの週と好きな日数を足す。重なる予定は横に等分する。月のマスに入りきらない予定は、「他 N 件」を押すと吹き出しで見せる。入力の画面は標準の物を用意し、アプリの画面に替えられる。1 回で選び、2 回か Enter で開く。空いた時間をなぞると入力の画面を開く。ドラッグは、間と離した時の両方で断れる。長さは始まりと終わりの両方の端で変えられる。今の時刻の線は初めから出す。予定の時刻は画面に出す時刻で渡す。繰り返しの予定は 1 回ずつ受け、決まりはアプリが持つ。終日の予定の段はいつも出し、5 行まで見せる。開いた時は 6 時を上の端に置く。予定を動かす専用のキーは持たない。タイムラインは別の行（SC6）にする。

Reason:
  日の数だけが違う表示は同じ格子で出せ、狭い窓でも読める。等分なら、どの予定も全体が見え、押せる。予定の型の全部を標準の画面で直せるので、アプリが画面を作らなくても編集が終わる。先に分かる断りは離す前に見せ、保存の失敗のように後で分かる断りは離した後に戻す。日付と時刻の部品も時間帯を持たない時刻を使うので、入力の画面とそのままつながる。アプリは見えている範囲の予定を渡すので、部品が決まりを広げなくてよい。

Rejected:
  - 日・週・月だけにする。土日を省いて 1 日の幅を広げることも、狭い窓で 3 日を見ることもできない
  - 予定の一覧の表示も足す。時間の格子とは別の見せ方である
  - 重なる予定を少しずらして重ねる（FullCalendar の既定、`timegrid/index.ts` の `slotEventOverlap: true`）。題名は長く読めるが、後ろの予定の一部が隠れる
  - 「他 N 件」で日の表示へ移る。月の全体が見えなくなる
  - 週の行を高くして全部出す。予定の多い日が 1 つあるだけで、ほかの週が画面の外へ出る
  - 入力の画面をアプリに任せる（FullCalendar の形）。アプリが作るまで、題名を入れられない
  - 1 回押すと入力の画面を開く。予定を選ぶだけのことができず、押し間違えるたびに画面が開く
  - 空いた時間をなぞっても選ぶだけにする。予定を作るのに、もう 1 度の操作が要る
  - 離した時だけ断る。休みの日のように先に分かることも、離すまで分からない
  - 終わりの端だけで長さを変える（FullCalendar の既定）。30 分早く始めるのに、動かしてから長さを直すことになる
  - 今の時刻の線を初めは出さない（FullCalendar の既定）。開いた時に、今がどこかを探すことになる
  - 予定ごとに時間帯の ID を持つ（Syncfusion の Flutter 用の形）。`InvariantGlobalization` では Windows の ID と IANA の ID を変換できず、OS をまたぐアプリに対応表の同梱が要る
  - 繰り返しの決まりを予定に持ち、部品が広げる（Syncfusion の Flutter 用の形）。広げた予定を返すサーバーを使うアプリには、二重の仕組みになる。決まりの入力は、下の「予定表の繰り返し」で決めた
  - 終日の予定を全部見せる。終日の予定が多い週では、段が時刻の格子を狭くする
  - 開いた時に今の時刻の少し前を見せる。開く時刻で見える範囲が変わり、朝の予定が隠れることがある
  - 選んだ予定を Alt+矢印で動かす。上流に見つからず、入力の画面から同じ変更ができる
  - タイムラインをこの行で出す。部屋や担当者ごとに行を分ける見せ方で、今の予定の型は部屋や担当者を持たない
  - 高さの無い場所で、時間の格子を 0 にする（2026-12-26 にオーナーが却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8084160593)）。見出しと終日の段だけが出て、時間が見えない。`samples/Schedule` で実際に起き、NVDA のテストが落ちるまで気付かなかった
  - 今の時刻の線に縁を付けない（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8083237494)。FullCalendar は縁を付けない）。選んで塗った予定が線と同じ色だと、線が消えて見える
  - 上の棒を初めは出さない（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8083237083)）。アプリが棒を作るまで、週を移れない
  - 予定 1 件ごとに Tab で止まる（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8085191856)）。FullCalendar（v7.2.0 の `util/dom-event.ts` 98〜100 行目）と Syncfusion（339cdc24 の `views/calendar_view.dart` 5157〜5172 行目）の形である。予定 500 件の週を抜けるまでに 500 回押す。ARIA APG も、組になった部品の中は矢印で動く形を勧める
  - 矢印で動くだけでは選ばず、Space で選ぶ（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8085192272)）。FullCalendar は、フォーカスでは何もせず、Enter か Space で `eventClick` を呼ぶ（`util/dom-event.ts` 101〜106 行目）。Syncfusion は、キーで移った予定を選んだ状態にする（`views/calendar_view.dart` 5216〜5254 行目）。Space で選ぶと、`Selected` につないだ詳細の欄が、今いる予定とずれる
  - 予定の上の左右の矢印で、前か次の日のマスへ動く（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8085192799)）。Syncfusion の形である（`views/calendar_view.dart` 5519〜5525・5569〜5572 行目）。予定から予定へ、矢印だけで日をまたげない
  - 終日と指定した予定だけを終日の段に描く（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8085193261)）。FullCalendar の形である（`timegrid/AllDaySplitter.ts` 22〜31 行目）。何日も続く予定が、格子の縦いっぱいの箱になる。Syncfusion は 24 時間で分ける（`appointment_engine/appointment_helper.dart` 81〜93 行目）
  - ハイコントラストの選んだ予定を、塗らずに太い枠で示す（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8085126917)）。右上の「週」は塗って選択を示すので、1 つの画面で示し方が 2 つになる
  - 1 マスの初めの値を 60 分にする（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8085804002)）。Syncfusion の初めの値である（`settings/time_slot_view_settings.dart` 65 行目）。30 分の予定を、押すだけでは作れない
  - 短い予定を、実際の長さの高さで描く（同じ日に却下、[PR #1940](https://github.com/YUKIKEDA/XylemUI/pull/1940#issuecomment-8085804374)）。Syncfusion の初めの形である。5 分の予定が高さ 4 になり、題名が読めず、押せない
  - ドラッグ、開く、消すための関数の名前に On を付ける（2026-12-26 に却下、[PR #1965](https://github.com/YUKIKEDA/XylemUI/pull/1965#issuecomment-8086171294)、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8086171712)）。`Change`・`CanChange`・`Delete`・`OpenEditor` にする。FullCalendar の同じ働きの名前も、`eventAllow` や `eventRemove` で、On が付かない（`options.ts` 876・2290 行目）
  - 日をまたいでなぞった時に、最初の日だけを選ぶ（2026-12-26 に却下、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8086172071)）。日をまたぐ予定を、なぞって作れない
  - 動かせない予定（`ReadOnly`）の 2 回押しと Enter で、何もしない（同じ日に却下、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8086172492)）。予定の中身を見る画面を、アプリが出せない
  - なぞりが終日の段と時間の格子の境を越えた時に、1 つの範囲につなぐ（同じ日に却下、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8086296156)）。FullCalendar の形である（`interactions/DateSelecting.ts` 131〜180 行目）
  - なぞっている範囲に時刻を書かない（同じ日に却下、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8086296511)）。FullCalendar の初めの形である（`timegrid/components/TimeGridCol.tsx` 67〜72 行目）
  - 離した後も範囲の色を残す（同じ日に却下、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8086296837)）。FullCalendar は、次にほかの所を押すまで残す（`interactions/UnselectAuto.ts` 46〜62 行目）
  - Shift と矢印が見えている日の端まで来たら、次の週へ進む（同じ日に却下、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8086329363)）
  - 予定を Delete で消した後、フォーカスを消した時刻のマスへ移す（同じ日に却下、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8086329711)）。続けて次の予定へ動くのに、もう 1 度 Tab が要る
  - ドラッグの間、元の場所の予定を隠す（同じ日に却下、[PR #1965](https://github.com/YUKIKEDA/XylemUI/pull/1965#issuecomment-8086295861)）。FullCalendar の形である（`timegrid/components/TimeGridCol.tsx` 245〜257 行目）。どこから動かしているかが見えなくなる
  - ドラッグで端として働く幅を 50 にする（同じ日に却下、[PR #1965](https://github.com/YUKIKEDA/XylemUI/pull/1965#issuecomment-8086328594)）。FullCalendar の自動スクロールの幅である（`dnd/AutoScroller.ts` 27 行目）
  - 時刻のある予定を終日の段へ上げた時に、日数を保つ（同じ日に却下、[PR #1965](https://github.com/YUKIKEDA/XylemUI/pull/1965#issuecomment-8086328986)）。FullCalendar では、`allDayMaintainDuration` を選んだ時の形である
  - 長さを変える端の幅を、低い予定でも 6 のままにする（同じ日に却下、[PR #1965](https://github.com/YUKIKEDA/XylemUI/pull/1965#issuecomment-8087345130)）。低い予定では、動かすためにつかむ所が狭くなる
  - 指でも、マウスと同じ端の帯で長さを変える（同じ日に却下、[PR #1965](https://github.com/YUKIKEDA/XylemUI/pull/1965#issuecomment-8087345427)）。指には帯が狭い
  - 終日の予定を時間の格子へ下ろした時に、1 マスの長さにする（同じ日に却下、[PR #1966](https://github.com/YUKIKEDA/XylemUI/pull/1966#issuecomment-8087344836)）。FullCalendar の初めの値も 1 時間である（`options.ts` 2193 行目）

---

## 予定表のタイムライン（行 SC6、Issue #2030）

Decision（2026-12-26 にオーナーがセッションで、33 の問いのすべてに推奨の案を選んで決定。記録は [Issue #2030](https://github.com/YUKIKEDA/XylemUI/issues/2030) のコメントに 1 問ずつある。設計書 §13.1「予定表のタイムライン」）:
  日・週・平日だけの週・月の 4 つを出す。1 つの予定を 2 つ以上の行に出せ、重なる予定は行を高くして積む。行はまとめて畳め、左の欄は列を分ける。ドラッグでは、つかんだ行の人だけが替わる。PageDown は行を 1 画面分、Alt+PageDown は期間を移す。

Reason:
  空きと重なりを見渡す表示なので、予定を隠さず、低くもしない。1 つの予定を何人もが持つので、触っていない人が黙って外れる動きを避けた。

Rejected:
  - 日と週だけを出す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088252726)）。休暇や客室のような長い予定の間の空きを、1 画面で見られない
  - 1 つの予定を 1 行にだけ出す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088253995)）。2 人の打ち合わせが、1 人の行で空きに見える
  - 行の高さを変えず、重なる予定を低くする（Syncfusion の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088254644)）。重なりが多い行で題名が読めない
  - 行をまとめない（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088255854)）。階やチームの多いアプリで、行を探しにくい
  - 左の欄を 1 つだけにする（Syncfusion の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088256568)）。定員や階を、名前の文字に混ぜて書くことになる
  - 割り当ての無い予定を出さない（Syncfusion の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088256948)）。担当者を決め忘れた予定に、気づけない
  - 行をまたぐ移動を、別に許した時だけにする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088257254)）。移せない相手は `CanChange` で断れる
  - 担当者を横に並べる日の表示を足さない（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088257589)）。行 SC10 で足す
  - 移した時に、参加者を落とした行の 1 人にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088352092)）。触っていない人が外れる
  - 畳んだ行に、名前と行の数だけを出す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088352406)）。空きを知るのに、開くことになる
  - 1 時間を 120 にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088352750)）、月の 1 日を 160 にする（Syncfusion の値。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088353120)）。題名は読めるが、1 日や 1 か月が 1 画面に入らない
  - 終日の予定を、時刻のある予定の下に置く（Syncfusion の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088407032)）。重なりの数で帯の位置が変わる
  - 題名を始まりと一緒に外へ出す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088407429)）。長い予定の途中で、名前の無い帯だけが見える
  - PageDown で期間を移す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088407823)）。300 行を、キーで 1 行ずつしか動けない
  - 行の読み上げを、名前と件数だけにする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088408178)）。画面に見える定員や階が、読み上げでは分からない
  - 押した箱だけを選んだ見た目にする（Syncfusion の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088465379)）。選んだのは 1 つの予定である
  - もう参加している人の行へ落とすと、つかんだ人が外れる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088465730)）。落とす行を間違えた時に、参加者が減ったことに気づきにくい
  - 「割り当てなし」へ落とすと、全員が外れる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088466081)）。触っていない人が外れる
  - 広い窓で右を空けておく（Syncfusion の初めの設定。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088466377)）
  - 初めから 5 件で積むのを止める（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088473208)）。6 件目からが、押すまで見えない
  - 期間を移すキーを Ctrl+矢印にする（Syncfusion の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088473520)）。文字の欄では、単語ごとの移動である
  - 行の ID を、予定の `Key` と同じ型にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088473864)）。予定と部屋で ID の型が違うアプリは、どちらかを変えることになる
  - 月で、時刻のある予定を時間どおりの幅で描く（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088601916)）。1 時間の予定が幅 1.7 になり、押せない
  - 週の表示を、週の初めの日から見せる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088602262)）。金曜に開いても、月曜が見える
  - 一覧に無い ID だけを持つ予定を出さない（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088602576)）。行を消した時に、予定が黙って見えなくなる
  - 上下の矢印で、まとまりの見出しも通る（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088602938)）。マスを動く途中で、時刻の位置を見失う
  - 行の一覧を渡さない時に、空の表示にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088603302)）。行を用意するまで、予定が見えない
  - まとまりに入らない行を、まとまりの下に置く（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088603641)）。最後のまとまりの続きに見える
  - 使う人が左の欄の幅を引いて変えられる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088604196)）。幅はアプリが決める
  - 標準の入力の画面に、行を選ぶ欄を足さない（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088604601)）。使う人が 2 人目を足せない
  - 行の長さの関数を `ItemExtentBuilder` と呼ぶ（Flutter の名前。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088620812)）。返すのは長さだけで、何も作らない
  - 行を Row と呼ぶ（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088474224)）。担当者を横に並べる表示では、行ではなく列になる

---

## 予定表の列の表示（行 SC10、Issue #2128）

Decision（2026-12-26 にオーナーがセッションで決定。[問い 1〜4 の答え](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8099263223)、[問い 5〜8 の答え](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8099324564)、[残りの答え](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8099357443)）:
  日・好きな日数・平日・週で出す。2 日以上では日を先に並べ、アプリが逆にできる。列の下限の幅は 120 で、まとまりは見出しを出して畳める。見出しには名前と `ResourceColumns` の項目を出す。PageDown は人を 1 画面分動かし、ドラッグを左右の端で止めると、横へ送ってから期間を移す。

Reason:
  同じ時間の人どうしを比べる表示なので、比べる列を隣に置き、予定が 2 件重なっても 1 件に 60 残る幅にした。

Rejected:
  - 日だけで出す。週を見るには、時間が横のタイムラインに替えることになる
  - 初めは人を先に並べる（FullCalendar と Syncfusion の MAUI 用の初めの形）。同じ日の 2 人が離れる。1 人の 1 週間は、`ResourcesFirst` で続けて見られる
  - 下限の幅を 80 にする。2 件重なると、題名がほとんど読めない（計算）
  - まとまりの見出しだけを出し、畳めない。見ないまとまりが、横のスクロールに残る
  - PageDown で期間を移す。離れた人へ、矢印で 1 列ずつしか動けない
  - 左右の端では横へスクロールするだけにする。ほかの日へ移すのに、入力の画面で日付を直すことになる
  - 見出しに名前だけを出す。部屋を条件で選ぶ時に、タイムラインへ切り替えることになる
  - 「担当者（日）」と呼ぶ。会議室のアプリでは合わない
  - 週の「割り当てなし」の列を、当たる予定のある日にだけ出す。日ごとに人の並びがずれる
  - 週で、押した日のまとまりだけを畳む。タイムラインと同じ `CollapsedGroups` では表せない
  - 表示を `WeekByResource` の形で呼ぶ。`TimelineWeek` と語の順が逆になる

---

## 予定表の列の表示のドラッグ（行 SC12、Issue #2030）

Decision（2027-01-02 にオーナーがセッションで決定。[問い 1・2 の答え](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8296862210)、[問い 3・4 の答え](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8296885764)、[細かい 4 点の答え](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8296983127)。設計書 §13.1「予定表の列の表示」の「ドラッグ」）:
  置き先の形は、ポインタのある列だけに出す。端で次の期間へ送った後も、横の位置を保つ。畳んだまとまりは、予定を持ったまま止めても開かない。「割り当てなし」の列は、ドラッグの間だけ足すことをしない。隅では縦と横が一緒にスクロールし、次の期間への 1 秒は横が止まってから数える。なぞる間は、次の期間へ送らない。指のつまみは、長押しした箱にだけ出す。ドラッグの間に列が変わったら、ポインタの下の列で置き先を決め直す。

Reason:
  ドラッグの間に列の並びを動かさない。列がずれると、ポインタの下の人が変わり、違う人へ落とすことがある。

Rejected:
  - 2 人以上の予定で、全員の列に置き先の形を出す。ほかの人の側の重なりは見えるが、その人の列が画面の外なら見えない。タイムラインとも違う形になる
  - 次の期間へ送った後に、その初めの日を見せる。日曜から月曜へは続けて進めるが、ポインタの下の人と曜日が変わる
  - 畳んだまとまりの上で 1 秒止めると開く。通りがかりに止まっただけで開き、列がずれる
  - 「割り当てなし」の列を、ドラッグの間だけ出す。ドラッグで担当を外せるが、つかんだ時に全部の列がずれる

---

## 予定表の繰り返し（行 SC7、Issue #2039）

Decision（2026-12-26 にオーナーがセッションで、3 巡の問いと、設計の PR の問いのすべてに推奨の案を選んで決定。記録は [Issue #2039](https://github.com/YUKIKEDA/XylemUI/issues/2039) と [PR #2051](https://github.com/YUKIKEDA/XylemUI/pull/2051) のコメントにある。設計書 §13.1「予定表の繰り返し」）:
  決まりは C# の型で持ち、`RRULE` の文字と行き来できる。決まりから日付を出す計算と、「これ以降」で決まりを分ける計算を XylemUI が持つ。変更が「この回だけ」「これ以降」「全部」のどれに効くかは、XylemUI が聞く。決まりを入れる欄は、標準の入力の画面の中と、単独の部品の両方で出す。

Reason:
  決まりを入れられても日付が出せないと、予定表に何も出ない。計算と画面が同じ型を使えば、選んだ決まりと出る日付が食い違わない。予定を 1 回ずつ受ける形は変えないので、日付を返すサーバーを使うアプリは、何も足さずに済む。

Rejected:
  - 日付を出す計算を用意しない（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089462038)）。アプリがほかのライブラリを足すまで、入れた決まりが予定表に出ない
  - どの回を変えるかをアプリが聞く（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089462493)）。画面、文言、キー、読み上げをアプリごとに作ることになる
  - 毎月と毎年の日を日付だけで決める（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089462836)）。「第 2 水曜の定例」を入れられない
  - 1 か月に 2 日以上を選べる欄にする（同じ問い）。予定を 2 つ作れば表せる。読んだ決まりの日付は出す
  - 終わり方をなしと日付だけにする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089463242)）。「全 10 回」で、使う人が最後の日を数えることになる
  - 決まりを C# の型だけで渡す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089463638)）。`RRULE` でやり取りする相手がいるアプリが、変換を書くことになる
  - 決まりを文字だけで渡す（同じ問い）。書き間違いが、動かすまで分からない
  - 決まりを、重ねて開く別の画面で入れる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089463979)）。決まりを入れる間、始まりの日が隠れる
  - 決まりの欄を標準の画面の中だけで使う（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089464279)）。場所の欄を足したいアプリが、決まりの欄も作り直すことになる
  - 範囲を「この回だけ」と「全部」の 2 つにする（クラシックの Outlook の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089604599)）。来月から時刻を変えると、過ぎた回まで変わる
  - 範囲を、保存を押した後に聞く（Google カレンダーの形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089605035)）。決まりを直した後に「この回だけ」を選べず、直した物で選べる範囲が変わる
  - 開いた画面の上で範囲を切り替える（同じ問い）。気づかずに 1 回だけを直すことがある
  - ドラッグでは聞かず、その回だけを動かす（Syncfusion の Flutter 用の形、`views/calendar_view.dart` 2502〜2545 行目。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089605439)）。全部を動かしたつもりの人が、1 回しか動いていないことに気づきにくい
  - 31 日の無い月では、最後の日に出す（Exchange の文書「DayOfMonth」の形。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089605839)）。`RRULE` の「31 日」は飛ばす意味なので、ほかのカレンダーと違う日に出る
  - 始まりが決まりに合わなくても、そのままにする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089606198)）。始まりの欄の日に予定が出ない
  - 始まりの日にも 1 回出す（同じ問い）。RFC 5545 の 3.8.5.3 節は、合わない時の結果を定めていないので、ほかのカレンダーに渡すと日付が決まらない
  - 画面で表せない決まりの予定を、「全部」で開けなくする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089606569)）。題名を直すだけでも、元のカレンダーが要る
  - 表せない決まりを、近い形に直して見せる（同じ問い）。保存した時に、気づかないうちに予定の日が減る
  - 決まりの文を出さない（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089607293)）。全体の意味を、欄を順に見てつなげることになる
  - 一覧に「毎月 第 1 月曜」のような出来上がりの形を並べる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089607955)）。一覧の中身が予定の日ごとに変わり、位置で覚えられない
  - 1 回だけ変えた回を、「全部」の変更で決まりどおりに戻すよう勧める（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089739836)）。その日の都合で入れた時刻が消える
  - いつも 3 つの範囲を出す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089740632)）。保存先が扱えない範囲を、選んだ後に断ることになる
  - 範囲ごとのボタンを並べる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089741399)）。消す時に、押し間違えた 1 回で全部の回が消える
  - 「全部」でほかの曜日へ動かした時に、つかんだ曜日だけを替える（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089741754)）。月曜を水曜へ動かすと 2 つが重なり、週に 1 回へ減る
  - 同じ時に、時刻だけを変える（同じ問い）。火曜へ動かした結果が残らない
  - 1 回だけの移動を、隣の回までに限る（古い Outlook と Syncfusion の Flutter 用の形、`views/calendar_view.dart` 2453〜2500 行目。[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089742498)）。休みで延ばした回を置けない。回は元の日付で見分けるので、越えても混ざらない
  - 「月の最後の日」を選べなくする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089743383)）。月末の締めを、月ごとに入れることになる
  - 「第何の」に第 5 を並べる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089743753)）。第 5 の無い月で予定が消える
  - 画面で選べる決まりの日付だけを出す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089744138)）。読んだ「毎月 1 日と 15 日」が予定表に出ない
  - 1 日より細かい決まりの日付も出す（同じ問い）。1 分ごとの決まりは、1 週間に 10,080 件になる
  - 決まりを分ける計算をアプリに任せる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089744556)）。標準の画面も同じ計算をするので、数え方が違うと回が増えるか減る
  - 終わり方の初めの値を空にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089745460)）。日付の欄で、カレンダーを何か月もめくることになる
  - 欄を変えるたびに、決まりの文を読み上げる（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089745820)）。回数を 1 つずつ増やす間、同じ文を何度も聞く
  - 語を `Repeat` にする（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089800203)）。main では、格子の `Repeat`、`RepeatButton`、`KeyboardRepeat` で別の意味である
  - 部品を `RecurrencePicker` と呼ぶ（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089800525)）。main の `DatePicker` は、押すと選ぶ面が開く部品である
  - `Change` と `Delete` に範囲を足す（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089800884)）。範囲を見ないアプリが、全部の変更を 1 回分として保存する
  - 終わり方を `Until` と `Count` の 2 つの欄に分ける（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2039#issuecomment-8089801237)）。両方を書いた決まりを作れる。RFC 5545 は両方を認めない
  - 終わりが UTC の決まりを `toLocal` を渡さずに読んだ時に、日付だけを取る（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090068467)）。時間帯によって最後の回が増えるか減り、アプリの作者は気づかない
  - 終わりの時刻が予定の始まりより前でも、最後の日の回を出す（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090068837)）。ほかのカレンダーより 1 回多い
  - 毎月と毎年の回をほかの日へ動かした時に、「この回だけ」しか選べなくする（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090069266)）。全部を動かすのに、開いて決まりを直すことになる
  - 画面で表せない決まりの回をほかの日へ動かした時に、「全部」を選んだ後で断る（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090069661)）。できない選び方を見せてから断ることになる
  - 同じ時に、聞かずにその回だけを動かす（同じ問い）。全部を動かしたつもりの人が気づかない
  - `AppointmentRecurrence`（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090070013)）。決まった `Series`・`ChangeSeries` と語がそろわない
  - `AppointmentSeriesChange` の前の分を `Remaining` と呼ぶ（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090070386)）。同じ物を `Split` は `Earlier` と呼ぶ
  - 決まりの型に `ToText` を足す（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090070753)）。決まりの型が文言に結び付く
  - 欄の誤りを、欄の中で見せるだけにする（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090071201)）。欄を自分の画面に置いたアプリが、誤りのまま保存できる
  - `WeekOfMonth` と `MonthOfYear`（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090071593)）。`Week` の型が `RecurrenceWeek` なので、短い名前でも週の番号と読み違えない
  - 週の区切りを `FirstDayOfWeek` と呼ぶ（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090072003)）。予定表の同じ名前の欄は、並べ方だけを変える
  - 終日で、画面で表せない決まりの予定の始まりの日を、「終了」の欄で読まない（[問い](https://github.com/YUKIKEDA/XylemUI/issues/2259#issuecomment-8285031635)）。始まりの日は文字なので、Tab だけで進む人には聞く所が無い
  - 1 日より細かい決まりを、読む時に断る（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090072424)）。元の決まりを、そのまま書き戻せない
  - `excludedDates` や `convertUntil` のような長い名前（[問い](https://github.com/YUKIKEDA/XylemUI/pull/2051#issuecomment-8090073048)）。短い名前でも、呼ぶ所で意味が読める

---

## 前もって作るシェーダー（行 C0、Issue #1951）

Decision（2026-12-26 にオーナーが決定、[#1892 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1892#issuecomment-8072503825)。設計書 §5.2「シェーダーのコンパイル」）:
  すべてのシェーダーのバイトコードをリポジトリに置き、exe に入れる。HLSL とずれたら落ちるテストを置く。

Reason:
  実行時のコンパイルは、起動のたびに、最初のフレームの前で UI スレッドを約 0.6 秒止めていた。形のパスの画素シェーダーは 1 個で約 0.4 秒かかる（行 R5）。前もって作れば、起動にも、初めて描くフレームにも、この時間が入らない。リポジトリに置けば、`XylemUI` をビルドする人に Windows SDK が要らず、Linux と macOS でも `XylemUI.Rendering.D3D11` をビルドできる。

Rejected:
  - ビルドのたびに `fxc` で作る（GPUI のリリースのビルドの形。zed v1.25.3 の `crates/gpui_windows/build.rs` 14〜69 行目が `fxc.exe` で作り、`directx_renderer.rs` 1868〜1869 行目が埋め込む）。元とずれることは無いが、ビルドする人すべてに Windows SDK が要る。GPUI も、`fxc.exe` が見つからなければビルドを止める（同 140 行目）
  - 実行時に、裏のスレッドでコンパイルする。最初のフレームに要るシェーダーは待つしかなく、初めてパスを描くフレームも待つ

---

## トレイのアイコンの 3 つの振る舞い（行 D6、PR #1912）

Decision（2026-12-25 にオーナーが推奨の案を選んで決定、[コメント 8068767477](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8068767477)・[8068767888](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8068767888)・[8068768322](https://github.com/YUKIKEDA/XylemUI/pull/1912#issuecomment-8068768322)）:
  - ヘッドレスに `HeadlessApp.TrayIcons` と `HeadlessTrayIcon` を出し、アプリの作者が窓を出さずにトレイのメニューと動作を確かめられるようにする（設計 §6.0.3「トレイ」の「ヘッドレス」）。
  - アイコンの画像が読めない時は、透明の絵で通知領域に足し、説明の文字とメニューは使えるようにする（同「DPI とハイコントラスト」）。
  - 開いた窓が 1 つも無い時、メニューで選んだ動作はアプリのハンドラだけに届ける（同「メニュー」）。
Reason:
  - ヘッドレス: トレイだけで動くアプリでも、メニューの中身と動作をテストできる。
  - 読めない画像: アイコンが無いと、利用者はメニューを開けず、トレイだけで動くアプリを操作できない。Avalonia 12 の Win32 も、絵が無い時は 32×32 の透明な絵で足す（`src/Windows/Avalonia.Win32/TrayIconImpl.cs` 141 行目、169〜176 行目）。
  - 窓が無い時: トレイだけで動くアプリは、窓が無い時にこそメニューを使う。Avalonia の `NativeMenuItem.RaiseClicked` も、窓を経ずに項目の handler を呼ぶ（`src/Avalonia.Controls/NativeMenuItem.cs` 195〜202 行目）。
Rejected:
  - トレイをヘッドレスに出さない（Avalonia の形。`AvaloniaHeadlessPlatform.cs` 24 行目の `CreateTrayIcon() => null`）。アプリの作者がトレイのメニューをテストできない
  - 読めない画像の時はアイコンを足さず、`TrayIcon.IsAdded` を false のままにする。メニューも説明も使えなくなる
  - 窓が無い時の動作を捨てる。トレイだけで動くアプリのメニューが効かなくなる

---

## 先頭を選ばない一覧と、何も選ばない時の中身（Issue #1975・#1976）

Decision（何も選ばずに Enter を押すと結果のページを開き、そのページではどの項目も選ばないことは、[PR #1921 のオーナーの答え (4)](https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8082164568)。端の矢印は [PR #1977 の答え 1](https://github.com/YUKIKEDA/XylemUI/pull/1977#issuecomment-8083286102)、何も選ばない状態に戻った時のスクロールは [PR #1995 の答え](https://github.com/YUKIKEDA/XylemUI/pull/1995#issuecomment-8085998999)、「見つかりません」の行の Enter は[答え 2](https://github.com/YUKIKEDA/XylemUI/pull/1977#issuecomment-8083286606)、中身を保つことは[答え 3](https://github.com/YUKIKEDA/XylemUI/pull/1977#issuecomment-8083287011)、名前は[答え 4](https://github.com/YUKIKEDA/XylemUI/pull/1977#issuecomment-8083287594)。設計書 §13.1「候補の一覧」の「先頭を選ばない一覧」、「検索の欄・AutoComplete・打てる ComboBox」、「NavigationView」の「何も選ばない時の中身」）:
  候補の一覧と AutoComplete に `SelectsFirst`（既定 `true`）を置き、`false` の一覧は矢印で選ぶまで候補を選ばない。先頭で Up、最後で Down を押すと、何も選ばない状態に戻る。何も選んでいない時の Enter は、一覧を閉じて `AutoCompleteOptions<T>.OnSubmit` に打った文字を渡す。NavigationView は、選択が null の間に `NavigationViewOptions<T, TKey>.NoSelectionContent` の中身を出し、Stack のページと同じに保つ。

Reason:
  検索の欄では、何も選ばない Enter で、打った文字の結果のページを開く。先頭を選ぶ一覧では、一覧が見えている間の Enter がいつも先頭の候補を開く。端で何も選ばない状態に戻れば、一覧を閉じずに打った文字の確定へ戻れる。WinUI の `AutoSuggestBox`（`AutoSuggestBox_Partial.cpp` 1076〜1116 行目）と Avalonia の `AutoCompleteBox`（`SelectingItemsControlSelectionAdapter.cs` 203〜231 行目）も戻る。結果のページはどの項目のページでもないので、項目を選んだまま出すと、今いる場所を誤って示す。中身を保てば、項目へ移って戻った時に、スクロールの位置と状態が残る。項目の中身も同じに保っている。

Rejected:
  - 何も選んでいない時の Up で先頭を選ぶ（Fluent v9 の Combobox、`useTriggerSlot.ts` 119〜133 行目）。先頭で Up を押すと何も選ばない状態に戻るので、同じキーで先頭と「選ばない」を行き来するだけになり、最後の候補へ 1 打で届かない
  - `SelectsFirst` が `false` の一覧でも、端で止まる（既定の一覧の形）。一度矢印を押すと、打った文字で確定するには Esc で一覧を閉じるしかない
  - 何も選ばない時の中身を、選択が null になるたびに作り直す。項目へ移って戻ると、結果のページのスクロールの位置と状態が消え、作り直すたびに割り当てる
  - 何も選ばない時の中身を、隠した項目として `roots` に入れ、それを選ぶ。項目が木と a11y の木に入って、一覧の数と位置（`SizeOfSet`）、スワイプの隣、上の形の「その他」に数えられ、選んだ印と `Current` = Page が付く
  - Gallery だけで Enter を横取りし、先頭の候補を開く前に結果のページを開く。部品の Enter と読み上げ（active-descendant が先頭を指す）がずれ、ほかのアプリは同じ形を作れない
  - 名前 `ChoosesFirst`。この部品では「Choose」は確定（`onChoose`）を指し、先頭を確定するように読める
  - 名前 `DisableAutoFocus`・`DisableAutoSelect`（Fluent v9 の `disableAutoFocus`、`ComboboxBase.types.ts` 39〜44 行目）。否定の bool で、フォーカスは欄から動かないので「Focus」も合わない
  - 名前 `EmptyContent`。見た目だけの部品の「空の状態」（§13.1「Primitives とテーマ」）と紛れ、項目が 0 個の時の中身にも読める
  - 何も選ばない状態に戻った時に、一覧のスクロールの位置を保つ（Avalonia 12.1.4 の形。`Primitives/SelectingItemsControl.cs` 1230〜1236 行目の `AutoScrollToSelectedItemIfNecessary` は、選びが -1 ならスクロールしない）。最後の候補で Down を押して戻ると、一覧の末尾が見えたままになり、次の Down が選ぶ先頭の候補が見えない。WinUI の `AutoSuggestBox` は先頭の候補を `ScrollIntoView` する（`AutoSuggestBox_Partial.cpp` 2311〜2333 行目）。一番上に戻すことは[PR #1995 のオーナーの答え](https://github.com/YUKIKEDA/XylemUI/pull/1995#issuecomment-8085998999)で決定

---

## 全部の窓で 1 つのグリフアトラス（行 MW1、Issue #1630）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8082120441)。設計書 §6.0.1「デバイス、アトラス、資源」）:
  グリフアトラスと GPU のテクスチャを、全部の窓で 1 つにする。

Reason:
  Todo の窓 4 つで、窓ごとの形より private bytes が 19.0 MB、GPU のメモリが 6.0 MB 小さく、描く時間は同じだった（`docs/benchmarks/mw1-atlas.md`）。

Rejected:
  - 窓ごとに 1 つ持つ（zed の形）。窓が増えるたびに、同じ字のアトラスのページとテクスチャが増える
  - アトラスだけを 1 つにして、テクスチャを窓ごとに持つ。GPU のメモリが減らず、どのレンダラもほかの窓の字を送るので、窓 4 つの `Draw` が 0.036 ms から 0.100 ms に延びた

---

## GPU が重い時のフレームの待ち方（行 R2、Issue #1955）

Decision（2026-12-26 にオーナーが推奨の案を選んで決定、[Issue #1955 のコメント 8082120094](https://github.com/YUKIKEDA/XylemUI/issues/1955#issuecomment-8082120094)。設計書 §2.11「GPU を待つ間も UI スレッドを止めない」）:
  - 前のフレームの GPU が終わっていなくても、次のフレームを先に描き、`Present` の前に GPU の完了をメッセージと一緒に待つ。描いて出していないフレームは、窓ごとに 1 つまで。
  - `Present` が `DXGI_STATUS_OCCLUDED` を返した時も、動き続ける画面のフレームは 16 ms のタイマーで続ける。
  - `WM_SIZE` の中で新しい大きさの絵の GPU の完了を待つのは、合わせて 100 ms まで。
Reason:
  - 先に描く: GPU は休まず、GPU が重い時の間隔は GPU の時間（S8b で 67 ms）のままである。待つ間も入力を処理する。
  - 16 ms で続ける: 隠れた窓の時計を止めると、見えた時に動きが飛ぶ。Chromium も `DXGI_STATUS_OCCLUDED` を誤りとせずに出し続ける（`swap_chain_presenter.cc` 1187〜1193 行目）。
  - 100 ms: 大きさを変える間に UI スレッドが止まり続けない。Flutter も最大 100 ms 待つ（`flutter_windows_view.cc` 29・246〜258 行目）。
Rejected:
  - 前のフレームの GPU の完了を待ってから描く。CPU が描く間 GPU が休み、S8b の試作で間隔が 77〜83 ms になった
  - `DXGI_STATUS_OCCLUDED` の間はフレームを止め、100 ms ごとに見えたかを確かめる。見えた時に動きが飛ぶ
  - `WM_SIZE` の中で、描き終わるまで待つ。GPU が重い時、大きさを変える間に UI スレッドが 67 ms 以上止まる

---

## GPU の完了を待つ上限と、Present の口（行 R2、Issue #1955）

Decision（2026-12-26 にオーナーが推奨の案を選んで決定、[PR #1958 のコメント 8083320587](https://github.com/YUKIKEDA/XylemUI/pull/1958#issuecomment-8083320587)・[8083321000](https://github.com/YUKIKEDA/XylemUI/pull/1958#issuecomment-8083321000)。設計書 §2.11「GPU を待つ間も UI スレッドを止めない」）:
  - 前のフレームの完了のイベントは 500 ms まで待つ。過ぎたら、その 1 フレームだけ今と同じに Present する（GPU がバッファを空けるまで、UI スレッドが Present の中で止まる）。
  - 公開の `IFrameScheduler` に `RequestPresent(nint gpuDone, Action present)` を足す。既定の実装は、すぐ `present` を呼ぶ。内部の `PresentResult` は `Shown`・`Occluded`・`Lost` の 3 つ。
Reason:
  - 500 ms: 1 フレームが 500 ms までの重さなら、待つ間も入力を処理できる。イベントが鳴らない不具合の時も、画面が止まって見えるのは 500 ms まで。比べた上流は、どれも GPU の完了を待つ上限を持たない。GPUI は `Present` の中で待つ（`crates/gpui_windows/src/directx_renderer.rs` 245〜253 行目）。Flutter と Avalonia は、別のスレッドで待つ。
  - 既定の実装付き: アプリやテストが書いた `IFrameScheduler` は、変えずに動く。GPUI の `present` は成功か誤りだけを返す（同 245 行目）。XylemUI は、隠れた時の 16 ms のタイマー（上の決定）と、行 R1 の復帰の入口を分けるために、3 つの状態を返す。
Rejected:
  - 100 ms。GPU が 1 フレームに 100 ms 以上かかるアプリでは、毎フレーム上限に当たり、UI スレッドが Present で止まる。待つ形の効き目がほぼ無くなる
  - 2 秒。Windows の TDR の既定（2 秒）と同じ長さで、その前にデバイスの喪失の方が先に知らされるので、上限がほぼ働かない。イベントが鳴らない不具合の時は、画面が最大 2 秒止まって見える
  - `RequestPresent` を、既定の実装の無い、必ず書くメンバーにする。今ある `IFrameScheduler` の実装が、すべて書き直しになる

---

## 予定表の月の見た目とキー（行 SC3、Issue #1949）

Decision（2026-12-26 にオーナーが決定、PR #1959 の [今日](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8083478127)・[他 N 件](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8083478630)・[月の外の日](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8083479028)・[InMonth](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8083479428)・[吹き出しの日付](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8084424442)・[低くしない高さ](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8084424822)・[並び](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8084457953)・[入らない日のある帯](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8084458277)・[番号](https://github.com/YUKIKEDA/XylemUI/pull/1959#issuecomment-8084458649)。設計書 §13.1「予定表」）:
  今日の数字を、塗った丸で囲む。「他 N 件」には、その日の最後の予定から下の矢印で入り、Tab では止まらない。月の外の日を押すと、その日を選ぶだけで、月は移らない。アプリが自分で描く予定のために、月の 1 行かどうかを表す `AppointmentLook.InMonth` を公開する。「他 N 件」の吹き出しの上に、その日の日付を出す。月の格子は、どの日にも 2 行が入る高さ（384）より低くしない。1 日の中では、帯を先に並べる。帯が入らない日では、その日だけ「他 N 件」に数え、入る日には描く。読み上げの番号は、見えない予定も数える。

Reason:
  塗った丸は、WinUI の `CalendarView` が今日をアクセントの色で塗るのと同じ見せ方である（`CalendarView_themeresources.xaml` 46 行目）。「他 N 件」が増えても、表を抜けるまでの Tab の回数は変わらない。同じ日の予定を続けて調べる間、月が動かない。月の 1 行と、週の箱や帯は大きさも形も違うので、描く側が見分けられる必要がある。吹き出しは元のマスを隠すことがあるので、どの日の一覧かを自分で示す。2 行が入れば、どの日にも予定が 1 つは見え、そこから「他 N 件」に入れる。帯を先に並べると、帯が日の間でまっすぐ通る。空きのある日から予定が消えない。

Rejected:
  - 今日のマス全体に薄い色を敷く（FullCalendar の classic の形、`themes/classic/index.tsx` 41 行目）
  - 「他 N 件」の 1 つずつに Tab で止まる（FullCalendar の形、`util/dom-event.ts` 98〜100 行目）。42 日あるので、表を抜けるまでに Tab を最大 42 回押す
  - 月の外の日を押すと、その日の月へ移る。選ぶだけのつもりで押しても、見ていた月が替わる
  - 印を公開しない。自分で描くアプリが、月の 1 行と週の箱を見分けられない
  - 吹き出しに予定の一覧だけを出す。どの日の一覧かが、吹き出しからは分からない
  - 月の格子をどこまでも低くする。「他 N 件」だけの日ができ、その日の予定には Tab でも矢印でも直接は入れない
  - 1 日の中を、帯も含めて始まりの早い順に並べる
  - 1 日でも入らない帯を、その週では全部の日で隠す（FullCalendar の `eventSlicing: false`）。帯が切れて 2 つの予定に見えることは無いが、空きのある日からも予定が消える
  - 読み上げの番号を、見えている予定だけで数える。隠れた予定があることが、番号からは分からない

---

## 開いているファイルのダイアログと、持ち主の窓が閉じる時（行 D6・行 MW1、Issue #1630）

Decision（[2026-12-26 にオーナーが推奨の案を選んで決定](https://github.com/YUKIKEDA/XylemUI/pull/1943#issuecomment-8085998620)。設計書 §6.0.3「持ち主の窓が閉じる時」）:
  アプリのコードなどが窓を閉じる時、その窓の上に開いているファイルのダイアログも一緒に閉じる。アプリには、利用者が取り消した時と同じ値（null か空の一覧）を返す。

Reason:
  閉じた窓の問いは、答えても使う所が無い。GPUI も、窓が無くなる時にダイアログを取り消し、窓を隠し、ダイアログが終わってから壊す（zed v1.25.3 の `crates/gpui_windows/src/window.rs` 611〜631 行目）。

Rejected:
  - ダイアログを残し、利用者が答えるまで待つ。窓は隠れ、ダイアログだけが画面に残る。アプリの終了も、答えるまで延びる
  - ダイアログが開いている間は、窓を閉じない。`Window` の Signal に false を書いた時に、Signal と画面が食い違う

## 窓をまたぐドラッグの 3 つの振る舞い（行 MW1、Issue #1630）

Decision（[2026-12-26 にオーナーが推奨の案を選んで決定](https://github.com/YUKIKEDA/XylemUI/issues/1630#issuecomment-8096056090)。設計書 §6.0.1「窓をまたぐドラッグ」）:
  OS のドラッグに渡した物が同じアプリの窓に入ったら、元の型付きの値に戻す。落とした後、ドロップ先の窓を前に出さない。落とせない所では、1 つの窓の中でも「禁止」のカーソルにする。

Reason:
  一覧の行をファイルや文字としても渡せる時、窓 A の外へ出た時点で OS のドラッグに変わる。離れた窓 B に行のまま落とすには、値を戻すしかない。Avalonia 12.1.4 も、自分のデータオブジェクトなら元のデータを返す（`OleDropTarget.cs` 220〜230 行目）。
  前に出したいアプリは `Drop` の中で `WindowHandle.Activate()` を呼べるが、勝手に前に出る窓を止める方法は無い。
  今までは、落とせる所と落とせない所で画面が変わらず、離すまで分からなかった。

Rejected:
  - 戻って来た物を OS からのドロップとして受ける（#603 の決まり）。窓 A と窓 B が重なっている時は元の値、離れている時はファイルか文字が届き、窓の置き方で結果が変わる
  - ドラッグ元の窓に戻った時だけ、元の値に戻す（zed v1.25.3 の `crates/gpui/src/app.rs` 2914〜2942 行目）。離れた窓 B には、ファイルか文字しか落とせない
  - 落とした後、ドロップ先の窓を前に出す
  - カーソルを、始めた時の形のままにする
  - ポインタの下の窓を `WindowFromPoint` だけで探す（前の設計の文）。モーダルの後ろの使えない窓を飛ばし、その後ろの別の窓に落ちる

## 2 軸の仮想化の残り（行 V2D、Issue #2021）

Decision（行 V2D の Grill の 1 巡目と 2 巡目、2026-12-26 にオーナーが 5 つの問いすべてを推奨のとおりに決定。Issue #2021 のコメント https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087788586 、8087788939、8087789248、8087789595、8087840075。口の 2 つの名前も、同じ日にオーナーが推奨のとおりに決定、8087951431、8087951735）:
  今のセルの列が横の範囲の外へ出ても、セルを作ったまま持つ。先頭の列の固定は、表の列の設定に「先頭から何列」と書く。固定した列と動く列の境に、専用の線は引かない。固定した列が見える幅以上の間は、固定をやめて行全体をスクロールする。列をまたぐ項目の仮想化は Core に置く。形は §3.4「2 軸の仮想化の残り」にある。

Reason:
  WCT `rel/7.1.2`、Avalonia の DataGrid `12.1.2` と TreeDataGrid `914572f49a`、Flutter `3.50.4` と TableView `0.5.9`、zed v1.25.3 を読み、10 万行 × 50 列の表と 1 週間のタイムラインで、今の形の費用を測った。表は今の形で足りる（スクロールは 1 フレーム 0.17〜0.30 ms）。タイムラインは、作った行が予定を全部作ると 0.49〜0.81 ms で、見える所の予定だけを作ると 0.08〜0.20 ms になる。

Rejected:
  - 編集中のセルだけを持ち、編集していない今のセルは捨てる（読み上げが、見える所から出た今のセルを伝えられない。1 巡目の 1）
  - 横のスクロールで今のセルが範囲の外へ出たら、編集を確定してから捨てる（スクロールしただけで編集が終わる。そうする上流も無い。1 巡目の 1）
  - 固定する区画と動く区画を、アプリが 2 つのセルの入れ物で組み、横の位置をつなぐ（zed の `data_table.rs` の形）（すべての表で組む手間が要る。WCT の `FrozenColumnCount` と Flutter の `pinnedColumnCount` は、列の数だけを書く。1 巡目の 2）
  - 固定した列と動く列の境に専用の線を引く（Excel のウィンドウ枠の固定の形）（比べた上流のどれも、専用の線を持たない。1 巡目の 3）
  - 作った行が、自分の予定を全部作る（今の形）（タイムラインのスクロールが、予定の数に比例して遅くなる。1 巡目の 4）
  - 見える所の予定を、アプリが選んで作る（予定表ごとに書く必要があり、選び直すたびに割り当てる。1 巡目の 4）
  - 固定した列が見える幅以上でも固定を続ける（WCT の形、Flutter は debug のビルドで書き出すだけ）（窓を広げない限り、動く列のデータに届かない。2 巡目の 5）
  - 固定の数の名前を `FrozenColumnCount`（WCT の名前）か `PinnedCount`（Flutter の `pinnedColumnCount` に合わせた名前）にする（オーナーが `FrozenCount` を選んだ。Issue #2021 のコメント https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087951431 ）
  - 列をまたぐ項目の口の名前を `VirtualRanges` と `RangePlace` にする形と、始まりと長さを `Func<T, float>` の 2 つの関数で受ける形（オーナーが、始まりと長さを 1 つの組で渡す `VirtualSpans` と `SpanPlace` を選んだ。Issue #2021 のコメント https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087951735 ）

## 約物の空き（行 T22、Issue #2020）

Decision（2026-12-26 にオーナーがセッションで、すべて推奨の案を選んで決定。記録は [問い 1](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087774311)、[問い 2](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087774627)、[問い 3](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087774961)、[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087865788)、[設定する所](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087866399)、[空ける相手](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087866698)、[両端揃え](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087867538)、[名前](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8088015813)）:
  `halt` を持つ書体で、続く約物の空きを初めから詰め、収まらない行の終わりの約物だけを半分にする。行の頭は全角のまま。和文と欧文・半角数字の間は、アプリが頼んだ要素だけ 1/8 em 空ける。設定は要素ごとで、中の要素へ受け継ぎ、1 つの値 `TextSpacing`（`TrimPunctuation` と `AutoSpace` の組）で持つ。両端揃えは余りを等しく配る。形は設計書 §4.14「約物の空き」。

Reason:
  比べた上流のうち、この調整を持つのは Chromium だけで、その初めの設定（続く約物と収まらない行の終わりを詰め、行の頭は詰めず、和欧は空けない）に合わせた。WinUI、Flutter、Avalonia は、どれも詰めも空けもしない。初めの書体 Yu Gothic UI は約物が初めから狭く、`halt` も持たないので、初めの見た目は変わらない。

Rejected:
  - アプリが頼んだ時だけ詰める（問い 1。游ゴシックなどを選んだアプリが、Chrome で見る日本語より間延びした行を出す）
  - 詰めない（問い 1。同じ理由）
  - 行の頭の始め括弧も詰める（JIS X 4051 の天付き、CSS Text 4 の `space-first` の折り返した行。問い 2。Chromium の初めの設定と違い、行の幅が折り返す位置で変わる）
  - JLREQ §3.8.3 の順で、行の中の空きも縮めて追い込む（問い 3。行の中の字の間隔が、行ごとに変わる）
  - 追い込まない（問い 3。1 字の「。」だけが次の行の頭に送られる）
  - 和欧の間を初めから 1/8 em 空ける（CSS Text 4 の `normal`。問い 4。比べた上流のどれとも、初めの見た目が違う）
  - 和欧の間を 1/4 em 空ける（JLREQ §3.2.6。問い 4。Chromium の値と違い、空きが目立つ）
  - 詰めと空きを、はい・いいえの 2 つの設定（`.PunctuationTrim(bool)` と `.AutoSpace(bool)`）に分ける（名前。受け継ぎの道が 2 本になる）
  - CSS と同じ名前と値（`TextSpacingTrim` と `TextAutospace`）を持つ（名前。決めていない形、たとえば行の頭も詰める形や英字だけ空ける形まで、公開の口に入る）
  - アプリ全体で 1 つだけ設定する（設定する所。1 つの画面の中で、本文と表の欄などで分けられない）
  - 英字だけ空け、数字の隣は空けない（空ける相手。「10 で」と「XylemUI は」で扱いが分かれる）
  - 全角の数字の隣も空ける（空ける相手。全角の数字は和文の字で、仮名との間が空いて見える）
  - 両端揃えで、和欧の間を先に広げる（JLREQ §3.8.4 の順。両端揃え。行 T19 で決めた、どの間にも同じだけ配る決まりと分かれる）
  - `halt` を持たない書体で、送りを自分で半分にして字をずらす（作り手の選択。字面が送りの半分に収まらない書体で、隣の字と重なる。Chromium も、書体の代わりで字の種類が変わった時の後始末にしか使わない）

導いた（オーナーに聞いていない）:
  詰めた空きと足した空きは字ではない。コピーした文字、読み上げの文字、IME の位置、キャレットの止まる所は変わらない。CSS Text 4 §8.4 がこの空きを字としないこと、XylemUI の文字はアプリの物で組版は見た目だけを変えること（設計書 §4.9）から導いた。

---

## 文書の範囲の色・大きさ・書体の持ち方（行 DV4、Issue #1999）

Decision（2026-12-26 にオーナーが推奨の案を選んで決定、[PR #2016 のコメント 8088126330](https://github.com/YUKIKEDA/XylemUI/pull/2016#issuecomment-8088126330)。設計書 §13.1「文書の形」）:
  - `InlineRun` に `InlineStyle? Style` を 1 つ足し、範囲の色・地の色・大きさ・書体を `InlineStyle(Color, Background, Size, FontFamily)` にまとめる。どの値も null なら周りの見た目のまま。
Reason:
  - 行 RT1 の書式付きの欄（Issue #2026）が、色・地の色・大きさ・書体を付けると決まった。書式の無い範囲は参照 1 つの分しか大きくならない。名前は `SpanStyle` の `Color`・`Background`・`Size` と `.FontFamily` にそろえた。
Rejected:
  - 4 つの値を `InlineRun` に直に並べる（`Color? Color`、`Color? Background`、`float? Size`、`string? FontFamily`）。書式の無い範囲も、毎回 4 つの分だけ大きくなる

---

## 遅く描き始める余裕（Issue #2348）

Decision（2027-01-02 にオーナーが推奨の案を選んで決定、[Issue #2348 のコメント 8297127302](https://github.com/YUKIKEDA/XylemUI/issues/2348#issuecomment-8297127302)。設計書 §2.11「余裕」）:
  - 直近 60 フレームの描く時間の 90 パーセンタイルに 3 ms を足し、4 ms より短くしない。窓ごとに持つ。
Reason:
  - 描く時間が約 3 ms の内蔵 GPU の PC では、4 ms の固定で、600 フレームのうち 13〜20 回（不透明）と 2〜7 回（Mica）リフレッシュを抜かした。この形の試しでは 0〜2 回になった（`docs/benchmarks/r3-late-start-margin.md`）。
  - 速い PC（RTX 3060 Ti）では、描き始めから表示までの中央値が 0.6〜0.8 ms 延びる。オーナーは、中央値で 1 ms より長くならなければよいとした（2027-01-02、[Issue #2348 のコメント 8300642780](https://github.com/YUKIKEDA/XylemUI/issues/2348#issuecomment-8300642780)）。遅い方の 1 % のフレームは短くなる。
改めた決定（R3 の Grill、Issue #698）:
  - 「直前のフレームの描く時間から余裕を決める形は、試さない」。その時の取りこぼしの原因は、待ちのタイマーの遅れと表示の側の遅れで、前のフレームのコールバックは 0.09〜0.78 ms だった。描く時間が 1 ms より短い PC だけを見た決定だった。描く時間が余裕に近い場面は、「前のフレームが余裕の半分（2 ms）より長ければ待たない」で守っていた。描く時間が 3 ms 前後で、2 ms の上下に揺れる PC では、待つフレームと待たないフレームが混ざる。
Rejected:
  - 4 ms の固定のまま（上の数だけ抜ける）
  - 描く時間が短い PC だけ 4 ms の固定にする（中央値は延びないが、遅い方の 1 % のフレームが縮む得がどれだけ残るか分からない。同じコメント）
  - どの PC でも 8 ms の固定（ノート PC では抜けが 0〜1 回になるが、描き始めから表示までが、合わせる形の 5.5 ms に対して 7.4 ms になる。速い PC でも 4 ms 遅れる）
  - 最近の時間 + 2 ms（1〜6 回抜ける）、+ 4 ms（1 ms 遅く、抜けは減らない）
  - 遅く描き始めるのをやめる（RTX 3060 Ti の PC の Mica の窓で、描き始めから表示までが 20.4 ms から 33.2 ms に延びる）
  - 短いフレームが 10 回続いた時だけ遅く描き始める（ノート PC では、遅く描き始めたフレームが 600 のうち 1 つで、得が無い）

---

## 描く時間の GPU の終わりの読み方（行 R2）

Decision（作り手の選択。設計書 §2.11 の「待たない場合」が、2 ms の判定を行 R2 で GPU の時間で決め直すと決めていた。決めた時の判定の境い目は余裕の半分の 2 ms のままで、Issue #2348 から、読んだ時間は余裕を決めるのに使う。測る長さをコールバックの始まりから GPU の仕事の終わりまでにする）:
  - コールバックの終わりに、その場で Present したフレームの完了のイベントを、待たずに読む。もう鳴っていれば、そのフレームの時間はコールバックの時間である。
  - 鳴っていない時だけ、スレッドプールの待ち（`SetThreadpoolWait`）をイベントにかけ、鳴った時の `QueryPerformanceCounter` をフレームの番号と一緒に残す。遅く描き始めることが後に続かない時（切ってある、統計を読む口が無い、次のフレームが頼まれていない、静止の画面のキー、コールバックだけで 12 ms を超えた）は、かけない。
Reason:
  - 60 Hz で GPU の仕事が 10 ms のフレームは、次の合図の時にはもう終わっている。終わったかどうかだけを見ても、10 ms かかったことは分からない。D3D11 のフェンスには、終わった時刻を返す口が無い（D3D12 の `GetClockCalibration` に当たるものが無く、GPU のタイムスタンプを QPC に直せない）。
  - 費用（手元の console、20,000 回）: イベントの状態を読むのは 1 回約 0.26 µs。スレッドプールの待ちは、鳴ってから呼ばれるまでが中央値 5.2 µs、p99 12.7 µs で、CPU は 1 回 9.4 µs（待たない形は 0.8 µs。差には、確かめるために待ったスレッドが起きる分も入る）。待ちをかけるのは、コールバックの終わりに GPU が終わっていないフレームだけである。#1901 で測ったフレームの CPU は 38 µs。
Rejected:
  - UI スレッドのメッセージループが、GPU のイベントも一緒に待つ。費用は上と同じくらいで、待ちをかけたフレームごとに UI スレッドが 1 回余分に起きる。`Win32FrameClocks` の 1 窓 1 ハンドルが 2 ハンドルになり、ループを広く直すことになる
  - タイムスタンプのクエリ（`GpuFrameTimer`）を、いつも動かす。測れるのは GPU が動いた時間だけで、列で待った時間が入らない。値も 1〜3 フレーム遅れて届く
  - フレーム統計で、前のフレームが狙ったリフレッシュに間に合ったかを見る。費用は掛からないが、取りこぼしが 1 回出てから効く。しかも揺れる。早く描き始めたフレームは早く終わり、間に合って見えるので、次はまた遅く描き始めて取りこぼす

## タブの位置（Issue #2097）

普通の文字のタブは、行の頭から、葉の文字の大きさの 4 倍ごとの位置まで進める（§4.12「タブの位置」）。オーナーが 2026-12-26 に決めた（[Issue #2097 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2097#issuecomment-8094822922)）。退けた案:

- タブを空白 1 つ分にする（Skia の paragraph の `replaceTabCharacters`、Flutter。表の形の文字の列がそろわない。PR #2096 の問い）
- 空白 8 つ分ごと（CSS Text 3 の `tab-size` の既定。WinUI とずれ、比例のフォントでは空白の幅で間隔が変わる）
- 空白 4 つ分ごと（コードの欄の既定と同じ幅。同じ理由）
- アプリが部品ごとに間隔を変える口（WinUI に無い。要る時に足す）
- 折り返した行のタブを、段落の頭から続けて数える（2 行目の表の列がそろわない。CSS Text 3 は行の頭から数える）
- 行の終わりのタブを行の幅に数える（右揃えと中央揃えの行が、見えない幅のぶん寄る）
- 両端揃えで、行の空白を全部広げる（タブでそろえた列がずれる）
- 次の位置までが空白の半分より短くても、その位置で止める（前の語と次の語がくっついて 1 語に見える。CSS Text 3 は先へ進む。[Issue #2097 のコメント 8094916402](https://github.com/YUKIKEDA/XylemUI/issues/2097#issuecomment-8094916402)）

---

## 右から左の文字（行 P03a、Issue #2131）

Decision（2026-12-26 と 27 にオーナーがセッションで、すべて推奨の案を選んで決定。[記録 1](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8099647901)、[記録 2](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110327528)、[記録 3](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110467766)、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）:
  並べ替えのエンジンは自前の C#（[ADR 0002](adr/0002-bidi-engine.md)）。段落の向きは中身から決め、寄せ方は配置の向きのまま変えない。← と → は段落の向きに合わせ、Shift の選択は 1 文字ずつ伸び縮みする。向きの境目のキャレットは、打った字か通った字の側に 1 本出す。向きの決め方の公開の名前は `TextReadingOrder` の `Content` と `Layout`。作る順は P03a、P03b、P03c。タイ語、ラオス語、クメール語、ビルマ語の折り返しは行 T26 で行う。文言に差し込む値は自動で囲う。Home と End は読み始めと読み終わりへ、Ctrl+← と Ctrl+→ は段落の向きに合わせて動く。伏せた欄の向きは中身から決めない。描く関数の `TextLayout` の名前は `SetReadingOrder`。形は設計書 §4.2 に書いた。

Rejected:
  - 段落の向きを画面の言語で決める（日本語の画面に届いたアラビア語の文で、句点が反対の端に出る。Flutter と Avalonia は部品に付いた向きで決める）。§4.12 の Grill（#1527）の問い 3 は、中身から決める案を、P2・P3 がまだ無いことを理由に退けていた。行 P03a で P2・P3 を作るので、並びの向きはこちらに変えた
  - ← と → を、いつも画面の見た目どおりに動かす（境目では 1 つの位置が画面に 2 か所ある）
  - ← と → を、いつも文字の順に動かす（右から左の文では、キーと逆に動く。Flutter の形）
  - 文言に差し込む値を囲わず、アプリに任せる（囲い忘れると、隣の数字や記号の位置が入れ替わる。Flutter と .NET の形）
  - 文言に差し込む値を、いつも全部囲う（並びが変わらない値にも見えない文字が入り、日本語や英語だけのアプリでも、文字列を比べるテストや検索が合わなくなる。Mozilla の Fluent の形。2026-12-27 にオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8113085855)）
  - タイ語などの折り返しを行 P03a に含める、または対応しない
  - 画面の配置の反転（行 P03b）を先に作る
  - コードの行の向きも、ふつうの文と同じく中身から決める（[2026-12-27 にオーナーが、いつも左から右にすると決定](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8116412483)。右から左のコメントだけの行で、`//` と字下げが右側へ移り、上下の行とそろわない。CodeMirror は、行ごとに向きを決めるかをアプリが選ぶ設定を持つ）
  - 欄より長い右から左の文を、開いた時に左の端から見せる（[オーナーが、文の始まりを見せると決定](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8119862402)。文の終わりが見え、読み始める所はフォーカスが来るまで見えない。Flutter のコードはこの形である）
  - 向きの決め方を付けない欄は、周りの部品の値に従わず、いつも打った中身で決める（[オーナーが、周りに従うと決定](https://github.com/YUKIKEDA/XylemUI/issues/423#issuecomment-8296765771)。容器に `Layout` を付けても、中の欄だけが従わない。WinUI の欄の既定は `DetectFromContent` である。コミット `63a885f` の `dxaml/xcp/core/native/text/Controls/TextBoxBase.h` 483 行目）
  - チップの付いた欄で、右から左の文字の頭で → を押すとチップへ移る（[オーナーが、← で文字の左の端まで進み、もう 1 回でチップへ移ると決定](https://github.com/YUKIKEDA/XylemUI/issues/423#issuecomment-8296827645)。チップは文字の左に並ぶので、→ がキーと逆の側へ動く）

---

## 使っていないフォントを閉じる（行 T20、Issue #2120）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/2134#issuecomment-8111051146)。設計書 §4.5「使っていないフォントを閉じる」）:
  アプリや整形の結果が持つ `Font` は閉じずに残し、中身（ファイルの割り当て、HarfBuzz の face、DirectWrite の face）だけを閉じる。中身を次に読む時に、ファイルを開き直す。「使っている」は、中身を最後に読んだ時刻で見る。

Reason:
  閉じたフォントを、アプリが持つ `Font` や `TextLayout` が後で使っても、例外にならない。木の葉を歩く見回りも、`TextLayout` のための内部の数も要らず、変わらないフレームに増える物が無い。開き直しは 1 個約 0.5 ms の見積もり（DirectWrite に聞き直す分を含む）で、新しい字が要った時にだけ掛かる。

Rejected:
  - B: 使っている数（または借りている印）を数え、0 の物だけを閉じる。整形の結果は `Font` を数えずに持つので、結果を捨てるすべての所で数を減らす必要があり、1 か所でも漏れると、使っているフォントを閉じるか、ずっと閉じない。Qt はこの形で、参照の数と時間で片付ける（`src/gui/text/qfont.cpp` 3355〜3356、3360、3549 行目、自分で読んだ）。Skia は、キャッシュだけが持つ面（`unique()`）だけを捨てる（`fae1d2bdc4` の `src/core/SkTypefaceCache.cpp` 43〜57 行目、上限は `src/core/SkGraphics.cpp` 90 行目の 1,024、自分で読んだ）。DirectWrite の `IDWriteFontFace` も COM の参照の数で生きる（文書による。ソースは無い）
  - C: アプリに渡した `Font` は閉じない。`TextLayout` やアプリが持つ物は閉じず、木の中だけで使われていた物を閉じる。アプリがフォントの一覧から `Font` を受け取って持つと、そのフォントは戻らない。Flutter は、フォントを登録した時にだけキャッシュを空にする（skparagraph の `FontCollection.cpp` 288〜291 行目の `clearCaches`、自分で読んだ）。面は `sk_sp` の参照で生き、キャッシュが持つ間は閉じない（`FontCollection.cpp` 50、181 行目、手伝いのエージェントの読み。私は読んでいない）。Avalonia は、`GlyphTypeface` をフォントの集まりを捨てるまで持つ（`FontCollectionBase.cs` 21〜22、1281〜1292 行目、同じく手伝いのエージェントの読み）。Blink は最近の 64 個を強い参照で残し、ほかは GC に任せる（`font_data_cache.cc` 43 行目、自分で読んだ）
  - 閉じた物をアプリに見えない所で開き直す上流は、調べた中には無い。A はこの点で上流と違う

---

## 消えたフォントをアプリが持っていた時（行 T21・T20、Issue #2120）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/2134#issuecomment-8111429010)。設計書 §4.5「アプリが直に持つ `Font`」）:
  OS から消えた（替わった）フォントを、アプリが `ResolveFont` などで持ち続け、閉じた後に使った時は、字の無いフォントとして振る舞う。例外は投げず、同じパスから開き直しもしない。アプリが自分で `Dispose` を呼んだ `Font` は、今までどおり例外を投げる。

Reason:
  ファイルが無いか、中身が替わっているので、開き直すと `Font` が覚えているメトリクスやグリフの番号と合わない。画面の文字は、行 T21 のとおり残ったフォントで描き直されるので、この形が見えるのは、アプリが直に持つ `Font` とその結果だけである。行 T20 で開き直せなかった時と同じ形になる。

Rejected:
  - 今のまま `ObjectDisposedException` を投げる（行 T21 の時の形）。行 T20 で決めた「閉じても例外にしない」と合わない
  - 同じパスから開き直す。更新されたファイルでは、`Font` が覚えている大きさの値と中身が合わず、字の位置がずれることがある
  - 上流の形（担当の調べ）: Skia、Flutter、DirectWrite は、参照の数でフォントを生かし、持つ間は古いフォントで描き続ける。XylemUI は、この形を行 T21 で退けている

---

## 日付と時刻の選択を開いた時の読み上げ（Issue #1934）

Decision（[2026-12-27 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1934#issuecomment-8121175962)。設計書 §13.1「DatePicker と TimePicker」の a11y）:
  開いた時に「日付の選択」か「時間の選択」を 1 度だけ読ませ、それ以上は読まない。そのために、開く面から役 Dialog を外す。
  名前は、最初の列の名前の前に付け、フォーカスがその列を離れたら外す（オーナーの決定と、2027-01-02 にナレーターで聞いた結果（[Issue #1934 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1934#issuecomment-8297687690)）から導いた）。
  面を、名前の無い Group にする（オーナーの決定と、2027-01-02 にナレーターで聞いた結果（[Issue #1934 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1934#issuecomment-8297687690)）から導いた）。名前を付けると、NVDA が名前を 2 度読む。

Reason:
  役 Dialog の面を開くと、ナレーターは中身を自分で読み進み、選んでいない「1995年、1996年…」を読む。役 Dialog を外した形は、どれも 25 秒待って黙っていた（[4 つの形の聞き比べ](https://github.com/YUKIKEDA/XylemUI/issues/1934#issuecomment-8121149428)）。日付や時刻の全体は、開く前に欄が読む。

Rejected:
  - 役 Dialog のままにする。選んでいない行を読み進む
  - 役 Dialog のまま、日付や時刻の全体の文を最初の中身に置く（同じ日の昼に決めた形）。開いた直後の「1995年」は消えるが、待つと読み進みが残った。この形は「WinUI の日付の選択にもダイアログの印が付く」という誤った前提で選んだ。WinUI（3f2cbed9）が印を付けるのは `Flyout` の時だけで（`FlyoutBase_partial.cpp` 1415〜1419 行目）、日付の選択の面は名前の付いた Pane である
  - 役 Dialog を外し、面を名前の付いた Group にするだけにする。ナレーターは名前を読まない
  - 名前を最初の列の名前に足す（「日付の選択 年」）ままにする。最初の列へ戻るたびに、名前をまた読む
  - 名前を `IAnnouncer` の知らせで出す。ほかの窓を使っていた時に欄をいきなり押して開くと、ナレーターは知らせを読まなかった（2 回中 2 回）。窓の切り替わりの読みに消されたと見ている
  - 名前と日付の全体の両方を知らせる。日付は、開く前に欄が読んでいる

---

## カレンダーの小窓の役（Issue #2408）

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2408#issuecomment-8299992482)。設計書 §13.1「CalendarDatePicker」の a11y）:
  CalendarDatePicker が開くカレンダーの面を、役 Dialog でなく、名前の付いた役 Group にする。
  日付と時刻の欄（DateTimeField）が開くカレンダーの面も同じにする（オーナーの決定から導いた。中身は同じ Calendar である）。

Reason:
  役 Dialog の面を開くと、ナレーターは選んだ日を読んだ後に、年や月のボタン、曜日、ほかの日を自分で読み進む。役 Group の面では、名前と選んだ日を読んで止まる（[2 つの形の聞き比べ](https://github.com/YUKIKEDA/XylemUI/issues/2408#issuecomment-8299915882)、Windows 11、日本語）。
  WinUI と Fluent UI React v9 は役 Dialog を付ける。XylemUI は、頼んでいない読みを無くす方を採り、ここだけ上流と分ける。この面はモーダルでなく、外の押下で閉じるので、Group と書いても、閉じ方や後ろの使い方について誤ったことは伝えない。

Rejected:
  - 役 Dialog のままにする（WinUI、Fluent UI React v9、APG）。読み進みが残る
  - 名前の無い Group にする（日付と時刻の選択の面と同じ形）。カレンダーの面の名前は、ナレーターが 1 度だけ読むので、外す理由が無い（作り手の判断）

---

## 文書の表示のリンクのフォーカスの輪（行 DV4、Issue #1999）

Decision（[2026-12-27 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/2210#issuecomment-8115016935)。設計書 §13.1「文書の表示」の「リンク」）:
  Tab で移ったリンクは、行の切れごとに輪を引く。折り返したリンクや、印の違う run に分かれたリンクは、切れの数だけ輪を持つ。読み上げに渡す箱は、切れの全部を囲む 1 つにする。輪の見た目は `DocumentLook.LinkFocus` で、null はリンクの文字の色で幅 2 である。

Reason:
  長い文章の中でも、今いるリンクが輪で見つけやすい。Chromium（Blink の `layout_inline.cc` の `AddOutlineRectsInternal`、`outline_painter.cc`）と WinUI（`Focusable.cpp` の `GetBoundsCollectionForFocusable`）も、行の切れごとに輪を描き、読み上げの箱は全体で 1 つである（担当の調べ）。

Rejected:
  - Fluent の Web のリンクの形: 輪を描かず、二重の下線だけでフォーカスを示す（`useLinkStyles.styles.ts`）。下線が 1 本増えるだけなので、長い文章では今の場所を見落としやすい
  - 折り返したリンクの全体を、1 つの枠で囲む。2 行にまたがる枠は、リンクでない前後の文字まで囲む

---

## 文の中のリンクをキーで使う Core の口（行 DV4、Issue #1999）

Decision（[2026-12-27 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/2210#issuecomment-8115489705)。設計書 §4.8「文書の表示だけの例外」）:
  文字の葉の書き手で `NodeTextWriter.LinksTakeFocus` を呼ぶと、その葉のリンクの範囲が Tab の順に入る。`Element.ClickFocusedLink` は、葉の中の、Tab で今いるリンクを押し、いなければ false を返す。文書の表示の Enter（`document::OpenLink`）は、これを呼ぶ。

Reason:
  文書の表示は XylemUI.Primitives にあり、Core の内部に触れられない。呼ばない葉は今のままで、メモリも増えない。Enter を部品の動作にしておくと、アプリがキーを替えられる。

Rejected:
  - 名前 `FocusableLinks`。書き手で呼ぶ動きの名前として、`LinksTakeFocus` の方が何が起きるかを言う
  - 葉が Enter を自分で受けてリンクを押す。決まった動作の名前 `document::OpenLink` で、アプリがキーを替えられなくなる

---

## 文書の表示のリンクを Tab の順に入れる（行 DV4、Issue #1999。#423 の例外）

Decision（[2026-12-27 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/2210#issuecomment-8115298014)。名前は[次の決定](https://github.com/YUKIKEDA/XylemUI/pull/2210#issuecomment-8115489705)。設計書 §4.8「文書の表示だけの例外」）:
  #423 の「文字の中のリンクは Tab の順に入れない」を、文書の表示だけ改める。文書の表示の文字の葉は `LinksTakeFocus` を呼び、その葉のリンクの範囲が Tab の順に入る。ふつうの Text の葉のリンクは、今のまま Tab の順に入らない。

Reason:
  文書のリンクをキーボードだけで使え、折り返したリンクも 1 つの範囲のまま、行の切れごとに輪を引ける（上の「リンクのフォーカスの輪」）。WinUI も、文の中の `Hyperlink` 自身がキーボードのフォーカスの対象になる（`Focusable.cpp`。担当の調べ）。

Rejected:
  - すべての文字の葉のリンクを Tab の順に入れる（#423 を全部改める）。ふつうの文の中のリンクまで Tab が止まり、今の部品の Tab の順が変わる。Flutter と GPUI も、文の中のリンクはマウスだけである
  - 文書の表示のリンクを、#423 のとおりインラインオブジェクトのボタンにする。ボタンは途中で改行できないので、長いリンクが 1 つの塊になり、行の切れごとの輪も引けない

---

## 作っていない行の先の止まり所へ Tab で進む（行 DV4、Issue #1999）

Decision（[2026-12-27 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/2210#issuecomment-8115626183)。設計書 §3.4.2「作った行の先の止まり所」、§13.1「文書の表示」の「作っていないブロックのリンク」）:
  公開の `VirtualOptions.NextTabStop`（`Func<int, bool, int>?`）を足す。一覧は、フォーカスのある行と、走査が見つけた次の止まり所の行の間に作っていない行がある時（何も見つからなかった時も）、これで次に止まり所のある行を聞き、近い方へ移る。返った行が近ければ、その行を作ってスクロールし、走査をやり直す。フォーカスのある行は、スクロールで離れても作ったまま残るので、間を見ないと、間の止まり所を飛ばす。文書の表示は、リンクを持つブロックの並びの二分探索で、自分で渡す。渡さない一覧の動きは変わらない。

Reason:
  今の `MaterializeBeyond` は `CacheExtent` 1 つ分しか先を作らないので、リンクの無い段落が長く続くと、その先のリンクに Tab が届かない。アプリの一覧も、同じ形で遠くの止まり所に届けられる。
  上流（担当の調べ）: WinUI の `ListView` は、既定では 1 つの Tab の止まり所で（`TabNavigation` が Once）、Tab で入る時に、前にフォーカスのあった項目を、作っていなければ作ってスクロールする（`dxaml/xcp/dxaml/lib/ListViewBase_Partial.cpp` の `GetFocusableElement`、1044〜1059・1099〜1120 行目）。項目から項目へは矢印で動き、作っていない項目の中の止まり所へ Tab で進む形は無い。`RichTextBlock` は仮想化しないので、中の `Hyperlink` はみな作ってある。Flutter の Tab の移動は、作ってある `FocusNode` の中だけで次を探し（`widgets/focus_traversal.dart` の `_moveFocus` と `_sortAllDescendants`）、移った後に `Scrollable.ensureVisible` で見せる。`ListView` の作っていない子にはフォーカスの節が無いので、Tab は届かない。どちらも、作っていない先の止まり所を探す口は持たない。NextTabStop は、この 2 つより先まで届く形である

Rejected:
  - 文書の表示だけの内部の口にする。Primitives は Core の内部に触れられないので、公開の口がどのみち要り、アプリの一覧は同じことができない
  - 近くのリンクだけにする（今の `CacheExtent` 1 つ分の先まで）。長い文書で、Tab が文書の途中のリンクを飛ばして外へ出る

---

## チャットの見本の吹き出しと書いている間の線（行 CT1b、Issue #2189）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2189#issuecomment-8114912300)。設計書 §13.1「チャットの見本と吹き出し」）:
  ライブラリに足すのは、使う人の発言を囲む灰色の吹き出し `Fluent.ChatBubble` だけで、答えは吹き出しに入れずに幅いっぱいに出す。書いている間の線は、Copilot と同じく、太さ 4 の角の線を名前の下に、最初の字が来るまでだけ出す。線の 3 色は見本の中の定数として持つ。

Reason:
  Fluent の AI チャットの部品（Copilot）と同じ見た目と動きにする。流れている間は、増えていく字と「止める」ボタンで、まだ書いていると分かる。

Rejected:
  - 答えも吹き出しに入れる。fluentui-contrib の `react-chat` と AI Dev Gallery の形。Copilot と flutter/ai は、答えを吹き出しに入れない
  - 吹き出しを薄い青（`ColorBrandBackground2`、fluentui-contrib）か、濃い青に白い字にする。暗いテーマで灰色が窓より暗くなることも伝えた上で、灰色に決まった
  - 太さ 2 の線を、書き終わるまで答えの上に出す（前の巡で選ばれた形）。Copilot と同じ形だという説明が誤っていたので、伺い直して置き換えた
  - brandFlair の色を `FluentColors` に足す。ライブラリの公開の値が増える。線を描くのは見本だけである
  - 下へ戻るボタンのための余白を一覧に足す。ボタンはいちばん下にいる時は出ないので、最後まで送れば最後の行が読める
  - 添付を吹き出しの外の上に出す（flutter/ai の形）

---

## アイコンだけのトグルのボタン（行 CT1b、Issue #2189）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2189#issuecomment-8117371878)。設計書 §13.1「中身」）:
  `Fluent.ToggleIconButton(icon, label, isChecked, ..., checkedIcon)` を足す。`label` は名前とツールチップで、必ず渡す。`checkedIcon` はオンの間のアイコンで、省ける。大きさは `IconButton` と同じ正方形である。

Reason:
  Fluent v9 の ToggleButton は、アイコンだけを渡すとアイコンだけの正方形になる（`useButton.ts` 48 行目）。XylemUI の `ToggleButton` は中身を受ける形で、文字を入れる前提の最小の幅（小さい形で 64）が付く。`IconButton` と同じく、名前の無いアイコンだけのボタンを型で作れなくする。

Rejected:
  - `Fluent.ToggleButton` に、アイコンだけの形を足す（`icon` の引数と、中身を省く多重定義）。名前の `label` を省ける形が残り、`IconButton` と `Button` を分けた決まり（PR #997 の問い 3）と食い違う
  - 見本の中だけで直す（`ToggleButton` の幅をアプリが詰める）。ほかのアプリが同じボタンを作るたびに、同じ手直しが要る

---

## クリップボードの履歴に残さない書き方（行 PL5、Issue #2202）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2202#issuecomment-8114480066)。設計書 §6.0「履歴に残さない書き方」）:
  書くメソッドに、3 段の種類 `ClipboardPrivacy`（`Normal`・`Private`・`Secret`）を渡す。文字・HTML・画像のどれにも付けられる。Windows では、`Private` と `Secret` が 3 つの登録した形（`CanIncludeInClipboardHistory`・`CanUploadToCloudClipboard`・`ExcludeClipboardContentFromMonitorProcessing`）に 0 を置く。時間で消す機能は行 PL6 に分けた。名前は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2202#issuecomment-8114553873)した。

Reason:
  アプリは、パスワードには `Secret`、プライベートな画面からのコピーには `Private` を選ぶだけで、OS ごとの印を知らなくてよい。Chromium も、パスワード用（`MarkAsConfidential`）とシークレット窓用（`MarkAsOffTheRecord`）の 2 つの印で同じ 2 つを分ける（`ui/base/clipboard/scoped_clipboard_writer.cc`）。種類を書く物によらず付けられるのは、Chromium の印と WinRT の `ClipboardContentOptions` も、書く物の種類を問わないためである。

Rejected:
  - 履歴、ほかの機器への同期、伏せることを別々に切り替える（WinRT の `IsAllowedInHistory` と `IsRoamable` の形）。どの組み合わせも作れるが、macOS には公開の「履歴に入れない」が無く、Linux の印は 1 つなので、OS によって効かない組み合わせが出る
  - パスワードの文字だけを書く専用のメソッド（`SetSecretText`）。いちばん小さいが、画像や HTML と、シークレット窓のようなコピーを頼めない。後で足すと形が変わる
  - 指定を文字だけに付ける。二段階認証の QR の画像などを、残さずに渡せない
  - Windows で 2 つの形だけを書く（Chromium の形）。3 つ目の `ExcludeClipboardContentFromMonitorProcessing` は、Microsoft の文書で、それだけでも履歴と同期の両方から外れる。Firefox は 3 つを書く（`widget/windows/nsClipboard.cpp`）。ほかの会社の履歴ソフトが 3 つ目を読むかは、調べていない
  - 時間で消す機能を、この行で一緒に作る。消す前に、まだ自分が書いた中身かを確かめる口と、後から利用者がコピーした中身を消さない決まりが要るので、行 PL6 で決める
  - 名前の別案: `ClipboardSensitivity`、`Default`、`NoHistory`（Chromium の `MarkAsOffTheRecord`、nspasteboard.org の `TransientType` に当たる）、`Confidential`（Chromium の `MarkAsConfidential`）、`HeadlessClipboard.LastPrivacy`

## コピーした中身を時間で消す（行 PL6、Issue #2240）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2240#issuecomment-8116982759)。設計書 §6.0「時間で消す（行 PL6）」）:
  書いた後に `IClipboard.ClearAfter(TimeSpan)` を呼ぶ。待つことと、まだ自分の中身かの確かめは XylemUI が持つ。時間が来る前にアプリが終わる時は、まだ自分の中身なら消す。時間の既定は持たず、アプリが必ず渡す。まだ自分の中身かは、Windows では `GetClipboardSequenceNumber` で確かめる（工程表の行が決めた）。

Reason:
  確かめは、クリップボードを開いたまま番号を比べて消す所にしか置けない。アプリがタイマーを持つ形では、どのアプリも同じ確かめを書くことになる。KeePass・1Password・Bitwarden はアプリの中でタイマーを持つが、XylemUI ではそれがフレームワークの側になる。

Rejected:
  - 書く時に期限を引数で渡す（iOS の `expirationDate` の形）。`SetText` と `SetImage` の形がさらに増える。Windows には期限の仕組みが無いので、どちらにしても XylemUI がタイマーを持つ
  - 「まだ自分の中身なら消す」口だけを足し、タイマーはアプリが持つ。どのアプリも、眠りの間の時間や、開けない時の開き直しを自分で書くことになる
  - 終える時に消さずに残す。KeePass（既定）と 1Password は消す
  - 既定の時間（たとえば 30 秒）を持つ。製品ごとに 10 秒から 90 秒まで違い、決める根拠が無い
  - 中身の文字を比べて確かめる。利用者が同じ文字をコピーし直した時に、利用者の物を消す
  - 眠っている間は時間を止める（.NET のタイマーのまま）。夜に眠らせると、朝まで残る

## 書式のある文字を編集する欄の、文書を変える口と元に戻す（行 RT1、Issue #2026）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8118368133)。名前と `Id` は[次の答え](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8118464418)。設計書 §13.1「文書を変える口」）:
  アプリは `Document.Replace(int index, int count, ReadOnlySpan<Block> blocks)` で、いちばん外のブロックの範囲を置き換える。変わったことは `event Action<DocumentChange> Changed` で知らせる。欄の編集と作り手の読み直しも、同じ道を通る。`DocumentChange` は `(int Index, int OldCount, int NewCount)` と `OldEnd`・`NewEnd` である。置き換えたブロックは、渡したブロックの `Id` を持つ。

Reason:
  Issue #931 で、変える口は行 RT1 で公開すると決めている。今は作り手しか変えられないので、チャットのアプリは送った後に欄を空にできない。行 DV3 の `TextBuffer.Replace` と `Changed` と同じ形で、設計の「変更の単位」（いちばん外のブロックの範囲の置き換え）と同じ粒度である。比べた編集器は、どれもアプリからの編集を公開している。

Rejected:
  - 編集の命令の列まで公開する（文字の挿入、印の付け外し、分割などを 1 つずつ命令にする）。super_editor（`068a20d3`）は `Editor.execute(List<EditRequest>)`（`super_editor/lib/src/core/editor.dart` 253 行目）と `EditListener.onEdit`（1032〜1033 行目）を公開し、Lexical（`327711e5`）は `editor.update`（`packages/lexical/src/LexicalEditor.ts` 2079 行目）を公開する。欄の命令の名前が、すべて公開の契約になる。範囲の置き換えがあれば、アプリはどの編集も書ける
  - 知らせの名前を `DocumentChange(Index, Removed, Added)` にする。`TextBufferChange`（`Start`・`OldLength`・`NewLength`）と並べた時に、同じ物が別の言葉になる
  - 置き換えたブロックが、前のブロックの `Id` を位置で受け継ぐ（作り手の `internal` の置き換えの形）。数の違う置き換えで、どのブロックが受け継ぐかが決まらない。`Id` を保つ時は、下の `Replace(BlockId, Block)` で名指す
  - 欄の `RichTextState` の命令だけを公開し、`Document` は作り手だけが変える。欄の無い所（送った後の文書、見るだけの `DocumentView`）を変えられない
  - Avalonia（OSS）には、編集できる書式付きの欄が無い（GitHub の Issue #4625 が開いたまま）。比べる物にしなかった

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8118368133)。設計書 §13.1「文書を渡す形」）:
  欄が開いている間にアプリや作り手が文書を替えたら、欄の元に戻すとやり直すの記録を捨てる。

Reason:
  §4.9 の `TextField` と、行 DV3 の `CodeField` と同じである。元に戻すは前のブロックの参照を戻す形なので、記録を残すと、アプリが替えたブロックを古い参照で上書きする。

Rejected:
  - アプリの変更も 1 回分として履歴に入れる。Lexical は、印の無い更新を履歴に積む（`packages/lexical-history/src/index.ts` 443 行目 `return HISTORY_PUSH;`、685 行目 `undoStack.push(undoEntry)`）。送った後に空にした欄で Ctrl+Z を押すと、送った文が戻る
  - 履歴を残し、アプリの変更は戻さずに、前の記録の位置をずらす。ProseMirror の `addToHistory: false` は、変更を位置の写しとしてだけ記録し、前の記録をずらす（prosemirror-history `445409bc` の `src/history.ts` 277 行目と 294〜296 行目）。ブロックの中の位置を写す仕組み（prosemirror-transform `662b7a93` の `src/map.ts` 172 行目の `Mapping`）が新しく要る。WinUI の `RichEditTextDocument` は、アプリが `ClearUndoRedoHistory()` で履歴を消す（Microsoft Learn の頁。1809 で追加）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8118368133)。設計書 §13.1「IME」）:
  変換中の、まだ決めていない文字は、欄の文字の葉にだけ見せ、`Document` には書かない。確定した時に 1 回の編集として書く。

Reason:
  §4.9 の `TextField` も、変換中の文字を Signal に出さない。同じ文書を見るほかの `DocumentView`、`Changed` を聞く自動保存、`SourceOf` に、決めていない文字が出ない。変換を 1 回の元に戻すにまとめることとも合う。

Rejected:
  - 変換中も文書に書く。super_editor は、変換中の差分を文書の編集として書き（`super_editor/lib/src/default_editor/document_ime/document_delta_editing.dart` 80〜81 行目、180 行目）、変換の範囲を別に持つ（104〜109 行目の `ChangeComposingRegionRequest`）。編集の部品では、書く側が多い。文書を聞くほかの読み手に、決めていない文字と、変換の 1 打ごとの知らせが届く

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8118368133)。設計書 §13.1「区切りの線の位置」）:
  区切りの線（`RuleBlock`）の位置は、`DocumentPosition` の `Offset` が 0（前）と 1（後）の 2 つである。0 から 1 までの選択が、線の全体を選ぶ。

Reason:
  9 巡目で、区切りの線は選んで消せると決めた。公開の型が増えず、決定済みの `RichTextState.Selection`（`DocumentSelection`）の型を変えずに済む。super_editor も、線や画像のような箱を upstream と downstream の 2 つの位置で持つ（`super_editor/lib/src/default_editor/box_component.dart` 17・25・28 行目）。

Rejected:
  - ブロックを選ぶ、別の選択の型を足す。ProseMirror は、文字の選択（prosemirror-state `ffad5d94` の `src/selection.ts` 229 行目の `TextSelection`）とは別に、1 つのノードを選ぶ `NodeSelection`（325 行目）を持つ。`RichTextState.Selection` が 2 つの型を持つことになる

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8118632940)。設計書 §13.1「文書を変える口」の「`Id` を保って中身を替える口」）:
  `Document.Replace(BlockId id, Block block)` を足す。文書の中のどの深さのブロックでも、`id` のブロックを `block` に替え、`block` が `id` を受け継ぐ。渡せるのは、どの文書にも入っていないブロックだけである。`Changed` は、それを含むいちばん外のブロック 1 つの置き換えとして呼ぶ。

Reason:
  置き換えたブロックは渡したブロックの `Id` を持つと決めたので、アプリが打っている段落の文字だけを直すと、キャレットがすぐ前のブロックの終わりへ飛ぶ。アプリは選択の `DocumentPosition.Block` から `BlockId` を持っているので、一覧の項目の中の段落や表のセルも、外側を作り直さずに 1 回で替えられる。作り手の `internal` の置き換えと同じ規則である。

Rejected:
  - 型ごとに、`Id` を保った写しを返す口（`ParagraphBlock.WithText(InlineText)` など）。super_editor（`068a20d3`）の `ParagraphNode.copyParagraphWith` は、`id ?? this.id` で id を保ったまま中身を替える（`super_editor/lib/src/default_editor/paragraph.dart` 45〜56 行目）。入れ子の段落を直すには、外側の一覧と項目まで作り直す口が要り、公開の名前が型の数だけ増える
  - アプリが `Id` を指定してブロックを作る。super_editor の node は、作る時に id を受け（`paragraph.dart` 29〜30 行目）、アプリが `Editor.createNodeId()`（`super_editor/lib/src/core/editor.dart` 46 行目）で作る。`ReplaceNodeRequest` は新しい node の id をそのまま使い（`default_editor/multi_node_editing.dart` 645 行目と 668 行目）、前の id を保つのは、アプリが同じ id で作った時だけである（同じファイルの 719 行目）。行 DV4 の「番号の中身はアプリから見えない」を改めることになる。Lexical（`327711e5`）の `replace` も新しい node の key を使い（`packages/lexical/src/LexicalNode.ts` 2015 行目）、前の node の中の選択を新しい node の終わりへ移す（2073 行目）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8118632940)。設計書 §13.1 の `DocumentSelection`）:
  選択は `DocumentSelection(DocumentPosition Anchor, DocumentPosition Focus)` で表す。`Anchor` は選び始めた側の動かない端、`Focus` はキャレットのある動く端である。

Reason:
  Web の選択の API（`Selection.anchorNode` と `focusNode`）と同じ言葉で、Lexical も選択の 2 つの端を `anchor` と `focus` と呼ぶ（`packages/lexical/src/LexicalNode.ts` 2064 行目の `selection.anchor, selection.focus`）。ProseMirror は `anchor` と `head`（prosemirror-state `ffad5d94` の `src/selection.ts` 29・32 行目）、super_editor は `base` と `extent`（`super_editor/lib/src/core/document_selection.dart` 51・62 行目）で、動かない端を最初に置く形は同じである。

Rejected:
  - `Anchor` と `Active`。WinUI は、動く端を「active end」と呼ぶ（Microsoft Learn の `SelectionOptions` の頁、`StartActive`）。ただし同じ列挙の `Active` は「欄がフォーカスを持つ」の意味でもあり、読んだ編集器（Lexical、ProseMirror、super_editor）に、端の名前に `Active` を使う物は無い

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8285031252)。設計書 §13.1「区切りの線の位置」）:
  区切りの線の前（`Offset` 0）で Backspace、後（`Offset` 1）で Delete を押し、その側の隣が文字のブロックの時は、キャレットをそのブロックの終わり（前の時）か始まり（後の時）へ動かし、何も消さない。隣も線の時の動きは決めていない（提案（オーナーの確認待ち）: その線を消す）。

Reason:
  線の上のキャレットが行き止まりにならず、隣の段落の文字を、線を越えて 1 字消すこともない。上流で線の前と後にキャレットを持つのは super_editor だけで、同じくキャレットを前か後のブロックへ動かす（`068a20d3` の `super_editor/lib/src/default_editor/common_editor_operations.dart` 1174 行目と 1258〜1298 行目の前へ、947〜953 行目の後へ）。ProseMirror・Tiptap・Lexical は、線を 1 つのノードの選択で持つので、この位置が無い。

Rejected:
  - 隣の段落の、線に近い 1 字を消す。キャレットの側と逆の線を越えて文字が消え、どこが消えたかが見えない
  - 何もしない（キャレットも動かさない）。Backspace を押し続けても、キャレットが線の前から先へ進まない

## 書式のある文字を編集する欄の、一覧・引用・コード・表の動き（行 RT1a〜RT1e、Issue #2026）

上流の版は、設計書 §13.1「一覧・引用・コード・表の動き」の初めにある。

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8304355306)）:
  いちばん上の項目の Tab は何もしない。いちばん外の項目の Shift+Tab は段落に戻す。引用の最初の段落の先頭の Backspace は、その段落を引用の外へ出す。コードブロックの先頭の Backspace は、中身があっても段落に変える。

Reason:
  いちばん上の項目を深くすると、中身の無い親の印だけの行ができる。ほかの 3 つは、見出しと項目の先頭の Backspace、空の項目の Enter で先に普通の段落へ戻すという決定と、同じ形になる。

Rejected:
  - いちばん上の項目も深くする。Lexical（`packages/lexical-list/src/formatList.ts` 626〜642 行目）、Quill（`packages/quill/src/modules/keyboard.ts` 362〜371 行目）、super_editor（`super_editor/lib/src/default_editor/list_items.dart` 956〜979 行目）はこの形である。3 つとも、深さを項目の数か、項目だけの入れ子で持つ
  - いちばん外の項目の Shift+Tab で何もしない。Lexical の形である（`formatList.ts` 663〜669 行目）。同じ所の Backspace と結果が分かれる
  - 引用の先頭の Backspace で、前のブロックとすぐつなぐ。引用だけを外すキーが無くなる
  - コードブロックは、空の時だけ段落に変える。tiptap は、空の時と文書の先頭の時だけ変える（`packages/extension-code-block/src/code-block.ts` 215〜228 行目）。見出しと動きが分かれる

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8304368162)）:
  表のセルをまたぐドラッグは四角い範囲を選ぶ。全部のセルを選んだ Backspace と Delete は、中身だけを消す。新しい表は `RichTextState.InsertTable(rows, columns)` で入れる。Tab と Shift+Tab で深さが変わったら、新しい段を読み上げる（「2 段目」、"Level 2"）。

Reason:
  四角い範囲なら、1 つの列だけを選べる。ProseMirror と Lexical も同じである。中身を消すつもりで表を失うことが無く、表はメニューから消せる。表を入れる命令が無いと、表はアプリが渡した物と貼った物だけになる。深さは、キーだけで使う人に、ほかに伝わる道が無い。

Rejected:
  - 文の順で、間のセルの全部を選ぶ。列だけを選べない
  - 全部のセルを選んだら表ごと消す。tiptap の形である（`packages/extension-table/src/table/utilities/deleteTableWhenAllCellsSelected.ts`）。消すつもりの無かった表を失う
  - 表を入れる命令を足さない
  - 深さの変化を知らせない。行を読み直すまで、変わったことが分からない

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8304450761)）:
  チェックの四角は、押すか Alt+Enter で切り替える。表の右クリックのメニューには、行と列と表の 7 つの項目をそのまま並べる。表のすぐ後の、文字のある段落の先頭の Backspace は、何も消さずに最後のセルへ移る。表の外から途中のセルまでの選択は、表の全体を選ぶ。

Reason:
  マウスを使わない人も印を付けられる。メニューは 1 回で押せる。表の後の Backspace は、区切りの線の横のキーと同じ考えである。外からの選択は、四角い範囲とも文の順とも読めるので、表の全体にそろえると、消える物が見えている物と合う。

Rejected:
  - 四角のキーは作らない。Lexical は、四角にフォーカスを移して Space で切り替える（`packages/lexical-list/src/checkList.ts` 225・246 行目）
  - 7 つの項目を「表」の中に入れる。メニューは短くなるが、1 段開く
  - 表の後の Backspace で、表の全部のセルを選ぶ。ProseMirror は、前のブロックを選ぶ命令を持つ（prosemirror-commands の `src/commands.ts` 138〜151 行目）。もう 1 回の Backspace で、表の中身が全部消える
  - 途中のセルまでだけを選ぶ

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2026#issuecomment-8304477995)）:
  最後のセルの Tab で行が増えたら読み上げる。一覧の深さに上限を付けない。公開の名前と、細かい動きの 12 個は、設計書のとおりにする。

Reason:
  次のセルへ移っただけか、表が増えたかは、読み上げが無いと分からない。Tab は 1 回に 1 段で、いちばん上の項目は深くできないので、急に深くはならない。読み込んだ深い一覧も、そのまま直せる。行と列の命令が `RichTextState` にあれば、アプリは自分のボタンからも使える。

Rejected:
  - 行が増えたことを知らせない
  - 6 段までにする。super_editor は 6 を超えない（`super_editor/lib/src/default_editor/list_items.dart` 971 行目）
  - `RichTextState` の命令は `InsertTable` だけにする。アプリが自分で作るボタンから、行や列を足せない

## 伸ばした辺から絵の高さを決める（Issue #2270）

Decision（[2026-12-27 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2270#issuecomment-8120361434)。設計書 §5「大きさ」）:
  大きさを指定しない `Image` は、容器が伸ばして決めた辺（Flex の交差軸の stretch、Block の auto の幅）を指定した辺と数え、もう一方を比から決める。幅 30 の Block の中の 40×20 の絵は 30×15、幅 60 の Block の中では 60×30 になる（広い Block で広がるのは、[2027-01-01 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2270#issuecomment-8283696513)）。広げたくない時は、`Width` か `MaxWidth` を指定する。絵の測る関数は、レイアウトの時にも決まった大きさを受け取る。ほかの測る関数と文字の葉は、今までどおり Taffy の形で、レイアウトの時は空きだけで測る（Taffy の fixture の、文字に似た測る関数が Chrome と合うため）。

Reason:
  伸ばした Flex の列の中の絵（CSS も 30×15）と、Block の中の絵が同じ大きさになる。Flutter の `Image`（きつい幅の制約で比を保つ）と Avalonia の `Image`（`Stretch.Uniform`）も比を保つ。今の 30×20 は、絵の上下に空きを作り、比とも CSS とも合わない。

Rejected:
  - Chromium の `img` の形（置き換え要素の auto の幅は、絵の幅のまま。40×20 で Block からはみ出す）。伸ばした Flex の列の中の絵（30×15）と値が変わる
  - 絵より広い Block では広げない形（CSS のふつうの Block の `img` は、auto の幅が絵の幅のまま。CSS 2.1 §10.3.2。幅 60 の Block で 40×20）。伸ばした Flex の列の中の絵（CSS でも 60×30）と、Box と Column で大きさが変わる。WinUI と Avalonia の `Image` も、既定で広げる
  - Taffy の形（葉はレイアウトの時に測る関数へ決まった大きさを渡さない、`leaf.rs` の `RunMode::PerformLayout`）。比による高さが「測った高さより低くならない」ので、30×20 が残る

## 予定表の標準の入力の画面の、リソースの欄（行 SC9、Issue #2294）

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2294#issuecomment-8284630563)。設計書 §13.1「予定表のタイムライン」の「入力の画面」）:
  開始と終了の下、分類の上に、ラベル「リソース」と、印の付く一覧（`Fluent.ListBox`、複数選択、高さは最大 160 でスクロール）を置く。

Reason:
  選べる行と選んだ行が、開かずに一度に見える。複数選ぶのに、開いて閉じる手間が無い。

Rejected:
  - 分類の欄と同じ、1 行の欄を開いて選ぶ形。画面は小さいが、選んだ行が 2 つ以上の時に 1 行に収まらず、選ぶたびに開く必要がある

## WebView の新しい窓、開発者ツール、データの置き場所、ランタイムが無い時（行 WV1、Issue #1810）

Decision（[2027-01-02 にオーナーが 4 つとも決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8296346291)。設計書 §5.0.6「行 WV1 の作り」の決定 13〜16）:
  頁が求めた新しい窓は開かず、アプリに知らせる。開発者ツールは初めは使えず、設定の項目 1 つで使えるようにする。データは人ごとに `%LOCALAPPDATA%` の下のアプリの名前のフォルダーに置き、アプリが別の場所を指定できる。ランタイムが無い時は、部品の箱に英語か日本語の 1 文と取りに行くリンクを出し、アプリが文を替えられる。

Reason:
  WebView2 の初めの値のままだと、頁が XylemUI の外の窓を開き、配った exe で誰でも開発者ツールを開け、データは exe の横に置かれる（EDGE `concepts/user-data-folder.md` 102〜114 行目）。`Program Files` の下の exe では、そこに書けない。ランタイムが無い時に何も出さないと、使う人には空の箱しか見えない。

Rejected:
  - 新しい窓を WebView2 のポップアップの窓で開く（WebView2 の初めの値、REF `icorewebview2.md` 421 行目。XylemUI の窓でなく、テーマも a11y の木も外れる）
  - 開発者ツールを初めから使えるようにする（WebView2 の初めの値、REF `icorewebview2settings.md` 112〜118 行目。配った exe で頁の中を誰でも見て書き換えられる）
  - データを exe の横に置く（WebView2 と WinUI 3 の初めの値、MUX `WebView2.cpp` 877〜899 行目。上の理由）
  - ランタイムが無い時は、アプリに状態で知らせるだけにする（アプリが書き忘れると、空の箱だけが出る）

## WebView の許可、ダウンロード、ホストのオブジェクト、読み込む間の色（行 WV1、Issue #1810）

Decision（[2027-01-02 にオーナーが 4 つとも決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8297744350)。設計書 §5.0.6「行 WV1 の作り」の決定 17〜20）:
  アプリが決めていない許可の求めは、WebView2 の窓で利用者に尋ねる。ダウンロードは WebView2 の表示を出し、アプリは止める、保存先を変える、隠すことができる。ホストのオブジェクトの口は作らず、WebView2 の設定も切る。読み込む間はテーマの窓の地の色を出し、アプリはほかの色か透明を選べる。

Reason:
  許可とダウンロードは、WebView2 の初めの動きが利用者に見える形で、WinUI 3 と Avalonia もそのままにする。アプリは知らせで先に決められる。ホストのオブジェクトは、頁の JavaScript にアプリの物を直に渡すので、頁が変わっても呼べてしまう。やりとりはメッセージで足りる。白の地は、暗いテーマの窓で読み込みのたびに光る。

Rejected:
  - アプリが決めていない許可の求めを、いつも断る（頁の機能が、知らせないまま動かなくなる）
  - ダウンロードの表示を隠し、アプリに任せる（flutter-webview-windows の形、`webview.cc` 377〜384 行目。アプリが書かないと、利用者にはダウンロードが見えない）
  - ホストのオブジェクトを使えるようにする（WinUI 3 の形。上の理由）
  - 読み込む間を白にする（WinUI 3 の初めの値、MUX `WebView2.cpp` 42〜43 行目。上の理由）

## WebView の名前と、頁を開けなかった時（行 WV1、Issue #1810）

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8297769216)。設計書 §5.0.6「行 WV1 の作り」の決定 21・22）:
  頁を持つ `WebViewController` と、見せる部品 `WebView` を分け、名前に `WebView2` を入れない。頁を開けなかった時は、WebView2 自身の失敗の頁を出し、アプリにも `NavigationCompleted` で知らせる。

Reason:
  `ExternalSurface` と `ExternalSurfaceView`（§5.0.5）と同じ分け方で、アプリは持ち主を木の外に持ち、部品を置き直せる。行 WV2・WV3 で macOS（WKWebView）と Linux（WebKitGTK）も同じ名前で出すので、Windows の部品の名前を入れない。失敗の頁は、WinUI 3、Avalonia、flutter-webview-windows も WebView2 の物をそのまま出す（担当の調べ）。

Rejected:
  - 名前に `WebView2` を入れる（`WebView2Controller` など。macOS と Linux で同じ名前が使えない）
  - XylemUI の失敗の画面を出す（頁ごとの失敗の理由は WebView2 の頁の方が詳しく、言葉もランタイムが訳す。アプリが自分の画面を出したい時は、`NavigationCompleted` で出せる）

## 固定する列の数を後から変える（行 DG1d、Issue #2329）

Decision（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8285150033)。設計書 §13.1「編集できる表」の「列の固定」）:
  `TableOptions` と `DataGridOptions` の `FrozenCount` を `IReadOnlySignal<int>?` にする。既定の null は何も固定しない。

Reason:
  アプリは「先頭の列を固定」のようなメニューを、表を作り直さずに作れる。Avalonia 12.1.2 の `FrozenColumnCount` も、表を出した後に変えられる（`DataGrid.cs` 305〜316 行目）。

Rejected:
  - 行 V2D の `int` のまま、表を作る時に 1 度だけ渡す。数を変えるには表を作り直すことになり、スクロールの位置と編集中の値を失う

## グループの見出しの行が今の行の時の CurrentCell（行 DG1e、Issue #2361）

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2361#issuecomment-8296828665)。設計書 §13.1「行のグループの形」）:
  見出しの行が今の行の間、`CurrentCell` は `null` である。覚えていた列は表の内に持ち、↓ でデータの行へ戻るとその列に戻る。今のグループをアプリが読む口は足さない。

Reason:
  公開の型 `Signal<DataGridCellKey<TKey, TColumnKey>?>` を変えずに済む。Avalonia DataGrid 12.1.2 も、見出しの上では今の行の項目を `null` にする（`DataGrid.cs` 1885〜1888 行目）。WinUI の TableView（microsoft-ui-xaml `63a885f3d6`）は、今のセルをアプリに見せない。口は後から足しても、今のアプリは壊れない。

Rejected:
  - 見出しも表せる値にする（`CurrentCell` の型に見出しの鍵を足す）。公開の型が変わり、今のセルを読むアプリが全部、見出しの場合を扱う必要が出る。上流の 2 つにも、今のグループを渡す口は無い

## グループのある表の下の一覧の項目（行 DG1e、Issue #2361）

Decision（作り手の選択。設計書 §13.1「行のグループの形」の「作り手の選択（案 b）」）:
  表の下の一覧の項目は、開いたグループの行を、線の順に並べた物にする。見出しは、項目を持たない行として挟む。

Reason:
  閉じた行が選択から外れること（1 巡目の 3）と、Ctrl+A が見える行だけを選ぶことが、一覧の「消えた行」の決まりのまま成り立つ。ListBox のグループ版も同じ形である。

Rejected:
  - 案 a: 一覧の項目を全部の行のままにし、閉じた行を隠す。閉じた行を選択から外すこと、Ctrl+A を見える行に限ること、↑↓ で隠れた行を飛ばすことを、どれも一覧の外で別に作ることになる
  - 開閉のたびに線と一覧を作り直す。開閉したグループの行だけでなく、全部の行の線と一覧の索引を作り直すので、1 回の費用が全部の行の数に比例する。差し込む形の費用は、開閉したグループの行の数に比例する。参考（JIT、作り手の PC。N100 の値ではない）: 10 万行の 10 グループで、作り直す形（ff55c4430）の開閉 1 回は 26.9 ms と 5.87 MB、差し込む形（8e453f1b7）は 12.0 ms と 736 KB だった

## WebView の頁の中の道具、答えを待つ口、Windows 以外、頁の言葉（行 WV1、Issue #1810）

Decision（[2027-01-02 にオーナーが 4 つとも決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8297858535)。設計書 §5.0.6「行 WV1 の作り」の決定 23〜26）:
  右クリックのメニュー、状態の帯、拡大、`alert` の窓は初めから使える。許可とダウンロードの知らせで、アプリは答えを待ってから決められる。Windows 以外では、対応するまで部品の箱に 1 文を出し、状態 `Unsupported` で知らせる。`Language` を指定しない時は、アプリの表示言語をブラウザーに伝える。

Reason:
  どれも WebView2 の初めの値か、WinUI 3 と Avalonia と同じ形で、頁を作る人が見込むブラウザーの動きになる。尋ねる画面はアプリの物なので、答えはその画面が閉じた後に来る。言葉は、アプリの画面と頁とメニューで揃う。

Rejected:
  - メニューと状態の帯を切る（flutter-webview-windows の形、`webview.cc` 82〜83 行目。リンクを新しいタブで開くなどの、使う人が見込む操作が消える）
  - 許可とダウンロードは、知らせの関数の中で決めるだけにする（アプリが自分のダイアログで尋ねられない）
  - Windows 以外では、部品ごとに形を決める（どのアプリも同じ所で同じ知らせを書くことになる）
  - `Language` を指定しない時は、Windows の表示言語に任せる（アプリが Windows と別の言葉で動く時に、頁とメニューだけが別の言葉になる）

## WebView の待つ口と、引数の型の名前（行 WV1、Issue #1810）

Decision（[2027-01-02 にオーナーが 2 つとも決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8298994966)。設計書 §5.0.6「行 WV1 の作り」の決定 27・28）:
  答えを待つ口は、`WebPermissionRequest` と `WebDownload` の `GetDeferral()` で、`WebDeferral`（`IDisposable`、`Complete()` と `Dispose()`）を返す。部品は `Web.WebView(controller, options)` で置き、知らせの引数の型は `WebNavigationStarting`、`WebNavigationCompleted`、`WebPermissionRequest`、`WebDownload`、`WebMessage`、`WebNewWindowRequest`、`WebProcessFailure` とする。

Reason:
  WebView2 の COM と WinUI 3 が、同じ `GetDeferral` と `Complete` の形を使う。WebView2 を知る人は、説明を読まずに書ける。`using` で書けば、例外で抜けた時も待ちが終わる。

Rejected:
  - 知らせごとに、答えを返す async の関数を 1 つ渡す形（例: `Func<WebPermissionRequest, Task>`。WebView2 と WinUI 3 の形と違い、イベントに関数を何人も付けられない）

## 拡大した WebView の頁（行 WV1、Issue #1810）

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8307240185)。設計書 §5.0.6「拡大した頁の描き直し」）:
  アプリの変形が頁を拡大する時、動く間は絵を伸ばし、止まったらその大きさで描き直す。描き直すのは 4 倍までで、それより上は伸ばす。拡大率が 300 ms 変わらなければ止まったとみなす。箱より小さく見せる時は、1 倍で描いた絵を縮める（この 2 つは[2027-01-02 の続きの決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8308485413)）。

Reason:
  伸ばしただけの頁は、文字の縁がぼやけたまま残る。XylemUI の文字は、拡大が止まるとくっきりする（行 R13）ので、頁だけがぼやけて見える。4 倍で止めるのは、頁のプロセスの GPU のメモリが、240×150 の小さな頁でも 5.3〜6.0 MB から 24〜31 MB に増えるためである（i7-1065G7、125 %）。300 ms は、拡大が動く文字（行 R13）と同じ値で、頁の周りの文字と頁が同じ時にくっきりする。

Rejected:
  - 伸ばすだけにする（WinUI 3 と Flutter の webview_windows の形。作りは要らないが、止まった後もぼやけたままである）
  - 止まったとみなすまでを 100 ms にする（拡大の変わり方がゆっくりだと、動く途中で何度も描き直す）
  - 止まったとみなすまでを 500 ms にする（描き直しは減るが、ぼやけた絵が長く残る）
  - 箱より小さく見せる時も、その大きさで描き直す（小さな字はくっきりするが、縮めるたびに描き直しが起きる）
  - `put_ZoomFactor` で頁を拡大する（`SetBoundsAndZoomFactor`。3 回とも、4 倍で頁から見える高さが 151 から 150 に変わり、頁が並べ直された。頁の拡大は、利用者が Ctrl+ホイールで変える値でもある）
  - 画素の大きさ（`Bounds`）と `RasterizationScale` を 2 つの呼び出しで変える（1 つの呼び出しで済む形に比べて利点が無い。重い頁の 4 倍で、GPU のメモリが 31 MB でなく 36 MB になった）

## WebView の頁の色（行 WV1、Issue #1810）

Decision（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8309081884)。設計書 §5.0.6「頁の色と XylemUI の色」）:
  色のプロファイルを持つ画面で、頁の色を XylemUI の部品の色にそろえない。起動の引数 `force-color-profile` は渡さない。違いは、知られた違いとして設計書に書く。

Reason:
  頁の色は Edge と同じで、画面に合った色になる。Microsoft は、製品でブラウザーの引数を使わないように書いている（edge-developer の `webview2/concepts/webview-features-flags.md` 21〜24 行目。いつでも無くなったり変わったりしうるため）。WinUI 3 の部品も、言葉の設定だけを渡す（MUX `WebView2.cpp` 892〜903 行目）。測った違いは、頁の `#2060E0` が `#4755DB` に見え、灰色の `#404040` は同じだった（[Issue #1808 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8084592450)）。

Rejected:
  - `--force-color-profile=srgb` をいつも渡す（XylemUI と同じ色になる見込みだが、写真や動画の色が画面に合わなくなり、HDR の表示も失う。Chromium 6bafe861 の `ui/display/win/screen_win.cc` 289〜302 行目）
  - 渡すかどうかを、アプリが選べる設定にする（Microsoft の注意書きに反する引数を、公開の API にすることになる）

## 文書の表示の行の単位、引用の飾り、一覧の字下げ（行 DV6、Issue #2344）

Decision（[2027-01-02 にオーナーが 3 つとも決定](https://github.com/YUKIKEDA/XylemUI/issues/2344#issuecomment-8302355910)。設計書 §13.1「文書の表示」の「行」と「見た目の口」）:
  文書の表示は、一覧の項目の中のブロックと引用の中のブロックを、1 つずつ行にして仮想化する。表は全体を 1 つの行のままにする。`DocumentLook.Quote` は、引用の全体を包む関数をやめ、1 つの枠を行ごとに切った切れを描く関数にする（CSS の `box-decoration-break: slice` と同じ見え方）。一覧の項目の中身は決まった字下げから始め、印はその中に右寄せで置く。字下げの幅は `DocumentLook` の新しい値で変える。
  `Quote` は `Func<QuoteSlice, Element>` で、`QuoteSlice` は `Content`・`IsFirst`・`IsLast` を持つ値である。字下げの値は `float? ListIndent` で、null は字の大きさの 2.5 倍である（型と名前は [決定（Issue #2344 のコメント 8302444524）](https://github.com/YUKIKEDA/XylemUI/issues/2344#issuecomment-8302444524)）。

Reason:
  1 万項目の一覧 1 つの文書では、1 字打つたびに一覧の全部を作り直していた（N100、NativeAOT、job 71 で、変更 117 ms、その後のフレーム 469 ms と 61.8 MB）。項目ごとの行にすれば、打った項目の行だけを作り直す。
  表は列の幅が全部のセルで決まるので、行に分けても全部のセルを測ることになる。Chromium も表を仮想化しない。
  引用を行に分けると、全体を包む関数は包む相手を失う。切れを描く形なら、帯、背景、角の丸みが 1 つの枠につながって見える。
  項目を行に分けると、全部の項目の印を見て幅をそろえられない。Chromium（`list-style-position: outside`）と super_editor（`defaultListItemIndentCalculator`）も、決まった字下げに右寄せの印である。

Rejected:
  - `Quote` を、引数が 3 つの `Func<Element, bool, bool, Element>` にする（呼ぶ側で、どの bool がどれかが読めない）
  - `ListIndent` の既定を決まった数にする（Plain の見た目が、大きさを自分で持たないことに合わない）
  - 表も、表の行ごとに分ける（列の幅を決めるのに、初めに全部のセルを測る。初めに出すまでの時間がセルの数に比例する）
  - 一覧の項目だけを分ける（長い引用は、1 字ごとに全部を作り直すまま）
  - `Quote` を今の関数のまま行ごとに呼ぶ（四辺の枠や角の丸みが、行ごとに繰り返される）
  - 一覧ごとに、いちばん長い印の幅にそろえる（上流のどれとも違う。番号が 1 桁増えるたびに、全部の項目の中身が動く）

---

## 表の絞り込み（行 DG1c、Issue #2347）

Decision（2027-01-02 にオーナーが決定。Issue #1822 の [1〜3](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8285916387)、[4〜7](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8285949445)、[8・9・10・12](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8285999704)、[11・13・14・15](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8286020171)、[見た目](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8296634910)、[口の名前](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8296982812)、[残りの 3 点](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8297275043)、[後から答える形](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8302238371)、[文言の名前](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8304861041)、[Tab と英語の文言 4 つ](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8305042637)。設計書 §13.1「絞り込みの形」）:
  見出しのボタンか Alt+↓ で、見出しの下に値の一覧を開く。一覧は、ほかの列の絞り込みで残る行のセルの文字を、1 行ずつにまとめて出す。表は列ごとに隠した文字を覚え、OK で当てる。アプリは `FilterRows` と `FilterValues` で行と一覧を差し替えられ、どちらも `CancellationToken` を受けて `Task` で答える。

Reason:
  隠した文字を覚えると、後から足した行や新しい値の行が見える。残る行の値だけを出すと、選んでも何も見えない値が並ばない。OK で当てると、100 万行の表でも、印を変えるたびに絞り直さない。行がデータベースにあるアプリは、行と一覧の両方を自分で作る必要があり、答えを待つ間も画面を止めない。

Rejected:
  - 一覧に全部の行の値を出す（ほかの列で隠れた行の値も並び、選んでも何も見えない値が出る）
  - 印の付いた値を覚える（後から足した行や、確定で新しい値になった行が隠れる。WinUI.TableView の形）
  - セルで同じ文字に見える値を、値ごとに分ける（一覧に同じ文字の行が 2 つ並ぶ）
  - 印を変えるたびに表へ出す（100 万行では、印のたびに絞り直す）
  - ボタンを、乗せた時と絞った時だけ出す（キーやタッチで見つけにくい）
  - 見出しから Ctrl+Enter で開く（Alt+↓ は、一覧を開く Windows のふつうのキーである）
  - 見えなくなった行を、選んだままにしておく（見えない行が、コピーや削除の対象に残る）
  - 合う行が無い時に何も出さない（空の表が、壊れたように見える）
  - 値の横に行の数を出す（WinUI.TableView の既定も出さない）
  - 一覧を最初の 10,000 の値までにする（Excel の形。それより後の値を選べない）
  - 列ごとの解除だけを置く（全部の列を解くのに、列の数だけ操作が要る）
  - 絞った後に、残った行の数を知らせない（目で見ないと、何行残ったか分からない）
  - アプリが差し替えられるのを `FilterRows` だけにする（一覧の値も、データベースにしか無いことがある）
  - 絞り込み中の印を、ハイコントラストの時だけ塗りつぶしに替える（ほかの配色では、印が色だけで分かれる）
  - `FilterRows` と `FilterValues` を、答えをその場で返す形にする（データベースに任せると、答えが来るまで画面が止まる）

## 画面を止めない並べ替えと絞り込み（行 DG1j、Issue #2466）

Decision（2027-01-02 にオーナーが決定。Issue #1822 の [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8302158063)、[2 巡目の 1 つ目](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8302212360)、[2 巡目の 2 つ目](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8302238371)、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8302596842)、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8302660535)、[5 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8302806711)。設計書 §13.1「画面を止めない並べ替えと絞り込み」）:
  表は裏のスレッドで比べ、並べている間は前の順の行を見せて、終わったら一度に入れ替える。値を直した時は、直した行だけを移す。`SortRows` は `CancellationToken` を受け取り、`Task` で答えを返す。絞り込みも同じ形にする。

Reason:
  100 万行の並べ替えは Intel N100 で 1,146〜1,486 ms かかり、UI スレッドで並べると、その間は画面が止まる（PR #2266）。前の順を見せておけば、待つ間も読む、動く、選ぶことができる。

Rejected:
  - 並べている間は行を隠して「並べ替え中」を出す（古い順を見誤らないが、押すたびに表が消える）
  - 矢印をすぐ変えるだけで、輪を出さない（zed の形。行がまだ前の順なのに、並んだように見える）
  - 輪が出ている間にほかの見出しを押した時、その列でも 0.4 秒待ってから輪を出す（押すたびに輪が消え、止まったように見える）
  - 並び終わってから矢印を変える（押しても反応が無いように見える）
  - 並び終わるまで、見出しの次の押下を受けない（押し間違えた時も、終わるまで待つことになる）
  - 編集の途中で並び終わったら、その場で確定して入れ替える（打ちかけの値が確定される）
  - 並べている間は編集を始めさせない（待つ間に直せない）
  - 値を直すたびに、裏で全部を並べ直す（100 万行では、直した行が 1 秒ほど後に動く）
  - 最初に開く時に、アプリの順で先に見せる（開いた直後に行が動く）
  - 長い並べ替えを読み上げで知らせない（行がいつ入れ替わったか、目で見ないと分からない）
  - 行が変わって表が自分から呼び直した時も、読み上げで知らせる（行が届き続ける表では、読み上げが何度も続く）
  - `SortRows` を、答えをその場で返す形のままにする（データベースに任せると、答えが来るまで画面が止まる）
  - 足した行を、並び終わる前に一番下へ出す（早く見えるが、並び終わると動く）
  - アプリが行を変えるたびに、最初から並べ直す（1 回の並べ替えより短い間隔で行が届く表は、いつまでも並ばない）
  - `SortRows` の答えを待つ間に足した行を、すぐ一番下に出す（足したことはすぐ分かるが、並んでいない行が下にたまり、答えのたびに動く。AG Grid のサーバー側に近い形）
  - 行が変わるたびに `SortRows` の呼び出しを取り消して呼び直す（行が届き続ける間、答えがいつまでも出ない）
  - `FilterRows` が失敗した時、待っていた行を次に成功するまで出さない（合わない行は見えないが、足した行が見えないままになることがある）
  - 失敗しても、矢印を新しい向きのまま残す（並んでいないのに、並んだように見える）
  - `Value` と `Comparer` の両方を裏で呼ぶ（`Value` がシグナルを読む表は、並べ替えられなくなる）
  - 両方を UI スレッドで分けて呼ぶ（1 フレームに 4 ms 使うと、100 万行を比べるだけで約 290 フレーム、60 Hz で約 5 秒かかる計算になる）
  - 絞り込みは UI スレッドのままにする（100 万行では、絞るたびに約 0.09 秒止まる）

## 辞書で単語を切る言葉（行 T26、Issue #2488）

Decision（[2027-01-02 にオーナーが 3 つとも決定](https://github.com/YUKIKEDA/XylemUI/issues/2488#issuecomment-8303238223)。設計書 §4.15）:
  タイ語・ラオス語・クメール語・ビルマ語の単語の切れ目は、ICU4C の単語の一覧から作った辞書を XylemUI に組み込んで探す。辞書はどのアプリにも入れる。折り返しだけでなく、Ctrl+←・Ctrl+→、単語ごとの削除、ダブルクリックの選択、読み上げの単語も、同じ切れ目を使う。手順は ICU4C の `dictbe.cpp` を C# に写す（作り手の選択）。

Reason:
  Flutter と Chromium は ICU の辞書で切る。組み込んだ辞書なら、Windows・Linux・macOS で同じ文が同じ所で切れ、テストも同じ結果になる。辞書の表は試しに作って 949,838 バイトだった。手順を ICU4C にそろえると、ブラウザーと Windows の `icu.dll` と同じ切れ目になる。

Rejected:
  - Windows に入っている ICU（`icu.dll`）の辞書を使う（exe は増えないが、ICU の版が Windows の更新で変わり、切れ目が変わりうる。Linux では `libicu` を求めないと決めているので、OS ごとに結果が分かれる）
  - 小さい学習モデル（ICU4X の LSTM、4 つで 299,232 バイト）を使う（辞書より遅く、ブラウザーと切れ目が違いうる。ICU4X の `components/segmenter/src/line.rs` 364〜367 行目）
  - アプリが選んだ時だけ辞書を入れる（これらの言葉の文は、利用者の入力やファイルから、どのアプリにも入りうる。選ばなかったアプリでは単語の途中で折り返される）
  - 折り返しだけに辞書を使い、単語の移動は今のまま 1 字ずつにする（キャレット、選択、読み上げの単語が、折り返しの切れ目と合わない）
  - DirectWrite の行の区切りを使う（この機械で確かめると、タイ語しか切らず、ラオス語・クメール語・ビルマ語は切らなかった）
  - ICU4X の辞書の手順を写す（最も長い語を取るだけで先の語を見ないので、ブラウザーと違う切れ目になりうる。`components/segmenter/src/complex/dictionary.rs` 29〜118 行目）
  - ICU4X を静的にリンクする（1 つの exe には収まるが、改行の候補の列挙が 2 つの実装に分かれる）

## 縦書き（行 P03c、Issue #2487）

Decision（2027-01-02 にオーナーが決定。Issue #2487 の [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303187176)、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303293198)、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303404447)）:
  縦書きにできるのは、並べる箱、文字の葉、入力欄である。名前は CSS に合わせる（`WritingMode`、`TextOrientation`、`CombineDigits`、`CombineUpright`）。字の向きはアプリが選べ、縦中横は範囲の指定と自動の両方を持つ。横書きでも縦書きでも同じ意味の `InlineSize`・`BlockSize`・`PaddingLogical`・`MarginLogical` を足す。縦のホイールは文の先へ進め、`vert` の無い書体の「、」「。」は右上へ移す。縦書きの下線は、日本語と中国語では右、ほかの言語では左に引く。設計は §3.6 と §4.16。

Reason:
  WinUI、Flutter、Avalonia、GPUI には縦書きが無く、同じ範囲を持つのは CSS Writing Modes 4 だけである。名前と動きを CSS に合わせれば、仕様の文で決まりを引ける。

Rejected:
  - すべての部品を縦書きにできる形（上流の UI の枠組みに例が無く、右から左の配置と同じ規模の作業がもう 1 つ増える）
  - 字の向きを `Mixed` だけにする形（1 語を立てる、寝かせることができない）
  - 縦中横を範囲の指定だけにする形（日付の数字のたびに、アプリが範囲を書く）
  - 大きさと余白を画面の向きだけで書く形（横書きと縦書きを切り替える画面で、アプリが向きごとに値を書き分ける）
  - 縦のホイールを、横にだけスクロールする箱で使わない形（縦書きの長いページを、Shift を押さないと読み進められない）
  - `vert` の無い書体の「、」「。」を、書体の描くまま左下に置く形（縦書きとして読みにくい）
  - `vrt2` で寝かせる形（登録簿が `vert` との併用を禁じ、CSS も使わない）
  - ← と → を次の字と前の字にする形（画面の向きと合わず、正しいとする上流が無い）
  - 縦書きの下線を、言語によらずいつも右に引く形（CSS の既定のスタイルシートは、右を日本語だけに書く）

## 本格的なコードエディタの形（行 CE1、Issue #2494）

Decision（[1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8303482766)、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8303578825)、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8304132581)、[4 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8304542566)と[5 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8304548116)で、オーナーがどれも推奨の案を決定。設計書 §13.1「本格的なコードエディタ」）:
  カーソルを足す操作は VS Code と同じにする。カーソルと同じ行の数の文字を貼ると、1 行ずつ配る。読み上げには主のカーソルを渡し、数を知らせる。
  変換は全部のカーソルに書き、写しと切り取りは全部のカーソルから取る。打つ・消す・貼るは全部のカーソルで 1 回の「元に戻す」にまとまる。重なったカーソルはまとめ、Esc で主のカーソル 1 つに戻る。
  macOS と Linux のキーは VS Code 1.151.1 の既定にする。Enter では、アプリの規則をかっこより先に見る。自動で足した閉じる方は上書きでき、すぐの Backspace で対を消す。全部の置き換えは 1 回の「元に戻す」で戻る。
  折りたたみの範囲は字下げから作り、アプリは `FoldRanges` で替えられる。畳んだ行の後ろに「⋯」を出す。検索が畳んだ所の中で見つけたら開く。
  検索の正規表現は、コードの欄を使うアプリにだけ入れる。置き換えの書き方は、.NET の `$1`・`${名前}`・`$&` に VS Code の `\n`・`\t`・`\u`・`\U`・`\l`・`\L` と形を保つ切り替えを足す。
  時間の上限に着いた時は「検索に時間がかかりすぎました」と出し、途中までの件数は出さない。
  言語ごとの設定は、値の表 `CodeLanguage` で書く。tree-sitter の文法は、XylemUI が言語ごとのパッケージで出す。
  作りの選択: 正規表現は、`\n` も `\r` も無ければ 1 行ずつ掛ける。普通の .NET の正規表現を時間の上限付きで使う。文法の全体を読む口は、編集と写しを受けて変わった範囲を返す形にする。tree-sitter は自分でビルドして静的に結ぶ。

Reason:
  VS Code は、いちばん使われているコードエディタで、利用者の指の動きと期待はその形にそろっている。AvaloniaEdit、Flutter の 2 つの部品、TextControlBox は、複数のカーソルを持たない。
  AccessKit は選択を 1 つしか渡せない（`adapters/windows/src/node.rs` 1475〜1483 行目）。VS Code も、主の選択だけを渡す（`screenReaderSupport.ts` 118〜124 行目）。
  字下げから作れば、言語の設定の無い欄でも畳める。VS Code も、言語が範囲を出さない時は字下げで作る。
  実行時の正規表現は、実行ファイルを 393 KB 大きくする（行 B9 で測った値）。コードの欄を使わないアプリに、その分を負わせない。
  値の表なら、VS Code の `language-configuration.json` をそのまま写せる。言語ごとにコードを書かなくてよい。
  .NET の正規表現は、塊に分かれた文字を受けない。行ごとに掛ければ、写しの全体を 1 つの連なりに写さずに済む（20 MB の文字で約 40 MB）。
  今ある .NET の tree-sitter の結び付けは、どれも NativeAOT と 1 つの実行ファイルに合わない。AccessKit と wuffs と同じく、自分でビルドすれば静的に結べる。

Rejected:
  - カーソルを Ctrl+クリックで足し、Alt+ドラッグで四角に選ぶ（Scintilla と AvaloniaEdit の形。一番使われている編集器と指の動きが違う）
  - 行の数が合っても、どのカーソルにも全部を貼る（Scintilla の `SC_MULTIPASTE_EACH`。各行の 1 語を貼り分ける使い方ができない）
  - 全部の選択を UIA に渡す（AccessKit の変更が要り、NVDA と Narrator がどう読むかも分かっていない）
  - 範囲は、アプリが渡した時だけにする（AvaloniaEdit の形。言語の設定の無い欄では畳めない）
  - 畳んだ行の後ろに、行の数を出す（調べた上流のどれにも無い）
  - 畳んだ所の中は探さない（見えない所の文字が、件数にも置き換えにも入らない）
  - 正規表現を、アプリが選んだ時だけ入れる（どの編集器にもある機能が、既定では使えない）
  - 置き換えを .NET の書き方だけにする（大文字にする記号と形を保つ切り替えが無い。VS Code で書ける置き換えが書けない）
  - 言語ごとの設定を、打った文字を受けるコードで書く（AvaloniaEdit の `IIndentationStrategy` と flutter_code_editor の `CodeModifier` の形。言語ごとに作り手がコードを書く）
  - 正規表現を `NonBacktracking` で動かす（後方参照と先読みが使えない。VS Code で書ける正規表現が書けない）
  - 正規表現を、いつも写しの全体に掛ける（20 MB の文字で、一時的に約 40 MB のメモリが要る）
  - 文法の全体を読む口を、頼まれた範囲の色を返す形にする（VS Code の範囲の semantic tokens。増分で読む tree-sitter の形と合わない）
  - tree-sitter を C# に移した版（TreeSitter.Managed）を使う（若く、正しさと速さが確かめられていない）
  - tree-sitter の文法をアプリが自分でビルドして結ぶ（アプリの作り手に C のビルドが要る）

## 検索の正規表現と置き換えの細かい動き（行 CE1b、Issue #2494）

Decision（[8 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8305095380)、[9 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8305102535)、[12 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8305545309)、[13 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8305632566)、[14 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2494#issuecomment-8305742584)。設計書 §13.1「本格的なコードエディタ」の行 CE1b）:
  行をまたぐ形の式は、改行を LF にした写しに掛ける（VS Code と同じ）。長さ 0 の一致も数えて置き換える。形を保つ規則、選択の中だけを探す範囲、1 つずつの置き換え、範囲の境は VS Code と同じにする。全部の置き換えの後は、置き換えた数を読む。検索の欄に Alt+Enter と Ctrl+Enter を足す。検索の欄の文言の名前は `find` で始める。

Reason:
  同じ正規表現と置き換えの欄が、VS Code と同じ結果になる。置き換えた数は、VS Code の新しい件数より、何をしたかが分かる（オーナーの選択）。

Rejected:
  - 式の `$` を `(?=\r\n|(?<!\r)\n|\r|\z)` に書き換えて、CRLF の文に掛ける（`$` は直るが、`\W` が CRLF の改行に 1 字として合わない）
  - 長さ 0 の一致を数えない（`^` で行の頭に字を足す置き換えができない）
  - 形を保つ時に、語の全体で 1 つの形だけを見る（`Foo-BAR` を `baz-qux` にした時、区切りごとの形が残らない）
  - 選択の中だけを探す範囲を、検索のたびにその時の選択にする（Sublime Text の形。一致へ移ると選択が動き、範囲も変わる）
  - 1 つずつの置き換えで、1 回目からキャレットの後の一致を置き換える（何を置き換えるかを見る前に変わる）
  - 範囲の中で始まる一致を、境をまたいでも数える（範囲の外の字まで置き換える）
  - 全部の置き換えの後に、VS Code と同じく新しい件数だけを読む（置き換えた数が分からない）
  - 検索の欄に Alt+Enter と Ctrl+Enter を足さない（VS Code で使えるキーが使えない）
  - 検索の欄の文言の名前の頭を `findBar` にする（`findBarReplacedCount` など。隣の DV3 の `findCount` と形が揃わない）

## 表の行の箱の役（行 AX9、Issue #2455）

Decision（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2455#issuecomment-8302525351)。設計書 §13.1「表」の「行の箱の役」）:
  表・列のあるツリー・編集できる表の行を入れる箱は、公開の役 `SemanticsRole.RowGroup` の節にする。AccessKit の `RowGroup` で、UIA の名前の無い Group になる。

Reason:
  CI の NVDA に 3 つの形を読ませた（[Issue #2455 のコメント 8302497911](https://github.com/YUKIKEDA/XylemUI/issues/2455#issuecomment-8302497911)）。`RowGroup` だけが、行に入る時に「リスト」と読まず、根の行の位置（1の4・1の2）も残した。表・列のあるツリー・編集できる表で同じだった。

Rejected:
  - 箱を今の List のままにする（見出しから行に入ると「リスト」と読み、表なのにリストと聞こえる）
  - 箱を GenericContainer にする（AccessKit が箱を木から外し、根の行の位置の「1の4」が読まれなくなる）
  - `RowGroup` を内部の値にとどめ、公開しない（NVDA に渡る内容は同じだが、アプリが自分の表の行の箱に使えない。オーナーが公開を選んだ）

## 範囲のスライダーのつまみの名前の形（Issue #2534）

Decision（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2534#issuecomment-8305940429)。設計書 §13.1「Slider」の「つまみの名前の形」）:
  `SliderOptions.StartName`・`EndName` を `Func<string>?` にする。部品は effect の中で呼び、関数が読む signal が変わると、つまみの名前を書き直す。

Reason:
  前の `string?` は、つまみを作る時に 1 回だけ読んだので、アプリの言語を切り替えても前の言語の名前が残った。Core の `AppMenuItem.Title` がすでに同じ形（読む signal が変わると読み直す `Func<string>`）で、アプリは同じ書き方で済む。Primitives の内部の欄（`TextFieldOptions.PlaceholderSource`、`SliderOptions.DefaultName`）も同じ形である。固定の名前は `static () => "Low"` と書く。

Rejected:
  - `IReadOnlySignal<string>?` にする（アプリは `Computed.Create` で包んで渡すことになる。設定の文字に signal を取る前例が XylemUI に無い）
  - `string?` を残し、`Func<string>?` の欄を別の名前で足す（同じ意味の欄が 2 つずつになる）
  - `string?` のまま、アプリが言語の変化でスライダーを作り直す（Gallery の #2507 の回避。つまみのフォーカスとドラッグの途中が失われ、どのアプリも同じ回避を書くことになる）

## アプリが部品に渡す文字の形（行 LC6、Issue #2547）

Decision（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2547#issuecomment-8307242740)。設計書 §4.11「アプリが部品に渡す文字」）:
  部品が出ている間ずっと見せる、または読ませる文字の 15 行（16 欄）を `Func<string>`・`Func<string>?` にし、部品が effect の中で読む。開いている間だけ出る物（確かめ・入力・知らせ・進み具合のダイアログ、トースト、「バージョン情報」の著作権の行）の文字は `string` のまま残す。

Reason:
  `string` は部品を作る時に 1 回だけ読むので、アプリが言語を切り替えても前の言語の文字が残る。Core の `AppMenuItem.Title` と `SliderOptions.StartName`・`EndName`（Issue #2534）が同じ関数の形で、アプリは一つの書き方で済む。開いている間だけ出る物は、次に出す時にアプリがその時の文字を渡すので、開いたまま言語が切り替わった時だけ前の言語で残る。

Rejected:
  - 開いている間だけ出る物の文字も関数にする（開いたまま言語を切り替える時のためだけに、依頼のたびに関数を書かせることになる。オーナーが文字のままを選んだ）
  - 欄を `string` のまま残し、言語の切り替えで部品を作り直すようアプリに求める（Gallery の #2507 の回避と同じで、フォーカスや入力の途中が失われ、どのアプリも同じ回避を書くことになる）
  - `IReadOnlySignal<string>` で受け取る（Issue #2534 で却下した形。設定の文字に signal を取る前例が無く、関数の形と二通りになる）

## OS の文字の大きさ（行 AX11、Issue #2592）

Decision（オーナーが決定: [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310270769)、[Web ページ](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310298727)、[2 巡目の前半](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310400272)、[2 巡目の後半](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310412380)、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310679462)、1 点ずつの問い（[MaxTextScale](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310842722)、[残る 4 点](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310883625)）。設計書 §4.17）:
  Windows の「テキストのサイズ」に合わせ、文字の葉の効く大きさを WinUI と同じ式で伸ばす。行の高さは同じ割合で伸ばし、文字の入る Fluent の部品の決まった高さは最低の高さにする。アイコンは既定で伸ばさず、`Icon` の `scalesWithText` で選べる。合わせない所と上限は、要素に付ける `TextScaling`・`MaxTextScale` で書く。アプリは `TextScale.Current` で倍率を読み、アプリ全体の倍率を自分の値に置き換えられる。Web ページは頁の描く倍率に掛ける。Linux は v1.0 で合わせ、macOS は 1 倍のまま。

Reason:
  小さい字ほど大きく伸ばす WinUI の式では、本文は読みやすく大きくなり、大きい見出しは窓に収まる。Windows の部品と並べても同じ大きさに見える。伸ばすのは葉の大きさを解く時の 1 回だけなので、layout と描画のフレームの経路は変わらず、100 % の間は何も払わない。

Rejected:
  - どの字も同じ割合で伸ばす（Flutter の Windows と GTK の形）。225 % で 68 の見出しが 153 になり、窓からあふれる。オーナーが WinUI の式を選んだ
  - 行の高さを伸ばさない（WinUI も `LineHeight` の値は伸ばさない。`BlockLayoutHelpers.cpp` 607〜660 行目）。XylemUI の行の高さは決まった値なので、本文の 14/20 が 225 % で文字 27.5 に行の高さ 20 になり、行が重なる
  - 決まった高さのまま文字だけを伸ばす（WinUI の `TitleBar` の形）。225 % で、32 の行に 35 ほどの高さの題が入らず、字が切れる
  - 文字と余白と高さをまとめて大きくする（GPUI の `rem_size` の形）。画面の拡大率を上げた時と同じになり、設定の「文字だけを大きく」と違う動きになる
  - アイコンも文字と同じだけ伸ばす。ボタンの中のアイコンと字形が、文字と一緒に大きくなる。WinUI も Flutter も既定では伸ばさない
  - 合わせない所と上限を、ロケールと同じ `TextScale.Current.Provide` で包んで書く。本体を関数で包むことになり、今の文字のスタイル（`FontSize`・`LineHeight`）と書き方が分かれる。オーナーが要素に付ける形を選んだ
  - 上限を OS の設定の値（150 % など）で止めてから式を掛ける。書いた 1.5 より小さい 1.39 倍（14 → 19.4）で止まり、書いた数と見える大きさが合わない
  - 囲みに付けて、下のアイコンを全部伸ばす `IconTextScaling(true)`。オーナーが `Icon` の引数を選んだ
  - 倍率を読む口を置かない。自分で文字を並べて描くアプリと HyperPlot が、部品の文字と同じ大きさにできない
  - アプリの値を、窓の根を包む `WindowRoot.SetWrapper` で置く。包みはプロセスに 1 つで、Fluent を使うアプリではテーマが先に置くので（`WindowRoot.cs` 33〜62 行目）、書けない
  - アプリの値を、アプリの根の関数の中で `TextScale.Current.Provide` で置き、文字の葉がロケールと同じく作る時に引く。窓ごとに書くことになり、文字の葉がそれぞれシグナルへの参照を持つ（ロケールの参照と同じ 8 バイト、§3.2「メモリ」）。オーナーが決めたのはアプリ全体の値なので、プロセスに 1 つの値で足りる
  - アプリの倍率に 1 倍より小さい値も許す。Windows の設定は 1〜2.25 で、式は 1 より小さい倍率で小さい字を負の大きさにしうる（大きさ 1 で倍率 0.1 なら 1 + 18 × (−0.9)）。オーナーが Windows と同じ範囲を選んだ（3 巡目）
  - アプリが数で決めた一覧の行の長さ（`FixedExtent`）も伸ばす。アプリが書いた数と並ぶ長さが合わなくなる。オーナーが書いた数のままを選んだ
  - v1.0 は Windows だけにする。v1.0 は 3 つの OS が揃う版で（§10）、Linux の設定は GTK も Flutter も読む。オーナーが Linux も v1.0 で合わせることを選んだ
