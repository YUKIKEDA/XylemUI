using System.Globalization;
using System.Numerics;

namespace XylemUI;

/// <summary>
/// Reads SVG path data into a <see cref="PathBuilder"/> (design §5.0, "The API of paths"; SVG 2, "Path data").
/// </summary>
internal ref struct SvgPathReader
{
    private readonly ReadOnlySpan<char> _text;
    private int _at;

    // A comma stands between two numbers, not between a command and its first number.
    private bool _isAfterNumber;

    private SvgPathReader(ReadOnlySpan<char> text) => _text = text;

    private readonly char Next => _at < _text.Length ? _text[_at] : '\0';

    /// <summary>
    /// Reads path data.
    /// </summary>
    /// <param name="text">The path data.</param>
    /// <param name="builder">The builder the contours go to. After an error, it holds what is before the error.</param>
    /// <returns>
    /// −1, or the index where the text stops being path data: the length of the text when it ends too early, the end of a number that
    /// is too large or of an arc that reaches past the largest finite coordinate.
    /// </returns>
    internal static int Read(ReadOnlySpan<char> text, PathBuilder builder)
    {
        var reader = new SvgPathReader(text);
        return reader.ReadCommands(builder) ? -1 : reader._at;
    }

    // The point on the other side of the current one.
    private static Vector2 Mirror(Vector2 control, Vector2 current) => (2 * current) - control;

    private static bool IsFinite(Vector2 point) => float.IsFinite(point.X) && float.IsFinite(point.Y);

    private bool ReadCommands(PathBuilder builder)
    {
        SkipSpace();
        if (_text.Length > _at && Next is not ('M' or 'm'))
        {
            return false;
        }

        // The command before and its last control point, which S and T mirror when the command before is a curve of their kind.
        char last = '\0';
        Vector2 control = default;
        while (_at < _text.Length)
        {
            char letter = Next;
            char command = char.ToUpperInvariant(letter);
            if (command is not ('M' or 'L' or 'H' or 'V' or 'C' or 'S' or 'Q' or 'T' or 'A' or 'Z'))
            {
                return false;
            }

            _at++;
            _isAfterNumber = false;
            SkipSpace();
            if (command == 'Z')
            {
                builder.Close();
                last = command;
                continue;
            }

            bool isRelative = letter != command;
            bool hasMore = true;
            while (hasMore)
            {
                if (!ReadCommand(builder, command, isRelative, last, ref control))
                {
                    return false;
                }

                last = command;

                // The points after the first of a move are lines.
                command = command == 'M' ? 'L' : command;
                hasMore = HasMoreNumbers();
            }
        }

        return true;
    }

    private bool ReadCommand(PathBuilder builder, char command, bool isRelative, char last, ref Vector2 control)
    {
        Vector2 current = builder.Current;
        Vector2 origin = isRelative ? current : default;
        Vector2 end;
        switch (command)
        {
            case 'M':
            case 'L':
                if (!ReadPoint(origin, out end))
                {
                    return false;
                }

                _ = command == 'M' ? builder.MoveTo(end.X, end.Y) : builder.LineTo(end.X, end.Y);
                return true;
            case 'H':
                if (!ReadNumber(origin.X, out float x))
                {
                    return false;
                }

                builder.LineTo(x, current.Y);
                return true;
            case 'V':
                if (!ReadNumber(origin.Y, out float y))
                {
                    return false;
                }

                builder.LineTo(current.X, y);
                return true;
            case 'C':
            case 'S':
                Vector2 first = last is 'C' or 'S' ? Mirror(control, current) : current;
                if (
                    (command == 'C' && !ReadPoint(origin, out first))
                    || !ReadPoint(origin, out control)
                    || !ReadPoint(origin, out end)
                    || !IsFinite(first)
                )
                {
                    return false;
                }

                builder.CubicTo(first.X, first.Y, control.X, control.Y, end.X, end.Y);
                return true;
            case 'Q':
            case 'T':
                control = last is 'Q' or 'T' ? Mirror(control, current) : current;
                if ((command == 'Q' && !ReadPoint(origin, out control)) || !ReadPoint(origin, out end) || !IsFinite(control))
                {
                    return false;
                }

                builder.QuadTo(control.X, control.Y, end.X, end.Y);
                return true;
            default:
                if (
                    !ReadPoint(default, out Vector2 radii)
                    || !ReadNumber(0, out float rotation)
                    || !ReadFlag(out bool isLarge)
                    || !ReadFlag(out bool isClockwise)
                    || !ReadPoint(origin, out end)
                )
                {
                    return false;
                }

                return builder.TryArcTo(radii.X, radii.Y, rotation, isLarge, isClockwise, end.X, end.Y);
        }
    }

    private bool ReadPoint(Vector2 origin, out Vector2 point)
    {
        if (ReadNumber(origin.X, out float x) && ReadNumber(origin.Y, out float y))
        {
            point = new Vector2(x, y);
            return true;
        }

        point = default;
        return false;
    }

    // A flag of an arc is one character, so that "A5 5 0 0110 0" is an arc to (10, 0).
    private bool ReadFlag(out bool value)
    {
        SkipSeparator();
        value = Next == '1';
        if (Next is not ('0' or '1'))
        {
            return false;
        }

        _at++;
        _isAfterNumber = true;
        return true;
    }

    // A number, added to an origin. The sum must be finite too.
    private bool ReadNumber(float origin, out float value)
    {
        SkipSeparator();
        int start = _at;
        value = 0;
        if (Next is '+' or '-')
        {
            _at++;
        }

        int digits = SkipDigits();
        if (Next == '.')
        {
            _at++;
            digits += SkipDigits();
        }

        if (digits == 0)
        {
            return false;
        }

        // An "e" that no number follows is not an exponent, and then no command either.
        if (Next is 'e' or 'E')
        {
            int beforeExponent = _at;
            _at++;
            if (Next is '+' or '-')
            {
                _at++;
            }

            if (SkipDigits() == 0)
            {
                _at = beforeExponent;
            }
        }

        _isAfterNumber = true;
        value = origin + float.Parse(_text[start.._at], NumberStyles.Float, CultureInfo.InvariantCulture);
        return float.IsFinite(value);
    }

    private int SkipDigits()
    {
        int start = _at;
        while (char.IsAsciiDigit(Next))
        {
            _at++;
        }

        return _at - start;
    }

    // After the numbers of a command: whether the same command goes on. After a comma it must.
    private bool HasMoreNumbers()
    {
        SkipSpace();
        return Next is ',' or '+' or '-' or '.' || char.IsAsciiDigit(Next);
    }

    private void SkipSeparator()
    {
        SkipSpace();
        if (Next == ',' && _isAfterNumber)
        {
            _at++;
            SkipSpace();
        }
    }

    private void SkipSpace()
    {
        while (Next is ' ' or '\t' or '\n' or '\r' or '\f')
        {
            _at++;
        }
    }
}
