using BenchmarkDotNet.Attributes;
using XylemUI.Text;

namespace XylemUI.Benchmarks;

// What a text leaf's style setter compares when a whole TextStyle is written over the style it holds (row T15, design §3.2, "The
// shape of row T15", "How to compare"). Four forms, each for four cases: a value equal to the one held, a change of the color alone,
// a change of the font (its weight, so that no string is compared), and a value equal to the one held whose family is another
// string instance of the same name, so that the family's characters are compared:
// - WholeRecord: the record's equality on the whole style, as before row T15. It cannot tell a change of the color alone from one
//   the layout reads, so it would mark the layout for both.
// - KeyThenColor: the key's generated equality on a key built from the style, then the color's, as two comparisons.
// - FieldsThenColor: KeyThenColor's two checks, with the key's fields compared directly, as OneCompare compares them, and no key
//   built. Its gap to KeyThenColor is the cost of building the key and of the generated equality, apart from the number of checks.
// - OneCompare: the one comparison that returns the kind of change, TextStyleKey.Compare, which src uses.
// Only OneCompare is in src (its key fields in TextStyleKey.SameFields, which TextLeaf.SetStyle also calls); the other three live
// here, so that no code src does not call is kept there.
[MemoryDiagnoser]
public class TextStyleCompareBenchmarks
{
    private TextStyle _whole;
    private TextStyleKey _key;
    private Color? _color;
    private TextShadows? _shadows;
    private TextStyle _written;

    // The style written: 0 the one held, 1 the one held in another color, 2 the one held in a bold font, 3 the one held with its
    // family in another string instance of the same characters.
    [Params(0, 1, 2, 3)]
    public int Case { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var font = new FontRequest("Yu Gothic UI", FontWeight.Normal, FontSlant.Normal, FontStretch.Normal);
        var held = new TextStyle(font, 14, TextLanguage.FromTag("ja"), float.NaN, Color.FromRgb(0x202020));
        _whole = held;
        _key = TextStyleKey.Of(in held);
        _color = held.Color;
        _shadows = held.Shadows;
        _written = Case switch
        {
            0 => held,
            1 => held with { Color = Color.FromRgb(0xCC3333) },
            2 => held with { Font = font with { Weight = FontWeight.Bold } },

            // A string made at run time is not interned, so the family is not the same reference as the one held.
            _ => held with { Font = font with { Family = new string(font.Family.AsSpan()) } },
        };
    }

    // Before row T15: true when nothing changed; a change of color and one of the font alike are false.
    [Benchmark(Baseline = true)]
    public bool WholeRecord() => _written == _whole;

    // 2 when the key changed, 1 when only the color or the shadows did, 0 when neither did (TextStyleChange's values).
    [Benchmark]
    public int KeyThenColor()
    {
        if (TextStyleKey.Of(in _written) != _key)
        {
            return 2;
        }

        return _written.Color != _color || !TextShadows.Same(_shadows, _written.Shadows) ? 1 : 0;
    }

    // The same values, in KeyThenColor's two checks, with the key's fields read where they are, as OneCompare reads them.
    [Benchmark]
    public int FieldsThenColor()
    {
        if (
            _key.Font != _written.Font
            || !_key.Size.Equals(_written.Size)
            || _key.Language != _written.Language
            || !_key.LineHeight.Equals(_written.LineHeight)
        )
        {
            return 2;
        }

        return _written.Color != _color || !TextShadows.Same(_shadows, _written.Shadows) ? 1 : 0;
    }

    // The same values, from src's comparison.
    [Benchmark]
    public int OneCompare() => (int)TextStyleKey.Compare(in _key, _color, _shadows, in _written);
}
