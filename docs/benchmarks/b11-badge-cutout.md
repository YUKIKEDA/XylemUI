# B11: 在席の印の円を抜く切り抜きの費用

行 B11（Issue #1309）の設計の問い 6 で、オーナーは Avatar の在席の印の周りを Fluent v9 と同じ透明の隙間にすると決めた（案 b、https://github.com/YUKIKEDA/XylemUI/issues/1309#issuecomment-7656817005）。そのために Core に「円を抜く切り抜き」（角丸の切り抜きの内と外を入れ替えたもの）を足す。その Core の行を立てる前に、D3D11 での費用を試作で測った。この記録は測定だけで、試作のコードはリポジトリに入れていない。

## 何を測ったか

Avatar の一覧に似た場面を、3 つの形で描いて比べた。

- **印を上に描く（`avatars`）:** 今のコードでできる形。隙間は無い
- **背景の色の輪（`avatars-ring`）:** 印の下に、窓の背景の色の円（半径 6）を描く。問い 6 で採らなかった案 a（zed の形）で、比べるために測った
- **円を抜く（`avatars-cutout`）:** 試作の `PushClipOut` で、Avatar の円と頭文字から半径 6 の円を抜き、`Pop` の後に印を描く。決まった案 b

どの形も、Avatar は 32 × 32 の塗った円（半径 16）と 12 px の頭文字 2 つ（"AB"）で、印は右下の 10 × 10 の円（半径 5）である。大きさは Fluent v9 の Avatar の大きさ 32 に合わせた。この大きさの印は `extra-small` で（`useAvatar.tsx` の `getBadgeSize`）、半径 5、隙間 1 px（`useAvatarStyles.styles.ts` の `--fui-Avatar-badgeRadius` と `--fui-Avatar-badgeGap`）なので、抜く円の半径は 6 になる。Avatar の数は 200 と 1,000 で、位置はフレームごとに 3 px ずつ動く（`frames` のほかの場面と同じ置き方）。1,000 個は窓の中で重なる。800 × 600 の窓に重ならずに並ぶ 32 px の Avatar は、40 px おきで約 300 個なので、1,000 個は実際の画面より多い場合として測った。どの形も、ほかに目印の矩形と 1 行の日本語を描く。

画像の Avatar は測っていない。画像を円に切るには角丸の切り抜きが 1 つ要り、抜く切り抜きと合わせて 2 つになる。その影響は下の「`MaxRoundedClips` との関係」に書いた。

## 機械と条件

- Windows 11 26300、Intel Core i5-13400F、NVIDIA GeForce RTX 3060 Ti（ドライバ 32.0.16.1088）、.NET SDK 10.0.404
- NativeAOT の Release（`dotnet publish -r win-x64`）。試作の元は `main` の `d65aa7ec`
- 窓は 800 × 600（論理）、主モニタは 125 %、60 Hz。スワップチェーンは HWND、文字は ClearType（報告の `coverage` は `Rgb`）
- 各回は `benchmarks/XylemUI.E2E/scene-runs.ps1` で、論理プロセッサ 2 に固定し、高い優先度で走らせた。1 回 1,200 フレームで、最初の 10 フレームを除いた 1,190 フレームの値である
- 6 つの組（3 つの形 × 2 つの数）を 3 巡、順を変えて走らせた（1 巡目は 200 の 3 つ、1,000 の 3 つの順、2 巡目はその逆、3 巡目は 200 の cutout・avatars・ring、1,000 の cutout・avatars・ring の順）。同じ時間帯の 1 回の測定である
- GPU の時間は `GpuFrameTimer` のタイムスタンプのクエリ（アトラスの送りから描画の命令の終わりまで）である。設計書 §11.3 の GPU execution time の判定は PresentMon の `MsGPUBusy` だが、この記録は 3 つの形の差を見るためにクエリを使った

## 結果

各組 3 回の、それぞれの回の中央値（p50）と p95 の範囲である。「差」は 3 回の中央値の中央値どうしの差で、`avatars` との差である。

### 200 個

| | `avatars` | `avatars-ring` | `avatars-cutout` |
| --- | --- | --- | --- |
| GPU の p50 | 0.252〜0.257 ms | 0.261〜0.266 ms（差 +0.009 ms） | 0.344〜0.347 ms（差 +0.089 ms） |
| GPU の p95 | 0.358〜0.377 ms | 0.375〜0.390 ms | 0.497〜0.499 ms |
| 表示リストの段の p50 | 39.6〜42.3 µs | 44.5〜44.9 µs（差 +5 µs） | 53.1〜58.0 µs（差 +15 µs） |
| 表示リストの段の p95 | 52.5〜57.2 µs | 57.4〜59.7 µs | 68.4〜75.1 µs |
| Draw の段の p50 | 442.6〜453.4 µs | 447.4〜449.3 µs（差 +5 µs） | 558.6〜571.0 µs（差 +116 µs） |
| Draw の段の p95 | 529.8〜592.9 µs | 540.1〜546.7 µs | 652.1〜699.8 µs |
| CPU のフレームの p50 | 0.777〜0.802 ms | 0.787〜0.789 ms | 0.897〜0.943 ms（差 +0.124 ms） |
| CPU のフレームの p95 | 0.969〜1.062 ms | 0.985〜0.990 ms | 1.105〜1.208 ms |
| 描く回数（draw call） | 402 | 402 | 602 |
| インスタンス | 821 | 1,021 | 821 |
| 状態（`StateCount`） | 0 | 0 | 200 |
| 1,190 フレームの割り当て | 0 バイト | 0 バイト | 0 バイト |

### 1,000 個

| | `avatars` | `avatars-ring` | `avatars-cutout` |
| --- | --- | --- | --- |
| GPU の p50 | 0.884〜0.923 ms | 0.926〜0.980 ms（差 +0.036 ms） | 1.261〜1.273 ms（差 +0.372 ms） |
| GPU の p95 | 1.224〜1.643 ms | 1.157〜1.542 ms | 1.400〜2.133 ms（2.133 は下の注） |
| 表示リストの段の p50 | 142.5〜144.7 µs | 163.6〜169.5 µs（差 +25 µs） | 214.5〜222.6 µs（差 +71 µs） |
| 表示リストの段の p95 | 167.7〜201.9 µs | 190.9〜197.6 µs | 245.8〜397.6 µs |
| Draw の段の p50 | 954.1〜960.8 µs | 984.1〜994.5 µs（差 +29 µs） | 1,450.2〜1,497.8 µs（差 +493 µs） |
| Draw の段の p95 | 1,072.1〜1,195.9 µs | 1,131.3〜1,220.5 µs | 1,604.1〜2,222.1 µs |
| CPU のフレームの p50 | 1.404〜1.440 ms | 1.461〜1.521 ms | 1.966〜2.062 ms（差 +0.564 ms） |
| CPU のフレームの p95 | 1.612〜1.793 ms | 1.711〜1.838 ms | 2.207〜3.187 ms |
| 描く回数（draw call） | 2,002 | 2,002 | 3,002 |
| インスタンス | 4,021 | 5,021 | 4,021 |
| 状態（`StateCount`） | 0 | 0 | 1,000 |
| 1,190 フレームの割り当て | 0 バイト | 0 バイト | 0 バイト |
| 遅く描き始めたフレーム（1,200 のうち） | 1,134〜1,162 | 1,126〜1,158 | 118〜267 |
| Present から表示までの p50 | 2.57〜2.59 ms | 2.51〜2.55 ms | 14.81〜14.93 ms |

各段の意味は `frames` と同じである。表示リストの段は `Scene.Build`（表示リストを書き、グリフを解決する）、Draw の段はレンダラの `Draw`（アトラスの送り、インスタンスと状態の行の書き込み、描く命令）、CPU のフレームはその 2 つと `Present` の合計である。割り当ては、各フレームの `Build` の前から `Present` の後までの `GC.GetAllocatedBytesForCurrentThread()` の差を、最初の 10 フレームを除いて足した値である。

### 数の読み方

- **描く回数:** Avatar が N 個のとき、印を上に描く形と輪の形は 2N + 2 回、抜く形は 3N + 2 回だった（200 個で 402 と 602、1,000 個で 2,002 と 3,002）。形（目印の矩形、円、輪、印）と頭文字（ClearType の文字）は別の画素の種類なので、その境で描く命令が分かれる。印を上に描く形では、ある Avatar の印と次の Avatar の円は同じ種類で 1 回にまとまるので、目印から最後の印までが「形・文字」の N 組と最後の形の 1 回になり、それに 1 行の文字の 1 回が足される。抜く形では、Avatar の円と頭文字が状態の中に入り、状態の中の命令は `STATED` の変種のシェーダで描く（`docs/benchmarks/r4d-clips.md`「状態の中の命令を別のシェーダにするか」）。そのため、状態の外の印と次の Avatar の状態の中の円がまとまらず、Avatar ごとに 1 回増える
- **インスタンス:** 抜く形は、命令の数は増えるが（状態を始める命令と `Pop` が Avatar ごとに 1 つずつ。命令の数 602 → 1,002）、それは描かれないのでインスタンスは増えない。輪の形は、輪の円が Avatar ごとに 1 つ増える（821 → 1,021）
- **表示リストの段:** 抜く形の増え（200 個で 15 µs、1,000 個で 71 µs）は、Avatar 1 つあたり約 0.07 µs で、`PushClipOut` と `Pop` の 1 組の費用である。輪の形の増え（1 つあたり約 0.025 µs）は、角丸の矩形を 1 つ書く費用である
- **Draw の段:** 抜く形の増え（200 個で 116 µs、1,000 個で 493 µs、1 つあたり約 0.5〜0.6 µs）には、Avatar ごとに 1 つ増えた描く命令とシェーダの切り替え、状態の行（`StateRows` の 11 行）の書き込み、状態の流れ（`StateRef`）の書き込みが入る。この 3 つの内訳は分けて測っていない
- **GPU:** 抜く形の増え（200 個で 0.089 ms、1,000 個で 0.372 ms）には、Avatar ごとに 1 つ増えた描く命令と、Avatar の円と頭文字の画素を `STATED` の変種で描く費用（状態を読み、抜く円の距離を求める）が入る。この 2 つも分けて測っていない。輪の形の増え（1,000 個で 0.036 ms）は、12 × 12 の円 1,000 個の画素の分である
- **1,000 個の GPU の p95 の 2.133 ms:** 2 巡目の最初の回で、測った窓の間に、ほかの作業のコンパイラ（VBCSCompiler）が CPU を 39.7 秒使っていた（`scene-runs.ps1` の `busiest_during`）。その回の表示リストの段の p95（397.6 µs）と Draw の段の p95（2,222.1 µs）も同じ回である。ほかの 2 回の GPU の p95 は 1.400・1.417 ms だった
- **1,000 個の抜く形の遅く描き始めたフレームと Present から表示まで:** 遅く描き始める形（設計書 §2.11「遅く描き始めるフレーム」）は、前のフレームのコールバックが `LongCallbackMilliseconds`（2 ms、`src/XylemUI.Platform.Windows/Win32FrameScheduler.cs`）より長いと、次のフレームを待たずに始める。この場面の CPU のフレーム（コールバックの一部）は中央値 1.97〜2.06 ms で、2 ms の境に掛かる。遅く描き始めたフレームは 1,200 のうち 118〜267 に減り、残りはリフレッシュの直後に描き始めて約 1 リフレッシュ待つので、Present から表示までの中央値が 2.5 ms から 14.9 ms になった。2 ms を超えたコールバックの数そのものは記録していない。この回の `missed_frames`（間隔が中央値の 1.5 倍を超えたフレーム、108〜221）は、描き始めの時刻が「すぐ」と「遅く」の間で入れ替わったことによる間隔の揺れで、リフレッシュを落としたものではない。どの回も 1,200 フレームに 21.3〜21.5 秒かかり、6 つの組で同じだった（200 のリフレッシュを落とせば約 3.3 秒長くなる）。この 21.3〜21.5 秒は `scene-runs.ps1` の `run_s` で、`cmd /c start` で場面を始めてから、そのプロセスが終わるまでの壁時計の時間である。60 Hz の 1,200 フレームの 20.0 秒のほかに、プロセスの起動、窓と D3D11 のデバイスと文字の用意、終わりの片付けが入る。差の 1.3〜1.5 秒はその分と見ているが、起動と片付けの時間を分けて記録していないので、内訳は測っていない。6 つの組で同じなので、組どうしでリフレッシュを落としていないことを比べるのには使える

## 画素の確かめ（WARP）

試作の `ClipOutPrototypeTests`（3 つ、窓 3 つ）で、WARP で描いた画素を読み戻した。

- **角丸の切り抜きの中の抜く円（通った）:** 角丸の切り抜き（40, 30, 40, 40、半径 20）の中で円（61, 51, 12, 12、半径 6）を抜き、矩形を塗った。どの画素も、CPU の基準「角丸の覆い × (1 − 円の覆い)」との差が各色 1 以内だった。抜く円の縁は、角丸の縁と同じ距離の覆いで、なめらかにされている
- **抜いた円を通る行（通った）:** 円（60.3, 40.6, 13, 13、半径 6.5）を抜いた。縁の周りの 22 × 22 画素のうち 32 画素が、塗りの色とクリアの色の間の値だった。円の中心を通る行（y = 47）では、x = 60〜72 の 13 画素がクリアの色になった。今の `PushClip` と同じく、切り抜きの矩形の辺が画素に合わせられる（`Edges` で 60.3 → 60、73.3 → 73）ので、この行の縁は画素の境に乗り、中間の値が出ない
- **抜いた円だけ（落ちた。テストの基準の誤り）:** 同じ円を抜いた矩形（10, 10, 200, 120）を、基準「塗りの色 × (1 − 円の覆い)」と比べた。基準が矩形の外でも塗りの色を返していたので、(0, 0) で、期待が塗りの色、描かれたのがクリアの色になって落ちた。描かれた画素は正しい（矩形の外はクリアの色）。この基準の誤りは、上の 2 つの結果には関わらない

## 試作の差分

`main` の `d65aa7ec` に対する、Core とレンダラの差分である。シェーダは変えていない。今の `BeginState` は角丸の切り抜きごとに `clip *= saturate(0.5 - RoundedRectDistance(...) * more.z)` を掛ける。抜く切り抜きでは、レンダラが `more.z`（`ClipCommand.Scale`）の符号を反転して書く。$\mathrm{saturate}(0.5 + d s) = 1 - \mathrm{saturate}(0.5 - d s)$ なので、同じ式が円の覆いの補数になり、画素のシェーダの命令は増えない。

```diff
--- a/src/XylemUI.Core/Rendering/ClipCommand.cs
+++ b/src/XylemUI.Core/Rendering/ClipCommand.cs
@@ -24,2 +24,5 @@ public readonly record struct ClipCommand(Matrix3x2 Inverse, float X, float Y, f
 {
+    /// <summary>Gets or initializes a value indicating whether the clip keeps what is outside the rounded rectangle and cuts out what is inside (B11 prototype).</summary>
+    public bool Outside { get; init; }
+
     /// <inheritdoc/>
--- a/src/XylemUI.Core/Rendering/DisplayList.Hits.cs
+++ b/src/XylemUI.Core/Rendering/DisplayList.Hits.cs
@@ -197,3 +197,3 @@ public sealed partial class DisplayList
         {
-            if (RoundedRectDistance(Vector2.Transform(point, clip.Inverse), clip.X, clip.Y, clip.Width, clip.Height, clip.Radii) > 0)
+            if ((RoundedRectDistance(Vector2.Transform(point, clip.Inverse), clip.X, clip.Y, clip.Width, clip.Height, clip.Radii) > 0) != clip.Outside)
             {
--- a/src/XylemUI.Core/Rendering/DisplayList.States.cs
+++ b/src/XylemUI.Core/Rendering/DisplayList.States.cs
@@ -85,2 +85,39 @@ public sealed partial class DisplayList
 
+    /// <summary>B11 prototype: starts a clip that cuts the rounded rectangle out of the commands until the matching <see cref="Pop"/>.</summary>
+    public void PushClipOut(float x, float y, float width, float height, in CornerRadii radii)
+    {
+        float scale = Scale;
+        Vector4 edges = Edges(x, y, width, height);
+        CornerRadii fitted = Scaled(Fitted(radii, width, height), scale);
+        Matrix3x2 physical = Physical;
+        Span<ClipCommand> clips = stackalloc ClipCommand[MaxRoundedClips + 1];
+        int count = CopyClips(clips);
+        if (Matrix3x2.Invert(physical, out Matrix3x2 inverse))
+        {
+            clips[count++] = new ClipCommand(inverse, edges.X, edges.Y, edges.Z - edges.X, edges.W - edges.Y, fitted, Spans(physical), _opacityDepth)
+            {
+                Outside = true,
+            };
+        }
+
+        bool layered = count > MaxRoundedClips;
+        if (layered)
+        {
+            PushGroup(1, clip: true);
+            clips[0] = clips[count - 1] with { Groups = _opacityDepth };
+            count = 1;
+        }
+
+        ScopeStreams scopes = _scopes ??= new ScopeStreams();
+        ref StateFrame frame = ref PushStateFrame(scopes);
+        frame.Layered = layered;
+        WriteState(ref frame, scopes, physical, clips[..count]);
+        UpdateMode();
+    }
+
@@ -271,2 +308,7 @@ public sealed partial class DisplayList (AppendState: a cut-out does not narrow the state's bounds)
         {
+            if (clip.Outside)
+            {
+                continue;
+            }
+
             bounds = Matrix3x2.Invert(clip.Inverse, out Matrix3x2 forward) ? Intersection(bounds, Bounds(forward, RectOf(clip))) : Vector4.Zero;
@@ -326,3 +368,3 @@ (Merged: a cut-out neither contains nor is contained)
-            if (other.Inverse == clip.Inverse && Contains(clip, RectOf(other)))
+            if (!other.Outside && other.Inverse == clip.Inverse && Contains(clip, RectOf(other)))
@@ -335,3 +377,3 @@
-            if (other.Inverse != clip.Inverse || !Contains(other, RectOf(clip)))
+            if (other.Outside || other.Inverse != clip.Inverse || !Contains(other, RectOf(clip)))
@@ -354,3 +396,3 @@ (DropContaining)
-            if (!(clip.Inverse.IsIdentity && float.IsFinite(rect.X) && float.IsFinite(rect.Z) && Contains(clip, rect)))
+            if (clip.Outside || !(clip.Inverse.IsIdentity && float.IsFinite(rect.X) && float.IsFinite(rect.Z) && Contains(clip, rect)))
--- a/src/XylemUI.Core/Rendering/DrawingContext.cs
+++ b/src/XylemUI.Core/Rendering/DrawingContext.cs
@@ -128,2 +128,10 @@ public readonly ref struct DrawingContext
+    /// <inheritdoc cref="DisplayList.PushClipOut(float, float, float, float, in CornerRadii)"/>
+    public DrawingScope PushClipOut(float x, float y, float width, float height, in CornerRadii radii)
+    {
+        _list.PushClipOut(x, y, width, height, radii);
+        return new DrawingScope(_list);
+    }
--- a/src/XylemUI.Rendering.D3D11/D3D11Renderer.cs
+++ b/src/XylemUI.Rendering.D3D11/D3D11Renderer.cs
@@ -2490,3 +2494,3 @@ (WriteState)
             rows[row] = new Vector4(inverse.M11, inverse.M12, inverse.M21, inverse.M22);
-            rows[row + 1] = new Vector4(inverse.M31, inverse.M32, clip.Scale, 0);
+            rows[row + 1] = new Vector4(inverse.M31, inverse.M32, clip.Outside ? -clip.Scale : clip.Scale, 0);
             rows[row + 2] = new Vector4(clip.X, clip.Y, clip.Width, clip.Height);
```

測るために足したもの（差分は省いた）:

- `D3D11Renderer.LastInstanceCount`: 最後の表示リストが書いたインスタンスの数（`WriteInstances` の終わりの `i`）
- `Scene.BuildAvatars`: 上の 3 つの形を、`frames --scopes avatars|avatars-ring|avatars-cutout --nested <数>` で描く。頭文字は 1 回だけ shaping し、毎フレーム同じグリフを描く
- `Frames`: 報告に `instances`・`commands`・`glyphs`・`states`・`frame_bytes`（上の割り当て）を足した
- `ClipOutPrototypeTests`: 上の「画素の確かめ」の 3 つ

## `MaxRoundedClips` との関係

試作では、抜く切り抜きは角丸の切り抜きと同じ枠を 1 つ使う。状態の行は `StateRows = 3 + 4 × MaxRoundedClips`（今は 2 なので 11 行）で、抜く切り抜きも角丸と同じ 4 行に入り、`BeginState` の同じループで掛けられる。そのため、角丸の切り抜きと抜く切り抜きの合計が `MaxRoundedClips`（2）を超えると、角丸と同じく層に描かれる。違うのは、`Merged` と `DropContaining` で含み合いを判定しないことである（抜く切り抜きは凸でないので、矩形の角が中にあっても含むとは言えない）。そのため、同じ抜く切り抜きを 2 回押しても 1 つにまとまらない。

この場面の Avatar（塗った円と頭文字）は、抜く切り抜き 1 つだけなので、層は作られなかった（どの回も `layers` は 0）。画像の Avatar は、画像を円に切る角丸の切り抜きと抜く切り抜きで 2 つになり、枠を使い切る。角丸の切り抜きの中（角丸のカード、角丸のスクロールの窓）に置くと 3 つ目になり、Avatar ごとに層になる。層の費用は `docs/benchmarks/r4d-clips.md`「角丸のクリップの上限」にある（層にすると、層のテクスチャへの描画と合成が増える）。新しい行で数え方を決めるときは、この場合（画像の Avatar を角丸の入れ物の中に並べた一覧）を測る必要がある。

## 結論

設計書 §11.3 の予算（120 Hz で CPU のフレームの p95 が 8.33 ms 未満。その内訳で表示リストの構築は 1.0 ms 未満、GPU への提出は 1.0 ms 未満）に照らすと、実際の画面にありうる数では費用は受け入れられる。

- **200 個:** 抜く形の増えは、CPU のフレームの中央値で 0.124 ms、GPU で 0.089 ms である。CPU のフレームの p95 は 1.105〜1.208 ms で、8.33 ms の予算の約 15 % に収まる。表示リストの段（58.0 µs 以下）も、Draw の段（p95 で 699.8 µs 以下）も、内訳の 1.0 ms の予算の中にある。割り当ては 0 バイトだった
- **1,000 個（窓に重ならずに並ぶ数の約 3 倍）:** CPU のフレームの p95 は 2.207〜3.187 ms で、8.33 ms の予算に収まる。ただし、Draw の段の中央値が 1.45〜1.50 ms になり、GPU への提出の 1.0 ms の内訳を超える（印を上に描く形は 0.95〜0.96 ms で、内訳の際にある）。また、CPU のフレームが遅く描き始める形の 2 ms の境に掛かり、Present から表示までの中央値が 2.5 ms から 14.9 ms に延びた
- **増えの元:** 増えの大部分は Draw の段と GPU にあり、表示リストの段の増えは小さい（Avatar 1 つ約 0.07 µs）。Draw の段と GPU の増えは、Avatar ごとに描く命令が 1 回増えること（状態の中の命令は別のシェーダで描くので、状態の外の印との境で分かれる）と、状態の行の書き込みと、`STATED` の変種での画素の描画を含む。どれがどれだけかは分けて測っていない。Core の行でこの費用を詰めるなら、まずこの内訳を、描く命令の数を変えない変種（印も状態の中で描く形など）で分けて測る
- **案 a との比べ:** 背景の色の輪の増えは、1,000 個でも GPU 0.036 ms、Draw の段 29 µs で、抜く形の GPU の約 10 分の 1、Draw の段の約 17 分の 1 だった。問い 6 は見た目（Mica の窓や画像の上で輪の色が後ろと合わない）で案 b に決まっており、この記録は案 b の費用がその決定を変えるほど大きくないことを示す

## 再現

試作は `main` の `d65aa7ec` の上に上の差分を当てた、切り離した worktree で作った。測定の後に元に戻した。

```powershell
# 試作の worktree（vendor/out と vendor/.build/tools を robocopy で写す）に上の差分を当てて作る
dotnet build tests/XylemUI.Rendering.D3D11.Tests -c Release
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>

# 画素の確かめ（WARP、窓 3 つ）
dotnet test --project tests/XylemUI.Rendering.D3D11.Tests --no-build -c Release -- --filter-class XylemUI.Rendering.D3D11.Tests.ClipOutPrototypeTests

# 1 回分。--scopes を avatars・avatars-ring・avatars-cutout、--nested を 200・1000 にした 6 つの組を、3 巡、順を変えて走らせた
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>/XylemUI.E2E.exe -Scene 'frames 1200 --scopes avatars-cutout --nested 1000' -Runs 1 -Out <file>.jsonl
```
