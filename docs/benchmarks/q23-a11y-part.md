# Q23: a11y の owner の子を部分だけ集め直す

行 Q23（Issue #1236、設計 §4.4.1「直し方」）。ノードの印が来た時に、owner（上の最も近い節）を全部作り直すのをやめ、印のノードの部分木から出る子の範囲だけを集め直すようにした。行 B9 の場面 `form --a11y-tree`（`docs/benchmarks/b9-form.md` の「a11y の段」）で、誤りの切り替え 1 打の a11y の段を、前（`main` の `f6af1ea1`）と比べた。

**2026-12-23 からの割り当ての数（Issue #1230）:** この記録の文字を打つ割り当ては、場面の入力の時計と窓の時計が別だった版で測った。今の場面は 1 つの時計を使い（`benchmarks/XylemUI.E2E/InputClock.cs`）、元に戻す時のグループは編集ごとに別になる。同じコードの前後を 1 回ずつ動かすと（NativeAOT、`form --a11y-tree`）、誤りが出る Backspace の 1,000 回は、`plain_short_`・`plain_toggle_`・`form_` のどれも 32,792 B 減った。形の間の差は変わらない。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -o <dir>
pwsh -NoProfile -File benchmarks/XylemUI.E2E/scene-runs.ps1 -Exe <dir>\XylemUI.E2E.exe -Scene 'form --a11y-tree' -Runs 1 -Out <file.jsonl>
```

`f6af1ea1`（前）とこの枝の `5823d476`（後）を NativeAOT の Release で発行し、`gate-exclusive.sh` の下で、前・後・後・前・前・後の順に 1 回ずつ走らせた。`scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高にした。機械は 13th Gen Intel Core i5-13400F である。2 つの `XylemUI.E2E.exe` の SHA-256 は違う（前 `2865AAF8…`、後 `FC7D4C51…`）。大きさは前 10,088,960 バイト、後 10,098,688 バイト（+9,728）で、発行の出力に警告は無かった。走る前の負荷は 0〜22 %、走る間に CPU を最も使ったのは XylemUI と OS のほかのプロセス（"other"）で、1.8 CPU 秒以下だった。`form --a11y-tree` は窓を開かない。

## a11y の段（木だけ）

値は各回の 400 打の中央値で、3 回を走らせた順に並べた。

| 1 打 | 前 | 後 |
| --- | --- | --- |
| `form_` 誤りが出る | 27.0 / 24.7 / 26.9 µs | 3.0 / 3.1 / 2.8 µs |
| `form_` 誤りが消える | 27.1 / 27.5 / 25.5 µs | 3.4 / 3.1 / 3.0 µs |
| `plain_toggle_` 文字が出る | 24.1 / 22.4 / 22.2 µs | 1.8 / 1.6 / 1.8 µs |
| `plain_toggle_` 文字が消える | 24.3 / 24.7 / 22.0 µs | 1.9 / 1.9 / 1.7 µs |
| `plain_short_`（文字の変わる葉が無い） | 0.8〜0.9 µs | 0.9 µs |
| `form_` 誤りが変わらない | 1.3 µs | 1.4 µs |
| `Validate()` で 100 欄に誤りが出た後 | 170.2 / 159.5 / 167.2 µs | 168.6 / 153.9 / 154.1 µs |

- **誤りの切り替え:** 受け入れの約 3 µs になった。`b9-form.md` の、各 `Field` の箱に役 Group を付けた写し（2.8〜3.0 µs）と同じである。作り直した節の数（3）と関係のために書き直した節の数（`form_` で 1）は前と同じで、owner の窓の節も数に入る。違うのは、窓の節の中身を書いた後に、100 行の下の役の無いノードを辿らず、文字の葉の部分（葉 1 つ）だけを比べて矩形を書き直すことである
- **`Validate()` の後:** 100 欄の誤りが一度に出る。100 個の文字の葉の部分を 1 つずつ比べるので、窓の子を全部集め直す前と、ほぼ同じ時間である（3 回の差は走りごとの揺れの内）
- **変わらない 1 打:** 文字の変わる葉が無い 1 打は、前と同じ道を通る

## 割り当て

誤りが出る Backspace の 1,000 回は、`form_` が 272,792 B から 240,792 B に減り、`plain_toggle_` と同じになった（3 回とも）。消えた 32 B は、`Field` の節の説明である。Invalid の間、説明は error-message の文字だけで、その葉の名前の文字列がもうある。`DescriptionOf` は、1 つだけの、もうある文字列をそのまま返す（Issue #1236 の問い 2 でオーナーが決定）。葉の名前の 32 B（"" から "Short" に戻った葉の、名前の文字列）は残る。文字の葉は文字を文字列で持たない（`TextLeaf.SetContent` は文字をバッファーに写す）ので、名前は新しい文字から作るしかない。ほかの行の 1,000 回は前と同じバイト数である。部分の作業用の集まり（`_parts` など）は木が持ち、使い回すので、1 打ごとには割り当てない。

レビューの直し（`243d8183`）で、作り直す節と部分の頭を、木の `HashSet` と `Dictionary` から節のフィールド（`QueuedWhole`、`PartHead`）に移したので、`AccessibilityNode` は 1 つ 280 B から 288 B になった。フィールドは `bool`（1 B）と `int`（4 B）の 5 B 増え、オブジェクトの大きさは 8 B に揃えるので、前の揃えの余り（5 B より少なかった）を越えて 8 B 上がった（`AccessibilityNode.cs` の `QueuedWhole` と `PartHead`）。木が持つメモリも節 1 つにつき 8 B 増える（`main` の `SteadyState_ScrollSwappingARowWithTheTree_AllocatesOnlyTheNewNode` で数えた値。スクロールで行が 1 つ入れ替わる a11y の段は 320 B から 328 B）。節を作る時だけの 8 B で、印ごとと節ごとの 2 回の引きを無くした（下の「矩形が動く変化」）。

## 矩形が動く変化（PR #1265 のレビュー B3）

窓の大きさや layout が変わると、矩形の動いたノードがすべて印される（`LayoutEngine.OnRectChanged`）。部分は印ごとに取るので、上の 1 打では測っていない費用がある。`form --a11y-tree` に 2 つの手順を足した（コミット `00154711`。`main` の発行には同じファイルを写した）。

- **resize:** 窓の幅を 799 と 800 で交互に変える。伸びるノードがすべて動き、窓の根も動く。動いたノードは 3 つの形とも 302 個、作り直した節は 201 個（窓と 200 個の文字の葉）だった
- **relayout:** 1 行目の高さを 81 と 80 で交互に変える。後の 99 行と行の列が動き、窓の根は動かない。動いたノードは 101 個、作り直した節は 1 個（窓）だった

各手順は、変化のたびに、動くはずの矩形（resize は 1 行目、relayout は 2 行目）が動いたかを確かめ、動かなければ止まる。値は 400 回の中央値で、走らせた順に並べた。

### 1 回目と 2 回目

1 回目（`main` の `f6af1ea1`、レビュー前の head `7c010547`、部分の重なりを飛ばした写し）では、resize が `main` より長く、重なりを飛ばしても縮まなかった。

| resize、木だけ | `main` | `7c010547` | 重なりを飛ばした写し |
| --- | --- | --- | --- |
| `form_` | 151.7 / 171.8 / 168.9 µs | 180.6 / 165.5 / 182.6 µs | 178.7 / 176.6 / 164.9 µs |
| `plain_short_` | 75.9 / 83.9 / 83.8 µs | 95.9 / 96.7 / 90.5 µs | 90.3 / 96.2 / 95.5 µs |

resize では窓の根が動くので、窓は自分の印で全部作り直され、部分は使われない。それでも長かったのは、印ごとの帳簿の費用である。作り直す節を `HashSet` に、部分の頭を `Dictionary` に持っていたので、302 個の印と 201 個の節のたびに引いていた。2 回目の写しは、この 2 つを節のフィールド（`QueuedWhole`、`PartHead`）にし、`_inWork` もやめた。全部作り直す owner には部分を積まない。

2 回目は 4 つを A B C D D C B A A B C D の順に走らせた。「重なりを飛ばさない」は、2 回目の写しから、ほかの部分の開始の下にある開始を飛ばすところだけを外したものである。

| 木だけ | `main` | `7c010547` | 帳簿をフィールドにし、重なりを飛ばさない | 2 回目の写し（帳簿と重なり） |
| --- | --- | --- | --- | --- |
| `form_` resize | 159.7 / 158.2 / 152.9 µs | 170.3 / 154.6 / 155.6 µs | 162.1 / 139.0 / 151.2 µs | 150.8 / 151.2 / 144.9 µs |
| `plain_short_` resize | 78.5 / 76.2 / 80.4 µs | 95.2 / 93.5 / 94.3 µs | 71.3 / 77.9 / 77.9 µs | 77.5 / 77.6 / 72.4 µs |
| `form_` relayout | 74.3 / 79.1 / 80.7 µs | 123.3 / 112.7 / 122.1 µs | 119.5 / 110.2 / 121.3 µs | 87.7 / 87.8 / 87.0 µs |
| `plain_short_` relayout | 28.5 / 26.4 / 29.3 µs | 72.3 / 73.1 / 73.1 µs | 65.4 / 69.4 / 69.9 µs | 36.4 / 36.7 / 36.6 µs |

- **resize:** 帳簿をフィールドにすると `main` と同じになった
- **relayout:** 窓は全部作り直されず、行の列 1 つと後の 99 行が、窓の部分を 100 個積む。重なりを飛ばさないと、行の列の部分が 100 行を歩き、99 行の部分がそれぞれ自分の下を歩いて矩形を書き直すので、`main` の 1.5〜2.5 倍だった。重なりを飛ばすと部分は 1 つになるが、まだ `main` より 7〜10 µs 長かった。残りは、部分の前の子を見つける `FindOld` である。`main` が窓の子を 1 度集めるところを、部分は今の子を集める歩き（`CollectBelow`）と前の子を探す歩き（`FindOld`）で、行の列の下を 2 度歩いていた

### 3 回目

3 回目の写し（`243d8183`、レビューを直したコード）は、前の子を、歩かずに owner の子の並びから読む。今の子の最初の節が owner の子の並びにあり、今の子がその位置から順に並び、その両隣が部分の根の下に無ければ、前の子はこれである（前の子は並びで続いているので）。そうでない時だけ `FindOld` で歩く。`main`、2 回目の写し、3 回目の写しを A B C C B A A B C の順に走らせた。`main` と 2 回目の写しは 2 回目と同じ発行である。

| 木だけ | `main` | 2 回目の写し | 3 回目の写し（`243d8183`） |
| --- | --- | --- | --- |
| `form_` resize | 158.8 / 146.3 / 193.6 µs | 150.0 / 149.8 / 150.0 µs | 151.5 / 152.3 / 150.7 µs |
| `plain_short_` resize | 85.1 / 85.2 / 146.5 µs | 77.7 / 77.5 / 78.6 µs | 78.5 / 79.9 / 79.8 µs |
| `form_` relayout | 79.4 / 73.8 / 82.5 µs | 86.4 / 86.8 / 88.3 µs | 79.3 / 80.0 / 80.1 µs |
| `plain_short_` relayout | 26.2 / 27.9 / 28.0 µs | 36.0 / 36.1 / 39.6 µs | 28.9 / 29.9 / 28.9 µs |
| `form_` 誤りが出る | 27.3 / 27.3 / 46.7 µs | 2.8 / 2.7 / 3.0 µs | 3.0 / 2.7 / 3.0 µs |
| `form_` 誤りが消える | 27.4 / 26.0 / 38.1 µs | 3.0 / 2.8 / 2.9 µs | 3.2 / 3.0 / 3.1 µs |
| `plain_toggle_` 文字が出る | 24.2 / 24.3 / 24.8 µs | 1.6 / 1.6 / 1.6 µs | 1.7 / 1.7 / 1.8 µs |
| `plain_toggle_` 文字が消える | 24.5 / 24.6 / 36.8 µs | 1.7 / 1.6 / 1.7 µs | 1.7 / 1.7 / 1.8 µs |
| `Validate()` で 100 欄に誤りが出た後 | 174.5 / 168.5 / 284.5 µs | 173.3 / 167.0 / 181.0 µs | 179.3 / 173.6 / 174.9 µs |

- **`main` の 3 回目:** 7 番目の走りで、走る間にほかのプロセス（"other"）が 3.3 CPU 秒を使い、走った後の負荷が 60 % だった。この走りの値はどの行も長い。`main` の 1 回だけが別の状態に落ちたので、この組では比べず、4 回目で同じ順に走らせ直した。ほかの 8 回は、走る間にほかのプロセスが使ったのが 3.9 CPU 秒以下、走った後の負荷が 4〜38 % だった
- **resize:** 3 回目の写しは `main` の 1 回目と 2 回目と同じか短い
- **relayout:** 3 回目の写しは、`form_` で 79.3〜80.1 µs（`main` は 73.8〜82.5 µs）、`plain_short_` で 28.9〜29.9 µs（`main` は 26.2〜28.0 µs）になった。2 回目の写しより 7 µs 短い。`plain_short_` は `main` の範囲と重ならない。この差を、節の 8 B と新しい経路に分けた結果は、下の「4 回目」に書く。`form_` では `main` の 3 回の幅の内である
- **1 打と `Validate()`:** 1 打は 2 回目の写しと同じである。`Validate()` の後は、3 つとも 167〜181 µs の内である
- 3 つの `XylemUI.E2E.exe` の SHA-256 は、2 回目の写し `B6B0A74F…`、3 回目の写し `64065379…`、`main` `A5591239…` で、3 回目の写しの大きさは 10,111,488 バイト（下の「実行ファイルの大きさ」の head と同じ）

### 4 回目

3 回目の `plain_short_` の relayout が `main` の範囲と重ならなかった（1〜2 µs 長い）ので、節の 8 B の分と新しい経路の分を分けた。3 回目の `main` の 3 回目の走りは別の状態に落ちていたので、同じ順で走らせ直した。3 つを A B C C B A A B C の順に走らせた。

- `main`: `f6af1ea1`
- `main` に 2 つのフィールドだけを足した写し: `f6af1ea1` に `AccessibilityNode` の `QueuedWhole` と `PartHead` を足し、どこからも使わない。節は 288 B になる
- head: `cc9591a0`。`main` を取り込んだ head で、`main` の Issue #1124 の直し（`Make` と `Refresh` の作業用の領域）も入っている。ただし relayout は部分の道を通り、`Refresh` を通らない

3 つとも、`FormCost.cs` に scratch のスイッチ（環境変数 `Q23_PROFILE` で `plain_short_` の relayout の回数を変える）を足して発行し、走らせる時はスイッチを使わなかった。発行の警告は無く、3 つの SHA-256 は違う。

| 木だけ | `main` | `main` + 2 つのフィールド | head（`cc9591a0`） |
| --- | --- | --- | --- |
| `plain_short_` relayout | 29.6 / 27.6 / 28.7 µs | 28.1 / 30.1 / 27.5 µs | 29.4 / 29.1 / 28.3 µs |
| `plain_toggle_` relayout | 26.7 / 28.9 / 27.3 µs | 27.9 / 27.9 / 27.6 µs | 29.8 / 29.4 / 28.7 µs |
| `form_` relayout | 79.5 / 79.0 / 74.7 µs | 72.9 / 74.2 / 73.3 µs | 73.9 / 78.4 / 77.8 µs |
| `plain_short_` resize | 84.4 / 84.5 / 77.5 µs | 84.6 / 84.4 / 84.0 µs | 78.7 / 71.8 / 72.1 µs |
| `form_` resize | 158.1 / 142.9 / 146.4 µs | 144.7 / 145.5 / 143.1 µs | 136.7 / 150.4 / 148.8 µs |
| `form_` 誤りが出る | 25.6 / 24.5 / 24.3 µs | 27.3 / 26.9 / 24.9 µs | 2.7 / 2.9 / 2.5 µs |
| `Validate()` の後 | 159.6 / 156.0 / 155.5 µs | 156.8 / 154.4 / 155.9 µs | 155.7 / 154.0 / 156.9 µs |

走る前の負荷は 0〜19 %、走った後は 0〜37 %、走る間にほかのプロセス（"other"）が使ったのは 1.8 CPU 秒以下だった。9 回とも同じ状態で、外した走りは無い。

- **`plain_short_` の relayout:** head は 28.3〜29.4 µs、`main` は 27.6〜29.6 µs、2 つのフィールドの写しは 27.5〜30.1 µs で、範囲は重なる。`main` 自身が 3 回目（26.2〜28.0 µs）から 1.5 µs ほど動いている。3 回目の差は、走りの組ごとの揺れの内だった
- **節の 8 B:** 2 つのフィールドの写しは、どの行も `main` と同じ幅に入る。8 B の大きくなった節は、この場面では時間に出ない
- **`plain_toggle_` の relayout:** head は 28.7〜29.8 µs で、`main`（26.7〜28.9 µs）と 2 つのフィールドの写し（27.6〜27.9 µs）より 1〜2 µs 長い回が多い。次の CPU の採取は `plain_short_` だけを長くしたので、この行には使えない。`plain_short_` と `plain_toggle_` の relayout は、同じ 100 行を 1 px 動かす同じ手順で、違うのは各行の 2 つ目の文字の葉の文字だけである

新しい経路の費用は、Visual Studio の collector（`CpuUsageHigh.json`）で採り、xperf の `profile -detail` で関数ごとの葉の重み（µs。1 標本が 250）を足して比べた。`main` と head の発行を、`Q23_PROFILE=100000` で、`plain_short_` の relayout を 100,000 回にして走らせた（ほかの手順は 400 回のまま）。

| 関数 | `main` | head | 差 |
| --- | ---: | ---: | ---: |
| `RefreshPart`・`OldAreFound`・`AddPart`・`SamePart`・`RefreshParts`・`BelowAnotherPart`・`Enqueue`（head だけ） | 0 | 365,938 | +365,938 |
| `HashSet<NodeHandle>` の `AddIfNotPresent`・`FindItemIndex`（`_partStarts` と `_marked`） | 113,343 | 242,583 | +129,240 |
| `Refresh`・`SameChildren` | 227,184 | 999 | −226,185 |
| `BoundsIn`・`HasTransformBelow`・`RoleOf`・`CollectBelow` | 1,577,011 | 1,433,847 | −143,164 |
| `Dictionary<NodeHandle, …>` の `FindValue`・`TryGetValue` | 729,465 | 664,576 | −64,889 |
| ほかの a11y の関数 | 388,483 | 346,005 | −42,478 |
| 計（a11y の段の関数と、`NodeHandle` の辞書と集合） | 3,035,486 | 3,053,948 | +18,462 |

計を 100,000 回で割ると、relayout 1 回あたり `main` 30.4 µs、head 30.5 µs で、差は 0.2 µs である。head は、部分の道の関数と、部分の開始の集合と印の集合に 1 回 4.9 µs を使う。その代わりに `main` の `Refresh` と `SameChildren` の 2.3 µs、矩形・役・集める歩きと節の辞書の引きの減った 2.1 µs、ほかの a11y の関数の減った 0.4 µs を使わない。計の重みには、400 回のままのほかの手順の分も入っているが、2 つの発行で同じ手順である。

### 5 回目: `plain_toggle_` の relayout

4 回目の採取は `plain_short_` だけを長くしたので、`plain_toggle_` の relayout（head が 1〜2 µs 長い回が多い）は分けられていなかった。スイッチに接頭辞の環境変数（`Q23_PROFILE_PREFIX`）を足して `main`（`f6af1ea1`）と head（`cc9591a0`）を発行し直し、`plain_toggle_` の relayout を 100,000 回にして、同じ方法で採った。

| 関数 | `main` | head | 差 | relayout 1 回あたり |
| --- | ---: | ---: | ---: | ---: |
| 部分の道の関数（head だけ。`RefreshPart` 134,639、`OldAreFound` 107,195、`AddPart` 76,373、`SamePart` 34,945、`RefreshParts` 33,015、`BelowAnotherPart` 24,449、`Enqueue` 10,006） | 0 | 420,622 | +420,622 | +4.2 µs |
| `HashSet<NodeHandle>` の `AddIfNotPresent`・`FindItemIndex` | 121,988 | 252,760 | +130,772 | +1.3 µs |
| `Refresh`・`SameChildren` | 215,467 | 1,735 | −213,732 | −2.1 µs |
| `BoundsIn`・`HasTransformBelow`・`RoleOf`・`CollectBelow` | 1,511,385 | 1,480,542 | −30,843 | −0.3 µs |
| `Dictionary<NodeHandle, …>` の `FindValue`・`TryGetValue` | 704,016 | 665,358 | −38,658 | −0.4 µs |
| ほかの a11y の関数 | 366,253 | 374,338 | +8,085 | +0.1 µs |
| 計 | 2,919,109 | 3,195,355 | +276,246 | +2.8 µs |

- **`plain_toggle_` の relayout の差は、新しい経路の費用である。** 100 行が動く relayout では、101 個の印ごとに `AddPart` が owner を探して部分を積み（0.8 µs）、`RefreshParts` が 100 個の開始を集合に入れて、それぞれの開始から owner まで上がって重なりを確かめる（`RefreshParts`・`BelowAnotherPart`・集合で 1.9 µs）。残る 1 つの部分は、`OldAreFound` が今の 100 個の子を owner の子の並びと 1 つずつ比べ（1.1 µs）、`RefreshPart` と `SamePart` が矩形を書き直す（1.7 µs）。`main` は窓を 1 度作り直すだけで、`Refresh` と `SameChildren` の 2.1 µs で済む
- **`plain_short_` との違い:** 4 回目の `plain_short_` の採取でも、新しい経路は 4.9 µs、`Refresh` と `SameChildren` は 2.3 µs で、ほぼ同じだった。違うのは、歩き（`BoundsIn` など）と節の辞書の引きの減りで、`plain_short_` は 2.1 µs、`plain_toggle_` は 0.7 µs だった。2 つの場面の窓の子の歩きは同じ形なので、この 1.4 µs の違いが何から来るかは、まだ分けていない（6 回目で、別のセッションの採取の比べから出た値だったと分かった）
- 走りの時間（4 回目）の差（`plain_toggle_` で 1〜2 µs、`plain_short_` で範囲が重なる）は、この 2 つの採取の差（+2.8 µs と +0.2 µs）と同じ向きである
- **決定:** 多くのノードが一度に動く relayout で、部分の道が全部作り直すより 1〜3 µs 長い費用は受け入れる。部分が多い owner を全部作り直す道に切り替えるしきい値は置かない（[PR #1265 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1265#issuecomment-7664348331)、設計 §4.4.1「直し方」。6 回目の数字で 2026-12-19 に[確かめ直した](https://github.com/YUKIKEDA/XylemUI/pull/1265#issuecomment-7857608799)）

### 6 回目: `main` を取り込んだ head

5 回目の後に、計った経路のコードが変わった（`542fea7c` が部分の根を上げるコードを消した）。さらに `main` から行 AX4（#1301）が入り、`Write` が仮想の並びの行の番号・アクセスキー・スクロールの状態を書くようになった。そこで、`origin/main`（`72b3627a`）と、それを取り込んだ head（`5ace62c2`）を、4 回目と同じスイッチを足した `FormCost.cs` で発行し、`gate-exclusive.sh` の下で A B B A A B B A A B B A の順に 6 回ずつ走らせた。続けて、`plain_toggle_` と `plain_short_` の relayout をそれぞれ 100,000 回にして、2 つの発行を同じセッションで採った（`main`・head・head・`main` の順）。発行の警告は無く、2 つの SHA-256 は違う（`main` `C82BA0DB…`、head `59919061…`）。

| 木だけ | `main` | head |
| --- | --- | --- |
| `form_` 誤りが出る | 28.0 / 28.0 / 25.4 / 27.5 / 27.8 / 28.1 µs | 2.7 / 2.9 / 2.8 / 2.9 / 2.6 / 2.9 µs |
| `plain_toggle_` 文字が出る | 24.4 / 24.9 / 24.9 / 23.1 / 25.1 / 26.4 µs | 1.7 / 1.6 / 1.4 / 1.6 / 1.4 / 1.6 µs |
| `plain_toggle_` relayout | 28.5 / 29.7 / 27.3 / 28.8 / 30.5 / 28.4 µs | 30.9 / 29.2 / 30.9 / 30.7 / 31.3 / 29.3 µs |
| `plain_short_` relayout | 27.1 / 29.9 / 28.2 / 28.8 / 28.8 / 28.2 µs | 29.6 / 29.3 / 32.7 / 29.7 / 30.2 / 31.1 µs |
| `form_` relayout | 78.9 / 83.6 / 77.8 / 84.3 / 78.9 / 84.9 µs | 77.7 / 78.8 / 78.9 / 85.8 / 85.6 / 86.1 µs |
| `plain_short_` resize | 83.8 / 84.4 / 84.0 / 84.5 / 86.2 / 105.5 µs | 79.6 / 79.0 / 72.4 / 72.3 / 72.5 / 73.3 µs |
| `form_` resize | 154.5 / 165.0 / 151.9 / 165.7 / 166.2 / 166.7 µs | 145.7 / 159.0 / 148.4 / 159.2 / 159.4 / 158.1 µs |
| `Validate()` の後 | 179.9 / 173.1 / 177.0 / 185.8 / 182.9 / 188.8 µs | 174.1 / 165.7 / 172.7 / 171.1 / 178.9 / 178.1 µs |

- 走る前の負荷は 1〜20 %、走った後は 0〜20 %。`main` の最後の走り（12 番目）だけ、走る間にほかのプロセスが 4.8 CPU 秒を使い、その走りの `plain_short_` resize が 105.5 µs と長い。ほかの行はほかの 5 回の幅の内なので、表には残した。ほかの 11 回は 1.1 CPU 秒以下である
- 誤りが出る Backspace の 1,000 回の割り当ては、`form_` が `main` 272,792 B、head 240,792 B で、6 回とも同じである
- **1 打:** 5 回目までと同じく、約 3 µs（`form_`）と 1.4〜1.7 µs（`plain_toggle_`）である
- **relayout の走りの時間:** `plain_toggle_` は head が 6 回の中央値で 2.2 µs 長い（`main` 28.65 µs、head 30.8 µs）。4 回目（`cc9591a0`）は 1〜2 µs 長い回が多かった。`plain_short_` は、4 回目には範囲が重なったが、今回は head が中央値で 1.5 µs 長い（`main` 28.5 µs、head 29.95 µs）。`form_` は範囲が重なる
- **resize と `Validate()`:** head は `main` と同じか短い

採取は、5 回目と同じ方法（xperf の `profile -detail` の葉の重み、1 標本が 250、100,000 回で割る）で、関数を同じ組に分けた。比べやすいように、4 回目と 5 回目の採取も、同じ分け方で数え直した（5 回目の表の「ほかの a11y の関数」と計は、分け方の違いで、上の 5 回目の表と 1 万ほど違う）。

| relayout 1 回あたり（µs） | 4 回目 `plain_short_` | 5 回目 `plain_toggle_` | 6 回目 `plain_toggle_` | 6 回目 `plain_short_` |
| --- | ---: | ---: | ---: | ---: |
| 部分の道の関数（head だけ） | +3.66 | +4.21 | +3.95 | +4.12 |
| `HashSet<NodeHandle>` の `AddIfNotPresent`・`FindItemIndex` | +1.29 | +1.31 | +1.32 | +1.03 |
| `Refresh`・`SameChildren` | −2.26 | −2.14 | −2.51 | −2.54 |
| `BoundsIn`・`HasTransformBelow`・`RoleOf`・`CollectBelow` | −1.43 | −0.31 | −1.93 | −2.34 |
| `Dictionary<NodeHandle, …>` の `FindValue`・`TryGetValue` | −0.64 | −0.38 | −0.86 | −0.53 |
| ほかの a11y の関数 | −0.43 | +0.04 | −0.07 | −0.54 |
| 差の計 | +0.19 | +2.72 | −0.10 | −0.80 |
| `main` の計 → head の計 | 30.2 → 30.4 | 29.1 → 31.8 | 30.0 → 29.9 | 31.0 → 30.2 |

- **2 つの場面の差 1.4 µs（5 回目の表の下）:** 同じセッションで採ると、歩きの減りは `plain_toggle_` で 1.9 µs、`plain_short_` で 2.3 µs で、違いは 0.4 µs だった。4 回目と 5 回目の 1.4 µs の違いは、別の発行・別のセッションの採取の比べ（`bench.mdc` が比べないとしているもの）から出た値で、場面の違いではなかった。歩きの組の重みは、同じ道の `main` でも、採取ごとに 1.51〜1.58 M 動く
- **部分の道が足す分**（部分の道の関数と集合）は、どの採取でも 4.9〜5.5 µs で、5 回目と同じである。変わったのは、歩きと引きの減りである
- **採取と走りの時間が合わない:** 6 回目の採取では、head の a11y の関数の計は `main` と同じか短い（−0.1 µs と −0.8 µs）。同じ発行の走りの時間（400 回の中央値）では、head が 1.5〜2.2 µs 長い。この食い違いの原因は分けていない。100,000 回続けて同じ relayout をする採取と、ほかの手順の間に 400 回する走りとの違いから来るのかもしれないが、それは推測で、確かめていない
- 決定（issuecomment-7664348331）は、5 回目の数字（採取で `main` 29.2 µs → head 32.0 µs、走りで 1〜2 µs 長い回が多い）に拠っている。6 回目の数字はこれと違うので、オーナーに選択式で聞き直し、2026-12-19 にオーナーが同じ決定（費用を受け入れ、しきい値は置かない）を確かめた（[PR #1265 のオーナーの確認](https://github.com/YUKIKEDA/XylemUI/pull/1265#issuecomment-7857608799)）

## 実行ファイルの大きさ（PR #1265 のレビュー B1）

前の記録の +9,728 バイト（`f6af1ea1` 対 `5823d476`）には内訳が無かった。レビューを直したコード（`243d8183`、下の表の head）と `main`（`f6af1ea1`）を、同じ場面のファイル（上の resize と relayout を足した `FormCost.cs`）で、ILC の map（`-p:IlcGenerateMapFile=true`）とリンカーの map（`/MAP`、`.dev/linkmap.targets` で `LinkerArg` に足した）を付けて発行した。発行の警告はどちらも 0 で、ネイティブのライブラリは同じ `vendor/out`（`vendor/versions.lock` の版の stamp）である。

| | `main` | head | 差 |
| --- | ---: | ---: | ---: |
| `XylemUI.E2E.exe`（B） | 10,099,200 | 10,111,488 | +12,288 |
| ILC の map の節点の和（B） | 6,860,245 | 6,871,540 | +11,295 |

同じ場面での、レビュー前の head（`7c010547`）は 10,109,952 バイト（+10,752）だった。

### 節ごと

`dumpbin -headers`（MSVC 14.52）の節の表。ファイルの中の大きさは、節ごとに 512 バイトに切り上げた生の大きさである。

| 節 | ファイルの差（B） | 仮想の差（B） | リンカーの map の組 | 中身（ILC の map の節点） |
| --- | ---: | ---: | --- | --- |
| `.text` | +8,704 | +9,024 | `.managedcode$I` +9,024 | メソッドの機械語 +8,659（`MethodCode`、メソッドは 18,877 から 18,901 の +24）と、メソッドの先頭を 16 バイトに揃える詰め物 +365。unboxing のスタブは map で +9（1,061 から 1,062 個）だが、リンカーの `.unbox$M` の組の大きさは変わらない（12 バイトのスタブが 1 つ入れ替わり、揃えの余りに収まった） |
| `.rdata` | +2,560 | +2,592 | `.rdata` +1,408、`.xdata` +1,192、`.xdata$x` −8（`std::bad_exception` の C++ の例外の型の記録 `_CT??_R0?AVbad_exception@std@@…` の、次のシンボルまでの間。ネイティブの実行時ライブラリの物で、2 つの発行で同じものが入る。大きさは次のシンボルまでの距離で測ったので、−8 は後ろの揃えの余りの違いである） | `.rdata`: 型の表（`ConstructedEEType`、`List<Part>`・`Part[]`・箱にした `Part` と、`Part` のインターフェイス 6 つ）+732、メタデータ +351、スタックトレースの表 +211、総称の型の表 +41 ほか。`.xdata`: 足したメソッドの巻き戻しと GC の情報（`_unwind0<メソッド>`。map の `GCInfo` +948、例外の表 +12、巻き戻しの符号と 4 バイトの揃え +232。巻き戻しの符号は ILC の map に節点が無い） |
| `.data` | 0 | +192 | `.data` +128、`.bss` +64 | `.data`: インターフェイスの呼び出しの cell（`IEnumerator<NodeHandle>.MoveNext` など、16 バイトずつ）+144、`List<Part>` の凍った物 +24、ほかのシンボルの後ろの揃えの余り −40。`.bss`: `Part` に関わる 8 つの型の書ける領域、8 バイトずつ +64。`.bss` と `.data` の初期値の無い末尾はファイルに無く、生の大きさは同じ 529,408 バイト |
| `.pdata` | +512 | +312 | `.pdata` +312 | 巻き戻しの表（`RUNTIME_FUNCTION`、12 バイト）の 26 項。map の節点に無い |
| `.reloc` | +512 | +116 | — | 基底の再配置。`dumpbin -relocations` で、ページの見出し（8 バイト）が 406 から 408 で +16、`DIR64` の項（2 バイト）が 71,593 から 71,649 で +112、4 バイトに揃える `ABS` の項（2 バイト）が 211 から 205 で −12。`DIR64` の 56 項は、足した型の表やインターフェイスの cell の、絶対番地を書く所である。map の節点に無い |
| 計 | +12,288 | | | |

`.rdata`・`.data`・`.bss` の中の ILC の map の節点の差は +1,667 で、リンカーの組の差 +1,600 より 67 バイト多い。節点の間の揃えの余りが、足した節点で埋まった分である。

### map のシンボル

リンカーの map の公開シンボルを番地の順に並べ、次のシンボルまでを大きさとして、2 つの発行で名前ごとに比べた（生成した名前の中のハッシュは除いた）。`.managedcode$I` の大きいもの:

| シンボル | 差（B） |
| --- | ---: |
| `AccessibilityTree.RefreshPart` | +1,600 |
| `AccessibilityTree.SplicePart` | +1,120 |
| `AccessibilityTree.RefreshAll`（`Refresh` −1,120 から分けた） | +1,120 |
| `AccessibilityTree.OldAreFound` | +704 |
| `AccessibilityTree.InsertionIndex` | +640 |
| `AccessibilityTree.FindOld`・`RefreshParts`・`FirstChildIn` | +448 ずつ |
| `List<__Canon>.InsertRange` | +400 |
| `AccessibilityTree.BelowAnotherPart` | +384 |
| `List<NodeHandle>.AddRange` | +368 |
| `AccessibilityTree.MayBeBelow` | +352 |
| `Dictionary<NodeHandle, …>.KeyCollection` の 2 つの型の CopyTo | +272 ずつ |
| `HashSet<NodeHandle>.CopyTo` | +224 |
| `AccessibilityTree.Update` | −224 |
| `SamePart`・`AddPart`・コンストラクター | +192 ずつ |
| ほかの 30 個（`Enqueue`、`List<Part>` の `AddWithResize`・`set_Capacity` が +128 ずつ、`DescriptionOf`・`IndexOf` が +96 ずつ、残る 25 個で +416） | +992 |

`.managedcode$I` のシンボルの差は 50 個で、和は +9,024 である。上の 20 行の和は、`Refresh` の −1,120 を入れて +8,032 で、ほかの 30 個の +992 と合わせて +9,024 になる。`BenchMessages` の生成したクラスの名前は、2 つの発行でハッシュの部分だけが違い、大きさは同じだった（差 0）。

### MVID

大きさの同じ節点で中身が違うのは、メタデータ（`__embedded_metadata`）の中のモジュールの MVID である。`obj` の `XylemUI.E2E.dll` の MVID（`main` `be0d8389-…-fdea76153185`、head `9f7bea5c-…-98660db5ab68`）の 16 バイトは、それぞれの実行ファイルのファイルの位置 0x5AA410 と 0x5AC610（`.rdata` の中）にあった。決定的なビルドの MVID は IL の中身から決まるので、IL が変われば変わる。

## 変異

`.dev` の変異のスクリプトで、`AccessibilityTree.cs` の 1 か所ずつを変え、`AccessibilityTests` のクラス（ヘッドレス、Debug）を走らせた。レビュー前の head（`7c010547`）で 15 個とも殺された。15 個は、最初の 17 個（M1〜M17）から、コードを消して無くなった 4 個（M6、M10、M15、M16）を除いた 13 個に、後で足した 2 個（M18「道の上の、同じ更新で作った節で全部作り直す」、M19「入れる所を owner の終わりにする」）を加えたものである（前の記録は、この 2 個を数えに入れていなかった）。レビューの直しの後の変異は、下の「レビューの後の変異」に書く。

| 変異 | 殺したテスト |
| --- | --- |
| 部分をやめて owner を全部作り直す | `TextChange_BelowRowsWithNoRole_MakesNoNodeWholeButTheText` ほか |
| 部分が同じでも差し替える | `TextChange_BelowRowsWithNoRole_MakesNoNodeWholeButTheText` |
| 道の上の隠れた箱を見ない | `RandomChangesBelowBoxesWithNoRole_LeaveTheTreeAsOneMadeFromScratch` ほか |
| 範囲の外の行を見ない | `TextChange_InARowKeptOutsideTheRange_GivesNoNode` |
| 道の上の役のある箱まで上がらない | `TextShown_BelowABoxGivenARole_ComesInUnderTheBoxsNode` |
| 同じ部分の矩形を書き直さない | `Transform_OfANodeWithNoRole_MovesTheBoxesBelow` ほか |
| 差し替えで、無くなった節を消さない | `FocusableNodeWithNoRole_IsAGroup_WhileItTakesTheFocus` ほか |
| ポップアップのある窓の終わりに入れる | `PartThatComesIn_GoesInItsPlace` |
| 説明の数え方（2 つ） | `Description_OfOneStringThereAlready_IsThatString` ほか |
| 名前をたたむ owner でも部分にする | `Update_MakesAgainOnlyWhatChanged` |
| 子を持たない役の owner でも部分にする | `TextChange_BelowANodeThatHoldsNoChildren_GivesItNoChild` |
| 自分の節を持つノードの部分を取らない | `ChildListChanges_MakeAgainTheNodeThatHoldsTheChildren_Alone` ほか |
| 道の上の、同じ更新で作った節で全部作り直す | `TextShown_BelowABoxGivenARole_ComesInUnderTheBoxsNode` |
| 入れる所を owner の終わりにする | `PartThatComesIn_GoesInItsPlace` ほか |

最初の 17 個の変異のうち 7 個が生き残った。3 個（範囲の外の行、役のある箱まで上がること、子を持たない役の owner）には、それを通るテストを足した。4 個は、ほかの道が同じことをしていたので、コードを消した（testing.mdc）。前の部分の節の親が owner かどうかと、前の部分が owner の子の並びで続いているかの確かめは消した。道の上に owner のほかの節が無く、`Collect` は前順に集めるからである。今の部分の節がほかの所に節を持つかの確かめも消した。そうなるのは、前の部分の節の下の節だけで、差し替えはその前に前の部分の節を消しているからである。入れる所を探す時に隠れた部分木を飛ばすのもやめた。そこにある節はこの更新で消えるので、その前に入れても順は変わらない。

### レビューの後の変異

`cc9591a0` で、前の 15 個と、足した 8 個（M20〜M27）の 23 個を走らせた（M0 の変えない走りは合格）。

| 変異 | 結果 |
| --- | --- |
| M1 部分をやめて owner を全部作り直す | 殺された（`PartThatComesIn_GoesInItsPlace`、`RandomChangesBelowBoxesWithNoRole_LeaveTheTreeAsOneMadeFromScratch` ほか） |
| M2 部分が同じでも差し替える | 殺された（`TextChange_BelowRowsWithNoRole_MakesNoNodeWholeButTheText`） |
| M3 道の上の隠れた箱を見ない | 殺された（`RandomChangesBelowBoxesWithNoRole_LeaveTheTreeAsOneMadeFromScratch`） |
| M4 範囲の外の行を見ない | 殺された（`TextChange_InARowKeptOutsideTheRange_GivesNoNode`） |
| M5 道の上の役のある箱まで上がらない | 生き残った。コードを消した |
| M7 同じ部分の矩形を書き直さない | 殺された（`RandomChangesBelowBoxesWithNoRole_LeaveTheTreeAsOneMadeFromScratch`） |
| M8 差し替えで、無くなった節を消さない | 殺された（`FocusableNodeWithNoRole_IsAGroup_WhileItTakesTheFocus` ほか） |
| M9 ポップアップのある窓の終わりに入れる | 殺された（`PartThatComesIn_GoesInItsPlace`） |
| M11・M12 説明の数え方 | 殺された（`Description_OfOneStringThereAlready_IsThatString` ほか） |
| M13 名前をたたむ owner でも部分にする | 殺された（`Update_MakesAgainOnlyWhatChanged`） |
| M14 子を持たない役の owner でも部分にする | 殺された（`TextChange_BelowANodeThatHoldsNoChildren_GivesItNoChild`） |
| M17 自分の節を持つノードの部分を取らない | 殺された（`ChildListChanges_MakeAgainTheNodeThatHoldsTheChildren_Alone` ほか） |
| M18 道の上の、同じ更新で作った節で全部作り直す | 生き残った。コードを消した |
| M19 入れる所を owner の終わりにする | 殺された（`PartThatComesIn_GoesInItsPlace` ほか） |
| M20 入れ子の行でも部分にする | 殺された（`RowThatGrows_InAListThatNestsItsRows_MakesTheListWhole`） |
| M21 ポップアップの中身でも部分にする | 殺された（`TextChange_InAPopupsContentWithNoRole_MakesTheWindowWhole`） |
| M22 消えた owner を作り直す | 殺された（`TextChange_BelowAGroupLeftOutInTheSameUpdate_GivesNoNode`） |
| M23 消えた印のノードを飛ばさない | 殺された（`MarkedText_TakenAwayBeforeTheUpdate_MakesTheWindowWhole`） |
| M24 ほかの部分の開始の下の開始を飛ばさない | 殺された（`WidthChange_OfNestedBoxesWithNoRole_TakesTheOuterBoxsPartAlone`） |
| M25 全部作り直す owner にも部分を積む | 殺された（`TextChange_BelowAGroupMadeWholeInTheSameUpdate_QueuesNoPartOfTheGroup`） |
| M26 前の子の両隣を確かめない | 殺された（`RandomChangesBelowBoxesWithNoRole_LeaveTheTreeAsOneMadeFromScratch`） |
| M27 前の子が並びで続くかを確かめない | 生き残った。テストを足した |

- **M5 と M18:** どちらも、ほかの部分の開始の下の開始を飛ばすこと（`BelowAnotherPart`）が同じ働きをしていた。owner は印を読んだ時に最も近い節なので、道の途中で役を持つ（あるいはこの更新で節を作った）のは、この更新で役を得たか、隠れ・除外から出たノードだけで、その変化はそのノード自身を印す。その部分の開始が下の開始を含むので、下の部分は取られない。testing.mdc に従ってコードを消し、設計の文も直した（部分の根は印のノード）
- **M27:** 部分が、最初の子の後に新しい子を得る形を、どのテストも作っていなかった。前の子を並びから読む時に並びを確かめないと、owner の次の子（部分の外）を前の子と読み、差し替えで消す。`ChildShown_AfterTheFirstOfAPart_KeepsTheOwnersNextChild` を足した
- 消した後の `aa7877ca` で、残る 21 個（M5 と M18 を除く）を走らせ直し、21 個とも殺された（M0 は合格）。M24 は、`WidthChange_OfNestedBoxesWithNoRole_TakesTheOuterBoxsPartAlone` のほかに、`RandomChangesBelowBoxesWithNoRole_LeaveTheTreeAsOneMadeFromScratch` でも落ちるようになった（部分の根を上げるコードを消した後なので、重なる部分を飛ばさないと、一から作った木と違う木が残る乱数の変化がある）。M27 は `ChildShown_AfterTheFirstOfAPart_KeepsTheOwnersNextChild` で落ちた
