using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// Row WV1's first PR (design §5.0.6, "カーソル"): a native view's new cursor reaches the window's input through the render target, which
// places the views.
public sealed partial class WindowCoreTests
{
    /// <summary>
    /// The core gives its window's render target what the native views call when their cursor changes, and that call is the window's
    /// input's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A fake window whose target records what it is given for the native views' cursor.
    ///
    /// Steps:
    /// - Connect a core to the window; set the tree window's <see cref="UiWindow.NativeCursorChanged"/> to a counter, and call what the
    ///   target was given twice.
    ///
    /// Expected:
    /// - The target was given a call at the connection, and each call of it reached the counter.
    /// </remarks>
    [Fact]
    public void Connect_GivesTheTarget_TheWindowsCursorNotice() =>
        ui.Invoke(() =>
        {
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var core = new WindowCore(new UiTree(), new FakeSettings(), null, null, null, null);
            var window = new FakeWindow();
            core.Connect(window, atlas, Gray);
            int told = 0;
            core.UiWindow.NativeCursorChanged = () => told++;

            Action? given = window.Target.NativeCursorChanged;
            given?.Invoke();
            given?.Invoke();

            Assert.NotNull(given);
            Assert.Equal(2, told);
        });
}
