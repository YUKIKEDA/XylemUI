using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The picture of text that runs right to left (row P03a, design §4.2, "費用と確かめ方"), in the Hebrew and the Arabic test fonts.
public sealed class BidiTextPictureTests
{
    private static readonly SpanStyle Underlined = new(Decoration: new TextDecoration(DecorationLines.Underline));

    /// <summary>
    /// Text of both directions is drawn in its order: the paragraphs' direction, the lines, the brackets, the numbers, the ellipsis, the
    /// selection, and the underline.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app 300 x 330, light, drawn by WARP, of a column of texts 260 wide in Hebrew, Arabic, and Latin.
    ///
    /// Steps:
    /// - Pump, select a part of one text over the place its direction changes, pump, and compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches bidi-text.png. From the top: a Hebrew sentence with a full stop at its left; a Latin one with a Hebrew word,
    ///   a number in brackets, and a full stop at its right; an Arabic question whose letters join, with a Latin word; an Arabic text
    ///   that wraps, its second line the later words; a Hebrew text cut with the ellipsis at its left; a selection in two parts; and an
    ///   underline in two parts.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Text_OfBothDirections_MatchesItsGolden()
    {
        const string Shalom = "\u05E9\u05DC\u05D5\u05DD";
        const string Olam = "\u05E2\u05D5\u05DC\u05DD";
        const string Marhaba = "\u0645\u0631\u062D\u0628\u0627";
        const string Salam = "\u0633\u0644\u0627\u0645";
        Element selected = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Elements.Text($"{Shalom} {Olam}."),
                        Elements.Text($"Say {Shalom} (12) now."),
                        Elements.Text($"{Marhaba} XylemUI {Salam}\u061F"),
                        Elements.Text($"{Marhaba} {Salam} {Marhaba} {Salam} abc {Marhaba} {Salam}").Width(130),
                        Elements.Text($"{Shalom} {Olam} {Shalom} {Olam}").Width(90).TextTrimming(TextTrimming.End),
                        selected = Elements.Text($"abc {Shalom} {Olam}"),
                        Elements.Text(
                            (ref w) =>
                            {
                                w.Write("ab ");
                                using (w.Style(Underlined))
                                {
                                    w.Write($"cd {Shalom}");
                                }

                                w.Write($" {Olam}");
                            }
                        )
                    )
                    .Padding(20)
                    .Gap(6)
                    .FontSize(16),
            Options(Light) with
            {
                Width = 300,
                Height = 330,
                Renderer = () => new WarpRenderer(),
                Fonts = () => new Scripts(),
            }
        );
        _ = app.PumpAndSettle();
        app.Tree.SetTextSelection(selected.Node, 1, 7, null, null);
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync("bidi-text.png");
    }

    // The Hebrew font, which has the Latin letters too, and the Arabic one for the characters it lacks.
    private sealed class Scripts : IFontProvider, IDisposable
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
}
