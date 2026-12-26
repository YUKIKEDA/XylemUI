using System.Runtime.InteropServices;
#if OWN
using XylemUI.Text.Bidi;
#endif

namespace BidiEngines;

/// <summary>
/// One of the engines: a paragraph in, and its runs from left to right as one line.
/// </summary>
internal abstract class Engine
{
    /// <summary>
    /// Gets the runs of the last paragraph: the start, the length, and the level of each.
    /// </summary>
    public (int Start, int Length, int Level)[] Runs { get; protected set; } = new (int, int, int)[64];

    /// <summary>
    /// Gets a value indicating whether only the direction of a level is read, and not its number: ICU gives a text of one direction
    /// its paragraph's level, whatever the rules give its characters.
    /// </summary>
    public virtual bool DirectionOnly => false;

    /// <summary>
    /// Lays a paragraph out as one line.
    /// </summary>
    /// <param name="text">The paragraph.</param>
    /// <param name="level">0, 1, or −1 for the level its first strong character gives.</param>
    /// <returns>The number of runs.</returns>
    public abstract int Run(ReadOnlySpan<char> text, int level);

    protected void Put(int index, int start, int length, int level)
    {
        if (index == Runs.Length)
        {
            (int, int, int)[] more = new (int, int, int)[index * 2];
            Runs.CopyTo(more, 0);
            Runs = more;
        }

        Runs[index] = (start, length, level);
    }
}

#if OWN
internal sealed class OwnEngine : Engine
{
    private readonly BidiParagraph _paragraph = new();

    public override int Run(ReadOnlySpan<char> text, int level)
    {
        _paragraph.Resolve(text, level >= 0 ? level : Math.Max(0, BidiParagraph.FirstStrong(text)));
        ReadOnlySpan<BidiRun> runs = _paragraph.LineRuns(0, text.Length);
        for (int i = 0; i < runs.Length; i++)
        {
            Put(i, runs[i].Start, runs[i].Length, runs[i].Level);
        }

        return runs.Length;
    }
}
#endif

#if SHEEN
internal sealed unsafe partial class SheenEngine : Engine
{
    public override int Run(ReadOnlySpan<char> text, int level)
    {
        fixed (char* p = text)
        {
            var sequence = new Sequence
            {
                Encoding = 1,
                Text = p,
                Length = (nuint)text.Length,
            };
            nint algorithm = SBAlgorithmCreate(&sequence);
            nint paragraph = SBAlgorithmCreateParagraph(algorithm, 0, (nuint)text.Length, level >= 0 ? (byte)level : (byte)0xFE);
            nint line = SBParagraphCreateLine(paragraph, 0, (nuint)text.Length);
            int count = (int)SBLineGetRunCount(line);
            NativeRun* runs = SBLineGetRunsPtr(line);
            for (int i = 0; i < count; i++)
            {
                Put(i, (int)runs[i].Offset, (int)runs[i].Length, runs[i].Level);
            }

            SBLineRelease(line);
            SBParagraphRelease(paragraph);
            SBAlgorithmRelease(algorithm);
            return count;
        }
    }

    [LibraryImport("sheenbidi")]
    private static partial nint SBAlgorithmCreate(Sequence* sequence);

    [LibraryImport("sheenbidi")]
    private static partial nint SBAlgorithmCreateParagraph(nint algorithm, nuint offset, nuint length, byte level);

    [LibraryImport("sheenbidi")]
    private static partial nint SBParagraphCreateLine(nint paragraph, nuint offset, nuint length);

    [LibraryImport("sheenbidi")]
    private static partial nuint SBLineGetRunCount(nint line);

    [LibraryImport("sheenbidi")]
    private static partial NativeRun* SBLineGetRunsPtr(nint line);

    [LibraryImport("sheenbidi")]
    private static partial void SBLineRelease(nint line);

    [LibraryImport("sheenbidi")]
    private static partial void SBParagraphRelease(nint paragraph);

    [LibraryImport("sheenbidi")]
    private static partial void SBAlgorithmRelease(nint algorithm);

    [StructLayout(LayoutKind.Sequential)]
    private struct Sequence
    {
        public uint Encoding;
        public void* Text;
        public nuint Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRun
    {
        public nuint Offset;
        public nuint Length;
        public byte Level;
    }
}
#endif

#if ICU
internal sealed unsafe partial class IcuEngine : Engine
{
    private readonly nint _bidi = Open();

    public override bool DirectionOnly => true;

    public override int Run(ReadOnlySpan<char> text, int level)
    {
        if (text.IsEmpty)
        {
            return 0;
        }

        fixed (char* p = text)
        {
            int error = 0;
            SetParagraph(_bidi, p, text.Length, level >= 0 ? (byte)level : (byte)0xFE, null, &error);
            int count = CountRuns(_bidi, &error);
            if (error > 0)
            {
                throw new InvalidOperationException($"ubidi gave the error {error}.");
            }

            byte* levels = GetLevels(_bidi, &error);
            for (int i = 0; i < count; i++)
            {
                int start;
                int length;
                _ = GetVisualRun(_bidi, i, &start, &length);
                Put(i, start, length, levels[start]);
            }

            return count;
        }
    }

    [LibraryImport("icubidi", EntryPoint = "ubidi_open")]
    private static partial nint Open();

    [LibraryImport("icubidi", EntryPoint = "ubidi_setPara")]
    private static partial void SetParagraph(nint bidi, char* text, int length, byte level, byte* embedding, int* error);

    [LibraryImport("icubidi", EntryPoint = "ubidi_countRuns")]
    private static partial int CountRuns(nint bidi, int* error);

    [LibraryImport("icubidi", EntryPoint = "ubidi_getLevels")]
    private static partial byte* GetLevels(nint bidi, int* error);

    [LibraryImport("icubidi", EntryPoint = "ubidi_getVisualRun")]
    private static partial int GetVisualRun(nint bidi, int index, int* start, int* length);
}
#endif
