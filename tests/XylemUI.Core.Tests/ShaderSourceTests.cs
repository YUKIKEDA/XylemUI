using XylemUI.Tools.ShaderGen;

namespace XylemUI.Tests;

// The compiled shaders of the Direct3D 11 renderer against their source (design §5.2, "シェーダーのコンパイル"), without a compiler: on every
// OS, so that a change made where there is none cannot leave them behind. ShaderBytecodeTests in XylemUI.Rendering.D3D11.Tests
// compiles the source and compares the bytes, on Windows.
public sealed class ShaderSourceTests
{
    /// <summary>
    /// The compiled shaders in the repository were made from the source beside them and from the tool's list of shaders.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The repository's <c>QuadShaders.hlsl</c> and <c>QuadShaderBytecode.g.cs</c>.
    ///
    /// Steps:
    /// - Compute the line that names the source, from the source and the list of shaders.
    ///
    /// Expected:
    /// - The generated file holds the line. The line of a source with one more character is another one.
    /// </remarks>
    [Fact]
    public void Bytecode_InTheRepository_NamesItsSource()
    {
        string root = ShaderOutput.FindRoot(AppContext.BaseDirectory);
        string source = File.ReadAllText(Path.Combine(root, ShaderOutput.SourcePath));
        string line = ShaderOutput.SourceLine(source);

        Assert.True(
            File.ReadAllText(Path.Combine(root, ShaderOutput.OutputPath)).Contains(line, StringComparison.Ordinal),
            "The compiled shaders were made from another source. Run tools/ShaderGen on Windows."
        );
        Assert.NotEqual(line, ShaderOutput.SourceLine(source + " "));
    }
}
