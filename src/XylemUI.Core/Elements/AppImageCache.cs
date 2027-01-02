using System.Runtime.InteropServices;
using XylemUI.Imaging;

namespace XylemUI;

/// <summary>
/// The decoded images of the app (design §5.0.4, "Cache"; row IM1, 3a): the elements that show the same source at the same decode
/// size, in whichever window, share one decode and one <see cref="ImageHandle"/>, and an image no element shows stays, within two
/// limits, for the next element that asks for it. The app owns it (<see cref="AppCore.Images"/>), and its windows' trees are given
/// it; a tree made with no app has one of its own (design §2.7, "別の窓へ移す時").
/// </summary>
/// <remarks>
/// <para>
/// The index finds an entry by its key. An entry is in one or more of three sets: decoding, counted (within the limits, in the order
/// of use), and shown (an element shows it). The rules are the design's: an entry the limits take out of the counted set is released
/// at once when no element shows it, and lives while one does; an element that leaves takes one from the entry's count, and the entry
/// stays when it is counted.
/// </para>
/// <para>
/// It belongs to the UI thread. The index is a dictionary keyed on a struct and the order of use is linked through the entries, so
/// finding a key, moving an entry to the newest end, and taking one out of the counted set allocate nothing; an entry is made only
/// when a decode is asked for.
/// </para>
/// </remarks>
internal sealed class AppImageCache
{
    private readonly TextureCache _images = new();
    private readonly Dictionary<ImageKey, ImageEntry> _index = [];

    // The entries Evict and Clear took out of the index that elements still show or wait for: ReleaseAll releases them with the rest.
    private readonly List<ImageEntry> _outside = [];
    private readonly Action<ImageRequest> _complete;

    // The animations a frame drew, which ask for their next frames when the frame ends.
    private readonly List<ImagePlayback> _drawn = [];

    // StartDecode, which the first read (Acquire) sets and the reload after a device loss calls through: only an app whose
    // elements read an image holds the decoder in its binary.
    private Action<ImageEntry, SynchronizationContext?>? _startDecode;

    private ImageEntry? _oldest;
    private ImageEntry? _newest;

    // What the textures of the images are on (IRenderTarget.TextureDevice), by the last window that said it.
    private object? _device;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppImageCache"/> class, with the limits of <see cref="ImageCache"/> on the
    /// calling thread, which later changes of them reach.
    /// </summary>
    public AppImageCache()
    {
        _complete = Complete;
        ImageCache.Track(this, out int count, out long bytes);
        MaximumCount = count;
        MaximumBytes = bytes;
    }

    /// <summary>
    /// Gets the images the windows' display lists draw (design §5.0.4, "Owner and lifetime"), which the cache adds to and releases
    /// from, beside the pictures of subtrees.
    /// </summary>
    public TextureCache Images => _images;

    /// <summary>
    /// Gets or sets a value indicating whether an animated image plays; <see langword="false"/> shows its first frame as a still
    /// image, in a headless app (design §5.0.4, "When it stops").
    /// </summary>
    public bool Animates { get; set; } = true;

    /// <summary>
    /// Gets the number of entries the index finds.
    /// </summary>
    public int Count => _index.Count;

    /// <summary>
    /// Gets the number of entries in the counted set; at most <see cref="MaximumCount"/>.
    /// </summary>
    public int CountedCount { get; private set; }

    /// <summary>
    /// Gets the bytes of the entries in the counted set; at most <see cref="MaximumBytes"/>.
    /// </summary>
    public long CountedBytes { get; private set; }

    /// <summary>
    /// Gets the most entries the counted set holds.
    /// </summary>
    public int MaximumCount { get; private set; }

    /// <summary>
    /// Gets the most bytes the counted set holds.
    /// </summary>
    public long MaximumBytes { get; private set; }

    /// <summary>
    /// Gets the number of decodes asked for.
    /// </summary>
    public int Decodes { get; private set; }

    /// <summary>
    /// Gets the number of times an element asked for a key the index had: it shared the entry's image or its decode.
    /// </summary>
    public int Hits { get; private set; }

    /// <summary>
    /// Gets the number of times an animation showed its next frame.
    /// </summary>
    public int Advances { get; private set; }

    /// <summary>
    /// Gets the number of elements the animations that play count as showing them; for the tests.
    /// </summary>
    public int ShowingElements
    {
        get
        {
            int count = 0;
            foreach (ImageEntry entry in _index.Values)
            {
                count += entry.Playback?.ShowingCount ?? 0;
            }

            foreach (ImageEntry entry in CollectionsMarshal.AsSpan(_outside))
            {
                count += entry.Playback?.ShowingCount ?? 0;
            }

            return count;
        }
    }

    /// <summary>
    /// Gets a value indicating whether an element waits for a decode: a headless app waits for none before it reads a frame back
    /// (design §12.3, "Comparison").
    /// </summary>
    public bool AnyWaiting
    {
        get
        {
            foreach (ImageEntry entry in _index.Values)
            {
                if (entry.FirstWaiting is not null)
                {
                    return true;
                }
            }

            foreach (ImageEntry entry in CollectionsMarshal.AsSpan(_outside))
            {
                if (entry.FirstWaiting is not null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Gets the number of entries a limit took out of the counted set.
    /// </summary>
    public int EvictedCount { get; private set; }

    /// <summary>
    /// Gets the number of times the counted set did not take an image: it was larger than <see cref="MaximumBytes"/>, or
    /// <see cref="MaximumCount"/> was 0.
    /// </summary>
    public int RefusedCount { get; private set; }

    /// <summary>
    /// Notes an animation that the frame running drew.
    /// </summary>
    /// <param name="playback">The animation's playing.</param>
    public void NoteDrawn(ImagePlayback playback) => _drawn.Add(playback);

    /// <summary>
    /// Ends a frame of a window that drew: each animation it drew asks for its next frame ("How it advances").
    /// </summary>
    public void FrameEnded()
    {
        if (_drawn.Count == 0)
        {
            return;
        }

        foreach (ImagePlayback playback in CollectionsMarshal.AsSpan(_drawn))
        {
            playback.AfterDrawn(_images);
        }

        _drawn.Clear();
    }

    /// <summary>
    /// Tells the animations that a window's setting of less motion changed ("When it stops"): with the setting they stay on the
    /// frame they show, and without it they go on from that frame, which the window draws again.
    /// </summary>
    /// <param name="window">The window.</param>
    public void MotionChanged(UiWindow window)
    {
        foreach (ImageEntry entry in _index.Values)
        {
            entry.Playback?.FindClock();
            entry.Playback?.Repaint(window);
        }

        foreach (ImageEntry entry in CollectionsMarshal.AsSpan(_outside))
        {
            entry.Playback?.FindClock();
            entry.Playback?.Repaint(window);
        }
    }

    /// <summary>
    /// Tells the animations that a window was hidden or shown, or closes: one whose next frame is due goes to the frame clock of a
    /// window that runs frames and shows it, or waits for one (design §2.7, "別の窓へ移す時").
    /// </summary>
    public void WindowsChanged()
    {
        foreach (ImageEntry entry in _index.Values)
        {
            entry.Playback?.FindClock();
        }

        foreach (ImageEntry entry in CollectionsMarshal.AsSpan(_outside))
        {
            entry.Playback?.FindClock();
        }
    }

    /// <summary>
    /// Tells the animations that a window closed, after its elements went: those the cache keeps hold nothing of it.
    /// </summary>
    /// <param name="window">The window.</param>
    public void WindowClosed(UiWindow window)
    {
        foreach (ImageEntry entry in _index.Values)
        {
            entry.Playback?.WindowClosed(window);
        }

        foreach (ImageEntry entry in CollectionsMarshal.AsSpan(_outside))
        {
            entry.Playback?.WindowClosed(window);
        }
    }

    /// <summary>
    /// Shows an animation's next frame: the pixels its playing decoded go to the image's texture.
    /// </summary>
    /// <param name="entry">The animation's entry.</param>
    /// <param name="pixels">The frame.</param>
    public void Advance(ImageEntry entry, byte[] pixels)
    {
        _images.Rewrite(entry.Image, pixels);
        Advances++;
    }

    /// <summary>
    /// Ends the playing of an animation that played the plays its file asks for: the decoder goes, and the entry is the still
    /// image of its last frame, counted as one ("Animations in the cache").
    /// </summary>
    /// <param name="entry">The animation's entry.</param>
    public void EndPlaying(ImageEntry entry)
    {
        entry.Playback!.Close();
        entry.Playback = null;
        _images.DropPixels(entry.Image);
        long bytes = (long)entry.Width * entry.Height * 4;
        if (entry.Counted)
        {
            CountedBytes += bytes - entry.Bytes;
        }

        entry.Bytes = bytes;
    }

    /// <summary>
    /// Fails an animation whose next frame could not be decoded ("Untrusted input"): the decoder and the image go, the entry is
    /// forgotten as a decode that failed is, and the elements that showed it show their error parts.
    /// </summary>
    /// <param name="entry">The animation's entry.</param>
    /// <param name="showing">The elements that show it.</param>
    public void FailPlaying(ImageEntry entry, List<ImageBlock> showing)
    {
        entry.Playback!.Close();
        entry.Playback = null;
        if (entry.Counted)
        {
            Uncount(entry);
        }

        _images.Release(entry.Image);
        entry.Image = default;
        entry.State = ImageEntryState.Failed;
        Forget(entry);

        // From the end: an element's error part can run the app's code, which can dispose other elements, and those do not touch
        // the list of a playing that is closed.
        for (int i = showing.Count - 1; i >= 0; i--)
        {
            showing[i].Failed(entry);
        }
    }

    /// <summary>
    /// Gives an element the entry of a key and counts the element in it ("An element asks for a key"). An entry that is
    /// <see cref="ImageEntryState.Ready"/> is shown at once; for one that is <see cref="ImageEntryState.Decoding"/> the element
    /// waits, and <see cref="ImageBlock.Completed"/> tells it the result; one that is <see cref="ImageEntryState.Failed"/> is not
    /// kept, and the element holds nothing of it.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="block">The element.</param>
    /// <param name="context">The UI thread's context the element took when it was made, which a decode's result is posted to;
    /// <see langword="null"/> where no loop runs, and the decode then runs here.</param>
    /// <returns>The entry.</returns>
    public ImageEntry Acquire(ImageKey key, ImageBlock block, SynchronizationContext? context)
    {
        if (_index.TryGetValue(key, out ImageEntry? entry))
        {
            Hits++;
            entry.Elements++;
            if (entry.State == ImageEntryState.Decoding)
            {
                Wait(entry, block);
            }
            else if (entry.Counted)
            {
                MoveToNewest(entry);
            }
            else
            {
                // Out of the counted set and alive because an element shows it: back in, as a decode that ends.
                Check(entry);
            }

            return entry;
        }

        entry = new ImageEntry(key) { Elements = 1, Indexed = true };
        _index.Add(key, entry);
        Decodes++;
        _startDecode ??= StartDecode;
        if (context is not null)
        {
            Wait(entry, block);
        }

        StartDecode(entry, context);
        return entry;
    }

    // Decodes the entry's source: here where no loop runs (context null), or on the decode queue, whose result Complete takes on
    // the UI thread.
    private void StartDecode(ImageEntry entry, SynchronizationContext? context)
    {
        ImageKey key = entry.Key;
        if (context is null)
        {
            Finish(entry, ImageDecodeQueue.Decode(key.Source, key.Width, key.Height), null);
            return;
        }

        var request = new ImageRequest(key.Source, key.Width, key.Height, context, _complete) { Entry = entry };
        entry.Request = request;
        ImageDecodeQueue.Enqueue(request);
    }

    /// <summary>
    /// Takes an element out of an entry's count ("An element leaves"): its scope was disposed, or its source changed. An entry with
    /// no element left stays when it is counted and is released when it is not; a decode nobody waits for is skipped when it has not
    /// started, and its entry goes.
    /// </summary>
    /// <param name="entry">The entry <see cref="Acquire"/> gave the element.</param>
    /// <param name="block">The element.</param>
    public void Leave(ImageEntry entry, ImageBlock block)
    {
        if (entry.State is ImageEntryState.Failed or ImageEntryState.Gone)
        {
            // The cache forgot the entry already, and nothing is left to release. Gone: the tree let every entry go while the
            // element lived on. Failed: an element that is told of the failure does not keep the entry (ImageBlock.Completed), so
            // this is an element that waited behind another and was disposed by that one's error part before its own turn.
            return;
        }

        entry.Elements--;
        if (entry.State == ImageEntryState.Decoding)
        {
            StopWaiting(entry, block);
            if (entry.Elements == 0 && entry.Request!.TryCancel())
            {
                entry.Request = null;
                entry.State = ImageEntryState.Gone;
                Forget(entry);
            }

            // A decode that runs ends as an entry no element shows (Finish).
            return;
        }

        if (entry.Elements == 0 && !entry.Counted)
        {
            Release(entry);
        }
    }

    /// <summary>
    /// Sets the limits and takes the oldest entries out of the counted set while it is over one.
    /// </summary>
    /// <param name="count">The most entries; 0 keeps no image that no element shows.</param>
    /// <param name="bytes">The most bytes.</param>
    public void Limit(int count, long bytes)
    {
        MaximumCount = count;
        MaximumBytes = bytes;
        Trim();
    }

    /// <summary>
    /// Takes the entries of a source out of the index, whatever their decode sizes (<see cref="ImageCache.Evict"/>).
    /// </summary>
    /// <param name="source">The source.</param>
    public void Evict(ImageSource source)
    {
        // Dictionary's Remove does not end an enumeration in progress (documented from .NET Core 3.0).
        foreach (KeyValuePair<ImageKey, ImageEntry> pair in _index)
        {
            if (pair.Key.Source.Equals(source))
            {
                Detach(pair.Value);
            }
        }
    }

    /// <summary>
    /// Takes every entry out of the index (<see cref="ImageCache.Clear"/>).
    /// </summary>
    public void Clear()
    {
        foreach (ImageEntry entry in _index.Values)
        {
            Detach(entry);
        }
    }

    /// <summary>
    /// Lets every entry go: the images are released, the decodes not started are skipped, and the result of one that runs is dropped
    /// when it arrives. The app calls it at its end, and a window of no app when it closes.
    /// </summary>
    public void ReleaseAll()
    {
        foreach (ImageEntry entry in _index.Values)
        {
            entry.Indexed = false;
            Drop(entry);
        }

        _index.Clear();
        foreach (ImageEntry entry in CollectionsMarshal.AsSpan(_outside))
        {
            Drop(entry);
        }

        _outside.Clear();
        _drawn.Clear();
        _oldest = null;
        _newest = null;
        CountedCount = 0;
        CountedBytes = 0;
    }

    // A decode's result on the UI thread. A request its entry no longer holds was dropped: by Evict or Clear with nobody waiting,
    // or by ReleaseAll.
    private void Complete(ImageRequest request)
    {
        if (request.Entry is not { } entry || !ReferenceEquals(entry.Request, request))
        {
            request.Result.Frames?.Dispose();
            return;
        }

        entry.Request = null;
        Finish(entry, request.Result, request.Context);
        CompleteWaiting(entry);
    }

    // Tells the elements that waited for the entry's decode, in the order they asked.
    private static void CompleteWaiting(ImageEntry entry)
    {
        ImageBlock? block = entry.FirstWaiting;
        entry.FirstWaiting = null;
        entry.LastWaiting = null;

        // In a batch: a loading part that goes loses the focus, and what its focus-out sets, the element's source too, waits until
        // every element was told. A window's dispatcher runs the post in a batch already, but a headless test's does not (Issue #1168).
        ReactiveRuntime.EnterBatch();
        try
        {
            while (block is not null)
            {
                // The link is read first: an element's part can run the app's code, which can dispose the elements after it.
                ImageBlock? next = block.NextWaiting;
                block.NextWaiting = null;
                block.Completed(entry);
                block = next;
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // "A decode ends" and "A decode fails".
    private void Finish(ImageEntry entry, ImageResult result, SynchronizationContext? context)
    {
        if (result.Pixels is null)
        {
            entry.State = ImageEntryState.Failed;
            Forget(entry);
            return;
        }

        // An animation plays where a loop runs and the app's images play; elsewhere its first frame is a still image.
        IAnimationFrames? frames = result.Frames;
        if (frames is not null && (context is null || !Animates))
        {
            frames.Dispose();
            frames = null;
        }

        // An animation counts for what it holds ("The bytes counted"): the texture and the buffer it uploads from, the decoder's
        // canvases, and the file's bytes when the decode read them.
        long bytes = (long)result.Width * result.Height * 4;
        if (frames is not null)
        {
            bytes = (bytes * 2) + frames.HeldBytes + result.SourceBytes;
        }

        if (entry.Elements == 0 && !(entry.Indexed && Fits(bytes)))
        {
            frames?.Dispose();

            // No element shows it and the counted set does not take it, so it would be released at once: the pixels are dropped.
            if (entry.Indexed)
            {
                RefusedCount++;
            }

            entry.State = ImageEntryState.Gone;
            Forget(entry);
            return;
        }

        entry.Image = _images.Add(result.Width, result.Height, result.Pixels);
        entry.Width = result.Width;
        entry.Height = result.Height;
        entry.Bytes = bytes;
        entry.State = ImageEntryState.Ready;
        if (frames is not null)
        {
            entry.Playback = new ImagePlayback(this, entry, frames, result.Pixels, result.Duration, context!);
        }

        if (entry.Indexed)
        {
            Check(entry);
        }
    }

    private bool Fits(long bytes) => bytes <= MaximumBytes && MaximumCount != 0;

    // The check of "A decode ends": into the counted set at the newest end when it fits, then the oldest out while over a limit.
    // An image larger than the byte limit is not counted and takes no other out.
    private void Check(ImageEntry entry)
    {
        if (Fits(entry.Bytes))
        {
            entry.Counted = true;
            entry.Older = _newest;
            if (_newest is null)
            {
                _oldest = entry;
            }
            else
            {
                _newest.Newer = entry;
            }

            _newest = entry;
            CountedCount++;
            CountedBytes += entry.Bytes;
        }
        else
        {
            RefusedCount++;
        }

        Trim();
    }

    // The oldest out of the counted set while it is over a limit, whether an element shows it or not ("An entry that leaves the
    // counted set"): released at once with no element, alive and still found through the index with one.
    private void Trim()
    {
        while (CountedCount > MaximumCount || CountedBytes > MaximumBytes)
        {
            ImageEntry oldest = _oldest!;
            Uncount(oldest);
            EvictedCount++;
            if (oldest.Elements == 0)
            {
                Release(oldest);
            }
        }
    }

    private void MoveToNewest(ImageEntry entry)
    {
        if (ReferenceEquals(entry, _newest))
        {
            return;
        }

        // Not the newest, so one is newer.
        ImageEntry newer = entry.Newer!;
        newer.Older = entry.Older;
        if (entry.Older is null)
        {
            _oldest = newer;
        }
        else
        {
            entry.Older.Newer = newer;
        }

        entry.Older = _newest;
        entry.Newer = null;
        _newest!.Newer = entry;
        _newest = entry;
    }

    private void Uncount(ImageEntry entry)
    {
        if (entry.Older is null)
        {
            _oldest = entry.Newer;
        }
        else
        {
            entry.Older.Newer = entry.Newer;
        }

        if (entry.Newer is null)
        {
            _newest = entry.Older;
        }
        else
        {
            entry.Newer.Older = entry.Older;
        }

        entry.Older = null;
        entry.Newer = null;
        entry.Counted = false;
        CountedCount--;
        CountedBytes -= entry.Bytes;
    }

    // Takes an entry out of the index (Evict, Clear). One that elements show or wait for lives on outside it; one that nobody does
    // goes at once, its decode skipped or its result dropped.
    private void Detach(ImageEntry entry)
    {
        _ = _index.Remove(entry.Key);
        entry.Indexed = false;
        if (entry.Counted)
        {
            Uncount(entry);
        }

        if (entry.Elements > 0)
        {
            _outside.Add(entry);
            return;
        }

        Drop(entry);
    }

    // Releases the image of an entry that is ready, and takes the entry out of the index or the list outside it.
    private void Release(ImageEntry entry)
    {
        entry.Playback?.Close();
        entry.Playback = null;
        _images.Release(entry.Image);
        entry.Image = default;
        entry.State = ImageEntryState.Gone;
        Forget(entry);
    }

    private void Forget(ImageEntry entry)
    {
        if (entry.Indexed)
        {
            _ = _index.Remove(entry.Key);
            entry.Indexed = false;
        }
        else
        {
            _ = _outside.Remove(entry);
        }
    }

    // Lets go of an entry that is in neither the index nor the list outside it any more.
    private void Drop(ImageEntry entry)
    {
        if (entry.State == ImageEntryState.Decoding)
        {
            _ = entry.Request?.TryCancel();
            entry.Request = null;
        }
        else if (entry.State == ImageEntryState.Ready)
        {
            entry.Playback?.Close();
            entry.Playback = null;
            _images.Release(entry.Image);
            entry.Image = default;
        }

        entry.State = ImageEntryState.Gone;
        entry.Counted = false;
        entry.Older = null;
        entry.Newer = null;
        _ = TakeShowing(entry, null);

        // The elements that wait live on when every entry goes (ReleaseAll), and can ask for another source. One that
        // kept its link would bring the elements behind it into that entry's waiting list, and the entry's result would end the
        // waiting of elements that wait for another decode.
        ImageBlock? block = entry.FirstWaiting;
        entry.FirstWaiting = null;
        entry.LastWaiting = null;
        while (block is not null)
        {
            ImageBlock? next = block.NextWaiting;
            block.NextWaiting = null;
            block = next;
        }
    }

    /// <summary>
    /// Puts an element in the list of those that show the entry's image; <see cref="ImageBlock"/> calls it when it shows the image.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="block">The element.</param>
    public static void Showing(ImageEntry entry, ImageBlock block)
    {
        if (ReferenceEquals(block.ShowingEntry, entry))
        {
            return;
        }

        if (block.ShowingEntry is { } other)
        {
            StopShowing(other, block);
        }

        block.ShowingEntry = entry;
        block.PreviousShowing = null;
        block.NextShowing = entry.FirstShowing;
        if (entry.FirstShowing is { } first)
        {
            first.PreviousShowing = block;
        }

        entry.FirstShowing = block;
    }

    /// <summary>
    /// Takes an element out of the list of those that show the entry's image, when it is in it.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="block">The element.</param>
    public static void StopShowing(ImageEntry entry, ImageBlock block)
    {
        if (!ReferenceEquals(block.ShowingEntry, entry))
        {
            return;
        }

        if (block.PreviousShowing is { } previous)
        {
            previous.NextShowing = block.NextShowing;
        }
        else
        {
            entry.FirstShowing = block.NextShowing;
        }

        if (block.NextShowing is { } next)
        {
            next.PreviousShowing = block.PreviousShowing;
        }

        block.PreviousShowing = null;
        block.NextShowing = null;
        block.ShowingEntry = null;
    }

    /// <summary>
    /// Decodes again the images whose textures the GPU device held, after it was lost and made again (design §5.0.2, "画像"). An
    /// image that no element shows is let go, as <see cref="Clear"/> does. An image that elements show leaves the counted set, its
    /// texture and its playing go, and it is decoded again from its source, from its first frame for an animation; its elements show
    /// their loading parts over their boxes meanwhile, and take the image as on a first read when the decode ends, when it enters
    /// the counted set at the newest end again. A still image whose upload is still queued keeps its pixels, which the next draw
    /// uploads to the new device; a decode in flight goes on.
    /// </summary>
    /// <remarks>
    /// Each window on the device tells it, and the first one does all of this for the app: the images the elements of the others show
    /// are the same ones, and a second pass would let go of what the first decoded.
    /// </remarks>
    /// <param name="device">What the textures are kept on now (<see cref="IRenderTarget.TextureDevice"/>); <see langword="null"/> for a
    /// target that does not say, which every call is a new one for.</param>
    public void TargetRecreated(object? device)
    {
        if (device is not null && ReferenceEquals(device, _device))
        {
            return;
        }

        _device = device;
        ReloadAll();
    }

    /// <summary>
    /// Learns what a window that opens draws on. When the device the images' textures were on went while no window was open, and so
    /// none told of it (<see cref="TargetRecreated"/>), the images are decoded again before the window asks for one.
    /// </summary>
    /// <param name="device">What the textures are kept on; <see langword="null"/> for a target that does not say, or whose device is
    /// lost and not made again yet.</param>
    public void TargetConnected(object? device)
    {
        if (device is null || ReferenceEquals(device, _device))
        {
            return;
        }

        bool first = _device is null;
        _device = device;
        if (!first)
        {
            ReloadAll();
        }
    }

    private void ReloadAll()
    {
        _drawn.Clear();
        List<ImageEntry> entries = [.. _index.Values, .. _outside];
        foreach (ImageEntry entry in entries)
        {
            if (entry.State != ImageEntryState.Ready || (entry.Playback is null && _images.IsUploadQueued(entry.Image)))
            {
                continue;
            }

            if (entry.FirstShowing is null)
            {
                if (entry.Elements == 0)
                {
                    if (entry.Counted)
                    {
                        Uncount(entry);
                    }

                    Release(entry);
                }

                continue;
            }

            Reload(entry);
        }
    }

    // An entry that elements show, decoded again: its elements move from its showing list to its waiting list and show their loading
    // parts, and the decode is asked for as a first one is.
    private void Reload(ImageEntry entry)
    {
        if (entry.Counted)
        {
            Uncount(entry);
        }

        entry.Playback?.Close();
        entry.Playback = null;
        _images.Release(entry.Image);
        entry.Image = default;
        entry.State = ImageEntryState.Decoding;
        Decodes++;
        var blocks = new List<ImageBlock>();
        SynchronizationContext? context = TakeShowing(entry, blocks);
        foreach (ImageBlock block in blocks)
        {
            Wait(entry, block);
        }

        // After the lists are made: a loading part can run the app's code.
        foreach (ImageBlock block in blocks)
        {
            block.Reload();
        }

        // Through the delegate: Acquire, which made the entry, set it.
        _startDecode!(entry, context);
        if (context is null)
        {
            CompleteWaiting(entry);
        }
    }

    // Empties the entry's list of the blocks that show it, into `blocks` when given, and returns the first block's context.
    private static SynchronizationContext? TakeShowing(ImageEntry entry, List<ImageBlock>? blocks)
    {
        SynchronizationContext? context = null;
        ImageBlock? block = entry.FirstShowing;
        entry.FirstShowing = null;
        while (block is not null)
        {
            ImageBlock? next = block.NextShowing;
            (block.PreviousShowing, block.NextShowing, block.ShowingEntry) = (null, null, null);
            context ??= block.Context;
            blocks?.Add(block);
            block = next;
        }

        return context;
    }

    private static void Wait(ImageEntry entry, ImageBlock block)
    {
        if (entry.LastWaiting is null)
        {
            entry.FirstWaiting = block;
        }
        else
        {
            entry.LastWaiting.NextWaiting = block;
        }

        entry.LastWaiting = block;
    }

    private static void StopWaiting(ImageEntry entry, ImageBlock block)
    {
        ImageBlock? previous = null;
        for (ImageBlock? waiting = entry.FirstWaiting; waiting is not null; previous = waiting, waiting = waiting.NextWaiting)
        {
            if (!ReferenceEquals(waiting, block))
            {
                continue;
            }

            if (previous is null)
            {
                entry.FirstWaiting = block.NextWaiting;
            }
            else
            {
                previous.NextWaiting = block.NextWaiting;
            }

            if (ReferenceEquals(entry.LastWaiting, block))
            {
                entry.LastWaiting = previous;
            }

            block.NextWaiting = null;
            return;
        }
    }
}
