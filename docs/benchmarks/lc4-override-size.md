# 行 LC4: 上書きの鍵とロケールのクラスの公開が実行ファイルに足す大きさ

行 LC4 の実装の 3 つ目（設計書 §4.11「部品の文言」の「差し替え」と「実装の 3 つ目が置いた形」、Issue #1058）の確認である。設計書の「公開」は、ロケールのクラスの `internal` と `sealed` をやめた後の NativeAOT の実行ファイルの大きさを、実装の 2 つ目（[`lc4-translations-size.md`](./lc4-translations-size.md)）と同じ方法で測り直すことを求める。同じ PR が、どの辞書にも上書きの鍵 `Override` と、それを読む `Use()` を足したので、その増分もここで分ける。

## 場面と方法

場面（`benchmarks/PrimitiveTranslationsSize` の 4 つの形）、`measure.ps1`、節の読み方（`dumpbin /headers`）、ILC のマップとリンカーのマップ（`link /MAP`）の読み方は、[`lc4-translations-size.md`](./lc4-translations-size.md) と同じである。比べる元は実装の 2 つ目の PR の先頭 `57baa9f` で、その `en`・`ja`・`all` も、リンカーのマップを足して同じ日に発行し直した（大きさは実装の 2 つ目の記録と同じだった）。

## 条件

2026-12-06、Windows 11（ビルド 26300）、Intel Core i5-13400F、.NET SDK 10.0.404、MSVC 14.52。コードは `65c293b`。

- `measure.ps1` を 2 回（`a` と `b`）流した。4 つの形とも、2 回の大きさと ILC のマップは同じだった。
- リンカーのマップを足した発行も、大きさと ILC のマップは `a` と同じだった。

## 結果

| 形 | 実装の 2 つ目（バイト） | 実装の 3 つ目（バイト） | 差 | 警告 | 出力 |
| --- | ---: | ---: | ---: | ---: | --- |
| `none` | 1,534,464 | 1,539,584 | +5,120 | 0 | `Ctrl+Shift+Left Num 1` |
| `en` | 1,534,464 | 1,539,584 | +5,120 | 0 | `Ctrl+Shift+Left Num 1` |
| `ja` | 1,540,608 | 1,545,216 | +4,608 | 0 | `Ctrl+Shift+左 テンキー 1` |
| `all` | 1,750,528 | 1,755,136 | +4,608 | 0 | `Ctrl+Shift+左 テンキー 1` |

マップにあるロケールのクラスと、実行ファイルにある訳は、実装の 2 つ目と同じである（`en` は `En` だけ、`ja` は `En` と `Ja`、`all` は 107 個）。

- **公開と `sealed` をやめたこと:** 増分は 0 バイトである。3 つの形の ILC のマップの差は、ノードの名前と長さまで同じで、ロケールのクラス（`PrimitiveStringsJa` と、`all` の 106 個）のノードは 1 つも変わらない。
- **上書きの鍵:** どの形も ILC のマップのノードが 4,896 バイト増える。ロケールを宣言しても増分は変わらない。上書きの仕組みは基底 `PrimitiveStrings` にだけあるからである。

### 節ごとの差

仮想の大きさ / ファイルの中の大きさ、バイト。

| 節 | `en`（`none` も同じ） | `ja` | `all` |
| --- | --- | --- | --- |
| `.text` | +704 / +512 | +688 / +1,024 | +688 / +1,024 |
| `.rdata` | +3,840 / +4,096 | +3,840 / +3,584 | +3,856 / +3,584 |
| `.data` | +464 / 0 | +400 / 0 | +464 / 0 |
| `.pdata` | +60 / 0 | +60 / 0 | +60 / 0 |
| `.reloc` | +348 / +512 | +356 / 0 | +360 / 0 |

ファイルの中の大きさは、仮想の大きさを 512 バイトに切り上げた値なので、差は節ごとの切り上げの差の和になる（`en` は 512 + 4,096 + 512 = 5,120、`ja` と `all` は 1,024 + 3,584 = 4,608）。`ja` と `all` が `en` より 512 バイト少ないのは、切り上げの前の端数が形ごとに違うためで、仮想の大きさの差は 5,344〜5,428 バイトである。

`en` の仮想の大きさの差 5,416 バイトの内訳は次のとおり。

- ILC のマップのノード: 4,896（下の表）。
- `.pdata`: 60。12 バイトの関数の表の 5 個で、新しいメソッド 7 個（`overriddenOf`、`overrideOf` のコンストラクター、4 つのラムダ、`Context<__Canon>` の `IContextStore.Release`）から、なくなったラムダ 2 個を引いた数である。
- `.reloc`: 348。新しいポインターの再配置の項目とページの頭。
- ノードの間の詰め物: 112（リンカーのマップの組の差 5,068 から、ノードと `.pdata` を引いた残り）。

### ILC のマップの差（`en`、`ja` と `all` も同じ）

| 組 | バイト | 中身 |
| --- | ---: | --- |
| `ConditionalWeakTable<LocaleData, madeObject>` と `madeObject` | 1,356 | 関数ごと・表ごとのオブジェクトと、`null` を覚える印。表の型、その `Container`・`Entry` の配列・列挙子・`KeyValuePair`・作る関数の型、`madeObject` の型 |
| 関数の型 `Func<LocaleData, PrimitiveStrings?>` | 1,240 | 型と、`Context<T>` が値を持つ配列 `T[]`（`Array.Empty`・`Array.Resize`・`Buffer.Memmove` の辞書、配列の列挙子とインターフェース）、`Context<Func<…>>` の型 |
| `ConditionalWeakTable<Func<…>, overrideOf>` | 884 | 関数を鍵にした表（上と同じ形の型の組） |
| `PrimitiveStrings` のコード | 810 | `overriddenOf` 290 + GC の情報 27、`Use()` の伸び 246 + 26、`overrideOf` のコンストラクター 87 + 10 と型 88、静的コンストラクターの伸び 73 + 8、ラムダとその委譲 +75（2 つを消し、4 つを足した）、表の値を作る関数の型が 1 つ減った分 −120 |
| `Scope.ReleaseContexts` と `IContextStore` | −155 | `ReleaseContexts` のコード −250 と GC の情報 −104、`Context<__Canon>` の `IContextStore.Release` +87 + 26 と表 +10、`IContextStore` の型 +32 + 8、ほかの 3 つの `Context<T>`（表、ロケール、24 時間表示）の型が 12 ずつ。前は `Release` の本体が `ReleaseContexts` の中にあり、今は別のメソッドをインターフェースを通して呼ぶ |
| 実行時の表 | 761 | メタデータ 214、総称の型の表 135、外の参照の表 132、凍ったオブジェクト 104、スタックトレースの対応 59、型とメタデータの対応 30、配列の表 15、`__GCStaticEEType` 40 と静的の場所 16、インターフェースの呼び出しの場所 16 |
| 計 | 4,896 | |

## 2 段目の表を値に持つ形（直す前）

最初の実装は、関数を鍵にした 2 つの `ConditionalWeakTable` の値を、もう 1 つの `ConditionalWeakTable`（表を鍵にしたシグナルとオブジェクト）にしていた。この形では、どの形も 44,544 バイト増えた（`en` 1,579,008）。ILC の依存のグラフ（`IlcGenerateDgmlFile`）でたどると、次の順に残っていた。

1. `ConditionalWeakTable<TKey, TValue>` の `TValue` には `[DynamicallyAccessedMembers(PublicParameterlessConstructor)]` が付いていて、`TValue` の型の公開の引数の無いコンストラクターを、リフレクションのために残す。
2. `TValue` が `ConditionalWeakTable<…>` だと、共有の形 `ConditionalWeakTable<__Canon, __Canon>` のコンストラクターがリフレクションから呼べるものになる。実行時に型を作るための雛形（`Container` と `Entry` の配列）も残る。
3. 雛形の配列が `IList<T>` を使うので、アプリのすべての配列の型（89 個）が、総称のインターフェース（`IList<T>`・`IReadOnlyList<T>`・`IReadOnlyCollection<T>`・`ICollection<T>`・`IEnumerable<T>`）を持つ形で残った。これが約 3 万 2 千バイトである。

そこで、表の値を辞書の中のクラス（`overrideOf`、`madeObject`、`j` の辞書の `bySettingOf`）にし、コンストラクターを `internal` にした。公開のコンストラクターが無いので、`TValue` の注釈は何も残さない。上の表が、その後の形である。

`j` の書式を持つ辞書は、行 LC3 の実装の 3 つ目から、表のシグナルを鍵にした表の値を、24 時間表示のシグナルを鍵にした `ConditionalWeakTable` にしていた（上の 2 と同じ形）。同じ理由で `bySettingOf` に包んだ。この場面の `PrimitiveStrings` は `j` を持たないので、その分の大きさは上の数に入っていない。
