## 5. レンダリングアーキテクチャ：DisplayList + GPUバックエンド

### 5.0 DisplayList/PaintCommandとDamage

UiNodeとGPUバックエンドの間にDisplayListという中間表現を挟む。これにより2つの問題が同時に解決する。

1. **UiNodeとGPUバックエンドの結合度低下**: Metal/D3D11/wgpuの3バックエンドに加え、将来的なソフトウェアレンダラ・テストレンダラも同一のDisplayListから描画できる。
2. **Damageの正確な計算**: 「dirtyなノード」と「実際に再描画すべき画面領域」は別物である。矩形の移動・変形・不透明度変化を考慮すると、`old_rect ∪ new_rect`のunionを取る必要がある。

**DisplayListの原則**: `DisplayList`は「描画命令の列」であり、「GPU APIに近い中間表現」ではない。`PaintCommand`はGPU概念（頂点バッファ、シェーダー、テクスチャユニット等）を一切知らず、`FillRect→quad`、`GlyphRun→glyph instances`、`ClipRect→stencil/scissor`、`Transform→matrix`という変換はレンダラ側（`IRenderTarget` を実装する §5.2 のバックエンド）の責務とする。この境界を強く保つことで、将来`SoftwareRenderer`/`TestRenderer`/`PdfRenderer`等を同じDisplayListから構築できる。

```csharp
public readonly record struct CornerRadii(float TopLeft, float TopRight, float BottomRight, float BottomLeft);
// Paint・Border・BoxShadow は下の「形・塗り・影の API」（R4 の Grill）で決める。

// 論理表現。テスト・デバッガ表示・レンダラの単体テストで使う。
// 毎フレームの実体は DisplayListBuffer（§5.0.1）であり、このレコードは生成しない
public abstract record PaintCommand
{
    public sealed record FillRect(Rect Rect, Paint Fill, CornerRadii Radii, Border? Border) : PaintCommand;  // 非一様な角丸・ボーダー合成に対応(下記参照)
    public sealed record Shadow(Rect Rect, CornerRadii Radii, BoxShadow BoxShadow) : PaintCommand;
    public sealed record Image(Rect Rect, ImageHandle Handle) : PaintCommand;
    public sealed record GlyphRun(Rect Rect, GlyphInstance[] Glyphs, Color Color) : PaintCommand;
    public sealed record ClipRect(Rect Rect) : PaintCommand;
    public sealed record ClipRoundedRect(Rect Rect, CornerRadii Radii) : PaintCommand;
    public sealed record Transform(Matrix3x2 Matrix) : PaintCommand;   // System.Numerics。2Dアフィン（6要素）
    public sealed record Opacity(float Alpha) : PaintCommand;
}

public readonly record struct DamageRegion(Rect[] Rects);  // 前フレームとの差分領域(old_rect ∪ new_rect)の集合。用途は§5.0.1参照

internal static (DisplayList DisplayList, DamageRegion Damage) BuildDisplayList(UiTree tree, NodeHandle root)
{
    // dirty subtree(§2.4)が存在する場合のみ呼び出される。DisplayList全体を毎回
    // 線形に再構築する（差分パッチはしない、§5.0.1）。DamageRegionはこの再構築が
    // 必要だったことを示すフラグ的な用途と、オプションのOS通知用に算出するのみ。
    // DisplayList は FrameResource の DisplayListBuffer（§5.0.1）を指す軽量なビューである。
    ...
}
```

**SDF角丸矩形の実務上の制約**: 単一半径のSDF角丸矩形は、タブUI等で頻出する「4角の半径が異なる」形状（例: 上端のみ角丸）や、塗り色とボーダー色が異なる合成に対して、素朴な実装では表現力不足・シェーダー負荷増大・半透明時のフリンジ（黒ずみ/白抜け）を起こしやすい。`PaintCommand.FillRect`に`CornerRadii`（4角独立）と`Border?`（幅・色）を持たせ、シェーダー側で外側SDFと内側SDFを1パスで評価し、`border_color`と`fill_color`をアンチエイリアス領域で正しく線形補間する仕様をレンダリングパイプライン（§5.2各バックエンド実装）に固定する。

**描く語彙とオフスクリーンの層（D10 の Grill でオーナーが決定、Issue #167）:** Flutter（Impeller）・Avalonia（Skia）・GPUI の Windows の実装を読んで決めた（Issue #167 に行番号）。上の `PaintCommand` の一覧は、この語彙に広げる。実装は行 R4（V1 の前）と R5（V1 の後）で行う。

- **レンダラの形（Q1）:** レンダラは層を持てる形にする。層とは、中間のテクスチャに描いてから親に合成するものである。ただし、影・不透明度・矩形と角丸のクリップは、速い道として層を作らずに描く。
  - GPUI は、パスを 4× MSAA の中間テクスチャに描く所のほかは、1 パスで描く（`gpui_windows/src/directx_renderer.rs` 28・615〜720 行目）
  - Flutter は層（saveLayer）と背景のぼかしを持つ（`impeller/display_list/canvas.cc` 1736〜1780・2415〜2470 行目）
  - Avalonia は、影とぼかしを Skia の画像フィルタで描くので、どれも層になる（`Avalonia.Skia/DrawingContextImpl.cs` 330〜345 行目、`skia/src/core/SkCanvas.cpp` 261〜280 行目）
  - 層のテクスチャは、プールで使い回す。D3D11 の試作（NativeAOT、1,000 × 750 の描き先、400 × 300 の層に四角形 20 個、600 フレームの中央値、2 回）では、次のとおりだった
    - 使い回すと、層 1 つで CPU はほぼ変わらず（1.6〜2.4 µs に対して 1.8 µs）、GPU は 1 つ約 2.2 µs 増えた（10 個で 33.8 µs に対して 56.3 µs）
    - 毎フレーム作ると、CPU が層 1 つで 5〜6 µs 増え、10 個の p95 は 213〜224 µs だった
    - プールの持つメモリは、1 画素 4 バイト（400 × 300 で 480 KB）
- **グループの不透明度（Q5）:** Flutter と同じ形にする。表示リストを書くときに、子が重ならず、混ぜ方が通常の合成（SrcOver）で、色のフィルタなどが無いかを見分ける。そうなら、アルファを子に配って層を作らない。そうでないときだけ層に描いて、アルファを掛けて合成する（`display_list/dl_builder.h` 732〜773 行目、`impeller/display_list/canvas.cc` 1728〜1734 行目）。GPUI と Avalonia の既定は命令ごとのアルファだけで、子が重なる所の色が正しくないので採らない。子が重なるかの検査は、子の外接矩形を比べるので、子が多いと O(N²) になりうる（PR #239 のレビュー）。R4c の Grill で、Flutter と同じく、それまでの子の外接矩形の和集合と子ごとに 1 回比べる形に決めた。子 1 つに 1 回なので、打ち切りの上限は要らない（下の「層・クリップ・変換・`DrawingContext` の API」）
- **影（Q2）:** 角丸の矩形の影は、シェーダで解析的に描く（GPUI と同じ。`gpui_windows/src/shaders.hlsl` 913〜953 行目、x 方向は erf の近似の閉じた式、y 方向は 4 点）。
  - 持つもの: 角ごとの半径、外側と内側の影、広げ（spread）、ぼかしの半径、ずらし
  - Flutter の `rrect_blur.frag` が解析的に描くのは、4 隅が同じ半径のときだけである
  - Fluent のエレベーション（§13.2）は、これで表す。パスの形の影は、下の「任意のパスの API」で決めた（行 R5）
- **塗り（Q3）:** 矩形の塗りとボーダー、文字、パスの塗りに、塗り（`Brush`）を当てる。
  - 種類: 単色・線形・放射・円錐（sweep）
  - 色の数: 上限は設けない。色の並びはバッファで渡して、フラグメントシェーダで求める（Flutter の SSBO の経路、`impeller/entity/contents/linear_gradient_contents.cc` 209〜225 行目）
  - 補間: 既定は sRGB で、Oklab を選べる（GPUI と同じ、`shaders.hlsl` 317〜392 行目）
  - 色の帯を目立たせないため、ディザを掛ける
  - GPUI は線形の 2 色だけ、Flutter と Avalonia は 4 種類と 3 種類で、色の数に上限が無い
- **線・楕円・円弧（Q4）:** シェーダの SDF で描くので、1 パスのままである（Flutter の `uber_sdf.frag` と同じ）。
  - 線: 太さ、端の形（平ら・丸・四角）、破線
  - 楕円と円弧: 塗りと線
  - API と細部は、下の「線・楕円・円弧と文字の塗りの API」で決めた（R4b の Grill）。楕円の破線と楕円の円弧は行 R5 で入れる
  - 任意のパス（曲線、塗りと線、つなぎ目の形、破線）は、下の「任意のパスの API」のとおり、線を升に分けて GPU に渡し、シェーダで覆う割合を計算する（行 R5）
- **角丸のクリップ（Q6）:** 角丸の矩形のクリップは、命令ごとにシェーダの SDF で掛け、層を作らない。文字のグリフの命令（グレースケール・ClearType・色のグリフ）にも掛ける。角丸の枠の中のテキスト入力で、文字が角からはみ出さないためである（PR #239 のレビュー）。入れ子の扱いと矩形のクリップの掛け方は、R4c の Grill で決めた（下の「層・クリップ・変換・`DrawingContext` の API」）
- **層・不透明度・変換の中の文字（§5.0.3「ClearType」の契約、PR #239 のレビュー）:** 次のグリフは、ウィンドウの `GlyphCoverage` を上書きして `Gray` で描く（白黒の設定のときは `Aliased` のまま）。ClearType のカバレッジは下の画素の色が分からないと正しく混ぜられず、透明な ClearType の文字は意味が無いためである（GPUI のブレンドの状態の注記、`directx_renderer.rs` 1513〜1530 行目）。
  - 不透明度が 1 でないグループの中のグリフ。速い道でアルファを子に配った場合も含む
  - 層の中のグリフ
  - 変換（`Transform`）の中のグリフ。整数の画素の平行移動だけは、ClearType のまま描ける
  - アトラスのプロットより大きい文字は、どこにあっても図形として描き、ClearType にしない（行 T3、§5.0.3「プロットより大きい文字」）
  - この状態は、表示リストが自分の積んだ状態から知り、`DrawText` がそれを見る（R4c の Grill、下の「層・クリップ・変換・`DrawingContext` の API」）
- **背景のぼかし（Q7）:** アプリ内の Acrylic は、§13.2 のとおり v1.x のままにする。v1 の部品の範囲に要らないためである。形は、層の上に乗せる Flutter の形とする。今描いた分をテクスチャに取ってぼかし、新しい層の最初に描く（`impeller/display_list/canvas.cc` 2415〜2470 行目）。Avalonia はアプリ内ではぼかさず、OS の合成に任せている
- **利用者が描く拡張点（Q8）:** 表示リストの語彙を記録する公開の API（`DrawingContext`）を持つ。GPUI の `canvas()`、Flutter の `CustomPainter`、Avalonia の `Render` と同じ形である。生の GPU に触れる口（Avalonia の Skia のリースは `[Unstable]`）は持たず、GPU を直接使う描画は行 D11 のネイティブ描画領域に任せる
- **ヒット領域（Q9）:** v1 は、矩形と角丸の矩形にする（GPUI は矩形だけ）。任意のパスの当たり判定（Avalonia の `Geometry.FillContains`）は、行 R5 で入れる

**形・塗り・影の API（R4 の Grill でオーナーが決定、Issue #242）:** 行 R4 は 3 つに分けて実装する。

- **R4a:** 角丸の矩形（角ごとの半径）とボーダー（辺ごとの幅、1 つの塗り）、塗りを矩形の塗りとボーダーに当てること、影
- **R4b:** 線・楕円・円弧と、それらと文字に塗りを当てること
- **R4c 以降:** 角丸のクリップ（文字にも掛ける）、`Transform`、層とグループの不透明度、その中の文字のグレースケール、`DrawingContext`、角丸のヒット領域。R4c の Grill で、R4c・R4d・R4e の 3 つに分けた（下の「層・クリップ・変換・`DrawingContext` の API」）

型は次のとおりである。上の `PaintCommand.FillRect` の塗りと `Border` の色は、`Paint` である。

```csharp
// 塗り。Gradient が null なら Color の単色で、今の速い道で描く。
public readonly record struct Paint(Color Color, GradientBrush? Gradient = null);

// 作ったら変わらない。スタイルの値として 1 回作って使い回すので、フレームごとの確保は無い。
public sealed class GradientBrush
{
    public GradientKind Kind { get; }
    public float Angle { get; }                    // 線形: CSS と同じく 0 度が上、時計回り
    public Vector2 Center { get; }                 // 放射・円錐: 塗る形の箱に対する割合（0〜1）
    public float Radius { get; }                   // 放射: 箱の幅と高さの大きい方に対する割合
    public float StartAngle { get; }               // 円錐: 0 度が上、時計回り
    public ReadOnlySpan<GradientStop> Stops { get; } // 2 つ以上、位置の順。上限は無い
    public GradientColorSpace ColorSpace { get; }  // 補間の色空間
}

public enum GradientKind { Linear, Radial, Conic }
public enum GradientColorSpace { Srgb, Oklab }
public readonly record struct GradientStop(float Offset, Color Color);  // Offset は 0〜1

public readonly record struct BorderWidths(float Left, float Top, float Right, float Bottom);
public readonly record struct Border(BorderWidths Widths, Paint Paint);

// 角丸の矩形の影。Inset なら形の内側に描く。
public readonly record struct BoxShadow(Color Color, Vector2 Offset, float BlurRadius, float Spread, bool Inset = false);
```

- **表示リスト:** `DisplayList.FillRect` は、論理座標の矩形・`Paint`・`CornerRadii`・`Border?` を受け取る。今の `FillRect(x, y, width, height, Color)` は、単色・角丸なし・ボーダーなしの形として残す。`DisplayList.DrawShadow` は、論理座標の矩形・`CornerRadii`・`BoxShadow` を受け取る
  - 描く順は呼び出し側が決める。外側の影は形の前に、内側の影は塗りの後でボーダーの前に書く（Avalonia の順、`DrawingContextImpl.cs` 416〜540 行目）
  - 表示リストは、`GradientBrush` の参照を参照の並びに入れる。同じブラシが同じフレームに何度出ても、色の並びは GPU に 1 回だけ送る
  - 遷移の途中のブラシ（行 AN2、§2.14「グラデーションの混ぜ方」）は、内部の書き換えられるブラシである。書き換えるのは、そのノードを描く時だけなので、描き直していない表示リストが指すブラシの中身は変わらない。種類か色空間の違う 2 つを重ねる時は、層のグラデーションの行を続けて GPU に送る。それぞれの 2 行目に割合を持ち、後にまだ続く層は、種類の値に 3 を足して示す
  - 図形の塗りと枠の色は、続く層を 1 つのループで足す。動いていないグラデーションは、割合 1 の 1 層なので、ループは 1 回で終わる。新しいシェーダも、リストごとにシェーダを選ぶことも要らない。線と文字のグラデーションは重ねることが無いので、足すループを持たない
  - 塗りと枠の色の計算は、`[branch]` を付けた分岐の中に置く。`?:` で書くと、コンパイラは枠のある箱のすべてで、単色でも 2 つのグラデーションを計算する。分岐に入れると、枠のある単色の箱の GPU の時間は 2,332 µs から 959 µs になる（記録 `docs/benchmarks/an2-gradient-transitions.md`）
  - ループは途中で抜ける形（`for (;;)` と `break`）で書く。`do` で書くと、コンパイラが 1 回目を別に展開し、グラデーションの計算が 2 重になって、図形のシェーダが 1 つ約 7 KB 大きくなる（記録 `docs/benchmarks/an2-gradient-transitions.md`）
  - このループがあると、NVIDIA のドライバーは GPU のメモリをプロセスで 1 回だけ約 1.8 MB 多く使う（GeForce RTX 3060 Ti で、Todo の窓 1 つが 11.0 → 12.8 MB）。グラデーションを使わないアプリでも同じである。Intel Iris Plus では増えず、AMD は測っていない。絵を変えない書き直しを 5 つ試したが、どれも消えなかった。1 回だけで増え続けないので、残す（2027-01-01 オーナーの[決定](https://github.com/YUKIKEDA/XylemUI/issues/2227#issuecomment-8282354297)、[計測](https://github.com/YUKIKEDA/XylemUI/issues/2227#issuecomment-8282337221)）
- **グラデーションの位置:** 塗る形の箱に対する割合で持つ（CSS と Avalonia の `RelativePoint` の既定と同じ）。大きさの変わる部品に、そのまま使える
- **グラデーションの細部（PR #243 のレビュー、オーナー決定）:**
  - 補間は、アルファを掛けた値（premultiplied）で行う（CSS と同じ）。透明へ向かうフェードが灰色にくすまない。Oklab を選んだときも、アルファを掛けた Oklab で補間する。Skia・Flutter・GPUI の既定は掛けない値で補間する
  - 線形の長さは、色の両端が箱の角に来る CSS の長さ（|w·sin θ| + |h·cos θ|）にする
  - 放射は、v1 は円だけにする。半径は箱の幅と高さの大きい方に対する割合で、CSS の既定の楕円（farthest-corner）とは違う。楕円は要るときに足す
  - 0〜1 の外は端の色にし、繰り返し（CSS の `repeating-*`、Flutter の `TileMode`）は v1 に入れない。位置の等しい 2 つの色は、硬い境目にする
- **影の細部（PR #243 のレビュー、オーナー決定）:**
  - `BlurRadius` は CSS と同じく、ガウス分布の標準偏差の 2 倍である（σ = `BlurRadius` / 2）。Fluent 2 のエレベーションのトークン（§13.2）は CSS の `box-shadow` の値なので、そのまま渡せる。換算は 4 つとも違う。CSS の仕様は σ = 半径 / 2、Flutter は σ = 0.57735 × 半径 + 0.5（`lib/ui/painting.dart` 8712〜8714 行目）、Avalonia は σ = 0.288675 × 半径 + 0.5（`DrawingContextImpl.cs` 311〜316 行目）、GPUI は半径をそのまま σ に使う（`shaders.hlsl` 885〜930 行目）
  - `Offset`・`Spread`・`BlurRadius` は論理座標で、倍率を掛けるが画素には丸めない。影の矩形の辺は、塗りと同じく画素に丸める（W1 の丸め）。塗りの縁と影の縁がずれないためで、広げとぼかしは丸めた辺から描く
  - 外側の影は、形の内側では描かない（形で切り抜く）。CSS と同じで、半透明の塗りの下に影は透けない。Avalonia も、形の外側だけに描くクリップ（`ClipOperation = Difference`、`DrawingContextImpl.cs` 342・452・465 行目）で同じ結果になる。GPUI と Flutter は切り抜かない。シェーダが形の内側で影のアルファを 0 にする
- **角丸とボーダーの細部（PR #248 のレビュー）:**
  - 一辺の 2 つの半径の和が辺を超えるときは、表示リストが、すべての半径を同じ比で縮める。比は、辺の長さをその辺の和で割った値の最小である（CSS Backgrounds 3 の 5.5 節。Flutter と Avalonia が描く Skia の `SkRRect::scaleRadii` も同じ）。GPUI は縮めず、シェーダが各半径を短い辺の半分で切る
  - 縮めた後の半径は、短い辺の半分を超えることがある（幅 40 の箱の左上が 30、右上が 10 など）。シェーダの距離の場は、辺までの距離と、画素を含む角の正方形の円弧までの距離の最大にする。同じ辺の 2 つの角の正方形は重ならないので、画素を含みうるのは対角の 2 つの角までで、円弧の距離は 2 回求める。どの半径も短い辺の半分以下なら GPUI の式と同じ値になる
  - 距離の場に分岐は入れない。分岐を入れると、形のすべての画素が同じ側へ進む分岐でも、形の場面の GPU が 6〜10 % 延びた。2 回求める式は、半径を半分で切る式より 5 % 遅い（`docs/benchmarks/r4a-shapes.md`）
  - 影のぼかしは GPUI の式のままで、各半径を短い辺の半分で切った形をぼかす。影の切り抜き（外側の影を形の内側で消すこと、内側の影を形の内側に限ること）は塗りと同じ距離の場を使うので、影が形からはみ出さない
  - ボーダーは塗りの上に重ねる。塗りは箱全体に塗る（CSS の `background-clip` の既定、Flutter の `BoxDecoration`、Avalonia の `Border`、GPUI の `over`）。半透明のボーダーの下に塗りが透ける
  - ボーダーのある箱のグラデーションは、箱の外側の縁を基準にする。CSS はボーダーの内側の縁を基準にする（`background-origin` の既定が `padding-box`）
- **シェーダ:** 矩形のシェーダは 1 つにまとめ、角丸・ボーダー・塗りの種類・影を、インスタンスの種類で分ける。XylemUI は表示リストの順に描くので、影を別のシェーダにすると（GPUI の形）、影が来るたびに描く回数が増えるためである。インスタンスは、形の行の番号を足して 28 バイトから 32 バイトになった。R4a で測ると、今の場面（矩形 1,000 個と文字 1 行）の CPU の段は main と範囲が重なり、GPU は 110.6〜112.6 µs から 113.7〜114.7 µs になった。影 1,000 個とグラデーションの角丸 1,000 個の場面の GPU は約 1.10 ms で、そのうち影が約 0.72 ms だった（レビューの前の版で測った内訳。`docs/benchmarks/r4a-shapes.md`）
- **確かめ方:** WARP で描いた画素を読み戻し、CPU で求めた画素と、各チャネル 1 以内で比べる（今の文字のテストと同じ形）。影の CPU の基準は、シェーダの式の写しにしない。ガウス分布を数値で積分した値と比べ、erf の近似と y 方向 4 点の誤差がどれだけかを確かめる（PR #243 のレビュー）。加えて、CSS の `box-shadow` と並べた画像を、オーナーが 100・125 % で目で確かめる

**線・楕円・円弧と文字の塗りの API（R4b の Grill でオーナーが決定、Issue #251）:** Flutter（Impeller）・Avalonia と Skia・GPUI を読んで決めた（Issue #251 に行番号）。Flutter の SDF の道（`uber_sdf.frag`）は既定では切られていて、円弧と破線はいつも三角形に分けて描く。Avalonia に円弧の命令は無い。GPUI には線・楕円・円弧の命令が無く、文字の色は単色だけである。

```csharp
public enum LineCap { Flat, Round, Square }

// 破線。On を描き、Off を空ける。Offset は、線の始まりが模様のどこから始まるか。どれも論理座標。
public readonly record struct Dash(float On, float Off, float Offset = 0);

// 線。太さは論理座標で、線は形の線の中心に引く。
public readonly record struct Stroke(Paint Paint, float Width, LineCap Cap = LineCap.Flat, Dash? Dash = null);

// DisplayList に足す命令。座標・半径・太さは論理座標、角度は度（0 度が上、時計回り）。
public void DrawLine(float x1, float y1, float x2, float y2, in Stroke stroke);
public void FillEllipse(float centerX, float centerY, float radiusX, float radiusY, in Paint fill);
public void DrawEllipse(float centerX, float centerY, float radiusX, float radiusY, in Stroke stroke);
public void DrawArc(float centerX, float centerY, float radius, float startAngle, float sweepAngle, in Stroke stroke);
public void FillSector(float centerX, float centerY, float radius, float startAngle, float sweepAngle, in Paint fill);

// 文字をグラデーションで描く。箱は、ブラシの割合を測る箱で、論理座標。単色の DrawText はそのまま残す。
public float DrawText(ReadOnlySpan<ShapedGlyph> glyphs, Font font, float size, GlyphAtlas atlas, float x, float baseline,
    GradientBrush brush, float boxX, float boxY, float boxWidth, float boxHeight,
    GlyphCoverage coverage = GlyphCoverage.Gray, bool aliased = false);
```

- **線の型（Q1）:** 太さ・端の形・破線と塗りを、1 つの値の `Stroke` にまとめる（Avalonia の `Pen` と同じ形）。スタイルの値として 1 回作って使い回すので、R4a の `Border` と同じく、フレームごとの確保は無い
- **太さ（Q2）:** 太さ 0 は描かない（Avalonia と同じ）。Skia と Flutter では、太さ 0 は拡大しても 1 画素のまま描くヘアラインだが、部品にそれは要らない。1 画素より細い線は細くせず、覆う面積の分だけ薄く描く（Flutter の `ExpandRectToPixelMinimum` と同じ見え方）。太さが負か数でなければ、`ArgumentOutOfRangeException` を投げる
- **線の位置（Q3）:** 線は形の線の中心に引き、太さの半分ずつが両側に出る（Flutter・Avalonia・Skia・SVG と同じ）。内側や外側にそろえるときは、部品が形を太さの半分だけ縮めるか広げる（Flutter の `BorderSide.strokeAlign`、Avalonia の `Ellipse` が境界を縮めるのと同じ）。線の座標は画素に丸めない（Skia と Flutter と同じ。Flutter が丸めるのは軸に平行なヘアラインだけで、XylemUI はヘアラインを持たない）。画素にそろった区切り線は、`FillRect` で描く
- **端の形:** `Flat` は端で切る。`Round` は太さの半分の半円を、`Square` は太さの半分の正方形の半分を、端の先に足す（SVG の `stroke-linecap`）。長さ 0 の線と掃く角度 0 の円弧は、`Flat` なら描かず、`Round` と `Square` なら端の形だけを描く（SVG と同じ。Flutter も、長さ 0 で端の形が `Flat` なら描かない）
- **破線（Q4・Q5）:** 描く長さと空ける長さの 2 つで、論理座標である（SVG の単位、Flutter の `DrawDashedLine`、Skia の破線の速い道の 2 つの間隔）。端の形は破線の 1 本ごとに付けるので、`On` が 0 で `Round` なら点の並びになる。重なった端も 1 回だけ塗る（SVG と同じく、線全体を 1 つの形として塗る）。`On` と `Off` が負か数でないか、2 つとも 0 なら、`ArgumentException` を投げる
  - 付けられる形は、線・円（`DrawEllipse` の 2 つの半径が等しいとき）・円の円弧である。長さは、円では中心線の弧の長さ（角度 × 半径）で、円の模様は 0 度（上）から時計回りに始まる
  - 楕円の破線は行 R5 で入れる。楕円の周りの長さは画素ごとに楕円積分が要り、Skia も楕円の破線はパスに回す。それまでは、半径の違う `DrawEllipse` に破線を渡すと `ArgumentException` を投げる
  - 一点鎖線のような 3 つ以上の間隔は、行 R5 のパスの線で入れる（Avalonia は太さの倍数の配列を持つ）
- **円弧（Q6〜Q8）:** 中心と半径で決める円の円弧だけにする。部品の円弧（進み具合の輪、回るしるし）は円である。楕円の円弧は、行 R5 のパスで描く（Flutter は三角形に分けて描き、Skia もパスに回す）
  - 角度は度で、0 度が上、時計回りが正である。XylemUI の線形と円錐のグラデーション（CSS）と同じにして、円錐のグラデーションと円弧の始まりをそろえる。Flutter・Avalonia・SVG は 0 度が右（3 時）である
  - 掃く角度が負なら反時計回りで、絶対値が 360 度以上なら円になる（`DrawArc` は端の形の無い円、`FillSector` は円板）
  - `DrawArc` は開いた円弧の線で、両端に端の形を付ける。`FillSector` は中心を含む扇形の塗りである（Flutter の `useCenter`、Avalonia の `Sector`）。弓形の塗りと、中心まで閉じた扇形の線は入れない
- **太い線:** 太さの半分が半径を超える円・楕円・円弧の線は、内側の穴が無くなり、円板（円弧では、端の形を含めた扇形に近い形）になる。形の線までの距離から太さの半分を引くので、シェーダも CPU の基準も同じ形を描く（PR #252 のレビュー）
- **楕円（Q9）:** 半径が 0 なら描かない。負か数でなければ、`ArgumentOutOfRangeException` を投げる。線は楕円までの距離が正しくないと、太い線の幅がむらになる。CPU で求めた正しい距離（数値で求めた最も近い点までの距離）の基準と、各チャネル 1 以内で一致させる。式（Flutter の `uber_sdf.frag` のニュートン法 5 回、または近似式）は、実装で測って選ぶ
- **形の塗りの箱（Q10）:** グラデーションの割合を測る箱は、塗りでは形の箱（楕円の箱、扇形では円全体の箱）とし、線ではそれを太さの半分だけ広げる（Avalonia と同じ）。線分は、両端を含む箱を太さの半分だけ広げる。Avalonia は線分の箱を広げないので、水平な線で高さが 0 になる。端の形と破線は、箱に入れない
- **文字の塗り（Q11・Q12）:** グラデーションの文字は、箱を必ず受け取る。部品は自分の箱（何行もあるテキストなら全体の箱）を渡すので、行をまたいで 1 つのグラデーションになる（CSS の `background-clip: text` が要素の箱を使うのと同じ）。Avalonia はグリフのインクの箱、Flutter はキャンバスの座標を使う。既定の箱は持たない。R4b の当時は `Font` が文字の縦の大きさ（アセンダとディセンダ）を持たず、V1 の `Text` の行の高さと一緒に決めるとした。今は `Font.Ascent`・`Descent` を持つが、既定の箱は持たないままである（D9 の設計で文を直した）
  - グリフアトラスのまま描き、画素ごとにグラデーションの色を求めてカバレッジに掛ける。グレースケールと ClearType のコントラストの補正も、その画素の色で行う。Flutter はグラデーションの文字をパスに直して塗るので、ClearType にならない
  - 色のグリフ（絵文字）は、今と同じく色の不透明度だけを受け取り、その画素のグラデーションのアルファを掛ける
  - 文字の色で塗る層を持つ色のグリフ（T6・T9、パレットの 0xFFFF）は、その層をブラシの最初の色（不透明にした色）で描く。層の色はアトラスに焼き込まれるので、画素ごとに変えられない。アトラスに頼むときの文字の色（`GlyphRequest.TextColor`、キーに入る）も、この色にする。Segoe UI Emoji にこうしたグリフは無い（T6 で 3,487 個を調べた）が、ほかのフォントのために契約として決めておく（PR #252 のレビュー）
  - **表示リストの記録（PR #252 のレビュー）:** グリフの run は、今の色に加えて、形の行の番号を持つ。単色の run は -1、グラデーションの run は、ブラシの添え字と箱を書いた形の行を指す（R4a の形の行と同じ並び）。T5 の `ResolveGlyphs` が run を作り直すとき（`Rebuild`）、色のグリフの所で割った両側の run に、同じ色と形の行の番号を写す。グラデーションの run の待ちのグリフは、上の文字の色でアトラスに頼む。テストは、色のグリフと、アトラスにまだ無いグリフが混ざったグラデーションの文字を `ResolveGlyphs` に通し、割った両側の run がブラシを持つことを確かめる
  - 箱は、ほかの命令（`FillRect(x, y, width, height)`）と同じく、4 つの `float` で受け取る。公開の矩形の型（`Rect` は layout の中の型で公開していない）を、この命令のためだけに足さないためである（PR #252 のレビュー）
- **費用（Q13）:** 単色の文字と矩形の費用は変えない。`draw-text` と `frames` の GPU を main と交互に測り、ばらつきの範囲に収める。R4a で、画素シェーダの分岐はすべての画素を遅くした（PR #248）。グリフのシェーダにグラデーションを入れる形（分岐の無い形か、別のシェーダにして描く回数を増やす形か）と、線・楕円・円弧を矩形のシェーダの種類に足す形は、実装で測って選び、ここに書く
  - **選んだ形（R4b の実装、`docs/benchmarks/r4b-curves.md`）:** 線・楕円・円弧・扇形と、グラデーションの文字（グレースケールと色のグリフ、ClearType）は、それぞれ画素シェーダを分ける。描く回数は、画素シェーダの種類が変わる所で増える。矩形とグリフの画素シェーダは R4a のままである
  - 線・楕円・円弧を矩形のシェーダの種類として足した版は、矩形だけの場面（`frames`）の GPU が 3〜4 µs、R4a の形の場面（`frames --shapes`）が 3 % 延びた。そのシェーダに入った分だけ、すべての画素が遅くなる（R4a と同じ）。分けた版は、どちらも main とばらつきの範囲で同じで、線・楕円・円弧の場面の GPU も 1,073 µs から 1,050 µs に下がった
  - 線・楕円・円弧の値は、形と影の記録（`ShapeRecord`）に入れず、別の並び（`CurveRecord`）に入れる。`ShapeRecord` に足した版は、R4a の形の場面の表示リストの段が 3 µs 延びた
  - 破線は、画素の位置から近い破線だけを測る。線では前後の 2 本（画素の位置を線の長さの中に収めてから選ぶ）、円弧では 3 本である。円弧の平らな端と四角い端は円の外へまっすぐ伸びるので、円の外では 1 つ前の破線の端のほうが近いことがある。円全体では、継ぎ目（始まり）の両側の最初と最後の破線も測り、継ぎ目で接する 2 本は 1 本としてつなぐ。破線の無い円は端の無い輪である
- **確かめ方:** WARP で描いた画素を読み戻し、CPU の基準と各チャネル 1 以内で比べる（R4a と同じ）。基準は線分・円・円弧までは正しい式、楕円は数値で求めた最も近い点で求める。仕様の端の場合（`.cursor/rules/spec-checks.mdc`）として、半透明の線と破線の重なった端（`Off` が太さより短い `Round` の破線）、1 画素より細い線、長さ 0 の線、360 度を超える円弧、太さの半分が半径を超える円・楕円・円弧の線、半透明のグラデーションの文字を入れる。加えて、同じ形を SVG で描いたページと並べた画像を、オーナーが 100・125 % で目で確かめる

**任意のパスの API（行 R5、[Issue #1736](https://github.com/YUKIKEDA/XylemUI/issues/1736)）:** オーナーが決めたのは、次の表の物だけである。表に無い物は、下の文で印を付けた。「導いた」は、オーナーの決定か、SVG の決まりか、今の XylemUI の決まりから決まる物で、「作り手の選択」は、アプリの作り手にも使う人にも見えない、作りの細部である。

| オーナーが決めたこと | 記録 |
| --- | --- |
| 縁は今の線や円と同じ滑らかさ。`Build` で作った形は変えられない。SVG の文字列から作れる | [1 回目](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-7990362366) |
| 塗りの既定は `NonZero`（`EvenOdd` も選べる）。つなぎ目の既定は、とがりで上限 4（丸と平らも選べる）。破線の長さはいくつでも並べられる。当たり判定は塗りと線の両方 | [2 回目](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-7990386723) |
| 任意の形で切り抜ける。長さ・位置・向きを調べられる。形どうしの足し算と引き算は別の行 | [3 回目](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-7990793427) |
| 影で指定するのは、色・ずらし・ぼかし | [影](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-7990806281) |
| 型の名前は `PathGeometry` | [名前](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-7991789342) |
| 重なる所は 1 画素に 32 点を調べ、点の置き方の直しを入れる | [滑らかさ](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8013895594)、[最大の差を測り直した後の答え](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8082076851) |
| どの要素も切り抜ける。大きさに合わせる形も渡せる。自分のフォーカスの輪は切らない | [切り抜き](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014804193)、[大きさ](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014933674)、[輪](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014934154) |
| 要素の切り抜きの名前は `Clip` と `ClipToSize` | [名前](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016350247) |
| SVG の文字列の間違いは例外で知らせる。例外の出ない `TryParse` も持つ | [間違い](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016351791) |
| 始まりの点を決めずに線を引くと例外 | [始まり](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016352923) |
| 円弧は、終わりの点と半径でも、中心と角度でも書ける | [円弧](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016354773) |
| 切り抜きの層を作れない時は、形の外接の矩形で切る | [層](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016085760) |
| 書きかけの輪郭の後の `ArcAround` は、いつも線でつなぐ | [つなぎ](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016661388) |
| 輪郭が 2 つ以上ある形の長さと位置は、全部をつないだ 1 つの長さで数える | [数え方](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016660487) |
| 長さの範囲の外の位置は「無い」（`false`） | [範囲の外](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016660951) |
| 輪郭の境目ちょうどの距離では、次の輪郭の始まりを返す | [境目](https://github.com/YUKIKEDA/XylemUI/pull/1866#issuecomment-8017944399) |
| 長さ 0 の形は、距離 0 でその点を返す。向きは右 | [長さ 0](https://github.com/YUKIKEDA/XylemUI/pull/1866#issuecomment-8017950558) |
| 波線の細かさは、線の太さに合わせる | [波線](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016646448) |
| 影は、形の内側に描かない | [影](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8019227195) |
| 切り抜いた要素の読み上げの矩形は、要素の矩形のまま | [読み上げ](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016646898) |
| 切り抜きの形を書き直したら、アプリが `Clip` をもう一度呼ぶ | [書き直し](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016662333) |
| 組み立てる側の名前は `PathBuilder`・`Build`・`BuildInto`・`ArcAround` | [組み立て](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016691810) |
| 毎フレーム変わる形を確保 0 で描ける。1 つの形を書き直す | [用意する](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014805048)、[書き直す](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014934657) |

型の名前は `PathGeometry` である（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-7991789342)）。`Path` は .NET の `System.IO.Path` と同じ名前で、`ImplicitUsings` が有効なアプリでは、`Path` と書いた行がコンパイルエラー（CS0104）になる。

**ほかの名前（今の名前から導いた）:** `FillPath`・`DrawPath`・`DrawShadow`・`HitRegion`・`PushClip` は今の描く命令の名前に、`PathShadow` は `BoxShadow` に、`DashPattern` は `Dash` に、`ClipShape` は `Clip` にそろえた。例外の型は .NET の決まりに従う。

```csharp
public enum FillRule : byte { NonZero, EvenOdd }
public enum LineJoin : byte { Miter, Round, Bevel }
public enum PathOperation : byte { Union, Intersect, Difference, Xor }   // 合わせる、重なりだけ、引く、重なりを除く

// 形。座標は論理座標。Build・Parse・Combine・Transform が作る形は変わらず、どのスレッドで作ってもよい。
public sealed class PathGeometry
{
    public PathGeometry();                                             // 空の形。中身を、名前が Into で終わるメソッドで書き直せる
    public static PathGeometry Parse(ReadOnlySpan<char> svgPathData, FillRule fillRule = FillRule.NonZero);
    public static bool TryParse(ReadOnlySpan<char> svgPathData, FillRule fillRule, out PathGeometry? path);

    public FillRule FillRule { get; }
    public float Length { get; }                                       // 全部の輪郭の長さの和
    public bool FillContains(Vector2 point);
    public bool StrokeContains(Vector2 point, in Stroke stroke);
    public bool TryGetPoint(float distance, out Vector2 point, out Vector2 direction);

    // 新しい形を作る。行 R15。
    public PathGeometry Combine(PathGeometry other, PathOperation operation);
    public PathGeometry Transform(Matrix3x2 matrix);

    // 同じ計算を、書き直せる形 result の中身にする。
    public void CombineInto(PathGeometry other, PathOperation operation, PathGeometry result);
    public void TransformInto(Matrix3x2 matrix, PathGeometry result);
}

// PathGeometry を組み立てる。Build の後も続けて使え、前に作った形は変わらない。
public sealed class PathBuilder
{
    public PathBuilder MoveTo(float x, float y);
    public PathBuilder LineTo(float x, float y);
    public PathBuilder QuadTo(float controlX, float controlY, float x, float y);
    public PathBuilder CubicTo(float control1X, float control1Y, float control2X, float control2Y, float x, float y);
    public PathBuilder ArcTo(float radiusX, float radiusY, float rotation, bool largeArc, bool clockwise, float x, float y);
    public PathBuilder ArcAround(float centerX, float centerY, float radiusX, float radiusY, float startAngle, float sweepAngle);
    public PathBuilder Close();
    public PathGeometry Build(FillRule fillRule = FillRule.NonZero);
    public void BuildInto(PathGeometry path, FillRule fillRule = FillRule.NonZero);   // 書き直せる形の中身を置き換える
    public void Reset();
}

// 線にはつなぎ目を足す。破線は、長さをいくつでも並べられる。
public readonly record struct Stroke(Paint Paint, float Width, LineCap Cap = LineCap.Flat, Dash? Dash = null,
    LineJoin Join = LineJoin.Miter, float MiterLimit = 4);
public readonly record struct Dash(float On, float Off, float Offset = 0)
{
    public Dash(DashPattern pattern, float offset = 0);
}
public sealed class DashPattern(params ReadOnlySpan<float> lengths);   // 変わらない。値で比べる

public readonly record struct PathShadow(Color Color, Vector2 Offset, float BlurRadius);

// DrawingContext と DisplayList に足す命令
public void FillPath(PathGeometry path, in Paint fill);
public void DrawPath(PathGeometry path, in Stroke stroke);
public void DrawShadow(PathGeometry path, in PathShadow shadow);
public void HitRegion(PathGeometry path);
public void HitRegion(PathGeometry path, in Stroke stroke);
public DrawingScope PushClip(PathGeometry path);

// ElementExtensions に足す。座標はノードの border box の左上から
public static Element Clip(this Element element, PathGeometry? path);                                       // null で外す
public static Element ClipToSize(this Element element, ClipShape shape, FillRule fillRule = FillRule.NonZero);
public delegate void ClipShape(PathBuilder path, Size size);           // size はノードの border box の大きさ
```

**パス — 形:**

- **`Build` と `Parse` が作る形は変わらない:** 1 回作り、スタイルの値のように使い回す。同じ物を描き続けるフレームは、確保も形の計算もしない
- **輪郭（SVG から導いた）:** `MoveTo` か、閉じた後の最初の命令が、新しい輪郭を始める。塗りは、閉じていない輪郭も、始まりへまっすぐ閉じたものとして塗る。線は、`Close` した輪郭だけを閉じ、始まりの角にもつなぎ目を付ける（SVG と同じ）
- **`MoveTo` の前の線（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016352923)）:** 例外を投げる。型は `InvalidOperationException` である。自分で始まりを持つ `ArcAround` だけは、`MoveTo` が無くても使える
- **円弧（書き方を 2 つ持つことはオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016354773)）:**
  - **終わりの点と半径（`ArcTo`）:** SVG の `A` と同じ決まりにする（SVG から導いた）。半径が 0 なら直線、半径が足りなければ届く大きさまで広げる。楕円の円弧は、これで描く
  - **中心と角度（`ArcAround`）:** 始まりの角度から、掃く角度だけ進む円弧を足す。扇形や、ほかの線とつないだ円弧を、終わりの点を計算せずに書ける
    - **角度（今の `DrawArc` から導いた）:** 度、0 度が上、時計回りが正である。負なら反時計回りになる。絶対値が 360 度以上なら、1 周で止める。Flutter の `arcTo` は 0 度が右で、2π の倍数では何も描かない（3.47.8 の `painting.dart` 2990〜3003 行目）
    - **前の点とのつなぎ（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016661388)）:** 書きかけの輪郭があれば、今の点から円弧の始まりへまっすぐ線を引いて続ける。離したい時は、先に `MoveTo` を書く。無ければ（最初か `Close` の後なら）、円弧の始まりから新しい輪郭を始める。離れが、座標と半径の大きい方の 100 万分の 1 以下なら、同じ点とみなして線を引かない（作り手の選択）。アプリが計算した点の丸めの差で短い線ができ、そこに、とがったつなぎ目が出るのを防ぐ
    - **半径:** 2 つの半径が違えば、楕円の円弧になる。角度は、円で測ってから縦横に伸ばす。0 なら、つぶれた線か点になる。負なら `ArgumentOutOfRangeException` を投げる
- **数でない座標（上の「`MoveTo` の前の線」の決定から導いた）:** NaN と無限大は `ArgumentOutOfRangeException` を投げる。間違いを、起きた所で知らせる。半径と角度も同じである。引数が有限でも、円弧の点が `float` の範囲を超える時は、同じ例外を投げ、形は変えない（同じ決定から導いた）。SVG の文字列では、間違いとして扱う。半径が弦に比べて大きすぎ、短い方の円弧が直線と区別できない時は、直線にする
- **空の形（SVG から導いた）:** 何も描かず、どの点にも当たらない。空の形で切り抜くと、中は何も描かれない
- **SVG の文字列（作れることと、間違いを例外で知らせることは決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016351791)。読む字は SVG から導いた）:** `M L H V C S Q T A Z` の大文字と小文字を読む。数は、文化によらず `.` で読む。間違いがあれば、`Parse` は位置を書いた `FormatException` を投げ、`TryParse` は `false` を返す。SVG の表示の決まりは「間違いの手前まで描く」だが、それでは書き間違いに気付けないので採らない。空の文字列は空の形になる

**パス — 書き直せる形（毎フレーム変わる形を、確保 0 で描く。オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014805048)。1 つの形を書き直す形にすることも[決定](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014934657)。名前も[決定](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016691810)。覚えた計算と写し方は作り手の選択）:**

- **使い方:** アプリが `new PathGeometry()` を 1 つ持ち、フレームごとに `PathBuilder.Reset`、点の追加、`BuildInto` の順に呼ぶ。`PathBuilder` も形も、育った配列を使い回すので、点の数が変わらない波は、最初の数フレームの後は確保 0 になる
- **持ち主:** 形を作ったアプリである。フレームワークは、書き直しも片付けもしない
- **共有:** 書き直すと、その形を使うすべての所が変わる。別々に動かす物は、別々の形にする。テーマの値のように皆で使う形は `Build` で作る
- **変わらない形を渡した時（`Build` で作った形は変えられない、という決定から導いた）:** `BuildInto` は `InvalidOperationException` を投げる。`Build` で受け取った形が、後から変わることは無い
- **描いた後に書き直した時:** 描く命令とヒット領域は、書き直せる形の点を、呼んだ時に表示リストの配列へ写す。だから、そのフレームの絵も、次のフレームまでの当たりも変わらず、絵と当たりは食い違わない。1 つの形を、1 フレームの中で書き直しながら何度も描ける。変わらない形は、写さずに参照を持つ
  - Flutter 3.47.8 も、描く時の写しを使う（`Path.reset` は engine の `painting.dart` 3115 行目、写しは `path.cc` 344〜349 行目の `snapshot`）。Avalonia 12.1.4 の `StreamGeometry` も、`Open` で同じ物を書き直せる（`StreamGeometry.cs` 64〜67 行目）
  - Debug の検査で禁じる形は採らない。写しがあれば、間違いが起きない
- **覚えた計算:** 形は版の番号を持ち、`BuildInto` のたびに増やす。長さ、外接の矩形、当たり、描く側の升は、番号が違えば作り直す。書き直した形の升は、前の版の升の配列に書くので、動く形が、変わらない形の結果を追い出さない。変わらない形は、塗りと線のそれぞれで、縮尺か太さの違う升を 4 つまで持つ。倍率の違う窓に同じアイコンを描いても、作り直さない。同じ番号のまま描くフレームは、升も作り直さない
- **スレッド:** 書き直せる形は、一度に 1 つのスレッドだけで使う。描く命令に渡した後は、UI スレッドだけで書き直す。変わらない形は、どのスレッドから同時に読んでもよい。長さと当たりのための計算は、最初に聞かれた時に作り、2 つのスレッドが同時に作った時は、どちらかの結果が残る（中身は同じ）

**パス — 塗り:**

- **既定は `NonZero`:** 自分と重なる所も塗る。`EvenOdd` も選べる
- **グラデーションの箱:** 今の決まり（この節の「形の塗りの箱（Q10）」）に合わせる。塗りは形の外接の箱、線はそれを太さの半分だけ広げた箱である。とがったつなぎ目は、箱から出てもよい（Q10 で、端の形を箱に入れないことから導いた）
- **縁:** 今の線と円と同じ滑らかさにする。自分と重なる所の違いは、下の「描き方」に書く

**パス — 線:**

- **つなぎ目:** 既定は、とがり（`Miter`）で上限 4 である（決定）。上限を超えた角の形は SVG から、例外は「始まりの点」の決定から導いた。上限は、とがりの長さと太さの比で、超えた角は平らに切る。上限が 1 より小さいか数でなければ、`ArgumentOutOfRangeException` を投げる。来た方へ折り返す角（180 度）は、いつも平らになる
- **破線（いくつでも並べられることは決定。数え方は SVG から、例外は「始まりの点」の決定から導いた）:** 長さは論理座標で、描く・空ける・描く…と並べる。奇数個なら 2 回つなげて偶数個にする（SVG と GPUI と同じ）。負か数でない長さと、全部 0 の並びは `ArgumentException` を投げる。模様は、輪郭ごとに始まりから数え直す。端の形は破線の 1 本ごとに付け、1 本の途中の角にはつなぎ目を付ける
- **3 つ以上の長さと、線・円・円弧（破線の決定から導いた）:** `DrawLine`・`DrawEllipse`・`DrawArc` にも渡せる。中でパスとして描く。半径の違う `DrawEllipse` に破線を渡した時の `ArgumentException` は無くなる
- **今の決まりのまま（導いた）:** 太さ 0 は描かない。1 画素より細い線は薄くする。長さ 0 の線は、丸か四角の端だけを描く。線は形の中心に引く
- **自分と重なる半透明の線（SVG から導いた）:** 1 つの線として塗るので、重なる所も濃くならない

**パス — 影:**

- **指定できるのは、色・ずらし・ぼかしの 3 つ:** 広がりは持たない。`BlurRadius` は `BoxShadow` と同じく、標準偏差の 2 倍である（倍率は `BoxShadow` から導いた）
- **形の内側には描かない（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8019227195)）:** 半透明の塗りの下に影が透けない。塗りの無い形でも、内側は空いたままである。今の矩形の影と同じで、Avalonia 12.1.4 も矩形の影の内側を切り抜く（`DrawingContextImpl.cs` 342・451〜452 行目）

- **変換の中では、ずらしとぼかしも形と一緒に回り、伸びる（作り手の選択）:** `BoxShadow` と同じである
- **描き方（作り手の選択）:** 形を白で層に描き、横と縦の 2 回に分けてガウスでぼかし、影の色を掛けて、形の外だけに描く。同じ計算を 1 枚の絵の中で済ませる式は、四角には有っても、自分と重なりうる形には無い
  - **大きいぼかし:** 層の 1 画素を、画面の $k \times k$ 画素にする。$k$ は、層の中の標準偏差が 2 画素以上に残る、最も大きい 2 のべき乗である。形の升は $k$ 分の 1 の倍率で作るので、縮める手間は無い。伸ばす時は双線形で読む。縮めた画素の平均と双線形が持つ分散 $(k^2-1)/12 + k^2/6$ は、ぼかす前に引く
  - **1 画素より小さいぼかし:** 層は画素ごとの平均しか持たないので、標準偏差が 1 画素より小さいと、まっすぐな縁でも正しい値と最大 11/255 ずれる（計算）。ガウスの値をそのまま重みにすると最大 31/255 ずれるので、少し広いガウスを使う。1 画素では約 4/255、2 画素以上では約 1/255 である。どれも、影の色のアルファが 1 の時の値で、薄い影ではその分小さい
  - **回して伸ばした変換:** ぼかしは斜めの楕円になる。縦の 1 段ごとに、読む所を横へ一定の幅ずらすと、2 回のぼかしのままで楕円になる
  - **形の外だけに描く:** 影の届く範囲から、形が全部を覆う升を除いて描く。縁の升では、影に「1 − 形の覆う割合」を掛ける。シェーダは、`PSPath` の層を読む側に分岐を 1 つ足し、ぼかしの種類を 1 つ増やす。普通のパスの画素の仕事は変わらない
  - **層の大きさ:** 画面に見える影の範囲と、そこに届く形の範囲だけにする。影が見えない時は、層を作らない
  - **層を作れない時（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8086979787)）:** その影だけを描かない。形そのものは普通に描く。Flutter の Impeller と同じである（`gaussian_blur_filter_contents.cc` 884〜885・913〜914 行目、`filter_contents.cc` 159〜162 行目）。Skia は CPU でぼかし直し、それも失敗したら何も描かない（`GrBlurUtils.cpp` 1449〜1477 行目）。Avalonia と WinUI のコードは、この点では見ていない
  - **描き直すフレームごとにぼかす（作り手の選択）:** ぼかした絵は、まだフレームをまたいで持たない。何も変わらない間はフレームを描かないので、費用が掛かるのは、同じ窓のほかの所が動いている時である。持つ形は、#2018 の後に行 R5 の小さい PR で、時間とメモリを測ってから入れる（[条件](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8299625927)）

**パス — 長さと位置:**

- **`Length`（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016660487)）:** 輪郭の長さの和である。閉じた輪郭は、閉じる線も数える
- **`TryGetPoint`（範囲の外で `false` を返すことはオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016660951)）:** 始まりからの距離にある点と、進む向き（長さ 1）を返す。輪郭が続く時は、前の輪郭の終わりの次が、次の輪郭の始まりになる。距離が 0 より小さいか `Length` より大きければ `false` を返す。角の上では、後の線の向きを返す
- **輪郭の境目（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1866#issuecomment-8017944399)）:** 前の輪郭の終わりと次の輪郭の始まりは同じ距離になるので、次の輪郭の始まりを返す
- **点だけの形（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1866#issuecomment-8017950558)）:** 長さ 0 の形（点だけの円弧など）は、距離 0 でその点を返し、向きは右にする。SVG も、長さ 0 の線の端を右向きに描く
- **計算の細かさ（作り手の選択）:** 長さと当たりは、曲線を短い直線に分けて計算する。直線と曲線の離れは 0.01 画素までで、形の幅と高さの大きい方の 1 万分の 1 がそれより小さければ、そちらまでにする。1 × 1 の箱に描いたアイコンを拡大しても、粗くならない。点と向きは、直線ではなく元の曲線から求める
- **円弧の持ち方（作り手の選択）:** 45 度までの 3 次曲線に分けて持つ。離れは半径の 100 万分の 4.3 で、半径 1,000 でも 0.004 画素である。90 度ずつに分けると 0.27 画素になる

**パス — 形どうしの計算と変換（行 R15、[Issue #1743](https://github.com/YUKIKEDA/XylemUI/issues/1743)）:**

2 つの形から 1 つの形を作る `Combine` と、動かす・回す・拡大した形を作る `Transform` を持つ。次の 2 つの記録がオーナーの決定で、ほかの文には、この節の初めと同じ印を付けた。

- **計算の種類と結果（[決定](https://github.com/YUKIKEDA/XylemUI/issues/1743#issuecomment-8296908822)）:** 合わせる・重なりだけ・引く・重なりを除く、の 4 つを持つ。曲線でできた形の結果は、曲線のまま残す。形を変換することも、この行に入れる。結果は、新しい形としても、前に作った形への書き直しとしても受け取れる
- **名前（[決定](https://github.com/YUKIKEDA/XylemUI/issues/1743#issuecomment-8296982488)）:** 計算の種類は `PathOperation` の値で渡す。書き直す方は、`BuildInto` と同じく名前が `Into` で終わる

```csharp
// 札から円を抜いた形を作る。
PathGeometry ticket = card.Combine(hole, PathOperation.Difference);

// ドラッグの間、円を動かして、フレームごとに抜き直す。moved と cut は new PathGeometry() で 1 度だけ作る。
hole.TransformInto(Matrix3x2.CreateTranslation(drag), moved);
card.CombineInto(moved, PathOperation.Difference, cut);
```

**2 つの形の読み方と結果（導いた）:**

- **計算するのは塗る範囲:** それぞれの形を、自分の `FillRule` で読む。閉じていない輪郭は、塗りと同じく、始まりへまっすぐ閉じたものとして読む。線の太さは入らない
- **引く順:** `a.Combine(b, PathOperation.Difference)` は、`a` から `b` を引く
- **空の形:** 何も塗らない形として計算する。空の形を足しても範囲は変わらず、空の形との重なりは空になる
- **結果の輪郭:** どれも閉じていて、塗る範囲の縁だけを通る。2 つの形の中を通っていた線は残らないので、結果に線を引くと、合わせた形の輪郭だけが出る。穴の輪郭は、外の輪郭と逆に回る。だから `NonZero` でも `EvenOdd` でも同じ範囲になり、結果の `FillRule` は `NonZero` にする。輪郭の順、始まりの点、回る向きは約束しない
- **接する形:** 同じ座標の辺で接する 2 つの形を合わせると、その辺は消えて 1 つの形になる。座標の丸めで離れた 2 つの辺の間には、すき間が残る
- **曲線:** 結果の曲線は、元の曲線か、その一部である。2 次曲線は 2 次、3 次曲線は 3 次のまま残る。まっすぐに続く直線は 1 本にまとめる

**変換（導いた）:** 輪郭の数と種類、`FillRule` は元のまま、点だけを動かす。円弧は曲線で持っているので、傾けても形は崩れない。拡大率 0 のようにつぶれる変換は、つぶれた形を返す。

**書き直せる形と例外（`BuildInto` の決まりから導いた）:**

- `Combine` と `Transform` の結果は変わらない形で、`Build` が作る形と同じ扱いになる
- `CombineInto` と `TransformInto` は、`BuildInto` と同じ決まりで `result` を書き直す。版の番号を増やし、変わらない形を渡すと `InvalidOperationException` を投げる。`result` の配列が育った後は確保 0 になる
- `result` には、元の形を渡してもよい。読み終えてから書くので、別の形へ書いた時と同じ結果になる
- 変換の行列に NaN か無限大があるか、動かした点が `float` の範囲を超えると、`ArgumentOutOfRangeException` を投げる。例外を投げた時、`result` の中身は変わらない

**計算のしかた（作り手の選択）:**

1. **曲線を短い直線に分ける。** 細かく分けるのは、ほかの線に近い所だけである。まず、曲線を左右か上下に折り返す所で切る。切った 1 つずつは、両端を角とする箱の中に収まる。箱の中にほかの線の箱が入らなければ、曲線と、両端を結ぶ直線は、ほかの全部の線から見て同じ側にあるので、それ以上は分けない。箱が重なる間は半分に分け、直線が曲線に十分近くなれば止める。近いとみなす離れは 0.01 画素までで、2 つの形を囲む箱の長い方の辺の $2^{-15}$ がそれより小さければ、そちらまでにする。2 の升 4 つ分より細かくはしない
2. **交わりを、整数の升の上で求める。** 箱の長い方の辺を $2^{25}$〜$2^{26}$ に分けた升に点を置き、交わる点も升に丸める。丸めた点の升を通る線は、その点を通るように折る（snap rounding。Hobby, "Practical segment intersection with finite precision output", 1999）。升は、左と下の縁だけを含むとみなす。4 つの縁を全部含めると、4 つの点の真ん中で交わる 2 本の線が、折った後も交わり続ける。どちら側にあるかの判断が 64 ビットの整数で正確に決まるので、辺が重なる形や、ほとんど同じ形でも、輪郭のつながりを取り違えない
3. **辺の両側が内側かを数える。** 左から右へ掃きながら、辺ごとに 2 つの形の回る数を数え、片側だけが内側の辺を残す
4. **残した辺をつないで輪郭にする。** 同じ点に戻った所で切り分けるので、1 つの輪郭が自分に触れることはない。同じ曲線から続く辺は、元の曲線の一部に戻す。まっすぐに続く辺は、始まりから終わりまでの線から升 2 つ以内に収まる間だけ、1 本にまとめる。曲線が交わる点は、短い直線の交わりから始めて、元の曲線の上で求め直す

曲線が混ざる輪郭のうち、平均の幅（面積を長さの半分で割った値）が 1 の離れより細く、面積も小さい物は、直線に分けたためにできた物とみなして捨てる。直線だけの輪郭は、1 の離れの代わりに、升 2 つの幅で同じように見る。面積の上限は、その幅と、2 つの形を囲む箱の長い方の辺の 1/128 との積である。平均の幅だけで決めると、ほとんどの所で細く、片方の端だけが広い長い輪郭も、広い所ごと消える。

計算に使う配列は、スレッドごとに 1 組を持って使い回す。変わらない形どうしなら、別々のスレッドで同時に計算してよい。

**パス — 任意の形での切り抜き（切り抜けることは決定。印の無い細部は、「角丸のクリップ（Q4）」から導いた物か、作り手の選択）:**

- **中の絵は、全体を 1 度だけ切る:** 中の命令を層に描き、層を親に重ねる時に、形の覆う割合を掛ける。命令ごとに掛けると、縁で重なる物の下の色がにじむ（この節の「角丸のクリップ（Q4）」と同じ）。試作の場面では、命令ごとに掛けた時の差が最大 64/255、層では最大 2.4/255 だった
  - 重ねる時は、パスの升をそのまま描き、色の代わりに層の同じ画素を読む（`PSPath` の中の分岐 1 つ）。シェーダは増やさない。升の無い所は層の中身も描かないので、形の外の画素の費用は無い
- **文字:** 層の中の文字は、今の決まりのとおりグレースケールになる
- **層を作れない時（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016085760)）:** 形の外接の矩形で切って描く。何も切らないと、中の絵が形の外へ大きくはみ出す
- **入れ子:** 外の切り抜きとは、両方の内側だけが残る。塗り方の種類は、切り抜きの形の `FillRule` に従う

**パス — 要素の切り抜き（どの要素も切り抜けることはオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014804193)。印の無い細部は、今の `ClipOut` と `Overflow` の決まりから導いた物か、作り手の選択。行 R5 の中の別の PR で入れる）:**

- **切る物:** ノード自身の影・背景と枠線・描く関数・文字と、その部分木である。Avalonia の `Visual.Clip` も自分を含めて切る。形に沿った影が要る時は、親の描く関数で `DrawShadow(path, …)` を描く
- **自分のフォーカスの輪は切らない（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014934154)）:** 輪（`InnerRing`）は、切り抜きの層を重ねた後に描く。キーボードで移った所が、どんな形でも全部見える。Avalonia は既定で輪も切る（`AdornerLayer.cs` 26〜27 行目）。以下は、この決定と今の決まりから導いた細部である
  - **重なりの順:** 影、背景、描く関数と文字、子、切り抜きの終わり、輪、の順になる。輪は今も子の後に描くので、子との前後は変わらない
  - **輪の形:** 今と同じく、border box の内側の、角の半径に沿った四角である。形の外に出た所は、後ろの物の上に描く。そこを押しても、後ろの物に当たる
  - **中の要素の輪:** 部分木の一部なので切れる。親のフォーカスを子に描く見た目（`GroupFocusVisible`）も、子の輪なので切れる。切り抜く要素のフォーカスは、その要素自身の `FocusVisible` に付ける
  - **祖先も切り抜く時:** 祖先から見れば、この輪は部分木の一部である。祖先の `Clip`、`ClipOut`、`Overflow` は、今のとおり輪も切る
  - **`ClipOut`（行 R11）は変えない（行 R11 の決定から導いた）:** そちらは、自分の輪も切る。抜いた所には、親が別の物（Avatar の印など）を置くので、輪を残すと印に線が重なる。`Clip` の外側には決まった物が無く、輪を切ると、移った所が見えにくくなるだけである。両方を付けたノードの輪は、`ClipOut` だけが切る
- **座標:** border box の左上からの論理座標で、ノードの変換と一緒に動く。layout は変えない
- **大きさに合わせる形（決まった形と並べて持つことはオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014933674)。`ClipToSize` の名前も[決定](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016350247)）:** `ClipToSize` の関数は、ノードの border box の大きさを受け取り、形を書く。描く段が、最初と、大きさが変わった時に呼ぶ。`PathBuilder` と形はフレームワークがノードごとに持ち、使い回す。Flutter 3.47.8 の `CustomClipper` と同じ考えである（`proxy_box.dart` 1547〜1557 行目）。Avalonia の `Clip` は決まった形だけで、大きさには追従しない
  - 関数が投げた例外は `ErrorReporting` へ送り、前の形のまま描く。前の形が無ければ、切り抜かずに描く
- **数:** 1 つのノードに 1 つで、`Clip` と `ClipToSize` の後の呼び出しが前の値を置き換える。同じ値での呼び出しは印を付けない。書き直せる形は、書き直した後に `Clip` をもう一度呼ぶ（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016662333)）。版の番号が違えば、描き直しの印（`ChangeKind.Clip`、Paint と HitTest）が付く。`ClipOut` とは一緒に使え、両方が効く
- **積む順:** 変換、`ClipOut`、不透明度、`Clip` の順である。輪は `Clip` の外、不透明度の内に描くので、薄い要素の輪は、今と同じく一緒に薄くなる。不透明度 0 のノードでも、当たりは切る
- **当たり:** 形の外を押すと、ノードにも部分木にも当たらず、後ろの物に当たる。ホイール、ホバー、カーソル、ドロップ先も同じである。Flutter（`proxy_box.dart` 2009〜2018 行目）と Avalonia（`CompositionTarget.cs` 146 行目）も、形の外の点を当てない
- **読み上げの矩形（オーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016646898)）:** ノードの矩形のままにし、形にも、形の外接の矩形にも縮めない。読み上げの木とフォーカスの順も変えない。`ClipOut` と同じである
- **ポップアップ（今の決まりから導いた）:** 切り抜いた要素が開いたメニューやツールチップは、切らない
- **層:** 切り抜く要素 1 つにつき、層を 1 つ使う。層の範囲は、形の外接の矩形、外側の切り抜き、中の絵の外接の矩形の共通部分で、空なら層を作らずに描かない
  - 同じノードの不透明度は、輪が見えていない時は、この層を重ねる時に一緒に掛け、2 枚目の層を作らない。輪が見えていて不透明度が 1 より小さい時だけ、層と輪をまとめる 2 枚目が要る
  - 層 1 つの費用は、R4c の測定（10 個の矩形のカード）で GPU が約 8 µs、CPU が約 0.3 µs だった（`docs/benchmarks/r4c-groups.md`）。形の縁の計算がこれに加わる。層のテクスチャの合計は、今の上限の 32 MB に入れる
  - 矩形と角丸の矩形で足りる所は、`Overflow` と角の半径を使う。そちらは層を作らない
- **入れ子:** パスの中のパスは、層も入れ子になり、両方の内側だけが残る。外側の角丸の切り抜きは、層を重ねる時に 1 度だけ掛ける（この節の「角丸のクリップ（Q4）」）
- **中でスクロールする子:** 形は要素の border box に付くので、子がスクロールしても動かない。切り抜いた要素自身がスクロールする箱でも同じである。層は毎フレーム描き直し、取っておかない。形の外に出たスクロールバーの部分は、見えず、押せない
- **使わない画面の費用:** ノードの大きさと、描く段の道を変えない。値は `ClipOut` と同じ参照（`NodeVisual`）の中にまとめ、`NodeVisual` を大きくしない
- **測ること:** `frames` で、使わない場面の CPU・GPU・描く命令の数が前と同じこと。切り抜いたカードが 1・10・100 個の時、2 重の時、中がスクロールする時の、CPU、GPU、層の数、断った層の数。内蔵 GPU と WARP でも測り、確保は 0 にする

**パス — 当たり判定（塗りと線の両方を調べることは決定。切り抜きの外が押せないことは、この節の「ヒット判定（Q8）」から導いた。ほかの細部も、描いた形のとおりに当てるので導いた）:**

- **`HitRegion(path)`:** 点が塗りの内側なら当たる。`FillRule` に従うので、穴には当たらない。縁の上の点も、4 辺とも当たる。今の矩形と角丸のヒット領域（`DisplayList.Hits.cs` の `Holds`）が、縁からの距離 0 を中とすることから導いた。Flutter と Avalonia が使う Skia も、縁の上の点を中とする（Skia 8df24be6 の `SkPathPriv.cpp` の `Contains`）
- **`HitRegion(path, stroke)`:** 点が線の内側なら当たる。太さ・端・つなぎ目・破線の全部に従い、破線の隙間には当たらない（Avalonia の `StrokeContains` は `Pen` で太らせた形で調べる、`GeometryImpl.cs` 47〜55 行目）。細い線を押しやすくしたい時は、太い実線の `Stroke` を渡す
- **`FillContains`・`StrokeContains`:** 同じ計算を、アプリから直接呼べる
- **変換:** 点を、押した時の変換の逆で形の座標に戻して調べる。平面を潰す変換の中では当たらない
- **切り抜きと当たり判定:** 切り抜きの中に書いたヒット領域は、点が切り抜きの形の内側にもある時だけ当たる。見えない所は押せず、後ろの物に当たる。穴の中も同じである。入れ子なら、全部の内側でなければならない
  - 角丸の切り抜きと同じ考えである（この節の「ヒット判定（Q8）」）
  - 層を作れずに矩形で切って描いた時も、当たりは元の形で決める。絵の都合で、押せる所が変わらないようにする
  - ポインタを捕まえている間の動きは、今のとおり、切り抜きに関係なく届く
  - 読み上げの矩形とフォーカスの順は、切り抜きで変えない
- **費用:** 判定は、まず外接の矩形で調べ、入った時だけ形を調べる。確保はしない

**パス — 波線（波線を行 R5 で足すことは §4.8 のとおり。周期を太さに合わせることはオーナーが決定、[記録](https://github.com/YUKIKEDA/XylemUI/pull/1849#issuecomment-8016646448)。IME の下線は、§4.7 の「IME が示すとおりに描く」から導いた）:**

- `DecorationStyle.Wavy` を足す。形は Flutter と同じ 2 次の曲線で、1 周期は太さの 4 倍である（SkParagraph の `Decorations.cpp` 215〜242 行目）
- 波は、装飾の始まりから数える。字形を避けて切れた下線も、1 つの波の続きになる（§4.8 の破線と同じ考えで導いた）。避ける帯の高さは、波の上下を含む、太さの 2 倍である
- 形は太さ・位相・長さごとに覚え、位置だけが変わる波線は作り直さない（作り手の選択）。覚えておくのは、前のフレームで描いた形の全部で、数に上限を置かない。覚える場所は、窓とポップアップの描画の一覧（`DisplayList`）ごとに分け、その一覧を作るたびに 1 フレームと数える。ポップアップの一覧だけを作る間も、窓の一覧は前のまま描かれるので、窓の形を捨てたり書き換えたりしないためである（破線の線・楕円・円弧も同じ）。部分の絵（§13.1 の「タブの一覧」）は、どれも同じ一覧に描くので、窓の 1 フレームの間に描いた絵の全部で 1 フレームと数える。残る形は、今のフレームと、その前の 2 フレームで描いた分までである。描かないフレームが 2 つ続けば、次のフレームの始めにすべて手放す。形から作った升は、ほかのパスと同じく合わせて 32 MiB までを残し、超えたら長く描いていない物から捨てる。上限を 256 個にすると、それより多く描く画面で、毎フレーム全部を作り直した（PR #1892 のレビュー）
- IME が波線を示す下線も、実線ではなく `Wavy` で描く

**パス — 描き方（縁の滑らかさと、32 点を調べることはオーナーが決定。升の大きさなどの細部は作り手の選択）:**

線を升（セル）に分けて GPU に渡し、画素ごとの覆う割合をシェーダで計算する。自分と重なる所は、1 画素に 32 点を調べる（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8082076851)）。1 パスで描き、中間のテクスチャは要らない。

- **CPU の仕事:** 曲線を短い直線に分け、線は太らせた形の輪郭にする。次に、形の座標で 16 × 16 の升ごとに、かかる線の一覧と、左上の角の巻き数を作る。升は周りの余白の線も持つので、画素より細かい移動と、決めた範囲の拡大では作り直さない。点が変わった時だけ作り直す
- **描く時の曲線の細かさ:** 直線と曲線の離れは、画面の 1/256 画素までにする。長さと当たりの 0.01 画素では、画面の倍率 1 でも、縁の色が最大 2.5/255 ずれ、下の「最大 2/255」に収まらない。倍率 2 では、その倍ずれる。升は、作った時の 2 倍の拡大まで使い回すので、その時も 2/255 に収まる細かさにした
- **GPU の仕事:** 升ごとに四角を 1 つ描く。画素は、自分の升の線だけを読む
  - **重ならない画素:** 線が切り取る面積を足す。直線の形なら正しい面積になる
  - **重なる画素:** 画素の中で巻き数が 0 と 1（逆向きなら 0 と −1）の外に出る時、面積の和は正しくない。32 点を調べ、内側の点の割合を使う。その後、下の「直し」をかける
- **縦と横で倍率の違う変換（作り手の選択）:** 縁の幅は、縦と横のそれぞれで画面の 1 画素にする。Skia は、形を先に画面の座標へ変換してから縁を滑らかにするので（`SkDraw.cpp` 1053 行目の後に `SkScan::AntiFillPath`）、それに合わせる。平均の倍率で決めると、0.8 倍と 1.1 倍でも、画素の色が 20/255 ずれた。倍率の比が 4 倍までは正しく、それより大きく押しつぶした形では、縮んだ側の縁が 1 画素より細くなる。升の余白と、1 つの升に入る線の数に上限を置くためである
- **32 点の置き方（作り手の選択）:** 画素を 32 行 × 32 列に分け、どの行にも列にも 1 点ずつ置く。列の順は、まっすぐな縁 1 本と、平行な 2 本の縁に挟まれた帯（幅は問わない）の、角度と位置を変えた最大の差が小さくなる物を探して決めた（`QuadShaders.hlsl` の `PathColumns`）。直しの前の最大の差は、ビットを逆にした順の並びの 31.9/255 と 63.8/255 から、18.8/255 と 35.4/255 になった
- **直し（作り手の選択）:** 32 点の巻き数の平均と、線の面積から出る巻き数の平均（こちらは正しい）との差は、点の置き方だけから来るずれである。画素の中の点について、巻き数と「内側かどうか」の関係を直線で近似し、その傾きだけ、割合をずれと逆に動かす。点の巻き数がすべて同じ画素は、直さない。画素あたりの仕事は、点を調べる画素で、足し算と掛け算が数十増える。調べる点の数は変わらない
- **`EvenOdd`:** 点の巻き数の偶奇で数える。面積の和をそのまま使えるのは、巻き数が 0 と 1（または 0 と −1）に収まる画素だけで、ほかは点で数える（作り手の選択）。試作は `NonZero` だけを測った
- **変わらないフレーム:** 確保も形の計算も 0 にする
- **毎フレーム変わる形:** 上の「書き直せる形」で描く。描く側の升の配列も使い回し、育った後は確保 0 にする
- **パスを使わない画面:** 費用を変えない。シェーダは別の変種にする
- **覚えておく結果:** 上限は 32 MiB で、超えたら最も長く使っていない升から、上限の 4 分の 3 になるまで捨てる。今描いている升は、超えても捨てない。升は形が持ち、すべての窓で共有する
- **パスとして描く破線の線・楕円・円弧:** 形は、大きさと角度ごとに、中心を原点にして覚える。前のフレームで描いた形は、位置が変わっても作り直さない。描かなかった形は次のフレームの始めに外し、配列を次の新しい形に使い回す（波線も同じ仕組み）

**縁の滑らかさ:**

| 縁 | 本当の面積との差（/255） |
| --- | --- |
| 今の直線（太さ 1.5 以上、0〜45 度の計算） | 95 % 点 9.7、最大 10.9 |
| 重ならない形（アイコン、曲線の形） | 95 % 点 0.5 ほど、最大 2 以下 |
| 重なる折れ線、1,000 点（試作の場面で見えた値） | 95 % 点 6.7、最大 18 |
| 重なる折れ線、1 万点（試作の場面で見えた値） | 95 % 点 8.9、最大 18 |

重なる所の差 18/255 は、今の直線の 11/255 を超える。「縁は今の線や円と同じ」という決定からの違いで、32 点の答えと一緒に受け入れた。

**訂正（2026-12-26）:** 18/255 は試作の場面で見えた最大で、上限ではない。95 % 点の 8.9/255 も、その場面の値である。点の置き方を替え、直しを入れた後も、重なる縁の多い形では 18/255 を超える。

7 つの形を、同じ大きさで描いた差（縁の画素の平均 / 最大、/255）:

| 形 | XylemUI（32 点、置き方と直しの後） | 48 点 | 64 点 | Direct2D（GPU） | Skia（CPU） |
| --- | --- | --- | --- | --- | --- |
| 行って戻る細い線 | 0.31 / 6.8 | 0.63 / 8.7 | 0.43 / 6.7 | 10.58 / 42.9 | 6.61 / 55.9 |
| 細い輪（`EvenOdd`） | 1.92 / 26.8 | 1.67 / 21.2 | 1.35 / 16.2 | 9.78 / 50.2 | 7.30 / 39.0 |
| 円弧 | 0.27 / 9.8 | 0.32 / 8.2 | 0.30 / 7.9 | 8.86 / 39.6 | 5.92 / 31.4 |
| 交わる線 | 1.07 / 18.9 | 0.89 / 13.8 | 0.76 / 14.1 | 9.00 / 56.0 | 6.21 / 50.8 |
| 星形（`EvenOdd`） | 0.46 / 24.3 | 0.42 / 19.1 | 0.38 / 16.4 | 9.10 / 46.3 | 7.51 / 117.3 |
| 星形（`NonZero`） | 0.28 / 12.0 | 0.28 / 9.9 | 0.27 / 7.4 | 9.11 / 50.1 | 7.31 / 65.6 |
| アイコン（重ならない） | 0.25 / 0.5 | 0.25 / 0.5 | 0.25 / 0.5 | 8.83 / 42.6 | 6.06 / 32.3 |

- XylemUI の 32 点の列は、WARP で描いた絵の値である。48 点と 64 点の列は計算した値である。Direct2D は Windows 11 の物、Skia は 3.119.4 の CPU の描画である
- **32 点のままにする（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8082076851)）:** 初めの答えは「最大 18/255」を示して選んだものだったので、32 点（最大 26.8/255、1 万点の線で GPU 2.85 ms）と 64 点（約 16.4/255、4.72 ms）を示して、もう一度尋ねた。答えは「32 点と、置き方の直し」だった

**時間（試作 e96be884f、1920 × 1200、この PC の GPU、中央値）:** 毎フレーム形が変わる時と変わらない時の、重さの目安である。チャートの速さの約束ではない（チャートは XylemUI で作らない）。

| 場面 | CPU | GPU |
| --- | --- | --- |
| 折れ線 1,000 点（毎フレーム変わる） | 0.25 ms | 2.5 ms |
| 折れ線 1 万点（同） | 2.3 ms | 3.9 ms |
| 折れ線と面 1 万点（同） | 3.0 ms | 6.6 ms |
| 箱 500 個と、つなぐ曲線（同） | 1.9 ms | 6.9 ms |
| アイコン 200 個（変わらない） | 0.003 ms | 0.27 ms |

描く側の確保は、どれも 0 だった。GPU の時間は、重ならない縁の画素でも 32 点を計算した値である。

**実装の条件:**

1. **32 点は、重なる画素だけで計算する。** 試作は、縁のある画素のすべてで計算し、重ならなければ捨てている。見分け方（作り手の選択）: 面積を足す時に、画素を 32 行に分け、同じ行で 2 本の縁が画素の中を通るかを印で数える。四隅の巻き数も数える。2 本が通る行があるか、四隅の巻き数が 0 と 1（または 0 と −1）に収まらない画素だけが、32 点を調べる
2. **内蔵 GPU で測る。** 上の値は 1 台の PC のもので、弱い GPU では測っていない。上の表と同じ場面を測って書く。箱 500 個と、つなぐ曲線が 1 フレーム（16.7 ms）に収まらなければ、数字を示してオーナーに聞く
3. **GPU の無い環境の時間も書く。** ソフトウェアの描画（WARP）では、1 万点の折れ線が 59 ms、折れ線と面が 85 ms かかった

**パス — 小さい形を塗って使い回す（使い回すことは[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8095766878)。仕組みと数は作り手の選択）:**

内蔵 GPU（Core i7-1065G7 の Iris Plus）では、約 22 px の形 200 個を描き直すたびに 13.5〜16.1 ms かかり、起動して最初の形を描く時に 0.2〜0.55 秒止まった。変わらない小さい形は、覆う割合を 1 度だけ CPU で塗り、その絵（マスク）を文字と同じように写す。大きい線と動いている形は、上の升とシェーダで描く。

- **塗り方:** シェーダと同じ式を CPU で計算する。重ならない画素は線が切り取る面積を足し、重なる画素だけ 32 点を調べて直しをかける。同じ式なので、升で描く形と切り替わっても縁が変わって見えない
- **置き場所:** 文字のグレーのアトラスを共有する。GPUI も、SVG のアイコンと文字を同じ 1 色の絵の置き場に入れる（`crates/gpui/src/platform.rs` 1705〜1721 行目）。上限と、使っていない物を捨てる順は、文字と同じになる
- **大きさの上限:** アトラスの 1 区画に入る、幅と高さが 254 画素までの形。超える形は升で描く
- **覚える鍵:** 形とその版、塗りの規則か線の太さと形、拡大と回転の 2 × 2 の行列、画素より細かい位置（1/256 画素の単位）。どれかが違えば別の絵になる
- **色:** 絵は覆う割合だけを持つ。色とグラデーションは描く時に掛けるので、色が変わっても塗り直さない。文字の明るさの補正は掛けない
- **拡大と回転:** 絵は画面の画素で塗り、画素に合わせて置く。絵を伸ばしたり回したりはしないので、ぼけない
- **変わらない形の見分け方:** 初めて描く形は塗る。前のフレームでも描き、版か行列か細かい位置が変わった形は、動いているとみて升で描く。前のフレームと同じになったら塗る。切り替えのために新しいフレームは頼まない
- **1 フレームに塗る量（数は作り手の選択）:** 32,768 画素まで。約 22 px のアイコンなら 56 個ほどになる。残りはそのフレームでは升で描き、次に描くフレームで塗る
  - 内蔵 GPU の PC（Core i7-1065G7）で 3 回測った値から決めた。アイコン 200 個（116,200 画素）の輪郭と塗りは、中央値で 4.6 ms、4.6 ms、8.0 ms だった
  - 上限の量にかかる時間は、測った値ではなく、画素の数の割合で計算した。速い 2 回なら約 1.3 ms（95 % 点の値からは約 2.1 ms）、遅い 1 回なら約 2.3 ms になる
  - 3 回目が遅い理由は確かめていない。塗りだけでなく、輪郭と升の仕事も 1.6〜2 倍になり、中央値が前の 2 回の 95 % 点に近い。プロセッサの速さが下がったと推定している
  - 32 点を調べる画素は、1 画素で約 0.4 µs かかる（1,000 点の線、487,227 画素のうち 26,729 画素で 12.6 ms）。ほかの画素の約 10 倍なので、10 画素と数える。形の線も、1 本を 1 画素と数える。1 つの形が上限を超えたら、塗るのをやめて升で描き、その形は変わるまで塗り直さない
- **忘れる時:** 1,024 回の描画で使われなかった絵は、形への参照ごと忘れる（作り手の選択）。アプリが手放した形が残り続けないようにするためである
- **変わらないフレーム:** 塗りも確保も 0 にする

**パス — 最初の 1 回で止まらないようにする（待つ間の描き方は[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8110967638)。ほかは作り手の選択）:**

止まるのは、ドライバーがパスのシェーダを組み立てるためである。

- **パスを描かないアプリ:** 何も用意しない。起動の時間もメモリも増やさない
- **最初のパスを描く時:** 描くデバイスで、シェーダを作る呼び出しだけをする。内蔵 GPU では 0.9〜2.7 ms で戻り、組み立てはドライバーが進める。1 秒が過ぎるまでは、波線、切り抜き、影も、CPU で塗った絵で描く
  - **大きい形は軽く塗る（[決定](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8110967638)）:** 254 画素を超える形は、線が切り取る面積だけで塗り、32 点を調べない。1,000 点の線は、32 点を調べると内蔵 GPU の PC で 12.3〜12.8 ms（95 % 点で 18.0 ms まで）かかるためである。自分と重なる縁の色が、その間だけ正しい絵と違う
    - 同じ PC で 3 回測ると、塗りの中央値は、1,000 点の線が 3.3〜3.4 ms、10,000 点の線が 14.2〜14.4 ms、10,000 点の面が 21.3〜22.0 ms だった。10,000 点では、升の準備（4.4〜5.8 ms）を足すと 1 フレーム（16.7 ms）を超える
    - 1,000 点の線では、色の付いた画素の 12 % が 32/255 を超えて違った。最大は 127/255、平均は 9.1/255 である。線が自分と重なる所の縁が、少し濃く見える。自分と重ならないアイコンは 1 画素も違わなかった
  - **塗った絵の置き場（作り手の選択）:** 1 区画に入る形（254 画素まで）は、待つ間もアトラスに入れて使い回す。入らない形は、窓ごとに 1 枚だけ持つ 1 色のテクスチャに塗り、すぐに写す。次の形は同じテクスチャに上書きする。形ごとの絵は取っておかないので、窓を描くフレームのたびに塗り直す。何も変わらず、窓を描かないフレームでは塗らない
    - 塗るのは、形の箱のうち、描く先（窓か層）に入る部分だけである。だからテクスチャは窓より大きくならない。大きな図をスクロールで見せても、見えている分しか塗らない
    - **メモリ:** 1 画素に、CPU の側で 5 バイト（結果の 1 と、面積の合計の 4）、GPU の側で 1 バイト使う。窓いっぱいの形なら、1,000 × 700 の窓で約 4.2 MB、3,840 × 2,160 の窓で約 50 MB になる（計算した値。形の数では増えない）。文字のアトラスの上限には数えない
    - **放す時:** シェーダの用意ができた後に窓が描く、最初のフレームで全部放す。そのフレームは下の「用意ができた後」で頼むので、止まっている窓も約 1 秒で戻る。用意ができた後は、大きい形を CPU で塗らない
  - **待つ時間は 1 秒（作り手の選択）:** 同じ PC で 5 回ずつ、待った後の最初のパスのフレームを測った。描き続ける窓では、待たないと 108〜114 ms、100 ms で 24〜62 ms、200 ms からは 1.4 ms 以下だった。止まっている窓では、200 ms で 1.3〜33 ms、500 ms で 0.8〜6.7 ms だった。1 秒は 500 ms の 2 倍で、ほかの遅いドライバーのための余裕である。止まっている窓の 1 秒は測っていない
    - 大きい形が描き続ける窓で、シェーダへ替わるフレームも 5 回ずつ測った。どの回も、そのフレームの CPU の時間は、替わる前の待っているフレームの 95 % 点より短かった。プロセスを 1 つのコアに高い優先度で固定すると、ドライバーの組み立てが進まず、1 秒の後でも 35〜136 ms 止まる
  - **用意ができたかをデバイスに聞かない:** 1 画素の試し描きをして問い合わせる形は、試し描きの呼び出しが 125〜131 ms 止まったので、使えない
- **待っている間:** 1 フレームに塗る量の上限は掛けない。升で描く道がまだ無いためである
- **デバイスが失われた時:** 作る呼び出しの失敗は、ほかの失敗と同じにデバイスを作り直す道へ渡す。待つ時間は、新しいデバイスで数え直す
- **用意ができた後:** 次に描くフレームから、上の見分け方で升と絵を使い分ける。アトラスに入らない形を塗った窓は、用意ができた所でもう 1 フレーム描き、軽く塗った絵を正しい縁に替えて、塗るのに使ったメモリを放す。止まっている窓に、濃い縁とメモリが残り続けないようにするためである。それまでの間は、フレームごとに用意ができたかだけを見る（何も描かず、確保も 0）

**パス — 上の 2 つの数字の測り方:** どれも Core i7-1065G7（Iris Plus、ドライバー 27.20.100.9268、60 Hz）の PC で、`benchmarks/XylemUI.E2E` を `dotnet publish -c Release -r win-x64` で発行した NativeAOT の exe を使った。試作のコードは main に入れず、枝 `spike/1736-painted-paths` と `spike/1736-late-path` に残す。

| 数字 | コミット | 実行（`XylemUI.E2E.exe` の引数） | 回数 |
| --- | --- | --- | --- |
| 形 200 個の描き直し 13.5〜16.1 ms、最初の停止 0.2〜0.55 秒 | dd812a004 | `paths icons`。停止は `none`・`icons`・`icons-moving`・`line-1000`・`line-10000`・`area-10000`・`links` の全部の幅 | 3 |
| 200 個を塗る 4.6・4.6・8.0 ms、1,000 点の線を正確に塗る 12.3〜12.8 ms | 3e80c089d | `path-mask icons 120`、`path-mask line-1000 60` | 3 |
| 軽く塗る時間と升の準備 | d9238bbe3 | `path-mask line-1000-plain 60`、`line-10000-plain`、`area-10000-plain`、`icons-plain` | 3 |
| 軽い絵と正確な絵の違い | d9238bbe3 | 環境変数 `XYLEMUI_MASK_DUMP` に書き出すファイルを入れて、`path-mask line-1000 60` と `path-mask line-1000-plain 60` を走らせ、2 つの絵を画素ごとに比べる | 1 |
| 待った後の最初のパス、試し描きの停止、シェーダを作る呼び出し | a8868e104 | `path-warm late busy <ms>`、`path-warm late idle <ms>`、`path-warm late query 0` | 5 |

**パス — 大きい文字（行 T3）のために持つ口（作り手の選択）:**

どちらも internal で、`DrawingContext` には出さない。

- **縁を滑らかにしない塗り:** 画素の中心が形の内側なら塗り、外なら塗らない。Windows の設定で文字の縁の滑らかさを切った時に使う
- **グラデーションの箱を別に渡す塗り:** 文字のグラデーションの箱は、字の形の箱でなく、`DrawText` に渡した箱である。塗りの命令は、形の外接の箱の代わりに、渡した箱を使える

**パス — この行に入れないこと:**

- 影の広がり、パスの一部の取り出し
- 点の列をそのまま描く命令と、点を減らす関数。使う相手だったチャートは、オーナーが別のライブラリで作る（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8014468236)）

**パス — 確かめ方:** 決めた文ごとに、次のテストを書く。

| 決めた文 | テスト | 層 |
| --- | --- | --- |
| 作った後は変わらない | `Build` の後に組み立て役を変えても、前の形の長さと当たりが同じ | Core |
| 書き直せる形 | `BuildInto` の後の長さ・当たり・外接の矩形・絵が新しい形のもの。変わらない形に書くと例外で、中身が変わらない | Core・WARP |
| 形どうしの計算（行 R15） | 4 つの計算と 2 つの塗り方で、乱数で作った多角形・円・曲線・接する矩形・同じ形・少しずらした形を計算し、画素ごとの塗る割合が、元の 2 つの形から別の方法で求めた値と合う。輪郭が全部閉じている | Core |
| 計算の結果の輪郭（行 R15） | 辺で接する 2 つの矩形を合わせると 4 つの直線になる。2 つの円を合わせた結果の命令が曲線だけで、長さが、残る円弧の長さの和と合う | Core |
| 形の変換（行 R15） | 平行移動・回転・拡大・つぶれる変換で、点・長さ・当たりが、動かした値と合う。`FillRule` が元のまま | Core |
| 結果の書き直し（行 R15） | `CombineInto` と `TransformInto` が、`Combine` と `Transform` と同じ中身を書く。`result` が元の形でも同じ。変わらない形、数でない行列、範囲を超える点では例外で、中身が変わらない。配列が育った後の確保が 0 | Core |
| 描いた後の書き直し | 描く、書き直す、もう一度描く、で 2 つの違う絵が出る。フレームの後に書き直しても、次のフレームまで当たりが絵と同じ | Core・WARP |
| 閉じない輪郭も塗りは閉じる、線は閉じない | 開いた三角形で、塗りの当たりは閉じた時と同じ、線の当たりは最後の辺だけ外れる | Core |
| 円弧の半径が 0・足りない | 直線と、広げた円弧の、途中の点を比べる | Core |
| 中心と角度の円弧 | 扇形・負の角度・360 度以上・2 つの半径で、途中の点と長さを正しい値と比べる。同じ円弧を `ArcTo` で書いた形と、`DrawArc` の絵とも比べる | Core・WARP |
| `ArcAround` のつなぎ | 書きかけの輪郭では線でつながり、最初と `Close` の後では新しい輪郭になる | Core |
| 例外 | `MoveTo` の前の線、NaN と無限大、負の半径で投げ、組み立て役の中身が変わらない。`TryParse` は投げずに `false` を返す | Core |
| SVG の文字列 | 命令の 10 種類 × 大文字小文字、続けて書いた数、文化を変えた時、間違いの位置、空の文字列 | Core |
| NonZero と EvenOdd | 星形の中心の当たりと画素、逆向きの穴 | Core・WARP |
| 縁の滑らかさ | 正しい覆う割合を CPU で出し、直線・曲線・自分と重なる形・1/50 の傾き・1 画素より細い線を画素で比べる。許す差は、重ならない所が最大 2/255、重なる所は 95 % 点で 9.7/255、最大 18/255。18/255 を超える細い輪の `EvenOdd` だけは、最大 27/255（32 点を選んだ時に示した最大の差 26.8/255 から。[決定](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8082076851)）、95 % 点で 10/255（測った値は 9.88/255。[決定](https://github.com/YUKIKEDA/XylemUI/issues/1736#issuecomment-8296630491)） | WARP |
| とがりの上限 | 上限をまたぐ 2 つの角、180 度の角、上限 1 未満の例外 | Core・WARP |
| 破線の並び | 奇数個、`Offset`、輪郭ごとの数え直し、角をまたぐ 1 本、全部 0 の例外 | Core・WARP |
| 半径の違う楕円の破線 | 例外を投げず、描いた長さの和が合う | WARP |
| 半透明の線が濃くならない | 自分と重なる線の画素が、重ならない所と同じ色 | WARP |
| 影は内側に描かない、ずらしとぼかし | 半透明の塗りの下と、塗りの無い形の内側で、画素が影の無い時のまま。ぼかしは、CPU で畳み込んだ値との差が 3/255 まで（標準偏差が 1 画素の時は 5/255、それより小さい時は 12/255）。回した変換、伸ばした変換、切り抜きと不透明度の中でも比べる | WARP |
| 影: 層 | 窓に届かない影は層を作らない。層を作れない時は影だけが消える。動かしても確保は 0 | WARP |
| 長さと位置 | 直線・円・2 つの輪郭・両端・範囲の外・角の向き | Core |
| 切り抜きは全体を 1 度だけ | 重なる 2 つの箱の縁の画素が、層で切った値と同じ | WARP |
| 層を作れない時 | 上限 0 のプールで、外接の矩形の外に何も描かれない。当たりは元の形のまま | WARP・Core |
| 切り抜きと当たり | 内側・外側・穴・入れ子・回した変換で、後ろのノードに当たる。捕まえている間は届く | Core |
| 要素の切り抜き: 切る物 | 背景・枠線・影・描く関数・文字・子・中の要素の輪のそれぞれで、形の外の画素が後ろの色のまま。開いたポップアップは切られない | WARP |
| 要素の切り抜き: 自分の輪 | 星形に切ったボタンの輪が、形の外でも全部見える。Fluent のライト・ダーク・ハイコントラストの見本の絵（golden） | WARP |
| 要素の切り抜き: 輪と重なり | 輪は子の上に出る。祖先の `Clip`・`ClipOut`・`Overflow` と、自分の `ClipOut` では切れる。形の外の輪を押すと、後ろのノードに届く | Core・WARP |
| 要素の切り抜き: 当たり | 形の外の押す・ホイール・ホバーが後ろのノードへ届く。不透明度 0、`ClipOut` と一緒、回した変換でも | Core |
| 要素の切り抜き: 大きさ | `ClipToSize` が、最初と大きさが変わった時だけ呼ばれる。例外の後に前の形が残る | Core |
| 要素の切り抜き: 書き直せる形 | 書き直して `Clip` を呼ぶと描き直す。同じ版では印が付かない | Core |
| 要素の切り抜き: 層 | 不透明度と一緒で層は 1 つ（輪が見える時は 2 つ）、2 重で 2 つ、窓の外では 0。2 重の縁の画素が CPU の値と合う | Core・WARP |
| 要素の切り抜き: スクロール | 子がスクロールしても、形の縁の画素が動かない | WARP |
| 要素の切り抜き: 読み上げ | 節の矩形と順が、切り抜く前と同じ | Core |
| 線の当たり | 端・つなぎ目・破線の隙間・太い `Stroke` | Core |
| 潰す変換 | 当たらない | Core |
| 波線 | 周期と高さ、IME の波線 | Text・WARP |
| 確保 0 | 変わらない形、点の数が同じまま毎フレーム書き直す 1,000 点の波、切り抜き、当たり判定、長さと位置。それぞれ最初の数フレームの後に 0 バイト | Core・WARP |
| 縁を滑らかにしない塗り | 斜めの縁の画素が、0 か 255 だけになる | WARP |
| 別に渡すグラデーションの箱 | 箱の半分の形を塗り、色が箱の割合で決まる | WARP |
| `EvenOdd` の重なる縁 | 2 重の輪郭と星形の縁を、CPU の正しい値と比べる | WARP |
| パスの無い画面 | 描く命令の数とシェーダが今と同じ | WARP |

**層・クリップ・変換・`DrawingContext` の API（R4c の Grill でオーナーが決定、Issue #259）:** Flutter（Impeller・DisplayList）・Avalonia と Skia・GPUI を読んで決めた（Issue #259 に行番号）。

- **分け方（Q1）:** 次の順に 3 つの Issue で入れる。Q4 で上限を超えたクリップの受け皿が層なので層を先にし、全部を記録する `DrawingContext` を最後にする
  - **R4c:** 層、グループの不透明度、その中の文字のグレースケール
  - **R4d:** 角丸のクリップ（文字にも掛ける）と `Transform`
  - **R4e:** `DrawingContext` と角丸のヒット領域（§7 の `HitTestList` を作る）

```csharp
// DisplayList に足す。Pop は最後に積んだものを戻す。座標と半径は論理座標。
public void PushOpacity(float alpha);                                                       // 0〜1（R4c）
public void PushClip(float x, float y, float width, float height, in CornerRadii radii);    // R4d
public void PushTransform(in Matrix3x2 transform);                                          // System.Numerics、R4d
public void Pop();

// 利用者が描く関数に渡す値型（R4e）。DisplayList と描くノードを持つ。描く命令（FillRect、DrawText など）は
// DisplayList と同じ名前と引数で、ヒット領域も書く。
public readonly ref struct DrawingContext
{
    public DrawingScope PushOpacity(float alpha);
    public DrawingScope PushClip(float x, float y, float width, float height, in CornerRadii radii);
    public DrawingScope PushTransform(in Matrix3x2 transform);
    public void HitRegion(float x, float y, float width, float height, in CornerRadii radii);   // 描くノードの当たり（論理座標）
}

// using で終える。Dispose が Pop を呼ぶ。確保は無い（Avalonia の PushedState と同じ形）。
// Dispose は、そのスコープを返した Push が一番内側の開いたスコープの時だけ Pop する。表示リストは Push に通し番号を付け、
// スコープはその番号を持つ（深さだけで比べると、閉じた後に同じ深さへ Push した別のスコープを、古いスコープの 2 回目の
// Dispose が黙って閉じる）。2 回目の Dispose や、順を違えた Dispose は InvalidOperationException を投げ、描く関数の例外として
// 扱う。描く関数の外のスコープ（親のグループやクリップ）は閉じない（Avalonia の PushedState も、数が合わなければ投げる。
// Issue #1172）。Push ごとに増えるのは int の書き込み 1 つで、確保は無い。
public readonly ref struct DrawingScope : IDisposable { public void Dispose(); }
```

- **積む API（Q2）:** 押すと戻すを、平らな命令の並びに並べて書く（Avalonia の命令の並びと同じ形）
  - 不透明度 1 と単位行列は記録しない。何も描かなかったスコープは捨てる（Avalonia の `RenderDataDrawingContext.cs` 77〜87 行目と同じ）
  - 積んでいない `Pop` は `InvalidOperationException` を投げる。積んだまま読もうとすると不変条件に反する。`Reset` は積んだものを忘れる
  - `PushOpacity` の `alpha` が NaN・負・1 より大きいときは、`ArgumentOutOfRangeException` を投げる（`Stroke` の太さと同じ扱い。PR #260 のレビュー）。クリップの幅と高さ、半径も同じで、変換の行列の要素が数でなければ同じく投げる
  - 変換・クリップ・不透明度は、押した後に書いた命令にだけ効く
- **グループの不透明度（Q3）:** 子が重ならないときは、アルファを子の色に掛けて層を作らない（D10 の Q5）
  - 重なりの検査は Flutter と同じ形にする。子の外接矩形（変換とクリップを掛けた後の物理座標）を、それまでの子の外接矩形の和集合と比べ、交われば層にする（`dl_accumulation_rect.cc` 31〜50 行目）。子 1 つに 1 回なので打ち切りの上限は要らない。和集合で比べるので、重ならない子を重なると見ることはあるが、その逆は無い
  - 入れ子のグループは、外のグループから見て 1 つの子である。文字の命令が入ったグループは層にする。グリフどうしが重なるかを調べられないためである（Flutter の `dl_builder.cc` 1849〜1855 行目）
  - 文字を含むグループの外側のグループも、すべて層にする（R4c の実装で決めた）。初めて出るグリフの箱は `ResolveGlyphs` まで分からないので、`Pop` の時点では、外側のグループが文字とほかの子の重なりを判定できないためである。層の外接矩形には、`ResolveGlyphs` が置いたグリフの四角形を足す
  - 和集合で比べるので、2 行以上に並べた子は、2 行目の 2 つ目の子が和集合と交わり、重ならなくても層になる（R4c の `frames --groups` の場面で 2 行のカードがどれも層になった）。見た目は変わらず、層の費用だけがかかる
  - GPUI と Avalonia の既定は重なりを調べないので、子が重なる所の色が正しくない
- **層（Q7）:** 層は、外接矩形の大きさの premultiplied の RGBA8 のテクスチャに描き、`Pop` の所で、アルファを掛けて親に重ねる。表示リストの順は保つ
  - 層の外接矩形は、そのときの累積のクリップと描き先の範囲との共通部分に切ってから、整数の画素に外側へ丸める（Flutter も層の範囲をクリップとの共通部分に切ってから確保する）。共通部分が空なら、子を描かない。子の位置で決まる外接矩形は、スクロールする内容や遠くへ動かした変換で描き先の外へ大きく出ることがあり、そのまま確保すると D3D11 のテクスチャの辺の上限（16,384 画素）を超えるか、1 枚で 1 GB を超えるためである（PR #260 のレビュー）
  - テクスチャはプールで使い回す（D10 の試作で、使い回すと層 1 つの GPU は約 2.2 µs）。プールには上限と、上限で断った数の数えを持たせる（`.cursor/rules/perf.mdc`）。上限は、プールが持つテクスチャの合計のバイト数である。1 枚の大きさは、上の切り方で描き先の大きさを超えない。上限のために層を作れないとき、またはデバイスにテクスチャのメモリが無いとき（`E_OUTOFMEMORY`。上限の内でも起こりうる）は、子を層なしで描き、アルファを子に配る（子が重なる所の色は正しくない。GPUI と Avalonia の既定と同じ見え方になる）。断った数は数え、層の中の文字はそれでもグレースケールで描く。デバイスを失ったとき（`GpuDeviceLostException`）とほかの失敗は、例外のまま上へ渡す
  - **プールの決めごと（R4c の実装、`docs/benchmarks/r4c-groups.md`）:**
    - 層の幅と高さは 64 画素の倍数に切り上げ、層は入る中で最も小さい空いたテクスチャを使う。大きさが数画素変わる層も、同じテクスチャのまま描ける。D10 の試作では、層のテクスチャを毎フレーム作ると CPU が層 1 つで 5〜6 µs 増えた
    - 上限は 32 MB（2,560 × 1,440 のウィンドウの層 2 枚分）。場所を空けるために捨てるのは、前のフレームでも使わなかったテクスチャだけにする。このフレームでまだ頼まれていないテクスチャを捨てると、次の層がそれを作り直す。R4c の最初の版は、画面の幅いっぱいの層が上限を超えたとき、毎フレーム作り直して GPU の p95 が 1.5 ms になった
    - 120 フレーム（60 Hz で 2 秒）使わなかったテクスチャは捨てる。フレームは、窓の表示リストとポップアップの表示リスト、その前の画像への描画（`CaptureInto`）を合わせて 1 つと数える。表示リストごとに数えると、上限の近くで、同じフレームの前の表示リストが使ったテクスチャを捨て、次のフレームで作り直す（Issue #1189）
    - 層は `Push` から `Pop` までテクスチャを持ち、`Pop` で重ねる描画を出した後に返す。同じフレームの後の層（兄弟の層）は、返されたテクスチャを、間にほかの層を 1 つ挟んでから使う。テクスチャの数は、同時に開いている層の数（入れ子の深さ）と 1 枚で決まり、フレームの層の総数には依らない。返したらすぐに渡す形は、層が直前の重ねる描画の読んだテクスチャに描くので、層 50 個の GPU が 657〜671 µs から 685〜733 µs に延びた。1 つ挟むと 2 枚が交互に使われ、510〜520 µs になった。2 つ・4 つ挟んでも速くならなかった。層ごとに別のテクスチャを使うと、300 × 200 の項目 100 個が不透明度を変える画面（リストの入場のアニメーション）では、層 1 つが約 330 KB で合計が 32 MB に届き、残りの層が断られる（PR #264 のレビューの見積もり）。D3D11 の即時コンテキストは命令を順に実行するので、重ねる描画がテクスチャを読んだ後に、次の層がそれを消去して描いてよい。重ねる描画は、描いた直後にテクスチャを SRV から外す
  - **描き方（R4c の実装）:** 層への描画は描き先を層のテクスチャに替えて行い、ビューポートは層の大きさにする。層の中の命令は、レンダラが書くときに座標から層の原点を引き、層の画素に移す。シェーダで原点を足す形は、層の無い場面でもすべての画素の費用になった（`frames --shapes` の GPU が約 6 µs 延びた）ので採らない。書いた後にマップしたバッファから読み戻して移す形は、そのバッファが write-combined なので遅く、層の中の矩形 1,000 個で Draw の段が約 120 µs 延びた
  - アルファを子に配るとき、単色の矩形・影・線・楕円・円弧は色のアルファに掛ける。形（角丸の矩形）は、塗りとボーダーを別々に薄くするとボーダーの下の塗りが透けるので、形の行にアルファを書き、重ねた結果に掛ける。グラデーションの線・楕円・円弧・文字は、インスタンスの色のアルファに掛ける。掛けるのは、同じシェーダを `FADED` を定義してコンパイルした変種で、グループの中の命令だけが使う。`FADED` の無いシェーダは、グループの無い表示リストのシェーダと同じ機械語になる（`D3DDisassemble` で比べた）。いつものシェーダに掛け算を入れた版は層の無い `frames --shapes` の GPU を約 5 µs 延ばし、`false` に畳まれる `bool` の引数で分けた版も、コンパイラの命令の並べ方が変わって約 2 % 延ばした
  - **層の費用（R4c の実装、`docs/benchmarks/r4c-groups.md`）:** 1 行 10 個の矩形のカード 100 枚の場面で、層 1 つの GPU は約 8 µs、CPU（Draw の段）は約 0.3 µs だった。D10 の試作の約 2.2 µs より大きい。層ごとに別のテクスチャを使った版（約 10〜11 µs）では、層への描き込み（約 6 µs）と重ねる描画（約 4.5 µs）に分かれ、描く回数（200 回増やして 21 µs）・消去・定数バッファの書き込み・描き先の切り替えのどれを抜いても下がらなかった。下げる仕事は行 Q4 で行う
- **文字のグレースケール（Q6）:** 表示リストは自分の積んだ状態を知っている。`DrawText` は、層・1 でない不透明度・物理座標で整数の平行移動でない変換の中にいるとき、グリフの種類を `Gray` にする。引数は足さない
- **角丸のクリップ（Q4）:** どの種類の命令にも掛ける（矩形・形・影・線・楕円・円弧・扇形・どの種類のグリフも）
  - 画面の軸に沿った矩形のクリップは、表示リストが 1 つの矩形にまとめ、状態の画素のシェーダが距離で掛ける（R4d の実装で決めた）。設計は頂点シェーダの `SV_ClipDistance` の 4 つの面で掛けるとしていた（GPUI の `shaders.hlsl` 111〜115 行目）。しかし、100 枚のカードを矩形で切る場面（`frames --scopes rect`）の GPU は、面で 204〜324 µs、距離で 118〜174 µs だった（RTX 3060 Ti）。画素に合わせた矩形では、画素の中心は辺から半画素離れているので、距離で掛けても覆いは 1 か 0 になり、面と同じ画素になる。変換が回すか斜めにする矩形のクリップは、半径 0 の角丸のクリップとして、画素ごとにその座標の距離で掛ける。面のクリップは縁をなめらかにできず、回った縁が階段状になる
  - 矩形のクリップの辺も、W1 の丸め（§6.1.1「ピクセルスナップ」）で画素に合わせる。条件は矩形の命令と同じで、変換が物理座標で整数の平行移動のときだけである。丸めないと、画素に丸めた子の矩形の辺とクリップの辺が半画素ずれ、クリップの縁に細い線や隙間が出る（PR #260 のレビュー）
  - 角丸のクリップは、画素ごとに距離で掛け、縁は覆う面積でなめらかにする。距離は、押したときの変換の逆でクリップの座標に戻してから求める
  - 入れ子は、矩形どうしを 1 つの矩形にまとめ、一方が他方を含む角丸どうしを内側の 1 つにまとめる（Skia の `ClipStack.cpp` 654〜710 行目）。含むかは、同じ座標の 2 つのクリップで、一方の矩形の四隅がもう一方の中にあるかで調べる。両方とも凸なので、含むと判定したものは本当に含む（含んでいても判定しないことはある）。角丸のクリップが矩形のクリップを含むときは、角丸のほうを落とす
  - まとめた後に解析的に掛ける角丸の数の上限は 2 である（R4d の実装で測って決めた。Skia は 4、`ClipStack.cpp` 1185 行目）。上限を超えたら、外側のクリップの中を層に描き、層を重ねるときに外側のクリップを掛ける。画素ごとのクリップは、命令が覆う画素の数だけ費用がかかり、層を重ねる描画は外側のクリップを 1 画素に 1 回だけ掛ける。窓を 4.5 回覆う場面では、角丸を 3 つ画素ごとに掛けると GPU が 1,638 µs、3 つ目から層にすると 957 µs だった。0.5 回覆う場面では 323 µs と 410 µs だった。損（87 µs）より得（681 µs）が大きいので 2 にした（`docs/benchmarks/r4d-clips.md`）
  - クリップの層の子は、上限を超えた角丸のクリップ（とその内側のもの）だけで描く。層がプールの上限やメモリで断られたときは、子をクリップの層の外側の状態で描き、層のクリップは掛けない
  - グループの層の中では、グループの外側のクリップを子に掛けず、層を重ねるときに一度だけ掛ける。子ごとに掛けると、クリップの縁で重なる子の色が変わる（縁の覆いが c の画素で、赤の上の黒が c・赤 + c・黒・(1 - 0.5c) になる。R4d のテストで見つけた）。そのため、角丸のクリップは押したときのグループの数を持ち、層の中の状態は、層のグループより外で押したクリップを落とす。アルファを子に配るグループは、子が重ならないので、子ごとに掛けても同じである
  - Flutter は深度バッファで掛け、縁のなめらかさを MSAA に頼る（`clip_contents.cc` 70〜166 行目）。XylemUI は MSAA を使わないので採らない
  - クリップの無い命令の費用は変えない。R4b で、画素シェーダに入ったコードの分だけすべての画素が遅くなった（`.cursor/rules/perf.mdc`）。クリップか、移動でない変換の中の命令だけを、`STATED` を定義してコンパイルした別の変種で描く（R4d の実装で測って選んだ）。どの命令もその変種で描く版は、`frames` の GPU が 114 µs から 156〜158 µs、`frames --shapes` が 1,102〜1,103 µs から 1,351〜1,352 µs、`frames --curves` が 1,048〜1,051 µs から 1,345〜1,346 µs に延びた。`STATED` の無いシェーダは main と同じ機械語である（`fxc` で比べた）。変種のシェーダも、ほかのシェーダと同じく、前もって作ったバイトコードから、デバイスの物と一緒に作る（§5.2「シェーダーのコンパイル」、Issue #1951）。それまでは実行時に裏のスレッドでコンパイルし、クリップの無い起動が main より 40〜60 ms 長かった（`docs/benchmarks/r4d-clips.md`）
  - **状態（R4d の実装）:** クリップと変換は、表示リストの命令の並びに `PushState` として書く（`PushOpacity` と同じ形）。状態は、レンダラが掛ける変換（物理画素への変換）、文字の拡大率、まとめた矩形、画素ごとに掛ける角丸のクリップ（上限まで）、描けるものの外接矩形を持つ。命令は並びの位置で状態を受け取り、グリフの run も同じである（run の属性にはしない）。`ResolveGlyphs` の `Rebuild` は並びの順を保つので、割った run は同じ状態の中にある。状態の中の命令は、インスタンスの横の 2 つ目の頂点バッファで状態の番号を持つ
  - グループの外接矩形は、子の外接矩形を変換を通した物理画素で、状態の外接矩形に切ってから足す。層の大きさは、子が描けるものだけになる
- **`Transform`（Q5）:** `System.Numerics.Matrix3x2` の 2 次元のアフィン変換で、遠近は持たない（Flutter も遠近の無いときは 2×3 で記録する、`dl_op_records.h` 422〜441 行目）
  - 左右や上下を裏返す変換（行列式が負）でも、命令は裏返して描く。Direct3D 11 の既定のラスタライザの状態は、裏返って頂点が逆回りになった四角を捨てるので、レンダラーは両面を描く状態（`D3D11_CULL_NONE`）を使う
  - 論理座標の変換である。物理座標は、変換した論理座標に表示リストの倍率（`Scale`）を掛けたものである。押した変換は、今の変換の内側に掛かる（後に押したものが先に点に掛かる）
  - 頂点シェーダが四隅に掛ける。形の距離は、変換の逆で戻した座標で求める。四隅は 1 物理画素だけ外へ広げ、回った縁も覆う面積でなめらかにする。幅か高さが 0 の矩形は広げず、何も描かない（広げると、覆う面積の無い所に半分の濃さの線が出る。Issue #1189）。距離は、その向きに 1 単位が覆う物理画素を掛けてから覆いにする（Issue #1886）。長さ 1 の向き $g$ の倍率は $1 / |M^{-T} g|$ で（$M$ は変換の 2 × 2 の部分）、矩形の辺は縦と横で、円弧は中心からの向きで、線の端は線の向きと横の向きで求める。x に 1 倍・y に 4 倍の変換でも、どの縁も 1 物理画素でなめらかになる。Skia は、形を先に画面の座標へ変換してから縁を滑らかにするので（`SkDraw.cpp` 1053 行目の後に `SkScan::AntiFillPath`）、それに合わせた。曲がりの強い縁では、縁の幅の中で向きが変わる分だけ近似になる。向きごとの計算は画素ごとの仕事を増やすので、状態の中の画素シェーダを 2 組に分ける。縦と横の倍率が同じ変換（平行移動・回転・反転・一様な拡大）とクリップは、面積の拡大率の平方根を 1 度掛けるだけの組で描く。倍率の違う変換か、そうした変換の中のクリップを持つ状態だけが、向きごとに計算する組（`PixelSpace.Uneven`）を使う。どちらの組かはレンダラが CPU で状態ごとに決め、倍率の差が 1/1000 以内なら同じとみなす。描く呼び出しは、組が替わる所で分かれる。向きごとの組は、起動の時に作らず、最初に使う命令が種類ごとに作る。作る呼び出しはすぐに戻り、ドライバーが組み立て終わる前に描くと止まるので、パスのシェーダ（「最初のパスを描く時」）と同じく、1 秒が過ぎるまでは倍率が同じ変換の組で描く。縁の幅は、その間だけ面積の拡大率の平方根で決まる近似になる。用意ができた所で窓をもう 1 フレーム描き、正しい縁に替える。画像に写した一覧（`CaptureInto`）は描き直さない。平面を潰す変換（拡大率 0）の中は何も描かない。その中のクリップは空の矩形になり、グループの外接矩形も空になるので、層を作らない
  - 平行移動だけの変換は、表示リストが命令を書くときに座標へ足し、状態を作らない（R4d の実装で決めた）。スクロールのような移動の中の命令は、移動の無い命令と同じ道で描ける
  - 矩形の辺を画素に合わせる W1 の丸めは、変換が物理座標で整数の平行移動のときだけ行う。移動の量は論理座標の float なので、倍率を掛けても整数に戻らないことがある（175 % では 1〜3,999 画素のうち 262 個）。整数との差が 1/256 画素以内なら整数の移動とし、その整数だけ動かす。幅は §6.1.1 の中間の丸めと同じである（Issue #1807）。丸めてから整数の移動を足すので、移動しても矩形の幅は変わらない
  - 90 度、180 度、270 度の回転と、左右か上下の反転で、拡大の無い変換は、移動の量を一番近い整数の物理画素に丸める（導いた。グリフは回す前に整数の画素に置くので、半端な移動が残ると、全部のグリフが双線形で混ざってぼける。回した後に整数の画素へ置けば、回していない文字と同じ濃さになる）。移る量は半画素以下である。当たり判定も、丸めた後の変換で行う。描いた所と当たる所が同じになる
  - 変換の中のグリフは、変換の拡大率の大きいほうの大きさでアトラスに描き、回転と斜めは双線形でサンプルする（Flutter の `text_contents.cc` 216〜235・325〜333 行目）。グレースケールで描く（上の契約）。双線形は 4 つのテクセルを読み、グリフの箱の外は 0 とする（アトラスのグリフの周りの 1 画素の余白と同じ）
  - 文字の拡大率は状態が持つ。グリフの箱とアトラスのテクセルは、ほかの命令の座標より拡大率だけ細かい画素にあり、レンダラが拡大率で割って命令の座標に戻す。物理画素で与えるグリフの run（`GlyphRun`）は、拡大率 1 の状態を自分で書く。グリフのインスタンスは今の整数の矩形のままで、回転した四角形は頂点シェーダが状態の変換から作る
  - 拡大率はアトラスのキー（`GlyphKey.PixelSize`）に入るので、拡大率が毎フレーム変わる変換の中の文字は、フレームごとに新しいグリフをアトラスに描く。同じ 1 行を 10 行（毎フレーム新しいグリフが約 23 個）拡大率を変えながら描く場面（`frames --scopes zoom`）の表示リストの段は 358〜381 µs で、拡大率を変えない場面の 50〜52 µs より約 310 µs 長かった（p95 は 467〜483 µs）。グリフ 1 つ約 13 µs で、T5 のワーカーが初めて出るグリフを描く費用（8 個で 281〜555 µs、1 つ 35〜69 µs、`docs/benchmarks/t5-glyph-workers.md`）に収まる
  - 拡大率が前のフレームから変わった変換の中では、この大きさを段に丸めて描き、止まったら正しい大きさに戻す（行 R13、§5.0.3「拡大が動く文字」）
- **ヒット判定（Q8）:** §7 の `HitTestList` の項目は、ノードの矩形と角の半径を持ち、クリップ（まとめた矩形と、上限までの角丸）と変換は表示リストの状態から読む（R4e の Grill）。点は、描画と同じ距離の式で、ノードの角丸の内側で、どのクリップの内側でもあるときに当たる。判定は、項目の矩形の内側かを先に見て、外れた項目では角の半径もクリップも読まない（行 HT1）。角の円弧は距離を大きくするだけなので、矩形の外の点は、角とクリップがどうであっても当たらず、順を入れ替えても結果は変わらない。矩形の判定は距離の式の矩形の部分と同じ計算にする。点を 4 つの辺と直接比べるだけの形は採らない。丸めが違うので、画素の格子に無い辺の上の点と、辺のすぐ外（浮動小数で 1 つ隣）の点の当たりが変わり、座標が非数の点の当たりも変わる。ただし、辺から 4 物理画素より離れた点は、4 つの辺との比べだけで外す（内部の選択。箱 10,000 個の判定で、全部を距離の式で決めると 26.5 µs、辺の比べだけなら 7.2 µs、この形は 9.2 µs である。`docs/benchmarks/ht1-hit-rectangles.md`）。フレームの領域の辺がどれも原点から 4,194,304（2 の 22 乗）物理画素以内なら、単精度の丸めは合わせて 2 画素に届かず、距離の式でも必ず外になる。それより遠い辺を持つ領域が 1 つでもあれば、そのフレームは全部の項目を距離の式で判定する。座標が非数の点も、距離の式で判定する。Flutter の `ClipRRect` は、`clipper` を渡さないと大きさの矩形で判定し（渡すと `RRect.contains` で角まで判定する）、Avalonia は表示リストの中の角丸のクリップを矩形で判定するので、見えない角の子に当たる（`proxy_box.dart` 1733〜1742 行目、`src/Avalonia.Base/Rendering/Composition/Drawing/RenderDataStream.HitTest.cs` 85〜91 行目）
- **`DrawingContext`（Q9）:** 表示リストとヒットテストの一覧の両方に書く値型で、利用者が描く関数に渡す（GPUI の `canvas`、Flutter の `CustomPainter`、Avalonia の `Render` と同じ）。`Push*` は `using` で終える `DrawingScope` を返す
- **ヒット領域と `DrawingContext`（R4e の Grill でオーナーが決定、Issue #272）:** GPUI・Flutter・Avalonia を読んで決めた（Issue #272 に行番号）
  - **書き方:** 描く関数は `DrawingContext.HitRegion` で当たりを明示する（GPUI の `insert_hitbox` と同じ形、`crates/gpui/src/window.rs` 5205 行目）。描いた命令から当たりを作らない（Avalonia は命令ごとに判定し、背景を描かない部品は当たらない）。レイアウトの矩形を当たりにもしない（Flutter の `CustomPainter.hitTest` の既定は矩形全体）。フレームワークの部品も、自分の箱（矩形と角の半径）を同じ `HitRegion` で書く
  - **書くノード:** ポインタのハンドラ・ホバー・カーソルを持つノードだけが書く（GPUI の `should_insert_hitbox`、`elements/div.rs` 2407〜2432 行目）。飾りのノードは後ろへのポインタを遮らない（GPUI と、Flutter の既定 `deferToChild`）。ハンドラが無くても遮る印（GPUI の `BlockMouse`、Flutter の `opaque`）は、V1c で `BlocksPointer` にした（§7「ポインタの入力」の「遮る印」）。逆に、ハンドラを持つノードの部分木を当たらなくする印は、P02d で `.HitTestVisible(false)` にした。印のあるノードの部分木では、どのノードも書かない（§7.3「後ろへ通す印」）。ホバーの見た目（`Hovered`・`Pressed` の `PaintStyle`）を持つノードも書く（GPUI の `should_insert_hitbox` も hover のスタイルで入れる）。capture と bubble の経路は、当たったノードから木の親をたどって作る
  - **呼ぶ時機:** 利用者の描く関数は、表示リストを作るたびに呼ぶ（§5.0.1 の全体線形再構築。GPUI と同じ）。ヒット領域も表示リストと一緒に作り直す。無効にされたときだけ呼んで命令を取っておく形（Avalonia、Flutter の `markNeedsPaint`）は採らない。変わらない部分木の描き直しを省く仕組み（Flutter の `RepaintBoundary`、GPUI の `reuse_paint`）は、行 R6 で測って決める（§5.0.1、D16 の Grill）。どのノードの関数を呼ぶかの順と段は、§5.0「描画の段とフレームの駆動」で決めた（V1b の Grill、Issue #308）
  - **クリップと変換:** 項目は、ノードの矩形と角の半径を命令と同じ座標（物理画素、移動を足し、整数の画素の移動なら辺を画素に置いた値）で持ち、表示リストの状態の番号（R4d の `StateRecord`：変換、まとめた矩形、上限までの角丸）を持つ。クリップの層の中の項目は、層を重ねる状態も、グループの記録を通してたどる。描画と同じ値と同じ距離の式で判定するので、見える画素と当たりが一致する
  - **座標:** `HitRegion` は論理座標で受け取り、表示リストの命令と同じ倍率と丸めで物理画素の項目にする。`HitTest` は、Win32 のクライアント座標（物理画素）をそのまま受け取る。整数の座標は画素の左上の角を指すので、0.5 を足した画素の中心で判定する。描画が画素の覆いを決めるのと同じ点で、角のまま判定すると、右と下の辺の 1 画素外まで当たる（PR #277 のレビュー）。論理座標に割ってから掛け直すと、描画の画素の丸めと当たりが食い違うことがあるためである。§6.1.1 の「ポインター」の倍率で割る変換は、当たったノードのハンドラに渡す座標にだけ掛ける
  - **置き場:** 一覧は `DisplayList` の中に置き、同じ `Reset` とスコープの積み重ねを使う。理由は、描画と同じ状態の記録（切り抜き・変換・層）で当たり判定をし、角丸や回転した切り抜きでも画素と一致させるためである（D3 の Grill、Issue #441）。GPUI は一覧を分けるが、判定は矩形で、角丸と回転を持たない（`crates/gpui/src/window.rs` 1165〜1187 行目）。Avalonia も角丸の切り抜きを矩形で判定する（`src/Avalonia.Base/Rendering/Composition/Drawing/RenderDataStream.HitTest.cs` 85〜91 行目）。分けると、状態の記録を写すことになる（項目ごとに写す形は R4e の Grill で採らなかった）。描画のスレッドを分ける、描画をキャッシュする、同じフレームのホバーが要ると測って分かる、のどれかが来たら、分ける形を考え直す。ヒット領域だけを書いたスコープも「何も描かなかったスコープ」として捨てない
  - **確かめ方:** 点を 1 つずつ当て、CPU で計算した描画の覆い（0.5 以上）と一致する。覆いは、ノードの形とそれぞれのクリップについて別々に見る（距離が 0 以下）。画素の色は覆いの積なので、形の縁とクリップの縁が同じ画素を通る所では、色と当たりが半画素ほど違うことがある（R4e の実装で決めた）。端の場合として、角丸の角のすぐ外、回転した角丸のクリップの中、上限を超えた入れ子のクリップ（層）の中、拡大率 0 の変換の中（何も当たらない）、重なったノードの手前と奥を入れる。費用は、下の R4c・R4d の「確かめ方」の場面（ヒット領域も無い）に加えて、項目を書く費用（1 項目の ns）と 1,000 項目の判定の時間を測る。どれも割り当て 0。R4e の実装では、1 項目を書くのが約 21 ns（矩形 1 つは約 9 ns。項目が 56 バイトあり、半径を確かめて縮めるため）、1,000 項目の判定はスコープの外で約 9 µs、回転と角丸のクリップの中で約 39 µs だった（`docs/benchmarks/r4e-hits.md`）
- **確かめ方:** WARP の画素を CPU の基準と比べる（R4a・R4b と同じ）。仕様の端の場合として、重なる子と重ならない子のグループ、入れ子のグループ、文字の入ったグループ、描き先の外へ大きく出る層と描き先の外だけにある層、プールの上限で作れない層、NaN と範囲外の不透明度、変換の中のクリップの辺と子の矩形の辺、上限を超える入れ子の角丸のクリップ、回転した変換の中の角丸のクリップとグリフ、整数と端数の平行移動の中の ClearType を入れる。費用は、層・クリップ・変換の無い場面（`frames`・`frames --shapes`・`frames --curves`）が main とばらつきの範囲で同じであることを確かめる

**抜く切り抜き（行 R11、Issue #1319）:** 角丸の矩形（円を含む）の内側を消し、外側を残す切り抜きである。行 B11 の Avatar で、在席の印の周りを透明の隙間にするために使う（§13.1「そのほかの組」の問い 6）。行 B11 の問い 6 と測定（`docs/benchmarks/b11-badge-cutout.md`）で決まったのは、下の「描き方」の項だけである。設計の PR #1334 の問い 1〜6 は、2026-12-13 にオーナーがすべて推奨のとおりに決めた（[PR #1334 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1334#issuecomment-7665548802)）。その項に「問い N で決定」と書く。どの問いにも無かった細部は、設計の PR #1334 の提案で、項の頭に「提案」と書く。

- **上流の形:**
  - Fluent v9 は、CSS の `mask-image` の radial-gradient で円を抜く（`packages/react-components/react-avatar/library/src/components/Avatar/useAvatarStyles.styles.ts` 91〜110 行目、コミット `1f59fc2`）。このマスクは、アイコン・頭文字・画像と、`Active` の輪（`::before`）に掛かる（同 95 行目のコメント）
  - Skia は、切り抜きの演算に `SkClipOp::kDifference` を持ち（`include/core/SkClipOp.h` 14 行目）、角丸の矩形にも掛けられる（`include/core/SkCanvas.h` 1075 行目の `clipRRect(rrect, op, doAntiAlias)`）
  - Flutter 3.47.8 の engine の DisplayList も、`ClipRoundRect` に演算（`DlClipOp`）を持つ（`engine/src/flutter/display_list/dl_canvas.h` 77〜79 行目）。ただし、dart:ui では演算を受けるのは `clipRect` だけで、`clipRRect` は受けない（`engine/src/flutter/lib/ui/painting.dart` 7081・7093 行目）
  - Avalonia 12.1.4 は、要素の `Clip`（`src/Avalonia.Base/Visual.cs` 200 行目）に `CombinedGeometry` の `Exclude`（`src/Avalonia.Base/CombinedGeometry.cs` 33 行目）を渡して抜く
  - 抜く形を持たない上流もある。GPUI の切り抜き（`ContentMask`）は矩形だけである（zed v1.25.3 の `crates/gpui/src/window.rs` 2231〜2234 行目）。WinUI の `PersonPicture` は、印の楕円を上に重ねるだけで抜かない（`controls/dev/PersonPicture/PersonPicture.xaml` 69〜70 行目、コミット `3f2cbed9`）
- **描き方（行 B11 の測定で決まった）:**
  - 抜く切り抜きは、角丸の切り抜きと同じ状態の行に入れる。距離に掛ける倍率（`ClipCommand.Scale`）の符号を反転する。レンダラは符号だけを使い、大きさは切り抜きの逆変換から向きごとに求める（Issue #1886）。$\mathrm{saturate}(0.5 + d s) = 1 - \mathrm{saturate}(0.5 - d s)$ なので、同じ式が円の覆いの補数になり、画素シェーダは変えない
  - 実装（行 R11 の PR。PR #1353 の問い 1 で決定）: 符号は表示リストが記録に書く。`PushClipOut` は `ClipCommand.Scale` を負の値で書き、`ClipCommand.Outside` は `Scale < 0` を返す。レンダラは `Scale` をそのまま状態の行に書くので、D3D11 の状態の書き込みも変えていない
  - 縁は、角丸の切り抜きと同じ距離の覆いでなめらかになる。試作の画素は、CPU の基準「角丸の覆い × (1 − 抜く円の覆い)」と各色 1 以内で一致した（WARP）
  - 符号を反転するだけなので、Linux と macOS のレンダラ（行 P04・P06）も同じ形で書ける
- **まとめと外接矩形（提案。Issue #1319 の Steps の案から）:**
  - 抜く切り抜きは状態の外接矩形を狭めない。外側を残すので、描ける範囲は変わらない
  - 抜く切り抜きは凸でない。そのため、角丸の切り抜きどうしの含み合いの判定（上の Q4 の入れ子のまとめ。`Merged`・`DropContaining`）には入れない。含むと判定すると、抜いた穴を落とすことになる
- **上限（問い 3 で決定）:** 抜く切り抜きは、角丸の切り抜きと同じ数え方で、上限 `MaxRoundedClips`（2）の枠を 1 つ使う。上限を超えた時は、角丸の切り抜きと同じく層に描く（上の Q4）。試作はこの形で測った。画像の Avatar を角丸の入れ物の中に並べた時は、円に切る切り抜きが入れ物の内側に収まる Avatar では、入れ物の切り抜きが含み合いのまとめで落ちるので、層になるのは入れ物の縁にかかる Avatar だけだった（行 R11 の PR の測定。200 個で 1 フレームあたり平均 1.05、1,000 個で 5.27。200 個の CPU のフレームの p95 は 1.26〜1.44 ms、`docs/benchmarks/r11-clip-out.md`）。上限を 3 にする形と、画像に角の半径を持たせる形は採らない（`docs/design-decisions.md`「抜く切り抜き、行 R11」）
- **公開の口（問い 1・2・6 で決定）:** 別の名前のメソッド `PushClipOut` にし（問い 1）、要素の口も足し（問い 2）、抜く形は角丸の矩形だけにする（問い 6。円は 4 隅の半径が幅と高さの半分の角丸の矩形）

```csharp
// DisplayList と DrawingContext に足す。座標と半径は論理座標。PushClip と同じ確かめ（NaN・負の幅と高さ・負の半径は投げる）
public void PushClipOut(float x, float y, float width, float height, in CornerRadii radii);            // DisplayList
public DrawingScope PushClipOut(float x, float y, float width, float height, in CornerRadii radii);    // DrawingContext

// ElementExtensions（§2.13）に足す。座標はノードの border box の左上から
public static Element ClipOut(this Element element, float x, float y, float width, float height, CornerRadii radii);
```

- **要素の口（問い 2 で決定。下の細部は提案）:**
  - `ClipOut` は、ノード自身の影・背景と枠線・描く関数・文字と、その部分木を切る。描く段は、ノードの影より前に `PushClipOut` を積み、部分木の後に戻す
  - Fluent のマスクが Avatar のアイコン・頭文字・画像と輪に掛かる（上の「上流の形」）のと同じく、Avatar の体（輪を描く枠と画像の切り抜きを持つノード）に 1 つ付ければ、全部に掛かる
  - 1 つのノードに 1 つで、2 度目の呼び出しは前の値を置き換える。描く段と当たりを作り直す印（Paint と HitTest）を付け、layout の印は付けない。`ChangeKind.Color` は Paint だけを付ける（`src/XylemUI.Core/Layout/Invalidation.cs`）ので、当たりも切る `ClipOut` には足りない
  - 実装（行 R11 の PR）: `ChangeKind` に `Clip` を足し、`FlagsFor` は `Paint | HitTest` を返す（§2.13 の表）。同じ値での呼び出しは印を付けない
  - 実装（行 R11 の PR。PR #1353 の問い 4 で決定）: 値は `NodeVisual` が参照 1 つで持つ（抜く範囲と半径の小さな class。持たないノードは `null`）。`NodeVisual` は 192 バイトから 200 バイトになる（`WindowInputTests.Sizes_NodeAndLooks_StayWithinTheirBounds`）。見た目を持たないノードは大きくならない
  - 実装（行 R11 の PR。PR #1353 の問い 2 で決定）: 描く段は、変換、抜く切り抜き、不透明度の順に積む。抜く切り抜きは border box の座標なので変換の内側に置き、不透明度 0 のノードでも当たりを切るように不透明度の外に置く
  - 幅か高さが 0 の時は何も抜かず、状態も作らない（`PushClip` が空の矩形で描くものを消すのとは逆で、抜く範囲が空なだけである）
  - `[UiThreadOnly]` で、UI スレッドを値より先に確かめる
- **当たり（問い 4 で決定）:** 抜いた範囲はヒットテストでも外れる。今の角丸の切り抜きもヒット領域を切る（上の「ヒット領域と `DrawingContext`」の「クリップと変換」）ので、それと同じにする。Flutter 3.47.8 の `ClipPath` も、切り抜きの外の点を当てない（`packages/flutter/lib/src/rendering/proxy_box.dart` 2009〜2016 行目の `RenderClipPath.hitTest`）
  - 持ち方（PR #1353 の問い 1 で決定）: ヒット領域の項目が持つ切り抜き（角丸の切り抜きと同じ形の記録）に、内と外のどちらを残すかの印を持たせる。試作は `ClipCommand` に `bool` を足したが（`b11-badge-cutout.md`「試作の差分」の `DisplayList.Hits.cs`）、行 R11 の PR は `bool` を足さず、上の `Scale` の符号で持つ。`ClipCommand` は 64 バイトのままで、ヒット領域の項目（`HitTestEntry`）は状態の番号を持つだけなので、どちらの記録も大きくならない。当たりの判定（`InClips`）は、抜く切り抜きでは距離が負の点を外す。縁の上（距離 0）の点は半分覆われるので当たる
- **費用（問い 5 で決定）:**
  - 行 B11 の試作の測定（RTX 3060 Ti）では、Avatar 200 個で、抜く形の増えは CPU のフレームの中央値で 0.124 ms、GPU で 0.089 ms だった。CPU のフレームの p95 は 1.105〜1.208 ms で、§11.3 の予算に収まった
  - 試作の 1,000 個では、Draw の段の中央値が 1.45〜1.50 ms になり、GPU への提出の内訳 1.0 ms を超えた。抜く切り抜きの無い形も 0.95〜0.96 ms で、内訳の際にあった
  - 増えは、Avatar ごとに描く命令が 1 回増えること（状態の中の命令は `STATED` の変種で描くので、状態の外の印との境で分かれる。2N + 2 回が 3N + 2 回になる）、状態の行の書き込み、`STATED` の変種での画素の描画の 3 つを含む。試作の測定では分けていなかった。行 R11 の PR で分けた結果は下の「測った結果」にある
  - 問い 5 で決定: この行の実装の PR で 3 つを分けて測り、大きいものから減らす。完了の条件は、200 個の場面で CPU のフレームの p95 が §11.3 の予算に収まること、フレームの経路の割り当てが 0 であること（Issue #1319 の Acceptance）、1,000 個の場面の値と内訳を記録に書くことにする
  - 測った結果（行 R11 の PR、`docs/benchmarks/r11-clip-out.md`）: 1,000 個の Draw の段の増え 0.479 ms のうち 0.447 ms が、増えた描く命令だった。状態の行と状態の流れの書き込みは 0.031 ms、`STATED` の変種での画素は GPU で 0.302 ms だった
  - 実装（行 R11 の PR。PR #1353 の問い 3 で決定）: 描く命令を減らすため、レンダラは、状態の中の描画の直前にある状態の外の形か影 1 つを、空の状態（変換も矩形も切り抜きも無い状態）で状態の描画に入れる。`VSStated` は文字の倍率 0 の四角を広げないので、その形の画素は状態の外のシェーダと同じである。形が 2 つ以上続く時と、角の無い矩形の塗りは入れない。1,000 個で、描く回数は 3,002 回から 2,003 回に、Draw の段の中央値は 1.46 ms から 1.01 ms（抜かない形は 0.98 ms）に、CPU のフレームの中央値は 2.01 ms から 1.58 ms になった
  - 200 個の場面の CPU のフレームの p95 は 1.063〜1.109 ms で、§11.3 の予算に収まる。どの場面も、フレームの割り当ては 0 バイトだった
  - 実装（行 R11 の PR。PR #1353 の問い 3 で決定）: 状態の外の形か影は、状態の中のどの描画（形、角の無い矩形の塗り、薄めた形、画像、文字（ClearType・グレースケール）、曲線、影。層の合成は `EndLayer` の後なので直前に形が来ない）の前でも空の状態で描く。画素のシェーダが違えば描く回数は変わらないが、頂点シェーダを行き来しない。印の次が画像の描画になる画像の Avatar は、1,000 個で GPU の中央値が 1.53 ms から 0.86 ms に、Draw の段が 1.25 ms から 1.12 ms になった
- **確かめ方（提案）:**
  - WARP で描いた画素を読み戻し、CPU の基準と各色 1 以内で比べる（上の R4d と同じ）。仕様の端の場合（`.cursor/rules/spec-checks.mdc`）として、次を入れる
    - 角丸の切り抜きの中で抜く
    - 回す変換の中で抜く
    - グループの層の中で抜く
    - 3 つ目の切り抜きで層になる（角丸 2 つの中で抜く）
    - 抜く範囲が描く範囲をすべて覆う
    - 幅か高さが 0
    - 抜いた範囲に文字（ClearType・グレースケール）がかかる
  - 状態の外の形か影 1 つを状態の描画に入れる（PR #1353 の問い 3）: 2 つの状態の間の形（1 つと 2 つ続く時）は CPU の基準と比べ、描く回数も見る（`Shape_BetweenStates_JoinsTheirDrawWithTheSamePixels`）。次が別の画素シェーダの状態の描画の時も同じ（`Shape_BeforeAnotherShadersStateDraw_KeepsItsPixels`）。状態の外の形と影のそれぞれを、上に挙げた状態の中の 8 種類の描画の前に置き、入れた描き方と入れない描き方の画素を各色 1 以内で比べ、入れた数も見る（`Lone_BeforeEachKindOfStateDraw_KeepsItsPixels` の 16 通り）
  - ヒットテストは、点を 1 つずつ当て、CPU で計算した描画の覆い（0.5 以上）と一致する（上の R4e と同じ）
  - 1 フレームの割り当ては 0 バイト（Zero-Alloc のテスト）
  - 費用は、`frames --scopes avatars|avatars-cutout --nested 200|1000` を E2E に足し、3 巡を順を変えて測る

**描画の段とフレームの駆動（V1b の Grill でオーナーが決定、Issue #308）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。木をたどって表示リストを作る段と、フレームを頼んで回す型を足す。型は V1b で internal として入れた。V1d で、描く関数（`DrawFunc`）と `Rect` を公開し、ノードの見た目は `Element` のメソッドチェーンで書く形にした（§2.13「部品の API」）。

```csharp
// 箱の見た目と描く関数。持つノードだけが UiNode.Visual に参照を持つ（見た目の無いノードは null）。
// 木が、最初の setter のときに作ってノードに持たせる。呼び出し側は作らず、ほかのノードと分け合わない
internal sealed class NodeVisual
{
    public BoxShadow? Shadow { get; internal set; }   // 影（R4a）
    public Paint? Background { get; internal set; }   // 背景（色かグラデーション）
    public CornerRadii Radii { get; internal set; }   // 角の半径
    public Paint? BorderPaint { get; internal set; }  // 枠線の塗り。幅は LayoutStyle.Border（下の「枠線の幅」）
    public DrawFunc? Draw { get; internal set; }      // 利用者の描く関数
    // 以下は V1c（下の「不透明度・変換・擬似状態」）
    public Color? Foreground { get; internal set; }   // 子孫の文字の葉に渡す色。null なら祖先から受け継ぐ
    public float Opacity { get; internal set; } = 1;  // 部分木の不透明度（0〜1）
    public Matrix3x2? Transform { get; internal set; } // 部分木の変換。原点はノードの中心
    public PseudoStyles? States { get; internal set; } // Hovered・Pressed の見た目。持つノードだけ（下の「大きさ」）
    // 以下は R11（上の「抜く切り抜き」）
    public NodeClipOut? ClipOut { get; internal set; } // 部分木から抜く角丸の矩形（border box の座標）と半径。無ければ null
    // 以下は R14（下の「描く大きさ」）
    public NodeDrawnSize? DrawnSize { get; internal set; } // layout の幅と高さに代えて描く幅と高さ。無ければ null
}

// 疑似状態ごとに重ねる値（§2.13）。SetHoveredStyle か SetPressedStyle の最初の呼び出しで木が作る（V1c、PR #319 のレビュー）
internal sealed class PseudoStyles
{
    public PaintStyle? Hovered { get; internal set; }
    public PaintStyle? Pressed { get; internal set; }
}

public delegate void DrawFunc(DrawingContext context, Rect bounds);   // bounds は絶対座標の箱（論理座標）

// TextLeaf（§3.2「文字の葉」）に足す
public Color? Color;                         // 文字の葉の自分の色。null なら祖先から受け継ぐ（V1c で Color? にした）

// UiTree に足す
// 描画の状態の setter。前と等しい値なら何もしない（デリゲートは参照で比べるので、描く関数は同じ実体を渡し続ける）。
// 違えば ChangeKind.Color で描画だけをやり直す。
// 最初の 1 回だけ NodeVisual を作り、その後の変更は割り当てない
public void SetShadow(NodeHandle node, BoxShadow? shadow);
public void SetBackground(NodeHandle node, Paint? background);
public void SetCornerRadii(NodeHandle node, CornerRadii radii);
public void SetBorderPaint(NodeHandle node, Paint? paint);
public void SetDraw(NodeHandle node, DrawFunc? draw);
public void SetTextColor(NodeHandle node, Color? color);     // 文字の葉でなければ InvalidOperationException。V1c で Color? にした
public void SetForeground(NodeHandle node, Color? color);     // V1c。どのノードでも。子の文字の葉が受け継ぐ
public void SetOpacity(NodeHandle node, float opacity);       // V1c。0〜1 の数でなければ ArgumentOutOfRangeException
public void SetTransform(NodeHandle node, Matrix3x2? transform); // V1c。要素が有限の数でなければ ArgumentOutOfRangeException
public void SetHoveredStyle(NodeHandle node, PaintStyle? style); // V1c。Opacity と Transform は上と同じ検査
public void SetPressedStyle(NodeHandle node, PaintStyle? style);
internal void SetDrawnSize(NodeHandle node, float width, float height); // R14。NaN の軸は layout のまま、両方 NaN で外す。負か無限なら ArgumentOutOfRangeException
internal Action? FrameNeeded;                // 印の無い状態から最初の印が付いたときに 1 回呼ぶ

// 描く先。D3D11Renderer が実装する（Core から Rendering.D3D11 へ InternalsVisibleTo）
internal interface IRenderTarget
{
    void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas);   // P02d。奥から順に重ねる。消すのは最初の前だけ（§7.3）
    PresentResult Present();   // 行 R2（PR #1979）。出した・隠れていた・失ったを返す。前のフレームの GPU の完了はスケジューラがメッセージと一緒に待つ（§2.11「GPU を待つ間も UI スレッドを止めない」）
}

// ウィンドウ 1 つのフレームを動かす
internal sealed class WindowFrames
{
    public WindowFrames(UiTree tree, NodeHandle root, IRenderTarget target, GlyphAtlas atlas, IFrameScheduler scheduler);
    public void RunFrame();                                       // IFrameScheduler のコールバック
    public void Resize(Size size, float scale);                   // 同期リサイズ（§2.11.1）
}
```

- **ノードが描くもの:** 箱の見た目（影・背景・角の半径・枠線）はフレームワークが描き、利用者の自由な描画は描く関数で受ける。比べた 3 つも、箱の見た目はフレームワークが描く（Flutter の `RenderDecoratedBox`、`proxy_box.dart` 2473〜2512 行目。Avalonia の `Border.Render`、`Border.cs` 179〜189 行目。GPUI の `Style::paint`、`style.rs` 688〜753 行目）。自由な描画は別の口で受ける（Flutter の `CustomPaint`、GPUI の `canvas`）。文字の色は文字の葉が持ち（`TextLeaf.Color`）、§3.2 の `TextStyle` には入れない（layout に効かないため）。V1c で、持たない文字の葉は祖先の `NodeVisual.Foreground` を受け継ぐ形にした（下の「不透明度・変換・擬似状態」の「文字の色」）
- **描画の状態の変え方:** 箱の見た目は、`UiTree` のフィールドごとの setter で変える。`NodeVisual` は木が最初の setter のときに作ってノードに持たせ、その後の変更は同じ実体のフィールドを書き換えるだけなので、割り当てない（ホバーの遷移のように毎フレーム色が変わる場面、§2.7）。呼び出し側は `NodeVisual` を作らず、書き換えもしない（setter が internal）。書き換えたのに印が付かない誤りと、1 つの実体を複数のノードで分け合う誤りを、型で防ぐ（PR #309 のレビュー）。`PaintStyle`（§2.13 の疑似状態）は、この `NodeVisual` の値の上に重ねる。不透明度と変換（`PaintStyle.Opacity`・`Transform`、§2.7 の退場のアニメーション）の基本の値も `NodeVisual` に持つ（V1c の Grill、下の「不透明度・変換・擬似状態」）
- **枠線の幅:** 枠線の幅の持ち主は `LayoutStyle.Border` で、layout はこの幅で中身を置く。描画の段も同じ幅で枠線を描き（画素への丸めは §6.1.1「枠と区切り線の太さ」）、`NodeVisual` は塗り（`BorderPaint`）だけを持つ。2 か所に幅を持つと、枠線の太さと中身の位置がずれる（PR #309 のレビュー）。描画の段は幅を解き直さず、layout が確定（commit）したときに解いた枠線の幅を、確定した矩形と一緒に `LayoutState` に残して読む（`LayoutState.Border`）。文字の葉の行を置く内容の箱にも、同じ理由で、確定したときの余白と枠線の幅を残す。使うのは文字の葉だけなので、`TextLeaf.PaddingBorder` に持ち、ほかのノードを大きくしない（V1b の実装で足した。PR #313 のレビュー）。layout は、% の幅を解く基準を場合ごとに変える。Block と Flex の子は親の幅の入力（`input.ParentSize.Width`）、親の幅が未定のときは自分の外側の幅（`LayoutEngine.Block.cs` の `Maybe.Or(parent.Width, outerWidth)`）、Flex の項目は容器の内側の幅、絶対配置の子は containing block の幅、根はビューポートである。描画の段がこの規則をもう 1 つ持つと、% の枠線で layout と食い違う（PR #309 の再レビュー）。V1b の実装で `Unsafe.SizeOf<UiNode>` は 536 から 560 バイトになり（描画の状態の参照 8 と、枠線の幅の `Edges` 16。詰め物には入らなかった）、L1a の layout の場面は main と交互に 4 巡測って、どの指標も遅くならなかった（`docs/benchmarks/v1b-draw-stage.md`）
- **箱の見た目は参照 1 つ:** `NodeVisual` を class にして、`UiNode` は参照を 1 つ持つ（8 バイト）。struct で埋め込むと、見た目の無いノードも約 104 バイト大きくなる（見積もり: 影 `BoxShadow?` 32、背景 `Paint?` 24、半径 16、枠線の塗り `Paint?` 24、関数の参照 8。詰め物の分は実装で `Unsafe.SizeOf` で確かめる）。文字の葉の状態（§3.2）と同じ考え方である。§2.5 の `PaintState` の struct は作らない
- **座標:** 描画の段は、根から木を上にたどる順に下りながら、親の原点に `LayoutState.Rect` の位置を足していき、絶対座標の箱を作る。描く関数にはその箱を渡す。GPUI も絶対座標の箱を渡す（`window.rs` 5285〜5286 行目）。Flutter は親から積み上げた原点を渡し（`box.dart` 3390 行目）、Avalonia は自分の座標で描いて、合成の段で原点を足す（`Visual.Composition.cs` 137 行目）。表示リストの命令とヒット領域は、もう絶対座標の論理座標で受け取る（R4e）ので、同じ座標をそのまま渡す
- **描く順:** 1 つのノードの中では、影（`DrawShadow`）、背景と枠線（`FillRect` の 1 つの命令、R4a）、描く関数、子の順。ノードどうしは木の順（親が先、子は並びのとおり）。枠線を子より先に描くのは、Flutter（`box_decoration.dart` 571〜582 行目）・Avalonia（`ServerCompositionVisual.Render.cs` 165 行目で自分の命令を子より先に描く）と CSS で、GPUI は子の後に描く（`style.rs` 742〜753 行目）。z-index は持たない。Flutter は子の並びのとおり（`stack.dart` 712〜713 行目）、Avalonia は `ZIndex`（`Visual.Composition.cs` 51〜61 行目）、GPUI は `defer_draw` の優先度（`window.rs` 4504 行目）。前面に出す仕組みは、ポップアップの行 P02d で、描画ルートごとの表示リストを重ねる形にした（§7.3「表示リスト」）。`overflow` が `Visible` でない箱は、文字の後、子の前に、子を padding の箱で切る。スクロールする箱は、その中で子を −offset 平行移動する（§3.4.1「スクロールする箱」、V2 の Grill）
- **文字の葉:** layout で確定した幅の項目（§3.2 の `LineBreakCache.Committed`）の行を、表示リストに描く。`LaidGlyph`（論理ピクセルの幅とずれ、run の番号）の行を描く命令を、`DisplayList` に internal で足す。行のベースラインは、計測と同じ行の高さの関数（§3.2「行の高さ」）で求める。色は、解決した後の文字の色（下の「不透明度・変換・擬似状態」の「文字の色」）。比べた 3 つも、layout の結果をそのまま描く（Flutter の `TextPainter.paint`、`text_painter.dart` 1322〜1358 行目。Avalonia の `TextLayout.Draw`、`TextLayout.cs` 295〜307 行目。GPUI の `WrappedLine::paint`、`text_system/line.rs` 460 行目）
- **描く関数の例外（V1d の Grill、PR #313 で送った点）:** 描く段は、利用者の描く関数の呼び出しを囲む。投げた例外は `ErrorReporting` に出どころ `Paint` で渡し（§2.2.2「未処理の例外の行き先」）、関数が開いたスコープ（`PushOpacity`・`PushClip`・`PushTransform`）を呼ぶ前の深さまで閉じてから、そのノードの文字の葉と子、兄弟を描き続け、フレームを Present する。表示リストに、スコープの深さを読む口と、その深さまで閉じる口（internal）を足す。V1d の前は、印を消した後に表示リストが途中で終わり、Present しなかった。Flutter は描画の例外を `FlutterError.reportError` で報告して、親が兄弟を描き続け、フレームを出す（`rendering/object.dart` 3579〜3585 行目、`PaintingContext.paintChild` 249〜267 行目。`CustomPainter` の `canvas.save()` は戻さない、`rendering/custom_paint.dart` 583〜593 行目）。Avalonia は、`Dispatcher.UnhandledException` を受ける人がいなければアプリを落とす（`Avalonia.Base/Threading/DispatcherOperation.cs` 290〜317 行目、`Dispatcher.Exceptions.cs` 49〜133 行目）。GPUI は描く関数の panic を捕まえない（`gpui/src/elements/canvas.rs` 74〜88 行目）
- **`Hidden`:** 描画の段は、`LayoutStyle.Hidden` のノードを部分木ごと飛ばす。ヒット領域は描画と一緒に書く（R4e）ので、当たりも同時に消える。Avalonia の `IsVisible`（`ServerCompositionVisual.Render.cs` 61 行目）、GPUI の `display: none`（`div.rs` 2084 行目）、Flutter の `Offstage`（`proxy_box.dart` 3939〜3943 行目）と同じ
- **不透明度・変換・擬似状態（V1c の Grill でオーナーが決定、Issue #318）:** 描画の段は、1 つのノードで次の順に進む
  1. `Hidden` なら部分木ごと飛ばす（上の「`Hidden`」）
  2. 見た目を解決する。`NodeVisual` の基本の値に、Hovered のフラグ（§7「ポインタの入力」）が立っていれば `States.Hovered` の `PaintStyle` を、Pressed が立っていれば `States.Pressed` を、この順に重ねる。`PaintStyle` の値が `null` の欄は下の値のまま、値のある欄は置き換える。`Transform` も掛け合わせずに置き換える。Avalonia のスタイルの setter は値を置き換え（`:pointerover` などの擬似クラスは `Avalonia.Base/Input/InputElement.cs` 980〜982・1069〜1072 行目で立つ）、GPUI の `hover` と `active` もスタイルを上書きする（`gpui/src/elements/div.rs` 844〜860・1565〜1580 行目）
  3. 変換があれば `PushTransform` で部分木（影・箱・ヒット領域・描く関数・文字・子）を包む。原点はノードの境界の箱の中心で、絶対座標の中心を `c` として、`Matrix3x2.CreateTranslation(-c) * transform * Matrix3x2.CreateTranslation(c)` を積む（System.Numerics の行ベクトルの順）。Avalonia の `RenderTransformOrigin` の既定は中心で（`Avalonia.Base/Visual.cs` 64〜101 行目、`Visual.Composition.cs` 137〜169 行目で `-origin · RenderTransform · origin`）、CSS の `transform-origin` の既定も中心である。Flutter の `RenderTransform` は、`origin` も `alignment` も渡さなければ変換をそのまま使うので、左上が原点になる（`rendering/proxy_box.dart` 2689〜2692 行目）。GPUI は要素の変換を持たない（`Svg::with_transformation` は描画だけを変え、ヒットボックスもレイアウトも変えない、`gpui/src/elements/svg.rs` 64〜69 行目）
  4. 不透明度が 1 より小さければ、`PushOpacity` で部分木を包む（R4c のグループ。1 なら包まず、層も作らない）。0 なら、部分木の命令を描かず、ヒット領域だけを書いて部分木をたどる。利用者の描く関数は呼ばないので、描く関数が自分で書くヒット領域（`DrawingContext.HitRegion`）も書かれない。描く関数は命令とヒット領域を同じ呼び出しで書き、命令だけを捨てる口は無い（`DrawText` は描いた幅を返す）。描く関数を公開する行 V1d で見直した（V1c の実装で決め、PR #327 のレビューでオーナーが承認した）。V1d の Grill で、今の形のままにすると決めた。命令だけを捨てる口は、表示リストのすべての書く関数に分岐が入るので入れない。Flutter は不透明度 0 で子を描かないが、当たりは残る（`rendering/proxy_box.dart` 872〜941 行目は `hitTest` を上書きしない）。Avalonia もヒットテストで不透明度を見ない（`Rendering/Composition/CompositionTarget.cs` 122 行目は `Visible` だけを見る）
  5. 影、背景と枠線、ヒット領域、描く関数、文字の葉の行、子の順に描く。ヒット領域は、`NodeInput` がハンドラ・カーソル・`BlocksPointer` のどれかを持つか、`NodeVisual.States` が `Hovered` か `Pressed` の `PaintStyle` を持つか、`.StateGroup` の印を持つ（行 P02d5、§2.13「親の状態に従う子の見た目」）ノードだけが、境界の箱と角の半径（解決した後の値）で書く（§7「ポインタの入力」）。描く関数が自分で書くヒット領域（`DrawingContext.HitRegion`）は、その後に続く。子の領域は親より後に書くので、親より前面になる
- **描く大きさ（行 R14。描く段・ヒットテスト・a11y の矩形が読むことと、印と子の並び方はオーナーが決定、[Issue #1419 のコメント 7860085322](https://github.com/YUKIKEDA/XylemUI/issues/1419#issuecomment-7860085322)。描く大きさの箱を読む所の一覧と、軸ごとの NaN は PR #1421 の (f)・(g) でオーナーが決定、[PR #1421 のコメント 7861890404](https://github.com/YUKIKEDA/XylemUI/pull/1421#issuecomment-7861890404)）:** internal の `UiTree.SetDrawnSize` は、ノードの layout の幅と高さ（`LayoutState.Rect`）に代えて、描く段がそのノード自身の箱として読む幅と高さを置く。箱の左上は layout のままである。描く大きさの箱を読むのは、影・背景と枠線・描く関数に渡す箱・変換の中心・ノードの中身の切り抜き・抜く切り抜き（border box の座標）・ヒット領域（§7「ヒットテスト」）・a11y の節の矩形（§4.4.1）である（(f)。Flutter のつまみが 1 つの `_thumbRect` で描くのと押下の判定を行い（`packages/flutter/lib/src/widgets/scrollbar.dart` 619・648・790〜818 行目）、Avalonia の合成の大きさ・`ClipToBounds`・変換の原点がどれも `Bounds` から来る（`src/Avalonia.Base/Visual.Composition.cs` 137〜141・164 行目）のと同じく、1 つのノードの箱は 1 つにする）。layout の結果（`LayoutState.Rect`、子の位置と大きさ、スクロールできる範囲、ノードの layout の後の知らせ）は変えないので、子は layout の大きさの箱の中に並ぶ。前と等しい値なら何もせず、違えば Paint と HitTest の印と a11y の印を付け、layout の印は付けない（`SetTransform`・`SetClipOut` と同じ扱い）。幅か高さに NaN を渡した軸は layout の値のままで、両方 NaN なら描く大きさを外す（(g)）。外す口を別に持たずに NaN にしたのは、軸ごとの「置かない」を 1 つの口で言えるためで、WinUI と Avalonia の Width・Height が NaN を「layout が決める」とする慣習と同じである（Avalonia 12.1.4 `src/Avalonia.Base/Layout/Layoutable.cs` 79〜86 行目、WinUI `3f2cbed9` `dxaml/xcp/core/core/elements/framework.cpp` 30〜31 行目）。棒は長さの軸だけを書くので、横の太さが layout で変わっても（テーマ、密度、倍率）書き直さない。値は `NodeVisual.DrawnSize` の参照で持ち、最初の書き込みで 1 度だけ作るので、その後の書き込みは割り当てない。使うのはスクロールバーのつまみと目盛り付きの棒の影で（§13.1「スクロールの組」の「つまみは変形で動かす」）、公開の口は足さない。Flutter 3.47.8 のスクロールバーも、つまみの矩形を描く時に決め、描くのと押下の判定に同じ矩形を使う（`packages/flutter/lib/src/widgets/scrollbar.dart` 619・790〜818 行目）。実装（行 R14 の PR）で、`NodeDrawnSize` の参照の分だけ `NodeVisual` は 200 から 208 バイトになった（`WindowInputTests.Sizes_NodeAndLooks_StayWithinTheirBounds`）。描く段は、見た目を持つノードごとにこの参照を 1 度読む。測った値は `docs/benchmarks/r14-thumb-at-paint.md` にある
- **文字の色:** 文字の葉は、自分の色（`TextLeaf.Color`）があればそれで描き、無ければ、自分の解決した後の文字の色で描く。ノードの解決した後の文字の色は、自分の解決した後の `Foreground`（状態の `PaintStyle` を重ねた後）があればそれ、無ければ親の解決した後の文字の色である。`NodeProperties.Foreground` を遷移させる文字の葉は、自分の色も、変わる途中の値で描く（描く関数に渡す色も同じ）。文の中に置いた部品は、葉の自分の色を受け取らないので、途中の色も受け取らない（Issue #1969）。文字の葉の自分の色は `TextLeaf` に持ち、`NodeVisual` を作らない。一覧の 1 万行のように、行ごとに色を付けた文字の葉も、`NodeVisual`（V1c の後で約 170 バイト。V1b の欄の見積もり 104 に、上の 48 と、オブジェクトの頭の 16）を持たずに済む（PR #319 のレビュー）。根の親の値は黒（`Color.FromRgb(0x000000)`。V1b の `TextLeaf.Color` の既定と、Avalonia の `Foreground` の既定 `Brushes.Black` と同じ）。ポップアップ（§7.3）の根は窓の主の根の子ではないので、その親の値は、窓の根の包みが `WindowSurface.SetForeground(Color)` で知らせた色で、知らせる前は黒である（§13.1 の行 B6 の「Fluent のツールチップ」。Fluent v9 のポータルの土台がプロバイダーのクラスを持つのと同じ）。描画の段は、木を下りながらこの色を引数で渡す。行 TS1 で、文字のフォント・大きさ・行の高さも祖先の容器から受け継ぐ（§3.2「容器が渡す文字のスタイル」）。こちらは描く時に渡さず、値が変わった時に葉へ書いて layout の前に済ませる。大きさ・太さ・行の高さは整形と測る大きさを変えるので、描く時に決めては遅いからである。比べた 3 つとも、文字の色は親から子へ受け継がれる（Avalonia の `TextElement.ForegroundProperty` は `inherits: true`、`Avalonia.Controls/Documents/TextElement.cs` 73〜77 行目。GPUI の `text_color` は文字のスタイルとして子へ流れる、`gpui/src/elements/div.rs` 2386 行目の `with_text_style`。Flutter の `Text` は `DefaultTextStyle.of(context)` に自分のスタイルを重ねる、`widgets/text.dart` 717〜721 行目）。そのため、ボタンの Hovered の `Foreground` は、自分の色を持たない子の文字に効く。V1 は文字の色の受け継ぎで足りた（V1d の Grill。Flutter のボタンも、子の文字の色を `DefaultTextStyle` で変える、`material/button_style_button.dart` 601 行目）。自分の色を持つ子（アイコン）や、子の背景を親の状態で変える形は、行 P02d5 で `StateGroup` の口にした（GPUI の `group_hover`、`div.rs` 844〜860 行目。§2.13「親の状態に従う子の見た目」）。範囲を持つ文字の葉（§4.8、D9 の Grill）は、描画の範囲の境界でグリフの並びを分け、範囲ごとの色（無ければ上の葉の色）で描き、背景を文字の前に、装飾を文字の後に描く（行 T12）
- **setter の検査:** `SetOpacity` と、`PaintStyle` の `Opacity` は、0〜1 の数でなければ `ArgumentOutOfRangeException`（`PushOpacity` と同じ範囲）。`SetTransform` と `PaintStyle` の `Transform` は、要素が有限の数でなければ同じ例外（`PushTransform` と同じ）。描画の段では投げないように、受け取るときに確かめる。どの setter も、前と等しい値なら何もせず、違えば `ChangeKind.Color` で表示リストとヒット領域を作り直す。どちらもレイアウトを変えない（§2.13）
- **大きさ:** `UiNode` は `NodeInput?` の参照（8 バイト）と `PseudoState`（1 バイト）が増える。V1b の 560 バイトから、詰め物を含めて 576 バイト以下であることをテストで確かめる（`Unsafe.SizeOf<UiNode>()`）。`NodeVisual` は約 48 バイト大きくなる（見積もり: 不透明度 4、変換の `Matrix3x2?` 28、文字の色の `Color?` 8、`PseudoStyles` への参照 8）。見た目を持つノードだけが払う。Hovered と Pressed の値は `PseudoStyles` に分け、`SetHoveredStyle` か `SetPressedStyle` を呼んだノードだけが持つ。1 つ約 200 バイト（`PaintStyle?` 2 つで 1 つ約 100。`PaintStyle` は `Paint?` 24 が 2 つ、`Color?` 8、`float?` 8、`Matrix3x2?` 28 の 92 バイトに、詰め物と null の印が付く）。`NodeVisual` に直接持つと、背景を持つだけのノード（一覧の 1 万行など）も約 200 バイトずつ払い、1 万ノードで約 2 MB になる（PR #319 のレビュー）。大きさは実装で測り、テストで上限を確かめる。struct の `UiNode` と `PaintStyle` は `Unsafe.SizeOf` で、class の `NodeVisual` と `PseudoStyles` は 1 つ作ったときの割り当ての増え（`GC.GetAllocatedBytesForCurrentThread`）で測る。class に `Unsafe.SizeOf` を使うと、参照の 8 バイトが返るためである。`NodeInput` は、ハンドラ 1 つにつき一覧の 1 項目（種類・フェーズ・デリゲートの参照と、V1d で足す登録した Scope の `ScopeRef` 16 バイト。項目は 32 バイト）と、デリゲートの実体を持つ
- **フレームの合図を戻す時機:** `UiWindow.ClearFrameRequest` は、手順 1 の layout の pass の後に呼ぶ。pass が例外の後に戻した要求と、pass の回数の上限で残った要求は、それだけではフレームを頼まず、ほかの何かが頼んだ次のフレームで試す（§2.4.1 の「次の pass で試す」）。pass の前に戻すと、計測が投げ続ける葉が、毎フレーム描いて Present させ続ける（PR #313 のレビュー）。`WindowFrames.Resize` は、自分が今流すフレームのほかには、フレームを頼まない
- **文字の描き方:** `WindowFrames.TextRendering`（`TextRenderingParameters`）は、ウィンドウの文字の描き方（ClearType かグレースケールか、平滑化しないなら 2 値）を持ち、ウィンドウの値が変わったら設定し直す（T2 の `TextRenderingChanged`）。変わったら、次のフレームで木の全体を描き直す。文字の葉の行は、`DrawText` と同じく、2 値ならグリフの鍵に `Aliased` を入れ、整数の画素に置く
- **フレームの中身:** `WindowFrames.RunFrame` は、次の順に進む。effect は、batch を閉じたときに同期して流れ終わっている（§2.2）ので、フレームでは流さない
  1. layout の要求（`UiWindow.LayoutRoots`）があったかを覚えてから、`LayoutEngine.RunLayoutPass`
  2. 1 で覚えた layout の要求か、描画の印（`PaintUpdates`）があったかを見る。どちらも無ければ、ここで終える（下の「変わらないフレーム」）
  3. `PaintUpdates` を作業用の一覧と入れ替え、取り出したノードの Layout 以外の印を消す。これより後に付いた印（描く関数やグリフを解く処理の中の変更）は、空になった `PaintUpdates` に入り、`FrameNeeded` で次のフレームを頼む。印を Draw の後で消すと、その間に付いた印が、次のフレームを頼まないまま消える。すでに印のあったノードは一覧に積み直されない（`MarkSelfForPaint`）ので、その変更も消える（PR #309 のレビュー）
  4. `GlyphAtlas.BeginFrame`。§5.0.3 のとおり、これを呼ばないと、アトラスの場所はどれも追い出せず、入らないグリフを `TryGet` が断って描かれない。作り直さないフレームでは呼ばない（場所の使った記録を進めない）。ポップアップ（P02d、§7.3）があるときは、主のリストを作り直すフレームでだけ呼ぶ。ポップアップのリストだけを作り直したフレームでグリフが断られたら、次のフレームで主のリストを作り直す
  5. 表示リストを全体で作り直す（`Reset` と木のたどり、§5.0.1）。ポップアップ（P02d、§7.3）があれば、描画ルートごとに、自分の部分木に 1 の layout の要求か `PaintUpdates` の印があったルートのリストだけを作り直す。主のリストを作り直すフレームでは、ポップアップのリストもすべて作り直す（§7.3「表示リスト」）
  6. グリフをそろえる（`ResolveGlyphs`）。作り直したリストごとに行う
  7. `IRenderTarget.Draw`（主のリスト、ポップアップのリストを開いた順に）と `Present`
  8. `WindowInput.Rehit` を呼ぶ（§7「ポインタの入力」の「当て直し」、V1c）。5 でヒット領域を作り直したので、動かないポインタのホバーとカーソルを新しい領域に合わせる
- **変わらないフレーム:** 2 の条件に当たらないフレームでは、作り直しも Draw も Present もしない。比べた 3 つも、変わらないときは描き直さない。GPUI は dirty でないとき描き直さない。ただし、描いたのにまだ Present していない frame があるときと、入力が高い頻度で続くとき（`is_high_rate`）は、描かずに Present だけをする（`window.rs` 1880〜1906 行目の `needs_present`）。XylemUI は、描いたフレームはその場で Present するので、Present していない frame が残らない。Avalonia は dirty の矩形が空なら描かない（`ServerCompositionTarget.cs` 183〜189 行目）。Flutter は、印が無ければフレームを予約しない（`scheduler/binding.dart` 946〜958 行目）。Present しなかったフレームの後は、§2.11 の「Present しないフレーム」のとおり、待ちの上限で次の予約を回す。GPU のデバイスを作り直した後は、変わらないフレームでも 1 度描き直す必要がある（GPUI も復旧の後に `force_render` で描き直す）。これは、デバイス消失からの復帰の行 R1 で入れる（§5.0.2「デバイスの喪失からの復帰」の「描き直し」）
- **フレームを頼む合図:** 木は、印の無い状態から最初の印（layout の要求か `PaintUpdates`）が付いたときに、`FrameNeeded` を 1 回呼ぶ。`WindowFrames` はそれを登録して `IFrameScheduler.RequestFrame` を呼ぶ。フレームの中で付いた印は、次のフレームを頼む。Flutter の `requestVisualUpdate` から `scheduleFrame`（予約済みなら何もしない、`scheduler/binding.dart` 946〜958 行目）と同じ形である
- **同期リサイズ:** `WM_SIZE` の同期描画（§2.11.1、`Win32Window.SynchronousRender`）は、`IRenderTarget` の大きさを変えた後に `WindowFrames.Resize` を呼ぶ。`Resize` は `Invalidation.NotifyWindowResized` で根に新しい大きさを渡し、`RunFrame` と同じ処理をその場で行う。リサイズの間も別の経路を作らない
- **確かめ方:** WARP の画素を CPU の基準と比べる（R4a と同じ）。場面は、箱（影・背景・角丸・枠線）と文字の葉の木、描く順（重なる兄弟と、子と枠線）、`Hidden` の部分木、描く関数（絶対座標の箱を受け取ること）である。枠線の幅は、layout が `LayoutState.Rect` を書くすべての経路（Block・Flex・葉・絶対配置・L7 で前回の置き場所を使い回す経路・根）で、その経路が使った幅を一緒に書く。% の枠線を、根・普通の子・絶対配置の子・親の幅が未定の子で描き、layout が置いた中身の位置と合うことを確かめる。書き忘れた経路があれば、この場面が落ちる（PR #309 の再レビュー）。変わらないフレームの Present の回数は 0。変わるフレーム（色の変更、文字の変更、リサイズ）と変わらないフレームの割り当ては 0。費用は、`frames` と同じ場面（1,000 個の矩形と文字）を木で作り、表示リストを直接書く今の場面と、描画の段の時間を比べる。差は CPU のプロファイルで説明する

**切り抜きの横にはみ出す字（行 T25、[Issue #2150](https://github.com/YUKIKEDA/XylemUI/issues/2150)）:** 文字の 1 行を書く時、切り抜きの矩形の左か右に完全に外れる字は、表示リストに書かず、アトラスも引かない。折り返さないコードの欄や 1 行の入力欄では、1 行が見える幅の何十倍にもなるためである。見える絵は変わらない。

- **行をまとまりで見る（作り手の選択）:** 256 字以上の行を 64 字ずつのまとまりに分け、それぞれの始まりの位置と、まとまりの字が届く左右の端を、行の組みと一緒に覚える。描く時は端だけを比べ、切り抜きに届くまとまりの間だけをたどる。1 字ずつ比べる形も試したが、見えない字を全部たどる分が残り、N100 の PC で、10,000 字の行が約 40 行ある画面の描き直しに 14.2 ms かかった（同じ回の、省かない形は 36.5 ms。別の回で比べた、まとまりの形は 0.4 ms、省かない形は 41.3 ms。版と測り方は [PR #2265](https://github.com/YUKIKEDA/XylemUI/pull/2265) の Measurements）。256 字より短い行は、そのまま全部を描く。短い行の描画に、字ごとの比べを足さないためである
- **まとまりの端:** 字の原点から、フォントの `head` の表の箱（全部の字を覆う `xMin`〜`xMax`）に 1 em を足した幅までと、字の送り幅。表の箱より外まで届く字があるフォントもありうるので、まとまりを作る時に、字ごとに 1 回だけ字の箱（HarfBuzz の `hb_font_get_glyph_extents`）を読み、はみ出す分だけそのフォントの幅を広げる。読んだ字はフォントごとに 1 ビットで覚える。1 em は、重ねた色の層のように、字の箱に出ない分のためである。比べる時は、画素への丸めと縁の滑らかさに 2 画素、足し算の丸めに 1 画素の余りを取る。箱の無いフォントの字があるまとまりと、字の箱を読めない字があるフォントのまとまりは、省かない
- **字の位置:** 行の始まりから足した位置で決める。どのまとまりから描いても、字は同じ場所に出る
- **右から左の文字（§4.2）:** まとまりは、文の順でなく、描く順に並べた字で作る。位置も、行の左の端でなく、最初に描く字から測る。右から左の行では、行末の空白が左の端の外へ出るためである
- **範囲の背景と選択の背景:** 同じまとまりの間だけをたどる。下線などの飾りは、破線の始まりが変わらないように行の全部をたどり、影も省かない。飾りの無い文字は、飾りのためには行をたどらない
- **変換の中:** 切り抜きの矩形を、文字を置く座標へ戻した範囲で比べる。回した文字では広めになるが、見える字は省かない
- **上流:** GPUI は、フォントの箱の大きさの矩形を字ごとに作り、切り抜きと重なる字だけを描く（`crates/gpui/src/text_system/line.rs` 726〜732 行目）。箱の大きさだけを使い、原点より左へ出る分は見ない。Skia は、文字の並びの大きさを、字の位置の範囲に `head` の表の箱を足して決め、余りも字ごとの確かめも足さない（`src/core/SkTextBlob.cpp` 325〜385 行目の `ConservativeRunBounds`）。XylemUI は、左と右を分けて見て、字の箱も確かめる
- **角丸の切り抜きと、パスの切り抜き:** 省く判断には使わない。その外側にある矩形の切り抜きだけを使う
- **縦:** 行 T27 が、行の単位で見る（次の項）

**切り抜きの外の行（行 T27、[Issue #2291](https://github.com/YUKIKEDA/XylemUI/issues/2291)）:** 文字の 1 行が描く物のすべてが切り抜きの外に出る時、その行は、表示リストに書かず、アトラスも引かない。予定表の週の表示や、長い文章を全部持ってスクロールする画面で効く。仮想化した一覧とコードの欄は、見える行だけを描くので、もとから無駄がない。見える絵は変わらない。

- **文字の葉ごとに、先に見る（作り手の選択）:** 文字の葉は、自分の文字が箱からどれだけはみ出して描くかを、整数の画素へ切り上げた 1 バイト（`TextLeaf.Overhang`）で覚える。描画の段は、葉の箱をこの分だけ広げて切り抜きと比べ、外なら、文字の色、整形の結果、行の組みを読まずに、その葉の文字を飛ばす。行ごとに見るだけの形は、予定表（Fluent）のなぞりで同じ数の字を省いても 936 µs で、箱で先に見る試作は 599 µs だった（N100 の PC）。差は、外に出た文字のデータを読む時間と見ている（推測。キャッシュの外れは測っていない）
  - はみ出す分は、葉の箱が初めて切り抜きの外に出た時に、次の「行が描く物の届く範囲」から求める。layout が葉を確定した時、揃え方、範囲（下線や影）、葉の影が変わった時に捨てる。画面の倍率には依らない論理の値である。祖先から受ける影と、変化の途中の影は、文字が変わらなくても変わるので、覚えずに、比べる時に足す
  - 253 画素を超える葉は、外に出ても飛ばさない。とても大きい字（高さのある箱のフォントで 90 画素ほどから。計算）か、遠くへ落とす影の時だけである
  - Debug では、文字を描くたびに求め直し、覚えた値より増えていれば止める。捨て忘れを、テストで見つけるためである
- **行ごとに、2 段で比べる（作り手の選択）:** 葉の一部が切り抜きに重なる時は、行ごとに見る。先に、行の箱（行の幅と行の高さ）を切り抜きと比べる。重なれば、そのまま描く。外に出た時だけ、行が描く物の届く範囲を足して、もう 1 度比べる。切り抜きの中の行が払うのは、初めの比べ（大小の比較 4 つまで）と、葉ごとに 1 回の切り抜きの範囲の計算だけである
- **行が描く物の届く範囲:** 次を足した範囲で、大きめに取る。行の箱からはみ出す分を、葉の全部の行と 4 つの向きのうち最も大きい 1 つの値にし、同じく 1 バイト（`TextLeaf.LineOverhang`）で葉に覚える。行が初めて切り抜きの外に出た時に 1 度だけ求め、行の組みか見た目が変わると捨てる。別の物を作らないので、描画の段の割り当ては 0 バイトのままである
  - 字の絵: 上の項と同じ、フォントの `head` の表の箱に 1 em を足し、はみ出す字の箱で広げた幅を、上下左右に使う。字の位置のずれと、行の終わりの空白も数える。右から左の行（§4.2）では、その空白が行の左の端の外へ出るので、行の左の端でなく、最初に描く字から数える
  - 下線、上線、取り消し線: フォントの言う位置のうち基準線から最も遠い物に、太さの 1.5 倍（波線の高さ）と、二重線の間を足す
  - 影: 最も遠いずれに、ぼかしの半径の 2 倍（標準偏差の 4 倍）を足す。影の絵は標準偏差の 3 倍で終わる
  - 範囲の背景と選択の背景: 行の箱を縦には出ず、横は字の位置で終わる
- **変換の中、角丸の切り抜き、余り:** 上の項と同じ。切り抜きの矩形を、文字を置く座標へ戻して比べる
- **変わらない物:** 省くのは文字だけである。箱、背景、ヒット領域、支援技術の木、フォーカスは、外に出ても今までどおりである。アプリの描く関数も、外に出たノードで今までどおり呼ぶ。その中で描いた文字にも、同じ決まりが効く
- **字をアトラスに作る時:** 見えていない行の字は、見えるフレームで初めてアトラスに作る。最初のフレームが払っていた分が、スクロールして行が見えたフレームへ移る
- **箱と部分木:** この行では省かない。箱だけも省く形は、試作では予定表の描画の段に 5 % までの差しか付けなかった。部分木を丸ごと飛ばす形は、さらに減らせるが、影、あふれた子、変換、アプリの描く関数のように、箱の外へ描く物の範囲を部分木ごとに覚える仕組みが要る。行 R16 に分ける
- **上流:** GPUI は、図形 1 つごとに、外接の矩形が切り抜きと交わらなければ捨てる（`crates/gpui/src/scene.rs` 86〜95 行目）。Flutter 3.47.8 は、文字の描画の命令ごとに、外接の矩形が切り抜きと交わらなければ積まない（`display_list/dl_builder.cc` の `drawText`、1831 行目）。Avalonia 12.1.4 は、ノードごとに部分木の境界を覚えて飛ばす（`ServerCompositionVisual.Update.cs` の `FinalizeSubtreeBounds`、`ServerCompositionVisual.Render.cs` 84〜87 行目）

### 5.0.1 レンダリング更新方式：全体線形再構築

**決め直し（D16 の Grill でオーナーが決定、Issue #629）:** この節の契約は保つ。理由は、比べた 3 つのソースと、測った数字に書き直した。前の理由のうち、「CPU 側の差分パッチは過剰設計」「コード量が増える」は手間の理由で、「線形書き出しは 0.1〜0.3 ms で差分追跡を下回る」は測っていない仮説だったので、消した。

**比べた 3 つ（Windows）:**

| | 変わらない部分の CPU の描き直し | GPU の描画 | Present |
| --- | --- | --- | --- |
| Flutter 3.47.8 | 省く | 全画面 | 全画面 |
| Avalonia 12.1.4 | 省く | dirty rect だけ（保持した層へ） | 全画面 |
| GPUI（zed v1.25.3） | 一部省く | 全画面 | 全画面 |
| XylemUI | 省かない | 全画面 | 全画面 |

- **Flutter:** 汚れた `RepaintBoundary` の部分木だけを記録し直し、ほかの層はそのまま渡す（`packages/flutter/lib/src/rendering/object.dart` 275・3358 行目、`layer.dart` 707〜708 行目の `addRetained`）。一覧の子は既定で境界になる（`widgets/scroll_delegate.dart` 369・561 行目）。エンジンの部分描画は既定で切れていて（`engine/src/flutter/flow/surface_frame.h` 41 行目）、Windows の embedder には有効にするコードが無い。部分描画には、大きな resolve テクスチャと最後の転送の費用があると書いている（`flow/compositor_context.cc` 199〜211 行目）。部分木をテクスチャに取っておく raster cache は、Impeller では切られている（`shell/gpu/gpu_surface_metal_impeller.mm` 372〜374 行目）。
- **Avalonia:** dirty rect で切り抜き、交わらない部分木を飛ばす（`src/Avalonia.Base/Rendering/Composition/Server/ServerCompositionVisual/ServerCompositionVisual.Render.cs` 40・86 行目）。全画面の層を保持し、汚れた所だけそこへ描いてから、層の全体を転送する（`ServerCompositionTarget.cs` 198〜201・259〜270 行目）。Present は全画面（`src/Windows/Avalonia.Win32/DirectX/DxgiRenderTarget.cs` 139 行目）。`Present1` は宣言だけで、呼ぶ所が無い。部分木のテクスチャは、アプリが明示する `BitmapCache`。
- **GPUI:** 汚れたフレームは Scene を空にして作り直す（`crates/gpui/src/window.rs` 3513〜3514 行目）。汚れていないビューは、前のフレームのプリミティブを複製して入れ直す（`view.rs` 530〜538 行目、`scene.rs` 141〜149 行目）。レンダラは毎フレーム全体を消して描く（`crates/gpui_windows/src/directx_renderer.rs` 224・251 行目）。

**測った形（Issue #629 の spike）:** `frames 600` の `--tree`・`--tree --list for`・`--shapes` で、GPU の時間（Draw を囲む timestamp query、ms、3 巡の中央値）を比べた。dirty は、描き直す矩形が画面に占める割合である。

| 形 | dirty | `--tree` | `--tree --list for` | `--shapes` |
| --- | --- | --- | --- | --- |
| 今の形（`FLIP_DISCARD`、全画面を描く） | 100 % | 0.074 | 0.210 | 0.736 |
| `FLIP_SEQUENTIAL` に替えるだけ | 100 % | 0.073 | 0.209 | 0.736 |
| 全画面を描き、`Present1` に dirty rect を渡す | 1 % | 0.073 | 0.212 | 0.736 |
| バックバッファに dirty rect だけを描き、`Present1` に dirty rect を渡す | 1 % | 0.011 | 0.100 | 0.035 |
| 同上 | 25 % | 0.021 | 0.119 | 0.234 |
| 保持したテクスチャに dirty rect だけを描き、全体を転送する | 1 % | 0.126 | 0.246 | 0.203 |
| 同上 | 25 % | 0.135 | 0.268 | 0.374 |
| 同上 | 100 % | 0.137 | 0.282 | 0.809 |

- **保持したテクスチャの形（Avalonia の形）は採らない。** 全体の転送が毎フレーム約 0.05〜0.07 ms 乗り、軽い場面では dirty が 1 % でも今の形より長い。重い場面で短くなる分も、下の形のほうが大きい。
- **全画面を描いて `Present1` に dirty rect を渡す形は採らない。** GPU の時間は変わらず、Present の呼び出しが約 0.01 ms 長い。DWM の側の費用は測っていない。
- **バックバッファに dirty rect だけを描く形は、行 R7 で決める。** GPU の時間は 3 つの場面とも短い。ただし、決め手になる 2 つを測れていない。汚れていない所を DXGI が `Present1` の中で前のフレームから写す処理の GPU の時間（上の表に入っていない）と、`FLIP_SEQUENTIAL` に替えたときの、覆われた窓での表示の遅れ（§11.3、R3）である。`FLIP_DISCARD` は部分 Present に使えない（Microsoft Learn の `DXGI_SWAP_EFFECT`）。
- 前の版の「ダーティ領域だけシザー描画するとフリッカーする」は、前のフレームを持ち越さない形（`FLIP_DISCARD` のバックバッファに直に描く形）にだけ当たる。`FLIP_SEQUENTIAL` と `Present1` の dirty rect なら、汚れていない所はランタイムが写す（Microsoft Learn「Flip model, dirty rectangles, scrolled areas」）。

**変わらない部分木の CPU の描き直し（行 R6）:** 比べた 3 つは省き、XylemUI だけが全部たどる。今の値は予算の内側である（表示リストの段は、1 万行を `For` で全部描いて 0.47〜0.56 ms、`VirtualFor` で 0.012〜0.013 ms、§11.3 の予算は 1.0 ms 未満。`docs/benchmarks/p02e.md`）。前のフレームの表示リストの範囲を写して、変わらない部分木をたどらない形（Flutter の `RepaintBoundary`、GPUI の `reuse_paint`）を、行 R6 で、写す形と全部書く形を測ってから決める。

**部分木をテクスチャに取っておく仕組み（行 R8、v1.x）:** アプリが明示する形（Avalonia の `BitmapCache`）と自動の形（Flutter の raster cache。Impeller では切られている）を、行 R8 で測って決める。層の土台は §5.0「描く語彙とオフスクリーンの層」にあり、層 1 つの GPU の費用（行 Q4）の後に載せる。

**変化の無いウィンドウ（要件 9 のバッテリー消費の受け入れ）:** 変化の無いウィンドウは、フレームを回さず、描かず、Present しない（§11.3）。ワット数の予算は持たない。比べた 3 つのどれも数字を持たず、基準にできる値が無いためである。Flutter の embedder の API は、部分描画の目的にエネルギー消費を挙げている（`shell/platform/embedder/embedder.h` 790〜802 行目）。

**v1の契約:** dirty が存在するフレームでは DisplayList・頂点バッファを全体リニアに生成・アップロードする。DamageRegion はフレームスキップ判定と任意の OS DirtyRect 通知にだけ使う。GPU 描画と Present は画面全体。画面への描画は 1 パスを基本とし、層（§5.0「描く語彙とオフスクリーンの層」）が要るときだけ、中間のテクスチャへの描画を挟む。Fine-grained reactive（§2.1）は UI 状態と Layout の範囲限定であり、Paint は v1 では coarse のままにする。この契約は、行 R6（CPU の描き直し）と行 R7（dirty rect だけの描画）が決まるまで保つ。

DisplayList は再利用バッファに書く。配列は解放せず使用済み長さだけリセットする。定常状態は allocation-free（Gen0 回収を起こさない）。容量不足のときだけその場で grow（`Array.Resize`）し、以降のフレームは拡張後の容量を再利用する。固定容量で打ち切らない。打ち切ると、黙って誤ったフレームを描き、ヒット領域も落とすためである（D3 の Grill、Issue #441）。比べた相手も、どれも広げる（Flutter の `engine/src/flutter/display_list/dl_storage.cc` 33〜58 行目、Skia の `src/core/SkRecord.cpp` 19〜22 行目、GPUI の `crates/gpui/src/scene.rs` 41〜52 行目、Avalonia の `RenderDataWriter.cs` 21〜26 行目）。GPU のバッファは、GPUI と同じく上限を置き、超えたら診断に知らせる（GPUI は 256 MB、`crates/gpui_windows/src/directx_renderer.rs` 30・1130〜1160 行目）。行 R1 で入れる（§5.0.2「デバイスの喪失からの復帰」の「インスタンスのバッファの上限」）。

**S7（C# 版で検証済み、Issue #34）:** 設計の `DisplayListBuffer` は公開の `DisplayList`（Core）になった。レンダラは別のアセンブリなので、読み出し（`DisplayListReader`）と書き込み（`FillRect`）は public で、ストリームの配列は internal。S7 のコマンドは FillRect だけで、ストリームは `Commands`・`Rects`・`Colors` の 3 つ（他の種類とストリームはそれぞれの行で足す）。どのストリームもコマンドの配列と一緒に 2 倍に伸ばすので、書き込みの検査は 1 回で済む。読み出しは、読まずに次へ進む・種類の違う読み出し・終わりに残ったデータを不変条件違反にする。頂点データは中間の配列を作らず、`Map(WRITE_DISCARD)` した頂点バッファを `Span<QuadInstance>` として直接書く（`QuadInstance` は矩形と色だけ。角丸とボーダーは V1）。定常状態のフレーム（DisplayList の書き込み → アップロード → 描画 → Present）はアロケーション 0（1,000 矩形、100 フレーム）。NativeAOT・ハードウェアで 1,000 矩形のフレームの CPU 時間は、DisplayList の書き込み 6 µs、`Draw`（読み出し・アップロード・発行）15〜17 µs、`Present` 52〜61 µs（中央値、3 回）

**S8b（C# 版で検証済み、Issue #51）:** GlyphRun を足した。ストリームは、コマンドごとの `RunLengths`（グリフの数。色は `Colors` に 1 つ）と、グリフの `Glyphs` の 2 つ。グリフは `GlyphInstance`（画面上の位置と大きさ、アトラスのページとその中の位置。どれも整数の画素）の 1 本の配列にした。上の設計のように属性ごとの配列に分けないのは、レンダラがグリフ 1 つの全部の値を一緒に読むためである。T4 で測ると、40 行の画面の 2,947 グリフで、書き込みとインスタンスへの変換は、1 本の配列で 1 グリフ 3.0 ns、属性ごとの 7 本の配列で 4.6〜4.8 ns（範囲は重ならない）だった。どちらも `DrawText` 全体（145 ns）の 2〜3 % である（`docs/benchmarks/t4-glyphs.md`）。入れ子の配列は置かない点は設計のまま。グリフのストリームはコマンドとは別に伸びる。`DisplayList.DrawText` は、シェーピングの結果をアトラスに入れながら（§5.0.3）ペンの位置に並べる。ペンはフォント単位で進め、グリフごとに 1 回だけ画素に換算して丸めるので、丸めの誤差は行に沿って溜まらない。インクのないグリフはペンを進めるだけで、アトラスのプロットより大きいグリフは描かない（行 T3 で、輪郭の図形として描く。§5.0.3「プロットより大きい文字」）。Core は Text を参照する（テキストのノードもシェーピングするため、§4.3）。D3D11 は矩形とグリフを同じ `QuadInstance` の 1 回の描画で描くので、DisplayList の順がそのまま塗る順になる。グリフの画素は、アトラスのテクセルを `Load` で 1 対 1 に読み、カバレッジを色のアルファに掛ける。合成は premultiplied の over（`ONE, INV_SRC_ALPHA`）で、矩形の透過もこれで合成する。WARP の readback で、各グリフの箱とその周り 1 画素が、CPU でアトラスのカバレッジから合成した画像と各チャネル 1 以内で一致した（不透明と、アルファ 128 の色）。定常状態のフレーム（アトラスのフレーム開始 → 矩形 100 個と 10 行のテキスト → アップロード → 描画 → Present）はアロケーション 0（100 フレーム）。NativeAOT・ハードウェアの HelloWindow（1,000 矩形と 22 文字のテキスト 1 行）は単一の exe（3.2 MB）として動き、フレームの CPU 時間は DisplayList の書き込み 22〜28 µs、`Draw` 16〜24 µs、`Present` 52〜80 µs（中央値、3 回）だった。テキストを除くと書き込みは 7 µs（S7 の 6 µs と同じ）なので、1 行目のテキストは約 15 µs かかる。同じフレームに 2 行目を足すと 2〜6 µs 増えるだけで、HelloText で 1,000 回続けた更新は 1.35 µs なので、フレームの最初の呼び出しはキャッシュが冷えているために遅いと推定する（未確認）。T2 で、グリフの並びごとのカバレッジの種類のストリーム（`RunCoverages`）を足した。ClearType の並びは別のブレンドの状態で描くので、レンダラはブレンドの状態が変わる所でだけ描画を分ける（§5.0.3「ClearType」）。

**S7（MoonBit 版の到達点、参考）:** `DisplayListBuffer` の `Reset` は `UsedCommands` だけ戻し、2フレーム目は既存スロットを上書きした。FillRect を単色 quad（三角形2枚）として D3D11 で Present できた。画素はバックバッファ readback で確認した（目視に依存しない）。clean フレームは Present しない。`ResizeBuffers` は RTV 解放 → ResizeBuffers → RTV 再生成の順で、その後も Present できた。Glyph は S8。SDF 角丸は V1 以降。Frame-in-flight プールは 1 スロットで足りた。MoonBit 版では矩形を little-endian の `Bytes` へ手動でパックしていたが、C# 版では下記のとおり unmanaged struct 配列をそのまま転送する。

GPU が前フレームを読んでいる間に次フレームを書くため、概念上の「ダブルバッファ」ではなく **Frame-in-flight resource pool** を使う。バッファ A/B の交互だけでは、GPU が 2 フレーム以上遅延すると未完了バッファを再利用してしまう。

```csharp
internal sealed class FrameResource
{
    public required DisplayListBuffer DisplayList;
    public required GpuBuffer VertexBuffer;
    public required GpuBuffer UploadBuffer;
    public IGpuSync? GpuSync;              // §5.0.2。完了するまでこのスロットは再利用しない
}

internal sealed class FrameResourcePool
{
    private readonly List<FrameResource> _slots;  // 初期 2〜3。不足時は GPU 完了待ち、またはスロット追加
}
```

空きスロットは `GpuSync` 完了後にだけ返す。§5.0.2 の `CpuRefCount` / `GpuRefCount` と同じ寿命契約である。

**DisplayListBuffer** は SoA の再利用配列である。

```csharp
internal sealed class DisplayListBuffer
{
    // すべて毎フレーム Used* をリセットして使い回す。不足時のみ grow
    internal CommandTag[] Commands = new CommandTag[1024];  // タグのみの配列（種別の列）
    internal float[] Rects = new float[4096];               // x, y, w, h をフラットに詰める
    internal uint[] Colors = new uint[1024];                 // RGBAパック値
    internal float[] Radii = new float[4096];                // 角丸情報(CornerRadii、非一様対応込み)
    internal float[] Borders = new float[1024];              // Border(幅・色)
    internal float[] Transforms = new float[1024];           // Matrix3x2 の6要素
    internal ImageHandle[] Images = new ImageHandle[64];
    // GlyphInstance も SoA。入れ子の配列は置かない
    internal uint[] GlyphIds = new uint[8192];
    internal float[] GlyphX = new float[8192];
    internal float[] GlyphY = new float[8192];
    internal float[] GlyphU = new float[8192];               // アトラス UV
    internal float[] GlyphV = new float[8192];
    internal int[] GlyphRunStarts = new int[256];            // 各 GlyphRun の Glyph* 配列上の開始オフセット
    internal int[] GlyphRunCounts = new int[256];
    internal int UsedCommands;
    internal int UsedGlyphs;

    public void Reset()
    {
        UsedCommands = 0;
        UsedGlyphs = 0;
    }
}

internal enum CommandTag : byte { FillRect, Image, GlyphRun, ClipRect, ClipRoundedRect, Transform, Opacity }

internal struct DisplayListWriter
{
    private readonly DisplayListBuffer _buf;
    // 各 SoA ストリームの書き込みカーソル。CommandTag ごとの消費量は固定
}

internal ref struct DisplayListReader
{
    private readonly DisplayListBuffer _buf;
    private int _cmd, _rect, _color, _radii, _border, _transform, _image, _glyph;
}
```

`PaintCommand` の record（§5.0 冒頭）は論理表現。GPU へ送る実体は `DisplayListBuffer`。エンコード/デコードは `DisplayListWriter` / `DisplayListReader` だけが行う。タグごとのストリーム消費量:

```text
FillRect          → Rects×4, Colors×1, Radii×4, Borders（あれば）
ClipRect          → Rects×4
ClipRoundedRect   → Rects×4, Radii×4
Transform         → Transforms×6
Opacity           → Colors×1（alpha）
GlyphRun          → Rects×4, Colors×1, GlyphRunStarts/Counts, Glyph* を count 個
Image             → Rects×4, Images×1
```

Reader のカーソルが `Used*` を超える、または終端で余りが出るのはエンコードバグであり、debug assert する。Writer は容量不足時に対象配列を grow してから書く。

**頂点データのアップロード（C# 版）:** Renderer は `DisplayListReader` で読みながら、頂点（インスタンス）データを `[StructLayout(LayoutKind.Sequential)]` の unmanaged struct 配列に書き出す。GPU への転送は `MemoryMarshal.AsBytes(span)` でバイト列として見て、マップしたアップロードバッファへ `CopyTo` する。中間のバイト配列は作らない。

```csharp
[StructLayout(LayoutKind.Sequential)]
internal struct QuadInstance
{
    public Vector4 Rect;        // x, y, w, h（ピクセルスナップ済み、§6.1.1）
    public Vector4 Radii;
    public uint FillColor;
    public uint BorderColor;
    public Vector4 BorderWidths;
}

// 転送: QuadInstance[] → Span<byte> → マップしたバッファ
// MemoryMarshal.AsBytes(instances.AsSpan(0, count)).CopyTo(mappedSpan);
```

**v2拡張点の明記**: v1の全体線形再構築は現時点で最も安全な選択だが、将来的に「10万ノード＋カーソル点滅1個」のような局所変化のみのケースで非効率になりうる。将来的な部分再構築（Retained DisplayList、サブツリー単位のキャッシュ）への拡張点として、`NodeVersions`（§11.5.2、すべてのノードが持つ）に `PaintVersion`/`SubtreeVersion`（§11.5.2の`NodeVersions`と連動）を持たせておき、v2でサブツリー単位のDisplayListキャッシュを追加する余地を残す。v1では参照しない（実装しない）が、型としては予約しておく。

### 5.0.2 GPUリソースのライフタイム管理

`ImageHandle`の裏にはCPU画像・GPUテクスチャ・サンプラー・アップロード状態・参照カウントがあり（画像の形式・キャッシュ・テクスチャは §5.0.4）、グリフアトラスも「ラスタライズ→アトラス割当→テクスチャアップロード→エビクション」というライフサイクルを持つ。特にグリフアトラスはGUIの性能の中心的なボトルネックになりやすく、この管理を欠いたまま実装するのは危険である。

```csharp
internal sealed class ResourceManager
{
    public required TextureCache Images;
    public required GlyphAtlas GlyphAtlas;
    public required BufferPool Buffers;
    public required FrameResourcePool Frames;    // §5.0.1。GPU completion 後にだけスロット再利用
    public required ShaderCache Shaders;
    public required PipelineCache Pipelines;
}

internal sealed class GlyphAtlas
{
    public readonly Dictionary<GlyphKey, AtlasRegion> Allocations = new();  // グリフ→アトラス内の割当領域
    public readonly List<Rect> DirtyRegions = new();                        // 今フレームで新規ラスタライズされた領域(§5.0.3で使用)
    public required IEvictionPolicy EvictionPolicy;                         // ページ + プロット単位の LRU（下記）。                         // アトラス容量超過時の追い出し方針(LRU等)
}
```

**GPUリソースのフェンスベース状態遷移**: 「リソースを誰が持つか」だけでなく「いつ安全に解放できるか」という寿命契約が必要である。例えばフレーム$N$で`DisplayList`が参照した`ImageHandle`のテクスチャを、フレーム$N+1$で即座に解放すると、GPUがまだフレーム$N$の描画コマンドを実行中の場合にuse-after-freeになる。GPUの実行はCPUの発行から非同期に遅延するため、CPU側の「もう参照していない」という判断と、GPU側の「まだ使用中」という実態がズレる。

GPU リソースの解放を `IDisposable` の `Dispose` やファイナライザで即座に行ってはならない。`Dispose` は「CPU 側の論理参照を手放す」意味に限り、実際の破棄は下記の状態機械に委ねる。

リソースにGPUタイムライン（フェンス）と連動した明示的な状態機械を持たせる。

```text
Created → Uploaded → InFlight(frame N) → Retired → Destroyed
```

```csharp
internal enum ResourceState : byte { Created, Uploaded, InFlight, Retired, Destroyed }

// GPU の完了通知を抽象化する。各バックエンドが実装する
internal interface IGpuSync
{
    bool IsCompleted { get; }
}
// 実装例:
//   D3D11EventQuerySync  — D3D11.0: ID3D11Query(D3D11_QUERY_EVENT)。v1 の必須経路
//   D3D11FenceSync       — D3D11.3+: ID3D11Fence。任意の最適化
//   MetalCompletionSync  — MTLCommandBuffer の completed handler
//   WgpuSubmissionSync   — wgpu の queue submission 完了通知

internal sealed class TrackedGpuResource
{
    public ResourceState State;
    public FrameId InFlightFrame;   // State == InFlight のときのみ有効
    public uint CpuRefCount;        // ImageHandle・アトラス使用者などCPU側の論理参照
    public uint GpuRefCount;        // 未完了フレームからの in-flight 参照。GpuSync 完了で減算
    public IGpuSync? GpuSync;
}

internal void Release(TrackedGpuResource resource)
{
    // CpuRefCount が 0 になっても即 Destroy しない。
    // フレーム送出時に InFlight(N) へ遷移させ GpuRefCount を立て、
    // GpuSync が完了して GpuRefCount==0 かつ CpuRefCount==0 のときだけ Retired→Destroyed。
}
```

MoonBit 版の `ManagedResource` は、C# では「マネージドリソース」と紛らわしいため `TrackedGpuResource` と呼ぶ。

**論理参照とGPU in-flight参照は別物**: `ImageHandle`が誰からも参照されなくなったこと（`CpuRefCount == 0`）と、GPUがそのテクスチャを使い終わったこと（`GpuRefCount == 0`）を混同しない。Destroyの必要十分条件は両方ゼロ、かつ`Retired`であること。

**D3D11 では明示的な同期は要らない（S8b の Grill でオーナーが決定）:** D3D11 のランタイムは、GPU が使用中のリソースへの書き込み（`UpdateSubresource`、`Map(WRITE_DISCARD)`）の順序と、`Release` したリソースの寿命（GPU が使い終わるまで実体を残す）を保証する。したがって D3D11 バックエンドは `IGpuSync` も FrameResourcePool も持たない。S8b で、描画に使っているアトラスを同じフレームの後や次のフレームで更新しても画素が正しいことを確かめる。明示的な同期が要るのは、完了をアプリが管理する Metal と wgpu で、`IGpuSync` と FrameResourcePool は最初に要る P04（wgpu）で作る。以前の「D3D11.0 は `D3D11_QUERY_EVENT` を必須経路とする」は取り消す。

**S8b（C# 版で検証済み、Issue #51）:** 確かめた。フレーム 1 で読んだアトラスの領域を、フレーム 2 の追い出しで別のグリフに書き換え、フレーム 1 の後に記録した back buffer の写しを後から読むと、フレーム 1 の画素は書き換える前のカバレッジのままだった（WARP）。こちらでフェンスは使っていない。

Metal / wgpu のバックエンド（§5.2）は`IGpuSync`を実装する責務を負う。バッファプール（`BufferPool`）・テクスチャキャッシュ・グリフアトラスのエビクションは、いずれもこの状態機械を経由してのみリソースを実際に破棄する。

#### デバイスの喪失からの復帰（行 R1、Issue #1583）

グラフィックドライバーの更新、GPU のリセット（TDR）、ハング、GPU の切り替えで D3D11 のデバイスが失われた時に、デバイスと GPU の資源を作り直し、窓を描き直して続ける。

**今の振る舞い（行 R1 の前）:**

- `HResults.IsDeviceLost` は、`DXGI_ERROR_DEVICE_REMOVED`・`DEVICE_RESET`・`DEVICE_HUNG`・`DRIVER_INTERNAL_ERROR` を `GpuDeviceLostException` にする。`Present`、`ResizeBuffers`、資源の作成などが投げる。
- 投げた例外は `Win32FrameScheduler.RunFrame` の catch が `ErrorReporting` に渡すので、アプリは落ちない。しかし作り直す所が無い。窓は黒いまま、または古い絵のままになり、フレームを頼むたびに同じ例外が報告される。
- `Resize` は `_renderTarget->Release()` を無条件に呼んでから `ResizeBuffers` を呼ぶ。失敗したレンダラは描き先を持たないまま残り、その後の `Draw` は `InvalidOperationException` を投げ続ける（§5.2「失敗の後の後始末」）。
- 何も描かずに止まっている窓は、次の入力が来るまで喪失に気づかない。

決まったことは、2026-12-22 のオーナーの決定 4 つである（[Issue #1583 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7955847832)）。

- 画像は、元の読み込み元からデコードし直す。
- 作り直しは 0.35 秒待ってから 5 回まで試し、だめなら WARP に切り替える。ドライバーの内部エラーなどが 10 秒以内の間隔で続いて 5 回を超えた時も、WARP にする。WARP でも描けなければ、エラーを知らせてアプリを例外で終える。
- WARP に切り替わった後に GPU がまた使えるようになったら、自動で戻す。何度も使えなくなって WARP にした時は戻さない。
- インスタンスのバッファの上限（256 MB の予定）を超えたフレームは、描かずに前の絵を残し、エラーとして知らせる。

2026-12-23 に、オーナーがさらに 4 つを推奨のとおりに決めた（[Issue #1583 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7957604414)）。`useWarp` の時は戻さないこと、画像をデコードし直す間は読み込み中の見た目にすること、アニメーションを最初のフレームから再生し直すこと、戻れたことはアプリに知らせず Trace に書くことである。

2026-12-23 に、オーナーがさらに 3 つを決めた（[コメント 7958598921](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958598921)）。WARP の上で喪失が前の喪失から 10 秒以内に続いて 5 回を超えたら終えること、最初に窓を開く時の WARP への切り替えをレンダラ全体の作成の失敗まで広げること、復帰の時に Mica の窓を作れなければ透けない窓で続けることである。

2026-12-23 に、オーナーが続けて 7 つを 1 つずつ決めた（[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)）。見つけ方（喪失の知らせと呼び出しの結果）、試しの間の 0.1 秒、同じレンダラの中身の入れ替え、窓の全体の描き直し、バッファごとの上限、メモリ不足の時に前の絵を残して次のフレームで試すこと、内部の失敗の口でのテストである。

2026-12-23 に、オーナーがさらに 2 つを決めた（[コメント 7959469056](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7959469056)）。タブの一覧の絵を描き直すことと、読み直す間も、大きさを決めていない画像は前の大きさを保つことである。

項の頭に「決定」と書く文は、この 20 のどれかに当たり、記録のコメントを添える。そのほかは設計の PR の提案で、項の頭に「提案（オーナーの確認待ち）」と書く。決定の項の中でも、決定に無い細部は、その文の頭か項目の名前に「（提案）」と書く。アプリから見えない中の作りは、項の頭に「作り手の選択」と書き、理由を添える。印の無い文は、決定そのものか、決定を言い換えた文である。退けた形は `docs/design-decisions.md`「デバイスの喪失からの復帰（行 R1）」に書く。

**喪失とみなす結果（提案（オーナーの確認待ち））:**

- 代わりの案が満たさない要件: 数えない形では、今のコードがこの結果を `InvalidOperationException` にするので、アプリが例外で終わり、「描き直して続ける」（行 R1）を満たさない。
- 今の 4 つに、`DXGI_ERROR_NOT_CURRENTLY_AVAILABLE` を足す。Avalonia 12.1.4 も、これを喪失と数える（`src/Windows/Avalonia.Win32/DirectX/DirectXEnums.cs` 226〜231 行目。Avalonia は `DRIVER_INTERNAL_ERROR` を数えない）。
- 喪失を見つけたら、デバイスの `GetDeviceRemovedReason` を読む。この値を、下の「喪失が続く時」の数え方と、`GpuDeviceLostException.RemovedReason` と、Trace に使う。Microsoft の「Handle device removed scenarios in Direct3D 11」の頁は、`Present` と `ResizeBuffers` が返す `DEVICE_REMOVED` と `DEVICE_RESET` で喪失を見つけ、理由（`DEVICE_HUNG`・`DEVICE_REMOVED`・`DEVICE_RESET`・`DRIVER_INTERNAL_ERROR` など）は `GetDeviceRemovedReason` で読む、と書く。呼び出しの結果だけでは、ハングで止まった GPU のリセットを `DEVICE_HUNG` と数えられないためである。

**見つけ方（決定、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)）:**

- 道は 2 つある。
  - 1 つ目は、デバイスを作った時に `ID3D11Device4::RegisterDeviceRemovedEvent` でイベントを結び、ループの `MsgWaitForMultipleObjectsEx` の待つ物に足す道である。窓が止まっていても、喪失したその時に UI スレッドが起きる。
  - 2 つ目は、どの呼び出しでも、返った結果が上の 5 つのどれかなら喪失とする道で、今の `HResults` と同じである。
- どちらでも、同じ復帰の処理を 1 度だけ始める（提案）。
- 対応する Windows の最も古い版は Windows 11（§1）なので、`ID3D11Device4` はどの版にもある。
- WinUI も、このイベントを threadpool で待って UI スレッドに回す（microsoft-ui-xaml `3f2cbed9` の `dxaml/xcp/core/dll/xcpcore.cpp` 8752〜8803 行目）。コメントは、DWM が `WM_PAINT` を送らない SKU で要ると書く。
- （提案）フレームの中の費用は増えない。ループが待つ物は、このイベントと、下の「ハードウェアへの戻り」のアダプターの変化のイベントで 2 つ増える。そのため、行 MW1 の「待つ物の上限と窓の数」（§6.0.1）で窓に使えるのは 63 から 61 になる。
- 喪失を見つけたフレームは、そこで捨てる（提案）。Present せず、同じフレームの中でやり直さない。WinUI も、喪失の結果を `S_OK` に戻してフレームを捨て、すぐ次のフレームを頼む（同 8830〜8874 行目）。

**失った後、作り直すまでのレンダラ（作り手の選択。中の状態で、見える振る舞いは決定の「描き直して続ける」のまま）:**

- 代わりの案が満たさない要件: 呼ばれた事柄を D3D11 に渡し続ける形では、失ったデバイスで `ResizeBuffers` などを呼び、呼ぶたびに失敗を受けて例外になる。そのため、「待つ間も入力と Effect は動く」を満たさない。呼ぶたびに例外を投げて呼ぶ側に確かめさせる形（Avalonia の `IsLost`）では、Core と Host の描く所と大きさを変える所のすべてに確かめが要り、1 つでも漏れると同じく例外で止まる。
- 喪失を見つけたら、レンダラはその場で古い物をすべて放し（下の「作り直す形」の 1）、「失った」状態になる。作り直しが済むまで、レンダラはデバイスを持たない。
- 「失った」状態のレンダラは、呼ばれた事柄を覚えるだけで、D3D11 も DXGI も呼ばない。
  - `Resize`: 幅と高さを覚えるだけにする。`_renderTarget->Release()` も `ResizeBuffers` も呼ばない。作り直す時は、覚えた大きさで作る。
  - `Draw`・`CaptureInto`・`Present`: 何もせずに戻る。ホストはこの間フレームを回さない（下の「作り直しの時と回数」）ので、呼ばれるのは `WM_SIZE` の同期の描画（§2.11.1）の中だけである。
  - `TextRendering`・`StartMeasuringFrames`: 値を覚える。作り直したレンダラは、覚えた値で描く。
  - 読み戻し（`ReadPixel`・`CaptureFrame` など、テストの口）: `InvalidOperationException` を投げる。
  - `Dispose`: 放す物が残っていなければ、何もせずに終える。
- `FrameLatencyWaitableObject` は 0 を返す。ホストは、放す前に `SetFrameClock(0)` を呼び、作り直した後に新しい物を渡す。

**作り直しの時と回数（決定、[コメント 7955847832](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7955847832)。WARP の上の喪失は [コメント 7958598921](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958598921)）:**

1. 喪失を見つけたら、0.35 秒待ってから作り直す。
2. 失敗したら、合わせて 5 回まで試す。間は 0.1 秒にする（決定、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)。GPUI は 100 + 10i ms、`crates/gpui_windows/src/directx_devices.rs` 24〜36 行目）。
3. 5 回とも失敗したら、WARP のデバイスで作り直す。
4. WARP でも作れなければ、`GpuDeviceLostException` を `ErrorReporting` に渡し、`XylemApp.Run` をその例外で終える。

- 1 回の試しは、デバイスから窓の資源まで（下の「作り直す形」の 2）を全部作ることである。どこかで失敗したら、作りかけの物を放してから次の試しへ進む（提案）。
- 待ちと間隔では、UI スレッドを寝かせない（決定、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)）。`TimeProvider` のタイマーで UI スレッドに戻す。`ImagePlayback` と同じ形で（`src/XylemUI.Core/Elements/ImagePlayback.cs` 152・229 行目）、テストは偽の時計で進める。GPUI（zed v1.25.3）は、350 ms（`crates/gpui_windows/src/platform.rs` 1716〜1718 行目）と試しの間を `std::thread::sleep` で待つので、待つスレッドが止まる。
- 待つ間も、入力と Effect は今どおり動く。フレームは、隠した窓と同じく頼みを覚えておき（`WindowFrames.RunFrame` の `_frameWanted`）、戻った後に回す（提案）。
- 喪失が続く時（決定）:
  - 上の `GetDeviceRemovedReason` が `DRIVER_INTERNAL_ERROR` か `DEVICE_HUNG` の喪失だけを数える。前のそれから 10 秒を過ぎて起きた喪失は、1 から数え直す。
  - 数が 5 を超えたら、その後のプロセスの間は WARP だけにする。
  - WinUI の `CanContinueOnInternalDriverError` と同じ数え方である（`dxaml/xcp/plat/win/desktop/windowsgraphicsdevicemanager.cpp` 349〜387 行目。数え直しは 360 行目、5 回は 371 行目）。WinUI が数えるのは、喪失を見つけた呼び出しの結果である（`xcpcore.cpp` 8852〜8860 行目）。XylemUI は、上の理由で `GetDeviceRemovedReason` の値で数える（提案）。呼び出しの結果で数える形では、TDR のハングが `DEVICE_REMOVED` として届くので数えられず、「ハングが続いたら WARP だけにする」（決定）を満たさない。
- WARP の上で失った時（決定の「WARP でも描けなければ」）:
  - （提案）WARP のデバイスも、上の 1〜2 と同じく 5 回まで作り直しを試す。作れなければ 4 で終える。
  - WARP の上の喪失は、理由によらず数え、前の喪失から 10 秒以内に続いて 5 回を超えたら、4 で終える（決定、[コメント 7958598921](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958598921)）。WARP の上では、ドライバーの更新もハードウェアのリセットも起きないので、続く喪失は WARP で描けないことを表す。WinUI も、WARP だけにした後に同じ数え方で 5 回を超えると続けない（`windowsgraphicsdevicemanager.cpp` 371〜377 行目）。

**作る時の WARP への切り替え（行 R1 の問い「WARP への切り替えをレンダラ全体の作成の失敗まで広げるか」、決定、[コメント 7958598921](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958598921)）:**

- 広げる。最初の窓を開く時に、ハードウェアのデバイスは作れたが、レンダラのほかの物（スワップチェーン、シェーダ、状態）を作れなかった時も、作った物を放して WARP で作り直す。今は `D3D11CreateDevice` が失敗した時だけ WARP にする（`D3D11Renderer.Create`）。
- （PR #1652 でオーナーが決定、行 MW1）2 つ目からの窓のレンダラを作れない時は、WARP に切り替えず、`OpenWindow` が投げる。デバイスはプロセスに 1 つで、開いている窓が使っているためである。失敗した窓の物（ネイティブの窓、ループの待ちの項目、Scope、デバイスの上の物）は残さず、ほかの窓は描き続ける。
- 作り直しの試しの中の失敗も同じで、上の「作り直しの時と回数」の 5 回に数える（提案）。
- 比べた実装:
  - GPUI は、アダプターを順に試し、デバイスを作れないアダプターは飛ばす（`directx_devices.rs` 115〜139 行目）。
  - WinUI は、ハードウェアのアダプターが無い時と、上の数え方で 5 回を超えた時に WARP を使う（`D3D11DeviceInstance.cpp` 790 行目、`windowsgraphicsdevicemanager.cpp` 371〜382 行目）。
  - Flutter 3.47.8 は、ANGLE の D3D11、D3D 9_3、WARP の順に試す（`engine/src/flutter/shell/platform/windows/egl/manager.cc` 125〜154 行目）。

**ハードウェアへの戻り（決定、[コメント 7955847832](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7955847832)。`useWarp` の時は [コメント 7957604414](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7957604414)）:**

- WARP で描いている間に GPU がまた使えるようになったら、自動でハードウェアのデバイスに戻す。上の「喪失が続く時」で WARP だけにした時は戻さない。
- アプリが `useWarp` で WARP を頼んだ時も戻さない（決定、[コメント 7957604414](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7957604414)）。アプリが選んだ WARP で、GPU が使えなかったから WARP にしたのではないためである。
- 知り方（提案）:
  - `IDXGIFactory7::RegisterAdaptersChangedEvent` のイベントを、喪失のイベントと同じくループで待つ。
  - 鳴ったら、ハードウェアのデバイスを作れるかを試す。作れたら、喪失と同じ順で作り直す。前のデバイスは失われていないので、0.35 秒は待たない。
  - ドライバーの更新の間は Basic Render Driver に落ちることがあり、更新の後に同じ知らせで戻る。
- WinUI も、`IDXGIFactory::IsCurrent` とアダプターの LUID を見て、使うアダプターが変わったデバイスを古いとし、作り直す（`dxaml/xcp/plat/win/desktop/D3D11DeviceInstance.cpp` 776〜829 行目の `CheckForStaleD3DDevice`）。

**作り直す形（決定、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)）:**

- 同じ `D3D11Renderer` の中身を入れ替える。ホストはレンダラを捨てて作り直さない。
  - `WindowFrames` の `_target`、ホストの `wrapTarget` の包み、テストの `HeadlessTarget` は、レンダラを指したままでよい。
  - GPUI も、同じ `DirectXRenderer` の中で、デバイス・資源・パイプライン・DirectComposition を入れ替える（`crates/gpui_windows/src/directx_renderer.rs` 263〜328 行目）。
- 順（提案。代わりの案の、放す前に `Flush` しない形では、同じ窓に新しいスワップチェーンを作れないことがあり、作り直しが失敗する）:
  1. 古い物を放す。
     - `OMSetRenderTargets` で描き先を外し、`ClearState` を呼んでから `Flush` を呼ぶ。flip モデルのスワップチェーンは、即時のコンテキストに残った参照で破棄が遅れ、同じ窓に新しいスワップチェーンを作れないことがあるためである（Microsoft の `ID3D11DeviceContext::Flush` の頁の「Deferred Destruction Issues with Flip Presentation Swap Chains」）。GPUI も、放す前に同じ 3 つを呼ぶ（`directx_renderer.rs` 274〜278 行目）。
     - 作り直すすべての子を、`Dispose` と同じ順に放す。
     - 待機オブジェクトは、ホストが `SetFrameClock(0)` を呼んでから閉じる（§6.0「ホストが持つもの」）。
  2. 新しいデバイスで作る。
     - 不透明の窓: スワップチェーン（`SetMaximumFrameLatency(1)`、待機オブジェクト）を作る。
     - Mica の窓: DirectComposition の装置・的・visual・合成のスワップチェーンを作り、`SetContent` と `Commit` を呼ぶ（§6.0.2「デバイスの喪失」）。前の的は、新しい的を作る前に放す。放す前に作ると、`DCOMPOSITION_ERROR_WINDOW_ALREADY_COMPOSED` で失敗する。
     - 描き先とサイズの定数、シェーダ、サンプラー、ブレンドの状態、インスタンスと行のバッファを作る。アトラスのテクスチャ配列は、次の `Draw` で作る。
     - スワップチェーンの背景の色の覚え（`_background`）は空に戻し、次の `Draw` で新しいスワップチェーンに `SetBackgroundColor` を呼ばせる。描く物の数（`LastDrawCount` など）と層の pool の数え（`LayersRefused`）は 0 から数える。
  3. ホストが、新しい待機オブジェクトで `SetFrameClock` を呼び直す。`TextRendering` はレンダラが覚えた値を使うので、ホストは渡し直さない。
- Mica の窓で合成のスワップチェーンを作れなかった時は（決定、[コメント 7958598921](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958598921)）、今の作る時と同じく、不透明のスワップチェーンで作り直し、ホストがテーマの色で描く（§6.0.2「寿命」）。ホストは、作り直した後に `IsComposed` を読み直し、窓の `UsesMica` を合わせる。
- （提案）行 MW1 の後は、デバイスと共有の物を持つ `D3D11DeviceResources` を 1 度だけ作り直し、各窓のレンダラは、作り直した物を借り直してから 2 の自分の分を作る（§6.0.1「デバイス、アトラス、資源」）。
- （提案。PR #1659 のレビュー）デバイスを失った時と作り直した時に、ホストへ知らせる処理は窓ごとに走らせる。1 つの窓の処理が例外を投げても、`ErrorReporting` に渡して（`ExceptionSource.Window`）、残りの窓に知らせ続ける。代わりの案の、例外をそのまま `Run` まで投げる形では、後の窓が `TargetRecreated` を受けず、描かれないまま残る。
  - 画像の読み込み中の中身（アプリのコード）は、作り直しの中で走る（下の「画像」）。これが投げた例外は、その画像だけで `ErrorReporting` に渡す。出どころは、元が変わった時の部品と同じ `ExceptionSource.Effect` で、誤りのノードは置かない（§2.2.2 の問い E9）。その画像は中身を出さずにデコードを待ち、ほかの画像と窓の描き直しは続ける。
- （提案）失った間に Mica で開いた窓は、レンダラがまだスワップチェーンを持たないので、Mica のままにしておく。作り直した後に `IsComposed` を読み、合成のスワップチェーンを作れなかった時だけ、上の不透明の窓に替える。

**シェーダ:** exe の中のバイトコード（§5.2「シェーダーのコンパイル」）から作り直す。

**作り直す物と元（提案。上の「作り直す形」と下の「画像」「木の絵」をまとめた表）:**

| GPU の物 | 元になる CPU 側の物 | 作り直し方 |
| --- | --- | --- |
| デバイスと即時のコンテキスト | なし | `D3D11CreateDevice`（ハードウェア、だめなら WARP） |
| スワップチェーンと待機オブジェクト、DirectComposition の物 | 窓の大きさ（失った間の `Resize` の分を含む）、Mica か | 上の「作り直す形」の 2 |
| シェーダ | exe の中のバイトコード | 上の「シェーダ」 |
| サンプラー、ブレンドの状態、`_targetConstants`、インスタンスと行のバッファ | なし（中身は毎フレーム書く） | 作るだけ |
| グリフのアトラスのテクスチャ配列 | `GlyphAtlas` の CPU のページ（`Pixels`） | 全部のページを丸ごと送る。ラスタライズし直さない（提案） |
| 層の pool（`LayerPool`） | なし（層は毎フレーム描く） | 空にする |
| `GpuFrameTimer` のクエリ | なし | 測っている時だけ作る。喪失をまたぐフレームは数えない |
| 画像のテクスチャ | `ImageSource`（ファイル、バイト列、リソース） | 下の「画像」 |
| 木の絵のテクスチャ（`TextureCache.Reserve`） | なし | 下の「木の絵」 |
| オフスクリーンのテクスチャ（ヘッドレス） | 大きさ | 作るだけ |

**Core との契約（作り手の選択。internal の口で、アプリからは見えない）:**

- 代わりの案が満たさない要件: レンダラがテクスチャの無い画像を黙って飛ばす形では、`WriteImage` の invariant（下の 3 つ目の項）を外すことになり、喪失のほかで起きた同じ誤りも見えなくなる（§5.0「DisplayListの原則」の invariant の扱い）。
- ホストは、作り直した後に internal の `WindowFrames.TargetRecreated` を呼ぶ。これは次の順で 3 つのことをする。
  1. 画像を、下の「画像」のとおり読み込み中に戻し、デコードし直させる。
  2. `UiWindow.Pictures` のそれぞれに、絵を失ったことを知らせる（下の「木の絵」）。
  3. 次の 1 フレームを全部描き直すように印を付ける（下の「描き直し」）。
- 画像の枠ごとのテクスチャの表（`ImageTextures`）はデバイスの共有の物が持ち、デバイスと一緒に無くなる。新しいデバイスでは、空の表から始まる。`TextureCache` の送りの列にある枠（デコードが済み、まだ送っていない静止画）は、そのまま残り、次の `Draw` で新しいデバイスに送られる。
- これで、表示リストが描く画像には、いつもテクスチャがある。`WriteImage` の invariant「A display list draws an image the renderer has no texture of」（`D3D11Renderer.cs` 2241〜2245 行目）は変えない。
- 作り直しのために `IRenderTarget` の形は変えない。上限で落としたフレームと絵を伝えるメンバーは、下の「インスタンスのバッファの上限」で足す（PR #1615）。

**画像（決定、[コメント 7955847832](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7955847832)。読み込み中の見た目とアニメーションは [コメント 7957604414](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7957604414)）:**

- 画像は、元の `ImageSource` からデコードし直す（決定）。§5.0.4 の「CPU の画素はアップロードが済んだら捨てる」はそのままで、メモリは増えない。
- 戻り方（決定、[コメント 7957604414](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7957604414)）:
  - `AppImageCache` は、テクスチャを持っていたすべての項目（静止画、最初の `Rewrite` の前のアニメーション、再生中のアニメーション、繰り返しの終わったアニメーション）を、読み込み中（`ImageEntryState.Decoding`）に戻す。
  - （提案）項目の `ImageHandle` は `TextureCache.Release` で放し、デコードが済んだら `Add` で新しいハンドルを取る。
  - 項目を出している `ImageBlock` は、初めの読み込みと同じく、アプリの `Loading` の中身を出す（`ImageBlock.Load` の `Decoding` の場合と同じ）。そのため、デコードが済むまでの絵は、読み込み中の見た目になる。中身が無ければ何も描かない。
  - 読み込み中の間も、大きさを決めていない画像の箱は、前の大きさを保つ（決定、[コメント 7959469056](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7959469056)）。周りの layout を動かさないためである。今の `ImageBlock` は、画像が無い間は葉として 0×0 を返し（`ImageBlock.Measure`）、`Loading` の中身を子に置けばその中身の大きさになるので、何もしなければ箱の大きさが変わる。
  - 保ち方（提案。代わりの案の、前の箱の幅を style に入れる形では、style の大きさが padding と border を含むこと（`LayoutStyle.cs` 7〜8 行目）、`FlexGrow` の行で入れた幅に伸びが足されること、`Measure` が 0×0 になって自動の最小が下がることのため、前の箱と同じ大きさにならない。§5.0.2 の決定「前の大きさを保つ」を満たさない）:
    - 読み込み中も、layout の入力を何も変えない。`ImageBlock` の節は葉のままで、`Measure` は前の画像の自然な大きさ（`_width`・`_height`）を返し続ける。画像がくれた比（`_ratioSet`）も外さない。style は変えない。
    - そのため、箱の大きさは、画像を出していた時と同じ計算で決まる。アプリが決めた幅や高さ、padding と border、`FlexGrow` と `FlexShrink`、stretch、自動の最小、容器の幅が変わった時の動きのどれも、画像を出している時と同じになる。読み込み中に容器の幅が変わっても、画像を出している時と同じく付いていく。
    - `Loading` の中身は、layout の流れに入らない子として置く。`Position.Absolute` で `Inset` を 4 辺とも 0 にした箱に包み、`ImageBlock` の節の子にする。
    - layout の側では、`Compute` が葉として計る節の条件を、「子が無い」から「流れに入る子が無く、計る関数を持つ」に広げる。その節は今の葉と同じく `ComputeLeaf` で大きさを決め、その後に、流れに入らない子を、ブロックと同じく `LayOutBlockOutOfFlowChildren` の形で箱に合わせて置く（`LayoutEngine.Positioned.cs` 107 行目）。計る関数を持ち、流れに入る子も持つ節は、今までどおり葉ではない。Viewbox の子と、`ImageBlock` が最初の読み込みや失敗の時に子に置く `Loading`・`Error` の中身がそれで、子の大きさが箱の大きさになる今の動きは変わらない（PR #1588 のレビューの指摘）。作り直しの読み込みの間だけ、`ImageBlock` は `Loading` の中身を流れに入らない箱（`Position.Absolute`、四辺 0）に包んで置くので、その節は葉になり、前の画像の大きさを保つ。
    - `Loading` の中身が箱より大きい時は、箱を広げずにはみ出す。初めの読み込みでは、箱が中身の大きさになるので、ここだけが初めの読み込みと違う。
    - デコードが済んで `Show` が画像を出したら、包みの子を外す。同じ元を同じデコードの大きさで読むので、自然な大きさは前と同じになり、layout は動かない。
    - デコードし直した画像の大きさが前と違う時（ファイルが変わった時）は、初めの読み込みと同じく、出した時に layout が動く。失敗して `Error` の中身を出す時は、初めの読み込みの失敗と同じく、自然な大きさと比を外す（今の `LetGo`）。
  - （提案）デコードが済んだら、初めの読み込みと同じく `Completed` で画像を出す。失敗した時（ファイルが消えた、読めない）も、初めの読み込みの失敗と同じく `Error` の中身を出す（§5.0.4）。
- アニメーション（決定、[コメント 7957604414](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7957604414)）:
  - 再生を `Close` で止め、項目を初めの読み込みと同じく最初のフレームからデコードし直す。止まったフレームからは続けない。
  - （提案）アップロードのバッファにもデコーダにも、ワーカーがまだ触っている時がある（§5.0.4「デコーダの持ち主と寿命」）。そこで、項目が持つバッファを新しいデバイスへ送り直すことはしない。ワーカーがデコードしている間に止めた時は、今の規則どおり、ワーカーが戻ってから放す。新しいデコードは新しいデコーダとバッファで行うので、ワーカーと UI スレッドが同じバッファに触ることは無い。
  - 繰り返しの終わったアニメーション（`DropPixels` の後の静止画）と、最初の `Rewrite` の前のアニメーションも、同じく最初のフレームからデコードし直す。繰り返しの終わった物は、デコードし直した後にもう一度再生する。
- キャッシュの帳簿（提案。代わりの案のすべてをデコードし直す形では、出す要素の無い画像のデコードの時間とメモリを使い、§5.0.4 の「CPU の画素は捨てる」で抑えたメモリを喪失のたびに使い直す）:
  - 要素が 1 つも出していない項目（数えた集合だけにある物）は、デコードし直さない。数えた集合と表から出して放す（`Clear` と同じ）。出す要素が無いので、デコードの手間とメモリを使わない。
  - 要素が出している項目は、数えた集合から出し（`CountedCount` と `CountedBytes` を減らす）、デコードが済んだ時に、新しいデコードと同じく `Check` で最も新しい端に入れ直す。
  - そのため、喪失の間に上限を超えることは無く、`EvictedCount` と `RefusedCount` は、作り直しによって増えない。
- 静止画を出している `ImageBlock` のたどり方（提案。代わりの案の木の全体をたどる形では、どの節が `ImageBlock` かを引く表が今は無く、その表を節ごとに別に持つメモリが要る）:
  - 今は、デコードを待つ要素だけが項目の列（`FirstWaiting`・`NextWaiting`）にあり、出している要素の列は無い（アニメーションは `ImagePlayback` が持つ）。
  - 項目に、出している要素の列（`FirstShowing`・`NextShowing`）を、待つ列と同じ形で足す。要素の中に次の要素への参照を持つ形なので、足す時と外す時に割り当てない。`Show` で入れ、`Leave` で外す。
  - `TargetRecreated` は、表のそれぞれの項目について、この列の要素を待つ列へ移し、上の形で読み込み中にする。
- （提案）喪失の時にデコード中だった項目は、そのまま待つ。届いた画素は CPU の物なので、新しいデバイスに送ればよい。
- WinUI も、喪失の時にデコードの要求を消し、画像をデコードし直す（`xcpcore.cpp` 8877〜8922 行目の `RecoverFromDeviceLost`、8885 行目）。

**木の絵（決定、[コメント 7959469056](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7959469056)）:**

- 絵は、失った後に描き直す（決定）。
- （提案）`ISubtreePictures` に「絵を失った」の知らせを足す。TabOverview は、すべての絵を、開いた時と同じく「まだ描いていない」に戻す。
- （提案の理由）今の `Thumbnail`（`src/XylemUI.Primitives/TabOverview.cs` 764〜770 行目）は、ハンドルが無い時（`Image.IsNone`）だけ画像の命令を書かず、`Stale` の絵でも書く。そのため、ハンドルを保ったまま「まだ描いていない」に戻すと、表示リストがテクスチャの無い画像を描き、上の invariant に当たる。
- （提案）そこで、絵を失った知らせで、TabOverview はそれぞれの絵のハンドルを `TextureCache.Release` で放し（`TabPicture.Image` を空にする。今の `Release`、992 行目と同じ）、`Stale` を立て、`Has` を偽にする。
- （提案）ハンドルの無いカードは、開いた時と同じ仮の見た目を描き、画像の命令を書かない。描き直す時は、開いた時と同じく `Reserve` で新しい枠を取り（972〜985 行目）、`CaptureInto` が新しいデバイスでテクスチャを作ってから描く（`TextureCache.Reserve` の「No display list draws it before the first capture」）。
- （提案）開いた時と同じ予算で、何フレームかに分けて描き直す（§13.1「タブの一覧」）。
- 絵には CPU 側の元が無いので、描き直すほかに道は無い。

**描き直し（決定、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)）:**

- 作り直したら、その場で各窓のフレームを 1 つ頼む。そのフレームは、変わったものが無くても、窓の根とすべてのポップアップの表示リストを作り直し、描いて Present する（§5.0「変わらないフレーム」の例外）。
- （提案）隠した窓と最小化した窓は、今どおり見えた時に描く。
- （提案）`WM_SIZE` の同期の描画（§2.11.1）の中で喪失を見つけた時と、失った間に来た `WM_SIZE` では、描かない。大きさは上の「失った後、作り直すまでのレンダラ」のとおり覚える。
- GPUI も、作り直した後は描画を止め（`skip_draws`）、次の描画でキャッシュを飛ばして全体を描き直す（`crates/gpui_windows/src/events.rs` 1296〜1312・1350〜1355 行目）。WinUI も、作り直した後のフレームで全体を描き直す（`dxaml/xcp/core/compositor/windowrendertarget.cpp` 127〜140 行目）。

**アプリへの知らせ（決定、[コメント 7957604414](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7957604414)）:**

- 行 R1 では公開の口を足さない。今のアプリの絵は、どれも CPU の表示リストから描くので、知らせる相手が無い。
- 喪失から戻れた時は、理由と時間を Trace に書くだけにする。`ErrorReporting` に渡すのは、最後まで戻れなかった時と、下の上限を超えた時だけである。
- 外部サーフェス（§5.0.5、行 XS1）の「取り込んだテクスチャが無効になった」の知らせは、行 XS1 が型を作る。作り直しが済んだ後に、UI スレッドで `Lost` の関数を 1 回呼ぶ（[行 XS1 の決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7992584463)）。アダプターが変わることがあるが、知らせに新しいアダプターの LUID は付けない。アプリは `ExternalSurface.AdapterLuid` を読む（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998165609)）。
- 比べた実装:
  - GPUI はログに書くだけである。
  - WinUI のアプリへの知らせは、`RenderTargetBitmap` の中身を失った時の `CompositionTarget.SurfaceContentsLost` だけである（`dxaml/xcp/core/core/elements/RenderTargetBitmap.cpp` 301〜302 行目）。
  - Avalonia の `OpenGlControlBase` は、アプリの GL の中身に `OnOpenGlLost` を呼び、次に初期化し直す（`src/Avalonia.OpenGL/Controls/OpenGlControlBase.cs` 154〜159・173 行目）。

**インスタンスのバッファの上限（決定と提案）:**

- 上限を超えるフレームは描かず、Present もしない。窓には前の絵が残る。エラーとして `ErrorReporting` に知らせる（決定）。
- 上限の掛け方（決定、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)）:
  - レンダラが伸ばす GPU のバッファ（インスタンス、状態の流れ、`RowBuffer` の 3 つ）に、それぞれ 256 MB の上限を置く。`QuadInstance` は 32 バイトなので、インスタンスなら約 840 万個になる。
  - GPUI も、上限 256 MB をバッファごとに掛ける（`crates/gpui_windows/src/directx_renderer.rs` 30・1130〜1147 行目。`update_buffer` はバッファごとの名前で知らせる）。
- 知らせ方:
  - 知らせる相手は `ErrorReporting` である（上の決定）。
  - 収まるフレームが来るまでは、同じ知らせを繰り返さない。これは新しい決まりではなく、`ErrorReporting` の既存の決まりである（同じ源が同じ場所で同じ型を投げたら、投げずに走るまで 1 回だけ知らせる。`src/XylemUI.Core/ErrorReporting.cs` の remarks）。記録は `ErrorReporting.Report` と `Succeeded` のものを使う。
  - 例外の型（提案（オーナーの確認待ち））: `InvalidOperationException` の子の internal の `FrameTooLargeException` を、`ExceptionSource.Window` で渡す。伸ばせなかった時は、`HResult` が `E_OUTOFMEMORY` になる。
  - 知らせる場所（提案（オーナーの確認待ち））: 場所はレンダラである。木の絵の取り込みは、窓のフレームとは別の場所として数える。取り込みが落ち続けても、フレームが収まっていれば、知らせは 1 回になる。
- 伸ばす時機（提案（オーナーの確認待ち））: リストが書くバッファは、描き先を消す前に全部伸ばす。伸ばせなければ描き先は前のまま残り、Map したバッファも残らない。新しいバッファを作れてから古いものを放すので、伸ばせなかった後も、収まるフレームは古いバッファで描ける。ブラシの行の数は、表示リストがブラシを足す時に数える。そのため、レンダラはブラシを 2 回なめない。
- Core への伝え方（提案（オーナーの確認待ち））: internal の `IRenderTarget` に、既定の実装付きのメンバーを 2 つ足す。退けた形は `docs/design-decisions.md`「デバイスの喪失からの復帰（行 R1）」に書く。
  - `DroppedLastDraw`: `WindowFrames` は、落ちたフレームでは `Present`・`IFrameScheduler.FramePresented`・アニメーション画像の `FrameEnded` を呼ばない。スワップチェーンの時計が、来ない Present を待たないためである。ヒット領域の当て直しは、木に合わせて続ける。
  - `DroppedLastCapture`: `WindowFrames.Capture` は、描けたかを返す。タブの一覧は、落ちた絵の前の絵を残し、古いままにしておく。選んでいるタブの絵は、下の「また試す時機」のとおり、次に何かが頼んだフレームで試す。
  - 選んでいないタブの絵（提案（オーナーの確認待ち））: 一覧を開くたびと、絵の大きさ（窓の大きさ、倍率、背景の色）が変わるたびに、タブごとに 1 回だけ試す。一覧は開くたびに絵を作り直すので、開き直せば、落ちた絵も描き直す。メモリが空いた後も、古い絵や空の絵が残り続けることはない。毎フレームは試さない。その絵を描くたびに、そのタブを一度レイアウトに入れて外し、これが次のフレームを頼む。そのため、毎フレーム試すと、試しが自分で次のフレームを頼み、フレームが止まらなくなる（PR #1615 の手元のテストで、`PumpAndSettle` が 1,000 回で止まらなかった）。決定の「また試す」とは、時機が違う。
- 上限より小さくても伸ばせなかった時（`CreateBuffer` が `E_OUTOFMEMORY` を返した時。決定、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)）: 上限を超えた時と同じく、そのフレームは描かずに知らせる。前の絵を残して、また試す。喪失の結果なら、上の喪失の扱いになる。
  - また試す時機（提案（オーナーの確認待ち））: 決定の言葉は「前の絵を残してまた試す」で、時機は決めていない。そこで、次に何かが頼んだフレームで試す。落ちた後に、レンダラやタブの一覧が自分からフレームを頼むことはしない。上限を超えたフレームや絵は、何度描いても超えるので、自分で頼むとフレームが止まらなくなるためである。メモリ不足でも、上限を超えた時でも、扱いは同じにする。どちらが起きたかは、試すまで分からない。
- §5.0「DisplayListの原則」の「行 R1 で入れる」はこの項である。

**確かめ方（決定、[コメント 7958999562](https://github.com/YUKIKEDA/XylemUI/issues/1583#issuecomment-7958999562)）:**

- テストでの起こし方（提案）: D3D11 には、デバイスを失わせる API が無い（D3D12 には `ID3D12Device5::RemoveDevice` がある）。そこで、internal のテストの口を 2 つ置く。
  - 喪失の口: `HResults` を通る次の呼び出しに、決めた結果（`DEVICE_REMOVED` など）を返させ、`GetDeviceRemovedReason` の値（`DEVICE_HUNG` など）も決めさせ、喪失のイベントも鳴らす。レンダラは、本物の新しい WARP のデバイスで作り直す。
  - 作る時の口: 次の N 回のデバイスかレンダラの作成を、ハードウェアと WARP のそれぞれで失敗させる。
  - 偽の時計と合わせて、「前の喪失から 10 秒以内に続いて 5 回を超える」と「5 回とも作れない」を作れる。WinUI もテストのフックで喪失を起こす（`dxaml/test/infra/client/lib/Utilities.cpp` 1432〜1440 行目ほか）。
- （提案）本物の喪失は、別の spike で調べる。WARP の D3D12 のデバイスの上に `D3D11On12CreateDevice` で作った D3D11 のデバイスに `RemoveDevice` をかけ、D3D11 の呼び出しが喪失の結果を返すかを見る。
- （提案）`dxcap -forcetdr` と、デバイスを無効にしてから有効にする方法は、マシン全体に効き、管理者の権限が要る。そのため、オーナーの手での確かめにだけ使う。
- テスト（WARP）で確かめること（提案）:
  - 描く、失わせる、戻すの後の画素が、喪失の前と同じになる。場面は、文字、画像、アニメーション、層、Mica の窓、ポップアップ、TabOverview である。画像は、デコードし直す間は読み込み中の見た目で、済んだら喪失の前と同じ画素になる。
  - 変わらないフレームでも、戻った後に 1 度描き直す。
  - 失った間の `Resize`・`Draw`・`Present` が D3D11 を呼ばず、作り直したスワップチェーンが最後の大きさになる。
  - 偽の時計で、0.35 秒と間の 0.1 秒、5 回で WARP、`GetDeviceRemovedReason` の値による数え方と 10 秒の数え直し、WARP だけの後に戻らないこと、`useWarp` で戻らないこと、アダプターの知らせで戻ること、WARP を作れない時と WARP の上で喪失が続く時に `Run` が例外で終わること、作る時の失敗で WARP になることを確かめる。
  - Mica の窓で合成のスワップチェーンを作れない時に、不透明の窓で戻る。
  - 上限を超えたフレームと、伸ばせなかったフレームでは前の絵が残り、知らせが 1 度だけ出る。
- 測ること（NativeAOT、提案）:
  - 復帰の時間の内訳: デバイス、シェーダ、アトラスの全ページの送り、画像のデコードし直し（件数と時間）、木の絵の描き直し。WARP とハードウェアの両方で、場面は Todo、TabOverview の 20 タブ、画像の一覧である。
  - 喪失の無いフレーム（場面 `frames`）が、main とばらつきの範囲で同じであること。
  - 20 回戻した後に、private bytes とデバッグ層の生きた物（`ReportLiveDeviceObjects`）が増え続けないこと。
  - バイトコードを持つ分のメモリ。
  - 公開の大きさ。

**行 R1 の実装の 1 つ目（Issue #1583）:**

- 入れたもの:
  - 見つけて作り直す 1 か所は `D3D11SharedDevice`（Rendering.D3D11）である。窓のホストの `Win32Graphics` と、テストの `WarpRenderer` がこれを持つ。
  - レンダラの中身の入れ替え（`D3D11Renderer.ReleaseDevice`・`Rebuild`）、失った間のレンダラ、シェーダのバイトコードの保持、喪失のイベントとアダプターの知らせのループでの待ち、0.35 秒・0.1 秒・5 回・WARP・10 秒の数え方・`Run` の例外での終わり、ハードウェアへの戻りを入れた。
  - Core の `WindowFrames.TargetLost`・`TargetRecreated` を入れた。画像のデコードのし直しと、読み込み中の中身を流れの外に置くこと、木の絵の作り直し、全体の描き直しも入れた。
  - layout の葉の条件も変えた。
  - テストの口は `DeviceLossFaults` と `RendererCreationFaults` である。ハードウェアの代わりには、ハードウェアと名乗る WARP のデバイスを使う（`D3D11DeviceResources.CreateWarpAsHardware`）。
  - 窓のホストの側のテスト（CI の窓）: ループの待ちが喪失のイベントを見つけること、失った間はフレームを回さないこと、戻った後に 1 度だけ描くこと、失った間に Mica で開いた窓が Mica のまま戻ること（`DeviceRecoveryWindowTests`）。
  - 測る口: E2E の場面 `device-recovery`（窓を使わない）と、`D3D11SharedDevice` の試しの時刻の印。結果はこの PR に足す。
- 同じ行の次の PR に回すもの:
  - 上の「測ること」のうち、デバッグ層の生きた物（`ReportLiveDeviceObjects`）。
  - 本物の喪失の spike。
  - 画素のテストのうち、アニメーション・ポップアップ・TabOverview の場面。

**比べた実装（上に引いたほか）:**

- **GPUI（zed v1.25.3、`crates/gpui_windows` は Apache-2.0）:**
  - 見つけ方: vsync のスレッドが、vsync のたびに `GetDeviceRemovedReason` を見る（`platform.rs` 463〜476・1655〜1664 行目）。リサイズの失敗でも作り直す（`events.rs` 265〜271 行目）。
  - 作り直し: デバイスを作り直し、全部の窓に知らせる（`platform.rs` 1709〜1760 行目）。アトラスは空にして、ラスタライズし直す（`directx_atlas.rs` 59〜72 行目）。
  - 作れない時: panic する（`events.rs` 1305 行目、`platform.rs` 474 行目）。
- **Avalonia 12.1.4:**
  - 見つけ方: 描く時の COM の結果が喪失なら、コンテキストに喪失を知らせ（`src/Windows/Avalonia.Win32/OpenGl/Angle/AngleD3DTextureFeature.cs` 45〜50・100〜104 行目）、描き先は Corrupted になる（`DComposition/DirectCompositedWindowSurface.cs` 96・107・141 行目）。
  - 作り直し: 合成のスレッドが、描くたびに `PlatformRenderInterfaceContextManager.EnsureValidBackendContext` を呼ぶ（`src/Avalonia.Base/Rendering/Composition/Server/ServerCompositor.cs` 261 行目）。これは、失ったコンテキストを捨てて作り直す（`src/Avalonia.Base/Rendering/PlatformRenderInterfaceContextManager.cs` 28〜60 行目）。回数の上限は無い。
  - 例外の扱い: 喪失の例外はログに書くだけで、作り直しは次の tick になる（`ServerCompositor.cs` 274 行目）。
  - 描き直し: 壊れた描き先は捨てて描き直しを頼み（`ServerCompositionTarget.cs` 151〜157 行目）、層は全体の描き直しで作り直す（同 227〜233 行目）。
- **Flutter 3.47.8:** `engine/src/flutter/shell/platform/windows/egl/` の `manager.cc`・`context.cc`・`window_surface.cc`・`surface.cc` を探したが、喪失の扱いは見つからなかった。上の 3 つの順に試すのは、ディスプレイを作る時だけである（`manager.cc` 125〜154 行目）。
- **Skia（`fae1d2bdc4`）:** `GrDirectContext::abandonContext` は、API を呼ばずに資源を捨てるだけで、作り直しは使う側の仕事である（`src/gpu/ganesh/GrDirectContext.cpp` 131〜176 行目）。喪失を見つけるのは、`isDeviceLost` を持つ後ろの層だけで、`GrGpu` の既定は false である（`src/gpu/ganesh/GrGpu.h` 106 行目）。

### 5.0.3 グリフアトラス更新とDisplayList構築の同期

DisplayList構築中に未キャッシュのグリフ（アトラスに存在しない文字）に遭遇した場合の同期タイミングを定義する。DisplayList構築とGPUへの描画コマンド発行が分離されている以上、「構築フェーズで発生したテクスチャのdirty領域をいつGPUへ転送するか」の順序を明示する必要がある。

```mermaid
flowchart TD
    Layout["レイアウト確定(§2.4.1)"] --> BuildDL["DisplayList線形構築(§5.0.1)"]
    BuildDL -->|未キャッシュのグリフに遭遇| CacheAtlas["ラスタライズ（§5.0.3 のグリフの描き方）→アトラスCPUメモリ更新<br/>+ DirtyRegions(§5.0.2)へ蓄積"]
    BuildDL --> DLComplete["DisplayList完成"]
    DLComplete --> UploadAtlas["GPUテクスチャ同期<br/>(DirtyRegionsの一括転送、その後クリア)"]
    UploadAtlas --> UploadVB["頂点バッファ一括転送(§5.0.1のリニア書き込み)"]
    UploadVB --> RenderPass["GPUレンダリング実行(画面全体Present、§5.0.1)"]
```

グリフアトラスのテクスチャアップロードは、DisplayList構築とグリフをそろえる段（下の「初めて出るグリフ」）が完了した後・頂点バッファ転送の前という一箇所に固定する。これにより、同一フレーム内でアトラスへの書き込みと読み出し（頂点バッファのUV座標参照）が競合しない。§2.10のフレーム実行サイクルにこの工程を含める。

**初めて出るグリフ（T5 の Grill でオーナーが決定、Issue #218）:** 1 フレームで初めて出るグリフを、ワーカーのスレッドで並べて描き、UI スレッドはそろうのを待ってからそのフレームを描く。見え方は今と同じで、描けていないグリフを空けて後のフレームで埋めることはしない。比べた実装はどれもフレームの中で待ち（GPUI は UI スレッドで 1 つずつ、`crates/gpui/src/window.rs` 4735〜4808 行目。Flutter は raster スレッドで描く前にフレーム全体を集めて 1 つずつ、`impeller/typographer/lazy_glyph_atlas.cc` 50〜77 行目。Avalonia はレンダースレッドで Skia の中。Chromium は raster のワーカーでタイルごと）、後から埋めるものは無い。描画スレッドを分けないことは §2.11 の「GPU が重いときの Present」で決めてあるので、Flutter・Avalonia のように別のスレッドで描く形は採らない。

- **測った値（T5 の試作、NativeAOT、毎回新しいプロセス、游ゴシック、論理 16 コア）:** 常駐のワーカーに 1 フレーム分を渡し、UI スレッドも 1 本として一緒に描いて待つと、新しいグリフ 431 個（S8b の画面を 1 画面ずつ送るときの最大）は 1 本 42 ms、2 本 24 ms、4 本 16 ms、8 本 12 ms。1 個だけではワーカーを起こすぶん遅くなり（+0〜40 µs）、5 個で速くなった。Skia は Windows 10 以降（`IDWriteFontFace4` がある）では、ロックなしで複数のスレッドから `CreateGlyphRunAnalysis` を呼ぶ（`src/ports/SkScalerContext_win_dw.cpp` 56〜64 行目）。Microsoft の文書に DirectWrite のスレッドの記述は無い
- **実装で測った値（T5、NativeAOT、毎回新しいプロセス、游ゴシックと Segoe UI Emoji をバイト列から開く、論理 16 コア）:** 新しいグリフ 431 個は 1 本 39 ms、2 本 21 ms、4 本 12 ms（7〜9 プロセスの中央値）。新しい絵文字 64 個は 1 本 25 ms、2 本 11 ms、4 本 6 ms。グリフがすべてアトラスにある定常状態では、`DrawText` の 1 グリフ（40 行の画面）は main と同じ 46〜47 ns で、フレームの段の時間も main と範囲が重なった。キャッシュを追い出してから 1 行（22 グリフ）を書くと、main の 4.0〜4.3 µs に対して 4.6〜4.9 µs で、原因は行 Q3 で調べる（Issue #227、`docs/benchmarks/t5-glyph-workers.md`）
- **流れ:** `DisplayList.DrawText` は、アトラスにあるグリフだけをその場で書く（今と同じ）。アトラスに無いグリフは、その `GlyphInstance` の場所を空けて、キー・文字の色・ペンの位置・run を、表示リストが持つ待ちの表に書く。送り幅はシェーピングの結果なので、`DrawText` が返す幅は今と同じ。表示リストを作り終えたら、フレームの流れ（§2.10）が `DisplayList.ResolveGlyphs(GlyphAtlas)` を呼ぶ。待ちの表の同じキーを 1 つにまとめ、(1) ワーカーで並べて `Measure` し（色のグリフなら色のキーも）、(2) UI スレッドでアトラスの場所を取り（追い出し、ページの上限、断られたグリフの扱いは今と同じ）、(3) ワーカーで並べて、取った場所に `Rasterize` で直接書く（場所はグリフごとに別なので、書き込みは重ならない）。最後に、空けた `GlyphInstance` を埋める。レンダラは、そろっていない表示リストを受け取ると不変条件の違反にする（`Invariant.Fail`）
- **`ResolveGlyphs` が書き換えるもの（PR #219 のレビュー）:** 測った後に要らないと分かったグリフ（インクの無いグリフ、アトラスが断ったグリフ）は、今の `DrawText` と同じく `GlyphInstance` を残さない。`ResolveGlyphs` は空けた `GlyphInstance` の並びを詰め、色のグリフが出た所では run を割る。そのため表示リストの run は、`GlyphInstance` の範囲と種類の表として持ち、`ResolveGlyphs` がその表を作り直す（形は実装で決める）。レンダラとダメージの合成が読む `GlyphInstance` と run の表は、`ResolveGlyphs` の後のものである。大きさ 0 の `GlyphInstance` を残す形は採らない（シェーダが空白ごとにインスタンスを処理し続ける）
- **色のグリフ（Q7）:** 絵文字もまとめに入れる。どのプロセスもまだ描いていない絵文字は 1 つ 0.49〜0.66 ms（T6）で、単色のグリフの約 5 倍なので、新しい絵文字が一面に並ぶフレームほど並べる効果が大きい。色のグリフかどうかは描いた後で分かるので、`ResolveGlyphs` は、色のグリフが出た所でその run を分ける（色のグリフは整数の画素に置く。上の「色のグリフ」）。これが起きるのは色のフォントで書いた run だけである
- **スレッドの数とワーカー（Q3・Q4）:** UI スレッドを含めて、論理コア数 ÷ 2 を 1〜4 本に収めた数（Chromium の raster のワーカーと同じ決め方、`content/browser/gpu/compositor_util.cc` 402〜434 行目）。4 本で 2.7 倍、8 本で 3.5 倍と伸びが小さくなるので、4 本までにした。ワーカーは .NET のスレッドプールではなく専用の常駐スレッドで、初めて要るときに作り、仕事の無い間は待つ。UI スレッドは渡した後、自分も 1 本として描く。スレッドプールは、アプリの仕事で埋まるとフレームが待たされる
- **スレッドごとのラスタライザ（Q5）:** `GlyphAtlas` にラスタライザを作る関数（`Func<IGlyphRasterizer>`）を渡すと、アトラスはスレッドごとに 1 つ作る。`IGlyphRasterizer` は 1 本のスレッドで使う（作業領域を持つ）が、別々の実装のインスタンスは別々のスレッドで同時に使えることを契約にする。今の `GlyphAtlas(IGlyphRasterizer)` は、1 本だけで描く形として残す
- **ワーカーとラスタライザの寿命（PR #219 のレビュー）:** 作る関数を渡したアトラスは `IDisposable` で、作ったラスタライザとワーカーを持つ。ワーカーのスレッドは `IsBackground` で、アプリの終了を止めない。`Dispose` はワーカーを止めて終わるのを待ち、作ったラスタライザのうち `IDisposable` のものをすべて `Dispose` する（DirectWrite のラスタライザは、共有のファクトリに登録したメモリのフォントのローダーを、`Dispose` で解除する）。`Dispose` しなければ、プロセスの終わりまで残る。スレッドを作れなかったとき（`Thread.Start` の失敗）は、ワーカーなしで UI スレッドだけで描く。1 つのラスタライザを渡したアトラスは、今と同じくラスタライザを持たない（呼び出し側が `Dispose` する）
- **並べる閾値（Q6）:** 1 フレームの新しいキーが 2 個以上のときワーカーに渡し、1 個なら UI スレッドだけで描く（`GlyphAtlas.ParallelThreshold`）。T5 の実装で 2〜4 個を測ると、どれもワーカーに渡したほうが速かった。游ゴシック 16 px、4 本、21 プロセスの中央値で、2 個は 130 µs（UI スレッドだけなら 146 µs）、3 個は 188 µs（222 µs）、4 個は 247 µs（308 µs）。2 本なら 2 個は 88 µs だった。1 個は分けられないので渡さない（`docs/benchmarks/t5-glyph-workers.md`）
- **グリフの分け方（行 T23、Issue #1967）:** 初めてのフォントで描くスレッドは、そのフォントの face を作る。これに約 0.6 ms かかる。グリフを 1 つずつ順に分けると、フォントの多いフレームでは、4 本が同じフォントの face をそれぞれ作り、4 本でも 1 本より速くならない。そこで、フォントのグリフは 1 本のスレッドにまとめる。スレッドはフォントの番号で決め、フレームが変わっても同じにするので、前に作った face を使える。そのフレームの新しいグリフのうち、スレッド 1 本分（スレッドの数で割った数）より多くを持つフォントだけは、今までどおり全部のスレッドに分ける。1 つのフォントの 431 グリフ（T5）を 1 本で描くと、分けた時より遅いためである。アトラスの場所は UI スレッドが要求の順に取るので、分け方を変えても絵は変わらない
- **断られたグリフ（M1a の Grill）:** アトラスの上限で断られたグリフは、箱の大きさをそのフレームの間だけ覚え、同じフレームの次の要求はラスタライズせずに断る
- **アロケーション:** 待ちの表とまとめる表は、表示リストとアトラスが持つ配列を使い回す。すべてのグリフがアトラスにある定常状態のフレームでは、`ResolveGlyphs` は何もせず、アロケーションは 0 のまま
- **DirectWrite のプロセスをまたぐ共有:** 頼らない。T5 の試作では、多くの大きさを描いた後、ほかのプロセスが描いた大きさでも 1 グリフ約 50 µs（T4 では 1.5〜3 µs）で、数時間前の大きさは初めての費用に戻っていた。0〜300 秒の待ちでは変わらなかったので、時間ではなく、どれだけ描いたかで効き方が変わる
- **ほかの OS:** macOS の Core Text（行 P06）と Linux の FreeType（行 P04）のラスタライザも、同じ契約（スレッドごとに 1 つ）で作る
- **正しさの確かめ（PR #219 のレビュー）:** DirectWrite のスレッドは文書に無く、根拠は Skia の呼び方だけなので、速さとは別に正しさを確かめる。同じ入力（S8b の画面の 40 行を 3 つの倍率で、と絵文字の行）を、ワーカー 0 本と 4 本でアトラスに入れ、ページの画素と `GlyphInstance` が 1 バイトも違わないこと。それを数百回繰り返し（毎回新しいアトラスとラスタライザで、各スレッドが最初のグリフで font face を作り、メモリのフォントのローダーを登録するところも含めて）、一度も食い違わず、例外も出ないこと。Skia の根拠は `CreateGlyphRunAnalysis` などの呼び出しだけで、XylemUI のようにスレッドごとに別のローダーを共有のファクトリに登録・解除する形は試していないため、そこも確かめに入れる
- **比べ方と測るもの:** T5 の受け入れは Issue に書く。S8b の 1 画面ずつ送る場面の最悪のフレーム、閾値の前後（1〜8 個。2〜4 個の境目を測って閾値を決める）、絵文字が一面に並ぶフレーム、定常状態のアロケーション、コア数による違い（1〜4 本）を測る

**S8a（C# 版で検証済み、Issue #44）:** CPU 側の `GlyphAtlas` は 8 ビットのカバレッジを 1 つのピン留めした配列（`GC.AllocateArray(pinned: true)`、既定 1024 × 1024）に持ち、FreeType の出力を直接写す。グリフは棚詰め（行に左から並べ、行の高さは最も高いグリフ。周りに 1 画素の余白）。キーは（フォント、グリフ、画素の大きさ）。T4 で横のサブピクセルの段階が加わり、大きさは `float` になった（`GlyphKey`、下の「グリフの描き方」）。2 回目の要求はラスタライズせずに同じ領域を返し、新しく詰めたインクのある領域だけが `DirtyRegions` に積まれる。満杯のアトラスは新しいグリフを断る（`false`）。インクのないグリフ（空白）は場所を取らないので、満杯でも常に通る。アトラスより幅の広いグリフは、行を進める前に断る（行を無駄にしない）。追い出しは S8b（GPU のテクスチャと一緒に）

**追い出し（S8b の Grill でオーナーが決定）: ページ + プロット単位の LRU（Skia の `GrDrawOpAtlas` と同じ）。** アトラスは決まった大きさのページ（テクスチャ）の集まりで、各ページを決まった大きさのプロットに分け、プロットの中にグリフを詰める。プロットは最後に使ったフレームを持つ。空きが無いとき、そのフレームで使っていない最も古いプロットを空けて使う。全プロットがそのフレームで使用中ならページを足す（上限を超えた分は一時的に許し、使われなくなったページを後で捨てる）。比べた方式と却下の理由: 満杯で全消去、または Impeller の「拡大して最大なら作り直す」は、作り直すフレームでそのフレームのグリフをまとめてラスタライズし直す（日本語の画面で数百グリフ × 約 20 µs）ので §11.3 のフレーム予算を超える。GPUI の「ページを足し続け、自動では追い出さない」はメモリが増え続け §5.3 の目標を守れない。WebRender の項目ごとの LRU は、任意の大きさの空きを再利用するアロケータの断片化の管理が要り、プロット単位で足りる。ページとプロットの大きさ・ページの上限は、S8b で日本語の画面を使って測って決める

**`TextLayout` が覚える置き場（行 R12、Issue #1373）:** 描く関数の文字（§3.2「描く関数から折り返した文字を使う」）は、前に描いた字の四角（画面の位置とアトラスの中の位置）を `TextLayout` が覚える。次のフレームは、字ごとにアトラスを引かずにその四角を写す。スクロールバーの矢印、チェックボックスの印、評価の星などは、毎フレーム同じ字を描く。

- **いつまで使えるか:** アトラスは、プロットを空ける時とページを捨てる時に世代の番号（`GlyphAtlas.Generation`）を進める。番号が同じなら、覚えた置き場には同じ字がある。Skia も、並びごとに置き場とアトラスの世代を覚える（`src/gpu/ganesh/text/GlyphData.cpp` 188〜259 行目）。字を忘れる処理を後の行で足す時は、そこでも番号を進める
- **追い出しから守る:** 覚えた置き場で描いたフレームも、その字のあるプロットに「このフレームで使った」と書く。プロットごとに 1 回だけ書く
- **写せる条件:** 拡大率、カバレッジの種類、白黒かどうかが同じで、行の左端とベースラインが画素の単位で同じこと。字が 1 つの行は、¼ 画素の段が同じなら、整数の画素だけ動いた時も写せる。スクロールで動く矢印や印がこれに当たる。色のグリフは、文字の色も同じ時だけ
- **覚えない時:** 行が 2 つ以上の文字、範囲や選択のある文字、カバレッジの種類が混ざる行。描いたフレームで、まだアトラスに無い字か、断られた字があった時も覚えない。字が 2 つ以上の行は、同じ所に 2 回描いてから覚える。毎フレーム動く行の四角を、使わないのに写さないためである
- **切り抜きで字を省いた行（行 T25）:** 覚えた四角は、同じ切り抜きの、同じ横の位置でだけ写す。切り抜きが変われば、アトラスを引いて描き直す
- **文字の葉には足さない:** 葉ごとのメモリが増えるためである。変わらない葉の描画は、行 R6 の部分木の使い回しで省く
- **デバイスの喪失:** 影響しない。アトラスの画素と置き場は CPU の側にあり、GPU のテクスチャだけを作り直す

**アンチエイリアス（S8b の Grill でオーナーが決定）: グレースケール。** 1 画素 1 値のカバレッジで透過を合成する。透過の背景・変換・アニメーションでも崩れず、3 つの GPU バックエンドで同じになる。Windows では、条件がそろうときだけ ClearType で描く（下の「ClearType」、行 T2）

**ClearType（T2 の Grill でオーナーが決定、Issue #178）:** 比べた版は T4 と同じ（Zed v1.24.3 の GPUI、Avalonia 12.1.4、Flutter 3.47.7）。

- **使うか:** Windows では使う。GPUI（不透明なウィンドウで、`crates/gpui/src/window.rs` 4813〜4830 行目）と Avalonia（既定の `SubpixelAntialias`、`src/Skia/Avalonia.Skia/GlyphRunImpl.cs` 108〜113 行目と 134〜142 行目）が使い、Windows の他のアプリの見た目に合う。Flutter は使わない（Impeller はいつも `kAntiAlias`、`impeller/typographer/backends/skia/typographer_context_skia.cc` 265 行目）。macOS は使わない（GPUI も使わない、`crates/gpui_macos/src/window.rs` 1905 行目）。Linux は行 P04 で、wgpu がデュアルソースのブレンドを持つときだけ使う（GPUI と同じ）
- **使う条件:** Windows のフォントのスムージングが有効で（`SPI_GETFONTSMOOTHING`。無効なら下の「なめらかにしない設定」の白黒、行 T8）、次の 3 つがそろうときだけ ClearType、どれかが欠ければグレースケール。(1) と (2) は GPUI と同じで、(3) は XylemUI が足した。(1) Windows のフォントのスムージングの設定が ClearType（`SystemParametersInfoW(SPI_GETFONTSMOOTHINGTYPE)` が `FE_FONTSMOOTHINGCLEARTYPE`。GPUI の `crates/gpui_windows/src/direct_write.rs` 1882〜1897 行目も同じ値を読む。いつ読むかは下の「読む単位と時機」）。(2) ウィンドウが不透明。§13.2 の Mica のように背景を DWM が描くウィンドウでは、文字はグレースケールになる。(3) 画素の並びが RGB か BGR（`IDWriteRenderingParams::GetPixelGeometry` が `FLAT` でない）。GPUI は `GetPixelGeometry` を BGR の入れ替えにだけ使い（`directx_renderer.rs` 863 行目）、`FLAT` の画面にも横の RGB の並びの色を出す。Avalonia は Windows の設定を読まず、いつも横の RGB で描く（`SKPixelGeometry.RgbHorizontal`）が、利用者が切った設定に従う GPUI の形にする。ウィンドウの層（`Win32Window.TextRendering`、型は `XylemUI.Text` の `TextRenderingParameters`）が、この条件からウィンドウの `GlyphCoverage` を決め、`DisplayList.DrawText` に渡す。レンダラは同じ値（`D3D11Renderer.TextRendering`）から、ガンマ・2 つのコントラスト・BGR かどうかを受け取る。値が変わると、ウィンドウは `TextRenderingChanged` を出す
- **読む単位と時機（T2 の Grill の Q9 でオーナーが決定）:** 画素の並び・ガンマ・コントラストは、ウィンドウのいるモニタの値を `IDWriteFactory::CreateMonitorRenderingParams(HMONITOR)` で読む。モニタごとに画素の並びが違うことがあるためである。GPUI は起動のときに 1 回、モニタを指定しない `CreateRenderingParams` で読み（`directx_renderer.rs` 853〜865 行目。ClearType の設定は `direct_write.rs` 184 行目）、そのあと設定を変えても、別のモニタに移っても読み直さない（`WM_SETTINGCHANGE` で読み直すのはホイールの設定だけ、`system_settings.rs` 38〜43 行目）。XylemUI は、ウィンドウを作ったとき、ウィンドウが別のモニタに移ったとき（`WM_DPICHANGED`。DPI が同じモニタの間では `WM_DPICHANGED` が来ないので、`WM_WINDOWPOSCHANGED` で `MonitorFromWindow` が変わったときも）、`WM_SETTINGCHANGE`（フォントのスムージングの設定が変わったとき。スムージングが有効かどうか（行 T8）も同じときに読む）に読み直す。ガンマとコントラスト（下の「ガンマとコントラスト」）も同じ単位と時機で読む。T2 では、ウィンドウを作ったときと `WM_SETTINGCHANGE` を入れる。モニタを移ったときの読み直しは、行 W1 で入れた（§6.1.1「Windows の表示の倍率」）。`GlyphCoverage` が変わると、そのあとのグリフは新しいキー（もう一方の種類のページ）で描かれる。古い種類のグリフはそのページに残り、その種類に場所が要るときにアトラスの LRU で追い出される（消すための処理は足さない）。ページは種類ごとに上限までなので、使わなくなった種類のページは、多くてその上限までメモリに残る（T2 の実装で、種類ごとにページの列を持つ形から分かった。`GlyphAtlasTests.TryGet_KindsAreBoundedOnTheirOwn`）。上限は、既定で定常状態に、グレースケールが 4 MB（1 MB のページを 4 枚）、ClearType が 16 MB（1 MB のページを 16 枚）、1 フレームが求めるときだけその 2 倍まで。CPU のピン留めした配列と GPU のテクスチャ配列の両方に載る。種類が切り替わった後は、2 つの種類の分（定常状態で合わせて 20 MB）が残りうる（T6 のレビューで、それまで「どちらも 4 MB、合わせて 8 MB」と書いていた誤りを直した）
- **グリフとアトラス:** ClearType のグリフは、DirectWrite の `DWRITE_TEXT_ANTIALIAS_MODE_CLEARTYPE` と `DWRITE_TEXTURE_CLEARTYPE_3x1`（1 画素 3 バイト）で描き、R8 のアトラスとは別の、`R8G8B8A8_UNORM` のページのテクスチャ配列に 1 画素 4 バイトで入れる（GPUI の `directx_atlas.rs` 189〜193 行目と同じ）。`GlyphKey` にカバレッジの種類（`GlyphCoverage`）が加わる。そのグリフのメモリは 4 倍になる。ClearType のページは一辺がグレースケールのページの半分（既定 512 px）で、1 枚のバイト数はグレースケールのページと同じ（既定 1 MB）。種類ごとの上限の枚数は 4 倍（既定 16 枚）なので、プロットの数（64）とメモリの上限（16 MB）は 1024 px のページのときと変わらず、ページは使った分だけ取る（T2 のレビューでオーナーが決定、Q10。1024 px の RGBA のページでは、1 行のテキストのためにアイドルのプライベートメモリが 9.5 MB 増え、§11.3 の目安の 64 MB を超えた。512 px にすると、増えなかった）。GPUI は 1024 px の RGBA のテクスチャから始める（`directx_atlas.rs` 164〜174 行目）が、CPU 側の写しを持たない。1 つの `GlyphAtlas` が種類ごとのページの列（`R8` と `R8G8B8A8`。T6 で色のグリフの BGRA の列が加わる）を持ち、`AtlasGlyph` と `GlyphInstance` のページの番号は、その種類の列の中の番号である（GPUI の `directx_atlas.rs` 21〜23 行目も、1 つのアトラスに種類ごとのテクスチャの列を持つ）。ページの id はプロセスの中で一意のまま。`GlyphRun` のコマンドがカバレッジの種類を持ち、レンダラはその種類のテクスチャ配列（`R8` か `R8G8B8A8`）を結びつけて描く
- **ブレンドと描く順:** ClearType のグリフの並びは、デュアルソースのブレンド（`SRC1_COLOR` と `INV_SRC1_COLOR`、アルファは書かない。GPUI の `directx_renderer.rs` 1513〜1530 行目）で描く。DisplayList の順は保ち、ブレンドの状態が変わる所でだけ描画を分ける（グレースケールのグリフと矩形は 1 回の描画のまま）。デュアルソースのブレンドは Direct3D 10 の API にある（`D3D10_BLEND_SRC1_COLOR`）。XylemUI のシェーダは機能レベル 10 で、T2 で、WARP とハードウェア（NVIDIA GeForce RTX 3060 Ti）の両方で、機能レベル 10.0 だけを求めたデバイスでも、色ごとの合成が CPU で同じ式を計算した結果と各色 1/255 以内で合うことを確かめた（`ClearTypeRenderTests`）
- **補正と位置:** 色ごとに補正する（GPUI の `apply_contrast_and_gamma_correction3`。コントラストは `IDWriteRenderingParams1::GetEnhancedContrast`、ガンマの比は T4 と同じ）。BGR の画面ではシェーダで並びを入れ替える。¼ 画素の 4 段階のサブピクセル位置は ClearType でも同じに使う（GPUI と同じ）
- **透過・変換・レイヤー:** 不透明度・変換・画面外のレイヤーの中のグリフはグレースケールで描く。LCD のカバレッジは下の画素の色が分からないと正しく混ぜられないためである（Avalonia もレイヤーでない画面外の描き先で切る、`DrawingContextImpl.cs` 1509 行目）。DisplayList はまだこの 3 つを持たないので、契約だけを今決め、実装は、この 3 つを入れる行 R4 で行う（§5.0「描く語彙とオフスクリーンの層」、D10 の Grill）。層と不透明度は R4c、変換は R4d で入れる（§5.0「層・クリップ・変換・`DrawingContext` の API」）
- **比べ方と測るもの:** T2 の受け入れは Issue に書く。T4 の場面（`benchmarks/compare/text.ps1`）で GPUI と Avalonia（どちらも LCD）と並べ、WARP の読み戻しで色ごとの合成を CPU の合成と比べ、アトラスのメモリ・描画の回数・初めてのラスタライズを測る。T2 で測ると、125 % の T4 の場面の 16 行は、白地でも黒地でも GPUI と同じ画素になった（行の縦の位置だけが違う）。アトラスは、游ゴシックの 150 % の画面で 3.0 MB（1024 px を 3 枚）から 12.0 MB（512 px を 12 枚）になり、追い出しは 0 のまま。アイドルのプライベートメモリは、ClearType で 59.0〜59.4 MB、グレースケールで 57.9〜59.2 MB（§11.3 の目安の 64 MB 以下）。1 フレームの描画は 1 回から 2 回になり、`Draw` の CPU の時間に差は見えず、GPU の時間は 384 グリフの場面で 0.009〜0.011 ms 増えた。初めて出るグリフは、同じ大きさのグレースケールの 1.05〜1.21 倍だった（`docs/benchmarks/t2-cleartype.md`）

**色のグリフ（T6 の Grill でオーナーが決定、Issue #187）:** 比べた版は T4 と同じ（Zed v1.24.3 の GPUI、Avalonia 12.1.4 の SkiaSharp 3.119.4 が使う Skia m119、Flutter 3.47.7）。形式と描き方の理由は §4.6。

- **描き方（PR #192 で Q11、オーナー決定）:** Windows のラスタライザは、`IDWriteFactory4::TranslateColorGlyphRun` で色のグリフを COLRv0 の層（と色の無い部分の輪郭）に分け、層ごとに `CreateGlyphRunAnalysis` でグレースケールのカバレッジを作り（GPUI が層に使う形: `NATURAL_SYMMETRIC`、grid fit は既定、`direct_write.rs` 956〜967 行目）、層の色で premultiplied の BGRA に CPU の上で順に重ねる（"over"）。GPUI は層を GPU で重ねて CPU に読み戻す（885〜1080 行目）。Direct2D・WIC・COM は使わない。T6 で測ると、初めて出る絵文字 1 つは、どのプロセスもまだその大きさで描いていないとき中央値 0.49〜0.66 ms、ほかのプロセスが描いた後は 13〜41 µs、同じプロセスで 2 回目は 10〜30 µs で、最初の絵文字でプライベートメモリは 0.2〜0.4 MB 増えた（`docs/benchmarks/t6-color-glyphs.md`）。COLRv1 か SVG だけを持つグリフは色のグリフとして見分けられず、輪郭を文字の色で描く（§4.6 の縮退動作、行 T11）。PNG のビットマップは下の「PNG のビットマップ」
- **COM の初期化:** PR #188 のレビューの後に Q8 で、WIC のために UI スレッドで `OleInitialize`（STA）を呼ぶと決めた。Q11 で Direct2D と WIC を使わなくなったので、T6 では COM を初期化しない。UI スレッドの STA（GPUI・Avalonia・Flutter はどれも UI スレッドで COM を STA で初期化する。GPUI は `crates/gpui_windows/src/platform.rs` 182 行目、Avalonia は `src/Windows/Avalonia.Win32/OleContext.cs` 29 行目、Flutter のランナーは `windows/runner/main.cpp` 18 行目）は、それを使う最初の行で入れる。最初の行は I1c の DirectManipulation で、`XylemApp.Run` が `OleInitialize` を呼ぶ形で入れた（§7「タッチとペン」の I1c、Issue #400）。行 PL1 で、呼ぶのは Windows のホスト（`Win32PlatformApp`、§6.0）になった。後のクリップボード・ドラッグアンドドロップ・UIA（行 P02b・DD1・P02g）も、それを使う。T6 の実装で分かったこと: .NET はスレッドを COM の MTA で始めるので、UI スレッドで `OleInitialize` を呼ぶと `RPC_E_CHANGED_MODE` が返る（NativeAOT でも同じ）。そのため、その行では、ウィンドウを作るアプリの `Main` に `[STAThread]` を付ける（WPF・WinForms・Avalonia と同じ）
- **見分け方:** 色のグリフかどうかは、ラスタライザが決める。`Measure` は、色のフォント（`IDWriteFontFace2::IsColorFont`）のグリフのうち、COLRv0 の層を求めた `TranslateColorGlyphRun` が `DWRITE_E_NOCOLOR` を返さないものを色のグリフとして返す（GPUI と同じ判定、`direct_write.rs` 1562 行目と 1925〜1952 行目）。色のフォントでなければ調べないので、単色のフォントのグリフの費用は増えない（T6 で、初めても 2 回目も main と同じ範囲だった）。run の形式はフラグの重なりで返る（COLRv0 の層は `TRUETYPE | COLR`。Windows 11 26300 の Segoe UI Emoji で確かめた）ので、フラグとして読む（GPUI も `TRUETYPE` を外してから比べる、954 行目）。アトラスは、単色のキーで聞かれたグリフが色のグリフだと分かると、そのキーを色のグリフへの参照として覚え、色のキーで描いて入れる。`AtlasGlyph` は、入れた種類（`Coverage`）を持つ。`DisplayList.DrawText` は、種類が変わる所でグリフの並びを分ける
- **文字の色:** 層の色が文字の色のとき（COLRv0 のパレットの番号 `0xFFFF`、または色の無い輪郭）は、文字の色で描く（Skia も同じ、`SkScalerContext_win_dw.cpp` 2222 行目）。そのため、そうした層を持つ色のグリフだけ、キーに文字の色を入れる（`GlyphKey.TextColor`。`Color` は `XylemUI.Core` にあり、`XylemUI.Text` から参照できないので、詰めた RGB の `uint` で持つ）。キーに入れる色は不透明（アルファ 255）で、文字の色のアルファ（不透明度）は画素のシェーダだけが掛ける。アルファをキーに入れると、文字の色の層に 2 回掛かり、不透明度だけが違う文字が別のグリフになるためである。Windows 11 26300 の Segoe UI Emoji の色のグリフ 3,487 個には、文字の色の層を持つものは無かった。`GlyphAtlas.TryGet` は文字の色も受け取る
- **PNG のビットマップ（T9 の Grill でオーナーが決定、Issue #207）:** COLRv0 の層を持たず、PNG の絵を持つグリフ（sbix・CBDT）を、色のグリフとして描く。PNG の絵は、IM1 から画像と同じ Wuffs で読む（§5.0.4。T9 の自前のデコーダは、ゴールデン画像の読み手として `XylemUI.Testing` に移した、§12.3）。Flutter と Avalonia は Skia の DirectWrite の経路で描き（`src/ports/SkScalerContext_win_dw.cpp` 1727〜1775 行目と 2346〜2381 行目）、GPUI は描かない（輪郭を黒で描き、輪郭が無ければ何も描かない、`direct_write.rs` 752〜814 行目）。T9 の試作で Noto Color Emoji の CBDT 版を読むと、DirectWrite は色のフォントとして扱い、グリフの形式は PNG だけ（輪郭が無い）、PNG の段は 109 ppem の 1 つだけだった
  - **見分け方:** 色のフォントのグリフで、COLRv0 の層が無く（`TranslateColorGlyphRun` が `DWRITE_E_NOCOLOR`）、`IDWriteFontFace4::GetGlyphImageFormats` が `DWRITE_GLYPH_IMAGE_FORMATS_PNG` を含むものを、PNG の色のグリフとする。COLRv0 の層があれば層で描く（Skia も COLRv0 を PNG より先に試す、1796・1810 行目）。JPEG・TIFF・premultiplied の BGRA の形式は描かない（Skia も描かない）
  - **読み方:** `IDWriteFontFace4::GetGlyphImageData` で、描く大きさ（`PixelSize` を切り上げた整数の ppem）の PNG を取り出す。段は DirectWrite が選ぶ。段が複数あるとき（sbix には 20・32・40・64・96・160 ppem などが入る）にどの段を返すかは、文書（`IDWriteFontFace4::GetGlyphImageData`）に書かれていない。T9 の実装で、20 と 64 ppem の段を持つ試験用のフォント（`XylemUITestBitmap.ttf`）で測ると、求めた ppem 以上でいちばん小さい段を返し、どの段より大きければいちばん大きい段を返した（1〜20 ppem で 20、21〜300 ppem で 64。Windows 11 26300）。PNG があるかは、`GetGlyphImageFormats` にすべての大きさ（1〜65,535 ppem）を範囲として渡して聞く。この呼び出しは範囲の中の段の形式だけを返し、10〜10 ppem では PNG が無かった。縮める比は返った段の `pixelsPerEm` から計算するので、どの段が返っても大きさは合う（PR #208 のレビュー）。PNG は、`XylemUI.Text` の自前のデコーダー（`ZLibStream` で展開する）で premultiplied の BGRA にする。WIC は使わない（T9 の試作で、WIC は最初の 1 回が 3.7〜4.0 ms で COM が要り、2 回目からも 53 µs。自前は 1 回目 134〜152 µs、2 回目から 23 µs で、2,000 グリフの画素は WIC と 1 バイトも違わなかった。プライベートメモリは自前 +0.3 MB、WIC +0.1〜0.2 MB、実行ファイルは自前 +120 KB）。Flutter と Avalonia も、OS のデコーダーではなく Skia に組み込んだ libpng で読む。デコーダーは PNG の仕様のすべての形（色の種類 0・2・3・4・6、ビット深度 1〜16、パレットと `tRNS`、Adam7 のインターレース）を読む。16 ビットの値は `(v + 128) / 257` で 8 ビットに丸める。色を補正するチャンク（`gAMA`・`sRGB`・`iCCP`・`cHRM`）は読み飛ばし、色は sRGB として扱う（Skia の libpng も既定では色を変換しない）。PNG はフォントの中にあり、アプリが同梱するフォントや利用者のフォントから来るので、信頼できない入力として上限を決める（`.cursor/rules/dependencies.mdc` が HarfBuzz について言うのと同じ理由。PR #208 のレビュー）。(1) 大きさ: IHDR の幅と高さは、それぞれ 1 以上で、返った段の `pixelsPerEm` の 4 倍と 4,096 の小さい方以下。展開した後のバイト数（Adam7 の 7 つの段を含む）は 64 ビットで計算する。(2) 展開の量: `ZLibStream` の出力は、IHDR から計算した期待のバイト数だけを読み、それ以上は読まない（期待より短ければ壊れている）。期待のバイト数が、圧縮されたデータの 1,032 倍（deflate が広げられる上限）と 1,024 バイトの和を超えるときは、確保も展開もせずに壊れている。4 MB を超えて広げた作業領域は、その画像の後で小さく戻す（PR #212 のレビューで、68 バイトの PNG が展開の前に 128 MB を確保させ、それがラスタライザの間ずっと残ることが見つかった）。(3) チャンク: どのチャンクの長さも、PNG のデータの残りを超えない。IDAT は続けて並び、合計は PNG のデータの長さを超えない。IHDR が先頭に 1 つだけある。必須のチャンクの CRC が合わないとき（補助のチャンクなら、そのチャンクだけを読み飛ばす。libpng と同じ扱い。PngSuite の `xhdn0g08` と `xcsn0g01` はデータの形が正しく、CRC を見なければ読めてしまう）、色の種類とビット深度の組が仕様に無いとき、圧縮と前処理の方法が 0 でないとき、パレットの画像にパレットが無いとき、行の前処理の種類が 0〜4 でないときも、壊れた PNG とする。このどれかを満たさない PNG と、展開に失敗した PNG を「壊れた PNG」とし、そのグリフの絵が無いものとして輪郭で描く（輪郭が無ければ何も描かない）。例外は投げない。PNG の適合テスト画像（PngSuite）で、すべての形を確かめる。テストに入れる画像は、取得元（http://www.schaik.com/pngsuite/ の `PngSuite-2017jul19.tgz`）・版・ライセンス（同梱の `PngSuite.LICENSE`: 「Permission to use, copy, modify and distribute these images for any purpose and without fee is hereby granted.」、(c) Willem van Schaik, 1996, 2011）を `tests/XylemUI.Text.Tests/` の README に書く（同梱フォントの `OFL.txt` と README と同じ形）。上限のそれぞれを超える最小の PNG（数百バイト）もテストに入れる。デコーダーを `XylemUI.Text` に置くのは、Linux の FreeType の CBDT（v1.x）でも使うためである
  - **縮め方:** 絵を、描く大きさと段の大きさの比（`PixelSize` / `pixelsPerEm`）で、premultiplied のまま面積の平均で縮める（縮めた 1 画素に重なる元の画素を、重なった面積の割合で混ぜる）。Skia は `drawImage` の既定のサンプリング（最近傍）で縮める（2346〜2381 行目）が、T9 の試作で 109 ppem から 16〜24 px に縮めると、最近傍はふちがギザギザになり細部が欠けた。段より大きく描くとき（比が 1 を超えるとき）は、双線形で拡げる（面積の平均で拡げると最近傍と同じになるため。PR #208 で Q4、オーナー決定）
  - **位置と白黒:** 絵の原点（`horizontalLeftOrigin`、段の画素で絵の左上から）に同じ比を掛けて箱の位置にし、ほかの色のグリフと同じく整数の画素に置き、色のページに入れる。Skia は PNG の絵もサブピクセルの位置にずらす（`isSubpixel()` のとき `translate`）が、XylemUI は T6 で決めたとおり整数の画素に置く。文字の色の層は無いので、キーに文字の色は入らない。白黒の設定（下の「なめらかにしない設定」）でも絵は同じに描く（PNG は絵なので、COLRv0 の層のように白黒にはしない。Skia も PNG の絵は設定によらず同じ最近傍で描く。PR #208 で Q5、オーナー決定）
  - **測るもの:** T9 の受け入れは Issue に書く。初めて描く PNG のグリフの費用（新しいプロセスで）、プライベートメモリ、実行ファイルの大きさを測り、テストには fontTools で作った小さな sbix のフォント（`tests/XylemUI.Text.Tests/Fonts/XylemUITestBitmap.ttf`）を使う。T9 の実装で測ると（`docs/benchmarks/t9-png-glyphs.md`）、PngSuite の正しい 162 枚は WIC と同じ画素（16 ビットは設計の丸めで比べた）、壊れた 14 枚はどれも壊れた PNG になった。Noto Color Emoji の PNG のグリフは、読むのに 27〜31 µs、16〜48 px に縮めるのに 39〜68 µs（150 px に拡げるのは 280 µs）。10 MB のこのフォントを初めて開くのに、DirectWrite の `CreateFontFace` が 4.2〜5.4 ms かかった。`XylemUI.E2E.exe` は 36,864 バイト大きくなった（`XylemUI.E2E` はもともと `ZLibStream` を使っていた。使っていないアプリでは +120 KB ほど）
- **位置:** 色のグリフは ¼ 画素の段階を作らず、ペンを最も近い整数の画素に丸めて置く（GPUI と同じ。`crates/gpui/src/window.rs` 4850〜4856 行目で、`round_half_toward_zero` で丸め、段階は 0）。Skia は色のグリフも段階だけずらすが、1 画素 4 バイトで大きいグリフに 4 段階を作るとアトラスが最大 4 倍になるので、GPUI の形にした（T2 でメモリの目安を超えかけた）
- **アトラスと描画:** `GlyphCoverage` に 3 つ目の種類 `Color` を足す。ページは ClearType と同じ形（一辺がグレースケールの半分の 512 px、1 枚 1 MB、上限 16 枚）。画素のシェーダは、テクセル（premultiplied）に文字の色のアルファ（不透明度）を掛ける。ブレンドはグレースケールと同じ `ONE, INV_SRC_ALPHA` なので、色のグリフはグレースケールのグリフと矩形と同じ描画に入る。色のグリフは ClearType で描かない（GPUI も Skia も、色のグリフは ARGB で持つ）。色のページのメモリの上限は、ClearType と同じく定常状態で 16 MB で、3 つの種類を合わせると、定常状態で多くて 36 MB（CPU と GPU のそれぞれに）
- **比べ方と測るもの:** T6 の受け入れは Issue に書く。T4 の場面に絵文字の行を足し、Flutter・Avalonia・GPUI にも同じ行を足して並べる。初めて出る絵文字のラスタライズの時間、単色のグリフの初めての費用の増え方、アトラスのメモリ、アイドルのメモリ（§11.3）を測る（`docs/benchmarks/t6-color-glyphs.md`）

**なめらかにしない設定（T8 の Grill でオーナーが決定、Issue #199）:** Windows の「スクリーン フォントの縁を滑らかにする」を切ると（`SystemParametersInfoW(SPI_GETFONTSMOOTHING)` が `FALSE`）、文字を白黒で描く。比べた 3 つ（GPUI・Flutter・Avalonia）はこの値を読まずになめらかに描くが、Windows の主なアプリは従う（Chromium は `ui/gfx/font_render_params_win.cc` 78〜93 行目、Firefox は `gfx/thebes/gfxDWriteFonts.cpp` 36〜57 行目、WPF は `WpfGfx/core/common/display.cpp` 1771〜1799 行目）。T2 で利用者が切った設定に従う形にした（上の「ClearType」）のと同じ理由である。

- **読む値と時機:** スムージングが無効なら、ClearType の種類（`SPI_GETFONTSMOOTHINGTYPE`）によらず白黒にする（Chromium も種類はスムージングが有効なときだけ見る）。値を読めなければ有効とみなす（種類を読めないときに ClearType とみなす GPUI の形と同じ向き）。従う 3 つはこれと逆で、読めなければ白黒になる（Chromium は `SystemParametersInfo(...) && enabled`、WPF は初期値が `BiLevel`、Firefox は `DEFAULT_QUALITY`）。この呼び出しが失敗することはほぼ無く、Windows の既定は有効なので、XylemUI は既定の見た目の側に倒す（PR #200 のレビュー）。読む時機は ClearType の設定と同じ（ウィンドウを作ったときと `WM_SETTINGCHANGE`）。`TextRenderingParameters` は白黒かどうか（`IsAliased`）を持ち、値が変わるとウィンドウは `TextRenderingChanged` を出す。白黒のときの `Coverage` は `Gray`
- **描き方:** DirectWrite の `DWRITE_RENDERING_MODE1_ALIASED` と `DWRITE_TEXTURE_ALIASED_1x1` で描く（Firefox の WebRender、Skia の白黒の経路と同じ、`src/ports/SkScalerContext_win_dw.cpp` 331〜337 行目）。カバレッジは 0 と 255 だけになる。WPF は既定の文字配置（Ideal）ではグレースケールにするが、それは WPF の文字配置では白黒を描けないためで（`glyphrunslave.cpp` 730〜776 行目）、XylemUI の `IDWriteFactory3::CreateGlyphRunAnalysis` では描けた（T8 の試作、125 %。Skia の注記「`IDWriteFactory2::CreateGlyphRunAnalysis` は白黒が苦手」（1572 行目）の崩れは起きなかった）。描き直しの費用は 0.47〜0.49 µs で、グレースケールと同じだった。測定モードは `NATURAL` のままにする。Skia と Firefox は `ALIASED` を `DWRITE_MEASURING_MODE_GDI_CLASSIC` と組にする（Skia は 331〜337 行目、Firefox は `font.rs` 95〜101 行目）が、PR #200 のレビューの後の試作で、1 つのグリフを描く今の形では、`GDI_CLASSIC` にしても画素は 1 つも変わらなかった（Segoe UI と Yu Gothic UI、12・14・16・20 px、100・125・150 % を、場面の倍率を差し替えて描いた）。縦線の太さは、どの行でも 16 本が同じ幅だった
- **位置:** 白黒のグリフは ¼ 画素の段階を作らず、色のグリフと同じく、ペンを最も近い整数の画素に丸めて置く（`GlyphPosition.Round`、キーの段階は 0）。白黒は ¼ 画素を表せないので、試作で段階を作っても、縦線の位置の誤差は 0.45〜0.50 画素で同じだった。Chromium も、アンチエイリアスしないときはサブピクセルの位置を切る（`third_party/blink/renderer/platform/fonts/win/font_platform_data_win.cc` 61〜69 行目。間隔がそろわなくなるため）
- **送り幅:** 変えない。HarfBuzz の送り幅のまま描き方だけを変えるので、設定を切り替えても文字の幅とレイアウトは変わらない（ClearType とグレースケールを切り替えるときと同じ）。Chromium と Firefox は、Skia の白黒の経路で `DWRITE_MEASURING_MODE_GDI_CLASSIC` の丸めた大きさになる。代わりに、文字の間隔がそろわない。送り幅が端数を持つまま、グリフごとにペンを最も近い画素に丸めるので、隣り合うグリフの間隔は 1 画素の幅でばらつく（試作で、16 個の `l` の間隔は、どの行・どの倍率でも最小と最大が 1 画素違った。100 % の Segoe UI 12 px で 2 と 3 画素、150 % の 20 px で 7 と 8 画素）。Chromium がサブピクセルの位置を切るのはこのばらつきを避けるためで、Chromium は丸めた送り幅の側にいる。XylemUI はばらつきを受け入れる。各グリフは正確なペンの位置から 0.5 画素以内にあり、行の長さはグレースケールと同じになる。丸めた送り幅では、ずれが行の中で足し合わさり、設定を切り替えると折り返しとレイアウトが変わる（PR #200 のレビュー）
- **色のグリフ:** 層も `ALIASED` で描き、層のカバレッジは 0 と 255 だけになる（Skia も白黒のときは層をアンチエイリアスしない、2204 行目）。位置は今と同じ整数の画素
- **キーとアトラス:** `GlyphKey` に白黒かどうか（`Aliased`）を足す。白黒の単色のグリフは、グレースケールと同じ R8 のページに入り、同じ LRU で追い出される（種類を増やさないので、設定を切り替えても残るページは増えず、メモリの上限は変わらない）。白黒の色のグリフは色のページに入り、色のキーも `Aliased` を持つ。描画はグレースケールと同じで、グレースケールの補正は 0 と 1 を変えないので、画素のシェーダもブレンドも変えない。`DisplayList.DrawText` は白黒かどうかを受け取る（ウィンドウが決める。種類と同じ）
- **比べ方と測るもの:** T8 の受け入れは Issue に書く。エージェントはシステムの設定を変えないので、テストと T4 の場面（`--aliased`）は白黒を指定して描く。カバレッジが 0 と 255 だけで、グリフが整数の画素にあり、送り幅がグレースケールと同じことを確かめる。T4 の 16 個の `l` の行で、隣り合う縦線の間隔のばらつきが 1 画素以内で、縦線の太さが行の中でそろうことを、100・125・150 % で確かめる（場面に倍率を指定する引数を足し、システムの表示の倍率は変えない）。初めて描く白黒のグリフの費用（どのプロセスもまだその大きさで描いていないとき）とアトラスのグリフの数を測る。設定を切ったときにウィンドウが描き直すことは、オーナーが設定を切って確かめる。そのとき、Chromium（Edge）の白黒の画素も 1 回取り込んで、参考として並べる。T8 の実装で測ると（`docs/benchmarks/t8-aliased.md`）、3 つの倍率の白地と黒地のどれでも、文字の画素の値は 0 と 255 だけ、間隔のばらつきは 1 画素以内、縦線の太さは行の中でそろった。T4 の場面でラスタライズするグリフは 244 個で、グレースケールの 270〜276 個より 1 割ほど少なく、ページと描画の回数は同じだった。初めて描く白黒のグリフは 85〜104 µs（グレースケールは 103〜124 µs）で、DirectWrite のプロセスをまたぐ共有は描き方ごとなので、設定を切り替えた直後はどのグリフも初めての費用になる（行 T5 の材料）

**グリフの描き方（T4 の Grill でオーナーが決定、Issue #157）:** 比べた版は Flutter 3.47.7（とその DEPS が固定する Skia）、Avalonia 12.1.4（SkiaSharp 3.119.4）、Zed v1.24.3 の GPUI。

- **ラスタライザ:** Windows は DirectWrite（`IDWriteFactory3::CreateGlyphRunAnalysis` でグレースケールのカバレッジを作る）、macOS は Core Text（行 P06）、Linux は FreeType。3 つとも Windows と macOS では OS のラスタライザで描くためである。Flutter は Windows で `SkFontMgr_New_DirectWrite`、macOS で `SkFontMgr_New_CoreText` を使う（`engine/src/flutter/txt/src/txt/platform_windows.cc` 15 行目、`platform_mac.mm` 42 行目）。Avalonia の SkiaSharp は GDI のフォントマネージャを外してビルドし、Windows では DirectWrite で描く（SkiaSharp の `native/windows/build.cake` 64 行目）。GPUI は Windows で DirectWrite、macOS で Core Text、Linux で swash。OS のラスタライザは、フォントの `gasp` 表とフォントに書かれたヒントを使い、Windows の他のアプリと同じ見た目になる。シェーピングは HarfBuzz のまま（§4.1）。Windows の `IGlyphRasterizer`（下の「置き場所」）が、`Font` ごとに DirectWrite の font face を作る。OS のフォント（`Font.FromFile`、§4.5）はそのファイルから（`CreateFontFileReference`）、同梱フォントとテストのフォントはバイト列から写さずに作る（`IDWriteInMemoryFontFileLoader`、`IDWriteFactory5`）。DirectWrite は、ファイルのフォントについて、ある大きさで描いたグリフをほかのプロセスと共有し、メモリのフォントについては共有しない。T4 で測ると、どのプロセスもまだその大きさで描いていないグリフは 1 つ 78〜103 µs（ほぼすべてが `CreateGlyphRunAnalysis`、grid fit を切っても同じ）、どこかのプロセスが描いた後は 1.5〜3.0 µs、同じプロセスで 2 回目からは 1.0〜2.7 µs だった（main の FreeType は初めてでも 4.0〜6.7 µs）。GPUI も Skia（Flutter・Avalonia）も同じ `CreateGlyphRunAnalysis` で描くので、同じ費用を払う（オーナー決定、T4。この値は行 T5 の材料。`docs/benchmarks/t4-glyphs.md`）。Windows と macOS のビルドは FreeType をリンクしない（macOS は P06 で Core Text にするときに外す）
- **位置:** 横に ¼ 画素の 4 段階のサブピクセル位置を作り分け、縦は作り分けない。GPUI（`SUBPIXEL_VARIANTS_X` が 4、`SUBPIXEL_VARIANTS_Y` が 1、`crates/gpui/src/text_system.rs` 49・52 行目）と Impeller（横に ¼ 画素、`impeller/typographer/font_glyph_pair.h` 86〜112 行目と `backends/skia/text_frame_skia.cc` 59〜62 行目）と同じ。グリフの位置を ¼ 画素に丸め、整数の部分にグリフの四角を置き、端数の段階だけずらしてラスタライズしたものをアトラスに入れる（GPUI の `crates/gpui/src/window.rs` 4748〜4757 行目と同じ）。DirectWrite は `CreateGlyphRunAnalysis` の `baselineOriginX` に端数を渡し、FreeType はアウトラインを端数だけ動かしてから描く。ベースラインは整数の画素で、`GlyphInstance` も整数の画素のまま
- **ヒンティング:** Windows は DirectWrite の推奨に従う（`IDWriteFontFace3::GetRecommendedRenderingMode` が返す描き方と grid fit。`OUTLINE` は `NATURAL_SYMMETRIC` に替える。GPUI の `crates/gpui_windows/src/direct_write.rs` 709〜728 行目と同じ）。Skia の DirectWrite の経路も、ヒンティングが「なし」でなければ grid fit を有効にし、描き方をフォントの `gasp` 表と大きさで決める（Flutter の Skia の `src/ports/SkScalerContext_win_dw.cpp` 357〜411 行目）ので、Windows の Flutter と Avalonia も同じ考え方になる。Linux は FreeType の light（`FT_LOAD_TARGET_LIGHT`、縦だけ画素に合わせる。Skia の `kSlight` と同じ、`SkFontHost_FreeType.cpp` 969 行目。Flutter の既定は `kSlight`、`modules/skparagraph/include/TextStyle.h` 319 行目）。大きさや倍率で切り替えない
- **ガンマとコントラスト:** グリフの画素のシェーダで、カバレッジを文字の色で補正する（GPUI の `crates/gpui_windows/src/alpha_correction.hlsl`。Windows Terminal の `dwrite.hlsl` から）。値は、Windows では `IDWriteRenderingParams1` の `GetGamma` と `GetGrayscaleEnhancedContrast` を読む（GPUI の `directx_renderer.rs` 853〜865 行目は起動のときに 1 回読む）。T4 では起動のときに 1 回読み、T2 からは上の「ClearType」の「読む単位と時機」に従って、ウィンドウのいるモニタの値を読み直す。ほかの OS では GPUI の既定のガンマ 1.8、グレースケールのコントラスト 1.0、ClearType のコントラスト 0.5（`crates/gpui_wgpu/src/wgpu_renderer.rs` 2585〜2602 行目。`TextRenderingParameters.Default`）。アトラスは色によって増えない
- **置き場所（T4 の Grill）:** `XylemUI.Text` に `IGlyphRasterizer` を置き、`GlyphAtlas` は FreeType を直接呼ばずにこれを呼ぶ。Windows の実装（DirectWrite）は `XylemUI.Platform.Windows` に置き、`Font` に対応する `IDWriteFontFace3` を手元の表に持つ（`Font` 自身は font face を持たない）。Linux の実装（FreeType）は `XylemUI.Text` に置く（行 P04）。フォントを探すのは F1 の `IFontProvider`（§4.5）、描くのは `IGlyphRasterizer` と分ける。GPUI は 2 つを OS ごとの 1 つの `PlatformTextSystem` にまとめる（`crates/gpui/src/platform.rs` 1441 行目）が、XylemUI は F1 で `IFontProvider` を分けたので、それに並べる。`XylemUI.Text` から DirectWrite を直接呼ぶと、`Text` を Windows の TFM に分けることになり、OS を問わないパッケージ（§4.1）でなくなる。色のグリフは T6 で足した（上の「色のグリフ」）

```csharp
// XylemUI.Text
public interface IGlyphRasterizer
{
    // ペンを整数の画素に置いたときの、グリフのインクの箱（整数の画素）。インクが無ければ幅 0
    GlyphBox Measure(in GlyphKey glyph);
    // カバレッジを destination に書く。Gray は 1 画素 1 バイト、Rgb は 1 画素 4 バイト（R・G・B と使わない 1 バイト）、
    // Color は 1 画素 4 バイト（premultiplied の B・G・R・A）。
    // destination は Measure の箱の大きさで、行は stride バイトずつ離れる
    void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride);
}
// 1 つのインスタンスは 1 本のスレッドで使う。別々のインスタンスは別々のスレッドで同時に使える（行 T5）。
// GlyphAtlas(Func<IGlyphRasterizer> create, ...) はスレッドごとに 1 つ作り、GlyphAtlas(IGlyphRasterizer, ...) は 1 本だけで描く

// カバレッジの種類: グレースケール、ClearType の色ごとのカバレッジ（行 T2）、色のグリフ（行 T6）
public enum GlyphCoverage : byte { Gray, Rgb, Color }

// PixelSize は 1 em の画素数（論理ピクセルの大きさ × スケールファクタ、丸めない）。SubpixelX は横の段階（0〜3、¼ 画素ずつ右へ）
// TextColor は、文字の色の層を持つ色のグリフだけが持つ文字の色（不透明。赤を下位のバイトに詰め、アルファは 255）。ほかのグリフは 0
// Aliased は白黒（Windows のフォントのスムージングが無効、行 T8）。白黒のグリフの SubpixelX は 0 で、Coverage は Gray か Color
public readonly record struct GlyphKey(Font Font, uint GlyphId, float PixelSize, int SubpixelX, GlyphCoverage Coverage, uint TextColor, bool Aliased);

// Left はペンから右へ、Top はベースラインから上へ。IsColor は色のグリフ、UsesTextColor は文字の色の層を持つ色のグリフ
public readonly record struct GlyphBox(int Left, int Top, int Width, int Height, bool IsColor, bool UsesTextColor);
```

  `GlyphAtlas` は `Measure` で箱の大きさを知ってから場所を取り、その場所に `Rasterize` で直接書く（確保もコピーも増やさない）。アトラスのキーは `GlyphKey`。`Rasterize` のカバレッジは、グレースケールが 1 画素 1 バイト、ClearType が 1 画素 4 バイトで、2 つは別のアトラスのページに入る（上の「ClearType」、行 T2）。色のグリフは 1 画素 4 バイトの premultiplied の BGRA で、3 つ目の種類のページに入る（上の「色のグリフ」、行 T6）
- **大きさ（PR #158 のレビュー）:** `GlyphKey.PixelSize` は、論理ピクセルの文字の大きさにスケールファクタを掛けた `float` で、整数に丸めない（§6.1 の Fractional Scaling）。125 % の 14 px は 17.5 px で描く。整数に丸めると、HarfBuzz のアドバンス（フォント単位から正確な大きさで換算する）と最大で半画素ずれる。`DisplayList.DrawText` も同じ `float` を取り、アドバンスをこの値で換算する。GPUI の `RenderGlyphParams` も `font_size`（f32）と `scale_factor`（f32）をキーに持つ（`crates/gpui/src/text_system.rs` 1264〜1273 行目）。DirectWrite は大きさを `float` で、FreeType は 1/64 画素（`FT_Set_Char_Size`）で受け取る。ただし DirectWrite は、ヒントを実行するフォントを描くとき、端数の大きさを整数の画素に丸める（T8 で、游ゴシックの 2,000 グリフが、17.5 px と 18 px でグレースケールも白黒も同じ箱とカバレッジだった。`docs/benchmarks/t8-aliased.md`）。アドバンスは丸めないので、ヒントのあるフォントでは、グリフとアドバンスが最大で半画素ずれる（グリフは送り幅より最大 3% ほど大きい）。行 T10（Issue #215）で調べると、Segoe UI も同じで、最も近い整数に丸め（ちょうど半分は上）、grid fit を切っても、GPUI のように変換で倍率を掛けても変わらなかった。GPUI・Skia（Flutter・Avalonia）も 17.5 px を丸めずに DirectWrite に渡し、丸めた分を補う変換を持たないので、同じに描く。そのため直さない（T10、オーナー決定）。端数のまま描くには DirectWrite のラスタライザを使わず輪郭から描くことになり、Windows の他のアプリと見た目が違ってくる。送り幅を整数に丸めると、上の半画素のずれがレイアウトに戻る
- **FreeType を外す道筋（PR #158 のレビュー）:** `Font` は FreeType を呼ばない。`FamilyName` は HarfBuzz の `hb_ot_name_get_utf16` から、FreeType と同じ順で読む（OS/2 の `fsSelection` の bit 8 が立っていれば name ID 16、1。立っていなければ 21、16、1。FreeType 2.14.3 の `src/sfnt/sfobjs.c` 1048〜1068 行目）。T4 で、Windows のフォントの 393 個の face のすべてで FreeType と同じ名前になった。`UnitsPerEm` はもともと HarfBuzz から読んでいる。ネイティブのライブラリは P04 / P06 まで Windows でしか作らないので、T4 で FreeType の P/Invoke と `vendor/` のビルドも外した（残すと、どこでもビルドもテストもされないコードになる）。FreeType の face は Linux の `IGlyphRasterizer` が `Font` ごとに作って持ち（Windows の実装が font face を持つのと同じ形）、P04 で FreeType のビルドと一緒に入れる。S8a のインクの箱のテスト（アウトラインの箱との一致）は DirectWrite の実装のテスト（Platform.Windows）に移し、FreeType の実装のテストは P04 で書く。`XylemUI.E2E.exe` は 0.58 MB 小さくなった（4,485,632 → 3,896,832 バイト）
- **アトラスの見込み（PR #158 のレビュー）:** 1 つのグリフが取る段階は、そのグリフが出るペンの位置の端数で決まる。最悪は 4 倍。ラテン文字はアドバンスが端数を持つので、よく出るグリフは 4 段階に近づく。日本語の全角の文字はアドバンスが 1 em なので、1 em が整数の画素の大きさ（100 % の 14 px、150 % の 21 px）では行の中で端数が変わらず 1 倍に近い。1 em が半画素を持つ大きさ（125 % の 14 px は 17.5 px）では 2 段階を使う。S8b の日本語の画面（150 % で 525 グリフ）は、大半が全角なので 1〜2 倍になると見込む。測った値がこの見込みを外れたら、理由を調べる。T4 で測ると、最初の画面は 1,076 グリフ（2.05 倍。125 % で 1,068、100 % で 1,093）で、見込みを少し超えた。全角の文字のうち整数の画素に乗ったのは 1,543 個中 153 個だけで、全角の文字は 1.87 倍、それ以外は 2.70 倍だった。設計書の文書は行の中に半角の文字（コードの名前や数字）が多く、その後ろの全角の文字もペンの位置が端数を持つためである。既定の大きさ（ページ 1024 px・プロット 256 px・上限 4 ページ）のままで、どの倍率でも追い出しは 0（ページは 3 枚まで）なので、既定は変えない
- **比べ方と測るもの:** T4 の受け入れは Issue に書く。4 つのアプリ（XylemUI・Flutter・Avalonia・GPUI）で同じ文字列を描いた画素を並べてオーナーが目で判断し、アトラスの大きさを 4 段階の位置で測り直し、`GlyphInstance` を 1 本の配列にした理由を測る

**S8b（C# 版で検証済み、Issue #51）:** アトラスのページは GPU では 1 枚のテクスチャ配列（`R8_UNORM`）のスライスで、ページの番号がそのままスライスになる。ページごとに別のテクスチャにすると、ページが変わるたびに描画を分けることになるためである。各ページはプロセスの中で一意な id を持つ。レンダラは、id が変わったページ（新しいページ、捨ててから足し直したページ）だけを丸ごと送り、他のページは変わった領域（`DirtyRegions`）だけを `UpdateSubresource` で送る。送るのは DisplayList ができた後・インスタンスを書く前（上の図の順）。テクスチャ配列は、ページがスライスより多くなったときと、上限を超えた分のページが捨てられたときに作り直す。まだ有効なスライスは GPU の上で写すので、送り直さない。こうして GPU のメモリも上限のページ数に戻る（§5.3）。レンダラは送った後に変わった領域を消すので、1 つのアトラスを描くのは、1 組のテクスチャを借りるレンダラだけである（全部の窓で 1 つのアトラスと 1 組のテクスチャ。行 MW1、§6.0.1「デバイス、アトラス、資源」）。ページは `MaxPages` の 2 倍（`PageLimit`）を超えない。1 フレームで上限を超えて新しいグリフを求めたとき、または `BeginFrame` を呼ばないとき、入らないグリフは `TryGet` が `false` を返し、描かない（S8b のレビュー）。プロットの LRU は、そのフレームで使っていないプロットのうち最後に使ったフレームが最も古いものを選ぶ。キャッシュから返したグリフも、そのプロットを使ったことにする。追い出したプロットは画素を 0 にして、プロット全体を変わった領域に加える。大きさは `samples/HelloText --atlas-sizing` で決めた。`docs/design.ja.md` を 1 行 80 字に切り、40 行の画面（10 行に 1 行が 20 px の見出し、他は 14 px の本文、それぞれ表示の倍率倍）を、1 フレームに 1 画面ずつ送る（毎フレーム新しい画面になる、最も重い場合）。フォントは游ゴシック（`YuGothR.ttc`）。150 % の画面は 525 グリフで、1024 px のページ 1 枚に収まる。300 % では 1024 px のページが 4 枚要る。ページ 1024 px・プロット 256 px・上限 4 ページでは、150 % でも 300 % でも追い出しは 0 で、1 フレームのラスタライズは初めて出る文字の分だけ（中央値 14、p95 57、最大 184）、GPU のメモリは 4 MB 以下だった。300 % で 128 px のプロットか上限 1〜2 ページにすると、1 フレームに 9〜11 プロットを追い出し、53〜68 グリフをラスタライズし直した。2048 px のページは 100 % の画面でも 4 MB を取る。したがって既定はページ 1024 px・プロット 256 px・上限 4 ページ（Skia の既定と同じ大きさ）。初めて出る文字が多いフレーム（最大 184 グリフ、S8a の約 20 µs で約 3.7 ms）は §11.3 の DisplayList 構築の 1.0 ms を超えるので、M1a で測る。

**拡大が動く文字（行 R13、Issue #1397）:** 変換の中の文字は、変換の拡大率の大きいほうでアトラスに描く（§5.0「層・クリップ・変換」）。その拡大率は `GlyphKey.PixelSize` に入るので、拡大率が動く間は、毎フレーム新しい大きさのグリフを描いてアトラスに足す。0.875 倍へ縮む遷移を往復させると、10 フレームごとの割り当てが 7,528・16,600・36,256・77,248 バイトと倍に増えた（Issue #1397）。拡大率が動く間は、段に丸めた大きさの絵を伸び縮みさせて描き、止まったら正しい大きさで描き直す。行 T3（PR #1816）の境目を超える文字はアトラスを使わないので、この節が扱うのは境目より小さい文字と、境目をまたぐ時である。

- **動く間の描き方（決定（[Issue #1397 のコメント 8001077474](https://github.com/YUKIKEDA/XylemUI/issues/1397#issuecomment-8001077474)））:** 拡大率が動く間は、段に丸めた拡大率でグリフを描き、その絵を縮めて画面の大きさにする。止まった文字は、今と同じく正しい大きさで描く。WinUI も、変換が動く間は文字の絵を作り直さない（`dxaml/xcp/core/hw/hwrealization.cpp` 17〜37・199〜220 行目）。Chromium は、変換のアニメーションの間はその最大の拡大率の絵を伸び縮みさせ、終わったら描き直す（`cc/layers/picture_layer_impl.cc` 1283〜1302・1460〜1468 行目）
  - 動く間の文字は、正しい大きさの文字より少し柔らかく見える。止まって 300 ms（下の「止まった時」）経ったフレームで、くっきりした文字に替わる
  - 毎フレーム描き直す形は退けた。新しい大きさのグリフは 1 つ約 13 µs かかる（§5.0 の `frames --scopes zoom`）。画面いっぱいの 2,947 字（§5.0.1 の S8b の 40 行）が毎フレーム新しくなると、約 38 ms になる。これは測った値どうしを掛けた計算で、測っていない。実装の PR で測る（下の「測るもの」）
- **動いているとみなす変換（決定（[Issue #1397 のコメント 8001078766](https://github.com/YUKIKEDA/XylemUI/issues/1397#issuecomment-8001078766)））:** 拡大率が前のフレームから変わった変換を、動いているとみなす。遷移、ピンチの拡大（行 I2、#1803）、アプリが自分で毎フレーム書き換える拡大を、同じに扱う。1 度だけ拡大率を変えた時も、止まったとみなすまで段の絵で描く。WinUI と Chromium は、自分のアニメーションの印だけを見る（`hwrealization.cpp` の `isTransformAnimating`、`picture_layer_impl.cc` の `screen_space_transform_is_animating`）
  - 比べる値（作り手の選択）: 状態ごとの文字の拡大率（§5.0 の `_textScale`。親の変換も掛けた値）を、前のフレームの同じ状態の値と比べる。同じ状態は、変換を押したノードと、そのノードの描く中で何番目に押した変換かで見分ける。状態の並びの順は、ノードを足すと変わるためである
  - 止まった時（決定（[PR #1824 のコメント 8014253978](https://github.com/YUKIKEDA/XylemUI/pull/1824#issuecomment-8014253978)））: 状態の文字の拡大率が最後に変わってから 300 ms 変わらなければ、その状態は止まったとみなす。前のフレームと比べるだけでは足りない。拡大率の変わり方がフレームより疎いと（120 Hz の画面で 60 Hz の入力、30 Hz のタイマー）、間のフレームが止まったとみなされる。すると拡大率ごとに正しい大きさのグリフを描き、アトラスが今と同じに増える。300 ms は Firefox（`mozilla/gecko-dev` `5836a062` の `layout/painting/ActiveLayerTracker.cpp`） から取った。Firefox は、変換の拡大率が変わった枠に印を付け、どんな変化も無いまま 100 ms の世代を 4 つ過ぎると印を消す（115 行目の `nsExpirationTracker<LayerActivity, 4>` と 118 行目の `GENERATION_MS = 100`。最後の変化から 300〜400 ms。117 行目の注釈は「25 ms の世代を 4 つで 75〜100 ms」と書くが、定数は 100 である）。印のある間に拡大率が 2 回変わった枠は、スクリプトが動かす拡大とみなす（420〜429 行目の `IsScaleSubjectToAnimation`）。WinUI、Chromium、Skia、Flutter は時間で待たない。WinUI と Chromium は自分のアニメーションの印だけを見て、Skia と Flutter の Impeller は待たずに描き直す。WinUI の注釈は「何フレームかごとにだけ描き直す」を案として挙げるだけである（`hwrealization.cpp` 23〜26 行目）。動きが終わってから 300 ms は、文字が少し柔らかいまま見える
  - 終わりの条件（作り手の選択）: 状態ごとに、拡大率が最後に変わった時刻を持つ（比べる値と同じく、変換を押したノードと押した順で見分ける）。段の絵で描いたフレームは、まだ止まっていない状態のうち、いちばん早く 300 ms になる時刻に 1 回だけフレームを頼む。窓の `TimeProvider` の 1 回だけのタイマーで、動く画像の次のコマを頼む形（`ImagePlayback.AfterDrawn`）と同じである。待つ間は、フレームを頼み続けない。拡大率がまた変わると時刻は延びるが、タイマーは作り直さない。タイマーが来たフレームで残りを見て、まだなら掛け直す。300 ms 変わらなかった状態は、正しい大きさで描く。どの状態も止まったら、それ以上は頼まない。拡大率の変わらない状態は、時刻を持たない
- **段（作り手の選択）:** 段は 2 の ¼ 乗ごとにとり、拡大率の 1 つ上の段で描く。絵は縮めるだけで、伸ばさない。1 から 4 倍へ 60 フレームで広げるピンチは 9 段、1 から 0.875 倍への縮みは 1 段で済む（ヘッドレスで数えた。下の「数えた値」）。動きの最大の拡大率で 1 枚だけ描く Chromium の形は、行き先の分からないピンチには使えないので採らない。段の幅は、試作の画像と数字で決め直す
- **伸び縮みの描き方（作り手の選択）:** この行の文字は、状態の文字の拡大率を、変換の拡大率でなく段の拡大率にして描く。グリフの箱とアトラスのテクセルはその拡大率の画素にあり、レンダラはその拡大率で割って命令の座標に戻すので（§5.0「層・クリップ・変換」）、絵は変換との比で縮んで描かれる。変換の中のグリフは、すでに 4 つのテクセルの間を双線形で読む（`src/XylemUI.Rendering.D3D11/QuadShaders.cs` 406〜421 行目の `texelScale`。箱の外のテクセルは 0 で、アトラスの隣のグリフは混ざらない）。段の拡大率は本当の拡大率以上なので、グリフを置く画素は物理画素より細かく、位置は今より粗くならない。2 の ¼ 乗の段では、縮める比は 0.84 より小さくならない。グリフのインスタンスもシェーダも変えない
- **伸ばして描くグリフの命令（作り手の選択。この行では使わず、行 T14 と行 T3 が使う）:** 縮めて持った絵を大きく伸ばす 2 つの行は、上の道では足りない。絵の拡大率を状態の文字の拡大率にすると、グリフを置く画素が物理画素より粗くなり（ぼかし 80 の影は、絵を約 10 分の 1 に縮める）、1 字ごとの位置が最大でその半分ずれるためである。そこで、伸ばすグリフだけの命令の種類を 1 つ足し、2 つの行で同じ物を使う
  - 使う行: 行 T14（文字の影、#1799、PR #1805）の、縮めて持つぼかしの絵。行 T3（大きい文字、#1812、PR #1816）の、プロットに収まる大きさに縮めた PNG の絵文字
  - インスタンス: 描く位置と大きさ（物理画素の `float` の 4 つ。端数の位置に置ける）と、アトラスのページと絵の位置と大きさ（`int` の 5 つ）で 36 バイト。今の `GlyphInstance`（`int` の 7 つ、28 バイト）は変えない
  - 読み方: 4 つのテクセルの間を双線形で読み、読む位置を絵の中（端のテクセルの中心まで）に収める。アトラスの隣の絵を読まず、伸ばした絵の縁も 0 に薄れない。変換の中では、ほかのグリフと同じく頂点シェーダが状態の変換を掛ける
  - 比べた形: すべてのグリフのインスタンスを 36 バイトに広げる形は採らない。伸ばさない文字（ほとんどの文字）まで、1 字 8 バイト（29 %）多く書いて送ることになる。画面いっぱいの 2,947 字では、1 フレーム約 23 KB 増える（計算）。別の命令の種類は、伸ばすグリフだけが 36 バイトで、ほかの文字の書き込みとシェーダは今のまま。そのかわり、レンダラの命令の種類が 1 つ増え、描く時に種類が替わる所で描画を分ける（ClearType の並びと同じ、§5.0.3「ClearType」）。どちらも時間は測っていない。行 T14 の試作で、伸ばす影のある文と無い文の、書く段と描く段の時間を測る
- **境目との比べ方（作り手の選択）:** 行 T3 の境目と比べる大きさは、動く間も段の大きさでなく本当の大きさ（論理の大きさ × 表示の倍率 × 変換の拡大率）にする。止まった時と同じ大きさで比べるので、動きが止まっても描き方（アトラスか図形か）は替わらない。段の大きさで比べると、境目のすぐ下（境目の 0.84〜1 倍）の文字が、動く間だけ図形になり、止まるとアトラスに戻る。そのかわり、段の拡大率は、絵が境目を超えない所までで止める（境目のすぐ下では、絵を縮める比が 1 に近づく）。代わりのフォントの倍率（`FontRun.Scale`）をどう掛けるかは、行 T3 の決め方に合わせる。動く拡大率が境目をまたぐ時の見え方は、行 T3 の 2 回目の問いで一緒に決める
- **項の上限:** アトラスの項は、ページに入るグリフ（グレースケールは `MaxPages` の 2 倍のページまで、§5.0.3「追い出し」）と、プロットを持たないグリフ（4,096 件まで、下の「プロットを持たないグリフの上限」。行 T3 がフレームをまたいで覚える「大きすぎる」の答えも、ここで数える）を合わせた数を超えない。動く間に描くのは段の数だけなので、追い出しも段の数で止まる
- **数えた値（ヘッドレス、テストのラスタライザ、21 px の 2 字、2026-12-24）:** 段の規則ごとに、描いた大きさの数とラスタライズの回数を数えた。今の形（丸めない）は、0.875〜1 の違う拡大率 40,000 フレームで 40,000 通り・80,000 回で、追い出し 321 回だった。2 の ¼ 乗の段は 1 通り・2 回で、ピンチの 1〜4 倍は 9 通り・18 回だった。Flutter の Impeller の形（拡大率を 1/200 に丸める、`impeller/typographer/text_frame.cc` 49〜64 行目）は、40,000 フレームで 26 通りだったが、ピンチでは丸めない形と同じ 61 通りだった
- **測るもの（実装の PR）:** 画面いっぱいの文字（2,947 字）をピンチで広げる間の 1 フレームの時間を、今の形と段の形で、NativeAOT で測る（上の 38 ms を確かめる）。動く間のフレームの割り当てが 0 バイトであること。違う拡大率で 40,000 フレーム動かした時の項とラスタライズの数（ヘッドレスと WARP）。拡大率を 2 フレームに 1 回だけ変えた時と、30 Hz で変えて 120 Hz で描いた時（偽の時計）も、段の数で止まること。最後の変化から 300 ms 経ったフレームで正しい大きさに戻り、その後はフレームを頼まないこと。止まった文字の golden が変わらないこと。0.9 倍と 1.3 倍の文字を、段の絵と正しい大きさで並べた画像（試作で作り、オーナーに見せる）

**プロットを持たないグリフの上限（Issue #1174）:** インクの無いグリフ（空白）と、色のグリフを指すキー（グレースケールや ClearType で求めた色のグリフ）は、プロットを持たずにキャッシュに入る。そのため、プロットの LRU では追い出されない。拡大や縮小の途中のように、毎フレーム新しい大きさを求めると、際限なく増える。main で、空白を 10,000 の大きさで 1 フレームに 1 つずつ求めると、10,000 件が残った（色のグリフのキーも同じ）。そこで、プロットを持たないグリフが 4,096 件（`GlyphAtlas.PlotlessLimit`）を超えたら、次の `BeginFrame` でそれらを全部忘れる。忘れたグリフは、次に求めたときに測り直す。インクの無いグリフは測るだけで、色のグリフのキーは色のページにある本体を指し直すだけなので、どちらもラスタライズし直さない。普通の画面が求めるのは、空白とタブと、色のグリフの大きさごとに 1 件ほどなので、上限には届かない。件数は追加のたびに数えるので、`BeginFrame` は比べるだけである。忘れるときは、辞書を読みながら消す（.NET の `Dictionary.Remove` は列挙を無効にしない）ので、割り当ては無い。NativeAOT で、4,097 件の空白を忘れるフレームの `BeginFrame` は中央値 0.22 ms（31 回、最大 0.96 ms が 1 回）、0 バイトだった。4,096 件で忘れないフレームは 0.1 µs だった（`XylemUI.E2E atlas-forget`）。グリフが持つフォントは、`Font.Dispose` でピン留めしたバイト列を放す。そのため、アトラスがキーを持ち続けても、フォントのバイト列は残らない。`Font.FromFile` は、長さを、写すのと同じハンドルから読む。このハンドルは他のプロセスの書き込みを許さないので、読んでから写すまでの間にファイルが縮むことはない（以前は、長さを別に開いて読んでいた）。ページの大きさは、配列に入るバイト数（`Array.MaxLength`）までに限り、超えたらコンストラクタが `ArgumentOutOfRangeException` を投げる。破棄したアトラスは、グリフをラスタライズする時だけ `ObjectDisposedException` を投げる。アトラスにあるグリフを返す道は、読むフィールドを増やさないため確かめない（行 T5）。

**プロットより大きい文字（行 T3、Issue #1812）:** 絵の幅か高さが 254 画素を超えるグリフは、プロット（256 画素、余白を含む）に入らず、今は何も描かれない（`src/XylemUI.Text/GlyphAtlas.cs` 718・839 行目）。漢字なら、文字の大きさが 100 % で約 250、200 % で約 127 から消える（1 文字の幅が文字の大きさと同じとした概算）。変換で拡大した文字も同じである。行 T3 は、この文字を輪郭の図形として描く。行 R5（Issue #1736）の図形の塗りを使うので、R5 の後に入れる。それまでは、大きい文字は描かれないままである。

印の付け方は、§5.0.2「デバイスの喪失からの復帰」と同じである。比べた版は Skia `fae1d2bd`、Flutter 3.47.8、Zed v1.25.3 の GPUI。

- **描き方（決定（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8000875204)））:** グリフの輪郭を、図形として塗る。Impeller は、文字の大きさ × 拡大率が 250 を超えると、文字列の全体をパスで描く（`impeller/display_list/canvas.cc` 2127〜2145 行目）。Skia も、アトラスに入らない単色のグリフをパスで描く（`src/text/gpu/SubRunContainer.cpp` 1567〜1590 行目）
- **縁（決定（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8000876515)））:** ClearType の窓でも、大きい文字の縁は白黒の濃淡だけにする。Skia のパスの文字も、縁を滑らかにするかどうかだけを持つ（同 1582〜1589 行目）
- **替える所（決定（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8000881563)））:** 物理画素での文字の大きさ（論理の大きさ × 表示の倍率 × 変換の拡大率）が境目を超えたら、その文字は全部の字を図形で描く。1 つの単語の中で、縁の見え方が字ごとに変わらないためである。境目より小さい文字でも、1 字だけがプロットに入らない時（横にとても長い字など）は、その字だけを図形で描く
  - （提案（オーナーの確認待ち））大きさは、代わりのフォントの倍率（`FontRun.Scale`）を掛ける前の値で比べる。掛けた値で比べると、1 つの単語でもフォントの変わる所で描き方が分かれる。1 行に違う大きさの範囲（`SpanStyle`）があれば、範囲ごとに決める
- **絵文字（決定（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8000883641)））:** 形で作られた絵文字（COLRv0）は、層の輪郭を下から順に、層の色で塗る。PNG の絵で作られた絵文字は、絵を伸ばして描く。Skia も、形で描ける色のグリフを先に形で描き、残りを 254 画素に収めた絵から伸ばす（同 1542〜1565 行目と 1594 行目以降）
  - 層を画面へ直に塗っても、文字の色が不透明なら、今の「層を CPU で重ねた絵を、1 回で重ねる」形と同じ色になる（"over" の合成は、どこから重ねても結果が同じ。丸めの差は除く）
  - （提案（オーナーの確認待ち））文字の色が半透明の時は、1 つの絵文字を 1 つのグループとして描く（§5.0「グループの不透明度」）。層ごとにアルファを掛けると、下の層が透けて、小さい絵文字と違う色になる
  - （提案（オーナーの確認待ち））PNG の絵は、段の絵が 254 画素に収まればその大きさのまま、収まらなければ収まるまで面積の平均で縮めて色のページに入れ、描く時に双線形で伸ばす。双線形は、段より大きく描く時の今の決まり（上の「PNG のビットマップ」）と同じである。伸ばして描く命令は、文字の影（行 T14、Issue #1799）の縮めた絵にも要るので、同じ物を使う。命令の形は、行 R13 の設計（PR #1824）が決める
  - COLRv1 か SVG だけを持つグリフは、今の縮退（§4.6）のとおり、輪郭を文字の色で塗る
- **位置（提案（オーナーの確認待ち））:** ベースラインは、小さい文字と同じく整数の画素に置く。境目を越えても、行は縦に動かない。横は ¼ 画素に丸めず、ペンの位置にそのまま置く。図形は、位置ごとの絵をアトラスに持たないので、段階を作る理由が無い。形で作られた絵文字も同じにする。PNG の絵文字は、今と同じく整数の画素に置く
- **なめらかにしない設定（決定（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1812#issuecomment-8001222048)））:** Windows の設定が白黒（行 T8）の時は、大きい文字も縁を滑らかにしない。画素の中心が形の中にあれば塗る。Skia も、パスの文字を滑らかにするかを、フォントの設定から決める（`SubRunContainer.cpp` 1582〜1583 行目）。利用者が切った設定に、大きさによらず従うためである。行 R5 の塗りには、縁を滑らかにしない描き方が要る
- **グラデーションの文字:** グラデーションの箱は、今の `DrawText` に渡す箱のままにする。R5 の図形の塗りは形の外接の箱を使うので、R5 の中の口は、別の箱を受け取れるようにする。絵文字の「文字の色」の層は、今と同じくブラシの最初の色で塗る
- **輪郭の読み方（作り手の選択）:** 輪郭は HarfBuzz の `hb_font_draw_glyph` から読む。下線がグリフを避ける計算（§4.8、`GlyphIntercepts`）が、もうこの関数で読んでいる。OS によらず同じ形になり、COLRv0 の層と色も HarfBuzz の `hb_ot_color` の関数で読める（`vendor/build.ps1` は、これを切る指定をしていない）。塗り方は `NonZero` で、y の向きだけを裏返す
  - T10 で退けた「DirectWrite を使わず、輪郭から描く」（`docs/design-decisions.md`）は、プロットに入る文字についての決定で、そのまま守る。理由は、DirectWrite が端数の大きさを整数に丸めるのに対して、輪郭では丸めず、Windows のほかのアプリと違う見た目になることだった。違いは最大 0.5 画素で、250 画素の文字では 0.2 % になる（計算）
- **覚え方（作り手の選択）:** 読んだ輪郭は、（フォント、グリフ）をキーに em の単位で覚える。大きさをキーに入れないので、同じ字は 1 回だけ読む。数に上限を付け、最も長く使っていない物から捨てる。フォントを閉じる時（§4.5「OS のフォントの変化」）は、アトラスのグリフと一緒に捨てる。上限の数は、R5 の方式が決まった後に、輪郭の大きさを測って決める
- **表示リスト（作り手の選択）:** `DrawText` と行の描画は、大きさが境目を超えていればアトラスに聞かず、図形の命令を書く。境目より小さい時は今と同じ道を通り、足すのは run ごとの大きさの比較 1 回だけである。1 字だけが入らないことは `ResolveGlyphs` で測って分かるので、色のグリフと同じく、その字の所で run を割って図形の命令を入れる。順は文字の順のままである
  - アトラスは「大きすぎる」を、「空きが無くて断った」と別の答えにし、フレームをまたいで覚える。今は、断ったことをそのフレームの間だけ覚えるので、大きいグリフを、表示リストを作り直すたびに測り直している。覚える項は、下の「プロットを持たないグリフの上限」で数える
  - 空きが無くて断ったグリフは、今と同じく描かない。アトラスの満杯を、図形で補うことはしない

**R5 の方式を待つこと:** 上の決めごとは、R5 がどちらの方式でも変わらない。R5 の候補は、CPU で覆う割合の絵を作って GPU へ送る形と、輪郭の線を GPU へ渡してシェーダで計算する形の 2 つで、夜の計測で決める（R5 の設計の PR）。次の 3 つは、方式が決まってから数字で決める。

| 待つこと | CPU で絵を作る形 | GPU で計算する形 |
| --- | --- | --- |
| 初めて描くフレーム | 絵を作る時間と、GPU へ送る時間がかかる。ワーカー（行 T5）で並べるかを決める | 線を渡す時間と、画素ごとの計算の時間がかかる |
| 大きさが変わる時 | 絵を作り直して送る | 絵は作らない。線の分け方を作り直すかは、R5 の設計で決まる |
| メモリ | 絵の面積に比例する。1,000 × 1,000 画素の 1 文字で、1 画素 1 バイトなら 1 MB（計算）。上限を決める | 線の数に比例し、文字の大きさによらない |

**まだ決めていないこと（Issue #1812 の 2 回目の問い）:** 実装の PR の前に、試作の画像と数字を見せてオーナーに聞く。

1. **大きい文字の影:** ぼかした影（行 T14）を、縮めた絵を伸ばして描くか、R5 の図形の影で描くか。小さいぼかしでは、縮めた絵の縁が粗く見える恐れがある。決まるまで、大きい文字の影は描かない
2. **境目の大きさ:** Skia は 256 未満をアトラスで描き（`src/text/gpu/SubRunControl.cpp` 59〜73 行目、補間する時は 254）、Impeller は 250 を超えるとパスにする。小さい文字にはヒンティングとガンマ・コントラストの補正（上の「グリフの描き方」）があり、図形には無いので、境目で線の濃さが変わりうる。境目の値と、図形にも補正を掛けるかを、並べた画像で決める
3. **拡大が動く間:** 動きの途中で境目を越える時の見え方。境目より小さい文字の描き方と、境目との比べ方（動く間も本当の大きさで比べる）は、行 R13 の設計（Issue #1397、PR #1824）にある

**測ること:** 時間はどれも NativeAOT の Release で、`.cursor/rules/bench.mdc` のとおり main と交互に測り、`docs/benchmarks/t3-large-glyphs.md` に書く。

- 境目の濃さの差: 同じ字を同じ大きさ（200・230・250 画素）で、アトラスの道と図形の道の両方で描き、画素の値の和の比と、差の最大を出す。白地に黒と、黒地に白、ラテン文字・漢字・絵文字で見る
- 時間: 300 画素と 1,000 画素の文字（ラテン文字 8 字、漢字 4 字、絵文字 1 つ）で、初めて描くフレームと、同じ文字を描き続けるフレームの、描く段と GPU の時間
- 拡大が動く間のフレームの時間と割り当て（毎回違う大きさで、境目をまたぐ場面を含む）。3 の問いの材料にする
- 覚えた輪郭のメモリ、方式によっては絵のメモリ、`XylemUI.E2E.exe` の大きさ
- 大きい文字の無い画面: 今の文字の場面で、描く段と GPU の時間が main と見分けられないこと

**確かめ方:**

- Core: 境目の上と下で命令の種類が替わること、表示の倍率と変換の拡大率が大きさに入ること、代わりのフォントが混ざる単語が分かれないこと、入らない 1 字だけが替わり、前後の字と順が変わらないこと、空きが無くて断ったグリフが図形にならないこと、変わらないフレームの割り当てが 0 で、輪郭もグリフも測り直さないこと、輪郭の数が上限を超えないこと
- WARP: 図形の画素を、CPU で求めた正しい覆う割合と比べる（許す差は R5 と同じ）。ClearType の窓でも 3 色の覆う割合が同じこと、白黒の設定では 0 と 255 だけになること、穴のある字（「回」と「O」）の穴が空くこと、半透明の絵文字で下の層が透けないこと、グラデーションが行をまたいで続くこと、PNG の絵文字の箱の位置と大きさ
- golden: 境目より大きい文字と絵文字を、ライト・ダーク・ハイコントラストの 3 つのテーマと、拡大した変換の中で撮る。小さい文字の golden は変わらない
- オーナーの確かめ: 境目を越える前と後を、100・125・150・200 % で並べた画像を見せる

アトラスの CPU 側メモリは、GC ヒープの断片化を避けるため `NativeMemory.Alloc` で確保するか、`GC.AllocateUninitializedArray<byte>(size, pinned: true)` でピン留めヒープ（POH）に置く。FreeType のラスタライズ結果を直接書き込み、そのまま GPU へ転送する。

**S8（MoonBit 版で検証済み。C# 版で再検証）:** HarfBuzz（LTR Latin / Han）→ FreeType ラスタライズ → CPU アトラス一括アップロード → 頂点 quad → D3D11 Present が通った。英字・日本語は readback のインク画素で確認。欠落文字は glyph 0（`.notdef`）で終端し、後続グリフの id は残った。BiDi・改行2パス・フォントフォールバック連鎖は入れていない。

### 5.0.4 画像とアイコン（D13 の Grill で決定、Issue #165）

画像の形式・デコーダ・キャッシュ・テクスチャと、アイコンの描き方を決める。比べたのは Flutter 3.47.8・Avalonia 12.1.4・GPUI（Zed v1.25.3）である。行は IC1（アイコン）・S11（デコーダの spike）・IM1（画像）で、R3 の後、G1 の前に置く。

- **形式:** PNG・JPEG・WebP・GIF・BMP・ICO を読む。Flutter と Avalonia が共通して読む形式である（Flutter の `engine/src/flutter/lib/ui/painting/image_generator_registry.cc` 34〜40 行目、Avalonia の `src/Skia/Avalonia.Skia/ImmutableBitmap.cs` 28 行目の `SKBitmap.Decode`）。WBMP は読まない。HEIF と AVIF は行 IM2（v1.x）に置く。Flutter は HEIF を OS のデコーダでだけ読み、Windows の WIC で読むには Store の拡張機能が要る
- **アニメーション:** GIF と WebP のアニメーションを再生する（Flutter と GPUI。Avalonia は最初のフレームだけ）。次に出すフレームだけを、出す前にワーカーのスレッドでデコードする（Flutter の `getNextFrame`、`multi_frame_codec.cc` 269〜311 行目）。GPUI のように全フレームを先にデコードしないので、長いアニメーションでもメモリが一度に膨らまない。次のフレームの時刻はタイマーで待ち、鳴ったら行 AN1 のフレームの時計（§2.14）の一覧に入って次の画素を出す。動きを減らす設定のとき、窓を隠しているか最小化しているとき、要素が描かれないときは進めない。行 IM1 の 3c で実装した（Issue #783）
  - **比べたもの（IM1 の Grill の 6〜8 ラウンド目、Issue #765）:** Flutter 3.47.8（Skia は commit `8df24be`）、GPUI（zed v1.25.3）、libwebp 1.6.0。Avalonia 12.1.4 は最初のフレームだけを出し、画像のキャッシュも持たないので、下の項目には出てこない
  - **アニメーションかどうか:** デコードの前に画像の大きさを読む shim の `xi_info` が、アニメーションかどうかも返す。WebP はヘッダの印（libwebp の `WebPBitstreamFeatures.has_animation`）、GIF は 2 つ目のフレームがあるかで見分ける（Wuffs の `decode_frame_config` は、デコードしなかったフレームの画素を飛ばして次のフレームへ進む）。フレームが 1 つの GIF と WebP は、今の静止画の道のまま読む。静止画の口（`xi_decode`）は、アニメーションの WebP を読まない（`has_animation` を見て「読めない」を返す）。アニメーションは、下の「デコードと合成」の口で読む
  - **フレームの時間と繰り返し（同じ Grill の Q34）:** 各フレームを出しておく時間は、ファイルの値をそのまま使い、下限を設けない。Flutter も、前のフレームを出してからの時間がファイルの値以上かを見るだけである（`packages/flutter/lib/src/painting/image_stream.dart` 1101 行目）。ブラウザは 10 ms 以下の値を 100 ms に上げるが、Flutter も GPUI も上げない。WebP の仕様は、0（と多くは 10 ms 以下）の扱いを実装に任せている。1 回の UI のフレームで進めるのは 1 フレームまでなので、時間が 0 のファイルは画面の更新の速さで進む。繰り返しの回数はファイルの値に従い、終わったら最後のフレームで止まる（Flutter の同じファイル 1080〜1082 行目）
  - **進め方（同じ Grill の Q42）:** 項目（キャッシュの 1 件、下の「キャッシュ」）は、今のフレームが描かれたフレームの終わりに、次のフレームのデコードをワーカーに頼み、今のフレームの時間のタイマーを掛ける。タイマーは Tooltip や TextField と同じ `TimeProvider` のタイマー（§12.2）で、項目ごとに 1 つ作り、掛け直して使う。タイマーが鳴り、次のフレームの画素も届いていたら、項目は行 AN1 の一覧に入る。一覧は窓ごとにあるので、その画像を出している、見えている窓の 1 つの一覧に入り、無ければ、できるまで待つ（§2.7「別の窓へ移す時」）。一覧に入れることが、次の UI のフレームを頼む（§2.14「フレームの時計」）。そのフレームで項目は、画素をテクスチャに渡し、その画像を出している要素のノードに描き直しの印を付けて、一覧から出る。フレームの時間は、そのフレームの時刻から数え直す。遅れた分を取り戻して先のフレームへ飛ぶことはしない（Flutter も、出したフレームの時刻 `_shownTimestamp` から数える）。Flutter も次のフレームをタイマーで待つ（`image_stream.dart` 1090〜1091 行目と 1148〜1153 行目）。GPUI は、アニメーションの画像の layout を求めるたびに次のフレームを頼む（`crates/gpui/src/elements/img.rs` 382〜388 行目）。画像が出ている間は毎フレーム頼むことになり、フレームの時間が長い画像でも UI スレッドが毎フレーム起きるので、取らない。3c で、NativeAOT で、実際のフレームの間隔をファイルの値と比べ、UI スレッドが起きた回数を測った（`docs/benchmarks/im1-animation.md`、60 Hz、512 × 512 の GIF と WebP）。フレームの時間が 100 ms と 40 ms のファイルでは、遅れ（前のフレームを出してから次を出すまでの時間から、ファイルの値を引いたもの）は p50 で 6.6〜9.4 ms、最大で 12.4 ms で、UI の 1 フレーム（16.7 ms）を超えなかった。メッセージループは、アニメーションの 1 フレームにつき 3 回起きる（ワーカーの結果、タイマー、UI のフレーム）。100 ms のファイルでは 1 秒に 28 回である。フレームの時間が 0 ms の GIF は、画面の更新ごとに 1 フレーム進み、出し始めの 3 フレームだけ、遅れが 18・33・48 ms になった。UI の 1 フレームを超えたのでオーナーに戻し、3c を止めずに、窓を開いた直後のフレームの間隔を調べる行 Q13（Issue #788）に分けた
  - **デコードと合成（同じ Grill の Q35）:** ワーカーは、合成の済んだキャンバスの全体を渡す。GIF は Wuffs でフレームごとにデコードし、shim が、前のフレームの後始末（disposal）と重ね方を当てる。「前の絵に戻す」後始末のために、キャンバスを 2 枚持つ（Flutter も前のフレームを 1 枚持つ、`engine/src/flutter/lib/ui/painting/multi_frame_codec.cc` 131〜138 行目）。WebP は libwebp の `WebPAnimDecoder` で読む。合成の済んだキャンバスの全体を返すデコーダで（libwebp 1.6.0 の `src/webp/demux.h` 316〜320 行目）、中にキャンバスを 2 枚持つ（`src/demux/anim_decode.c` 50〜51 行目の `curr_frame` と `prev_frame_disposed`、確保は 138〜143 行目）。`WebPAnimDecoder` は、libwebp の配布の中の libwebpdemux にある。今の libwebp のビルドがすでに作って install している（libwebp 1.6.0 の `CMakeLists.txt` 433 行目と 457 行目）ので、3c で足したのは、shim に入れるライブラリの一覧（`vendor/build.ps1`）と、NativeAOT のリンクの一覧（`XylemUI.Imaging.targets`）である（§9）。shim には、アニメーションのデコーダを開く・次のフレームを合成して出す・閉じる、の口（`xi_animation_open`・`xi_animation_next`・`xi_animation_close`）を足した。画像のバイト列は、デコーダを閉じるまで C# が動かない場所に留める。項目が自分で読んだバイト列（ファイル、リソース）は、GC が動かさないヒープ（pinned object heap）の配列に写してから留め、`FromBytes` のバイト列は写さずにその場で留める。閉じ忘れたデコーダは、ファイナライザがネイティブのデコーダを閉じて留めを外す（PR #794 のレビュー）
  - **色（同じ Grill の Q47）:** sRGB でない ICC を持つアニメーションの WebP は、すべてのフレームを sRGB に直す。ワーカーが、合成の済んだキャンバスから、渡すバッファへ skcms で変換する。順は静止画（下の「EXIF の向きと色」の Q23）と同じで、premultiply していない値で変換し、premultiply し、それから縮める。デコーダのキャンバスは書き換えない（次のフレームの合成に使うため）。ICC があって縮める画像だけ、キャンバスと同じ大きさの作業のバッファが 1 つ増える。費用はワーカーのスレッドで 1 画素 1 フレームあたり約 6.5 ns（`docs/benchmarks/im1-color.md` の 6.3〜6.6 ns）で、512 × 512 なら 262,144 画素 × 6.5 ns = 約 1.7 ms。GIF は直さない（`ColorReader` は GIF の色の情報を読まない。Skia の Wuffs の道も読まない、`src/codec/SkWuffsCodec.cpp` 739〜742 行目）。Flutter（Impeller）とは違う。Flutter は、アニメーションのフレームを画像の色空間のままデコードし（`multi_frame_codec.cc` 65 行目）、sRGB に直すのはフレームが 1 つの道だけである（`image_decoder_impeller.cc` 119〜154 行目）。GPUI と Avalonia は色を直さない。違える理由は、下の「EXIF の向きと色」で「埋め込みの ICC は sRGB に直す」と決めているからで、直さなければ、同じファイルの色が静止画とアニメーションで変わる。費用はワーカーのスレッドの上で、sRGB でない ICC を持つファイルにだけ掛かる。Skia のコーデックは、フレームを変換してから重ねる（`src/codec/SkWebpCodec.cpp` 659〜669 行目と 726〜747 行目）。この順は `WebPAnimDecoder` では取れないので、重ねてから変換する。2 つの順で値が違うのは、半透明で重ねた画素だけである（`WebPAnimDecoder` は premultiply していない値で重ねる、libwebp 1.6.0 の `src/demux/anim_decode.c` 219〜228 行目）
  - **デコードの大きさ（同じ Grill の Q43）:** 静止画と同じく、目標の大きさ（下の「デコードの大きさ」）と一辺 8,192 画素の上限を当てる。合成は元の大きさのキャンバスで行い、ワーカーが渡す前に縮める。キャッシュの鍵も静止画と同じである。Flutter とは違う。Flutter は、フレームが 2 つ以上の画像に目標の大きさを当てない（`engine/src/flutter/lib/ui/painting/image_descriptor.cc` 194〜208 行目）。違える理由は、フレームごとの費用（アップロードと mipmap、下の「テクスチャ」）がテクスチャの大きさに比例するからである
  - **止めるとき（同じ Grill の Q37）:** 次の間、項目は次のフレームのデコードもタイマーも頼まない。入り方と出方は次のとおり
    - 動きを減らす設定（§2.14）: 最初のフレームを出して止まる。再生の途中で設定が入ったら、出しているフレームで止まり、設定が外れたら、そのフレームの時間のタイマーから続ける（Flutter の `packages/flutter/lib/src/widgets/image.dart` 1147 行目）。設定が変わったとき、キャッシュが、出ているアニメーションの項目を止めるか、続けさせる
    - 窓を隠しているか最小化している（§2.11「隠した窓と最小化した窓のフレーム」）: フレームが回らないので進まない。同じ画像を、見えているほかの窓が出していれば、その窓の時計で進む。無ければ、タイマーが鳴った項目は、どの一覧にも入らずに待ち、次のタイマーは、窓が戻ってフレームが回るまで掛からない。戻ったら一覧に入り、そのフレームの時刻から続ける
    - 要素が描かれない: 進めた後に 1 回も描かれなかった項目は、次を頼まずに止まり、また描かれたフレームの終わりから続ける。遷移（§2.14）と同じ見方である。自分か祖先が隠れているノードは、描く関数が呼ばれないので止まる。仮想化で作っていない行には要素が無いので、項目を出している要素に数えない。スクロールで見えない所にあるだけのノードは、描く関数が呼ばれる（描画は範囲の外のノードを省かない）ので進み続ける
    - 前面でない窓（ほかの窓がキーボードを持っている）は止めない。Flutter も、前面でないだけの間はフレームを回す（`packages/flutter/lib/src/scheduler/binding.dart` 414〜428 行目の `inactive`）。GPUI は、窓が前面でないとアニメーションの画像の次のフレームを頼まない（`img.rs` 384 行目）。並べて見ている窓の画像が止まるので、取らない
    - どの要素も出していない（キャッシュが持っているだけ）: 下の「キャッシュの中のアニメーション」
    - 繰り返しが終わった: 最後のフレームで止まり、戻らない
    - ヘッドレスの既定（下の「ヘッドレス」）
  - **キャッシュの中のアニメーション（同じ Grill の Q41）:** 同じ鍵の要素は 1 つの項目を分け合い、同じ時刻に同じフレームを出す。どの要素も出していない項目は、キャッシュに残っている間、デコーダを持ったまま止まり、また使われたら止まったフレームから続ける（Flutter も、聞き手がいなくなるとタイマーを止め、戻ると続きをデコードする、`image_stream.dart` 1173 行目と 1162〜1163 行目）。繰り返しが終わったら、デコーダを放し、項目は最後のフレームの静止画になる（Flutter もコーデックを捨てる、同じファイル 1086 行目）
  - **数えるバイト数（同じ Grill の Q41）:** アニメーションの項目は、実際に持つバイト数で数える。目標の幅 × 目標の高さ × 4 の 2 つ分（テクスチャと、アップロードのバッファ）、キャンバスの幅 × キャンバスの高さ × 4 の 2 つ分（デコーダの 2 枚のキャンバス、元の大きさ）、項目が自分で読んだファイルのバイト列（`FromBytes` のバイト列はアプリのメモリなので数えない）、ICC があって縮める画像の作業のバッファ（キャンバスと同じ大きさ）1 つ、の合計である。デコーダの構造体と Wuffs の作業のバッファは数えない（キャンバスに比べて小さい）。デコーダを放した項目は、静止画と同じに数える。Flutter とは違う。Flutter は最初のフレームの大きさだけを数える（`packages/flutter/lib/src/painting/image_cache.dart` 401〜405 行目）。縮めないアニメーションの項目は、幅 × 高さ × 4 の 4 つ分とファイルを持つので、1 つ分だけを数えると、実際のメモリが上限の 4 倍を超えうる
  - **デコーダの持ち主と寿命:** ネイティブのデコーダは、最初のフレームをデコードするワーカーが作り、項目が持つ。作れなければ（壊れたファイル、メモリが足りない）、失敗のときの要素を出す。使うのは一度に 1 つのワーカーだけである（次のデコードは、前の画素を UI スレッドが受け取り、そのフレームが描かれてから頼む）。アップロードのバッファも項目が 1 つ持ち、同じ順で、ワーカーと UI スレッドが同時に触らない。レンダラがまだアップロードしていないバッファにも、ワーカーに書かせない。フレームの終わりにアップロードが待ったままなら（レンダラの無い木、レンダラが描かなかったフレーム）、`TextureCache` の待ちから取り下げてから、次のデコードを頼む。テクスチャは前のフレームのままで、次の画素が届けば、それをアップロードする。放すのは、繰り返しが終わったとき、どの要素も出していない項目が追い出されたか消されたとき、アプリが終わってキャッシュを捨てたときである。ワーカーがデコードしている間に放すことになったら、ワーカーが戻ってから放す。放すときは、タイマーを止め、行 AN1 の一覧に入っていれば外す。`Evict`・`Clear`・上限で放した項目が、次のフレームで進められることが無いようにするためである。要素が出している項目は、`Evict` や上限で索引から外れても放さない（下の「キャッシュ」）。その要素が出している間は再生を続ける。Flutter も、聞き手のいる画像は `evict` してもメモリから消えず（`image_cache.dart` 237〜238 行目）、タイマーを止めるのは聞き手がいなくなったときだけである（`image_stream.dart` 1170〜1176 行目）
  - **信頼できない入力:** キャンバスの画素のバイト数（幅 × 高さ × 4）には、静止画と同じ上限（`Array.MaxLength`）を当てる。上限を超えるか、キャンバスを確保できなければ、失敗のときの要素を出す。静止画とアニメーションのどちらでも、読んだバイト列や画素の配列を確保できない時（`OutOfMemoryException`）と、ファイルの読み込みが失敗した時（NUL を含むパスのような、ファイルに使えないパスを含む）は、同じ扱いにする。ワーカーで捕まえない例外はプロセスを終わらせるためである（Issue #1155）。フレームの数に上限は要らない（持つのは次の 1 フレームだけ）。途中のフレームがデコードできなければ、デコーダを放し、失敗のときの要素に替える。静止画で、途中で切れた GIF を断るのと同じ扱いである（下の「置き場所と呼び方」）。Flutter も、次のフレームのデコードの失敗を画像の失敗として知らせ、`errorBuilder` の要素に替える（`image_stream.dart` 1109〜1120 行目、`packages/flutter/lib/src/widgets/image.dart` 1217〜1220 行目と 1376〜1378 行目）
  - **アロケーション:** 再生の間、UI スレッドのアロケーションは 0。項目は、アップロードのバッファ 1 つ、ワーカーに渡す作業 1 つ、タイマー 1 つを使い回す。Core のテスト（`ImagePlaybackTests.Playing_AllocatesNothingOnTheUiThread`）が確かめる（§2.14「テストとアロケーション」）。デコードのワーカーを始めるときにスレッドプールへ渡す作業も、1 つの `IThreadPoolWorkItem` を使い回す。デリゲートを渡す形は、アニメーションの 1 フレームごとに、UI スレッドで 32 バイトをアロケーションした（3c の実装で測った）
  - **ヘッドレス（同じ Grill の Q46）:** `HeadlessApp` の既定では、アニメーションの画像は最初のフレームを出し、タイマーを作らない（`HeadlessOptions.ImageAnimation`、既定は false、§12.2）。無限に繰り返す画像はタイマーを持ち続け、`PumpAndSettle` が静止せず、終わりの検査にも掛かるからで、点滅するキャレット（`HeadlessOptions.CaretBlink`、§4.9）と同じ扱いである。Core は、木に内部のスイッチを 1 つ持つ。既定は再生する側で、切るのはテストの土台だけである（OS の設定は後ろに無い）。Flutter にこの種のスイッチは無い。Flutter の `pumpAndSettle` は頼まれたフレームだけを見て、タイマーを見ない（`flutter_test` の `lib/src/widget_tester.dart` 692〜724 行目）ので、再生中の画像があっても静止し、終わりの検査は木を外した後に行う（`lib/src/binding.dart` 1959〜1974 行目と 2524〜2545 行目）。この設計の `PumpAndSettle` はタイマーも待つ（§12.2）ので、同じ形は取れない
- **SVG の画像:** 入れない。行 IM3（v1.x、SVG の色のグリフの行 T11 と同じ時期）に置く。Flutter と Avalonia も本体では読まない。GPUI は resvg で読む（`crates/gpui/src/svg_renderer.rs`）
- **デコーダ（S11 の spike、Issue #730、オーナーが決定）:** 形式ごとに分ける。PNG・GIF・BMP は Wuffs（Google、MIT と Apache-2.0）、JPEG は libjpeg-turbo、WebP は libwebp で読み、静的リンクする。行 T9 の自前の PNG のデコーダ（色のグリフの sbix・CBDT）も Wuffs に替え、PNG のデコーダを 1 つにまとめる（行 IM1）。BMP と ICO の入れ物は自前で読む（ICO の中身は PNG か BMP）。OS のデコーダ（WIC・ImageIO）は使わない。WIC は WebP を Store の拡張機能で読むので、6 つの形式をどの PC でも読めるとは限らず、EXIF の向きと色の変換も呼ぶ側が書く。spike は、Wuffs に統一する案を、Skia と同じ組（libpng・libjpeg-turbo・libwebp、GIF は Wuffs）と T9 のデコーダと比べた（MSVC、Wuffs は `WUFFS_CONFIG__ENABLE_MSVC_CPU_ARCH__X86_64_V3` で SIMD を有効にして）。読めるか: 6 つの形式を読んだ（読めないのは算術符号の JPEG と 12 ビットの JPEG。12 ビットは、spike で使った libjpeg-turbo の 8 ビットの API（`jpeg_read_scanlines`）でも読まなかったが、libjpeg-turbo 3 は同じ作りに 12 ビットの API（`jpeg12_read_scanlines`）を持ち、読める）。JPEG と WebP の画素は Skia の組とすべて同じ、PNG は T9 と 1 段以内。速さ（デコード 1 回の中央値）: PNG は Wuffs が libpng より 1.3〜1.6 倍速い（写真の PNG 1920 × 1080 で 17.1〜17.5 ms と 27.2〜27.7 ms）。JPEG は Wuffs が 1.25〜1.5 倍、ロッシーの WebP は 1.3 倍、ロスレスの WebP は 2 倍遅い。T9 は libpng より 2.6〜3.5 倍遅い。大きさ（何も読まない実行ファイルからの増分）: 分ける組 +871,936 バイト、Skia の組 +947,200 バイト、Wuffs だけ +372,224 バイト。大きいのは libjpeg-turbo（+524,288 バイト）。JPEG の EXIF の向き（APP1 の IFD0 のタグ 0x0112）と ICC（APP2 をつなぐ）は、デコーダの外で自前で読める（spike で 100 行ほどの C# が libjpeg-turbo と同じ値を読んだ）。Wuffs は既定で PNG のチェックサムを確かめない（PngSuite の壊れた 2 枚を読んだ。チェックサムを確かめない quirk を立てていたのは C++ の `wuffs_aux` で、C の API は既定で確かめる）。製品では確かめる（IM1 の Grill の Q4、Issue #737。libpng と T9 と同じく、壊れた PNG を黙って読まない。遅くなる分は行 IM1 の 1a で測り、5〜9 % だった、`docs/benchmarks/im1-decoders.md`）。12 ビットの JPEG は読まず、失敗のときの要素を出す（Q5。Skia の JPEG のデコーダも 8 ビットだけを読む）
- **置き場所と呼び方（IM1 の Grill の 2 ラウンド目、Issue #739）:** デコーダは新しいプロジェクト `XylemUI.Imaging` に置き（§2.9.1、Q7）、文字の経路（色のグリフの PNG、T9 の自前のデコーダを替える）と Core が参照する。3 つのライブラリは直に P/Invoke せず、`vendor` で作る小さな C の shim を 1 つ通して呼ぶ（Q8）。shim は、画像の大きさと形式を読む（`xi_info`）、BGRA の premultiplied にデコードする（`xi_decode`）、の 2 つを C# に見せる（`native/imaging/xylemui_image.c`）。行 IM1 の 3c で、`xi_info` がアニメーションかどうかも返すようにし、アニメーションのデコーダを開く・次のフレームを合成して出す・閉じる、の 3 つの口を足した（上の「アニメーション」の「アニメーションかどうか」と「デコードと合成」）。JPEG の EXIF の向き（と 2 つ目の PR の ICC）は、shim の外の C# が、最初のスキャンの前のセグメントを境界を確かめながら読む（`XylemUI.Imaging` の `Exif`。spike S11 で、同じ読み手が libjpeg-turbo と同じ値を読んだ）。範囲を返す口を shim に持たせるより、マネージドで境界を確かめる形のほうが安全なので、IM1 の 1a で決め直した（Issue #743）。ICO の入れ物と、中のビットマップ（32・24・8・4・1 ビット、AND マスク。32 ビットで AND マスクの無いものはアルファだけ）も C# が読み、中の PNG は shim に渡す。途中で切れた JPEG は、libjpeg-turbo が足りない行を補って読む（Skia も、そろわない JPEG を、そろった分まで出す）。PNG・GIF・BMP は途中で切れると断る。Wuffs の C の API は、多くが `static inline`（`wuffs_base__make_pixel_format` など）で、形式を見分けて読む `wuffs_aux` は C++ なので、P/Invoke で書けない（§0 の表「ネイティブ連携」の例外）。libjpeg-turbo と libwebp は直に呼べるが、同じ shim の口にそろえ、C# は 3 つのデコーダを 1 つの口で呼ぶ（§0 の同じ行に書いた）。shim と 3 つのライブラリは HarfBuzz と同じく、NativeAOT では静的ライブラリを、JIT では DLL を、同じ宣言から読む（§9）。libjpeg-turbo の SIMD は NASM で作るので、NASM の zip を `vendor/versions.lock` に版と SHA-256 で固定し、`vendor/build.ps1` が取って PATH に足す（Q9）。開発の機械にも CI にも何も入れない
- **EXIF の向きと色:** EXIF の向きを当てる（Flutter の `image_generator.cc` 155〜188 行目、GPUI の `platform.rs` 3243〜3247 行目）。埋め込みの ICC は sRGB に直す（Flutter の Impeller、`image_decoder_impeller.cc` 119〜154 行目）。変換には Skia の skcms（BSD-3）を使う。Avalonia は向きも色も当てない。GPUI は色を直さない。アニメーションの WebP も、すべてのフレームを sRGB に直す（上の「アニメーション」の「色」）
  - **比べたもの（IM1 の Grill の 5 ラウンド目、Issue #759）:** Flutter 3.47.8 と、Flutter が固定する Skia の commit `8df24be`（2026-07-08、Flutter の `DEPS` 19 行目）。Avalonia 12.1.4 は、デコードで色空間を渡さない（`src/Skia/Avalonia.Skia/ImmutableBitmap.cs` 28 行目の `SKBitmap.Decode`）。GPUI（zed v1.25.3）の `image` クレートは、ICC を読まずに sRGB とみなす（`crates/gpui/src/platform.rs` 3230〜3255 行目）
  - **どこで直すか・アルファの順（同じ Grill の Q23）:** ICC のバイト列は C# が形式ごとに読む（JPEG は APP2 をつなぎ、PNG は iCCP を `ZLibStream` で展開し、WebP は RIFF の ICCP の chunk）。1a で決めたとおり、境界はマネージドで確かめる。変換の要る画像だけ、shim を premultiply しない出力でデコードさせ、shim が skcms で sRGB に直してから premultiply する（`skcms_Transform` の Unpremul から PremulAsEncoded へ）。Skia も、変換は premultiply していない値で行い、最後に premultiply する（`src/codec/SkCodec.cpp` 884〜889 行目）。premultiply した 8 ビットの値を変換し直す形は、アルファの小さい画素で精度が落ちるので取らない。色の情報が無いか、sRGB とみなせる画像は、今のまま premultiply した出力でデコードし、変換しない
  - **iCCP の無い PNG（同じ Grill の Q24）:** iCCP は sRGB の chunk より先に見る。PNG の仕様は両方あるときの順を決めていないが、Skia は「ICC の方が具体的で、sRGB の chunk は色を扱わないデコーダのための予備」としている（`SkPngCodec.cpp` の read_color_profile のコメント、PR #760 のレビュー）。iCCP が無ければ、sRGB の chunk があれば sRGB。無ければ cHRM（原色）と gAMA（ガンマ）から色の情報を作る。gAMA が無ければ sRGB の曲線、cHRM が無ければ sRGB の原色にする。Skia と同じ（`src/codec/SkPngCodec.cpp` 330〜378 行目。Skia のコメントによると、Blink はこの場合に色の情報を作らない）
  - **CMYK の JPEG（同じ Grill の Q25）:** CMYK の ICC があれば skcms で直す。skcms は、Photoshop の反転した CMYK を前提にする（`modules/skcms/skcms.cc` 2882〜2888 行目、「これまで見たのはこれだけ」）。無ければ、今の扱い（反転した Adobe の CMYK を素直に計算する）のまま。Skia と同じ
  - **読めない ICC・種類の合わない ICC（同じ Grill の Q26）:** skcms が解析できない ICC と、画像と種類の合わない ICC は無視して sRGB とする。種類の合わない ICC は Skia の規則と同じで、JPEG は CMYK の画像に CMYK でない ICC・グレーの画像にグレーでも RGB でもない ICC・それ以外の画像に RGB でない ICC（`src/codec/SkJpegCodec.cpp` 151〜179 行目）、PNG は CMYK の ICC とカラーの画像のグレーの ICC（`src/codec/SkPngCodecBase.cpp` 71〜89 行目）、WebP は RGB でない ICC（`src/codec/SkWebpCodec.cpp` 275〜287 行目）。GIF と BMP は色の情報を読まない（Skia も読まない）。ICO の中の PNG は PNG の規則に従う
  - **出力（同じ Grill の Q27）:** 8 ビットの sRGB にし、範囲の外の色は端に抑える。Flutter の Impeller も目標の色空間は常に sRGB で（`engine/src/flutter/lib/ui/painting/image_decoder_impeller.cc` 137・147・152 行目）、広い色域の出力（F16 など）を使うのは、GPU が広い範囲の形式を扱えて画像の色域が sRGB より広いときだけである。D3D11 のスワップチェーンは 8 ビットの BGRA なので、広い色域は扱わない
  - **sRGB とみなせる色の情報（同じ Grill の Q29）:** 色の情報が sRGB と近ければ（`skcms_ApproximatelyEqualProfiles`）、変換しない。Skia と同じ（`src/codec/SkCodec.cpp` 849〜858 行目）。sRGB の ICC を埋め込んだ写真の変換の費用がなくなる
  - **skcms の取り込み（同じ Grill の Q28）:** Flutter 3.47.8 が固定する Skia の commit `8df24be` の `modules/skcms` から、`skcms.cc`・`skcms.h`・`src` の 7 つのファイル（ヘッダ、`Transform_inl.h`、Baseline・Hsw・Skx の 3 つの変換）と Skia の `LICENSE`（BSD-3）を、`raw.githubusercontent.com/google/skia/<commit>/...` からファイルごとに取り、`vendor/versions.lock` に SHA-256 を書く（Wuffs と同じ形）。skcms は C++ なので、shim のライブラリに C++ として入れる。Hsw は `/arch:AVX2`、Skx は `/arch:AVX512` で作り、skcms が実行時に CPU を見て選ぶ。skcms は SIMD を Clang と GCC のベクタ拡張で書き、MSVC では SIMD を持たない portable の道になる（`src/skcms_internals.h` 103〜122 行目）ので、skcms だけを LLVM の clang-cl で作る（IM1 の Grill の Q31、オーナーが決定）。LLVM の Windows 向けの配布（23.1.3、xz）を版と SHA-256 で固定し、`vendor/build.ps1` が clang-cl とその組み込みのヘッダだけを取り出す。NASM と同じく配らず、開発の機械にも CI にも何も入れない。Skia も Windows では clang で作る。1,220 万画素を Display P3 から sRGB に直す変換は、clang-cl で 1 画素 6.3〜6.6 ns、MSVC で 39.5〜41.4 ns だった。skcms には版のタグが無く、`skia.googlesource.com/skcms` の archive は同じバイト列になる保証が無く、GitHub の `google/skcms` は 2025-10 で止まっていて Skia の使う commit（`6010f358`）が無いので、使わない
  - **受け入れ（同じ Grill の Q30）:** LittleCMS の変換は relative colorimetric の intent に固定する（skcms はこの intent だけを持つ。PR #760 のレビュー）。色を確かめる画像は Pillow で作る（Display P3・Adobe RGB・CMYK の ICC を埋め込んだ JPEG・PNG・WebP と、gAMA と cHRM だけの PNG）。正しい値は Pillow の `ImageCms`（LittleCMS）で sRGB に変換した画素とし、各チャンネル 2 以内（skcms と LittleCMS は計算の精度が違うので、ぴったりにはならない）。変換の費用を 100 万画素あたりで測る
- **読み込み元:** ファイルのパス、バイト列、アセンブリに埋め込んだリソースの 3 つ。ネットワークからは読まない。アプリが取ってきたバイト列を渡す（Avalonia も本体に持たない）
- **デコードの大きさ:** アプリが目標の幅か高さを指定できる。指定が無ければ元の大きさでデコードする（Flutter の `cacheWidth`・`ResizeImage`、`image_provider.dart` 1227〜1263 行目。Avalonia の `Bitmap.DecodeToWidth`）。デコードはワーカーのスレッドで行い、結果は UI スレッドへ渡す（下の「デコードのスレッド」）。アニメーションの画像にも、同じ目標の大きさと下の上限を当てる（上の「アニメーション」の「デコードの大きさ」）
  - **単位（IM1 の Grill の 4 ラウンド目の Q16、Issue #753）:** 目標の幅と高さは、デコードした画像の画素の数で指定する。窓の表示の倍率は掛けない。大きさを指定しない箱は、その画素の数を論理ピクセルにする（上の Q12）。Flutter の `cacheWidth` も画素で、表示の倍率では割らない。倍率で物理と論理を換えるなら、呼ぶ側が `devicePixelRatio` で換える（3.47.8 の `packages/flutter/lib/src/painting/image_provider.dart` 1254〜1255 行目の See also。同じ所の例、1247 行目は、画面の幅の半分を倍率を掛けずに渡す）。Avalonia の `DecodeToWidth` も画素で、DPI は 96 に固定する（12.1.4 の `src/Skia/Avalonia.Skia/ImmutableBitmap.cs` 116〜119 行目）。論理ピクセルで指定させて倍率を掛ける形は、倍率の違うモニタへ窓を移すとデコードし直すことになり、比べた 3 つのどれも取らない
  - **片方だけ・拡大（同じ Grill の Q17）:** 幅か高さの片方だけを指定したら、縦横の比で他方を決める（Flutter の `painting.dart` 9115〜9119 行目）。両方を指定したら、その大きさにする。元の画像より大きい値は、辺ごとに元の大きさに抑え、拡大しない。Flutter の既定（`ResizeImagePolicy.exact`、`allowUpscaling = false`、`image_provider.dart` 1270〜1271 行目と 1368〜1378 行目）と同じである。Avalonia は抑えず、拡大もする（`ImmutableBitmap.cs` 99〜105 行目）
  - **縮め方（同じ Grill の Q18）:** ワーカーのスレッドの CPU で、2 段で縮める。JPEG は、libjpeg-turbo の DCT の段階（1/8〜7/8）のうち、目標以上で最も小さい大きさにデコードする（shim に倍率の引数を足す）。そこから目標の大きさまで、面積の平均（box）で縮める。Flutter も Avalonia も 1 段目は同じ（Skia の `SkCodec::getScaledDimensions`、Flutter の `engine/src/flutter/lib/ui/painting/image_decoder_impeller.cc` 383〜387 行目、Avalonia の `ImmutableBitmap.cs` 75〜79 行目）。2 段目は、Flutter は普通は GPU で縮め、テクスチャの上限を超える画像などは CPU の mipmap なしの bilinear で縮める（同じファイル 421〜425 行目と 244〜246 行目）。Avalonia は linear と mipmap で縮める（`src/Skia/Avalonia.Skia/SkiaSharpExtensions.cs` 25〜28 行目）。GPU で縮める形は元の大きさでアップロードすることになり、1b-1 の計測では一辺 4,096 画素の 1 枚で 8.3 ms かかる。bilinear だけでは大きく縮めたときに模様が出るので、面積の平均にする
  - **テクスチャの上限（同じ Grill の Q19）:** デコードした画像が一辺 8,192 画素（`TextureCache.MaxSide`）を超えたら、縦横の比を保って長い辺を 8,192 画素に縮める（上の縮め方で）。目標の大きさを決めた後に当てるので、目標が 8,192 画素を超えて指定されたときも同じに縮める。Flutter もテクスチャの上限へ縮めるが、辺ごとに抑えるので比が崩れることがある（`image_decoder_impeller.cc` 349〜353 行目）。GPUI はアトラスに入らず描かない（zed v1.25.3 の `crates/gpui/src/elements/img.rs` 495〜504 行目は `log_err` だけ）
- **キャッシュ:** デコードした画像を、アプリに 1 つのキャッシュに持つ（下の「範囲と鍵」）。同じ読み込み元を同じ目標の大きさで出す要素は、1 回のデコードと 1 つの `ImageHandle` を分け合う。枚数とバイト数の上限を超えたら、最近使っていないものから外す。出ている画像は、外されても、出ている間は放さない。形は Flutter の `ImageCache` と同じで、違うのは、`Clear` の範囲と、アニメーションの数え方（上の「数えるバイト数」）である。行 IM1 の 3a で実装した（Issue #769）
  - **比べたもの（IM1 の Grill の 6〜8 ラウンド目、Issue #765）:** Flutter 3.47.8 の `ImageCache`（`packages/flutter/lib/src/painting/image_cache.dart`）と、GPUI（zed v1.25.3）の `RetainAllImageCache`（`crates/gpui/src/elements/image_cache.rs`）。GPUI のキャッシュには上限が無く、アプリが `clear` か `remove` を呼ぶまで画像を持ち続ける（同じファイル 251〜282 行目）。Avalonia 12.1.4 は画像のキャッシュを持たない
  - **範囲と鍵:** キャッシュはアプリに 1 つである（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1897#issuecomment-8300755865)。前は窓ごとだった、同じ Grill の Q32）。Flutter のキャッシュもプロセスに 1 つである（`packages/flutter/lib/src/painting/binding.dart` 28 行目）。同じ画像を 2 つの窓で出しても、デコードとテクスチャは 1 つで済み、部品を別の窓へ移しても画像が途切れない。窓ごとにした理由は、`ImageHandle` とテクスチャが窓の `TextureCache` とレンダラの物だったことである。行 MW1 でデバイスがアプリに 1 つになり、その理由は無くなった。持ち主と作り方は、§2.7「別の窓へ移す時」に書く。鍵は（Q32）、読み込み元と、アプリが指定した目標の幅と高さの組である（Flutter の `ResizeImageKey`、`packages/flutter/lib/src/painting/image_provider.dart` 800〜831 行目）。読み込み元の等しさは `ImageSource` の等しさで、同じパスの文字列、同じアセンブリと名前、同じメモリの範囲（配列・位置・長さ。中身は比べない）のどれかである。指定の無い辺は、無いこととして鍵に入る。元の画像より大きい目標は、元の大きさに抑えるので同じ画素になるが、鍵は別のままにする（元の大きさは、デコードするまで分からない）
  - **項目と 3 つの組（同じ Grill の Q32 と Q40）:** 索引は、鍵から項目を引く。項目は、`ImageHandle`、出している要素の数、数えるバイト数を持つ。項目は、次の 3 つの組のうち 1 つ以上に入っている。Flutter の `_pendingImages`・`_cache`・`_liveImages` と同じ分け方である（`image_cache.dart` 87・88・94 行目）
    - デコード中: デコードを頼んで、結果を待っている
    - 数える組: 上限の勘定に入っていて、最近使った順に並ぶ
    - 出ている: 出している要素が 1 つ以上ある
  - **規則（同じ Grill の Q32・Q33・Q40）:** キャッシュを触るのは UI スレッドだけである（デコードの結果は UI スレッドに届く、下の「デコードのスレッド」）
    - 要素が鍵を求める: 項目があれば、要素の数を 1 つ足し、数える組の中なら、いちばん新しい側へ移す。数える組の外の項目（出ているので生きている）は、下の「デコードが済む」と同じ検査を通して、数える組へ戻す（Flutter の `putIfAbsent`、`image_cache.dart` 342〜360 行目）。デコード中の項目なら、そのデコードを分け合い、もう 1 回は頼まない（同じファイル 330〜337 行目）。項目が無ければ、作ってデコードを頼む
    - デコードが済む: 項目のバイト数が `MaximumBytes` 以下で、`MaximumCount` が 0 でなければ、数える組に入れる。それから、枚数かバイト数が上限を超えている間、数える組のいちばん古い項目を、出ているかどうかを見ずに組から外す（Flutter の `_touch` と `_checkCacheSize`、同じファイル 285〜293 行目と 490〜515 行目）。`MaximumBytes` より大きい画像は、数える組に入れず、ほかの画像も追い出さない。表示はする（同じファイル 318〜319 行目）
    - 数える組から外れた項目: 出している要素が無ければ、その場で `TextureCache.Release` し、索引から消す。要素があれば、出ている間は生きていて、索引からも引ける（Flutter の `_liveImages`、同じファイル 94 行目と 295〜304 行目）
    - 要素が外れる（Scope が捨てられた、読み込み元が変わった）: 要素の数を 1 つ引く。0 になった項目は、数える組の中なら残り、次に同じ鍵を求めた要素がデコードせずに使う。組の外なら放す
    - 出ている画像も数える（Q40）: 出ている画像は、上限の一部を使う。出ていない画像だけを数える形は、生きている画像の合計が「出ている分 + 上限」まで増えるので取らない
    - デコードの失敗: 失敗した項目は残さない。待っていた要素は失敗のときの要素を出し、後から同じ鍵を求めた要素はデコードをやり直す（Flutter も、失敗した鍵をキャッシュから外す、`image_provider.dart` 1431〜1441 行目）
    - 待つ要素がいなくなったデコード: 始まる前なら飛ばし、項目を消す（1b-2 のまま、下の「1b-2 の実装」）。走っているデコードは、済んだら、出ていない項目として上の検査を通す。済んだ画素を捨てると、同じ鍵が次に来たときにもう一度デコードするからである。Flutter も、聞き手のいなくなった読み込みを、済んだらキャッシュに入れる（キャッシュ自身が読み込みの聞き手になる、`image_cache.dart` 401〜416 行目）
  - **上限（同じ Grill の Q33）:** 枚数とバイト数で数える。静止画のバイト数は、幅 × 高さ × 4 である（Flutter の `ImageInfo.sizeBytes`、`packages/flutter/lib/src/painting/image_stream.dart` 115 行目）。既定は 1,000 枚と 100 MiB（104,857,600 バイト）で、Flutter の既定と同じである（`image_cache.dart` 18〜19 行目）。100 MiB は、一辺 512 画素の画像（512 × 512 × 4 = 1 MiB）の 100 枚分に当たる。3a で、§11 の 100 枚の画像の場面を作り、この既定のまま、スクロールの定常状態のアロケーションが 0 であることを確かめる。上限はアプリが変えられる（下の API）
  - **数えないもの:** 数えるのはデコードした画素で、GPU の上の mipmap は数えない。mipmap は 1/4 + 1/16 + … = 1/3 を足すので、テクスチャは数えたバイト数の 4/3 倍になり、100 MiB の上限は GPU の上で約 133 MiB（100 × 4/3）に当たる。CPU の画素はアップロードが済んだら捨てる（下の「持ち主と寿命」）。デバイスを失った時は、元の読み込み元からデコードし直す（§5.0.2「デバイスの喪失からの復帰」の「画像」）ので、アップロードの後は二重に持たない。`FromBytes` のバイト列はアプリのメモリなので数えない
  - **上界（3a のテストで確かめる）:** 上の検査の後、数える組は 2 つの上限の中にある（枚数 ≦ `MaximumCount`、バイト数の合計 ≦ `MaximumBytes`）。アプリが生かしている画像は、数える組と、組の外で出ている画像の合計である。窓が増えても、数える組の上限は変わらない
  - **API（同じ Grill の Q39）:** Core の `public static class ImageCache`（名前空間は `XylemUI`）に、`static int MaximumCount { get; set; }`、`static long MaximumBytes { get; set; }`、`static void Evict(ImageSource source)`、`static void Clear()` を置く。`AppFonts`（§4.5）と同じく、UI スレッドからだけ呼ぶ。入口で `UiThread.VerifyAccess` を呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12）。この API は、アプリに 1 つのキャッシュに効く。上限の値もアプリに 1 組で、どの窓が開いていても、開いていなくても変わらない
    - `MaximumCount`（既定 1,000）と `MaximumBytes`（既定 104,857,600）: 下げると、その場で、数える組を、古いものから外す。0 にすると、出ていない画像を残さない。負の値は `ArgumentOutOfRangeException` を投げる（Flutter の `maximumSize` と `maximumSizeBytes`、`image_cache.dart` 109〜123 行目と 147〜161 行目。Flutter は負の値を assert で断る）
    - `Evict(source)`: その読み込み元の項目を、目標の大きさに関わらず、索引から外す。出ていない項目は、その場で放す。出している要素は今の画像を出し続け、最後の要素が外れたら放す。後から同じ読み込み元で作った要素は、デコードし直す。鍵がパスなので、この口が無いと、ディスクの上で書き換えたファイルを読み直せない（Flutter の `ImageCache.evict`、同じファイル 244〜270 行目と、`ImageProvider.evict`、`image_provider.dart` 615〜622 行目。GPUI の `App::remove_asset`、`crates/gpui/src/app.rs` 3010〜3013 行目と、`RetainAllImageCache::remove`、`image_cache.rs` 275〜282 行目）。デコード中の項目も外す。待っている要素は結果を受け取って出すが、結果は索引に入らず、後から同じ読み込み元を求めた要素は新しくデコードする（Flutter の `evict` も、デコード中の項目を外す）。`source` が null なら `ArgumentNullException` を投げる
    - `Clear()`: すべての項目を索引から外す。出ている画像も外し、出している要素は今の画像を出し続ける。すべての読み込み元に `Evict` を当てたのと同じである（GPUI の `RetainAllImageCache::clear`、`image_cache.rs` 266〜272 行目）。Flutter とは違う。Flutter の `clear` は、出ている画像を索引に残し（`image_cache.dart` 180 行目のコメント）、それを外す `clearLiveImages` を別に持つ（481〜486 行目）。口を 1 つにするのは、`Clear` の後に作った要素が、`Evict` の後と同じく、必ず読み直すようにするためである
  - **窓を閉じたとき:** 窓の根の Scope が捨てられ、要素が項目から外れる。数える組の項目は、上限まで残る（2027-01-02 の決定、上の「範囲と鍵」）
  - **アプリが終わるとき:** キャッシュのすべての項目を放す。デコード中のものは、結果が届いたら捨てる
  - **アロケーション:** 索引は、構造体の鍵の辞書である。最近使った順は、項目の中の前後の参照でつなぐ。鍵を引く・順を移す・組から外す、はアロケーションしない。項目を作るのは、デコードを頼むときだけである
- **表示:** 読み込み中と失敗のときに、それぞれ代わりの要素を渡せる（GPUI の `with_loading`・`with_fallback`、`crates/gpui/src/elements/img.rs` 166〜173 行目。Flutter の `loadingBuilder`・`errorBuilder`）。枠への合わせ方は `Fill`・`Contain`・`Cover`・`ScaleDown`・`None` の 5 つで、既定は `Contain`（GPUI の `ObjectFit`、`crates/gpui/src/style.rs` 29 行目）。`Cover` と `None` で切り取った範囲を縮めて描くと、範囲の端の画素に、範囲の外の画素が少し混ざる。trilinear は小さい mipmap を読み、mipmap の画素は範囲の外の画素との平均だからである（IM1 の Grill の Q21、PR #750 のレビュー）
- **API（IM1 の Grill の Q1、Issue #737）:** 要素は `Elements.Image(ImageSource source, ImageOptions? options = null)`。読み込み元は `ImageSource.FromFile(string path)`・`ImageSource.FromBytes(ReadOnlyMemory<byte> data)`・`ImageSource.FromResource(Assembly assembly, string name)` の 3 つ（上の「読み込み元」）。`ImageOptions` は、`Fit`（型は `ImageFit`、既定 `Contain`）、デコードの目標の幅と高さ（`DecodeWidth`・`DecodeHeight`、上の「デコードの大きさ」）、読み込み中と失敗のときの要素（`Loading`・`Error`、`Func<Element>`、上の「表示」）、`Label` を持つ。Flutter の `Image` の引数（既定のコンストラクタの `image`・`fit`・`loadingBuilder`・`errorBuilder`・`semanticLabel`、3.47.8 の `packages/flutter/lib/src/widgets/image.dart` 358〜372 行目。`cacheWidth`・`cacheHeight` は `Image.network`・`Image.file`・`Image.memory` などの名前付きのコンストラクタの引数、402 行目から）を 1 つの値にまとめた形である。読み込み元はバイト列までで、ストリームは受けない（アプリは読んでからバイト列で渡す。#738 のレビュー）。読み込み元を後から変える `Elements.Image(Func<ImageSource> source, ImageOptions? options = null)` も置く（`Text(Func<string>)` と同じ形、IM1 の Grill の Q20、Issue #753）。読み込み元が変わったら、古い画像はすぐに手放し、新しい画像が来るまで読み込み中の要素を出す。手放すとは、3a からは、キャッシュの項目から要素の数を 1 つ引くことで、`Release` はキャッシュが行う（上の「キャッシュ」の規則）。新しい読み込み元の項目がキャッシュにあれば、読み込み中の要素を挟まずに、その画像を出す。値の等しい読み込み元に変わったときは何もしない（Flutter も、新しい読み込みの鍵が今のものと等しければ何もしない、`image.dart` 1277〜1279 行目の `_updateSourceStream`）。Flutter の既定（`gaplessPlayback = false`、`packages/flutter/lib/src/widgets/image.dart` 1285〜1289 行目）と同じで、GPUI も新しい読み込み元を読む間は古い画像を出さない。古い画像を出し続ける欄（Flutter の `gaplessPlayback`）は、要る場面が出たら足す。キャッシュの上限と、読み込み元を外す口は、`ImageCache` に置く（上の「キャッシュ」の API）
- **Viewbox（行 B3）:** 同じ `ImageFit` で中身を箱に合わせて縮める Core の要素 `Elements.Viewbox` は、§13.1「入れ物の組」に書いた。はみ出す時に切り抜くのは、この節の `Image` と同じである
- **読み上げ（同じ Grill の Q2）:** `Label` があれば画像の役（`SemanticsRole.Image`）でその名前を出し、無ければ `AccessibilityInfo.Excluded` を付けて飾りにする（アイコンと同じ、下の「アイコン」の API）。Flutter の `Image` は、`excludeFromSemantics` でなければ、`semanticLabel` が無くても名前の空の画像の節を出す（`image.dart` 1425〜1429 行目）。UIA では名前の無い画像の節は「イメージ」とだけ読まれ、何の画像か伝わらないので、取らない。HTML の `alt=""` も飾りの扱いである
- **デコードのスレッド（同じ Grill の Q3）:** デコードは .NET のスレッドプールで流し、同時に流すデコードを `max(1, Environment.ProcessorCount / 2)` までにする。待つデコードは頼まれた順に並ぶ。大きな写真を何枚も同時に開いて、デコードの途中のメモリが一度に膨らむのを避ける。Flutter は IO のスレッドと並列のワーカーでデコードする。結果（画素・大きさ・成否のただの値）は、要素を作ったときに UI スレッドで取った `SynchronizationContext` に `Post` し、UI スレッドで 1 件ずつ batch に包まれて動く（Tooltip や TextField の時計と同じ道）。フレームワークの中の知らせは、アプリの受け手と取り合わない内部の作業として流す、という §2.12 の D3 の決定に合わせた（IM1 の Grill の Q22、Issue #755）。Avalonia の `Dispatcher.Post(Action)` も GPUI の `ForegroundExecutor::spawn` も、作業の結果をそのまま UI スレッドの作業として流す。`ImageHandle` は、UI スレッドで `TextureCache.Add` するときに作る（`TextureCache` は UI スレッドのもの）。`SynchronizationContext` の無いところ（ループを回さない木）で作った要素は、その場でデコードする
- **2 つ目の PR の実装（Issue #761、`docs/benchmarks/im1-color.md`）:** C# の `ColorReader` が、JPEG の APP2 の ICC の chunk（番号の順につなぎ、数が合わない・番号が重なる・欠けるものは捨てる。Skia の `SkJpegMetadataDecoderImpl.cpp` と同じ）、PNG の iCCP（`ZLibStream` で 4 MB まで展開）・sRGB・gAMA・cHRM、WebP の ICCP を読み、skcms が先読みする 4 バイトの余白を付けて shim の `xi_decode` に渡す。shim は skcms で解析し、画像と種類の合わないもの・sRGB に近いものを捨て、premultiply しない出力（JPEG は不透明、CMYK の ICC の CMYK の JPEG は CMYK のまま）でデコードしてから、同じバッファの上で 8 ビットの sRGB に直す（入力と出力の画素が同じ大きさなら、skcms は同じバッファの上で変換できる、`skcms.cc` 2780 行目）。グレーの JPEG は、PR #760 のレビューが挙げた 1 チャンネルの形でなく、BGRA に広げてから変換する。skcms はグレーの ICC を、3 つのチャンネルに同じ曲線と、白の点の対角の行列にする（`skcms.cc` 1474〜1488 行目）ので、同じ値になる。色を直すのは画像の要素の道（`TryDecodeTo`）だけで、色のグリフ（sbix・CBDT）の PNG は直さない。skcms は、lut16 の表の中の CIELAB を ICC v4 の符号化で読み（`Transform_inl.h` 1139〜1143 行目の lab_to_xyz）、v2 の古い符号化で読む LittleCMS と、テストの CMYK の ICC で各チャンネル最大 8 違った。Skia の読み方なので合わせ、テストの ICC は両方が同じに読む v4 の lutAtoBType にした
- **大きさ（IM1 の Grill の 3 ラウンド目の Q12、Issue #745）:** 大きさを指定しない `Image` の箱は、デコードした画像の画素の数を、そのまま論理ピクセルの大きさにする（Flutter の `Image` は `scale` 1.0 の画像をこの大きさで置く。HTML の `<img>` と Avalonia の `Image` も同じ）。幅か高さの片方だけを指定したら、縦横の比で他方を決める。容器が伸ばして決めた辺も、指定した辺と同じに数える。Flex の行や列が交差軸で伸ばした辺（容器の交差の大きさが決まっている時。CSS Flexbox §9.8）と、Block の auto の幅（Block の幅いっぱい）である。絵より狭ければ縮む（決定（[Issue #2270 のコメント 8120361434](https://github.com/YUKIKEDA/XylemUI/issues/2270#issuecomment-8120361434)））。絵より広ければ広がる（決定（[Issue #2270 のコメント 8283696513](https://github.com/YUKIKEDA/XylemUI/issues/2270#issuecomment-8283696513)）。WinUI と Avalonia の `Image` も、既定の `Stretch.Uniform` で広がる。CSS の Block の中の `img` と、Flutter のゆるい幅の制約の `Image` は、絵の大きさのまま）。広げたくない時は、`Width` か `MaxWidth` を指定する。Flutter の `Image` が、きつい幅の制約の時に比を保つのと同じ。Chromium の `img` は Block の中で絵の幅のまま、Taffy の葉はレイアウトの時に決まった幅を測る関数へ渡さないので、どちらとも違う。`docs/design-decisions.md`「伸ばした辺から絵の高さを決める」）。読み込み中と失敗のときは、代わりの要素の大きさにし、代わりの要素が無ければ 0 にする。デコードが済むと、箱の大きさが変わって layout が走る
- **持ち主と寿命（同じ Grill の Q13）:** `ImageHandle` は、UI スレッドの表 `TextureCache` の世代付きハンドルである（§2.5 の arena と同じ形）。表は、デコードした CPU の画素と、レンダラが作ったテクスチャを持つ。CPU の画素は、アップロードが済んだら捨てる。要素の Scope が捨てられたら論理参照を外し、テクスチャは §5.0.2 の状態機械で解放する（D3D11 は明示の同期が要らない）。行 IM1 の 3a から、要素は `TextureCache` を直に触らない。アプリのキャッシュ（上の「キャッシュ」）が、鍵から `ImageHandle` への索引と要素の数を持ち、`Add` と `Release` を呼ぶ。要素は、キャッシュに鍵を求め、Scope が捨てられたら、項目から要素の数を 1 つ引く。アニメーションの項目のアップロードのバッファは、アップロードの後も捨てず、次のフレームに使い回す（上の「アニメーション」の「デコーダの持ち主と寿命」）。そのために 3c で、`TextureCache` に、今ある枠の画素を書き換える口（`Rewrite`）と、待っているアップロードを取り下げる口（`Withdraw`）を足した。再生を終えた項目は、使い回していたバッファを放す（`DropPixels`）
- **レンダラへの渡し方（同じ Grill の Q14）:** `IRenderTarget.Draw` に、グリフのアトラスと同じく `TextureCache` を渡す。レンダラは、まだアップロードしていない画像を、そのフレームの描画の前にアップロードする（D3D11 は、`D3D11_USAGE_DEFAULT`、シェーダリソースとレンダーターゲットのバインド、`D3D11_RESOURCE_MISC_GENERATE_MIPS`、`MipLevels` 0 で作ったテクスチャに書き、`GenerateMips` で mipmap を作る）。描画の命令 `Image` は、描く四角、`ImageHandle`、元の画像の描く範囲（`Fit` の `Cover` と `None` で切り取る範囲）を持つ。画素のシェーダは mipmap の線形の補間で読み、切り抜き・変換・不透明度は今の描画と同じに当てる
- **テクスチャ:** 画像ごとに 1 枚のテクスチャを作り、アップロードで mipmap も作る。縮めて描くときは mipmap を使った線形の補間にする（Flutter の既定の品質）。アトラスには入れない（GPUI はアトラスに入れるが、自動では追い出さない）。テクスチャの解放は §5.0.2 の状態機械を通す。アニメーションの画像は、フレームごとに同じテクスチャへ画素を書き（`UpdateSubresource`）、mipmap を作り直す（`GenerateMips`）。`ImageHandle` は変わらないので、表示リストは変わらず、描き直すだけである（IM1 の Grill の Q36、Issue #765）。フレームごとに新しいテクスチャを作る形は、フレームのたびにテクスチャの確保と解放が走るので取らない。費用の目安は、1b-1 で測った新しい画像 1 枚のアップロード（テクスチャを作ってから GPU が終わるまで）で、一辺 256 画素で 0.06 ms、1,024 画素で 0.36 ms、2,048 画素で 1.90 ms である（`docs/benchmarks/im1-draw.md`）。大きさに比例するので、アニメーションの画像にも目標の大きさを当てる（上の「アニメーション」の「デコードの大きさ」）。同じテクスチャへ書くフレームごとの費用は、3c で測った（`docs/benchmarks/im1-animation.md`）。描画の呼び出しの始まりから GPU が終わるまでの時間は、新しいテクスチャへのアップロードとほぼ同じで、一辺 256 画素で 0.16〜0.18 ms、1,024 画素で 0.45〜0.47 ms、2,048 画素で 1.55〜1.57 ms である
- **1b-1 の実装（Issue #749、`docs/benchmarks/im1-draw.md`）:** `TextureCache` は、アップロードを待つ枠と、`Release` された枠の 2 つの待ち行列を持つ。どちらも 1 つの枠を 1 回だけ持つので、レンダラが無い間も枠の数より長くならない。レンダラは描画の前に、`Release` された枠のテクスチャを放し（枠が次の画像を持っていれば、その世代のテクスチャは残す）、それから待っている画像をアップロードする。`Release` の後のハンドルを描くのは、表示リストを書く側の誤りで、不変条件の違反にする。描画の命令の元の範囲が画像の大きさの外に出るのも、1b-2 から不変条件の違反にする（`Fit` の計算の誤りを、端の伸びた絵でなく失敗として見せる。IM1 の Grill の Q21）。表示リストは画像の大きさを知らないので、検査はレンダラが行う。画像の一辺は 8,192 画素まで（D3D11 のレンダラが動く最も低い機能レベル 10.0 のテクスチャの上限）。画像ごとにテクスチャを結ぶので、描画の命令は画像ごとに分かれる（同じ画像が続けば 1 回）。1,000 個の四角を 100 枚の画像で描く場面で、Draw の段は 33.7 µs、GPU は 36.9 µs 延びた。画像の画素のシェーダは、起動の時間を延ばさないよう、変換の中の命令のシェーダと同じくスレッドで作る。アップロードは、一辺 1,024 画素の 1 枚で 0.36 ms、4,096 画素の 1 枚で 8.3 ms（GPU が終わるまで）
- **1b-2 の実装（Issue #755、`docs/benchmarks/im1-element.md`）:** 要素のノードは、アプリが持ってスタイルを当てるノードのまま変えない。読み込み中と失敗のときは、代わりの要素をそのノードの子にし（子の大きさが箱の大きさになる）、画像が来たら子を外して葉にする。葉の中身の大きさは、測る関数が画像の画素の数を返す。画像の縦横の比は、アプリが比を指定していなければ、箱のスタイルの `AspectRatio` に入れる（CSS の `aspect-ratio` と同じく、片方の辺だけ指定された箱が他方を比で決める）。画像は、箱から枠線とパディングを除いた内側に、`Fit` で描く。CSS の `object-fit` と同じく中央に置き、切り取る合わせ方は、箱の内側にかかる部分だけを描くので、切り抜きは要らない。描く元の範囲は、画像の範囲に収める。範囲は箱の座標から求めて倍率で割るので、0 から遠い座標の float の丸めが 1 / 倍率 倍になり、箱よりずっと大きな画像では画像の外に 0.1 画素ほど出て、レンダラの不変条件（Q21）に当たった（PR #756 のレビュー）。デコードは、待つ列（`ConcurrentQueue`）と、走っている数の数えで上限を守り、スレッドプールで流す。手放したデコード（読み込み元が変わった、要素が捨てられた）は、始まる前なら飛ばし、終わっていたら結果を捨てる。JPEG の DCT の段階は shim の `xi_decode` に引数を足して渡す。面積の平均の縮め方は、元の画素が出力の画素 2 つまでにしか掛からないことを使い、元の行と画素を 1 回ずつ読む。4,032 × 3,024 の JPEG を幅 1,024 にするデコードは 42.5 ms（元の大きさでは 46.7 ms）、幅 400 では 25.8 ms
- **3a の実装（Issue #769、`docs/benchmarks/im1-cache.md`。アプリに 1 つの形は行 RP1、Issue #1897。計測は窓ごとだった時の物）:** キャッシュは、`AppCore` が 1 つ持つ `AppImageCache` である（作り方は §2.7「別の窓へ移す時」）。アプリの無い木（テストとベンチマーク）は、自分の物を持つ。要素は鍵を求め（`Acquire`）、Scope が捨てられたときと読み込み元が変わったときに項目から外れる（`Leave`）。項目は、数える組の前後の参照のほかに、デコードを待つ要素の並びを持つ（要素の中の、次の要素への参照でつなぐ）。`ImageCache` は、UI スレッドごとに、上限の 1 組と、そのスレッドで作ったキャッシュへの弱い参照の並びを持ち、上限の変更・`Evict`・`Clear` をそれぞれのキャッシュに当てる。アプリのプロセスではキャッシュは 1 つで、並びが要るのは、1 つのスレッドでいくつものアプリを順に動かすテストである。アプリが終わる時は、`AppCore.Dispose` が、窓を閉じた後にキャッシュの `ReleaseAll` を呼ぶ。Scope を捨てて要素が外れても、数える組の画像は残るからである。アプリの無い窓は、根の Scope を捨てる時（`WindowCore.DisposeRoot`）に呼ぶ。2 回呼んでも結果は同じで、その後に鍵を求められたら新しくデコードする。待つ要素がいなくなってから済んだデコードは、数える組に入らないなら、`TextureCache.Add` をせずに画素を捨てる（入れても、その場で `Release` することになる）。キャッシュにある画像を出すときは、読み込み中の要素を出す関数を通らない。その関数は入口でクロージャを確保するので、子を外す処理だけを別の関数にした。キャッシュは、計測のために 4 つの数を持つ: デコードを頼んだ回数、求められた鍵が索引にあった回数、上限が数える組から外した項目の数、済んだ画像が数える組に入らなかった回数。§11.3 の 100 枚の画像の場面は 2 つ作った。ゲートのテスト（16 × 16 の画像 100 個を、200 × 150 のスクロールする箱に）と、NativeAOT の場面 `image-scroll`（512 × 512 にデコードした 100 枚で、既定のバイト数の上限と同じ 104,857,600 バイト。32 × 32 に描く）である。どちらも既定の上限のまま、スクロールの定常状態のアロケーションは 0 だった。`image-scroll` のフレームの CPU は p50 で 7.4〜8.0 µs（同じ格子の箱 100 個は 4.4〜4.7 µs）。1b-2 の場面 `image-tree` は、main が 6.9 µs、この実装が 7.0 µs の回が多く、時計の 1 目盛り（0.1 µs）の差である。要素を main の形に戻したビルドも 7.0 µs が多く、フレームの経路の命令は main と同じで、違うのはフィールドの位置（変位が 8 増えた）と機械語の置き場所だった。実行ファイルは 33,280 バイト増えた
- **アイコン:** Fluent UI System Icons（MIT）のフォントの字形として描く（Flutter の `Icon` は字形を `RichText` で描く、`packages/flutter/lib/src/widgets/icon.dart` 328〜332 行目）。文字の経路（シェーピング、グリフアトラス、文字の色の継承）で描き、新しい依存は要らない。アイコンのフォントは、§4.5 の「アプリのフォント」の口で登録する。それまでの文字の経路は OS のフォントしか探さなかったので、IC1 の Grill の Q6（Issue #708）でこの口を足した。GPUI は SVG をアルファのマスクにし、Avalonia は図形のパスで描く。フォントは、microsoft/fluentui-system-icons のリリース 1.1.344（コミット `a347af9`、2026-10-09）の Regular（2,844,788 バイト）と Filled（2,509,328 バイト）で、そのままでは配布物の目標（§11.3）に合わないので、アプリが使う字形だけをビルドで残す（Flutter の `icon_tree_shaker.dart`）。削る仕組みは HarfBuzz の subset で、IC1 の spike（Issue #716）で確かめた。版は、出てから 2 週間の決まり（`.cursor/rules/dependencies.mdc`）で選び、IC1 の 1 回目の Grill のときの最新（2026-10-30、Regular 2,900,836 バイト）は使わない。どのフォントにも使える `Icon`（フォントと文字のコード）は Primitives に置き、Fluent のフォントと名前の一覧は Theme.Fluent が持つ（§2.9.1、Core は特定のデザインのアセットを持たない）
  - **フォント（IC1 の Grill でオーナーが決定、Issue #704）:** Regular と Filled を使う。どちらも、大きさごとに描き分けた字形を持つ（名前は `ic_fluent_add_16_regular`・`ic_fluent_add_24_regular` など）。Flutter の `fluentui_system_icons` パッケージも、この 2 つを使う。同じリポジトリの Resizable（1,621,748 バイト）は、1 つのアイコンに 20 px の字形を 1 つだけ持ち、どの大きさにも拡大して使う。小さい大きさで線が細る字形になるので使わない。使う字形だけを残すので、元のフォントの大きさは配布物に響かない
  - **API（同じ Grill）:** Primitives に `IconGlyph`（フォントのファミリー、文字のコード、字形を描いた大きさ、を持つ readonly の値）と、要素 `Icon(IconGlyph glyph, float? size = null, Color? color = null, string? label = null, bool scalesWithText = false)`（`scalesWithText` は行 AX11 で足す） を置く。Flutter の `IconData`（`codePoint`・`fontFamily`）と `Icon` の形である。大きさの既定は、`IconGlyph.Size` の字形を描いた大きさ（`add_24` なら 24 論理ピクセル）。Flutter の `IconData` は大きさを持たず、`Icon` の既定は 24 である。Fluent は大きさごとに字形を描き分けるので、`add_16` を 24 で描くと描き分けた意味がなくなる。そこで `IconGlyph` が大きさを持つ（IC1 の Grill の Q11、Issue #720）。色の既定は文字の色（`Foreground`）を受け継ぐ。`label` が無ければ飾りとして `AccessibilityInfo.Excluded` を付け、読み上げの木にも祖先の名前のたたみにも出さず（§4.4.1「外すノード」）、あれば画像の役（`SemanticsRole.Image`、UIA の `Image`、§4.4.1）でその名前を出す（`AccessibilityInfo`）。Flutter の `semanticLabel` は名前だけを出し、役を付けない（`icon.dart` 348〜350 行目の `Semantics(label: semanticLabel, ...)`）。UIA では、役の無い名前は何の要素か伝わらず、ナレーターは画像の役なら「イメージ」と読むので、役を付ける（IC1 の Grill の Q8、Issue #708）。描くのは、文字の経路で 1 つの字形を描くのと同じである。右から左の書字で左右を反転する欄（Flutter の `matchTextDirection`）は、まだ持たない。Core に書字の向きが無く、反転を決める元が無いためで（向きの値は行 LC1 で Core に入る、§4.11「ロケール」の「書字の向き」）、行 P03b5 で足す（IC1 の Grill の Q10、Issue #720）。配布元が裏返すと印を付けた字形は自動で裏返す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302371906)、§3.5「部品」の「アイコン」。欄の名前は `MatchDirection`（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302635358)））
  - **OS の文字の大きさ（行 AX11、§4.17「アイコン」）:** アイコンは、OS の文字の大きさでは伸ばさない。`Icon` の引数 `scalesWithText`（既定 false）を true にしたアイコンだけが、文字と同じ式で伸び、祖先の `TextScaling` と `MaxTextScale` に従う（[Issue #2592 の 2 巡目の前半](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310400272)でオーナーが決定）
  - **名前の一覧（同じ Grill）:** Theme.Fluent に、`FluentIcons.Add24Regular` のような静的なプロパティ（`IconGlyph` を返す）を置く。フォントの版（リポジトリのコミット）を固定し、その版の JSON（`FluentSystemIcons-Regular.json` と `-Filled.json`、名前から文字のコードへの表）からスクリプトで生成して、生成したものをリポジトリに置く。文字のコードを `const int` で置かない。`const` の値は、使う側の IL に数として埋め込まれ、どのアイコンを使ったかを下の仕組みが見つけられない。静的なプロパティか `static readonly` のフィールドなら、使う側の IL に、そのプロパティを読む命令（`call`・`ldsfld`）が残る。プロパティは式の本体（`public static IconGlyph AccessTime24Regular => new(Regular, 61697);`）で書く。`{ get; } = new(...)` の初期化子で書くと、静的コンストラクタが 19,683 個（Regular 9,779 個と Filled 9,904 個）をすべて作るので、NativeAOT で使わないものを削れない。式の本体なら、使わないゲッターは削られる（spike #716 で、100 個を使うアプリと 1 個を使うアプリの実行ファイルの差が 26,624 バイトで、残したフォントの差とほぼ同じ）。同じ名前のアイコンでも、Regular と Filled で文字のコードは違うことが多い（両方にある 9,743 個のうち 7,580 個。`ic_fluent_home_24` は Regular が U+F481、Filled が U+F488）。文字のコードはどちらも U+E000〜U+F0DAF の範囲にある。そこで `IconGlyph` はフォントのファミリーと文字のコードの組で持ち、名前の一覧は各フォントの JSON から別々に生成する
  - **使う字形だけを残す（同じ Grill）:** Theme.Fluent が持つ MSBuild のタスクが、アプリのビルドの中で次を行う。アプリと参照するアセンブリの IL から `FluentIcons` のプロパティへの参照を集める。その文字のコードだけを、HarfBuzz の subset（`harfbuzz-subset`）でフォントから抜き出す。subset はビルドする機械で動かし、実行ファイルには入らない。実行時にリンクする HarfBuzz は subset を含まない（`-DHB_BUILD_SUBSET=OFF`、`vendor/build.ps1` 27 行目）ので、subset はビルドの機械の向けに `HB_BUILD_SUBSET=ON` で別に作り、Theme.Fluent のビルドの道具として持つ（§0 の表）。できたフォントをアプリに埋め込み、Theme.Fluent はそれを読む。Flutter の `icon_tree_shaker.dart` と同じく、使うものがビルドで分からない書き方（名前の文字列から探す、`IconGlyph` を実行時に作る）をするアプリのために、全部の字形を残す設定（Flutter の `--no-tree-shake-icons`）を用意する。IL から参照を読めることは、spike #716 で確かめた。`System.Reflection.Metadata` で、アプリと、Theme.Fluent を参照するか Theme.Fluent そのもののアセンブリの全メソッドの IL を読み、`FluentIcons` のゲッターを呼ぶ命令を集める。アプリの 100 個と、ライブラリの中の 1 個を、50〜56 ms ですべて見つけた。subset した字形は、輪郭も送り幅も元と同じで、ファミリー名も元のまま（fontTools で比べた）
  - **埋め込み方（IC1 の Grill の Q7、Issue #708）:** 使うアイコンが分かるのは、アプリをコンパイルした後である。そこで、コンパイルの後、NativeAOT のコンパイル（ILC）の前に、ビルドの道具が、残したフォントをアプリのアセンブリへ埋め込みのリソースとして書き足す。道具には Mono.Cecil（MIT）を使う。Mono.Cecil はビルドの機械で動くだけで、実行ファイルには入らない（§0 の表）。Theme.Fluent は、残したフォントのリソース（`XylemUI.Icons.Regular.ttf` と `XylemUI.Icons.Filled.ttf`）を持つアセンブリを探して読み、§4.5 の `AppFonts.Add` で登録する。探すのは、入口のアセンブリ（`Assembly.GetEntryAssembly()`）、無ければ読み込まれているアセンブリ（`AppDomain.CurrentDomain.GetAssemblies()`、NativeAOT でもコンパイルしたアセンブリが並ぶ）の順で、最初にリソースを持つもの。入口のアセンブリが別のホスト（テストのホスト、アプリを読み込む別のプログラム）でも、`.targets` を取り込んだアセンブリが読み込まれていれば見つかる（PR #721 のレビュー）。登録するのは、`FluentIcons` のゲッターが最初に呼ばれたときで、1 度だけである（IC1 の Grill の Q12、Issue #720）。アプリは何も呼ばずにアイコンを使え、アイコンを使わないアプリは何も登録しない。ゲッターが増やすのは真偽の値の比べ 1 つ。ゲッターは要素を作る UI スレッドで呼ばれる。ほかのスレッドで初めて呼ばれると、`AppFonts.Add` と同じく `InvalidOperationException` を投げる。リソースが無い（アプリが Theme.Fluent の `.targets` を取り込んでいない）ときも `InvalidOperationException` を投げ、取り込み方を言う。ILC は書き足した後のアセンブリを読むので、リソースは実行ファイルに入る。spike #716 で、JIT と NativeAOT の publish の両方で `GetManifestResourceStream` が書き足したリソースを読み、trim と AOT の警告が 0 だった。書き足すのは `AfterTargets="CoreCompile"` のターゲットで、2 回目のビルドでは `CoreCompile` が飛ばされ、道具は同じリソースがあれば書き直さない。publish は RID ごとの `obj` にコンパイルし直すので、そこでもう一度書き足す。道具の 1 回は 150〜230 ms
  - **フォントの置き場所（IC1 の Grill の Q13、Issue #720）:** 2 つの TTF と 2 つの JSON は、リポジトリに入れない。`vendor/versions.lock` に版と SHA-256 で 1 行ずつ固定し、`vendor/build.ps1` が取って確かめ、`vendor/out` に置く（HarfBuzz と同じ形、§9）。JSON から生成した `FluentIcons.g.cs` は、リポジトリに入れる。ビルドの機械の向けの subset を含めた HarfBuzz の DLL も、`vendor/build.ps1` が今の HarfBuzz と同じ source から作る
  - **受け入れの値（同じ Grill）:** アイコンを 100 個使うアプリで、残したフォントの大きさが 150 KB 以下。M1a のアプリの配布物は 5 MB 以下のまま（§11.3）。spike #716 で、Regular 51 個が 15,004 バイト、Filled 50 個が 11,944 バイト、合わせて 26,948 バイト（字形 1 つ約 270 バイト）だったので、値は 150 KB のままにする。IC1 の 2 つ目の PR で、E2E の `icons` の場面（Regular と Filled から 50 個ずつ）は 26,696 バイトで、`XylemUI.E2E.exe` は main より 60,928 バイト増えた（`docs/benchmarks/ic1-icons.md`）。E2E は main ですでに 6.0 MB で、M1a の目安の 5 MB を超えていた。M1a の後に計測の場面が増え続けたためで、M1a の場面のアプリだけの大きさは Issue #725 で測る

### 5.0.5 外部サーフェス（D11 の Grill、Issue #162）

アプリが自分の GPU のコードで描いた絵（3D のビューポート、動画、地図）を、UI の木の中の矩形に出す口を持つ。Windows の実装は v1.0 に入れる（行 XS1、G1 の前）。Core の公開 API を固める前に、実装で契約を確かめるためである。macOS と Linux のハンドルの種類は、契約に名前だけ入れ、実装はその OS の行で行う。

**比べた 3 つ（Windows）:**

- **Flutter 3.47.8:** `Texture` ウィジェットが、登録されたテクスチャを矩形に写す。大きさは親が決め、テクスチャは拡縮される（`packages/flutter/lib/src/widgets/texture.dart` 19〜27 行目）。アプリが渡せるのは、`ID3D11Texture2D`、DXGI の共有ハンドル（`engine/src/flutter/shell/platform/common/public/flutter_texture_registrar.h` 35〜40 行目）と、CPU の画素バッファ（同 26 行目の `kFlutterDesktopPixelBufferTexture`、135 行目の `FlutterDesktopPixelBufferTextureConfig`）。アプリが新しいフレームを知らせると、エンジンがフレームを 1 つ予約し（`shell/common/shell.cc` 1343〜1347 行目）、描くときに最新の 1 枚だけを取りに行く（`shell/platform/embedder/embedder_external_texture_gl.cc` 45〜51・203〜204 行目）。同期の仕組みは無い。形式は RGBA のプリマルチプライド（同 114〜115 行目）。大きさを変えるには新しいハンドルを渡す（`shell/platform/windows/external_texture_d3d.cc` 84 行目）。ヒットテストには当たるが、入力は転送しない（`packages/flutter/lib/src/rendering/texture.dart` 95 行目）。アプリに公開するのはアダプタで、デバイスではない（`shell/platform/windows/flutter_windows.cc` 297〜312 行目）。子ウィンドウを埋める形は未対応（`shell/platform/windows/compositor.h` 21 行目）。
- **Avalonia 12.1.4:** `ICompositionGpuInterop.ImportImage` で共有ハンドルを取り込む（`src/Avalonia.Base/Rendering/Composition/CompositionExternalMemory.cs` 11〜32 行目）。同期は、キー付きミューテックスかセマフォ（同 71〜88 行目）。更新のたびに、ミューテックスを取ってテクスチャを写し取り（`src/Skia/Avalonia.Skia/Gpu/OpenGl/GlSkiaExternalObjectsFeature.cs` 191〜209 行目）、最新の 1 枚だけを持つ（`Server/ServerCompositionDrawingSurface.cs` 56〜59 行目）。`OpenGlControlBase` は普通の `Control` で、コンテキストの消失には通知と作り直しがあり（`src/Avalonia.OpenGL/Controls/OpenGlControlBase.cs` 154〜159 行目）、次のフレームを頼む口を持つ（同 256〜263 行目）。子ウィンドウを置く `NativeControlHost` は、回転を軸に沿った箱に直す（`src/Avalonia.Controls/NativeControlHost.cs` 151〜155 行目）。
- **GPUI（zed v1.25.3）:** `surface` は macOS だけ（`crates/gpui/src/elements/surface.rs` 13〜17 行目）。Windows のレンダラは空の実装（`crates/gpui_windows/src/directx_renderer.rs` 816〜821 行目）。zed は、macOS のほかでは、動画のフレームを CPU の画像として毎フレーム送り直す（`crates/livekit_client/src/remote_video_track_view.rs` 78〜90 行目）。

**契約（Grill の 1 回目、オーナーが決定）:**

- **アプリが渡せるもの:** 種別つきのハンドルの 1 つの契約にする。種類は 2 つで、アプリが自分のデバイスで描いたテクスチャの共有ハンドル（D3D11 の共有ハンドルと NT ハンドル）と、CPU の画素バッファである。画素バッファは、ヘッドレスのテスト（§12.3）でも使う。
- **フレームの受け渡し:** 最新の 1 枚だけを出す。アプリの描画が遅くても、UI のフレームは待たない。
- **リサイズ:** 新しい大きさのフレームが来るまで、古いフレームを矩形に拡縮して出す。同期リサイズ（§2.11.1）の中で、アプリを待たない。
- **入力:** サーフェスは普通のノードとしてヒット領域に載る。イベントは UI スレッドで、サーフェスの中の座標で渡す。描画のスレッドへの転送は、アプリが書く。上に重ねた UI が先に当たる。
- **フレームの駆動:** アプリのスレッドが自分の間隔で描き、「新しいフレームがある」と知らせると、UI スレッドがフレームを 1 つ頼む。この知らせは、どのスレッドからでも呼べ、UI スレッドを起こすだけである。ほかの公開 API は UI スレッドの外から呼ぶと `InvalidOperationException` を投げるので（§2.12）、その例外になる。公開の形では、フレームごとに絵を渡す「更新」がこの知らせを兼ねる。「更新」もどのスレッドからでも呼べる（Grill の 13 巡目でオーナーが決定、Issue #931）。テクスチャの「取り込み」と、取り込んだ物の解放も、同じ例外である（下の「公開の形」）。何も来なければ、UI スレッドは起きない（§11.3「変化の無いウィンドウ」）。
- **形式とアルファ:** 8 ビットの RGBA と BGRA、プリマルチプライド、sRGB。画像（§5.0.4）と同じ扱いにする。
- **描く形:** サーフェスは 1 枚の矩形として描く。切り抜き・変形・不透明度・重ね描きは、画像と同じに効く。
- **子ウィンドウを埋める形:** この契約に入れない。行 D12（WebView などのネイティブ部品）で決めた（§5.0.6）。
- **描画の API（カメラ、シーン）:** 入れない。比べた 3 つのどれも持たない。アプリは自分のエンジンで描く。

**契約（Grill の 2 回目の案。この節を入れる PR のマージで、オーナーの決定とする）:**

- **XylemUI のデバイスは貸さない。** 代わりに、レンダラのアダプタの識別子（LUID）を公開する。アプリは、同じアダプタの上に自分のデバイスを作る。Flutter の公開 API と同じ形である。デバイスを貸すと、D3D11 のデバイスという GPU の型がレンダラの外の公開 API に出て（§5.0「DisplayListの原則」は、描画の命令が GPU 概念を持たないと定める。同じ線をアプリとの境界にも引く）、デバイスを作り直すたび（行 R1）にアプリの資源もすべて無効になる。共有ハンドルの経路の費用は行 XS1 の spike で測り、§11.3 の予算に収まらなければ、この点を諮り直す。
- **同期:** 同期も、ハンドルと同じく種別つきにする。v1.0 の Windows の実装が受ける種別は、キー付きミューテックスだけである（`D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX`）。同期なしの共有テクスチャは受けない。D3D12 と Vulkan で描くアプリは、キー付きミューテックスを持てない（D3D12 の資源は NT ハンドルで D3D11 と共有できるが、同期は共有のフェンスである。Vulkan は外部メモリとセマフォ）。共有のフェンスの種別は、公開 API を壊さずに後の行で足せる形にしておく。Avalonia も、同期の種類を列挙で持つ（上の 71〜88 行目の `KeyedMutex`・`Semaphores`・`TimelineSemaphores`）。それまで、D3D12 と Vulkan のアプリは、D3D11 のテクスチャへ写すか、CPU の画素バッファで渡す（PR #804 のレビュー）。Windows 8 以降は NT ハンドルとの組み合わせが推奨で、作ったデバイスも開いたデバイスも、描画の命令の前に `AcquireSync` を、後に `ReleaseSync` を呼ぶ（Microsoft Learn の `D3D11_RESOURCE_MISC_FLAG`）。共有できるのは、ミップマップの無い 2D のテクスチャだけである（同）。
- **写し取るか、直に読むか（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1792#issuecomment-8013755154)）:** 写し取る。写すのは UI のフレームの中ではなく、XylemUI の裏のスレッドで、UI には写し終えた絵だけを渡す。アプリの描画が遅くても、UI のフレームは待たない。詳しくは、下の「公開の形」の「UI のフレームを守る写し」に書く。
- **デバイス消失:** 「取り込んだテクスチャが無効になった」という通知（`Lost`、下の「公開の形」）を持つ。通知は UI スレッドで届き、アプリはハンドルを出し直す。それまでサーフェスは何も描かない。行 XS1 では、通知の型と、出し直しで元に戻ることをテストで確かめる。実際の消失の経路は、`D3D11SharedDevice` が呼ぶ（下の「GPU の喪失のつなぎ」）。
- **UI のフレームに合わせて描く口:** 「次のフレームの始めに UI スレッドで呼ぶ」という登録の口を、公開で足す。登録がある間だけ、フレームの時計が回る。アニメーションの時計（§2.14）の上に置く。サーフェスに限らず、アプリが自分でアニメーションを進める用途にも使う。型は `FrameCallback` である（下の「公開の形」）。

**公開の形（行 XS1、[オーナーの決定 6 件](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7992584463)、Issue #1754）:**

- **名前:** 絵を渡す持ち主の型は `ExternalSurface`、出す要素は `ExternalSurfaceView` である。CPU の画素も渡せるので、GPU の言葉に限らない。アプリの描画エンジンが持つ `Texture` という型とも、名前がぶつからない。
- **使い終わりの知らせ:** 「更新」が番号を返し、アプリは「どこまで使い終えたか」の番号（`CompletedUpdate`）を読む。番号 N まで進んだら、N までの「更新」で渡した絵を、XylemUI はもう使わない。アプリがテクスチャを捨てる時に使う。次の絵を描いてよいかは、鍵（キー付きミューテックス）で分かる。番号は、どのスレッドからでも読め、割り当ては 0 である。アプリの関数を呼ばないので、アプリのコードの時間は XylemUI の仕事に入らない。
- **取り込み:** テクスチャの取り込み（下のコードの `Import`）は、どのスレッドからでも呼べる（§2.12 の決まりの例外）。窓の大きさが変わると、アプリは自分の描くスレッドで新しいテクスチャを作る。その場で取り込めば、忙しい UI スレッドの順番を待たずに次の絵を出せる。Flutter の登録も、どのスレッドからでも呼べる（`engine/src/flutter/shell/platform/common/public/flutter_texture_registrar.h` 159〜163 行目）。
- **取り込んだ物の解放（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8000148799)）:** `ExternalImage` は `IDisposable` で、アプリが要らなくなったら `Dispose` を呼ぶ。どのスレッドからでも呼べる。大きさが変わるたびに、アプリは新しいテクスチャを取り込み、前の物を放す。すでに渡した「更新」が残っていれば、XylemUI は使い終えてから中の資源を放すので、アプリは待たずに呼べる。放した物を「更新」に渡すと `ObjectDisposedException` になる（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1792#issuecomment-8013756036)）。閉じた後や喪失の直後と違い、正しく書いたアプリでは起きない書き方の間違いなので、作者がすぐ気づけるようにする。Avalonia 12.1.4 も、放した物での更新を例外（`PlatformGraphicsContextLostException`）で終わらせる（`Server/ServerCompositionDrawingSurface.cs` 31〜32 行目、`CompositionInterop.cs` 126 行目）。Avalonia 12.1.4 の取り込んだ物も `IAsyncDisposable` で、描画スレッドの仕事として放す（`CompositionExternalMemory.cs` 95 行目、`CompositionInterop.cs` 92〜96 行目）。放し忘れても、サーフェスを閉じると、残っている物もすべて放す（同じ決定）。GPU が失われた時も、残っている物の中の資源をすべて放す（内部の選択）。
- **閉じた後の取り込み（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8022708864)）:** `ExternalSurface` を `Dispose` した後の `Import` は、例外にせず、使えない `ExternalImage`（`IsLost` は true）を返す。閉じた後の「更新」を捨てる決定（下の「持ち主を閉じた後」）と同じ理由で、描くスレッドが閉じた事をまだ知らないことがあるためである。
- **ハンドルの持ち主（内部の選択）:** `Import` は、呼ばれたスレッドでハンドルを開き終えてから戻る。そのため、アプリは戻った後にすぐ、自分のハンドルを閉じてよい。XylemUI は、渡されたハンドルを閉じない。
- **GPU の喪失:** デバイスの作り直しが済んだ後に、UI スレッドで `Lost` の関数を 1 回呼ぶ。アプリはその場でテクスチャを作り直して取り込める。`ExternalSurface` が 2 つ以上ある時は、全部の `AdapterLuid` を新しい値に替えてから、`Lost` を順に呼ぶ（内部の選択）。1 つのデバイスで何枚もの絵を描くアプリは、最初の `Lost` でデバイスを作り直し、残りの `Lost` ではそのデバイスを使える。引数は無い。`AdapterLuid` は、呼ぶ前に新しい値に替わっているので、作り直す時も、最初に作る時と同じ所を読む（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998165609)。Avalonia 12.1.4 の `OnOpenGlLost()` も引数を持たない、`src/Avalonia.OpenGL/Controls/OpenGlControlBase.cs` 294 行目）。失われてから取り込み直すまでに来た「更新」は、例外にせず捨てる。喪失はアプリの間違いではなく、例外にすると、受け忘れたアプリが描くスレッドで落ちるためである。
- **GPU の喪失のつなぎ（内部の選択。行 R1 の #1659 の後に、PR #1881 で入れた）:**
  - レンダラのデバイスを失った時は、全部のレンダラがデバイスを放した後に `ExternalSurface.LoseAll` を、作り直して窓に知らせた後に `ExternalSurface.Restore` を、窓の数によらず 1 回ずつ呼ぶ。WARP からハードウェアへ戻る時も同じである
  - 写しのデバイス（`SurfaceRelay`）だけを失った時は、窓はそのまま動かし、サーフェスだけを失わせて、0.35 秒後に新しい写しのデバイスで戻す。レンダラのデバイスも失われていれば、上の道に入る。10 秒以内に続いて 5 回を超えたら、例外を `ErrorReporting` に知らせ、レンダラのデバイスを次に作り直すまで、サーフェスは何も描かない。アプリは終わらせない
  - 失われている間に作った `ExternalSurface` は、`AdapterLuid` が 0 で、作り直した後に、ほかと同じく `Lost` を受ける
- **喪失の間の取り込み（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8000150515)）:** 失われてから、作り直した後の最初の取り込みが成功するまで、`Import` は、開けなくても例外を投げない。使えない `ExternalImage` を返し、その `IsLost` は true になる。その物の「更新」は捨て、使い終えた番号には数える。アプリは `Lost` を受けて取り込み直す。
  - この間、アプリの描くスレッドは、喪失をまだ知らずに、前のアダプターの上のテクスチャを取り込むことがある。開く呼び出しの失敗からは、喪失と行き違ったのか、アプリがアダプターを間違えたのかを見分けられない。そこで、期間で分ける。喪失の無い時と、作り直した後に 1 度成功してからは、開けない物を理由付きの例外にする（下の「違うアダプター」）。
  - `AdapterLuid` は、作り直しが済んだ時に、`Lost` を呼ぶ前に替わる。失われている間は、前の値のままである。
  - 喪失の前に取り込んだ物も、`IsLost` は true になる。作り直しの後、`Lost` が呼ばれる前に取り込めた物は、そのまま使える。
  - 取り込みに失敗し続けると、サーフェスは何も描かない。理由を見つけられるように、失敗を Trace に書く（内部の選択）。
  - Avalonia 12.1.4 は、取り込んだ物を返した後、`ImportCompleted` を `PlatformGraphicsContextLostException` で終わらせ（`CompositionInterop.cs` 118 行目）、`IsLost` も持つ（`CompositionExternalMemory.cs` 107 行目）。WinUI の `SurfaceImageSource` は、失われた後の `BeginDraw` に `E_SURFACE_CONTENTS_LOST` を返す（microsoft-ui-xaml の `winui3/release/2.7.2` の `src/dxaml/xcp/core/core/elements/SurfaceImageSource.cpp` 447〜452 行目）。
- **「新しいフレーム」の知らせ（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8000152528)）:** 別の関数は持たない。`Update` と `UpdatePixels` が、最新の 1 枚を置き、UI のフレームを 1 つ頼むところまで行う。取り込んだ絵を渡さずに知らせだけを送る使い方が、この形には無いためである。続けて呼んでも、UI のフレームは 1 つにまとまる。フレームを頼むのは、絵の写し（下の「UI のフレームを守る写し」）が終わった時である（内部の選択）。「更新」が呼ばれた時だけに頼むと、そのフレームに写しが間に合わず、最後の絵が画面に出ないまま残ることがある。Avalonia も、更新の中で変化を知らせる（`Server/ServerCompositionDrawingSurface.cs` 59 行目）。Flutter は、知らせだけの関数 `FlutterDesktopTextureRegistrarMarkExternalTextureFrameAvailable` を持つ（`flutter_texture_registrar.h` 175〜181 行目）。Flutter では、描く時にエンジンがアプリから絵を取りに行くためである。1 枚のテクスチャを使い回すアプリにも、知らせだけの関数は足さない（下の「テクスチャの枚数」）。
- **渡す関数の名前:** テクスチャを渡す「更新」は `Update`、CPU の画素を渡す方は `UpdatePixels` である（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998167835)）。DirectX の `Present` は描いた絵を画面に出す命令だが、ここでは最新の 1 枚だけを出し、途中の絵は飛ばす。
- **描くスレッドが読む値:** UI スレッドのシグナル `IsShown`・`Size` とは別に、どのスレッドからでも読める `IsShownNow`・`SizeNow` を持つ（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998169389)）。
- **フレームに合わせて呼ぶ口:** 1 つの型 `FrameCallback` が、登録の間ずっと呼ぶ形（`Start`・`Stop`）と、次の 1 回だけ呼ぶ形（`RequestNext`）の両方を持つ。関数は作る時に 1 回だけ渡す（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8022709731)）ので、フレームごとの割り当ては 0 である。Flutter の `Ticker` も作る時に渡し（`packages/flutter/lib/src/scheduler/ticker.dart` 84 行目）、Avalonia 12.1.4 の `RequestAnimationFrame` は呼ぶたびに渡す（`TopLevel.cs` 617 行目）。引数はフレームの時刻で、隠した窓では呼ばない（Issue #931 の決定）。
- **動きを減らす設定:** `FrameCallback` は、この設定がオンでも止めない。呼ばれた関数が飾りの動きを描くのか、地図の操作や動画を描くのかを、XylemUI は知らないためである。代わりに、設定をアプリが読める `SystemMotion.IsReduced` を足し（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998163725)）、飾りの動きはアプリが止める（§2.14「動きを減らす設定」）。Flutter の `Ticker` も、この設定を見ない（`packages/flutter/lib/src/scheduler/ticker.dart`）。

次のコードの名前は、オーナーが決めた（[2026-12-23 の決定 6 件](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7992584463) と、下の名前の答え）。`Import`・`ExternalImage`・`ExternalImageHandle`（`FromNtHandle`・`FromSharedHandle`）・`ExternalImageFormat`・`ExternalSurfaceOptions`・`Scale` と、使い終えた最後の番号の `CompletedUpdate` は、[2026-12-25 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8065702381)。番号は「更新」が返す番号で、窓のフレームの番号ではないので、`CompletedFrame` とは呼ばない。

```csharp
public sealed class ExternalSurface : IDisposable
{
    public ExternalSurface();                                    // UI スレッド
    public long AdapterLuid { get; }                             // XylemUI が描くアダプター。どのスレッドからでも
    public IReadOnlySignal<bool> IsShown { get; }                // 窓が見えているか。UI スレッド
    public bool IsShownNow { get; }                              // 同じ値。どのスレッドからでも
    public IReadOnlySignal<ExternalSurfaceSize> Size { get; }    // 出す大きさ（物理画素）と画面の倍率。UI スレッド
    public ExternalSurfaceSize SizeNow { get; }                  // 同じ値。どのスレッドからでも
    public ExternalImage Import(ExternalImageHandle handle, int width, int height, ExternalImageFormat format);   // どのスレッドからでも
    public long Update(ExternalImage image, ulong acquireKey, ulong releaseKey);   // 「更新」。どのスレッドからでも。番号を返す
    public long UpdatePixels(ReadOnlySpan<byte> pixels, int width, int height, int rowBytes, ExternalImageFormat format);   // CPU の画素の「更新」
    public long CompletedUpdate { get; }                         // 使い終えた最後の番号。どのスレッドからでも
    public event Action? Lost;                                   // UI スレッド
}

public readonly record struct ExternalSurfaceSize(int Width, int Height, float Scale);   // 物理画素の幅と高さ、画面の倍率（125 % なら 1.25）

public sealed class ExternalImage : IDisposable                  // どのスレッドからでも
{
    public bool IsLost { get; }                                  // GPU の喪失で使えなくなったか
    public void Dispose();
}

public readonly struct ExternalImageHandle                       // 種別つき。後の行で macOS と Linux の種類を足す
{
    public static ExternalImageHandle FromNtHandle(nint handle);
    public static ExternalImageHandle FromSharedHandle(nint handle);
}

public sealed class ExternalSurfaceOptions
{
    public ImageFit Fit { get; init; }                           // 既定は ImageFit.Fill
    public string? Label { get; init; }                          // 読み上げの名前。無ければ飾り
    public bool Interactive { get; init; }                       // 「操作できる」の指定。役 Pane でフォーカスを取る
}

// 要素: ExternalSurfaceView(ExternalSurface surface, ExternalSurfaceOptions? options = null)

public sealed class FrameCallback : IDisposable                  // UI スレッド
{
    public FrameCallback(Action<TimeSpan> onFrame);
    public void Start();
    public void Stop();
    public void RequestNext();
}
```

- **スレッドの安全（内部の選択。オーナーに聞いた決定ではない）:** `Import` は、呼ばれたスレッドでハンドルを開く。「更新」は、すべての `ExternalSurface` が共有する 1 つのロック（`ExternalSurface.Gate`）の中で、受け取った物を置くだけにする。1 つにするのは、何枚もの図の写しを、同じ時に一緒に渡すためである。ロックを持つのは代入だけの間で、開く・描く・写す仕事の間は持たない。XylemUI の側は、同じロックで最新の 1 枚を受け取る。取り込みは、開いた後に同じロックでデバイスが替わっていないかを確かめ、替わっていたら使えない物（`IsLost`）を返す。どちらも、UI の木とシグナルには触らない。番号と、見えているかは、`Volatile` で読む。大きさは、同じロックの中で読む。幅・高さ・倍率の 3 つの値が、食い違わずに読めるためである。大きさが変わるたびに 1 つの物を作って入れ替える形は採らない。窓の辺を引きずって大きさを変える間、毎フレーム 32 バイトを割り当てるためである。D3D11 のデバイスは、今のレンダラが作る形（`D3D11_CREATE_DEVICE_SINGLETHREADED` を付けない）なら、資源を開く呼び出しをどのスレッドからでも受ける。即時コンテキストはそうでないので、描くスレッドからは触らない。
- **UI のフレームを守る写し（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1792#issuecomment-8013755154)）:** 「更新」で受け取った絵を、XylemUI が裏のスレッドで自分のテクスチャに写し、GPU の写しが終わった物だけを UI のフレームに渡す。アプリは、描いて「更新」を呼ぶだけでよい。GPU の描画の終わりを待ってから呼ぶ必要は無い。
  - **理由:** キー付きミューテックスの `AcquireSync` が待つのは、相手が `ReleaseSync` を呼ぶまでである（Microsoft Learn の `IDXGIKeyedMutex::AcquireSync`）。相手の GPU の描画が終わるまで待つ、とは書かれていない。そのため、鍵を取れたことだけでは、UI のフレームが待たない根拠にならない。
  - **計測（`docs/benchmarks/xs1-external-surface.md`）:** アプリが 1 枚に GPU を約 6 ms 使い、休まず描く場面で、UI のフレームが終わるまでの中央値は、この形が 1.4〜4.6 ms、UI のフレームの始めに写す形が 2.1〜6.2 ms（アプリが GPU の終わりを待つ時）と 20〜21 ms（待ち忘れた時）、直に読む形が 402〜425 ms だった。毎秒 57 枚の時は、どの写し方も 0.5〜1.4 ms である。ここまでは spike の値で、実装の値は、休まず描く時が 1.4〜4.1 ms、毎秒 57 枚の時が 0.3〜0.4 ms である。
  - **守れる範囲:** 裏の写しで無くなるのは、UI スレッドの待ちと、アプリの列にたまった描画の後ろに並ぶことである。GPU そのものは、アプリと分け合う。アプリの描画が GPU で動いている間に UI のフレームが来ると、その分だけ遅れる。1280 × 720 で、アプリが 1 枚に約 6 ms 使い毎秒 57 枚描く時、UI のフレームの 95 % の値は 5.5〜6.1 ms だった。spike で、絵を共有せず同じ負荷だけをかけた時も 6.0〜6.1 ms だったので、写しの費用ではない。
  - **費用、GPU のメモリー:** 1 つの `ExternalSurface` ごとに、最大で絵 3 枚分の写しを持つ。写しは要る時に作るので、1 度描いて変わらない絵なら 1 枚分で済む（内部の選択）。4K（3840 × 2160）で約 95 MiB、720p で約 11 MiB である。600 × 400 の図を 12 枚出すと、合わせて最大で約 33 MiB である（計算した値）。アプリが自分で持つテクスチャは、これに含まない。
  - **費用、遅れ:** 休まず描く重いアプリ（テクスチャ 3 枚）では、絵が画面の絵になるまでの遅れの中央値が 53〜62 ms になる（アプリが GPU の終わりを待ち、UI のフレームで写す形なら 10〜14 ms）。軽い描画でも、休まず描くと 18〜33 ms である（同じ比べ方で 16〜17 ms）。毎秒 57 枚なら 16〜17 ms で、差は無かった。この値は spike の値で、spike は、UI がまだ見ていない写しを新しい絵で上書きしない。実装は上書きして、出る絵を新しくする。同じ重い場面で測り直すと、中央値は 48〜50 ms（60 Hz で約 3 フレーム）、毎秒 57 枚なら 15〜16 ms だった。
  - **休まず描かない:** アプリは、`FrameCallback` の中か、画面の速さを超えない自分の間隔で描く。休まず描くと、GPU の列がアプリの絵で埋まり、遅れが増え、出ない絵にも GPU を使う。
  - **XylemUI がアプリを待たせる口（提案（オーナーの確認待ち）、行 XS2）:** 今は作らない。キー付きミューテックスの枚数では抑えられない。鍵は GPU の描画が終わる前に取れるためで、spike では、1 枚に減らしても遅れが 35〜39 ms 残った。抑えるなら、写しが GPU で終わった更新の番号（`CompletedUpdate`）を待つ形になる。今も、アプリは `CompletedUpdate` が、最後の `Update` の番号の 1 つ前に来てから次を描けば、列を短くできる。ただし、待つためのイベントが無いので、繰り返し読むことになる。足すなら、渡して終わっていない更新が決めた枚数（1 か 2）以下になるまで、アプリのスレッドが待てる口である。DXGI のスワップチェーンにも、待てるオブジェクトと枚数の上限の組（`GetFrameLatencyWaitableObject` と `SetMaximumFrameLatency`）がある。遅れがどれだけ縮むかは、測っていない。
  - **`FrameCallback` で描く時の遅れ:** `FrameCallback` の中で描いた絵は、写しが同じフレームに間に合わなければ、次のフレームで出る。XylemUI の部品より 1 フレーム（60 Hz で約 17 ms）遅れる見込みである。間に合った絵は同じフレームに出せるように、UI のフレームは、描く命令を送る直前に最新の写しを受け取る（内部の選択）。実装で測ると、どの絵も 1 フレーム後に出た（図 12 枚の時と、大きさが毎フレーム変わる時も同じ）。描き始めてから、その絵の出たフレームが終わるまでは、軽い絵で 18〜20 ms、GPU を 6 ms 使う絵で 23 ms である。
  - **まとめて出す（内部の選択）:** 1 つのフレームの `FrameCallback` の中で来た「更新」は、関数がすべて終わってからまとめて写し、全部の写しが終わった時に一緒に UI のフレームに渡す。何枚もの図を同時に動かすアプリで、一部の図だけが 1 フレーム先に動かないようにするためである。
  - **アプリの作者向けの文書:** 実装の PR は、`ExternalSurface` の XML ドキュメントに、上の 2 つの費用（4K で約 95 MiB、休まず描く時の遅れ、約 50 ms）と、遅れを小さくする書き方（`FrameCallback` か自分の間隔で、画面に出る枚数だけ描く）を書く。
  - **鍵を返す者（内部の選択）:** 「更新」の鍵は、いつも裏のスレッドが受け取って返す。隠した窓の間に来た「更新」も同じで、窓が見えた時に最新の絵を出せるように、写しも行う。描くのを止めるかは、アプリが `IsShownNow` で決める。
  - **裏のスレッドとデバイス（内部の選択）:** D3D11 のデバイスを、描画のデバイスと同じアダプターに 1 つ足す。UI の即時コンテキストを、裏のスレッドから触らないためである。1 つのサーフェスの鍵が取れない時も、ほかのサーフェスの写しは進める。実装の PR のテストで確かめる。
  - **CPU の画素:** `UpdatePixels` は、呼ばれた中で画素を CPU のメモリーに写し、GPU へ送るのは裏のスレッドが行う。4K の 1 枚を送る呼び出しは、CPU の中央値で 1.8〜2.1 ms かかる。UI スレッドではこれを使わない。
- **テクスチャの枚数（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1792#issuecomment-8013755616)）:** 渡し方は `Import` と `Update` の 1 通りで、1 枚でも 3 枚でも同じ関数を使う。1 枚だけを渡して後は知らせるだけの形は足さない。使い方が 2 通りになり、同じ 1 枚を使い回す限り、アプリの待ちも減らないと見ているためである（その形は測っていない）。
  - 毎秒 57 枚なら、1 枚でもアプリが `AcquireSync` で待つ時間は、95 % の値で 0.1 ms 以下だった。休まず描くと、1 枚では中央値 1.5〜13.5 ms、95 % の値 16〜18 ms（ほぼ 1 フレーム）待つ。3 枚では、中央値は 0.1 ms 以下、95 % の値は 15〜25 ms である。
  - `ExternalSurface` の XML ドキュメントに、休まず描くアプリには 3 枚を勧めると書く。
  - Flutter 3.47.8 は、知らせるだけの形である（`flutter_texture_registrar.h` 175〜181 行目）。Avalonia 12.1.4 の見本は、2 枚以上を回す。
- **出さなかった絵の扱い（導いた）:** 最新の 1 枚だけを出すので、出さずに飛ばす絵がある。その絵の鍵も、XylemUI が受け取って返す。返さないと、そのテクスチャを次に描くアプリが鍵を待ち続けるためである。飛ばした「更新」も、喪失で捨てた「更新」も、使い終えた番号に数える。
- **持ち主を閉じた後（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998033253)）:** `Dispose` の後に来た「更新」は、例外にせず捨てる。窓は UI スレッドで閉じ、絵は別のスレッドから来るので、正しく書いたアプリでも、閉じた直後に 1 枚届くことがある。Avalonia 12.1.4 も捨てる（`Server/ServerCompositionDrawingSurface.cs` 43〜55 行目）。捨てた絵の鍵は返らないので、アプリは描くのを止めてから閉じる（導いた。閉じた後の「更新」を捨てる決定から決まる）。
- **大きさ（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998032378)）:** 部品の大きさは、指定が無ければ 0 である。アプリは「出す大きさ」を読んで、その大きさで絵を作る。部品の側も絵の大きさを待つと、互いに待つ形になる。絵の合わせ方の既定は、矩形いっぱいに伸ばす `ImageFit.Fill` にする（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8022708526)）。リサイズ中に古い絵を拡縮する決定に合い、Flutter の `Texture` とも同じである。
- **1 画素の丸め（内部の選択）:** 箱の辺は最も近い画素に置く（§5.0.4 の画像と同じ）ので、倍率 125 % などでは、箱の画素の幅が、位置によって `Size` の幅と 1 画素違うことがある。その時は伸ばさず、絵を元の大きさで描く。伸ばすと、図の文字と線の全部がぼやけるためである。代わりに、右と下の端に 1 画素の隙間か、はみ出しができる。
- **画面の倍率（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8014649243)）:** 倍率は、「出す大きさ」と一緒に渡す。自分で絵を描くアプリは、図の文字と線の太さを決めるのに倍率が要る。幅・高さ・倍率を 1 つの値にするので、大きさと倍率が食い違わない。描くスレッドも `SizeNow` で一緒に読める。倍率だけが変わった時も、`Size` は変わる。Avalonia 12.1.4 の `TopLevel.RenderScaling`（`TopLevel.cs` 521 行目）と Flutter の `devicePixelRatio`（`media_query.dart` 420 行目）は、窓ごとに読む形である。名前は `Scale` である（上の名前の答え）。2 つ以上の場所に出す時は、大きさと同じ場所（一番大きい所）の倍率を返す。
- **2 つの場所（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998035079)）:** 1 つの `ExternalSurface` を、2 つ以上の `ExternalSurfaceView` に同時に出せる。別の窓でもよい。アプリが読む「出す大きさ」は、一番大きい場所の大きさである。写しと鍵のやり取りは、場所の数によらず 1 回で済む。`IsShown` は、見えている窓が 1 つでもあれば true になる（[2026-12-25 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8065702917)）。
- **違うアダプター（[2026-12-23 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-7998034011)）:** XylemUI と違うアダプターの上で作ったテクスチャは、取り込みの時に、理由を書いた例外にする（喪失の直後だけは別で、上の「喪失の間の取り込み」）。待っても出るようにならず、使うアダプターはアプリが先に読めるためである。spike では、ハードウェアのデバイスで作ったテクスチャを WARP のデバイスで開くと `E_INVALIDARG` になった。
- **アプリが鍵を持ったまま終わった時（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8022709200)）:** `AcquireSync` が `WAIT_ABANDONED` を返したら、最後の絵を出し続け、そのテクスチャの「更新」は捨てる。
- **`FrameCallback` の細部:** 今の Scope の窓のフレームに合わせ、Scope の終わりに自分で止まる（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1872#issuecomment-8019830270)）。動いている間の `Start` は、何もしない（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1872#issuecomment-8019830791)）。関数を呼ぶのは 1 フレームに 1 回なので、`Start` の間の `RequestNext` は、呼ぶ回数を増やさない。`RequestNext` は「次の 1 回」を頼むものなので、関数の中で呼ぶと、次のフレームに効く。
- **ヘッドレス:** WARP で描くテストでは、共有ハンドルも本物と同じに扱う。2 つの WARP のデバイスの間で共有とミューテックスが動くことは、spike で確かめた。描かないテストでは、ハンドルを開かず、「更新」をすぐ使い終えたことにする。描くアダプターが無いので、`AdapterLuid` は 0 を返す（[2026-12-25 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8065703562)）。アプリは 0 を見て、自分のデバイスを作らない。
- **テストの `Pump`（[2026-12-24 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1754#issuecomment-8014651253)）:** 描くテストでは、`Pump` は、それまでに届いた「更新」の写しが終わるのを待ってから、フレームを始める。`Update` の後に `Pump` すれば、その絵が必ず出る。写しは裏のスレッドで進むので、待たないと、間に合うかどうかが回によって変わり、画像を比べるテストが安定しない。本物の窓のフレームは、写しを待たない。
- **a11y（Grill の 13 巡目でオーナーが決定、Issue #931）:** 既定は役 Image で、ラベルがあれば名前に出し、無ければ飾りにする。Tab では止まらない。アプリが「操作できる」と指定した時だけ、役 Pane でフォーカスを取る。
- **窓が見えているか（同じ決定）:** UI スレッドで読めるシグナルと、描くスレッドが読めるスレッド安全な値を持つ。隠した窓と最小化した窓ではフレームが回らず（§2.11）、知らせが無いと、アプリが描き続けて GPU を使うためである（要件 9）。
- **テクスチャの置き場所（内部の選択）:** 取り込んだテクスチャは `TextureCache`（§5.0.4）に載せず、別に持つ。あの表は、元の画素を CPU に持つ画像のためのものである。サーフェスは GPU の側が元で、フレームごとに中身が変わる。

### 5.0.6 ネイティブの部品（D12 の Grill、Issue #172）

WebView のように、OS が自分で描く部品を UI の木の矩形に置く形を決める。外部サーフェス（§5.0.5）は、アプリが自分で描いた絵を渡す口で、ここで扱うのは、絵を XylemUI が受け取れない部品である。Windows の WebView2 には、頁の絵を D3D のテクスチャで渡す公開の口が無い（下の「WebView2 の 2 つの置き方」）。v1 で公開するのは WebView の部品だけで、別のパッケージ `XylemUI.WebView`（行 WV1）に置く（決定 9）。

**決定（2026-12-23 にオーナーが決定、[Issue #172 の記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7993550979)）:**

1. **置き方:** Windows では、WebView2 を visual の形（`CreateCoreWebView2CompositionController`）で作り、その絵を窓の DirectComposition の木に置く。WinUI 3 と同じ形である。子の窓（HWND）を重ねる形と、絵を写してテクスチャにする形は採らない（`docs/design-decisions.md`「ネイティブの部品の置き方（行 D12）」）。
2. **上に重なる UI:** WebView の上に描くのは、ポップアップの層（§7.3）だけにする。WebView のある窓では、窓の中に描くポップアップ（`OverlayPopupHost`）を、WebView の visual の上に置く透明の層に描く（層の作りは下の「ポップアップの層の持ち方」）。木の中で WebView より後に描く兄弟（WebView に重ねた浮いたボタンなど）は、WebView の下になる。別の窓のポップアップ（行 P10 の `WindowedPopupHost`）は、別の窓なので、もともと上に出る。
3. **DirectComposition に移す時:** 窓に WebView を初めて置いた時に、その窓だけを自動で DirectComposition の描き方に移す。アプリは何も書かない。「不透明の窓は DirectComposition に移さない」（決定（Issue #995 の問い 6）、§5.2「Mica の窓のスワップチェーン」、§6.0.2）の例外は、この 1 つだけである。WebView を置かない窓は変わらない。
4. **切り抜き・変形・不透明度:** 画像（§5.0.4）と同じに、すべて効かせる。WebView の visual に、祖先の切り抜き（角の丸みを含む。`IDCompositionRectangleClip` は角の丸みを持てる、Microsoft Learn の `nn-dcomp-idcompositionrectangleclip`）、位置・拡大・回転（`IDCompositionVisual3::SetTransform`）、不透明度（`IDCompositionVisual3::SetOpacity`）を写す。入力の座標は、同じ変形の逆で直す（下の見本の SAMP `ViewComponent.cpp` 875〜878 行目と同じ）。
5. **ショートカット:** WebView にフォーカスがある間も、アプリのショートカットを効かせる。WebView2 は、Ctrl か Alt を押した組み合わせ、文字にならないキー、Esc を `AcceleratorKeyPressed` で知らせる（REF `icorewebview2controller.md` 87〜104 行目）。知らせたキーをアプリのキーマップ（§7「ショートカットと動作」）に通し、割り当てがあれば `put_Handled(TRUE)` で頁に渡さず、アプリの動作を行う（同 107 行目は、早く `put_Handled` を呼ぶことを勧める）。割り当てが無ければ、頁が使う。頁を囲む部品の既定の行、Alt と文字の組、2 回に分けて押すキーは、§7「WebView にフォーカスがある時」のとおりにする（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8298913145)）。
6. **汎用の口:** HWND を持つほかのネイティブ部品（地図の SDK など）を置く口は、今は公開しない。置く仕組みは内部に持ち、要る時に行を足して公開する。
7. **ローダー:** 公式の静的ライブラリ `WebView2LoaderStatic.lib`（パッケージ `Microsoft.Web.WebView2` 1.0.3912.50 の `build/native/x64` にある名前。EDGE の文書は `WebView2Loader.lib` と書く）を、`XylemUI.WebView` に静的にリンクする。配る物は exe 1 つのままである（EDGE `how-to/static.md` 11〜38 行目、`concepts/distribution.md` 341〜350 行目）。NativeAOT の発行では、AccessKit（`XylemUI.Platform.Windows.targets`）と画像の復号（`XylemUI.Imaging.targets`）と同じく、`DirectPInvoke` と `NativeLibrary` でこの静的ライブラリを exe に入れ、ローダーの関数を直に呼ぶ。JIT で走らせる時（`dotnet run`、デバッグ）は、パッケージの `WebView2Loader.dll` を exe の横に置いて使い、発行物からは外す。どちらもパッケージの targets が決め、アプリは何も書かない。ランタイムを探す処理を自分で書く形は、上の公式の静的ライブラリがあるので採らない（`docs/design-decisions.md`「ネイティブの部品の置き方（行 D12）」の「ローダーを C# で書き直す」）。
8. **a11y:** 頁の中身を、読み上げソフトに WebView のノードの下で伝えるため、AccessKit に変更を出す（下の「AccessKit と UIA」）。XylemUI の中で AccessKit の根を包む形は採らない。上流は外の人のプルリクエストを受けないので、行 AX2 と同じく、オーナーが書く issue とコメントで出し、今はフォークしない（§4.4.1「行 AX2 まで待つもの」、決定（Issue #912））。
   - **前提の訂正（2026-12-25、行 NV0 の測り。[Issue #1808 の結果](https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8068898195)）:** 1 の置き方を選んだ時は、provider を WebView のノードの下に置けば、頁の中身が窓の UIA の木に入る、という前提だった。測ると、そうならなかった。WinUI 3 の `WebView2` は、`GetOverrideProviderForHwnd` から WebView の provider を返す作り（下の表）だが、その窓の木の `Microsoft.UI.Xaml.Controls.WebView2` の要素は子を持たず、頁の中身はブラウザーのプロセスの最上位の `Chrome_WidgetWin_1` の下に、窓と別の最上位の要素として出た。XylemUI の試作も同じ形で出た。NVDA は、この形でも頁のボタンと入力欄を読んだ（[同 8065585970](https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8065585970)）。この 8 の変更で頁がノードの下に入るかは、WinUI 3 でも成り立っていないので、確かめられていない。

**決定（2026-12-25 にオーナーが決定、[Issue #1808 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8068834557)）:**

12. **前提が成り立たなかった後の置き方:** 1 の visual の形のままにする。WinUI 3 と同じ形で、同じ限界である。ナレーターは、この形の頁を読む（2026-12-26 にオーナーが手で確かめた、[PR #1925 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1925#issuecomment-8069781616)）。頁のボタンと入力欄は、Tab で順に読まれ、ナレーターの枠も正しい場所に出た。NVDA も読む。そのため、この決定はそのまま保つ。頁の最後の欄で Tab を押すと、頁の外へ出る知らせが来る（下の「フォーカスとキー」）。同じ確かめで、次の 2 つが分かった。どちらも、XylemUI の WebView の部品を作る時に守る。
    - **窓へ戻った時のフォーカス:** 題の帯をクリックして窓を前に出すと、その後の Tab で何も動かず、ナレーターも何も読まなかった。窓を始めた時は読まれた。試しの道具は、始めた時に 1 度だけ `ICoreWebView2Controller::MoveFocus(PROGRAMMATIC)` を呼び、窓の手続きは `WM_SETFOCUS` と `WM_ACTIVATE` を扱わない（`benchmarks/NativeViews/Window.cs` の `WndProc`）。visual の形の頁は自分の窓を持たないので、窓がフォーカスを受けても、頁へは届かない。XylemUI は、窓が `WM_SETFOCUS` を受けた時、フォーカスのあるノードが WebView なら、`MoveFocus(PROGRAMMATIC)` で頁へ渡す。
    - **閉じる順:** 窓を × で閉じると、試しの道具は `put_RootVisualTarget failed: 0x8007139F`（`ERROR_INVALID_STATE`）で終わった。道具は、窓を壊した後に、`put_RootVisualTarget(null)` から後始末を始める（`benchmarks/NativeViews/WebViewHost.cs` の `Dispose`）。親の窓が壊れた時に WebView2 の controller が先に閉じた、と見ている（まだ確かめていない。次の窓の時間に、閉じる時の controller の状態を書き出す）。XylemUI は、`WM_CLOSE` か `WM_DESTROY` の前に、controller の `Close` を呼び、その後に visual を外す。

**決定（2026-12-23 にオーナーが決定。9 は [Issue #172 のパッケージの記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7996765487)、10 は [Issue #172 の入力から画面までの記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7996808806)）:**

9. **パッケージ:** WebView の部品は、Primitives でなく別のパッケージ `XylemUI.WebView` に置く。WebView を使わないアプリの exe は変わらない（§11.3 の配布物の大きさの目標）。
10. **入力から画面まで:** WebView を置いた窓は、Mica の窓と同じく §11.3 の入力から画面までの目標の対象から外す。DirectComposition で描く不透明の窓は、行 TB1 で中央値 25.8・25.9 ms、p95 33.1・33.6 ms だった（§6.0.2「遅れ」の表）。目標は中央値 20.0 ms 以下、p95 33.3 ms 以下である。

**オーナーに改めて伺うこと（同じ記録の「改めて伺う条件」）:**

- 窓を DirectComposition に移す時に、画面がちらつく時。行 NV0 で読めた絵には、ちらつきは無かった。
- 不透明度か角の丸みの切り抜きが、WebView2 の visual に効かない時。行 NV0 で、どちらも効くことを確かめた。
- ローダーを取り込む時。ファイル名、取り込み元、大きさを示してから取る（行 WV1）。
- AccessKit に変更を出す時。上流の issue に書く変更の文を示してから出す（行 NV2）。

**読んだ版:**

| 略号 | 版 |
| --- | --- |
| REF | MicrosoftDocs/webview2-win32-reference@afdbff41（安定版 SDK 1.0.4402.50 の頁 `1-0-4402-50/`。IDL から作られた頁。版を固定できる公開のヘッダーの写しは見つからなかった） |
| EDGE | MicrosoftDocs/edge-developer@e5ec98f0（`microsoft-edge/webview2/`） |
| SAMP | MicrosoftEdge/WebView2Samples@e0f1def5 |
| MUX | microsoft/microsoft-ui-xaml@316f5db7（`controls/dev/WebView2/`） |
| AV | AvaloniaUI/Avalonia 12.1.4、AvaloniaUI/Avalonia.Controls.WebView 12.1.2（MIT）、AvaloniaUI/avalonia-docs@bcad93e |
| FL | flutter/flutter 3.47.8、flutter/packages@b500bdf、jnschulze/flutter-webview-windows@ed81bbe |
| GPC | longbridge/gpui-component v1.1.0（`crates/webview`）、tauri-apps/wry wry-v0.58.2 |
| AK | AccessKit/accesskit accesskit_windows-v0.35.1（`adapters/windows/src/`） |

**WebView2 の 2 つの置き方:**

- **窓の形:** `CreateCoreWebView2Controller(hwnd)`。WebView2 は親の HWND の下に自分の窓を持って描くので、その絵はいつも親の絵の上に乗る。
- **visual の形:** `ICoreWebView2Environment3::CreateCoreWebView2CompositionController(ParentWindow, …)`。`ParentWindow` は、WebView に向けたマウスとペンの入力をアプリが受ける HWND で、アプリが `SendMouseInput`・`SendPointerInput` で渡す。`HWND_MESSAGE` は a11y が壊れるので使えない（REF `icorewebview2environment3.md` 43〜51 行目）。絵は `RootVisualTarget` に渡した `IDCompositionVisual` か `Windows::UI::Composition::ContainerVisual` につながり、アプリは自分の装置で `Commit` する（REF `icorewebview2compositioncontroller.md` 118〜124 行目）。WinAppSDK の visual は受けない（EDGE `concepts/windowed-vs-visual-hosting.md` 171 行目）。
- **テクスチャで受ける口は無い:** どちらの形でも、頁の絵は DWM が重ね、アプリに D3D のテクスチャとして渡らない。`CapturePreview` は PNG か JPEG を非同期に書くだけである（REF `icorewebview2.md` 1425〜1431 行目）。`ICoreWebView2ExperimentalTextureStream` はプレリリースだけで（REF `1-0-4438-prerelease/icorewebview2experimentaltexturestream.md` 70〜76 行目）、動画の MediaStream を受け渡す口である。

**比べた 5 つ:**

| | WebView2 の文書と見本 | WinUI 3 | Avalonia 12.1.4 | Flutter 3.47.8 | GPUI |
| --- | --- | --- | --- | --- | --- |
| 置き方 | 2 つ（上） | いつも visual（MUX `WebView2.cpp` 917〜931 行目） | 既定は子の窓（`Avalonia.Controls.WebView.Core/Win/WebView2/WebView2HwndAdapter.cs` 54・58 行目）。`ExperimentalOffscreen` を付けた時だけ visual を写す（`WebViewAdapter.cs` 222〜246 行目。68〜71 行目に「既定では使わない」） | 本体はネイティブの部品を置けない（`engine/src/flutter/shell/platform/windows/compositor.h` 21 行目、`platform_view_plugin.cc` 15〜25 行目）。公式の `webview_flutter` は Windows に無い（flutter/packages `packages/webview_flutter/webview_flutter/README.md` 12〜14 行目）。外部の `webview_windows` は、`HWND_MESSAGE` の窓で visual の形を作り（`windows/webview_windows_plugin.cc` 197〜198 行目、`windows/webview_host.cc` 89 行目）、Windows.Graphics.Capture で写す（`windows/texture_bridge.cc` 20 行目） | zed には WebView が無い。gpui-component は wry の子の窓（`crates/webview/src/lib.rs` 226〜227 行目）。wry は窓の形だけ（`src/webview2/mod.rs` 464・466 行目） |
| 上に描けるか | visual の形なら描ける | 要素の子の visual に置く（`WebView2.cpp` 1886〜1901 行目）ので、後に描く XAML が上に重なる作り（上に出ると書いた文は見つけていない） | 描けない（avalonia-docs `docs/app-development/native-interop.md` 99〜107 行目） | 外部パッケージはテクスチャなので描ける | 描けない（`crates/webview/README.md` 14 行目、`website/docs/webview.md` 155 行目） |
| 切り抜き・変形 | 見本は `SetClip` と回転を使う（SAMP `SampleApps/WebView2APISample/ViewComponent.cpp` 595〜597・650〜690 行目） | 拡大の打ち消しだけ（`WebView2.cpp` 2158〜2181 行目） | 軸にそろった箱に直すだけで、祖先の切り抜きは効かない（`src/Avalonia.Controls/NativeControlHost.cs` 146〜169 行目） | 効く | `SetWindowRgn` で矩形に切る（`crates/webview/src/windows.rs` 43〜66 行目。`webview.md` 156 行目は Windows では切れないと書き、コードと食い違う） |
| Tab と a11y | 下の「受け持つこと」 | `MoveFocusRequested` で XAML の次へ移す（`WebView2.cpp` 632〜694 行目）。`GetOverrideProviderForHwnd` から WebView の provider を返す（`WebView2.cpp` 1475〜1492 行目、`WebView2AutomationPeer.cpp` 35〜65 行目） | 出る時は WPF の時だけ（`Avalonia.Controls.WebView/NativeWebView.cs` 619〜635 行目）。子の HWND の木を部品の節の下につなぐ（`src/Windows/Avalonia.Win32.Automation/InteropAutomationNode.cs` 26・31〜36 行目） | 外部パッケージに Tab と a11y は無い | Tab で出る口も a11y も無い |

**WebView2 の visual の形で、XylemUI が受け持つこと（REF の各頁）:**

- **マウス:** `SendMouseInput` に WebView の中の座標で渡す。押した時に捕まえ、外に出た時に `LEAVE` を送る（`icorewebview2compositioncontroller.md` 197〜206・57〜65 行目）。タッチとペンは `SendPointerInput`。WinUI は物理画素に直して渡す（MUX `WebView2.cpp` 1201〜1275 行目）。
- **カーソル:** `CursorChanged` を受け、XylemUI のカーソル（§7）に写す（WinUI は `WebView2.cpp` 740〜797 行目）。
- **フォーカス:** Tab で入る時は `MoveFocus(NEXT / PREVIOUS)`（`icorewebview2controller.md` 412〜421 行目）。Tab で出る時は `MoveFocusRequested` を受け、フォーカスの順（§7）の次か前へ移し、`Handled` にする（同 165〜174 行目、WinUI の形）。
- **キーと日本語入力:** キーを渡す口は無い。キーは WebView2 自身の入力の窓に入る（MUX の `WebView2-Accessibility.md` が「the WebView's input hwnd」と書く）。日本語入力もその窓で動く（行 NV0 で確かめた。下の「行 NV0 の値」）。
- **大きさと拡大率:** `ShouldDetectMonitorScaleChanges` を false にし、窓の拡大率を `RasterizationScale` に渡す（`icorewebview2controller3.md` 105〜112・173〜180 行目。WinUI は `WebView2.cpp` 931 行目）。WinUI は、画面の拡大率が 2 度掛からないように、その分だけを打ち消す（EDGE `windowed-vs-visual-hosting.md` 122〜124 行目、`WebView2.cpp` 2158〜2181 行目）。XylemUI の visual の木は物理画素なので、打ち消す物は無い。アプリの変形は、決定 4 のとおり効かせる。
- **窓の動きと隠れ:** 窓が動いたら `NotifyParentWindowPositionChanged` を呼ぶ（a11y と一部のダイアログに要る、`icorewebview2controller.md` 495〜504 行目）。最小化と隠した時は `IsVisible` を false にする（同 375〜384 行目）。
- **a11y:** `ICoreWebView2CompositionController2::AutomationProvider`（`icorewebview2compositioncontroller2.md` 41〜48 行目）と `ICoreWebView2Environment4::GetAutomationProviderForWindow`。後者の説明は、ホストが `IRawElementProviderHwndOverride` を実装し、`GetOverrideProviderForHwnd` の中で HWND を渡すことを求める（`icorewebview2environment4.md` 41〜50 行目）。
- **背景:** `DefaultBackgroundColor` の不透明度は 0 か 255 だけ（`icorewebview2controller2.md` 43〜60 行目）。

**AccessKit と UIA:** AK の `node.rs` の `GetEmbeddedFragmentRoots` はいつも null を返し（1125〜1127 行目）、`#[implement]` の一覧（790 行目から）に `IRawElementProviderHwndOverride` は無い。`HostRawElementProvider` は根だけが `UiaHostProviderFromHwnd(窓)` を返す（1061〜1069 行目）。根の provider は外に出ない（`adapter.rs` 618〜626 行目の private の型が `UiaReturnRawElementProvider` を呼ぶ）。Microsoft Learn の「Server-Side UI Automation Provider Implementation」は、窓の既定の provider が子の窓を親の窓の子として扱い、特定の節の下に置くには、その節の `HostRawElementProvider` と、fragment の根の `GetOverrideProviderForHwnd` が要ると書く。今の AccessKit のままでは、頁の中身は WebView のノードの下でなく、窓の直下に AccessKit の木と並んで出る見込みだった。行 NV0 で測ると、頁の中身は窓の木に入らず、ブラウザーのプロセスの最上位の要素として、窓の外に出た。WinUI 3 も同じだった（上の決定 8 の「前提の訂正」）。

**決定（2026-12-23 にオーナーが決定、[Issue #172 の COM の呼び方の記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7999008541)）:**

11. **COM の呼び方:** WebView2 の COM は、使うメソッドだけを自分たちで宣言して呼ぶ。呼ぶ側は、TerraFX の D3D11 と同じく、vtable の位置から関数ポインター（`delegate* unmanaged`）を取って呼ぶ。WebView2 が呼び返す handler（`ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler` など）は、`XylemUI.Platform.Windows` の `TextAnalysisSource` と同じく、最初の欄が `[UnmanagedCallersOnly]` の関数の vtable を指すネイティブの構造体にする（`.cursor/rules/interop.mdc` 23 行目）。source-generated COM（`[GeneratedComInterface]`、`[GeneratedComClass]`）と、NuGet の .NET の包み（`Microsoft.Web.WebView2.Core`）は使わない（`docs/design-decisions.md`「ネイティブの部品の置き方（行 D12）」）。行 NV0 の確かめ（2026-12-23）で、包みを使う小さな exe は NativeAOT で発行できたが、ILC が包みの中に IL2104（トリムの警告）、IL3000（`CoreWebView2Environment.GetAssemblyLocationDirectory` が `Assembly.Location` を読む）、IL3002 を 2 件（`GetAssemblyCodeBaseDirectory` が `Assembly.CodeBase` を読む）出した。走らせると、環境を作る最初の呼び出しが `System.NotSupportedException`（「COM Interop requires ComWrapper instance registered for marshalling.」）を投げ、1.6 秒で終わった。包みは昔の COM の呼び方（`[ComImport]`）で書かれていて、NativeAOT はその呼び出し口を作らない。包みを動かすには、`ComWrappers.RegisterForMarshalling` に渡す COM ラッパーを自分たちで書く必要がある。このラッパーは、包みが型を変える先のインターフェイスをすべて実装し、包みがネイティブへ渡す handler ごとに vtable を作る。包み 1.0.3912.50 のメタデータには `ICoreWebView2` で始まる名前が 443 個あり、そのうち handler が 89 個ある。行 NV0 の試作は、決めた形と同じく関数ポインターと `[UnmanagedCallersOnly]` の handler で書いてあり（source-generated COM は使っていない）、宣言したのは 7 つのインターフェイス（`ICoreWebView2`、`Controller`、`CompositionController` と `2`、`Environment3` と `4`、`WebMessageReceivedEventArgs`）で、vtable を呼ぶ所は 23 か所、宣言の書類は 429 行だった。上の ILC の警告と例外は、包みを使う別の小さな exe のもので、試作の宣言から出た物ではない。Microsoft の公式の NativeAOT の対応は、検索では見つからなかった。WebView2Feedback の issue の一覧は読んでいない。Avalonia の WebView も、包みを使わず、WebView2 の COM を直に呼ぶ（avalonia-docs の「native browser interop」は、2 つのアダプターがどちらも classic COM interop で動くと書き、宣言の元として WebView2 の IDL を指す）。

**作りの形（決定の印の無い項は、提案（オーナーの確認待ち））:**

- WebView の公開 API は UI スレッドだけで呼べる（§2.12）。WebView2 の知らせは UI スレッドに届く。
- 窓が最後の WebView を外しても、閉じるまで DirectComposition のままにする（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072544878)）。2 度目の切り替えを避ける。
- 任意の形の切り抜き（行 R5 の `PushClip(PathGeometry)`）は DirectComposition の visual に無いので、WebView には、その形を囲む角の丸い矩形で切る（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072545351)）。
- WebView にフォーカスがある間、アプリのキーマップに無いキーと、窓の既定の動作（§7）は頁に渡す。メニューバーに入る Alt と F10（§7「Alt とメニューのキー」）は、キーマップと同じに XylemUI が受ける（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072544357)）。メニューバーの無い窓では、頁に渡す。
- `HWND_MESSAGE` の窓は使わない（REF `icorewebview2environment3.md` 51 行目）。
- ランタイム（Evergreen）は Windows 11 に入っている（EDGE `concepts/distribution.md` 65 行目）。入っていない PC では、部品が「入っていない」と知らせ、アプリが案内を出せるようにする。

**行 NV1 の作り（Issue #1809）:**

公開の口は作らない（決定 6）。型の名前は仮である。

- **層:** 窓の DirectComposition の木は、根の visual の下に、奥から順に次の物を並べる。
  1. 主の木の絵（1 枚目のスワップチェーン）
  2. 主の木のネイティブの部品。木の順に、部品ごとに 1 つ
  3. ポップアップの絵（透明の層。決定 2）。開いた順に、ポップアップごとに 1 つ。ポップアップが開いている間だけ
  - 窓は、1 フレームに描く表示リストを、主の木、開いた順のポップアップ、の並びで持っている（`WindowFrames.Build`、§7.3「表示リスト」）。層は、この並びを切る所を決めるだけで、リストの作り方は変えない。
  - 層が 1 枚の窓（ネイティブの部品を置かない窓）は、今と同じ呼び出しで描く。
- **ポップアップの中のネイティブの部品（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072502625)）:** 置ける。ダイアログの中にログインの頁を置く時などである。上の 3 つだけでは、頁がダイアログの背景の下に隠れる。
  - 決まりは 1 つにまとまる。部品を持つリストより後のリストは、どれも自分の絵に描く（`D3D11Renderer.DrawLists` と `WindowComposition.Place`）。主の木に部品が無く、最初のポップアップが部品を持つ時は、そのポップアップまでを 1 枚目のスワップチェーンに描く。
  - 部品を持つポップアップの所では、そのポップアップの絵、その部品、後から開いたポップアップの絵、の順に重ねる。使わない窓の絵は増えない
  - Flutter の iOS の実装は、埋め込んだ部品ごとに、上に重ねる絵の要る数を数えて層を作る（3.47.8 の `engine/src/flutter/shell/platform/darwin/ios/framework/Source/FlutterPlatformViewsController.mm` 856〜866 行目）
- **`AddVisual` の順:** 基準の visual が null の時、`insertAbove` は、TRUE が兄弟すべての下、FALSE が上である（Microsoft Learn の `IDCompositionVisual::AddVisual` の Remarks）。行 NV0 の試作は、これを逆に読み、重ねた物を窓の絵の下に入れていた（#1947）。
- **DirectComposition に移す所:** 最初のネイティブの部品が表示リストに出たフレームで移す。
  - 新しいスワップチェーンにそのフレームを描いて出し、木を `Commit` してから、前のスワップチェーンを放す。行 NV0 では、この順も逆の順も、読めた絵に乱れは無かった（下の「行 NV0 の値」）。
  - Mica の窓は初めから DirectComposition で描く（§6.0.2）ので、移さず、層を足すだけである。
  - DirectComposition の装置は、`DCompositionCreateDevice3` に null を渡して作り、D3D11 のデバイスに結び付けない。GPU のデバイスを失っても visual の木とネイティブの部品は残り、スワップチェーンだけを作り直してつなぎ直す（`NativeViewTests` の `LostDevice_KeepsTheNativeView`）。Mica の窓も同じ作りにして、道を 1 つにする（`WindowComposition`）。
  - 移す時だけは、合成が新しい木を受け取るまで待ってから、前のスワップチェーンを放す。窓のフレームの時計も、この時に新しいスワップチェーンの物に替える。GPU を待っているフレームの扱いは §2.11 の「DirectComposition の窓」に書く。
  - 移せない時（DirectComposition の装置や的を作れない時）は、窓は前の描き方のまま続け、部品には置けなかったことを 1 度だけ知らせる。人にどう見せるかは行 WV1 で決める。窓を持たない描き方（テストの headless）も同じである。
  - **窓を大きくした直後の余白:** 移す前の窓は、前の絵が届かない所を、スワップチェーンの地の色で塗る（§2.11.1「画面に出る時期」、行 RS1）。DirectComposition のスワップチェーンにはこの色が無いので、窓の絵の下に、地の色の 1 画素を引き伸ばした visual を 1 つ置く。Mica の窓には置かない。
  - 不透明の窓では、主の木の文字は移した後も同じ描き方（§5.0.3「ClearType」）にする。スワップチェーンの `AlphaMode` は `IGNORE` にする。移す前後で画素が同じことは、ClearType の文字を描いた窓を `PrintWindow` で読んで確かめる（`MovingToDirectComposition_ChangesNoPixelOfThePicture`）。ポップアップの層は透明なので、背景が不透明であることを求める §5.0.3 の条件から、その文字は ClearType でなくグレーになる。ポップアップより前のリストに部品が出たり消えたりしたフレームで、そのポップアップのリストを作り直す（`PopupHandle.HasGrayText`）。開発者ツールの重ね描きも、部品のある窓では同じ層に入りうるので、文字をグレーで描く。部品を置けない描き先（移せない窓と headless。`IRenderTarget.LayersNativeViews` が false）では、ClearType のままである。
  - 最後の部品を外しても、窓を閉じるまで元に戻さない（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072544878)）。2 度目の切り替えと、置き直した時の切り替えが要らない。入力から画面までの遅れ（決定 10）は、窓を閉じるまで残る。
- **部品の口（`INativeView`、内部）:** 描く関数が `DrawingContext.NativeView(部品, 箱)` を呼び、表示リストに 1 件書く。レンダラは、部品ごとに visual を 1 つ作り、`Attached`（visual を渡す）、`Resized`（物理画素の大きさ）、`Detached`（フレームに出なくなった時と、窓を閉じる時）、`Refused`（置けない時）で知らせる。前のフレームと同じなら、何も呼ばず、何も割り当てない。ノードの種類は増やさないので、部品の無い窓のノードごとの処理は変わらない。
  - 開発者の道具の画面の写しは、XylemUI の絵だけを読む。部品の絵は写らない。部品の上のポップアップの絵は、画面と同じ式で重ねて写す（`CaptureFrame`）。
  - **フレームの外で変えた中身（[Issue #2436](https://github.com/YUKIKEDA/XylemUI/issues/2436)）:** DirectComposition は、装置に溜めた変更を `IDCompositionDevice::Commit` まで画面に出さない。部品が、`Attached` でもらった visual の中身をフレームの外で変えた時（WebView2 の `put_RootVisualTarget` は、controller ができた時に呼ぶ）、それを出すのは次に木が変わるフレームまで無かった。行 WV1 の試作（PR #2403）では、i7-1065G7 のノート PC で、フレームの中で置いた自分のスワップチェーンは出て、1 秒後にフレームの外で置いた物と WebView2 の頁は出なかった。そこで `Attached` は、窓の側の口（`INativeViewSite`）も渡す。部品は中身を変えたら `ContentChanged` で知らせる。
    - フレームが進んでいる間（描き始めから `Present` まで）は、そのフレームの `Commit` に任せる。フレームの絵より先に、部品やポップアップの visual だけが出ることは無い。
    - フレームの間なら、その場で窓の木を `Commit` する。部品が変えるのは visual の中身だけで、場所と切り抜きはフレームだけが書くので、窓の絵とのずれは起きない。
    - 描いたのに出さなかったフレーム（大きすぎて落とした物）の間に来た知らせは、そのフレームの終わりに、その場で `Commit` する。落としたフレームは木に何も置かないので、出るのは部品が変えた中身だけである。次に出すフレームまで待つと、絵の変わらない画面では、部品の中身がいつまでも出ない。
- **位置・切り抜き・変形・不透明度:** 部品のノードは、表示リストに、自分の箱と、その時の状態（変形、切り抜き、不透明度の組。当たり判定の領域と同じ物）を 1 件書く。リストを作り直したフレームの後に、前のフレームの値と比べ、変わった物だけを visual に写す。
  - 部品ごとの visual は、外から順に、不透明度と軸にそろった切り抜きを持つ物、角の丸い切り抜きと回転の内側の切り抜きを 1 つずつ持つ物（入れ子）、部品に渡す物（変形を持つ）である（`NativeViewLayer`）。軸にそろった矩形どうしは 1 つにまとめる。visual は使い回し、切り抜きの段が前より深くなった時だけ足す。切り抜きの縁は、画像と同じく滑らかにする。
  - **不透明度:** 祖先の値を掛けた 1 つの値にする。0 の時は、ノードの描く関数が呼ばれないので、部品はリストに出ず、外れる（`Detached`）。
    - **前提の訂正（2026-12-27、Issue #1809 の PR 2）:** ここには「1 つの部品だけに効くので、掛けても結果は同じ」と書いていた。薄くなる箱が、部品の後ろに XylemUI の絵（ダイアログの地など）を描く時は、同じにならない。掛けただけでは、後ろの絵が、薄くなる間だけ部品に透ける。Flutter の iOS の実装は、部品ごとに掛けるだけである（3.50.4 の `FlutterPlatformViewsController.mm` 578〜579 行目）。
    - 画像と同じに効かせる（決定 4）ため、箱の絵の、部品の後ろに当たる所を、先に薄くする。箱の不透明度を a、箱の中での部品の不透明度を v とすると、箱の層のその場所に (1 − v) / (1 − a v) だけを残す。部品が箱の中で不透明（v = 1）なら、残すのは 0 で、穴になる。その層を a で重ね、部品を a v で重ねると、箱を 1 枚の絵として a で重ねた結果と同じ式になる（`NativeViewHole`、`DisplayList.FadeNativeViews` の式）。
    - 地が透明な部品（`INativeView.IsOpaque` が false）は、画素ごとの不透明度を窓が知らないので、この穴を作らず、掛けた値だけにする。
    - 穴は、部品と同じ変形と切り抜きを持つ。部品が全体を見せる `ClipOut` では、穴も欠けない。1 つの状態が持てる数（2 つ）を越えて角の丸い切り抜きを重ねた所では、穴は内側の 1 つだけに従うので、薄くなる間、外側の切り抜きの角の絵も薄くなる。穴は、部品と重なる絵がある薄い箱だけに作る。薄くない箱と、部品の無い窓では、何も増えない。部品を置けない窓では穴を開けない。レイヤーの数が上限を越えて、箱の不透明度を子に配る時も開けない。
    - 薄い箱の中で 2 つの部品が重なる時は、薄くなる間だけ、下の部品が上の部品に透ける（[2026-12-27 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8115300356)）。
  - **くり抜く切り抜き（`ClipOut`、行 R11）:** DirectComposition の切り抜きは矩形の内側を残す物だけなので、部品には効かせず、全体を見せる（[2026-12-27 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8115300356)）。`Fluent` でこれを使うのは Avatar だけである。
  - **拡大:** visual を拡大するので、部品の絵は引き伸ばされる。部品に伝える大きさ（`Resized`）は、変形の前の箱の物理画素で、変形が動いても変わらない。変形が箱を何倍にしているかは、変わったフレームごとに `INativeView.Zoomed` で知らせる。自分の絵を大きく描き直した部品は、何倍で描いたかを `INativeViewSite.SetContentScale` で窓に伝える。窓は、その分だけ層を縮め、箱からはみ出した所を切る。WebView の頁の描き直しは、下の「行 WV1 の作り」の「拡大した頁の描き直し」に書く。
  - 任意の形の切り抜き（行 R5）は、その形を囲む角の丸い矩形で切る（上の「作りの形」の決定）。
  - 行 NV0 で、WebView2 の visual に、不透明度、角の丸い切り抜き、回転、拡大が効くことを確かめた（下の「行 NV0 の値」）。
- **頁の色と XylemUI の色（知られた違い）:** 色のプロファイルを持つ画面では、同じ色を指定しても、頁の色と XylemUI が描く色が違って見える。頁の地を窓の地と同じ色にしても、境目が見えることがある。
  - 理由: WebView2 の中の Chromium は、頁の色を sRGB から画面のプロファイルの色に直す。画面のプロファイルを読んで（`GetICMProfile`、`ui/display/win/color_profile_reader.cc` 36 行目）、その色空間を画面の物として使う（`ui/display/win/screen_win.cc` 288〜302 行目。どちらも commit 9ff9e314）。XylemUI は直さずに描く。
  - 実例: 行 NV0 の画面では、頁の `#2060E0` が `#4755DB` に見えた。画面の ICC ファイルの行列と曲線で計算した値と、ちょうど同じである（[記録](https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8084592450)）。灰色の `#404040` は変わらない。
  - ほかの枠組み: Flutter の Windows の描き先は、色空間を指定せずに作る（`shell/platform/windows/egl/manager.cc` 439〜449 行目、commit fd84ba6d）。WinUI 3 の公開のコードには、画面のプロファイルを読む所が見つからなかった（`GetICMProfile` と `ICMProfile` の検索、2026-12-26）。どちらも、WebView2 を並べれば同じ違いが出ると見ている（動かしては確かめていない）。
  - Chromium には、画面の代わりに使うプロファイルを決める起動の引数 `force-color-profile` がある（`ui/display/display_switches.cc` 26 行目）。XylemUI はこれを渡さず、違いをそのままにする（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8309081884)）。頁の色は Edge と同じになる。
- **スクロールの間の遅れ:** 窓の絵は `Present` で、visual の位置は `Commit` で出る。2 つは別の呼び出しなので、部品が窓の絵より 1 フレーム遅れるか、先に動くことがありうる。測ると、どちらの順でもずれは無かった。順は、`Present` を先に呼ぶ今の形のままにする。
  - 測り方（`benchmarks/NativeViews` の `follow`）: 一色の visual を部品として置き、窓の絵には、部品の上の縁に接する線を描く。どちらも毎フレーム 7 px 動かし、窓の取り込み（Windows.Graphics.Capture）で、合成された絵ごとに、線と visual の縁の間の画素の数を読む。
  - 値（2026-12-27、内蔵 GPU の i7-1065G7 のノート PC、60 Hz、5 秒ずつ 6 回ずつ）: `Present` が先の順は読めた 1,643 枚、`Commit` が先の順は 1,644 枚の、すべてで 0 px だった。取り込めたのは、出した絵の約 9 割である。
  - 確かめていないこと: PC が忙しく、2 つの呼び出しの間に画面の更新が挟まる時と、WebView2 の頁を置いた時。頁を置いた時は、行 WV1 で見る。
- **ポップアップの層の持ち方:** 層は、ポップアップごとに 1 つの、描く範囲だけの大きさの透明の絵（`PictureLayer`）である。最初のフレームで作り、閉じたフレームで放す。
  - **範囲:** 表示リストが、書きながら、描く物の範囲を集める（`DisplayList.GatherInk` と `Ink`）。影のぼかしと文字を含み、切り抜きの外は含まない。集めるのは、部品の上に描くリストだけである。
  - **大きさ:** 範囲を 64 画素の格子まで広げる。範囲が層からはみ出した時だけ、各辺に 128 画素の余裕を足して作り直す。層が要る大きさの 4 倍を超えた時は、小さく作り直す（512×512 画素以下なら直さない）。
  - **出し方:** 層は `IDCompositionSurface` で見せる。絵は自分のテクスチャに描き、フレームごとに `BeginDraw` と `EndDraw` の間で写す。写した絵は、次の `Commit` で出る。1 回の `Commit` の変更は、必ず同じ 1 フレームに出る（Microsoft Learn の「Basic concepts (DirectComposition)」）。そのため、絵、置く場所、大きさ、下の暗幕がずれない。スワップチェーンの `Present` には、`Commit` と同時に出る保証が無い。窓の絵は今までどおり `Present` で出し、層の `Commit` はその後に呼ぶ。フレームの時計は、窓のスワップチェーンだけを待つ。
  - **ダイアログの暗幕:** 表示リストの最初の命令が、窓の全体を覆う 1 色の矩形である時は、それを範囲に入れない。層の外側の上下左右は、1 画素の面を引き伸ばした 4 枚の visual で見せる。その 1 画素は、層の絵の縁から写す。だから、薄くなる途中も、層の内と外が同じ色になる。1 色でない暗幕の層は、窓と同じ大きさになる。
  - **作れない時:** 層の絵か面を作れない時は、そのポップアップと、それより後のポップアップを、窓の絵に描く。部品と重なる所は、部品の下に隠れる。エラーの知らせ（`ErrorReporting`、`ExceptionSource.Window`）に 1 度だけ書き、デバイスを作り直すまで、もう試さない。窓は動き続ける。デバイスを失ったために作れない時は、知らせずに、デバイスの喪失として扱う（§5.0.2）。
  - **デバイスの喪失:** 層と、層の面を作る物（`IDCompositionSurfaceFactory`）は、Direct3D のデバイスに付いている。失った時にどちらも放し、次のフレームで作り直す。
  - **測った値（2027-01-02、Iris Plus のノート PC、60 Hz、NativeAOT、3840×2160 の窓）:** ポップアップ 1〜3 つの開閉を、場面ごとに 2〜3 回測った（`popup-over-view`）。
    - 落ちたフレームは、ポップアップを開いている間の 28,800 枚のうち 1 枚、閉じている間の 28,800 枚のうち 0 枚、部品の無い窓の 4,800 枚のうち 0 枚。フレームの間隔の最大は 25 ms、開くフレームで 22 ms、閉じるフレームで 19 ms
    - 描く時間の最大は、開くフレームが 2.7 ms、開いている間が 1.9 ms、閉じるフレームが 0.8 ms。出す時間（`Present` と `Commit`）の最大は、順に 4.5 ms、1.5 ms、0.4 ms。フレームごとの割り当ては 0 B
    - GPU のメモリは、66 MB から、開いている間 73〜86 MB に増える。閉じた後も 6〜16 MB が残る。20 回開け閉めした後と 200 回の後で差は 0.1 MB ほどで、積み上がらない
    - この GPU では、今の測り方（timestamp query）で GPU だけの時間が取れなかった。原因は Issue #2374 で調べる。代わりに、描き終わりから GPU がフレームを終えるまでの時間（`Present` を含む）を測った。前のフレームの表示を待つ時間が入らないように、フレームの前に 40 ms 休む。場面ごとに 360 枚を 3 回測った中央値は、ポップアップを開いている間が、部品の無い窓で 4.6 ms、層のある窓で、ダイアログ 4.7 ms、メニュー 4.8 ms、動くメニュー 5.0 ms、3 つ 5.8 ms。閉じている間は、どれも 4.3 ms
- **ポインタ:** マウス・タッチ・ペンは、XylemUI の窓に来る。今の当たり判定で部品のノードに当たれば、その箱の中の座標（変形の逆を掛けた物理画素）で部品に渡す。押した時に捕まえ、出た時に知らせ、カーソルは部品の言うとおりにする（上の「XylemUI が受け持つこと」）。
  - **部品の下に隠れた兄弟（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072502990)）:** 見えている部品に渡す。木の中で部品より後に描く兄弟は、部品の下に隠れる（決定 2）。今の当たり判定は木の順なので、そのままでは隠れた兄弟に当たる。そこで当たり判定は、画面で重なる順に、層ごとに上から調べる。同じ層の中では、まず部品の領域を後に描いた物から、次に XylemUI の領域を今と同じ順で調べる。頁を持つポップアップがあれば、その層を先に調べる。部品を置かない窓では、今の 1 回の走査のままである。Avalonia のネイティブの部品は、いつも Avalonia の絵の上に出て、上に部品を置けない（avalonia-docs@bcad93e の `docs/app-development/native-interop.md` 101〜105 行目。クリックがどちらに届くかは書いていない）
  - **ホイール（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072503432)）:** 頁の上で回したホイールは、頁がもう端まで来ていても、外側の領域をスクロールしない。WinUI 3 は、ポインタの知らせをどれも `Handled` にする。コードの説明は、押した時と離した時に、祖先の ScrollViewer などがフォーカスを取るのを防ぐためと書く（MUX `WebView2.cpp` 1203〜1204 行目）。ホイールも同じ関数を通る（同 381〜397 行目の `HandlePointerWheelChanged` が `OnXamlPointerMessage` を呼ぶ）ので、外側はスクロールしない、と読める
  - **外側の部品（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8296887041)）:** 部品の上での操作は、部品だけが受ける。外側の一覧は指でもスクロールせず、外側の、押した・離した・クリック・長押し・ドラッグ・右クリックのメニューの処理も起きない。WinUI 3 は、指のスクロールを切り（MUX `WebView2.cpp` 105 行目）、ポインタの知らせを全部 `Handled` にする（同 1213 行目）。Flutter の既定は、外側の部品が先に取れる（`widgets/platform_view.dart` 128〜132 行目）
    - 外側の部品の、先に見る段階（capture）の処理は、今までどおり部品より先に走る。そこで止めた押しは、部品に渡さない。部品に渡した押しの「離した」を止めた時は、部品には、捕捉を失ったことを知らせる。押したままにしないためである。上の決定から導いた。先に見る段階で止めることは、アプリが「中には渡さない」とはっきり書くことで、ほかのノードでも同じ意味である（§7）。WinUI 3 のポインタの知らせには、この段階が無い
  - **渡し方:** 部品は `INativeView.Pointer` で、動く・押す・離す・ホイール・捕捉を失う・出る、を受ける。座標は、窓の画素の中心に変形の逆を掛けた、箱の左上からの物理画素である。ほかの点（触れた範囲、途中の点）のために、変換の行列も渡す
    - 部品は、どのボタンでも、押した時に捕まえる。押している間は箱の外の動きも届き、「出た」は離した後に知らせる。押したことを知らせていないボタンの「離した」は渡さない
    - 押している間に、スクロールなどで部品が描かれなくなっても、離すまで、最後の箱の位置で渡し続ける。ノードが木から消えた時は、捕捉を失ったことと、出たことを知らせる
    - ホイールの量は、OS の数え方（1 目盛りが 120）のまま渡す（`IPointerPlatform.WheelDelta`）。行数の設定を掛けるのは部品の側である
    - タッチパッドは、部品の上では DirectManipulation に渡さない。すると Windows がホイールのメッセージを送るので、スクロールと拡大は部品が自分でする。実際のタッチパッドでは、まだ確かめていない（行 WV1）
    - 部品の上は、タイトルバーの中でも、窓を動かす場所にしない
    - 切り抜きのうち、くり抜く切り抜きは、部品を隠さない（上の位置と切り抜きの項）。そこでも、見えている部品に渡す。パスの切り抜き（行 R5）は、部品を、パスを囲む矩形で切る。その矩形の中は、パスの外でも部品が見えているので、部品に渡す。不透明度 0 の部品と、ポインタを通す木の中の部品には渡さない
  - **カーソル（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8296887041)）:** 部品が自分で決めたカーソル（つかむ手、虫めがね、画像）は、そのまま出す。部品は `INativeView.Cursor` で OS のカーソルを返し、変わった時に窓へ知らせる。0 を返せば、ノードのカーソルを出す。WinUI 3 は、当たる形が無いと矢印にする（MUX `WebView2.cpp` 749 行目から）
  - **OS からのドロップ（口だけをここで決め、行 WV1 で作る）:** 窓の `IDropTarget` は 1 つのまま、XylemUI の窓が受ける。落とす位置を、ポインタと同じ当たり判定で調べる。最前が部品のノードなら、その部品に渡す。渡す物は、OS の `IDataObject`、キーの状態、箱の中の座標、許された効果で、部品が効果を返す。入る・動く・出る・落とすの 4 つとし、位置が部品から外れた時と、ほかの部品に移った時は「出る」を知らせる。外側のドロップの受け口には渡さない（ポインタの決定から導いた）。WinUI 3 も、受けた `IDataObject` を頁に渡す（MUX `WebView2.cpp` 1840〜1850 行目）。アプリの中のドラッグは、今までどおり XylemUI の受け口だけに届く
- **フォーカスとキー:** 部品は、フォーカスの順（§7.1）に 1 つのノードとして入る。
  - Tab の出入りは §7.1 の形にし、頁の最後の要素から頁の外へ出る（[2026-12-26 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072543930)）。外にフォーカスを受ける物が無い時だけ、頁の反対の端に入れ直す。WinUI 3 は、次か前の要素があればそこへ移し、無ければ頁の反対の端に入れ直す（MUX `WebView2.cpp` 632〜694 行目）。行 NV0 では、頁の最後の欄で Tab を押すと、WebView2 が `MoveFocusRequested`（理由 1、次へ）を知らせた
  - 窓が `WM_SETFOCUS` を受けた時に頁へ渡すことと、窓を壊す前に部品を閉じることは、決定 12 の 2 つのとおりにする
  - どのキーを XylemUI が受け、どのキーを頁に渡すかは、§7「WebView にフォーカスがある時」に書く（[2026-12-26](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8072544357) と [2027-01-02](https://github.com/YUKIKEDA/XylemUI/issues/1809#issuecomment-8298913145) にオーナーが決定）
  - **部品の口（行 NV1 の PR 5、内部）:** 部品のノードは `UiTree.SetNativeView` で部品を持つ。フォーカスが落ち着いた時に、そのノードの部品へ `INativeView.TakeKeyboard` を呼ぶ。入る所は、Tab なら最初、Shift+Tab なら最後、ほかは前にいた所である。フォーカスが部品のノードから離れたら（外れた、隠れた、無効になった時も）、窓が `SetFocus` でキーボードを取り戻す。窓がアクティブでない間は、どちらもしない。`SetFocus` は窓をアクティブにするからである
  - 部品は、Tab で外へ出る時に `LeaveNativeView` を、自分でキーボードを取った時に `NativeViewTookKeyboard` を呼ぶ。後の時は、ノードがフォーカスを得る。モーダルのポップアップの後ろなど、ノードがフォーカスを受けられない時は、キーボードを今のフォーカスの側へ戻す
  - 部品は、受けたキーを使う前に `UiWindow.NativeViewKey` で窓に聞く。窓は §7 の決まりで答える。文字を打つキー（AltGr を含む）は部品に残し、キーのハンドラには届けない
  - **閉じる順:** `WM_CLOSE` でも、アプリが閉じる時でも、窓を壊す前に、木の中の部品へ `INativeView.WindowClosing` を 1 度だけ呼ぶ。持ち主の窓と一緒に OS が壊す窓には、`WM_DESTROY` の中で呼ぶ。visual はその後に外す
- **部品を置かない窓の費用:** 描き方も、スワップチェーンも変わらない。足すのは、フレームごとに「部品があるか」を 1 度見ることだけで、ノードごとの処理は増やさない。[PR #1986](https://github.com/YUKIKEDA/XylemUI/pull/1986) と [PR #2228](https://github.com/YUKIKEDA/XylemUI/pull/2228) で前後を測り、フレームの時間は main とほぼ同じ範囲だった。入力の側は、N100 の PC で、どこにも割り当てないキー 1 打が 167.7 → 168.7 ns になった（[PR #2450](https://github.com/YUKIKEDA/XylemUI/pull/2450)）。クリックの増えは [PR #2404](https://github.com/YUKIKEDA/XylemUI/pull/2404) に書いた

**行 NV1 を分ける PR:** 1〜5 は内部の口だけを足す。WebView2 は使わず、一色の visual か、受けた物を記録するだけの部品で確かめる。

| PR | 中身 | 始める条件 |
| --- | --- | --- |
| 1 | DirectComposition に移すことと、木の矩形に部品を 1 つ置くこと。窓の大きさの変更、デバイスの喪失、Mica の窓を含む。CI は、`MicaWindowTests` と同じく `PrintWindow` で画素を読む | PR #1659（デバイスの喪失）のマージ。レンダラのスワップチェーンを作り直せるようにする PR である |
| 2 | 位置・切り抜き・変形・不透明度を毎フレーム写すこと。割り当て 0 と時間、上の「スクロールの間の遅れ」 | PR 1 |
| 3 | ポップアップの層。層を切る所、大きさ、時間とメモリ | PR 1 |
| 4 | マウス・タッチ・ペン、捕まえること、カーソル、座標 | PR 1 |
| 5 | Tab の出入り、窓のフォーカス、キーマップ、閉じる順 | PR 1 |

**行 NV0 の値（2026-12-24 の 1 回と、2026-12-26 の「2 枚目」と「不透明度」の 1 回。Issue #1808 の [12-24 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8072332925)と [12-26 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8084592450)。画面の拡大率 125 %、WebView2 159.0.4402.78）:**

| 測る物 | 値 | 使える範囲 |
| --- | --- | --- |
| DirectComposition に移す処理 | UI スレッドで 17.0・17.1 ms（2 つの順） | 640×400 の窓 1 つ |
| 移す前後の絵の乱れ | 読めた 850 枚のうち 0 枚 | 出した絵の約 8 割だけを読めた |
| 移す前後の GPU のメモリ | 変わらない | 同上 |
| GPU の時間 | 使わない | 小さな絵で中央値 10.4〜13.9 ms と、大きすぎる。[PR #1986](https://github.com/YUKIKEDA/XylemUI/pull/1986) で測り直した（下の「移した窓の値」） |
| 2 枚目のスワップチェーン | 45 回の開け閉めのすべてで、窓の絵の上に半透明の赤が正しく見えた。開く 10.0 ms、閉じる 11.5 ms（中央値、合成の待ちを含む。1 回目の日は 12.3 ms と 12.5 ms）、GPU のメモリ 3.5 MB | 下にあったのは窓の絵で、WebView ではない |
| 不透明度、角の丸い切り抜き、回転、拡大 | 6 段階のすべてで効いた。試作の判定は、頁の色を画面のプロファイルで直す前の値と比べていたので、すべて外れである。読めた色から、効いたと読んだ。半分の不透明度の色は `#434A8D` で、頁の色 `#4755DB` と地の `#404040` のちょうど半分 | 決めた点の画素だけを読んだ |
| キーと日本語入力 | 頁の欄に届き、変換して確定できた。XylemUI の窓の手続きには 1 つも来ない | 変換の候補の窓の場所は見ていない |
| Tab で頁に入る | XylemUI の窓がキーボードのフォーカスを持つ時は、Tab が窓の手続きに届く。そこで `MoveFocus(次へ)` を呼ぶと、フォーカスは同じプロセスの `Chrome_WidgetWin_0` に移り、頁の最初のボタンに入った。次の Tab は、頁の次の欄へ進んだ（[2026-12-26 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1808#issuecomment-8082976025)） | Tab の前に、自分の窓に `SetFocus` した 1 回。UIA のフォーカスは、XylemUI の窓のままだった |

**移した窓の値（[PR #1986](https://github.com/YUKIKEDA/XylemUI/pull/1986)、2026-12-26、60 Hz の画面）:** GPU の時間の中央値は 0.094〜0.095 ms（部品を置かない窓は 0.068〜0.072 ms）、入力から画面までは 27.3・27.7 ms（同 14.9・15.5 ms）だった。遅れの約 13 ms は、DWM が毎フレーム合成するためで、決定 10 で受け入れた物である。

**確かめていないこと（行の名前を書いていない物は、行 NV0 で確かめる）:**

- ポップアップの層が、本物の WebView の上に見えること（行 WV1。一色の visual の上に見えることは、行 NV1 の PR 3 の窓のテストで確かめた）。
- 日本語の変換の候補の窓が、欄の近くに出ること（行 WV1。キーと日本語入力が WebView2 自身の窓に行くことは確かめた）。
- WebView2 自身のポップアップ（`select` の一覧、右クリックのメニュー）がどう出るか。1 度も試していない。
- 窓を前に出しただけで `SetFocus` をしない時に、フォーカスがどの窓にあるか。2026-12-26 の 4:00 の回では Tab が XylemUI の窓に届かず、次の回は途中で止まった。原因は分かっていない。行 NV1 の PR 5 は、フォーカスが窓にあることを前提にしないで作った。
- macOS（WKWebView）と Linux（WebKitGTK）の置き方。今夜は読んでいない。行 WV2・WV3 で読む。

**行 WV1 の作り（Issue #1810）:**

WebView の部品を、別のパッケージ `XylemUI.WebView`（決定 9）に置く。WebView2 の visual を、行 NV1 の内部の口（`INativeView`）で窓に置く。部品の型と名前は、下の決定 21 のとおりである。

PR の分け方と、その間にアプリから見える物（4 つの PR とその順、Gallery の「Web」の組に WebView のページを 1 つ入れることは、[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8304062413)。各 PR の中身と確かめは、その決定と上の決定から導いた）。各 PR の「確かめ」は、この節と上の節で行 WV1 に送った物で、残りは無い:

| 順 | PR | 確かめ（どこで） | 入った後にアプリから見える物 |
| --- | --- | --- | --- |
| 済み | 土台（PR #2475）: 部品と持ち主の型、頁の読み込みと移動の知らせ、スクリプトとメッセージ、新しい窓・許可・ダウンロードの知らせ、ランタイムが無い時と `Failed` の文、窓の移動 | 部品の頁が出ること（i7-1065G7 のノート PC の窓） | 頁は出て、アプリはコードから読み込み、スクリプト、メッセージを使える。**頁はマウスでもキーでも操作できない**。押しても選んでも何も起きず、カーソルも変わらない |
| 1 | ポインター: マウス、ホイール、タッチ、ペンを WebView2 の `SendMouseInput` と `SendPointerInput` で頁へ渡し、`CursorChanged` のカーソルを出す。行 NV1 の 4 つ目（PR #2404）の口を使う。OS からのドロップ（§5.0.6「ポインタ」の「OS からのドロップ」）もここで作る | 頁のリンクとボタンを押せること、ホイールとタッチでスクロールすること、カーソルが変わること、WebView2 自身のポップアップ（`select` の一覧、右クリックのメニュー）が押した所に出ること、実際のタッチパッドのスクロールと拡大が頁に効くこと（§5.0.6「ポインタ」）、Explorer からのドロップが頁に届くこと。どれもノート PC の窓で、押す操作は UIA でなく `SendInput` で送る | 頁を押せ、スクロールでき、リンクの上でカーソルが変わる。キーはまだ頁に届かない |
| 2 | フォーカスとキー: Tab で頁に入り出る（`MoveFocusRequested`）、キーの受け方（決定済みの、アプリの割り当てが先、組のキーだけ部品、2 打のキーの続きはアプリ、メニューのキーは相手があればアプリ）。行 NV1 の 5 つ目（PR #2450）の口を使う | Tab で頁に入り、頁の最後の欄から外へ出ること、頁の欄に打った字が届くこと、日本語の変換の候補の窓が欄の近くに出ること（上の「確かめていないこと」。IME と版を書く）。ノート PC の窓で | 頁の欄に文字を打てる。IME も使える |
| 3 | スクロール、拡大、色: 拡大した頁を、止まった時の大きさで描き直す（下の「拡大した頁の描き直し」）。色は、起動の引数 `force-color-profile` を渡さず、そのままにする（上の「頁の色と XylemUI の色」） | スクロールの間に頁が窓の絵からずれないこと（上の「スクロールの間の遅れ」の `follow` の測り方を頁で）、拡大の前後の頁の絵と、描き直す間のフレーム、色のプロファイルを持つ画面での頁の地と窓の地の境目。ノート PC の窓で | 行 WV1 の条件を満たす |
| 4 | Gallery の「Web」の組に WebView のページを 1 つ | ページの絵（ノート PC の窓）と、Gallery の exe が増える大きさ（約 0.3 MB の見込みを、NativeAOT の発行で測る） | 見本アプリで頁を試せる |

a11y の埋め込み（頁の中身を読み上げソフトに渡す）は行 NV2 で行い、WV1 には入れない。

作りの細部（作り手の選択、または決定から導いた物）:

- 窓の手（`HWND`）は、NV1 の口の窓の側（`INativeViewSite.Window`）から受ける。WebView2 の visual の形の controller は、親の窓の手を要る。
- 部品が別の窓へ移った時（`MovableContent` で中身を別の窓へ移す時など）は、層を入れる前に `put_ParentWindow` で新しい窓を親にする。WebView2 は、親の窓を、入力とフォーカスと、ブラウザーが開く窓（ダイアログなど）の持ち主に使う。親が古い窓のままだと、それらが古い窓に付いたままになる。移す時、新しい窓の層が古い窓の手放しより先に来ることがあるので、どの窓も層を持たなくなった時だけブラウザーを隠す。
- 部品は、`put_RootVisualTarget` で層に visual を入れた後、`INativeViewSite.ContentChanged` で窓に知らせる。controller はフレームの外でできるので、知らせないと頁が出ない（Issue #2436）。
- ランタイムが無い時の文とリンク（決定 16）は `XylemUI.Primitives` の部品で出すので、パッケージは Primitives を 1 つ参照する。
- ほかの理由で `Failed` になった時（環境や controller を作れなかった時、ブラウザーの主の処理が終わった時）も、決定 32 の文を出す（決定 32 から導いた）。
- そのリンクは `https://developer.microsoft.com/microsoft-edge/webview2/consumer/` とする。Microsoft Learn の「Distribute your app and the WebView2 Runtime」が、ランタイムの無い利用者を送る先として挙げるページである（「Windows 11 devices and Windows 10 devices (details)」）。WinUI 3 は `https://aka.ms/winui3/webview2download/` に送る（MUX `WebView2.cpp` の `CreateMissingAnaheimWarning`）。
- ポインタ（行 WV1 の 1 つ目の PR。NV1 の「ポインタ」と「カーソル」から導いた）: 部品は、窓から受けた入力を、Win32 の窓のメッセージの形で WebView2 に渡す。WinUI 3 と同じ渡し方である（microsoft-ui-xaml@5864dd487c の `controls/dev/WebView2/WebView2.cpp` の `OnXamlPointerMessage`、`FillPointerInfo`、`FillPointerTouchInfo`、`FillPointerPenInfo`、`ResetPointerHelper`）。
  - マウスは `SendMouseInput` で渡す。種類は `WM_MOUSEMOVE`、ボタンごとの押す・離す、`WM_MOUSEWHEEL`、`WM_MOUSEHWHEEL`、`WM_MOUSELEAVE` で、X ボタンはどちらかを 1 か 2 で、ホイールは OS の回した量のまま渡す。押しているボタンとキーは `MK_` の形で付ける。位置は、箱の中の点の画素（中心の座標の切り捨て）である。WinUI 3 と同じく、二度押しの種類（`WM_LBUTTONDBLCLK` など）は使わない。二度押しで語を選べることは、画面のある PC で確かめる
  - 離さずに終わった押し（捕捉を失った時）は、WinUI 3 と同じく、出たことだけを知らせる
  - タッチとペンは `SendPointerInput` で渡し、1 つの入力ごとに `CreateCoreWebView2PointerInfo` で作った記述を付ける。種類は `WM_POINTERENTER`、`DOWN`、`UPDATE`、`UP`、`LEAVE` である。タッチは押した時に入り、離した時に出る。ペンは、近づいた時に入り、窓が「出た」と言うまで範囲の中にいる。捕捉を失った時は、`POINTER_FLAG_CANCELED` を付けて出る
  - 記述には、WinUI 3 が埋める物のうち、窓の入力が持つ物を埋める: 種類、番号、入力ごとの番号（`FrameId`）、`POINTER_FLAGS`、位置、時刻、性能カウンターの時刻、ボタンの変化、圧力（0〜1024）。ペンには、軸のボタン（第 2 のボタン）、裏返し、消しゴムの印と、ねじれ、傾きを付ける。タッチの触れた範囲と向きは、窓の入力に無いので付けず、`TOUCH_MASK_PRESSURE` だけにする
  - タッチパッドの入力は、部品には来ない（NV1 の「ポインタ」）
- カーソル: 頁のカーソルは、WebView2 の `CursorChanged` で `get_Cursor` を読み、`INativeView.Cursor` で返して、`INativeViewSite.CursorChanged` で窓に知らせる。窓の側では、描き先（`IRenderTarget.UseNativeCursor`）が、窓の入力のカーソルの出し直しを受け取っている。窓が部品を放した時は、カーソルを 0 に戻す
- OS からのドロップ: 窓の `IDropTarget` は、OS の呼び出しのたびに、まず `IExternalDropTarget.DropOnNativeView` で点の最前の部品を探す。部品があれば、`IDataObject`、キーの状態（`MK_*`）、箱の中の座標、許された効果を `INativeView.Drop` で渡す。部品が変わった時と、部品から外れた時は、前の部品に「出る」を渡す。部品の無い所では、今までどおり XylemUI のドラッグにする。XylemUI のドラッグは、点が初めて部品の外に出た時に始まり、部品に入った時に終わる。アプリ自身のドラッグ（§6.0.1）は、部品に渡さない
  - WebView2 には、`ICoreWebView2CompositionController3` の `DragEnter`・`DragOver`・`DragLeave`・`Drop` で渡す。座標は頁の中の画素で、ポインタと同じく箱の座標の床を取る。入っていない頁には、動く・出るを渡さない

**決定（2027-01-02 にオーナーが決定、[Issue #1810 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8296346291)）:**

13. **新しい窓の求め:** 頁が新しい窓を求めた時（`window.open`、`target="_blank"` のリンク）、XylemUI は窓を開かない。アプリに知らせ、開くかどうかはアプリが決める。WebView2 は、この知らせ（`add_NewWindowRequested`）を誰も扱わなければ、自分でポップアップの窓を開く（REF `icorewebview2.md` 421 行目）。そのため、アプリが何もしなくても、XylemUI が扱ったことにして窓を出さない。
14. **開発者ツール:** 初めは使えない。設定の項目 1 つで使えるようにする。WebView2 の初めの値は「使える」（REF `icorewebview2settings.md` 112〜118 行目の `AreDevToolsEnabled`）なので、XylemUI が作る時に切る。Avalonia も初めは使えない（`IWebViewAdapter.cs` 42〜44 行目）。
15. **データの置き場所:** 人ごとに、`%LOCALAPPDATA%` の下の、アプリの名前のフォルダーに置く。アプリは別の場所を指定できる。WebView2 は、何も渡さなければ exe の横（exe のパスに `.WebView2` を付けたフォルダー）に置く（EDGE `concepts/user-data-folder.md` 102〜114 行目）。exe を `Program Files` に入れると、そこには書けない。
16. **ランタイムが無い時:** 部品の箱に、ランタイムが無いことを伝える 1 文と、取りに行くリンクを出す。文は英語と日本語で持ち、アプリが替えられる。WinUI 3 も、文とリンクを箱に出す（MUX `WebView2.cpp` 1022〜1035 行目、`Resources.resw` 120〜126 行目）。

**ローダー（2027-01-02 にオーナーが取り込みを許可、[Issue #1810 の記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8296767842)）:**

- パッケージ `Microsoft.Web.WebView2` 1.0.4402.50（2026-12-14 公開）を取り込んだ。公開から 2 週間の決まり（`dependencies.mdc`）を満たす。ハッシュは `vendor/versions.lock` に書く。
- `vendor/build.ps1` が、パッケージの `build/native/x64` と `build/native/arm64` の `WebView2LoaderStatic.lib`（どちらも約 11 MB）を、`vendor/out/win-x64/static` と `vendor/out/win-arm64/static` に置く。NativeAOT の発行は、決定 7 のとおり、この静的ライブラリを exe に入れる。JIT で走らせる時の `WebView2Loader.dll` は x64 の物だけを置く。
- ライセンスの文（BSD-3-Clause）は `LICENSE-WebView2.txt` として、パッケージ `XylemUI.WebView` に入れて配る（§9）。

**行 WV1 の試作（PR #2403）:**

- 空の箱だけの exe と、同じ箱に WebView2 の頁を置いた exe を、NativeAOT で発行して比べた（PR #2403 の 5f03004f3）。箱だけは 7,232,000 バイト、頁を置いた方は 7,314,432 バイトで、差は 82,432 バイトだった。うち静的なローダーが 24,800 バイトで、残りは spike の C# のコード（下の確かめの形を含む）と取り込みの表である。部品の C# は作り直すので、部品が足す量は部品の PR で測る。警告はどちらも 0 で、頁を置いた exe も `WebView2Loader.dll` を読み込まない（`dumpbin /dependents`）。
- 頁を置いた exe は、窓が visual の層を渡した後に環境と visual の形の controller を作り、`NavigateToString` で頁を出す。頁から 1 通のメッセージを受け、`ExecuteScript` で頁の題を読み、画面の 2 点の色を読んで、頁が出たかを確かめる。i7-1065G7（Iris Plus、125 %）のノート PC で、4 つの形を走らせた:

  | 形 | 層に入れる物 | いつ | 頁の所の画素 |
  | --- | --- | --- | --- |
  | control-frame | spike 自身のスワップチェーン（緑） | 層をもらったフレームの中 | `#00FF00`（出る） |
  | control-late | 同じスワップチェーン | そのフレームの 1 秒後、フレームの外 | `#292929`（窓の地。出ない） |
  | page | WebView2 の頁 | controller ができた 745 ms、フレームの外 | `#292929`（出ない） |
  | page-frame | 同じ頁。その後に部分を 1 画素低くして、層が変わるフレームを起こす | | `#404040`（頁の色。出る） |

  controller の `IsVisible` は真、`Bounds` は 0,0,1000,600 で、読んだ点は窓の上、窓は前にあった。頁が出なかったのは、フレームの外で変えた層の中身を、窓が `Commit` しなかったためである。行 NV1 の口で直した（[Issue #2436](https://github.com/YUKIKEDA/XylemUI/issues/2436)、§5.0.6「部品の口」）。部品は、`put_RootVisualTarget` の後に窓へ知らせる（上の「作りの細部」）。直した後、Commit を起こすためだけの形 page-frame は spike から外した（PR #2449）。

**決定（2027-01-02 にオーナーが決定、[Issue #1810 の第 2 回の記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8297744350)）:**

17. **許可の求め:** 頁がカメラ、マイク、位置などを使いたいと求め、アプリが何も決めていない時は、WebView2 の窓で利用者に尋ねる。これは WebView2 の初めの動きである（REF `icorewebview2.md` 538 行目の `add_PermissionRequested`）。アプリは、この知らせを受けて、先に許すか断るかを決められる。
18. **ダウンロード:** 頁の中で始めたダウンロードは、WebView2 の表示を出す。アプリは知らせ（REF `icorewebview2_4.md` 47 行目の `add_DownloadStarting`）を受けて、止める、保存先を変える、表示を隠すことができる。flutter-webview-windows は表示を隠してアプリに渡す（`webview.cc` 377〜384 行目）。
19. **ホストのオブジェクト:** 頁の JavaScript からアプリの物を直に呼ぶ口は作らない。WebView2 の設定（REF `icorewebview2settings.md` 120〜126 行目の `AreHostObjectsAllowed`）も切る。アプリと頁のやりとりは、メッセージだけにする。
20. **読み込む間の色:** 頁が出る前は、テーマの窓の地の色を出す。アプリは、ほかの色か透明を選べる。WinUI 3 の初めの値は白（MUX `WebView2.cpp` 42〜43 行目）で、Avalonia はアプリが決め、不透明か透明だけを受ける（`NativeWebView.cs` 69〜70 行目と 304 行目、`WebView2BaseAdapter.cs` 99〜104 行目）。

**決定から導いたこと:**

- 入力、フォーカス、カーソルは、行 NV1 の決定のとおりにする（上の「行 NV1 の作り」）。

**拡大した頁の描き直し（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8307240185)）:**

アプリの変形が頁を拡大する時、拡大が動く間は頁の絵を引き伸ばす。拡大が止まったら、その大きさで頁を描き直す。描き直すのは 4 倍までで、それより上は、4 倍で描いた絵を伸ばす。

- 「止まった」の決め方（[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8308485413)）: 拡大率が最後に変わってから 300 ms 変わらなければ、止まったとみなす。拡大が動く文字（§5.0.3、行 R13）と同じ値で、頁の周りの文字と頁が同じ時にくっきりする。
- 絵の大きさの上限（[2027-01-03 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8311692412)）: 描き直す絵は 1,600 万画素までとし、その先は絵を伸ばす。倍率の上限の 4 倍も、そのまま残る。窓いっぱいの頁（1536×816、125 % なので 1920×1020 画素）は約 2.9 倍まで描き直し、100 万画素以下の頁は 4 倍まで描き直す。大きい頁を 4 倍で描くと、頁のプロセスの GPU のメモリが 22 MB から約 335 MB に増えたためである（i7-1065G7、Iris Plus、1 回の計測）。1,600 万は、担当が選んで提案した値である。
- 箱より小さく見せる時（1 倍より下。[2027-01-02 にオーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8308485413)）: 1 倍で描いた絵を縮め、描き直さない。

**待たずに描き直す時（上の決定から導いた。オーナーには尋ねていない）:** 300 ms 待つのは、拡大が動く途中で何度も描き直さないためである。次の 2 つは拡大の動きではなく、値が 1 度で変わるので、止まるのを待たない。

- 初めから拡大して置いた頁は、すぐにその大きさで描く。引き伸ばして見せておく絵も、まだ無い。
- 窓が拡大率の違う画面へ移った時は、すぐに新しい拡大率で描く。その箱の画素で上限を超える時は、上限まで下げて描く。

拡大したままの頁の箱の大きさが変わり、上限の倍率が変わった時は、拡大が動いた時と同じに扱う。大きさが 300 ms 変わらなければ、描き直す。箱が初めから 1,600 万画素を超える頁は、1 倍で描く（どちらも、上の決定から導いた）。

拡大して描き直した頁が 1 倍以下になって止まったら、1 倍で描き直す（これも、上の決定から導いた）。

**作り:**

- 描き直し方: 頁の大きさは、`BoundsMode` を `COREWEBVIEW2_BOUNDS_MODE_USE_RASTERIZATION_SCALE` にして、論理画素で渡す。`ShouldDetectMonitorScaleChanges` は切り、窓の拡大率に頁の拡大を掛けた値を `RasterizationScale` に渡す。描き直す時に変えるのはこの値だけなので、頁の並びは変わらない。論理画素の大きさは整数しか渡せないので、端数は切り上げ、箱からはみ出した分は窓が切る。
- 頁へ渡す入力の座標は、描き直した頁の画素に合わせて、同じ倍率を掛ける。
- Windows の「テキストのサイズ」（文字だけを大きくするアクセシビリティの設定）は、頁の拡大率にまだ掛けない。WinUI 3 の部品は掛ける（MUX `WebView2.cpp` 2013〜2017 行目）。XylemUI の文字と一緒に、行 AX11 で合わせる。

測った値（i7-1065G7、Iris Plus、125 %、240×150 の頁、spike の枝 `spike/1810-webview-zoom` を 3 回）: 2 倍と 4 倍でくっきりするまで、軽い頁で 23〜62 ms、重い頁で 119〜138 ms。頁のプロセスの GPU のメモリは、1 倍で 5.3〜6.0 MB、4 倍で軽い頁が 24〜25 MB、重い頁が 31 MB。

**決定（2027-01-02 にオーナーが決定、[Issue #1810 の名前の記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8297769216)）:**

21. **名前と形:** 頁を持つ物（`WebViewController`）と、それを見せる部品（`WebView`）を分ける。外部サーフェスの `ExternalSurface` と `ExternalSurfaceView`（§5.0.5）と同じ分け方である。名前に `WebView2` は入れない。行 WV2・WV3 で、macOS と Linux も同じ名前で出す。名前は次のコードのとおりである。
22. **頁を開けなかった時:** WebView2 自身の失敗の頁を出す（REF `icorewebview2settings.md` 149〜155 行目の `IsBuiltInErrorPageEnabled` の初めの値のまま）。アプリには `NavigationCompleted` で失敗を知らせる。WinUI 3、Avalonia、flutter-webview-windows も同じである（担当の調べ）。

**決定（2027-01-02 にオーナーが決定、[Issue #1810 の第 4 回の記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8297858535)）:**

23. **頁の中の道具:** 右クリックのメニュー、リンク先を出す状態の帯、Ctrl+ホイールの拡大、頁の `alert` の窓は、初めから使える。WebView2 の初めの値のままである（設定は WebView2.h 1.0.4402.50 の `ICoreWebView2Settings` の `put_AreDefaultScriptDialogsEnabled`、`put_IsStatusBarEnabled`、`put_AreDefaultContextMenusEnabled`、`put_IsZoomControlEnabled`、64241〜64271 行目。初めの値が「使える」ことは REF `icorewebview2settings.md` の各項目）。アプリが個別に切る設定は、今は持たない。flutter-webview-windows は、メニューと状態の帯を切る（`webview.cc` 82〜83 行目）。
24. **答えを待つ:** 許可の知らせとダウンロードの知らせで、アプリは自分の画面で利用者に尋ね、答えを待ってから決められる。そのための口を、2 つの知らせの引数に 1 つずつ足す。中では WebView2 の `GetDeferral` を使う。口の名前は、下の決定 27 のとおり。
25. **Windows 以外:** 行 WV2・WV3 で対応するまで、部品の箱に「この OS では使えない」ことを伝える 1 文を出す。アプリには、状態 `Unsupported` で知らせる。Avalonia も、使えない OS では何もしない部品を置く（`NativeWebView.cs` 526〜527 行目）。
26. **頁に伝える言葉:** `WebViewSettings.Language` を指定しない時は、アプリの表示言語をブラウザーに伝える。頁の言葉（`Accept-Language`）と、WebView2 のメニューの言葉が、アプリと同じになる。中では、環境の作り方の `Language`（WebView2.h の `ICoreWebView2EnvironmentOptions::put_Language`、48610 行目）に渡す。

```csharp
public sealed class WebViewController : IDisposable              // すべて UI スレッド（§2.12）
{
    public WebViewController(WebViewSettings? settings = null);

    public IReadOnlySignal<WebViewState> State { get; }
    public IReadOnlySignal<string?> RuntimeVersion { get; }      // ランタイムの版。無ければ null
    public IReadOnlySignal<Uri?> Source { get; }
    public IReadOnlySignal<string> Title { get; }
    public IReadOnlySignal<bool> IsLoading { get; }
    public IReadOnlySignal<bool> CanGoBack { get; }
    public IReadOnlySignal<bool> CanGoForward { get; }
    public Signal<double> ZoomFactor { get; }

    public void Navigate(Uri uri);
    public void NavigateToString(string html);
    public void Reload();
    public void Stop();
    public void GoBack();
    public void GoForward();
    public Task<string> ExecuteScriptAsync(string script);       // 結果は JSON の文字列
    public Task<WebScript> AddScriptOnEveryPageAsync(string script);
    public void PostMessage(string text);
    public void PostMessageJson(string json);

    public event Action<WebNavigationStarting>? NavigationStarting;
    public event Action<WebNavigationCompleted>? NavigationCompleted;
    public event Action<WebMessage>? MessageReceived;
    public event Action<WebNewWindowRequest>? NewWindowRequested;
    public event Action<WebPermissionRequest>? PermissionRequested;
    public event Action<WebDownload>? DownloadStarting;
    public event Action<WebProcessFailure>? ProcessFailed;
}

public enum WebViewState { Starting, Ready, NoRuntime, Failed, Unsupported }

public sealed class WebViewSettings
{
    public string? DataFolder { get; init; }                     // 無ければ決定 15 の場所
    public bool DevToolsEnabled { get; init; }                   // 初めは false（決定 14）
    public Color? Background { get; init; }                      // 無ければテーマの窓の地の色（決定 20）。透明も選べる
    public string? Language { get; init; }                       // 頁に伝える言葉。無ければアプリの表示言語（決定 26）
}

public sealed class WebScript { public void Remove(); }

// イベントの引数（名前は決定 28 のとおり）
//   WebNavigationStarting:   Uri, IsUserInitiated, Cancel()
//   WebNavigationCompleted:  IsSuccess, Error, HttpStatus
//   WebMessage:              Origin, Text, Json
//   WebNewWindowRequest:     Uri, IsUserInitiated
//   WebPermissionRequest:    Kind, Origin, Allow(), Deny(), GetDeferral()（決定 24・27）
//   WebDownload:             Uri, SuggestedPath, Cancel(), SaveTo(string path), HideUi(), GetDeferral()（決定 24・27）
//   WebProcessFailure:       Kind

public sealed class WebViewOptions
{
    public Func<Element>? NoRuntime { get; init; }               // ランタイムが無い時に箱に出す物。無ければ決定 16 の文とリンク
    public string? Label { get; init; }                          // 読み上げの名前
}

// 要素: Web.WebView(WebViewController web, WebViewOptions? options = null)（決定 28）
```

- **導いた:** 列挙の `WebViewState` は、決定 21 の状態の名前から導いた。`Kind`（許可と、プロセスの失敗）と `Error` の値は、WebView2 の列挙（`COREWEBVIEW2_PERMISSION_KIND`、`COREWEBVIEW2_PROCESS_FAILED_KIND`、`COREWEBVIEW2_WEB_ERROR_STATUS`）を 1 つずつ写す。macOS と Linux の値との対応は、行 WV2・WV3 で書く。
- **導いた:** イベントの引数の `Cancel()`、`Allow()`、`Deny()`、`SaveTo()`、`HideUi()` は、イベントの関数の中で呼ぶ。関数が戻った後は、決定 24 の口で待っている間だけ効く。
- **導いた:** `WebViewController` を `Dispose` すると、WebView2 の controller を閉じ（`Close`）、持っている COM の物をすべて放す。`WebView` の部品が木から外れても、controller は閉じない。同じ controller を別の所に置き直せる。

**決定（2027-01-02 にオーナーが決定、[Issue #1810 の第 5 回の記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8298994966)）:**

27. **待つ口の名前:** 決定 24 の口は `GetDeferral()` とし、`WebPermissionRequest` と `WebDownload` に置く。返すのは `WebDeferral` で、`IDisposable` である。`Complete()` か `Dispose()` で待つのを終える。終える前に `Allow()` などを呼べば、その答えが頁に届く。どれも呼ばずに終えると、初めの動き（許可は WebView2 の窓で尋ねる、ダウンロードは WebView2 の表示を出す）になる。WebView2 の COM（`ICoreWebView2PermissionRequestedEventArgs::GetDeferral` が返す `ICoreWebView2Deferral` の `Complete`）と、WinUI 3 の投影（`GetDeferral()` が返す `Windows.Foundation.Deferral`）も、同じ名前と形である。イベントは `Action<WebPermissionRequest>` なので、関数は引数を 1 つ取る:

    ```csharp
    web.PermissionRequested += async request =>
    {
        using WebDeferral wait = request.GetDeferral();
        bool yes = await AskAsync($"{request.Origin} がカメラを使おうとしています。許しますか？");   // アプリの自分のダイアログ
        if (yes) { request.Allow(); } else { request.Deny(); }
    };
    ```

28. **引数の型と、部品を置く呼び出し:** 部品は `Web.WebView(controller, options)` で置く（パッケージ `XylemUI.Theme.Fluent` の `Fluent` と同じ、静的なクラスの形）。知らせの引数の型は、`WebNavigationStarting`、`WebNavigationCompleted`、`WebPermissionRequest`、`WebDownload`、`WebMessage`、`WebNewWindowRequest`、`WebProcessFailure` である。

**決定（2027-01-02 にオーナーが決定、[Issue #1810 の第 6 回の記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8302500195)）:**

29. **データのフォルダーの名前:** 決定 15 の「アプリの名前」は、`AppOptions.AppId` があればそれ、無ければ exe の名前（`Environment.ProcessPath` から拡張子を除いた物）とする。フォルダーの名前に使えない文字と、末尾の点と空白は `_` にし、Windows が装置に取っておく名前（`CON`、`COM1` など）には前に `_` を付ける。アプリは `DataFolder` で別の場所を指定できる。
30. **準備の前の呼び出し:** 頁の準備ができる前の `Navigate` と `NavigateToString` は、最後の 1 つだけを覚え、準備ができた時に行う。ほかの呼び出し（`Reload`、`ExecuteScriptAsync` など）は、準備の前は `InvalidOperationException` を投げる。
31. **2 か所に置いた時:** 1 つの controller を 2 つの要素に置くと、その更新の終わりに `InvalidOperationException` を `ErrorReporting` に渡す。頁を描くのは、木に残っている最初の要素だけで、ほかは空のまま残る。1 つの更新の中で移す時（新しい要素が、古い要素が外れる前にできる時）と、`MovableContent` で移す時は、終わりには 1 つなので何も渡さない。
32. **層を作れなかった時:** 窓が WebView を出す層を作れなかった時（NV1 の `Refused`）、controller は `Failed` になり、箱に短い文「Web ページを表示できませんでした」（英語は「This web page couldn’t be displayed」）を出す。ランタイムが無い時の文（決定 16）とは分ける。

**上流の比べ（WinUI 3 は MUX `316f5db7`、Avalonia は `Avalonia.Controls.WebView` 12.1.2、Flutter は flutter-webview-windows `ed81bbe`）:**

| 項目 | WinUI 3 | Avalonia | flutter-webview-windows | XylemUI |
| --- | --- | --- | --- | --- |
| データの置き場所 | 空を渡し、WebView2 の初めの値（exe の横）になる（`WebView2.cpp` 877〜899 行目） | アプリが環境を作る前の知らせで決める（`WindowsWebView2EnvironmentRequestedEventArgs.cs` 8〜68 行目） | `%LOCALAPPDATA%\flutter_webview_windows\<exe の名前>`（`webview_platform.cc` 62〜77 行目） | `%LOCALAPPDATA%` の下のアプリの名前のフォルダー（決定 15） |
| 開発者ツール | 読んでいない | 初めは使えない（`IWebViewAdapter.cs` 42〜44 行目） | 読んでいない | 初めは使えない（決定 14） |
| ランタイムが無い時 | 箱に文とリンク（`WebView2.cpp` 1022〜1035 行目） | 英語の文の例外（`CoreWebView2Environment.cs` 116〜120 行目） | `PlatformException`（プラグインの 146 行目と 193 行目） | 箱に文とリンク、アプリが替えられる（決定 16） |
| メニューと状態の帯 | 読んでいない | 読んでいない | 切る（`webview.cc` 82〜83 行目） | WebView2 の初めの値で、使える（決定 23、[記録](https://github.com/YUKIKEDA/XylemUI/issues/1810#issuecomment-8297858535)） |
| ダウンロード | 読んでいない | 読んでいない | WebView2 の画面を隠し、アプリに知らせる（`webview.cc` 377〜384 行目） | WebView2 の表示を出し、アプリが止める、保存先を変える、隠すことができる（決定 18） |

**行:** NV0（spike）→ NV1（Windows のネイティブ部品の土台、内部）→ NV2（a11y の埋め込み）と WV1（`XylemUI.WebView`、Windows）→ WV2（macOS）・WV3（Linux）。`docs/roadmap.md` の表に書く。

### 5.1 前提の訂正

GPUドライバの不具合対応は「一度作れば終わり」ではなく「作り続けなければならない」領域であり、テキストシェーピングにおけるUnicode追従と構造的に同種の問題である。GPUI(Zed)の変遷:

- macOS: 当初からMetal直叩きを継続（単一ベンダー・単一APIのため安定）
- Linux: 当初Vulkanを薄くラップした`blade`を使用していたが、ドライバ起因の不具合（フリーズ等）対応が開発チームのキャパシティを超え、より広くメンテナンスされる`wgpu`への置き換えを進めている
- Windows: 当初Linuxと同じVulkanベースだったが、Vulkan非対応環境（VM等）での起動失敗報告が多発したため、より広範に保証されるDirectX 11直叩きの新バックエンドに置き換えた（メモリフットプリントも改善）

### 5.2 採用方針

| プラットフォーム | 採用                              | 根拠                                                                                                                                                                                                                   |
| ---------------- | --------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| macOS            | Metal直叩き                       | 単一ベンダー・単一API。GPUI自身が今も直叩きを維持。Obj-C ランタイム経由で呼ぶ（§2.9）                                                                                                                                  |
| Windows          | DirectX 11直叩き                  | Vulkanより広範な互換性（VM含む）。GPUIが実際にVulkanから乗り換えた実例に倣う。D3D12ではなくD3D11を選ぶのも同じ理由。GPU 資源の寿命と書き込みの順序はランタイムが保証するので、明示的な同期は持たない（§5.0.2、S8b）。UI スレッドを `Present` で止めないための `ID3D11Fence` は行 R2（§2.11）                     |
| Linux            | wgpu-native経由（自作原則の例外） | ディストロ・コンポジタ・ベンダーの組み合わせ数に対し、個人〜小規模チームが単独でドライバ回避策を書き続けるのは非現実的。GPUI自身がこの壁にぶつかり方針転換した実例がある。C API（`webgpu.h`）を `LibraryImport` で呼ぶ |

.NET には Silk.NET・Vortice.Windows 等の GPU 抽象・ラッパーがあるが、§0 の Dependency Decision Matrix のとおり採用しない。Windows は TerraFX.Interop.Windows の宣言（抽象層を持たない生成バインディング）だけを使って D3D11 / DXGI の COM vtable を直接呼ぶ。macOS は Metal の Obj-C メッセージ呼び出しを自前で書く。

**新たに生じるコスト**: 3プラットフォームで異なるシェーダー言語（MSL/HLSL/WGSL）が必要になる。GPUI自身もこれをコストとして認識していた。SDFベースの矩形・グリフ描画シェーダーはロジックを単純に保ち、3言語間で機械的に対応づけられる範囲に抑える。

**シェーダーのコンパイル（決定、[#1892 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1892#issuecomment-8072503825)、Issue #1951）:** 前もって作ったバイトコードをリポジトリに置き、exe に入れる。アプリは、起動の時にも後にも、シェーダーをコンパイルしない。`d3dcompiler_47.dll` も読み込まない。

- **元と出力:** 元は `src/XylemUI.Rendering.D3D11/QuadShaders.hlsl`、出力は隣の `QuadShaderBytecode.g.cs` である。どちらもリポジトリに入れる。バイト列は `ReadOnlySpan<byte>` で持つので、exe の読み取り専用のデータに入り、実行時に確保しない。
- **作り方:** `tools/ShaderGen` が、Windows に入っている `d3dcompiler_47.dll`（`fxc` と同じコンパイラ）で、最適化の段 3 で作る。反射とデバッグの情報は落とす。HLSL か、シェーダーの一覧（`ShaderOutput.Shaders`）を変えたら、Windows で動かし直す。ビルドもゲートも動かさない。
- **ずれを見つける形:** 2 つのテストで見る。
  - どの OS でも（`ShaderSourceTests`）: 出力の先頭に書いた、HLSL と一覧の SHA-256 が、今の HLSL と一覧の物と同じか。
  - Windows で（`ShaderBytecodeTests`）: その場でコンパイルし直し、出力のファイルと 1 バイトも違わないか。違えば、違うシェーダーの名前とコンパイラの版を出す。
- **作る時:** デバイスを作る時に、29 個（頂点 5 個、ピクセル 24 個）をまとめて作る（`D3D11DeviceResources`）。
- **ほかのバックエンド:** MSL も同様に、前もって `.metallib` にする。WGSL は wgpu がランタイムで扱う。

**S7（C# 版で検証済み、Issue #34）:** `XylemUI.Rendering.D3D11` の `D3D11Renderer` が、TerraFX の宣言で D3D11 / DXGI の COM vtable を直接呼び、ハードウェア（無ければ WARP）のデバイスと flip モデル（`FLIP_DISCARD`、2 バッファ）のスワップチェーンで FillRect を描いた。1 矩形は 1 インスタンスで、頂点シェーダが `SV_VertexID` から 4 隅を作る（頂点バッファは無い）。画素はバックバッファの readback で確かめた（JIT・NativeAOT）。COM の参照は `Dispose` と `Resize` の中で順に `Release` する。GPU との同期（Frame-in-flight と Event Query）は S8、デバイス消失は検出して `GpuDeviceLostException` を投げるだけで、作り直しは R1（§5.0.2「デバイスの喪失からの復帰」）。`D3D11` という名前空間を自分で持つと TerraFX の `D3D11` クラスが隠れるので、`TerraFX.Interop.DirectX.D3D11` と書く。

**Mica の窓のスワップチェーン（行 TB1、Issue #995 の Grill の 2 巡目でオーナーが決定）:** Mica の窓（22621 から。窓ごとに選ぶ口は §6.0.2 の `WindowOptions.Backdrop` で、決定（PR #1012 の問い 2））だけは、`CreateSwapChainForHwnd` でなく、DirectComposition の premultiplied のスワップチェーン（`CreateSwapChainForComposition`、`DXGI_ALPHA_MODE_PREMULTIPLIED`）で描き、透明で消す。ほかの窓は上の flip モデルの不透明のスワップチェーンのままである。不透明の窓は DirectComposition に移さない（決定（Issue #995 の問い 6）、2026-12-06）。例外は 1 つだけで、WebView を初めて置いた窓は、その時に自動で移す（§5.0.6、決定（[Issue #172 の記録](https://github.com/YUKIKEDA/XylemUI/issues/172#issuecomment-7993550979)））。作り方、測った値、移さない理由は §6.0.2「Mica の描き方」に書く。

**失敗の後の後始末（S7 のレビューで追加）:** コンストラクタが途中で失敗したら（ウィンドウがすでにスワップチェーンを持っている、シェーダを作れない）、作ったものを解放してから投げる。`Resize` の `ResizeBuffers` が失敗すると（デバイス消失が典型）、レンダラはビューを持たないまま残る。`Draw` は `InvalidOperationException` を投げ、`Dispose` はすべての COM 参照を解放できる（R1 の作り直しの前提。作り直しは §5.0.2「デバイスの喪失からの復帰」）。バッファを大きくし直すのは、描き始める前（`Reserve`）で、新しいバッファを作ってから古いバッファを放す。作るのに失敗した時（デバイスの喪失やメモリ不足）は、作った分だけを放し、古いバッファをフィールドに残すので、`Dispose` や次の拡大が同じバッファをもう一度放すことはない。メモリ不足ならフレームを落とし（§5.0.2「インスタンスのバッファの上限」）、デバイスの喪失なら `Draw` はその失敗を投げる。マップしたバッファだけをアンマップする。次の `Draw` は、もう一度大きくし直して描く（Issue #1157）。`DXGI_ERROR_DRIVER_INTERNAL_ERROR` もデバイス消失として扱う

**作成にかかる時間（S7、M1a の起動時間の材料）:** NativeAOT・ハードウェアで `D3D11Renderer.Create` は 161〜167 ms。そのうち `D3D11CreateDevice` が 160〜175 ms（プロセスで最初の作成。別に測った値）で、実行時の `D3DCompile` は頂点 3.2 ms・ピクセル 1.3 ms（最初の呼び出し、DLL の読み込みを含む）。この時のシェーダは 2 個だけだった。その後 22 個に増え、実行時のコンパイルが起動のたびに約 0.6 秒かかったので、行 C0 で前もって作る形に替えた（§5.2「シェーダーのコンパイル」、Issue #1951）

### 5.3 Linuxのメモリフットプリント問題（決着）

wgpu採用によりLinuxのみメモリフットプリントが増加する問題（空ウィンドウで約100MBという実例報告、対してGPUI自前レンダラは約10MB）について、完全な解決策はない。以下の理由から、**§11.3のメモリ目標をLinuxに限り明示的に緩和し、段階的な見直し余地を残す**方針で決着させる。

**検討した代替案とその却下理由**
- **blade(薄いVulkanラッパー)へ回帰する**: §5.1で確認した通り、Zed自身がまさにこのアプローチでドライバ起因のフリーズ問題に苦しみ、wgpuへの移行を進めている最中である。同じ問題を自チームで再現することになり、5.1の判断根拠と正面から矛盾するため却下。
- **対応GPU/ドライバの組み合わせを最初から狭く限定し、自前の薄い実装で済ませる**: 「主要ディストロの直近数世代、Mesa最新版のみ公式サポート」のように対応範囲を絞れば、blade程度の薄い実装でも保守可能かもしれない。ただしこれは§1のプラットフォーム対応範囲（Linuxの主要ディストロ対応）を狭める判断であり、今回は要件を落とさない方針のため、v1では採用しない。**ただし将来的な選択肢として残す**（後述）。

**決定事項**
1. アイドル時メモリ目標（15〜25MB）は macOS/Windowsのみを対象とし、**Linuxは別途目標値を設ける**（暫定値として150MB程度を上限の目安とし、実装後に実測して見直す）。これは要件の後退ではなく、プラットフォーム間の技術的制約差を反映した目標の分離として扱う。C# 版では NativeAOT のランタイム（GC ヒープの初期確保を含む）の分が全プラットフォームに上乗せされるため、15〜25MB という値自体も §10.5 の P0 スパイクで実測してから確定する。GC ヒープの初期サイズは `GCHeapHardLimit` 等の設定で調整できる。
2. まず**wgpuのデバッグ/検証レイヤーを無効化したリリースビルドで実際にメモリ使用量を計測する**ことを先行タスクとする。参照した約100MBという数値は公式サンプルでの計測であり、検証レイヤー込みかどうかが明記されておらず、リリースビルドでは相当程度圧縮される可能性がある。この実測を経ずに目標値を確定させない。
3. 将来的な選択肢として、**「対応GPU/ドライバ範囲を限定した自前の薄いVulkan実装」への段階的移行**をロードマップ上のフェーズ2候補として明記する。v1のリリース後、実際のユーザー環境分布（対応漏れの報告状況）を見てから投資判断を行う。

### 5.4 プラットフォーム別バックエンド振り分け図

```mermaid
flowchart LR
    subgraph macOS
        M1a["GPU: Metal直叩き"]
        M2["ウィンドウ: AppKit直叩き"]
    end
    subgraph Windows
        W1["GPU: DirectX 11直叩き"]
        W2["ウィンドウ: Win32直叩き"]
    end
    subgraph Linux["Linux（自作原則の例外）"]
        L1["GPU: wgpu-native経由"]
        L2["ウィンドウ/トレイ: SDL3経由"]
        L3["a11y: AT-SPI直叩き（SDL3対象外のため）"]
    end
```

---

