using System.Diagnostics;
using System.Numerics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using XylemUI.Primitives;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent icons (design §5.0.4, "Icons", row IC1): the glyphs this project's IL reads are kept by XylemUI.Theme.Fluent.targets and
// written into this assembly, registered at the first glyph read, drawn as text of their size in the color of the text, and left out
// of the accessibility tree unless labeled. The fonts are Fluent UI System Icons 1.1.344 (vendor/versions.lock): 500 units per em,
// an ascent of 500 and a descent of 0, so a glyph's line is as high as its size; "add_24_regular" is U+F10A, a plus whose strokes
// cross at the middle of the em.
public sealed class FluentIconsTests
{
    private const int HomeRegular24 = 0xF481;
    private static readonly Color Red = Color.FromRgb(0xFF0000);

    /// <summary>
    /// The build keeps the glyphs this assembly reads, and not the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tests' UI thread, where a glyph is read. This assembly reads <c>FluentIcons.Add24Regular</c> and
    ///   <c>FluentIcons.Delete24Filled</c>, and never reads home_24_regular.
    ///
    /// Steps:
    /// - Open the two fonts kept in this assembly.
    ///
    /// Expected:
    /// - The Regular font has the glyph of Add24Regular and not that of home_24_regular (U+F481); the Filled font has the glyph of
    ///   Delete24Filled; each font is far smaller than the whole one (under 20 KB, of 2.8 and 2.5 MB).
    /// </remarks>
    [UiFact]
    public void KeptFonts_HoldTheGlyphsThisAssemblyReads()
    {
        using var regular = new Font(Resource("XylemUI.Icons.Regular.ttf"));
        using var filled = new Font(Resource("XylemUI.Icons.Filled.ttf"));

        Assert.True(regular.HasGlyph(FluentIcons.Add24Regular.CodePoint));
        Assert.False(regular.HasGlyph(HomeRegular24));
        Assert.True(filled.HasGlyph(FluentIcons.Delete24Filled.CodePoint));
        Assert.InRange(regular.Data.Length, 1, 20_000);
        Assert.InRange(filled.Data.Length, 1, 20_000);
    }

    /// <summary>
    /// The first glyph read registers its font, under the family the glyph names, with the code point and size of its name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tests' UI thread.
    ///
    /// Steps:
    /// - Read <c>FluentIcons.Add24Regular</c> and <c>FluentIcons.Delete24Filled</c>.
    ///
    /// Expected:
    /// - Their families are "FluentSystemIcons-Regular" and "FluentSystemIcons-Filled", both registered; Add24Regular is U+F10A at
    ///   24.
    /// </remarks>
    [UiFact]
    public void FirstGlyph_RegistersItsFont()
    {
        IconGlyph add = FluentIcons.Add24Regular;
        IconGlyph delete = FluentIcons.Delete24Filled;

        Assert.Equal(("FluentSystemIcons-Regular", 0xF10A, 24f), (add.Family, add.CodePoint, add.Size));
        Assert.Equal("FluentSystemIcons-Filled", delete.Family);
        Assert.True(AppFontSet.HasFamily(add.Family));
        Assert.True(AppFontSet.HasFamily(delete.Family));
    }

    /// <summary>
    /// Registering checks the UI thread, and says how to keep the glyphs when no loaded assembly holds a font.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tests' UI thread is recorded.
    ///
    /// Steps:
    /// - Register the Regular font from a thread of the pool; register a style no assembly holds ("Light") on the UI thread.
    ///
    /// Expected:
    /// - Both throw <see cref="InvalidOperationException"/>; the second names XylemUI.Theme.Fluent.targets.
    /// </remarks>
    [UiFact]
    public void Register_OffTheUiThreadOrWithNoFont_Throws()
    {
        _ = Assert.Throws<InvalidOperationException>(() =>
            Task.Run(() => FluentIconFonts.Register("Regular"), TestContext.Current.CancellationToken).GetAwaiter().GetResult()
        );
        InvalidOperationException missing = Assert.Throws<InvalidOperationException>(() => FluentIconFonts.Register("Light"));
        Assert.Contains("XylemUI.Theme.Fluent.targets", missing.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An icon is a square of the size its glyph was drawn for unless given one, and draws in the color it is given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 200 x 100 on WARP: a column of a row of the icon Add24Regular, and a row of the same icon at 48 in red
    ///   (each in a row of its own, so that neither is stretched to the other's height).
    ///
    /// Steps:
    /// - Read the two icons' boxes; read the pixel at the middle of the second.
    ///
    /// Expected:
    /// - 24 x 24 and 48 x 48: a line as high as the size, not the font's line with its gap; the pixel where the plus's strokes
    ///   cross is red.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Icon_TakesItsGlyphsSize_AndItsColor()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Column(Row(Icon(FluentIcons.Add24Regular).TestId("small")), Row(Icon(FluentIcons.Add24Regular, 48, Red).TestId("large"))),
            new HeadlessOptions
            {
                Width = 200,
                Height = 100,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Rect small = app.Tree.GetRect(app.Find("small").Node);
        Rect large = app.Tree.GetRect(app.Find("large").Node);

        Assert.Equal((24f, 24f), (small.Width, small.Height));
        Assert.Equal((48f, 48f), (large.Width, large.Height));
        Color[] frame = app.Capture(out int width, out _);
        (int x, int y) = app.CenterOf(app.Find("large"));
        Assert.Equal(Red, frame[(y * width) + x]);
    }

    /// <summary>
    /// An icon with no label is left out of the name of the button it is in; one with a label is an image of that name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button holding a row of the icon Add24Regular and the text "Add", and the icon Delete24Filled labeled
    ///   "Delete".
    ///
    /// Steps:
    /// - Read the buttons and the images of the accessibility tree.
    ///
    /// Expected:
    /// - One button, named "Add"; one image, named "Delete".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Icon_WithoutLabelIsExcluded_WithLabelIsAnImage()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Button(Row(Icon(FluentIcons.Add24Regular), Elements.Text("Add")), () => { }), Icon(FluentIcons.Delete24Filled, label: "Delete"))
        );
        _ = app.PumpAndSettle();

        Assert.Equal(["Add"], app.FindByRole(SemanticsRole.Button).Select(b => app.AccessibilityOf(b).Name));
        Assert.Equal(["Delete"], app.FindByRole(SemanticsRole.Image).Select(i => app.AccessibilityOf(i).Name));
    }

    /// <summary>
    /// An icon that matches the direction is drawn mirrored about its middle where the layout runs from right to left, in the same
    /// place, and one that does not match it is drawn as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 240 x 200 on WARP: rows of four icons of 24: Send24Regular, which its font's makers mark as mirrored;
    ///   ChevronRight20Regular with MatchDirection set by the app; the same with 10 of padding at its left alone; and
    ///   ChevronRight20Regular as it is. The rows run from left to right; in the second, each icon's own direction is right to left. In
    ///   the third, the icons are turned left to right by a transform, which the row sets (the padded one in a box).
    /// - Below, two boxes 12 wide that clip a Send24Regular at their left: one of each of the last two kinds.
    ///
    /// Steps:
    /// - Settle and read the pixels of each icon; take the direction of the second row away, settle, and read again.
    ///
    /// Expected:
    /// - In each row the icons are at the same places. In the second row the first three are, pixel by pixel, those of the third row,
    ///   not empty, and differ from those of the first; the last is that of the first. The clipped icons are the same and not empty.
    /// - With the direction gone, the second row is the first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Icon_MatchingTheDirection_IsMirroredWhereItRunsRightToLeft()
    {
        var mirror = Matrix3x2.CreateScale(-1, 1);
        IconGlyph chevron = FluentIcons.ChevronRight20Regular;
        IconGlyph[] glyphs = [FluentIcons.Send24Regular, chevron with { MatchDirection = true }, chevron with { MatchDirection = true }, chevron];
        Assert.Equal([true, true, true, false], glyphs.Select(static glyph => glyph.MatchDirection));
        var second = new List<Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        IconRow("ltr", static (_, icon) => icon),
                        IconRow("rtl", TurnByDirection),
                        IconRow("turned", (at, icon) => at == 3 ? icon : icon.Transform(mirror)),
                        Row(
                                Elements
                                    .Box(Icon(glyphs[0]).Direction(global::XylemUI.Direction.Rtl).FlexShrink(0))
                                    .Width(12)
                                    .Overflow(Overflow.Hidden, Overflow.Hidden)
                                    .TestId("cut"),
                                Elements
                                    .Box(Icon(glyphs[0]).Transform(mirror).FlexShrink(0))
                                    .Width(12)
                                    .Overflow(Overflow.Hidden, Overflow.Hidden)
                                    .TestId("cut-turned")
                            )
                            .Gap(20)
                    )
                    .Gap(10)
                    .Padding(10),
            new HeadlessOptions
            {
                Width = 240,
                Height = 200,
                Renderer = () => new WarpRenderer(),
            }
        );
        _ = app.PumpAndSettle();
        Color[] frame = app.Capture(out int width, out _);

        for (int i = 0; i < glyphs.Length; i++)
        {
            Color[] ltr = Pixels(frame, width, $"ltr{i}");
            Color[] rtl = Pixels(frame, width, $"rtl{i}");
            Color[] turned = Pixels(frame, width, $"turned{i}");
            Assert.Equal(app.Tree.GetRect(app.Find($"ltr{i}").Node).X, app.Tree.GetRect(app.Find($"rtl{i}").Node).X);
            Assert.Equal(turned, rtl);
            Assert.True(rtl.Distinct().Count() > 1);
            Assert.Equal(i == 3, ltr.SequenceEqual(rtl));
        }

        Color[] cut = Pixels(frame, width, "cut");
        Assert.Equal(Pixels(frame, width, "cut-turned"), cut);
        Assert.True(cut.Distinct().Count() > 1);

        foreach (Element icon in second)
        {
            _ = icon.Direction(null);
        }

        _ = app.PumpAndSettle();
        frame = app.Capture(out width, out _);
        for (int i = 0; i < glyphs.Length; i++)
        {
            Assert.Equal(Pixels(frame, width, $"ltr{i}"), Pixels(frame, width, $"rtl{i}"));
        }

        Element TurnByDirection(int at, Element icon)
        {
            second.Add(icon);
            return icon.Direction(global::XylemUI.Direction.Rtl);
        }

        // The padded icon is turned inside a box that has the padding, since a transform turns a node about the middle of its whole box.
        Element IconRow(string name, Func<int, Element, Element> dress)
        {
            var icons = new Element[glyphs.Length];
            for (int i = 0; i < icons.Length; i++)
            {
                Element icon = Icon(glyphs[i], 24);
                if (i == 2)
                {
                    icon = name == "turned" ? Elements.Box(dress(i, icon)).Padding(10, 0, 0, 0) : dress(i, icon.Padding(10, 0, 0, 0));
                }
                else
                {
                    icon = dress(i, icon);
                }

                icons[i] = Elements.Box(icon).TestId($"{name}{i}");
            }

            return Row(icons).Gap(10);
        }

        Color[] Pixels(Color[] source, int stride, string id)
        {
            (int centerX, int centerY) = app.CenterOf(app.Find(id));
            Rect box = app.Tree.GetRect(app.Find(id).Node);
            (int w, int h) = ((int)box.Width, (int)box.Height);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                source.AsSpan(((centerY - (h / 2) + y) * stride) + centerX - (w / 2), w).CopyTo(pixels.AsSpan(y * w));
            }

            return pixels;
        }
    }

    /// <summary>
    /// A locale written from right to left alone mirrors no icon: no locale sets the layout's direction until the second PR of row P03b9
    /// (design §3.5, "途中の段").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two headless apps of 60 x 60 on WARP with a Send24Regular at the middle: one whose only locale is "en", one "ar".
    ///
    /// Steps:
    /// - Settle each and read its frame.
    ///
    /// Expected:
    /// - The two frames are the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Icon_InAnArabicLocale_IsNotMirroredYet()
    {
        Color[] english = await FrameIn(CldrLocales.En);
        Color[] arabic = await FrameIn(CldrLocales.Ar);

        Assert.Equal(english, arabic);

        static async Task<Color[]> FrameIn(LocaleData locale)
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(
                () => Column(Icon(FluentIcons.Send24Regular)).AlignItems(AlignItems.Center).Padding(18),
                new HeadlessOptions
                {
                    Width = 60,
                    Height = 60,
                    SupportedLocales = [locale],
                    Renderer = () => new WarpRenderer(),
                }
            );
            _ = app.PumpAndSettle();
            return app.Capture(out _, out _);
        }
    }

    /// <summary>
    /// The tool writes, from the pinned maps and the list of mirrored icons, the file the repository holds.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The maps of vendor/versions.lock in vendor/out/fluent; the tool this project's build built, which holds MirroredIcons.txt.
    ///
    /// Steps:
    /// - Run <c>FluentIconsTool generate</c> into a file of a temporary folder.
    ///
    /// Expected:
    /// - The file is the same text as src/XylemUI.Theme.Fluent/FluentIcons.g.cs.
    /// </remarks>
    [Fact]
    public void Generate_FromThePinnedMaps_WritesTheCommittedFile()
    {
        string root = RepositoryRoot();
        string directory = Directory.CreateTempSubdirectory("xylemui-icons-").FullName;
        try
        {
            string output = Path.Combine(directory, "FluentIcons.g.cs");

            _ = RunTool(root, "generate", Path.Combine(root, "vendor", "out", "fluent"), output);

            string committed = File.ReadAllText(Path.Combine(root, "src", "XylemUI.Theme.Fluent", "FluentIcons.g.cs")).ReplaceLineEndings("\n");
            Assert.True(committed == File.ReadAllText(output), "FluentIcons.g.cs is not what the tool writes: run FluentIconsTool generate.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// The tool keeps every glyph when asked to, and a second run over the same assembly writes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A copy of this assembly, which holds the kept fonts; the tool this project's build ran.
    ///
    /// Steps:
    /// - Run the tool on the copy with keep all; run it again.
    ///
    /// Expected:
    /// - After the first run the copy holds the whole fonts (as long as the files of vendor/out/fluent); the first run says it wrote
    ///   them, the second that they were already there.
    /// </remarks>
    [Fact]
    public void Tool_KeepAll_WritesTheWholeFonts_Once()
    {
        string root = RepositoryRoot();
        string fluent = Path.Combine(root, "vendor", "out", "fluent");
        string directory = Directory.CreateTempSubdirectory("xylemui-icons-").FullName;
        try
        {
            string copy = Path.Combine(directory, "Copy.dll");
            File.Copy(typeof(FluentIconsTests).Assembly.Location, copy);
            string references = Path.Combine(directory, "references.txt");
            File.WriteAllText(references, string.Empty);

            string first = RunTool(root, "keep", copy, references, fluent, "true");
            string second = RunTool(root, "keep", copy, references, fluent, "true");

            Assert.Contains("written into", first, StringComparison.Ordinal);
            Assert.Contains("already in", second, StringComparison.Ordinal);
            Assert.Equal(
                new FileInfo(Path.Combine(fluent, "FluentSystemIcons-Regular.ttf")).Length,
                ResourceLength(copy, "XylemUI.Icons.Regular.ttf")
            );
            Assert.Equal(new FileInfo(Path.Combine(fluent, "FluentSystemIcons-Filled.ttf")).Length, ResourceLength(copy, "XylemUI.Icons.Filled.ttf"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static byte[] Resource(string name)
    {
        using Stream stream = typeof(FluentIconsTests).Assembly.GetManifestResourceStream(name)!;
        byte[] data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    // The length of an embedded resource of an assembly file, read from its metadata without loading it (ECMA-335, II.24.2.4).
    private static unsafe long ResourceLength(string path, string name)
    {
        using FileStream stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        MetadataReader metadata = pe.GetMetadataReader();
        foreach (ManifestResourceHandle handle in metadata.ManifestResources)
        {
            ManifestResource resource = metadata.GetManifestResource(handle);
            if (metadata.GetString(resource.Name) == name)
            {
                PEMemoryBlock block = pe.GetSectionData(pe.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress + (int)resource.Offset);
                return *(uint*)block.Pointer;
            }
        }

        return -1;
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "XylemUI.slnx")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException("The tests run outside the repository.");
    }

    private static string RunTool(string root, params string[] arguments)
    {
#if DEBUG
        const string Configuration = "Debug";
#else
        const string Configuration = "Release";
#endif
        string tool = Path.Combine(root, "tools", "FluentIconsTool", "bin", Configuration, "net10.0", "FluentIconsTool.dll");

        // The tool writes UTF-8 to a pipe; without the encodings, the output is read in the console's code page.
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add(tool);
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;

        // Reading one stream to its end before the other would block once the tool fills the other pipe.
        Task<string> error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        output += error.GetAwaiter().GetResult();
        Assert.True(process.ExitCode == 0, output);
        return output;
    }
}
