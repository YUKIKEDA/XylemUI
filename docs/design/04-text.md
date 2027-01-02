## 4. テキスト / 国際化

### 4.1 シェーピング・ラスタライズ：HarfBuzz + OS のラスタライザ（Linux は FreeType）（自作原則の意図的な例外）

比較対象: HarfBuzz+FreeType(+BiDi)のP/Invoke、stb_truetypeのみ、OpenTypeシェーピングのフルスクラッチ自作、簡易自作(ラテン+基本CJKのみ)、OS のテキストスタック（DirectWrite / Core Text）への全面委譲。

**採用: シェーピングは HarfBuzz。ラスタライズは Windows で DirectWrite、macOS で Core Text、Linux で FreeType（§5.0.3、T4 の Grill、Issue #157）。**
理由: テキストシェーピングは「仕様自体が継続的に更新され続ける」領域（Unicode年次改定、絵文字・新スクリプト・グラフェムクラスタ規則の追加）であり、自作は継続開発コストを永続的に負うことを意味する。Flutter自身もこの層は自作せず`minikin`層を介してHarfBuzzに委譲しており、「Flutter級」を目指す上でも整合的な選択。stb_truetypeは合字・カーニング・複雑スクリプトに非対応で§3要件を満たせないため却下。OS のテキストスタックへの全面委譲は、プラットフォームごとに改行・BiDi・キャレットの挙動が変わり、§4.3 の caret geometry を共通化できないため却下（フォント調達とフォールバック解決だけは OS に委譲する、§4.5）。

HarfBuzz と FreeType は C API なので、`XylemUI.Text` から `LibraryImport` で直接呼ぶ（§2.9）。DirectWrite は COM の vtable で、Core Text は C の関数で呼ぶ（§2.9）。HarfBuzz は UTF-16 の入力（`hb_buffer_add_utf16`）を受け付けるため、テキストバッファ（`ReadOnlySpan<char>`）を変換せずに渡せる。

**テキストパイプライン全体像とフォントフォールバック×シェーピングの相互作用**

HarfBuzz自身がBiDi・改行・段落レイアウトを責務外と明言している点はこれまでの決定（§4.2でBiDiを自前実装）で認識していたが、**フォントフォールバックとシェーピングの相互作用**を過小評価していた。「日本語+絵文字+ラテン文字+アラビア語」のような文字列は複数フォントに分割されるが、単純にcodepoint単位で切り替えてはならない（結合文字+ベース文字、絵文字+異体字セレクタ等はグラフェムクラスタとして不可分に扱う必要がある）。HarfBuzzは同一フォント・方向・スクリプト・言語を共有する「run」を入力として想定するため、BiDi区間・スクリプト区間・フォントフォールバック区間・グラフェムクラスタ境界の4つが互いを制約し合う形で正しいパイプラインを組む必要がある。

**シェーピングと改行(UAX#14):** 改行位置が確定しないと正しいシェーピングができないスクリプトが存在する。

- **アラビア語・シリア語等の結合筆記体**: 文字の形状は語頭(Initial)/語中(Medial)/語尾(Final)/独立(Isolated)の4つの文脈依存字形(Contextual Forms)を持つ。段落全体を1つのrunとしてシェーピングした後に途中で改行を入れると、本来行末で「語尾形」になるべき文字が「語中形」のままになり、次行の先頭文字も「語中形」から始まってグリフ結合が視覚的に崩壊する。
- **ハイフネーション・行末トリム**: UAX#14 は改行可能位置を決めるだけであり、辞書ベースのハイフネーションではない。v1 は UAX#14 の改行と明示的な soft hyphen（`U+00AD`）および行末スペースのトリムのみ。辞書ハイフネーションは v2 以降。soft hyphen が採用された行では行幅と直前文字のカーニングが変わる。行末の半角スペースは幅計算から除外しないと右端揃えが破綻する（行の揃え方は §4.12）。

**2パス方式を採用する。**

```mermaid
flowchart TD
    A["テキスト（string、UTF-16）"] --> B["UAX#29: グラフェムクラスタ境界検出(自前実装)"]
    B --> C["UAX#9: BiDi解析→段落レベルでの埋め込みレベル決定(自前実装)"]
    C --> D["Unicodeスクリプトプロパティによるscript run分割"]
    D --> E["フォントフォールバック解決(§4.5)によるfont run分割<br/>範囲と言語を OS に渡し、返った長さを run にする（F1）<br/>※グラフェムクラスタ境界をまたいで分割しない。T1 までは OS が切らないことをテストで確かめ、T1 で境界に合わせて切り直す"]
    E --> F["BiDi埋め込みレベル区間 × script run × font run の積集合でHarfBuzz入力runを確定"]
    F --> P1["Pass1: 概算幅計測<br/>UAX#14で改行候補点(Break Opportunities)をマーク<br/>各クラスタの概算アドバンス幅を累積"]
    P1 --> BREAK["available_widthを超える最初の折り返し候補位置を特定 → LineBreakResult"]
    BREAK --> P2["Pass2: 行境界のコンテキスト再シェーピング<br/>unsafe-to-break範囲を含むrunのみ再シェーピング"]
    P2 --> J["行ごとにUAX#9 L2(埋め込みレベルに基づく反転)を適用し視覚順へ並べ替え → LineLayoutResult"]
    J --> K["ラスタライズ（Windows: DirectWrite、macOS: Core Text、Linux: FreeType、§5.0.3）→グリフアトラス"]
```

リッチテキスト（§4.8、D9 の Grill）では、F の積集合に、レイアウトの範囲（書体・大きさ・言語・字間・OpenType の機能）の境界も加え、範囲ごとの大きさ・言語・機能を HarfBuzz に渡す。字間は、シェーピングの後にクラスタの送りに足す。描画の範囲（色・背景・装飾・リンク）の境界では分けない（行 T12）。

**Pass1（幅計測）**: UAX#14で改行可能候補点をマークしつつ、各クラスタの概算アドバンス幅（行境界のコンテキストを考慮しない、通常のシェーピングによる暫定値）を累積し、`availableWidth`を超える最初の折り返し候補位置を特定する。この段階の結果はあくまで「どこで折り返すか」の決定に使うものであり、最終的な描画には使わない。

**Pass2（行境界のコンテキスト再シェーピング）**: Pass1で確定した改行位置の前後（行末および次行行頭）について、**HarfBuzzがunsafe-to-breakと判定したクラスタを含む範囲**を再シェーピングする。結合文字の文脈依存字形・行末スペースのトリム・soft hyphen の可視化を反映する。行の内部でunsafe-to-breakに含まれない部分はPass1の結果を使い回す。単純な「境界の1グリフ隣」では合字・複雑スクリプトで足りない。

**Pass2後の幅再オーバーフロー**: Pass2の再シェーピングにより（ソフトハイフンの幅は Pass1 の判定に入れる。前のグリフとのカーニングで Pass2 の幅が変わる分だけが残る。T1b の Grill と実装）、行の物理幅がPass1の前提を超え`availableWidth`をはみ出すことがある。Pass1⇄Pass2を相互に回すと、1文字戻すと縮み進めると溢れる振動で無限ループしうる。

**縮退契約（単調性）**: Pass2で幅が増えてもPass1の改行位置は再計算しない。超過した場合の処理は最大1回の緊急ブレークに限る。

```text
Pass2 width <= availableWidth
  → LineLayoutResult として採用

Pass2 width > availableWidth
  → 緊急ブレーク: unsafe-to-breakを尊重したうえで、はみ出し側のグラフェム境界で1回だけ切る
  → それでも溢れる（1グラフェムが幅を超える等）場合は視覚的オーバーフローを許容し、
    clip（親のoverflow指定）または描画はみ出しとして扱う（§11.2）
  → Pass1へ戻らない。追加の再シェーピングは緊急ブレークで切った新しい行境界に対するPass2のみ（合計最大2回）
```

**キャッシュ設計への影響**: §3.2で導入した`ShapedTextCache`/`LineBreakCache`の2段階キャッシュは、この2パス構造とも整合する。テキスト内容が不変ならPass1の概算シェーピング結果はキャッシュされ、幅制約のみ変わった場合はPass1の改行位置決定とPass2の境界再シェーピングのみ再実行すればよい。

**3層の結果型分離**: `ShapingResult`(Pass1の概算シェーピング結果、幅非依存)・`LineBreakResult`(Pass1で確定する改行位置、幅に依存しキャッシュ対象§3.2)・`LineLayoutResult`(Pass2の境界再シェーピング＋視覚順並べ替え後の最終結果)を独立した型として扱う。将来的なjustification（均等割り付け）・可変フォント・縦書き・ルビ・タブ・インラインオブジェクト・省略記号(ellipsis)対応時に、どの層に手を入れるべきかが明確になる。

```csharp
internal sealed record ShapingResult(GlyphRun[] GlyphRuns);           // 幅に依存しない
internal sealed record LineBreakResult(int[] BreakPoints);            // 幅に依存、§3.2でキャッシュ
internal sealed record LineLayoutResult(GlyphRun[][] Lines);          // 行ごとに再分割・L2適用済み、描画直前の最終形
```

**改行と書記素の決定（T1 の Grill でオーナーが決定、Issue #280）:** Avalonia（自前の UAX#14・UAX#29）、Flutter（skparagraph と SkUnicode の ICU）、GPUI（手書きの規則）を読んで決めた（Issue #280 に行番号）。

- **分け方:** T1 を、T1a（Unicode の表の生成器と表、書記素と改行の候補の列挙、適合のテスト、フォールバックの境界の切り直し）と、T1b（折り返しと内容の幅）の 2 つに分け、この順に入れる（オーナーが決めた、2026-10-26）
- **作るもの:** T1 は `XylemUI.Text` に、Unicode の表の生成器と表（改行の種類、書記素の種類、拡張絵文字、東アジアの幅）、UAX#29 の書記素の列挙、UAX#14 の改行の候補の列挙、折り返し、内容の幅の関数を作る。フォントのフォールバックの境界は、書記素の境界に合わせて切り直す。プロバイダが返した長さが書記素の途中で終わるときは、その書記素の終わりまで伸ばし、書記素の基の文字のフォントで書記素ごと描く。これらを文字の葉の計測関数とキャッシュ（§3.2）につなぐのは行 V1a である。T1b の実装では、画面 1 枚（3,200 文字以上、16 px）を 1 回整形するのに 242〜587 µs（HarfBuzz と改行の候補）、幅 640 px で折り返すのに 4〜19 µs、行を並べる（Pass2）のに 12〜19 µs かかった。幅だけが変わったときは、折り返しと行を並べ直すだけで済む（`docs/benchmarks/t1b-wrapping.md`）
- **行の境界の整形のやり直し（Pass2）:** 上の 2 パスのとおり入れる。比べた 3 つはどれも整形をやり直さず、1 回の整形の結果をクラスタの境界で切る（Avalonia の `ShapedBuffer.cs` 591〜640 行目、skparagraph の `ParagraphImpl.cpp` 681〜697 行目、GPUI の `line_layout.rs` 639〜641 行目）。そのため、行末と行頭の字形や、改行した行のソフトハイフンが正しくならない
- **小書きの仮名（CJ）:** UAX#14 の既定（LB1）のとおり、行頭に置かない種類（NS、strict）に解決する。Avalonia（`LineBreakEnumerator.cs` 1470〜1503 行目）と同じ。CSS の `line-break: normal` のような仕立ては、小書きの仮名を行頭に置く改行を求める要件か不具合の報告が出たら、行を立てる
- **適合のテスト:** §8.13 の `LineBreakTest.txt` と `GraphemeBreakTest.txt` の全行を、例外なしで通す
- **表の作り方:** 生成器は、`vendor/versions.lock` に書いたバージョンと SHA-256 で UCD を取り、C# の `*.g.cs` を出力する。出力はリポジトリに入れる。表の構造は T1a で測って選んだ。1 文字の値（改行の種類 6 ビット、書記素の種類 4 ビット、拡張絵文字、東アジアの幅、Indic_Conjunct_Break 2 ビット、規則が読む一般カテゴリ 3 ビット）を 32 ビットに詰めると、Unicode 18.0.0 では値が 112 種類しかない。そこで、2 段目に値の表（パレット）の番号を 1 バイトで持つ。2 段の表のブロックの大きさを 16〜1,024 で比べると、128 のときが最も小さく 54,080 バイトだった。32 ビットの値をそのまま持つ表では、最も小さいもので 147,712 バイトだった。1 文字を引く時間は、どの大きさでも 1.1〜1.4 ns だった。表はどれもバイトの列（`ReadOnlySpan<byte>`）で持ち、1 段目と値の表はリトルエンディアンで読む。`ushort` や `uint` の列で持つと、Debug のビルドでは読むたびに配列を作り、割り当て 0 のテストが落ちた（Release では作らない）。ゲートは表を作り直さず、表が持つバージョンが lock と一致することをテストで確かめる
- **折り返し:** 改行の候補のうち、行に収まる最後のものを先頭から詰めて選ぶ（Avalonia の `PerformTextWrapping`、skparagraph の `TextWrapper`）。行末の空白（UAX#14 の SP と、強制改行の文字）は幅に入れず、行の外にはみ出させる（T1b で実装した）。強制改行は、UAX#14 の LB4・LB5 が決めるもの（BK の VT・FF・U+2028・U+2029、CR、LF、NL。CR LF は 1 つの改行）。文字が強制改行で終わるときは、その後に、文字の無い行を 1 つ作る（Issue #1655）。この行の範囲は文字の終わりの長さ 0 で、グリフは無く、幅は 0、高さは改行の文字の run のフォントで決まる。空の文字には作らない。skparagraph（`TextWrapper.cpp` 476〜500 行目）と Avalonia（`TextLayout.cs` 587〜598 行目）も、文字の組み版の中で同じ行を作る。WinUI の TextBlock も同じである（`ParagraphNode.cpp` 497〜515 行目）。欄だけでなく、ふつうの `Text` もこの行の分だけ高くなる（決定、[PR #1656 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1656#issuecomment-7981580412)）。行の上限で切る葉（§4.13）では、隠れたのがこの行だけなら「…」を付けない（決定、[PR #1576 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1576#issuecomment-7995362339)）。隠れる文字が無いからである。skparagraph も、行の上限に達した時はこの行を作らない（`TextWrapper.cpp` の 308 行目が最後に見せる行かを決め、420〜424 行目が、その行で `fHardLineBreak` を false にし、476 行目の条件が成り立たない）。強制改行で終わる行には「…」も付けない（同 398 行目）。1 語が行より広いときは、書記素の境界で切る（Avalonia の `Wrap`、skparagraph はクラスタの境界）。CSS の `overflow-wrap: normal` のように切らずにはみ出す形は採らない。折り返さない形と、行の上限で省略記号を付けて切る形は §4.13（行 T17）
- **強制改行と制御文字の字形（Issue #2079）:** 強制改行の文字と制御文字（Unicode の Cc。タブを含む）は描かない。整形した後、その字形を、その run のフォントの空白（U+0020）の字形に替える。空白は輪郭が無いので、何も描かれない。行の端を整形し直す所（Pass2）でも同じにする。送りは、その run のフォントの空白の送り（字間を足す）にする。CR LF の LF は送り 0 で、対で空白 1 つ分である。強制改行の送りは、上の「折り返し」のとおり行の幅には入れず、行の外にはみ出させる。選んだ改行の帯は、この空白 1 つ分の幅になる（決定、[PR #2096 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/2096#issuecomment-8094479391)）。タブは、タブの位置まで進める形に決まった（同じコメント、Issue #2097）。それが入るまでは空白 1 つ分である。フォントの多くは改行とタブの文字を cmap に持たず（Consolas・Segoe UI・Arial・Yu Gothic・同梱のフォントは LF・VT・FF・NEL・タブのどれも持たない）、HarfBuzz は `.notdef` を返すので、そのままでは四角が描かれていた。skparagraph は、行の末尾の強制改行を描かない（`TextLine.cpp` 227〜262 行目の `paint` が、1194〜1200 行目で `trimmedText` だけを回る）。WinUI は強制改行を字形の無い行末の run にする（`ParagraphTextSource.cpp` 409〜434 行目、`text.cpp` 288〜299 行目の `IsXamlNewline` は LF・VT・FF・CR・NEL・U+2028・U+2029）。GPUI は LF で行を分けてから整形し、LF を整形しない（`text_system.rs` 833〜842 行目）。ほかの強制改行の文字は分けない
- **幅の比べの許容:** 行が幅に収まるかの比べには、1/64 px の許容を入れる。入れるのは、Pass1・Pass2・緊急ブレークの比べと、文字の葉が幅を最大の内容の幅と比べる所（§3.2「文字の葉」）である。Pass1 は行の幅を累積の位置の差で、Pass2 は行の先頭からの和で求めるので、小数の大きさでは最後の桁が違うことがある。T1b のレビューで、自分の最大の幅で折り返すと、いちばん広い行が Pass2 で切られることが分かった（PR #293）。また、余白のある文字の葉に layout から返る幅は、余白を足して引いた値で、行の幅より 1 ulp 小さいことがある。V1a のレビューで、そうした葉が最大の内容の幅で折り返されることが分かった（PR #301）。13 px でカーニングが外れる差は 0.5 px 以上なので、本当に溢れる行は許容の外にある。Pass2 の比べは許容の 2 倍をとる。Pass1 が許容のぎりぎりで受け入れた行を、Pass2 が最後の桁だけ大きく測って切らないためである（PR #301 の再レビュー）
- **内容の幅:** 最小は、改行の候補の間の並びのうち、行末の空白を除いて最も広いもの（skparagraph の `TextWrapper.cpp` 223〜241 行目と同じ）。最大は、強制改行の間の行のうち、行末の空白を除いて最も広いもの。skparagraph は最大に行末の空白を含めるが、CSS では折り返す空白は行末で幅に入らない。並びと行の幅は、Pass1 の送りの累計の差と、端が unsafe-to-break の時（とソフトハイフンで終わる時）に Pass2 が端を整形し直した幅の、広いほうである。Pass1 だけの幅では、切れ目をまたぐカーニングが消えて Pass2 の行が広くなり、その幅で並べた葉の語が緊急ブレークで割れる。Pass2 だけの幅では、逆に Pass1 が収まらない（Issue #2019）。いくつかの並びを詰めた行は、最小の内容の幅で並べると、Pass2 が端を整形し直して、許容差（`ShapingResult.Tolerance`、1/64 px）の内で広くなることがある（Yu Gothic UI の 24 px で 1 フォント単位、0.0117 px）。Pass2 が許容差の 2 倍まで行を切らないのと同じく、Debug の内容の幅の確かめも、文字の葉ではこの 2 倍まで広い行を許す。逆に、最小の内容の幅で並べた行は、Pass1 の幅より狭いことがある。Pass1 の幅が広いほうになる並びでは、Pass2 が端を整形し直すと、切れ目をまたぐカーニングが消えて狭くなるからである（テストの書体の 14 px の URL で、93.1 px の並びが 93.002 px。Issue #2288）。そこで確かめは、狭い側を「Pass2 が並びを 1 つずつ並べた時の、最も広い並び」から許容差の 2 倍を引いた幅まで許す。最小の幅ではどの並びも割れずに 1 行に収まるので、最も広い並びを含む行は、少なくともその幅がある。それより狭い行は、並びが割れたか測り方がずれたことを示すので、確かめは落とす。ほかの葉は 0.01 px のままである
- **折り返しの API（T1b の Grill でオーナーが決定、Issue #288）:** 下の `ShapingResult`・`LineBreakResult`・`LineLayoutResult` は内部の型のままにし、`XylemUI.Text` から Core に `InternalsVisibleTo` で見せる。比べた 3 つ（Flutter の `Paragraph`・`TextPainter`、Avalonia の `TextLayout`、GPUI の `WrappedLineLayout`）はどれも公開だが、使う側（`Text` の部品）が決まる前に公開の約束を作らない。利用者が自分で描く関数（`DrawingContext`）から折り返した文字を使う公開の API は、V1d で `TextLayout` にした（§3.2「描く関数から折り返した文字を使う」）。3 つとも 1 回整形した結果を持ち、幅ごとに折り返しだけをやり直す（skparagraph の `ParagraphImpl.cpp` 153〜155 行目、Avalonia の `TextRunCache.cs` 8〜17 行目、GPUI の `line_layout.rs` 602〜665 行目）。§3.2 の 2 段のキャッシュと同じ形である
- **切ると危ない印:** HarfBuzz の `HB_GLYPH_FLAG_UNSAFE_TO_BREAK` を整形の結果に持ち、Pass2 はこの印で整形し直す範囲を決める。T1b では公開の `ShapedGlyph` に `UnsafeToBreak` を足したが、行 T16 で外した（D3 の Grill、Issue #441。`ShapedGlyph` は 24 → 20 バイト）。内部の `TextShaper.ShapeRange` は、呼び手の印の並びに、前のグリフの続きの位置から印を直接書く（Issue #865 でオーナーが決定）。足りなければ、前の印を残して広げる。`ShapingResult` は各 run の印を `_unsafe` に書かせ、空きのグリフには「切ってよい」を書く。比べた 3 つは、どれもこの印を公開しない（Flutter の `dart:ui` の `GlyphInfo` は、字の境界と範囲だけ、`engine/src/flutter/lib/ui/text.dart` 1242〜1272 行目）。公開の `ShapedGlyph` は描画の入力（`DrawingContext.DrawText`）でもあり、そこでは印に意味が無い。中では既に `LaidGlyph` と `_unsafe` の並びに分けて持つので、内部の型はそれを使う。T16 で、T1b の折り返しの場面を前後で測る。比べた 3 つは、行の境界で整形し直すことにこの印を使わない（Pass2 が無い）。Avalonia（`GlyphInfo.cs` 8〜34 行目）と GPUI（`line_layout.rs` 45〜57 行目）は印を持たない。Skia の `SkShaper` は、自分の折り返し（`ShaperDrivenWrapper::wrap`）で、印のないクラスタの先頭を、整形の結果を使い回せる切れ目として記録するために読む（`modules/skshaper/src/SkShaper_harfbuzz.cpp` 970・1563 行目、skia fae1d2bd）。skparagraph は文を 1 本の行に整形してから自分で折り返すので（`ParagraphImpl.cpp` 681〜697 行目）、この折り返しを通らない
- **ソフトハイフン:** 改行した行の末尾のソフトハイフン（U+00AD）は、既定で描く。描く文字は U+002D（skparagraph の既定の文字と同じ、`ParagraphStyle.h` 166〜167 行目）で、行の末尾のクラスタと同じフォントで整形し直す。行に収まるかの判定にハイフンの幅を入れる。ハイフンを足すと収まらないソフトハイフンは、収まらない候補として扱い、手前の候補（空白や手前のソフトハイフン）を選ぶ。緊急ブレークに入るのは、行に収まる候補が 1 つも無いとき（語が行より広いとき）だけである。改行しなかったソフトハイフン（行の途中、段落の終わり、空白の前）は描かず、幅は 0 である。U+002D のほかの文字（言語によるハイフンの字形、フォントにハイフンの字が無い場合）は、要る理由が出たら行を立てる。skparagraph は既定で描かず、オンにしても判定にハイフンの幅を入れないので、行の幅を超えることがある（`TextLine.cpp` 672〜705 行目）。Avalonia と GPUI は描かない
- **確かめ方:** 適合のテストに加えて、端の場合として、LB4・LB5 の強制改行のそれぞれ、行末の空白、ソフトハイフン（改行した行だけでハイフンが出る）、行より広い語、緊急ブレークの後に Pass2 で溢れる場合、絵文字の ZWJ の並びと異体字セレクタを切らないこと、フォールバックの境界の切り直しを入れる。費用は、改行の候補の列挙の 1 文字の ns と、S8b の日本語の画面の折り返しの時間を測る。定常状態の割り当ては 0

グラフェムクラスタ検出（UAX#29）は、BiDi(UAX#9)・改行(UAX#14)と同様にコアアルゴリズムが相対的に安定しているため、**同じ判断基準で自前実装する**（§4.2の決定を拡張）。.NET の `StringInfo`（`GetNextTextElementLength`）も UAX#29 の拡張グラフェムクラスタを実装しているが、対応する Unicode バージョンが .NET ランタイムのバージョンに従って変わり、§8.13 のバージョン固定と両立しないため本番経路では使わない（テストの比較対象として使うのはよい）。3アルゴリズムとも同一のUnicodeデータ生成パイプライン（`tools/UnicodeTableGen`）を共有する。生成器は Unicode Character Database から C# のソース（`*.g.cs`）を出力し、テーブルは `ReadOnlySpan<byte>` を返す静的プロパティとして実行ファイルのデータ領域に埋め込む（起動時のアロケーションも初期化処理も発生しない）。

**独立パッケージ化:** テキストパイプライン全体を`XylemUI.Text`（独立したアセンブリ / NuGet パッケージ）として切り出す。font fallback・grapheme・BiDi・shaping・line break・cursor movement・selectionは相互依存するため、Unicodeアルゴリズムだけを切り離さない。

```text
src/XylemUI.Text/
    Unicode/      # UAX#9/#14/#29 の生成済みテーブル（tools/UnicodeTableGen の出力）
    Bidi/
    Shaping/      # HarfBuzz P/Invokeラッパー(§4.1)
    Font/         # フォント調達(§4.5)。OS 実装は IFontProvider として Platform 側が提供
    Fallback/
    LineBreak/
    Layout/       # MeasureText本体(§4.3)
    Caret/        # HitTestText等(§4.3)
    Selection/
```

GUIフレームワーク本体（`XylemUI.Core`）はこの`XylemUI.Text`に対する依存として扱う。2 つのパッケージの版は同じにする（§10.4、D3 の Grill）。

Linux の FreeType は、カラーグリフテーブル（COLR/CPAL）をビルド時オプションとして有効化する。Windows と macOS では、色のグリフも OS のラスタライザが描く（絵文字表示、§4.6）。

**S8a（C# 版で検証済み、Issue #44）:** `XylemUI.Text` が HarfBuzz と FreeType を `LibraryImport` で呼ぶ。`Font` はフォントのバイト列をピン留めした配列に 1 回だけ写し、HarfBuzz（`hb_blob_create` の読み取り専用、コピーなし）と FreeType（`FT_New_Memory_Face`）が同じバイト列をその場で読む。OS のフォントのファイルは、写さずに読み取り専用で写像する（`Font.FromFile`、行 F1、§4.5）。HarfBuzz のスケールはフォント単位（units per em）で、描く大きさへの換算は呼び出し側。`TextShaper` は UTF-16 をそのまま `hb_buffer_add_utf16` に渡し、HarfBuzz のバッファと結果の配列を使い回す。テストのフォントで、英字と日本語のグリフ id とアドバンス（GPOS の kern を含む）が fontTools で読んだ値と一致し、欠落文字は glyph 0（`.notdef`、アドバンス 1000）で後続の id は保たれた。クラスタは UTF-16 のオフセット（サロゲートペアは 2 つ進む）。FreeType の構造体の `FT_Long` / `FT_Pos` / `FT_Fixed` は C の `long`（Windows では 32 ビット、Linux / macOS では 64 ビット）なので、`CLong` で書く。ラスタライズはヒンティングなし（`FT_LOAD_NO_HINTING`）で、インクの箱はアウトラインの箱を画素に丸めたものと一致した。UI のテキストのヒンティングは、描画の品質と一緒に行 T4 で決めた（§5.0.3。Issue #54、#157）。`Font` は face の番号を取る（既定 0）。Windows の日本語の既定フォントには `.ttc`（フォントコレクション）のものがあり、§4.5 のフォールバックは OS のフォントを使うため（S8a のレビュー）。破棄した `Font` は、シェーピングでもラスタライズでも `ObjectDisposedException`（HarfBuzz に null の font を渡すとアクセス違反になる）。言語は今は推測（`hb_buffer_guess_segment_properties`、既定はプロセスのロケール）で、漢字の字形を切り替える `locl` などの結果が環境で変わりうるので、S8b で UI の言語を `hb_buffer_set_language` で明示して渡す。NativeAOT・ハードウェアで、フォントを開くのに 0.16 ms、18 グリフの最初のラスタライズを含む 1 回目が 0.37 ms、22 文字の定常状態の更新（シェーピングとアトラスの引き当て）が 1.21 µs

**文字体系での分割（図の D。Issue #2141）:** HarfBuzz は、1 つの run を 1 つの文字体系の規則で組む。1 つのフォントがラテン文字とデーヴァナーガリーの両方を持つと、分けない run ではヒンディー語もラテン文字の規則で組まれ、母音記号の並べ替えも字の結合も起きない。そこで、フォントの run を文字体系（Unicode の Script）の変わる所でも切る。

- **文字体系を持たない字**（空白、数字、句読点、結合文字）は、前の文字の run に入れる。段落の初めにある分は、段落で最初の文字体系に入れる。文字体系を持つ字が無い段落は、前の段落から続ける。
- **括弧**の閉じる側は、開く側と同じ文字体系にする（UAX #24 の 5.1 の勧め）。
- **漢字・ひらがな・カタカナ・注音は、1 つの run にする。** かなを含めばかな、含まなければ漢字として組む。Unicode の値のとおりに分けると、日本語の文は漢字とかなの境目ごとに切れる。Windows の游ゴシック・メイリオ・MS ゴシック・BIZ UDゴシック・Microsoft YaHei の `hani` と `kana` は、GSUB も GPOS も同じ機能と同じ表を指すので（fontTools 4.61.1 で読んだ）、これらでは分けても字は変わらない。
- 書記素の途中では切らない。

**S8b（C# 版で検証済み、Issue #51）:** `TextShaper.Shape` は言語（`TextLanguage`）を必ず取り、`hb_buffer_set_language` で渡す。run の文字体系（上の「文字体系での分割」）も渡し、無い時だけ HarfBuzz に推測させる（推測は設定済みの値を上書きしない）。`TextLanguage.FromTag` は BCP 47 のタグを `hb_language_from_string` で 1 回だけ解釈する。HarfBuzz は解釈した言語をプロセスの終わりまで保持し、同じタグには同じ値を返すので、毎回のシェーピングに費用はかからない。テストのフォントの `locl` は、ラテン文字の既定の言語では数字を、日本語（`JAN`）では引用符を別のグリフに替える。"A1\"" は "ja" で 34 18 349、"en" で 34 356 3 になった。言語を渡さないと "ja" の結果が "en" と同じになる（HarfBuzz の既定は、この環境で日本語にならなかった）。NativeAOT・ハードウェアで、22 文字の定常状態の更新は 1.32〜1.35 µs（3 回）。S8a の 1.21 µs と違い、1 回の更新に `BeginFrame` と言語の設定が入る。

**S8 の範囲（C# 版、S8 の Grill でオーナーが決定）:** S8a / S8b は 1 つのフォント・LTR・1 行のシェーピングと描画（英字・日本語、欠落文字は `.notdef`）に限る。改行（UAX#14 の 2 パス）・グラフェム（UAX#29）・`tools/UnicodeTableGen` は行 T1、BiDi は P03a、フォールバックは F1

**S8（MoonBit 版で検証済み。C# 版で再検証）:** LTR の英字と日本語は HarfBuzz + FreeType + グリフアトラスで GPU に出た。BiDi・UAX#14・DirectWrite フォールバックは未検証。`.notdef` 終端は欠落 codepoint で確認した。

### 4.2 BiDi（右から左の文字、行 P03a、Issue #2131）

アラビア語やヘブライ語の文を、右から左に正しく並べる。英語や数字が混ざった文では、部分ごとに向きが変わる。手順は UAX #9 で、HarfBuzz はこれを責務の外としている（§4.1）。画面の配置の左右の反転は行 P03b、縦書きは行 P03c で扱う。作る順は P03a、P03b、P03c である（決定（[記録 2](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110327528)））。

下の「決定」は、オーナーが 2026-12-26 と 27 に答えたものである（[記録 1](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8099647901)、[記録 2](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110327528)、[記録 3](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110467766)、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）。比べた上流は、WinUI（microsoft-ui-xaml 340ddcdd）、Flutter 3.47.8、Avalonia 12.1.4、Chromium e5605647 である。

- **エンジン（決定、[記録 3](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110467766)）:** UAX #9 を C# で自前に書く。自前、SheenBidi 3.1.0、ICU 79.1 を測った結果と理由は [ADR 0002](../adr/0002-bidi-engine.md) に書いた。FriBidi は外す。LGPL 2.1 の 6 条が、静的にリンクした実行ファイルに、リンクし直せるオブジェクトかソースを付けることを求め、単一のバイナリを配る形（§0）と合わないためである。適合テスト `BidiTest.txt` と `BidiCharacterTest.txt` の全行を通すことが受け入れの条件である（§8.13）

#### 段落の向き（決定）

- **段落:** 強制改行で分ける（UAX #9 の P1）。向きは段落ごとに決める
- **決め方:** 向きを持つ最初の文字に合わせる（P2・P3）。数字や記号だけの段落と、文字の無い段落は、葉の配置の向きに合わせる。配置の向きは、行 P03b9 までは §4.12「書字の向き」の、いちばん近いロケールの向きで、その後はノードの向き（§3.5）である。日本語の画面に届いたアラビア語のメッセージも、句点が文の終わり（左）に来て、正しい順に読める
- **寄せ方は変わらない:** 左右のどちらに寄せるかは、段落の向きでなく、今と同じく配置の向きで決める（§4.12）。日本語の画面のアラビア語の文は、左に寄ったまま、中の並びだけが右から左になる。WinUI も、中身から決めた向きは並びだけに使い、寄せ方を変えない（`TextStore.cpp` 102・174 行目）
- **上流:** WinUI の `TextBlock` は中身から決めるのが既定である（`TextBlock.cpp` 115 行目）。Flutter（`editable_text.dart` 1136〜1151・5132 行目）と Avalonia（`TextBlock.cs` 690 行目）は、部品に付いた向きで決める

```csharp
// 名前空間 XylemUI（名前は決定）
public enum TextReadingOrder : byte { Content, Layout }   // 既定は Content

public static Element ReadingOrder(this Element element, TextReadingOrder value);   // 値の外は ArgumentOutOfRangeException。UI スレッドから呼ぶ
new TextFieldOptions { ReadingOrder = TextReadingOrder.Layout };
textLayout.SetReadingOrder(TextReadingOrder.Layout);     // 描く関数の TextLayout
```

- **`Layout`:** 中身を見ず、配置の向きを段落の向きにする。ファイルのパスや製品番号のように、中身で向きが変わると困る文に使う。WinUI の `TextReadingOrder` の `UseFlowDirection` に当たる
- **コードの行（決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8116412483)）:** コードの欄の行と、文書の表示の中のコードの箱は、中身も画面の言語も見ず、いつも左から右にする。`//` と字下げは必ず左にあり、右から左の語の中だけが右から左に並ぶ。アプリが変える口は無い。VS Code も、右から左の文字を含む行を、右から左と指定された行を除き左から右にする（`viewLine.ts` 184〜187 行目、dc8a5bd8）
- **受け継ぎ（導いた）:** 揃え方（§4.12）と同じである。葉が自分で付けた値、近い容器の値、遠い容器の値、既定の順に決まる
- **入力欄（決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/423#issuecomment-8296765771)）:** `TextFieldOptions.ReadingOrder` を付けない欄（null）は、周りの部品の値に従う。周りに何も付いていなければ、打った中身で決まる。欄ごとに付けた値が勝つ。Flutter の欄も周りの `Directionality` を（3.47.8 の `packages/flutter/lib/src/widgets/editable_text.dart` 5132 行目）、Avalonia の欄も受け継いだ `FlowDirection` を使う（12.1.4 の `src/Avalonia.Base/Visual.cs` 106〜109 行目、`src/Avalonia.Controls/Presenters/TextPresenter.cs` 371 行目）
- **変えた時（導いた）:** 並びが変わると、字の形と行の折り返しも変わりうる。そのため、文字の変化と同じ印を付け、整形からやり直す。配置の向きが変わった時は、整形の結果を捨てて作り直す（向きを `LineBreakCache` の鍵には入れない）

#### 組む流れ

- **飛ばす判定:** 段落の向きが左から右で、右から左の文字も、向きを変える制御文字も無い文は、解析しない。ふつうの英語と日本語の文が払うのは、この判定だけである（1 文字 0.4〜1.0 ns、ADR 0002）
- **run の区切り:** §4.1 の図の F のとおり、フォント、文字体系（Script）、段（level）のどれかが変わる所で HarfBuzz に渡す run を切る。奇数の段の run は、右から左として HarfBuzz に渡す。括弧の形は HarfBuzz が左右を入れ替える
- **持ち方:** 整形の結果は、右から左の run も文字の順で持つ。折り返しは文字の順に送りを足すだけなので、今のまま動く。行が決まってから、行ごとに L1・L2 を行い、グリフを画面の順に並べる。並べ替えの要らない行は何もしない
- **行の端の整形し直し（§4.1 の Pass2）:** 文字の順で行う。並べ替えはその後にする
- **字間と両端揃え（§4.12「両端揃え」）:** 送りを足す所は文字の順で決め、足した幅は並べ替えと一緒に動く
- **「…」（§4.13）:** 段落の向きの段を持たせ、段落の終わりの側に置く（#1105 で決定ずみ）。段落の向きは、上の「決め方」で決めた向きである。つないで 1 行にした文は、1 つの段落として、つなぐ前の最初の段落の向きにする（決定、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）
- **インラインオブジェクト（§4.8）:** U+FFFC として並びに入る。子は、並べ替えた後の空きの場所に置く
- **描く順:** 範囲の色、背景、装飾の線、選択の色は、画面の順で隣り合う同じ見た目ごとに描く。文字の順で隣り合っても、画面で離れれば分けて描く

#### キャレット

- **境目では 1 本（決定）:** 段の違う 2 つの字の間の位置は、画面では 2 か所になる。打った字、またはキーで通った字のすぐ隣に 1 本出す。点を押した時は、押した字の側に出す。Avalonia も、通った字とその側を覚える（`TextPresenter.cs` 844〜880・937〜943 行目）
- **持ち方（導いた）:** 今の `Affinity` で表す。`Upstream` は前の字の隣、`Downstream` は次の字の隣である。前へ進んだ後と打った後は `Upstream`、後ろへ戻った後は `Downstream` にする
- **折り返しの位置（導いた）:** 折り返しの前後のどちらの行に出すかは、今の決まり（§4.9）のままにする。行の端に出す時は、行の読み終わりの端に出す
- **← と →（決定）:** 段落の向きに合わせる。右から左の段落では、← が次の文字、→ が前の文字へ動く。逆向きの語の中では、キャレットは画面でキーと反対に動く。Shift を付けた選択は、いつも 1 文字ずつ伸び縮みする。Avalonia（`TextPresenter.cs` 922〜932 行目）と Chromium（`selection_modifier.cc` 564〜567 行目）も同じである
- **Home と End（決定、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）:** Home は行の読み始め、End は読み終わりへ動く。右から左の段落では、Home が右端になる
- **Ctrl+← と Ctrl+→（決定、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）:** ← と → と同じく、段落の向きに合わせる
- **↑ と ↓（導いた）:** 今と同じく、画面の横の位置を保って次の行へ移る

#### 選択と、ほかの層

- **選択（決定、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）:** 混ざった文を選ぶと、選択の色は画面で 2 つ以上に分かれることがある。コピーする文字は文字の順である。文字の影（§4.8）は選んだ部分のそれぞれを外し、コードの欄も同じに塗る。コードの欄で行末の改行まで選んだ時の改行の幅は、行の右の端に塗る（導いた）
- **ドラッグの位置（導いた）:** 点の下の字を画面の順で探し、その字の半分のどちら側かで位置を決める。行の外の点は、読み始めの側なら行の始め、読み終わりの側なら行の終わりになる
- **リンク（導いた）:** 1 つのリンクが画面で 2 つ以上に分かれる時、当たり判定はそれぞれの部分で行い、a11y の矩形は全部を囲む
- **IME（導いた）:** 候補の窓の位置は、変換中の範囲を囲む矩形から決める
- **読み上げ（§4.4.1）:** 文字は文字の順で渡し、run ごとに向きを書く。UIA の向きの属性（`TextFlowDirections`）は、accesskit_windows 0.35.1 が出さないので、渡らない（`adapters/windows/src/text.rs` の属性の一覧に無い）。コードの欄の行も、向きの変わる所で run を分ける。画面の外の行は組まれていないので、文字だけから向きを決める
- **フォントの代替（Windows、計測）:** DirectWrite に段落の向きは渡さない。`IDWriteFontFallback::MapCharacters` は、`IDWriteTextAnalysisSource` の `GetParagraphReadingDirection` を呼ばなかった（Windows 11 26300 で、4 つの言語の 1〜5 文字の文 118,584 通り。返す向きを左右に変えても、フォント、長さ、倍率は 1 件も変わらない）
- **数字（決定、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）:** 打った数字は、そのままの字で出す。アラビアの数字へは変えない
- **伏せた欄（決定、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）:** パスワードの欄は、中身から向きを決めない。向きを見せると、中身の言語が分かるためである。配置の向きに合わせる
- **文言に差し込む名前や数（決定、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）:** 文に差し込んだ値を、U+2068 と U+2069 で自動で囲う。向きの違う名前が、周りの数や記号の位置を動かさないためである。差し込みだけでできた文は、周りが無いので囲わない（導いた）。どちらも見えない文字で、文言の文字列とコピーした文字に入る。Mozilla の Fluent も既定で囲う（fluent.js 9a925d2a、`resolver.ts` 339〜346 行目）。Unicode の MessageFormat 2 は、囲うのを既定にするよう求める（message-format-wg f7de92a0、`spec/formatting.md` 832〜875 行目）。Flutter と .NET は自動では囲わない
  - **囲う条件（決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8113085855)）:** 囲うと並びが変わり得る値だけを囲う。画面の並びは、いつも囲う時と同じになる。日本語や英語だけのアプリの文字列に、見えない文字は入らない
    - 右から左の言語の文言では、どの値も囲う
    - 左から右の言語の文言では、右から左の文字を含む文字列を囲う。数と日付は、その言語では左から右に書くので、囲わない
    - 文言そのものに右から左の文字がある時（英語の文言に書いたヘブライ語の名前など）は、どの値も囲う（導いた）。囲わないと、「שלום {a}-{b}」の 3 と 5 が 1 つの数の並びになり、順が変わる。生成器がビルド時に文言を見て決める
    - MessageFormat 2 の既定の決まりも、左から右の文に入る左から右の値を囲わない（同じ版の `spec/formatting.md`）
  - **行の中の要素:** `Element` の差し込みは囲わない。1 つの箱で、向きを持たないためである（導いた）
  - **フォントと字間:** 向きの記号のフォントは、制御文字と同じ決まりで決める（§4.5「描かない文字のフォント」。同じ段落の前の文字のフォント、段落の始まりでは次の文字のフォント）。字間も足さない。記号を持つ別のフォントへ替わると、値の前後で文が分かれるためである（導いた）
- **タイ語などの折り返し（決定、[記録 3](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110467766)）:** タイ語、ラオス語、クメール語、ビルマ語は、単語の間に空白が無く、語の区切りに辞書が要る。行 P03a では扱わず、その後の行 T26 で行う（§4.15）

#### 費用と確かめ方

- 英語と日本語だけの画面で、文字を変えた時、折り返し、描く段の時間を main と比べ、見分けられないことを確かめる。アラビア語だけの画面と、混ざった画面の時間も報告する。測った値は [PR #2192](https://github.com/YUKIKEDA/XylemUI/pull/2192)（並べ替えと描画）、[PR #2375](https://github.com/YUKIKEDA/XylemUI/pull/2375)（入力欄）、[PR #2402](https://github.com/YUKIKEDA/XylemUI/pull/2402)（読み上げ）の本文にある
- 割り当ては、変化の無いフレーム、文字の変化、キャレットの移動のどれも 0 である
- 適合テストの 2 つのファイルは、gzip にして `tests/XylemUI.Text.Tests/Unicode` に置く（1,304,461 バイトと 400,178 バイト）。もとは合わせて約 14.8 MB である。CI がダウンロードに頼らないためで、Unicode のライセンスの文を隣に置く
- アラビア語とヘブライ語の文を、段落の向き、折り返し、括弧、数字、「…」、選択、下線のそれぞれで絵にして比べる（§11.1）。フォントは、使う字だけを切り出した Noto Sans をテストに置く
- キャレットは、各段落の全部の位置で、`CaretGeometry` と `HitTestText` が互いに戻ることを確かめる

### 4.3 MeasureText関数（レイアウト層との接続点）

**オフセットの単位（C# 版で確定）:** テキスト上の位置（`TextOffset`、改行位置、選択範囲、IME の範囲）は全て **UTF-16 コード単位のインデックス**で表す。C# の `string` のインデックスと一致し、Windows（IMM32 / TSF / UIA）と macOS（`NSTextInputClient` / NSAccessibility）の API も UTF-16 単位で範囲を受け渡すため、境界で変換が要らない。キャレットや選択の移動は必ずグラフェムクラスタ境界に揃えるので、サロゲートペアの途中を指す位置は外部に出さない。Linux の IBus / AT-SPI は UTF-8 のバイト位置や codepoint 数で受け渡すため、Platform 層で変換する。

**V1a の形（V1a の Grill でオーナーが決定、Issue #296）:** 下の `MeasureText` の静的な関数は作らない。layout が文字の葉を見分けて計測を直接呼び、結果は葉の `LineBreakCache` の項目（`LineBreakResult` と `LineLayoutResult`）に持つ（§3.2「文字の葉」）。下の `TextMeasurement` の欄のうち、行の切れ目とグリフの並びは、この項目が持つ。

```csharp
internal static TextMeasurement MeasureText(ReadOnlySpan<char> text, in TextStyle style, float availableWidth)
{
    // §4.1のパイプライン全体を実行。Signal は読まない。
    // ShapedTextCache/LineBreakCache(§3.2)により
    // テキスト内容が不変なら Pass1 の ShapingResult を再利用し、
    // 幅制約のみ変わった場合は LineBreakResult と Pass2 のみ再計算する。
    ...
}

internal sealed class TextMeasurement
{
    public float Height;
    public required int[] LineBreaks;
    public required GlyphRun[] GlyphRuns;    // 描画用：アトラスUV座標+画面上の矩形
    public required int[] LogicalToVisual;   // BiDi論理順→視覚順（a11y・caret の基礎）
}

public enum Affinity { Upstream, Downstream }

public readonly record struct CaretPosition(
    int TextOffset,     // UTF-16 コード単位
    Affinity Affinity,
    Rect Rect);         // 視覚座標。IME の位置の問い合わせ（§4.7）とキャレット描画が使う

internal static CaretPosition CaretGeometry(TextMeasurement measurement, int textOffset, Affinity affinity)
{
    // 論理オフセット + affinity → 行・x/y。LTR+RTL では同一論理位置に複数候補がありうる。
    ...
}
```

IME の変換中の文字（欄が持つ、§4.7）も、欄が文字の葉に書くので同じ`MeasureText`を通し、都度dirty flagをセットしてInvalidation（§2.4）に乗せる。

**テキスト選択・カーソル位置のヒットテスト**: BiDiテキストでは画面上のX座標を左から右にスキャンしても論理インデックスは単調増加しない。クリック/ドラッグ座標からカーソル位置を求めるには、視覚順グリフ列に対するヒットテストと、視覚順→論理順の逆引きが必要になる。

```csharp
internal static CaretPosition HitTestText(TextMeasurement measurement, int lineIndex, float x)
{
    // 指定行の視覚順グリフ列を左から探索し、xが収まるグリフのバウンディングボックスを特定。
    // LogicalToVisual の逆引きで論理オフセットを求め、グリフの前半/後半で Affinity を決める。
    ...
}
```

文字の終わりの強制改行の後の位置は、§4.1 の文字の無い行の先頭にある。どちらの `Affinity` でも同じで、改行の前の位置だけが前の行の終わりにある（Flutter の `text_painter.dart` 1552〜1590 行目も、改行の後の位置を新しい行の先頭に置く）。

向きの違う字の間の位置と、点から位置を決める規則は、§4.2「キャレット」に書く。

このAPIはテキスト選択・IME の位置の問い合わせ（§4.7 の `ITextInputClient.BoundsOf`）双方から利用する。TextField は、自分の葉の行の上端を 1 回積んで持ち、行を探すときは二分探索にする（§4.9「行の上端」）。リンクの当たり判定（§4.8）も使い、行 T12 で、葉の `LineBreakCache` の確定した結果の上に入れる（D9 の Grill）。`LogicalToVisual` だけでは TextField に足りない。caret geometry（論理位置 ↔ 視覚位置 ↔ 行 ↔ x/y ↔ affinity）が正本である。

行の揃え方（§4.12）は、キャレットの位置と点からの位置の両方に、行の左端のずれ $x_i$ を足す。

### 4.4 a11y読み上げ順序

アクセシビリティツリーの順序には、視覚順・テキスト論理順・UIツリー順・フォーカスナビゲーション順という複数の異なる概念があり、これらは同一ではない。例えば`ラベル→入力欄→ボタン`というUIコンポーネントの並びは、テキストの言語方向とは無関係にUIツリー構造として決まる順序である。

**a11yの基本順序はUiNodeツリー順（§2.5のアリーナにおける`FirstChild`/`NextSibling`の並び）とする。** BiDi論理順は、個々のテキストノード内部でのみ意味を持つ情報として扱い、`TextMeasurement.LogicalToVisual`（§4.3）をそのテキストノードの a11y の節（§4.4.1）に紐づける形にする。UIツリー全体の読み上げ順を決める際にBiDiを持ち出すのは誤りで、テキストノードの中身を読み上げる際にのみ論理順が参照される。

### 4.4.1 AccessibilityInfoのフィールド

Flutter級のa11y対応には「role/label/value」程度では不足するため、次のフィールドを持たせる。

```csharp
public enum SemanticsRole : byte
{
    None, Window, Dialog, Group, Text, Hyperlink, Image, Button, CheckBox, RadioButton, ComboBox, Edit,
    List, ListItem, Menu, MenuBar, MenuItem, Slider, ProgressBar, ScrollViewer, Tab, TabItem, ToolTip, Separator,
    // 行 AX1 で足す（下の「AX1 で足す形」）。既にある値は動かさない
    Navigation, TitleBar, TabPanel, Toolbar, Region, Status, Alert, AlertDialog, Meter, Switch, RadioGroup,
    SpinButton, SearchBox, ScrollBar, MenuItemCheckBox, MenuItemRadio, ListBox, ListBoxItem, Tree, TreeItem, TreeGrid,
    Table, Grid, Row, Cell, GridCell, ColumnHeader, RowHeader, Heading, Disclosure, DateInput, TimeInput, DateTimeInput,
    Log, Feed, Article, Document, Paragraph, Code, Figure, Pane,
    Blockquote,                                     // 行 DV4 で足す（文書の引用）
    RowGroup,                                       // 行 AX9 で足す（表の行の箱）
}

[Flags]
public enum SemanticsStates : ushort
{
    None = 0, Checked = 1, Mixed = 2, Selected = 4, ReadOnly = 8, Required = 16,
    Invalid = 32, Multiselectable = 64, Busy = 128, Modal = 256, Expandable = 512, Expanded = 1024,   // 行 AX1
    Checkable = 2048,   // 行 B1（PR #997 の問い 25 で決定）。§13.1「ボタンの組」の「選べる状態」。行ごとに足さない規則の例外（下の「行の例外」）
    Selectable = 4096,  // Issue #1473 でオーナーが決定。下の「選択できる状態」。行ごとに足さない規則の例外（下の「行の例外」）
}

public enum SemanticsLive : byte { Inherit, Off, Polite, Assertive }              // 行 AX1
public enum SemanticsOrientation : byte { None, Horizontal, Vertical }            // 行 AX1
public enum SemanticsCurrent : byte { None, True, Page, Step, Location, Date, Time }   // 行 B5（Grill の Q17）。行ごとに足さない規則の例外（下の「行の例外」）
public enum SemanticsPopup : byte { None, Menu, ListBox, Tree, Grid, Dialog }         // 行 B2b（Issue #1595 の決定（12））。行ごとに足さない規則の例外（下の「行の例外」）
public enum SemanticsSortDirection : byte { None, Ascending, Descending, Other }   // 行 AX4（下の「AX4 で足す形」。None を持つ形は問い P9）
public enum SemanticsScrollUnit : byte { Item, Page }                               // 行 AX4

// Step と LargeStep は 0 で「無し」。負・NaN・無限大は ArgumentOutOfRangeException（行 AX1）。
// with の式はコンストラクターを通らないので、検査は init アクセサーで行う（Level・PositionInSet・SizeOfSet も同じ）
public readonly record struct SemanticsRange(double Minimum, double Maximum, double Value, double Step = 0, double LargeStep = 0);

public sealed record AccessibilityInfo
{
    public SemanticsRole? Role { get; init; }      // null は部品の既定の役のまま
    public string? Name { get; init; }             // 名前はアプリの Name、labelled-by の相手の文字、部品の名前、子孫の文字のたたみ（区切りを持つノードは子の名前のつなぎ）の順に決める（下の「Windows での折り込み」「行の名前」）
    public string? Description { get; init; }
    public string? Value { get; init; }
    public SemanticsStates States { get; init; }   // Disabled・Focused は疑似状態から読む。ポップアップのアンカーの Expandable・Expanded も疑似状態から読む（下）。部品の States と合わせる（OR）。部品の States を外す（選択肢の Selected を消す）ことはできない（#627 の実装）
    public SemanticsRange? Range { get; init; }    // Slider・ProgressBar・Meter・SpinButton・ScrollBar の値
    public bool Excluded { get; init; }            // true で自分と子孫を a11y の木と名前のたたみから外す（飾り。IC1、下）
    public SemanticsLive Live { get; init; }       // 行 AX1。Inherit は役の既定か、親から継ぐ。名前の無い値は ArgumentOutOfRangeException（行 B5、下の「行の例外」）
    public SemanticsOrientation Orientation { get; init; }  // 行 AX1。None は書かない。名前の無い値は ArgumentOutOfRangeException（行 B5）
    public int Level { get; init; }                // 行 AX1。1 から数える。0 は無し。負は ArgumentOutOfRangeException
    public int PositionInSet { get; init; }        // 行 AX1。1 から数える。0 は無し。項目に付ける
    public int SizeOfSet { get; init; }            // 行 AX1。0 は無し。入れ物に付ける
    public SemanticsCurrent Current { get; init; } // 行 B5。None は書かない。今のページ・段・場所・日・時刻の印。名前の無い値は ArgumentOutOfRangeException（下の「行の例外」）
    public SemanticsPopup Popup { get; init; }     // 行 B2b。None は書かない。ノードが開くポップアップの種類。名前の無い値は ArgumentOutOfRangeException（下の「行の例外」）
    public SemanticsTable? Table { get; init; }     // 行 AX4。表の番号・数・広がり・並び（下）。null は部品の値のまま（問い P11）
    public string? KeyboardShortcut { get; init; } // 行 AX4。null は部品の値（MenuItem(IAction) のキー）のまま。空の文字列は部品の値も書かない（問い P12）
    public char? AccessKey { get; init; }          // 行 AX4。null は部品の値（AccessText の文字）のまま
}

// 行 AX4: 表の値（下の「AX4 で足す形」）。番号・数・広がりは、どれも 0 が無しで、負は ArgumentOutOfRangeException
public sealed record SemanticsTable
{
    public int RowIndex { get; init; }             // 1 から数える。行に付ける
    public int ColumnIndex { get; init; }          // 1 から数える。セルに付ける
    public int RowCount { get; init; }             // 表に付ける
    public int ColumnCount { get; init; }          // 表に付ける
    public int RowSpan { get; init; }              // セルに付ける
    public int ColumnSpan { get; init; }           // セルに付ける
    public SemanticsSortDirection SortDirection { get; init; }  // None は書かない（問い P9）。列の見出しに付ける
}

public static Element Accessible(this Element element, AccessibilityInfo info);
public static Element Accessible(this Element element, IReadOnlySignal<AccessibilityInfo> info);

// 行 AX1: クリックのほかの操作のハンドラ（下の「AX1 で足す形」の「操作」）
public static Element OnIncrement(this Element element, Action handler);
public static Element OnDecrement(this Element element, Action handler);
public static Element OnSetRangeValue(this Element element, Action<double> handler);
public static Element OnExpand(this Element element, Action handler);
public static Element OnCollapse(this Element element, Action handler);

// 行 AX4: スクロールの操作のハンドラ（下の「AX4 で足す形」の「スクロールの操作」）
public static Element OnScrollUp(this Element element, Action<SemanticsScrollUnit> handler);
public static Element OnScrollDown(this Element element, Action<SemanticsScrollUnit> handler);
public static Element OnScrollLeft(this Element element, Action<SemanticsScrollUnit> handler);
public static Element OnScrollRight(this Element element, Action<SemanticsScrollUnit> handler);
public static Element OnSetScrollOffset(this Element element, Action<Vector2> handler);   // 論理の座標の位置

// 行 AX1: 関係（下の「AX1 で足す形」の「関係」）
public static Element LabelledBy(this Element element, Element label);
public static Element DescribedBy(this Element element, Element description);
public static Element ErrorMessage(this Element element, Element message);
public static Element Controls(this Element element, Element controlled);
public static Element ActiveDescendant(this Element element, IReadOnlySignal<Element> descendant);   // default（IsNone）は無し
public static Element ActiveDescendant(this Element element, IReadOnlySignal<int?> childKey);   // 描く関数の子の節（下）

// 行 AX1: 描く関数の子の節（下の「描く関数の節」）
public delegate void AccessibleChildrenFunc(AccessibleChildren children, Rect bounds);
public static Element AccessibleChildren(this Element element, AccessibleChildrenFunc build);
```

`Rect Bounds` と `Focusable` と操作の一覧は持たない。矩形は layout から（描く大きさを持つノードはその大きさから。§5.0「描く大きさ」、行 R14）、フォーカスできるかは `.Focusable()` から、操作はハンドラと部品から求める（下の「P02g で入れる形」と「AX1 で足す形」）。

**v1 の契約:** `AccessibilityInfo` は、付けたノードだけを持つ `UiTree` の表（`NodeHandle` から `AccessibilityInfo` へ、ノードを消すと消える）に置く。`UiNode` は 576 バイトで上限なので、欄を足さない。部品の既定の役は部品が同じ表に書き、アプリの `.Accessible` がその上に重なる（P02g の Grill、Issue #620）。対応する基本 control は Button / Text / TextField / Checkbox / Slider / List（Active のみ、§3.4.2）/ Dialog。merged semantics・decorative node・virtualized item semantics は、ノードの上の情報から作る別の a11y の木が扱う（§11.4）。テキストのノードのリンクの範囲（§4.8）は例外で、行 P02g の a11y の木が、テキストのノードの節の子の節（役は Hyperlink）として出す。範囲ごとの子の節は、1 つの UiNode から作る（D9 の Grill。UIA は AccessKit が出す、P02g の Grill と S10）。

**開閉の状態（P02d4 の Grill、Issue #588）:** 行 P02g は、開閉の状態（UIA の ExpandCollapse の状態）を、ノードの疑似状態 `Open`（§7.3「アンカーの Open」）から読む。a11y の作業そのものは、行 P02d4 では行わない。ポップアップのアンカーでないノード（ツリーの項目、Expander の見出し）の開閉は、行 AX1 で `SemanticsStates.Expandable`・`Expanded` から読む（下の「AX1 で足す形」）。

**a11y の木の形（D3 の Grill、Issue #441）:** 書くのはノードの上（`AccessibilityInfo`）のまま、そこから別の木を作る。役と id の無いノードは落とす。GPUI は、役と id を持つ要素ごとに 1 つの節を作り、毎フレームの prepaint で木を作る（`crates/gpui/src/window/a11y.rs` 55〜56・61・71 行目、1 つの要素が足す合成の子は 67〜80・304〜346 行目）。まとめる印で名前をたたみ、仮想化した並びは数を報告する。これは Flutter の形である（`isMergingSemanticsOfDescendants`、`packages/flutter/lib/src/semantics/semantics.dart` 5916 行目、`scrollChildCount` は 5838 行目）。比べた 3 つは、どれも木とは別の a11y の木を持つ（Flutter の `SemanticsOwner`、`semantics.dart` 4872 行目。Avalonia の `AutomationPeer`、`src/Avalonia.Controls/Control.cs` 442〜457 行目）。作るのは支援技術がつながっている間だけで、つながっていなければ費用は 0 である（Flutter の `ensureSemantics`、`rendering/object.dart` 1390 行目、Avalonia の遅く作る peer）。公開の `AccessibilityInfo` を v1.0 で API を固めた後に変えると破壊的な変更になるので、v1.1 に送らない。行 P02g で UIA の provider と一緒に入れる。

```text
v1: UiTree（§2.5） → ノードの上の AccessibilityInfo → 支援技術がつながっている間に作る a11y の木 → スナップショット → IAccessibilityBridge（§6.2）
```

**P02g で入れる形（P02g の Grill でオーナーが決定、Issue #620。provider の作り方は spike S10 の結果で決め直した、Issue #623）:** Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）と AccessKit（`AccessKit/accesskit-c` の release 0.23.2、Windows の adapter は `accesskit_windows` 0.35.1）を読んで決めた。Flutter のパスは `engine/src/flutter/` と `packages/flutter/lib/src/` から、Avalonia は `src/` から、GPUI は `crates/` から、AccessKit の C の API は release の `include/accesskit.h` から書く。

- **比べた 3 つの Windows での形:** Flutter は、UIA の provider をコンパイルで外し、既定で MSAA の `IAccessible` を返す（`shell/platform/windows/flutter_window.cc` 907〜932 行目、「UIA is currently disabled by default」）。UIA のクライアントは MSAA の代理を通して読む。Avalonia は、UIA を source-generated COM（`[GeneratedComClass]`）で書く（`Windows/Avalonia.Win32.Automation/AutomationNode.cs` 20〜26 行目）。GPUI は、AccessKit（`accesskit_windows` 0.34、zed の `Cargo.toml` 526〜529 行目）に毎フレーム木を全部渡し、UIA の実装と `WM_GETOBJECT` の答えを AccessKit に任せる（`gpui/src/window/a11y.rs` 578〜584 行目、`gpui_windows/src/events.rs` 836〜851 行目）
- **UIA は AccessKit に任せる（S10、Issue #623）:** XylemUI は a11y の木を AccessKit の節（役・名前・状態・矩形・操作）に変え、変わった節だけを `TreeUpdate` で渡す。UIA の provider・パターン・イベント・TextPattern は AccessKit の Windows の adapter が持つ。S10 は、release の静的ライブラリ（x86_64 の MSVC の `accesskit.lib`）が静的 CRT の NativeAOT の `XylemUI.E2E.exe` に警告もエラーも無くリンクでき（依存は bcrypt・ntdll・propsys・runtimeobject・uiautomationcore・userenv・ws2_32 の 7 つ、`accesskit-config.cmake` 24 行目）、実行ファイルが +253 KB で、本物の UIA のクライアントが木を読み、adapter が TextPattern（`adapters/windows/src/node.rs` 1432 行目、`text.rs` 320 行目）と変わった節だけの更新（`accesskit/src/lib.rs` 3198〜3206 行目）を持つことを確かめた。比べた 3 つのうち、Flutter は Windows で UIA を外し、Avalonia の欄は値だけを出す。GPUI の部品が TextPattern を出すかは読んでいない（下の「P02g2 で入れる形」）。手書きの vtable は、パターン・イベント・スレッド・TextPattern を全部書くことになり、Grill の Q1 は「出来合いの Windows のライブラリは無い」という誤った前提で決めていた（PR #621 のレビュー）
- **取り込み方:** release の zip を、版と SHA-256 で `vendor/versions.lock` に固定し、`vendor/build.ps1` が取って確かめ、`vendor/out` に置く。NativeAOT では静的ライブラリを、JIT では、その静的ライブラリからリンクした共有ライブラリ（`accesskit.dll`）を、同じ `DllImport` の宣言から読む（HarfBuzz と同じ形、§9）。ソースからは作らない（Rust のツールチェーンを足さない）。AccessKit は MIT か Apache-2.0。版は、出てから 2 週間たったものを取る（`dependencies.mdc`）ので、0.23.1（2026-09-26）にした。S10 は 0.23.2（2026-11-01）で測った。その 0.23.2 に、2 週間を待たずに上げた（zip の SHA-256 は `c7fa84f8f34fca909f662375737a54f98b17cf9eae51fffd94ab3d9f662e3681`）。0.23.2 は crate を accesskit 0.25.2・accesskit_consumer 0.39.2・accesskit_windows 0.35.2 に上げるだけで、`include/` と `src/` は 0.23.1 と同じである。0.35.2 にはパスワードの欄の中身を出さない直し（上流 #841）が入り、`dependencies.mdc` のセキュリティの直しの例外にあたる（Grill の 7 巡目でオーナーが決定、Issue #913）。zip の `lib/windows/x86_64/msvc/` の静的ライブラリをそのまま取る（`vendor/build.ps1` の `$prebuilt`）。zip の DLL は `VCRUNTIME140.dll` を読み、Visual C++ の再頒布可能パッケージの無い Windows では読み込めないので、`build.ps1` が、同じ関数を出す DLL を静的ライブラリからリンクする（[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2204#issuecomment-8114702037)、Issue #2204）。`build.ps1` は、出す関数の名前が zip の DLL と同じでなければ失敗する。NativeAOT のアプリは `XylemUI.Platform.Windows.targets` を読み込み、静的ライブラリと依存の 7 つをリンクに渡す（#633 の実装）
- **作る時:** 窓を作る時に、AccessKit の Windows の adapter（subclassing しない形、`accesskit_windows_adapter_new`）を作る。窓の `WM_GETOBJECT` を `accesskit_windows_adapter_handle_wm_getobject` に渡し、窓のフォーカスの変化（`WM_SETFOCUS`・`WM_KILLFOCUS`、初期値は `accesskit_windows_adapter_new` の引数）を `accesskit_windows_adapter_update_window_focus_state` に渡して、返ったイベントを `accesskit_windows_queued_events_raise` で出す（subclassing する adapter は自分で行う）。AccessKit が最初の問い合わせで活性化の関数を呼んだ時に、a11y の木を作り始めて全部を渡す。窓が閉じるまで持つ。AccessKit は UIA の問い合わせ（`UiaRootObjectId`）だけでなく、MSAA の窓のクライアント領域の問い合わせ（`OBJID_CLIENT`）でも活性化する（`adapters/windows/src/adapter.rs` の `handle_wm_getobject`）ので、読み上げソフトが無くても、常駐のアプリが表示したばかりの窓に問い合わせれば作る。木の根ができる前（窓を表示してから中身を載せる。§6.0「作る順」）の問い合わせには、用意ができていないと答える（活性化の関数が null を返す）。AccessKit は仮の木を出し、活性化の関数をもう呼ばず、次の `update_if_active` で丸ごとの木を受け取る。窓は根を作った後にそれを渡す。そのあとの `WM_GETOBJECT` も、AccessKit に答えさせる前に、頼まれたままの木を丸ごと渡す。木を作る途中で例外が出た時も、頼まれたものとして覚え、次の `WM_GETOBJECT` で渡す。更新を作る途中で例外が出た時は、AccessKit がどちらの状態でも受け取れる、木の情報と窓の節だけの更新を返し、次の受け渡しで丸ごとの木を渡し直す。AccessKit は受け取れない更新で Rust の側から落ちる（#633 の実装）。それまでは何も作らず、費用は 0 である。Flutter は MSAA か UIA の問い合わせで semantics を有効にし、止めない（`flutter_window.cc` 898〜904 行目）。Avalonia も最初の `WM_GETOBJECT` で peer を作る（`Windows/Avalonia.Win32/WindowImpl.AppWndProc.cs` 931〜937 行目）。GPUI は同じ adapter の関数を呼び、借りを返してから答えを返す（`events.rs` 846〜848 行目。答えの中から `WM_GETOBJECT` がまた来ることがあるため）
- **読み上げソフトが無くても、イベントの費用はかかる（Issue #1769 で測った）:** 窓の木は、Windows 自身の部品が送る `WM_GETOBJECT` でも作られる。木ができた後、AccessKit の adapter は、変わった節ごとに UIA のイベントを出す（accesskit_windows 0.35.1 の `adapters/windows/src/adapter.rs` 643〜668 行目、`QueuedEvents::raise`）。出す前に、購読しているクライアントがいるかを調べない。調べたとしても、調べる関数の `UiaClientsAreListening` は、計測の道具しか入っていない Windows 11 の PC でも、窓を開いた 18 回すべてで true を返した。Windows 自身の部品が、何かのイベントを購読しているためである。そのため、文字の葉 10,000 個の名前が 1 フレームで全部変わる窓（行 M1b の `app --texts` の C キー）では、a11y の段が i7-1065G7 で 287〜305 ms、i5-13400F で 249 ms（20de4585e の版、窓の C キー 50 回の中央値。[#2053 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2053#issuecomment-8090326107)）かかり、フレームの約 7 割になる（i7-1065G7 の値は 30 フレームの中央値で、e2c946c92 の版と、それに #2000 と #2053 を足した版。[#1769 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1769#issuecomment-8099381994)）。変えずに送った節は 0 個で、10,000 個とも名前が本当に変わっていた。費用の大部分は、節を作ることではなく、イベントを出す呼び出しである（名前が 1 つ変わる更新で、イベントを出すと約 25 µs 増える）。AccessKit は adapter に `IRawElementProviderAdviseEvents` を持たないので、XylemUI の側からは、購読されているイベントを知ることができない。直す道は、購読されているイベントだけを出すよう上流に頼むことである（行 Q10、Issue #2063）。WinUI は購読の数を数え（microsoft-ui-xaml の `dxaml/xcp/win/shared/UIAWindow.cpp` 1271 行目からの `CUIAWindow::AdviseEventAdded` と `AdviseEventRemoved`）、イベントを出す前に `UiaClientsAreListening()` と、そのイベントの購読の数を見る（同じファイルの 1576 行目から）
- **スレッド:** 活性化の関数は窓のスレッド（UI スレッド）で呼ばれる。操作の関数（Click など）は、UI スレッドで呼ばれるとは限らない（accesskit_windows 0.35.1 の `adapters/windows/src/adapter.rs` 413〜414 行目。UIA の呼び出しのスレッドで同期に呼ぶ）。`NativeHandleTable` は UI スレッドだけのもので鍵を持たないので、操作の関数は表を引かない。要求のポインタを、窓の HWND への `PostMessage`（`WM_APP` の番号）で UI スレッドへ送り、窓の手続きが配ってから `accesskit_action_request_free` で解放する。adapter に渡す利用者のデータは HWND である。窓を壊す前に、窓のキューに残った自分のメッセージを読み出して解放する（`PeekMessage` の `PM_REMOVE`）（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。鍵つきの共有のキューに積む案は、窓ごとの順を Windows のメッセージの順に任せられず、鍵が要るので採らない
- **a11y の木:** 役を持つノード（部品の既定の役か `.Accessible` の役）ごとに 1 つの節を作る。親は、役を持つ最も近い祖先の節である。役の無いノードは落とし、その子は親の節につく（GPUI の `a11y.rs` 429〜440 行目と同じ）。ただし、役が無くてもフォーカスを取れるノード（`.Focusable()`）は Group の節にする。フォーカスが a11y の木に無いノードにあると、AccessKit には根のフォーカスとして渡り、窓はもうフォーカスを持つのでイベントが出ず、読み上げソフトは何も言わない（Todo の `SelectionArea` で Narrator が最初の Tab を読まなかった）。Avalonia の `SelectableTextBlock` はフォーカスを取り（`SelectableTextBlock.cs` 52 行目）、自分の peer を持つ。Flutter の `SelectableRegion` は Tab で止まるが、`includeSemantics: false` で semantics を持たない（`widgets/selectable_region.dart` 446・1995〜1996 行目）。`.Accessible` で役を None にしたノードは、フォーカスを取っても落とす（P02g の実装の 3 つ目の PR でオーナーが決定、Issue #641）。`Hidden` の部分木は載せない。根は窓（Window、名前は窓の題）で、開いているポップアップの根は、主の木の後に奥から順に根の子にする（§12.5 の `Find` と同じ順）。行 P10 で別ウィンドウに出すポップアップも、持ち主の窓のこの木に入れ、ポップアップの HWND には adapter を作らない（Grill の 8 巡目でオーナーが決定、Issue #914。§6.0.1「ポップアップの窓の a11y」）。持ち主のある窓（行 MW1）は、自分の木と adapter を持つ。順は木の前順（§4.4）
- **テーマの部品の情報（Issue #2527）:** テーマ（`XylemUI.Theme.Fluent`）が部品に足す役・状態・名前・説明などは、部品の情報として、プリミティブの情報の上、アプリの `.Accessible` の下に置く。アプリの情報が空けた値はテーマの情報が埋め、テーマの情報が空けた値はプリミティブの情報が埋める（下の「受ける値」と同じ重ね方）。プリミティブが自分の情報を書き直しても（トグルボタンが回った時）、テーマの情報は残る。前はテーマが `.Accessible` で書いていたので、アプリの情報に置き換わった。アプリが Skeleton に名前を付けると、役 ProgressBar と状態 Busy が消えた
- **モーダルの後ろ（Issue #1747 でオーナーが決定）:** 去り始めていない一番上のモーダルのポップアップが開いている間、その後ろを支援技術に見せない。去り始めたら、元の番号の節で見せる（後ろのフォーカスが戻るのもこの時である）。操作は、見せている物も含めて後ろには届かない（§7.2 の `IsModal`）。モーダルが重なった時に見えるのは、一番上のモーダルと、そこから開いたポップアップである
  - **例外 1、窓のボタン:** 自前のタイトルバーの最小化・最大化・閉じるのボタン（`WindowControlArea` の印）は、見せて、押せる。OS のタイトルバーの窓では、モーダルの間も OS のボタンが読めて、ポインタも背景を越えて押せる（§6.0.2 の「モーダルのポップアップ」）のにそろえる。題名の棒のほかの物は見せない
  - **例外 2、後ろの知らせ:** モーダルの後ろにあるポップアップの根の節が `Live` を持てば（Toast、TeachingTip）、文を見せ、出た時に読み上げる。中の操作する物（クリックを受ける節と、フォーカスを取る節）は、モーダルが去り始めるまで見せない。背景を透かして見える知らせを、読み上げの利用者にも同じ時に届けるためである。主の木の中のライブリージョン（欄の誤りの文、InfoBar）には当てない
  - **渡し方:** Core の木は、隠す節も今までどおり持って直し、`AccessibilityTree.IsHidden` で見えるかを答える。Windows の adapter には、窓の中身を 1 つの入れ物の節（GenericContainer。UIA には出ない）に入れて渡し、隠す時はその節に `hidden` を付ける。中身の節を渡し直さないので、費用は中身の大きさによらない。窓のボタンは、その間だけ窓の節の直の子として渡す。窓の子の 1 つずつに `hidden` を付けないのは、adapter が、自分に付いた `hidden` の取れたライブリージョンを読み直すためである（accesskit_windows 0.35.1 の `adapters/windows/src/adapter.rs` 313〜326 行目）。後ろのポップアップでは、知らせでない根と、操作する節の 1 つずつに `hidden` を付ける。下の節は、上の節の `hidden` で隠れる（accesskit_consumer の `src/filters.rs` の `common_filter`）ので、自分には付けない。付ける節は間にある節によらず決まるので、モーダルが開くか去り始めた時に、ポップアップの根と操作する節だけを渡し直せば、間に変わった文も戻る。モーダルの間と、去り始めた時の更新で、`AccessibleOwner` の節が別の親へ動いたら、その節の下の操作する節も渡し直す（#1851）。印は、節がどのポップアップの中にあるかで決まるからである。`hidden` の取れたライブリージョンを読み直すので、後ろの Toast のボタンは、モーダルが閉じて見える時に、Toast の `Live` を継いで名前が読まれる。文は読み直さない
  - 上流: Flutter は、背景の `ModalBarrier` が先に描いた物を semantics の木から外す（3.47.8 の `widgets/modal_barrier.dart` 264〜268 行目、`widgets/basic.dart` 8034〜8046 行目の `BlockSemantics`）。Fluent v9 は、モーダルの外を `aria-hidden` にし、知らせの要素だけを外せる（`react-tabster/src/hooks/useDangerousNeverHidden.ts`、`useModalAttributes.ts` 38〜43 行目）
- **名前のたたみ:** 中身の文字から名前を作る役（Button・CheckBox・RadioButton・ComboBox・Hyperlink・ListItem・MenuItem・TabItem・ToolTip・Text）を持ち、名前の無いノードは、役の無い子孫の文字の葉の文字を、前順に空白 1 つでつないで名前にする。ボタンの中の「OK」がボタンの名前になる。その役の下の文字の葉は、自分の節にならない。入れ物の役（Window・Dialog・Group・List・Menu・MenuBar・ScrollViewer・Tab）は名前を作らず、下の文字の葉はそれぞれ Text の節になる（ダイアログの名前がダイアログの文字の全部にならない）。中身を値として持つ役（Edit・Image・Slider・ProgressBar・Separator）は子の節を持たない（#627 の実装）。ただし行 P02g2 から、Edit は子に文字の run の節を持つ（下の「P02g2 で入れる形」）。Flutter はボタンの子をまとめ（`isMergingSemanticsOfDescendants`）、Avalonia は Content の文字列を名前にする。GPUI は `aria_label` を明示する。行 AX1 で足す役の、名前をたたむか・子の節を持つかは、下の「AX1 で足す形」の役の表に書く。labelled-by の相手がある時は、部品の名前とたたみより先に相手の文字を名前にする（同じ所の「Windows での折り込み」）
- **選択の箱の値（Issue #1660。この形は提案で、オーナーの確認待ち。決定した分は下に分けて書く）:** 役 ComboBox で状態 `Editable` を持たないノード（Select・Cascader・ツリーから選ぶ Select の箱と、アプリが役 ComboBox を付けた箱）は、中身の文字を、名前か値のどちらか一方に出す。名前がほかに無ければ、たたんだ文字が名前になり、値は持たない。同じ文字を 2 回読ませないためである。アプリの名前・labelled-by の相手の文字・部品の名前のどれかがあれば、それを名前にし、中身の文字を値にする。アプリか部品が値を与えた時は、その値が勝つ。値は AccessKit の値の文字として渡り、UIA の Value のパターンになる（`adapters/windows/src/node.rs` 592〜597 行目）。文字は木を書く時に作り、前と同じなら前の文字列を使うので、値が変わらない更新は割り当てない。それまでは、名前を付けた箱の選んだ値がどこにも出ず、NVDA は「カラー モデル コンボボックス」とだけ読んだ（PR #1632）。上流: Avalonia の ComboBox は、選んだ項目の名前を Value のパターンで出す（12.1.4 の `ComboBoxAutomationPeer.cs` の `IValueProvider.Value`）。Fluent v9 の Dropdown は、選んだ値を役 combobox のボタンの中身に置く（`useDropdown.tsx` 82 行目）。WinUI は打てない ComboBox に Value のパターンを付けず、選んだ項目を Selection で出す（`ComboBoxAutomationPeer_Partial.cpp` の `GetPatternCore`）。AccessKit で選んだ項目を Selection に出すには、閉じた箱の下にも項目の節が要るので、値で出す
  - 決定（2026-12-23 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1660#issuecomment-7981946778 ）: 何も選んでいない時は、箱に見えている placeholder の文字を、選んだ値と同じ所（名前があれば値、無ければ名前）に出す。Fluent v9 の Dropdown と同じで、placeholder がボタンの中身になる（同じ 82 行目の `baseState.value || props.placeholder`）。WinUI は placeholder を HelpText に出す（同じファイルの 219〜244 行目の `GetHelpTextCore`）。この形は採らない。補足を読まない設定の人には、何も出ないからである
  - 決定（2026-12-23 にオーナーが推奨のとおりに決定、https://github.com/YUKIKEDA/XylemUI/issues/1660#issuecomment-7983954943 ）: 検索を使う TreeSelect は、フォーカスのある検索の欄（役 ComboBox で状態 `Editable`）の名前に、選んである項目を足す（「場所 東京」）。欄の値は、打った文字のままである。何も選んでいなければ、名前はラベルだけになる。Fluent v9 の複数選択の見本（`ComboboxMultiselect.stories.tsx` 31 行目の `aria-labelledby`）と同じ形である
  - 提案（Issue #1660、オーナーの確認待ち）: TreeSelect は、箱に出ている文字でなく、選んである節の `textOf` の文字を部品の情報（内部の `AccessibilityInfo.Chosen`）で渡す。複数なら箱のタグの順に空白でつなぎ、`MaxTags` を超えた分は箱と同じ「+3」にする。アプリが `Label` やタグに絵を使っても読まれ、検索の文字を打っていて箱に値が出ていない間も名前が変わらない。検索を使わない箱も、この文字を名前か値に使う
- **行の名前（Issue #1460）:** 部品は、ノードに子の名前をつなぐ区切りを渡せる（`UiTree.SetAccessibilityNameSeparator`。ノードを解放すると外れる）。区切りを持つノードは、アプリの名前、labelled-by の相手の文字、部品の名前のどれも無い時、子の節の名前を子の順に区切りでつなぎ、名前の無い子と空の名前の子を飛ばして名前にする。どの子にも名前が無ければ名前を持たない。Table の行が使う（§13.1「Table」の「行の名前」。WinUI の TableView の行の名前の決め方）。つなぐのは更新の作業の後で、その更新が書いたか作った子の名前がそろってからである。つなぎ直すのは、その更新で区切りを持つノード自身を書いた時と、その子の節を書いたか作った時（子の名前と子の並びが変わりうる時）、子の節がほかの節へ移った時だけである。つないだ名前は節のバッファーに写すので、名前が変わっても変わらなくても文字列を作らない（下の「Windows での折り込み」の「名前のバッファー」）。名前が変わると、関係でそのノードを指す節を書き直す（`Write` の名前の変化と同じ）。関係の節を書き直した後に、その節が区切りを持つノードの子だと分かった時は、そのノードを次の更新で書き直す（関係の名前が回り続けないための、関係の書き直しと同じ決まり）
- **外すノード（IC1 の Grill の Q9、Issue #720）:** `AccessibilityInfo.Excluded` が true のノードは、自分も子孫も節にならず、祖先の名前のたたみにも文字を出さない。フォーカスを取れる子孫も節にならない。飾りの中にフォーカスを取れるノードを置くのは誤りで、Debug のビルドでは、そこへフォーカスが移ると不変条件の失敗にする。Release のビルドでは、外していない最も近い祖先の節に焦点を伝える（AccessKit に伝える焦点の節が無くならないように）。飾りの画像・アイコン・区切りに付ける。`label` 無しの `Icon`（§5.0.4）が付ける。付けないと、ボタンの中のアイコンの私用領域の文字が、ボタンの名前に入る。Flutter は `Icon` の字形を `ExcludeSemantics` で包み（3.47.8 の `packages/flutter/lib/src/widgets/icon.dart` 347〜350 行目）、Avalonia は `AutomationProperties.AccessibilityView` を `Raw` にして Control と Content の木から外す（12.1.4 の `src/Avalonia.Controls/Automation/AutomationProperties.cs` 10〜31・57 行目）
- **直し方:** ノードの `AccessibilityInfo`・名前になる文字・a11y の状態になる疑似状態（Disabled・Focused・Open）・子の並び・`Hidden`・矩形が変わったら、そのノードに a11y の印（`DirtyFlags.Semantics`、§2.4 の `ChangeKind.A11yLabel`）を付ける（木が無い間は付けない）。印は 3 種類ある。節があるかどうかが変わりうる変化には、ノードの印を付ける。`Invalidation.Invalidate` と `MarkDirty` の入口で、変化が layout・文字・a11y の段に及ぶ時（木の構造・`Hidden`・大きさ・文字はどれかを通る。文字の葉の中身の変化は、道を印さない速い道を通るので `Invalidate` の側で付ける）、layout の矩形の変化（`OnRectChanged`）、`.Accessible` と部品の情報、`SetFocusable`（役の無いノードの節があるかが変わる）と、まだ節の無いノードへの `AccessibleChildren`（役の無いノードは描く関数で Group の節になる。行 AX3 の PR #919 のレビュー）で付け、開いているポップアップの根の並びの変化は a11y の段が窓の根を印す。見た目だけの変化（ホバーの色）は印を付けない。印を付けると、親の側の節を書き直し、そのノードの部分の子の並びと矩形を求め直すからである。自分の節の中だけが変わる変化には、自分だけの印を付ける。疑似状態の Disabled・Focused・Open の変化、Click のハンドラを足すか外すこと、文字の欄の値の signal の登録、ポップアップのアンカーの登録、スクロールの位置の変化がこれに当たる。木が無い間は、どれも bool を 1 つ見るだけで、`AccessibilityTree` の物も作らない。子の並びだけが変わる変化には、子の並びの印を付ける。子を足す・外す・消す（`AppendChild`・`InsertAfter`・`DetachAfter`・`DetachChildren`・`Remove`）と、仮想化した並びの行の出入り（`MarkMaterialized`）がこれに当たる。子のスタイルの変化（`SetStyle`）は、子自身のノードの印が親の側の節まで直すので、親には layout の印だけを付け、a11y の印は付けない。ノードに節があるかどうかは、役・情報・`Hidden`・フォーカスを取れるか・仮想化の主かで決まり、子の並びでは変わらないので、子の節を持つ節（そのノード自身の節、無ければ祖先の節）だけを直せば足りる。ノードの印のように親の側の節まで直すと、役の無い箱の下の仮想化した並びで行が 1 つ入れ替わるたびに窓の節を直し、窓の子を全部集め直して矩形を求め直すので、a11y の段が木の全体の節の数に比例した（行 AX3、Issue #902）。仮想化の主を外す（`SetVirtualHost`）と箱の役は List でなくなるが、仮想化した並びの箱は必ずスクロールするので ScrollViewer の節として残り、節があるかは変わらない。役の変化は、行を外す時の子の並びの印が直す箱自身の節に書かれる。a11y の段は、ノードの印ごとに、そのノード自身の節があればそれを直し、上の最も近い節（ノードに節があれば親の側の、無ければノードの側の最も近い節。owner と呼ぶ）では、子の並びのうち、そのノードの部分木から出る部分だけを集め直す（行 Q23、Issue #1236）。ノードの印の変化（役・情報・`Hidden`・除外・フォーカスを取れるか・矩形・文字）は、そのノードの部分木から出る owner の子しか変えないからである。部分の根は印のノードで、部分が空かどうかは、印のノードから owner のノードまで上がる道で決める。道の途中が隠れている・除外されている・仮想化した並びの範囲の外でフォーカスも持たない時は、部分を空にする。前の部分（部分の根の下で、最初に節を持つノードの節。隠れた部分木の中も見る。この更新で消える節があるからである）と今の部分（`Collect` と同じ規則で集める）が同じなら、その子の矩形だけを書き直し、owner の下の残りは辿らない。違えば、owner の子の並びのその範囲だけを差し替える（残る節はそのまま、無くなった節は消し、新しい節を作る）。同じ owner の部分の開始が、ほかの部分の開始の部分木の中にある時は、その部分を取らない。外の部分が、その部分木を集め直すからである。全部作り直す owner の部分は読まない。同じ更新で、先の印で全部作り直すと決まった owner には、後の印の部分を積みもしない（窓の大きさが変わると、窓の根と、その下で矩形の動いたノードがすべて印される）。窓の大きさが変わると、矩形の動いたノードがすべて印され、役の無い箱が入れ子になっていれば、それぞれの部分が自分の部分木を歩き直す（PR #1265 のレビュー、`docs/benchmarks/q23-a11y-part.md` の「矩形が動く変化」）。多くのノードが一度に動く relayout では、部分の道は owner を全部作り直すより長い。役の無い窓の下で 100 行が 1 px 動く `form --a11y-tree` の relayout（`plain_toggle_`）で、a11y の段は 1 回 29.2 µs から 32.0 µs になる。印ごとに部分を積み、部分の開始の重なりを確かめ、前の子を owner の子の並びと比べる分である（`docs/benchmarks/q23-a11y-part.md` の「5 回目」）。部分が多い owner を全部作り直す道に切り替えるしきい値は置かず、この費用を受け入れる（[PR #1265 のオーナーの決定](https://github.com/YUKIKEDA/XylemUI/pull/1265#issuecomment-7664348331)。`main` を取り込んだ head の 6 回目の数字で、2026-12-19 に[オーナーが確かめ直した](https://github.com/YUKIKEDA/XylemUI/pull/1265#issuecomment-7857608799)）。1 打の文字の変化は 25 µs から 3 µs になり、relayout の差は 1〜3 µs（約 5〜10 %）である。しきい値は、場面ごとに最適な値の無い調整の数になる。Flutter 3.47.8 も、印の付いた子だけを直す（下の段落）。前の部分が空の時は、部分の根より後で最初に owner の子の節を持つノードを前順に探し、その前に入れる（隠れた部分木の中も見る。そこで見つかる節はこの更新で消えるので、その前に入れても残る節の順は同じである）。前の部分の節は、`Collect` が前順に集めたので、owner の子の並びで続いている。前の部分の節の親は owner である。道の上に owner のほかの節が無いからである。owner 自身は書き直す（名前・状態・スクロールの範囲など、自分の値だけ）。次の時は、部分を使わず、今までどおり owner を全部作り直す: owner の役が中身から名前を取る（名前のたたみが中身を全部歩く）か、子を持たない役の時、道の上に仮想化した並びの入れ子の行（行は並びの関数が置く）がある時、道が owner に届かない時（ポップアップの中身。窓の子は木の子の後にポップアップの子が来る）、ポップアップを開いた窓の並びの終わりに入れる時。道の途中に、役を持つノードや節を持つノードは来ない。owner は印を読んだ時に最も近い節なので、道の途中で役を持つのは、この更新で役を得たか、隠れ・除外から出たノードだけである（並びの範囲に入った行は、並びの子の並びの印で owner を全部作り直す）。その変化はそのノード自身を印すので、その部分の開始が下の開始を含み、下の部分は取らない（PR #1265 の再レビューの変異。前は道の上の役のノードまで部分の根を上げ、道の上の、同じ更新で作った節で部分を止めていたが、どちらも外しても結果が変わらなかった）。子の並びの印も、今までどおり owner を全部作り直す。Show・For で、ノードが別の箱へ移ることがあり、木の今の形からは前の並びとの対応が取れないからである。役の無い大きな窓でこれを部分に限るかは、行 Q28 で測ってから決める（[#1236 の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1236) でオーナーが決定、Issue #1257）。前は、ノードの印ごとに owner を全部作り直していたので、owner の下の役の無いノードを全部辿って子の並びを比べ、owner の子全部の矩形を求め直した。行 B9 の場面 `form --a11y-tree` では、行・列・`Field` に役が無いので owner は窓の根で、文字の葉の文字が変わる 1 打の a11y の段が 22〜25 µs かかった（`docs/benchmarks/b9-form.md`。直した後の値は `docs/benchmarks/q23-a11y-part.md`）。Flutter 3.47.8 も同じ考え方である。`markNeedsUpdate` は、変わった RenderObject から semantics の境界までの道の parentData だけを消し（`packages/flutter/lib/src/rendering/object.dart` 6476〜6546 行目、道を消すのは 6498〜6503 行目）、境界の `updateChildren`（5805 行目〜）は直下の子ごとに `_didUpdateParentData` を呼ぶ。parentData が同じ子はすぐ戻り（6088〜6096 行目）、前の `_children` を連結する（5895〜5898 行目）。矩形は印の付いた子だけ求め直す（`_updateChildGeometry(onlyDirtyChildren: true)`、6114〜6129 行目）。Flutter は境界の子の並びを毎回連結し直すが、XylemUI は部分が同じなら並びに触らない。Avalonia 12.1.4 は、どのコントロールもピアを持ち、ピアの子は視覚の子そのものなので、平らにする歩きが無い。子を読み直すのは、視覚の子の集まりが変わった時と子の `IsVisible` が変わった時だけで（`src/Avalonia.Controls/Automation/Peers/ControlAutomationPeer.cs` 80〜99・283・287〜294 行目）、矩形の変化はそのピアの property-changed だけである（同 295〜302 行目）。GPUI（zed v1.25.3）は、毎フレーム prepaint で木を全部作って送り（`crates/gpui/src/window/a11y.rs` 45〜65 行目）、子の並びを直す仕組みは無い。子の並びの印は、役を持つ最も近いノードの節だけを直す。自分だけの印は、そのノードの節があればそれだけを直す。行 AX1 で、操作のハンドラを足すか外すこと、active-descendant の Signal の変化、関係の相手の節の出入りと名前の変化（関係を持つ側に付ける）を、自分だけの印に足す（下の「AX1 で足す形」）。直す節は上から順に直し、直した節の子の節の矩形を書き直す（#627 の実装）。フレームの layout の段の後、描画の段の前に、a11y の段が印のある節だけを AccessKit の節に作り直して 1 つの `TreeUpdate` で渡し、AccessKit が積んだイベントを出す（`accesskit_windows_queued_events_raise`、§2.10）。AccessKit の `transform`（`accesskit_node_set_transform`）は、その節の子孫だけでなく自分の `bounds` にも掛かる（accesskit 0.25.1 の `accesskit/src/lib.rs` 2509〜2533 行目）。そこで各節は、親の節の座標での自分の原点への平行移動を `transform` に、自分の座標での矩形を `bounds` に書く。スクロールする箱は、平行移動にスクロールのずれ（`ChildOffset`）を足し、`bounds` からずれを引く。窓の節は DPI の倍率を `transform` に書き、AccessKit が求める物理ピクセルにする。親が動いても子の節は直さず、スクロールで直すのはその箱の節 1 つである（#633 の実装）。Flutter も印の付いた節だけを送る（`packages/flutter/lib/src/semantics/semantics.dart` 4975〜5068 行目）。GPUI は毎フレーム全部を送る
- **別のものを指すようになった節:** 部品は、ノードの節を新しい id で作り直させられる（内部の `UiTree.RenewAccessibility`）。次の更新で、古い節とその下を消し、親の子の並びの同じ位置に新しい節を作る。カレンダーのセルが別の日を見せる時と、DatePicker と TimePicker の列の行が別の項目に替わる時（§3.4「行を使い回す列」）に使う。名前を変えるだけでは、AccessKit が名前の変化（`node_updated`）をフォーカスの移動（`focus_moved`）より先に知らせる（`accesskit_consumer/src/tree.rs` 645〜649・672 行目）。そのため、フォーカスのあったセルが新しい日付で先に読まれた。WinUI の CalendarView の項目は日付ごとに作られ（`CalendarViewGeneratorHost.cpp` 240〜253・292 行目）、Flutter の日のセルは日付をキーに持つ（`calendar_date_picker.dart` 1150〜1153 行目）。決定（[PR #1456 のオーナーのコメント](https://github.com/YUKIKEDA/XylemUI/pull/1456#issuecomment-7869643677)、案 A）: UI のノードは位置ごとに残し、a11y の節だけを日付ごとにする。状態か言語だけが変わったセルは、節を残して名前を変える
- **隠したノードの節（Issue #1279。2026-12-25 にオーナーが推奨の「隠した分を使い回す」を選んで決定、[Issue #1279 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1279#issuecomment-8068728833)）:** 節を消す時、その UI のノードが生きていれば（隠した・役が無くなった・`.Visibility` や状態の間だけ見せる見た目で隠れた時）、節を木から外し、UI のノードごとに持っておく（`AccessibilityTree` の `_hidden`）。ノードがまた節を持つ時は、持っておいた節を新しい id で作り直す（`AccessibilityNode.Renew`）。節は作った時と同じ値に戻すが、物は使い回す。子と関係の並びは空にし、組んだ名前のバッファーには名前なしの印を入れ、追加の値の物（`AccessibilityNodeMore`）は既定の値に戻して、その中の並びを空にする。文字の欄の文字の連なり（`AccessibilityTextRuns`）は、入れ物と連なりの節を持ったまま、それぞれに新しい id を振って `Added` を出す。中身は文字のものなので、欄の更新が今の文字と比べ、変わった所だけを書き直す。id の決まりは変えない。戻った節は新しい id を持ち、`Added` を出し、古い id は隠した時に `Removed` を出す。UI のノードを解放すると、持っておいた節を捨てる（`UiTree` の解放の道が `ForgetHidden` を呼ぶ）。そのため、木がある窓で出し入れを繰り返すフレームも、割り当ては 0 になる（§11.3 の Zero-Alloc。前は戻った節ごとに `AccessibilityNode` の 288 B を割り当てた）。0 にならないのは 2 つで、描く関数が足す節（`Synthetic`）と、行を入れ子にした一覧の行の節（`InOutline`）である。どちらも、戻った時に作り直す（0 にするかは [Issue #1923](https://github.com/YUKIKEDA/XylemUI/issues/1923)）。前者は描く関数がフレームごとに鍵で節を作り直す道、後者は一覧が行の番号を配り直す道を通るからである。費用は、隠している間も持つ分で、隠したノード 1 つにつき、節の 288 B（x64 の JIT の Release）、その節が持つ子の並びの配列、名前のバッファー、追加の値の物、文字の連なりと、辞書の 1 項目の 32 B である。前は、これらを隠した時に捨てていた
- **開閉できるアンカー:** ポップアップ（`PopupBlock`）を開くアンカーは、ツールチップと D&D の像のポップアップと、行 PP1 のフォーカスを取らない種類（§7.3「ポップアップの 3 つの種類」の「a11y」）を除き、開閉できる節として木に書く。閉じている間も Expanded が false と読める（#627 の実装）。行 PP1 の候補の一覧の種類のアンカー（欄）は、開閉できる節に書く。自分の開閉の状態を持つ節に付けたコンテキストメニューも除く（ドッキングの、畳んだ道具の名前のボタン。行 DK3。作り手の選択: メニューの状態を書くと、滑り出ているかが読めず、Expand が道具でなくメニューを開く）
- **プレースホルダー:** 文字の欄の `TextFieldOptions.Placeholder` を `accesskit_node_set_placeholder` で渡す。AccessKit は、欄が空の間だけ UIA の HelpText に出す（accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 1313 行目、accesskit_consumer の `placeholder_should_be_exposed_on_empty_text_input`）。Flutter は `hintText` を semantics の hint に入れる。プレースホルダーは欄を作る時の設定から決まり、アプリは変えられないので、節を直すかどうかの比べには入れない（P02g の実装の 3 つ目の PR でオーナーが決定、Issue #641）
- **Text の名前:** AccessKit は Label（Text の節）の名前を label ではなく value から読む（accesskit_consumer 0.39.1 の `accesskit_consumer/src/node.rs` 744〜746 行目、accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 404〜413 行目）。そこで Text の節は名前を value にも書く。label だけでは、Narrator が文字を読まなかった（Issue #641）
- **状態と操作:** Disabled は `accesskit_node_set_disabled`、Focused は `TreeUpdate` のフォーカス、Open は `accesskit_node_set_expanded`、`.Focusable()` は Focus の操作、`SemanticsStates.Checked`・`Mixed` は `accesskit_node_set_toggled` にする。AccessKit の adapter は、節の役と操作からパターンを決める
  - 選ばれていない時の toggled: 今のコードは、CheckBox・RadioButton・Switch・MenuItemCheckBox・MenuItemRadio の役では、Checked が無くても toggled を false で書く。ほかの役では、Checked か Mixed がある時だけ書く（`src/XylemUI.Platform.Windows/Win32Accessibility.cs` 714〜734 行目）。行 B1 で、役 Button の ToggleButton のために、`SemanticsStates.Checkable` を持つ節でも toggled を false で書くと決めた（PR #997 の問い 25。§13.1「ボタンの組」の「選べる状態」）
  - Focus の操作: フォーカスを取れるノード（`.Focusable()`）。UIA の SetFocus で `FocusManager.Focus` を呼ぶ。AccessKit は Focus の操作を持つ節を IsKeyboardFocusable にする（accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 538〜540・1129〜1131 行目）（Issue #637）
  - Click の操作: 自分に泡立ちの Click のハンドラを持つノード（`OnClick`、ボタン、メニューの項目、Select の選択肢）。Click は、キーでボタンを押す時と同じ経路（`WindowInput.ClickFromKey`、Click を泡立ちで配る）で配る。時刻は窓の時計（`Win32Window.Time`）から取り、ポインタとキーの入力と同じ時計でクリックの間隔を測る（PR #642 のレビュー）。泡立ちの Click のハンドラを足すか外すと、節を直す。Invoke・Toggle・SelectionItem の選択は、AccessKit が Click にする（`adapters/windows/src/node.rs` 952〜954・980〜1000 行目）（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）
  - SetValue の操作: 文字の欄（Edit）は中身を置き換える。読み取り専用か Disabled の欄では受けず（adapter が拒むのは Disabled だけ、accesskit_windows 0.35.1 の `adapters/windows/src/node.rs` 939 行目）、利用者の編集として文字の全体を置き換える。1 行の欄は最初の行だけを残し、formatter（`MaxLength` を含む）を通し、元に戻す 1 回分にする（キャレットは末尾に動く。行 B9 の実装の 2 つ目の問い 4 で決定、[Issue #1151 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646393623)。§13.1「a11y の SetValue」。前は、アプリが書いた時と同じく Undo を忘れていた）。欄の `ReadOnly` は節の状態（`accesskit_node_set_read_only`）にする。パスワードの欄にも効き、値は出さない（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。行 AX1 で足す SearchBox・DateInput・TimeInput・DateTimeInput も、Edit と同じく文字の SetValue を受け、読み取り専用か Disabled なら受けない（PR #881 のレビューの後、Issue #878 の Grill でオーナーが決定。今の `Win32Accessibility.Perform` は `SemanticsRole.Edit` だけで受ける）。`Value` だけを持つノードは読むだけ
  - SetValue・Expand・Collapse は、節の操作として宣言しない。AccessKit の Windows の adapter は、この 3 つを節の宣言を見ずに送り（同 956〜978・1349〜1353 行目）、宣言を外しても変異が落ちなかった。宣言を読む macOS と Linux の adapter の行（P06・P04）で足す（PR #642 のレビュー）。行 AX1 で足す Increment と Decrement も同じで、宣言は P06・P04 で足す（下の「AX1 で足す形」の「操作」）
  - `Range` を持つノードは、値と範囲を節に書く。P02g では値を書く操作を持たなかった。行 AX1 で、値を書く操作をハンドラで受ける（下の「AX1 で足す形」の「操作」）
  - Expand と Collapse の操作: ポップアップのアンカー（`.Popup`、Select、子のメニューを持つメニューの項目）。`PopupBlock` がアンカーの表に自分を登録し、Expand は開く Signal に true を書き、Collapse は `Dismiss` を呼ぶ（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。AccessKit は `is_expanded` を持つ節に ExpandCollapse を出す（accesskit_consumer 0.39.1 の `accesskit_consumer/src/node.rs` 661〜668 行目）。アンカーでないノードは、行 AX1 の `OnExpand`・`OnCollapse` で受ける
  - 選択: Select の選択肢と `Selected` を付けた ListItem は、選ばれたかを節に書き、選ぶ操作は Click を配る。UIA の Selection と SelectionItem は、選べる子を持つ入れ物の役（`ListBox`・`ComboBox`・`Menu` など）にしか付かず、`List` には付かない（同 938〜955 行目）。そこで、Select のポップアップの一覧は `ListBox`、選択肢は `ListBoxOption` にする。仮想化した並びは `List` のまま（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。P02g では、部品が内部の状態（`AccessibilityStates.SelectableList`）で渡し、公開の `SemanticsRole` は変えなかった。行 AX1 で `SemanticsRole.ListBox`・`ListBoxItem` を公開の役にし、Select はこの 2 つを既定の役にする。内部の状態 `SelectableList` と、親を見て `ListItem` を `ListBoxOption` に変える対応は消す（Grill の 5 巡目でオーナーが決定、Issue #872）
  - スクロールする箱は、スクロールの位置と最大（`accesskit_node_set_scroll_y`・`_max` と x）を書く。accesskit_windows 0.35.1 には UIA の Scroll のパターンが無く、スクロールの操作は UIA から届かない。スクロールの操作（ScrollUp・ScrollDown・ScrollLeft・ScrollRight・SetScrollOffset）とその受け手は、上流を待たずに行 AX4 で木に書く（下の「AX4 で足す形」）。Windows で届くのは、行 AX2 で上流に Scroll のパターンが入ってからである（Grill の 7 巡目でオーナーが決定、Issue #912）。同梱の macOS と Linux（atspi-common）の adapter もスクロールの操作を送らない（下の「AX4 で足す形」の「前提の訂正」）。スクロールする箱は `clips_children` を書き、AccessKit は箱の矩形の外の節を木から外す（隣の 1 つとフォーカスを持つ節は残す、accesskit_consumer 0.39.1 の `accesskit_consumer/src/filters.rs` 17〜19・65〜88 行目）。すべての節は ScrollIntoView の操作（UIA の ScrollItem）を持ち、見える所まで動かす。任意のノードを見える所まで動かす口を Core に置き（§7「Bring into view」、今はフォーカスのあるノードだけ）、仮想化した行は `ScrollToIndex(Nearest)` で動かす（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）
  - 文字の欄の TextPattern（キャレットと選択）は、AccessKit の形の文字の run（`TextRun` の節と文字の長さ）を欄が渡すことで出る。その形と作り方は、下の「P02g2 で入れる形」に書く。P02g では、欄の中身を値として出す。値は、a11y の段が節を直す時に欄の文字の signal から読む。文字が変わると欄の中の文字の葉に印が付き、その節が直る。打鍵ごとに情報を作らない（#627 の実装。打鍵ごとに情報を作る形では、`input` の文字の欄の入力の段が 0.6 µs から 0.7〜0.8 µs になった）
- **部品の既定の役:** ボタン Button、文字の欄 Edit（AccessKit の `TextInput`）、ラベルと文字の葉 Text（ほかの節の名前にたたまれない時だけ節になる）、リンクの範囲 Hyperlink（§4.8、テキストのノードの子の節）、メニュー Menu、メニューバー MenuBar、メニューの項目 MenuItem、Select ComboBox とその一覧 ListBox と選択肢 ListBoxItem（行 AX1 から。P02g では一覧 List と選択肢 ListItem で、AccessKit には `ListBox`・`ListBoxOption` として渡していた）、Tooltip ToolTip、ダイアログ Dialog（行 B7 で、モーダルのダイアログと Drawer は Dialog と状態 `Modal`、メッセージと確認のダイアログは AlertDialog と `Modal`、Flyout と Popconfirm は `Modal` の無い Dialog にする。名前は `Primitive.DialogTitle` の題から labelled-by、説明は `DialogDescription` の本文から described-by で付け、題が無ければ行 LC4 の「Dialog」「Alert」（`dialogLabel`・`alertDialogLabel`）を名前にする。ただし題の無い Flyout と Popconfirm は、開いたアンカーから labelled-by で名前を取り、アンカーにも名前が無い時だけ「Dialog」にする（[PR #1443 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1443#issuecomment-7866329251)）。§13.1「ダイアログとフライアウトの組」の a11y の表、行 B7 の Grill の 1 巡目の 10 と A2（[Issue #1065 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1065#issuecomment-7437500290)））、スクロールする箱 ScrollViewer、仮想化した並び List とその行 ListItem。`SemanticsRole` から AccessKit の役（accesskit-c 0.23.2 が使う accesskit 0.25.2 の `Role`。0.25.1 と同じ）への対応は次のとおりで、括弧の中は accesskit_windows 0.35.1 が UIA に出す制御の種類である（0.35.2 でも同じ行）（`adapters/windows/src/node.rs` 65〜211 行、#627 の実装）
  - Window → `Window`、Dialog → `Dialog`（Window）、Group → `Group`、ScrollViewer → `ScrollView`（Pane）、Separator → `Splitter`（Separator）
  - Text → `Label`（Text）、Hyperlink → `Link`、Image → `Image`
  - Button → `Button`、CheckBox → `CheckBox`、RadioButton → `RadioButton`、ComboBox → `ComboBox`、Slider → `Slider`、ProgressBar → `ProgressIndicator`（ProgressBar）
  - Edit → `TextInput`（Edit）。複数行の欄は `MultilineTextInput`、パスワードの欄は `PasswordInput` にする。どちらも同じ Edit で出る。欄の種類は、部品が内部の状態（`AccessibilityStates.Multiline`・`Password`）として節に書く（#633 の実装）。パスワードの欄は、部品が値を書かない。アプリが `AccessibilityInfo.Value` で値を与えた時は、AccessKit が UIA に出す値を伏せる。同じ文字だけの値（伏せ字）はそのまま出し、ほかは文字の数だけ `•`（U+2022）にする（accesskit_consumer 0.39.2 の `write_password_value`、上流 #841。0.23.1 までは与えた値がそのまま出た。Issue #913）。ただし AccessKit は、欄の run が伏せ字だけか空なら、値をそのまま出す。run を持つ欄（行 P02g2）のために、`Win32Accessibility` が同じ規則で先に伏せて渡す。アプリが値を与えない時は、AccessKit が run の伏せ字を値として出す（空の欄は空の値）
  - List → `List`、ListItem → `ListItem`。Select の一覧と選択肢は、行 AX1 から公開の役 ListBox・ListBoxItem で `ListBox`・`ListBoxOption` にする。UIA の制御の種類は同じ List と ListItem だが、UIA の Selection はこちらにしか付かない（「選択」、Issue #637）
  - 行 AX1 で足す役の対応は、下の「AX1 で足す形」の役の表に書く
  - Menu → `Menu`、MenuBar → `MenuBar`、MenuItem → `MenuItem`、Tab → `TabList`（Tab）、TabItem → `Tab`（TabItem）、ToolTip → `Tooltip`
- **id:** AccessKit の節の id（64 ビット、`AccessibilityNodeId`）は、節を作るたびに 1 つずつ増える番号で、同じ番号を 2 度使わないので、ノードの場所を使い回しても重ならない（#627 の実装。ノードの番号と世代を詰める形は、世代が 64 ビットで詰めきれない）。Avalonia は `GetHashCode()` から RuntimeId を作る（`AutomationNode.cs` 64 行目）。UIA の AutomationId は `.TestId` を `accesskit_node_set_author_id` に渡し、テストと UIA の自動テストが同じ名前で探せる。ノードが消えたら、その節を親の子から外す `TreeUpdate` を渡す
- **イベント:** AccessKit は、前の木との違いから UIA のイベント（フォーカス、プロパティの変化、ダイアログの開閉、選択、文字、ライブリージョン）を出し、変わらない節には出さない。構造の変化のイベント（`UIA_StructureChangedEventId`）は出さず、クライアントが子を読み直す（accesskit_windows 0.35.1 の `adapters/windows/src/adapter.rs`）。フォーカスのイベントは、窓がキーボードのフォーカスを持つ間だけ出る（`update_window_focus_state`）。イベントを出すのは、聞いているクライアントが無くても、変わった節のある受け渡し 1 回で約 25 µs かかる。accesskit-c には、イベントを出さずに捨てる関数が無い（#633 の計測、`docs/benchmarks/p02g.md`）。聞き手が無い時に出さないようにするのは行 Q10 で、upstream に提案する。`TreeUpdate` は木が有効な間だけ渡す（`accesskit_windows_adapter_update_if_active`）
- **仮想化した並び（§3.4.2）:** a11y の木には Active の行だけを載せる。行は ListItem で、番号と項目の数から PositionInSet と SizeOfSet（`accesskit_node_set_position_in_set`・`set_size_of_set`）を書く。行の ScrollIntoView は `ScrollToIndex(Nearest)` で動かす。回る列（DatePicker と TimePicker）の行では動かさない（§3.4「行を使い回す列」、Issue #1934）。PositionInSet は 0 から数えて行に、SizeOfSet は項目の数を並びの節に書く（AccessKit は SizeOfSet を親から読む、`adapters/windows/src/node.rs` 682〜693 行目）。並びの節の役は、部品が書かなければ List である。表・列のあるツリー・編集できる表の並びの節は、部品が RowGroup と書く（§13.1「表」の「行の箱の役」、行 AX9）。項目の数は `IVirtualHost` から読む。範囲の外に持った行のうち、フォーカスのある行と、一覧が `VirtualOptions.KeptIndex` で持つ行（列の表示の道筋の行。§13.1「列をまたぐ a11y の入れ子」）だけを木に載せる（キャプチャ・ドラッグ・KeepAlive で持った行は載せない）。AccessKit は IsOffscreen を出さない（同 `properties!` に無い）。範囲の外に持った行は、並びの箱の `clips_children` の外でもフォーカスを持つので木に残る（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。フォーカスが a11y の木に無いノードに残る状態は作らない
- **Platform との境:** Core は a11y の木（節は Core の型で、`UiNode` ではない）を持ち、変わった節を `IAccessibilityBridge`（§6）に渡す。Platform.Windows の実装が、それを AccessKit の節に変えて adapter に渡す（Invariant 10: Platform は Core の型を変えない）。操作は、UI のキューから Core の a11y の木の口を通して、入力と同じ経路で配る。macOS と Linux の adapter（AccessKit の `accesskit_macos`・`accesskit_unix`）を使うかは、行 P06 と P04 で決める
- **確かめ方:**
  - Core: 木の形（役の無いノードを落とす、子が親の節につく、`Hidden`、ポップアップの順）、名前のたたみ、状態の読み取り、印の付いた節だけを渡すこと（印の無い節は渡さない）、木の無い間は印を付けないこと、仮想化した並びの Active の行と位置
  - `XylemUI.Testing`: 役と名前で探す口（§12.5）
  - Platform: 本物の UIA のクライアント（UIAutomationClient、S10 と同じ）が窓の木を読み、役・名前・状態・矩形・パターンが合い、フォーカスとプロパティの変化のイベントが届く（実装の 2 つ目の PR）。Invoke と Toggle と Expand が働く（3 つ目）
  - 実機: ナレーターで、Todo のサンプルのボタン・欄・一覧・メニュー・ダイアログが読み上げられ、操作できることを、実装の 3 つ目の PR の CI が通った後にオーナーが確かめる
  - 割り当て 0: 木の無い窓のフレームは今と同じ。木がある窓の、変化の無いフレームも割り当て 0（AccessKit の節は AccessKit が持つ）
  - 大きさ: 実行ファイルの増え方を、実装の 2 つ目の PR で測って記録する（S10 の最小の使い方で +253 KB）。`XylemUI.E2E.exe` は 5,762,560 バイトから 6,032,384 バイト（+263 KB）になった（#633、`docs/benchmarks/p02g.md`）
  - PR は、`AccessibilityInfo` の API・a11y の木・部品の既定の役・Testing の口（1 つ目）、AccessKit の取り込み・Windows の adapter・節への変換（2 つ目）、操作・仮想化した並び・リンクの範囲の節（3 つ目）に分ける。2 つ目と 3 つ目は、読むだけの木と操作を分けてレビューを小さくするために分けた（Issue #633）

**P02g2 で入れる形（文字の範囲。P02g2 の Grill。問い 1・9・12 はオーナーが決定、[Issue #1594 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7958486358)。問い 3〜6・10・11・14 は 1 つずつ聞き直して決定、[Issue #1594 の 2 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7959241210)）:** 欄と文字の葉は、AccessKit の形の文字の run（`TextRun` の節）を子に持ち、UIA の TextPattern で、キャレットの位置、選択、1 文字・1 単語・1 行ずつの文字を読み上げソフトに渡す。オーナーが決めたのは問い 1・3〜6・9〜14 である（問い 13 は [Issue #1594 の 3 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7959372246)）。問いにしていない細部は、「提案（オーナーの確認待ち）」と書く。問い 2・7・8（run の切り方、run の id、スクロールの出し方）は内部の作りなので、spike の数字で決めた（下の「run の形」）。

- **AccessKit の形:**
  - 欄（`TextInput`・`MultilineTextInput`・`PasswordInput`）か、Label・Document・Terminal の役の節に、`TextRun` の子孫が 1 つでもあれば、TextPattern が出る（`accesskit_consumer/src/text.rs` 1402〜1406 行目）。run でない子は飛ばされ、その子孫はたどられる（同 932〜938 行目）。
  - run が持つものは、value（UTF-8）、`character_lengths`（1 文字の UTF-8 のバイト数）、`word_starts`（単語の始まりの文字の番号）、任意の `character_positions`・`character_widths`（`accesskit/src/lib.rs` 2334〜2424 行目）である。長さと番号は u8 なので、1 つの run は最大 255 文字、1 文字は最大 255 バイトになる（同 1671 行目）。
  - 強い改行は、run の末尾の `"\n"` として 1 文字に数える。行末のキャレットは、その改行の上に置く（同 2343〜2348 行目）。
  - 行は、run の境と、run の `previous_on_line`・`next_on_line` でたどられる（`text.rs` 59〜68・115〜131 行目）。
  - 選択は、欄の節の `text_selection` に書く（anchor と focus。どちらも run の id と、その中の文字の番号。`lib.rs` 771〜794 行目）。Windows の adapter は、`text_selection` が前と違う時だけ TextSelectionChanged を出す（`adapters/windows/src/node.rs` 761〜770 行目）。run が変わった時は、先に TextChanged を出す（`adapter.rs` 53〜85 行目）。
- **比べたもの:**
  - WinUI: TextBox は windowless の RichEdit の provider を、Jupiter の provider を通さずに UIA のクライアントへ渡す（`WindowLessSiteHost.cpp` 261〜264 行目、`TextBoxBase.cpp` 4211〜4220・4230〜4236 行目）。その先の振る舞い（文書のどこまでを出すか、変換中の文字、読み取り専用の時）は、公開されていない msftedit の中にあり、確かめていない。`TextBlock` と `RichTextBlock` も TextPattern を出す（`TextBlockAutomationPeer_Partial.cpp` 66〜68 行目、`RichTextBlockAutomationPeer_Partial.cpp` 65〜69 行目）。
  - Flutter 3.47.8: 伏せた欄の値は、伏せ字を UTF-16 の長さの数だけ並べたものになる（`rendering/editable.dart` の `obscuringCharacter * plainText.length`）。選択が有効なら、読み取り専用でも `textSelection` を出す。選択を変える口（`onSetSelection`）は、フォーカスのある時だけ出し、読み取り専用でも出す。文字を書く口（`onSetText`）は、フォーカスがあって読み取り専用でない時だけ出す。Windows では UIA を外している（上の「比べた 3 つの Windows での形」）。
  - Avalonia 12.1.4: `TextBoxAutomationPeer` は `IValueProvider` だけを持つ（`Avalonia.Controls/Automation/Peers/TextBoxAutomationPeer.cs` 6 行目）。UIA のパターンの対応表に Text は無い（`Windows/Avalonia.Win32.Automation/AutomationNode.cs` 89 行目から）。
  - GPUI（zed v1.25.3）: 手元で読めたのは gpui の crate だけで、その中で `TextRun` を作るのは、案内の例（`gpui/src/_accessibility.rs` 223〜266 行目）だけである。例は `a11y_synthetic_children` で run を 1 つ作り、文字ごとの UTF-8 の長さを書き、キャレットを `text_selection` に書く。zed の部品（設定の画面の入力欄など）がこの形を使うかは、読んでいない。
- **付ける対象（問い 1）:** 入力欄と、すべての文字の葉に付ける。入力欄を先に作る。文字の葉は、下の「文字の葉の費用」を測ってから続け、費用が大きければオーナーにもう一度聞く。比べたものでは、WinUI が文字だけの `TextBlock` にも付け、AccessKit も Label と Document を受ける。Avalonia の欄は値だけを出す。GPUI の部品が付けるかは、読んでいない（上の「比べたもの」）。
- **名前にたたまれる文字の葉（オーナーが決定、[Issue #1594 の 4 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7959463204)）:** Button・ListItem・MenuItem など、中身の文字から名前を作る役の下の文字の葉は、今も自分の節を持たない（上の「名前のたたみ」）。AccessKit が文字の範囲を出すのは、入力欄と Label・Document・Terminal の役の節だけである（`text.rs` 1402〜1406 行目）。そのため、Button の節に run を足しても TextPattern は出ない。たたまれる葉には run を付けず、文字はこれまでどおり役の名前として読ませる。「すべての文字の葉」は、自分の Text（Label）の節を持つ葉を指す。
- **文字の葉の費用の見積もり（コードを読んだもの。測ってはいない）:** Text の節 1 つにつき、見た目の行の数だけ TextRun の節が増える。1 行の葉なら節の数が 2 倍になる。AccessKit の側に載るのは、1 文字あたり約 9 B（長さ 1、単語の始まり約 0.2、位置と幅 8）と UTF-8 の文字である。20 文字の葉 3,000 個（6 万文字）なら、約 0.7 MB を GC の外に持つ。これに、AccessKit の節 1 つあたりの持ち分が加わる（測る）。木を作るのは支援技術がつないだ時だけなので、つないでいない窓の費用は増えない。
- **1 文字（問い 3）:** `character_lengths` の 1 文字は、欄のキャレットが 1 回で進む単位（書記素のまとまり）にする。絵文字も 1 文字になる。AccessKit は、1 文字を「選べる最小の単位」とし、文字から求めない（`lib.rs` 2337〜2340 行目）。255 バイトを超えるまとまりは、コードポイントの境で分け、分けた字が 255 を超える時は、まとまりの途中でも次の run に続けて `next_on_line` でつなぐ（提案（オーナーの確認待ち））。AccessKit は 1 字の長さと字の番号を u8 で持つ（`accesskit/src/lib.rs` 1671 行目）ので、どこかで分けることは避けられず、アプリが選ぶものでもない。そのようなまとまりは、ふつうの文章には出てこない。
- **単語（問い 4）:** `word_starts` は、欄の Ctrl+←・Ctrl+→（§4.9「キーの命令」）と同じ規則で求める。AccessKit は、欄の動きと合わないと利用者に予想外の結果になる、としている（`lib.rs` 2357〜2384 行目）。
- **位置と幅（問い 5）:** `character_positions`・`character_widths` を、整形の結果から書く。書かないと、拡大鏡がキャレットを追えず、読み上げの強調も出ない（`lib.rs` 2389〜2424 行目）。文字の向き（`text_direction`）も書く。向きが無いと、AccessKit は、位置と幅があっても、文字の範囲の箱を空で返し、点の下の文字も求めない（`text.rs` 761〜766・957〜962 行目、Issue #2002）。欄の節に左から右と書いて run が引き継ぎ（同 980〜986 行目）、右から左の run だけが自分の向きを書く。
- **長い文章（問い 6）:** 見えていない行も含めて、全部の行の run を出す。AccessKit の文書の範囲は、木にある run だけから作られる（`text.rs` 1416〜1431 行目）。そのため、見えている行だけを出すと、全文を読む命令が途中で切れる。
- **パスワードの欄（問い 9）:** run の value に、欄が画面に描くのと同じ伏せ字（●、U+25CF。§13.1「伏せ字」）を書き、キャレットと選択も出す。本当の文字は run にも値にも出さない。部品が文字を見せている間も同じで、run は伏せ字のまま、文字の位置と幅も出さない（幅から文字が分かるため）。入れ物と run の箱は、文字の葉の箱ではなく欄の箱にし、欄の節のスクロールの位置と範囲は 0 にする。葉は中身の幅まで広がり、欄は打った文字の幅だけ横に動くので、どちらも 1 文字ずつの幅を伝えてしまうためである。幅を決めずに横並び（`Row`）に置いた欄は、見せている文字に合わせて欄そのものの幅が変わるので、欄と親の箱には幅が残る。画面に見える配置なので、そのまま出す（提案（オーナーの確認待ち））。WinUI の PasswordBox も、コードを読む限り、伸ばさない配置で幅が無ければ文字の幅を取る（`TextBoxView.cpp` 1673〜1692 行目、`TextBoxBase.cpp` 4681〜4692 行目）。Flutter の欄は、与えられた幅いっぱいに広がり（`rendering/editable.dart` 2412〜2414 行目と `widgets/editable_text.dart` 857 行目の `forceLine`）、幅の上限が無い時は例外にする（`material/input_decorator.dart` 965 行目）。AccessKit は run の文字を伏せない（accesskit_consumer 0.39.1 と accesskit_windows 0.35.1。`PasswordInput` は UIA の IsPassword になるだけ、`node.rs` 727〜728・1324 行目）ので、欄が伏せ字を書く。伏せ字は、キャレットの単位（書記素のまとまり）ごとに 1 つ置く。Flutter は UTF-16 の長さの数だけ並べるが、XylemUI では run の文字の番号とキャレットの位置を同じ単位で数えるため、その数え方はとらない（提案（オーナーの確認待ち））。伏せた欄の `word_starts` は空にする。単語の境を渡すと、伏せた文字の区切りが分かってしまうためである（提案（オーナーの確認待ち））。WinUI の PasswordBox が何を返すかは、確かめていない。
- **変換中の文字（問い 10）:** IME で変換中の文字は、画面に描いているとおりに run に含め、キャレットは変換の中の位置に置く（§4.7）。
- **読み取り専用の欄（問い 11）:** 読み取り専用でも、run と選択を出す。外からの選択の受け方は、問い 12 のとおり。
- **外からの選択（問い 12）:** 読み上げソフトの Select（AccessKit の `Action::SetTextSelection`、`text.rs` 594〜603 行目）は、欄にフォーカスがある時だけ受け、欄の選択をその範囲にする。読み取り専用の欄でも受ける。フォーカスが無い欄への要求は、何もしない。これは Flutter の `onSetSelection` と同じ形である。選択は編集ではないので、欄の文字は変わらない。範囲を見えるところまで動かす要求は、AccessKit では別の `ScrollIntoView`（`text.rs` 616〜630 行目）で届くので、Select の時には動かさない（提案（オーナーの確認待ち））。届いた時は、その run を欄の中で見える所まで動かし（最小の動き。§7「Bring into view」と同じ）、欄そのものも見える所まで動かす（Issue #2085）。選択は変えない。run（1 行、または 255 文字ごと）が欄より長い時は始まり（右から左に読む run では右の端）を見せ、run が欄を埋めている間は動かさない（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2085#issuecomment-8116960501)）。AccessKit は範囲の端の run だけを知らせるので、run の中のどの文字かは分からない。パスワードの欄は、黒丸の位置を渡していないので動かさない。複数の選択は AccessKit が受けない（同 606〜609 行目）。
- **空の欄（問い 13。オーナーが決定、[Issue #1594 の 3 つ目の記録](https://github.com/YUKIKEDA/XylemUI/issues/1594#issuecomment-7959372246)）:** 空の run を 1 つ出し、キャレットを先頭（0）に置く。run が 1 つも無いと TextPattern が出ず（`text.rs` 1402〜1406 行目）、文書の始まりも求められない（同 1416〜1431 行目）。
- **欄の読み上げ:** 欄が文字の範囲を出すと、NVDA は、フォーカスの来た欄を値ではなく最初の行（選択があれば選択した文字）で読む。空の欄は、役と状態の後に「ブランク」（英語は "blank"）と読まれる。NVDA の決まりで、範囲を出すほかのアプリの欄でも同じになる（NVDA 2026.3.2 の `source/speech/speech.py` の `getObjectSpeech` と `getTextInfoSpeech`）。プレースホルダーは UIA の HelpText で届き、NVDA は説明として「ブランク」の前に読む。AccessKit は、欄の run が空の 1 つだけの時に限ってプレースホルダーを出す（accesskit_consumer 0.39.2 の `node.rs` 833〜850 行目）。run の無い欄はいつも空とみなされ、文字を打った後もプレースホルダーが出ていた。
- **右から左の文字（問い 14）:** 1 行の run を向きの変わる所で分け、run ごとに向きを書く（§4.2「選択と、ほかの層」）。分けた run は、文字の順に `next_on_line` でつなぐ。右から左の run の字の位置は、箱の右の端から測る（accesskit_consumer 0.39.2 の `accesskit_consumer/src/text.rs` 827 行目の `RightToLeft`）。
- **作る時:** a11y の木は、支援技術が初めて求めた時に作る。それまでは何も作らず、費用は `IsActive` を 1 回調べるだけである（`AccessibilityTree.cs` 24〜27 行目、`Win32Accessibility.cs` 12〜13 行目）。run の費用も、読み上げソフトがつないでいる窓でだけかかる。run は、リンクの範囲の子の節と同じく、ノードの無い子の節として作る（`AccessibilityNode` の `LinkIndex`・`SyntheticIndex`。作り手の選択で、読み上げソフトに渡る木の形は同じ）。
- **割り当て:** キャレットだけが動くフレームと、何も変わらないフレームは、割り当て 0 B にする。run の配列（長さ、単語の始まり、位置と幅）は、使い回す作業用の配列に書いてから AccessKit に写す（C の API は配列を写す）。キャレットの位置から（run, 文字の番号）を引くために、run ごとの UTF-16 の始まりを持つ。
- **とても長い行（行 AX10。作り手の選択。アプリからも支援技術からも見えない）:** 1 行 10,000 字の行が約 40 行新しく見えると、1 フレームに約 40 万字の run を作る。次の形で速くする。結果は、規則どおりに 1 字ずつ作った物と最後のビットまで同じにする。
  - ASCII の字（U+0020〜U+007E）の並びは、書記素の境目を尋ねず、まとめて UTF-8 に書く。ASCII でない字の直前の 1 字は、結合する字が続くことがあるので規則に尋ねる。単語の始まりも、ASCII の語、空白、記号だけの所は、規則に尋ねずに求める
  - 1 つの符号単位と 1 つの字形が対になっている字は、字形を探さずに位置を書く
  - run のハッシュは 64 ビットの数を 4 つずつ混ぜる。本文の分は 1 度だけ作り、位置が決まった時にそこへ足す。行の字の右端は次の字の左端なので、幅は数えず、行の終わりの分だけを足す
  - 外した行の run の節は 2,000 個まで残し、新しい行の run に使い回す。10,000 字の行が約 40 行の 1 ページ（約 1,900 個）が入る数で、節は 1 個約 400 バイトなので、残る物は多くて約 0.8 MB である。id は毎回新しくし、節を使い回したことは支援技術から見えない
- **1 文字の編集で作り直す run:** 変わった文字のある段落（改行の次から改行まで）の run だけを作り直し、ほかの run と節には触れない。1 文字を打つ時に作る run の数は、100 行の欄でも 1 万行の欄でも同じになる。run の文字の始まりは、変わった所より後ろの run を 1 つのずれでまとめて動かす。行の高さの合計が変わった時（Enter など）だけ、後ろの run の箱を 1 つずつ書き直す。結果は、全部を作り直した時と最後のビットまで同じにする。フォントの run の文字体系（script）は、HarfBuzz が run の最初の文字から推測する（`hb_buffer_guess_segment_properties`）ので、フォント、大きさ、文字体系のどれかが前と違うフォントの run は、変わった文字から離れた段落も作り直す。変わった所は、前の文字とフォントの run を写しておいて比べて探すので、この比べと写しだけは文字の数に比例する。
- **run の形（問い 2・7・8。内部の作りなので、spike の数字で作り手が決める）:**
  - 問い 2（run の切り方）: 見た目の行ごとに 1 つの run にする。255 文字を超える行は分けて、`next_on_line` でつなぐ。UIA の「行」の単位は run の境で決まる（`text.rs` 59〜68・115〜131 行目）ので、段落ごとの run では、1 行ずつの読み上げが段落ごとになる。spike はこの比べを測っていない。
  - 問い 8（スクロール）: run を、変形を持つ 1 つの入れ物の節（GenericContainer）の下に置く。入れ物は run でないので飛ばされ、その子の run はたどられる（`text.rs` 932〜938 行目）。spike では、1 行のスクロールが、run の変形を全部書き直す形の 6〜12 ms から、入れ物の節 1 つの 9〜28 µs になった。キャレットの移動も 7〜15 µs から 0.3〜0.5 µs になった。AccessKit は節を丸ごと置き換えるので、入れ物が無いと、キャレットが動くたびに欄の節を 1 万個の子の id ごと送り直すためである。
  - 問い 7（run の id）: 変わらない鍵（段落と、段落の中の行）から作る。Enter の時間は、行の番号から作る形と同じ桁だった（行の番号の id で 3.1〜6.2 ms、鍵の id で 3.2〜3.9 ms）。下の行が 1 行下に動くので、どちらの形でも、下の run を全部送り直すためである。違いは adapter の側にある。行の番号の id では、下の run のすべての文字が変わったことになり、adapter が TextChanged を出す（`adapter.rs` 53〜85 行目）。adapter の側は、窓が要るので測っていない。
  - Enter の費用: 1 万行の欄の真ん中での Enter は、入れ物を置いても 2.9〜9.1 ms かかった。位置と幅を書いた形は、入れ物なしでだけ測り、4.0〜11.5 ms だった。選んだ形（入れ物を置き、位置と幅も書く）は、本物の木で測った（下の「本物の木での時間」）。1 万行で 13.2 ms かかり、読み上げソフトがつないでいる窓でだけかかる費用だが、1 フレームの 16.7 ms の中で大きい。
  - **行を 100 行ずつまとめる（作り手の選択。アプリからは見えない）:** 欄の run を、入れ物の節の下の 100 行ずつの入れ物の節（GenericContainer）に分けて置く。Enter では、下の行の run の代わりに、下の入れ物の節の位置だけを送り直す。1 万行の Enter が 13.2 ms（13.1〜13.3）から 3.35 ms（3.29〜3.37）になり、送る節は 5,003 個から 152 個になった（3a668579 と ddc6664d を、下の「本物の木での時間」と同じ測り方で比べた）。入れ物は run ではないので、読み上げソフトに見える行は変わらない（上の問い 8）。入力欄の PR（#1618）の次の PR で入れた。200 行までの欄にはまとまりを作らず、run を入れ物の節のすぐ下に置く。短い欄では送り直す行が少なく、まとまりの節と、その位置の計算が増えるだけだからである。200 行を超えたら 100 行ずつに分け、まとまりも 200 行を超えたら同じように分ける。行が無くなったまとまりは消す。一度まとめた欄は、行が減ってもまとまりを残す（行が減ったり増えたりするたびに全部の run を送り直さないため）。小さくなったまとまりは、隣とつなげない。まとまりの箱の幅は、入れ物と同じにする。ただし、コードの欄（§13.1）のまとまりの幅は、自分の run の右端までにする。コードの欄の入れ物はいちばん長い行の幅なので、それに合わせると、その行が 1 字伸びるたびに全部のまとまりを送り直す（10 万の空の行で 1,000 個）ためである。run の箱は、まとまりの中の位置で持つ。背の高い欄では、位置の引き算が float の刻み（20 万 px で 1/64 px）だけ揺れるので、縦の位置の差が 1/32 px 以下なら送り直さない。
  - spike: ブランチ `spike/p02g2-textruns`（f37ead20、マージしない）。1 万行（1 行 40 文字）の複数行の欄の run を、AccessKit の C の API で作る。作った更新は adapter に渡さずに捨てるので、adapter の側の差分と UIA のイベントは入らない。NativeAOT で、排他の gate で 2 巡測った。キャレット、1 文字、Enter、スクロールは各場面 101 回の平均で、最初の木は各巡 1 回だけの値である。2 巡目は 1 巡目のほぼ 2 倍で揺れたので、上には 2 巡の範囲を書いた。マネージドの割り当ては、どの場面も 0 B だった（AccessKit の側のネイティブの割り当ては数えていない）。

| 形 | 最初の木 | キャレット | 1 文字 | Enter | スクロール 1 行 |
|---|---|---|---|---|---|
| 鍵の id、入れ物なし | 6.4〜13.3 ms | 9.9〜10.7 µs | 11.1〜11.5 µs | 3.2〜3.9 ms | 6.2〜9.3 ms |
| 行の番号の id、入れ物なし | 7.3〜13.1 ms | 7.3〜15.3 µs | 8.1〜16.5 µs | 3.1〜6.2 ms | 6.1〜12.2 ms |
| 鍵の id、入れ物あり | 6.1〜23.8 ms | 0.3〜0.5 µs | 0.8〜1.1 µs | 2.9〜9.1 ms | 8.8〜28.0 µs |
| 鍵の id、入れ物なし、位置と幅あり | 9.4〜19.0 ms | 9.1〜15.2 µs | 10.2〜15.6 µs | 4.0〜11.5 ms | 12.3〜30.2 ms |
- **文字の葉の費用（入力欄の後に測る）:** 数千の文字の葉（1,000・3,000・10,000）を持つ窓で、葉ごとに run を足した時と足さない時を比べる。
  - 測るもの: (1) 木を最初に作る時（最初の `WM_GETOBJECT`）の時間、割り当て、AccessKit が持つメモリ、(2) 何も変わらないフレームの a11y の段の時間と割り当て、(3) 葉 1 つの文字が変わったフレームの段の時間。
  - 葉 1 つで、節が 1 つ以上増える（1 行の葉で 1 つ、折り返した葉は行の数）。変わらないフレームは、印が付かないので仕事が増えない見込みだが、測って確かめる。
  - 数字は、run の無い今の木（E2E の `a11y` の場面）と並べて、オーナーに出す。
- **PR の分け方（作り手の選択。進め方で、アプリからは見えない）:** 設計（この PR）、入力欄（1 行・複数行・パスワードの run、選択、外からの選択。Core の節と Windows の書き方）、欄の run を 100 行ずつまとめる変更（上の「行を 100 行ずつまとめる」）、文字の葉の費用の測定、文字の葉の run（費用をオーナーが見てから）の順に出す。
- **確かめ方:**
  - Core: 欄と葉の run の形（1 文字の単位、単語の始まり、位置と幅、改行、255 文字と 255 バイトの境、空の欄）、パスワードの欄の伏せ字と空の `word_starts`、変換中の文字、選択の (run, 文字の番号)。キャレットだけが動くフレームと、何も変わらないフレームの割り当て 0 B。
  - Core: 外からの選択は、フォーカスのある欄（読み取り専用を含む）では選択を変え、フォーカスの無い欄では何も変えない。
  - Platform: 本物の UIA のクライアントが、欄の TextPattern から文書の範囲、選択、1 文字・1 単語・1 行の移動を読み、伏せた欄から本当の文字が読めない（CI）。
  - 実機: ナレーターと NVDA が、欄のキャレットの位置と選択を読み上げる（Issue #1594 の受け入れ条件）。
  - 長い文字の欄で、キャレットの移動、1 文字の挿入、改行の時間を測る。結果は、すぐ下の「本物の木での時間」に書いた。

**本物の木での時間（2026-12-24）:** `benchmarks/XylemUI.E2E` の場面 `textruns`。NativeAOT（win-x64、Release）、排他の gate、Core i5-13400F。「今の形」は PR #1618 の形（30c5972e）、「まとめた形」は 100 行ずつまとめた計測用の形（8099258f、マージしない）で、どちらも PR #1701 の直しを含む。交互に 3 回ずつ走らせ、値は各回の p50（1 万行は標本 41 個、100 行は 101 個。最初の木は各回 1 個）の中央値、かっこは最小と最大である。a11y の木の更新から、AccessKit の Windows の adapter に渡し終わるまでを測る。配置の時間は含まない。

| 行数、形 | 最初の木 | キャレット | 1 文字 | Enter | スクロール 1 行 |
|---|---|---|---|---|---|
| 100、今の形 | 0.77 ms（0.68〜1.77） | 64 µs（60〜69） | 126 µs（118〜181） | 228 µs（203〜275） | 12 µs（12〜14） |
| 100、まとめた形 | 0.70 ms（0.67〜1.84） | 61 µs（55〜64） | 129 µs（127〜129） | 213 µs（193〜235） | 13 µs（13〜13） |
| 10,000、今の形 | 45.9 ms（42.7〜51.0） | 1.46 ms（1.37〜1.60） | 1.87 ms（1.81〜1.92） | **13.2 ms（13.2〜13.7）** | 1.37 ms（1.34〜1.39） |
| 10,000、まとめた形 | 43.3 ms（41.9〜45.5） | 1.46 ms（1.39〜1.48） | 2.07 ms（1.83〜2.21） | **3.8 ms（3.5〜3.9）** | 1.37 ms（1.31〜1.48） |

- 「まとめた形」は計測用で、入れた形より節を多く送る（Enter で 230 個。入れた形は 152 個）。入れた形の時間は、上の「行を 100 行ずつまとめる」に書く。
- adapter に渡さず木だけを直す時間は、1 万行で、キャレット 0.07 ms、1 文字 0.29 ms、Enter 0.48 ms、スクロール 0.07 ms だった（今の形）。残りは、AccessKit の節を作って渡す所と、adapter の中である。
- 1 万行のキャレットとスクロールは、節を 1 つ送るだけで 1.4 ms かかる。ほとんどは、欄の節が持つ値（欄の文字の全部、約 41 万字）のためである。同じ exe で、値を渡す時と渡さない時を比べた（計測用の 85ba30d83、マージしない。交互に 3 回ずつ、各回の標本 41 個の p50 の中央値、かっこは最小と最大）。キャレットは 1.61 ms（1.60〜2.03）が 0.28 ms（0.26〜0.62）に、スクロールは 1.41 ms（1.37〜1.54）が 0.12 ms（0.11〜0.14）に減った。計測の間、PC はほかのビルドで混んでいたが、2 つの形の幅は重ならない。値を UTF-8 に直して AccessKit の節へ写す所は約 0.2 ms で、残りの 1.1〜1.2 ms は AccessKit の adapter の中である。
- 値を渡すのは変えない。AccessKit の更新は節を丸ごと置き換えるので、変わらない値だけを省くことはできない。値を外すと、UIA の ValuePattern が答える文字が変わる。

**AX1 で足す形（Grill の 5 巡目でオーナーが決定、Issue #872）:** 部品の行（B1〜B12）が使う役・状態・関係・ライブリージョンを、部品の行より前に 1 回でそろえる。公開の列挙型を行ごとに足さない（Grill の 3 巡目、Issue #863）。範囲は、同梱の AccessKit が UIA に運べるものと、運べないものの XylemUI の側の代替までにする。上流の AccessKit の変更が要るものは行 AX2 に送る（下の「行 AX2 まで待つもの」）。型・列挙の値・拡張メソッドの名前は、上の型のとおりとする（Issue #878 の Grill でオーナーが決定）。同梱の版は、accesskit-c 0.23.1 が使う accesskit 0.25.1・accesskit_consumer 0.39.1・accesskit_windows 0.35.1 で、`.repos/accesskit` の tag `accesskit_windows-v0.35.1`（3 つの crate の tag が同じ commit）で読んだ。以下、`node.rs` は accesskit_windows の `adapters/windows/src/node.rs`、`adapter.rs` は同じ crate の `adapters/windows/src/adapter.rs`、consumer は accesskit_consumer の `accesskit_consumer/src/node.rs`、`lib.rs` は accesskit の `accesskit/src/lib.rs`、ヘッダーは accesskit-c 0.23.1 の release の `include/accesskit.h` を指す。同梱の版は後に accesskit-c 0.23.2（accesskit 0.25.2・accesskit_consumer 0.39.2・accesskit_windows 0.35.2、tag `accesskit_windows-v0.35.2`）に上げた（Issue #913）。ヘッダーは 0.23.1 と同じ（SHA-256 が一致）で、ヘッダーの行は変わらない。`node.rs` は 728 行目の 1 行だけが変わり、`adapter.rs` と consumer の `filters.rs`・`tree.rs` は変わらないので、引いた行はそのまま 0.35.2 を指す。consumer の `node.rs` は、586 行目の後に 4 行、709 行目の後に 8 行が入り、847 行目の 1 行が 5 行になり、856 行目の後に 20 行が入る。587 行目から後の行番号は、709 行目までは 4 つ、846 行目までは 12、848〜856 行目は 16、857 行目から後は 36 ずれる（たとえば 744〜746 行目は 0.39.2 では 756〜758 行目）。`lib.rs` は 2116 行目の後に 4 行のドキュメントが入り、それより後の行番号は 4 つずれる。以下の行番号は、どれも上の tag `accesskit_windows-v0.35.1` のものである。

AccessKit の Windows の adapter がどう決めるか（下の表のもと）:

- **制御の種類:** 役だけから決まる（`node.rs` 58〜265 行目の `control_type`）
- **パターン:** adapter が持つのは Toggle・Invoke・Value・RangeValue・ScrollItem・SelectionItem・Selection・Text・ExpandCollapse・Window だけである（`node.rs` 790〜804 行目）。Grid・GridItem・Table・TableItem・Scroll は無い
- **プロパティ:** 答えるのは `node.rs` 1306〜1330 行目の一覧と、FrameworkId・ProviderDescription・ControllerFor（1037〜1055 行目）である。LabeledBy・DescribedBy・IsDataValidForForm・HeadingLevel・LandmarkType・AcceleratorKey・AccessKey は無い
- **読まれない値:** `described_by`・`error_message`・`invalid` は、accesskit_consumer と Windows・macOS・Linux（atspi-common）の adapter のどこからも読まれない（同じ tag で `git grep` して 0 件）。節に書いても、どの OS にも出ない

**役:** 部品の行が要る役（調査の A）と、それに並ぶ役（調査の B。DV1・CT1・CH1・XS1-D12 の Grill が名前を挙げた）を足す。既にある値は動かさず後ろに足し、基底の型は `byte` のまま（24 と 41 で 65 個）にする。AccessKit の役の全部は写さない。多くは UIA の Group になり、使われない公開の面が増える。`ListBox`・`ListBoxItem`・`SearchBox`・日付の入力は、部品の内部の状態でなく公開の役にする。アプリも、選べる一覧や検索の欄を自分で作るからである。

各役の対応は次の表のとおりである。「たたむ」は中身の文字から名前を作る役（上の「名前のたたみ」）、「子なし」は子の節を持たない役、「既定」は `Live` が `Inherit` の時のライブリージョンの設定である。役の名前と、たたむ役・子なしの役の分け方は、この表のとおりとする（Issue #878 の Grill でオーナーが決定。SpinButton も子を持たない）。括弧の中の数は、AccessKit の役はヘッダーの行、UIA の制御の種類は `node.rs` の行である。

| 役 | AccessKit の役 | UIA の制御の種類 | 名前と子 | UIA のパターンと注意 |
| --- | --- | --- | --- | --- |
| Navigation | `Navigation`（389） | Group（167） | — | LandmarkType は行 AX2 |
| TitleBar | `TitleBar`（417） | Pane（204） | — | — |
| TabPanel | `TabPanel`（413） | Pane（200） | — | タブとの対応は `Controls`（下の「関係」） |
| Toolbar | `Toolbar`（418） | ToolBar（205） | — | Selection が付く（consumer 951 行目）。読み取り専用が既定（consumer 897 行目） |
| Region | `Region`（394） | Group（172） | — | LandmarkType は行 AX2 |
| Status | `Status`（407） | StatusBar（194） | たたむ。既定 Polite | — |
| Alert | `Alert`（335） | Text（105） | たたむ。既定 Assertive | — |
| AlertDialog | `AlertDialog`（336） | Window（106〜111） | — | Window のパターン。`Modal` で IsModal（`node.rs` 735〜741・1496〜1497 行目） |
| Meter | `Meter`（388） | ProgressBar（166） | 子なし | RangeValue は常に読み取り専用（consumer 861〜879 行目の一覧に無い） |
| Switch | `Switch`（320） | Button（102） | たたむ | Toggle（`node.rs` 576〜578 行目）。CheckBox と同じく、オフでも `Toggled::False` を書く |
| RadioGroup | `RadioGroup`（393） | Group（171） | — | Selection（consumer 949 行目）。中の RadioButton は Toggle でなく SelectionItem になる（`node.rs` 576〜578・654〜656 行目） |
| SpinButton | `SpinButton`（405） | Spinner（192） | 子なし | RangeValue は書ける（consumer 579 行目で文字の入力に数え、861〜863 行目で読み取り専用を持てる） |
| SearchBox | `SearchInput`（323） | Edit（81） | 子なし | Value。Edit と同じく SetValue を受ける |
| ComboBox と状態 `Editable` | `EditableComboBox`（accesskit-c 0.23.2 の `accesskit.h` で `COMBO_BOX` の次の 57） | ComboBox（`node.rs` 122 行目で ComboBox と同じ） | 子なし。たたまない（文字は値で、名前にしない） | Value。consumer は文字の入力に数え（`node.rs` 578 行目）、Edit と同じく SetValue を受ける。候補の一覧を付けた欄（§13.1「文字の入力の組」の「候補の一覧を付けた欄の役」、行 B9）。状態 `Editable` は内部の `AccessibilityStates` で、公開の `SemanticsRole` は増やさない |
| ScrollBar | `ScrollBar`（398） | ScrollBar（185） | 子なし | RangeValue は常に読み取り専用（consumer 861〜879 行目に無い）。UIA から値を動かせない |
| MenuItemCheckBox | `MenuItemCheckBox`（385） | CheckBox（163） | たたむ | Toggle。オフでも `Toggled::False` を書く |
| MenuItemRadio | `MenuItemRadio`（386） | RadioButton（164） | たたむ | SelectionItem（`node.rs` 654〜656 行目）。オフでも `Toggled::False` を書く |
| ListBox | `ListBox`（378） | List（156） | — | Selection。向きの既定は縦（consumer 587〜597 行目） |
| ListBoxItem | `ListBoxOption`（296） | ListItem（72） | たたむ | SelectionItem（`node.rs` 659〜663 行目）。ListItem と同じく、`Selectable` を持つ時は選ばれていなくても false を書く（下の「選択できる状態」） |
| Tree | `Tree`（420） | Tree（207） | — | Selection |
| TreeItem | `TreeItem`（295） | TreeItem（71） | たたむ | ExpandCollapse が常に付き（consumer 661〜668 行目）、`Expandable` が無ければ LeafNode（`node.rs` 718〜725 行目）。選ばれたかは ListBoxItem と同じに書く（`Selectable` を持つ時だけ） |
| TreeGrid | `TreeGrid`（421） | DataGrid（208） | — | Selection。Grid のパターンは行 AX2 |
| Table | `Table`（316） | Table（98） | — | Table のパターンは行 AX2 |
| Grid | `Grid`（367） | DataGrid（146） | — | Selection は付くが、選ばれた項目は常に空（下の「行 AX2 まで待つもの」） |
| Row | `Row`（289） | DataItem（68） | 区切りを持つ時は子の名前をつなぐ（下の「行の名前」） | Calendar は使わない。名前の無い Row は名前の無い DataItem として読まれるので、Calendar の格子は行を出さず（§13.1「Calendar」の a11y、Issue #1459）、Table の行はセルの名前をつなぎ、見出しの行は出さない（§13.1「Table」の「行の名前」、Issue #1460） |
| Cell | `Cell`（285） | DataItem（64） | たたむ | — |
| GridCell | `GridCell`（368） | DataItem（64） | たたむ | SelectionItem が常に付く（`node.rs` 664 行目） |
| ColumnHeader | `ColumnHeader`（313） | DataItem（95） | たたむ | — |
| RowHeader | `RowHeader`（312） | DataItem（94） | たたむ | — |
| Heading | `Heading`（371） | Text（149） | たたむ | 深さは `Level` で、UIA の Level に出る（HeadingLevel は行 AX2） |
| Disclosure | `DisclosureTriangle`（358） | Button（137） | たたむ | ExpandCollapse が常に付く（consumer 666 行目） |
| DateInput | `DateInput`（324） | Edit（82） | 子なし | Value。Edit と同じく SetValue を受ける |
| TimeInput | `TimeInput`（328） | Edit（86） | 子なし | Value。Edit と同じく SetValue を受ける |
| DateTimeInput | `DateTimeInput`（325） | Edit（83） | 子なし | Value。Edit と同じく SetValue を受ける |
| Log | `Log`（379） | Group（157） | 既定 Polite | — |
| Feed | `Feed`（362） | Group（141） | — | — |
| Article | `Article`（338） | Group（113） | — | 読み取り専用が既定（consumer 884 行目） |
| Document | `Document`（359） | Document（138） | — | — |
| Paragraph | `Paragraph`（299） | Group（75） | — | — |
| Code | `Code`（345） | Text（120） | — | — |
| Figure | `Figure`（364） | Group（143） | — | — |
| Pane | `Pane`（311） | Pane（93） | — | ほかの UIA の provider は埋め込めない（`node.rs` 1125〜1127 行目、行 D12） |
| Blockquote | `Blockquote`（341） | Group（116） | — | 行 DV4 の文書の引用。aria の役は blockquote（`node.rs` 281 行目）。名前は AccessKit と HTML に合わせた（導いた）。NVDA は Group の役しか読まないので、文書の表示は引用に名前「引用」を付ける（§13.1「文書の表示」の a11y） |
| RowGroup | `RowGroup`（314） | Group（96） | — | 行 AX9 の、表・列のあるツリー・編集できる表の行の箱（§13.1「表」の「行の箱の役」）。aria の役は rowgroup（`node.rs` 355 行目）。名前の無い Group なので、NVDA は行に入る時に何も足さない。決定（[Issue #2455 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2455#issuecomment-8302525351)） |

- **日付と時刻の欄（行 B12）:** 表の DateInput・TimeInput・DateTimeInput は「子なし」だが、行 B12 の区切られた欄は、区切りごとに役 SpinButton を持つと決めた（Grill の 13 巡目、Issue #931）。この 2 つは両立しないので、どちらにするかを §13.1「日付と時刻の組」のスパイク S3（Narrator と NVDA での読み上げ）の後で決めるとした（行 B12 の Grill の 1 巡目でオーナーが決定、Issue #1002）。S3 の後、欄全体を役 Group、区切りをそれぞれ役 SpinButton にする形 (a) に決めた（[Issue #1002 のコメント 7643323527](https://github.com/YUKIKEDA/XylemUI/issues/1002#issuecomment-7643323527)）。表は変えない。区切られた欄は DateInput・TimeInput・DateTimeInput の役を使わず、この 3 つは「子なし」のまま残る
- **行の例外（行 B1 の Checkable は PR #997 の問い 25 で、行 B12 の今日の印は PR #1003 の問い 9 で決定）:** 上の「AX1 で足す形」は、公開の列挙型を行ごとに足さないとする（Grill の 3 巡目、Issue #863）。行 B1 の `SemanticsStates.Checkable`（§13.1「ボタンの組」の「選べる状態」）は、この規則の意図した例外として足す。理由は 3 つある。AX1 でそろえた値では、役 Button の切り替えボタンが、選ばれていない間に Toggle のパターンを持てず、Invoke のボタンとして読まれる（今の木で正しく出せない）。アプリが `.Accessible` で作る切り替えボタンにも同じ穴がある。同梱の AccessKit がもう運べる値（`toggled` の false）を書くだけで、上流の変更は要らない。行 B5 の `SemanticsCurrent` と `AccessibilityInfo.Current`（行 B5 の Grill の Q17 で決定、[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7646496579)）も、この規則の意図した例外として足す。理由は 3 つある。AX1 でそろえた値では、NavigationView の選んだ項目と BreadcrumbBar の最後の項目が「今のページ」であることを支援技術に伝えられない（選ばれた状態は SelectionItem の選択で、「今いる場所」とは違う。Fluent v9 の `NavItem` も `aria-current` を page と false で書く、`react-nav/library/src/components/NavItem/useNavItem.ts` 66 行目、`1f59fc2`）。同梱の AccessKit がもう運べる値を書くだけで、上流の変更は要らない（accesskit-c 0.23.2 の `include/accesskit.h` 157〜163 行目の 7 つの値と 2193〜2194 行目の `accesskit_node_set_aria_current`。accesskit_windows 0.35.2 は False 以外を UIA の AriaProperties の `current=page` などとして出す、`adapters/windows/src/node.rs` 466〜480 行目と 1328 行目）。値を 1 つの行の分だけ足すと、行 B12 の Date と行 B3 の Stepper の Step のために、同じ列挙をまた広げることになる。値は AccessKit と同じ 7 つで（`False` は `None` と呼び、書かない）、行 B5 は NavigationView の選んだ項目（閉じた親が選んだ子を含む時はその親）と BreadcrumbBar の最後の項目に Page を、行 B3 の Stepper の今の段に Step を付ける（Q17。`similar-findings` の規則）。UIA は AriaProperties の文字だけで、Narrator が読み上げるかは行 B5 の実装の PR でオーナーが確かめ、NVDA は行 Q27 で確かめる。名前の無い値（`(SemanticsCurrent)9` など）は、`AccessibilityInfo` の init で `ArgumentOutOfRangeException` にする。AccessKit の `AriaCurrent` は `#[repr(u8)]` の 7 つの値の enum で（`.repos/accesskit` の tag `accesskit_windows-v0.35.2` の `accesskit/src/lib.rs` 537〜546 行目）、範囲の外の値を渡すと Rust の未定義動作になるからである。同じ形の `Live` と `Orientation` にも同じ検査を足す（`similar-findings` の規則）。`XylemUI.Testing` の `AccessibilityNodeInfo` は `Current` を返す（§12.5）。この 2 つは行 B5 の実装の 3 つ目でオーナーが決めた（[Issue #1258 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1258#issuecomment-7650118782)）。行 B12 の今日の印は、それとは別の型を足さない（行 B12 の設計の PR #1003 の問い 9 でオーナーが決定）。名前に「今日」を足せば今の木で伝わり、`aria-current` が要るかはスパイク S4 で読み上げを比べるまで分からない。要ると分かったら、行 B5 が足す値の DATE を使う（§13.1「日付と時刻の組」の Calendar の a11y）。Issue #1473 の `SemanticsStates.Selectable`（下の「選択できる状態」）も、この規則の意図した例外として足す。理由は 3 つある。AX1 でそろえた値では、選べない一覧の項目と選ばれていない項目を書き分けられず、選べない項目が「選択なし」と読まれる（今の木で正しく出せない）。アプリが `.Accessible` で作る一覧にも同じ穴がある。同梱の AccessKit がもう運べる値（`selected` が無いこと）を書くだけで、上流の変更は要らない。行 B2b の `SemanticsPopup` と `AccessibilityInfo.Popup`（Issue #1595 の[決定（12）](https://github.com/YUKIKEDA/XylemUI/issues/1595#issuecomment-7973288264)）も、この規則の意図した例外として足す。理由は 3 つある。AX1 でそろえた値では、ツリーから選ぶ Select の箱が、開く一覧がツリーであることを伝えられない。ComboBox の役だけでは、支援技術は一覧を list box と読む。APG は、一覧がツリーの時に `aria-haspopup="tree"` にすると書く（`w3c/aria-practices` `cd214bd34a` の `combobox-pattern.html` 410〜411 行目）。同梱の AccessKit がもう運べる値を書くだけで、上流の変更は要らない（accesskit-c 0.23.2 の `include/accesskit.h` 182〜192 行目の 5 つの値と 2209〜2210 行目の `accesskit_node_set_has_popup`。accesskit_windows 0.35.2 は UIA の AriaProperties の `haspopup=tree` などとして出す、`adapters/windows/src/node.rs` 484〜497 行目）。値は AccessKit と同じ 5 つに、書かない `None` を足した 6 つである。名前の無い値は、`Current` と同じく init で `ArgumentOutOfRangeException` にする。AccessKit の `HasPopup` も `#[repr(u8)]` の enum だからである（tag `accesskit_windows-v0.35.2` の `accesskit/src/lib.rs` 604〜611 行目）。`XylemUI.Testing` の `AccessibilityNodeInfo` は `Popup` を返す（§12.5）。行 B2b で値を付けるのは、TreeSelect の箱だけである（Tree）。DropDownButton には付けないと前に決めている。名前と形は作り手の選択で、`Current` と同じく、AccessKit の値に書かない `None` を足した列挙型の形に従う。例外を足す時は、この項にその理由を書く
- **オフでも書く値:** オフの時に `Toggled::False` を書く役は、CheckBox・RadioButton に Switch・MenuItemCheckBox・MenuItemRadio を足す。書かないと Toggle（SelectionItem）が付かない。選ばれていない時に選択の値の false を書くのは、役ではなく `SemanticsStates.Selectable` で決める（下の「選択できる状態」）。前は ListItem・ListBoxItem・TreeItem・TabItem の役で書いていた
- **選択できる状態（Issue #1473。2026-12-20 にオーナーが推奨の「『選べる』状態を足す」を選んで決定、[Issue #1473 のコメント 7881522345](https://github.com/YUKIKEDA/XylemUI/issues/1473#issuecomment-7881522345)）:** `SemanticsStates.Selectable` は、その項目を一覧・ツリー・タブの帯が選べることを表す。`Checkable` と同じ形で、`Selected` が無ければ選ばれていない項目である。Windows は、`Selected` か `Selectable` を持つ節にだけ選択の値（true か false）を書く（`Win32Accessibility.cs` の `SetStates`）。どちらも無い節には書かないので、AccessKit は SelectionItem を出さない（accesskit `ce8164b` の `adapters/windows/src/node.rs` 648〜667 行目。ListBoxOption・ListItem・Tab・TreeItem は `is_selected()` が有る時だけ SelectionItem を出し、GridCell はいつも出す）
  - 理由: 前は役だけで、ListItem・ListBoxItem・TreeItem・TabItem の選ばれていない節に false を書いていた。そのため、選べない一覧の項目にも SelectionItem が付き、NVDA が「選択なし」と読んでいた（People の「+N」の一覧で「Kat Larrson 選択なし 1の3」）。WinUI は一覧のモードが None なら Selection のパターンを出さず（microsoft-ui-xaml `3f2cbed` の `dxaml/xcp/dxaml/lib/ListViewBase_Partial_Selection.cpp` 599〜607 行目）、項目の SelectionItem もそのモードから決める（`dxaml/xcp/dxaml/lib/SelectorItemAutomationPeer_Partial.cpp` 76〜94 行目）。Fluent v9 の一覧も、選択のモードがある時だけ `aria-selected` を書き（fluentui `f9720c3` の `packages/react-components/react-list/library/src/components/ListItem/useListItem.tsx` 163・262〜265 行目）、AvatarGroup の「+N」の一覧の人は `li` で `aria-selected` を持たない（`packages/react-components/react-avatar/library/src/components/AvatarGroupItem/useAvatarGroupItem.ts` 77・86 行目）
  - 付ける部品: モードが None 以外の ListBox（グループのある ListBox も同じ）、Select と CandidateList の選択肢、回る列（RollingPicker）の行、モードが None 以外のツリー（作っていない祖先の節も）、列で階層を見せる一覧（ColumnView）、タブの帯（Tabs と Stepper の帯。いつも選べる。WinUI の `TabViewItemAutomationPeer.cpp` 20〜28 行目も選択に関係なく SelectionItem を返す）、NavigationView の項目（役は ListItem だが選べる。`SelectsOnInvoked` が false の項目も、押して選ばれないだけで、アプリは `selected` のシグナルで選べるので付ける。WinUI も `SelectsOnInvoked` に関係なく SelectionItem を返し（microsoft-ui-xaml `3f2cbed` の `controls/dev/NavigationView/NavigationViewItemAutomationPeer.cpp` 52〜57 行目）、選ぶ操作だけを `SelectsOnInvoked` で止める（同 379〜381 行目））、Calendar の日・月・年のセル、モードが None 以外の表の行（AccessKit は Row に SelectionItem を出さないので、今は UIA に届かない）
  - 付けない部品: OverflowList の項目（`OverflowList.cs` の `MarkOverflowList`）、モードが None の ListBox とツリー、役を自分で持たない仮想化した並びの行（`AccessibilityTree.cs` の `RoleOf` が既定の ListItem にする行）。アプリが `.Accessible` で書く項目は、選べるなら `Selectable` を付ける
  - 退けた案: 役だけで決める（ListItem には書かない）。NavigationView の項目は選べるのに役が ListItem で（`NavigationView.cs` の `ItemInfo`）、選択の値が消える。モードが None のツリーは TreeItem のままで、「選択なし」が残る。Avalonia 12 の `ListItemAutomationPeer`（`src/Avalonia.Controls/Automation/Peers/ListItemAutomationPeer.cs` 8〜16 行目）はいつも SelectionItem を出し、前の XylemUI と同じ形なので採らない（`docs/design-decisions.md`「選択できる状態（Issue #1473）」）
  - 値は節を作る時に部品が書き、フレームの経路に割り当ては増えない（部品が持つ情報の record に 1 ビット足すだけ）
  - macOS と Linux の書き手はまだ無い。書く時も同じ規則で、`Selectable` か `Selected` を持つ節にだけ選択の値を書く
- **Select の役:** Select の一覧と選択肢は ListBox と ListBoxItem にし、内部の状態 `SelectableList` を消す（上の「選択」）。`FindByRole(SemanticsRole.ListItem)` で選択肢を探していたテストは、`ListBoxItem` で探す

**状態:** `SemanticsStates` を `ushort` に広げ、6 つを足す。内部の `AccessibilityStates`（`ushort`、16 ビットのうち 15 を使う）は `uint` に広げる。足す状態は次のとおりである。

| 状態 | AccessKit（ヘッダーの行） | Windows（UIA） |
| --- | --- | --- |
| Invalid | `accesskit_node_set_invalid` に `ACCESSKIT_INVALID_TRUE`（2146・208） | 出ない（上の「読まれない値」）。代わりに、下の「Windows での折り込み」で説明に入れる |
| Multiselectable | `accesskit_node_set_multiselectable`（1193） | Selection の CanSelectMultiple（`node.rs` 1417 行目）。選択の変化は AddedToSelection と RemovedFromSelection になる（`adapter.rs` 189〜224 行目） |
| Busy | `accesskit_node_set_busy`（1211） | AriaProperties の `busy=true` だけ（`node.rs` 456〜458 行目） |
| Modal | `accesskit_node_set_modal`（1223） | Dialog と AlertDialog の Window のパターンの IsModal（`node.rs` 735〜741・1496〜1497 行目、consumer 599〜605 行目）。ほかの役では出ない |
| Expandable・Expanded | `accesskit_node_set_expanded`（2132） | ExpandCollapse の状態（`node.rs` 718〜725・1485〜1495 行目） |

- **2 つのビットの開閉:** `Expandable` が無ければ開閉の状態を書かない。`Expandable` があれば、`Expanded` の有無で開いているか閉じているかを書く。`Expanded` だけを付けた値は読まない。Flutter も、開閉を持つか（`hasExpandedState`）と開いているか（`isExpanded`）の 2 つの印で表す（3.47.8 の `engine/src/flutter/lib/ui/semantics.dart` 983〜1000 行目）
- **ポップアップのアンカー:** 開閉は今までどおり疑似状態 `Open` から読み、アプリの `Expandable`・`Expanded` は使わない。開閉の真の値は 1 つにする
- **部品の値との合わせ方:** アプリの `States` と部品の `States` は OR で合わせる。上の型の説明（部品の States は外せない、#627 の実装）のとおりである。アプリの `Invalid` が部品の `Selected` を消さない。今の `AccessibilityInfo.Over` はアプリの `States` で部品のものを置き換えているので、実装で OR に直す（Issue #878 の Grill でオーナーが決定）

**範囲:** `SemanticsRange` に `Step` と `LargeStep` を足す。0 は書かない。負・NaN・無限大は `ArgumentOutOfRangeException` にする（Issue #878 の Grill でオーナーが決定）。`with` の式はコンストラクターを通らないので、検査は `Step`・`LargeStep` の init アクセサーで行う。`Step` は `accesskit_node_set_numeric_value_step`（ヘッダー 1946 行目）で RangeValue の SmallChange（`node.rs` 630〜632・1361 行目）に、`LargeStep` は `accesskit_node_set_numeric_value_jump`（1954 行目）で LargeChange（`node.rs` 634〜638・1362 行目）になる。`LargeStep` が 0 なら、adapter は LargeChange に `Step` を出す（同 634〜638 行目）。`SemanticsRange` は 24 バイトから 40 バイトになる（`double` が 5 つ）。置き場所は、付けたノードだけの表の `AccessibilityInfo` と a11y の木の節で、`UiNode` は大きくならない。

**操作（クリックのほかの操作）:** 増やす・減らす・数値を書く・開く・閉じるは、Click と同じくハンドラで受ける（上の型の `OnIncrement` など）。状態はデータ、操作はハンドラという、この節の初めの決まりに合わせる。

- **持ち方:** ハンドラは、付けたノードだけを持つ `AccessibilityTables` の表に置く。`UiNode` にも `UiTree` の欄にも足さない。足すか外すと、そのノードに自分だけの印を付ける（上の「直し方」。木が無い間は付けない）
- **呼ぶスレッド:** 操作の要求は今と同じく窓の HWND への `PostMessage` で UI スレッドに送り（上の「スレッド」）、ハンドラは UI スレッドで呼ぶ。ハンドラを付ける拡張メソッドも、ほかの `Element` のメソッドと同じく UI スレッドで呼ぶ
- **何度も付ける:** 同じノードに `OnIncrement`・`OnDecrement`・`OnSetRangeValue`・`OnExpand`・`OnCollapse` を 2 度付けると、後のハンドラが前のものに置き換わる。前のハンドラを付けたスコープが終わっても、後のハンドラは外れない（PR #896 の Grill でオーナーが決定）
- **Disabled:** Disabled のノードには届けない。adapter も Disabled の節への要求を拒む（`node.rs` 934〜950 行目）
- **数値を書く:** UIA の RangeValue の SetValue は、`ACCESSKIT_ACTION_SET_VALUE` に `ACCESSKIT_ACTION_DATA_NUMERIC_VALUE`（ヘッダー 145・1012 行目）を付けて届く（`node.rs` 1364〜1368 行目）。adapter は節の宣言も読み取り専用も見ずに送る（同 934〜950 行目）。Core は NaN を捨て、`Minimum` から `Maximum` に切ってから `OnSetRangeValue` を呼ぶ。今は Edit の役の文字だけを受け（行 AX1 で SearchBox と日付の入力にも広げる、上の「SetValue の操作」）、数値の要求は落としている（`Win32Accessibility.Perform`）。`Range` を持つ Slider では、UIA が書ける RangeValue を見せたまま値が捨てられる。これを直す
- **読み取り専用:** `Range` を持つノードに、`OnSetRangeValue`・`OnIncrement`・`OnDecrement` のどれも無ければ、`accesskit_node_set_read_only` を書く。RangeValue の IsReadOnly は節の読み取り専用を先に見る（consumer 469〜476 行目）ので、書けない値を書けると見せない。逆は成り立たない。同じ 469〜476 行目は、読み取り専用を書いていない節でも、consumer が読み取り専用を許す役（`accesskit_consumer/src/node.rs` 861〜879 行目。文字の入力と CheckBox・ComboBox・Grid・ListBox・MenuItemCheckBox・MenuItemRadio・MenuListPopup・RadioButton・RadioGroup・Slider・Switch・TreeGrid）に無い役なら、IsReadOnly を true にする。Separator（AccessKit の Splitter）と ScrollBar は、ハンドラがあっても IsReadOnly が true になる。adapter の SetValue は読み取り専用を見ない（`node.rs` 934〜950 行目）が、UIA のクライアントからの SetValue は届かない。行 B3 の設計の PR で、UIA のクライアントで確かめた（`OnSetRangeValue` を持つ Separator は IsReadOnly が true で、`IUIAutomationRangeValuePattern::SetValue` が `0x80131509`（UIA_E_INVALIDOPERATION）を返し、ハンドラは呼ばれなかった。同じ木の Slider は IsReadOnly が false で、値が届いた。`docs/benchmarks/b3-design.md` の 4）。adapter が断らないので、UIA の側が IsReadOnly を見て断ったと考えるが、どこで断ったかは確かめていない。ScrollBar は確かめていないが、consumer の同じ行で同じく true になる。上流の AccessKit の issue #866（2026-11-18、開いたまま）が同じことを報告し、`is_read_only_supported` に Splitter を足す 1 行の直しを示している。区切りは、役 Separator と `Range` とハンドラを保ち、`Role::Splitter` を足す直しを行 AX2 で上流に出す。入った版を同梱するまで、Windows では UIA から区切りの値を書けない（行 B3 の Grill の 3 巡目の 2 でオーナーが決定、[Issue #1089 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1089#issuecomment-7454382981)。§13.1「入れ物の組」。Narrator での確かめは Grill の 8 巡目でオーナーが決定、Issue #914）
- **増やす・減らす:** Windows の adapter は Increment と Decrement を送らない（`adapters/windows/src` に `Increment` が無い。UIA の RangeValue は SetValue だけを持つ）。macOS の adapter は、節が Increment を宣言していれば送る（accesskit_macos の `adapters/macos/src/node.rs` 712〜729 行目）。宣言は P06・P04 で書く（上の「状態と操作」）。Windows では、`OnSetRangeValue` が無く `OnIncrement` か `OnDecrement` があるノードの SetValue を、次の代替で届ける: 今の値より大きければ `OnIncrement` を 1 回、小さければ `OnDecrement` を 1 回呼び、等しければ何もしない。どちらのハンドラも無い向きは捨てる（Issue #878 の Grill でオーナーが決定）
- **開く・閉じる:** UIA の Expand と Collapse は、ポップアップのアンカーなら今までどおりポップアップを開閉し（上の「Expand と Collapse の操作」）、そうでなければ `OnExpand`・`OnCollapse` を呼ぶ。adapter は、節が開閉の状態を持ち、今の状態と違う時だけ送る（`node.rs` 956〜978 行目）。`Expandable` を付けたのに、アンカーでもなくハンドラも無いノードは、Debug のビルドでは a11y の段で不変条件の失敗にする。Release のビルドでは要求を捨てる（Issue #878 の Grill でオーナーが決定）
- **比べたもの（GPUI は読んでいない）:** Flutter は `SemanticsProperties` に `onIncrease`・`onDecrease`・`onExpand`・`onCollapse` のハンドラを持つ（3.47.8 の `packages/flutter/lib/src/semantics/semantics.dart` 2413・2426・2587・2596 行目）。Avalonia の `IRangeValueProvider` は `SetValue(double)` と SmallChange・LargeChange を持ち、増やす・減らすは持たない（12.1.4 の `src/Avalonia.Controls/Automation/Provider/IRangeValueProvider.cs` 93・115・135 行目）

**関係:** 関係は相手の `Element` で指す。拡張メソッドは関係を持つ側（名前を受ける欄など）にだけ付け（上の型）、相手の側から結ぶ形（`label.Labels(field)`）は持たない（Issue #878 の Grill でオーナーが決定）。

- **何度も呼ぶ:** `LabelledBy`・`DescribedBy`・`Controls` は、呼ぶたびに相手を足し、呼んだ順に並べる。`ErrorMessage` は相手を 1 つだけ持ち、2 度目は置き換える（AccessKit の error-message も 1 つ、ヘッダー 1416 行目）
- **誤った相手:** 別の木の `Element`、自分自身、消えたノードは `ArgumentException` にする
- **作る順:** `Element` はノードを作った時にできるので、相手を後で作る時は、両方を作ってから呼ぶ（`field.LabelledBy(label);` を文として書ける）
- **持ち方:** 付けたノードだけを持つ `AccessibilityTables` の表（`NodeHandle` から関係へ）に置き、ノードを消すと消える。木が無い間は、宣言は表に 1 つ書くだけで、フレームの経路を通らない。相手から関係を持つ側への逆引きの表は、木がある間だけ作る
- **解決:** a11y の段が、相手の `NodeHandle` からその節を引く。相手が消えた、`Hidden` の中にある、`Excluded`、仮想化で木に載っていない、節を持たない、のどれかなら、その相手を AccessKit に渡さない。相手の節ができたり消えたり、相手の名前が変わったりすると、逆引きで関係を持つ側に自分だけの印を付ける。印の付いたノードの上と下にある相手（節を持たない相手の文字が変わる、祖先が相手を隠す）の関係を持つ側も直す。下にある相手を引くため、各ノードの下にある相手の表を持つ。表は、相手の集まりが変わった時と、相手か相手を下に持つノードが親の下に入った時（`AppendChild`・`InsertAfter`）だけ作り直す。外すだけでは作り直さない。表に残った外れた相手は、関係を持つ側を余分に直すだけで、名前を変えない。相手を持たない行の入れ替えは表を作り直さない（行 AX3）。相手が戻れば関係も戻る。関係はノードとの間にあり、「戻る」は、同じノードが `Hidden` から見えるようになるか、仮想化した並びの範囲に戻ることを言う。相手を作り直すと（`Show` を切って入れ直すと新しいノードになる）、`LabelledBy` などをもう一度呼ぶまで関係は無い
- **AccessKit への書き方:** labelled-by は `accesskit_node_push_labelled_by`（ヘッダー 1372 行目）、described-by は `accesskit_node_push_described_by`（1344 行目）、error-message は `accesskit_node_set_error_message`（1416 行目）、controls は `accesskit_node_push_controlled`（1316 行目）、active-descendant は `accesskit_node_set_active_descendant`（1408 行目）で書く
- **error-message を渡す時:** error-message は、節が `Invalid` の間だけ AccessKit に渡す。関係そのものは、`Invalid` でない間も持ち続ける（決定（[PR #1231 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1231#issuecomment-7642583397)））。WAI-ARIA 1.2 §6.7（aria-errormessage）は "User agents MUST NOT expose aria-errormessage for an object with an aria-invalid value of false." と定める。Windows の説明への折り込み（下の「説明」）も、`Invalid` の間だけ error-message の文字を使う。行 B9 の `Field` は知らせのノードをずっと error-message に持ち、`Invalid` だけを切り替えるので、誤りが出たり消えたりしても関係は変わらず、行 AX3 の「対象の下のノードの地図」を作り直さず、割り当ても無い（`docs/benchmarks/b9-form.md`）
- **Windows に出るもの:** controls は UIA の ControllerFor になる（`node.rs` 1044〜1053 行目）。active-descendant は、UIA のフォーカスをその節に移す（accesskit_consumer の `accesskit_consumer/src/tree.rs` 538〜541 行目）。相手は同じ AccessKit の木の中に要る（consumer 966〜971 行目）。開いているポップアップは同じ木の根の子なので（上の「a11y の木」）、欄から候補の一覧の選択肢も指せる。labelled-by は、節に名前が無い時だけ、相手の節の名前（`Label` の節は値）を名前にする（consumer 775〜794 行目）。described-by と error-message は出ない
- **active-descendant:** フォーカスを持つ入れ物の側から、`IReadOnlySignal<Element>` で渡す。`Element` は構造体で、`default`（`Element.IsNone`）がノードの無いことを表すので、null 許容にしない。アプリの `Signal<Element>` をそのまま渡せる。キーで選択肢を移るたびに `AccessibilityInfo` を作り直さず（打鍵ごとに情報を作らない、上の「文字の欄」と同じ理由）、Signal に書くだけにする。木がある間だけ Signal の変化を購読し、入れ物の節に自分だけの印を付ける。`default` の `Element` は「無し」である。GPUI は選ばれた子の側で宣言し、フォーカスを持つ祖先がある時だけ使う（zed v1.25.3 の `crates/gpui/src/elements/div.rs` 1365〜1371 行目）。その形では、ポップアップの中の候補は欄の子孫でないので指せない
- **比べたもの（Flutter は読んでいない）:** Avalonia の `AutomationProperties.LabeledBy` は `Control` を直に指す（12.1.4 の `src/Avalonia.Controls/Automation/AutomationProperties.cs` 228 行目）。名前が無い時に相手の名前を名前にし（`src/Avalonia.Controls/Automation/Peers/ControlAutomationPeer.cs` 102〜114 行目）、UIA の LabeledBy は「not yet implemented」である（`src/Avalonia.Controls/Automation/Peers/AutomationPeer.cs` 222 行目）

**Windows での折り込み（行 AX2 まで）:** described-by・error-message・invalid は Windows のどこにも出ない（上の「読まれない値」）。labelled-by は、相手の節の名前を 1 段だけ読む（consumer 766〜794 行目）。そこで XylemUI の a11y の木が、名前と説明を自分で作って節に書く。macOS と Linux のために、関係そのものも AccessKit に書く。

- **名前:** アプリの `AccessibilityInfo.Name`、labelled-by の相手の文字、部品の名前、中身のたたみ（上の「名前のたたみ」。区切りを持つノードは子の名前のつなぎ、上の「行の名前」）の順に、最初にあるものを名前にする（PR #881 のレビューの後、Issue #878 の Grill でオーナーが決定）。アプリが書いた 2 つ（名前と labelled-by）が、部品の既定の名前より先に来る。そのため a11y の木は、アプリの情報と部品の情報の名前を、合わせる前の 2 つの表（`AccessibilityTables` の `Info` と `Part`）から別々に読む。ARIA の名前の求め方（Accessible Name and Description Computation 1.2 の手順 2B）は aria-labelledby を aria-label（手順 2D）より先に使うので、アプリの名前と labelled-by の順が XylemUI と逆である。Avalonia の `ControlAutomationPeer.GetNameCore` は、`AutomationProperties.Name` が空白の時だけ LabeledBy の相手の名前を使い（12.1.4 の `src/Avalonia.Controls/Automation/Peers/ControlAutomationPeer.cs` 108〜118 行目）、この 2 つの順は XylemUI と同じである。相手の文字は、相手の節の名前か、節が無ければ相手の下の文字の葉を前順につないだもので、相手が複数なら呼んだ順に空白 1 つでつなぐ。XylemUI が名前を label に書くので、Windows では AccessKit の labelled-by からの名前は使われない（節の label が先、consumer 776 行目）
- **説明:** `Invalid` の間は error-message の相手の文字を先頭に、続けて `AccessibilityInfo.Description`、described-by の相手の文字を、空白 1 つでつないで説明にする。説明は UIA の FullDescription になる（`node.rs` 415〜421・1311 行目）
- **invalid:** error-message の相手が無い時、Windows では `Invalid` は何も伝わらない。名前にも説明にも言葉を足さない。UIA の IsDataValidForForm は行 AX2 で出す（Issue #878 の Grill でオーナーが決定）
- **割り当て:** 折り込んだ説明の文字列は、文字が変わった時だけ作る。説明が既にある文字列 1 つだけでできる時（`AccessibilityInfo.Description` だけ、error-message の相手の節の名前が文字列の時のその名前だけなど）は、その文字列をそのまま説明にし、作らない（行 Q23。[#1236 の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1236) でオーナーが決定）。相手の節の名前がバッファーにある時（文字から組んだ名前）は、名前を文字列にせず、説明の文字列を文字が変わった時だけ作る。そのため説明は、後で読まれた名前の文字列とは別の、同じ文字の文字列になる。名前は文字列を作らない（次の「名前のバッファー」）
- **名前のバッファー（Issue #1535。2026-12-22 にオーナーが推奨の「バッファーに持つ」を選んで決定、[Issue #1535 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1535#issuecomment-7933896695)）:** a11y の木が文字から組む名前、つまり中身のたたみ、labelled-by の相手の文字、子の名前のつなぎ（上の「行の名前」）は、組んだ文字を節ごとのバッファー（`char` の配列。先頭の 2 文字に長さを入れる）に写して持つ。前の名前とは文字で比べ、違う時だけ写す。バッファーは使い回し、名前が長くなった時だけ広げ、縮めない。そのため、名前が変わっても文字列を作らない。アプリの `AccessibilityInfo.Name` や部品の名前のように文字列で渡された名前は、その文字列のまま持ち、写さない。`AccessibilityNode.Name` は文字列の property のまま残す。バッファーの名前は読まれた時に初めて文字列にし、名前が変わるまでその文字列を持っておく。名前は、文字列かバッファーのどちらかを持つ 1 つの欄に入れる。文字列を渡された時と、バッファーの名前が文字列にされた時は、その文字列がバッファーと置き換わる。そのため、文字列の名前を持つ節はバッファーを持たない。Windows の経路（`Win32Accessibility` が AccessKit に label と、Text の節の value を書く所）は、文字列にせずにバッファーの文字を読み、自分の UTF-8 の配列に写して渡す。説明（上の「割り当て」）とリンクの名前は文字列のままで、説明が相手の節の名前 1 つだけでできる時は、その名前が文字列ならその文字列を使い、バッファーなら文字列にせず、説明の文字列を作る（上の「割り当て」と同じく、文字が変わった時だけ）。節の大きさは変わらない（x64 の JIT の Release で `AccessibilityNode` 1 つの割り当ては、前と同じ 288 B。文字列とバッファーを別の欄にすると 304 B だった）。費用は、名前を組む節ごとのバッファー（24 + 2 × (容量 + 2) B）で、その節が前に持っていた名前の文字列（22 + 2 × 長さ B）と、ほぼ置き換わる。比べたもの: WinUI は名前を持っておかず、UIA に聞かれた時に作る（`FrameworkElementAutomationPeer::GetNameCore`、microsoft-ui-xaml の `dxaml/xcp/dxaml/lib/FrameworkElementAutomationPeer_Partial.cpp` 440〜472 行目）。Avalonia は、部品が持つ文字列をそのまま返す（`TextBlockAutomationPeer.GetNameCore`、Avalonia 12 の `src/Avalonia.Controls/Automation/Peers/TextBlockAutomationPeer.cs` 29 行目）。XylemUI は AccessKit に先に渡す形なので（AccessKit の `TreeUpdate.nodes` は変わらない値も全部を載せる、`accesskit/src/lib.rs` 3209〜3214 行目）、聞かれた時に作る形は取れない。文字の葉は文字列を持たず、自分の配列に写して持つので（`TextLeaf.SetContent`）、Avalonia の形も、文字列で書いた葉にしか効かない
- **行 AX2 の後:** AccessKit が LabeledBy・DescribedBy・IsDataValidForForm を出すようになったら、説明への折り込みを続けるかを行 AX2 で決める。名前への折り込みは、Avalonia と同じく残す


**枠に付けた情報（Issue #1952）:** 部品が欄を囲む枠の箱を返す時、アプリが枠に `Accessible` で付けた情報は、枠がフォーカスを渡す先のノードが受ける。部品は §7.1「`Element.Focus()` と `IsFocused()`」と同じで、飾りの付いた文字の欄、AutoComplete、TokenField、OtpField、日付の欄、検索できる TreeSelect、EditableLabel と、つまみが 1 つのスライダー（つまみが受ける。Issue #2540）である。枠は役を持たず a11y の木に入らないので、この形が無いと、見える名札（`Field`）を付けない限り欄に名前を付けられなかった。

- **受けるノード:** フォーカスが移る先である。文字の欄では欄、EditableLabel では見えている方（ボタンか、編集中の欄）が受け、先が替わると情報も移る。日付の範囲では、2 つの欄を包む節が受け、始まりの欄は自分の名前（en では「Start Date」）を保つ（決定、[PR #2045 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/2045#issuecomment-8089630269)）。包む節は、§13.1 の問い 4 のとおり `Field` に包まれている時に役 Group になるほか、アプリの情報を受けている間も役 Group になる。情報の無い範囲は、今どおり組を作らない
- **受ける値:** 枠の情報の全部である（名前、説明、状態、キーなど）。先のノードにアプリが自分で付けた情報が上に来て、それが空けた値を枠の情報が埋める（部品の情報の上にアプリの情報を重ねる時と同じ重ね方。決定、[PR #2045 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/2045#issuecomment-8089629810)）。枠の中に枠がある時は、先に近い枠が上に来る（決定、[PR #2045 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/2045#issuecomment-8089630684)）
- **順:** 先のノードの名前と説明は、上の「名前」「説明」の順で決まる。アプリの名前はフォームの欄のラベル（labelled-by）より先に来て、説明は誤り、アプリの説明、ヘルプの順になる。枠の無い欄に付けた時と同じである
- **枠に役を付けた時:** 枠はその役の節になり、情報は枠のものとして残る。先には渡さない
- **仕組み:** 部品は、§7.1 のフォーカスの表に枠と先を登録する。範囲の 2 つの欄を包む節のように、フォーカスの先と情報の先が違う時は、別の表で情報の先を指す（枠がその節そのものの時も指す）。`UiTree` は、枠か先の情報が変わった時と先が替わった時に、先のノードの情報を作り直して覚え、その節に印を付ける。先から根まで親をたどり、先を指す枠の情報を重ねる。枠は先を中に持つ。表に無いノードは、空の表を見るだけである
- **比べたもの（Fluent v9 と Flutter は読んでいない）:** WinUI の `AutoSuggestBox` は、テンプレートを当てた時に、自分の `AutomationProperties.Name` を中の `TextBox` に写す（microsoft-ui-xaml `3f2cbed` の `dxaml/xcp/dxaml/lib/AutoSuggestBox_Partial.cpp` 277〜283 行目）。写すのは名前だけで、後の変更は追わない。Avalonia の `AutoCompleteBox` は、自分が役 Group の節になり、名前はその節に付く（`2d79ba5` の `src/Avalonia.Controls/Automation/Peers/AutoCompleteBoxAutomationPeer.cs` 38〜41 行目）。XylemUI の枠は節を持たないので、WinUI と同じく中の欄が受け、名前の外の値と後の変更も渡す

**ライブリージョン:** `AccessibilityInfo.Live` で宣言する。画面に出ない知らせを命令でその場に読ませる口は、下の「命令で読ませる口」（行 AX5）に書く。

- **役の無いノード:** 役の無いノードは a11y の木に入らないので、`Live` を付けてもどこにも届かない。`Polite` か `Assertive` を付けたノードに役が無い時は、Debug のビルドで不変条件の失敗にし、Release のビルドでは何もしない。中身の文字から名前を作るノードの下は調べない。その中の文字のノードは、役が無くても、上のノードの名前として読まれる（Issue #1740）
- **値:** `Off`・`Polite`・`Assertive` は `accesskit_node_set_live`（ヘッダー 2162 行目、値は 240〜242 行目）で書く。`Inherit`（既定）は、Alert なら Assertive、Status と Log なら Polite を書き、ほかの役では書かない。書かない節は、AccessKit が親の節の値を継ぐ（consumer 906〜910 行目）。AccessKit は役から既定の値を作らない（同じ行）ので、役の既定は XylemUI が書く。既定の値は WAI-ARIA 1.2 の alert・status・log の役の「Implicit Value for Role」（aria-live がそれぞれ assertive・polite・polite）に合わせた
- **UIA:** 値は LiveSetting に出る（`node.rs` 546〜553・1319 行目）。LiveRegionChanged のイベントは、名前を持ちライブの設定がオフでない節が足された時（`adapter.rs` 256〜263 行目）と、そういう節の名前かライブの設定が変わった時（同 313〜324 行目）に出る。名前の変化だけが引き金である
- **どの節に付けるか（Issue #1933）:** `Live` は、中身の全部を知らせとして読ませる節にだけ付ける。文字の節、または、中の文字の全部が 1 つの知らせである節（InfoBar、Toast、TeachingTip、StatusBar、タブの一覧の「見つからない」）である。格子や一覧のように、読ませたい名前のほかに項目を持つ節には付けず、名前と同じ文字を見せる文字の節に付ける。Windows 11 のナレーターは、`Live` を持つ格子の名前が変わると、中の項目も続けて読む（2026-12-26 にカレンダーで確かめた。月を変えるたびに 42 日が読まれた）。このカレンダーの升は、どれも Off にしてあった。NVDA は、イベントを出した節の名前だけを読む
  - 例外は役 Log である。行を持つが、役の既定で Polite になる（上の「値」）。足された行の節がこの値を継ぎ、その行だけを読ませるためである（下の「名前をたたむ理由」）。Log の節の名前は、行が足されても変えない。名前が変わると、Log の節もイベントを出す
  - 中の節の Off: 自分の設定を持たない節は親の設定を継ぎ、足された時や名前が変わった時に、それだけが別に読まれる。知らせの中のボタンのうち、別に読ませたくない物（閉じるボタンなど）には Off を書く（Issue #1935）。Off は、その節が自分で出すイベントを止めるだけなので、格子の升に書いても、上のナレーターの読みは止まらない
- **名前をたたむ理由:** Status と Alert は中身の文字をたたんで名前にする（上の役の表）。知らせの文字が変わると名前が変わり、イベントが出て、知らせの全部が読まれる。Log はたたまず、足された行の Text の節が親から Polite を継ぎ、足された時にイベントが出る。WAI-ARIA 1.2 で alert と status の aria-atomic の既定が true なのと同じ読まれ方になる
- **atomic:** 持たない。Windows の adapter は AriaProperties の `atomic` にしか書かない（`node.rs` 441〜444 行目）
- **費用:** 木がある間だけで、文字が変わった時だけ節を 1 つ直す（変わった節のある受け渡し 1 回で約 25 µs、上の「イベント」）
- **比べたもの（GPUI は読んでいない）:** Flutter は `liveRegion` を bool で持つ（3.47.8 の `packages/flutter/lib/src/semantics/semantics.dart` 1960 行目）。Avalonia の `AutomationLiveSetting` は Off・Polite・Assertive の 3 つである（12.1.4 の `src/Avalonia.Controls/Automation/AutomationLiveSetting.cs` 6〜26 行目）。XylemUI は、役の既定と親から継ぐことを残すために `Inherit` を足す

**命令で読ませる口（行 AX5、Issue #1768。問い 1・2・4・5 と、その後に聞いた呼び方・続けて出た知らせ・場面・閉じた窓は 2026-12-23 にオーナーが推奨の案を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7994726410)。オーナーが決めたのは各項目の「決定」の文だけで、「提案」と書いた所は作者の案である）:** 画面に出ない知らせ（「コピーしました」、閉じた InfoBar など）を、読み上げソフトにその場で読ませる。画面に出る文字は、今のとおりライブリージョンで読ませる。

- **呼ぶ相手（問い 1）:** 決定: 窓ごとに呼ぶ。Flutter は、窓を渡さない `SemanticsService.announce` を「複数の窓と両立しない」として非推奨にし、窓を渡す `sendAnnouncement(FlutterView view, …)` に替えた（flutter/flutter 3.47.8 の `packages/flutter/lib/src/semantics/semantics_service.dart` 51〜56・81〜95 行目）。ARIA の `ariaNotify` も、要素と document に付く（w3c/aria main の `index.html` 16827 行目からの `ARIANotifyMixin`。w3c/aria PR #2577 で 2026-02-11 に入った）。
- **重さ（問い 2）:** 決定: 普通と重要の 2 つ。ARIA の `priority`（"normal"・"high"）と同じである。決定: 普通の知らせが続けて出た時は、順に全部読ませる（UIA の All。2026-12-23 にオーナーが推奨の案を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997127720)）。OS への写し方は Core-AAM（w3c/aria main の `core-aam/index.html` 13207 行目から）に合わせ、重要の写し方と、下の Kind は、問いで聞いた普通の写し方と同じく Core-AAM に従った結果である。

  | 重さ | UIA の NotificationProcessing | AT-SPI の announcement | macOS の priority |
  | --- | --- | --- | --- |
  | 普通 | All | POLITE | Medium |
  | 重要 | ImportantAll | ASSERTIVE | High |

  UIA の Kind は Core-AAM と同じ ActionCompleted である（Core-AAM に従った結果）。UIA の列は、下の「Windows での届け方」の、替えた後の形で使う。Chromium の、途中を切るかの指定（`interrupt`）は、Chromium でもまだ実験のフラグ `AriaNotifyV2` の下にあり（chromium main の `third_party/blink/renderer/core/accessibility/aria_notification_options.idl`）、ARIA に無いので持たない。NVDA は、ImportantAll を今の話の次に読み（NVDA 2027.1 から、nvaccess/nvda master の `source/NVDAObjects/UIA/__init__.py` 2592〜2596 行目）、All を待ち行列の後ろに足す。
- **前面に無い窓（問い 4）:** 決定: 前面に無い窓からも出す。読むかどうかは読み上げソフトが決める。WinUI と Chromium も窓が前面かどうかを見ない。NVDA は、フォーカスのあるアプリと同じプロセスの通知は、どの窓からでも読み、違うアプリの通知は捨てる（同 2576〜2578 行目）。導いた: 聞いている client がいない時は出さず、文字の確保も呼び出しもしない。読む相手がいないので、利用者に見える違いは無く、仕事だけが減る。Windows では、読み上げソフトが窓の木をまだ聞いていない時である。WPF（dotnet/wpf main の `AutomationPeer.cs` 368〜384 行目の `HasRegisteredEvent`）と Chromium（chromium main の `ui/accessibility/platform/browser_accessibility_manager_win.cc` 181〜184 行目）も、聞く client がいない時は出さない。
- **部品（問い 5）:** 決定: WinUI と同じ分け方にする。WinUI が UIA の通知のイベントを出す場面は通知の口で出し、画面に出る文字はライブリージョンのままにする。決定: 次の表の 7 つの場面で読ませる（2026-12-23 にオーナーが推奨の案「WinUI と同じ 7 つ」を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997128621)）。表とライブリージョンのままの一覧は、WinUI のソースを読んで作った。部品は、WinUI と同じ Kind と Processing を、公開しない部品用の口で選ぶ（公開の口の重さは 2 つのまま）。

  | 部品の場面 | Kind | Processing | WinUI の行（microsoft-ui-xaml main 316f5db7） |
  | --- | --- | --- | --- |
  | InfoBar を開いた時（題と本文） | Other | 誤りと警告は ImportantAll、ほかは CurrentThenMostRecent | `controls/dev/InfoBar/InfoBarAutomationPeer.cpp` 26〜31・45〜57 行目 |
  | InfoBar を閉じた時（訳した「InfoBar dismissed」） | Other | 開いた時と同じ | 同 33〜43 行目、`InfoBar.cpp` 208〜212 行目 |
  | TeachingTip を開いた時 | Other | CurrentThenMostRecent | `TeachingTipAutomationPeer.cpp` 105〜113 行目 |
  | NavigationView のペインを開閉した時 | ActionCompleted | ImportantMostRecent | `NavigationView.cpp` 2170〜2174 行目。この通知は 316f5db7（2026-12-23 の main）にあり、227 コミット前の 3f2cbed9（2026-12-07）にはまだ無い |
  | 文字の欄が `MaxLength` に達して字を捨てた時 | ActionAborted | MostRecent | `dxaml/xcp/core/native/text/Controls/TextBoxBase.cpp` 806〜810 行目 |
  | Calendar の表示の月・年・十年を移した時（見出しの文字） | ActionCompleted | MostRecent | `dxaml/xcp/dxaml/lib/CalendarView_Partial.cpp` 1359〜1363 行目 |
  | Table の列の幅をキーで変えた時（新しい幅） | Other | MostRecent | `controls/dev/TableView/TableView_Keyboard.cpp` 179〜200 行目、`TableViewAutomationHelpers.h` 240〜253 行目 |

  - 今読ませる場面: 決定: 上の表のうち、今も読まれている 3 つ（InfoBar を開いた時、TeachingTip を開いた時、Calendar の見出し）は、今のライブの節のまま残し、AccessKit に通知の口が入った時に移す（2026-12-26 にオーナーが推奨の案を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8089964482)）。残りの 4 つ（InfoBar を閉じた時、ペインの開閉、文字数の上限、列の幅）は、今の届け方（下の「Windows での届け方」）で読ませる。重さは、WinUI の Processing が Important の物が重要、ほかは普通である（導いた）。
  - 続けて起きた時: 決定: 最初の 1 つはすぐ出し、続く間は出さず、止まってから最後の 1 つを出す（2026-12-26 にオーナーが推奨の案を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8089964817)）。最後の文が最初と同じなら出さない。決定: 止まったとみるのは、最後の変化から 0.5 秒後である（2026-12-26 にオーナーが推奨の案を選んで決定、[PR #2057 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/2057#issuecomment-8090640370)）。WinUI は MostRecent で、古い知らせを読み上げソフトに捨てさせる。今の届け方ではその指定ができないので、部品の側で減らす。4 つの場面は、公開しない `BurstAnnouncer` 1 つを使う。
  - 文（決定。2026-12-26 にオーナーが推奨の案を選んで決定、[PR #2057 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/2057#issuecomment-8090641210)。英語は WinUI の `Strings/en-us/Resources.resw` と `Microsoft.UI.Xaml.Common.rc` の文と同じで、日本語は XylemUI の訳）: 「InfoBar dismissed」「通知を閉じました」。「Navigation pane opened」「ナビゲーションのペインを開きました」と「Navigation pane closed」「ナビゲーションのペインを閉じました」。「not added because the maximum character count was reached.」「文字数の上限に達したため、追加されませんでした。」。「Column Name width: 150 pixels.」「列 Name の幅: 150 ピクセル」。
  - ペインの開閉で出す時（導いた）: 利用者が開閉した時だけである（開閉のボタン、Esc と背景、仕切りの Enter）。アプリの書き込み、窓の幅で形が変わった時、項目を選んで引き出しが閉じた時は出さない。WinUI も同じ分け方である（`NavigationView.cpp` 1885〜1888・4959〜4968 行目。仕切りは WinUI に無い）。
  - 列の幅で出す時（導いた。決めた場面が「キーで変えた時」なので）: Alt+左右、「列の幅を変更」の間の左右、Esc で戻した時、「内容に合わせる」をキーで選んだ時である。ドラッグでは出さない。WinUI は、ドラッグを離した時にも出す（`TableView_Keyboard.cpp` 207〜222 行目）。
  - 表の外の場面（決定、行 DG1h）: 編集できる表の、直せないセルで F2 を押した時に「読み取り専用」と読ませる（§13.1「読むだけのセル」）。利用者が列を動かした時は、列の名前と新しい位置と列の数を読ませる（§13.1「列の順」）。どちらも重さは普通で、同じ `BurstAnnouncer` を使う。

  ライブリージョンのまま: PropertyGrid・TabOverview（と、PR #1765 の TreeSelect・Cascader）の「見つからない」、StatusPage（§13.1）、Status・Alert・Log の役の節。通知の口へ移す部品は、前のライブリージョン（TeachingTip の Polite、Calendar の見出しの文字の Polite）をやめる。
- **呼び方（2026-12-23 にオーナーが推奨の案「先に引いておく」を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997010199)）:** 決定: ファイルのダイアログと同じく、窓の根が鍵 `Announcer.Current`（`Context<IAnnouncer>`、既定値なし）に、その窓へ出す `IAnnouncer` を置く。`IAnnouncer` のメソッドは `Announce(string message, AnnouncePriority priority = AnnouncePriority.Normal)` の 1 つで、`AnnouncePriority` は `Normal`・`Important` の列挙である。アプリは、`FileDialogs.Current`・`Launcher.Current` と同じく、部品を作る時か、ハンドラの中の `await` の前に引き（§6.0「ファイルのダイアログ」の「持ち主」、§2.13「引ける所」）、引いた物は `await` の後も呼べる。窓の外のコード（`XylemApp.Run` の `start` など）からは `WindowHandle.Announce(string message, AnnouncePriority priority = AnnouncePriority.Normal)` で呼ぶ。呼ぶのは UI スレッドだけで、フレームの道には入らない。決定: 型と鍵の名前は `Announcer.Current`・`IAnnouncer.Announce`・`AnnouncePriority`（`Normal`・`Important`）である（2026-12-26 にオーナーが推奨の案を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8088126048)）。空の文字は知らせにしない（導いた。読む物が無い）。決定: 閉じた窓の `IAnnouncer` と `WindowHandle` の `Announce` は、何もしない（2026-12-23 にオーナーが推奨の案を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-7997130071)）。閉じた後の `WindowHandle.SetState` が何もしないのと揃う（§6.0.1 の `WindowHandle`）。
  - なぜ鍵か: 主な使い方は、保存やコピーが終わった時の知らせで、`await` の後に呼ぶ。ハンドラは登録した Scope の中で動く（`src/XylemUI.Core/Input/WindowInput.cs` 1321 行目、`ActionDispatch.cs` 353 行目の `Scope.TryEnter`）が、`await` の後の継続には今の Scope が無い（§2.3「`await` の後」）。今の Scope から窓を探す static の口は、`await` の後で投げる。
  - 比べた形: Flutter は、呼ぶ側が窓（`FlutterView`）を渡す（`semantics_service.dart` 81〜95 行目の `sendAnnouncement`）。WinUI と WPF は、部品の automation peer で出す（WPF の `AutomationPeer.cs` 368〜384 行目の `RaiseNotificationEvent`）。Avalonia 12.1.4 と GPUI には命令で読ませる口が無い（下の「ほかのフレームワーク」）。
  - 採らなかった形: static の `Announcer.Announce` が今の Scope から窓を見つける形は、`await` の後で投げる（却下の記録「命令で読ませる口」）。
- **ほかの OS（2026-12-26 にオーナーが推奨の案「各 OS の土台の行へ移す」を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8091832020)。2026-12-23 の「同じ行で入れる」を置き換える）:** 決定: macOS の分は行 P06、Linux（AT-SPI）の分は行 P04 で、命令から出す。行 AX5 は Windows の分で終わる。その 2 つの OS で窓を出す土台がまだ無く、今は作れないためである。AccessKit の macOS の adapter には `NSAccessibilityAnnouncementRequestedNotification` を出す事象が（accesskit の `adapters/macos/src/event.rs` 28〜99 行目）、AT-SPI には `Announcement(String, Politeness)` が（`adapters/atspi-common/src/events.rs` 48 行目）もうある。どちらもライブリージョンの節が足された時に作るので、Windows の今の形と同じ節で足りる見込みである（それぞれの行で確かめる）。
- **InfoBar の二重の読み（提案。12-24 の窓の時間に NVDA と Narrator で確かめてから決める）:** InfoBar を開いた時に通知を出すので、InfoBar の節の Live は Off にし、役（Alert・Status）が継がせるライブの読みで二重に読まれないようにする。中のボタンも Off を継ぐので、通知の文に、題と本文に続けて操作の名前を入れる（操作も読ませることは決定、[Issue #1935](https://github.com/YUKIKEDA/XylemUI/issues/1935#issuecomment-8069837913)）。「閉じる」は入れない。二重に読まれないことは、窓の時間に NVDA と Narrator で確かめる。
- **Windows での届け方（問い 3。2026-12-26 にオーナーが推奨の案を選んで決定、[Issue #1768 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1768#issuecomment-8089185882)）:** 決定: 今は、知らせごとに見えないライブの節を 1 つ足して読ませる。AccessKit に通知の口が入ったら、UIA の通知のイベントに替える。アプリの口は、替えても同じである。
  - 測ったこと（CI の windows-latest、NVDA 2026.3.2、枝 `spike/1768-announce` の run 51920289091 と 51923265736、各 2 ジョブ）:

    | 出し方 | NVDA |
    | --- | --- |
    | 対照: WPF の部品の peer の `RaiseNotificationEvent` | 読んだ |
    | 窓のホストの provider（`UiaHostProviderFromHwnd`） | イベントが来ない（戻り値は S_OK） |
    | XylemUI が作る provider（窓のホストなし、あり、木の根の形） | 同上 |
    | 1 px の子の窓と、その provider（見える、隠す、木の根の形） | 同上 |
    | AccessKit の節の provider（プローブの中で、AccessKit が渡す provider を横取りした） | 読んだ |
    | 見えないライブの節を、知らせごとに 1 つ足す | 読んだ。同じ文の 2 回目も読んだ |
    | 見えないライブの節 1 つの文を書き換える | 同じ文の 2 回目と、続けて出した 2 件の 1 件目を読まない |

  - 今の形: 窓の節の下に、知らせを持つ `GenericContainer` の節を 1 つ、いつも置く（UIA の木には出ない）。知らせは、その子の Label の節で、値が知らせの文、live が重さである（普通は Polite、重要は Assertive）。画面の上の位置は持たない。木を聞かれていない窓では、節を作らず、何も確保しない。
  - 1 件ずつ別の更新で渡す。1 つの更新に 2 件を入れると、AccessKit はイベントを逆の順に出し、NVDA は後の知らせを先に読んだ（2 ジョブとも）。
  - 決定: 知らせの節は 5 秒で木から外す（2026-12-26 にオーナーが推奨の案を選んで決定、[PR #2057 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/2057#issuecomment-8090592339)）。読み上げソフトはイベントの後に文を取りに来るので、忙しくて遅れても読めるだけ残す。残っている間は、読み上げソフトの木をたどる操作で、その文に行き当たることがある。採らなかった案:
    - 次の知らせが出るまで残す: タイマーが要らない。最後の知らせは、次が出るまでいつまでも木に残り、古い文に行き当たる。続けて出た時は、前の節がすぐ外れるので、忙しい読み上げソフトが前の文を取り損ねることがある。
    - もっと短くする（1 秒など）: 行き当たる時間は短くなる。読み上げソフトが忙しい時に、取り損ねやすくなる。CI の NVDA は、0.1 秒で外した節も読んだ。Narrator と、忙しい時の NVDA では測っていない。
  - Issue #872 で却下した形との違い: 却下したのは、窓ごとに隠した節 1 つを置き、その名前を書き換える形である。上の表の最後の行のとおり、同じ文の 2 回目が読まれない。今の形は知らせごとに新しい節を足すので、同じ文でも変化になる。
  - 替えた後の形: 窓の節の provider から、上の表の Kind と Processing で通知のイベントを出す。部品の Kind と Processing の区別（MostRecent など）は、ライブの節では伝えられず、この時に使えるようになり、上の「続けて起きた時」の減らし方は MostRecent に替える。activityId は空にせず、知らせごとに別の値にする。対照の WPF で、同じ値の 2 件を間を空けずに出すと 2 件目が来ないことがあり（同じ名前では 4 ジョブ中 3、空では 2 ジョブ中 1）、別々の値では 2 ジョブとも両方来た。空のままでは「順に全部読ませる」の決定を守れない。AccessKit 0.35.1 の節の provider は `pub(crate)`（`adapters/windows/src/node.rs` 805 行目）で、accesskit-c 0.23.2 にも取る関数が無い。上流への依頼は、オーナーが出す。
  - まだ確かめていないこと: Narrator が読むか。読んでいる途中の知らせを、重要な知らせが切るか（CI の NVDA は音を出さず、すぐ読み終わる）。
- **ほかのフレームワーク（Issue #1768 の比べる点）:**
  - Avalonia 12.1.4: 命令で読ませる口は無い。部品の `AutomationProperties.LiveSetting`（`src/Avalonia.Controls/Automation/AutomationProperties.cs` 239 行目）が Off でない時、名前が変わると `LiveRegionChanged` を出すだけである（`src/Windows/Avalonia.Win32.Automation/AutomationNode.cs` 267〜271・296〜299 行目）。`UiaRaiseNotificationEvent` は呼ばない（`UiaCoreProviderApi.cs` に無い）。
  - GPUI（zed 8dd255c3 の `crates/gpui`、0.2.2）: 命令で読ませる口も、ライブリージョンを付ける口も無い。`div` の読み上げの口（`src/elements/div.rs` 1310〜1475 行目の `role`・`aria_label` など）に live の口は無い。
  - Flutter: 窓を渡す `sendAnnouncement`（上の問い 1）。WinUI・WPF: 部品の peer の `RaiseNotificationEvent`（上の Windows の provider）。
- **試験（文ごと）:**
  - 重さの写し方: 普通が Polite、重要が Assertive の節になる試験（AccessKit に渡す更新を読み返す）。
  - 呼ぶ相手: 部品を作る時に引いた `Announcer.Current` を、ハンドラの `await` の後に呼んでも、その窓に出る試験。持ち主のある窓の中で引けば、その窓に出る試験。`WindowHandle.Announce` がその窓に出る試験。窓の外で `Announcer.Current` を引くと例外になる試験。閉じた窓の `IAnnouncer` が何もしない試験。UI スレッドの外から呼ぶと例外になる試験（どれもヘッドレス）。
  - 聞く client がいない時: 何も確保せず、更新を渡さない試験。
  - 前面に無い窓: 前面でない窓から呼んでも出る試験（ヘッドレス）。
  - 順と繰り返し: 1 件ずつ別の更新で渡し、しばらくして木から外れる試験。NVDA の試験で、同じ文の 2 回が 2 回とも読まれ、続けて出した 2 件が出した順に読まれること。
  - 部品: 表の各場面が、その Kind・Processing・文字で 1 回だけ出す試験と、ライブリージョンのままの部品が通知を出さない試験。Windows では、CI で UIA の client（`AddNotificationEventHandler`）が、表の場面の通知を受ける試験。NVDA の試験（行 Q27 の形）で、InfoBar の開閉と TeachingTip の知らせが読まれ、二重に読まれないこと。
  - macOS（行 P06）と AT-SPI（行 P04）: AccessKit の adapter が announcement の事象を出す試験。

**深さ・位置・数:** `Level`・`PositionInSet`・`SizeOfSet` は 1 から数える整数で、0 は「無し」、負は `ArgumentOutOfRangeException` にする。検査は init アクセサーで行い、`with` の式でも効く。UIA と ARIA は 1 から数え、Avalonia の `PositionInSet`・`SizeOfSet` も `int` である（`AutomationProperties.cs` 266・282 行目）。

- **AccessKit への書き方:** AccessKit の level と position-in-set は 0 から数える（`lib.rs` 2291〜2292・2308〜2309 行目）。Core の節が 1 を引いた値を持ち、ブリッジがそれをそのまま `accesskit_node_set_level`・`accesskit_node_set_position_in_set`（ヘッダー 2018・2032 行目）で書き、adapter が 1 を足して UIA の Level と PositionInSet に出す（`node.rs` 682〜687・695〜700 行目）
- **数は入れ物に:** AccessKit の size-of-set は項目でなく入れ物に書く（`lib.rs` 2299〜2300 行目）。adapter は、項目から上へ最も近い、数を持つ祖先の値を読む（`node.rs` 689〜693 行目、consumer 629〜641 行目）。そこで `SizeOfSet` は入れ物に付ける。項目に付けた `SizeOfSet` は、その項目の子の数として読まれる
- **仮想化した並び:** 並びの節の数と行の位置は今までどおり `IVirtualHost` から書く（上の「仮想化した並び」）。アプリが値を付けた時は、ほかの欄と同じくアプリの値を使う（Issue #878 の Grill でオーナーが決定）
- **候補の一覧と Select の一覧（Issue #1611）:** 行は、見える分だけを作る候補の一覧でも、絞り込みの後の候補の中の位置を持つ。一覧の箱は、作った行の数でなく、残った候補の数を持つ。値は、部品が Core の内部の口（`UiTree.SetAccessibilityPlace`）に int で渡す。スクロールや絞り込みで行の候補が替わるたびに `AccessibilityInfo` を作り直さないためである（下の「位置と数の口」の理由と同じ）。アプリと部品の `AccessibilityInfo` が値を与えた時は、その値が勝つ。WinUI の ComboBox と ListView の項目も、アプリの値が無ければ一覧の中の位置と数を計算して返す（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/ItemAutomationPeer_Partial.cpp` 869〜923 行目）
- **メニューの項目とラジオボタン（決定、2026-12-23、[Issue #1623](https://github.com/YUKIKEDA/XylemUI/issues/1623)）:** メニューの項目（ふつう、チェック、ラジオ、サブメニューを開く項目）と、RadioGroup・SegmentedButton・SwatchPicker のラジオボタンも、位置と数を伝える。WinUI のメニュー（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/MenuFlyoutPresenter_Partial.cpp` 1091〜1200 行目）と RadioButtons（`controls/dev/RadioButtons/RadioButtons.cpp` 273〜274 行目）も伝え、Chrome も両方を組の中の位置を数える役に入れている（`ui/accessibility/ax_role_properties.cc` の `IsItemLike`）
  - 数え方: 見えている項目を木の順に数える。区切りと隠れた項目は数えず、使えない項目は数える（WinUI のメニューと同じ）。項目が増減したり、隠れたり、現れたり、a11y の木から外れたり（`Excluded`）、戻ったりした時に数え直す。変化は、変わったノードから上へ見て最も近い組だけに伝える（`UiTree.TrackItems`）ので、組の外の変化（一覧のスクロールなど）では数え直さない。選択が変わっただけでも数え直さない（項目の数に比例する仕事を、選ぶたびにしない）。値は上と同じ `UiTree.SetAccessibilityPlace` に渡す
  - 提案（オーナーの確認待ち）: 隠れたラジオボタンも数えない。WinUI の RadioButtons は項目の並びの番号と総数を書くので、隠れた項目も数える
  - 付けないもの: 複数を選べるか、空を許す SegmentedButton は、役 Toolbar と Button なので組ではない
  - 提案（オーナーの確認待ち）: メニューバーの項目には付けない（WinUI の `MenuBarItemAutomationPeer.cpp` は位置を返さない）。Chrome は違い、メニューバーも位置を数える組に入れている（`ui/accessibility/ax_role_properties.cc` の `IsSetLike`）
- **見出し:** Heading の深さは `Level` で書く。ほかの節と同じく 1 を引いた値が渡るので、UIA の Level は正しい（`node.rs` 695〜700 行目が 1 を足す）。AriaProperties の `level` は、adapter が AccessKit の値をそのまま書く（`node.rs` 500〜502 行目）ので、1 小さくなる。これは上流の食い違いで、直すのは行 AX2 である（PR #881 のレビューの後、Issue #878 の Grill でオーナーが決定）。UIA の HeadingLevel も行 AX2 で出す
- **平らに並べたツリー:** 兄弟の組ごとに数を持たせるには、a11y の木の中で TreeItem を深さごとに入れ子にする必要がある。行 B4 の Grill の 2 巡目の 11 で、入れ子にすると決まった（Issue #1095 のコメント https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7454781311 ）。TreeItem は親の TreeItem の下に入れ子にし、Active の行の祖先の行が作られていない時（スクロールで上に出た時）は、その祖先の節を、行のノードなしで、キーと名前（ツリーが受ける行の名前を返す関数）から書く。位置と数は兄弟の組で数え、数は親の節に書き、`Level` も書く。WinUI の TreeView の peer が節の木から位置と数と深さを出す値（`controls/dev/TreeView/TreeViewItemAutomationPeer.cpp` 110〜161 行目）と同じになる。グループの見出しのある一覧（2 巡目の 9）も、同じ仕組みで項目を Group の下に入れ子にする。この節を書く口は行 B4 の実装の 1 つ目で Core に足した。a11y の段の費用は行 B4 の「測ること」の 10 で測る。
  - **Core の口（行 B4 の実装の 1 つ目の問い 15 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7457613081)）:** `VirtualOptions.AccessibleParent` が項目の番号から a11y の親の項目の番号（無ければ -1、リストの節の子）を返し、`VirtualOptions.AccessibleItem` が行を作っていない祖先の節の値（役・名前・`Level`・位置・数・開閉）を返す。位置・数・深さは部品が数える。深さは行の `Accessible` と `AccessibleItem` に書く。`AccessibleParent` を渡したリストは、平らな一覧の既定の位置と数（上の「数は入れ物に」）を書かない
  - **位置と数の口（行 B13 でオーナーが問い 15 を変えた、[Issue #1229 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1229#issuecomment-7642646513)）:** 位置と数は、部品が `VirtualOptions.AccessiblePlace`（項目の番号から、a11y の親の中での位置。1 から数え、0 は無し）と `VirtualOptions.AccessibleCount`（項目の番号から、a11y の子の数。0 は無し。番号 -1 はリストの節の数）で int のまま返し、Core が節に書く。位置は項目の節に、数は入れ物の節に書く（上の「数は入れ物に」）。入れ物は、親の行の節、行を作っていない親の節（`AccessibleItem` の節）、リストの節である。行の `Accessible` や `AccessibleItem` が位置や数を与えた時は、ほかの欄と同じくその値が勝つ。
    - 理由: 位置と数を `AccessibilityInfo`（変えられない型、行 B13 の時に 1 つ 128 B。行 AX4 は表の欄を参照の後ろにまとめた、「AX4 で足す形」の問い P11）で渡すと、部品が位置ごと、選ばれているかごとに記録を作って持つことになる。行 B4 の 4b のグループの一覧は、記録を 1,024 まで持ち、それより大きいグループではキーの 1 歩ごとに 128〜384 B を割り当てた（`docs/benchmarks/b4b-listbox.md`、Issue #1229）。int で渡せば記録は要らず、どのグループの大きさでも割り当てない。WinUI も記録を持たず、UIA に問われた時に、パネルのグループの情報から位置と数を計算して返す（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/ItemAutomationPeer_Partial.cpp` 869〜923 行目から `ItemsControlAutomationPeer_Partial.cpp` 1011〜1102 行目の `GetPositionInSetHelper`・`GetSizeOfSetHelper`）。AccessKit はアプリが与えた値だけを使い、計算しない（accesskit-v0.25.1 の `accesskit_consumer/src/node.rs` 643〜651 行目、「TODO: compute this if it is not provided (#9)」）
    - 実装の 4 点（PR #1238 のレビューの後、2026-12-12 にオーナーが「4 点ともこの形で決める」と決定、[PR #1238 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1238#issuecomment-7645138225)）: (1) 行の `Accessible` や `AccessibleItem` の情報が位置や数を与えた時は、関数より情報の値を使う。(2) 関数が返す 0 以下の値は「無し」とみなす。(3) `AccessibleCount` に渡す番号 -1 は、リストの節を指す。(4) TabStrip も、タブの数をタブでなく帯の節に書く（グループの一覧と同じ「数は入れ物に」の直し）
    - 関数は a11y の段が節を書くたびに呼ぶ。部品は持っている番号の表から返し、呼ぶたびに数えない。兄弟を数えるのは部品のままで、問い 15 (b) で退けた「Core が数える」形とは違う
  - **節の作り方:** a11y の段は、作る範囲の中の行とフォーカスを持つ行から親をたどり、行の節を親の行の節の下に置く。親の行を作っていなければ、その項目の節を、行のノードなしで `AccessibleItem` から書く（無ければ名前の無い Group）。行を作っていない節は、項目のキーで同じ節の番号を保つので、スクロールしても AccessKit の節は作り直されない。その節の矩形は、最初の行の交差軸の矩形と、項目の位置（`PositionOf` の見積もり）と長さから書く。作る範囲の外へ出た行と、子の行を持たなくなった祖先の節は、次の a11y の段で外す。上に残る行（§3.4.2）は、作る範囲の中なら元の行の節が、上に残る場所の矩形で使われる。範囲の外なら、行を作っていない項目と同じ節で書く。どちらでも、節は 1 つである。行の箱が、それ自体も入れ子にするリストの時は、その行の節が 2 つの並びを持つ。先に自分のリストの項目、後に外のリストで行の下にある項目を置く（2026-12-23 にオーナーが推奨の案「行の中の一覧が先」を選んで決定、[PR #1834 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1834#issuecomment-8013756507)）。自分のリストの項目は行の中身なので、行の子と同じく先に読む
  - **入れ子にするリストは子を切り抜かない（行 B4 の実装の 1 つ目の問い 17 で決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7459068871)）:** スクロールする箱の節は、ふだん `ClipsChildren` を持つ。AccessKit は、子を切り抜く節の子のうち、自分の矩形も前後の兄弟の矩形も親の矩形の外にある子を、その子孫ごと UIA に出さない（accesskit_consumer 0.39.1（タグ accesskit-v0.25.1）の `accesskit_consumer/src/filters.rs` 54〜92 行目）。入れ子にすると、ビューポートより上にある親の項目の節（矩形は親の行の 1 行分）が、見えている行をまとめて抱える。親に兄弟が無いか、兄弟も外にあれば、見えている行まで UIA から消える。そこで、`AccessibleParent` を渡したリストの節には `ClipsChildren` を付けない。作る範囲の中の行（見える範囲と前後の `CacheExtent`）と祖先の節は、ビューポートの外にあっても UIA に出る。WinUI と Avalonia も、作った行を、画面の外のものも含めて UIA に出す（AccessKit には `IsOffscreen` が無いので、外にあることは伝わらない）。WinUI（`.repos/microsoft-ui-xaml` の 3f2cbed9）の `dxaml/xcp/dxaml/lib/FrameworkElementAutomationPeer_partial.cpp` 241〜300 行目 `GetChildrenCore` と `GetAutomationPeerChildren` は子の要素をすべて peer にし、外すのは 810〜831 行目 `ChildIsAcceptable` が見る `Visibility` と閉じた Popup だけで、切り抜きでは外さない。画面の外であることは IsOffscreen で伝え（同 595〜598 行目 `IsOffscreenCore`）、`dxaml/xcp/core/core/elements/FrameworkElementAutomationPeer.cpp` 175 行目からの `IsOffscreenHelper` が切り抜いた後の矩形が空かどうかで決める。Avalonia（`.repos/avalonia12` の 2d79ba55）も `src/Avalonia.Controls/Automation/Peers/ControlAutomationPeer.cs` 80〜100 行目 `GetChildrenCore` で見える子をすべて peer にし、248〜259 行目 `IsOffscreenCore` で外にあることを伝える
    - **列で階層を見せる一覧の箱も子を切り抜かない（Issue #1434 でオーナーが決定、2026-12-19）:** 列の表示（§13.1「列で階層を見せる一覧」）の箱は横にスクロールし、列と各列の箱は a11y の節にならないので、すべての列の項目（TreeItem）の AccessKit の親は Tree の節になる。この箱に `ClipsChildren` を付けると、上の `filters.rs` が、横にスクロールして箱の左の外に出た列の項目を外す。行 B10 の見本（`samples/Columns`、道筋の深さ 4、列の幅 200、箱の幅 560）の UIA の木では、根の列（Documents・Music・Pictures）と 2 つ目の列（Work）の項目が消え、Letters は次の兄弟 Reports が箱に重なるので残った（PR #1430）。ヘッドレスの a11y の木には 14 の項目がすべてあり、子の位置のずれは (-440, 0) だった。そこで、入れ子にするリストと同じく、列の表示の箱の節には `ClipsChildren` を付けない。Core は、持ち主（`AccessibleOwner`、§13.1「列をまたぐ a11y の入れ子」）を中に持つスクロールする箱すべてに `ClipsChildren` を付けない。持った節は持ち主の所に無く、外に出た持ち主が見えている節を抱えるからである。列の表示の箱は、道筋の行を持ち主として中に持つ。木に載る項目は、道筋の列の数と、各列が作る範囲の行（各列は `VirtualFor` で縦に仮想化している）で上限があり、Core の木と同じ大きさになる。画面の外にあることは、WinUI と Avalonia と同じく、項目の「画面外」の状態で伝える。ただし、同梱の AccessKit（accesskit-v0.25.1、`accesskit_windows` 0.35.1）にはこの状態が無い。`adapters/windows/src/node.rs` 1306〜1330 行目の `properties!` に IsOffscreen は無く、`.repos/accesskit` のどこにも `offscreen` の語は無い。AccessKit の `hidden` は節を子孫ごと UIA から外す（`accesskit_consumer/src/filters.rs` 22 行目）ので、代わりにならない。そのため、状態を上流に足して同梱の版を上げるまでは、画面の外の項目も外にあることを伝えずに UIA に出る。上流に足すのは行 AX2 である。この状態は部品を区別せず、子を切り抜かない箱すべてに当てる。入れ子にするリストの、ビューポートの外の行と祖先の節にも同じく付ける（WinUI の `IsOffscreenHelper` と Avalonia の `ControlAutomationPeer.cs` 248〜259 行目は、どちらも切り抜いた後の矩形が空なら画面外とする。AX2 を待つことと、この範囲は、[PR #1437 でオーナーが決定](https://github.com/YUKIKEDA/XylemUI/pull/1437#issuecomment-7863196177)、2026-12-19）

**向き:** `Orientation` は `None`・`Horizontal`・`Vertical` の列挙で、`None` は書かない。ほかは `accesskit_node_set_orientation`（ヘッダー 2177 行目、値は 256・260 行目）で書き、UIA の Orientation に出る（`node.rs` 568〜574・1322 行目）。書かない時、AccessKit は ListBox を縦、TabList を横とする（consumer 587〜597 行目）。

**描く関数の節（もとはチャートの行 CH1 から送られた口、Grill の 4 巡目でオーナーが決定、Issue #868）:** 描く関数（`DrawFunc`）で描くノード（アプリが自分で描く図の描画域）が、自分の子の a11y の節を足す口を、この行で入れる。今の a11y の木は、1 つの `UiNode` から子の節を作るのを、テキストのリンクの範囲だけで行う（上の「v1 の契約」）。形は次のとおりにする（Issue #878 の Grill でオーナーが決定）。

```csharp
public delegate void AccessibleChildrenFunc(AccessibleChildren children, Rect bounds);   // bounds はノードの箱（ノードの座標）
public static Element AccessibleChildren(this Element element, AccessibleChildrenFunc build);

public sealed class AccessibleChildren
{
    public void Add(int key, Rect bounds, AccessibilityInfo info);     // 葉の節（点、棒）
    public void Begin(int key, Rect bounds, AccessibilityInfo info);   // 子を持つ節（系列）。End で閉じる
    public void End();
}

public static Element ActiveDescendant(this Element element, IReadOnlySignal<int?> childKey);   // 自分の子の節を key で指す。null は無し
```

- **呼ぶ時:** a11y の段が、木がある間だけ、ノードの節を直す時に呼ぶ。木が無ければ呼ばない。関数が読んだ Signal が変わると、ノードに印を付ける（木がある間だけ購読する）
- **節の id:** 同じノードの中で同じ `key` の節は、作り直しても同じ AccessKit の id を使う。`key` が重なれば Debug のビルドで不変条件の失敗にする。Release のビルドでは最初の節を残し、後の節（とその子）を捨てる
- **役:** 役の無いノードに `AccessibleChildren` を付けると、そのノードは Group の節になる。子の節を持たない役（上の役の表の「子なし」と Image・Slider など）を明示したノードに付けると、Debug のビルドで不変条件の失敗にし、Release のビルドでは子の節を作らない（PR #896 の Grill でオーナーが決定）
- **スクロール:** 関数の座標はノードの箱で、スクロールでは動かない。ノードがスクロールする箱なら、子の節の位置からスクロールのずれを引き戻して書く（AccessKit は箱の子をずれの分動かす）
- **操作:** 子の節は操作を持たない。ScrollIntoView はノード自身を見える所まで動かす。キーで点を移る描画域は、フォーカスをノードに持ち、`ActiveDescendant` の key を取る形で子の節を指す。key の節がその時に無ければ「無し」とする（Issue #878 の Grill でオーナーが決定）
- **比べたもの（Avalonia は読んでいない）:** GPUI は、要素が prepaint の後に合成の子の節を足す（zed v1.25.3 の `crates/gpui/src/window/a11y.rs` 67〜82 行目、`crates/gpui/src/element.rs` 123〜137 行目の `a11y_synthetic_children`）。Flutter の `CustomPainter` は `semanticsBuilder` で、箱と `SemanticsProperties` と key を持つ節の一覧を返す（3.47.8 の `packages/flutter/lib/src/rendering/custom_paint.dart` 26・222・307〜354 行目）

**AX4 で足す形（行 AX4 の問い 1〜9 でオーナーが決定、[Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7652058231)、問いの全文と選ばなかった選択肢は[同じ Issue の補い](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7652237394)、Issue #1292）:** 上流の AccessKit を待たずに XylemUI が木に書けるもの（表の行と列の番号・数・広がり・並び、ショートカットとアクセスキー、スクロールの操作）を、行 B4 の表の実装（7 つ目）の前に入れる（行 B4 の Grill の 1 巡目の 20、Issue #1095）。上流の行は、同梱の accesskit-c 0.23.2 の `Cargo.lock` が使う版（accesskit 0.25.2・accesskit_windows 0.35.2・accesskit_macos 0.27.2・accesskit_atspi_common 0.21.1）のタグで読んだ。ヘッダーの行は accesskit-c 0.23.2 の `include/accesskit.h`、`lib.rs` は accesskit_windows-v0.35.2 のタグの `accesskit/src/lib.rs` である。「問い N」と書いた所は問い 1〜9 で、「問い PN」と書いた所は、PR #1293 のレビューの後に出した問い P1〜P12 で、オーナーが決めた（どれも推奨のとおり。問いと選択肢と推奨は [Issue #1095 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1095#issuecomment-7652359691)）。

- **前提の訂正:** 行 AX2 から分けた時（Grill の 7 巡目、Issue #912）と行 B4 の 1 巡目の 20 は、「macOS と Linux の adapter が読む」ことを前提にしていた。同梱の版の `adapters/macos/src` と `adapters/atspi-common/src` には、row_index・column_index・row_count・column_count・keyboard_shortcut・access_key・sort_direction・スクロールの操作（`Action::ScrollUp` など・SetScrollOffset）を読むコードが無い（タグ accesskit_macos-v0.27.2 と accesskit_atspi_common-v0.21.1 で `git grep` して 0 件）。Windows の adapter は sort_direction だけを AriaProperties の `sort` に書く（`adapters/windows/src/node.rs` 514 行目）。スクロールの操作を送る adapter は Android と iOS だけである。値は今、どのデスクトップの読み上げソフトにも届かない。それでも、3 つとも表の実装の前に入れる（問い 1）。部品と表の公開の面を、値が読まれるようになってから変えずに済むからである。Windows で読まれるのは行 AX2 の上流の変更が入ってからである。macOS と Linux では、行 P06 と P04 が、その時の同梱の adapter がこれらの値を読むかを確かめ、読まないものを行 AX2 の上流への提案に足す
- **持ち方:** 欄は付けたノードだけの表の `AccessibilityInfo` と、a11y の木の節の、まれな値の側（`AccessibilityNodeMore`）に置く。`UiNode` は大きくならない。ただし行の番号（`RowIndex`）だけは、`PositionInSet` と同じく節の本体に置く。仮想化した表の行はどれも番号を持つので、まれな値の側に置くと、スクロールで作る行ごとに側の記録を 1 つ割り当てるからである（PR #1301 のレビュー）。アプリの情報と部品の情報は、ほかの欄と同じくアプリの値が勝つ
- **`AccessibilityInfo` の大きさ（問い P11）:** 9 つの欄を平らに足すと、`AccessibilityInfo` の 1 つは 128 B から 168 B になる（今の版と足した版の Core で、`new AccessibilityInfo()` 1,000 個の `GC.GetAllocatedBytesForCurrentThread` の差を 1,000 で割った値）。表のセルとメニューの項目しか使わない値で、`.Accessible` を付けたすべてのノードの記録が 40 B 大きくなる。そこで、表の 7 つ（番号・数・広がり・並び）は、使うノードだけが持つ記録 `SemanticsTable`（変えられない型）への 1 つの参照 `Table` の後ろにまとめる。ショートカットとアクセスキーは、ボタンとメニューの項目が使うので平らに置く。この形の大きさは実装の PR で同じ方法で測る（計算では 8 + 8 + 4 B を足して約 152 B）。アプリと部品の `Table` は、ほかの欄と同じく欄ごとに合わせ、アプリの 0（`None`）でない値が勝つ。両方が `Table` を持つ時だけ、合わせた記録を作る

**表の行と列（問い 2・3）:** `RowIndex`・`ColumnIndex`・`RowCount`・`ColumnCount`・`RowSpan`・`ColumnSpan` は `int`、`SortDirection` は `SemanticsSortDirection` で、7 つとも `AccessibilityInfo.Table`（`SemanticsTable`）の欄である（問い P11）。

- **起点と検査:** 番号（`RowIndex`・`ColumnIndex`）は 1 から数え、0 は「無し」とする（問い 2）。数と広がり（`RowCount`・`ColumnCount`・`RowSpan`・`ColumnSpan`）も 0 が「無し」である。6 つとも、負は `ArgumentOutOfRangeException` にする。検査は init アクセサーで行い、`with` の式でも効く（`Level`・`PositionInSet` と同じ、上の「深さ・位置・数」）。AccessKit の番号は 0 から数える（`lib.rs` 2266〜2281 行目）ので、Core の節が 1 を引いた値を持ち、ブリッジが `accesskit_node_set_row_index`・`_column_index`（ヘッダー 1990・1997 行目）で書く（問い 2）。数と広がりは、そのまま `accesskit_node_set_row_count`・`_column_count`・`_row_span`・`_column_span`（1976・1983・2004・2011 行目）で書く。WinUI の TableView の peer は行を元の並びの番号、列を見えている列の番号（どちらも 0 から）で UIA に出す（microsoft-ui-xaml 3f2cbed の `controls/dev/TableView/TableViewAutomationPeer.cpp` 881〜900・1357〜1374 行目）。UIA の GridItem は 0 から数えるが、公開の欄は ARIA（aria-rowindex は 1 から）と XylemUI のほかの欄に合わせる
- **数は表に、番号は行とセルに:** `RowCount`・`ColumnCount` は表（Table・Grid・TreeGrid）の節に、`RowIndex` は行の節に、`ColumnIndex` と広がりはセル（Cell・GridCell・ColumnHeader・RowHeader）の節に付ける。どこに付けても検査はしない（AccessKit も役を見ない）
- **仮想化した行:** 仮想化した並びの行のうち、役が Row の行には、Core が項目の番号に 1 を足した値を `RowIndex` として書き、アプリか部品の値が勝つ（問い 3）。Flutter の `indexInParent`（3.47.8 の `packages/flutter/lib/src/semantics/semantics.dart` 2890〜2900 行目）も、並びが項目の番号を書く。範囲の外の行は木に無いので、`RowCount` は表の節に部品が書く
- **部品が番号を与える口（問い P10）:** 先頭の列の見出しの行を数えない表（上流の #10 の計画、下の「行 AX2 まで待つもの」）などでは、部品が項目の番号と違う値を与える。行の `Accessible`（`AccessibilityInfo`）で与えると、部品が行ごとに記録を作る。行 B13 は、位置と数を同じ形で渡した時に部品が記録を 1,024 まで持ち、キーの 1 歩ごとに 128〜384 B を割り当てたので、int を返す `VirtualOptions.AccessiblePlace`・`AccessibleCount` に変えた（上の「位置と数の口」）。同じ理由で、`VirtualOptions.AccessibleRowIndex`（項目の番号から、1 から数えた行の番号を返す。0 は Core の既定の番号）を足す。行の `Accessible` の値は、ほかの欄と同じく勝つ
- **並び（問い P9）:** `SemanticsSortDirection` は `None`・`Ascending`・`Descending`・`Other` で、`None` は「書かない」の印である（`SemanticsOrientation.None` と同じ形）。AccessKit の `SortDirection` には None が無く、`Ascending` が 0 である（`lib.rs` 517〜521 行目、ヘッダー 532〜542 行目）。ブリッジは `None` を書かず、ほかを 1 つずらして `accesskit_node_set_sort_direction`（ヘッダー 2185 行目）で書く。列の見出しに付ける

**ショートカットとアクセスキー（問い 4・5・6）:** `KeyboardShortcut` は `string?`、`AccessKey` は `char?` である。どちらも null は「アプリは与えない」で、部品の値（下）を使い、部品の値も無ければ書かない。

- **ショートカット:** `MenuItem(IAction)` は、キーマップから引いたその操作のキー（メニューが表示するのと同じもの）を、メニューと同じロケールの表示（`KeyBinding.ToDisplayString(PrimitiveStrings)`、§7「キーの表示」。例: 「Ctrl+K Ctrl+S」）で部品の情報に書く（問い 4・5）。キーマップかロケールが変わると書き直す。アプリの `KeyboardShortcut` が勝つ（問い 4）。タブを閉じるボタン（§13.1「タブ」）も、ツールチップに出す `tabs::Close` のキーを、タブが選ばれている間だけ同じ表示で書く（PR #1301 の Q1 でオーナーが決定、[PR #1301 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1301#issuecomment-7653528300)。Avalonia 12.1.4 の `src/Avalonia.Controls/Automation/Peers/ButtonAutomationPeer.cs` 22〜32 行目も、Button の `HotKey` を AcceleratorKey にする）。`accesskit_node_set_keyboard_shortcut`（ヘッダー 1674 行目）で書く。Avalonia の `MenuItemAutomationPeer` は、メニューの項目の `InputGesture` を `ToString` して AcceleratorKey を返す（12.1.4 の `src/Avalonia.Controls/Automation/Peers/MenuItemAutomationPeer.cs` 115〜125 行目）。WinUI はキーボードのアクセラレーターの表示の文字から AcceleratorKey を作る（`dxaml/xcp/dxaml/lib/KeyboardAccelerator_Partial.cpp` 95〜150 行目）
- **アクセスキー:** `AccessText` の下線の文字（§13.1「窓全体のアクセスキーの相手」）を、そのキーが働くノード（`AccessText` がフォーカスやクリックを渡す先。ボタン、ラベルの相手の欄、メニューの項目）の節に、1 文字で書く（問い 6）。そのノードが今キーを受けられるかは問わない。メニューバーの項目は、バーが選ばれるまでフォーカスを取らないが、キーはいつも持つ（PR #1301 のレビュー）。2 つのラベルが同じ欄を指す時は、先に作ったラベルのキーを書き、そのラベルが消えると残りのラベルのキーを書く（PR #1301 の再レビューの O2）。アプリの `AccessKey` が勝つ（問い 6）。`accesskit_node_set_access_key`（ヘッダー 1538 行目）で書く。AccessKit の access_key は「A single character」である（`lib.rs` 2121〜2130 行目）。Avalonia の `MenuItemAutomationPeer` もヘッダーの `AccessText` の文字を AccessKey にする（同 100〜113 行目）。WinUI は「Alt, F」の形の文字を組み立てる（`dxaml/xcp/dxaml/lib/AccessKeyStringBuilder.cpp` 58〜110 行目）が、それは UIA に出す時の形で、AccessKit の値は 1 文字なので、組み立ては上流の adapter の仕事である
- **部品の値を消す（問い P12）:** アプリが `KeyboardShortcut` に空の文字列を与えると、部品のショートカットも書かない（キーを読ませたくないメニューの項目）。アクセスキーは、アプリが `AccessText` を使うかどうかで決めるので、消す口を持たない

**スクロールの操作（問い 7・8・9）:** スクロールする箱の節は、ScrollUp・ScrollDown・ScrollLeft・ScrollRight（`ACCESSKIT_ACTION_SCROLL_DOWN`・`_LEFT`・`_RIGHT`・`_UP`、ヘッダー 100〜112 行目）と SetScrollOffset（128 行目）の操作を宣言し、届いた要求で箱を動かす。

- **向き:** ScrollUp は表示が上へ動く、つまりスクロールの位置（オフセット）が減って始まりの側へ戻る向きである。ScrollDown は位置が増える。ScrollLeft・ScrollRight も同じく、Left が減る（問い 7）。Android の adapter は ScrollBackward を ScrollUp と ScrollLeft に、ScrollForward を ScrollDown と ScrollRight にする（accesskit の `adapters/android/src/adapter.rs` 478〜495 行目）。iOS の adapter（`adapters/ios/src/node.rs` 361〜372 行目）と Flutter の `onScrollUp`（「finger bottom to top」、`semantics.dart` 2387 行目。`scroll_position.dart` 757 行目）は指の向きで、逆になる
- **量（問い P1・P2・P3）:** 要求の `ScrollUnit` が Item なら、キーの 1 行と同じ 50（問い P1）、Page ならビューポートの 0.8（問い P2。キーの 1 ページと同じ、§7「キーボードでのスクロール」。横の Page はビューポートの幅の 0.8）だけ動かす。AccessKit の Page は「The amount of content that fits in the viewport」（`lib.rs` 3280〜3281 行目）で、Avalonia の `PageDown` はビューポートの 1 つ分（12.1.4 の `src/Avalonia.Controls/ScrollViewer.cs` 433 行目）だが、Flutter の semantics のスクロールは大きさの 0.8（3.47.8 の `packages/flutter/lib/src/rendering/proxy_box.dart` 4115・4240〜4260 行目）である。単位の無い要求は Page とみなす（問い P3。iOS の adapter は単位を付けずに送り（`adapters/ios/src/node.rs` 382〜387 行目）、Android の adapter は常に Page を付ける（`adapters/android/src/adapter.rs` 501 行目））
- **外側の箱（問い P4）:** 動かすのは節の箱 1 つで、端にあっても外側の箱へ渡さない。要求は節を指すからである。Avalonia の peer も、動けない軸の要求を外へ渡さず、例外にする（`src/Avalonia.Controls/Automation/Peers/ScrollViewerAutomationPeer.cs` 94〜97 行目）
- **アニメーション（問い P5）:** どの要求もアニメーションしない。Flutter の SetScrollOffset は `jumpTo`（`packages/flutter/lib/src/widgets/scrollable.dart` 1697〜1703 行目）で、Avalonia の `PageDown` も位置を直に書く（`ScrollViewer.cs` 433 行目）
- **SetScrollOffset（問い P6）:** 要求の点（論理の座標、節の `scroll_x`・`scroll_y` と同じ）へ跳ぶ。範囲の外は 0 から最大に切り、NaN を含む要求は捨てる。Avalonia の `SetScrollPercent` は範囲の外を例外にする（`ScrollViewerAutomationPeer.cs` 157〜165 行目）
- **宣言する時:** 動ける向きだけを宣言する（問い 8）。位置が 0 より大きければ ScrollUp（縦）か ScrollLeft（横）を、最大より小さければ ScrollDown か ScrollRight を宣言する。最大が 0 より大きい軸があれば SetScrollOffset を宣言する。Flutter も、`pixels` が範囲の端にない向きだけを付ける（`scroll_position.dart` 754〜765 行目）。位置が変わると箱の節を直す（上の「直し方」の自分だけの印）ので、宣言も追いつく
- **Disabled の箱（問い P7）:** Disabled の箱は宣言せず、要求も受けない。Avalonia（`ScrollViewerAutomationPeer.cs` 88〜89 行目）と WinUI（microsoft-ui-xaml 3f2cbed9 の `dxaml/xcp/dxaml/lib/ScrollViewerAutomationPeer_Partial.cpp` 115〜118 行目）も、有効でない箱のスクロールを断る
- **アプリのノードの受け手:** `OnScrollUp`・`OnScrollDown`・`OnScrollLeft`・`OnScrollRight`（`Action<SemanticsScrollUnit>`）と `OnSetScrollOffset`（`Action<Vector2>`）を、`OnIncrement` と同じ形で足す（問い 9）。持ち方・スレッド・2 度付けた時・Disabled は、上の「操作」と同じである。描く関数で動かす地図や、キャンバスで表示を動かすノードが使う
- **ハンドラの宣言（問い P8）:** ハンドラを付けたノードは、その操作を常に宣言し、届いた要求はハンドラに渡す。スクロールする箱にハンドラを付けると、その向きは、箱が動けるかに関わらず宣言し、箱を動かさずハンドラを呼ぶ。動けない向きを出したくないアプリは、その間ハンドラを外す。Flutter の `SemanticsProperties.onScrollUp` も、付ければ操作になる（`semantics.dart` 2387 行目）。問い 8 の「動ける向きだけ」は、Core が動かす箱の宣言の決まりとして読む
- **列挙:** `SemanticsScrollUnit` は `Item`・`Page` で、AccessKit の `accesskit_scroll_unit`（ヘッダー 515〜527 行目、`lib.rs` 3275〜3282 行目）と同じ値の順である

**確かめ方（行 AX4）:** 上の文ごとにテストを 1 つ以上置く。

- Core（`AccessibilityTests`）
  - 番号・数・広がりの負は、コンストラクターでも `with` の式でも `ArgumentOutOfRangeException` になる
  - 番号は 1 を引いて節に書かれ、0 は書かれない。数・広がり・並びはそのまま書かれ、`None` は書かれない
  - 仮想化した並びの役 Row の行は、項目の番号に 1 を足した `RowIndex` を持ち、スクロールで行が入れ替わっても番号が合う。行の `Accessible` の値が勝つ。役が Row でない行には書かれない
  - `MenuItem(IAction)` の節は、キーマップのキーをメニューと同じ表示で持ち、キーマップかロケールを変えると変わる。アプリの値が勝つ。選ばれたタブの閉じるボタンも `tabs::Close` のキーを持ち、選ばれていないタブのものは持たない
  - `AccessText` を持つボタンと、ラベルの相手の欄と、分割ボタン（キーが働く外側の節。主の部分は持たない）と、メニューの項目とメニューバーの項目（バーが選ばれる前と後）の節が、その 1 文字を持つ。アプリの値が勝つ
  - スクロールする箱は動ける向きだけを宣言し、位置が変わると宣言が変わる
  - ScrollUp・ScrollDown・ScrollLeft・ScrollRight が示した向きに、単位の量だけ動く。SetScrollOffset は跳ぶ
  - ハンドラを付けたノードは操作を宣言し、要求でハンドラが呼ばれる。Disabled のノードには届かない
  - 木の無い間は、新しい欄とハンドラを足しても印も節も作らない。新しい欄を持つ木の、変化の無いフレームは割り当て 0
- `XylemUI.Testing`（`AccessibilityOf`）: 足した欄（番号・数・広がりは 1 から、並び・ショートカット・アクセスキー）と、宣言されたスクロールの操作を読み戻せる（§12「鍵」）
- Platform（AccessKit の節の値を、AccessKit の読む関数で読み戻す）
  - 番号・数・広がり・並び・ショートカット・アクセスキーが上の関数で節に書かれ、スクロールの操作が宣言される
  - ScrollUp などの要求（単位の付いたものと無いもの）と SetScrollOffset の要求（点の付いたもの）が、Core の受け手に届く

**行 AX2 まで待つもの:** 次は、AccessKit の Windows の adapter に無く、上流の変更と同梱する版の更新が要る（行 AX2、Grill の 5 巡目でオーナーが決定、Issue #872）。上流は外の人のプルリクエストを受けないので、オーナーが書く issue とコメントで、見出し、ランドマーク、フォームと関係のプロパティ、表、スクロールの順に進め、今はフォークしない（Grill の 7 巡目でオーナーが決定、Issue #912）。XylemUI が上流を待たずに木に書けるもの（表の番号・数・広がり・並び、ショートカットとアクセスキー、スクロールの操作）は行 AX4 で書き（上の「AX4 で足す形」）、Windows で読まれるのは下の上流の変更が入ってからである。同梱の macOS と Linux の adapter も読まない（同じ所の「前提の訂正」）。通知のイベントは行 AX5、独自の操作は行 P06 と P04、埋め込みの fragment root は行 D12 に移した（同じ決定）。行 D12 は、WebView の頁の中身を WebView のノードの下に置く変更を、AccessKit の上流に同じ形（オーナーが書く issue）で出すと決めた（§5.0.6 の決定 8、行 NV2）。`accesskit_windows` 0.35.1 の `GetEmbeddedFragmentRoots` は null を返し（`adapters/windows/src/node.rs` 1125〜1127 行目）、`IRawElementProviderHwndOverride` を実装しない（790 行目からの `#[implement]`）。変更を出すまで、頁の中身は窓の直下に AccessKit の木と並んで出る見込みで、行 NV0 で測る（Issue #912 の決定）。

- 表とグリッドのパターン（Grid・GridItem・Table・TableItem。`node.rs` 790〜804 行目に無く、650 行目に `TODO: tables (#29)`）。表の行と列の番号・数・広がり・並び（`RowIndex`・`ColumnIndex`・`RowCount`・`ColumnCount`・`RowSpan`・`ColumnSpan`・`SortDirection`）の公開の欄は、上流を待たずに行 AX4 で入れる（Grill の 7 巡目でオーナーが決定、Issue #912）。今の adapter は、並びを AriaProperties の `sort` にしか書かず（`node.rs` 514〜525 行目）、番号と数はどこにも出さない。上流には自分のパッチを出さず、上流の #10 と #29 の計画を支える（先頭の列の見出しの行は、#10 のコメントの計画どおり行の数に入れない。同じ決定）
  - 申し送り（Issue #1459 の決定。[コメント](https://github.com/YUKIKEDA/XylemUI/issues/1459#issuecomment-7870379305)）: Calendar の格子は行の節を持たない（§13.1「Calendar」の a11y）。上流の表の写し方がセルの行と列の位置を役 Row の節から作るなら、ここで Calendar の行の扱いを見直す。そうでなければ、WinUI のように、セルの位置を計算で渡すかを決める（WinUI 3f2cbed9 の `CalendarViewDayItemAutomationPeer_Partial.cpp` 236〜282 行目の `get_ColumnImpl` は、日の番号と見えている最初の番号の差を列の数で割った余りを列にし、284〜332 行目の `get_RowImpl` は商を行にする）
- Grid と TreeGrid の選ばれた項目。Selection の `GetSelection` は項目らしい子だけを数え（`node.rs` 1420〜1430 行目、consumer 1064〜1073 行目）、Row・Cell・GridCell は項目らしい役に入らない（consumer 920〜936 行目）ので、常に空である
- UIA の LabeledBy・DescribedBy・IsDataValidForForm（上の「Windows での折り込み」の終わり）
- Scroll のパターン（上の「スクロールする箱」）
- 見出しの深さ（HeadingLevel）と、ランドマークの種類（LandmarkType。Navigation・Region など）
- AriaProperties の `level` が UIA の Level より 1 小さいこと（上の「見出し」。`node.rs` 500〜502 行目が 0 から数える値をそのまま書く）
- AcceleratorKey と AccessKey（値は行 AX4 で書く）

**確かめ方（行 AX1）:** 上の文ごとにテストを 1 つ以上置く。

- Core（`IAccessibilityBridge` の記録で読む、`AccessibilityTests`）
  - 新しい役の名前のたたみと子の節が、役の表のとおりになる
  - `Live` が `Inherit` の Alert は Assertive、Status と Log は Polite になり、ほかの役は書かれない。`Off` を付けた Alert は Off になる
  - 部品の `Selected` とアプリの `Invalid` が両方残る（OR で合わせる）
  - アンカーでないノードの開閉は `Expandable`・`Expanded` から読み、`Expanded` だけの値は読まない。ポップアップのアンカーは、アプリの値でなく疑似状態 `Open` から読む
  - `SemanticsRange` の `Step`・`LargeStep` の負・NaN・無限大と、`Level`・`PositionInSet`・`SizeOfSet` の負は、コンストラクターでも `with` の式でも `ArgumentOutOfRangeException` になる
  - `Level` と `PositionInSet` は 1 を引いて節に書かれ、0 は書かれない
  - 関係は、相手を後で作っても結ばれる。相手が消える、`Hidden` になる、`Excluded` になる、仮想化した並びの範囲から出ると落ち、戻ると戻る。別の木の相手と自分自身は `ArgumentException`、`ErrorMessage` の 2 度目は置き換える
  - 名前はアプリの `Name`、labelled-by の相手の文字、部品の名前、たたみの順に決まり、相手の文字が変わると名前が変わる。部品の名前と labelled-by の両方があるノードでは、labelled-by の相手の文字が名前になる
  - 説明は、`Invalid` の間だけ error-message の文字を先頭に持つ
  - error-message は、`Invalid` の間だけ AccessKit に渡る（PR #1231 の問い 3）
  - active-descendant の Signal を書くと、入れ物の節だけが直る。相手はポップアップの中の節でもよい
  - ハンドラを足すか外すと自分だけの印が付く。Disabled のノードには届かない。数値の要求の NaN は捨て、範囲の外は切ってから届く。`OnSetRangeValue` が無い時は、大きい値で `OnIncrement`、小さい値で `OnDecrement` が 1 回呼ばれる
  - `Range` を持ちハンドラの無いノードは、読み取り専用として節に書かれる
  - アンカーでもハンドラも無い `Expandable` のノードは、Debug のビルドで不変条件の失敗になる
  - 描く関数の節: 関数は木がある間だけ呼ばれ、同じ `key` の節は id を保ち、読んだ Signal の変化で作り直される
  - 木の無い間は、関係・ハンドラ・ライブ・描く関数の節を足しても、印も節も作らない（`Marks_AreNone_WhileTheTreeIsNotMade` を広げる）
  - 関係・ライブ・ハンドラ・描く関数の節を持つ木の、変化の無いフレームは割り当て 0（`SteadyState_FocusAndHoverWithTheTree_AllocatesNothing` を広げる）
- Platform（AccessKit の節の値を、AccessKit の読む関数で読み戻す。UIA を通さない）
  - すべての `SemanticsRole` が役の表の AccessKit の役になる。対応の無い役を足すと落ちる
  - 状態・範囲のステップ・関係・ライブ・深さ・位置・数・向きが、上の関数で節に書かれる。読む関数は試験のためだけに `AccessKit.cs` に宣言する
- Platform（本物の UIA のクライアント、`UiaTests`）
  - 役の表の全部の役の制御の種類を、1 回の木の読みで確かめる（`Tree_IsReadByUia_WithRolesNamesStatesAndBoxes` と同じ形）
  - Switch と MenuItemCheckBox に Toggle が付き、オフで Off になる。RadioGroup の中の RadioButton と MenuItemRadio に SelectionItem が付く
  - ListBox・Tree・RadioGroup に Selection が付き、CanSelectMultiple は `Multiselectable` に従う。`Required` は欄の必須（UIA の IsRequiredForForm）で、AccessKit の Windows の adapter は同じ 1 つの値を IsSelectionRequired にも出す（`adapters/windows/src/node.rs` 1323・1418 行目、AccessKit の main の ce8164b で読んだ）。そのため、選択の入れ物（タブの帯、`SelectionRequired` の ListBox）は `Required` を付けず、IsSelectionRequired は false になる（Issue #1447 の決定。付けると NVDA が「タブコントロール 必須」と読んだ）。試験は、`Required` の入れ物の IsRequiredForForm と IsSelectionRequired がどちらも true になる上流の形を固定し、行 AX2 で AccessKit が 2 つを分けた時に書き直す。複数選択の入れ物では AddedToSelection のイベントが出る
  - TreeItem の Expand が `OnExpand` を呼ぶ。`Expandable` の無い TreeItem は LeafNode
  - RangeValue の SmallChange と LargeChange がステップに従い、`LargeStep` が 0 なら LargeChange はステップになる。SetValue(42) が `OnSetRangeValue` に 42 で届き、Disabled では拒まれる。ハンドラの無いノード、Meter、ScrollBar は IsReadOnly が true
  - LiveSetting を id で読む（`VirtualListRows_GiveTheirPlaceAndCount` と同じ読み方）。Status の文字を変えると LiveRegionChanged のイベントが届く
  - Level・PositionInSet・SizeOfSet・Orientation を id で読む。`Level` 2 の Heading は UIA の Level が 2 で、AriaProperties の `level` は 1 である（上流の食い違いを固定し、行 AX2 で書き直す）
  - SearchBox・DateInput・TimeInput・DateTimeInput の Value の SetValue が欄の文字を置き換え、`ReadOnly` か Disabled の欄では置き換えない（`SetValue_WritesTheField_NotAReadOnlyOne` と同じ形）
  - Controls が ControllerFor に、error-message の文字が FullDescription に、labelled-by の相手の文字が Name に出る
  - active-descendant を移すと、相手の節にフォーカスのイベントが届く
  - `Modal` の AlertDialog の IsModal が true になる
  - 上流の穴を固定する試験: Grid に Grid のパターンが無く、Selection の GetSelection が空で、LabeledBy が空である。行 AX2 で AccessKit を上げた時に落ち、行 AX2 がそれを書き直す
- `XylemUI.Testing`: `AccessibilityOf` が新しい値を返す（§12.5）
- macOS と Linux: Increment・Decrement・SetValue・Expand・Collapse の宣言は、行 P06・P04 で書いて確かめる
- 実機: ナレーターで、Status の知らせ、TreeItem の開閉、`OnSetRangeValue` を持つ Slider の値の変更が読み上げられ、操作できることを、実装の PR の CI が通った後にオーナーが確かめる

Windows の UIA は、AccessKit の Windows の adapter が COM サーバー（`IRawElementProviderSimple` 等）として出す（上の「P02g で入れる形」、S10）。source-generated COM（`[GeneratedComClass]` と `StrategyBasedComWrappers`）は、インターフェースの属性をリフレクションで読むので、NativeAOT のリフレクションの実行時とメタデータがリンクされ、`XylemUI.E2E.exe` が 4.28 MB でなく 4.71 MB になった（F1）。

### 4.5 フォント調達：OS API + 最小サブセット同梱のハイブリッド

比較対象: OSインストール済みフォントのみ利用、フォールバックフォント全同梱、ハイブリッド。

**採用: ハイブリッド。** OS側のフォールバック解決に失敗した場合のみ同梱フォントを使う。フォールバック解決ロジック自体（文字列/Unicode範囲→適切なフォント）は自作せず各OS APIに委譲する。

| プラットフォーム | フォント列挙                        | フォールバック解決      |
| ---------------- | ----------------------------------- | ----------------------- |
| Windows          | DirectWrite `IDWriteFontCollection` | `IDWriteFontFallback`   |
| macOS            | Core Text `CTFontManager`           | `CTFontCreateForString` |
| Linux            | fontconfig `FcFontList`             | `FcFontMatch`           |

```csharp
public interface IFontProvider
{
    // text の start から、1 つのフォントで描ける長さ、そのフォントと拡大率。どの OS のフォントでも描けない範囲は
    // Font が null で、Length はその範囲の長さ（1 以上）
    FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request);

    // OS に入っているフォントのファミリーの一覧（アプリが登録したフォントは入れない。Issue #1595 の決定（9））。DisplayName は language の名前（無ければ英語）。行 B2b の FontPicker が読む
    // （§13.1「選ぶ組の残り」。Issue #1595 の問い 20 で必須のメンバーに決定）。ResolveFont と同じスレッドで呼ぶ
    IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language);

    // OS のフォントが入った・消えた・更新された後、ResolveFont と FontFamilies が新しい集まりを見るようになった時に、ResolveFont と
    // 同じスレッドで 1 回知らせる（下の「OS のフォントの変化」）。必須のメンバー（Issue #1750 でオーナーが決定）
    event Action? FontsChanged;
}

// Name は英語の名前（FontRequest.Family に渡す値）、DisplayName は画面の言語の名前
public readonly record struct FontFamilyName(string Name, string DisplayName, bool IsMonospace);

// Family が null なら既定のフォント（下の「既定のフォント」）
public readonly record struct FontRequest(string? Family, FontWeight Weight, FontSlant Slant, FontStretch Stretch);

// Scale は、返したフォントの em の大きさに掛ける倍率（DirectWrite の MapCharacters の scale）
public readonly record struct FontMatch(Font? Font, int Length, float Scale);

static FontMatch ResolveWithFallback(IFontProvider provider, ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
{
    FontMatch match = provider.ResolveFont(text, start, language, request);
    return match.Font is null ? match with { Font = FontFallback.Bundled, Scale = 1 } : match;
}
```

**F1 の方式（F1 の Grill で決定、Issue #145）:** フォールバックは、文字列の範囲ごとに OS に任せる。Windows は DirectWrite の `IDWriteFontFallback::MapCharacters` に範囲を渡し、返ってきた「同じフォントで描ける長さ」をそのまま 1 つの run にする。GPUI も同じく、アプリのフォールバックに `GetSystemFontFallback` を足して DirectWrite に任せる（Zed v1.24.3 の `crates/gpui_windows/src/direct_write.rs`）。Avalonia は Skia の `SKFontManager.MatchCharacter`（`FontManagerImpl.cs`）、Flutter はプラットフォームの既定のフォントに任せる（`TextStyle.fontFamilyFallback` の API ドキュメント）。

- **言語:** 漢字は日本語と中国語で同じ文字コードを使うので、OS は言語でフォントを選ぶ（DirectWrite は `IDWriteTextAnalysisSource::GetLocaleName` で読み、日本語なら Yu Gothic、中国語なら Microsoft YaHei）。言語を渡さないと、日本語の漢字に中国語のフォントが選ばれうる。S8b でシェーピングが言語（`TextLanguage`）を必ず取ると決めたのと同じく、`ResolveFont` も取る（PR #146 のレビュー）
- **描けない範囲:** どの OS のフォントでも描けない範囲は、`Font` が null で、`Length` がその範囲の長さ。`MapCharacters` も、フォントが null のとき `mappedLength` を「飛ばす文字の数（欠けたグリフで描く）」として返す（Microsoft Learn の `IDWriteFontFallback::MapCharacters`）。`ResolveWithFallback` はその範囲を同梱フォントの run にする
- **描かない文字のフォント（Issue #2079）:** 制御文字（Unicode の Cc。LF・CR・VT・FF・NEL・タブを含む）と U+2028・U+2029 は、OS に尋ねない。段落の中の前の run のフォントを取り、段落の頭では後ろの文字のフォント、それだけの段落では空白のフォントを取る。DirectWrite の `MapCharacters` は、Consolas を求めても、LF・VT・NEL・タブ・U+0001 にはフォントを返さず（同梱のフォントが受け、`.notdef` の四角を描く）、FF には Segoe UI Symbol、U+2028・U+2029 には Segoe UI を返す（Windows 11 26300 で確かめた）。同梱のフォントは Consolas より上下に高いので、改行で終わる行だけ基線が下がっていた。Gallery のコードの欄（Consolas 13 px、行の高さ 20 px）では約 1.9 px 下がり、行の間が 18〜22 px に見えた。skparagraph は、制御文字をどのフォントでも描けた物として数え（`OneLineShaper.cpp` 328〜344 行目）、Avalonia も改行と制御文字にフォントを求めない（`TextCharacters.cs` 369〜380 行目）
- **編集した時に OS に尋ねる段落（Issue #1714）:** OS には、改行（U+000A）で終わる段落を 1 つずつ渡す。隣の段落の文字は渡さないので、段落のフォントの run はほかの段落に左右されない。内容だけが変わった葉は、前の内容と比べて、初めと終わりの同じ段落の run を前の結果から取り（後ろの分は、長さの変わった分だけずらす）、間の段落だけを OS に尋ねる（`FontFallback.SplitEdited`）。1 文字の入力で尋ねるのは、その 1 段落である。前の内容と run は `ShapingResult` が元から持つ物を使い、葉のメモリは増えない（`ShapedTextCache` の詰め物に真偽値を 1 つ足すだけ）。フォント・大きさ・言語・行の高さが変わった時、アプリのフォントを登録した時は、全体を尋ね直す。OS のフォントの変化（下の「OS のフォントの変化」、行 T21）も、同じ `UiTree.MeasureTextAgain` を通るので、葉は前の run を忘れ、全体を尋ね直す。フォントか言語を替える範囲（§4.8）かインラインの部品を持つ葉も、毎回全体を尋ねる。離れた 2 か所を 1 度に変えると、その間の段落も尋ね直す
  - **比べた物:** GPUI は、整形した行を、文字列・大きさ・run を鍵に、前のフレームの分まで持ち、フォントが変わると捨てる（zed 8dd255c の `crates/gpui/src/text_system/line_layout.rs`）。離れた所を同時に変えても残りを使えるが、行ごとに鍵と結果を持つ。Flutter と Avalonia は、編集のたびに文章の全体を並べ直す。ただし、skparagraph は指定のフォントで先に整形し、そのフォントに無い文字だけを OS に尋ねる（Skia fae1d2bdc4 の `modules/skparagraph/src/OneLineShaper.cpp` の `matchResolvedFonts`）。Avalonia も、OS に尋ねる前に、指定のフォントに文字があるかを見る（2d79ba5 の `TextCharacters.cs`）
- **選んだフォントの記憶（Issue #1968）:** `DirectWriteFontProvider` は、`MapCharacters` が選んだフォントを覚え、同じ文字を同じ条件で尋ね直さない（`FontPicks`）。予定表の週を替えるフレームのように、新しい文字列をたくさん出す時に効く。鍵・上限・捨てる時は、作り手の選択である。中の作りであり、選ばれるフォントは毎回尋ねた時と同じで、アプリからも利用者からも違いは見えない
  - **鍵:** 言語と `FontRequest`（書体・太さ・傾き・幅）の組ごとに、文字（コードポイント）で引く。多くの文字のフォントは、隣の文字に左右されないためである。左右されるのは、結合文字、書式の文字（ZWJ など）、異体字セレクタ、絵文字の肌の色、アラビア文字をつなぐ線（U+0640）、半角の濁点と半濁点である。Windows 11 26300 で、U+20000 より前の、続き番号の多い範囲（漢字、ハングルなど。両端だけを調べた）を除くすべての文字を、ほかの 33 文字の前と後ろに置いて、5 つの言語で調べた。乱数で作った 60 万の文字列でも、毎回尋ねた時と比べた。これらを含む並び（土台の文字から、続く印の終わりまで。ZWJ とセレクタは、次の文字まで）は、並びの文字列を鍵にする。絵文字として表示する文字は、別に扱う（下の「絵文字のフォント」）
  - **上限:** 文字は 256 個ずつのページで持ち、全部の言語と条件を合わせて 1,024 ページまで。文字の番号の分は、1 文字 2 バイトなので、いちばん多くて 0.5 MB である（1,024 × 256 × 2 バイトの計算）。並びは 1,024 個までで、32 文字より長い並びは覚えない。上限を超える時は、全部を忘れて始めからためる。古い物から順に捨てる形は、1 文字ごとに使った順を書くことになるので採らない
  - **捨てる時:** OS のフォントが変わった時（下の「OS のフォントの変化」）と、アプリがフォントを登録した時。どちらも、全部を忘れる
  - **比べた物:** skparagraph は、足りない文字に選んだフォントを、コードポイント・スタイル・言語を鍵に覚え、絵文字の並びは覚えない（Skia fae1d2bdc4 の `modules/skparagraph/src/OneLineShaper.cpp` 480〜513 行目）。Avalonia は、用字系と言語ごとに、選んだ書体の名前を覚え、文字があるかを確かめて使う（2d79ba5 の `FontCollectionBase.cs`）。用字系だけを鍵にすると、選ぶフォントが OS の答えと変わりうるので採らない
- **拡大率:** `MapCharacters` は、フォールバックのフォントの em の大きさに掛ける倍率（`scale`）も返す。DirectWrite が自分の layout で掛けるのと同じく、シェーピングとラスタライズの大きさに掛ける。捨てると、倍率を持つフォールバックの対応付け（`IDWriteFontFallbackBuilder::AddMapping` の `scale`）を指定したアプリで、字の大きさが DirectWrite と変わる
- **grapheme cluster:** run は grapheme cluster（ZWJ の並び、結合文字、異体字セレクタ、絵文字の修飾子）の途中で切らない。grapheme の区切り（UAX#29）は行 T1 なので、F1 では DirectWrite が切らないことをテストで確かめる。切ることがあれば、T1 で cluster の境界に合わせて切り直す。F1 で確かめると、DirectWrite（Windows 11 26300）は、ZWJ でつないだ家族の絵文字（8 文字）、肌の色の修飾子つきの絵文字、結合文字のアクセント、絵文字の異体字セレクタのどれも、1 つの範囲に入れた（`DirectWriteFontProviderTests`）
- **絵文字のフォント（[Issue #1597](https://github.com/YUKIKEDA/XylemUI/issues/1597)。形は提案（オーナーの確認待ち））:** 絵文字として表示する文字は、先に OS の絵文字のフォントに頼む。Windows では、`MapCharacters` に `Segoe UI Emoji` を名指しし、そこに無ければ今のフォールバックに回る。文字の範囲だけを渡すと、`MapCharacters` は一部の絵文字に色の無い文字のフォントを返し、新しい絵文字には、Segoe UI Emoji にあってもフォントが無いと答える。Windows 11 26300 の Segoe UI Emoji 1.70 で、肌の色の無い 1,923 個のうち、色の無いフォントになるのは 87 個から 0 個に、フォントが無いと答えるのは 23 個から 9 個に減る
  - **絵文字として表示する文字（UTS #51）:** 絵文字が既定の文字（Emoji_Presentation）、U+FE0F か肌の色が続く Extended_Pictographic の文字、数字のキー（`1`・U+FE0F・U+20E3）、旗である。U+FE0E が続く文字と、文字が既定で何も続かない記号（❤ や ©）は、今のとおり `MapCharacters` に任せる。UI のフォントに無い文字では、この場合も Segoe UI Emoji が返ることがある（❤ と、U+FE0E の付いた ⌚）
  - **探し方:** 返ってきた範囲の中に絵文字があれば、範囲をそこで切る。絵文字が必ず持つコード単位（U+FE0F、U+10000 より下の Emoji_Presentation の文字、絵文字の面の上位サロゲート）を探す。それらを含む 2 つの範囲（U+231A〜U+2B55 と、絵文字の面の上位サロゲートから U+FE0F まで）を、範囲ごとの `SearchValues` で順に探す。どちらの範囲の文字も無い部分は、日本語でも CPU のいちばん広い SIMD の幅でまとめて読み飛ばす。①■○★ のような記号は範囲の中にあるので、1 文字ずつ表で調べて先へ進む。探すのは 256 文字ずつで、絵文字にならない目印が続いても、残り全部を何度も読まない。`SearchValues` で目印の文字を直に探した最初の形は、■ と ① を含む 552 文字の段落の範囲分けが 6.6 µs から 8.6 µs に延びた。3 つの範囲を `Vector<ushort>` で 1 回に比べた 2 つ目の形は、NativeAOT で 128 ビットの幅になり、520 文字の段落が 6.40 µs から 6.61 µs に延びた。切るのは書記素の境界だけである。U+FE0F の無い ⛹ に ZWJ で ♂️ が続くような、文字で始まる塊は、全体を 1 つのフォントで描く
  - **2 回目からの問い合わせ:** 一度返った Segoe UI Emoji は覚えておき、続く絵文字の文字がすべてそのフォントにあれば、DirectWrite に聞かずに答える。答えは DirectWrite と同じである（`DirectWriteFontProviderTests`）。絵文字の一覧のように多くの絵文字を出す画面で、1 つずつ DirectWrite に聞かないためである。OS のフォントが変わった時（下の「OS のフォントの変化」）は、覚えたフォントも捨てる。覚えたフォントは開いたフォントの 1 つなので、ほかと一緒に退いた組に移る。次の絵文字は DirectWrite に聞き直し、同じフォントが選ばれれば退いた組から戻す（`DirectWriteFontChangeTests`、PR #1827 のレビュー）
  - **アプリのフォント（[PR #1613 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1613#issuecomment-7973582361) で決定）:** 登録したフォントに絵文字があり、そのフォントが絵文字のためのものなら、先に使う。絵文字が既定の文字を持つか、😀（U+1F600）を持てば、絵文字のためのものとする。文字のフォントも数字や ❤ を持つので、持つかだけでは決められない
  - **比べたもの:** Skia は、絵文字の並びの始まりを見分けて、絵文字用の探し方に分ける（`modules/skparagraph/src/OneLineShaper.cpp` 480〜515 行目）。GPUI は `GetSystemFontFallback` に任せ、絵文字を分けない（`crates/gpui_windows/src/direct_write.rs` 398〜452 行目）
- **既定のフォント:** アプリもテーマもフォントを指定しないときは、OS の UI のフォント。Windows は GPUI と同じく `SystemParametersInfoW(SPI_GETICONTITLELOGFONT)` の `lfFaceName` で、取れなければ Segoe UI（Zed v1.24.3 の `direct_write.rs` の `get_system_ui_font_name`）。英語の Windows では Segoe UI、日本語の Windows（ja-JP）では Yu Gothic UI になる（F1 で確かめた）。Flutter・Avalonia・GPUI も OS の既定のフォントを使う。§13 の Fluent テーマは自分のフォント（Windows 11 の Segoe UI Variable）を指定し、それが無い環境ではこの既定に戻る。同梱するフォントは既定の見た目には使わない
- **扱う OS:** F1 は Windows だけ。macOS の Core Text（`CTFontCreateForString`）は行 P06、Linux の fontconfig（`FcFontMatch`）は行 P04 で、同じインターフェースの実装として入れる

**アプリのフォント（IC1 の Grill の Q6、Issue #708）:** アプリとテーマは、フォントのファイルのバイト列を登録できる。登録したフォントは、OS のフォントより先に探す。比べた 3 つも、バイト列から登録し、OS のフォントより先に探す。GPUI は `TextSystem::add_fonts` で登録し（Zed v1.25.3 の `crates/gpui/src/text_system.rs` 295〜301 行目）、Windows では登録したフォントのコレクション、OS のコレクションの順に探す（`crates/gpui_windows/src/direct_write.rs` 320 行目）。Flutter は `loadFontFromList` で登録し（3.47.8 の `engine/src/flutter/lib/ui/text/font_collection.cc` 151〜176 行目）、登録したフォントのマネージャを OS のものより前に置く（`engine/src/flutter/txt/src/txt/font_collection.cc` 61〜76 行目）。Avalonia は `FontManager.AddFontCollection` で登録する（12.1.4 の `src/Avalonia.Base/Media/FontManager.cs` 249 行目）。Fluent のテーマは、アイコンのフォント（§5.0.4）をこの口で登録する。

```csharp
namespace XylemUI;

public static class AppFonts
{
    // data の中のフォントをすべて登録する（.ttc なら面ごと）。配列は写さずに持つので、渡した後に書き換えない
    public static void Add(byte[] data);
}
```

- **名前:** ファミリー・太さ・傾き・幅は、フォントの `name` と `OS/2` の表から読む（GPUI と Avalonia と同じ。Flutter は名前を渡すこともできる）。`FontRequest.Family` が登録したファミリーの名前なら、登録したフォントの中から、太さ・傾き・幅の一番近いものを選ぶ。OS に同じ名前のファミリーがあっても、登録したほうを使う。Windows では面を選ぶのは DirectWrite で、DirectWrite は太さを `STAT` の表から `OS/2` より先に読む（IC1 の 1 つ目の PR のテストのフォントで、`STAT` が 400 と書いた太字の面を、DirectWrite は 400 と読んだ）。テストモードの選び方は `OS/2` を読み、CSS の順（CSS Fonts 4 の §5.2）で一番近い面を選ぶ
- **足りない文字:** 登録したフォントに無い文字は、今のフォールバック（OS のフォント、その後に同梱フォント）に回す。Windows では、`MapCharacters` に、登録したフォントのコレクションを基のコレクションとして渡す
- **消さない:** 登録したフォントは、プロセスが終わるまで持つ。GPUI と Flutter も、消す口を持たない
- **写す回数:** 渡した配列は写さずに持つ（GPUI の `Cow<'static, [u8]>` と同じ）。埋め込みのリソースから読むアプリは、`GetManifestResourceStream` から `byte[]` へ 1 回写して渡す。同梱フォント（下）も、リソースのストリームから `byte[]` へ 1 回写す（`FontFallback.OpenBundled`）。そこから先は、どちらも写さない
- **呼べる時:** UI スレッドから、いつでも呼べる。ほかの公開 API と同じく、入口で `UiThread.VerifyAccess` を呼び、ほかのスレッドからなら `InvalidOperationException` を投げる（§2.12）。登録は、`IFontProvider` が探すコレクション（Windows では `MapCharacters` に渡す基のコレクション）を差し替え、文字のノードに測り直しの印を付けるので、シェーピングと同じスレッドで行う。GPUI は `RwLock` と `font_generation` でほかのスレッドからの登録を守るが、XylemUI の Text と Core にはその仕組みが無い。フォントのバイト列をワーカーで読むアプリは、結果をメッセージで UI スレッドへ渡してから `Add` を呼ぶ（§2.12）。`UiThread` は Core にあるので、`AppFonts` は Core に置き、Text の内部の登録の表（`InternalsVisibleTo`）に渡す。登録すると、開いている窓は、次のフレームで文字のノードをすべて測り直す。測った文字は、登録の前に選んだフォントを持っているためである。GPUI も、登録で版を進め、行の layout のキャッシュを捨てる（`crates/gpui/src/text_system/line_layout.rs` 875 行目）
- **読めないデータ:** フォントとして読めないバイト列には `ArgumentException` を投げる
- **テスト:** テストのフォント（下）だけで描くテストモードでも、登録したフォントは使う。アプリが持つフォントは、OS が変わっても変わらないためである
- **OS:** Windows は、DirectWrite の `IDWriteInMemoryFontFileLoader`（写さずに読む。グリフのラスタライザがすでに使う）と `IDWriteFontSetBuilder` でコレクションを作る（GPUI と同じ。`direct_write.rs` 360〜395 行目）。macOS は行 P06、Linux は行 P04 で、同じ契約を入れる

**OS のフォントの変化（行 T21、Issue #1750）:** アプリを起動したまま OS にフォントを入れたり、消したり、更新したりすると、XylemUI はそれに付いていく。開いている窓の文字は次のフレームで測り直し、消えたフォントで描いていた文字は、残ったフォントから選び直す。FontPicker の一覧も、開いている間でもその場で作り直す（2026-12-23 にオーナーが決定、[Issue #1750 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7993018937)）。行 T21 の前は、`DirectWriteFontProvider` が作った時に取った集まりを使い続け、新しいフォントは、アプリを起動し直すまで一覧にも描画にも出なかった。

- **比べたもの:** Flutter 3.47.8 は付いていく。アプリのひな形の窓が `WM_FONTCHANGE` を受けると `ReloadSystemFonts` を呼ぶ（`packages/flutter_tools/templates/app/windows.tmpl/runner/flutter_window.cpp` 65〜67 行目）。エンジンは、OS のフォントの管理役を作り直し、ファミリーのキャッシュを捨て、フレームワークに `fontsChange` を送る（`engine/src/flutter/shell/common/shell.cc` 2394〜2407 行目、`engine/src/flutter/txt/src/txt/font_collection.cc` 34〜38 行目と 85〜89 行目）。フレームワークは、文字を描く RenderObject の `systemFontsDidChange` を次のフレームの初めに呼び、配置をやり直す（`packages/flutter/lib/src/rendering/object.dart` 4687〜4752 行目の `RelayoutWhenSystemFontsChangeMixin`、`paragraph.dart` 884〜887 行目）。WinUI（microsoft-ui-xaml）は、最初に取った OS の集まりを持ち続ける（`dxaml/xcp/pal/win/DWriteFontAndScriptServices.cpp` 101〜104 行目。捨てるのは 209〜216 行目のテスト用の差し替えの時だけ）。Chromium（`efc05156aa`）のブラウザーのプロセスのフォントの窓口は、つながりごとに作られ、最初の 1 回に取った OS の集まりを持ち続ける（`content/browser/renderer_host/dwrite_font_proxy_impl_win.cc` 126〜131 行目、201〜205 行目、580〜603 行目）。Avalonia 12.1.4 は `WM_FONTCHANGE` の番号を定義するだけで（`UnmanagedMethods.cs` 611 行目）、GPUI（zed v1.25.3）には扱うコードが見つからない
- **知り方（内部の選択。アプリから見える違いは無い）:** Windows は、窓の `WM_FONTCHANGE` でなく、DirectWrite の OS の集まりの期限切れのイベント（`IDWriteFontCollection3::GetExpirationEvent`）で知る。Windows SDK 10.0.26100 の `dwrite_3.h` 3492〜3526 行目は、このイベントを「フォントが入った・消えた・更新されて古くなった時に立つ」とし、新しい組を取り直すよう書く。窓が 1 つも無い間も受けられ、フォントの更新も拾える。集まりは、取った時の写しで、それ自身は変わらない（同じヘッダーの 505〜515 行目の `checkForUpdates` の説明）
- **待ち方（内部の選択。アプリから見える違いは無い。どの形でも、変化は UI スレッドの次の作業で 1 回扱われ、何も変わらない間は CPU を使わない）:** イベントは `RegisterWaitForSingleObject`（.NET の `ThreadPool.RegisterWaitForSingleObject`、1 回だけ）で待つ。OS の待ちのスレッドが 1 つで多くのハンドルを待つので、何も変わらない間は、XylemUI のスレッドも CPU も使わない。イベントのハンドルは集まりが持つので、閉じない（`dwrite_3.h` の同じ行の注意）。待ちの関数はスレッドプールのスレッドで呼ばれるので、そこでは UI スレッドの列に 1 つの作業を積むことしかしない（§2.12）。集まりを取り直すのも、知らせるのも、UI スレッドの作業の中である
- **UI スレッドの作業:** 新しく入ったフォントは、指定したフォントに無い文字の代わりにも、すぐ使う（2026-12-23 にオーナーが決定、[Issue #1750 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7994247635)）。そのために `DirectWriteFontProvider` は、OS の集まりを取り直し（`GetSystemFontCollection` の `checkForUpdates` は TRUE。古くなったと知った後なので、すぐに確かめる）、フォールバック（`GetSystemFontFallback`）も取り直す。フォールバックが、作った後に入ったフォントを選ぶかは確かめていないので、両方を同じ時に替える。言語ごとのファミリーの一覧は捨て、次に読んだ時に作る。新しい集まりの期限切れのイベントを待ち直してから、`FontsChanged` を 1 回知らせる。`FontsChanged` は `IFontProvider` の必須のメンバーで、アプリが作る提供元も書く（2026-12-23 にオーナーが決定、[Issue #1750 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7993573716)）。変わることの無い提供元は、知らせない空のイベントを書けばよい。続けて何度も変わった時は、待ちが 1 回なので、作業も 1 回にまとまる。集まりを取り直せなかった時は、古い集まり・フォント・フォールバックをそのまま使い、何も知らせない。古い集まりのイベントは期限切れのまま立っているので、待ち直すとすぐにまた起き、作業が止まらなくなる。なので待ち直さず、タイマーで取り直す。待つ時間は 1 秒から始め、失敗するたびに倍にし、1 分を上限とする（取れたら 1 秒に戻す）
- **測り直し（内部の選択。アプリから見える違いは無い。開いている窓の文字が次のフレームで測り直されることは決定のとおりで、印の数を 1 つにするか 2 つにするかは結果を変えない）:** Core は `FontsChanged` を受けると、アプリのフォントを登録した時（上の「アプリのフォント」）と同じく、開いている窓のすべての木の文字の葉のキャッシュを捨て、次のフレームで測り直す（`UiTree.MeasureTextAgain`）。ほかのスレッドの木が次に測る時に気づく印（`ShapedTextCache.FontGeneration`）は、アプリのフォントと OS のフォントの両方の変化で進む 1 つの数にする。行 T21 の前は、アプリのフォントの数だけだった
- **退いたフォント:** OS から消されたフォントは、すべての窓が描き直したら閉じる（2026-12-23 にオーナーが決定、[Issue #1750 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7994247635)）。変化の時、提供元が開いていたフォント（`Font`）は、捨てずに「退いた」組に移す。測り直しで同じファイルと面がまた選ばれれば、退いた組から戻して使う（開き直さない）。描いている窓がすべて変化の後のフレームを描き終えた時に（隠した窓と最小化した窓は下のとおり）、戻らなかったフォントのグリフをアトラスから捨て、フォントを閉じる（ファイルのマップを外す）。行 T21 が閉じるのは、OS から退いたフォントだけである。まだ入っているが使われていないフォントを閉じる行 T20 は、この手順を使わない。T20 はグリフを捨てず、`Font` も閉じずに中身だけを閉じ、読む時に開き直す（下の「使っていないフォントを閉じる」）。それまでの間は、前のフレームの表示リストが同じフォントのグリフを指しうるためである。隠した窓と最小化した窓は、フレームを描かない。そのような窓は、変化の時に持っている表示リストを捨て、次に見える時に木から作り直す。その窓の文字の葉は `MeasureTextAgain` が、描画関数の `TextLayout` は描く時の比べる印が、新しいフォントで整形し直す。なので、閉じる手順はそのような窓を待たず、描いている窓がすべて変化の後のフレームを描いた時に閉じる。描いている窓が 1 つも無ければ、変化を扱った UI スレッドの作業の終わりに閉じる。GPU のデバイスを失った窓（§5.0.2「作り直しの時と回数」）も、作り直されるまではフレームを描かない。ただし、これは見えている窓なので、閉じる手順はこの窓を待つ。退いたフォントは、デバイスを作り直した後の最初のフレームが新しいフォントで描き終えた時に閉じる。待つ間に閉じたフォントで描くことはないので、閉じるのが遅れるだけである。作り直しで新しくなるのは GPU のアトラスのテクスチャで、これはページの画素しか持たない。グリフの鍵とラスタライザの面を持つアトラスは、作り直しの前後で同じ物なので、閉じる手順の届かない所に面が残ることはない。こうして、隠した窓のためにフォントを開いたままにせず、戻った窓が閉じたフォントで描くこともない。Windows では、開いたフォントを閉じないと、OS はそのファイルを消すことも、名前を変えることも、上書きすることもできない。`Font.FromFile` が開くハンドルは、ほかの読み取りだけを許すからである。閉じれば消せる（`FontTests.FromFile_HoldsTheFileAgainstDeletingUntilDisposed`、2026-12-26。テストはフォントの写しだけを使い、フォントを入れない）
- **フォントを持つ物と、閉じた後も安全な形（PR #1764 のレビューの B1）:** アプリが持ち続ける `TextLayout` は、描く時に組み直す（2026-12-23 にオーナーが決定、[Issue #1750 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1750#issuecomment-7994247635)）。 退いたフォントを閉じた後に、その中身（HarfBuzz の面と、写像したファイル）を読む所が残ってはならない。`Font` を指す物は次のとおりで、それぞれ次の形で安全にする
  - **木の文字の葉:** `ShapedTextCache` の `ShapingResult` が、フォントの run（`FontRun`）を持つ。変化の時に `UiTree.MeasureTextAgain` が捨て、次のフレームで整形し直す。文字の欄のカーソルと選択も、この葉の結果を読む（`TextCaret.cs` 243 行目）ので、測り直しの前に入力が位置を尋ねた時は、整形し直してから読む
  - **アプリが持つ `TextLayout`:** 描画関数の `DrawingContext.LayoutText` と `DrawText` の文字で、Theme.Fluent の `GlyphText` も同じ形で持つ。木のノードでないので `MeasureTextAgain` に測り直されず、`DrawText` は最後の `LayoutText` が作った行をそのまま描く（`DrawingContext.cs` 87〜96 行目）。今のままでは、閉じたフォントのグリフがアトラスに無いと、ラスタライザが `Font.Data` を読み、`ObjectDisposedException` でフレームが止まる（`Font.cs` 160〜165 行目、`DirectWriteGlyphRasterizer.cs` 740〜744 行目）。そこで、`TextLayout` は整形した時の印（葉の `ShapedTextCache.FontGeneration`）と、最後の `LayoutText` の幅を持つ。`DrawText` は、描く前に印を今の数と比べ、違えばその幅で整形し直してから描く。整形し直した文字は、新しいフォントで描かれる。描かれずに持たれている `TextLayout` は、閉じた `Font` を指したままでも、次の `LayoutText` か `DrawText` が整形し直すまで、そのフォントの中身を読まない。変化の時は、開いているすべての窓にフレームを頼むので、描画関数は次のフレームで走り直す
  - **切った行の省略記号と空白:** `TrimGlyphCache` が、整形した 1 文字とそのフォントを持つ。鍵は run のフォントだが、値のフォントはフォールバックが選んだ別のフォントのことがある。なので、鍵のフォントが残っていても、値のフォントは退いて閉じていることがある（Issue #2107）。フォントの世代（`FontGeneration.Current`）が進んだ後に初めて引いた時に、表を空にし、その時のフォントで整形し直す。費用は、切った行を組むたびに数の比較 1 つで、ふつうのフレームでは何も増えない
  - **表示リスト:** 1 つのフレームの中で、アトラスに渡すグリフの鍵（`GlyphKey` の `Font`）を持つ。フレームごとに作り直すので、変化の後のフレームからは退いたフォントを指さない
  - **アトラス・ラスタライザ・下線の輪郭:** アトラスの鍵（`GlyphKey`）、ラスタライザの面（`DirectWriteGlyphRasterizer` の `_faces` と `_colorFonts`。作業スレッドのラスタライザもそれぞれ持つ）、下線が避ける輪郭（`GlyphIntercepts`、`Font.Id` で引く）。退いたフォントを閉じる時に、この順に捨ててから `Font` を閉じる。作業スレッドはアトラスの 1 回の仕事の中でだけ動き、アトラスはその仕事が終わるまで待つ（`GlyphAtlas.cs` 398〜417 行目と 498〜508 行目）ので、フレームの間に閉じる時、ほかのスレッドは退いたフォントを使っていない。閉じる手順は、そのフォントを開いた提供元の UI スレッドで、その提供元の描いている窓がすべて変化の後のフレームを描いた後に走る（`IFontProvider` は 1 つのスレッドで使う）
  - **提供元が覚えたフォント:** Windows の提供元は、開いたフォントの表（`_fonts`）と、一度返った絵文字のフォント（`_emoji`、#1613）を持つ。変化の時に、表のフォントを退いた組に移し、絵文字のフォントを忘れる。次の問い合わせは DirectWrite に聞き直し、同じファイルと面が選ばれれば、退いた組から戻して使う（`DirectWriteFontChangeTests`）。`Font` を覚える欄を提供元に足す時は、この一覧に足し、変化の後のテストを足す（PR #1827 の振り返り）
  - **アプリが直に持つ `Font`:** `IFontProvider.ResolveFont` や `TextShaper.Shape` を直に使うアプリは、`Font` を持てる。OS から退いて閉じた `Font` を後で使うと、字の無いフォントとして振る舞う（決定、[PR #2134 のコメント 8111429010](https://github.com/YUKIKEDA/XylemUI/pull/2134#issuecomment-8111429010)）。例外は投げず、同じパスから開き直しもしない。ファイルが無いか、中身が替わっていて、`Font` が覚えているメトリクスやグリフの番号と合わないためである。整形はどの字も字の無いグリフ（グリフ 0）にし、ラスタライザは何も描かない（四角も出さない）。画面の文字は、上のとおり残ったフォントで描き直されるので、この形が見えるのは、アプリが直に持つ `Font` と、その結果だけである。行 T20 で開き直せなかった時も同じ形である。アプリが自分で `Dispose` を呼んだ `Font` は、今までどおり `ObjectDisposedException` を投げる（`Font.cs` の `Data`、`HarfBuzzFace`、`HarfBuzzFont`）。`IFontProvider` の XML ドキュメントには、「提供元が返した `Font` は、OS から退いた後は字の無いフォントになり、例外は投げない」と書く。行 T21 の時に決めた「閉じた後に読むと `ObjectDisposedException`」は、この決定で替わった
  - **費用:** フレームの道で増えるのは、`DrawText` 1 回につき数の比較 1 つ（`LayoutEngine.Text.cs` 100〜104 行目の葉の比較と同じ）と、フレームごとに退いた組が空かを見る比較 1 つである。割り当ては無く、グリフごとの検索も無い。アトラスの鍵を歩いて捨てるのは、退いたフォントを閉じる時の 1 回だけである
  - **比べたもの:** Skia と Flutter と DirectWrite は、参照の数で面を生かしておく。Skia（`fae1d2bdc4`）の `SkFont` は `sk_sp<SkTypeface>` を持ち（`include/core/SkFont.h` 517 行目）、`SkTypeface` は参照を数える（`include/core/SkTypeface.h` 54 行目）。文字の塊の run も、段落の `Run` も `SkFont` を持つ（`src/core/SkTextBlobPriv.h` 171 行目、`modules/skparagraph/src/Run.h` 183 行目）。DirectWrite の `IDWriteFontFace` は COM の参照の数を持ち（Windows SDK 10.0.26100 の `dwrite.h` 1047 行目）、グリフの並びが面を指す（同じファイルの 3043 行目）。Flutter 3.47.7 は、文字を描く RenderObject を測り直す（上の「比べたもの」）が、アプリが持つ `TextPainter` は測り直さず、古い面のまま描き続ける。測り直すには、アプリが `PaintingBinding.instance.systemFonts` を聞く（`packages/flutter/lib/src/cupertino/date_picker.dart` 753 行目と 772 行目）
  - **退けた形（Skia の形）:** 参照の数で、退いたフォントを指す物が無くなるまで開いておく。アプリが持つ `TextLayout` は古いフォントで描き続け、`TextLayout` に `Dispose` が無いので、閉じる時が GC に依る
- **使っていないフォントを閉じる（行 T20。30 秒と、動き続ける時の 1 フレームに 1 個は決定、[Issue #2120](https://github.com/YUKIKEDA/XylemUI/issues/2120) の本文と[コメント 8099611580](https://github.com/YUKIKEDA/XylemUI/issues/2120#issuecomment-8099611580)。`Font` を残して中身だけを閉じる形は決定、[PR #2134 のコメント 8111051146](https://github.com/YUKIKEDA/XylemUI/pull/2134#issuecomment-8111051146)。下の数と形のうち、決定と書いていない物は作り手の選択で、理由はそれぞれに書いた）:** OS のフォントの提供元が開いたフォントのうち、中身を 30 秒読まれなかった物の中身を閉じて、メモリを戻す。フォントの選択（§13.1「フォントの選択」）の一覧を最後まで流すと、190 のファミリーの機械で 181 のフォントが開き、閉じなければアプリが終わるまで残る。`Font` そのものは閉じない。閉じた後も、アプリ、整形の結果、`TextLayout`、アトラスが同じ `Font` を指したままで、中身を次に読む時に、ファイルを開き直す
  - **閉じる物:** OS のフォントの提供元（Windows では `DirectWriteFontProvider`）が、ファイルから開いた物だけを閉じる。閉じるのは中身で、ファイルの割り当て（`MemoryMappedFile` とその view）、HarfBuzz の blob、face、font、それにラスタライザが同じバイト列から作った面（DirectWrite の face）である。`Font` の名前、`Id`、メトリクス（`UnitsPerEm`、`Ascent` など）は残す。アプリが作ったフォント（`Font` のコンストラクタ、`Font.FromFile`、`AppFonts` の登録）は閉じない。中身はアプリが渡したもので、開き直す元を XylemUI が持たないためである。一度返った絵文字のフォント（`_emoji`）も、ほかと同じに数える
  - **開き直す（決定）:** 中身（`Data`、HarfBuzz の face と font）を読む所が、閉じていれば、同じパスと同じ面の番号で開き直す。今 `ObjectDisposedException` を投げている分岐が、この道になる。開き直しは `Font` ごとのロックの中で行う。グリフを描くワーカーのスレッドが、同じフォントを同時に読むことがあるためで、2 つ目のスレッドは、1 つ目が開いた中身を使う。閉じるのは UI スレッドで、アトラスがグリフを描いている間ではないので、読んでいる最中の中身が閉じられることは無い。1 個あたりの見積もりは約 0.5 ms である（行 T21 の `Refresh` で 181 個が 91〜114 ms、JIT。DirectWrite に聞き直す分を含むので、開き直しだけなら、これより短いはずである）。実装の PR で NativeAOT で測った（i7-1065G7、ee689991、閉じない base と交互に 3 回ずつ）。フォントの選択の一覧で 184 個を読み直す 1 回は、中身を閉じた後が 72〜155 ms、閉じない base の同じ所が 60〜103 ms で、中央値の差は 45 ms（1 個あたり約 0.25 ms）である。幅は重なる。閉じない base でも、しばらく読まなかった後の 1 回は遅い。開発の PC の base の試し（JIT）では、20 秒待った後の 1 回が 183 ms、待たずに 300 フレームを描いた後が 29 ms で、描き直したグリフはどちらも 0 だった。経った時間で冷える分なので、開き直しは base との差で見る。開き直せない時（ファイルが消えた時、空になった時、読めない時）は、例外を投げず、字の無いフォントとして振る舞う（上の「アプリが直に持つ `Font`」の、OS から退いたフォントと同じ形。決定、[PR #2134 のコメント 8111429010](https://github.com/YUKIKEDA/XylemUI/pull/2134#issuecomment-8111429010)）。OS がファイルを消した時は、行 T21 が `FontsChanged` で退いたフォントとして扱い、画面の文字を整形し直す
  - **使っている、の見方（決定）:** `Font` は、中身を最後に読んだ時刻を 1 つ持つ。中身を読む所（`Data`、`HarfBuzzFace`、`HarfBuzzFont`）が、読むたびに今の時刻を書く。整形と、アトラスにまだ無いグリフを描く時だけが中身を読む。同じ文字を描き続けるフレームは、アトラスのグリフだけを使うので、中身を読まない。そのため、画面に出ているフォントも、30 秒で中身が閉じることがある。それでも見た目は変わらず、新しい字が要った時に開き直すだけである。木の葉を歩く見回りも、`TextLayout` のための内部の数も要らない。中身を閉じても `Font` は同じなので、整形の結果は正しいままである
  - **アトラスのグリフと下線の輪郭（作り手の選択。閉じた後に描き直さないため）:** 中身を閉じても、アトラスのグリフと、下線が字を避けるための輪郭（`GlyphIntercepts`）は残す。`Font` が同じで、開き直した中身も同じファイルなので、描いた絵は変わらない。捨てるのは、ラスタライザが中身から作った面だけである。行 T21 の退いたフォントは、今までどおりグリフも捨てる
  - **いつ閉じるか（作り手の選択。仕事のあるフレームを長くしないため）:** UI スレッドに仕事が無い時に、閉じる作業をする。フレームを頼む物が無い時は、フレームを作らずに UI スレッドの作業として走る。隠した窓と最小化した窓は、フレームを頼んだままでもフレームを描かないので、頼む物に数えない（数えると、その窓が出るまで閉じる時が来ない。PR #2304 のレビューの B1）。1 回に閉じるのは 10 個までである。1 個は、ラスタライザの面を忘れて中身を閉じるのに、約 90 µs 以下と見積もった（JIT、181 個を 1 度に閉じた計測を個数で割った。この数はアトラスのグリフを捨てる分も含む）。実装の PR の NativeAOT の計測（上と同じ機械と版）では、10 個を閉じる 1 回は中央値 1.66〜1.89 ms、最大 2.28〜3.36 ms で、1 個あたり約 0.17〜0.19 ms だった。フレームを頼む物が無い時に走るので、フレームは長くならない。残りは次の手の空いた時に回す。閉じる直前に、もう一度時刻を見る
  - **動き続けるアプリ（決定）:** 仕事の無い時が 30 秒来なければ、フレームの中で、1 フレームに 1 個だけ閉じる。実装の PR の NativeAOT の計測（上と同じ機械と版、3 回）では、1 個を閉じるフレームは中央値 0.26〜0.34 ms、p95 0.53〜0.69 ms、最大 1.13〜1.53 ms で、60 Hz の 1 フレーム（約 16.7 ms）を超えた物は無かった。閉じないフレームは中央値 20〜29 µs（閉じない base は 26〜27 µs）である。どちらも、フレームの中の割り当ては 0 B だった
  - **費用:** 変わらないフレームで増える物は無い。中身を読む所が、読むたびに時刻を 1 つ書く。読むのは整形と、新しいグリフを描く時だけである
  - **戻らない分:** 190 のファミリーを流すと、private bytes が 34〜35 MB 増えた（JIT、3 回ずつ）。使っていない物を 1 度に閉じると、一覧を開いたままでは 11.5〜15.8 MB、一覧を閉じた後では 16.4〜20.3 MB が戻った。この計測は `Font` ごと閉じ、アトラスのグリフも捨てた形である。中身だけを閉じる形は、実装の PR で NativeAOT で測った（上と同じ機械と版、3 回）。一覧で 184 個を開いた後の private bytes は 37.0〜42.2 MB で、184 個の中身をすべて閉じた後は 25.0〜25.8 MB だった。閉じない base は、同じ所で 40.3〜40.8 MB で、差は 14.5〜15.8 MB である。残りは、アトラスのページ、DirectWrite が自分で持つ物、managed の領域である。マージした版（01dc0b3e2）では、戻る量が約 3 MB に減った（#2304 のジョブ。閉じない base の別のプロセスと比べた値）。そこで、1 つのプロセスの中で段ごとに測り直した（i7-1065G7、NativeAOT、01dc0b3e2 と ee689991 を交互に 5 回ずつ）。一覧で 184 個を読んだ後の private bytes は、01dc0b3e2 が 17.0〜30.9 MB（中央 22.9）、ee689991 が 35.5〜38.6 MB（中央 37.7）だった。184 個の中身をすべて閉じた後は、01dc0b3e2 が 11.7〜20.3 MB（中央 17.2）、ee689991 が 22.0〜24.6 MB（中央 22.6）である。閉じて戻った量は、01dc0b3e2 が 5.3〜10.7 MB、ee689991 が 11.1〜16.2 MB だった。戻る量が減ったのは、閉じる前に持つ量が減ったからである。閉じた後の量は、01dc0b3e2 の方が約 5 MB 少ない。managed のヒープはどの段も 3.8〜4.4 MB で、差は managed の外にある。2 つの版の間に、main から行 T23（#1987）が入った。T23 は、1 つのフォントのグリフを 1 本のスレッドにまとめ、提供元が `IDWriteFont::CreateFontFace` で face を作るのをやめた。そこで、#1987 の直前（5a9fb0979）と #1987（ba9d31f55）を、同じ場面（一覧で 184 個を開く。`measure/t20-base-scene` の e7edab3fb）で比べた（同じ機械、NativeAOT、交互に 5 回ずつ）。DirectWrite の face を作った数（`IDWriteFont::CreateFontFace` と `IDWriteFontFaceReference::CreateFontFace` の呼び出しの合計）は、#1987 の直前が 5 回とも 1,227、#1987 が 5 回とも 186 だった。184 個を開いた後の private bytes は、#1987 の直前が 25.3〜29.7 MB（中央 26.9）、#1987 が 11.3〜19.7 MB（中央 19.7）である。T23 の前は、1 つのフォントに平均 6.7 個の face ができ、閉じるとそれが戻っていた。戻る量が減ったのは、T23 で face が減り、閉じる前に持つ量が減ったからである。また、同じ組で 2 番目に走った回は、閉じる前の量が多かった（01dc0b3e2 では、2 番目の 2 回が 30.8 MB と 30.9 MB、1 番目の 3 回が 17.0〜22.9 MB）。#2304 のジョブの 1 回目に出た 34 MB は、この 10 回では出なかった
  - **公開の口（導いた: アプリが変えられる口を置かない）:** 30 秒も、1 回に閉じる数も、アプリからは変えられない。WinUI、GPUI、Avalonia には、開いたフォントの扱いを変える口が無い。Skia には数の上限を変える `SkGraphics::SetTypefaceCacheCountLimit` がある（`include/core/SkGraphics.h` 83 行目）が、時間で閉じる形には当たらない。閉じても、次に使う時に開き直すので、アプリに見えるのは開き直しの時間だけである。値を変えたい場面が見つからないうちは、公開の API を増やさない
  - **比べたもの:** 使っていないフォントを自分から閉じるのは、上流の 7 つのうち 3 つである。Qt 6.10.1 は量と時間で片付ける。タイマーは 10 秒で（`src/gui/text/qfont.cpp` 3355〜3356 行目）、量が上限（最小 4 MB、3360 行目）を超えた時だけ片付ける（3549 行目）。Skia（`fae1d2bdc4`）は、面の数が 1,024（`src/core/SkGraphics.cpp` 90 行目）に達すると、キャッシュだけが持つ面を 4 分の 1 捨てる（`src/core/SkTypefaceCache.cpp` 43〜57 行目）。Blink（`05bd127a05`）は最近の 64 個を強い参照で残し（`font_data_cache.cc` 43 行目）、ほかは GC に任せる。GPUI、Flutter、Avalonia、WinUI は、開いたフォントを持ち続ける。Flutter が空にするのは、フォントを登録した時だけである（`engine/src/flutter/lib/ui/text/font_collection.cc` 172 行目）。時間だけで決める上流は無い。閉じた物を、アプリに見えない所で開き直す上流も無い。どの上流も、アプリやキャッシュの外が持つ間は閉じない。退けた形は `docs/design-decisions.md`「使っていないフォントを閉じる（行 T20、Issue #2120）」にある
- **FontPicker（内部の選択。その場で作り直すことは決定のとおりで、どのシグナルを読むかと、#1683 の後に入れる順は、アプリから見える違いを作らない）:** 一覧（§13.1「フォントの選択」）は、`FontsChanged` で進む Core の内部のシグナルを読む `Computed` にし、開いている間でもその場で作り直す。見本の描き方（`FontSamples`）も捨てて作り直す。行 B2b の FontPicker の PR（#1683）が入った後に入れる
- **テスト（内部の選択。アプリから見える違いは無い。テストは利用者のフォントを変えない。CI と手元の利用者の OS の状態を変えずに、同じ道を、知らせとイベントの差し替えで通せるためである）:** テストはフォントを入れない。Core と FontPicker のテストは、`FontsChanged` を自分で知らせるテストの提供元を使う。`DirectWriteFontProvider` のテストは、待つイベントを内部の口で差し替え、テストが立てたイベントで、UI スレッドで取り直して 1 回知らせることを確かめる
- **ほかの OS:** macOS（行 P06）は Core Text の `kCTFontManagerRegisteredFontsChangedNotification`、Linux（行 P04）は fontconfig の `FcConfigUptoDate` で、同じ契約を入れる（どちらも、その行で読んでから決める）

同梱フォントは SIL Open Font License（OFL、静的リンク・改変・同梱に制約なし）のもので、OS のフォールバックがどのフォントも返さなかったときの終点にだけ使う（F1 の Grill で決定）。中身は `.notdef`（幅 1 em の矩形）と基本ラテン文字（U+0020–007E）だけで、Regular の 1 つ。Noto Sans（`notofonts/latin-greek-cyrillic`、OFL 1.1、Reserved Font Name なし）の Regular から fontTools で抜き、`.notdef` を幅 1 em の矩形に描き直し、ファミリー名を「XylemUI Fallback」に変える。作り方のコマンドと元のファイルの SHA-256 は、テスト用のフォントと同じ形で README に書く。CJK・絵文字・キリル文字などは同梱しない。比べる相手のどれも CJK のフォールバック用のフォントを同梱せず、デスクトップ版の Windows は日本語（Yu Gothic など）と絵文字（Segoe UI Emoji）のフォントを持つ（Server Core やコンテナの Windows は持たないことがあり、そこでは日本語が豆腐になる）。CJK の基本範囲（約 2 万字）のサブセットだけで数 MB になり、配布物の目安（§11.3 の受け入れ、5 MB 以下、今は 4.1 MB）を超える。同梱フォントは埋め込みリソースとして実行ファイルに含め、リソースのストリームから `byte[]` へ 1 回だけ写し、その配列を写さずに HarfBuzz とラスタライザに渡す（Windows は DirectWrite の `IDWriteInMemoryFontFileLoader`、Linux は FreeType の `FT_New_Memory_Face`、§5.0.3）。OS のフォントは、ファイルを読み取り専用で写像して開き（`Font.FromFile`）、バイト列を写さない。日本語・韓国語・絵文字のフォントは 1 つ 13〜14 MB あり、読んで写すと、最初のフォールバックで private bytes が 65.0 MB 増え、39.7 ms かかった。写像すると、ページはファイルのもので DirectWrite の写像とも共有され、+0.6 MB（プロバイダを作る分を含む）、1.2 ms 前後になった（NativeAOT、`XylemUI.E2E` の `font-fallback`、`docs/benchmarks/f1-fallback.md`）。

**テストのフォント（S8 の Grill でオーナーが決定）:** テキストのテストは、OS のフォントに依らないよう、Noto Sans JP（OFL）から ASCII とテストで使う日本語だけを抜いた小さなサブセットをテストに置き、ライセンスと作り方（`pyftsubset` のコマンド）を添える。省略記号（U+2026）も持つ。切った文字の golden に「…」を描くためである（行 T17、PR #1576。前は持たず、golden の「…」は `.notdef` の空白だった）。足した字形は最後の番号（472〜474）に置き、ほかの字形の番号とテストの期待値を変えない。同じ形で、期間の書式が使う en dash（U+2013）も 475 番に持つ（PR #1940。前は、日付と時刻の期間の golden で「–」の所が空白だった）。製品の同梱フォントと DirectWrite のフォールバックは行 F1（上の「F1 の方式」）

**フォールバック解決の終端保証**: OSフォントにも同梱フォールバックフォントにもグリフが存在しない文字（未知の言語、最新のUnicode絵文字、未インストールの特殊記号等）が入力された場合の挙動を定義する。対策なしでは、フォールバック解決が終端せず無限ループに陥るか、HarfBuzzがグリフID`0`（`.notdef`、いわゆる「豆腐」）を返した後のアドバンス幅計算が想定外の値になり、以降の文字の配置座標がすべてずれるリスクがある。

**採用: 同梱フォールバックフォントには、明確に規格化されたサイズ（幅1emの矩形）を持つ`.notdef`グリフを必ず含める。フォールバック解決チェーン（§4.1のステップE）の最後は、OS解決・同梱フォント双方で見つからない場合、必ず同梱フォントの`.notdef`を返して探索を打ち切るという終端規則で確定させる。** これにより、どのような入力に対しても`ResolveWithFallback`（§4.5）は有限時間で必ず `Font` が null でない `FontMatch` を返し、`Length` は 1 以上なので文字列の終わりまで必ず進むことが保証され、後続のシェーピング・レイアウト計算が未定義状態に陥ることを防ぐ。

エンジンが `.notdef` の矩形を描く形は採らない（D3 の Grill、Issue #441）。理由は要件である。OS にフォントが無い環境（Server Core、コンテナ、CI）でも、フォールバックが必ず終わる（GPUI はどの候補も解決しないと panic する、`crates/gpui/src/text_system.rs` 370〜389 行目）。豆腐が、ふつうのグリフと同じ経路で、切り抜き・変換・ClearType・キャレットの位置を通って同じ見た目になる。比べた 3 つも、エンジンで箱を描かず、フォントの `.notdef` を使う（skparagraph の `modules/skparagraph/src/OneLineShaper.cpp` 147〜160 行目、Avalonia の `src/Avalonia.Base/Media/TextFormatting/TextCharacters.cs` 217〜245 行目）。費用は、フォントのファイルが 14,416 バイト（`src/XylemUI.Text/Fonts/XylemUIFallback.ttf`）で、NativeAOT の実行ファイルの中では約 14 KB である（`docs/benchmarks/f1-fallback.md` 45 行目のマップファイル）。

### 4.6 カラー絵文字フォーマットのv1範囲

カラー絵文字にはCOLR/CPAL、CBDT/CBLC、sbix、SVGの複数形式があり、フォントによって採用形式が異なる。

**採用（v1）: 色のグリフは、グリフと同じラスタライザ（§5.0.3）で描く。** Windows は、DirectWrite の `IDWriteFactory4::TranslateColorGlyphRun` で色のグリフを COLRv0 の層に分け、層ごとのグレースケールのカバレッジを層の色で CPU の上で重ねる（GPUI と同じく COLRv0 を描く。Zed v1.24.3 の `crates/gpui_windows/src/direct_write.rs` 938〜967 行目。§5.0.3「色のグリフ」）。T6 の Grill では、OS が描く形式すべて（COLRv1 のペイントの木・SVG・ビットマップを含む）を Direct2D で描くと決めた（Issue #187）が、実装して測ると、Direct2D の COLRv1 は初めて出る絵文字 1 つに 4〜4.6 ms（COLRv0 の 10〜30 倍）かかり、Direct2D と WIC を読み込むとプライベートメモリが 8.5 MB 増えた（§11.3 の目安の 64 MB を超える）。比べた 3 つ（GPUI・Flutter・Avalonia）は、この機械（Windows 11 26300）でどれも COLRv0 で描いていた（Skia の COLRv1 の経路は Windows 11 の SDK でビルドしたときだけ入る。`src/ports/SkScalerContext_win_dw.cpp` 433 行目。Flutter 3.47.7 と Avalonia 12.1.4 は、画面では COLRv0 の絵文字だった）。そこで COLRv0 だけを描く形に決め直した（PR #192 で Q11、オーナー決定）。Windows 11 の Segoe UI Emoji は COLR の version 1 で、3,487 グリフのそれぞれが v0 の層と v1 のペイントの木を持つ（fontTools で読んだ）ので、どの絵文字も v0 の層で描ける。T9 の Grill（Issue #207）で、PNG のビットマップの色のグリフ（sbix・CBDT。DirectWrite の `DWRITE_GLYPH_IMAGE_FORMATS_PNG`）も描くと決めた（Flutter と Avalonia と同じ。§5.0.3「色のグリフ」の「PNG のビットマップ」）。COLRv1 のペイントの木と SVG は、比べた 3 つがどれも Windows の出荷されたビルドで描かず（Skia の COLRv1 の経路は Flutter と SkiaSharp の SDK では入らず、SVG のデコーダーはどちらも登録しない）、Windows のフォントにもそれだけのグリフが無い（Windows 11 26300 の色のフォントは Segoe UI Emoji だけで、どのグリフも COLRv0 の層を持つ）ので、v1.x の行 T11 に送る。macOS は Core Text が描くので、Apple Color Emoji（sbix）も描ける。Linux は FreeType の COLR/CPAL（Noto Color Emoji は COLRv1 に移行済みで、ベクターベースのため HiDPI や拡大縮小で画質が落ちない）（T4 の Grill）。色のグリフは、単色のグリフとは別の種類のページ（premultiplied の BGRA）に入れる（GPUI も色のグリフを別のアトラスで描く）。T4 では行 T6 に送り（T4 の Grill）、T6 で入れた。

**大きい絵文字（行 T3、Issue #1812）:** アトラスのプロットに入らない絵文字は、COLRv0 の層を図形として塗り、PNG の絵は伸ばして描く（§5.0.3「プロットより大きい文字」）。

**対象外（v1では実装しない）**: Linux の FreeType の経路での sbix、CBDT/CBLC（旧Android/旧Noto Color Emojiのビットマップ形式）、SVG-in-OpenType。同梱フォントは絵文字を持たない（§4.5、F1 の Grill）ので、絵文字は OS のフォールバックが返すフォントで描く。Linux で OS側フォールバック解決で得られたフォントがsbix等の非対応形式だった場合、色情報のないモノクロ輪郭で表示するフォールバック処理を用意する（クラッシュを避けるための最低限の縮退動作）。

**ロードマップへの明記**: macOS の Apple Color Emoji は Core Text が描く（T4 の Grill）。Linux の FreeType の経路での sbix・SVG・CBDT/CBLC は§10.4の段階的実装順序における**v1.x（v1.0達成後の追加フェーズ）**として明示的にロードマップへ位置づける。「対象外」は「いつか対応する」の曖昧な先送りではなく、v1.0の後続フェーズとして具体的に追跡する。

### 4.7 IME（P02c の Grill でオーナーが決定、Issue #506）

変換中の文字（未確定の文字）を欄の中に描き、OS の IME と文書をやりとりする。実装は行 P02c で、PR を 3 つに分ける。1 つ目は Core の口と欄の描き方とヘッドレスの道具、2 つ目は Windows の TSF、3 つ目はタッチキーボードと入力の種類と計測である。Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）・Chromium・WPF と、Microsoft の文書を読んで決めた。

**比べた 5 つ:**

- Flutter・Avalonia・GPUI の Windows は IMM32 である。3 つとも IME 自身の変換の窓を隠し、変換中の文字を欄の中に下線 1 本で描く。文節の区切りは描かず、IME の問い合わせ（`WM_IME_REQUEST`）にも答えない。Flutter の `OnImeRequest` は空で、TODO だけがある（`engine/src/flutter/shell/platform/windows/flutter_window.cc` 997〜1003 行目）
- Chromium は 2019 年に TSF を既定にし（コミット ddcdbef496）、2024 年に IMM32 のコードを消した（cc3c872a63、"Remove IMM32 from Windows"）
- WPF は TSF の文書の口（`System.Windows.Documents.TextStore`、`ITextStoreACP` の実装）を持つ

**方式: Windows は TSF。** 要件に挙げた再変換・周辺の文字・タッチキーボードを、すべて満たせるのは TSF だけである。

- IMM32 でも、`WM_IME_REQUEST` に答えれば、再変換（`IMR_RECONVERTSTRING`）と周辺の文字（`IMR_DOCUMENTFEED`）は扱える。`IMR_DOCUMENTFEED` は、IME が変換の精度のために、変換した文字を文書から取り直す問い合わせである（Microsoft Learn の IMR_DOCUMENTFEED）。この節の前の版は「IMM32 には周辺の文字を渡す仕組みが無い」と書いていたが、誤りだった
- TSF でしか届かないものがある。タッチキーボードの予測と自動修正（`TS_STATUS` の `TS_SS_TKBAUTOCORRECTENABLE`・`TS_SS_TKBPREDICTIONENABLE`）、入力の種類の通知、候補の窓を欄にそろえること（`TS_SD_UIINTEGRATIONENABLE`）である。`SetInputScope` の文書は、文書の管理（Document Manager）に結び付いていない窓では、タッチキーボードなどへ通知しないと書く。WPF の `TextStore` の説明は、文書の口が IME の入力・音声入力・手書きを可能にすると書く
- IME そのものは TSF で作ることが求められ、IMM32 の IME は止められる（Microsoft Learn の Input Method Editor requirements）。TSF の働きは、TSF も IMM32 も使うように書かれていないアプリにも、Windows XP から与えられる（Microsoft Learn の ImmDisableTextFrameService の説明）
- 実装は、OS から呼ばれる文書の口 `ITextStoreACP2`（25 のメソッド）と、変換の始まりと終わりを受ける `ITfContextOwnerCompositionSink`、表示の属性を読む `ITfTextEditSink` である。OS から呼ばれる COM なので、`XylemUI.Platform.Windows` のほかの COM と同じく、手書きの vtable で書く。宣言は TerraFX.Interop.Windows（`ITextStoreACP2`・`ITfThreadMgr` などを持つ）、OS から呼ばれる側は、最初の欄が `[UnmanagedCallersOnly]` の関数の表を指す構造体（`TextAnalysisSource`・`DirectManipulationViewport` と同じ）にする。source-generated COM（`[GeneratedComClass]`・`StrategyBasedComWrappers`）は、インターフェースの属性をリフレクションで読み、F1 で実行ファイルを 0.43 MB 大きくしたので使わない（`docs/design-decisions.md`、`.cursor/rules/interop.mdc`。スパイク #510 は試作なので使った。Issue #535）。組み込みの COM 相互運用は、実行時に IL を作るので NativeAOT で使えない。スレッドの管理（`ITfThreadMgr`）は UI スレッドに 1 つで、WPF の `TextServicesHost` と同じく、欄の文書の管理と文脈を作って積む（`CreateDocumentMgr`・`CreateContext`・`Push`）。作るのは、木が欄の相手を結ぶとき（`Attach`）で、外すとき（`Detach`）に捨てる。TSF に渡すのはフォーカスのある 1 つの欄の文書だけである（P02c の 2 つ目の PR）。フォーカスは `AssociateFocus` で窓に結ぶ。窓を壊す前に外す（壊した後の `AssociateFocus` は `E_INVALIDARG` を返した、スパイク #510）
- 変換中に IME が文書に書いた文字（`SetText`・`InsertTextAtSelection`）は、欄に変換中の文字として渡す（`Compose`）。変換していない間は確定した文字として渡す（`Replace`）。編集が終わったとき（`ITfTextEditSink::OnEndEdit`）に、変換中の範囲と文節の表示の属性を読み直し、欄の変換中の文字をその範囲と文節に合わせる（P02c の 2 つ目の PR）
- 変換中の範囲は、変換の見え方（`ITfCompositionView::GetRange`）から読む。`OnUpdateComposition` の新しい範囲は、Google 日本語入力では毎回 null だった（スパイク #510）

**文字の入力の相手（Core）:** OS の IME は、欄の文字・選択・位置を読みに来て、書き換えを頼む。この節の前の版の `ITextInputBackend` は、アプリから OS へ押し付ける形で、TSF とは向きが逆だった。GPUI の `InputHandler` は、macOS の `NSTextInputClient` と 1 対 1 の口で、Windows でも同じ口を使う（`crates/gpui/src/platform.rs` 2236〜2420 行目）。XylemUI もこの形にする。

```csharp
// XylemUI（Core）。欄が実装し、フォーカスを得たときに木に登録する。位置は UTF-16 コード単位
internal interface ITextInputClient
{
    int Length { get; }                                         // 変換中の文字を含む、欄の文字の長さ
    void CopyText(int start, Span<char> into);                  // 範囲の文字
    TextSelection Selection { get; }
    void Select(TextSelection selection);                       // IME が選ぶ。IME へは知らせない
    (int Start, int End)? Composition { get; }                  // 変換中の範囲。無ければ null
    bool BoundsOf(int start, int end, out Rect bounds);         // 範囲の画面の位置。ウィンドウの論理の画素。レイアウトの前は false（TS_E_NOLAYOUT）
    bool PositionAt(Vector2 point, out int position);           // 窓の点の下の位置。文字の外なら最も近い位置（TSF の GetACPFromPoint）
    void Replace(int start, int end, ReadOnlySpan<char> text);  // start〜end を確定した文字で置き換える
    // start〜end を text で置き換え、変換中の文字にする。変換が無いときも、置き換えるのは選択ではなく
    // この範囲（TSF の SetText と同じ）。cursor と clauses は text の中の位置
    void Compose(int start, int end, ReadOnlySpan<char> text, int cursor, ReadOnlySpan<ImeAttributeRun> clauses);
    void EndComposition();                                      // 変換が終わった（確定か取り消し）
    bool ReadOnly { get; }
    TextInputKind Kind { get; }
}

public enum TextInputKind { Text, Url, Email, Number, Telephone, Password }

// 変換中の文字の中の位置。線の形・太さ・色は、IME の表示の属性（TF_DISPLAYATTRIBUTE）のとおり
public readonly record struct ImeAttributeRun(
    int Start,
    int End,
    DecorationStyle? Line,      // §4.8。null なら線を引かない（TF_LS_NONE）
    bool Thick,                 // fBoldLine
    Color? LineColor = null,    // crLine。null なら、この範囲の文字を描く色（TextColor があればそれ、無ければ欄の文字の色）
    Color? TextColor = null);   // crText。null なら欄の文字の色
```

- 変換の状態（変換中の文字、その中のキャレット、文節）は欄が持つ。木のノードには持たせない。この節の前の版の `ImeCompositionState` と `SurroundingText` は使わない。周辺の文字は、OS が `CopyText` で直接読む。文字のシグナルには、確定した文字だけを書く。アプリが確定の前の文字を受け取らないためで、Avalonia も変換中の文字を `PreeditText` に分け、`Text` に入れない（`TextBoxTextInputMethodClient.cs` 147〜157 行目の `SetPreeditText`、12.1.4。P02c の 1 つ目の PR）
- **変換中の文字を含むシグナル（行 PP1 の Grill の 1 巡目の 9 で決定、[Issue #1094 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454538191)）:** 上の決定（文字のシグナルには確定した文字だけを書く）は変えない。欄は、それとは別に、確定した文字と変換中の文字を合わせた「欄に見えている文字」の読み取り専用のシグナルを持つ。候補の一覧（§7.3「ポップアップの 3 つの種類」、§13.1「候補の一覧」）は、こちらを読んで、打っている途中から候補を絞る。書くのは、確定した文字が変わった時と、変換中の文字が変わった時（`Compose`・`EndComposition`）である。割り当ては新しい文字列 1 つの分で、下の「費用」の、変換中の文字の更新の規則と同じである
  - Flutter の `TextEditingValue` は、変換中の範囲を `composing` として同じ `text` の中に持ち（`services/text_input.dart` 1045 行目）、`RawAutocomplete` はその値で候補を作り直す。zed も変換中の文字をバッファへ入れ、補完を始める（1 巡目の 9 の記録）。WinUI の TextBox は、変換中も変更の通知を受け（`dxaml/xcp/core/native/text/Controls/TextBoxBase.cpp` 3770〜3771 行目の `IMF_IMEALWAYSSENDNOTIFY`）、変換中の `EN_CHANGE` でも `Text` を書き直して `TextChanged` を出す（同 669〜689 行目、`TextBox.cpp` 342〜426 行目。`BeforeTextChanging` だけは変換中に出さない、375〜378 行目）。AutoSuggestBox は、その `TextChanged` を 150 ms の後に自分の `TextChanged` として出す（`dxaml/xcp/dxaml/lib/AutoSuggestBox_Partial.cpp` 47・451〜476・2274〜2286 行目）。どちらも microsoft-ui-xaml のコミット `63a885f3d6` で読んだ。Avalonia だけは、変換中の文字を `PreeditText` に分けるので、`AutoCompleteBox` は確定まで絞らない
  - 形は決定（[行 PP1 の 2 巡目の問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）: アプリが作る `TextEditing` を `TextFieldOptions.Editing` に渡し、欄が書く。アプリは `TextEditing.Value`（`IReadOnlySignal<TextEditingValue>`）を読む。`TextEditingValue` は `readonly record struct TextEditingValue(string Text, TextSelection? Composition)` で、`Composition` は変換中の範囲（無ければ null）である。Flutter の `TextEditingController` と同じく、アプリが作った物を欄へ渡す形である。1 つの `TextEditing` を同時に 2 つの欄に渡すと、2 つ目の欄の作成で `InvalidOperationException` を投げる。欄が破棄されると（`Show` で消した時など）、欄は `TextEditing` を手放し、次の欄が使える。欄の無い間（提案、オーナーの確認待ち、Issue #1903）は、`Value` は最後に見せていた文字のまま（変換は null）で、文字のシグナルには追わず、`InsertAtomic` は `InvalidOperationException` を投げる。分けない範囲（§13.1「不可分の範囲の API」）は残し、次の欄の文字が `Value` と同じなら引き継ぎ、違えば、アプリが文字を書いた時と同じく外す。Flutter の `TextEditingController` も、欄と別に生き、値を持ち続ける（3.50.4 の `widgets/editable_text.dart` 231 行目の `ValueNotifier<TextEditingValue>`）

    ```csharp
    // XylemUI.Primitives に足す。形は決定（行 PP1 の 2 巡目の問い 6、Issue #1094 のコメント）
    public sealed class TextEditing
    {
        public TextEditing();                                    // UI スレッドで作る（§2.12）
        public IReadOnlySignal<TextEditingValue> Value { get; }  // 欄が書く。欄に渡す前は ("", null)
    }

    public readonly record struct TextEditingValue(string Text, TextSelection? Composition);

    // TextFieldOptions に足す
    public TextEditing? Editing { get; init; }
    ```
  - `MaxLength` を超えた変換中の文字は、欄に描いているとおり、切らずに見せる（決定（[行 PP1 の 2 巡目の問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1094#issuecomment-7454795344)）。下の「最大の長さと元に戻す」のとおり、欄は確定の時に切るので、確定すると文字が短くなることがある
- 木は、フォーカスのあるノードの相手を持つ。フォーカスが相手を持つノードへ移ると、プラットフォームは IME を有効にし、相手を持たないノードへ移ると無効にする。Avalonia と GPUI も、文字を受け付けない部品にフォーカスがあるときは IME を外す（GPUI の `crates/gpui_windows/src/events.rs` 683〜711 行目の `ImmAssociateContextEx`）。Windows では、文書の管理を外す（`AssociateFocus` に null）だけでは IME は止まらない。半角/全角で IME を入れ直すと IMM32 の道が働き、既定の変換の窓が出た。入力の文脈も外す（`ImmAssociateContextEx` に null。外した後の `ImmGetContext` は 0、スパイク #510）。無効の間、キーは命令として配る。窓が非活性の間も、相手は結んだままにする。OS は窓ごとに入力の文脈を保ち、窓に戻ると変換を続けられるためである（P02c の 1 つ目の PR）
- macOS と Linux は、後の行で同じ口につなぐ

**アプリから OS への知らせ:** OS の IME は欄の文書の写しを持つので、OS を通さずに欄が変わったら、欄から OS へ知らせる。知らせないと、再変換・周辺の文字・候補の窓の位置が古い内容で動く。TSF では文書の口の相手（`ITextStoreACPSink`）の `OnTextChange`・`OnSelectionChange`・`OnLayoutChange` に当たる。

```csharp
// XylemUI（Core）。プラットフォームが実装し、木と欄が呼ぶ
internal interface ITextInputPlatform
{
    void Attach(ITextInputClient client, bool showKeyboard); // 木が呼ぶ。フォーカスが相手を持つノードへ移った。前の相手の代わりなら、その変換を確定してから。showKeyboard は指かペンの押下
    void Detach();                                          // 木が呼ぶ。相手を持たないノードへ移った。変換中なら先に確定する
    void TextChanged(int start, int oldEnd, int newEnd);    // 欄が呼ぶ。start〜oldEnd が start〜newEnd になった
    void SelectionChanged();                                // 欄が呼ぶ
    void LayoutChanged();                                   // 欄が呼ぶ。範囲の画面の位置が変わった
    void CommitComposition();                               // 欄が呼ぶ。IME に変換中の文字を確定させる（変換中のアプリの書き込みの前）
}
```

- 文字と選択の知らせは、欄が `Changed` の道（§4.9「値の流れ」）で送る。アプリの書き込み・貼り付け・元に戻す・キーやポインタによる選択の移動が当たる。OS が `Replace`・`Compose`・`Selection` で変えた分は送らない。TSF も、文書の口のメソッドで変えた分には `OnTextChange` を呼ばない（Microsoft Learn の OnTextChange の説明）
- 位置の知らせは、フレームの後に、欄の矩形かスクロールの位置が変わったときに送る。`BoundsOf` が `TS_E_NOLAYOUT` を返したときも、レイアウトが済んだら送る（TSF が求める。Microsoft Learn の OnLayoutChange の説明）
- TSF では、OS は文書を読み書きする前にロックを求める（`RequestLock`、同期と非同期がある）。ロックの間に文書を変えるのは、OS が呼ぶ文書の口のメソッドだけである。アプリはロックの間に文書を変えず、知らせも送らない（Microsoft Learn の RequestLock の説明）。TSF の実装は、ロックの間に欄から来た知らせを溜め、ロックが終わってから送る。ロックの間と、溜めた知らせを送っていて残りがある間は、同期のロックを断り（`TS_E_SYNCHRONOUS`）、非同期のロックだけを受ける。ロックの間に求められた非同期のロックは、そのロックのすぐ後、溜めた知らせより先に渡す。溜めた知らせの残りがある間に求められた物は、送り終えてから渡す。その間に欄が変わった分は、溜めた知らせの後ろに並べる。ロックや知らせの中で欄が消えて文書が閉じることがある（確定した文字を受けたアプリが欄を消す時など）。閉じた後は、残りのロックも知らせも OS へ渡さない（Issue #1158）

**変換中の文字の描き方:** 欄は、変換中の文字を選択の位置に入れて文字の葉に書き、文節ごとに下線を付ける。線の形・太さ・色は、IME が表示の属性（`GUID_PROP_ATTRIBUTE` の `TF_DISPLAYATTRIBUTE`）で示すとおりにする。Google 日本語入力は、変換中の文節を太い実線、未変換の文字とほかの文節を点線で示した（スパイク #510）。Chromium も WPF も、IME の線の形（実線・点線・破線・波線）と太さのとおりに描く（Chromium の `ui/base/ime/win/tsf_text_store.cc` 1708〜1751 行目、86c7d7a6。WPF の `CompositionAdorner.cs` 159〜228 行目、bd4acbb1）。Chromium は、IME が示した文字の色と線の色も使う。比べた 3 つの UI フレームワークは下線 1 本だけで、文節を見分けない。下線は範囲のスタイル（§4.8 の `TextDecoration`）で描く。太い線は、ふつうの線の 2 倍の太さにする（Blink は 1 px と 2 px、`third_party/blink/renderer/core/paint/styleable_marker_painter.cc` 176〜188 行目、19cfb62b）。波線（`TF_LS_SQUIGGLE`）は、`DecorationStyle.Wavy` で描く。文節の下線は、両端を 1 論理画素ずつ縮める。変換中の文字の最初の文節の左端と最後の文節の右端も縮める（Blink と同じ。Blink のコメントは、これを害のない副作用と書く）。同じ形の文節が隣り合っても区切りが見えるためで、Google 日本語入力は未変換の文字とほかの文節を同じ点線で示した。Blink も両端を 1 px ずつ縮め（`styleable_marker_painter.cc` 163〜170 行目、19cfb62b）、WPF も文字の高さの 0.09 倍の隙間を空ける（`CompositionAdorner.cs` 178・421 行目、bd4acbb1）。縮めるのは変換中の文節の範囲だけで、公開の `TextDecoration` には足さない（Issue #518）。同じ見た目の文節が隣り合っても、範囲を 1 つにつながず、文節ごとに範囲を持つ。つなぐと、間の端が縮まない（PR #523 のレビュー）。文節の印は `DecorationLines` の使っていないビットに持たせ、範囲の大きさ（§4.8）を変えない。`bool` を足すと、見た目の範囲が 60 バイトから 64 バイトに、リンクが 144 バイトから 152 バイトになった（P02c の 1 つ目の PR）。文節の下線は、字形と重なる所も空けずに引く。範囲の装飾の下線は字形を避けるが（§4.8）、漢字の下端が下線に掛かると、太い下線が字の下で途切れた（P02c の 1 つ目の PR の画素のテスト）。Blink は文節の下線を行の下端に引くので、字形と重ならない（`styleable_marker_painter.cc` 195〜198 行目、19cfb62b）。キャレットは変換中の文字の中の、IME が示す位置に描く。

**最大の長さと元に戻す（Issue #518）:**

- 変換中の文字は `MaxLength` を超えてよく、確定のときに収まる分で切る。切ったら、IME の写しが古くならないよう、欄は `TextChanged` と `SelectionChanged` で知らせる（キャレットも切った位置へ動く）。Avalonia（`TextBox.cs` 1190〜1215 行目、12.1.4）・WPF（`TextStore.cs` 1944〜1955 行目、6e82b1f8）・Blink（`typing_command.cc` 437〜444 行目、e8b9ab62）も確定のときに切る。Flutter の Windows の既定は、変換中も打つたびに切る（`services/text_formatter.dart` 517〜531・578〜584 行目、3.47.8）
  - 行 B9 の formatter（§13.1「編集の通り道」）も同じで、確定した文字を formatter が変えたか拒んだら、同じく知らせる（行 B9 の実装の 2 つ目の問い 8 で決定、[Issue #1151 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7646785764)）
  - 切る所は、サロゲートペアの間にしない。確定で変わった部分は、変換の範囲から求める。前と後の文字の比べだけでは、`@` の前に `@` を入れた時に、どちらが新しいか決まらず、分けない範囲（§13.1「編集の通り道」）が動かない（Issue #1164）
- 1 回の変換（始まりから確定まで）を、元に戻す 1 回分にまとめる。直前に打った文字とはまとめず、変換の途中の文字は履歴に入れない。取り消した変換は履歴に残さない。WPF は 1 回の変換の記録を 1 つにまとめ（`TextStore.cs` 4040〜4077 行目の `MergeCompositionUndoUnits`）、zed も変換の更新と確定を 1 つの記録にまとめる（`crates/editor/src/input.rs` 2858〜2946・2948〜3086 行目の `ime_transaction`、v1.25.3）。Flutter は変換中の値を履歴に入れない（`widgets/editable_text.dart` 5863〜5890 行目）

**フォーカスとアプリの書き込み:**

- 変換中にフォーカスが移ったら、変換中の文字を確定する。Avalonia と GPUI も確定する（GPUI は `CPS_COMPLETE`、同じ 683〜711 行目）。Flutter は取り消すので、打った文字が消える（`text_input_manager.cc` 126〜143 行目の `CPS_CANCEL`）。TSF では `ITfContextOwnerCompositionServices::TerminateComposition` で確定する。確定は呼び出しの中で終わり、`OnEndComposition` は戻る前に届く（スパイク #510）
- 変換中にアプリが文字のシグナルに書いたら、先に変換を確定してから、アプリの値を置く（§4.9「値の流れ」）。欄だけで確定すると、IME は変換を続けたままになるので、欄は `ITextInputPlatform.CommitComposition` で IME に確定させる。TSF では `TerminateComposition` に当たり、`EndComposition` は呼び出しが戻る前に欄へ届く（スパイク #510）
  - **今と同じ値を書いた時（決定、[Issue #1164 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1164#issuecomment-7985265304)）:** 違う値を書いた時と同じく、変換を終えて、アプリの値を置く。空の欄で変換中に、消すボタンが `text.Set("")` を呼ぶ時などである。シグナルは変換中の文字を持たないので、同じ値でも、欄に見える文字は変わる。シグナルは、ふだん同じ値の書き込みを知らせないので、欄が、変換している間だけ、同じ値も知らせる内部の印（`Signal<T>.TellsEqualWrites`）を付ける。この間は、同じ値の書き込みで、シグナルを読む Effect も走る。欄が自分で書いた値では、変換は終わらない。Flutter も、`text` への書き込みと `clear()` で変換の範囲を空にする（`editable_text.dart` 276〜282・364〜366 行目、3.47.8）。Avalonia は `Text` が変わった時だけ `PreeditText` を消すので、同じ値では残る（`TextPresenter.cs` 1091〜1097 行目、12.1.4）
- 変換中に欄を押したときも、キャレットを動かす前に `CommitComposition` で確定させる。押すと選択が IME を通さずに動くので、変換を続けたままにすると、IME の写しと欄がずれる（P02c の 1 つ目の PR）

**候補の窓:** TSF の IME は、範囲の画面の位置を問い合わせる（`ITextStoreACP2::GetTextExt`）。欄は `BoundsOf` で、葉の行とグリフから求めた位置を返し、プラットフォームが画面の物理の画素に直す。レイアウトが済む前は `TS_E_NOLAYOUT` を返す。`OnLayoutChange` を送ると、TSF は位置を問い合わせ直し、候補の窓は欄についてくる（スパイク #510）。

**タッチキーボード:** 指かペンで欄を押してフォーカスが入ったら、`InputPane` の `TryShow`（`IInputPaneInterop::GetForWindow` で窓の分を取る、Windows 10 1607 から）で出し、相手を持たないノードへフォーカスが移ったら `TryHide` で隠す。マウスやキーでフォーカスが移ったときは出さない。Chromium は、TSF に任せる形を一度入れたが、出たり消えたりがそろわず、2020 年に外して自分で出す形にした（コミット 125cf9f247、"Cleanup TSF InputPanelPolicy changes"）。

フォーカスを入れた押下の種類は、木のフォーカスの管理が持つ（押下で指・ペン・マウスを覚え、キーで消す）。相手を結ぶとき（`Attach`）に、指かペンの押下なら `showKeyboard` を真にして渡す。ある欄から別の欄へフォーカスが移るときは、外して結び直すのではなく 1 回の `Attach` にする。タッチキーボードが欄の間で消えて出直さないためである。相手を持たないノードへ移ったとき（`Detach`）に隠す（P02c の 3 つ目の PR）。

**入力の種類:** `TextFieldOptions.InputKind`（ふつう・URL・メール・数字・電話番号）を、TSF の入力の種類として伝える。文書の属性 `GUID_PROP_INPUTSCOPE` を求められたら、`ITfInputScope` のオブジェクトを返す（`IS_URL`・`IS_EMAIL_SMTPEMAILADDRESS`・`IS_NUMBER`・`IS_TELEPHONE_FULLTELEPHONENUMBER`・`IS_PASSWORD`、ふつうは `IS_DEFAULT`）。Chromium も同じ形で渡す（`ui/base/ime/win/tsf_text_store.cc` 884〜950 行目、86c7d7a6。P02c の 3 つ目の PR）。伏せ字の欄はパスワードの種類にする。

**伏せ字と読み取り専用:** 伏せ字の欄は IME を使わない。打った文字を変換の窓や候補に出さないためである。読み取り専用の欄は、文書の口を読むだけ（`TS_SD_READONLY`）として渡す。

**再変換と周辺の文字:** 文書の口は欄の文字の全体を見せる。IME は確定した文字の再変換も、変換の精度のための周辺の文字も、自分で読む。

**変換中のキー:** TSF の下では、IME が使うキーはウィンドウに届かない。変換中は、F2 や F5 のように IME が変換に使わないキーも届かなかった。メッセージのループで `ITfKeystrokeMgr` を呼ばなくてよい（スパイク #510）。それでも、変換中のキーは欄の命令として配らない。IMM32 の道（縮退）では、IME が使ったキーは `VK_PROCESSKEY` で届くので配らない（§7）。Flutter も `VK_PROCESSKEY` を配らない（`keyboard_key_embedder_handler.cc` 177〜183 行目）。

**縮退:** TSF のスレッドの管理を作れないときは、変換を OS の既定の IME の窓に任せ、確定した文字を `WM_CHAR` で受ける（行 P02b の形、§4.9「IME の前」）。

**費用:**

- 変換していないフレームの割り当ては 0 のまま（§11.3）。変換中の文字の更新は、OS から受け取る新しい文字列の分だけ割り当てる
- `input` に、1,000 文字の欄での変換中の文字の更新 1 回と確定 1 回を足す（配送・レイアウト・描く段に分ける）。今ある `input`・`lists`・`rich-text` と、欄の 4 つの計測が遅くならないこと

**確かめ方:**

- Primitives（ヘッドレス、全 OS）: 変換の開始・更新・確定・取り消し、文節の下線と隙間、確定のときの `MaxLength` と元に戻すの 1 回分、変換中のキャレット、フォーカスが移ったときの確定、変換中のアプリの書き込み、変換中のキー、伏せ字と読み取り専用の欄、IME の有効と無効、欄から OS への知らせ（アプリの書き込み・貼り付け・元に戻す・選択の移動・位置の変化で送り、OS の書き換えでは送らない）
- Windows: 文書の口のメソッドを直接呼ぶ（文字を読む、選択を読む、確定した文字を入れる、ロックの順、`GetTextExt`）。ロックの間に来た知らせが、ロックの後に送られること。`TryShow` と `TryHide` が呼ばれること
- 実機（オーナー）: 実装の前のスパイク（#510）で、作業用のウィンドウに最小の文書の口を付け、Google 日本語入力で変換中の文字・文節の属性・候補の窓の位置・キーの届き方・確定と IME の無効を確かめた。Windows の既定の Microsoft IME は確かめていない。最後に、Todo の欄で、Microsoft IME と Google 日本語入力の両方で、変換・候補の窓の位置・確定した文字の再変換を確かめる。タッチの画面での確かめは行 Q8 に残す（オーナーの機械はデスクトップ）

### 4.8 リッチテキスト（D9 の Grill でオーナーが決定、Issue #417）

1 つのテキストの葉の中で、範囲ごとにスタイル・装飾・リンクを持ち、行の中に部品（インラインオブジェクト）を置く。Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。Flutter の枠組みは `packages/flutter/lib/src/` から、Flutter の engine は `engine/src/flutter/` から、SkParagraph は Flutter の `DEPS` の `skia_revision`（8df24be6）の `modules/skparagraph/` から、Avalonia は `src/` から、GPUI は `crates/` から書く。

実装は 2 つの行に分ける。T12 は範囲のスタイル・装飾・リンク・文字の単位の当たり判定で、行 P02 の前に入れる。IME の変換中の下線（§4.7 の `ImeAttributeRun`）を、同じ範囲の仕組みで描けるためである。T13 はインラインオブジェクトで、T12 の後に入れる。型は 2 つとも、ここで決める（§10.4 の「型・フックは最初から」）。文字の影は行 T14（下の「文字の影」）、波線は行 R5、範囲をまたぐ選択は行 P02b で入れる。

```csharp
// 範囲のスタイル（公開）。null の欄は外側を受け継ぐ: 外の範囲、無ければ葉の TextStyle と文字の色（§3.2）
public readonly record struct SpanStyle(
    FontRequest? Font = null,           // 書体・太さ・斜体・幅（§4.5）
    float? Size = null,                 // 論理画素
    TextLanguage? Language = null,
    float? LetterSpacing = null,        // 論理画素。字の送りに足す
    FontFeatures? Features = null,      // OpenType の機能（'liga' を切るなど）。利用者が 1 度作って使い回す
    Color? Color = null,
    Color? Background = null,
    TextDecoration? Decoration = null,
    TextShadows? Shadows = null);       // 文字の影の並び（行 T14、下の「文字の影」）

[Flags] public enum DecorationLines : byte { None = 0, Underline = 1, Overline = 2, LineThrough = 4 }
public enum DecorationStyle : byte { Solid, Double, Dotted, Dashed, Wavy }
public readonly record struct TextDecoration(
    DecorationLines Lines,
    DecorationStyle Style = DecorationStyle.Solid,
    Color? Color = null,                // null は範囲の文字の色
    float Thickness = 1);               // フォントの太さに掛ける倍率（Flutter の decorationThickness）
public readonly record struct TextShadow(Color Color, Vector2 Offset, float BlurRadius);
public enum PlaceholderAlignment : byte { Baseline, AboveBaseline, BelowBaseline, Top, Bottom, Middle }

// 書き手に足す（公開、NodeTextWriterExtensions の拡張メソッド。今の Write と同じく ref NodeTextWriter で受ける）
public static TextSpanScope Style(this ref NodeTextWriter writer, in SpanStyle style);
public static TextSpanScope Link(this ref NodeTextWriter writer, PointerHandler onClick,
    PointerHandler? onEnter = null, PointerHandler? onLeave = null, in SpanStyle hovered = default);
public static TextSpanScope Link(this ref NodeTextWriter writer, Uri uri, PointerHandler? onClick = null,
    PointerHandler? onEnter = null, PointerHandler? onLeave = null, in SpanStyle hovered = default);   // 行 PL2（下の「URI を開くリンク」）
public static void Inline(this ref NodeTextWriter writer, Element child,
    PlaceholderAlignment alignment = PlaceholderAlignment.Baseline);   // 行 T13

// using で閉じる範囲。ref の欄で書き手を指す（NodeTextWriter は ref struct でないので指せる）
public ref struct TextSpanScope { public void Dispose(); }

// 葉の範囲（internal）。2 つ以上のスタイルか、リンクか、インラインオブジェクトを持つ葉だけが持つ
internal sealed class TextRanges
{
    LayoutRun[] Layout; int LayoutCount;   // (Start, Length, 書体・大きさ・言語・字間・機能)。シェーピングとキャッシュの鍵はこれだけ
    PaintRun[] Paint; int PaintCount;      // (Start, Length, 色・背景・装飾・影の番号・リンクの番号)
    TextShadows[] Shadows; int ShadowCount;   // 行 T14: 影の番号が指す並び。影を持つ範囲がある時だけ作る
    TextLink[] Links; int LinkCount;       // ハンドラ、ホバー中のスタイル
    Placeholder[] Inlines; int InlineCount;   // 行 T13: 子の番号、揃え方、測った大きさ
}
// TextLeaf に足す欄
internal TextRanges? Ranges;   // 範囲を持たない葉は null で、葉の大きさは 8 バイトだけ増える
```

```csharp
// 書き方の例
Text((ref NodeTextWriter w) =>
{
    w.Write("詳しくは ");
    using (w.Link(OpenHelp, hovered: Underlined))
    {
        w.Write("ヘルプ");
    }

    w.Write(" を読む。");
    using (w.Style(Bold)) { w.Write("太字"); }
});
```

- **書き方:** スコープは入れ子にでき、内側の範囲は外側の範囲の欄を受け継ぐ。Flutter の `ParagraphBuilder` の `pushStyle` と `pop`（`painting/text_span.dart` 286〜322 行目）と同じ考えである。書き手は、今の作業用のバッファ（§2.13）と同じく、作業用の `TextRanges` に、閉じた範囲を平らな並びとして書く。書き終えたら、文字と 2 つの並びを葉の物と比べ、文字かレイアウトの範囲が違えば layout の印を、描画の範囲だけが違えば描画の印（`ChangeKind.Color`）を付ける。同じなら何もしない。スタイルとハンドラは、利用者が 1 度作って使い回すもので、書き手は範囲ごとに割り当てない。閉じていないスコープが残ったまま書き手が終わったら、`InvalidOperationException` を投げる
  - Flutter と Avalonia は木（`TextSpan`、`Inline`）で書き、平らな（範囲, スタイル）の並びにしてエンジンに渡す（SkParagraph の `ParagraphCache.cpp` 104〜107 行目、Avalonia の `TextBlock.cs` 700〜718 行目）。GPUI は平らな `TextRun` の並びを直に渡す（`gpui/src/elements/text.rs` 391〜397 行目）
- **2 つの並び:** レイアウトの範囲（書体・大きさ・言語・字間・機能）と描画の範囲（色・背景・装飾・影・リンク）を分ける。シェーピングの単位と `ShapedTextCache` の無効化は、文字とレイアウトの範囲だけで決まる。色や装飾やリンクのホバーだけが変わっても、レイアウトもシェーピングもし直さない
  - Avalonia も、描画だけの違いではシェーピングの単位を分けない（`CanShapeTogether`、`Avalonia.Base/Media/TextFormatting/TextFormatterImpl.cs` 526〜529 行目）
  - GPUI は、色が変わるとシェーピングの単位を分け、キャッシュの鍵も変わる（`gpui/src/text_system.rs` 897〜923 行目、`gpui/src/text_system/line_layout.rs` 937〜952 行目）
  - Flutter は、色だけの変更（`RenderComparison.paint`）でも、文章を作り直して同じ幅でレイアウトし直す（`painting/text_painter.dart` 1342〜1348 行目）
  - XylemUI は V1a で、色を `TextStyle` から外し、色だけの変更でレイアウトを飛ばす形にした（`docs/design-decisions.md`）。範囲に広げても同じ考えである
- **シェーピング（§4.1）:** HarfBuzz の単位は、グラフェム・BiDi・スクリプト・フォントの代替の交わりに、レイアウトの範囲の境界を加えたものになる。単位ごとに、大きさ・言語・機能を HarfBuzz に渡す。字間は、シェーピングの後に、各クラスタの送りに足す。行の上下の大きさは、その行に載る範囲の大きさの最大に、葉の `LineHeight` の倍率を掛ける。今の `ShapingResult` の大きさと言語は文章で 1 つで、T12 で範囲ごとにする（`src/XylemUI.Text/LineBreak/ShapingResult.cs` の `Size` と `_language`、`FontFallback.Split` の言語）
- **描き方（§5.0）:** Flutter と同じ順で、背景、影（T14）、文字、装飾の順に描く（SkParagraph の `src/TextLine.cpp` 201〜233 行目）
  - 文字の色: 描画の範囲の境界で、グリフの並びを分ける。分けた並びが、それぞれの色を持つ（今の `DisplayList.DrawLine` は葉に 1 つの色を取る）
  - 背景: 範囲が載る行ごとに、その範囲のグリフの左端から右端、行の上から下までを塗る
  - 装飾の位置と太さ: フォントの値を、HarfBuzz の `hb_ot_metrics_get_position`（`UNDERLINE_OFFSET`・`UNDERLINE_SIZE`・`STRIKEOUT_OFFSET`・`STRIKEOUT_SIZE`・`X_HEIGHT`、HarfBuzz 14.5.1 の `hb-ot-metrics.h` 89〜109 行目）で読む。無いときは Flutter と同じく、太さは大きさの 1/14、下線の位置は太さ 1 つ分の下、取り消し線は x の高さの半分の上にする（SkParagraph の `src/Decorations.cpp` 139〜185 行目）。上線はアセンダの位置に引く。`TextDecoration.Thickness` は太さに掛ける。線は、その中心を位置に置く。OpenType は下線と取り消し線の位置を線の上端とするが、SkParagraph（`Decorations.cpp` 18 行目）も Avalonia（`TextDecoration.cs` 193・196・258〜261 行目）も、線の中心を置く。GPUI はフォントの位置を読まず、行の ascent と descent から決める（`gpui/src/text_system/line.rs` 550 行目）。T12 の実装で、2 つに合わせた
  - 線の形: 実線は、端の平らな線（`DrawLine`）で、太さのとおりに塗る。SkParagraph も、実線を太さのとおりの矩形として塗る（`Decorations.cpp` 11〜19 行目の `draw_line_as_rect`。線の中心を位置に置く）。`FillRect` は辺を画素に揃えるので（§6.1.1）、14 px の文字の 0.7 px の下線が 0 か 1 px になる（T12 の実装で分かった）。二重線は、Flutter と同じく、2 本目を 3 論理画素下に引く（`Decorations.cpp` 21・58〜69 行目）。点線と破線は今の `Stroke` の `Dash` で引き、間隔は Flutter と同じく、大きさを 14 で割った s に対して、点線が 1·s と 1.5·s、破線が 4·s と 2·s、端は平らにする（189〜204 行目）。波線は、パスとして描く（形は §5.0「パス — 波線」、Flutter は 2 次ベジェで描く、`Decorations.cpp` 215〜242 行目）
  - 字形との重なり: 下線と上線は、字形の輪郭と重なる所を空ける（取り消し線は空けない）。Avalonia と同じ形で、線の帯と輪郭の交わりを求め、交わりの両側を太さ 1 つ分ずつ広げ、残る線が em の 1/12 より短ければ捨てる（Avalonia の `Avalonia.Base/Media/TextDecoration.cs` 213〜252 行目。コメントは Chrome の計算と書く）。輪郭は HarfBuzz の `hb_font_draw_glyph` で読み、交わりは、字形・大きさ・帯の組ごとに覚えて、同じ組では求め直さない。覚え方は Skia と同じ形にする（Issue #423）。（フォント、字形）の輪郭を決まった大きさで 1 度読み、帯（上下を大きさで割った値）ごとの交わりの区間を、その輪郭に覚える。全体に上限を持ち、超えたら最も長く使っていない字形から捨てる。上限は 1,024 字形にした（T12）。1,920 × 1,080 の窓の 14 px の文字は約 7,400 文字（54 行 × 137 文字）で、この設計書の日本語を 7,400 文字ずつ（半分ずつ重ねて 99 か所）区切ると、異なる文字は 336〜561、中央値 470 だった。すべてに下線を引いた画面のほぼ 2 つ分である。輪郭は線分（16 バイト）の並びで、テストのフォントの「日」「本」「語」は 16〜90 の線分（約 0.3〜1.5 KB）だった。上限まで覚えても、この大きさの字形なら 1.5 MB 程度である。Skia の strike のキャッシュの既定の上限（`SK_DEFAULT_FONT_CACHE_LIMIT`、2 MB、`src/core/SkStrikeCache.h` 36 行目）と同じ桁である。Skia も、決まった大きさの輪郭の上で、帯の組ごとの区間を字形のキャッシュ（strike）に覚え、strike ごと LRU で捨てる（`src/core/SkTextBlob.cpp` 890〜926 行目、`src/core/SkGlyph.cpp` 567〜610 行目、`src/core/SkStrikeCache.cpp` 206・240〜242 行目、`.repos/skia` の fae1d2bd）。グリフのアトラスと同じ寿命にはしない。アトラスの鍵はサブピクセルの段・塗りの種類・色を含むので（`GlyphKey`）、同じ字形の交わりを何度も持つことになる。Flutter は空けない。SkParagraph の既定の `kThrough` のままで、Flutter の engine は空ける形（`kGaps`）に切り替えない（SkParagraph の `include/TextStyle.h` 304〜305 行目）
- **リンク（§7、§4.3）:** リンクを持つ葉は、葉の箱をヒット領域に書く（§7「ポインタの入力」）。その葉の上の Move と Down で、`WindowInput` は、位置から行を選び、`HitTestText` で文字の位置にし、その位置の描画の範囲のリンクを引く。Flutter も、押した位置に最も近いグリフのクラスタから範囲を引き（`rendering/paragraph.dart` 851〜870 行目）、GPUI も、位置から文字の番号を求めて範囲と比べる（`gpui/src/elements/text.rs` 1175〜1222 行目）
  - ホバー: ポインタごとに、ホバー中のリンク（葉と番号）を持つ。変わったら、前のリンクの `onLeave` と、次のリンクの `onEnter` を呼ぶ。ホバー中のリンクの範囲には、`hovered` の描画のスタイルを重ね、葉に描画の印を付ける（レイアウトはし直さない）。リンクの上のカーソルは手の形（`CursorKind.Hand`）で、葉や祖先のカーソルより先に選ぶ。Flutter も、`recognizer` を持つ範囲のカーソルの既定を手の形にする（`painting/text_span.dart` 193〜211 行目）
  - Click: 左ボタンの Down と Up が同じリンクの上なら、Up の後に `onClick` を呼ぶ（GPUI の `InteractiveText.on_click` と同じ、`text.rs` 1056〜1071 行目）。タッチは、タップ（閾値 18 を超えない、§7「タッチとペン」）がリンクの上なら Click にする。ハンドラの `PointerEvent` の `Target` と `CurrentTarget` は葉である。リンクの `onClick` が呼ばれたら、葉と祖先の Click のハンドラには配らない
  - フォーカス: リンクの範囲は Tab の順に入れず、キーボードのフォーカスを持たない（Issue #423）。Flutter の `recognizer` もポインタの入力だけを受け（`painting/text_span.dart` 114〜122 行目）、GPUI の `InteractiveText` もマウスだけである（`crates/gpui/src/elements/text.rs` 1014〜1040 行目）。キーボードで押すリンクは、T13 のインラインオブジェクトに、フォーカスできるボタンを置いて作る。Avalonia も、文の中のリンクを持たず、`InlineUIContainer` に `HyperlinkButton`（`Button` を継ぎ、`Focusable` が true、`Avalonia.Controls/Button.cs` 109 行目）を置く形である。スクリーンリーダーからは、P02g の a11y の木のリンクの節の Click の操作（UIA の Invoke）で押せる
  - **文書の表示だけの例外（オーナーが決定（[PR #2210 のコメント 8115298014](https://github.com/YUKIKEDA/XylemUI/pull/2210#issuecomment-8115298014)））:** 文書の表示（§13.1「文書の表示」の「リンク」）は、葉の書き手で `LinksTakeFocus` を呼び、その葉のリンクの範囲を Tab の順に入れる。Enter は Click と同じく押す。折り返したリンクも 1 つの範囲のままなので、インラインオブジェクトのボタンと違い、途中で改行できる。ふつうの Text の葉のリンクは、上のとおり Tab の順に入らない。WinUI は、文の中の `Hyperlink` 自身がキーボードのフォーカスの対象になる（`Focusable.cpp`。担当の調べ）
    ```csharp
    public static void LinksTakeFocus(this ref NodeTextWriter writer);   // この葉のリンクの範囲を Tab の順に入れる
    public static bool ClickFocusedLink(this Element text);               // 葉の中の、Tab で今いるリンクを Click と同じく押す。いなければ false
    ```
    - 2 つの名前は決定（[PR #2210 のコメント 8115489705](https://github.com/YUKIKEDA/XylemUI/pull/2210#issuecomment-8115489705)）。Enter は葉が自分では受けず、部品の動作（文書の表示の `document::OpenLink`）が `ClickFocusedLink` を呼ぶ。アプリがキーを替えられるためである
    - 呼ばない葉の費用は 0 B で、Tab の順を作る所の仕事も増えない。印は、リンクを持つ葉だけが持つ範囲の表（`TextRanges`）の 1 ビットに置き、Tab の順はその印のある葉だけを見る
  - a11y: 行 P02g の a11y の木で、テキストのノードは、リンクの範囲を自分の節の子の節として出す。役は Hyperlink、名前は範囲の文字、Click の操作で `onClick` を呼ぶ。UiNode ごとに 1 つの節の形（§4.4.1）のまま、範囲ごとの子の節を足せる（UIA は AccessKit が出す、§4.4.1「P02g で入れる形」）。範囲の矩形は、範囲の背景を描く時と同じ行ごとの切れ目を足し上げた 1 つの矩形にする（行をまたぐ範囲は、またいだ行を囲む）。Click は入力と同じ形（`CallLink`）で `onClick` を呼ぶ。名前をたたむ役（ボタンなど）の中の文字のリンクは節にしない（その役の Click と重なる）（P02g の実装の 3 つ目の PR の Grill でオーナーが決定、Issue #637）。Flutter も、`TapGestureRecognizer` を持つ範囲ごとに、`isLink` の意味のノードを作る（`rendering/paragraph.dart` 1362〜1450 行目）
  - **URI を開くリンク（行 PL2、Issue #1064 の Grill の問い 11 でオーナーが決定（[Grill の記録](https://github.com/YUKIKEDA/XylemUI/issues/1064#issuecomment-7437794232)））:** `uri` を受ける多重定義は、Click で `onClick` を呼んでから、`Launcher.Current`（§6.0「URI を開く口」。行 PL2 の名前は `UriLauncher.Current`）の `LaunchUriAsync(uri)` を呼ぶ。鍵は、書き手が URI を持つリンクを書く時に、`Text` を作った Scope から引く（書き手は、その Scope の Effect の中で走る）。結果は待たず、`false` でも何もしない（§13.1 の HyperlinkButton と同じ）。開くのは Click の道のすべてで、ポインタの Click とタップのほか、a11y のリンクの節の Click の操作（上の「a11y」）も、同じく `onClick` を呼んでから開く。`onClick` が投げた時は開かない（提案。Avalonia の `HyperlinkButton.OnClick` も、Click を上げた後に開くので、Click のハンドラが投げれば開かない）。a11y の木のリンクの子の節には、AccessKit の `accesskit_node_set_url` で URI を渡す。URI だけが変わる書き換えは、レイアウトの範囲を変えず見た目の範囲だけを変えるので、描き直しに加えて、文の a11y の節を作り直す印を付ける（`UiTree.MarkAccessibilitySelf`。付けないと、リンクの節は前の URL のままだった。実装の PR で見つけた）。`Uri.Equals` はフラグメントを比べないので、`Signal<Uri>` はフラグメントだけが違う値への `Set` で変わらない。リンクは URI を `OriginalString` で比べる（`TextLink.Same`）が、シグナルの比べ方はアプリが決める（`Signal.Create(uri, ReferenceEqualityComparer.Instance)` のように渡す）。accesskit_windows 0.35.2 は、役が Link で URL を持つ節に UIA の Value のパターンを付け、値として URL を返す（`adapters/windows/src/node.rs` 592〜607 行目）。WinUI の文の中の `Hyperlink` も `NavigateUri` を持ち、押すと既定のアプリで開く（Microsoft Learn の `Hyperlink.NavigateUri`、「When a user clicks it, it opens the URI you specify in the NavigateUri property in the default browser」）。Flutter は url_launcher の `Link`（url_launcher 6.3.3 の `lib/src/link.dart` 45・61 行目）で、どの部品も包める
- **文字の単位の当たり判定（§4.3）:** `HitTestText` と `CaretGeometry` を、T12 で葉の `LineBreakCache` の確定した結果の上に入れる。リンクの当たり判定と、P02b の選択とキャレットが同じ物を使う
- **インラインオブジェクト（T13）:** 部品は、テキストのノードの子にする。書き手の `Inline` は、子を指す空き（U+FFFC の 1 文字）を書く。layout は、子を幅だけの制約（行の幅）で測り、その大きさの空きを、改行で分けられない 1 つの塊としてシェーピングの結果に入れる。揃え方は Flutter と同じ 6 つで、`Baseline` のときだけ子の最初のベースラインを使う（`rendering/paragraph.dart` 146〜204 行目、`engine/src/flutter/lib/ui/text.dart` 2816〜2853 行目）。子は、空きの矩形に置く。当たり判定・フォーカス・a11y は、ふつうの子のノードとして動く。Avalonia の `InlineUIContainer` も、子を `TextBlock` の見た目の子として、空きの位置に置く（`Avalonia.Controls/TextBlock.cs` 878〜911 行目）。GPUI はインラインオブジェクトを持たず、zed の Markdown は画像を文章の外に重ねる（`crates/markdown/src/markdown.rs` 4829〜4831 行目）。今のテキストの葉は子を持たないので、テキストのノードが子を持てるようにすることも T13 で入れる
- **インラインオブジェクトの決まり（T13 の Grill、Issue #431）:**
  - 子の持ち方: 子は書き手の外（部品の本体）で作り、その部品のスコープが持つ。書き手は子を指すだけで、書き直しのたびに子を作り直さない。書いたときにテキストのノードの子にし、書かなくなったらテキストのノードから外す（消さない。消すのは子を持つスコープ）。同じ要素を 1 回の書き込みで 2 回書くこと、ほかの親を持つ要素を書くことは、`InvalidOperationException` を投げる。Avalonia も、`InlineUIContainer.Child` を持ち続け、子が替わったときだけ付け替える（`src/Avalonia.Controls/Documents/InlineUIContainer.cs` 84〜104 行目）。Flutter は書き手の中で子を作り、位置で突き合わせる（`widgets/widget_span.dart` 96〜143 行目、`widgets/framework.dart` 4161〜4214 行目）が、XylemUI には突き合わせの仕組みが無い
  - 最小と最大の内容の幅: 子の min-content と max-content を、それぞれ改行で分けない 1 つの塊の幅として入れる。Flutter も、子の最小と最大の固有幅を、空きの幅にして測る（`rendering/paragraph.dart` 787〜815 行目、SkParagraph の `src/TextWrapper.cpp` 154〜163 行目）。Avalonia は固有幅を持たない
  - 測り直しとキャッシュ: 子の layout の変化は、ふつうの子と同じく、親のテキストのノードに印を伝える。葉は layout のたびに子を測り（子は自分のキャッシュで返る）、空きの大きさの並びが前と同じなら、整形の結果も行の分け方のキャッシュも使い回す。違えば、整形の結果の空きの幅だけを付け替え（HarfBuzz を通し直さない）、前の大きさで分けた行のキャッシュを捨てる。幅によって大きさの変わる子（折り返す文字など）は、min-content・max-content・決まった幅で測るたびに大きさが変わるので、そのたびに行のキャッシュを捨てる。大きさの決まった子（アイコン、ボタン）は、どの幅でも同じ大きさなので、キャッシュが残る。Flutter も、layout のたびに子を全部測り、大きさの並びが同じなら整形し直さない（`painting/text_painter.dart` 1064〜1080 行目）。Avalonia は、子の大きさが変わると整形の結果を残して行を組み直す（`src/Avalonia.Controls/TextBlock.cs` 764〜769 行目、844〜849 行目）
  - 見た目: 周りの範囲の背景は空きの矩形にも描き、装飾（下線・上線・取り消し線）は空きの上で切る。CSS の inline-block と同じである。Flutter は両方を描き（SkParagraph の `src/TextLine.cpp` 227〜274 行目）、Avalonia はどちらも描かない（`src/Avalonia.Controls/Documents/InlineRun.cs` の `EmbeddedControlRun.Draw` は何もしない）
  - 改行: 前後の文字によらず、空きの前と後で改行できる。行より広い空きは、その行に 1 つだけ置いてはみ出させる。SkParagraph も前後で改行でき（`src/ParagraphImpl.cpp` 546〜547 行目）、行より広い空きを 1 つで置く（`src/TextWrapper.cpp` 74〜91 行目）
  - ベースライン: `Baseline` の揃えは子の最初のベースラインを使う。子がベースラインを持たなければ、子の下端をベースラインに置く（`AboveBaseline` と同じ）。Flutter と同じである（`engine/src/flutter/lib/ui/text.dart` 3500〜3505 行目）。行の高さは、空きの上下の端を含むように広がる（SkParagraph の `src/Run.cpp` 236〜290 行目）
  - 描く順と当たり判定: 子は文字の後に描き、ふつうの子として、文字より先に当たり判定をする。Flutter も文字の後に子を描く（`rendering/paragraph.dart` 1030〜1075 行目）
  - キャレットと選択: 空きは 1 つのクラスタで、キャレットと `HitTestText` は 1 文字として数える。範囲をまたぐ選択（行 P02b2、§4.10）は空きを選ばず、子が選べるなら子が選ぶ（Flutter の `rendering/paragraph.dart` 447〜474 行目）
  - リンク: リンクのスコープの中に置いた子は、リンクのホバーと Click を受けない。子の当たり判定が先に当たる。Flutter でも、認識器（`recognizer`）は `TextSpan` の欄で、その文字に当たった入力だけを受け（`painting/text_span.dart` 114〜122 行目）、`WidgetSpan` が継ぐ `PlaceholderSpan` は認識器を持たない（`painting/placeholder_span.dart` 39 行目、`widgets/widget_span.dart` 71 行目）
  - 実装（T13、Issue #437）: 空きは長さ 1 のフォントの run で、HarfBuzz を通さず、グリフ番号 `LaidGlyph.Placeholder`（`uint.MaxValue`。OpenType のグリフ番号は 16 ビットに収まる）の 1 つのグリフになる。空きの幅はそのグリフの送りに持ち、`ShapingResult` に欄を足さない。範囲を持たない葉の大きさは、T12 のままである。空きの run のフォントは、その範囲で空白が取るフォントで、行の高さに周りの文字と同じ値を入れる。SkParagraph の空きの run も、そのスタイルのフォントを持つ（`src/OneLineShaper.cpp` 563〜642 行目）。改行の機会は、UAX #14 の LB20（U+FFFC は CB で、前と後で改行できる）がそのまま与える。子を持つテキストのノードは、子を持たない葉と同じく葉として測り、確定のときに子を空きに置く。測った空きの箱（`InlineBox`：余白を含む大きさとベースライン）は `TextRanges` に持つ。min-content と max-content の幅で葉を測るときは、子も同じ幅で測るので、空きのグリフの送りがそのまま子の内容の幅になる。空きごとに内容の幅を差し替える計算は、届く場面が無かった（ミュータントで確かめた）ので持たない。行の端を整形し直す範囲には空きが入らない。空きの後の文字は自分の run の先頭で、HarfBuzz はそこに「切ると危ない」の印を付けないので、Pass2 は空きかその後に安全な位置を見つける。テキストのノードが消えるときは、その前に子を外す。スコープの片付けは新しい順なので、ノードを消す片付けより先に走る。描画では、範囲を持つ葉の道だけが空きのグリフを飛ばす。範囲を持たない葉が通る表示リストの `DrawLine` は変わらない
- **費用:** 範囲を持たない葉は、`Ranges` の 8 バイトだけ大きくなり、ほかは今のままである。範囲を持つ葉の `TextRanges` の大きさは $H + s_L L + s_P P + s_K K + s_I I$ バイト（$L$・$P$・$K$・$I$ はレイアウトの範囲・描画の範囲・リンク・インラインオブジェクトの配列の長さで、2 から始まり、足りないときに 2 倍にする）。T13 で `Unsafe.SizeOf` を読むと、$H = 176$（オブジェクト 104 と配列の頭 24 が 3 つ。T12 では 64 と 3 つで 136。行 T14 で、影の並びの配列とその数を足す前は 160）、$s_L = 80$（`LayoutRun`）、$s_P = 60$（`PaintRun`。行 T14 で影 1 つの値を番号に替えて 44）、$s_K = 160$（`TextLink`。行 T14 で `SpanStyle` の影が値から参照に変わり、152。ホバー中のスタイルの `SpanStyle` だけで 120。行 PL2 で、開く URI と、書いた時に引いた URI を開く口の 2 つの参照が足され、144 から 160 になった。口をリンクごとでなく `TextRanges` に 1 つ持つ形は、URI を持たない範囲の葉もすべて 8 バイト大きくするので採らない）、$s_I = 36$（`InlineObject` の 24 と `InlineBox` の 12）だった。`InlineObject` は 16 バイトのノードのハンドルを先に置き、位置と揃え方をその後の 8 バイトに収める。位置を先に置くと 32 バイトだった。リンクの無い葉はリンクの配列が空で、その頭の 24 バイトも無い。インラインオブジェクトの無い葉も、その 2 つの配列が空で、頭の 48 バイトが無い。テストは、この式と割り当てたバイト数を比べる（`Ranges_Memory_IsTheFormula`）。割り当て 0 は、範囲を持つ葉の作り直し（内容が同じとき）、色だけの変更、リンクのホバーの変化と Click の配送、インラインオブジェクトを持つ葉の作り直しと、子の大きさが変わらない layout である
- **確かめ方:**
  - Text: 範囲ごとの大きさと言語でシェーピングすること、字間、行の高さ、描画の範囲だけの違いでシェーピングの単位が分かれないこと
  - Core: 書き手の入れ子と受け継ぎ、閉じないスコープで投げること、描画の範囲だけの変更でレイアウトしないこと、リンクのホバー・カーソル・Click（マウスとタッチ）、リンクの Click が葉の Click に配られないこと、`HitTestText`
  - 画素（WARP）: 範囲の色、背景、下線・上線・取り消し線と 4 つの線の形、字形との重なりの空き、CPU で組んだ参照の画像と比べる（§12.1）

#### 文字の影（行 T14、Issue #1799）

文字と装飾の線の後ろに、ぼかした影を描く。オーナーが 2026-12-23 に問い 1〜12 を、12-24 と 12-25 に問い 13〜15 を決めた。退けた案は `docs/design-decisions.md` の「文字の影」に書いた。比べた上流は、Chromium `c2942dd7`、Flutter `737ba8f8`、Skia `fae1d2bd`、WinUI `3f2cbed9`、Avalonia `2d79ba5`、zed `8dd255c`、CSS Text Decoration 3 である。Avalonia の効果（`DropShadowEffect`）は部品の絵の全体に影を 1 つ付け、GPUI の `TextStyle` は影を持たない。

```csharp
public readonly record struct TextShadow(Color Color, Vector2 Offset, float BlurRadius);

// 影の並び（公開）。作った後は変わらない。先に書いた影が上に重なる。利用者が 1 度作って使い回す
[CollectionBuilder(typeof(TextShadows), nameof(Create))]
public sealed class TextShadows
{
    public static TextShadows None { get; }          // 空の並び。受け継いだ影を消す
    public static TextShadows Create(ReadOnlySpan<TextShadow> shadows);
}

// 文字の書式（公開）。Shadows を足す
public readonly record struct TextStyle(FontRequest Font, float Size, TextLanguage Language, float LineHeight, Color? Color = null, TextShadows? Shadows = null);

// SpanStyle.Shadow は Shadows に変わる（互換の無い変更）
TextShadows? Shadows = null

// 文字の部品と容器。文字の色（Foreground）と同じ所に足す
public static Element TextShadows(this Element element, TextShadows? shadows);
public static Element TextShadows(this Element element, IReadOnlySignal<TextShadows?> shadows);
public static NodeProperty<TextShadows?> TextShadows { get; }   // NodeProperties
// PaintStyle（ホバーなどの状態）にも TextShadows? TextShadows = null を足す

// 書き方の例
private static readonly TextShadows Glow = [new(Colors.Blue, Vector2.Zero, 8), new(Colors.Black, new(0, 1), 2)];
```

- **型（決定（[問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999555265)、[問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999895208)））:** 1 つの文字に影をいくつでも付けられる。並びは `FontFeatures` と同じく専用の型で持ち、`[a, b]` と書く。この書き方は、`TextShadows?` の引数へ直に書く形も含めて、試しの型でビルドして確かめた（.NET 10）。同じ中身の並びは等しい
- **書ける所（決定（[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999563026)））:** 範囲（`SpanStyle`）、文字の部品、容器に書け、`Foreground` と同じ順で受け継ぐ。リンクのホバー中のスタイルと、状態の `PaintStyle` にも書ける。CSS の `text-shadow`（`css_properties.json5` 6612〜6615 行目）も Flutter の `TextStyle.shadows` も受け継ぐ
  - null は「書いていない」で、外側の影を受け継ぐ。空の並び（`None`、`[]`）は「影を付けない」で、受け継いだ影を消す（決定（[問い 11](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8000694225)））
  - 内側で書いた並びは、外側の並びを置き換え、足し合わせない。CSS と同じである（決定（[問い 11](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8000694225)））
  - 描く関数で描く文字の影は、文字の書式 `TextStyle` の `Shadows` に書く（決定（[問い 15](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8066410393)））。`TextLayout` に渡す書式で、`DrawText` の形は変えない。`DrawText` は、色を渡す形でも書式の影を描く。null なら描くノードの影を使い、`None` なら付けない。Flutter の `TextStyle.shadows` と Skia の段落の `TextStyle::addShadow`（`TextStyle.h` 233 行目）も書式に書き、描く関数は影の引数を持たない。影は字形の位置を動かさないので、レイアウトの鍵の `TextStyleKey` には、色と同じく影を入れない
- **重なりの順（決定（[問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999896479)））:** 先に書いた影を上に描く。CSS と同じ順で、Flutter の逆である（Chromium の `text_painter.cc` 83〜103 行目、SkParagraph の `TextLine.cpp` 447〜475 行目）。葉の中では、背景、影、文字、装飾の線の順に描く。葉のすべての影を先に描くので、影が隣の文字の上に載ることは無い
- **ぼかし方（決定（[問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999551361)））:** 字形を 1 つずつぼかす。ぼかした字形の絵をアトラスに置き、影の色を掛けて、文字と同じ形の命令で描く。層は要らない。Skia も字形ごとにぼかす（`SkScalerContext.cpp` 748〜756 行目）
  - 隣り合う字の影が重なる所は、並びの全体をぼかした時より少し薄くなる。濃さ 50 % どうしが重なると、100 % でなく 75 % になる
  - `BlurRadius` は `BoxShadow` と同じく、ガウス分布の標準偏差 σ の 2 倍である（CSS の定め。作り手の選択）。負の値と NaN は例外にする（作り手の選択。Flutter も 0 以上を求める）。0 はぼかさず、文字の絵をそのまま影の色で描く
  - 影の絵は、ClearType の窓でも白黒の濃淡（`Gray`）で作る。色のグリフ（絵文字）の影は、形を影の色 1 つで塗る（決定（[問い 12](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8000695653)））
  - 影の絵には、文字の色に合わせたガンマとコントラストの補正を掛けない。Skia も、ぼかした文字の絵を補正しない（`SkScalerContext.cpp` 69〜74 行目）。ぼかし 0 の影も補正しない。0 の時だけ補正すると、ぼかしを動かす時に濃さが 0 の所で跳ぶからである（決定（[問い 13](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8016084403)））。補正すると、黒地の白い影は、ぼかすほど濃さの合計が増える。20 px の 1 行を CPU で計算すると、補正しない時の 1.16 倍（ぼかし 0）、1.32 倍（1）、1.56 倍（2）である（ガンマ 1.8、コントラスト 1.0）
- **大きさの上限は無い（決定（[問い 10](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999900773)））:** 大きいぼかしは、縮めた絵で持ち、描く時に伸ばす。縮める割合 $1/k$ は、縮めた後の σ が 2 画素以上に残る最も小さい絵から決める。それでも 254 画素に収まらない時は、収まるまで $k$ を 2 倍にする。$g$ は字形の辺、$\sigma$ は物理画素の標準偏差である

$$
k = 2^{\max(0,\ \lfloor \log_2(\sigma / 2) \rfloor)}, \qquad \text{絵の辺} \approx \frac{g + 6\sigma}{k}
$$

  - $k > 1$ では $\sigma / k < 4$ なので、絵の辺は $g/k + 24$ 画素より小さい。ぼかしを大きくしても、絵は大きくならない。14 画素の字形は、ぼかし 4 で一辺 26 画素、ぼかし 80 で一辺約 16 画素になる（計算）
  - 描く面積は減らない。ぼかし 80 では、1 字ごとに一辺 254 画素を塗る。GPU の時間は字の数と面積に比例するので、長い文に大きいぼかしを付けると重い。XML ドキュメントにこれを書く
  - アトラスのプロットに入らない大きい字形（一辺が 254 画素を超える物）は、行 T3 が入るまで描かず、その影も描かない。T3 は大きい文字を輪郭の図形として塗る。大きい文字の影の描き方は、T3 の Issue #1812 で決める
- **装飾の線（決定（[問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999558309)））:** 下線・上線・取り消し線にも影を付ける（Chromium の `text_decoration_painter.cc` 161・237 行目）。線の影は、箱の影と同じシェーダの式（§5.0「形・塗り・影の API」）で描く。破線と点線は、線の 1 つ 1 つの影を描く。波線の影は、波の形のまま描き、ぼかす時も波の形をぼかす（**提案、オーナーの確認待ち**）。Chromium も、線を層に描いてから、その層ごと影にする（コミット 110755284ab8 の `text_shadow_painter.h` 47〜58 行目、`text_shadow_painter.cc` 31〜33・73 行目、`text_decoration_painter.cc` 161・237 行目）。ぼかしが 0 の時は、行 R5 の 1 つ目の PR（#1892）から波の形で描く。ぼかす時は、パスの影の PR（#2018）で波の形になる。それまでの間だけ、波が届く高さ（太さの 2 倍）の一様な帯の影を、波が覆う割合（0.58）の濃さで描く。字形と重なる所を空けた線は、影も同じ所を空ける。範囲の背景と、変換中の下線には付けない（作り手の選択。CSS も背景には付けず、変換中の下線は IME の印だからである）
- **ハイコントラスト（決定（[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999886830)））:** 窓がハイコントラストの間（`SystemAppearance.HighContrast`）は、どの影も描かない。アプリは何も書かなくてよく、書いた値も変わらない。Chromium の強制の配色（`style_adjuster.cc` 1144〜1151 行目）と CSS Color Adjust 1 §3.1 も影を消す
- **選択した文字（決定（[問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999889309)））:** 選択した文字の影は描かない。描く順は、選択していない文字の影、選択の背景、文字である。隣の文字の影が選択の範囲に入った分は、選択の背景の下になる
- **遷移（決定（[問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-7999891209)））:** 文字の部品と容器の影は、`.Transition(NodeProperties.TextShadows, …)` で、色・位置・ぼかしを動かす。書いた順に組にして混ぜる。数が違う時は、足りない側を見えない影で埋める。見えない影は、相手と同じ位置とぼかしで、色のアルファだけが 0 の影とする。増える影は、その場所で濃くなる（決定（[問い 14](https://github.com/YUKIKEDA/XylemUI/issues/1799#issuecomment-8066329677)）。背景の遷移と同じ形で、ぼかしの絵が増えない）。範囲の影は、範囲の色と同じく遷移しない
  - ぼかしを動かす間は、段ごとに新しい絵が要る。σ を段に丸めてキーに入れ、絵の数を抑える（段の幅は下の「影の絵の作り方」）
- **行 R5 との関係:** 文字の影は字形の絵のぼかしで済み、層をぼかす仕組みを使わない。行 R5 のパスの形の影とは共有しない。R5 のぼかし方は R5 の Grill で決める
- **持ち方と費用（作り手の選択）:** `PaintStyle` は、並びへの参照を 1 つ持つ。`PaintRun` は、`TextRanges` に置いた並びの番号を持ち、参照を 1 つも持たない。こうすると、範囲を配列に書く時に、GC の書き込みの記録（write barrier）が要らない。箱は、描く大きさ（§5.0、行 R14）の参照と一緒に、まれな見た目の物 `NodeRareLook` に置く。文字の葉は、選択の物 `LeafSelection` に置く。どちらも、影などを付けた時にだけ作るので、影を使わないアプリの箱と葉は大きくならない（箱の見た目は 208 バイト、葉は 144 バイトのまま）。描く段は、`Foreground` と同じく、解いた影を木を下りながら渡す。縮めた絵は、伸ばして描くグリフの命令で描く。大きさ、位置、読み方は、行 R13 の設計（§5.0.3「拡大が動く文字」の「伸ばして描くグリフの命令」、PR #1824）が決める。行 T3 の絵文字も同じ命令を使う。縮めない影も、同じ命令で等倍に描く（下の「影の絵の作り方」）。影を書いていない文字の命令と描く時間は、今と変わらない。影だけの変更は描画の印だけを付け、レイアウトもシェーピングもし直さない。割り当ては 0 である
- **描く段の作り（行 T14 の 2 本目の PR。作り手の選択）:**
  - **影の渡し方:** 解いた影は `DrawNode` の引数にせず、描く段の欄（`_textShadows`）に置く。影を書いたノードだけが、部分木を描く間、外側の影を控えに積む。引数を 1 つ足すと、影の無いノードを描く時間も延びるからである（Issue #551 の PR で、1 ノードに約 10 ns 延びた）
  - **葉の中の順:** 影を持つ葉は、範囲の背景、行ごとの影（字形、装飾の線）、選択の背景、文字、装飾の線の順に描く。影を持たない葉の命令と順は変わらない
  - **命令の分け方:** 隣り合う範囲の影が同じなら、1 つの命令にまとめる。色が透明な影は描かない
  - **線の影:** ぼかし 0 の影は、線を影の色でずらして描く。ぼかす影は、丸めない四角の影の命令（`DrawRectShadow`）で描く。箱の影のシェーダは箱の内側を切り抜くので、箱を負の大きさで渡し、同じだけ広げて元の四角に戻す。切り抜きの濃さはどこでも 0 になり、シェーダと描画器は変えずに済む。破線と点線の周期が 1/4 画素より細かい時は、1 本の線の影を、線が占める割合だけ薄くして描く
  - **選択と線:** 選択した所の線の影は、選択の左右で切って描かない
  - **ポップアップ:** ポップアップの根は、開いた部品の影を受け継がない。`Foreground` も、開いた部品からは受け継がない（§5.0「文字の色」）
  - **ハイコントラスト:** 窓が `WindowFrames.HighContrast` に知らせ、変わった時は窓とポップアップの表示リストを作り直す
  - **開発者の道具:** `tree` の答えの `look` と `textStyle` に、書いてある影を `textShadows` として書く（§12.6）
- **遷移の作り（行 T14 の 3 本目の PR。作り手の選択）:**
  - **受け継ぐ値:** null（影を書いていない）は、動きのどちらの端でも、外側の影として混ぜる。外側にも無ければ、影が無い並びとして混ぜる。外側の影だけが変わった時は、内側の遷移は始まらない
  - **混ぜた並び:** 動く間に描く並びは、遷移が 2 つ持って書き直す。途中で向きが変わると、画面に出ている並びから始め、もう 1 つに書くので、動く間の割り当ては 0 になる。影の遷移を書かないノードの遷移は、参照 1 つ分だけ大きくなる
  - **文字の部品の影:** 動く影は、その文字だけを描く時に使う。文の中に置いた部品（インラインオブジェクト）には渡さない
- **影の絵の作り方（作り手の選択。下の試作の数字で決めた）:**
  - **σ が 4 画素より小さい影（$k = 1$）:** 縮めない絵を、文字と同じ ¼ 画素の 4 段で持ち、伸ばして描くグリフの命令で等倍に描く。今の文字の命令は、濃さを文字の色に合わせて補正するので使わない（問い 13）。使うには、文字の全画素のシェーダに分岐を 1 つ足すことになる。影の位置も文字と同じ段に合わせる。1 枚の絵をずらして描く形は、小さいぼかしで形が崩れるので取らない（下の「絵の差」）
  - **σ が 4 画素以上の影（$k \ge 2$）:** 1 字に縮めた絵を 1 枚だけ持ち、伸ばして描くグリフの命令で、端数の位置にそのまま置く
  - **σ の段:** σ を、2 倍ごとに等比の 8 段に丸めて絵のキーに入れる。σ が 1 画素より小さい所は、段が限り無く細かくなるので、1/16 画素ごとに丸める
  - **伸ばす時のぼけ:** 縮めた絵を線形に読んで伸ばすと、絵はさらに少しぼける。その分散 $k^2/6$ を、絵を作る時の σ² から引く
  - **ぼかす計算:** 縦と横に分けたガウスのぼかしを、`Vector<float>` で何画素かずつ計算する。新しい絵は、文字の新しい字形と同じワーカーで分けて作る（§5.0.3「初めて出るグリフ」）
  - **置き場所と鍵:** 影の絵は `Gray` のページに、文字の字形と同じプロットに置き、同じ規則で追い出す。鍵は `GlyphKey` に段を足さず、別の型（`ShadowKey`）にする。文字の字形を引くハッシュと比較を、影の無い今と同じに保つためである。ぼかし 0 の影も影の絵として持つ。灰色の文字と同じ絵が 2 枚になることがあるが、引く道が 1 つで済み、色のグリフの形（アルファだけの絵）も同じ所に置ける
  - **シェーダ:** 伸ばして描くグリフのシェーダも、ほかと同じく前もってコンパイルして exe に入れ、デバイスを作る時にまとめて作る（§5.2「シェーダーのコンパイル」）
- **試作の数字（Issue #1799、マージしない枝 `spike/1799-text-shadow`）:** NativeAOT、Release、排他の gate、Core i5-13400F、RTX 3060 Ti で測った
  - **ぼかしを動かす間の 1 フレーム:** 日本語の本文 1 画面（約 7,000 字）の影の絵を、すべて新しいぼかしで作り直す時間である。各回の中央値の、3 回の範囲を書く（75d62e74）

    | ぼかし（σ の 2 倍） | 絵 | 既定のフォント 14 px | 既定のフォント 28 px | MS Gothic 14 px | MS Gothic 28 px |
    |---:|---|---:|---:|---:|---:|
    | 4 | ¼ 画素の 4 段 | 1.7 ms | 3.2〜3.5 ms | 0.5 ms | 1.1 ms |
    | 7.9 | ¼ 画素の 4 段 | 5.0 ms | 7.8〜8.1 ms | 1.4 ms | 2.6〜2.9 ms |
    | 8 | 1 字に 1 枚、縮める | 0.3〜0.4 ms | 0.6 ms | 0.3 ms | 0.6 ms |
    | 15.9 | 1 字に 1 枚、縮める | 0.9〜1.0 ms | 1.5 ms | 1.0 ms | 1.5〜1.6 ms |
    | 80 | 1 字に 1 枚、縮める | 0.3 ms | 0.4 ms | 0.3 ms | 0.4〜0.5 ms |

    最も重いのは、縮め始める直前（ぼかし 7.9）の 8.1 ms で、60 Hz の 1 フレーム（16.7 ms）に収まる。問い 7 の決定（ぼかしを動かす）は変えない。`Vector<float>` を使わない素朴な計算では、縮めないぼかし 8 で約 19 ms（14 px）と約 28 ms（28 px）かかり、収まらなかった。2 つの計算の結果の差は、255 段の 0.5 以下である
  - **絵の差:** CPU で計算し、縮めずにその位置で作った絵と、画素ごとの差の最大（255 段）で比べた

    | 形 | 差の最大 |
    |---|---:|
    | 縮めて伸ばした絵、伸ばす時のぼけを引かない | 6.9 |
    | 同、引く | 5.4 |
    | 1 枚の絵を端数の位置へずらす、σ = 1 | 38.7 |
    | 同、σ = 2 | 17.6 |
    | 同、σ ≥ 4 | 8.6 |
    | σ を 2 倍ごとに 8 段へ丸める | 6.8 |

    縮めた絵の差は 255 段の 3 % より小さいので、問い 10 の決定（大きさの上限を置かず、縮めた絵を使う）は変えない
  - **絵の数と面積:** 絵は、既定のフォントの 14 px で、¼ 画素の 4 段だと 337 枚、1 字に 1 枚だと 93 枚である。MS Gothic は字の幅がそろっているので、どちらも 93〜94 枚である。縮めた絵の面積の合計は、ぼかし 8〜80 で 2.3 万〜6.3 万画素（1 字に 1 枚、14 px と 28 px）で、1,024 画素四方のアトラスの 1 ページの 6 % までに収まる。縮めない ¼ 画素の絵は、ぼかし 8 の大きさでも 48 万〜69 万画素である
  - **伸ばして描くグリフの命令:** 命令の種類を 1 つ増やしても、種類を使わない本文の時間は変わらない（GPU 12.3 µs と 12.1 µs、描く段 7.7 µs と 7.8 µs）。種類が行ごとに替わり、描画が 2 回から 80 回に分かれても、描く段は 13.7 µs から 16.1 µs に増えるだけである。2,947 字の影を伸ばして描く GPU の時間は 0.13〜0.14 ms で、同じ面積を今の命令で描く 0.16 ms より長くない（d10be6d7 と 2ad2c471、5 回ずつの p50 の中央値）
- **実装の PR で測ること:** ぼかしを動かす間のフレームの全体の時間と、アトラスのページの増え方と追い出し、影の無い本文の描く段と GPU の時間が main と見分けられないこと、影のある本文の描く段と GPU の時間、影の絵がアトラスに占める面積、実行ファイルの大きさ
- **確かめ方:**
  - 第 2 層（Core）: 命令の順（背景、影、選択の背景、文字、装飾の線）、影の重なりの順、受け継ぎと `None`、範囲と状態の影、選択した文字とハイコントラストで影が出ないこと、線の影、遷移の途中の値と数の違う並び、影だけの変更でレイアウトが走らないこと、割り当て 0 を確かめる
  - 第 3 層（GPU、WARP）: ぼかし 0・小さいぼかし・縮めた絵のぼかしを、CPU で求めたガウスのぼかしと画素で比べる
  - 見た目: 3 つのテーマの画像（影 1 つ、影 2 つ、下線、選択、絵文字）を付ける

### 4.9 文字の入力と TextField（P02b の Grill でオーナーが決定、Issue #481）

1 行と複数行の文字の欄 `Primitive.TextField` を、打ち込み・キャレット・選択・クリップボード・元に戻すとともに入れる。実装は行 P02b で行う。Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。Flutter の枠組みは `packages/flutter/lib/src/` から、Flutter の Windows の engine は `engine/src/flutter/shell/platform/windows/` から、Avalonia の部品は `src/Avalonia.Controls/` から、zed の Windows は `crates/gpui_windows/src/` から引く。

**範囲:** P02b は欄だけを入れる。静的な文字の、範囲をまたぐ選択（Flutter の `SelectionArea`）は、行 P02b2 で P02b の後に入れる（§4.10）。Flutter の欄の選択は欄の `TextEditingValue` に持ち、`editable_text.dart` は `SelectionContainer` を参照しない。Avalonia の `SelectableTextBlock` は自分の中だけを選ぶ（`SelectableTextBlock.cs` 20〜22 行目）。どちらでも、静的な文字の選択と欄の編集は互いに依らない。IME の組み立て（§4.7）は行 P02c で足す。

```csharp
// XylemUI.Primitives（§2.6 の一覧）
public static Element TextField(Signal<string> text, TextFieldOptions? options = null);

public sealed record TextFieldOptions
{
    public bool Multiline { get; init; }                     // false: 1 行。true: 折り返し、縦にスクロール
    public Signal<TextSelection>? Selection { get; init; }   // null なら欄が自分で持つ
    public Action<string>? OnSubmit { get; init; }           // 1 行の欄の Enter
    public Func<string>? Placeholder { get; init; }          // 文字が空のとき。読む signal が変わると読み直す（§4.11「アプリが部品に渡す文字」、行 LC6）
    public bool ReadOnly { get; init; }                      // 選んでコピーはできる
    public bool Password { get; init; }                      // 伏せ字
    public int? MaxLength { get; init; }                     // 書記素の数
    public Color? CaretColor { get; init; }                  // 既定は文字の色
    public Color? SelectionBackground { get; init; }         // 既定は OS の選択色
    public Color? SelectionForeground { get; init; }         // 既定は OS の選択した文字の色
    public TextInputKind InputKind { get; init; }            // P02c。タッチキーボードの配列（§4.7）。伏せ字はパスワード
    public Func<Element>? ContextMenu { get; init; }         // P02d、KM2c。右クリックのメニュー（下の「右クリックのメニュー」）
    public TextEditing? Editing { get; init; }               // 行 PP1。欄に見えている文字（§4.7）
    // 行 B9 で足す（§13.1「文字の入力の組」の「編集の通り道」）
    public int MinLines { get; init; } = 1;                  // 複数行の欄の最小の行数（行 B9 の問い 1）
    public int? MaxLines { get; init; }                      // 超えたら縦にスクロール。null は上限なし（問い 1）
    public Func<Element>? Leading { get; init; }             // 箱の中の前の枠（問い 2）
    public Func<Element>? Trailing { get; init; }            // 箱の中の後の枠（問い 2）
    public IReadOnlyList<TextFormatter>? Formatters { get; init; }   // すべての編集を順に通す（問い 7）。MaxLength はこの後に通す
    public TextDecorator? Decorate { get; init; }                    // 確定した文字から計算する飾り（問い 46・47・56）
}

// XylemUI（Core）
public readonly record struct TextSelection(int Anchor, int Caret)   // UTF-16 コード単位。Anchor は選び始め
{
    public int Start { get; }
    public int End { get; }
    public int Length { get; }
    public bool IsCollapsed { get; }
    public static TextSelection Collapsed(int offset);
}

public readonly struct TextInputEvent   // §7 の統一イベント
{
    public Element Target { get; }           // フォーカスしたノード
    public Element CurrentTarget { get; }
    public string Text { get; }          // 1 つ以上のコードポイント。制御文字は含まない
    public TimeSpan Timestamp { get; }
    public void StopPropagation();
}

public delegate void TextInputHandler(in TextInputEvent e);

// ElementExtensions（§2.6 の一覧）
public static Element OnTextInput(this Element element, EventPhase phase, TextInputHandler handler);
public static Element KeepsFocusOnPress(this Element element, bool keeps = true);   // 押してもフォーカスを移さない
```

**値の流れ:** 文字は双方向のシグナルである。欄の中の編集はシグナルに書き、アプリがシグナルに書くと、欄はキャレットを末尾に移して元に戻す履歴を消す。Avalonia も、バインディングなど外からの書き換えで履歴を消す（`TextBox.cs` 652〜679 行目）。選択は、アプリが `Selection` を渡せばそのシグナルに、渡さなければ欄の中に持つ。Flutter は文字と選択を `TextEditingController` 1 つに持ち、アプリが渡さなければ欄が作る（`material/text_field.dart` 1151〜1152・1353〜1360 行目）。Avalonia は `Text` を双方向にし、`CaretIndex`・`SelectionStart`・`SelectionEnd` を別のプロパティに持つ（`TextBox.cs` 84〜86・159〜163 行目）。XylemUI は、シグナルを 2 つに分ける Avalonia の形にする。文字だけを結ぶアプリは選択を気にしなくてよい。

**Windows の文字の入力:**

- **翻訳の前に配る:** メッセージのループは、`WM_KEYDOWN` と `WM_SYSKEYDOWN` を `TranslateMessage` の前にウィンドウへ配り、キーが止められたら `TranslateMessage` も `DispatchMessage` も呼ばない。止めたキーからは `WM_CHAR` が生まれない。GPUI と同じ形である（`platform.rs` 501〜515・604〜610 行目、`events.rs` 417〜443 行目）。Avalonia は配った後に `_ignoreWmChar = e.Handled` とし、キーの Up で戻す（`WindowImpl.AppWndProc.cs` 251〜259・964〜979 行目）。この形は印の状態を持ち、`WM_SYSKEYDOWN` では立てない。Flutter はキーの Down を次の `WM_CHAR` まで持ち、2 つを 1 つのイベントで送り、止められなかったときだけ文字を送る（`keyboard_manager.cc` 182〜218・368〜385 行目）
- **止めたキーの後の Alt コード（Issue #2549）:** Windows は、Alt を押している間のキーのうち、スキャンコードがテンキーと同じ物から Alt コードを作り、Alt を離した時に `WM_CHAR` で送る。矢印キーもテンキーと同じスキャンコードなので、窓が止めた Alt+↓ でも、離した時に U+263B（OEM の文字表 437 の Alt+2）が届いた。拡張キーの印がある矢印キーでも、印の無いテンキーの 2 でも同じだった（CI の Windows、`Win32WindowAltCodeTests`）。Alt+↓ で一覧を開き、探す欄にフォーカスを移す部品では、この文字が欄に入る。そこで、Alt を押している間に窓がキーを止めた時は、その Alt を離した `WM_KEYUP`（または `WM_SYSKEYUP`）を `TranslateMessage` に渡した直後に、その窓の `WM_CHAR` を 1 つだけ取り除く。止めたキーを挟まずに打った Alt コード（Alt+テンキーの数字）は、今のまま届く。取り除くのはその 1 つだけで、後の文字は取り除かない。印は、Alt を新しく押した時と離した時に下ろす
- **`TextInputEvent`:** `WM_CHAR` を文字にする。サロゲートペアの前半は持っておき、後半と合わせて 1 つの文字列にする。0x20 未満と 0x7F は落とす。Tab（0x09）も落ちるので、複数行の欄でも Tab は文字にせず、フォーカスの移動（§7.1）に使う。GPUI もペアをつなぎ、制御文字を落とす（`events.rs` 1375〜1404 行目）。Avalonia は 1 つの `WM_CHAR` を 1 文字の文字列にするので、絵文字は 2 つのイベントで届く（`WindowImpl.AppWndProc.cs` 261〜276 行目）。`WM_SYSCHAR` は文字にしない（Flutter も、`keyboard_manager.cc` 377〜382 行目）。経路は `KeyEvent` と同じで、フォーカスしたノードへ、capture を根から、bubble を根へ配る（§7「配る経路」）
- **AltGr:** Windows は AltGr を左の Ctrl と右の Alt で送る（§7）。プラットフォームは、`KeyChar` を読む `ToUnicodeEx` を、Ctrl・Alt・Win を外したキーボードの状態でもう 1 回呼び、結果が違うかデッドキーなら `KeyEvent.PrefersCharacter` を立てる。`ToUnicodeEx` は、呼ぶとキーボードのデッドキーの状態を進めるので、2 回とも `wFlags` の bit 2（「キーボードの状態を変えない」、Windows 10 1607 以降、文書）で呼ぶ。1 回目は §7 の `KeyChar` の読み取りのとおり、すでにこの印で呼んでいる。印が無いと、2 回目の呼び出しがデッドキー（US-International の `'` の後の `a` など）の組み立てを壊す。GPUI と同じ比べ方で、GPUI も 2 回とも `0x4` を渡す（`events.rs` 1613〜1630・1641〜1688 行目）。GPUI は、その印があり、フォーカスした受け手が文字を受けるなら、キーの割り当てを飛ばす（`gpui/src/window.rs` 5988〜6007 行目）。TextField は、印のあるキーを命令にしない。命令は修飾キーの完全な一致で比べるので、AltGr の Ctrl+Alt+A は Ctrl+A にならない。Flutter は、左の Ctrl のすぐ後の右の Alt を見て、右の Alt を離したときに偽の Ctrl の Up を作る（`keyboard_manager.cc` 256〜279 行目）。XylemUI は作らない（K1 の決定のまま）
- **IME の前:** P02c からは §4.7 の TSF に替わり、この形は TSF のスレッドの管理を作れないときの縮退として残る。XylemUI は P02c まで `WM_IME_*` を扱わず、`DefWindowProc` に渡す。`WM_IME_COMPOSITION` の文書は、`DefWindowProc` がそれを既定の IME ウィンドウに渡すと書く。日本語は、ウィンドウの隅に浮かぶ既定の IME ウィンドウで組み立てる。`WM_IME_CHAR` の文書は、このメッセージを「IME が変換の結果の文字を得たときに」送り、「Unicode のウィンドウでは `WM_CHAR` と同じ」と書く。`DefWindowProc` に渡すと `WM_CHAR` に直すと書いているのは、Unicode でないウィンドウについてだけである。確定した文字が `WM_CHAR` で届くかは、P02b の実装の最初に実機で確かめる。届くなら、そのまま `TextInputEvent` にする。届かなければ、`WM_IME_CHAR` を `WM_CHAR` と同じに文字にし、`DefWindowProc` には渡さない（渡すと、後から `WM_CHAR` でも届いて二重になりうる）。どちらでも、Todo の欄は P02b に残す（PR #482 のレビューへの対応で、オーナーが決めた）

**キャレット:**

- **点滅:** 間隔は Windows の `GetCaretBlinkTime`（既定 530 ms）で、`INFINITE` なら点滅しない。Windows の設定を変えると `WM_SETTINGCHANGE` で読み直す。比べた 3 つは決まった 500 ms で、OS の設定を読まない（Flutter の `_kCursorBlinkHalfPeriod`、`editable_text.dart` 109 行目。Avalonia の `CaretBlinkInterval`、`TextBox.cs` 121〜122 行目。zed の `CURSOR_BLINK_INTERVAL`、`editor/src/editor.rs` 301 行目）。Windows の「テキストカーソル」の設定はアクセシビリティの設定で、XylemUI は「動きを減らす」設定（§2.14）と同じく、OS のアクセシビリティの設定に従う
- **いつ点滅するか:** フォーカスがあり、ウィンドウがアクティブで、選択が閉じているときだけ。打ち込みとキャレットの移動で、見えた状態からやり直す。Flutter も、フォーカスがあり選択が閉じているときだけ点滅させ（`editable_text.dart` 4817〜4822 行目）、3 つとも打ち込みと移動でやり直す
- **動かし方:** `TimeProvider` のタイマーで、切り替えのたびにノードを描き直させ、フレームを 1 つ頼む。アニメーションの一覧（§2.14）は使わない。一覧は空でない間、毎回の垂直同期でフレームを予約するためである。Flutter も、デスクトップでは `Timer.periodic` で切り替える（`editable_text.dart` 4864〜4866・4891〜4894 行目）
- **幅:** Windows の `SPI_GETCARETWIDTH`（既定 1）を論理画素として使い、描くときに物理の画素にそろえる。Flutter の既定は 2.0（`editable_text.dart` 880 行目）、zed の縦棒は 2 px（`editor/src/element.rs` 11017〜11020 行目）、Avalonia は既定の太さのペンの線（`TextPresenter.cs` 477 行目）である。違う理由は点滅と同じで、「テキストカーソルの太さ」はアクセシビリティの設定である
- **ヘッドレス:** `HeadlessApp` の既定では点滅させず、キャレットをいつも描く（§12.2 の `PumpAndSettle` はタイマーを待ち、終わりの検査は残ったタイマーで失敗するため）。`HeadlessOptions.CaretBlink = true` で、仮想の時計の上で点滅を確かめられる。幅と選択の色も、`HeadlessOptions` の決まった値を使う

**キーの命令（Windows）:** Flutter の Windows の一覧（`widgets/default_text_editing_shortcuts.dart` 172〜343・779〜826 行目）を元にし、Avalonia にある Ctrl+Y のやり直しを足す（Flutter は Ctrl+Y を割り当てない）。

| キー | 動き |
| --- | --- |
| ←・→ | 1 書記素。選択があれば、その端へ閉じる。右から左の段落では、← が次、→ が前である（行 P03a、§4.2「キャレット」） |
| Ctrl+←・Ctrl+→ | 1 単語 |
| Home・End | 表示の行の端 |
| Ctrl+Home・Ctrl+End | 文書の端 |
| ↑・↓・PageUp・PageDown | 複数行の欄で、表示の行・1 画面分。1 行の欄では止めない |
| 上のキー + Shift | 選択を広げる |
| Backspace・Delete | 1 書記素を消す。選択があれば選択を消す |
| Ctrl+Backspace・Ctrl+Delete | 単語の境界まで消す |
| Ctrl+A | すべて選ぶ |
| Ctrl+C・Ctrl+Insert | コピー |
| Ctrl+X・Shift+Delete | 切り取り |
| Ctrl+V・Shift+Insert | 貼り付け |
| Ctrl+Z | 元に戻す |
| Ctrl+Y・Ctrl+Shift+Z | やり直す |
| Enter | 1 行の欄: `OnSubmit` があれば今の文字で呼んで止める。無ければ止めない。Shift+Enter は止めない。複数行の欄: Enter と Shift+Enter で改行を入れる（Avalonia の `TextBox.cs` 1700 行目は修飾キーを見ず、zed は `default-windows.json` 131〜132 行目）。Ctrl+Enter は止めない（zed でも場所ごとに違う。133 行目は下に行を足し、381 行目は送信） |

- 命令にしたキーは止める（§7 の `StopPropagation`）。命令にしないキーは止めないので、Tab のフォーカスの移動（§7.1）とスクロールのキー（§7 の既定の動作）は欄の外へ届く
- Enter で、フォーカスは欄に残す。Flutter の 1 行の欄は `onSubmitted` を呼んでフォーカスを手放す（`editable_text.dart` 3738〜3763 行目）が、Avalonia は `AcceptsReturn` でなければ Enter を扱わずに親へ送り、zed の 1 行の編集は `menu::Confirm` へ渡す（`assets/keymaps/default-windows.json` 18 行目）。Todo で続けて項目を足すには、フォーカスが残るほうがよい
- **単語の境界:** UAX #29 の単語の規則を `XylemUI.Text` に足し、`tools/UnicodeTableGen` で表を作る。Flutter は UAX #29 の境界を使う（`painting/text_painter.dart` 164〜186 行目）。Avalonia は文字を空白・英数字・その他の 3 つに分けて歩き、サロゲートを扱わない（`Utils/StringUtils.cs` 237〜250 行目）。単語の移動は、Flutter と同じく、空白と句読点で終わる境界を飛ばす。辞書を持たないので、漢字とひらがなは 1 字ずつ分かれ、続いたカタカナは 1 語になる。タイ語、ラオス語、クメール語、ビルマ語の字の範囲の中だけは、組み込んだ辞書の切れ目を使う（§4.15、行 T26）
- **クラスタを 1 つずつ戻る時（作り手の選択、Issue #1772）:** 国旗（地域指示子）が続く所で、境目は続きの先頭から数えた偶奇で決まる（UAX #29 の GB12・GB13）。そのため、`Graphemes.PreviousBoundary` を 1 回呼ぶと、続きを先頭まで読む。←キーを押し続けたり、Backspace を繰り返したりして 1 つずつ戻ると、続きの長さの 2 乗の時間がかかる（国旗 5,000 個で、続きを約 2,500 万回読む）。そこで `TextEditor` は、前の呼び出しが見つけた続き（地域指示子と InCB Extend の続き。`Graphemes.Runs`）を持つ。持った続きの中を戻る間は、続きを読み直さない。持つのは、カーソルの移動（←・→）と、カーソルをクラスタの頭へ寄せる所（`Snap`）の両方である。→で進む時は、前に見つけた続きの終わりまで戻れば、その先頭をそのまま使う。文字を編集すると（Backspace・Delete、単語ごとの削除、貼り付け、IME の変換、元に戻す、アプリからの書き込み）、新しい文字と前の文字の、頭から同じ部分を比べ、続きをそこで切って持ち続ける。続きが見るのは、その終わりより前と先頭の 1 つ前の文字だけなので、編集より前の部分は正しいままである。比べるのは SIMD の比較で、編集が文字を写す量より多くは読まない。そのため、Backspace を押し続けても、続きを 1 回しか読まない。Chromium も、戻るたびに続きを数える（`backward_grapheme_boundary_state_machine.cc` の `kCountRIS`）。ICU は BreakCache が境界を覚えるので、戻り続ければほぼ線形になる（ソースからの推測）。持つのは欄の中だけで、外からは見えないので、作り手の選択とする
- **単語ごとに動く・消す時（作り手の選択、Issue #2061）:** Ctrl+←・Ctrl+→・Ctrl+Backspace・Ctrl+Delete は、カーソルの前後の単語の境目を探す。ある位置が境目かどうかは、その位置のまわりの文字で決まる（UAX #29 の WB3〜WB16）。まわりを越えて読むのは、WB4 で飛ばす文字（Extend・Format・ZWJ）の続きと、WB15・WB16 で数える国旗の続きだけである。そこで、カーソルから 1 つずつ戻りながら、`Words.IsBoundary` でまわりの文字を見て、最初の境目を見つける。そこから先は `Words.NextBoundary` で進む。前の作りは、押すたびに行の頭（→と Ctrl+Delete は文字の頭）から読み直した。そのため、「word 」を 20,000 回並べた 1 行を端から端まで歩くと、約 20 億の code unit を読んだ。今の作りは、1 回押すごとにカーソルの近くの単語だけを読む。国旗だけが続く所では、続きの先頭を、code unit の SIMD の探索で見つける。この探索は規則を読まないが、読む量は続きの長さに比例する。どちらの作りでも境目は同じで、外からは見えないので、作り手の選択とする

**ポインタ:** 回数は `PointerEvent.ClickCount`（OS のダブルクリックの時間と範囲、§7）で数える。Flutter の Windows の動きにする（`widgets/text_selection.dart` 3055〜3071 行目）。

- 1 回でキャレットを置く。Shift+クリックは選択を広げる
- 2 回で単語を選ぶ。3 回で、1 行の欄は全体、複数行の欄は段落を選ぶ。Avalonia は 3 回で全体を選び（`TextBox.cs` 1887〜1890 行目）、zed は行を選んで 4 回目で全体を選ぶ（`editor/src/selection.rs` 1220〜1278 行目）
- ドラッグは選択を広げ、2 回か 3 回の後は単語か段落の単位で広げる。押したときの暗黙のキャプチャ（§7）で、欄の外へ出ても選択は動き続け、欄はキャレットが見えるようにスクロールする
- 左ボタンの Down は、欄が受けて止める。欄を中に持つ D&D のドラッグ元は、その押下からはドラッグを始めない（§7「ドラッグ＆ドロップ」の「押下を使う部品との取り合い」、行 DD1）

**スクロール:** 1 行の欄は横に、複数行の欄は縦にスクロールし、キャレットが見えるいちばん近い位置へ動かす。Flutter と同じ形である（`editable_text.dart` 4053〜4069 行目）。動かすのは、キャレットが現れたとき、動いたとき（文字の入力、選択の変化、フォーカスが来たとき）、キャレットを動かすキー（矢印・Home・End・PageUp・PageDown など）を押したときである。キーでは、キャレットが動かなくても（始まりでの左の矢印）キャレットの所へ戻す。それ以外では、ホイールや棒（§13.1）で中身を動かしても、キャレットの所へ戻さない。Flutter も、利用者が値を変えたときとフォーカスが来たときにキャレットを見せ（`editable_text.dart` 3722〜3726・4947〜4949 行目）、選択を動かすキーでは動かない時もキャレットを見せる（同 5628 行目の `_updateSelection`）。WinUI の TextBox は、PageUp・PageDown だけを自分で扱い（`dxaml/xcp/core/native/text/Controls/TextBoxBase.cpp` 2436〜2450 行目）、ほかのキーは `SendKeyMessage` で RichEdit に渡す（同 4132〜4153 行目）。RichEdit のソースは無いので、キーでの振る舞いは確かめられない。行 B10 の 5 つ目の PR で、複数行の欄がホイールで動くようになって見つけた。前は描くたびにキャレットの所へ戻していた。スクロールの仕組みは §3.4 のものを使う。

**欄より長い行の始まり（決定、[記録](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8119862402)）:** 1 行の欄は、開いた時に文の始まりを見せる。右から左に読む行では、右の端である。どちらから読むかは段落の向き（§4.2）で決め、寄せ方（§4.12）には左右されない。フォーカスの無い間に、アプリが文を替えても、文が短くなっても、欄の幅が変わっても、始まりは見えたままにする。

- **持ち方（導いた）:** 右から左に読む行では、レイアウトの後に、スクロールの位置の「右の端からの距離」を保つ。左から右の行で、位置が左の端からの距離を保つのと対になる。途中までスクロールした位置も同じように保つ
- **フォーカスのある間:** 同じ保ち方の上で、キャレットが見える位置へ動かす。キャレットが動いたかは、文の始まりからの距離で比べる。右から左の行の終わりは、文が伸びても左の端のままだからである
- **上流:** CSS の最初のスクロールの位置は、ふつう書字の向きによる（css-overflow-3）。Flutter は横の向きを `AxisDirection.right` に固定する（`editable_text.dart` 5976 行目。コードを読んだだけで、動かしては確かめていない）。WinUI と Avalonia は調べていない

**選択の描き方とフォーカス:**

- 選択は行ごとの矩形で、文字の後ろに塗る。欄は、フォーカスがある間、選択した範囲を自分の文字の葉に置き、描く段が矩形と文字の色を描く（§4.10「描き方」、P02b2 の Grill）。P02b の実装は、選択を範囲のスタイル（§4.8 の `SpanStyle`）で書き直していたが、選択が変わるたびに葉を書き直し、ドラッグの描く段が点滅だけのフレームより長かった（`docs/benchmarks/p02b-text-field.md`）。既定の色は背景が `COLOR_HIGHLIGHT`、選択した文字が `COLOR_HIGHLIGHTTEXT`（`GetSysColor`、`WM_SYSCOLORCHANGE` で読み直す）。Avalonia も矩形を先に塗ってから文字を描き（`TextPresenter.cs` 423〜449 行目）、選択した文字の色を `SelectionForegroundBrush` で変えられる（同じファイルの 593〜601 行目）。Windows の選択色は濃いので、文字の色を変えないと読みにくい
- 選択が空でない間は、キャレットを描かない（Avalonia、`TextPresenter.cs` 450〜453 行目）
- フォーカスを失っても選択は消さず、フォーカスの無い間は選択もキャレットも描かない。Flutter はフォーカスの変化で選択に触れない（`editable_text.dart` 4939〜4961 行目）。Avalonia は既定で選択を消す（`ClearSelectionOnLostFocus`、`TextBox.cs` 66〜67・1153〜1166 行目）
- 1 行の欄は、フォーカスを得ると全体を選ぶ。複数行の欄は選択を変えない。Flutter のデスクトップと同じである（`selectAllOnFocus`、`editable_text.dart` 1824〜1832・2115〜2125・4963〜4983 行目）。クリックで得たときは、その後のクリックの処理がキャレットを置き直す
- **押してもフォーカスを移さない印:** `.KeepsFocusOnPress()` を付けたノードとその子孫を押すと、§7「押したときのフォーカス」はフォーカスを動かさない。押した所から祖先へたどり、各ノードでこの印を、フォーカスできるかより先に見る。フォーカスできるノードより先にこの印のノードに着けば（そのノード自身がフォーカスできても）動かさず、印の中のフォーカスできる子孫を押したときは、その子孫がフォーカスを取る。zed のボタンは、マウスの Down で `prevent_default` を呼び（`ui/src/components/button/button_like.rs` 877〜885 行目）、祖先へのフォーカスの移動を止める（`gpui/src/elements/div.rs` 2771〜2786 行目）。Avalonia は `Focusable=false` のときだけ、ボタンがフォーカスを取らない。Flutter のボタンは押してもフォーカスを取らないが、デスクトップの欄は外を押されるとフォーカスを手放す（`editable_text.dart` 6898〜6904 行目）。`Primitive.Button` の既定では付けない。Windows では、押したボタンがフォーカスを取るのがふつうの動きだからである

**クリップボード:** §6.0 の `IClipboard` を使う。同期で、文字・HTML・画像を扱う。行 PL4 の前の名前は `IClipboardBackend` で、欄が使うのは次の 3 つである。全部の宣言は §6.0「アプリから使うクリップボード」にある。

```csharp
public interface IClipboard
{
    string? GetText();          // 文字が無い、または開けなければ null
    bool SetText(string text);  // 開けなければ false
    bool HasText();             // P02d。文字があるか（右クリックのメニューの「貼り付け」）
}
```

HTML と画像を読むメンバーと、HTML を書くメンバーは、書式のある文字を編集する欄（行 RT1、§13.1「書式のある文字を編集する欄」）のために足した（Issue #2090）。画像を書くメンバーと、アプリに渡す鍵 `Clipboard.Current` は、行 PL4 で足す。

- 欄と `SelectionArea` も、行 PL4 で `Clipboard.Current` から引く（[決定](https://github.com/YUKIKEDA/XylemUI/pull/2113#issuecomment-8096883034)）。作る時に 1 回引いて持つ。鍵の無い木（窓の核を通さないテスト）では、今と同じく何もしない。アプリが木の一部に偽物を置くと、その中の欄も偽物を使う。`UiTree` の内部の口 `Clipboard` は消す。`HyperlinkButton` が `Launcher.Current` を引くのと同じ形で、道が 1 本になる

- Windows は `OpenClipboard` を 1 回だけ呼び、`CF_UNICODETEXT` を読み書きする。開けなければ、やり直さずに失敗を返し、欄は何もしない。GPUI と同じ形である（`clipboard.rs` 346〜355 行目）。Avalonia は 100 ms おきに 10 回やり直してから例外を投げる（`ClipboardImpl.cs` 16〜39 行目）が、待ちながらやり直すと UI スレッドが止まる。Flutter と Avalonia の API は非同期だが、Windows のクリップボードは同期で開くので、非同期の形は要らない
- 1 行の欄への貼り付けは、最初の改行より前だけを残す。打ち込みと IME の確定も同じで、入れる文字が改行から始まれば何も変えない（提案、Issue #1191、オーナーの確認待ち）。IME が指定した範囲（`ReplaceRange`・`Compose`）は、書記素の境界に広げず、指定のとおりに書く（決定、[PR #1710 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1710#issuecomment-7987553357)）。IME は結合文字など書記素の途中から書き直すことがあり、広げると、IME の持つ写しと欄の文字がずれる。ただし、サロゲートの組の片方だけが残る時は、組の全体に広げる（同じ決定）。広げた時は IME の写しと欄の文字がずれるので、欄の文字との違いを IME に伝える（`TextChanged`）。入れる文字が残りの片方を補う時は、組が割れないので広げない。範囲が空で組の途中にある時は、組を消さずに、組の前に入れる。編集の後のキャレットは、書記素の境界に置く。Avalonia と同じ形である（`TextBox.cs` 1257〜1279 行目）。Flutter は `\n` を取り除くだけなので（`editable_text.dart` 967〜972 行目、`services/text_formatter.dart` 425 行目）、2 行が間に何も挟まずにつながる
- `HeadlessApp` は、メモリに持つクリップボードを使う（§12.4）
- `HasText` は、Windows では `IsClipboardFormatAvailable(CF_UNICODETEXT)` で確かめる（P02d。下の「右クリックのメニュー」）。Microsoft の文書も、メニューを開くときにこの関数で「貼り付け」を使えるかを決める、と書く（`IsClipboardFormatAvailable` の Remarks）

**右クリックのメニュー（P02d の Grill の Q7、Issue #547。KM2c の Grill で形を変えた、Issue #818）:** 欄は `TextFieldOptions.ContextMenu` があるとき、§13.1 の `ContextMenu` の形でメニューを開く。関数は、開くたびに呼ばれ、動作を指す `MenuItem`（§7「メニューの項目が動作を指す形」）を並べたメニューの見た目を返す。項目は `text::Cut`・`text::Copy`・`text::Paste`・`text::SelectAll` を指し、欄が、その動作を今受けられるかを答える。見た目は部品の外で付け（§13.1）、Todo のサンプルで付ける。null ならメニューを出さない。テーマの既定の見た目は、Theme.Fluent の行（§13.2）で付ける。

- **KM2c より前の形:** 関数は、開くたびに作る `TextMenuCommands`（4 つの `MenuCommand`。`Enabled` と `Run()`）を受け取っていた。欄の動作のハンドラが同じ条件を答えるようになると、条件が 2 か所になるので、`MenuCommand`・`TextMenuCommands`・`SelectionMenuCommands` を消した
- **項目:** 4 つを常に出し、使えない項目は使えない状態にする（動作を指す `MenuItem` は、受けられない動作の項目を使えない状態にする）。Avalonia も、使えない項目を灰色で出す（`Avalonia.Themes.Fluent/Controls/TextBox.xaml` 24〜33 行目）。Flutter は使えない項目を出さない（`widgets/editable_text.dart` 2147〜2178 行目）
- **使える条件:** Flutter と同じ（`widgets/editable_text.dart` 2649〜2697 行目）。欄の動作のハンドラが答える（§7「メニューの項目が動作を指す形」の「部品の動作」）
  - 切り取り: 読み取り専用でも伏せ字でもなく、選択が空でない
  - コピー: 伏せ字でなく、選択が空でない
  - 貼り付け: 読み取り専用でなく、クリップボードに文字がある（`HasText`）。Flutter も、メニューを出す前にクリップボードを確かめる（`editable_text.dart` 5201 行目）。Avalonia の `CanPaste` は確かめない（`Avalonia.Controls/TextBox.cs` 1116〜1122 行目）
  - すべて選ぶ: 文字が空でなく、まだ全部は選んでいない（Flutter の Windows と Linux。macOS では使えない）
- **開く位置:** 右ボタンの Up では、ポインタの位置に開く（比べた 3 つとも同じ。Flutter の `editable_text.dart` 3210〜3226 行目、Avalonia の `PopupFlyoutBase.cs` 544〜547・597〜599 行目、GPUI の `editor/src/element/mouse.rs` 802〜842 行目）。Shift+F10 とアプリケーションキーでは、キャレットの矩形の左下に開く。Microsoft の文書も、キーボードから出たメニューは今の選択の位置に出すとする（`WM_CONTEXTMENU`）。GPUI はキャレットから文字の幅と行の高さだけずらす（`editor/src/editor.rs` 10955〜10966 行目）
- **選択:** 右ボタンの Down の位置が選択の外なら、先にキャレットをその位置に動かす（GPUI の `editor/src/mouse_context_menu.rs` 193〜199 行目）。中なら選択を保つ。欄にフォーカスが無ければ、フォーカスを取る（Flutter は、フォーカスが無ければ位置を選ぶ、`widgets/text_selection.dart` 2895〜2916 行目）。§7「押したときのフォーカス」は左ボタンだけなので、欄が自分で取る
- **選んだ後:** メニューを閉じ、フォーカスを欄に戻してから動作を配る（§13.1 の `MenuItem`）。動作は、キーの Ctrl+X・Ctrl+C・Ctrl+V・Ctrl+A の行のものと同じで、元に戻すのまとまりも同じである
- **変換中:** 変換中（§4.7）に右クリックしたら、先に確定する（§4.7 の、変換中に欄を押したときと同じ）
- **戻ってきたフォーカス（P02d の 2 つ目の PR で決めた）:** 1 行の欄はフォーカスを得ると全体を選ぶが、自分の右クリックのメニューが閉じて戻したフォーカスでは選ばない。選ぶと、メニューの命令（貼り付けなど）が、右クリックで決めた選択でなく全体に効いてしまう。メニューが開いているか閉じる途中の間に得たフォーカスを、戻ってきたフォーカスとみなす。窓がアクティブに戻って、離れた時と同じ欄に戻ったフォーカスでも選ばず、キャレットと選択を残す（§7「ウィンドウの活性化」、Issue #1889）

**元に戻す:** zed のまとめ方にする（`text/src/text.rs` 225〜230 行目の 300 ms）。IME の 1 回の変換は 1 回分にまとめる（§4.7「最大の長さと元に戻す」）。

- 前の編集から 300 ms より短い間隔の編集は、同じまとまりに入れる。貼り付け、切り取り、キャレットの移動は、それぞれ新しいまとまりを始める
- 1 つの記録は編集そのもの（範囲、消した文字、入れた文字）と、前後の選択である。文字全体の写しは持たない
- 上限は持たない。Flutter も上限を持たない（`widgets/undo_history.dart`）。Avalonia は 10 の状態までで（`Utils/UndoRedoHelper.cs` 7 行目）、7 文字ごとに保存する（`TextBox.cs` 397 行目）。Flutter は 500 ms に 1 回まで保存する（`undo_history.dart` 100〜106 行目）
- 戻した後に編集すると、やり直しの記録を捨てる。アプリが文字のシグナルに書くと、履歴を消す（上の「値の流れ」）

**付属機能:** 3 つとも欄に持つ（Avalonia の `PlaceholderText`・`IsReadOnly`・`PasswordChar`・`MaxLength`、`TextBox.cs` 91・97・141・195 行目。Flutter の `hintText`・`readOnly`・`obscureText`・`maxLength`。zed の `set_placeholder_text`・`set_read_only`・`set_masked`、`editor/src/editor.rs` 3310・3428・9056 行目）。

- **プレースホルダー:** 文字が空のとき、文字の色を半分の不透明度にして描く。文字の葉と同じ箱に重ね、欄の余白の内側の、文字が始まる位置に出す。選択とキャレットは、その上に描く。空の欄のキャレットは、行を持たない空の文字の葉の、計測が返す 1 行の高さで、文字の始まりに描く
- **読み取り専用:** 選択・コピー・キャレットの移動はでき、文字を変える命令と打ち込みは何もしない
- **伏せ字:** 書記素ごとに ● を 1 つ描く。コピーと切り取りはせず、単語の移動と削除は文書の端までになる（Flutter の `obscureText` の単語の移動と同じ、`editable_text.dart` 5501〜5502 行目）
- **最大の長さ:** 書記素で数え、打ち込みと貼り付けを収まる分で切る（Avalonia も収まる分で切るが、UTF-16 のコード単位で数える、`TextBox.cs` 1212〜1216 行目）。IME の変換中の文字は、確定のときに切る（§4.7「最大の長さと元に戻す」）
- **無効:** 今の `.Disabled`（§7）を使う。フォーカスできず、押しても何もしない

**行の上端:** `TextCaret.LineAt` は、呼ぶたびに行の上端を積み直すので、費用が行の数 × run の数になる（PR #426 のレビュー）。選択の描画と ↑・↓ の移動は、1 フレームに何度も行を引く。TextField は、描くときとキーを処理するときに、自分の葉の各行の上端と高さを 1 回積んで持ち、行を二分探索で引く。レイアウトが行を作り直したら捨てて積み直す。ほかの葉と `LineAt` は今のままで、リンクの当たり判定はポインタの操作 1 回に 1 回しか引かない。Grill では「レイアウトが `LaidLine` に書く」と決めたが、P02b の実装で測ると、行の結果（`LineLayoutResult`）を大きくすると、使わないフィールドを足しただけでも、`resize-text` の折り返す 1 万の葉の最初のレイアウトが 71〜76 ms になった（main は 59〜61 ms）。この結果は、葉の幅の項目ごとにある。オーナーが、TextField が持つ形に改めた（`docs/benchmarks/p02b-text-field.md`）。

**Todo:** `samples/Todo` に欄を足す。Enter（`OnSubmit`）でも「Add」でも、前後の空白を取った文字が空でなければ項目を足して欄を空にし、空なら何もしない。「Add」には `.KeepsFocusOnPress()` を付け、フォーカスを欄に残す。V3 は欄を足すことを退けた（`docs/design-decisions.md` の「`Show` と `For`」）が、理由は「IME の無い欄では日本語を打てない」で、上の「IME の前」の形で打てるようにする。

- **費用:** 1 回の編集は、新しい文字列と元に戻す記録を確保する（Flutter も Avalonia も、編集ごとに新しい文字列を作る）。描くだけのフレーム（キャレットの点滅、変わらない選択）は割り当て 0 にする（§11.3）。`input` に、1,000 文字の欄への 1 文字の打ち込み（配送からフレームまで）、点滅の 1 フレーム、選択のドラッグの 1 フレームを足す
- **確かめ方:**
  - Text: UAX #29 の単語の規則を、Unicode の `WordBreakTest.txt` のすべての行で確かめる
  - Core: `TextInputEvent` の経路と止め方、`KeepsFocusOnPress`
  - Primitives: 行の上端と行の引き方、上の命令の表の行ごと、ポインタの回数ごと、元に戻すのまとめ方、付属機能、値の流れ（アプリが書いたとき）、ヘッドレスの点滅と仮想の時計
  - Platform: 止めたキーから `WM_CHAR` が生まれないこと、サロゲートペアがつながること、`PrefersCharacter`（キーの状態と `ToUnicodeEx` の結果を引数で受ける関数を、§7 と同じく直接確かめる）、クリップボードの読み書き、点滅と幅の設定の読み直し
  - Todo: 欄から項目を足す（`HeadlessApp`）

### 4.10 範囲をまたぐ文字の選択（P02b2 の Grill でオーナーが決定、Issue #495）

静的な文字を、複数の文字の葉にまたがって選び、コピーできるようにする。実装は行 P02b2 で、PR を 2 つに分ける。1 つ目は文字の葉が選択を持って描く仕組みで、§4.9 の欄もこれに移す。2 つ目は `Primitive.SelectionArea` で、`samples/Todo` の見出しと一覧を包む。Flutter 3.47.8・Avalonia 12.1.4・GPUI（zed v1.25.3）を読んで決めた。

**比べた 3 つ:** 範囲をまたいで選べるのは Flutter の `SelectionArea` と、zed のマークダウンの文書だけである。

- Flutter: `SelectableRegion` が領域の中の `Text` を集め、子が自分の選択を持つ。領域は選び始めるたびに子を画面の位置で並べ直す（`widgets/selectable_region.dart` 3179〜3183 行目）
- Avalonia: `SelectableTextBlock` は自分の中だけを選ぶ（`SelectableTextBlock.cs` 20〜26 行目）。複数のコントロールをまたぐ仕組みは無い
- zed: GPUI に選べる静的な文字は無い。マークダウンの文書が、元の文字の位置で 1 つの範囲を持ち、段落ごとの行が自分の分を描く（`markdown/src/markdown.rs`）

**領域:** `Primitive.SelectionArea(child, options)` が包む部分木の中の、文字の葉をまたいで選ぶ。

```csharp
// XylemUI.Primitives
public static Element SelectionArea(Element child, SelectionAreaOptions? options = null);

public sealed record SelectionAreaOptions
{
    public Color? SelectionBackground { get; init; }   // null は OS の色（COLOR_HIGHLIGHT、§4.9）
    public Color? SelectionForeground { get; init; }   // null は OS の色（COLOR_HIGHLIGHTTEXT）
    public Func<Element>? ContextMenu { get; init; }   // P02d。右クリックのメニュー
}

// XylemUI.Core の ElementExtensions（§2.6 の一覧）
public static Element Unselectable(this Element element);   // 子孫の文字を領域の選択に加えない
```

- 領域は 1 つの選択を持ち、押されるとフォーカスを取る（§7「押したときのフォーカス」）。選択の中身を外から読む API（Flutter の `onSelectionChanged`）は、使う場面がまだ無いので持たない
- **加わる葉:** 領域の中の文字の葉のうち、`.Unselectable()` の部分木の中に無いもの。`.Unselectable()` は Flutter の `SelectionContainer.disabled`（`widgets/selection_container.dart` 65〜66 行目）に当たる。欄（§4.9）の文字は加わらない。欄は自分の選択を持ち、Flutter の欄も領域に加わらない（`editable_text.dart` は `SelectionContainer` を参照しない）
- **押せる部品:** 押下の後にフォーカスが領域に無ければ、選択を始めない。フォーカスできる子孫（ボタンや欄）がフォーカスを取った押下と、`.KeepsFocusOnPress()` の部品がフォーカスを動かさなかった押下である（§7「押したときのフォーカス」は、経路を配る前にフォーカスを決める）。`Primitive.Button` は押下を止めないので、子孫が止めた押下だけを見る形では、ボタンを押しても選択が始まる（P02b2 の実装で改めた）。ボタンの文字も、ほかの場所から始めたドラッグなら選ぶ。Flutter も、ボタンの中の `Text` を選べる。`Text` は上に登録先があれば必ず加わり（`widgets/text.dart` 745〜756 行目）、フレームワークで `SelectionContainer.disabled` を使うのは `raw_tooltip.dart` 835 行目だけである
- **リンク:** 文字の中のリンク（§4.8）を押すと、リンクのクリックとして扱い、選択は始めない。zed も、リンクを押したときは選択を始めない（`markdown.rs` 2341〜2354 行目）。ほかの場所から始めたドラッグは、リンクの上も選ぶ

**並べる順:** 選択の始まりと終わりの間の葉は、木の順（文書の順）で決める。zed も文書の位置で決める。Flutter は選び始めるたびに、すべての葉を画面の位置で並べ替え、3 px 以内の重なりを同じ行とみなす目安を持つ（`selectable_region.dart` 52 行目、2578〜2624 行目）。木の順では、逆向きの並び（`RowReverse`・`ColumnReverse`）と絶対配置で、見た目の順と選ぶ順が食い違う。領域は選び始めるときに、中の葉を木の順に集めて持ち、選択の間は持ったものを使う。

- **当たりの領域:** 領域に加わる文字の葉は、描く段で当たりの領域を書く（§5.0「ヒット領域と `DrawingContext`」）。領域は、表示リストの当たりの領域を後ろから 1 回たどり、点の上の葉と、点より前の最後の葉を同時に見つける。葉の中の点は、領域の変換とスクロールを戻した位置で、§4.8 の `HitTestText` に渡す。木に領域が 1 つも無い間（`UiTree.SelectionAreas` が 0）は、描く段はこの確かめをしない
- **選択の持ち方:** 起点と終点を、それぞれ（集めた葉の番号、葉の中の位置）で持つ。2 つの間の葉はすべて選ばれ、両端の葉は一部が選ばれる。終点が動いたときは、前と今の終点の間の葉だけ、選択の範囲を置き直す
- **葉の外の点:** 点が葉の上に無いときは、木の順で、点より前（点より上の行、同じ行なら左）にある最後の葉の終わりとみなす。前に葉が無ければ、最初の葉の始まりとみなす。Flutter も、段落の間の点では前の段落を最後まで選ぶ（`rendering/selection.dart` 321〜332 行目）

**ポインタ:** Flutter の Windows の動きにする（`selectable_region.dart` 749〜804 行目）。

- 1 回のクリックで選択を消し、押した位置を始めの点にする。Shift+クリックは、前の押下の始めの点から選択を広げる。始めの点が無いとき（領域がフォーカスを失った後など）は、1 回のクリックと同じにする（Flutter、`selectable_region.dart` 753〜762 行目）
- 2 回で単語（§4.9 の UAX #29 の単語の境界）、3 回で段落（葉の中の、改行から改行まで）を選ぶ。回数は 3 で止める（同じファイルの 641〜648 行目）。zed は 3 回で行、4 回で全体を選び（`markdown.rs` 2369〜2400 行目）、Avalonia は 3 回で全体を選ぶ
- ドラッグは選択を広げる。2 回と 3 回の後は、単語と段落の単位で広げる。押したときの暗黙のキャプチャ（§7）で、領域の外へ出ても続く
- カーソルは、加わる文字の葉の上だけ I ビームにする。葉と葉の間は既定の矢印のまま（Flutter、`widgets/text.dart` 752〜756 行目）。§7「カーソル形状」は当たったノードから祖先へたどるので、加わる葉は、自分が `Cursor` を持たなければ I ビームを持つものとして数える。領域のノードには `Cursor` を置かない（置くと葉と葉の間も I ビームになる）。ボタンの中の葉も I ビームで、Flutter も `Text` の `MouseRegion` がいちばん内側で勝つ。リンクの手のカーソル（§4.8）は、これより先に決まる
- 右クリックは選択を変えない。右クリックのメニュー（コピー・すべて選ぶ）は、`SelectionAreaOptions.ContextMenu`（`Func<Element>?`）があるとき、§4.9「右クリックのメニュー」と同じ形で開く（行 P02d、Issue #547）。項目は `text::Copy` と `text::SelectAll` を指し、領域が、受けられるか（コピーは選択が空でない、すべて選ぶは加わる葉に文字がある）を答える（行 KM2c、§7「メニューの項目が動作を指す形」）。Shift+F10 とアプリケーションキーでは、選択の終点の行の左下に開き、選択が無ければ領域の箱の下に開く。Flutter の `SelectionArea` は `contextMenuBuilder` で（`material/selection_area.dart` 54・92 行目）、Avalonia はテーマの `ContextFlyout` で（`Avalonia.Themes.Fluent/Controls/SelectableTextBlock.xaml` 8〜19 行目）、どちらもメニューを出す。メニューがあるとき、右ボタンの Down で領域がフォーカスを取る（窓が押下でフォーカスを動かすのは左ボタンだけ）。領域はフォーカスを失うと選択を消すが、フォーカスが自分から開いたポップアップ（自分のメニュー）に移ったときは消さない（P02d の 2 つ目の PR で決めた）。消すと、メニューのコピーで写すものが無くなる

**ドラッグでのスクロール:** ドラッグが、領域の祖先でいちばん近いスクロールの箱の端を越えたら、越えた距離 × 30（論理画素毎秒）の速さで、その箱をスクロールし続ける。Flutter の `EdgeDraggingAutoScroller` と同じ式である（`widgets/scrollable.dart` 1185 行目、`widgets/scrollable_helpers.dart` 150〜156 行目）。ポインタが止まっていても続くので、フレームの時計で動かす（§2.14 のアニメーションの一覧に載せ、端の内側に戻るかドラッグが終わると外す）。スクロールした後は、ポインタの位置で終点を置き直す。zed は、終点の行が見える範囲の端から 3 行の内側に入るまでスクロールする（`markdown.rs` 2510〜2554 行目）。Avalonia の `SelectableTextBlock` はスクロールしない。

**キー:** 領域がフォーカスを持つ間、Ctrl+A で領域の中をすべて選び、Ctrl+C と Ctrl+Insert でコピーする。どちらも止める（§7 の `StopPropagation`）。Shift+矢印・Shift+Home・Shift+End で選択を広げることはしない。キャレットの無い文字の上で、葉をまたいで上下の行へ移る仕組みが要るためで、Avalonia と zed も広げない。Flutter は広げる。

**選択が消える時:** ウィンドウの中で、領域がフォーカスを失ったときに消す。別のウィンドウへ移っただけなら残す。Flutter と同じである（`selectable_region.dart` 526〜542 行目）。フォーカスを取る別の部品を押すと消え、何も無い所を押しても、フォーカスは動かないので残る。Avalonia もフォーカスを失うと消し（`SelectableTextBlock.cs` 180〜191 行目）、zed は外を押すと消してフォーカスを失っても残す（`markdown.rs` 2414〜2418 行目）。

**コピー:** 選んだ範囲の文字を、葉ごとに切り出し、葉と葉の間に改行（`\n`）を 1 つ入れてつなぐ。葉の中の改行はそのまま残す。インラインオブジェクトの空き（§4.8）の文字は入れない。zed も段落を改行 1 つでつなぐ（`markdown.rs` 5062〜5094 行目）。Flutter は区切りを入れない（`selectable_region.dart` 2829〜2842 行目）ので、Todo の見出しの「todos: 3」と「left: 3」が 1 語につながる。クリップボードは §4.9 の `IClipboard` を使う。

**描き方:** 文字の葉（Core）が、選択の範囲（葉の文字の中の始まりと終わり）を持つ。描く段は、その範囲の行ごとの矩形を文字の後ろに塗り、選んだ文字を選択の文字の色で描く。範囲の変更は描画だけの変更（`ChangeKind.Color`）で、レイアウトをやり直さない。Flutter（`rendering/paragraph.dart` 1043〜1054 行目、3625〜3641 行目）も zed（`markdown.rs` 4400〜4415 行目）も、文字を描く部品が自分の選択を、文字より先に塗る。

- 色は、領域の `SelectionAreaOptions`、なければ OS の色（§4.9 の `TextEditingSettings`）である
- §4.9 の欄も、この描き方に移る。欄はフォーカスがある間、自分の葉に選択を置き、フォーカスを失うと葉の選択を空にする（欄の選択は持ったまま）。範囲のスタイルで選択を書き直す形は取り除く

**費用:**

- 描くだけのフレーム（選択の変わらないフレーム）と、ドラッグで選択が変わるフレーム、選び始める押下のフレームの割り当てを 0 にする（§11.3）。押下で集める葉の一覧は、領域が持ち続けて使い回す（中身を空にして詰め直し、容量は残す）。コピーは文字列を作るので、0 の対象にしない
- ドラッグの 1 回の仕事は、終点の葉の当たり判定（§4.8 の `HitTestText`）と、前と今の終点の間の葉の選択の範囲を置き直すことである。葉の外の点では、集めた葉を木の順に見る
- `input` に、1,000 の文字の葉を持つ領域での、50 の葉にまたがるドラッグの 1 フレーム（配送・レイアウト・描く段に分ける。終点が葉の上にある場合と、葉の無い所にあって集めた葉を木の順に見る場合を、別に測る）、Ctrl+A の 1 回、1,000 の葉のコピーの 1 回を足す。今ある `input`・`lists`・`rich-text` と、欄の 4 つの計測（`docs/benchmarks/p02b-text-field.md`）が遅くならないこと

**確かめ方:**

- Core: 葉の選択の矩形と色（行をまたぐ範囲、葉の終わりまでの範囲）、範囲の変更でレイアウトしないこと
- Primitives: 欄の既存のテストが、新しい描き方でそのまま通ること。上の決まりの行ごとに 1 つのテスト（並ぶ順、葉の外の点、クリックの回数、Shift+クリック、ドラッグの単位、キー、消える時、コピーのつなぎ方、リンク、除外、押せる部品、ドラッグでのスクロール、欄が加わらないこと）
- 画素: 2 つの葉にまたがる選択のゴールデン画像
- Todo: 見出しと一覧を領域で包み、複数の項目にまたがって選んでコピーできることを、オーナーが実機で確かめる

### 4.11 ローカライズ（D15 の Grill でオーナーが決定、Issue #170）

アプリの文言のローカライズを、フレームワークの要件にする（§1 の 3）。持つものは 5 つで、メッセージの辞書、複数形と選択、ロケールに応じた数値と日付の書式、ロケールの解決、部品の文言である。Flutter は枠組みを本体に持つ（`packages/flutter/lib/src/widgets/localizations.dart` 114 行目の `LocalizationsDelegate`、479 行目の `Localizations`）。部品の組 B12（Calendar など、§13.1）は、月と曜日の名前と週の始まりが無いと作れない。実装は行 RC1 と LC1〜LC4 で、部品の行 B1 より前に入れる（行の分け方と順は LC1 の Grill でオーナーが決定、Issue #825）。

- **RC1:** Reactive Context（§2.13）を作る。ロケールの配り方はこれに乗る。テーマや密度も同じ仕組みに乗るので、ローカライズの行の中に埋めず、LC1 の前の行にする。
- **LC1:** ロケールの型、Reactive Context の中のシグナル、OS の言語の一覧からの解決、OS の変更での読み直し、書字の向きの値（下の「ロケール」）。
- **LC2:** CLDR の表（複数形と序数の規則、数値、日付、地域から文字体系を補う表）と、書式と解析の API（下の「書式」）。解決に、地域から文字体系を補う推定を足す（下の「解決」）。
- **LC3:** ARB から型付きのメソッドを作る生成器（下の「メッセージの辞書」）。
- **LC4:** 部品の文言と翻訳のパッケージ（下の「部品の文言」）。

生成器を CLDR の表の後にするのは、生成器が表を使うからである。`plural` と `selectordinal` の区分（`one`・`few` など）を選ぶには、CLDR の複数形と序数の規則が要る。`plural` の中の数（`#`）を出すには、ロケールの数値の書式が要る。

**前提: `InvariantGlobalization=true` は保つ（§0.1、§6.3）。** このもとでは .NET の書式は使えない。日付と時刻は固定のパターン、数値は不変カルチャの書式になり、不変カルチャのほかのカルチャは既定では作れない（.NET の `docs/design/features/globalization-invariant-mode.md`、Microsoft Learn の「Globalization config settings」の `PredefinedCulturesOnly`）。外すと、Linux では `libicu` が無いプロセスは起動時に終わる（Microsoft Learn の「Globalization and ICU」）。そこで、辞書も書式も .NET のカルチャを通さずに自前で持つ。

**ロケール（細部は LC1 の Grill でオーナーが決定、Issue #825）:**

- **値:** `XylemUI.Core` に値型 `Locale` を置く。欄は言語・文字体系・地域の 3 つである。BCP 47 のタグから作り、大文字と小文字を正規の形に揃える。言語は小文字、文字体系は先頭だけ大文字、地域は大文字にする（`ZH-hant-tw` は `zh`・`Hant`・`TW`）。変種（`ca-ES-valencia` の `valencia`）と拡張（`-u-` など）は、読めるが捨てる。変種で分かれる CLDR のロケールは、表の組に入れない（下の「書式」の「ロケールの組」）。`-u-` の拡張（数字の種類、12 時間か 24 時間か、暦）は、書式でも使わない（LC2 の Grill の 2 巡目でオーナーが決定、Issue #860）。`Locale` は 3 つの欄のままである。Flutter の `Locale` も、拡張を持たない（`engine/src/flutter/lib/ui/platform_dispatcher.dart` 2845〜2847 行目）。24 時間表示かどうかは、下の「書式のロケール」の別の値で持つ。`CultureInfo` は使わない。
- **`TextLanguage` を使わない理由:** `TextLanguage`（`src/XylemUI.Text/TextLanguage.cs` 13〜47 行目）は HarfBuzz の言語を包む値で、作る時に `hb_language_from_string` を呼ぶ。HarfBuzz が無いと作れないので、HarfBuzz を作らない所（Linux と macOS の Core のテスト）では、文字の無い木もロケールを持てなくなる（`src/XylemUI.Core/Layout/UiTree.cs` 194〜200 行目の `UiLanguage` の説明が、同じ理由で、木の中では作らないと書いている）。そこで Core の型にはせず、文字を整形する時に、`Locale` のタグから `TextLanguage` を作る。
- **Flutter との違い:** Flutter の `Locale`（Flutter 3.47.8 の `engine/src/flutter/lib/ui/platform_dispatcher.dart` 2860〜3140 行目）は、大文字と小文字を揃えない。正しい形の文字列を渡すことを使う側に求め、検査もしない（2876〜2887 行目）。廃止された言語コードと地域コードは、新しいコードに読み替える（2947・3066 行目）。
- **廃止されたコードの読み替え（LC1 の Grill の 2 ラウンド目でオーナーが決定、Issue #835）:** 廃止された言語コードと地域コードは、`Locale` を作る時に、今のコードに読み替える（`iw` は `he`、`in` は `id`、地域の `BU` は `MM`）。大文字と小文字を揃えるのと同じ所で 1 度だけ行い、元の値は残さない。そのため、`Language` の値、等しさ、`ToLanguageTag` の結果は食い違わない。読み替えないと、設定ファイルに残った `iw` が、アプリの宣言した `he` に一致しない（下の「解決」は欄ごとに比べる）。
  - Flutter は読み替えを getter で行い、元の値を欄に残す（`platform_dispatcher.dart` 2947・3066 行目。等しさは getter の値で比べるので、`Locale('he')` と `Locale('iw')` は等しい、`operator ==` の 3081〜3099 行目）。Avalonia は自前の型を持たず、.NET の `CultureInfo` に任せる。GPUI はロケールの型を持たない。XylemUI は `InvariantGlobalization=true` なので（上の前提）、`CultureInfo` には任せられない。
  - **表:** IANA の登録簿（Language Subtag Registry）で、置き換え先（Preferred-Value）を持つ項目から、ツールで作る。使うのは、廃止された言語と地域、拡張言語、古い形のまま登録されたタグ、冗長なタグ（下）の項目である（`tools/UnicodeTableGen` と同じく、生成したコードをリポジトリに置く）。表に登録簿の日付（File-Date）を書く。Flutter の表（言語 78 個、地域 6 個）は写さない。2019-02-27 の登録簿から作ったまま更新されていないからである（2950〜2951 行目のコメント）。項目の数は、LC1 の実装の PR が書く。
- **形の誤ったタグ（同じ Grill）:** `Locale.Parse` は、形の誤ったタグで `FormatException` を投げる。例外にしない `TryParse` も置き、こちらは `false` を返す。黙って `und` を返す形は採らない。壊れた設定と、意図して書いた `und` を見分けられなくなるからである。
  - **使い分け:** アプリがコードに書いたタグは `Parse` で読み、誤りは開発中に例外で見つかる。設定ファイルなど、信頼できない所から来たタグは `TryParse` で読み、失敗した時の扱いはアプリが決める。ウィンドウの host は、OS の一覧を `TryParse` で読み、読めない項目を一覧から落とす。一覧が空になった時の扱いは、今と変わらない。アプリがロケールを宣言していれば、解決が対応の一覧の最初を返し（下の「解決」）、宣言していなければ `und` になる（下の「文字の既定の言語」の「読めなければ `und`」）。
  - **`langtag` のほかの形（PR #836 でオーナーが決定）:** RFC 5646 §2.1 は、タグを 3 つの形に分ける（`Language-Tag = langtag / privateuse / grandfathered`）。
    - **私用だけのタグ（`x-foo`）:** 形の誤ったタグである。言語を持たないので、`Locale` にできない。
    - **古い形のまま登録されたタグ（grandfathered）:** `langtag` に合わない 17 個（`i-klingon`、`en-GB-oed` など）と、合う 9 個（`zh-min-nan`、`art-lojban` など）がある。登録簿に置き換え先があるものは、タグの全体を置き換え先に読み替える（`art-lojban` は `jbo`）。置き換え先が無いものは、`langtag` に合えば下の基準で読み、合わなければ形の誤ったタグである。
    - **照合するタグ（PR #848 でオーナーが決定）:** 古い形のタグと冗長なタグは、まずタグの全体で照合し、当たらなければ、拡張（`-u-…` など）と私用（`-x-…`）を除いた残りでもう一度照合する。大文字と小文字は区別しない。拡張と私用は読んで捨てるものなので、付いているかどうかで言語を変えない（`sgn-BR-u-nu-latn` も `bzs`）。除いた拡張と私用も、構文に合うかを確かめる。合わなければ形の誤ったタグである（`sgn-BR-u` は、`en-US-u` と同じく読めない。PR #859 のレビュー）。変種は除かない。古い形のタグには、変種の位置の副タグで意味が決まるものがある（`en-GB-oed`、`zh-min-nan`）。RFC の手順 2（§4.5）は、拡張の付いたタグの扱いを書いていない。
    - **冗長なタグ（redundant）:** 登録簿は、古い形のタグとは別に、副タグに分けて読めるタグを 67 個載せ、そのうち 25 個が置き換え先を持つ。古い形のタグと同じく、タグの全体を置き換え先に読み替える（LC1 の実装の Grill でオーナーが決定）。RFC の正規化の手順 2（§4.5）も、この 2 つを同じに扱う。19 個は手話のタグで（`sgn-BR` は `bzs`、`sgn-JP` は `jsl`）、読み替えないと「手話の総称・ブラジル」として読まれ、アプリの宣言した `bzs` に一致しない。
    - **拡張言語（`zh-yue` の `yue`）:** 拡張言語の置き換え先に読み替える（`zh-yue` は `yue`）。RFC は、この 2 つを同じタグとして扱うべきだと書く（§3.1.7）。読んで捨てて `zh` にする形は採らない。広東語が中国語の全体に変わり、アプリの宣言した `yue` に一致しなくなる。
      - **読み替えるのは、登録簿の前置き（Prefix）が前の言語と合う時だけである（LC1 の実装の Grill でオーナーが決定）。** 合わない時と、登録簿に無い時は、読んで捨てて前の言語を残す（`zh-min` は `zh`、`zh-abc` も `zh`）。RFC は、拡張言語を登録簿の前置きの後でだけ使うと書く（§2.2.2）。`min` は登録された拡張言語だが、前置きは `ms`（ミナンカバウ語）であり、副タグだけで表を引くと、閩語を指す古い形のタグ `zh-min`（置き換え先が無い）がミナンカバウ語になる。2 つ目と 3 つ目の拡張言語は、どの登録簿でも正しくならない（§2.2.2 の 4）ので、読んで捨てる。
    - **原文で確かめたこと:** RFC 5646 の本文（rfc-editor.org）と、IANA の登録簿（File-Date 2026-09-17）を原文で読んだ。古い形のタグの数（17 個と 9 個）、§3.1.7 の「同じタグとして扱うべき」、§2.2.9 の「形が正しい = ABNF に合う」は、上の文と一致した。登録簿の置き換え先は、言語 112、地域 6、拡張言語 258（どれも自分と同じ言語の副タグ）、古い形のタグ 21、冗長なタグ 25、文字体系 0、変種 1（`heploc`。変種は読んで捨てるので使わない）である。置き換え先の無い古い形のタグのうち、`i-default`・`i-mingo`・`i-enochian` は `langtag` に合わないので形の誤ったタグになり、`cel-gaulish` は `gaulish` を変種として捨てて `cel` になる。
  - **「形が誤っている」の基準:** BCP 47 の構文（RFC 5646 §2.1 の `langtag`）に合うかだけで決める。登録簿にあるコードかは見ない（`xx-YY` は読める）。Flutter も、登録されているかを確かめない。変種と拡張は、構文に合えば読んで捨てる。区切りは `-` だけで、`ja-JP` は形の誤ったタグである。null は `Parse` では `ArgumentNullException`、`TryParse` では `false` である。
  - 比べた 3 つでは、Flutter の `Locale` は検査をせず、壊れた値をそのまま持つ（2886〜2887 行目）。Windows の embedder は、OS の文字列を `-` で切って欄に振り分けるだけである（`engine/src/flutter/shell/platform/windows/system_utils.cc` 71〜99 行目）。Avalonia は、XAML の `ConverterCulture` のタグを `CultureInfo.GetCultureInfoByIetfLanguageTag` に渡す（`src/Avalonia.Base/Data/CultureInfoIetfLanguageTagConverter.cs` 13〜21 行目）。自分では検査せず、作れない名前の扱いは .NET に任せる。
- **配り方:** ロケールは `IReadOnlySignal<T>` として Reactive Context（§2.13）に置く。ロケールの鍵は `Localization.Locale`（`Context<IReadOnlySignal<Locale>>`、LC1 の実装の Grill でオーナーが決定、Issue #849）で、既定値を持たず、ウィンドウが根で置く（§2.13「値が無い時」）。読む側は `Localization.Locale.Use().Get()` と書く。Flutter の `Localizations.localeOf(context)` と名前の形を合わせた。ロケールを変えると、それを読んでいる所（メッセージ、書式、書字の向き、既定の言語の文字）だけが再実行される。サブツリーを `Localization.Provide`（LC2 で足す。下の「書式」の「配り方」）で包んで別の表の Signal を置けば、そこだけ、文字の言語も書式も別のロケールになる（Flutter の `Localizations.override` に当たる）。ロケールの鍵の `Provide` だけで包むと、書式は外側の表のままである。Avalonia の公式の手順（`.resx` と `x:Static`）は、カルチャを変えても表示が更新されないと自分で書いている。
- **文字の既定の言語:** 言語を指定しない文字（§2.13「`Text` の既定」）は、いちばん近くで置かれたロケールの言語で整形する（LC1 の実装の Grill でオーナーが決定、Issue #849）。画面の一部を別のロケールで包めば、その中の文字はそのロケールの言語になる。包んでいなければ、ウィンドウの解決したロケールである。ロケールが置かれていない所（ウィンドウの外）で作った文字は `und` になる。アプリがロケールを 1 つも宣言しない時は、今と同じく OS の 1 番目の言語を使う（読めなければ `und`）。ロケールが変わると、既定の言語を使っている文字は整形し直される。Flutter の `Text` も、`locale` を指定しなければローカライズのロケールを使う（`packages/flutter/lib/src/widgets/text.dart` 784 行目。既定を入れるのは `widgets/basic.dart` 6651 行目の `Localizations.maybeLocaleOf`）。
  - **整形し直す仕組み:** 文字の葉は、作る時に引いたロケールのシグナルを覚える。木は、ロケールのシグナル 1 つにつき、そのシグナルを覚えた葉の一覧と、Effect を 1 つだけ持つ（ウィンドウの根の Scope の下に、シグナルごとの Scope を作り、その中に作る）。シグナルが変わった時は、木の全部のノードの枠ではなく、その一覧の葉だけに新しい言語と向きを入れる。Flutter の `InheritedElement` と同じ形である（`.repos/flutter` の `packages/flutter/lib/src/widgets/framework.dart` 6269 行目の `_dependents`、6427 行目の `notifyClients`）。文字 1 つごとに Effect は作らない。ロケールを読むのはこの Effect なので、文字を作った Effect（一覧の行など）は、ロケールが変わっても走り直さない。葉を消すと、葉は一覧から外れる。一覧は、木の中の葉の番号の集合（`HashSet<int>`）である。外すのは一定の時間で済み、葉に一覧の中の位置を持たせない（位置の 4 バイトで、葉が 8 バイト大きくなった。§3.2「メモリ」は葉を大きくしない）。集合の項目は 1 つ 16 バイト（番号、ハッシュ、次の項目の番号、バケット）で、ハンドルの配列（16 バイト）と葉の中の位置（8 バイト）の 24 バイトより小さい。一覧の最後の葉が外れた時に、そのシグナルの Scope を捨て、Effect と言語の表の項目も一緒に消える（行 LC5、Issue #1372、オーナーが案 A を選んだ。PR #1371）。`.Language(...)` で言語を付けた葉は、ロケールが変わっても言語は変わらないが、書字の向きはロケールに従う（§4.12「書字の向き」の決定）。だから一覧に残る。決定から導いた: Issue #1372 は「`.Language(...)` を付けた時に捨てる」と書いたが、そうすると向きが従わなくなる。ウィンドウを持たない木（Core のテストなど）では、シグナルごとの Scope を文字を作った Scope の下に作り、その Scope が消える時に言語の表の項目も消す。同じロケールの下で後から作った文字は、Effect を作り直す（同じレビュー）。その時に別の Scope で作った葉が残っていれば、その葉は言語を保ち、もう整形し直さない（行 LC5 より前と同じ）。
  - **英語だけのアプリを日本語の OS で動かす時:** 今は既定の文字を `ja` で整形している。LC1 からは、英語だけを宣言したアプリでは `en` で整形する。シェーピングの `locl`（§4.1 の S8b）と、漢字のフォントの選び方（§4.5「言語」）が変わる。利用者が入れた日本語の名前のように、英語の画面に出る漢字は、日本語の字形で描かれるとは限らなくなる。日本語の字形にしたい文字には、アプリが `.Language(...)`（§2.13）で言語を付ける。
- **OS の言語:** ウィンドウの host は、OS の優先言語の一覧を全部読む。Windows は `GetUserPreferredUILanguages` で読む（`src/XylemUI.Platform.Windows/Win32UiLanguage.cs` の `ReadAll`）。読めないタグは一覧から落とす（上の「使い分け」）。ヘッドレスのアプリは OS を読まず、`HeadlessOptions.SystemLocales` の一覧を OS の一覧として使う。既定は空なので、テストは走らせる PC に依らない（アプリのロケールは、対応の一覧の最初か、宣言が無ければ `und` になる）。Flutter のテストは、決まった一覧（`en_US`・`zh_CN`）を OS の一覧として渡す（`engine/src/flutter/shell/testing/tester_main.cc` 366〜371 行目）。走らせる PC に依らない点は同じである。
- **OS の変更:** ほかの設定と同じく、ホストの窓が `WM_SETTINGCHANGE` を受けるたびに、アプリの段の OS の設定（§6.0「OS の設定」）が一覧を読み直し、変わっていたら知らせ、窓の核が解決し直す。設定の名前（`lParam`）は見ない。文字の描き方などの設定と同じ扱いである（`src/XylemUI.Platform.Windows/Win32Window.cs` 426〜427 行目のコメントと 532〜540 行目、`src/XylemUI.Platform.Windows/Win32PlatformSettings.cs` 92〜96 行目）。Flutter も、OS の一覧が変わると解決し直し、結果が変わった時だけ知らせる（`packages/flutter/lib/src/widgets/localizations.dart` 872〜888 行目の `didChangeLocales` と `_updateResolvedLocale`）。
  - **実機で確かめたこと（Windows 11 26300、2026-11-13）:** 優先言語の一覧の順を入れ替えると（`Set-WinUserLanguageList`、`ja`・`en-US` を `en-US`・`ja` に）、トップレベルのウィンドウに `WM_SETTINGCHANGE` が届く。`lParam` は "intl" で、1 回の変更につき 2 回届いた。**ただし、その時に `GetUserPreferredUILanguages` を呼んでも、一覧は起動時のままだった**（入れ替えた直後も、戻した直後も `ja-JP,en-US`）。変更が効くのは、サインインし直した後である。つまり、読み直しは、動いている間の一覧の順の変更では何も変えない。読み直すコードは残す（Windows がいつ一覧を変えるかを、文書が書いていないため）。表示の言語の切り替えは、サインアウトが要るので確かめていない。
  - **Microsoft の文書で確かめたこと:** `WM_SETTINGCHANGE` の文書（learn.microsoft.com の「WM_SETTINGCHANGE message」）は、ロケールの設定（locale settings）が変わった時に `lParam` が文字列 "intl" を指すと書く。表示の言語や優先言語の一覧を変えた時にこのメッセージが届くかは、書いていない。「User Interface Language Management」は、利用者の UI の言語を変えても、効くのはサインアウトしてサインインし直した後だと書く。そこで、一覧を変えた時にメッセージが届くか、その時に `GetUserPreferredUILanguages` が新しい一覧を返すかは、LC1 の実装で実機のテストで確かめ、結果を実装の PR に書く。
- **解決:** アプリは対応するロケールの一覧を宣言する。解決は、Flutter の `basicLocaleListResolution` の本体（`packages/flutter/lib/src/widgets/app.dart` 146〜239 行目）と同じ動きにする。6 段の優先度の一覧（同じ関数の説明の 133〜140 行目と、`supportedLocales` の説明の 972〜979 行目）は、次の 1 の空の一覧と、2 の 5 の言語だけの一致をすぐ返す条件を書いていない。
  1. OS の一覧が空なら、対応の一覧の最初を返す（153〜155 行目）。
  2. OS の一覧を先頭から順に見て、OS の言語ごとに次を試す（180〜233 行目）。
     1. 言語・文字体系・地域の 3 つが一致すれば、それを返す（183〜187 行目）。
     2. OS の言語に文字体系があり、言語・文字体系が一致すれば、それを返す（189〜195 行目）。
     3. OS の言語に地域があり、言語・地域が一致すれば、それを返す（197〜203 行目）。
     4. 前の OS の言語で言語だけの一致を見つけていれば、それを返す（207〜209 行目）。
     5. 言語だけが一致すれば、それを覚える。すぐ返すのは、OS の 1 番目の言語で、OS の 2 番目の言語が同じ言語でない時だけである（211〜222 行目）。
     6. 地域だけが一致すれば、最初に見つけたものを覚える（227〜232 行目）。
  3. 最後まで返らなければ、言語だけの一致、地域だけの一致、対応の一覧の最初の順に返す（237 行目）。
  - 対応の一覧の中で同じ条件に合うものが 2 つ以上あれば、一覧の前のものを使う（164〜169 行目）。
  - 例: OS が `fr-CA`・`fr-FR` の順で、アプリが `fr`・`fr-FR` を宣言すると、`fr-CA` の言語だけの一致 `fr` はすぐ返さず、次の `fr-FR` の 3 つの一致を返す。OS が `de-AT`・`en-US` の順で、アプリが `de-DE`・`en-US` を宣言すると、`de-AT` の言語だけの一致 `de-DE` をすぐ返す。
  - **返す値:** 対応の一覧の側のロケールを返す。Flutter は 3 つの一致の時だけ OS の側の値を返す（186 行目の `userLocale`）。3 つの一致では 3 つの欄が同じなので、値は変わらない。
  - **地域から文字体系を補う推定を入れる（CLDR のスパイク（PR #870）の後でオーナーが決定）:** LC1 では入れず、入れるかは CLDR の表（likelySubtags）の大きさを測ってから決めることにしていた（LC2 の Grill でオーナーが決定、Issue #853）。測ると、表は 7,868 件で、実行ファイルを 80,384 バイト増やす。宣言したロケールの数には依らない（`docs/benchmarks/lc2-cldr-size.md`）。推定が無いと、OS が `zh-TW` で、アプリが `zh-Hans`・`zh-Hant` の順に宣言していると `zh-Hans` が選ばれる。Flutter は、解決では推定しないが、部品の訳を選ぶ所では `zh` と地域 `TW`・`HK` から繁体字の訳を選び（`packages/flutter_localizations/lib/src/l10n/generated_material_localizations.dart` 46958〜46978 行目）、自分の道具でも `zh` と `sr` だけを決め打ちで補う（`packages/flutter_tools/lib/src/localizations/localizations_utils.dart` 67〜72 行目）。XylemUI は、決め打ちでなく CLDR の表で、すべての言語について補う。
    - **推定の手順:** UTS #35 第 1 部（CLDR 49 の版）§4.3「Likely Subtags」の Add Likely Subtags である。表を、言語・文字体系・地域、言語・文字体系、言語・地域、言語の順に引き、最初に当たった値で、空の欄（無い文字体系と地域、言語の `und`）だけを埋める。書いてある欄は変えない。どれにも当たらなければ、元のままにする（同じ節は、誤りを知らせる形の 1 つに「入力をそのまま返す」を挙げる）。同じ手順の 1 は、引く前に CLDR の LocaleID Canonicalization（別名は `cldr-core/supplemental/aliases.json`）で読み替えると書く。XylemUI は読み替えを LC1 の IANA の登録簿だけで行い、CLDR の別名では読み替えない。そのため、CLDR だけが読み替える言語は、そのまま表を引く。CLDR 49.0.0 の `aliases.json` には、サブタグ 1 つの言語の別名が 437 個あり、そのうち likelySubtags に自分のキーを持つのは 6 個（`in`・`iw`・`ji`・`jw`・`mo`・`tl`）である。`tl` のほかの 5 個は、LC1 が IANA の登録簿で先に読み替える。残りの 431 個（`sh`（CLDR では `sr-Latn`）、`cmn`、`arb`、`swh` など）はキーが無く、推定した文字体系が無い（LC1 と同じ動きになる）。`tl`（CLDR では `fil`）は自分のキーで `Latn` になり、`tl` の表は `CldrLocales.Tl` の入口（下の「書式」の「ロケールの組」）で補う。`mo` は登録簿にも置き換え先（`ro`）があり、LC1 が読み替える（`src/XylemUI.Core/Localization/LocaleSubtags.g.cs` 95 行目）。`zh-TW` は `zh-Hant-TW`、`sr-ME` は `sr-Latn-ME`、`zh` は `zh-Hans-CN`、`sr` は `sr-Cyrl-RS`、`en-AU` は表に無く `en` の `en-Latn-US` に当たって `en-Latn-AU` になる（値は spike の表で確かめた。CLDR 49.0.0）。
    - **解決のどこで使うか（Issue #880 の Grill でオーナーが決定）:** 推定した文字体系だけを、言語だけで比べる手順で使う。上の手順の 2 の 3（言語と地域）と 2 の 5（言語だけ）では、OS の言語と、推定した文字体系が同じ対応ロケールを先に探す。文字体系を見ずに探すのは、2 の 3 と 2 の 5 のどちらにも、推定した文字体系が同じロケールが無い時だけである（PR #936 でオーナーが決定）。順は、言語と地域（文字体系が同じ）、言語だけ（文字体系が同じ）、言語と地域（文字体系を見ない）、言語だけ（文字体系を見ない）である。OS が `zh-TW` で、アプリが `zh-Hans-TW`・`zh-Hant` を宣言していれば、`zh-Hant` を選ぶ。言語と地域の手順の中だけで文字体系を見る形（PR #936 の初めの形）は採らない。地域が合うというだけで `zh-Hans-TW` を返し、繁体字の訳があるのに簡体字を出す。言語だけで文字体系が同じロケールは、言語だけの一致と同じに扱う（手順の 2 の 4 と 2 の 5 のとおり、次の OS の言語が同じ言語なら保留する）。OS が `zh-TW`・`zh-HK` で、アプリが `zh-Hans-TW`・`zh-Hant`・`zh-Hant-HK` なら、`zh-Hant` を保留し、2 つ目の言語の「言語と地域（文字体系が同じ）」で `zh-Hant-HK` を返す。推定した文字体系が同じロケールが 1 つも無ければ、今のとおり文字体系を見ずに探す（`zh-Hans-TW`・`en` なら `zh-Hans-TW`）。OS の言語の文字体系を推定できない時（表に無い言語）は、LC1 の手順のままである。推定した文字体系の違うロケールを候補から外しはしない。Flutter 3.47.8 は推定をしないので、この入力では `zh-Hans-TW` になる（`basicLocaleListResolution` は言語と地域の一致を先に返す。行は読み直していない）。ICU の LocaleMatcher は読んでいない。OS が `zh-TW` だけで、アプリが `en`・`zh-Hans` を宣言していれば、今のとおり `zh-Hans` を選ぶ（繁体字の利用者には、英語より簡体字のほうが読める）。手順の 2 の 1（3 つの一致）と 2 の 2（OS の言語が文字体系を書いている時）は、書いてある欄だけで比べ、今と変わらない。地域だけの一致（2 の 6）も、OS の言語に書いてある地域だけで比べる。推定した地域は使わない。返す値は、今のとおり対応の一覧の側の値で、推定で埋めた欄は付けない。
    - **例:** OS が `zh-TW` で、アプリが `zh-Hans`・`zh-Hant` の順に宣言していると、`zh-Hans` の推定は `Hans`、`zh-Hant` は `Hant` なので、2 の 5 で `zh-Hant` を選ぶ。OS が `sr-ME`（推定は `Latn`）で、アプリが `sr`（推定は `Cyrl`）・`sr-Latn` を宣言していると、`sr-Latn` を選ぶ。推定が無いと `sr` のキリル文字になる。OS が `zh-Hant-HK` で、アプリが `zh-CN`・`zh-TW` を宣言していると、2 の 2 は書いてある文字体系で比べて当たらず、2 の 5 で推定が `Hant` の `zh-TW` を選ぶ。
    - **変わらない例:** 推定した文字体系がどれも同じなら、結果は LC1 と同じである。上の `fr-CA`・`fr-FR` の例は、`fr` も `fr-FR` も `Latn` なので、今のとおり `fr-FR` を返す。推定した文字体系を手順の 2 の 2 にも使う形は採らない。`fr-CA` が `fr-Latn-CA` になって 2 の 2 に入り、言語と文字体系の一致で `fr` をすぐ返してしまう。
    - **表の置き場所:** likelySubtags の表は 1 つで、`Localization.Resolve` が読む。ウィンドウを持つアプリは、宣言したロケールの数に依らず、いつもこの表を持つ。実行時に使うのは推定した文字体系だけである（地域は、表を作るツールがビルドの前に使う）。そこで実装の PR は、値を文字体系だけに縮めた表を、全部の値の表（80,384 バイト）と同じ方法で測り、小さければ縮めた表を入れる（Issue #880 の Grill でオーナーが決定）。測った結果、縮めた表を入れた（PR #936）。表は、文字体系を書いたキー 331 件と、言語と地域のキー 253 件のうち、文字体系がその言語だけのキーと同じ 132 件を外した 7,405 件である。外した 132 件は、どれも `und` と地域のキー（`und-FR`、`und-419` など。文字体系は `und` と同じ `Latn`）で、言語だけで引いても同じ文字体系になる。3 桁の地域のキーは `und-419` だけで、これも外れる。
- **差し替え:** アプリは解決の関数を差し替えられる（`WindowOptions.ResolveLocale`。ヘッドレスは `HeadlessOptions.ResolveLocale`）。型は LC1 のまま `Func<IReadOnlyList<Locale>, IReadOnlyList<Locale>, Locale>?` で、LC2 でも変えない。2 つ目の引数には、宣言した表（`SupportedLocales`）の `Locale` を同じ順に並べて渡す。返したロケールから表を選ぶ規則は、下の「書式」の「表の無い時」に書く。ロケールを OS によらず固定するには、決まったロケールを返す関数を渡す。アプリの中の設定で言語を切り替えるには、アプリが自分のシグナルを作り、根の関数を `Localization.Provide(自分のシグナル, …)` で包む。シグナルの値は、宣言したロケールの表（`LocaleData`、下の「書式」）である。`Localization.Provide` は、ロケールの鍵と表の鍵の 2 つを、同じシグナルから置く（LC2 で足す。鍵の片方だけを置くと、文字の言語と書式のロケールが食い違う）。ウィンドウの持つシグナルに書き込む口は足さない（LC1 の実装の Grill でオーナーが決定、Issue #849）。OS の変更とアプリの書き込みのどちらが勝つかを決めることになるからである。Flutter も、固定はアプリの部品に `locale` を渡す形で、渡した値は同じ解決を通る（`packages/flutter/lib/src/widgets/localizations.dart` 819〜821 行目。この行は調査の報告によるもので、自分では読んでいない）。
- **宣言する所:** アプリが対応するロケールの一覧は、`WindowOptions.SupportedLocales`（ヘッドレスは `HeadlessOptions.SupportedLocales`）に渡す（同じ決定）。LC2 で、一覧の要素の型を `Locale` から `LocaleData` に変える（`SupportedLocales = [CldrLocales.En, CldrLocales.Ja]`。鍵 `Localization.Data` と `Localization.Use24HourFormat`、`Localization.Provide` と一緒に、Issue #880 の Grill でオーナーが決定）。この参照が、そのロケールの表をバイナリに残す（下の「書式」の「宣言と参照」）。解決は、各要素の `Locale` で行う。
- **書字の向き:** 向きの値（`Direction`、左から右と右から左）を Core に置く。§3.2 の `LayoutStyle.Direction` と同じ型である。既定は、解決したロケールの言語コードから出す。右から左にするのは ar・fa・he・ps・sd・ur の 6 つで、Flutter の `GlobalWidgetsLocalizations` の説明（`packages/flutter_localizations/lib/src/widgets_localizations.dart` 26〜34 行目）と同じである。Flutter の生成したコード（`lib/src/l10n/generated_widgets_localizations.dart`）が右から左にするのは、そのうち sd を除く 5 つである（141・1750・2218・3954・5049 行目）。sd は、Flutter の部品が対応する言語（同じファイルの 5430 行目からの `kWidgetsSupportedLanguages`）に無い。Flutter は向きをロケールの訳の値として持つ（`localizations.dart` 171 行目の `WidgetsLocalizations.textDirection`）。レイアウトを反転する実装は行 P03b のままで、P03b はこの値を読む（§3.5）。行 P03b9 で、言語コードだけでなく文字体系も見る形に直す（[決定](https://github.com/YUKIKEDA/XylemUI/issues/2467#issuecomment-8302279879)。`sd-Deva` は左から右、`uz-Arab` は右から左になる。§3.5「どちらの向きになるか」）。

LC1 の 7 点で決まる公開の形は、次のとおりである。

```csharp
namespace XylemUI;

// ロケール（§4.11）。等しいかは 3 つの欄で比べる
public readonly struct Locale : IEquatable<Locale>
{
    public string Language { get; }   // 小文字（"ja"）。既定値（default）では "und"
    public string? Script { get; }    // 先頭だけ大文字（"Hant"）。無ければ null
    public string? Region { get; }    // 大文字（"TW"）か 3 桁の数字（"419"）。無ければ null

    // BCP 47 のタグ。大文字と小文字を揃え、廃止されたコードを読み替え、変種と拡張は読んで捨てる。
    // 形の誤ったタグは FormatException
    public static Locale Parse(string tag);
    public static bool TryParse([NotNullWhen(true)] string? tag, out Locale locale);   // 形の誤ったタグと null は false
    public string ToLanguageTag();           // "zh-Hant-TW"。3 つの欄だけ
}

// 書字の向き（§4.11）。§3.2 の LayoutStyle.Direction と同じ型
public enum Direction : byte
{
    Ltr,
    Rtl,
}

public static partial class Localization
{
    // ロケールの鍵。ウィンドウが根で置く。既定値は無い
    public static Context<IReadOnlySignal<Locale>> Locale { get; }

    // 解決。preferred は OS の一覧（優先の順）、supported はアプリの対応の一覧。
    // LC2 から、言語だけで比べる手順では、推定した文字体系が同じものを先に探す（上の「解決」）
    public static Locale Resolve(IReadOnlyList<Locale> preferred, IReadOnlyList<Locale> supported);

    // ロケールの言語コードから出す、既定の書字の向き
    public static Direction DirectionOf(Locale locale);
}
```

**メッセージの辞書（行 LC3。Issue #910 の Grill の 6 巡目と、Issue #982 の Grill の 6 巡でオーナーが決定）:**

この節の「推奨（オーナーの確認待ち）」は、行 LC3 の設計の PR が出した案で、オーナーが確かめるまで決定ではない。2026-12-05 に、オーナーが残っていた推奨をすべて決めた（[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）。「アプリが宣言したロケール」とは何かと、実装の 4 つ目が置いた形は、同じ日に PR #1044 の問い 1〜11 としてオーナーが推奨のとおりに決めた（[PR #1044 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)）。

- **差し込みの囲い（行 P03a の最後の PR）:** 差し込んだ値を、向きを分ける見えない文字で囲う。いつ囲うかは §4.2「文言に差し込む名前や数」にある
- **入力:** ARB（JSON）。ロケールごとに 1 ファイルで、メッセージごとに `@キー` の欄へ説明と差し込みの型を書く。Flutter の `gen-l10n` と同じ形式なので、ARB を読む翻訳ツールをそのまま使える。ただし、メッセージの意味は ICU MessageFormat 1 に合わせるので、`=0`・`=1`・`=2` と、`'` のエスケープでは、同じ ARB が Flutter と違う結果になる場合がある（下の「構文」。Issue #910 の Grill でオーナーが決定）。
- **生成:** `XylemUI.Generators` の Source Generator が、ビルド時に ARB を読み、メッセージごとに C# のメンバーを生成する。差し込みはメソッドの引数になる。実行時には構文を解釈しない。リフレクションも使わない（§0.1）。
- **ARB を読む所（Issue #982 の Grill でオーナーが決定）:** ARB の JSON は、生成器の中の小さな読み手で読む。依存は足さない。

**宣言とロケール:**

- **宣言（Issue #910 の Grill でオーナーが決定）:** 辞書はアセンブリの属性で宣言する（`[assembly: Messages("AppStrings", Template = "en")]`）。1 つ目の引数が生成するクラスの名前（名前空間を含めて書ける。下の「生成する API」の「名前空間」）、`Template` が雛形のロケールである。KM1a の生成器（§7 の「動作」）と同じく属性を読む。1 つのアセンブリに辞書を複数置ける。
- **ARB の置き場所（Issue #982 の Grill でオーナーが決定）:** 属性の `Directory` でフォルダを指す（`[assembly: Messages("AppStrings", Template = "en", Directory = "l10n")]`）。そのフォルダにある AdditionalFiles の `*.arb` を、その辞書の ARB とする。Flutter の `arb-dir` と同じ形である。
  - **フォルダの基準（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** `Directory` は、プロジェクトのフォルダ（`.csproj` のあるフォルダ）からの相対のパスとする。生成器は、そのフォルダを MSBuild の `build_property.ProjectDir` で読み、AdditionalFiles の絶対パスと比べる。SDK は、この値と `RootNamespace` を既定でコンパイラに見せる（.NET SDK 10.0.404 の `Sdks/Microsoft.NET.Sdk/targets/Microsoft.NET.Sdk.Analyzers.targets` 140〜141 行目の `<CompilerVisibleProperty Include="RootNamespace" />` と `<CompilerVisibleProperty Include="ProjectDir" />`。実装の 1 つ目で確かめた）ので、`CompilerVisibleProperty` は足さない。`Directory` は `/` と `\` のどちらで書いてもよく（MSBuild のパスと同じ）、`..` も書ける。AdditionalFiles のフォルダとは、Windows と macOS では大文字と小文字を区別せずに、ほかの OS では区別して比べる（NTFS と APFS は既定で大文字と小文字を区別しない。実装の 1 つ目の PR のレビューで足した）。理由: アプリが `.csproj` に書く AdditionalFiles のパスも、同じフォルダからの相対である。ほかの基準のうち、属性を書いた `.cs` のファイルのフォルダはそのファイルを動かすと、ソリューションのフォルダはプロジェクトを別のソリューションでビルドすると、指すフォルダが変わる。
  - **AdditionalFiles に入れる所（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** アプリが `.csproj` に `<AdditionalFiles Include="l10n\*.arb" />` と書く。生成器は、AdditionalFiles に入っていないファイルを読めない。パッケージの `.targets` が `*.arb` を入れる形は、アプリがどのフォルダに ARB を置くかをパッケージが知れないので採らない。
  - **辞書の ARB が無い時（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** `Directory` のフォルダに ARB が 1 つも無い時と、`Template` のロケールの ARB が無い時は、エラー（下の「診断」の XYLEM016）にする。雛形の文が無ければ、基底のメンバーの本体（下の「基底のメンバーの本体」）を書けない。
- **ARB のロケール（Issue #910 の Grill でオーナーが決定）:** `@@locale` から取り、無ければファイル名の後ろ（`app_zh_TW.arb` の `zh_TW`）から取る。`_` は `-` に直してから `Locale.Parse` と同じ規則で読む。両方あって食い違えばエラーにする。どちらも無い時もエラー（下の「診断」の XYLEM013）にする（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)。ロケールが無ければ、どのロケールの束かを決められない）。地域か文字体系を持つファイル（`app_zh_TW.arb`）には、同じ言語だけのファイル（`app_zh.arb`）が要り、無ければエラーにする。Flutter と同じ規則である。廃止されたコードの読み替え（上の「廃止されたコードの読み替え」。`iw` は `he`）は、ARB のロケールにも効く。
  - **生成器の中でタグを読む（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 生成器（`XylemUI.Generators`）は netstandard2.0 で、Core を参照しないので、`Locale.Parse` を呼べない。そこで、`tools/LanguageSubtagGen` が、Core の `LocaleSubtags.g.cs` を書くのと同じ IANA の登録簿から、廃止されたコードの読み替えの表を `XylemUI.Generators` にも書く。タグの形の確かめ（`Locale.Parse` が受ける形）は、生成器が自分で持つ。2 つが Core と食い違わないことは、生成器のテストで、同じタグを Core の `Locale.Parse` と生成器の両方に読ませて比べて確かめる。下の「区分の一覧」を `tools/CldrTableGen` が生成器にも書くのと同じ形である。
  - **1 つの辞書に同じロケールの ARB が 2 つある時（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** エラー（下の「診断」の XYLEM014）にする。`app_ja.arb` と `@@locale` が `ja` の別のファイルが両方あれば、どちらの文を取るかを決める規則が無い。2 つのファイルを 1 つのロケールに合わせる形は、同じ鍵が両方にある時に、どちらかを黙って捨てることになる。
- **ARB のロケールと `CldrLocales`（Issue #982 の Grill でオーナーが決定）:** ARB のロケールは、LC2 と同じ解決で `CldrLocales` のロケールに当てる。`tools/CldrTableGen` は、複数形の区分（下の「診断」の「区分の一覧」）と一緒に、CLDR のロケールの組と、文字体系を補う表（likelySubtags。上の「推定の手順」）も `XylemUI.Generators` に書く。生成器はこの表で、`Localization.Resolve` と同じ手順で当てる。`zh_TW` は `CldrLocales.ZhHant` になる。当てられなければ「CLDR に無いロケール」の警告にする。
- **独自の属性（Issue #910 の Grill でオーナーが決定）:** わざと英語に落とすメッセージは、その言語の ARB に `"@@x-xylem-untranslated": ["key", ...]` と書く。下の「翻訳漏れ」の警告から外れる。ARB の仕様は、独自の大域の属性を `@@x-` で書くことを認める（仕様の例は `@@x-version`。Issue #982 の Grill で確かめた）。翻訳のパッケージは、`MessageTranslations` の `MissingKeysAreUntranslated` で、一覧を書かずにファイルに無い鍵をすべて未翻訳とする形も選べる（下の「部品の文言」の「未翻訳の一覧を求める」）。値が文字列の配列でなければ、ARB を読めない誤り（下の「診断」の XYLEM012）にする（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)。黙って捨てると、挙げたつもりの鍵が翻訳漏れの警告になり、理由が分からない）。
- **対応するロケールの一覧（Issue #982 の Grill でオーナーが決定）:** 生成器は、辞書の ARB のロケールから、対応するロケールの一覧 `AppStrings.SupportedLocales`（`CldrLocales.X` の並び）を生成する。アプリはこれを `WindowOptions.SupportedLocales`（上の「宣言する所」）に渡す。Flutter の `AppLocalizations.supportedLocales` と同じ形である。生成器が警告にするのは、ARB にあって CLDR の表の組（下の「ロケールの組」）に当てられないロケール（上の「ARB のロケールと `CldrLocales`」）だけである。Issue #910 で決めた「`SupportedLocales` に並べた `LocaleData` と食い違えば警告する」は、この決定で改めた。

**構文（Issue #910 の Grill でオーナーが決定）:**

ICU MessageFormat 1 の範囲で、意味も ICU に合わせる。名前付きの差し込み（`{name}`）、`plural`、`select`、`selectordinal` を持つ。Flutter の範囲（`packages/flutter_tools/lib/src/localizations/message_parser.dart` 19〜20 行目の `plural` と `select`）に、序数の `selectordinal` を足した。CLDR が序数の規則も持ち、複数形と同じ表から出せるためである。細部は、ICU User Guide の「Formatting Messages」（https://unicode-org.github.io/icu/userguide/format_parse/messages/ ）と、そこが構文の正本とする ICU4J の API の文書（ICU4J 79 の `PluralFormat`、`MessageFormat`、`MessagePattern`、`MessagePattern.ApostropheMode`。https://unicode-org.github.io/icu-docs/apidoc/released/icu4j/com/ibm/icu/text/ の下）を読んで決めた。User Guide の頁は `#` と `offset:` の意味と、`=N` と区分のどちらを先に見るかを書いていない。そこで、この 3 つは `PluralFormat` の文書から引く。

- **`=N`:** 任意の数を書ける。区分より先に、値と完全に一致するかで見る。`PluralFormat` の文書は "When formatting, the input number is first matched against the explicitValue clauses." と書き、続けて "If there is no exact-number match, then a keyword is selected by calling the `PluralRules` with the input number minus the offset." と書く。構文は `explicitValue = '=' number  // adjacent, no white space in between` である。Flutter は `=0`・`=1`・`=2` だけを受け、区分の `zero`・`one`・`two` に読み替える（同じフォルダの `gen_l10n.dart` 249〜259 行目）。この形は採らない（Issue #910 の Grill でオーナーが決定）。
- **`offset:n`:** 受ける。構文は `pluralStyle = [offsetValue] (selector '{' message '}')+`、`offsetValue = "offset:" number` である。区分は、値から `n` を引いた数で選ぶ（上の引用の "minus the offset"）。`n` は `long` に入る整数である（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)。下の「実装の 2 つ目の問いへの答え」）。`=N` は、引く前の値と比べる。上の引用は、`=N` との照合を "the input number" とし、引くのは区分を選ぶ時だけと書く。
- **`#`:** `plural` と `selectordinal` の文の中の `#` は、値から `offset:` の数を引いた数に置き換わる。`PluralFormat` の文書は "An unquoted pound sign (`#`) in the selected sub-message itself (i.e., outside of arguments nested in the sub-message) is replaced by the input number minus the offset." と書く。数はロケールの小数の書式（`LocaleData.DecimalFormat`、下の「確保する所」）で出す。同じ文書は "The number-minus-offset value is formatted using a `NumberFormat` for the `PluralFormat`'s locale." と書く。`plural` の中で差し込みとして書いた `{count}` は、引く前の値を出す。同じ文書は "That argument is formatting without subtracting the offset!" と書く。
  - **入れ子の `select` の中の `#`:** 置き換えず、`#` の文字のまま出す。上の引用の "outside of arguments nested in the sub-message" のとおりである。`MessagePattern` の文書も "The REPLACE_NUMBER Part can occur only in an immediate sub-message of the pluralStyle." と書く。`plural` の中に `select` を入れた文で数を出すには、`#` でなく `{count}` を書く。User Guide は、`select` を外に置き、`plural` を中に入れる形を勧める（"and nest the plural arguments (hopefully at most one) inside."）。
  - **書式を書かない差し込み:** `plural` の値を `{count}` と書き、ARB の `format` を書かなければ、`#` と同じロケールの小数の書式で出す。
  - **`decimal` の値の区分（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** `plural` の値が `decimal` の時、区分は、値から `offset:` の数を引いた数を `#` の書式（`LocaleData.DecimalFormat`）の `Round` に通した数で選ぶ。下の「複数形」の「数の渡し方」の「書式で桁を決めた数は、その書式の `Round` を通してから渡す」を、`#` に当てたものである。`DecimalFormat` はロケールのパターンの桁で出す（`en` の `#,##0.###` は小数 3 桁まで、最後の桁で偶数に丸める）ので、`en` の `1.2345m` は `1.234` と出る。丸める前の値で選ぶと、出した数と区分が食い違いうる。`=N` は、上の「`=N`」のとおり、引く前の値と数として比べ（`1.0m` は `=1` に当たる）、見える桁は見ない。ICU の `PluralFormat` が書式にした数で区分を選ぶかは、ICU のコードを読んでいないので、実装の 2 つ目の前に読む。
- **書式の指定（Issue #982 の Grill でオーナーが決定）:** 数値と日付の差し込みの書式は、ARB の `@キー` の `placeholders` に書く Flutter のメタデータ（`format` と `optionalParameters`）だけで決める（下の「数値の書式」と「日付の書式」）。文の中に ICU の書式を書く形（`{n, number, percent}`、`{d, date, short}`）はエラーにする。`plural`・`select`・`selectordinal` のほかの語（`choice`、`number`、`date`、`time`、`spellout`、`ordinal`、`duration` など）は、どれも未知の語としてエラーにする（Issue #910 の Grill でオーナーが決定）。ICU の `MessageFormat` の文書も "The `choice` argument type is deprecated." と書く。
- **エスケープ（Issue #982 の Grill でオーナーが決定）:** ICU の標準の規則（`MessagePattern.ApostropheMode` の `DOUBLE_OPTIONAL`）にする。1 つの `'` が引用を始めるのは、`{`・`}` の前と、`plural`・`selectordinal` のすぐ中の `#` の前だけである。
  - **`''`:** いつも 1 つの `'` になる。引用の中でも外でも同じである。`ApostropheMode` の文書は "A pair of adjacent apostrophes always results in a single apostrophe in the output." と書く。
  - **引用が始まる所:** 1 つの `'` は、すぐ後ろが構文の文字の時だけ引用を始める。`DOUBLE_OPTIONAL` の文書は、その文字を "a curly brace {}"、"a pipe symbol | if inside a choice format"、"a pound symbol # if inside a plural format" と挙げる。User Guide は "an ASCII apostrophe only starts quoted text if it immediately precedes a character that requires quoting" と書き、入れ子の文でも外と同じに働くと書く。XylemUI は `choice` を受けないので、`'|` は引用を始めない。`'#` が引用を始めるのは、`plural` と `selectordinal` のすぐ中の文だけである（`MessageFormat` の文書の "plus the '#' sign in a messageText immediately inside a pluralStyle"）。入れ子の `select` の中では `#` は構文の文字でないので、`'#` は `'` と `#` の 2 文字になる。
  - **ほかの `'`:** 文字の `'` のままである（`don't` は `don't`）。引用は次の 1 つの `'` で終わる（`'{name}'` は `{name}` の文字）。
  - **縦棒の前の `'`:** ただの文字である。XylemUI は `choice` を受けないためである。Issue #910 の決定の「`'` は `{`・`}`・`#`・縦棒の前でだけ引用を始める」は、この決定で改めた（Issue #982 の Grill でオーナーが決定）。
  - **閉じない引用:** 引用を始めた `'`（`'{` と、`plural`・`selectordinal` のすぐ中の `'#`）の後ろに `'` が無い文は、書き間違いとしてビルドのエラーにする。ICU は文の終わりまでを引用と読むが、この形は採らない（Issue #982 の Grill でオーナーが決定）。
  - **対の無い `}`:** 引用の外で、どの差し込みも閉じない `}`（`a } b`）は、構文の誤り（XYLEM018）にする。ICU の `MessagePattern` は文の最上位の `}` を文字として読むが、上の「診断」の「括弧の対」の誤りとして扱う。`}` の文字を書くには `'}'` と書く。

**差し込みの型（Issue #910 の Grill でオーナーが決定）:**

- **型の名前:** ARB の `type` は、Dart の名前と C# の名前の両方を、次の対応表で受ける。表に無い名前はエラーにする（対応表は Issue #982 の Grill でオーナーが決定）。

  | ARB の `type` | C# の型 |
  | --- | --- |
  | Dart の `int`、C# の `int`・`long` | `long` |
  | `double` | `double` |
  | Dart の `num`、C# の `decimal` | `decimal` |
  | `String`、`string` | `string` |
  | `DateTime`（Dart と C#） | `DateTime` |
  | `DateOnly` | `DateOnly` |
  | `TimeOnly` | `TimeOnly` |
  | `DateTimeOffset` | `DateTimeOffset` |
  | `Element`（行 B5 の設計の 3 つ目の PR #1352 の問い 2 で決定。下の「要素の差し込み」） | 書き手の版は `Element`、文字列の版は `string` |

  Dart の `num` は `double` も取るが、生成するメソッドの引数は `decimal` なので、アプリの書き手は `double` の値をそのまま渡せない。C# に `double` から `decimal` への暗黙の変換は無く、明示の変換は `NaN`・無限大・`decimal` の範囲の外の値で `OverflowException` を投げる。`double` の値を渡すなら、ARB の `type` を `double` にする。

  **C# の `int` も `long` にする（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 表の 1 行目は、C# の `int` と書いた差し込みも `long` の引数にする。書いた名前と違う型になるが、この形を保つ。C# は `int` から `long` へ暗黙に変換するので、呼ぶ側は `int` の値をそのまま渡せる。区分を選ぶ `PluralRules.Select` と `SelectOrdinal` も `long` で受ける（下の「`plural` と `selectordinal`」）ので、`int` の引数にしても、中で `long` に広げるだけで、呼ぶ側に得が無い。一方で、同じ ARB を `int` と `long` の 2 つの型で読めると、雛形と訳で `type` を書き分けた時に、XYLEM021（型の食い違い）にするかを決める規則が要る。1 つの型に読めば、その規則は要らない。

- **`plural` と `selectordinal`:** `plural` を動かせるのは、整数の型と `decimal` である。`selectordinal` は整数の型だけである（Issue #982 の Grill でオーナーが決定）。`decimal` を受けるのは、見える小数の桁を保つためである。英語の `1` と `1.0` は区分が違う（下の「複数形」の「数の渡し方」）。区分は、`PluralRules.Select` と `SelectOrdinal`（下の「複数形」）で選ぶ。`SelectOrdinal` は `long` だけを受ける。Flutter は `plural` に `num` と `int` を受ける（`gen_l10n_types.dart` 591〜596 行目）。
- **型を書かない差し込み:** `plural` に使えば `long`、`select` に使えば `string` と推す。ほかはエラーにする。`object` は箱に入れるので使わない。Flutter は、型の無い差し込みを `plural` なら `num`、`select` なら `String`、ほかは `Object` にする（同じファイルの 591〜612 行目）。
- **テンプレートの差し込みを使わない訳:** 許す。
  - **許す所とエラーの境目（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 下の「診断」の「差し込みの名前か型がロケールの間で食い違う時」のエラー（XYLEM021）は、次の 3 つとする。訳が、雛形に無い名前の差し込みを使う時。訳の ARB が `@キー` に型を書き、雛形の型と違う時。同じ名前の差し込みを、雛形と訳で違う使い方（雛形で `plural`、訳で `select`）にする時。訳が雛形の差し込みを使わない時と、訳の ARB が `@キー` を書かない時は許す。理由: 生成するメソッドの引数は雛形から作るので、雛形に無い差し込みは訳のメソッドに渡せない。型と使い方が違えば、引数の型が 1 つに決まらない。`@キー` を書かない訳の差し込みは、雛形の型で読む。
- **書式を書かない数の差し込み（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** `plural` の外で、数の型の差し込みを `format` なしで書いた時（`{n}`）も、`plural` の値の `{count}`（上の「書式を書かない差し込み」）と同じく、ロケールの小数の書式（`LocaleData.DecimalFormat`）で出す。上の「書式を書かない差し込み」は `plural` の値だけを書いていた。理由: ロケールの既定の数字（下の「既定の数字」。アラビア語はアラビア・インド数字）と桁区切りが、同じ文の `#` と揃う。.NET の `ToString()` は `InvariantGlobalization` のもとでロケールを見ない（§0.1）。
- **要素の差し込み（行 B5 の設計の 3 つ目の PR #1352 の問い 2・3 で決定。2026-12-13 にオーナーが推奨のとおりに決めた、https://github.com/YUKIKEDA/XylemUI/pull/1352#issuecomment-7668842122 ）:** 文の中の差し込みの位置に、文字でなく部品（要素）を置く。行 B5 の PagerControl の「Page [欄] of N」（§13.1「PagerControl」、Q24）のためである。ARB の `type` に `Element` を書いた差し込みは、書き手の版では `global::XylemUI.Element` の引数になり、生成した本体はその位置で `writer.Inline(element)`（§4.8 のインラインの要素、行 T13。`NodeTextWriter.cs` 245 行目）を呼ぶ。文字列の版では、同じ差し込みは `string` の引数になり、その文字列を差し込む（部品が文全体を文字列で要る時に使う。PagerControl の欄の a11y の名前は文でなく変わらない「Page」で、行 B5 の設計の 3 つ目の PR #1352 の問い 10 で決定）。訳の語順は、ほかの差し込みと同じく訳の文の順で書くので、日本語の「{page} / {count} ページ」も、欄を先に置いて書ける。実行時に構文を解釈しないこと（上の「生成」）は変わらない
  - 使える所: 文の最上位にだけ書け、各ロケールの訳にちょうど 1 回出る。`plural`・`select`・`selectordinal` の中に書いた時、訳に無い時、2 回以上ある時は、エラー（下の「診断」の XYLEM031）にする。§4.8 の `Inline` は同じ要素を 1 回の書きで 2 度置くと `InvalidOperationException` を投げ、訳が落とした時は部品（PagerControl の欄）が画面から消えるので、ビルドで止める。上の「テンプレートの差し込みを使わない訳」を許す規則の例外である
  - 比べた実装は、どれも文を差し込みの位置で分けない。WinUI 3f2cbed9 の PagerControl は「Page」と「of」を別の鍵の前後の文にし（`controls/dev/PagerControl/PagerControl.xaml` 149〜157 行目、`PagerControl.cpp` 88〜95 行目、`Strings/en-us/Resources.resw` 136〜138・144〜146 行目）、日本語の訳は語順を変えられず「of」を「/」にする（`Strings/ja-JP/Resources.resw` 145 行目）。総数が分からない時は後ろの文と総数を隠す（`PagerControl.xaml` 136〜140 行目）。Flutter 3.47.8 は、時刻の欄の並びを、ロケールのパターンから作った列挙 `TimeOfDayFormat`（`material/time.dart` 208 行目）で部品が切り替え（`material/time_picker.dart` 280〜293 行目）、`PaginatedDataTable` の「1–10 of 100」は 1 つの文字列にし、欄（行の数の選択）は前の文「Rows per page:」の後ろに固定の順で置く（`material/paginated_data_table.dart` 527・545〜552 行目）。Avalonia 12.1.4 と Fluent v9 には、文の中に部品を置く仕組みが無い（Avalonia は `Avalonia.Controls/Converters/StringFormatConverter.cs` 21 行目の `string.Format` で 1 つの文字列にする）
  - 退けた形: 実行時に文を部分（文字と差し込みの番号）の並びにして返し、部品が文字の葉と欄を Row に並べる形は、文字の葉が分かれて行の折り返しと選択が文の途中で切れ、部分の並びを持つ型が要る。WinUI の前後の 2 つの鍵の形は Q24 で退けた

**数値の書式（Issue #982 の Grill でオーナーが決定）:**

差し込みの型が数で、`format` を書いた時は、その名前で `NumberFormatter`（下の「数値」）を作る。Flutter が受ける名前は 11 個である（Flutter 3.47.8 の `packages/flutter_tools/lib/src/localizations/gen_l10n_types.dart` 93〜105 行目の `_validNumberFormats`）。`optionalParameters` を受けるのはそのうち 8 個である（同じファイルの 119〜128 行目）。各名前の引数（`decimalDigits`、`name`、`symbol`、`customPattern`）は、`intl` の `NumberFormat` の引数である。下の表の「引数」の列は、実装の 3 つ目が、`intl` 0.20.3（dart-lang/i18n の `intl-v0.20.3` のタグの `pkgs/intl`）の `lib/src/intl/number_format.dart` と `number_format_parser.dart` を読んで確かめた。`decimalPatternDigits` と `decimalPercentPattern` は `decimalDigits` だけを取り（`number_format.dart` 215〜236 行目）、`currency` は `name`・`symbol`・`decimalDigits`・`customPattern`（306〜319 行目）、`simpleCurrency` は `name`・`decimalDigits`（344〜357 行目）を取る。`decimalDigits` は、小数の最小と最大の桁を両方その数にする（`number_format_parser.dart` 158〜161 行目）。書かなければ、通貨は通貨の桁、ほかはパターンの桁である（同じファイル 155〜157 行目）。表に無かった引数が 1 つあった。`compact` と `compactLong` は `explicitSign`（正の数にも `+` を付ける）を取る（`number_format.dart` 452〜471 行目）。`NumberFormatter` に符号を付ける口が無いので、`symbol`・`customPattern` と同じくエラーにした（2026-12-05 にオーナーが決定、PR #1032 の問い 5。下の「実装の 3 つ目が置いた形」）。

| Flutter の `format` | XylemUI | 引数 |
| --- | --- | --- |
| `decimalPattern` | `NumberFormatter.Decimal(locale)` | なし |
| `decimalPatternDigits` | `NumberFormatter.Decimal(locale, options)` | `decimalDigits` を `MinimumFractionDigits` と `MaximumFractionDigits` にする |
| `percentPattern` | `NumberFormatter.Percent(locale)` | なし |
| `decimalPercentPattern` | `NumberFormatter.Percent(locale, options)` | `decimalDigits` を同じく 2 つの桁にする |
| `currency` | `NumberFormatter.Currency(locale, isoCode, options)` | `name` を `isoCode`、`decimalDigits` を 2 つの桁にする。`symbol` と `customPattern` はエラー |
| `simpleCurrency` | `NumberFormatter.Currency(locale, isoCode, options)` に `NarrowCurrencySymbol = true` を渡す | `name`、`decimalDigits` |
| `compact` | `NumberFormatter.Compact(locale, CompactStyle.Short)` | なし。`explicitSign` はエラー（オーナーが決定、PR #1032 の問い 5） |
| `compactLong` | `NumberFormatter.Compact(locale, CompactStyle.Long)` | なし。`explicitSign` はエラー（オーナーが決定、PR #1032 の問い 5） |
| `compactCurrency` | エラー（XylemUI に対応する書式が無い） | |
| `compactSimpleCurrency` | エラー（同じ） | |
| `scientificPattern` | エラー（同じ） | |

`NumberFormatter` に対応の無い書式（`compactCurrency`・`compactSimpleCurrency`・`scientificPattern` と、`currency` の `symbol`・`customPattern`）は、名前を挙げてビルドのエラーにする。黙ってほかの書式に落とさない。要ると分かったら、ロードマップの名前のある行で足す。`simpleCurrency` は、`Currency` の狭い記号に当てる（どちらも Issue #982 の Grill でオーナーが決定）。

- **`name` の無い通貨（Issue #982 の Grill の 6 巡目でオーナーが決定）:** `currency` と `simpleCurrency` で `name` を書かない差し込みは、エラー（下の「診断」の XYLEM022）にする。`intl` はロケールの既定の通貨を使うが、XylemUI の表はロケールの既定の通貨を持たない。黙ってほかの通貨に落とすと、利用者に違う通貨が出る。
- **表に無い `optionalParameters` の名前（同じ決定）:** エラー（XYLEM022）にする。書き間違い（`decimalDigit`）を黙って捨てると、書いた桁が効かない。

**日付の書式（Issue #982 の Grill でオーナーが決定）:**

差し込みの型が日付か時刻で、`format` を書いた時は、`DateFormatter.FromSkeleton`（下の「日付と時刻」）で作る。受ける名前は Flutter の 41 個（`gen_l10n_types.dart` 31〜73 行目の `validDateFormats`）で、下の「日付と時刻」の「スケルトン」と同じである。

- **`+` の連結（Issue #982 の Grill でオーナーが決定）:** Flutter と同じく、`format` に `+` でつないだ名前（`yMd+jm`。同じファイルの 75 行目の `_dateFormatPartsDelimiter` と 258〜260 行目）を受け、`DateFormatter.FromSkeletons` に当てる。ただし、受けるのは日付のスケルトン 1 つ、`+`、時刻のスケルトン 1 つの形だけで、Flutter のようにいくつもはつながない（2026-12-05 にオーナーが決定、PR #1032 の問い 3。下の「実装の 3 つ目が置いた形」の「`+` でつなぐ名前」）。
- **12 時間と 24 時間（同じ決定）:** `j` を含むスケルトン（`jm` など）の 12 時間と 24 時間は、窓の `Localization.Use24HourFormat` から取る。
- **`isCustomDateFormat`（同じ決定）:** Flutter の `isCustomDateFormat`（同じファイルの 238 行目。任意のパターンを書く）はエラーにする。
- **`format` の無い日付（Issue #982 の Grill の 6 巡目でオーナーが決定）:** 型が日付か時刻（`DateTime`・`DateOnly`・`TimeOnly`・`DateTimeOffset`）で `format` を書かない差し込みは、エラー（下の「診断」の XYLEM022）にする。Flutter も日付の書式を要るものとする（同じファイルの 566〜569 行目）。既定のスケルトンを黙って選ぶと、選んだスケルトンに無い欄（`yMd` なら時刻）が消える。

**生成する API:**

- **クラスの形（Issue #982 の Grill でオーナーが決定）:** Flutter と同じ形にする。抽象の基底クラス（属性の名前。例えば `AppStrings`）に、引数の無い文を `virtual` のプロパティ、引数のある文を `virtual` のメソッドとして置き、ロケールごとに子クラスを生成する。地域や文字体系のロケールの子クラスは、言語のロケールの子クラスを継ぐ（`zh-Hant` は `zh` を継ぐ。下の「子クラスの継ぎ方」）。行 LC4 の部品の文言の上書き（下の「部品の文言」の「差し替え」）は、この基底を継いで行う。Flutter の生成したコードの形は、`packages/flutter_tools/lib/src/localizations/gen_l10n_templates.dart` で確かめた（Issue #982 の Grill）。
- **不変のオブジェクトと `Use()`（Issue #910 の Grill でオーナーが決定）:** オブジェクトは不変である。`AppStrings.Use()` が、解決したロケールのオブジェクトをシグナルで返す（Flutter の `AppLocalizations.of(context)` に当たる）。差し込みのあるメッセージには、`ref NodeTextWriter` に書く版も生成する（§2.13。フレームの経路で文字列を作らないため）。
  - **1 つのオブジェクトが持つもの（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)。Issue #910 の決定の「解決したロケールのオブジェクト」の読み方）:** オブジェクトは、束（ARB のロケールの子クラス）ごとでなく、表の鍵（`Localization.Data`）の表（`LocaleData`）ごとに 1 つとする。オブジェクトは、子クラスの文と、その表の書式（`LocaleData.DecimalFormat` と、差し込みの `format` から作る書式のオブジェクト）を持つ。理由: 書式は解決したロケールの表で出す（下の「書式のロケール」。LC2 の Grill でオーナーが決定）。ARB が `zh` だけの辞書で `zh-Hant-HK` の表が解決した時、文は `zh` の束から取り、`#` と数値と日付は `zh-Hant-HK` の表で書く。束ごとのオブジェクトでは、`zh` の束のオブジェクトが 1 つの表の書式しか持てず、`zh-Hant-HK` と `zh-Hans` の表で同じ書式になる。行 LC4 で鍵に渡すもの（下の「部品の文言」の「差し替え」の「鍵に渡すもの」）も、この読み方で決まる。
  - **オブジェクトの持ち方（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 表の `LocaleData` を鍵にした `ConditionalWeakTable` に持ち、同じ表には同じオブジェクトを返す。`Use()` のシグナルも、表の鍵のシグナルごとに 1 つを `ConditionalWeakTable` に持つ。`Localization.Provide` が表のシグナルごとにロケールのシグナルを 1 つ持つ形（下の「ロケールのシグナルは表のシグナルごとに 1 つ」）と同じである。表は等しさを参照で比べる（下の「表の等しさ」）ので、同じ表のオブジェクトを作り直すことはない。行 LC3 の設計の PR の計測（下の「決める前に測ること」の 1 と 2）の手書きの辞書も、この形である。
  - **24 時間表示の届け方（2026-12-05 にオーナーが決定、PR #1032 のレビューの後に残った 5 つの問い、[Issue #982 の記録](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431001144)）:** `j` を含むスケルトンの差し込み（下の「日付の書式」の「12 時間と 24 時間」）を持つ辞書では、`Use()` の `Computed` が表の鍵と 24 時間表示の鍵（`Localization.Use24HourFormat`）の 2 つを読み、オブジェクトを（表、24 時間表示）の組ごとに 1 つ持つ。書式のオブジェクトは、作った後に 24 時間表示を変えられない（`DateFormatter.FromSkeleton` の引数で決まる）ので、24 時間表示が変われば別のオブジェクトにする。下の「確保する所」の「作るのは、部品を作る時と、ロケールか 24 時間表示のシグナルが変わった時だけ」と同じである。`j` のスケルトンを持たない辞書は 24 時間表示の鍵を読まず、24 時間表示が変わっても読む所は走り直さない。どちらの辞書かは、生成器が ARB から知っている。実装の 3 つ目がこの形を入れた（下の「実装の 3 つ目が置いた形」の「24 時間表示の口」）。そのうち、`j` を持つ辞書の基底のコンストラクターが 24 時間表示も受けること、`protected bool Use24HourFormat`、`Use24HourFormat` という鍵をどの辞書でも XYLEM017 にすることは、2026-12-05 にオーナーが決定した（PR #1032 の問い 8）。オブジェクトを（表、24 時間表示）の組ごとに持つ届け方そのものも、2026-12-05 にオーナーが決定した（この項の見出しの記録）。
- **名前（Issue #982 の Grill でオーナーが決定）:** ARB の鍵は PascalCase にしてメンバーの名前にする（`itemCount` は `ItemCount`）。変えた名前がぶつかれば（`itemCount` と `ItemCount`）エラーにする。
  - **名前にできない鍵（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** PascalCase にしても C# の識別子にならない鍵（`1st`、`a-b`）と、生成するメンバー（`Use`、`SupportedLocales`、`UntranslatedFor`、`Override`）か辞書のクラス（`AppStrings`。C# はメンバーにクラスと同じ名前を許さない、CS0542）と同じ名前になる鍵は、どちらもエラー（下の「診断」の XYLEM017）にする。C# のキーワードはどれも小文字で始まるので、PascalCase にした名前はキーワードにならない（`class` は `Class`）。生成するメンバーと同じ名前を許すと、どちらかを隠すか、別の名前に変えることになり、ARB の鍵から名前が読めなくなる。
- **辞書に無いロケール（Issue #910 の Grill でオーナーが決定し、Issue #982 の Grill で保った）:** 投げずに雛形のロケールに落とす。Flutter の `lookupAppLocalizations` は `FlutterError` を投げるが、XylemUI は投げない。
- **束を探す順（Issue #910 の Grill でオーナーが決定）:** 解決したロケールに likelySubtags で文字体系を補い（上の「推定の手順」）、そのロケールから、地域、文字体系、言語、雛形の順に束を探す。
  - **文字体系を補う口（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 補うのは生成したコード（アプリのアセンブリ）だが、Core の文字体系の推定（`src/XylemUI.Core/Localization/LikelyScripts.cs` の `LikelyScripts.Infer`）は `internal` である。そこで、Core に公開の口を足す（例えば、文字体系を補った `Locale` を返す `Locale.WithLikelyScript()`）。生成器が束ごとに探す表を前もって書く形は採らない。表の鍵の `Locale` は、解決したロケール（OS の `zh-TW` のような、文字体系を持たないタグ）になりうる（下の「表のタグ」）ので、どのタグが来るかは生成器から見えず、実行時に補う口がやはり要る。表は Core にすでにあり（上の「費用」の文字体系だけの likelySubtags、39,146 バイト）、公開の口は表を増やさない。
- **基底のメンバーの本体（Issue #982 の Grill でオーナーが決定）:** 基底の `virtual` のメンバーは、雛形の言語（`Template`）の文を返す。ロケールごとの子クラスは、訳した文だけを上書きする。訳し漏れたメッセージは、上書きが無いので、継いだ言語の訳、それも無ければ雛形の文になる（下の「翻訳漏れ」と合う）。行 LC4 のアプリは、部品の文言の一部だけを上書きできる。Flutter の基底は本体の無い抽象のメンバーだが、LC4 の上書きのためにこの形にする。
- **子クラスの継ぎ方（Issue #982 の Grill でオーナーが決定）:** 地域や文字体系のロケール（`zh-Hant`・`pt-PT`）の子クラスは、言語のロケール（`zh`・`pt`）の子クラスを継ぎ、そのロケールにある文だけを上書きする。言語のロケールの子クラスは基底を継ぐ。訳し漏れは、言語の訳、雛形の文の順に落ち、上の「束を探す順」の地域・文字体系・言語・雛形と同じになる。どの子クラスも `sealed` にしない。行 LC4 の上書きのクラスが、ロケールのクラスを継ぐためである（下の「子クラスの名前」の「公開」）。前は、継がれないロケールの子クラスだけを `sealed` にしていた。Flutter 3.47.8 の gen-l10n も、地域や文字体系の子クラスが言語のクラスを継ぐ（`packages/flutter_tools/lib/src/localizations/gen_l10n_templates.dart` の `subclassTemplate` の `extends @(baseLanguageClassName)`、`gen_l10n.dart` 1065〜1085 行目）。
- **雛形のロケールの子クラス（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 基底は `abstract`（上の「クラスの形」）なので、`Use()` が雛形のロケールと辞書に無いロケールに返すオブジェクトには、具象のクラスが要る。生成器は、雛形のロケールにも子クラス（`AppStringsEn`）を書く。雛形の文は基底の本体にあるので、この子クラスは何も上書きしない。雛形の言語の地域や文字体系の ARB（`app_en_GB.arb`）があれば、その子クラスがこれを継ぐ（上の「子クラスの継ぎ方」）。ほかの子クラスと同じく公開する（下の「子クラスの名前」の「公開」）。`app_en_GB.arb` の公開の子クラスは、C# では公開でない基底を継げない（CS0060）。行 LC3 の設計の PR が、下の公開の形の例をコンパイルして見つけた穴である。
- **基底のコンストラクター（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 基底は `protected AppStrings(LocaleData tables)` で、オブジェクトを作る表を受け、`protected LocaleData Tables { get; }` で子クラスと行 LC4 の上書きのクラスに見せる。`j` を含む書式を持つ辞書だけは、コンストラクターが `protected AppStrings(LocaleData tables, bool use24HourFormat)` になり、`protected bool Use24HourFormat { get; }` も見せる（2026-12-05 にオーナーが決定、PR #1032 の問い 8。下の「実装の 3 つ目が置いた形」の「24 時間表示の口」）。オブジェクトは表ごとなので（上の「1 つのオブジェクトが持つもの」）、`#` と数値と日付を書く表は、作る時に決まる。これも、公開の形の例のコンパイルで見つけた。
- **名前空間（Issue #982 の Grill の 6 巡目でオーナーが決定）:** 属性の 1 つ目の引数に名前空間を含めて書ける（`[assembly: Messages("MyApp.Strings.AppStrings", ...)]`）。最後の `.` の前が名前空間、後ろがクラスの名前である。含めない時は、プロジェクトの `RootNamespace` にする。生成器は `build_property.RootNamespace` で読む（SDK が既定でコンパイラに見せることは、上の「フォルダの基準」と同じ所で確かめた）。
- **子クラスの名前（同じ決定）:** 基底の名前の後ろに、ロケールの名前をつなぐ（`AppStringsJa`、`AppStringsZhHant`、`AppStringsPtPT`、`AppStringsEs419`）。ロケールの名前は、`CldrLocales` のプロパティの名前（下の「宣言と参照」の「名前」。タグの副タグをつないだもの）と同じ規則で作る。子クラスは、基底と同じ名前空間に置く。
  - **公開（Issue #1058 の Grill の問い 13 でオーナーが決定。前は `internal`）:** 子クラスは `public` にし、表を受けるコンストラクターを `protected` にする。翻訳（下の「別のアセンブリの辞書の翻訳」）の子クラスも同じである。雛形のロケールの子クラスだけは、基底の `Use()` が作るので、コンストラクターを `protected internal` にする（決定（[PR #1059 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））。理由: 行 LC4 の上書き（下の「部品の文言」の「差し替え」）は基底を継ぐが、基底の本体は雛形の文を返す。`ja` の窓で 1 つの文だけを替えると、`internal` の `PrimitiveStringsJa` を継げないので、ほかの文がすべて英語になる。公開すれば、アプリは `PrimitiveStringsJa` を継いで 1 つの文だけを替えられる。Flutter もロケールのクラスを公開して export している（`packages/flutter_localizations/lib/src/l10n/generated_material_localizations.dart` 22617 行目の `class MaterialLocalizationJa extends GlobalMaterialLocalizations`、`lib/flutter_localizations.dart` 10 行目）。アプリがロケールのクラスを直に参照すれば、そのロケールのクラスは実行ファイルに残る。参照しないロケールは、今のとおり NativeAOT が落とす（下の「生成するコード」）。`internal` と `sealed` をやめると、NativeAOT が仮想の呼び出しを直の呼び出しに替えられる所が減りうる。そこで、行 LC4 の実装の 3 つ目が、この形に変えた後の実行ファイルの大きさを、実装の 2 つ目と同じ方法で測り直し、[`docs/benchmarks/lc4-override-size.md`](../benchmarks/lc4-override-size.md) に書いた。公開と `sealed` をやめたことによる増分は 0 バイトだった（下の「部品の文言」の「実装の 3 つ目が置いた形」）。。基底と同じく `partial` で書き、辞書を持つアセンブリが、ロケールごとのメンバーを手で足せるようにする（提案。`XylemUI.Primitives.Translations` が絵文字の名前を足す、§13.1「絵文字の選択」）
  - **どのタグから作るか（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** ARB のロケール（`@@locale` かファイル名から読んだタグ）から作る。`app_zh_TW.arb` の子クラスは `AppStringsZhTW` で、当てた `CldrLocales.ZhHant`（上の「ARB のロケールと `CldrLocales`」）の名前ではない。理由: 翻訳者が書いたタグとクラスの名前が一致し、`zh_TW` と `zh_Hant` の 2 つの ARB が同じ `CldrLocales` に当たっても、クラスの名前がぶつからない。上の決定の例の `AppStringsZhHant` は、ARB が `app_zh_Hant.arb` なら、この読み方でも同じ名前になる。2 つの読み方が違う名前を作るのは、`app_zh_TW.arb` のように、ARB のタグと当てた `CldrLocales` のタグが違う時だけである。
- **書き手の版を上書きする時（Issue #982 の Grill の 6 巡目でオーナーが決定）:** LC4 の上書きのクラス（下の「部品の文言」の「差し替え」）は、差し込みのあるメッセージを上書きするなら、文字列の版と書き手の版の両方を上書きする。片方だけならビルドのエラー（下の「診断」の XYLEM140）にする。基底の書き手の版が文字列の版を呼ぶ形は、上書きしていない文まで文字列を作るので、雛形のロケールで書き手の版の確保 0（下の「確保とスレッド」の「フレームの経路」）が崩れる。
  - **調べる所（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** アナライザー（`XylemUI.Analyzers`）が、辞書の基底を継ぐ C# のクラスの上書きを調べる。生成器は基底に `System.CodeDom.Compiler.GeneratedCodeAttribute`（道具の名前は `XylemUI.Generators`）を付け、アナライザーはこの属性で辞書の基底を見つける。属性はメタデータに残るので、別のアセンブリの基底も同じに見つかる。上書きのクラスがロケールのクラス（`PrimitiveStringsJa`）を継ぐ時も、基底の型をたどって辞書の基底を見つけ、同じに調べる（下の「部品の文言」の「ロケールの文を残す」）。行 LC4 の上書きが継ぐ `PrimitiveStrings` は Primitives のアセンブリにあり、アプリのコンパイルから見えるのはそのシンボルと属性だけなので、アプリの生成器が調べても、手がかりはアナライザーと同じである。アプリが書いた C# のコードを調べる診断は、§2.2 の分け方ではアナライザーの番号（100 から）である。
- **生成するファイルの名前（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 辞書の基底とロケールごとの子クラスを、1 つずつ別のファイルにする。雛形のロケールの子クラス（上の「雛形のロケールの子クラス」）も別のファイルにする。ファイルの名前（生成器の hint name）は、名前空間を付けた名前で、`MyApp.AppStrings.g.cs`、`MyApp.AppStrings.En.g.cs`、`MyApp.AppStrings.Ja.g.cs` とする。hint name は 1 つのコンパイルの全部の辞書で一意でなければならないので、名前空間を付ける。Roslyn は大文字と小文字を区別せずに比べるので、`App` と `APP` のように大小だけが違う辞書の 2 つ目には、`MyApp.APP_2.g.cs` のように番号を付ける（付けないと、生成器が例外で止まり、全部の辞書が書かれない。Issue #1192）。訳の ARB を 1 つ直した時に、書き直すのはその子クラスのファイルだけになる。
- **書き手の版の名前（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 文字列の版と同じ名前の多重定義にし、書き手を 1 つ目の引数にする（`ItemCount(ref NodeTextWriter writer, long count)`）。`NodeTextWriter` に書く拡張（`src/XylemUI.Core/Elements/NodeTextWriter.cs` の `NodeTextWriterExtensions.Write`）も書き手を 1 つ目に取る。別の名前（`WriteItemCount`）にすると、ARB の鍵 `writeItemCount` の PascalCase とぶつかりうる名前が増える。

**実装の 1 つ目が置いた形（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)。Issue #982）:** 設計が決めていない所を、実装の 1 つ目の PR が次のように置いた。

- **`SupportedLocales` の中身:** 雛形のロケールを先頭に置き、ほかはタグの序数順に並べる。`Localization.Resolve` は、OS の言語がどれにも合わなければ一覧の最初を返すので、先頭を雛形にすると、窓の解決も「辞書に無いロケールは雛形に落とす」と揃う。ARB のタグと、当てた `CldrLocales` の表のタグが違う時（`zh_TW` は `ZhHant`）は、その表に ARB のタグを付ける（`CldrLocales.ZhHant.WithLocale(Locale.Parse("zh-TW"))`）。`ZhHant` のままだと、窓が `zh-Hant` に解決した時に、下の「束の比べ方」の地域の段に当たらず、`zh_TW` の束が選ばれない。どの表にも当たらないロケール（XYLEM027）は、`LocaleData.Root.WithLocale(ARB のタグ)` にする（上の「表の無い時」と同じく `root` の書式）。
- **束の比べ方:** `Use()` は、表の `Locale` に `Locale.WithLikelyScript()` で文字体系を補い、束の側も、ARB のロケールに同じ表で文字体系を補ったロケールで比べる（実装の 4 つ目から、補うのは `MessageBundle` の作る時で、生成器ではない）。地域の段は言語・文字体系・地域の 3 つ、文字体系の段は地域の無い束の言語と文字体系、言語の段は言語だけの束の言語で比べる。`zh_TW` の束は `zh-Hant-TW` で比べる。補った後に同じになる地域の束が 2 つある時（`zh_TW` と `zh_Hant_TW`）は、片方が選ばれないので XYLEM014 にする。 この比べ方では、`zh-Hant` の表（`CldrLocales.ZhHant`）に、`zh_Hant` と、文字体系を補うと `zh-Hant` の地域になる束（`zh_TW` は地域の段なので、表に地域が無い時は当たらない）のどちらも無ければ、言語の段で `zh`（簡体字）の束に落ちる。繁体字の文を出すには、`zh_Hant` の ARB を置くか、上の `SupportedLocales` のとおり `zh_TW` の表で解決させる。
- **ファイル名のロケール:** 名前の最初の `_` から順に、後ろの部分（`_` を `-` にしたもの）が、CLDR の likelySubtags が言語として持つ言語のタグになる所を取る（`app_zh_TW` は `zh-TW`、`my_strings_ja` は `ja`）。Flutter の gen-l10n も同じ探し方で、言語の一覧は ISO 639-1 である。
- **翻訳漏れの警告（XYLEM026）を出す束:** 雛形と違う言語の、言語だけの束にだけ出す。地域や文字体系の束に無いメッセージは、まず言語の束の訳に落ち、その言語の束の警告で分かる。雛形の言語の地域の束（`en_GB`）に無いメッセージは、雛形の文そのものに落ちる。
- **名前にできない鍵（XYLEM017）に足したもの:** 生成する `Tables`（実装の 3 つ目で `Use24HourFormat` も足した。2026-12-05 にオーナーが決定、PR #1032 の問い 8。下の「実装の 3 つ目が置いた形」。行 LC4 の実装の 3 つ目で `Override` も足した。下の「部品の文言」の「差し替え」の「鍵」）と、`object` のメンバー（`Equals`・`GetHashCode`・`ToString`・`GetType`・`MemberwiseClone`・`ReferenceEquals`・`Finalize`）。どれも、同じ名前のメンバーが基底の生成するメンバーか `object` のメンバーを隠す。
- **属性の必須の引数:** `Template` と `Directory` は、どちらも無ければ XYLEM016 にする。
- **`select` の値:** `string` だけを受ける。型を書いた差し込みを `string` 以外にして `select` に使えば XYLEM020、雛形が `string` 以外にした差し込みを訳が `select` に使えば XYLEM021 にする。
- **引数の順と名前:** 雛形の `@キー` の `placeholders` に書いた順、続けて、文だけが使う差し込みを文に出てくる順にする。差し込みの名前は C# の識別子でなければ XYLEM018 にし、C# のキーワード（`class`）には `@` を付ける。書き手の版の書き手の引数（`writer`）と、文字列の版の中の変数が差し込みの名前とぶつかれば、後ろに数を付ける（`writer1`）。
- **入れ子の上限（PR #1021 のレビューで足した）:** ARB の JSON のオブジェクトと配列の入れ子は 64 段まで（ファイルの最上位のオブジェクトを 1 段に数える）で、超えれば XYLEM012 にする。文の `select` の入れ子も 64 段までで、超えれば XYLEM018 にする。どちらの読み手も入れ子を再帰で読むので、上限が無いと、`[[[[…` のような深い入れ子のファイルが、ビルドの中でコンパイラのスタックを溢れさせる。64 段は、ARB と ICU の文が実際に使う深さ（数段）より十分に深い。
- **対の無いサロゲート（同じレビューで足した）:** JSON の `\u` で書いた UTF-16 の上位のサロゲートの後ろに下位のサロゲートが無い時と、下位のサロゲートだけの時は、XYLEM012 にする。文字でない値を、生成したコードの文字列の定数に入れない。
- **一覧の返し方（同じレビューで足した）:** `SupportedLocales` と `UntranslatedFor` は、生成したクラスの中の配列を `System.Collections.ObjectModel.ReadOnlyCollection<T>` に包んで返す（一覧の無い `UntranslatedFor` は `Array.Empty<string>()`）。`IReadOnlyList<T>` の配列を返すと、呼ぶ側が配列に戻して書き換えられる。


**実装の PR の間の扱い（2026-11-29 にオーナーが決定。出どころは Issue #982 の 2026-11-29 のコメント（https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7257019062）。どれも実装の 1 つ目の PR の推奨のとおり）:**

- **実装の 2 つ目と 3 つ目までの文:** 実装の 1 つ目では、`plural` と `selectordinal` を XYLEM019 のエラー、差し込みの `format`・`optionalParameters`・`isCustomDateFormat` を XYLEM022 のエラーにした。番号は足さず、メッセージが、実装の 2 つ目（`plural`・`selectordinal`）と 3 つ目（書式）で読むと書く。黙って捨てると、書いた区分や書式が効かない文を生成する。実装の 2 つ目で `plural` と `selectordinal` を読むようにし、XYLEM019 は未知の語だけになった。実装の 3 つ目で書式を読むようにし、XYLEM022 は書けない書式（下の「診断」の表）だけになった。
- **決める前に測ることの 2 の時期:** `messages-plural` は `plural` が要るので、実装の 2 つ目が、生成したコードで測り直し、場面の手書きの辞書を外した（下の「生成したコードで測り直した回（行 LC3 の実装の 2 つ目、2026-11-30、同じ条件で 3 回）」）。
- **XYLEM140 の時期:** 上書きのクラスが文字列の版と書き手の版の片方だけを上書きした時のエラー（下の「診断」の XYLEM140）は、行 LC3 の実装の PR では入れず、行 LC4 の上書きと同じ PR（行 LC4 の実装の 3 つ目）で入れた（`docs/roadmap.md` の行 LC4）。

公開の形の例:

```csharp
// アプリが書く。名前空間を書かなければ RootNamespace
[assembly: Messages("MyApp.AppStrings", Template = "en", Directory = "l10n")]

// 生成する（名前空間は MyApp。ファイルは MyApp.AppStrings.g.cs で、ファイルの名前は推奨）
public abstract partial class AppStrings
{
    // オブジェクトを作る表を受ける（2026-12-05 にオーナーが決定、Issue #982。上の「基底のコンストラクター」）
    protected AppStrings(LocaleData tables);

    // #・数値・日付を書く表。子クラスと行 LC4 の上書きのクラスが読む（推奨）
    protected LocaleData Tables { get; }

    // j を含む書式を持つ辞書だけ、上のコンストラクターの代わりにこれを持ち、24 時間表示を見せる（オーナーが決定、PR #1032 の問い 8）
    // protected AppStrings(LocaleData tables, bool use24HourFormat);
    // protected bool Use24HourFormat { get; }

    // ARB のロケールの表（CldrLocales.X の並び）。WindowOptions.SupportedLocales に渡す
    public static IReadOnlyList<LocaleData> SupportedLocales { get; }

    // 解決したロケールの表のオブジェクト。辞書に無いロケールは雛形に落とす
    public static IReadOnlySignal<AppStrings> Use();

    // わざと英語に落としたメッセージの鍵（下の「翻訳漏れ」。どの辞書にも生成するのは 2026-12-05 にオーナーが決定、Issue #982 で決まった）
    public static IReadOnlyList<string> UntranslatedFor(Locale locale);

    // 上書きの鍵（Issue #1058 の Grill の問い 7・14）。null を返した表は登録した束で作る。j を持つ辞書は Func<LocaleData, bool, AppStrings?>
    public static Context<Func<LocaleData, AppStrings?>> Override { get; }

    public virtual string Title { get; }                                   // 引数の無い文。本体は雛形の文
    public virtual string ItemCount(long count);                           // 引数のある文
    public virtual void ItemCount(ref NodeTextWriter writer, long count);  // 書き手に書く版（名前は推奨）
}

// 生成する（MyApp.AppStrings.En.g.cs）。雛形のロケールの子クラスで、何も上書きしない（推奨。上の「雛形のロケールの子クラス」）。公開は Issue #1058 の Grill の問い 13
public class AppStringsEn : AppStrings { protected internal AppStringsEn(LocaleData tables); }

// 生成する（MyApp.AppStrings.Ja.g.cs。ファイルの名前は推奨）
public class AppStringsJa : AppStrings { protected AppStringsJa(LocaleData tables); /* 訳した文だけを override */ }

// 行 LC4 の形の上書き（アプリが書く。部品の文言なら基底は PrimitiveStrings）。差し込みのある文は 2 つの版の両方を上書きする
internal sealed class ShortAppStrings(LocaleData tables) : AppStrings(tables) { /* 変えたい文だけを override */ }

// 日本語の訳を残して 1 つの文だけを替える（Issue #1058 の Grill の問い 13）
internal sealed class ShortAppStringsJa(LocaleData tables) : AppStringsJa(tables) { public override string Title => "短い題"; }

// 鍵に渡すのは、表から上書きのオブジェクトを作る関数（2026-12-05 にオーナーが決定、Issue #982。下の「部品の文言」の「差し替え」）。
// null を返した表は登録した束で作る（Issue #1058 の Grill の問い 14）
Func<LocaleData, AppStrings?> overrides = static tables =>
    tables.Locale.Language == "ja" ? new ShortAppStringsJa(tables) : null;
```

**アセンブリをまたぐ辞書（Issue #910 の Grill でオーナーが決定）:**

Primitives の英語の辞書と、行 LC4 の翻訳のパッケージは、モジュールの初期化子での登録でつなぐ。KM2a のキーの既定と同じ形である（ホストの登録とテーマの登録も同じ形。§6.0 と §13.2）。アプリの生成器は、アプリが宣言したロケールの分だけを登録する。宣言しないロケールの訳は、参照されないので NativeAOT が落とす。行 LC2 の表と同じ形である（下の「宣言と参照」）。

登録の形は、下の「決める前に測ること」の 3 を測った後に、実装の 4 つ目（アセンブリをまたぐ辞書）の設計で決める（Issue #982 の Grill の 6 巡目でオーナーが決定）。3 は 2026-12-05 に測り（下の「3 の結果」）、オーナーは同じ日に、宣言したロケールの分だけを登録する形を選んだ（下の「登録の形」）。

- **「アプリが宣言したロケール」とは何か（決定（[PR #1044 の問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)）。実装の 4 つ目が置いた）:** アプリの辞書（アプリが書いた翻訳も含む）の ARB のロケールと、アプリの `[assembly: MessageLocales("fr", "zh-TW")]` に並べたロケールを合わせたものとする。生成器から見えるのはこの 2 つだけで、実行時に `WindowOptions.SupportedLocales` に渡す並び（ふつうは生成した `AppStrings.SupportedLocales`）は確かめられない。辞書を持たないアプリ（Primitives の文言だけを使うアプリ）は、属性に並べたロケールだけを宣言する。どちらも無ければ、参照した辞書のロケールを 1 つも登録せず、どの辞書も雛形の文になる。属性のタグが整った形でなければ XYLEM029 にする。属性を読むのはアプリ（実行ファイル）の生成器だけで、ライブラリの属性は何もしない。

**実装の 4 つ目が置いた形（登録の形は 2026-12-05 にオーナーが決定。Issue #982 のコメント 7428113155。ほかは同じ日に、PR #1044 の問い 1〜11 としてオーナーが推奨のとおりに決めた。[PR #1044 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)。各項目の見出しに、決めた問いを書く）:**

- **登録の形（オーナーが決定）:** アプリの生成器が、アプリの宣言したロケールの分だけを登録する。全部を登録する形と、機能の切り替えで落とす形は採らない。
- **ロケールの表（決定（[PR #1044 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)））:** Core に `MessageBundle<TDictionary>`（辞書の 1 つのロケール。ロケールと、表からオブジェクトを作る `Create(LocaleData, bool)` と、`virtual` の `Untranslated` を持つ）と、`MessageBundles`（辞書の型ごとに、登録したロケールを持つ）を置く。どちらも `EditorBrowsable(Never)` で、アプリのコードは書かない。`MessageBundles.Add` は、同じタグか、文字体系を補うと同じになる地域のロケールが既にあれば、`ArgumentException` にする（下の「束の比べ方」の XYLEM014 と同じ条件）。ただし、同じクラスの束を同じロケールでもう一度足すのは、何もしない（決定（[PR #1044 のレビューの O1 へのオーナーの答え](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7670952763)、(a)））。アプリの実行ファイルを参照するテストの実行ファイルでは、2 つのモジュールの初期化子が、同じ辞書の同じロケールをそれぞれ足すからである。§13.2「根で置くもの」の `SetWrapper` の 2 回目と同じ形である。同じかどうかは、束のクラスとロケールのタグで決める。別のクラス（別のアセンブリの同じロケール）か、同じクラスで別のタグ（`zh-TW` の後の `zh-Hant-TW`）は、今のとおり `ArgumentException` にする。`MessageBundles.Find` は上の「束を探す順」のとおり、地域・文字体系・言語の段で探し、各段で雛形のロケールを先に見る。雛形に当たるか、どれにも当たらなければ `null` を返し、`Use()` は雛形のクラスを作る。配列は書き換えるたびに作り直し（copy-on-write）、読む側は鍵を取らない。
- **生成するコード（決定（[PR #1044 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)））:** 雛形でないロケールのクラスは、入れ子の `localeBundle`（`MessageBundle<基底>` の子）を持つ。基底の `Use()` と `UntranslatedFor` は `MessageBundles` から引く。ロケールのクラスを参照するのは `localeBundle` だけなので、登録しないロケールは参照されず、NativeAOT が落とす。鍵の一覧は `localeBundle` の `virtual` の `Untranslated` だけが読むので、`UntranslatedFor` を呼ばないアプリには残らない（下の「`UntranslatedFor` を持つ辞書」）。
- **ライブラリ（決定（[PR #1044 の問い 8](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)））:** ライブラリ（実行ファイルでないアセンブリ）の生成器は、雛形でないロケールごとに、`[assembly: MessageBundle(typeof(辞書), "ja", typeof(登録のクラス), "メソッドの名前")]` と、そのロケールを `MessageBundles.Add` する公開のメソッドを書く。クラスは `XylemUI.Generated.<アセンブリの名前>MessageBundles`、メソッドは `<名前空間>_<辞書>_<ロケール>`（`Lib_LibStrings_ZhTW`）である。モジュールの初期化子は書かない。書けば、そのアセンブリを読み込んだだけで全ロケールが参照される。
- **アプリ（決定（[PR #1044 の問い 1・8](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)）。選び方は登録の形から続く）:** アプリ（`OutputKind` が実行ファイル。KM1a の生成器と同じ見分け方）の生成器は、`[ModuleInitializer]` の `XylemUI.Generated.<アセンブリの名前>MessageBundles.AddDeclared()` を書く。アプリ自身の辞書と翻訳の、雛形でないロケールはすべて足す。参照したアセンブリの辞書は、宣言したロケールごとに、雛形と参照したすべてのロケールの中から `Find` と同じ探し方で 1 つを選び、雛形でなければそのメソッドを呼ぶ。実行時の `Find` は、全部を登録した時と同じロケールを選ぶ。選ばれなかったロケールは、宣言したロケールのどれにも、それより先に当たらないからである。
- **別のアセンブリの辞書の翻訳（決定（[PR #1044 の問い 2・6・7](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)））:** `[assembly: MessageTranslations(typeof(LibStrings), Directory = "l10n", TemplateDirectory = "../Lib/l10n")]` で宣言する。行 LC4 の翻訳のパッケージの形である。雛形のロケールは、基底のアセンブリの `[assembly: Messages]` から読む。雛形の ARB は `TemplateDirectory` から読むので、プロジェクトの AdditionalFiles に入れる。翻訳は基底を書かず、各ロケールのクラスは基底か、翻訳の中の言語のクラスを継ぐ。基底の書式の欄は `private protected` なので、翻訳のクラスは使う書式をすべて自分の欄（`own0`…）に持つ。24 時間表示は、基底のコンストラクターが受ける時だけ渡す。受けない基底に対して、翻訳が `j` の書式を書けば XYLEM022 にする。属性が誤っていれば XYLEM028 にする。翻訳も、ライブラリなら上のとおりロケールを名前で示し、アプリなら自分で足す。
- **2 つのアセンブリが同じロケールを持つ時（決定（[PR #1044 の問い 5](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)））:** 同じ辞書に、2 つのアセンブリが同じロケール（文字体系を補うと同じ地域も）を与えれば、アプリの XYLEM030 にし、先に読んだアセンブリ（名前の序数順）の分を使う。アプリ自身の翻訳と重なる時も XYLEM030 にし、アプリの分を使う。宣言しないロケールでも出す。どちらが選ばれるかが、宣言を変えただけで変わらないようにするためである。
- **`SupportedLocales`（決定（[PR #1044 の問い 10](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)））:** 辞書の `SupportedLocales` は、その辞書のアセンブリの ARB のロケールだけを並べる。別のアセンブリの翻訳は入らない。アプリが `WindowOptions.SupportedLocales` に渡すのは、アプリ自身の辞書の一覧である。
- **行 LC4 が使う形（決定（[PR #1044 の問い 11](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)））:** `PrimitiveStrings` は Primitives（ライブラリ）の英語の辞書で、翻訳のパッケージは上の `MessageTranslations` で書く。アプリが宣言したロケールの訳だけが実行ファイルに残る。G1 が一覧を読むロケールは、`UntranslatedFor` が登録したロケールの一覧だけを返すので、Gallery が宣言する（`MessageLocales` に並べる）。
- **確かめたこと:** `benchmarks/MessagesRegistration` を NativeAOT で発行し、宣言しないロケールのクラスと文が実行ファイルに残らないことを、ILC のマップと実行ファイルの UTF-16 の文字で確かめた（記録 `docs/benchmarks/lc3-registration-size.md`）。

**実装の 2 つ目の問いへの答え（2026-11-30 にオーナーが決定。Issue #982 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7266847767 ）:**

- **区分の語でない選択肢:** `=N` でもなく、`zero`・`one`・`two`・`few`・`many`・`other` のどれでもない選択肢（`foo`、書き間違いの `on`）は、XYLEM018 のエラーにする。ICU の文法は任意の識別子を受けるが（`keyword = [^[[:Pattern_Syntax:][:Pattern_White_Space:]]]+`）、XylemUI は CLDR の 6 語に限る。ICU でもその節は一度も選ばれず、書き間違いの文は黙って `other` に落ちる。Flutter も拒む（`message_parser.dart` の `checkExtraRules`）。同じ区分と同じ `=N` の重複（ICU は受けて最初の節を使う。`PluralFormat.java` 548 行目からの注釈 "The parser allows [does not check for] duplicate keywords."）と、指数で書いた `=1e3`（ICU は受ける）も拒む。ロケールが持たない区分の語（英語の `few`）は、警告（XYLEM023）のままである。
- **`=N` と XYLEM024:** 規則が選ぶ区分が選択肢に無くても、その区分に届く値（差し込みの型の値で、`offset:` の数を引いた数がその区分になるもの）がすべて `=N` で拾われるなら、XYLEM024 を出さない。ICU User Guide の "if the English message has both `=0` and `=1` (up to `=offset`+1) then it does not need a "`one`" variant because that would never be selected." に合わせる。
- **`offset:` の値:** 負の整数も、`selectordinal` の `offset:` も受ける（ICU と同じ）。小数と指数は XYLEM018 にする。ICU は受けるが、整数から小数を引くと、表示される小数の桁が変わるためである。受ける整数を `long` に入るものに限るのは、2026-12-05 にオーナーが決定した（[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)。ICU は double で読み、`1e400` も受ける）。

**区分に届く値と引き算（上の決定の作り方）:** 「オーナーが決定」と書いた所は、2026-12-04 にオーナーが PR #1025 の問い 1〜6 を推奨のまま採ったものである（Issue #982 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7412961869 ）。「推奨」と書いた所も、2026-12-05 にオーナーが決定した（[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）。 `tools/CldrTableGen` が、区分ごとに届く値を規則の式から求め、`CldrLocaleTable.g.cs` の `CardinalReach`・`OrdinalReach` に書く。

- **求め方:** 式の中の最大の数を M、剰余の法の最小公倍数を P とする。M より大きい整数では、剰余を取らない比較の結果が変わらず、剰余は P ごとに繰り返す。M + 1 から M + P までの整数が 1 つも届かない区分は有限で、届く整数はすべて M 以下にある。小数は、`v`・`w`・`f`・`t` の比較の結果が同じになる小数部ごとに、代表を 1 つ選んで同じように調べる。`DecimalFormat.Round` の結果は小数 3 桁までで、末尾の 0 を持たない。`PluralRules` に渡す数の `c`（`e`）は 0 である。CLDR のサンプルは読まない。
- **`decimal` の差し込み（オーナーが決定、問い 3）:** `=N` は丸める前の値と比べ、区分は丸めた数で選ぶ。英語で `1.0004` は `one` になるが、`=1` には当たらない。1 つの区分に届く値は無数にあるので、`=N` では拾いきれず、XYLEM024 は残る。出さないのは、負の `offset:` でどの値も届かない時（英語の `offset:-2`。引いた数は 2 以上になる）だけである。
- **符号（オーナーが決定、問い 1 と 2）:** `PluralRules` は符号を読まないので、英語では −1 も `one` になる。負の値まで数えると、`=0` と `=1` があっても `one` が要り、上の User Guide の文と合わない。そこで、差し込みの値は 0 以上として数える。引いた数は負になりうるので、`offset:1` の英語で `one` に届く値は 0 と 2 であり、要るのは `=0` と `=2` の両方である。負の数を渡すアプリでは、欠けを見逃す。
- **届く値が無い区分（オーナーが決定、問い 4）:** チェコ語の `many` は小数だけの区分で、整数の差し込みでは届く値が無い。`=N` が無くても XYLEM024 を出さない。
- **計算（推奨）:** `offset:` がある整数の差し込みの引き算は、差が `long` に入る値では `long` で行う（速い道）。`offset:` は定数なので、入るかどうかは生成の時に決まる 1 つの境目と値の比較で分かる（`offset:1` なら `n >= -9223372036854775807L`）。入らない値だけが、`decimal` で引く道を通る。この道は、ファイルの中だけの型（`file static class`）の、インライン展開しないメソッドである（区分・序数・`#` のうち、そのファイルが使うものだけを書く）。`selectordinal` は `PluralRules.SelectOrdinal(long)` で選ぶので、差が `long` に入らない時は、差を 10^18 で割った余りの絶対値に 10^18 を足した数で選ぶ（オーナーが決定、問い 5）。CLDR の序数の規則の法はすべて 10^18 を割り切り、規則が比べる数はどれも 10^18 より小さいので、区分は変わらない。公開の API は足さない。費用は、差が `long` に入る値では `offset:` を書かないメッセージと回の幅が重なる（`choice` は 42.0 ns から 14.9 ns になり、`choice_plain` は 14.9 ns。`docs/benchmarks/lc3-messages.md` の「`offset:` の速い道」）。確保は、どちらの道も 0 バイトである。
- **`decimal` の桁あふれ（オーナーが決定、問い 6）:** `decimal` の差し込みの `offset:` の引き算は、守りを置かずに `decimal` で行う。`decimal.MaxValue` の近くの値と負の `offset:`、`decimal.MinValue` の近くの値と正の `offset:` では、引いた数が `decimal` に入らず、メンバーが `OverflowException` を投げる。生成するメンバーの XML ドキュメントは、雛形か訳の文が `decimal` から `offset:` を引く時に、`<exception cref="System.OverflowException">` を書く。テストは、両端で投げ、その隣の値では書くことを確かめる（`DecimalOffsets_ThrowOutsideADecimal`）。
- **`other` だけの複数形（推奨）:** `other` のほかに区分を書かない `plural`・`selectordinal` は、区分を選ばず、`decimal` を丸めない（`=N` に当たらない値は、どれも `other` の文を書く）。フレームの経路で、読まない区分を計算しない（`perf` の規則）。`#` の引き算は残る（`OtherAlone_SelectsNoCategory`）。
- **確かめ:** 全 422 項目の基数と序数について、表の値が Core の `PluralRules` の選ぶ値と同じことを、整数と小数でテストする（`ReachTables_AreCoresRules`）。10^18 の置き換えは、全部の序数の規則でテストする。

**実装の 2 つ目が置いた形（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)。Issue #982）:** `plural` と `selectordinal` を読む実装の 2 つ目の PR が、設計が決めていないほかの所を次のように置いた。

- **数の読み方:** ICU の文法が数を置く所で、`=N` は符号（`=+1`・`=-1`）、先頭の 0（`=01`）、前か後ろだけの小数点（`=.5`・`=1.`）を受ける。`offset:` は、コロンの後の空白（`offset: 1`。ICU も受ける）と `+` の符号（`offset:+1`）を受ける（`Numbers_ReadAsTheDesignSays`）。
- **区分の警告の位置:** XYLEM023 と XYLEM024 は、選択肢の位置でなく、メッセージの文の位置（ARB の文の文字列を開く引用符）に出す（`CategoryWarnings_PointAtTheTextAndTakeRootsCategories`）。
- **CLDR に無いロケールの区分:** CLDR の表の組に当たらない ARB のロケールは、root の区分（`other` だけ）で調べる。そのため、`one` を書くと、ロケールの XYLEM027 に加えて XYLEM023 が出る（`CategoryWarnings_PointAtTheTextAndTakeRootsCategories`）。

- **同じ値の `=N`:** 数として等しい `=N` が 2 つある時（`=1` と `=1.0`）は XYLEM018 にする（上の「同じ選択肢が 2 つ」）。
- **型を書かない差し込み:** `plural` か `selectordinal` に使えば `long` にする（上の「型を書かない差し込み」）。`select` と `plural` の両方に使うと `long` になり、`select` が XYLEM020 になる。
- **使い方の食い違い:** 雛形が `plural` に使う差し込みを、訳が `selectordinal` か `select` に使えば XYLEM021 にする（上の「許す所とエラーの境目」の「違う使い方」）。そのまま書く使い方（`{count}`）は、どの使い方とも食い違わない。

**実装の 3 つ目が置いた形（Issue #982）:** 数値と日付の書式を読む実装の 3 つ目の PR が、設計が決めていないほかの所を次のように置いた。PR #1032 の問い 1〜9 は、2026-12-05 にオーナーが推奨のまま採った（Issue #982 のコメント、https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7429628111 ）。各項目の見出しに、決めた問いを書く。問いが名指ししていない文は、決定から続くもの（「問い N から続く」）と、推奨（「推奨、オーナーの確認待ち」）に書き分ける。上の数値の表の `explicitSign`（問い 5）も同じ時に決めた。Flutter は 3.47.8 の `packages/flutter_tools/lib/src/localizations/gen_l10n_types.dart`（以下、行は同じファイル）と `gen_l10n.dart` で確かめた。

- **訳の書式（オーナーが決定、問い 1）:** 訳の ARB の `@キー` が、差し込みに書式を書けば、そのロケールのクラスは、その差し込みをその書式で書く。書かなければ、言語の束の書式、それも無ければ雛形の書式で書く。Flutter も、訳の ARB の差し込みの欄を、そのロケールの書式に使う（373〜375 行目の `localePlaceholders`、417〜425 行目の `getPlaceholders`）。ただし Flutter は、訳が書いた差し込みの欄で雛形の欄を丸ごと置き換え、無ければ雛形に落ちる（言語の束は見ない）。XylemUI は書式を書いた時だけ置き換え（型だけを書いた訳は雛形の書式のまま）、地域の束は言語の束に落ちる。訳し漏れの文が言語、雛形の順に落ちる（上の「子クラスの継ぎ方」）のと揃えた。
  - 書式を書いたとは、`format`、空でない `optionalParameters`、`isCustomDateFormat` の `true` のどれかを書いた時である。空の `optionalParameters`（`{}`）と `isCustomDateFormat: false` だけの訳は、書式を書かない訳と同じく落ちる（問い 1 と 7 から続く。問い 7 は `false` を何もしないとした。空の欄で雛形の通貨が黙って小数の書式に替わらないようにする）。
  - 訳の書式も、雛形の型で同じように確かめる。エラーは XYLEM022 で、メッセージがロケールを挙げる（問い 1 と、雛形の書式の決定から続く）。
- **`plural` の値の書式（オーナーが決定、問い 2）:** `plural` か `selectordinal` に使う差し込みに `format` を書くと、文の中の `{count}` をその書式で書く。`#` と区分は、書式を書かない時と同じく `LocaleData.DecimalFormat` で書き、選ぶ（上の「`#`」と「`decimal` の値の区分」）。Flutter も `{count}` を書式で書き、区分は値そのもので選ぶ（Flutter は `#` を持たない）。`compact` の値なら、`en` の 1234 は `{count}` が `1.2K`、`#` が `1,234` である。
- **`+` でつなぐ名前（オーナーが決定、問い 3）:** 日付のスケルトン 1 つ、`+`、時刻のスケルトン 1 つの形だけを受ける（`DateFormatter.FromSkeletons` の引数の形）。順の逆（`jm+yMd`）、日付どうし、時刻どうし、3 つ以上は XYLEM022 にする。Flutter は `+` で分けた名前をいくつでも受け、2 つ目からを `add_X()` でつなぐ（`gen_l10n.dart` 182〜195 行目）。
- **型と書式の欄（オーナーが決定、問い 4）:** 書式が書く欄を値の型が持たない組は、実行時に `DateFormatter` が `ArgumentException` を投げる（上の「値の型」）。生成器はこれをビルドの時に XYLEM022 にする。問い 4 が挙げた組は、`DateOnly` に時刻、`TimeOnly` に日付、`DateTime` に時間帯（`jmv`・`jmz`・`jv`・`jz`）である。`DateTimeOffset` はどれでも受ける。
  - `DateOnly` と `TimeOnly` に時間帯の書式も、同じく型が持たない欄なので XYLEM022 にする（問い 4 から続く）。
  - 数の型に日付のスケルトン、日付の型に数値の書式の名前を書いた時は、その型の書式の名前でないので XYLEM022 にする（上の「数値の書式」と「日付の書式」の、知らない名前をエラーにする決定から続く）。メッセージが取り違えを挙げる（2026-12-05 にオーナーが決定、PR #1032 のレビューの後に残った 5 つの問い、[Issue #982 の記録](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431001144)）。
- **`isCustomDateFormat`（`true` は Issue #982 の Grill、`false` は問い 7 でオーナーが決定）:** `true`（真偽値か文字列の `"true"`）は XYLEM022 にする。`false` は何もしない。Flutter も両方の書き方を受け、`false` なら `format` を 41 個の名前として読む（281〜301 行目の `_boolAttribute`、`gen_l10n.dart` 161〜163 行目）。
  - 値がどちらでもなければ、ARB の形の誤り（XYLEM012）にする（2026-12-05 にオーナーが決定、PR #1032 のレビューの後に残った 5 つの問い、[Issue #982 の記録](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431001144)）。Flutter もエラーにする。
- **`optionalParameters` の値（オーナーが決定、問い 6）:** `decimalDigits` は 0 から 999 までの整数の JSON の数とする（999 は上の「桁の数の上限」）。文字列の `"2"`、`2.0`、`null`、`true` は XYLEM022 にする。Flutter は数ならそのまま、ほかは文字列として Dart のコードに書くので（`gen_l10n.dart` 223〜231 行目）、`"2"` と `2.0` は Dart のコンパイルが通らず、`null` は 321 行目の `!` で止まる。`name` は英大文字 3 つの文字列とする（`NumberFormatter.Currency` が受ける形）。Flutter は小文字の `usd` もそのまま `intl` に渡す。
  - 文字列でも数でも `true`・`false`・`null` でもない値（オブジェクトと配列）は、ARB の読み手が ARB の形の誤り（XYLEM012）にする（2026-12-05 にオーナーが決定、PR #1032 のレビューの後に残った 5 つの問い、[Issue #982 の記録](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431001144)）。
- **書式を受けない差し込み（オーナーが決定、問い 7）:** `string` の差し込みに `format` か `optionalParameters` を書くと XYLEM022 にする。数の差し込みに `optionalParameters` だけを書いて `format` を書かない時も XYLEM022 にする。Flutter は、どちらも書式を作らず、黙って捨てる（254〜255 行目の `requiresNumFormatting` は、型が `int`・`num`・`double` で `format` がある時だけ真）。黙って捨てると、書いた書式が効かない（上の「表に無い `optionalParameters` の名前」と同じ理由）。
  - 日付の差し込みに `optionalParameters` を書くと XYLEM022 にする。日付の書式は引数を取らないので、どの名前も表に無い（上の「表に無い `optionalParameters` の名前」の決定から続く）。
- **書式のオブジェクトの持ち方（オーナーが決定、問い 9）:** オブジェクトは、メンバーが値を書く書式ごとに 1 つの欄を持ち、作る時に作る（上の「確保する所」）。同じ書式を書くメッセージが幾つあっても、欄は 1 つである。基底の欄（`format0`、`format1`…）は、作る時に基底のコンストラクターが作り、`private protected` にする。ロケールのクラスは、基底と同じ書式なら基底の欄を読み、自分の書式（上の「訳の書式」）にだけ自分の欄（`own0`…）を持つ。
  - `decimalPattern` と `percentPattern`、`decimalDigits` を書かない `decimalPatternDigits` と `decimalPercentPattern` は、表が持ち続ける `LocaleData.DecimalFormat` と `PercentFormat` を読み、欄を作らない（2026-12-05 にオーナーが決定、PR #1032 のレビューの後に残った 5 つの問い、[Issue #982 の記録](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431001144)）。
  - メッセージが文に書かない差し込みの書式は作らない。そのような差し込みの `j` の書式は、辞書を 24 時間表示を読む辞書（下の「24 時間表示の口」）にしない（2026-12-05 にオーナーが決定、PR #1032 のレビューの後に残った 5 つの問い、[Issue #982 の記録](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431001144)）。
- **24 時間表示の口（オーナーが決定、問い 8）:** `j` を含む書式を作る辞書（訳の書式を含む）は、基底のコンストラクターが `protected AppStrings(LocaleData tables, bool use24HourFormat)` になり、`protected bool Use24HourFormat { get; }` で子クラスと行 LC4 の上書きのクラスに見せる。ロケールのクラスも 2 つを受けて基底に渡す。`j` を含まない辞書の形（コンストラクターの引数が表だけで、`Use()` は 24 時間表示の鍵を読まない）は変えない。`Use24HourFormat` は、どの辞書でも、名前にできない鍵（XYLEM017）に足した。行 LC4 の上書きのクラスの形（下の「部品の文言」の「差し替え」の、表から上書きのオブジェクトを作る関数）は、`j` を持つ辞書では 24 時間表示も受ける必要がある。それを決めるのは行 LC4 の設計である（問い 8）。
  - `Use()` は、表のシグナルごと、24 時間表示のシグナルごとに 1 つのシグナルを `ConditionalWeakTable` に持ち、オブジェクトは表ごとに（12 時間、24 時間）の 2 つを持つ（上の「24 時間表示の届け方」。2026-12-05 にオーナーが決定、PR #1032 のレビューの後に残った 5 つの問い、[Issue #982 の記録](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431001144)）。2 つのスレッドが同じ組のオブジェクトを同時に作れば、`ConditionalWeakTable.GetValue` と同じく、片方だけを残して両方に返す。

**診断（Issue #910 の Grill でオーナーが決定）:**

- **エラー:** 差し込みの名前か型がロケールの間で食い違う時、構文が誤っている時、上の各節でエラーと書いた時である。
- **警告:** 「ロケールが持たない複数形の区分を書いた」（英語の `few`）、「ロケールが要る区分が無い」（ポーランド語の `few`）、「雛形に無いメッセージが訳にある」の 3 つと、下の「翻訳漏れ」と、上の「ARB にあって CLDR に無いロケール」である。Flutter は前の 3 つを調べない。
- **項目と番号:** Issue #910 の Grill の準備で挙げた 16 項目を採る。番号は、行 PL1 の XYLEM008・009 と行 TH1 の XYLEM010・011 の後の XYLEM012 から振る（§2.2 の「診断の番号」）。
- **一覧と番号（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** 下の表を推す。表は、この節の各所でエラーや警告と書いた条件から組んだ。Issue #910 の 16 項目そのものとは、まだ突き合わせていない。違う所があれば、オーナーが #910 の一覧と比べて決める。「決まっていること」の列は、条件と重さを設計が決めている時にその所を挙げ、組み分けと番号はどの行も推奨である。

  | 番号 | 重さ | 条件 | メッセージが挙げるもの | 決まっていること |
  | --- | --- | --- | --- | --- |
  | XYLEM012 | Error | ARB を読めない（JSON の誤り、メッセージの値が文字列でない、`@キー` の欄の形の誤り、`@@x-xylem-untranslated` の値が文字列の配列でない、オブジェクトと配列の入れ子が 64 段を超える、対の無いサロゲート） | ファイル、行と桁 | 2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)（`@@x-xylem-untranslated` は上の「独自の属性」、入れ子とサロゲートは上の「実装の 1 つ目が置いた形」） |
  | XYLEM013 | Error | ARB のロケールが無い（`@@locale` もファイル名の後ろも無い）、タグの形が誤っている、`@@locale` とファイル名の後ろが食い違う | ファイル、読んだタグ | 食い違いは上の「ARB のロケール」。無い時は推奨（同じ所） |
  | XYLEM014 | Error | 1 つの辞書に、同じロケールの ARB が 2 つある | ロケール、2 つのファイル | 推奨（上の「1 つの辞書に同じロケールの ARB が 2 つある時」） |
  | XYLEM015 | Error | 地域か文字体系のファイルに、同じ言語だけのファイルが無い | ファイル、要る言語 | 上の「ARB のロケール」 |
  | XYLEM016 | Error | 属性の誤り（名前が識別子でない、`Template` のタグが誤っている、`Directory` に ARB が無い、`Template` の ARB が無い、2 つの辞書が同じ名前、名前がその辞書のクラスに生成するメンバーと同じ（`Use`、`signals` など）、名前がほかの辞書のロケールのクラスと同じ（辞書 `App` の `ja` と、辞書 `AppJa`）） | 属性の引数 | 推奨（上の「辞書の ARB が無い時」）。同じ名前の 2 つは Issue #1192（そのまま生成すると CS0542 か CS0101 になる） |
  | XYLEM017 | Error | 鍵からメンバーの名前を作れない（識別子にならない、生成するメンバーか辞書のクラスか訳のロケールのクラス（`AppStringsJa`）と同じ名前）、または 2 つの鍵が同じ名前になる | 鍵、作った名前 | 衝突は上の「名前」。`Use24HourFormat` は 2026-12-05 にオーナーが決定（PR #1032 の問い 8）。`Override` は Issue #1058 の Grill の問い 7 でオーナーが決定。ほかは推奨（上の「名前にできない鍵」） |
  | XYLEM018 | Error | 構文の誤り（括弧の対、閉じない引用、`plural`・`select`・`selectordinal` に `other` が無い、`=N` の中の空白、同じ選択肢が 2 つ、`select` の入れ子が 64 段を超える、差し込みの名前が C# の識別子でない（`@キー` の `placeholders` だけで宣言した名前も）） | 鍵、ロケール、文の中の位置（メタデータの名前は、その差し込みの位置） | 構文の誤りは下の「エラー」、閉じない引用は上の「閉じない引用」。項目の分け方と、入れ子と名前は推奨（上の「実装の 1 つ目が置いた形」） |
  | XYLEM019 | Error | 未知の語（`choice`・`number`・`date` などと、文の中に書いた ICU の書式） | 鍵、語 | 上の「書式の指定」 |
  | XYLEM020 | Error | 差し込みの型が対応表に無いか、その使い方に使えない（`plural` に `string`・`double`、`selectordinal` に `decimal`、型を書かない差し込みを `plural`・`select` の外で使う） | 鍵、差し込み、型 | 上の「差し込みの型」 |
  | XYLEM021 | Error | 差し込みの名前か型か使い方が、ロケールの間で食い違う | 鍵、ロケール、差し込み | 下の「エラー」。境目は推奨（上の「許す所とエラーの境目」） |
  | XYLEM022 | Error | 書式に対応が無いか誤っている（数値の 3 つの名前、`currency` の `symbol`・`customPattern`、知らない名前、`isCustomDateFormat`、`name` の無い通貨、表に無い `optionalParameters`、`format` の無い日付。実装の 3 つ目が足したもの: `compact`・`compactLong` の `explicitSign`、`decimalDigits` と `name` の値、`+` のつなぎ方、型が持たない欄を書くスケルトン、数と日付の取り違え、`string` の書式、`format` の無い `optionalParameters`。訳の書式も同じ） | 鍵、差し込み、書式の名前（訳ならロケール） | 上の「数値の書式」と「日付の書式」（最後の 3 つは Issue #982 の Grill の 6 巡目）。実装の 3 つ目が足したもののうち、`explicitSign`、値、`+`、型が持たない欄（`DateOnly` に時刻、`TimeOnly` に日付、`DateTime` に時間帯）、`string` の書式、`format` の無い `optionalParameters` は 2026-12-05 にオーナーが決定（PR #1032 の問い 3〜7）。`DateOnly`・`TimeOnly` に時間帯、数と日付の取り違え、日付の `optionalParameters` は決定から続く（上の「実装の 3 つ目が置いた形」） |
  | XYLEM023 | Warning | ロケールが持たない複数形の区分を書いた（英語の `few`） | 鍵、ロケール、区分 | 下の「警告」 |
  | XYLEM024 | Warning | ロケールが要る区分が無い（ポーランド語の `few`）。その区分に届く値がすべて `=N` で拾われる時は出さない（上の「区分に届く値」） | 鍵、ロケール、区分 | 下の「警告」 |
  | XYLEM025 | Warning | 雛形に無いメッセージが訳にある。`@@x-xylem-untranslated` が雛形に無い鍵を挙げた時も含める | 鍵、ロケール | 前半は下の「警告」。後半は推奨 |
  | XYLEM026 | Warning | 翻訳漏れ（訳に無く、`@@x-xylem-untranslated` にも無い）。`MissingKeysAreUntranslated` の翻訳には出さない | 鍵、ロケール | 下の「翻訳漏れ」 |
  | XYLEM027 | Warning | ARB のロケールが CLDR の表の組に当たらない | ロケール | 上の「ARB のロケールと `CldrLocales`」 |
  | XYLEM028 | Error | `[assembly: MessageTranslations]` の誤り（型が別のアセンブリの辞書の基底でない、同じ辞書を 2 度挙げた、基底のアセンブリに整った `Template` が無い、`Directory` か `TemplateDirectory` が無い、プロジェクトのフォルダが分からない、`TemplateDirectory` に雛形の ARB が無い、`Directory` に ARB が無い、翻訳のロケールのクラスが、このアセンブリの宣言する辞書か、そのロケールのクラスと同じ名前（そのまま生成すると、2 つのクラスが 1 つの型に重なって CS0260 などになる。Issue #1192）） | 型、条件 | 決定（[PR #1044 の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)） |
  | XYLEM029 | Error | `[assembly: MessageLocales]` のタグが整った形でない | タグ | 決定（[PR #1044 の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)） |
  | XYLEM030 | Error | 2 つのアセンブリが、1 つの辞書に同じロケール（文字体系を補うと同じ地域も）を与える | 2 つのアセンブリ、辞書、ロケール | 決定（[PR #1044 の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)） |
  | XYLEM031 | Error | `Element` の差し込みが、文の最上位に無い（`plural`・`select`・`selectordinal` の中にある）か、あるロケールの訳に無いか、2 回以上ある | 鍵、ロケール、差し込み | 決定（行 B5 の設計の 3 つ目の PR #1352 の問い 3。上の「要素の差し込み」） |
  | XYLEM032 | Warning | `MissingKeysAreUntranslated` の翻訳のファイルが `@@x-xylem-untranslated` を持つ（生成器は読まない） | ロケール | 決定（[Issue #1518 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1518#issuecomment-7906205159)。下の「未翻訳の一覧を求める」） |
  | XYLEM140 | Error | LC4 の上書きのクラスが、差し込みのあるメッセージの文字列の版と書き手の版の片方だけを上書きした | クラス、メンバー | エラーにすることは上の「書き手の版を上書きする時」。アナライザーが調べることと番号は推奨（上の「調べる所」） |

  XYLEM028〜030 は、実装の 4 つ目（アセンブリをまたぐ辞書）が足した、16 項目の外の番号である（決定（[PR #1044 の問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344)））。XYLEM140 は、ARB でなく C# のクラスを調べるので、16 項目の外である。アプリの C# のコードを調べるので、アナライザーの番号（100 から。§2.2）の、メッセージの辞書の組の 14x の最初にする（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）。`@@x-xylem-untranslated` が、そのロケールで訳した鍵を挙げた時は、害が無いので警告しない（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）。
- **区分の一覧（Issue #982 の Grill でオーナーが決定）:** 上の区分の警告のために、ロケールごとの複数形と序数の区分の一覧を、`tools/CldrTableGen` が `XylemUI.Generators` にも書く。書いたファイルはコミットする。テストで、Core の `PluralRules` が返しうる区分と一致することを確かめる（下の「複数形」の「LC3 との関係」）。

**翻訳漏れ:**

あるロケールにメッセージが無い時は、そのロケールの子クラスがメンバーを上書きしないので、継いだ言語の子クラスの訳、それも無ければ基底の雛形の文になる（上の「基底のメンバーの本体」と「子クラスの継ぎ方」）。生成器はこれをビルドの警告にする。Flutter も雛形の文でメソッドを生成し、漏れを数えて報告する（`packages/flutter_tools/lib/src/localizations/gen_l10n.dart` 1033〜1038 行目）。このリポジトリは警告をエラーにするので（`engineering` の規則）、フレームワーク自身の翻訳では漏れがビルドを止める。わざと英語に落とすメッセージは、上の `@@x-xylem-untranslated` に書けば警告にしない（Issue #910 の Grill でオーナーが決定）。G1 の一覧は、生成したコード（`PrimitiveStrings.UntranslatedFor(Locale)`）から読む（下の「部品の文言」）。

- **`UntranslatedFor` を持つ辞書（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** `UntranslatedFor` は、`PrimitiveStrings` だけでなく、どの辞書にも生成する（上の「公開の形の例」の `AppStrings.UntranslatedFor`）。生成器は 1 つで、`PrimitiveStrings` もアプリの辞書と同じ属性で宣言するので、辞書の名前で分ける理由が無い。アプリも、自分の翻訳の進み具合を同じ口から読める。返すのは、そのロケールの ARB が `@@x-xylem-untranslated` に挙げた鍵で、ARB の順のままである。アプリが登録したロケール（上の「アセンブリをまたぐ辞書」）の一覧だけを返し、登録しないロケールは空である（実装の 4 つ目。[PR #1044 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1044#issuecomment-7432966344) から続く）。呼ばないアプリでは一覧が参照されないので、NativeAOT が落とす。生成器は一覧を `UntranslatedFor` だけが読む入れ子のクラスに置き、実装の 1 つ目が `benchmarks/XylemUI.E2E` の ILC のマップファイルで、一覧が残らないことを確かめた（`docs/benchmarks/lc3-messages.md` の「生成した辞書で測り直した回」）。実装の 4 つ目からは、一覧をロケールの `localeBundle` の入れ子のクラスに置き、`virtual` の `Untranslated` だけが読む。`benchmarks/MessagesRegistration` で、`UntranslatedFor` を呼ばない形では一覧が残らず、呼ぶ形では登録したロケールの一覧だけが残ることを確かめた（`docs/benchmarks/lc3-registration-size.md`）。

**決める前に測ること（Issue #910 の Grill でオーナーが決定。3 の時期は Issue #982 の Grill の 6 巡目でオーナーが改めた）:**

次の 3 つを測り、数を設計に書く。1 と 2 は上の「生成する API」を、3 は上の「アセンブリをまたぐ辞書」の登録の形を確かめる。

1 と 2 は、行 LC3 の設計の PR で、手で書いた辞書で測った。場面は `benchmarks/XylemUI.E2E` の `messages-switch`（と、組版をしない `messages-switch --same-text`）と `messages-plural`（`MessagesCost.cs`）で、窓を開かない（描かない target の木）。辞書は、生成するコードの代わりに手で書いた。抽象の基底が雛形の文を返す `virtual` のメンバーを持ち、`ja` の子クラスが上書きし、表ごとに 1 つの不変のオブジェクトを `Use()` のシグナルで返す（上の「不変のオブジェクトと `Use()`」）。生成器はメッセージごとに `virtual` のメンバーを 1 つ書くが、手書きの辞書は、番号を取る `virtual` のメソッド 1 つで 1,000 のメッセージを持つ。1 回の読みはどちらも仮想呼び出し 1 回で、手書きの辞書は配列から文字列を読み、生成したコードは文字列の定数を返す。この差は、生成したコードで測り直して確かめる。1 は行 LC3 の実装の 1 つ目が測り直した（下の「1 と 2 の結果」の「生成したコードで測り直した回」）。2 は `plural` が要るので、実装の 2 つ目が測り直す（2026-11-29 にオーナーが決定、Issue #982。下の「実装の PR の間の扱い」）。受け入れは NativeAOT の Release の数で見る（`bench` の規則）。

「生成する API」のうち、クラスの形、基底のメンバーの本体、子クラスの継ぎ方は Issue #982 の Grill で、`Use()` が返す不変のオブジェクトと書き手の版は Issue #910 の Grill で、1 と 2 の数より先に決まった。1 と 2 は、それらの決定を確かめる。数が下の条件に合わなければ、その決定を開き直してオーナーに持ち帰る。下の 1 と 2 の条件（1 フレームの予算と 0 バイト）は、2026-12-05 にオーナーが決定した（[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）。条件は、数と同じ行 LC3 の設計の PR で書いたので、数より先に書いたとは示せない。下の結果は、この条件に照らした読みで、決定のままにするかは、オーナーが条件と一緒に決める。

場面を流す前の見込み（`bench` の規則。`MessagesCost.cs` の頭の注釈）は次のとおりである。1 の切り替えは、1,000 個の葉の文字の形と組版をし直すので、葉 1 個に 1〜15 µs（行 S8b の文字の 1 行は、ループで 1.35 µs、フレームの最初の呼び出しで約 15 µs）、合わせて 2〜20 ms。2 の文字列の版は、葉ごと・フレームごとに約 40〜50 バイトの文字列（`"1,234 items"`）を確保し、書き手の版は 0 バイト。2 つの版の時間の差は、葉の組版よりずっと小さい。

1. **ロケールの切り替え（場面 `messages-switch`）:** 訳した文字の葉が 1,000 個ある木で、表の鍵を `en` と `ja` で交互に替えたフレーム。最初の切り替えと、20 回の後の 200 回の系列、1 フレームの確保、変化の無いフレームを測り、切り替えのたびに 1,000 個のメッセージが読まれたことを数える（読まれなければ場面が止まる）。確かめるのは、切り替えで `Use()` のオブジェクトを丸ごと替える形（上の「不変のオブジェクトと `Use()`」）である。切り替えのフレームの CPU の時間の p95 が、§11.3 の 1 フレームの予算（60 Hz で 16.6 ms、120 Hz で 8.33 ms）に収まれば、この形のままにする。収まらなければ、利用者が頼んだ切り替えで 1 フレーム落ちる。その時は時間を、メッセージを読む所と、葉の文字の形と組版とに分けて測る。読む所が目立てば、オブジェクトを丸ごと替える形を開き直す。形と組版が目立てば、`Use()` の形でなく、文字の葉の組版の行の問題として Issue にする。GPU の描画と Present も同じ予算に入る（§11.3）が、場面は描かないので、CPU の時間が収まっても、フレームが収まったとまでは言えない。変化の無いフレームは 0 バイトでなければならない（§11.3）。
2. **複数形の文字の割り当て（場面 `messages-plural`）:** 毎フレーム変わる数を `one {# item} other {# items}` の文で、文字列の版（`Elements.Text(Func<string>)`）と書き手の版（`Elements.Text(TextBuilder)`）に書く。葉は 1 個と 100 個で、それぞれ 1,000 フレームの時間の系列と 1 フレームの確保を測り、書いた数を数える。確かめるのは、差し込みのあるメッセージに書き手の版を生成する決定（上の「不変のオブジェクトと `Use()`」）である。書き手の版が 0 バイトで、文字列の版が葉ごと・フレームごとに文字列を確保すれば、書き手の版を生成する理由（フレームの経路で確保しない、§11.3）が数で立ち、決定のままにする。書き手の版も確保するなら、確保の元を突き止める。元が生成するメソッドの形にあれば、書き手の版の形を開き直す。

**1 と 2 の結果（2026-11-29、NativeAOT の Release、論理プロセッサ 2 に固定、各場面 3 回。場面のコードは 300e95c に `ThreadCycleTime` の宣言を足したもの（コミット `6f908c0`）。記録は `docs/benchmarks/lc3-messages.md`）:**

- **1:** 切り替えのフレーム（`Tables.Set` と `RunFrame`。CPU だけ）は、各回 200 回の p50 が 7.27〜7.69 ms、p95 が 8.25〜8.71 ms、p99 が 8.33〜9.47 ms、最大が 8.48〜11.70 ms だった。最初の切り替えは 6.22〜7.08 ms で、見込みの 2〜20 ms の内にある。切り替えのフレームの確保は 0 バイト、変化の無いフレーム（p50 0.1 µs）も 0 バイトで、どの切り替えでも 1,000 個のメッセージが読まれた。
  - **向き:** `en` への切り替え（各回 100 回）は p50 が 7.52〜8.25 ms、`ja` への切り替えは 5.36〜5.89 ms だった。1,000 個の文は、`en` が 28,890 文字、`ja` が 11,890 文字である。時間を文字数で分けてはいない。
  - **長い切り替え:** 各回の長い順に 3 回、合わせて 9 回は、どれも `en` への切り替えで、そのフレームの間に始まった GC は 0 回だった。UI スレッドのサイクル（`QueryThreadCycleTime`）は時間に比例して増えた（1 回目の最も長い 11.70 ms は、時間がその回の p50 の 1.52 倍、サイクルが 1.56 倍）。長い切り替えは、待ちやほかのスレッドに取られた時間でなく、UI スレッドの仕事で長い。この PR の最初のヘッド（98f3d34）の回の最大 16.23 ms は、サイクルを読んでいないので分けられず、上の回がそれに替わる。
  - **読む所と組版:** 葉が文字も言語も変えない場面（`messages-switch --same-text`。葉はメッセージを読み、雛形の文を自分の言語 `en` で出す）では、切り替えの p50 が 48.7〜48.9 µs、p95 が 51.8〜57.5 µs だった。メッセージを 1,000 個読むこととシグナルの仕事は、切り替えの 0.7% 以下で、残りの 99% 以上は葉の文字の形と組版である。
  - **条件に照らした読み:** p95 は、3 回とも 60 Hz の予算（16.6 ms）に収まった。120 Hz の予算（8.33 ms）には 3 回のうち 2 回（8.25 ms）が収まり、1 回（8.71 ms）が収まらなかった。上の条件の分かれ道では、読む所は目立たず、目立つのは文字の形と組版なので、`Use()` のオブジェクトを丸ごと替える形のままにし、組版の時間は文字の葉の組版の問題として扱う。今のロードマップに、この時間（葉 1 個に約 5〜8 µs の組み直し）を受け持つ行は無い。言語と文字が一度に変わる時の文字の葉の組み直しを測って詰める行を、テキストの行として足すことを推す（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）。切り替えは利用者が頼んだ時の 1 フレームで、定常のフレームではないので、行を立てずに受け入れる読み方もある。
  - **生成したコードで測り直した回（行 LC3 の実装の 1 つ目、2026-11-29、同じ条件で 3 回）:** 辞書を生成器が書いたコード（メッセージごとの `virtual` のプロパティ）に替えると、切り替えの p50 は 7.32〜7.48 ms、p95 は 8.18〜8.59 ms で、手書きの辞書の 3 回の幅の中にあった。確保は切り替えのフレームも変化の無いフレームも 0 バイトで、どの切り替えでも 1,000 個のメッセージが読まれた。`--same-text` の p50 は 72〜82 µs で、手書きの約 49 µs より増えた。増えた分は、場面が 1,000 のメンバーの 1 つを 1 つの間接の飛び（番号の `switch`）から選ぶことによる。読みだけを測ると、飛び先が 1,000 なら 1 回 13.5〜16.9 ns、同じコードで飛び先を 1 つにすると 2.0〜3.4 ns で、飛び先が 1 つなら、生成したメンバーの読み（1.35〜2.1 ns）は手書きの辞書（1.2〜2.5 ns）と同じ回の中で並んだ。費用は飛び先の数とそのコードの大きさで増え（10 から 250 の飛び先ではほぼ平らで、500 と 1,000 で増える）、順を並べ替えても 1.0〜1.9 ns しか変わらない。VTune のハードウェアの事象で数えると（飛び先 1,000 で読み 1 回 約 57 サイクル、飛び先 10 で約 20 サイクル、命令はどちらも約 42）、増えた約 36 サイクルのうち、間接分岐の予測の外れ（読み 1 回に約 0.7 回）の取り直しが約 11 サイクル、命令キャッシュの待ちが約 6.6 サイクルで、2 回目に前段の解読とスロットの割合を数えると、残りの約 18 サイクルは、解読器の幅の不足（約 5.3）、予測を外した推測で捨てた uop（約 5.9）、後段の待ち（約 6.3）、退いた命令（約 1.3）だった。予測を外すのは、ほとんど全部が `switch` の飛び先の表の飛びで、プロパティの仮想呼び出しではない。飛び先 1 から 10 の約 9 サイクルは、ループの検出器（LSD）を失い、uop キャッシュと解読器を行き来するようになった前段の損失（読み 1 回に 6.3 サイクル）だった。後段の約 6.3 サイクルの元（メモリか実行の依存か）は分けておらず、行 L10 で数える（2026-11-29 にオーナーが決定、Issue #982）。3 つの読み方を 1 つのプロセスで交互に流すと、番号の `switch` と手書きのフレームの差は 13.3〜24.7 µs で、読みだけの差（11.0〜15.7 µs）に近く、別々のプロセスの回の大きい差と、`switch` の回ごとの開き（79〜115 µs）は、読み方によらないプロセスごとの開きだった（プロセスごとに何が変わるかは分けておらず、元は帰していない）。アプリは葉ごとに自分のメンバーを書き、呼び出しの場所ごとの飛び先は 1 つなので、生成したコードの形は変えない。どちらでも切り替えの 1.5% 以下である。読み方は上と変わらない。ILC のマップファイルには、場面が読まない `SupportedLocales` の並びと `UntranslatedFor` の一覧が残らなかった（下の「`UntranslatedFor` を持つ辞書」）。記録は `docs/benchmarks/lc3-messages.md` の「生成した辞書で測り直した回」から「比べる基準が動いたこと」まで。2 の `messages-plural` は `plural` が要るので、生成器が `plural` を読む実装の 2 つ目で測り直す。
- **2:** 確保は 3 回とも同じ値だった。書き手の版は、1,000 フレームのうち 2 フレームが確保し（3,632 バイトと 7,528 バイト）、残りの 998 フレームは 0 バイトだった。文字列の版は、どのフレームも確保した。1 フレームの平均は、葉 1 個で 59.16 バイト、葉 100 個で 4,811.16 バイトで、葉 1 個・1 フレームに 48 バイトの文字列（見込みの 40〜50 バイトの内）と、書き手の版と同じ 11.16 バイトの和に当たる。
  - **2 フレームの確保:** 確保したフレームは、数を 1,000 から始めた回と 3,000 から始めた回で同じ番号（葉 1 個で 399 と 799、葉 100 個で 300 と 700）で、書いた数は違い、バイトも同じだった。文字列の版でも、同じフレームに同じバイトが文字列に足して乗った。どのフレームの窓でも GC は始まらず、背景 GC も終わらなかった。確保は 2 つの版のどちらのメソッドの形にもよらない。元は、百の位に 5 と 9 が初めて出た値（1,500 と 1,900、3,000 からは 3,500 と 3,900）で、その字形がその位置で初めてアトラスにラスタライズされたことである（§5.0.3「初めて出るグリフ」。Issue #1007 で `RunFrame` の段ごとに確保を挟んで確かめた）。定常のフレームの確保ではない。場面の暖機で各桁に 0〜9 を描いた後は、書き手の版はどのフレームも 0 バイトだった（`docs/benchmarks/lc3-messages.md`）。
  - **条件に照らした読み:** 確保の元が生成するメソッドの形に無いので、上の条件のとおり、差し込みのあるメッセージに書き手の版を生成する決定のままにする。
  - **生成したコードで測り直した回（行 LC3 の実装の 2 つ目、2026-11-30、同じ条件で 3 回）:** `messages-plural` の辞書を、生成器が `bench_en.arb`・`bench_ja.arb` の `itemCount`（`{count, plural, one {# item} other {# items}}`）から書いたコードに替えた。書き手の版は、葉 1 個でも 100 個でも、数を 1,000 からでも 3,000 からでも、どのフレームも 0 バイトだった。文字列の版は、葉 1 個・1 フレームに 48 バイト（文字列だけ）で、手書きの辞書の字形を暖機した回と同じである。読み方は上と変わらない。時間は、3 回ともほかのプロセスのテストが CPU を使っていたので比べない（記録は `docs/benchmarks/lc3-messages.md` の「生成した辞書で測り直した messages-plural」）。

3. **アセンブリをまたぐ辞書の大きさ:** 116 ロケールすべてを登録した時と、宣言したロケールだけを登録した時で、NativeAOT の実行ファイルの大きさを比べる。訳のデータには、Flutter の material の 150 メッセージを代わりに使う。測るのは、実装の 4 つ目（アセンブリをまたぐ辞書）の前で、登録の形はその後に決める（Issue #982 の Grill の 6 巡目でオーナーが決定）。116 個 × 150 メッセージの、生成したのと同じ形のコードは、実装の 1〜3 つ目の生成器で Flutter 3.47.8 の `packages/flutter_localizations/lib/src/l10n/material_*.arb` を変換して作る（同じ決定）。手書きの代わりでなく、測る対象そのもの（生成したコード）の大きさになる。3 が確かめるのは登録の形（上の「アセンブリをまたぐ辞書」）だけで、生成する API の形は 1 と 2 で確かめる。そのため、「決める前に」の順は、登録の形について守る。

**3 の結果（2026-12-05、NativeAOT の Release、win-x64。記録は `docs/benchmarks/lc3-locale-size.md`）:** Flutter の 150 個の鍵は、複数形の 3 組（各 3 個の鍵）が `plural` の 1 つのメッセージになり、144 個のメッセージになった（`benchmarks/MessagesSize/convert_material.py`）。計測のプログラム（`benchmarks/MessagesSize/`。どちらも `ea1118a9` にある）は、ロケールごとの作り方をモジュールの初期化子で表に登録し、登録したロケールのメッセージをすべて読む。

- **大きさ:** 登録しないプログラムが 975,360 バイト、`en` だけが 1,121,792 バイト、`en` と `ja` が 1,142,784 バイト、行 LC2 と同じ 10 ロケールが 1,324,544 バイト、116 ロケールすべてが 3,258,880 バイトだった。すべてを登録すると、`en` と `ja` だけの時より 2,116,096 バイト（2.02 MiB）大きい。10 ロケールから 116 ロケールへの増分は、1 ロケール平均 18,248 バイトで、差し込みのあるメッセージ（144 個のうち 10 個）の文字列の版と書き手の版のコードが約 6,850 バイト、文字列が約 3,520 バイトを占める。
- **登録しないロケール:** 登録しないロケールの子クラスは、実行ファイルに 1 つも残らなかった。ARB を 2 ファイルにして生成した時と、116 ファイルから 2 ロケールだけを登録した時は、同じ大きさで、ILC のマップの節も名前と長さがすべて同じだった。
- **固定の費用:** 最初の辞書（`en`）の +146,432 バイトは、登録の形によらず払う。Core の数の書式と複数形の規則、それが呼ぶ .NET の `decimal` の処理と列挙型の文字列化が大半を占める。
- **登録の形（オーナーが決定、2026-12-05、Issue #982 のコメント 7428113155）:** アプリの生成器が、アプリの宣言したロケールの分だけを登録する（下の「アセンブリをまたぐ辞書」の形のまま）。全部を登録する形（en と ja のアプリで +2.1 MB）と、機能の切り替えで落とす形は採らない。測った数は記録 `docs/benchmarks/lc3-locale-size.md` にある。

**書式（数値と日付）:**

- **書式のロケール（LC2 の Grill でオーナーが決定、Issue #853）:** 書式は、メッセージと同じ 1 つのロケール（解決したロケール）で出す。OS の地域の書式のロケール（Windows の `GetUserDefaultLocaleName`）は、2 つ目のロケールとしては持たない。持つと、アプリが宣言していないロケールの表まで要るようになり、宣言したロケールの表だけをバイナリに残す形（下の「表の持ち方」）と合わない。英語の表示で日本の地域設定、という利用者には、日付が英語圏の形で出る。
  - **OS から取るのは、24 時間表示かどうかだけである。** 別の値として持ち、時刻の表示にだけ使う。Flutter と同じ形である。Flutter は、言語は UI の言語の一覧だけを読み、地域設定からは、時刻の書式に `H` があるかだけを取り出し（Flutter 3.47.8 の `engine/src/flutter/shell/platform/windows/system_utils.cc` 101〜115 行目の `GetUserTimeFormat` と `Prefer24HourTime`）、`alwaysUse24HourFormat` として渡して（`engine/src/flutter/lib/ui/platform_dispatcher.dart` 1124〜1128 行目）、時刻の書式にだけ使う（`packages/flutter_localizations/lib/src/material_localizations.dart` 442〜447 行目）。XylemUI は、短い時刻の書式（`LOCALE_SSHORTTIME`）から読む（Issue #906 でオーナーが決定）。鍵が決めるのは短い時刻（`"jm"`）の形で、利用者は短い時刻を `HH:mm`、長い時刻を `h:mm:ss tt` にできるからである。Microsoft の「LOCALE_SSHORTTIME」の頁は、この値を「Windows 7 and later: Short time formatting string for the locale」とし、ふつうは長い時刻の書式から秒（"ss"）を除いて作る（"typically derived by removing the "ss" (seconds) value from the long time format pattern"）と書く（2026-11-21 に原文を確かめた）。同じ頁は、この値がセミコロンで区切った複数の書式を持ちうるとし、使うのは最初の値だと書く（"This constant can specify multiple formats in a semicolon-delimited list. However, the preferred short time format should be the first value listed."）。XylemUI は、最初の `;` の前の書式だけを読む（`h:mm tt;HH:mm` は 12 時間の書式）。単一引用符の中の `;` は、下の引用符の読み方のとおり文字で、区切りではない。Flutter 3.47.8 は長い時刻の書式（`LOCALE_STIMEFORMAT`）を読む（`system_utils.cc` 101〜115 行目）が、XylemUI は意図して変える。また、Flutter の `GetUserTimeFormat` は、`GetLocaleInfoEx` が書いた長さを使わず、100 文字のバッファの全部を文字列にするので、終わりの NUL の後ろの中身に `H` があると誤って 24 時間表示と読む。XylemUI は、戻り値の長さまでで切る（PR #854 のレビュー）。また、単一引用符で囲んだ文字は数えない（Issue #906 でオーナーが決定）。Microsoft の「Hour, Minute, and Second Format Pictures」は、単一引用符で囲んだ文字はそのまま表示し、引用符そのものは引用符を 2 つ続けて書く（`'abc''bar'` は `abc'bar`）と書き、`GetTimeFormatEx` の説明も、引用符で囲んだ文字は変えずに出すと書く。そのため `h'H'mm` は 12 時間の書式である。Flutter の `Prefer24HourTime`（`system_utils.cc` 113〜115 行目の `time_format.find(L"H")`）も、Avalonia 12.1.4 の `TimePicker`（`src/Avalonia.Controls/DateTimePickers/TimePicker.cs` 101〜102 行目の `timePattern.IndexOf("H")`）も、引用符の中の `H` を数えるが、XylemUI は意図して変える。引用符を開いて閉じない書式の扱いは、どちらの文書も書いていない（`GetTimeFormatEx` は、誤った書式でも誤りを返さず、できるだけの文字列を作るとだけ書く）。XylemUI は、閉じない引用符の後ろを終わりまで引用の中として読み、`H` を数えない。24 時間表示かどうかの値はシグナルにし、ほかの設定（文字の描き方、動きを減らす設定、言語の一覧）と同じく、`WM_SETTINGCHANGE` のたびに読み直す（PR #854 でオーナーが決定）。地域の設定を変えると、`lParam` が "intl" の `WM_SETTINGCHANGE` が届く（上の「OS の変更」）。Avalonia は .NET の地域のカルチャで整形するが、XylemUI はカルチャを使わない（§0.1）。
- **既定の数字（LC2 の Grill の 2 巡目でオーナーが決定、Issue #860）:** 数字は、CLDR がそのロケールの既定とする数字で出す（アラビア語ならアラビア・インド数字）。Flutter の日付のデータも、アラビア語とペルシャ語で固有の数字を持つ（`packages/flutter_localizations/lib/src/l10n/generated_date_localizations.dart` 334・3639 行目の `ZERODIGIT`）。ロケールの `-u-nu-` で上書きする口は持たない（上の「値」）。
- **表の持ち方（CLDR のスパイク（PR #870）の後でオーナーが決定）:** パッケージは CLDR の全部のロケールの表を持つ。アプリは宣言したロケールだけを参照し、参照しないロケールの表は NativeAOT が落とす。測り方を決めたのは LC2 の Grill の 2 巡目である（Issue #860）。spike（Issue #862、記録は `docs/benchmarks/lc2-cldr-size.md`）は、宣言したロケールの分だけをソースに入れる形と、420 個の全部を入れて宣言したロケールだけを参照する形を比べた。ロケール 1 個でも 10 個でも、2 つの形の実行ファイルは 1 バイトも違わなかった。ILC のマップファイルで数えたデータの増分も、参照したロケールの生のデータの大きさと一致した。複数形・数値・日付の 3 つの表は、10 個で約 28 KB（108,544 − 80,384 バイト）、420 個の全部で 613,376 バイト（693,760 − 80,384）である。Flutter は、日付のデータを 98 ロケールの全部について持つ（同じファイルの 13 行目の `dateSymbols` の表）。
- **並べ替え（同じ Grill）:** 文字列の並べ替えと比較は Ordinal のままにする（§0.1）。ロケールに合わせた並べ替え（CLDR の照合の表）は、行 LC2 の範囲（複数形、数値、日付）と独立で、表が大きいので、ロードマップの行 CL1 に分ける。zed は、数字の並びを数として比べ、ほかの文字は大文字と小文字を区別せずに比べる自然順を持つ（zed v1.25.3 の `crates/util/src/paths.rs` 960〜966 行目の `natural_sort` の説明）。Avalonia の `AutoCompleteBox` は、候補の絞り込み（並べ替えではない）で、カルチャで比べる形と Ordinal で比べる形の両方を持ち、使う側が選ぶ（Avalonia 12.1.4 の `src/Avalonia.Controls/AutoCompleteBox/AutoCompleteBox.cs` 1845〜1849・1896〜1899 行目の `StringComparison.CurrentCulture`。PR #854 のレビュー）。Avalonia の並べ替えそのもの（`DataGrid` など）と、Flutter に並べ替えの仕組みが無いことは、まだ読んでいない。行 CL1 の Grill で読む。
- **出所:** CLDR から作った表をパッケージに入れ、アプリのバイナリには、アプリが参照したロケールの分だけが残る（上の「表の持ち方」）。どの OS でも同じ結果になる。Flutter も `package:intl` のデータをアプリに入れている（`packages/flutter_localizations/pubspec.yaml` 16 行目、`lib/src/material_localizations.dart` 197 行目の `dateSymbols.FIRSTDAYOFWEEK`）。
- **範囲:**
  - 複数形と序数の規則（区分は `zero`・`one`・`two`・`few`・`many`・`other`。LDML 第 3 部「Language Plural Rules」）
  - 数値: 小数、百分率、通貨、短縮（1.2万、1.2K）
  - 数値の解析（行 B9 の数値の欄が使う。LC2 の Grill の 3 巡目でオーナーが決定、Issue #863）
  - 日付と時刻: Flutter の `DateFormat` と同じスケルトンの組、月・曜日・午前と午後の名前、週の始まり
  - 短い日付の解析（B12 の日付の入力欄が使う）
  - 期間の書式、日付と時刻をつなぐパターン、日時の文字の解析、最初の週の最小の日数と週の番号、週末の曜日、通貨の記号、時間帯のスケルトンの GMT からの差（下の「範囲に足したもの」。Issue #880 の Grill でオーナーが決定）
  - 地域から文字体系を補う表（上の「解決」）
- **暦:** グレゴリオ暦だけ。Flutter の `intl` も Avalonia の Calendar（`src/Avalonia.Controls/Calendar/DateTimeHelper.cs` 84〜107 行目）も、グレゴリオ暦だけで描く。行 B12 の日付と時刻の部品もグレゴリオ暦だけにし、和暦や仏暦の行は今は立てない（行 B12 の Grill の 1 巡目でオーナーが決定、Issue #1002。§13.1「日付と時刻の組」）。
- **費用:** spike の計測（`docs/benchmarks/lc2-cldr-size.md`、CLDR 49.0.0、NativeAOT の Release、win-x64）で、実行ファイルの増分は、複数形・数値・日付の 3 つの表がロケール 1 個で 2,560 バイト（82,944 − 80,384）、10 個で約 28 KB、420 個で 613,376 バイトである。likelySubtags は、全部の値の表（7,868 件）なら、ロケールの数に依らず 80,384 バイトである。実装は文字体系だけに縮めた表（7,405 件）を入れ、データは 37,505 バイト、引くコードなどを合わせて 39,146 バイトである（同じ記録の「文字体系だけの likelySubtags」、PR #936）。spike が入れなかったもののうち、期間の書式と通貨の記号は実装の前に測り（下の「実装の前に測ること」）、週末の曜日、`gmtFormat`、表を読んで整形するコードは、実装の PR が同じ方法で測って書く。

**表の作り方:**

- **ツール:** `tools/CldrTableGen`（C# のコンソール。LC1 の `tools/LanguageSubtagGen` と同じ扱い）が、cldr-json の json-full の zip を展開せずに読み、表の C# を `src/XylemUI.Core/Localization/Cldr/` に書く。生成したコードはリポジトリに置き、ゲート（`./build.ps1`）はツールを走らせない。
- **CLDR の版:** 49.0.0 に固定する（`cldr-49.0.0-json-full.zip`、SHA-256 `3B1F5D684D29C541D3ACF91FE834B3FE36AE0F34775E3EE50E93558BF14CA174`、spike と同じ）。版、URL、SHA-256 は、`tools/UnicodeTableGen` の UCD と同じく `vendor/versions.lock` に 1 行で書く。ツールは zip の SHA-256 を確かめ、合わなければ止まる。生成したファイルの先頭に、版、SHA-256、Unicode のライセンスの表示（§9）を書く。版を上げる時は、ツールを走らせ直す PR を出し、ロケールの数と、10 個と全部の時の増分を書く。
- **ロケールの組（Issue #880 の Grill でオーナーが決定）:** CLDR の `coverageLevels.json` で網羅の水準が modern のロケールのうち、数値と日付の両方のファイルを持つもの（CLDR 49 で 420 個）と、`root`（CLDR の根のロケール）と、行 LC4 の 82 言語（Flutter 3.47.8 の `packages/flutter_localizations/lib/src/l10n/generated_material_localizations.dart` 46518〜46601 行目の `kMaterialSupportedLanguages`）のうち 420 個に無いものである。spike の 420 個の言語と比べると、82 言語のうち `bo`、`gsw`、`nb`、`tl`、`ug` の 5 つが無かった。cldr-json 49.0.0 で確かめたことは、次のとおりである（PR #884 のレビュー）。
  - **`nb`、`bo`、`gsw`、`ug`:** どれも `cldr-numbers-full/main/<言語>/numbers.json` と `cldr-dates-full/main/<言語>/ca-gregorian.json` を持つ。ツールは、この 4 つを、ほかのロケールと同じく自分のデータから作る（`CldrLocales.Nb` など）。`nb` の親は `no` である（`parentLocales.json`）が、json-full のファイルは親から受け継ぐ値を全部持つので、`nb` の表はそれだけで足りる。
  - **`tl`:** 数値と日付のファイルを持たない。`cldr-core/supplemental/aliases.json` の `languageAlias` が `tl` を `fil` に読み替える（理由は legacy）。LC1 の `Locale` は IANA の登録簿だけで読み替え、`tl` は登録簿で廃止されていないので、OS の `tl-PH` は `tl` のままで、`fil` の表の `Locale` と一致しない。そこでツールは、`CldrLocales.Tl` を、`fil` の表に `tl` のタグを付けた入口として書く。別名の入口が要るのは、82 言語のうち `tl` だけである。
  - **変種を持つロケールは入れない（PR #884 のレビューの後、Issue #880 の Grill でオーナーが決定）:** 420 個のうち、タグに変種を持つのは `be-tarask`、`ca-ES-valencia`、`el-polyton` の 3 つである（spike の `manifest.json` の一覧から数えた）。`Locale` は変種を読んで捨てる（上の「値」）ので、この 3 つの表は `be`、`ca-ES`、`el` の表と見分けられない。そこで組から外す。OS のタグ `ca-ES-valencia` は `ca-ES` として読まれ、上の「解決」で `ca` などの宣言したロケールに解決する（`be-tarask` は `be`、`el-polyton` は `el`）。
  - **数:** 表は、420 − 3 = 417 個と 4 つの言語の 421 個と `root` である。`CldrLocales` の入口は、421 個の表と `tl` の 422 個で、`root` は `LocaleData.Root` である。420 と 3 は spike の一覧から数えた値である。4 つの言語が数値と日付のファイルを持ち、変種を持たないことは、cldr-json 49.0.0 で確かめた事実（PR #884 のレビュー）による。ツールは、この数を数えて出力に書き、テストが固定する。spike の 420 個に、`root` と、この 4 つと、`tl` の入口は入っていないので、その大きさは実装の PR が測る。json-full の `availableLocales.json` の modern の一覧は空なので、`coverageLevels.json` を使う（spike で確かめた）。json-full のロケールのファイルは、親から受け継ぐ値を全部持つので、1 つのロケールの表はそれだけで足りる。
- **ロケールごとの値を決める地域:** 週の始まりと、12 時間か 24 時間かの既定は、CLDR では地域ごとの値（`weekData`、`timeData`）である。ツールは、ロケールのタグに地域が無ければ、上の推定で補った地域で引く（`ja` は `JP`）。`timeData` は、言語と地域の組を先に引く（下の「`timeData` の引き方」）。実行時には引かない。UTS #35 第 1 部の「Region-Priority Inheritance」も、週の値のような地域ごとの値について、地域の無いロケールを likely subtags で補ってから引くと書く（"If, after performing step 1, the locale is missing the region subtag (language or language_script), the region subtag should be filled in from likely subtags data."）。
  - **`weekData` に無い地域:** `001`（世界）の値を使う（`es-419` の週は月曜から）。第 4 部の「Week Data」は "For most elements, the default is provided by the element with territories="001"" と書く。
  - **`root` の週（PR #925 でオーナーが決定）:** `root`（`LocaleData.Root`）は、地域 `001` の値を持つ。CLDR 49 では、月曜始まり、最小の日数 1、週末は土曜から日曜である。上の「Region-Priority Inheritance」の手順をそのまま `und` に当てると、`und` の likely subtags は `en-Latn-US` なので、地域は `US`（日曜始まり）になる。`root` は、特定の言語と地域を指さない表なので、推定で米国の値を選ばず、データが世界に与える値にする。spike（Issue #887）も `001` で数えた。
- **スケルトンの書式:** Flutter のスケルトン 41 個（`packages/flutter_tools/lib/src/localizations/gen_l10n_types.dart` 31〜73 行目の `validDateFormats`）の書式をロケールごとに出す。`j` を含む 7 個は、言語と地域の既定（`timeData` の `_preferred`。下の「`timeData` の引き方」）の書式を持ち、24 時間の書式がそれと違う時だけ、24 時間の書式も持つ（Issue #906 でオーナーが決定）。既定が 24 時間の地域（`ja`）の 12 時間の書式は、どの API からも届かない（下の「12 時間か 24 時間か」）ので持たない。CLDR の `availableFormats` に無いスケルトン（spike では 20,160 個のうち 5,650 個）は、UTS #35 第 4 部の「Matching Skeletons」の手順で、近いスケルトンから作る。spike は長さの近い書式で埋めただけである。
  - **近さと長さ合わせ:** ICU の `DateTimePatternGenerator` の値に従う。2026-11-21 に、ICU の main の `icu4c/source/i18n/dtptngen.cpp`・`dtptngen_impl.h` と、CLDR 49 の版の UTS #35 第 4 部（tr35-dates）を読んで確かめた。書式の骨格が要求に無い欄を持てば 0x10000（`EXTRA_FIELD`）、要求の欄を持たなければ 0x1000（`MISSING_FIELD`）を距離に足す。欄の種類が同じで形が違えば近く、`MMM` と `MMMM` の差は 1、`v` と `z` の差は 0x20 である。選んだ書式の欄の長さは要求に合わせる。要求の `E` が 1 文字か 2 文字なら、3 文字と見なす（ICU の `adjustFieldTypes` の「1-3 for E are equivalent to 3」。Issue #906 でオーナーが決定）。CLDR 49 の `nb`・`nn`・`no` の `availableFormats` は `E` を `cccccc`（短い名前）とするので、`E` は略した名前の `ccc`（`tir.`）になる。ほかのロケールの `E`（1,726 か所）は `EEE` になり、書く文字は変わらない。ただし時・分・秒の長さは合わせない。`availableFormats` の項目（骨格を与えられた項目）では、骨格の欄がすでに要求の長さの時と、パターンの欄と要求の欄で数字の形と文字の形が違う時も合わせない（`ja` の `LLLL` は `M月` のまま）。標準の書式と canonical items は骨格を与えられていないので、ICU と同じく、この 2 つの例外を当てない。要求の年が 2 桁でなければ、2 桁の年の骨格（`en` の `yyMMMd`）は候補にしない（ICU の main の `yearLengthIsCompatible`。ICU 78 には無く、CLDR 49 の出力はどちらでも同じ）。骨格の無い記号（`GyQMwWEDFdaHmsSv`）は、その記号だけの書式として足す（ICU の canonical items。`dtptngen.cpp` 140〜145 行目の `Canonical_Items`。`QQQ`・`m`・`s` はこれで決まる）。
  - **ロケールの標準の書式（Issue #906 でオーナーが決定）:** `ca-gregorian.json` の `dateFormats` と `timeFormats`（full・long・medium・short の 8 個）も候補に入れる。ICU の `DateTimePatternGenerator::addICUPatterns` と同じである。パターンの欄から骨格を作り（`EEEE d MMMM, y` は `yMMMMEEEEd`）、ICU と同じ順と衝突の規則で足す。ICU は、canonical items、標準の書式（時刻の 4 つ、日付の 4 つの順）、`availableFormats`（ロケールの資源の表なので、骨格のバイトの順）の順に足す。標準の書式は、同じ基の骨格（base skeleton）の項目が先にあれば足さない。`availableFormats` の項目は、基と、欄ごとの形がどちらも同じ項目を、その場で置き換える（ICU の `PatternMap::getDuplicateElem`）。基が同じでも形の違う標準の書式（`d` と `dd` など）は残る。基の骨格は、ICU の `DateTimeMatcher::set` の `baseOriginal` と同じく、欄ごとにその形の最短の長さで記号を並べたものである（`M` と `MM` は同じ基、`MMM` と `MMMM` は別の基）。欄の表に無い記号を持つパターンと、同じ種類の欄を 2 つ持つパターンは足さない。標準の書式を入れる前の版（PR #951 の 1 回目のレビューの前の `13f74a8`。同じ距離を、長さを合わせた後のパターンの近さで選んでいた）と比べると、CLDR 49 の 57 か所（54 ロケールの `yMMMMEEEEd`、`gsw`・`kk-Arab`・`ug` の `yMMMMd`。56 ロケール）が変わり、ICU と同じになる。標準の書式が無いまま ICU の順で選ぶと、`ky` と 11 の `pt` のロケールの `yMMMMEEEEd` が数字だけの `EEEE, d/MM/y` になるので、その形と比べると 68 か所、67 ロケールである（`ha` の `yMMMMEEEEd` は `EEEE d MMMM, y`、`gsw` の `yMMMMd` は `d. MMMM y`）。
  - **同じ距離（Issue #906 でオーナーが決定）:** 距離の同じ書式が 2 つ以上あれば、ICU と同じく、先に見つけた書式を選ぶ。順は ICU の `PatternMap` をたどる順で、基の骨格の最初の文字（`A`〜`Z`、`a`〜`z`）ごとに、足した順である（`DateTimePatternGenerator::getBestRaw`）。前の決定（長さを合わせた後のパターンが要求に近いものを先にし、次に骨格の序数順）は、標準の書式を候補に入れる前は、`pt-PT` など 11 ロケールの `yMMMMEEEEd` を数字の月（`EEEE, d/MM/y`）にしないために入れた。標準の書式を入れた後は、その書式が距離 0 で選ばれる。生成し直して 20,256 か所（422 の表、41 の骨格と 24 時間の 7）を比べると、ICU の順でも前の規則でも、選ぶ書式は同じだった（PR #951 のレビューの計算と、2 つの規則で生成した表の比べ）。`ja` と `ko` の `MMMMEEEEd` は `M月d日EEEE` で、Flutter の `intl` のデータと同じである。
  - **午前と午後の欄の記号（Issue #906 でオーナーが決定）:** 年・月・曜日と時は、書式のパターンの記号を残す。午前と午後の欄（`a`・`b`・`B`）と時間帯の欄（`z`・`v`）は、要求の記号にする。ICU の `adjustFieldTypes`（`dtptngen.cpp`）と同じである。`j` は午前と午後の欄 `a` を要求するので、`zh-Hant` の `Bh:mm` は `ah:mm` になり、7 時 3 分は `上午7:03` である。この結果、CLDR 49 の表のどのパターンも `B`（flexible day periods）を持たないので、XylemUI は `B` を書かない。ツールは `B` の欄を持つパターンで止まる。
  - **`timeData` の引き方（PR #951 のレビュー）:** `j` の記号は、`timeData` を、ロケールの言語と地域の組（`en-001`、`fr-CA`）、地域、世界（`001`）の順に引いて決める。ICU の `DateTimePatternGenerator::getAllowedHourFormats`（`dtptngen.cpp`）と同じ順である。CLDR 49 の `001` は `H` だが `en-001` は `h` なので、`en-001` の `jm` は `h:mm a` である。`CA` は `h` だが `fr-CA` は `H` なので、`fr-CA` の `jm` は `HH 'h' mm` である。
  - **足りない欄（`appendItems`）:** 実装しない（Issue #906 でオーナーが決定）。CLDR 49 の 41 個は、全部のロケールで要らない（実装の 5 つ目で確かめた）。要るスケルトンがあれば、ツールが止まる。
  - **週の年（同じ決定）:** `gd` の `yMMM` は、CLDR のデータが `LLL Y`（`Y` は週の年）なので、そのとおり週の年で書く。2027 年 1 月 1 日は `Faoi 2026` である。
- **複数形の規則（Issue #880 の Grill でオーナーが決定）:** 規則（`n % 10 = 1 and n % 100 != 11` など）は、ツールが C# のメソッドに変える。実行時に規則の文を解釈しない。同じ規則の組は 1 つのメソッドを共有する。組の数はツールが数え、テストで固定する（spike の README は、420 個のロケールに 52 組と書く。この数は main の `docs/benchmarks/lc2-cldr-size.md` には無く、ブランチ `spike/862-cldr-size` の `spike/CldrSize/README.md` にある）。spike は規則の文を入れる形で測った（同じ README で、全部の文が 5,340 バイト）ので、実装の PR は、メソッドの形の増分を同じ方法で測り、文の形と並べて書く。
  - **ロケールの規則の引き方（PR #925 でオーナーが決定）:** ツールは、ロケールのタグで `plurals.json` と `ordinals.json` を引き、無ければ、`parentLocales.json` の複数形の親（`plurals`）に挙がっていればその親で、挙がっていなければタグを後ろから 1 つ切り詰めて引き直す。どれにも無ければ `und`（root の規則）にする。UTS #35 第 1 部の「Parent Locales」の "Following the inheritance path, using parentLocale where available and otherwise truncating the locale, must always lead eventually to the root locale." のとおりである。そのため、`pt-AO` と `pt-MZ` は `pt` の規則（`one` は `i = 0..1`）、つまりブラジルの形で選び、0 が `one` になる。`pt-PT` の規則（`one` は `i = 1 and v = 0`、0 は `other`）ではない。`pt-AO` の main の親は `pt-PT` である（`parentLocales.json` の `parentLocale`）が、複数形には使わない。UTS #35 第 1 部（CLDR 49 の版、tr35-79）の「Parent Locales」は、部品ごとの親について "the component-specific parent locales are now not merged, but instead are treated as stand-alone." と書き、文字体系の規則（`nonlikelyScript`）について "It is not used to components where text is not mixed, such as the collations component or the plurals component." と書く。CLDR 49 の `parentLocales.json` の `plurals` は空なので、今の版で働くのは同じ節の基本の形 "The basic inheritance model for locales of the form lang_script_region_variant1_…variantN is to truncate from the end." だけである。後の版で `plurals` に項目が入れば、ツールはそれに従う。第 3 部の「Language Plural Rules」は、規則をロケールの一覧（`pluralRules` の `locales`）で与え、親のたどり方は書いていない。どちらも節の全文を読んだ。ICU と Flutter の `intl` の引き方は読んでいない。テストは、`pt`・`pt-AO` で 0 が `one`、`pt-PT` で `other` になることを確かめる。
  - **範囲は整数の時だけ当たる:** 規則の `=` と `!=` の範囲（`n % 100 = 3..10`）は、値が整数の時だけ当たる（`ar` の 3 は `few`、3.5 は `other`）。第 3 部の同じ節は、`=` を古い `in` と同じ関係として書き（`in_relation = expr (('not')? 'in' | '=' | '!=') range_list`）、"The difference between in and within is that in only includes integers in the specified range, while within includes all values." と書く。
- **置く所（同じ Grill）:** 表は `XylemUI.Core` に置く。`Locale` と `Localization.Resolve` が Core にあり、`Resolve` が likelySubtags の表を読むからである。JIT で動かす開発のビルドでは、`XylemUI.Core.dll` が表の分だけ大きくなる。目安は、spike の README（ブランチ `spike/862-cldr-size` の `spike/CldrSize/README.md`。main の記録には無い）が書く、420 個の全部を参照した時の生のデータ（重複を除き、likelySubtags を含む）の 655,130 バイトである。これは参照したデータのバイト数で、DLL の増分を測った値ではない。DLL の増分は実装の PR が測る。NativeAOT の実行ファイルには、参照した分だけが残る。
- **一緒に置かない:** ロケールの名前から表を引く辞書は置かない。辞書が参照されると、全部のロケールが残る。全部のロケールを並べた一覧（下の `CldrLocales.All`）は、それだけを持つ別のクラスに置き、`All` を呼んだ時にだけ参照される形にする。同じ理由で、全部のロケールに触れる静的コンストラクターも置かない。

**宣言と参照:**

- **ロケールごとの入口:** ツールは、ロケールごとに `LocaleData` を継承した内部のクラスを 1 つ書く。表は、そのクラスの中の、式の本体で書いた `static ReadOnlySpan<byte>` のプロパティである（spike の形 (b)）。公開の入口は `CldrLocales` の静的なプロパティで、ロケールごとに 1 つ、`public static LocaleData Ja => CldrJa.Instance;` の形で書く。インスタンスは、そのクラス自身の静的な欄に持つ。
- **宣言が参照になる:** アプリは `WindowOptions.SupportedLocales = [CldrLocales.En, CldrLocales.Ja]` と書く。この 2 つのプロパティを呼ぶコードが、その 2 つのクラスと表を参照する。参照の無いクラスと表は、NativeAOT が落とす。spike は、プロパティを `switch` で参照する形で、落ちることを確かめた。クラスに分けた形で同じに落ちるかは、実装の PR が ILC のマップファイルで確かめる。
- **全部が要るアプリ:** 利用者が任意の言語を選べるアプリは、`CldrLocales.All`（全部のロケールの一覧）を渡す。全部が残り、増分は 613,376 バイトである（上の「費用」）。
- **名前:** プロパティの名前は、タグの副タグをつないだもの（`En`、`EnGB`、`ZhHant`、`ZhHantHK`、`SrLatn`、`Es419`）である。`root` は `LocaleData.Root` にする。
- **CLDR に無いロケール:** 表の組に無いロケール（`tlh`、`en-RU` など。spike の 420 個の一覧で確かめた）を宣言するアプリは、`CldrLocales.En.WithLocale(Locale.Parse("en-RU"))` のように、別のロケールの表に自分のタグを付けて宣言する。解決と文字の言語はそのタグで、書式は渡した表で出す。地域ごとの値（週の始まり、最小の日数、週末、12 時間か 24 時間か）も渡した表のもので、タグの地域からは引き直さない。`en` の表は地域 `US` の値を持つので、`en-RU` の週は日曜から始まる（ロシアの値ではない）。地域の値が要るアプリは、その地域の値を持つロケールの表（`CldrLocales.Ru`。推定した地域 `RU` の値を持つ）を渡す。

**表の無い時:**

- **アプリが何も宣言しない時:** LC1 のとおり、解決したロケールは OS の 1 番目の言語である（上の「文字の既定の言語」）。参照した表が無いので、書式は `root` の表で出す。`root` は、ウィンドウを持つアプリがいつも参照する。OS の言語の表を黙って入れはしない。入れると、宣言しないアプリにも全部の表が残る。
- **差し替えの関数が、宣言に無いロケールを返した時:** 表の鍵には、宣言した表のうち、`Locale` が等しいものを置く。無ければ、言語が同じで推定した文字体系が同じもの、それも無ければ `root` を置く。文字体系を推定できない 2 つ（likelySubtags の表に無い言語の `xx` と `xx-YY` など）は、同じ文字体系とみなさず、`root` を置く。上の「解決」で、推定した文字体系が同じ対応ロケールを先に探す手順も、推定できない時は文字体系を見ない（`Localization.Resolve`）ので、それと揃える（Issue #906 でオーナーが決定）。
- **Flutter との違い:** Flutter は、ロケールの名前、言語コード、`intl` の既定のロケールの順に `DateFormat` と `NumberFormat` のデータを探す（`packages/flutter_localizations/lib/src/material_localizations.dart` 751〜775・779〜788 行目）。`intl` の既定のロケールが何かは、`intl` が `.repos` に無いので読んでいない。

**配り方:**

- **表の鍵:** `Localization.Data`（`Context<IReadOnlySignal<LocaleData>>`）を足す。ウィンドウが根で、解決したロケールの表を置く。ウィンドウと `Localization.Provide`（上の「差し替え」）は、2 つの鍵を同じシグナルから置くので、ロケールの鍵（`Localization.Locale`）の値は、表の鍵の値の `Locale` と食い違わない。アプリが `Localization.Locale.Provide` でロケールの鍵だけを置くと、書式は外側の表のままになる。既定値は無く、ロケールの鍵と同じく、ウィンドウの外で読むと例外になる。
  - **表のタグ（Issue #906 でオーナーが決定）:** ウィンドウが選んだ表（下の「表の無い時」の、宣言に無いロケールの時の表と `root`）の `Locale` が解決したロケールと違う時は、表の鍵に `WithLocale(解決したロケール)` を置く。そうしないと、ロケールの鍵と表の鍵の `Locale` が食い違う。何も宣言しないアプリの文字の言語は、LC1 のとおり OS の言語のままである。解決したロケールと選んだ表が前と同じなら、前と同じオブジェクトを置き、シグナルは変わらない。
  - **ロケールのシグナルは表のシグナルごとに 1 つ（Issue #906 でオーナーが決定）:** `Localization.Provide` は、ロケールの鍵のシグナルを、表のシグナルから作る `Computed` にし、表のシグナルごとに 1 つを持ち続ける（`ConditionalWeakTable`）。呼ぶたびに作ると、既定の言語の文字を整形し直す Effect（上の「整形し直す仕組み」。ロケールのシグナル 1 つにつき 1 つで、ウィンドウが閉じるまで残る）が、`Provide` を呼ぶたびに増える。
  - **表の等しさ（Issue #906 でオーナーが決定）:** `LocaleData` は `Equals` を上書きしない。表のシグナルは参照で比べ、別のオブジェクトを入れれば、同じロケールの表でも表を読む所は走り直す（ロケールの鍵を読む所は、ロケールが同じなら走らない）。
- **24 時間表示の鍵:** `Localization.Use24HourFormat`（`Context<IReadOnlySignal<bool>>`）を足す。ウィンドウが根で置く。Windows では、上の「書式のロケール」のとおり `GetLocaleInfoEx` の短い時刻の書式（`LOCALE_SSHORTTIME`。一覧なら最初の書式）に `H` があるかで決め、`WM_SETTINGCHANGE` のたびに読み直す。ヘッドレスは `HeadlessOptions.Use24HourFormat`（既定は `false`）を最初の値にし、走らせる PC に依らない。動いている間に変えるには `HeadlessApp.SetUse24HourFormat(bool)` を呼ぶ（PR #884 のレビューの後、Issue #880 の Grill でオーナーが決定）。OS の言語の一覧の `HeadlessApp.SetSystemLocales`（`src/XylemUI.Testing/HeadlessApp.cs` 520〜526 行目）と同じ形で、デスクトップのウィンドウが `WM_SETTINGCHANGE` で読み直す時と同じく、シグナルに値を入れ、変わった時だけ読んでいる所が走り直し、その後に溜まった仕事を流す。`SetSystemLocales` に前と等しい一覧（タグとその順が同じ）を渡すと、何も知らせず、アプリの `HeadlessOptions.ResolveLocale` も走らない（行 PL1 の PR 5、Issue #945。それより前は、呼ぶたびに走っていた）。`SetSystemLocales` と同じく、破棄した後は `ObjectDisposedException`、UI スレッドの外では `InvalidOperationException` である（同じファイル 834〜838 行目の `VerifyRunning`）。Linux と macOS で読む口は、その OS の host の行（Linux は P04、macOS は P06）で、OS の言語の一覧と一緒に入れる。

**複数形:**

- **区分:** `PluralCategory`（`Zero`・`One`・`Two`・`Few`・`Many`・`Other`）。複数形（cardinal）と序数（ordinal）の 2 つの規則を、ロケールごとに持つ。規則に無い区分は返さない。
- **数の渡し方:** 規則は、数の絶対値（`n`）、整数の部分（`i`）、見える小数の桁の数（`v`、`w`）と値（`f`、`t`）、短縮の指数（`c`）で決まる（UTS #35 第 3 部（CLDR 49 の版）の「Plural Operand Meanings」の表）。見える小数の桁で区分が変わる（英語の `1` は `one`、`1.0` は `other`）ので、小数は `decimal` で受け、`decimal` の桁（`1.0m` の 1 桁）を見える桁にする。`double` は受けない。見える桁が決まらないからである。書式で桁を決めた数は、その書式の `Round` を通してから渡す。短縮の書式は、区分を選ぶ時に短縮の指数を 0 にする（下の「短縮のパターンの選び方」）。
- **LC3 との関係:** LC3 の生成器は、`plural` と `selectordinal` の区分を、生成したメソッドの中でこの `PluralRules` で選ぶ。ロケールがどの区分を使うかの一覧は、`tools/CldrTableGen` が `XylemUI.Generators` にも書き、生成器が区分の警告に使う。書いたファイルはコミットし、Core の `PluralRules` と一致することをテストで確かめる（Issue #982 の Grill でオーナーが決定。上の「メッセージの辞書」の「診断」）。

**数値:**

- **書式:** 小数、百分率、通貨、短縮（短い形と長い形）の 4 つ。記号（小数点、桁区切り、マイナス、百分率など）と数字は、ロケールの既定の数字の種類のものである（上の「既定の数字」）。桁区切りの位置は、CLDR のパターン（インドの `#,##,##0.###` など）と `minimumGroupingDigits` に従う。
- **作り方:** 数字の並びは、不変カルチャの `TryFormat`（`InvariantGlobalization=true` でも使える）で作り、記号と数字をロケールのものに置き換え、桁区切りを入れる。丸めは偶数への丸め（`MidpointRounding.ToEven`）である。不変カルチャの `TryFormat` の書式文字列（`"F2"` など）は 0 から遠い方へ丸める（`0.125m` の `"F2"` は `0.13`）ので、書式文字列で丸めない。先に `decimal.Round(value, digits, MidpointRounding.ToEven)` で最大の小数の桁に丸め、その値の数字の並びを作る。`0.125` は 2 桁で `0.12` になる。`Round`（下のコード）も同じ丸めを返す。
  - **`double` の丸め（PR #944 のレビューの後、Issue #906 でオーナーが決定）:** `double` は、読み戻すと同じ `double` になる最短の数字の並び（書式文字列なしの不変カルチャの `TryFormat`。.NET Core 3.0 からの既定の書式）を、確保しない `stackalloc` の領域に書いて読み、その 10 進の数字を、`decimal` と同じ偶数への丸めで最大の小数の桁に丸める。`Math.Round` は使わない。`Math.Round` は 2 進の値を丸めるので、`1.015` は `1.01` になり、`1.015m` の `1.02` と食い違う。最短の数字で丸めると、`1.015` は `$1.02`、`4.525` は `$4.52` で、`decimal` と同じになる。前の版にあった 15 桁と 16 桁の境目（`Math.Round` は 15 桁までしか受けない）も無くなる。百分率の 100 倍は、2 進の掛け算でなく、数字の並びの小数点を 2 つ動かして行う（`4.525` は 452.5 になり、偶数への丸めで `452%`）。
  - **桁の数の上限（同じ決定）:** `MinimumIntegerDigits`・`MinimumFractionDigits`・`MaximumFractionDigits` は 999 までで、超えれば書式を作る時に `ArgumentOutOfRangeException` である。999 は ICU の `kMaxIntFracSig`（icu4c の `number_types.h`）と同じである。上限が無いと、桁を書くループと `FormattedNumber.ToString` が伸ばす領域が、渡された数のとおりに大きくなる。
  - **`Round` の返す数（Issue #906 でオーナーが決定）:** 書式が見せる数で、見せる小数の桁をスケールにする（2 桁の書式の 1.5 は `1.50m`）。百分率は記号の前の数（0.125 は 12）、短縮は短縮の形が表す数（`1.2K` は 1200）である。短縮の書式は見せる数（`1.2K` なら 1.2）で複数形を選ぶので、この数を `PluralRules.Select` に渡すと、書式が使ったのと違う区分になることがある。`decimal` の範囲を超えれば `OverflowException` である。
  - **負のゼロ（同じ決定。`double` の -0.0 は、PR #944 のレビューの後、Issue #906 でオーナーが決定）:** 丸めて 0 になる負の数は `-0` と書く。`double` の -0.0 は、`decimal` の 0 と同じく `0` と書く（前の決定では `-0` だった）。
  - **片方だけの小数の桁（同じ決定）:** `MinimumFractionDigits` だけを渡すと、パターン（通貨は通貨の桁）の最大をそこまで上げ、`MaximumFractionDigits` だけなら、最小をそこまで下げる。
  - **NaN と無限大:** パターンの前後の文字を付ける（`NaN%`、`-$∞`）。通貨の記号と数字の間の扱いはしない（Issue #906 でオーナーが決定）。
- **短縮の丸めと桁区切り（Issue #906 でオーナーが決定。ICU の既定に合わせた形。ICU のコードは読んでいない）:** 型（10 の冪）は、数の最上位の桁の冪で決め、パターンのある最大の冪で止める。その型の `other` のパターンが `0` なら、短縮せずに書く。そうでなければ、パターンの 0 の数を z として、数を 10 の（型 − z + 1）乗で割った数を見せる。見せる数は、整数部が 1 桁以下なら有効数字 2 桁、2 桁以上なら小数を持たないように、偶数への丸めで丸める（`1234` は `1.2K`、`12345` は `12K`、`0.0123` は `0.012`）。丸めで最上位の桁が繰り上がれば（`999,999` は `1000K`）、型を 1 つ上げて 1 度だけ選び直す（`1M`）。桁区切りは、整数部が 5 桁以上の時だけ入れる（`minimumGroupingDigits` を 2 以上にする。`ja` の 1234 は `1234`、`en` の 1.23 × 10^15 は最大のパターンで `1235T`）。
- **短縮のパターンの選び方（PR #944 のレビューの後、Issue #906 でオーナーが決定）:** 見せる数が整数の 1 で、ロケールが `1000-count-1` の形（フランス語の `mille`）を持てば、それを使う。そうでなければ、見せる数（`2M` なら 2、長い形の `1.2 thousand` なら 1.2。見せる小数の桁を `v` にする）と、短縮の指数 c = 0 で複数形の区分を選ぶ。区分のパターンが無ければ `other` を使う。ICU の `CompactHandler::processQuantity` も、割った後の数で区分を選び、指数はその後で設定する（"Change the exponent only after we select appropriate plural form"）。結果は、`pl` の 1000 は `1 tysiąc`、2000 は `2 tysiące`、`ru` の 2,000,000 は `2 миллиона`、1234 は `1,2 тысячи`、`fr` の 1,000,000 は `1 million`、1500 は `1,5 millier` である。前の決定（丸めた元の数と c で選ぶ。`fr` の 1,000,000 は c = 6 の `many` から `other` の `1 millions`、`pl` の 1000〜9000 は i % 10 = 0 で `tysięcy`）は、この決定で替えた。表が持つ数のキーは `1` だけで、生成器はほかの数のキー（`1000-count-0` など）で止まる。
- **表の持ち方（Issue #906 でオーナーが決定）:** 数値（記号と 4 つのパターン）、短縮のパターン、通貨の記号の 3 つの表を、中身が同じロケールで共有し、ロケールのクラスはそれを返す 3 つの override を持つ。通貨の桁は全ロケールで 1 つの表である。`Currency` を呼ばないアプリに通貨の表は残らず、`Compact` を呼ばないアプリに短縮の表は残らない見込みで、実装の PR が ILC のマップで確かめる。
- **通貨:** ISO 4217 のコード（`"JPY"`）で渡す。小数の桁は、CLDR の通貨の補足データ（`currencyData`）の桁による（円は 0 桁）。記号は、ロケールの標準の形を出す。narrow の形（`US$` に対する `$` など）は、`NumberOptions.NarrowCurrencySymbol` で選ぶ。通貨の名前は持たない（下の「範囲に足したもの」）。
  - **記号と数字の間（Issue #906 でオーナーが決定）:** 記号の、数字に接する側の書記素クラスタ（記号が前なら最後のクラスタ、後ろなら最初のクラスタ）の最初の文字が文字（General Category L）なら、ロケールの `standard-alphaNextToNumber` のパターンを使う（英語の `CHF` は `CHF` と U+00A0 と `1,234.50`）。符号位置 1 つでなくクラスタで決めるのは、UTS #35 がクラスタで決めるからである（PR #944 のレビュー）。`kn` の RON の記号 `ಲೀ` は、最後の符号位置が結合する母音記号 U+0CC0 だが、クラスタは文字の U+0CB2 で始まるので、`ಲೀ` と U+00A0 と `1,234.50` になる。この判定は実行時にはせず、`tools/CldrTableGen` が表に書く（Issue #906 でオーナーが決定）。生成器は、書き出す記号（標準と narrow）ごとに、最後のクラスタと最初のクラスタがそれぞれ文字で始まるかを UAX #29 の拡張書記素クラスタで決め、記号の長さのバイトの上の 2 ビットに入れる（ビット 7 が最後のクラスタ、ビット 6 が最初のクラスタ。長さは下の 6 ビットで、63 バイトまで。超える記号があれば生成器が止まる）。書式は、パターンの `¤` が数字の前ならビット 7 を、後ろならビット 6 を読む。コードを記号にするとき（記号がコードと同じ通貨と、下の「知らない通貨」）は、英大文字なので両方とも文字である。実行時に `StringInfo` で判定すると、通貨を書式にするアプリすべての NativeAOT の実行ファイルに、.NET の書記素の区切りの表（約 14 KB）が入るからである。生成器は配布しないので `StringInfo` を使ってよい。記号ごとに 1 バイトを足さず長さのバイトに入れるのは、通貨の表が記号の数だけ大きくならないようにするためである。そうでなければ標準のパターンのままで、間を空けない（`Cg.` は `Cg.1,234.50`）。そのパターンを持たないロケールだけが `currencySpacing` を使う。UTS #35 第 3 部（CLDR 49 の版）は、この形を「the preferred way」と書き、`currencySpacing` は「is still present」と書く。CLDR 49 では、778 個の通貨の書式のうち 746 個がこのパターンを持つ（327 個は標準と違う）。421 個の表と `root` では、持たないのは 23 個（`ar-EG` など）で、どれも記号が数字に接しないので、`currencySpacing` が働く所は今の版には無い。
  - **知らない通貨:** 表に記号の無いコード（`ZZZ`）は、コードを記号にし、桁は `currencyData` の `DEFAULT`（2 桁）にする（Issue #906 でオーナーが決定）。
- **解析（行 B9 が使う）:** `Decimal`・`Percent`・`Currency` の書式が解析を持つ（`Currency` は行 B9 の実装の 3 つ目が足した。下の「通貨の解析」）。受けるのは、ロケールの小数点、桁区切り、マイナス、プラス、百分率の記号と、ロケールの数字と ASCII の数字と全角の数字（U+FF10〜U+FF19）である。全角の数字は ASCII の数字として読む（Issue #880 の Grill でオーナーが決定。B9 の調査が、日本語の IME のかなの入力と貼り付けで来うると書いた）。桁区切りは、整数の部分の数字の間でだけ受けて読み飛ばし、位置は確かめない。無くてもよい。位置を確かめないため、桁区切りが `.` のロケール（`de` など）では `3.14` を 314 と読む。小数のつもりで打った数が別の数になるこの危険は、知った上で残している。桁区切りが空白の類（U+00A0、U+202F）のロケールでは、U+0020 と、2 つのうちのもう一方も桁区切りとして受ける。利用者が打つのは U+0020 で、ほかから貼り付けた文字にはどちらの空白も来うる（`fr` は U+202F、`ru` と `pl` は U+00A0 で区切る）。3 つとも、数の中でほかの意味を持たない（PR #944 のレビュー）。前後の空白は読み飛ばす。それ以外の文字があれば `false` を返す。短縮の解析は持たない。数値の欄はそれを出さないからである。
  - **通貨の解析（行 B9 の Grill の問い 16 で決定、[Issue #1151 のコメント 7476450391](https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7476450391)）:** 通貨の書式にも `TryParse` を足した（行 B9 の実装の 3 つ目）。受けるのは、ロケールの標準の記号・narrow の記号・ISO 4217 のコードで、記号は無くてもよく、数の前でも後ろでもよい。前の記号の後ろにある符号（「€ -1,00」）も読む。`InvalidOperationException` を投げるのは短縮の書式だけになった。細部は §13.1「文字の入力の組」の「NumberBox」の「通貨」。Avalonia 12.1.4 の `NumericUpDown` は、既定で `NumberStyles.Any`（`AllowCurrencySymbol` を含む）と今のカルチャの `NumberFormatInfo` で解析する（`NumericUpDown.cs` 53〜54・89〜90・1176 行目）。WinUI の `CurrencyFormatter` は `INumberParser` を実装し、NumberBox は formatter を parser として呼ぶ（microsoft-ui-xaml `3f2cbed` の `controls/dev/NumberBox/NumberBox.cpp` 494〜497 行目）
  - **足したもの（Issue #906 でオーナーが決定）:** ロケールのマイナスが U+2212 の時（`sv`、`fi` など）は、ASCII の `-` もマイナスとして受ける。双方向の印（U+200E、U+200F、U+061C）は、文字のどこにあっても読み飛ばし、記号もこの印を除いて比べる（`ar` のマイナス U+200E と `-` は、`-` だけでも読む）。UTS #35 第 3 部は、緩い解析では双方向の書式の文字を無視すべきだと書き（"lenient parsing should ignore bidi format characters"）、符号などには「その役をしうる文字の全部の集合」を受けると書く。
  - **符号と百分率の記号（同じ決定）:** 符号は先頭だけで、百分率の記号の前に置く（`-%25` は読み、`%-25` は読まない）。百分率の書式は、記号が前でも後ろでもよく、無くてもよい。どれでも 100 で割る（`25` も 0.25）。小数の書式は百分率の記号を受けない。小数点の前か後ろに数字が無くてもよい（`-.5`、`5.`）。
- **比べたもの:** Avalonia の `NumericUpDown` は、確定の時に `decimal.TryParse(text, ParsingNumberStyle, NumberFormat, out …)` で読む（Avalonia 12.1.4 の `src/Avalonia.Controls/NumericUpDown/NumericUpDown.cs` 1176 行目。`ParsingNumberStyle` の既定は 89〜90 行目の `NumberStyles.Any`）。.NET のカルチャのデータを使うので、XylemUI は使えない。zed の数値の欄は、Rust の `parse::<T>()` で読み、読めなければ前の値に戻す（zed v1.25.3 の `crates/settings_ui/src/components/number_field.rs` 449〜450 行目）。ロケールを見ない。

**日付と時刻:**

- **スケルトン:** 書式はスケルトンの文字列（`"yMd"`、`"jm"`）で選ぶ。受けるのは Flutter の 41 個（上の「スケルトンの書式」）だけで、ほかは `ArgumentException` である。ARB のメッセージの日付の差し込み（行 LC3）も、同じ 41 個を使う。Flutter の `gen-l10n` と同じである。
- **12 時間か 24 時間か:** `j` を含むスケルトンは、`use24HourFormat` が `true` なら 24 時間の書式を、`false` ならロケールの既定（CLDR の `timeData`）の書式を使う。OS の値が `false` でも、ロケールの既定が 24 時間なら（`ja`、`de`）24 時間で出す。`H` と `h` を書いたスケルトンは、OS の値を見ない。部品は `Localization.Use24HourFormat` を読んで渡す。Flutter も、`alwaysUse24HourFormat` が `true` の時だけ 24 時間の形に変え、`false` ならロケールの形のままである（`packages/flutter_localizations/lib/src/material_localizations.dart` 442〜447 行目）。ただし Flutter の時刻の書式は、CLDR のパターンでなく、訳の値の 6 つの形（`TimeOfDayFormat`）の 1 つで組み立てる（同じファイルの 205〜229 行目。206〜213 行目のコメントが理由を書く）。XylemUI は CLDR のパターンで出す。午前と午後を前に置くロケール（`ko`）も、パターンがそう書く。
- **値の型:** `DateTime`、`DateTimeOffset`、`DateOnly`、`TimeOnly` を受ける。`DateTime` の `Kind` は見ず、欄の値をそのまま出す。`DateTimeOffset` は、欄の値と、時間帯のスケルトンの GMT からの差に使う。時間帯の変換はしない。時刻の欄を持つ書式に `DateOnly` を、日付の欄を持つ書式に `TimeOnly` を渡すと `ArgumentException` である。
- **名前と週:** 月、曜日、四半期、紀元、午前と午後の名前（幅と、文中か単独かの別）と、週の始まり（`LocaleData.FirstDayOfWeek`）を持つ。名前は、初めて読んだ時に `string` にして `LocaleData` が持ち続ける。
- **短い日付の解析（B12 が使う）:** `"yMd"` の書式だけが解析を持つ。書式の並び（年・月・日の順と区切り）のとおりの文字だけを受け、Flutter の `parseCompactDate` と同じく厳しく読む（`packages/flutter_localizations/lib/src/material_localizations.dart` 183〜189 行目の `parseStrict`。読めなければ `null`）。数字は、ロケールの数字と ASCII の数字と全角の数字（U+FF10〜U+FF19）を受け、全角の数字は数値の解析と同じく ASCII の数字として読む（PR #884 のレビューの後、Issue #880 の Grill でオーナーが決定）。日時の文字の解析も同じである。存在しない日（2 月 30 日）は `false` である。数字は、欄の長さ（`M` と `MM`、`d` と `dd`）によらず、あるだけ読む（`intl` の `_nextInteger`。fr の `dd/MM/y` でも `3/2/2026` を読む）。値があふれないよう桁の数に上限を置き、範囲は読んだ後に確かめる。Avalonia の `CalendarDatePicker` は、.NET の `DateTime.Parse` で緩く読む（`src/Avalonia.Controls/CalendarDatePicker/CalendarDatePicker.cs` 741〜743 行目）。
  - **年の読み方（Issue #880 の Grill でオーナーが決定。Flutter と同じ `intl` を読んでから決める）:** Flutter 3.47.8 が固定する `intl` は 0.20.3 である（`pubspec.lock` 541〜548 行目、`packages/flutter_tools/pubspec.yaml` 28 行目の `intl: 0.20.3`。`packages/flutter_localizations/pubspec.yaml` 16 行目は `^0.20.3`）。dart-lang/i18n の `intl-v0.20.3` のタグの `pkgs/intl` を読んだ。年の欄は、書式の `y` の数で読み方が変わる。
    - **`y` が 2 つ（`yy`）の時の `intl`:** 世紀が無いとみなす（`lib/src/intl/date_format_field.dart` 488〜491 行目の `parseYear` が、幅 2 の時だけ `hasAmbiguousCentury` を立てる）。読んだ 2 桁の年は、今から 80 年前より後、20 年後まで（両端は、20 年後を含み、80 年前を含まない）の中の年にする（`lib/src/intl/date_builder.dart` 219〜264 行目の `_estimatedYear`。窓の幅は 239 行目の `lookBehindYears = 80`、両端の扱いは 246〜253 行目のコメント）
    - **`y` が 1 つの時:** 数字をあるだけ読み、書いたとおりの年にする（`date_format_field.dart` 442〜461 行目の `_nextInteger`）。`26` は 26 年である。
    - XylemUI は `y` が 1 つの読み方だけを持つ（Issue #880 の Grill でオーナーが決定）。CLDR の `"yMd"` の書式は、`en` の `M/d/y`、`ja` の `y/M/d` のように `y` が 1 つである。`26` と打つと 26 年になり、B12 の欄は、範囲の外の日として扱い、打った年が範囲の外であることを利用者にはっきり伝える（行 B12。PR #884 のレビュー）。伝え方は、範囲の既定（今日の ±100 年）と、読んだ日を 4 桁の年で入れる誤りの文で、§13.1「日付と時刻の組」に書く（行 B12 の Grill の 1 巡目、Issue #1002）。`"yMd"` の書式は `y` を桁をそろえずに書くので（26 年は「26」）、4 桁の年の文は、`y` の欄を 4 桁で書く書式 `DateFormatter.WithMinimumYearDigits(4)`（下の `DateFormatter` の型。行 B12 で足す。設計の PR #1003 の問い 23 でオーナーが決定）で作る。行 LC3 の日付の差し込みは 41 のスケルトンだけを受けるので、この文には使わない。
    - **`yy` の窓は持たない（Issue #906 の実装の 7 つ目の Grill でオーナーが決定）:** 生成器は `yy` を含むパターンを表に入れない（`tools/CldrTableGen/DateTables.cs` の `CheckPattern`。CLDR 49 の 41 個のスケルトンの書式に `yy` は無い）。窓はどの公開の API からも届かないので、作らない。`intl` の窓の「今」のための `TimeProvider` の引数も、`TryParse` に持たない。
    - Flutter の `parseStrict` は、読んだ後に文字が残るか、欄の値が日付として正しくなければ失敗する（`lib/src/intl/date_format.dart` 445〜446・464〜481 行目）。上の厳しい読み方と同じである。
  - **区切り、午前と午後、全角の記号（Issue #906 の実装の 7 つ目の Grill でオーナーが決定）:** `intl` の厳しい読み方は、区切りも午前と午後の文字も、生成した文字とそのまま比べる（`date_format_field.dart` 55〜57 行目の `parseLiteral`、472〜486 行目の `parseEnumeratedString`）。XylemUI は、次の 3 点でそれより緩く読む
    - 区切りは、上の数値の解析と同じ規則で読む。空白の区切りには U+0020・U+00A0・U+202F のどれか 1 つが当たり、双方向の印（U+200E・U+200F・U+061C）は読み飛ばし、前後の空白は切る。ほかの区切りは、パターンの順のとおりに同じ文字を求める。`en` の時刻（生成した文字では `1:05` と `PM` の間が U+202F）に、普通の空白を打っても読める
    - 午前と午後は、大文字と小文字を区別せずに序数で比べる（ICU の `matchString` と .NET の `TryParseExact` と同じ。`InvariantGlobalization` の下でも動く）。受けるのは、パターンが書く略の形だけで、広い形と狭い形は受けない。午前と午後の文字の中の空白と全角の記号も、区切りと同じ規則で比べる。CLDR 49（cldr-json 49.0.0 の `cldr-dates-full` の 657 個のロケール）の略の形の午前と午後を別々に数えると、49 個のロケールの 94 個が、中に空白（U+0020・U+00A0・U+202F。多くは U+202F）を持ち、`es-CO` の午後は `p.`U+202F`m.` である（実装の 7 つ目の Grill でオーナーが決定、Issue #906）
    - 全角の記号（U+FF01〜U+FF5E）は対応する ASCII として、全角の空白（U+3000）は空白として比べる。全角の数字を受ける理由（IME の入力と貼り付け）が、区切りの記号にもそのまま当てはまる（`ja` の `２０２６／１１／１４`、`１３：０５`）。比べた 3 つ（`intl`・ICU・.NET）は読まない
  - **時の欄と結果（同じ Grill で、エージェントが比べた形から決めた）:** パターンの `h` は 1〜12 を受けて午前・午後の印を求め、12 時の午前を 0 時にする（`intl` の `parse1To12Hours`、562 行目）。`H` は 0〜23 である。24 時間表示でない書式に `13:05` は読まない。`intl` の `verify`（`date_builder.dart` 113〜118 行目）は 24 時間に直した時を 0〜23 で確かめるだけで `13:05 AM` を通すが、XylemUI は `h` を 1〜12 に限る。日時の結果は `Kind` が `Unspecified`、秒は 0 で、夏時間の飛ぶ時刻は確かめない（書式は時間帯を変換しないため。`intl` の `verify` は地方時に直して比べる）
  - **生成器の止め:** `"yMd"` に数字の `y`・`M`・`d` 以外の欄があるロケールか、`"jm"` に `h`・`H`・`m`・`a` 以外の欄があるロケールか、`"jms"` にそれと `s` 以外の欄があるロケール（行 B12 の実装の 3 つ目が足した）では、CldrTableGen が止まる。解析が読めない欄を表に入れないためである
- **時間帯:** Flutter の 41 個には、時間帯を出す 4 個（`jmv`、`jmz`、`jv`、`jz`）がある。名前は出さず、GMT からの差を出す（下の「範囲に足したもの」）。

**確保とスレッド:**

- **フレームの経路:** 整形と解析は、`Span<char>` に書く `TryFormat` と、`ReadOnlySpan<char>` を読む `TryParse` で、何も確保しない。書式の値を `NodeTextWriter` の差し込み（§2.13）に渡すには、書式の `Of(value)` が返す struct（`ISpanFormattable`）を使う。`NodeTextWriterHandler.AppendFormatted<T>` は `ISpanFormattable` の制約付きの総称なので（`src/XylemUI.Core/Elements/NodeTextWriter.cs` 252〜253 行目）、箱に入れずに書ける。`string` を返す `Format` は確保するので、フレームの経路では使わない。
- **確保する所:** 書式のオブジェクト（`NumberFormatter`、`DateFormatter`）は、作る時に表を読んで記号と書式を持つ。作るのは、部品を作る時と、ロケールか 24 時間表示のシグナルが変わった時だけである。よく使う書式（`LocaleData.DecimalFormat`、`PercentFormat`）と名前は、`LocaleData` が初めて読まれた時に作って持ち続ける。LC3 の生成したメソッドの `#` は、これを使う。
- **スレッド:** 書式のオブジェクトと `PluralRules` は、作った後は変わらないので、どのスレッドからも呼べる。`LocaleData` の、初めて読んだ時に作る値は、`Interlocked.CompareExchange` で 1 つに決める（2 つのスレッドが同時に作っても、残るのは 1 つである）。鍵（`Localization.Data` など）を読むのは、ほかの鍵と同じく UI スレッドである（§2.12）。

**範囲に足したもの（行 B12・CH1・SC1 の調査が挙げたもの。Issue #880 の Grill でオーナーが決定）:**

- **期間の書式（CLDR の `intervalFormats`。「Nov 3 – 9, 2026」）:** 2 つの日付を、同じ欄は 1 度だけ書いてつなぐ書式である。要るのは、B12 の日付の範囲の選択（閉じた欄の表示）、SC1 の週の表示の見出しである。書式の選び方は、ICU の `DateIntervalFormat`（ICU main の `dtitvfmt.cpp`・`dtitvinf.cpp`、2026-11-27 に読んだ）の手順を写す（Issue #906 でオーナーが決定）。UTS #35 第 4 部（CLDR 48 の版）の「Element intervalFormats」の手順と同じ向きである。
  - **違う欄:** 2 つの日時を、年・月・日・午前と午後・時・分・秒の順に比べ、最初に違う欄（greatest difference）で書式を選ぶ（`DateIntervalFormat::formatImpl`）。四半期と曜日は比べない（曜日だけが違うことは無い）。紀元も、`DateTime` と `DateOnly` が紀元後の年（1〜9999 年）しか持たず、違うことが無いので、比べない。午前と午後を時の前に比べるので、`Hm` で 09:00 と 21:00 は午前と午後の違いになり、時の書式を使う。どの欄も同じ時と、骨格の欄より小さい欄だけが違う時（`yMd` で同じ日の違う時刻）は、始まりの日時を骨格の書式で 1 つ書く。小さいかどうかは、ICU の `SimpleDateFormat::isFieldUnitIgnored` と同じく、骨格の書式の欄の段（紀元 0、年 10、四半期と月 20、日と曜日 30、午前午後 40、時 50、分 60、秒 70）で比べる。CLDR の項目は秒の書式を持たないので、秒だけが違う時は、骨格に秒が無ければ 1 つ書き、あれば `intervalFormatFallback` でつなぐ。
  - **骨格の選び方:** 骨格に同じ鍵の項目が無ければ、`intervalFormats` の骨格の中で一番近いものを選ぶ（`DateIntervalInfo::getBestSkeleton`）。距離は、欄の文字ごとの長さの差の和で、片方にしか無い文字は 0x1000、`M` の数字の形と文字の形の違いは 0x100 である。同じ距離なら、骨格のバイトの順で先のものを選ぶ（ICU は表のハッシュの順で先に見つけたものを選び、その順は再現できない）。選ぶ前に、`j` を地域の時の記号と午前午後の欄に読み替え（`normalizeHourMetacharacters`）、`z` を `v` と見なし、午前午後の欄を外す。ICU は `k` を `H`、`K` を `h` とも見なし、骨格がそれらか `b` を持てば、選んだパターンの文字も書き換える（`adjustFieldWidth`）。生成器はこれを写さない。41 の骨格は `k`・`K`・`b` を持たず、読み替えた時の文字と午前午後の欄は、ロケールの時のパターン（表の `j` と `H` のパターン）から来る。そのパターンの `K` と `k` では、生成器は日付の表を作る所で止まる。午前午後の欄は、12 時間の骨格が求める `a` である（上の「午前と午後の欄の記号」）。それでも時のパターンが `K`・`k`・`b`・`B` を持てば、生成器は止まる（PR #966 のレビュー）。引く骨格は、ICU の `getDateTimeSkeleton` と同じく、欄を年・月・曜日・日の順に並べ直し、`M` は 2 文字以下なら 1 文字、`E` は 3 文字以下なら 1 文字、`d` は 1 文字にした形である（`y` は元の数のまま。ICU main の `dtitvfmt.cpp` 1146〜1172 行目）。ほかの日付の欄（`G`・`Q`・`L`・`w`・`D`・`e`・`c` など）は、見つけた順に、その前にそのまま置く（`yQQQ` は `QQQy`）。41 の骨格では、`y` と `d` はもともと 1 文字なので、効くのは `E` と並びだけである。選んだパターンの欄は、骨格の長さに合わせて伸ばす（`adjustFieldWidth`。縮めない。`L` は `M` と同じに数える）。近い骨格が無い骨格（`LLL`・`LLLL`・四半期・`E`・`EEEE`・`m`・`ms`・`s`。どれも、ほかの文字を持たない骨格が CLDR に無い）は、`intervalFormatFallback` で 2 つの日時をつなぐ。
  - **時刻だけの骨格で日が違う時:** `yMd` と骨格の時刻のパターンをつないだ書式で 2 つの日時を書き、`intervalFormatFallback` でつなぐ（`initializePattern` の時刻だけの道）。`yMd` と時刻をつなぐのは、下の「日付と時刻をつなぐパターン」の `short` である。ICU の `getBestPattern` が同じパターンでつなぐ。`pt` の `Hm` で 2026-03-04 09:05 から 2026-03-05 11:30 は、ICU 78.3（Node 26）と同じく「04/03/2026, 09:05 – 05/03/2026, 11:30」である（`dateTimeFormats` の `short` の `{1} {0}` なら、日付の後ろの `,` が無い）。`Hms`・`jms`・`m`・`ms`・`s` は時刻の違いでも項目が無いので、同じく fallback でつなぐ。
  - **2 つに分ける:** 選んだパターンは、最初に繰り返す欄の文字で 2 つに分け、前を始まりの日時で、後ろを終わりの日時で書く（`splitPatternInto2Part`）。引用符の中は見ない。比べるのは文字そのもので、`M` と `L` は別の文字である。`latestFirst:` と `earliestFirst:` の前置きは順を決める。繰り返す欄の無いパターンは、`splitPatternInto2Part` が全体を前にし、後ろを空にする。`formatImpl` は、後ろが空なら、前のパターンで 1 つの日時を書く（終わりの日時を先にするパターンなら、終わりの日時）。表も前と空の後ろを持ち、実行時は前だけを書く。前が空になるのは空のパターンだけで、CLDR の文字は空でないので、前置きの後ろに何も無いパターンだけである。生成器はそれに当たると止まる（PR #966 のレビュー）。日付と時刻の両方を持つ骨格の分岐（`formatDatePlusTimeRange`、同じ日の時刻の違いを「日付、時刻 1 – 時刻 2」と書く）は、41 の骨格が日付だけか時刻だけなので、届かない。`intervalFormatFallback` が `{1}` を `{0}` の前に置くロケールは、終わりの日時を先に書く。
  - **表:** 生成器が、41 の骨格と違う欄（年・月・日・午前午後・時・分・秒）ごとに、選んで長さを合わせたパターンを表に書く。実行時は表を読むだけで、骨格を選ばない（日付の書式と同じ形）。書式は、期間を初めて書く時に期間の表を読む。期間を書かないアプリでは、NativeAOT が期間の表を落とす。読むのは書式ごとに 1 度で、その時だけ割り当てる。表の大きさは実装の PR が測る（spike の値は、同じ鍵の項目だけを入れた時のもの）。期間の口（`TryFormatRange`・`OfRange`）は `DateOnly` と `DateTime` だけを受け、`TimeOnly` と `DateTimeOffset` の口は置かない。期間を使う行（上の「期間の書式」の B12 の日付の範囲、SC1 の週の見出し、CH1 の時間の軸の目盛り）は、どれも `DateOnly` と `DateTime` で足りる。`DateTimeOffset` の期間が要るかは、時間帯を扱うかと一緒に、行 SC1 の Grill で決める（PR #966 のレビューの後、Issue #906 でオーナーが決定）。時間帯の 4 個の骨格（`jmv`・`jmz`・`jv`・`jz`）は `DateTimeOffset` だけを受け、期間は差を持たないので、期間の口は `ArgumentException` を投げる（同じ決定）。時刻の欄を持つ骨格の `DateOnly` の期間と、始まりが終わりより後の時も `ArgumentException` である。どれも引数の名前は `start` である。日付と時刻をつないだ書式（`FromSkeletons`）は、Flutter の 41 の骨格の 1 つでなく、期間の表を持たないので、期間の口は `InvalidOperationException` を投げる。
  - **`intervalFormatRanges`:** CLDR 49 の全部のロケールが持つ、両端が数字か文字かでつなぐ文字を変える表は、読まない。ICU は読まない（Issue #906 でオーナーが決定）。
- **日付と時刻をつなぐパターン（CLDR の `dateTimeFormats-atTime` と `dateTimeFormats`）:** 日付のスケルトンと時刻のスケルトンを 1 つの書式にする。要るのは、B12 の日付と時刻を 1 つで選ぶ欄である。パターンは、ICU の `DateTimePatternGenerator::loadDateTimeFormats` と同じく、ロケールが `dateTimeFormats-atTime` を持てば、その `standard` の `full`・`long`・`medium`・`short` を、持たなければ `dateTimeFormats` の `full`・`long`・`medium`・`short` を読む（PR #966 のレビューの後、Issue #906 でオーナーが決定）。CLDR 49 の `pt` の `short` は、`dateTimeFormats` が `{1} {0}`、`atTime` が `{1}, {0}` で、ICU 78.3（Node 26）は `pt` の `yMd` と `jm` を「04/03/2026, 09:05」と書く。`en` の `atTime` は `full` と `long` が `{1} 'at' {0}`、`medium` と `short` が `{1}, {0}` で、ICU 78.3 は `dateStyle` が full、`timeStyle` が short の時に「Wednesday, March 4, 2026 at 9:05 AM」と書く。期間の書式の、時刻だけの骨格で日が違う時のつなぎ（上の「時刻だけの骨格で日が違う時」）も、同じパターンの `short` である（同じ決定）。4 つの長さのどれを使うかは、UTS #35 第 4 部の「Matching Skeletons」の結合の手順による。日付の欄に幅の広い月（`MMMM`、`LLLL`）と曜日があれば `full`、幅の広い月だけなら `long`、略した月（`MMM`、`LLL`）なら `medium`、ほかは `short` である。`FromSkeletons` は、いつもこのパターンでつなぎ、日付と時刻を合わせたスケルトンの全体（`Ehm` など）では照合しない（Issue #906 でオーナーが決定）。`en` の `E` と `jm` は `Tue, 1:05 PM`（`1:05` と `PM` の間は U+202F）で、CLDR の `Ehm` の `E h:mm a` ではない。日付の欄が曜日だけの時は、`appendItems` の `Time-Day-Of-Week` を使い、日付のスケルトンのパターン（`en` は単独の形の `ccc`）を `{1}` に入れる。つなぐパターンの `{0}`・`{1}` の外の文字は文字そのものである（UTS #35 第 4 部は、これらを simple formatter とする）。実行時はつないだ全体を 1 つの日付のパターンとして読むので、ツールは、`{0}`・`{1}` と引用符の外にある ASCII の英字の並びを引用符で囲んで表に入れる（`sl` の `{1} ob {0}` は `{1} 'ob' {0}`。囲まないと `o` と `b` が欄になる。PR #951 のレビュー）。英字の並びが引用符と隣り合う時は、囲むと引用符が 2 つ続いて引用符の文字になるので、ツールが止まる。実行時は、書けない欄の記号を持つパターンを不変条件の違反（`Invariant.Fail`）とする。時刻の欄が時間帯だけのスケルトンは 41 個に無く、届かないので、`Date-Timezone` は持たない（同じ決定）。spike は日付の表に `dateTimeFormats` を入れて測った（10 個で約 28 KB の中にある）。
- **日時の文字の解析:** 上の「短い日付の解析」と同じ厳しい読み方で、`"yMd"` と `"jm"` をつないだ書式を読む。`"jm"` が 12 時間か 24 時間かは、上の「12 時間か 24 時間か」と同じ規則で決める。要るのは、B12 の日付と時刻を 1 つで選ぶ欄である。その欄は打鍵を区切りごとに受け、文字の解析を通さないので、使うのは欄全体の文字を受ける時（貼り付けと a11y の SetValue）だけである（§13.1「日付と時刻の組」の「文字の解析の使い所」。行 B12 は、時刻だけの解析 `TryParse(out TimeOnly)` と、4 桁の年の書式 `WithMinimumYearDigits` を足す。設計の PR #1003 の問い 28 と 23 でオーナーが決定）。データは上のパターンのほかに要らない。
- **最初の週の最小の日数（CLDR の `weekData` の `minDays`）と週の番号:** 値（`LocaleData.MinimalDaysInFirstWeek`）と、その値で週の番号を出す関数（`LocaleData.WeekOfYear`）を入れる。値だけを出して関数を出さない形は採らない（`scope.mdc`）。週の番号は、UTS #35 第 4 部の「Week Data」のとおりに数える。`FirstDayOfWeek` から始まる週が、新しい年の日を `minDays` 日以上含めば、その年の第 1 週である。含まなければ前の年の最後の週である。年は 52 週か 53 週になる。同じ節は、`minDays` は月の中の週の番号にも同じに使うと書くが、月の中の週の番号は、要る部品の行が無いので出さない。要るのは、B12 の Calendar の週の番号（B12 の Grill で出すと決めた時）と、SC1 の週の番号である。spike は日付の表に `minDays` を入れて測った（ロケールに 1 バイト）。
- **週末の曜日（CLDR の `weekData` の `weekendStart`・`weekendEnd`）:** `LocaleData.WeekendStart` と `WeekendEnd` に持つ。要るのは、SC1 の稼働日の表示と、B12 の Calendar で週末を別の見た目にする時（テーマが読む状態）である。同じ節は、週末は週の始まりの前の日とは限らないので、週末の値から決めるべきだと書く。地域ごとに 2 つの曜日で、ロケールの地域は、週の始まりと同じく推定で補った地域である。増分は実装の PR が測って書く。
- **通貨の記号:** 記号は、標準の形と narrow の形だけを入れ、名前は入れない。名前を出す部品は、今の行に無い。spike は通貨のパターンだけを入れたので、記号の大きさは実装の前に測る（下の「実装の前に測ること」）。
- **時間帯の 4 個のスケルトン（`jmv`、`jmz`、`jv`、`jz`）:** ロケールの `gmtFormat` と `hourFormat` で、短い形の GMT からの差（「GMT+9」）を出す。時間帯の名前（metazone）は入れない。UTS #35 第 4 部は、`z` と `v` の書式が名前を持たない時に、短い形の GMT からの差に落とすと書く（`v` は地域の名前を経て落ちる）。名前を入れない XylemUI の結果は、その落ちた先と同じである。差を出すので、この 4 個は `DateTimeOffset` だけを受け、`DateTime`、`DateOnly`、`TimeOnly` では `ArgumentException` である。
  - **差 0（Issue #906 でオーナーが決定）:** 差 0 は、正の差のパターンで書く。短い形は `GMT+0`、長い形は `GMT+00:00` で、`fi` と `fr` は `UTC+0` である。ICU 78 の `TimeZoneFormat::formatOffsetLocalizedGMT` と同じである。UTS #35 第 4 部（CLDR 49 の版）の例にも「GMT+00:00」と「UTC+0」がある。
  - **短い形と長い形:** 短い形は時を詰めて書き、分が 0 なら、`hourFormat` の時より後ろ（区切り、分、その後ろの文字）を省く（`GMT+9`、`GMT+5:30`、`fi` の `UTC+5.30`）。ICU の `TimeZoneFormat::truncateOffsetPattern` が `hourFormat` を時の後ろで切るのと同じで、`he` の負の差（`-HH:mm` の後ろに U+200E）の `-8` には、その U+200E が付かない。長い形（`zzzz`、`vvvv`）は、`hourFormat` が `H` でも `HH` でも、時を 2 桁で書く（`GMT+09:00`。`cs` の `+H:mm` も `GMT+09:00`、`fi` の `+H.mm` は `UTC+09.00`）。ICU の `TimeZoneFormat::formatOffsetLocalizedGMT` と同じである（Issue #906 でオーナーが決定）。`vvvv` も長い GMT の形にする（同じ決定）。数字はロケールの既定の数字である。
- **2 桁の年:** 上の「短い日付の解析」の中に書いた（`yy` の窓は持たない）。

**実装の前に測ること（行 LC2 の手順。Issue #880 の Grill でオーナーが決定）:**

行 LC2 は、実装の PR の前に、次の 2 つを測って記録する（`docs/benchmarks/lc2-cldr-size.md` に足す）。spike（Issue #862）の生成器に表を足し、同じ方法（NativeAOT の Release、win-x64、ロケール 1 個・10 個・全部、ILC のマップファイル）で測る。

1. **期間の書式:** 41 個のスケルトンのうち CLDR が `intervalFormatItem` を持つものと、`intervalFormatFallback` の表。
2. **通貨の記号:** ロケールごとの、全部の通貨の標準と narrow の記号。

記録の後に実装の PR を出す。実装の PR はほかに、週末の曜日、`gmtFormat`、`root`、`tl` の入口、ロケールの組に足す 4 つの言語（`nb`、`bo`、`gsw`、`ug`。上の「ロケールの組」）、複数形の規則のメソッド（文の形と並べる）、文字体系だけに縮めた likelySubtags の表（上の「解決」の「表の置き場所」）、表を読んで整形するコード、`XylemUI.Core.dll` の増分を、同じ方法で測って書く。

LC2 で足す公開の形は、次のとおりである。

```csharp
namespace XylemUI;

// ロケール 1 つの CLDR の表（§4.11「書式」）。アプリは継承できない（コンストラクターは internal）
public abstract class LocaleData
{
    public Locale Locale { get; }
    public PluralRules Plurals { get; }            // 初めて読んだ時に作る
    public NumberFormatter DecimalFormat { get; }  // 同じ
    public NumberFormatter PercentFormat { get; }  // 同じ
    public DateNames Names { get; }                // 同じ
    public DayOfWeek FirstDayOfWeek { get; }
    public int MinimalDaysInFirstWeek { get; }     // 1〜7（CLDR の minDays）
    public DayOfWeek WeekendStart { get; }
    public DayOfWeek WeekendEnd { get; }

    // 年の中の週の番号（UTS #35 第 4 部の Week Data）。year は週が属する年（前の年の最後の週もある）
    public int WeekOfYear(DateOnly date, out int year);

    // CLDR の root の表。表の無い時に使う
    public static LocaleData Root { get; }

    // この表に別のタグを付けた表（CLDR に無いロケールの宣言）
    public LocaleData WithLocale(Locale locale);
}

// ツールが書く。ロケールの組（modern の 420 個から変種を持つ 3 つを除き、LC4 の言語の 4 つを足した 421 個と、tl の入口）ごとに 1 つ。
// 参照したプロパティのロケールだけがバイナリに残る
public static partial class CldrLocales
{
    public static LocaleData En => CldrEn.Instance;
    public static LocaleData EnGB => CldrEnGB.Instance;
    public static LocaleData Ja => CldrJa.Instance;
    public static LocaleData ZhHans => CldrZhHans.Instance;
    public static LocaleData ZhHant => CldrZhHant.Instance;
    public static LocaleData Nb => CldrNb.Instance;   // nb 自身のデータの表
    public static LocaleData Tl => CldrTl.Instance;   // fil の表に tl のタグを付けた入口（aliases.json の languageAlias）
    // ……

    // 全部のロケール。呼ぶと全部が残る（+613,376 バイト）
    public static IReadOnlyList<LocaleData> All => CldrAll.Locales;
}

public static partial class Localization
{
    // 解決したロケールの表の鍵。ウィンドウが根で置く。既定値は無い
    public static Context<IReadOnlySignal<LocaleData>> Data { get; }

    // OS が 24 時間表示を選んでいるか。ウィンドウが根で置く。既定値は無い
    public static Context<IReadOnlySignal<bool>> Use24HourFormat { get; }

    // ロケールの鍵と表の鍵を、同じシグナルから置く（アプリの中の言語の切り替え）
    public static Element Provide(IReadOnlySignal<LocaleData> data, Func<Element> content);
}

// XylemUI.Testing（LC2 で足す欄とメソッドだけ）
public sealed class HeadlessOptions
{
    public bool Use24HourFormat { get; init; }   // 24 時間表示の最初の値。既定は false
}

public sealed class HeadlessApp
{
    // 24 時間表示を変える（OS の設定の変更に当たる）。SetSystemLocales と同じ形
    public void SetUse24HourFormat(bool use24HourFormat);
}

public enum PluralCategory : byte
{
    Zero,
    One,
    Two,
    Few,
    Many,
    Other,
}

public sealed class PluralRules
{
    public PluralCategory Select(long value);
    public PluralCategory Select(decimal value);   // decimal の桁を見える小数の桁にする（1.0m は v = 1）
    public PluralCategory SelectOrdinal(long value);
}

public enum CompactStyle : byte
{
    Short,   // 1.2万、1.2K
    Long,    // 1.2 million
}

public sealed class NumberOptions
{
    public int MinimumIntegerDigits { get; init; } = 1; // 1〜999
    public int? MinimumFractionDigits { get; init; }   // 0〜999。null はパターンの値
    public int? MaximumFractionDigits { get; init; }   // 同じ
    public bool UseGrouping { get; init; } = true;
    public bool NarrowCurrencySymbol { get; init; }    // 通貨の書式だけが見る。true は narrow の記号
}

public sealed class NumberFormatter
{
    public static NumberFormatter Decimal(LocaleData locale, NumberOptions? options = null);
    public static NumberFormatter Percent(LocaleData locale, NumberOptions? options = null);
    public static NumberFormatter Currency(LocaleData locale, string isoCode, NumberOptions? options = null);
    public static NumberFormatter Compact(LocaleData locale, CompactStyle style);

    // 確保しない。destination が足りなければ false
    // ulong の版は、ulong を渡した時に decimal と double のどちらとも決まらないのを避ける
    public bool TryFormat(long value, Span<char> destination, out int charsWritten);
    public bool TryFormat(ulong value, Span<char> destination, out int charsWritten);
    public bool TryFormat(decimal value, Span<char> destination, out int charsWritten);
    public bool TryFormat(double value, Span<char> destination, out int charsWritten);

    // NodeTextWriter の差し込みに渡す struct（ISpanFormattable）。確保しない
    public FormattedNumber Of(long value);
    public FormattedNumber Of(ulong value);
    public FormattedNumber Of(decimal value);
    public FormattedNumber Of(double value);

    // string を作る。フレームの経路では使わない。long の版は、int を渡した時に decimal と double のどちらとも決まらないのを避ける
    public string Format(long value);
    public string Format(ulong value);
    public string Format(decimal value);
    public string Format(double value);
    public decimal Round(decimal value);           // この書式で見える桁に丸めた値（PluralRules.Select に渡す）

    // Decimal と Percent の書式だけ。ほかは InvalidOperationException。確保しない
    public bool TryParse(ReadOnlySpan<char> text, out decimal value);
    public bool TryParse(ReadOnlySpan<char> text, out double value);
}

public sealed class DateFormatter
{
    // skeleton は Flutter の 41 個（"yMd"、"jm" など）。ほかは ArgumentException。
    // use24HourFormat は j のスケルトンだけが見る
    public static DateFormatter FromSkeleton(LocaleData locale, string skeleton, bool use24HourFormat);

    // 日付のスケルトンと時刻のスケルトンを、ロケールの日付と時刻をつなぐパターン（dateTimeFormats-atTime か dateTimeFormats）でつないだ書式
    public static DateFormatter FromSkeletons(
        LocaleData locale,
        string dateSkeleton,
        string timeSkeleton,
        bool use24HourFormat
    );

    // 確保しない。destination が足りなければ false。
    // 時間帯のスケルトン（jmv・jmz・jv・jz）は DateTimeOffset だけを受ける
    public bool TryFormat(DateTime value, Span<char> destination, out int charsWritten);
    public bool TryFormat(DateTimeOffset value, Span<char> destination, out int charsWritten);
    public bool TryFormat(DateOnly value, Span<char> destination, out int charsWritten);
    public bool TryFormat(TimeOnly value, Span<char> destination, out int charsWritten);

    // 期間の書式（intervalFormats）。start が end より後なら ArgumentException
    // TimeOnly と DateTimeOffset の期間は置かない。時間帯のスケルトン（jmv・jmz・jv・jz）は ArgumentException
    public bool TryFormatRange(DateOnly start, DateOnly end, Span<char> destination, out int charsWritten);
    public bool TryFormatRange(DateTime start, DateTime end, Span<char> destination, out int charsWritten);

    public FormattedDate Of(DateTime value);        // ISpanFormattable の struct
    public FormattedDate Of(DateTimeOffset value);
    public FormattedDate Of(DateOnly value);
    public FormattedDate Of(TimeOnly value);
    public FormattedDateRange OfRange(DateOnly start, DateOnly end);
    public FormattedDateRange OfRange(DateTime start, DateTime end);

    public string Format(DateTime value);          // string を作る。フレームの経路では使わない

    // "yMd" の書式だけ。ほかは InvalidOperationException。確保しない
    public bool TryParse(ReadOnlySpan<char> text, out DateOnly value);

    // "yMd" と "jm" か "jms" をつないだ書式（FromSkeletons）だけ。ほかは InvalidOperationException。確保しない
    // "jms" は行 B12 の実装の 3 つ目で足した（Issue #1002 の 3 つ目の問い 5。秒を見せる区切られた欄の貼り付け）
    public bool TryParse(ReadOnlySpan<char> text, out DateTime value);

    // 行 B12 で足す（PR #1003 の問い 23 で決定）。§13.1「日付と時刻の組」
    // 同じパターンと表で、y の欄を少なくとも digits 桁で書く書式（足りない桁はロケールの 0 の数字）。解析は変わらない。
    // digits が 1〜4 の外なら ArgumentOutOfRangeException。作る時に確保する
    public DateFormatter WithMinimumYearDigits(int digits);

    // 行 B12 で足す（PR #1003 の問い 28 で決定）。"jm" と "jms" の書式だけ。ほかは InvalidOperationException。確保しない
    public bool TryParse(ReadOnlySpan<char> text, out TimeOnly value);
}

// 書式と値の組。TryFormat は書式の TryFormat を呼び、format と provider は見ない。
// ToString は string を作るので、フレームの経路では使わない
public readonly struct FormattedNumber : ISpanFormattable { }
public readonly struct FormattedDate : ISpanFormattable { }
public readonly struct FormattedDateRange : ISpanFormattable { }

// 名前の幅（CLDR の abbreviated・wide・narrow・short。short は曜日だけ）
public enum DateNameWidth : byte
{
    Abbreviated,
    Wide,
    Narrow,
    Short,
}

// 名前の表。standAlone は単独で出す形（CLDR の stand-alone）、false は文中の形（format）。
// 返す string は LocaleData が持ち続けるもので、呼ぶたびには作らない
public sealed class DateNames
{
    public string Month(int month, DateNameWidth width, bool standAlone);       // month は 1〜12
    public string Weekday(DayOfWeek day, DateNameWidth width, bool standAlone);
    public string Quarter(int quarter, DateNameWidth width, bool standAlone);   // quarter は 1〜4
    public string Era(bool commonEra, DateNameWidth width);                     // false は紀元前
    public string DayPeriod(bool pm, DateNameWidth width, bool standAlone);     // 午前と午後
}
```

範囲の外の値（13 月、`Short` の月）は `ArgumentOutOfRangeException` である。`NumberOptions` の負の桁、999 を超える桁、`MinimumFractionDigits` が `MaximumFractionDigits` より大きい組、`MinimumIntegerDigits` の 0 以下は、書式を作る時に `ArgumentOutOfRangeException` である。`double` の NaN と無限大は、ロケールの記号（CLDR の `nan`、`infinity`）で出す。解析は NaN と無限大を読まない。ISO 4217 の形（英大文字 3 つ）でない通貨のコードは `ArgumentException` である。

**テスト（§12.1 の Core の層。HarfBuzz も GPU も要らないので、どの OS でも走る）:**

- **表のツール:** 同じ zip から 2 回作ると、同じバイト列になる。SHA-256 の違う zip では止まる。ロケールの数（表は 421 個と `root`、`CldrLocales` の入口は `tl` を含めて 422 個。変種を持つ 3 つが無いこと）と、複数形の規則の組の数（ツールが数えた数をテストで固定する）と、CLDR の json の値の抜き取り（`ja` の小数点、`ar` の数字、`en-GB` の週の始まり）を確かめる。日付と時刻をつなぐパターンは、`dateTimeFormats-atTime` を持つロケールではその `standard` を、持たないロケールでは `dateTimeFormats` を、日付の表と、期間の表の時刻だけの骨格のつなぎの両方に入れることを確かめる。
- **複数形:** CLDR の `plurals.json` と `ordinals.json` の、規則ごとの例（`@integer`、`@decimal`）を、全部のロケールについて選び、例の書かれた区分になる。例の文は、ツールがテストのための表に書く。テストはすべてのロケールを参照してよい（バイナリの大きさは、下の発行で測る）。
- **数値の書式:** `en`、`ja`、`de`、`fr`、`ar`、`hi`、`es-419` などで、小数、百分率、通貨、短縮の結果を、CLDR の json から書き写した期待値と比べる。インドの桁区切り、アラビア・インド数字、`minimumGroupingDigits` が 2 のロケール、偶数への丸め（`0.125` を 2 桁で `0.12`。書式文字列の丸めでは `0.13` になる。`0.135` は `0.14`）、`double` と同じ数字の `decimal` が同じ文字になること（`1.015`、`4.525`、`2.675`。百分率を含む）、桁の数の上限（999 は書け、1000 は例外）を含める。
- **数値の解析:** 全部のロケールで、書式の出した文字を読むと元の値に戻る。桁区切りの無い文字、ASCII の数字、U+0020 ともう一方の空白の桁区切り（`fr`、`ru`、`pl`）、マイナスの記号、読めない文字（`false`）を確かめる。
- **日付と時刻:** 41 個のスケルトンを、決めた日時で `en`、`ja`、`ko`、`de`、`ar` について出し、期待値と比べる。`j` のスケルトンは `use24HourFormat` の `true` と `false` の両方で、`en`（既定は 12 時間）と `ja`（既定は 24 時間）を確かめる。短い日付の解析は、全部のロケールで、出した文字を読むと元の日付に戻ること、存在しない日と書式に合わない文字が `false` であることを確かめる。
- **範囲に足したもの:** 期間の書式は、違う欄が日・月・年・時・分の時、同じ鍵の項目が無く近い骨格を使う時（`en` の `yMMMMd` は `January 3 – 9, 2026`）、近い骨格が無く `intervalFormatFallback` に落ちる時、時刻だけの骨格で日が違う時、骨格より小さい欄だけが違う時を、`en` と `ja` で、ICU の出力を書き写した期待値と比べる。つないだ書式は、`full`・`long`・`medium`・`short` の 4 つが選ばれる日付のスケルトンで確かめる。日時の解析は、出した文字を読むと元に戻ること。週の番号は、`minDays` が 1 と 4 の地域で、年の初めと終わりの週（前の年の最後の週、53 週の年）を確かめる。週末は、週末の違う地域を確かめる。固定した版（cldr-json 49.0.0 の `cldr-core/supplemental/weekData.json`）では、`IN` は日曜だけ（`weekendStart` が日曜、`weekendEnd` は `001` の日曜）、`SA` は金曜から土曜、`AF` は木曜から金曜（`ps` の推定した地域）で、木曜から始まるのは `AF` だけである。UTS #35 第 4 部の「Week Data」の例は、`weekendStart` が木曜の地域に `SA` を挙げるが、これは説明の例で、固定した版の値ではない（PR #925 でオーナーが決定）。通貨は、標準と narrow の記号を確かめる。時間帯の 4 個のスケルトンは、差が 0、正、負、分を含む（`+05:30`）時の GMT の形と、`DateTime` を渡すと `ArgumentException` であることを確かめる。
- **年の読み方:** `y` の書式で `26` が 26 年になることを確かめる。
- **区切り、午前と午後、全角の記号:** `en` の時刻を、U+202F でなく U+0020 と U+00A0 で打っても読めること、`ar` の `"yMd"` の文字から双方向の印を外しても読めること、`pm` と `PM` が同じに読めること、`ja` の `２０２６／１１／１４` と `１３：０５` が読めることを確かめる。`h` に 13 や 0 を打った文字、24 時間表示でない書式に `13:05` を打った文字は `false` である。
- **全角の数字と別名:** 数値の解析、短い日付の解析、日時の文字の解析が、全角の数字を ASCII の数字として読む（`ja` の `２０２６/１１/１４` が 2026 年 11 月 14 日になる）。全角と ASCII の混ざった文字も読む。`CldrLocales.Nb` は `nb` 自身の表で、OS の `nb-NO` に解決される。`CldrLocales.Tl` の `Locale` は `tl` で、OS の `tl-PH` に解決され、書式は `fil` の表で出る。
- **推定と解決:** UTS #35 の節の例（`zh-TW`、`zh`、`zh-HK`、`zh-SG` は `zh-Hans-SG`）と、上の「解決」の例（`zh-TW`、`sr-ME`、`zh-Hant-HK`、推定した文字体系が同じなら LC1 と同じ結果になる `fr-CA`・`de-AT`）。LC1 の解決のテストは、変えずに通る。
- **表の無い時:** 何も宣言しないヘッドレスのアプリで、`Localization.Data` が `root` の表になる。`WithLocale` で付けたタグが、解決と文字の言語に使われ、書式は元の表で出る。
- **鍵:** `Localization.Provide` で包んだ部分で、2 つの鍵が同じロケールを返す。シグナルを変えると、書式を読んでいる Effect だけが走り直す。`HeadlessOptions.Use24HourFormat` が鍵に入る。`HeadlessApp.SetUse24HourFormat(true)` を呼ぶと、`"jm"` で `en` の時刻を出している文字が、12 時間の形（`1:05 PM`。CLDR 49 の `en` では `1:05` と `PM` の間が U+202F である）から 24 時間の形（`13:05`）に変わり、同じ値でもう 1 度呼んでも Effect は走り直さない（書式を読んでいない文字の Effect も走らない）。`false` に戻すと 12 時間の形に戻る。破棄した後に呼ぶと `ObjectDisposedException` である。Windows の 24 時間表示の読み取りは、短い時刻の書式（`LOCALE_SSHORTTIME`）を読み、長い時刻の書式でないことを確かめる。`GetLocaleInfoEx` の戻り値の長さまでで切る（PR #854 のレビュー）。単一引用符の中の `H` は数えない（上の「書式のロケール」）。セミコロンで区切った一覧は、最初の書式だけを読み、単一引用符の中の `;` では区切らない（`h:mm tt;HH:mm` は 12 時間、`HH:mm;h:mm tt` は 24 時間、`'a;b'H:mm` は 24 時間）。`"jm"` の文字の確かめは、日付と時刻の書式が入る実装の 5 つ目の PR が行い、宣言と鍵の PR（実装の 3 つ目）は、シグナルの値と Effect の走り直しだけを確かめる（Issue #906 でオーナーが決定）。
- **確保:** 数値と日付の `TryFormat`、`TryParse`、`Of(value)` を `NodeTextWriter` に書く時に、確保が 0 バイトである（`GC.GetAllocatedBytesForCurrentThread`。§11.3 の Zero-Alloc ゲートと同じ確かめ方）。
- **時間:** `XylemUI.E2E` の `number-format` の場面（窓を開かない）で、`en` と `ja` の小数・百分率・USD・短い compact の書式について、decimal と double の 1 回の `TryFormat` と、`Of(value)` を `NodeTextWriter` の差し込みに書く 1 回の時間（7 回のバッチの中央値・最小・最大）と、1 回あたりの確保を測る。受け入れは NativeAOT の数で見る。
- **日付の時間:** 同じく窓を開かない `date-format` の場面で、`en` と `ja` の `yMd` と `yMMMMEEEEd`（`DateOnly`）、`jm` の 12 時間と 24 時間（`TimeOnly`）、`jmz`（+9 時間の `DateTimeOffset`）、`yMd` と `jm` をつないだ書式（`DateTime`）について、同じ 2 通りの 1 回の時間と 1 回あたりの確保を測る。受け入れは NativeAOT の数で見る。
- **大きさ（実装の PR の Verification）:** `samples/` のアプリで、`CldrLocales.En` と `Ja` だけを宣言して NativeAOT で発行し、ILC のマップファイルに、ほかのロケールの表とクラスが無いことを確かめる。増分を、宣言 1 個と 10 個と `All` で測り、spike の値と並べて書く。

**部品の文言:**

- **本体:** `XylemUI.Primitives` の部品は、英語の文言だけを持ち、アプリの文言と同じ辞書の仕組みから読む。C# やテーマに英語を直に書かない。Avalonia は 3 通りが混ざっている（リソースのキー: `src/Avalonia.Themes.Fluent/Strings/InvariantResources.xaml` 13〜15 行目、C# の直書き: `src/Avalonia.Controls/ToggleSwitch.cs` 57 行目の `"Off"`、.NET のカルチャ）。
- **行 LC4 が入れる文言（Issue #1058 の Grill の問い 1 でオーナーが決定）:** 行 LC4 は、辞書の仕組みと、キーの表示の名前（§7「キーの表示」）だけを `PrimitiveStrings` に入れる。行 LC4 の前に main で利用者に見えた英語の文字は、Core の `Keystroke.ToDisplayString` のキーの名前だけだった。ほかの部品の文言とその訳は、その部品の行（B1〜B12、TB1）が足す（行 B7 は 8 つ。§13.1「ダイアログとフライアウトの組」の「文言」）。行 LC4 より先にマージされた行の文言があれば、それも入れる。使う部品の無いメッセージを先に入れない。XylemUI での使われ方が無いと、下の「同じ意味」を決められないためである。Flutter の `MaterialLocalizations` のキーの名前（`keyboardKey*`）も、material のメニューが読む（`packages/flutter/lib/src/material/menu_anchor.dart` 2610〜2640 行目）。
- **翻訳（パッケージの名前は Issue #1058 の Grill の問い 9 でオーナーが決定）:** 別のパッケージ `XylemUI.Primitives.Translations` に、Flutter と同じ 82 言語を持つ。翻訳は `[assembly: MessageTranslations(typeof(PrimitiveStrings), ...)]` で書く（上の「別のアセンブリの辞書の翻訳」）。`MessageTranslations` は 1 つの基底を参照するので、翻訳のパッケージは訳すライブラリごとに 1 つになる。Flutter の `flutter_localizations` は、material・cupertino・widgets の 3 つの組の訳を 1 つのパッケージに持つ。
- **取り込み元（Issue #1058 の Grill の問い 5 でオーナーが決定）:** Flutter 3.47.8 の `packages/flutter_localizations/lib/src/l10n/` の 3 つの組を、SHA-256 で固定して読む。material は `material_en.arb` に 150 個の鍵があり、116 ファイル・82 言語である。widgets は 16 個、116 ファイル・82 言語、cupertino は 37 個、115 ファイル・81 言語（`cupertino_ps.arb` が無い）である。同じ意味のメッセージが 2 つ以上の組にあれば、material、widgets、cupertino の順に取る。material と cupertino が両方持つ鍵は 19 個で、`ja` の訳が違うのは `shareButtonLabel`（material は「共有」、cupertino は「共有...」）だけである。material だけを読むと、widgets の "Not selected"（`radioButtonUnselectedLabel`）のように Flutter に訳のある意味が、英語と日本語だけになる。
- **同じ意味のメッセージ:** Flutter に同じ意味のメッセージがあるもの（切り取り、コピー、貼り付け、OK、キャンセルなど）は、Flutter の ARB の訳を、BSD 3 条項の表示を付けて使う。「同じ意味」は、Flutter の鍵の説明（`@鍵` の `description`）の意味で決め、メッセージごとにレビューする。
  - **対応の書き方（決定（[PR #1059 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））:** 別の対応表は持たない。下の「鍵の名前」のとおり、Flutter に当てたメッセージの鍵は Flutter の鍵と同じなので、Primitives の雛形の ARB の `@鍵` に、取り込み元の組だけを独自の属性で書く（`"x-xylem-flutter": "material"`。値は `material`・`widgets`・`cupertino`）。Flutter 自身も、ARB の `@鍵` に独自の属性を置いている（Flutter 3.47.8 の `material_en.arb` 5・11 行目の `"x-flutter-type"`）。生成器は `@鍵` の知らない欄を読み飛ばす（`src/XylemUI.Generators/ArbReader.cs` 150〜156・203〜209 行目）ので、生成には効かない。
  - **英語（Issue #1058 の Grill の問い 3 でオーナーが決定）:** Flutter の鍵に当てたメッセージの英語は、Flutter の `*_en.arb` の英語にする。訳はこの英語から作られている。XylemUI が別の英語を選ぶと、ロケールの間で書き方が食い違う（`keyboardKeyPageUp` は英語が "PgUp"（`material_en.arb` 745 行目）、フランス語が "PgPréc" である。XylemUI が "Page up" を選べば、英語だけ略さない）。
  - **鍵の名前（Issue #1058 の Grill の問い 4 でオーナーが決定）:** Flutter の鍵に当てたメッセージは、ARB の鍵を Flutter の鍵のままにする（`copyButtonLabel` のメンバーは `CopyButtonLabel`）。当てないメッセージも同じ流儀（lowerCamel と、`ButtonLabel`・`Tooltip` のような役割の語）で名付ける。Flutter の `MaterialLocalizations.of(context).copyButtonLabel` と同じ名前で引け、名前から対応が読める。
- **Flutter に対応する文が無いメッセージ:** 英語と日本語だけを持ち、ほかの言語は英語に落とす。82 言語の訳を確かめられる人がいないためである。どのメッセージがどの言語で英語に落ちるかの一覧を、Gallery（G1）で見せる。
- **Flutter の ARB にある英語の写し（Issue #1058 の Grill の問い 6 でオーナーが決定）:** Flutter の README（`packages/flutter_localizations/lib/src/l10n/README.md` 191〜201 行目）は、パシュトー語（`ps`）の新しい文を英語のまま入れると書く。`material_ps.arb` は 150 個のうち 100 個が `material_en.arb` と同じ値で（16 行目の "First page" など）、`widgets_ps.arb` は 16 個のうち 11 個である。取り込みの道具は、`ps` に限り、Flutter の英語と同じ値を訳でないとみなして取り込まず、その ARB の `@@x-xylem-untranslated` に挙げる。利用者に見える文は Flutter と同じ英語のままで、G1 の一覧（`UntranslatedFor`）にも出る。ほかのロケールで英語と同じ値（`ja` の "OK"・"Ctrl" など）は、訳として取る。英語の地域（`en_GB` など）で Flutter の英語と同じ値は取り込まず、雛形の英語に任せる。雛形が Flutter と違う英語を持つ鍵（`invalidDateRangeLabel`。§13.1「日付と時刻の組」の「誤りの文」）で、地域のファイルに Flutter の英語が戻るのを防ぐ。
- **取り込みの道具（行 LC4 の文）:** `tools/` の道具が、3 つの組の ARB を読み、`$var` を `{var}` に、接尾辞の複数形（`selectedRowCountTitleZero` など）を ICU の `plural` に変え、雛形の ARB が `x-xylem-flutter` で示した鍵だけを、翻訳のパッケージの ARB に書く。書いたファイルはコミットする。SHA-256 の違うファイルが来れば止まる。道具は `tools/FlutterArbImport` に置き、取り込み元のタグのコミット（`737ba8f8`）と、取り込むファイルごとの SHA-256 を、道具のフォルダの一覧に持つ（決定（[PR #1059 の問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））。
  - **手で書いた訳と未翻訳の一覧（決定（[PR #1059 の問い 6](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7435407551)））:** オーナーが決めたのは次の 3 つである。1 つのロケールの訳が 1 つのファイルにあり、レビューする人がアプリの ARB（行 LC3）と同じ形で読めるためである。
    - Flutter に対応する文が無いメッセージの日本語（§7「キーの表示」の 7 つのキーなど）は、翻訳のパッケージの `ja` の ARB に手で書く。
    - 道具は翻訳のパッケージの ARB を書き直す時、`x-xylem-flutter` の付いた鍵の値だけを書き、ほかの鍵（手で書いた訳）はそのまま残す。手で書いた鍵に、後から雛形が `x-xylem-flutter` を付けたら、道具は止まる。
    - ~~`@@x-xylem-untranslated` は、道具がファイルごとに書く。~~ 下の「未翻訳の一覧を求める」で改めた。未翻訳の鍵は、今も雛形の鍵のうちその ARB に無い鍵（Flutter に訳の無い鍵と、上の `ps` の英語の写し）であり、それを生成器が求める。
  - **未翻訳の一覧を求める（決定（[Issue #1518 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1518#issuecomment-7906205159)）。5 つとも推奨のとおり）:** 一覧が 1 行なので、部品の行が自前の鍵を 1 つ足すたびに 100 を超えるファイルのその行が変わり、並んだ PR どうしが必ず衝突した（2026-12-21 に #1499、#1504、#1507 で 3 回）。
    - 翻訳のパッケージは `[assembly: MessageTranslations(..., MissingKeysAreUntranslated = true)]` と宣言し、ARB に `@@x-xylem-untranslated` を書かない。道具は一覧を書かず、ファイルにあれば消す。生成器が、雛形の鍵のうちそのファイルに無く、地域と文字体系ではその言語のファイルにも無い鍵を、雛形の順に求めて `UntranslatedFor` の一覧にする。雛形の言語のロケールは持たない。今までの道具の一覧と同じ規則で、Flutter の gen-l10n も同じ規則で数える（Flutter 3.47.8 の `packages/flutter_tools/lib/src/localizations/gen_l10n.dart` 1033〜1036 行目と 1061〜1071 行目）。Flutter は一覧を ARB に持たず、`untranslated-messages-file` は生成の時に書く報告である（同じファイルの 1452〜1475 行目と 1499〜1531 行目）。この形の翻訳では、XYLEM026 は出さない。今までも道具が欠けた鍵をすべて挙げていたので、出る警告は変わらない。
    - 生成したソースは、移す前と後でバイトまで同じだった（翻訳のパッケージの 117 個の `.g.cs`）。NativeAOT の出力は変わらない。
    - 一覧が残っているファイルは、警告 XYLEM032 にする。生成器はその一覧を読まない。黙って捨てると、書いた鍵がなぜ効かないかが分からない（XYLEM012 と同じ理由）。
    - 道具は、各ファイルの鍵を名前の順（ordinal）に書く。雛形は部品ごとの順のままで、生成器は訳のファイルの順を読まない。順が変わっても、生成するソースは変わらない。Flutter の鍵を雛形の末尾に足すと、今までは全ロケールのファイルの最後の行が変わっていた。名前の順なら、2 本の PR の別々の鍵は別の行に入る。dotnet の XliffTasks も、別々の枝で足した時の衝突を減らすために、`.xlf` の項目を並べて保つ（dotnet/arcade の `src/Microsoft.DotNet.XliffTasks/README.md` 40〜44 行目）。
    - 未翻訳の鍵の検査は 2 つのテストで行う。1 つは `MessagesGeneratorTests` で、すべての翻訳のファイルについて、生成器の一覧が、テストの中でファイルから求めた鍵と同じことを確かめる。期待値をコミットした一覧にすると、また衝突する。もう 1 つは `PrimitiveTranslationsTests` で、`ja` の一覧が空であることを確かめる。今までは、`ja` に自前の鍵の訳を書き忘れると道具が一覧に足し、差分に見えていた。一覧が無くなった後は、このテストが見る。
  - **その決定から決まること（決定そのものではない）:** 道具が止まった時は、手で書いた訳と Flutter の訳のどちらを取るかを人が決め、片方を消してから道具を回し直す。`en` と `ja` のほかの言語のファイルでは、7 つのキーの鍵が未翻訳になる（上の「未翻訳の一覧を求める」）ので、翻訳漏れの警告（XYLEM026）は出ない。
  - **実装の 2 つ目が置いた形（Issue #1058）:**
    - **一覧:** 道具の一覧は `tools/FlutterArbImport/flutter-l10n.lock` である。`commit` の行が取り込み元のコミットを、ほかの行が、ファイルの SHA-256 と Flutter のリポジトリの中の道のりを持つ。3 つの組の ARB 347 個と `LICENSE` を挙げる。道具は、各ファイルをそのコミットの `raw.githubusercontent.com` から `vendor/.cache/flutter-l10n-737ba8f8/` に 1 度だけ落とし、SHA-256 が違えば何も書かずに止まる。テストは `--source`・`--lock`・`--out` で、自分で作ったファイルに道具を回す（`tools/CldrTableGen` と同じ形）。ゲート（`build.ps1`）は、コミットした ARB の写しに道具を回し、書いたファイルが写しとバイトまで同じでなければ止まる。取り込み元は `vendor/build.ps1` の固定したアーカイブと同じく初回だけ落とし、CI は `vendor/.cache/flutter-l10n-*` を一覧の内容を鍵にして持ち回る。
    - **道具が書いた鍵の印:** 道具は、書いた鍵の `@鍵` に、雛形と同じ `"x-xylem-flutter": "<組>"` を書く。この印の無い鍵が、手で書いた鍵である。道具は印のある鍵をすべて書き直し、雛形が印を外した鍵はファイルから消える。手で書いた鍵（印の無い鍵）に雛形が印を付けていれば止まる。別の一覧を持たずに、ファイルを読む人にも、どの値が Flutter のものかが見える。
    - **Flutter の値に替えた手の訳（決定（[Issue #1058 の #1076 の O1](https://github.com/YUKIKEDA/XylemUI/issues/1058#issuecomment-7449901602)）。推奨の A）:** Flutter の値が誤っている鍵は、手で書いた訳にし、`@鍵` に `"x-xylem-replaces-flutter": "<理由>"` を書く。道具は、雛形が印を付けた鍵でも、この属性のある手の訳では止まらず、その値を Flutter の値の代わりに残す。Flutter 3.47.8 の `material_fr_CA.arb`（64〜65 行目）は Page Up を "Bas page"、Page Down を "Haut page" と逆に書いている。`primitives_fr_CA.arb` は、ケベック州のフランス語局（OQLF）の略語 "Page préc." と "Page suiv." を持つ（[OQLF『Je clique en français』](https://bac-lac.wayback.archive-it.org/web/20061227162348/http://www.oqlf.gouv.qc.ca/ressources/ti/clique.pdf) 8 ページのキーの名前の表、[GDT の「touche Page précédente」](https://vitrinelinguistique.oqlf.gouv.qc.ca/fiche-gdt/fiche/8392722/touche-page-precedente)）。Flutter には報告しない。
    - **複数形と差し込み:** `$name` と `${name}` を `{name}` に変え、ICU が読む文字（`'`・`{`・`}`、複数形の中の `#`）を引用にする。接尾辞の複数形は、Flutter の `Intl.pluralLogic`（`intl` の `lib/intl.dart` 321〜365 行目）と同じ形を選ぶ ICU の `plural` にする。`Zero`・`One`・`Two` の形は `=0`・`=1`・`=2` に、ロケールの区分はその区分の形（無ければ `Other` の形）に当てる。ロケールの区分は、生成器の CLDR の表（`CldrLocaleTable.g.cs`）から、道具がソースを取り込んで読む。区分を生成器と同じ表から取るので、XYLEM023・XYLEM024 は出ない。
    - **地域と文字体系のファイル（決定（[Issue #1058 の実装の 2 つ目の問い 1〜3](https://github.com/YUKIKEDA/XylemUI/issues/1058#issuecomment-7438628511)）。3 つとも推奨のとおり）:** Flutter の地域のファイルは言語のファイルのほぼ全文の写しで、Flutter の生成器は、言語のクラスと違う値だけを上書きする（`generated_material_localizations.dart` の `MaterialLocalizationEnAu` は 26 個）。XylemUI の生成器はファイルにある鍵をすべて上書きするので、道具が、言語のファイル（`en_*` は雛形の英語）と違う値だけを書く。地域のファイルを除いて探した時に同じ値が見つかる地域（`material_de_CH.arb` はキーの名前を持たない）は書かない。地域のファイルの未翻訳の鍵は、そのファイルにも言語のファイルにも無い鍵で、`en_*` は持たない（今は生成器が求める。上の「未翻訳の一覧を求める」）。Flutter は、地域の無い `zh_Hant` を、最初の Hant の地域（`zh_HK`）の値で補う（`dev/tools/localization/localizations_utils.dart` 67 行目と 138〜185 行目）。道具も `primitives_zh_Hant.arb` を書き、`zh-Hant` と `zh-MO` が簡体字に落ちないようにする。
    - **`ps`:** Flutter 3.47.8 の `material_ps.arb` では、キーの名前の 28 個の鍵の値がすべて英語と同じなので、`primitives_ps.arb` はキーの名前の鍵を持たない。行 B2a の評価の 4 つの鍵、行 B7 のダイアログの 4 つの語、行 TB1 のタイトルバーの 4 つの鍵（§13.1「タイトルバー」）、行 B1 の Switch と SplitButton の種類の名前の 2 つの鍵を足した後は、Flutter の訳がある 5 つ（`closeButtonLabel` とダイアログの 4 つの語）だけを持ち、雛形の 49 個のうち残りの 44 個は未翻訳になる。
    - **大きさ（Issue #1058 の受け入れの「測ること」）:** NativeAOT の実行ファイルで、翻訳のパッケージを参照するだけでは大きさが変わらず（ロケールを宣言しないアプリ）、`ja` を宣言すると 6,144 バイト、106 のロケールをすべて宣言すると 216,064 バイト増える。宣言しないロケールのクラスと訳は残らない。増分のバイトの内訳は [`docs/benchmarks/lc4-translations-size.md`](../benchmarks/lc4-translations-size.md) に書いた。
- **ライセンス（行 LC4 の文）:** 道具が、取り込み元のタグの Flutter の `LICENSE`（BSD 3 条項）を `src/XylemUI.Primitives.Translations/LICENSE-Flutter.txt` に書く。SHA-256 は、ARB と同じく道具の一覧で固定する。CLDR の前例（`src/XylemUI.Core/LICENSE-CLDR.txt`。`XylemUI.Core.csproj` 66 行目が `PackagePath="\"` でパッケージの根に入れ、57〜60 行目が、ファイルが無ければ pack を止める）と同じく、プロジェクトのフォルダに置いてパッケージの根に入れ、無ければ pack を止める。ARB は同じプロジェクトの中にあるので、写しを ARB の隣にもう 1 つ置かない。§9 の表と、行 P10 の第三者の一覧に、アプリの配布物に表示が要ると書く。
- **アプリへの届け方（Issue #1058 の Grill の問い 8 でオーナーが決定）:** アプリは、参照を足さずに翻訳のパッケージを得る。翻訳のアセンブリは Primitives を参照するので、Primitives のパッケージは翻訳のパッケージに依存できない（NuGet の NU1108「Cycle detected: A -> B -> A」）。依存するのは `XylemUI.Desktop` で、行 LC4 の実装の 2 つ目が `XylemUI.Desktop.csproj` から翻訳のプロジェクトへの `ProjectReference` を足す（[PR #1059 のレビュー](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434934471) の B1 の後、Issue #1058 の問い 8 の決定に沿って選び、オーナーが決定（[PR #1059 のコメント](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7435407551))）。問い 8 の「アプリがすでに参照するパッケージ」に当たるのは、`XylemApp.Run` で起動するどのアプリも参照する `XylemUI.Desktop` だけである。Fluent のテーマを使わずに Primitives の部品を使うアプリ（今のサンプルの Todo と Counter。`samples/Todo/Todo.csproj` 8〜9 行目）は `XylemUI.Theme.Fluent` を参照しないので、テーマに依存させると、それらのアプリの部品が黙って英語になる（問い 8 で退けた形）。Avalonia でも、起動のパッケージ `Avalonia.Desktop` が、部品を持つ `Avalonia` のパッケージに依存する（`b90a75d7` の `src/Avalonia.Desktop/Avalonia.Desktop.csproj` 10 行目、`Avalonia.Controls` を入れるのは `build/CoreLibraries.props` 4 行目）。これで `XylemUI.Desktop` は Primitives に依存する。Primitives の部品を使わないアプリでは、その型を NativeAOT が落とす。ただし、`ja` などを宣言したアプリには、Primitives の辞書のそのロケールの登録が残りうるので、実装の 2 つ目が測る増分に入れる。行 C0 が決めるのは、この依存を NuGet のパッケージでどう表すか（パッケージの分け方と依存の書き方）だけである。宣言しないロケールの訳は実行ファイルに残らない（`docs/benchmarks/lc3-registration-size.md`）ので、英語だけのアプリの大きさは増えない。Flutter では、アプリが `flutter_localizations` を足して delegate を並べる。足し忘れると、日本語を宣言したアプリの部品が黙って英語になる。XylemUI の形の結果は、Flutter の文書どおりに設定したアプリと同じである。
- **読み方（Issue #910 の Grill でオーナーが決定）:** 部品は文言を、フレームワークの Context の鍵（`PrimitiveStrings`）から、アプリの文言と同じ形（解決したロケールの不変のオブジェクトをシグナルで返す。上の「メッセージの辞書」の「生成する API」の「不変のオブジェクトと `Use()`」。オブジェクトを表と 24 時間表示の組ごとに 1 つ持つのは、2026-12-05 にオーナーが決定。上の「24 時間表示の届け方」）で読む。部分木ごとに替えられる。
- **つなぎ方（同じ決定）:** Primitives の英語の辞書と翻訳のパッケージは、行 LC3 のモジュールの初期化子での登録でつなぐ（上の「アセンブリをまたぐ辞書」）。アプリが宣言したロケールの訳だけが実行ファイルに残る。
- **英語に落とすメッセージ（同じ決定。書き方は [Issue #1518 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/1518#issuecomment-7906205159) で改めた）:** 翻訳のパッケージの ARB に無い鍵が英語に落ち、生成器がその鍵を一覧にする（上の「未翻訳の一覧を求める」）。G1 は、一覧を生成したコードの `PrimitiveStrings.UntranslatedFor(Locale)` から読む。
- **差し替え:** アプリは、部品の文言を上書きできる。生成した部品の文言の基底を継いだクラスを、部品が文言を読む Context の鍵（`PrimitiveStrings`）で渡す形にする（Flutter の形。メッセージごとの上書きと、実行時に文字列のキーで引く形は採らない。Issue #910 の Grill でオーナーが決定）。基底は、上の「生成する API」の抽象の基底クラスで、文は雛形の文を返す `virtual` のメンバーである。アプリは、変えたい文だけを上書きすればよい（Issue #982 の Grill でオーナーが決定。上の「基底のメンバーの本体」）。
  - **鍵に渡すもの（2026-12-05 にオーナーが決定、[Issue #982](https://github.com/YUKIKEDA/XylemUI/issues/982#issuecomment-7431174001)）:** オブジェクトを表ごとに 1 つにする（上の「生成する API」の「1 つのオブジェクトが持つもの」。推奨）と、上書きのクラスも基底のコンストラクターに表を渡す（上の「基底のコンストラクター」）。そこで、アプリが鍵に渡すのは、上書きのクラスの 1 つのオブジェクトでなく、表から上書きのオブジェクトを作る関数（`Func<LocaleData, PrimitiveStrings?>`。`?` は下の「断る」）とする。部品は、解決した表ごとに関数を 1 度だけ呼び、作ったオブジェクトを表を鍵にして持つ（上の「オブジェクトの持ち方」と同じ形）。1 つのオブジェクトを渡す形では、そのオブジェクトを作った時の表の書式が、別の表が解決した部分木でも使われる。
  - **鍵（Issue #1058 の Grill の問い 7 でオーナーが決定）:** 生成器は、どの辞書にも上書きの鍵 `Override`（`public static Context<Func<LocaleData, T?>> Override`。`j` の書式を持つ辞書は `Func<LocaleData, bool, T?>` で、2 つ目の引数は 24 時間表示。上の「24 時間表示の届け方」）を生成する。`PrimitiveStrings.Override` は、その 1 つである。Flutter の上書きは、型ごとに最初の delegate を使う汎用の仕組みで（`packages/flutter/lib/src/widgets/localizations.dart` 57〜66 行目、`packages/flutter/lib/src/material/app.dart` 612〜625 行目）、どのライブラリの辞書にも効く。`Override` は生成するメンバーなので、同じ名前になる鍵は XYLEM017 にする（上の「名前にできない鍵」）。
  - **読む所（決定（[PR #1059 の問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1059#issuecomment-7434755894)））:** `Use()` は、呼んだ所の部分木の `Override` を `TryUse` で引く。置かれていなければ、今のとおり表ごとのオブジェクトを返す。置かれていれば、関数を鍵にした `ConditionalWeakTable` の中に、表（`j` の辞書は表と 24 時間表示の組）を鍵にしてオブジェクトを持ち、表のシグナルが変わった時だけ関数を呼ぶ。
  - **`Override` を替えた時（§2.13 から決まること。PR #1059 のレビューの O6）:** `Override` に置くのは関数で、シグナルではない（Issue #1058 の問い 7）。Reactive Context の値は、引いた時に 1 度だけ探す（§2.13）ので、置いた関数を後から別の関数に替えても、引き終えた部品は気付かない。実行中に上書きを切り替えるアプリは、`Override.Provide` で包んだ部分を `Show` などで作り直す。関数が返すオブジェクトが替わるのは、表（`j` の辞書では表と 24 時間表示の組）が変わった時だけである。
  - **断る（Issue #1058 の Grill の問い 14 でオーナーが決定）:** 関数が `null` を返した表は、上書きせずに、登録した束（上の「束を探す順」）で作る。部品は `null` も表ごとに覚え、表が変わらなければ関数を呼び直さない。Flutter の delegate も、`isSupported` が `false` を返したロケールでは次の delegate に進む（`widgets/localizations.dart` 123 行目と 57〜66 行目）。
  - **ロケールの文を残す（Issue #1058 の Grill の問い 13 でオーナーが決定）:** 上書きのクラスは、基底だけでなく、ロケールのクラス（`PrimitiveStringsJa`）も継げる（上の「子クラスの名前」の「公開」）。基底を継いだクラスで `ja` の 1 つの文を替えると、ほかの文は雛形の英語になる。`PrimitiveStringsJa` を継げば、ほかの文は日本語のまま残る。差し込みのある文の 2 つの版の両方を上書きすること（XYLEM140）は、どちらを継いでも同じである。
  - **実装の 3 つ目が置いた形（Issue #1058）:**
    - **ロケールのクラスのコンストラクター:** 前は主コンストラクター（`internal sealed class AppStringsJa(LocaleData tables) : AppStrings(tables)`）だった。主コンストラクターには別のアクセスを付けられず、`public` のクラスでは `public` になるので、本体のあるコンストラクターに替えた。書式のフィールドは、宣言での初期化をやめ、コンストラクターの中で代入する。
    - **オブジェクトの持ち方:** 基底は、関数を鍵にした `ConditionalWeakTable` を 1 つ持ち、値のクラスが表を 2 つ持つ。1 つは、表のシグナル（`j` の辞書は表と 24 時間表示のシグナルの組）ごとの `Computed` を持ち、`Use()` が同じ部分木で同じシグナルを返す。もう 1 つは、表ごとに、関数が作ったオブジェクトと、関数を呼び終えたかの印を持つ（`j` の辞書は 24 時間表示ごとに 2 つ）。印があるので、関数が `null` を返した表でも呼び直さない（上の「断る」）。関数を呼ぶのは `Use()` の `Computed` だけで、`Computed.Get` は、計算の前に `UiThread.VerifyAccess` でスレッドを確かめる（§2.12。ほかのスレッドでは例外を投げ、関数は呼ばれない）。そのため、オブジェクトと印は排他の仕組みなしで持ち、関数は表ごとに 1 回だけ呼ばれる。
    - **表の値の型:** `ConditionalWeakTable` の値は、辞書の中のクラスで、コンストラクターを `internal` にする。`TValue` の注釈（`DynamicallyAccessedMembers(PublicParameterlessConstructor)`）は値の型の公開のコンストラクターをリフレクションのために残し、値が `ConditionalWeakTable` だと、NativeAOT がアプリのすべての配列の総称のインターフェースまで残す。測った場面（`en`）では、直す前の形の増分が 44,544 バイト、直した後の形の増分が 5,120 バイトで、差は 39,424 バイトだった（内訳は [`docs/benchmarks/lc4-override-size.md`](../benchmarks/lc4-override-size.md) の「直す前と後の差」）。`j` の辞書が行 LC3 から持っていた、24 時間表示のシグナルを鍵にした表も、同じクラスに包んだ。`j` の辞書を 1 つ持つ場面（`hours`）では、包まない形より 41,472 バイト小さい。
    - **大きさ（設計の「公開」の測り直し）:** NativeAOT の実行ファイルで、公開と `sealed` をやめたことによる増分は 0 バイトだった。上書きの鍵の仕組みは、どの形のアプリにも 4,896 バイトのノード（ファイルでは 4,608〜5,120 バイト）を足す。内訳は [`docs/benchmarks/lc4-override-size.md`](../benchmarks/lc4-override-size.md) に書いた。
    - **XYLEM140 の見分け方:** アナライザー `HalfOverrideAnalyzer` は、クラスの上書きのメソッドから、上書きの元をたどって最初に宣言した型を探し、その型に `GeneratedCode("XylemUI.Generators", …)` があれば辞書のメッセージとする。生成した基底の `virtual` のメソッドは、差し込みのあるメッセージの 2 つの版だけである（差し込みの無いメッセージはプロパティ）。そこで、`void` を返す方を書き手の版、ほかを文字列の版とし、同じ名前で引数が 1 つ多いか少ない上書きが同じクラスに無ければ知らせる。クラスごとに調べ、基底のクラスが上書きした版は数えない（決定（[Issue #1058 の実装の 3 つ目の問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1058#issuecomment-7449465490)）。C# の CS0659 も、`Equals` と `GetHashCode` をクラスごとに調べる）。修正の提案は持たない。正しい本体を書けず、文字列の版を呼ぶ本体はフレームの経路で文字列を作るからである（決定（[Issue #1058 の実装の 3 つ目の問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1058#issuecomment-7449465490)））。

**アプリが部品に渡す文字（行 LC6、Issue #2547。決定、https://github.com/YUKIKEDA/XylemUI/issues/2547#issuecomment-8307242740 ）:**

- **出ている間ずっと残る文字は関数で渡す:** 部品が出ている間ずっと見せる、または読ませる文字は、`Func<string>`（無しを許す欄は `Func<string>?`）で受け取る。部品はその関数を effect の中で呼ぶ。関数が読む signal（アプリの言語の文言など）が変わると、画面の文字と支援技術に渡す文字を書き直す。前は `string` で受け取り、部品を作る時に 1 回だけ読んだので、アプリが言語を切り替えても前の言語のまま残った。メニューやコマンドバーの名前（Core の `AppMenuItem.Title`）と、範囲のスライダーのつまみの名前（`SliderOptions.StartName`・`EndName`、Issue #2534）と同じ形である。当てはまる欄は次の 15 行（16 欄）で、型だけが変わる。`null` と空の文字の意味は今のまま残す。
  | 型.欄 | 新しい型 | 切り替えで書き直す物 |
  | --- | --- | --- |
  | `TextFieldOptions.Placeholder` | `Func<string>?` | 空の欄の薄い字と、読み上げの placeholder |
  | `PasswordFieldOptions.Placeholder` | `Func<string>?` | 同上 |
  | `SearchFieldOptions.Placeholder` | `Func<string>?` | 同上 |
  | `AutoCompleteOptions<T>.Placeholder` | `Func<string>?` | 同上 |
  | `MentionFieldOptions<T>.Placeholder` | `Func<string>?` | 同上 |
  | `TokenFieldOptions<T>.Placeholder` | `Func<string>?` | 同上 |
  | `OtpFieldOptions.Placeholder` | `Func<string>?` | 各マスの薄い字と、読み上げの placeholder |
  | `FontPickerOptions.Placeholder` | `Func<string>?` | 選んでいない時の箱の字 |
  | `SelectOptions<T>.Placeholder` | `Func<string>?` | 選んでいない時の箱の字と、読み上げの値 |
  | `AutoCompleteOptions<T>.NoResultsText` | `Func<string>?` | 候補が無い時の行の字と、その知らせの読み上げ。`null` は辞書の文言、空の文字を返すと行を出さない |
  | `AutoCompleteOptions<T>.LoadingText` | `Func<string>?` | 読み込み中の行の字。`null` と空の文字は `NoResultsText` と同じ |
  | `OverflowListOptions.Name` | `Func<string>?` | あふれた項目の一覧のボタンの、読み上げの名前 |
  | `SplitPane.Name` | `Func<string>?` | その枠の区切りの線の、読み上げの名前（Issue #2547 の表では `SplitViewOptions.Name` と書いた） |
  | `InfoBarContent.Title`・`Message` | `Func<string>`・`Func<string>?` | 出ている InfoBar の題と本文、その読み上げ |
  | `ScheduleResourceColumn.Header` | `Func<string>` | 予定表の、人や部屋の列の見出し |
- **開いている間だけ出る物の文字は、文字のまま渡す:** `ConfirmOptions`・`PromptOptions`・`MessageOptions`・`DialogRequest`・`ProgressDialogOptions`・`ToastRequest` の文字の欄と、`AboutInfo.Legalese` は `string` のまま残す。アプリは出す時に、その時の言語の文字を渡す。開いている間に言語が切り替わった時だけ、前の言語で残る。その欄の XML の説明に、このことを書く。
- 導いた（上の決まり）: まだ実装していない `RichTextFieldOptions.Placeholder`（§13.1）も、出ている間ずっと残る文字なので `Func<string>?` にする。
- **確かめ方:** 上の 16 欄のそれぞれに、アプリの言語を切り替えて、画面の新しい文字と、支援技術に渡す文字（ある欄だけ）を読むテストを置く。
- **却下した形:** `design-decisions.md` の「アプリが部品に渡す文字の形」に書く。

### 4.12 行の揃え方（Issue #1527）

オーナーの決定（Issue #1527、2026-12-21）: Core の文字の葉に、行の揃え方（始まり・中央・終わり）を足す。右から左の時は、始まりと終わりが入れ替わる。退けた案は `docs/design-decisions.md` の「行の揃え方（Issue #1527）」に書いた。下の問い 1〜11 は、設計の PR #1530 でオーナーに問い、2026-12-21 にオーナーがセッションで 11 問すべて推奨の案を選んで決めた（[記録](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)）。

- **目的:** 文字の葉の折り返した各行を、行ごとに、内容の箱の始まり・中央・終わりに置く。行 B6 の空の状態と結果の画面の題と説明（§13.1、PR #1525 の問い 7）は、中央揃えで折り返す。文字の箱を中央に置くだけでは、折り返した 2 行目から始まりに寄る。`Fluent.Persona` の中央揃えも、今はそうなっている
- **値（決定（[問い 1・2](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:**

```csharp
// 名前空間 XylemUI
public enum TextAlignment : byte { Start, Center, End }   // 既定は Start

// ElementExtensions（決定、問い 7）。どの要素にも呼べる。文字の葉には自分の値、ほかの要素には下の文字の葉の既定として書く
public static Element TextAlignment(this Element e, TextAlignment value);   // 値の外は ArgumentOutOfRangeException。UI スレッドから呼ぶ
```

  - Start は行を始まりの辺に、End は終わりの辺に寄せ、Center は内容の箱の中央に置く。左右で決まる値（Flutter の `left`・`right`）は持たない（決定（[問い 1](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））。両端揃え（Justify）は、行 T18 では持たず（決定（[問い 2](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））、行 T19 で足す（下の「両端揃え」）
- **書字の向き（決定（[問い 3](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:** 左から右の葉では、Start が左で End が右である。右から左の葉では、Start が右で End が左になる。Center は向きによらない。葉の向きは、葉を作った所でいちばん近くに置かれたロケールの向き（§4.11「書字の向き」の `Localization.DirectionOf`）で、ロケールが変わればそれに従う。ロケールの無い所で作った葉は、左から右である。葉に言語を付けても（`.Language`）、向きは変わらない。行 P03b9 がロケールをノードの向き（`LayoutStyle.Direction`）につないだら、葉はその値を読む（§3.5「途中の段」）。これは行を寄せる向きである。文の中の並びの向き（段落の向き）は、中身から決める（§4.2「段落の向き」）
- **基準の幅（決定（[問い 4](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:** 行を置く幅は、layout が確定した葉の内容の箱の幅 $W$（border box の幅から padding と border を引いた幅）である。行 $i$ の幅を $w_i$（行末の空白を除いた幅、`LaidLine.Width`。決定（[問い 5](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））とすると、行の左端 $x_i$ は、内容の箱の左端から測って次のとおりになる。

$$
x_i = \begin{cases} 0 & \text{左に寄せる行（左から右の Start、右から左の End）} \\ (W - w_i)/2 & \text{Center} \\ W - w_i & \text{右に寄せる行（左から右の End、右から左の Start）} \end{cases}
$$

  - 揃え方は、計測も折り返しも変えない。葉の返す大きさ、内容の幅、`LineBreakCache` の鍵は今のままである。箱が行より広い時（親が伸ばした葉、幅を指定した葉）に、余った幅の中で行が動く。max-content で測った葉では $W$ が最も広い行の幅になるので、強制改行で分けた行どうしが揃う
  - 比べた上流: Avalonia は、計測では左に揃え（12.1.4 の `src/Avalonia.Controls/TextBlock.cs` 690 行目の `IsMeasureValid ? TextAlignment : TextAlignment.Left`）、配置で決まった大きさで揃え直す（同 858〜876 行目の `ArrangeOverride`）。Flutter の `TextPainter` は、行を幅の制約の中で揃えた後、内容の幅（制約の最小と最大の間に収めた幅、3.47.8 の `packages/flutter/lib/src/painting/text_painter.dart` 414〜418 行目）との差だけ全体をずらす（同 452〜461 行目）。`RenderParagraph` の大きさは、制約に収めた文字の大きさなので（`rendering/paragraph.dart` 970 行目）、固い制約では箱の幅で揃う。GTK 4.18.6 の `justify` は行どうしの揃え方で、箱の中の置き場所は別の `xalign` が決める（`gtk/gtklabel.c` 2480〜2491・1366〜1389 行目）
- **箱より広い行（決定（[問い 6](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:** $W - w_i < 0$ の行（1 つの書記素が行の幅より広い時）は始まりの辺に寄せ、終わりの辺の外へはみ出させる。左から右では $x_i = 0$、右から左では $x_i = W - w_i$（負の値）である
- **行末の空白（決定（[問い 5](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:** 行末の空白と強制改行の文字は、今と同じく幅に入れず、行の外へはみ出させる（§4.1「折り返し」）。揃え方もこの幅で決めるので、右に寄せた行の行末の空白は、内容の箱の外に出る。揃え方で左の辺から離れた行（Center、左から右の End、右から左の Start と End）では、行末の空白の後のキャレットを、内容の箱の中（0 から $W$ まで）に収めて描く。左に寄せた行（左から右の Start、右から左の End）のキャレットは今のまま収めない。1 行の TextField の葉は、文字が見える幅より広い時、行末の空白を除いた内容の幅しか持たない（`src/XylemUI.Primitives/TextField.cs` 163〜170 行目）ので、収めると、はみ出した既定の Start の欄で末尾に打った空白の後のキャレットが動かなくなるからである（決定（[実装の問い A](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910330215)））。SkParagraph も空白を除いた幅で揃え（`modules/skparagraph/src/TextLine.cpp` 336〜354 行目、`TextLine.h` 77〜80 行目）、Flutter はキャレットを内容の幅に収める（`text_painter.dart` 1468〜1478 行目）。そのため、右に寄せた 1 行の欄（右から左の言語の既定の Start など）で文の終わりに空白を打っても、キャレットは動かず、次の文字を打つと正しい所に出る。これは今のままにする（決定（[行末の空白の後のキャレット](https://github.com/YUKIKEDA/XylemUI/pull/1550#issuecomment-7947481066)））。Flutter の欄も、キャレットを内容の幅に収める（`rendering/editable.dart` 1822〜1829 行目、3.47.8）
- **行の左端を使う所:** 次のすべてが、同じ $x_i$ を足す
  - 描画: 字形、範囲の背景、装飾の線、選択の背景を、$x_i$ だけ右にずらして描く（§5.0 の文字の葉の描画、`WindowFrames.DrawText`）
  - キャレット（`TextCaret.CaretGeometry`、§4.3）: 行の中の位置に $x_i$ を足す。IME の位置の問い合わせ（§4.7 の `BoundsOf`）、TextField と選べる領域のキャレット、a11y のリンクの矩形（§4.4.1）は、どれもこの値を使うので、揃え方に従う
  - 点からの位置（`TextCaret.HitTestText`）: 点の $x$ から $x_i$ を引いてから探す。行の左端より左の点は行の左端の位置に、右端より右の点は行の右端の位置になる（今と同じ）。Flutter（`text_painter.dart` 1714〜1718 行目）と Avalonia（`src/Avalonia.Base/Media/TextFormatting/TextLineImpl.cs` 241 行目）も、揃えたずれを引いてから探す
  - 点の下の書記素（`TextCaret.ClusterAt`。リンクの当たり判定と選べる領域が使う）: 点の $x$ から $x_i$ を引いてから探す。行の左端より左の点（$x < x_i$）では、どの書記素も返さない。右の端は今のまま、行の字形の幅の終わり（行末の空白の字形を含む）で、そこから先の点も返さない。Flutter の段落も、字形の箱で範囲を当てる（3.47.8 の `rendering/paragraph.dart` 851〜870 行目）（決定（[実装の問い B](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910330215)））
  - インラインオブジェクト（§4.8）: 子を、$x_i$ に行の中の位置を足した所に置く（`LayoutEngine.PlaceInlines`）
- **a11y:** 新しい値は出さない。読み上げの順と文字は変わらず、リンクの矩形（上のキャレット）だけが揃え方に従う。AccessKit は揃え方の値（`accesskit/src/lib.rs` 653〜658 行目の `TextAlign`）を持ち、Windows では文字の範囲の属性 `UIA_HorizontalTextAlignmentAttributeId` に出す（`adapters/windows/src/text.rs` 473 行目）。XylemUI の文字の葉は文字の範囲の口（Text パターン）を持たないので（`src` に属性を返す口は無い）、出す先が無い
- **変えた時（決定（[問い 8](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:** 揃え方が変わった葉には、layout の印を付ける（`ChangeKind.Layout`。行 T18 の実装で足した種類で、印は Layout・Paint・HitTest。§2.4）。葉の大きさは変わらないので、内容の変化と同じ L5 の経路（§2.4.1「大きさが変わらなければ親で止める」）を通り、葉だけを前回の入力で layout し直す。キャッシュの鍵は変わらないので、折り返しはやり直さずにキャッシュが当たり、確定の時にインラインオブジェクトを置き直す。等しい値なら何もしない。ロケールの向きが変わった葉も同じ印を付ける（言語も変わった葉は、フォントの変化の印）
- **受け継ぎ（決定（[問い 7](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:** 揃え方は、行 TS1 の容器が渡す文字のスタイル（§2.13、§3.2「容器が渡す文字のスタイル」）と同じく受け継ぐ。葉が自分で付けた値、最も近い容器の値、それより遠い容器の値、既定（Start）の順に決まる。Flutter の `DefaultTextStyle.textAlign`（`packages/flutter/lib/src/widgets/text.dart` 66・128・757 行目）と、Avalonia の受け継ぐ添付プロパティ `TextBlock.TextAlignment`（`TextBlock.cs` 122〜126 行目の `inherits: true`）と同じである。文字のスタイルを丸ごと書く内部の口（`UiTree.SetTextStyle`）は、`TextStyle` に揃え方が無いので、葉が揃え方を受け継ぐか自分で付けたかを変えない。`Icon` は、受け継いだ揃え方にも右から左の言語にも左右されず、自分で中央に揃える（決定（[アイコンの揃え方](https://github.com/YUKIKEDA/XylemUI/pull/1550#issuecomment-7933316041)））。WinUI の `FontIcon` は中の `TextBlock` を `TextAlignment.Center` にし（`dxaml/xcp/core/core/elements/icon.cpp` 356〜357 行目）、Flutter の `Icon` は絵を `Center` で包む（`packages/flutter/lib/src/widgets/icon.dart` 354 行目）
- **描く関数（決定（[問い 9](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:** `TextLayout` に `SetAlignment(TextAlignment alignment, Direction direction)` を足す。基準の幅は、`LayoutText` が返す行の箱の幅（最も広い行の幅）で、行どうしを揃える。箱そのものは、描く関数が `DrawText` の位置で置く。GTK の `justify` と同じ分け方である
- **TextField（決定（[問い 10](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））:** 欄の葉も、受け継いだ揃え方に従う。1 行の欄の葉は、内容の幅より縮まず（`FlexShrink = 0`）、欄の見える幅まで伸びる（`FlexGrow = 1`、`src/XylemUI.Primitives/TextField.cs` 163〜170 行目）。見える幅より短い文字は、欄の幅からキャレットの分を引いた幅の中で揃う。広い文字は、葉が内容の幅になり、揃え方によらず始まり（$x_i = 0$）から並べて、今のままキャレットが見えるようにスクロールする。プレースホルダーも、キャレットの分を同じだけ空け（172〜176 行目）、同じ幅の中で同じ揃え方で置く。文字が空の時のキャレットは、幅 0 の行を揃えた位置に置く。Avalonia の `TextBox.TextAlignment` も、`TextBlock` の受け継ぐプロパティを持ち直したものである（`TextBox.cs` 168〜169 行目）
- **費用:** $x_i$ は、読む時に $W$ と $w_i$ から求め、行ごとの配列を持たない。葉は揃え方と向きを 1 バイトで持ち、確定した内容の箱の幅は `LineBreakCache` が持つ。どの物も大きくならない（行 T18 の実装で測った、§3.2「メモリ」）。layout の時間は、§11.3 の 10,101 個の文字の葉のリサイズ（`resize-text`）を main と並べて測り、既定（Start）の葉で見分けられないことと、すべてを Center にした葉の値を報告する。描く段の時間も同じ場面で報告する。揃え方を変えた葉の layout、描画、キャレットと点からの位置は割り当て 0 である（割り当て 0 のテスト）
- **確かめ方（第 2 層、Core）:** 同梱のフォントで、折り返した各行の $x_i$ を、3 つの値と 2 つの向きのそれぞれで確かめる（伸ばした箱、幅を指定した箱、max-content の葉、強制改行で分けた行、箱より広い行、行末の空白）。`CaretGeometry`・`HitTestText`・`ClusterAt` が同じ $x_i$ に従うこと、行末の空白の後のキャレットが箱に収まること、インラインオブジェクトの位置、受け継ぎの順、等しい値で印が付かないこと、変えた時に折り返しをやり直さないこと（キャッシュが当たる）、ロケールの向きが変わった時に Start と End が入れ替わることを確かめる。`TextLayout` と TextField（決定（[問い 9・10](https://github.com/YUKIKEDA/XylemUI/pull/1530#issuecomment-7910127187)））も、同じ表で確かめる

#### 両端揃え（行 T19、Issue #1787）

折り返した行の字の間を広げ、行の両端を内容の箱の両端に合わせる。空白の無い日本語の行も揃う。オーナーが 2026-12-23 に問い 1〜10 を決めた。退けた案は `docs/design-decisions.md` の「両端揃え」に書いた。比べた上流は、Chromium `87b2475f`、Skia `fae1d2bd`、Avalonia `2d79ba55`、CSS Text 3（csswg-drafts `59cadb25`）、JLREQ `ba7b2b7c`、zed `8dd255c3` である。

- **公開の口（決定（[問い 6](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997606445)））:** `TextAlignment` の末尾に `Justify` を足す。既定は Start のままで、受け継ぎと印（`ChangeKind.Layout`）はほかの値と同じである。広げる場所を選ぶ口は持たない。Flutter、Avalonia、WinUI、DirectWrite も揃え方の値 1 つで表す。GPUI は両端揃えを持たない（`crates/gpui/src/style.rs` 423〜433 行目）

```csharp
public enum TextAlignment : byte { Start, Center, End, Justify }
```

- **広げる行（決定（[問い 3](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997543195)、[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997605739)、[問い 8](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997607826)））:** 折り返しで終わる行だけを広げる。次に挙げる行は広げず、始まりに寄せる
  - 葉の最後の行と、強制改行で終わる行（`LineSpan.Mandatory`）。そのため、折り返さない文字と 1 行の文字はいつも Start と同じになる
  - 省略記号で切った行（§4.13）。SkParagraph と Avalonia も広げない（`TextLine.cpp` 1328〜1334 行目、`TextLayout.cs` 692〜707 行目）
  - 広げる所が 1 つも無い行と、余りが無い行（$W \le w_i$）
- **行の左端:** 広げた行は内容の箱を埋めるので、左から右でも右から左でも、箱の左端から始まる。広げない行は Start と同じ式（上の「基準の幅」）で決まり、右から左では右に寄る

$$
x_i = \begin{cases} 0 & \text{広げた行（どちらの向きも）} \\ 0 & \text{広げない行、左から右} \\ W - w_i & \text{広げない行、右から左} \end{cases}
$$

  - $w_i$ は広げる前の幅である。広げた行は幅の値（`LaidLine.Width`）も $W$ に書き換えるので、同じ式 $W - \text{Width}$ が 0 になる。描画、キャレット、当たり判定、インラインオブジェクトは、広げた後の値を読む。広げる前の $w_i$ で置くと、右から左の行が箱の右へ余りの分だけはみ出す
- **広げる所（決定（[問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997541721)、[問い 2](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997542332)））:** 行の中で隣り合う 2 つの書記素の境のうち、次のどちらかに当たるもの。行の最初の字の前、最後の字の後、行末の空白の中には無い
  - 行の頭の空白（字下げ）も広げない（決定（[問い 10](https://github.com/YUKIKEDA/XylemUI/pull/1819#issuecomment-8001221347)））。広げると、段落の最初の行の字下げの幅が、行の長さによって変わる
  - 前の書記素が、語を区切る空白（U+0020、U+00A0）である
  - どちらかが漢字、仮名、日本語の約物、全角の字、絵文字で、そこが折り返せる位置である。折り返せるかは UAX #14 の候補で決めるので、閉じる括弧と句読点の前、開く括弧の後、「――」と「……」の間は広がらない
  - 小さい仮名と「ー」（UAX #14 の CJ）は、普通の仮名として扱い、前も後も広げる。折り返す位置は変えない
  - **ほかの、行の頭に置けない字（決定（[問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997717886)））:** 繰り返しの記号「々」「〻」「ゝ」「ゞ」「ヽ」「ヾ」は、小さい仮名と同じく前も後も広げる。UAX #14 の NS の残り（中黒「・」、全角の「：」「；」、「〜」など）は、前も後も広げない。後だけを広げると、記号が前の字に寄って見える
  - 英単語の中、合字、アラビア文字のつながる字の間は広げない。CSS Text 3 も、つながる字の間に隙間を作ることを禁じる
- **量（決定（[問い 1](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997541721)、[問い 5](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997605739)））:** 余りを、広げる所の数 $n_i$ で等しく分ける。上限は無い。最後の所は、丸めの残りも受け取る

$$
e_i = \frac{W - w_i}{n_i} \qquad (n_i > 0,\ W > w_i)
$$

  - 上流は、Chromium の `auto` が空白の後と漢字・仮名の前後に等しく配り（`justification_opportunity.cc` 34〜124 行目）、Avalonia が折り返せる所に等しく配る（`InterWordJustification.cs`）。SkParagraph は、余りに元の空白の幅も合わせて配り直し、語の間と漢字の前後を同じ幅にする（`TextLine.cpp` 488〜600 行目）。ICU を使うビルドの漢字の判定は Unicode の Ideographic なので（`SkUnicode_icu.cpp` 462〜463 行目）、仮名どうしの間は広がらない。JLREQ は、語の間、和欧の間、日本語の字の間の順に限りを付けて広げる。XylemUI には、その前提になる和欧の間の四分アキが無い
- **縮めない（決定（[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997543950)））:** 約物の空きを詰めて次の行の字を入れる調整は、折り返す位置を変え、揃え方によらず日本語の文すべてに効く。行 T22 で決めた（§4.14「約物の空き」）
- **広げた分の置き場所（作り手の選択）:** layout が $W$ を確定した時に、広げる所の前の書記素の最後の字形の送り（`LaidGlyph.Advance`）に $e_i$ を足す。描画、範囲の背景、下線、選択、キャレット、当たり判定、リンクの矩形、インラインオブジェクトは、どれも送りを足して位置を求めるので、同じ隙間に従う。選択の背景と下線は、隙間でも途切れない。隙間を押した時は、前の書記素と隙間を合わせた幅の半分より左なら前、右なら後のキャレットになる
  - 折り返しと計測は変えない。葉の返す大きさ、内容の幅、`LineBreakCache` の鍵は、広げる前の値で決まる
  - 広げた記録は、その時の $W$ を持つ。同じ $W$ で確定し直した時は何もしない。$W$ か揃え方が変わった時は、`ShapingResult` から行を書き直してから広げる。足した分を引いて戻すと、浮動小数点の誤差が残るためである
  - 広げた行の行末の空白は箱の外に出るので、その後のキャレットは Center と同じく箱の中に収める。広げない行では、左から右の Start と同じく収めない
- **入力欄（決定（[問い 7](https://github.com/YUKIKEDA/XylemUI/issues/1787#issuecomment-7997607190)））:** 欄の葉も従う。1 行の欄は、いつも最後の行なので始まりに寄る。複数行の欄では、折り返した行が広がり、段落の最後の行を打つ間は字が動かない
- **`TextLayout`:** `SetAlignment` が `Justify` も受ける。基準の幅は、行 T18 の問い 9 の決定のとおり、最も広い行の幅である
- **右から左:** 行の左端は上の「行の左端」のとおりに決まる。複数の向きが混ざる行も、並べ替えてから同じ幅に広げる（§4.2「組む流れ」。`BidiTextTests.Justified_FillsTheLine`）
- **a11y:** 名前と読み上げの順は変わらない。文字の位置を返す口は、同じ送りから求める
- **費用:** 両端揃えを付けた葉だけが、確定の時に行の字形を 1 回歩く。割り当ては 0 である。日本語の字は、広げると横の位置が端数になり、¼ 画素の 4 段（§5.0.3）に散るので、同じ字のアトラスの絵が最大 4 枚になる。実装の PR では、付けない葉の `resize-text` が main と見分けられないこと、付けた葉の layout の時間、日本語の本文でのアトラスの使用量と初めて描くフレームの時間を報告する
- **確かめ方（第 2 層、Core）:** 日本語だけ、英語だけ、混在の行で、広げた行の終わりが $W$ に合うこと、広げる所の一覧（句読点、括弧、小さい仮名、「々」、中黒と「〜」、「――」、空白の種類）、広げない行の一覧、右から左の広げた行が 0 から始まり、最後の行が右に寄ること、キャレットと当たり判定が隙間に従うこと、選択と下線が途切れないこと、$W$ を往復させた後の送りが初めと 1 ビットも違わないこと、折り返しの位置が Start と同じこと、割り当て 0 を確かめる

---

#### タブの位置（Issue #2097）

普通の文字（`Text` の葉と文字の欄）のタブ（U+0009）は、行の頭から決まった間隔ごとの位置まで進める。オーナーが 2026-12-26 に決めた（[Issue #2097 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2097#issuecomment-8094822922)、タブの形は [PR #2096 のコメント 8094479391](https://github.com/YUKIKEDA/XylemUI/pull/2096#issuecomment-8094479391)）。どれも推奨の案である。退けた案は `docs/design-decisions.md` の「タブの位置」に書いた。それまでは、タブはほかの制御文字と同じく空白 1 つ分だった（§4.1「強制改行と制御文字の字形」）。コードの欄（§13 の CodeField、`CodeFieldOptions.TabSize`）は、整形の前にタブを桁で数えて空白に替える別の形で、ここには従わない。

- **間隔（決定）:** 葉の文字の大きさ（`FontSize`。範囲で大きさを変えた文字があっても、葉の値）の 4 倍。14 px の文字なら 56 px ごとである。WinUI も段落の既定の文字の大きさの 4 倍にする（microsoft-ui-xaml の `RichTextServices/inc/TextParagraphProperties.h` 130〜133 行目、`TextFormatter/lineservicescallbacks.cpp` 286〜288 行目の `durIncrementalTab`）。アプリが間隔を変える口は持たない（決定。WinUI にも無い）。ブラウザーは空白 8 つ分（CSS Text 3 の `tab-size` の既定。仕様の記述で、Blink は読んでいない）、Skia の paragraph と Flutter は位置をそろえず空白に替える（skia の `skparagraph/src/ParagraphImpl.cpp` 283〜290 行目、flutter の `engine/src/flutter/txt/src/skia/paragraph_builder_skia.cc` 140 行目）
- **進む先（近すぎる時は決定、[Issue #2097 のコメント 8094916402](https://github.com/YUKIKEDA/XylemUI/issues/2097#issuecomment-8094916402)）:** タブの前までの行の幅を $x$、間隔を $T$、タブの空白 1 つ分の幅を $s$ とする。タブの後の字は、$x$ より先の最初の位置 $p = \lfloor x / T \rfloor T + T$ から始まる。ただし $p - x < s / 2$ なら、もう 1 つ先の $p + T$ から始まる。タブの送りはその差である。前の語と次の語がくっついて 1 語に見えないためで、CSS Text 3 の `tab-size` の規則と同じである（仕様の記述）。WinUI の Line Services は閉じたコードで、確かめられない。$s$ は、タブが描く空白の字形の送り（§4.1「強制改行と制御文字の字形」）で、タブの run のフォントの空白の送りに字間を足した物である（作り手の選択。字間を足すのは、描く空白と同じ値を 1 つだけ持つため）

$$
a = \begin{cases} p - x & (p - x \ge s / 2) \\ p + T - x & (p - x < s / 2) \end{cases} \qquad p = \left\lfloor \frac{x}{T} \right\rfloor T + T
$$

- **数え始め（決定）:** 行の頭から数える。折り返した 2 行目のタブは、2 行目の頭から数える（CSS Text 3 と同じ）
- **右から左（決定）:** 文の始まりの端（右から左の段落では右）から数える。UAX #9 でタブは区切り（S）で、段落の段に戻るので、タブの間の部分は始まりの端から順に並ぶ。タブの前までの幅は、始まりの端からの距離と同じになり、進む先の式は向きによらない。向きの混ざる行、折り返した行、両端揃え、省略した行は、`BidiTextTests.Tab_GoesToAStopFromTheParagraphsStart` で確かめる
- **行の終わりのタブ（決定）:** 行の終わり（後ろに空白、タブ、強制改行しか無い所）のタブは、行の末の空白と同じく行の幅に数えず、行の外にはみ出させる。右揃えと中央揃えの行は寄らない
- **両端揃え（決定）:** 最後のタブより後の広げる所だけを広げる（上の「両端揃え」）。タブより前を広げると、そろえた列がずれる
- **省略（決定）:** 「…」で切った行の中のタブも、行の頭から数えた同じ位置にそろえる（§4.13）。末尾で切った行（End）のタブは、切らない行と同じ位置に来る。先頭（Start）と中央（Middle）で切った行の「…」より後ろのタブは、行の頭から「…」と前の部分を含めて数える
- **選択とキャレット（決定）:** タブは 1 つの書記素で、送りはタブの空き全体である。空きの左半分を押すとタブの前、右半分なら後ろにキャレットが入り、選ぶと空き全体に帯が出る。どれも、ほかの字と同じく字形の送りから求める
- **内容の幅:** 最大は、幅に限りの無い時の行の幅（タブを位置で数える）である。最小は、折り返せる所ごとに分けた時の最も広い部分で、タブは UAX #14 の BA なので後ろで折り返せ、行の終わりのタブは幅に数えない。そのため、最小の幅はタブの無い文字と同じに決まる
- **作り（作り手の選択）:**
  - Pass1（`ShapingResult.Shape`）は、#2079 で入れた「描かない文字」の検索（文全体を 1 回、当たれば run ごと）に当たった run だけで、タブの位置を数えて表に持つ。タブの送りは、その時は空白 1 つ分のままである
  - 折り返し（`Wrap`）の幅の比べ（`TrimmedWidth`）は、表が空でなければ、行の頭から、表のタブごとに位置まで進めて幅を求める。同じ行の次の候補では、前の候補までに進めたタブを覚えておき、その後のタブだけを進める。空なら今の前の和の差（`_x`）だけである
  - `Wrap` と Pass2 の行（`LayLine`）は、表が空かを文ごとに 1 回だけ見て、タブの無い文字の形とタブのある文字の形の、別々に作ったコードを呼ぶ（型の引数 `NoTabs` と `WithTabs` の generic。PR #2097）。タブの無い文字の形は、タブを入れる前と同じ機械語になる。行ごとや幅の比べごとに表を見ると、Intel N100 で折り返しが 6〜13 %、配置が 8 % 遅くなった
  - Pass2（`Lay`）は、表が空でなければ、行ごとにタブの字形の送りを行の頭から決め直す。行の端を整形し直した字形（`ShapeAgain`）も同じである
  - 間隔は、layout が葉の文字の大きさから決めて `ShapingResult` に渡す。文字の大きさが変わると、折り返しの鍵（§3.2 の `LineBreakCache`）が変わるので、そのまま決め直される
- **費用:** タブの無い文字が払うのは、タブの表が空かを見る比べだけである。`Wrap` は呼ぶごとに 1 回、`Lay` は行ごとに 1 回比べ、字形ごとには何も見ない。表は `Shape` が既にある検索の中で作る。割り当ては 2 つある。1 つ目は、タブを含む文字が初めて表を作る時の 1 回で、その後は同じ配列を使う。2 つ目は、整形の結果（`ShapingResult`）が、表とその数、間隔、配置中の行の状態、最後に測った幅の欄の分だけ大きくなることで、葉を作る時の 1 回、40 バイトである（タブの無い文字も払う。`TextLeafTests.FirstMeasurement_AllocatesNoMoreThanTheFormula` の式に足す）。実装の PR は、E2E の `segment` で、タブの無い文字（日本語、英語、絵文字）の整形・折り返し・配置の時間と割り当てが main と見分けられないこと、タブと改行のある文字の時間を、NativeAOT で交互に 3 回ずつ測って書く
- **確かめ方:** 第 2 層（Text）で、位置の式、位置のちょうど上、次の位置までが空白の半分のすぐ下とすぐ上（$s/2$ の前後で、先の位置へ進むかが替わる）、折り返した 2 行目、行の終わりのタブの幅、両端揃えで列がずれないこと、省略した行、内容の幅、範囲で大きさを変えた文字でも葉の大きさで数えること、整形し直した行の端のタブを確かめる。キャレットと当たり判定は、タブの空きの左右の半分を確かめる。Windows のテストで、DirectWrite のフォントのタブの送りを確かめる

### 4.13 省略記号で切る（行 T17、Issue #1105）

オーナーの決定（Grill、2026-12-22、[Issue #1105 のコメント 7948999848](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7948999848)）: 入らない文字を、省略記号「…」で切って描く。8 問すべて推奨の案を選んで決めた。設計の PR で問うた問い 9（先頭と中央の行数）も、推奨の案に決まった（[問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7949145023)）。公開の口の形（`TextTrimming` に行の数を持たせた 1 つの口と、`TextTrimmedState`）も、設計の PR #1566 のレビューの後にオーナーが推奨の案に決めた（[公開の口の決定](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949381654)）。退けた案は `docs/design-decisions.md` の「省略記号で切る（行 T17）」に書いた。下で「提案（オーナーの確認待ち）」と書いたものは、アプリから見える形か振る舞いで、まだオーナーに問うていない。「作り手の選択」と書いたものは、アプリから見えない中の作りで、読んだ上流と理由で決めた。

- **目的:** 今は、タイトルバーの題（`Fluent.TitleBar.cs`）と文書のタブのラベル（`Fluent.DocumentTabs.cs`）が、箱の切り抜きで字の途中で切れる。出どころは行 TB1 の実機の確かめ（Issue #995 の問 3）である
- **公開の口（決定、[公開の口の決定](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949381654)）:**

```csharp
// 名前空間 XylemUI
public enum TextTrimming : byte { None, End, Start, Middle }   // 既定は None

// ElementExtensions。どの要素にも呼べる。文字の葉には自分の値、ほかの要素には下の文字の葉の既定として書く（§4.12 と同じ）
// maxLines が 1 未満なら ArgumentOutOfRangeException、Start か Middle で maxLines が 2 以上なら ArgumentException（決定、問い 9）。
// UI スレッドから呼ぶ
public static Element TextTrimming(this Element e, TextTrimming value, int maxLines = 1);

// 切れたかどうか（決定、問い 6）。LayoutSizeState と同じ形で、1 つのノードに付ける
public sealed class TextTrimmedState
{
    public IReadOnlySignal<bool> IsTrimmed { get; }   // 付けたノードの部分木の文字の葉の、どれかが切れていれば true
}
public static Element TextTrimmed(this Element e, TextTrimmedState state);   // 別のノードに付いていた状態は、このノードへ移る
```

  - 名前は WinUI と Avalonia の `TextTrimming` にそろえる。値は位置だけで名付ける。切る単位は書記素に決めたので（決定、問い 2）、WinUI の `CharacterEllipsis`・`WordEllipsis` のように単位を名前に入れない。Clip は持たない。切らない文字は、今のまま箱の `Overflow(Clip)` で切れる
  - 行の数は `TextTrimming` の引数にし、別の `MaxLines` の口は作らない（決定、[公開の口の決定](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949381654)。WinUI、Avalonia、Flutter、GPUI は 2 つに分ける）。位置と行の数は 1 つの値として書き、1 つの値として受け継ぐ（下の「受け継ぎ」）。そのため、先頭か中央と 2 行以上の組み合わせ（問い 9）は、書いたその場の呼び出しで例外になる。位置と行の数を別々に受け継ぐと（外の箱に位置、内の箱に行の数）、組み合わせが葉で初めて出会い、例外を layout か解く時に投げることになる。1 つの値なら、葉で出会う組み合わせは、どれも 1 度の呼び出しが通った値なので、葉では何も確かめず、変わらない木のフレームの経路に確かめる処理は無い。内の箱で行の数だけを変えるには、位置も一緒に書く。行の上限は切る時にしか意味を持たず（決定、問い 3）、切らずに行を落とす形（Flutter の `TextOverflow.clip` と `maxLines`）は決めていない。また、`TextFieldOptions.MaxLines`（§4.9）は「超えたら縦にスクロール」で、同じ名前で意味が違う口が並ぶのを避ける
- **行の数（決定、問い 3・4）:** 上限を書かなければ 1 行である
  - **1 行（End）:** 折り返さない。強制改行（§4.1）で分かれる文字は、最初の行だけを見せる。最初の行が箱より広い時は、その行を切る。最初の行が収まっても、後ろに隠れた行があれば、行末に「…」を付ける（決定、問い 4。Avalonia の `TextLayout.cs` 628〜640 行目、GPUI の `line_wrapper.rs` 361〜497 行目と同じ。SkParagraph は付けない、`TextWrapper.cpp` 398 行目）
  - **先頭と中央で、強制改行がある時（決定、[先頭・中央と改行の決定](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949438515)）:** 強制改行を空白として数え、文字の全体を 1 行につなぎ、その行の先頭か中央を切る。そのため、先頭で切ると文字のいちばん後ろが残る。「…」は、実際に文字を隠した所に 1 つだけ出る。つないだ行が収まれば、「…」は出ない。GPUI の `truncate_line` も、改行を含む全文から切る（`line_wrapper.rs` 299〜350 行目。ただし改行の文字は残る）。Avalonia は、収まっている最後の行もその行の幅で切り直す（`TextLayout.cs` 764〜777 行目）。End は、上の「1 行」と下の「2 行以上」のとおり、上限までの行を見せ、最後の行に「…」を付ける
    - **空白の数（提案（オーナーの確認待ち））:** 強制改行の続き（間に強制改行の文字しか無い並び）は、1 つの空白にする。CR LF は 1 つの強制改行である（§4.1）。そのため、空行を挟んだ 2 つの段落も、空白 1 つでつながる。CSS の `white-space: nowrap` も、続いた改行を 1 つの空白にまとめる（CSS Text 3 §4.1.2、segment break の変換。ただし CSS は空白の並びもまとめる。XylemUI は空白をまとめないので、改行の前後の空白はそのまま残る）
    - **描き方（提案（オーナーの確認待ち））:** 元の文字は変えず、整形もし直さない。続きの最初の強制改行の文字に、その run のフォントの U+0020 の送りを与え、字形は描かない。続きの残りの強制改行の文字の送りは 0 にする。U+0020 の送りは、run の書式ごとに 1 回だけ求め、記号の整形と同じ所（`TextContext`）に持つ。前後の字形は、Pass1 の整形（改行の文字を挟んだまま整形したもの）をそのまま使う。元の文字は変えないので、文字の位置、キャレット、選択、コピー、a11y の名前は、強制改行の文字を持ったままである。キャレットの形は、空白にした改行の文字を 1 つの空白として置く
    - **内容の幅（提案（オーナーの確認待ち））:** 最小も最大も、つないだ 1 行の幅である（下の「大きさと内容の幅」の、1 行の葉と同じ考え）
    - **右から左（決定、[記録 4](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110968612)）:** つないだ行は 1 つの段落で、段落の向きは 1 つである。向きは、つなぐ前の最初の段落の向き（§4.2「段落の向き」）にする。UAX #9 では強制改行で段落が分かれるが（P1）、つないだ行では、強制改行の文字を空白（WS）として向きを決める。前後の段落で中身の向きが違っても、段落の向きは変えない。強制改行の前に開いた埋め込みと隔離（LRE・RLE・LRI など）は、段落の終わりと同じく、その強制改行で閉じる（UAX #9 の X8 を、つないだ改行にも当てる）。そのため、つないでも、それぞれの段落の中の並びは、つながない時と同じに保たれる
  - **2 行以上（End）:** §4.1 のとおり折り返し、上から上限の数の行を見せる。隠れた行があれば、最後に見せる行を切って「…」を付ける。その行が収まっていても、強制改行で終わっていても付ける（問い 4）
  - **Start と Middle（決定、[問い 9](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7949145023)）:** 1 行だけである。2 以上の行数と一緒に書くと、`TextTrimming` の呼び出しが `ArgumentException` を投げる。末尾（End）は何行でも使える。先頭を持つ上流は GPUI と Avalonia で、中央を持つのは GPUI だけである（Avalonia の中ほどの形は、パスの区切りで切る `PathSegmentEllipsis`）。どちらも、複数行の先頭と中央を正しく扱わない。GPUI は、先頭では行の幅 × 行数を 1 行の幅として切り、中央では行数を見ない（`line_wrapper.rs` 370〜381 行目）。Avalonia は、上限に達した最後の行だけを先頭で切る（`TextLayout.cs` 628〜640 行目）
- **切る位置（決定、[PR #1576 のコメント 7996899752](https://github.com/YUKIKEDA/XylemUI/pull/1576#issuecomment-7996899752)。境界が書記素であることも決定、問い 2）:** 切る行を、内容の箱の幅 $W$（§4.12 と同じ、layout が確定した葉の内容の箱の幅）に、記号の幅 $e$ と一緒に収める。残す部分の幅を $w$ とすると、$w + e \le W$ になる最も長い残し方を選ぶ。境界は書記素の境界（UAX #29）だけである（決定、問い 2）。絵文字の ZWJ の並びや結合文字を割らない
  - **End:** 行の論理の末尾から書記素を外す。Avalonia（`TextEllipsisHelper.cs`）と SkParagraph（`TextLine.cpp` 619〜659 行目）と同じである
  - **Start:** 文字の論理の先頭から書記素を外す
  - **Middle（決定、[切り方の細部の決定](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949547282)）:** 残す幅 $B = W - e$ のうち、前に $\lfloor 2B/3 \rfloor$ までを残し、後ろに残りの幅までを残す。前の部分が短く収まった分は、後ろが使う。GPUI の `TruncateMiddle` と同じ割り方である（`line_wrapper.rs` 241〜296 行目）。前を多く残すのは、題やパスの始まりで何の文字かが分かるからである
  - **測り方（作り手の選択）:** 残す部分の幅は、Pass1 の整形の結果（§4.1）の書記素ごとの送りの和で求め、整形し直さずに探す（Avalonia の `ShapedBuffer.cs` 855〜902 行目と同じ、二分探索）。決めた境界は、Pass2 と同じく、切ると危ない印（`HB_GLYPH_FLAG_UNSAFE_TO_BREAK`）の範囲だけ整形し直す。整形し直して $W$ を超えたら、書記素を 1 つずつ足して外す。実装は、グリフの送りの累積和を二分探索し、見つけた位置から書記素の境界まで戻る（戻る長さは 1 つの書記素の中の文字の数で、ふつうは数文字）。記号の書式は隣る書記素の run で決まるので、切る位置が run の境を越えたら、その run の記号の幅で探し直す（3 回まで）
  - **何も入らない時（記号も入らない時は決定、[PR #1576 のコメント 7995315433](https://github.com/YUKIKEDA/XylemUI/pull/1576#issuecomment-7995315433)。記号だけを描く形は提案（オーナーの確認待ち））:** 記号は入るが書記素が 1 つも入らない時は、「…」だけを描く（Avalonia、GPUI）。記号も入らない時（$W < e$）は、その行に何も描かない（Avalonia の `TextEllipsisHelper.cs` 18〜22 行目、SkParagraph の `TextLine.cpp` 661〜669 行目）
  - **空白（決定、[切り方の細部の決定](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949547282)）:** 残す部分の終わりの空白は、外さずに残す。「…」の前では行末ではないので、幅にも入る。SkParagraph も空白を残す（`TextWrapper.cpp` 323〜327 行目）。GPUI は、末尾で切る時だけ、残す部分の終わりの空白と ASCII の句読点を除く（`line_wrapper.rs` の `truncate_line` の End の枝、337〜340 行目）
- **右から左（決定、[実装の問いの決定](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7952058990) の問い 1）:** 書記素は論理の順で外す（Start は論理の先頭、Middle は論理の中ほど）。記号は、外した位置に論理の順で入れる。記号は、段落の向きの埋め込みの段（UAX #9）を持ち、ほかの文字と一緒に並べ替える。そのため、左から右の段落の End では右の端、右から左の段落の End では左の端に「…」が来る。Avalonia（`TextFormatter.cs` 83〜84 行目の、段落の向きの段で記号を整形する）、SkParagraph（`TextLine.cpp` 1202〜1210・1249〜1253 行目）、WinUI（`TextCollapsingCharacters.cpp` 114〜133 行目）と同じである。段落の向きは、中身から決める（§4.2「段落の向き」）
- **記号:** U+2026 の 1 字で、替える口は持たない（決定、[切り方の細部の決定](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949547282)。WinUI と Flutter の `Text` と同じ）。書式は決定（[PR #1576 のコメント 7995362339](https://github.com/YUKIKEDA/XylemUI/pull/1576#issuecomment-7995362339)）、フォールバックは提案（オーナーの確認待ち）である。書式は、記号に隣る残した書記素の run（§4.8 の範囲のスタイル）のものである。End は残した最後の書記素、Start は残した最初の書記素、Middle は前の部分の最後の書記素の run を使う。フォントにその字が無ければ、ほかの文字と同じくフォールバックする（§4.5）。SkParagraph と同じである（`TextLine.cpp` 751〜762・824〜861 行目）。Avalonia は段落の既定の書式でフォールバックせず（`TextLayout.cs` 760〜761 行目）、範囲で書式を変えた文字の末尾で記号だけが別の書式になる
- **インラインオブジェクト（§4.8。決定、[実装の問いの決定](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7952058990) の問い 2）:** 1 つの書記素（U+FFFC）として、丸ごと残すか、丸ごと外す（Avalonia の `TextEllipsisHelper.cs` 89〜99 行目と同じ）。外したオブジェクトは描かず、当たり判定もしない。子のノードは木に残り、a11y の木とフォーカスの順にも残る（CSS の `text-overflow` で隠れた子と同じ）。矩形は「…」の矩形に置く（外した部分のリンクの矩形と同じ）。文字がまた収まれば、もとの位置に戻る
- **大きさと内容の幅（決定、問い 5。§3.2）:**
  - **返す大きさ:** 幅は、見せる行（記号を含む）のうち最も広い行の幅で、$W$ を超えない。高さは見せる行の高さの和である
  - **内容の幅（提案（オーナーの確認待ち））:** 1 行（`maxLines` が 1）の葉は折り返さないので、最小も最大も、End では最初の行の幅（隠れた行があれば記号の幅を足す）、Start と Middle ではつないだ 1 行の幅（上の「先頭と中央で、強制改行がある時」）である。SkParagraph も、1 行の時は最小を最大と同じにする（`ParagraphImpl.cpp` 230〜234 行目）。2 行以上の葉の内容の幅は、見せる行を並べた幅である。最大は、使える幅に限りが無い時の行（強制改行で隠れる行があれば、最後に見せる行の後ろの記号を含む）の最も広い行の幅で、最小は、文字そのものの最小の内容の幅で折り返した時の、見せる行の最も広い行の幅である。最長の語が隠れる行にあれば、最小は文字そのものの最小より狭い。切らない時の幅のままにすると、隠れた行の記号の分だけ、行が箱からはみ出す（PR #1576 のレビューの B1）。最小の内容の幅の空きでは、文字そのものの最小の内容の幅で折り返す
  - **自動の最小の幅:** 切る葉の、フレックスとグリッドの自動の最小の幅（§3「自動の最小サイズ」）は 0 である（決定、問い 5）。アプリは `MinWidth = Px(0)` を書かない。文字を包む箱は今のままで、箱の自動の最小の幅は、中の葉の最小の内容の幅のままである。そのため、葉を包む箱も縮ませるには、その箱に `MinWidth(0)` を書く。GPUI の `truncate()` は `overflow_hidden` を含むので（`styled.rs` 139〜141 行目）、それを付けた箱そのものの自動の最小の幅が 0 になる。XylemUI では、その箱が文字の葉である
- **切れたかどうか（決定、問い 6）:** 葉は、layout の確定（commit）で使った幅の項目（§3.2「確定した幅」）が切った行を持つかを、1 ビットで持つ。ビットは葉の行のキャッシュ（`LineBreakCache`）に置き、葉そのものは大きくしない（§3.2「メモリ」）。`TextTrimmedState.IsTrimmed` は、付けたノードの部分木の文字の葉のどれかがそのビットを持つかで（部分木の葉のどれかで決めることと、状態を別のノードへ移せることは、[実装の問いの決定](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7952058990) の問い 4 で決定）、§3.4.1「layout が出す値を Signal に書く時」の batch（`ScrollState` の範囲、`LayoutSizeState` と同じ）で書く。等しい値は書かない。自動の吹き出しは出さない（決定、問い 6）。吹き出しを出す部品は、この値を読んで自分で付ける
  - **求め直す時（作り手の選択）:** 木は、ビットを持つ葉の数と、求め直しの印を 1 つ持つ。次の時に印を付ける
    1. 確定で、葉のビットが変わった時（数も増やすか減らす）
    2. ビットを持つ葉を解放した時（`UiTree` がノードを解放する所。`ScrollState` と `LayoutSizeState` を表から外す所と同じ）。数を減らす
    3. ビットを持つ葉が 1 つでもある木で、子の並びが変わった時（子を足す、外す、別の親へ動かす）と、ノードの `Hidden` が変わった時。切れた葉を含む部分木を付けた時、隠した時、見せた時、別の親へ動かした時は、どれもここに入る。ビットを持つ葉の無い木では、印を付けない
    4. 状態をノードに付けた時と、別のノードへ動かした時は、印を付けず、その場で求めて書く（layout の済んだノードなら。`LayoutSizeState` を付けた時と同じ、`UiTree.SetLayoutSizeState`）。状態を外した時（付けたノードの解放、別のノードへの付け替えで前のノードから外れる時）は、最後の値を残す（`LayoutSizeState.Detach` と同じ）
  - **求め方（作り手の選択）:** 印のある時だけ、書く batch で、付いた状態ごとに部分木を下りて求め直し、印を下ろす。下りる時は、`Hidden` で layout から外れた部分木には入らず、その中の葉を数えない。状態を付けたノード自身が layout から外れている時は書かず、最後の値を残す（§3.4.1「隠したノードの大きさ」と同じ）。印の無いフレームは何もしない。状態の無い木は、書く batch で何もしない（`UiTree.PublishLayoutValues` の始めの、表が空なら戻る確かめに入る）
  - **繰り返しにならない理由:** ビットは、確定した内容の箱の幅だけで決まる。吹き出しはポップアップの層（§7.3）に出て、窓の木の幅を変えないので、吹き出しを出しても値は変わらない。値を読んだ Effect が木の幅を変えた時は、§3.4.1 のとおり同じフレームで layout をやり直す（上限 10 回）。`LayoutSizeState` と同じく、layout が自分で決められること（入る文字の数）を決めるための値ではない
- **読み上げ（決定、問い 6）:** a11y の名前は、葉の全文のままで、変わらない（WinUI の `TextBlock_Partial.cpp` 46〜54 行目、Avalonia の `TextBlockAutomationPeer.cs` 29 行目、GPUI の `elements/text.rs` 189〜199 行目と同じ）。外した部分のリンクの矩形（§4.4.1）は、記号の矩形にする（提案（オーナーの確認待ち）。上流の部品に同じ形は見つけていない）
- **選択とコピー（コピーは決定、[切り方の細部の決定](https://github.com/YUKIKEDA/XylemUI/pull/1566#issuecomment-7949547282)。記号を外した範囲の全体として選ぶことは [PR #1576 のコメント 7995415737](https://github.com/YUKIKEDA/XylemUI/pull/1576#issuecomment-7995415737) で決定。点の位置とキャレットの細部は提案（オーナーの確認待ち））:** 選べる領域（§4.10）では、記号を、外した範囲の全体を持つ 1 つの書記素として扱う。点が記号の前半にあれば外した範囲の始まり、後半にあれば終わりの位置になる。選択が外した範囲に掛かれば、記号の上に選択の背景を描く。コピーは、選択の範囲の元の文字で、外した部分も含む（WinUI の `TextSelectionManager.cpp` 2032〜2043 行目、Avalonia の `SelectableTextBlock.cs` 569〜594 行目と同じ）。キャレットの形（`TextCaret.CaretGeometry`）も、外した範囲の中の位置を記号の端に置く
- **揃え方（§4.12）:** 切った行の幅 $w_i$ は、記号を含む幅である。切った行は $W$ に収まるので、揃え方はそのまま効く。両端揃えでは、切った行を広げず、始まりに寄せる（§4.12「両端揃え」）。切った行の中のタブも、切らない行と同じ位置にそろえる（§4.12「タブの位置」）
- **受け継ぎ（決定、問い 7）:** 切り方と行の数は、1 つの値として、§4.12 の揃え方と同じ順で受け継ぐ。葉が自分で付けた値、最も近い容器の値、それより遠い容器の値、既定（None）の順である。Flutter の `DefaultTextStyle` の `overflow` と `maxLines`（3.47.8 の `widgets/text.dart` 158・169 行目）、Avalonia の受け継ぐ添付プロパティ（`TextBlock.cs` 138〜141 行目）と同じである。TextField の葉とプレースホルダーには効かせない（決定、問い 7）。Primitives が、欄の葉に自分の値として None を書く
- **変えた時:** 切り方か行の数が変わった葉には、layout の印（`ChangeKind.Layout`）を付け、`LineBreakCache` の項目を捨てる（配列は使い回す）。整形の結果（`ShapedTextCache`）は残す。等しい値なら何もしない
- **キャッシュと費用（作り手の選択）:**
  - `LineBreakCache` の鍵は幅のままである。切り方は葉の値で、変われば項目を捨てるので、鍵に入れなくてよい。項目は、外した範囲（書記素の始まりと終わり、Middle も 1 つの範囲）を足して持つ。切ったかは、範囲が空でないことで表す（切った行は必ず文字を外す）。記号は、行のグリフの並びに、文字の run の後ろに足した記号の run のグリフとして入る。切らない葉の項目は、範囲を空として持つ
  - 記号の整形は、フォント・大きさ・機能・言語・段の組ごとに 1 回だけして、木の `TextContext` に持つ。初めての組で 1 度だけ割り当てる。SkParagraph は行を決めるたびに記号を整形し（`TextLine.cpp` 627〜629・780〜821 行目）、WinUI も記号を毎回作る（`TextBlock.cpp` 1318 行目の TODO）
  - 文字は整形し直さず、整形の結果を切り分ける（Avalonia と同じ）。幅の変わらないフレームは、キャッシュが当たり、割り当ては 0 である（割り当て 0 のテスト）
  - **測ること:** §11.3 の 10,101 個の文字の葉のリサイズ（`resize-text`）を main と並べて測り、既定（None）の葉で見分けられないことと、すべての葉を End にした時の時間を報告する。描く段の時間も同じ場面で報告する。葉の大きさの増え方は、実装の PR が §3.2「メモリ」に書く
- **描く関数（決定、[実装の問いの決定](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7952058990) の問い 3）:** `TextLayout` に `SetTrimming(TextTrimming trimming, int maxLines)` と `bool IsTrimmed { get; }` を足す。切る幅は `LayoutText` に渡した最大の幅で、`IsTrimmed` は `LayoutText` の後に読む。向きは §4.12 の `SetAlignment` だけが決める（Flutter の `TextPainter` も、`textDirection` は 1 つで、`ellipsis` と `maxLines` は別のプロパティ）
- **使う部品（決定、問い 8）:** タイトルバーの題と、文書のタブのラベルである。どちらも、今の切り抜きの箱（`Overflow(Clip)` と `MinWidth(0)`）の中の文字に、`TextTrimming(TextTrimming.End)` を書く。全文の吹き出しは、タイトルバーは出さず、文書のタブは切れている間だけ出す（[Issue #1105 のコメント 7954765059](https://github.com/YUKIKEDA/XylemUI/issues/1105#issuecomment-7954765059) で決定。§13.1「文書のタブの名前を切ること」、§13.2「題を切ること」）。WinUI のタイトルバーは出さず（`controls/dev/TitleBar/TitleBar.xaml` 241・256 行目）、タブは見出しが文字列なら、切れていなくても出す（`controls/dev/TabView/TabViewItem.cpp` 348〜380 行目）。`Primitive.Icon` は自分で None を書き、受け継いだ切り方で切られず、縮まない。ほかの部品は、それぞれの行に書く
- **PR の分け方（Issue #1105）:** 設計の PR（この節）、Core と Text の実装の PR、部品（Primitives と Fluent のタイトルバーと文書のタブ）の PR の 3 つである
- **確かめ方（第 2 層、Core と Text）:** 同梱のフォントで、End・Start・Middle の 3 つと 2 つの向きのそれぞれについて、次のことを確かめる
  - 残す書記素の数と記号の位置（1 行、2 行と 3 行の End、強制改行の後に続きがある行、収まる行、絵文字の ZWJ の並びと結合文字、インラインオブジェクト、記号しか入らない幅、記号も入らない幅）
  - 範囲の書式で記号の書式が変わること、フォールバック
  - 返す大きさと内容の幅、自動の最小の幅が 0 になること、包む箱は縮まないこと
  - `IsTrimmed` が幅で変わり、等しい値を書かないこと、部分木の葉のどれかで true になること
  - `IsTrimmed` が、上の「求め直す時」の 4 つのそれぞれで正しい値になること: 切れた葉を外す・解放する・隠す・見せる・別の親へ動かす、切れた葉を含む部分木を付ける、状態を後から付ける・別のノードへ動かす・外す（最後の値が残る）、状態を付けたノードを隠す（最後の値が残る）
  - 切れた葉の無い木で子の並びを変えても印が付かないこと、何も変わらないフレームで部分木を下りないこと（数えて確かめる）
  - 先頭と中央で強制改行をつなぐこと: 1 つの改行、CR LF、続いた改行、改行の前後の空白、収まる時に「…」が出ないこと、先頭で切ると後ろの段落の終わりが残ること、つないだ行の内容の幅、向きの違う段落をつないだ時の並び、位置・コピー・a11y の名前が改行を持つこと
  - a11y の名前が全文であること、コピーと選択と点からの位置
  - 揃え方と一緒の $x_i$、受け継ぎの順、TextField に効かないこと
  - 変えた時に整形をやり直さないこと（キャッシュが当たる）、等しい値で印が付かないこと、幅の変わらないフレームの割り当てが 0 であること
  - `TextLayout` も同じ表で確かめる

### 4.14 約物の空き（行 T22、Issue #2020）

全角の約物（括弧、句読点、中黒）は、字面の外側に半分の空きを持つ。この空きを、約物が続く所と、収まらない行の終わりで詰める。また、アプリが頼んだ要素では、和文と欧文の間に少し空きを足す。揃え方によらず、日本語の文すべてに効く。

オーナーが 2026-12-26 に、問いをすべて推奨の案で決めた（[問い 1](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087774311)、[問い 2](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087774627)、[問い 3](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087774961)、[問い 4](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087865788)、[設定する所](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087866399)、[空ける相手](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087866698)、[両端揃え](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8087867538)）。退けた案は `docs/design-decisions.md` の「約物の空き」に書いた。

比べた上流と読んだ版:

- JLREQ（W3C、日本語組版処理の要件）の §3.1.4〜3.1.9、§3.2.6、§3.8.2〜3.8.4
- CSS Text 4 の §8.4〜8.6（`text-autospace`、`text-spacing-trim`）
- Chromium `320d40ac`（`han_kerning.cc`、`han_kerning.h`、`text_spacing_trim.h`、`shaping_line_breaker.cc`、`core/layout/inline/text_auto_space.cc`）
- DirectWrite と WinUI は、アプリが `halt` を付けた時だけ半角にし、自分では詰めない。Flutter（SkParagraph の `TextLine.cpp` 549〜551 行目は両端揃えの隙間だけ）と Avalonia（`InterWordJustification.cs` 8〜11 行目）は、この機能を持たない

#### 字の種類

Chromium と同じく、CSS Text 4 の字の種類で分ける（`han_kerning.cc` 142〜167 行目）。

- **始め:** 全角の始め括弧。「『（〔［｛〈《【 など
- **終わり:** 全角の終わり括弧。」』）〕］｝〉》】 など
- **中:** 中黒「・」など、字面が中央にある全角の約物
- **書体で決まる字:** 句読点「、。，．」、「：」「；」、引用符“”‘’。字面の位置が書体で違う（中国語の書体は句読点を中央に置く）。そのため、書体ごとに 1 回だけ、これらの字の字形の箱を読んで決める。箱が送りの左半分に収まれば終わり、右半分なら始め、幅が半分以下で中央なら中、ほかは「その他」である（`han_kerning.cc` 48〜74 行目）。引用符は、全角の書体では始めか終わり、比べの幅の書体では「狭い始め」か「狭い終わり」になる。狭い字は、詰める相手にはなるが、自分は詰めない
- **その他:** 上のどれでもない字

字の種類は、文字の表（`UnicodeData`）の 4 ビット（その他を含む 11 種類）で引く。書体で決まる字の結果は、書体（`Font`）ごとに 1 回だけ求め、書体が持つ。

#### 詰める組（決定、問い 1）

続く 2 字が次の組の時、その約物の半分の空きを詰める（`han_kerning.h` 164〜174 行目の `ShouldKern` と `ShouldKernLast`、CSS Text 4 §8.6.2）。

- 始めの前の字が、始め、中、終わり、狭い始めの時は、始めの左の空きを詰める。「」（」の「（」、「、「」の「「」がこれに当たる
- 終わりの後の字が、終わり、中、狭い終わりの時は、終わりの右の空きを詰める。「。」」の「。」がこれに当たる

詰めるのは、書体の OpenType の `halt` で行う。`halt` は字形を変えず、送りと位置だけを変える。詰める字を、整形に渡す機能の範囲（1 字の長さ）として HarfBuzz に渡す。run は分けない。

#### 行の頭（決定、問い 2）

行の頭の始め括弧は詰めない。最初の行も、折り返した行も、強制改行の後の行も、全角のまま置く。Chromium の初めの設定と同じである（`text_spacing_trim.h`）。CSS Text 4 の `normal`（`space-first`）は折り返した行の頭を詰めるが、Chromium はそうしない。

#### 行の終わり（決定、問い 3）

次の字までが行に収まらない時、行の最後の字が終わりの約物で、それを半分にすれば収まるなら、半分にして同じ行に置く（CSS Text 4 の `allow-end`、Chromium の `shaping_line_breaker.cc` 346〜356 行目）。

- 半分にするのは、その字の後が折り返せる所の時だけである
- 強制改行（LF、CR LF など）の直前の終わりの約物も、同じく半分にできる。強制改行で終わる行も 1 つの行で、CSS Text 4 の `allow-end` は行ごとに効くためである。Chromium の `shaping_line_breaker.cc` は約物の直後が折り返せる所かを見るが、強制改行の前でどう動くかは、確かめていない
- 収まる行の終わりは、全角のまま置く。行の終わりをそろえる働きはしない
- 行の中の空き（約物の間、和文と欧文の間）は縮めない。JLREQ §3.8.3 の縮める順は取らない

#### halt を持たない書体

`halt` を持たない書体では、何もしない。約物は書体の送りのまま置く。Chromium と同じである（`han_kerning.cc` 401〜410 行目）。

- Windows 11 で調べた書体のうち、`halt` を持つのは游ゴシックと游明朝だけである。Yu Gothic UI、メイリオ、Meiryo UI、MS ゴシック系、BIZ UD 系は持たない。`chws` を持つ書体は無かった（GSUB と GPOS の機能の表を、XylemUI のコードで読んだ）
- XylemUI の初めの書体（Yu Gothic UI）は、約物が初めから狭い（「、」「。」が 664/1000 em、「「」「」」が 500/1000 em）。そのため、初めの書体の文字の見た目は変わらない
- Chromium は、Windows の Yu Gothic UI を、字形の不具合のため除く（`han_kerning.cc` 410〜416 行目、crbug 331123676）。XylemUI も同じ名前の書体を除く。今の版は `halt` を持たないので、この除外は今は働かない
- 字形の送りを自分で半分にし、字をずらす形は取らない。字面が送りの半分に収まらない書体では、隣の字と重なる。Chromium がこの形を使うのは、書体の代わりで字の種類が変わった時の後始末だけである（`han_kerning.cc` 362 行目からの `ApplyKerning`）
- 書体で決まる字の字形が 1 字 1 字形でない書体は、詰めない（Chromium と同じ、`han_kerning.cc` 465 行目）
- アプリが範囲に、送りを変える機能（`halt`、`hwid`、`palt`、`pwid`、`qwid`、`twid`、`valt`、`vhal`、`vpal`）を付けた所では、詰めない。アプリの指定を優先する（`han_kerning.cc` 24〜36 行目）

#### 和文と欧文の間（決定、問い 4 と空ける相手）

初めは空けない。アプリが頼んだ要素だけ、和文の字と欧文の字の間に、1/8 em を足す（CSS Text 4 §8.4〜8.5、Chromium `simple_font_data.cc` 476 行目の `/ 8`）。

- **和文の字:** 漢字、仮名、全角の英数字。東アジアの幅が W か F の字で、約物ではない字
- **欧文の字:** 文字（Unicode の L と M）と半角の数字（Nd）。東アジアの幅が W でも F でもない字
- 全角の英数字（「１０」「ＡＢ」）は和文の側なので、隣の仮名との間は空けない
- 約物、空白、記号の隣には足さない。「XylemUI は .NET」の「は」と「.」の間は空けない
- 空きの大きさは、空きの前の字の大きさの 1/8 である
- 行の頭と終わりには足さない。折り返した所に来た空きは、行の終わりの空白と同じく、行の幅に入れない（Chromium の `shaping_line_breaker.cc` 337〜344 行目）
- Chromium は字を広い・狭い・その他に分け、広いと狭いの境に空きを入れる（`text_auto_space.cc` 279〜281 行目）。XylemUI もこの分け方を使う

#### 空きは字ではない（導いた）

詰めた空きと足した空きは、どちらも字ではない。コピーした文字、読み上げの文字、IME の位置、キャレットの止まる所は変わらない。

- 足した空きは、前の字の最後の字形の送りに入る。選択の背景は、その字と一緒に空きを覆う。キャレットは空きを 1 歩で越える
- オーナーに聞かず、次の 2 つから導いた。CSS Text 4 §8.4 は、この空きが字として文書に入らないとする。XylemUI の設計では、文字はアプリの物で、組版は見た目だけを変える（§4.9）

#### 両端揃え（決定、両端揃え）

詰めと空きは、折り返しの前に決まり、行の幅 $w_i$ に入る。両端揃え（§4.12「両端揃え」）は、その後の余りを、今の決まりのとおり広げる所に等しく配る。和文と欧文の間を先に広げる JLREQ §3.8.4 の順は取らない。行の終わりで半分にした約物の後は、行の最後なので広げない。

#### 公開の口（決定（[名前](https://github.com/YUKIKEDA/XylemUI/issues/2020#issuecomment-8088015813)））

要素ごとに付け、中の要素へ受け継ぐ（設定する所の決定）。詰めと空きを、1 つの値 `TextSpacing` で持つ（名前の決定）。

```csharp
[Flags]
public enum TextSpacing : byte
{
    None = 0,
    TrimPunctuation = 1, // 続く約物と、収まらない行の終わりを詰める
    AutoSpace = 2,       // 和文と欧文の間に 1/8 em を足す
    Default = TrimPunctuation,
}

// どの要素にも呼べる。受け継ぎは、葉の値、最も近い容器の値、遠い容器の値、Default の順
element.TextSpacing(TextSpacing.TrimPunctuation | TextSpacing.AutoSpace);
```

- 値は組で置き換わる。`.TextSpacing(TextSpacing.AutoSpace)` だけを書くと、和欧の空きが入り、約物の詰めは切れる。詰めを残して空きを足すには、`TextSpacing.TrimPunctuation | TextSpacing.AutoSpace` と書く。`TextSpacing.None` は両方を切る
- 受け継ぎと変えた時の印は、揃え方（§4.12）と同じ形である。値が変わった葉は、整形からやり直す（`ShapedTextCache` を捨てる。書体が変わった時と同じ `ChangeKind.Font` で、文字が変わった印 `DirtyFlags.Text` が付く）。同じ値では印を付けない。値と、葉が自分で付けたかの印は、`TextLeaf` の 1 バイトに持つ
- 理由: 決めた働きは、どちらも入りと切りだけである。1 バイトで持て、受け継ぎの道が 1 本で済む。CSS のほかの値は、要る時に列挙の値として後から足せる。退けた名前は `docs/design-decisions.md` の「約物の空き」にある

#### 行の端の整形し直しとの関係（Issue #2019）

- 詰める組の 2 字目の前は、整形が隣の字で変わる所である。そこを、HarfBuzz の unsafe-to-break と同じく「切ると危ない」所として印を付ける（Chromium も `unsafe_to_break_before_` に入れる）
- そのため、詰める組の間で折り返すと、Pass2 が行の端を隣の字なしで整形し直す。行の頭の始め括弧は全角に戻り、問い 2 の決まりと合う
- 内容の幅は、Issue #2019 の直しのとおり、Pass1 の幅と Pass2 の幅の広いほうで測る。詰めた幅で測った並びが、並べた時に広がって緊急ブレークで割れることは無い
- 行の終わりで半分にする約物は、半分にして減る幅を、要る時に求める（後が折り返せる所の、終わりの約物だけ）。Pass1 はこの値で収まるかを比べ、Pass2 は行の終わりのその字を半分にして並べる（Chromium は `han_kerning_end` で整形し直す）
  - 最も狭い内容の幅も、この値を引くだけで求め、整形し直さない。`halt` はその字 1 つの送りを変える調整なので、行の中でその字を `halt` 付きで整形し直しても、減る幅は同じである（隣の字との詰め（`kern`）があっても同じ）。HarfBuzz を呼ぶのは、書体ごとに字を 1 回ずつだけである
  - Pass2 は、Pass1 が半分にして収めた行を、初めから半分にして並べる。全角で 1 回並べてから並べ直すことはしない
  - Pass2 も、その字を整形し直さない。1 回目の整形の字形から、その字だけを `halt` 付きで整形した時の送りと位置の差を引く。上と同じ理由で、行の中で整形し直した字形と同じになる（テスト `LineEnd_HalvedInPlace_HasTheGlyphsShapedAgainWithHalt` が、乱数の 400 個の文で確かめる）。行の終わりの後で字形が変わる（unsafe）時など、行の端をどのみち整形し直す時だけは、その中で `halt` を付ける。その字の前で折ると字形が変わる（詰めた組の後や、前の字と詰める）字も、行がその前の字を含むので、同じく整形し直さない（作り手の選択。半分にする行ごとの整形をなくすため）
  - 減る幅は、書体ごとに、その字だけを `halt` 無しと有りで 1 回ずつ整形して求め、書体（`Font`）が字ごとに持つ。整形のたびに HarfBuzz を呼ばない（作り手の選択）
  - 整形の結果は、減る幅を持たない。Pass1 は、収まらない候補でだけ、その前の字が終わりの約物かを見て、書体が持つ減る幅を引く（計測した理由、#2176）。初めは整形の時に約物ごとの配列を作って持ったが、葉 1 つに 100 バイトほどの配列が 2 つでき、1 万の葉を初めて並べる時の GC が 3 回から 5 回に増えて、20 ms ほど遅くなった
- 最小の内容の幅は、終わりの約物を半分にした並びの幅である。その幅で並べると、最も広い並びは全角では収まらず、半分にして収まる（作り手の選択）。最大の内容の幅では、どの行も収まるので半分にしない

#### 費用

- **払う文字:** 詰める組になりうる 2 字が隣り合わない文字は、何も払わない。2 字がどちらも「その他」でなく、どちらも中や狭い字ではない時に、組になりうるとする（句読点・コロン・引用符の種類は書体で決まるので、ここでは種類を問わず数える）。読点と句点が言葉の間にあるだけの、多くの日本語の文は払わない。それは、改行の候補を探す時に、字ごとに引いている文字の表のビットと、1 つ前の字のビットで分かる（候補探しは、どの文字でも 1 回字を歩く。新しい歩きは足さない）。結果を整形の結果に 1 ビットで持ち、無ければ、詰める処理に入らない。Chromium も、8 ビットの文字と、始めと終わりの候補が無い文字は飛ばす（`han_kerning.h` 152〜156 行目の `MayApply`）
- 約物を含んでも、書体が `halt` を持たなければ、書体ごとに 1 回だけの調べで止まる
- 約物を含み、`halt` を持つ書体では、詰める字を機能の範囲として、同じ HarfBuzz の呼び出しに渡す。整形の呼び出しの数は増えない
- 行の終わりの約物のために、整形の結果は配列を持たない。減る幅は書体が字ごとに持ち、要る時に引く（上の「行の端の整形し直しとの関係」）。変わらないフレームの割り当ては 0 である
- 行の終わりで半分にできる約物を探すのは、半分にすると行が変わりうる所だけである。Pass1 は収まらない候補で、Pass2 は幅を超える行で、最も狭い内容の幅は、それまでの最も広い部分より広い部分でだけ探す。その時も、候補の前の字が終わりになりうる字（全角の終わり括弧、句読点、コロン、セミコロン、終わりの引用符）の時だけ、その位置が改行の候補かを二分探索で確かめ、書体の種類を引く。そういう字を 1 つも持たない文は、何も引かない。改行の候補を探す時に、読む性質から 1 ビットを立てて、整形の結果が持つ（約物の組のビットと同じ）。Wrap と Lay は、このビットを先に見る。詰める組が無い普通の文も、行の終わりの読点と句点は半分にできるので、組のビットでは止めない
  - 計測した理由（#2176、Intel N100、1 万の葉）: ビットが無いと、約物の無い文も最も狭い内容の幅で候補ごとに字を調べ、並べ直しが 7 % 遅くなった。ビットを足した後も、最も狭い内容の幅で候補ごとに探すと、約物を含む文の並べ直しが、今の形より 1.5〜3.6 % 遅かった。Lay がビットより先に行の幅を測ると、約物の無い文でも行ごとに幅を測り直した（その関数 `TrimSpaces` が、標本の 2.6 % から 3.9 % に増えた）
  - 半分にする字のある行は、字形を並べる輪の外の、別の関数で並べる。半分にする字の無い行は、前と同じ輪を回る（作り手の選択）
  - 残る費用（#2176、Intel N100、1 万の葉、1 つ 11 字）: 約物を含む文の整形し直しは、行が同じ時に 3.0〜5.7 ms 遅い（1,000 字あたり 27〜52 µs）。行の終わりの約物を探し、字の種類を引く分である（標本では `EndMarkAt` と、その中の `ClassAt`）。`halt` の無い書体でも、約物を含む文は書体の調べまで進むので、1.8 ms（1,000 字あたり 16 µs）払う。整形し終えた文の幅を変えるだけの並べは、どの文でも変わらない
- 葉 1 つのメモリは 32 バイト増える。整形の結果が、詰める字の配列と unsafe にした位置の配列の参照、その数、約物を含むかの 1 ビット（32 バイト）を持つためである（配列は、詰める字がある時だけ作る）。`TextLeaf` の 1 バイトは、今の詰め物に収まる。行の終わりの約物のビットも整形の結果の詰め物に収まり、葉は大きくならない（最初の配置の割り当てが、前と 1 バイトも違わない、#2176）
- 和欧の空きは、`AutoSpace` を付けた葉だけが、整形の時に字を 1 回歩く。付けない葉は払わない
- どれも整形の時の 1 回で、結果は `ShapedTextCache` が持つ。幅だけが変わるフレームは払わない。グリフのアトラスの鍵（`GlyphKey`）は変わらない（`halt` は字形を変えない）。`LineBreakCache` の鍵（幅）も変わらない
- 実装の PR では、文字の整形と折り返し（`resize-text`）の時間を、`halt` を持つ書体と持たない書体、約物を含む文字と含まない文字で、NativeAOT で前と後を測る。含まない文字では main と見分けられないこと、割り当てが増えないことを書く

#### 確かめ方

- **第 2 層（Text）:** テストのフォントに、`halt` と全角の約物の字形を足す（`tests/XylemUI.Text.Tests/Fonts/README.md` の作り方で）。詰める組の一覧（始め・中・終わり・狭い字のそれぞれの組と、詰めない組）、行の頭、行の終わりの半分（収まる時と収まらない時、後が折り返せない時）、内容の幅、`halt` の無い書体で変わらないこと、アプリが `halt` を付けた範囲で変わらないこと、和欧の空き（相手の字の一覧、全角の英数字、約物の隣、行の端）を確かめる
- **JLREQ の例の行:** JLREQ の例の行で、空きと折り返す位置を確かめる（行 T22 の終わりの条件）
- **画像（Windows、WARP）:** 游ゴシック（`halt` あり）とメイリオ（なし）で、詰めた行と空けた行を描く
- **キャレットと選択:** コピーした文字と読み上げの文字が変わらないこと、キャレットが空きを 1 歩で越えること

### 4.15 辞書で単語を切る言葉（行 T26、Issue #2488）

タイ語、ラオス語、クメール語、ビルマ語は、単語の間に空白を置かない。UAX #14 はこれらの字を SA（Complex_Context）とし、切れ目は規則の外で、辞書などで決めるとしている。今の XylemUI は、LB1 の既定どおり SA を AL（Mn と Mc は CM）にする（`src/XylemUI.Text/LineBreak/LineBreaker.cs` 199〜204 行目）。そのため、空白の無い並びは 1 つの語になり、行より広ければ書記素の境界で切られる（§4.1「折り返し」）。単語の規則（UAX #29、§4.9「単語の境界」）でも、これらの字は ALetter でないので、Ctrl+←・Ctrl+→ は 1 クラスタずつ動く。

オーナーの決定（[Issue #2488 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2488#issuecomment-8303238223)、2027-01-02）: 3 問とも推奨の案を選んだ。

- **切れ目の元（決定）:** 単語の辞書を XylemUI に組み込む。Windows に入っている ICU（`icu.dll`）の辞書も、小さい学習モデル（LSTM）も使わない
- **入れる範囲（決定）:** 辞書は、どのアプリにも入れる。アプリが選んだ時だけ入れる形は採らない
- **単語の移動（決定）:** Ctrl+←・Ctrl+→、単語ごとの削除（Ctrl+Backspace・Ctrl+Delete）、ダブルクリックの選択、読み上げの単語（§4.4.1 の `word_starts`）も、折り返しと同じ切れ目を使う
- 退けた形は `docs/design-decisions.md` の「辞書で単語を切る言葉（行 T26）」にある

#### ほかの実装（担当の調べ）

- Flutter（3.47.8）は ICU の `icudtl.dat` を exe の横に置き（`engine/src/flutter/shell/platform/windows/client_wrapper/include/flutter/dart_project.h` 65・80・88 行目）、SkParagraph は ICU の行の区切り（`UBRK_LINE`）で切る（skia `2e38f2d1e6` の `modules/skunicode/src/SkUnicode_icu.cpp` 97・276 行目）
- Chromium（`a6c468734f`）の Blink は、ICU の行と単語の区切りを使う（`third_party/blink/renderer/platform/text/text_break_iterator_icu.cc` 73・81・650 行目）。取り込む ICU のデータは、区切りの辞書を全部残す（chromium/deps/icu `a5e48924` の `filters/common.json` 182 行目）
- Avalonia 12.2.2 は、SA を AL か CM にするだけで、辞書を持たない（`src/Avalonia.Base/Media/TextFormatting/Unicode/LineBreakEnumerator.cs` 1612〜1615 行目）。今の XylemUI と同じである
- GPUI（zed v1.25.3）は、単語の字の一覧（`crates/gpui/src/text_system/line_wrapper.rs` 501〜540 行目）にこれらの字を持たないので、どの字の間でも折り返しうる
- Windows の部品（この機械、Windows のビルド 26300 で、短い文を 1 つずつ渡して確かめた）:
  - `icu.dll`（ICU 72.1）の行と単語の区切りは、4 つの言葉とも単語で切った。データ（`C:\Windows\Globalization\ICU\icudtl.dat`、31,158,064 バイト）が辞書を持つ。ただし、ICU の版は Windows の更新で変わる。Windows 11 の 22000（§1 の最も古い版）が同じ辞書を持つかは確かめていない
  - DirectWrite（`IDWriteTextLayout` の行）と Uniscribe（`ScriptBreak`）は、タイ語だけを切った。切り方は ICU と違い、「วันนี้」（今日）を 1 語にした。ラオス語とクメール語は切らなかった。Uniscribe はビルマ語を音節で切り、1 つのクラスタの中でも切った（「မ|င်္ဂ」）。WinUI の TextBlock は DirectWrite で組むので、同じになると見る（WinUI そのものでは確かめていない）
- ICU4X（`unicode-org/icu4x` の icu@2.4.0）は、既定では LSTM を使う（`components/segmenter/src/line.rs` 322〜334 行目）。辞書は LSTM より速いが大きい（同 364〜367・411〜414 行目）

#### 切れ目を探す処理（作り手の選択）

- **自前の C#（導いた）:** 切れ目を探す処理は、`XylemUI.Text` に C# で書く。辞書を組み込む決定（上）と、右から左の並べ替えを自前の C# にした決定（[Issue #2131 の記録](https://github.com/YUKIKEDA/XylemUI/issues/2131#issuecomment-8110467766)）から導いた。ICU4X を静的にリンクする形も NativeAOT の 1 つの exe に収まる（AccessKit と同じ形）が、改行の候補の列挙（UAX #14）を 2 つの実装に分けることになる
- **ICU4C の手順を写す（作り手の選択）:** 手順は ICU4C（`unicode-org/icu` の release-79.1）の `icu4c/source/common/dictbe.cpp` の、タイ語・ラオス語・ビルマ語・クメール語の 4 つのエンジンを写す。Flutter、Chromium、Windows の `icu.dll` は、どれもこの手順で切るので、利用者がブラウザーや OS で見る切れ目と同じになる。ICU4X の辞書の手順は、辞書で最も長い語を取るだけで、先の語を見ない（`components/segmenter/src/complex/dictionary.rs` 29〜118 行目）ので、同じ文で別の切れ目になりうる。ライセンスは Unicode License V3 で、写した手順のファイルにその表示を残す
  - 範囲: SA で、かつその言葉の文字体系（Script）の字が続く所を 1 つの範囲にする（`dictbe.cpp` 59〜74 行目の `findBreaks`、206・449・647・839 行目の字の集合）。範囲の切れ目は、範囲の中の字だけで決まる
  - 語の選び方: タイ語は、先の 3 語まで辞書の候補を持ち、次の語も辞書にある選び方を採る（同 179 行目の `THAI_LOOKAHEAD`、233〜302 行目）。ラオス語・ビルマ語・クメール語のエンジンも、同じく先の 3 語まで見る（同 428・625・818 行目）
  - 辞書に無い語: 次に辞書の語が始まりうる所まで進み、その並びを 1 つの語にする。前の語が短い時（タイ語は 3 字未満）は、前の語につなぐ（同 182〜186・304〜358 行目）。結合する字（Mn と Mc）の前では切らない（同 360〜365 行目）。タイ語の省略の記号 ฯ（U+0E2F）と繰り返しの記号 ๆ（U+0E46）は、前の語に付ける（同 189〜192・367 行目から）
  - 行の区切りでは、辞書の切れ目を、その範囲の中の改行の候補にする。範囲の端では、今の UAX #14 の規則のまま決める。単語の区切りでも、範囲の中は辞書の切れ目、範囲の外と端は UAX #29 の規則である
- **辞書の無い SA の字:** タイ・タム文字、新タイ・ルー文字などの SA の字は、辞書が無いので、今のまま AL として扱う。ICU4C も、エンジンの無い SA の字の中では切らない

#### 辞書の表（作り手の選択）

- **元:** ICU4C release-79.1 の単語の一覧 4 つ（`icu4c/source/data/brkitr/dictionaries/` の `thaidict.txt` 493,054 バイト、`laodict.txt` 673,894 バイト、`khmerdict.txt` 2,031,114 バイト、`burmesedict.txt` 1,164,408 バイト）。オーナーが取得を認めた（[Issue #2488 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2488#issuecomment-8303260311)）。UCD と同じく、`vendor/versions.lock` にデータの行として版と SHA-256 を書き、`tools/UnicodeTableGen` が表を作る。出力はリポジトリに入れる（§4.1「表の作り方」と同じ）
- **形:** 言葉ごとに、共通の語尾を 1 つにまとめた語の有限オートマトン（最小の DAFSA）を、バイトの列に並べる。字は、言葉ごとの字の番号（タイ語 67、ラオス語 54、クメール語 82、ビルマ語 68 字。クメール語とビルマ語の一覧には ZWNJ・ZWJ も入る）で引く。辺は、字の番号（7 ビット）と最後の辺かの印で 1 バイト、その後に、行き先への相対の位置と、行き先が語の終わりかの印と、すぐ後ろに並ぶ状態かの印を、可変長の整数で持つ。すぐ後ろの状態へ行く辺は、位置を持たず 1 バイトで済む。表は `ReadOnlySpan<byte>` で持ち、実行の時に作り直さない
- **大きさ（試しの値）:** 一覧から試しに作った表は、タイ語 127,301 バイト、ラオス語 157,782 バイト、クメール語 436,097 バイト、ビルマ語 228,658 バイト、合わせて 949,838 バイトだった。語の数はそれぞれ 26,383・30,550・81,028・41,120、状態の数は 17,325・24,794・67,897・44,828 である。行き先を 3 バイトの決まった長さで持つと 1,011,842 バイト、ICU4X の表は 1,035,843 バイト（icu@2.4.0 の `provider/data/segmenter/data/segmenter_dictionary_extended_v2.rs.data` の 4 つのバイト列の和）。試しは Python のスクリプトで作った。実装の表の大きさは、生成器が出した値で書き直す
- **メモリ:** 表は exe の読むだけのデータに入り、ページは初めて引いた時に読まれる。プロセスが終わるまで持ち、手放すものは無い。どのアプリの exe も、表の分だけ大きくなる（上の決定。約 0.95 MB）
- **ライセンス:** タイ語とクメール語の一覧は Unicode License V3 である。ラオス語の一覧は BSD 2 条項（ICU の `LICENSE` の 296〜334 行目）、ビルマ語の一覧は BSD 3 条項（同 338〜376 行目）で、どちらもバイナリの配布物に著作権の表示と条件を載せる。この 3 つの表示を、ICU の `LICENSE`（release-79.1）から変えずに写して `src/XylemUI.Text/LICENSE-ICU.txt` に置き、パッケージに入れる（§9 の表）。ICU の `LICENSE` の節は、見出しに一覧の名前（`laodict.txt` など）を持つので、どの表示がどの一覧の物かがわかる。辞書はどのアプリの exe にも入るので、アプリの配布物にも、ラオス語とビルマ語の一覧の BSD の表示が要る。配布物の第三者ライセンスの一覧（行 P10）に入れる

#### いつ辞書を引くか（導いた）

- **整形した時だけ:** 改行の候補は、文字を整形する時に 1 回求め、`ShapingResult` に持つ（`src/XylemUI.Text/LineBreak/ShapingResult.cs` 191〜195 行目）。幅だけが変わった時は、持った候補から折り返すだけで、辞書を引かない（§4.1「キャッシュ設計への影響」）。窓の大きさを変えても、辞書は引かない
- **SA の字が無い文字:** 候補を求める歩みが SA の字に出会わなければ、辞書を引かない。ほかの言葉の文字の費用は、今と同じになる
- **1 字打った時（作り手の選択）:** 切れ目は範囲の中の字だけで決まる（上の「範囲」）。そこで `ShapingResult` は、前の文字の範囲ごとの切れ目を持ち、新しい文字と前の文字の頭と終わりから同じ部分を比べ、変わらなかった範囲の切れ目を写す。辞書を引くのは、変わった範囲だけである。タイ語の文は句の間に空白を置くことが多く、範囲は空白で終わるので、1 つの範囲は句の長さになる。空白の無い 1 万字の範囲では、1 字ごとにその範囲の全部を引き直す。その時間は、実装の PR で N100 で測る（下の「確かめ方」）
- **割り当て:** 先の語の候補と範囲の切れ目は、`LineBreaker` が持って使い回す配列に書く。何も変わらないフレームと、同じ長さの範囲を引き直すフレームは、割り当て 0 B にする

#### 単語の移動と選択（決定、上の「単語の移動」）

- Ctrl+←・Ctrl+→・Ctrl+Backspace・Ctrl+Delete、ダブルクリックとドラッグの単語の単位（§4.9「ポインタ」、§4.10）、読み上げの `word_starts`（§4.4.1 の問い 4。欄の Ctrl+←・Ctrl+→ と同じ規則で求める）は、辞書の範囲の中では、折り返しと同じ辞書の切れ目を使う
- **今の動きからの変化:** 今は、これらの言葉の文で、Ctrl+→ が 1 クラスタずつ進み、ダブルクリックが 1 クラスタを選ぶ。T26 の後は、1 語ずつ進み、1 語を選ぶ。ほかの言葉の文の動きは変わらない
- **位置の近くだけを読む形との関係:** 単語の境目は、今はその位置のまわりの字だけで決まる（§4.9「単語ごとに動く・消す時」、Issue #2061）。辞書の範囲の中の境目は、範囲の全部で決まる。そこで、キャレットが辞書の範囲の中にある時は、範囲の端まで戻り、範囲を 1 回切り、持った切れ目から境目を選ぶ（作り手の選択）。`TextEditor` は、国旗の続き（§4.9「クラスタを 1 つずつ戻る時」）と同じく、最後に切った範囲の切れ目を持ち、文字を編集するまで使い回す。Ctrl+→ を押し続けても、範囲を 1 回しか切らない
- **省略記号:** 「…」で切る単位は書記素なので（§4.13、問い 2）、切る位置は変わらない。何行かで切る時の最後の行は、折り返しの結果なので、辞書の切れ目で決まる

#### 言葉が混ざる時（導いた）

- 範囲は文字体系ごとなので、タイ語の後にラオス語が続けば、別の範囲になる。範囲の終わりには、辞書は切れ目を置かない（`dictbe.cpp` 413〜416 行目。範囲の終わりの切れ目を捨てる）。範囲の端は今の UAX #14 の規則で決まり、SA の字どうしの間なので切らない
- 数字、ラテン文字、空白、約物は SA ではないので、範囲を終える。その前後は今の UAX #14 と UAX #29 の規則で決まる
- 段落の向きと右から左の並べ替え（§4.2）は、改行の候補を求めた後に行ごとに行うので、辞書と関わらない

#### 確かめ方

- **第 1 層（Text、どの OS でも同じ）:** 切れ目を探す処理は、文字の配列だけを読み、フォントも整形も使わない。そのため、同じテストが Windows、Linux、macOS で同じ結果になる。テストは文字を画面に置かずに、切れ目の位置を比べる
  - タイ語: ICU4C の `icu4c/source/test/testdata/rbbitst.txt`（release-79.1、158,161 バイト）のタイ語の行（1309 行目からの「Thai Tests」と、1336・1362 行目からの例）。取得はオーナーが認めた（[Issue #2488 のコメント](https://github.com/YUKIKEDA/XylemUI/issues/2488#issuecomment-8303403889)）。ファイルは置かず、使う行だけをテストに写し、出どころを書く
  - 4 つの言葉: 一覧の語をつないだ文で、切れ目が語の境になること、辞書に無い語と結合する字と ฯ・ๆ の扱い、範囲の端、言葉が混ざる所
  - 割り当て: 何も変わらない時と、同じ長さの範囲を引き直す時に 0 B
- **第 2 層（Text、Windows）:** 4 つの言葉の書体で、折り返した行を描く。書体は、notofonts/notofonts.github.io（`0a1451a5c3`）の NotoSansThai・NotoSansLao・NotoSansKhmer・NotoSansMyanmar の Regular（OFL）で、取得はオーナーが認めた（同じコメント）。テストには、使う字だけを切り出した物を、それぞれの OFL の文と一緒に置く（`tests/XylemUI.Text.Tests/Fonts/README.md` の作り方）
- **ICU との比べ（計測の記録、ゲートではない）:** 同じ文を Windows の `icu.dll` に渡し、切れ目の違いを数えて記録する。`icu.dll` の辞書は版が違いうるので、違いは理由を書いて残す
- **N100 で測る（実装の PR、Issue #2488 の終わりの条件）:** 初めて並べる時間（1,000 字あたり）、長い段落で 1 字打った後の 1 フレーム、割り当て、SA の字の無い文の時間が今と変わらないこと、exe の大きさの増え

---

### 4.16 縦書きの文字（行 P03c、Issue #2487）

縦書きの文字の葉と入力欄で、字を上から下へ組む。配置（並び、大きさ、スクロール）は §3.6 が扱う。オーナーの答えは [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303187176)、[2 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303293198)、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303404447) にある。比べる相手は CSS Writing Modes Level 4、CSS Text Decoration Level 3、UAX #50、JLREQ（W3C の日本語組版処理の要件）、HarfBuzz である。

```csharp
// 縦書きの中の字の向き。名前は CSS の text-orientation から（2 巡目）。既定は Mixed
public enum TextOrientation : byte { Mixed, Upright, Sideways }
public static Element TextOrientation(this Element e, TextOrientation value);   // FontSize と同じく受け継ぐ
// SpanStyle に足す欄: 範囲の中の字の向き（1 語だけ立てる、寝かせる）
//   TextOrientation? Orientation = null

// 縦中横。名前は CSS の text-combine-upright から（2 巡目）
public static Element CombineDigits(this Element e, int digits);               // digits n。2〜4、0 は切る（既定）
public static TextSpanScope CombineUpright(this ref NodeTextWriter writer);     // all。範囲の形（§4.8 の書き手）
```

**字の向き（決定、1 巡目: 選べるようにする）**

- 導いた: 字ごとの向きは UAX #50 の Vertical_Orientation で決まる。値は 4 つで、U は立てる、R は右へ 90 度寝かせる、Tu と Tr は縦用の字形を使い、無ければ Tu は立て、Tr は寝かせる（UAX #50 §3.1 の表 1）
- `Mixed` は、U・Tu・Tr を立て、R を寝かせる（CSS Writing Modes 4 §5.1.2）。日本語は立ち、英単語は寝る
- `Upright` は、すべての字を立てる。その範囲の BiDi の向きは左から右として扱う（CSS §5.1）
- `Sideways` は、すべての字を右へ 90 度寝かせる（CSS §5.1）
- 導いた: UAX #50 の表は、UAX #9 と UAX #14 の表と同じく、`vendor/versions.lock` の UCD の `VerticalOrientation.txt` から生成器で作る（上の「表の作り方」）

**整形（導いた）**

- 立てる字の run は、HarfBuzz のバッファの向きを `HB_DIRECTION_TTB` にして整形する。HarfBuzz は TTB のバッファに `vert` と `vkrn` を自分で掛け、`kern`・`liga`・`calt` などの横だけの機能を掛けない（harfbuzz の `src/hb-ot-shape.cc`）
- `vrt2` は使わない。OpenType の機能の登録簿は `vrt2` を `vert` と一緒に使うことを禁じ、CSS も `vrt2` を使わない（CSS Writing Modes 4 §5.1.2）。§8.3 の `vrt2` の記述は、この節で直した
- 送りと原点は、書体の `vmtx` と `VORG` から HarfBuzz が読む（`hb_font_get_glyph_v_advances`、`hb_font_get_glyph_v_origins`）。`vmtx` の無い書体では、HarfBuzz の代わりの値（送りは 1 em）を使う。CSS も、縦の寸法の無い書体では作ることを求める（CSS §5.1.1）
- 寝かせる run は、横書きと同じく横の寸法と機能で整形し、右へ 90 度回して置く。機能は横書きと同じで、書体に `vrtr` があれば掛ける（CSS §5.1.1）。回した run のベースラインは、行の中央のベースラインに合わせる（CSS Writing Modes 4 §4.2 の縦書きの既定のベースライン `central`）
- `vert` の無い書体の約物（決定、2 巡目: 右上へ移す）: HarfBuzz は、書体が `vert` を持たない時、Unicode の縦の形（U+FE10〜U+FE19 など）の字形が書体にあれば、それに替える（`hb_ot_rotate_chars`）。それも無い時、「、」と「。」（Tu）は横書きの字形のまま立ち、マスの左下に来る。この 2 つは、字形をマスの右上へ、横と縦に半角ずつ移して置く（JLREQ の縦書きの句読点の位置）。「」（）ー〜などの Tr の字は、縦の形が無ければ寝かせるので、移さない。作り手の選択: `vert` が効いたかは、横書きの字形の番号と比べて見分ける
- 約物の空き（§4.14）は、縦書きでは `halt` の代わりに `vhal` を使う。`vchw` は使わない。登録簿は、JLREQ の空きを自分で組む処理系に `vchw` を使わないよう書く

**縦中横（決定、1 巡目: 範囲の指定と自動の両方）**

- `CombineUpright` の範囲の字と、`CombineDigits(n)` が指す、前後が数字でない n 桁以下の ASCII の数字の並びを、1 字分のマスに横に組む（CSS Writing Modes 4 §9.1）。横書きでは何もしない
- 組み方（導いた: CSS §9.1.2・§9.1.3）: 範囲の字を横書きで整形し、1 em の正方形に収めて中央に置く。全角の字は、先に全角でない字に替える（§9.1.3.1）。幅が 1 em を越える時は、書体に `hwid`・`twid`・`qwid` があれば使い、それでも越える時は横だけを縮める（作り手の選択: CSS は縮め方を決めない）
- 範囲の中では折り返さない。折り返しは、範囲を中身のままの字として扱う。約物の空きと両端揃えは、範囲を 1 つの字（U+FFFC）として扱う（CSS §9.1.2）
- 導いた: キャレットは範囲の中の字の間にも止まり、その時は範囲の中で横に並んだ字の間に縦の棒で出す。CSS は選択を決めていない

**行（導いた）**

- 行の高さ（`LineHeight`）は、縦書きでは行の幅になる。行は送りの向き（`VerticalRl` では右から左）に並ぶ
- `TextAlignment` の `Start` は行の上の端、`End` は下の端である（§4.12 の「書字の向き」と同じく、`Direction.Rtl` の行では逆）
- 縦書きで測った大きさ（§3.2「文字の葉」）は、幅と高さを入れ替えて返す。折り返す幅は、包む箱の高さである

**装飾の線**

- 取り消し線は、行の中央を通す（CSS Text Decoration 3 §2.1）
- 下線の側（決定、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2487#issuecomment-8303404447): 言葉に従う）: 言語が日本語か中国語の文は右、ほかの言語は左に引く。CSS Text Decoration 3 の付録 B の既定のスタイルシートが、日本語に `text-underline-position: right` を書く。ほかの言語の `auto` は、アルファベットのベースラインより下、つまり左に引く（同 §2.5）

**キャレットと選択（作り手の選択: CSS の行の箱から）**

- キャレットは、行の幅いっぱいの横の棒である。太さは横書きのキャレットの幅と同じである
- 選択は、行ごとに 1 本の縦の帯で、選んだ字の範囲の高さと行の幅を持つ

**キー（導いた: 画面の向き。Gecko の bug 1077515 と Word）**

- ↑ は前の字、↓ は次の字へ動く（行に沿って）。← と → は隣の行へ移る。`VerticalRl` では ← が次の行、→ が前の行である。`VerticalLr` では逆である。行を移る時は、今と同じく画面の縦の位置を保つ（§4.2 の「↑ と ↓」を縦に読み替えた物）
- Home と End は、行の上の端と下の端へ動く。Ctrl+↑ と Ctrl+↓ は、語ごとに動く（§4.2 の Ctrl+← と Ctrl+→ を縦に読み替えた物）
- Shift を付けると、同じ動きで選択を伸ばす
- 採らない形: ← と → を次の字と前の字にする形（WebKit の bug 62833 の時の WebKit と、Mongolian の i18n の報告が誤りとする Chrome の形）。正しいとする上流が無い

**IME（導いた）**

- TSF には、文の属性 `TSATTRID_Text_VerticalWriting` を 0 でない値で返す。作り手の選択: `TSATTRID_Text_Orientation` に 2700 を返す。Gecko は、これが無いと候補の窓が縦にならなかった（Mozilla の bug 1130935。文書には無い）。P03c6 で、Microsoft IME で手で確かめる
- 変換中の字の矩形（`ITfContextView::GetTextExt`）は、縦に組んだ字の画面の矩形を返す
- macOS の `NSTextInputClient` の `drawsVerticallyForCharacterAtIndex:` は、縦書きの字で真を返す（行 P06 で入れる）

**読み上げ（導いた）**

- AccessKit の文の run に `TextDirection::TopToBottom` を書く（accesskit 0.25.1 の `accesskit/src/lib.rs` 438〜444 行目）。文の範囲と当たり判定は、AccessKit がこの向きで解く（`accesskit_consumer/src/text.rs`）
- UIA の `TextFlowDirections` の属性（`Vertical` と、`VerticalRl` では `RightToLeft` も）は、手元の accesskit の Windows の adapter に見当たらない。NVDA と Narrator がどう読むかは、P03c7 で確かめる。読み方が崩れる時は、その時に上流の形を調べて聞く

**費用（導いた）**

- 縦書きを使わない文は、整形と折り返しの道が横書きのままである。作り手の選択: 文字の葉が向きを持つビットは、今の詰め物に収まるかを P03c2 で `Unsafe.SizeOf` を読んで確かめ、収まらなければ増える分を PR に書く。P03c2 で、横書きの `resize-text` と `text-spacing` の時間と割り当てが main のばらつきの中にあることを N100 で測る
- 縦書きの文は、寝かせる run ごとに横の整形を 1 回、縦中横の範囲ごとに 1 回多く整形する

**確かめ方**

- 整形: 縦の寸法を持つ書体（Noto Sans JP、游ゴシック）と持たない書体で、立てる字の送りと原点、`vert` の字形、寝かせた英単語の位置を、HarfBuzz の値と比べる
- 行: 「吾輩は猫である。」を縦に組み、行の区切り、句読点の位置（右上）、約物の空きを、横書きの同じ文と比べる
- 縦中横: 「12」「2025」「!?」の範囲と `CombineDigits(2)`・`(4)` で、1 em に収まることと、前後が数字の時に組まないことを確かめる
- キーとキャレット: 上のキーの表を、`VerticalRl` と `VerticalLr`、`Direction.Rtl` の行で確かめる
- 画像（Windows、WARP）: 縦書きの段落、縦中横、寝かせた英単語、下線と取り消し線を、ライト、ダーク、ハイコントラストで撮り、1 枚ずつ見る
- NVDA: 縦書きの段落を、字、語、行ごとに読ませる（P03c7）

---

### 4.17 OS の文字の大きさ（行 AX11、Issue #2592）

Windows の設定の「アクセシビリティ」にある「テキストのサイズ」（文字だけを 100〜225 % に大きくする）に合わせて、アプリの文字を大きくする。設定を変えると、動いているアプリもその場で変わる。v1.0 に入れる（2027-01-02 に[オーナーが決定](https://github.com/YUKIKEDA/XylemUI/issues/2581#issuecomment-8309141693)）。オーナーの答えは [1 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310270769)、[Web ページ](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310298727)、[2 巡目の前半](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310400272)、[2 巡目の後半](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310412380)、[3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310679462)、1 点ずつの問い（[MaxTextScale](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310842722)、[残る 4 点](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310883625)）にある。上流は microsoft-ui-xaml `3f2cbed9`（WebView2 と TitleBar は `5864dd487c`）、Flutter `737ba8f8`、GTK 4.18.6、zed `8dd255c`、Avalonia 12.1.4 で読んだ。

```csharp
// XylemUI.Core。名前は決定（2 巡目の前半）。SetAppFactor、None、Factor、値の範囲は決定（3 巡目と、その後の 1 点ずつの問い）。record struct は作り手の選択（下の「型の形」）
public readonly record struct TextScale
{
    public static TextScale None { get; }                                // 1 倍
    public float Factor { get; }                                         // 倍率。1 以上 2.25 以下（Windows の設定と同じ範囲）
    public float Scale(float size);                                      // 大きさ size（論理画素）の文字が、この倍率で何になるか（下の「伸ばし方」）
    public static Context<IReadOnlySignal<TextScale>> Current { get; }   // 既定値なし。窓が根で置く（§2.13「値が無い時」）
    [UiThreadOnly] public static void SetAppFactor(float? factor);       // アプリ全体の倍率を、OS の値から置き換える。null で OS に戻す
    public override string ToString();                                   // §0.1「record の文字」
}

// 文字のスタイル（§2.13「容器が渡す文字のスタイル」）と同じく、どの要素にも付けられ、下の文字の葉に受け継ぐ。決定（2 巡目の前半）
public static Element TextScaling(this Element e, bool enabled);         // false で、この下の文字を伸ばさない。既定は true
public static Element MaxTextScale(this Element e, float max);           // この下の文字を、元の大きさの max 倍までにする。1 以上（決定）。NaN と無限大も不可（導いた）

// XylemUI.Primitives。引数は決定（2 巡目の前半）
public static Element Icon(IconGlyph glyph, float? size = null, Color? color = null, string? label = null, bool scalesWithText = false);
```

**伸ばし方（決定、1 巡目: WinUI と同じ）:** 大きさ s の文字を、倍率 f で s + max(−e·ln s + 18, 0)·(f − 1) にする。WinUI の `TextFormatting::GetScaledFontSize` の式である（`dxaml/xcp/core/text/common/TextFormatting.cpp` 181〜205 行目。その上の注釈は −2.5·ln s + 15 と書くが、コードは e と 18 を使う。この設計はコードに合わせる）。

- s が 1 より小さい時は、WinUI と同じく 1 として式に入れる（同じ行）。s が 0 以下なら伸ばさない
- 小さい字ほど大きく伸び、大きい見出しはあまり伸びない。約 751 から上は伸びない（e^(18/e)）
- 225 % では、10 → 24.7、12 → 26.1、14 → 27.5、16 → 29.1、20 → 32.3、28 → 39.2、40 → 50.0、68 → 76.2 になる。150 % では、14 → 19.4、28 → 32.5 になる
- Flutter の Windows は同じ割合で伸ばす（`engine/src/flutter/lib/ui/platform_dispatcher.dart` 1550〜1573 行目。Windows の embedder は設定に `configurationId` を入れないので（`engine/src/flutter/shell/platform/windows/settings_plugin.cc` 69〜82 行目）、1580〜1584 行目で線形に落ちる）。GTK も同じ割合である（Xft の DPI に掛ける。`gdk/wayland/gdkdisplay-wayland.c` 1556〜1564・1637〜1639 行目）。採らなかった理由は `docs/design-decisions.md`「OS の文字の大きさ（行 AX11）」
- 窓の拡大率（DPI）とは掛け合わせる（導いた）。この式は論理画素の大きさに掛け、窓の拡大率は、今のまま後から物理画素に掛ける。WinUI も、要素の大きさ（論理画素）に掛ける（`TextBlock.cpp` 1222 行目で同じ関数を呼ぶ）。グリフのアトラスの鍵（`GlyphKey.PixelSize`、§5.0）は物理画素の大きさなので、伸ばした大きさがそのまま入る

**行の高さ（決定、1 巡目: 同じ割合で伸ばす）:** 行の高さは、文字の大きさと同じ割合で伸ばす。225 % の本文（14/20）は、文字 27.5 に行の高さ 39.3 になる。導いた: 葉の `TextStyle.LineHeight` は行の高さ ÷ 大きさの倍率なので（§3.2「容器が渡す文字のスタイル」の「行の高さの倍率」）、伸ばす前の大きさで求めた倍率をそのまま使えばよい。倍率は変わらず、変わるのは大きさだけである。WinUI の `LineHeight` は伸ばさない（`BlockLayoutHelpers.cpp` 607〜660 行目で値をそのまま読む）。

**掛ける所（導いた）:** 文字の葉の効く大きさを解く所（§3.2「容器が渡す文字のスタイル」の「解く時」）で掛ける。layout と描画は今のまま `TextLeaf.Style` だけを読むので、フレームの経路には何も足さない。

- 効く大きさ = 伸ばさない時は s。伸ばす時は min(上の式, m·s)。m はいちばん近い `MaxTextScale`（無ければ上限なし）
- 伸ばさないのは、倍率が 1 の時、いちばん近い `TextScaling` が false の時、アイコンで `scalesWithText` が false の時である
- 木にあるすべての文字の葉に掛ける: `Text`、部品の名前と文言、文字の欄（§4.9）、リッチテキストの範囲の大きさ（§4.8。範囲の `SpanStyle.Size` も、run の大きさを決める所で同じ式と同じ葉の指定を通す）、コードの欄（§13.1「文書とコードの表示」。文字が伸びるので導いた。行番号の幅は桁で決まるので、一緒に広がる）
- アプリが自分で作る `TextLayout`（`DrawingContext.DrawText`、`src/XylemUI.Core/Rendering/DrawingContext.cs` 78・93 行目）には掛けない。アプリは下の「読む口」の `Scale` で大きさを決める
- コードの欄を伸ばしたくないアプリは、欄に `.TextScaling(false)` を付ける

**合わせない所と上限（決定、2 巡目の前半: 要素に付ける）:** `TextScaling` と `MaxTextScale` は、文字のスタイルの 2 つの欄として、§3.2「容器が渡す文字のスタイル」の仕組みで受け継ぐ。

- 近い方が勝つ（導いた: 今の文字のスタイルと同じ優先の順）。`.TextScaling(false)` の下で `.TextScaling(true)` を付けた所は、また伸ばす。上限も、いちばん近い `MaxTextScale` の値を使い、遠い方との小さい方は取らない
- 上限の意味（決定、2 巡目の前半: 元の文字の 1.5 倍まで）: 伸ばした大きさが、元の大きさの m 倍を超えない。`.MaxTextScale(1.5f)` の下の本文の 14 は、225 % でも 21 で止まる。Flutter の `MediaQuery.withClampedTextScaling` と同じ意味である（`packages/flutter/lib/src/widgets/media_query.dart` 1503〜1522 行目）。WinUI は切る口だけを持ち（`IsTextScaleFactorEnabled`、受け継ぐ。`StaticMetadata.g.cpp` 25559〜25566 行目）、上限の口を持たない
- 文字の葉が自分に付けてもよい。外す口は無い（§3.2 の「外す口は無い」と同じ）
- `MaxTextScale` の値が 1 より小さければ `ArgumentOutOfRangeException` を投げる（決定、[1 点ずつの問い](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310842722)。伸ばしたくない所は `TextScaling(false)`）。NaN もエラーにする（導いた: NaN は 1 以上との比べを満たさない）。正の無限大は上限が無いのと同じになるが、付けた意図が読めないのでエラーにする（作り手の選択）。どちらも UI スレッドから呼ぶ（§2.12）

**アイコン（決定、1 巡目: 大きくしない、アプリが選べる。2 巡目の前半: Icon の引数）:** アイコンは文字の経路で描くが（§5.0.4「アイコン」）、既定では伸ばさない。WinUI の `SymbolIcon` と `FontIcon` も、中の TextBlock の `IsTextScaleFactorEnabled` を false にする（`dxaml/xcp/core/core/elements/icon.cpp` 371〜372・804〜805 行目）。Flutter の `Icon` も既定では伸ばさない（`packages/flutter/lib/src/widgets/icon.dart` 267〜272 行目の `applyTextScaling ?? … ?? false`）。`scalesWithText: true` のアイコンは、文字と同じ式で伸び、祖先の `TextScaling` と `MaxTextScale` にも従う（2 巡目の前半の補足）。

**読む口（決定、2 巡目の前半: 読めるようにする）:** `TextScale.Current.Use()` で、窓の今の倍率のシグナルを引く。OS の見た目（§13.2「OS の見た目」の `SystemAppearance.Current`）と同じく、窓の核が根で置く（§6.0「窓の核」）。自分で文字を並べて描くアプリと HyperPlot（行 XS1）が使う。

```csharp
IReadOnlySignal<TextScale> scale = TextScale.Current.Use();
float size = scale.Get().Scale(14);   // 225 % なら 27.5
```

- `Scale` が返すのは、上の式の値である。倍率でなく大きさを返すのは、式が比例しないからである（Flutter の `SystemTextScaler.scale` と同じ形。`media_query.dart` 2473〜2479 行目）。size が負なら `ArgumentOutOfRangeException` を投げ、0 は 0 を返す（決定、[1 点ずつの問い](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310883625)）。NaN と無限大もエラーにする（作り手の選択: 式の ln が NaN か無限大を返し、大きさとして使えない）。`Scale` は値の計算だけなので、どのスレッドからも呼べる。`Use` は今の Scope の中で呼ぶ（§2.13）
- シグナルは、アプリの値があればそれ、無ければ OS の値である。要素に付けた `TextScaling` と `MaxTextScale` は入らない（導いた: 要素の受け継ぎは layout の木のもので、Scope の値からは見えない）

**倍率を読む（決定、[1 点ずつの問い](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310883625)）:** `Scale(size)` のほかに、倍率そのもの `Factor` と、1 倍の `TextScale.None` を読める。`TextScale.Current.Use().Get()` で読む（答えの補足の「`.Value`」は、今のシグナルの読む口 `IReadOnlySignal<T>.Get()` のことである）。

**型の形（作り手の選択）:** `TextScale` は readonly の record struct にし、倍率の float を 1 つ持つ。シグナルに入れる値なので、同じ倍率を書いた時に `Signal` の等しさの比べで知らせが止まる（§13.2「OS の見た目」の `SystemAppearance` と同じ形）。倍率を渡す時に割り当てない。`Scale` を型に持たせるのは、倍率と式を 1 か所に置き、アプリが式を写さずに済むためである。名前（`TextScale`、`Current`、`Scale`）はオーナーが決め（2 巡目の前半）、型の種類（record struct か class か）はオーナーに問うていない

**アプリの値（決定、2 巡目の後半: 使えるようにする。形と範囲は [Issue #2592 の 3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310679462) で決定）:** アプリが自分の設定画面に「文字の大きさ」を持ち、アプリ全体の倍率を自分の値に置き換えられる。何もしないアプリは、OS の設定に合わせる。

- 形（決定、3 巡目）: `TextScale.SetAppFactor(float? factor)`。プロセスの全部の窓に効く。null で OS の値に戻す。範囲は Windows の設定と同じ 1 以上 2.25 以下で、外なら `ArgumentOutOfRangeException` を投げる。UI スレッドから呼ぶ。最初の窓を開く前にも呼べ、保存した設定を起動の時に入れられる（決定、[1 点ずつの問い](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310883625)）
- 窓の根を包む口（`WindowRoot.SetWrapper`）は使えない。包みはプロセスに 1 つで、Fluent を使うアプリでは、テーマの属性（`[assembly: WindowTheme(typeof(FluentRoot))]`）から生成したコードが先に置く（`src/XylemUI.Core/Appearance/WindowRoot.cs` 33〜62 行目は、2 つ目の包みを拒む）。採らなかった形は `docs/design-decisions.md`「OS の文字の大きさ（行 AX11）」

**OS から読む:**

- **Windows（作り手の選択）:** `UISettings` の `IUISettings2::get_TextScaleFactor` で読み、`TextScaleFactorChanged` で変わったことを知る。WinUI と同じである（`dxaml/xcp/dxaml/lib/JupiterWindow.cpp` 1578〜1590・1921〜1931 行目）。イベントはスレッドプールのスレッドに来るので、今の `Win32AutoHideScrollBarsWatch` と同じく、ハンドラは UI スレッドの列に設定の読み直しを置くだけにする。値は `IPlatformSettings.TextScaleFactor`（§6.0「OS の設定」）で渡し、読めなければ 1 である。値はユーザーごとの 1 つで、モニタごとではない。アプリの段の設定のオブジェクトを作る時に読み、イベントが来るたびに読み直す（§6.0「OS の設定」の、ほかの設定と同じ段）。Flutter はレジストリの `HKCU\Software\Microsoft\Accessibility` の `TextScaleFactor` を読み、`RegNotifyChangeKeyValue` で待つ（`engine/src/flutter/shell/platform/windows/settings_plugin.cc` 26〜28・116〜129・156〜167 行目）。`WM_SETTINGCHANGE` がこの設定で届くかは確かめていない
- **Linux（決定、2 巡目の後半: v1.0 で合わせる。作業は行 P04）:** GNOME の `org.gnome.desktop.interface` の `text-scaling-factor` を読む。GTK（`gdkdisplay-wayland.c` 1556〜1564・1794 行目）と Flutter（設定のポータル、`engine/src/flutter/shell/platform/linux/fl_settings_portal.cc` 51〜55 行目）も読む。伸ばし方は Windows と同じ式にする（決定、[Issue #2592 の 3 巡目](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310679462)）。1 より小さい値の扱いと、KDE の設定は、行 P04 の Grill で決める
- **macOS（決定、2 巡目の後半: 今の大きさのまま。行 P06 で調べ直す）:** 1 倍のままにする。ほかのアプリが読める口は見つかっていない。検索の抜粋では、Apple のヘルプ（support.apple.com の mac-help `mchld786f2cd`）は、macOS の「テキストのサイズ」をアプリごとに選べると書き、Apple の開発者の掲示板の 2 つのスレッド（developer.apple.com/forums/thread/746501 と 765934）は、ほかのアプリが読む API は無いと答えている。どの頁も本文は開けていない（未確認）。Flutter の macOS も 1.0 を送る（`engine/src/flutter/shell/platform/darwin/macos/framework/Source/FlutterEngine.mm` 1170 行目、TODO flutter#32006）
- **比べた物のうち合わせない物:** Avalonia 12.1.4 のリポジトリを GitHub のコード検索で `TextScaleFactor` と `TextScaling` で探したが、見つからなかった。GPUI の Windows のホストは `UISettings` を、棒を隠す設定と色にしか使わない（`crates/gpui_windows/src/platform.rs` 1651 行目、`util.rs` 161 行目）。GPUI は、文字と余白をまとめて `rem_size` で大きくする（`crates/gpui/src/window.rs` 2136・3113 行目）
- **ヘッドレス（決定、[1 点ずつの問い](https://github.com/YUKIKEDA/XylemUI/issues/2592#issuecomment-8310883625)）:** `HeadlessOptions.TextScaleFactor`（既定 1）を OS の値にする。`HeadlessApp.SetTextScaleFactor(float)` が値を変え、変わった時だけすぐ知らせる（今の `SetSystemLocales` と同じ。§6.0「OS の設定」）

**部品の高さ（決定、1 巡目: 文字に合わせて伸ばす）:** 高さの決まった部品の中で文字が大きくなった時は、部品が伸びる。テーマは、文字の入る部品の決まった高さ（`.Height(32)`）を、最低の高さ（`.MinHeight(32)`）に変える。100 % の時の見た目は変わらない。WinUI の部品も最低の高さを使う（`dxaml/xcp/dxaml/themes/generic.xaml` 96 行目の `TextControlThemeMinHeight` 32、1768 行目の `ListViewItemMinHeight` 40）。Fluent の部品ごとのことは §13.2「OS の文字の大きさ」に書く。

**自前のタイトルバー（決定、2 巡目の後半: 高さを伸ばす）:** `Fluent.TitleBar` の棒は、題の行が 32 か 48 に入らなくなると伸び、最小化・最大化・閉じるのボタンも同じ高さになる。100 % の時は今の高さのままである。225 % の題（Caption1 の 12/16）は、文字 26.1、行の高さ 34.8 で、32 の棒に入らない。導いた: 窓を動かす所とボタンの当たりは、領域の印を付けたノードの配置から読むので（§6.0.2「当たり判定」）、伸びた高さにそのまま従う。WinUI の `TitleBar` は高さを 32 と 48 に決めたまま文字だけを伸ばす（`controls/dev/TitleBar/TitleBar.xaml` 16・142 行目、`TitleBar_themeresources.xaml` 77〜78 行目）。

**長い一覧（決定、2 巡目の後半: 書いた数のまま）:** 仮想化した一覧（§3.4）で、アプリが行の長さを数で決めた時（`VirtualOptions.FixedExtent`）は、その数のままにする。アプリは、上の「読む口」で倍率を読み、自分で長さを変える。行の長さを決めていない一覧は、文字に合わせて伸びる。どちらも、画面のいちばん上の行（スクロールのアンカー）はその場に残る（§3.4「可変長アイテムのスクロールアンカリング」）。

- 測った長さ（作り手の選択）: 倍率が変わった時、一覧が持つ測った行の長さを全部捨て、見える行から測り直す。見積もりの長さ（`EstimatedExtent` が null の時は測った行の平均）も、測り直した行から求め直す
- 回る一覧（`VirtualOptions.Loop`。日付と時刻の列、§13.1「DatePicker と TimePicker」）は、`FixedExtent` が無ければ、最初に並べた行の長さを行の長さにする（`src/XylemUI.Core/Elements/LoopBlock.cs` の型の説明）。導いた: 測り直した行の長さに変わるので、Fluent の日付と時刻の列の行も文字と一緒に伸びる

**Web ページ（決定、Web ページの問い: 大きくする）:** 窓の中の Web ページ（行 WV1、§5.0.6）は、頁の描く倍率にこの倍率を掛け、頁の全体が大きくなる。WinUI 3 の WebView2 の部品と同じである（`controls/dev/WebView2/WebView2.cpp` 2011〜2017 行目。`TextScaleFactorChanged` で 1700〜1710 行目から呼び直す）。アプリの `ZoomFactor` は、その上に掛かる。

- 導いた: `ZoomFactor` は頁自身の拡大（アプリの値と Ctrl+ホイール）だけを読み書きし、この倍率を含まない。設定が変わっても、`ZoomFactor` の値は変わらない。WinUI も `ZoomFactor` に触らない（同じファイル）
- 導いた: 頁の大きさを論理画素で渡す形（`COREWEBVIEW2_BOUNDS_MODE_USE_RASTERIZATION_SCALE`）では、物理画素の大きさは論理画素 × `RasterizationScale` になる。箱の画面の大きさを変えずに中身だけを大きくするため、渡す論理画素の大きさを倍率で割る。頁へ渡す入力の座標も、同じ倍率で直す
- §5.0.6 の文は、行 WV1 の 3 つ目の PR（#2588、頁の拡大を描き直す）が入った後に、行 AX11c が書き直す。#2588 の版の §5.0.6 は、この設定を「まだ掛けない」と書いている

**変わった時の費用:** 設定かアプリの値が変わった時、1 回だけ次をする。毎フレームの費用は無い。

1. 窓の核が新しい倍率を木に渡す（`OnSettingsChanged` の印 `PlatformSettingsChanges.TextScaleFactor`）。前と同じ値なら何もしない
2. 木の文字の葉を全部たどり、効く大きさを解き直す。大きさが変わった葉だけを `ChangeKind.Font` で印す（§3.2「変えた時」と同じ印）。伸ばさない葉（`TextScaling(false)` の下、伸ばさないアイコン）は印されない
3. 印された葉は、整形と折り返しのキャッシュを捨て（§3.2「キャッシュ」。大きさは layout の鍵に入る）、次のフレームで整形し直して測り直す。フォントを足した時（§4.5「アプリのフォント」）と同じ道である。配列は内容の長さで決まるので、広げない
4. 一覧は測った長さを捨てる（上の「長い一覧」）。`TextScale.Current` のシグナルが変わり、読んでいる Effect と Computed が走る
5. 新しい大きさのグリフは、描く時にアトラスに入る（§5.0.2。初めての大きさなので、1 回ラスタライズする）

- フレームの時間: 文字の葉の数に比例する。テーマを切り替えた時（M1b の場面）と同じ形の重さで、行 TS1 で測った「変わった後のレイアウト」（ボタン 1,000 個で約 6 ms、`docs/benchmarks/ts1-text-style.md`）と同じ段になる見込みである。行 AX11a が、1 万個の日本語の文字の葉の木で、100 % → 225 % の 1 フレームを NativeAOT で Intel N100 で測り、ここに書く
- 割り当て: 2 は割り当てない。自分で大きさを付けた葉の、伸ばす前の値の表（下の「メモリ」）を、倍率が 1 から離れた時に 1 回作る

**100 % の時の費用（作り手の選択）:** 倍率が 1 の間は、何も払わない。葉の大きさを解く時は、倍率が 1 かを比べるだけで、式を計算しない。葉をたどることも、表を作ることもない。フレームの経路（layout と描画）は、どの倍率でも今のままである。

**メモリ（作り手の選択）:**

- 文字の葉（`TextLeaf`）は大きくならない。自分で大きさを付けた葉は、効く大きさ（`TextLeaf.Style.Size`）が伸ばした値になるので、伸ばす前の値を別の表に持つ。表は、倍率が 1 から離れた時に、その時の葉の値（伸ばす前）から作り、倍率が 1 に戻ると捨てる。自分で付けた行の高さ（今の `TextStyleTables.OwnLineHeights`）と同じく、木の表に持つ。1 項目は、葉の手札と float で、`Dictionary<NodeHandle, float>` の 1 項目の大きさである
- 文字のスタイルの印（`TextStyleFields`、`ushort`）に 2 ビットを足す（今は 10 ビットを使う）。容器の値（`InheritedTextStyle`）に、切るかどうかと上限の float を足す。付けた容器にだけ作るので（§3.2「容器の持ち方」）、付けない箱は何も払わない
- 木は今の倍率を 1 つ持ち、窓の核はシグナルを 1 つ持つ

**確かめ方:**

- `XylemUI.Core.Tests`: 式の値（上の表の 8 つ。1 より小さい大きさと 751 より上）、切る口と上限の優先の順（近い方が勝つ、入れ子の `true`）、上限が元の大きさの m 倍であること、行の高さの倍率が変わらないこと、自分で大きさを付けた葉が 100 % → 225 % → 100 % で元に戻ること、倍率が変わった時に印される葉の数が大きさの変わった葉の数と同じであること、100 % で葉をたどらないこと、変わる時の割り当てが表を作る 1 回だけであること、一覧のアンカーの行が同じ所に残ること、`FixedExtent` が変わらないこと
- `XylemUI.Primitives.Tests`: アイコンが既定で伸びず、`scalesWithText: true` で伸び、`TextScaling(false)` の下では伸びないこと
- `XylemUI.Platform.Windows.Tests`: `IUISettings2` のイベントのハンドラが、UI スレッドの列に読み直しを置くだけであること（今の `Win32AutoHideScrollBarsWatch` のテストと同じ形）
- 画像（Windows、WARP）: Fluent の部品の golden を、150 % と 225 % で撮り、1 枚ずつ見る（作り手の選択）。100 % の今の golden が 1 枚も変わらないこと
- 手の確かめ: Windows の設定で 100 % → 225 % → 100 % と変え、動いているアプリが変わることを、Gallery で見る

**実装の分け方（ロードマップ）:** 実装の 1 つ目が Core と Primitives と Windows のホスト（行 AX11a）、実装の 2 つ目が Fluent の部品の高さとタイトルバーと golden（行 AX11b）、実装の 3 つ目が Web ページ（行 AX11c。行 AX11a と #2588 の後）である。Linux は行 P04、macOS は行 P06 が入れる。

---
