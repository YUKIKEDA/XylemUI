namespace XylemUI.Primitives.Tests;

// The checks of a text field's options (row B9, design §13.1, "内容で伸びる複数行の欄"). It reads no font, so it runs on every OS.
public sealed class TextFieldOptionsTests
{
    /// <summary>
    /// MinLines is at least 1 and MaxLines at least MinLines, in either order of the initializer; the defaults are 1 and no limit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with MinLines 0; with MinLines 3 then MaxLines 2; with MaxLines 2 then MinLines 3; with MaxLines 0; with
    ///   MinLines 2 and MaxLines 2; and with neither.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for the first four; (2, 2); (1, null).
    /// </remarks>
    [Fact]
    public void Lines_AreChecked_InEitherOrder()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TextFieldOptions { MinLines = 0 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TextFieldOptions { MinLines = 3, MaxLines = 2 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TextFieldOptions { MaxLines = 2, MinLines = 3 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new TextFieldOptions { MaxLines = 0 });
        var both = new TextFieldOptions { MinLines = 2, MaxLines = 2 };
        var none = new TextFieldOptions();

        Assert.Equal((2, (int?)2), (both.MinLines, both.MaxLines));
        Assert.Equal((1, (int?)null), (none.MinLines, none.MaxLines));
    }
}
