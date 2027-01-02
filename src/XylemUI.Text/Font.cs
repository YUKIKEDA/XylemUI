using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Text;
using XylemUI.Text.Interop;

namespace XylemUI.Text;

/// <summary>
/// A font file in memory, opened for shaping (HarfBuzz); a rasterizer (<see cref="IGlyphRasterizer"/>) draws its glyphs from the
/// same bytes (<see cref="Data"/>, design §4.1, §4.5, §5.0.3).
/// </summary>
/// <remarks>
/// Bytes given in memory are copied once into a pinned array; an app font's bytes are pinned where the app gave them, not copied
/// (design §4.5, "App fonts"); a font file is mapped read-only (<see cref="FromFile"/>). HarfBuzz
/// and the rasterizer read the bytes in place while the font is open. A font belongs to one thread (the UI thread); its HarfBuzz
/// objects are not shared across threads here, except by the atlas's workers, which run while the UI thread waits for them.
/// <para>
/// A font the OS's font provider opened from a file can be closed and opened again (design §4.5, "使っていないフォントを閉じる"):
/// <see cref="CloseContents"/> drops the mapping and the HarfBuzz objects but keeps the font, and the next read of its contents
/// (<see cref="Data"/>, <see cref="HarfBuzzFace"/>, <see cref="HarfBuzzFont"/>) maps the same file again. A font the OS removed
/// (<see cref="Retire"/>) is a font without glyphs from then on. Only <see cref="Dispose"/> makes a read throw.
/// </para>
/// </remarks>
public sealed unsafe class Font : IDisposable
{
    private const int Open = 0;
    private const int Closed = 1;
    private const int Empty = 2;
    private const int Disposed = 3;

    private const uint HeadTag = ('h' << 24) | ('e' << 16) | ('a' << 8) | 'd';
    private const int HeadXMinOffset = 36;
    private const int HeadYMinOffset = 38;
    private const int HeadXMaxOffset = 40;
    private const int HeadYMaxOffset = 42;

    private static int _nextId;

    // Taken by the reads that open a closed font again: the atlas's workers may read the same font at once.
    private readonly Lock _reopening = new();

    // The bytes the libraries read: a read-only view of a mapped file, or a pinned copy, dropped when the contents close.
    private MemoryMappedFile? _mapping;
    private MemoryMappedViewAccessor? _view;
    private byte[]? _data;
    private byte* _bytes;
    private int _length;
    private bool _acquired;
    private nint _blob;
    private nint _face;
    private nint _font;

    // Open, Closed, Empty, or Disposed: written last, under _reopening when a closed font opens again, so that a read that sees Open
    // sees the contents too.
    private volatile int _state;

    // The clock that stamps the reads of a font that can be closed (design §4.5, "使っている、の見方"); null for the others.
    private TimeProvider? _clock;
    private long _lastRead;

    // The glyphs whose ink box is in the reach, a bit for each; empty until a long line is drawn in part.
    private ulong[] _covered = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Font"/> class from the bytes of a TrueType or OpenType font.
    /// </summary>
    /// <param name="data">The font file.</param>
    /// <param name="faceIndex">
    /// The face to open in a font collection (a <c>.ttc</c> file, such as several Windows Japanese fonts); 0 for a single font.
    /// </param>
    /// <exception cref="ArgumentException">The bytes are empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="faceIndex"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">HarfBuzz could not open the font, or the file has no such face.</exception>
    public Font(ReadOnlySpan<byte> data, int faceIndex = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(faceIndex);
        if (data.IsEmpty)
        {
            throw new ArgumentException("The font data is empty.", nameof(data));
        }

        _data = GC.AllocateUninitializedArray<byte>(data.Length, pinned: true);
        data.CopyTo(_data);

        // The array is pinned for its lifetime, so the pointer the libraries keep stays valid until Dispose.
        Id = Interlocked.Increment(ref _nextId);
        FamilyName = OpenFirst((byte*)Unsafe.AsPointer(ref _data[0]), _data.Length, faceIndex);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Font"/> class over bytes that its caller keeps at the same address for as long
    /// as the font is used, without copying them: an app font's file, pinned for the process (design §4.5, "App fonts").
    /// </summary>
    /// <param name="pointer">The first byte of the font file.</param>
    /// <param name="length">The length of the font file in bytes.</param>
    /// <param name="faceIndex">The face to open.</param>
    /// <exception cref="InvalidOperationException">HarfBuzz could not open the font, or the file has no such face.</exception>
    internal Font(byte* pointer, int length, int faceIndex)
    {
        Id = Interlocked.Increment(ref _nextId);
        FamilyName = OpenFirst(pointer, length, faceIndex);
    }

    private Font(string path, MemoryMappedFile mapping, MemoryMappedViewAccessor view, long length, int faceIndex)
    {
        FilePath = path;
        _mapping = mapping;
        _view = view;
        Id = Interlocked.Increment(ref _nextId);
        byte* pointer = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
        _acquired = true;
        try
        {
            FamilyName = OpenFirst(pointer + view.PointerOffset, checked((int)length), faceIndex);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Opens a font file by mapping it read-only, without copying it: the pages are the file's, shared with other mappings of it
    /// (DirectWrite maps the OS's fonts too), and only the parts the libraries read are loaded.
    /// </summary>
    /// <param name="path">The font file.</param>
    /// <param name="faceIndex">The face to open in a font collection (a <c>.ttc</c> file); 0 for a single font.</param>
    /// <returns>The font, which unmaps the file when disposed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="faceIndex"/> is negative.</exception>
    /// <exception cref="IOException">The file could not be opened or mapped.</exception>
    /// <exception cref="InvalidOperationException">HarfBuzz could not open the font, or the file has no such face.</exception>
    public static Font FromFile(string path, int faceIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfNegative(faceIndex);

        (MemoryMappedFile mapping, MemoryMappedViewAccessor view, long length) = Map(path);
        try
        {
            return new Font(Path.GetFullPath(path), mapping, view, length, faceIndex);
        }
        catch
        {
            view.Dispose();
            mapping.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets an id unique to this font in the process, for caches keyed by font.
    /// </summary>
    public int Id { get; }

    /// <summary>
    /// Gets the family name the font gives itself, read from its <c>name</c> table in FreeType's order (the WWS family, the
    /// typographic family, then the family, design §5.0.3); empty when it gives none.
    /// </summary>
    public string FamilyName { get; }

    /// <summary>
    /// Gets the full path of the font file, for a font opened with <see cref="FromFile"/>; <see langword="null"/> for a font
    /// opened from bytes. A rasterizer can open the file itself, so that the OS shares what it makes of the font with other
    /// processes (DirectWrite does for a file, not for bytes in memory, design §5.0.3).
    /// </summary>
    public string? FilePath { get; }

    /// <summary>
    /// Gets the face of the font file this font opened; 0 for a single font.
    /// </summary>
    public int FaceIndex { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the font was disposed.
    /// </summary>
    public bool IsDisposed => _state == Disposed;

    /// <summary>
    /// Gets a value indicating whether the font has no glyphs: the OS removed it, or it was closed and its file could not be opened
    /// again (design §4.5, "アプリが直に持つ <c>Font</c>"). Its reads give HarfBuzz's empty face and font and no bytes.
    /// </summary>
    internal bool IsEmpty => _state == Empty;

    /// <summary>
    /// Gets a value indicating whether the font's contents are closed until the next read opens them again.
    /// </summary>
    internal bool IsClosed => _state == Closed;

    /// <summary>
    /// Gets or sets the timestamp (<see cref="TimeProvider.GetTimestamp"/> of the font's clock) of the last read of its contents;
    /// 0 when they were not read since it was made closable.
    /// </summary>
    internal long LastRead
    {
        get => Volatile.Read(ref _lastRead);
        set => Volatile.Write(ref _lastRead, value);
    }

    /// <summary>
    /// Gets the bytes of the font file. They are pinned or mapped, so they stay at the same address while the font is open: a
    /// rasterizer may hand that address to the OS without a copy, and must not keep it past the work it reads them for. A closed
    /// font maps its file again (design §4.5, "開き直す"); a font without glyphs gives no bytes.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The font was disposed.</exception>
    public ReadOnlySpan<byte> Data
    {
        get
        {
            Read();
            return new ReadOnlySpan<byte>(_bytes, _length);
        }
    }

    /// <summary>
    /// Gets the pinned copy of the bytes a font made from bytes in memory holds: tests check that it goes with the font.
    /// </summary>
    internal byte[]? PinnedBytes => _data;

    /// <summary>
    /// Gets the font's units per em; shaped advances and offsets are in these units.
    /// </summary>
    public int UnitsPerEm { get; private set; }

    /// <summary>
    /// Gets the distance from the baseline up to the top of the font's line, in font units (HarfBuzz's horizontal font extents,
    /// design §3.2, "Text leaves").
    /// </summary>
    public int Ascent { get; private set; }

    /// <summary>
    /// Gets the distance from the baseline down to the bottom of the font's line, in font units; positive below the baseline.
    /// </summary>
    public int Descent { get; private set; }

    /// <summary>
    /// Gets the space the font asks for between two lines, in font units.
    /// </summary>
    public int LineGap { get; private set; }

    /// <summary>
    /// Gets how far left of its origin a glyph of the font can draw, in ems, for the glyphs given to <see cref="Cover"/>. It starts
    /// with the box of all glyphs in the font's <c>head</c> table and one em more, and grows where a glyph reaches farther than the
    /// table says. Infinity where the table tells no box.
    /// </summary>
    internal float ReachLeft { get; private set; }

    /// <summary>
    /// Gets how far right of its origin a glyph of the font can draw, in ems, as <see cref="ReachLeft"/>.
    /// </summary>
    internal float ReachRight { get; private set; }

    /// <summary>
    /// Gets how far above its origin a glyph of the font can draw, in ems, as <see cref="ReachLeft"/>.
    /// </summary>
    internal float ReachUp { get; private set; }

    /// <summary>
    /// Gets how far below its origin a glyph of the font can draw, in ems, as <see cref="ReachLeft"/>.
    /// </summary>
    internal float ReachDown { get; private set; }

    /// <summary>
    /// Makes <see cref="ReachLeft"/> and the three others cover a glyph's own ink box, which is read once for each glyph.
    /// </summary>
    /// <param name="glyph">The glyph's index in the font.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Cover(uint glyph)
    {
        ulong[] covered = _covered;
        uint word = glyph >> 6;
        if (word >= (uint)covered.Length || (covered[word] & (1UL << (int)(glyph & 63))) == 0)
        {
            CoverNew(glyph);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CoverNew(uint glyph)
    {
        HarfBuzz.GlyphExtents extents;
        if (HarfBuzz.FontGetGlyphExtents(HarfBuzzFont, glyph, &extents) == 0)
        {
            ReachEverywhere();
        }
        else
        {
            // The height goes down from the top, so it is negative.
            ReachLeft = MathF.Max(ReachLeft, -extents.XBearing / (float)UnitsPerEm);
            ReachRight = MathF.Max(ReachRight, (extents.XBearing + extents.Width) / (float)UnitsPerEm);
            ReachUp = MathF.Max(ReachUp, extents.YBearing / (float)UnitsPerEm);
            ReachDown = MathF.Max(ReachDown, -(extents.YBearing + extents.Height) / (float)UnitsPerEm);
        }

        // Through HarfBuzzFace, which opens closed contents again (design §4.5, "開き直す"); a font without glyphs has no glyph to mark,
        // and its reach stays infinite from the extents it has not.
        if (_covered.Length == 0)
        {
            _covered = new ulong[(HarfBuzz.FaceGetGlyphCount(HarfBuzzFace) + 63) / 64];
        }

        uint word = glyph >> 6;
        if (word < (uint)_covered.Length)
        {
            _covered[word] |= 1UL << (int)(glyph & 63);
        }
    }

    /// <summary>
    /// Gets the lines of a text decoration as the font asks for them, in font units (design §4.8).
    /// </summary>
    internal DecorationMetrics Decorations { get; private set; }

    /// <summary>
    /// Gets or sets what the font gives the trimming of punctuation (design §4.14), read the first time a text with punctuation is
    /// shaped in it. Threads that shape at once may each read it; each reads the same.
    /// </summary>
    internal LineBreak.FontPunctuation? Punctuation { get; set; }

    /// <summary>
    /// Gets or sets what the font gives the trimming of punctuation in the upright runs of vertical text (design §4.16), as
    /// <see cref="Punctuation"/>.
    /// </summary>
    internal LineBreak.FontPunctuation? UprightPunctuation { get; set; }

    /// <summary>
    /// Gets the HarfBuzz face, whose tables the font reads.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The font was disposed.</exception>
    internal nint HarfBuzzFace
    {
        get
        {
            Read();
            return _state == Empty ? HarfBuzz.FaceGetEmpty() : _face;
        }
    }

    /// <summary>
    /// Gets the HarfBuzz font, scaled to font units.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The font was disposed.</exception>
    internal nint HarfBuzzFont
    {
        get
        {
            Read();
            return _state == Empty ? HarfBuzz.FontGetEmpty() : _font;
        }
    }

    /// <summary>
    /// Releases the HarfBuzz objects and the bytes. Reading the font's contents afterwards throws.
    /// </summary>
    public void Dispose()
    {
        ReleaseContents();
        _state = Disposed;
    }

    /// <summary>
    /// Makes a font opened from a file closable (design §4.5, "閉じる物"): its reads stamp <see cref="LastRead"/> with
    /// <paramref name="clock"/>, and <see cref="CloseContents"/> may close it. The OS's font provider does this for the fonts it opens.
    /// </summary>
    /// <param name="clock">The clock that stamps the reads.</param>
    /// <exception cref="InvalidOperationException">The font was not opened from a file.</exception>
    internal void MakeClosable(TimeProvider clock)
    {
        if (FilePath is null)
        {
            throw new InvalidOperationException("Only a font opened from a file can be closed and opened again.");
        }

        _clock = clock;
        LastRead = clock.GetTimestamp();
    }

    /// <summary>
    /// Closes the contents of a closable font, which the next read opens again: the mapping of the file and the HarfBuzz objects go,
    /// the font and its metrics stay. Call it on the thread that uses the font, outside the atlas's work. Does nothing to a font
    /// that is not open.
    /// </summary>
    /// <exception cref="InvalidOperationException">The font is not closable (<see cref="MakeClosable"/>).</exception>
    internal void CloseContents()
    {
        if (_clock is null)
        {
            throw new InvalidOperationException("The font is not closable.");
        }

        lock (_reopening)
        {
            if (_state != Open)
            {
                return;
            }

            _state = Closed;
            ReleaseContents();
        }
    }

    /// <summary>
    /// Closes the contents of a font the OS removed and makes it a font without glyphs (design §4.5, "退いたフォント"): its file is
    /// gone or holds another font, so it is not opened again. Does nothing to a disposed font.
    /// </summary>
    internal void Retire()
    {
        lock (_reopening)
        {
            if (_state == Disposed)
            {
                return;
            }

            _state = Empty;
            ReleaseContents();
        }
    }

    // Stamps a read of the contents, and opens a closed font again first.
    private void Read()
    {
        if (_state != Open)
        {
            ReadNotOpen();
        }

        if (_clock is { } clock)
        {
            _lastRead = clock.GetTimestamp();
        }
    }

    private void ReadNotOpen()
    {
        ObjectDisposedException.ThrowIf(_state == Disposed, this);
        if (_state != Closed)
        {
            return;
        }

        lock (_reopening)
        {
            if (_state == Closed)
            {
                Reopen();
            }
        }
    }

    // Maps the font's file again and opens HarfBuzz over it, under _reopening. A file that is gone, or that no longer has the face,
    // makes the font one without glyphs; its metrics stay the ones it was opened with.
    private void Reopen()
    {
        try
        {
            (_mapping, _view, long length) = Map(FilePath!);
            byte* pointer = null;
            _view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
            _acquired = true;
            if (!OpenContents(pointer + _view.PointerOffset, checked((int)length), FaceIndex))
            {
                ReleaseContents();
                _state = Empty;
                return;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            // A file that is gone or cannot be read (IOException, UnauthorizedAccessException), one that was emptied (ArgumentException
            // from Map), or one too long for a span (OverflowException).
            ReleaseContents();
            _state = Empty;
            return;
        }

        _state = Open;
    }

    // Maps a font file read-only. The length is read from the handle that is mapped, which lets no one else write the file, so the
    // file cannot shrink between the two (Issue #1174).
    private static (MemoryMappedFile Mapping, MemoryMappedViewAccessor View, long Length) Map(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        MemoryMappedFile? mapping = null;
        try
        {
            long length = file.Length;
            if (length == 0)
            {
                throw new ArgumentException("The font file is empty.", nameof(path));
            }

            mapping = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);
            return (mapping, mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read), length);
        }
        catch
        {
            if (mapping is null)
            {
                file.Dispose();
            }
            else
            {
                mapping.Dispose();
            }

            throw;
        }
    }

    // Releases the HarfBuzz objects and the bytes, and leaves the state to the caller.
    private void ReleaseContents()
    {
        _bytes = null;
        _length = 0;
        if (_font != 0)
        {
            HarfBuzz.FontDestroy(_font);
            _font = 0;
        }

        if (_face != 0)
        {
            HarfBuzz.FaceDestroy(_face);
            _face = 0;
        }

        if (_blob != 0)
        {
            HarfBuzz.BlobDestroy(_blob);
            _blob = 0;
        }

        // The libraries are done with the bytes: the view can go.
        if (_acquired)
        {
            _view!.SafeMemoryMappedViewHandle.ReleasePointer();
            _acquired = false;
        }

        _view?.Dispose();
        _mapping?.Dispose();
        _view = null;
        _mapping = null;

        // A cache keyed by the font (a glyph atlas) may keep the font after it is disposed, but not its bytes.
        _data = null;
    }

    // Opens HarfBuzz over bytes that stay valid until the contents close, reads the metrics, and returns the family name.
    private string OpenFirst(byte* pointer, int length, int faceIndex)
    {
        if (!OpenContents(pointer, length, faceIndex))
        {
            bool noFace = _face == 0;
            Dispose();
            throw new InvalidOperationException(
                noFace ? $"The font file has no face {faceIndex}." : $"HarfBuzz could not open face {faceIndex} of the font."
            );
        }

        UnitsPerEm = (int)HarfBuzz.FaceGetUpem(_face);
        HarfBuzz.FontExtents extents;
        _ = HarfBuzz.FontGetHExtents(_font, &extents);
        Ascent = extents.Ascender;
        Descent = -extents.Descender;
        LineGap = extents.LineGap;
        Decorations = new DecorationMetrics(
            Metric(HarfBuzz.MetricsUnderlineOffset),
            Metric(HarfBuzz.MetricsUnderlineSize),
            Metric(HarfBuzz.MetricsStrikeoutOffset),
            Metric(HarfBuzz.MetricsStrikeoutSize),
            Metric(HarfBuzz.MetricsXHeight)
        );
        ReadReach();
        return FontNames.Family(_face);
    }

    // Opens HarfBuzz over bytes that stay valid until the contents close; false when the file has no such face or HarfBuzz cannot
    // read it. HarfBuzz opens any bytes and any index: an empty face for what it cannot read, and the only face of a single font
    // for every index. So the index is checked against the file's faces, and a face without glyphs is no font.
    private bool OpenContents(byte* pointer, int length, int faceIndex)
    {
        _bytes = pointer;
        _length = length;
        FaceIndex = faceIndex;
        _blob = HarfBuzz.BlobCreate(pointer, (uint)length, HarfBuzz.MemoryModeReadOnly, null, null);
        if ((uint)faceIndex >= HarfBuzz.FaceCount(_blob))
        {
            return false;
        }

        _face = HarfBuzz.FaceCreate(_blob, (uint)faceIndex);
        if (HarfBuzz.FaceGetGlyphCount(_face) == 0)
        {
            return false;
        }

        _font = HarfBuzz.FontCreate(_face);

        // Positions in font units: the caller scales them to the size it draws at.
        int unitsPerEm = (int)HarfBuzz.FaceGetUpem(_face);
        HarfBuzz.FontSetScale(_font, unitsPerEm, unitsPerEm);
        return true;
    }

    private void ReachEverywhere()
    {
        ReachLeft = float.PositiveInfinity;
        ReachRight = float.PositiveInfinity;
        ReachUp = float.PositiveInfinity;
        ReachDown = float.PositiveInfinity;
    }

    // The box of all glyphs from the font's head table (OpenType 1.9.1, "head": xMin, yMin, xMax, and yMax).
    private void ReadReach()
    {
        ReachEverywhere();
        nint table = HarfBuzz.FaceReferenceTable(_face, HeadTag);
        try
        {
            uint length;
            byte* data = HarfBuzz.BlobGetData(table, &length);
            if (length < HeadYMaxOffset + 2)
            {
                return;
            }

            var head = new ReadOnlySpan<byte>(data, (int)length);
            int left = BinaryPrimitives.ReadInt16BigEndian(head[HeadXMinOffset..]);
            int right = BinaryPrimitives.ReadInt16BigEndian(head[HeadXMaxOffset..]);
            if (left < right)
            {
                ReachLeft = 1 + Math.Max(0, -left / (float)UnitsPerEm);
                ReachRight = 1 + Math.Max(0, right / (float)UnitsPerEm);
            }

            int bottom = BinaryPrimitives.ReadInt16BigEndian(head[HeadYMinOffset..]);
            int top = BinaryPrimitives.ReadInt16BigEndian(head[HeadYMaxOffset..]);
            if (bottom < top)
            {
                ReachUp = 1 + Math.Max(0, top / (float)UnitsPerEm);
                ReachDown = 1 + Math.Max(0, -bottom / (float)UnitsPerEm);
            }
        }
        finally
        {
            HarfBuzz.BlobDestroy(table);
        }
    }

    /// <summary>
    /// Returns a value indicating whether the font's character map gives <paramref name="codePoint"/> a glyph.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> when the font has a glyph for it.</returns>
    /// <exception cref="ObjectDisposedException">The font was disposed.</exception>
    internal bool HasGlyph(int codePoint) => TryGetGlyph(codePoint, out _);

    /// <summary>
    /// Gets the glyph the font's character map gives <paramref name="codePoint"/>, before any substitution.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="glyph">The glyph's id; 0 when there is none.</param>
    /// <returns><see langword="true"/> when the font has a glyph for it.</returns>
    /// <exception cref="ObjectDisposedException">The font was disposed.</exception>
    internal bool TryGetGlyph(int codePoint, out uint glyph)
    {
        uint found = 0;
        bool has = HarfBuzz.FontGetNominalGlyph(HarfBuzzFont, (uint)codePoint, &found) != 0;
        glyph = has ? found : 0;
        return has;
    }

    /// <summary>
    /// Returns the advance of the glyph the font's character map gives a code point, in ems, with no shaping: no kerning, no
    /// ligature, no other glyph of the font's features; <see langword="null"/> when the map gives it none.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>The advance in ems, or <see langword="null"/>.</returns>
    /// <exception cref="ObjectDisposedException">The font was disposed.</exception>
    internal float? NominalAdvance(int codePoint)
    {
        uint glyph;
        nint font = HarfBuzzFont;
        return HarfBuzz.FontGetNominalGlyph(font, (uint)codePoint, &glyph) != 0
            ? HarfBuzz.FontGetGlyphHAdvance(font, glyph) / (float)UnitsPerEm
            : null;
    }

    // A metric of the font's tables in font units (y up), or null when the font has none.
    private int? Metric(uint tag)
    {
        int position;
        return HarfBuzz.OtMetricsGetPosition(_font, tag, &position) != 0 ? position : null;
    }
}

/// <summary>
/// The decoration lines a font asks for, in font units with y up, as HarfBuzz reads them from its <c>post</c> and <c>OS/2</c>
/// tables (<c>hb_ot_metrics_get_position</c>); <see langword="null"/> where the font has no value.
/// </summary>
/// <param name="UnderlineOffset">The top of the underline from the baseline: negative below it (OpenType's <c>post.underlinePosition</c>).</param>
/// <param name="UnderlineSize">The underline's thickness.</param>
/// <param name="StrikeoutOffset">The top of the line through from the baseline (<c>OS/2.yStrikeoutPosition</c>).</param>
/// <param name="StrikeoutSize">The line through's thickness.</param>
/// <param name="XHeight">The height of a lower-case x.</param>
internal readonly record struct DecorationMetrics(int? UnderlineOffset, int? UnderlineSize, int? StrikeoutOffset, int? StrikeoutSize, int? XHeight)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DecorationMetrics";
        }

        var text = RecordText.Begin("DecorationMetrics");
        return RecordText.End(text, PrintMembers(text));
    }
}
