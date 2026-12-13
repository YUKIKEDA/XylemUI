# PL3: ファイルを開く口と選んで示す口の、設計の前のスパイク

ファイルとフォルダを開く口と、エクスプローラで選んで示す口（行 PL3、Issue #1093、設計書 §6.0「ファイルを開く口と選んで示す口」）の設計の前に、Grill の問い 7 で決めたスパイクを走らせた。測ったのは、UI スレッドで OS を呼んだ時に止まる時間と、呼ぶたびに STA のスレッドを作る形で UI スレッドが止まる時間である。あわせて、関連付けの無い拡張子のファイルを開いた時と、無いパスを示した時に OS が何をするかを確かめた。フレームの道は変えない。スパイクのコードと exe は消した。

## 測り方

- net10.0 の NativeAOT Release（.NET SDK 10.0.404、TerraFX.Interop.Windows 10.0.28000）、Windows 11 26300。プロセスを論理プロセッサ 2 に固定し、優先度は高にした（下の「スレッドを作る時間の外れ値」の対照だけは固定しない）。`.dev/gate-exclusive.sh` の下で、ほかの測定やゲートと重ならないように走らせた。
- 主スレッドは `[STAThread]` で、`OleInitialize` を呼んでから測る。XylemUI の UI スレッドと同じ状態である。
- **開く口:** `ShellExecuteExW` に、`lpVerb` は `NULL`、`nShow` は `SW_SHOWNORMAL`、`fMask` は `SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI | SEE_MASK_NOCLOSEPROCESS` を渡した。開く先は、測る間だけ HKCU に登録した拡張子 `.xylempl3spike` のファイルである。扱い手は `"C:\Windows\System32\rundll32.exe" kernel32.dll,GetCurrentProcessId` で、窓を出さずにすぐ終わる。`AssocQueryStringW`（`ASSOCSTR_COMMAND`）で、扱い手がそれであることを確かめてから測った。次の呼び出しの前に扱い手のプロセスが終わるのを待つため（`WaitForSingleObject`）に `SEE_MASK_NOCLOSEPROCESS` を足したのは、行 PL2 のスパイクと同じである。設計は付けない（`SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI`）。測った後にキーを消し、消えたことを確かめた。
- **示す口:** `SHParseDisplayName(path, null, &pidl, 0, null)`、`SHOpenFolderAndSelectItems(pidl, 0, null, 0)`、`ILFree(pidl)` を 1 回の呼び出しとして測った。示す先は `%TEMP%` の下の一時のフォルダのファイルである。呼び出しのたびにエクスプローラの窓が開く。窓はオーナーの画面に残さないため、呼び出しが戻った後に、呼ぶ前に無かったトップレベルの `CabinetWClass` の窓を探し、見つけたらすぐに `WM_CLOSE` を送り、閉じたことを `IsWindow` で確かめた。
- **形:** UI スレッドで直に呼ぶ形（ui）と、呼ぶたびに `Thread.SetApartmentState(ApartmentState.STA)` の新しいスレッドを作ってその上で呼ぶ形（sta）である。sta の「UI スレッドが止まった時間」は、スレッドを作り始めてから `Thread.Start` が戻るまでで、行 PL2 のスパイクと同じ区切りである。
- **回数:** 開く口は、1 つのプロセスで 1 回目の後に 20 回呼び、間に 300 ms 置いた。順は ui, sta, sta, ui で、3 巡回した。示す口は、窓の数を抑えるため、1 つのプロセスで 1 回目の後に 5 回呼び、順は ui, sta, sta, ui で 1 巡だけである。

## 開く口（`ShellExecuteExW`、動詞 `NULL`）

| 形 | 呼び出し | UI スレッドが止まった時間 | `ShellExecuteExW` の時間 |
| --- | --- | --- | --- |
| UI スレッドで呼ぶ | プロセスで 1 回目（6 回） | 中央値 118.1 ms（106.3〜246.4） | 同じ |
| UI スレッドで呼ぶ | 2 回目から（120 回） | 中央値 48.1 ms（39.1〜256.4） | 同じ |
| 呼ぶたびに STA のスレッドを作る | プロセスで 1 回目（6 回） | 中央値 2.32 ms（1.06〜2.63） | 中央値 103.9 ms（97.1〜123.9） |
| 呼ぶたびに STA のスレッドを作る | 2 回目から（120 回） | 中央値 0.341 ms（0.260〜10.989） | 中央値 47.9 ms（38.8〜198.7） |

どの呼び出しも TRUE を返した（`hInstApp` は 42、扱い手は `rundll32` のプロセス）。UI スレッドで呼ぶと、2 回目からでも 1 フレーム（16.6 ms）に収まらない。

### スレッドを作る時間の外れ値

上の表の、STA のスレッドを作る形の 2 回目からの最大 10.989 ms は、1 つのプロセスの 5〜10 回目に 2.3〜11.0 ms が続いた中の 1 つである（120 回のうち 1 ms を超えたのは 7 回）。理由を探すため、窓を出さない開く口だけで、もう 1 度走らせた。1 つのプロセスで 1 回目の後に 40 回呼び、論理プロセッサ 2 に固定した走りと固定しない走りを交互に 3 巡回した。新しいスレッドが走り始めた時（スレッドの最初の行の時刻）が `Thread.Start` の戻りより前かどうかも記録した。

| 走り | 2 回目からの回数 | UI スレッドが止まった時間 | 1 ms を超えた回数 | `Thread.Start` が戻る前に新しいスレッドが走り始めた回数 |
| --- | --- | --- | --- | --- |
| 固定 | 120 | 中央値 0.415 ms（0.268〜66.451） | 6 | 120 |
| 固定しない | 120 | 中央値 0.369 ms（0.173〜216.436） | 17 | 118 |

- どちらの走りでも、ほとんどの呼び出しで、新しいスレッドは `Thread.Start` が戻る前に走り始めていた。外れ値の呼び出しも、そうでない呼び出しも同じなので、この記録では外れ値を説明できない。
- 外れ値は時間の上でまとまっている。固定しない 2 巡目の 23〜26 回目は 38.8〜216.4 ms で、同じ回の `ShellExecuteExW` も 391〜971 ms かかった（固定しない走りの 2 回目から 120 回の中央値は 87.2 ms）。固定した 3 巡目の 19 回目は 32.4 ms で、その `ShellExecuteExW` は 2,951 ms かかった。
- 2 回目の走りでは、走らせる前と間のほかのプロセスの CPU の使い方を記録していない（`.cursor/rules/bench.mdc`）。そのため、外れ値の原因は確かめていない。1 回目の走りの中央値 0.341 ms と、2 回目の中央値 0.415 ms・0.369 ms は、行 PL2 のスパイクの 0.223 ms と同じ桁である。
- 外れ値があっても、UI スレッドで呼ぶ形（2 回目からの中央値 48.1 ms）より短い。

## 示す口（`SHParseDisplayName`・`SHOpenFolderAndSelectItems`・`ILFree`）

| 形 | 呼び出し | UI スレッドが止まった時間 | 呼び出しの時間 |
| --- | --- | --- | --- |
| UI スレッドで呼ぶ | プロセスで 1 回目（2 回） | 758.8 ms、528.3 ms | 同じ |
| UI スレッドで呼ぶ | 2 回目から、新しい窓が開いた 8 回 | 中央値 378.0 ms（313.2〜446.6） | 同じ |
| UI スレッドで呼ぶ | 2 回目から、新しい窓が開かなかった 2 回 | 9.3 ms、9.5 ms | 同じ |
| 呼ぶたびに STA のスレッドを作る | プロセスで 1 回目（2 回） | 3.52 ms、1.01 ms | 1,904.5 ms、420.9 ms |
| 呼ぶたびに STA のスレッドを作る | 2 回目から（10 回） | 中央値 0.663 ms（0.560〜25.259） | 中央値 391.1 ms（306.3〜1,048.7） |

- どの呼び出しも、`SHParseDisplayName` と `SHOpenFolderAndSelectItems` は `S_OK` を返した。
- 新しい窓は、呼び出しの前に無かった、クラスが `CabinetWClass`（エクスプローラのフォルダの窓）のトップレベルの窓として探した（`FindWindowExW`）。窓のプロセスとタイトルは記録していない。
- 24 回のうち 21 回は、呼び出しが戻った時にはもう新しい窓があり（見つけるまで 0.0〜0.6 ms）、`WM_CLOSE` で閉じた。戻ってから閉じ終わるまでは 101〜294 ms だった。下の 4,433 ms 後の 1 個と合わせて、閉じた窓は 22 個である。
- 最初のプロセス（ui）の 1 回目だけは、新しい窓が見つかったのが戻ってから 4,433 ms 後で、それを閉じた（閉じ終わったのは 4,465 ms 後）。その次の 2 回（2 回目と 3 回目）は 9.3 ms と 9.5 ms で戻り、10 秒待っても新しいトップレベルの窓は現れなかった。この 3 回の振る舞いの理由は確かめていない。確かめるには、さらにオーナーの画面にエクスプローラの窓を開く必要があるためである。この機械では、オーナーのエクスプローラの窓（タブを 8 つ持つ）が測る前から開いていた。エクスプローラが既存の窓にタブとして開いたのか、4,433 ms 後の窓がスパイクの開いた物だったのかは、記録していない（下の「確かめていないこと」）。
- UI スレッドで呼ぶと、新しい窓が開いた呼び出しは 1 回ごとに 300 ms を超えて止まる。

## 無いパスを示す

一時のフォルダの無いファイルを示すと、`SHParseDisplayName` が `0x80070002`（`HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND)`）を返した。UI スレッドで、プロセスで最初の呼び出しとして 11.9 ms かかった。`SHOpenFolderAndSelectItems` には進まず、窓は出なかった。設計の「選べなかった時」（問い 8）の `false` の道である。

## 関連付けの無いファイルを開く

関連付けの無い拡張子（`.xylempl3noassoc7f3a`）について `AssocQueryStringW`（`ASSOCSTR_COMMAND`）を呼ぶと、`C:\WINDOWS\system32\OpenWith.exe "%1"` が返った。Windows は、扱い手の無い種類を、「このファイルを開く方法を選んでください」の窓（`OpenWith.exe`）に回す。

オーナーの画面に窓を残さないため、次の形で確かめた。

- スパイクのプロセスを、見せない別のデスクトップ（`CreateDesktopW` で作った `WinSta0\XylemPl3Spike`）の上で起こした。
- 別のスレッドが 1 ms ごとにプロセスの一覧を読み、新しい `OpenWith.exe` を見つけたら、すぐに終わらせた。

結果は次のとおりである。

| 動詞 | `OpenWith.exe` が現れた時 | 親のプロセス | 終わらせた時 | 終わらせる前に見える窓 | `ShellExecuteExW` |
| --- | --- | --- | --- | --- | --- |
| `NULL` | 呼んでから 121.5 ms | `svchost` | 140.4 ms | 無し | 30,212 ms 後に FALSE、`hInstApp` 5、`GetLastError` 0x80080005 |
| `open` | 116.4 ms | `svchost` | 132.6 ms | 無し | 133.5 ms 後に FALSE、`hInstApp` 5、`GetLastError` 0x80080005 |

- `OpenWith.exe` の親は `svchost`（COM のサーバーを起こすサービス）で、スパイクのプロセスの子ではない。そのため、見せないデスクトップでは囲えず、オーナーのデスクトップに起きる。窓を作る前に終わらせたので、画面には何も出なかった。
- FALSE と 0x80080005（`CO_E_SERVER_EXEC_FAILURE`、「Server execution failed」）は、スパイクが COM のサーバー（`OpenWith.exe`）を起動の途中で終わらせた後に返った。`OpenWith.exe` を残した時の戻り値は、この方法では分からない。行 PL2 のスパイクでは、登録の無いスキームの URI で同じ「アプリの選択」の窓が出て、`ShellExecuteExW` は TRUE（`hInstApp` 42）を返し、窓はオーナーの画面に約 1 分残った。Avalonia 12.1.4 の `BclLauncher.LaunchFileAsync` のコメントは「This Process based implementation doesn't handle the case, when there is no app to handle link. It will still return true in this case.」（`src/Avalonia.Base/Platform/Storage/FileIO/BclLauncher.cs` 22〜25 行目）と書く。窓を残して戻り値を読む走りは、窓がオーナーの画面に出るので、このスパイクでは走らせていない。
- 1 回目（動詞 `NULL`）は 30,212 ms、2 回目（`open`）は 133.5 ms で戻った。この差の理由は確かめていない。どちらも、サーバーを終わらせなければ通らない道で、製品の道の時間ではない。

## 確かめていないこと

- 関連付けの無いファイルを開いて、`OpenWith.exe` の窓を残した時の `ShellExecuteExW` の戻り値。
- 示す口の、最初のプロセスの 1 回目から 3 回目の振る舞い（上の「示す口」）。
- 開く先のアプリが起動済みかどうかの差は測っていない。扱い手は、どの呼び出しでも新しく起きた `rundll32` のプロセスである。
- 関連付けの無いファイルを動詞 `NULL` で開いた時、`ShellExecuteExW` が戻るまで 30,212 ms かかった理由（動詞 `open` では 133.5 ms。上の「関連付けの無いファイル」）。
- スレッドを作る形の、2 回目からの外れ値（最大 66.451 ms と 216.436 ms）の理由。CPU の負荷を記録していなかった（上の「スレッドを作る時間の外れ値」）。

## 再現

```powershell
# 1. 使い捨てのプロジェクト（TerraFX.Interop.Windows 10.0.28000、PublishAot、AllowUnsafeBlocks）を NativeAOT で発行する
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish -c Release -r win-x64 -o out

# 2. 拡張子を HKCU に登録する（測った後に消す）
New-Item -Force HKCU:\Software\Classes\.xylempl3spike -Value XylemPl3Spike.File
New-Item -Force HKCU:\Software\Classes\XylemPl3Spike.File\shell\open\command -Value '"C:\Windows\System32\rundll32.exe" kernel32.dll,GetCurrentProcessId'

# 3. 形ごとに 1 つのプロセスで、1 回目の後に N 回呼ぶ（ui か sta）
out\pl3spike.exe open ui <file>.xylempl3spike 20
out\pl3spike.exe open sta <file>.xylempl3spike 20
out\pl3spike.exe reveal ui <file> 5
out\pl3spike.exe reveal sta <file> 5
out\pl3spike.exe missing <no-such-file>
out\pl3spike.exe desk noassoc <file>.xylempl3noassoc7f3a null

# 4. 外れ値の対照。固定しない走りは、環境変数 PL3_NOPIN=1 を置いて起こす
out\pl3spike.exe open sta <file>.xylempl3spike 40
```

3 と 4 の走りは、主の作業木の `.dev/gate-exclusive.sh` の下で（ほかのビルドもゲートも走らせずに）走らせる。測る作業木の中から `bash <main>/.dev/gate-exclusive.sh <worktree> <purpose> -- timeout <s> <コマンド>` の形で呼ぶ（`.cursor/rules/workflow.mdc`「Rows side by side」）。

## スパイクのソース

上の数を測った使い捨てのプログラムである（設計の PR #1098 のレビューで、再現の手順が作り直せないと指摘を受けて、ここに残した）。`Program.cs` は測った時の物そのままで、`pl3spike.csproj` は消えていたので、手順 1 の決まり（TerraFX.Interop.Windows 10.0.28000、`PublishAot`、`AllowUnsafeBlocks`）で書き直し、ビルドが通ることを確かめた。示す口（`reveal`）と関連付けの無いファイル（`noassoc`）は、オーナーの画面にエクスプローラの窓か「このファイルを開く方法を選んでください」の窓を出しうる。走らせる前に、画面を使う人に断る。

`pl3spike.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <PublishAot>true</PublishAot>
    <AssemblyName>pl3spike</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="TerraFX.Interop.Windows" Version="10.0.28000" />
  </ItemGroup>
</Project>
```

`Program.cs`:

```csharp
using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

// Scratch spike for row PL3 (Issue #1093, Q7). Not product code.
internal static unsafe class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args[0] != "desk" && Environment.GetEnvironmentVariable("PL3_OUT") is { } outFile)
        {
            var w = new StreamWriter(outFile, append: true) { AutoFlush = true };
            Console.SetOut(w);
        }
        var p = Process.GetCurrentProcess();
        if (Environment.GetEnvironmentVariable("PL3_NOPIN") is null)
        {
            p.ProcessorAffinity = 4;
            p.PriorityClass = ProcessPriorityClass.High;
        }
        int hr = OleInitialize(null);
        Console.WriteLine($"ole_init=0x{hr:X8} apartment={Thread.CurrentThread.GetApartmentState()} jit={System.Runtime.JitInfo.GetCompiledMethodCount() > 0}");
        _ = Stopwatch.Frequency;
        switch (args[0])
        {
            case "open":
                Loop(args[1], int.Parse(args[3]), () => Open(args[2], null, waitHandler: true));
                break;
            case "reveal":
                Loop(args[1], int.Parse(args[3]), () => Reveal(args[2]), closeExplorer: true);
                break;
            case "noassoc":
                NoAssoc(args[1], args[2] == "null" ? null : args[2]);
                break;
            case "missing":
                Missing(args[1]);
                break;
            case "assoc":
                Console.WriteLine($"assoc {args[1]} -> {Assoc(args[1])}");
                break;
            case "desk":
                return Desk(args[1..]);
        }
        return 0;
    }

    private static string Assoc(string ext)
    {
        char* buf = stackalloc char[1024];
        uint len = 1024;
        fixed (char* e = ext)
        {
            int hr = AssocQueryStringW(0, ASSOCSTR.ASSOCSTR_COMMAND, e, null, buf, &len);
            return hr < 0 ? $"hr=0x{hr:X8}" : new string(buf);
        }
    }

    // Runs one first call and n more, on the UI thread or on a new STA thread for each.
    private static void Loop(string form, int n, Func<string> call, bool closeExplorer = false)
    {
        for (int i = 0; i <= n; i++)
        {
            var before = closeExplorer ? Explorers() : [];
            double blocked, callMs;
            string result;
            string startInfo = "";
            if (form == "ui")
            {
                long t0 = Stopwatch.GetTimestamp();
                result = call();
                blocked = Ms(t0);
                callMs = blocked;
            }
            else
            {
                string r = "";
                double c = 0;
                long began = 0;
                using var done = new ManualResetEventSlim();
                long t0 = Stopwatch.GetTimestamp();
                var thread = new Thread(() =>
                {
                    long s = Stopwatch.GetTimestamp();
                    Volatile.Write(ref began, s);
                    r = call();
                    c = Ms(s);
                    done.Set();
                }) { IsBackground = true };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                long ret = Stopwatch.GetTimestamp();
                blocked = Ms(t0);
                long b = Volatile.Read(ref began);
                startInfo = b != 0 && b < ret ? ";began_before_return=1" : ";began_before_return=0";
                done.Wait();
                thread.Join();
                result = r;
                callMs = c;
            }
            string extra = closeExplorer ? CloseNewExplorer(before) : "";
            Console.WriteLine($"{form},{i},{blocked:F3},{callMs:F3},{result}{startInfo}{extra}");
            Thread.Sleep(300);
        }
    }

    private static double Ms(long t0) => Stopwatch.GetElapsedTime(t0).TotalMilliseconds;

    private static string Open(string file, string? verb, bool waitHandler)
    {
        fixed (char* f = file)
        fixed (char* v = verb)
        {
            var info = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = SEE.SEE_MASK_NOASYNC | SEE.SEE_MASK_FLAG_NO_UI | SEE.SEE_MASK_NOCLOSEPROCESS,
                lpVerb = verb is null ? null : v,
                lpFile = f,
                nShow = SW.SW_SHOWNORMAL,
            };
            BOOL ok = ShellExecuteExW(&info);
            uint gle = GetLastError();
            string proc = "none";
            if (info.hProcess != HANDLE.NULL)
            {
                uint pid = GetProcessId(info.hProcess);
                proc = $"pid{pid}:{NameOf(pid)}";
                if (waitHandler)
                {
                    WaitForSingleObject(info.hProcess, 10_000);
                }
                CloseHandle(info.hProcess);
            }
            return $"ok={(ok != BOOL.FALSE ? 1 : 0)};hInstApp={(nint)info.hInstApp};gle={gle};proc={proc}";
        }
    }

    private static string Reveal(string path)
    {
        ITEMIDLIST* pidl = null;
        int hr;
        fixed (char* p = path)
        {
            hr = SHParseDisplayName(p, null, &pidl, 0, null);
        }
        if (hr < 0)
        {
            return $"parse=0x{hr:X8}";
        }
        int hr2 = SHOpenFolderAndSelectItems(pidl, 0, null, 0);
        ILFree(pidl);
        return $"parse=0x{hr:X8};open=0x{hr2:X8}";
    }

    private static void Missing(string path)
    {
        long t0 = Stopwatch.GetTimestamp();
        string r = Reveal(path);
        Console.WriteLine($"missing {path}: {r} in {Ms(t0):F3} ms");
    }

    private static HashSet<nint> Explorers()
    {
        var set = new HashSet<nint>();
        HWND w = HWND.NULL;
        fixed (char* cls = "CabinetWClass")
        {
            while ((w = FindWindowExW(HWND.NULL, w, cls, null)) != HWND.NULL)
            {
                set.Add((nint)w);
            }
        }
        return set;
    }

    // Finds the Explorer window the call opened and closes it at once.
    private static string CloseNewExplorer(HashSet<nint> before)
    {
        long t0 = Stopwatch.GetTimestamp();
        while (Ms(t0) < 10_000)
        {
            foreach (var w in Explorers())
            {
                if (!before.Contains(w))
                {
                    double found = Ms(t0);
                    PostMessageW((HWND)w, WM.WM_CLOSE, 0, 0);
                    while (IsWindow((HWND)w) != BOOL.FALSE && Ms(t0) < 15_000)
                    {
                        Thread.Sleep(5);
                    }
                    return $",found_after={found:F1},closed={(IsWindow((HWND)w) == BOOL.FALSE ? 1 : 0)},closed_after={Ms(t0):F1}";
                }
            }
            Thread.Sleep(2);
        }
        return ",found_after=none";
    }

    private static string NameOf(uint pid)
    {
        try
        {
            return Process.GetProcessById((int)pid).ProcessName;
        }
        catch (ArgumentException)
        {
            return "exited";
        }
    }

    private static uint ParentOf(uint pid)
    {
        HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        var e = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
        uint parent = 0;
        if (Process32FirstW(snap, &e) != BOOL.FALSE)
        {
            do
            {
                if (e.th32ProcessID == pid)
                {
                    parent = e.th32ParentProcessID;
                    break;
                }
            } while (Process32NextW(snap, &e) != BOOL.FALSE);
        }
        CloseHandle(snap);
        return parent;
    }

    private static bool HasVisibleWindow(uint pid)
    {
        HWND w = HWND.NULL;
        while ((w = FindWindowExW(HWND.NULL, w, null, null)) != HWND.NULL)
        {
            uint owner;
            GetWindowThreadProcessId(w, &owner);
            if (owner == pid && IsWindowVisible(w) != BOOL.FALSE)
            {
                return true;
            }
        }
        return false;
    }

    // Opens a file whose extension has no association; a watcher kills every OpenWith.exe that starts meanwhile, at once.
    private static void NoAssoc(string file, string? verb)
    {
        Console.WriteLine($"assoc {Path.GetExtension(file)} -> {Assoc(Path.GetExtension(file))}");
        var old = Process.GetProcessesByName("OpenWith").Select(x => x.Id).ToHashSet();
        var seen = new List<string>();
        bool stop = false;
        bool returned = false;
        var pending = new List<Process>();
        long t0 = Stopwatch.GetTimestamp();
        var watcher = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                foreach (var pr in Process.GetProcessesByName("OpenWith"))
                {
                    if (old.Add(pr.Id))
                    {
                        seen.Add($"OpenWith pid={pr.Id} parent={ParentOf((uint)pr.Id)} seen_at={Ms(t0):F1}ms");
                        pending.Add(pr);
                    }
                }
                if (Volatile.Read(ref returned) || Ms(t0) > 3000)
                {
                    foreach (var pr in pending)
                    {
                        double at = Ms(t0);
                        uint parent = ParentOf((uint)pr.Id);
                        bool visible = HasVisibleWindow((uint)pr.Id);
                        try
                        {
                            pr.Kill();
                        }
                        catch (Exception ex)
                        {
                            seen.Add("kill failed " + ex.GetType().Name);
                        }
                        seen.Add($"OpenWith pid={pr.Id} parent={parent}:{NameOf(parent)} visible_window_before_kill={visible} killed_at={Ms(t0):F1}ms");
                    }
                    pending.Clear();
                }
                Thread.Sleep(1);
            }
        }) { IsBackground = true };
        watcher.Priority = ThreadPriority.Highest;
        watcher.Start();
        string r = Open(file, verb, waitHandler: false);
        double callMs = Ms(t0);
        Volatile.Write(ref returned, true);
        Thread.Sleep(5000);
        Volatile.Write(ref stop, true);
        watcher.Join();
        Console.WriteLine($"noassoc verb={verb ?? "NULL"} self={Environment.ProcessId} call={callMs:F1}ms {r}");
        foreach (var s in seen)
        {
            Console.WriteLine("  " + s);
        }
        if (seen.Count == 0)
        {
            Console.WriteLine("  no OpenWith.exe started within 5 s");
        }
    }

    // Runs this exe with the rest of the arguments on a desktop of its own, which is never shown.
    private static int Desk(string[] rest)
    {
        HDESK desk;
        fixed (char* name = "XylemPl3Spike")
        {
            desk = CreateDesktopW(name, null, null, 0, (uint)GENERIC_ALL, null);
        }
        if (desk == HDESK.NULL)
        {
            Console.WriteLine($"CreateDesktop failed {GetLastError()}");
            return 1;
        }
        string cmd = "\"" + Environment.ProcessPath + "\" " + string.Join(' ', rest.Select(a => "\"" + a + "\""));
        var si = new STARTUPINFOW { cb = (uint)sizeof(STARTUPINFOW) };
        PROCESS_INFORMATION pi;
        int code;
        fixed (char* d = "WinSta0\\XylemPl3Spike")
        fixed (char* c = cmd)
        {
            si.lpDesktop = d;
            if (CreateProcessW(null, c, null, null, BOOL.TRUE, 0, null, null, &si, &pi) == BOOL.FALSE)
            {
                Console.WriteLine($"CreateProcess failed {GetLastError()}");
                return 1;
            }
        }
        Console.WriteLine($"child pid={pi.dwProcessId} on desktop WinSta0\\XylemPl3Spike");
        WaitForSingleObject(pi.hProcess, 60_000);
        uint ec;
        GetExitCodeProcess(pi.hProcess, &ec);
        code = (int)ec;
        CloseHandle(pi.hProcess);
        CloseHandle(pi.hThread);
        CloseDesktop(desk);
        return code;
    }
}
```
