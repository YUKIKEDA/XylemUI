using System.Text;
using XylemUI.Primitives;

namespace XylemUI.Markdown;

/// <summary>
/// Builds the text of one block: the string and its runs.
/// </summary>
internal sealed class InlineBuilder
{
    private readonly StringBuilder _text = new();
    private readonly List<InlineRun> _runs = [];

    /// <summary>
    /// Gets or sets the marks of the text appended next.
    /// </summary>
    public InlineMarks Marks { get; set; }

    /// <summary>
    /// Gets or sets the address that the text appended next links to.
    /// </summary>
    public string? Link { get; set; }

    /// <summary>
    /// Gets the number of characters appended so far.
    /// </summary>
    public int Length => _text.Length;

    /// <summary>
    /// Gets the last character appended, or U+0000 when there is none.
    /// </summary>
    public char Last => _text.Length == 0 ? '\0' : _text[^1];

    /// <summary>
    /// Appends text with the marks and the link of now.
    /// </summary>
    /// <param name="text">The text.</param>
    public void Append(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return;
        }

        int start = _text.Length;
        _ = _text.Append(text);
        AddRun(start, text.Length);
    }

    /// <summary>
    /// Appends one character with the marks and the link of now.
    /// </summary>
    /// <param name="c">The character.</param>
    public void Append(char c) => Append([c]);

    /// <summary>
    /// Appends an image: one U+FFFC with a run that names it.
    /// </summary>
    /// <param name="image">The image.</param>
    public void AppendImage(InlineImage image)
    {
        int start = _text.Length;
        _ = _text.Append(InlineText.ImageCharacter);
        _runs.Add(new InlineRun(start, 1, Marks, Link, image));
    }

    /// <summary>
    /// Takes the white space off the end.
    /// </summary>
    public void TrimEnd()
    {
        int end = _text.Length;
        while (end > 0 && _text[end - 1] is ' ' or '\t' or '\n')
        {
            end--;
        }

        Cut(end);
    }

    /// <summary>
    /// Makes the text, and empties the builder.
    /// </summary>
    /// <returns>The text.</returns>
    public InlineText Build()
    {
        var text = new InlineText(_text.ToString(), [.. _runs]);
        _ = _text.Clear();
        _runs.Clear();
        Marks = InlineMarks.None;
        Link = null;
        return text;
    }

    private void AddRun(int start, int length)
    {
        InlineMarks marks = Marks;
        string? link = Link;
        if (marks == InlineMarks.None && link is null)
        {
            return;
        }

        if (_runs.Count > 0)
        {
            InlineRun last = _runs[^1];
            if (
                last.Image is null
                && last.Start + last.Length == start
                && last.Marks == marks
                && string.Equals(last.Link, link, StringComparison.Ordinal)
            )
            {
                _runs[^1] = last with { Length = last.Length + length };
                return;
            }
        }

        _runs.Add(new InlineRun(start, length, marks, link));
    }

    private void Cut(int end)
    {
        if (end == _text.Length)
        {
            return;
        }

        _ = _text.Remove(end, _text.Length - end);
        for (int i = _runs.Count - 1; i >= 0; i--)
        {
            InlineRun run = _runs[i];
            if (run.Start >= end)
            {
                _runs.RemoveAt(i);
            }
            else if (run.Start + run.Length > end)
            {
                _runs[i] = run with { Length = end - run.Start };
            }
        }
    }
}
