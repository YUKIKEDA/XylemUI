# 行 TH2: record の `ToString` を手で書いた時の大きさ

行 TH2（Issue #998、PR #1001）の記録である。テーマと OS の見た目の値の型 15 個に、型の名前を返す `ToString` を手で書いた時の、NativeAOT の実行ファイルと ILC の map の差を測った（設計書 §13.2「値の型の文字列」）。

## 条件

- アプリ: `samples/ThemeFollow`（行 TH1 の 6 つ目の PR、#993）。Fluent のテーマで `Fluent.Button` を置き、OS の見た目を読む。
- 比べる側: main の `a639245`（ソースは `315c5f5` と同じ）に ThemeFollow を足したもの。この PR の側: `refactor/998-th2-record-tostring` に同じ ThemeFollow を足したもの。ThemeFollow はこの PR の枝には無いので、測る時だけ写した（#993 のマージの後は main にある）。
- 2026-11-29、Windows 11（ビルド 26300）、.NET SDK 10.0.404、ILCompiler 10.0.15、win-x64、Release。`dotnet publish samples/ThemeFollow -c Release -r win-x64 -p:IlcGenerateMapFile=true`。
- `vendor/out` は main の `vendor/versions.lock` で作り直したもの（AccessKit 0.23.2）。ILC の map は管理されたコードだけを数える。
- map は `.dev/mapgroups.py`（ノードの名前を正規表現で分け、どれにも当たらない残りを種類ごとに出す）で比べた。

## 結果

| 値 | main | この PR | 差 |
| --- | --- | --- | --- |
| `ThemeFollow.exe` | 5,645,312 B | 5,583,872 B | −61,440 B |
| ILC の map | | | −59,690 B |

map の差の内訳:

| 分け方（ノードの名前） | 差 |
| --- | --- |
| 凍った欄の名前（`ArrayOfFrozenObjects`） | −31,920 B |
| `PrintMembers` | −25,163 B |
| `ToString` | −2,420 B |
| スタックトレースの対応表 | −187 B |
| 残り | 0 B |

実行ファイルの差は 4,096 B の 15 ページで、ページの境界への丸めを含む。

Grill で比べた形（Issue #998）は、次の値だった。

| 形 | 比べる側 | 実行ファイル | ILC の map |
| --- | --- | --- | --- |
| A を 8 つの型だけに当てた試し | `315c5f5` に ThemeFollow | −58,368 B | −57,374 B |
| B: ふつうの `readonly struct` と手で書いた等しさ | `af9011a` に ThemeFollow | −50,688 B | −49,212 B |

## 残っているもの

当てた後の map にも、ほかの record のコンパイラが作る `PrintMembers` と `ToString` が残る。

- 公開の record: 14,236 B。`AccessibilityInfo`、`SpanStyle`、`ClipCommand`、`GlyphKey` ほか 31 の型。
- internal の record: 27,236 B。`LayoutStyle` の 2,386 B ほか。

どちらもメソッドのコードだけの数で、凍った欄の名前は別である。行 TH3 が、これらと上の 15 の型を feature switch の形（JIT では値、NativeAOT の発行では型の名前）にすると決めた（Issue #1004、`docs/benchmarks/th3-record-switch.md`）。数は `.dev/record-members.py`（map の `PrintMembers` と `ToString` を型ごとに足し、ソースの宣言から公開かどうかを見る）で出した。
