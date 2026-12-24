namespace XylemUI.Tests;

// The depth of the synchronous render path's guard (design §2.11.1, Issue #1166).
[Collection(UiThreadGroup.Name)]
public sealed class SynchronousRenderGuardTests(UiThreadFixture ui)
{
    /// <summary>
    /// Ending a scope that <see cref="SynchronousRenderGuard.Enter"/> did not give (the default one) breaks the invariant, and
    /// the depth stays as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Debug build (release builds end the process instead). No synchronous render path runs.
    ///
    /// Steps:
    /// - Dispose a default scope; enter a path and end it.
    ///
    /// Expected:
    /// - The dispose throws <see cref="InvariantViolationException"/>; no path is active after it. The path that was entered is
    ///   active until it ends.
    /// </remarks>
    [Fact]
    public void DefaultScope_Ended_FailsTheInvariant_AndKeepsTheDepth() =>
        ui.Invoke(() =>
        {
            RequireDebugBuild();

            Assert.Throws<InvariantViolationException>(() => default(SynchronousRenderGuard.Scope).Dispose());

            Assert.False(SynchronousRenderGuard.IsActive);
            SynchronousRenderGuard.Scope path = SynchronousRenderGuard.Enter();
            Assert.True(SynchronousRenderGuard.IsActive);
            path.Dispose();
            Assert.False(SynchronousRenderGuard.IsActive);
        });

    private static void RequireDebugBuild()
    {
#if !DEBUG
        Assert.Skip("Invariant.Fail ends the process in release builds; this check runs in the Debug configuration.");
#endif
    }
}
