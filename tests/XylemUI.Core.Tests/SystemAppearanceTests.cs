using System.Numerics;

namespace XylemUI.Tests;

// The OS's appearance (row TH1, design §13.2, "OS の見た目"): its key has no default, and its default value is the one of a host
// that does not read the OS.
[Collection(UiThreadGroup.Name)]
public sealed class SystemAppearanceTests(UiThreadFixture ui)
{
    /// <summary>
    /// The key of the OS's appearance has no default: a lookup outside a window throws, and finds no value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scope that provides nothing.
    ///
    /// Steps:
    /// - Look the key up with <c>Use</c> and with <c>TryUse</c> in the scope.
    ///
    /// Expected:
    /// - <c>Use</c> throws <see cref="InvalidOperationException"/>; <c>TryUse</c> returns <see langword="false"/>.
    /// </remarks>
    [Fact]
    public void Current_OutsideAWindow_HasNoValue() =>
        ui.Invoke(() =>
        {
            Exception? thrown = null;
            bool found = true;
            ScopeHandle scope = Scope.Create(() =>
            {
                thrown = Record.Exception(() => SystemAppearance.Current.Use());
                found = SystemAppearance.Current.TryUse(out _);
            });
            Scope.Dispose(scope);

            Assert.IsType<InvalidOperationException>(thrown);
            Assert.False(found);
        });

    /// <summary>
    /// The default value is what a host that does not read the OS gives (design §13.2, "macOS と Linux"): light, with high
    /// contrast off, no accent color, and no high-contrast colors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read the members of <c>default(SystemAppearance)</c>.
    ///
    /// Expected:
    /// - Light, <see langword="false"/>, <see langword="null"/>, <see langword="null"/>.
    /// </remarks>
    [Fact]
    public void Default_IsLight_WithNoHighContrastAndNoAccent()
    {
        SystemAppearance value = default;

        Assert.Equal(ColorScheme.Light, value.Scheme);
        Assert.False(value.HighContrast);
        Assert.Null(value.Accent);
        Assert.Null(value.Contrast);
    }

    /// <summary>
    /// The text of the OS's appearance, its high-contrast colors, a color, and a box shadow is the type's name, not its values
    /// (design §13.2, "値の型の文字列").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appearance with high contrast on, an accent color, and eight high-contrast colors; a color; a box shadow.
    ///
    /// Steps:
    /// - Call <c>ToString</c> on each, and on the appearance and the colors when they are boxed.
    ///
    /// Expected:
    /// - SystemAppearance, HighContrastColors, Color, BoxShadow, then SystemAppearance and HighContrastColors again.
    /// </remarks>
    [Fact]
    public void ToString_EachValueType_ReturnsTheTypesName()
    {
        HighContrastColors contrast = Contrast(new Color(0x10, 0x20, 0x30));
        var appearance = new SystemAppearance(ColorScheme.Dark, true, new Color(0x00, 0x78, 0xD4), contrast);
        var shadow = new BoxShadow(new Color(0, 0, 0, 0x40), new Vector2(0, 2), 4, 1, Inset: true);
        object boxedAppearance = appearance;
        object boxedContrast = contrast;

        string[] texts =
        [
            appearance.ToString(),
            contrast.ToString(),
            new Color(0x12, 0x34, 0x56, 0x78).ToString(),
            shadow.ToString(),
            boxedAppearance.ToString()!,
            boxedContrast.ToString()!,
        ];

        Assert.Equal(["SystemAppearance", "HighContrastColors", "Color", "BoxShadow", "SystemAppearance", "HighContrastColors"], texts);
    }

    /// <summary>
    /// The OS's appearance keeps the value equality and the <see langword="with"/> of a record beside its own text (design §13.2,
    /// "値の型の文字列"): a window's signal of it tells its readers only when a value differs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two appearances made apart from the same values: dark, high contrast on, an accent color, and the same eight colors.
    ///
    /// Steps:
    /// - Copy one with <see langword="with"/>, with its high-contrast window color changed, then with it set back.
    ///
    /// Expected:
    /// - The two appearances, and their high-contrast colors, are equal and have the same hash code.
    /// - The changed copy has the new color and is not equal to the appearance; the copy set back is equal to it again.
    /// </remarks>
    [Fact]
    public void Equals_AnAppearanceCopiedWithWith_ComparesItsValues()
    {
        var accent = new Color(0x00, 0x78, 0xD4);
        var first = new SystemAppearance(ColorScheme.Dark, true, accent, Contrast(new Color(0x10, 0x20, 0x30)));
        var second = new SystemAppearance(ColorScheme.Dark, true, accent, Contrast(new Color(0x10, 0x20, 0x30)));
        HighContrastColors colors = first.Contrast!.Value;
        var red = new Color(0xFF, 0x00, 0x00);

        SystemAppearance changed = first with { Contrast = colors with { Window = red } };
        SystemAppearance back = changed with { Contrast = changed.Contrast!.Value with { Window = colors.Window } };

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal(colors, second.Contrast!.Value);
        Assert.Equal(colors.GetHashCode(), second.Contrast.Value.GetHashCode());
        Assert.Equal(red, changed.Contrast!.Value.Window);
        Assert.NotEqual(first, changed);
        Assert.Equal(first, back);
    }

    // Eight high-contrast colors that differ from each other, from one color whose red channel steps by 0x10.
    private static HighContrastColors Contrast(Color start)
    {
        Color Step(int i) => start with { R = (byte)(start.R + (0x10 * i)) };
        return new HighContrastColors(Step(0), Step(1), Step(2), Step(3), Step(4), Step(5), Step(6), Step(7));
    }
}
