namespace XylemUI.Tests;

// The app's root scope (row MW1, design §6.0.1, "Scope の持ち主とアプリの根"): it has no parent, the windows' roots are under it, and
// the app that runs is put back when one ends.
[Collection(UiThreadGroup.Name)]
public sealed class AppCoreTests(UiThreadFixture ui)
{
    /// <summary>
    /// The root scope of an app has no parent, also when the app is made inside another scope, and a reader of a context in it gets
    /// the default, as in a window's root before row MW1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scope that provides a value of a context.
    ///
    /// Steps:
    /// - Make an app inside the scope. In the app's root scope, read the context. Dispose the outer scope, then the app.
    ///
    /// Expected:
    /// - The app's root scope has no parent. The context gives its default, not the outer scope's value.
    /// - The app's root scope is alive after the outer scope is disposed, and not after the app is.
    /// </remarks>
    [Fact]
    public void RootScope_HasNoParent_WhereverTheAppIsMade() =>
        ui.Invoke(() =>
        {
            var key = new Context<string>("default");
            AppCore app = null!;
            string? read = null;
            ScopeHandle outer = Scope.Create(() => _ = key.Provide("outer", () =>
                {
                    app = new AppCore("AppCoreTests");
                    _ = Scope.Run(app.RootScope, () => read = key.Use());
                    return default;
                }));
            bool parentless = Scope.Get(app.RootScope.Value).Parent.IsNone;
            Scope.Dispose(outer);
            bool aliveAfterOuter = Scope.IsAlive(app.RootScope);
            app.Dispose();

            Assert.True(parentless);
            Assert.Equal("default", read);
            Assert.True(aliveAfterOuter);
            Assert.False(Scope.IsAlive(app.RootScope));
        });

    /// <summary>
    /// An app is the current one while it lives, and ending it puts back the one before that still lives.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No app is current.
    ///
    /// Steps:
    /// - Make an app and one inside it; dispose the inner one, then the outer one, twice.
    /// - Make two again; dispose the outer one first, then the inner one.
    ///
    /// Expected:
    /// - The current app is the one made last, then the outer one, then none; the second disposal changes nothing.
    /// - After the outer one ended first, the inner one stays current; then there is none.
    /// </remarks>
    [Fact]
    public void Current_IsPutBack_WhenTheAppEnds() =>
        ui.Invoke(() =>
        {
            Assert.Null(AppCore.Current);
            var outer = new AppCore("outer");
            var inner = new AppCore("inner");
            AppCore? both = AppCore.Current;
            inner.Dispose();
            AppCore? afterInner = AppCore.Current;
            outer.Dispose();
            outer.Dispose();
            AppCore? afterBoth = AppCore.Current;

            var first = new AppCore("first");
            var second = new AppCore("second");
            first.Dispose();
            AppCore? afterFirst = AppCore.Current;
            second.Dispose();

            Assert.Same(inner, both);
            Assert.Same(outer, afterInner);
            Assert.Null(afterBoth);
            Assert.Same(second, afterFirst);
            Assert.Null(AppCore.Current);
        });
}
