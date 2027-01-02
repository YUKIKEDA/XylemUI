## 2. 全体アーキテクチャ：Fine-grained Reactive方式

### 2.1 比較検討の結論

Flutter方式(Widget/Element/RenderObject三層)、WPF/Avalonia方式(単一ツリー+変更通知)、Fine-grained reactive方式(SolidJS/Leptos)、ECS方式、Elm/Iced方式(VDOM diff)を比較。

**採用: Fine-grained reactive方式。**
理由:
- a11yノードID・IME合成状態・アニメーション補間値を、初回構築後ずっと同一インスタンスのノードのフィールドとして自然に保持できる（Flutter方式のような使い捨てWidgetと永続Elementの分離・マッピング管理が不要）
- Signal変更時に影響を受けるノードのプロパティのみ直接書き換えるため、フレーム毎のアロケーション量が原理的に最小になり、GCポーズによるフレーム落ちリスクを構造的に抑制できる。.NET の世代別GCは Gen0 回収こそ短いが、短命オブジェクトが多いと Gen0 回収が頻発し、昇格したオブジェクトは Gen2 のブロッキング回収を招く。フレームあたりのアロケーションを減らすことがそのまま対策になる
- Signalの依存関係グラフからダメージトラッキング対象が直接わかり、「変化した領域だけ再描画」という要件と自然に噛み合う

WPF/Avalonia 方式は .NET で最も実績のある方式だが、`DependencyProperty` と変更通知を全ノードに持たせる構造であり、Layout 境界・Paint 境界を自動算出する本設計（§2.4）と噛み合わないため採らない。

**粒度の原則:** Fine-grained reactiveは UI 状態と Layout の更新範囲に適用する。v1の DisplayList・頂点バッファ・GPU Present は意図的に coarse（dirty フレームは全体再構築・画面全体 Present）である。Fine-grained だから全パイプラインが Fine-grained になるわけではない。

### 2.2 Signal依存関係追跡

**採用: ランタイム追跡（SolidJS/Leptos方式）。** コンパイル時解析（Svelte方式）はコンポーネント本体の書き換えを前提とする。C# には Source Generator があるが、できるのはコードの追加までで、既存メソッド本体の変換はできない（Interceptors も呼び出し箇所の差し替えに限られる）。本体を書き換えるには IL を書き換える形（Fody、ビルド後の Mono.Cecil）が要るが、採らない（D3 の Grill、Issue #441）。.NET の Hot Reload（§0.1 の要件）は元の IL に Roslyn の差分を当てるので、書き換えた本体とずれる。比べた 3 つも、Signal に当たる依存をコンパイル時に解析しない。GPUI は描画中に読んだ entity を記録し（`crates/gpui/src/app.rs` 1347 行目 `detect_accessed_entities`）、Flutter と Avalonia は通知で知らせる。動的な依存は、どの形でも実行時の追跡が要る。コンパイル時に誤りを見つける道具は、Roslyn のアナライザー（`XylemUI.Analyzers`、行 A1）として配る。Avalonia も自前のアナライザーを利用者に配り（`packages/Avalonia/Avalonia.csproj` 16〜27 行目、`src/tools/Avalonia.Analyzers.CSharp/AvaloniaPropertyAnalyzer.cs` 24〜60 行目）、Flutter は自前の lint を CI で回す（`dev/bots/analyze.dart` 2924〜2950 行目）。ランタイム追跡は「実行中の computation」を指す静的フィールドと Signal getter 呼び出し時の自動登録で実現する。Core は UI スレッドでのみ動く（§2.12）ため、このフィールドは `[ThreadStatic]` にせず通常の静的フィールドでよい。動的な依存関係（条件分岐で読むSignalが変わる場合）にも自然に対応する。Source Generator は Binding 層の定型コード生成（§2.4）に限って使う。

**アナライザー（A1 の Grill でオーナーが決定、Issue #824）:** 実行時の追跡では、読み方やスレッドの誤りは、動かすまで分からない。A1 は、誤りやすい書き方をコンパイルの時に知らせる Roslyn のアナライザーを、アプリの開発者に配る。アナライザーは診断を出すだけで、コードを書き換えず、依存も決めない。`docs/design-decisions.md` が退けたコンパイル時の依存の解析（§2.2 の冒頭）は、解析の結果で実行の形を変える案で、これとは別である。

- **規則（A1 の 5 つ。行 LC4 が 6 つ目の XYLEM140 を足した）:** 重さは A1 の 5 つとも Warning である。どの規則も、呼び出しを書いたその場の構文と型だけを見る。いったん変数に入れてから渡した値と、別のメソッドを通した呼び出しは見えない。見えない範囲は、規則ごとの文書（下の「文書」）に書く。
  - **XYLEM100（スレッド）:** `Task.Run`、`ThreadPool.QueueUserWorkItem`・`ThreadPool.UnsafeQueueUserWorkItem`、`new Thread` の引数に直に書いたラムダ（匿名メソッドを含む）の本体で、`[UiThreadOnly]`（下の「UI スレッド専用の属性」）を付けた API を呼ぶ所を知らせる。本体は UI スレッドの外で走るので、その API は実行時に `InvalidOperationException` を投げる（§2.12）。見ないもの: メソッドグループで渡した形（`Task.Run(Work)`）、変数に入れてから渡したデリゲート、本体から呼んだ別のメソッドの中、本体の中のラムダ（UI スレッドへ渡し直すことがある）、ほかの口（`Task.Factory.StartNew`、`Parallel`、`ContinueWith` など）。
  - **XYLEM110（リアクティブ）:** 反応する書き方がある要素の API の、反応しない方の引数に直に書いた `Get()`（`IReadOnlySignal<T>`・`Signal<T>`・`Computed<T>` のもの）を知らせる。`Text(count.Get().ToString())` は、作った時の値で 1 度だけ書き、後で `count` が変わっても文字は変わらない。`Text(() => count.Get().ToString())` なら、変わるたびに書き直す。反応する書き方がある API は、同じ型にある同じ名前の多重定義のうち、同じ位置の引数が `Func<T>` か `IReadOnlySignal<T>` で、反応しない方が `T` を取り、呼び出しのほかの引数もそのまま（または同じ形の関数か Signal で）渡せるもので見分ける。総称の多重定義は、呼び出しの型引数を当ててから比べる（Issue #1708）。今の Core では、`Text(string)` と `Text(Func<string>)`、`Image(ImageSource, …)` と `Image(Func<ImageSource>, …)`、`Background(Paint)` と `Background(IReadOnlySignal<Paint>)`、`Foreground(Color)` と `Foreground(IReadOnlySignal<Color>)`、`Disabled(bool)` と `Disabled(IReadOnlySignal<bool>)`、`Accessible(AccessibilityInfo)` と `Accessible(IReadOnlySignal<AccessibilityInfo>)` の 6 組になる（`src/XylemUI.Core/Elements/Elements.cs`、`ElementExtensions.cs`）。Primitives の公開の関数に、この組は無い。引数の式の中のラムダの中は見ない（そこは反応する書き方である）。見ないもの: 変数に入れた値（`string s = count.Get().ToString();` の後の `Text(s)`）、別のメソッドが読んで返した値。
  - **XYLEM111（リアクティブ）:** `Effect.Create` と `Computed.Create` に渡した async ラムダを知らせる。追跡は関数が同期に走る間に読んだものだけを記録するので（上の静的フィールド）、最初の `await` より後の `Get` は依存にならない。`Effect.Create` には async void のラムダとして渡り、`Computed.Create` では値が `Task` になる。`Text(Func<string>)` への async ラムダは、今の多重定義ではコンパイラが CS4010 で止めるので、規則に入れない（async ラムダは `Func<string>` に変わらない。A1 の設計の PR の前に、`Text(string)`・`Text(Func<string>)`・`Text(TextBuilder)` の 3 つの形で確かめた。出ることの無い診断の経路とテストを残さない。PR #828 のレビューの意見を、PR #834 でオーナーが決定）。見ないもの: メソッドグループで渡した async メソッド、async メソッドを呼ぶだけの同期のラムダ（`() => LoadAsync()`）。
  - **XYLEM120（スコープ）:** async メソッド（async のラムダとローカル関数を含む）で、`await` より後に書いた `Effect.Create`・`Scope.OnCleanup`・要素の生成のうち、その async 関数の本体に直に書いたものを知らせる（A1 の実装の Grill でオーナーが決定、Issue #850）。本体の中のラムダとローカル関数の中は見ない。XYLEM100 の「本体の中のラムダは見ない」と同じ線引きである。`Scope.Run` や `Scope.Create` に渡したラムダの中は、そのラムダが今のスコープを作るので正しく、テストでは `await HeadlessApp.StartAsync(…)` の後に `Scope.Create(() => { Effect.Create(…); })` と書く形が多い。`await foreach` の本体は `await` の後として数え、`await using` は、資源の終わりで `DisposeAsync` を await するものとして数える。`await using (…) { }` の文なら文の後、`await using var` の宣言なら、宣言を含むブロックが閉じた後に書いた呼び出しを知らせる。文の本体の中と、宣言からブロックの終わりまでは、破棄の前に走るので知らせない（Issue #1186、PR #1694 でオーナーが決定: https://github.com/YUKIKEDA/XylemUI/pull/1694#issuecomment-7986779292 ）。分かっている余分な警告は 2 つある。`DisposeAsync` が同期に終わる時（完了済みの `ValueTask` を返す時）は継続にならないが、知らせる。ふつうの `await` がすぐ終わる時と同じ扱いである。switch の case の中の宣言は、その case の終わりを「後」とするので、後に書いた別の case の呼び出しも知らせる。「書いた順」の決まりに従った結果である。今のスコープは呼び出しの間だけのもので、`await` から戻った継続には無い。そこで `Scope.OnCleanup` と要素の生成は `InvalidOperationException` を投げ、`Effect.Create` はどのスコープにも属さない Effect を作り、画面が消えても残る（§2.3）。要素の生成は、`Element` を返す静的メソッドのうち拡張メソッドでないもの（`Elements` の関数、Primitives の `Button` など）で見分ける。戻り値の型は、メソッドの元の定義で見る。型引数が `Element` になっただけの総称メソッド（`Assert.Single<Element>` など）は、要素の生成ではない。「`await` より後」は書いた順で決める。見ないもの: ループの中で `await` より前に書いた呼び出し（2 周目からは `await` の後に走る）、別のメソッドの中の呼び出し、スコープが要る拡張メソッド（`For`、`Popup`、`Menu`、`IReadOnlySignal<T>` を取る `Background` など）。
  - **XYLEM130（要素）:** 子のある箱への `For` と、同じ連鎖の 2 つ目の `For` を知らせる。`VirtualFor` も同じに扱う（同じ例外を投げ、見分け方も同じである。PR #828 のレビューの意見を、PR #834 でオーナーが決定）。どちらも実行時に `ArgumentException` を投げる（`src/XylemUI.Core/Elements/ElementExtensions.cs` 879・906 行目の 2 つの `For` と 943 行目の `VirtualFor` の文書）。子のある箱は、`Elements` の静的メソッドに `Element` の引数を 1 つ以上渡した呼び出し（`Column(header)`、`Box(child)`）で見分け、`For` の受け手から、`Element` を受けて `Element` を返す拡張メソッドの連鎖をたどってそこへ行き着くかを見る。見ないもの: 変数に入れた箱（`var list = Column(header);` の後の `list.For(...)`）、別のメソッドが返した箱、別の文で呼んだ 2 つ目の `For`。
  - **XYLEM140（メッセージの辞書）:** 生成したメッセージの辞書を継いだクラスが、差し込みのあるメッセージの文字列の版と書き手の版の片方だけを上書きした所を知らせる。重さは Error である。規則は §4.11 の「書き手の版を上書きする時」に、見分け方は同じ所の「調べる所」にある。
- **追跡の外の `Get` を全部は知らせない:** 追跡の外で読むこと自体は誤りではない。`ReactiveNode.TrackRead`（`src/XylemUI.Core/Reactive/ReactiveNode.cs` 45〜51 行目）は、実行中の computation が無ければ何も登録しない。クリックのハンドラやモデルのメソッドが今の値を読むのは、正しい使い方である。誤りになるのは、変わってほしい表示に 1 度だけ読んだ値を渡す所で、それを XYLEM110 が知らせる。
- **UI スレッド専用の属性:** UI スレッドからだけ呼べる API は、Core の公開の属性 `UiThreadOnlyAttribute`（名前空間 `XylemUI`）で見分ける。アナライザーは型やメンバーの一覧を持たず、属性を読む。

  ```csharp
  [AttributeUsage(
      AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property,
      Inherited = false,
      AllowMultiple = false
  )]
  public sealed class UiThreadOnlyAttribute : Attribute;
  ```

  付ける先は、コンストラクター・メソッド・プロパティと、プロパティかイベントの accessor である。アナライザーは、呼んだメンバーそのものに付いた属性を読む（総称のメンバーは元の定義。プロパティの accessor は、accessor かプロパティに付いたもの。片方の accessor だけが確かめるプロパティは、その accessor に付ける。イベントは、`+=` か `-=` が呼ぶ accessor に付いたもの。分解代入の左のプロパティは、`set` を呼ぶと数える（Issue #1708））。`Inherited = false` で、派生型や上書きしたメンバーには引き継がない。インターフェースを通した呼び出しは、インターフェースのメンバーに付いていれば知らせる。Platform・Rendering・Testing の公開 API も、Core のこの属性を付ける。新しい公開 API が入口で UI スレッドを確かめるなら、この属性も付ける（§2.12）。今ある公開 API で付けるのは、入口で、または private や internal の補助を通して、`UiThread.VerifyAccess` を呼ぶものである。**属性の付いた API を呼ぶだけの公開 API にも付けてよい**（A1 の実装の Grill でオーナーが決定、Issue #850）。下の一覧の `Animation.Set` がその形で、自分では確かめず、属性の付いた `Stop` を呼ぶ。付いていれば、アプリの側で早く誤りに気づける。**一覧とコードが揃っていることは、テストで保つ**（同じ決定。ロードマップが実装の PR に残していた点）。テストは、Core・Platform.Windows・Rendering.D3D11・Testing のソースをコンパイラの API で読み、「`VerifyAccess` に、直接か、同じアセンブリの公開でないメンバーを通して届く公開メンバー」が属性を持つこと、属性を持つメンバーが `VerifyAccess` に届くか、属性の付いたメンバーを呼ぶことを確かめる。インターフェースのメンバーは本体が無いので、後者の検査から外す。このテストの「届く」は、呼び出しを名前で結び付ける粗い判定で、候補が 1 つの時だけ採る。届くのにテストが見つけない公開 API が残りうるので、テストが保つのは「見つけた分は揃っている」ことまでである。このテストは、下の一覧に無かった公開 API を見つけた。要素の拡張メソッドのうち `Width`・`Height`・`Padding`・`Gap`・`GridColumn`・`GridRow`・`AutoFlow`・`AutoColumns`・`AutoRows`・`Border`・`Overflow`・`ScrollState`・`Focusable`・`Disabled`・`Focus`・`VirtualFor` と、`PointerEvent.Capture`、`ScrollState.ScrollTo`、Testing の `HeadlessApp.SaveScreenshotAsync`・`MatchesGoldenAsync`、`HeadlessIme` と `HeadlessPointer` と `HeadlessKeyboard` の操作である。どれにも付ける。**付けないもの（同じ決定）:** `XylemApp.Run` は、呼んだスレッドを UI スレッドにする API で、「UI スレッドからだけ呼べる」とは意味が違う。Fluent のアイコンのプロパティ（`FluentIcons.*`）は、属性を付ける層（Core・Platform・Rendering・Testing）の外にあるが、最初の読み取りで確かめに届くので、例外として付ける。アイコンを生成するツール（`tools/FluentIconsTool`）が、すべてのプロパティに書く（行 A2、Issue #2093）。属性と確かめが合うことは、同じテストが `FluentIcons` の型だけについて見る。付けても、NativeAOT の exe の大きさは 1 バイトも変わらなかった（アイコンを使う Buttons と、使わない Counter。PR の本文に数字）。Theme.Fluent だけのビルドは、中央値で 8.2 秒から 10.1 秒に延びた（交互に 3 回ずつ）。`Keymap.BindByName` は、属性の付いた `Bind` を呼ぶだけの API で、`Animation.Set` と同じ形なので、同じく付ける（PR #858 のレビュー）。
  - Core: `Signal.Create`・`CreateList`、`Signal<T>.Get`・`Set`、`ListSignal<T, TKey>.Get`・`Count`・インデクサー・`IndexOf`・`Splice`・`Set`（行 P02e3、§3.4「並びの一部の差し替え」）、`Computed.Create`、`Computed<T>.Get`・`Dispose`、`IReadOnlySignal<T>.Get`（実装の 2 つが確かめるので、インターフェースを通した読みにも付ける）、`Effect.Create`・`Dispose`、`ReactiveRuntime.Batch`（2 つ）、`Scope.Create`・`Run`・`OnCleanup`・`Dispose`、`ScopeTracker.ForEachActiveScope`、`SynchronousRenderGuard.Enter`・`RunOrDefer`、`UiDispatcher.Drain`、`AppFonts.Add`、`ImageCache.MaximumCount`・`MaximumBytes`・`Evict`・`Clear`、`Keymap.Bind`・`Remove`、`Animation.Forward`・`Reverse`・`AnimateTo`・`Set`・`Fling`・`SpringTo`・`Stop`、`ElementExtensions.KeyBindingFor`・`Dispatch`・`CanDispatch`（それぞれ 2 つ）
  - Platform.Windows: `Win32MessageLoop.Run`・`Quit`・`FrameScheduler`・`SetFrameClock`（2 つ）、`Win32Window` のコンストラクター・`ClientSize`・`Show`・`RequestClose`・`Dispose`・`StartExternalDrag`。`Win32MessageLoop.Dispatcher` は、行 PL1 で `UiDispatcher.Current` に替えて公開から外し、internal にした（§2.12）
  - Rendering.D3D11: `D3D11Renderer.Create`・`TextRendering` の `set`・`Render`・`Draw`（2 つ）・`Resize`・`Present`
  - Testing: `HeadlessApp.Popups`・`Find`・`FindAll`・`FindByRole`・`AccessibilityOf`・`Focus`・`SetActive`・`SetVisible`・`PumpAndSettle`・`Pump`・`AssertNoLeakedScopes`・`TakeExceptions`・`DisposeAsync`、`HeadlessSession.TakeExceptions`（`DisposeAsync` は、行 ER1 で取られていない報告を確かめるようになり、UI スレッドを確かめる）
- **置き場:** 新しいアセンブリ `XylemUI.Analyzers`（規則）と `XylemUI.Analyzers.CodeFixes`（修正の提案）を作る。どちらも netstandard2.0 で、Microsoft.CodeAnalysis.CSharp 4.14.0（`XylemUI.Generators` と同じ版）に対して書き、修正の提案は Microsoft.CodeAnalysis.CSharp.Workspaces 4.14.0 も使う。2 つは `XylemUI.Core` のパッケージの `analyzers/dotnet/cs` に、`XylemUI.Generators.dll` と並べて入れる。`XylemUI.Core.csproj` の、生成器が無ければパックを止める検査も、2 つに広げる。アナライザーは `XylemUI.Core` を参照せず、型と属性を名前（`XylemUI.UiThreadOnlyAttribute` など）で探す。修正の提案を別のアセンブリにするのは、コマンドラインのコンパイラ（`dotnet build`）が Workspaces を持たないためである。Roslyn の規則 RS1038（Microsoft.CodeAnalysis.Analyzers の文書）は、どのコンパイルの場でも渡されるとは限らないアセンブリを参照するアセンブリに、コンパイラの拡張を置かないよう求める。Avalonia も、規則（`Avalonia.Analyzers.CSharp.csproj` 13 行目は CSharp だけを参照）と修正（`Avalonia.Analyzers.CodeFixes.CSharp.csproj` 12〜13 行目は Workspaces.Common も参照）を分ける。
- **診断の番号:** 接頭辞は `XYLEM` のままにする。生成器は 001〜099（今は XYLEM001〜007、行 PL1 のホストの登録の XYLEM008・009、行 TH1 の XYLEM010・011、行 B8 の動作の題名の XYLEM033〜036（§13.1「コマンドパレット」の「題名」）。行 LC3 のメッセージの辞書は XYLEM012 から振り、実装の 1 つ目の PR が XYLEM012〜022 と XYLEM025〜027 を、2 つ目が XYLEM023・024 を、4 つ目が XYLEM028〜030 を入れた。一覧は §4.11 の「メッセージの辞書」の「診断」）、アナライザーは 100 からで、スレッドが 10x、リアクティブが 11x、スコープが 12x、要素が 13x である（行 LC3 のメッセージの辞書の上書きを調べる XYLEM140 を 14x の最初にするのは、2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)。入れるのは行 LC4 の PR。§4.11 の「メッセージの辞書」の「診断」）。生成器と同じく、`XylemUI.Analyzers` に `AnalyzerReleases.Shipped.md` と `AnalyzerReleases.Unshipped.md` を置いて記録する（RS2008）。
- **修正の提案（code fix）:** 2 つ入れる。
  - XYLEM110 のうち `Text(string)` の分を、`Text(() => 引数の式)` に直す。
  - `XylemUI.*` の名前空間の中の CS0118 を、`Elements.Text(...)` に直す。その中では、`using static XylemUI.Elements;` の `Text(...)` より名前空間 `XylemUI.Text` が先に見つかる（§2.13「名前空間 `XylemUI.*` の中から `Text` を呼ぶ」）。提案を出すのは、CS0118 の名前が呼び出しの `Text` で、ファイルの名前空間が `XylemUI` かその下で、`XylemUI.Elements` に `Text` があるときだけである。
  - コンパイラの診断に提案を付けられるかは、設計の PR の前に確かめた。Microsoft.CodeAnalysis.CSharp.Workspaces 4.14.0 で、`FixableDiagnosticIds` が `CS0118` の `CodeFixProvider` を書き、名前空間 `Demo.Text` と、ファイルの先頭の `using static Demo.Elements;`（`Text(string)` を持つ）と、名前空間 `Demo.Something` の中の `Text("a")` を `AdhocWorkspace` に入れた。コンパイルが出した CS0118 を `RegisterCodeFixesAsync` に渡すと提案が 1 つ登録され、当てると `Elements.Text("a")` になり、エラーは無くなった。Microsoft の API の文書（learn.microsoft.com の `CodeFixProvider.FixableDiagnosticIds`）は「この提供者が修正を出せる診断の ID の一覧」とだけ書き、コンパイラの ID を取れるかには触れていない。Visual Studio と Rider の画面で提案が出るかは、まだ見ていない。
- **テスト:** `tests/XylemUI.Analyzers.Tests` を作る。`XylemUI.Generators.Tests` と同じく、コンパイラの API で直に掛ける。テストが書いたソースを、Core を参照する `CSharpCompilation` にし、`CompilationWithAnalyzers` で診断を得る。修正の提案は、`AdhocWorkspace` で提案を当てた後の文と、当てた後のコンパイルにエラーが無いことを確かめる。規則ごとに、出る例と出ない例の両方を書く。
- **このリポジトリへの適用:** `src`・`samples`・`tests`・`benchmarks` のすべてのプロジェクトに掛ける。`Directory.Build.props` が、生成器と同じ形（`OutputItemType="Analyzer"`）で 2 つのプロジェクトを参照する。アナライザーは Core を参照しないので、生成器と違い、Core・Text・Imaging にも掛けられる。外すのはアナライザー自身のプロジェクトだけである。警告はエラーとして扱うので（`TreatWarningsAsErrors`）、診断が出ればビルドが止まる。`samples/HelloWindow/Program.cs` 134 行目は、`Task.Run` の中から `window.Show()` を呼び、UI スレッドの外の呼び出しが断られるのをわざと確かめる（S1）。ここは XYLEM100 を、理由を書いた `#pragma warning disable` で抑える。テストの中で同じように誤りをわざと起こす所（今は `tests/XylemUI.Text.Tests/AppFontsTests.cs` 133 行目の `AppFonts.Add`、`tests/XylemUI.Core.Tests/ShowForTests.cs` 545 行目の `Column(Box()).For(...)`）も、同じく理由を書いて抑える。ビルドの時間がどれだけ増えるかは、実装の PR で測る。
- **文書:** 規則ごとに `docs/analyzers/XYLEMnnn.md` を置き、何を見るか、何を見ないか、抑え方（`#pragma warning disable`、`[SuppressMessage]`、`.editorconfig` の `dotnet_diagnostic.XYLEMnnn.severity`）を書く。診断の `helpLinkUri` は、この文書（`https://github.com/YUKIKEDA/XylemUI/blob/main/docs/analyzers/XYLEMnnn.md`）を指す。
- **比べた相手:**
  - Avalonia 12.1.4: `Avalonia` のパッケージは、生成器・C# の規則・C# の修正・Visual Basic の規則の 4 つのアセンブリを analyzer として入れる（`packages/Avalonia/Avalonia.csproj` 12〜27 行目）。`AvaloniaPropertyAnalyzer` の規則（`src/tools/Avalonia.Analyzers.CSharp/AvaloniaPropertyAnalyzer.cs` 24〜173 行目）は、AVP0001 が Info で既定は off、AVP1000・AVP1001・AVP1002 が Warning で既定は on、残りの 11（AVP1010〜AVP1040）は Warning で既定は off である（off の理由は「TODO: autogenerate property metadata preserved in ref assembly」のコメント）。ほかの 2 つ（`DiagnosticIds.cs` 5〜6 行目の AVA2001・AVA2002）も Warning で既定は on である（`OnPropertyChangedOverrideAnalyzer.cs` 13〜20 行目、`BitmapAnalyzer.cs` 23〜30 行目）。Error の規則は無い。修正は別のアセンブリで、Workspaces を参照する（上の「置き場」）。Avalonia は自分のサンプルにも規則を掛ける。`samples/Directory.Build.props` 14 行目が `build/DevAnalyzers.props` を読み、それが規則と修正のプロジェクトを analyzer として参照する（3〜18 行目）。XylemUI も同じく、自分のプロジェクトに掛ける。読んだ規則の記述子に `helpLinkUri` は無い。
  - Flutter 3.47.8: アプリのひな形の `analysis_options.yaml` が `package:flutter_lints/flutter.yaml` を読み込み（`packages/flutter_tools/templates/app/analysis_options.yaml.tmpl` 12 行目）、利用者の lint はこの集まりで有効になる。lint の本体は別のリポジトリ（`flutter_lints` のパッケージと Dart の linter）にあり、読んでいない。
  - GPUI（zed v1.25.3）: 利用者に配る lint は無い（v1.25.3 の `crates` を `declare_lint`・`register_lints`・`dylint` で探して、当たらなかった）。代わりに Rust の型で守る。`ForegroundExecutor` は `not_send: PhantomData<Rc<()>>` を持ち（`crates/gpui/src/executor.rs` 32 行目）、`Send` でないので、ほかのスレッドへ移すとコンパイラが止める。`Subscription` は `#[must_use]` で（`crates/gpui/src/subscription.rs` 149 行目）、捨てると警告になる。C# の型には `Send` に当たるものが無いので、XylemUI は属性と XYLEM100 でそれに代える。
- **次のラウンドで決めること:** 「1 度だけ読む」意図を、XYLEM110 の抑制ではなく公開の API（`Peek` のような口。今の `Signal<T>.Peek` は internal）で書けるようにするか。行 A1 の次の Grill で決める。

### 2.2.1 バッチ/トランザクション境界

Signal $A$ から派生するComputed $B$, $C$ があり、両者を束ねるComputed $D$ があるとする（$A \to B, C \to D$）。$A$を更新した際、素朴なpush型のランタイム追跡では$B$経由で$D$が先に1回再計算され、その後$C$経由で$D$がもう1回再計算される。1回目の計算で$D$は「新しい$B$・古い$C$」という一時的な不整合状態（Glitch）を読む。UIにおいてはこれが境界外アクセスによる例外や一瞬のチラつきの原因になる。また、1つのイベントハンドラ内で`firstName.Set(...)`と`lastName.Set(...)`を連続して呼んだ場合、バッチ化がないとハンドラ実行中に2回フルでInvalidation〜Layout〜Paintがトリガーされる。

**採用: `Batch`境界を導入する。** イベントハンドラの実行は暗黙的に`Batch`スコープに入り、Signalの変更はマークのみを行い、Effect（およびInvalidation、§2.4の`MarkDirty`呼び出し）の発火はバッチ終了時（ハンドラ脱出時）にトポロジカル順で1回だけ実行する。

```csharp
public static T Batch<T>(Func<T> f)
{
    // 正式な終了処理は §2.2.2。Computed を一括 push 評価しない。
    // f の実行中、Signal.Set() は dirty マークのみ。
    // outermost 終了時、Effect を Depth 昇順で flush し、Dirty な Computed は読み取り時に pull する。
    // バッチ深度の増減は try / finally で行い、f が例外を投げても深度を必ず戻す。
    ...
}

public static void Batch(Action f) { ... }  // 戻り値なし版
```

イベントディスパッチ（§7）は各ハンドラ呼び出しを自動的に`Batch`で包む。開発者が明示的に`Batch`を呼ぶのは、タイマーコールバックや非同期I/O完了時など、イベントハンドラの外で複数のSignalをまとめて更新したい場合に限る。UI スレッドのキュー（§2.12）から取り出した1件、つまり `SynchronizationContext` 経由で再開した `await` の継続1回分と `UiMessage` 1件も、暗黙の `Batch` で包む（S6a）。

**破棄もいつも 1 つの `Batch` である**（`Scope.Dispose` と `Effect.Dispose`。[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2116#issuecomment-8097344149)、2026-12-26、[Issue #2116](https://github.com/YUKIKEDA/XylemUI/issues/2116)）。後始末が `Set` しても、読み手の Effect はその場では走らない。捨てる Scope の中の Effect はもう走らず、外の Effect は、子と後始末がすべて片付いてから 1 回走る。破棄がバッチか flush の途中なら、外側のバッチの終わりか、その flush の次の周で走る。後始末が例外を投げても `Batch` は閉じ、外の Effect が走ってから、例外が呼び出し元に出る。包まないと、`Batch` の外の破棄（ポップアップが閉じる動きの終わりなど、アニメーションの刻みから来る物）で、後始末の `Set` が、まだ捨てていない兄弟の Effect をその場で走らせ、もう木から外れたノードを読ませる。Preact Signals も Effect の片付けをまとまりで包む（`packages/core/src/index.ts` の `cleanupEffect`）。SolidJS の `createRoot` の破棄は包まない（`packages/solid/src/reactive/signal.ts` 172 行目）。

ウィンドウの根の関数も、根の包みと合わせて 1 つの `Batch` で走る（`WindowCore.Mount`。[Issue #1614](https://github.com/YUKIKEDA/XylemUI/issues/1614) でオーナーが決定、2026-12-23）。包まないと、根の関数がシグナルを 1 回書くたびに、先に作った部品の Effect がその場ですべて走り、回数が部品の数の 2 乗で増える。SolidJS の `createRoot` も、関数を更新のまとまりの中で走らせる（`packages/solid/src/reactive/signal.ts` 150〜185 行目）。

- Effect の 1 回目は、これまでどおり作った時に走る。根の関数の中で書いた値を読む Effect がもう一度走るのは、根の関数が戻った後、最初のフレームの前である。バッチか flush の途中で呼ばれた `Mount` では、外側のバッチの終わりか、その flush の次の周で走る
- 根の関数は、`Show` の中身や `For` の行と同じく、自分の Scope の中で走る。投げた時は、エラーのノードを作る前にその Scope を破棄するので、途中まで作った部品の Effect は、バッチが終わっても走らない（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1614#issuecomment-7974820630)、2026-12-23。SolidJS の `ErrorBoundary` も、エラーの画面に替える時に作りかけを片付ける。`packages/solid/src/render/flow.ts` 284〜293 行目）。包みが投げた時は、根の Scope ごと破棄してから例外を渡す

### 2.2.2 Reactive Scheduler

グラフ全体を毎回トポロジカルソートしない。各Computationが持つ`Depth`（トポロジカル深さ）の昇順キューで処理する。状態遷移・動的依存でのDepth再計算・lazy Computedを以下に契約する。`PendingDependencies`カウンタは採用しない。

```csharp
public enum ComputationKind { Computed, Effect }

public enum ComputationStatus
{
    Clean,    // 現在の Sources に対して値が新しい
    Dirty,    // 少なくとも1つのdependencyが変化した
    Queued,   // Effect のみ。scheduler queue に投入済み
    Running,  // 再評価中
}

// Signal と Computation のどちらかを指す ID。依存リストに大量に載るため struct にする
public readonly record struct ReactiveNodeId(ReactiveNodeKind Kind, int Index);
public enum ReactiveNodeKind : byte { Signal, Computation }

// 依存辺は両端に「相手側の何番目に載っているか」を持つ（SolidJS の observers / observerSlots と同じ形）。
// 削除は末尾との入れ替えで O(1)。配列は解放せず使い回すので、定常状態ではアロケーションしない。
internal struct SourceEdge     // 依存元（Computation）が持つ。自分が読んだ依存先
{
    public ReactiveNodeId Source;
    public int SlotInSource;    // Source の Observers 配列での自分の位置
}

internal struct ObserverEdge   // 依存先（Signal / Computation）が持つ。自分を読んでいる Computation
{
    public ComputationId Observer;
    public int SlotInObserver;  // Observer の Sources 配列での自分の位置
}

internal sealed class ComputationState
{
    public ComputationId Id;
    public ComputationKind Kind;
    public ComputationStatus Status;
    public ulong Version;     // 再評価完了時にインクリメント。依存側の鮮度判定に使う
    public ulong DirtyEpoch;  // 最後にDirtyになったflush世代。同一cycleの重複enqueueを抑制
    public uint Depth;        // 実行順序のヒント。Signalは0。正しさは Version / pull が保証する

    public SourceEdge[] Sources = [];      // 直近の再評価で読んだ依存。読んだ順に並ぶ（§2.2）
    public int SourceCount;
    public int ReadCursor;                 // 再評価中: 次に読む依存が Sources の何番目か
    public ObserverEdge[] Observers = [];  // この Computation を読んでいる Computation
    public int ObserverCount;

    public Exception? Error;               // Computed のみ。直近の再評価が投げた例外（下記）
    public required Action Run;
}

// Signal 側も同じ Observers / ObserverCount を持つ（SignalState）。

static uint DepthOf(ReactiveNodeId id) => id.Kind switch
{
    ReactiveNodeKind.Signal => 0,
    ReactiveNodeKind.Computation => GetComputation(id.Index).Depth,
    _ => throw new UnreachableException(),
};

static void RegisterDependency(ComputationState computation, ReactiveNodeId dependency)
{
    // 再評価中(Running)にのみ呼ばれる。Depthは最適化用ヒントであり、正しさの根拠ではない。
    int position = computation.ReadCursor++;
    bool sameAsLastRun = position < computation.SourceCount && computation.Sources[position].Source == dependency;
    if (!sameAsLastRun)
    {
        // 前回と食い違った位置から先の辺だけを外し、今回の依存を末尾に足す
        RemoveSourcesFrom(computation, position);
        AddSource(computation, dependency);   // Sources の末尾と、dependency の Observers の末尾に辺を足す
    }

    uint newDepth = DepthOf(dependency) + 1;
    if (newDepth > computation.Depth) computation.Depth = newDepth;
}

static void Reevaluate(ComputationState computation)
{
    computation.Status = ComputationStatus.Running;
    computation.ReadCursor = 0;    // 前回と同じ順に同じ依存を読む間は辺を触らない（全購読解除はしない）
    computation.Depth = 0;         // 減少も含めて再計算する。下流への減少伝播はしない

    var previous = _current;
    _current = computation;       // getterがRegisterDependencyを呼び、Depthが再構築される
    try
    {
        computation.Run();
        computation.Error = null;
    }
    catch (Exception exception)
    {
        HandleComputationException(computation, exception);   // 下記「例外」
    }
    finally
    {
        _current = previous;
        // 今回読まなかった末尾の依存を外す。投げた場合も、投げるまでに読んだ依存は残る
        RemoveSourcesFrom(computation, computation.ReadCursor);
    }

    computation.Version++;
    if (computation.Status == ComputationStatus.Running)
    {
        computation.Status = ComputationStatus.Clean;  // 実行中に自身が再度DirtyになっていなければCleanへ
    }
    // Running中にSignal.Setで自身がDirtyになった場合はDirtyのまま次cycleへ回す
}
```

`ComputationState` は v1 では class とする。`ReactiveArena`（§2.5）への移行は実測で必要になってから行う。

**C# 版の実装（S6a で確定）:** 上の擬似コードの形から、次の点を変えた。

- **型:** Signal と Computation は class なので、`ReactiveNodeId` の表は引かず、辺は相手のオブジェクトの参照を持つ。基底は `ReactiveNode`（`Observers` と `Version`）と `Computation`（`Sources` と状態）、具体型は `Signal<T>`・`Computed<T>`・`Effect`。公開型の基底は public にする必要があるので、`ReactiveNode` と `Computation` は public な抽象クラスで、public なメンバーは持たない
- **鮮度の判定:** `SourceEdge` は読んだときの相手の `Version`（`SeenVersion`）を持つ。dirty な Computation は、依存を読んだ順に最新にし（Computed なら pull）、`Version` を比べ、変わったものがあったときだけ再評価する。比べるのは最初の変化までなので、次の実行で読まなくなるかもしれない依存は評価しない
- **Computed の `Version`:** 再評価の結果が前回と等しい（比較器で判定）ときは進めない。読み手は再実行されない。例外になったときと、例外から戻ったときは進める
- **`DirtyEpoch` は持たない:** dirty の伝播は、すでに `Dirty` / `Queued` のノードで止まる。同じ cycle の重複した enqueue はこれで起きない
- **queue:** 深さ別のバケット（`EffectQueue`）。同じ深さの中は積んだ順。1 回の cycle の間はその cycle の queue に足さない（実行中に dirty になった Effect は次の cycle の queue へ）ので、バケットを先頭から順に実行するだけでよい。`PriorityQueue<Effect, uint>` と比べ、1 つの Signal を 1,000 個の Effect が読む場合の `Set` が 28.3 → 18.3 µs（NativeAOT、3 回ずつ交互に測った最良値）
- **安定しなかったとき:** 打ち切った時点で次の cycle の queue にある Effect は、`Queued` のまま残り、次の flush で実行される（dirty の伝播は `Queued` で止まるので、捨てると二度と実行されなくなる）
- **自分を読む Computed:** 評価中に自分を読むと `InvalidOperationException`。例外として保持し、`Get` で投げ直す
- **`Effect.Create`:** 作った時点で1回実行する。その実行は `Batch` として扱い、中で `Set` した Signal の Effect は実行の後に flush する（途中で他の Effect が走らない）。flush の中で作った場合は、その flush の次の cycle に回る。S6a のレビューで、`Batch` の外で作ると自分が読む Signal の `Set` が次の無関係な `Set` まで処理されないことが分かり、こうした
- **`ReactiveRuntime.WhenSettled`（internal、Issue #1614）:** 渡した処理を、今のバッチか flush に走る Effect が無くなった時に 1 回走らせる。その中で `Set` した Signal の Effect は、同じ flush の続きで走る。Effect が作ったノードが木に付いた後で、木をたどって知らせる先を選ぶ時に使う（後から作ったアイコンを、それを中に持つ部品だけに知らせる。§13.1「テーマ」）。使われない時、flush に足すのは数の比較 1 回で、割り当ては無い
- **破棄:** `Effect.Dispose` と `Computed.Dispose` は依存への辺を外す。queue で待っている Effect を破棄すると、その Effect は実行されない。`Computed` を破棄しても読み手には通知しない。読み手は別の依存が変わって再実行されたとき、`Get` で `ObjectDisposedException` を受ける（Effect なら `ErrorReporting` へ）
- **pull の再帰:** Computed の pull は鎖の長さに比例してスタックを使う。1,000 段は確かめたが、数万段の鎖は想定しない
- **Computed の中の `Set`（S6b でオーナーが決定）:** Computed の計算中に `Signal.Set` すると、debug・release とも `InvalidOperationException`（Computed は副作用を持たない。自分を読む Computed と同じく、例外として保持して `Get` で投げ直す）。layout 中の `Get` / `Set` は §2.4.1 の不変条件違反
- **Computed の所有（S9 の Grill でオーナーが決定）:** Scope は Computed を持たない。Computed は、最後の読み手（`Observers` の最後の辺）が外れたら、上流の `Observers` から自分を外す。読んだ依存とその版（`Sources` と `SeenVersion`）は残す。読み手のいない Computed は `Set` で dirty にされず、Signal から参照されないので GC に回収される。読み手のいない状態の `Get` は、ランタイム全体の版（どれかの Signal が変わるたびに進む）が前回と同じなら値をそのまま返し、違えば依存の版を順に確かめて、変わっていれば計算し直す。Effect や Computed の中で再び読まれたら、上流の `Observers` に登録し直す。`Dispose` はこれまでどおり使える。Preact Signals・Vue 3.5（最初の読み手で依存に登録し、最後の読み手で外れる。メモリ 56 % 減）・MobX（観測されない computed を止める）・Angular（live な読み手だけが逆向きの辺を張る）と同じ考え方。Solid の「所有者が Computed も持つ」は、Scope が生きている間、読まれない Computed も `Set` のたびに dirty にされるので採らない。弱参照で辺を持つ方式は、辺ごとの確保と GC の負担で採らない。**S9（C# 版で検証済み、Issue #60）:** 読み手のいない Computed の辺は `SlotInSource` が -1 で、上流には載らない。最初の読み手で上流に登録し、最後の読み手が外れると外れる（連鎖の上まで）。全体の版は `Signal.Set` が値を変えるたびに進む。テストで、最後の読み手を破棄すると `Set` で計算されず、`Get` は 1 回だけ計算して新しい値を返し、関係のない Signal が変わっても依存の版を比べて計算しないことを確かめた。また、Effect に再び読まれると登録し直すこと、参照の無くなった Computed が GC に回収される（`WeakReference`）こと、読み始めと読み終わりを 1,000 回繰り返してアロケーション 0 であることも確かめた
- **公開 API:** `Signal.Create(value, comparer)`・`Signal.CreateList(items, key)`（並びの一部を差し替える `ListSignal<T, TKey>`、行 P02e3、§3.4「並びの一部の差し替え」）・`Computed.Create(func, comparer)`・`Effect.Create(action)`（上記。`Dispose` で止める）・`ReactiveRuntime.Batch`・`ErrorReporting`（下の「未処理の例外の行き先」、行 ER1）。読み取り専用の型は `IReadOnlySignal<T>`

**依存辺の差分維持:** 大半の再評価は前回と同じ依存を同じ順に読むので、`ReadCursor` が前回の `Sources` と一致している間は辺を張り替えない。条件分岐で読む依存が変わったときだけ、食い違った位置から先を付け替える（Preact Signals のノード再利用と同じ考え方）。1回の実行で同じ依存を2度読んだ場合は辺を2本持つ。dirty 化は冪等なので結果は変わらない。辺を外すときは、相手側の配列で末尾の辺を空いた位置へ移し、移した辺の相手が持つ `Slot*` を書き換える。

**同じ値の `Set`:** `Signal<T>.Set(value)` は、比較器（既定は `EqualityComparer<T>.Default`、`Signal.Create(value, comparer)` で差し替え可）で現在値と等しければ何もしない。dirty にもせず、`Version` も進めない。強制的に通知する API は持たない。同じ値でも通知が必要な場合は、値の型の側で区別できるようにする（R3 の `ReactiveProperty` と同じ扱い）。例外は、文字を変換している間の入力欄の文字のシグナルだけである。欄は、変換が終わるまで、同じ値の `Set` も読み手に知らせる内部の印を付ける（§4.7「今と同じ値を書いた時」）。

**例外:**

- **Effect** が投げた例外は `ErrorReporting` に出どころ `Effect` で渡し（下の「未処理の例外の行き先」）、flush は残りの Effect を続ける。購読は止めない。投げるまでに読んだ依存は残るので、それが変われば Effect は再実行される（R3 の OnErrorResume と同じ考え方）
- **Computed** が投げた例外は値の代わりに `Error` として保持し、`Get` のたびに投げ直す（`ExceptionDispatchInfo` で元のスタックを保つ）。依存が変われば通常どおり再評価する
- ハンドラ自体が投げた例外は捕捉して捨てる。flush を途中で止めない
- 内部の不変条件違反（`Invariant.Fail`）は捕捉しない

**未処理の例外の行き先（行 ER1。Issue #1069 の Grill の 1 巡目でオーナーが決定。問い、選択肢、答えは [Issue #1069 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7437730425)）:** フレームワークが捕まえて続ける例外（Effect、後始末、安定しない flush、layout、描画、入力のハンドラ、組み立て、メッセージの受け手、UI スレッドに積んだ処理、窓の手続きとフレームのコールバック）は、どれも 1 つの口 `ErrorReporting` に渡す。行 ER1 の前は口が 2 つあり（`ReactiveRuntime.UnhandledExceptionHandler` と `Win32MessageLoop.CallbackExceptionHandler`）、どちらも既定は `Trace.TraceError` だけだった。Trace の既定のリスナーは OutputDebugString に書くだけなので、コンソールにもテストにも出なかった。行 B1 の実装の 5 つ目では、部品の Effect が Gap を書いた後に投げ、Padding と枠を書かないまま、何も知らせなかった（Issue #1069）。

この節で、オーナーが決めたのは、Grill の問い 1〜9（上のリンク）と、実装の問い E1〜E10（[Issue #1069 のコメント 7438622558](https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7438622558)）の範囲である。「提案」と書いた細部は、行 ER1 の設計が選んだもので、オーナーの決定ではない。

```csharp
// XylemUI.Core。3 つの型の形（列挙、Exception・Source・Owner を持つ record struct、DebugMode 1 つの静的な口）は、実装の問い E1・E2
// でオーナーが決定。ExceptionSource の値のうち、問い 1 の 6 つ（Effect、Layout、Paint、Input、Build、Window）の外の
// Cleanup・Stabilization・Message・Dispatch と、: byte は提案
public enum ExceptionSource : byte
{
    Effect, Cleanup, Stabilization, Layout, Paint, Input, Build, Message, Dispatch, Window,
}

public readonly record struct ErrorReport(Exception Exception, ExceptionSource Source, string? Owner);
// Owner は、投げた Effect の名前。ハンドラと受け手では、それを足した Scope の名前。組み立てでは、その部品を作った Scope の名前。
// 窓の根では、根の Scope の名前。layout・描画・Dispatch・Window では null（ScopeTracker が見せる名前、§2.3。問い E4）。
// Cleanup では、後始末を持つ Effect の名前。Stabilization では null（この 2 つは提案）

public static class ErrorReporting
{
    public static Action<ErrorReport> Handler { get; set; }   // 既定は DefaultHandler。null は ArgumentNullException（問い E11 でオーナーが決定、コメント 7439111707）
    public static void DefaultHandler(ErrorReport report);     // 標準エラーと Trace に書く（下）
    public static bool? DebugMode { get; set; }               // null は Debugger.IsAttached を報告のたびに読む
}
```

- **口は 1 つ（問い 1）:** `ErrorReport` は、例外と出どころと持ち主の名前を持つ。Flutter の口も `FlutterError.onError` の 1 つで、`FlutterErrorDetails` が library と context を持つ。Avalonia も `Dispatcher.UnhandledException` の 1 つである（Avalonia 12.1.4 の `src/Avalonia.Base/Threading/Dispatcher.Exceptions.cs` 24 行目）。`ReactiveRuntime.UnhandledExceptionHandler` と `Win32MessageLoop.CallbackExceptionHandler` は消す。Platform の層は、捕まえた例外を Core の `ErrorReporting` に渡す（出どころ `Window`）。macOS と Linux の窓のコールバックは、その窓を作る行（P04・P05・P06）で同じく `ErrorReporting` に渡す。行 ER1 が変えるのは Windows の層だけである
- **既定のハンドラ（問い 2）:** 標準エラーと Trace の両方に書く。プロセスで最初の報告は、出どころ、持ち主、`Exception.ToString()` の全文を書く。2 件目からは、出どころと持ち主と例外の型と文を足した 1 行にする。Flutter の `dumpErrorToConsole` と同じ形である（Flutter 3.47.8 の `packages/flutter/lib/src/foundation/assertions.dart` 982・1012〜1043 行目）。WinExe のアプリでは標準エラーは見えないが、Trace は VS の出力窓に出る。標準エラーへは、プラットフォームのホストが渡す書き手で書く（[実装の問い E13](https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7440744586)）。Core は 1 件の文をその書き手に渡すだけで、`System.Console` を使わない。エンジンの層は `BannedSymbols.txt` で `System.Console` を使わないので、その一覧は変えない（[実装の問い E7](https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7438622558)）。E7 で一度選んだ `ConsoleTraceListener` は、Console と文字コードの表をすべてのアプリに持ち込み、Counter の NativeAOT の実行ファイルが約 57 KB 増えたので、E13 でやめた。次の細部は提案である
  - 「最初」の数は、プロセス全体で 1 つにする。戻す公開の口は持たない（Flutter の `resetErrorCount` に当たるものは無い）
  - 2 件目からの文は「Another exception was reported: 出どころ, 持ち主, 型の名前: 文」とし、持ち主が無ければ「no owner」と書く
  - 書き手は内部の口（`ErrorReporting.StandardError`）で、公開の口は増やさない。ホストは作られた時に書き手を置き、破棄する時に前の書き手へ戻す。Windows のホストは、書くたびに `GetStdHandle(STD_ERROR_HANDLE)` を読み、コンソールなら `WriteConsoleW` で、リダイレクトされたファイルやパイプなら UTF-8 にして `WriteFile` で書く。ハンドルの無いプロセス（Explorer から起動した WinExe のアプリなど）と、書き込みに失敗した時は、何も書かない。Trace には書く
  - ホストの無いプロセス（窓を開かないテストとヘッドレス）と、ホストが作られる前の報告は、Trace にだけ書く。macOS と Linux のホストは、その窓を作る行（P04・P05・P06）で fd 2 に書く書き手を置く
  - 標準エラーへの書き手は `Trace.Listeners` に足さない。足すと、アプリの Trace の出力がすべて標準エラーに行くからである
  - NativeAOT の `Exception.ToString()` のスタックトレースは、メソッドの名前だけで、ファイルと行を持たない（.NET の Native AOT の制限。この行では確かめていない）。そのため、最初の 1 件の全文は、Flutter の全文より手がかりが少ない。出どころと持ち主の名前が、その分を補う
- **続ける（問い 3）:** 報告の後も、flush・pass・フレーム・経路を続ける（ここまでの決まりのまま）。デバッガが付いている時だけ、ハンドラを呼んだ後に `Debugger.Break()` で止める。`DebugMode` に false を書くと、デバッガが付いていても止めない。true を書いても、デバッガの無いプロセスは止めない（true が変えるのは、下の誤りのノードの形だけである）
- **ハンドラが投げた時（提案）:** `ErrorReporting` は、ハンドラが投げた例外を捕まえて捨て、報告した側の処理を続ける。行 ER1 の前の `ReactiveRuntime` と同じ動きで、上の「例外」の「ハンドラ自体が投げた例外は捕捉して捨てる」のとおりである。ただし `InvariantViolationException` は捕まえない。テストの集める口は、一覧に足すだけで投げない
- **投げた Effect（問い 4）:** 投げるまでに書いた値は残し、次の変更で走り直す（上の「Effect」のまま）。書いた欄を前の値へ戻すことはしない。Solid も、境界が無ければ投げ直すだけで、書いた値を戻さない（Solid v1.9.16 の `packages/solid/src/reactive/signal.ts` 1763〜1776 行目）
- **組み立ての誤りのノード（問い 5）:** フレームワークが `Func<Element>` を呼んで木を作る所（`Show` の中身と `fallback`、`For` と `VirtualFor` の行、ポップアップの中身、窓の根の中身）は、その呼び出しを囲む（[実装の問い E3](https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7438622558)）。投げたら出どころ `Build` で報告し、作るはずだった要素の代わりに誤りのノードを置く。誤りのノードは、`DebugMode`（null なら `Debugger.IsAttached`）が true なら赤い箱に例外の文を書き、そうでなければ `Hidden` のノード（場所を取らず、何も描かず、a11y にも出ない）である。0×0 の箱にしないのは、flex の中で gap を 1 つ取るからである（実装の問い E6 と E8）。`ImageBlock` の部品（読み込み中や失敗の時の要素）は Effect の中で作るので、投げれば出どころ `Effect` で報告し、誤りのノードは置かない（問い E9）。デコードの失敗を、同じ画像を待つ要素に順に伝える時も、同じ出どころで要素ごとに報告し、残りの要素にも伝える（Issue #1168）。Flutter は build の例外を `ErrorWidget.builder` で置き換え、debug では文を出し、release では文を出さない（`packages/flutter/lib/src/widgets/framework.dart` 5678〜5690・5838・5857 行目）。§2.7 の `For` の「`Hidden` の空のノード」と `Show` の「そのまま投げる」は、これに置き換えた。次の細部は提案である
  - 赤い箱には、文の前に例外の型の名前を書く（「型の名前: 文」）。同じ文を持つ違う型を見分けるためである
  - a11y は、赤い箱の時だけ、その文を名前に持つ文の節を出す。`Hidden` のノードは a11y の木に入らない
  - `Scope.Create` を直に呼んだ時の例外は、今のまま呼んだ側へ投げ直す（§2.3）。呼んだ側が上のどれかの中なら、そこで誤りのノードになる
- **Debug と Release（問い 6）:** ライブラリは Release で配られ、アプリの構成をリフレクションで読めない（`aot.mdc`）ので、`DebugMode` の既定は `Debugger.IsAttached` で決める。アプリは `DebugMode` に true か false を書いて上書きする
- **同じ例外は 1 回（問い 8）:** 同じ出どころで、同じ場所が、前に報告したのと同じ型の例外を投げたら、報告しない（鍵は出どころ、場所、型。実装の問い E5）。§2.4.1 の「layout 中の例外」の決まりを、ほかの出どころにも広げたものである。問い 8 が決めたのは、出どころと場所が同じものだけを 1 回にすることである。場所を持たない出どころは、毎回報告する。出どころごとの場所は下の表のとおりで、問い 8 の決定を満たすように分ける。1 つのノードや登録が、別々に投げうるものを複数持つ時（ノードの 2 つの入力のハンドラ、ドラッグの登録の別々のコールバック）は、そのそれぞれを場所にする。そうしないと、1 つが成功するたびに、もう 1 つの記録が消え、同じ失敗がイベントのたびに報告される（PR #1078 のレビュー B1）。記録を消す時機の細部は提案である
- **不変条件の違反（問い 9）:** `InvariantViolationException`（Release では `FailFast`）は、今のまま捕まえない（§0.1）
- **テスト（問い 7）:** `XylemUI.Testing` は、テストの本体を走らせる間、`ErrorReporting.Handler` を集める口に替える。テストの終わりに、取られていない報告が残っていれば、テストを失敗にする。予期した報告は `HeadlessSession.TakeExceptions()`（`HeadlessApp.TakeExceptions()` も同じ）で取る。flutter_test も `FlutterError.onError` を差し替え、`takeException` で取らなかった例外でテストを失敗にする（`packages/flutter_test/lib/src/binding.dart` 1633・1774〜1794 行目）。次の細部は提案である
  - 集める口を置くのは `HeadlessSession` の UI スレッドで、スレッドを作る時に 1 度だけ置く。`HeadlessApp` は `HeadlessSession` の UI スレッドで走り、口を差し替えない。そのため、口は入れ子にならず、戻す者も要らない
  - 確かめる時機は 3 つある。`[UiFact]` と `[UiTheory]` のテストの終わり（xUnit v3 の `IBeforeAfterTestAttribute.After`）、ほかのスレッドから `HeadlessSession.Run` に渡した本体の終わり、`HeadlessApp.DisposeAsync`。本体が投げて終わった時は、その失敗を優先し、残った報告は捨てる
  - 失敗の形は `AggregateException` で、残った報告の例外を全部持ち、文に出どころと持ち主を並べる。確かめた時に、残った報告は消す
  - 行 ER1 の前の `HeadlessApp` は、UI のキューの処理の例外を自分で集め（`ReportUnobserved`）、`AggregateException("Work on the UI queue threw.")` を投げていた。これは、集める口に置き換える。キューの処理の例外は `UiDispatcher.Drain` が出どころ `Dispatch` で報告し、同じ一覧に入る
  - Core などのテストの `UiThreadFixture` は `HeadlessSession.Run` を通るので、同じ規則になる。`XylemUI.Platform.Windows.Tests` の 4 つ（`SynchronousResizeTests`・`UiDispatcherTests`・`Win32MessageLoopTests`・`Win32WindowTests`）も `UiThreadFixture` で、本物の窓とループを UI スレッドで回す。窓の手続きとループが報告する例外は、同じスレッドの集める口に入る。ハンドラを手で差し替えていたテスト 16 個（Core.Tests 8、Desktop.Tests 1、Text.Tests 3、Platform.Windows.Tests 4）は、`TakeExceptions()` で取る形に置き換える。サンプル `samples/HelloWindow/Program.cs` は `ErrorReporting.Handler` を書く形に置き換える
- **UI スレッドの外の例外（[実装の問い E12](https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7439111707) でオーナーが決定）:** 行 ER1 は扱わず、.NET の既定のままにする。行も足さない。ほかのスレッドの例外と `AppDomain.UnhandledException` ではプロセスが終わり、観測されない `Task` の例外（`TaskScheduler.UnobservedTaskException`）は捨てられる。UI スレッドの `async` の継続と `async void` の例外は、UI スレッドの `SynchronizationContext` から `UiDispatcher.Drain` に届き、出どころ `Dispatch` で報告する
- **記録の置き場所（提案）:** 同じ例外の記録は、最初の例外が起きた時に作る表に置く。例外の無いフレームは表を作らず、引きもしない
- **費用:** 報告は例外の経路だけで動く。例外の無いフレームの割り当てと時間は変えない（Zero-Alloc のテストをそのまま通す）。誤りのノードは、例外が起きた時だけ作る

出どころごとの場所と、記録を消す時機。場所は問い 8 の決定を満たす形で、消す時機は提案である。どの記録も、場所が投げずに走り終えた時に消える。下の「ほかに消す時」は、それに加えて消す時機である。

| 出どころ | 場所（鍵） | ほかに消す時 | 持ち主 |
| --- | --- | --- | --- |
| `Effect` | Effect | Effect の破棄 | Effect の名前 |
| `Cleanup` | Effect | Effect の破棄 | Effect の名前 |
| `Layout` | 木とノード。葉の計測は §2.4.1 のとおりノードに記録する | ノードの layout の無効化（`MarkDirty`、内容・スタイル・計測関数の変更）、ノードの解放 | null |
| `Paint` | 木とノード（描く関数）。a11y の値を読む Effect（`AccessibilityWatch`）の例外も、`Effect` でなく `Paint` で報告し、場所はその Effect | ノードの layout の無効化、ノードの解放。a11y の Effect はその破棄 | null。a11y の Effect でも、Effect の名前は入れない（利用者の Effect ではなく、フレームワークが描画の段のために持つ Effect なので） |
| `Input` | 木とノードとハンドラ（ノードのハンドラごと。ポインター・キー・文字・フォーカス・動作のハンドラと、リンクの開き方）。ドラッグとドロップの登録は、その登録とコールバック（値を読む、外への形を読む、終わり、受けるかの判定、入る・上・出る・落とす） | ノードの layout の無効化、ノードの解放（そのノードのハンドラの記録をすべて消す）。登録は、その外れ | ハンドラを足した Scope の名前。リンクの開き方は null |
| `Message` | 受け手 | 受け手の削除 | 受け手を足した Scope の名前 |
| `Build` | 持たない（毎回） | なし | 部品を作った Scope の名前。窓の根は根の Scope の名前 |
| `Stabilization` | 持たない（毎回） | なし | null |
| `Dispatch` | 持たない（毎回） | なし | null |
| `Window` | 持たない（毎回） | なし | null |

場所を持たない出どころを毎回報告する理由は次のとおりである。組み立ては、作り直す時だけ走る。積んだ処理は 1 度だけ走る。安定しない flush と pass は、1 回の flush か pass で 1 度しか報告しない。窓のコールバックには、ノードも Effect も無い。窓の手続きやフレームのコールバックが毎フレーム投げると、毎フレーム報告する。立場は、窓が動き続けることを優先し、報告は間引かない、である（標準エラーと Trace には毎フレーム 1 行が出るが、どの報告も失わない）。既定のハンドラは、2 件目からを 1 行にするので、全文は 1 度だけ書かれる。鍵を例外の型だけにすると、ある型の最初の 1 件が、その型の後の例外をプロセスの終わりまで黙らせる。これは、問い 8 の範囲（出どころと場所が同じもの）を越える。

**状態遷移（正式契約）:** Effect と Computed で分ける。`Queued` は Effect 専用。

```text
Effect:
  Clean -- dependency changed --> Dirty
  Dirty -- outermost batch / 次cycle で未Queuedなら enqueue --> Queued
  Queued -- 依存Computedを pull して実行開始 --> Running
  Running -- 再評価完了、実行中に再Dirtyなし --> Clean
  Running -- 再評価中にSignal.Setで再Dirty --> Dirty（次のstabilization cycleでQueued）

Computed:
  Clean -- dependency changed --> Dirty
  Dirty -- 読み取り時に pull --> Running
  Running -- 再評価完了、実行中に再Dirtyなし --> Clean
  Running -- 再評価中に再Dirty --> Dirty
  Computed は scheduler queue に入れない。Queued へは遷移しない。
```

**Depthの契約:** Depth は Effect の実行順序を最適化するヒントであり、正しさを保証する情報ではない。正しさは dependency traversal と `Version`、および Computed の pull 評価が保証する。再評価の冒頭で`Depth = 0`に戻し、今回の購読から再構築する。下流への減少伝播はしない。Depth が一時的に古くても、Effect → pull Computed → pull dependency で最新値を取る。`MaxFlushIterations`は1回の flush が許容する stabilization cycle 数の上限であり、Depth値ではない。

**Computedはlazy、Effectはeager。** Computedはbatch終了時のqueueには通常入れない。Effect（または他のComputed）が値を読んだ時点で、対象がDirtyならその場で`Reevaluate`する（pull）。Effectはoutermost batch終了時に必ずqueueへ入り、Depth昇順で実行する。実行直前に、DirtyなComputed依存を再帰的にpull評価してから本体を走らせる。§2.4の`Invalidate(node, ChangeKind)`呼び出しはEffect側（描画に反映する処理）から行われる。

```csharp
public static T Batch<T>(Func<T> f)
{
    // fの実行中、Signal.Set()は該当ComputationをDirtyにし、
    // Effectのみ（かつ未Queued）をscheduler queueへ投入する。ComputedはDirtyマークのみ。
    // f終了時、queueをDepth昇順（PriorityQueue<ComputationId, uint>、または深さ別バケット）で処理する。
    // 各Effect実行前に、DirtyなComputed依存をpull評価する。
    ...
}
```

**batchの契約:**

```text
batch depth > 0（nested batch中）でのSignal.Set()
    → dirtyマークのみ行い、flushはしない（最も外側のbatchの終了を待つ）

batch outermost（最も外側のbatch）の終了時
    → schedulerをflush（EffectをDepth昇順。DirtyなComputedはEffect実行前にpull）
    → flush中に新たなdirtyが発生した場合（Effect内のSignal変更等）
    → 次のstabilization cycleとして再度flushする
    → 無限ループを防ぐため MaxFlushIterations（暫定値: 100）を設ける。
      超過は「循環を検出した」ではなく「configured cycle limit 内で安定しなかった」。
      診断は Reactive graph failed to stabilize within the configured cycle limit。
      debug・release とも、診断用の例外（ReactiveStabilizationException）を
      ErrorReporting に出どころ Stabilization で渡し、現在の flush を中断する（下記）
```

**S6a（C# 版で検証済み、Issue #25）:** `Batch` 内の複数 `Set` は Effect を1回だけ flush し、ダイヤモンド（A→B,C→D）の D は pull で1回だけ評価され、新しい B と古い C を同時に読まなかった。Computed は queue に入らない。条件分岐で読む依存が変わると、変わった位置から先の辺だけが付け替わった。定常状態の `Set` → flush はアロケーション 0（Debug・Release、1 万回）。Effect 内の `Set` は次 cycle で処理され、安定しない Effect は 100 cycle で打ち切られて診断がハンドラに届いた。UI スレッドのキューから取り出した1件（`await` の継続・メッセージ）は暗黙の `Batch` になった。NativeAOT で、Signal → Computed → Effect の `Set` は 1 回約 53 ns、1 万個の Signal と Effect の `Batch` は約 0.34 ms（§11.3 の Reactive 更新 0.5 ms の内側）。

**S6b（C# 版で検証済み、Issue #30）:** `MarkDirty` は起点に `SelfDirty`、境界までの経路に `SubtreeDirty` を立て、境界（構造の境界・計算された境界・根）で `LayoutRoots` に積んで止まった。Color は積まない。worklist は浅い順に処理し、入れ子の根を二重に layout しなかった。pass の中で dirty になったものは次の cycle で処理され、上限（100）で打ち切って診断が届いた。Block / Flex は手計算した矩形と一致し、clean な子はキャッシュで省略された（測る実行と layout の実行の両方）。layout 中の Signal の `Get` / `Set` は不変条件違反になった。1 万ノードで1か所を変えた再 layout はアロケーション 0（テスト、Debug・Release）。NativeAOT で、10,101 ノードの最初の layout が約 1.6 ms、1か所を変えた再 layout が 21.1 µs、固定サイズの行の中の変更が 5.5 µs、ウィンドウ幅の変更（全ノードの制約が変わる）が約 1.6 ms（§11.3 の Layout 2.0 ms の内側）。

**安定しない flush の扱い（C# 版で変更）:** 上限を超えるのはアプリ側の循環（Effect が自分の依存を書き続ける等）であり、内部の不変条件違反（§0.1）ではない。debug と release で振る舞いを変えず、テストで確かめられるよう、診断用の例外を `ErrorReporting` に出どころ `Stabilization` で渡して打ち切る。.NET の `Debug.Fail` はデバッガが付いていないとプロセスを終えるので使わない。デバッガが付いていれば、`ErrorReporting` が報告の後に止める（上の「未処理の例外の行き先」、行 ER1）。

nested batchのネスト管理・安定化打ち切りの具体的アルゴリズムの詳細仕様化は、引き続き S6 の実装検証を経てから正式化する。例外の扱いは上の「例外」で確定した。

### 2.3 所有権（ownership）とdisposal

GCとは別に、購読解除・a11yツリーからの除去・IME状態解放などの明示的な後始末が必要。ファイナライザは実行時期が不定で、UI スレッドでも実行されないため後始末には使わない。**所有権ツリー(Scope)** を導入し、親スコープ破棄時に配下のクリーンアップ関数を再帰的に実行する。

**破棄順序は2段階で契約する: (1) 子Scopeを先に、登録の逆順（LIFO）で破棄する。(2) その後、自身の`Cleanups`を登録の逆順（LIFO）で実行する。** 子Scopeが親のリソースを参照しうる一方、親のcleanup自体は自身の子が全て破棄された後に実行されるべきなので、「子が先、親が後」という大枠の順序は維持しつつ、各階層内はLIFOにする。

```csharp
public sealed class Scope : IDisposable
{
    private readonly List<Action> _cleanups = new();
    private readonly List<Scope> _children = new();

    public void Dispose()
    {
        // 1. 子Scopeを登録の逆順(LIFO)で先に破棄する
        for (int i = _children.Count - 1; i >= 0; i--)
        {
            _children[i].Dispose();
        }
        // 2. 自身のcleanupsを登録の逆順(LIFO)で実行する
        for (int i = _cleanups.Count - 1; i >= 0; i--)
        {
            _cleanups[i]();
        }
    }
}
```

**cleanup の例外（C# 版で追加）:** C# では cleanup が例外を投げると後続の cleanup が実行されずにリークする。cleanup の例外は捕捉して残りの cleanup を最後まで実行し、全て終わってから `AggregateException` として報告する。debug と release で扱いを変えない（`Debug.Fail` はデバッガが無いとプロセスを終え、テストで確かめられないため使わない。§2.2.2 の安定しない flush と同じ）。

上記は概念上の表現である。実装では Scope 本体を `ScopeArena`（§2.5）に置き、`UiNode` からは `ScopeRef`（アリーナのハンドル。公開の `ScopeHandle` はこれを包む）で参照する。

**今の Scope（S9 の Grill でオーナーが決定）:** コンポーネント関数を実行している間は「今の Scope」が決まっていて、その間に作った Effect・子の Scope・後始末はその Scope に属する。今の Scope は UI スレッド専用の static で持つ（Core は UI スレッドだけで動くので `[ThreadStatic]` は要らない）。SolidJS の owner（`getOwner` / `runWithOwner` / `onCleanup`）、Vue の `effectScope`、Svelte 5 と同じ形で、Scope をコンポーネントの全部の関数に引数で渡す形は採らない。

```csharp
public static class Scope
{
    public static ScopeHandle Current { get; }       // 今の Scope。Scope の外では default
    public static ScopeHandle Create(Action body, [CallerMemberName] string owner = "");  // 今の Scope の子を作り、body をその中で実行する
    public static bool Run(ScopeHandle scope, Action body);  // scope を今の Scope にして body を実行する。破棄済みなら実行せず false
    public static void OnCleanup(Action cleanup);    // 今の Scope（Effect の実行中はその Effect）に後始末を登録する
    public static void Dispose(ScopeHandle scope);   // 子を LIFO、その後に自分の後始末を LIFO
}
```

**`await` の後（S9 のレビューで追加）:** 今の Scope は UI スレッドの static なので、`await` をまたいで引き継がれない。`await` の継続（§2.12 の `SynchronizationContext` から呼ばれる）は Scope の外で動き、そこで作った Effect は所有者がなく、`OnCleanup` は例外になる。`await` の前に `Scope.Current` を取っておき、後で `Scope.Run(scope, ...)` に渡す（SolidJS の `getOwner` / `runWithOwner` と同じ）。`await` の間に部品が破棄されるのは普通のことなので、破棄済みの Scope を渡した `Run` は例外にせず、本体を実行しないで `false` を返す（§2.5 の、非同期の文脈では破棄済みのハンドルを静かに無視する方針）。

```csharp
async Task LoadAsync()
{
    ScopeHandle scope = Scope.Current;
    var items = await FetchAsync();
    // false: the part of the screen went away during the await, so there is nothing to render.
    _ = Scope.Run(scope, () => Effect.Create(() => Render(items)));
}
```

**Effect は所有者（S9 の Grill でオーナーが決定）:** Effect の実行中に作った子の Effect・Scope と、登録した後始末は、その Effect に属する。次に再実行する前と、Effect を破棄したときに、子を LIFO、その後に後始末を LIFO で片付ける（Solid と同じ）。こうしないと、`Show` / `For` のように Effect の中で部分木を作る部品で、再実行のたびに前の部分木が残る。

**破棄の途中（S9 のレビューで追加）:** 破棄の途中の Scope は新しい子を取らない。破棄の途中の Scope が今の Scope のまま（たとえば `Create` の本体が自分の Scope を破棄した）その後始末が Scope や Effect を作ると、それは所有者のない物になり、破棄された Scope より長く生きる。実行中の Effect が自分を破棄した場合、その実行の残りには今の Scope がなく、`OnCleanup` は例外になり、作った Effect は所有者のない物になる。

**破棄の途中の登録（Issue #1166 でオーナーが決定、[コメント 7987464256](https://github.com/YUKIKEDA/XylemUI/issues/1166#issuecomment-7987464256)）:** 後始末の中で、破棄の途中の Scope（今の Scope のまま）へ `Scope.OnCleanup` で登録すると、`InvalidOperationException` になる。その例外は、ほかの後始末の例外と同じく、破棄の `AggregateException` に入る。その Scope のほかの後始末は、そのまま全部走る。受け入れると、登録した物が同じ破棄の中で走り、自分をまた登録する後始末は終わらないからである。

**Computed の計算中の破棄（Issue #1166 でオーナーが決定、同じコメント）:** Computed の計算中に `Scope.Dispose`・`Effect.Dispose`・`Computed<T>.Dispose` を呼ぶと、`InvalidOperationException` になる。計算中の `Signal.Set`・`OnCleanup`・`Scope.Create`・`Effect.Create` と同じく、Computed は副作用を持たないからである。例外は Computed に保持され、`Get` で投げ直す。破棄するはずだった物は残る。ランタイムが自分で行う破棄（Effect の再実行の前の片付け、読み手のいなくなった Computed が上流から外れること）は、アプリの呼び出しではないので、例外にしない。

**後始末の例外の行き先（S9 のレビューで追加）:** `Scope.Dispose` と `Effect.Dispose` は、後始末の例外を `AggregateException` として呼び出し元に投げる。Effect の再実行の前の片付けは呼び出し元がいない（flush の中で起きる）ので、`ErrorReporting` に出どころ `Cleanup` で渡す（§2.2.2「未処理の例外の行き先」）。`using` の中で `Dispose` が例外を投げると、`using` の本体の例外を隠すので、後始末は例外を投げないように書く。`Create` の本体と後始末の両方が例外を投げたときは、本体の例外を先頭にした `AggregateException` にする（本体の例外を失わない）。

**Scope の外の Effect（S9 の Grill でオーナーが決定）:** どの Scope の中でもないところで作った Effect（アプリの起動時の処理など）は許し、`Dispose` で止める。アプリの状態を Scope の外に置けるようにするためである。`ScopeTracker` を有効にしているときは、所有者のない Effect も一覧に出す（Solid は root の外の computation を開発時に警告するだけで、作ることは許している）。

**リーク検出（`ScopeTracker`）:** GUI のように寿命の長いアプリでは、破棄し忘れた Scope が購読・タイマー・OS リソースを抱えたまま残るのが典型的なリークになる。R3 の `ObservableTracker` と同じく、有効にしたときだけ生きている Scope を記録する仕組みを持つ。

```csharp
public static class ScopeTracker
{
    public static bool IsEnabled { get; set; }            // 既定は false
    public static bool CaptureStackTrace { get; set; }    // 有効時のみ意味を持つ。生成時のスタックを記録する
    public static void ForEachActiveScope(Action<TrackedScope> action) { ... }
}

public readonly record struct TrackedScope(int Id, string Owner, bool IsEffect, bool IsOwned, string? StackTrace);  // Owner は生成したコンポーネント等の名前（既定は呼び出し元の名前）
```

- 無効時のコストは、Scope の生成と破棄のたびに static な bool を1回読むだけとする（Zero-Alloc ゲートの対象経路で確保を増やさない）
- 有効時は Scope の生成で記録し、破棄で外す。所有者のない Effect も、作ったときに記録し、破棄で外す。スタックの取得は `CaptureStackTrace` のときだけ行う
- `XylemUI.Testing` は、テストの終わりに破棄されていない Scope がないことを確かめる `AssertNoLeakedScopes()` を持つ（§12）

**S9（MoonBit 版で検証済み。C# 版で再検証）:** 子を LIFO、その後自身の cleanup を LIFO とする契約はテストで閉じた。v1 は closure 配列のまま（実測は §2.5）。

**S9（C# 版で検証済み、Issue #60）:** `Scope`（`Create` / `OnCleanup` / `Dispose`）、今の Scope、Effect が所有者、`ScopeTracker` を Core に作った。テストで次を確かめた。

- 破棄の順は、子を新しい順に（孫まで）、その後に自分の cleanup を新しい順に（b11, b1, a2, a1, r2, r1）。
- cleanup が例外を投げても残りを全部実行し、実行した順の `AggregateException` になる。
- Effect が作った子の Scope と cleanup は、再実行の前と Scope の破棄で片付く。Scope の外の Effect は自分の `Dispose` で cleanup が走る。
- `Create` の本体が例外を投げると、その Scope は作った物と一緒に破棄され、例外はそのまま出る。
- 今の Scope のない `OnCleanup` と、Computed の計算中の `OnCleanup` / `Scope.Create` / `Effect.Create` は `InvalidOperationException`。
- 破棄の途中の Scope への `OnCleanup` と、Computed の計算中の `Scope.Dispose` / `Effect.Dispose` / `Computed<T>.Dispose` は `InvalidOperationException`（Issue #1166）。
- `ScopeTracker` は有効な間、所有者の名前（既定は `[CallerMemberName]` の呼び出し元）・Effect か・所有されているかを一覧にし、破棄で外れる。無効な間は記録しない。
- `static` のラムダだけで Scope を作って破棄する定常状態はアロケーション 0（1,000 回）。

公開 API の `Scope.Create` は、公開の `readonly record struct ScopeHandle`（中に `Handle<ScopeData>` を持つ）を返し、`ScopeData` は internal にする（V1d の Grill、Issue #335）。V1d の前は `Handle<ScopeData>` を返し、`ScopeHandle` は Core の中の別名だった。アプリが見る名前を 1 つに決める。変異 9 個を試し、8 個がテストで落ちた。残りの 1 個（読み手を登録し直すときに dirty にする分岐）は到達しない分岐だった。登録し直すのは、同じ全体の版で値を確かめた直後だけだからで、分岐は消した。

### 2.4 Invalidation Architecture

テキスト内容が変わった場合、その高さが変わって親のレイアウトにまで波及することがある一方、色だけが変わった場合はペイントのみで済む。「何が変更されたか」と「何を再計算しなければならないか」は別問題であり、Reactive graph（Signalの依存関係、ダイヤモンド依存を含む有向グラフであり木ではない）と、Invalidation（何を再計算すべきかの伝播、こちらはツリー構造を前提にできる）を明確に分離する。

**ChangeKind→DirtyFlags依存関係マトリクス**: `DirtyFlags`を呼び出し側が直接操作するAPIにはしない。「何が変わったか(`ChangeKind`)」から「何を再計算すべきか」を機械的に導出する依存関係マトリクスを用意する。

```csharp
public enum ChangeKind { TextContent, Font, Size, Color, TransformProp, A11yLabel, Layout, Clip }   // Clip は行 R11（§5.0「抜く切り抜き」）。Layout は行 T18（§4.12「変えた時」）

[Flags]
internal enum DirtyFlags : ushort
{
    None      = 0,
    Text      = 1 << 0,
    Layout    = 1 << 1,
    Paint     = 1 << 2,
    HitTest   = 1 << 3,
    Semantics = 1 << 4,
    Transform = 1 << 5,
}

// ChangeKind → 波及するDirtyFlagsの依存関係マトリクス
internal static DirtyFlags FlagsFor(ChangeKind kind) => kind switch
{
    ChangeKind.TextContent   => DirtyFlags.Text | DirtyFlags.Layout | DirtyFlags.Paint | DirtyFlags.HitTest,
    ChangeKind.Font          => DirtyFlags.Text | DirtyFlags.Layout | DirtyFlags.Paint,
    ChangeKind.Size          => DirtyFlags.Layout | DirtyFlags.Paint | DirtyFlags.HitTest,
    ChangeKind.Color         => DirtyFlags.Paint,
    ChangeKind.TransformProp => DirtyFlags.Transform | DirtyFlags.Paint | DirtyFlags.HitTest,
    ChangeKind.A11yLabel     => DirtyFlags.Semantics,
    ChangeKind.Layout        => DirtyFlags.Layout | DirtyFlags.Paint | DirtyFlags.HitTest,   // 大きさの変わらない、文字の葉の行の置き場所
    ChangeKind.Clip          => DirtyFlags.Paint | DirtyFlags.HitTest,
    _ => throw new UnreachableException(),
};

internal static void Invalidate(UiTree tree, NodeHandle node, ChangeKind kind)
{
    MarkDirty(tree, node, FlagsFor(kind));  // 下記2.4.1のLayoutRoots登録も内部で行う
}
```

`DirtyFlags`自体は `internal` の実装詳細であり、Signal更新時に開発者が直接触るのは`Invalidate(node, ChangeKind.TextContent)`のような意味のあるAPIのみとする。

**Binding層:** コンポーネント作者が`Invalidate(node, ChangeKind.TextContent)`を手書きしなくて済むよう、`Signal`と`Invalidate`の間に**Binding/Property層**を置く。プロパティは `ChangeKind` を持つ静的な記述子として宣言し、`node.Bind(TextProperties.Text, signal)` のように「どのプロパティにどのSignalを紐づけるか」を宣言すれば、そのプロパティが属する`ChangeKind`が自動的に決まる。WPF の `DependencyProperty` メタデータに近いが、値の格納と変更通知は持たず、Signal → UiNode への書き込み経路だけを担う。

```csharp
public sealed class NodeProperty<T>
{
    public required string Name { get; init; }
    public required ChangeKind ChangeKind { get; init; }
    internal required NodePropertySetter<T> Setter { get; init; }  // UiNode の該当フィールドへ書く
}

internal delegate void NodePropertySetter<T>(ref UiNode node, T value);

public static class TextProperties
{
    public static readonly NodeProperty<string> Text = new()
    {
        Name = "Text",
        ChangeKind = ChangeKind.TextContent,
        Setter = static (ref UiNode n, string v) => n.Text!.SetContent(v),  // 文字の葉だけに使う。TextLeaf.Buffer へコピーする（§3.2「文字の葉」）
    };
}
```

記述子の定型部分は Source Generator で生成してよい。Binding は Effect として outermost batch 内で走り、`LayoutPass` の前に UiNode へ値を書き終える。公開の入口は `Element.Bind(property, signal)` で、`.Background(IReadOnlySignal<Paint>)` などの多重定義もこれを呼ぶ。Effect は要素を作った Scope が持ち、Scope の破棄で消える（§2.13「部品の API」、V1d の Grill）。V1d の記述子は手で書く。Layout / `MeasureText` は Signal を読まない。

**DirtyFlagsと必要なパイプライン段階の対応**: `FlagsFor`が返す各フラグは、実行すべきパイプライン段階に機械的に対応する。

| DirtyFlags  | 必要な処理                                                            |
| ----------- | --------------------------------------------------------------------- |
| `Text`      | §4のテキストパイプライン再実行（シェーピング〜改行）                  |
| `Layout`    | §3のレイアウト再計算 → 連鎖的にPaint・DisplayList再構築も必要         |
| `Paint`     | §5.0のDisplayList全体再構築（Layoutは不要、v1は全体線形再構築のため） |
| `HitTest`   | §7のヒットテスト用データ更新（次回ポインタイベント時に参照）          |
| `Semantics` | §4.4.1のAccessibilityInfo更新→OS a11yツリーへの同期                   |
| `Transform` | Paint・HitTest双方に連鎖（座標変換が両方に影響するため）              |

**InvalidationBoundary:** 「Layout境界であること」と「Paint境界であること」は独立に真偽を持ちうるため、単一enumではなく独立したフラグの組にする。`Scroll`は境界の種類ではなくスクロールコンテナ固有の意味論（§3.4のMaterializationに関わる座標系・クリッピング）であるため、この構造体からは除く。

**境界判定は開発者が手動でセットするフラグではなく、エンジンが自動算出する。** 誤った宣言で結果が狂う「信じて」の旗（WPF の形）は持たない。推せない場面（親が中身を読む、決まった大きさの子など）のために、CSS の containment（`contain: size layout`）を手で置く境界として、行 L11 で足す（D3 の Grill、Issue #441。形は §3.2「containment」、Issue #2009）。containment は中身を無いものとして測るので、親が中身を読むことがなく、宣言が結果を狂わせない。GPUI の手で選ぶキャッシュの view も、決まった大きさを求める（`crates/gpui/src/view.rs` 41〜47 行目、242〜252 行目）。 `constraints.IsTight`は親のlayout結果に依存するため、invalidation と layout が循環する。境界を2種に分ける。

```csharp
static bool IsStructuralBoundary(in LayoutStyle style)
    => (style.Size.Width.IsFixed && style.Size.Height.IsFixed)
       || style.Algorithm.IsSizedByParent;

static bool IsComputedBoundary(in AvailableSpace constraints)
    => constraints.IsTight;  // 親からmin==maxが与えられた。layout後にだけ確定する

static bool IsLayoutBoundaryForInvalidation(in UiNode node)
{
    // MarkDirtyが使う。今フレームのconstraintsはまだ無いので、
    // スタイル由来のStructuralBoundaryか、前フレームのComputedBoundaryキャッシュだけを見る。
    return node.Layout.StructuralBoundary || node.Layout.CachedComputedBoundary;
}
```

`MarkDirty`は`IsLayoutBoundaryForInvalidation`のみを使う。layout完了後に`CachedComputedBoundary`を更新し、前フレームから境界資格が変化した場合は親へ`MarkDirty(Layout)`して次フレームで伝播範囲を修復する。内容によって外形サイズが変わりうるノード（幅固定・高さAuto等）はどちらの条件も満たさないため境界にならず、親へ`SubtreeDirty`を伝播し続ける。

**AffectsParentSizeとIsolatesSubtreeの分離**: 「境界がancestorへの伝播を止めること」と「境界が自分のsubtree layoutを再計算しなくてよいこと」は別の問いであり、単一の`Layout: bool`に混在させていたのは不正確だった。2つのフラグに分離する。

```csharp
internal struct InvalidationBoundary
{
    public bool AffectsParentSize;  // false なら、この境界でancestorへのSubtreeDirty伝播を止めてよい
    public bool IsolatesSubtree;    // true なら、この境界のAvailableSpaceが変わらない限りsubtree全体のlayoutを省略できる
    public bool Paint;
    public bool Semantics;
    public bool HitTest;
}
```

`AffectsParentSize`は上記`IsLayoutBoundaryForInvalidation`の結果（`false`ならancestorへの伝播を止めてよい）、`IsolatesSubtree`は下記のLayoutCacheKeyによるキャッシュ命中判定と連動する。`StructuralBoundary`はスタイルから、`CachedComputedBoundary`は直近layoutのconstraintsから更新する。

**LayoutCacheKey:** 境界であっても実際に渡される`AvailableSpace`は変わりうる。キャッシュの妥当性はAvailableSpace自体の一致に加え、スタイル・子構造・子孫layoutのバージョンも含めて判定する。§11.5.2の`NodeVersions`を用いる。

**`DescendantLayoutVersion`:** `ChildStructureVersion`は子の追加/削除/並び替えしか意味しない。子孫のlayout結果が変化するたびにインクリメントされる`DescendantLayoutVersion`（`NodeVersions.DescendantLayout`）をキャッシュキーに含める。

**`TryReuseCachedLayout`の使用箇所**: このキャッシュは「親から再帰された、Layout dirtyを持たない子」に対してのみ使う。`LayoutRoots`に載っているノードはdirtyである以上、キャッシュ命中を理由にスキップしてはならない。`DescendantLayout`はlayoutの**結果**として上がる値なので、dirtyな根の事前判定には使えない。

```csharp
// record struct の値等価性をそのままキャッシュ判定に使う。AvailableSpace も IEquatable な struct とする
internal readonly record struct LayoutCacheKey(
    AvailableSpace AvailableSpace,
    ulong LayoutStyleVersion,       // NodeVersions.LayoutStyle（描画の状態の `NodeVisual` と文字の色は含めない）
    ulong ChildStructureVersion,    // NodeVersions.Children（子の追加/削除/並び替え）
    ulong DescendantLayoutVersion); // NodeVersions.DescendantLayout（子孫のいずれかのrectが実際に変化）

static bool TryReuseCachedLayout(in UiNode node, AvailableSpace available, out Rect rect)
{
    rect = default;
    if (node.Dirty.SelfDirty != DirtyFlags.None) return false;
    if ((node.Dirty.SubtreeDirty & DirtyFlags.Layout) != 0) return false;

    var key = new LayoutCacheKey(
        available,
        node.Versions.LayoutStyle,
        node.Versions.Children,
        node.Versions.DescendantLayout);
    if (node.Layout.CachedKey != key) return false;

    rect = node.Layout.Rect;
    return true;
}
```

子ノードの`LayoutPass`（§2.4.1）でrectが実際に変化した場合、その親の`NodeVersions.DescendantLayout`をインクリメントして上へ伝播させる（子から親への一方向。Layout Boundaryで停止）。この伝播はO(depth)であり、境界までの深さに比例する。性能モデル上の扱いは§11.3。

### 2.4.1 Invalidation走査：LayoutRootsによる境界起点方式

dirtyになった境界ノードをフラットなリストに登録し、そのノードを起点に局所レイアウトを実行する。Flutterの`PipelineOwner`が`_nodesNeedingLayout`を使うのと同じ考え方。ルートから`SubtreeDirty`を降りる走査は、境界で伝播が止まると内側へ到達できないため採用しない。

```csharp
// 数値は MergeLayoutReason の優先度を兼ねる（大きいほど優先）
internal enum LayoutReason
{
    IntrinsicSizeChanged = 0,
    ParentLayoutChanged = 1,
    MaterializationChanged = 2,  // 子集合の変化
    WindowResize = 3,            // 最優先（OSサイズが正）
}

internal struct LayoutRequest
{
    public NodeHandle Node;
    public AvailableSpace? AvailableSpace;  // 値があれば制約源が確定している。nullは処理時に解決する
    public LayoutReason Reason;
}

internal sealed class UiTree
{
    internal readonly Arena<UiNode> Nodes = new();                // §2.5参照
    internal List<LayoutRequest> LayoutRoots = new();             // dirtyな境界、またはboundaryのない最上位。制約源付き
    private List<LayoutRequest> _layoutRootsSpare = new();        // TakeLayoutRoots で入れ替える予備（毎フレームのアロケーションを避ける）
}

static LayoutReason MergeLayoutReason(LayoutReason a, LayoutReason b)
    => b >= a ? b : a;

static void EnqueueLayoutRoot(UiTree tree, NodeHandle node, AvailableSpace? space, LayoutReason reason)
{
    ref var dirty = ref tree.Nodes.GetRef(node).Dirty;
    if (!dirty.LayoutQueued)  // 要求の無いノードは、リストを探さずに足す（Issue #1558）
    {
        dirty.LayoutQueued = true;
        tree.LayoutRoots.Add(new LayoutRequest { Node = node, AvailableSpace = space, Reason = reason });
        return;
    }
    var roots = CollectionsMarshal.AsSpan(tree.LayoutRoots);
    for (int i = 0; i < roots.Length; i++)
    {
        ref var r = ref roots[i];
        if (r.Node != node) continue;
        if (space is { } s) r.AvailableSpace = s;
        r.Reason = MergeLayoutReason(r.Reason, reason);
        return;
    }
}

static void OverwriteLayoutRequest(UiTree tree, NodeHandle node, AvailableSpace? space, LayoutReason reason)
{
    var roots = CollectionsMarshal.AsSpan(tree.LayoutRoots);
    for (int i = 0; i < roots.Length; i++)
    {
        ref var r = ref roots[i];
        if (r.Node != node) continue;
        r.AvailableSpace = space;
        r.Reason = reason;
        return;
    }
    EnqueueLayoutRoot(tree, node, space, reason);
}
```

**要求のある印（`DirtyState.LayoutQueued`）:** ノードに、`LayoutRoots` が自分の要求を持つかを表す印を持たせ、要求を足す時に立て、pass がリストを取る時（`TakeLayoutRoots`）に取ったすべての要求について下ろす。layout が投げた要求を戻す時（`RestoreRequest`）は、印の無いノードなら印を立てて足し、印のあるノードだけリストを探して強い理由の方を残す。ノードを取り除く時は、`LayoutRoots` から死んだノードの要求を除き（`DropDead`）、同じ枠を使い直すノードは印の無い `DirtyState` で作られるので、印とリストは食い違わない。印は `DirtyState` の `Epoch` の前の詰め物に入り、`UiNode` の大きさは変わらない。印の無い時は、要求を足すたびにリストを頭から探していたので、多くの葉が一度に根になる変更（たとえば根の文字の大きさを全部の葉が受け継ぐ時）が葉の数の 2 乗の時間になっていた（Issue #1558。NativeAOT で、根の文字の大きさを変える setter が、葉 2,500・5,000・10,000 個で約 1.6・5.5・21 ms から、約 0.35・0.74・1.5 ms になった）。ウィンドウの大きさの変更の要求は、自分の制約を持ち、内容の変更より強いという規則はそのままである。

**`SelfDirty` / `SubtreeDirty`:** `SelfDirty`は変更の起点ノードのみに立て、そこから境界（または根）までの経路上のノードには`SubtreeDirty`のみを伝播する。境界は「子の変化が自分の**サイズ**に影響しない」ノードであり、境界自身の`SelfDirty`は立てない。ただし境界自身も**子の再配置のためにlayout algorithmを再実行する**。size と layout の containment を両方持つ箱（§3.2「containment」、行 L11）は、親が中身を読んでいても、いつも境界になる。親が読むのは中身の代わりの大きさで、中の変更では変わらないからである。内容の変更（`Invalidate`）は、L5 から、変わったノードを layout し直して親が読んだものが変わったと分かったときに、経路へ伝える（下の「大きさが変わらなければ親で止める」）。

```csharp
static void MarkDirty(UiTree tree, NodeHandle origin, DirtyFlags flags)
{
    tree.GetRef(origin).Dirty.SelfDirty |= flags;  // 起点ノードのみSelfDirtyを立てる

    // Layout系フラグを含まない変更(Colorの変更等)はLayoutRootsに登録しない
    if ((flags & DirtyFlags.Layout) == 0)
    {
        tree.RegisterPaintUpdate(origin);  // Paint/HitTest/Semantics等、Layout系以外のdirtyは
                                           // 別途DisplayList再構築キュー(§5.0)側で処理する
        return;
    }

    var curr = origin;
    while (true)
    {
        ref var n = ref tree.GetRef(curr);
        n.Dirty.SubtreeDirty |= flags;  // 起点を含む経路上は全てSubtreeDirty
        n.Dirty.Epoch++;
        if (IsLayoutBoundaryForInvalidation(in n) || n.Parent.IsNone)
        {
            EnqueueLayoutRoot(tree, curr, null, LayoutReason.IntrinsicSizeChanged);
            return;
        }
        curr = n.Parent;
    }
}
```

**Layout系フラグを含まない変更:** `Layout`フラグを含まない場合（例: `ChangeKind.Color`）は`LayoutRoots`に登録せず、Paint/HitTest/Semantics別の更新キューに直接登録する。

**LayoutRootsの走査順序・重複処理・AvailableSpace未定義問題の修正**: 親子関係にある境界が同一フレームで同時に`LayoutRoots`へ積まれた場合、素朴な挿入順処理では二重計算やカスケード破壊が起きる。加えて、境界ノードを単独で再計算する際、その親はcleanなままなので`AvailableSpace`をどこから得るかが未定義だった。

(1) 各バッチを**ツリー深度の昇順にソート**し、常に浅い（親に近い）境界から先に処理する。(2) 浅いノードの`LayoutPass`によって子孫境界のdirtyが既に解消されていれば、その子孫はスキップする。(3) `AvailableSpace`は`LastAvailableSpace`を無条件に使わず、`LayoutRequest`の制約源から解決する。(4) 走査中に新たにdirtyになった境界を`Clear()`で消さないよう、**worklist**で空になるまで回す。

**AvailableSpaceの制約源:**

```text
WindowResize
  → Platform層が OS ウィンドウサイズを LayoutRequest.AvailableSpace に載せる。
    LastAvailableSpace は使わない。

ParentLayoutChanged
  → 親の LayoutPass が子へ渡す computed child constraint が制約源。
    子が LayoutRoots に独立登録されていても、親が先に処理され dirty が解消されればスキップ。

IntrinsicSizeChanged（境界で伝播停止）
  → 不変条件: 親は clean で、この境界に前回与えられた AvailableSpace はまだ有効。
    この場合に限り LastAvailableSpace を制約源として使ってよい。

MaterializationChanged
  → 仮想化した箱（`.VirtualFor` を付けた箱）を LayoutRequest に載せ、箱が持つ AvailableSpace を使う（§3.4）。
    同じフレームで Materialization と layout を繰り返すとき（§3.4「P02e で入れる形」の「フレームの中の段」）も、
    2 回目以降は同じ箱をこの理由で載せ直すだけで、作った行ごとには載せない。
    pass が箱の大きさに使った内容の長さが、行を測った後の内容の長さと違う時（同じ「フレームの中の段」、Issue #1188 の項目 5a）は、
    箱の大きさが変わるので、IntrinsicSizeChanged として親へ伝え、親の layout の境界から載せ直す。
```

layout が出す値（`ScrollState` の範囲、`LayoutSizeState` の大きさ）を書いた後の Effect が木を変えた時も、同じフレームで Materialization と layout を繰り返す（行 B5 の Grill の Q20。上限は 10 回で、残った要求は次のフレームに回す。§3.4.1「layout が出す値を Signal に書く時」）。繰り返しで載る根は、木を変えたノードが付けた印のとおりで、ほかの根は載せ直さない。

ウィンドウリサイズ時、Platform層は`RunLayoutPass`の前に次を行う。

```csharp
static void NotifyWindowResized(UiTree tree, NodeHandle window, Size size)
{
    var space = AvailableSpace.Definite(size);
    MarkDirty(tree, window, DirtyFlags.Layout);  // 根まで（window自体が境界ならそこで停止）
    // MarkDirtyはIntrinsicSizeChangedでenqueueするが、制約源をWindowResizeで上書きする
    OverwriteLayoutRequest(tree, window, space, LayoutReason.WindowResize);
}
```

```csharp
internal struct LayoutState
{
    public LayoutStyle Style;
    public Rect Rect;
    public InvalidationBoundary Boundary;
    public bool StructuralBoundary;            // スタイルから。invalidation時に使用
    public bool CachedComputedBoundary;        // 前フレームのtight制約。invalidation時に使用
    public AvailableSpace LastAvailableSpace;  // IntrinsicSizeChanged の制約源、およびLayoutCacheKeyの一部
    public LayoutCacheKey? CachedKey;
}

static AvailableSpace ResolveAvailableSpace(UiTree tree, in LayoutRequest req)
{
    if (req.AvailableSpace is { } s) return s;
    return req.Reason switch
    {
        LayoutReason.IntrinsicSizeChanged or LayoutReason.MaterializationChanged
            => tree.GetRef(req.Node).Layout.LastAvailableSpace,
        _ => Invariant.Fail<AvailableSpace>("WindowResize/ParentLayoutChanged must carry AvailableSpace"),
    };
}

static void RunLayoutPass(UiTree tree)
{
    int iterations = 0;
    while (tree.LayoutRoots.Count > 0)
    {
        if (++iterations > MaxLayoutIterations)  // 暫定値: 100。§2.2.2のMaxFlushIterationsと同型
        {
            Diagnostics.LayoutFailedToStabilize();  // debug・release とも LayoutStabilizationException を ErrorReporting に出どころ Stabilization で渡して打ち切る（§2.2.2 と同じ）
            return;
        }

        using var noAllocation = tree.Nodes.ForbidAllocation();  // Layout pass はノードを生成しない（§2.5、不変条件 12）
        var current = tree.TakeLayoutRoots();   // 作業集合を取り出し、本体は空の予備リストと入れ替える
        current.Sort(tree.DepthComparer);       // キャッシュ済みの IComparer。ラムダを毎回作らない
        foreach (var req in current)
        {
            if (!tree.IsAlive(req.Node)) continue;
            var dirty = tree.GetRef(req.Node).Dirty;  // 値コピー。ref を LayoutPass の呼び出しをまたいで持たない
            if (((dirty.SelfDirty | dirty.SubtreeDirty) & DirtyFlags.Layout) == 0) continue;

            var available = ResolveAvailableSpace(tree, req);
            LayoutPass(tree, req.Node, available);   // dirtyな根をキャッシュでスキップしない
        }
        current.Clear();
        // TakeLayoutRoots()後にMarkDirtyされた新規LayoutRequestは tree.LayoutRoots に残っており、次のwhileへ
    }
}
```

`LayoutPass`の起点はルート固定ではなく、深度ソート済みworklistの各要素になる。

**C# 版の実装（S6b で確定）:** 上の擬似コードから、次の点を変えた・決めた。

- **型と入口:** `UiTree` が `CreateNode(style, measure)`・`AppendChild`・`SetStyle`・`GetRect` を持ち、構造とスタイルの変更はここを通す（版と dirty を正しく保つため）。`UiNode` は `LastChild`（末尾への追加を O(1) にする）と `Depth`（layout root の並べ替え）を持つ。`LayoutEngine.RunLayoutPass` は UI スレッドだけが呼べる
- **`AvailableSpace`:** 親が子の border box に許す幅と高さの範囲（最小と最大。最大は無限でもよい）。両軸で最小と最大が等しいとき tight（`IsTight`）。L1a で §3.2 の `LayoutInput` に置き換え、この型は廃止する
- **スタイルの変更（L1a で直した）:** `SetStyle` はノード自身と親を dirty にする。親のアルゴリズムがスタイル（サイズ・マージン・伸縮の係数）を読むので、ノードが境界でも親に伝える。S6b は変更をノード自身で止めていたため、固定サイズのノードの大きさを変えても親が新しい大きさを見なかった
- **計算された境界（L1a から、PR #75 のレビューの後の Grill で決定）:** 親が両軸の寸法を決めた（`KnownDimensions` が両方ある）ノードのうち、前回の layout で親が内容に依存する値を読まなかったものだけ。内容に依存する値は、測るだけの実行の結果（MinContent / MaxContent・仮の大きさ）とベースラインで、親が読むと子に印が付く。印を消すのは、dirty な親が計算し直すときだけで、その計算で読んだ子に付け直す。dirty にしたノードの layout と計測のキャッシュはすべて捨てる（Taffy の `mark_dirty` と同じ）ので、そのとき親の結果で残るものは無い。L5 から、内容の変更では、祖先に印を付けてキャッシュを捨てるのは、親が読んだ値が変わったと分かったときだけになる（下の「大きさが変わらなければ親で止める」）。clean な親が別の入力で計算するとき（キャッシュに外れたとき）は印を足すだけで消さず、キャッシュに当たった実行は印に触れない。N 個のキャッシュのうち、まだ残っている結果が読んだ子の印を、別の入力の実行が消さないため（PR #75 の再レビュー、Issue #76）。印のある子の `MarkDirty` は境界で止まらず、親へ伝わる。CSS どおりの Flex では、寸法が決まった子でも、内容が変わると兄弟や親が動く（自動の最小サイズ・wrap の行の切れ目・baseline 揃え・内容の大きさの容器）。Flutter の `RenderBox.markNeedsLayout` も、親が子の内容の大きさ・ベースライン・試しの layout を問い合わせていれば、境界を越えて親を dirty にする（`markParentNeedsLayout`）。境界を根だけにする案は、固定サイズの行の中の変更（S6b で 5.5 µs）を毎回根からの再計算にするので退けた
- **キャッシュ:** 親が子を layout するとき（`LayoutChild`）、子が clean で `LayoutCacheKey` が等しければ、前回の layout の大きさを使い、子の中へ入らない。等しくなければ、clean でも計算し直す（制約が変わった子）。測るだけの実行は、子が dirty でも計測のキャッシュを引く（行 L15、§3.1「計測のキャッシュ」）。dirty にするときにキャッシュを捨てるので、残っている項目はその pass で測ったものである。worklist の根は dirty なので、その layout はキャッシュで省略しない。これが Boundary barrier を兼ねる
- **測るだけの実行（measure）と layout の実行:** Flex が子の仮の大きさを測る実行は、大きさを返すだけでノードに何も書かない（位置・dirty フラグ・layout のキャッシュ）。キャッシュは実行の種類ごとに1つずつ持つ（`CachedKey` と `MeasureKey`。Taffy の compute-size と perform-layout と同じ分け方）。1つだけだと、Flex の子は毎フレーム「測る制約」と「最終の制約」で交互に外れ、clean な子もすべて計算し直していた（1 万ノードで1か所を変えた再 layout が 1,605 µs。分けて 21.1 µs、NativeAOT）。layout の実行は子を動かして自分の `DescendantLayout` を進めるが、測った結果は子の位置に依らない（中の内容が変われば、読んだ値が変わったときに経路が dirty になる。L5）ので、layout の実行の後に `MeasureKey` の `DescendantLayout` を付け直す
- **`DescendantLayout`:** ノードの矩形（大きさまたは位置）が変わると、そのノードの `Versions.Layout` と、境界までの祖先の `DescendantLayout` を進める。キーはアルゴリズムの後で書くので、子が進めた分を含む
- **`LayoutReason`:** S6b にあるのは `IntrinsicSizeChanged` と `WindowResize` だけ。`ParentLayoutChanged` は、親が子を直接 layout するので要らない。`MaterializationChanged` は P02e。`MarkDirty` の要求は、同じノードの要求がすでにあれば足さない。ウィンドウのリサイズは、同じノードの要求を制約付きで置き換える
- **大きさが変わらなければ親で止める（L5 の Grill で決定、Issue #108）:** Avalonia の `Layoutable.Measure` は、測り直した `DesiredSize` が変わったときだけ `ChildDesiredSizeChanged` で親を無効にし、`LayoutManager` は印の付いた要素を前回の制約で測り直してから親へ進む。XylemUI の親は、子を本番の layout のほかに違う入力で測り、内容の幅とベースラインも読むので、`DesiredSize` 1 つでは足りない。次のように決めた。
  - **入口:** 内容の種類（`ChangeKind.TextContent`・`Font`）と、文字の葉の行の置き場所（`ChangeKind.Layout`、行 T18。§4.12「変えた時」）の `Invalidate` が L5 の経路を通る。`Size` とスタイルの変更（`SetStyle`。親がスタイルを読むので親にも印を付ける）、前回 layout されていないノード（`WasLaidOut` でない）、取り付けられていないノードは、今の `MarkDirty` のまま
  - **印:** 変わったノード自身だけを dirty にして、layout root に積む（前回の入力で layout し直す要求）。境界までの経路の祖先には、まだ印を付けず、キャッシュも捨てない。L5 が止めるのは layout の伝播だけで、変わったノードの再描画（Paint・HitTest・Text）は、色の変更と同じく `PaintUpdates` に積んで伝える。祖先の `SubtreeDirty` に Layout 以外の印だけを立てる案は、深さの分だけ祖先をたどるので退けた。dirty のあるフレームは DisplayList を全体から作り直し（§2.10）、再描画が要るかは `PaintUpdates` で分かる。Flutter の `markNeedsPaint` と Avalonia の `InvalidateVisual` も、描画の無効化を layout の伝播とは別に持つ（オーナー決定、PR #109 の再レビュー）
  - **残す値:** ノードが clean から dirty に変わるときだけ、親が前回読んだもの（本番の layout の大きさ、計測のキャッシュの各項目のキーと大きさ、内容の幅、最初のベースライン）を残してから、ノードのキャッシュを捨てる。すでに dirty なら残さない（1 つの pass の前に 2 回 `Invalidate` されても、比べるのは前回の layout の値）。残した値は、比べ終わったときに捨てる。ノードの要求より先に、浅い要求の layout がノードを計算し直して clean にしたとき（別の変更で祖先が layout し直され、親の入力が変わったときなど）は、比べずに捨てて、今の `MarkDirty` と同じく親から境界（または根）までの経路に印を付ける。親の layout は新しい内容を読んだが、親の計測のキャッシュには前の内容で測った値が残っていることがあり、祖先が同じ pass でそれを読む（L5 の乱数のテストで、1 つの pass の前に複数の葉を変えたときに見つけた。オーナー決定、Issue #114）。葉を残したキーで測り直して比べる案は、親が残している値が前回の入力での本番の layout の大きさとベースラインも読んでいて、葉はもう新しい入力で layout されているので比べられず、退けた
  - **比べる:** layout の pass で、そのノードを前回の入力で layout し直し、残したキーで測り直し、内容の幅とベースラインを求め直して、残した値と比べる。どれも同じなら、親へは伝えない（親は動かない）。どれかが違えば、今の `MarkDirty` と同じく、親から境界（または根）までの経路に印を付けてキャッシュを捨て、同じ pass の worklist で続ける。親が内容を読んだ印があっても、読んだ値が変わらなければ止める
  - **比べられないとき:** 計測のキャッシュ（4 項目、使っていないものから上書き）か内容の幅の高さごとの入れ物が、親が読んだ値を上書きしていたら、その値は比べられない。上書きしたときに「上書きした」印を親の `CacheGeneration` と一緒に付け（読んだ印と同じ方式。親のキャッシュが捨てられると印も効かなくなる）、印のある子は比べずに今の `MarkDirty` で伝える（PR #109 のレビュー）。内容の幅の関数（`IntrinsicWidthsFunc`）を持たない葉は、列の中の行に置くだけで、最初の layout から 5 通り以上の入力で測られて 4 項目から溢れ、この印で伝わる（L5 の実装で確かめた）。内容の幅の関数を持つ葉（T1 からのテキストの葉）は、min-content と max-content の幅を計測のキャッシュに入れないので、同じ木で 2 項目に収まる
  - **受け入れ:** 比較に「葉の内容が変わるが大きさは変わらない」場面を足す（L1a と同じ 10,101 ノードの木で、葉 1 つの内容を、同じ大きさのまま変える。Flutter と Avalonia にも同じ場面）。この場面で、動くのは変わった葉と読んだ値の求め直しだけ（親は動かない）で、時間が Avalonia と 5 ラウンド交互の中央値で同等か速い（範囲が重なるか下回る）。大きさが変わる「1 か所の変更」は、L4 の値（S6b の意味 20.0 µs、CSS の既定 35.6 µs、`%` あり 38.0 µs、`docs/benchmarks/l4-layout.md`）よりばらつきを超えて遅くならない（オーナー決定、数字は PR #109 のレビュー）
  - **テスト:** 増分の結果は、同じ木を最初から layout した結果と同じでなければならない。木と内容の変更を乱数で作り（種を固定）、増分で layout した結果と最初から layout した結果を、全ノードの矩形と最初のベースラインで比べるテストを、L5 の基準にする。上書きした印で伝わる場面のテストと、大きさが変わらない文字の書き換えで、変わった葉が `PaintUpdates` に入るテストも入れる。乱数のテストも、各ステップで、内容を変えた葉の再描画が伝わったこと（`PaintUpdates` に入るか、今の `MarkDirty` の経路で親の `SubtreeDirty` に Paint が立つ）を確かめる（PR #109 のレビューと再レビュー）
- **計算された境界の修復は持たない:** 上の「前フレームから境界資格が変化した場合は親へ `MarkDirty(Layout)`」は入れなかった。`CachedComputedBoundary` は親が子を layout するたびに書き直され、親は子を layout し直さずに制約を変えられないので、古い値で伝播が止まることがない。S6b のアルゴリズムが両軸 tight の制約を渡すのは根だけで、根以外が計算された境界になるのは L1b の stretch から
- **`InvalidationBoundary` の構造体は持たない:** `AffectsParentSize` は `IsLayoutBoundaryForInvalidation`、`IsolatesSubtree` はキャッシュの命中で表せた。Paint / Semantics / HitTest の境界はそれぞれの行で足す
- **根と取り付け:** `UiWindow.Root` は、ウィンドウの大きさを渡したノード（`NotifyWindowResized`）。木の根は 1 つで、2 つ目は不変条件違反。根から辿れるノードだけが `IsAttached` を持ち、`MarkDirty` は取り付けられていないノードで止まっても layout root を足さない（dirty フラグは残る。取り付けると `AppendChild` が親を dirty にし、親の layout が子に届く）。子を作ってスタイルを当ててから親に付ける流れ（§2.13 のメソッドチェーン）の間に pass が挟まっても落ちない。S6b のレビューで、親の無いノードをすべて根と見なしていたために、取り付ける前の `SetStyle` の後の pass が不変条件違反になることが見つかり、こうした
- **layout 中の例外:** 計測関数が投げた例外は、Effect と同じく `ErrorReporting` に出どころ `Layout` で渡し（§2.2.2「未処理の例外の行き先」）、同じ pass の他の要求を続ける。投げた要求は捨てずに、pass の後で `LayoutRoots` に戻す（次の pass で試す）。同じノードの要求が pass 中に積まれていれば、強い理由（ウィンドウのリサイズ）が制約ごと勝つ。不変条件違反は捕まえない。同じ例外は 1 回だけ報告する（V1a の Grill でオーナーが決定、Issue #296）。葉の計測（利用者の `MeasureFunc`・`IntrinsicWidthsFunc` と文字の葉）が投げた例外は、葉の呼び出しで捕まえ、投げたノードと元の例外を持つ内部の例外に包んで投げ直す。pass の捕まえる所は、そのノードが前に同じ型の例外を報告していれば報告せずに数だけを数え（`UiTree` の内部の数。テストが読む）、そうでなければ元の例外を報告してノードに型を記録する。記録は、ノードの内容・スタイル・計測関数の変更と `MarkDirty` で消え、次の例外はまた報告する。投げたノードは dirty のまま残って次の pass でまた試されるので、すでに dirty のノードでも、これらの変更で記録を消す。減らすのは報告だけで、再試行は pass ごとに行う。そのため、投げ続けるノードは、例外を投げて捕まえる費用を pass ごとに払う。リサイズだけではノードは dirty にならないので、リサイズのたびに同じ例外を報告しない。比べた 3 つのうち、Flutter は 2 回目からの報告を 1 行の要約にする（Flutter 3.47.8 の `assertions.dart` 982〜1042 行目。数はアプリ全体で 1 つで、`resetErrorCount` で戻す）。GPUI（zed v1.25.3）は整形の失敗を毎回ログに出す（`elements/text.rs` 747〜754 行目の `log_err`）。Avalonia 12.1.4 の `LayoutManager` は計測の例外を捕まえない（`LayoutManager.cs` 145〜162・189〜198 行目は `try` と `finally` だけ）。同じノードの同じ例外の 2 回目からは、利用者に新しい情報が無いため報告しない。行 ER1 で、この決まりをほかの出どころにも広げ、既定のハンドラは、違う例外の 2 件目からを Flutter と同じ 1 行にした（§2.2.2「未処理の例外の行き先」の問い 2 と 8）
- **要求の重複の確認は線形探索:** `MarkDirty` は、同じノードの要求があるかを `LayoutRoots` を先頭から探して確かめる。根の数に比例するので、1 フレームに多数の境界がそれぞれ変わる場合（固定サイズの境界 1 万個なら 5×10⁷ 回程度の比較）は、ノードの `Dirty` に「根の一覧にいる」印を持たせて O(1) にする。S6b の計測（1 か所の変更）には出ない
- **安定しなかったとき:** `MaxLayoutIterations`（100）を超えると、`LayoutStabilizationException` を `ErrorReporting` に出どころ `Stabilization` で渡して打ち切る。残った要求は次の pass で処理する（Reactive と同じ）
- **ガード:** layout の pass の間は、Signal の `Get` / `Set` と Computed の `Get` が不変条件違反（debug は `InvariantViolationException`、release は `FailFast`）。layout を書くのはフレームワーク自身なので（オーナー決定）。pass は `ForbidAllocation` の区間でもあり、ノードを作ると不変条件違反
- **ノードの破棄はまだ無い:** 要求のノードが生きているかの確認は、ノードを外す処理（Materialization、P02e）と一緒に入れる

**LayoutPass は純粋な計算フェーズである。** Binding 層（§2.4）が Effect として Signal 値を UiNode プロパティへ書き終えたあとでのみ走る。`LayoutPass` / `LayoutFlex` / `MeasureText` は確定済みプロパティだけを読む。Signal の getter 呼び出し・依存登録・`Signal.Set` は禁止する（トラッキング無効、debug では assert）。pass 中に新たな Reactive dirty は発生しない。Layout 自身が子の intrinsic 変化で `MarkDirty(Layout)` することは許可し、その分は worklist の次サイクルへ回す。ノードフラグは「この pass で処理した分だけ差し引く」。`LayoutRoots` は固定配列の `Clear()` をせず、worklist で処理中追加分を次サイクルへ回す。

**SelfDirty / SubtreeDirty のlayout契約**: `SelfDirty`は「自分自身のstyle/contentが変わった」、`SubtreeDirty`は「この部分木のどこかにlayout変更がある」であり、後者は「自分を再計算しなくてよい」を意味しない。子のintrinsic size変化で親のflex/gridを解き直す必要があるため、**`SelfDirty.Layout || SubtreeDirty.Layout` ならそのノードのlayout algorithmを実行する**。起点ノードは`MarkDirty`により両方立つ。境界や中間親は`SubtreeDirty`のみでも`LayoutFlex`等を走らせ、子へ再帰する。

**子ノードへの再帰呼び出しは`LayoutFlex`/`LayoutGrid`/`LayoutBlock`各アルゴリズム関数の内部で行う（Taffy準拠の統合レイアウトパス）。** Flexboxの計算は伸縮率を解くことと子へ制約を渡すことが不可分である。`LayoutPass`自体は「このノードを計算すべきか判定し、該当アルゴリズムに委譲する」薄いディスパッチャに徹し、子への再帰・子の結果の読み戻しはアルゴリズム関数の責務とする。アルゴリズムは`SubtreeDirty.Layout`の子を必ず訪問する。クリーンな子は`TryReuseCachedLayout`で省略してよい。

**Boundary barrier:** アルゴリズムが子へ再帰するとき、その子が独立した Layout Boundary であり、`AffectsParentSize == false`、かつ渡す制約が `LastAvailableSpace` と一致し `TryReuseCachedLayout` が命中するなら、子の内部へ潜らずキャッシュサイズを採用する。親境界の再帰がネストした境界の隔離を突き抜けて二重 layout してはならない。制約が変わった子、または `SelfDirty.Layout || SubtreeDirty.Layout` の子は通常どおり `LayoutPass` する。

```csharp
static void LayoutPass(UiTree tree, NodeHandle handle, AvailableSpace available)
{
    // 再帰の前に必要な値をローカルへコピーする。ref は再帰をまたいで持たない（§2.5）
    ref readonly var before = ref tree.GetRef(handle);
    var dirty = before.Dirty;
    var algorithm = before.Layout.Style.Algorithm;
    var firstChild = before.FirstChild;

    bool needsLayout = ((dirty.SelfDirty | dirty.SubtreeDirty) & DirtyFlags.Layout) != 0;
    if (!needsLayout) return;
    ulong epochBefore = dirty.Epoch;

    Rect newRect = algorithm switch
    {
        LayoutAlgorithm.Flex(var props) => LayoutFlex(tree, handle, firstChild, props, available),
        LayoutAlgorithm.Grid(var props) => LayoutGrid(tree, handle, firstChild, props, available),
        LayoutAlgorithm.Block           => LayoutBlock(tree, handle, firstChild, available),
        _ => throw new UnreachableException(),
    };

    // 再帰の後で ref を取り直して書き戻す
    ref var n = ref tree.GetRef(handle);
    bool rectChanged = n.Layout.Rect != newRect;
    n.Layout.Rect = newRect;
    n.Layout.LastAvailableSpace = available;
    n.Layout.CachedComputedBoundary = IsComputedBoundary(available);
    n.Layout.CachedKey = new LayoutCacheKey(
        available,
        n.Versions.LayoutStyle,
        n.Versions.Children,
        n.Versions.DescendantLayout);

    // 処理中に同じノードが再dirtyされたら Epoch が上がっている。その場合は差し引かず、
    // worklistの次サイクルに残す
    if (n.Dirty.Epoch == epochBefore)
    {
        n.Dirty.SelfDirty &= ~DirtyFlags.Layout;
        n.Dirty.SubtreeDirty &= ~DirtyFlags.Layout;
    }

    if (rectChanged)
    {
        n.Versions.Layout++;
        var parent = n.Parent;
        PropagateDescendantLayoutVersion(tree, parent);  // 境界まで O(depth)
    }
}
```

`LayoutFlex`（§3.2で詳細化）は内部で以下のような処理になる（擬似コード）。

```csharp
static Rect LayoutFlex(UiTree tree, NodeHandle parent, NodeHandle firstChild, FlexProps props, AvailableSpace available)
{
    // 1. 各子の固有サイズ(intrinsic size)を計測するため、必要な子を先行してLayoutPassする
    //    (例: flex-basis: auto の子は内容依存サイズを知る必要がある)
    // 2. 伸縮率(flex grow/shrink)を解いて各子の最終constraintを確定する
    // 3. 確定したconstraintで各子をLayoutPass(tree, child, childConstraint)する
    //    Boundary barrier: 子が独立境界かつ AffectsParentSize==false かつ制約不変なら
    //    内部へ潜らず TryReuseCachedLayout の結果を使う
    //    それ以外で子が Layout dirty でなければ TryReuseCachedLayout で省略してよい
    //    (子は自身のLayout Boundary(§2.4)を持ちうるので、通常のLayoutPass経由で処理する)
    // 4. 全子の結果(tree.GetRef(child).Layout.Rect)を読み戻し、親自身のサイズを確定して返す
    //    子の走査は NextSibling を値コピーしてから再帰する
    ...
}
```

アリーナ再帰走査中の参照の扱い（§2.5の「値コピー→計算→`ref`を取り直して書き戻し」パターン）は、この`LayoutFlex`内部での子への再帰呼び出しにも同様に適用する。

### 2.5 UiNodeのアリーナ/インデックス化とサブ構造体分離

**ポインタ木ではなくアリーナ+インデックス方式を採用する。** ノードをクラスにして`Parent`/`Children`をオブジェクト参照で持つと、GCは循環参照を回収できるものの、イベントハンドラ・タイマー・OS側のハンドルテーブルから1本でも参照が残っていれば部分木全体が生き残る。`Scope.Dispose`で明示破棄しても、参照の取りこぼしが静かなリークになる。ノード実体を値型としてフラットな配列に保持し、ノード間の関係は`NodeHandle`で表現する。GC が走査するオブジェクト数も減り、キャッシュ局所性の向上とフレーム毎のアロケーション削減（§2.1）にも寄与する。

**世代管理**: `NodeHandle`を単なる`int`のままにすると、破棄されたスロットが別ノードに再利用された際、イベントハンドラ・タイマー・アニメーション・フォーカス状態・IME・a11y・ドラッグ操作等が保持する古いハンドルが新しい無関係なノードを指してしまうダングリング参照（ABA問題）が発生する。インデックスに世代番号を組み込み、破棄時に世代をインクリメントすることで、古いハンドルからのアクセスを安全に検出・拒否できるようにする。

```csharp
// ハンドルは型引数で種類を区別する（NodeHandle と ScopeRef を取り違えない）
public readonly record struct Handle<T>(int Index, ulong Generation)
{
    public bool IsNone => Generation == 0;   // default(Handle<T>)。何も指さない
}

// global using で別名を付ける
global using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;
global using ScopeRef = XylemUI.Handle<XylemUI.ScopeData>;   // 公開の ScopeHandle（§2.3）が中に持つ

internal sealed class Arena<T> where T : struct
{
    public Handle<T> Allocate(in T value);           // 空きスロットを先に使う。ForbidAllocation の中では不変条件違反
    public bool IsAlive(Handle<T> handle);
    public bool TryGet(Handle<T> handle, out T value); // ソフト文脈用（下記ポリシー）。破棄済み・再利用済みは false。コピーを返す
    public ref T GetRef(Handle<T> handle);            // 内部リンク用。stale なら不変条件違反
    public void Free(Handle<T> handle);               // 世代を進め、値を default にしてマネージド参照を落とす。stale なら不変条件違反
    public int GrowthCount { get; }                  // 配列が再確保された回数
    public AllocationForbidden ForbidAllocation();    // 確保を禁止する区間。using で終える。入れ子にできる
}

// スロットは { T Value; ulong Generation; bool IsAlive; }。解放したスロットはスタックに積んで再利用する。
// 拡張は [NoInlining] の別メソッドで、2倍に伸ばす（.cursor/rules/perf.mdc の速い経路と遅い経路）。
```

**「リンクなし」は `default`:** スロットの世代は 1 から始まるので、`default(Handle<T>)`（Index 0・世代 0）は決して生きた値を指さない（`IsNone`）。構造体に保存するリンク（`Parent` / `FirstChild` / `NextSibling`、Scope の親、フォーカス）は `Handle<T>` のまま持ち、リンクがないことを `default` で表す。`Nullable<Handle<T>>` は bool と詰め物の分だけ大きく（16 → 24 バイト）、リンクはノードごとに3本あるため使わない。メソッドの戻り値（`HitTest` の「当たりなし」など）は nullable でよい。S2 のレビューで、世代を 0 から始めていたために `default` が最初のスロットを指していたことが分かり、こう決めた。

**`ref` の寿命（C# 版の注意点）:** `UiNode` は値型なので、`TryGet` はコピーを返し、`GetRef` はスロット上の実体への `ref` を返す。`ref` 経由の書き込みはスロットに反映されるが、**アリーナ配列が容量不足で再確保されると、それ以前に取った `ref` は古い配列を指し続け、以降の書き込みは黙って失われる（例外は出ない）**。したがって `ref` は、スロットの確保を伴う処理（ノード生成・Materialization・`For` の Create）をまたいで保持しない。layout 相当の走査は **`FirstChild` / `NextSibling` を値コピーしてから再帰し、再帰の後に `GetRef` を取り直して `Rect` 等を書き戻す**。Layout pass はノードを生成しないが、この規則は全ての走査で統一する。これを2段で守る。(1) ノードを生成しないと決まっている pass（Layout pass、§2.4.1）は `ForbidAllocation()` の区間で走り、その中の確保は debug・release とも不変条件違反になる。(2) 確保を伴う処理（Materialization 等）で `ref` を持つ必要がある箇所は、`GrowthCount` を取っておき、書き戻しの前に比べる（debug の assert）。S2 で、再確保をまたいだ `ref` への書き込みが黙って失われることを再現し、(1) が働くことを確かめた。`ref` をフィールド・ラムダ・`async` メソッドに持ち出せないことはコンパイラが保証する。

MoonBit 版の S2（struct が参照型で、`get` が生きた参照を返すため再帰先の書き込みが見えてしまう）とは前提が逆だが、採るべきパターン（リンクを値コピーしてから再帰し、最後に書き戻す）は同じである。

**stale handleアクセスのポリシー:** 世代番号は`ulong`。リタイア機構は持たない。オーバーフロー自体への対策はデバッグビルドでのassertのみとする。stale handle検出後の扱いは文脈によって区別する。**タイマー・アニメーション・ポインタキャプチャ・IMEコールバックなど、非同期に発火しうる「ソフトな」文脈では`TryGet`の`false`を受けて静かに無視してよい**（対象が既に破棄されているだけで異常ではない）。一方、**`Parent`/`FirstChild`/`NextSibling`が同一フレーム内でstaleを指す場合は内部不変条件の破壊であり、`GetRef`で`Invariant.Fail`とする**（アリーナ管理自体のバグを早期発見するため）。debug 限定のチェックは `[Conditional("DEBUG")]` のメソッドに分ける。

サブ構造体へ分離する（将来の`Layout`/`Paint`/`Text`/`Input`/`A11y`/`Animation`/`Ime`/`Gesture`/`Scroll`/`Focus`の肥大化を見越す）。

**Scopeを別Arenaに分離**: `UiNode`が`Scope`を直接埋め込むのではなく、最初から`ScopeArena`として`UiNode`とは別のアリーナに分離する。`UiNode`は`ScopeRef`という軽量な参照のみを持つ。これによりノード本体の構造体サイズが増えすぎず、Scope自体のアロケーション・世代管理もNode同様のSlotMapパターンで統一的に扱える。同じパターンは将来的に`ReactiveArena`（Computation）・`AnimationArena`にも適用する。

```csharp
internal struct ScopeData
{
    public List<Action>? Cleanups;       // 遅延確保。cleanup を持たない Scope ではアロケーションしない
    public List<ScopeRef>? Children;
    public ScopeRef Parent;           // default はルート（親なし）
}

internal sealed class ScopeArena
{
    private readonly Arena<ScopeData> _scopes = new();  // §2.5のArenaSlotパターンを流用
    public void Dispose(ScopeRef scope) { ... }         // §2.3 の LIFO 契約に従う
}

internal struct UiNode
{
    public NodeId Id;
    public ScopeRef Scope;               // Scope本体はScopeArena側に置く
    public NodeHandle Parent;            // default（IsNone）はリンクなし。Nullable にしない（下記）
    public NodeHandle FirstChild;
    public NodeHandle NextSibling;
    public DirtyState Dirty;
    public LayoutState Layout;
    public TextLeaf? Text;               // 文字の葉だけが持つ（§3.2「文字の葉」、V1a）
    public NodeVisual? Visual;           // 箱の見た目と描く関数を持つノードだけ（§5.0「描画の段とフレームの駆動」、V1b）
    public NodeInput? Input;             // ハンドラ・カーソル・遮る印・フォーカスの印を持つノードだけ（§7、V1c・K1）
    public PseudoState Pseudo;           // Hovered / Pressed（V1c）、Focused / FocusVisible / FocusWithin / Disabled（K1）。§2.13
    public NodeVersions Versions;        // キャッシュ妥当性判定（§11.5.2）
}

internal struct DirtyState
{
    public DirtyFlags SelfDirty;
    public DirtyFlags SubtreeDirty;
    public ulong Epoch;
}


// V1c の前の InteractionState（疑似状態・Focusable・カーソル・IME の状態）は作らない。疑似状態は UiNode.Pseudo、
// カーソルは NodeInput に置いた（V1c の Grill）。Focusable・TabIndex・自分の Disabled も NodeInput に置き（K1）、
// 受け継いだ Disabled は Pseudo のビットに持つ。IME の状態は欄が持ち、ノードには置かない（§4.7、P02c の Grill）

// AccessibilityInfo（§4.4.1）は UiNode に置かず、付けたノードだけを持つ UiTree の表に置く（テスト ID と同じ、P02g の Grill）
```

`UiNode` は大きな struct になるため、コピーを避けて `GetRef` / `in` 引数で扱う。サブ構造体ごとに別配列へ分ける SoA 化（Layout 用配列・Paint 用配列の分離）は、§11.3 のベンチマークでキャッシュミスが問題になった場合の最適化候補とする。

**Scope内のclosure allocationリスク**: `ScopeData.Cleanups`はデリゲートのリストであり、Signal購読・イベントハンドラ・タイマー・アニメーション・OSリソースの解放処理がすべてデリゲートとしてぶら下がる。C# では変数をキャプチャするラムダはクロージャオブジェクトとデリゲートの2つをヒープに確保する（キャプチャしない `static` ラムダはデリゲートがキャッシュされ確保されない）。Fine-grained reactiveを選んだ理由（§2.1、フレーム毎のアロケーション最小化）と、Scope内部で大量のクロージャを生成する設計は方向性として矛盾しうる。`ScopeArena`分離によりアロケーション自体は多少緩和されるが、根本解決ではないため、§10.5の技術スパイクで実測してから、必要であれば`CleanupNode`/`ResourceHandle`のようなIDベース管理への置き換えを検討する。

**`ScopeData` の形（S9 で変更）:** 下の `ScopeData` は cleanup と子を `List` で持つが、それでは Scope を作るたびに `List` を確保する。C# 版では、子を兄弟の双方向リスト（`LastChild` / `OlderSibling` / `NewerSibling`）で持ち、cleanup を `Arena<CleanupEntry>` 上の片方向リスト（`LastCleanup` / `Older`）で持つ。どちらも新しい物を先頭に足すので、先頭からたどると LIFO になる。スロットは使い回すので、定常状態では確保しない（`static` のラムダなら 0 バイト）。子を外すのは O(1)。Effect は自分の Scope を持ち（`ScopeData.Effect`）、所有者の Scope が破棄されると子として一緒に破棄される。

**S9（MoonBit 版の実測。C# 版で再測定）:** MoonBit native release では、1万件の closure register が約 0.38ms、dispose が約 0.024ms（16.6ms の 2% 台）だった。同数の `CleanupKind` ID は register が約 6 倍速いが、フレーム予算は食っていない。**v1 は `List<Action>` のままにする方針を引き継ぐ。** C# 版では同じ条件で `GC.GetAllocatedBytesForCurrentThread()` によるアロケーション量と Gen0 回収回数も測り、毎フレーム数千件を作り直す経路が予算を圧迫した場合に限り ID 置換を行う。相対比較と絶対比較を混ぜないこと、再検討条件は [adr/0001-scope-cleanup-closures.md](../adr/0001-scope-cleanup-closures.md)。C# 版 S9 の比較対象は次の3つとする（D2）。

**S9（C# 版の実測、Issue #60）:** NativeAOT・ハードウェアで `samples/ScopeCost --auto`（M1a で `benchmarks/XylemUI.E2E scope-cost` に移した）を 3 回測った（中央値、31 回）。1 つの Scope に 1 万件の cleanup を積んで破棄すると、キャプチャするラムダは登録 224〜234 µs と破棄 78〜84 µs で、合わせて 16.6 ms の 1.8〜1.9 %。1 件 72 バイト（クロージャとデリゲート）、1 回 720 KB を確保し、31 回で Gen0 が 2 回、Gen1 が 1 回、停止は合計 3.2〜3.6 ms だった。`static` のラムダは登録 135〜140 µs と破棄 75〜77 µs で確保しない。比べた試作（Scope に入れず、使い回す配列に積んだもの）は、`IDisposable` の配列（R3 の `DisposableBag` の形）が 66〜71 µs と 16〜17 µs（1 件 24 バイト）、ID の配列（`CleanupKind`）が 15〜17 µs と 16〜18 µs（確保なし）。1 千件はどれも 16.6 ms の 0.3 % 以下。毎フレーム 1,000 の Scope を作って破棄する（それぞれキャプチャする cleanup 1 件と子 1 つ）と、600 フレームで Gen0 が 7 回、Gen1・Gen2 は 0 回、1 フレームの中の停止は最大 0.20〜0.24 ms、フレームの時間は中央値 145〜146 µs・最大 360〜416 µs だった。100 なら Gen0 が 1 回、停止 0.12 ms。ADR 0001 の切り替えの条件（16.6 ms の 10 % を安定して超える、Gen0 の回収がフレームごとに起きる）には当たらないので、cleanup は `List<Action>` 相当のクロージャのまま（実装は上の連結リスト）で確定する。

1. `List<Action>`（現行。キャプチャするラムダと `static` ラムダの両方）
2. `IDisposable` を struct の配列に持つ形（R3 の `DisposableBag` と同じ。追加のみで、破棄時に逆順に `Dispose`）
3. ID ベース（`CleanupKind` と対象の ID を struct の配列に持つ）

### 2.6 ツリー走査

Core の内部処理（Invalidation、Focus の Tab 移動、a11y の同期、`Show` / `For` の部分木の破棄など）は、アリーナ上の木を何度も走査する。ZLinq の `ITraverser` と同じく、アリーナの `FirstChild` / `NextSibling` / `Parent` をたどる構造体の走査器を internal に持つ。

```csharp
internal struct ArenaTraverser(UiTree tree, NodeHandle origin)
{
    public ChildrenEnumerator Children() { ... }        // 子。追加の確保なし
    public DescendantsEnumerator Descendants() { ... }  // 子孫（深さ優先・前順）。スタックはプールから借り、Dispose で返す
    public AncestorsEnumerator Ancestors() { ... }      // 祖先。追加の確保なし
}
```

- 列挙子はすべて struct で、`foreach` で使う。列挙は `TryGetNext(out NodeHandle)` の1回の呼び出しで1要素を返す形にする（ZLinq と同じ）
- 子孫の走査のスタックは、ZLinq の `RefStack` と同じくプールから借りる。定常状態では確保しない
- 走査中に木の構造（親子・兄弟のリンク）を変えない。変える処理は、走査を終えてから行う。debug ビルドでは、走査器が開始時の `NodeVersions.Children` と一致しない変更を検出して `Invariant.Fail` にする
- 公開の検索 API は Core に持たない。アプリは `Element` を自分で保持しており、木を検索する必要がない。テストとエージェント向けの検索（`app.Find` など）は `XylemUI.Testing` が持つ（§12）

### 2.7 制御構文プリミティブ

Fine-grained reactiveはview関数が初回しか実行されないため、素のif/switchで条件分岐・動的リストを表現できない。専用プリミティブが必須。

公開 API のコンポーネント関数は、アリーナ上のノードを指す軽量な値 `Element`（内部に `NodeHandle` を持つ）を返す。

**V3 で入れる形（V3 の Grill でオーナーが決定、Issue #363）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）・SolidJS v1.9.16（dom-expressions v0.40.11）・Vue v3.5.44 を読んで決めた。Flutter は `packages/flutter/lib/src/` から、SolidJS は `packages/solid/src/` から、Vue は `packages/runtime-core/src/` から、GPUI は `crates/` から書く。実装は 3 つに分け、この順に入れる。V3a は `Show` と `For` と木の操作、V3b はスクロールの範囲の使い回し（§3.4.1）、V3c は `samples/Todo` と測定である。下の `ShowState` と `motion`（もとは `exit`）の契約は、アニメーションを入れる行 AN1 のもので（D7 の Grill、§2.14）、V3 の `Show` は持たない。

```csharp
// Elements に足す（using static XylemUI.Elements;）
public static Element Show(IReadOnlySignal<bool> when, Func<Element> render, Func<Element>? fallback = null, ShowMotion? motion = null);   // motion は AN1（§2.14）

// ElementExtensions に足す。container は子を持たない箱で、For だけがその子を決める
public static Element For<T, TKey>(this Element container, IReadOnlySignal<IReadOnlyList<T>> items,
    Func<T, TKey> key, Func<IReadOnlySignal<T>, Element> render) where TKey : notnull;
public static Element For<T, TKey>(this Element container, IReadOnlySignal<IReadOnlyList<T>> items,
    Func<T, TKey> key, Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element> render) where TKey : notnull;   // 順番も受ける

// 使い方（V3 の設計の PR で、リポジトリの設定のまま一時の project でコンパイルを確かめた）
Column(
    Button("Add", () => items.Set([.. items.Get(), new TodoItem(next++, $"Task {next}", false)])),
    Show(empty, () => Text("Nothing to do"), fallback: () => Text("Things to do")),
    Column().For(shown, item => item.Id, item => Row(Text(() => item.Get().Title), Button("Done", () => Toggle(item.Get().Id)))).Gap(4));
```

- **置くノード:** `Show` と `For` は、包む箱を木に足さない。行と中身は、layout の親の直接の子になる
  - 比べた実装も同じである。Flutter は要素の木と描画の木を分け、条件や一覧を組み立てる `ComponentElement` は `RenderObject` を作らない（`widgets/framework.dart` 5782〜5799 行目）。layout をするのは `RenderObjectElement` の `RenderObject` だけで（6445〜6451 行目）、`ComponentElement` が持てる子は 1 つだけである（3818〜3824 行目）。SolidJS も、行を親の子の並びにそのまま置く（`render/flow.ts` 34〜49 行目、`reactive/array.ts` 49〜177 行目）。GPUI の `.when()` は、組み立てのための糖衣にすぎない（`gpui/src/util.rs` 11〜60 行目）
  - `Show` は、条件が true なら中身のノードそのものを、false なら `fallback` のノードか `Hidden` の空のノードを、親の同じ位置に入れ替えて置く。`Hidden` のノードは layout の流れに入らない（`LayoutStyle.IsInFlow`）。入れ替えは、親の子を先頭からたどって位置を探す（O(兄弟の数)、1 回の切り替えで 1 回）
  - `For` は、子を持たない箱（`Column()` など）を受け取る拡張メソッドで、その箱の子をすべて決める。箱に子があれば `ArgumentException` を投げる。一覧と別の子を同じ列に並べるときは、列を入れ子にする（`Column(見出し, Column().For(...), ボタン)`）。Flutter の `Column(children: [見出し, ...行, ボタン])` より箱が 1 つ多い
  - CSS の `display: contents` の箱を layout に足す形は採らない。それなら一覧を兄弟と混ぜられ、Flutter と SolidJS の書き方に近い。しかし木を 1 つしか持たない XylemUI では、contents を使わない木も含め、layout の 3 つの方式・描画の段・ヒット領域・Tab の走査・範囲の走査・無効化が、子をたどるたびに contents かを確かめることになる。V2 では、ノードごとの新しい確かめが、木全体の layout が 3〜8 % 長くなった分の約半分だった（`docs/benchmarks/v2-scroll.md`）。Flutter は木を分けて、この確かめを layout で払わない。contents の子が変わると layout し直すのは箱を持つ祖先なので、`Versions.Children`・測りのキャッシュ・layout 境界の規則も 2 段になる。contents の戻り値に `.Background()` や `.On(...)` を付けても効かない。Taffy には `display: contents` が無いので（main 4204e36 の `Display` は Block・FlowRoot・Flex・Grid・None、`src/style/mod.rs` 251〜266 行目）、Taffy のテストを写す今の確かめ方も使えない。一覧を兄弟と混ぜる部品が要るようになったら、その費用を一時のビルドで測って決め直す
- **`Show` の作り直し:** 中身は、false から true に変わるたびに新しい Scope で作り、true から false に変わったらその Scope を破棄する。`fallback` も同じく、false の間だけの Scope で作る。true の間に true が書かれても作り直さない
  - SolidJS の既定の `Show` も、真偽が変わったときだけ作り直す（`render/flow.ts` 115〜124 行目）。Flutter の `Visibility` の既定（`maintainState: false`）は `visible ? child : replacement` で、隠した子を破棄する（`widgets/indexed_stack.dart` 452〜475 行目）
  - `Show` のノードを親に入れる前に条件が変わったら、`InvalidOperationException` を投げる。呼び手が持っているのは最初のノードなので、入れ替えると、呼び手には解放したノードが残る（V3a の実装、PR #369）
  - 値を中身に渡す形（SolidJS の `keyed`、`render/flow.ts` 113〜114 行目）は、要る部品が出るまで足さない。状態を残したまま隠したいときは、`Hidden` を Signal で切り替える。Flutter の `Offstage` は描かないが layout はする（`widgets/basic.dart` 3592〜3623 行目）ので、`Hidden` とは違う
- **同じキーの項目の値が変わったとき:** 行は使い回す。`render` は項目を `IReadOnlySignal<T>` で受け、値が変われば（`EqualityComparer<T>.Default` で比べる）その Signal に書く。行のフォーカスやスクロールの位置は残る
  - Flutter も、型とキーが同じなら Element を使い回し、新しい Widget で更新する（`widgets/framework.dart` 382〜384・3995〜4087 行目）。SolidJS の `For` は項目の参照がキーなので、同じ位置に新しいオブジェクトが来ると行を作り直す（`reactive/array.ts` 147・158 行目）。SolidJS の `Index` は項目を Signal にして書き直す（同 232〜233 行目）
  - 前と同じオブジェクトの項目は、比べずに Signal へも書かない。1 行の変更でも差分は全行を合わせるので、書くたびに Signal 自身の比較（レコードなら各欄）を払うと、1 万行で 1 行あたり約 26 ns かかり、差分の大半になった（V3a の実装、`docs/benchmarks/v3a-show-for.md`）
  - 順番の `IReadOnlySignal<int>` は、2 つ目の多重定義のときだけ作る。SolidJS の `For` も、描く関数が 2 つ目の引数を持つときだけ順番の Signal を作る（`reactive/array.ts` 58・169〜172 行目）
- **差分:** Vue の 5 段と最長増加部分列で、動かすノードの数を最小にする（`renderer.ts` の `patchKeyedChildren` 1834〜2076 行目、最長増加部分列は 2608〜2647 行目で O(n log n)）
  - 5 段は次のとおりである。1. 先頭から一致する分を合わせる。2. 末尾から一致する分を合わせる。3. 増えた分を作る。4. 減った分を消す。5. 残った中間を、キーからの表で突き合わせ、部分列に入らない行だけを動かす（2035〜2074 行目）。Inferno（`packages/inferno/src/DOM/patching.ts` 1318〜1320 行目）と ivi（`packages/ivi/src/lib/core.ts` 1356 行目）も最長増加部分列を使う。SolidJS の DOM の差分（dom-expressions の `reconcile.js` 2〜75 行目）は udomdiff 由来で、動かす数が最小になる保証は無い。Flutter は、先頭と末尾を合わせた後、中間の子を位置の順に置き直す（`widgets/framework.dart` 4138〜4329 行目）
  - キーを比べるのは項目とキーの配列の上で、ノードに触るのは、作る・消す・動かす・値が変わった行だけである。1 行足す、1 行消す、2 行を入れ替える、といった変更で、触るノードは数個で済む。全行の `NextSibling` を 1 回で書き直す形は、1 行足すだけでも 1 万行のノード（576 バイト）すべてに触るので採らない
  - **重なるキー:** 同じキーが一覧に 2 度以上出たら、古い一覧の同じキーの行と、出た順に 1 つずつ対応させる。対応する行の無い分は新しく作る。例外は投げない。SolidJS の `For` も、同じ項目が重なると次の位置へ順につなぐ（`reactive/array.ts` 130〜136・145〜146 行目）。Vue は開発ビルドで警告して続ける（`renderer.ts` 1955〜1971 行目）（V3 の設計の PR でオーナーが決定）
- **`ListSignal` で渡した並び（行 P02e3）:** `For` は `ListSignal<T, TKey>` を受ける key の引数の無い overload も持ち、差し替えの範囲の行だけを作る・消す・動かす。上の差分は、項目の Signal で渡した並びだけで走る。§3.4「並びの一部の差し替え」に書いた
- **木の操作と `Unlink`:** `For` は、行のノードを並びの順の配列に持ち、外す・差し込む・動かすときに前の兄弟を渡す。どれも O(1) になる
  - `UiTree` に internal の 2 つの操作を足す。前の兄弟を受け取ってノードを外す操作と、前の兄弟の後ろにノードを差し込む操作である。どちらも親の `Versions.Children` と layout の印を、今の `AppendChild` と同じに扱う
  - 行の Scope を破棄すると、その行のノードの `UiTree.Remove` が走る（§2.13「持ち主と外し方」）。`For` が先に外したノードなら、`Remove` は外す手順を飛ばして解放だけをする
  - 今の `Unlink` は前の兄弟を先頭から探すので（O(子の数)）、1 万行から 1 行ずつ外すと O(n²) だった（PR #340 のレビュー）。`UiNode` に `PrevSibling` を持たせる形は採らない。`NodeHandle` は 16 バイトで、空きは 2 バイトしか無く、すべてのノードが 576 → 592 バイトになる。V2 では、`LayoutStyle` が 8 バイト大きくなったことが、木全体の layout が 3〜8 % 長くなった分の約半分だった（`docs/benchmarks/v2-scroll.md`）
- **Scope:** `Show` と `For` は、呼ばれたときの今の Scope の下に、自分の Scope を 1 つ作る。行ごとの Scope と、`Show` の中身・`fallback` の Scope は、自分の Scope の下に `Scope.Run` で作る。項目と条件を読む Effect の中では作らない。Effect は作り直す前に、自分の中で作った Scope を破棄するからである（§2.3）。行を消すときは行の Scope を、`Show` と `For` の Scope を破棄するときはすべての行と中身を破棄する。描く間は、`UiWindow.Current` をその窓にする（§2.13「部品の関数が木を見つける方法」）
  - SolidJS も、行ごとに `createRoot` で所有者を作り（`reactive/array.ts` 102・158・168 行目）、`For` の所有者が片付けられると全行を破棄する（60 行目）
  - 行の `render` が投げたとき、または入れられないノード（無いノード、別の木のノード、親のあるノード、並びを入れる箱自身やその祖先。最後の 2 つは Issue #1167）を返したときは、例外を `ErrorReporting` に出どころ `Build` で渡し、その行は誤りのノードで位置を保つ（§2.2.2「未処理の例外の行き先」の問い 5）。差分の途中で投げると、`For` の配列と木の並びが食い違うからである。`Show` の中身と `fallback` が投げた時も、同じく報告して誤りのノードを置く。V3a の実装（PR #369）は、行を `Hidden` の空のノードにし、`Show` ではそのまま投げていたが、行 ER1 で改めた
- **費用:** 並べ替えと、項目の値の変更（行を作らない変更）は、割り当て 0 にする。差分に使う配列（キー、新しい順、最長増加部分列）は `For` が持ち、足りないときだけ伸ばす。行を作る・消すときは、ノード・Scope・ハンドラ・Effect の分を割り当てる
- **確かめ方（§12.1 の層）:**
  - 第 2 層（Core）: `Show` の切り替えと作り直し、`fallback`、同じ位置への入れ替え。`For` の作る・消す・動かす・値の変更・順番の Signal、最長増加部分列で動かす行の数、行の Scope の破棄とハンドラ・Effect が残らないこと、子を持つ箱への `For` が投げること、1 万行から 1 行ずつ外す時間が行の数に比例すること
  - 第 3 層（表示リスト）: 並べ替えた後の行の位置
  - 割り当て 0: 並べ替えのフレームと、値の変更のフレーム
  - 費用: 1 万行の一覧に対して、末尾に 1 行足す・1 行消す・逆順に並べ替える・1 行の値を変える、のそれぞれの差分の時間と次のフレームの段ごとの時間。`Show` の切り替え 1 回
  - V3c（`samples/Todo`）: MoonBit 版の V3 と同じ到達点を、C# 版でも満たす（§10.5 の表、§3.4.2「V3」）。見出しに件数を出し、欄に名前を打って Add を押すのを 3 回くり返すと `todos: 3` になる（欄は行 P02b、§4.9「Todo」。V3c の Add は番号の名前の項目を足した）。項目は `ScrollView` の中の Button で、位置を 64 にした後も 2 つ目の項目の y は変わらず、行の間の位置の画素がボタンの色になる。その上に、済みの印・消す・絞り込み・並べ替えを足す。形は V3c の Grill（Issue #380）で決めた。済みは文字の頭の印と灰色の文字、消すボタンはいつも見せ（行に載せたときだけ見せる形は、ホバーを読む口が要るので行 G1）、絞り込みは 3 つのボタンで選んだものの背景を変え、並べ替えは新しい順と古い順を切り替える 1 つのボタンである
  - 費用（V3c）: `samples/Todo` の起動と、何もしていないときのメモリ（`app-startup --idle`）。1,000 項目での各操作（足す・済みの切り替え・消す・絞り込み・並べ替え）の、変更・layout・描画の段の時間（`benchmarks/XylemUI.E2E` の `todo`。サンプルの `TodoApp` を参照する。サンプルは公開の API だけで書くので、段の時刻を読めない）

**`Show`の状態機械:** (1)退場アニメーション中に親のSignalが先に破棄されると、退場中のノードが存在しないデータを参照しうる（ゾンビComputation）。対策として`Exiting`遷移時に部分のスコープを一時停止する（`Scope.Pause`、§2.14「`Show` の登場と退場」）。部分の effect は依存の辺を残したまま走らず、走るはずだったものは溜めておく。(2)退場（`motion` の退場の間）に条件が`false→true`と高速に切り替わった場合の復帰契約は下表。

```csharp
public enum ShowState { Hidden, Entering, Visible, Exiting }

public static Element Show(IReadOnlySignal<bool> when, Func<Element> render, ShowMotion? motion = null)   // motion は D7 の Grill（§2.14）
{
    // whenがfalseになった瞬間: ShowStateをExitingへ遷移させ、
    //   1. このサブツリーのスコープを一時停止する（Scope.Pause。effect は走らずに溜まり、ビジネスロジックの再計算が止まる）
    //   2. 直前の描画状態（`NodeVisual` と文字の色、§5.0「描画の段とフレームの駆動」）をFreezeし、以降は部分の根のノードの
    //      出ている度合い（opacity/位置、使う人の値とは別）のみを Show 自身がアニメーションさせる（§2.14「`Show` の登場と退場」）
    //   3. motion の長さの終わりにScopeArena.Disposeする
    // Exiting中にwhenがtrueに戻った場合: サブツリーを復帰させ(Enteringへ)、スコープを再開して溜めた effect を走らせる（Scope.Resume）
    ...
}
```

- `Show(IReadOnlySignal<bool> when, Func<Element> render, ShowMotion? motion = null)`: `motion`省略時（`null`）は条件がfalseになった瞬間に即disposeする（V3 の形）。`motion` は D7 の Grill で `TimeSpan? exit` から改めた（§2.14、§8.1）。

**Show revival semantics**: `Exiting`中に`when`が`true`に戻った際の復帰契約を以下に明示する。

| 状態                                                         | 復帰時の扱い                               |
| ------------------------------------------------------------ | ------------------------------------------ |
| Exiting中の再表示                                            | 同一`UiNode`を復帰させる（作り直さない）   |
| Reactive graph（依存関係）の購読                             | 一時停止を解く（辺は残っている）           |
| local state（例: スクロール位置、選択範囲）                  | 保持したまま復帰                           |
| Scope配下のexternal resource（native handle、GPUリソース等） | 破棄済みでなければ保持、破棄済みなら再取得 |
| dispose済み（`motion` の退場の終了後）                       | 必ず新規`UiNode`として作り直す             |

**復帰時の初期同期プロトコル**: 再開した瞬間に現在のSignal値とComputed/Effectの状態がズレている可能性がある（`Exiting`中もSignal自体は更新され続けている場合があるため）。再開の直後に「溜めた effect のうち依存が変わったものを、現在のSignal値から再評価し、その結果に応じて必要ならdirty化してLayout/Paintへ反映する」という初期同期ステップを明示する。

```text
Exiting → (whenがtrueに戻る)
  ↓
resume（Scope.Resume。溜めた effect を 1 つのバッチで enqueue する）
  ↓
initial synchronization（依存が変わった effect だけを、現在のSignal値から再評価）
  ↓
dirty? （再評価の結果、前回の描画状態の Freeze 時点と値が異なっていればdirty）
  ↓
MarkDirty(§2.4) → 通常のInvalidation〜Layout/Paintパイプラインに合流
```

「data sourceがExiting中に破棄・再作成され、同一UiNodeが復帰する」というケースでUI状態とdomain状態の対応が崩れるリスクが指摘されているが、これはコンポーネント作者が`render`関数内でdomain側のkey変化を検知して明示的に`For`（§2.7）のkey reconciliation経由で扱うべき問題であり、`Show`自体の責務としては上表の契約と初期同期プロトコルのみを保証する。

**リソース種別ごとの保持方針**: `hidden`/`exiting`中に何を保持し何を破棄するかはリソース種別によって方針が異なるため、3層に分けて明示する。

| 層                | 該当する状態                                                                                                                     | hidden/exiting中の扱い                                                                                                                                                                                                                               |
| ----------------- | -------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Logical state     | Signal値、ローカル変数、スクロール位置、選択範囲                                                                                 | 常に保持（メモリコストが小さい）                                                                                                                                                                                                                     |
| Visual state      | 描画状態（`NodeVisual` と文字の色、§5.0）、アニメーション補間値                                                                                         | 保持しFreeze（§2.7既存の方針通り）                                                                                                                                                                                                                   |
| External resource | native window handle（§2.12）、GPUテクスチャ（§5.0.2のResourceManager）、IMEコンテキスト、a11yノード（§4.4.1）、イベントリスナー | `exiting`中は保持（即座の復帰性を優先）、`motion` の退場の終わりのdispose時に明示的に解放する。ただしGPUテクスチャ等メモリコストの大きいリソースは、`exiting`が一定時間（実装時にチューニング）継続した場合に先行解放し、復帰時に再取得する余地を残す |

- `For<T, TKey>(IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Func<T, Element> render)`（V3 の形は上の「V3 で入れる形」で、`render` は項目の Signal を受け、子を持たない箱への拡張メソッドにした）: create/reuse/move/removeを明示的に扱うreconciliation primitive。並び替え（例: `[A,B,C]`→`[C,A,B]`）では`UiNode`実体を作り直さず**アリーナ内の位置(`FirstChild`/`NextSibling`リンク)だけ動かす**。`key`→`NodeHandle`のマッピング（`Dictionary<TKey, NodeHandle>`）を保持し、リスト更新時に以下の4操作を分けて処理する。

```csharp
internal enum ForOpKind : byte { Create, Reuse, Move, Remove }

// リスト更新のたびに大量に作るため、record class ではなく struct にする
internal readonly record struct ForOp<T>(ForOpKind Kind, T? Item, NodeHandle Node);
```

`Move`は§2.5のアリーナ方式で`FirstChild`/`NextSibling`のリンクを繋ぎ替えるだけで完結し、a11y/IME/アニメーション状態を保持したノード実体の再利用とは独立して扱える。**この`For`のkey reconciliationは、§3.4のMaterialization（viewport reconciliation）とは別物であり、同一機構として流用しない。**

#### 移せる中身（行 RP1、Issue #1897）

動いている部分木を、作り直さずに別の親へ移す。行 DK1 のパネルや、別の区画へ動かすタブの中身に使う。型とメソッドの名前は [2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8071406207)した。Jetpack Compose の同じ機能の名前は `movableContentOf` である。独立した窓の間の移動の支え方は、下の「窓をまたぐ移動」に書く。

```csharp
public sealed class MovableContent : IDisposable
{
    public static MovableContent Create(Func<Element> render);   // render は、最初の Place で 1 回だけ呼ぶ
    public Element Place();                                      // 中身をここへ置き、置き場所の箱を返す。置いてあった所からは外れる
    public void Dispose();                                       // 中身を捨てる
}
```

**オーナーの決定（2026-12-25、Issue #1897）:**

- **書き方:** 移せる中身を物で持ち、置きたい所で `Place()` を呼ぶ。Flutter 3.50.4 は、同じ `GlobalKey` の部分木を見つけてつなぎ替える（`widgets/framework.dart` 123〜132 行目）。Avalonia 12.1.4 は、親から外したコントロールを別の親に入れ直す（`Avalonia.Base/Visual.cs` 677〜682 行目）
- **中身を作る時（[2026-12-26 に決定](https://github.com/YUKIKEDA/XylemUI/pull/1945#issuecomment-8073069056)）:** `render` は、初めて `Place` した時に 1 回だけ呼ぶ
- **置かれていない間:** 中身は残る。Flutter は、同じフレームの中で置き直さなければ捨てる（`framework.dart` 125〜127 行目）
- **置かれていない間の Effect:** 止める。閉じている間は保存や通知も起きず、置き直した時に、溜まった更新が走って最新になる。`Stack` の隠したページと同じである。止めるのは、フレームの終わりにどこにも置かれていない時（`Scope.Pause`）なので、移すだけなら止まらない（[決定の記録](https://github.com/YUKIKEDA/XylemUI/pull/1908#issuecomment-8069047750)）
- **捨てる時:** `Create` を呼んだ Scope が終わっていて、しかもどこにも置かれていない時と、`Dispose` を呼んだ時に捨てる。作った所が先に終わっても、別の所に置かれている間は残す。タブを別の区画へ移してから元の区画を閉じても、タブは消えない。Flutter も、前の親から外して新しい親に付けるので、前の親が終わっても残る作りである（`framework.dart` 4499〜4552 行目）
- **2 か所に置いた時:** フレームの終わりに、置いた所が 2 つ以上残っていれば `InvalidOperationException` にする。フレームの中の例外なので、ほかの例外と同じく `ErrorReporting` に届く。移す途中の重なりは許す。先に新しい所へ置き、後から古い所を消す順でも書けるからである
- **テーマと言語:** `Create` を呼んだ所の値のままにする。親から受け継ぐ文字の大きさと色は、移した先に従う

**動き:**

- **持ち主（導いた）:** 上の「置かれていない間」「捨てる時」「テーマと言語」の決定から、次のように決まる
  - 中身は自分の Scope を持ち、`render` はその中で走る。`Place` を呼んだ所の Scope の子にはしない。子にすると、動かすたびに古い所の後始末が中身を捨てる
  - `Create` を呼んだ Scope が生きている間は、置かれていてもいなくても残る（Effect を止める所は、作った Scope に従わない。下の「止める所は、置いた所に従う」）
  - `Create` を呼んだ Scope が破棄される時、中身がどこかに置かれていれば残す。その後の持ち主は、中身を置いている所（`Place` が作った 1 つの置き場所）である。置かれていなければ、作った Scope と一緒に破棄する。中身の Scope は、初めから誰の子にもせず、作った Scope の後始末で判断する
  - 持ち主が置いている所に替わった後は、置いている所が終わって、次の所に置かれなければ破棄する。同じフレームの中で別の所へ置き直せるように、判断はフレームの終わりにする。窓が閉じる時はもうフレームが来ないので、窓の根の Scope を破棄し終えた時に判断する
  - `Context<T>` は `Create` を呼んだ所からたどる。作った Scope から外れた後も、後から作る部分（`For` の新しい行など）が値を引けるように、中身は、見えていた値の写しを、作る時に自分の Scope に持つ
  - 比べた実装: GPUI の `Entity` は、どれかのハンドルが残る間は生き、最後の 1 つが消えた時に捨てる（`gpui/src/app/entity_map.rs` 360〜376 行目）。作った所と置いている所のどちらかが持つ間は残る、この形と同じ考え方である。SolidJS の `createRoot` は、親の後始末から外した持ち主を作れるが、捨てるのは呼んだ側の仕事になる（`packages/solid/src/reactive/signal.ts` 150〜166 行目）。それを置いている所の仕事にして、捨て忘れを無くす
- **止める所は、置いた所に従う（上の「置かれていない間の Effect」の決定から導いた）:** 置かれている中身の Effect が止まるかは、作った Scope ではなく、置いた所の Scope で決まる。隠した `Stack` のページで作った中身を、見えている区画へ移せば、中身は動き続ける。隠したページへ移せば、そのページのほかの中身と同じに止まる
  - 今の `Scope.TryHold` は、Effect の Scope から親へたどって、止めた Scope を探す。中身の Scope に来たら、親（作った Scope）ではなく、今の置き場所の Scope へ進む。置き場所は中身の側の表に持ち、`ScopeData` には、中身の Scope かを示す bool だけを足す。この道は、止めた Scope が 1 つも無ければ通らない（`Scope.PausedCount`）
  - 置き直した時は、前の所で溜まった Effect を列に戻す。新しい所も止まっていれば、その所の下にもう 1 度溜まる。溜まりを探すのは、止めた Scope がある時に置き直した 1 回だけである
  - 置き場所が終わってから置き直すまでの間（同じフレームの中）は、止まっていない物として扱う。フレームの終わりにどこにも置かれていなければ、中身の Scope そのものを止める
  - `Context<T>` と後始末は、これまでどおり作った側をたどる
  - 比べた実装: Flutter の動きの時計（`Ticker`）は、つなぎ替えで `activate` が呼ばれると、新しい先祖の `TickerMode` を取り直す（Flutter 3.50.4 の `widgets/ticker_provider.dart` 387〜390・483〜486 行目）
  - テスト: 作った `Stack` のページを隠しても、見える所に置いた中身の Effect が走ること。隠したページへ移すと止まり、見える所へ戻すと、溜まった分が 1 回走ること。隠したページで溜まった Effect が、見える所へ移すと走ること
- **置くノード（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1945#issuecomment-8071998446)）:** `Place` は、置き場所ごとに新しい箱（1 マスの Grid）を返し、中身の根をその唯一の子にする。中身は箱いっぱいに広がる。中身が別の所へ移ると、箱は空になり、置いた Scope が終わると消える
  - 中身の根をそのまま返す形にしない理由: 親の入れ物は、受け取ったノードを覚え、そのノードに自分の設定を書く。`Stack` は隠したページに `Hidden` を、Grid は子にマスの番号を書き、`Show` は覚えたノードを次の部品と取り替える。根をそのまま渡すと、移した先でも前の入れ物の `Hidden` やマスが残り、前の入れ物は、もう自分の子ではないノードを取り替えようとする
  - `Place()` の戻り値に付けた設定（伸びる割合、マス、余白など）は置き場所に付き、中身とは一緒に動かない
  - 大きさ: 箱に大きさを付けなければ、中身の大きさになる。中身が別の所へ移った後の空の箱は、`Show` の空の部分と同じく `Hidden` にして、layout から外す。箱に付けた大きさも、親の間隔（`Gap`）も取らない。親の入れ物が箱の `Hidden` を外しても、空の間は外れたままにする
  - 箱そのものは、読み上げソフトの木に現れず、フォーカスもポインタも受けない
  - 費用: 置き場所 1 つにつき、ノードが 1 つ増える
- **計った大きさ（導いた）:** 中身は、自分の根を計った結果を 8 つまで覚え、次の置き場所でも使う。中身のどこかが変われば捨てる。新しい置き場所は、縦の並びの中で中身の大きさを 7 通り尋ねるが、ノードが覚えるのは 4 つ（`MeasureCache.Capacity`）なので、これが無いと、同じ大きさの所へ移すだけで中身を全部計り直す。覚える分は中身 1 つにつき 664 バイトで、`MovableContent` を使わない部品は払わない
- **置いた所が終わる時（導いた）:** 中身のノードは解放せずに外す。先祖のノードの解放は部分木の全体に及ぶので、`Remove` は、解放の前に、下にある置き場所の箱から中身を外す
- **保つもの（行 RP1 の範囲と、上の決定から導いた）:** ノードの番号、Signal と Effect、スクロールの位置、取り消しの履歴、動いている途中のアニメーション。a11y の節の ID、フォーカス、ポインタのキャプチャ、IME の変換は、同じフレームの中で置き直した時に保つ。フレームの終わりに置かれていなければ、隠した時と同じに外し、置き直しても戻さない（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1945#issuecomment-8073068637)）。その時の a11y の節は、隠した部品と同じく木から外れ、置き直すと新しい ID で入る。隠れた所や使えない所へ移した時も、フォーカスと IME の変換は、そこで隠した時、使えなくした時と同じに外す。別の窓へ移した時は、キャプチャ、IME の変換、節の ID を保たない（下の「別の窓へ移す時」）
- **作り直すもの:** 位置と深さ、文字の受け継ぐ値、先祖から受け継ぐ使えない状態（`Disabled`）。古い親と新しい親の両方に layout の印を付ける。先祖から受け継いだ `Disabled` は、使える所へ移したら外す
- **窓が渡す値（導いた）:** `WindowControls`、`WindowSurface`、OS の見た目、「動きを減らす」、`Launcher`、`FileDialogs`、`Announcer` は、置いた窓の物に替える。替えないと、移した中身の「窓を閉じる」ボタンが前の窓に効き、前の窓が閉じた後は OS の見た目の変化が届かないからである。中身は自分の Scope で中継の値を渡し、`Place` がその先を付け替える。値ごとに、2 つ目の窓へ移した後に 2 つ目の窓の値へ替わることと、1 つ目の窓を閉じた後も変化が届くことをテストする
- **窓が OS から決めた言語（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8071406551)）:** 今いる窓に従う。アプリが言語を何も決めていない時の値で、違いが出るのは、作った窓を閉じた後に OS の言語や時刻の形が変わった時だけである。窓をまたぐ移動と一緒に作る
- **窓をまたぐ移動（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1908#issuecomment-8071118929)）:** アプリ全体で 1 つの `UiTree` を持ち、窓はその木の根の 1 つにする。別の窓へ移しても 1 つの木の中のつなぎ替えなので、ノードの番号も状態もそのまま残る。ノードは窓の番号を持ち、描き直しと並べ直しの列は窓ごとに分ける
  - 費用（[`rp1-window-trees.md`](../benchmarks/rp1-window-trees.md)）: 窓が 1 枚のアプリでは、フレームの時間は今と幅が重なる。2 枚の窓のノードが交互に並ぶ最も悪い時は、10,001 ノードの全部の並べ直しの中央値が 25 % 長い
  - 弱い所: 閉じた窓のメモリは OS に戻らず、次に作るノードが使い回す。10,001 ノードの窓で 19.6 MB である
  - 比べた実装: Flutter 3.50.4 は、1 つの widget の木に、窓に当たる `View` を並べられる（`widgets/view.dart` 650〜667 行目の `ViewCollection`）。GPUI は、状態を持つ `entities` を、窓ごとではなくアプリに 1 つ持つ（`gpui/src/app.rs` 830 行目）。Avalonia 12.1.4 の部品は窓に縛られない物で、付いた時に描画の相手を取り直す（`Avalonia.Base/Visual.cs` 537 行目）
- **誤り（.NET の例外の使い分けから導いた。今の状態でできない操作は `InvalidOperationException`、捨てた後の操作は `ObjectDisposedException`）:** 中身を自分の中に置いたら `InvalidOperationException`、`Dispose` の後の `Place` は `ObjectDisposedException` を投げる。置いてあった中身を `Dispose` したら、その所の箱は空になり、場所を取らない

#### アプリで 1 つの木（行 RP1 の PR 2、Issue #1897）

「窓をまたぐ移動」の決定（アプリ全体で 1 つの `UiTree` を持ち、窓はその木の根の 1 つにする）を、どう作るかを書く。アプリの作り手に見える動きは、この節では変わらない。下はどれも、決定と今のコードから導いた。

**誰が何を持つか:**

| 物 | 持つ所 |
| --- | --- |
| ノードのアリーナ、計測の cache、文字の道具、ノードに 1 つずつ付く値（テスト ID、a11y の情報など） | 木（`UiTree`）。アプリに 1 つ |
| 文字の編集の設定、キーの繰り返し、通知の長さ、スクロールバーを隠すか、パスワードを見せるか | 木。OS の設定はアプリに 1 組なので、`AppCore` が 1 回だけ渡す |
| 根、列、フォーカス、ポップアップ、アニメーションの時計、読み上げの木、題、倍率、IME の相手 | 窓（`UiWindow`）。PR 1 で分けた |
| 並べた後に回す物（下の「並べた後の処理」） | 窓。この PR で木から移す |
| 部分木が捕まえたポインターを手放す口（`LosePointer`） | 窓。1 つの木のままでは、最後に開いた窓の口が前の窓の口を上書きする |
| 開発者向けの道具が値を試している部品の見張り（`UiTree.PartWatcher`） | 窓。見張りは窓に 1 つで、木には最初の 1 つしか付かないので、2 枚目の窓で試した値が付け直されない。知らせる所は、動いたノードの窓から引く。試した値そのもの（`UiTree` の `_tried`）はノードから引くだけなので、木に残す |

- `AppCore` が木を作り、窓の核（`WindowCore`）は、その木に `UiWindow` を 1 つ足す。`HeadlessApp` も同じ形にする
- OS の設定は、窓の核が 1 つずつ、開いた時と変わった時に木へ渡す。同じ値を渡しても何も起きないので、実際に効くのは最初の 1 回である。窓ごとに持つ値（アクセスキーの下線を出すか）は、後から開いた窓が、作られた時に木から読む
- 倍率は窓ごとだが、並べる計算はノードごとに窓を引かない。並べる、測る、見た目を変える入口が、その窓の倍率を木に書いてから始める（`UiTree.LayoutScale`）
- `NodeTimes` は木に残した。測る窓のフレームだけが、始めに置き、終わりに外すので、ほかの窓のノードは数えない
- アクセスキーを押した時の口（`UiTree.AccessKeys`）は木に 1 つで、押された窓の入力を受け取る
- `UiTree.MainWindow` は、アプリに属さない木（テストとベンチマークが作る）の窓を引くためだけに残る。アプリの木で今の窓が無いまま聞かれた時は、デバッグ版では止める（違う窓にノードが入るため）
- 言語、OS の見た目、「動きを減らす」は、今までどおり窓の根の値として渡す

**木を鍵にした表の持ち主:** 部品の側は、`ConditionalWeakTable<UiTree, …>` で「窓ごとの物」を持っている。1 つの木では、そのままだと全部の窓で共有になる。たとえば、窓 A の通知が、窓 B の通知が消えるのを待つ。`src` と `tools` の、木を鍵にした静的な表を全部（13 個。main の e2c946c9）調べ、次の決まりで持ち主を決めた。

- 窓に 1 つの値（今出ている物、待ち行列、開いている物の一覧、時計に載る物）は、窓が持つ。表の鍵を `UiWindow` に替える
- ノードごとの行を、ノードから引くだけの表は、木が持つ。ノードの番号は窓をまたいで重ならず、部分木が窓を移っても、行を移さなくてよい

| 表 | 中身 | 持ち主 |
| --- | --- | --- |
| `ToastQueue.Queues` | 出ている通知と待ち行列 | 窓 |
| `Tooltip.Tooltips` | 出ているツールチップ、最後に閉じた時刻 | 窓 |
| 同じ表の `Anchors` | ツールチップを持つノード | 木 |
| `HoverCard.HoverCards` | 出ているカード | 窓 |
| `DialogButtons.DialogTablesOf` | 開いているダイアログの背景の重なり | 窓 |
| 同じ表の `EnterButtons` | Enter を自分で受けるボタンのノード | 木 |
| `MotionLoop.Shared` | 分け合う、終わらない動き。窓のフレームで進む | 窓 |
| `FontTurns.OfWindows`（PR 2 の検索で見つけた） | フォントの一覧で、行の字形を順に作る番。窓のフレームで進む | 窓 |
| `AccessText.AccessKeys` の `Bars` | メニューバー。選ばれている間、窓のアクセスキーを止める | 窓 |
| 同じ表の `Texts`・`Items`・`Hosts`・`Targets` | ノードごとのアクセスキー。押した時は、その窓の根とポップアップからたどって引く | 木 |
| `HoldButton.HoldButtons` | 長押しのボタンのノード | 木 |
| `Icon.IconsOf` | アイコンのノード、色を付ける部品のノード | 木 |
| `StackPages.Tables` | `Stack` のノード。探す時は、渡された根の下にある物だけを選ぶ | 木 |
| `HotReloadPlaces` の `Rows`・`States`（開発用。NativeAOT には入らない） | 一覧の行の項目のキー、自分の状態を持つノード。作り直しの前後に、窓の根からたどって引くか、窓の根の下にある物だけを選ぶ | 木 |
| `ButtonDress._joinable`、`Fluent.Card._cardParts`（鍵は `Primitive.TreeKey`） | つなげるボタンのノード、カードの部分のノード | 木 |

- `ConditionalWeakTable` のうち、鍵がテーマ（`FluentTheme`）とシグナルの物は、木と関わらない
- `AppFonts` は、文字を測る木を弱い参照の一覧で持つ。1 つの木では 1 件になる。フォントが変わった時は、全部の窓にフレームを頼む
- 木が持つテスト ID の表は、ノードから引くだけである。`HeadlessWindow` は、今と同じく自分の窓の根とポップアップの下だけを探す
- PR 2 を始める時に、同じ検索をもう 1 度行った（main の 2f094e28b）。増えた表は `FontTurns` の 1 つである

**今の窓:** 部品の関数、Effect、ハンドラは「今の窓」（`UiWindow.Current`）を見て、ノードを作る。木が 1 つなので、木からは窓が決まらないからである。PR 2 の前は「今の木」（`UiTree.Current`）だった。置く所は同じで、Effect とハンドラでは、そのノードの窓を置く。

- 新しいノードは、今の窓の番号を持って生まれる
- 別の窓で作った要素を子にすると、例外になる。木の違いではなく、窓の番号を比べる。要素の Scope は作った窓の物で、その窓と一緒に消えるので、黙って受けると、後で中身が消える。窓をまたげるのは `MovableContent` だけである。`AppendChild` と `InsertAfter` も、番号が違えば例外にし、`MovableContent` の置き場所だけを通す
- 2 つの要素の木を比べる所は、どれも窓の番号の比べに替える。替えないと、ほかの窓の要素を黙って受け入れる。main の e2c946c9 で調べた所は次のとおりである。PR 2 を始める時に、同じ検索をもう 1 度行う
  - 例外にする所: 子（`Elements` の `Children`、`Show` などの部分、画像の代わりの要素）、窓の根、文の中の要素（`AddInline`）、ポインターを捕まえるノード、a11y の関係の相手、`Field` の相手、`VirtualColumns` のセル、テストの `HeadlessWindow` に渡すノード
  - 無い物として扱う所: a11y の `ActiveElement` と読み上げの持ち主
  - 替えなくてよい所: `Form` の欄の並び（`FormState`）。持ち主のある窓の中の欄も、同じ `Form` に入ることがある。根が違う 2 つの欄は登録の順にするので、1 つの木でも結果は変わらない
  - 開発者向けの道具の変更の記録（`ChangeLog`）は、見ている窓のノードだけを残す

**窓を閉じる時:** 窓の木を GC に任せることはできないので、窓が残した物を自分で返す（`UiWindow.Release`）。

1. 根の Scope を破棄する（今と同じ）
2. 窓の根とポップアップの根のノードを、木から外して解放する
3. 窓の時計、読み上げの木、列を空にする（画像のキャッシュはアプリの物なので残る、下の「別の窓へ移す時」の決定 6）
4. 窓の番号は、その窓のノードがすべて解放されてから返す

- 置き場所の変わった `MovableContent` の一覧（`UiTree` の `_movedContents` と `_arrivals`）も窓に移す。フレームの終わりと窓を閉じる時（`UiTree.SettleContents`）に、置き場所の無い中身を止めるか捨てる。木に残すと、窓 B のフレームや、窓 B を閉じる時が、窓 A で置き直す前の中身まで始末する。ノードから引くだけの表（`_places`・`_emptyPlaces`）は木に残す

- 番号に世代は付けない。生きたノードがある間は返さないので、古い番号が別の窓を指すことは無い。そのために、窓はノードの数を数える（作る、窓を移る、解放する、の 3 か所）
- 根の Scope の外で作られて残ったノード（アプリの根の Scope が持つ要素など）があれば、番号は残る。その窓は閉じた印を持ち、フレームを頼まれても何もしない
- 残るメモリは、同時に生きたノードの数の最大で決まる。閉じた窓のスロットは、次に作るノードが使う（上の「弱い所」）

**持ち主のある窓（行 MW1、PR #1943）:** `Window` の要素が開く窓も、1 つの木の、番号の違う窓である。#1943 のコードと比べて、次を確かめた。

- `Window` は、持ち主の窓の核を今の窓から引く。言語の Scope（`UiWindow.LocaleScope`）と同じく、窓が持つ
- 開いた窓の根を作る時と、その窓の Effect とハンドラでは、開いた窓を今の窓にし、終わったら前の窓に戻す。`Window` を呼んだ所は持ち主の窓のままである
- 窓の根の Scope は、持ち主の側の `Window` の Scope の子である。Scope の親子は窓をまたぐが、ノードはまたがない。持ち主の側で作った要素を、開いた窓の中で子にすると、今と同じく例外になる
- 持ち主を閉じる時は、持ち主のある窓を先に閉じる（`AppCore.CloseNow`）。上の 1〜4 は、窓ごとにこの順で行う
- ホットリロードは、前の根を残したまま、同じ窓に新しい根を作る。新しい根のノードも同じ番号を持ち、窓のノードの数は両方を数える。持ち主の作り直しの途中で、開いたままの窓の根も作るので（`OwnedWindow.TakeOver`）、その間だけ今の窓を替える

**並べた後の処理:** 仮想の一覧、スクロールの範囲、大きさの Signal、切り詰めの印、表の列、並べた後に呼ぶ見張り、アプリが GPU で描いた絵の部品（`UiTree.Surfaces`、§5.0.5）は、今は木の表を全部回る。1 つの木のままでは、窓 A のフレームが窓 B の一覧まで回し、B の行を A のフレームで作ることがある。

- これらの表を `UiWindow` に移す。1 つの窓のフレームは、自分の窓の分だけを回る
- 下に付いていく一覧（§3.4「下にそろえる一覧」）のうち、新しい項目の読み上げを待つ物の列も、窓が持つ。読むのは、その窓の読み上げの木を新しくした後である。最小化している間に来た項目を読まない決まりも、一覧のある窓の値で決める
- 絵の部品の表は、並べた後に大きさを読む時のほか、フレームの中で新しい絵を出す時（`WindowFrames` が `ExternalSurface.ShowNewest` を呼ぶ 2 か所）と、窓が見えるかを伝える時（`UiTree.SetWindowVisible`）にも回る。木の表のままでは、窓 A のフレームが、窓 B の部品の絵まで「出した」と数える。窓が見えるかの値（`IsWindowVisible`）も窓に 1 つなので、窓に移す
- 表に載るノードには印を 1 ビット付ける。部分木が窓を移る時（`UiWindow.TakeNode`）は、印のあるノードだけ、表の行を移す
- 比べて選ばなかった形: 木の表のまま、回る時に窓で絞る。窓 1 枚の時間は変わらないが、窓が増えるほど、どの窓のフレームも、ほかの窓の行の数だけ長くなる

**部分木が窓を移る時（PR 4 で作る。形だけ、ここで決める）:**

- **動いている途中の物:** 時計は窓ごとに残す。窓ごとに更新の間隔が違い、隠れた窓は止まるからである。時計に載る物（`Ticking`）は、自分の窓を答える。ノードを持つ物（遷移、`Show` とポップアップの出入りなど）は、ノードの窓を答える。ノードを持たない物（`Animation`、`FrameCallback`）は、作った所の窓を指す中継の値を持つ。中身（`MovableContent`）の中で作った物の中継は、中身を置いた窓を指す
  - 中身が窓を移ったら、前の窓の時計を 1 回だけ回り、窓の変わった物を新しい窓の時計へ移す。費用は、動いている物の数で決まる
  - 2 つの窓のフレームの時刻は、前後することがある。移った物の時刻は、前に進めた時刻より戻さない
  - 比べた実装: Flutter 3.50.4 の `Ticker` は、アプリに 1 つの `SchedulerBinding` に載る（`scheduler/ticker.dart` 299 行目）。Avalonia 12.1.4 の時計も `MediaContext` に 1 つである（`Media/MediaContext.Clock.cs` 11〜12 行目）。どちらも移す必要が無いが、窓ごとの間隔で進める XylemUI の決まり（§2.11）には合わない。GPUI は、次のフレームの呼び出しを窓ごとに持つ（`gpui/src/window.rs` 2710〜2716 行目）
- **元の窓が先に閉じる時:** 中身が別の窓に置かれていれば、時計の物は、もう移っている。どこにも置かれていなければ、中継は窓を指さない。その間に動かし始めた物は中継に溜め、次に置いた窓の時計に載せる
- **画像、フォーカス、キャプチャ、IME、開いてあった窓:** 下の「別の窓へ移す時」に書く

**確かめること:**

- 10,001 ノードの描き直しと並べ直しの中央値が、窓 1 枚で main の幅に入る（`docs/benchmarks/rp1-window-trees.md` と同じ場面）
- 窓を 100 回開いて閉じ、2 回目から後は、アリーナの大きさ、生きたノードの数、どの表の行の数も増えない。GC の後のヒープも増え続けない
- 窓 A のフレームで、窓 B の仮想の一覧、スクロールの範囲、見張りが 1 度も動かない
- 窓 A のフレームで、窓 B だけに出ている絵が「出した」に数えられない。窓 A を最小化しても、窓 B の絵は見えているままである
- 窓 A で作った要素を、窓 B の部品の子にすると例外になる
- 開発者向けの道具で、窓 A と B の部品の値を試したまま、B の部品を作り直しても、B の試した値が付け直される。A の値を外しても、B の見張りは残る
- 窓 A と B で同時に、通知、ツールチップ、カードが 1 つずつ出る。A のダイアログの背景、A の選ばれたメニューバー、A のアクセスキーは、B の動きを変えない
- 窓 A を閉じた後も、窓 B の入力、フォーカス、アニメーション、読み上げの木が動く。A の番号を使い回した窓 C でも同じである
- 持ち主のある窓を開いたまま持ち主を閉じると、2 つの窓のノードがすべて解放され、番号が 2 つとも返る。開いたままホットリロードしても、2 つの窓のノードの数は増えない

#### 別の窓へ移す時（行 RP1 の 4 つ目の PR、Issue #1897）

`MovableContent.Place()` を、中身が今いる窓と別の窓で呼んだ時の動きを書く。今のコードは例外にする。公開の型とメソッドは増えない。

**オーナーの決定（2027-01-02。1〜4 は[記録 1](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8299408704)、5 は[記録 2](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8299419991)、6〜8 は[記録 3](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8300755865)）:**

1. **フォーカス:** 中身に付いていく。元の窓が前に出ていた時は、移した先の窓を前に出す
2. **押している途中:** 中身の中でポインタを押している途中（つまみを引いている途中など）に移ったら、その操作を取り消す
3. **画像:** 途切れずに出す。動く画像は、続きから動く
4. **中身から開いてあった窓（`Window` の要素）:** 開いたまま残り、持ち主が移した先の窓に替わる。元の窓を閉じても残る。メニューや一覧などのポップアップは閉じる
5. **テーマ:** 作った窓を閉じた後は、今いる窓のテーマに従う。2 つの窓のテーマが違う時は、元の窓を閉じた時に色が変わる
6. **画像のキャッシュ:** アプリに 1 つにする。`ImageCache` の上限（1,000 枚と 100 MiB）はアプリ全体の上限になり、窓を閉じても、その窓の画像は上限まで残る。窓が 1 枚のアプリでは何も変わらない
7. **先の窓が前に出ていて、利用者がそこで入力している時:** 先の窓のフォーカスを残し、移ってきた中身からフォーカスを外す
8. **中身から開いてあったモーダルの窓とダイアログ:** 答えるまで元の窓に残す。移した後に開いた物は、先の窓に出る。答える前に元の窓を閉じると、一緒に閉じる

**比べた実装:**

| | Flutter 3.50.4 | Avalonia 12.1.4 |
| --- | --- | --- |
| フォーカス | 付いていく（`widgets/focus_manager.dart` 1049〜1080 行目）。窓（`View`）を前に出すよう OS に頼む（`widgets/view.dart` 227〜238 行目） | 木から外れた時に消す（`Avalonia.Base/Input/InputElement.cs` 564〜576 行目） |
| 押している途中 | 押した時の相手に送り続ける（`gestures/binding.dart` 420・438 行目） | つかむ相手が、外れる前の親に替わる（`Avalonia.Base/Input/Pointer.cs` 155〜158 行目） |
| 画像 | キャッシュはアプリに 1 つ（`painting/binding.dart` 79 行目） | 調べていない |
| ポップアップ | 調べていない | 閉じる（`Avalonia.Controls/Primitives/Popup.cs` 897〜900 行目） |
| 開いた窓の持ち主 | 調べていない | 出す時に決まり、後から替える公開の口は無い（`Avalonia.Controls/WindowBase.cs` 117〜120 行目） |

WinUI は調べていない（手元にソースが無い）。

**`Place()` の中の順:** どれも `Place()` の中で済ませる。窓を前に出すことと OS の持ち主を替えることだけは、OS がアプリの窓を呼び返すので、反応の流れが終わってから行う（`OwnedWindow.Show` と同じ）。

1. IME の変換を確定し、押している途中の操作を取り消し、中身の下のポップアップを閉じる
2. 中身の中のフォーカスを覚え、元の窓の `Focus` から外す
3. 部分木のノードの窓の番号と、窓の表の行を移す（上の「部分木が窓を移る時」）。時計に載る物も移す
4. 窓が渡す値、言語、テーマの中継を付け替え、開いてある窓の持ち主を替える
5. 新しい箱に置き、両方の窓に layout と描き直しと読み上げの木の印を付ける
6. 覚えたフォーカスを、先の窓に置く

**決定と今のコードから導いた点:**

- **前に出す:** `WindowHandle.Activate` と同じ呼び出しを使う。最小化してあれば元に戻る。元の窓が前に出ていない時は、どの窓も前に出さない。先の窓は、次に前に出た時に、そのノードへフォーカスを返す（今の `FocusManager` の、前に出ていない窓の覚え方のまま）
- **中身にフォーカスが無い時:** 先の窓のフォーカスは変わらず、どの窓も前に出さない。決定 1 は、中身の中にフォーカスがある時の答えだからである
- **隠れた所や使えない所へ移した時:** フォーカスを持てないので、同じ窓の中で移した時と同じに外す
- **キーで押している途中:** ポインタと同じに取り消す。フォーカスが元の窓から外れるので、キーを放した知らせが元の部品に届くとは限らない
- **中身から始めたドラッグ:** 押している途中なので取り消す。タブを窓の外へ引き出す操作（行 DK4）は、放した後に移すので当たらない
- **IME の変換:** 確定してから移す。変換は OS の側では窓ごとの入力の相手に結び付き、別の窓の相手へ渡せない。今のコードも、欄からフォーカスが外れる時に確定する（`TsfTextInput.ReleaseAttached`）。捨てると、打った文字が消える。Flutter は、窓の番号を伝え直して変換をつなぐ（`widgets/editable_text.dart` 3435〜3440 行目）
- **計った大きさ:** 先の窓の倍率が違えば、中身とその下のノードが覚えた大きさを捨てて計り直す。文字の幅は、倍率ごとに画素に合わせて決まるからである。倍率が同じなら、覚えた大きさを使う
- **言語:** 今いる窓に従う（上の 2026-12-26 の決定）
- **テーマの替え方:** 替えるのは、作った所で見えていたテーマが、作った窓の根の物だった時だけである。アプリが部分木に付けたテーマは、窓の見た目に従う値ではないので、そのまま残す
- **読み上げの木:** ノードの節は、元の窓の木から外れ、先の窓の木に新しい id で入る。id は窓の木ごとに 1 から数えるので（`AccessibilityTree` の `_nextId`）、持ち越すと先の窓の節と重なることがある。フォーカスが付いていった時は、先の窓でフォーカスの知らせを出す
- **開いた窓の中へ、開いた中身を置く:** 今と同じく `InvalidOperationException` になる。開いた窓の根の Scope は中身の Scope の下にあるので、「中身を自分の中に置く」に当たる。そのため、持ち主の輪はできない
- **持ち主の HWND:** `SetWindowLongPtr` の `GWLP_HWNDPARENT` で替える。Avalonia 12.1.4 も、出す前にこの形で持ち主を決める（`src/Windows/Avalonia.Win32/WindowImpl.cs` 756 行目）。**出ている窓の持ち主を替えた時に、重なりの順と、持ち主の最小化で隠れることが新しい持ち主に従うかは、まだ確かめていない。** 実装の最初に、本物の窓のテストを CI で走らせて確かめる。従わなければ、OS の窓を一度隠して出し直すかを、オーナーに聞く
- **決定 7 の範囲（導いた）:** 先の窓が前に出ていて、フォーカスが文字を受け取る部品（IME の相手になる欄）にある時だけである。フォーカスがボタンなどにある時と、どこにも無い時は、決定 1 のとおり中身に付いていく。先の窓の「戻す」ボタンを押して中身を引き取る時は、これに当たる
- **モーダルの窓を先の窓へ移さない理由（決定 8）:** モーダルの窓は、開いた窓を使えなくしている。持ち主を替えると、先の窓が突然使えなくなる

**アプリに 1 つの画像のキャッシュ（決定 6 を、どう作るか）:** 移しても画像の側は何もしないので、読み込み中の画像も、動く画像も、そのまま続く。同じ画像を 2 つの窓で出しても、デコードもテクスチャも 1 つで済む。窓ごとにした理由は「テクスチャがその窓のレンダラの物」だったが、行 MW1 の後は、GPU のデバイスはアプリに 1 つである。次の 5 つは、アプリが書くコードには出ない。

- **持ち主（作り手の選択）:** `TextureCache` と画像のキャッシュ（`AppImageCache`）は、アプリで 1 つの木（`UiTree`）が持ち、`AppCore` がアプリの終わりに空にする。窓は木から使う（§6.0.1「デバイス、アトラス、資源」）。画像ごとのテクスチャの表（`ImageTextures`）は、デバイスの共有の物（`D3D11DeviceResources`）が持つ。アップロードと解放の列は、次に描いた窓のレンダラが空にする。窓を閉じた時は、そのレンダラが、解放された分を放す。どの窓のレンダラも同じデバイスの同じ context で描くので、順番は描いた順になる。木の絵（`TextureCache.Reserve`）も同じ表に載る
- **ヘッドレスの窓（導いた）:** 窓ごとのデバイスでは、ほかの窓が送ったテクスチャを描けないので、1 つの `HeadlessApp` の窓は、デバイスを 1 つ分け合う。グリフのアトラスは窓ごとのまま変えない
- **覚える量（決定 6 から導いた）:** 数える組は、窓の数に関わらず 100 MiB まで（GPU の上では mipmap を入れて約 133 MiB）である。それに、上限の外で出ている画像の分が加わる。窓ごとのキャッシュでは、窓の数だけ倍になっていた
- **動く画像の時計（導いた）:** その画像を出している、見えている窓の 1 つの時計に載せる。時計は窓ごとにあり、隠れた窓の時計は止まる（上の「動いている途中の物」）からである。その窓が隠れるか閉じるか、画像がその窓から無くなったら、ほかの見えている窓の時計へ移す。見えている窓が無ければ、次のフレームは、窓が見えるまで待つ。閉じた窓を、キャッシュに残る画像は参照しない。参照が残ると、窓と木のメモリが、画像が上限で消えるまで解放されない。次のフレームの画素を書いたら、出している部品すべてに、それぞれの窓の描き直しの印を付ける。2 つの窓で同じ画像を出せば、同じフレームが出る
- **デバイスを失った時（導いた）:** 「読み込み中に戻す」処理（§5.0.2「画像」）は、窓ごとではなく、デバイスを作り直した時に 1 回だけ行う。キャッシュもデバイスも 1 つなので、窓の数だけ行うと、2 回目が、読み込み直した画像をまた捨てる。窓が 1 枚も無い間にデバイスを作り直した時は、次に開いた窓が別のデバイスで描くと分かった時に行う（キャッシュは、テクスチャがどのデバイスにあるかを覚えている）

試したこと（2027-01-02）: 同じデバイス（WARP、画面の外）の 2 つのレンダラに、画像のテクスチャの表を 1 つ持たせて描いた。1 つ目がアップロードした画像を、2 つ目はアップロード 0 回、テクスチャの作成 0 回で描き、画素は、1 つのレンダラが自分でアップロードして描いた物と全部同じだった。1 つ目を捨てた後も同じ絵が出て、次のフレームの画素は同じテクスチャに書けた。両方を捨てると、デバイスの参照の数は元に戻った。本物の GPU と、`MovableContent` を通した移動は、まだ試していない

**選ばなかった形:**

- 画像のキャッシュを窓ごとのままにし、移す時にテクスチャを手渡す: 同じ動く画像が元の窓にも残る時に、デコーダを 2 つに分け、新しいデコーダを今のフレームまで進めることになる。読み込み中の画像も、先の窓で読み直す
- フォーカスを外す、押している操作を先の窓で続ける、画像を読み直す、開いた窓の持ち主を元の窓のままにする、打っている欄からもフォーカスを奪う、モーダルの窓も一緒に移す: オーナーが選ばなかった

**PR の分け方:** どの PR の後も、別の窓への `Place()` は、最後の 1 つが入るまで今と同じ例外のままである。

1. 画像のキャッシュをアプリに 1 つにする。別の窓への `Place()` が無くても、窓が 2 枚以上のアプリで効く
2. 持ち主のある窓の持ち主を替える内部の口（Win32 とヘッドレス）と、本物の窓のテスト
3. 別の窓への `Place()`。時計、フォーカス、入力、値、テーマ、読み上げの木

**確かめること:**

- 入力の途中の欄を、前に出ている窓 A から窓 B へ移すと、B が前に出て、その欄にフォーカスがあり、次のキーがその欄に入る。取り消しの履歴と選んだ範囲も残る。A が前に出ていなければ、どの窓も前に出ない。B が前に出ていて、B の欄で打っている時は、次のキーも B の元の欄に入る
- 中身から開いたモーダルの窓は元の窓に残り、元の窓は答えるまで使えない。先の窓は使える。移した後に開いたダイアログは先の窓に出る
- 変換の途中で移すと、変換の文字が 1 度だけ確定し、先の窓で新しい変換を始められる
- つまみを引いている途中で移すと、部品に取り消しが 1 度届き、次の動きは届かない
- 静止画、読み込み中の画像、動く画像を移す。アップロードの数とデコードの数は増えず、先の窓の最初のフレームに絵がある。動く画像は、次のフレームから続く。同じ画像が元の窓に残っていても、2 つの窓で同じフレームが出る
- 中身から開いた窓は開いたままで、元の窓を閉じても残り、先の窓を閉じると閉じる。ポップアップは閉じる
- 倍率が 100 % の窓から 150 % の窓へ移すと、その窓で初めから作った中身と、全部のノードの位置と大きさが同じになる
- 元の窓を閉じた後に、OS の見た目、言語、「動きを減らす」を変えると、中身が先の窓と同じに変わる。元の窓を閉じる前は、テーマは元の窓のままである。アプリが部分木に付けたテーマは、閉じた後も変わらない
- 2 つの窓の間を 100 回往復しても、2 回目から後は、ノードの数、どの表の行の数、時計に載る物の数、GC の後のヒープが増えない
- 1,000 ノードと 10,000 ノードの中身で、移す時間と割り当てを、作り直す形と比べて測る。`MovableContent` を使わないアプリの、1 フレームの時間と割り当ては変わらない

### 2.8 Reactive graphとScope（所有権木）の関係

**Signalの依存関係グラフ（Reactive graph）とScopeによる所有権管理（§2.3）は別物であり、混同しない。** Reactive graphはComputationが複数のSignalに依存し、複数のComputationが同じSignalに依存しうる有向グラフ（ダイヤモンド依存を持ちうる）であり、木構造ではない。一方Scopeは「いつ購読解除・リソース解放すべきか」というライフサイクルの所有関係であり、これは木構造として成立する（親スコープの破棄が子スコープの破棄を含意する）。Signal/Computation/Effectを保持するのはReactive graph側の責務、Timer・Animationハンドル・イベントリスナー等の外部リソースの解放タイミングを管理するのはScope側の責務、と明確に分離する。

### 2.9 アーキテクチャ図（全体レイヤー構成）

**4層メタアーキテクチャ**: 詳細レイヤー図の前に、より高い抽象度でのグルーピングを示す。特に「Reactive runtime（UI Runtime層）」と「Presentation pipeline層」の境界を意識して設計することが、§2.2.2のScheduler・§2.4のInvalidationを実装する際の指針になる。

```mermaid
flowchart TD
    App["Application"] --> Decl
    subgraph Decl["Declarative UI / Components"]
        D1["Signal / Show / For / Element"]
    end
    Decl --> Runtime
    subgraph Runtime["UI Runtime"]
        R1["Reactive(§2.2) / Scope(§2.3, ScopeArena) / Scheduler(§2.2.2) / Arena(§2.5)"]
    end
    Runtime --> Pipeline
    subgraph Pipeline["Presentation Pipeline"]
        P1["Invalidation(§2.4) / Layout(§3) / Text(§4) / Paint(§5)<br/>HitTest(§7) / Semantics(§4.4.1) / Materialization(§3.4)"]
    end
    Pipeline --> Platform
    subgraph Platform["Platform Runtime"]
        PL1["Window / EventLoop(§2.11) / GPU(§5.2) / IME(§4.7) / A11y(§6.2)<br/>Clipboard / Font(§4.5) / Dialog / OS APIs(§6.0)"]
    end
```

**詳細レイヤー構成**

```mermaid
flowchart TD
    subgraph Dev["開発者層"]
        API["宣言的API: Signal / Show / For / Element"]
    end
    subgraph Core["コアエンジン層（C#・safeコード）"]
        Reactive["Fine-grained Reactive<br/>Scope所有権ツリー / Reactive graph"]
        Invalid["Invalidation<br/>dirty subtree伝播 / Layout boundary(§2.4)"]
        Layout["レイアウトエンジン<br/>統一ボックスモデル(Flex/Grid/Block)"]
        Materialize["Materialization層<br/>仮想化/viewport(§3.4)"]
        Imaging["画像のデコード（XylemUI.Imaging）<br/>Wuffs / libjpeg-turbo / libwebp を C の shim で<br/>EXIF / ICC（§5.0.4）"]
        Text["テキストパイプライン（XylemUI.Text）<br/>Unicode正規化→BiDi→スクリプト/フォント分割<br/>→HarfBuzz→改行→ラスタライズ(§4)"]
        Input["入力ディスパッチ<br/>capture/bubble + ヒットテスト"]
    end
    subgraph Render["描画層"]
        Paint["ペイントパス<br/>DisplayList構築(PaintCommand列, §5)"]
        Damage["Damageアキュムレータ<br/>old/new rect union"]
        GPU["GPUバックエンド<br/>Metal(macOS) / D3D11(Windows) / wgpu(Linux)"]
    end
    subgraph Interop["Interop層（unsafe C#）"]
        MInterop["Obj-C runtime P/Invoke（objc_msgSend）<br/>+ P/Invoke で書けない API だけの薄いObj-C shim"]
        WInterop["TerraFX.Interop.Windows<br/>Win32 / COM vtable 直接呼び出し（D3D11/DXGI/DirectWrite）"]
        LInterop["SDL3 / wgpu-native の C API を LibraryImport"]
    end
    subgraph Platform["プラットフォーム層"]
        Win["ウィンドウ管理<br/>AppKit/Win32直叩き / SDL3(Linux)"]
        A11y["a11yブリッジ<br/>UIA / NSAccessibility / AT-SPI(D-Bus)"]
        Font["フォント調達<br/>DirectWrite / CoreText / fontconfig"]
    end

    API --> Reactive
    Reactive --> Invalid
    Invalid --> Materialize
    Materialize --> Layout
    Layout --> Text
    Text --> Font
    Text -->|色のグリフの PNG| Imaging
    Layout -->|画像| Imaging
    Reactive --> Input
    Input --> Win
    Layout -->|rect更新| Paint
    Text -->|glyph_runs| Paint
    Paint --> Damage
    Damage --> GPU
    GPU --> MInterop
    GPU --> WInterop
    GPU --> LInterop
    MInterop --> Win
    WInterop --> Win
    LInterop --> Win
    Reactive -->|a11yノード同期| A11y
    A11y --> Win
```

矢印は主なデータフローの向きを示す。`Invalidation`と`Materialization`は`Reactive`と`Layout`の間の層である（それぞれ§2.4・§3.4）。GPUバックエンドとOS APIの間には必ずInterop層が存在する。MoonBit 版では C / C++ / Obj-C のシム層が必須だったが、C# 版は P/Invoke と unmanaged 関数ポインタで C API・COM を直接呼べるため、**Windows と Linux では中間のネイティブ shim を置かない**。macOS は Obj-C ランタイム（`objc_msgSend`・`class_addMethod`）を P/Invoke で呼ぶ。block を要求する API など C# から扱いにくい箇所に限り、薄い Obj-C shim（`.m`）を静的ライブラリとして同梱してよい。

**COM の呼び出し方式:** D3D11 / DXGI / DirectWrite は TerraFX.Interop.Windows の宣言を使い、COM の vtable を unmanaged 関数ポインタで直接呼ぶ（P1 スパイクで NativeAOT での動作を確認する）。ランタイムのマーシャリングを経由しないため NativeAOT と相性がよく、参照カウントを自分で管理できる。RCW（`ComImport`）は使わない。RCW の解放はファイナライザ任せになり、§2.11.1 の `ResizeBuffers` の前提（ビューを全て Release 済み）を守れないためである。

**Window/Surface/Swapchain/Renderer/EventLoopの責務分離**: 上図では`GPU`→`Interop`→`Win`という単純な流れに見えるが、実装上は`Window`（OSウィンドウそのもの）・`Surface`（GPU描画対象、§5.2のバックエンド実装が保持）・`Swapchain`（バッファ管理）・`Renderer`（DisplayListからGPUコマンドへの変換、§5.0で明記した原則）・`EventLoop`（§2.11のFrameScheduler）は互いに独立した概念であり、実装時にこれらを1つの巨大なクラスに混在させない。アプリの段のホスト（`IPlatformApp`、§6.0）が `EventLoop` を持ち、ウィンドウの段のホスト（`IPlatformWindow`）が `Window` と `Renderer`（`Surface`を内包）を組にして持つ（行 PL1。フレームの時計が Windows ではスワップチェーンに、macOS と Wayland では窓にあるため）。どれも別のクラスのままにし、各々が§11.6のInvariant 9/10（GPUバックエンドはUiNodeを直接参照しない、PlatformバックエンドはCore engine型を直接変更しない）に従って疎結合を保つ構成とする。

### 2.9.1 ソリューション構成（C# 版で追加）

```text
src/
  XylemUI.Core/                # Core: Reactive / Scope / Arena / Invalidation / Layout / Materialization
                               #       DisplayList / HitTest / Input / Focus / Popup。OS API を参照しない。部品は持たない
  XylemUI.Text/                # テキストパイプライン（§4.1）。XylemUI.Core から独立
  XylemUI.Imaging/             # 画像のデコード（§5.0.4）。C の shim は native/imaging/xylemui_image.c。Wuffs・libjpeg-turbo・libwebp を C の shim で呼ぶ。EXIF の読み手、ICC の変換（skcms）。Text と Core が参照する
  XylemUI.Primitives/          # 見た目のない部品（§13.1）。ロジック・a11y・キーボード・フォーカス・開閉状態だけ
  XylemUI.Primitives.Translations/ # Primitives の文言の訳（§4.11「部品の文言」）。Flutter の ARB から取り込んだ 82 言語（行 LC4 の実装の 2 つ目）
  XylemUI.Desktop/             # アプリの起動（XylemApp.Run）。OS のホストを §6.0 の契約で使い、OS の型を参照しない（V1d、PL1）。Primitives の訳を参照する（行 LC4）
  XylemUI.Theme.Fluent/        # Fluent 2 デザインシステム（§13.2）。Primitives に見た目を被せる
  XylemUI.Testing/             # ヘッドレスホスト・仮想クロック・入力注入・PNG（§12）。製品バイナリには含めない
  XylemUI.Testing.XUnit/       # xUnit v3 の [UiFact] / [UiTheory]（§12.5「スレッド」）
  XylemUI.Testing.D3D11/       # ヘッドレスのアプリに差し込む WARP の描画（§12.3「差し込み」、Windows）
  XylemUI.DevTools/            # 動いているアプリを調べる道具（§12.6、行 DT1〜DT6）。普通の発行には残らない
  XylemUI.DevTools.Cli/        # 端末と AI から使う .NET tool `xylemui-devtools`（§12.6、行 DT1。名前は提案）。アプリには入らない
  XylemUI.Rendering.D3D11/     # GPU バックエンド（Windows）
  XylemUI.Rendering.Metal/     # GPU バックエンド（macOS）
  XylemUI.Rendering.Wgpu/      # GPU バックエンド（Linux）
  XylemUI.Platform.Windows/    # Win32 / TSF / UIA / DirectWrite。Windows のホスト（§6.0）で、D3D11 のレンダラと組にする（PL1）
  XylemUI.Platform.MacOS/      # AppKit / CoreText / NSAccessibility（+ P/Invoke で書けない API だけの、native/macos の薄い Obj-C shim）
  XylemUI.Platform.Linux/      # SDL3 / fontconfig / D-Bus / AT-SPI / portal
  XylemUI.Generators/          # Source Generator（Binding 記述子等、§2.4）
  XylemUI.Analyzers/           # アプリの開発者に配るアナライザー（§2.2「アナライザー」、行 A1）
  XylemUI.Analyzers.CodeFixes/ # その修正の提案。Workspaces を参照するので別のアセンブリにする
samples/
  Todo/
  XylemUI.Gallery/             # 全機能のショーケース（§13.3、マイルストーン G1）
tests/
  XylemUI.Core.Tests/          # 第2層・第3層（§12.1）
  XylemUI.Text.Tests/          # 第1層：Unicode 適合性テスト（§8.13）
  XylemUI.Rendering.D3D11.Tests/ # 第4層：WARP ゴールデン画像
  XylemUI.Desktop.Tests/       # 第5層：アプリの E2E（G1 で XylemUI.Gallery.Tests を足す）
  XylemUI.Platform.Windows.Tests/ # OS の API と本物のウィンドウ
  XylemUI.Primitives.Tests/    # 見た目のない部品
  XylemUI.Analyzers.Tests/     # アナライザーと修正の提案（コンパイラの API で直に掛ける）
benchmarks/
  XylemUI.Benchmarks/          # BenchmarkDotNet のマイクロベンチマーク
  E2E/                         # §11.3 のシナリオ（10k Rows、タイピング、Jank、起動時間）
tools/
  UnicodeTableGen/             # Unicode データテーブル生成器（§4.1）
  FlutterArbImport/            # Flutter の ARB の取り込み（§4.11「部品の文言」、行 LC4 の実装の 2 つ目）
vendor/
  versions.lock                # HarfBuzz / FreeType / SDL3 / wgpu-native / Unicode のバージョン固定
```

- `XylemUI.Core` は `XylemUI.Platform.*` / `XylemUI.Rendering.*` を参照しない（MoonBit 版 C0 の「Core は win32 を import しない」と同じ規則）。OS のホストが Core の契約（`IPlatformApp`・`IPlatformWindow`、§6.0）を実装し、レンダラは描き先の `IRenderTarget` を実装する。
- OS のホストは、窓とレンダラを組にするので、その OS のレンダラを参照する。Windows では `XylemUI.Platform.Windows` が `XylemUI.Rendering.D3D11` を参照する（行 PL1、Issue #877 の Grill でオーナーが決定）。逆向き（Rendering が Platform を参照する）は無い。V1d までは、Platform は Rendering を参照せず、つなぐ所を `XylemUI.Desktop` に置いていた（§2.13「ウィンドウ」）。
- 部品の依存方向は `XylemUI.Core` ← `XylemUI.Primitives` ← `XylemUI.Theme.Fluent` の一方向。Core はボタン等の部品を一切持たず、特定のデザイン（色・フォント・アイコン・アセット）も持たない。OS の見た目（明暗、ハイコントラストの色、アクセントの色。`SystemAppearance`、§13.2）は OS から読む値で、デザインではないので Core に置く（行 TH1）。アプリは使うテーマだけを参照し、NativeAOT のトリミングで使った部品だけがバイナリに残る。
- `XylemUI.DevTools` は、道具の画面（§12.6「画面」、行 DT4）を作るので、`XylemUI.Theme.Fluent` を参照する。逆向きの参照は無い
- 名前空間はアセンブリ名と同じ `XylemUI.*` とする（`XylemUI.Core` の公開型は名前空間 `XylemUI` に置く）。
- `XylemUI.Generators`・`XylemUI.Analyzers`・`XylemUI.Analyzers.CodeFixes` は、単独のパッケージにせず、`XylemUI.Core` のパッケージの `analyzers/dotnet/cs` に入れて配る（§2.2「アナライザー」）。
- Core の型（`UiTree`・`UiNode` 等）は `internal` とし、Platform / Rendering には `InternalsVisibleTo` ではなく公開されたメッセージ / スナップショット型だけを渡す（§11.6 Invariant 9/10）。**今の形（V1d の Grill）:** V1b（`IRenderTarget`）と V1c（`IPointerPlatform`、`PointerInput`）は、Core の internal の型を `InternalsVisibleTo` で Rendering.D3D11 と Platform.Windows に見せ、`XylemUI.Desktop` も同じ形でつなぐ。K1b で `XylemUI.Primitives` にも見せた。ボタンのキーが、キーから Click を配る `WindowInput.ClickFromKey` と、押下の状態を書く `UiTree.SetPseudoState` を使うためである（オーナーの決定、PR #360）。行 B1 では、`XylemUI.Primitives` の internal を `InternalsVisibleTo` で `XylemUI.Theme.Fluent` に見せた。テーマが、SplitButton・ToggleSplitButton の 2 つの部分と SegmentedButton の区画のノードを受ける internal の多重定義を呼び、部分ごとの見た目を書くためである（行 B1 の 5 本目の問い 4、オーナーが決定、2026-12-05）。部分を渡す公開の口は、Core→Primitives と同じく行 C0 で決める（採らなかった案は `docs/design-decisions.md`「ボタン（行 B1）」）。公開の境界は、行 C0（Core の抽出）で決め、そこでこの形をやめる。行 PL1 の契約（`IPlatformApp`・`IPlatformWindow`・`IPlatformSettings`、§6.0）も同じ形で、internal のまま見せる（Grill の 5 巡目でオーナーが決定、Issue #872）。
- アプリがどの Platform 実装を取り込むかは、RID（`win-x64` / `osx-arm64` / `linux-x64` 等）に応じて参照を切り替える方式とする。ビルド時に選ぶ仕組みは行 PL1 で入れ（§6.0「ホストの選び方」）、具体的なパッケージ構成は C0 相当の抽出時に決める。

### 2.10 フレーム実行サイクル

```mermaid
sequenceDiagram
    participant OS as OSイベント
    participant Win as ウィンドウ管理層
    participant Input as 入力ディスパッチ
    participant Sig as Signal/Scope
    participant Inv as Invalidation
    participant Mat as Materialization
    participant Layout as レイアウトパス
    participant Paint as ペイントパス(DisplayList)
    participant Glyph as グリフをそろえる段
    participant Dmg as Damageアキュムレータ
    participant GPU as GPUバックエンド

    OS->>Win: マウスクリック等
    Win->>Input: イベント配送
    Input->>Input: 直近完成のHitTestListを参照（§7）
    Input->>Sig: OnClickハンドラ実行(capture→bubble)
    Sig->>Inv: Signal更新 → SelfDirty/SubtreeDirty伝播（Layout boundaryで吸収判定）
    Inv->>Mat: 可視範囲のノードのみ再materialize（§3.4）
    Mat->>Layout: LayoutRoots を深度順に処理し、各根で LayoutPass（§2.4.1）
    Layout->>Sig: layout が出す値（スクロールの範囲、ノードの大きさ）を 1 つの batch で書く。Effect が木を変えたら、同じフレームで Materialization と layout を繰り返す（上限 10。§3.4.1「layout が出す値を Signal に書く時」、行 B5）
    Layout->>Layout: a11y の木があれば、印の付いた節だけを直し UIA のイベントを出す（§4.4.1、P02g）
    Layout->>Paint: rect更新 → DisplayList と HitTestList を同時再構築
    Paint->>Glyph: アトラスに無いグリフをワーカーで並べて描き、空けた場所を埋める（§5.0.3「初めて出るグリフ」）
    Glyph->>Dmg: 変更されたコマンドのold/new rectをunion
    Dmg->>GPU: dirtyが存在する場合のみ、DisplayList全体を線形に再構築しGPUへ発行（§5.0.1、部分パッチはしない）
    GPU->>Win: SwapChain Present（バッファ全体。部分 Present は行 R7 で決める、§5.0.1）
```

変更のなかったノードはdirty subtreeフラグが立たないため、Layout/Materialization双方でスキップされる（§2.4）。DamageアキュムレータはGPU側の描画範囲を絞る用途ではなく、「そもそもこのフレームで再描画が必要か（フレームスキップ判定）」の用途に限定する。dirtyが存在する場合、DisplayList・頂点バッファは差分パッチではなく毎フレーム全体を線形に再構築する。入力のヒットテストは常に直近完成の `HitTestList` を使う。スクロール等で Transform だけが変わったフレームでも、次のポインタイベントより前に DisplayList と HitTestList を再構築する（§3.4.1、§7）。

**V1 の分け方（V1 の Grill でオーナーが決定、Issue #280）:** 行 V1 を次の 4 つに分け、この順に入れる。その前に、改行の行 T1 を入れる（文字の葉が最初から折り返し、§3.2 の 2 段のキャッシュの形で作れるため）。各行は、Grill → 設計の PR → 実装の順で進める。

- **V1a 文字の葉:** `TextShaper` と T1 の改行を使う計測関数、`ShapedTextCache` と `LineBreakCache`（§3.2）、文字の行の高さ、10,101 個の文字の葉のリサイズ（§11.3）、計測関数の例外の報告。設計は §3.2「文字の葉」と §2.4.1「layout 中の例外」（V1a の Grill、Issue #296）
- **V1b 描画の段とフレームの駆動:** ノードの描く関数、木を絶対座標でたどって `DrawingContext` を作る順と段、`PaintUpdates`、`Hidden` の部分木を飛ばすこと、effect → レイアウト → 描画 → Render のフレームの予約、変わらないフレームは Present しないこと。設計は §5.0「描画の段とフレームの駆動」（V1b の Grill、Issue #308）
- **V1c 入力:** Win32 のマウスとポインタのイベントの型、ヒットテストと capture・bubble、ホバーと押下の擬似状態、遮る印、ハンドラに渡す座標を倍率で割ること、カーソル、ノードの不透明度と変換。設計は §7「ポインタの入力」と §5.0「描画の段とフレームの駆動」の「不透明度・変換・擬似状態」（V1c の Grill、Issue #318）
- **V1d 部品の API とサンプル:** `Element`、`Column`・`Text`・`Button`、`TextBuilder` の未決の 2 点、`Scope.Run` の包み方と Scope の型名の見せ方、ノードを外す操作、クリックで数が増えるサンプル。設計は §2.13「部品の API」（V1d の Grill、Issue #335）。受け入れは、§10.5 の MoonBit 版の V1 と同じ到達点（ボタンの中心の画素、クリックで数が増えること、変わらないフレームで Present しないこと）を、同じ判定基準（各段階 4 問 Yes）で確かめる

**V1（MoonBit 版で到達。C# 版で再到達させる）:** Column / Text / Button でこの経路が native で通った。入力は直近 `HitTestList` を末尾から走査し、木は登らない。Button クリックは Signal を `Batch` し Text が変わる。clean フレームは Present しない。C# 版の再現手順（`dotnet test` / `dotnet run` のプロジェクト）は移植時に定義する。

### 2.11 イベントループ / Vsync待機モデル

Win32の`GetMessage`やAppKitの`nextEventMatchingMask`はブロッキングする。ブロッキング中にアニメーション（Tween等）が走っていた場合UIが停止し、逆に`PeekMessage`やポーリングを回すとアイドル時でもCPUを消費し続ける。

**採用: Event Loop Waiterとして以下の規約を設ける。**

- **アニメーション実行中（ウィンドウのアニメーションの一覧が空でない、§2.14「フレームの時計」）、またはディスパッチ待ちの非同期イベントがある場合**: Vsync同期で次フレームまで待機する。待機中もOSメッセージは割り込めること。隠した窓と最小化した窓は例外で、アニメーションの一覧が空でなくてもフレームを回さない（下の「隠した窓と最小化した窓のフレーム」）。Windowsは UI スレッドで `DwmFlush` のような同期ブロックをしない。`IDXGISwapChain2::GetFrameLatencyWaitableObject` のハンドルとメッセージキューを `MsgWaitForMultipleObjectsEx` で多重待機し、メッセージ到着か GPU フレーム準備完了の早い方で起こす。macOSは `CADisplayLink`（下記）。Linuxはwgpu-nativeのSurface present待機に準ずる。
- **完全アイドル時**: OSイベントキューのブロッキング待機（`GetMessage`/`[NSApp run]`/SDL3のイベント待機API）へ移行する。
- **外部スレッドからの起床**: .NET の ThreadPool・非同期I/O完了・ワーカースレッドからUIスレッドを起こすため、OS固有の起床機構をプラットフォーム層（§6）の必須要件として定義する（契約は `IPlatformApp.Wake`、§6.0）。UI スレッドの `SynchronizationContext`（§2.12）の `Post` もこの起床機構を使う。

| プラットフォーム | 起床機構                                                |
| ---------------- | ------------------------------------------------------- |
| Windows          | メッセージ専用ウィンドウ（`HWND_MESSAGE`）への `PostMessage(WM_NULL)`。スレッドメッセージ（`PostThreadMessage`）はモーダルループ中に捨てられるので使わない |
| macOS            | `CFRunLoopWakeUp`                                       |
| Linux            | `eventfd`（SDL3のイベントキューへの投入と組み合わせる） |

**FrameScheduler抽象化**: 「Vsync待機」という表現は、実際にはdisplay refresh・compositor・swapchain・present mode・frame callbackが絡む非単一の概念であり、そのまま「frame clock」として扱うのは不正確である。プラットフォーム非依存の`IFrameScheduler`インターフェースとして抽象化し、各OSの実際の機構へのマッピングは実装詳細として隠蔽する。

```csharp
public interface IFrameScheduler
{
    void RequestFrame(Action callback);  // 次の描画タイミングでcallbackを1回呼ぶ
    void CancelFrame();
    void FramePresented() { }            // 今のコールバックの中で Present した（I1c、下の「Present しないフレーム」）。既定は何もしない: Present を数えない時計（タイマー、テストの物）の実装は書かなくてよい（PR #410 のレビュー）
}
```

保留できるコールバックは1つだけで、フレームの前に `RequestFrame` を再度呼ぶと置き換わる。コールバックは1回だけ走り、次のフレームが要るならその中で `RequestFrame` を呼ぶ。要求ごとに確保しないよう、デリゲートは一度だけ作って渡す。コールバックの例外は `ErrorReporting` に出どころ `Window` で渡し、ループは続ける（§2.11.1、§2.2.2「未処理の例外の行き先」）。フレームクロックは、要求がある間だけ動かす（アイドルの UI スレッドを起こす原因を作らない）。

**スケジューラの単位（行 PL1、Grill の 5 巡目でオーナーが決定、Issue #872）:** 契約はウィンドウごと（`IPlatformWindow.FrameScheduler`、§6.0）で、Windows の実装も窓ごとの `Win32FrameScheduler` である（行 MW1。その前はループごとに 1 つだった）。ループは、それらを `Win32FrameClocks` に集めて 1 回で待つ。macOS と Wayland の時計は窓（ビュー）にあるので、窓ごとの契約にそのまま載る。Windows の時計（下の S7 のスワップチェーンの待機オブジェクト）は、ホストがレンダラを作った所で渡し、窓の核と `XylemUI.Desktop` は見ない。1 つのループが窓ごとの時計を待つ形は §6.0.1「フレームの段」に書く（行 MW1。時計は窓ごとで、PR #921 でオーナーが決定）。

**フレームの時刻（I1b の Grill でオーナーが決定、Issue #392）:** ウィンドウのフレームは、コールバックの始めに `TimeProvider`（§12.2）から時刻を 1 回読み、そのフレームの時刻として持つ。そのフレームの中で時間で動くもの（I1b のタッチの慣性、§7「タッチとペン」）は、この時刻で位置を決める。同じフレームの中では、どれも同じ時刻を見る。今は Core の内部の値で、公開しない。アニメーションの API（行 D7）は、この時刻を使う
  - Flutter の Ticker は、フレームの時刻（`SchedulerBinding.currentFrameTimeStamp`）から始めの時刻を引いた経過時間で進む（`scheduler/ticker.dart` 205・272〜278 行目）
  - GPUI の慣性は、次のフレームで `Instant::now()` を読んで進む（`gpui/src/window.rs` 5919〜5927 行目、`gpui/src/gestures.rs` 968〜978 行目）
  - Avalonia の慣性は、ディスパッチャに投げた処理の中で `Stopwatch` を読んで進む（`Input/GestureRecognizers/ScrollGestureRecognizer.cs` 284〜311 行目）

| プラットフォーム       | マッピング先                                                                                                                                             |
| ---------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Windows                | DXGI待機可能スワップチェーンのフレームレイテンシオブジェクトを `MsgWaitForMultipleObjectsEx` でメッセージと多重待機。`DwmFlush` はフレームの時計に使わない（同期のリサイズの後だけ呼ぶ、§2.11.1「画面に出る時期」） |
| macOS                  | `CADisplayLink`（メインスレッドRunLoop上で安全、下記参照）                                                                                               |
| Wayland                | `wl_surface`のframe callback                                                                                                                             |
| X11/wgpu-native(Linux) | wgpuのSurface present待機に準ずる                                                                                                                        |

**S3（C# 版で検証済み、Issue #10）:** `MsgWaitForMultipleObjectsEx` でメッセージと waitable `HANDLE` を多重待機し、フレームのコールバックと投函されたメッセージの両方が進んだ。フレームの要求がないときはハンドルなしで待ち、300 ms のアイドル中にループの反復は1回（ポーリングなし）、UI スレッドの CPU 時間は計測の分解能（スケジューラのティック、約 15.6 ms）未満だった。他スレッドからの起床は 0.36〜0.39 ms で UI スレッドを起こした。定常状態のフレームでループとスケジューラは確保しない。S3 では DXGI の `GetFrameLatencyWaitableObject` の代わりに高分解能の waitable timer（60 Hz）を待機ハンドルにした。待ち方は同じで、S7 で差し替える。UI スレッドで `DwmFlush` をフレームの時計には使わない。同期のリサイズの経路だけは、Present の後に 1 回呼ぶ（§2.11.1「画面に出る時期」、行 RS1）。

**S7（C# 版で検証済み、Issue #34）:** スワップチェーン（flip モデル、`FRAME_LATENCY_WAITABLE_OBJECT`、最大レイテンシ 1）の待機オブジェクトを `Win32MessageLoop.SetFrameClock` でフレームクロックにすると、ループはフレームを要求している間だけそれをメッセージと多重待機し、フレームの間隔はディスプレイの更新（60 Hz で中央値 16.66 ms）に揃った。要求していない間は待たないので、Present もしない。スワップチェーンができる前（と、スワップチェーンを持たないウィンドウ）は、S3 の waitable timer が残る。

**Present しないフレーム（S7 のレビューで決定、I1c の Grill で改めた、Issue #400）:** 待機オブジェクトはセマフォのように数える。待つと 1 つ減り、Present で 1 つ戻る。フレームのコールバックが Present せずに戻ると（何も変わっていない、窓を隠しているか最小化している（下の「隠した窓と最小化した窓のフレーム」）、エラー）、待機オブジェクトは鳴らないままになる。そこで、`WindowFrames` は Present したら、同じコールバックの中で `IFrameScheduler.FramePresented` を呼ぶ。Windows のスケジューラは、最後のコールバックが Present したかを状態として持つ。Present しなかったら、次のフレームがいつ、どこから頼まれても（そのコールバックの中でも、後のマウスのホバーの変化や Effect が付けた印からでも）、待機オブジェクトの代わりに S3 の高分解能の waitable timer（16 ms）を待つ。待機オブジェクトは、Present しなかったコールバックの後は、次のフレームがいつ頼まれても鳴らないためである。Present したコールバックで、待機オブジェクトに戻す。待機オブジェクトを待つときの 50 ms（60 Hz の 3 フレーム）のタイムアウトは残し、Present したのに鳴らない場合もループを止めない。普段の間隔（16.7 ms）は変わらない
  - I1c で改めた理由: 指をタッチパッドに置いて止めている間は描くものがなく Present しないが、DirectManipulation の `Update` は 1 フレームごとに要る（§7「タッチとペン」の I1c）。50 ms のタイムアウトのままでは、指が動き出した最初の量が最大 50 ms 遅れる。Flutter は 14 ms のタイマーで、GPUI と Chromium は vsync ごとに `Update` を呼ぶ
  - S7 は、Present したかをレンダラから Platform に知らせる形を、「レンダラと Platform の間に新しい連絡が要る」として却下した。それは作りの手間で、遅れの元を残す理由にならないので、採り直した
  - 知らせは Core（`WindowFrames`）から出す。`IRenderTarget.Present` は、行 R2 の PR #1979 から状態（`PresentResult` の `Shown`・`Occluded`・`Lost`）を返し、隠れていて出さなかった Present（`DXGI_STATUS_OCCLUDED`）を出したと数えない。それまでは何も返さず、隠れた Present も出したと数えていた（D3 の Grill、Issue #441。下の「GPU を待つ間も UI スレッドを止めない」）
  - 却下した案は、「割り当てたフレームは必ず Present する」と契約に書くだけにする（守らないと黙って描画が止まる）、DirectManipulation の接触の間だけタイマーに切り替える（ほかの、頼んだのに描かなかったフレームに、同じ遅れが残る）、別のスレッドで vblank を待って UI スレッドに知らせる（`IDXGIOutput::WaitForVBlank`。スレッドが 1 つ増え、描かないフレームを表示に揃えても得るものが無い）

**待たずに出した Present（R3 で測定、R3 の Grill でオーナーが決定、Issue #675）:** 待機オブジェクトを待たずに Present するフレームがある。同期のリサイズの経路（§2.11.1）の `RunFrame` と、50 ms のタイムアウトで回したフレームである。上の数え方では、待たずに Present すると合図が 1 つ余る。次に待機オブジェクトを待つと、余った合図ですぐに戻るので、そのフレームは前のフレームがまだ表示を待っている間に Present され、以後のフレームはずっと 1 つ先に Present される。表示までが 1 リフレッシュ長いままになる。E2E の `frames --tree` は、作るときの同期のリサイズの経路で 1 回待たずに Present していて、Present から表示まで 32.6〜32.7 ms だった。測り始める前に 1 回余計に待つと 16.0〜16.1 ms になり、直に Present する `frames`（16.5 ms）と並んだ（2 回ずつ、`docs/benchmarks/r3-latency.md`）。実際のアプリも、最初の表示とリサイズで同じ経路を通る。

- Windows のスケジューラは、Present した数（`FramePresented`）から、待機オブジェクトを待って鳴った数を引いた余りを数える。待機オブジェクトが鳴ったとき、余りが 0 以上になるなら（待たずに出した Present の分の合図なら）、フレームを回さずに待ち直す。その表示の時には、待たずに出した Present のフレームが表示を待っているので、画面からフレームが抜けることはない
  - 直しの PR（Issue #679）で改めた: 設計の PR では「待つ前に、余りの数だけタイムアウト 0 で待ち、鳴っていなければ余りを 0 に戻す」とした。余った合図は、待たずに出したフレームが表示を終えた時（次の vblank）に来るので、それより前に待つと鳴っておらず、余りを捨ててずれが残る。設計の PR の実験では、余計に待ったのがリサイズの Present のずっと後だったので効いた
- 待機オブジェクトが溜める合図には上限がある。測る機械では、待たずに 40 回以上 Present しても、溜まった合図は 40 だった（PR #680 のレビューの確かめ）。リサイズのドラッグは `WM_SIZE` ごとに待たずに Present するので、0.7 秒を超えるドラッグでは、数えた余りが溜まった合図より多くなる。そのまま待ち直すと、溜まった合図を使い切った後は、本物の合図まで待ち直してフレームが出ず、50 ms のタイムアウトで回したフレームの Present をまた余りに数えて、その合図も待ち直す。`frames --tree --resizes 100`（同期のリサイズの経路で 100 回 Present してから測る）では、600 フレームすべてがタイムアウトで回り、フレームの間隔が 62.8 ms（約 16 fps）のまま戻らなかった。そこで、合図を待ち直した直後の待ちがタイムアウトしたら、数えた余りが溜まった合図より多かったとして余りを 0 に戻し、そのタイムアウトで回したフレームの Present は余りに数えない（出ているのはそのフレームだけで、その合図はそのフレームの本物の合図である）。同じ場面で、10 回ともタイムアウトは 1 回だけで、表示までは中央値 16.1 ms、フレームの間隔は 1 リフレッシュに戻った（`docs/benchmarks/r3-latency.md`）
  - この守りの副作用（PR #680 の再レビュー）: 余りが正しいのに、待ち直した直後の 50 ms に表示の側の止まりが重なると、守りは数え過ぎと読んで余りを 0 に戻し、そのタイムアウトのフレームの Present も数えない。すると、飛んでいる 2 つのフレームの合図が後から来るのに余りが 0 なので、以後のフレームは 1 つ先に Present され、表示まで 1 リフレッシュ長い形に戻る。次に守りか待たずに出す Present が数え直すまで続く。起きたかは、報告の `signals_owed` と `frame_clock_timeouts` で見分けられる。止まりの回で待ち直しの数がタイムアウトの数より少ないなら、この形が起きている。#680 の測定の止まりの回は、どれも待ち直しがタイムアウトの数と同じか 1 多かった
- **同期のリサイズの `DwmFlush` の後（行 RS1。決定（Issue #1104 の問 7）、2026-12-06、[Issue #1104 のコメント 7458982619](https://github.com/YUKIKEDA/XylemUI/issues/1104#issuecomment-7458982619)）:** §2.11.1 の 6 で `DwmFlush` が戻った後、ホストはスケジューラに、余りが 0 より大きい間、待機オブジェクトをタイムアウト 0 で待たせ、鳴った数だけ余りを減らさせる（待ち直した数 `SignalsOwed` にも数える）。鳴らなければそこで止め、残った余りは今の数え方（次の待ちで待ち直す）に任せる。余りより多くは取らないので、後のフレームの合図は取らない。`DwmFlush` は Present した絵が合成された後に戻るので、その Present の合図はもう来ている。下の「Present した直後に、すぐ取れる合図をすべて取る形」は合図が来る前に取ろうとして何も取れなかったが、こちらは合成の後に取る
  - 理由: `DwmFlush` で同期の Present がドラッグの間に表示されるようになり、合図はドラッグの間に来て、上限の 40 で頭打ちになる。ドラッグが終わった時の余りは Present の数（100 回のリサイズなら 100）なので、待ち直しは 40〜41 回で合図を使い切り、次の待ちが 50 ms でタイムアウトして、上の守りが余りを 0 に戻す。行 RS1 の実装の PR の 1 回目の測定で、`wm-size 600 --resizes 100` の 3 回とも、リサイズの後にタイムアウトで回したフレームが 1 回あった（`DwmFlush` の前は 0 回。`docs/benchmarks/rs1-resize.md`）。40 回より多い同期の Present が続いたドラッグの後に、1 フレームが 50 ms 遅れる
  - 確かめ方: 実装の PR（#1113）は、`wm-size 600 --resizes 100` を `DwmFlush` だけの版と交互に 3 回ずつ測った（`docs/benchmarks/rs1-resize.md` の 4 回目）。タイムアウトで回したフレーム（`frame_clock_timeouts`）は、3 回のうち 2 回で 0 だった（`DwmFlush` だけの版は 1・1）。残る 1 回は、取りこぼしが 142 回の重い回と重なった（同じ 3 回目に流した `DwmFlush` だけの版も取りこぼしが 131 回で、タイムアウトはふだんより 1 回多い 2 回だった）。その回も、余りで待ち直した数は 102 だった（ほかの 2 回は 101、`DwmFlush` だけの版は 41）。待ち直しが 40〜41 回で尽きる上の「理由」の形ではない。リサイズの後の Present から表示までは、同じ回の `DwmFlush` だけの版と変わらなかった。単体のテストは、余りより多くは取らないこと、鳴っていなければ余りを残すこと、`DwmFlush` の後に取ること（`DwmFlush` の代わりが合図を 1 つ鳴らし、それを取ったこと）を確かめる
  - 退けた形: 直さずに 1 フレームの遅れを書いておく形と、余りの上限を 40 にする形（40 は文書に無く、この機械で測った値である）
- 試して退けた形（直しの PR、Issue #679）: 待機オブジェクトが鳴ったとき、フレーム統計（最後に Present した番号と最後に表示された番号の差）で表示を待つ Present があれば待ち直す形は、鳴った時点で統計が直前の表示をまだ数えていないことがあり、普段の状態でも 1 と読めて、1 回の実行の全体で「待ち直し → 50 ms のタイムアウト」を繰り返した。Present した直後に、すぐ取れる合図をすべて取る形は、余った合図がまだ来ていないので何も取らず（木の経路は 32.7 ms のまま）、リサイズの後は後のフレームの合図まで取って 49.4 ms（3 リフレッシュ）になった
- タイマーを待ったフレーム（上の「Present しないフレーム」の後）は、前に待って減らした分を Present で戻すので、余りにならない。数え方は、待った数と Present した数の差だけで決まる
- 同期のリサイズの経路は、今までどおりすぐに Present する
- 却下した案は、待たずに出す Present の前にも必ず待機オブジェクトを待つ（同期のリサイズの描画が最大 1 リフレッシュ遅れる）、待機オブジェクトをやめて GPUI のように `Present(0, 0)` で出す（GPUI 0.2.2 は `src/platform/windows/directx_renderer.rs` 204〜205 行目で `Present(0, 0)` を呼び、待機オブジェクトを使わない。MPO で 1 リフレッシュという今の結果を捨て、フレームの時計を作り直すことになる）
- 回の途中から表示まで 1 リフレッシュ長いままになる件（R3 の (4)。`external` の XylemUI のアプリで 14 回のうち 1 回、入力から表示までのアニメーション中で 6 回のうち 1 回）は、タイムアウトで回したフレームの Present で説明できるかもしれない。直しの PR で、タイムアウトで回したフレームの数と待たずに出した Present の数を報告に足して確かめる
  - 直しの PR で確かめたこと（Issue #679）: `frames` と `frames --tree` の 46 回のうち 4 回で、フレームの間隔が 340〜506 ms 空き、タイムアウトで回したフレームが 1〜10 回あった。どの回も、待ち直した数がタイムアウトの数と同じか 1 多く（木の場面は作るときの 1 回が足される）、表示までの中央値は 16.0〜16.5 ms に戻った。直す前なら、その回は以後ずっと 1 リフレッシュ以上長かったはずである。止まりそのものの理由は分かっていない（main のビルドでは 40 回で 0 回、直したビルドでも交互に流した 20 回では 0 回）

**遅く描き始めるフレーム（R3 の Grill でオーナーが決定、スパイク #687、Issue #690）:** 待機オブジェクトは、前のフレームが表示された直後（測る機械では vblank から 0.1 ms 以内）に鳴る。鳴ってすぐ描くと、Present から次の vblank まで約 1 リフレッシュ待つ。その間に来たキーは、さらに次のフレームまで描かれない。アニメーション中のキーから表示までが 26.3〜27.1 ms になっていたのは、このためである（§11.3「Input-to-photon の目標」）。そこで Windows のスケジューラは、待機オブジェクトが鳴った後、次のリフレッシュより余裕の分だけ前まで待ってから、フレームのコールバックを呼ぶ。待つ間もメッセージを処理するので、待つ間に来たキーはそのフレームに入る。

- **次のリフレッシュの時刻:** スワップチェーンのフレーム統計（`IDXGISwapChain::GetFrameStatistics` の `SyncQPCTime` と `SyncRefreshCount`）から求める。最後に表示されたリフレッシュの時刻に、周期の整数倍を足して、今から描いて間に合う最初のものを次のリフレッシュとする。描く時間は、余裕を決める時と同じ 90 パーセンタイルで、0.5 ms より短くしない（作り手の選択。合図が早く来る 0.3 ms より長くする）。合図は、予想したリフレッシュの 0.1〜0.3 ms 前に来ることがある。今より後の最初のものとしていた時は、間に合わないそのリフレッシュを狙い、遅く描き始める時刻が過ぎたと見て、すぐに描いていた。内蔵 GPU（i7-1065G7）では、余裕を 8〜10 ms にした試しで、フレームの約 2 割がこれに当たり、描き始めの間隔が揺れた（Issue #2088）。周期は、30 回以上離れた 2 つのリフレッシュの時刻の差を、番号の差で割って求める。求めるまでは、ウィンドウのモニタのリフレッシュレートから決める
  - 番号は戻ることがある。測る機械では、描き始めた直後に読んだ番号（54,694,592）が、MPO に移った後の番号（54,609,187 前後）より大きかった。番号が戻ったときと、求めた周期が 4〜50 ms の外のときは、基準を取り直す。これを入れる前のスパイクでは周期を一度も求められず、既定の 60 Hz のまま動いていた。入れた後は、1 回の起動で基準を 2 回取り、周期は 16.6662 ms と求まった（#687 の Result）
  - DWM の `DwmGetCompositionTimingInfo` は使わない。主ディスプレイの時刻を返すので、測る機械では 59 Hz の仮想モニタの時刻になり、60 Hz のパネルの上のウィンドウとは合わなかった。スパイクで使うと、取りこぼしが 590 フレームで 87〜276 回に増えた
  - 鳴った時刻から 1 周期を数える形も退けた。鳴る時刻のずれが描き始めに乗り、余裕 4 ms でも取りこぼしが 590 フレームで 0〜16 回（最大 2.7 %）出た
- **余裕:** PC の描く速さに合わせる。その窓の直近 60 フレームの描く時間の 90 パーセンタイルに 3 ms を足した値で、4 ms より短くしない（2027-01-02 にオーナーが決定、[Issue #2348 のコメント 8297127302](https://github.com/YUKIKEDA/XylemUI/issues/2348#issuecomment-8297127302)。Issue #698 の決定を改めた。前の決定とその理由は `docs/design-decisions.md`「遅く描き始める余裕（Issue #2348）」）
  - 描く時間: コールバックの始まりから、そのフレームの GPU の仕事が終わるまで（下の「描く時間の読み方」）
  - 理由: 4 ms は、RTX 3060 Ti の PC（CPU 0.2 ms、GPU 0.1 ms）で決めた値だった。内蔵 GPU のノート PC（i7-1065G7、描く時間は約 3 ms）では足りず、`frames 600 --tree` で、不透明の窓が 13〜20 回、Mica の窓が 2〜7 回リフレッシュを抜かした。最近の時間 + 3 ms の試しでは、どちらも 0〜2 回になり、描き始めから表示までの中央値は 16.3 → 5.5 ms（不透明）、32.8 → 22.3 ms（Mica）に縮んだ（`docs/benchmarks/r3-late-start-margin.md`）
  - 速い PC での費用: RTX 3060 Ti の PC では余裕が 4.8〜5.0 ms になり、4 ms の固定より、描き始めから表示までの中央値が 0.6〜0.8 ms、キーから表示までの中央値が 0.2〜0.6 ms ほど延びた（キーの方は 2 回ずつの粗い値）。中央値で 1 ms より長くならなければよい（2027-01-02 にオーナーが決定、[Issue #2348 のコメント 8300642780](https://github.com/YUKIKEDA/XylemUI/issues/2348#issuecomment-8300642780)）
  - 足す分: DWM とドライバの分と、フレームごとの揺れの分。同じ PC で 2 ms では 1〜6 回抜け、4 ms では 3 ms より 1 ms 遅く、抜けは減らなかった
  - 4 ms より短くしない理由: 描く時間が 0.3 ms の PC でも、2 ms では入力から表示の p95 が 43.1 ms に悪化した。6 ms では中央値が 15.8 ms で、4 ms（14.4 ms）より長かった（#687 の Result）
  - 窓ごとに持つ。スワップチェーンを作り直した時は、初めから数え直す
  - 費用: 時間を 1 つ足すごとに、並べ替えた 60 個の中で多くても 60 個の数を動かす。メモリの確保は 0
  - 数が 10 個以下の間は、一番長い時間を使う。窓を開いた時の 1 枚目が長ければ、その後の約 10 フレームはすぐに描く（作り手の選択）
- **待ち方:** 高分解能の waitable timer（S3 と同じ種類）に待つ時間を入れ、待機オブジェクトの代わりにそれを `MsgWaitForMultipleObjectsEx` で待つ。待つ時間が 0.5 ms 以下なら待たずに描く。タイマーが鳴ったら、待機オブジェクトを待たずにフレームを回す（合図はもう受け取っている）。「待たずに出した Present」の数え方は変えない。待つ間に、コールバックの外で Present があったら（`WM_SIZE` の同期のリサイズの経路、OS のループの中のウィンドウのタイマー）、待ちをやめる。受け取った合図はその Present が使い、保留のフレームは待機オブジェクトを待ち直す（PR #695 のレビュー）
- **待たない場合:** 次のどれかに当たるフレームは、鳴ったらすぐに描く
  - 前のフレームの描く時間が、余裕より長かった。場面が急に重くなった時、余裕が追いつくまでの数フレームを続けて抜かさないためである（作り手の選択）
  - 余裕が 12 ms を超えるか、モニタの周期以上になった。待てる時間がほとんど残らない（作り手の選択。試しの形で測った上限）
  - 描く時間は、コールバックの始まりから、そのフレームの GPU の仕事が終わるまでで測る（行 R2 で決め直した）。GPU が重いと、描き始めを余裕の分だけ遅らせたフレームは、GPU の仕事がリフレッシュの後に終わり、間に合わない。たとえば 60 Hz で GPU の仕事が 10 ms のフレームは、次の合図の前に終わっていても、コールバックだけを測れば 0.5 ms で、遅く描き始めて取りこぼす。行 R2 より前は、測るのは `Present` を含むコールバック全体の時間だった。GPU が重いと UI スレッドが `Present` の中で止まり（下の「GPU が重いときの Present」、S8b では 66.6 ms）、コールバックが長くなったので、それで足りていた。行 R2 からは `Present` の中で止まらないので、GPU の時間を別に読む
    - 描く時間の読み方: スケジューラが `RunFrame` の前後で `Stopwatch` を読む。コールバックの中でその場で Present したフレームは、コールバックの終わりに、窓の完了のイベント（下の「完了の印」）を待たずに読む。もう鳴っていれば、そのフレームの時間はコールバックの時間である。軽い GPU（#687 の場面は GPU 0.1 ms）では、ほとんどのフレームがここで終わる。鳴っていない時だけ、スレッドプールの待ち（`SetThreadpoolWait`）をイベントにかけ、鳴った時の `QueryPerformanceCounter` を、フレームの番号と一緒に 1 回の interlocked の書き込みで残す。次の合図の時に、番号の合う値を読む。まだ値が無ければ（GPU がまだ終わっていない）、今までにかかった時間とする
    - 待ちをかけないのは、遅く描き始めることが後に続かない時である。遅く描き始めるのが切ってある、フレーム統計を読む口が無い（スワップチェーンの前）、次のフレームが頼まれていない、静止の画面のキー（コールバックの外で頼まれた）、コールバックだけで 12 ms を超えた、のどれかに当たる時
    - 費用（手元の console、20,000 回）: イベントの状態を読むのは 1 回約 0.26 µs である。スレッドプールの待ちは、イベントが鳴ってから呼ばれるまでが中央値 5.2 µs、p99 12.7 µs で、CPU は 1 回 9.4 µs だった（待たない形は 0.8 µs）。差には、確かめるために待った側のスレッドが起きる分も入っているので、待ちをかけたフレームの費用は 4〜9 µs と見る。軽い場面で待ちをかけたフレームの数は、`frames` の `gpu_end_checks` と `gpu_end_watches` で数える
    - 片付け: 窓を閉じる時は、レンダラーがイベントを閉じる前に、スケジューラが待ちを外し（`SetThreadpoolWait` に null）、走っている呼び出しの終わりを待ち（`WaitForThreadpoolWaitCallbacks`）、待ちを閉じる。デバイスを失った時と、スワップチェーンを差し替えた時（`SetFrameClock`）も、待ちを外す。呼び出しは値を書くだけで何も待たないので、UI スレッドから終わりを待っても止まらない。スレッドプールのスレッドで最初に呼ばれた時に、ランタイムがそのスレッドの `Thread` を 1 回だけ作る。ほかには何も確保しない
    - 選ばなかった読み方は `docs/design-decisions.md`「描く時間の GPU の終わりの読み方（行 R2）」にある
  - 待機オブジェクトがタイムアウトした（50 ms）、タイマーを待った（「Present しないフレーム」の後）、同期のリサイズの経路のフレーム
  - フレーム統計を読めない（スワップチェーンができる前、`GetFrameStatistics` が失敗した、時刻が 0）
  - フレームが 1 つも保留されておらず、コールバックの外で頼まれた（静止の画面のキー。下の「静止の画面」、Issue #694）
  - 最後に表示されたリフレッシュから今までが 1 秒（60 Hz で 60 周期）を超えている。次のリフレッシュは、最後に表示されたリフレッシュに周期の整数倍を足して求めるので、周期の誤差は、その間の周期の数だけ積もる。求めた周期 16.6662 ms が実際と 0.0005 ms 違うなら、10 秒で 0.3 ms、1 分で 1.8 ms、10 分で 18 ms ずれ、描き始めが vblank の直前や直後になる。静止の画面では、最後の Present から次のキーまで何分も空くことがある。すぐ描けば、表示される vblank は今の形と同じなので、損はない。ただし、待たずに描いたフレームの次のフレームには、統計がその表示を数えるまで、この判定も、上の前のフレームの長さの判定と統計を読めない判定も当てない（下の「待たずに描いたフレームの次のフレーム」、行 R9）。モニタのリフレッシュレートが変わったとき（別のモニタへ移した、省電力で 60 Hz から 30 Hz にした）も、この古さの判定と、周期が 4〜50 ms の外なら基準を取り直す判定で拾う（PR #691 のレビュー）
- **待たずに描いたフレームの次のフレーム（行 R9、Issue #1109）:** 待たずに描いたフレームがまだ表示されていない間に、次のフレームを同じリフレッシュに Present しない。行 B1 の PR #1100 で、`samples/Buttons` の HoldButton を静止の画面で押すと、押した直後に 1 回だけ 33 ms の表示の間隔が出た（押した後の Present の間隔は 0.3・2.2・35.6 ms と 0.7・7.7・40.8 ms）
  - 決定（PR #1100 の問 8、[Issue #996 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/996#issuecomment-7457042698)）: 静止の画面のキーのフレームは、今までどおり待たずに描く（下の「静止の画面」）。そのフレームがまだ表示されていない間は、上の 1 秒の判定を当てず、次のフレームはリフレッシュに合わせて遅く描き始める。1 回のリフレッシュに Present を 2 つ入れない。キーの後にアニメーションが続くと分かっているときにキーのフレームも待たせる案は、退けた（`docs/design-decisions.md`）
  - 原因を確かめた測定（設計の PR）: E2E の `app --tree --static` の試しのビルドで、窓に `WM_KEYDOWN` を投げてキーのフレームを頼み、そのコールバックの中で 30 フレームのアニメーションを頼んだ。キーの前の静止は 0.5 秒と 1.5 秒を交互にした。スケジューラが遅く描き始めるかを決めた理由（待ったか、どの「待たない場合」に当たったか）を毎フレーム書き出し、PresentMon で Present と表示の時刻を取った。窓は最前面で、ほかの窓に覆われていない。起動してから十数秒は DWM が合成し（`Composed: Flip`）、その後 MPO（`Hardware Composed: Independent Flip`）に上がった
    - 33 ms の表示の間隔が出たのは、合成の間だけだった。合成で出たキー 42 回のうち 9 回で、アニメーションの 1 枚目の表示がキーのフレームの表示の 33.3 ms 後になった。静止が 0.5 秒の回は 14 回中 4 回、1.5 秒の回は 28 回中 5 回で、静止の長さによらない。MPO で出たキーは、静止の長さによらず 48 回中 0 回だった。ほかに MPO で 56 回押した 1 回の測定では 8 回崩れたが、その回はアニメーションの途中のフレームも 1,580 回中 159 回崩れ、遅く描き始める待ちのタイマーが最大 18.6 ms 遅れて起きていた。機械がほかの仕事をしていた回として、数に入れていない
    - 合成の間は、スワップチェーンのフレーム統計がほとんど進まない。最後に表示されたリフレッシュの番号は数リフレッシュに 1 度しか変わらず、`PresentCount` は最後の Present より 2〜10 回遅れる。静止の間は変わらない。起動直後の短い回では、キーの時点で最後に表示されたリフレッシュが 5〜8 秒前のままだった。このため、アニメーションの 1 枚目は、42 回のうち 39 回が 1 秒の判定に当たって、鳴ったらすぐに描かれた。42 回の 1 枚目の Present は、キーのフレームの Present の 2.5〜27.6 ms 後だった。この「表示される前に次を出す」が、PR #1100 の推定した順である。ただし、統計が古いのはキーのフレームがまだ表示されていないからではなく、合成の間は統計が進まないからである。1 秒の判定に当たらず、古い統計から求めたリフレッシュに合わせて遅く描き始めた 2 回（統計が 526 ms 前と 520 ms 前、どちらも 0.5 秒の静止）では、13.1 ms 後に出した 1 回が同じく 33.3 ms の間隔になり、27.6 ms 後に出した 1 回は崩れなかった
    - 崩れた 9 回は、どれも 1 枚目の Present がキーのフレームの Present から 14.6 ms 以内だった。16.1 ms 以上空いた 16 回は、どれも 33 ms の間隔にならなかった（1 回は 24.3 ms）。14.6 ms 以内の 26 回のうち 17 回は崩れておらず、どの回が崩れるかを分ける条件は分かっていない
    - 前のコールバックが 2 ms を超えた枝は、この形の原因ではない。キーのフレームのコールバックは 0.6〜0.9 ms で、合成の 42 回のうちこの枝に当たったのは 1 回、その回は崩れなかった
    - MPO では、キーのフレームが表示された後で待機オブジェクトが鳴り、統計もそれを数えていた（最後に表示されたリフレッシュが 0〜8.4 ms 前）。上の 48 回では、アニメーションの 1 枚目は、静止の長さによらず、どの回も遅く描き始めた
  - 決定（PR #1115 の問 1、[Issue #1109 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1109#issuecomment-7458435064)）: 合成の間の次のフレームの合わせ方は、(A)（統計がキーのフレームの表示をまだ数えていない間、その Present から 1 周期待つ）と (C)（OS の合図を 1 回待ってすぐ描く）を同じ合成の場面で交互に測ってから決める。測るのは、アニメーションの 1 枚目の 33 ms の間隔の数、キーから表示までの時間、`frames 600` の取りこぼしである。古い統計から外挿する形 (B) は、上の測定で崩れたので退けた（`docs/design-decisions.md`）
  - 決定（PR #1115 の問 2、同じコメント）: 上の測定で、問 8 の前提の一部が違っていた。統計が古いのは、キーのフレームがまだ表示されていないからではなく、合成の間は統計が進まないからだった。それでも決定 (a) を保ち、キーのフレームは待たずに描く。崩れたのは合成のキーの 42 回中 9 回で、どれも次のフレームの側で直せる
  - 決定（問 3、[Issue #1109 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1109#issuecomment-7459781539)）: (A) と (C) を測ると、合成の間の 33 ms の間隔は、今の形の 17/73 に対して (A) が 9/73、(C) は 37/37 だった（[測定](https://github.com/YUKIKEDA/XylemUI/issues/1109#issuecomment-7459753666)）。合成の間は、待機オブジェクトがキーのフレームの Present の約 19 ms 後に鳴るので、(A) はそこに 0〜7 ms 足すだけである。(C) は、その後にさらに合成器の時計の合図を 1 回待つので、1 リフレッシュ遅れる。そこで、合成器の統計（`IDCompositionDevice::GetFrameStatistics`。決定のコメントに書いた `DCompositionGetFrameStatistics` という関数は無い）の次の合成の時刻に合わせる形 (E) を測った
  - (E) の測定（[Issue #1109 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1109#issuecomment-7460907823)）: 合成の間は、nextEstimatedFrameTime が今の約 33 ms 先、lastFrameTime が約 16 ms 先を指していた。(E)（nextEstimatedFrameTime の 4 ms 前）は 73 回中 71 回、1 周期前に合わせた (E2) は 74 回中 26 回崩れた。同じ測定で、今の形は 144 回中 34 回（24 %）、(A) は 145 回中 14 回（10 %）で、差は Fisher の正確検定で両側 p ≈ 0.0015 だった。合成器の時計は、窓の無い時は主ディスプレイ（59 Hz の仮想モニタ）ではなく窓のモニタ（60 Hz）に従っていたが、測定の窓の中では 31 回の起動のうち 12 回で仮想モニタの周期を返した
  - 決定（問 4、[Issue #1109 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1109#issuecomment-7467973921)）: (A) で実装する。Issue の受け入れの 3 は「直した後は 0 回」から、「合成の間の回数が 24 % 前後から 10 % 前後に減り、MPO の間は増えない」に改めた。残りは行 R10 で調べる。(A) に当たる形は、Flutter・Avalonia・GPUI のどれにもない。GPUI と Avalonia は、キーのフレームも OS の合図を待つので間隔が出ないが、それは退けた (b) である
  - 実装（Issue #1109）: スケジューラは、フレームが 1 つも保留されておらずコールバックの外で頼まれたフレーム（待たずに描いたフレーム）が Present したら、コールバックの終わりの時刻を覚える。次のフレームの合図が来た時、統計の最後に表示されたリフレッシュがその時刻より前なら（統計を読めないときも）、その時刻から 1 周期後まで待ってから描く。周期は、求めた周期か、求める前ならモニタのリフレッシュレートから決める。この判定は、前のフレームの長さの判定と 1 秒の判定より先に見る。待つ時間が 0.5 ms 以下なら待たずに描く。統計がその時刻より後のリフレッシュを数えていれば（MPO では数えている）、いつもの遅く描き始める判定に従う。待ったフレームは、ほかの遅く描き始めるフレームと同じく `LateStarts` に数える
- **静止の画面:** 設計の PR では、キーで頼まれたフレームにも使うとした。キーが来た時には待機オブジェクトがもう鳴っているので、次のリフレッシュの 4 ms 前まで待ってから描く。Present してから表示される vblank は、すぐ描いた場合と同じなので、中央値はほぼ変わらないと見込む。待つ間に来た入力は、同じフレームに入る。静止のキーのフレームは、測った回ではどれも合成（`Composed: Flip`）で出ていた（Issue #683）。合成では DWM が vblank より前に自分の合成を始めるので、vblank の 4 ms 前の Present は次の合成に間に合わず、1 リフレッシュ遅れるかもしれない。実装の PR で、静止の中央値と p95 が待たない形より悪くならないことを確かめる。悪くなるなら、静止の画面のキーのフレームは待たない（PR #691 のレビュー）
  - 実装の PR で確かめたこと（Issue #694）: 静止のキーのフレームを遅く描き始めると、中央値が 17.8・14.0・16.6 ms で、待たない形（14.9・13.2・14.8 ms）より長かった。そこで、静止の画面のキーのフレームは待たない。スケジューラは、フレームが 1 つも保留されておらず、コールバックの外で頼まれたフレームを、鳴ったらすぐに描く。アニメーションは各フレームのコールバックの中で次のフレームを頼むので、遅く描き始める。この形で、静止の中央値は 14.3〜14.6 ms になり、待たない形（14.3〜14.8 ms）と同じだった（`docs/benchmarks/r3-late-start.md`）
  - キーのフレームの後にアニメーションが続くとき、その 1 枚目は、上の「待たずに描いたフレームの次のフレーム」に従う（行 R9、Issue #1109）。キーのフレームは待たないままにする
- **結果（スパイク #687、60 Hz、余裕は 4 ms の固定）:** `frames 600` で Present から表示までが 16.5 ms から 3.65〜3.66 ms に縮み、取りこぼしは 4 回で 0 回だった。統計から周期を求める前の版では、4 回 2,356 フレームで 2 回（0.085 %）だった。`--resizes 100` でも取りこぼしとタイムアウトは 0 回だった。アニメーション中のキーから表示までは、3 回の中央値が 26.5〜26.8 ms から 13.8〜14.6 ms に、p95 は 33.6〜34.4 ms から 20.9〜21.4 ms になった。表示の形は、どの回も MPO（Independent Flip）だった
- 実装の結果（Issue #694、`docs/benchmarks/r3-late-start.md`）: アニメーション中のキーから表示までは、3 回の中央値が 14.2〜14.3 ms、p95 が 21.3〜21.4 ms になった。`frames 600` の取りこぼしは、最後の版の 4 回で 0 回、それまでの版を合わせて 0.096 % で、遅く描き始めない形（0 回）より多い。取りこぼした回は、待ちのタイマーが狙いより最大 3.95 ms 遅れて起きた回と重なっていた
- 取りこぼしの原因（スパイク #698）: 交互に 20 回ずつ流した 11,780 フレームで、遅く描き始める形は 10 回取りこぼした。5 回は待ちのタイマーが 3.45〜5.52 ms 遅れて起きたもの、4 回はタイマーが時刻どおりで Present も vblank の 2.78〜3.86 ms 前に終えたのに表示が 1 リフレッシュ遅れたもの（DWM かドライバの側と考える）、1 回はタイマーが 2.47 ms 遅れたものだった。前のフレームのコールバックは、どれも 0.09〜0.78 ms だった。`main` のビルドで同じく流すと、取りこぼしは 6 回（0.051 %）で、§11.3 の 0.1 % を下回った
- この測定から、描く時間で余裕を決める形は試さないと決めていた（R3 の Grill、Issue #698）。測ったのは描く時間が 1 ms より短い PC だけで、内蔵 GPU の PC では当てはまらなかったので、2027-01-02 に改めた（上の「余裕」）。Chromium も、直近 60 フレームの 90 パーセンタイルで描く時間を見積もり、締め切りの計算に使う（`cc/metrics/compositor_timing_history.cc`、`cc/scheduler/scheduler.cc`）。Flutter と Avalonia は、描く時間を見ない
- タイマーの遅れへの手当て（UI スレッドの優先度を上げる、待ちの終わりをスピンで待つ）は、入れない（同じ Grill）。優先度を上げた測定では取りこぼしがばらつきの中で変わらず（PR #695）、スピンは CPU を使い続ける。Chromium は vsync を待つスレッドを `ABOVE_NORMAL` にするが、GPUI・Flutter・Avalonia は優先度を変えず、4 つのどれもスピンで待たない固定の 4 ms で目標に届いたので、先に固定の形を出す
- macOS（行 P06）と Linux のフレームの時計も、同じ考え方（次の表示の時刻から余裕だけ前に描き始める）で作る。`CADisplayLink` は次の表示の時刻（`targetTimestamp`）を渡すので、統計から求める手間は要らない

**窓を開いた直後の表示方式の切り替え（行 Q13 で測定、コードは変えない。決定（Issue #788、2026-12-25、[Issue #788 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/788#issuecomment-8069139488)））:** 窓を開いた直後に続けてフレームを出すと、Present の間隔が 1 度だけ約 45〜60 ms になる。Windows が窓の表示方式を、DWM の合成（`Composed: Flip`）から直接の表示（`Hardware Composed: Independent Flip`）へ切り替える時で、いつ切り替えるかは Windows が決める。スケジューラが足した待ちではない。

- **測った値:** PresentMon とスケジューラの記録を同じ時計で突き合わせた。ふつうに見えている窓の 8 回とも、45 ms を超える間隔は 1 回だけで、切り替わったフレームの次の Present だった。切り替わったフレームは、Present から画面に出るまで 41〜48 ms かかり、待機オブジェクトはその間に合図を出さない。その後の間隔は、画面の更新 1 回分（最大 17.0 ms）にそろう。回ごとの値は `docs/benchmarks/im1-animation.md`「窓を開いた直後の表示方式の切り替え」に書く
- **範囲:** 測ったのは、60 Hz の PC 1 台だけである。別の窓で覆った 2 回は、切り替わらず、45 ms を超える間隔も無かった。ただし、3 つ目のフレームの前に 33.1 ms と 44.1 ms の間隔があり、ほとんどのフレームが画面に出ていないので、ふつうに見えている窓の合成と同じ条件ではない
- **分かっていないこと:** 0 ms の GIF では、切り替えの前にも約 33 ms の間隔が 1 回出ることがある（4 回のうち 3 回）。切り替わらない、覆った 2 回にも出たので、切り替えとは別のものである。その理由は分かっていない

**GPU が重いときの Present（S8b で測定、Grill でオーナーが決定）:** GPU 律速のフレームでは、UI スレッドが `Present` の中で止まる。NativeAOT・ハードウェアでウィンドウ全体を半透明で 20,000 回塗り、GPU が 1 フレームに約 67 ms かかる状態にすると、待機オブジェクトはすぐ鳴り（50 ms のタイムアウトは関係しない）、`Present` が 66.6 ms（中央値）戻らず、その間メッセージを処理しなかった。上の「待機中も OS メッセージは割り込めること」に反する。バッファを 3 つにしても 57 ms 止まった。前のフレームの GPU 完了を待ってから `Present` すると `Present` は 0.1 ms になったが、イベントクエリを回して待つ素朴な実装では、GPU 律速のフレーム間隔が 67 ms から 77〜83 ms に延びた（`Flush` を足しても同じ）。通常の負荷（1,000 矩形）では `Present` は 0.05 ms で、間隔は 16.67 ms のまま。Flutter（raster スレッド）・Avalonia と WPF（レンダースレッド）・Chromium（GPU プロセス）は UI スレッドの外で Present するので UI スレッドは GPU を待たず、GPUI は描画もメインスレッドで行う（macOS では `nextDrawable` の待ちがメインスレッドに出る）。決定: 1 スレッドの今の設計のまま、`ID3D11Fence`（Windows 10 1703 以降）のイベントを `MsgWaitForMultipleObjectsEx` の多重待機に加え、前のフレームの GPU 完了までメッセージを処理しながら待ってから `Present` する。フレームの契約（描画と Present の間で待てるように分ける）、フェンスのないデバイスでの扱い、GPU 律速の間隔を落とさない形は行 R2 で、設計 PR から決める。描画スレッドを分ける案（Flutter / Avalonia の方式）は、DisplayList の受け渡し・アトラスの所有・同期リサイズ描画（§2.11.1）が変わるので採らなかった。測定は `samples/HelloWindow --auto --heavy 20000`（M1a で `benchmarks/XylemUI.E2E frames-heavy 20000` に移した。同じ場面で GPU 66 ms、Present 66 ms、`docs/benchmarks/m1-baseline.md`）。

**GPU を待つ間も UI スレッドを止めない（行 R2、Issue #1955。問い 1〜3 は、2026-12-26 にオーナーが推奨の案 (A) を選んで決定、[Issue #1955 のコメント 8082120094](https://github.com/YUKIKEDA/XylemUI/issues/1955#issuecomment-8082120094)。下の `IRenderTarget` の形と待ちの上限も、同じ日に決定）:** 上の S8b の決定を、フレームの契約に直す。Present の前に、前のフレームの GPU の完了を、メッセージと一緒に待つ。待つ間も入力を処理する。

- **待つ順（窓ごと）:** 1 つの窓のスケジューラが待つのは、いつも 1 つの物だけである（`Win32FrameClocks` の 1 窓 1 ハンドルは変えない）。
  1. フレームが頼まれたら、今と同じく、スワップチェーンの待機オブジェクト（またはタイマー）を待つ。
  2. 鳴ったら、フレームのコールバックが、layout から `IRenderTarget.Draw` までを走らせる。`Draw` は命令を GPU に出し、最後に完了の印を置く（下の「完了の印」）。
  3. 前のフレームの GPU がもう終わっていれば、その場で `Present` する。GPU が軽い時はいつもこの道で、今と同じ 1 回のコールバックで終わる。
  4. 終わっていなければ、コールバックは Present せずに戻る。スケジューラは、前のフレームの完了のイベントを待つ物にし、ループはそれをメッセージと一緒に待つ。鳴ったら Present する。
- **描いて出していないフレーム（問い 1 の案 (A)。決定）:** 窓ごとに 1 つまでにする。それが出るまでは、次のフレームを頼まれても描かない。頼まれたことだけを覚えておき、Present の後に 1 の待ちから始める。待つ間に来た入力は処理し、その変更は次のフレームに入る。描いたフレームは描き直さない。
  - GPU が重い時、次のフレームの命令は、前のフレームの GPU が動いている間に出ている。そのため GPU は休まず、間隔は GPU の時間（S8b で 67 ms）のままである。S8b の素朴な形（77〜83 ms）は、イベントの問い合わせを回して待ち、GPU が休む間があった。
  - 費用: GPU が重い時だけ、入力が画面に出るまでが最大 1 フレーム分長くなる。マウスが当たる部品は、まだ画面に出ていないフレームの配置で決まる（差は最大 1 フレーム）。Flutter も、ポインタは UI スレッドで最新の木に当てる。
  - 上流: Flutter は、組み立てるスレッドと描くスレッドの間に 2 フレームまで溜め、満ちていれば組み立てない（`shell/common/animator.cc` 37〜41・119〜127 行目、`shell/common/pipeline.h` 131〜145 行目、3.50.4）。Avalonia は、描くスレッドが前のまとまりを受け取るまで、次の変更を 1 つのまとまりに足し続ける（`src/Avalonia.Base/Rendering/Composition/Compositor.cs` 90〜107・179〜196 行目、`src/Avalonia.Base/Media/MediaContext.Compositor.cs` 65〜83 行目、12.2.2）。
  - 案 (B)（前のフレームの GPU の完了を待ってから描く）は、毎フレームに最新の状態が入るが、CPU が描く間 GPU が休むので、GPU が重い時の間隔が 67 ms より長くなる。#1955 の終わりの条件に反する。
- **完了の印:** `ID3D11Fence` を、共有のデバイス（§6.0「行 MW1」、PR #1652）に 1 つ持つ。値はデバイスで 1 つの数で、`Draw` のたびに 1 つ進めて `ID3D11DeviceContext4::Signal` で置く。窓は、自分の前のフレームの値を覚える。
  - Present のたびに、窓ごとのイベントに `SetEventOnCompletion(値, イベント)` をかける。終わったかは、そのイベントの状態を `WaitForSingleObject(イベント, 0)` で読み、待たない。スケジューラが見るのはイベントだけで、フェンスの値は見ない（上の「待たない場合」の 2 ms の判定も、同じイベントを読む）。待つ時は、そのイベントを待つ。
  - 値はデバイスで 1 つの列なので、ほかの窓の GPU の仕事は、自分の値の前にある分だけ待ちに入る。ほかの窓の待ちには入らない。
- **フェンスの無いデバイス:** Windows 11（§1）では `ID3D11Device5` は必ずあるが、ドライバや機能レベル 10 のデバイスで `CreateFence` が失敗することがある。その時は `IDXGIDevice2::EnqueueSetEvent` を、`Draw` の後に窓のイベントにかける。前に出した命令がすべて終わると鳴る。待ち方は同じで、終わったかは `WaitForSingleObject(イベント, 0)` で読む。どちらも作れなければ、今と同じく待たずに Present する（Present の中で止まる）。
  - 上流: Chromium は、最初の Present の前の GPU の待ちに `EnqueueSetEvent` を使う（`gpu/command_buffer/service/shared_image/dxgi_swap_chain_image_backing.cc` 275〜294 行目、main の be9dbdaa）。CPU から `ID3D11Fence` を待つ上流は無い。`GLFenceWin` は GPU の側でだけ待つ（`ui/gl/gl_fence_win.cc` 138〜167 行目）。
- **`IRenderTarget` の形（公開の `IFrameScheduler.RequestPresent` を既定の実装付きで足すことと、内部の `PresentResult` を `Shown`・`Occluded`・`Lost` の 3 つにすることは、2026-12-26 にオーナーが決定、[コメント 8083321000](https://github.com/YUKIKEDA/XylemUI/pull/1958#issuecomment-8083321000)。`IRenderTarget` の内部のメンバーの名前は行 R2 の設計が選んだもの）:**

  ```csharp
  internal interface IRenderTarget
  {
      void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images);  // 最後に完了の印を置く
      nint LastFrameDoneEvent { get; } // 前に Present したフレームの GPU が終わると鳴るイベント。0 は待てない的（テストの物）
      PresentResult Present();         // 下の「Present が返す状態」
  }

  internal enum PresentResult { Shown, Occluded, Lost }

  public interface IFrameScheduler
  {
      // 今まで（RequestFrame、CancelFrame、FramePresented）に足す。イベントが鳴ったら present を 1 回呼ぶ。待てないスケジューラは、すぐ呼ぶ
      void RequestPresent(nint gpuDone, Action present) => present();
  }
  ```

- **Present が返す状態（Issue #441、D3 の Grill）:** `Present` は `Shown`・`Occluded`（`DXGI_STATUS_OCCLUDED`）・`Lost`（デバイスを失った）を返す。`WindowFrames` は `Shown` の時だけ `FramePresented` を呼び、`PresentCount` を進める。`Occluded` は出したと数えないので、待機オブジェクトの数え方（上の「Present しないフレーム」）は、次のフレームを 16 ms のタイマーで回す（問い 2 の案 (A)。決定）。`Lost` は、行 R1 の復帰（§5.0「デバイスの喪失からの復帰」、PR #1659）に、今の例外と同じ入口で渡す。
  - 上流: Chromium は `DXGI_STATUS_OCCLUDED` を誤りとせず、Present を続ける（`ui/gl/swap_chain_presenter.cc` 1187〜1193 行目）。GPUI も見ない（`crates/gpui_windows/src/directx_renderer.rs` 253 行目、zed v1.25.3）。
  - 案 (B) は、隠した窓と同じく止め、100 ms ごとに `DXGI_PRESENT_TEST` で確かめる形である（Microsoft Learn の `DXGI_STATUS_OCCLUDED` の説明）。
- **遅く描き始めるフレーム（上の R3）との関係:** 前のフレームの GPU が終わっていない時は、遅く描き始めない。待つと、GPU に次の命令が届くのが遅れるためである。
- **同期のリサイズ（§2.11.1）:** `WM_SIZE` の中では、メッセージを処理できない。
  - 描いて出していないフレームがあれば、それは捨てる。古い大きさの絵であり、`ResizeBuffers` がバックバッファの中身を捨てるためである。
  - `ResizeBuffers` の前と、新しい大きさの `Present` の前に、GPU の完了をイベントで待つ。待つのは、`WM_SIZE` に入ってから合わせて 100 ms までにする（問い 3 の案 (A)。決定）。過ぎたら、その大きさの絵は出さずに戻り、次のフレームを頼む。
  - 上流: Flutter は、新しい大きさのフレームを最大 100 ms 待つ（`shell/platform/windows/flutter_windows_view.cc` 29・248〜257 行目）。
- **待ちの上限（500 ms。2026-12-26 にオーナーが決定、[コメント 8083320587](https://github.com/YUKIKEDA/XylemUI/pull/1958#issuecomment-8083320587)）:** 前のフレームの完了のイベントは、500 ms 待っても鳴らなければ、そのまま Present する。デバイスを失った時は、行 R1 のイベントがループの待ちに入っているので、そちらが先に鳴る。
- **DirectComposition の窓（行 NV1、PR #1948）:** 主の木のスワップチェーンを完了の印の後に Present し、それから `Commit` する。ポップアップの層の絵は、この `Commit` で出る（§5.0.6「ポップアップの層の持ち方」）。待つのは主のスワップチェーンの待機オブジェクトと、1 つの完了のイベントである。
  - 窓を DirectComposition に移して、スワップチェーンが別の物になった時も、待っているフレームを捨てる。前のスワップチェーンに描いた絵だからである。時計を新しい待機オブジェクトに替え、次のフレームで全部を描き直す（`Win32PlatformWindow.SwapChainReplaced`）。
  - 移す最初のフレームが GPU を待つ間に `WM_SIZE` が来た時は、上の「同期のリサイズ」のとおりにそのフレームを捨てる。新しい大きさのフレームを出した所で、窓が移る。
- **開発者ツールの写し（§12.6）:** `ReadBack` はもともと GPU を待つので、変えない。
- **比べたもの:**

  | | Present するスレッド | GPU を待つ所 | 溜めるフレーム |
  | --- | --- | --- | --- |
  | Flutter 3.50.4 | ラスタのスレッド（`shell/platform/windows/flutter_windows_engine.cc` 1177〜1178 行目、`compositor_opengl.cc` 249 行目） | ANGLE の `eglSwapBuffers` の中（ラスタのスレッド） | 2（`animator.cc` 37〜41 行目） |
  | Avalonia 12.2.2 | 描くタイマーのスレッド（`DirectX/DxgiRenderTarget.cs` 140〜145 行目ほか） | 合成の `Commit` の完了か vblank（`DComposition/DirectCompositionConnection.cs` 108 行目、`DirectX/DxgiConnection.cs` 115 行目） | 受け取られていないまとまり 1 つ |
  | GPUI（zed v1.25.3） | メインスレッド（`directx_renderer.rs` 245〜254・330〜342 行目） | 待たない。`Present(0, 0)` の中で止まる | 3 つのバッファ、待機オブジェクトなし（同 1695 行目） |
  | Chromium（main、be9dbdaa） | GPU プロセスの GPU のメインスレッド | 待機オブジェクトは既定で使わない（`ui/gl/gl_switches.cc` 863〜868 行目）。vsync は別のスレッドの `WaitForVBlank`（`ui/gl/vsync_thread_win_dxgi.cc` 158〜159 行目） | — |

  どれも、UI スレッドが Present で止まらないのは、Present を別のスレッドか別のプロセスに出しているためである。XylemUI は、描くスレッドを分けない S8b の決定のまま、待つ物を 1 つ足して同じ効き目を得る。

- **測ったこと（実装の PR #1979。数字は PR の本文の「Measurements」）:**
  - 回帰のテスト: WARP の隠した窓で、GPU に 1 フレーム 100 ms かかる状態を作り、その間に投げたメッセージが 10 ms 以内に処理されることを確かめる。完了の待ちを外すと落ちることも確かめる。CI の窓のジョブで走らせる。CI の PC では、フレームと関係なく UI スレッドが止まり、遅れが 10 ms を超えることがある（実行 51977213901 で 21.1 ms。その間に Present は止まっていなかった。Issue #2124）。そのため待つ側は 3 回まで測り、1 回でも 10 ms 未満なら通す。毎回、Present が包みの中で止まらなかったことも確かめる。待ちを外すと、どの回も Present の中で止まるので落ちる。遅い GPU は、テストが作る。レンダラーを包み、完了のイベントを Present の 100 ms 後に鳴らし、その前の Present はそれを待たせる（GPU が前のフレームを終えていない間、DXGI の Present が止まるのと同じ）。WARP で重い表示リストを描く形は、実装の PR #1979 の最初の CI で、5 秒の中で 100 ms を超えるリストを見つけられなかった。WARP は UI スレッドと同じ CPU で動くので、リストの GPU の時間が機械によって動く。
  - 窓の要らない測り（WARP と、本物の GPU の画面外の的）: `CreateFence` が作れるか、`Draw` から完了のイベントが鳴るまでの時間、フェンスと `EnqueueSetEvent` の起き方の差、割り当て（0 であること）。結果: 本物の GPU でも WARP でも作れ、本物の GPU では 2 つのイベントの道が、回して読む道とほぼ同じ時刻に起きた。割り当ては 0 B だった。
  - 窓の要る測り（約束した窓の時間）: `frames-heavy 20000` の Present の時間、フレームの間隔（直す前より悪くしない）、待つ間のメッセージの遅れ。`frames`（1,000 矩形）のフレームの時間、入力から表示まで、割り当てが、ばらつきの幅に収まること。結果: 待つ間のメッセージの遅れは p50 で 82.8 ms から 0.04 ms になった。間隔は両側とも 83.3 ms だった。測った日は GPU が 1 フレーム 75 ms かかり、S8b の 67 ms は出なかったので、同じ exe の待たない側と比べた。軽い場面の値は、両側のばらつきの中に入った。

**隠した窓と最小化した窓のフレーム（IM1 の Grill の Q44・Q45、Issue #765。行 IM1 の 3b で実装した、Issue #780）:** 隠した窓と最小化した窓は、フレームを回さない。アニメーションの一覧を進めず、layout も描画も Present もしない。フレームを頼まないので、ループがこの窓のためにフレームの時計を待つこともない。繰り返し続けるアニメーションの画像（§5.0.4）には終わりが無いので、止めなければ、見えない窓のフレームが、窓を閉じるまで回り続ける。ほかの窓に覆われて見えない窓は止めない。Windows は、窓がほかの窓に完全に覆われたことを知らせない（GPUI の `crates/gpui_windows/src/window.rs` 257〜259 行目のコメント）。

- **比べたもの（Flutter 3.47.8、GPUI（zed v1.25.3）、Avalonia 12.1.4）:**
  - Flutter は、アプリのライフサイクルの状態が `hidden`・`paused`・`detached` の間、フレームを止める（`packages/flutter/lib/src/scheduler/binding.dart` 414〜428 行目）。Windows では、見えている窓が 1 つも無いときに `hidden` になる（`engine/src/flutter/shell/platform/windows/windows_lifecycle_manager.cc` 208〜216 行目）。窓が見えているかは、`WM_SHOWWINDOW`、`WM_SIZE` の `SIZE_MINIMIZED`・`SIZE_RESTORED`・`SIZE_MAXIMIZED`、`WM_DESTROY` で数える（同 255〜297 行目）。状態の変更は、メッセージループの次の回に回す（同 218〜254 行目）
  - GPUI は、窓ごとに、フレームを止めることと、窓が見えているかを知らせることを、別々に行う
    - フレーム: フレームは `WM_PAINT` で回る。vsync のスレッドが、リフレッシュのたびにすべての窓を `RedrawWindow`（`RDW_INVALIDATE`）で無効にし（`crates/gpui_windows/src/platform.rs` 479〜493 行目）、`WM_PAINT` がフレームのコールバックを呼ぶ（`crates/gpui_windows/src/events.rs` 316〜318 行目と 1321〜1365 行目）。最小化した窓は、`WM_SIZE` の `SIZE_MINIMIZED` でコールバックを外し、次の `WM_SIZE` で戻す（同 223〜254 行目）。隠した窓からはコールバックを外さない。隠した窓は、表示されるまで `WM_PAINT` を処理しないことがある、とコメントに書いている（`platform.rs` 487 行目）
    - 可視性の知らせ: 窓が見えているかを、今の状態 `IsWindowVisible(hwnd) && !IsIconic(hwnd)` で読む（`crates/gpui_windows/src/window.rs` 257〜268 行目）。読むのは `WM_SHOWWINDOW`（`events.rs` 159 行目と 1260〜1270 行目）と `WM_SIZE`（同 226 行目）である。知らせは executor に回し、届いた時の状態を読んで、変わったときだけ渡す（同 1272〜1294 行目）。渡す先は、アプリが登録した観察者とプロファイラの記録である（`crates/gpui/src/window.rs` 2266〜2281 行目）。フレームを回すかどうかの条件には使わない。一度も表示していない窓は、作った時から `Hidden` で（同 1647 行目）、窓を開く関数がそのまま 1 回描く（`crates/gpui/src/app.rs` 1516〜1521 行目）
  - Avalonia は、窓ごとに、最小化（`src/Avalonia.Controls/Window.cs` 687〜694 行目）と `Hide()`（`src/Avalonia.Controls/WindowBase.cs` 150〜158 行目）でその窓のレンダラを止め（`src/Avalonia.Base/Media/MediaContext.cs` 176〜182 行目）、元に戻したときと `Show()`（`WindowBase.cs` 163〜181 行目）で動かす。最小化は `WM_SIZE` の `SIZE_MINIMIZED` で知る（`src/Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 727 行目）
- **単位と置き場所:** 窓ごとに止める（GPUI・Avalonia と同じ）。状態は `WindowFrames`（Core）が持ち、`SetVisible(bool)` で受け取る。初めは「見えている」である。OS の知らせは Platform が読んで渡す
- **止まる条件と戻る条件（Windows）:** 次の 2 つのどちらかが成り立つ間、止める。2 つとも成り立たなくなったら戻る
  - 隠した: `WM_WINDOWPOSCHANGED`（0x0047）の `lParam` が指す `WINDOWPOS` の `flags` に、`SWP_HIDEWINDOW`（0x0080）があれば立て、`SWP_SHOWWINDOW`（0x0040）があれば下ろす
  - 最小化している: 同じメッセージの中で読んだ `IsIconic(hwnd)` の値
  - 最小化したまま表示した窓は、最小化が続くので止まったままである。窓を壊すと、状態は `WindowFrames` と一緒に終わる（窓の核 `WindowCore` は、窓が閉じたら木の `FrameNeeded` を外し、`CancelFrame` を呼ぶ。§6.0。行 PL1 の前は `DesktopWindow` が `Closed` で行っていた）
- **例外（開発者ツールの `screenshot`、§12.6）:** 隠した窓と最小化した窓も、写しを頼まれた時だけ、1 フレームを走らせて描く。Present はしない
- **一度も表示していない窓:** フレームを回す。隠したことは知らせで読むので、知らせが来るまでは「見えている」である。テストとベンチマークの窓は、表示しないまま描く（表示するのは `XylemApp.Run` だけ）。Flutter の runner も、最初のフレームを描いてから窓を表示する（`packages/flutter_tools/templates/app/windows.tmpl/runner/flutter_window.cpp` 30〜37 行目）
- **読む時（メッセージの順序）:** `WM_WINDOWPOSCHANGED` を `DefWindowProc` に渡す前に読み、`WindowFrames` に渡す。`DefWindowProc` は、このメッセージの中から `WM_SIZE` を送る。元に戻すときは、先に「見えている」になっているので、`WM_SIZE` の同期の描画（§2.11.1）がそのまま走る。最小化のときは先に止まり、後から来る `WM_SIZE`（`SIZE_MINIMIZED`）は元から描かない。`WM_WINDOWPOSCHANGED` の中で `IsIconic` が新しい状態を返すことは、3b の本物の窓のテストで確かめる
- **止まっている間の、フレームを動かす呼び出し:** `WindowFrames` の入口は 3 つで、どれもスケジューラに頼まず、Present しない
  - `RequestFrame`（木の `FrameNeeded`、ジェスチャ・慣性・ドラッグのスクロールの続き、タッチパッドの `GestureFrameNeeded`、`WindowInput` のドラッグ）: フレームが要ることだけを覚える
  - `RunFrame`（止まる前にスケジューラに保留されていたコールバック、`DoDragDrop` の間に窓のタイマーが回すフレーム（§2.11.1））: 始めで戻り、フレームが要ることを覚える。フレームの時刻も読まない。Present せずに戻るので、スケジューラから見ると上の「Present しないフレーム」と同じである
  - `Resize`（`WM_SIZE` の同期の描画。隠した窓の大きさを変えたときに来る）: 大きさと倍率を木とポップアップに渡し、フレームが要ることを覚えて戻る。`RunFrame` は呼ばず、リサイズ中の印も立てない。この印は `RunFrame` が下ろすので、立てると残り、戻った後の `RequestFrame` が頼まなくなる
  - スケジューラの `CancelFrame`（窓の核 `WindowCore` が、作るときと閉じるときに呼ぶ。§6.0。行 PL1 の前は `DesktopWindow` と `HeadlessApp` がそれぞれ呼んでいた）は変えない。覚えた「フレームが要る」は消さない
- **戻ったとき:** フレームが要ると覚えていれば、`RequestFrame` を 1 回呼ぶ。覚えていなければ頼まない。最小化から戻すときは、`WM_SIZE` の同期の描画が先に走る。頼んだフレームは保留のまま残り、後で回って、変わったものが無ければ Present せずに戻る。フレームが保留の間に `WM_SIZE` が来たときの、今の動きと同じである
- **Platform と Desktop:** `Win32Window` は、活性化（`IsActive` と `ActivationChanged`）と同じ形で、今の値と、変わったときの知らせを持つ。窓の核（`WindowCore`、§6.0）は、`WindowFrames` を作ったら今の値（`IPlatformWindow.IsShowing`）を渡し、ホストが知らせをつなぐ（行 PL1 の前は `DesktopWindow` が両方を行っていた）。行 TH1 の前は、表示する窓を `WindowFrames` を作る前に表示していたので、その時の知らせは受け取れなかった。今は知らせをつないでから最初のフレームの後に表示する（§6.0「作る順」。Issue #907）が、一度も表示していない窓は「見えている」なので、表示しても知らせは来ない
- **止まっている間に起きること:**
  - アクセシビリティの木は、最後のフレームのままである（木の更新は `RunFrame` の中で行う）
  - 遷移と、外から動かすアニメーションは進まない。戻った最初のフレームが、今の時刻で一覧を進める。時間の過ぎた遷移は、そのフレームで終わりの値になる（§2.14「フレームの時計」）。慣性のスクロールも時刻で位置を決めるので、過ぎた時間の分だけ進む
  - アニメーションの画像は進まない（§5.0.4「止めるとき」）
  - タイマー、ワーカーからの結果、Effect は動く。それらが付けた印は、フレームが要ることを覚えるだけである
  - ポップアップは窓の中に描くので、一緒に止まる
- **比べたものと違う所:**
  - 単位: Flutter はアプリの単位で止めるので、見えている窓が 1 つでもあれば、隠した窓のフレームも回る。ここは窓ごとに止める
  - 止める仕組み: GPUI がフレームのコールバックを外すのは、最小化した窓だけである。隠した窓のコールバックは外さない。フレームを運ぶ `WM_PAINT` を、隠した窓は表示されるまで処理しないことがある、とコメントに書いているだけである。ここのフレームは、`WM_PAINT` でなく、メッセージループが待つスワップチェーンの待機オブジェクト（上の S7）で回り、表示していない窓でも回る（テストとベンチマークの窓は、表示しないまま描いている）ので、隠した窓も、最小化した窓と同じ所で止める（Avalonia と同じ）。隠した窓も、何も表示しない
  - 読むメッセージ: Flutter と GPUI は `WM_SHOWWINDOW` と `WM_SIZE` で読み、Avalonia は最小化を `WM_SIZE` で読む。ここは `WM_WINDOWPOSCHANGED` で読む。`WM_SHOWWINDOW` は、`SW_SHOWNORMAL` で表示するときと、最大化か最小化の指定で作った窓には送られない（Microsoft の `WM_SHOWWINDOW` の説明）。`WM_WINDOWPOSCHANGED` は、隠す・表示する・最小化する・元に戻すのどれでも来るので、1 か所で読める（The Old New Thing、2008-01-15）
  - 反映する時: Flutter は状態の変更を、GPUI は可視性の知らせを、メッセージループの次の回に回す。ここは、メッセージの中で反映する。元に戻すときの `WM_SIZE` の同期の描画が、同じメッセージの中で来るためである。次の回に回すと、その描画が「止まっている」のまま来て、描かれない
  - 状態の使い道: GPUI の今の状態（`IsWindowVisible && !IsIconic`）は知らせに使うだけなので、一度も表示していない窓が `Hidden` でも描ける。ここは、読んだ状態でフレームを止めるので、今の状態で決めると、表示していない窓が描けなくなる（この項の終わりの、却下した案）
- **テスト（§12.1 の層）:**
  - 層 2（`XylemUI.Core.Tests`）: 偽のスケジューラで、止まっている間の `RequestFrame`・`RunFrame`・`Resize` がスケジューラに頼まず Present しないこと、戻ったときに 1 回だけ頼むこと、覚えていなければ頼まないこと、止まっている間の `Resize` の大きさで戻った後のフレームが layout すること
  - 層 5（`XylemUI.Desktop.Tests`）: `HeadlessApp.SetVisible(bool)`（§12.4）で、隠した窓の遷移が進まず `PumpAndSettle` が落ち着くこと、戻した最初のフレームで時間の過ぎた遷移が終わりの値になること。本物の窓のつなぎ（行 PL1 の後は Windows のホスト、§6.0）は、WARP の窓（1 つ開く）を最小化している間 Present の数が増えず、戻すと増えることで確かめる
  - 本物の窓（`XylemUI.Platform.Windows.Tests`、窓が 1 つ開く）: 隠す・表示する・最小化する・元に戻すのそれぞれで知らせが来ること、`WM_WINDOWPOSCHANGED` の中の `IsIconic` の値、表示していない窓が「見えている」のままであること
- **ほかの OS:** 行 P04（Linux）と行 P06（macOS）で、それぞれの OS の知らせを `WindowFrames.SetVisible` につなぐ
- 却下した案は、今の状態（`IsWindowVisible(hwnd) && !IsIconic(hwnd)`）で決める（GPUI の可視性の知らせの形。GPUI はこの状態を知らせに使うだけで、フレームは止めない。フレームを止める条件にすると、一度も表示していない窓が 1 フレームも描けず、テストとベンチマークの窓が描けなくなる。GPUI と同じに `WM_SHOWWINDOW` と `WM_SIZE` で読み、次の回に反映しても、`WM_SHOWWINDOW` は送られない場合があり、元に戻すときの `WM_SIZE` の同期の描画は反映より先に来る）、`WM_SHOWWINDOW` で読む（Flutter と GPUI の形。上のとおり、送られない場合がある）、見えない窓のアニメーションの画像だけを止める（遷移やキャレットのフレームが残る）である（`docs/design-decisions.md`「画像とアイコン」）

**macOS の frame clock:** macOS 14以降は`CADisplayLink`（`NSView.displayLink(target:selector:)`、メインスレッドのRunLoop上で発火）を優先する。target は Obj-C ランタイムで動的に作るクラスに `[UnmanagedCallersOnly]` のメソッドを `class_addMethod` で登録して実現する。**`CVDisplayLink`はバックグラウンドスレッドからコールバックするため直接は使わない。** macOS 13以前への後方互換が必要な場合は`CVDisplayLink`を使う。.NET ではバックグラウンドスレッドからマネージドコードを呼ぶこと自体は安全だが、Core は UI スレッドアフィン（§2.12）なので、コールバック内では Core に触れず、`dispatch_async(dispatch_get_main_queue(), ...)`または`CFRunLoopWakeUp`によってメインスレッドへ明示的にバウンスする。この経路は§10.5のP0スパイクの検証項目に含める。

### 2.11.1 OSモーダルループへの対策

**デスクトップOSには、フレームワークの自前イベントループをハイジャックしてブロックする「OS内部モーダルループ」が存在する。** 対策を用意しないと、ウィンドウのリサイズ・移動中に描画が完全に凍結し、操作を終えた瞬間に画面がワープするという、典型的な「作り込みが甘いGUI」の挙動が発生する。

- **Windows**: ウィンドウ端のドラッグリサイズ中や、タイトルバードラッグ移動中、OSは`WM_ENTERSIZEMOVE`〜`WM_EXITSIZEMOVE`の間、Win32内部のブロッキングループに入り、通常のメインループは一切回らない。
- **Windows の OLE の `DoDragDrop`**（行 DD1、§7「ドラッグ＆ドロップ」の「OS への持ち出し」）: 終わるまで戻らず、中で自分のメッセージループを回すので、フレームの時計は待たれない。間だけ窓のタイマー（`WM_TIMER`）で、待っているフレームを走らせる
- **Windows の窓が複数の時（行 MW1、[PR #1702 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1702#issuecomment-7994379987)でオーナーが決定）**: 1 つの窓の `WM_ENTERSIZEMOVE`〜`WM_EXITSIZEMOVE` と、メニューの `WM_ENTERMENULOOP`〜`WM_EXITMENULOOP` の間も、ほかの窓は描き続ける。`DoDragDrop` と同じく、ループに入った窓のタイマー（16 ms）で、ほかの窓の待っているフレームを走らせる。ループに入った窓自身は、窓が 1 つの時と同じく `WM_SIZE` の同期の描画だけで描く。窓が 1 つならタイマーを掛けない。走らせる前に、待たずに出した Present の余った合図をタイムアウト 0 で取る（§2.11「待たずに出した Present」）。待機オブジェクトは合図を決まった数までしか持てず、長いドラッグの後に数が合わなくなるためである。Avalonia 12.1.4 は、`WM_ENTERSIZEMOVE` で大きさの変わった理由を書き留めるだけで、専用のタイマーは持たない（`WindowImpl.AppWndProc.cs` 712〜714 行目）。UI スレッドの仕事を、アプリに 1 つの見えない窓への `PostMessage` で起こす（`Win32DispatcherImpl.cs` 25〜32 行目、受けるのは `Win32Platform.cs` 146〜149 行目）ので、OS のループの中でも全部の窓の仕事が走る。WinUI（316f5db7）も、`WM_ENTERSIZEMOVE` では印を立てるだけで（`DesktopWindowImpl.cpp` 1698〜1700 行目）、フレームは `DispatcherQueue` のタイマーで起こす（`xcpwindow.cpp` 1176〜1209 行目）。このタイマーが OS のループの中で鳴るかは、公開のコードからは確かめていない
- **macOS**: ライブリサイズ中、AppKitは`[NSWindow displayIfNeeded]`相当を同期的にコールバックとして呼び出し、通常の`nextEventMatchingMask`ループは停止する。

**採用: `WndProc`内で`WM_SIZE`を受け取った際（`WM_SIZING` では描画しない。下記）、メインループの再開を待たずその場でスワップチェーン再作成→（必要なら Materialization）→`RunLayoutPass`→`BuildDisplayList`→GPU Present までを直接呼び出す「同期リサイズ描画パス」をプラットフォーム層に設ける。** macOSは`NSView`の`drawRect:`/`viewWillDraw`コールバック内で同様に即座にフレームを完結させるパイプラインを保証する。この経路は§2.11の通常のEvent Loop Waiterとは別の、同期呼び出し専用の経路として扱う。順序は §2.10 と同じく invalidation → materialization → layout → paint とする。仮想化画面では Materialization を省略しない。

**D3D11スワップチェーン再作成の順序**: D3D11ではサイズ変更時に`IDXGISwapChain::ResizeBuffers`が必須だが、バックバッファを参照するRTV/DSV/SRVが1つでも残っていると`DXGI_ERROR_INVALID_CALL`で失敗する。同期リサイズ描画の前に次の順序を契約する。C# では COM 参照の `Release` を GC やファイナライザに任せず、この順序の中で明示的に呼ぶ（§2.9 の COM 呼び出し方式）。

```text
1. バックバッファを参照する全てのビューをコンテキストから外し（OMSetRenderTargets(0, null, null)）、Release する
2. IDXGISwapChain::ResizeBuffers（バッファの数・形式・フラグは変えない）
3. ビューを作り直し、大きさに依る定数を書き直す
4. NotifyWindowResized（§2.4.1）で新しい AvailableSpace を渡す
5. 同期の描画（materialization → layout → DisplayList → Draw → Present）
6. 5 が Present した時だけ DwmFlush し、待たずに出した Present の余った合図をタイムアウト 0 で取る（行 RS1。下の「画面に出る時期」と §2.11「待たずに出した Present」）
```

1〜3 はレンダラの `D3D11Renderer.Resize`、4〜5 は窓の核の `Resize`（`WindowFrames.Resize`）が行い、ホストが 1〜3 の後に 4〜5 を呼ぶ（§6.0）。6 はホストが 5 の後に呼ぶ。1〜3を飛ばして4以降へ進むことは、Windowsバックエンドでは禁止する。今のビューはレンダーターゲットのビュー 1 つで、深度のビュー（DSV）は無い。初めの一覧は大きさを木に渡すことを 1 に置いていたが、コードは今の順で、レイアウトはビューに触れないので、順はどちらでも描画の前に 1〜3 が終わる（Issue #877 の Grill でオーナーが決定、一覧をコードの順に直した）。

**S7（C# 版で検証済み）:** 1 の「解放」には、デバイスコンテキストに結び付いたままのビューを外すこと（`OMSetRenderTargets(0, null, null)`）も含める。`ResizeBuffers` のドキュメントが、ビューがコンテキストに結び付いていないことを求めているためである。WARP と手元のハードウェアでは、描画の後・Present の前に外さずに呼んでも通った（ランタイムが外していると見られる）が、ドライバの実装に頼らずドキュメントの契約に合わせる。ビューそのものを残したまま `ResizeBuffers` を呼ぶと `DXGI_ERROR_INVALID_CALL` になることをテストで確かめた。`WM_SIZE` の同期描画（S4）の中で `Resize` → 描画 → Present が通った

**同期パスで許可する処理:** Binding 済みプロパティの読み取り、Computed の pull（layout に入る前）、Materialization、Layout、Paint、Render、Present。**禁止:** アプリケーションイベントコールバック、新規 OS モーダルループ、`MessageBox` 等の再入、Effect 本体のユーザーコード、`SynchronizationContext` に積まれた `await` 継続の実行。OS callback 中に application callback を任意実行しない。「禁止」はその場で実行しないという意味であり、アプリのコールバックは捨てずに同期描画の後まで遅らせる（下記のガード）。

**再入性ガード**: OSコールバック内でフルレンダリングを直接実行する設計は再入を起こしうる。同期描画パスの呼び出し前後に再入検出ガードを設ける。

C# では `try` / `finally` で正常終了・例外経路の両方でガードを確実に戻す。ガードは bool ではなく深さのカウンタにする（入れ子の `WndProc` が return したときに bool だとフラグが落ち、同期パス中にクリック等のユーザーコールバックが漏れるため。MoonBit 版 S4 の知見）。

**例外とネイティブ境界:** `WndProc` は `[UnmanagedCallersOnly]` の静的メソッドとして公開する。マネージド例外がこの境界を越えてネイティブ側へ伝播するとプロセスが終了するため、`WndProc` の入口で全ての例外を捕捉する。通常の例外は `ErrorReporting` に出どころ `Window` で渡して（§2.2.2「未処理の例外の行き先」、行 ER1）`DefWindowProc` へ処理を戻し、次の通常フレームで回復を試みる。不変条件違反（`Invariant.Fail`）は捕捉せずにクラッシュ・ファストとする。

**S4（C# 版で検証済み、Issue #15）:** キーボードでのリサイズ（`WM_SYSCOMMAND` の `SC_SIZE`）で OS のモーダルループ（`WM_ENTERSIZEMOVE`〜`WM_EXITSIZEMOVE`）に入り、メインループが止まっている間に、`WM_SIZE` から同期描画が新しいクライアントサイズで走った（Debug・Release で各 3 回、ループ中に 1〜2 回）。入れ子の `WM_SIZE` はその場では描かず、最新のサイズを区間の後に1回描き（別のウィンドウのリサイズも同じ）、同期描画中に上がったアプリのコールバックは描画の後に順に走り、描画が投げた例外は入口で捕捉されてガードが戻った。`ResizeBuffers` の順序は S7 で確かめる。

**同期描画を呼ぶメッセージ:** `WM_SIZE` だけで描画する。`WM_SIZING` はドラッグ中の「これからなる」矩形を運ぶだけで、その時点ではウィンドウもスワップチェーンもまだ古いサイズのままなので、描画には使わない。最小化（`SIZE_MINIMIZED`）では描画しない。隠した窓の大きさを変えたときの `WM_SIZE` は、大きさを木に渡してフレームが要ることを覚えるだけで、描画しない（§2.11「隠した窓と最小化した窓のフレーム」、行 IM1 の 3b）。

**ガード（`SynchronousRenderGuard`、Core）:** 同期描画の区間は Core のガードで表す。Platform は `WM_SIZE` で `IsActive` を見て、すでに同期描画の中なら、その場では描画しない（描画が自分でサイズを変えた場合や、別のウィンドウの描画中にサイズが変わった場合）。最新のサイズを覚えて「リサイズ保留」を立て、描き直しを遅延コールバックとして1回だけ積む。一番外側の区間の終わりに、保留していたウィンドウが最新のサイズで1回描かれる。OS のモーダルループの中ではメインループが回らず「次のフレーム」が来ないので、捨てるだけにすると最終サイズが描かれないまま残る（S4 のレビュー）。アプリのコールバックは `RunOrDefer` を通して上げる。同期描画の中では捨てずにキューに積み、一番外側の区間を抜けたときに積んだ順に実行する（クリックや `Closed` を失わない）。1つが投げても残りは最後まで実行し、例外はまとめて投げる（§2.3 の cleanup と同じ）。描画自体と遅延コールバックの両方が投げた場合は、両方を `AggregateException` にまとめて入口へ渡す（後の例外で前の例外を置き換えない）。区間は深さで数え、入れ子と食い違う順で閉じたら不変条件違反とする。遅延コールバックを取り出している最中に始まった区間（保留していたリサイズの描き直し）の終わりでは取り出さず、すでに走っている取り出しが、その間に積まれたものも含めて順に実行する（取り出しが入れ子で再帰しない）。

```csharp
public static class SynchronousRenderGuard
{
    public static bool IsActive { get; }              // 同期描画の区間の中か
    public static Scope Enter();                      // using で受ける。一番外側の終わりで遅らせたコールバックを実行する
    public static void RunOrDefer(Action callback);   // 区間の外ならその場で、中なら区間の後で実行する
    public readonly ref struct Scope { public void Dispose(); }   // 開始時の深さを持ち、順序の食い違いを検出する
}

// Windows のホストが Win32Window.SynchronousRender に結ぶ関数の中身（行 PL1、§6.0）。レンダラはホストの中で窓と組にする。
// IsActive を見て保留にすることと、区間に入ること（Enter）は、呼ぶ側の Win32Window が行う
void OnSynchronousResize(Win32Window window, int width, int height)   // width と height は物理画素
{
    if (width <= 0 || height <= 0) { return; }

    _renderer.Resize(width, height);                                  // ビューの解放 → ResizeBuffers → ビューの作り直し
    float scale = window.ScaleFactor;
    _core.Resize(new Size(width / scale, height / scale), scale);     // 窓の核: NotifyWindowResized → materialization → layout
                                                                       // → DisplayList → IRenderTarget.Draw → Present（§2.10 と同順）
    if (/* 窓の核の Resize が Present した */)
    {
        DwmFlush();                                                    // 行 RS1: 合成の回まで WM_SIZE から戻らない（下の「画面に出る時期」）
        _scheduler.TakeOwedSignals();                                  // 余った合図をタイムアウト 0 で取る（§2.11「待たずに出した Present」）
    }
}
```

`WM_SIZE` で `IsActive` を見て保留にするのと、`SynchronousRenderGuard.Enter` で区間に入るのは、今どおり `Win32Window` である（`src/XylemUI.Platform.Windows/Win32Window.cs` 282〜297 行目と 316 行目）。ホストの関数は、その区間の中で呼ばれる。

**画面に出る時期（行 RS1。決定（[PR #1082 の問い 1・2](https://github.com/YUKIKEDA/XylemUI/pull/1082#issuecomment-7456334409)）、2026-12-06、Issue #1101）:** 上の 5 は新しい大きさの絵を描いて Present するが、その絵が画面に出る時期は、これまで決めていなかった。`WM_SIZE` が来た時、窓の大きさはもう変わっている（`SetWindowPos` の中から送られる）。DWM は次の合成の回で窓を新しい大きさで出すが、`Present(1, 0)`（`D3D11Renderer.cs` 917 行目）の絵は、それより後の回で出ることがある。その間は前の絵が出る。不透明の hwnd のスワップチェーン（行 RS1 の前は `DXGI_SCALING_STRETCH`、同じファイルの 1201 行目）は前の絵を新しい大きさに伸ばして見せ、Mica のコンポジションのスワップチェーン（§6.0.2「Mica の描き方」）は広がった所に何も出さない。ドラッグでは `WM_SIZE` が 1 リフレッシュの間に何回も来るので、中身が窓に遅れてついてきて、文字が伸び縮みして見える（オーナーが `samples/Buttons` と行 TB1 の Mica の窓で見た。Mica の窓では右のキャプションのボタンがときどき消える）。

- **契約:** 同期の描画が Present した時は、ホストがその後に `DwmFlush` を呼ぶ。DWM の合成の回が終わるまで `WM_SIZE` から戻らないので、次の大きさの変更（`DefWindowProc` のモーダルループの次の `SetWindowPos`）は、その合成の後になる。Present しなかった時（大きさ 0、隠した窓と最小化した窓、例外）は呼ばない。上の「ガード」で保留にしたリサイズを区間の後に描いた時も、Present したら呼ぶ
- **呼ぶ場所（決定（設計の PR #1103 の問い 1）、2026-12-06、[Issue #1101 のコメント 7456798291](https://github.com/YUKIKEDA/XylemUI/issues/1101#issuecomment-7456798291)）:** ホストの同期の描画の関数（`Win32PlatformWindow.Render`）が、窓の核の `Resize` の後に呼ぶ。Present したかは、窓の核が数える Present の回数（`WindowFrames.PresentCount`）の前後で読む
- **呼ぶ時（決定（PR #1103 の問い 2）、同じコメント）:** モーダルループの中（`WM_ENTERSIZEMOVE`〜`WM_EXITSIZEMOVE`）に限らず、同期の描画が Present した時はいつも呼ぶ（最大化と元に戻す、アプリの `SetWindowPos`、DPI の変化も、同じく伸びた絵が出るため）。Flutter も、表面の大きさが変わる `WM_SIZE` の後の 1 フレームで呼び、ドラッグに限らない
- **費用:** `WM_SIZE` は、Present の後に最大 1 リフレッシュ（60 Hz で 16.7 ms）長く止まる。ドラッグの大きさの変更は、1 リフレッシュに 1 回までになる。アプリが `SetWindowPos` で大きさを変えた時も、その呼び出しが同じだけ長くなる。DWM が合成しない時（画面が眠っている、窓が覆われている）は、`DwmFlush` がすぐ戻ることがある（GPUI の `crates/gpui_windows/src/vsync.rs` 45〜51 行目のコメント。この機械では確かめていない）。直す前と後の時間は、行 RS1 の実装の PR（#1113）が `XylemUI.E2E wm-size` で測り、`docs/benchmarks/rs1-resize.md` に書いた
- **§2.11 との関係:** §2.11 の表の「`DwmFlush` はフレームの時計に使わない」は変えない。この呼び出しはフレームを待つ時計ではなく、同期の描画の後に 1 回待つだけである。§2.11「待たずに出した Present」で却下した「待たずに出す Present の前にも待機オブジェクトを待つ」とは違う。あれは絵を出すのを最大 1 リフレッシュ遅らせる。こちらは Present の後に待つので、絵は遅れず、次の大きさの変更が遅れる。余りの数え方は変えない。`DwmFlush` の後に、余った合図をタイムアウト 0 で取ることだけを足す（§2.11「待たずに出した Present」、Issue #1104 の問 7）
- **`DXGI_SCALING_NONE`（PR #1082 の問い 1 の (B)。決定（Issue #1104 の問 6）、2026-12-06、[Issue #1104 のコメント 7458982619](https://github.com/YUKIKEDA/XylemUI/issues/1104#issuecomment-7458982619)）:** 不透明の hwnd のスワップチェーンを `DXGI_SCALING_NONE` で作り、`IDXGISwapChain1::SetBackgroundColor` に木の後ろの色（`WindowFrames.ClearColor`。テーマが `WindowSurface.SetBackdrop` で変える）を渡す。`DwmFlush` の後も、遅れて出る絵は残る。STRETCH ではそれが伸び、文字も伸び縮みする。NONE では伸ばさずに左上に寄せて出し、余った右端と下端に背景の色が出る
  - 渡す時: レンダラは、`Draw` で受けた `clearColor` が前に渡した色と違う時だけ、その Present の前に `SetBackgroundColor` を呼ぶ。テーマが背景の色を変えた時も、その色で描くフレームの Present で効く。色が変わらないフレームは比べるだけで、割り当ては無い
  - Microsoft Learn の `IDXGISwapChain1::SetBackgroundColor` の頁（2026-12-06 に読んだ）は、背景の色は windowed の `DXGI_SCALING_NONE` のスワップチェーンにだけ効き、中身が窓より小さい時に見え、次の `Present1` と一緒に効く、と書く。今の Present は `IDXGISwapChain::Present` である。実装の PR（#1113）の再測定で、`IDXGISwapChain::Present` のままでも帯の画素が背景の色になった（`docs/benchmarks/rs1-resize.md`）ので、`Present1` には替えない
  - Mica の窓のコンポジションのスワップチェーンは、作り方の決まりで STRETCH のままにする（§6.0.2「Mica の描き方」）。測定では、STRETCH でも絵を伸ばさず、広がった所は Mica の色の帯になった。背景の色は渡さない（Mica の窓は透明で消す）
  - 測った値（行 RS1 の実装の PR の 3 回目、NativeAOT、60 Hz、3 回ずつ。`docs/benchmarks/rs1-resize.md`）: `DwmFlush` だけでは、画面の絵の 7・10・33 % が 1 段（8 px）伸びた。`DwmFlush` と `DXGI_SCALING_NONE`（色を渡さない一時の変更）では、伸びた絵は 0 になり、6・10・5 % の絵の右端に 8 px 以下の帯が出た。帯は黒だった。`SetWindowPos` の p50 は、`DwmFlush` だけで 14.8〜15.0 ms、NONE で 13.9〜17.4 ms だった
  - 比べたもの: Windows Terminal は hwnd のスワップチェーンを NONE で作る。GPUI は DirectComposition を切った時の hwnd の経路が NONE で、既定のコンポジションの経路は STRETCH である（下の表）
  - 退けた形: STRETCH のままにする形（文字が伸び縮みする）と、NONE にして色を渡さない形（帯が黒）
- **測り方（決定（PR #1103 の問い 3）、同じコメント）:** 行 RS1 の受け入れ（Issue #1101）。E2E の場面（`resize-capture`）が自分の窓の大きさを `SetWindowPos` で少しずつ変え（モーダルループの中で `DefWindowProc` が呼ぶのと同じ経路で、マウスは動かさない）、Desktop Duplication で取り込んだ画面の絵と窓の大きさのずれから、伸びたフレームを数える。PresentMon は同じ場面の回で Present から表示までを取る。PresentMon を付けると取りこぼしが増える（`.cursor/rules/bench.mdc`）ので、伸びたフレームの数は PresentMon を付けない回でも数え、2 つを並べて書く。直す前と後を `docs/benchmarks/rs1-resize.md` に書いた。加えて、オーナーが `samples/Buttons` と Mica の窓を手でドラッグして見た（PR #1113 の dc7780f7。不透明の窓は伸びず、Mica の窓はドラッグの間に閉じるボタンが消えなかった）。`SendInput` で枠を本物にドラッグする形は、オーナーのマウスのカーソルを動かすので採らない

比べたもの（どれも行 RS1 の設計の時に読んだ）:

| | 大きさの変更の時の描画 | 合成を待つか | 伸ばし方 |
| --- | --- | --- | --- |
| Flutter 3.47.8 | プラットフォームのスレッドが `WM_SIZE` の中で、新しい大きさのフレームが Present されるまで最大 100 ms 待つ（`engine/src/flutter/shell/platform/windows/flutter_windows_view.cc` 208〜260 行目、上限は 29 行目） | 新しい大きさのフレームを Present した後、ラスタのスレッドが `DwmFlush` を呼ぶ（同じファイルの 765〜776 行目。コメントは「前の大きさの面が今の大きさのビューに伸ばされる乱れを和らげる」）。プラットフォームのスレッドを起こす `PostTask`（770 行目）は `DwmFlush` の前なので、Flutter では `WM_SIZE` が合成の回より先に戻ることがある。XylemUI は UI スレッドで描くので、`DwmFlush` の間は `WM_SIZE` も止まる | ANGLE のスワップチェーン（`egl/manager.cc` 293 行目の `EGL_FIXED_SIZE_ANGLE`）。その scaling は読んでいない |
| Avalonia 12.1.4 | `WM_SIZE` はレイアウトだけを走らせ（`src/Avalonia.Controls/TopLevel.cs` 730〜737 行目）、レンダラの `Resized` は何もしない（`src/Avalonia.Base/Rendering/Composition/CompositingRenderer.cs` 240〜242 行目）。`WM_PAINT`（`src/Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 694〜708 行目）で、合成のスレッドが描き終えるまで待つ（`src/Avalonia.Base/Media/MediaContext.Compositor.cs` 98〜113・121〜124 行目） | 待たない。`DwmFlush` は vblank を待てない時の時計の代わりだけ（`src/Windows/Avalonia.Win32/DirectX/DxgiConnection.cs` 120 行目） | 既定は合成の面（WinUI Composition、DirectComposition の仮想の面） |
| GPUI（zed v1.25.3） | `WM_SIZE` はスワップチェーンの大きさを変えるだけで描かない（`crates/gpui_windows/src/events.rs` 223〜253 行目）。モーダルループの間は `USER_TIMER_MINIMUM` のタイマー（279〜295 行目）で描く（304〜313 行目） | 待たない。`DwmFlush` は vsync のスレッドの時計だけ（`vsync.rs` 37 行目） | 2 つのスワップチェーンを、DirectComposition を切るかで選ぶ（`directx_renderer.rs` 881〜890 行目）。既定の DirectComposition の経路は `create_swap_chain_for_composition`（1298 行目）の STRETCH（1315〜1316 行目）、切った時だけの hwnd の経路は `create_swap_chain`（1324 行目）の NONE（1344 行目） |
| WinUI（microsoft-ui-xaml `061fb6b`） | `WM_SIZE`（`dxaml/xcp/dxaml/lib/DesktopWindowImpl.cpp` 1738〜1739 行目）は、XAML の島の子窓の大きさを `SetWindowPos` で変え（2002 行目 → `WindowChrome_Partial.cpp` 73〜80 行目 → `dxaml/xcp/components/WindowChrome/CWindowChrome.cpp` 352〜357・402〜408 行目）、`SizeChanged` を上げるだけで、その場では描かない | 窓の側では待たない（リポジトリで `DwmFlush` を使うのはテストだけ）。島の合成（Windows App SDK の Microsoft.UI.Composition）が窓の大きさとどう揃えるかは、ソースが公開されておらず読んでいない | 合成の visual |
| Windows Terminal（`9e6cf22`） | — | — | hwnd のスワップチェーンを `DXGI_SCALING_NONE` で作る（`src/renderer/atlas/AtlasEngine.r.cpp` 342 行目） |

### 2.12 .NET GCとネイティブ層の境界

**マネージドオブジェクトをネイティブ層（Win32の`WndProc`コールバック、OS のタイマーや D&D のコールバック等）から参照させる際のライフサイクルを定義する。** .NET の GC はコンパクションでオブジェクトを移動させるため、マネージドオブジェクトのアドレスを `SetWindowLongPtr(hwnd, GWLP_USERDATA, pointer)` のように OS 側に直接渡すことはできない（ピン留めすれば可能だが、長期間のピン留めはヒープの断片化を招く）。OS 側だけが参照しているオブジェクトは GC から見ると到達不能であり、回収される。

**採用: OS側には世代付きの整数IDのみを渡す。** `NativeHandleTable` は §2.5 の `Arena` と同じ考え方の世代管理を持ち、`(index, generation)` を 64bit の `nint` に詰めて OS 側に渡す。`Arena<T>` とは統合しない（S2）。`Arena<T>` は Core の internal な値型の格納で、`NativeHandleTable` は Platform 側がオブジェクト参照を OS に結びつける表であり、格納するものも置き場所（アセンブリ）も違うため。テーブル自体が対象オブジェクトへの強参照を持つので、登録中は GC に回収されない。`GCHandle.Alloc` + `GCHandle.ToIntPtr` でも同じことはできるが、解放済みの `GCHandle` を使うと未定義動作になり、stale 検出ができないため採らない。

```csharp
internal static class NativeHandleTable
{
    // OS 側に渡すのは (index, generation) を詰めた nint のみ
    public static nint Register(object target) { ... }
    public static bool TryResolve<T>(nint id, [NotNullWhen(true)] out T? target) where T : class { ... }
    public static void Release(nint id) { ... }  // 世代を進め、以降このIDを無効化する
}
```

OS側のコールバック（`WndProc`、各種イベントハンドラ等）は`GWLP_USERDATA`等に整数IDのみを保持し、呼び出し時に`NativeHandleTable.TryResolve`でマネージドオブジェクトを引く。解決に失敗した場合（ウィンドウ破棄後に届いたメッセージ等）は §2.5 のソフト文脈として静かに無視する。§2.9のInterop層はこの規約を実装する責務も負う。

**UIスレッドアフィニティの不変条件**: MoonBit 版では「GC がスレッドローカル状態に依存しうる」ことを理由に全コードを単一スレッドへピン留めしていた。.NET のランタイムはどのスレッドからマネージドコードを呼んでも安全なので、この理由は無くなる。一方で、Win32 のウィンドウは作成したスレッドに属し、AppKit はメインスレッドでしか使えず、Core の型（`UiTree`・`Signal`・`ScopeArena` 等）はロックを持たない。そこで **「Core engine の型は UI スレッド（= OS のメインスレッド、ウィンドウを作成したスレッド）でのみ操作する」ことを設計の前提不変条件として固定する**（§11.6 Invariant 8）。OSコールバックも全て UI スレッド上で処理する。ワーカースレッド・非同期I/Oからの結果は、必ずUIスレッドへのメッセージ経由（§2.11の起床機構）でCoreに届ける。

**UIスレッド境界の強制**: C# の型システムだけでは「ワーカーのラムダが `UiTree` をキャプチャする」ことを完全には防げない。そこで次の2段で強制する。

1. **型の公開範囲**: Core の型は `internal` とし、アプリやワーカーから触れる公開 API は `Signal` / `Element` / `IUiDispatcher` に限る。
2. **実行時チェック**: 公開 API の入口（`Signal.Set`、`Element` の変更操作等）で `Environment.CurrentManagedThreadId` を UI スレッドの ID と比較し、違えば全ビルドで `InvalidOperationException` を投げる（WPF の `Dispatcher.VerifyAccess` と同じ）。比較は整数1回なので release でも残す。内部のホットパスでは `[Conditional("DEBUG")]` の assert に留める。

アプリの描くスレッドが使う外部サーフェス（§5.0.5）には、この決まりの例外が 3 つある。「更新」（「新しいフレーム」の知らせを兼ねる）、取り込んだ物の解放（`ExternalImage.Dispose`）、テクスチャの「取り込み」（`ExternalSurface.Import`、[行 XS1 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7992584463)）で、どのスレッドからでも呼べる。どれも UI の木とシグナルには触らない。共有する状態は、持ち主の 1 つのロックで守る（§5.0.5「公開の形」の「スレッドの安全」）。描くスレッドが読む値（使い終えた番号、窓が見えているか、大きさ）も、どのスレッドからでも読める。

入口で `UiThread.VerifyAccess` を呼ぶ公開 API には、属性 `[UiThreadOnly]` も付ける。ワーカーのラムダからその API を呼ぶ所は、コンパイルの時にアナライザーの XYLEM100 が知らせる（§2.2「アナライザー」、行 A1）。

画像デコード・ファイル列挙・フォント処理等の重い処理はワーカースレッド（`Task.Run` 等）で実行し、結果はメッセージとしてUIスレッドへ渡す。画像は、アニメーションの次のフレームもワーカーのスレッドでデコードする（§5.0.4）。アニメーションの画像のネイティブのデコーダは、最初のフレームをデコードするワーカーが作り、その後も一度に 1 つのワーカーだけが使う。UI スレッドは使わない（§5.0.4「デコーダの持ち主と寿命」）。画像のキャッシュと、その上限を変える `ImageCache` は UI スレッドのもので、`ImageCache` はほかのスレッドから呼ぶと上の実行時チェックで `InvalidOperationException` を投げる（§5.0.4「キャッシュ」）。画像のデコードの結果は、フレームワークの中の知らせなので、`UiMessage` でなく UI スレッドの `SynchronizationContext` への `Post` で、内部の作業として渡す（下の「`UiMessage` の分け方」、IM1 の Grill の Q22、Issue #755）。

```csharp
// ワーカースレッド/非同期I/Oの結果をUIスレッドへ渡すための型付きメッセージ
public abstract record UiMessage
{
    public sealed record FileEnumerated(IReadOnlyList<string> Paths) : UiMessage;
    public sealed record FontLoaded(FontHandle Font, FontData Data) : UiMessage;
    // 今後追加される非同期処理の結果はすべてここに派生型として追加する

    // UIスレッドだけが呼べる。型 T として積まれたメッセージの受け手を、今の Scope に足す
    public static void On<T>(Action<T> receive) where T : UiMessage;
}

public interface IUiDispatcher
{
    // どのスレッドからでも呼べる。キューへ積み、UIスレッドを起床させる。T はメッセージ自身の型
    void Post<T>(T message) where T : UiMessage;
}
```

**`UiMessage` の受け手（行 U1、Issue #866。Grill の 4 巡目でオーナーが決定、Issue #868）:** 受け手は型ごとに登録する（`UiMessage.On<T>`）。表は総称型の静的なクラス（`UiMessageReceivers<T>`）が型ごとに 1 つ持つ。`Post<T>` は、呼ばれた型 `T` の表の配り方をメッセージと一緒にキューへ積むので、取り出しは型から何も引かず、リフレクションも使わない。

- **型の一致:** 配り先は `T` で決まる。基底の型の変数を通して積むと基底の型の受け手に届いてしまうので、メッセージ自身の型が `T` でない `Post` は `ArgumentException` を投げる。積んだスレッドで、その場で分かる
- **寿命:** 受け手は、登録した時の Scope のものである。その Scope を捨てると表から外れる。Scope が無い所と Computed の計算の中では登録できない（`InvalidOperationException`）。Effect の中で登録した受け手は、Effect が走り直すたびに入れ替わる
- **配り方:** 1 つのメッセージは、その型の受け手すべてに、登録した順に渡る。受け手は自分の Scope を今の Scope として走る（入力のハンドラと同じ、§2.13）。メッセージ 1 つと、それを受ける受け手すべてで 1 つの `Batch` になる。配っている間に登録された受け手は、次のメッセージから受ける。受け手が投げた例外は `ErrorReporting` に出どころ `Message` で渡し、残りの受け手は受け取る（§2.2.2「未処理の例外の行き先」）
- **フレームワークの中の知らせ:** 画像のデコードやタイマーの知らせは `UiMessage` にせず、`SynchronizationContext.Post` で同じキューに積む。アプリの受け手と型を取り合わない

キューは `ConcurrentQueue`（複数ライター・単一リーダー）とする（S5）。読み手は UI スレッドのループだけで、`await` で待つ読み手がいないため、`Channel` の非同期の読み出しは要らない。メッセージと `await` の継続は同じキューに積み、積んだ順に実行する。投入後に §2.11 の起床機構（Windows なら `PostMessage(WM_NULL)`）を呼ぶ。`PostMessage` の `LPARAM` にマネージド参照を詰めない。起床機構はループの開始前（Windows では起床用のメッセージ専用ウィンドウを作る前）には何もしないので、ループは開始時に必ず1回キューを空にしてから最初の待機に入る。開始前に投入されたメッセージを取りこぼさないためである（S3 のレビュー）。

**`UiDispatcher.Current`（行 PL1、Grill の 5 巡目でオーナーが決定、Issue #872）:** UI スレッドのキュー（`UiDispatcher`）を引く入口を Core に置き、ホストが置く。行 PL1 の前は、Windows の `Win32MessageLoop.Dispatcher`（公開）とヘッドレスの `HeadlessSession.Dispatcher`（internal）が別々に持ち、OS によらないコードからは引けなかった。2 つは今も、ホストが取り出しと `SynchronizationContext` に使う具体の型として internal で残る（PR #903 でオーナーが決定）。ワーカーがメッセージを積む先（`IUiDispatcher.Post`。行 U1 で `Post<T>` になる）は、これで引く。行 U1 の受け手の登録（`UiMessage.On<T>`）は総称型の静的な表で、ディスパッチャを引かない。

```csharp
public sealed class UiDispatcher : IUiDispatcher
{
    public static IUiDispatcher Current { get; }                   // どのスレッドからでも読める。ホストが置く前は InvalidOperationException
    internal static IUiDispatcher? Exchange(IUiDispatcher? value); // ホストが置き、返った前の値を終わる時に戻す
}

// 値を持つ小さな型。静的な Current と Exchange は、プロセスに 1 つのこの型の物に任せる
internal sealed class CurrentDispatcher
{
    private IUiDispatcher? _value;

    public IUiDispatcher Value { get; }                      // Volatile.Read(ref _value)。null なら InvalidOperationException
    public IUiDispatcher? Exchange(IUiDispatcher? value);    // Interlocked.Exchange(ref _value, value) で置き換え、前の値を返す
}
```

- **置く所:** アプリのホスト（`IPlatformApp`、§6.0）は、作った時に自分のディスパッチャを置き、捨てる時に前の値に戻す。Windows のホスト（`Win32PlatformApp`）は、ループのディスパッチャ（`Win32MessageLoop.Dispatcher`）を、UI スレッドの `SynchronizationContext` と一緒に置く。`XylemApp.Run` はホストを窓より先に作って窓より後に捨てるので、返る時（例外で返る時も）に前の値に戻る。ホストは、作る途中で投げる時（UI スレッドでない時、OLE の初期化が投げた時）には、どちらもまだ置き換えていない。行 PL1 の実装の 2 つ目の PR では `XylemApp.Run` が置き、`IPlatformApp` が入る 3 つ目の PR でホストに移した（PR #903 でオーナーが決定）。ヘッドレス（`HeadlessSession`）は、UI スレッドを始めた時に置き、戻さない。UI スレッドはプロセスが終わるまで続くためである。`HeadlessApp` は置かず、セッションのものを使うので、続けて作る 2 つの `HeadlessApp` は同じディスパッチャに積む
- **前の値に戻す理由:** UI スレッドはプロセスに 1 つで（`UiThread`）、`XylemUI.Desktop.Tests` は本物の窓のループを、ヘッドレスの UI スレッドの上の作業の中で回す。戻さないと、本物の窓のテストの後に、ヘッドレスの作業が捨てたディスパッチャに積まれる（Issue #877 の Grill でオーナーが決定）
- **読む側:** ワーカーが `Post` するので、どのスレッドからでも読める。読むのは `Volatile.Read`、置き換えるのは `Interlocked.Exchange` である。読んだ時に置かれていたディスパッチャに積む
- **値の置き場所:** 値は小さな internal の型（`CurrentDispatcher`）が持ち、静的な `Current` と `Exchange` は、プロセスに 1 つのその物に任せる。テストはその型の物を作って確かめる。`XylemUI.Core.Tests` はプロセスの間ずっと `Current` を置いたままにするので、静的な `Current` で「置く前は投げる」を確かめると、テストの順に左右される
- **型:** `IUiDispatcher` を返す（PR #883 のレビューの後、Issue #877 の Grill でオーナーが決定）。具体の型 `UiDispatcher` を公開の静的なメンバーで返すと、どのワーカーからも `Drain` を呼べてしまうためである。Issue #877 の Grill で一度 `UiDispatcher` を返すと決めたが、それを改めた。取り出しと `SynchronizationContext` には、ホストが自分の作った `UiDispatcher` への参照を持って使う（`IPlatformApp.Dispatcher`）。`IUiDispatcher` は行 U1（PR #875）の形（`Post<T>`）のままで、この設計はメンバーを足さない。`DroppedMessageCount`（行 U1）は具体の型にあり、ホストとテストが読む
- **比べたもの:** Avalonia も、プラットフォームが UI スレッドのディスパッチャを差し込み（`Dispatcher.InitializeUIThreadDispatcher`、`src/Avalonia.Base/Threading/Dispatcher.ThreadStorage.cs` 82〜88 行目。Windows では `src/Windows/Avalonia.Win32/Win32Platform.cs` 86 行目）、静的な `Dispatcher.UIThread`（同 55〜69 行目）で引く。Avalonia は 2 度目の差し込みで `InvalidOperationException` を投げる（同 85〜86 行目）。ここは上の理由で、前の値に戻す

**取り出し（`UiDispatcher.Drain`、Core）:** UI スレッドだけが呼べる。呼んだ時点でキューにあった件数だけを実行し、実行中に積まれたもの（すぐ完了する `await` の継続など）は次の反復に回す。取り出しが終わらなくなるのを防ぐためである。`Drain()` は引数を取らない。ハンドラや継続が投げた例外は `ErrorReporting` に出どころ `Dispatch` で渡し、残りを続ける（§2.2.2「未処理の例外の行き先」。[実装の問い E10](https://github.com/YUKIKEDA/XylemUI/issues/1069#issuecomment-7438622558)）。同期描画（§2.11.1）の中では何もしない（`SynchronousRenderGuard.IsActive` なら 0 件）。Platform のループは、OS メッセージを処理した後、待機に入る前に毎回取り出す。

取り出すのはメインループだけなので、OS のモーダルループ（タイトルバーのドラッグ、リサイズ、システムメニュー、`MessageBox`）の間は、キューのメッセージも `await` の継続も止まり、モーダルループが終わってから実行される。起床のメッセージはメッセージ専用ウィンドウに送るので、モーダルループの間に捨てられることはない。

取り出したメッセージの型に、受け手が一度も登録されていなければ、不変条件違反（§0.1）にする。黙って捨てると取りこぼしに気づけないためである。受け手が登録された後ですべて外れた型のメッセージは、捨てて数える（`UiDispatcher.DroppedMessageCount`）。画面を閉じた後にワーカーの結果が届くのは普通のことで、落とす理由にならない（PR の Grill でオーナーが決定、Issue #866）。Flutter は dispose の後の `setState` をデバッグの assert にとどめ（`packages/flutter/lib/src/widgets/framework.dart` 1161〜1164 行目）、GPUI は捨てられた entity への更新を `Err` で返す（`WeakEntity::update`、`crates/gpui/src/app/entity_map.rs` 807〜811 行目）。「一度も登録されていない」は型ごとにプロセスで 1 つの状態である。

`ConcurrentQueue` は使い終わったセグメントを捨てるので、継続が続くと定常状態でもアロケーションが出る。この経路はフレーム経路ではないので Zero-Alloc の対象外とする。

**`Send` の扱い:** `SynchronizationContext.Send` は、UI スレッドからならその場で実行し、他のスレッドからならキューに積んで実行が終わるまで待つ。UI スレッドがループを回していない間（同期描画の最中や、ループの開始前）に他のスレッドから `Send` すると待ち続けるので、フレームワーク自身は `Send` を使わない。UI スレッドからの `Send` は同期描画の中でもその場で実行するので、「同期描画中はアプリのコールバックを実行しない」（§2.11.1）の例外になる。

- **ホストが終わった時（Issue #1163）:** ホストは、捨てる時に自分のディスパッチャを閉じる（`UiDispatcher.Close`）。待っている `Send` と、その後の `Send` は、`OperationCanceledException` を投げて終わり、コールバックは走らない。誰も取り出さないキューを、ワーカーが待ち続けないためである。ホストをもう一度作ると開く（`UiDispatcher.Open`）。ホストを作らずにループだけを回す時も、回っている間は開く。`Post` したものは、今までどおりキューに残る。Avalonia の `Send` も、ディスパッチャが終わった後は処理を中止にし、待つ側に取り消しの例外を投げる（12.1.4 の `Dispatcher.Invoke.cs` 399〜451 行目の `InvokeAsyncImpl` と、`DispatcherOperation.cs` 192・334 行目）
- **コールバックが投げた時:** 例外は `Send` を呼んだスレッドに渡す。不変条件の違反（§0.1）は、呼んだスレッドに渡した上で、UI スレッドの取り出しからも投げる。ワーカーだけに渡すと、UI スレッドが壊れた状態のまま続くためである

**async/await との統合（C# 版で追加）:** UI スレッドに独自の `SynchronizationContext` を設定する。`Post` / `Send` は上記のキューと同じ経路で UI スレッドへ継続を積み、起床させる。これにより、イベントハンドラ内の `await` の後の継続は自動的に UI スレッドで再開し、そのまま `Signal.Set` できる。継続とメッセージは、キューから取り出したとき1件ごとに暗黙の `Batch`（§2.2.1）で包む（S6a）。同期リサイズ描画パス（§2.11.1）の実行中は継続を取り出さない。

ワーカースレッドは`UiMessage`を生成してキューに投入するだけで、`UiTree`への参照自体を一切持たない設計とする。これにより「将来ワーカー対応する際に境界を作る」のではなく、最初から境界を守った実装しかできない構造にする。

**`UiMessage` の分け方（D3 の Grill、Issue #441）:** 領域（画像・ファイル・フォント）ごとの基底の型には分けない。分けても配り方は変わらず、比べた 3 つも作業の結果を領域の型に分けない（Avalonia の `Dispatcher.Post(Action)`、`src/Avalonia.Base/Threading/Dispatcher.Invoke.cs` 616 行目。GPUI の `ForegroundExecutor::spawn`、`crates/gpui/src/executor.rs` 354 行目）。1 つの基底の型は、作業のスレッドが `UiTree` をつかまない境界として残す。直すのは受け手で、今の 1 つの `MessageHandler` は、フレームワークの中の知らせ（フォントの読み込みなど）とアプリの知らせが取り合う。受け手は型ごとに登録する形（`On<T>`、総称型の静的な表で、リフレクションを使わない）にし、フレームワークの中の知らせは内部の作業として流す。行 U1 で入れる。

**S5（C# 版で検証済み、Issue #17）:** 4 つのワーカースレッドが 1,000 件ずつ同時に投函したメッセージは、すべて UI スレッドで、ワーカーごとの投函順に処理された。ループの開始前に投函したものは最初の反復（最初の待機の前）で処理され、ブロッキング待機中の投函は 1.4〜1.6 ms で処理された。UI スレッドで始めた `async` メソッドは、スレッドプールへの `await` と `Task.Yield` の後も UI スレッドで再開した。同期描画の中では取り出さず、描画の後のループで処理した。ハンドラが投げた例外は報告され、後続のメッセージは処理された。ワーカーの API（`IUiDispatcher.Post`）は Core の型を受け取らない。

**検証要件**: MoonBit 版では「C 側から MoonBit オブジェクトを GC ルートとして保持できるか」自体が未検証だった。.NET では GC の挙動（移動する・強参照があれば回収されない）が文書化されているため、この検証は不要になる。代わりに §10.5 の P0 スパイクで、NativeAOT ビルドの `[UnmanagedCallersOnly]` な `WndProc` から `NativeHandleTable` 経由でウィンドウオブジェクトを解決できること、GC を強制的に走らせても（`GC.Collect` + コンパクション）解決結果が正しいことを確認する。

### 2.13 開発者向けAPI

アプリとテーマの作者が書くのは、`Element` を返す C# のメソッドである。XAML・CSS・スタイル文字列は持たない。状態はメソッド内のローカル変数として `Signal.Create` で作る。ViewModel クラスも手動の `Dispose` も要らない。コンポーネント関数は初回に1度だけ実行され、以降は Signal を読んでいる箇所だけが更新される（§2.1）。

```csharp
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

static Element Counter()
{
    var count = Signal.Create(0);

    return Column(
        Text((ref text) => text.Write($"clicks: {count.Get()}")),
        Button("+1", () => count.Set(count.Get() + 1))
            .Padding(8)
            .Background(Color.FromRgb(0x3366CC))
            .Foreground(Color.FromRgb(0xFFFFFF))
            .CornerRadius(4)
            .Hovered(new PaintStyle { Background = Color.FromRgb(0x4477DD) })
            .Pressed(new PaintStyle { Background = Color.FromRgb(0x2255AA) }));
}

// アプリの入口（XylemUI.Desktop）
XylemApp.Run(Counter, new WindowOptions("Counter", 320, 200));
```

**テキストの更新:** `Text` は 3 つのオーバーロードを持つ。

```csharp
public static Element Text(string content);         // 変わらない文字
public static Element Text(Func<string> content);   // 簡便版。更新のたびに string を確保する
public static Element Text(TextBuilder content);    // 頻繁に変わるテキスト用。更新時に確保しない

public delegate void TextBuilder(ref NodeTextWriter text);

public struct NodeTextWriter { }   // 書いた文字と長さを持つ。書くのは下の拡張メソッド

public static class NodeTextWriterExtensions
{
    public static void Write(this ref NodeTextWriter writer, ReadOnlySpan<char> value);
    public static void Write<T>(this ref NodeTextWriter writer, T value) where T : ISpanFormattable;   // 数値などをボクシングせずに書く
    public static void Write(this ref NodeTextWriter writer,
        [InterpolatedStringHandlerArgument("writer")] ref NodeTextWriterHandler handler);           // $"..." を直接書く
}
```

- `TextBuilder` は、UI スレッドに 1 つの予備のバッファ（`TextContext`）へ書く。書き終えた内容が前回と同じなら、`ChangeKind.TextContent` の無効化をしない。違えば、ノードの char バッファ（`TextLeaf.Buffer`、§3.2「文字の葉」）と入れ替える（下の「`TextBuilder` の 2 点」）
- バッファは使い回し、足りないときだけ拡張する（`.cursor/rules/perf.mdc`）。ラムダの確保はノード作成時の1回だけで、更新時は確保しない
- `NodeTextWriterHandler` は補間文字列ハンドラ（`[InterpolatedStringHandler]`）で、各部分を `ISpanFormattable.TryFormat` でバッファに書く。ZString と同じ目的を、.NET 6 以降の標準の仕組みで実現する
- リッチテキスト（§4.8、D9 の Grill）: 書き手に、範囲の `Style`・`Link`・`Inline` を、今の `Write` と同じ拡張メソッドとして足す（行 T12・T13）。範囲は作業用の `TextRanges` に平らな並びとして書き、文字と同じく前回と比べ、違うときだけ無効化する
- 書き手の名前は `NodeTextWriter` にした。`TextWriter` は、implicit usings で見える `System.IO.TextWriter` とぶつかり、`(ref TextWriter text) =>` と書くと CS0104 になる（V1d の実装で見つけ、オーナーが決定。§8.9 の `EventHandler<TEvent>` を `PointerHandler` にしたのと同じ理由）。C# 14 では型を書かずに `(ref text) =>` と書ける
- 書き込み中に Signal を読むと依存が登録される（`Func<string>` 版と同じ）
- テキスト更新を Zero-Alloc ゲート（§11.3）のシナリオに入れるかは、シェーピング側の確保を S8 で測ってから決める。S8a の計測では、同じ文字列のシェーピングとキャッシュ済みのグリフのアトラスの引き当ては、定常状態で 0 バイト（Debug・Release、1,000 回）だった。シナリオに入れられる条件は満たしている。入れるかは Zero-Alloc ゲートを作る P02a（`XylemUI.Testing`）で決める

**スタイルのメソッドチェーン:** `.Padding()` / `.Background()` / `.CornerRadius()` 等は `Element`（`NodeHandle` を包む struct）の拡張メソッドとする。各メソッドはアリーナ上のノードのスタイルへ直接書き込み、同じ `Element` を返す。中間のスタイルオブジェクトは作らないので、チェーンはアロケーションを発生させない。レイアウトの値の setter（`Width`・`Height`・`WidthFraction`・`HeightFraction`・`MinWidth`・`MinHeight`・`MaxWidth`・`MaxHeight`・`Padding`・`Margin`・`Absolute`・`Pinned`・`Gap`・`GridColumn`・`GridRow`・`AutoFlow`・`AutoColumns`・`AutoRows`・`Border`・`Overflow`）は、値をデリゲートに包まずに受け取り、ノードの今の値と欄ごとに比べる。等しければ何もしない。スタイルを書かず、レイアウトの印も付けず、割り当てもしない（Issue #1559）。違う時だけ、木の 1 つの setter（`UiTree.SetStyle`）に新しいスタイルを渡し、はみ出しの行の確かめと、親の流れの外の子の数の更新は、そこで今までどおりに行う。Signal を受け取るオーバーロード（`.Background(IReadOnlySignal<Paint>)`）は Binding 層（§2.4）に繋ぎ、該当する `ChangeKind` で無効化する。

**部品の API（V1d の Grill でオーナーが決定、Issue #335）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。以下、Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/` から、GPUI は `crates/` から書く。

```csharp
// Core（名前空間 XylemUI）。木とノードの組。default は何も指さない
public readonly struct Element
{
    internal UiTree Tree { get; }
    internal NodeHandle Node { get; }
}

// using static XylemUI.Elements; で Column(...) と書く
public static class Elements
{
    public static Element Box();                                     // 子を持たない箱
    public static Element Box(Element child);
    public static Element Column(params ReadOnlySpan<Element> children);   // 縦に並べる（Flex の column）
    public static Element Row(params ReadOnlySpan<Element> children);      // 横に並べる（Flex の row）
    public static Element Text(string content);
    public static Element Text(Func<string> content);                // 読んだ Signal が変わるたびに書き直す（string を確保する）
    public static Element Text(TextBuilder content);                 // 同じ。確保しない
    public static Element ScrollView(Element child, ScrollState? state = null);   // 縦にスクロールする箱（V2、§3.4.1）
    public static Element Show(IReadOnlySignal<bool> when, Func<Element> render, Func<Element>? fallback = null, ShowMotion? motion = null);   // V3（§2.7）、motion は AN1（§2.14）
}

// メソッドチェーン。どれもその木の setter に直接書き、同じ Element を返す。長さは論理画素
public static class ElementExtensions
{
    // layout（ChangeKind.Size）
    public static Element Width(this Element e, float width);
    public static Element Height(this Element e, float height);
    public static Element WidthFraction(this Element e, float fraction);    // 親の内容の箱の幅の割合。1 で親いっぱい（行 TH1）
    public static Element HeightFraction(this Element e, float fraction);   // 親の内容の箱の高さの割合（行 TH1）
    public static Element MinWidth(this Element e, float width);            // 枠の箱の最小の幅（行 TH1）
    public static Element MinHeight(this Element e, float height);          // 枠の箱の最小の高さ（行 B2a）
    public static Element MaxWidth(this Element e, float width);            // 枠の箱の最大の幅（行 B11、§13.1「そのほかの組」）
    public static Element MaxHeight(this Element e, float height);          // 枠の箱の最大の高さ（行 B11）
    public static Element Padding(this Element e, float all);
    public static Element Padding(this Element e, float horizontal, float vertical);
    public static Element Padding(this Element e, float left, float top, float right, float bottom);   // 行 B1（下の「辺ごとの枠と余白」）
    // 始まりと終わりで書く PaddingDirectional・MarginDirectional・AbsoluteDirectional と、向きを付ける Direction は行 P03b（§3.5）
    public static Element Margin(this Element e, float all);                // 枠の箱の外の余白。負の値を許す（行 B11）
    public static Element Margin(this Element e, float horizontal, float vertical);
    public static Element Margin(this Element e, float left, float top, float right, float bottom);
    public static Element Absolute(this Element e, float? left = null, float? top = null, float? right = null, float? bottom = null);   // 行 B11。親の並びから外し、与えた辺に置く。null の辺は auto。Pinned の印は外す（後に呼んだ方が勝つ。Issue #1574。オーナーが決定、PR #1591 のコメント 7959378142）
    public static Element Reverse(this Element e);                          // 行 B11。Row と Column の並びを逆にする。ほかの要素では投げる
    public static Element Gap(this Element e, float gap);
    public static Element FlexGrow(this Element e, float grow);              // 行 L18。Flex の子が主軸の空きを取る比（CSS の flex-grow）。既定 0。下の「伸び縮み」
    public static Element FlexShrink(this Element e, float shrink);          // 行 L18。入りきらない時に縮む比（flex-shrink）。既定 1、0 で縮めない
    public static Element FlexBasis(this Element e, float? basis);           // 行 L18。主軸の仮の大きさ（flex-basis）の論理画素。null（既定）は auto
    public static Element Flex(this Element e, float grow);                  // 行 L18。grow を grow、shrink を 1、basis を 0 にまとめて書く（CSS の flex: n）
    public static Element JustifyContent(this Element e, JustifyContent value, OverflowAlignment overflow = OverflowAlignment.Default);   // P02h1。Flex と Grid の容器だけ（下の「容器の揃え」）。overflow は P02h
    public static Element AlignItems(this Element e, AlignItems value, OverflowAlignment overflow = OverflowAlignment.Default);           // P02h1。Flex と Grid の容器だけ。overflow は P02h
    public static Element AlignContent(this Element e, JustifyContent value, OverflowAlignment overflow = OverflowAlignment.Default);     // P02h。Flex・Grid・Block の容器だけ（下の「子の揃え、段の揃え、はみ出した時」）
    public static Element JustifyItems(this Element e, AlignItems value, OverflowAlignment overflow = OverflowAlignment.Default);         // P02h。Grid と Block の容器だけ
    public static Element AlignSelf(this Element e, AlignItems? value, OverflowAlignment overflow = OverflowAlignment.Default);           // P02h。どの要素にも。null は親の AlignItems に従う
    public static Element JustifySelf(this Element e, AlignItems? value, OverflowAlignment overflow = OverflowAlignment.Default);         // P02h。どの要素にも。null は親の JustifyItems に従う
    public static Element Border(this Element e, float width, Paint paint);
    // 文字のスタイル（行 TS1、下の「容器が渡す文字のスタイル」）。どの要素にも呼べる。文字の葉には自分の値、
    // ほかの要素には下の文字の葉の既定として書く。変わった文字の葉だけを ChangeKind.Font で印す
    public static Element FontSize(this Element e, float size);              // 論理画素。有限で 0 より大きい
    public static Element FontWeight(this Element e, FontWeight value);
    public static Element FontSlant(this Element e, FontSlant value);
    public static Element FontStretch(this Element e, FontStretch value);
    public static Element FontFamily(this Element e, string? family);        // null は OS の UI のフォント（§4.5）
    public static Element LineHeight(this Element e, float height);          // 論理画素。有限で 0 より大きい
    public static Element TextScaling(this Element e, bool enabled);         // 行 AX11（§4.17）。false で下の文字を OS の文字の大きさで伸ばさない
    public static Element MaxTextScale(this Element e, float max);           // 行 AX11（§4.17）。下の文字を、元の大きさの max 倍までにする
    public static Element TextAlignment(this Element e, TextAlignment value); // 行の揃え方（§4.12、Issue #1527）。Start（既定）・Center・End。Justify は行 T19 で足す
    public static Element TextTrimming(this Element e, TextTrimming value, int maxLines = 1); // 省略記号で切る（§4.13、行 T17）。None（既定）・End・Start・Middle
    public static Element TextTrimmed(this Element e, TextTrimmedState state); // 部分木の文字が切れたかを読む状態を付ける（§4.13）
    public static Element Language(this Element e, TextLanguage language);   // 文字の葉だけ（言語は Reactive Context で渡す、§4.11）
    // 見た目（ChangeKind.Color）
    public static Element Background(this Element e, Paint paint);
    public static Element Background(this Element e, IReadOnlySignal<Paint> paint);
    public static Element CornerRadius(this Element e, float radius);
    public static Element Shadow(this Element e, BoxShadow shadow);
    public static Element Foreground(this Element e, Color color);
    public static Element Foreground(this Element e, IReadOnlySignal<Color> color);
    public static Element Opacity(this Element e, float opacity);
    public static Element Transform(this Element e, Matrix3x2 transform);
    // R11。border box の左上から角丸の矩形（円を含む）を抜く。自分と部分木を切り、当たりも切る（ChangeKind.Clip、§5.0「抜く切り抜き」）
    public static Element ClipOut(this Element e, float x, float y, float width, float height, CornerRadii radii);
    public static Element Hovered(this Element e, PaintStyle style);
    public static Element Pressed(this Element e, PaintStyle style);
    public static Element Focused(this Element e, PaintStyle style);        // K1（§7「キーの入力とフォーカス」）
    public static Element FocusVisible(this Element e, PaintStyle style);   // K1。フォーカスしていて、最後の入力がキーボード
    public static Element FocusWithin(this Element e, PaintStyle style);    // K1。自分か子孫がフォーカスしている
    public static Element Disabled(this Element e, PaintStyle style);       // K1。自分か祖先が Disabled
    public static Element Open(this Element e, PaintStyle style);           // P02d4。開いているポップアップのアンカー（§7.3）
    public static Element DragOver(this Element e, PaintStyle style);       // DD1。受けるドラッグが上にあるドロップ先（§7）
    public static Element StateGroup(this Element e, StateGroup group);     // P02d5。親の状態に従う子の見た目の印（下の「親の状態に従う子の見た目」）
    public static Element GroupHovered(this Element e, StateGroup group, PaintStyle style); // P02d5。GroupPressed など 9 つ（同じ所）
    public static Element Draw(this Element e, DrawFunc draw);
    // 入力
    public static Element Cursor(this Element e, CursorKind cursor);
    public static Element BlocksPointer(this Element e);
    public static Element HitTestVisible(this Element e, bool visible);   // P02d。false で部分木がヒット領域を書かない（§7.3）
    // ポップアップ（P02d、§7.3）。isOpen が true の間、開いた側の子の Scope で render を走らせ、別の描画ルートに出す
    public static Element Popup(this Element anchor, Signal<bool> isOpen, Func<Element> render, PopupOptions? options = null);
    // キーボードとフォーカス（K1、§7「キーの入力とフォーカス」）
    public static Element Focusable(this Element e, bool focusable = true);
    public static Element TabIndex(this Element e, int index);                       // 既定 0。小さい値が先、同じ値は木の順
    public static Element Disabled(this Element e, bool disabled = true);            // 子孫に受け継ぐ
    public static Element Disabled(this Element e, IReadOnlySignal<bool> disabled);
    public static Element On(this Element e, KeyEventKind kind, EventPhase phase, KeyHandler handler);
    public static Element On(this Element e, FocusEventKind kind, EventPhase phase, FocusHandler handler);
    public static Element OnTextInput(this Element e, EventPhase phase, TextInputHandler handler);    // P02b（§4.9）
    public static Element KeepsFocusOnPress(this Element e, bool keeps = true);                      // P02b。押してもフォーカスを移さない（§4.9）
    public static Element Unselectable(this Element e);                                              // P02b2。子孫の文字を領域の選択に加えない（§4.10）
    public static bool Focus(this Element e);                                        // フォーカスできなければ false
    public static IReadOnlySignal<bool> IsFocused(this Element e);                   // Focused の擬似状態と同じ
    // アニメーション（AN1、§2.14）。描画の値のプロパティだけ（NodeProperties の描画の値）。変わると今の値から補間する
    public static Element Transition<T>(this Element e, NodeProperty<T> property, TimeSpan duration, Curve? curve = null);
    // テスト（P02a、§12.5「鍵」）。付けたノードだけを持つ表に入れる。どのノードにも付けられる
    public static Element TestId(this Element e, string id);
    // スクロール（V2、§3.4.1「スクロールする箱」）
    public static Element Overflow(this Element e, Overflow x, Overflow y);   // layout（ChangeKind.Size）
    public static Element ScrollState(this Element e, ScrollState state);
    public static Element OnClick(this Element e, Action handler);
    public static Element On(this Element e, PointerEventKind kind, EventPhase phase, PointerHandler handler);
    // 一覧（V3、§2.7）。e は子を持たない箱で、その子を For が決める
    public static Element For<T, TKey>(this Element e, IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> render) where TKey : notnull;
    public static Element For<T, TKey>(this Element e, IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key,
        Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element> render) where TKey : notnull;
    // Signal とノードをつなぐ 1 つの経路（§2.4）。上の Signal を受ける多重定義はこれを呼ぶ
    public static Element Bind<T>(this Element e, NodeProperty<T> property, IReadOnlySignal<T> value);
}

// アニメーション（AN1、§2.14）。値をシグナルで出す
public sealed class Animation
{
    public static Animation Create(TimeSpan duration, Curve? curve = null, float value = 0);   // 今の Scope が持つ
    public IReadOnlySignal<float> Value { get; }
    public bool IsAnimating { get; }
    public void Forward();                                                   // 1 へ。長さは残りの距離の分（Flutter の forward）
    public void Reverse();                                                   // 0 へ
    public void AnimateTo(float target, TimeSpan? duration = null, Curve? curve = null);
    public void Set(float value);                                            // すぐ設定して止める（指で追う）
    public void Fling(float velocity, Spring? spring = null);                 // 速度 ≥ 0 なら 1 へ、< 0 なら 0 へ
    public void SpringTo(float target, Spring? spring = null);                // 今の位置と速度から
    public void Stop();
}

public readonly record struct Spring(float Stiffness, float Damping, float Mass = 1);   // Default は臨界減衰、stiffness 300。止まれないバネは例外

public sealed class Curve
{
    public static Curve CubicBezier(float x1, float y1, float x2, float y2);
    public static Curve Linear { get; }   // Ease、EaseIn、EaseOut、EaseInOut、DecelerateMid も
    public float Transform(float progress);
}

public sealed class ShowMotion
{
    public static ShowMotion Fade(TimeSpan duration, Curve? curve = null);
    public static ShowMotion FadeSlide(float dx, float dy, TimeSpan duration, Curve? curve = null);
    // 行 B7 で足した（PR #1414。§2.14「`ShowMotion` を広げる」。PR #1409 の問い 1 で決定）
    public static ShowMotion FadeSlideBySize(float fx, float fy, TimeSpan duration, Curve? curve = null);   // ずれを部分の大きさの割合で
    public ShowMotion Scale(float outScale);                    // 外にある時の大きさ
    public ShowMotion Exit(TimeSpan duration, Curve curve);     // 出の時間と曲線。無ければ入りと同じ
    public ShowMotion WithoutExit();                            // 出を動かさず、すぐ消す
}

// XylemUI.Primitives（見た目のない部品、§13.1）。名前空間 XylemUI.Primitives、using static XylemUI.Primitives.Primitive;
public static class Primitive
{
    public static Element Button(Element content, Action onClick);   // フォーカスでき、Enter と Space で Click（K1）
    public static Element Button(string label, Action onClick);   // Button(Text(label), onClick)
    public static Element TextField(Signal<string> text, TextFieldOptions? options = null);   // P02b（§4.9）
    public static Element SelectionArea(Element child, SelectionAreaOptions? options = null);   // P02b2。中の文字の葉をまたいで選ぶ（§4.10）
    public static Element Menu(this Element anchor, Signal<bool> isOpen, Func<Element> panel, MenuOptions? options = null);   // P02d（§13.1）
    public static Element MenuItem(Element content, Action onSelect, bool enabled = true);
    public static Element SubmenuItem(Element content, Func<Element> panel, bool enabled = true);
    public static Element ContextMenu(this Element target, Func<Element> panel);   // 右ボタンの Up、Shift+F10、アプリケーションキー
    public static Element Dialog(Signal<bool> isOpen, Func<Element> content, DialogOptions? options = null);   // モーダル
}

// XylemUI.Desktop（OS によらない起動。OS のホストはビルド時に RID で選ぶ、§6.0）
public static class XylemApp
{
    public static int Run(Func<Element> root, WindowOptions? options = null);   // 最後のウィンドウを閉じたら戻る
    // 行 MW1 で OpenWindow・Windows・Quit と AppOptions（終わり方のモード）を足した（§6.0.1「API」）
}

public sealed record WindowOptions(string Title = "XylemUI", float Width = 800, float Height = 600);   // 論理画素。行 MW1 で Core へ移した（§6.0.1）
```

- **部品の置き場所:** Core には `Element` と、並べ方と文字の要素（`Box`・`Column`・`Row`・`Text`）だけを置き、ボタンは `XylemUI.Primitives` に置く（§2.9.1）。比べた 3 つも、並べ方と文字の要素は土台の層にあり、ボタンはその上の層にある
  - Flutter: `Column` と `Row` は `widgets/basic.dart`（`Flex` は 5294 行目、`Row` は 5695 行目、`Column` は 5887 行目）、`Text` は `widgets/text.dart` 497 行目にある。widgets の層にボタンは無い。押せるものは `GestureDetector`（`widgets/gesture_detector.dart` 223 行目）と `Listener`・`MouseRegion`（`widgets/basic.dart` 7146・7288 行目）を組んで作る。ボタンは material（`material/button_style_button.dart` 75 行目）と cupertino（`cupertino/button.dart` 71 行目）にある
  - GPUI: core の要素は `div`・`text`・`canvas` などで（`gpui/src/elements/mod.rs` 1〜27 行目）、ボタンは Zed の `ui` crate にある（`ui/src/components/button/button_like.rs` 751〜900 行目）
  - Avalonia: `StackPanel`・`TextBlock`・`Button` はどれも Avalonia.Controls にある（`Avalonia.Controls/StackPanel.cs` 19 行目、`TextBlock.cs` 19 行目、`Button.cs` 36 行目）。`Button` の見た目はすべてテーマから来て、テーマが無ければ何も描かない（`Avalonia.Controls/Primitives/TemplatedControl.cs` 306〜343 行目、テーマは `Avalonia.Themes.Fluent/Controls/Button.xaml` 13〜95 行目）
  - V1 の `Button` は、押せることと押した状態だけを持つ。Click のハンドラ（`OnClick`）、Pressed の擬似状態（V1c）、ヒット領域を持つ `Box` で、背景も文字の色も付けない。見た目はアプリかテーマ（§13.2）が、メソッドチェーンで付ける。K1 で、フォーカスできることと、キーボードでの Click（Enter と Space）を足す（§7「キーの入力とフォーカス」の「ボタンのキー」）
- **名前空間 `XylemUI.*` の中から `Text` を呼ぶ:** `XylemUI.Primitives` などの名前空間の中では、`using static XylemUI.Elements;` の `Text(...)` より名前空間 `XylemUI.Text` が先に見つかり、CS0118 になる。アプリの名前空間（`Counter` など）では起きない。`XylemUI.*` の中のコード（部品・テーマ・テスト）は `Elements.Text(...)` と書く（V1d の実装で、オーナーが決定。`docs/conventions.md`）。この CS0118 を `Elements.Text(...)` に直す提案は、`XylemUI.Analyzers.CodeFixes` が出す（§2.2「アナライザー」、行 A1）
- **部品の関数が木を見つける方法:** 部品の関数は引数を取らない（上の `Counter`）。ウィンドウの host（`XylemApp.Run`）が根の関数を呼んでいる間だけ、その窓を UI スレッドの「今の窓」（`UiWindow.Current`）にする（Scope の「今の Scope」と同じ形、§2.3）。`Elements` の関数は、アプリの木に、今の窓のノードを作る（§2.7「アプリで 1 つの木」）。今の窓が無い所（根の関数の外、ハンドラの中）で作ると `InvalidOperationException` を投げる。後でノードを作る `Show` と `For`（§2.7）は、その時に今の窓を立て直す。Flutter は `BuildContext`（`widgets/framework.dart` 2308 行目。中身は `Element` で 3570 行目）を、GPUI は `window` と `cx` を、どの描く関数とハンドラにも引数で渡す（`gpui/src/element.rs` 164〜167 行目）。Avalonia は、木の外で作った部品を、根に付いた親に足したときに付ける（`Avalonia.Base/Visual.cs` 715〜737 行目）。引数で渡す形は §2.13 の書き方を変えるので、採らない
- **`Element`:** 木とノードの組で、ウィンドウが複数あってもどの木のノードかが分かる。`Foreground` は、文字の葉には自分の色（`SetTextColor`、`TextLeaf.Color`）として、ほかのノードには子孫に渡す色（`SetForeground`、`NodeVisual.Foreground`）として書く。1 万行の文字の葉が `NodeVisual` を持たずに済む（§5.0「文字の色」）。`Border(width, paint)` は、幅を `LayoutStyle.Border`（`ChangeKind.Size`）に、塗りを `SetBorderPaint`（`ChangeKind.Color`）に書く（§2.4 の対応表、§5.0「枠線の幅」）。メソッドチェーンは中間の値を作らず、割り当てない。Signal を受ける多重定義だけが Effect を 1 つ作る
- **割合の幅と高さ（行 TH1。Core の内部を Theme.Fluent に見せず、公開の API として足すことは Issue #907 でオーナーが決定）:** `WidthFraction(fraction)` と `HeightFraction(fraction)` は、ノードの枠の箱の幅と高さを、親の内容の箱の幅と高さの割合で決める（CSS の百分率の `width` と `height`。`LayoutStyle.Width`・`Height` に `Length.Percent(fraction)` を書く、`ChangeKind.Size`）。1 で親いっぱい、0.5 で半分で、親の大きさが変わると付いていく。割合で決まるのはノード自身の余白と枠を含む枠の箱で、余白と枠は割合の外に足さない。割合の元は親の内容の箱（親の枠の箱から親の余白と枠を引いたもの）である。高さの割合は、親の高さが定まっている時だけ効く。親の高さが auto なら、高さの割合は効かず、ノードの高さは中身から決まる（CSS と同じ。`src/XylemUI.Core/Layout/LayoutEngine.Block.cs` 44〜46 行目が、子の割合の元を内容の箱にし、高さは定まっている時だけ元にする。Taffy の Chrome の fixture `block_percentage_height_with_min_height_parent`（`tests/XylemUI.Core.Tests/Fixtures/Taffy/block.xml`）も、高さを持たず `min-height` だけを持つ親の下の 50% の子を、中身の 20 にする。PR #950 のレビューの指摘）。親の幅が中身で決まる時（`Row` の子で幅を持たない箱など）は、親の幅を求める間、幅の割合の子は幅が auto の子として中身の幅で数え、親の幅が決まった後で、その内容の箱の幅の割合になる（CSS と同じ。140 の中身を持つ 0.5 の子は、親を 140 にして、自分は 70 になる。`ElementsTests.WidthFraction_UnderAParentSizedByItsContent_CountsAsAutoAndThenResolves`）。`fraction` は有限で 0 以上で、負、NaN、無限大は、`Width` と同じく `ArgumentOutOfRangeException` を投げる。1 を超える値は通す。CSS の百分率も 100% を超えてよく、zed も値を確かめない（下の `relative`）。Flutter 3.47.8 の `FractionallySizedBox` も、親から来た最大の幅と高さに `widthFactor`・`heightFactor` を掛け、負だけを断って 1 を超える値は通す（`packages/flutter/lib/src/widgets/basic.dart` 3254 行目のクラス、3265〜3266 行目の `assert`、3277 行目の `widthFactor`）。親いっぱいは `SizedBox.expand`（同 2780〜2782 行目）でも書ける。Avalonia 12.1.4 には割合の大きさが無く、親いっぱいは揃えの `Stretch` で書く（`src/Avalonia.Base/Layout/Layoutable.cs` 121〜122 行目の `HorizontalAlignmentProperty`、702〜710 行目で `Stretch` でない時だけ望む大きさに縮める）。テーマの根の箱（§13.2「根の箱」）が窓いっぱいになるために足した。それまで公開の API に割合の大きさが無く、Theme.Fluent が Core の内部（`LayoutStyle` と `Length.Percent`）を使うことになるからである
  - **名前:** zed（GPUI）は、親の大きさの割合を `relative(fraction)` で作り、`DefiniteLength::Fraction` を返す（zed v1.25.3 の `crates/gpui/src/geometry.rs` 3717〜3719 行目）。親いっぱいは `Size::full()` で、幅と高さを `relative(1.)` にする（同じファイルの 677〜682 行目）。要素には `.w(relative(x))` と `.w_full()` で書く（`crates/gpui/examples/animation.rs` 200 行目と 83 行目）。XylemUI は、引数の意味が名前で分かるように `Fraction` を名前に入れる。`Percent` にしないのは、公開の `Track.Percent(percent)` が 50 を半分とする百分率を受けるからで（`src/XylemUI.Core/Layout/GridTracks.cs` 258 行目）、`WidthPercent(0.5f)` は 0.5% と読める。`w_full` に当たる `WidthFull()` は足さない。`WidthFraction(1)` と同じだからである
- **最小の幅（行 TH1。PR #950 のレビューの指摘で入れたボタンの最小の幅のため。上の「割合の幅と高さ」と同じく公開の API にしたのは、実装した側の判断である）:** `MinWidth(width)` は、ノードの枠の箱の最小の幅を論理画素で決める（CSS の `min-width`。`LayoutStyle.MinWidth` に `Length.Px(width)` を書く、`ChangeKind.Size`）。中身や `Width` で決まる幅がこれより狭ければ、この幅になり、広ければそのままである。`width` は有限で 0 以上で、負、NaN、無限大は、`Width` と同じく `ArgumentOutOfRangeException` を投げる。Theme.Fluent のボタンの最小の幅 96（§13.2「TH1 のボタンの値」）のために足した
- **最小の高さ（行 B2a。PR #1143 の問い 2 で、2026-12-07 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1143#issuecomment-7474115400 ）:** `MinHeight(height)` は `MinWidth` と対で、ノードの枠の箱の最小の高さを論理画素で決める（CSS の `min-height`。`LayoutStyle.MinHeight` に `Length.Px(height)` を書く、`ChangeKind.Size`）。中身や `Height` で決まる高さがこれより低ければ、この高さになり、高ければそのままである。`height` の確かめと例外は `MinWidth` と同じである。Theme.Fluent の縦のスライダーの溝とつまみ（Dial）の面のために足した（§13.1「選ぶ組」の「テーマ」）。CSS は `min-width` と `min-height` を、Flutter の `BoxConstraints` は `minWidth` と `minHeight` を、Avalonia の `Layoutable` は `MinWidth` と `MinHeight` を対で持つ
- **辺ごとの枠と余白、角ごとの角丸（行 B1）:** `Border(BorderWidths widths, Paint paint)` は枠の幅を辺ごとに、`CornerRadius(CornerRadii radii)` は角丸を角ごとに、`Padding(left, top, right, bottom)` は余白を辺ごとに書く。ButtonGroup・SegmentedButton・SplitButton で、つながる所の角を四角にし、間の枠を 1 本にするために足した（行 B1 の 5 本目の問い 5、オーナーが決定、2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091。採らなかった案は Core の internal を Theme.Fluent に見せる形で、`docs/design-decisions.md`「ボタン（行 B1）」）。`Padding` の 4 つの値の多重定義は、CompoundButton の上下で違う余白（Fluent v9 の medium で 14 と 16）のために同じ PR で足し、オーナーが推奨のとおり公開のままにすると決めた（2026-12-05、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7438907091）。Avalonia の `Thickness(left, top, right, bottom)`、Flutter の `EdgeInsets.fromLTRB`、GPUI の辺ごとの `pt`・`pr`・`pb`・`pl` と同じく、辺ごとの余白はアプリにも要る。どれも負、NaN、無限大の値は、今の `Border(float, Paint)` と `Padding(float)` と同じく `ArgumentOutOfRangeException` を投げる
- **容器の揃え（行 P02h1、Issue #952 でオーナーが決定）:** `.JustifyContent(value)` は容器の `justify-content` を、`.AlignItems(value)` は容器の `align-items` を書く。書く先は、要素の layout の `FlexProps` か `GridProps` の同じ名前の欄で（§3.2）、`ChangeKind.Size` で無効化する。中央に寄せるには `Row(…).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.Center)` と書く
  - Flex の容器（`Row`・`Column`）では、`JustifyContent` は行の中の余った空きを主軸に沿って配り、`AlignItems` は子を行の交差軸に置く。Grid の容器では、`JustifyContent` はトラック全体（列の並び）を内容の箱の横に揃え、`AlignItems` は子をセルの中で縦に揃える。どちらの容器でも、子が自分の `AlignSelf` を持てばそちらが勝つ（§3.2 の `LayoutStyle`。`AlignSelf` の公開の口は行 P02h）。既定は `Normal` で、各値の意味と容器ごとの既定の動きは §3.2 の `FlexProps`・`GridProps` の欄のとおり（CSS と同じ）である。Flex の `Normal` は、`JustifyContent` では `FlexStart`、`AlignItems` では `Stretch` と同じに動く。Grid の `Normal` は、`JustifyContent` では `auto` のトラックを伸ばし、`AlignItems` では高さを持たない子をセルの高さに伸ばす（§3.2、§3.3「移植の元」）
  - 値の型は、新しく足す公開の enum の `JustifyContent` と `AlignItems` である（Issue #952 でオーナーが決定）。欄の型は内部の `ContentAlignment` と `ItemAlignment`（キーワードと `safe` の組）のままで、メソッドは `JustifyContent` を `ContentAlignment` に、`AlignItems` を `ItemAlignment` に、どちらも `Safe = false` で写して書く（§3.2）。今の内部の record struct の名前 `AlignContent` と `AlignItems` は、公開の enum とぶつかるので、実装の PR でこの 2 つの名前に変える。新しい名前は、CSS の性質の名前（公開の enum）と並べた時に、何を揃える値か（子の置き場所か、空きの配り方か）で読み分けられるようにした。`JustifyContent` は `Normal`・`Start`・`End`・`FlexStart`・`FlexEnd`・`Center`・`Stretch`・`SpaceBetween`・`SpaceAround`・`SpaceEvenly`、`AlignItems` は `Normal`・`Start`・`End`・`FlexStart`・`FlexEnd`・`Center`・`Baseline`・`Stretch` を持つ。値と順は、内部の `AlignContentKeyword` と `AlignItemsKeyword` と同じである。メソッドと型は同じ名前のままにする。呼ぶ側は `element.AlignItems(AlignItems.Center)` と書けるが、`ElementExtensions` の中では、修飾しない `AlignItems.Center` がメソッドの名前に結び付いて CS0119 になるので、クラスの中では型を名前空間から書く（scratch のプロジェクトでコンパイルして確かめた。Issue #952 でオーナーが決定）
  - あふれたときの揃え方（§3.2 の `safe`）は付けず、unsafe（CSS の既定）で書く。`safe` を付ける 2 つ目の引数は行 P02h で足した（下の「子の揃え、段の揃え、はみ出した時」）
  - Flex でも Grid でもない要素（`Box` などの Block の要素、仮想化した並び、文字の葉）に呼ぶと、Flex と Grid の容器にだけ効くと名指す `InvalidOperationException` を投げる。`Gap` が並べる容器でない要素で投げるのと同じ形である（`FontSize` も文字の葉でない要素で投げていたが、行 TS1 でどの要素にも呼べるようにした。下の「容器が渡す文字のスタイル」）
  - UI スレッドから呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12）。`Gap` などと同じく `UiThreadOnly` を付ける（§2.2「UI スレッド専用の属性」）
  - 名前は CSS と §3.2 の欄の名前にした。GPUI（zed v1.25.3）も CSS の名前の要素のメソッドで書く（`crates/gpui/src/styled.rs` 385 行目の `justify_center`、301 行目の `items_center`）。Flutter は `Row` と `Column` の引数 `mainAxisAlignment`・`crossAxisAlignment` で受け、値は `MainAxisAlignment` と `CrossAxisAlignment` である（Flutter 3.47.8 の `packages/flutter/lib/src/rendering/flex.dart` 195・276 行目）。XylemUI の `Row` と `Column` は子だけを受け（上の「子の渡し方」）、見た目と並べ方はメソッドチェーンで付けるので、引数の形は採らない。Avalonia は、子の側の `HorizontalAlignment`・`VerticalAlignment` で揃える（Avalonia 12.1.4 の `src/Avalonia.Base/Layout/Layoutable.cs`）。子の側の揃えは CSS の `justify-self`・`align-self` に当たり、行 P02h で足す
  - この 2 つを先に分けた理由: 行 TH1 の `Fluent.Button` は、最小の幅 96 の中で中身を中央に置く。中身を 1fr・auto・1fr の Grid で包むと、ボタンを使うアプリが NativeAOT で 114,936 バイト（マップの値。Grid の layout のコード）大きくなった（PR #950）。Flex の layout のコードはどのアプリにもあるので、`Row` で包んで揃えれば、この増分は出ない（Issue #952）。ただし、この 2 つのメソッドと `Gap` は、容器の種類を型で見分けて新しい layout を作る共通の 1 つのメソッドで書くと、Grid の layout を作る式が入るので、Grid を作らないアプリにも NativeAOT が Grid の layout のコードを残す。実装の下書きで測ると、`Row` で包んでも 115,200 バイト（実行ファイル）増え、そのうち Grid の layout が大半だった。そこで、書き換えは `LayoutAlgorithm` の仮想メソッド（容器の種類ごとに上書きする）にし、アプリが作らない容器の型のコードは落ちるようにする。直した後は、`Fluent.Button` の増分は 14,848 バイトだった（PR #950、Issue #952）（`docs/benchmarks/p02h1-alignment-size.md`）。`AlignContent`・`JustifyItems`・`JustifySelf`・`AlignSelf` と Block の揃えは、行 P02h に残す
- **子の揃え、段の揃え、はみ出した時（行 P02h。Grill で、2026-12-22 にオーナーが問い 1〜10 をすべて推奨のとおりに決定。問い 1〜8 は [Issue #1563 の本文](https://github.com/YUKIKEDA/XylemUI/issues/1563)、問い 9・10 は [Issue #1563 のコメント 7949019506](https://github.com/YUKIKEDA/XylemUI/issues/1563#issuecomment-7949019506)）:** 揃えの残りの 4 つの欄と、CSS の `safe` を公開する。下では、決まった項に「問い N で決定」と書く。エンジンの計算はどれも済んでいて（`LayoutEngine.Flex.cs`・`LayoutEngine.GridAlign.cs`・`LayoutEngine.Block.cs`・`LayoutEngine.Positioned.cs`）、この行で足したのは口だけである。この行の前は、子 1 つだけを別に揃える口が無く、アプリは `Row` で包むしかなかった。部品は内部の欄を直に書いていた（`ThemeLayout.StretchSelf`、`AnnotatedScrollBar`、`Dialog`、`DialogButtons`）
  - **書き方（問い 1 で決定）:** `.AlignSelf(value)`・`.JustifySelf(value)`・`.JustifyItems(value)`・`.AlignContent(value)` を、上の「容器の揃え」と同じく CSS の名前の `Element` の拡張メソッドにする（上の API の表）。GPUI も CSS の名前のメソッドで、`self_*`（zed の `crates/gpui/src/styled.rs` 322〜364 行目）と `content_*`（418〜470 行目）を持つ。`justify_self` と `justify_items` は持たない。WinUI と Avalonia は子の側の `HorizontalAlignment`・`VerticalAlignment` で書き（microsoft-ui-xaml `3f2cbed9` の `dxaml/xcp/core/inc/layoutelement.h` 41 行目、Avalonia 12.1.4 の `src/Avalonia.Base/Layout/Layoutable.cs` 121・127 行目）、Flutter は `Row` などの引数 `mainAxisAlignment`・`crossAxisAlignment` で受ける（3.47.8 の `packages/flutter/lib/src/rendering/flex.dart` 195・276 行目）。子の側の横と縦は、Flex の主軸がどちらかで CSS の欄との対応が変わり、引数は下の「子の渡し方」の形に合わないので、採らない
  - **値の型（問い 2 で決定）:** 新しい enum は作らない。`AlignSelf`・`JustifySelf`・`JustifyItems` は公開の `AlignItems` を、`AlignContent` は公開の `JustifyContent` を受ける（`.AlignContent(JustifyContent.SpaceBetween)` と書く）。欄の型と同じ組み分けで、Taffy 0.15.1 も 1 つの型を別名で使い回す（`src/style/alignment.rs` 324〜340・463 行目）。GPUI も同じである（`crates/gpui/src/style.rs` 1066〜1124 行目）
  - **親に従う（問い 3 で決定）:** `.AlignSelf(null)` と `.JustifySelf(null)` は、子の揃えを外し、親の `AlignItems`・`JustifyItems` に従う既定に戻す（CSS の `auto`。`Normal` とは別の値である）。欄の `LayoutStyle.AlignSelf`・`JustifySelf` の null と同じで、Taffy の `Option` と同じ形である（`src/style/mod.rs` 780〜795 行目）
  - **はみ出した時（問い 4 で決定）:** 6 つのメソッドのどれも、2 つ目の引数 `OverflowAlignment overflow` を受ける。`Safe` は、揃えた物が入れ物よりはみ出す時だけ始めに寄せる（CSS の `safe`。中央に寄せた中身の始めが切れて、スクロールしても見えなくなるのを防ぐ）。既定の `Default` は今の動きで、P02h1 の 2 つのメソッドは引数を足した形になり、今の呼び出しはそのまま通る。内部の欄の `Safe` に写す。Taffy は修飾の値（`AlignmentSafety`、`src/style/alignment.rs` 135〜147 行目）を持つ。GPUI・WinUI・Avalonia・Flutter は持たない。WinUI は `Stretch` の子がはみ出す時だけ左か上に寄せる（`dxaml/xcp/core/core/elements/framework.cpp` 2197〜2229 行目）
    - **値（問い 9 で決定。名前は PR #1565 のレビューの B1 の後、2026-12-22 にオーナーが推奨のとおりに決め直した、[PR #1565 のコメント 7949471435](https://github.com/YUKIKEDA/XylemUI/pull/1565#issuecomment-7949471435)）:** `Default`（既定）と `Safe` の 2 つにする。`Default` は、CSS で overflow の位置を書かない時（Taffy の `AlignmentSafety::Default`、`src/style/alignment.rs` 135〜147 行目）と同じ動きである。CSS の `unsafe` に当たる値は持たない。問い 9 で決めた名前は `Unsafe` だったが、絶対配置の子で動きが CSS の `unsafe` と違うと分かったので（下の「絶対配置の子がはみ出す時」）、動きは変えずに名前を変えた。内部の欄の `bool Safe` はそのままで、`Default` が false、`Safe` が true に当たる
      - **XML ドキュメントに書くこと:** `Default` は「流れの中の子と、絶対配置の子の inset の無い軸では、はみ出しても揃えのとおりに置く（inset の無い軸は、静的な位置の領域の中で揃える）。絶対配置の子の両側の inset を持つ軸では、揃えの向きへ寄せつつ、含むブロックの中に収まる所で止める（CSS Box Alignment §4.4 の既定のはみ出し方）。片側だけの inset を持つ軸では揃えを読まない」。`Safe` は「はみ出す時は始めに寄せる。比べる相手は、流れの中の子では入れ物、絶対配置の子の両側の inset を持つ軸では inset で狭めた含むブロック、inset の無い軸では静的な位置から作るブロック（揃えの端で決まり、含むブロックより狭いことがある）で、寄せる先はその始めである。片側だけの inset を持つ軸と、Flex の主軸の静的な位置では効かない」
    - **組み合わせられない値（問い 10 で決定）:** `Safe` を付けられるのは、CSS Box Alignment の文法どおり位置の値だけで、`AlignItems` でも `JustifyContent` でも `Start`・`End`・`FlexStart`・`FlexEnd`・`Center` の 5 つである（*-items と *-self の `<self-position>`、*-content の `<content-position>`）。`Safe` を `Normal`・`Stretch`・`Baseline`・`SpaceBetween`・`SpaceAround`・`SpaceEvenly` と一緒に渡すと `ArgumentException` を投げる。均等に配る値は、空きが足りない時にもともと安全側へ戻る（`LayoutEngine.Flex.cs` 1428〜1448 行目の `AlignmentFallback`、Taffy の `src/compute/common/alignment.rs` 44〜78 行目）
    - **null と `Safe`（2026-12-22 にオーナーが推奨のとおりに決定、[PR #1565 のコメント 7949382265](https://github.com/YUKIKEDA/XylemUI/pull/1565#issuecomment-7949382265)。PR のレビューの B2）:** `.AlignSelf(null, OverflowAlignment.Safe)` と `.JustifySelf(null, OverflowAlignment.Safe)` も `ArgumentException` を投げる。親に従う時は、はみ出した時の揃え方も親の欄の値を使うので、子の側の `Safe` には意味が無い。選ばなかった案は、`Safe` を無視する形である
  - **効かない所に書いた時（問い 5 で決定）:** 容器の欄のメソッドは、その欄を持たない容器なら、上の「容器の揃え」と同じく `InvalidOperationException` を投げる。`AlignContent` は Flex・Grid・Block、`JustifyItems` は Grid と Block が受ける。仮想化した並び、`Viewbox`、表の行（`Cells`）、文字の葉では投げる。文字の葉の行は子ではなく、行の縦の揃えはこの行の範囲の外である。子を持たない Block の葉（`Box()`・`Image`・`Canvas` など）は受け、並べる子が無いので何も変わらない。子の欄のメソッドはどの要素でも受け、CSS で効かない所では何もしない
    - **流れの中の子で効かない所:** Flex の子の `JustifySelf`（CSS Box Alignment §6.1）、Block の子の `AlignSelf`、仮想化した並びの行、`Viewbox` と `Cells` の子（どちらの並べ方も子の揃えを読まない。`LayoutEngine.Viewbox.cs`・`LayoutEngine.Cells.cs`）、subgrid のその軸（§3.3「subgrid」の「大きさと揃え」）である。子が後で別の親へ移っても、書いた値はそのまま残り、新しい親で効く
    - **絶対配置の子は例外（PR のレビューの B1 と、再レビューの指摘）:** 絶対配置の子（`.Absolute()`）は、流れの中の子と違う決まりで揃える。どれを読むかは、軸ごとの inset の数で決まる（`LayoutEngine.Positioned.cs` 723〜781 行目の `Position`）
      - **両側の inset を持つ軸:** 親の種類によらず、子自身の値を読む。横は `JustifySelf`、縦は `AlignSelf` である（246〜266 行目）。Flex の親でも `.JustifySelf` が、Block の親でも `.AlignSelf` が効く。null は親の `*-items` に従わず、`normal` になる（245 行目の注）。inset で狭めた含むブロックの中で、その揃えで置く。CSS Box Alignment §6.1・§6.2 の、絶対配置の箱の決まりと同じである
      - **片側だけの inset を持つ軸:** 揃えを読まない。その inset の側に置く（736〜744 行目。始めだけなら始めの inset から、終わりだけなら終わりの inset から測る）
      - **inset の無い軸:** 静的な位置（流れの中にあったら来た所）に置き、その位置を親の種類ごとの値で決める。子自身の値を読まない軸がある。下の表のとおりである。`normal` と `stretch` は始めに置く（652〜661 行目の `StaticPosition.Of`、94〜102 行目の `FlexCrossEdge`）

        | 親 | 横（inset の無い時） | 縦（inset の無い時） | 行 |
        | --- | --- | --- | --- |
        | Flex の行（`Row`） | 容器の `JustifyContent`（子の値は読まない。`JustifySelf` は効かない） | 子の `AlignSelf`、null なら容器の `AlignItems` | 41〜49・63〜68 行目 |
        | Flex の列（`Column`） | 子の `AlignSelf`、null なら容器の `AlignItems`（`JustifySelf` は効かない） | 容器の `JustifyContent`（子の値は読まない） | 41〜49・63〜68 行目 |
        | Block | 子の `JustifySelf`、null なら容器の `JustifyItems`。内容の箱の中で揃える | 子の `AlignSelf`、null なら `normal`。流れの中で来たはずの線を基準にする（`AlignContent` のずれも足す） | 144〜155 行目 |
        | Grid | 子の `JustifySelf`、null なら容器の `JustifyItems`。子の線が決める領域の中で揃える | 子の `AlignSelf`、null なら容器の `AlignItems`。同じく領域の中で揃える | `LayoutEngine.GridAlign.cs` 297〜316 行目 |

      - Flex の主軸の静的な位置では、`Safe` を使わない（41〜49 行目の注: Chrome は主軸で safe の戻しをしない）。ほかの静的な位置は、読んだ値の `Safe` に従う
    - **絶対配置の子がはみ出す時（軸ごと。`LayoutEngine.Positioned.cs` 723〜781 行目の `Position`）:**
      - **両側の inset を持つ軸:** `Safe` なら、inset で狭めた含むブロックの始めに寄せる（760〜763 行目）。`Default` なら、CSS Box Alignment §4.4 の既定のはみ出し方で、揃えの向きへ寄せつつ、含むブロックの中に収まる所で止める（764〜778 行目）。エンジンは CSS の `unsafe` と「何も書かない」を区別せず（770〜772 行目の注）、公開の値も区別しない。含むブロックの中に収めるのは、この軸だけである
      - **inset の無い軸:** 含むブロックの中には収めない（731〜733 行目）。`Default` なら、静的な位置の領域（上の表の、揃える領域）の中で、揃えのとおりに置く（733 行目の `AlignIn(sp.Area, …)`）。含むブロックより大きい子を中央に揃えると、両側へはみ出す（流れの中の子と同じ）。`Safe` なら、子の外側の箱（margin を含む）が、静的な位置から作る「inset で狭めた含むブロック」より大きい時だけ、そのブロックの始めに置く（732〜733 行目の `overflows`）。比べる相手は含むブロックではなくこのブロックなので、含むブロックに収まる子でも `Safe` が効くことがある。Flex の主軸は `Safe` を読まないので（上の表の後の注）、いつも `Default` の形になる
        - **比べるブロック（788〜822 行目の `InsetModifiedContainingBlock` の、inset の無い分岐 803〜815 行目）:** 静的な位置の揃えの端で決まる。含むブロックの始めを 0、大きさを `containingSize` とする
          - 始め（`Start`、`normal` と `stretch` を含む）: 静的な領域の始めから、含むブロックの終わりまで（810 行目）
          - 終わり（`End`）: 0 から、静的な領域の終わりまで（811 行目）
          - 中央（`Center`）: 静的な領域の中央を真ん中にして、含むブロックに入るいちばん広い範囲。中央が始めに近いか、両端から同じ距離なら 0 から中央の 2 倍まで、終わりに近ければ、その鏡（終わりから、終わりまでの距離の 2 倍）（806〜813 行目）
          - 終わりが始めより前になる時（静的な領域が含むブロックの外にある時）は、始めの点で幅 0 にする（817〜820 行目）
        - **例:** 幅 100 で左の padding が 60 の Block の親に、幅 50 の絶対配置の子を `.JustifySelf(AlignItems.Center)` で置く。静的な領域は 60〜100 で、中央は 80。終わりまでの 20 の方が近いので、比べるブロックは 60〜100（幅 40）になる。子の 50 は 40 より大きいので、`Safe` なら x = 60、`Default` なら x = 55（80 − 25）である。含むブロックの 100 には収まる
      - **片側だけの inset を持つ軸:** 揃えを読まないので、`Default` も `Safe` も効かない。その inset の側から置き、はみ出しは反対の側へ出る（736〜744 行目）
      - 流れの中の子では、`safe` でない時は CSS の `unsafe` と既定が同じ動きなので、`Default` と CSS の `unsafe` の違いは、絶対配置の子の両側の inset を持つ軸だけに出る
  - **1 行だけの Flex の `AlignContent`:** 折り返さない Flex では効かない（CSS Flexbox §9.4 の手順 8: 1 行だけの容器で交差軸の大きさが決まっていれば、行の交差軸の大きさは容器の内側の大きさになる。`LayoutEngine.Flex.cs` 1124 行目の注）。XylemUI のエンジンも同じで、1 行の大きさを容器の内側の大きさにするので（`LayoutEngine.Flex.cs` 1128〜1135 行目）、行を配る `AlignLines`（1333〜1341 行目）の空きは 0 になる。Taffy も同じ形である（`src/compute/flexbox.rs` 2128〜2140 行目）。Chrome の期待値の fixture `align_content_center_single_line`（`tests/XylemUI.Core.Tests/Fixtures/Taffy/flex.xml` 1801 行目）でも、子は上の端にある。メソッドは投げずに値を書く（後で折り返す形にすると効く）
  - **Start と End（問い 6 で決定）:** `Start`・`End` は書字の向きの始めと終わりである。今は左か上で、行 P03b の後は、右から左の向きの横の並びで右が始めになる（§3.5）。Flex の `FlexStart`・`FlexEnd` も、行 P03b で主軸の向きと一緒に反転する（Flutter 3.47.8 の `rendering/flex.dart` 855 行目の `_flipMainAxis` と 868 行目の `_flipCrossAxis`、Taffy の `src/compute/flexbox.rs` 753〜760 行目）。WinUI と Avalonia は物理の左右で書き、描く時に左右を映す（`dxaml/xcp/core/core/elements/uielement.cpp` 2235〜2262 行目、Avalonia の `src/Avalonia.Base/Visual.cs` 797〜817 行目）。`AnnotatedScrollBar` が今は自分で左右を入れ替えている所（`src/XylemUI.Primitives/AnnotatedScrollBar.cs` 151〜163 行目）は、行 P03b で `Start` に替える
  - **`Left`・`Right` の値（問い 7 で決定）:** 出さない。行 P03b でも足さない。余白と位置は、`left`・`right` がいつも画面の左右で、始まりと終わりは `PaddingDirectional` などで書く（§3.5「余白と位置」）
  - **縦横をまとめる口（問い 8 で決定）:** CSS の `place-items`・`place-self`・`place-content` に当たる口は足さない。GPUI も持たない
  - **既定:** CSS のままで、メソッドを呼ばない時の動きは変わらない。Flex の `AlignItems` と Block の `JustifyItems` の `Normal` は子を伸ばすので、子の見た目は WinUI と Avalonia の既定の `Stretch` と同じになる
  - **文字の揃えとの境（Issue #1527）:** `TextAlignment`（§4.12）は文字の葉の中で行を揃え、箱は動かさない。箱を置くのはこの欄だけである（CSS の `text-align` も、ブロックの子の箱は動かさない）。文字の葉に `.JustifySelf(AlignItems.Center)` を書くと、Block の中で箱が中身の幅に縮み、その箱が中央に来る（`LayoutEngine.Block.cs` 246〜247 行目）。箱の中の行の揃えは `TextAlignment` が決める
  - **同じ値と割り当て（Issue #1559）:** どのメソッドも、欄の値が同じなら何も書かず、割り当てず、layout の印も付けない。子の 2 つは `LayoutStyle`（値の型）に書くので、値が変わっても割り当てない。容器の 4 つは、値が変わった時だけ容器の `LayoutAlgorithm` の record を 1 つ作る（上の「容器の揃え」と同じ）。どのメソッドもデリゲートを作らず、Issue #1559 で Core の layout の setter を直す形にそろえる。実装の PR（#1563）は、#1559 の直しの PR #1573 と同じ形（欄を読んで比べ、違う時だけ書く）で書いた
  - **部品の置き換え:** `ThemeLayout.StretchSelf` は `.AlignSelf(AlignItems.Stretch)` で書けるので、実装の PR で置き換えて消した。`Dialog` と `DialogButtons` の容器の揃えも、公開のメソッドで書いた
  - UI スレッドから呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12、`UiThreadOnly`）。範囲の外の値は `ArgumentOutOfRangeException` で、`Enum.IsDefined` を使わず範囲で比べる（上の「容器の揃え」と同じ）
  - **確かめ方:** Core（ヘッドレス）で、6 つのメソッドで書いた木の layout が、内部の欄を直に書いた木と、Taffy の XML テストの期待値（`TaffyFixture.CompareBuilt`）と同じになること。容器の欄を受けない容器（仮想化した並び、`Viewbox`、`Cells`、文字の葉）で投げ、子を持たない Block の葉では受けて何も変えないこと。子の欄はどこでも受けること。絶対配置の子が、両側の inset を持つ軸では Flex の親でも Block の親でも自分の `JustifySelf` と `AlignSelf` を読み、null で `normal` になること。片側だけの inset の軸では揃えを読まないこと。inset の無い軸では、表のとおり Flex の行と列（主軸は容器の `JustifyContent`、交差軸は `AlignSelf` か `AlignItems`）、Block、Grid の値で静的な位置に置くこと。はみ出す時、両側の inset を持つ軸では、`Safe` で始めに寄り、`Default` で含むブロックの中に収まる所で止まること。inset の無い軸では、`Default` で静的な位置の領域の中に揃えのとおりに置かれて（中央なら両側へ）はみ出し、`Safe` で、静的な位置から作るブロックより大きい時だけ、その始めに置かれること。3 つの端（始め・終わり・中央の、始めに近い時と終わりに近い時）と、ブロックが幅 0 になる時を、それぞれ確かめる。上の例（幅 100、左の padding 60、幅 50 の子を中央に揃える）で、`Safe` が x = 60、`Default` が x = 55 になること（Flex の主軸では `Safe` でも揃えのとおり）。片側だけの inset を持つ軸では、どちらでも inset の側から置かれること。null で親に従うこと。`Safe` ではみ出した時に始めに寄ること。組み合わせられない値と `Safe`、null と `Safe` で投げること。同じ値を書いた時に割り当てが 0 B で、layout の印が付かないこと
- **伸び縮み（行 L18、Issue #1365。2026-12-22 にオーナーが問い 1〜4 を推奨のとおりに決定、[Issue #1365 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7954672308)。同じ日に、問い 2 の前提の誤りを伝えて聞き直し、`.Flex(n)` も足すと決定、[Issue #1365 のコメント 7955014347](https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7955014347)）:** Flex の子が、行や列の主軸の空きを取る比、入りきらない時に縮む比、仮の大きさを書く。書く先は、要素の layout の `LayoutStyle` の `FlexGrow`・`FlexShrink`・`FlexBasis` で（§3.2）、`ChangeKind.Size` で無効化する。エンジンの計算は済んでいて（`LayoutEngine.Flex.cs`、CSS Flexbox §9 の手順）、この行は口だけを足す。アプリが「この子が行の残りを取る」と書けないと、残りの幅を取らせるためだけに Grid を使うことになり、Grid の layout のコードが NativeAOT の実行ファイルに残る（下の「横向きの Card」）
  - **書き方（問い 1 で決定）:** `.FlexGrow(float)`・`.FlexShrink(float)`・`.FlexBasis(float?)` の 3 つを、CSS の名前の `Element` の拡張メソッドにする（上の API の表）。上の「容器の揃え」と「子の揃え」と同じく、CSS の性質を 1 つずつ書く形である。GPUI（zed v1.25.3）も、`crates/gpui/src/styled.rs` の `flex_basis`（217 行目）・`flex_grow`（224 行目）・`flex_shrink`（245 行目）の 1 つずつの口を持つ
  - **まとめて書く `.Flex(n)`（聞き直しで決定、[Issue #1365 のコメント 7955014347](https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7955014347)）:** `.Flex(n)` は、grow を n、shrink を 1、basis を 0 にまとめて書く。CSS の `flex: n`（Flexbox Level 1 §7.1.1）と GPUI の `flex_1`（181〜186 行目、grow 1・shrink 1・basis `relative(0.)`）と同じである。「この子が、横のラベルを縮めずに残りを取る」と書く時の口である（下の「grow と basis」）。`.Flex(n)` の後に 3 つのどれかを書けば、その欄だけが変わる
  - **grow と basis（問い 2 で決定）:** `.FlexGrow(n)` は grow だけを書き、basis は auto のままにする（CSS の `flex-grow` だけを書いた時と同じ）。子は中身の大きさから伸び、空きは grow の比で分ける。
    - **中身が入る時:** 伸びる子が 1 つだけなら、basis が auto でも 0 でも同じ大きさになる。2 つ以上を同じ比の大きさにするには、`.FlexBasis(0)` も書く（または `.Flex(n)`）
    - **中身が入りきらない時:** basis が auto だと、行の子は、どれも basis（中身の大きさ）に比例して縮む（Flexbox Level 1 §9.7）。伸びる子の basis が 0 なら、縮む量はほかの子の basis だけで決まる。例えば、幅 200 の行に、中身の幅が 100 で最小の幅が 60 のラベルと、中身の幅が 500 の伸びる段落を置く。段落が `.FlexGrow(1)` なら、basis の和 600 が 200 を超えるので、ラベルも最小の 60 まで縮み、段落は 140 になる。段落が `.Flex(1)` なら、basis の和は 100 で、ラベルは 100 のまま、段落は残りの 100 になる。「横のラベルを縮めずに残りを取る」には `.Flex(1)` を書く
    - XML ドキュメントには、この違いを例で書く。`.FlexGrow` の説明は、横のラベルを縮めずに残りを取る時は `.Flex` を使うと書き、`.Flex` を指す:
    ```csharp
    Row(Text("a"), Text("bbb").FlexGrow(1));       // 入る時は、「bbb」が行の残りを取る。入りきらない時は「a」も縮む
    Row(Text("a"), Text("bbb").Flex(1));           // 入りきらない時も、「a」は縮まず、「bbb」が残りを取る
    Row(Text("a").Flex(1), Text("bbb").Flex(1));   // 2 つが同じ幅になる
    ```
    Flutter 3.47.8 の `Flexible`（`packages/flutter/lib/src/widgets/basic.dart` 5930〜5933 行目、`flex = 1`・`fit = FlexFit.loose`）と `Expanded`（6021〜6025 行目、`fit: FlexFit.tight`）は、固定の子を並べた残りを flex の比で配り（`packages/flutter/lib/src/rendering/flex.dart` 1259 行目の `spacePerFlex = flexSpace / totalFlex`、1267 行目の `maxChildExtent = spacePerFlex * flex`）、中身の大きさを基にしない。CSS の basis 0 に当たり、この形は `.Flex(n)` か `.FlexBasis(0)` で書く
  - **shrink（問い 3 で決定）:** `.FlexShrink` も今公開する。既定の 1 では、入りきらない時に子が縮む。0 で縮めない（狭い窓で、アイコンや見出しを潰さない）。部品の中でも、`CandidateList`・`Expander`・`PipsPager`・`ScrollBar`・`SplitView`・`TabOverview`・表の見出し・`TextField` が `FlexShrink = 0` を書いている。GPUI の `flex_shrink_0`（252 行目）と同じである
  - **Spacer（問い 4 で決定）:** 空きを作るだけの要素は足さない。`Box().FlexGrow(1)` と書けば同じになり、両端に寄せるだけなら `.JustifyContent(JustifyContent.SpaceBetween)` でも書ける。Flutter の `Spacer`（`packages/flutter/lib/src/widgets/spacer.dart` 41〜45 行目、`flex = 1`）は `Expanded` に空の箱を入れたものである。GPUI・Avalonia・WinUI は持たない
  - **basis の値（2026-12-22 にオーナーが提案のとおりに決定、[Issue #1365 のコメント 7955506293](https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7955506293)）:** `.FlexBasis` は論理画素の `float?` を受け、null は auto に戻す。CSS の basis が受ける割合と `content` は持たない。要件が出た時に、名前のある行で足す
  - **最小の大きさ:** CSS と同じく、伸びる子も、主軸の最小の大きさが auto なら中身より小さくならない（Flexbox Level 1 §4.5 の自動の最小の大きさ、§3.2 の `MinWidth`）。中身を切って縮めるには `.MinWidth(0)` を一緒に書く。`.FlexGrow` はこれを書かない（GPUI の `flex_grow` も書かない）
  - **Flex の子でない時（2026-12-22 にオーナーが提案のとおりに決定、[Issue #1365 のコメント 7955506293](https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7955506293)）:** 4 つのメソッドとも、P02h の子の欄のメソッド（上の「子の揃え、段の揃え、はみ出した時」の「効かない所に書いた時」）と同じく、どの要素でも受け、Flex の子でなければ何もしない。値は残り、子が後で Flex の親へ移ると効く。CSS と Taffy 0.15.1 も、flex の項目でなければ読まない（Taffy で読むのは `src/compute/flexbox.rs` だけ）。投げる形は採れない。`Row(child.FlexGrow(1))` のように、メソッドは子が親に入る前に呼ばれ、呼んだ時には親が分からない
  - **値の範囲と同じ値（2026-12-22 にオーナーが提案のとおりに決定、[Issue #1365 のコメント 7955506293](https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7955506293)）:** 4 つとも、有限で 0 以上の値を受け、ほかは `ArgumentOutOfRangeException` を投げる（`Width` と同じ）。値が欄と同じなら、何も書かず、割り当てず、layout の印も付けない（上の「同じ値と割り当て」、Issue #1559）。`.Flex(n)` は、3 つの欄がどれも同じ時だけ何もしない。UI スレッドから呼ぶ（§2.12、`UiThreadOnly`）
  - **シグナルを取る形（2026-12-22 にオーナーが提案のとおりに決定、[Issue #1365 のコメント 7955506293](https://github.com/YUKIKEDA/XylemUI/issues/1365#issuecomment-7955506293)）:** 作らない。ほかの layout のメソッド（`Width`・`MinWidth`・`Margin`・`Gap` など）も値だけを受ける
  - **横向きの Card（行 L18 の実装）:** Fluent の横向きの Card（§13.1「Card」）は、最後の `CardHeader` か `CardFooter` に `.FlexGrow(1)` を書いた `Row` で並べ、Grid を外す（Fluent v9 の `useCardStyles.styles.ts` 127〜130 行目の `flexGrow: 1`）。縦の Card と区切り線だけを使うアプリの NativeAOT の実行ファイルに、Grid の layout のコード（`ComputeGrid` など）が残らないことを、マップで確かめる。部品の中では、伸びる要素を `.FlexGrow(1).MinWidth(0)` で、幅を比で分ける要素を `.Flex(w).MinWidth(0)` で書く（作り手の選択、Issue #1601）。前は内部の `ThemeLayout.Grow` と `ThemeLayout.Share` が同じ欄を 1 回で書いていたが、公開のメソッドで同じことが書けるので消した。理由は 2 つある。1 つは、書く欄が呼ぶ所に見えることである。#1883 は、縦の並びの中で `Grow` を呼んだため、縦では効かない `MinWidth` 0 が入り、要る `MinHeight` 0 が無かった不具合だった。もう 1 つは、公開のメソッドが、同じ値なら書かないことである。`Share` は shrink に触らず、`Flex` は 1 を書くが、どの使い所も既定の 1 のままである
  - **確かめ方:** Core（ヘッドレス）で、4 つのメソッドで書いた木の layout が、内部の欄を直に書いた木と同じになること。basis が auto の 2 つの子と、basis 0 の 2 つの子の幅の違い、上の例のラベルが `.FlexGrow(1)` の横では 60 に、`.Flex(1)` の横では 100 になること、shrink 0 の子が縮まないこと、Flex の子でない時に値が残って何も変わらないこと、範囲の外の値で投げること、同じ値で印が付かず割り当てが 0 であることを確かめる
- **子の渡し方:** `Column` と `Row` は `params ReadOnlySpan<Element>`（C# 13）で受け、配列を作らない。子は並びの順に付く。子を持たない `Column()` は、空の容器になる。別の木の `Element` を子に渡すと `ArgumentException`
- **Signal とノード:** §2.4 の Binding の層の `NodeProperty<T>` を、Signal をノードの 1 つのプロパティに結ぶ経路にする。`Bind` は、今の Scope が持つ Effect を 1 つ作る。Effect は Signal を読み、`NodeProperty<T>` の setter（`UiTree` の setter と同じ。等しい値なら何もしない）で書く。Effect は、batch を閉じたときに layout の前に流れ終わる（§2.2、§2.4）。Avalonia の `Bind(property, IObservable)` は `IDisposable` を返し、呼んだ人が後始末する（`Avalonia.Base/AvaloniaObject.cs` 446〜573 行目）。ここでは Effect を今の Scope が持つので、Scope の破棄で消える。記述子は手で書き、Source Generator は使わない（§2.4 は「使ってよい」）。もう 1 つの経路は、Effect の中で Signal を読み、要素の setter（`Background` など。同じく、等しい値なら何もしない）を呼ぶ形である。テーマの部品はこの形で、部品ごとに 1 つの Effect が見た目をまとめて書く（行 TH1、§13.2「部品がテーマに付いていく形」）
- **`TextBuilder` の 2 点（D2 のレビューで送った点）:**
  - 書いた内容が前回と同じかは、予備のバッファに書いてから `SequenceEqual` で比べて決める。違えば、文字の葉のバッファと入れ替え（文字の葉が書いたバッファを持ち、古いバッファを予備に返す）、`ChangeKind.TextContent` で無効化する。同じなら何もしない。予備のバッファは、足りないときだけ伸ばす（`.cursor/rules/perf.mdc`）
  - 予備のバッファは、文字の葉ごとではなく UI スレッドに 1 つ（`TextContext`）持つ（V1d の実装で、オーナーが決定）。文字の葉ごとに持つと、`TextBuilder` を使わない葉も参照 1 つ（8 バイト）大きくなり、V1a の受け入れ（文字の葉 1 つの最初の確保が §3.2「メモリ」の式と頭の和以下）が 1,560 バイト対 1,552 バイトで外れた。§3.2「メモリ」が作業用の配列を葉ごとに持たず `TextShaper` に 1 つ持つのと同じ扱いである。書いている間に別の書き手が始まったとき（根の関数の中で作る Effect はすぐ走る）は、その書き手が自分のバッファを持つ
  - `NodeTextWriterHandler` は ref struct にし、`ref NodeTextWriter` のフィールド（C# 11 の ref フィールド）で、元の書き手の位置を直接進める。値で受け取ると、補間文字列の部分を書いた長さが、書き手の写しにだけ残って失われる
  - `NodeTextWriter` は ref struct でない struct にする。ref フィールドは ref struct を指せない（CS9050）。中に span を持たないので、スタックに縛る必要も無い
  - 書く 3 つのメソッドは、`NodeTextWriter` のメンバーではなく `this ref NodeTextWriter` の拡張メソッドにする（V1d の実装で見つけた）。補間文字列ハンドラのコンストラクタは、メンバーの受け手（`[InterpolatedStringHandlerArgument("")]`）を `ref` で受け取れず、CS1620 になる。名前の付いた引数（`"writer"`）なら `ref` で受け取れる。3 つとも同じクラスの拡張メソッドに置く。span を受けるメソッドだけがメンバーだと、`$"..."` は string に変わってそちらに渡り、文字列を確保する
- **持ち主と外し方:** 要素を作ると、今の Scope の後始末に「木から外し、アリーナから解放し、ハンドラを捨てる」を登録する（`Scope.OnCleanup`）。Binding の Effect は、作った Scope が持つ（§2.3）。Scope を破棄すると、その Scope で作ったノード・ハンドラ・Effect が残らない。木の内部に、ノードとその部分木を親から外す `UiTree.Remove` を足す（親の layout の印を付け、部分木のノードを解放する）。公開の「外す」API は持たず、部分を作り直す `Show` と `For` が使う。Flutter は、要素を外すと `State.dispose` を呼ぶ（`widgets/framework.dart` の `Element.unmount` 4864〜4880 行目、`StatefulElement.unmount` 6041〜6043 行目）。GPUI は、エンティティを手放すとそのリスナーを外す（`gpui/src/app.rs` 2069〜2086 行目）。Avalonia は、木から外してもハンドラと Binding を外さない（`Avalonia.Base/Interactivity/Interactive.cs` 16 行目の `_eventHandlers` は外す経路が触らない）
- **ハンドラを動かす Scope（S9 で送った点）:** イベントのハンドラと Binding の Effect は、それを登録した Scope の中で動かす（`Scope.Run` と同じ意味）。ハンドラの中で作った Effect や後始末は、その Scope に入る。その Scope が破棄されていたとき（`Scope.Run` が `false` を返す場合）は、何もしない。`OnClick` と `On` の XML ドキュメントに、そう書く
  - 入力の配送は frame path にある（`.cursor/rules/perf.mdc`）ので、`Scope.Run(scope, () => handler(in e))` のようにイベントごとにクロージャを作らない（`in` の引数はラムダに捕まえられない）。`Scope` に internal の `TryEnter(ScopeRef scope, out ScopeRef previous)` と `Exit(ScopeRef previous)` を足す（`ScopeRef` は Core の中の `Handle<ScopeData>` の別名で、公開の `ScopeHandle` の中身）。`TryEnter` は `Scope.Run` と同じ検査（UI スレッド、計算中の Computed でない、破棄されていない）をして今の Scope を差し替え、`Scope.Run` もこの 2 つで書く。`WindowInput` は、ハンドラを呼ぶ前に `TryEnter` し、`finally` で `Exit` する（PR #336 のレビュー）
  - 登録した Scope は、ハンドラごとに持つ（`HandlerEntry` に `ScopeRef` を 1 つ）。部分を作り直す `Show` と `For` が入ると、あるノードに、そのノードを作った Scope とは別の Scope からハンドラを足すことがあるので、ノードに 1 つでは足りない。SolidJS の `runWithOwner` も、登録した時の持ち主で呼ぶ
- **部品ごとの Scope:** 部品の関数はふつうのメソッドで、部品ごとに Scope を作らない（SolidJS と同じ）。V1d で Scope を作るのは、ウィンドウの根だけである。行 MW1 で、すべての一番上の窓の根の上に、アプリの根の Scope を 1 つ置く（§6.0.1「Scope の持ち主とアプリの根」）。部分を作り直す `Show` と `For` が、その部分の Scope を作る。Reactive Context の `Provide`（下の「Reactive Context」）も、包んだ本体の Scope を作る
- **ウィンドウ:** `XylemApp.Run` は、ビルド時に選ばれた OS のホスト（§6.0）に、ウィンドウ（Windows は `Win32Window`）とレンダラ（`D3D11Renderer`）を組にして作らせる。窓の核（`WindowCore`、§6.0）が、フレーム（`WindowFrames`）、入力（`WindowInput`）、木（`UiTree`。`TextContext` は UI スレッドに 1 つ）、根のノード（`Box`）を作り、根の Scope の中で `root` を呼んで、その要素を根のノードに付ける。作る順は §6.0「作る順」に書く。ウィンドウの大きさと倍率は §6.1.1 のとおり。ウィンドウを閉じると、根の Scope を破棄する。最後のウィンドウを閉じたら、メッセージループを終えて戻る。行 MW1 で、窓を開く API、窓を閉じる順、終わり方のモード（macOS の既定は明示で終える）を足した（§6.0.1）。比べた 3 つの起動の形は、Avalonia の `AppBuilder.Configure<TApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args)`（`Avalonia.Desktop/AppBuilderDesktopExtensions.cs` 8 行目、`Avalonia.Controls/ApplicationLifetimes/ClassicDesktopStyleApplicationLifetime.cs` 282〜289 行目）、Flutter の `runApp(widget)`（`widgets/binding.dart` 1883〜1886 行目）、GPUI の `Application::run` と `open_window`（`gpui/src/app.rs` 249〜260・1500〜1504 行目）。V1d では、Platform が Rendering を参照しないので、つなぐ所を `XylemUI.Desktop` に置いた（Avalonia の Avalonia.Desktop と同じ）。行 PL1 で、窓とレンダラは OS のホストの中で組にし（Grill の 5 巡目でオーナーが決定、Issue #872）、`XylemUI.Desktop` は OS によらない起動（`XylemApp.Run` と、最後の窓を閉じたら終える数え方）だけを持つ。Windows では Platform.Windows が Rendering.D3D11 を参照する（Issue #877 の Grill でオーナーが決定、§6.0「ホストの選び方」）。配布のパッケージの形は行 C0 で決める
  - ウィンドウは、最初のフレームを Present してから見せる（Issue #907 でオーナーが決定）。Flutter の Windows のランナーと同じ形で、空のウィンドウや、暗いアプリの明るい題名の棒を見せない。順は §6.0「作る順」に書く。V1d の実装では、M1a の起動の場面（`XylemUI.E2E`）、Avalonia、GPUI と同じく、作ってすぐ、レンダラを作る前に見せていた（オーナーが決定）。その時に測った、最初のフレームの後に見せる版は、起動から中身が画面に出るまでが 40〜60 ms 長かった（`docs/benchmarks/v1d-components.md`）。行 TH1 で題名の棒と根の箱の背景をテーマが決めるようになり、先に見せると、暗いアプリでも明るい題名の棒が一瞬見える
  - 木の後ろの色は白にする。色を持たない文字は黒で描くので（`WindowFrames`）、Avalonia の明るいテーマのウィンドウと同じ白にした。テーマを使うアプリでは、テーマの根の箱の背景の色を使う。根の包みが `WindowSurface.SetBackdrop` でホストに知らせる（行 TH1、§13.2「テーマの鍵」の「根の箱」）
- **`Text` の既定:** 大きさは 14 論理画素で、Flutter の `kDefaultFontSize`（`painting/text_painter.dart` 41 行目）と同じ。Avalonia の既定は 12（`Avalonia.Controls/Documents/TextElement.cs` 37〜41 行目）、GPUI は 1 rem で 16（`gpui/src/style.rs` 493 行目、`gpui/src/window.rs` 2136 行目）。3 つの真ん中を、テーマの無いときの値にした（Grill の Q21 は Avalonia を 14 と誤って書き、オーナーが一次資料を見て 14 を選び直した）。言語は OS の UI の言語（ウィンドウの host が Windows の `GetUserPreferredUILanguages` の最初の言語を読み、`UiTree` に渡す。読めなければ "und"。`InvariantGlobalization` のもとでは `CultureInfo.CurrentUICulture` が OS の言語によらず不変のカルチャになるので、Grill の案の `CurrentUICulture` は使えない。V1d の実装で見つけた。行 LC1 からは、OS の一覧を全部読んで解決したロケールの言語を使い、ロケールが変わると整形し直す。アプリがロケールを 1 つも宣言しなければ、今と同じく OS の 1 番目の言語を使う。§4.11「ロケール」の「文字の既定の言語」、LC1 の Grill、Issue #825）、フォントは `FontRequest.Default`、行の高さはフォントの値（§3.2「行の高さ」）。色は持たず、祖先から受け継ぐ（§5.0「不透明度・変換・擬似状態」の「文字の色」）
- **容器が渡す文字のスタイル（行 TS1、Issue #960 の Grill でオーナーが決定）:** `FontSize`・`FontWeight`・`FontSlant`・`FontStretch`・`FontFamily`・`LineHeight` は、どの要素にも呼べる。文字の葉に呼べば、その葉の自分の値になる。ほかの要素（容器）に呼べば、その下の文字の葉の既定になる
  - **前の契約:** 行 TS1 の前は、`FontSize` は文字の葉でない要素で `InvalidOperationException` を投げた（`src/XylemUI.Core/Elements/ElementExtensions.cs` の非公開の補助 `TextStyle` が投げる）。太さと行の高さの setter は無かった。行 TS1 からは、どの要素でも投げず、容器では下の葉の既定として書く。`Language` だけは今のまま文字の葉にだけ効き、ほかの要素では投げる。言語は Reactive Context のロケールで渡すからである（§4.11）
  - **優先の順:** 葉の欄の値は、葉が自分で付けた値、最も近い祖先の容器の値、それより遠い容器の値、既定（上の「`Text` の既定」。大きさ 14 論理画素、`FontRequest.Default`、行の高さはフォントの値）の順に決まる。欄ごとに決めるので、太さだけを付けた容器の下の葉は、大きさをさらに上の容器から受け継ぐ。受け継ぎを断つ口（Flutter の `TextStyle.inherit: false`）は持たない。葉が自分で付けた欄は、その欄だけ受け継がない
  - **フォントの欄:** フォント（`FontRequest`）の 4 つの欄（ファミリー・太さ・傾き・幅）は、欄ごとに受け継ぐ。`FontFamily(null)` は「受け継がない」ではなく、OS の UI のフォントを自分の値として付ける
  - **行の高さは論理画素:** `LineHeight` は論理画素で受ける（Avalonia の `TextBlock.LineHeight` と同じ。Fluent のトークンの行の高さ（`FluentTextStyle.LineHeight`、論理画素）をそのまま渡せる）。中の `TextStyle.LineHeight` は今のまま大きさの倍率で、葉の大きさが決まった時に、論理画素の値を葉の大きさで割って求める（§3.2「容器が渡す文字のスタイル」）
  - **行の揃え方:** `TextAlignment` も、同じ優先の順で受け継ぐ（§4.12「受け継ぎ」）
  - **OS の文字の大きさ（行 AX11）:** `TextScaling` と `MaxTextScale` も、同じ優先の順で受け継ぐ。葉の効く大きさは、受け継いだ大きさを OS かアプリの倍率で伸ばした値になる（§4.17「掛ける所」）
  - **色:** 文字の色は、今のまま `Foreground`（`NodeVisual.Foreground`）で受け継ぐ（§5.0「文字の色」）。文字のスタイルの受け継ぎには入れない
  - **値の範囲とスレッド:** `FontSize` と `LineHeight` は、有限で 0 より大きくなければ `ArgumentOutOfRangeException` を投げる（今の `TextStyle.Validate` と同じ）。どれも UI スレッドから呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12。`UiThreadOnly` を付ける）
  - **割り当て:** setter は値を木の欄ごとの setter に直接渡し、デリゲートを作らない。今の `FontSize` は `style => style with { Size = size }` を非公開の補助に渡すので、呼ぶたびにクロージャを 1 つ割り当てる。行 TS1 でこれをやめる。等しい値なら何もしない（§3.2）
  - **比べた 3 つ:** Flutter の `DefaultTextStyle` は、部分木に文字のスタイルを置く（`packages/flutter/lib/src/widgets/text.dart` 55〜135 行目）。`Text.build` は、`DefaultTextStyle.of(context)` に自分のスタイルを重ねる（同 717〜720 行目）。Material は子を `AnimatedDefaultTextStyle` で包む（`packages/flutter/lib/src/material/material.dart` 476〜480 行目）。Avalonia は、`TextElement` の受け継ぐ添付プロパティで渡す（Avalonia 12.1.4 の `src/Avalonia.Controls/Documents/TextElement.cs` 20〜92 行目）。`TextBlock.LineHeight` は論理画素である（`src/Avalonia.Controls/TextBlock.cs` 81〜86 行目）。値が変わると、`ValueStore` が部分木を下り、自分の値を持つ要素で止まる（`src/Avalonia.Base/PropertyStore/ValueStore.cs` 656〜679 行目）。GPUI（zed v1.25.3）は、どの `div` にも `text_size`・`font_weight`・`line_height` を付けられ（`crates/gpui/src/styled.rs` 506〜541 行目）、描くたびに `with_text_style` の積み重ねで解く（`crates/gpui/src/window.rs` 4110〜4122 行目）。XylemUI は、API は GPUI と同じくどの要素にも付ける形にし、届け方は Avalonia と Flutter の形（値を変えた時に解いて書く）にした。フレームの経路には何も足さない
- **公開する型:** V1d で、`TextStyle`・`Rect`・`Size`・`PaintStyle`・`DrawFunc`・`NodeProperty<T>`・`ScopeHandle`（§2.3）、`NodeTextWriter`・`NodeTextWriterExtensions`・`NodeTextWriterHandler`、§7「ポインタの入力」の `PointerEvent`・`PointerEventKind`・`EventPhase`・`PointerButton`・`PointerButtons`・`KeyModifiers`・`PointerType`・`PointerHandler`・`CursorKind` を公開する。`UiTree`・`UiNode`・`LayoutStyle`・`Length`・`EdgeInsets`・`WindowFrames`・`WindowInput`・`PointerInput`・`IPointerPlatform` は internal のまま。行 P02h1（PR #954）で、揃えの値の enum `JustifyContent` と `AlignItems` を足して公開した（上の「容器の揃え」）。欄の型の `ContentAlignment`・`ItemAlignment` と、それを持つ `FlexProps`・`GridProps` は internal のまま。行 P02h（PR #1578）で、はみ出した時の揃え方の enum `OverflowAlignment` を足して公開した（上の「子の揃え、段の揃え、はみ出した時」）。4 つの欄をまとめて容器に渡す `ContainerAlignment` と `BlockProps` は internal のまま。公開の境界（Platform と Rendering に何を見せるか）は行 C0 で決める（§2.9.1）
- **確かめ方:**
  - `samples/Counter`: `Column` に `Text`（`clicks: N`）と `Button`（自分で付けた背景・角丸・余白・ホバーと押下の見た目）を載せる
  - WARP: ボタンの中心の画素が、付けた背景の色になる（MoonBit 版の V1 と同じ到達点、§10.5）
  - 本物のウィンドウ: ボタンの中心に `WM_LBUTTONDOWN` と `WM_LBUTTONUP` を送ると、文字が `clicks: 1` になり、次のフレームで描かれる。変わらないフレームでは Present の回数が増えない
  - サンプルを NativeAOT で publish し、警告 0 で、1 つの実行ファイルで動く。大きさを記録する
  - 根の Scope を破棄すると、ノード・ハンドラ・Effect が残らない（アリーナの生きたノードの数、`ScopeTracker`）
  - Core: `Elements` の関数を今の木の外で呼ぶと投げる。`Bind` の Effect が Signal の変化を 1 回の batch で 1 回書く。`TextBuilder` の比べ（同じ内容なら無効化しない）と、補間文字列の長さ。描く関数の例外（§5.0）。割り当て 0: Signal で背景の色を変えるフレームと、`TextBuilder` で数を書き直すフレーム

**疑似状態（Hover / Pressed / Focused / Disabled / Open / DragOver / Checked / Selected）:** 疑似状態はノードの `PseudoState`（`UiNode.Pseudo`、§2.5）に持つビットフラグで表し、状態ごとに Signal を作らない。疑似状態ごとに変えられるのは **Paint 系のプロパティ（背景色・前景色・ボーダー色・不透明度・transform）だけ**で、サイズ・パディング・マージンなどレイアウトに影響する値は変えられない。これは型で強制する。`.Hovered()` 等が受け取る `PaintStyle` は Paint 系のプロパティしか持たない struct である。したがって疑似状態の変化は常に Paint dirty（`ChangeKind.Color` 相当）で済み、ホバーで Layout が走ることは構造的に起こらない。

```csharp
[Flags]
internal enum PseudoState : ushort   // 行 B1 で byte から広げた（§13.1「疑似状態 Checked」）
{
    None = 0, Hovered = 1 << 0, Pressed = 1 << 1,
    // K1（§7「キーの入力とフォーカス」）
    Focused = 1 << 2,        // フォーカスしているノード
    FocusVisible = 1 << 3,   // Focused で、最後の入力がキーボード（輪を見せる）
    FocusWithin = 1 << 4,    // 自分か子孫が Focused
    Disabled = 1 << 5,       // 自分か祖先が Disabled（受け継いだ値。自分の印は NodeInput.Disabled）
    Open = 1 << 6,           // P02d4。開いているポップアップのアンカー（§7.3「アンカーの Open」）
    DragOver = 1 << 7,       // DD1。受けるドラッグが上にあるドロップ先（§7「ドラッグ＆ドロップ」）
    Checked = 1 << 8,        // B1。選ばれた切り替えボタン（§13.1「疑似状態 Checked」）
    Selected = 1 << 9,       // 行 B4 の実装の 4a（PR #1138）が入れる（問い 22 で決定。PP1 の実装の 2 つ目も使う）。一覧の選ばれた行と候補の一覧の選んでいる行（§13.1「一覧とデータの組」「候補の一覧」）
}
// ushort の 16 ビットのうち 10 ビットを使う。Selected を足してもノードの大きさは変わらない。見た目の置き場所は §13.1「候補の一覧」の「見た目の口」

public readonly record struct PaintStyle  // レイアウトに影響するプロパティは持たない
{
    public Paint? Background { get; init; }     // NodeVisual と同じ型（色かグラデーション）
    public Color? Foreground { get; init; }     // 文字の色。子の文字の葉が受け継ぐ（§5.0）
    public Paint? BorderPaint { get; init; }
    public float? Opacity { get; init; }        // 0〜1
    public Matrix3x2? Transform { get; init; }  // 原点はノードの中心
    public InnerRing? InnerRing { get; init; }  // 行 B1。枠の内側の輪（色と幅）。子の上に描き、レイアウトを変えない
}

public readonly record struct InnerRing(Color Color, float Width, Color? Inside = null, float? InsideWidth = null,
    float Inset = 0, float? InsetLeft = null, float? InsetRight = null);   // 行 B1。Inside は行 B1 の 5 本目、InsideWidth は行 B3 の 7a、Inset と左右の Inset は Issue #1800（名前は PR #1813 のコメント 8298982469 で決定）
```

- **内側の輪（行 B1、PR #997 の問い 19 で決定）:** `InnerRing` は、枠の内側（内容と余白の箱の縁）に沿って、枠の内側の角丸で、幅 `Width` の線を描く。Fluent の focus-visible の inset の 1 px の影に当たる。子の後に、子の切り抜きの外で、ノードの変換と不透明度の中で描く。子が箱いっぱいに背景を塗る部品（SplitButton の 2 つの部分）でも、根のフォーカスの輪が見えるようにするためである。重ね方は他の欄と同じで、値のある状態の輪が下の輪を置き換える。疑似状態の見た目を持つノードだけが輪を探すので、持たないノードの描く段の費用は変わらない。`Inside` に色があれば、同じ幅の 2 本目の輪を 1 本目のすぐ内側に、1 本目の角丸から幅を引いた角丸で描く（行 B1 の 5 本目の問い 8。2026-12-05 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/pull/1072#issuecomment-7439858559）。WinUI のフォーカスの表示の 2 つのブラシ（`FocusVisualPrimaryBrush` と `FocusVisualSecondaryBrush`）と同じく、どの面の上でもどちらかの色が見えるようにするためである。`PaintStyle` は欄の並びの余りに 2 つ目の色を入れ、96 バイトのままだった（上限 104。今の大きさは下の「`PaintStyle` の詰め方」）
  - 2 本目の輪の幅（行 B3 の 7a。オーナーが D2 で決定、[Issue #1089 のコメント 7669766915](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7669766915)）: `InsideWidth` に値があれば、2 本目の輪をその幅で描き、角丸は 1 本目の角丸から 1 本目の幅を引いたものにする。`null` は 1 本目と同じ幅である。Fluent の円の形のタブは、外に 2 の輪、内に 1 の輪を描く（react-tabs の `useTabStyles.styles.ts` 327〜341 行目）。`PaintStyle` は幅を `Half` の欄と印 1 つで持ち、基本の型の欄は 21 バイトで 24 にそろったままなので、大きさは変わらなかった
  - 輪を置く内側の距離（Issue #1800、PR #1813。決定（[名前と形はオーナーの答え](https://github.com/YUKIKEDA/XylemUI/pull/1813#issuecomment-8298982469)。輪の場所は [Issue #1800 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1800#issuecomment-7999611479)の決定））: `Inset` があれば、輪を枠の内側の縁からその距離だけ内側に描く。`InsetLeft` と `InsetRight` は左と右の辺だけの距離で、`null` は `Inset` である。上と下は `Inset` を使う。輪の各角の丸みは、枠の内側の角丸から、その角に接する 2 辺の距離のうち小さい方を引いたものにする。WinUI の `FocusVisualMargin` に当たる。一覧の行は輪を端から 1 内側に置き、選んだ印の帯を輪の外に見せる。列で階層を見せる一覧の行は、列の余白に合わせて左 9・右 3・上下 1 に置く（§13.1）。`PaintStyle` は 3 つの距離を 1/4 画素の 1 バイトずつで持つ（詰め方は下の「`PaintStyle` の詰め方」）。作り手の選択（画面に出ない）: 左と右は「1/4 画素の数に 1 を足した値」で持ち、0 を「無し」とする。印のビットは 8 つとも埋まっていて、距離のための印は増やせないからである。そのため距離は 0〜63.5 で、0.25 の刻みに限る。範囲の外と刻みの外の値は `ArgumentOutOfRangeException` を投げる。`Visibility` の 2 つの印は、`Visible` を 1 つ目だけ、`Hidden` を両方、どちらでもない値を 2 つ目だけで持つ。どちらでもない値は `(Visibility)255` として読み戻り、見た目を受ける設定の関数が、ノード自身の見え方と同じく `ArgumentOutOfRangeException` で断る（作り手の選択。画面に出ない）
- **`PaintStyle` の詰め方（行 B1）:** 欄を足すと `PaintStyle` は 104 バイトに、`PseudoStyles` は上限 344 を超える 368 バイトになった。文字の色と輪の色を `uint` に、不透明度を `float` に、輪の幅を `Half` にして、値があるかを 1 バイトの印に持つ形にし、`PaintStyle` を 96 バイトに戻した（`PseudoStyles` は 344 のまま。測った値は `docs/benchmarks/b1-fluent.md`）。公開のプロパティの型は変わらない。輪の幅は `Half` で持つので、2048 までの整数と、1 より小さい値の 11 ビットの精度で丸める。行 B1 の 5 本目で輪の 2 つ目の色（`uint`）を足すと、また 104 バイトになった。実行時は値の型の欄より先に基本の型の欄を並べ、8 バイトにそろえる。基本の型の欄が 19 バイトになって 24 にそろい、`Matrix3x2?`（28 バイト）と合わせて 104 になった。変換も `Matrix3x2`（24 バイト）と印の 1 ビットで持つ形にし、96 バイトに戻した。行 T14 で、文字の影の参照（`TextShadows`）を足した。背景と枠線の `Paint?` は、ブラシの参照と色と印がそれぞれ 8 バイトにそろい、1 つ 24 バイトだったので、ブラシの参照、`uint` の色、印の 1 ビットに分けた。印の 1 バイトは 8 ビットとも使うので、行 G1 の `Visibility` は自分のバイトに、無しを 0、有る時を値に 1 を足した数で持つ。参照が 3 つ（24 バイト）、基本の型の欄が 30 バイトで 32 にそろい、変換の 24 バイトと合わせて 80 バイトになった（`PseudoStyles` は 344 から 296）。行 T14 の後に輪を置く内側の距離（Issue #1800、PR #1813）の 3 バイトを足すと、基本の型の欄は 33 バイトで 40 にそろい、88 バイトになる。作り手の選択（画面に出ない）: 不透明度と 2 本目の輪の幅は、「無し」を NaN のビットで持ち、その 2 つの印を空けて、`Visibility` を印の 2 ビットに戻した。T14 で減らした 80 バイトを保ち、距離の範囲（0〜63.5）を変えないためである。それぞれの値は NaN のビットとの排他的論理和で持つので、既定の値の `PaintStyle` はどれも「無し」と読む。等しさはビットで比べるので、「無し」どうしは等しい。−0 は 0 にそろえて持つ。NaN の不透明度と 2 本目の幅は、`PaintStyle` の `init` が `ArgumentOutOfRangeException` で断る。基本の型の欄は 32 バイトで、80 バイトのままである（`PseudoStyles` も 296 のまま）

フラグの更新はポインタの入力の処理（§7「ポインタの入力」）が、直近に完成した表示リストのヒット領域を元に行い、その状態の `PaintStyle` を持つノードだけを Paint dirty にする。Hovered は当たったノードとその祖先に、Pressed は左ボタンで押したノードとその祖先に立つ。DisplayList 構築時に、基本のスタイルに Hovered、その上に Pressed の `PaintStyle` を重ねて解決する。その上に P02d4 の Open、DD1 の DragOver の順に重ね、K1 の 4 つは、さらにその上に FocusWithin、Focused、FocusVisible、Disabled の順で重ねる（後ほど強い。Disabled のノードは押せもフォーカスもしないので、Disabled の見た目が最後に勝つ）。Open を Pressed の上、フォーカスの 3 つの下に置くのは、開いている見た目の上に、フォーカスの輪がまだ出るようにするためである（P02d4 の Grill、Issue #588）。フラグの立て方は §7「キーの入力とフォーカス」に書く。値のある欄は下の値を置き換え、`null` の欄は下の値のまま残す（§5.0「不透明度・変換・擬似状態」、V1c の Grill）。V1c の前は `Background` と `BorderColor` が `Color?` だったが、`NodeVisual` の背景と枠線（`Paint?`）にグラデーションも重ねられるように同じ型にした。

**親の状態に従う子の見た目（行 P02d5。形はオーナーが決定、1 巡目の問い 1〜11 は [Issue #1360 のコメント 7905121129](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7905121129)、2 巡目の問い 12・13 は [Issue #1360 のコメント 7905178312](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7905178312)。どれも推奨のとおり）:** 疑似状態は、それが立つノードの見た目しか変えない。Hovered と Pressed は祖先にも立つが、子孫には立たない。だから、タブの余白にポインタが乗っても、タブの中のアイコンはホバーにならない。テーマが親の状態で子の色を変えるには、子が親の状態を読む口が要る（行 B3 の 7a の問い D3、[Issue #1089 のコメント 7669766915](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7669766915)）。

```csharp
// 親に付ける印の鍵。参照で比べる。テーマは部品の種類ごとに static readonly で 1 つ持ち、その部品のすべての実体で共有する
public sealed class StateGroup
{
    public StateGroup();
}

// ElementExtensions に足す（問い 12）
public static Element StateGroup(this Element e, StateGroup group);   // このノードを group の印の節にする。当たりの領域を書く（問い 7）
// 子の見た目。自分の一番近い祖先で、印 group を持つノードが、その状態にある間に重ねる
public static Element GroupHovered(this Element e, StateGroup group, PaintStyle style);
public static Element GroupPressed(this Element e, StateGroup group, PaintStyle style);
public static Element GroupChecked(this Element e, StateGroup group, PaintStyle style);
public static Element GroupSelected(this Element e, StateGroup group, PaintStyle style);
public static Element GroupOpen(this Element e, StateGroup group, PaintStyle style);
public static Element GroupDragOver(this Element e, StateGroup group, PaintStyle style);
public static Element GroupFocusWithin(this Element e, StateGroup group, PaintStyle style);
public static Element GroupFocused(this Element e, StateGroup group, PaintStyle style);
public static Element GroupFocusVisible(this Element e, StateGroup group, PaintStyle style);
```

- **誰が書くか（問い 1）:** 子が書く。親は印を付けるだけで、子が「印の付いた祖先がその状態にある間の見た目」を持つ。GPUI の `group` と `group_hover`・`group_active` と同じ形である（zed v1.25.3 の `crates/gpui/src/elements/div.rs` 773〜776・852〜861・1570〜1582 行目）。CSS の子孫セレクタ（Fluent v9 の react-tabs `useTabStyles.styles.ts` 158〜177 行目の `:enabled:hover .fui-Tab__icon`、fluentui `f9720c35`）と同じく、見た目を持つ子だけが費用を払う。WinUI のように親の状態が子の値を書く形（`controls/dev/TabView/TabView.xaml` 315〜334 行目の `Setter Target="IconControl.Foreground"`、`dxaml/xcp/components/vsm/VisualStateSetterHelper.cpp` 47〜52・184〜193 行目。microsoft-ui-xaml `3f2cbed9`）と、状態をシグナルで見せて Effect が書き直す形（Flutter 3.47.8 の `material/button_style_button.dart` 324〜327・396〜402・553 行目）は採らない（`docs/design-decisions.md`「行 P02d5」）
- **鍵（問い 2・12）:** `StateGroup` の物を参照で比べる。GPUI（`SharedString`）や CSS の class のように文字で名指すと、フレームの経路で文字を比べ、部品どうしで名前がぶつかる。名前を持たずに一番近い印に決める形は、閉じるボタンのように印を持ちうる部品が入れ子になると、近い方を取り違える。印のメソッドを `.Group` にしないのは、a11y の役 `SemanticsRole.Group`（`src/XylemUI.Core/Accessibility/AccessibilityTree.cs` 2366 行目）と読み違えるためである。子の側の名前は、GPUI の `group_hover` と、今の状態ごとのメソッド（`.Hovered` など、`src/XylemUI.Core/Elements/ElementExtensions.cs` 810〜908 行目）に合わせる
- **伝える状態（問い 3）:** Disabled を除く 9 つ（Hovered・Pressed・Checked・Selected・Open・DragOver・FocusWithin・Focused・FocusVisible）を、1 つずつ持つ。Disabled は今も祖先から子孫に受け継ぐ（上の `PseudoState.Disabled`）ので要らない。状態の重ね（Avalonia の `^:selected:pointerover`）は持たない。重ねが要る部品は、テーマの Effect が状態のシグナル（選択など）に合わせて見た目を差し替える。Avalonia（12.1.4 の `src/Avalonia.Themes.Fluent/Controls/TabItem.xaml` 64・69〜71・81〜83 行目）と GTK 4.18.6（`gtk/theme/Default/_common.scss` 1486〜1491 行目の `&:hover > image`・`&:checked > image`）も、親のどの状態でも子を変えられる。GPUI は hover・active・drag_over の 3 つである
- **深さ（問い 4）:** どの深さでも、自分の祖先のうち、同じ鍵の印を持つ一番近いノードの状態を読む。GPUI は prepaint で積む `GroupHitboxes` の一番上、つまり一番近い同じ名前の祖先に解き（`div.rs` 2578〜2580・4044〜4062 行目）、Avalonia の子孫セレクタは論理の祖先をすべて照らす（`src/Avalonia.Base/Styling/DescendentSelector.cs` 38〜70 行目）。ノード自身の印は読まない。ポップアップの根は窓の主の根の子でないので、たどる道はポップアップの根で止まる（問い 16、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)）
- **重ねる順（問い 5）:** グループの見た目は、同じ状態の子自身の見た目のすぐ下に置く。順は、グループの Checked、Checked、グループの Selected、Selected、グループの Hovered、Hovered、グループの Pressed、Pressed、グループの Open、Open、グループの DragOver、DragOver、グループの FocusWithin、FocusWithin、グループの Focused、Focused、グループの FocusVisible、FocusVisible、最後に Disabled である。GPUI も、group_hover、自分の hover、group_active、自分の active の順に重ねる（`div.rs` 3438〜3456・3515〜3521 行目）。閉じるボタンのように、自分のホバーの見た目を持つ子は、自分の上にポインタがある時に自分の見た目が勝つ。値のある欄が下の値を置き換え、`null` の欄が下の値を残す決まりは、ほかの状態と同じである
- **1 つのノードの鍵（問い 15、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)）:** 子は、グループの見た目を 1 つの鍵についてだけ持つ。別の鍵でグループの見た目を書くと、前の鍵の見た目を消し、新しい鍵に替える。GPUI も、要素ごとに `group_hover_style` を 1 つ持つ（`div.rs` 2158〜2160 行目）
- **当たり（問い 7）:** `.StateGroup` を付けたノードは、ハンドラも自分の見た目も無くても当たりの領域を書く（`NodeInput.WritesHitRegion`）。タブの余白のように、子の無い所にポインタがあっても、印のノードがホバーになるためである。GPUI でも、group を付けた要素は自分の hitbox を積む（`div.rs` 2578〜2580 行目）
- **フレームの経路（問い 6。引き込み）:**
  - 印は、ノードの入力の部分（`NodeInput`）に、鍵の参照と「この印で解ける、グループの見た目を持つ子孫の数」を持つ（問い 14、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)。`UiNode` は大きくならない）。数は、見た目を書いた時と消した時、印を付けた時と外した時、部分木が付いた時と外れた時に、木が数え直す。グループの見た目を持つノードが木に 1 つも無い間は、付け外しで部分木を歩かない（木の数 `UiTree.GroupLookNodes`。問い 20、[PR #1517 のコメント 7905362754](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905362754)）。どれもフレームの経路の外である
  - `SetPseudoState` は、今の「自分がその状態の見た目を持てば Paint に印する」に加えて、印のノードで、数が 0 でなく、状態が Disabled でない時に、印のノードを Paint に印する（`ChangeKind.Color`）。表示リストは Paint の印が 1 つでもあれば主の全体を作り直す（`src/XylemUI.Core/Rendering/WindowFrames.cs` 334〜352 行目）ので、子に印を配らない。数が 0 なら、今と同じく、フレームを求めない。GPUI も、グループの乗る・外れるが変わった時だけ描き直しを求める（`div.rs` 3304〜3316 行目）
  - 描く段は、グループの見た目を持つノードだけが、`DrawResolved`（NoInlining の道）の中で親をたどって、同じ鍵の印の祖先の `PseudoState` を読む。たどる費用は深さに比例し、そのノードだけが払う。見た目を持たないノードの描く費用は変わらない。今の「状態の見た目を持ち、自分の状態がある時だけ `DrawResolved` に入る」の検査は、グループの見た目を持つノードも入れる形に広げる（`PseudoStyles` の 1 つの印で読む。問い 21、[PR #1517 のコメント 7905362754](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905362754)）。状態の輪（`InnerRing`）を子の後に描く検査も同じである。GPUI も、要素が style を求める時にグループの hitbox が乗られているかを読む（`div.rs` 3436〜3456 行目）。押し出しの形（グループが子の一覧を持ち、状態が変わると子に写しのビットを立てる。WinUI の `SetAnimatedValue`、GTK 4.18.6 の `gtk/gtkcssnode.c` 915〜929 行目）は、9 つの状態が `PseudoState` の空きの 6 ビットに入らず、子の一覧を付け外しのたびに保つので採らない
  - 見た目の置き場所: グループの見た目は、`PseudoStyles` の参照の先の、書いた時に作る物（`GroupStyles`。鍵と、状態ごとの `PaintStyle`）に持つ（問い 14、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)。§2.13 の上の「見た目を持つノードだけが払う」と同じ考え。`PseudoStyles` は、問い 21 の印を足しても今の上限 344 バイトに収める。実装の 1 つ目が `WindowInputTests.Sizes_NodeAndLooks_StayWithinTheirBounds` で確かめる）。実装の 1 つ目で、`PseudoStyles` は欄が詰まって 344 バイトちょうどだったので、Pressed と Disabled の見た目を `PaintStyle?` でなく値と 1 バイトの印に分けて持つ形にした。`PaintStyle?` の印は詰め物を含めて 8 バイトを取るので、2 つ分の 16 バイトに `GroupStyles` の参照と問い 21 の印が入り、344 バイトのままである（公開の型は変わらない）。`GroupStyles` は、`PseudoStyles` と同じく Hovered と Pressed を自分に持ち、Checked・Selected・Open・DragOver とフォーカスの 3 つは、最初に書いた時に作る `RareStyles`・`FocusStyles` に持つ（248 バイト。9 つを並べると 960 バイトになる）。`NodeInput` は鍵の参照の 8 バイトで 120 から 128 バイトになり、数の `int` は詰め物に入った。測った値は `docs/benchmarks/p02d5-state-group.md` にある
  - 割り当て: 見た目の setter は、ほかの状態の見た目と同じく、同じ値なら何もせず、2 回目からは割り当てない。状態が変わるフレームは割り当てない（§11.3 の Zero-Alloc の場面 2「ホバーの出入り」に、グループの見た目を持つ子を入れる）
  - 測ること（実装の 1 つ目の PR）: main と比べた `frames --tree`（1,000 の箱）の描く段、グループのホバーの変化 1 回の時間（今のホバーの変化は 0.189 µs、行 K1a）、グループのホバーのフレームの Zero-Alloc、`UiNode`・`PseudoStyles`・`NodeInput` の大きさ（`WindowInputTests.Sizes_NodeAndLooks_StayWithinTheirBounds`）
- **描く関数:** 描く関数（`DrawFunc`）にグループの状態を渡す公開の口は足さない。Fluent の Checkbox の印と Slider の進みのように、テーマが描く関数で描くものは、Primitives の中で根の状態を読む（`Primitive.StatesOf`。問い 17、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)）
- **状態の間だけ見せる（行 G1、Issue #1795。決定（[§13.3 の提案 9](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8016729746)））:** `PaintStyle` に `Visibility?` を足し、状態の見た目（`.Hovered` など）とグループの見た目（`.GroupHovered` など）に書けるようにする。その状態の間、ノードの `Visibility`（`.Visibility` で書いた値）を置き換える。見えない間の意味は今の `Visibility.Hidden` と同じで、場所を取ったまま、描かず、当たらず、フォーカスを取らず、a11y の木に出ない。ただし、`GroupFocusWithin` か `Focused` の見た目で見せるノードは、見えない間も Tab の順に残す（決定（[Issue #1795 のコメント 8014500308](https://github.com/YUKIKEDA/XylemUI/issues/1795#issuecomment-8014500308)）。次の行から Shift+Tab で戻った時に飛ばさないため。Fluent v9 の表の行のボタンも、`opacity` を 0 にするだけで隠し、行の `focus-within` で見せる）。一覧の行のボタンは、`.Visibility(Visibility.Hidden)` で始め、行の印の `GroupHovered` と `GroupFocusWithin` に `new PaintStyle { Visibility = Visibility.Visible }` を書く。Z の `visible_on_hover` も、`invisible()` で始めて `group_hover` で `visible()` にする（zed v1.25.3 の `crates/ui/src/traits/visible_on_hover.rs` 12〜16 行目）
  - ノードに直接書いた状態の見た目の `Visibility` は、ホバーのように当たりで立つ状態には効かない（見えない間は当たらないので、状態が立たない）。そのため、意味があるのはグループの見た目と、フォーカスや選択のように当たり以外で立つ状態である。この形を受け付けるのは、規則を 1 つにして、ほかの欄と同じに書けるようにするためである
  - フレームの経路: 見た目の `Visibility` は、描く段では読まない。状態が替わって重ねる見た目の `Visibility` の結果が替わった時に、`SetVisibility` と同じ道（`src/XylemUI.Core/Layout/UiTree.cs` 3680〜3708 行目。`NodeInput.Invisible` を書き、Paint に印し、フォーカスの順を作り直し、a11y の木に印する）を通す。グループの見た目の `Visibility` を持つ子は、印の数（上の「フレームの経路」の数）と同じく数え、0 の間は状態の変化で何も歩かない。ノードの元の `Visibility` は別に持ち、見た目が外れた時に戻す
  - 割り当て: 状態が替わるフレームは割り当てない。§11.3 の Zero-Alloc の場面 2「ホバーの出入り」に、グループの見た目で見せるボタンを入れる
  - 測ること（実装の PR）: 1,000 行の一覧で行のホバーが替わる 1 回の時間と、そのフレームの割り当て。a11y の木の更新を含む
  - 実装の 1 つ目が置いた形: 見た目が `Visibility` を持つかは、`PseudoStyles` の 2 つの印（自分の見た目の `OwnShows` と、グループの見た目の `GroupShows`）に持つ。どちらも詰め物に入り、`PseudoStyles` は 344 バイトのままである。`PaintStyle` も、値と印が詰め物に入り、96 バイトのままである（行 T14 で 80 バイトになった。上の「`PaintStyle` の詰め方」）。印の数は、`NodeInput.GroupShowDependents`（`int`）に持つ。`NodeInput` は 128 バイトちょうどで空きが 1 バイトだったので、まれに使う 6 つの `bool`（`Unselectable`・`SelectsText`・`IsItemSet`・`HitTestInvisible`・`Invisible`・`Swipes`）と、ノードの元の `Visibility`（`OwnInvisible`）を 1 バイトのビットにまとめ、空いた所に数を入れた。128 バイトのままである。状態の変化は、自分の見た目が `Visibility` を持つノードと、数が 0 でない印でだけ、解き直しに入る（`UiTree.ShowOnStateChange`）。解き直しは、描く段と同じ順（`WindowFrames.LookOrder`）で、立っている状態の見た目のうち、`Visibility` を持つ一番強いものを取る。Tab の順に残すのは、自分の `Visibility` で見えないノード（祖先やレイアウトで見えないノードは残さない）で、自分の `Focused` の見た目か、`GroupFocusWithin` の見た目が `Visible` を書き、後者では同じ鍵の印の祖先がある時である。印の祖先が無いと、フォーカスが来ても見えないためである（上の「残しても、見えないボタンにフォーカスが留まることは無い」）。テストは `XylemUI.Desktop.Tests` の `StateVisibilityTests` と `TodoTests`、割り当て 0 は `WindowInputTests.SteadyState_HoverPressAndRehit_AllocateNothing` と `StateVisibilityTests.SteadyState_HoverOfTheRows_AllocatesNothing` で、どちらも a11y の木を作らない。a11y の木を作ると、見せ直したノードごとに a11y のノード 1 つ（288 バイト）を作る。`.Visibility` で見せ直した時と同じで、まだ決めていない（PR の問い）。時間は E2E の場面 `group-show` で測る
- **使う所（問い 9・10・13・19）:** Fluent のテーマ（§13.1「タブの組」の 7a の D3、§13.1 の PR #1143 の問い 4）。
  - 選ばれた下線のタブのアイコン: タブの箱に鍵を 1 つ付け、自分の色を持たないアイコンに、グループの Hovered と Pressed の `Foreground` を `colorCompoundBrandForeground1Hover`・`Pressed` で書く（`useTabStyles.styles.ts` 158〜167 行目）。円の形のタブは、アイコンが色を受け継ぐ（同 184〜186 行目）ので書かない
  - ハイコントラストの文書のタブの閉じるボタン: グループの Hovered と Pressed を、背景が透明、字が `HighlightText` で書く（`TabView.xaml` 320〜321・330〜331 行目、`controls/dev/TabView/TabView_themeresources.xaml` 206〜207・213〜214 行目）。明と暗では、WinUI の値がホバーと押下で休みの時と同じ（同 47〜60・125〜138 行目）なので書かない
  - Checkbox と Radio: 印の箱の Hovered・Pressed を、根の印の GroupHovered・GroupPressed に替え、印の色も根の状態で選ぶ（react-checkbox `useCheckboxStyles.styles.ts` 39〜80 行目、react-radio `useRadioStyles.styles.ts` 61〜110 行目）。Slider: つまみの見た目をグループの見た目に替え、進みの色も根の状態で選ぶ（react-slider `useSliderStyles.styles.ts` 72〜83 行目）。値とハイコントラストの値は今のまま（問い 13）
  - CompoundButton の副題（問い 19、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)。react-button の `useCompoundButtonStyles.styles.ts`）: 副題の節に、休みの時の色と、ボタンの根の印のグループの Hovered・Pressed を書く。Secondary と Outline と Subtle は、休み `colorNeutralForeground2`、ホバー `colorNeutralForeground2Hover`、押下 `colorNeutralForeground2Pressed`（21〜35・56〜58・82〜100 行目）。Transparent は、ホバー `colorNeutralForeground2BrandHover`、押下 `colorNeutralForeground2BrandPressed`（115〜131 行目）。Primary は、どの状態でも `colorNeutralForegroundOnBrand`（59〜74 行目）。使えない時は `colorNeutralForegroundDisabled`（154〜170 行目）。ハイコントラストでは、ホバーと押下が `Highlight`（39〜53 行目）、Subtle は `Canvas`（102〜113 行目）、Primary は休みの時が `HighlightText`（76〜80 行目）、ホバーと押下が `Highlight` である（76〜80 行目の規則は `@media (forced-colors)` の中の `.secondaryContent` で、39〜53 行目の `:hover .secondaryContent` のほうが詳細度が高い。いつも `HighlightText` にすると、ホバーと押下の背景の `HighlightText` に重なって見えなくなる。[Issue #1360 のコメント 7909034754](https://github.com/YUKIKEDA/XylemUI/issues/1360#issuecomment-7909034754) でオーナーが決定）、使えない時は `GrayText`（173〜190 行目）。Fluent の押下の規則は `:hover:active,:active:focus-visible` で、XylemUI の Pressed に当たる
  - CompoundButton のアイコン（問い 19）: Fluent の CompoundButton は Button の規則をそのまま使う（`useCompoundButtonStyles.styles.ts` 318 行目の `useButtonStyles_unstable`）。アイコンにだけ色を書く規則は Subtle にしかなく、ホバー `colorNeutralForeground2BrandHover`、押下 `colorNeutralForeground2BrandPressed`、ハイコントラストでは `Highlight` である（react-button `useButtonStyles.styles.ts` 205〜206・220〜221・229〜237 行目）。ほかの見た目では、アイコンはボタンの文字の色を受け継ぐので、今のままで合う。行 B1 の記録にあった「ホバーの `colorBrandForeground1`」は、2 つのファイルのどちらにも無かった。Subtle のアイコンの規則は Button の規則なので、`ButtonDress` を使う Subtle のボタンすべて（CompoundButton に限らない）のアイコンに、グループの Hovered・Pressed で写す（問い 22、[PR #1517 のコメント 7905362754](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905362754)）
  - Switch のつまみ（問い 19。react-switch の `useSwitchStyles.styles.ts`）: 溝の Hovered・Pressed を、根の印のグループの Hovered・Pressed に替える。値は今のままである（チェックしていない時は 132〜155 行目、チェックした時は 158〜178 行目、ハイコントラストは 212〜229 行目）。Fluent の隠れた input は溝と余白の幅しかない（104〜106 行目）。それでも、ラベルの上のホバーと押下は input の `:hover`・`:active` になる。ラベルが `htmlFor` で input を指し（`useSwitch.tsx` 109 行目）、HTML は、`:hover`・`:active` のラベルが指すコントロールも `:hover`・`:active` とするからである（HTML Living Standard「Pseudo-classes」、`:active` と `:hover` の項）。Checkbox と Radio も同じ形である
- **テスト（問い 11）:** `XylemUI.Core.Tests` は、`WindowInput` にポインタの移動と押下を入れ、子の解いた色を表示リストから読む。深さ、一番近い祖先、入れ子の同じ鍵、自分の印を読まないこと、重ねる順、Disabled、状態が外れた時に消えること、付け外しと鍵の付け替えでの数、数が 0 の時にフレームを求めないこと、当たりの領域を確かめる。割り当て 0 のテストは、グループのホバーの出入りのフレームを測る。`XylemUI.Theme.Fluent.Tests` の golden で、上の件（タブのアイコンの明と暗、ハイコントラストの閉じるボタン、Checkbox・Radio・Slider・Switch のラベルの上のホバーと押下、CompoundButton の副題の 5 つの見た目、`ButtonDress` を使う Subtle のボタンのアイコン、それぞれのハイコントラストのホバーと押下）を確かめる
- **実装の分け方（問い 18、[PR #1517 のコメント 7905283092](https://github.com/YUKIKEDA/XylemUI/pull/1517#issuecomment-7905283092)）:** 実装の 1 つ目が Core の口とそのテストと測ること、実装の 2 つ目が、上の「使う所」の Fluent のテーマの件と golden である

**Reactive Context（形は RC1 の Grill でオーナーが決定、Issue #827）:** 親から子孫へ値を暗黙に渡すため、Scope ツリー（§2.3）に値を置く。値は、引いた時に**1度だけ** Scope の親をたどって探す静的な仕組みであり、Context の値自体が変わったときに子孫へ通知する仕組みは持たない。変化させたい値（テーマ、言語、OS の見た目等）は `IReadOnlySignal<T>` 自体を置き、子孫はその Signal を読む。テーマ切り替えは `IReadOnlySignal<FluentTheme>` の更新で実現する。密度は別の値として置かず、テーマの値の欄である（§13.2「テーマの土台」）。ロケールも同じ形で配る（§4.11）。行 RC1 で作った（`src/XylemUI.Core/Reactive/Context.cs`、Issue #838）。

```csharp
public sealed class Context<T>
{
    public Context();                                        // 既定値なし
    public Context(T defaultValue);                          // 既定値あり
    public Element Provide(T value, Func<Element> body);     // body を新しい子の Scope で実行し、その要素を返す
    public T Use();                                          // 近くに置かれた値、無ければ既定値、それも無ければ InvalidOperationException
    public bool TryUse([MaybeNullWhen(false)] out T value);  // Use と同じ順に引き、値も既定値も無ければ false。今の Scope が無ければ例外
}

// アプリの例: 設定の画面の見本だけを、別のロケールで出す
static class AppContexts
{
    public static readonly Context<IReadOnlySignal<Locale>> PreviewLocale = new();   // 既定値なし
}

static Element Settings(IReadOnlySignal<Locale> previewLocale) =>
    Column(Text("Settings"), AppContexts.PreviewLocale.Provide(previewLocale, () => Column(Preview())));

static Element Preview()
{
    // 作る時に 1 度だけ引き、シグナルを変数に取っておく（勧める形）。
    // Text(() => …) の中で Use() を呼んでも動くが、書き直すたびに引き直す
    IReadOnlySignal<Locale> locale = AppContexts.PreviewLocale.Use();
    return Text(() => Greeting(locale.Get()));   // Greeting はアプリの関数。ロケールが変わると、この文字だけが書き直される
}
```

- **鍵は文脈のオブジェクト:** 鍵は型ではなく、`Context<T>` の値にする。値を置く側と引く側は、`public static readonly Context<IReadOnlySignal<Locale>> Locale = new(…);` のように作った同じオブジェクトを使う。型を鍵にすると、同じ型の値を 2 つ置けない。たとえば前景の色と強調の色を、どちらも `IReadOnlySignal<Color>` で置くとぶつかる。Flutter は型を鍵にした表を持ち（Flutter 3.47.8 の `packages/flutter/lib/src/widgets/framework.dart` 5055 行目の `PersistentHashMap<Type, InheritedElement>`）、`Theme.of` は非公開の型 `_InheritedTheme` で引いてぶつかるのを避ける（`packages/flutter/lib/src/material/theme.dart` 123〜124 行目）。GPUI は、アプリ全体に型ごとに 1 つの値を持ち（zed v1.25.3 の `crates/gpui/src/app.rs` 871 行目の `globals_by_type`）、zed のテーマの一覧は非公開の型 `GlobalThemeRegistry` で包んで置く（`crates/theme/src/registry.rs` 44・60 行目）。Avalonia は、受け継ぐ値をプロパティのオブジェクトで引く（Avalonia 12.1.4 の `src/Avalonia.Controls/Documents/TextElement.cs` 37〜41 行目の `FontSizeProperty`）。XylemUI の鍵は、Avalonia のプロパティと同じく、オブジェクトそのものである。同じ鍵の値が重なったら、近い方（今の Scope に近い祖先で置いた値）が勝つ。Flutter も、子は親の表を受け継ぎ、`InheritedElement` が自分の型の項目を上書きする（`framework.dart` 5129〜5132・6272〜6277 行目）
- **値が無い時:** 鍵は既定値を持てる。`Use` は、近くに置かれた値があればそれを、無ければ鍵の既定値を返し、既定値も無ければ `InvalidOperationException` を投げる。例外にしない `TryUse` は、同じ順に引いて、値も既定値も無ければ `false` を返す。値がシグナルの鍵（ロケール、ロケールの表と 24 時間表示（§4.11、行 LC2）、OS の見た目、テーマ）は既定値を持たず、ウィンドウが根で必ず置く（Issue #838 の Grill でオーナーが決定。下の「テストとウィンドウ」）。`Signal.Create` は UI スレッドを求めるので（`src/XylemUI.Core/Reactive/Signal.cs` 16〜19 行目）、static の初期化子ではシグナルの既定値を作れない。既定値を遅れて作る口（`Context<T>(Func<T>)`）は足さない。遅れて作ったシグナルはプロセスに 1 つになり、ウィンドウの間でも、同じスレッドで走るヘッドレスのテストの間でも共有されて、あるテストの書き込みが次のテストに残るからである。そのため、ウィンドウの外（素の `Scope.Create` だけのテストなど）でこれらの鍵を `Use` すると、`InvalidOperationException` になる。Flutter のロケールも同じ形である。`Localizations.localeOf` は祖先が無ければ例外を投げ（デバッグでは `assert` の中で、リリースではその後の null の検査で。Flutter 3.47.8 の `packages/flutter/lib/src/widgets/localizations.dart` 561〜570 行目）、根の値は `WidgetsApp` が置く（`packages/flutter/lib/src/widgets/app.dart` 1838〜1846 行目）。GPUI のテーマは、アプリの初期化で置く（zed v1.25.3 の `crates/theme/src/theme.rs` 144 行目の `cx.set_global`）。既定値を持つ Flutter のテーマ（`theme.dart` 62 行目の `_kFallbackTheme`）と下の Avalonia のプロパティは、どちらも変わらないただの値である。比べた 3 つでは、Flutter の `dependOnInheritedWidgetOfExactType` は無ければ `null` を返し（`framework.dart` 5094〜5101 行目）、`Theme.of` はそこで既定のテーマを返す（`theme.dart` 122〜138 行目）。GPUI の `global` は無ければ panic し、`try_global` は `None` を返す（`app.rs` 2385〜2399 行目）。Avalonia のプロパティは既定値を持ち（`TextElement.cs` 40 行目の `defaultValue: 12`）、資源は親をたどって無ければ `false` を返す（`src/Avalonia.Base/Controls/ResourceNodeExtensions.cs` 83〜97 行目）
- **置き方は、本体を包む形だけ:** `Provide(value, body)` は、`body` を今の Scope の子の新しい Scope の中で実行し、その Scope に値を置き、`body` が返した要素を返す（`Locale.Provide(signal, () => Column(…))`）。値は、その Scope の中で作ったものだけに効く。文として書く形（`Locale.Provide(signal);` の後に子を作る）は採らない。同じ Scope で先に作った要素には効かず、書く順で結果が変わるからである。要素の拡張メソッドの形（`Column(…).Provide(Locale, signal)`）も採らない。要素を作った後に呼ぶので、子を作る時には値がまだ無く、子に届かない。`Provide` が作る Scope は、ほかの Scope と同じく、親の Scope と一緒に破棄される
- **ポップアップの中身は、宣言した場所の値を引く:** メニュー・ツールチップ・ダイアログ・Select の中身は、`.Menu()` などを呼んだ所に置かれた値を引く。ポップアップの層（§7.3）は木の上では別の所にあるが、Scope ツリーでは、呼んだ所の下にある。`PopupBlock.Create` は、呼んだ時の今の Scope の子にポップアップの Scope を作り（`src/XylemUI.Core/Popups/PopupBlock.cs` 89〜95 行目）、中身はその Scope の子の Scope で作る（同 279〜288 行目）。メニュー・サブメニュー・メニューバー・右クリックのメニュー・Select・ツールチップ・ダイアログは、どれも部品を作る時に `PopupBlock.Create` を呼ぶ（`src/XylemUI.Primitives/Menu.cs` 190 行目、`Select.cs` 100 行目、`Tooltip.cs` 113 行目、`Dialog.cs` 69 行目）。そのため、足す仕組みは無く、RC1 の実装はこれをテストで確かめる。Flutter の `OverlayPortal` も、オーバーレイに描く子が、自分を置いた場所と同じ `InheritedWidget`（`Theme` など）に頼れると書く（`packages/flutter/lib/src/widgets/overlay.dart` 1795〜1799 行目）。Avalonia のポップアップの根は、スタイルと資源を `Popup` から引く（`src/Avalonia.Controls/Primitives/PopupRoot.cs` 124 行目の `StylingParent => Parent`）
- **引ける所:** `Use` は、部品を作る時のほか、作った後でも、今の Scope がある所で引ける。イベントのハンドラは登録した Scope の中で動き（上の「ハンドラを動かす Scope」、`src/XylemUI.Core/Input/WindowInput.cs` 1194 行目、`src/XylemUI.Core/Input/ActionDispatch.cs` 262 行目の `Scope.TryEnter`）、Effect は、作った所の Scope の子である自分の Scope の中で動く（`src/XylemUI.Core/Reactive/Effect.cs` 138〜146 行目、`src/XylemUI.Core/Reactive/Scope.cs` 211 行目の `AllocateForEffect`）。どちらも、宣言した所から上をたどる。今の Scope が無い所（`await` の後の継続など、§2.3「`await` の後」）では、既定値を返さずに `InvalidOperationException` を投げる。既定値を返すと、祖先が別の値を置いていても既定値で動き、誤りに気づけないからである。`TryUse` も、今の Scope が無い所では `false` を返さずに同じ例外を投げる。`false` は「値も既定値も無い」ことだけを表し、Scope が無いのは呼び方の誤りだからである（PR #832 でオーナーが決定）。直し方は、`await` の前に `Scope.Current` を取っておき、`Scope.Run` の中で引くことである。今の Scope が無い所で作った Effect は、親の無い自分の Scope を持つ（`src/XylemUI.Core/Reactive/Scope.cs` 344〜351 行目）。その中の `Use` と `TryUse` も、同じ理由で同じ例外を投げる（Issue #838 の Grill でオーナーが決定）。その Effect の中で作った Scope と Effect から引く時も同じである。ただし、その Effect の中で `Provide` した値は、その中から引ける。例外にするのは、値が見つからなかった時だけである。中で置いた値は、祖先を見なくても正しく決まるからである。破棄された親の下で作った Scope と Effect（自分を破棄した Effect が、走っている間に作ったもの。同じ `Scope.cs` 344〜351 行目）も、属する所が無いので、同じ扱いにする（PR #839 でオーナーが決定）。ウィンドウの根の Scope も親を持たないが、こちらは正しい使い方なので、鍵の既定値を返す。この 2 つを見分ける印を Scope に持つ。行 MW1 からは、窓の根はアプリの根の Scope の子になり、親を持たない正しい Scope はアプリの根になるので、印はアプリの根に付ける（§6.0.1「Scope の持ち主とアプリの根」）。印で Scope の大きさが変わるかは、下の置き場所の 3 案と一緒に測る。**Computed の中では引けない**（同じ決定）。Computed が計算している間の `Use` と `TryUse` は、`Scope.Create` などと同じ検査（`Scope.cs` 336〜342 行目の `VerifyNotInComputed`）で `InvalidOperationException` を投げる。Computed は Scope を持たず（§2.2「Computed の所有」）、関数は読んだ側の Scope の下で走る（`src/XylemUI.Core/Reactive/Computed.cs` 163〜165 行目、`Computation.cs` 146〜152 行目）。Effect の再実行では、Effect が自分の Scope に入る前に Computed が計算し直され（`Effect.cs` 125 行目が 138〜139 行目より先）、結果はキャッシュされるので、引く値は最初に読んだ所で決まってしまう。使う側は、作る時にシグナルを引いて変数に取り、Computed の中ではそれを読む。Flutter は、引く所をいつも宣言した要素（`BuildContext`）に固定し、`initState` の中では例外にする（`framework.dart` 2417〜2420・6066〜6070 行目）。Avalonia の資源の束縛は、作った時のコントロールから引く（`ResourceNodeExtensions.cs` 194〜198 行目）。GPUI の値はアプリ全体に 1 つである。SolidJS は、memo を含む計算が作られた時の文脈を持ち、走る間は自分を所有者にするので、memo の中の `useContext` は宣言した所の値を引く（solid v1.9.16 の `packages/solid/src/reactive/signal.ts` 1457〜1458・1406・1223〜1228 行目）。XylemUI はこの形を採らない。Computed は Scope に持たれず、Scope が破棄された後も生きるので（§2.2「Computed の所有」）、作られた時の Scope を覚えても、引く先が無くなる場合がある。Computed ごとに欄が 1 つ増え、計算のたびに Scope の切り替えが入る（測っていない）。Scope の操作は Computed の中ではすでに例外であり、それと揃える。`Provide`・`Use`・`TryUse` は、ほかの公開の API と同じく UI スレッドで呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12）。鍵のコンストラクタは既定値を持つだけなので、static の初期化子がどのスレッドで走っても呼べる
- **値の置き場所（3 案を測って、Issue #838 でオーナーが決定）:** Scope ごとに、親から受け継いだ値のリストの頭を持つ。Scope を作る時に親の頭を写し、値を置いた Scope は、その前に自分の値をつなぐ。引く時は親をたどらず、リストを頭から見て、鍵が同じ最初の項目を返す。Flutter と SolidJS も、親から受け継いだものを各ノードが持ち、引く時に親をたどらない（上の `framework.dart` 5129〜5132・6272〜6277 行目、solid v1.9.16 の `signal.ts` 1457〜1458 行目）。あちらは表を写すが、XylemUI はリストを共有するので、Scope を作る時に写すのは頭 1 つである。リストの頭は、世代のない 4 バイトの番号で持つ。値の項目は、置いた Scope が破棄される時に解放され、その下の Scope はそれより先に破棄されるので、古い番号を引く Scope は残らない。リストが親の頭に着く前に終われば、不変条件の違反である。測った値（NativeAOT、`docs/benchmarks/rc1-context.md`）: 引く時間は、深さ 1・10・50・100 のどれでも約 8.8 ns で、鍵が 10 個置かれた下で最も遠い鍵を引くと約 14 ns になる（上で置かれた鍵の数に比例する）。`Provide` は割り当てない。**目標にしていた「値を置かない Scope は何も払わない」は満たしていない。** Scope 1 つは 96 → 104 バイトになり、値の無い Scope を作って捨てる時間は 58.1 → 63.7 ns になった。採らなかった 2 案は、親を 1 つずつ上がる形で、深さ 100 で 268 ns（Scope ごとにリストを持つ）と 405 ns（Scope には印だけを持ち、リストは別の表）だった。後者だけが Scope の大きさを変えない
- **メニューの文脈のノード:** メニューは、文脈のノード（§7「メニューの項目が動作を指す形」の「文脈のノードの持ち方」）を、Reactive Context で項目に渡す（行 RC1 で載せ替えた）。パネルを `Provide` で包み、項目とサブメニューは作る時に引く。この鍵では「値が無い」は「メニューの外」という正しい答えなので、属する所の無い Effect の中でも、値が無ければ例外にせず、メニューの外として読む（フレームワークの中だけの引き方 `TryUseInside`。PR #846 のレビューの意見を、オーナーが決定）。開いた後にパネルの中の `Show` や `For` が作った項目も、Scope のリストから同じ値を引く。載せ替える前は、パネルを作る間はスレッドごとの値で、開いた後はポップアップの根ごとの表で渡していた。メニューバーの場面（`menubar`）のフレームの割り当ては、載せ替えの前後で変わらない（メニューの間を動くフレームは 0 バイト、切り替えるフレームは 36,264 バイト。`docs/benchmarks/rc1-context.md`）
- **起動の口:** 窓の根は、URI とファイルを OS の既定のアプリで開き、ファイルをエクスプローラで選んで示す口を、鍵 `Launcher.Current`（`Context<ILauncher>`、既定値なし）で置く。HyperlinkButton と文の中のリンクはこれを引き、テストは偽物を `Provide` で木の一部に置ける（§6.0「URI を開く口」は行 PL2、「ファイルを開く口と選んで示す口」は行 PL3。行 PL2 の名前 `IUriLauncher`・`UriLauncher.Current` を、行 PL3 で改めた）
- **テストとウィンドウ:** テスト用の入口は足さない。テストは、アプリと同じ書き方で根の関数を包む（`HeadlessApp.StartAsync(() => FluentTheme.Current.Provide(sig, () => …))`）。テーマの根の包みは、`HeadlessOptions.RootWrapper` で渡す（行 TH1、§13.2「テーマの鍵」）。ウィンドウは、根でロケールと OS の見た目と文字の倍率（`TextScale.Current`、行 AX11、§4.17「読む口」）と、窓ごとの `WindowSurface` を置く（行 LC1 と TH1。§4.11「配り方」、§13.2「OS の見た目（Core）」と「根の箱」）。値がシグナルの鍵（上の「値が無い時」）を根で置く所は、デスクトップとヘッドレスの両方が使う窓の核の根（`src/XylemUI.Core/Platform/WindowCore.cs` 161〜211 行目の `Mount`。行 PL1 の前は `DesktopWindow` と `HeadlessApp` がそれぞれ `Mount` を持っていた）であり、テストはアプリと同じ値を引く。ウィンドウが置くには、鍵と値の型が `XylemUI.Desktop` と `XylemUI.Testing` から見える層に要る。ロケールと OS の見た目（`SystemAppearance`）は Core の型である。テーマの鍵と値の型（`FluentTheme`）は Theme.Fluent に置く。デスクトップの窓は、アプリが `[assembly: WindowTheme(typeof(FluentRoot))]` で選んだ時だけ、生成したモジュール初期化子が書いた根の包みを通して置き、ヘッドレスの窓は `HeadlessOptions.RootWrapper` の包みを通して置く（行 TH1、§13.2「テーマの鍵」。層を決めるのは行 TH1 だと PR #839 のレビューで決め、Issue #879 の Grill でオーナーが決定。包みの付け方は PR #882 のレビューの後、同じ Grill でオーナーが決定）

**ホットリロード（行 H1 の Grill、Issue #1752。問い 1〜4・6・7 と、戻す場所と乗せている印は 2026-12-23 にオーナーが決定）:** 開発時の JIT 実行で .NET Hot Reload（`dotnet watch`）を使い、書き換えた後もコンポーネント関数のローカルな Signal を残す。決め直す前は、ローカルな Signal を残さなかった。その理由は仕組みの規模で、要件と比べていなかった（Issue #54）。

- **届くもの:** 更新は `[MetadataUpdateHandler]` の `ClearCache`・`UpdateApplication` で受ける（dotnet/runtime release/10.0 の `MetadataUpdateHandlerAttribute.cs` 13〜23 行目）。渡されるのは変えた型と足した型だけで、メソッドは渡されない（dotnet/sdk release/10.0.1xx の `HotReloadAgent.cs` 231〜250 行目）。Issue #1752 のスパイクでも、ラムダとローカル関数は、外の型か入れ子のクロージャの型として届いた。
- **どこから作り直すか（問い 4）:** 更新のたびに、開いている窓すべてを窓の根から作り直す。届くのは型だけで、`Child()` のような普通のメソッドの呼び出しは、フレームワークから見えない。そのため、部分木だけを作り直すと、別の型にある子の関数の書き換えを取りこぼす。Flutter も木全体を build し直す（`Element.reassemble`、Flutter 3.47.8 の `framework.dart` 3767〜3772 行目）。
- **残す Signal（問い 1）:** コンポーネント関数の中で `Signal.Create`・`Signal.CreateList` で作った Signal を残す。Flutter は要素が持つ `State` を残す（同 5955〜5958 行目）。作り直した関数が同じ Signal を作る所では、新しい Signal を作らず、前の Signal を値ごと返す。変数の名前と型はそのままで初めの値だけを書き換えた時も、今の値を残す（2026-12-23 にオーナーが決定、[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7993572659)）。Flutter は `State` を残したまま、reassemble の後に `build` を呼び直す（`framework.dart` 1040〜1042 行目、`StatefulElement.reassemble` は 5955〜5958 行目）。React は、`useState` の初めの値の文字列が変わると状態を捨てる（facebook/react main の `ReactFreshBabelPlugin.js` 428〜436 行目）。
- **同じ Signal の見分け方（問い 2）:** 見分ける名前は、それを作るメソッドの名前、作った Signal を入れる変数の名前、値の型である。React も、フックの呼び出しを左辺の名前で見分ける（facebook/react main の `ReactFreshBabelPlugin.js` 423〜425 行目）。Compose は、関数のキーを名前の道筋から作る（JetBrains/kotlin master の `DurableFunctionKeyTransformer.kt` 134〜138 行目）。
  - **キーの形（内部の選択）:** キーは、次の 3 つの組である。
    1. 呼び出しの名前: 生成器がビルドの時に、呼び出しの場所ごとに決める（下の表）
    2. Scope のキー: その `Signal.Create` を呼んだ時の、今の Scope のキー（下の表）
    3. 回数: 同じ Scope の中で、同じ呼び出しの名前の Signal を作った何回目か（0 から数える）
  - アプリから見えるのは「呼んだ場所ごとに、それぞれの Signal が残る」ことだけで、問い 2 の見分け方は変わらない。Scope のキーと回数を足すのは、同じ関数を 2 か所で呼んだ時と、ループの中で呼んだ時に、別々の Signal にするためである。スパイクでは、名前だけのキーで 2 回呼んだ `Child()` が、同じ Signal を受け取った（[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7993572659)）。
  - **呼び出しの名前（内部の選択）:** 「型.メンバー/名前:値の型」と書く。メンバーは、呼び出しを囲むメソッド・プロパティ・コンストラクターで、ラムダとローカル関数は、その外のメンバーにまとめる。

    | 書き方 | 名前 | 例のキー |
    | --- | --- | --- |
    | `var count = Signal.Create(0);` | 変数の名前 | `Counter.Root/count:int` |
    | フィールドかプロパティの初期化子（`private readonly Signal<bool> _open = Signal.Create(false);`） | フィールドかプロパティの名前。メンバーは型そのもの | `AutoCompleteState/_open:bool` |
    | 代入（`x = Signal.Create(…)`、`_f ??= Signal.Create(…)`） | 代入する先の名前 | `TextFieldState.Can/_canEpoch:int` |
    | 引数（`F(Signal.Create(0))`） | 呼ぶメソッドの名前と、引数の名前 | `Counter.Root/F.value:int` |
    | `return Signal.Create(…)` と、式の本体（`=> Signal.Create(…)`） | `return` | `Counter.Make/return:int` |
    | ほか（配列の要素、条件の式の中など） | そのメンバーの中で、名前の無い呼び出しを、ソースの順に数えた番号 | `Counter.Root/#1:int` |

    最後の行だけは、前に名前の無い呼び出しを足すと番号がずれる。ずれても、値の型が違えば初めの値で作り直す。型が同じなら、別の値が入ることがある。

    表に無い書き方は、行 H1a の実装で次のように決めた（実装者の選択）。
    - 値の型は、返す Signal の型全体で書く（`XylemUI.Signal<int>`、`XylemUI.ListSignal<Demo.Item, string>`）。`Signal.Create` と `Signal.CreateList` の呼び出しが、同じ名前でも別のキーになる。
    - 呼び出しを囲む括弧は越えて見る（`(_f ??= Signal.Create(0))` は `_f`）。
    - 条件の式（`?:`）の中と、配列やコレクションの要素は、表の最後の行（番号）にする。
    - ラムダの式の本体（`() => Signal.Create(0)`）は、`return` にする。
    - コンストラクターの引数は、メソッドの名前の代わりに型の名前を使う（`new Holder(Signal.Create(0))` は `Holder.value`）。
    - プロパティのアクセサーの中の呼び出しは、プロパティの名前をメンバーにする。
    - 初期化子の中でも、初期化子そのものでない呼び出し（`_f = new Holder(Signal.Create(0))` の引数）は、そのフィールドをメンバーにして、表の行で名前を決める。
    - 同じキーになる呼び出し（1 つのメソッドの 2 つのラムダの、同じ名前と型の変数）は、1 つのインターセプターにまとめる。動きは回数で分かれる。
    - `For`・`VirtualFor`・回る列が、行に渡す項目と番号の Signal は、キーを付けずに作る（`Signal.Create` を通さない）。項目と番号は、行の状態でなく、作り直した木の今の値である。キーを付けると、行の Scope より前に、行を持つ Scope の中で作るので、回数で前の木の別の行の Signal を受け取り、並べ替えた後の行が前の項目を読む（行 H1a のテストで見つけた）。
  - **Scope のキー（内部の選択）:** Scope のキーは、親の Scope のキーに、その Scope を作った物の印を足したものである。

    | Scope | 足す印 | 並べ替えた時 |
    | --- | --- | --- |
    | 窓の根 | 窓を開いた時に振る通し番号。アプリの中で 1 から数え、閉じた窓の番号は使い直さない。窓の一覧（行 MW1）の中の位置は使わない | 前の窓を閉じても、後ろの窓の番号は変わらない。一覧の位置にすると、閉じた窓より後ろの窓の位置が 1 つずつ前にずれ、別の窓の Signal を受け取る |
    | `Show` の分かれ（`render` と `fallback`） | 親の中で、その種類の Scope を作った何番目か、と分かれ | 前に `Show` を足すとずれる。ずれた Scope の Signal は、呼び出しの名前が合う物だけが前の値を受け取る |
    | `For` の行 | `For` の何番目かと、行の項目のキー（`For` と `ListSignal` が持つ `key` の値。`Equals` で比べる） | 並べ替えても、項目のキーで同じ行の Signal を受け取る。消えた項目の行の Signal は捨てる |
    | `VirtualFor` の行 | `VirtualFor` の何番目かと、行の項目のキー。回る一覧（`Loop`）の行は、項目のキーと、項目を繰り返した何周目か（回る一覧の輪は項目を丸ごと繰り返して持つ） | `For` と同じ。スクロールして作り直しても、見えている行は項目のキーで同じ行の Signal を受け取る。見えなくなって捨てた行の Signal は捨てる |
    | `Popup` の中身、ほかの部品が作る Scope | 親の中で、その種類の Scope を作った何番目か | `Show` と同じ |
    | Effect の Scope | 持たない（Effect は作り直すので、中で作った Signal は残さない） | — |

    `VirtualFor` の行は、オーナーの答え「一覧の行は項目のキーで探し、ほかは並びの順で探す」（問い 6、[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810103)）から決まる。並びの順にすると、スクロールした一覧の行の状態が、作り直した後に別の項目へ移る。

    「何番目か」は、上の表の「親」を、キーを持ついちばん近い上の Scope とし（Effect の Scope は越える）、その下で同じ種類の生きている Scope が持っていない、いちばん小さい番号にする（実装者の選択、行 H1a）。順に作れば 0、1、2 になり、閉じて開き直したポップアップは前の番号に戻る。種類は、Scope を作った物の名前（`Scope.Create` の `owner`）である。

    Compose も、関数の中のグループを、関数の始まりからのソースの位置で見分ける（`ComposableFunctionBodyTransformer.kt` 2002〜2023 行目）。前にグループを足すと位置がずれるのは、Compose も同じである。
  - **Scope の外の Signal:** 窓の根の関数の外（`XylemApp.Run` の `start` や、静的なフィールド）で作った Signal は、作り直しで作り直されないので、そのまま残る。Scope の外で作り直しの間に呼ばれた `Signal.Create` は、前の Signal を探さずに新しく作る。
  - **キーを付ける所（2026-12-23 にオーナーが推奨の案を選んで決定、[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7994084724)）:** アプリのコードだけでなく、XylemUI の部品の中の `Signal.Create`（例: AutoComplete の候補の一覧の `_open`、`src/XylemUI.Primitives/AutoComplete.cs` 161 行目）にもキーを付け、部品が中に持つ状態も残す。Flutter は、アプリとライブラリのウィジェットを区別せず、どの `State` も型と位置で残す（`Widget.canUpdate`、`framework.dart` 382〜384 行目）。
  - **生成器が書く物（内部の選択。部品の中の状態を残す決定から決まる）:** XylemUI の生成器が、`Signal.Create`・`Signal.CreateList` の呼び出しごとに `[InterceptsLocation]` を書き、キーを渡して前の Signal を探す関数へ呼び替える。部品のパッケージは Release でビルドするので、インターセプターはどの構成でも書く。その本体は `KeptSignals.IsActive` で分け、偽の枝では今の `Signal.Create` を呼ぶ（行 H1a の実装で、Grill の時の `MetadataUpdater.IsSupported` から変えた。作り手の選択）。`KeptSignals` は、生成したコードがアプリと部品のアセンブリから呼ぶので公開の型にし、エディターの候補には出さない（`EditorBrowsable(Never)`）。`IsActive` は、初めは `MetadataUpdater.IsSupported` の値を持つ。`MetadataUpdater.IsSupported` を直に使わないのは、テストが `dotnet watch` の外で切り替えるためである。NativeAOT の発行では、`XylemUI.Core.targets` が機能スイッチ `XylemUI.HotReload.IsSupported` を false にし、ILC が `IsActive` を定数の false に畳む（`[FeatureSwitchDefinition]`、記録の値の文字と同じ仕組み）。NativeAOT ではこの枝の中身とキーの文字列が exe に残らない（Issue #1752 のスパイク `HotReloadAot1752`）。Scope のキーと回数は、Scope の横の表に持ち、この表も `IsActive` の時だけ作る。
  - インターセプターのメソッドの名前は、キーから作る（内部の選択）。リストの順番から作ると、書き換えていないメソッドの IL が前と同じ名前を呼び続けるので、別の場所の Signal を受け取る（スパイクで、前に Signal を 1 つ足すと、書き換えていない `Child()` が別の関数の Signal を受け取った。[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7993572659)）。
  - スパイクでは、次の書き換えで `dotnet watch` が差分を当て、Signal が残った: ラムダの書き換え、呼び出しの上の行の書き換え、前への Signal の追加、`Show` に渡したラムダの中の Signal。変数の名前と型を変えた Signal だけが、初めの値で作り直された。
- **合わない Signal（問い 3）:** 変数の名前か型が変わった Signal だけを、初めの値で作り直す。同じ関数のほかの Signal は残す。React は、シグネチャが変わると部品の状態をすべて捨てる（`ReactFreshRuntime.js` 145〜176 行目）。React のフックは順番でつながっているが、XylemUI の Signal は互いに独立した値である。前の木にあって、作り直した木に無い Signal は捨てる。
- **作り直しの手順（行 H1b の実装で決めた。実装者の選択）:** 更新は、それを当てたスレッドの `UpdateApplication` に届く。XylemUI は、UI スレッドの列に作り直しを積む。列は、それを batch の外、どの計算の外でも走らせるので、Scope の破棄が許される（計算の中の `Scope.Dispose` は投げる、Issue #1757）。作り直しは、次の順で進む。
  1. 生きている木の Signal を表からよける。
  2. 開いている窓ごとに、その窓を今の窓にした 1 つの batch の中で（窓を開く時の `Mount` と同じ。batch の終わりに走る Effect も、その窓を今の窓として見る）、同じ窓の通し番号で新しい根の Scope を作る。前の根は、まだ木に残す。すべての窓の新しい根ができてから（行 H1e。下の「作り直しで例外が出た時」）、窓ごとに 1 つの batch の中で、新しい根の節を前の根の節と入れ替え、前の根の Scope を破棄する。新しい根を先に作るので、前の木の後始末は、新しい木が受け取った Signal を消さない。前の木の Effect は、入れ替えの batch が終わる前に止まる。新しい根を作る batch の中で根の関数が Signal に書くと、前の木の Effect がその値で走る（行 H1e の実装で決めた。実装者の選択。根の関数は、ふつう作る時に Signal へ書かない）。作りかけの Scope に後始末を足すことは無い（破棄の途中の Scope への `OnCleanup` は投げる、Issue #1757）。
  3. 作り直した窓ごとに 1 フレームを走らせて並べる。見える行だけを作る一覧は、行を並べる時に作るので、このフレームの中で前の行の Signal を受け取る。隠れている窓はフレームを走らせないので、その一覧の行は、見えた時に新しい Signal で作る。
  4. 誰も受け取らなかった前の木の Signal を捨てる。
- **持ち主のある窓（行 MW1 で足した。§6.0.1 の `Window` の要素から導いた）:** 持ち主のある窓は、持ち主の新しい根が同じ場所で `Window` を呼んだ時に、開いたまま根を作り直す。場所は、上の Scope のキーで比べる。前の木の `Window` は、OS の窓を新しい木の `Window` に渡す。OS の窓を閉じて開き直さないので、ユーザーが動かした位置と大きさ、持ち主の入力を止めている状態、その窓が持つ窓も残る。窓の題名などの作る時の値は、ふつうの窓と同じで、作り直しでは変わらない。持ち主のある窓の新しい根も、ほかの窓と同じで、すべての窓の新しい根ができてから入れ替える。持ち主のある窓の根の関数が投げた時も、どの窓も前の画面のまま残る（下の「作り直しで例外が出た時」）。入れ替える順は、持ち主のある窓が先、持ち主が後である。持ち主の前の木を先に破棄すると、その中の `Window` が、開いたまま残す窓を閉じるからである。新しい木に初めて出た `Window` は、作り直しが終わってから開く。新しい木に同じ場所の `Window` が無ければ、窓は問わずに閉じる。
- **窓の外でアプリが持つ物（行 H1b の実装で決めた。実装者の選択）:** 1 つの欄にだけ渡せる `FieldValidation` と `TextEditing` を、アプリが根の外で持つことがある。作り直しは新しい根を先に作るので、新しい木の欄が受け取る時、前の木の欄がまだ持っている。そこで、作り直しの間に限って、前の木の欄から新しい木の欄へ移す。同じ木の 2 つの欄に渡した時は、今までどおり投げる。木は、作り直すたびに 1 つ増える番号で見分ける。`ScrollState`、`LayoutSizeState`、`VirtualListState` などの状態は、付ける時に前の節から外して移すので、作り直しでもそのまま移る。`TextEditing` は、欄が破棄される時に外れる（#1903）。
- **Effect と Computed（内部の選択）:** 作り直しでは、前の木の Effect と Computed の後始末をして、新しいコードで作り直す。理由は 2 つある。書き換えた所がその中身かもしれないこと。もう 1 つは、書き換えたラムダが新しいメソッドに替わることがあり、その時は前のデリゲートを呼べなくなること（スパイクの #2 で `<Child>b__0#2` と `HotReloadException` が届いた）。値を持つのは Signal なので、作り直しても見える状態は変わらない。前の Effect を残す形は、書き換えた本体を走らせないことがあるので、使える 2 つ目の形にならない。
- **フォーカス、キャレット、スクロール（問い 6）:** 残す。作り直す前に、フォーカスのあるノード、文字の欄のキャレットと選択の範囲、スクロールの位置を、木の中の場所で覚える。作り直した後、同じ場所に同じ種類のノードがあれば、その値を戻す（2026-12-23 にオーナーが推奨の案を選んで決定、[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810103)）。場所は、Scope のキーと、その Scope の中のノードの子の順の道筋である。一覧の行（`For` の行）は項目のキーで探し（上の Scope のキーの表）、ほかは並びの順で探す。そのため、前に部品を足すと、戻らないことがある。Flutter も、同じ場所の部品を、種類とキーが同じなら同じ物とみなす（`Widget.canUpdate`、Flutter 3.47.8 の `framework.dart` 382〜384 行目）。ポインタを乗せている・押しているは、Signal でなくノードの印（`src/XylemUI.Core/Input/PseudoState.cs` 18・23 行目）なので、作り直すと消える。乗せている印は、作り直した後に最後のポインタの位置で当たり判定をやり直して、すぐに戻し、押している途中の押下は取り消す（2026-12-23 にオーナーが推奨の案を選んで決定、[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810773)）。押下は、押した時のノードが作り直しで無くなるので続けられない。Flutter も、描いた後に `updateAllDevices` でポインタの下を調べ直す（Flutter 3.47.8 の `packages/flutter/lib/src/rendering/binding.dart` 559〜575 行目）。開いているポップアップは、その開閉の Signal が残るので、何もしなくても開いたまま残る。開いたまま作り直す持ち主のある窓（上の項）も、窓ごとに、同じように覚えて戻す。
  - **作り（行 H1c）:** 上の 2 つの決定のとおり、すべての窓の新しい根ができ、どれも投げなかった後、前の根と入れ替える前に、窓ごとに、押している途中の押下を取り消し、フォーカスのあるノード、スクロールの位置、文字の欄のキャレットと選択の範囲を覚え、作り直して並べた後に、同じ場所の同じ種類のノードへ戻す。最後に 1 フレームを走らせ、ポインタを最後の位置で当たり判定し直す（`WindowInput.Rehit`）。行の印と状態の表は `KeptSignals.IsActive` の時だけ作り、NativeAOT の exe には残らない（内部の選択）。
    - 項目のキーで探す行は、`For` の行に加えて、`VirtualFor` と `Loop` の行も含める。`Loop` の行は、項目のキーと、輪の何周目かで探す（「同じ場所に戻す」の決定から導いた。これらの行も項目のキーで Scope を持つので、並びの順で探すと、並べ替えた時に同じ場所に戻らない。[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810103)）。
    - 覚えるのは、新しい根を作り終えた後にする（行 H1e と合わせて導いた。根が投げた時は、すべての窓を前のまま残すので、その前に押下を取り消すと、前のままの窓で押下だけが消える）。
    - 押下の取り消しは、OS が捕捉を取った時と同じく、押していた節へ `Cancel` を送る。アプリの `Cancel` の処理が走る（「押下は取り消す」の決定から導いた。押下を途中で終える時、XylemUI はいつも `Cancel` を送るので、送らないと、アプリは押下が続いていると見なしたままになる。[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810773)）。
    - 戻す順は、初めにスクロールの位置、次に 1 フレーム、次にフォーカスとキャレットと選択の範囲、次に 1 フレーム、最後にもう一度スクロールの位置である（「同じ場所に戻す」の決定から導いた。見える行だけを作る一覧の行は、戻した位置で並べた時に作られるので、フォーカスとキャレットは、その後でないと戻せない。フォーカスやキャレットは、その後のフレームで節を見える所へ動かし、戻した位置を変えるので、そのフレームの後にもう一度戻す。[Issue #1752 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810103)）。
    - 場所の道筋は、窓の根の節から、1 歩ずつ、一覧の行なら項目のキー、ほかは親の下の何番目かで数える（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1752#issuecomment-7996810103)。一覧の行は項目のキー、ほかは並びの順で探し、前に部品を足すと戻らないことがある、という事実を示して聞いた）。アプリの作者に見える違い: 一覧の外で、前に部品を足すと、その後ろの部品は戻らない。決定の文の「Scope のキー」は、行の Scope のキーだけを使う（実装者の選択。ノードは持ち主の Scope を持たない。`UiNode` に持ち主の Scope が無い）。Flutter は、同じ親の下の子を、種類とキーで突き合わせる（Flutter 3.47.8 の `framework.dart` 382〜384 行目）。
- **例外（問い 7）:** 作り直しの途中で例外が出たら、作りかけの木を捨てて、前の画面と前の Signal を残す。例外は今のエラーの知らせ（§2.2「未処理の例外の行き先」の `ErrorReporting`）に渡す。新しい公開 API は足さない。
- **作り直しで例外が出た時（2026-12-25 にオーナーが決定、[Issue #1896 の記録 8067661434](https://github.com/YUKIKEDA/XylemUI/issues/1896#issuecomment-8067661434) と [8067661859](https://github.com/YUKIKEDA/XylemUI/issues/1896#issuecomment-8067661859)）:**
  - **前のまま残す範囲:** 根の関数か、それを包む関数（`wrapper`）が投げた時だけ、窓を前のまま残す。部品の中（`Show`、`For`、一覧の行、ポップアップなど）で投げた時は、今と同じく、その所だけがエラーの印（§2.2.2 の問い 5 のエラーのノード）に替わり、ほかは新しくなる。Flutter 3.50.4 も、投げた部品だけを `ErrorWidget` に替え、1 つずつ知らせる（`packages/flutter/lib/src/widgets/framework.dart` 5828〜5878 行目、`ComponentElement.performRebuild`）。
  - **窓が 2 枚以上の時:** 1 枚の根が投げたら、すべての窓を前のまま残す。コードは 1 つなので、前のコードの窓と新しいコードの窓が混ざらない。知らせは、投げた窓の根の Scope の名前で 1 件にする（`ExceptionSource.Build`）。
  - **作り（行 H1e の実装で決めた。実装者の選択）:** 作り直しの間は、根の関数の例外をエラーのノードに替えず、作り直しの外へ投げる。作り直しは、表を作り直しの前の形に戻し、それまでに作った新しい根の Scope を破棄して、例外を 1 件知らせる。新しい根が受け取った Signal は、前の木の Scope の下で表に残る。根の外でアプリが持つ `FieldValidation` と `TextEditing` は、新しい木の欄が破棄される時に、前の木の欄へ戻る。`TextEditing` は、前の欄の挿入の処理と選択の範囲も戻す。アプリが持つ状態の物（`ScrollState`、`LayoutSizeState`、`TextTrimmedState`、`OverflowState`、`OverflowItemState`、`VirtualListState`）も、新しい木の節が付けた時に前の木の節から外れるので、新しい根を捨てた後に、前の木の節へ付け直す。付け直しは、作り直しの間に覚えた移った順の逆に行う。`FormState` は、欄を足して外すだけなので、何もしなくても前の木の欄を持ったまま残る。この分岐は `KeptSignals.IsActive` の下にあり、NativeAOT の exe には残らない。
- **受け付けない書き換え:** 次の書き換えは Roslyn が受け付けず、`dotnet watch` がアプリを起動し直す。起動し直すと、状態はすべて消える。これは XylemUI からは変えられない。
  - 構造体へのフィールドの追加（dotnet/roslyn main の `RudeEditKind.cs` 47 行目 `InsertOrMoveStructMember`）。
  - 静的なフィールドの初期化子と、静的コンストラクターの書き換え（`AbstractEditAndContinueAnalyzer.cs` 4134〜4148 行目）。
  - スパイクでは、`const` の値の書き換えと、メッセージの ARB への新しいキーの追加も、起動し直しになった。ARB の既存の値の書き換えは、生成された型の差分として当たった。
- **テーマの値（内部の選択）:** Fluent のテーマの大きさと色は、`const` と `static readonly` をやめ、式の本体のプロパティ（`public static float Height => 44;`）で書く。`const` や静的な初期化子の書き換えは起動し直しになるが、プロパティの書き換えはメソッドの書き換えとして当たり、作り直しで新しい値を読む（スパイクの #20・21）。NativeAOT の Release では、定数を返すプロパティの getter は呼び出し元にインライン化され、exe にメソッドとして残らない（Issue #1752 のスパイク `HotReloadAot1752` の map ファイル）。アプリから見える振る舞いは変わらない。
- **発行した exe:** ホットリロードのコードは、すべて `MetadataUpdater.IsSupported` か、それを初めの値にする `KeptSignals.IsActive`（上の「生成器が書く物」）で囲む。この値は、NativeAOT では常に false である（dotnet/runtime の nativeaot の `MetadataUpdater.cs` 15〜16 行目）。SDK は Debug 以外でこの機能を切る（dotnet/sdk の `Microsoft.NET.Sdk.targets` 156〜157 行目）。その時、トリマーは `MetadataUpdateHandlerAttribute` を取り除く（`ILLink.LinkAttributes.Shared.xml` 45〜48 行目）。スパイクで Release の NativeAOT として発行すると、`IsSupported` の枝の中身とハンドラーは exe に残らなかった。Release でもインターセプターは書く（部品のパッケージのため）。その本体は、`IsActive` の偽の枝で今の `Signal.Create` を呼ぶだけである。NativeAOT では `IsActive` が定数の false に畳まれる。ただし、それだけではインターセプターは小さなメソッドとして呼ぶ所ごとに残る（行 H1a で、samples/Buttons の exe が 30 個のメソッドの分、2,560 バイト大きくなった）。そこで生成器は、インターセプターに `MethodImplOptions.AggressiveInlining` を付ける。その時、呼ぶ所は `Signal.Create` の 1 回の呼び出しになり、exe の大きさと `.text` は付ける前と同じだった（地図のファイルにもインターセプターは残らない）。`Signal.Create` の速さが変わらないことは、行 H1a のベンチで確かめる。
- **実装の PR:** 5 つに分ける（roadmap の H1a〜H1e）。実装の 1 つ目は生成器とインターセプター、2 つ目は窓の根から作り直す更新のハンドラー、3 つ目はフォーカス・キャレット・スクロールを残すこと、4 つ目はテーマの値のプロパティ、5 つ目は作り直しの途中の例外で前の画面を残すことである。1 つ目、2 つ目の順に入れ、3 つ目と 5 つ目は 2 つ目の後に入れる。4 つ目は 2 つ目と並べて入れられる
- **ほかのフレームワーク:** Avalonia 12.1.4（Avalonia.Base、Avalonia.Controls、Skia、Windows）と GPUI（zed の crates/gpui）には、ホットリロードの仕組みが無い（`MetadataUpdateHandler`、`subsecond`、`hot_reload` を検索して 0 件）。Compose のホットリロードは、中身を捨ててから作り直すので、`remember` の状態は残らない（androidx-main の `Recomposer.kt` 459〜464・471〜489 行目）。
- **道具:** 動いているアプリの木とフレームを見る道具は §12.6 にある。

**MVVM との互換:** `INotifyPropertyChanged` や CommunityToolkit.Mvvm / ReactiveProperty との橋渡しは v1 では提供しない（D3 の Grill でオーナーが決定、Issue #441）。理由は 3 つある。§0 の要件に、MVVM も Avalonia からの移行も無い。比べた 3 つのうち Flutter と GPUI は MVVM の層を持たず、それぞれの状態の仕組みで書く（Flutter の `ChangeNotifier`、`packages/flutter/lib/src/foundation/change_notifier.dart` 139 行目。GPUI の `Entity` と `notify`、`crates/gpui/src/app/context.rs` 221 行目）。XylemUI では Signal がそれに当たる。利用者は公開の API だけでつなげる。`PropertyChanged` を購読し、受けた値で `Signal.Set` を呼べばよい（UI スレッドの外の通知は `IUiDispatcher.Post` を通す）。互換のパッケージは、v1.0 の後の行 MV1 で作る。

### 2.14 アニメーション（D7 の Grill、Issue #166）

要件 7（§1）の「補間状態保持、ジェスチャー追従、フレーム駆動」を、2 つの宣言の形で満たす。実装は行 AN1 で入れた。比べた相手は Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）で、3 つとも、アニメーションを UI スレッドで動かす仕組みを主に持つ。

**宣言の形:** 公開の型は `ElementExtensions.Transition`（§2.6 の一覧）、`Animation`、`Curve`、`ShowMotion` である。`NodeProperties` は、今あるプロパティの記述子（`NodeProperty<T>`、§2.13 のシグナルの結び付きが使う）で、`Transition` はそのうち描画の値のものだけを受け取る。`Animation`・`Curve`・`ShowMotion` のメンバーの形は AN1 で決め、§2.6 に足す。


- **遷移（implicit）:** ノードに `.Transition(NodeProperties.Background, TimeSpan.FromMilliseconds(83), Curve.DecelerateMid)` のように付ける。プロパティの値が変わると（シグナルの結び付きでも、疑似状態の `PaintStyle` でも）、今画面に出ている値から新しい値へ補間する。Avalonia の `Transitions`（12.1.4 の `src/Avalonia.Base/Animation/Animatable.cs` 171〜185 行目）と Flutter の `ImplicitlyAnimatedWidget`（3.47.8 の `packages/flutter/lib/src/widgets/implicit_animations.dart` 387〜406 行目）に当たる。WinUI のボタンのホバーの色（`BrushTransition` 83 ms）はこれで書く。長さ 0 で付け直すと補間をやめ、動いている途中の値は行き先で止まる。やめている間も、描いた値は覚えておき、また長さを付けると、最後に描いた値から補間する（一覧の並べ替えのずれが、ドラッグのたびに付け直して使う。§13.1「並べ替え」）。遷移を付けてから初めて描く値は補間せず、そのまま出す。補間は、一度描いた値から始まる（`NodeTransitions` の `Move`）。そのため、ドラッグで初めてずらす物には、押した時にずれの無い変形（`Matrix3x2.Identity`）を書き、ドラッグが始まる前のフレームで 1 度描かせておく。そうしないと、初めのずれが滑らずに跳ぶ（表の列の移動、PR #2382）。 角の半径が動く間は、当たり判定、内容のクリップ、疑似状態の輪も、箱に描いた途中の半径を使う（Issue #1189。§5.0「ヒット領域」の、見えている形と当たる形の一致）。
- **外から動かすアニメーション（explicit）:** `Animation` は値を `IReadOnlySignal<float>` として出す。`Forward`・`Reverse`・`AnimateTo(target, duration, curve)`・値の直接の設定（ジェスチャーで追う）・`Fling(velocity, spring)`（バネ）を持つ。Flutter の `AnimationController`（`packages/flutter/lib/src/animation/animation_controller.dart` 470〜830 行目）、GPUI の `with_spring`（zed v1.25.3 の `crates/gpui/src/spring.rs` 13〜43 行目）に当たる。ドロワーを指で引いて離すと、値を直接動かした後に `Fling` で閉じるか開く（Flutter の `Drawer` と同じ）
- **キーフレーム**（Avalonia の `Animation` と `Cue`）は v1 に入れない。Fluent の部品が使うのは 1 区間の動きだけである（WinUI の `ToggleSwitch` も 83 ms の 1 区間）。要るようになったら行を足す

**動かせるプロパティ:** 遷移は描画の値だけを動かす（不透明度・変換・背景と枠の色・文字の色・角丸・影）。疑似状態は描画の値しか変えず、layout を無効にしない（§2.13、Invariant 14）ので、それと同じ範囲である。外から動かすアニメーションの値はただのシグナルなので、`Width` などの layout のプロパティにも結べる。そのときは毎フレーム layout をやり直す。3 つの比べた相手も、layout のプロパティを動かせ、費用は layout をやり直すかどうかで決まる。Flutter の `RenderConstrainedBox` は `markNeedsLayout`、不透明度は層だけを直す（`packages/flutter/lib/src/rendering/proxy_box.dart` 226〜233 行目、1052〜1066 行目）。Avalonia は `AffectsMeasure` と `AffectsRender` で分ける（`src/Avalonia.Base/Layout/Layoutable.cs` 146〜158 行目）。GPUI は毎フレーム要素を作り直す。layout を動かす費用は AN1 で測った（1,000 個の箱の列で、1 つの幅を動かすと layout の pass が 66〜70 µs、`docs/benchmarks/an1-animations.md`）。混ぜない値は、長さの半分で切り替える（AN1 の実装で決めた）: 片方が無い影、内側と外側の影、片方が無い文字の色（無い文字の色は親から受け継ぐという意味で、透明ではない）。Avalonia の `BrushTransition` も、片方が無いブラシなど混ぜられないものは半分で切り替える（12.1.4 の `src/Avalonia.Base/Animation/Transitions/BrushTransition.cs` 21〜24 行目、63〜65 行目）。グラデーションは混ぜる（行 AN2、下の「グラデーションの混ぜ方」）。無いペイントは、もう片方の色の透明度 0 として混ぜるので、背景は浮かび上がり、消えていく。Flutter の `Color.lerp` も、片方が無ければ透明度だけを動かす（`engine/src/flutter/lib/ui/painting.dart` 424〜436 行目）。遷移の途中でノードが描かれなくなる（そのノードか祖先が `Hidden` になる）と、遷移は目標の値で終わり、一覧から外れる。行き過ぎるカーブ（値が 1 を超えるか 0 を下回る 3 次ベジェ）で動かしても、値はその範囲に収める。不透明度は 0〜1、色の各チャンネルは 0〜255、角丸と影のぼかしは 0 以上である。`Show` の部分の出入りも、カーブが 0 を下回るところでは不透明度 0 として描く（大きさとずれは、カーブのとおりに行き過ぎる）。Flutter の `Color.lerp` も各チャンネルを範囲に収める（3.47.8 の `engine/src/flutter/lib/ui/painting.dart` 449〜455 行目）。収めないと、色が 255 を超えたところで 0 付近に戻って光り、負の角丸やぼかしを描く（Issue #1165）。

**グラデーションの混ぜ方（行 AN2、Issue #478。オーナーの決定は 2026-12-23（UTC）の [種類](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7997949095)・[点の色](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7998082410)・[色の点](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7997950757)・[色空間](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7997952971)・[角度](https://github.com/YUKIKEDA/XylemUI/issues/478#issuecomment-7997954090)）:** 背景と枠のペイントの遷移は、片方か両方がグラデーションでも、途中を混ぜる。比べた版は Flutter 3.47.8（`packages/flutter/lib/src/painting/gradient.dart`）、Avalonia 12.1.4（`src/Avalonia.Base/Animation/`）、CSS（w3c/csswg-drafts `78b72f4b` の `css-images-4/Overview.bs`、2759〜2790 行目）である。WinUI の `BrushTransition` は単色だけを動かす（microsoft-ui-xaml `3f2cbed9` の `dxaml/xcp/components/brushes/WUCBrushManager.cpp` 538〜552 行目）。

- **単色とグラデーション:** 単色を、相手と同じ種類・位置・色の点を持ち、どの点もその色のグラデーションとして混ぜる（Avalonia の `Transitions/BrushTransition.cs` 32〜41 行目、`Animators/GradientBrushAnimator.cs` 123〜161 行目）。無いペイントは、相手のグラデーションの、どの点もアルファ 0 の形として混ぜる
- **同じ種類と色空間の 2 つ:** 角度・中心・半径を混ぜる。角度は書いた数のとおりに動く。350 度から 10 度へは 340 度戻り、近い方へ進めるには 370 度と書く。Avalonia の円錐の角度（`GradientBrushAnimator.cs` 52 行目）と Flutter の `SweepGradient`（1173〜1174 行目）も、数のまま混ぜる
- **色の点:** 数が同じなら、順番どおりに組にして、位置と色を混ぜる（Avalonia の `GradientBrushAnimator.cs` 98〜121 行目、CSS）。数が違えば、両方の位置を合わせた並びを作り、それぞれのグラデーションのその位置の色を混ぜる（Flutter の 45〜66 行目）。位置の等しい 2 つの点（硬い境目）は 2 つのまま残す。Flutter は位置を集合に入れるので 1 つになる
- **点の数の上限:** アプリのグラデーションの点の数に、上限は無い（§5.0）。上限があるのは、遷移の途中の絵だけである。位置を合わせると点が増えるので、動きが終わる前に目標が何度も変わると、増え続ける。そこで、目標の点を合わせる前に、今の絵から要らない点を取り除く。まず、取り除いても色が 1/4,096 より変わらない点を除く。残りが、32 と、層に来たブラシの点の最大の 2 倍との大きい方を超えていれば、色の変化が最も小さい点から除く。2 つのグラデーションを行き来するだけなら、見える点は除かない（作り手の選択）
- **点の色:** そのグラデーションの色空間で、アルファを掛けた値を混ぜる。グラデーションの中の補間（§5.0「グラデーションの細部」）と同じ形である。単色どうしの遷移は、今のまま sRGB でアルファを掛けずに混ぜる
- **種類か色空間が違う 2 つ:** 重ねて入れ替える。画素ごとに 2 つの色を求め、アルファを掛けた sRGB の値を、進み具合の割合で足す。始まりと終わりは元の絵と同じで、途中で後ろが余分に透けない。CSS も、種類の違うグラデーションを `cross-fade()` で混ぜる。塗りの命令を 2 回重ねる形にはしない。半透明の色で、途中の濃さがずれるためである
- **行き過ぎるカーブ:** `Curve.CubicBezier` は、進み具合が 0〜1 を出るカーブも作れる。角度と中心は、そのまま行き過ぎて戻る。半径、点の位置と色、重ねる割合には、0〜1 に収めた進み具合を使う。位置の順や半径の正の値が崩れず、割合も負にならない
- **途中で目標が変わった時:** 今の絵から新しい目標へ、長さを初めからにして進む（下の「途中で目標が変わったとき」）。重ねている間の絵は、割合を持つ層の並びである。層は、種類と色空間の組ごとに 1 つだけ持つ。新しい目標は、同じ組の層があればその層を目標へ動かし、割合を 1 へ増やす。無ければ、割合 0 の層を足す。ほかの層の割合は 0 へ減らす。目標が単色か無いペイントなら、割合は変えずに、どの層の点の色もその色へ動かす。層は多くても 6 つ（3 種類と 2 つの色空間）で、捨てる層が無いので、色は飛ばない（この持ち方は、作り手の選択）
- **持ち方:** 遷移の枠（背景と枠）ごとに、内部の書き換えられるブラシを持つ。ブラシは枠に 1 つで、層の並びを指す。層は、出発点・目標・今の絵の点を持つ。初めてその層が要る時に作り、以後は使い回す。色の点の配列は、足りない時だけ伸ばす。動きの初めを除き、フレームは確保しない。アプリの `GradientBrush` は書き換えない
- **最も重い時の費用（数えた値）:** 6 層になるのは、1 つの遷移が終わる前に、6 つの組すべてへ次々に変えた時だけである。種類か色空間の違う 2 つの間を 1 回変えるだけなら 2 層、同じ組の中なら 1 層で済む。遷移が終われば、アプリのブラシ 1 つに戻る
  - メモリ: 点 1 つは 20 バイト（色 16、位置 4）で、層は点の並びを 3 つ（組にした出発点と目標、今の絵）持ち、ほかに枠ごとに、目標の色を直しておく並びが 1 つある。どれも点が 4 つなら、1 層で 320 バイト、6 層で 1,520 バイトである（配列とオブジェクトの頭は別）。枠ごとに持ち、ノードが消えるまで残す
  - GPU に送る行: 点が n 個の層は 2 + 2n 行、重ねる時の頭は 1 + 層の数の行で、1 行は 16 バイトである。4 点の 6 層で 67 行、1,072 バイトになる
  - 時間（記録 `docs/benchmarks/an2-gradient-transitions.md`）: 重ねる層は、図形のシェーダの中のループで足す（§5.0）。動いていない箱の GPU の時間は、枠のある箱で 15〜59 % 短く、枠の無いグラデーションで 1.6〜2.3 % 長く、塗りも枠もグラデーションの箱で 5.1 % 長い。6 層の時間は測っていない
  - シェーダ: 点が n 個のグラデーションは、1 画素で多くて 3 + 2n 行を読む（4 点で 11 行）。重ねる時は、層ごとに 3 + 2n 行である。4 点の 2 層で 22 行、6 層で 66 行になり、6 層は 1 つのグラデーションの 6 倍を読む。かかるのは、動いている間の、その形の画素だけである

**スレッド:** アニメーションは UI スレッドだけで動かす。Flutter はアニメーションを UI の isolate で進め（`docs/about/The-Engine-architecture.md` 149〜180 行目）、GPUI も UI スレッドで動かす。Avalonia の Composition アニメーションは描画スレッドで動くが、描画スレッドの側にビジュアルの木を持つ別の層の仕組みである。XylemUI は木を 1 つだけ持って毎フレーム描き直す（§5.0.1）ので、描画スレッドに写しを持たない。

**フレームの時計:** 動いているアニメーション（遷移・外から動かすもの・`Show` の動き・選択のドラッグでのスクロール（§4.10））は、ウィンドウごとの一覧に入る。フレームの初め（layout の前）に、フレームの時刻（`WindowFrames.FrameTime`、`TimeProvider` から読む、§2.11）で一覧を進める。一覧に何かがある間だけ次のフレームを予約し、空になれば予約しない（§2.11 の「アニメーション実行中」）。Flutter の `Ticker` は動いている間だけフレームのコールバックを登録し直し（`packages/flutter/lib/src/scheduler/ticker.dart` 272〜304 行目）、Avalonia の時計は購読がある間だけ描画を予約し（`src/Avalonia.Base/Media/MediaContext.Clock.cs` 31〜42 行目）、GPUI は終わるまで `request_animation_frame` を呼ぶ（`crates/gpui/src/elements/animation.rs` 451〜469 行目）。3 つとも、時刻はフレームの時刻で、壁の時計ではない。`PumpAndSettle` は、この一覧が空になるまで回す（§12.2 の 2 つ目の項目）。1 フレームに、動いているものを 1 回ずつ進める。進めている間に一覧から外れたものは、穴を残して、進め終えてから詰める。外れたものの席に後ろのものが移って、同じフレームで 2 回進むことが無いようにするためである（Issue #1165）。

- **アニメーションの画像（行 IM1 の 3c、§5.0.4「アニメーション」の「進め方」）:** 一覧にいるのは、画素を差し替える 1 フレームの間だけである。フレームとフレームの間は、フレームの時間のタイマーで待つ。タイマーが鳴り、次の画素も届いていたら一覧に入り、そのフレームで画素をテクスチャに渡して一覧から出る。フレームの時間が 100 ms の画像は、1 秒に 10 回だけ UI のフレームを頼む
- **隠した窓と最小化した窓（行 IM1 の 3b、§2.11「隠した窓と最小化した窓のフレーム」）:** 一覧に何かがあっても、フレームを回さない。フレームが要ることだけを覚え、窓が戻った最初のフレームが、その時刻で一覧を進める

**途中で目標が変わったとき:** 遷移は、今出ている値から新しい目標へ、長さを初めからにして進み直す。速度は引き継がない。Flutter の implicit アニメーションと Avalonia の Transition が同じ動きである（上の引用の行）。速度を引き継ぐのはバネだけで、`Fling` の途中で目標が変わっても、そのときの位置と速度から新しい目標へ向かう（GPUI の `SpringAnimationElement` と同じ）。

**終わりのフレームで動きを始め直したとき（Issue #1162）:** 値を見る Effect が、終わりの値を書いたフレームの中で `Reverse` などを呼ぶと、その動きは次のフレームから始まり、アニメーションはフレームの時計の一覧に残る。時計は、進めている間に一覧へ入れ直されたもの（その時に一覧にいても数える）を、そのフレームで終わったと返しても外さない。`Expander` の開き閉じと、ポップアップの出入りも、終わりの知らせの中で動きを始め直せば同じく残る。

**バネの進め方（Issue #1162）:** バネは、減衰振動の厳密な解で進める。フレームの長さによらず同じ動きになり、長いフレームも短いフレームと同じ手間で済む。GPUI の `SpringConfig::step` と同じで、減衰の小さい・臨界・大きいの 3 つの場合の状態遷移の行列を使う（zed v1.25.3 の `crates/gpui/src/spring.rs` 43〜51 行目の `step` と 87〜140 行目の `propagator`）。以前は 1/1,000 秒ずつ足し上げていたので、眠りから戻った後の 1 週間のフレームでは 6 億回あまり回り、UI スレッドが止まった。止まれないバネは受け付けない。剛性か減衰か質量が 0 以下、または有限でない値のバネ（型の既定の値は質量が 0 なので、これに当たる）と、有限でない速度や目標を `Fling` や `SpringTo` に渡すと、`ArgumentOutOfRangeException` を投げ、何も始めない。減衰が 0 のバネは止まらずに揺れ続け、時計がフレームを予約し続けるので、これも受け付けない（PR #1720 のレビューの B1 でオーナーが決定）。GPUI は、剛性と質量は有限で正、減衰は有限で 0 以上と決めている（同じファイルの 10〜11 行目）。

**カーブ:** Core に `Curve` を置く。3 次ベジェ（`Curve.CubicBezier(x1, y1, x2, y2)`）と、よく使う定数（`Linear`、`EaseInOut` など）を持つ。Fluent 2 の 9 つのカーブはどれも 3 次ベジェである（microsoft/fluentui のコミット `1f59fc2` の `packages/tokens/src/global/curves.ts` 4〜12 行目）。Fluent 2 の 8 つの長さ（50〜500 ms、同じコミットの `durations.ts` 4〜11 行目）と 9 つのカーブは、`XylemUI.Theme.Fluent` のトークンとして置く（§13.2）。

**動きを減らす設定:** OS の「動きを減らす」設定がオンのときは、新しく始まる動きを終わりの値まで飛ばし、フレームを予約しない。動いている途中で設定が変わっても、その動きは終わりまで進む（設定はめったに変わらない）。アニメーションの画像は扱いが違う。設定がオンの間は最初のフレームを出して止まり、再生の途中でオンになれば、出しているフレームで止まる。オフに戻れば続ける。無限に繰り返す画像には終わりが無く、「終わりまで進む」では止まらないためである（§5.0.4「アニメーション」の「止めるとき」、行 IM1 の 3c）。行 B6 の不定の進み具合も終わりの無い動きなので、この画像の決まりに合わせる（Grill の 11 巡目でオーナーが決定、Issue #918。§13.1「状態と知らせの組」）。Windows は `SPI_GETCLIENTAREAANIMATION` を、アプリの段の OS の設定（§6.0「OS の設定」の `IPlatformSettings`）を作るときと、ホストのトップレベルの窓が `WM_SETTINGCHANGE` を受けるたびに読む。値はアプリの段に 1 つ持ち、変わったときだけ 1 回知らせる（Windows はトップレベルの窓ごとにこのメッセージを送るので、2 つ目からの窓が読み直しても値は変わらない）。行 PL1 の 5 つ目の実装の PR（Issue #945）までは、値を窓ごとに持っていた。GPUI の `reduce_motion`（`crates/gpui/src/app.rs` 1293〜1304 行目）、Fluent 2 の「no motion」の推奨（https://fluent2.microsoft.design/motion）、WCAG 2.3.3 に合わせる。

**アプリがフレームに合わせて呼ばれる口（行 XS1、[オーナーの決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7992584463)）:** 公開の型 `FrameCallback` は、上の一覧に入り、フレームの初めにアプリの関数をフレームの時刻で呼ぶ。`Start` から `Stop` までずっと呼ぶ形と、`RequestNext` で次の 1 回だけ呼ぶ形を持つ。動きを減らす設定がオンでも止めない。そのため、アプリがこの設定を読める公開の口 `SystemMotion.IsReduced` も、同じ行で足す（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998163725)）。`SystemAppearance` に足さないのは、テーマが色を選ぶために読む値なので、動きの設定が変わっただけで色を読む側にも変化が伝わるためである。Core の中のアニメーションは `AnimationClock.ReduceMotion` を読む。形は、窓が根で渡す `Context<IReadOnlySignal<bool>>` である（導いた。OS の設定を窓が渡す `SystemAppearance.Current` と `Localization.Use24HourFormat` が同じ形で、Flutter も `MediaQuery.disableAnimationsOf(context)` で読む）。全体の形は §5.0.5「公開の形」。

**`Show` の登場と退場:** `Show(when, render, motion: ShowMotion.Fade(duration, curve))` のように動きを渡す。`Show` は、部分の根のノードの「出ている度合い」（0〜1）を動かす。描画は、その度合いを根のノードの不透明度に掛け、`ShowMotion` のずれに (1 − 度合い) を掛けた分だけ位置を動かす。度合いは、使う人がそのノードに付けた不透明度や変換とは別に持つ。AN1 の実装で、D7 の「子の木を包むノード」から改めた。V3 で `Show` は包む箱を木に足さないと決めた（layout の親の直接の子にする、§2.7）ので、箱を足すと layout が変わるためである。プリセットは `ShowMotion.Fade` と `ShowMotion.FadeSlide(dx, dy)` で、呼ぶ人が長さとカーブを選ぶ。Fluent React の presence 部品（`Fade`・`Slide`、`visible` と `unmountOnExit`）と、Flutter の `AnimatedSwitcher`（既定はフェード、`packages/flutter/lib/src/widgets/animated_switcher.dart` 299〜359 行目）と同じ考え方である。退場の間は、§2.7 の決まりのとおり、子の木の購読を切って描画の状態を止める（`Exiting`、§11.5.1）。実装では部分の Scope を止める（`Scope.Pause`）。止めた Scope の下の Effect は、ソースが変わってもキューの中で溜められて走らず、Scope を再開すると（条件が true に戻ったとき）溜めた Effect のうちソースの変わったものが走る（§2.7「復帰時の初期同期プロトコル」）。止めた Scope が 1 つも無いときの費用は、Effect を走らせるたびの整数の比較 1 回である。度合いは `Show` 自身が動かすので、子の Effect は要らない。退場が終わってから、次の部分（`fallback`、無ければ空のノード）と差し替え、次の部分は度合い 0 から登場する。退場の途中で条件が true に戻れば、同じノードのまま、そのときの度合いから登場へ戻る（§2.7 の復帰の表）。登場はカーブを前へ、退場はカーブを後ろへ走らせる（Flutter の曲線つきアニメーションの reverse と同じ。EaseOut の退場は、ゆっくり始まって速く終わる）。動く長さは、`ShowMotion` の長さに残りの距離を掛けたものである。最初に作るときは登場を動かさない（Fluent の `appear` と同じく、既定は false）。

**`ShowMotion` を広げる（行 B7 の実装の 6 つ目の前。広げることは 2026-12-19 にオーナーが決定、[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7857695435)。名前と形、細部は [PR #1409 の問い 1〜6](https://github.com/YUKIKEDA/XylemUI/pull/1409#issuecomment-7858047461) で、2026-12-19 にオーナーがすべて推奨のとおりに決定。退けた案は `docs/design-decisions.md`「アニメーション」）:** 行 B7 の Fluent のテーマ（§13.1「ダイアログとフライアウトの組」の「テーマ」の表）は、Fluent v9 の presence の動きを写す。今の `ShowMotion` は、不透明度と固定のずれだけを持ち、出は入りの曲線を後ろへ同じ長さで走らせる（上の「`Show` の登場と退場」）。これでは、ダイアログの面の大きさの動き、入りと出で違う曲線、出の無い Flyout、窓の幅まで広がる Drawer のずれ、反対側に回った Flyout の向きを表せない。そこで次の 5 つを足す。比べた版は、Fluent v9 が microsoft/fluentui `1f59fc2`（パスは `packages/react-components/` から）、Flutter 3.47.8（`packages/flutter/lib/src/` から）、WinUI が microsoft-ui-xaml `3f2cbed9` である。

- **外にある時の大きさ（`Scale(outScale)`）:** 度合い 0 の時の大きさで、度合いに合わせて `outScale` から 1 へ動く。大きさは部分の根のノードの中心を軸にし、不透明度とずれと同じ度合いで動く。既定は 1（大きさを動かさない）。Fluent v9 の `Scale` は、大きさと不透明度を同じ時間と曲線で動かす（`react-motion-components-preview/library/src/components/Scale/Scale.ts` 20〜47 行目の `outScale`・`animateOpacity`）。ダイアログの面は `outScale` 0.85 である（§13.1 の「テーマ」の表）。WinUI の `ContentDialog` も、面を 1.05 倍から 1 倍へ縮めながら現す（`ContentDialog_themeresources.xaml` 96〜113 行目、§13.1）
- **出の時間と曲線（`Exit(duration, curve)`）:** 出は、出の進み（0 から 1）に出の曲線を掛けた分だけ度合いを 1 から減らす。Fluent v9 の出の keyframes が入りを逆にした並びに出の曲線を掛けるのと同じである（`react-drawer/library/src/shared/drawerMotions.ts` 104〜115 行目、`Scale.ts` 24〜25・32〜41 行目の `exitDuration`・`exitEasing`）。渡さなければ、今のとおり入りの曲線を後ろへ、入りと同じ長さで走らせる。Flutter の `AnimationController.reverseDuration`（`animation/animation_controller.dart` 325〜333 行目）と `CurvedAnimation.reverseCurve`（`animation/animations.dart` 377・417 行目）も、渡さなければ入りの値を使う
  - 途中で向きが変わった時（問い 2 で決定）: 走っている曲線のまま、今の度合いから後ろへ戻し、曲線は向きが端（0 か 1）に着いた時に替える。Flutter の `CurvedAnimation` も、端に着くまで曲線を替えず、値が跳ばないようにする（`animation/animations.dart` 400〜434 行目）。動く長さは、今のとおり、新しい向きの長さに残りの距離を掛けたものである
- **出の無い形（`WithoutExit()`）:** 入りだけを動かし、閉じる時は動かさずにすぐ消す。Fluent v9 の Popover の面の動きは出を持たない（`react-popover/library/src/components/Popover/PopoverSurfaceMotion.ts` 21〜41 行目、40 行目の "No exit animation"）。行 B7 の Flyout とホバーカードがこれを使う（§13.1、PR #1396 の問い 3）。出の途中で開き直すことは無いので、上の「途中で向きが変わった時」は、入りの途中で閉じた時だけに当たり、その時もすぐ消す
- **部分の大きさに追うずれ（`FadeSlideBySize(fx, fy, …)`。問い 3 で決定）:** ずれを論理画素でなく、部分の根のノードの、layout が決めた大きさの割合で持つ。描く時にその時の大きさを掛けるので、窓の幅まで広がる Drawer（`DrawerSize.Full`）も、窓の大きさが変わった後の Drawer も、自分の大きさだけ外から滑り込む。Fluent v9 の Drawer は、大きさの CSS 変数（small 320 px から full の `100vw` まで）の分だけ動かす（`react-drawer/library/src/shared/drawerMotions.ts` 24〜45 行目の `getPositionTransform`、`useDrawerBaseStyles.styles.ts` 57〜68 行目）。CSS の `translate(-100%)` と同じ考えである
- **置いた側に合わせた向き（問い 4 で決定。API は足さない）:** ポップアップの置き場所の計算（§7.3「置き場所」）が、ある軸で反対側に回した時（`PopupPlacement` の `FlipX`・`FlipY`）は、そのポップアップの動きのずれの、その軸の符号を反す。`Below` に置くつもりの Flyout は上から滑り込み、下に入らずに上へ回った時は下から滑り込む。Fluent v9 の Popover は、置いた結果から向きの CSS 変数を作り、その向きへずらす（`PopoverSurfaceMotion.ts` 4〜6・28〜34 行目）。`Show` の動きは置き場所を持たないので変わらない
- **影（問い 6 で決定）:** Drawer の影は別に動かさない。影もノードの不透明度の下で描くので、不透明度と一緒に現れて消える。Fluent v9 は影を 0 から `shadow64` へ動かす（`react-drawer/library/src/shared/drawerMotions.ts` 86〜101 行目）
- **ゼロアロケーション:** 足す値（外の大きさ、出の時間と曲線、出の有無、割合のずれ）は、どれも作る時に決まる `ShowMotion` の欄である。テーマは `ShowMotion` を一度だけ作って持ち、開くたびに作らない。フレームでは、今の度合い 1 つに加えて、大きさと割合のずれと反した符号を、ノードの描く値（`NodeVisual` の度合いとずれの隣）として浮動小数で書くだけで、確保しない。部分の大きさと置いた側は、layout と置き場所の計算が既に持っている値を描く時に読む。§11.3 の Zero-Alloc のシナリオ 5 と、行 B7 の「測ること」の 4（開く・閉じる動きの間のフレームの割り当て 0）で確かめる
- **動きを減らす設定:** 上の「動きを減らす設定」のとおり、新しく始まる動きは終わりの値まで飛ぶ。大きさは 1、ずれは 0、度合いは 1 か 0 になり、出の時間と曲線、出の無い形の違いは現れない
- **行 NS1 のページの遷移:** 出の時間を入りと別に持てるので、行 NS1 の Fluent のテーマの PR（§13.1「ページの積み重ね」の「動き」）は、WinUI の `EntranceNavigationTransitionInfo` の去るページ（150 ms）を写せる（microsoft-ui-xaml `3f2cbed9` の `dxaml/phone/lib/ThemeTransitions.cpp` 3180〜3186 行目の `outDuration = 150`・`inDuration = 300`）。入るページは、去るページの 150 ms の後に動き始める（同じファイルの 3198〜3205 行目）。この遅れを写すには、入りの遅れ（Fluent v9 の presence の `delay`、`Scale.ts` 23・26 行目）が要る。遅れは、行 NS1 の Fluent のテーマの PR が `ShowMotion` に足す（PR #1409 の問い 5 で決定）。行 NS1 の決定（§13.1 の「動き」の問 11）は、この PR では変えない

**テストとアロケーション:**

- 仮想の時計（`TestTime`、§12.2）で、アニメーションは決まった結果になる。`Pump(TimeSpan)` で途中の値を確かめられる
- 動いたまま終わったアニメーションは、予約したフレームとして残るので、`HeadlessApp.DisposeAsync` の終わりの検査で失敗になる。Flutter の「A Ticker was active at the end of the test」（`packages/flutter_test/lib/src/widget_tester.dart` 1042〜1063 行目）と同じである
- アニメーションの状態は、フレームの経路で確保しない形で持つ（`perf`）。§11.3 の Zero-Alloc のシナリオ 5（アニメーション 1 本の再生）は、`AnimationTests.SteadyState_RunningAnimationAndTransition_AllocatesNothing` で確かめる
- アニメーションの画像は、フレームの間をタイマーで待つ。無限に繰り返す画像のタイマーは残り続けるので、`HeadlessApp` の既定では再生せず、最初のフレームを出す（`HeadlessOptions.ImageAnimation`、既定は false、§5.0.4「アニメーション」の「ヘッドレス」）。再生を確かめるテストは、このスイッチを入れ、`Pump(TimeSpan)` でフレームの時間だけ進め、終わる前に画像を木から外す（行 IM1 の 3c）
- アニメーションの画像の再生の間、UI スレッドのアロケーションは 0。3c で、Core のテスト（§12.1 の層 2）が、偽の時計でタイマーを鳴らし、デコードの結果を渡して、フレームを繰り返す間のアロケーションを数える（§5.0.4「アニメーション」の「アロケーション」）

---

