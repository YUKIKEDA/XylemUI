using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// ExternalSurface and its element (design §5.0.5) without a GPU: the host here copies when the test says so. The copies on a real device
// are in XylemUI.Desktop.Tests' ExternalSurfacePixelTests.
[Collection(UiThreadGroup.Name)]
public sealed class ExternalSurfaceTests(UiThreadFixture ui)
{
    private const ExternalImageFormat Bgra = ExternalImageFormat.Bgra8;
    private static readonly ExternalImageHandle Handle = ExternalImageHandle.FromSharedHandle(1);

    /// <summary>
    /// Each update gets the next number, and the number done with follows the copies; a texture disposed while an update with it waits is
    /// let go after that update.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A surface of a host that has copied nothing; two textures.
    ///
    /// Steps:
    /// - Update with the first, dispose it, update with the second; then let the host copy; then dispose the second.
    ///
    /// Expected:
    /// - The numbers are 1 and 2. Before the copy, 0 is done with and neither texture is let go; after it, 2 is, and the first is let
    ///   go once, the second once it is disposed.
    /// </remarks>
    [Fact]
    public void Update_CountsUp_AndATextureIsLetGoAfterItsLastUse() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            using var surface = new ExternalSurface();
            ExternalImage first = surface.Import(Handle, 8, 4, Bgra);
            ExternalImage second = surface.Import(Handle, 8, 4, Bgra);

            long one = surface.Update(first, 1, 0);
            first.Dispose();
            first.Dispose();
            long two = surface.Update(second, 1, 0);

            Assert.Equal((1L, 2L, 0L), (one, two, surface.CompletedUpdate));
            Assert.Equal([0, 0], scene.Host.Released);
            scene.Host.Copy();
            Assert.Equal(2, surface.CompletedUpdate);
            Assert.Equal([1, 0], scene.Host.Released);
            second.Dispose();
            Assert.Equal([1, 1], scene.Host.Released);
        });

    /// <summary>
    /// A disposed texture and one of another surface are refused; after the surface is disposed, every call is dropped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two surfaces, a texture imported into each.
    ///
    /// Steps:
    /// - Update the first surface with the second's texture, and with its own after disposing it. Import another; give an update
    ///   the host does not copy; dispose the surface; update with the texture, with pixels, and import again.
    ///
    /// Expected:
    /// - ArgumentException, then ObjectDisposedException. After the disposal the texture is let go, nothing throws, the last number
    ///   given is done with, and the new import is lost already.
    /// </remarks>
    [Fact]
    public void Update_RefusesAWrongTexture_AndIsDroppedAfterDispose() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var surface = new ExternalSurface();
            using var other = new ExternalSurface();
            ExternalImage foreign = other.Import(Handle, 8, 4, Bgra);
            ExternalImage gone = surface.Import(Handle, 8, 4, Bgra);
            gone.Dispose();

            _ = Assert.Throws<ArgumentException>(() => surface.Update(foreign, 0, 0));
            _ = Assert.Throws<ObjectDisposedException>(() => surface.Update(gone, 0, 0));

            ExternalImage image = surface.Import(Handle, 8, 4, Bgra);
            _ = surface.Update(image, 0, 0);
            surface.Dispose();
            Assert.Equal([0, 1, 1], scene.Host.Released);
            _ = surface.Update(image, 0, 0);
            long last = surface.UpdatePixels(new byte[8 * 4 * 4], 8, 4, 32, Bgra);
            Assert.Equal((3L, 3L), (last, surface.CompletedUpdate));
            Assert.True(surface.Import(Handle, 8, 4, Bgra).IsLost);
        });

    /// <summary>
    /// The arguments of Import and UpdatePixels are checked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A surface.
    ///
    /// Steps:
    /// - Import with the default handle, with a width of 0, and with a format outside the enum. Give pixels with rows shorter than the
    ///   width, and fewer bytes than the picture. Make a handle of 0.
    ///
    /// Expected:
    /// - ArgumentException for the handles and the short pixels, ArgumentOutOfRangeException for the rest.
    /// </remarks>
    [Fact]
    public void Arguments_AreChecked() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            using var surface = new ExternalSurface();

            _ = Assert.Throws<ArgumentException>(() => surface.Import(default, 8, 4, Bgra));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => surface.Import(Handle, 0, 4, Bgra));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => surface.Import(Handle, 8, 4, (ExternalImageFormat)9));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => surface.UpdatePixels(new byte[128], 8, 4, 31, Bgra));
            _ = Assert.Throws<ArgumentException>(() => surface.UpdatePixels(new byte[127], 8, 4, 32, Bgra));
            _ = Assert.Throws<ArgumentException>(() => ExternalImageHandle.FromNtHandle(0));
        });

    /// <summary>
    /// The updates the frame callbacks of one frame make reach the host together, after the last callback (design §5.0.5, "まとめて出す").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two surfaces, and for each a started callback that updates it and notes how often the host was woken so far.
    ///
    /// Steps:
    /// - Mount them, which runs a frame, and run another.
    ///
    /// Expected:
    /// - No callback of the first frame saw a wake, and both of each frame saw as many. The first wake came with both surfaces'
    ///   updates there to take.
    /// </remarks>
    [Fact]
    public void UpdatesInFrameCallbacks_ReachTheHostTogether() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var seen = new List<int>();
            ExternalSurface[] surfaces = [new(), new()];
            scene.Mount(() =>
            {
                foreach (ExternalSurface surface in surfaces)
                {
                    ExternalImage image = surface.Import(Handle, 8, 4, Bgra);
                    var callback = new FrameCallback(time =>
                    {
                        _ = surface.Update(image, 1, 0);
                        seen.Add(scene.Host.Wakes);
                    });
                    callback.Start();
                }

                return Column();
            });
            scene.Frame();

            Assert.Equal([0, 0], seen.Take(2));
            Assert.All(seen.Chunk(2), static frame => Assert.Equal(frame[0], frame[1]));
            Assert.Equal(2, scene.Host.TakeableAtFirstWake);
            Array.ForEach(surfaces, static surface => surface.Dispose());
        });

    /// <summary>
    /// A new picture of the size shown is drawn by the commands there are, one of another size by new ones; a frame with no new picture
    /// draws nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root shows a surface in a box of 40 x 20, drawn once with no picture.
    ///
    /// Steps:
    /// - Four times, give a picture, let the host copy it, and run a frame: of 40 x 20, the same again, 20 x 20, and none.
    ///
    /// Expected:
    /// - The display lists built are 1, 0, 1, and 0; the frames presented 1, 1, 1, and 0. The host's request asked for the frames.
    /// </remarks>
    [Fact]
    public void ANewPicture_IsDrawnWithoutANewList_UnlessItsSizeChanged() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            using var surface = new ExternalSurface();
            scene.Mount(() => ExternalSurfaceView(surface).Width(40).Height(20));
            scene.Frame();

            Assert.Equal((1, 1, true), Shown(40, 20));
            Assert.Equal((0, 1, true), Shown(40, 20));
            Assert.Equal((1, 1, true), Shown(20, 20));
            Assert.Equal((0, 0, false), Shown(0, 0));

            (int Builds, int Presents, bool Asked) Shown(int width, int height)
            {
                (int builds, int presents) = (scene.Frames.Builds, scene.Frames.PresentCount);
                if (width > 0)
                {
                    using ExternalImage image = surface.Import(Handle, width, height, Bgra);
                    _ = surface.Update(image, 0, 0);
                    scene.Host.Copy();
                }

                bool asked = scene.Scheduler.Pending;
                scene.Frame();
                return (scene.Frames.Builds - builds, scene.Frames.PresentCount - presents, asked);
            }
        });

    /// <summary>
    /// The picture is written for the content box, at its own size where the box is within a pixel of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window at scale 1.25 whose root shows a surface in a box of 41 x 20 with a padding of 4, 10 from the top: a content box of
    ///   33 x 12, which is 41.25 x 15 pixels.
    ///
    /// Steps:
    /// - Read the size; give a picture of that size, copy it, run a frame, and read the list's only command. Do the same with a
    ///   picture of 20 x 15.
    ///
    /// Expected:
    /// - The size is 41 x 15 at 1.25. The commands draw the whole picture at (5, 17 or 18, 41, 15) both times: the first pixel for
    ///   pixel, the second stretched.
    /// </remarks>
    [Fact]
    public void ThePicture_FillsTheContentBox_PixelForPixel() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(1.25f);
            using var surface = new ExternalSurface();
            scene.Mount(() => Column(Box().Height(10), ExternalSurfaceView(surface).Width(41).Height(20).Padding(4)));
            scene.Frame();

            Assert.Equal(new ExternalSurfaceSize(41, 15, 1.25f), surface.Size.Get());
            Assert.Equal(surface.Size.Get(), surface.SizeNow);
            foreach (int width in (int[])[41, 20])
            {
                using ExternalImage image = surface.Import(Handle, width, 15, Bgra);
                _ = surface.Update(image, 0, 0);
                scene.Host.Copy();
                scene.Frame();
                DisplayListReader reader = scene.Frames.List.GetReader();
                Assert.True(reader.TryNext(out CommandTag tag));
                Assert.Equal(CommandTag.Image, tag);
                ImageCommand command = reader.ReadImage();
                Assert.Equal((5f, 41f, 15f), (command.X, command.Width, command.Height));
                Assert.InRange(command.Y, 17, 18);
                Assert.Equal(new System.Numerics.Vector4(0, 0, width, 15), command.Source);
                Assert.False(reader.TryNext(out _));
            }
        });

    /// <summary>
    /// The size and whether it is shown follow the elements: the largest place's size, and none once the elements are gone; hidden
    /// with the window (design §5.0.5, "2 つの場所", "窓が見えているか").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A surface shown nowhere.
    ///
    /// Steps:
    /// - Read both. Show it at 40 x 20 and 60 x 30 and run a frame; hide the window; show it; dispose the root.
    ///
    /// Expected:
    /// - Not shown, 0 x 0. Shown, 60 x 30. Not shown with the window hidden, the size kept; shown again. Then not shown, 0 x 0. The
    ///   values for other threads agree each time.
    /// </remarks>
    [Fact]
    public void SizeAndIsShown_FollowTheElementsAndTheWindow() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            using var surface = new ExternalSurface();
            var values = new List<(bool Shown, int Width, int Height)>();
            Note();
            scene.Mount(() => Column(ExternalSurfaceView(surface).Width(40).Height(20), ExternalSurfaceView(surface).Width(60).Height(30)));
            scene.Frame();
            Note();
            scene.Frames.SetVisible(false);
            Note();
            scene.Frames.SetVisible(true);
            Note();
            scene.DisposeRoot();
            Note();

            Assert.Equal([(false, 0, 0), (true, 60, 30), (false, 60, 30), (true, 60, 30), (false, 0, 0)], values);

            void Note()
            {
                Assert.Equal(surface.IsShown.Get(), surface.IsShownNow);
                Assert.Equal(surface.Size.Get(), surface.SizeNow);
                values.Add((surface.IsShownNow, surface.SizeNow.Width, surface.SizeNow.Height));
            }
        });

    /// <summary>
    /// After the device is lost, nothing is shown and what comes is dropped; with a new renderer every surface has its adapter before
    /// the first Lost, and a texture imported again is shown (design §5.0.5, "GPU の喪失", "喪失の間の取り込み").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two surfaces, the first shown with a picture and an update waiting; a handler of Lost on each that notes both adapters.
    ///
    /// Steps:
    /// - Lose the device; update with the old texture and import one. Restore with a renderer of another adapter. Import a texture
    ///   its host cannot open, then one it can, then one it cannot. Update with the good one, copy, and run a frame.
    ///
    /// Expected:
    /// - Lost: no picture, the old texture and the import are lost, all updates done with, the textures let go. Lost is raised once
    ///   on each, with the new adapter on both. The first bad texture is lost without an exception, the last throws. The picture
    ///   shows.
    /// </remarks>
    [Fact]
    public void ALostDevice_IsToldOnce_AndANewTextureShows() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            using var surface = new ExternalSurface();
            using var second = new ExternalSurface();
            var seen = new List<(long, long)>();
            surface.Lost += () => seen.Add((surface.AdapterLuid, second.AdapterLuid));
            second.Lost += () => seen.Add((surface.AdapterLuid, second.AdapterLuid));
            scene.Mount(() => ExternalSurfaceView(surface).Width(40).Height(20));
            ExternalImage old = surface.Import(Handle, 40, 20, Bgra);
            _ = surface.Update(old, 0, 0);
            scene.Host.Copy();
            scene.Frame();
            Assert.NotNull(surface.Shown);
            _ = surface.Update(old, 0, 0);

            ExternalSurface.LoseAll();
            long dropped = surface.Update(old, 0, 0);
            Assert.True(surface.Import(Handle, 40, 20, Bgra).IsLost);
            Assert.Null(surface.Shown);
            Assert.True(old.IsLost);
            Assert.Equal((3L, 3L), (dropped, surface.CompletedUpdate));
            Assert.Equal(1, scene.Host.Closes);
            old.Dispose();
            Assert.Equal([1], scene.Host.Released);

            var host = new FakeHost(7);
            ExternalSurface.Restore(() => host);
            Assert.Equal([(7L, 7L), (7L, 7L)], seen);
            host.Refuses = true;
            Assert.True(surface.Import(Handle, 40, 20, Bgra).IsLost);
            host.Refuses = false;
            ExternalImage image = surface.Import(Handle, 40, 20, Bgra);
            Assert.False(image.IsLost);
            host.Refuses = true;
            _ = Assert.Throws<ArgumentException>(() => surface.Import(Handle, 40, 20, Bgra));
            _ = surface.Update(image, 0, 0);
            host.Copy();
            scene.Frame();
            Assert.NotNull(surface.Shown);
        });

    /// <summary>
    /// Pictures that keep their size allocate nothing on the UI thread (design §5.0.5): not the update in a frame callback, nor the
    /// frame that shows the copy.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window that shows a surface of 8 by 4, whose frame callback gives one texture on every frame; a host that copies when asked.
    /// - 20 frames ran, each with its copy.
    ///
    /// Steps:
    /// - Run 100 frames and measure the bytes the thread allocates in each; between them the host copies, which is not measured.
    ///
    /// Expected:
    /// - 0 bytes in every frame; 120 updates, and the picture shown changed on each of the 100 frames.
    /// </remarks>
    [Fact]
    public void Pictures_AllocateNothingOnTheUiThread() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            using var surface = new ExternalSurface();
            ExternalImage image = surface.Import(Handle, 8, 4, Bgra);
            long given = 0;
            FrameCallback draw = null!;
            scene.Mount(() =>
            {
                draw = new FrameCallback(_ => given = surface.Update(image, 0, 0));
                return ExternalSurfaceView(surface).Width(8).Height(4);
            });
            draw.Start();
            for (int i = 0; i < 20; i++)
            {
                scene.Frame();
                scene.Host.Copy();
            }

            int shown = surface.ShownVersion;
            long most = 0;
            for (int i = 0; i < 100; i++)
            {
                PerformanceAssert.EndBackgroundGc();
                long before = GC.GetAllocatedBytesForCurrentThread();
                scene.Frame();
                most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
                scene.Host.Copy();
            }

            Assert.Equal((0L, 120L, 100), (most, given, surface.ShownVersion - shown));
        });

    /// <summary>
    /// A surface whose size changes on every frame, as while the user drags the edge of a window, allocates nothing on the UI thread for
    /// it (design §5.0.5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window that shows a surface of 28 by 4. 20 frames ran, each with the width changed to 28 or 29 in turn.
    ///
    /// Steps:
    /// - Change the width between 28 and 29 for 100 frames and measure the bytes the thread allocates in each, with the change.
    ///
    /// Expected:
    /// - 0 bytes in every frame, and the size the app reads is the new one after each.
    /// </remarks>
    [Fact]
    public void SizeChanges_AllocateNothingOnTheUiThread() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            using var surface = new ExternalSurface();
            NodeHandle node = default;
            scene.Mount(() =>
            {
                Element view = ExternalSurfaceView(surface).Width(28).Height(4);
                node = view.Node;
                return view;
            });
            for (int i = 0; i < 20; i++)
            {
                Resize(28 + (i % 2));
                scene.Frame();
            }

            long most = 0;
            int wrong = 0;
            for (int i = 0; i < 100; i++)
            {
                PerformanceAssert.EndBackgroundGc();
                long before = GC.GetAllocatedBytesForCurrentThread();
                Resize(28 + (i % 2));
                scene.Frame();
                most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
                wrong += surface.SizeNow.Width == 28 + (i % 2) ? 0 : 1;
            }

            Assert.Equal((0L, 0), (most, wrong));

            void Resize(int width) => scene.Tree.SetStyle(node, scene.Tree.Nodes.GetRef(node).Layout.Style with { Width = Length.Px(width) });
        });

    /// <summary>
    /// With a renderer that draws nothing, the textures are not opened, an update is done with at once, and the adapter is 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A surface made for a target with the default host.
    ///
    /// Steps:
    /// - Import a handle that no texture has; update with it and with pixels.
    ///
    /// Expected:
    /// - The import is not lost; the updates are 1 and 2, both done with; the adapter is 0.
    /// </remarks>
    [Fact]
    public void WithNothingDrawn_AnUpdateIsDoneAtOnce() =>
        ui.Invoke(() =>
        {
            var target = new CountingTarget();
            ExternalSurface.AddTarget(target);
            try
            {
                using var surface = new ExternalSurface();
                ExternalImage image = surface.Import(Handle, 8, 4, Bgra);
                Assert.False(image.IsLost);
                Assert.Equal(1, surface.Update(image, 0, 0));
                Assert.Equal(2, surface.UpdatePixels(new byte[128], 8, 4, 32, Bgra));
                Assert.Equal((2L, 0L), (surface.CompletedUpdate, surface.AdapterLuid));
            }
            finally
            {
                ExternalSurface.RemoveTarget(target);
            }
        });

    /// <summary>
    /// A screen reader gets an image with the label, nothing without one, and a pane that takes the focus where the user operates it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window whose root shows a surface with no options, with a label, and interactive with a label.
    ///
    /// Steps:
    /// - Read each node's accessibility and whether it takes the focus.
    ///
    /// Expected:
    /// - Excluded and not focusable; Image named "Chart" and not focusable; Pane named "Map" and focusable.
    /// </remarks>
    [Fact]
    public void Options_DecideTheRoleAndTheFocus() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            using var surface = new ExternalSurface();
            Element[] views = [];
            scene.Mount(() =>
            {
                views =
                [
                    ExternalSurfaceView(surface),
                    ExternalSurfaceView(surface, new ExternalSurfaceOptions { Label = "Chart" }),
                    ExternalSurfaceView(surface, new ExternalSurfaceOptions { Label = "Map", Interactive = true }),
                ];
                return Column(views);
            });

            Assert.True(scene.Tree.AccessibilityInfoOf(views[0].Node)!.Excluded);
            Assert.Equal((SemanticsRole.Image, "Chart"), Named(1));
            Assert.Equal((SemanticsRole.Pane, "Map"), Named(2));
            Assert.Equal([false, false, true], views.Select(view => scene.Tree.Nodes.GetRef(view.Node).Input?.Focusable == true));

            (SemanticsRole?, string?) Named(int view)
            {
                AccessibilityInfo info = scene.Tree.AccessibilityInfoOf(views[view].Node)!;
                return (info.Role, info.Name);
            }
        });

    /// <summary>
    /// A surface is shown while a window that is not hidden shows it: hiding another window of the tree changes nothing, and an element
    /// that moves to a hidden window no longer shows it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows, and an element of a surface under the second one's root.
    ///
    /// Steps:
    /// - Hide the first window; hide the second, then show it; move the element to the first.
    ///
    /// Expected:
    /// - Shown, not shown, shown, not shown.
    /// </remarks>
    [Fact]
    public void Surface_IsShownByTheWindowOfItsElement() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            UiTree tree = scene.Tree;
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            NodeHandle firstRoot = tree.CreateNode(new LayoutStyle());
            NodeHandle secondRoot = tree.CreateNode(second, new LayoutStyle());
            tree.AttachRoot(first, firstRoot);
            tree.AttachRoot(second, secondRoot);
            using var surface = new ExternalSurface();
            Element view = default;
            ScopeHandle scope = Scope.Create(() => view = ExternalSurfaceBlock.Create(tree, surface, new ExternalSurfaceOptions()));
            tree.GiveToWindow(view.Node, second);
            tree.AppendChild(secondRoot, view.Node);

            var shown = new List<bool>();
            first.SetVisible(false);
            shown.Add(surface.IsShownNow);
            second.SetVisible(false);
            shown.Add(surface.IsShownNow);
            second.SetVisible(true);
            shown.Add(surface.IsShownNow);
            tree.DetachAfter(secondRoot, default, view.Node);
            tree.GiveToWindow(view.Node, first);
            tree.AppendChild(firstRoot, view.Node);
            shown.Add(surface.IsShownNow);

            Assert.Equal([true, false, true, false], shown);
            Scope.Dispose(scope);
            Assert.Empty(first.Rows.Surfaces);
        });

    // A host with no GPU, which copies when the test calls Copy.
    private sealed class FakeHost(long luid) : SurfaceHost
    {
        private readonly List<FakeTexture> _textures = [];

        public override long AdapterLuid => luid;

        public override bool Copies => true;

        public int Wakes { get; private set; }

        public int TakeableAtFirstWake { get; private set; }

        public int Closes { get; private set; }

        public bool Refuses { get; set; }

        // How often each texture was let go, in the order of the imports.
        public IEnumerable<int> Released => _textures.Select(static texture => texture.Releases);

        public override SurfaceTexture Open(ExternalImageHandle handle, int width, int height, ExternalImageFormat format)
        {
            if (Refuses)
            {
                throw new ArgumentException("Not of this adapter.", nameof(handle));
            }

            var texture = new FakeTexture(width, height);
            _textures.Add(texture);
            return texture;
        }

        public override void Wake()
        {
            if (Wakes++ == 0)
            {
                TakeableAtFirstWake = Surfaces.Count(static surface => surface.Pending.Count > 0 && !surface.IsHeldBack);
            }
        }

        public override void Forget(ExternalSurface surface) { }

        public override void Close() => Closes++;

        public override void WaitForCopies() { }

        public void Copy()
        {
            foreach (ExternalSurface surface in Surfaces.ToArray())
            {
                lock (ExternalSurface.Gate)
                {
                    foreach (SurfaceUpdate update in surface.Pending)
                    {
                        if (update.Image?.Texture is FakeTexture texture)
                        {
                            surface.Publish(new FakePicture(texture.Width, texture.Height));
                        }

                        ExternalSurface.Drop(update);
                        surface.Complete(update.Number);
                    }

                    surface.Pending.Clear();
                }

                surface.RequestFrames();
            }
        }
    }

    private sealed class FakeTexture(int width, int height) : SurfaceTexture
    {
        public int Width => width;

        public int Height => height;

        public int Releases { get; private set; }

        public override void Release() => Releases++;
    }

    private sealed class FakePicture(int width, int height) : SurfacePicture(width, height);

    private sealed class Target(SurfaceHost host) : IRenderTarget
    {
        public SurfaceHost SurfaceHost => host;

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    // A window's frames on a host with no GPU.
    private sealed class Scene : IDisposable
    {
        private readonly NodeHandle _root;
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly TestTime _time = new();
        private readonly Target _target;
        private readonly float _scale;
        private ScopeHandle _scope;

        public Scene(float scale = 1)
        {
            _scale = scale;
            _target = new Target(Host);
            ExternalSurface.AddTarget(_target);
            Tree = new UiTree();
            _root = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, _root, _target, _atlas, Scheduler, default, time: _time);
        }

        public FakeHost Host { get; } = new(5);

        public UiTree Tree { get; }

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        public void Mount(Func<Element> root)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(_root, root().Node), "ExternalSurfaceTests");
            }
            finally
            {
                UiWindow.Current = null;
            }

            Frames.Resize(new Size(200, 100), _scale);
            Frames.RunFrame();
        }

        public void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            Scheduler.CancelFrame();
            Frames.RunFrame();
        }

        public void DisposeRoot()
        {
            if (!_scope.IsNone)
            {
                Scope.Dispose(_scope);
                _scope = default;
            }
        }

        public void Dispose()
        {
            DisposeRoot();
            ExternalSurface.RemoveTarget(_target);
            _atlas.Dispose();
        }
    }
}
