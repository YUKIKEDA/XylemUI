using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11;

/// <summary>
/// The pixel shaders of a device for uneven scales (<see cref="PixelSpace.Uneven"/>), each made when the first command that needs it is
/// drawn (design §5.0, "Transform"). As with the paths' (<see cref="PathShaders"/>), the call that makes one returns at once, and a draw
/// with it waits for the driver that still works on it. Until the driver had its time, the command is drawn with the shader of even scales.
/// </summary>
/// <remarks>
/// A frame makes one shader or draws with one for the first time, not more: WARP compiles in that draw whatever time it was given, and a
/// frame that replaced several stand-ins would take the sum.
/// </remarks>
/// <param name="device">The device.</param>
/// <param name="pixelShaders">The device's pixel shaders, which take those made here and release them.</param>
internal sealed unsafe class UnevenShaders(ID3D11Device* device, ID3D11PixelShader*[] pixelShaders)
{
    private readonly long[] _made = new long[QuadShaderBytecode.PixelKinds];

    // The kinds that are ready, one bit each: a shader that is ready stays so, and a draw asks for each command.
    private uint _ready;
    private long _last;

    // Whether the frame made a shader or drew with one for the first time, and whether it left another for the next frame.
    private bool _took;
    private bool _left;

    /// <summary>
    /// Gets or sets the clock the wait is measured on; another one for tests, set before the first command.
    /// </summary>
    internal TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets or sets how long the driver is given (<see cref="PathShaders.Wait"/>).
    /// </summary>
    internal TimeSpan Wait { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets a value indicating whether the next frame can go on: the last one left a shader to it, or every shader made so far had its time.
    /// </summary>
    public bool CanGoOn => _left || HadTime(_last);

    /// <summary>
    /// Starts a frame, which can make one shader or draw with one for the first time.
    /// </summary>
    public void BeginFrame() => _took = _left = false;

    /// <summary>
    /// Returns whether to draw with the shader of a kind now, and makes it if it is not made.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="isKept">Whether the picture is kept as it is drawn now, so that no later frame replaces a stand-in in it.</param>
    /// <returns>Whether to draw with it.</returns>
    /// <exception cref="InvalidOperationException">Direct3D could not make the shader; the next call tries again.</exception>
    public bool IsReady(PixelKind kind, bool isKept = false) => (_ready & (1u << (int)kind)) != 0 || MakeOrWait(kind, isKept);

    private bool MakeOrWait(PixelKind kind, bool isKept)
    {
        ref ID3D11PixelShader* shader = ref pixelShaders[(int)kind + ((int)PixelSpace.Uneven * QuadShaderBytecode.PixelKinds)];
        if (shader is not null && !HadTime(_made[(int)kind]))
        {
            return false;
        }

        // Without a wait, as in a headless app, the one frame there is draws all.
        if (_took && !isKept && Wait != TimeSpan.Zero)
        {
            _left = true;
            return false;
        }

        _took = true;
        if (shader is null)
        {
            shader = QuadShaders.CreatePixelShader(device, kind, PixelSpace.Uneven);
            _last = _made[(int)kind] = Time.GetTimestamp();
        }

        if (!HadTime(_made[(int)kind]))
        {
            return false;
        }

        _ready |= 1u << (int)kind;
        return true;
    }

    private bool HadTime(long made) => Wait >= TimeSpan.Zero && Time.GetElapsedTime(made) >= Wait;
}
