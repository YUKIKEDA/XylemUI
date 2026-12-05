using System.Text;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The character a key types in the keyboard layout now (design §7, "名前の無いキー"), as the Windows host gives it to the menus:
// MapVirtualKeyW(MAPVK_VK_TO_CHAR) of the key's virtual-key code, as WinUI reads it for a key with no name.
public sealed class Win32KeysTests
{
    /// <summary>
    /// Each key gives the character that <c>MapVirtualKeyW(MAPVK_VK_TO_CHAR)</c> gives for its virtual-key code, when it is a
    /// character from the space up, and the default rune otherwise.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The UI thread's keyboard layout, whatever it is: the expected values are read from the same layout.
    ///
    /// Steps:
    /// - For each code from 1 to 254 that maps to a key: read the character of the key, and the low word of <c>MapVirtualKeyW</c>
    ///   for the code. No two codes map to one key, which the test asserts.
    ///
    /// Expected:
    /// - The same character when the low word is a character from the space up, else the default rune. The OEM keys, the number
    ///   pad's operators, and the letters are among those with a character (<see cref="Key.OemComma"/>, <see cref="Key.Multiply"/>,
    ///   <see cref="Key.A"/>); Enter, whose low word is a carriage return, and the media keys, whose word is 0, are not.
    /// </remarks>
    [Fact]
    public void Character_IsMapVirtualKeysCharacterOfTheKeysCode()
    {
        var seen = new HashSet<Key>();
        var withCharacter = new HashSet<Key>();
        for (uint code = 1; code < 255; code++)
        {
            Key key = Win32Keys.FromVirtualKey(code);
            if (key == Key.None)
            {
                continue;
            }

            Assert.True(seen.Add(key));

            char word = (char)(MapVirtualKeyW(code, MAPVK_VK_TO_CHAR) & 0xFFFF);
            Rune expected = word >= ' ' ? new Rune(word) : default;
            Assert.Equal(expected, Win32Keys.Character(key));
            if (expected.Value != 0)
            {
                _ = withCharacter.Add(key);
            }
        }

        Assert.Superset(new HashSet<Key> { Key.OemComma, Key.Multiply, Key.A }, withCharacter);
        Assert.DoesNotContain(Key.Enter, withCharacter);
        Assert.DoesNotContain(Key.VolumeMute, withCharacter);
    }

    /// <summary>
    /// A key that no virtual-key code maps to gives the default rune: <see cref="Key.None"/>, and a value past every key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read the character of <see cref="Key.None"/> and of the key 999.
    ///
    /// Expected:
    /// - The default rune for both.
    /// </remarks>
    [Fact]
    public void Character_OfAKeyWithNoCode_IsTheDefaultRune()
    {
        Assert.Equal(default, Win32Keys.Character(Key.None));
        Assert.Equal(default, Win32Keys.Character((Key)999));
    }
}
