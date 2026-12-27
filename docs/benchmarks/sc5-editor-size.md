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

2026-12-27、Windows 11（ビルド 26300）、Intel Core i5-13400F。前は `main` の `475075e2a219c7830b1e5d7b83ce8ba0414060e2`、後はそれを取り込んだこのブランチの `615e0325a091a478ebb2e0415a23b18dfceacc40` である。大きさは決まった値なので、1 回ずつ発行した。発行の警告は 3 つとも 0 である。

## 結果

| 発行 | 実行ファイル（B） | 前との差（B） | `.text`（B） | `.rdata`（B） | `.data`（B） | `.pdata`（B） | `.reloc`（B） |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 前 | 7,563,264 | — | 4,631,040 | 2,361,344 | 261,632 | 220,672 | 86,016 |
| 後、何も書かない | 8,576,000 | +1,012,736 | 5,214,720 | 2,703,360 | 293,888 | 253,440 | 108,032 |
| 後、`XylemUIScheduleEditorSupport=false` | 7,567,872 | +4,608 | 4,633,600 | 2,362,880 | 261,632 | 220,672 | 86,528 |

節の大きさは、ファイルの中の大きさ（`SizeOfRawData`）である。`.rsrc`（1,536 B）は 3 つとも同じだった。

- `false` を書いた実行ファイルの ILC の map には、`AppointmentEditor` を名前に持つ節点が 1 つも無い。map の合計は前より 4,076 B 大きい。大半は予定表の側の節点の増減で、`DeleteEdited`（546 B）や `Request`（322 B）が加わった
- 何も書かない時の map の合計は、`false` の時より 922,785 B 大きい。名前に `AppointmentEditor` を持つ節点は合わせて 37,759 B で、多くは画面が使う部品と、その総称の型である。部品では、区切りのある欄（`SegmentedFieldState` 35,179 B）、文字の欄（`TextFieldState` 34,203 B）、カレンダー（`CalendarState` 27,590 B）、選ぶ欄（`SelectState` 13,638 B）が大きい

測っていないこと: 文字の欄や選ぶ欄を別の画面で使うアプリでの差（共有する分だけ、この表より小さいはずである）、Windows の x64 以外。
