using System.Text;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Testing.Tests;

// The characters a headless app gives the menus for the keys (design §7, "名前の無いキー"; §12): the US layout's, without Shift,
// while the app lives.
public sealed class HeadlessKeyCharactersTests
{
    /// <summary>
    /// Each key gives the character it types in the US layout without Shift, as <c>MapVirtualKeyW(MAPVK_VK_TO_CHAR)</c> gives it
    /// for the layout <c>00000409</c>; a key that types none there gives the default rune.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read the character of each key: the first and last letter, digit, and number pad digit; the space bar; the number pad's
    ///   five operators; the eleven OEM keys of the US layout and the 102nd key; and Enter, Tab, <see cref="Key.Oem8"/>,
    ///   <see cref="Key.Separator"/>, and a media key, which type none there.
    ///
    /// Expected:
    /// - The characters Windows gave for the US layout (read with <c>MapVirtualKeyW</c> on Windows 11 26300), and the default rune
    ///   (0) for the last five.
    /// </remarks>
    /// <param name="key">The key.</param>
    /// <param name="character">The character, 0 for none.</param>
    [Theory]
    [InlineData(Key.A, 'A')]
    [InlineData(Key.Z, 'Z')]
    [InlineData(Key.D0, '0')]
    [InlineData(Key.D9, '9')]
    [InlineData(Key.NumPad0, '0')]
    [InlineData(Key.NumPad9, '9')]
    [InlineData(Key.Space, ' ')]
    [InlineData(Key.Multiply, '*')]
    [InlineData(Key.Add, '+')]
    [InlineData(Key.Subtract, '-')]
    [InlineData(Key.Decimal, '.')]
    [InlineData(Key.Divide, '/')]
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
    [InlineData(Key.Enter, '\0')]
    [InlineData(Key.Tab, '\0')]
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
    ///   Start an app whose root function throws; read it after.
    ///
    /// Expected:
    /// - ',' in the root function; '#' after the app is disposed, and '#' after the app whose root function threw.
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
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => HeadlessApp.StartAsync(() => throw new InvalidOperationException("root")));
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
    /// A headless app puts back the source it replaced also when a cleanup of its root throws while it is disposed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A source set before that gives '#' for every key.
    ///
    /// Steps:
    /// - Start an app whose root function registers a cleanup that throws; dispose the app; read the character of
    ///   <see cref="Key.OemComma"/>.
    ///
    /// Expected:
    /// - The disposal throws; the character is '#'.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeadlessApp_ACleanupThrowsWhenItIsDisposed_PutsBackTheSourceBefore()
    {
        Rune hash = new('#');
        Func<Key, Rune>? outer = KeyCharacters.Use(_ => hash);
        try
        {
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                Scope.OnCleanup(() => throw new InvalidOperationException("cleanup"));
                return Box();
            });

            _ = await Assert.ThrowsAnyAsync<Exception>(async () => await app.DisposeAsync());

            Assert.Equal(hash, KeyCharacters.Of(Key.OemComma));
        }
        finally
        {
            _ = KeyCharacters.Use(outer);
        }
    }
}
