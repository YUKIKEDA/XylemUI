using System.Text;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The characters a headless app gives the menus for the keys (design §7, "名前の無いキー"; §12): the US layout's, without Shift,
// while the app lives.
public sealed class HeadlessKeyCharactersTests
{
    /// <summary>
    /// Each key a menu reads a character for gives the character it types in the US layout without Shift, as
    /// <c>MapVirtualKeyW(MAPVK_VK_TO_CHAR)</c> gives it for the layout <c>00000409</c>; a key that types none there gives the default
    /// rune.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read the character of each key: the eleven OEM keys of the US layout and the 102nd key; and <see cref="Key.Oem8"/>,
    ///   <see cref="Key.Separator"/>, and a media key, which type none there.
    ///
    /// Expected:
    /// - The characters Windows gave for the US layout (read with <c>MapVirtualKeyW</c> on Windows 11 26300), and the default rune
    ///   (0) for the last three.
    /// </remarks>
    /// <param name="key">The key.</param>
    /// <param name="character">The character, 0 for none.</param>
    [Theory]
    [InlineData(Key.OemSemicolon, ';')]
    [InlineData(Key.OemPlus, '=')]
    [InlineData(Key.OemComma, ',')]
    [InlineData(Key.OemMinus, '-')]
    [InlineData(Key.OemPeriod, '.')]
    [InlineData(Key.OemQuestion, '/')]
    [InlineData(Key.OemTilde, '`')]
    [InlineData(Key.OemOpenBrackets, '[')]
    [InlineData(Key.OemPipe, '\\')]
    [InlineData(Key.OemCloseBrackets, ']')]
    [InlineData(Key.OemQuotes, '\'')]
    [InlineData(Key.OemBackslash, '\\')]
    [InlineData(Key.Oem8, '\0')]
    [InlineData(Key.Separator, '\0')]
    [InlineData(Key.VolumeMute, '\0')]
    public void Of_IsTheUsLayoutsCharacter(Key key, char character) =>
        Assert.Equal(character == '\0' ? default : new Rune(character), HeadlessKeyCharacters.Of(key));

    /// <summary>
    /// A headless app gives the menus the US layout's characters while it lives, and puts back the source it replaced when it is
    /// disposed, and when its root function throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source set before that gives '#' for every key.
    ///
    /// Steps:
    /// - Start an app whose root function reads the character of <see cref="Key.OemComma"/>; read it after the app is disposed.
    ///   Start an app whose root wrapper throws; read it after. (A root function that throws no longer fails the start: it is
    ///   reported and shows the error node, design §2.2.2.)
    ///
    /// Expected:
    /// - ',' in the root function; '#' after the app is disposed, and '#' after the app whose root wrapper threw.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeadlessApp_GivesTheUsCharacters_AndPutsBackTheSourceBefore()
    {
        Rune hash = new('#');
        Func<Key, Rune>? outer = KeyCharacters.Use(_ => hash);
        try
        {
            Rune inRoot = default;
            await using (
                HeadlessApp app = await HeadlessApp.StartAsync(() =>
                {
                    inRoot = KeyCharacters.Of(Key.OemComma);
                    return Box();
                })
            )
            {
                Assert.Equal(new Rune(','), KeyCharacters.Of(Key.OemComma));
            }

            Rune afterDisposal = KeyCharacters.Of(Key.OemComma);
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                HeadlessApp.StartAsync(() => Box(), new HeadlessOptions { RootWrapper = _ => throw new InvalidOperationException("root wrapper") })
            );
            Rune afterThrow = KeyCharacters.Of(Key.OemComma);

            Assert.Equal(new Rune(','), inRoot);
            Assert.Equal(hash, afterDisposal);
            Assert.Equal(hash, afterThrow);
        }
        finally
        {
            _ = KeyCharacters.Use(outer);
        }
    }

    /// <summary>
    /// A headless app puts back what it set on the thread also when a cleanup of its root throws while it is disposed: the source
    /// of the keys' characters it replaced, and the scope tracker's switch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source set before that gives '#' for every key; the scope tracker off.
    ///
    /// Steps:
    /// - Start an app whose root function registers a cleanup that throws; dispose the app; read the character of
    ///   <see cref="Key.OemComma"/> and the tracker's switch.
    ///
    /// Expected:
    /// - The disposal throws; the character is '#', and the tracker is off again (the app turns it on while it lives).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeadlessApp_ACleanupThrowsWhenItIsDisposed_PutsBackWhatItSet()
    {
        Rune hash = new('#');
        Func<Key, Rune>? outer = KeyCharacters.Use(_ => hash);
        bool tracking = ScopeTracker.IsEnabled;
        ScopeTracker.IsEnabled = false;
        try
        {
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                Scope.OnCleanup(() => throw new InvalidOperationException("cleanup"));
                return Box();
            });

            _ = await Assert.ThrowsAnyAsync<Exception>(async () => await app.DisposeAsync());

            Assert.Equal(hash, KeyCharacters.Of(Key.OemComma));
            Assert.False(ScopeTracker.IsEnabled);
        }
        finally
        {
            _ = KeyCharacters.Use(outer);
            ScopeTracker.IsEnabled = tracking;
        }
    }
}
