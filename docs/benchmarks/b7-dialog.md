# B7 の 1 本目: ダイアログのボタンの並びと `await` の形

行 B7 の実装の 1 つ目（Issue #1065、設計 §13.1「ダイアログとフライアウトの組」の「実装の PR の分け方」の 1）。設計の「測ること」の 1〜6 のうち、この PR に当たるものを測った。3 のホバーカードの上のポインタの移動は、ホバーカードを入れる実装の 4 つ目で測る。

## 再現

```powershell
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish benchmarks/XylemUI.E2E -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <dir>
dotnet publish samples/Todo -c Release -r win-x64 -p:IlcGenerateMapFile=true -o <todo>
cmd /c "start `"`" /b /wait /high /affinity 4 <dir>\XylemUI.E2E.exe dialog"
cmd /c "start `"`" /b /wait /high /affinity 4 <dir>\XylemUI.E2E.exe menu"
```

場面はウィンドウを開かない。実行は `benchmarks/XylemUI.E2E/scene-runs.ps1` で論理プロセッサ 2 に固定し、優先度を高にした。

MACHINE

## 場面 `dialog`

`benchmarks/XylemUI.E2E/DialogCost.cs`。800 × 600 の窓（GPU なし、文字は DirectWrite）に、文字のボタン 1,000 個の列と、確認のダイアログ（題 "Remove the item?"、説明 "It cannot be brought back."、ボタンの並び Remove（既定・壊す）と Cancel、`Kind = Alert`、`Margin = 24`、半透明の背景）を置く。

RESULTS
