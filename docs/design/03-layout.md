## 3. レイアウトエンジン：統一ボックスモデル（Taffy方式）

### 3.1 比較検討の結論

**D4 で要件だけで比べ直した（オーナー決定、Issue #104）。** 比べたのは、Flutter の箱の制約、Avalonia（WPF）の Measure / Arrange、CSS のサブセット（Block / Flex と §3.3 の Grid を 1 つのエンジンで扱う Taffy の方式。Chromium も同じ意味）、制約ベース（Auto Layout の元になった Cassowary）の 4 つ。Yoga も CSS の flexbox のサブセットなので、3 つ目に含めた。速さは L4 の実測（`docs/benchmarks/l4-layout.md`、10,101 ノード、同じ機械で交互）。

| 基準 | Flutter の箱の制約 | Avalonia の Measure / Arrange | CSS のサブセット（採用） | 制約ベース（Cassowary） |
| --- | --- | --- | --- | --- |
| 仕組み | 親が最小・最大を渡し、子は 1 回で大きさを返す | 親が使える大きさを渡し、子は望む大きさを返す。並べ方はパネルごと | 決まった寸法と軸ごとの使える空間を渡す。内容の大きさは別に問い合わせ、ノードに持つ | 一次の等式・不等式を、強さ（required / non-required）付きで解く |
| 最初の layout | 1,047 µs（葉 1 つに 1 回） | 5,398 µs | 3,082〜4,973 µs（葉 1 つに 3〜4 回） | 1 万ノードの実測は無い |
| 1 か所の変更 | 5.0 µs | 28.8 µs | 20.0〜38.0 µs | 解き直し 1 回 0.14〜0.66 ms（2001 年の論文の小さな例） |
| 幅の変更 | 466 µs | 379 µs（`StackPanel` は子を無限の幅で測る） | 597〜1,762 µs | — |
| 増分の再計算 | 境界は静的（`parentUsesSize` が偽、制約が tight、`sizedByParent`）。clean で制約が同じ子は早期に戻る | 大きさが測り直しても変わらなければ、親を無効にしない（`Layoutable.Measure` → `ChildDesiredSizeChanged`） | 計算された境界と読んだ印（§2.4.1）。計測のキャッシュ | 表を増分で更新する |
| 内容に合わせる大きさ | 1 回で答える方式の外。内容の大きさの問い合わせは高くつき（`table.dart` の `IntrinsicColumnWidth`）、深い木で 2 乗になりうる（`proxy_box.dart` の `IntrinsicWidth`） | パネルによる。`Grid` は内容に合わせる行と `*` の行が循環すると最大 5 回測り、2 回目の幅が広いとセルが切れる（`Grid.cs`） | 自動の最小サイズ、min-content / max-content / fit-content を CSS どおり | 制約で書く |
| 表現力 | `Row` は自動の最小サイズも shrink も持たない（はみ出す）。`Wrap` は伸縮しない。グリッドは同じ大きさのタイルだけ（`SliverGridDelegate`） | `StackPanel`・`Grid`（`*`、span）・`DockPanel`・`WrapPanel`。`StackPanel` は伸縮しない | flex の全部（wrap、伸縮、baseline、揃え、gap、`%`）と Grid（§3.3） | 任意の一次の関係 |
| 検証の基準 | Flutter の実装そのもの | WPF / Avalonia の実装そのもの | Chrome の結果（Taffy の XML テスト。L1 の範囲を全件突き合わせた） | 解ける系なら一意。強さと循環の扱いはアプリが決める |
| 予測しやすさ | Flutter の知識 | WPF / Avalonia の知識 | CSS の仕様と MDN。AI エージェントも広く学習している | 制約が曖昧なときに結果を予測しにくい |

速さの差は、意味の差から来る。Flutter が最初の layout と 1 か所の変更で速いのは、内容に合わせる処理（自動の最小サイズ、shrink）を 1 回で答える方式の外に出し、アプリが `Expanded` を書くか高くつく問い合わせを使うからである。1 回の計算の費用は、Flutter と XylemUI でどちらも約 100 ns だった。Avalonia も、内容に合わせる `Grid` では繰り返し測る。幅の変更で速いのは、`StackPanel` が伸縮しないからである。

**採用: CSS のサブセット（統一ボックスモデル、Taffy の方式）。** 理由:

- フレームの予算（§11.3 の Layout 2.0 ms）を満たし、同じ意味の GPUI（L4 の時点の比較は Taffy 0.9.0）より 2〜8 倍速く、Avalonia にも幅の変更を除いて速い（L4）。行 L9 で比べる相手を Zed が出荷する Taffy 0.13.0 にすると 1.4〜10.4 倍で、絶対配置の子の場面の最初の layout だけ Taffy が 7 % 速い（`docs/benchmarks/l9-taffy-0.13.md`）
- 正しさを外の正解（Chrome の結果）で確かめられるのは、この方式だけである
- 内容に合わせる大きさ（テキストが重ならない自動の最小サイズなど）を、既定の意味の中で扱える
- CSS の知識で、人も AI エージェントも結果を予測できる
- Flex / Grid / 絶対配置を 1 つのエンジンと 1 つの型階層（`LayoutStyle.Algorithm`）で扱え、§2.4 のノード構造とつながる

**採らないもの:**

- Flutter の箱の制約に切り替える: 最初の layout と 1 か所の変更では最も速いが、外の正解による検証を失い、内容に合わせる大きさを高くつく問い合わせに追い出す
- CSS のサブセットに加えて、Flutter の `Row` / `Column` に当たる簡単な並べ方を選べるようにする: 同じ見た目に 2 つの意味を持ち込み、予測しやすさを損なう。CSS でも `min-width: 0` を書けば計算は減る（L4 の S6b の意味の場面で、葉 1 つにつき 4 回から 3 回）
- Avalonia の Measure / Arrange: 並べ方がパネルごとに分かれ、内容に合わせる大きさの意味がパネルで違う。外の正解が無い
- ブラウザの CSS 全部: マージンの相殺・float・inline の流し込みなど、アプリの UI に要らない歴史的な挙動は、結果の予測しやすさを損なう（§3.2「ボックスモデルの意味論」）
- 制約ベース: 1 万ノード規模の実測が無く、制約が曖昧なとき（強さで解を決めるとき）に結果を予測しにくい

**取り入れるもの:** Avalonia の「子の大きさが測り直しても変わらなければ、親で止める」を、増分の再計算に足す（行 L5、オーナー決定）。L4 では、測っている場面（幅が変わる）に効かないとして外したが、文字を書き換えても大きさが変わらない、といったよくある変更に効く。

根拠のソース: Flutter 3.38.5 の `rendering/object.dart`・`flex.dart`・`box.dart`・`proxy_box.dart`・`table.dart`・`wrap.dart`・`sliver_grid.dart`。Avalonia の `Avalonia.Base/Layout/Layoutable.cs`・`LayoutManager.cs`、`Avalonia.Controls/StackPanel.cs`・`Grid.cs`。Chromium の `third_party/blink/renderer/core/layout`。Badros, Borning, Stuckey「The Cassowary Linear Arithmetic Constraint Solving Algorithm」（ACM TOCHI、2001）。

### 3.2 設計

`LayoutPass`本体は§2.4.1で定義済み（`SelfDirty || SubtreeDirty`でalgorithmを実行、LayoutRequestによる制約源、worklist、pass中再invalidation対策込み）。ここでは`LayoutStyle`の型と、algorithm に渡す入力を示す（L1 の Grill で決定、Issue #74）。値の名前と既定値は CSS に合わせる。

```csharp
public abstract record LayoutAlgorithm
{
    public sealed record Flex(FlexProps Props) : LayoutAlgorithm;
    public sealed record Grid(GridProps Props) : LayoutAlgorithm;
    public sealed record Block(BlockProps Props) : LayoutAlgorithm
    {
        public static readonly Block Instance = new(default(BlockProps));
    }

    internal virtual bool IsSizedByParent => false;
}

// フレックスの容器の性質。既定値は CSS の初期値
public readonly record struct FlexProps
{
    public FlexDirection Direction { get; init; }        // Row（既定）| Column | RowReverse | ColumnReverse
    public FlexWrap Wrap { get; init; }                  // NoWrap（既定）| Wrap | WrapReverse。Balance は行 L6
    public ContentAlignment JustifyContent { get; init; } // FlexStart（既定）| FlexEnd | Start | End | Center | SpaceBetween | SpaceAround | SpaceEvenly
    public ItemAlignment AlignItems { get; init; }       // Stretch（既定）| FlexStart | FlexEnd | Start | End | Center | Baseline
    public ContentAlignment AlignContent { get; init; }  // Stretch（既定）| FlexStart | FlexEnd | Start | End | Center | SpaceBetween | SpaceAround | SpaceEvenly
    public LengthPercentage ColumnGap { get; init; }     // 列と列の間。既定 0
    public LengthPercentage RowGap { get; init; }        // 行と行の間。既定 0
}

// ブロックの容器の性質（L1b の Grill で決定、Issue #88）。既定値は CSS の初期値
public readonly record struct BlockProps
{
    public ItemAlignment JustifyItems { get; init; }     // 子の横の揃え。Stretch（既定。normal と同じ）| Start | End | Center
    public ContentAlignment AlignContent { get; init; }  // 子のまとまり全体の縦の揃え。Normal（既定。上から積む）| Start | End | Center
}

// グリッドの容器の性質（P02f の Grill で決定、Issue #645）。既定値は CSS の初期値。トラックの並びは、作った配列をそのまま持ち、
// 同じ配列を渡し直したときだけ「変わらない」とする
public readonly record struct GridProps
{
    public ImmutableArray<GridTrack> Columns { get; init; }    // grid-template-columns と、その間の線の名前。空（既定）は明示の列なし
    public ImmutableArray<GridTrack> Rows { get; init; }       // grid-template-rows と、その間の線の名前
    public ImmutableArray<TrackSize> AutoColumns { get; init; } // grid-auto-columns。空（既定）は auto
    public ImmutableArray<TrackSize> AutoRows { get; init; }    // grid-auto-rows。空（既定）は auto
    public GridAutoFlow AutoFlow { get; init; }                // Row（既定）| Column | RowDense | ColumnDense
    public ItemAlignment JustifyItems { get; init; }           // 子のセルの中の横の揃え。Normal（既定。Stretch と同じ）| Start | End | Center | Stretch | Baseline
    public ItemAlignment AlignItems { get; init; }             // 子のセルの中の縦の揃え。値は JustifyItems と同じ
    public ContentAlignment JustifyContent { get; init; }      // トラック全体の横の揃え。Normal（既定。Stretch と同じで auto のトラックを伸ばす。Taffy 0.15.1 の `src/style/grid.rs` 270〜271 行目）| Start | End | Center | Stretch | SpaceBetween | SpaceAround | SpaceEvenly
    public ContentAlignment AlignContent { get; init; }        // トラック全体の縦の揃え。値は JustifyContent と同じ
    public LengthPercentage? ColumnGap { get; init; }          // 列と列の間。null（既定）は normal: subgrid の列では親の間、ほかは 0（行 P02f2、§3.3「P02f2 で入れる形」）
    public LengthPercentage? RowGap { get; init; }             // 行と行の間。null の意味は ColumnGap と同じ
}

// トラックの大きさ: Px | Percent | Fr | Auto | MinContent | MaxContent | FitContent(LengthPercentage) | MinMax(min, max)。
// GridTrack は、トラック 1 本（TrackSize）、繰り返し（Repeat: 回数か AutoFill | AutoFit と、トラックの並び）、線の名前（Line）、
// 親のトラックを使う印（Subgrid: 線の名前の並びを持つ。行 P02f2）のどれか

// 揃えの値には、あふれたときの揃え方を付けられる（CSS Box Alignment の safe / unsafe）。Safe は、はみ出すときに start に寄せる
// （L1b の Grill で決定）。付けないときは unsafe と同じ。self-start / self-end は子自身の書字の向きによるので、SelfStart / SelfEnd として P03b2 で足す（§3.5）
// 欄の型は内部の 2 つで、キーワードとあふれたときの揃え方の組である（行 P02h1 の実装の PR #954 で、AlignItems と AlignContent から
// 名前を変えた。Issue #952 でオーナーが決定）
internal readonly record struct ItemAlignment(AlignItemsKeyword Keyword, bool Safe = false);       // 子をどこに置くか（*-items、*-self）
internal readonly record struct ContentAlignment(AlignContentKeyword Keyword, bool Safe = false);   // 空きをどう配るか（*-content）
internal enum AlignItemsKeyword : byte { Normal, Start, End, FlexStart, FlexEnd, Center, Baseline, Stretch }
internal enum AlignContentKeyword : byte { Normal, Start, End, FlexStart, FlexEnd, Center, Stretch, SpaceBetween, SpaceAround, SpaceEvenly }

// 揃えの欄は、どれも公開の要素のメソッドで書く（容器の JustifyContent と AlignItems は行 P02h1、ほかの 4 つと safe は行 P02h。
// §2.13「容器の揃え」「子の揃え、段の揃え、はみ出した時」）。呼ぶ側が渡すのは公開の enum で、メソッドは内部の値にして欄に書く。
// 公開の JustifyContent は AlignContentKeyword と、公開の AlignItems は AlignItemsKeyword と、同じ値を同じ順に持つ
public enum JustifyContent : byte { Normal, Start, End, FlexStart, FlexEnd, Center, Stretch, SpaceBetween, SpaceAround, SpaceEvenly }   // → ContentAlignment
public enum AlignItems : byte { Normal, Start, End, FlexStart, FlexEnd, Center, Baseline, Stretch }                                   // → ItemAlignment
public enum OverflowAlignment : byte { Default, Safe }   // → Safe（Default が false）。既定の Default は今の動きで、CSS で書かない時と同じ（行 P02h の問い 9、名前は PR #1565 で決め直した）。Safe は位置の値にだけ付ける（問い 10）
// 欄とメソッドの対応（行 P02h、Issue #1563）:
//   FlexProps.JustifyContent・GridProps.JustifyContent ← .JustifyContent(JustifyContent, OverflowAlignment)
//   FlexProps.AlignItems・GridProps.AlignItems         ← .AlignItems(AlignItems, OverflowAlignment)
//   FlexProps・GridProps・BlockProps の AlignContent    ← .AlignContent(JustifyContent, OverflowAlignment)
//   GridProps・BlockProps の JustifyItems              ← .JustifyItems(AlignItems, OverflowAlignment)
//   LayoutStyle.AlignSelf・JustifySelf                  ← .AlignSelf(AlignItems?, OverflowAlignment)・.JustifySelf(AlignItems?, OverflowAlignment)

public struct LayoutStyle
{
    public LayoutAlgorithm Algorithm;
    public Position Position;                       // Relative（既定）| Absolute。絶対配置の基準は親（L2）
    public EdgeInsets<LengthPercentageAuto> Inset;  // top / right / bottom / left。Auto（既定）| Px | Percent（L2）
    public float AspectRatio;                       // 幅 ÷ 高さ。NaN（既定）なら持たない（L2）
    public bool Hidden;                             // display: none。部分木ごと場所を取らない（L2）
    public float HeightFactor;                      // 中身から求めた高さに掛ける倍率。0〜1、既定 1（L14）。切らない
    public Length Width, Height;                    // Auto | Px | Percent | MinContent | MaxContent | FitContent | Stretch
    public Length MinWidth, MinHeight;              // Width と同じ種類（L3）。Auto: フレックスの子は自動の最小サイズ、それ以外は 0
    public Length MaxWidth, MaxHeight;              // Width と同じ種類（L3）。Auto: 上限なし
    public EdgeInsets<LengthPercentage> Padding;    // Px | Percent
    public EdgeInsets<LengthPercentage> Border;     // Px | Percent。レイアウトに効く幅だけ。色と角丸は描画（V1）
    public EdgeInsets<LengthPercentageAuto> Margin; // Px | Percent | Auto
    public float FlexGrow;                          // 既定 0。公開の口は .FlexGrow（行 L18、§2.13「伸び縮み」）
    public float FlexShrink;                        // 既定 1。公開の口は .FlexShrink（行 L18）
    public Length FlexBasis;                        // Auto: 主軸のサイズ、それも Auto なら内容。公開の口は .FlexBasis（行 L18。論理画素か Auto）
    public ItemAlignment? AlignSelf;                // null（既定。親の AlignItems）| AlignItems の欄と同じ値
    public ItemAlignment? JustifySelf;              // ブロックの子の横の揃え。null（既定。親の JustifyItems）| Start | End | Center | Stretch
    public GridSpan GridColumn, GridRow;            // グリッドの子の置き場所（P02f）。始まりと終わりの線: Auto（既定）| 線の番号（1 から、負は末尾から）| Span(n) | 名前の線
    public Direction Direction;                     // Ltr | Rtl（P03b1、§3.5）。木が解いた値を書く
    public WritingMode WritingMode;                 // §8.3
}

// algorithm と計測関数に渡す入力（Taffy の LayoutInput と同じ分け方）。§2.4.1 の AvailableSpace を置き換える
internal readonly record struct LayoutInput(
    OptionalSize KnownDimensions,   // 親が決めた border box の寸法（幅・高さ、それぞれ任意）。計算された境界の条件は §2.4.1
    bool KnownWidthIsDefinite,      // 決まった幅が子の % の基準になるか。親が子自身の内容から決めた寸法は不定（Taffy の
    bool KnownHeightIsDefinite,     // known_dimensions_are_definite。CSS Flexbox §9.8）
    OptionalSize ParentSize,        // % の基準（親のコンテンツの箱）。不定の軸は値なし
    AvailableSpace Available,       // 軸ごとに Definite(px) | MinContent | MaxContent
    SizingMode SizingMode,          // InherentSize（自分のスタイルのサイズを使う）| ContentSize（使わない）
    RequestedAxis Axis);            // Horizontal | Vertical | Both（大きさを 1 軸だけ求めるとき）

// 計測関数（テキストなどの葉）が返すもの。ベースラインは baseline 揃えに使う。無ければ NaN
internal readonly record struct MeasureResult(Size Size, float FirstBaseline);

// 葉の内容の幅（L4 の Grill で決定、Issue #97）。Min は最も長い折り返せない並び（min-content）、Max は折り返さない幅
// （max-content）で、1 回の計算で両方を返す（Chromium の ComputeMinMaxSizes）。DependsOnHeight は、決まった高さで答えが
// 変わるか（aspect-ratio、縦書き）。knownHeight は決まった高さ、不定なら NaN
internal readonly record struct IntrinsicWidths(float Min, float Max, bool DependsOnHeight);
internal delegate IntrinsicWidths IntrinsicWidthsFunc(float knownHeight);
```

`LayoutAlgorithm.Flex` は S6b の `Flex(FlexDirection Direction)` を `Flex(FlexProps Props)` に置き換える。軸ごとの `Definite` / `MinContent` / `MaxContent` の型は Taffy と同じ `AvailableSpace` と呼び、S6b の同じ名前の型（4 つの float の最小・最大）は廃止する。Taffy のコードと見比べて読めるようにするため。長さの型は、使える場所で分ける。`Length` はサイズと basis と min / max（L3 から）、`LengthPercentageAuto` は margin と inset、`LengthPercentage` は padding と gap に使い、`padding: auto` のような書けない値をコンパイルの時点で止める。L1 では、min / max に内容の大きさ（`min-width: min-content` など）を書けなかった。GPUI が使う Taffy の `min_size` / `max_size` も `LengthPercentageAuto` で、Flutter と Avalonia の min / max も固定の値だけ。Chrome は持つが、Taffy の XML テストに使うものが無く期待値で確かめられないので、行 L3 に残した（Issue #83）。行 L3 で min / max を `Length` にし、期待値を Chrome から作って入れた（下の「L3 の方式」）。layout の実行と測るだけの実行の区別（Taffy の `RunMode`）は今の `commit` のままにする。型は `internal` のままで、公開の API は C0 で決める。

`LayoutAlgorithm` はスタイル設定時にだけ生成し、毎フレームは生成しないため record class でよい。

**ボックスモデルの意味論（CSS から持ち込まないもの）:** レイアウトはアプリ UI のための厳格なサブセットとし、CSS の歴史的な挙動は持ち込まない。人間にも AI エージェントにも結果を予測しやすくするためである。

- **マージンの相殺（margin collapsing）はしない。** 隣接する兄弟・親子のマージンは常に足し合わせる
- **float は持たない**
- **inline formatting context は持たない。** 文字の並びはテキストノードの内部（§4）だけで扱い、要素をテキストの行に流し込むことはしない。例外は、テキストのノードが自分の子として持つインラインオブジェクトで、テキストの行の中に、その子の大きさの空きを作って置く（§4.8、行 T13、D9 の Grill）。ブロックの要素がテキストの行に流れ込むこと（CSS の inline formatting context）はしない
- **`box-sizing` は常に border-box。** 指定したサイズはパディングとボーダーを含む
- Block は子を主軸方向に順に積むだけのアルゴリズムとし、Taffy の Block 相当からマージン相殺を除いたものにする

**Block / Flex の意味（L1 の Grill で決定、Issue #74）:** CSS（Chrome の結果）に合わせる。GPUI が使う Taffy も同じ意味で実装している。CSS から外すのは上の4つ（マージンの相殺・float・inline・content-box）だけで（右から左は行 P03b で Chrome に合わせる。§3.5）、既定値も CSS の初期値にする。Flutter の `Row` / `Column`（既定は center 揃え、自動の最小サイズなし）には合わせない。Chrome の期待値をそのままテストの基準に使え、CSS を知っている人にも AI エージェントにも結果を予測しやすいため。

- **`Auto` の大きさ:** Block の子と、交差軸が `Stretch` のフレックスの子は、使える幅（交差軸の大きさ）すべて。それ以外は内容の大きさ。指定したサイズは border box（パディングを含む）
- **ボーダー:** padding と同じく内容の箱を内側へ狭め、指定したサイズ（border box）に含む。GPUI（Taffy）・Avalonia（`Border` の `BorderThickness`）・Flutter（`Container` が `BoxDecoration` のボーダーを padding として足す）も、ボーダーの幅がレイアウトに効く（Issue #80）
- **`%`:** サイズ・min / max・basis は、親のコンテンツの箱の同じ軸に対して。親のその軸が不定なら、サイズは `Auto`、min は 0、max は上限なしとして扱う。padding・border・margin は、上下も親の幅に対して（CSS）。gap は容器のコンテンツの箱の同じ軸に対して
- **`MinContent` / `MaxContent` / `FitContent`:** 内容の最小の大きさ（テキストなら最も長い折り返せない並び）、最大の大きさ（折り返さない幅）、`min(MaxContent, max(MinContent, 使える大きさ))`。`Stretch` は、使える大きさからマージンを引いた大きさ（CSS Sizing 4 の stretch-fit）。L3 から、min / max にも同じ種類を書ける。テキストの改行は T1 なので、それまでのテキストは MinContent も 1 行の幅
- **min / max:** すべてのノードに持つ。min と max がぶつかれば min が勝つ（CSS）
- **gap:** 0 以上の有限の値だけを持つ。`.Gap(float)` は、負の値と有限でない値に `ArgumentOutOfRangeException` を投げる（`ElementExtensions.cs` の `Gap`。Flutter も `rendering/flex.dart` 441 行目で 0 以上を assert する）。テーマのトークンから gap を書く Primitives の口（`ThemeLayout.ColumnGap`・`ThemeLayout.RowWrap`・`Primitive.GapIcons`）も、同じ値に同じ例外を投げる。アプリはテーマの間隔のトークンを書けるので、トークンの負の値もここで拒む（Issue #1188 の項目 3）
- **自動の最小サイズ:** フレックスの子の主軸の min が `Auto` なら、内容に基づく最小サイズ（CSS Flexbox §4.5）より縮まない。テキストが重ならない代わりに、省略記号で切る文字の葉（§4.13）の自動の最小サイズは 0 で、アプリは何も書かない（行 T17 の Grill の問い 5 で決定、[Issue #1105 のコメント 7948999848](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7948999848)。GPUI の `truncate()` は、`overflow_hidden` で付けた箱の自動の最小サイズを 0 にする、`styled.rs` 139〜141 行目）。葉を包む箱は今のままで、縮ませるにはその箱に `MinWidth = Px(0)` を書く。スクロールする箱では 0（V2）
- **Block:** 子を上から順に積む。マージンは常に足し合わせる（相殺しない）。左右の `auto` のマージンは、残りの幅を分けて子を寄せる。`justify-self`（既定は親の `justify-items`）が `stretch` 以外なら、`auto` の幅は `fit-content` になり、子をその揃えで置く（`auto` のマージンが勝つ）。`align-content` が `normal` 以外なら、子のまとまり全体を 1 つとして縦に揃える（CSS Box Alignment §5.1）。`text-align` で子を寄せる古い挙動（`-webkit-left` など）は持ち込まない。Avalonia の `HorizontalAlignment`、Flutter の `Align` と `crossAxisAlignment` に当たる（L1b の Grill で決定、Issue #88）
- **Flex:** CSS Flexbox §9 の手順どおり。主軸の仮の大きさは `FlexBasis` → 主軸のサイズ → 内容。空きは `FlexGrow` の比で分け、はみ出しは `FlexShrink` × 仮の大きさの比で削り、min / max で止まった子を固定して解き直す。wrap・逆向き・`justify-content`・`align-items` / `align-self`・`align-content`・gap・`auto` のマージン・baseline 揃えも CSS どおり。ベースラインは計測関数の `FirstBaseline`、持たない子は CSS と同じく border box から合成する。容器のベースラインは、親が読むときに、それを決める子（Flex は CSS Flexbox §8.5 の項目、Block はベースラインを持つ最初の子）から求める。Flutter の `getDistanceToBaseline` と同じで、読むと読まれた子に印が付く（§2.4.1）。layout のたびに求めると、ベースラインを誰も読まない容器でも最初の子に印が付き、固定サイズの子が境界でなくなる（PR #91 のレビュー）
- **S6b からの変更:** S6b は交差軸を start 揃えだけにし、min / max を持たなかった。そのため `Auto` の高さの列に高さの上限がある制約を渡すと、shrink が働かず子が上限を越えてはみ出していた。L1a で直す

**テストの基準（L1 の Grill で決定）:** Taffy の XML テスト（`tests/xml`、Chrome が出した期待値、MIT）のうち、border-box・LTR で L1 の範囲に入るものを全件取り込み、xUnit で通す。テキストの葉は、Taffy と同じ Ahem 方式の計測関数（1 文字 10 px の正方形）をテストの側に持つ。外すもの（マージンの相殺を含む Block、L2 と V2 の機能）は理由をつけて1つのファイルに並べる。手で書くテストは、XylemUI 独自の部分（キャッシュ、増分の再計算）だけにする。増分の再計算には、寸法の決まった子の中の変更で兄弟や親が動く場面（自動の最小サイズ・wrap・baseline・内容の大きさの容器）と、親の測るだけの結果がキャッシュに当たった後に子の中身を変える場面を入れる。取り込むときは、Taffy のライセンスと取り込んだコミット（e82f526）を、テストデータのフォルダに置く。

**計測のキャッシュ（L1 の Grill で決定、L1a で測って N = 9、L4 で 4 にした、ノードの外の配列）:** layout の結果を1つと、測るだけの実行の結果を N 個持つ。問い合わせの種類（MinContent・MaxContent・確定した幅）が増えるので、1つでは、S6b で起きたように、種類の違う問い合わせが互いの結果を上書きし合う見込み。N は 1・2・4・9（Taffy は 9。最近使っていないものから上書きする）で、命中率・1か所の変更の時間・メモリ・`UiNode` の大きさと `TryGet`（コピー）の費用を測った表から、時間がそれ以上下がらない最小の数にする。項目を `UiNode` の中に持つ案と、別のアリーナに置く案を比べる。L1a の測定（`docs/benchmarks/l1a-layout.md`）で N = 9 にした（4 以下では、1か所の変更で計算し直しが 80 倍に増えた）。項目はノードの外の、スロットの番号で引く配列に置く（`UiTree.MeasuresOf`）。`UiNode` が 1,160 から 432 バイトになり、最初の layout と幅の変更が速かった。キーは `LayoutInput` とスタイル・子の構造・子孫の layout の版で、`ParentSize` は、そのノード自身のスタイルが `%` を使う軸だけ入れる（スタイルを設定したときにフラグを計算する。padding と margin の `%` は親の幅が基準なので幅の軸）。子の `%` はこのノードの大きさが基準で、このノードの入力が同じなら大きさも同じになるので要らない。大きさが分かっている軸の空きは、キーに入れない。ただし、子を持つノードでは、大きさが分かっていても確定していない軸の空きをキーに入れる。flex の入れ物が、交差軸の空きが確定しているかを読むためである（Issue #1171）。葉は、分かっている大きさをそのまま空きとして使い、その軸の空きを読まないので、キーにも入れない。入れると、同じ大きさを違う空きで測るたびに項目が増え、4 つが埋まって、内容の変更が親まで届いてしまう（PR #1766）。幅だけを問う 1 軸の計測で、ノードの部分木が高さを読まないときは、高さの入力（分かっている高さ、高さの空き、`%` の高さの基準）を除いたキーで保存する（行 L17、Issue #1361）。引く時は、高さを読まないと分かっている（印が「読まない」の）ノードが、高さを除くと鍵の変わる問いをした時だけ、はじめから高さを除いたキーで引く。結果はそのキーにしか無いからである。ほかの問いは、まず厳密なキーで引き、外れた時だけ高さを除いたキーで引く。印を探す費用を、当たる問いでは払わないためである（N100 で、行 L4 の `s6b_change` が、どちらのキーでも引く形の 34.7 µs から 34.5 µs になり、`main` の 34.3 µs と範囲が重なった）。厳密なキーで先に引く形だけにすると、行の高さが決まっている場面（行 L4 の `auto_min_fixed_row_change` と `percent_fixed_row_change`）で、101 問がどれも厳密なキーで外れてから引き直し、main の 35.7 µs と 38.4 µs が 39.7 µs と 42.6 µs になった（JIT で数えた問いと N100 の時間。ジョブ 45x）。今の形では、同じ 2 つの場面は 37.5 µs と 40.4 µs である（main は 35.7 µs と 38.6 µs、N100、ジョブ 70）。残る約 1.8 µs は、原因をまだ分けていない。入れ子の flex が同じノードに高さだけが違う問いを 5 種類以上出し、4 つの項目を追い出し続けて、Fluent のタブの切り替えで汚れていないタブまで計算し直していたためである。高さを読むのは、縦横比を持つノード、subgrid、内容の幅を返さない葉か、内容の幅が高さで変わると言う葉（`IntrinsicWidths.DependsOnHeight`）、grid、仮想化の一覧、表、Viewbox、折り返す縦の flex、入らない子を隠す縦の flex（`OverflowItems`）と、それらを子孫に持つノードである。文字の葉・block・そのほかの flex は、自分では読まない。この読むかどうかはノードに覚え（`LayoutState.HeightReads`）、初めて要る時に子をたどって決める。スタイルか子の構造が変わると、そのノードと先祖の分を捨てる。読まなかったノードが読むようになったら、高さを除いたキーで持っていた項目を捨てる。Debug では、内容の幅を返し、高さで変わると言わない葉（文字の葉を除く）を、高さを変えて 3 回測り、幅が同じことを確かめる（`IntrinsicWidths` の約束を破る葉は、ここで落ちる）。Taffy（`cache.rs`、e82f526）は、計測の結果では `ParentSize` の幅を、layout の結果では両軸を、ノードのスタイルに依らずキーに入れる（PR #75 のレビューの後の Grill で決定。Taffy の部分は Issue #83 で事実に直した）。測るだけの実行は、dirty なノードでも計測のキャッシュを読む（行 L15、Issue #1217 でオーナーが決定。測定は `docs/benchmarks/l15-measure-cache.md`）。ノードを dirty にする経路（`MarkPath`、内容の変更の `TryMarkContentChange`、ノードの作成）は、必ずキャッシュを捨てる。だから dirty なノードに残っている項目は、その pass で測ったものである。layout の結果（`CachedKey`）は、clean なノードだけが読む。Taffy の `compute_cached_layout`（v0.15.1 の `src/compute/mod.rs` 330〜361 行目）と Flutter の `_computeIntrinsics`（3.47.8 の `packages/flutter/lib/src/rendering/box.dart` 1583〜1620 行目）も、dirty かどうかを見ずに読む。

**測るだけの実行の baseline（Issue #1161）:** 測るだけの実行は、大きさと一緒に、ノードの最初の baseline（border box の上端から）を返し、計測のキャッシュの項目に持つ。親が項目の baseline を読むために、測るだけの実行の中で子を本番の layout にすることはしない。本番の layout にすると、子の位置と dirty の印が、測るだけの実行で変わってしまう（Issue #1161 で、flex と grid で再現した）。baseline を返すのは、flex・grid・block の容器と、文字と計測関数の葉の 4 種類である。容器は、baseline を与える子の、測るだけの実行の中の位置と、その子の項目の baseline から求める。ただし、subgrid と、subgrid の項目を持つグリッドは、枠を親の layout と分け合うので、求められた時は前と同じく本番の layout にして読む。baseline を求めるのは、親が求めた時（`MeasureBaseline`）だけである。flex は線を揃える段と baseline の項目の計測、grid は 2 度目のトラックの大きさ決めとトラックの揃え、block は子の baseline の計測が増えるので、誰も読まない容器の測るだけの実行は前と同じ所で戻る。項目の baseline は 3 つの値を持つ。baseline の無いノードは NaN、求めていない時は +∞、それ以外は本物の値である。本物の baseline は有限なので、どれも印を足さずに区別でき、読む側は 1 回の比べで済む。項目は、キー（64 バイト）・軸（1 バイトと、詰め物 3 バイト）・大きさ（8 バイト）の後に、8 バイトの揃えで空いていた 4 バイトに baseline を置くので、80 バイトのまま、キャッシュはノード 1 つにつき 576 バイトのまま変わらない（`MeasureCacheLayoutTests` が大きさを止める）。baseline は大きさと同じ項目にあるので、ノードを dirty にする経路が項目を捨てる時に、一緒に捨てる。内容の変更が大きさを変えない時の確かめ（`TryMarkContentChange`）は、大きさに加えて baseline も比べ、違えば親まで dirty にする。残っていた項目が baseline を持つ時だけ baseline を求めて測り直すので、求めていない +∞ と本物の値を比べて、変わらない文字を変わったと読むことはない。 退けた案は `docs/design-decisions.md` の「測るだけの実行の baseline」にある。

**性能の受け入れ（L1 の Grill で決定、L1a の測定の後で決め直した）:** 比べる相手は、同じ機械・同じ場面で交互に測った Flutter・Avalonia・GPUI。場面は 10,101 ノード（列 1 → 行 100 → 葉 100）で、S6b の意味（フレックスの子の min を 0）・CSS の既定・`%` ありの 3 つ。測り方と表は `docs/benchmarks/l1a-layout.md`。(1) 意味が同じ GPUI のレイアウト（GPUI が使う版の Taffy）より、最初の layout・1か所の変更・幅の変更が、ばらつきを超えて遅くない。(2) 幅の変更が §11.3 の Layout の予算（2.0 ms）の内側。1 万ノードの最初の layout は、起動か大きな画面の切り替えにしか起きないのでフレームの予算に入れず、(1) で見る（起動の全体は M1b の 1 万の日本語テキストノードで測る）。(3) 定常状態のアロケーションが 0。L1a で 3 つとも満たした。最初の S6b の簡略な flex との比較は、CSS の手順の計算の回数（葉 1 つにつき 4〜9 回。Taffy も同じ）で満たせないので、比べる相手から外した。Flutter（XylemUI より、最初の layout が S6b の意味で約 3 倍・CSS の既定で約 6 倍速く、1か所の変更が約 5〜9 倍速い）と Avalonia（幅の変更が約 3〜6 倍速い）との差は、行 L4 で、CSS の結果を変えずに詰める（オーナー決定）。

**進め方（L1 の Grill で決定）:** L1a（`LayoutInput`・長さのすべての種類・min / max・`%`・ボーダー・自動の最小サイズ・キャッシュ・S6b の shrink の不具合、それに CSS の既定値の動き: `align-items: stretch`・`justify-content: flex-start`・`row` / `column`・`nowrap`）、L1b（既定値以外の値: wrap・`justify-content`・`align-*`・`align-self`・gap・baseline・逆向き・`auto` のマージン）の順。既定値の動きを L1a に入れるのは、既定の動きが CSS と合わないと Taffy の XML テストがほとんど通らないため（Issue #80）。Taffy の XML テストは使えるようになった分から通し、L1b で範囲の全件が通る。絶対配置・aspect-ratio・表示しないノードは L2、`flex-wrap: balance`（CSS Flexbox Level 2 の草案）は L6、`overflow` のレイアウトの意味（スクロールする箱の自動の最小サイズは 0、スクロールバーの幅）は V2。

**L3 の方式（L3 の Grill で決定、Issue #129。実装で直した点は Issue #133）:** 長さの残りを CSS どおりに入れる。crates.io の gpui 0.2.2 が固定する Taffy 0.9.0 の `Dimension` は長さ・`%`・`auto` だけで、どれも持たない。Zed が出荷する Taffy 0.13.0 は、`min-content`・`max-content`・`fit-content`・`fit-content(px / %)` を持ち、min / max にも書けるが、`stretch` は持たない（行 L9 で確かめた、`style/compact_length.rs`・`style/mod.rs`）。Taffy 0.15（clone）は、width / height と flex-basis の大きさのキーワードを解く処理（`resolve_sizing_keyword`）を持つので、期待値を作った版として読んで移植した。Taffy 0.15 の min / max は `LengthPercentageAuto` で、キーワードを持たない（L3 の Grill では持つと書いていたが、実装で読んで誤りとわかった）。min / max のキーワードの意味は、Chrome から作った期待値に合わせる。

- **min / max の内容の大きさと `Stretch`:** 入れる。幅では、内容の大きさ（子の内容を測る）と stretch-fit の大きさが、ブロック・フレックス・絶対配置・グリッドのどこでも効く。高さの内容の大きさ（min-content・max-content・fit-content。高さの軸では 3 つが同じ値になる）は、ブロック・フレックス・絶対配置・グリッドのどこでも、その箱を並べた時の中身の高さ（枠の箱の高さ。padding と枠を含む）になる（Issue #1820、Chrome for Testing 160.0.8195.19 で測った）。この中身の高さは、中身から決まる高さ（Blink の intrinsic block size）で、箱自身の高さで中身を詰めたり伸ばしたりはしない。箱の定まった高さか、親が伸ばした高さを使うのは、中の百分率の高さの基準と、1 行の横の flex の行の高さ（伸ばす項目は、その高さに伸びる。CSS Flexbox §9.4 の 8）の 2 つだけである。そのため、縦の flex の項目は伸び縮みさせず、仮の主の大きさ（基準の大きさを最小と最大で丸めた物）を足す。height 10 の縦の flex で、高さ 30 の子は、min-height 0 で縮められても 30 と数え、高さ 30 の子が 2 つなら 60 になる。一方、項目が箱の高さに伸びる横の flex の箱では、keyword の値が箱の高さと同じになる。字だけの箱も、字の匿名の項目が伸びるので同じである。字だけの箱は、Block と絶対配置でも、高さが決まっていればその高さ（height 10 なら 10）になり、決まっていない時だけ字の高さになる。親が伸ばした高さは、Block の字だけの箱には使わない。高さ 100 の横の flex に伸ばされた Block の字だけの項目でも、max-height: min-content は字の高さ（20）になる。百分率の基準も、親が伸ばしていない時は無い（高さ 100 の親の中の、自動の高さの Block や、伸ばさない項目の中の 50% の子は 0）。親が伸ばした項目の高さを内容の keyword の最小や最大が変えても、中の百分率の高さは、伸ばした高さを固定の最小と最大だけで丸めた値で解く（Issue #1911、Chrome for Testing 160.0.8195.19 で測った）。高さ 100 の横の flex に伸ばされ、`max-height: min-content` を持つ項目では、height 50% の子が 50 になり、項目も 50 になる。固定の `max-height: 50px` なら、子は 25 になる。Blink は、子の百分率の基準を中身を並べる前に決め、その時は内容の keyword の制限を見ない（`length_utils.cc` の `ComputeBlockSizeForFragmentInternal`）。Grid の伸ばす項目と、上下の inset を持つ絶対配置の箱でも同じである。項目が縦の flex でも、中の百分率の高さは同じ基準で解く（50% と 10 の子なら、項目は 60 になる）。縦の flex と Grid では、字の匿名の項目の自動の最小の高さと自動の行が字の高さになるので、height 10 でも字の高さ（2 行なら 20）になる。height 10 の横の flex で、高さを書かない項目の中に高さ 30 の子があると、項目は 10 に伸び、値は 10 になる。項目自身に高さ 30 があれば、値は 30 になる。Block で、子の height 50% は箱の 10 に対して 5 になる。値は 5 で、箱は height の 10 のままである。最小の keyword は、最大の高さの中で並べた高さで、最大の keyword は、最大の高さを付けずに並べた高さである（折り返す縦の Flex は、前者では最大で折れ、後者では 1 行になる）。例（どれも幅 200 の Block の中）: 高さ 30 の子を持つ height 10 の箱は、Block・行と列の flex・Grid・絶対配置の子・行の flex の項目・Grid の項目のどれでも 30。字が 2 行（20）の、自動の高さで max-height 5 の箱は 20。高さ 30 の子と padding-top 4・border-bottom 2 を持つ height 10 の Block は 36。height 50%（50）の箱は、中身が 30 なら 50。Grid の 50 の行に伸ばした、高さ 30 の子を持つ項目に `max-height: min-content` を付けると 30。前は「列のフレックスの主軸でだけ内容の高さ、ほかは初期値」としていた。Chrome 159 で作った XML テストの 9 件は、どれも字だけの flex の箱で、字が箱の高さに伸びるので、2 つの形を区別できなかった（9 件は、Chrome 160 で作り直しても同じ数）。足す XML テスト（行 Q36）は、Chrome for Testing の headless shell（取得の要らない、この版の 1 つのファイル）で、gentest の `test_helper.js` と同じ値を読み、同じ形の XML を書く道具で作る。エンジンが同じなら数も同じで、gentest が取得する約 500 MB（Chrome と ChromeDriver）を作る人のだれもが取らずに済む。道具が gentest と同じに読むことは、gentest が作った今の fixture を作り直し、XML が同じになることで確かめる。（作り手の選択。テストの期待値の作り方で、アプリからは見えない。理由は、上のとおり、同じエンジンで同じ数になり、取得が要らないこと）グリッドの項目は、置く時のほか、トラックの大きさを求める時にも制限を解く（Issue #1188 の項目 1）。stretch-fit の大きさは、グリッドの領域から margin を引いた値で、トラックを求める間に領域がまだ決まらない軸では上限なしになる。寄与は、既知の大きさ、最小の寄与、内容の寄与（min-content と max-content）のどれも、解いた制限で挟む。仮想化した並びの行は、まだ制限を解かない（Issue #1188 の項目 5a の後の PR で入れる）。折り返す行と列でも同じ。高さの `Stretch` はどこでも効く。解いた制限は、固定の制限と同じく aspect-ratio でもう一方の軸に移る（Chrome 155 の結果）。制限は親が子を測って解く。子の内容を読むので、固定の大きさでも構造の境界にしない。根は、layout の pass がウィンドウに対して解く。Taffy の XML テストに使うものが 0 件なので、期待値は Chrome から作る（36 件。折り返す行と列、aspect-ratio を持つノードの 6 件は PR #134 のレビューで足した）。Taffy の gentest（ChromeDriver で Chrome for Testing を動かし、HTML を開いて結果を XML に書く道具。clone の `scripts/gentest`）を作業用のフォルダに写し、XylemUI のテストの HTML だけを置いて動かす。HTML と作った XML は `tests/XylemUI.Core.Tests/Fixtures/XylemUI/` に置き、作り方の手順と Chrome の版（試しに作ったときは 155.0.8059.84）を同じフォルダに書く。Flutter は内容の幅に合わせる `IntrinsicWidth` を持つが、推測の layout を 1 回足すので高くつき、最悪で木の深さについて O(N²) になる（API ドキュメント）。XylemUI は内容の幅を 1 回の計算で求める（L4）ので、min / max に内容の大きさを書いても、問い合わせは増えない
- **`FitContent(長さ)` は入れない（実装で決め直した、オーナー決定）:** Chrome 155 は `width`・`max-width`・`flex-basis` の値として受け付けず、宣言ごと捨てる。MDN の互換データでも Chrome と Safari は未対応で、Firefox は設定フラグの後ろにあるだけ。外の正解で確かめられず、Flutter・Avalonia も持たない（`docs/design-decisions.md`）。GPUI は、crates.io の gpui 0.2.2 の Taffy 0.9.0 は持たないが、Zed が出荷する Taffy 0.13.0 は持つ（行 L9 で分かった）。それでも、期待値を確かめる外の正解が無いことは変わらないので、外したままにする（オーナー決定、Issue #139）。Taffy の実装をなぞって期待値を作ると、自分の写しと比べるテストになる
- **`Stretch`:** CSS どおり。Taffy の XML テスト 24 件を基準にする（実装では 14 件が通る。子のマージンが親の辺と接して Chrome が相殺する 4 件は、マージンを相殺しない設計（§3.2）により外した。float を使う 4 件は設計に float が無いので、`overflow` を使う 2 件は行 V2 を待つので外れる）。Avalonia の既定の `HorizontalAlignment.Stretch` と、Flutter の `double.infinity` の幅に当たる、場所いっぱいに広げる意味を、大きさとして書ける
- **`flex-basis: content` は行 V2:** Taffy の XML テストの 2 件（`flex_basis_content_row`・`flex_basis_content_column`）で確かめて入れる。L3 の Grill は、この 2 件が `overflow` も使うので V2 まで通せないとしたが、2 件とも `overflow` を使わない（Taffy の HTML の原本も同じ。V2 の Grill の調べ）。Taffy 0.13.0 には無く、main は主軸の大きさのプロパティを無視して max-content で測る（`style/compact_length.rs` 268・404 行目、`compute/flexbox.rs` 1009〜1013・1089〜1112 行目）
- **受け入れ:** スキップの理由が行 L3 の Taffy の XML テストが 0 件。Chrome から作ったテストが全件通る。L1a・L1b・L2 の場面の指標が、main と順番をそろえて測ってばらつきを超えて遅くならない。定常状態のアロケーション 0

**L2 の方式（L2 の Grill で決定、Issue #120）:** Taffy の XML テスト（Chrome の結果）のうち、L2 の機能だけを使う 204 件を基準にする（実装では 199 件が通る。親が `position: static` で、CSS の基準が親より外の祖先になる 3 件は下の決定により、マージンの相殺を見る 2 件はマージンを相殺しない設計（§3.2）により外した。PR #125、Issue #124）。L2 の機能とほかの行の機能（`overflow` の V2、右から左の P03b1、Grid の P02f、`stretch` などの L3、balance の L6）を両方使う 28 件は、L2 の後もその行を待つ（PR #121 のレビューで、テストの属性を全部数えた）。

- **絶対配置の基準は親:** `Position.Absolute` の子は、いつも親の容器（padding box）を基準に置く。CSS の「最も近い positioned の祖先」はとらない。GPUI の Taffy（0.9.0 も、Zed が出荷する 0.13.0 も `container_size`。0.13.0 は行 L9 で確かめた）、Flutter（`Stack` の中の `Positioned`）、Avalonia（`Canvas`）がそろって親を基準にする。Taffy は 0.15 で、CSS どおり最も近い positioned の祖先を基準にする仕組み（`oof.rs`）に変わった。Taffy の XML テストは、ほとんどの箱が `position: relative` で親が基準になるので、親を基準にしても通る（基準が親より外になる 3 件を除く。上）。大きさと位置の決め方（insets で狭めた containing block、stretch-fit の大きさ、静的な位置）は、テストの期待値を作った Taffy 0.15 に合わせる（オーナー決定、L2 の実装）。祖先を基準にすると、祖先をたどる処理と、基準の祖先が変わったときの無効化が増え、それを要る理由が要件に無い。`Inset` は、絶対配置では基準からの距離、相対配置では layout の後の位置のずれ（ほかの子を動かさない）で、どちらも CSS どおり
- **定まった空きの中の、主軸の大きさが無い Flex の容器（Issue #1333）:** 主軸の大きさは、各項目の「基準の大きさと最小の大きさの大きい方を、padding と枠で下から抑えた値」に、余白を足した和である。負の余白は、項目の外の大きさを padding と枠より下にできる。折り返す横の行は、いちばん大きい項目より小さくならない。max-content で測る時と同じ形で、Chrome for Testing 160.0.8195.19 の結果に合わせた。Taffy 0.15.1 は、余白を足した後の値を padding と枠で抑える（`src/compute/flexbox.rs` 1433〜1438 行目）。Taffy の fixture `intrinsic_sizing_main_size_row_negative_margin_multiple_items` の木を、800 × 600 の箱の中に絶対の位置で置くと、Chrome は 86、Taffy の形は 106 になる。gap が 4 なら 94、折り返す行なら 100 で、縦の容器でも同じ数になる（テスト `LayoutAbsoluteFlexFitTests`）
- **内容から決めた高さで、折り返す行を折らない（Issue #1333）:** 絶対の位置の箱の高さを内容から決めた時（高さも、上下の両方の inset も無い時、内容の大きさのキーワードの時）と、Block の子の高さを、キーワードの最小・最大のために内容から測った時は、その高さを箱の大きさとして渡すが、箱の中の layout には定まった高さとして渡さない（CSS Sizing 3 §4.1）。折り返す縦の Flex は、最大の高さがあればそこで行を折り、無ければ折らない（CSS Flexbox §9.3）。中の百分率の高さも、定まらない高さとして扱う。幅は定まったままにする。shrink-to-fit の幅は、折り返す横の行が行を折る幅だからである。Chrome for Testing 160.0.8195.19 で測った（上の木を折り返す縦にして、自動の高さ・最大 200・上だけの inset・`fit-content` では折らない。高さ 86・上下の inset・最大 50 では、1 つ目の項目の後で折る）。Grid の伸ばさない子と、スクロールする箱の中身は、もともと高さを渡さない。Flex の項目に親が渡す、伸び縮みした後の主の大きさは、内容から決めた高さとは別に扱う（`LayoutInput.KnownHeightIsContentSize` が false）
- **Flex の項目は、伸び縮みした後の大きさで行を折る（Issue #1782）:** 自動の高さの縦の Flex の中の、折り返す縦の項目は、伸び縮みした後の高さが定まらない（CSS Flexbox §9.8）。それでも、その高さで項目の中の行を折る。中の百分率の高さは、定まらない高さとして扱い、自動になる。Chrome と同じ。Blink は、伸び縮みした後の大きさを項目の固定の高さ（fixed block size）として渡し、高さが定まらないことも別の印（initial block size indefinite）で渡す（Chromium main 0d713e4f の `third_party/blink/renderer/core/layout/flex/flex_layout_algorithm.cc` 721〜811 行目の `BuildSpaceForLayout` と 1203〜1212 行目、`constraint_space.h` 451〜458 行目の 4 つ目の場合）。項目の中の行は、その固定の高さで折る（同じファイルの 349〜374 行目の `MainAxisContentExtent` と 1469 行目）。Chrome for Testing 160.0.8195.19 で測った（#1333 の木を、幅 50 の Block の中の、折り返す縦の中に置くと、内は 50 × 86 で 1 つ目の項目の後で折る。内に最大 60 を付けても、外を高さ 200 にしても、外の最大 60 で縮めても、伸び縮みした後の高さで折る。縮めた内の中の 50% の高さは 0 になる）。高さを知らない折り返す縦の Flex は、親が min-content と max-content のどちらで測っても 1 行に並べる。縦は内容の大きさが 1 つだからで（Chrome でも、項目の基準の大きさと自動の最小の大きさは、1 行の高さになる）、行を折るのは最大の高さがある時だけである。横の Flex の項目の高さ（交差の大きさ）は、伸ばした時と高さを書いた時だけ親が決めた高さで、その高さで行を折る。伸ばさない、自動の高さの項目の高さは、項目の内容から決めた高さで、#1333 と同じく折らない（`LayoutInput.KnownHeightIsContentSize`）。Chrome for Testing 160.0.8195.19 で測った（幅 300 の横の中の、幅 50 の折り返す縦に #1333 の 3 つを置くと、`align-items: flex-start` では、行の高さが自動でも 60 でも 1 行で、3 つ目は (0, 80)。`stretch` では 1 つ目の後で折り、3 つ目は (25, -20)）

- **絶対配置の子の中の変更:** 構造の境界にはせず、今の規則（§2.4.1）のまま伝える。親が両軸を決めた子（`left` と `right`、`top` と `bottom` の両方か、`Width` と `Height` がある子）は計算された境界になり、そうでない子の大きさの変化は親へ伝わって親を解き直す。子の大きさが変わると、`right`・`bottom` や揃えで決まる位置も変わるため。Flutter（`Stack` は子の大きさを使う）・Avalonia（`Canvas` は子の `DesiredSize` の変化で配置し直す）と同じ。L2 の実装で測ると、絶対配置の子の中の変更は Flutter の約 5 倍（10.3 µs と 2.0 µs。Avalonia 4.2 µs、Taffy 0.9.0 19.5 µs。当時の Flutter は 3.38.5 で、整数の µs で測っていた）で、差は子 1 つあたりの置き直しの費用だった（`docs/benchmarks/l2-layout.md`）。行 L7 で、clean で前回と同じ入力（容器の大きさ、border、2 つの静的な位置）を受ける子は、スタイルの解決もキャッシュの問い合わせもせずに、前回の大きさと位置を使うことにした（L7 の Grill、Issue #137）。子のスタイルと部分木は、変われば子に印が付くので、ほかに読むものは無い。前回の実行が子の内容を測っていたなら、測るときと同じく、内容を読んだ印を付け直す。Flutter の `RenderObject.layout`（`object.dart`、clean で制約が同じ子は `if (!_needsLayout && constraints == _constraints)` で戻る）と、Avalonia の `Layoutable.Arrange`（`Layoutable.cs`、`!IsArrangeValid || _previousArrange != rect` のときだけ配置する）と同じ考え方で、どちらも親は子をすべてたどる。絶対配置の子を境界にして、親は配置だけをやり直す案は採らない（`docs/design-decisions.md`）
- **表示しないノード:** `LayoutStyle.Hidden` は、アルゴリズムとは別のフラグ（Avalonia の `IsVisible` と同じ）。意味は CSS の `display: none` で、ノードと部分木は layout されず、場所を取らず、矩形は 0。表示に戻すと、元のアルゴリズムで layout する。切り替えは `SetStyle` なので、ノードと親に印が付く。表示するかどうかと layout の方式は、別々の Signal につなぐ別々の性質なので、方式の 1 つにしない（D3 の Grill、Issue #441）。保持する木の Avalonia（`IsVisible`、`src/Avalonia.Base/Layout/Layoutable.cs` 546・622〜624 行目）と Flutter（`Offstage`）も、表示を layout の部品と別に持つ。GPUI は `display` に `None` をまとめる（`crates/gpui/src/styled.rs` 59〜62 行目）が、スタイルをフレームごとに作り直すので、前の方式を保つ必要が無い。場所を取ったまま描かない形（CSS の `visibility: hidden`、GPUI の `Visibility::Hidden`、`style.rs` 339〜346 行目）は、別の性質 `Visibility`（`Visible`・`Hidden`）で持つ（行 L13、Issue #867。Grill の 4 巡目でオーナーが決定、Issue #868）。API は `.Visibility(Visibility.Hidden)` と、Signal を取る形である。`Visibility.Hidden` のノードは layout され、大きさも兄弟の位置も変わらない。ノードと部分木は描かれず、ポインタは後ろのノードに届き、フォーカスを受けず、Tab は飛ばし、a11y の木と `SelectionArea` の選択にも入らない。部分木の中でフォーカスを持つノードはフォーカスを失う（§7「外れた・隠れた・無効になった」）。子孫を `Visible` にしても見えない（GPUI と同じ: `crates/gpui/src/elements/div.rs` 2535 行目で、子を描く前に戻る。GPUI は、その前の 2533 行目でホバーのグループの処理だけは登録する。XylemUI は部分木のヒットをすべてやめるので、そこは違う。CSS は子孫が見せ直せる。Issue #867 の Grill でオーナーが決定）。隠れたノードが持つポインターのキャプチャと、隠れたノードを基準にしたポップアップは、場所を取らない `Hidden` と同じ扱いで、何もしない（同じ Grill）。印は `LayoutStyle` に置かず、入力の部分（`NodeInput`）に置くので、切り替えは layout を走らせず、描き直しの印だけを付ける。`UiNode.HidesSubtree` が 2 つの形（場所を取らない `Hidden` と、場所を取る `Visibility.Hidden`）をまとめて答える。Flutter の `Offstage` も場所を取らず、描画もヒットテストもしないが、子の layout は続ける（API ドキュメント: "lays the child out as if it was in the tree" "without painting anything" "without taking any room in the parent"）。`Hidden` は部分木ごと layout しない。L2 が決めるのは layout の意味だけで、描画とヒットテストで `Hidden` の部分木を飛ばすのは、木を描画とヒットテストに通す行 V1 で入れる（今は木を描画もヒットテストもしない）
- **aspect-ratio:** CSS どおり（自動の大きさの軸を、もう一方の軸と比から決める。min / max と自動の最小サイズにも効く）。Flutter の `AspectRatio` はウィジェットで、制約の中で最大の大きさを取るので、意味が違う
- **`flex-wrap: balance` は行 L6:** CSS Flexbox Level 2 の草案で、Chrome は実験的な実装。Flutter（`Wrap`）・Avalonia（`WrapPanel`）・GPUI（Taffy の `FlexWrap` は、0.9.0 も Zed が出荷する 0.13.0 も NoWrap・Wrap・WrapReverse だけ）のどれも持たない。Taffy は 0.14.0 から持つ（`flexbox_balance` の機能、CHANGELOG の #1105）が、GPUI はその版を使っていない。草案のうちに入れると、仕様が変わったときに作り直す
- **受け入れ:** スキップの理由が行 L2 の Taffy の XML テストが 0 件になる（L2 の機能だけを使う 204 件が通り、ほかの行も待つ 28 件は理由がその行になる）。`Hidden` を切り替えたときの再 layout（部分木の矩形が 0 になり、兄弟が詰まる。表示に戻すと元に戻る）のテスト。L1a・L1b の場面の指標（最初の layout・1 か所の変更・内容の変更・幅の変更）が、main と順番をそろえて測ってばらつきを超えて遅くならない。定常状態のアロケーション 0（絶対配置の子と表示しないノードを含む木で）。比較に、絶対配置の子の中の変更の場面を足し、Flutter（`Stack`）・Avalonia（`Canvas`）・GPUI（Taffy 0.9.0）でも測る（GPUI は PR #125 のオーナーの指摘で足した）

**高さの倍率（行 L14。Grill の 1 巡目の 4 つの問いと、その後の 2 つの問いを、2026-12-12 にオーナーがすべて推奨のとおりに決定。Issue #1281 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7650265980 と https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7650422289 ）:** `LayoutStyle.HeightFactor` は、ノードの中身から求めた高さに掛ける倍率である（Flutter 3.47.8 の `Align(heightFactor:)`、`packages/flutter/lib/src/rendering/shifted_box.dart` 478〜489 行目）。行 B3 の Expander と Accordion が、開け閉めの高さを動かすのに使う（§13.1「入れ物の組」）。

- **値:** 0〜1 で、既定は 1。1 は何も変えず、0 は高さを 0 にする。倍率を掛けた高さも、自分の padding と border の和より小さくならない（CSS の箱の規則で、どの親の中でも同じ。列の flex の項目の下限 `LayoutEngine.Flex.cs` と Block の `AtLeast(inset)` に揃える）。padding 10・border 5 の箱は、倍率 0 で 30 になる（#1300 のレビューから出た問い Q2 の (a)。Issue #1281 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7653538267 ）。0 まで閉じる部品（Expander）は、padding を倍率を持つ箱の内側の箱に置く。Flutter の `Expansible` も、`ClipRect(Align(heightFactor:, child:))` とし、余白は `Align` の内側に置く（`widgets/expansible.dart` 465〜467 行目）。範囲の外と NaN は、スタイルを作る時（`init`）に `ArgumentOutOfRangeException` を投げる（1 巡目の 2）。Flutter は 0 以上で上限が無く、1 より大きいと広がる（同じファイル 405〜406 行目の assert）が、使う部品は縮めるだけなので上限を置いた
- **高さだけ:** 幅の倍率（Flutter の `widthFactor`）は持たない。要る部品が出たら、その行で足す（1 巡目の 1）
- **掛かる高さ（2 つ目の問い B と、#1300 のレビューから出た問い Q1 で決定）:** 倍率が掛かるのは、中身から求めた高さだけである。算法は、親が渡した高さだけを無いものとし、自分の `MinHeight`・`MaxHeight` は残して、高さが auto の時と同じに中身を並べる。その高さに倍率を掛けてから、もう一度自分の `MinHeight`・`MaxHeight` で挟む。自分の決まった高さと、親が渡した高さは、倍率に勝つ。親が高さを渡すのは、列の flex が測った高さを渡す時、行の stretch、高さの決まった親である。Flutter は、子を `constraints.loosen()` で layout し、`constraints.constrain(子の高さ × 倍率)` を自分の大きさにする（同じファイル 483〜489 行目）。外の最小・最大・決まった高さが、倍率の後で勝つ。`loosen()` は最小だけを 0 にし、最大は残す（`packages/flutter/lib/src/rendering/box.dart` 215〜218 行目）。XylemUI は最大を Flutter と同じく残し、最小も残す。倍率 1 の道は最小を残すので、t が 1 に近づくと倍率 1 の結果に途切れずつながる（Q1 の (a)。Issue #1281 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1281#issuecomment-7653122044 ）。たとえば `MaxHeight` が 50 で中身が 300 の本体は、50 × t の高さで最後まで開く。この形だと、列の flex が子を測った高さと、その高さを渡して layout した高さが一致し、倍率は 1 回だけ掛かる。算法の結果に毎回掛ける形（行 B3 の設計の PR #1091 の試作、`spike/1089-b3-measure`）は、列の flex が測った高さ（中身 × 倍率）を渡した layout で、もう一度掛けて中身 × 倍率² にした（`docs/design-decisions.md`「高さの倍率（行 L14）」）
- **問い B から決まること:** 次の 4 つは、問い B の決定と §3.2 の今の規則から出る結果で、新しく選んだことではない。(1) 「自分の決まった高さ」は、§3.2 の長さの規則で高さが確定する時を指す。px、確定した高さに対する `%`、aspect-ratio で幅から決まる高さ（幅は自分のスタイルの幅か、Block の親が伸ばして渡した幅のような、親が渡した幅）、使える高さが確定している時の `Stretch` である。不定の高さに対する `%` と、使える高さの無い `Stretch` は、CSS と同じく auto として扱うので、中身から求めた高さになり、倍率が掛かる（CSS 2.2 §10.5: "If the height of the containing block is not specified explicitly (i.e., it depends on content height), and this element is not absolutely positioned, the used height is calculated as if 'auto' was specified."。CSS Box Sizing Level 3（WD 2026-09-04）§4.2: "in this example the container’s height is indefinite, which would cause a percentage height on the child to behave as auto, so height: stretch behaves as auto as well."）。(2) 中身を高さ auto の時と同じに並べるので、子の `%` の高さは、§3.2 の `%` の規則（親のその軸が不定なら auto）で auto になる。(3) 挟む時に min と max がぶつかれば、§3.2 の min / max の規則のとおり min が勝つ。(4) 倍率は高さにしか掛からない（1 巡目の 1）。そのため、幅だけを求める実行（`RequestedAxis.Horizontal`）は倍率を見ずに走る
- **測る時:** 測るだけの実行も同じ規則で掛ける。親が min-content と max-content で測る高さにも掛かる（1 巡目の 3。Flutter の `computeMinIntrinsicHeight`・`computeMaxIntrinsicHeight`、同じファイル 449〜455 行目）。Viewbox は中身を測った大きさに合わせるので、倍率を持つ中身は、掛けた後の高さで収まる
- **切らない:** 倍率は中身を切り取らない。子は算法が置いたままで、箱の上に揃い、小さくした箱の下へはみ出す。開く時は、中身が上から現れる。切り取るのは使う側で、Expander は中身を包む箱に、今の `Overflow.Clip`（`ClipsChildren`）を付ける（1 巡目の 4）。Flutter の `Expansible` も、`ClipRect` で `Align(heightFactor:)` を包む（`packages/flutter/lib/src/widgets/expansible.dart` 465〜467 行目）。Flutter の `Align` は既定で中身を中央に揃えるが、揃える位置の性質は持たない。親が高さを渡す時（行の stretch など）は、倍率 1 では中身がその高さの中で並び、1 未満では高さ auto として並ぶので、t = 1 の所で `%` の高さの子や `FlexGrow` の子が動きうる。Expander は列の中で測った高さを渡されるので、これは起きない
- **API:** internal だけで、公開のメソッドは持たない。使うのは Primitives の部品である（2 つ目の問い A で決定）。`UiTree.SetHeightFactor(node, factor)` で書くか、internal の `NodeProperties.HeightFactor` を `Bind` でシグナルにつなぐ。違う値なら `SetStyle` と同じく、ノードと親に layout の印を付ける。同じ値なら何もしないのは、今の `UiTree` の性質の書き手（`SetOpacity` など）と同じである。Avalonia 12.1.4 と WinUI（3f2cbed）は倍率を持たない。Avalonia の `Expander` は `ContentTransition` で中身を動かし（`src/Avalonia.Controls/Expander.cs` 221〜237 行目）、WinUI の Expander は中身の `TranslateY` を動かして切り抜く（`controls/dev/Expander/Expander.xaml` 42・71・113〜114 行目）
- **受け入れ:** 上の各項目のテスト（0・1・途中の値、padding と border を持つ箱の 0 がその和になること、測る時、切らないこと、上に揃うこと、例外、自分の制限と親が渡す高さ、自分の制限の中で中身を並べ t = 0.999 と 1 で子が動かないこと、aspect-ratio の高さ、子の `%` の高さが auto になること、列の中で 1 回だけ掛かること）。毎フレーム倍率を動かす場面で、段ごとの時間を測り、定常状態の割り当てが 0。main の layout の場面が、main と交互に測って遅くならない

**L1b の受け入れ（L1b の Grill で決定、Issue #88）:** L1a の比較に wrap の場面（1 万個の 10 × 10 の箱を、幅の決まった容器で折り返す。Flutter `Wrap`、Avalonia `WrapPanel`、GPUI の Taffy 0.9.0 の `flex-wrap`）を足す。wrap の場面の受け入れは L1a と同じ 3 つで、GPUI のレイアウト（Taffy 0.9.0、同じ CSS の意味で比べられる相手）よりばらつきを超えて遅くない、幅の変更が 2.0 ms の内側、定常状態のアロケーション 0。wrap の場面は L1a に無いので、L1a からの変化は比べない。L1a の 3 つの場面は、L1a のコミットと交互に測って悪くならないこと。L1b では 1 か所の変更の 4 つの項目が 4〜8 % 遅くなり、オーナーの判断で受け入れて行 L4 に回した（PR #91、`docs/benchmarks/l1b-layout.md`）。Flutter と Avalonia との差は行 L4。`safe` / `unsafe` は Flutter・Avalonia・Taffy 0.9.0 に無い（0.9.0 の `AlignItems` は Start・End・FlexStart・FlexEnd・Center・Baseline・Stretch）が、CSS どおりの意味にそろえる L1 の決定に従って入れる。Zed が出荷する Taffy 0.13.0 は持つ（`AlignmentSafety`、行 L9 で確かめた）。

**L4 の方式（L4 の Grill で決定、Issue #97）:** CSS の結果を変えずに、計算の回数と、1 つの子の変更で親の flex を解き直す費用を減らす。L1a の場面の葉 1 つの計算は、S6b の意味で 4 回（幅の max-content を、交差軸の空間だけ違えて 2 回、高さ、本番）、CSS の既定で 9 回（幅を交差軸の 3 つの状況 × min / max の 6 回、高さを 2 回、本番）だった。

- **内容の幅（Chromium の方式）:** ノードの内容の幅の最小と最大を、1 回の計算で求める（Chromium の `ComputeMinMaxSizes`）。葉は `IntrinsicWidthsFunc` が返す。テキストは整形の結果から、最長の語の幅と 1 行の幅を一度に出せる。Block と Flex は、子の内容の幅から自分の内容の幅を 1 回の走査で求める。結果は、交差軸の大きさに依存しない限りノードに 1 つだけ持ち（Chromium の `intrinsic_logical_widths_`）、ノードが dirty になったら捨てる。依存すると計測関数か子が申告したときだけ、決まった高さごとに持つ（Chromium の `min_max_sizes_cache_`）。行の flex の基準の大きさ（max-content）と自動の最小サイズ（min-content）、Block の内容に基づく幅、`MinContent` / `MaxContent` / `FitContent` の幅は、ここから読む。高さ（列の主軸など）は今までどおり計測と layout で求める（Chromium もブロック方向は `Layout`）。計測関数は、今の `MeasureFunc`（大きさとベースライン）と、内容の幅の `IntrinsicWidthsFunc` の 2 つに分ける。1 つの関数が 2 つの意味の結果を返さないため
- **2 乗にならない理由:** Flutter の内容の大きさの問い合わせは、(種類, 交差軸の大きさ) をキーにしたキャッシュ（`box.dart` の `_cachedIntrinsicDimensions`）で、入れ子の各段が違う大きさで問い合わせると計算し直す。`IntrinsicWidth` の試しの layout と合わせて、深い木で 2 乗になりうる（`proxy_box.dart`）。L1 の Grill はこれを理由に、制約の方式として却下した。依存しない限り 1 つだけ持つ方式は、1 回の変更で各ノードを 1 回だけ計算する
- **1 か所の変更:** Flutter と Chromium と同じく、親の flex を解き直す。変わっていない子の確認を安くする。Flutter は、clean で制約が同じ子から早期に戻る（`object.dart` の `layout`、double 4 つの比較）。XylemUI は次の 3 つで、問い合わせの費用と回数を減らした（Issue #101）。(1) 保存したキーと今の入力を、キーを作らずに直接比べる。(2) `%` を使わないスタイルは、設定したときに長さを px に解いてノードに持つ（`LayoutState.Box`。どの親の下でも同じ値なので）。(3) 項目の基準の大きさと内容に基づく最小（CSS Flexbox §9.2.3、§4.5）は、前回の容器の実行の結果を、項目の計測のキャッシュに持つ（`FlexBaseMemo`。測るだけの実行と layout の実行で 1 つずつ。容器は 1 回の pass で両方を違う入力で受けるので、1 つでは互いに上書きし合った）。手順が読む容器の値（スタイルの版、交差軸の大きさと空間、内容を測るときの主軸の種類、項目が `%` か内容のキーワードを使うときだけ主軸の大きさ、項目が `%` を使うときは内容の箱の幅。行の幅は、決まっていても確定していないことがあり、そのときは主軸の大きさに入らない。PR #103 のレビュー）が同じなら、項目に問い合わせずに使い、前回内容を読んでいたなら読んだ印を付け直す。項目を dirty にすると計測のキャッシュと一緒に捨てる。Chromium と Flutter は、親の側で項目の途中の結果を持たない（オーナー決定、L4 の Grill の Q6）。子の大きさが変わらなかったときに親を解き直さない仕組みは、測っている場面（幅が変わる）に効かないので L4 では入れず、D4 で Avalonia の方式として取り入れて行 L5 に回した（§3.1）
- **計測のキャッシュ:** 数を 9 から 4 にする（オーナー決定、L4 で決め直した）。内容の幅で、葉の幅の計測がキャッシュを通らなくなったので、4 で計算の回数が変わらない（L1a の 4 つの場面とも同じ回数）。1 ノードが 760 から 360 バイト、10,101 ノードの木で 12.5 から 5.9 MB（基準の大きさの引き継ぎを足して 456 バイト、7.5 MB）。2 では幅の変更が 3 倍遅くなった。初めて保存するときに確保する案（Chromium の `measure_cache_`）は、この場面で測られるノードが 10,100 あり 7.8 MB にしか減らず、間接参照と layout の中での確保で最初の layout が 15〜48 % 遅くなったので採らない。測られないノードが多い木を測る場面ができたら決め直す
- **受け入れ:** 指標（最初の layout・1か所の変更・幅の変更、L1a の 3 つの場面と wrap の場面）ごとに、Flutter・Avalonia・GPUI のうち最も速いものと、ばらつきの中で同等を目標にする。届かない指標は、CSS の手順で避けられない計算の回数と 1 回の費用で説明できるときだけ受け入れる（オーナー決定）。Flutter の `Row` は自動の最小サイズも shrink も持たないので、同じ計算をしていない。L1a と L1b の受け入れ（GPUI より遅くない、幅の変更が 2.0 ms の内側、定常状態のアロケーション 0）は保つ

**containment（行 L11。2026-12-26 にオーナーが問いのフォームで決定、Issue #2009）:** CSS Containment Module Level 2 の size・inline-size・layout の containment を入れる。手で置く layout の境界は、これだけにする（§2.4「境界判定は開発者が手動でセットするフラグではなく」）。中身を無いものとして測るので、印を付けても結果は CSS のとおりで、宣言が結果を狂わせない。

- **API（決定（問い 1））:** `.Contain(Containment.Size | Containment.Layout)` のように、組み合わせる印で書く。印は `Size`（両軸）・`InlineSize`（幅だけ）・`Layout` の 3 つで、既定は `Containment.None`。`Size` と `InlineSize` を両方書くと `Size` と同じになる。`style` と `paint` の containment は入れない（問い 1 の決定から導いた）。`style` は数える値（CSS のカウンター）だけに効き、XylemUI はそれを持たない。`paint` の切り取りは `Overflow.Clip` が持つ。退けた案は、size と layout をまとめた 1 つの `.Contain()` で、layout だけや幅だけの containment を書けなくなる。CSS と Taffy は、種類ごとの印を持つ（Taffy の `style/mod.rs` 540〜597 行目の `Contain(u8)`、Blink の `layout_object.h` 695〜710 行目）
- **中身の代わりの大きさ（決定（問い 2））:** `.ContainIntrinsicSize(width, height)` で、size の containment を持つ軸の、中身の大きさの代わりを決まった長さで書く（CSS の `contain-intrinsic-size`）。引数は論理ピクセルの長さか、null（CSS の `none`、中身の大きさは 0）である（決定、2026-12-26、[Issue #2009 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2009#issuecomment-8086979412)。退けた案は、長さだけを書く形。CSS の `contain-intrinsic-size` は軸ごとに `none` を書ける（`contain-intrinsic-width` と `contain-intrinsic-height`））。size の containment を持たない軸では効かない。`auto <長さ>`（前に並べた大きさを覚える形）は入れない。Blink がそれを使うのは、描くのを飛ばしている時（content-visibility の表示の鍵か view transition）だけで（`layout_box.cc` の `OverrideIntrinsicContentInlineSize`、1182〜1213 行目、1194〜1196 行目）、XylemUI にはその形が無いので、長さと同じになる
- **size の containment:** 箱の中身の大きさ（min-content・max-content と、自動の大きさが中身で決まる時の大きさ）を、子も文字も測る関数も無いものとして求める。値は、中身の代わりの大きさ（無ければ 0）に padding と枠を足したものである。親はこの値を読み、子を測らない。flex の項目の自動の最小の大きさも、この値から決まる。Grid の容器は、項目が無いものとしてトラックを求める。決まった大きさの明示したトラックは残る。箱の大きさが決まった後は、子をその中で普通に並べる。はみ出した子は、はみ出したままである。`InlineSize` は、幅にだけこれを使う。高さは、決まった幅で中身を並べた高さになる
- **layout の containment:** 箱は baseline を持たない。親が baseline で揃える時は、baseline の無い箱として扱う（Taffy の `suppresses_baseline`。`compute/flexbox.rs` 342 行目、`compute/grid/mod.rs` 903 行目、`compute/block.rs` 470 行目）。箱の中のはみ出しは、祖先のスクロールの範囲に入れない。祖先には箱の枠の箱だけを寄与する（同 `compute/common/scrollable_overflow.rs` 34 行目の `contains_scrollable_overflow`）。独立した formatting context を作る効き目と、絶対配置の基準になる効き目は、XylemUI ではもう成り立っている（マージンの相殺と float を持たず、絶対配置の基準はいつも親）
- **境界:** `Size` と `Layout` の両方を持つ箱は、いつも構造の境界になる（§2.4.1）。中の変更は、その箱を前の入力で並べ直すだけで止まる。親が箱の中身を読んでいても、読んだのは中身の代わりの大きさなので、変わらない。Blink も、layout と size の containment を両方持つ箱を再 layout の境界にする（`layout_object.cc` の `ObjectIsRelayoutBoundary`、1548〜1551 行目）。ただし Blink は、flex と Grid の項目を、containment があっても境界にしない（同 1530〜1540 行目。項目の大きさを容器が上書きして持つため）。XylemUI は、項目の大きさを入力として持つので、項目も境界にする。L11 の目的が、親が中身を読む決まった大きさの flex の子を境界にすることだからである。`InlineSize` だけ、または `Layout` だけの箱は、境界にしない（高さが中身で変わる）
- **確かめ方:** 期待値は Chrome for Testing 160 で作る（L3 と同じ）。XML の fixture の道具（`GenerateHeadless.ps1`）が `contain` と `contain-intrinsic-size` を読み、テストの読み手もこれを読む。境界は、中を変えた時に並べ直すノードの数で確かめる
- **測ること:** 親が中身を読む、決まった大きさの flex の子の中の 1 か所の変更を、`contain` の有無で比べる（NativeAOT）

テキストノードは4章の`MeasureText`をBlock/Flexの葉ノードとして利用する。スクロールする箱は、CSS の `overflow` の意味で扱う（§3.4.1「スクロールする箱」、V2 の Grill）。

**Width-for-Height問題とテキスト計測キャッシュ**: Flexboxのmin-content/max-content計算では、幅が確定する前に複数回サイズ計測が走りうる。テキストは「幅が決まるまで高さが確定しない」強い非線形性を持つため、`MeasureText`（§4.3、BiDi解析+HarfBuzzシェーピングを含む）が同一フレーム内で複数回呼ばれるとボトルネックになる。これを避けるため、シェーピング結果と改行位置計算を分離した2段階キャッシュにする。

```csharp
internal sealed class ShapedTextCache
{
    public bool Valid;                             // 内容かスタイルが変わると false。配列は残して使い回す
    public ShapingResult? Result;                  // §4.1 Pass1。幅に依存しない。空の内容では null
    public float MinWidth, MaxWidth;               // 内容の幅
    public LineMetrics EmptyLine;                  // 空の内容の 1 行
}

internal sealed class LineBreakCache
{
    // §4.1。幅ごとに 4 つまで。超えたら、確定した幅の項目を除いて最も古いものを上書きする（下の「文字の葉」）
    private LineBreakEntry?[] _entries;            // 初めて使うときに作り、使い回す
    private Widths _widths;                        // 鍵（InlineArray(4)）。MinContent は最小の内容の幅に、
                                                   // 最大の内容の幅以上と MaxContent は +∞ に置き換えてから引く
    private Stamps _used;                          // 最後に使った時（最も古いものを探す）
    private Sizes _sizes;                          // 行が作る大きさと最初のベースライン（MeasureResult）
    public int Committed = -1;                     // layout の確定で使った項目。-1 は無し
}

internal sealed class LineBreakEntry
{
    public float Width;
    public readonly LineBreakResult Lines = new(); // Pass1
    public readonly LineLayoutResult Layout = new(); // Pass2
}
```

テキスト内容が変わった場合は`ShapedTextCache`ごと無効化、幅制約だけが変わった場合は`LineBreakCache`のみ再計算する。`MeasureText`（§4.3）は Signal を読まない。入力は UiNode に既に書き込まれたテキスト（`TextLeaf.Buffer` の `ReadOnlySpan<char>`）と `TextStyle`。

**文字の葉（V1a の Grill でオーナーが決定、Issue #296）:** 文字の葉は、上の 2 段のキャッシュを持ち、T1 の整形と折り返し（§4.1）で自分を測る葉である。

```csharp
public readonly record struct TextStyle(
    FontRequest Font,       // §4.5
    float Size,             // 論理ピクセルの em の大きさ。有限で 0 より大きい
    TextLanguage Language,  // 漢字の字形とフォールバックを選ぶ（§4.5）
    float LineHeight,       // 行の高さの倍率（大きさに掛ける）。NaN はフォントの値。指定するなら有限で 0 より大きい
    Color? Color = null);   // 行 T15。null は祖先の解いた文字の色を受け継ぐ（§5.0「文字の色」）

// 行 T15。葉の layout が読む鍵。TextStyle から色を除いた欄
internal readonly record struct TextStyleKey(FontRequest Font, float Size, TextLanguage Language, float LineHeight)
{
    public static TextStyleKey Of(in TextStyle style);
    public static bool Same(in TextStyleKey a, in TextStyleKey b);   // 欄ごとに比べる。NaN は NaN と等しい
    public static TextStyleChange Compare(in TextStyleKey key, Color? color, in TextStyle style);  // Same・PaintOnly・Layout
}

internal sealed class TextContext          // UI スレッドに 1 つ。各 UiTree に渡す
{
    public TextContext(IFontProvider fonts);
    // TextShaper と LineBreaker を持つ。フォントは IFontProvider が持ち、開いたままにする（§4.5）
}

internal sealed class TextLeaf             // 文字の葉だけが持つ。ほかのノードの UiNode.Text は null
{
    public char[]? Buffer;                 // SetContent が写す。使い回し、足りないときだけ広げる。空の葉は null
    public int Length;                     // UTF-16 コード単位
    public TextStyleKey Style { get; }     // 行 T15。layout と描画が読む鍵。色は持たない
    public Color? Color { get; set; }      // 葉の自分の色。null は祖先の解いた文字の色（§5.0「文字の色」）
    public ShapedTextCache? Shaped;        // 初めて測るときに作る
    public LineBreakCache? LineBreaks;     // 同上
    public bool SetContent(ReadOnlySpan<char> text);  // 写して、内容が変わったら 2 段のキャッシュを捨てて true を返す
    public bool SetStyle(TextStyleKey style);         // 鍵だけを置き、色は残す。鍵が変わったら 2 段のキャッシュを捨てて true を返す
    public TextStyleChange SetStyle(in TextStyle style);  // 鍵と色を置く。鍵が変われば Layout、色だけなら PaintOnly
}

// UiTree（internal）
public UiTree(TextContext? text = null);
public NodeHandle CreateTextNode(LayoutStyle style, TextStyle textStyle);   // TextContext の無い木では InvalidOperationException
public void SetText(NodeHandle node, ReadOnlySpan<char> text);             // SetContent が true なら layout の dirty にする。文字の葉でなければ InvalidOperationException
public void SetTextStyle(NodeHandle node, TextStyle style);
internal TextStyle TextStyleOf(NodeHandle node);                          // 行 T15。鍵の欄に TextLeaf.Color を添えて返す
```

- **`TextStyle` の欄（V1a、D3 で改めた）:** フォントの指定・大きさ・言語・行の高さの倍率を持つ。V1a では色を持たせなかった。色は描画の状態で、`TextLeaf.Color` に持ち、持たない文字の葉は祖先の `NodeVisual.Foreground` を受け継ぐ（§5.0「描画の段とフレームの駆動」、V1b・V1c）。比べた 3 つは、色も同じ型に入れる（Flutter 3.47.8 の `TextStyle.color`、`text_style.dart` 544 行目。Avalonia 12.1.4 の `TextRunProperties.ForegroundBrush`、`TextRunProperties.cs` 35 行目。GPUI（zed v1.25.3）の `TextStyle.color`、`style.rs` 438〜440 行目）。**決め直し（D3 の Grill、Issue #441）:** 公開の `TextStyle` に `Color?`（null は受け継ぐ）を足す。比べた 3 つと形を揃え、色を持つ公開の `SpanStyle`（§4.8）とも揃える。中では、layout の鍵（今の欄）と色に分けて持ち、`SetTextStyle` は鍵が変われば layout の印を、色だけが変われば描画の印（`ChangeKind.Color`）を付ける。色だけの変更で layout をし直さないのは、比べた相手より良い。Avalonia の `TextBlock` は前景を変えると整形と測り直しをし（`src/Avalonia.Controls/TextBlock.cs` 948〜950 行目）、Flutter は描画の印だけを付けるが、描くときに段落を同じ幅で組み直す（`painting/text_painter.dart` 1335〜1348 行目）。前に挙げた理由（欄ごとの比べの費用）は測っていなかった。行 T15 で入れ、比べの費用を測る。 1 つの文章の中の範囲ごとのスタイルは、行 D9 で決める。`ShapingResult.Shape` は run の並びを受け取るので、範囲ごとのフォントは後から足せる。`Size` と `LineHeight` が範囲の外なら、`CreateTextNode` と `SetTextStyle` が `ArgumentOutOfRangeException` を投げる。フォント・大きさ・行の高さは、行 TS1 から祖先の容器から受け継ぐ（下の「容器が渡す文字のスタイル」）。行 TS1 は行 T15 の前に入れる（Issue #960 の Grill でオーナーが決定）
  - **行 T15 の形（Issue #979 の Grill でオーナーが決定）:**
    - **公開の形:** `Color? Color = null` を最後の省ける引数に足す（`record struct TextStyle(FontRequest Font, float Size, TextLanguage Language, float LineHeight, Color? Color = null)`）。`new TextStyle(f, s, l, lh)` と `with` は今のまま使える
    - **中の持ち方:** 文字の葉は、書体・大きさ・言語・行の高さだけを持つ internal の layout の鍵の型を持つ。公開の `TextStyle.Color` は、今の `TextLeaf.Color` に入る。葉の色を書く口（`TextStyle` を丸ごと置く `SetTextStyle`、文字の葉の `Foreground` が呼ぶ `SetTextColor`）は、どれも同じ `TextLeaf.Color` に書くので、後に書いた値が効く（`SetTextStyle` の `Color` が null なら、色を一度も書いていない葉と同じく、祖先の `Foreground` を受け継ぐ）。`TextLayout.SetStyle` に色だけが違うスタイルを渡した時も、鍵が同じなので、整形と折り返しのキャッシュを捨てない。行 TS1 の `InheritedTextStyle.Resolve` は鍵の型を返し、色は今のまま文字のスタイルの受け継ぎに入れない（下の「容器が渡す文字のスタイル」）。公開の型の等しさは変えない。GPUI も、型は色を持ち、行のレイアウトのキャッシュの鍵からは色を外す（`crates/gpui/src/text_system/line_layout.rs`）。葉のスタイルを読む中の口（`UiTree.TextStyleOf`）は、鍵の欄に `TextLeaf.Color` を添えた公開の `TextStyle` を返すので、読んだ値を `with` で一部だけ変えて書き戻しても色は消えない
    - **描く関数:** 公開の型で `TextStyle` を受け取るのは `TextLayout` だけである（`UiTree` と `TextLeaf` は internal）。色を取らない `DrawingContext.DrawText(TextLayout layout, float x, float y)` を足し、スタイルの色で描く。色が null なら、描く関数のノードの解いた文字の色（祖先の `Foreground` と疑似状態、§5.0「文字の色」）で描く。描く関数のノードが文字の葉で、葉が自分の色（`TextLeaf.Color`、文字の葉の `Foreground` が書く）を持つなら、その色で描く。葉の自分の文字を描く色と同じ順である（§5.0「文字の色」）。色を取る今の `DrawText(layout, x, y, color)` は、上書きとして残す。Avalonia の `TextLayout` は構築子で `foreground` を取り（`src/Avalonia.Base/Media/TextFormatting/TextLayout.cs` 45 行目）、GPUI は文字の run が色を持つ
    - **比べ方:** 実装の PR が、3 つの形（今の `==`、鍵の `==` と色の `==` の 2 回、一度の比べで変更の種類を返す形）を BenchmarkDotNet で測ってから決める。測るのは、同じ値、色だけの変更、書体の変更で、行 TS1 の 1 万個の葉の場面（`text-style`）も前後で流す。実装の PR が測り、一度の比べ（`TextStyleKey.Compare`）に決めた。NativeAOT では、欄を直に比べる形が今の `==` の 0.62〜0.86 倍の時間で、鍵を作って生成された `==` で比べる形は 2.4〜3.3 倍かかった。速さを決めたのは比べる回数でなく、欄を直に比べることである。割り当ては 0 バイトだった（`docs/benchmarks/t15-text-style-color.md`）
- **容器が渡す文字のスタイル（行 TS1、Issue #960 の Grill でオーナーが決定）:** 公開の口と優先の順は §2.13「容器が渡す文字のスタイル」に書く
  - **受け継ぐ欄:** フォント全体（ファミリー・太さ・傾き・幅）、大きさ、行の高さ、OS の文字の大きさで伸ばすか（`TextScaling`）とその上限（`MaxTextScale`。どちらも行 AX11、§4.17）。色は `NodeVisual.Foreground` のまま（§5.0「文字の色」）、言語は Reactive Context のロケールのまま（§4.11「文字の既定の言語」）で、この受け継ぎには入れない
  - **容器の持ち方:** 文字のスタイルを付けた容器は、欄の一部だけを持つスタイルと、どの欄を持つかの印（欄ごとに 1 ビット）を持つ。付けた容器にだけ作り、付けない箱は何も払わない（§2.5、上の「文字の葉の状態は参照 1 つ」と同じ考え）。文字の葉は、自分で付けた欄の印と、自分で付けた行の高さの論理画素の値を持つ
  - **解く時:** 解いて書くのは、フォント・大きさ・行の高さの欄だけで、葉の言語の欄（`TextStyle.Language` と、ロケールの既定の言語との結び付き `DefaultLanguageOf`）は触らない。葉の効く値（`TextLeaf.Style`）は、葉が木に付いた時と、容器の値が変わった時に解いて書く。layout と描画は今のまま `TextLeaf.Style` だけを読み、フレームの経路には何も足さない（`.cursor/rules/perf.mdc`）。行 AX11 からは、解いた大きさを OS かアプリの倍率で伸ばしてから `TextLeaf.Style` に書く（§4.17「掛ける所」）。倍率が 1 なら伸ばさず、比べるだけである
  - **付けた時:** 葉を含む部分木を木に入れた時（`Show`・`For` が作り直した部分、別の親に付け替えた部分も同じ）は、部分木の葉を、新しい祖先の容器から解き直す
  - **変えた時:** 容器の値が変わると、その容器の部分木を下り、葉ごとに効く値を解き直す。下りる時は、その欄を自分で付けた葉と、同じ欄を自分で持つ容器の下では止まる（近い方が勝つので、そこから下の値は変わらない）。解いた値が前と違う葉だけを `ChangeKind.Font` で印す（今の `SetTextStyle` と同じ印）。値が同じ葉と容器そのものは印さない
  - **等しい値:** 容器にも葉にも、今と等しい値を書いたときは何もしない。部分木も下りず、印も付けない
  - **行の高さの倍率:** 公開の `LineHeight` は論理画素で受け、受け継ぐのも論理画素の値である。葉の `TextStyle.LineHeight`（大きさの倍率）は、葉の効く大きさが決まった時に、効く行の高さ（論理画素）÷ 効く大きさで 1 度求める。どこにも行の高さが無い葉は、今のまま NaN（フォントの値）である。OS の文字の大きさで伸ばす時も、倍率は伸ばす前の大きさで求めた値のままで、行の高さは文字と同じ割合で伸びる（行 AX11、§4.17「行の高さ」）
  - **割り当て:** 容器のスタイルを作る時（容器に初めて文字のスタイルを付けた時）だけ割り当てる。値を変える、部分木を下りる、葉を解き直すのは割り当てない
  - **範囲のスタイル:** 1 つの文章の中の範囲ごとのスタイル（`SpanStyle`、§4.8）の null の欄は、今と同じく葉の効く値を使う。行 TS1 の後は、その値に容器から受け継いだ値も入る。範囲のスタイルは、受け継いだ値の上に重なる。
  - **外す口は無い:** 容器や葉に付けた値を、後から外す（付けていない状態に戻す）口は無い。`FontFamily(null)` は、OS の UI のフォントを自分の値として付ける。条件で外したい時は、`Show` などで容器を作り直す。
  - **確かめ方:** 優先の順（葉の自分の値、近い容器、遠い容器、既定）を欄ごとに確かめる。容器の値を変えた時に、その欄を自分で付けた葉と同じ欄を持つ容器の下で下りるのが止まること、印の付く葉の数が値の変わった葉の数と同じであること（太さだけを自分で付けた葉は、容器の大きさが変われば印される）、付け替えと `Show`・`For` で入れた部分木が新しい祖先から解かれること、等しい値を書いても印が付かないこと、行の高さの論理画素が葉の効く大きさで倍率になること（容器の大きさを変えると倍率が変わる）、setter の割り当てが 0 であること（割り当て 0 のテスト）
  - **測ること:** 1 万個の文字の葉の木で、容器の文字のスタイルを変えた時の印の付く葉の数と、整形とレイアウトの時間を、行 TS1 の前と後で測る（ロードマップの行 TS1） `Fluent.Button` は 3 つの setter を呼ぶので、テーマで値が変わると部分木を 3 回下る。1 度に 3 つの欄を書く内部の口は持たない（実装の PR が測って決めた。ボタン 1,000 個で 3 回下っても 0.53 ms で、変わった後のレイアウトの約 6 ms に比べて小さい。`docs/benchmarks/ts1-text-style.md`）。
- **計測の呼び方:** layout は、`UiNode.Text` が null でない葉を文字の葉として、`MeasureFunc` と `IntrinsicWidthsFunc` を通さずに文字の計測を直接呼ぶ。葉ごとに closure を作ると、10,101 個の葉が 10,101 個の closure を持ち、呼ぶたびに間接呼び出しと、handle からのノードの引き直しが入る。Taffy の `compute_layout_with_measure` は計測にノードの文脈を渡す （Taffy v0.15.1 の `taffy_tree.rs` 971〜978 行目、`MeasureFunction` は `NodeId` と `Option<&mut NodeContext>` を受け取る）。Flutter の `RenderParagraph` も、自分の `performLayout` の中で `TextPainter` を測る（Flutter 3.47.8 の `paragraph.dart` 900〜904・956〜966 行目）。利用者が書く計測関数は、今のまま `MeasureFunc` と `IntrinsicWidthsFunc` で受ける。文字の葉は内容の幅を返す葉として扱うので、L5 の「親で止める」が効く。Debug のビルドの内容の幅と計測の突き合わせ（L4）も、文字の葉に同じく掛ける
- **文字の葉の状態は参照 1 つ:** `UiNode` は `TextLeaf?` を 1 つ持つ（8 バイト）。V1a の前の設計の `TextState` の struct（§2.5 にあった）をそのまま埋め込むと、参照 3 つ（24 バイト）、長さと詰め物（8 バイト）、`TextStyle`（約 40 バイト）で、文字の葉でないノードも約 72 バイト大きくなる。Flutter の `RenderParagraph` も、文字を持つ箱だけが文字の状態を持つ
- **整形の道具は UI スレッドに 1 つ:** `TextContext` を呼び出し側（アプリの起動）が作り、同じ UI スレッドの `UiTree` に渡す。`IFontProvider` と `TextShaper` は 1 つのスレッドで使う（§4.5）。比べた 3 つは、フォントの集まりをアプリで共有する（Flutter 3.47.8 は `Engine` が `FontCollection` を持ち、1 つの Engine が複数の view を持つ（`shell/common/engine.h` 1120 行目）。Avalonia 12.1.4 の `FontManager.Current` は 1 つだけの値（`FontManager.cs` 73〜88 行目）。GPUI（zed v1.25.3）は `App` が `Arc<TextSystem>` を持ち（`app.rs` 819・935 行目）、ウィンドウはそれを包む（`window.rs` 1644 行目））。ウィンドウごとに持つと、同じフォントをウィンドウの数だけ開く。`TextContext` の寿命は UI スレッドと同じで、作った側が `Dispose` する。行 PL1 の前は `DesktopWindow` が窓ごとに作っていたので、`XylemApp.Run` が UI スレッドに 1 つ作る形に直した（Grill の 5 巡目でオーナーが決定、Issue #872。§6.0）。4a（Issue #928）から 5 つ目の実装の PR までは、`XylemApp.Run` が 1 回の走りに `DirectWriteFontProvider` と `TextContext` を 1 つずつ作っていた。行 PL1 の 6 つ目の実装の PR（Issue #959）から、提供者はホストが 1 つ持ち（`IPlatformApp.Fonts`）、`XylemApp.Run` はそれで `TextContext` を作る。テストは、同梱のフォント（`FontFallback.Bundled`）だけを返すテスト用の `IFontProvider` を渡す。Linux と macOS の CI には DirectWrite が無いため
- **内容を書く:** `SetText` は `TextLeaf.SetContent` で `Buffer` に写す。前と同じ内容（`SequenceEqual`）なら何もしない。違えば `Shaped` と `LineBreaks` を捨て、ノードを layout の dirty にする。§2.4 のプロパティの記述子の `Setter` は `SetContent` を呼び、dirty の印は記述子の `ChangeKind` が付ける。`SetTextStyle` も、前と等しいなら何もしない。`TextBuilder` の比べ方（ロードマップの V1 の未決の 1 点）は、V1d でこの上に作った（§2.13「部品の API」の「`TextBuilder` の 2 点」）
- **キャッシュ:** `ShapedTextCache` は `ShapingResult` を 1 つ持つ（フォントの run、整形、改行の候補、内容の幅）。内容かスタイルが変わると捨てる。アプリのフォントを登録した時と、OS のフォントが変わった時も、開いている窓のすべての葉で捨てる（§4.5「アプリのフォント」と「OS のフォントの変化」）。OS の文字の大きさ（またはアプリの倍率）が変わった時は、効く大きさが変わった葉で捨てる（行 AX11、§4.17「変わった時の費用」）。内容だけが変わった時は、変わっていない段落のフォントの run を、捨てた結果から取り直す（§4.5「編集した時に OS に尋ねる段落」）。`LineBreakCache` は幅を鍵に 4 つまで持ち、1 つが `LineBreakResult`（Pass1）・`LineLayoutResult`（Pass2）・行の高さの合計を持つ。Pass2 は緊急ブレークで行を増やすことがあるので（§4.1）、高さは Pass2 の後で決まり、Pass2 の結果まで持つ。高さは文字の葉の結果に効かないので、鍵は幅だけ（`MinContent` と `MaxContent` は最小と最大の内容の幅に置き換えてから引く）。min-content と max-content の幅は `ShapingResult.IntrinsicWidths` を整形の結果と一緒に持ち、高さに依存しない（`DependsOnHeight` は false）。項目は使い回し、配列は足りないときだけ広げる。キャッシュが当たったときも、外れて項目を使い回すときも、定常状態の割り当ては 0
- **メモリ:** 配列は、葉を初めて測るときに、内容が要る大きさで確保する。T1b の `ShapingResult` は、作った時点で 64 文字・64 グリフなどの配列を確保していた（約 2.5 KB。PR #297 のレビュー）。V1a ではこれをやめる。空の葉と、まだ測っていない葉は配列を持たない。広げるときは、要る大きさと今の 2 倍の大きいほうにする（今の `Ensure`）。そのため、葉が持つ配列は、それまでで最も長い内容の 2 倍に収まる。行の境界の整形のやり直しに使う作業用の配列（T1b の `ShapingResult` の `_scratch`）は葉ごとに持たず、`TextShaper` に 1 つ持つ（`TextContext` の shaper を、UI スレッドのすべての葉が使う）。初めて測った葉 1 つの配列の中身は、次のとおりである。記号は、文字数（UTF-16）を n、グリフ数を g、改行の候補の数を b、フォントの run の数を r、行数を L、幅の項目の数を e とする
  - 整形の結果: 10n + 8 + 25g + 8b + 56r バイト。内訳は、文字 2n、位置 4(n + 1)、文字からグリフへの対応 4(n + 1)、グリフ 24g（`LaidGlyph`）、切ると危ない印 g、改行の候補 8b、run 24r（§4.2 の段は、文字体系の印と同じ 4 バイトに入れる。8 バイト増やすと、左から右だけの文も払う）、run の大きさ・言語・字間・機能 24r（`RunStyle`、T12 で §4.8 の範囲のために足した）、倍率 4r、ハイフンの幅 4r
  - 幅の項目 1 つ: 64L + 24g バイト。内訳は、行の範囲 12L（`LineSpan`）、並べた行 28L（`LaidLine`）、グリフ 24(g + L)。改行した行のハイフンで、グリフは 1 行に 1 つまで増える
  - 内容のバッファ: 2n バイト
  - `resize-text` の葉（「日本語のテキスト」、n = g = b = 8、r = L = e = 1）では 408 + 256 + 16 = 680 バイトになる。これに、配列 15 個とオブジェクト 7 個（`TextLeaf`、2 段のキャッシュ、`ShapingResult`、項目、`LineBreakResult`、`LineLayoutResult`）の頭が加わる。`TextLeaf` は、選択（§4.10）への参照と、作られた所のロケール（§4.11「文字の既定の言語」。行の向きも読む、§4.12）への参照を、8 バイトずつ持つ。行の揃え方（§4.12、行 T18）のために、葉は、揃え方・向き・自分で付けた揃え方と言語の印をまとめた 1 バイトを持ち、`LineBreakCache` は確定した内容の箱の幅（4 バイト）を持つ。どの物も大きくしない（`TextLeaf` 144 バイト。行 T14 の影の並びへの参照は、葉でなく選択の物 `LeafSelection` に置き、影か選択のある葉だけが持つ。`ShapedTextCache` 56 バイト、`LineBreakCache` 136 バイト。実装の PR で `GC.GetAllocatedBytesForCurrentThread` で測った）。そのために、アプリのフォントの番号（4 バイト）を葉から `ShapedTextCache` の詰め物へ移し、`LineBreakCache` の数と確定した番号（どちらも 4 以下）を 1 バイトずつにした。葉に 5 バイトを足して 152 バイトにした形では、使わない 5 バイトを足しただけの main でも、`resize-text` の最初のレイアウト（1 行）が 46〜52 ms から 57〜81 ms になった（`docs/benchmarks/t18-text-align.md`）。省略記号で切る文字（§4.13、行 T17）のためにも、葉と `ShapedTextCache` は大きくしない。切り方と自分で付けたかの印は、葉の揃え方の 1 バイトの残りの 3 ビットに入れる。行の数の上限と、確定した行が切れたかの 1 ビットは 4 バイトにまとめ、切る葉の最大の内容の幅（4 バイト。1 行の葉では最小も同じ。2 行以上の葉の最小は、layout が内容の幅を保つので、行のキャッシュに持たず、求めるたびに並べる）と一緒に `LineBreakCache` に持つ。`LineBreakCache` は 136 から 144 バイトになる。幅の項目（`LineBreakEntry`）は、外した範囲（始まりと終わりの 4 バイトずつ。切れたかは範囲が空でないことで表す）で 112 から 120 バイトになり、`ShapingResult` は記号の run の数（4 バイト）で 8 バイト大きくなる。初めて測った葉 1 つでは 24 バイト増える（`TextLeaf` 144 バイトと `ShapedTextCache` 56 バイトは main と同じ。実装の PR で `GC.GetAllocatedBytesForCurrentThread` で測った）。長い行を切り抜きに合わせて一部だけ描くため（§5.0「切り抜きの横にはみ出す字」、行 T25）、行の結果（`LineLayoutResult`）は、まとまりを持つ物への参照を 1 つ持つ（8 バイト）。その物は、256 字以上の行を初めて描く時に作る。文字が箱からはみ出す分と行からはみ出す分（§5.0「切り抜きの外の行」、行 T27）は、1 バイトずつ（`TextLeaf.Overhang` と `LineOverhang`）葉の詰め物に入り、葉は 144 バイトのままである。選択の中身は、選べる領域に加わる葉は領域の最初の押下で（領域の中の番号を持つため、§4.10）、ほかの葉は初めて選ばれたときに作る（P02b2 で測ると、`resize-text` の最初のレイアウトは main の回ごとの幅の中だった）
- **確定した幅:** layout の確定（commit）で使った幅の項目に印を付け、`LineBreakCache` の上書きの候補から外す（上書きするのは残りの 3 つの最も古いもの）。描画（§5.0「描画の段とフレームの駆動」、V1b）は印の付いた項目を読み、測り直さない。印は次の確定で動く。Flutter の `RenderParagraph` の `paint` は、`performLayout` の後に計測が捨てられた場合に備えて、同じ制約で `_layoutTextWithConstraints` をもう一度呼ぶ（`paragraph.dart` 1030〜1034 行目）。`TextPainter.layout` は、持っている結果が制約に合えばすぐ戻る（`text_painter.dart` 1229〜1231 行目）。XylemUI では、確定した幅の項目が上書きされないので、描画のときに合うかを確かめずに読める
- **返す大きさ:** 幅は、行末の空白を除いた最も広い行の幅。高さは行の高さの合計。最初のベースラインは最初の行のもの（`MeasureResult.FirstBaseline`）。内容が空の葉は、幅が 0 で、1 行の高さを持つ。その行のフォントは、要求のフォントで空白（U+0020）を引いたもの（`FontFallback.ResolveWithFallback`）。強制改行の後の空の行は、文字の終わりの強制改行の後の行（§4.1「折り返し」）も含めて、改行の文字の run のフォントで高さを決める。skparagraph も、空の文章に、スタイルのフォントの 1 行の高さを与える（`ParagraphImpl.cpp` 173〜186・1040〜1066 行目）
- **行の揃え方（§4.12）:** 揃え方は計測を変えない。葉の返す大きさ、内容の幅、`LineBreakCache` の鍵は今のままで、行は確定した内容の箱の幅の中で揃える。揃え方が変わった葉は layout の印を付けるが、キャッシュが当たり、折り返しはやり直さない
- **省略記号で切る（§4.13）:** 切る葉は、見せる行（記号を含む）で大きさを返し、1 行の葉は最小と最大の内容の幅を最初の行の幅にする。`LineBreakCache` の鍵は幅のままで、項目は外した範囲と記号の位置と切ったかのビットを足して持つ。切り方が変わった葉は、項目を捨てて測り直す（配列は使い回す）。整形の結果は残す
- **行の高さ:** 1 行の高さは、その行で使ったフォント（フォールバックを含む）の ascent・descent・lineGap の、それぞれの最大の和。lineGap は上下に半分ずつ配る（half-leading）。`LineHeight` を指定したときは、その行に載る範囲の大きさの最大（範囲を持たない葉では `Size`、§4.8）× `LineHeight` を行の高さとし、ascent + descent との差を上下に半分ずつ配る。最初のベースラインは、行の上端から半分の余白 + ascent。フォントの値は HarfBuzz の `hb_font_get_h_extents`（`hb_font_extents_t` の `ascender`・`descender`・`line_gap`。descender は負、HarfBuzz 14.5.1 の `hb-font.h` 、94〜108・915〜917 行目）から em あたりの値として読み、`Font` に足す。run の大きさ（`Size` と、フォールバックの `FontMatch.Scale`）を掛けて使う。比べた 3 つのうち、Flutter（Skia 8df24be の skparagraph）と Avalonia は lineGap を行の高さに入れる。Avalonia 12.1.4 は、行の高さを descent − ascent + lineGap とし、ベースラインを lineGap の半分だけ下げる（`TextLineImpl.cs` 1417〜1439 行目）。`LineHeight` の扱いも、上の XylemUI の形と同じ（同じ行）。skparagraph も lineGap の半分を ascent の上に置く（`Run.cpp` 64〜84 行目）。倍率を指定したときの配り方は 2 通りある。既定では ascent と descent を同じ比で伸ばし、`TextLeadingDistribution.even`（`fUseHalfLeading`）のときだけ半分ずつ配る。XylemUI は Avalonia と、Flutter の `even` の形をとる。同じ比で伸ばすと、倍率を上げるほど文字が行の下へ寄る。GPUI（zed v1.25.3）は lineGap を読まず、既定の行の高さを大きさ × 1.618 とする（`geometry.rs` 3722〜3724 行目の `phi()`、`style.rs` 494 行目）。そのため、フォントによって行が詰まりすぎたり空きすぎたりする。skparagraph（`Run.h` 483〜485 行目）と GPUI（`style.rs` 554〜556 行目）は、行の高さを整数に丸める。XylemUI は、ほかの葉の大きさと同じく、行の高さを論理ピクセルのまま丸めない
- **例外:** §2.4.1 の「layout 中の例外」のとおり
- **当たったときに読むもの（V1a の実装で測って決めた、Issue #300）:** 幅の鍵、使った時、行が作る大きさとベースラインは、項目ではなく `LineBreakCache` の中に並べて持つ（`InlineArray`）。当たったときは項目を読まない。幅を項目に持つと、10,101 個の文字の葉のリサイズで、幅を引く処理だけで標本の 9.8 % になった（1 万の葉の項目がヒープに散らばる）。大きさも中に並べると、折り返す葉のリサイズ（キャッシュが当たったとき）は 1.89〜2.66 ms から 1.66〜1.92 ms になった（NativeAOT、交互に 4 巡、`docs/benchmarks/v1a-text-leaf.md`）
- **幅の鍵をそろえる:** 最大の内容の幅以上の幅は、MaxContent と同じく +∞ に置き換えてから引く。どちらも強制改行でだけ改行するので、行が同じになる。行（flex）は項目を max-content で測ってから、その幅で layout するので、置き換えないと同じ行の項目が 2 つできた
- **Debug の突き合わせ:** L4 の内容の幅と計測の突き合わせは、文字の葉では `TextContext` の作業用の項目に折り返し、葉のキャッシュに触れない。キャッシュで測ると、layout が尋ねない min-content の幅の項目が葉に増え、Debug と Release で葉のメモリが変わった
- **確かめ方:** fontTools で求めた期待値（T1b と同じ同梱のフォント）で、1 行と複数行の高さとベースライン、フォールバックの run が混ざる行、倍率の指定、空の内容と空の行（強制改行の続き）、同じ内容の `SetText` が dirty にしないこと、確定した幅の項目が上書きされないこと、内容の幅と計測の一致を確かめる
- **受け入れ:** §11.3 の 10,101 個の文字の葉のリサイズを、本物の文字の葉（`benchmarks/XylemUI.E2E` の `resize-text`）で測り、キャッシュが当たったとき 2.0 ms 以下。判定は、5 回の実行の中央値を並べた真ん中の値で行う（PR #301 のレビューでオーナーが決定。機械の負荷で 1 回だけ外れる値を判定から外すため）。外れたとき（幅ごとに初めて折り返す）の値も報告する。外れたときを予算に収める案は、行 M1b で比べる相手と比べて決める（同じレビューでオーナーが決定）。キャッシュが当たったときと、外れて項目を使い回すときの割り当ては 0（割り当て 0 のテスト）。T1b のレビュー（PR #293）で約束した 2 つも測る: 絵文字の整形にかかる時間を run の数ごとに、S8b の日本語の画面の折り返しの時間を、改行の候補の列挙（`segment`）と同じ表に。文字の葉 1 つの確保は、割り当てのテストで、上の「メモリ」の式の値に、配列 1 つあたり 32 バイトとオブジェクト 1 つあたり 64 バイトの頭を足した値以下であること。テストの内容は、n・g・b・r・L・e を数えられるものにする。`resize-text` の 10,101 個の葉が持つ管理ヒープの大きさも報告する。1 万の日本語テキストノードのメモリを Flutter・Avalonia・GPUI と比べるのは、行 M1b である

**描く関数から折り返した文字を使う（V1d の Grill、T1b で送った点）:** 利用者は `TextLayout` を持ち、描く関数（§5.0）の中で `DrawingContext` に整形・折り返しと描画を頼む。中は文字の葉と同じ 2 段のキャッシュ（`ShapedTextCache` と `LineBreakCache`）で、同じ内容・同じスタイル・同じ幅では割り当てない。

```csharp
public sealed class TextLayout
{
    public TextLayout(string text, TextStyle style);   // TextStyle.Validate と同じ検査（範囲の外は ArgumentOutOfRangeException）
    public void SetText(ReadOnlySpan<char> text);      // 前と同じ内容なら何もしない
    public void SetStyle(TextStyle style);
}

// DrawingContext に足す
public Size LayoutText(TextLayout layout, float maxWidth);           // 整形と、最大の幅での折り返し。行の箱の大きさを返す
public void DrawText(TextLayout layout, float x, float y, Color color);  // 直前の LayoutText の行を、(x, y) を左上として描く
public void DrawText(TextLayout layout, float x, float y);               // 行 T15。スタイルの色で描く。null なら描く関数のノードの解いた文字の色（文字の葉は自分の色が先）
```

- `LayoutText` は、木の `TextContext`（§3.2「文字の葉」）で整形する。木が `TextContext` を持たなければ `InvalidOperationException`。`DrawText` の前に `LayoutText` が呼ばれていなければ `InvalidOperationException`
- 1 行の文字は、前に描いた字の置き場を `TextLayout` が覚え、同じ所に描くフレームではアトラスを引かない（行 R12、§5.0.3「`TextLayout` が覚える置き場」）
- 比べた 3 つと同じ形である。Flutter は `TextPainter` を `layout(maxWidth:)` で折り返して `paint(canvas, offset)` で描く（`painting/text_painter.dart` 1221・1322 行目）。Avalonia は `TextLayout(..., maxWidth)` を作って `Draw(DrawingContext, Point)` で描く（`Avalonia.Base/Media/TextFormatting/TextLayout.cs` 41〜58・295 行目）。GPUI は `shape_text(..., wrap_width, ...)` で `WrappedLine` を得て `paint` で描く（`gpui/src/text_system.rs` 747〜757 行目、`gpui/src/text_system/line.rs` 460〜468 行目）

### 3.3 Grid実装のカバー範囲（決着）

CSS Gridは、テキストシェーピングやGPUドライバ対応と異なり、**仕様自体が既に確定し安定している**（Unicode年次改定やドライバの多様性のような継続更新コストを負わない）。したがって自作原則の例外を設ける理由がなく、Taffyが既に移植・実証済みのアルゴリズムをそのまま採用範囲の基準にする。

**採用範囲（v1で実装）**
- トラックサイズ指定: `px` / `%` / `fr`（伸縮単位） / `auto` / `min-content` / `max-content` / `minmax()`
- `repeat()`: 整数回指定に加え、`auto-fill` / `auto-fit`（利用可能幅に応じたトラック数の自動決定）
- 明示グリッド＋暗黙グリッドの自動配置アルゴリズム（行優先/列優先の`auto-flow`切り替えと `dense`）
- `gap`（行間・列間の間隔指定）
- 名前付きの線（トラックの並びの間に置く `[name]`）。子は名前の線に置ける。Taffy 0.15.1 の `grid_template_column_names`（`src/style/mod.rs` 860〜863 行目）で、XML テストが 10 件ある（P02f の Grill、Issue #645）
- subgrid（行 P02f2。下の「subgrid」と「P02f2 で入れる形」）

**採らないもの（P02f の Grill で決め直した、Issue #645）**
- `grid-template-areas`: 領域の並びを `"header header" "side main"` のような文字列で書く形は、§1 の「スタイル文字列を持たない」に当たる。領域に名前を付けて使い回すことは、配置の値（`GridSpan`）を C# の変数や static なフィールドに持てば同じことができる。Taffy 0.15.1 は持つ（`src/style/mod.rs` 857 行目）が、Chrome の結果の XML テストは 0 件で、GPUI・Avalonia・Flutter はどれも名前付きの領域を持たない。前の版の理由は「パーサーの実装コストに見合わない」で、手間だけだった（#365）
- 兄弟のグリッドの列をそろえる口を、Avalonia の `SharedSizeGroup`（`DefinitionBase.cs` 24 行目、`Grid.cs` 2796 行目の `IsSharedSizeScope`）の形で持つこと: 同じことは subgrid でできる
- トラックの並びの文字列の解析（Avalonia の `GridLength.Parse`、`GridLength.cs` 192 行目）: §1 のとおり、型付きの値だけを受ける

この境界線はGPUI/Dioxus/Bevy UIが実際にTaffyを使って到達している実用範囲を含み、WPF / Avalonia の `Grid`（`*` 指定・`Auto`・行列の span。`SharedSizeGroup` の用途は subgrid）が提供する機能も包含する。「.NET の主要デスクトップUIフレームワーク（WPF / Avalonia）と同等以上」という目標水準に照らして過不足のない設定と判断する。

**subgrid（行 P02f2）:** 採る。子のグリッドが親のトラックを使うので、兄弟のグリッドの列がそろう（設定のフォーム、一覧の行）。Avalonia は同じ用途を `SharedSizeGroup` で持つ。Taffy 0.15.1 は subgrid を実装していない（`src/compute/grid/types/named.rs` 212 行目のコメントだけ）ので、移植の元も Chrome の結果の XML テストも無い。P02f の受け入れ（Taffy の XML テスト）と基準を混ぜないよう、P02f の直後の行 P02f2 に置き、期待値は Taffy の `scripts/gentest` で Chrome から作る fixture にする。前の版の理由は「複雑」で、手間だけだった（#365、P02f の Grill で決め直した、Issue #645）。形は下の「P02f2 で入れる形」に書いた

**P02f で入れる形（P02f の Grill で決定、Issue #645）**

- **API:** 型付きの C# で書く。線の番号は CSS と同じく 1 から数え、負の数は末尾から数える。名前付きの線は `Track.Line(name)` をトラックの並びの間に置く。1 つの線に名前を複数付けるときは `Track.Line("a", "b")` と書き、`Track.Repeat` の中にも置ける（CSS の `repeat(auto-fill, [col] 40px [col-end])`）。子は `GridLine.Named(name, index)` で、その名前の `index` 番目の線に置き（負は末尾から数える。CSS の `foo 2`・`-2 mid`）、`GridLine.Span(name, count = 1)` で、その名前の `count` 番目の線まで広げる（CSS の `span foo`・`span 2 foo`）。どちらも実装の 2 つ目の PR で入れた（P02f の実装の 2 つ目の前の Grill、Issue #653）。Taffy 0.15.1 の XML テスト `grid` は、どちらの形も使う。名前だけの `GridLine.Named(name)` は CSS の `grid-column-start: a` で、`a-start`（終わりの側では `a-end`）という名前の線があればその最初の線、無ければ `a` の 1 本目の線に置く。CSS では `-start`・`-end` の名前の線が名前付きの領域を作るためで、`1 a` とは別の線になる（Taffy 0.15.1 の `find_named_line`、XML テスト `grid_placement_named_area_edge_priority`。実装の 2 つ目の PR でオーナーが決めた）。名前と、名前による置き場所は、アプリ全体で縮まない表に入り（下の「線の持ち方」）、置き場所の組が 25,533 を超えると例外になる。名前はアプリのコードに書く識別子で、一覧の項目の id のようなデータから作る名前を渡すと表を使い切る。このことを API の説明（XML docs）にも書く（PR #654 のレビュー）。名前は空にできず、CSS が名前に使わせない `span` と `auto` は例外にする。`index` は 0 を除く -10,000〜10,000、`count` は 1〜10,000 で、範囲の外は例外にする（番号の線と同じ範囲）。間隔は `.Gap`、暗黙のトラックの大きさは `.AutoColumns`・`.AutoRows`、自動配置の向きは `.AutoFlow`（`Row`・`Column`。`dense` は実装の 2 つ目の PR）。揃え（`JustifyItems`・`AlignItems`・`JustifySelf`・`AlignSelf`・`JustifyContent`・`AlignContent`）は内部の型（`GridProps`・`LayoutStyle`）にあり、P02f では公開の口を持たなかった。Flex も揃えの公開の口を持たなかった（設計の PR #646 は「Flex と同じ口」と書いたが、その口は無かった。P02f の実装の 1 つ目の PR で分かった）。容器の `JustifyContent` と `AlignItems` は、行 P02h1 で Flex と Grid に共通の `.JustifyContent()`・`.AlignItems()` で書けるようにする（§2.13「容器の揃え」、Issue #952）。残りの `JustifyItems`・`JustifySelf`・`AlignSelf`・`AlignContent` と Block の揃えの公開の口は、行 P02h で足す
- **線の持ち方:** 子の線（`GridLine`）は 2 バイトで、ノードの style に 4 つ持つ。0 が auto、線はその番号、span は 10,001 と本数の和である。-20,001 より前と 10,001 より後の線は、グリッドが explicit grid の始まりの両側 10,000 本に収めるとどれも同じ線に落ちる（Taffy 0.15.1 の `into_origin_zero_line`）ので、その値に切る。名前付きの線も 2 バイトのまま持つ（Issue #653）。線と span が使わない値（20,002〜32,767 と -32,768〜-20,002 の 25,533 個）を、アプリ全体で 1 つの表の番号にする。表の 1 行は、名前の番号・何本目か・線か span かの組で、同じ組は同じ番号になる。名前は大文字と小文字を区別して比べ（CSS の名前と同じ）、トラックの並びの `Track.Line` の名前も同じ表の名前の番号にする。表に行を足すのは子に線を設定するときだけで、表を書くのはロックの中、読むのはロックの外である。フレームの経路は表を読むだけで、名前から線の番号を引く作業は layout の作業用の領域で行う。番号を使い切ると、線を設定する呼び出しが例外を投げる。ノードは 576 バイトから 592 バイトになった（線の 8 バイトと、下の相対位置の量。P02f の実装の 1 つ目の PR）
- **baseline と相対位置:** 容器の baseline を子から読むとき、子の相対位置（`position: relative` の inset）の移動は含めない。Chrome は移動の前の baseline で揃える（Taffy の XML テスト `block_container_baseline_ignores_relative_offset` と `grid_container_baseline_ignores_relative_offset`）。親が子に足した縦の移動を `LayoutState.RelativeY` に持ち、`ReadContentBaseline` が引く。Block と Flex も同じに直した（Block の XML テストは Grid の箱を含むので、P02f まで走っていなかった）

```csharp
Grid(
    columns: [Track.Px(120), Track.Fr(1), Track.MinMax(Track.Px(80), Track.Auto)],
    rows: [Track.Repeat(Repeat.AutoFill, Track.Px(40))],
    children: [
        Text("Name").GridColumn(1),
        TextField(name).GridColumn(2, span: 2),
    ])
    .Gap(8)
    .AutoFlow(GridAutoFlow.RowDense);
```

- **移植の元:** Taffy 0.15.1 の tag（`0064bd5`、2026-10-25）の `src/compute/grid`（8,219 行）。XML テストを作った版から移す（`.cursor/rules/testing.mdc`）。v0.15.0 の tag（`eb64506`）は `grid` 584 件・`gridflex` 7 件で、XML テストの件数が違う（PR #646 のレビュー）。Taffy の XML テストが確かめない場面を、Chrome から作った XML テスト（`Fixtures/XylemUI` の `grid_` の 6 件、Chrome 157）で確かめた。その結果、Chrome に合わせて Taffy と 4 か所を変えた（P02f の実装の 1 つ目の PR）。縦の `normal` は、aspect ratio を持つ子も stretch にする（Taffy は start）。1 本のトラックの子は、内容で大きさが決まる容器でも minimum contribution を使う（Taffy は CSS Grid §11.5 どおり limited min-content contribution。`min-width: 0` の子で違う）。子の寄与が 0 でも、トラックの growth limit を書く（Taffy は 0 より大きいときだけ書き、無限のまま残す。§11.5 の手順 2 は書く）。minimum contribution を上限を越えて配るときは、fit-content() の引数で止めない（Taffy は止める。上の変更と合わせて、Taffy の XML テストの結果が Chrome と合う）。実装の 2 つ目の PR で、もう 1 か所を Chrome に合わせた。揃えが伸ばさない子（`justify-self: start` など）の幅は、グリッドの領域の中の fit-content の幅に決めてから、行の寄与を測り、子を layout する（Taffy は幅を決めずに子を layout するので、子の中で幅に伸びる子が幅を見ない。Chrome 157 は、start に揃えた縦の flex の子が持つ aspect ratio の子の高さを、その幅から決める。`Fixtures/XylemUI` の `grid_start_aligned_column_child_aspect_ratio`）。aspect ratio を持ち、伸びる高さから幅が決まる子は、その幅のままにする。GPUI が出すのは列と行の数、開始の線、span だけである（zed の `crates/gpui/src/styled.rs` 752・808・836 行目、Taffy 0.13）
- **受け入れ:** Taffy 0.15.1 の XML テスト（border-box・左から右）の `grid` 585 件・`gridflex` 11 件・`blockgrid` 14 件のうち、外す理由を名前で挙げたもの以外がすべて通る。外すのは、右から左の 24 件（行 P03b2 で入れる。§3.5）と、Flex と同じ既存の理由（`calc()` など）だけで、baseline の 24 件は外さない
- **フレームの経路:** トラックの並び、置き場所の表、トラックの大きさの作業用の値は、layout の作業用の領域を使い回し、定常状態で割り当てない（`.cursor/rules/perf.mdc`）。名前付きの線から線の番号を引く表も、同じ領域に layout のたびに作る。子の寄与と置き場所の計算は、子ごとに何度もスタイルを読み直す。そこで、大きさ・限り・aspect ratio・余白・padding・枠の指定が無い子（`LayoutStyle.IsBare`）は、スタイルを読まずにグリッドの領域だけから寄与と置き場所を決める。さらに線・自分の揃え・`overflow` の指定も無い子（`LayoutStyle.IsPlainGridItem`）は、子の表を作る時にもスタイルを読まない。どちらも、スタイルを置く時に `LayoutState` に印を持つ（`HasKeywordLimits` と同じ形）。線も span も持つ子が無い時は、置き場所の見積もりと、線のある子を置く手順 1・2 を飛ばす。どの近道も、通常の経路と同じ結果を返す。Grid の場面で、幅の変更は 485 µs から 295 µs、1 か所の変更は 505 µs から 320 µs になり、3 つの値とも Taffy 0.15.1 より短くなった（`layout-loop grid`、NativeAOT、`docs/benchmarks/p02f.md`。P02f の実装の 2 つ目の PR）
- **計測:** `benchmarks/compare` に Grid の場面を足し、Taffy 0.15.1 の Grid、Avalonia の `Grid`、Flutter の `Table`（CSS の Grid が無いので、いちばん近い物。`rendering/table.dart` の `IntrinsicColumnWidth` 94 行目、`FlexColumnWidth` 197 行目）と比べる。場面は、列 4 本（`120px`・`auto`・`1fr`・`minmax(80px, 2fr)`）と auto の行 250 本の各セルに葉を 1 つ置いた容器で、最初の layout、1 つのセルの葉の幅の変更、容器の幅の変更を測る。受け入れは Taffy より遅くないこと。Avalonia と Flutter との差は記録して説明する（`.cursor/rules/open-ends.mdc`）
- **PR の分け方:** 設計の PR と、実装の 2 つの PR に分ける。実装の 1 つ目はトラックの大きさの計算・明示と暗黙の配置・`gap`・揃え、実装の 2 つ目は `repeat()` の `auto-fill`/`auto-fit`・名前付きの線・`dense`・グリッドの中の絶対配置・Flex と Block との組み合わせ（`gridflex`・`blockgrid`）である。実装の PR は、どちらも自分が入れる機能の XML テストだけを取り込む。実装の 1 つ目では、グリッドの中の絶対配置の子は、内容の箱を静的位置の範囲にして置いた（Taffy でグリッドが包含ブロックでないときの形）。実装の 2 つ目で、下の「グリッドの中の絶対配置」の形にした
- **グリッドの中の絶対配置:** 絶対配置の子は、子の線が決めるグリッドの領域を包含ブロックにする（CSS Grid §9.1、Taffy 0.15.1 の `resolve_absolute_grid_area`）。始まりの線は、その後のトラックの始まり、終わりの線は、その前のトラックの終わりになる。線が無い端と、グリッドの外の線の端は、パディングの箱の端になる。`auto-fit` で畳まれたトラックの並びの中の線は、始まりなら並びの後の最初のトラック、終わりなら並びの前の最後のトラックの端になる（畳まれたトラックの間の gap が重なるため）。insets が `auto` の軸は、子の線が決める領域の中で `justify-self`・`align-self` に従って揃える（静的位置、Taffy の `resolve_static_position_grid_area`）。名前付きの線は、流れの中の子と同じに引く。包含ブロックは、CSS と違い常に親である（§3.2、行 L2）
- **入れないもの:** 列と行の間の区切り（Avalonia の `GridSplitter.cs`）は作らない。隣り合う領域の大きさを変えるのは行 B3 の SplitView で、入れ子にすれば行も列も分けられ、表の列の幅は行 B4 と行 DG1 の列の見出しが持つ（行 B3 の Grill の 1 巡目の 10 でオーナーが決定、§13.1「入れ物の組」）。タイル状の仮想化した格子（Flutter の `SliverGridDelegateWithFixedCrossAxisCount`・`...WithMaxCrossAxisExtent`、`rendering/sliver_grid.dart` 346・445 行目）は行 P02e2 に置く。どちらもグリッドの layout そのものではない

**P02f2 で入れる形（行 P02f2 の設計、Issue #1528。問い 1〜11 は、2026-12-21 にオーナーがすべて推奨のとおりに決定、[PR #1532 のコメント 7910181887](https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7910181887)）**

- **基準:** CSS Grid Layout Module Level 2（W3C の CRD、2025-03-26）の §9「Subgrids」と §12.1「Grid Sizing Algorithm」。移植の元は無い。Taffy 0.15.1 は subgrid を持たず（`src/compute/grid/types/named.rs` 212 行目のコメントだけ。`.repos/taffy` の main も同じ）、`.repos` の Flutter・Avalonia 12・zed（GPUI は Taffy 0.13.0、zed の `Cargo.toml` 874 行目）のクローンで `subgrid` を探しても 0 件だった。期待値は Chrome の結果で、仕様の文と Chrome が違う所は Chrome に合わせ、ここに書く（`.cursor/rules/testing.mdc`）
- **使う所:** 兄弟のグリッドの列をそろえる。最初の利用者は行 B6 の DescriptionList の横に並べる形で、1 組（キーと値）を 1 つの subgrid にし、キーの列を一番長いキーの幅にそろえる（[PR #1525 のコメント 7909811619](https://github.com/YUKIKEDA/XylemUI/pull/1525#issuecomment-7909811619)）。Avalonia の `SharedSizeGroup` は、同じ用途を別の仕組みで持つ。各 Grid が自分で測り、layout の後の `LayoutUpdated` で共有の大きさを確かめ、違えば Grid の measure を無効にして、layout をもう一度走らせる（`src/Avalonia.Controls/DefinitionBase.cs` 568〜575・637〜699 行目）。subgrid では、親がトラックを 1 回測る時に子の項目を入れるので、2 回目の layout が要らない
- **API（決定（問い 1））:** `Track.Subgrid(params ReadOnlySpan<GridTrack> lineNames)` を、トラックの並びのただ 1 つの値として渡すと、その軸が親のトラックを使う（CSS の `grid-template-columns: subgrid [a] [b]`、CSS Grid 2 §7.2）。`lineNames` が取るのは、`Track.Line` と、名前だけを繰り返す `Track.Repeat`（決定（問い 3））だけで、トラックの大きさを含むと `ArgumentException` を投げる。並びに `Track.Subgrid` とほかの値を一緒に置くと、`Grid` が `ArgumentException` を投げる。値を作るだけなので、`Track.Line` と同じく UI スレッドを確かめない

```csharp
// 行 B6 の DescriptionList の横に並べる形: 1 組が 2 列にまたがる subgrid。キーの列（auto）は、すべての組のキーで決まる
Grid(
    columns: [Track.Auto, Track.Fr(1)],
    rows: [],
    children: [
        Grid(columns: [Track.Subgrid()], rows: [], children: [Text("名前"), Text(name)]).GridColumn(1, span: 2),
        Grid(columns: [Track.Subgrid()], rows: [], children: [Text("いちばん長いキー"), Text(note)]).GridColumn(1, span: 2),
    ])
    .Gap(8);
```

- **軸（決定（問い 2））:** 列にも行にも、両方にも置ける（CSS Grid 2 §3.4）。subgrid の軸では、親の中で自分がまたがるトラックが自分の明示のグリッドになり、その大きさは親が決める。subgrid でない軸は、普通のグリッドと同じに自分のトラックを持つ
- **数と置き場所（決定（問い 5）。Chrome 159 に合わせた形は 2026-12-21 にオーナーが決定、[PR #1532 のコメント 7913174434](https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7913174434)、問いと選択肢と答えは[コメント 7932310222](https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7932310222)）:** subgrid の軸の明示のトラックの数は、親の中の span の数である。subgrid 自身の span が自動（線も span も無い）なら、span は 1 である。仕様は `lineNames` の線の数から 1 を引いた数を span にする（CSS Grid 2 §9）が、Chrome 159 は 1 にする（fixture `subgrid_auto_span_from_line_names`）ので、Chrome に合わせる。subgrid の軸には暗黙のトラックが無い。子の線は、置き場所を決める前に明示のグリッドの中に切り詰め、自動の配置もその中で決める。最後の線より後の線は最後のトラックになり、そこに置いた子は自動の配置で避けられる（Chrome 159 と同じ。fixture `subgrid_local_line_names` と `subgrid_name_repeat_auto_fill`）。線の番号は subgrid の最初の線を 1 と数える。親も subgrid で、トラックの数が足りない時は、subgrid の span も同じ手順で切り詰める
- **線の名前（決定（問い 3））:** subgrid の軸の線は、親の対応する線の名前（`Track.Line` の名前）を受け継ぎ、`lineNames` の名前はそれに足される（CSS Grid 2 §9）。`lineNames` の名前は線 1 から 1 つずつ付き、明示のトラックの数より多い分は捨てる。名前だけの繰り返し（CSS の `<name-repeat>`、CSS Grid 2 §7.2.3.1）は、`Track.Repeat(count, Track.Line(...))` と `Track.Repeat(Repeat.AutoFill, Track.Line(...))` で書く。`AutoFill` は 1 つの並びに 1 回だけで、span を満たすまで繰り返す（CSS Grid 2 §7.2.3.2）。今の `Track.Repeat` は、トラックの無い繰り返しを作る時に `ArgumentException` を投げる。これを、名前だけの繰り返しを `Track.Subgrid` の外（普通のトラックの並び）に置いて `Grid` に渡した時に、`Grid` が投げる形に変える。`grid-template-areas` を採らないので、領域から生まれる名前（CSS Grid 2 §9 の implicitly-assigned line names）は無い
- **gap（決定（問い 4））:** subgrid の軸で gap を書かない（normal）時は、親の gap と同じになる。書いた時は、親の gap との差の半分を、辺に無い子の余白として足す（負にもなる。CSS Grid 2 §9）。そのため `GridProps.ColumnGap`・`RowGap` は、書かない状態（null）を持つ（§3.2）。subgrid でない軸の null は 0。親がトラックを測る間は subgrid の場所がまだ決まらないので、% の gap と、余白に足す % の padding は 0 として測る。subgrid が自分の項目を置く時は、決まった幅に対して解く（Chrome 159 と同じ。fixture の `subgrid_percent_gap_and_padding`） である
- **subgrid の margin・padding・枠（決定（問い 6）。2026-12-22 にオーナーが (a) に決め直した、[PR #1532 のコメント 7933379913](https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7933379913)）:** subgrid の辺ごとの margin・padding・枠・スクロールバーの溝の和を、その辺にある子の余白として足してから、親のトラックを測る（CSS Grid 2 §9）。入れ子の subgrid では積み重なる。辺のトラックに子が無い時は、仮の子（CSS Grid 2 §9 の hypothetical item）を足す。仮の子は大きさが 0 で、その辺のトラックだけにまたがり、その辺の和を余白に持つ。その軸のトラックを測るだけで、置かない。仕様の文は、その辺にいちばん近い、子のあるトラックの子を span の数ごとに写し、span を辺まで伸ばすが、Chrome 159 はそうしない。辺のトラックが固定の 5px の fixture `subgrid_padding_empty_edge_track` で、仕様の文の形では、写した子の余白が中のトラックを広げて親が 90 になるが、Chrome は 70 で、余白は辺のトラックだけに入る。テストの期待値を Chrome に置く（testing）ので、Chrome の形にした（fixture `subgrid_padding_empty_auto_edge_track`、span の数が 2 種類で各 2 つの子の `subgrid_padding_empty_auto_edge_track_spans`、空のトラックが 2 つの `subgrid_padding_two_empty_auto_edge_tracks`、行の `subgrid_rows_padding_empty_auto_edge_track`、入れ子の `subgrid_nested_padding_empty_auto_edge_track`）。2026-12-21 には「Chrome は仮の子を足さない」として足さない形に決めた（[コメント 7913174434](https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7913174434)）が、その根拠の fixture `subgrid_padding_empty_edge_track` は辺のトラックが固定の 5px で、辺のトラックだけに入る仮の子では結果が変わらなかった。辺を `auto` にした fixture で、Chrome が仮の子を足すと分かった。中身が空の subgrid（共有する軸に子が 1 つも無い subgrid）でも、辺ごとの和を、その辺のトラックだけにまたがる大きさ 0 の仮の子の余白として足す。subgrid が 1 つのトラックだけにまたがる時は、両方の辺の和を 1 つの仮の子に足す。CSS Grid 2 §9 の文は「空でない subgrid」にだけ仮の子を足すが、Chrome 159 は空でも足すので、Chrome に合わせた（決定、[PR #1543 のコメント 7934862154](https://github.com/YUKIKEDA/XylemUI/pull/1543#issuecomment-7934862154)。fixture `subgrid_empty_padding_auto_tracks`、1 つのトラックの `subgrid_empty_one_track`、margin と枠もある `subgrid_empty_margin_border_padding`、行の `subgrid_rows_empty_padding_auto_tracks`）
- **大きさと揃え:** subgrid は、subgrid の軸ではいつも伸び、`JustifySelf`・`AlignSelf` と幅・高さの指定は効かない。その軸の `JustifyContent`・`AlignContent` も効かない（CSS Grid 2 §9）。`overflow` と相対位置は、普通の子と同じに効く
- **トラックの計算:** 親が列を測る時は、列が subgrid の子を空の子として扱い、その子の項目を、余白を足して親の項目に入れる。項目がさらに subgrid なら、同じことを繰り返す。行も同じである。片方の軸だけが subgrid の子は、もう片方の軸では 1 つの子として測る。その中の subgrid の軸のトラックは、親の計算のその時点の大きさを使う（CSS Grid 2 §12.1）
- **baseline（決定（問い 7）。行を共有する subgrid の分も実装の PR に入れることを 2026-12-21 にオーナーが決定、[コメント 7932310222](https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7932310222)）:** subgrid の項目は、親の項目と同じ組で baseline に揃う（CSS Grid 2 §11 の注）。行を共有する subgrid の項目は親の行で揃え、親が求めたずらし（baseline の shim）を subgrid が使う（fixture `subgrid_rows_baseline_with_parent_items`）
- **subgrid にならない時（決定（問い 8）。Chrome 159 に合わせた形は 2026-12-21 にオーナーが決定、[PR #1532 のコメント 7913174434](https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7913174434)、問いと選択肢と答えは[コメント 7932310222](https://github.com/YUKIKEDA/XylemUI/pull/1532#issuecomment-7932310222)）:** 親が Grid でない時（Flex・Block・仮想化した一覧・根）と、subgrid が絶対配置の時は、`Track.Subgrid` の軸は none（明示のトラックが無い並び）になり、`lineNames` も捨てる（CSS Grid 2 §7.2 の subgrid の値）。その軸の `AutoColumns`・`AutoRows` も使わず、暗黙のトラックは auto になる（Chrome 159。fixture `subgrid_without_grid_parent_is_none` と `subgrid_absolute_is_none`）。例外は投げない。§11.2 の縮退の表にも書いた
- **layout の境界と測定のキャッシュ（決定（問い 9））:** subgrid の結果は親のトラックの大きさで決まり、自分の入力の大きさだけでは決まらない。そこで、subgrid は layout の境界にならない（構造の境界にも、計算された境界にもならない。§2.4.1）。中の変更は、トラックを決める一番外の親まで伝わる。subgrid 自身の測定と、親へ渡す項目（書き出し）は、1 回の layout の要求（`RunLayoutPass` が根を 1 つ layout する間）の中で使い回す。使い回すのは、枠を渡すグリッドが別の subgrid の枠の中で走る時（入れ子の 2 段目から）だけである（作り手の選択。結果は同じで、時間だけが違う。決定は 1 回の layout の中で使い回すことだけを決め、どの段からかは決めていない）。その時は、外の subgrid が走るたびに同じ枠でもう一度走るので、使い回さないと深さごとに倍になる。1 段目の subgrid の親は 1 回の要求で同じ枠を渡し直すことがほとんど無く、それでも保つと、1 段の場面（250 組の 1 か所の変更、`19e0c356`、Visual Studio の collector で取った関数の自己時間）で、保つための写しと片付けの 4 つの関数（`Memmove` 3.7 %、`KeepAxis` 2.0 %、`SwitchMeasures` 1.0 %、`ClearWithoutReferences` 0.9 %）が合わせて 7.6 % だった（`docs/benchmarks/p02f2.md`）。2 段目からに限ると、1 つのグリッドに対する比は 6.81 から 6.56 になった。鍵は subgrid のノードと、親から受け取る枠の中身（span、前後の余白と gutter、gap、線の名前、トラックの大きさと位置、baseline の shim）と、% の基準の大きさで、どれかが変われば使わない。要求をまたいでは持たない（[PR #1543 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1543#issuecomment-7947162812)。この決定の前は、親の 1 回の走りの中だけで使い、入れ子が 1 段深くなるごとに計算がほぼ 2 倍になった）。1 つの要求は 1 回の layout（pass）の中にあるので、この範囲は決定の「1 回の layout」より広くない。範囲を pass 全体でなく要求にするのは、1 つの要求の中ではノードも中身も変わらないと言えるからである。pass の中に要求が 2 つあっても、根が別なので、同じ subgrid が 2 つの要求にまたがることはない。次の pass の前の変更（style、中身、子の追加）は使い回した結果で答えないことと、1 つの pass に要求が 2 つある時は、`GridLayoutTests` の `KeptSubgridResults_DoNotAnswerTheNextPass` と `TwoRequestsInOnePass_EachHasItsOwnSubgridResults` が確かめる。要求の外で layout が走る時（テストや測定の関数が直に呼ぶ時）は、subgrid を持つ一番外のグリッドの 1 回の走りの間だけ使う。入れ子を 1 段深くした時に増える layout の回数は一定で、`GridLayoutTests.NestedSubgrids_AddRunsLinearlyWithTheDepth` が 1〜6 段で確かめる。使い回す配列は保って広げるだけにし、同じ layout を繰り返す時は割り当てない。subgrid の項目の測定のキャッシュは、普通に使う。親の結果のキャッシュは、subgrid を含む部分木の全体の結果である
- **フレームの経路:** 親が子の表を作る時に、subgrid の項目を親の作業用の領域に足す。名前の表と余白の値も同じ領域に作り、定常状態で割り当てない（`.cursor/rules/perf.mdc`）。subgrid を子に持たないグリッドは今の経路のままで、子の表を作る時に印を 1 つ読むだけにする（`IsPlainGridItem` と同じく、スタイルを置く時に `LayoutState` に印を持つ）
- **書字の向き:** subgrid は、自分の書字の向きで線を数える（CSS Grid 2 §9）。右から左は行 P03b2（§3.5）で、縦書きと直交する流れ（CSS Grid 2 §12.1 の注）は行 P03c で入れる。どちらの行の本文にも書いた
- **受け入れ:** Chrome から作った fixture（`tests/XylemUI.Core.Tests/Fixtures/XylemUI` の `subgrid_`）の期待値と、layout の結果が一致する。fixture は、上の項目（軸、span と切り詰め、線の名前、gap、余白と空の辺のトラック、揃え、入れ子、片方の軸だけ、baseline、subgrid にならない時）をそれぞれ 1 件以上確かめる。subgrid を使わない木の layout の時間が、main と見分けられない。フレームの経路で割り当てが 0、NativeAOT の publish で警告が 0
- **fixture の作り方（決定（問い 10））:** 今の `Generate.ps1` で、Chrome for Testing と Taffy の gentest から作る。gentest は `grid-template-columns`・`grid-template-rows` をインラインのスタイルの文字のまま書き出す（Taffy 0.15.1 の `scripts/gentest/test_helper.js` 273〜276 行目）ので、`subgrid [a]` が XML に残る。作った後に、XML の入力に `subgrid` が残ったかを読む（`.cursor/rules/testing.mdc`。Chrome が受け付けない値は落ちる）。テストの読み込み（`TaffyFixture.cs`）は `subgrid` と名前だけの `repeat()` を読めるようにする
- **計測（決定（問い 11））:** subgrid を使わない木の時間は、`layout-loop grid` の 3 つの値（最初の layout、1 か所の変更、幅の変更）を main と交互に測って比べる（`.cursor/rules/bench.mdc`、`docs/benchmarks/p02f.md` と同じ手順）。subgrid の場面（2 列の親に、250 組の subgrid を置く）の時間も、同じセルを 1 つの Grid に並べた場合と、Avalonia の `SharedSizeGroup` で 250 個の Grid の列をそろえた場合と並べて記録し、差を説明する（`.cursor/rules/open-ends.mdc`）
- **PR の分け方:** 設計の PR と、実装の 1 つの PR に分ける

### 3.4 Materialization層

仮想化はレイアウトより前の層に置く。可視範囲だけペイントを限定しても、`LayoutPass`が全件走査するなら仮想化ではない。性質の異なる2種類のreconciliationを分離する。

1. **Key reconciliation**（§2.7の`For`）: 論理的なリスト自体の要素が追加・削除・並び替えされた際の、`key`→`NodeHandle`対応の更新
2. **Viewport reconciliation**（本節のMaterialization）: リスト要素は変わらないが、スクロールによって可視範囲が変わった際の、どのインデックスをマテリアライズするかの更新

この2つは独立に発生しうる（スクロール中にリスト自体も更新される等）ため、`LogicalCollection → Key Reconciliation → Materialization(Viewport Reconciliation) → Node Arena`という明確な2段階のパイプラインとして分離する。

```mermaid
flowchart LR
    Logical["論理的な子要素<br/>(IReadOnlySignal&lt;IReadOnlyList&lt;T&gt;&gt;, 全件)"] --> KeyRecon["Key Reconciliation<br/>(§2.7のFor、リスト要素自体の追加/削除/並び替え)"]
    KeyRecon --> ViewportRecon["Viewport Reconciliation<br/>(本節、スクロール位置に基づく可視範囲の更新)"]
    ViewportRecon --> Materialized["Materialize済みUiNode<br/>(可視範囲+バッファのみ)"]
    Materialized --> Layout["レイアウトパス(§3.2)"]
    Layout --> Paint["ペイントパス(§5)"]
```

**可変長アイテムのスクロールアンカリング:** 可変長テキストでは概算値と実測値のズレによりスクロールバーが跳ね、上スクロール時にコンテンツがジャンプしうる。実測サイズのキャッシュと、現在画面上端に見えている特定アイテムを基準にレイアウトを固定する「スクロールアンカー」を要件とする。

```csharp
public static Element VirtualFor<T, TKey>(
    this Element container,                       // スクロールする軸がちょうど 1 つの箱。子は持たない（行 B4 で交差軸もスクロールできる箱にする、下の「付ける箱」）
    IReadOnlySignal<IReadOnlyList<T>> items,      // 論理的な全件（行にしない）
    Func<T, TKey> key,                            // 行の同一性（For と同じ）
    Func<IReadOnlySignal<T>, Element> render,     // 行を作る。For と同じく、行ごとの Scope の中で呼ぶ
    VirtualListState? state = null,               // 渡さなければ箱が自分で持つ
    VirtualOptions? options = null)
    where TKey : notnull;

public sealed record VirtualOptions
{
    public float CacheExtent { get; init; } = 250;   // 見える範囲の前後に持つ長さ（論理画素）
    public float? FixedExtent { get; init; }         // 行の大きさが固定なら、その値（測らない）
    public float? EstimatedExtent { get; init; }     // まだ測っていない行の見積もり。null は測った行の平均
}

public sealed class VirtualListState
{
    public ScrollState Scroll { get; }                       // 箱の ScrollState（§3.4.1）
    public IReadOnlySignal<IndexRange> VisibleRange { get; } // 見えている行の番号の範囲。layout の後に書く
    public void ScrollToIndex(int index, ScrollAlign align = ScrollAlign.Nearest);
}

public enum ScrollAlign : byte { Nearest, Top, Center, Bottom }

public static Element KeepAlive(this Element row, IReadOnlySignal<bool> keep);  // 範囲の外でも行を捨てない（表の行の中のセルと、列をまたぐ項目も同じ。行 V2D）
```

**identityをindexではなくItemKeyで管理する**: リストの先頭に要素が挿入されると全アイテムのindexがずれるため、`index`はviewport範囲計算（「今何番目から何番目が見えているか」）専用の値として扱い、ノードの同一性（どのUiNodeがどの論理アイテムに対応するか）は常にItemKey（`TKey`）で管理する。これにより`For`（§2.7）のkey reconciliationと`Materialized`の管理方式が一貫する。

アイテムが実際にレイアウトされ実測サイズが確定すると`MeasuredExtents`を更新し、以降の`VisibleRange`計算は概算値ではなく実測値を優先する。スクロール位置の計算は「オフセット→インデックス」ではなく`ScrollAnchor`（現在見えているアイテムとその相対位置）を基準に行うことで、リスト内容や実測サイズの変化があってもアンカーとなるアイテムが画面上の同じ位置に留まり続け、ジャンプを防ぐ。

**OS の文字の大きさが変わった時（行 AX11、§4.17「長い一覧」）:** 一覧は測った行の長さを全部捨て、見える行から測り直す（作り手の選択）。アンカーの行は、上のとおり画面の同じ所に残る。アプリが書いた `FixedExtent` は、その数のままにする（オーナーが決定、[Issue #2592 の 2 巡目の後半](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310412380)）

Viewport Reconciliation は §3.4.2 の3段階に従う。`Released` になったアイテムだけ §2.3 の Scope で Dispose する。`Cached` は materialize を維持し、Layout/Paint 対象から外すだけである。新たに可視範囲（および `CacheExtent`）に入ったインデックスだけ `render` して `UiNode` を生成する。レイアウトエンジン（§3.2）は、作った行のうち Active と Cached を layout する。Cached の行は、測るために layout するが、描かず、ヒットさせない（下の「P02e で入れる形」）。

**新規materializeノードのLayoutRoots登録先**: §2.10のフレーム実行サイクルは`Invalidation→Materialization→Layout`の順で流れるが、新規ノードはまだ一度もサイズ計測されておらず`LastAvailableSpace`を持たず、かつ自身がLayout Boundaryでもないため、**単独では`LayoutPass`の起点になれない**。

Viewport Reconciliationでノードの追加・破棄が発生した場合、Materialization層は新規ノード個々にではなく、そのコンテナである仮想化した箱（`.VirtualFor` を付けた箱）に対して`MarkDirty(listNode, Layout)`を発行し、続けて `OverwriteLayoutRequest(tree, listNode, containerSpace, LayoutReason.MaterializationChanged)` する（§2.4.1）。`EnqueueLayoutRoot` の同一ノード dedup は reason をマージする。`MarkDirty` が先に `IntrinsicSizeChanged` で積んでも `MaterializationChanged` で上書きされる。コンテナが正しい`AvailableSpace`を持って`LayoutRoots`に載り、配下の新規 materialize ノードへは通常の Layout パスの子孫走査で制約が伝わる。

Materialization はノードを生成するのでアリーナ配列の再確保が起こりうる。§2.5 の `ref` の寿命規則に従い、Materialization の前後で `ref` を持ち越さない。

**P02e で入れる形（P02e の Grill でオーナーが決定、Issue #606）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。Flutter のパスは `packages/flutter/lib/src/` から、Avalonia は `src/Avalonia.Controls/` から、GPUI は `crates/` から書く。

- **API と同一性:** `.VirtualFor(items, key, render, state, options)` は、`For`（§2.7）と同じく、項目の Signal とキーと `render` を受ける。行の同一性はキーで持つので、上に項目が足されても、行の状態とフォーカスが残る。比べた 3 つは、どれも番号で持つ。Flutter は `findChildIndexCallback` を渡さないと番号で行を合わせ、挿入で状態がずれる（`widgets/scroll_delegate.dart` 208〜211 行目）。Avalonia は移動を外して入れることとして扱い、入れ物を使い回す（`VirtualizingStackPanel.cs` 365〜380 行目、`Utils/RealizedStackElements.cs` 14〜17 行目）。GPUI の `ListState::splice` は番号の範囲を入れ替える（`gpui/src/elements/list.rs` 503〜549 行目）。キーは項目ごとに違う。`For` は同じキーを順に対応させるが、仮想化した並びはキーから番号を引く表を持つので、同じキーが 2 度来る項目の変化は `InvalidOperationException` として報告し、前の項目のままにする（#610 の実装）
- **付ける箱:** スクロールする軸（`Overflow.Hidden` か `Scroll`）がちょうど 1 つで、子の無い箱に付ける。縦でも横でもよい。Flutter と Avalonia は同じコードで両方の軸を扱う（`rendering/sliver_multi_box_adaptor.dart` 701〜725 行目、`VirtualizingStackPanel.cs` 213〜215 行目）。GPUI の `list` は縦だけで、ホイールの量の縦だけを使う（`list.rs` 916〜918 行目）。P02e では格子の仮想化を入れなかった。同じ大きさのタイルの格子は、行 P02e2 で `VirtualFor` の並べ方の 1 つとして足した（下の「タイルの格子」）
  - **行 B4 で広げること（行 B4 の Grill、Issue #1095。§13.1「一覧とデータの組」）:** 箱は、仮想化する軸のほかに交差軸もスクロールできる（1 巡目の 15）。交差軸は仮想化せず、行の交差軸の大きさは、箱の内容の幅か、行が求める幅の大きい方にする。表の行では、行の中のセルを見えている列と前後の `CacheExtent` の列だけ作る列の仮想化を足す（2 巡目の 7。範囲の外で持つセルと固定した列は、下の「2 軸の仮想化の残り」）。ほかに、作る範囲の外でも作って上に重ねる行（グループの見出しとツリーの祖先、2 巡目の 9・10）、ページの境目に止まるスナップ（1 巡目の 18、§3.4.1）、`VirtualListState` の 2 つの口（10 巡目、§3.4.2）を足す。両方の軸がスクロールする箱で仮想化する軸の決め方（`VirtualOptions.Axis`）、上に残す行の口（`VirtualOptions.StickyParent`）、スナップの口、`VirtualListState` の口の名前と形は、行 B4 の 3 巡目の 10・12・13・19 で決定（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）。列の仮想化の形は 3 巡目の 11 で決定（表が持つ列の範囲を各行のセルの入れ物が読む）。交差軸のスクロールと列の仮想化は、行 B4 の実装の 2 つ目（PR #1393）で入れた
    - **交差軸のスクロール（PR #1393）:** 両方の軸がスクロールする箱は、`VirtualOptions.Axis` が仮想化する軸を選ぶ。Axis が無いと `ArgumentException` で、箱がスクロールしない軸を選んでも同じである。Axis が null の時、片方の軸だけがスクロールする箱は今のままである。行の交差軸の大きさは、箱の内容の箱の大きさか、行を内容の大きさで測った値の大きい方である（測る値は layout のキャッシュが持つので、変わらない行は測り直さない）。箱の交差軸のスクロールの範囲は、layout した行（Active と Cached）のうち最も大きい行に、交差軸の padding を足した値である。範囲は作った行で変わるので、行の大きさが違う一覧では、縦にスクロールすると、行の出入りで横の範囲が動く。これは決めたとおりの振る舞いである。範囲を一覧の全部の行から出すには、作っていない行まで測ることになり、仮想化の意味が無くなる。横のスクロールは変換だけで、layout は走らない
    - **列の仮想化（PR #1393）:** `VirtualColumns` と `VirtualCells` で入れた。形は §13.1「一覧とデータの組」の「列の仮想化の Core の形」にある
- **行の並べ方（`LayoutAlgorithm.Virtual`）:** 箱は Block と Flex のほかの、新しい並べ方を持つ。行の交差軸の大きさは、箱の内容の箱の幅（横の並びなら高さ）にする。スクロールの軸の大きさは、行の内容で決まる。行が自分に書いた最小と最大は、両方の軸で効かせ、最小が最大に勝つ（2026-12-23 にオーナーが決定。記録は下の PR）。CSS のブロックの子が、伸ばした幅を自分の min と max に収めるのと同じである。% は、交差軸では内容の箱の幅を元にし、スクロールの軸では元が無いので効かない。`min-content` などの言葉は、ブロックの子と同じく行を測って解く。内容の箱より狭い行は、始まりの端に置く（margin の `auto` は、今のとおり 0 として読む）。固定の長さ（`FixedExtent`）の一覧では、行の位置は長さのとおりのままで、行はその場所の始まりに、自分の min と max に収めた高さで置く。最小が長さより大きい行は、次の行に重なってはみ出す。CSS のグリッドの、固定の高さのトラックの項目と同じである。決める前は、Box と縦の Flex の行は自分の幅の min と max を効かせ、横の Flex の行は効かせず、固定の長さの一覧は高さの min と max をどの行でも効かせなかった。行の margin は、その行の大きさに含める。行と行の間は、箱の `.Gap()` のその軸の値、箱の padding は並びの前後の余白である。スクロールできる範囲は、padding と、行の大きさの和と、間の和である。grow・shrink・wrap・justify は使わない。Flutter の `SliverList` は、交差軸を固定した制約で子を layout する（`rendering/sliver_list.dart` 56 行目、`rendering/sliver.dart` 492〜500 行目）。Avalonia は交差軸に伸ばし（`VirtualizingStackPanel.cs` 268〜270 行目）、GPUI は一覧の幅で layout する（`list.rs` 1268〜1270 行目）
- **大きさのキャッシュ:** 行を layout したら、その大きさをキーごとに覚え、番号の順の累積の和（Fenwick 木）を作り直す。累積の和は、位置から番号を引くのと、番号から位置を引くのに使う。まだ測っていない行は、`EstimatedExtent` か、null なら測った行の大きさの平均で見積もる。長さの限りが無い一覧では、始めが見えていない間、この平均を止める（下の「長さの限りが無い場所の一覧」の「見積もりの平均を止める時」）。Flutter は、作った行の平均に残りの数を掛ける（`widgets/sliver.dart` 1129〜1143 行目）。Avalonia も実測の平均を使い、最初の値は 25 画素である（`VirtualizingStackPanel.cs` 73 行目、806〜833 行目）。`FixedExtent` を渡した箱は、行を測らずに、位置を割り算で求める。Flutter の `itemExtent`（`rendering/sliver_fixed_extent_list.dart` 114〜123 行目）と GPUI の `uniform_list`（`gpui/src/elements/uniform_list.rs` 473〜483 行目）と同じである。項目が変わったときは、残ったキーの大きさを使い、消えたキーの大きさを捨てて、累積の和を作り直す。`ListSignal` で渡した並び（下の「並びの一部の差し替え」、行 P02e3）では、累積の和を要約を持つ B+ 木に持ち、差し替えた範囲だけを直す
- **スクロールの基準:** 位置は（最初に見える行のキー, その行の始めからのずれ）で持つ。上の行の大きさが見積もりから実測に変わっても、基準の行は画面の同じ位置に残る。`ScrollState.Offset`（画素）は、基準の行の累積の位置にずれを足した値で、layout の後の batch で書く（§3.4.1「layout が出す値を Signal に書く時」）。基準の行より上に見積もりの行が残っているうちは、この値も見積もりを含む。ホイールと `ScrollTo` が位置を画素で変えたときは、累積の和から基準を引き直す。GPUI は位置を（項目の番号, 項目の中のずれ）で持つ（`list.rs` 1430〜1438 行目）。Avalonia は、配置の後に基準の項目が動いた分だけ `Offset` を足す（`Presenters/ScrollContentPresenter.cs` 467〜525 行目）。Flutter には基準が無く、上の項目の見積もりの誤差は、`scrollOffsetCorrection` で位置を直して吸収する（`rendering/sliver_list.dart` 145〜162 行目）
  - **行の長さが 1 つも分からない間の位置（最初の layout の前。`EstimatedExtent` も `FixedExtent` も無い一覧）:** `ScrollToIndex` は、その行を最初に作って測り、測った後の長さで置き直す。`ScrollTo` の位置は、先頭の行を測るまで画素のまま持ち、測った後の長さでその位置の行を基準にする。見積もりを 0 として位置から行を引くと、どの位置も最後の行になる（[PR #1875](https://github.com/YUKIKEDA/XylemUI/pull/1875) のレビューの B2 で見つけた）
- **基準の行が消えたとき:** 項目の変化で基準の行のキーが消えたら、消える前の番号に今ある行を、ずれ 0 で基準にする。番号が末尾を越えたら、最後の行にする。項目を全部入れ替えて、残るキーが 1 つも無いときも同じである。GPUI は、基準が入れ替えた範囲の中なら、範囲の始めにずれ 0 で移す（`list.rs` 537〜548 行目）
- **作る範囲:** 見える範囲と、その前後の `CacheExtent`（既定 250 論理画素）の中の行を作る。範囲の中で見えない行（Cached）は、layout して測るが、描かず、ヒットさせない。Flutter の既定は 250 画素で（`rendering/viewport.dart` 289 行目）、範囲の中の行を layout し、描かない（`rendering/sliver_multi_box_adaptor.dart` 738〜743 行目）。Avalonia の `CacheLength` は見える長さの倍数で、既定は 0 である（`VirtualizingStackPanel.cs` 58〜60 行目）。GPUI の overdraw は画素で、測るだけで描かない。zed は 1000 画素をよく使う（`list.rs` 1066〜1114 行目、zed の `picker.rs` 668 行目）
- **フレームの中の段:** Materialization の段（§2.10）は、layout の前に、今の基準と大きさのキャッシュから作る範囲を決め、足りない行を作り、範囲の外の行を外す。作った行は、見積もりの大きさで並べる。layout の pass が大きさを測った後、次の 2 つのどちらかなら、同じフレームの中で Materialization と layout を繰り返す。2 回目以降は、作る範囲を伸ばす長さを前の回の 2 倍にする。見積もりが実測よりずっと大きくても、繰り返しの回数は足りない長さの対数で収まる（PR #607 のレビュー）。
  - **行が範囲を埋めていない（見積もりより小さかった）:** 仮想化した箱から下を並べ直す。
  - **pass が箱の大きさに使った内容の長さが、行を測った後の内容の長さと違う（Issue #1188 の項目 5a）:** 箱のスクロールの軸の大きさが内容で決まる時（長さが `Auto` の箱、列の中で flex の基準の大きさを内容で測られる箱など）、layout は、見積もりを含む内容の長さを箱の大きさに使う（`LayoutEngine.Virtual.cs` の `ComputeVirtual`）。測った行が見積もりより大きくても小さくても、その pass が使ったのは測る前の値である。そこで、pass が箱の大きさに内容の長さを使った箱ごとに、箱の layout が、行を測る前と測った後の内容の長さを比べる。2 つは同じ実行の中で、同じ gap と同じ横の大きさで取るので、違いは行を測ったことだけから来る。測るだけの実行で読んだ値とは比べない。箱の長さを知らない実行は、% の gap を 0 とするので、その値と比べると、内容の長さが箱の長さに依る一覧（% の gap、`FillsViewport`、タイル）で、いつまでも一致しない（PR #1724 のレビュー。% の gap の一覧は、毎フレーム 32 回の上限まで繰り返した）。違えば、箱の大きさが変わったとして親へ伝え（`IntrinsicSizeChanged`、§2.10）、親の layout の境界から並べ直す。比べるのは内容の長さどうしで、箱の長さとは比べない。flex で縮んだ箱は、箱の長さが内容の長さといつも違うが、内容の長さは行を測り終えれば変わらないので、繰り返しは止まる。スタイルが固定の長さを与える箱は、pass が内容の長さを使わないので、比べない。2026-12-23 より前は、最後の回で行を作らなければ繰り返しが終わり、列の中で、3 行が 40 ずつで見積もりが 20 の箱は、120 でなく 80 のままだった
  - **終わり方:** 1 つのフレームの中の 2 回目以降の Materialization は、行を足すだけで、範囲の外の行を外さない（外すのは次のフレームの 1 回目）。内部の選択（アプリから見える違いは無い）。オーナーに聞いた決定ではない。行を layout の外で作るので（下の「layout の外で作る理由」）、回ごとに外すと、外した行を次の回でまた作ることがあり、繰り返しが止まる保証が無くなるからである。Flutter 3.47.8 は 1 回の layout の中で範囲の外の子を捨て（`rendering/sliver_list.dart` 296 行目の `collectGarbage`）、Avalonia 12.1.4 も Measure のたびに範囲の前と後の入れ物を回収する（`VirtualizingStackPanel.cs` 967 行目と 1004 行目）が、どちらも layout の中で行を作る。作った行は回ごとに減らないので、行の数は項目の数で止まる。測った行の大きさは、内容が変わらない限り同じなので、新しい行を作らない回の後は内容の長さも変わらず、2 つ目の条件も止まる。回数の上限は 2026-12-23 より前と同じ、1 回目の pass の後に 32 回である（`WindowFrames.cs` の `MaxMaterializationRounds`）。範囲を伸ばす行の数は、1 回目が 1 行で回ごとに 2 倍になり、2^20 行で止まる（`VirtualBlock.cs` の `Wanted`）。32 回で伸ばせるのは合わせて 13,631,487 行である。この文は 2026-12-23 より前は「項目の数を上限とする」と書いていたが、実装は 32 回だった。上限に達して残った差は、次のフレームで直す
  - **見積もりが合う一覧の費用:** 2 つ目の条件は、pass の後に、内容の長さの 2 つの値を箱ごとに 1 回比べるだけである。見積もりが合っていれば、行を測っても内容の長さは変わらないので、足す pass は無い
  - **作る行の数:** 上限（`MaxHeight` など）を持つ箱では、見える長さが上限を超えないので、作る範囲は上限と前後の `CacheExtent` の中だけである。見積もりが小さすぎても、1 万行の一覧の全部の行は作らない。作るのは、測る前は（上限 + 2 × `CacheExtent`）÷ 見積もりの数まで、測った後は実際にその長さに入る数までである。上限も長さも持たない箱の行の作り方は、次の「長さの限りが無い場所の一覧」のとおり
  - **長さの限りが無い場所の一覧（決定。2027-01-02 にオーナーが推奨の案を選んで決定、[Issue #2400 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2400#issuecomment-8297414414)。2026-12-23 の「全部の行を作る」（PR #1724）を置き換える。採らなかった形は `docs/design-decisions.md` の同じ名前の節）:** 長さも上限も持たない箱を、長さの決まらない親（スクロールする列の中など）に置くと、箱は全部の行の長さになり、作る行は、周りの箱を通して見える範囲と、その前後の `CacheExtent` だけである。周りの箱が一覧に代わってスクロールする。
    - 見える範囲（内部の選択）: 箱から描画の根まで親をたどり、子を切り取る親の内側をすべて重ねて残る範囲である。親のスクロールの位置、変形、上の端に残る行のずれも入れる。上に重なって隠す物は数えない。Avalonia 12.1.4 の `EffectiveViewport` も、切り取る親をすべて重ねる（`LayoutManager.cs` 398〜438 行目）。WinUI は、スクロールする親だけを重ねる（`uielement.cpp` 4774 行目、`UIElementLayout.cpp` 14 行目）
    - 対象: layout が長さを中身から取り、その長さが行の合計と同じ箱だけである。長さや上限を書いた箱と、外側の箱に長さを限られた箱（長さか上限のある箱の中で、伸ばされる箱と、中身より短く縮める箱。間にほかの箱があってもよい。広がるだけで縮まない箱は、行が増えると中身の長さになるので、限られていない）は、自分でスクロールする。行が箱より短い間も同じである。限られているかは、今の行の合計でなく、箱から外へたどった style で決める（`UiTree.IsLengthGiven`）。合計で決めると、行が増えて上限を超えた時に、末尾への追従が途中で外れる（PR #2481 のレビュー）。対象の一覧が無い窓では、親をたどらない
    - 箱の長さ: 測った行の長さと、残りの行の見積もりの和である。見積もりが実際と違っても、見えている物は動かない（導いた。上の、基準の行でスクロールの位置を保つ決まりと同じ）。測って長さが変わった分だけ、同じフレームの描く前に、周りの箱のスクロールの位置を動かす。基準は、見える範囲の始めの行で、一覧が全部上へ過ぎた後は一覧の終わりである。一覧の始めが見えている時は動かさない。アプリが周りの部品を変えて動いた分は、補わない
    - 見積もりの平均を止める時（内部の選択）: `EstimatedExtent` が無い一覧の見積もりは、測った行の平均である（上の「大きさのキャッシュ」）。一覧の始めが見えていない間は、この平均を止め、始めが見えたら測った行の平均に戻す。止めないと、1 行測るたびに、上にある測っていない行の全部が平均の変わった分だけ動き、横に並ぶ一覧が大きくずれる（2,000 行の試しで、1 フレームに 206 画素）
    - 1 つの箱に一覧が並ぶ時（内部の選択）: 基準は 1 つで、見えている始めが最も上の一覧である。同じ高さなら先に作った方である（Avalonia も、左上に最も近い物を 1 つ選ぶ。`ScrollContentPresenter.cs` 910〜950 行目）。横に並ぶもう片方は、上へスクロールして初めて測る行の長さが見積もりと違う分だけ、ずれて見えうる
    - 初めのフレーム: 1 行を測り、周りの位置が決まってから、下の「作る行の数」の繰り返しで見える分を足す。描く前に終わる
    - 番号による移動（導いた）: `ScrollToIndex`・`ScrollToEnd`・`FocusIndex` と、矢印と PageUp・PageDown のキーは、周りの箱を動かして行を見せる。PageUp と PageDown の幅は、周りの箱の見える長さである。まだ測っていない行へ動かすフレームは、その行を基準にする。前に作る行が見積もりよりずっと長くても、目標の行は範囲の外へ出ない（内部の選択）。一覧の `Scroll` の位置は 0 のままで、`VisibleRange` は本当に見えている行である
    - 上の端に残る見出し（決定。[Issue #2400 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2400#issuecomment-8297688028)）: 見える範囲の上の端に残す。一覧の終わりが来ると、次の見出しと同じように押し出す（導いた）
    - `FollowEnd`（決定。同じコメント）: 一覧の終わりが見えている間は、周りの箱も動かして付いていく。少しでも上へスクロールすると止まり、終わりが見える所まで下へスクロールすると、また付いていく。動かす量（導いた）は、周りの箱が一番下にあれば一番下のまま、途中にあれば、一覧の終わりが見える分だけである。初めに出した時は、一覧の終わりが見えていれば付いていき、見えていなければ周りの箱は動かさない（導いた）
    - 慣性のスクロール（内部の選択）: 補正した分を、進行中の慣性の位置にも足す。長さのある一覧も同じである
    - 範囲を出た行は、長さのある一覧と同じく外され、行の中だけの状態は消える（下の「範囲の外へ出た行」）
  - **layout の外で作る理由:** 比べた 3 つは、どれも layout の中で行を作る（Flutter の `RenderSliverList.performLayout`、`rendering/sliver_list.dart` 46 行目。Avalonia の `MeasureOverride`、`VirtualizingStackPanel.cs` 188 行目。GPUI の `layout_items`、`list.rs` 1027 行目）。XylemUI は §2.10 の順と §2.5 の `ref` の寿命規則を守るため、layout の外で作り、繰り返す。位置の変化が作った範囲の中にとどまる間は、Materialization の段は何もしない。スクロールは §3.4.1 のとおり `TransformProp` だけで、作る行が変わらないフレームは割り当て 0 である
- **範囲の外へ出た行:** `CacheExtent` の外へ出た行（Released）は、行の Scope ごと捨てる。入れ物は使い回さない。次の 3 つの行は、範囲の外でも捨てずに持ち、layout も描画もヒットもさせない（Flutter の `keepAlive` の行と同じ。`rendering/sliver_multi_box_adaptor.dart` 373〜387 行目・418〜421 行目）。
  - フォーカスを持つノードを含む行。Avalonia はフォーカスのある入れ物を残し（`VirtualizingStackPanel.cs` 1151〜1155 行目）、Flutter の TextField はフォーカスがある間だけ自分を残す（`widgets/editable_text.dart` 2638 行目）。GPUI は `splice_focusable` で渡したフォーカスの項目を描き続ける（`list.rs` 507〜510 行目）
  - ポインタのキャプチャ（§7）か D&D の元（§7「ドラッグ＆ドロップ」）を持つノードを含む行。端の自動スクロールで、ドラッグしている行が範囲の外へ出ることがある
  - `.KeepAlive(keep)` の Signal が true の行。Flutter の `AutomaticKeepAlive` に当たる。比べた中で、アプリが行を残せるのは Flutter だけである。`KeepAlive` は `render` が返した行の根に付ける。行の中のノードに付けても行は残らない。範囲の外の行ごとに部分木をたどらず、表を 1 回引くだけで済むからである（#610 の実装）
  - 持った行に `Focus` か Tab の移動が見える所まで動かすことを求めたら（§7「Bring into view」）、その行の番号へ `ScrollToIndex(Nearest)` してから動かす。持った行には今の位置が無いからである
  - 使い回すのは比べた中で Avalonia だけで（`VirtualizingStackPanel.cs` 1158〜1161 行目）、使い回すと、項目に結び付いていない状態が別の項目に残る。Flutter と GPUI は作り直す
- **番号で動かす API:** `VirtualListState.ScrollToIndex(index, align)` は、その行の位置を累積の和から求めて基準を置き、次のフレームの Materialization で行を作る。その行を layout した後の batch で、測った長さで揃え直す。見積もりと違う長さの行でも、揃え方のとおりに置かれる（#614 の実装）。`ScrollAlign` は Nearest（見えていれば動かさない）・Top・Center・Bottom である。GPUI の `ScrollStrategy`（`uniform_list.rs` 84〜99 行目）と同じ 4 つにした。Avalonia は `ScrollIntoView(int)` を持つ（`VirtualizingStackPanel.cs` 635〜720 行目）。Flutter には番号で動かす API が無い。`VisibleRange` は、見えている行の番号の範囲で、layout の後の batch で書く。GPUI の `ListScrollEvent` の `visible_range` に当たる（`list.rs` 172〜184 行目）。矢印キーで動く部品（ListBox など）は、この 2 つを使う。並びが木から消えると、状態は並びを離す（Issue #1168。離さないと、消えた並びとその行が状態と一緒に残る）。その後に番号で動かすと、並びを作る前と同じく `InvalidOperationException` を投げる（決定、[PR #1706 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1706#issuecomment-7986780966)）
- **キーボードでの移動:** Tab は、作った行（Cached を含む）の中のフォーカスできるノードを、§7.1 の順でたどる。フォーカスしたノードを見える所まで動かすと、範囲がついて動くので、1 つずつなら並びの全部をたどれる。Flutter の Tab も作ったノードだけをたどり（`widgets/focus_traversal.dart` 590〜612 行目）、250 画素のキャッシュで 1 つずつ進む。たどる途中で、作った範囲の端の先にまだ項目があるときは、`IVirtualizedFocusHost`（§3.4.2）で、その場で次の行を作って続ける。作るのは、範囲の端から `CacheExtent` 1 つ分の長さまでで、その中にフォーカスできるノードが無ければ、Tab は並びを出る。上限が無いと、フォーカスできるノードの無い 1 万行に Tab が当たったとき、1 回のキーで全部を作る
- **a11y:** 行ごとに Active・Cached・持った行のどれかを持つ。a11y の木に Active の行だけを載せることと、項目の数と位置の報告、a11y へのフォーカスの知らせは、a11y の木を作る行 P02g で入れる（§3.4.2「v1 a11y との契約」）
- **回る一覧（行 B12 の回る列。スパイク S2 の後、2026-12-12 にオーナーが決定、[Issue #1002 のコメント 7646496854](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7646496854)）:** `VirtualOptions.Loop` の並びは、項目を軸に沿って 100 回くり返し、位置 i に項目 i mod n を見せる。Avalonia の回る列も、項目の 100 倍の長さを取って 50 周目から始める（`DateTimePickerPanel.cs` 442・446 行目、12.1.4）。S2 では、`VirtualFor` の項目を 100 倍にする形と比べた。その形は、行が範囲を出入りするたびに行を作って捨て、1 歩に 3,312 B（a11y の木ありで）を割り当てた。回る一覧は、項目の 1 周か、見える範囲に要るだけの周の行を輪として 1 度だけ作り、スクロールでは輪の行を並べ替えるだけにする（Avalonia も、見える所の外へ出た子を反対の端へ移して使い回す。同じファイルの 237・253 行目の `MoveRange`）。並びの割り当ては 0 B である
  - 行はどれも layout し、a11y の木に残す（決定（P1、2026-12-12、オーナーが推奨のとおりに決定、[Issue #1002 のコメント 7649045312](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7649045312)））。DatePicker と TimePicker の列だけは、次の「行を使い回す列」の形にする
  - **行を使い回す列（行 B14、Issue #1662）:** DatePicker と TimePicker の列は、見える行と、その前後に 1 行ずつだけを作り、スクロールでは作った行を次の項目に使い回す。年の列なら、201 行の代わりに、Fluent の 9 行の列で 11 行、見た目の無い 7 行の列で 9 行を作る
    - 決定（2026-12-23、オーナーが推奨のとおりに決定、[Issue #1662](https://github.com/YUKIKEDA/XylemUI/issues/1662)）: a11y の木に載せるのは、作った行だけにする。上の P1 を、この列について置き換える。列の項目の数と、行の 1 周の中の位置（「201 件中の何番目」）は今と同じに出し、矢印のキーですべての項目へ進める。見えない行を、支援技術から直接は探せない。WinUI は、すべての項目に peer を作る（3f2cbed9 の `dxaml/phone/lib/LoopingSelectorAutomationPeer_Partial.cpp` 135〜180 行目）。作った行は、前後の 1 行も含めて、どれも木に残す。項目が替わった行の節は作り直すが、節の入れ物は使い回すので、P1 で測った 1 歩 1,024 B の割り当ては起きない
    - 前後に持つ行は 1 行ずつにする（2026-12-23 にオーナーが推奨のとおりに決定、[#1713 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1713#issuecomment-7995414292)）。真ん中の行が半分ずれている間も、見える端まで行があり、アプリからは違いが見えないためである（a11y の木には、見えない行が上下に 1 行ずつ載る）。WinUI は見える長さの半分ずつを前後に持つ（同じ版の `LoopingSelector_Partial.cpp` 1081〜1110 行目）。Avalonia 12.1.4 は、見える行の外へ出た子を反対の端へ移す（`DateTimePickerPanel.cs` 237・253 行目）
    - 内部の選択（オーナーに聞いた決定ではない）: 使い回すのは、内部の指定を付けたこの列だけにする。アプリが `VirtualOptions.Loop` で作る一覧は、今のまま 1 周ぶん以上の行を 1 度だけ作る。アプリの行が中に持つ状態（開いた詳細など）が、別の項目に残らないためである
    - **行と項目の結び付き:** 位置から輪の中の場所を決め、窓（作る行の範囲）が動いた時は、窓を出た行だけが反対の端へ移り、その行の項目の Signal を新しい項目に書き直す。窓に残った行は、行も項目も変わらない。1 歩で書き直すのは 1 行である。端の近くから真ん中へ位置を戻す時は、項目の数の倍数だけ動かし、どの行も同じ項目のまま残す。輪の長さは項目の数で割り切れなくてよい
    - **項目が替わった行の a11y の節（導いた。Issue #1934 の終わりの条件「値を動かさない限り、ほかの行を読まない」）:** 行が別の項目に使い回される時は、a11y の節だけを新しい id で作り直す（内部の `UiTree.RenewAccessibility`。§4.4.1「別のものを指すようになった節」。カレンダーのセルと同じ）。支援技術の知る節の名前と番号は、変わらない。前は、UI のノードと一緒に節も使い回していたので、ナレーターが居る行の名前が変わった。12 か月の列の 1 月で End を押すと、ナレーターは「11月」と読んでから、選んだ「12月」を読んだ（Windows 11、日本語、2026-12-27。1 月の行が、12 月の 1 つ上の行に使い回されていた）。節を分けると「12月」だけになった（同じ日の試し）。WinUI は、すべての項目に別の peer を作る（上の決定に書いた行）。もとは、跳んだ時に真ん中の行だけを別の行にしていた。この形で要らなくなったので消した
    - 項目の数が作る行の数より少ない、回らない列（午前午後）は、今と同じくすべての行を作る。回る列で項目の数が少ない時（分の刻み 30 の 00 と 30）は、同じ項目が複数の行に出る
    - **行の状態:** 行の文字、a11y の情報、選んだ見た目は、項目の Signal から書く。ホバーは、動いた後のポインターの位置で決め直す。決定（2026-12-23、オーナーが推奨のとおりに決定、[PR #1713 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1713#issuecomment-7987552455)）: 押している間にその行が別の項目に替わったら、離しても Click にせず、何も選ばない
    - 決定（2026-12-23、オーナーが推奨のとおりに決定、[PR #1713 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1713#issuecomment-7987552455)）: `Item` が作った行も使い回す。`Item` の関数（DatePicker と TimePicker の、行の見た目を作る関数）は、作った行ごとに呼ばれ、行はほかの項目にも使われる。関数が受けるのは文字の要素と「選んだ見た目か」だけで、項目は受けないので、見た目だけを作る関数はそのまま使える
      - 関数の中で作った状態（Signal、開閉、数えた回数など）は、行に付いたまま別の項目へ移る。そういう状態を持っていたアプリは、`Item` の中から外す。ポインターの状態で変わる見た目は、自分の Signal でなく `.Hovered` と `.Pressed` で書く。選んだ値で変わる物は、部品の値の Signal を読んで、ポップアップの外か `Panel` の中に置く。項目ごとに違う見た目や状態を行に付ける方法は、今も無い（関数が項目を受けない）
      - このことを、`DatePickerOptions.Item` と `TimePickerOptions.Item` の XML ドキュメントに書く
      - リポジトリの中で `Item` を渡しているのは、Fluent のテーマと `DatePickerTests` の 1 か所である（`samples/`・`tests/`・`benchmarks/`・`src/` を検索）。どちらも項目ごとの状態を持たないので、関数は直さない。テスト（`Looks_ReceiveTheirParts`）は関数が呼ばれた回数（12 + 31 + 201）を確かめているので、期待する数だけを、作った行の数に直す
    - 決定（2026-12-23、オーナーが推奨のとおりに決定、[PR #1713 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1713#issuecomment-7987552455)）: 列の幅は、回しても変えない。幅を決めない列の幅は、layout した行の一番広いものになる（`LayoutEngine.Virtual.cs` の `WidestRow`）ので、見える行だけを作ると、「May」と「September」で幅が変わる。テーマが幅を決めない列は、開く時に、一番広い項目で幅を決める
      - **Fluent の列は、これを何もしない。** 幅をテーマが決めているので（`Fluent.DatePicker.cs` の `Column`）、整形するのは作った行（9 行の列で 11 行）の文字だけである
      - **幅を決めない列が整形する物:** 作った行の 1 つを見本にして、その列の項目の文字を順に入れ、行の幅を測る。見本のための行は足さない。整形するのは今のロケールの文字だけで、ほかの言語の文字は整形しない。既定の DatePicker なら、月 12、日 31、年 201 の文字を 1 回ずつである。測るのは、選んでいない見た目だけである。選んだ見た目は行に重ねて置くので（`Position.Absolute`）、今も列の幅には入らない。文字の数や桁では選ばない。字の幅は字ごとに違い（「May」と「July」、比例の数字）、一番長い文字が一番広いとは限らないからである。今の形も同じ文字を開くたびに整形し、行を作って並べているので、測るだけの形は今より多くの仕事をしない
      - **結果を取っておく:** 幅そのものでなく、どの項目が一番広いかを、部品が列ごとに持つ。鍵は、項目の文字の並び（ロケール、`Min`・`Max`、書式で決まる）と、`Item` の見た目の中に置いた後の文字のスタイル（フォント、大きさ、太さ、言語、行の高さ）である。鍵が同じなら、2 回目に開く時からは、その項目 1 つだけを測る。鍵が違うか、アプリがフォントを登録した後なら、次に開く時に全部を測り直す。`Item` の見た目だけが変わった時は、文字のスタイルが変われば鍵が違い、余白や枠だけなら、どの項目にも同じだけ足されるので、一番広い項目は変わらず、測り直した 1 つの幅が新しい余白を含む。そのため `Item` 自身は鍵に入れない。アプリ全体の表は持たない
      - 1 回目と 2 回目に開く時間と割り当てを、幅を決めない列でも測る（下の「測ること」）
    - **外からの ScrollIntoView では動かさない（導いた。Issue #1934 の終わりの条件「ナレーターが動いている時も、今の値が真ん中にある」）:** この列は、真ん中の行が値なので、スクロールの位置そのものが値である。読み上げソフトが行に ScrollIntoView（UIA の ScrollItem）を頼んでも、列は動かさず、列の箱を外側のスクロールで見える所へ動かすだけにする。行を選ぶのは Select と Invoke で、これは今までどおり列を回す。動かすと、見えない行を頼まれるたびに 1 行回って値が変わり、次の見えない行が作られる。2000 年の列（Fluent の 9 行）で上へ 10 行頼まれると、真ん中は 1990 年になる。Issue #1934 のナレーターの記録（1995 年から 1986 年まで 10 行を順に読み、真ん中が 1990 年）と同じ数である。ナレーターが ScrollIntoView を頼んだことは記録しておらず、数の一致からの見立てである。WinUI の `LoopingSelector` は違い、ScrollIntoView で頼まれた行を真ん中へ回し、値を変える（`dxaml/phone/lib/LoopingSelectorItemAutomationPeer_Partial.cpp` 276〜299 行目、`LoopingSelector_Partial.cpp` 2306〜2325 行目。3f2cbed9）。却下の記録「日付と時刻の部品」に書いた
    - **測ること:** 前と後の形で、DatePicker と TimePicker を開くフレーム（Fluent の列と、幅を決めない列。それぞれ 1 回目と 2 回目から）の時間・割り当て・節の数と、列の 1 歩と跳びの時間・割り当てを比べる（NativeAOT、排他のロック、3 回。前の値は `docs/benchmarks/b12-pickers.md`）。1 歩は、a11y の木ありでも 0 B にする。今の見えない行の文字は、開く時に整形が済んでいる。使い回す形では、初めて見える文字を回すフレームで整形するので、一度見た値だけでなく、初めて見る値でも 0 B かを測る
  - 行の長さは 1 つで、`FixedExtent` か、それが無ければ最初に layout した行の長さである
  - 項目の数が同じ更新では、輪の行を作り直さず、各行の Signal に、その位置の新しい項目を渡す。項目の数が変わると、輪を作り直す
  - 決定（P8、2026-12-12、オーナーが推奨のとおりに決定、[Issue #1002 のコメント 7649045312](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7649045312)）: 回る一覧の本体（`LoopBlock`）は型引数を持たず、NativeAOT は `VirtualFor` の型の組の数によらず 1 度だけ作る。項目の型に依ること（鍵の確かめ、項目、行ごとの Signal）だけを、小さな `LoopItems<T, TKey>` に置く。E2E の 3 つの型の組では、ILC の map で回る一覧の節点が 21,659 B 減り、型の組ごとの `List<Signal<T>>` などの型の表が 8,108 B 増えた。差し引き 13,551 B 小さい。行の時間と割り当ては変わらなかった（`docs/benchmarks/b12-pickers.md`）
  - 端に近づくと、輪の大きさの倍数だけ位置を真ん中へ戻す。どの行も同じ所に見えたままである（Avalonia は 50 周ぶん戻す。同じファイルの 240〜241・254〜255 行目）
  - ドラッグとフリングが終わると、真ん中の行を真ん中に揃えて止まる（Avalonia の `OnScrollGestureEnded`、同じファイルの 596〜603 行目）
  - `StickyParent` と `AccessibleParent` は受けず、`ArgumentException` を投げる
  - 内部の `VirtualOptions.ViewportRows` は、行の長さが分かった時に、箱の軸の長さをその行数にする。回らない列（年と午前午後）もこの形で作り（作る行は上の「行を使い回す列」）、最初の行の前と最後の行の後に半分の行数の余白を持つ。端の行も真ん中に来られる
- **確かめ方:**
  - Core: 1 万項目の並びで、作る行の数が見える範囲と `CacheExtent` の分だけになる。項目の数を 1 千・1 万・10 万に変えても、layout の pass で layout するノードの数が変わらない。上に項目を足しても、基準の行が画面の同じ位置に残り、行の状態とフォーカスが残る。見積もりと実測が違っても、上へスクロールしたときに基準の行が跳ばない。基準の行が消えたときの規則。範囲の外のフォーカスの行・キャプチャの行・`KeepAlive` の行が残り、それ以外が捨てられる（Scope の Dispose）。`ScrollToIndex` の 4 つの揃え方。`FixedExtent` の箱が行を測らない。Tab が並びの全部をたどり、フォーカスできるノードの無い行が続くと、上限で並びを出る
  - WARP: スクロールした後の行の画素。Cached の行が描かれない
  - 割り当て 0: 作る行が変わらないスクロールのフレーム（ホイールの配送を含む）
  - `VisibleRange` は、layout の後の batch で書く。layout の無いフレーム（範囲の中のスクロール）でも、layout の段の後に書く
  - 計測: `frames` に 1 万項目の並びを毎フレームスクロールする場面を足し、`For` で 1 万行を全部作る形と、フレームの段と layout の pass で比べる。行を作るフレームは、`render` の分を除いた割り当てを測る
  - サンプル: Todo の一覧を `.VirtualFor` に変え、D&D の並べ替えと端の自動スクロールがそのまま動く
  - PR は、作る範囲・大きさのキャッシュ・基準・Cached と持つ行（1 つ目）と、キーボード・`ScrollToIndex`・Todo（2 つ目）に分ける

**並びの一部の差し替え（行 P02e3。Grill の 1〜3 巡目でオーナーが決定、Issue #1277）:** 1 巡目の 9 つの問いと 2 巡目の 6 つの問い（問い 10〜15）は、2026-12-12 にオーナーがすべて推奨のとおりに決めた（問い 5 は (b)）。設計の PR #1297 で出した 3 巡目の 11 の問い（問い 16〜26）は、2026-12-13 にオーナーがすべて推奨のとおりに決めた。答えは [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1277#issuecomment-7652160760) と [2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/1277#issuecomment-7652237132) の Issue のコメントと、[3 巡目](https://github.com/YUKIKEDA/XylemUI/pull/1297#issuecomment-7655910814) の PR のコメントにあり、下では「問い N で決定」と書く。問いの答えに無くこの設計が選んだ 2 つの形（提案 A・B）も、2026-12-13 にオーナーが推奨のとおりに決めた（[PR のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1297#issuecomment-7656715884)）。上流は WinUI（microsoft-ui-xaml の `3f2cbed9`）、Avalonia 12.1.4、Flutter 3.47.8、zed v1.25.3、Avalonia TreeDataGrid の `914572f` で読んだ。

項目の Signal（`IReadOnlySignal<IReadOnlyList<T>>`）を渡す形は、変化のたびに並び全体を渡し直すので、`VirtualFor` はキーの配列とキーから番号への表と累積の和を作り直し（上の「大きさのキャッシュ」）、費用が行の数に比例する。行 B4 の実装の 6 つ目のツリーは、11,000 行の開け閉めで入力の段が約 0.33 ms で、約 17,000 行で §11.3 の入力の予算 0.5 ms に届く（見積もり、`docs/benchmarks/b4f-tree.md`「残る費用」）。この節は、変わった行の数に比例する費用で並びを変える口を足す。

```csharp
// XylemUI.Core に足す。型と作り方の名前は問い 14、操作の名前は問い 15、キーを型が持つことは問い 10 で決定。
// 読むメンバー（Get が自分を返すこと、IReadOnlyList<T>、構造体の列挙子、版の番号）は問い 23、IndexOf の公開は問い 16 で決定
public static class Signal
{
    public static ListSignal<T, TKey> CreateList<T, TKey>(ReadOnlySpan<T> items, Func<T, TKey> key) where TKey : notnull;
}

public sealed class ListSignal<T, TKey> : IReadOnlySignal<IReadOnlyList<T>>, IReadOnlyList<T> where TKey : notnull   // IReadOnlyList<T> は問い 23 で決定
{
    public IReadOnlyList<T> Get();               // 読んだ計算を依存にし、自分を返す（問い 23）
    public int Count { get; }                    // 問い 23
    public T this[int index] { get; }             // O(log n)。問い 23
    public Enumerator GetEnumerator();            // 葉を順に読む構造体の列挙子。割り当て 0（問い 23）
    public struct Enumerator : IEnumerator<T> { public T Current { get; } public bool MoveNext(); }   // 問い 23。版が変わった後の MoveNext は InvalidOperationException
    public int IndexOf(TKey key);                 // 無ければ -1（問い 16 で公開に決定。引く速さは問い 24 のキーの表で決まる）
    public void Splice(int start, int removeCount, ReadOnlySpan<T> items);   // 範囲の差し替え（問い 3・15）
    public void Set(ReadOnlySpan<T> items);       // 全体の置き換え（問い 3・15）
}

// ElementExtensions に足す。key の引数を持たない別の overload（問い 11）
public static Element VirtualFor<T, TKey>(this Element container, ListSignal<T, TKey> items,
    Func<IReadOnlySignal<T>, Element> render, VirtualListState? state = null, VirtualOptions? options = null) where TKey : notnull;
public static Element For<T, TKey>(this Element container, ListSignal<T, TKey> items,
    Func<IReadOnlySignal<T>, Element> render) where TKey : notnull;
public static Element For<T, TKey>(this Element container, ListSignal<T, TKey> items,
    Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element> render) where TKey : notnull;
```

- **公開と入れ方（問い 1・11）:** 口は公開する。比べた 3 つも公開している。WinUI の ItemsRepeater は、項目の元が知らせる変化を `ItemsSourceView` から受け（`controls/dev/Repeater/ItemsSourceView.cpp` 63〜67 行目、`ViewManager.cpp` 407〜537 行目）、Avalonia の `ItemsControl` は `INotifyCollectionChanged` を受け（`src/Avalonia.Controls/ItemsControl.cs` 97・639〜656 行目）、GPUI は `ListState::splice` を出す（`gpui/src/elements/list.rs` 503 行目）。`ListSignal` は key の引数を持たない別の overload で受ける。キーを決める所を型の 1 つにするためである。`ListSignal` は `IReadOnlySignal<IReadOnlyList<T>>` でもあるので、今の overload（key の引数を持つもの）にも渡せ、その時は今までどおり並び全体を比べる
- **型がシグナルであること（問い 2）:** `ListSignal` は項目とキーと変化を持つ。`Splice` と `Set` は、`Signal<T>.Set`（§2.2）と同じく読み手を dirty にし、Effect は一番外の batch の終わりに走る。`Splice` で範囲も項目も空なら何もしないことと、`Set` が前の並びと比べずにいつも読み手に知らせること（比べると O(n) になる）は、提案 A でオーナーが決めた（[PR のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1297#issuecomment-7656715884)。`Set` で前の並びと中身を比べ、同じなら知らせない形は退けた）。変化を受け取る Core と Primitives の部品は、Effect を待たずに、操作のその場で変化を受ける（下の「当てる時」）。この受け口は internal で、アプリが実装する変化の知らせのインターフェース（.NET の `INotifyCollectionChanged` の形）は出さない（問い 2 の (b) を退けた）。操作ごとに物を作らない（問い 2。TreeDataGrid は変化ごとに事象の引数と `ListSpan` を作る、`HierarchicalRows.cs` 318〜324・333〜353 行目）
  - **`Get` が自分を返す時に壊れるもの（問い 23 で決定）:** `Get` が同じ参照を返すと、参照で「並びが変わったか」を見るコードが変化を見落とす。今のコードに 2 つある。ListBox の Alt と矢印は、`ReferenceEquals(items.Get(), _items)` でアプリが並びを書いたかを見る（`src/XylemUI.Primitives/ListBox.Move.cs` 128 行目）。`ListSignal` の並びでは、`ListSignal` の版の番号（操作ごとに 1 増える）で見る。並びそのものを返す `Computed` は、既定の比較器（`EqualityComparer<T>.Default`、`src/XylemUI.Core/Reactive/Computed.cs` 170 行目）で前と同じ参照を等しいと見なし、読み手に知らせない。`ListSignal` を返す `Computed` には等しいと見なさない比較器を渡すと、`ListSignal` の XML ドキュメントに書く。版ごとに読み取り専用の窓のオブジェクトを返す形（変化ごとに 1 つ割り当てる）は、問い 23 で退けた
- **操作の種類（問い 3）:** 範囲の差し替え `Splice(start, removeCount, items)` と、全体の置き換え `Set(items)` の 2 つである。差し込みは `removeCount` 0、取り外しは空の `items` で書く。移動は外して足す。Avalonia（`VirtualizingStackPanel.cs` 365〜380 行目）と WinUI の ElementManager（`ElementManager.cpp` 349〜352 行目）も、移動を外して足すこととして扱う。同じ batch の中で外して足し直したキーは、行・選択・フォーカスを保つ（並び全体を渡し直した時と同じ）。ツリーは開け閉め 1 回を範囲 1 つで渡す。WinUI の TreeView は 1 行ずつ `InsertAt` して 1 行ずつ知らせる（`controls/dev/TreeView/ViewModel.cpp` 701〜709・867〜884 行目）
- **当てる時（問い 4）:** 差し替えは、操作のその場で、キーと位置の構造、作った行の番号、基準の行、`ScrollToIndex` の待ちに当てる。操作の直後の `FocusIndex`・`PositionOf`・`IndexAt` は新しい番号で答える。消えたキーの後始末（行の Scope を捨てる、フォーカスを外す、選択から外す、測った長さを捨てる）は、batch の終わりの Effect で 1 回だけ行う。そこで並びにまだ無いキーだけを消えたとする。比べた 3 つも、知らせを受けたその場で番号を直す（WinUI の `ViewManager.cpp` 407〜537 行目、Avalonia の `VirtualizingStackPanel.cs` 344〜385 行目と `Utils/RealizedStackElements.cs` 144〜183 行目、GPUI の `list.rs` 517〜548 行目）。記録を残して Materialization でまとめて当てる形（問い 4 の (b)）と、範囲を 1 つの覆う範囲にまとめる形（(c)）は退けた
  - 外したキーの行は、batch の終わりまで Scope を捨てずに持つ（この項は問い 17、次の項は問い 18 で決定）。並びの中に位置が無いので、layout も描画もヒットもさせない（持った行と同じ扱い）。batch の中で足し直されたら、その番号の行に戻る。外したキーの測った長さも、batch の中だけの小さい表（外した行の数に比例。batch の終わりに空にする）にキーで持ち、足し直されたら新しい番号に戻す。並び全体を渡し直した形と同じく、測った長さがキーについて動く
  - 基準の行のキーが外されたら、batch の終わりに決める。足し直されていればそのキーの行を基準にし、無ければ、その batch の最初の差し替えの前の基準の番号（末尾を越えたら最後の行）を、ずれ 0 で基準にする。上の「基準の行が消えたとき」の規則を、並び全体を渡し直した時と同じ番号で当てる。batch の終わりまでの仮の置き場所として、batch の中の基準は外された範囲の始めにずれ 0 で置く（この仮の置き場所は問い 18 の答えに無く、この設計が選んだ形で、batch の終わりの番号は上の規則で決まる）。GPUI の `splice` も、基準が外した範囲の中なら範囲の始めにずれ 0 で移す（`list.rs` 537〜548 行目）
- **同じキー（問い 13）:** `Splice` と `Set` は、操作ごとにその場でキーを確かめ、同じキーが 2 度になるなら呼んだ所へ `InvalidOperationException` を投げ、並びを変えない。`Splice` の中では、外す範囲のキーを先に除いてから入れる項目を確かめるので、同じ位置での置き換えは通る。別の位置への移動は、外す操作を先に呼ぶ。Flutter も、子の重複したキーを子の並びを作ったその場で確かめる（`widgets/debug.dart` 239〜250 行目、`widgets/framework.dart` 7178・7307 行目。debug だけ）。WinUI の `indexed_list` は同じキーを許す（`dxaml/xcp/inc/indexed_list.h` 20〜23 行目。項目をオブジェクトで見分けるため）。今の overload に項目の Signal で渡した並びは、上の「API と同一性」のとおり Effect で `InvalidOperationException` を報告し、前の項目のままにする。batch の終わりに確かめて戻す形（問い 13 の (b)）と、知らせて操作だけを捨てる形（(c)）は退けた
- **キーと位置を持つ構造（問い 5・10）:** `ListSignal` は、項目とそのキーを、要約を持つ B+ 木（zed の `SumTree` の形）に持つ。キーから葉への表と親への参照で番号を引く。キーの表は、bucket の配列を 85,000 バイト未満の区画に分けて 1 つずつ広げる線形 hash にする（問い 24 で決定）。O(1) で引け、一度に全部を作り直さない（`Dictionary` は行の数に比例する配列を持ち、11,000 行で約 264 KB の entries の配列が LOH に入り、容量を越える差し込みで O(n) の作り直しが起きるので、問い 9 と合わないので、問い 24 で退けた。HAMT も退けた。WinUI の `indexed_list` は、キーから区画への表を `std::unordered_multimap` で別に持つ、`indexed_list.h` 20〜23・332 行目）。`IndexOf`・`this[]`・差し替えは O(log n) で、差し替えはさらに外す数と入れる数に比例する。GPUI の一覧も、項目を要約（数・高さなど、`list.rs` 292〜299 行目）を持つ `SumTree` に持ち、`splice` は木を切ってつなぐ（503〜549 行目）。キーから番号への表は型の 1 つだけで、ListBox・`VirtualFor`・ツリーはそこから引く（問い 10）。WinUI の TreeView も、平らな並び（`indexed_list`、`TreeView/ViewModel.h` 34 行目）がキーの表を持ち、ListView はこの並びを項目の元にして（`TreeViewList.cpp` 383 行目）、番号を元に引かせる（`InspectingDataSource.cpp` 108〜128 行目、`ViewModel.cpp` 643〜653・806〜812 行目）
  - ツリーの行（決定、[#1312 の P1](https://github.com/YUKIKEDA/XylemUI/pull/1312#issuecomment-7665942014)）: ツリーの行の `ListSignal` だけは、キーから葉への表を持たない。行の項目が指す節のオブジェクト（§13.1「ツリーの行」）が、行の入っている葉を持つ。番号は、葉の中を項目で探し（葉は 64 個まで）、親への参照で根まで上って数える。キー（節のキー、深さ）から番号を引く `IndexOf` は、ツリーの節の表で節を引き、深さを確かめてから、その節の葉から数える。表を持つ形では、1 万の子を開け閉めする歩の時間の約 25 % が表の引き・足し・消しだった（`docs/benchmarks/p02e3-list-signal.md`）。ツリーは節を節の表に持つので、表が 2 つになっていた。ほかの `ListSignal` は表を持つ。internal の形で、公開の API は変わらない
  - 要約の置き場所（問い 25 で決定）: 問い 5 の答えは「要約は数・測った長さ・測った行の数」で、問い 10 の答えは「測った長さは VirtualFor が持つ」である。この 2 つを合わせるため、`ListSignal` の木は項目の数だけを要約に持ち、測った長さは表示ごとに違う（同じ並びを 2 つの一覧で見せる時など）ので、`VirtualFor` が並びと同じ範囲で差し替える 2 本目の B+ 木に持つ。要約は測った長さの和と測った行の数で、上の「大きさのキャッシュ」の 2 つの Fenwick 木に当たる。GPUI が 1 つの木に高さも持つのは、`ListState` が項目を持たないからである（`list.rs` 292〜299 行目。`splice` は 503 行目で数だけを受ける）。`ListSignal` を受けた `VirtualFor` は、キーの表も、長さのキーごとの表（上の「大きさのキャッシュ」）も持たない。持つのは、上の「当てる時」の batch の中だけの小さい表だけである
  - **読む側の割り当て（問い 23 で決定）:** スクロールと矢印のフレームで走る読み（位置から番号、番号から位置、`this[]`、`IndexOf`、列挙）は割り当てない。番号から位置と位置から番号は根から葉へ要約を足しながら降り、`IndexOf` は葉から親への参照で根まで上り、左の兄弟の数を足す。どれも木の深さに比例し、作業用の配列もスタックも作らない。GPUI の `SumTree` は持続的な木で（`crates/sum_tree/src/sum_tree.rs` 213 行目の `Arc<Node<T>>`）、要素 16 の固定のスタックを持つカーソルで読む（`cursor.rs` 32 行目）。この設計は親への参照とキーの表を持つ、その場で変える B+ 木なので、GPUI の形とは違う。理由は 2 つある。キーから番号を引くには葉から上る親への参照が要り、共有される持続的な節はただ 1 つの親を持てない。持続的な木は差し替えごとに根までの O(log n) の節を写して割り当てるが、古い版を読む使い手がいない（読み手は今の版だけを読む）ので、その写しが要らない
  - 今の overload（key の引数を持つもの）に `ListSignal` を渡した時の全体の比較は、インデクサーで読むと O(n log n) になる。Core の `ForBlock` と `VirtualBlock` は、`ListSignal` なら葉を順に読む列挙子で O(n) で読む（問い 23 の列挙子）
  - 設計の PR（行 P02e3）で、WinUI の `indexed_list` の形（64 個までのブロックと始めの位置の目録とキーからブロックへの hash、`indexed_list.h` 6〜23・69・324〜350 行目）と並べて、10 万行と 100 万行への差し込みと取り外し（1 行と 1 万行）、`IndexOf`、1 万件のスクロールのフレームで位置を引く時間を、NativeAOT の Release で測った（問い 5）。`indexed_list` の形が予算の中で速ければ問い直す、としていた。平らな配列を memmove でずらして O(n) で作り直す形（問い 5 の (c)）は、費用が行の数に比例するので退けた。測った結果（`docs/benchmarks/p02e3-structure.md`）では、どの形も予算に収まり、差し替えは B+ 木が速く（100 万行で 3〜43 倍）、`IndexOf` とスクロールの問い合わせは `indexed_list` の形が 1 回あたり 18〜208 ns 速かった。設計の「予算の中で速ければ問い直す」に当たるので問い 26 で問い直し、B+ 木のままにすると決めた（問い 26 で決定）。読みの遅れは予算 0.5 ms の 0.05 % 未満で、100 万行の `indexed_list` の形は、区画の配列と区画の Fenwick 木（それぞれ約 125 KB）が LOH に入り、問い 9 と合わない
- **作った行と a11y と上に残る行:** 差し替えの範囲より後ろの作った行は、番号をずらす（作った行の数に比例。WinUI の `ViewManager.cpp` 407〜451 行目、Avalonia の `RealizedStackElements.cs` 144〜183 行目と同じ）。上に残る行（`StickyParent`）と a11y の入れ子の口（`AccessibleParent`・`AccessibleItem`・`AccessiblePlace`・`AccessibleCount`）は、今までどおり番号で部品に引く。部品の番号の対応も `ListSignal` の差し替えで直るので、差し替えの後の選択・フォーカス・a11y の位置と数・上に残る祖先は、並び全体を渡し直した時と同じになる（行 P02e3 の受け入れ）。a11y の木の変化の知らせは、今までどおり AccessKit が木の差から作る
- **`For`（問い 12）:** `For` も `ListSignal` を受ける overload を持ち、差し替えの範囲の行だけを作る・消す・動かす。ただし、§2.7「木の操作と `Unlink`」の行の順の配列は、途中に入れると後ろをずらす（memmove、後ろの行の数に比例）。番号を受ける overload（`Func<IReadOnlySignal<T>, IReadOnlySignal<int>, Element>`）では、差し替えより後ろのすべての行の番号のシグナルを書き直すので、後ろの行の数に比例する。Avalonia も、差し込みと取り外しの後ろのすべての子の番号を直す（`Presenters/PanelContainerGenerator.cs` 61〜62・83〜84 行目）。`For` は全部の行を作る一覧なので、行の数は作ったノードの数でもある。上の §2.7 の差分（Vue の 5 段と最長増加部分列）は、今の overload に渡した並びだけで走る。Avalonia の仮想化しない一覧も、範囲の Add と Remove を子の差し込みと `RemoveRange` で直す（`Presenters/PanelContainerGenerator.cs` 43〜120 行目）
- **使う部品（問い 12）:** ListBox（グループのある overload を含む。問い 1）とツリー（`roots` と `children`）が、この行で受ける。まだ無い部品（表、列のあるツリー、列で階層を見せる一覧、FlipView、PropertyGrid、GridView、NavigationView）は、それぞれの実装の PR で `ListSignal` を受ける overload を持つ（§13.1「一覧とデータの組」と「ナビゲーションの組」）
- **割り当て（問い 9）:** 差し替えの割り当ては、行の分のほかは変わった行の数に比例してよい（B+ 木の葉と節）。LOH には入れない（85,000 バイト以上の配列を作らない）。キーの表は区画に分けた線形 hash でこれを守る（問い 24）。ツリーが節を開く時に差し込む行は、外から渡す `ReadOnlySpan<T>` の配列に集めると、見えている子孫が約 10,000 を越えた時にその配列が LOH に入る。そこで Primitives の部品は、internal の口で、集めた順に葉へ直に書く（配列を作らない。提案 B でオーナーが決定、[PR のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1297#issuecomment-7656715884)。公開の `Splice` に配列を渡して書く形は退けた）。今のツリーは開け閉めのたびに 11,000 行で LOH の配列を 2 つ作り、40〜50 歩に 1 回 gen2 の GC が起きた（`docs/benchmarks/b4f-tree.md`「開け閉めの直し 2」）
- **スレッド:** `Signal.CreateList` と `ListSignal` のどのメンバーも UI スレッドで呼び、ほかのスレッドからは `InvalidOperationException` を投げる（§2.12。§2.2「UI スレッド専用の属性」の `[UiThreadOnly]` を付ける）。ほかのスレッドで読み込んだ項目は、メッセージで UI スレッドへ渡してから差し替える
- **確かめ方:**
  - Core（ヘッドレス）: `Splice` と `Set` の範囲・空の操作・範囲の外（`ArgumentOutOfRangeException`）・同じキー（投げて並びが変わらない、同じ位置の置き換えは通る）。`IndexOf` と `this[]` が並びと合うこと。差し替えの後、作った行の番号・基準の行・`ScrollToIndex` の待ち・測った長さが、同じ並びを今の overload に渡した時と同じになること（ランダムな差し替えの列で両方を比べる）。batch の中で外して足し直したキーの行の Scope とフォーカスが残ること。`For` の作る・消す・動かす
  - Core（ヘッドレス、続き）: キーの表の区画が 100 万行でも 85,000 バイト未満であること。列挙子が版の変わった後の `MoveNext` で `InvalidOperationException` を投げること。読む側（位置から番号、番号から位置、`this[]`、`IndexOf`、列挙）が割り当てないこと
  - Primitives: ListBox とグループのある ListBox とツリーで、差し替えの後の選択・フォーカス・Tab の止まり・a11y の位置と数・上に残る祖先が、並び全体を渡し直した時と同じになること。ListBox の Alt と矢印の移動が、`ListSignal` の並びでは版の番号で並びの変化を見ること。ツリーの開いた節の集合とチェックの集合（HAMT）が、ランダムな足し引きで `HashSet<T>` と同じ中身を持ち、前の集合を変えないこと。ツリーが鎖の変えたキーだけを読んでも、全部と比べた時と同じ行になること
  - 費用（`XylemUI.E2E` の `tree` の場面）: 開け閉めの歩の入力の段の時間と、行を除いた割り当てを、11,000・100,000・1,000,000 行で測る（問い 8）。開け閉めする節の子の数は同じにし、費用が行の数で変わらないことを示す。1 万の子の節を開く歩は、変わった行の数に比例することを示す。PR #1273 の値を基準にする。`listbox` の場面（1 万件）のスクロールと矢印のフレームが、B+ 木にしても前と範囲が重なり、割り当てが 0 のままであること（Zero-Alloc のヘッドレスのテストでも確かめる）

**タイルの格子（行 P02e2。Grill の 1 巡目と 2 巡目で、2026-12-21 にオーナーがすべて推奨のとおりに決定、Issue #1503）:** 問い P1〜P6 の答えは [Issue #1503 の本文](https://github.com/YUKIKEDA/XylemUI/issues/1503)、P7〜P11 の答えは [Issue #1503 のコメント 7900436409](https://github.com/YUKIKEDA/XylemUI/issues/1503#issuecomment-7900436409) にある。どの答えも、オーナーがセッションの中で尋ねられ、推奨の案を選んだものである。下では、決まった項に「P1 で決定」のように問いの番号を書く。型と欄の名前、既定、答えに無い細部は、設計の PR #1505 の提案 1〜13 としてオーナーに尋ね、2026-12-21 にオーナーがすべて推奨のとおりに決めた（[PR #1505 のコメント 7900628109](https://github.com/YUKIKEDA/XylemUI/pull/1505#issuecomment-7900628109)）。下では、その項に「提案 N で決定」と書く。上流は、WinUI を microsoft-ui-xaml の `3f2cbed9`、Flutter を 3.47.8（`packages/flutter/lib/src/` から書く）、GTK を 4.18.6（`gtk/` から書く）、Avalonia を 12.1.4（`src/Avalonia.Controls/` から書く）で読んだ。

同じ大きさのタイルを、見える分だけ作って並べる（写真の一覧、絵文字の選択）。行 B4 の GridView（§13.1「一覧とデータの組」、実装の 12 番目）と、行 B8 の絵文字の選択（§13.1、行 B8 の実装の 8 つ目）が、この上に作る。下では、タイルが並ぶ一筋を**段**と呼ぶ。縦にスクロールする格子では横の一段、横にスクロールする格子では縦の一列である。`VirtualFor` の「行」は、今までどおり項目 1 つの要素を指す。

```csharp
// XylemUI.Core に足す。置き場所は P1、列の数は P2、タイルの長さは P3、向きは P4、行を占める項目は P5、余りは P7、間隔は P8 で決定。
// 型と欄の名前と既定は PR #1505 の提案 1、MaxColumns の既定は提案 2、受けない組み合わせは提案 3 で決定
public sealed record VirtualOptions
{
    // …今の欄…
    public TileLayout? Tiles { get; init; }        // null（既定）なら今の一覧。値があれば、項目をタイルの格子に並べる
}

public sealed record TileLayout
{
    public int? Columns { get; init; }             // 段の中のタイルの数（1 以上）。MinTileExtent とどちらか 1 つ（P2）
    public float? MinTileExtent { get; init; }     // タイルの交差軸の最小の長さ。段の中の数をここから数える（P2）
    public int MaxColumns { get; init; } = int.MaxValue;   // MinTileExtent で数えた数の上限（P2）
    public float? TileExtent { get; init; }        // タイルの主軸の長さ。AspectRatio とどちらか 1 つ（P3）
    public float? AspectRatio { get; init; }       // 交差軸の長さ ÷ 主軸の長さ（P3）
    public float MainSpacing { get; init; }        // 段と段の間（P8）
    public float CrossSpacing { get; init; }       // 同じ段のタイルの間（P8）
    public TileStretch Stretch { get; init; } = TileStretch.Fill;     // 交差軸の余り（P7）
    public TileJustify Justify { get; init; } = TileJustify.Start;   // Stretch が None の時の段の揃え（P7）
    public Func<int, bool>? FullLine { get; init; } // 段を 1 つ占める項目（P5）。フレームの道で呼ぶ
}

public enum TileStretch : byte { Fill, None }
public enum TileJustify : byte { Start, Center, End, SpaceAround, SpaceBetween, SpaceEvenly }
```

- **置き場所（P1 で決定）:** 新しい要素は作らず、`VirtualFor` の並べ方の 1 つにする。項目ごとにキー、Scope、行を持つ。行を占める項目が無ければ、段の中の数を n として、項目 i を i / n 番目の段の i % n 番目に置く。ListBox の選択、`FocusIndex`、`PositionOf`、`ListSignal` の `Splice`、上に残る行（`StickyParent`）、囲んで選ぶ四角を重ねる子（§13.1「囲みの四角の見た目」）は、そのまま使える
  - WinUI の ItemsRepeater は、同じ要素の Layout を替えて格子にする（`UniformGridLayout : VirtualizingLayout`、`controls/dev/Repeater/ItemsRepeater.idl` 434 行目）。GTK の GridView と ListView は、同じ `GtkListBase` の上にあり、フォーカスの動かし方だけを替える（`gtkgridview.c` 1091〜1092 行目）。Flutter の `RenderSliverGrid` は、`SliverList` と同じ `RenderSliverMultiBoxAdaptor` を継ぐ（`rendering/sliver_grid.dart` 561 行目）。Avalonia 12.1.4 には仮想化する格子が無い。仮想化するパネルは `VirtualizingStackPanel` と `VirtualizingCarouselPanel` だけで、`WrapPanel` は仮想化しない
  - **受けない組み合わせ（PR #1505 の提案 3 で決定）:** `Tiles` は `Loop`・`FixedExtent`・内部の `FillsViewport` と `ViewportRows` と一緒には受けず、`ArgumentException` を投げる。行の中の列の仮想化（`VirtualColumns`）も、タイルの格子の行には使えない。タイルの格子の箱に `.Gap()` を付けた時も投げる。間隔の元を `TileLayout` の 2 つの欄だけにするためである
- **段の中の数（P2 で決定）:** `Columns` で固定するか、`MinTileExtent` から数える。数える時は、交差軸の内容の箱の長さを W、`CrossSpacing` を s、`MinTileExtent` を m として、n = floor((W + s) / (m + s)) とし、1 から `MaxColumns` の間に収める。WinUI の `UniformGridLayout` の MinItemWidth と MaximumRowsOrColumns（`controls/dev/Repeater/UniformGridLayout.cpp` 333〜352 行目）、GTK の min-columns と max-columns（`gtkgridview.c` 620〜638 行目）と同じ形である。`MaxColumns` の既定は上限なしで、WinUI の `MaximumRowsOrColumns` の既定 -1（`ItemsRepeater.idl` 452〜453 行目）と同じである（PR #1505 の提案 2 で決定）。GTK の既定は 7（`gtkgridview.c` 42 行目）である。Flutter の `SliverGridDelegateWithMaxCrossAxisExtent` は、最大の長さで割って切り上げる（`rendering/sliver_grid.dart` 504〜508 行目）。この形は採らなかった
- **タイルの長さ（P3・P7 で決定）:** タイルは測らない。交差軸の長さ c は、`Stretch` が `Fill` なら c = (W − s(n − 1)) / n で（Flutter、`rendering/sliver_grid.dart` 509〜513 行目）、`None` なら `MinTileExtent` である。主軸の長さは `TileExtent` か、c ÷ `AspectRatio` である（Flutter の `mainAxisExtent` と `childAspectRatio`、同じファイルの 514 行目）。タイルの行は、この 2 つの長さ（margin を引いた長さ）を、タイルが自分に書いた最小と最大に収めて layout し、自分の場所の始まりに置く。最小が最大に勝つ。Chrome のグリッドの、伸ばした項目と同じである（Chrome for Testing 159、ページ `grid_stretched_item_*`。最大 60 × 30 の項目は 100 × 50 の場所の左上に 60 × 30、最小 120 × 80 の項目は場所をはみ出して 120 × 80、最小 80 と最大 40 の項目は 80）。一覧の行の決定（上の「行の並べ方」）に合わせた形である。WinUI は最初の項目を測って全部の大きさにする（`controls/dev/Repeater/UniformGridLayoutState.cpp` 58〜61 行目）。この形は採らなかった。最初の項目がほかと違うと崩れ、測るためだけにタイルを作ることになる。`Columns` と `Stretch.None` を一緒に渡すと、交差軸の長さの元が無いので `ArgumentException` を投げる（PR #1505 の提案 3 で決定）
- **交差軸の余り（P7 で決定）:** 既定は、タイルを伸ばして段を埋める。これは Flutter の既定で（`rendering/sliver_grid.dart` 509〜512 行目）、WinUI は `ItemsStretch` の値の 1 つとして Fill を持つ。WinUI の既定は伸ばさない None で、揃えは Start である（`ItemsRepeater.idl` 448〜451 行目）。P7 を尋ねた時は WinUI の Fill を既定の根拠に挙げていたので、この訂正を伝えて確かめ直し、2026-12-21 にオーナーは既定で伸ばすことを変えなかった（[PR #1505 のコメント 7900628109](https://github.com/YUKIKEDA/XylemUI/pull/1505#issuecomment-7900628109)）。`Stretch.None` では、タイルの大きさを保ち、段の中を `Justify` で揃える（WinUI の `ItemsJustification`、`ItemsRepeater.idl` 88〜105 行目）。最後の欠けた段は、ほかの段と同じ列の位置に置き、列をそろえる（PR #1505 の提案 4 で決定）
- **間隔（P8 で決定）:** 主軸と交差軸で別の値にする。`MainSpacing` は段と段の間、`CrossSpacing` は同じ段のタイルの間である（Flutter の `mainAxisSpacing` と `crossAxisSpacing`、WinUI の `MinRowSpacing` と `MinColumnSpacing`、`ItemsRepeater.idl` 444〜447 行目）。箱の padding は、今の一覧と同じく、並びの前後と交差軸の両側の余白である
- **向き（P4 で決定）:** 縦と横の両方を持つ。主軸は、箱のスクロールする軸か `VirtualOptions.Axis` の軸である。横にスクロールする格子では、タイルは上から下へ並び、段は左から右へ進む。Flutter の `scrollDirection`、WinUI の `Orientation`（`ItemsRepeater.idl` 438〜439 行目）、GTK の orientation と同じである。右から左の書字で交差軸を逆にすること（Flutter の `reverseCrossAxis`、`rendering/sliver_grid.dart` 217 行目）は、行 P03b3 で入れる（§3.5「横のスクロール」）
- **段を占める項目（P5 で決定）:** `FullLine(i)` が true の項目は、段を 1 つ占め、交差軸の長さいっぱいに置く。前の段は、欠けたままそこで終わり、次の項目は新しい段から始まる。グループの見出しに使う。段を占める項目の主軸の長さは、今の一覧の行と同じく測り、大きさのキャッシュに持つ（測る前は `EstimatedExtent` か、測った見出しの平均）。上に残す見出しは `StickyParent` で渡す。§13.1 は、GridView に上に残るグループの見出しを持たせると決めている（「グループの見出し」、2 巡目の 9）。WinUI の ItemsWrapGrid は、同じパネルの中にグループの見出しを置く（`dxaml/xcp/dxaml/lib/ItemsWrapGrid_Partial.cpp` 142〜145 行目の `GroupHeaderPlacement`）。キーで動く時は、見出しと項目の間を行き来する（`dxaml/xcp/components/moco/lib/WrappingLayoutStrategyImpl.cpp` 506〜540 行目）。GTK の GridView は見出し（section）を持たない（`prepare_section` は `gtklistview.c` 205・858 行目の ListView だけにある）。Flutter の `SliverGridRegularTileLayout` は、置く場所を番号だけから求める（`rendering/sliver_grid.dart` 246〜254 行目）。そのため、見出しは格子の外に、別の sliver として並べることになる
- **段のキャッシュ（P10 で決定、作りは PR #1505 の提案 5 で決定）:** 位置は段ごとに持つ。段を占める項目が無ければ、段 k の始めは padding + k × (タイルの主軸の長さ + `MainSpacing`) で、番号と位置の行き来は割り算でできる（今の `FixedExtent` と同じ）。段を占める項目があれば、並びを、段を占める項目で区間に分ける。k 個のタイルの区間は ceil(k / n) 段を取る。区間ごとに（項目の数、段の数、長さ）の要約を持ち、区間を要素にした B+ 木に置く（区間の B+ 木。実装の PR で、2026-12-21 にオーナーが決定）。木は、今の大きさのキャッシュ（`LengthTree`）と同じ形（葉に 64 個、枝に 16 本）で、要約を型の引数にした共通の B+ 木（`SummedTree<TItem, TSummary, TOps>`）を両方が使う。`LengthTree` はこの共通の木の上に書き直した。段を占める項目の数を g とすると、番号と位置の行き来も、見出しの差し入れと取り除きも O(log g) で、配列を大きく取らないので LOH に置くものも無い。オーナーは、区間を Fenwick の配列に置く案（見出しの差し入れのたびに配列を作り直す）などとこの形を比べ、この形を選んだ。段の中の数 n が変わると、区間の段の数と長さを作り直す。P10 の決定は O(段の数) だが、この作りでは区間の数に比例する。`ListSignal` の `Splice` は、差し替えた範囲の区間の要約だけを直す
- **番号の API（P9 で決定）:** 公開の API は項目の単位のままである。`PositionOf(i)` は項目 i の段の始め、`IndexAt(position)` は位置の段の最初の項目を返す。`VisibleRange` は項目で数え、見えている最初の段の最初の項目から、最後の段の最後の項目までになる。`FocusIndex` と `ScrollToIndex` は項目に働き、`ScrollAlign` は項目の段を揃える。段と、段の中の位置という 2 次元の位置は、公開の API に出さない。GridView のキーと囲んで選ぶ四角（§13.1「GridView」）が要る、項目の段の中の位置、段の始めと終わりの番号、作っていない項目の矩形は、Core の internal の口（`IVirtualHost`）で Primitives に渡す（PR #1505 の提案 7 で決定）
- **作る範囲:** 見える範囲と、その前後の `CacheExtent` の中の段を作り、その段のタイルを全部作る。Cached の扱いと、範囲の外でも持つ行（フォーカス、キャプチャ、`KeepAlive`、内部の `KeptIndex`）は、今の一覧と同じである
- **段の中の数が変わるリサイズ（P10 で決定）:** 作ったタイルは作り直さない。Scope も残し、置き直すだけにする。段のキャッシュは作り直す。基準は（見えている最初の項目のキー、その段の始めからのずれ）で持つ。段の中の数が変わった後も、基準の項目の段が画面の同じ位置に来るように置く（PR #1505 の提案 6 で決定）。このフレームの時間を測る（下の「測ること」）
- **a11y:** 行の節は、今の一覧と同じく並びの子にし、位置と数の口（`AccessiblePlace`・`AccessibleCount`・`AccessibleParent`）もそのまま使う。Core は、タイルの格子のために新しい役を持たない。GridView の役と位置は §13.1「GridView」にある
- **キー:** Core は矢印を扱わない。Tab で作った行をたどる規則は、今の一覧と同じである。矢印の動きは GridView が持つ（§13.1「GridView」）
- **割り当て:** 行を作らないフレーム（スクロール、範囲の中のホイール）は 0 B である（Issue #1503 の受け入れ条件）。段の中の数が変わるフレームは、段のキャッシュの配列を使い回し、配列が足りなくなって広げる時だけ割り当てる（PR #1505 の提案 8 で決定）
- **入れないもの（P6 で決定）:** 大きさの違うタイル（WinUI の `LinedFlowLayout`、`ItemsRepeater.idl` 557 行目、揃えと伸ばし方は 109〜125 行目）とメイソンリーは、名前のある別の行にした。大きさの違うタイルは行 P02e4 で、下の「揃えた段のタイル」に設計がある。メイソンリーは行 P02e5 である。この行は同じ大きさのタイルだけを扱う
- **確かめ方:**
  - Core（ヘッドレス）: `Columns` と `MinTileExtent` での段の中の数（floor と、1 と `MaxColumns` で抑えること）。`Fill` と `None` と `Justify` の 6 つの値で置く場所。`TileExtent` と `AspectRatio`。段を占める項目が段を切り、欠けた段が残ること。縦と横の格子。`PositionOf`・`IndexAt`・`VisibleRange`・`FocusIndex`・`ScrollToIndex` の項目の単位の意味。作る段の数が見える範囲と `CacheExtent` の分だけになること。リサイズで段の中の数が変わっても、作ったタイルのノードと Scope が残ること。`ListSignal` の差し替えの後の置く場所が、並び全体を渡し直した時と同じになること。受けない組み合わせの `ArgumentException`。行を作らないスクロールのフレームが割り当てないこと（Zero-Alloc のテスト）
  - WARP: 縦と横の格子、`None` と `Center`、段を占める見出しの画素
- **測ること（P11 で決定）:** `XylemUI.E2E` に場面 `tilegrid` を足す。1 万タイルで、`Columns` の形と `MinTileExtent` の形を測る
  - スクロールのフレームの段ごとの時間と割り当て。行を作らないフレームは 0 B である
  - 段の中の数が変わるリサイズのフレーム
  - 遠くへの `ScrollToIndex`
  - 段のキャッシュを 100 万タイルでも測る。段を占める項目がある時の、作り直しの時間とメモリと、番号と位置の行き来の時間である
  - NativeAOT の Release で、`bench` の規則のとおり測る。場面は、`flipview` と同じくウィンドウも GPU も使わない（P11 は窓を開くとして、走らせる前にオーナーに時間帯を伝えると決めていた。場面ができた後、2026-12-21 にオーナーがこの形に書き換えると決めた。[PR #1510 のコメント 7903910371](https://github.com/YUKIKEDA/XylemUI/pull/1510#issuecomment-7903910371)）。記録は `docs/benchmarks/p02e2-tile-grid.md` に書く（PR #1505 の提案 9 で決定）

**揃えた段のタイル（行 P02e4。Grill で、2026-12-22 にオーナーがすべて推奨のとおりに決定、Issue #1554）:** 問い 1〜8 の答えは [Issue #1554 の本文](https://github.com/YUKIKEDA/XylemUI/issues/1554) にある。どの答えも、オーナーがセッションの中で尋ねられ、推奨の案を選んだものである。下では、決まった項に「問い N で決定」と書く。型と欄の名前、既定、問いに無い細部は、設計の PR #1555 の提案 1〜13 とし、2026-12-22 にオーナーに 1 つずつ尋ねた。オーナーはどれも提案のとおりに決めた。提案 1・2・12 の答えは [PR #1555 のコメント 7947720455](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947720455) にある。提案 3〜11・13 と、PR のレビューの B3 から足した GridView の問い C〜F の答えは [PR #1555 のコメント 7947681175](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947681175) にある。下では、その項に「PR #1555 の提案 N で決定」「PR #1555 の問い C で決定」などと書く。上流は、WinUI を microsoft-ui-xaml の `3f2cbed9` で読んだ（下の行の番号は、`controls/dev/Repeater/` の `LinedFlowLayout.cpp`・`LinedFlowLayout.h`・`ItemsRepeater.idl` と、`controls/dev/ItemsView/` の `ItemsView.cpp`・`ItemsViewInteractions.cpp` のもの）。

段の主軸の長さをそろえ、項目ごとの縦横の比から交差軸の長さを決めて、段に詰めて並べる（写真の一覧）。WinUI の `LinedFlowLayout`（`ItemsRepeater.idl` 557 行目）にあたる。下の「段」「行」は、上の「タイルの格子」と同じ意味である。項目ごとにキー、Scope、行を持つこと、番号の API が項目の単位であること（P9）、スクロールの基準、作る範囲、a11y、Tab の規則は、上の「タイルの格子」と同じにする。

- **出す形（問い 1 で決定）:** この行は揃えた段だけを出す。列の幅をそろえて高さの違うタイルを詰めるメイソンリーは、名前のある別の行 P02e5 にする（`docs/roadmap.md`）。仮想化したメイソンリーは、読んだ範囲の WinUI（`ItemsRepeater.idl` の並べ方の型は `StackLayout`・`UniformGridLayout`・`FlowLayout`・`LinedFlowLayout`、476・434・512・557 行目。`FlowLayout` の中身は読んでいない）、Flutter 3.47.8 の本体（`rendering/sliver_grid.dart` の並べ方は 171 行目の `SliverGridRegularTileLayout` だけ）、Avalonia 12.1.4（`WrapPanel` は仮想化しない、`Avalonia.Controls/WrapPanel.cs` 39・218 行目）、GTK 4.18.6（`GtkFlowBox` はモデルの項目ごとに部品を作る、`gtk/gtkflowbox.c` 4076 行目）に無かった
- **時期（問い 2 で決定）:** 設計はこの PR で決め、実装は v1 の部品の行（B1〜B12）の後に入れる

```csharp
// XylemUI.Core に足す。置き場所は問い 5、比は問い 4、向きと見出しは問い 6、余りは問い 7、最小と最大の長さは問い 8 で決定。
// 型と欄の名前と既定は PR #1555 の提案 1 で決定
public sealed record VirtualOptions
{
    // …今の欄…
    public TileLayout? Tiles { get; init; }
    public LineLayout? Lines { get; init; }          // null（既定）なら使わない。値があれば、項目を揃えた段に並べる
}

public sealed record LineLayout
{
    public required float LineExtent { get; init; }        // 段の主軸の長さ（WinUI の LineHeight）
    public Func<int, float>? AspectRatio { get; init; }    // 項目 i の比（交差軸の長さ ÷ 主軸の長さ）。0 以下か NaN なら測る。フレームの道で呼ぶ
    public Func<int, float>? MinItemExtent { get; init; }  // 項目 i の交差軸の最小の長さ。NaN なら制限なし
    public Func<int, float>? MaxItemExtent { get; init; }  // 項目 i の交差軸の最大の長さ。NaN なら制限なし
    public float MainSpacing { get; init; }                // 段と段の間（WinUI の LineSpacing）
    public float CrossSpacing { get; init; }               // 同じ段の項目の間の最小（WinUI の MinItemSpacing）
    public TileStretch Stretch { get; init; } = TileStretch.Fill;     // 段の幅の余り（問い 7）
    public TileJustify Justify { get; init; } = TileJustify.Start;   // Stretch が None の時の段の揃え
    public Func<int, bool>? FullLine { get; init; }        // 段を 1 つ占める項目（問い 6）。フレームの道で呼ぶ
}
```

- **置き場所（問い 5 で決定）:** 新しい要素は作らず、`VirtualOptions` に `Tiles` と並ぶ欄を足す。WinUI も、同じ `ItemsRepeater` の並べ方の型を `UniformGridLayout` と `LinedFlowLayout` で差し替える（`ItemsRepeater.idl` 434・557 行目）
- **名前と既定（PR #1555 の提案 1 で決定）:** 型は `LineLayout`、欄は上のとおりにする。`LineExtent` は既定を持たず、0 以下か NaN なら `ArgumentOutOfRangeException` を投げる。WinUI の `LineHeight` の既定は NaN で（`LinedFlowLayout.h` 26 行目）、その時は項目から段の高さを決める。ここでは、上の「タイルの格子」がタイルを測らずに長さを決めたのと同じく、段の長さをアプリが渡す。`Stretch` と `Justify` は、上の `TileStretch` と `TileJustify` をそのまま使う（WinUI の 2 つの enum も同じ値を持つ、`ItemsRepeater.idl` 109〜125 行目）
- **受けない組み合わせ（PR #1555 の提案 2 で決定）:** `Lines` と `Tiles` を一緒に渡すと `ArgumentException` を投げる。ほかは `Tiles` と同じで、`Loop`・`FixedExtent`・内部の `FillsViewport` と `ViewportRows`・`VirtualColumns`・箱の `.Gap()` とは一緒に受けない（上の「タイルの格子」の提案 3）。理由も同じで、長さと間隔の元を 1 つにするためである
- **比の出どころ（問い 4 で決定）:** `AspectRatio` が返す比を使う。関数が無い項目と、0 以下か NaN を返した項目は、作った時に測る。行を、主軸を `LineExtent` に決め、交差軸を決めない制約で layout し、その交差軸の長さを `LineExtent` で割って比にする。まだ測っていない項目は、比の平均を使う。平均は、比の分かった項目（並べる範囲で関数が返したものと、下の「比を持つ場所」で持つ測ったもの）の平均で、1 つも無ければ 1.0 である。段を占める項目（`FullLine`）は比を持たず、平均にも入れない。WinUI も、比の無い項目に平均を使い、何も無ければ 1.0 にする（`LinedFlowLayout.cpp` 3472〜3490 行目）。WinUI は比を、範囲を示す事象で配列として受ける（`ItemsRepeater.idl` 542〜550 行目）。ここでは関数で受ける。WinUI は事象のたびに配列を作るので（`LinedFlowLayout.h` 783〜784 行目）、行を作らないフレームの割り当て 0 B を守れない
  - **比を持つ場所（PR #1555 の提案 3 で決定）:** 測った比だけを、項目のキーで持つ。今の一覧が、測った行の長さをキーで持つのと同じ形である（`ListSignal` でない一覧の、キーごとの長さの表 `_lengths`、`src/XylemUI.Core/Elements/VirtualBlock.cs` 34 行目。`ListSignal` の一覧が使う `LengthTree` は、段を占める項目の長さも同じ番号の木に書くので、比を混ぜると平均が崩れる）。`Splice` で抜いて同じキーを戻した項目は、今の一覧の抜いた長さの表（同じファイルの 53 行目の `_removedLengths`）と同じく、前に測った比を戻す。関数が返す比は持たず、要る時に関数を呼ぶ。測った比の和と数を持ち、表に足す時と抜く時に直すので、平均を出すのに表を読み直さない。メモリは、測った項目の数に比例し、関数で比を渡すアプリでは 0 である
  - **始めの平均（PR #1555 の提案 4 で決定）:** 関数が無い時、始めの 3 回の layout では、比の平均を 1.5・1.25・1.0 より小さくしない。WinUI と同じである（`LinedFlowLayout.cpp` 3512 行目からの説明）。読み込み中の項目の小さな比で平均が下がり、作ってすぐ捨てる行が出るのを防ぐ
  - **比が変わった時（PR #1555 の提案 5 で決定）:** 関数の返す比が変わったことは、アプリが `VirtualListState.InvalidateAspectRatios()` を呼んで知らせる。WinUI の `InvalidateItemsInfo()`（`ItemsRepeater.idl` 579 行目）と同じ形で、`ListSignal` の一覧でもそうでない一覧でも使える。`Lines` を持たない一覧に呼ぶと、例外を投げる（2026-12-22 にオーナーが推奨のとおりに決定、[Issue #1554 のコメント 7949209287](https://github.com/YUKIKEDA/XylemUI/issues/1554#issuecomment-7949209287)。WinUI の命令は `LinedFlowLayout` 自身のメソッドで、ほかの並べ方には無く、呼び間違いは型の誤りになる。いちばん近い形として、呼んだ時に投げる。`.Gap()` と `.JustifyContent()` を受けない要素に書いた時と同じ扱いである）。例外の型を `InvalidOperationException` にし、文で「`Lines` の一覧にだけ効く」と名指すのは、作者が決めた細部である（`.Gap()` と同じ型）。呼ばれると、持っている測った比を捨て、次の layout で並べる範囲の比を読み直して、並べる範囲の全部をならし直す（下の「見えている段を保つ」の条件）。
    - **作ったタイルの測り直し（作者の選択。問いにしていない）:** 作ったタイルは、行を layout するたびに、交差軸を決めない制約で測り直す（今の一覧の、反映せずに測る道。`src/XylemUI.Core/Layout/LayoutEngine.Virtual.cs` 320〜333 行目の `WantedCross`）。中身の変わらない行は layout のキャッシュが飛ばす。測った比が変わった時は、持つ比を直して、同じ条件でならし直す。段に入れたタイルは交差軸の長さが決まっているので、大きさの変化を待つ形では、後から読めた画像の比を拾えないためである。オーナーに聞かなかったのは、測り直さない形では後から読めた画像の比を拾えず、並びが崩れたままになり、選べる案が 1 つしか無かったためである（[PR #1555 のコメント 7947681175](https://github.com/YUKIKEDA/XylemUI/pull/1555#issuecomment-7947681175) の末尾）
- **最小と最大の長さ（問い 8 で決定）:** 項目ごとに、交差軸の最小と最大の長さを受ける（WinUI の `SetMinWidths`・`SetMaxWidths`、`ItemsRepeater.idl` 549〜550 行目）。段を縮める時と広げる時に、この範囲を越えない。WinUI の、項目を段に固定する命令（`LockItemToLine`、`LinedFlowLayout.cpp` 56 行目）は出さない
- **段の分け方（問い 3 で決定）:** WinUI の 2 つの道のうち、普通の道だけを持つ。見える所の周りの範囲（下の「並べる範囲」）だけで段のむらをならし、その外の段は平均で見積もる。全部の項目を前から 1 度見る速い道は持たない。WinUI は、速い道が幅の変わるたびに全部を並べ直し、項目がある数を越えると時間とメモリが利点を打ち消すと書いている（`LinedFlowLayout.cpp` 5756〜5761 行目）
  - **並べる範囲（PR #1555 の提案 6 で決定）:** 作る範囲（見える範囲と前後の `CacheExtent`）を含み、見える長さの 5 倍になるまで前後に広げた範囲の項目で、段を分ける。WinUI が比を求める範囲と同じ 5 画面分である（`LinedFlowLayout.h` 781〜783 行目）
  - **ならし方（PR #1555 の提案 7 で決定）:** WinUI の普通の道の 6 つの段階をそのまま採る（`LinedFlowLayout.cpp` 2084〜2100 行目の説明）。1. 段の幅に合わせて分け、段の平均の幅を出す。2. 平均の幅で分け直す。3. 平均の幅の 30% の内で、段の最初と最後の項目を手がかりに幅を変えて分け、点数の一番よいものを残す。4. 1 の平均と 3 の幅の間の幅で分ける。5. 4 の分け方から、段の最初か最後の項目を隣の段へ動かし、点数がよくならない試しが続くまで続ける。6. 決まった分け方で項目の長さを決める。点数は段ごとの、段の幅と項目の幅の和の差 d の和で、d が正（はみ出す）なら d の 3 乗、負なら d の 2 乗である（`LinedFlowLayout.cpp` 1537〜1577 行目）。最後の段は、幅に余りがあれば点数に入れない。その後に段がまだある時（並べる範囲の最後の段が並びの最後の段でない時）は入れる（同じファイルの 1148 行目）
  - **使い回す配列（PR #1555 の提案 8 で決定）:** ならしに使う配列（段ごとの項目の数と幅、試しの分け方）は、並べる範囲の項目の数で取り、`TileLines` と同じく使い回す。範囲が広がって足りなくなった時だけ広げる。WinUI は、試しの分け方（`ItemsLayout`）ごとに、段の項目の数と幅の `std::vector` を持つ（`LinedFlowLayout.h` 220〜224 行目、`LinedFlowLayout.cpp` 4115 行目の `GetItemsLayout` が値で返す）。行を作らないフレームの割り当ては 0 B で、この条件は変えない（Issue #1554）
- **範囲の外の見積もり（PR #1555 の提案 9 で決定）:** 範囲の外の項目 i の段は、1 段あたりの平均の数 a から floor(i / a) と見積もる（WinUI、`LinedFlowLayout.cpp` 4835〜4846 行目）。a は、交差軸の内容の箱の長さを W、`CrossSpacing` を s、比の平均を r として、(W + s) / (r × `LineExtent` + s) で、1 以上にする（同じファイルの 3512 行目からの、間隔を 1 つ多く数える分を幅に足す説明）。a は 1.1 の累乗に丸め、丸める前の値の差が 0.1 以下なら前の丸めた値を保つ（同じファイルの 7448〜7480 行目、`LinedFlowLayout.h` 813〜816 行目）。a が少し揺れても、遠くの項目の段の番号が変わらない
  - **見出しの区間（問い 6 で決定、作りは PR #1555 の提案 9 で決定）:** 段を占める項目は、上の「タイルの格子」と同じく、並びを区間に分ける。k 個のタイルの区間は ceil(k / a) 段と見積もる。区間ごとの（項目の数、段の数、長さ）の要約を、`TileLines` と同じ区間の B+ 木（`SummedTree`）に持つ。並べる範囲の中の区間は、見積もりでなく分けた段の数を使う。番号と位置の行き来は O(log g)（g は段を占める項目の数）で、a が変わった時だけ区間の要約を作り直す（区間の数に比例する）。100 万項目でも、リサイズのフレームで全部の項目を見ることはない。この条件は変えない（Issue #1554）
- **見えている段を保つ（PR #1555 の提案 10 で決定）:** WinUI と同じく、前の layout で見えていた段は、分け方を変えずに保つ（`LinedFlowLayout.cpp` 920〜935 行目の説明）。並べる範囲は、保った段の前と後で別々にならす。次の時は、保った段も含めて、並べる範囲の全部をならし直す: 交差軸の内容の箱の長さが変わった時、a の丸めた値が変わった時、保った段の項目の比か最小・最大の長さが変わった時、`Splice` が保った段の項目を変えた時、`InvalidateAspectRatios()` が呼ばれた時、見えている段が無い時。WinUI は、保った段（WinUI の言う frozen lines）の項目の大きさが変わった時に全部を並べ直し、前と後の項目の大きさが変わった時はその側だけを並べ直す（同じファイルの 1000〜1140 行目の説明）。幅が変わった時も、WinUI の普通の道は全部を並べ直す（`LinedFlowLayout.cpp` 6174〜6178 行目、注釈は「Perform a re-layout for example when the width of the owning control changed」）。スクロールの位置は、前と後の 1 段あたりの平均の数の比で伸び縮みさせ、スクロールの基準で直す（同じファイルの 6215〜6235 行目付近）。この 2 か所は、設計の PR #1555 の親のセッションが `3f2cbed9` で読んだ
- **スクロールの基準（PR #1555 の提案 11 で決定）:** 基準は今の一覧と同じく（見えている最初の項目のキー、その段の始めからのずれ）で持つ（上の「スクロールの基準」）。ならし直した後も、基準の項目の段を画面の同じ位置に置く（上の「タイルの格子」の提案 6 と同じ）。並べる範囲の外の位置は見積もりなので、範囲が動いて見積もりが分けた段に変わると、スクロールの位置の数とスクロールバーの長さは動くが、画面の中身は動かない。遠くへの `ScrollToIndex` は、見積もりの位置へ跳び、その項目の周りで並べる範囲を分け、`ScrollAlign` でその項目の段を揃える
- **段の幅の余り（問い 7 で決定）:** 既定は、項目を広げて段を埋める（`TileStretch.Fill`）。`None` では広げず、段の余りを `Justify` で配る。どちらでも、段からはみ出す時は項目を縮める。最後の欠けた段は広げない。WinUI の既定は広げない `None` と `Start` である（`LinedFlowLayout.h` 22〜23 行目）。`None` の段は余りを `Justify` で配る（`LinedFlowLayout.cpp` 657 行目から）。速い道では、広げるのは `Fill` の時だけで（1930〜1935 行目）、縮めるのはどちらでも行う（1937〜1941 行目）。普通の道で縮める所は読んでいない。既定をそろえないのは、上の「タイルの格子」の既定（P7）とそろえるためである
- **向き（問い 6 で決定）:** 縦と横の両方を持つ。横にスクロールする時は、段は縦の一列で、`LineExtent` はその列の幅、比は高さ ÷ 幅である。WinUI の `LinedFlowLayout` は縦のスクロールだけで、左から右へ並べる（`LinedFlowLayout.cpp` 44 行目の `IndexBasedLayoutOrientation.LeftToRight`）。右から左の書字は、行 P03b3 で入れ、段を右から左へ進める（§3.5「横のスクロール」）
- **GridView（PR #1555 の提案 12 で決定）:** 行 B4 の GridView（§13.1「GridView」）の 4 つの overload に、`TileLayout tiles` の代わりに `LineLayout lines` を受ける 4 つを足す。役、選択、見出し、並べ替えは今の GridView と同じである。段に沿った矢印（G2）と Home・End（G6）も同じである。段をまたぐ矢印は、段の中の位置の数でなく画素で近いものを選ぶ。WinUI の `ItemsView` の規則（`ItemsViewInteractions.cpp` 82〜260 行目と 334〜420 行目）と同じである:
  - 動き始めた項目の中心を基準の点として覚える（`ItemsView.cpp` 2255〜2262 行目）。段をまたいで動く間は保ち、今の GridView の「列の記憶」（G5）と同じ時に捨てる。WinUI は箱の大きさが変わった時にも基準を取り直す（`ItemsView.cpp` 959 行目）ので、交差軸の長さが変わった時にも捨てる
  - 候補は、今の項目の段の先（上なら上、下なら下）に全部が入る項目である。丸めの幅（倍率 1 以下で 0.5、それより上で 2 ÷ 倍率）を許す（`ItemsViewInteractions.cpp` 358〜386 行目）。先に段の間の距離の小さいもの、同じなら中心と基準の点の距離の小さいものを選ぶ。番号の順に読み、段の間の距離が大きくなったら読むのをやめる。基準の点にある項目が見つかれば、そこで決める（同じファイルの 220〜240 行目）
  - 選べない項目と見出しの扱いは、今の GridView の「選べない項目のある段」と「グループの欠けた段」と同じである
  - 段をまたぐ矢印の行き先は、並べる範囲の中の段から選ぶ。並べる範囲は作る範囲を含むので、フォーカスのある項目が作る範囲にあれば、隣の段は分けてある。行を作っていない項目の矩形は、分けた段と項目の長さから求める
  - **PageUp と PageDown（PR #1555 の問い C で決定）:** 段の中の位置の代わりに基準の点を使い、見えている段の数だけ動く（G6）。動く先が並べる範囲の外になる時は、先にその位置の周りで並べる範囲を分けてから、その段の中で基準の点に一番近い項目を選ぶ。見積もりの位置のまま選ぶと、分けた後に段が変わり、フォーカスが別の段の項目へ跳ぶためである。WinUI の `ItemsView` は、まず今の画面の中に行き先を探す（縦の格子なら、画面の始めか終わりの比 0 か 1 の所で、もう一方の軸には基準の点のずれを保つ。`ItemsViewInteractions.cpp` 1103〜1150 行目。読んだのはこの最初の段階だけである）
  - **画面の外へ流れたフォーカス（PR #1555 の問い D で決定）:** フォーカスのある項目が、スクロールで並べる範囲の外へ出た後に矢印を押した時は、先にその項目を画面に戻し（`ScrollToIndex` と同じく、その周りで並べる範囲を分ける）、そこから上の規則で選ぶ。WinUI の `ItemsView` と同じである
  - **囲んで選ぶ（PR #1555 の問い E で決定）:** 囲みの四角が並べる範囲の外まで届いた時は、囲みの届く所まで並べる範囲を広げて分け、四角と重なるタイルを選ぶ。今の GridView の「囲んで選ぶ」（G9）は、作っていないタイルを段のキャッシュと段の中の位置から数えるが、揃えた段の範囲の外の位置は見積もりなので、そのままでは使えない
  - **並べ替えの途中（PR #1555 の問い F で決定）:** ドラッグの間は、置いた後の並びを見せる。ドラッグしている項目を置き場所へ動かしたとして並べる範囲をならし直し、ほかのタイルをその位置へ寄せる。揃えた段では 1 つ動かすと後ろの段の分け方が変わるので、置いた後の形を先に見せる。WinUI のこの並べ方での並べ替えは読んでいないので、手本ではなく見た目の分かりやすさからの決定である。置き場所の決め方と `OnMove` の要求は、今の GridView の「並べ替え」（G4）と同じである
    - **置く位置を読む並び（2026-12-22 にオーナーが推奨のとおりに決定、[Issue #1554 のコメント 7949209287](https://github.com/YUKIKEDA/XylemUI/issues/1554#issuecomment-7949209287)）:** 置く位置は、動かす前の並び（ドラッグしている項目がもとの場所にある、一覧そのものの並び）でポインターを当てて決める。見せるのは、上のとおり置いた後の並びである。当たりが見せ方に左右されないので、見せ方の組み直しでポインターの下のタイルが替わっても、置く位置は行き来しない。置く場所の決め方（ポインターの下のタイルの前半か後半か）は、今の GridView の「ドラッグの置き場所」と同じで、それを動かす前の並びのタイルに当てる。libadwaita 1.7.0 のタブの帯も、ドラッグしているタブの範囲を、動かす前の位置（`unshifted_pos`、`src/adw-tab-box.c` 3281 行目）の中心と比べて決める（1357〜1373 行目。格子の `adw-tab-grid.c` 1384〜1390 行目も同じ）。Flutter 3.47.8 の `SliverReorderableList` は、ずらした後の位置（`packages/flutter/lib/src/widgets/reorderable_list.dart` 1381〜1385 行目の `targetGeometry()`）で、引いている項目の端と各項目の半分を比べる（1041〜1108 行目の `_dragUpdateItems`）。Flutter の一覧は 1 列だけで、段が組み直されないので、その形で行き来しない。WinUI の `ItemsView`・`ItemsRepeater`・`LinedFlowLayout` には並べ替えのコードが無い（コーディネーターが `3f2cbed9` の 3 つのフォルダーで確かめた）。見せ方とずれるのは、置いた後の並びで空けた場所が、組み直しでポインターの真下から外れて見えることがある所である
    - **ドラッグの間のスクロール（今の一覧と同じ）:** 動かす前の並びは、一覧そのものの並びで、内容の座標で読む。今の一覧も、置く位置を、空けた場所でずらす前の layout の位置（測ったものか見積もり）に、スクロールの量を足した点で読む（`src/XylemUI.Primitives/ListBox.Move.cs` 301〜338 行目の `PlaceAt`。GridView の段もここで読む）。端での自動のスクロールでは、スクロールした各フレームで、ドラッグの仕組みが同じポインターの位置で `Over` を送り直す（`src/XylemUI.Core/Input/WindowInput.DragDrop.cs` 199〜231 行目の `AdvanceDragScroll` が `ScrollBy` の後に `Retarget` を呼び、527〜585 行目の `Retarget` が `Over` を送る。layout の後のフレームの段で走る、`src/XylemUI.Core/Rendering/WindowFrames.cs` 316 行目）。一覧はそれを受けて `PlaceAt` で置く位置を当て直す（`ListBox.Move.cs` 261〜269 行目の `DragOver`）。揃えた段も同じ形で、並べる範囲が動いた時は、いつもの layout と同じく新しい範囲を分ける。ポインターは画面の中にあり、画面は並べる範囲の中にあるので、当てる段はいつも分けてある。揃えた段で違うのは見せ方だけで、置いた後の並びは、並べる範囲の項目を動かした順で別に分けて見せる（今の一覧は行をずらして見せる）。並べる範囲の外は、どちらの並びも同じ見積もりを使う
    - **ドラッグの間に一覧が変わった時（2026-12-22 にオーナーが推奨のとおりに決定、[PR #1567 のコメント 7949797167](https://github.com/YUKIKEDA/XylemUI/pull/1567#issuecomment-7949797167)）:** アプリが項目を足すか抜いた時は、ポインターが動かなくても、項目が変わった次の layout の後に、最後のポインターの位置から置く位置を当て直して見せる。起こすのは一覧の項目の変化である。今の一覧（ListBox と GridView）もこの形で（[Issue #1568](https://github.com/YUKIKEDA/XylemUI/issues/1568)、PR #1577）、揃えた段も同じ形にする。一覧は `Enter` と `Over` で受けた最後の位置を窓の座標で持ち（`src/XylemUI.Primitives/ListBox.Move.cs` 198〜202 行目の `Over`。項目の変化で一覧の箱そのものが動くことがあるため）、ドラッグの間に項目が変わった時だけ、次の layout の後（ノードの見張りの `AfterLayout`、`INodeWatcher`、209〜222 行目）に、その位置から箱の今の原点を引いて `PlaceAt` を呼ぶ。ポインターが一覧の上に無い時（`Leave` の後）は、当て直さない。**ドラッグの間のスクロール（2026-12-23 にオーナーが推奨のとおりに決定、[PR #1577 のコメント 7956320705](https://github.com/YUKIKEDA/XylemUI/pull/1577#issuecomment-7956320705)）:** ドラッグの間にスクロールの位置が変わった時も、同じ位置から当て直す（227〜241 行目の `ScrolledInDrag`）。見張りは layout がスクロールの位置を書く前に呼ばれ、見えている段の前に項目を足すと、一覧は見えている段を保つためにスクロールの位置を変えるので、項目の変化の決定を守るにも要る。ホイールでのスクロールも同じく当て直す。Flutter 3.47.8 も、端の自動のスクロールのたびに置く位置を決め直す（`packages/flutter/lib/src/widgets/reorderable_list.dart` 1032〜1036 行目）（§13.1「並べ替え」）。ドラッグは引いている項目のキーで続け（252 行目の `BeginDrag`）、そのキーが一覧から消えた時もドラッグは続き、離しても移す要求（`OnMove`）を出さない。離した時にキーがまだ一覧にある時だけ要求を出す（280 行目の `Dropped`、283 行目の `HasKey(_dragKey)`）。Flutter 3.47.8 は、項目の数が変わるとドラッグを取り消す（`packages/flutter/lib/src/widgets/reorderable_list.dart` 796〜799 行目）
- **確かめ方:**
  - Core（ヘッドレス）: 比の関数・測った比・平均で決まる項目の長さ。測った比がキーで残り、`Splice` で戻したキーに戻ること。`InvalidateAspectRatios()` の後に比を読み直し、`Lines` の無い一覧では投げること。作ったタイルの大きさが後から変わった時に段を分け直すこと。最小と最大の長さ。6 つの段階のならしが、決まった入力で WinUI と同じ段の分け方になること（WinUI の分け方を表に写して比べる）。最後の段の点数。保った段が、スクロール・`Splice`・比の変化で、上の条件のとき以外は変わらないこと。基準の項目の段が、ならし直しの後も画面の同じ位置にあること。範囲の外の見積もりと、a の丸め。見出しの区間。縦と横。受けない組み合わせの例外。行を作らないスクロールのフレームが割り当てないこと（Zero-Alloc のテスト）
  - Primitives: 並べ替えのドラッグで、置いた後の並びが段を組み直しても、止まったポインターの置く位置が変わらないこと。端の自動のスクロールの間も、動かす前の並びで当たること。ドラッグの間に項目を足すと、ポインターを動かさなくても次の layout の後に置く位置を当て直し、引いている項目を抜くと、ドラッグは続いて、離しても `OnMove` を出さないこと。GridView の段をまたぐ矢印が、項目の幅の違う段で基準の点に一番近い項目へ動くこと。基準を捨てる時と保つ時。PageUp・PageDown と、画面の外へ流れたフォーカスからの矢印が、並べる範囲を分けてから選ぶこと。並べる範囲の外まで届いた囲みの選択。並べ替えの途中の並び
  - WARP: 縦と横、`Fill` と `None` と `Center`、見出しのある段の画素
- **測ること（PR #1555 の提案 13 で決定）:** `XylemUI.E2E` に場面 `linedtiles` を足す。窓も GPU も使わない（場面 `tilegrid` と同じ）。100 万項目で、交差軸の長さが変わるフレーム（並べる範囲のならし直しと、区間の要約の作り直し）、ならし 1 回の時間、遠くへの `ScrollToIndex`、スクロールのフレームの段ごとの時間と割り当て（行を作らないフレームは 0 B）を測る。並べ替えのドラッグの間は、動かす前の並びと置いた後の並びの 2 つを分けるので、ポインターが動くフレームと、置いた後の並びを組み直すフレームの時間と割り当ても測る。比を関数で渡す形と、測る形の両方で測る。NativeAOT の Release で、`bench` の規則のとおり測り、記録は `docs/benchmarks/p02e4-lined-tiles.md` に書く

**メイソンリー（行 P02e5。Grill で、2026-12-23 にオーナーがすべて推奨のとおりに決定、Issue #1788）:** 問いの答えは [Issue #1788 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998083437) から 8 件ある。どれも、オーナーがセッションの中で尋ねられ、推奨の案を選んだものである。下では、決まった項に「Grill で決定」と書き、答えのコメントを示す。今の決定から導いた項には「導いた」と書き、もとの決定を示す。型と欄の名前と、問いに無い細部は「提案（オーナーの確認待ち）」で、設計の PR の本文に番号を付けて尋ねる。上流は次のコミットで読んだ:

- CSS Grid Layout Module Level 3（csswg-drafts `f0329ecf`、`css-grid-3/Overview.bs`）
- Chromium（`5d2335bb`、`third_party/blink/renderer/core/layout/grid_lanes/`）
- Windows Community Toolkit（`CommunityToolkit/Windows` の `6da58ccf`、`components/Primitives/src/StaggeredLayout/`。下では WCT）
- flutter_staggered_grid_view 0.8.0（`letsar/flutter_staggered_grid_view` の `897a750e`、pub.dev の最新版）
- AndroidX（`04c70324`）の RecyclerView の `StaggeredGridLayoutManager.java` と、Compose の `compose/foundation/foundation/src/commonMain/kotlin/androidx/compose/foundation/lazy/staggeredgrid/`

仮想化したメイソンリーは、WinUI `3f2cbed9`、Flutter 3.47.8 の本体、Avalonia 12.1.4、GTK 4.18.6、GPUI（zed `8dd255c`）に無い（手元の checkout を名前で探した。上の「揃えた段のタイル」の「出す形」も同じ）。Chromium はメイソンリーを持つが、CSS の箱なので、全部の項目を並べる。

列の幅をそろえ、高さの違うタイルを、一番低い列へ順に詰める（写真の一覧、カードの一覧）。下の「列」は、縦の一覧の縦の列で、横にスクロールする一覧では横の行である。主軸と交差軸は上の「タイルの格子」と同じ意味である。項目ごとにキー、Scope、行を持つこと、番号の API が項目の単位であること（P9）、作る範囲、Cached の扱いは、上の「タイルの格子」と同じにする。メイソンリーでは、項目 i の列と位置は、それより前の全部の項目の長さで決まる。遠くの項目の位置の決め方が、ほかの並べ方と違う所である。

```csharp
// XylemUI.Core に足す。置き場所は導いた（P02e4 の問い 5）。型と欄の名前と既定は提案 1（オーナーの確認待ち）
public sealed record VirtualOptions
{
    // …今の欄…
    public TileLayout? Tiles { get; init; }
    public LineLayout? Lines { get; init; }
    public MasonryLayout? Masonry { get; init; }      // null（既定）なら使わない。値があれば、項目をメイソンリーに並べる
}

public sealed record MasonryLayout
{
    public int? Columns { get; init; }                 // 列の数（1 以上）。MinColumnExtent とどちらか 1 つ
    public float? MinColumnExtent { get; init; }       // 列の交差軸の最小の長さ。列の数をここから数える
    public int MaxColumns { get; init; } = int.MaxValue;
    public float MainSpacing { get; init; }            // 同じ列のタイルの間
    public float CrossSpacing { get; init; }           // 列と列の間
    public float FitTolerance { get; init; } = 16;     // 同じ高さとみる差（0 以上、無限も受ける）
    public Func<int, float, float>? Extent { get; init; }  // 項目 i の主軸の長さを、列の交差軸の長さから返す。NaN なら測る。フレームの道で呼ぶ
    public Func<int, bool>? FullLine { get; init; }    // 全部の列を占める項目。フレームの道で呼ぶ
}
```

- **置き場所（導いた。P02e4 の問い 5、Issue #1554）:** 新しい要素は作らず、`VirtualOptions` に `Tiles`・`Lines` と並ぶ欄を足す。理由は P02e4 と同じで、選択・`FocusIndex`・`ListSignal`・上に残る行の口を 1 つに保つためである。WinUI の ItemsRepeater も並べ方の型を差し替え（`ItemsRepeater.idl` 434・557 行目）、WCT の `StaggeredLayout` も `VirtualizingLayout` の 1 つである（`StaggeredLayout.cs` 13 行目）
  - **受けない組み合わせ（提案 2）:** `Masonry` を `Tiles` か `Lines` と一緒に渡すと、`ArgumentException` を投げる。`Loop`・`FixedExtent`・内部の `FillsViewport` と `ViewportRows`・`VirtualColumns`・箱の `.Gap()` とも一緒に受けない。理由は上の「タイルの格子」の提案 3 と同じで、長さと間隔の元を 1 つにするためである
- **列の数と幅（Grill で決定、[コメント 7998085876](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998085876)）:** どの列も同じ幅にする。数は `Columns` で固定するか、`MinColumnExtent` から上の「タイルの格子」の P2 と同じ式 n = floor((W + s) / (m + s)) で数え、1 と `MaxColumns` で抑える。列の幅は c = (W − s(n − 1)) / n である。Compose の `Adaptive` も、最小の長さから floor で数え、1 以上にする（`LazyStaggeredGridCells.kt` 86〜96 行目）。WCT は望む幅から数え、`Fill` で広げる（`StaggeredLayout.cs` 163〜182 行目）。列ごとに幅を変える CSS の形（`grid-template-columns: 1fr 2fr`）は持たない。仮想化した上流のどれにも無い
- **列の選び方（Grill で決定、[コメント 7998083437](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998083437)）:** 一番低い列に置く。ただし、一番低い列との差が `FitTolerance` 以内の列は同じ高さとみる。同じ高さとみた列のうち、前のタイルを置いた列より後ろの最初の列を選び、無ければ最初の列を選ぶ。CSS の `fit-tolerance` と、置く手順の「自動の配置のカーソル」と同じである（`Overview.bs` 788〜870 行目と 886〜990 行目。Blink は `grid_lanes_running_positions.cc` 120〜157 行目）。CSS の既定 `normal` は 1em で、ここでは 16 にする（CSS の初めの文字の大きさ 16px の 1em）。作者は値を変えられ、0 なら一番低い列だけ（WCT の `StaggeredLayout.cs` 350〜364 行目、flutter_staggered_grid_view の `masonry_cache.dart` 96〜116 行目と同じ）、無限なら列を順に回る。タイルの長さは 0 より下に数えない（`Overview.bs` の手順の 3）
- **全部の列を占める項目（Grill で決定、[コメント 7998124542](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998124542)）:** `FullLine(i)` が true の項目は、全部の列の一番低い所ではなく一番高い所の下に、交差軸いっぱいに置く。その後は、全部の列がその下から始まる。flutter_staggered_grid_view（`masonry_cache.dart` 100〜114 行目）と Compose（`LazyStaggeredGridSpan.kt` 29〜37 行目の `FullLine` と `SingleLane`）と同じである。2 列や 3 列にまたがる形（CSS の `span n`）は持たない。CSS も、またがるタイルが読む順を後戻りさせる例を書いている（`Overview.bs` 262〜300 行目）。見出しは、上の「タイルの格子」と同じく、この項目で作る
- **項目の順・Tab の順・読み上げの順（Grill で決定、[コメント 7998120379](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998120379)）:** 項目の番号の順にする。行の節は今の一覧と同じく並びの子で、位置と数の口（`AccessiblePlace`・`AccessibleCount`・`AccessibleParent`）もそのまま使う。CSS も文書の順で置き、見た目の順で読ませたい作者には `reading-flow` を勧める（`Overview.bs` 262〜343 行目）
- **矢印キー（Grill で決定、[コメント 7998417786](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998417786)）:** 4 つの向きとも、画面で近いタイルへ動く。上下は同じ列の 1 つ前と後のタイルで、左右は隣の列のうち基準の点に一番近いタイルである。基準の点の覚え方と捨て方、候補の選び方（距離、丸めの幅）は、上の「揃えた段のタイル」の GridView の、段をまたぐ矢印と同じで、軸を 90 度替える。横にスクロールする一覧では、縦と横を入れ替える。番号の順で進むのは Tab である。Compose も押した向きの候補を画面の位置で比べ（`compose/ui/ui/src/commonMain/kotlin/androidx/compose/ui/focus/TwoDimensionalFocusSearch.kt` 52 行目と 277〜331 行目）、Android の RecyclerView も画面の位置で探し、画面の外の項目を作る時だけ並べる向きに直す（`StaggeredGridLayoutManager.java` 2306〜2316 行目と 2524〜2560 行目）
- **向き（Grill で決定、[コメント 7998127803](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998127803)）:** 縦と横の両方を持つ。主軸は、箱のスクロールする軸か `VirtualOptions.Axis` の軸である。`Extent` が返すのは主軸の長さで、受けるのは列の交差軸の長さである。WCT は縦だけで、Compose（`LazyStaggeredGridDsl.kt` 80 行目の `LazyVerticalStaggeredGrid` と 273 行目の `LazyHorizontalStaggeredGrid`）と Android（`VERTICAL` と `HORIZONTAL`、`StaggeredGridLayoutManager.java` 59〜61 行目）は両方を持つ
- **遠くのタイルの位置（Grill で決定、[コメント 7998084654](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998084654)）:** 2 つの道を持つ
  - **長さの関数の道:** `Extent` があり、並べる所までの全部の項目が NaN でない長さを返す時は、行を作らずに数だけで先頭から順に置き、位置は正確である。flutter_staggered_grid_view の `mainAxisExtentBuilder` と同じで（`sliver_masonry_grid.dart` 13〜16 行目と 460〜476 行目）、そこでは項目の数が分かれば全部を置いて、スクロールの長さも正確にする。ここでも全部を置き、スクロールバーの長さは正確である
  - **跳んだ先から並べる道:** `Extent` が無い時と、NaN を返した項目がある時は、作った時に測る。遠くへ跳んだ時は、跳んだ先の項目から、全部の列を同じ高さにそろえたとみて前後に並べる。前へ並べる時は、一番高い所から始まる列の上に置く（Android の `getNextSpan`、`StaggeredGridLayoutManager.java` 1999〜2038 行目の逆向きの枝）。並べた項目の列は覚える（Compose の `LazyStaggeredGridLaneInfo.kt` 21〜51 行目、跳ぶ時の始めは `LazyStaggeredGridState.kt` 677〜699 行目と `LazyStaggeredGridScrollPosition.kt` 117〜119 行目）。先頭まで戻って列の始めがそろわない時は、覚えた列を捨てて先頭から並べ直す。そのフレームで、見えている最初の項目を画面の同じ位置に保つ（Compose の `LazyStaggeredGridMeasure.kt` 435〜495 行目。Android は止まった時に動きで直す、`StaggeredGridLayoutManager.java` 62〜94 行目と 266〜310 行目）。使う人には、遠くへ跳んで先頭へ戻ると、タイルが列の間で動くことがある。並べた範囲の外は、測った長さの平均と列の数で見積もる
  - WCT の形（先頭から全部を作って測る、`StaggeredLayout.cs` 222〜282 行目）は採らない。100 万項目の末尾へ跳ぶと 100 万行を作る
  - **持つもの（提案 3）:** 測った長さは、上の「揃えた段のタイル」の測った比と同じく、項目のキーで持つ。関数の道は、番号ごとに 4 つの配列を持つ: 始めの位置（double）、長さ（float）、そこまでの一番下（double、そこまでの項目の終わりの最大で、単調に増える）、列（ushort、全部の列を占める項目は印の値）。flutter_staggered_grid_view も同じ 4 つを番号ごとに持つ（`masonry_cache.dart` 26〜31 行目。double で 1 項目 26 B）。長さを持つのは、終わりの位置から引き直すと大きな位置で精度を失うためで（同じファイルの 27〜28 行目の注）、アプリの関数を引き直さずに済むためでもある。配列は分けて持ち、1 項目 22 B で、100 万項目で約 22 MB である（数えた値で、測っていない）
    - **位置の精度:** 始めとそこまでの一番下は double にする。100 万項目では位置が 2^24（16,777,216）を越え、float では 2 DIP 以上の刻みになる。今の一覧と同じ決まりで、足し上げた長さと位置は double で持ち、行の矩形に置く時に float にする。今の一覧のキーごとの長さの累積の和は `double[]`（`src/XylemUI.Core/Elements/VirtualBlock.cs` 78〜80 行目）、`ListSignal` の一覧の `LengthTree` も double で（`LengthTree.cs` 23・59 行目）、位置は double で足してから float にする（`VirtualBlock.cs` 475〜476 行目の `PositionFrom`）。タイルの格子と揃えた段の区間の要約も、長さを double で持つ（`TileLines.cs` 704 行目の `SegmentSum`）。1 つの項目の長さは小さいので float のままにする
    - 番号から位置は、始めと長さと列を読む。位置から番号は、そこまでの一番下で二分探索する（同じファイルの 154〜177 行目と同じ形）。始めの位置は単調でないので、探索には使えない
    - 途中の番号 i から並べ直す時（挿入・削除・長さの変化）は、i より前を後ろから読み、列ごとに最後の項目の終わりと `MainSpacing` から、各列の今の一番下を戻す。全部の列を占める項目に当たったら、まだ戻していない列はその終わりにする（同じファイルの 119〜147 行目の `truncate`）。読むのは、全部の列に 1 つずつ当たるまでである
    - 列ごとの一番下を N 項目ごとに取っておき、間を関数で並べ直す形は採らない（提案）。1 項目あたりのメモリは減るが、位置から番号を引くたびに、その区間の関数を呼び直す
- **途中に足した・消した・並べ替えた時（Grill で決定、[コメント 7998122004](https://github.com/YUKIKEDA/XylemUI/issues/1788#issuecomment-7998122004)）:** 変わった番号から後ろを全部並べ直す。見えている最初の項目は、今の一覧のスクロールの基準（キーと、その始めからのずれ）で、画面の同じ位置に保つ。WCT は変わった番号から後ろを捨てて置き直し（`StaggeredLayout.cs` 111〜140 行目）、Android も変わった番号から後ろの列を忘れる（`StaggeredGridLayoutManager.java` 1568 行目の `invalidateAfter`）。後ろの列を保つ形は採らない。前の長さで後ろの位置が決まるので、保った列と前の変化が食い違う
- **作ったタイルの長さが見積もりと違った時（導いた。今の一覧のスクロールの基準、上の「スクロールの基準」）:** 違った項目から後ろを並べ直し、見えている最初の項目を画面の同じ位置に保って、スクロールの位置の数を直す。flutter_staggered_grid_view も、見えている最初の項目を基準にしてスクロールの位置を直す（`sliver_masonry_grid.dart` 264〜359 行目）。WCT は後ろを置き直すだけで、見えている項目を保たない（`StaggeredLayout.cs` 269〜275 行目）。作ったタイルは、上の「揃えた段のタイル」の「作ったタイルの測り直し」と同じく、行を layout するたびに主軸を決めない制約で測り直す
- **列の数か幅が変わるリサイズ（提案 4）:** 作ったタイルは作り直さず、Scope も残し、置き直すだけにする（上の「タイルの格子」の P10 と同じ）。関数の道は全部を置き直す。測る道は、測った長さを捨てる（列の幅で長さが変わるため。WCT も幅が変わると全部を捨てる、`StaggeredLayout.cs` 184〜188 行目）。見えている最初の項目を基準に、跳んだ先から並べる道で並べ直す
- **GridView（提案 5）:** 行 B4 の GridView の 4 つの overload に、`MasonryLayout masonry` を受ける 4 つを足す。役、選択、見出し、並べ替えは今の GridView と同じで、矢印キーは上の規則である。並べ替えの途中は、上の「揃えた段のタイル」の問い F と同じく、置いた後の並びを見せ、置く位置は動かす前の並びで読む
- **時期（提案 6）:** 上の「揃えた段のタイル」と同じく、設計はこの PR で決め、実装は v1 の部品の行（B1〜B12）の後に入れる
- **割り当て:** 行を作らないフレーム（スクロール、範囲の中のホイール）は 0 B である。並べる配列は使い回し、足りなくなった時だけ広げる
- **確かめ方:**
  - Core（ヘッドレス）: 列の数と幅。`FitTolerance` の 0・16・無限での列の選び方とカーソル（CSS の `Overview.bs` 788〜870 行目の例の 4 列で、1 列目が 4 列目よりわずかに高い時、16 では 1 列目、0 では 4 列目）。`FullLine` の位置。関数の道の正確な位置と、位置と番号の行き来。跳んだ先から並べる道で、遠くへ跳んで先頭へ戻った時に並べ直し、見えている最初の項目が画面の同じ位置にあること。挿入・削除・並べ替えで後ろを並べ直し、見えている項目が動かないこと。測った長さの違い。縦と横。受けない組み合わせの例外。行を作らないスクロールのフレームが割り当てないこと（Zero-Alloc のテスト）
  - Primitives: GridView の 4 つの向きの矢印（列の中と隣の列の基準の点）、横の一覧で入れ替わること、Tab と読み上げの番号の順
  - WARP: 縦と横、`FullLine` の見出しの画素
- **測ること（提案 7）:** `XylemUI.E2E` に場面 `masonry` を足す。窓も GPU も使わない（場面 `tilegrid` と同じ）。100 万項目で、関数の道と測る道の両方について、列の数が変わるリサイズのフレーム、遠くへの `ScrollToIndex`、スクロールのフレームの段ごとの時間と割り当て（行を作らないフレームは 0 B）を測る。関数の道の全部を置き直す時間は、ここで測ってから、1 フレームに収まらなければ設計に戻す。NativeAOT の Release で、`bench` の規則のとおり測り、記録は `docs/benchmarks/p02e5-masonry.md` に書く

**下にそろえる一覧（行 CT1。Grill の 1 巡目で、2026-12-24 にオーナーがすべて推奨のとおりに決定、Issue #1853）:** チャットの画面のように、新しい行が下に増え、使う人がいちばん下を見ている一覧の形である。専用の部品は作らず、`VirtualFor` に欄と口を足す（Grill の 4 巡目、Issue #868）。古いメッセージを上に足しても見えている行が動かないことは、上の「スクロールの基準」のまま行 P02e で入っている（Grill の 13 巡目、Issue #931）。吹き出しはテーマだけの部品で、メッセージの本文は行 DV1 の文書の形（ブロックの木）で持つ（同じ 2 つの決定）。型と欄の名前（`BottomAligned`・`FollowEnd`・`Growing`・`IsFollowing`・`AddedBelow`・`ScrollToEnd`）と既定は、下のコードのとおりに決まった（決定（[コメント 8016692287](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8016692287)））。上流は GPUI 0.2.2（zed の `crates/gpui`。Apache-2.0）の `src/elements/list.rs`、Flutter 3.50.4、Avalonia 12、microsoft-ui-xaml の ListView（`ItemsStackPanel`）、AccessKit の Windows の adapter で読んだ。Avalonia には下に付いていく仕組みが無く、`ScrollViewer.ScrollToEnd` だけを持つ（`src/Avalonia.Controls/ScrollViewer.cs` 453 行目）

```csharp
// XylemUI.Core に足す。型と欄の名前と既定は決定（Issue #1853 のコメント 8016692287）
public sealed record VirtualOptions
{
    // …今の欄…
    public bool BottomAligned { get; init; }   // 行が見える大きさより短い時、下に寄せる。Tab で入る行も最後にする
    public bool FollowEnd { get; init; }       // 下にいる間、新しい行と伸びる最後の行に付いていく
    public Func<int, bool>? Growing { get; init; }  // 伸びている途中の項目なら真。真の間は読まず、偽になった時に 1 回読む
}

public sealed class VirtualListState
{
    // …今の口…
    public IReadOnlySignal<bool> IsFollowing { get; }   // 付いていっているか。FollowEnd の無い一覧ではいつも false
    public IReadOnlySignal<int> AddedBelow { get; }     // 付いていかない間に、下に足された項目の数。付いていくと 0 に戻る
    public void ScrollToEnd();                          // いちばん下へ動き、FollowEnd の一覧ではまた付いていく
}
```

- **付いていく（決定（[Issue #1853 のコメント 8014682893](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8014682893)））:** `FollowEnd` の一覧は、いちばん下にいる間、新しい行が下に来ても、見える大きさが変わっても、いちばん下を見せ続ける。使う人が上へ少しでも動かすと止まる（ホイール、スクロールバーのつまみ、キー、タッチとタッチパッド）。どの方法でも、いちばん下から 1 論理画素以内に戻ると、また付いていく。GPUI も、上へ動かすとすぐ止め（`list.rs` 938〜940 行目）、下から 1 px 以内に戻ると再開する（同 1209〜1217 行目）。WinUI の `KeepLastItemInView` も、端から 0.5 px 以内の時だけ付いていく（`dxaml/xcp/dxaml/lib/ModernCollectionBasePanel_ViewportManagement_Partial.cpp` 75〜79 行目）
  - 導いた（上の決定「上へ少しでも動かすと止まる」から。アプリの動かしも、使う人の動かしと同じく下から離す）: アプリが `ScrollToIndex` か `ScrollState.ScrollTo` で、いちばん下でない所へ動かした時も止まる。GPUI の `scroll_to` も、最後より前の項目へ動かすと止める（`list.rs` 669 行目）。止めないと、次の layout が位置を下へ戻し、アプリの動かしが効かない
  - 初めて出した時（決定（[Issue #1864 のコメント 8017137731](https://github.com/YUKIKEDA/XylemUI/issues/1864#issuecomment-8017137731)、2026-12-24））: いちばん下を見せ、付いていく。別の会話に丸ごと替えた時（前の項目が 1 つも残らない時）も同じで、`AddedBelow` は 0 に戻る。GPUI も、付いていく形にした時から付いていく（`list.rs` 617〜625 行目）。アプリが最初の layout の前に `ScrollState.ScrollTo` か `ScrollToIndex` で位置を決めていれば、その位置から始め、いちばん下でなければ付いていかない（導いた。上の「アプリの動かしも、下から離す」から）。位置の値が変わらない時（先頭を指した時や、行の長さがまだ分からない時）も同じである
  - 同じ `VirtualListState` で一覧を作り直した時（導いた。位置は state が持つので、作り直しても続きから始まる）: 前の一覧が付いていっていれば、付いていく。止まっていれば、同じ位置に止まる。項目は、前の一覧の最後の並びと、「読む物」と同じ基準で比べる。`AddedBelow` は、一覧が無い間に来た項目も数え、並びから消えた項目は数えない。前の項目が 1 つも残らなければ、別の会話として、いちばん下から始める。Tab で入る行の「前にフォーカスがあった行」も引き継ぐ。最初の layout の前にアプリが位置を決めたら、それを使う
  - 1 論理画素より小さい動き（導いた。「上へ少しでも動かすと止まる」と「1 論理画素以内に戻ると」から）: 上への動きは、1 論理画素より小さくても止める。再開するのは、下への動きが 1 論理画素以内に入った時だけである。上への小さな動きを再開と見ると、流れて伸びる一覧から、タッチパッドのゆっくりした動きで離れられない
  - 端の方が来た時（導いた。「いちばん下にいる間」から）: 行が減るか箱が高くなって、見えている所がいちばん下になったら、また付いていく。全部の行が箱に収まる一覧には、下へ動かす余地が無く、使う人が再開できないからである
  - 一度に動く: 付いていく時の位置は、layout の後に一度に端へ置く。§3.4.1「滑らかなスクロール」のとおり、XylemUI のスクロールはなめらかに動かさない。GPUI も、付いていく間は layout のたびに位置を端に置き直すだけである（`list.rs` 1043〜1049 行目）
  - 決めた所: 付いていくかの判定は layout の後（`AfterLayout`）に行う。付いていく間は、上の「スクロールの基準」の基準の行を使わず、内容の長さから位置を決める。止まっている間は、今までどおり基準の行で位置を保つ。そのため、上に古い行を足しても、下に新しい行を足しても、見えている行は動かない
- **伸びる最後の行（決定（[コメント 8014686636](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8014686636)））:** 付いていく間に最後の行が伸びる時（流れて増える AI の答え）、行が画面より高くなっても、最後の行の下の端を見せ続ける。GPUI の `scroll_to_end` も、伸びている最後の行の下の端を見せる（`list.rs` 597〜602 行目）。行の長さの変化は、今の「大きさのキャッシュ」が layout で拾うので、新しい知らせは要らない
- **短い一覧（決定（[コメント 8014688666](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8014688666)））:** `BottomAligned` の一覧は、行が見える大きさより短い時、上に空きを作って下に寄せる。GPUI の下向きの一覧（`ListAlignment::Bottom`）も、足りない分を上に空ける（`list.rs` 1158〜1173 行目）。Flutter の逆向きの一覧（`reverse`）も、下から並べる（`packages/flutter/lib/src/widgets/scroll_view.dart` 159〜173 行目）
  - 画面より長い時（決定（[Issue #1864 のコメント 8017144946](https://github.com/YUKIKEDA/XylemUI/issues/1864#issuecomment-8017144946)、2026-12-24））: `BottomAligned` だけの一覧も、初めはいちばん下を見せる。その後は付いていかない。GPUI の下寄せの一覧も、位置を決めていない間は下を見せる（`list.rs` 784 行目）
  - 決めた所: 空きは箱の始めの側の余白として layout が足す。行の順、Tab の順、a11y の順は変えない。ヒットテストは空きに何も当てない。`VirtualListState.PositionOf` と `IndexAt` は空きを数える（`Scroll` の位置の座標で答える口なので、空きを数えないと、ListBox の範囲選択などが別の行を選ぶ）
- **Tab で入る行（決定（[コメント 8014690336](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8014690336)））:** `BottomAligned` の一覧に、外から Tab で初めて入った時は、いちばん新しい（最後の）項目の行にフォーカスする。行が作る範囲の外なら、`FocusIndex` と同じく、その行まで動かしてから移す。一覧の中の Tab と Shift+Tab は今の順のままである。2 回目からは、前にフォーカスがあった行に入り、その項目が並びに無ければ最後の行に入る（決定（[Issue #1864 のコメント 8017142365](https://github.com/YUKIKEDA/XylemUI/issues/1864#issuecomment-8017142365)、2026-12-24））。その行にフォーカスを受ける物が無ければ、作ってある行のうち、いちばん下の受ける行に入る（導いた。上の決定の「いちばん新しい行」から）。WinUI も、`KeepLastItemInView` の一覧に初めてフォーカスが来た時、最後の項目を選ぶ（`dxaml/xcp/dxaml/lib/ListViewBase_Partial.cpp` 2097〜2115 行目）
- **新しいメッセージのボタン（決定（[コメント 8014716032](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8014716032)））:** 一覧は、付いていっているか（`IsFollowing`）と、付いていかない間に下に足された数（`AddedBelow`）を知らせ、下へ戻る命令（`ScrollToEnd`）を持つ。ボタンはアプリが作る。GPUI の一覧も状態だけを出す（`list.rs` 652 行目の `is_following_tail`、183 行目のスクロールの知らせの `is_following_tail`）
  - 導いた（上の「読む物」と同じ基準。上に足した古い項目まで数えると、古い履歴を読み込むたびに数が増え、新しいメッセージの数にならない）: `AddedBelow` が数えるのは、「読む物」の基準（変わった後の並びを後ろから見て、前からあった最初の項目）より後ろに来た項目である。上に足した古い項目と、基準より前の差し替えは数えない。付いていく時に 0 に戻す
  - 数えるのは、今も並びにある項目だけである（決定（[Issue #1864 のコメント 8017139729](https://github.com/YUKIKEDA/XylemUI/issues/1864#issuecomment-8017139729)、2026-12-24））。離れている間に来た「入力中」の行が答えの行に替わったら、数は 1 である
- **読み上げ（決定（[コメント 8014713891](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8014713891)）。読ませる道は導いた）:** 新しいメッセージの本文を、今の読み上げを遮らずに 1 回読む。行の読み上げ領域（`Live`）ではなく、行 AX5 の通知の口（§4.4.1「命令で読ませる口」、`Announcer`）の普通の重さで読ませる。理由は 3 つある
  - 作り直した行を読み直さない: AccessKit は `Live` を親から受け継ぎ（`accesskit_consumer/src/node.rs` 906〜910 行目）、Windows の adapter は、名前と `Live` を持つ節が足されるたびに LiveRegionChanged を出す（`adapters/windows/src/adapter.rs` 254〜262 行目）。仮想化した一覧では、スクロールで作り直した古い行も「足された節」なので、`Live` の行は古いメッセージを読み直す。役 Log の既定は Polite である（§4.4.1 の役の表）
  - 流れる間に読まない: 名前が変わるたびにも LiveRegionChanged が出る（同じファイルの 310〜321 行目）。流れて伸びる行を `Live` にすると、増えるたびに読み直す
  - 作る範囲の外でも読める: 下から離れている間に来たメッセージには、行の節が無い。通知の口は節によらずに読ませられる
- **読む項目（導いた。オーナーの決定「自動で 1 回読む」から）:** アプリが何も呼ばなくても、`FollowEnd` の一覧は、新しく最後に来た項目を 1 回読む。`FollowEnd` の無い一覧は、何も読まない（ほかの一覧が、項目を足すたびに話さないため）
  - 読む物: 項目の並びが変わった時、変わった後の並びを後ろから見て、変わる前の並びにもあった最初の項目を基準にし、基準より後ろに来た項目だけを読む。上に読み足した古い項目と、途中に足した項目は、基準より前なので読まない。最初に並びを埋めた時（前に項目が無い）と、別の会話に替えた時（前の項目が 1 つも残らない）は、何も読まない
    - 最後の項目が同じ変化で消えても、別の会話には替わらない: 「入力中」の行を答えの本文に差し替えた時や、送った物の仮の鍵を本当の鍵に替えた時は、前の最後の項目は無くなるが、その前の項目が残るので、それが基準になり、差し替えた項目を読む。仮の鍵を替えた項目は、来た時と替えた時の 2 回読まれる（決定（[コメント 8016211777](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8016211777)）。読ませたくないアプリは、鍵を替えずに項目の中身を替える）
    - 基準を探すのは、変わった後の並びの後ろから、変わる前の鍵の索引を引くだけである。後ろに来た項目の数だけ見るので、並びの長さによらない。差し替え（`ListSignal`）では、並びの一部しか届かず、消えた項目の前の順が残らないので、変わった後の並びから見る。並べ替えが無ければ、変わる前の並びの後ろから見ても同じ項目になる
  - 順: 一度に何件も来た時は、並びの順に全部読む。行 AX5 の決定のとおり、普通の知らせは順に全部読まれる（UIA の All）
  - 読み上げの途中に来た行: 上の決まりのとおり、後ろに来た項目だけが知らせになり、行を作ること自体は何も読ませない。一覧が行に書く `Live` は Off にする。一覧の役が Log（既定 Polite）でも、行は受け継がない。行が自分の `Accessible` で `Live` を書けば、その値が勝つ
  - 読む時: 変わったフレームの layout の後に読む。行の節がもうあれば、そのたたんだ名前を読む。作る範囲の外で節が無ければ（下から離れている時）、`VirtualOptions.AccessibleItem(index)` の名前を読む。どちらも無ければ読まない（決定（[コメント 8016207578](https://github.com/YUKIKEDA/XylemUI/issues/1853#issuecomment-8016207578)）。チャットの見本は `AccessibleItem` を渡す）
  - 窓を最小化している間に来た項目: 読まない。窓を戻した後に来た項目から読む（決定（[Issue #1864 のコメント 8099039730](https://github.com/YUKIKEDA/XylemUI/issues/1864#issuecomment-8099039730)、2026-12-26））。最小化した窓はフレームを走らせないので（§2.11）、この決まりが無いと、戻した時に間の項目を続けて全部読む。来たことをすぐ知らせたいアプリは、OS の通知を使う。隠した窓も同じである（導いた。隠した窓もフレームを走らせない）
- **伸びている項目（導いた。オーナーの決定「自動で 1 回読む」から。伸びるたびに読むと 1 回にならず、来た時に読むと最初の切れ端しか読まれない）:** 流れて伸びる答えのように、まだ書き終わっていない項目は、アプリが `VirtualOptions.Growing` で印を付ける。一覧は、印のある項目を読まずに覚えておき、印が外れた時に 1 回読む。`Growing` は待っている項目についてだけ、Signal を読む Effect の中で呼ぶので、アプリは項目の伸びの印をシグナルで持てばよい。待っている項目が並びから消えたら、読まずに忘れる
  - 印を外し忘れた時: その 1 件だけが読まれない。待つのはその項目だけで、後ろに来た項目は今までどおり来た時に読む。一覧は、外れるのを待つ項目を、読む順の列の先頭に置かないからである
  - 印を付け忘れた時: 来た時の最初の切れ端だけを 1 回読み、後の伸びは読まない。印の無い項目は、来た時に書き終わったものとして読むからである。見ている人と同じく、何かが来たことは分かる
  - 窓を最小化か隠している間（導いた。上の「窓を最小化している間に来た項目」から）: その前に来て、その間に印が外れた項目も読まない。その前に来て、戻した後に印が外れた項目は読む。その間に来た項目は、戻した後に印が外れても読まない
  - 一覧を同じ `VirtualListState` で作り直した時（導いた。上の「作り直しても続きから始まる」と「最初に並びを埋めた時は読まない」から）: 作り直した一覧の初めの項目は読まない。前の一覧で待っていた項目は、印が外れた時に読む
- **ほかの欄との組み合わせ（導いた。子のある箱への `For` と同じく、使えない組み合わせは作る時に `ArgumentException` で知らせる、§2 の XYLEM130 と上の `For` の決まり）:** `BottomAligned`・`FollowEnd`・`Growing` は、縦に並ぶ行の一覧（`Axis` が縦で、`Tiles` も `Loop` も無い一覧）だけが持つ。`Loop` の一覧は端が無く、付いていく下も寄せる下も無い。横の一覧とタイルの一覧には、チャットの使い道が無く、GPUI の `list` も縦だけである（`list.rs` 164〜169 行目の `ListAlignment` は Top と Bottom だけ）。そのため、ほかの一覧にこの 3 つを付けると、`VirtualFor` は作る時に `ArgumentException` を投げ、付けた欄と合わない欄の名前を伝える。黙って無視すると、付いていかない理由がアプリから見えないためである。`Loop` の一覧で `ScrollToEnd` を呼ぶと、`InvalidOperationException` を投げる（決定（[Issue #1864 のコメント 8017538893](https://github.com/YUKIKEDA/XylemUI/issues/1864#issuecomment-8017538893)、2026-12-24））
- **添付（導いた。チャットだけの部品を作らない決定、Issue #868 から）:** 画像やファイルの添付は、アプリが吹き出しの中に置く要素である（画像、ファイルの名前のチップ）。新しい部品は足さない
- **割り当て:** 付いていくフレーム、伸びる最後の行のフレーム、`IsFollowing` と `AddedBelow` の変化は割り当てない。読み上げは、聞いている client がいない時は名前を読まず、何も割り当てない（AX5 の提案のとおり）。伸びている項目を待つ列は、項目が来たフレームだけ使い、使い回す
- **確かめ方:**
  - Core（ヘッドレス）: 付いていく間の新しい行・伸びる最後の行・見える大きさの変化。止まる動き（ホイール、つまみ、キー、`ScrollToIndex`）と、1 論理画素以内での再開。止まっている間に上と下へ足しても、見えている行が動かないこと。`BottomAligned` の空きと、ヒットテストと Tab と a11y の順。外から Tab で入った時の最後の行。`AddedBelow` の数え方。読む・読まない（後ろに来た項目、一度に来た何件の順、上に足した項目、途中に足した項目、最初に埋めた時、別の会話に替えた時、作る範囲の外の項目、`FollowEnd` の無い一覧）、`Growing` の印が外れた時の 1 回、外し忘れた項目が後ろの項目を止めないこと、行の `Live` が Off であること
  - 割り当て: 付いていくフレームと、最後の行が伸びるフレームの割り当てが 0 であること（Zero-Alloc のゲート）
- **測ったこと:** `XylemUI.E2E` の場面 `chatlist` で、1 万と 10 万項目の、付いていく間に 1 フレームに 1 行足すフレームと、最後の行が 1 フレームに 20 ずつ伸びるフレームの時間と割り当てを、`FollowEnd` の無い一覧と比べた。窓も GPU も使わない（場面 `tilegrid` と同じ）。結果は [ct1a-chat-list.md](../benchmarks/ct1a-chat-list.md) にある
- **実装の分け方:** 行 CT1a（Core の欄と口、読み上げ、上の確かめ方と測ること）と、行 CT1b（Fluent の吹き出しの見た目と、見本 `samples/Chat`）に分ける（ロードマップ）。行 CT1b の吹き出しと見本の決まりは、§13.1「チャットの見本と吹き出し」にある

**2 軸の仮想化の残り（行 V2D。Grill の 1 巡目と 2 巡目で、2026-12-26 にオーナーがすべて推奨のとおりに決定、Issue #2021）:** 行 B4 の実装の 2 つ目（PR #1393）は、縦の一覧の横のスクロールと、列の仮想化（`VirtualColumns` と `VirtualCells`、§13.1「列の仮想化の Core の形」）を入れた。この行は、その上に、編集できる表（行 DG1）と予定表のタイムライン（行 SC6）に要る 3 つを足す。範囲の外で持つセル、先頭の列の固定、列をまたぐ項目の仮想化である。上流は次の版で読んだ。

- Windows Community Toolkit `rel/7.1.2` の DataGrid（以下 WCT。パスは `Microsoft.Toolkit.Uwp.UI.Controls.DataGrid/DataGrid/` から）
- Avalonia の DataGrid `12.1.2`（`src/Avalonia.Controls.DataGrid/` から）と、TreeDataGrid `914572f49a`（`src/Avalonia.Controls.TreeDataGrid/` から）
- Flutter `3.50.4`（`packages/flutter/lib/src/` から）と、two_dimensional_scrollables `0.5.9` の TableView（`packages/two_dimensional_scrollables/lib/src/table_view/` から）
- zed v1.25.3（`crates/` から。GPL なので、見える動きだけを使う）

今の形の費用は、試しの場面で測った（NativeAOT、窓と GPU を使わない、3 回。PC がほかの計測で混んでいたので幅で書く）。

- 10 万行 × 50 列の表（セルは文字）: 作るノードは 1,082 個である。横と縦のスクロールは 1 フレーム 0.17〜0.30 ms で、割り当ては 1.4〜2.6 KB である。40 列離れた所へ飛ぶフレームは、見えるセルを全部作り直すので、3.6〜6.5 ms で約 1 MB を割り当てる。表の形は、今のままで足りる
- タイムライン（300 行、1 週間、1 行に 60 件の予定）: 作った行が自分の予定を全部作る形では、ノードは 2,906 個、横のスクロールは 1 フレーム 0.49〜0.81 ms である。見える所の前後 500 px の予定だけをアプリが選んで作る形では、ノードは 498 個、0.08〜0.20 ms である。ただし、選び直すたびに約 0.4 KB を割り当てる。この差を Core に入れるのが、下の「列をまたぐ項目」である

- **範囲の外で持つセル（決定、[Issue #2021 のコメント 8087788586](https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087788586)）:** 列が横の範囲（`VirtualColumns.Range`）の外へ出ても、次のセルは捨てずに持つ。今は、範囲の外の列のセルは、どれも捨てる（`CellsHost.Window` が範囲の列だけを渡す）。
  - 持つセルは、上の「範囲の外へ出た行」と同じ 3 つである。フォーカスを持つノードを含むセル、ポインタのキャプチャか D&D の元を含むセル、`.KeepAlive(keep)` の Signal が true のセルである（導いた。行の決まりを列に当てる）。`KeepAlive` は、`VirtualCells` の `render` が返したセルの根に付ける。新しい口は足さない
  - 持ったセルは、layout も描画もヒットもさせない。状態（打った文字、変換の途中の文字、カーソル）はそのまま残る。列が範囲へ戻ると、同じノードを置き直す。行の決まりと同じである
  - 編集できる表は、今のセルに `.KeepAlive` を付ける。今のセルが編集中でなくても持つ。持ったセルは a11y の木に残し、行の今のセル（`ActiveDescendant`）は、見える所から出た後もそのセルを指す（導いた。答えの「読み上げも今のセルを読み続ける」）。今は、作っていない列の今のセルでは `ActiveDescendant` が空になる（`DataGrid.cs` の `ShowActive`）
  - セルの入れ物が `For` に渡す並びは、範囲の列に、範囲の外で持つセルの列を足した、列の番号の順の並びである。行の layout（`LayoutAlgorithm.Cells`）は、k 番目のセルを、範囲の始めから k 番目の列でなく、そのセル自身の列の位置に置く。持ったセルは、置くだけで layout しない（内部の選択）
  - WCT は、今のセルを範囲の外でも残し、空の矩形で切り抜く（`DataGridCellsPresenter.cs` 134〜155 行目の `EnsureCellDisplay`）。TreeDataGrid は、フォーカスを含む要素を使い回さずに持つ（`Primitives/TreeDataGridPresenterBase.cs` 682〜688 行目の `RecycleElement`）。Flutter は、keep-alive の印のある子を捨てずに取っておく（`widgets/two_dimensional_viewport.dart` 1354〜1367 行目の `_cacheKeepAlives`）。スクロールで編集を確定する上流は無い
- **先頭の列の固定（決定、[Issue #2021 のコメント 8087788939](https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087788939)・[8087789248](https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087789248)・[8087840075](https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087840075)）:** アプリは、表の列の設定に「先頭から何列」と書く。見出しの行と本体の行は、同じ `VirtualColumns` を読むので、同じ列が固定される。
  - 決定（[Issue #2021 のコメント 8087951431](https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087951431)）: 口は `VirtualColumns.FrozenCount`（`int`、既定は 0）である。WCT は `FrozenColumnCount`（`DataGrid.cs` 965 行目）、Flutter は `pinnedColumnCount`（`table.dart` 174 行目）である。`Table` と `DataGrid` の設定は、同じ名前の欄を `IReadOnlySignal<int>?` で持ち、表を出した後でも数を変えられる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/1822#issuecomment-8285150033)、§13.1「編集できる表」）
  - 固定した列のセルは、範囲によらず、いつも作る。`Range` は、固定しない列の範囲だけを持ち、その始めは `FrozenCount` 以上である。範囲を引く見える幅は、箱の見える幅から、固定した列の幅の和を引いた値である
  - 固定した列のセルは、描画とヒットの段で、箱の横のスクロールの分だけ平行移動して、同じ所に留める。layout は走らせない（§13.1 の「上に残す行のノード」と同じ形。横のスクロールに layout が走らないことは、今の表と同じである）。固定した列のセルは、同じ行の動く列のセルの後に描く。動く列のセルは、固定した列の右の端で切る（内部の選択）。a11y の木の枠は、描く位置にする
  - 境には専用の線を引かない。境は、ほかの列の境と同じ見た目で、動く列のセルが境の下へ入って切れて見える。WCT と Avalonia の DataGrid は、固定の幅だけ横のスクロールバーをずらし（WCT の `DataGrid.cs` 8434〜8440 行目の `_frozenColumnScrollBarSpacer`）、線を持たない。Flutter の TableView は、区画ごとに切り抜いて描き（`table.dart` 1787〜1912 行目の `pushClipRect`）、境の線も列の飾り（`TableSpanDecoration`）で描く。zed は、列の幅を変える区切りを、固定した所では動かない形で描くだけである（`crates/ui/src/components/data_table.rs`）
  - **固定した列が見える幅以上の時:** 固定した列の幅の和が、箱の見える幅以上の間は、固定をやめ、行全体を横にスクロールする。どの列にも届くためである。見える幅のほうが大きくなると、固定に戻る。ちょうど同じ幅は固定しない。WCT は固定を続け、固定の幅が見える幅以上だと横のスクロールバーを出さない（`DataGrid.cs` 5114〜5141 行目）。Flutter は、debug のビルドで書き出すだけである（`table.dart` 734〜745 行目）
    - 切り替わる時、横のスクロールの位置の値は変えない（導いた）。どちらの形でも、位置の上限は「全部の列の幅の和 − 箱の見える幅」で同じなので、値もスクロールバーのつまみもそのままでよい。固定に戻ると、固定した列の右に、その位置からの動く列が見える
  - 今のセルを見える所まで動かす時（`RevealColumn`）、固定した列は動かさない。動く列は、固定した列の右の端から見える所まで動かす（導いた）。WCT も、固定した列ではスクロールせず、動く列を固定の右の最初の列まで動かす（`DataGridColumns.cs` 1758〜1800 行目の `ScrollColumnIntoView`）
  - 固定した列のセルも、上の「範囲の外で持つセル」の決まりを受ける。固定した列はいつも作るので、持つ決まりが効くのは、固定をやめた間だけである
- **列をまたぐ項目（決定、[Issue #2021 のコメント 8087789595](https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087789595)）:** 行の中に、横の始まりと長さを持つ項目を並べ、見える範囲と前後の `CacheExtent` に掛かる項目だけを作る。タイムラインの予定が使う。
  - 決定（[Issue #2021 のコメント 8087951735](https://github.com/YUKIKEDA/XylemUI/issues/2021#issuecomment-8087951735)）: 口は次のとおりで、項目ごとに始まりと長さを 1 つの組（`SpanPlace`）で受ける。比べた上流に、画素の位置で並べる同じ口は無い

    ```csharp
    public readonly record struct SpanPlace(float Start, float Length);   // 入れ物の中の横の位置と長さ（画素）
    public static Element VirtualSpans<T, TKey>(this Element strip, VirtualListState list,
        IReadOnlySignal<IReadOnlyList<T>> items, Func<T, TKey> key, Func<T, SpanPlace> place,
        Func<IReadOnlySignal<T>, Element> render) where TKey : notnull;
    ```

  - 位置は画素で受け、列の番号では受けない（導いた）。予定は、9:10 のように、時間の目盛りの間でも始まるので、列の番号では書けない。Flutter の TableView は、またがるセルを列の番号で書く（`table_cell.dart` 94〜111 行目）
  - 作る範囲は、箱の横の見える範囲に前後の `CacheExtent` を足し、入れ物（`strip`）の座標に移した区間である。固定した列がある時は、見える範囲から固定した列の分を除く。範囲は、layout の後の batch で引く（`VirtualColumns` と同じ）
  - 項目の並びが変わった時に、始まりの順の番号の並びと、そこまでの終わりの最大（単調に増える）を作り直す。区間に掛かる項目は、終わりの最大の二分探索で最初の候補を、始まりの二分探索で最後の候補を引き、その間を調べる（内部の選択。上の「メイソンリー」の「そこまでの一番下」と同じ形）。並びの数が変わらない時は、配列を使い回す
  - 行ごとに、作る項目の組が変わらない位置の区間を持つ。横のスクロールがその区間の中にある間は、何も書かない。作る組が変わらないスクロールのフレームは、割り当て 0 である（内部の選択）
  - 項目は、横に `Start` の位置と `Length` の幅で置く。縦の位置と高さは、項目自身の layout（margin と高さ）で決める。重なる予定の段の分け方は、行 SC6 が決める
  - 作った項目は、並びの番号の順に入れ物の子にする。Tab の順と読み上げの順も、この順である（導いた。上の「メイソンリー」の「項目の順・Tab の順・読み上げの順」の決定と同じ）。始まりの位置の順には並べ替えない。Tab と読み上げソフトが並びの順に進むので、アプリは項目を時刻の順に渡すよう、XML のドキュメントに書く。タイムラインの予定を並べる順は、行 SC8 が並びで決める
  - 右から左の向きでも、`Start` は入れ物の左の端から数える（導いた。今の表は、右から左でも列を鏡にしない。`TableTests.RightToLeft_KeepsTheHeaderAndItsGrips_LeftToRight`）。これは最後の形ではない。行 P03b3 と P03b7 で、右の端から数え、表とタイムラインを右から左に並べる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/163#issuecomment-8302271692)、§3.5）
  - 作る範囲は、始まりを含み終わりを含まない区間である。長さが 0 の項目（時刻 1 点の印など）は、`Start` が区間の中にある間だけ作る（導いた。半開きの区間から決まる）
  - `place` が、有限でない `Start`、負か有限でない `Length` を返したら、`InvalidOperationException` にする（導いた。下の行ごとの長さを渡す口の、悪い値の決まりと同じ）。`place` は、並びが変わった時と、`place` が読んだシグナル（時間の目盛りの幅など）が変わった時に、全部の項目に 1 回ずつ呼ぶ。スクロールでは呼ばない（内部の選択）。悪い値の例外は、Effect の中で投げるので、呼んだ側ではなく `ErrorReporting` に届く
  - 範囲の外で持つ項目は、上の「範囲の外で持つセル」と同じ 3 つである（導いた）。端の自動スクロールで、つかんだ予定が範囲の外へ出ても、キャプチャを持つので残る
  - a11y の木には、作った項目だけを載せる。今の一覧と同じである（下の §3.4.2「v1 a11yとの契約」）
  - Flutter の TableView だけが、またがるセルを仮想化する。またがる範囲のどのマスも同じセルを返し、最初に見えたマスがそのセルを作る（`table.dart` 1724〜1740 行目の `_mergedVicinities`）。WCT のセルの a11y は、行と列の広がりをいつも 1 と答え（`Automation/DataGridCellAutomationPeer.cs` 229〜257 行目）、Avalonia の DataGrid と TreeDataGrid と zed の表には、またがるセルが無い。時刻の範囲から項目を引く仕組みは、どの上流にも無い
- **予定表のタイムラインが足す 2 つの口（行 SC6、[Issue #2030](https://github.com/YUKIKEDA/XylemUI/issues/2030)）:** タイムライン（§13.1「予定表」）は、行ごとに高さが違い、長い予定の題名を見えている左端に残す。上の形だけでは、どちらも書けない。
  - **行ごとの長さを、作る前に渡す口（名前は[決定](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088620812)）:** `VirtualOptions` に、行の番号から長さを返す関数を足す。`FixedExtent` の行ごとの形で、行を測らない。

    ```csharp
    public Func<int, float>? ExtentOf { get; init; }              // VirtualOptions。行の番号から長さ（論理画素、0 より大きい）
    public void InvalidateExtent(int index);                     // VirtualListState。1 行の長さが変わった
    public void InvalidateExtents();                             // VirtualListState。全部の行の長さを読み直す
    ```

    - 理由: タイムラインの行の高さは、重なる予定の数で決まり（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088254644)）、予定から計算できる。見積もりは全部の行で 1 つの値なので、スクロールで行を測るたびに、つまみの大きさと位置がずれる
    - 並びが変わった時に、関数を全部の行に 1 回ずつ呼び、番号ごとの長さと累積の和を作り直す（O(n)）。リストの signal（`ListSignal`）の一部の差し替えでは、入った行にだけ呼び、残った行は長さを持ち続ける。全部の行に呼ぶと、差し替えの手間が並び全体の数に比例するからである。残った行の長さも変わる時は、アプリが `InvalidateExtent` か `InvalidateExtents` を呼ぶ。`InvalidateExtent` は、差を累積の和に足す（O(log n)）。スクロールのフレームでは呼ばない（内部の選択）
    - 行の箱の長さは、渡した値にする。layout が測った値で書き換えない。中身が渡した長さを越えても、行は伸びない。`FixedExtent` の行と同じである（導いた）
    - 基準の行は、上の行の長さが変わっても画面の同じ位置に残る（導いた。上の「スクロールの基準」）
    - 0 以下か、有限でない値を返したら `InvalidOperationException` にする。`FixedExtent`・`EstimatedExtent`・`FillsViewport`・`Tiles` と一緒に渡したら `ArgumentException` にする（内部の選択）
    - **回る一覧と一緒に渡したら投げる（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2052#issuecomment-8090115725)）:** `Loop` と一緒に渡したら `ArgumentException` にする。回る一覧は、行の長さが 1 つと決まっていて（上の「回る一覧」）、位置を割り算で求める。`Loop` でも行ごとの長さを使えるようにするには、輪の作りを、累積の和と折り返しを合わせた形へ変えることになる。黙って無視すると、行が渡した長さにならない理由がアプリに分からない
    - **関数の無い一覧で読み直しを求めたら投げる（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2052#issuecomment-8090116040)）:** `ExtentOf` の無い一覧で `InvalidateExtent` か `InvalidateExtents` を呼んだら、`InvalidOperationException` にする。何もしないと、`ExtentOf` を渡し忘れた時に、呼んでも何も変わらず、理由が分からない
    - Flutter の `SliverVariedExtentList` も、番号から長さを返す `itemExtentBuilder` を受け、子をその長さに固定する（3.50.4 の `packages/flutter/lib/src/widgets/sliver.dart` 603〜674 行目、`rendering/sliver_fixed_extent_list.dart` 49〜50 行目）。累積の和は持たず、位置を求めるたびに始めから足す（同 74〜96 行目）
  - **項目の中の子を、見えている始まりの端に留める（内部の口。行 V2D の実装の 3 つ目、PR #2146 で `PinToSpanStart` として足した）:** `VirtualSpans` の項目の中の 1 つの子に印を付けると、描画とヒットの段で、その子を横へ平行移動する。`VirtualCells` のセルの中の 1 つの子にも、同じ決まりで効く（行 SC11 の見出しが使う。項目の始まりと長さは、セルの始まりと幅である。一覧の外の見出しの行でも効く。見出しの行の箱は、一覧の行が始まる所から始める）。項目の始まりが見えている端より前にある時、ずらす量は min(見えている端 − 項目の始まり, 項目の長さ − 子の長さ) で、0 より小さくしない
    - 理由: 題名は、見えている部分の左端に留まる（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2030#issuecomment-8088407429)）
    - 見えている端は、固定した列がある時は、その右の端である（導いた）。固定した列のセルの子は、セルごと留まるので動かさない（導いた）
    - 上の「先頭の列の固定」と同じ平行移動の口に載せ、ずらす量の計算だけを別に持つ。横のスクロールに layout は走らず、割り当ては 0 である（内部の選択）
    - a11y の木の枠は、描く位置にする（導いた。固定した列と同じ）。印の付いた子が木に節を持たない時は、その中の節の枠も描く位置にする
- **確かめ方:**
  - Core（ヘッドレス）: 範囲の外で持つセル（フォーカス、キャプチャ、`KeepAlive`）が、横のスクロールで残り、戻ると同じノードであること。`KeepAlive` が false になった次のフレームに捨てること。固定した列のセルが、横のスクロールで同じ画面の位置に留まり、そのフレームに layout が走らないこと。固定した列の幅の和が見える幅と同じ時は固定せず、1 画素広い時は固定すること。切り替わりの前後で横の位置の値が同じであること。またがる項目は、区間に掛かる物だけを作り、10 万項目の行でも作る数が見える数の分だけであること
  - Desktop: 編集できる表で、編集中のセルを横のスクロールで見える所から出して戻しても、打った文字とカーソルが残ること。今のセルが見える所から出た後も、行の `ActiveDescendant` がそのセルを指すこと
  - NVDA: 今のセルが見える所から出た後も、そのセルが読まれること（Issue #2021 の終わりの条件）。`SampleSpeechTests.DataGrid_CurrentCellScrolledOut_IsStillReadAsTheFocus` が、横のホイールで Name の列を見える所から出し、NVDA+Tab で読ませて確かめる
  - Core（行 SC6 の 2 つの口）: 長さの違う 1 万行で、作る前と作った後の内容の長さが同じであること。`ScrollToIndex` が、作っていない行へ 1 フレームで正しい位置に着くこと。中身が渡した長さを越えても行が伸びないこと。`InvalidateExtent` の後に後ろの行の位置が差の分だけ動き、基準の行が画面の同じ位置に残ること。関数の悪い値と、ほかの長さの設定と一緒に渡した時に投げること。留める子が、項目の始まりが見えている間は動かず、端を越えると端に留まり、項目の終わりでは項目と一緒に外へ出ること。固定した列がある時は、その右の端に留まること。ヒットと a11y の枠が描く位置にあること
  - 割り当て 0: 固定した列のある表の横のスクロールのフレームと、作る組が変わらないタイムラインの横のスクロールのフレーム。留める子のあるタイムラインの横のスクロールのフレーム
- **測ったこと:** `XylemUI.E2E` の場面 `table-scroll` に、10 万行 × 50 列で先頭の 2 列を固定する形を足した（PR #2102）。場面 `timeline` を足し、300 行 × 1 週間（1 行 60 件）を `VirtualSpans` で作る形と、全部を作る形を、縦と横のスクロールのフレームの段ごとの時間と割り当てで並べた（PR #2146）
- **実装の分け方:** 実装の 1 つ目は、範囲の外で持つセルと、編集できる表の今のセルである。2 つ目は、先頭の列の固定で、`Table` と `DataGrid` の設定と `table-scroll` の計測を含む。3 つ目は、列をまたぐ項目と、場面 `timeline` の計測である

### 3.4.1 スクロール座標系

スクロールバー・マウスホイールで`ScrollOffset`が変化するたびに、可視アイテムすべての`LayoutState.Rect`を書き換えて`Layout`dirtyを立てると、60/120fpsスクロール時に極めて重くなる。

仮想化した箱の行の`LayoutState.Rect`は、コンテンツ全体の仮想座標系（Virtual Canvas Space、スクロールオフセットを差し引く前の絶対座標）で保持する。スクロール位置の変化は Layout の無効化ではなく、リスト容器へ `Invalidate(..., ChangeKind.TransformProp)` し、`PaintCommand.ClipRect` と `PaintCommand.Transform(Matrix3x2.CreateTranslation(0, -scrollOffset))`（§5.0）のパラメータ変更として扱う。同一フレーム内で DisplayList と HitTestList を再構築してから次のポインタイベントのヒットテストに使う（§2.10）。レイアウトの再計算が必要になるのは、Viewport Reconciliation によって新規アイテムが実際に追加された場合、またはアイテムの実測サイズが判明して`MeasuredExtents`が更新された場合のみとする。

**V2（MoonBit 版で到達。C# 版で再到達させる）:** 仮想化なしの ScrollView でこの契約を確認した。offset 変更後も子の仮想座標は動かず、layout は増えない。クリップ外の Button が translate 後に画素として出る。ヒットは `InverseTransform`（translate の逆）とクリップ済み bounds。

**V3（MoonBit 版で到達。C# 版で再到達させる）:** 同じ契約の上に項目を動的追加した。Add は `Invalidate(Size)`、スクロールは `TransformProp`。item2 の `y=232` は offset=64 後も不変。

**スクロールする箱（V2 の Grill でオーナーが決定、Issue #343）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3。Taffy 0.13.0 を固定し、feature `content_size` を使う）と、Taffy main（0.15.0、e82f526）を読んで決めた。§3.2 の計測の呼び方が引く Taffy v0.15.1 とは別に、main の e82f526 を固定して読んだので、Taffy の版を上げるときは両方の引用を見直す。以下、Flutter のパスは `packages/flutter/lib/src/` から、Flutter の Windows の組み込みは `engine/src/flutter/shell/platform/windows/` から、Avalonia は `src/` から、GPUI は `crates/` から書く。

- **layout は CSS の `overflow` の意味:** 子は、スクロールする箱でも、箱の内容領域の中で普通の箱と同じく layout する。はみ出した分は、スクロールできる範囲として記録するだけである。スクロールする箱は BFC を作り、マージンを相殺しない（Taffy 0.13.0 の `compute/block.rs` 496〜514 行目）。flex の項目としては、最小の内容の寄与を flex-basis で打ち切る（同 `compute/flexbox.rs` 1063〜1065 行目、main 1525 行目）。GPUI は Taffy のままである。Flutter（`widgets/single_child_scroll_view.dart` 455〜460 行目、`_getInnerConstraints`）と Avalonia（`Avalonia.Controls/Presenters/ScrollContentPresenter.cs` 432〜434 行目）は、スクロールの軸で子に無限の空きを渡す。XylemUI の layout は CSS の部分集合なので（§3.1）、Taffy の Chrome の比べを基準に保てる形を採る。Taffy の XML テストのうち、Block と Flex だけで V2 の機能（`overflow`・`scrollbar-width`・`flex-basis: content`）を使う 54 件（block 23、blockflex 2、flex 21、leaf 8）を基準にする。実装（V2、Issue #347）では、そのうち 49 件が通る。残る 5 件（`block_margin_y_collapse_through_blocked_by_overflow_x_hidden`・`_x_scroll`・`_y_hidden`・`_y_scroll` と `block_height_stretch_margins_siblings`）は、スクロールする箱がマージンの相殺を止める一方で、その周りの兄弟と親のマージンを Chrome が相殺するテストである。XylemUI はマージンを相殺しないので（§3.2）、ほかの相殺のテストと同じ理由で除外の一覧に置く。RTL の 2 件（`block_overflow_scroll_direction_rtl`・`block_scrollbar_rtl`）は行 P03b、Grid の 1 件（`flex_container_baseline_column_scroll_container_clamped`）は行 P02f に残す
- **`overflow` の値:** `Visible`・`Clip`・`Hidden`・`Scroll` を軸ごとに持つ（`LayoutStyle.OverflowX`・`OverflowY`）。`Hidden` と `Scroll` の箱はスクロールする箱で、その軸では自動の最小サイズが 0 になる。`Clip` は切るだけで、スクロールする箱にしない（Taffy 0.13.0 の `style/mod.rs` 354〜391 行目の `is_scroll_container` と `maybe_into_automatic_min_size`、軸ごとの使い方は `compute/flexbox.rs` 830〜831 行目）。`Auto` と、片方が visible ならもう片方を auto と計算する CSS の規則は、Taffy と同じく持たない（Taffy の Chrome のテストは、指定した値を記録している）。ホイールが動かすのは `Scroll` の軸だけで、`Hidden` の軸はアプリの `ScrollTo` でだけ動く。CSS Overflow 3 の `hidden` は、利用者の操作ではスクロールせず、プログラムからはスクロールできる箱である。GPUI も、ホイールの量を `Overflow::Scroll` の軸にだけ渡す（`gpui/src/elements/div.rs` 3354〜3370 行目）
- **ベースライン:** 縦がスクロールする箱（`OverflowY` が `Hidden` か `Scroll`）のベースラインは、自分の枠の箱の中に収める。中身がスクロールで動いても、行の並びが揺れない（Taffy 0.13.0 の `compute/flexbox.rs` 1519〜1521・2034〜2038 行目）
- **スクロールバーの幅:** `LayoutStyle.ScrollbarWidth`（既定 0）は、`Scroll` の軸でだけ、内容領域の内側に場所を取る（縦にスクロールするなら右、横なら下。Taffy 0.13.0 の `compute/flexbox.rs` 458〜471 行目、`compute/block.rs` 443〜448 行目）。内部の印 `LayoutStyle.ScrollbarGutterAtStart` が立つ箱では、縦の棒の溝を左に取る。中身の箱は溝の後から始まり、見える範囲とスクロールの範囲は左の溝を除く。Flex・Block・Grid とも同じで、Grid は列の揃えの始まりと、線の無い絶対位置の子の padding の箱も溝の後にずらす（Taffy 0.15.1 の `compute/block.rs` 505〜507 行目、`compute/flexbox.rs` 530〜531 行目、`compute/grid/mod.rs` 676 行目）。印は `ScrollBars` が書字の向きから書く（§13.1「右から左の棒の側」）。行 P03b9 で、この印をやめ、箱の向き（`LayoutStyle.Direction`）から読む形にする（それまで印を残す理由は §3.5「途中の段」）。印は `Position` と同じバイトの 1 ビットに置き、`LayoutStyle` の大きさは変わらない。既定の 0 では場所を取らない。比べた 3 つの見えるスクロールバーは、中身に重ねて描く別の部品で、場所を取らない（Flutter の `widgets/scrollbar.dart` 2268〜2271 行目、Avalonia の Fluent の `ScrollViewer.xaml` 69〜71 行目の `AllowAutoHide`、zed の `ui/src/components/scrollbar.rs` 1257〜1264 行目）。XylemUI は 3 つと違い、棒を常に見せる時（OS の設定か、アプリが選んだ `Always`）は、この幅で溝を取って中身を覆わない。隠れる棒は 3 つと同じく重ねて場所を取らない（行 B10 の問い 5 で決定、§13.1「スクロールの組」）。見えるスクロールバーは行 B10 の部品で作った（D14 の Grill で §13.1 の表が B10 に置いた。Grill の 12 巡目、Issue #927）。棒が常に見える時に溝を取る形と、中身と一緒に動かない子（`.Pinned()`）は §13.1「スクロールの組」に書く
- **スクロールできる範囲:** Taffy main の `scrollable_overflow_rect` の求め方にする（`tree/layout.rs` 603 行目、最大の位置は 693〜712 行目）。スクロールする箱は両軸とも自分の枠の箱だけを親に寄与し、`Clip` はその軸だけを止める（`compute/common/scrollable_overflow.rs` 25〜62 行目）。末尾の padding はスクロールする箱だけが足す（`compute/block.rs` 871〜882 行目）。Taffy 0.13.0 の `content_size` は、Visible の軸だけが子の内容を伝える古い形（`compute/common/content_size.rs` 8〜34 行目）。Flutter は `max(0, 子 − 自分)`（`single_child_scroll_view.dart` 444〜453 行目）、Avalonia は子の bounds に margin と padding を足した `Extent`（`ScrollContentPresenter.cs` 532〜533・570〜583 行目）、GPUI は子の bounds の和から自分で求める（`gpui/src/elements/div.rs` 1985〜2013 行目）。Taffy のテストが持つ Chrome の `scroll_width`・`scroll_height` とも比べる。範囲は、スクロールする箱についてだけ、layout が確定させた子孫の箱をたどって求める（`LayoutEngine.ScrollableOverflowOf`）。layout の pass の後に状態を持つ箱へ書くときと、ホイールが状態の無い箱を動かすときに求める。Taffy は、どのノードの layout でも矩形を求める。XylemUI の最初の実装もノードごとに求めたが、`layout` の S6b の場面で、1 か所を変えた後の layout が main より約 17 % 長かった（`docs/benchmarks/v2-scroll.md`）。葉は、内容が自分の内容の箱からはみ出したときだけ、内容の右と下の辺をキャッシュに残す（`LayoutState.ContentOverflows`）。この走査は、変わらない部分木もたどる。10,101 ノードの S6b の木を 1 つのスクロールする箱に入れると、1 か所を変えた後の layout の pass（約 22 µs）に、範囲を書く 106〜117 µs が足される（PR #348 のレビュー）。行 V3b で、変わらない部分木の分を使い回す（V3 の Grill、Issue #363）。ノードごとに、そのノードの部分木がはみ出す量を、その値が古いかどうかの印と一緒に覚え、layout の pass が部分木のどの矩形も変えなかったノードは、覚えた値を使う（下の「覚えた値を古いとする印」）。覚える先は `UiNode`（576 バイトで上限）ではなく、ノードの番号で引く測りのキャッシュ（`MeasureCache`）の側の配列にする。Taffy も、キャッシュから返したノードの layout の結果（`content_size` を含む）を求め直さないので、たどる量が layout し直したノードの数で決まる（Taffy 0.13.0 の `tree/layout.rs` 161〜166 行目の `LayoutOutput`、`compute/mod.rs` 174〜186 行目の `compute_cached_layout`）。どのノードの layout でも求める形は、上に書いたとおり約 17 % 長かったので採らない。`Versions.DescendantLayout` は、部分木の矩形が変わったときに最も近い layout 境界まで上がるだけで、境界の上の祖先には届かない。
  - **覚えた値を古いとする印（V3b の Grill でオーナーが決定、Issue #372）:** layout の pass が commit したノード（大きさを確定させたノード）に、覚えた値が古いという印を立てる。commit は layout root から下へ進むので、commit したノードは layout root の下でつながった部分木になり、印を立てるのにたどる必要は無い。それに加えて、layout root ごとに、その親から親の鎖を上がって印を立てる。上がるのを止めるのは、もう印のある祖先と、スクロールする箱（どちらかの軸が Hidden か Scroll）である。スクロールする箱には自分の印を立ててから止まる。スクロールする箱は親に自分の枠の箱しか渡さないので、その外の値は変わらない。Clip だけの箱は、もう一方の軸の中身を親に渡すので止めない。layout root そのものがスクロールする箱でも、その親から上がる。layout root は、自分の枠の箱を変えて layout を終えることがある。V3b の無作為なテストでは、最後の入力で layout し直したスクロールする箱の高さが 12 から 0 になり、親に印を立てない形では、親の範囲が古い箱のまま残った（#376 の実装）
  - 範囲を書くときは、印の無いノードの覚えた値をそのまま使い、印のあるノードだけを直下の子の覚えた値から求め直して、印を下ろす。範囲を書く仕事は、変わったノードの数と、そこからスクロールする箱までの深さで決まる。印を下ろすのは範囲の求め直しだけで、ほかのどこでも下ろさない。新しいノードは、解放したノードの番号を使い回すときも、印を持って始まる（`UiTree.CreateNode` が覚えた値を消す）。layout される前に範囲が読まれることがあるので（子を足した後、layout の pass の前に、ホイールが状態の無い箱の範囲を読むとき）、commit の印だけでは足りない（#373 のレビュー）。求め直しは、スクロールする箱でない子の中へは必ず下りるので、印のあるノードの親は、スクロールする箱でない限り、やはり印を持つ。上がる途中でもう印のある祖先に当たったら、その上も印を持っているので止めてよい。印の無いノードの下に印が残るのは、誰も範囲を読まなかったスクロールする箱とその中だけである。外の箱はその箱の枠の箱しか読まず、中から来る新しい印もその箱で止まるので、食い違わない
  - layout を通らずに範囲が変わる経路は無い。範囲の入力（矩形、style、子の並び、文字の葉の内容）は、どれも変わると layout の印を付け、layout の pass で commit される。スクロールの位置と変換は描画の段の平行移動で、範囲に入らない（下の「位置は描画とヒットテストでの平行移動」）。キャッシュから返した子が別の位置に置かれるときは、置いた親が commit されて印を持つので、親が求め直す。子の覚えた値は自分の padding の箱の角からの値なので、位置が変わっても使える
  - Blink（Chromium main eb1c4e67）も、深いはみ出しの再計算に専用の印を持つ。印は `Container()` の鎖を根まで、または印の付いた self-painting layer まで上がり（`third_party/blink/renderer/core/layout/layout_object_inl.h` 14〜50 行目）、変化を親に伝えるのを止めるのは、両軸を切る箱か layout containment の箱で、求め直すときに止める（`layout_box.cc` 3380〜3386 行目）。求め直すのは印のある箱だけで、直下の子の覚えた値から 1 段だけ求める（`layout_box.cc` 3409〜3437 行目、`scrollable_overflow_calculator.cc` 28〜70 行目）。XylemUI は、変化が止まる箱で印も止めるので、上がる量が少ない。結果は同じである。Blink の印は、範囲だけでなく見た目のはみ出しも扱うので、根まで上がる
  - layout 境界を Blink に合わせる形（大きさが固定で両軸を切る箱だけを境界にする。`layout_object.cc` 1551〜1560 行目）にすれば `DescendantLayout` をそのまま使えるが、採らない。はみ出しが Visible の固定の箱が境界でなくなり、その中の 1 か所の変更で外側の祖先まで layout し直す。スクロールする箱が無い木でも layout が重くなり、範囲のために layout 全体を払うことになる。Taffy の `mark_dirty` は、キャッシュがもう空のノードに当たるまで親の鎖を根まで上がり、境界を持たない（v0.13.0 の `src/tree/taffy_tree.rs` 877〜900 行目）。Flutter 3.47.8・Avalonia 12.1.4・GPUI v1.25.3 は、範囲を直下の子の大きさか bounds から求め（Flutter `widgets/single_child_scroll_view.dart` 444〜453 行目、Avalonia `ScrollContentPresenter.cs` 570〜583 行目、GPUI `crates/gpui/src/elements/div.rs` 1990〜2011 行目）、深いはみ出しを数えないので、この印を持たない
  - **確かめ方（§12.1 の層）:** 第 2 層（Core）で、無作為な変更（大きさ、overflow の切り替え、`Hidden`、`Position.Absolute`、子の足し引き、文字の葉のはみ出し）の後に、覚えた値を使った範囲が、覚えた値を使わずに全部たどった範囲と一致する（`LayoutRandomTests` の形）。印を立てる所と止める条件にミュータントを当てる
  - **費用:** 10,101 ノードの S6b の木を 1 つのスクロールする箱に入れ、1 か所を変えたとき、範囲を書く時間（V2 で 106〜117 µs）が、変わった道の長さで決まる量になる。すべてを layout し直すとき（窓の大きさの変更）は、範囲を書く時間が今と同じで（すべてをたどる）、layout の pass が main と同じ範囲に収まる。スクロールする箱の無い `layout` の場面（S6b・L1a）も、main と交互に測って同じ範囲に収まる
- **位置は描画とヒットテストでの平行移動:** スクロール位置が変わっても layout をやり直さない。子の `LayoutState.Rect` は変わらず（上の「スクロール座標系」）、描画の段が子を −offset 平行移動する。無効化は `ChangeKind.TransformProp`（Paint と HitTest の印、layout の印は付けない）。V1 までの `SetTransform` は `ChangeKind.Color` で無効化しており、`TransformProp` は印の対応表にあるだけだった。Flutter は `markNeedsPaint` だけで layout をやり直さず（`widgets/single_child_scroll_view.dart` 402〜405 行目）、`pushClipRect` の中で `paintChild(child, offset + _paintOffset)` で描き、ヒットも同じ移動で戻す（545〜560・592〜600 行目）。GPUI は prepaint で子を `with_element_offset(scroll_offset, …)` の中に置き（`div.rs` 2033 行目）、Taffy の結果には入れない。Avalonia は位置が変わるたびに `InvalidateArrange` し、子を負の位置に arrange し直す（`ScrollContentPresenter.cs` 491・800〜807 行目）
- **描く順と切る範囲:** `overflow` が `Visible` でない箱は、自分の影・背景と枠線・ヒット領域・描く関数・文字の後、子の前に、子を padding の箱（枠線の内側）で切る（`PushClip`）。角丸の箱は、枠線の内側の角丸（外の半径から枠線の幅を引いた値）で切る。CSS と同じである。スクロールする箱は、その中で子を −offset 平行移動する（平行移動だけなので状態を作らない、§5.0）。自分の箱とヒット領域は動かない。ヒットテストは、今のクリップと平行移動の中に書いたヒット領域をそのまま使う（§5.0「ヒット領域と `DrawingContext`」）。スクロールする箱は、ハンドラが無くても自分のヒット領域を書く。子の無い所の上でも、ホイールが箱に当たる
- **状態の置き場所:** `ScrollState` は、`UiTree` がノードから引く表に持つ。`UiNode` には置かない。スクロールする箱は木の中の少数で、ほかのノードに欄を持たせない。ノードを解放すると、表から外して状態を切り離す。`LayoutStyle` は `OverflowX`・`OverflowY`・`ScrollbarWidth` で 216 バイトから 224 バイトになり、`UiNode` は 568 バイトから 576 バイトになった。`ScrollbarWidth` を `Half` にしても、詰め物で 224 バイトのままだった
- **範囲に収める時:** 位置は `[0, max(0, 内容 − 見える大きさ)]` に収める。ホイールで変えたときと、layout の pass のたび（内容が縮んだとき）の両方で収める。Avalonia は `CoerceOffset` で、`Extent` か `Viewport` が変わるたびに収め直す（`Avalonia.Controls/ScrollViewer.cs` 699〜720・779〜786 行目）。Flutter は `applyContentDimensions` から `correctForNewDimensions` で直す（`widgets/scroll_position.dart` 642〜700 行目）。GPUI は次の prepaint で収める（`div.rs` 2474〜2489 行目）。範囲の無い状態（付けていないか、ノードの最初の layout の前）の `ScrollTo` は、0 以上にだけ収めて持ち越し、最初に書く範囲に収める。アプリは、根の関数の中で一覧の始めの位置を決められる。GPUI の `ScrollHandle` も、位置を次の prepaint まで持つ。Flutter の `ScrollController` は `initialScrollOffset` を持ち、位置を作るときに渡す（`widgets/scroll_controller.dart` 75〜94・310 行目）
- **layout が出す値を Signal に書く時:** `ScrollState.MaxOffset` と `Viewport` は、layout の pass の後、描画の段の前に、1 つの batch で書く。layout の中で書くと、Effect が layout の中で走って木を変える。等しい値は書かない。部品が自分の位置を知るためにフレームの外で layout を走らせた時（`LayoutEngine.RunLayoutPass(window)`）は、その窓の次のフレームが、自分で layout した時と同じように書いて描く。前はこのフレームが書かず、できたばかりの入力欄の見える幅が 0 のままで、キャレットを見せるスクロールが、打った字を欄の外へ出した（Issue #2569）。layout の済んだノードに状態を付けたときは、その場で書く。位置の変化は layout の pass を流さないので、ホイールが状態の無い箱に付けた状態は、そうしないと範囲が 0 のままで、次のホイールが位置を 0 に戻した（PR #348 のレビュー）。Avalonia の `ScrollChanged` は `LayoutUpdated` から出る（`ScrollViewer.cs` 190・881 行目）。Flutter の `ScrollMetricsNotification` も layout の後に出る
  - **ノードの大きさ（行 B5 の Grill の Q19 で決定、[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7646743950)）:** `LayoutSizeState.Size`（§13.1「ナビゲーションの組」の型）も、同じ batch で書く。値は付けたノードの border box の大きさ（論理画素）で、等しい値は書かない。形は `ScrollState` と同じ付ける状態で、状態はノードより先に作れ、別のノードへ付け替えると前のノードから外れる（`src/XylemUI.Core/Elements/ScrollState.cs` 10〜12・98〜102 行目、`UiTree.SetScrollState`）。layout の済んだノードに付けたときは、その場で書く。状態は `UiTree` がノードから引く別の表に持ち（`_scrollStates`、`UiTree.cs` 200 行目と同じ形）、付けたノードだけが費用を払う。WinUI の NavigationView は自分の `SizeChanged` で幅を読み（`controls/dev/NavigationView/NavigationView.cpp` 200・1550〜1554 行目、`3f2cbed9`）、Avalonia の `Bounds` は arrange の中で `SetAndRaise` で知らせる（`Avalonia.Base/Visual.cs` 40〜41・185 行目、12.1.4）
  - **隠したノードの大きさ（行 B5 の実装の 1 つ目の問い A で決定、[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7650786893)）:** `Hidden` の部分木で layout から外れたノードには書かず、最後の大きさを残す。`ScrollState` の範囲と同じく、layout の済んだノードにだけ書く。Avalonia 12.1.4 も、見える時だけ `Bounds` を書く（`src/Avalonia.Base/Layout/Layoutable.cs` 669〜671・751 行目の `ArrangeCore`）。0 × 0 を書く形では、隠したタブの中の NavigationView が、隠すたびに細い形に替わってペインが閉じる（§13.1 は幅 0 を細い形として扱う）
  - **使い所（Q19 で決定）:** この口は、layout の結果を見て木の形を変える時だけに使う（NavigationView のモードで、帯から Drawer へ変わる）。収まる数や折り返しのように layout の中で決められることには使わない。収まらない子を隠すのは §13.1「ナビゲーションの組」の「Overflow の仕組み」で、同じ layout のパスで決める。大きさを `Computed` で区分に変えれば、区分をまたぐまで下流は動かない
  - **書いた後の木の変化（Q20 で決定、同じコメント）:** この batch の Effect が木を変えて layout の要求が残ったら、同じフレームでもう一度 Materialization と layout をし、値をまた書く。回数の上限は最初の pass を含めて 10 で（Avalonia の `MaxPasses`、`Avalonia.Base/Layout/LayoutManager.cs` 23・150〜157 行目の `for (pass = 0; pass < MaxPasses; ...)`。数え方は実装の 1 つ目の問い B で決定、[同じ Issue の別のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7650786893)）、上限に達して残った要求は次のフレームに回す。WinUI は layout の繰り返し（`dxaml/xcp/core/layout/LayoutManager.cpp` 254・261 行目）の中で `RaiseSizeChangedEvents`（414 行目）を呼び、要求が残れば描く前に繰り返す（417〜419 行目）。Flutter の `LayoutBuilder` は layout の中で builder を走らせる（`widgets/layout_builder.dart` 445〜447 行目）。3 つとも、閾値をまたぐフレームで新しい形を描く。次のフレームに回す形（行 B5 の実装の 1 つ目の前の `ScrollState` の形。`WindowFrames.RunFrame` は範囲を `ClearFrameRequest` の後に書き、Effect の木の変化は次のフレームの要求になっていた）では、またぐフレームで古いモードが新しい幅のまま 1 フレーム出る。layout の中で子を作る形（Flutter）は、layout の中の Signal の読み書きを不変条件の違反にする規則（`ReactiveRuntime.VerifyNotInLayout`）と、この項の始めの規則に反する
  - **範囲も同じ繰り返しに入れる（行 B5 の設計の PR #1262 の問い 4 で決定）:** `ScrollState` の範囲と `VisibleRange` は同じ batch で書くので、それを読んだ Effect の木の変化も、同じフレームの繰り返しに入る。layout の無いフレーム（スクロールだけ）で書く `VisibleRange` も同じである。行 B5 の実装の 1 つ目で、`WindowFrames.RunFrame` は値を書く batch の前後で layout の要求の数（`UiWindow.LayoutRequestsMade`）を比べ、増えていれば Materialization と layout をもう一度する。例外の後に戻した要求は数えないので、投げ続ける葉はフレームごとに 1 回の pass のままである。上限は最初の pass を含めて 10 回で、上限の後に残った要求と、Effect が頼んだほかの仕事（ポップアップを開くなど）は、`ClearFrameRequest` の後の印として次のフレームを頼む。繰り返しで木を変えたフレームの後には、何もしないフレームが 1 つ来る（layout も描画もせずに終わる）。Effect の木の変化が出した layout の要求が次のフレームを頼み、その要求は同じフレームの 2 回目の pass が済ませるためである。2 回目からの pass の後にノードの見張り（`INodeWatcher.AfterLayout`）が書く描き直しも、同じ頼みに含まれ、別のフレームは頼まない。Effect が、例外の後に戻した要求のノードに印を付けた時は、その要求がもうあるので、印は要求を足さず、フレームも頼まない。そのため、2 回目からの pass の前には、次のフレームを必ず頼む（`UiWindow.NoteWork`。#1283 のレビュー）
  - 2 回目からの layout は、Effect が木を変えたフレームだけで走る。区分をまたがないフレームの費用（大きさを比べて書くこと）と、またぐフレームの時間と割り当ては、§13.1「ナビゲーションの組」の「測ること」の 1〜3 で測る。行 B8 の 11 巡目が、収まらない位置をシグナルに書く形（案 b）を 2 回目の layout を理由に退けたこととの違いは、`docs/design-decisions.md`「ナビゲーションの組の細部（行 B5）」に書く
- **公開の API:** `Elements.ScrollView(Element child, ScrollState? state = null)` は、縦にスクロールする箱（`OverflowY = Scroll`）を作る。一般の形は `.Overflow(Overflow x, Overflow y)` と `.ScrollState(ScrollState)` で、`ScrollView` はその近道である。`state` を渡さなければ、箱が自分で持つ。比べた 3 つは、どれもアプリが位置を読み書きできる（Flutter の `ScrollController` の `offset`・`jumpTo`、`widgets/scroll_controller.dart` 179・239 行目。GPUI の `ScrollHandle` の `offset`・`max_offset`・`set_offset`、`div.rs` 4264・4269・4400 行目。Avalonia の `Offset`・`Extent`・`Viewport`、`ScrollViewer.cs` 35・28・41 行目）。位置の Signal だけを受ける形（`.ScrollOffset(signal)`）は、ホイールが書く先と、最大値を読む口が無いので採らない

```csharp
public enum Overflow : byte { Visible, Clip, Hidden, Scroll }

public sealed class ScrollState
{
    public IReadOnlySignal<Vector2> Offset { get; }     // 今の位置（論理画素）。ホイールと ScrollTo が書く
    public IReadOnlySignal<Vector2> MaxOffset { get; }  // 内容 − 見える大きさ（0 以上）。layout の後に書く
    public IReadOnlySignal<Size> Viewport { get; }      // 見える大きさ（padding の箱）
    public void ScrollTo(Vector2 offset);               // 範囲に収めて書く
}
```

- **名前:** `Overflow` は、Taffy・GPUI と同じく、型（列挙）と `ElementExtensions` の拡張メソッドの両方の名前になる。`ElementExtensions` の中では、メソッドの名前が型の名前より先に見つかり、`Overflow.Scroll` が CS0119 になる（V2 の設計で、リポジトリの設定の scratch のプロジェクトでコンパイルして確かめた）。`ElementExtensions` の中だけ `XylemUI.Overflow.Scroll` と書く。アプリと、ほかのクラスでは起きない
- **ホイールの単位:** 論理画素で渡す。1 ノッチ（`WHEEL_DELTA` 120）は、縦が `SPI_GETWHEELSCROLLLINES` の行数 × 100/3 画素、横が `SPI_GETWHEELSCROLLCHARS` の文字数 × 100/3 画素で、既定の 3 なら 100 画素である。Flutter と同じ（Chromium の値、`flutter_window.cc` 469〜479 行目）。設定は `WM_SETTINGCHANGE` で読み直す（GPUI の `gpui_windows/src/system_settings.rs` 15〜95 行目）。Avalonia は設定を読まず、1 ノッチを 50 画素にする（`ScrollContentPresenter.cs` 777・785 行目）。GPUI は行で渡し、ウィンドウの行の高さを掛ける（`gpui/src/interactive.rs` 614〜619 行目）。画素で渡すと、利用者のハンドラは行の高さを知らなくて済む。`WHEEL_PAGESCROLL` は 3 つとも別に扱わないので、扱わない。120 より小さい量（タッチパッド）は、溜めずに分数で渡す（3 つとも同じ）。I1c からは、タッチパッドのパンを DirectManipulation で受ける。ホイールのメッセージで受けるのは、DirectManipulation を作れなかったウィンドウのタッチパッドと、ホイールしかないタッチパッドだけである（§7「タッチとペン」の I1c）。正の値は位置が増える向き（下と右）にする。Windows の縦のホイールは上に回すと正なので符号を反転し、横は右が正なのでそのまま使う
- **ホイールを配る相手:** 当たったノードから、Down などと同じ経路（capture と bubble）で配る。スクロールする箱は bubble で受け、範囲に収めた位置が実際に変わるときだけ受け取って `StopPropagation` する。端にいて位置が変わらなければ、外側の箱へ渡る（スクロールの連鎖）。Flutter は、位置が変わる Scrollable だけが `PointerSignalResolver` に名乗り出て、最初の（最も深い）ものが受ける（`widgets/scrollable.dart` 954〜966 行目、`gestures/pointer_signal_resolver.dart` 86〜93 行目）。Avalonia は `e.Handled = !IsScrollChainingEnabled || offsetChanged`（`ScrollContentPresenter.cs` 796 行目、連鎖は既定で有効）。GPUI は止めずに、ホバー中のスクロールする箱すべてに量を配る（`div.rs` 3339〜3384 行目）。ボタンを押してキャプチャしている間も、当たったノードから配る（Flutter と GPUI。Avalonia はキャプチャしたノードに配る、`Avalonia.Base/Input/MouseDevice.cs` 232〜246 行目）
  - **軸ごとに渡す（行 B4 の Grill の 2 巡目の 8 で決定、Issue #1095）:** 箱は、位置を動かした軸の量を「使った」とし、残った軸の量を持ったまま経路を外へ続ける。両方の軸を使った時だけ止める。端にいて動かなかった軸は、今と同じく外へ渡る。縦だけの内側の箱が縦に動いても、同じホイールの横の量は外側の横の箱へ届く（列で階層を見せる一覧の外の横の箱と各列の縦の箱、ページの縦の箱の中の表）。WinUI の ScrollPresenter は横と縦の連鎖を別々に持ち（`controls/dev/ScrollPresenter/ScrollPresenterPrimitives.idl` 261〜264・277〜278 行目）、GPUI は箱ごとに自分の軸の量を使う（`gpui/src/elements/div.rs` 3339〜3383 行目）。実装は行 B4 の実装の 2 つ目（PR #1393）で入れた。動かした軸は、その軸の量を全部使ったことにする（端で一部だけ動いた時も、残りは外へ渡さない。Avalonia と Flutter の連鎖も、動いた箱で止まる）。Shift を押したマウスの縦のホイールを横に動かした箱は、縦の量を使ったことにする。外側の bubble のハンドラには、使い残しの量を `WheelDelta` として渡す（行 B4 の 3 巡目の 20 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）。capture のハンドラは元の量を見る
  - **スナップ（行 B4 の Grill の 1 巡目の 18 で決定）:** スクロールが止まる時に、ページの境目へ揃える口を箱に足す。FlipView が使う。ホイールの 1 ノッチと、タッチパッドとタッチの動き（§7「タッチとペン」の慣性）の終わりに、止まる位置を境目に揃える。口は、止まる位置を間隔（既定は見える大きさ）の倍数に揃える箱の設定 `ScrollSnap` である（行 B4 の 3 巡目の 13 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）。実装は行 B4 の実装の 3 つ目である。細部は、その実装の問い 52〜58 で 2026-12-19 にオーナーがすべて推奨のとおりに決めた（[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7857471337)）。その記録に無かった細部（下の項の (a)〜(e)）は、2026-12-19 に PR #1420 の問いとして聞き、オーナーがすべて推奨のとおりに決めた（[PR #1420 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1420#issuecomment-7861889727)）。退けた案は `docs/design-decisions.md`「一覧とデータの組の細部（行 B4）」にある
    - **境目（問い 58）:** 箱がスクロールするすべての軸で揃える。間隔は、`interval` を渡せばその値（0 より大きい有限の数。そうでなければ `ArgumentOutOfRangeException`）、null なら軸ごとの見える大きさ（`ScrollState.Viewport`）である。止まれる点は 0 から始まる間隔の倍数と、範囲の端（`MaxOffset`）である。端が倍数でない時（最後のページが短い時）も、端で止まる。見える大きさが 0 の軸は揃えない。WinUI の ScrollPresenter と Flutter の `PageView` も、揃えた位置を範囲に収める
    - **ホイール（問い 52・53）:** 1 ノッチで、その向きの次の境目へ、アニメーションなしで跳ぶ。量の大きさは使わない。同じ向きのホイールは、その軸で前のホイールから 200 ms 以内なら動かさずに受け取り（外の箱へ渡さない）、時刻は動かなかった時も記録する。向きが変わったホイールはすぐ動く。WinUI の FlipView の形である（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/FlipView_Partial.h` 10 行目の 200 ms、`FlipView_Partial.cpp` 688〜713 行目）。ホイールのメッセージで来るタッチパッドのひと払いが、何ページも飛ばないためである。端にいて動けない軸は、今と同じく外の箱へ渡る（同 728〜731 行目も、動けなかった時は Handled にしない）。時刻は入力の時刻（`PointerInput.Timestamp`）で比べる。次の境目を探す時は、今の位置から物理の 1 画素（$1/s$ 論理画素、$s$ は窓の倍率。ばねが止まる距離と同じ）より先の境目を選ぶので、境目の少し手前で止まっていた箱も 1 ページ動く（PR #1420 の (c)。Avalonia は余裕を持たず（`ScrollContentPresenter.cs` 1029〜1056 行目）、WinUI は 0.00001 である（`controls/dev/ScrollPresenter/SnapPoint.h` 117 行目））
    - **横の FlipView への縦のホイール（行 B4 の実装の 10 の問い 66、PR #1493）:** 横だけにスクロールしてスナップする箱は、内部の口（`SnapPoints.WheelAcross`）で、横の量の無いホイールの縦の量を横の量として受けられる。Shift を押した縦のホイール（下の「Shift で横」）と同じ道で、境目、200 ms の間、端で外へ渡すことも横のホイールと同じである。FlipView だけが使う。WinUI の FlipView は、ホイールの向きだけを見て、自分の向きを見ずにページをめくる（`FlipView_Partial.cpp` 651〜750 行目）。公開の `ScrollSnap` は今までどおり軸の量だけを使う（Flutter の `Scrollable` と同じ）
    - **タッチとタッチパッドで離した時（問い 54・55）:** 1 回で動くのは多くても 1 ページである。§7「タッチとペン」の流す条件（速さが 50 論理画素毎秒を越え、動きが 18 論理画素を越える）を満たせば、速さの向きの次の境目へ、満たさなければ近い方の境目へ動く。Flutter の `PageScrollPhysics`（`widgets/page_view.dart` 590〜598 行目。速さが許容を越えたら半ページを足して丸める）の閾値を、流す条件に替えた形である。動きは、離した時の位置と速さから始まるばねで、Flutter の既定のばね（mass 0.5、stiffness 100、ratio 1.1。`widgets/scroll_physics.dart` 411〜415 行目。damping は ratio × 2√(mass × stiffness)、`physics/spring_simulation.dart` 40〜44 行目）を使う。ばねは、位置が境目から $1/s$ 論理画素の内で、速さが $1/(0.05 \cdot s)$ 論理画素毎秒より遅くなった時に止まり、位置を境目にする（$s$ は窓の倍率。Flutter の `toleranceFor`、`scroll_physics.dart` 439〜444 行目と、`physics/spring_simulation.dart` 259〜262・280 行目）。流す時の慣性（`ClampingFling`）は使わない。ばねの動きは流すのと同じく（PR #1420 の (b)。Flutter の形で、新しい動きがばねに替わり、押下は hold で受け止め（`widgets/scrollable.dart` 863〜866 行目）、cancel は `goBallistic(0.0)` である（`widgets/scroll_activity.dart` 445〜446 行目））、ホイール、キー、押下、フォーカスの見せる動きと、仮想化した一覧の番号への移動（`VirtualListState.ScrollToIndex`。行 B4 の実装の 10 で足した。Flutter の `jumpTo` が動いている動きを終える形で、`widgets/scroll_position_with_single_context.dart` 197〜206 行目）で止まる。FlipView のキーとボタン、時刻の選び手の矢印は番号で動かすので、ばねが位置を引き戻さない。押下はばねを捕まえて、そこからドラッグを続ける。押していたポインタをほかの窓に取られた時（`CaptureLost`）も、速さ 0 で近い方の境目へ動く
    - **ほかの動き（問い 56）:** キーの 1 行と 1 ページ（§7「キーボードでのスクロール」）は、その向きの次の境目へ跳ぶ。Home と End は 0 と端で、もとから境目である。スクロールバー（§13.1「スクロールの組」）は、つまみを離した時に近い方の境目へ跳ぶ。アプリの `ScrollTo`、`ScrollToIndex`、フォーカスの見せる動き（`BringIntoView`）は揃えない。アプリが番号で動かす FlipView は、もとから境目へ動く。WinUI の `ScrollTo` の既定は揃える（`controls/dev/ScrollPresenter/ScrollingScrollOptions.h` 22 行目）が、Flutter の `jumpTo` と Avalonia の `Offset` は揃えない。ここまでが問い 56 の決定である。次の文は PR #1420 の (a) で決めた: 支援技術の 1 項目と 1 ページのスクロール（§4.4.1「AX4 で足す形」）は同じ経路を通るので、同じく次の境目へ跳ぶ。スクロールバーの矢印と溝の 1 歩は、キーと同じく次の境目へ跳ぶ（矢印の 50 論理画素の歩みを近い方へ丸めると、ページが変わらない）。支援技術の SetScrollOffset と、ドラッグ中の端の自動スクロールは揃えない。WinUI の ScrollPresenter は支援技術の 1 歩を揃えず（`ScrollPresenter.cpp` 146〜154 行目の `SnapPointsMode::Ignore`）、Flutter は 0.8 ページ歩いてから近い境目へ丸める（`widgets/scrollbar.dart` 1883〜1887 行目）が、矢印の 50 論理画素が元のページへ戻るので、キーと同じ形にした
    - **見える大きさが変わった時（問い 57）:** 間隔が null の軸では、ページの番号（位置 ÷ 前の見える大きさを丸めた数）を保ち、位置を番号 × 新しい見える大きさに直す。Flutter の `_PagePosition.applyViewportDimension`（`page_view.dart` 468〜493 行目）の形である。直すのは layout の値を書く時（`PublishLayoutValues`）で、仮想化した一覧が錨から位置を書く前である。仮想化した軸では、その後で錨が位置を書く。間隔を渡した軸は、位置を変えない。見える大きさが 0 になった時は（PR #1420 の (d)）番号を覚えておき、0 から戻った時にその番号へ戻す（`page_view.dart` 478〜488 行目）
    - **置き場所:** 設定は箱のノードに付く（`UiTree` の表）。`ScrollState` を後から付け替えても残り、ノードが消える時に消える。もう一度呼ぶと間隔を置き換える
- **Shift で横:** マウスの、Shift を押した縦のホイールは、スクロールする箱の側で横のスクロールにする（Flutter の `scrollable.dart` 933〜951 行目はマウスだけ、Avalonia の `ScrollContentPresenter.cs` 764〜769 行目）。入力の層は来たままの量を渡す。GPUI はバックエンドで変える（`gpui_windows/src/events.rs` 555〜585 行目）
- **滑らかなスクロール:** しない。ホイールで位置をすぐ変える。3 つともアニメーションさせない（Avalonia の `ScrollContentPresenter.cs` 794 行目、Flutter の `widgets/scroll_position_with_single_context.dart` 210〜236 行目、GPUI の `div.rs` 3378〜3382 行目）
- **後の行に送るもの:** DirectManipulation で受けるタッチパッドのパンと慣性（Flutter の `flutter_window.cc` 805〜815 行目、GPUI の `gpui_windows/src/direct_manipulation.rs` 97〜106 行目）は行 I1 で入れた（形は §7「タッチとペン」の I1c、Issue #400・#404）。タッチのドラッグでのスクロールと慣性も同じ節の I1b で入れた。キーボードでのスクロールと、フォーカスしたノードを見える所まで動かすことは行 K1 で、§7「キーの入力とフォーカス」に書く。見えるスクロールバーは行 B10（§13.1「スクロールの組」）
- **ドラッグ中の自動スクロール（行 DD1）:** D&D の間、像（無ければポインタの点）がスクロールの箱の見える範囲の外へ出たら、箱を動かす。決まりは §7「ドラッグ＆ドロップ」の「端の自動スクロール」に書く。ホイールと違い、端に着いた箱から外側の箱へは渡さない
- **確かめ方:**
  - layout: 上の Taffy の 54 件のうち、マージンの相殺の 5 件を除く 49 件が通る。`scroll_width`・`scroll_height` を持つノードは、スクロールできる範囲が Chrome と一致する
  - WARP: 箱の外にあって切られていたボタンが、位置を変えた後に画素として出る（MoonBit 版の V2 と同じ到達点）。箱の外は切られる
  - Core: 位置を変えても layout が走らない（回数が増えない）。子の仮想座標は変わらない。スクロールした子をクリックすると当たり、切られた部分では当たらない。内容が縮むと位置が範囲の中に戻る。スクロールの連鎖。マウスの Shift で横になる
  - 本物のウィンドウ: `WM_MOUSEWHEEL` の 1 ノッチで、設定の行数 × 100/3 画素動く。`WM_MOUSEHWHEEL` で横に動く。動いた後のフレームが Present する
  - 割り当て 0: ホイールでスクロールするフレーム（配送を含む）
  - 計測: `frames` に、1,000 個の箱を ScrollView に入れて毎フレーム位置を変える場面を足し、描画の段と layout の pass（0 のはず）を、main の `--tree` と比べる
  - サンプルは作らない。追加とスクロールする一覧の TODO のサンプルは行 V3

### 3.4.2 Active/Cached/Releasedの3段階モデル

TextField・selection・focus・animation・IME・local state・GPUリソースを持つコンポーネントでは、画面外になった瞬間に破棄すると状態が失われる。マテリアライズされたアイテムを3段階で扱う。

```text
Active   （可視範囲内）          : 通常通りLayout/Paint/入力対象
Cached   （viewport ± CacheExtentの範囲、可視範囲外だが近傍） : materialize済みのまま維持（Dispose しない）。
                                  大きさを測るために layout するが、描かず、ヒットさせない。Scope・local state・IME状態等は保持される
Released （CacheExtentの外まで離れた場合）: §2.3のScope機構でDisposeする
```

`CacheExtent`（可視範囲の前後にどれだけ余裕を持たせてCachedを維持するか）は、既定で前後 250 論理画素とし、`VirtualOptions.CacheExtent` で変えられる（§3.4「P02e で入れる形」）。CacheExtent の外でも、フォーカス・ポインタのキャプチャ・D&D の元を含む行と、`.KeepAlive` の行は捨てずに持つ。この3段階化により、Reactライブラリ系の仮想化実装（および WPF の `VirtualizingStackPanel` のコンテナ再利用）より一歩進んだ「state preservation」をGUIフレームワークとして明示的に提供できる。

**v1 a11yとの契約**: a11y の木は、ノードの上の `AccessibilityInfo`（§4.4.1、§11.4）から作る別の木である（D3 の Grill、行 P02g）。仮想化リストでは、**a11yツリーに現れるノードは`Active`なアイテムに対応するmaterialize済みUiNodeだけ**とする。`Cached`と`Released`はノードとして載せず、仮想化した容器は項目の数と位置を報告する（Flutter の `scrollChildCount`、`packages/flutter/lib/src/semantics/semantics.dart` 5838 行目）。

**フォーカスとの契約:** フォーカスを持つ行は、viewport が離れても Released にせず、捨てずに持つ。持った行は layout も描画もヒットもさせず、ホイールで離れた位置を勝手に戻さない（Flutter・Avalonia と同じ。§3.4「P02e で入れる形」の「範囲の外へ出た行」）。フォーカスの移動がその行を見える所まで動かすことを求めたときだけ、その行の番号へスクロールする。持った行のうちフォーカスのある行は、フォーカスを持つので、並びの箱の `clips_children` の外でも a11y の木に残る。表の行の中で範囲の外に持つセルのうち、編集できる表の今のセルも、行の今のセル（`ActiveDescendant`）が指すので a11y の木に残る（§3.4「2 軸の仮想化の残り」）。AccessKit は IsOffscreen を出さない（§4.4.1「仮想化した並び」、Issue #637）。フォーカスが a11y の木に無いノードに残る状態は作らない（P02e の Grill、Issue #606）。

**仮想化境界のキーボード移動:** `FocusManager` は仮想化コンテナ境界を検知する。可視末尾（または先頭）のフォーカス可能ノードから次（前）へ進もうとしたとき、UI ツリー走査を打ち切り、コンテナへ「次の論理インデックスを materialize し scroll-into-view せよ」と要求する。

```csharp
internal interface IVirtualizedFocusHost
{
    // フォーカスのある行の次（Shift+Tab は前）から、まだ作っていない行を、走査が見つけた次の行の手前か、作った行が
    // CacheExtent 1 つ分の長さになるまで、その場で作る。next は走査がリストの中に見つけた次の行（無ければ none）。
    // 行を作ったら true を返し、走査をやり直す。
    bool MaterializeBeyond(NodeHandle row, NodeHandle next, bool backward);
}
```

これによりキーボードだけで仮想化リスト全件を走査できる。このフックは内部のもので、矢印キーで動く部品は、公開の `VirtualListState.ScrollToIndex` と `VisibleRange` を使う（§3.4「P02e で入れる形」）。行 B4 は、作った範囲の外の行へ矢印で動くために「インデックスの行をその場で作ってフォーカスする」公開の口を、PageUp・PageDown のために行の位置を引く口（今は内部の `IVirtualHost.PositionOf`）の公開を `VirtualListState` に足す（Grill の 10 巡目でオーナーが決定、Issue #917。形は §13.1「一覧とデータの組」の `FocusIndex`・`PositionOf`・`IndexAt` で、名前と形は行 B4 の 3 巡目の 19 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457329843)）。`Tab` がリストを抜けてよいかは `TabIndex` と FocusScope の通常規則に従う。ただし、走査が作った範囲の端に着き、その先にまだ項目がある間は、先に `MaterializeBeyond` で次の行を作って走査を続ける。走査がリストの中で、まだ作っていない項目を飛び越して次の行（範囲の外に持った行）へ進むときも同じである。作るのは `CacheExtent` 1 つ分の長さまでで、その中にフォーカスできるノードが無ければ、Tab はリストを抜ける（#614 の実装）。

**作った行の先の止まり所（行 DV4、決定（[PR #2210 のコメント 8115626183](https://github.com/YUKIKEDA/XylemUI/pull/2210#issuecomment-8115626183)））:** 上の形は、作った行から `CacheExtent` 1 つ分しか先を作らないので、止まり所の無い行がそれより長く続くと、その先の止まり所に届かない。`VirtualOptions.NextTabStop` を渡した一覧は、フォーカスのある行と、走査が見つけた次の止まり所の行の間に作っていない行がある時（何も見つからなかった時も）、この関数で次に止まり所のある行の番号を聞き、近い方へ移る。返った行が近ければ、その行を作って走査をやり直す。フォーカスのある行はスクロールで離れても作ったまま残るので、間を見ないと、間の止まり所を飛ばす。文書の表示が、遠いブロックのリンクに Tab で届くために使う（§13.1「文書の表示」の「作っていないブロックのリンク」）

---


### 3.5 右から左の配置（行 P03b、Issue #2467）

アラビア語やヘブライ語の画面で、部品の並び、キー、スクロールを右から左にする。文の中の文字の並べ方は行 P03a が済ませた（§4.2）。この節は配置だけを扱う。ほかの節の「行 P03b」は、この節を指す。

オーナーの答えは 4 つの記録にある: [記録 1](https://github.com/YUKIKEDA/XylemUI/issues/163#issuecomment-8302271692)、[記録 2](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302279879)、[記録 3](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302371906)、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302635358)。向きを layout が解くこと（描く時に部分木を左右に映さないこと）は、前に決めてある（Issue #931）。

比べた版は次のとおりである。Flutter 3.50.4（パスは `packages/flutter/lib/src/` から）、Avalonia 12.1.4（`src/` から）、WinUI（microsoft-ui-xaml のコミット `5864dd48`、リポジトリの根から）、Chromium（`4ead7a6b`）、ICU（`37111b82`）、Taffy 0.15.1。

```csharp
// どの要素にも付けられる。中の要素が受け継ぐ。null は、外側の向きに従う形へ戻す（記録 3）
public static Element Direction(this Element e, Direction? value);

// 要素の今の向き。変わると知らせる（記録 4）
public static IReadOnlySignal<Direction> DirectionOf(this Element e);

// 始まりと終わりで書く口（記録 3）。引数の順は、今ある Padding・Margin・Absolute・Pinned と同じ
public static Element PaddingDirectional(this Element e, float start, float top, float end, float bottom);
public static Element MarginDirectional(this Element e, float start, float top, float end, float bottom);
public static Element AbsoluteDirectional(this Element e, float? start = null, float? top = null, float? end = null, float? bottom = null);
public static Element PinnedDirectional(this Element e, float? start = null, float? top = null, float? end = null, float? bottom = null);

// ポップアップ（§7.3）に足す値（記録 3）
public enum PopupAnchor : byte { /* 今の 9 つ */ Start, End, TopStart, TopEnd, BottomStart, BottomEnd }
public static PopupPlacement End { get; }     // (TopEnd, BottomEnd)。サブメニュー

// アイコン（§5.0.4）。右から左で左右を裏返す印（記録 4）
public readonly record struct IconGlyph { public bool MatchDirection { get; init; } }
```

**どちらの向きになるか**

- **既定の向き（決定、記録 2）:** ロケールの言語と文字の種類から決める。ロケールに文字の種類が書いてあればそれを使い、無ければ、その言語でふつうに使う文字の種類（`LikelyScripts.Infer`）を使う。その文字が右から左に書く物なら、右から左にする。`uz-Arab` は右から左、`sd-Deva` は左から右になる。ICU の `uloc_isRightToLeft`（`icu4c/source/common/loclikely.cpp` 354〜387 行目）と同じ決め方である。`Localization.DirectionOf` をこの形に直す。文言の囲い方（§4.2）が読む `LocaleData.IsRightToLeft` も同じ関数なので、一緒に変わる
- **画面の一部の向き（決定、記録 2・記録 3）:** `.Direction(Direction.Rtl)` を付けた要素と、その中を右から左にする。Avalonia の `FlowDirection` も要素に付けて受け継ぐ（`Avalonia.Base/Visual.cs` 106〜109 行目の `inherits: true`）。Flutter は `Directionality` で囲む（`widgets/basic.dart` 177 行目）
- **言語と `.Direction` が重なる時（決定、記録 3）:** 近い方に従う。`.Direction(Direction.Rtl)` の中に `Localization.Provide` で日本語の部分を置くと、その中は左から右になる。Flutter の `Localizations` も、中に新しい `Directionality` を置く（`widgets/localizations.dart` 743 行目）
  - 導いた: 同じ要素に両方がある時は、`.Direction` が勝つ。`Localization.Provide` が返した要素に、後から直接書いた値だからである
- **言語だけを渡した時（決定、記録 4）:** アプリが `Localization.Locale.Provide` で言語だけを渡した所も、並びの向きが変わる。訳の表ごと渡す `Localization.Provide` と同じである。Flutter でも、言語を渡す `Localizations` は、いつも `Directionality` を一緒に置く（`widgets/localizations.dart` 743 行目）
  - 導いた: どちらの口も、作った要素を返す（`Context<T>.Provide`）。その要素に、言語から決めた向きを書く。言語のシグナルが変われば書き直す。内と外の `Provide` が同じ要素を返した時は、内の言語が勝つ
- **ポップアップの中（導いた: 中身は開いた部品の一部なので）:** アンカーの要素の向きに従う。アンカーの無い物（通知、対象の無い TeachingTip）は、窓の根の向きに従う
- **向きを読む口（決定、記録 4）:** 自分で絵を描く部品やキーを受ける部品は、要素の今の向きを知る必要がある。`DirectionOf` はシグナルを返す。言語を替えると、実行中に向きが変わるためである。Flutter の `Directionality.of` は読んだ部品を作り直し（`widgets/basic.dart` 202〜206 行目）、Avalonia の `Visual.FlowDirection` は変化を受け取れるプロパティである（`Avalonia.Base/Visual.cs` 106〜109・320〜324 行目）

**木の中の持ち方（導いた。§3.2「容器が渡す文字のスタイル」と同じ形）**

- 自分の向きを持つのは、`.Direction`、`Localization.Provide`、`Localization.Locale.Provide` で値を書いたノードだけである。木の側の表に持ち、ほかのノードは何も払わない
- 解いた向きは、ノードごとの `LayoutStyle` の 1 ビットに書く。`Position` の値は 2 つで、置き場所の 3 ビットのうち 2 ビットが空いているので、その 1 つを使う。`LayoutStyle` の大きさは変わらない。溝の側の印（`ScrollbarGutterAtStart`）は、行 P03b9 でやめ、このビットから読む（下の「途中の段」）
- 向きのビットは木だけが書く。`SetStyle` に渡された値は使わず、解いた値を入れ直す。部品が新しい `LayoutStyle` を書いても、向きは失われない
- 解く時は、木に付いた時と、上の向きが変わった時である。下りる時は、自分の向きを持つノードの手前で止まる。値が変わったノードだけに、並べ直しと描き直しの印を付ける
- 別の親へ移した部分木（行 RP1）は、新しい親の向きで解き直す

**並び（決定、Issue #931）**

- Flex は、横に並べる時は主軸を、縦に並べる時は交差軸を反転する。Flutter の `_flipMainAxis` と `_flipCrossAxis`（`rendering/flex.dart` 847〜871 行目）、Taffy の `src/compute/flexbox.rs` 753〜760 行目と同じである。折り返す並びの行の中も反転する
- Grid は 1 列目を右に置く。線の番号は右の端から数える。subgrid は、自分の向きで数える（CSS Grid 2 §9）
- Block の子と、位置を書いていない絶対配置の子は、右の端から置く
- `Start`・`End`・`FlexStart`・`FlexEnd` は、向きの始まりと終わりの端になる
- 揃えに `SelfStart` と `SelfEnd` を足す（Issue #88）。容器でなく、子自身の向きの端である。名前は CSS の `self-start`・`self-end` から導いた
- 文字の葉は、行 P03b9 から、ロケールでなくノードの向きを読んで寄せる（§4.12「書字の向き」）。向きを持つ文字の無い段落の並びも、この向きになる（§4.2「段落の向き」）

**余白と位置**

- **`left` と `right`（決定、記録 1）:** `Padding`・`Margin`・`Absolute`・`Pinned` の `left` と `right` は、いつも画面の左と右である。CSS、Flutter の `EdgeInsets`（`painting/edge_insets.dart` 390 行目）と `Positioned`（`widgets/basic.dart` 4913 行目）と同じである
- **始まりと終わり（決定、記録 1・記録 3）:** `PaddingDirectional` などで書く。Flutter の `EdgeInsetsDirectional`（`painting/edge_insets.dart` 742 行目）と `PositionedDirectional`（`widgets/basic.dart` 5161 行目）に当たる
- 導いた: `Padding` と `PaddingDirectional` を両方呼ぶと、後に呼んだ方が 4 辺を全部書く。`Absolute` と `Pinned` も、後に呼んだ方が勝つ（Issue #1574 と同じ）
- 導いた: layout が読む値は、書いた時に左と右へ直しておく。木は「始まりと終わりで書いた」という印だけを持ち、向きが変わった時に左右を入れ替える。フレームの経路には何も足さない
- 導いた: `Transform`、影、グラデーション、角丸、枠線の辺ごとの太さ、アプリが描く絵と画像は反転しない。文字と画像を映さない決定（Issue #931）と、`left` を入れ替えない決定（記録 1）に合わせた。Fluent の部品が片側だけに付ける角丸と枠線は、部品が向きを見て側を選ぶ

**横のスクロール（決定、記録 2）**

- 右から左の箱では、`ScrollState.Offset.X` は右の端が 0 で、左へ進むと増える。開いた時は右の端が見える。Flutter も、横のスクロールの軸を `Directionality` から決める（`widgets/basic.dart` 4573〜4583 行目）
- 導いた: 仮想化した並びの位置と、`VirtualSpans` の `Start`（§3.4「列をまたぐ項目」）も、右の端から数える。横にスクロールする格子と段も、右から左へ進む
- 導いた: 縦の棒は左、溝も左のままである（§13.1「右から左の棒の側」）。横の棒のつまみは、位置が 0 の時に右の端に来る
- 導いた: 向きを変えるのは位置の数え方だけである。左へのホイール、指の動き、左の矢印のボタンは、どちらの向きでも画面の左へ動く。Avalonia も、指の動きの横の量を右から左で反す（`Avalonia.Controls/Presenters/ScrollContentPresenter.cs` 1167〜1172 行目の `AdjustDeltaForFlowDirection`）
- 実行中に向きが変わった時は、始まりの端からの距離を保つ（導いた: 値をそのまま持つ）
- UIA の `HorizontalScrollPercent` をどちらの端から数えるかは、実装の 3 つ目で、WinUI の実装を読み、NVDA で確かめて決める

**キー**

- 導いた: 矢印は、画面でその向きに見えている物へ動く。右から左では、← が次の項目へ、→ が前の項目へ動く。メニューバー、タブ、NavigationView、カレンダー、一覧、表のセル、予定表のどれも同じである。Flutter のカレンダー（`material/calendar_date_picker.dart` 839〜850 行目）とメニュー（`material/menu_anchor.dart` 2386〜2453 行目）も入れ替える
- 木の → は開く、← は閉じるで、右から左では入れ替わる。サブメニューも、← で開き、→ で閉じる
- 導いた: 入れ替えは、キーマップの行で書く。部品は、横並びの文脈 `horizontal` と同じように、右から左の時に文脈 `rtl` を足す。既定のキーマップに `rtl` の行を足し、動作（`FocusNext` など）の意味は変えない。アプリがキーを割り当て直す時も、同じ文脈を使える
- **列の幅（決定、記録 3）:** Alt+← と Alt+→ は、つまみを画面のその向きへ動かす。右から左の表では、つまみが列の左の端にあるので、Alt+← で広がる。幅を変えるモードの ← と →、予定表のタイムラインの左の欄（行 SC13、§13.1「左の欄の幅を変える」）も同じである。左の欄は右へ移り、Alt+← で広がる
- **前のページへ戻る（決定、記録 3）:** Alt+← のままにする。Chromium（`chrome/browser/ui/accelerator_table.cc` 143 行目）と Avalonia（`Avalonia.Controls/Page/NavigationPage.cs` 2163 行目）も、向きを見ない。戻るボタンの矢印の絵は右向きになる
- `SplitView` の区切りの矢印と、ドックの Ctrl+Alt+矢印は、今も画面の向きで動く（§13.1「SplitView」の問い 15、Issue #1089）。この行でも変えない
- Tab の順、前と次のページのキー、Home と End は変えない。Home は始まり、End は終わりである

**部品**

- **表と予定表（決定、記録 1）:** 1 列目を右に置き、固定した列は右の端に残る。予定表の週と月は日が右から左へ並び、時刻の欄は右に来る。タイムラインは時間が右から左へ進み、左の欄は右へ移る。Flutter の `Table` も列を右から並べる（`rendering/table.dart` 1337〜1344 行目）
- **Slider・進み具合の棒・Switch（決定、記録 1）:** 最小とオフは右の端である。Slider は ← で増え、→ で減る。棒は右から伸びる。Flutter（`material/slider.dart` 748・1561 行目、`material/switch.dart` 1515 行目、`material/progress_indicator.dart` 244 行目）と WinUI（`dxaml/xcp/components/controls/KeyDownUp/inc/SliderKeyProcess.h` 26〜34 行目）も同じである。導いた: 評価（Rating）と色のスライダーも、同じ値の部品なので同じにする
- **ポップアップ（決定、記録 3）:** `PopupPlacement.Right` と `PopupAnchor` の `Left`・`Right` の付く値は、画面の左右のままである。`Start`・`End` の付く値は、アンカーの向きで左右を決める。`Below` は (BottomStart, BottomEnd) に直し、欄の始まりの辺にそろえる。サブメニューは `End` を使い、右から左では左に開く。収まらない時に反対側へ回す規則は変えない
  - **点に置くメニュー（決定、記録 4）:** `AtPoint`（コンテキストメニュー）も (TopStart, BottomEnd) に直し、右から左では点の左下へ開く。収まらない時は反対側へ回す。ポインタの位置に出すツールチップも同じ口なので、左に出る。上流は分かれる。WinUI（`dxaml/xcp/dxaml/lib/FlyoutBase_partial.cpp` 3691 行目）と Avalonia（`Avalonia.Controls/Primitives/PopupPositioning/IPopupPositioner.cs` 480〜560 行目）は左へ開き、Flutter の `MenuAnchor` は右のままである（`material/menu_anchor.dart` 3464〜3468 行目）
- **引き出しと通知:** `DrawerSide` の `Start`・`End`（Issue #1065 の問い 14、[コメント 7437500290](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290)）と、`ToastPlacement` の `Start`・`End` の付く値（[Issue #1302 の問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1302#issuecomment-7654148744)）は、右から左で左右を替える。導いた: 対象の無い TeachingTip も、`BottomEnd` と同じ側へ移る
- **ドック（決定、記録 3）:** `DockSide` の左右と、横に分けた区画の並びは変えない。利用者が置いた場所を、言語で動かさないためである。パネルの中身と、タブの並びは反対になる
- **タイトルバー（決定、記録 1）:** 自前のタイトルバーでは、最小化・最大化・閉じるのボタンを左上へ移す。閉じるが左の端である。Microsoft の[タイトルバーの頁](https://learn.microsoft.com/en-us/windows/apps/develop/title-bar)も、右から左の言語では左上に置くと書く（2027-01-02 に読んだ）。システムメニューは `TPM_RIGHTALIGN` と `TPM_LAYOUTRTL` を付けて出す。OS のタイトルバーの窓は、この決定に入っていない。実装の 8 つ目で上流を調べて聞く
- **アイコン（決定、記録 3）:** Fluent UI System Icons の配布元が「裏返す」と印を付けた物（`metadata.json` の `directionType` が `mirror`、約 100 種）は、右から左で左右を裏返す。印は版 1.1.344（コミット `a347af95`）から 1 度だけ読み、一覧をリポジトリに置く。生成器（`tools/FluentIconsTool`）がこの一覧から欄を書く
  - 印の無い物は、部品かアプリが付ける。ChevronRight と ArrowLeft には印が無いので、サブメニューの印、木の開閉の印、戻るボタンの矢印は、Fluent の部品が裏返す
  - 欄の名前は `IconGlyph.MatchDirection` にする（決定、記録 4）。Flutter の `IconData.matchTextDirection` に当たる
  - 裏返すのは絵だけで、置く場所と当たりの範囲は変わらない。Flutter の `Icon` も、中心の周りに横を −1 倍して描く（`widgets/icon.dart` 333〜340 行目）
- **自分で左右を替えている部品（導いた）:** `Cascader` と `AnnotatedScrollBar` は、ロケールを読んで自分で左右を入れ替えている。layout も反転すると 2 度入れ替わるので、ロケールが並びの向きを決めるようになる行 P03b9 で、自分の入れ替えを消す
- **名前に左右の入った値（決定、記録 4）:** `NavigationViewMode` の `Left`・`LeftCompact`・`LeftMinimal`、`CommandBarLabelPosition.Right`、縦の Slider の `TickPlacement.TopLeft`・`BottomRight` は、右から左では反対の側になる。これらは、アプリが選ぶ部品の形だからである。そうなることを XML の説明に書く。`DockSide` は利用者が置いた場所なので、画面の左右のままである。WinUI は部品の全体を映す（`dxaml/xcp/core/core/elements/uielement.cpp` 2235〜2262 行目）ので、同じ名前のまま反対の側に来る
- **色の面（決定、記録 4）:** 色を 2 つの軸で選ぶ面（`ColorArea`）も、横の軸を反対にする。導いた: 矢印は、つまみを画面の向きへ動かす。WinUI（`controls/dev/ColorPicker/ColorSpectrum.cpp` 188〜193 行目）と Avalonia（`Avalonia.Controls.ColorPicker/ColorSpectrum/ColorSpectrum.cs` 324〜329 行目）も、面が反転するのでキーを入れ替える

**実装の分け方**

ロードマップの行 P03b1〜P03b9 である。設計の PR は数に入れない。

| 行 | 入れる物 | 先に要る物 |
| --- | --- | --- |
| P03b1 | 途中の段の絵、木の中の持ち方、Flex・Block・絶対配置 | PR #2402（`TextCaret.cs`） |
| P03b2 | Grid と subgrid、`SelfStart`・`SelfEnd` | P03b1 |
| P03b3 | 横のスクロールの位置、仮想化した並びと格子、`VirtualSpans`、棒のつまみ | P03b1、PR #2379 |
| P03b4 | `PaddingDirectional` など 4 つの口、ポップアップの `Start`・`End`、向きを読む口 | P03b1、PR #2379、PR #2310 |
| P03b5 | アイコンの裏返し（`metadata.json` を読むのはここ） | P03b1 |
| P03b6 | Primitives の部品のキーと位置（表と予定表を除く） | P03b3、P03b4、PR #2358 |
| P03b7 | Table・DataGrid・予定表・タイムライン | P03b2、P03b3、P03b6、PR #2358、PR #2445 |
| P03b8 | 自前のタイトルバーとシステムメニュー | P03b6 |
| P03b9 | 2 つの PR。1 つ目: Fluent の側の入れ替えと見本の絵、`ChatBubble` のテスト。2 つ目: 既定の向きをロケールにつなぐこと、今の経路を消すこと、公開、Gallery の切り替え | ほかの全部 |

**途中の段: P03b9 まで、アラビア語の画面は今のまま変えない（導いた: 半分だけの機能を出さない、`.cursor/rules/scope.mdc`）**

今でも、ロケールが右から左だと、文字の葉の寄せ方、向きを持つ文字の無い段落の並び、縦の棒と溝の側、`AnnotatedScrollBar` と `Cascader` の側、アバターの頭文字の順が変わる。Flex や Grid の並びは変わらない。P03b9 の 2 つ目の PR までの決まりは、次のとおりである。

1. **ロケールは、向きのビットを立てない。** ビットを立てるのは、internal の `.Direction` だけで、使うのはテストだけである。アプリが見る画面では、どのノードも左から右のままになる。P03b2〜P03b8 が足す並び、スクロール、キー、ポップアップ、アイコン、タイトルバーの反転は、どれもこのビットを読むので、アラビア語の画面では働かない
2. **今ロケールに従っている物は、今の経路のまま残す。** `ScrollbarGutterAtStart` の印も、葉がロケールの向きを受け取る経路（`UiTree.WatchLocale`）も、`Cascader` などの自分の入れ替えも消さない。例外は、自分か祖先に `.Direction` が付いている時で、葉と棒はその値に従い、溝は印かビットのどちらかが立てば左に取る。テストで、反転した画面の全体を確かめるためである
3. **`DirectionOf(this Element)` は internal にしておく。** ビットだけを読むので、アラビア語の画面でも左から右を返す。公開すると、アプリが誤った値を読む。`PaddingDirectional` などの口は P03b4 で公開してよい。ビットの無い画面では始まりが左で、今の並びと合う
4. **切り替えは、P03b9 の 2 つ目の PR で 1 度に行う。** ロケールがビットを立てるようにし、同じ PR で 2 の経路と印を消す。`.Direction` と `DirectionOf` の公開、文字の種類も見る既定の向きも、この PR に入れる。言語と `.Direction` の近い方が勝つ決まりと、`Localization.Locale.Provide` が向きを変える決まりも、ここで働き始める

**途中の段の確かめ方:** P03b1 の最初のコミットで、反転の実装を入れる前に、アラビア語のロケールの画面を絵にする。載せる物は、文字の葉（始まり・中央・終わり）、数字だけの段落、入力欄、いつも見える棒と隠れる棒、`AnnotatedScrollBar`、`Cascader`、アバター、Flex・Grid・Table の並び、開いたメニューである。P03b1 から P03b9 の 1 つ目までの PR は、この絵が 1 画素も変わらないことを確かめる。P03b9 の 2 つ目で撮り直し、全部が反転したことを見る。

**確かめ方**

- 取り込み済みの Taffy の XML テストのうち、`direction` が `rtl` の物は 51 件（`block` 10、`flex` 17、`grid` 24）、`self-start`・`self-end` だけを使う物は 5 件で、合わせて 56 件ある。どれも今は外している（`tests/XylemUI.Core.Tests/TaffyFixtureScope.cs`）。P03b1 と P03b2 で、この理由で外すのをやめ、Chrome の期待値と比べる。ほかの理由（マージンの相殺など）でなお外す物は、理由を書く
- 右から左を使わない画面で、並べ直しと描画の時間と割り当てが、main のばらつきの中にあることを、P03b1〜P03b3 で測る
- 実行中に向きを替えると、初めからその向きで作った時と同じ配置になることを、Flex・Grid・始まりと終わりの余白・横のスクロール・仮想化した一覧で確かめる
- 部品ごとに、キー、位置、ドラッグを右から左で確かめる。`Fluent.ChatBubble` では、行の始めの 5 分の 1 の空きが右に、吹き出しが左に来ることを確かめる（§13.1「チャットの見本と吹き出し」）
- 今の動きを確かめているテスト（`TableTests.RightToLeft_KeepsTheHeaderAndItsGrips_LeftToRight`、`VirtualListTests` の `Spans_RightToLeft_CountTheStartsFromTheStripsLeft`）は、ロケールをアラビア語にして作るので、P03b9 の 2 つ目までそのまま通る。そこで、この節の形に書き直す
- Fluent の見本の絵を、ライト、ダーク、ハイコントラストで撮り、1 枚ずつ見る

### 3.6 縦書きの配置（行 P03c、Issue #2487）

日本語の縦書きの画面で、行を上から下へ組み、行を右から左（または左から右）へ送る。この節は配置を扱い、文字の組み方は §4.16 が扱う。ほかの節の「行 P03c」は、この 2 つの節を指す。

オーナーの答えは 3 つの記録にある: [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303187176)、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303293198)、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303404447)。比べる相手は CSS Writing Modes Level 4（CR 2019-07-30）である。WinUI、Flutter、Avalonia、GPUI には縦書きが無い。WinUI の `TextBlock` は読む向きを左から右と右から左にしか設定しない（microsoft-ui-xaml の `dxaml/xcp/core/text/TextBlock.cpp` 1454〜1490 行目）。SkParagraph の向きは `kRtl` と `kLtr` だけである（skia の `modules/skparagraph/include/DartTypes.h` 61〜64 行目）。Avalonia の `FlowDirection` も `LeftToRight` と `RightToLeft` だけである（`src/Avalonia.Base/Media/FlowDirection.cs`）。DirectWrite と Pango は文の中だけを縦に組む。

```csharp
// 書字の向き。§8.3 の 3 つの値で、名前は CSS の writing-mode から（2 巡目）
public enum WritingMode : byte { HorizontalTb, VerticalRl, VerticalLr }

// どの要素にも付けられる。中の要素が受け継ぐ。null は、外側の向きに従う形へ戻す（Direction と同じ、§3.5）
public static Element WritingMode(this Element e, WritingMode? value);

// 要素の今の書字の向き。変わると知らせる（DirectionOf と同じ、§3.5）
public static IReadOnlySignal<WritingMode> WritingModeOf(this Element e);

// 横書きでも縦書きでも同じ意味になる大きさと余白（2 巡目）。引数の順は、Padding の (left, top, right, bottom) を行の向きに読み替えた順
public static Element InlineSize(this Element e, float size);
public static Element BlockSize(this Element e, float size);
public static Element PaddingLogical(this Element e, float inlineStart, float blockStart, float inlineEnd, float blockEnd);
public static Element MarginLogical(this Element e, float inlineStart, float blockStart, float inlineEnd, float blockEnd);
```

アプリは、今ある関数と合わせて次のように書く。

```csharp
Column(
        Text("吾輩は猫である。名前はまだ無い。").FontSize(18),
        Text(static (ref NodeTextWriter t) =>
        {
            t.Write("令和");
            using (t.CombineUpright())
            {
                t.Write("7");
            }

            t.Write("年");
        }),
        Row(Button("前へ", Prev), Button("次へ", Next)).WritingMode(WritingMode.HorizontalTb))
    .WritingMode(WritingMode.VerticalRl)
    .Language(TextLanguage.FromTag("ja"))
    .PaddingLogical(16, 24, 16, 24)
```

**縦書きにできる部品（決定、1 巡目）**

- 並べる箱（Flex、Block、Grid）、文字の葉、入力欄（`TextBox` と、書式付きの文章を編集する部品）である
- ほかの部品（ボタン、メニュー、一覧、表、予定表など）は、縦書きの親の中でも横書きで組む。縦書きの親の中の横書きの部品は、CSS の直交する流れ（orthogonal flow）になる（下の「直交する流れ」）
- 導いた: 部品の中の向きは、部品が自分で `.WritingMode(WritingMode.HorizontalTb)` を書いて決める。アプリが縦書きの親を置いても、部品の見た目は変わらない

**並び（導いた: §8.3 の「Flex/Blockのmain/cross軸入れ替え」と CSS）**

- §8.3 は「Flex/Blockのmain/cross軸入れ替えロジックは水平レイアウト確立後に着手」と書く。入れ替える軸は、CSS と同じく行の向き（inline）とその直交の向き（block）である。CSS Flexbox の `row` は行の向きに並ぶ（CSS Flexbox 1 §5.1 の `row`: 「The flex container’s main axis has the same orientation as the inline axis of the current writing mode.」）
- `Row` は行の向きに並ぶ。縦書きのページでは上から下である。`Column` は送りの向きに並ぶ。`VerticalRl` では右から左、`VerticalLr` では左から右である
- Block の子は送りの向きに積む。`VerticalRl` では右の端から左へ積む
- Grid の列は行の向き、行は送りの向きになる。線の番号は、列が上から、行が `VerticalRl` では右から数える。直交する流れの subgrid は、トラックを測る順が入れ子のグリッドと逆になる（CSS Grid 2 §12.1 の注、§3.3「P02f2 で入れる形」）
- `Start`・`End` などの揃えは、その軸の始まりと終わりの端である。`Direction.Rtl` は行の向きを逆にする。縦書きで `Rtl` の行は下から上へ並ぶ（CSS Writing Modes 4 §2.1 の `direction`）

**大きさと余白（導いた: CSS Writing Modes 4 §7.2）**

- `Width`・`Height`・`MinWidth` などは、縦書きでも画面の横と縦のままである。CSS も「The height properties (height, min-height, and max-height) refer to the physical height」と書く
- `Padding(left, top, right, bottom)` と `Margin` の 4 辺も画面の辺のままである。`PaddingDirectional`（§3.5）の始まりと終わりも、縦書きの中でも画面の横の 2 辺を `Direction` で読んだ物のままで、行の向きには従わない。行の向きで書くのは `PaddingLogical` と `MarginLogical` だけである。縦書きで `PaddingLogical` の `inlineStart` は上、`blockStart` は `VerticalRl` では右である
- `InlineSize` と `BlockSize` は、行の向きと送りの向きの大きさである。縦書きでは `InlineSize` が高さ、`BlockSize` が幅になる。`Width` と `InlineSize` の両方を呼ぶと、後に呼んだ方が、その軸の値を書く（§3.5 の `Padding` と `PaddingDirectional` と同じ）
- `%` の余白は、CSS と同じく、包む箱の行の向きの大きさに対して解く（CSS Writing Modes 4 §7.2）

**直交する流れ（導いた: CSS Writing Modes 4 §7.3）**

- 縦書きの親の中の横書きの子（またはその逆）は、子の行の向きが親の送りの向きになる。子の行の向きの大きさが決まっていない時は、CSS §7.3.1 の代わりの大きさで組む。包む箱の内側の最大の大きさ（最小で下を切る）、一番近いスクロールする箱の内側の大きさ、窓の大きさのうち、一番小さい物である
- 大きさを何も書かない横書きのボタンは、この大きさの中で自分の内容の幅になる。並べ直しと測るだけの実行（§3.2）は、この大きさを空きとして渡す

**スクロール（決定、2 巡目）**

- 縦書きの長いページは横にスクロールする。`VerticalRl` の横の位置は、右から左の配置と同じく右の端が 0 である（§3.5「横のスクロール」）
- 横にだけスクロールする箱の上で、Shift の無い縦のホイールを回すと、文の先へ進む。下へ回すと、`VerticalRl` では左へ、`VerticalLr` では右へ動く。FlipView の縦のホイール（§3.4.1「横の FlipView への縦のホイール」）と同じ内部の口で受ける。Shift を押した縦のホイールは今のまま横に動く
- Gecko も、縦書きの中の縦のホイールを、`vertical-rl` では下へ回すと左へ動かす（Mozilla の bug 1358017「autodir」）。Chromium と WebKit は、横にだけスクロールする箱に縦のホイールを渡さない（二次の情報で、ソースは読めていない）
- キーのスクロール（§7「キーボードでのスクロール」）は、画面の向きのままである。←は左へ、→は右へ動く。PageUp と PageDown、Home と End は、縦が無く横が `Scroll` の時は横に働く（今の決まり）。導いた: `VerticalRl` では、Home は右の端（文の始まり）、End は左の端へ動く

**木の中の持ち方（導いた: §3.5 と同じ形）**

- 自分の書字の向きを持つのは、`.WritingMode` で値を書いたノードだけである。木の側の表に持つ
- 解いた向きは、右から左の向きのビット（§3.5）と同じく、ノードごとの `LayoutStyle` に書く。値は 3 つなので 2 ビット要る。作り手の選択: `LayoutStyle` の大きさを変えずに空きのビットに収められるかは、P03c4 で `Unsafe.SizeOf` を読んで確かめる。収まらない時は、大きくなる分を測って PR に書く
- 向きが変わったノードだけに、並べ直しと描き直しの印を付ける。測った大きさのキャッシュ（§3.2）の鍵に、向きのビットを入れる

**実装の分け方**

ロードマップの行 P03c1〜P03c7 である。設計の PR は数に入れない。

| 行 | 入れる物 | 先に要る物 |
| --- | --- | --- |
| P03c1 | UAX #50 の表、縦の整形（TTB、`vert`、縦の寸法と無い時の代わり、寝かせる run） | — |
| P03c2 | 文字の葉の縦の行: 折り返し、並べ方、寝かせた字形の描画、測る大きさの入れ替え、`vhal` の約物の空き、「、」「。」の右上への移し | P03c1 |
| P03c3 | `TextOrientation`（`Mixed`・`Upright`・`Sideways`）と縦中横（範囲と自動） | P03c2 |
| P03c4 | 配置: `WritingMode` の持ち方、Flex と Block の軸、直交する流れ、`InlineSize` などの 4 つの口、スクロールとホイール | P03c2、P03b3 |
| P03c5 | Grid と subgrid の縦書き | P03c4、行 P02f2 |
| P03c6 | 編集: キャレット、選択、当たり判定、キー、IME（TSF）、UIA、下線の側 | P03c3、P03c4 |
| P03c7 | 公開と Gallery の縦書きのページ、NVDA と Narrator の確かめ | ほかの全部 |

**途中の段: P03c7 まで、アプリには縦書きが見えない（導いた: `.cursor/rules/design-docs.mdc` の分けた設計の規則、`.cursor/rules/scope.mdc`）**

- 今は縦書きの部分的な対応が無い。どの段でも、今ある画面は変わらない。残す経路も、消す経路も無い
- `WritingMode`、`.WritingMode`、`WritingModeOf`、`TextOrientation`、`CombineDigits`、`CombineUpright`、`InlineSize`、`BlockSize`、`PaddingLogical`、`MarginLogical` は、P03c7 まで internal にする。使うのはテストだけである。P03c7 で一度に公開する
- 導いた: `InlineSize` などの 4 つの口は、横書きだけでも意味を持つが、縦書きと同じ PR で公開する。横書きだけの段で公開すると、縦書きの入った時に `PaddingDirectional` との違いを後から説明することになる

**確かめ方**

- 縦書きを使わない画面で、並べ直しと描画の時間と割り当てが、main のばらつきの中にあることを、P03c2 と P03c4 で N100 で測る
- 同じ木を横書きと縦書きで組み、縦書きの配置が、横書きの配置を 90 度回して行の送りを入れ替えた物になることを、Flex・Block・Grid と直交する流れで確かめる
- 実行中に向きを替えると、初めからその向きで作った時と同じ配置になることを確かめる
- 縦書きのページの絵を、ライト、ダーク、ハイコントラストで撮り、1 枚ずつ見る
