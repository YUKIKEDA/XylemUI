using XylemUI.Testing;
using XylemUI.Text;

namespace XylemUI.Theme.Fluent.Tests;

// The Hebrew font, which has the Latin letters too, and the Arabic one for the characters it lacks.
internal sealed class BidiTestFonts : IFontProvider, IDisposable
{
    private readonly Font _hebrew = Open("XylemUITestHebrew.ttf");
    private readonly Font _arabic = Open("XylemUITestArabic.ttf");

    public event Action? FontsChanged
    {
        add { }
        remove { }
    }

    public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
    {
        Font font = _hebrew.HasGlyph(text[start]) ? _hebrew : _arabic;
        int end = start + 1;
        while (end < text.Length && ReferenceEquals(_hebrew.HasGlyph(text[end]) ? _hebrew : _arabic, font))
        {
            end++;
        }

        return new FontMatch(font, end - start, 1);
    }

    public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [];

    public void Dispose()
    {
        _hebrew.Dispose();
        _arabic.Dispose();
    }

    private static Font Open(string name) => Font.FromFile(Path.Combine(AppContext.BaseDirectory, "Fonts", name));
}
