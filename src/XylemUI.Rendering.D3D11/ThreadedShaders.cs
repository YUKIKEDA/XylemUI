using System.Runtime.ExceptionServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The shaders of the commands in a state (row R4d): the vertex shader, its input layout with the state stream, and a pixel shader
/// of each kind compiled with <c>STATED</c>, by <see cref="PixelKind"/>; and, after them, the image's pixel shader outside a state
/// (row IM1), which is made here so that the shader of a kind the first frames seldom draw does not lengthen the start either. A
/// set started with <c>mixed</c> holds the shapes' pixel shaders with <c>MIXED</c> instead, plain and faded, outside a state and in
/// one (row AN2): a set of its own, so that the first draw of a state does not wait for them.
/// </summary>
/// <remarks>
/// <para>
/// Each is compiled on a thread of its own, started when the device's resources are made: one after another on one thread, a first
/// frame with a clip waited 240 ms longer than one without (<c>startup --scopes rounded</c>). The threads are not the .NET thread
/// pool's, which an app's work can fill (the reason T5 gave its glyph workers their own threads, docs/design-decisions.md).
/// </para>
/// <para>
/// They hold a reference to the device, so resources disposed before they finish do not wait for them: the last one to finish
/// releases the shaders and the device.
/// </para>
/// </remarks>
internal sealed unsafe class ThreadedShaders
{
    // The number of kinds of pixel shader (PixelKind).
    private const int PixelKinds = 10;

    private static int _compiling;

    private readonly object _gate = new();
    private readonly bool _mixes;
    private readonly ID3D11PixelShader*[] _pixels;
    private ID3D11Device* _device;
    private ID3D11VertexShader* _vertex;
    private ID3D11InputLayout* _layout;
    private int _pending;
    private bool _abandoned;
    private Exception? _failure;
    private Exception? _fault;

    private ThreadedShaders(bool mixes)
    {
        _mixes = mixes;
        _pixels = new ID3D11PixelShader*[mixes ? 4 : PixelKinds + 1];
        _pending = _pixels.Length + (mixes ? 0 : 1);
    }

    /// <summary>
    /// Gets how many shaders the threads still make, of every device of the process, for the test that counts the compiles.
    /// </summary>
    internal static int Compiling => Volatile.Read(ref _compiling);

    /// <summary>Gets the vertex shader.</summary>
    public ID3D11VertexShader* Vertex => _vertex;

    /// <summary>Gets the vertex shader's input layout.</summary>
    public ID3D11InputLayout* Layout => _layout;

    /// <summary>
    /// Returns the pixel shader of a kind, compiled for the commands in a state.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The shader, which stays this object's.</returns>
    public ID3D11PixelShader* Pixel(PixelKind kind) => _pixels[(int)kind];

    /// <summary>Gets the pixel shader of an image outside every state.</summary>
    public ID3D11PixelShader* PlainImage => _pixels[PixelKinds];

    /// <summary>
    /// Returns a shapes' pixel shader of a set started with <c>mixed</c>.
    /// </summary>
    /// <param name="faded">Whether it multiplies by the opacity a group gave its children.</param>
    /// <param name="stated">Whether it is for the commands in a state.</param>
    /// <returns>The shader, which stays this object's.</returns>
    public ID3D11PixelShader* Mixed(bool faded, bool stated) => _pixels[(faded ? 1 : 0) + (stated ? 2 : 0)];

    /// <summary>
    /// Starts the threads, each with the device. A shader whose thread does not start is made on the calling thread, so every shader
    /// is counted and <see cref="Wait"/> returns (PR #268's review).
    /// </summary>
    /// <param name="device">The device; the threads hold a reference to it.</param>
    /// <returns>The shaders, still being made.</returns>
    public static ThreadedShaders Start(ID3D11Device* device) => Start(device, fault: null);

    /// <summary>
    /// As <see cref="Start(ID3D11Device*)"/>, with the test hook for a thread that fails with an exception that is neither the
    /// compiler's nor the device's, as <see cref="DllNotFoundException"/> (Issue #1172).
    /// </summary>
    /// <param name="device">The device; the threads hold a reference to it.</param>
    /// <param name="fault">The exception the thread of the first pixel shader throws in place of making it, or null for none.</param>
    /// <param name="mixed">Whether to make the shapes' shaders with <c>MIXED</c> in place of the ones of a state.</param>
    /// <returns>The shaders, still being made.</returns>
    internal static ThreadedShaders Start(ID3D11Device* device, Exception? fault, bool mixed = false)
    {
        var shaders = new ThreadedShaders(mixed) { _device = device, _fault = fault };
        _ = device->AddRef();
        _ = Interlocked.Add(ref _compiling, shaders._pending);

        // -1 is the vertex shader.
        for (int kind = mixed ? 0 : -1; kind < shaders._pixels.Length; kind++)
        {
            int which = kind;
            try
            {
                var thread = new Thread(() => shaders.Make(which)) { IsBackground = true, Name = "XylemUI shader" };
                thread.Start();
            }
            catch (Exception exception) when (exception is OutOfMemoryException or ThreadStartException)
            {
                shaders.Make(which);
            }
        }

        return shaders;
    }

    /// <summary>
    /// Waits for every shader.
    /// </summary>
    /// <exception cref="Exception">The first failure of the threads, of any kind (a shader that failed to compile, a lost device,
    /// or another); it is thrown here, to the first draw of a state.</exception>
    public void Wait()
    {
        lock (_gate)
        {
            while (_pending > 0)
            {
                _ = Monitor.Wait(_gate);
            }
        }

        if (_failure is not null)
        {
            ExceptionDispatchInfo.Throw(_failure);
        }
    }

    /// <summary>
    /// Releases the shaders made now, and has the threads release the ones they still make: the device's resources are disposed.
    /// </summary>
    public void Abandon()
    {
        lock (_gate)
        {
            _abandoned = true;
            ReleaseMade();
        }
    }

    private void Make(int kind)
    {
        ID3D11VertexShader* vertex = null;
        ID3D11InputLayout* layout = null;
        ID3D11PixelShader* pixel = null;
        Exception? failure = null;
        try
        {
            if (kind == 0 && _fault is { } fault)
            {
                throw fault;
            }

            if (_mixes)
            {
                pixel = ShaderCompiler.CreatePixelShader(
                    _device,
                    QuadShaders.PixelEntry,
                    faded: (kind & 1) != 0,
                    stated: (kind & 2) != 0,
                    mixed: true
                );
            }
            else if (kind < 0)
            {
                vertex = ShaderCompiler.CreateStatedVertexShader(_device, out layout);
            }
            else if (kind == PixelKinds)
            {
                pixel = ShaderCompiler.CreatePixelShader(_device, QuadShaders.ImagePixelEntry);
            }
            else
            {
                pixel = ShaderCompiler.CreatePixelShader(
                    _device,
                    ShaderCompiler.EntryOf((PixelKind)kind),
                    ShaderCompiler.IsFaded((PixelKind)kind),
                    stated: true
                );
            }
        }
        catch (Exception exception)
        {
            // Every failure is kept for Wait to throw, whatever its kind, so that it reaches the first draw of a state on the UI
            // thread: one that left this thread was unhandled there and ended the process (Issue #1172).
            failure = exception;
        }

        lock (_gate)
        {
            _failure ??= failure;
            if (_abandoned)
            {
                ComReference.Release((IUnknown*)pixel);
                ComReference.Release((IUnknown*)layout);
                ComReference.Release((IUnknown*)vertex);
            }
            else if (kind < 0)
            {
                _vertex = vertex;
                _layout = layout;
            }
            else
            {
                _pixels[kind] = pixel;
            }

            _ = Interlocked.Decrement(ref _compiling);
            if (--_pending == 0)
            {
                // The last thread lets the device go, and with a failure the shaders made are of no use.
                if (_failure is not null)
                {
                    ReleaseMade();
                }

                ComReference.Release((IUnknown*)_device);
                _device = null;
                Monitor.PulseAll(_gate);
            }
        }
    }

    private void ReleaseMade()
    {
        for (int kind = 0; kind < _pixels.Length; kind++)
        {
            ComReference.Release((IUnknown*)_pixels[kind]);
            _pixels[kind] = null;
        }

        ComReference.Release((IUnknown*)_layout);
        ComReference.Release((IUnknown*)_vertex);
        _layout = null;
        _vertex = null;
    }
}
