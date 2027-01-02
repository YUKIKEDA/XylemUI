using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// The word breaks of Thai, Lao, Khmer, and Burmese (design §4.15, row T26). The expected breaks of the theory are ICU's own test
// cases: lines of icu4c/source/test/testdata/rbbitst.txt of release-79.1 (Unicode License V3, src/XylemUI.Text/LICENSE-ICU.txt),
// named by their line numbers there, with each break written as • in place of ICU's markers. The Lao, Burmese, and the Thai lines
// of 1347 and 1389 are ICU's line break cases; the others are its word cases, which are the same as the line breaks of a text of
// these letters alone.
public sealed class DictionaryBreakTests
{
    /// <summary>
    /// The line break opportunities of a text of Thai, Lao, Khmer, or Burmese are the word breaks of ICU's test case.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of ICU's rbbitst.txt, release-79.1: its text with a • at each break ICU expects.
    ///
    /// Steps:
    /// - Remove the • marks; find the opportunities of the text with LineBreaker.Find.
    ///
    /// Expected:
    /// - The positions found are those of the marks, less the start, with the end of the text.
    /// </remarks>
    /// <param name="line">The line of rbbitst.txt, for the report.</param>
    /// <param name="data">The text with its breaks.</param>
    [Theory]
    [InlineData(1318, "•หนึ่ง•คำ•ไทย•สามารถ•ประกอบ•ด้วย•หลาย•พยางค์")]
    [InlineData(1347, "•สถานีฯ•จะ•ระดม•เจ้า•หน้าที่•ออก•มา•เร่ง•ระบาย•อย่าง•เต็ม•ฯลฯ•ที่•นั้น")]
    [InlineData(1389, "•ไปๆ•มาๆ•ระหว่าง•กรุง•เทพ•และ•เฃี•ยง•ใหม่")]
    [InlineData(1435, "•ສະບາຍດີ")]
    [InlineData(1436, "•ດີ•ຂອບໃຈ")]
    [InlineData(1437, "•ເຈົ້າ•ເວົ້າ•ພາສາ•ອັງກິດ•ໄດ້•ບໍ່")]
    [InlineData(1438, "•ກະລຸນາ•ເວົ້າ•ຊ້າ•ໆ")]
    [InlineData(1441, "•ກໍ•ກໍ່•ກໍ້")]
    [InlineData(1442, "•ກວາກຊວາກ•ກະເຈາະກະຈອກ")]
    [InlineData(1443, "•ກະຊວງປ້ອງກັນຄວາມສະຫງົບ")]
    [InlineData(1444, "•ໄຮ•ໄຮ່•ໄຮ້")]
    [InlineData(1447, "•ຣະຄັງ•ຣະມາ•ລູຊີເຟີ")]
    [InlineData(1457, "•လူ•တိုင်း•သည် •တူညီ •လွတ်လပ်•သော •ဂုဏ်•သိ•က္•ခါ•ဖြ•င့် •လည်းကောင်း၊ ")]
    [InlineData(1474, "•តើ•លោក•មក•ពី•ប្រទេស•ណា")]
    [InlineData(1475, "•សណ្ដូក•ក•បណ្ដែត•ខ្លួន")]
    [InlineData(1476, "•ពណ៌ស•ម្ដេច•ថា•ខ្មៅ")]
    [InlineData(1478, "•ប្រយោគ•ពី•របៀប•ដែល•និង•ភាព•ផ្សេងគ្នា•ដែល•អាច•ចូល")]
    [InlineData(1480, "•សូម•ចំណាយពេល•បន្តិច•ដើម្បី•អធិស្ឋាន•អរព្រះគុណ•ដល់•ព្រះអង្គ")]
    public void LineBreaker_IcuCase_HasItsWordBreaks(int line, string data)
    {
        var expected = new List<int>();
        var text = new System.Text.StringBuilder();
        foreach (char c in data)
        {
            if (c == '\u2022')
            {
                expected.Add(text.Length);
            }
            else
            {
                text.Append(c);
            }
        }

        expected.Remove(0);
        if (!expected.Contains(text.Length))
        {
            expected.Add(text.Length);
        }

        int[] actual = [.. new LineBreaker().Find(text.ToString()).ToArray().Select(b => b.Position)];

        Assert.True(expected.SequenceEqual(actual), $"line {line}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]");
    }

    /// <summary>
    /// A run of fewer characters than two short words has no word break, as in ICU's engines: fewer than 5 of Thai, and fewer than
    /// 4 of the other three.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "ครับ" (Thai, 4 characters) and "ສະບ" (Lao, 3 characters).
    ///
    /// Steps:
    /// - Find the opportunities of each.
    ///
    /// Expected:
    /// - Only the end of the text.
    /// </remarks>
    [Fact]
    public void LineBreaker_ShortRun_HasNoWordBreak()
    {
        var breaker = new LineBreaker();

        int[] thai = [.. breaker.Find("\u0E04\u0E23\u0E31\u0E1A").ToArray().Select(b => b.Position)];
        int[] lao = [.. breaker.Find("\u0EAA\u0EB0\u0E9A").ToArray().Select(b => b.Position)];

        Assert.Equal([4], thai);
        Assert.Equal([3], lao);
    }

    /// <summary>
    /// Two runs of different scripts next to each other are two runs, and the dictionary puts no break at a run's end: between a
    /// Thai word and a Lao word the rules of UAX #14 decide, which break nowhere between two SA characters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "สวัสดีครับ" (Thai, two words) followed by "ຂອບໃຈ" (Lao, one word).
    ///
    /// Steps:
    /// - Find the opportunities.
    ///
    /// Expected:
    /// - A break between the two Thai words (at 6), none between the scripts (at 10), and the end (15).
    /// </remarks>
    [Fact]
    public void LineBreaker_ThaiThenLao_BreaksOnlyInsideTheRuns()
    {
        const string Text = "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35\u0E04\u0E23\u0E31\u0E1A\u0E82\u0EAD\u0E9A\u0EC3\u0E88";

        int[] actual = [.. new LineBreaker().Find(Text).ToArray().Select(b => b.Position)];

        Assert.Equal([6, 15], actual);
    }

    /// <summary>
    /// The dictionary finds the words that start a text, shortest first, and reports how far it read, as ICU4C's matcher: the
    /// characters that start a word of the list, and the one after them that none continues with unless no word goes on at all.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The Thai dictionary. The list has สา, สาม, and สามารถ, the words that start "สามารถ"; of those that start "ด้วยกัน" it
    ///   has only ด้วย, and no word of the list is longer than ด้วย and starts with it.
    ///
    /// Steps:
    /// - Match "สามารถ", then "ด้วยกัน".
    ///
    /// Expected:
    /// - "สามารถ": the lengths 2, 3, and 6, and all 6 characters read. "ด้วยกัน": the length 4, and 4 characters read, as the
    ///   automaton has no edge after ด้วย (ICU's USTRINGTRIE_FINAL_VALUE).
    /// </remarks>
    [Fact]
    public void WordDictionaries_Matches_ReturnsTheWordsShortestFirst()
    {
        Span<int> lengths = stackalloc int[WordDictionaries.MaxMatches];

        int whole = WordDictionaries.Matches(WordDictionary.Thai, "\u0E2A\u0E32\u0E21\u0E32\u0E23\u0E16", lengths, out int wholeRead);
        int[] wholeLengths = lengths[..whole].ToArray();
        int part = WordDictionaries.Matches(WordDictionary.Thai, "\u0E14\u0E49\u0E27\u0E22\u0E01\u0E31\u0E19", lengths, out int partRead);

        Assert.Equal([2, 3, 6], wholeLengths);
        Assert.Equal(6, wholeRead);
        Assert.Equal(1, part);
        Assert.Equal(4, lengths[0]);
        Assert.Equal(4, partRead);
    }

    /// <summary>
    /// Finding the line break opportunities of a text with Thai, Lao, Khmer, and Burmese allocates nothing once the line breaker's
    /// arrays have grown (design §4.15, "いつ辞書を引くか").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line breaker that has found the opportunities of the text once; a text of the four scripts with English between them.
    ///
    /// Steps:
    /// - 1,000 times, in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: find the opportunities.
    ///
    /// Expected:
    /// - 0 bytes on this thread in every window.
    /// </remarks>
    [Fact]
    public void SteadyState_DictionaryBreaks_AllocatesNothing()
    {
        const string Text =
            "\u0E2B\u0E19\u0E36\u0E48\u0E07\u0E04\u0E33\u0E44\u0E17\u0E22 and \u0E94\u0EB5\u0E82\u0EAD\u0E9A\u0EC3\u0E88 "
            + "\u178F\u17BE\u179B\u17C4\u1780\u1798\u1780 \u101C\u1030\u1010\u102D\u102F\u1004\u103A\u1038\u101E\u100A\u103A";
        var breaker = new LineBreaker();
        int sum = 0;

        void Run(int index) => sum += breaker.Find(Text).Length;

        Run(0);
        PerformanceAssert.DoesNotAllocate(1_000, Run);
        Assert.True(sum > 0);
    }

    /// <summary>
    /// Moving by word in a run of Thai goes from one of the dictionary's words to the next, both ways, and the rules of UAX #29 decide
    /// around the run (design §4.15, "単語の移動と選択").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "abc หนึ่งคำไทย": an English word, a space, and the words หนึ่ง, คำ, and ไทย of ICU's case at line 1318.
    ///
    /// Steps:
    /// - Walk the boundaries with Words.NextBoundary from 0, and with Words.PreviousBoundary from the end; ask Words.IsBoundary
    ///   at each position.
    ///
    /// Expected:
    /// - Forward: 3, 4, 9, 11, 14. Backward: 11, 9, 4, 3, 0. IsBoundary is true at exactly 0, 3, 4, 9, 11, and 14.
    /// </remarks>
    [Fact]
    public void Words_ThaiRun_MovesByTheDictionarysWords()
    {
        const string Text = "abc \u0E2B\u0E19\u0E36\u0E48\u0E07\u0E04\u0E33\u0E44\u0E17\u0E22";
        var forward = new List<int>();
        var backward = new List<int>();
        var boundaries = new List<int>();

        for (int position = 0; position < Text.Length; )
        {
            position = Words.NextBoundary(Text, position);
            forward.Add(position);
        }

        for (int position = Text.Length; position > 0; )
        {
            position = Words.PreviousBoundary(Text, position);
            backward.Add(position);
        }

        for (int position = 0; position <= Text.Length; position++)
        {
            if (Words.IsBoundary(Text, position))
            {
                boundaries.Add(position);
            }
        }

        Assert.Equal([3, 4, 9, 11, 14], forward);
        Assert.Equal([11, 9, 4, 3, 0], backward);
        Assert.Equal([0, 3, 4, 9, 11, 14], boundaries);
    }

    /// <summary>
    /// Walking the words of a run again cuts the run once: the breaks of the last run are kept, and a walk that finds them
    /// allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Thai sentence whose words have been walked once.
    ///
    /// Steps:
    /// - 1,000 times, in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: walk its boundaries with Words.NextBoundary.
    ///
    /// Expected:
    /// - 0 bytes on this thread in every window.
    /// </remarks>
    [Fact]
    public void SteadyState_WordsInARun_AllocatesNothing()
    {
        const string Text = "\u0E2B\u0E19\u0E36\u0E48\u0E07\u0E04\u0E33\u0E44\u0E17\u0E22\u0E2A\u0E32\u0E21\u0E32\u0E23\u0E16";
        int sum = 0;

        void Run(int index)
        {
            for (int position = 0; position < Text.Length; )
            {
                position = Words.NextBoundary(Text, position);
                sum += position;
            }
        }

        Run(0);
        PerformanceAssert.DoesNotAllocate(1_000, Run);
        Assert.True(sum > 0);
    }
}
