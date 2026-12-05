# 行 LC3: アセンブリをまたぐ辞書で、宣言しないロケールが残らないこと

行 LC3 の実装の 4 つ目（設計書 §4.11「アセンブリをまたぐ辞書」「実装の 4 つ目が置いた形」、Issue #982）の確認である。登録の形は、オーナーが 2026-12-05 に選んだ「アプリの生成器が、宣言したロケールの分だけを登録する」形で、ここではその実装が、宣言しないロケールのクラスと文を NativeAOT の実行ファイルに残さないことを確かめる。116 ロケールの辞書の大きさは、決める前に測ることの 3（PR #1035）が測った。

## 場面

`benchmarks/MessagesRegistration` は、次の 2 つを参照するアプリ（実行ファイル）である。

- **`tests/Fixtures/XylemUI.Fixtures.Messages`:** 辞書 `LibraryStrings`。雛形 `en`、`ja`（`menuHint` を `@@x-xylem-untranslated` に挙げる）、`fr`。
- **`tests/Fixtures/XylemUI.Fixtures.MessageTranslations`:** その翻訳（`[assembly: MessageTranslations]`）。`de`、`en-GB`、`zh`（`menuHint` を挙げる）、`zh-TW`。

アプリは自分の辞書 `AppStrings`（`en` と `ja`）を持つので、宣言したロケールは `en` と `ja` である。`ja` の表で 2 つの辞書の `Title` を読んで出す。窓は開かない。

形は 4 つある（`MessagesRegistrationVariant`）。

| 形 | 違い |
| --- | --- |
| `declared` | 上のまま |
| `no-translations` | 翻訳のアセンブリを参照しない |
| `untranslated` | `LibraryStrings.UntranslatedFor(ja)` も読んで出す |
| `all` | `[assembly: MessageLocales("fr", "de", "zh", "zh-TW", "en-GB")]` で、残りのロケールもすべて宣言する（確かめ方が残ったクラスを見つけられることの確認） |

```powershell
pwsh -NoProfile -File benchmarks/MessagesRegistration/measure.ps1 -OutRoot <scratch>\size
```

`measure.ps1` は、形ごとにプロジェクトの `bin` と `obj` を消し、`-c Release -r win-x64 -p:IlcGenerateMapFile=true` で発行する。そして、実行ファイルの大きさ、発行の警告の数、ILC のマップにある `LibraryStrings` のクラス、実行ファイルに UTF-16 で入っている各ロケールの文（`ライブラリ`、`Bibliothèque`、`Bibliothek`、`函数库`、`函式庫`、`Library (UK)`）と未翻訳の鍵 `menuHint`、実行ファイルの出力を 1 行の JSON にする。マップは実行ファイルの隣に写す。

## 条件

2026-12-05、Windows 11（ビルド 26300）、Intel Core i5-13400F、.NET SDK 10.0.404。大きさの確認なので、CPU の負荷は結果に効かない。

## 結果

| 形 | 実行ファイル（バイト） | 警告 | マップにある `LibraryStrings` のロケールのクラス | 実行ファイルにある文 | 出力 |
| --- | ---: | ---: | --- | --- | --- |
| `declared` | 1,496,064 | 0 | `En`、`Ja` | `ライブラリ` | `大きさの確認 ライブラリ` |
| `no-translations` | 1,496,064 | 0 | `En`、`Ja` | `ライブラリ` | 同じ |
| `untranslated` | 1,500,160 | 0 | `En`、`Ja` | `ライブラリ`、`menuHint` | 同じと `menuHint` |
| `all` | 1,500,672 | 0 | `En`、`Ja`、`Fr`、`De`、`Zh`、`ZhTW`、`EnGB` | `menuHint` を除く 6 つ | `大きさの確認 ライブラリ` |

- **宣言しないロケール:** `declared` には、`fr`・`de`・`zh`・`zh-TW`・`en-GB` のクラスも文も無い。`fr` は辞書のアセンブリの、それ以外の 4 つは翻訳のアセンブリのロケールで、どちらのアセンブリでも落ちた。
- **翻訳のアセンブリを参照しない形:** `no-translations` は `declared` と同じ大きさで、2 つの ILC のマップは、節の名前と長さがすべて同じだった（差 0 バイト、違う節 0 個）。`en` と `ja` を宣言したアプリには、翻訳のアセンブリのロケールがどれも選ばれないので、参照してもしなくても実行ファイルは変わらない。実行ファイルのバイト列は 37 バイトが違う。PE の頭の時刻（1 バイト）、デバッグ情報の 4 つの項目の時刻（各 1 バイト）、PDB の識別子（RSDS の GUID、16 バイト）と、`.rdata` の中の 16 バイトである。最後の 16 バイトが何の値かは調べていないが、マップの節には差が無い。
- **未翻訳の一覧:** `declared` に `menuHint` は無く、`UntranslatedFor` を呼ぶ `untranslated` にだけある。マップの差は 2,926 バイトで、そのうち 1,479 バイトはプログラムが一覧を出すのに使った `string.Join`（`String__Join_5`・`String__JoinCore_2` のコードと GC の情報）である。辞書の側は、`ja` の一覧を作る入れ子のクラスの静的コンストラクター（112 バイト）、`UntranslatedFor` の 2 つのメソッド（97 と 54 バイト）、`ja` の `Untranslated`（41 バイト）と、`ReadOnlyCollection<string>` の型（120 バイト）などである。一覧があるのは、登録した `ja` の分だけである（`zh` の一覧は、`zh` を登録しないので無い）。実行ファイルの差 4,096 バイトは、マップの差を、実行ファイルの節の区切りに丸めた大きさである。
- **すべてを宣言した形:** `all` では 5 つのロケールのクラスと文がすべて残り、確かめ方が残ったものを見つけることも確かめた。マップの差は 3,782 バイトで、ロケールごとにクラスの型（88 バイト）、`localeBundle` の型（96 バイト）、`Create`（45〜67 バイト）、`Title`（8 バイト）が足された。ほかは、5 つの `MessageBundles.Add` を足した初期化子 `AddDeclared` の +1,452 バイト（モジュールの静的コンストラクター `<Module>..cctor` は 416 バイト減った）、メタデータ 664 バイト、凍結した文字列 336 バイトなどである。プログラムは `Title` だけを読むので、どの形でも、ほかのメッセージのメソッドは参照されず、残らない。実行ファイルの差は 4,608 バイトである。

## 読み

- 登録の形（宣言したロケールの分だけ）は、宣言しないロケールを、辞書のアセンブリからも翻訳のアセンブリからも残さない。設計書 §4.11 の「宣言しないロケールの訳は、参照されないので NativeAOT が落とす」のとおりである。
- 未翻訳の一覧は、`UntranslatedFor` を呼ぶアプリにだけ、登録したロケールの分だけ残る。
- 4 つの形とも、発行の警告は 0 だった。
