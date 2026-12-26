# 予定表の標準の入力の画面の大きさ

Issue #2094 の「標準の画面を使わないアプリの実行ファイルに、その画面のコードが残らない」の確認である。

`Fluent.Schedule` は、アプリが `OpenEditor` を渡さない時だけ標準の画面を使う。ただし、渡したかどうかは実行時の値なので、ILC はその判定を外せず、渡しているアプリにも画面のコードを残す。そこで `XylemUIScheduleEditorSupport=false` をプロジェクトに書くと、`ScheduleEditorSupport.IsSupported` を ILC が `false` とみなし、画面を外す形にした。

## 再現

次のアプリを発行した。リポジトリには置いていない。

```csharp
Appointment<int>[] data = [new(1, "Review", new DateTime(2000, 1, 3, 9, 0, 0), new DateTime(2000, 1, 3, 10, 0, 0))];
return XylemApp.Run(
    () =>
        Fluent.Schedule(
            _ => data,
            new ScheduleOptions<int>
            {
                Change = static _ => null,
                Delete = static _ => null,
                OpenEditor = static request => Console.WriteLine(request.Draft.Title),
            }
        ),
    new WindowOptions("Size", 960, 640)
);
```

プロジェクトは `samples/Schedule` と同じく `XylemUI.Desktop` と `XylemUI.Theme.Fluent` を参照し、`XylemUI.Theme.Fluent.targets` を読み込む。

```powershell
dotnet publish <app> -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
dotnet publish <app> -c Release -r win-x64 -p:IlcGenerateMapFile=true -p:XylemUIScheduleEditorSupport=false -o <dir>
python -I benchmarks/XylemUI.E2E/mapgroups.py <前>.map.xml <後>.map.xml "editor=AppointmentEditor"
```

## 条件

2026-12-27、Windows 11（ビルド 26300）、Intel Core i5-13400F。前は `main` の `e986b9dc4`、後はそれを取り込んだこのブランチである。大きさは決まった値なので、1 回ずつ発行した。発行の警告は 3 つとも 0 である。

## 結果

| 発行 | 実行ファイル（B） | 前との差（B） | `.text`（B） | `.rdata`（B） | `.data`（B） | `.pdata`（B） | `.reloc`（B） |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 前 | 7,476,224 | — | 4,582,912 | 2,331,136 | 257,536 | 218,112 | 83,968 |
| 後、何も書かない | 8,473,600 | +997,376 | 5,156,864 | 2,669,056 | 289,280 | 249,856 | 105,984 |
| 後、`XylemUIScheduleEditorSupport=false` | 7,480,320 | +4,096 | 4,585,472 | 2,332,672 | 257,536 | 218,112 | 83,968 |

節の大きさは、ファイルの中の大きさ（`SizeOfRawData`）である。`.rsrc`（1,536 B）は 3 つとも同じだった。

- `false` を書いた実行ファイルの ILC の map には、`AppointmentEditor` を名前に持つ節点が 1 つも無い。map の合計は前より 3,912 B 大きい。増えた節点は予定表の側のもので、大きい順に `DeleteEdited`（546 B）、`Request`（下書きを受ける方 309 B、予定を受ける方 178 B）、`Save`（223 B）がある
- 何も書かない時の map の合計は、`false` の時より 909,604 B 大きい。`AppointmentEditor` 自身は約 11 KB で、多くは画面が使う部品と、その総称の型である。部品では、文字の欄（`TextFieldState` 34,281 B）、カレンダー（`CalendarState` 27,494 B）、区切りのある欄（`SegmentedFieldState` 14,360 B）、選ぶ欄（`SelectState` 13,733 B）が大きい

測っていないこと: 文字の欄や選ぶ欄を別の画面で使うアプリでの差（共有する分だけ、この表より小さいはずである）、Windows の x64 以外。
