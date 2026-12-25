using System.Text;

namespace XylemUI.DevToolsTests;

// The lines the tools read from their pipe (design §12.6, "話し方"): whole ones, however the bytes arrive, and none longer than the limit.
public sealed class LineReaderTests
{
    /// <summary>
    /// Lines come out whole when the bytes arrive one at a time, and when several arrive at once; what follows the last end is no line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A stream of "ab", an empty line, "cde", and "rest" with no line end; one that gives 1 byte a read, and one that gives all.
    ///
    /// Steps:
    /// - Read until the end.
    ///
    /// Expected:
    /// - "ab", "", "cde", then the end, from both.
    /// </remarks>
    /// <param name="chunk">The most bytes a read gives.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    public async Task ReadAsync_GivesWholeLines(int chunk)
    {
        var reader = new LineReader(new ChunkStream(Encoding.UTF8.GetBytes("ab\n\ncde\nrest"), chunk), limit: 10);

        Assert.Equal("ab", await LineAsync(reader));
        Assert.Equal(string.Empty, await LineAsync(reader));
        Assert.Equal("cde", await LineAsync(reader));
        Assert.Null(await LineAsync(reader));
    }

    /// <summary>
    /// A line of the limit's length is read, also when the buffer has to grow to it, and one byte more is too long, whether its end
    /// has arrived or not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A limit of 5,000 bytes, more than the reader's first buffer.
    ///
    /// Steps:
    /// - Read a line of 5,000 bytes; one of 5,001 with its end; and 5,001 bytes with no end.
    ///
    /// Expected:
    /// - The line; then too long, twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task ReadAsync_ALineOverTheLimit_IsTooLong()
    {
        string longest = new('x', 5_000);

        Assert.Equal(longest, await LineAsync(new LineReader(new ChunkStream(Encoding.UTF8.GetBytes(longest + "\n"), 700), 5_000)));
        foreach (string over in (string[])[longest + "x\n", longest + "x"])
        {
            var reader = new LineReader(new ChunkStream(Encoding.UTF8.GetBytes(over), 700), 5_000);
            (LineStatus status, _) = await reader.ReadAsync(TestContext.Current.CancellationToken);
            Assert.Equal(LineStatus.TooLong, status);
        }
    }

    private static async Task<string?> LineAsync(LineReader reader)
    {
        (LineStatus status, ReadOnlyMemory<byte> line) = await reader.ReadAsync(TestContext.Current.CancellationToken);
        Assert.NotEqual(LineStatus.TooLong, status);
        return status == LineStatus.Line ? Encoding.UTF8.GetString(line.Span) : null;
    }

    // A stream that gives at most so many bytes a read, as a pipe may.
    private sealed class ChunkStream(byte[] bytes, int chunk) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(chunk, buffer.Length)], cancellationToken);
    }
}
