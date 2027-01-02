using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The picture of text of the languages whose words a dictionary finds (row T26, design §4.15, "確かめ方"), in the Thai, Lao, Khmer,
// and Myanmar test fonts.
public sealed class DictionaryTextPictureTests
{
    /// <summary>
    /// Text of Thai, Lao, Khmer, and Burmese wraps between the dictionary's words, not between any two clusters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app 300 x 420, light, drawn by WARP, of a column of four texts 150 wide: ICU's sentences of Thai (rbbitst.txt, release-79.1,
    ///   line 1318, with the words of line 1389), Lao (1437 and 1438), Khmer (1478 and 1480), and Burmese (1457).
    ///
    /// Steps:
    /// - Pump, and compare the frame with the golden.
    ///
    /// Expected:
    /// - The frame matches dictionary-text.png: each text wraps onto several lines, and each line ends at the end of one of the words
    ///   the dictionary finds, with the marks on its last letter.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Text_OfTheFourLanguages_WrapsBetweenWords()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                        Elements.Text("หนึ่งคำไทยสามารถประกอบด้วยหลายพยางค์ และไปๆมาๆระหว่างกรุงเทพและเชียงใหม่").Width(150),
                        Elements.Text("ເຈົ້າເວົ້າພາສາອັງກິດໄດ້ບໍ່ ກະລຸນາເວົ້າຊ້າໆ").Width(150),
                        Elements.Text("ប្រយោគពីរបៀបដែលនិងភាពផ្សេងគ្នាដែលអាចចូល សូមចំណាយពេលបន្តិច").Width(150),
                        Elements.Text("လူတိုင်းသည် တူညီ လွတ်လပ်သော ဂုဏ်သိက္ခါဖြင့်").Width(150)
                    )
                    .Padding(20)
                    .Gap(12)
                    .FontSize(16),
            Options(Light) with
            {
                Width = 300,
                Height = 420,
                Renderer = () => new WarpRenderer(),
                Fonts = () => new Scripts(),
            }
        );
        _ = app.PumpAndSettle();

        await app.MatchesGoldenAsync("dictionary-text.png");
    }

    // The four fonts, each for the characters it has: the first of them that has the character, or the Thai font for a space.
    private sealed class Scripts : IFontProvider, IDisposable
    {
        private readonly Font[] _fonts =
        [
            Open("XylemUITestThai.ttf"),
            Open("XylemUITestLao.ttf"),
            Open("XylemUITestKhmer.ttf"),
            Open("XylemUITestMyanmar.ttf"),
        ];

        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
        {
            Font font = For(text[start]);
            int end = start + 1;
            while (end < text.Length && ReferenceEquals(For(text[end]), font))
            {
                end++;
            }

            return new FontMatch(font, end - start, 1);
        }

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [];

        public void Dispose()
        {
            foreach (Font font in _fonts)
            {
                font.Dispose();
            }
        }

        private static Font Open(string name) => Font.FromFile(Path.Combine(AppContext.BaseDirectory, "Fonts", name));

        private Font For(char c)
        {
            foreach (Font font in _fonts)
            {
                if (font.HasGlyph(c))
                {
                    return font;
                }
            }

            return _fonts[0];
        }
    }
}
