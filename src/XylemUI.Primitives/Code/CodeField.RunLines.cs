using System.Numerics;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// What assistive technology reads of a code field (design §13.1, "コードの欄", "読み上げる範囲").
/// </content>
public static partial class Primitive
{
    private sealed partial class CodeFieldState : ITextRunLines
    {
        // The lines read; none until the accessibility tree asks.
        private CodeWindow? _read;

        // The style and the fonts the characters were placed with, and the times they changed.
        private TextStyleKey _readStyle;
        private int _readFonts = -1;
        private int _readLooks;

        ITextRunLines ITextInputClient.RunLines => this;

        TextSelection ITextInputClient.ShownSelection
        {
            get
            {
                TextSelection selection = _editor.Selection;
                return _read is { } read ? new TextSelection(read.FromBuffer(selection.Anchor), read.FromBuffer(selection.Caret)) : selection;
            }
        }

        ReadOnlySpan<char> ITextRunLines.Text => Read.Text;

        ReadOnlySpan<int> ITextRunLines.Starts => Read.Starts;

        ReadOnlySpan<int> ITextRunLines.Rows => Read.Rows;

        (int Start, int End, int ReplacedEnd)? ITextRunLines.Step => Read.Step;

        int ITextRunLines.Looks => _readLooks;

        float ITextRunLines.LineHeight => Measured ? LineHeight : 0;

        (NodeHandle Node, Rect Box) ITextRunLines.Place
        {
            get
            {
                float height = Measured ? LineHeight : 0;
                return (_content, new Rect(_gutter, Read.First * height, _widest + CaretWidth, (Read.Rows[^1] + 1) * height));
            }
        }

        (int First, int Last) ITextRunLines.Laid => Measured ? (Read.IndexOf(_first), Read.IndexOf(_first + _shownCount - 1)) : (0, -1);

        private CodeWindow Read => _read ??= new CodeWindow(_buffer);

        bool ITextRunLines.Advance()
        {
            if (Measured && LineHeight > 0)
            {
                // The accessibility tree is updated before the lines are drawn: those of this frame are chosen now, and laid out when
                // their characters are placed.
                TextLeaf ruler = Ruler;
                if (!TextStyleKey.Same(ruler.Style, _readStyle) || _readFonts != ruler.Shaped!.FontGeneration)
                {
                    (_readStyle, _readFonts) = (ruler.Style, ruler.Shaped!.FontGeneration);
                    _readLooks++;
                }

                MeasureGutter();
                _ = ChooseLines(_tree.Nodes.GetRef(_layer).Layout.Rect.Height);
            }

            int last = _buffer.LineCount - 1;
            int first = Math.Min(_first, last);
            return Read.Advance(first, Math.Clamp(_first + _shownCount - 1, first, last), _buffer.LineAt(_editor.Selection.Caret));
        }

        void ITextRunLines.PlaceCharacters(int line, ReadOnlySpan<int> offsets, int end, Span<float> positions, Span<float> widths) =>
            LineOf(Read.First + Read.Rows[line]).PlaceCharacters(offsets, end, positions, widths);

        void ITextRunLines.ScrollTo(int line)
        {
            if (!Measured)
            {
                return;
            }

            float height = LineHeight;
            float y = ContentOrigin().Y + ((Read.First + Read.Rows[line]) * height);
            Vector2 offset = _scroll.OffsetValue;
            float bottom = _scroll.ViewportValue.Height;
            if (y < offset.Y)
            {
                offset.Y = y;
            }
            else if (y + height > offset.Y + bottom)
            {
                offset.Y = y + height - bottom;
            }

            _scroll.ScrollTo(offset);
        }

        void ITextInputClient.SelectShown(TextSelection selection) =>
            ((ITextInputClient)this).Select(new TextSelection(Read.ToBuffer(selection.Anchor), Read.ToBuffer(selection.Caret)));

        // Tells assistive technology what the field is, and, while Tab indents, the keys that make it leave the field (design §13.1,
        // "コードの欄"; WCAG 2.1.2).
        private void Describe(PrimitiveStrings strings)
        {
            AccessibilityInfo edit = Roles.MultilineEdit;
            if (_options.ReadOnly)
            {
                edit = edit with { PartStates = edit.PartStates | AccessibilityStates.ReadOnly };
            }
            else if (
                !_tabMovesFocus
                && KeymapLookup.BindingFor(_tree.WindowOfPart(_field), _field, typeof(CodeFieldActions.ToggleTabMovesFocus)) is { } binding
            )
            {
                edit = edit with { Description = strings.CodeFieldLeaveHint(binding.ToDisplayString(strings)) };
            }

            _tree.SetPartAccessibility(_field, edit);
        }

        // Chooses the lines on the screen of a field as high as given, at its scroll position. Returns the text's top.
        private double ChooseLines(float viewport)
        {
            float height = LineHeight;
            double top = (double)ContentOrigin().Y - _scroll.OffsetValue.Y;
            int count = _buffer.LineCount;
            int first = (int)Math.Clamp(Math.Floor(-top / height), 0, count - 1);
            int last = (int)Math.Clamp(Math.Ceiling((viewport - top) / height) - 1, first, count - 1);
            ShowLines(first, last);
            return top;
        }
    }
}
