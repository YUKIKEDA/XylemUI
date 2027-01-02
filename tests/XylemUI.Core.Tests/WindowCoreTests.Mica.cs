using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// Row TB1's fourth implementation PR (design §6.0.2, "Mica の描き方", "色" and "テーマに知らせる"): a window that shows Mica makes
// the core clear behind the tree with transparency, and the surface the root provides tells the tree so before the root function
// runs.
public sealed partial class WindowCoreTests
{
    /// <summary>
    /// The core reads <see cref="IPlatformWindow.UsesMica"/> when it connects: a Mica window's frames clear with transparency in
    /// place of the background, and the surface reports Mica to the root function; a window without it keeps the background.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The cases: a fake window that reports Mica, and one that does not; a gray background.
    ///
    /// Steps:
    /// - Connect a core to the window with the gray background; mount a root function that reads
    ///   <see cref="WindowSurface.UsesMica"/> of <see cref="WindowSurface.Current"/>; read the frames' clear color and the core's
    ///   surface; dispose the root and read the surface again.
    ///
    /// Expected:
    /// - With Mica: the clear color is (0, 0, 0, 0), and the root function, the surface, and the surface after the root is
    ///   disposed read true.
    /// - Without: the clear color is gray, and all three read false.
    /// </remarks>
    /// <param name="mica">Whether the window reports Mica.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Connect_AMicaWindow_ClearsWithTransparency_AndTellsTheSurface(bool mica) =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var core = new WindowCore(new UiTree(), new FakeSettings(), null, null, null, null);
            var window = new FakeWindow { UsesMica = mica };
            core.Connect(window, atlas, Gray);
            bool? seenByRoot = null;
            core.Mount(
                () =>
                {
                    seenByRoot = WindowSurface.Current.Use().UsesMica;
                    return Box().Width(10).Height(10);
                },
                null,
                default,
                "Mica",
                new Size(100, 100),
                1
            );
            Color clear = core.Frames.ClearColor;
            bool surface = core.Surface.UsesMica;
            core.DisposeRoot();

            Assert.Equal(mica ? default : Gray, clear);
            Assert.Equal(((bool?)mica, mica, mica), (seenByRoot, surface, core.Surface.UsesMica));
        });
}
