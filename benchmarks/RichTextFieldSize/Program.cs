// A window with a document of three paragraphs, in the field that edits it or in the view that shows it (RichTextFieldSize.csproj).
using XylemUI;
using XylemUI.Primitives;

namespace RichTextFieldSize;

internal static class Program
{
    private static readonly Document Text = new(
        [
            new ParagraphBlock(new InlineText("The first paragraph.")),
            new ParagraphBlock(new InlineText("The second paragraph.")),
            new ParagraphBlock(new InlineText("The third paragraph.")),
        ]
    );

    [STAThread]
    private static int Main() => XylemApp.Run(View, new WindowOptions("RichTextFieldSize", 640, 360));

#if FIELD
    private static Element View() => Primitive.RichTextField(Text);
#else
    private static Element View() => Primitive.DocumentView(Text);
#endif
}
