# XylemUI

A native desktop GUI framework for C# and .NET 10. Apps are written in plain C#, drawn on the GPU by XylemUI's own renderer, and published with NativeAOT as a single executable that needs no installed .NET runtime.

> [!WARNING]
> **Work in progress.** XylemUI runs on Windows 11 only for now; Linux and macOS are planned. The public API still changes without notice, and nothing is on NuGet yet. Do not use it in production.

![A week in the schedule control, in the Fluent light theme](tests/XylemUI.Theme.Fluent.Tests/Goldens/fluent-schedule-light.png)

## What it looks like in code

```csharp
using XylemUI;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

internal static class Program
{
    [STAThread]
    private static int Main() => XylemApp.Run(Counter, new WindowOptions("Counter", 320, 200));

    private static Element Counter()
    {
        var count = Signal.Create(0);

        return Column(
            Text((ref text) => text.Write($"clicks: {count.Get()}")),
            Button("+1", () => count.Set(count.Get() + 1)).Padding(8)
        );
    }
}
```

There is no XAML and no virtual tree to compare. A signal knows what reads it, so a click here updates that one text. The full version is [`samples/Counter`](samples/Counter).

## Features

These work on Windows today:

- **Fine-grained reactivity:** signals, computed values, and effects update only what depends on them.
- **Layout:** block, flexbox, and grid with subgrid, after the CSS rules, recomputed incrementally. Lists and tables build only the rows in view.
- **Rendering:** a Direct3D 11 renderer of its own, with no Skia and no web engine. Drawing an unchanged frame is meant to allocate nothing, and tests check it.
- **Text:** shaping with HarfBuzz, DirectWrite glyphs, IME input, selection, and editing.
- **Controls:** unstyled controls in `XylemUI.Primitives`, and a Fluent 2 theme for them in light, dark, and high contrast. They include buttons, fields, pickers, menus, dialogs, tabs, navigation, trees, a data grid, a schedule, a command palette, and a Markdown view.
- **Accessibility:** UI Automation through AccessKit. CI runs samples under the NVDA screen reader.
- **Localization:** typed messages from ARB files, and CLDR plurals, numbers, and dates.
- **Testing:** apps run headless on a virtual clock, without a window, and their frames can be compared with pictures.

| Chat sample | Command palette |
| --- | --- |
| ![The chat sample](tests/XylemUI.Theme.Fluent.Tests/Goldens/chat-sample-light.png) | ![The command palette](tests/XylemUI.Theme.Fluent.Tests/Goldens/fluent-command-palette-light.png) |

Still in work: right-to-left layout, docking, rich text editing, and web pages inside a window. [The roadmap](docs/roadmap.md) (Japanese) has the state of every part.

## Try it

You need:

- Windows 11
- The .NET 10 SDK
- PowerShell 7
- Visual Studio's "Desktop development with C++" workload, and CMake, for the native libraries

```powershell
git clone https://github.com/YUKIKEDA/XylemUI.git
cd XylemUI
./vendor/build.ps1
dotnet run --project samples/XylemUI.Gallery
```

`vendor/build.ps1` downloads the pinned sources of the native libraries and a compiler for one of them (about 1 GB in all) and builds them, so the first run takes a while. The Gallery shows the controls with their source code. [`samples/`](samples) has smaller apps, one for each subject.

To publish an app as a single native executable:

```powershell
dotnet publish samples/XylemUI.Gallery -c Release -r win-x64
```

## Repository

| Folder | Content |
| --- | --- |
| [`src/`](src) | The framework: core, text, imaging, renderer, platform, controls, theme, developer tools, analyzers |
| [`samples/`](samples) | The Gallery and the sample apps |
| [`tests/`](tests) | Unit, headless, picture, window, and screen reader tests |
| [`benchmarks/`](benchmarks) | Measured scenes, and the same app in other frameworks |
| [`docs/`](docs) | Design, decisions, roadmap, and measurement records |

The design documents are in Japanese: start at [`docs/design.ja.md`](docs/design.ja.md).

## Contributing

[`CONTRIBUTING.md`](CONTRIBUTING.md) describes the workflow. Every change starts from an Issue.

## License

[MIT](LICENSE). Parts taken from other projects, such as Fluent UI, CLDR, and Markdig, keep their own licenses, in the `LICENSE-*.txt` files beside the code that uses them.
