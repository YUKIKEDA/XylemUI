using System.Globalization;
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
        (string text, List<int> expected) = Marked(data);

        int[] actual = [.. new LineBreaker().Find(text).ToArray().Select(b => b.Position)];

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
    /// A text joined from four words of a script's list, with no space, breaks where the words meet.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each of Thai, Lao, Khmer, and Burmese: four words of 3 to 6 characters drawn from ICU's list of release-79.1 (with the
    ///   seed 2488), joined; a • where two meet. The icu.dll of Windows 11 (ICU 72.1) breaks each of them at the same places.
    ///
    /// Steps:
    /// - Remove the • marks; find the opportunities of the text with LineBreaker.Find.
    ///
    /// Expected:
    /// - The positions of the marks, with the end of the text.
    /// </remarks>
    /// <param name="data">The text with its breaks.</param>
    [Theory]
    [InlineData("วิชน•ปารมี•สวนีย•ถอน")]
    [InlineData("ໂອເຮນ•ການາ•ຊໍລໍ•ສະແຕມ")]
    [InlineData("រាជ•រោចន•ហិតករ•អណិកជន")]
    [InlineData("ဖီးသည်•ဌာန်•လောက•ဖန်")]
    public void LineBreaker_WordsOfTheList_BreakWhereTheyMeet(string data)
    {
        (string text, List<int> expected) = Marked(data);

        int[] actual = [.. new LineBreaker().Find(text).ToArray().Select(b => b.Position)];

        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// Letters that start no word of the list stay one piece, with the marks on them, and the words after them are found again, as
    /// in ICU's engines (design §4.15).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Words of the Thai and Lao lists with letters between them that no word starts with: ฮฮฮฮ, ฤฤฤ, ຮຮຮຮ, and ฮ่ฮ่ฮ่, whose
    ///   marks are the tone mark ่; a • at each break. The icu.dll of Windows 11 (ICU 72.1) breaks each of them at the same places.
    ///
    /// Steps:
    /// - Remove the • marks; find the opportunities of the text with LineBreaker.Find.
    ///
    /// Expected:
    /// - The positions of the marks, with the end of the text.
    /// </remarks>
    /// <param name="data">The text with its breaks.</param>
    [Theory]
    [InlineData("ไม้•ไล่•ฮฮฮฮ•ภิสัก")]
    [InlineData("ไม้•ไล่•ฤฤฤ•ภิสัก•ฉนำ")]
    [InlineData("ໂອ•ເຮນຮຮຮຮ•ການາ")]
    [InlineData("ไม้•ไล่•ฮ่ฮ่ฮ่•ภิสัก")]
    [InlineData("ไม้•ไล่•ฮ่ฮ่ฮ่ฮ่ฮ่")]
    [InlineData("ฮ่ฮ่ฮ่•ไม้ไล่")]
    public void LineBreaker_LettersNoWordStartsWith_StayOnePiece(string data)
    {
        (string text, List<int> expected) = Marked(data);

        int[] actual = [.. new LineBreaker().Find(text).ToArray().Select(b => b.Position)];

        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// The dictionary never breaks before a mark: a break inside a run falls between two clusters.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 2,000 texts of 1 to 40 characters drawn (with the seed 2488) from the letters and marks of each of the four scripts.
    ///
    /// Steps:
    /// - Find the opportunities of each text with LineBreaker.Find.
    ///
    /// Expected:
    /// - No opportunity is before a character of the general category M.
    /// </remarks>
    [Fact]
    public void LineBreaker_RandomText_NeverBreaksBeforeAMark()
    {
        var random = new Random(2488);
        var breaker = new LineBreaker();
        (char First, char Last)[] blocks = [('\u0E01', '\u0E4E'), ('\u0E81', '\u0ECE'), ('\u1780', '\u17D2'), ('\u1000', '\u103F')];
        var text = new System.Text.StringBuilder();

        for (int i = 0; i < 2_000; i++)
        {
            (char first, char last) = blocks[i % blocks.Length];
            text.Clear();
            int length = random.Next(1, 41);
            for (int k = 0; k < length; k++)
            {
                text.Append((char)random.Next(first, last + 1));
            }

            string value = text.ToString();
            foreach (LineBreakOpportunity b in breaker.Find(value))
            {
                Assert.False(
                    b.Position < value.Length
                        && char.GetUnicodeCategory(value[b.Position])
                            is UnicodeCategory.NonSpacingMark
                                or UnicodeCategory.SpacingCombiningMark
                                or UnicodeCategory.EnclosingMark,
                    $"a break before the mark at {b.Position} of \"{value}\""
                );
            }
        }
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

    /// <summary>
    /// After an edit, the runs the edit left keep their breaks and only the changed runs are cut again, and the result is the same
    /// as cutting the whole text (design §4.15, "1 字打った時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of Thai, Lao, Khmer, and Burmese sentences of ICU's cases with spaces and English words between them, and a
    ///   random generator with a fixed seed.
    ///
    /// Steps:
    /// - 2,000 times: insert, delete, or replace one character at a random place (a character of the four scripts, a space, or a
    ///   Latin letter); find the opportunities of the new text from the text before and its dictionary breaks, and, with another
    ///   breaker, from the new text alone.
    ///
    /// Expected:
    /// - The same opportunities and the same dictionary breaks each time, and fewer than half the runs cut that the cuts of the
    ///   whole texts cut: a text has four runs or more, and an edit changes one or two.
    /// </remarks>
    [Fact]
    public void LineBreaker_RandomEdits_EqualACutOfTheWholeText()
    {
        const string Alphabet =
            "\u0E01\u0E32\u0E19\u0E48\u0E2D\u0E40\u0E46\u0E2F\u0E81\u0EB2\u0E99\u0EC0\u1780\u17B6\u1793\u17D2\u1000\u102C\u1014\u103A x";
        var random = new Random(2488);
        var text = new System.Text.StringBuilder(
            "\u0E2B\u0E19\u0E36\u0E48\u0E07\u0E04\u0E33\u0E44\u0E17\u0E22\u0E2A\u0E32\u0E21\u0E32\u0E23\u0E16 and "
                + "\u0EC0\u0E88\u0EBB\u0EC9\u0EB2\u0EC0\u0EA7\u0EBB\u0EC9\u0EB2\u0E9E\u0EB2\u0EAA\u0EB2 "
                + "\u178F\u17BE\u179B\u17C4\u1780\u1798\u1780\u1796\u17B8 "
                + "\u101C\u1030\u1010\u102D\u102F\u1004\u103A\u1038\u101E\u100A\u103A"
        );
        var incremental = new LineBreaker();
        var whole = new LineBreaker();
        string previous = text.ToString();
        incremental.Find(previous);
        int[] previousBreaks = incremental.WordBreaks.ToArray();
        int cut = 0;
        int wholeCut = 0;

        for (int edit = 0; edit < 2_000; edit++)
        {
            int at = random.Next(text.Length + 1);
            int kind = text.Length < 8 ? 0 : random.Next(3);
            char c = Alphabet[random.Next(Alphabet.Length)];
            if (kind == 0)
            {
                text.Insert(at, c);
            }
            else if (at < text.Length)
            {
                text.Remove(at, 1);
                if (kind == 2)
                {
                    text.Insert(at, c);
                }
            }

            string current = text.ToString();
            LineBreakOpportunity[] found = incremental.Find(current, previous, previousBreaks).ToArray();
            int[] breaks = incremental.WordBreaks.ToArray();
            cut += incremental.RunsCut;
            LineBreakOpportunity[] expected = whole.Find(current).ToArray();
            wholeCut += whole.RunsCut;

            Assert.True(expected.SequenceEqual(found), $"edit {edit}: the opportunities of the edit differ from a cut of the whole text");
            Assert.True(whole.WordBreaks.SequenceEqual(breaks), $"edit {edit}: the dictionary breaks differ");
            previous = current;
            previousBreaks = breaks;
        }

        Assert.True(cut * 2 < wholeCut, $"{cut} runs cut in 2,000 edits, against {wholeCut} for the whole texts");
    }

    /// <summary>
    /// An edit inside one run cuts that run only, and an unchanged text cuts none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "หนึ่งคำไทย and สามารถประกอบ": two Thai runs with English between them.
    ///
    /// Steps:
    /// - Find its opportunities; find them again from the same text and its breaks; then from the text with ด้วย put at the end
    ///   of the second run.
    ///
    /// Expected:
    /// - 2 runs cut the first time, none the second, and 1 the third.
    /// </remarks>
    [Fact]
    public void LineBreaker_EditInOneRun_CutsThatRunOnly()
    {
        const string Before =
            "\u0E2B\u0E19\u0E36\u0E48\u0E07\u0E04\u0E33\u0E44\u0E17\u0E22 and \u0E2A\u0E32\u0E21\u0E32\u0E23\u0E16\u0E1B\u0E23\u0E30\u0E01\u0E2D\u0E1A";
        const string After = Before + "\u0E14\u0E49\u0E27\u0E22";
        var breaker = new LineBreaker();

        breaker.Find(Before);
        int first = breaker.RunsCut;
        int[] breaks = breaker.WordBreaks.ToArray();
        breaker.Find(Before, Before, breaks);
        int same = breaker.RunsCut;
        breaker.Find(After, Before, breaks);
        int edited = breaker.RunsCut;

        Assert.Equal(2, first);
        Assert.Equal(0, same);
        Assert.Equal(1, edited);
    }

    /// <summary>
    /// Finding the opportunities again after an edit allocates nothing: of a text that did not change, and of one whose edited run
    /// keeps its length (design §4.15, "割り当て").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Thai sentence, and the same sentence with one letter replaced; a breaker that has found both once.
    ///
    /// Steps:
    /// - 1,000 times, in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: find the opportunities of the text from itself,
    ///   then of the edit from the text, then of the text from the edit, each with the breaks of the one before.
    ///
    /// Expected:
    /// - 0 bytes on this thread in every window.
    /// </remarks>
    [Fact]
    public void SteadyState_EditedRun_AllocatesNothing()
    {
        const string Text = "\u0E2B\u0E19\u0E36\u0E48\u0E07\u0E04\u0E33\u0E44\u0E17\u0E22\u0E2A\u0E32\u0E21\u0E32\u0E23\u0E16";
        const string Edit = "\u0E2B\u0E19\u0E36\u0E48\u0E07\u0E04\u0E33\u0E44\u0E17\u0E22\u0E2A\u0E32\u0E21\u0E32\u0E19\u0E16";
        var breaker = new LineBreaker();
        breaker.Find(Text);
        int[] textBreaks = breaker.WordBreaks.ToArray();
        breaker.Find(Edit);
        int[] editBreaks = breaker.WordBreaks.ToArray();
        int sum = 0;

        void Run(int index)
        {
            sum += breaker.Find(Text, Text, textBreaks).Length;
            sum += breaker.Find(Edit, Text, textBreaks).Length;
            sum += breaker.Find(Text, Edit, editBreaks).Length;
        }

        Run(0);
        PerformanceAssert.DoesNotAllocate(1_000, Run);
        Assert.True(sum > 0);
    }

#if DEBUG
    /// <summary>
    /// A walk by word through a long run of Thai, as the screen reader's word starts of a paragraph, finds and cuts the run once: it
    /// reads the run a few times, not once a word (design §4.15, "単語の移動と選択").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A run of Thai with no space, of 1,000, 10,000, or 100,000 characters: ICU's sentence of line 1318 again and again; a
    ///   debug build.
    ///
    /// Steps:
    /// - From 0, call Words.NextBoundary with one WordRun until the end, each time from the boundary it gave. Read the characters
    ///   that finding, comparing, and cutting runs read over the walk, and the steps that searching the run's breaks took.
    ///
    /// Expected:
    /// - At most 4 characters a character of the run; a walk that found and compared the run at each word would read about
    ///   n × n / 2 over its n / 4 words.
    /// - At most 20 steps a word, more than a binary search of 100,000 breaks takes (17); a search from the first break at each word
    ///   would take about n / 8 steps a word.
    /// </remarks>
    /// <param name="length">The run's length.</param>
    [Theory]
    [InlineData(1_000)]
    [InlineData(10_000)]
    [InlineData(100_000)]
    public void Words_WalkThroughALongRun_ReadsItAFewTimes(int length)
    {
        string text = LongThai(length);
        var run = default(WordRun);
        long before = Words.RunCharactersRead;
        long stepsBefore = Words.RunBreakSteps;
        int words = 0;

        for (int position = 0; position < text.Length; words++)
        {
            position = Words.NextBoundary(text, position, ref run);
        }

        long read = Words.RunCharactersRead - before;
        long steps = Words.RunBreakSteps - stepsBefore;
        Assert.True(words > length / 10, $"{words} words");
        Assert.True(read <= 4L * length, $"{read} characters read for a run of {length} and {words} words");
        Assert.True(steps <= 20L * words, $"{steps} steps through the breaks for a run of {length} and {words} words");
    }

    /// <summary>
    /// One move by word in a long run of Thai, as a Control+Right, reads the run a few times: a held key reads it a few times a
    /// press, whatever the word it is at.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A run of Thai with no space of 100,000 characters, whose breaks this thread has cut once; a debug build.
    ///
    /// Steps:
    /// - At 100 positions through the run: call Words.AtOrBefore at the position, then Words.NextBoundary from it with a new WordRun,
    ///   as a move by word does. Read the characters that finding, comparing, and cutting runs read, and the steps that searching
    ///   the run's breaks took.
    ///
    /// Expected:
    /// - At most 6 characters a character of the run for each move.
    /// - At most 40 steps through the breaks for each move: two binary searches of the run's breaks.
    /// </remarks>
    [Fact]
    public void Words_MoveInALongRun_ReadsItAFewTimesAPress()
    {
        string text = LongThai(100_000);
        Words.NextBoundary(text, 0);

        for (int k = 1; k <= 100; k++)
        {
            int position = k * (text.Length - 1) / 100;
            long before = Words.RunCharactersRead;
            long stepsBefore = Words.RunBreakSteps;
            var run = default(WordRun);
            Words.NextBoundary(text, Words.AtOrBefore(text, position), ref run);
            long read = Words.RunCharactersRead - before;
            long steps = Words.RunBreakSteps - stepsBefore;
            Assert.True(read <= 6L * text.Length, $"{read} characters read for a move at {position}");
            Assert.True(steps <= 40, $"{steps} steps through the breaks for a move at {position}");
        }
    }
#endif

    // A text with a • at each break, without them, and the positions of its breaks: those of the marks, less the start, with the
    // end of the text.
    private static (string Text, List<int> Breaks) Marked(string data)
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

        return (text.ToString(), expected);
    }

    // A run of Thai of a length: ICU's sentence of line 1318 again and again, cut at the length.
    private static string LongThai(int length)
    {
        const string Sentence =
            "\u0E2B\u0E19\u0E36\u0E48\u0E07\u0E04\u0E33\u0E44\u0E17\u0E22\u0E2A\u0E32\u0E21\u0E32\u0E23\u0E16\u0E1B\u0E23\u0E30\u0E01\u0E2D\u0E1A\u0E14\u0E49\u0E27\u0E22\u0E2B\u0E25\u0E32\u0E22\u0E1E\u0E22\u0E32\u0E07\u0E04\u0E4C";
        var text = new System.Text.StringBuilder(length + Sentence.Length);
        while (text.Length < length)
        {
            text.Append(Sentence);
        }

        return text.ToString(0, length);
    }
}
