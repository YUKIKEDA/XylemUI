using System.Runtime.InteropServices;
using System.Text;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Text;
using XylemUI.Text.Unicode;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Platform.Windows.Com;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The fonts of Windows for a text, found by DirectWrite's system font fallback a range at a time (design §4.5, roadmap row F1).
/// </summary>
/// <remarks>
/// A font DirectWrite returns is opened once from its file and face index, mapped without a copy (<see cref="Font.FromFile"/>),
/// and kept until the provider is disposed, or until the OS removes it. A font whose file is not on the disk (a cloud font Windows
/// has not downloaded) counts as no font, so its characters get the bundled font. Used on one thread, as <see cref="Font"/> is.
/// <para>
/// A provider made with the UI thread's synchronization context follows the OS's fonts while the app runs (design §4.5, "OS のフォント
/// の変化"): it waits for the expiration event of DirectWrite's system collection (<c>IDWriteFontCollection3::GetExpirationEvent</c>)
/// on the thread pool's wait thread, and on the UI thread takes the collection and the fallback again and raises
/// <see cref="FontsChanged"/>. The fonts it had opened are retired then: one a later resolve chooses again comes back, and Core closes
/// the others once every window drew (<see cref="IRetiringFontProvider"/>).
/// </para>
/// <para>
/// The fonts an app registered (<see cref="AppFontSet"/>, design §4.5, "App fonts") are a collection of their own, made from their
/// bytes in memory without a copy (<c>IDWriteInMemoryFontFileLoader</c> and a font set, as GPUI's <c>add_fonts</c> makes it). A
/// request for a family registered there passes that collection to <c>MapCharacters</c> as the base collection, so the registered
/// font comes before the OS's family of the same name, and the characters it lacks go to the system's fallback.
/// </para>
/// </remarks>
public sealed unsafe class DirectWriteFontProvider : IFontProvider, IRetiringFontProvider, IDisposable
{
    // The emoji font of Windows, which draws the characters that are emoji (design §4.5, "The font of an emoji"). MapCharacters, asked
    // for the UI font, gives a text font for some of them, and none for the emoji of the newest Unicode this font has.
    private const string EmojiFamily = "Segoe UI Emoji";
    private const int GrinningFace = 0x1F600;
    private const int ZeroWidthJoiner = 0x200D;
    private const int EmojiSelector = 0xFE0F;

    // How long the first try after a failure to take the collection waits, and the longest wait: each failure doubles it.
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LastRetry = TimeSpan.FromMinutes(1);

    // The fonts DirectWrite returned, by the reference key of the font's file (the local loader's key holds the path) and the
    // face index, compared in place so that finding one allocates nothing. DirectWrite returns a new IDWriteFont for every match
    // (a cache by the pointer missed every time and a split of a short text allocated 260 bytes, Windows 11 26300), so the
    // pointer cannot be the key. The list holds one entry per font file and face used, a few dozen at most.
    private readonly List<(byte[] Key, uint Face, Font Font)> _fonts = [];

    // The fonts opened before the last change of the OS's fonts and not chosen again since, and the same fonts alone, which Core
    // reads (design §4.5, "退いたフォント").
    private readonly List<(byte[] Key, uint Face, Font Font)> _retired = [];
    private readonly List<Font> _retiredFonts = [];

    // The UI thread's context the change is posted to, and what the wait waits on; both null for a provider that does not follow
    // the OS's fonts.
    private readonly SynchronizationContext? _changes;
    private readonly Func<WaitHandle?>? _expiration;
    private readonly SendOrPostCallback _onExpiredOnUiThread;
    private readonly Dictionary<TextLanguage, char[]> _locales = [];

    // What DirectWrite picked for the characters asked about, and the generation of the app's fonts it was picked in.
    private readonly FontPicks _picks = new();
    private readonly char[] _defaultFamily;

    // The app font files given to the in-memory loader (IDWriteFontFile*) and their reference keys, by the index of the file in
    // AppFontSet.Files. Each file is given once: another reference to the same bytes gets another key.
    private readonly List<nint> _appFiles = [];
    private readonly List<byte[]> _appKeys = [];
    private IDWriteFactory5* _factory;
    private IDWriteInMemoryFontFileLoader* _loader;
    private IDWriteFontCollection1* _appCollection;
    private int _appGeneration;
    private int _picksGeneration;
    private IDWriteFontFallback* _fallback;
    private IDWriteFontCollection* _collection;
    private IDWriteTextAnalysisSource* _sourcePointer;

    // The wait for the next change and the handle it waits on, while one is registered.
    private RegisteredWaitHandle? _wait;
    private WaitHandle? _waitHandle;

    // After the collection could not be taken again: the timer that tries again, and how long the next try waits. The expired
    // event stays set, so waiting on it again would post at once, again and again.
    private ITimer? _retry;
    private TimeSpan _retryDelay = FirstRetry;

    // The emoji font of Windows once DirectWrite gave it, with its scale; null until then, and where Windows has none.
    private Font? _emoji;
    private float _emojiScale;

    // The families of the system collection, by the language of their shown names, made on the first read of each language. Made
    // on the first read too: a dictionary made in the constructor kept IReadOnlyList<T> for every array type in an app that never
    // reads the list (+12,288 B in HelloWindow's NativeAOT executable, which used IReadOnlyList<T> nowhere before).
    private Dictionary<TextLanguage, IReadOnlyList<FontFamilyName>>? _families;

    /// <summary>
    /// Initializes a new instance of the <see cref="DirectWriteFontProvider"/> class with the system's font fallback and fonts.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// DirectWrite could not create the factory, the fallback, or the collection (every Windows 11 has them).
    /// </exception>
    public DirectWriteFontProvider()
        : this(null, null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="DirectWriteFontProvider"/> class that follows the OS's fonts: a change is posted
    /// to <paramref name="changes"/>, the UI thread's context.
    /// </summary>
    /// <param name="changes">The context of the thread the provider is used on; <see langword="null"/> to follow nothing.</param>
    /// <param name="expiration">What is waited on for a change, taken again after each; the system collection's expiration
    /// event when not given; the provider disposes each handle after its wait. The tests give an event of their own (design §4.5,
    /// "OS のフォントの変化").</param>
    /// <exception cref="InvalidOperationException">
    /// DirectWrite could not create the factory, the fallback, or the collection (every Windows 11 has them).
    /// </exception>
    internal DirectWriteFontProvider(SynchronizationContext? changes, Func<WaitHandle?>? expiration = null)
    {
        _changes = changes;
        _expiration = changes is null ? null : expiration ?? new Func<WaitHandle?>(ExpirationEvent);
        _onExpiredOnUiThread = static state => ((DirectWriteFontProvider)state!).Refresh();
        DefaultFamily = SystemUiFontFamily();
        _defaultFamily = GC.AllocateArray<char>(DefaultFamily.Length + 1, pinned: true);
        DefaultFamily.CopyTo(_defaultFamily);
        try
        {
            IDWriteFactory5* factory;
            Guid iid = IID.IID_IDWriteFactory5;
            ThrowIfFailed(DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &iid, (IUnknown**)&factory), "DWriteCreateFactory");
            _factory = factory;
            IDWriteFontFallback* fallback;
            ThrowIfFailed(_factory->GetSystemFontFallback(&fallback), "IDWriteFactory2::GetSystemFontFallback");
            _fallback = fallback;
            IDWriteFontCollection* collection;
            ThrowIfFailed(_factory->GetSystemFontCollection(&collection, BOOL.FALSE), "IDWriteFactory::GetSystemFontCollection");
            _collection = collection;
            _sourcePointer = TextAnalysisSource.Create();
            Wait();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public event Action? FontsChanged;

    /// <summary>
    /// Gets the clock of the tries after a failure to take the system collection again; the system's unless a test gives its own.
    /// </summary>
    internal TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets what makes taking the system collection again fail, for a test: it returns <see langword="true"/> for a try that
    /// fails as <c>GetSystemFontCollection</c> can. <see langword="null"/> outside the tests.
    /// </summary>
    internal Func<bool>? CollectionFails { get; init; }

    /// <inheritdoc/>
    IReadOnlyCollection<Font> IRetiringFontProvider.Retired => _retiredFonts;

    /// <summary>
    /// Gets the family of the OS's UI font, which a <see cref="FontRequest"/> without a family asks for: the icon title font of
    /// <c>SystemParametersInfoW(SPI_GETICONTITLELOGFONT)</c>, as GPUI takes it, or Segoe UI when the call fails (design §4.5).
    /// </summary>
    public string DefaultFamily { get; }

    /// <summary>
    /// Gets how many fonts the provider has made: every font a text took stays in the provider while it lives, with its contents
    /// open or closed (design §4.5, "使っていないフォントを閉じる"), which the measurement of a list of every family counts (design §13.1,
    /// "フォントの選択（FontPicker）").
    /// </summary>
    internal int OpenFonts => _fonts.Count;

    /// <summary>
    /// Gets how many of the provider's fonts have their contents closed, which the measurement of the closing counts.
    /// </summary>
    internal int ClosedFonts
    {
        get
        {
            int closed = 0;
            foreach ((_, _, Font font) in _fonts)
            {
                closed += font.IsClosed ? 1 : 0;
            }

            return closed;
        }
    }

    /// <summary>
    /// Gets how many times the provider asked DirectWrite's fallback for a font, which the tests of the memory count.
    /// </summary>
    internal long FallbackCalls { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the provider remembers what DirectWrite picked (<see cref="FontPicks"/>); only a test or a
    /// measurement that compares with DirectWrite's own answers turns it off.
    /// </summary>
    internal bool RemembersPicks { get; init; } = true;

    /// <summary>
    /// Gets what the provider remembers.
    /// </summary>
    internal FontPicks Picks => _picks;

    /// <inheritdoc />
    public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
    {
        ObjectDisposedException.ThrowIf(_fallback is null, this);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(start, text.Length);

        bool app = AppFontSet.Generation > 0 && AppFontSet.HasFamily(request.Family);
        if (EmojiPresentation.StartsAt(text, start))
        {
            int end = EmojiPresentation.EndOfRun(text, start);

            // The app's font draws the emoji it has when it is made for them: the character's default is the emoji, or the font has
            // the grinning face too. A text font also has the digits and hearts that U+FE0F makes emoji, without color.
            if (app)
            {
                FontMatch own = Match(text, start, end, language, request, request.Family, app: true);
                if (own.Font is { FilePath: null } font && (EmojiPresentation.IsDefault(text, start) || font.HasGlyph(GrinningFace)))
                {
                    return own;
                }
            }

            return MatchEmoji(text, start, end, language, request);
        }

        FontMatch match = PickOf(text, start, language, request, app);
        int emoji = EmojiPresentation.Find(text, start, start + match.Length);
        return emoji < start + match.Length ? match with { Length = emoji - start } : match;
    }

    // The font of the characters from start that are no emoji: what DirectWrite picked before, or its answer now. Core asks for the
    // text again after the app registers fonts, so the picks made before are forgotten then.
    private FontMatch PickOf(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request, bool app)
    {
        if (_picksGeneration != AppFontSet.Generation)
        {
            _picks.Clear();
            _picksGeneration = AppFontSet.Generation;
        }

        if (RemembersPicks && _picks.TryFind(text, start, language, request, out FontMatch match))
        {
            return match;
        }

        match = Match(text, start, text.Length, language, request, request.Family, app);
        if (RemembersPicks)
        {
            // An emoji in the match belongs to another font, which this one does not say.
            int emoji = EmojiPresentation.Find(text, start, start + match.Length);
            _picks.Add(text, start, language, request, match with { Length = Math.Min(match.Length, emoji - start) });
        }

        return match;
    }

    // The font of a run of emoji: the emoji font of Windows when it has every character of them, as DirectWrite answers with it as the
    // first family, without asking DirectWrite again for each.
    private FontMatch MatchEmoji(ReadOnlySpan<char> text, int start, int end, TextLanguage language, in FontRequest request)
    {
        if (_emoji is not null && HasAll(_emoji, text[start..end]))
        {
            return new FontMatch(_emoji, end - start, _emojiScale);
        }

        FontMatch match = Match(text, start, end, language, request, EmojiFamily, app: false);
        if (_emoji is null && match.Font is { FamilyName: EmojiFamily } font)
        {
            (_emoji, _emojiScale) = (font, match.Scale);
        }

        return match;
    }

    private static bool HasAll(Font font, ReadOnlySpan<char> emoji)
    {
        foreach (Rune character in emoji.EnumerateRunes())
        {
            if (character.Value is not (ZeroWidthJoiner or EmojiSelector) && !font.HasGlyph(character.Value))
            {
                return false;
            }
        }

        return true;
    }

    // Asks the system's fallback for the font of the characters from start, with a family that comes first, null for the default one.
    private FontMatch Match(ReadOnlySpan<char> text, int start, int end, TextLanguage language, in FontRequest request, string? first, bool app)
    {
        FallbackCalls++;
        uint mappedLength;
        IDWriteFont* mapped;
        float scale;
        char[] locale = LocaleOf(language);
        IDWriteFontCollection* collection = app ? (IDWriteFontCollection*)AppCollection() : _collection;
        DWRITE_FONT_STYLE style = request.Slant switch
        {
            FontSlant.Italic => DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_ITALIC,
            FontSlant.Oblique => DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_OBLIQUE,
            _ => DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL,
        };

        // A fixed string is null-terminated (the C# specification for fixed on a string); the default family is kept so.
        fixed (char* textPointer = text)
        {
            fixed (char* localePointer = locale)
            {
                fixed (char* requested = first)
                {
                    fixed (char* fallbackFamily = _defaultFamily)
                    {
                        char* family = first is null ? fallbackFamily : requested;
                        TextAnalysisSource.Set(_sourcePointer, textPointer, (uint)text.Length, localePointer);
                        try
                        {
                            ThrowIfFailed(
                                _fallback->MapCharacters(
                                    _sourcePointer,
                                    (uint)start,
                                    (uint)(end - start),
                                    collection,
                                    family,
                                    (DWRITE_FONT_WEIGHT)request.Weight.Value,
                                    style,
                                    (DWRITE_FONT_STRETCH)(int)request.Stretch,
                                    &mappedLength,
                                    &mapped,
                                    &scale
                                ),
                                "IDWriteFontFallback::MapCharacters"
                            );
                        }
                        finally
                        {
                            TextAnalysisSource.Clear(_sourcePointer);
                        }
                    }
                }
            }
        }

        // MapCharacters returns a null font with the number of characters no font renders (Microsoft Learn), at least 1.
        Font? font = mapped is null ? null : FontOf(mapped, app);
        return new FontMatch(font, (int)mappedLength, font is null ? 1 : scale);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The families of DirectWrite's system font collection, in its order. <see cref="FontFamilyName.Name"/> is the family's
    /// <c>en-us</c> name (its first name when it has none in English), <see cref="FontFamilyName.DisplayName"/> its name in the
    /// language's locale (the locale of the tag itself, else the first of the same language, and for Chinese of the same script:
    /// ja finds ja-jp, zh-Hans zh-cn, zh-Hant zh-tw), and <see cref="FontFamilyName.IsMonospace"/> what <c>IDWriteFont1::IsMonospacedFont</c> says of the face
    /// that matches the regular weight, slant, and stretch. A family whose names DirectWrite does not give is left out: the list
    /// always comes. The list of a language is made on its first read, a string or two for each family, and kept. The system
    /// collection is the one the provider took when it was made (<c>GetSystemFontCollection</c> without checking for updates), so
    /// a font installed while the app runs is neither listed nor matched by <see cref="ResolveFont"/> until the app starts again:
    /// the list and the fallback see the same fonts. Avalonia reads its list once too (<c>SystemFontCollection</c> calls
    /// <c>GetInstalledFontFamilyNames</c> without <c>checkForUpdates</c>, and nothing in it passes <see langword="true"/>).
    /// </remarks>
    public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language)
    {
        ObjectDisposedException.ThrowIf(_collection is null, this);
        _families ??= [];
        if (_families.TryGetValue(language, out IReadOnlyList<FontFamilyName>? known))
        {
            return known;
        }

        char[] locale = LocaleOf(language);
        uint count = _collection->GetFontFamilyCount();
        var families = new List<FontFamilyName>((int)count);
        for (uint i = 0; i < count; i++)
        {
            if (FamilyAt(i, locale) is { } family)
            {
                families.Add(family);
            }
        }

        IReadOnlyList<FontFamilyName> list = families.AsReadOnly();
        _families.Add(language, list);
        return list;
    }

    /// <summary>
    /// Releases the fonts and the DirectWrite objects.
    /// </summary>
    public void Dispose()
    {
        // A change posted before this call finds the provider disposed and does nothing.
        _ = _wait?.Unregister(null);
        _wait = null;
        _retry?.Dispose();
        _retry = null;
        ReleaseWaitHandle();
        foreach ((_, _, Font font) in _fonts)
        {
            font.Dispose();
        }

        _fonts.Clear();
        ((IRetiringFontProvider)this).CloseRetired();
        _emoji = null;
        _picks.Clear();
        _families = null;
        Release(ref _appCollection);
        foreach (nint file in _appFiles)
        {
            _ = ((IDWriteFontFile*)file)->Release();
        }

        _appFiles.Clear();
        _appKeys.Clear();
        if (_loader is not null)
        {
            _ = _factory->UnregisterFontFileLoader((IDWriteFontFileLoader*)_loader);
            Release(ref _loader);
        }

        if (_sourcePointer is not null)
        {
            TextAnalysisSource.Free(_sourcePointer);
            _sourcePointer = null;
        }

        Release(ref _collection);
        Release(ref _fallback);
        Release(ref _factory);
    }

    /// <inheritdoc/>
    void IRetiringFontProvider.CloseRetired()
    {
        // An app may still hold one: it becomes a font without glyphs, not one that throws (design §4.5, "アプリが直に持つ Font").
        foreach (Font font in _retiredFonts)
        {
            font.Retire();
        }

        _retired.Clear();
        _retiredFonts.Clear();
    }

    /// <inheritdoc/>
    bool IRetiringFontProvider.CloseUnused(List<Font> closed, int most)
    {
        long before = Time.GetTimestamp() - (long)(Time.TimestampFrequency * FontCloser.Unused.TotalSeconds);
        bool open = false;
        foreach ((_, _, Font font) in _fonts)
        {
            if (font.IsClosed)
            {
                continue;
            }

            if (most > 0 && font.LastRead < before)
            {
                font.CloseContents();
                closed.Add(font);
                most--;
            }
            else
            {
                open = true;
            }
        }

        return open;
    }

    // Waits once for the next change, on the thread pool's wait thread, which waits on many handles and uses no CPU meanwhile.
    private void Wait()
    {
        if (_expiration is null || _expiration() is not { } handle)
        {
            return;
        }

        _waitHandle = handle;
        _wait = ThreadPool.RegisterWaitForSingleObject(
            handle,
            static (state, _) =>
            {
                // On the wait thread: nothing but the post, so that the collection is only touched on the UI thread.
                var provider = (DirectWriteFontProvider)state!;
                provider._changes!.Post(provider._onExpiredOnUiThread, provider);
            },
            this,
            Timeout.Infinite,
            executeOnlyOnce: true
        );
    }

    // The system collection's expiration event, which it owns: the wait handle made around it does not close it (dwrite_3.h,
    // IDWriteFontCollection3::GetExpirationEvent). Null when the collection has no such interface.
    private EventWaitHandle? ExpirationEvent()
    {
        IDWriteFontCollection3* collection3;
        Guid iid = IID.IID_IDWriteFontCollection3;
        if (FAILED(_collection->QueryInterface(&iid, (void**)&collection3)))
        {
            return null;
        }

        try
        {
            HANDLE handle = collection3->GetExpirationEvent();
            return handle.Value == null
                ? null
                : new EventWaitHandle(false, EventResetMode.ManualReset)
                {
                    SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle((nint)handle.Value, ownsHandle: false),
                };
        }
        finally
        {
            _ = collection3->Release();
        }
    }

    private void ReleaseWaitHandle()
    {
        _waitHandle?.Dispose();
        _waitHandle = null;
    }

    // On the UI thread, after the collection expired: the collection and the fallback again, the family lists dropped, the fonts
    // opened retired, the next wait, then the notice (design §4.5, "UI スレッドの作業").
    private void Refresh()
    {
        if (_factory is null)
        {
            return;
        }

        _ = _wait?.Unregister(null);
        _wait = null;
        ReleaseWaitHandle();
        _retry?.Dispose();
        _retry = null;

        // checkForUpdates: the collection is known to be stale, so DirectWrite looks at once (Microsoft Learn,
        // IDWriteFactory::GetSystemFontCollection). A failure keeps the old collection, the fonts, and the fallback, and raises
        // nothing: the old collection's event stays set, so the provider does not wait on it, and tries again on a timer, after 1 s
        // and then twice as long each time, up to a minute.
        IDWriteFontCollection* collection;
        if (CollectionFails?.Invoke() == true || FAILED(_factory->GetSystemFontCollection(&collection, BOOL.TRUE)))
        {
            _retry = Time.CreateTimer(
                static state =>
                {
                    // On a timer's thread: nothing but the post, as the wait's callback.
                    var provider = (DirectWriteFontProvider)state!;
                    provider._changes!.Post(provider._onExpiredOnUiThread, provider);
                },
                this,
                _retryDelay,
                Timeout.InfiniteTimeSpan
            );
            _retryDelay = _retryDelay * 2 < LastRetry ? _retryDelay * 2 : LastRetry;
            return;
        }

        _retryDelay = FirstRetry;
        IDWriteFontFallback* fallback;
        if (SUCCEEDED(_factory->GetSystemFontFallback(&fallback)))
        {
            Release(ref _fallback);
            _fallback = fallback;
        }

        Release(ref _collection);
        _collection = collection;

        _families = null;
        _picks.Clear();

        // The emoji font is one of the fonts retired here: the next emoji asks DirectWrite for it again in the new collection.
        _emoji = null;
        foreach ((byte[] key, uint face, Font font) in _fonts)
        {
            _retired.Add((key, face, font));
            _retiredFonts.Add(font);
        }

        _fonts.Clear();
        Wait();
        FontsChanged?.Invoke();
    }

    private static string SystemUiFontFamily()
    {
        LOGFONTW font;
        if (SystemParametersInfoW(SPI.SPI_GETICONTITLELOGFONT, (uint)sizeof(LOGFONTW), &font, 0) != BOOL.FALSE)
        {
            string name = new((char*)&font.lfFaceName);
            if (name.Length > 0)
            {
                return name;
            }
        }

        // https://learn.microsoft.com/windows/win32/uxguide/vis-fonts: Segoe UI is the font for user interface text.
        return "Segoe UI";
    }

    // The family at an index of the system collection, with its names in English and in the locale; null when DirectWrite gives
    // no family or no name there (interop.mdc: an OS object the code cannot use is absent on a path that must end).
    private FontFamilyName? FamilyAt(uint index, char[] locale)
    {
        IDWriteFontFamily* family = null;
        IDWriteLocalizedStrings* names = null;
        try
        {
            if (FAILED(_collection->GetFontFamily(index, &family)) || FAILED(family->GetFamilyNames(&names)) || names->GetCount() == 0)
            {
                return null;
            }

            // The pinned, null-terminated locale; a fixed string is null-terminated too (the C# specification for fixed).
            uint? english;
            uint? shown;
            fixed (char* en = "en-us")
            {
                english = IndexIn(names, en);
            }

            fixed (char* tag = locale)
            {
                shown = locale.Length > 1 ? IndexIn(names, tag) ?? IndexOfLanguage(names, locale.AsSpan(0, locale.Length - 1)) : null;
            }

            // The English name is also the shown one when the language has no name of its own, or is English.
            string? name = NameAt(names, english ?? 0);
            string? display = shown is { } at && at != (english ?? 0) ? NameAt(names, at) : name;
            return name is null ? null : new FontFamilyName(name, display ?? name, IsMonospace(family));
        }
        finally
        {
            Release(ref names);
            Release(ref family);
        }
    }

    // The index of the name in the locale, or null when the strings have none in it.
    private static uint? IndexIn(IDWriteLocalizedStrings* names, char* locale)
    {
        uint index;
        BOOL exists;
        return SUCCEEDED(names->FindLocaleName(locale, &index, &exists)) && exists != BOOL.FALSE ? index : null;
    }

    // The index of the first locale of the strings with the language of the tag, when no locale is the tag itself: DirectWrite
    // finds a locale only by its whole name, and the names of the system fonts carry a region (ja-jp, zh-cn, zh-tw; Windows 11
    // 26300 has en-us, ja-jp, zh-cn, zh-sg, zh-tw, zh-hk, ko-kr, and he-il), where a text's language may have none (ja) or a
    // script (zh-Hans). A Chinese name must also be in the tag's script.
    private static uint? IndexOfLanguage(IDWriteLocalizedStrings* names, ReadOnlySpan<char> tag)
    {
        // LOCALE_NAME_MAX_LENGTH (85) characters, the terminating null included (Microsoft Learn, "Locale Names").
        char* buffer = stackalloc char[85];
        uint count = names->GetCount();
        for (uint i = 0; i < count; i++)
        {
            uint length;
            if (
                SUCCEEDED(names->GetLocaleNameLength(i, &length))
                && length < 85
                && SUCCEEDED(names->GetLocaleName(i, buffer, length + 1))
                && SameLanguage(new ReadOnlySpan<char>(buffer, (int)length), tag)
            )
            {
                return i;
            }
        }

        return null;
    }

    // Whether a locale has the language of a tag, and for Chinese also its script.
    private static bool SameLanguage(ReadOnlySpan<char> locale, ReadOnlySpan<char> tag)
    {
        ReadOnlySpan<char> language = Subtag(tag, 0);
        if (!Subtag(locale, 0).Equals(language, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !language.Equals("zh", StringComparison.OrdinalIgnoreCase) || IsTraditional(locale) == IsTraditional(tag);
    }

    // Whether a Chinese tag is in Traditional characters: its script subtag (Hant or Hans) when it has one, else its region (TW,
    // HK, and MO write Traditional), else Simplified, the script CLDR's likely subtags give zh.
    private static bool IsTraditional(ReadOnlySpan<char> tag)
    {
        for (int index = 1; !Subtag(tag, index).IsEmpty; index++)
        {
            ReadOnlySpan<char> subtag = Subtag(tag, index);
            if (subtag.Length == 4)
            {
                return subtag.Equals("Hant", StringComparison.OrdinalIgnoreCase);
            }

            if (subtag.Length == 2)
            {
                return subtag.Equals("TW", StringComparison.OrdinalIgnoreCase)
                    || subtag.Equals("HK", StringComparison.OrdinalIgnoreCase)
                    || subtag.Equals("MO", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    // The subtag at an index of a tag split at '-' or '_', or empty past the last.
    private static ReadOnlySpan<char> Subtag(ReadOnlySpan<char> tag, int index)
    {
        for (; index > 0; index--)
        {
            int end = tag.IndexOfAny('-', '_');
            if (end < 0)
            {
                return [];
            }

            tag = tag[(end + 1)..];
        }

        int last = tag.IndexOfAny('-', '_');
        return last < 0 ? tag : tag[..last];
    }

    // The string at an index, or null when DirectWrite does not give it.
    private static string? NameAt(IDWriteLocalizedStrings* names, uint index)
    {
        uint length;
        if (FAILED(names->GetStringLength(index, &length)))
        {
            return null;
        }

        // GetString writes the name and its terminating null into a buffer of length + 1 characters (Microsoft Learn); a family
        // name is short (the name table's records are at most 65,535 bytes, a family's a few dozen characters), so it is read on
        // the stack, and a long one into an array.
        if (length < 256)
        {
            char* stack = stackalloc char[256];
            return SUCCEEDED(names->GetString(index, stack, length + 1)) ? new string(stack, 0, (int)length) : null;
        }

        var buffer = new char[length + 1];
        fixed (char* pointer = buffer)
        {
            return SUCCEEDED(names->GetString(index, pointer, length + 1)) ? new string(pointer, 0, (int)length) : null;
        }
    }

    // Whether the face of the family that matches the regular weight, slant, and stretch is monospaced; false when DirectWrite
    // gives no such face.
    private static bool IsMonospace(IDWriteFontFamily* family)
    {
        IDWriteFont* font = null;
        IDWriteFont1* font1 = null;
        try
        {
            if (
                FAILED(
                    family->GetFirstMatchingFont(
                        DWRITE_FONT_WEIGHT.DWRITE_FONT_WEIGHT_NORMAL,
                        DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL,
                        DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL,
                        &font
                    )
                )
            )
            {
                return false;
            }

            Guid iid = IID.IID_IDWriteFont1;
            return SUCCEEDED(font->QueryInterface(&iid, (void**)&font1)) && font1->IsMonospacedFont() != BOOL.FALSE;
        }
        finally
        {
            Release(ref font1);
            Release(ref font);
        }
    }

    // The locale DirectWrite reads to pick a Han character's font: the language's BCP 47 tag, kept null-terminated and pinned.
    private char[] LocaleOf(TextLanguage language)
    {
        if (!_locales.TryGetValue(language, out char[]? locale))
        {
            string tag = language.Tag;
            locale = GC.AllocateArray<char>(tag.Length + 1, pinned: true);
            tag.CopyTo(locale);
            _locales.Add(language, locale);
        }

        return locale;
    }

    // Takes the reference MapCharacters returned, and releases it. A font whose file is not on the disk (a cloud font Windows has not
    // downloaded: its loader is not the local one) cannot be mapped, so it counts as no font, and the range goes to the bundled font:
    // the fallback still ends (design §4.5), where throwing would stop every split of such a text (PR #152's review). When the
    // request's base collection was the app fonts' (app), a registered file is mapped back to its registered font. The file is read
    // from the font's reference, not from its face: making a face took about 60 µs of each call (roadmap row T23).
    private Font? FontOf(IDWriteFont* mapped, bool app)
    {
        IDWriteFont3* font3 = null;
        IDWriteFontFaceReference* reference = null;
        IDWriteFontFile* file = null;
        try
        {
            Guid iid = IID.IID_IDWriteFont3;
            ThrowIfFailed(mapped->QueryInterface(&iid, (void**)&font3), "IDWriteFont::QueryInterface(IDWriteFont3)");
            ThrowIfFailed(font3->GetFontFaceReference(&reference), "IDWriteFont3::GetFontFaceReference");
            ThrowIfFailed(reference->GetFontFile(&file), "IDWriteFontFaceReference::GetFontFile");
            void* key;
            uint keySize;
            ThrowIfFailed(file->GetReferenceKey(&key, &keySize), "IDWriteFontFile::GetReferenceKey");
            var keyBytes = new ReadOnlySpan<byte>(key, (int)keySize);
            uint index = reference->GetFontFaceIndex();

            // Only a request with the app fonts as its base collection can get one of them back: the system's fallback maps to
            // the OS's fonts, so a request of another family asks the file nothing more (PR #713's review).
            if (app && AppFontOf(file, keyBytes, index) is { } registered)
            {
                return registered;
            }

            foreach ((byte[] known, uint knownFace, Font font) in _fonts)
            {
                if (knownFace == index && keyBytes.SequenceEqual(known))
                {
                    return font;
                }
            }

            // A font opened before a change of the OS's fonts and chosen again comes back, not opened twice (design §4.5, "退いた
            // フォント").
            for (int i = 0; i < _retired.Count; i++)
            {
                (byte[] known, uint knownFace, Font font) = _retired[i];
                if (knownFace == index && keyBytes.SequenceEqual(known))
                {
                    _retired.RemoveAt(i);
                    _ = _retiredFonts.Remove(font);
                    _fonts.Add((known, knownFace, font));
                    return font;
                }
            }

            if (PathOf(file, key, keySize) is not { } path)
            {
                return null;
            }

            var opened = Font.FromFile(path, (int)index);
            opened.MakeClosable(Time);
            _fonts.Add((keyBytes.ToArray(), index, opened));
            return opened;
        }
        finally
        {
            Release(ref file);
            Release(ref reference);
            Release(ref font3);
            _ = mapped->Release();
        }
    }

    // The collection of the app fonts, made again when a file was registered since it was last made.
    private IDWriteFontCollection1* AppCollection()
    {
        if (_appGeneration == AppFontSet.Generation)
        {
            return _appCollection;
        }

        if (_loader is null)
        {
            IDWriteInMemoryFontFileLoader* loader;
            ThrowIfFailed(_factory->CreateInMemoryFontFileLoader(&loader), "IDWriteFactory5::CreateInMemoryFontFileLoader");
            _loader = loader;
            ThrowIfFailed(_factory->RegisterFontFileLoader((IDWriteFontFileLoader*)_loader), "IDWriteFactory::RegisterFontFileLoader");
        }

        IDWriteFontSetBuilder1* builder = null;
        IDWriteFontSet* set = null;
        try
        {
            ThrowIfFailed(_factory->CreateFontSetBuilder(&builder), "IDWriteFactory5::CreateFontSetBuilder");
            IReadOnlyList<AppFontFile> files = AppFontSet.Files;
            for (int i = 0; i < files.Count; i++)
            {
                AddAppFile(builder, files[i]);
            }

            ThrowIfFailed(builder->CreateFontSet(&set), "IDWriteFontSetBuilder::CreateFontSet");
            IDWriteFontCollection1* collection;
            ThrowIfFailed(_factory->CreateFontCollectionFromFontSet(set, &collection), "IDWriteFactory5::CreateFontCollectionFromFontSet");
            Release(ref _appCollection);
            _appCollection = collection;
            _appGeneration = files.Count;
            return _appCollection;
        }
        finally
        {
            Release(ref set);
            Release(ref builder);
        }
    }

    // Adds one registered file to the builder, giving the loader a reference to its pinned bytes the first time.
    private void AddAppFile(IDWriteFontSetBuilder1* builder, AppFontFile app)
    {
        if (app.Index == _appFiles.Count)
        {
            IDWriteFontFile* created;
            fixed (byte* bytes = app.Data)
            {
                // The set pinned the array for the process, so DirectWrite may keep its address.
                ThrowIfFailed(
                    _loader->CreateInMemoryFontFileReference(
                        (IDWriteFactory*)_factory,
                        bytes,
                        (uint)app.Data.Length,
                        FontDataOwner.Instance,
                        &created
                    ),
                    "IDWriteInMemoryFontFileLoader::CreateInMemoryFontFileReference"
                );
            }

            _appFiles.Add((nint)created);
            void* key;
            uint keySize;
            ThrowIfFailed(created->GetReferenceKey(&key, &keySize), "IDWriteFontFile::GetReferenceKey");
            _appKeys.Add(new ReadOnlySpan<byte>(key, (int)keySize).ToArray());
        }

        ThrowIfFailed(builder->AddFontFile((IDWriteFontFile*)_appFiles[app.Index]), "IDWriteFontSetBuilder1::AddFontFile");
    }

    // The registered font of a file the in-memory loader holds, or null for a file of another loader.
    private Font? AppFontOf(IDWriteFontFile* file, ReadOnlySpan<byte> key, uint faceIndex)
    {
        if (_loader is null)
        {
            return null;
        }

        IDWriteFontFileLoader* loader = null;
        try
        {
            ThrowIfFailed(file->GetLoader(&loader), "IDWriteFontFile::GetLoader");
            if (loader != (IDWriteFontFileLoader*)_loader)
            {
                return null;
            }
        }
        finally
        {
            Release(ref loader);
        }

        for (int index = 0; index < _appKeys.Count; index++)
        {
            if (key.SequenceEqual(_appKeys[index]))
            {
                foreach (AppFontFace face in AppFontSet.Faces)
                {
                    if (face.File.Index == index && face.Font.FaceIndex == (int)faceIndex)
                    {
                        return face.Font;
                    }
                }
            }
        }

        return null;
    }

    // The file's path, or null when its loader is not the local one.
    private static string? PathOf(IDWriteFontFile* file, void* key, uint keySize)
    {
        IDWriteFontFileLoader* loader = null;
        IDWriteLocalFontFileLoader* local = null;
        try
        {
            ThrowIfFailed(file->GetLoader(&loader), "IDWriteFontFile::GetLoader");
            Guid iid = IID.IID_IDWriteLocalFontFileLoader;
            if (loader->QueryInterface(&iid, (void**)&local) < 0)
            {
                return null;
            }

            uint length;
            ThrowIfFailed(local->GetFilePathLengthFromKey(key, keySize, &length), "IDWriteLocalFontFileLoader::GetFilePathLengthFromKey");
            string path = new('\0', (int)length);
            fixed (char* buffer = path)
            {
                ThrowIfFailed(local->GetFilePathFromKey(key, keySize, buffer, length + 1), "IDWriteLocalFontFileLoader::GetFilePathFromKey");
            }

            return path;
        }
        finally
        {
            Release(ref local);
            Release(ref loader);
        }
    }
}
