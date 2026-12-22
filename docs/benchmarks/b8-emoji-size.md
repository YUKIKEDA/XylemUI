# 行 B8: 絵文字の選択が実行ファイルに足す大きさ

行 B8 の「絵文字の選択」（設計書 §13.1、Issue #1324）の確認である。設計書は、データを入れる前と後の NativeAOT の実行ファイルの大きさを測り、§0 の「Dependency Decision Matrix」に書くと決めている。確かめることは 2 つある。

- 絵文字の選択を使わないアプリの実行ファイルは大きくならないか
- 使うアプリでは、言語ごとにどれだけ大きくなるか

## 使わないアプリ

部品の文言を読む `benchmarks/PrimitiveTranslationsSize` と、窓を開く `samples/Todo` を、この変更の前と後で発行した。

```powershell
pwsh -NoProfile -Command "& ./benchmarks/PrimitiveTranslationsSize/measure.ps1 -OutRoot <scratch>\size -Variants none,en,ja,all"
dotnet publish samples/Todo -c Release -r win-x64 -o <scratch>\todo -p:IlcGenerateMapFile=true
```

| アプリ | 前 `172612e5`（バイト） | 後 `a2f43418`（バイト） | 差 |
| --- | ---: | ---: | ---: |
| PrimitiveTranslationsSize の `none` | 1,426,944 | 1,426,944 | 0 |
| 同じく `en` | 1,426,944 | 1,426,944 | 0 |
| 同じく `ja` | 1,433,600 | 1,433,600 | 0 |
| 同じく `all`（全部の言語を宣言） | 1,643,520 | 1,643,520 | 0 |
| `samples/Todo` | 6,725,120 | 6,725,120 | 0 |

## 使うアプリ

`benchmarks/EmojiPickerSize` は、窓に絵文字の選択を 1 つ置くアプリである。`none` は、代わりに検索の欄と、見出しのある格子と、Flyout を置く。絵文字の選択が使う部品はそろっていて、絵文字の表だけが無い。

```powershell
pwsh -NoProfile -File benchmarks/EmojiPickerSize/measure.ps1 -OutRoot <scratch>\picker
```

コードは `3331ae9b`。

| 形 | 宣言した言語 | 実行ファイル（バイト） | 差 | 警告 | マップにある名前の型 |
| --- | --- | ---: | ---: | ---: | ---: |
| `none` | なし（英語だけ） | 6,525,952 | — | 0 | 0 |
| `none-all` | 全部 | 6,614,528 | — | 0 | 0 |
| `en` | なし（英語だけ） | 6,652,928 | `none` より +126,976 | 0 | 1 |
| `ja` | `ja` | 6,742,528 | `en` より +89,600 | 0 | 2 |
| `ten` | `ar`・`de`・`es`・`fr`・`hi`・`ja`・`ko`・`pt`・`ru`・`zh` | 7,766,528 | `en` より +1,113,600 | 0 | 11 |
| `all` | 全部 | 16,102,400 | `none-all` より +9,487,872 | 0 | 85 |

- **英語だけの 126,976 バイト:** 英語の名前と検索の語が 77,287 バイトである。残りは、絵文字の並びと組の表、ラテン文字の表、部品のコードである
- **言語ごと:** 名前と検索の語の表は、日本語が 84,784 バイト、いちばん大きいテルグ語が 272,161 バイトである。親の言語と違うものだけを持つ地域の言語は小さく、`en-GB` は 5,788 バイト、`de-CH` は 10,720 バイトである。どれも、生成したソースの表のバイトを数えた値である
- **宣言しない言語は残らない:** `none-all` は全部の言語を宣言しても、絵文字の表を 1 つも持たない。絵文字の選択を使わないからである

## 条件

2026-12-22、Windows 11（ビルド 26300）、Intel Core i5-13400F、.NET SDK 10.0.404、MSVC 14.52。どの形も 1 回ずつ発行した。大きさの確認なので、CPU の負荷は結果に効かない。
