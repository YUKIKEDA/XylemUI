# B12 の 3 本目: 区切られた欄のキーのフレームと大きさ

行 B12 の実装の 3 つ目（Issue #1002、設計 §13.1「日付と時刻の組」の「測ること」）。この PR に当たるのは、「NativeAOT の実行ファイルの大きさの増分」である。この PR は `DateTimeField` を初めて出す。もう 1 つ、欄のキーのフレームの時間と割り当ても測った（`open-ends.mdc`。キーで動くのは、この PR が足した段である）。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene datetimefield -Runs 3 -Out <file.jsonl>
python -I benchmarks/XylemUI.E2E/mapgroups.py <before.map.xml> <after.map.xml> "scene=DateTimeFieldCost|E2E_Program" "field=DateTimeField|SegmentedField|DateTimeSegment|SegmentKind|SegmentsRead|FormatKey|SegmentRange" "keys=PrimitiveKeyBindings" "strings=PrimitiveStrings" "formatter=DateFormatter|DatePattern|ParseText" "frameworkgen=S_P_CoreLib" "coretables=PrivateImplementationDetails"
```

- 走らせた環境:
  - 機械は 13th Gen Intel Core i5-13400F である。
  - 発行は NativeAOT の Release である。比べる前（base）は origin/main の `c2d7e1bd`、後は、このブランチの `bffb4c6c` に E2E の場面の直し（Enter の前に打つ数字を 3 と 5 で交互にする）を足した作業木である（その直しは `1886ec82` に入れた）。大きさは `1886ec82` で発行し直し、同じバイト数だった。
  - `gate-exclusive.sh` の下で 3 回走らせた。各回の前の負荷は 2 %、14 %、23 % である。
- 場面はウィンドウを開かない。`scene-runs.ps1` は、論理プロセッサ 2 に固定し、優先度を高にして走らせる。

## 場面 `datetimefield`

`benchmarks/XylemUI.E2E/DateTimeFieldCost.cs`。

- 窓は 800 × 600 で、GPU を使わず、文字は DirectWrite で描く。
- 左上に、2026-06-15 13:05 の `DateTimeField` を 1 つ置き、その下に 200 項目の Todo のサンプルを置く。ロケールは `en`（`M/d/y, h:mm a`）である。欄のノードは 19 個（行、6 つの区切りとその文字、間の 5 つの文字、行の箱）である。
- 月の区切りにフォーカスを置き、1 巡で次の順にキーを送る。測るのは 6 つで、ほかは測らない。
  1. 上キー（測る）
  2. 下キー（測る）
  3. 右キー（測る）
  4. 左キー（測る）
  5. 数字（測る）。3 と 5 を交互に打つ。どちらも月を埋めて日へ移る。
  6. 左キー（測らない）
  7. 上キー（測らない）
  8. Enter（測る）。値は 4 月と 6 月に交互に書かれる。
- 時間は 3 つの段に分けて測る。日付のピッカーの場面と同じ分け方である。
  - キー: 部品のハンドラ
  - レイアウトのパス
  - フレームの残り: 表示リストとグリフ
- 各段で割り当てたバイトも測る。
- 101 回の中央値を取る。その前に 10 回、測らずに走らせる。

| フレーム | 計の中央値（µs、3 回） | キー（µs） | レイアウト（µs） | 残り（µs） | 計の最大（µs、3 回） | 割り当て（3 段とも） |
| --- | --- | --- | --- | --- | --- | --- |
| 上キー | 19.0 / 16.7 / 16.8 | 1.1 / 1.0 / 1.0 | 4.0 / 3.7 / 3.7 | 13.9 / 12.0 / 12.2 | 19.8 / 20.2 / 20.6 | 0 B |
| 下キー | 19.0 / 16.8 / 16.9 | 1.2 / 1.1 / 1.1 | 3.9 / 3.6 / 3.6 | 13.9 / 12.0 / 12.2 | 23.6 / 29.0 / 17.5 | 0 B |
| 数字 | 18.5 / 16.4 / 16.5 | 0.6 / 0.6 / 0.6 | 4.0 / 3.7 / 3.6 | 13.9 / 12.1 / 12.3 | 28.3 / 17.2 / 21.0 | 0 B |
| 右キー | 2.1 / 1.9 / 1.9 | 1.4 / 1.3 / 1.2 | 0 | 0.7 / 0.7 / 0.7 | 5.9 / 2.1 / 2.1 | 0 B |
| 左キー | 1.9 / 1.7 / 1.7 | 1.2 / 1.1 / 1.1 | 0 | 0.6 / 0.6 / 0.6 | 2.1 / 1.9 / 1.9 | 0 B |
| Enter（値を書く） | 1.9 / 1.8 / 1.7 | 1.2 / 1.2 / 1.1 | 0 | 0.6 / 0.6 / 0.6 | 5.2 / 2.1 / 2.1 | 0 B |

- **上キー・下キー・数字（約 17〜19 µs）:** 区切りの文字が 1 つ変わる。
  - レイアウトの段（3.6〜4.0 µs）は、変わった文字の葉を測り直す時間である。右キー・左キー・Enter では文字が変わらず、レイアウトは 0 µs になる。この比べで、レイアウトの時間は文字の変化によると分かる。
  - 残りの段（12〜14 µs）も、文字が変わらない右キー・左キー・Enter では 0.6〜0.7 µs である。つまり、差の 11〜13 µs は変わった文字の表示リストとグリフである。
  - 走りによって、計が速い回と遅い回に分かれる。この表の 3 回では、速い回が 16.4〜16.9 µs、遅い回が 18.5〜19.0 µs である。差はレイアウトと残りの段に出て、キーの段には出ない。この前に測った同じ発行の 3 回でも、上キーは 18.2 / 18.1 / 16.7 µs だった。この 2 つと下の「残ること」の 16 回を合わせると、遅い回は 18.0〜19.0 µs になる。何が走りを分けるかは、下の「残ること」に調べたことと行 Q26 を書いた。
- **右キー・左キー（約 2 µs）:** フォーカスが隣の区切りへ移るだけで、欄は見た目を持たないので描き直すものが無い。
- **Enter（約 2 µs）:** 欄を読み、値のシグナルに書く。値の変化で区切りを書き直すが、区切りにはもう同じ数が出ているので、文字は変わらない。
- **割り当て:** どのフレームも 0 B である。
  - a11y の値・範囲・文字は Core の内部の `IAccessibilityRange` が持ち、a11y の木が節を書く時に読む（Slider のつまみと同じ）。キーは、区切りのノードに印を付けるだけである。
  - この場面は支援技術が窓を読まないので、a11y の木は作られない。読んでいる間は、節を書く時に値の文字を作る。
  - 直す前は、上キーと数字が 312 B を割り当てていた。内訳は、月と日の区切りの `AccessibilityInfo`（128 B が 2 つ）と、値の文字 "4"（24 B）と "15"（32 B）である。大きさは、同じ型を JIT で作って `GC.GetAllocatedBytesForCurrentThread` で測った。月を変えると、日の範囲（月の日数）が変わるので、日の区切りも書き直していた。
  - 直す前の Enter は、40 B（`DateTime?[1]` の配列）と、欄の根の `AccessibilityInfo` の 128 B を割り当てていた。`Read` を局所の変数で書き、根の情報は誤りが変わった時だけ書くように直した。
- **§11.3 の予算:** 最も長いフレームは 29.0 µs で、120 Hz の 8.33 ms の 0.4 % である。

## 大きさ

`XylemUI.E2E.exe` は、9,956,352 B から 10,017,280 B になった（+60,928 B）。

| 節 | virtual の差（B） | raw の差（B） |
| --- | --- | --- |
| .text | +37,344 | +37,376 |
| .rdata | +18,320 | +18,432 |
| .data | +2,784 | +2,048 |
| .pdata | +1,800 | +2,048 |
| .reloc | +1,064 | +1,024 |
| 計 | +61,312 | +60,928 |

ILC の map の差は +56,298 B である。

| 群 | B |
| --- | --- |
| 部品（`DateTimeField`・区切りのモデル・`SegmentRange` ほか） | +40,994 |
| 測る場面（`DateTimeFieldCost`） | +7,546 |
| CoreLib の型の実体 | +1,074 |
| `DateFormatter` ほか（`TryParse(out TimeOnly)`） | +293 |
| 文言（`PrimitiveStrings`） | +168 |
| キーの行 | +9 |
| 残り（Metadata +1,934、FrozenObjects +1,920、StackTraceMethodMapping +1,252 ほか） | +6,214 |

map は節の中の並びと隙間を持たないので、リンカーの `/MAP` も出して、節ごとの差を記号に分けた。base と head を `-p:CustomAfterMicrosoftCommonTargets` で `<LinkerArg Include="/MAP:…" />` を足して発行し直した。実行ファイルは、上の 2 つとバイト数が同じである。

- 分け方: 記号の大きさは、同じ節の次の記号までの距離とする（後ろの埋めを含む）。数えた節の寄与の合計は、上の節の表の virtual の差と、1 バイトまで同じである。
  - .text: `.managedcode$I` +36,864、`.text` +320、`.unbox$M` +160 の合計で +37,344 B
  - .rdata: `.rdata` +13,120、`.xdata` +5,152、`.rdata$00` +64、`.rdata$zzzdbg` −8、`.rtc$TZZ` −8 の合計で +18,320 B
  - .data: `.data` +2,112、`.bss` +672 の合計で +2,784 B
  - .pdata: +1,800 B
- 記号の群ごとの差（B）:

| 群 | .managedcode$I・.text・.unbox | .rdata | .xdata | .data・.bss |
| --- | --- | --- | --- | --- |
| 部品（`DateTimeField`・区切り・`SegmentRange` ほか） | +30,624 | +7,348 | +4,560 | +1,152 |
| 測る場面 | +5,852 | +995 | +1,152 | +104 |
| CoreLib の型の実体 | +656 | +310 | −76 | +40 |
| `DateFormatter` | +320 | 0 | +16 | 0 |
| 文言とキーの行 | +16 | +192 | +4 | 0 |
| 残り | −124 | +4,275 | −504 | +1,488 |

- 残りの中身:
  - .rdata の +4,275 B（表の外に `.rdata$00` +64、`.rdata$zzzdbg` −8、`.rtc$TZZ` −8 がある）は、ILC のデータの表である。`__embedded_metadata` +1,934、`_stacktrace_methodRVA_to_token_mapping` +1,248、`__generic_types_hashtable` +378、`__external_NativeReferences_references` +244、`__type_to_metadata_map` +221 ほかで、ILC の map の残りの群と同じものである。
  - .data と .bss の +1,488 B は、例外の文の凍結した文字列（`__Str_Only_a_format_of_the_yMd_skele…` +256、`__Str_Only_a_format_of_the_jm_or_the…` +168、`__Str_The_Min_of_a_date_and_time_fie…` +136 ほか）である。
  - コードの −124 B と .xdata の −504 B は、名前の変わった記号の差である。`Primitive` に足したラムダの分だけ、コンパイラーが作るクラス（`<>c__DisplayClass117_0` など）の番号がずれ、同じコードが別の名前になる。生成したメッセージの記号も同じで、ハッシュを含む名前が変わる。これらの記号は、片方では足し、片方では引くことになる。
- .pdata の +1,800 B は、RUNTIME_FUNCTION（12 B）の 150 個分である。実行ファイルの .pdata の各項目の始まりの番地を、`/MAP` の記号に当てて数えた。内訳は、部品が 111、場面が 29、CoreLib の型の実体が 8、`DateFormatter` が 1、残りが 1 である。残りの 1 は、`SegmentRange.get_Name`（`null` を返す）である。同じコードの `DialState.get_Name` などとリンカーがまとめたので、その名前で数えた。1 つの記号が複数の項目を持つのは、場面の 3 つのメソッド（`Run` が 3、`FieldScene..ctor` と `Key` のラムダが 2）だけで、ほかは 1 つずつである。
- .reloc の +1,064 B は、絶対番地の再配置の表である。`/MAP` に記号は無い。

再現: `python -I .dev/b12e-mut/linkdiff.py link-base.map link-head.map <群の正規表現…>` と `pdatadiff.py`（作業用の道具で、コミットしていない）で数えた。

## 残ること

上キー・下キー・数字のフレームの計は、走りによって 16.4〜16.9 µs と 18.0〜19.0 µs の 2 つの値に分かれる。差は約 2 µs で、レイアウトの段（3.6〜3.7 と 3.8〜4.0 µs）と残りの段（11.9〜12.3 と 13.0〜13.9 µs）に一緒に出る。キーの段（1.0〜1.2 µs）と、文字の変わらない右キー（約 2 µs）には出ない。

何で分かれるかを、2 つの試しで探した。どちらも `gate-exclusive.sh` の下で走らせ、ほかの行の測りや変異とは重ねていない。

1. `.dev/b12e-mut/split.ps1` で 16 回走らせた。起動は `scene-runs.ps1` と同じ形（`start /b /wait /high /affinity 4`）である。
   - 各回の前に、論理プロセッサ 2 の `% Processor Performance` と `Processor Frequency`、負荷を読んだ。偶数の回は、その前にプロセッサ 2 を 2 秒回して温めた。
   - 16 回とも遅い方（上キー 18.0〜18.6 µs）だった。
   - `Processor Frequency` はどの回も 2,500、`% Processor Performance` は 163.9〜177.5 で、どちらの値でも遅い方だった。
   - 負荷は 0〜73 %、温める・温めない、のどちらでも変わらなかった。
2. `scene-runs.ps1` で、2 つの発行を 6 回ずつ走らせた。1 つは計測に使った発行（`pub-head`）、もう 1 つは `/MAP` 付きで発行し直したもの（`lpub-head`。バイトは違う）である。
   - どちらも、速い方と遅い方が 3 回ずつ出た。並びは、`pub-head` が 遅・遅・速・速・速・遅、`lpub-head` が 遅・速・遅・速・速・遅 である。
   - 走らせる前の負荷は、速い回が 1〜20 %、遅い回が 1〜20 % で、重なる。

分かったこと:

- 発行によらない。同じ発行の同じ起動の形で、両方の値が出る。
- プロセッサの周波数の値、走らせる前の負荷、温めたかどうか、回の順にもよらない。
- `scene-runs.ps1` で走らせると、およそ半分の回が速い方になる。`split.ps1` では 16 回とも遅い方になった。2 つの道具の違いは、走らせる前の処理である。`scene-runs.ps1` は CIM で負荷を読み、2 秒待ち、`Get-Process` で各プロセスの CPU 時間を読む。`split.ps1` は `Get-Counter` で 1 秒の標本を取る。どの違いが効くのかは分けていない。

`pace.mdc` の調べの上限（変わらない試し 2 回）に達したので、ここで止めた。続きは行 Q26（Issue #1242）で調べる。オーナーが PR #1240 の問いで、測定の基盤の Q 行にすると決めた。次に要るのは別の道具である。2 つの値の回でフレームのプロファイル（`cpu-profile`）を取り、レイアウトと描画のどの関数に差が出るかを比べる。この差は、この PR が足したコードではなく、Core のレイアウトと描画の段に出る。最も長い 29.0 µs でも、§11.3 の 120 Hz の予算の 0.4 % である。

再現: `pwsh -NoProfile -File .dev/b12e-mut/split.ps1 -Exe <XylemUI.E2E.exe> -Out <file>`（作業用の道具で、コミットしていない）と、上の「再現」の `scene-runs.ps1` を 6 回で走らせた。
