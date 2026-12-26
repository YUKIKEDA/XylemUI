using System.Text;
using XylemUI.Tools.ShaderGen;

namespace XylemUI.Rendering.D3D11.Tests;

// The compiled shaders in the repository, against what Windows' own compiler makes of the source (design §5.2,
// "シェーダーのコンパイル"). ShaderSourceTests in XylemUI.Core.Tests has the part that needs no compiler, for every OS.
public sealed class ShaderBytecodeTests
{
    /// <summary>
    /// The generated file holds what the compiler makes of each shader of the source.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The repository's <c>QuadShaders.hlsl</c> and <c>QuadShaderBytecode.g.cs</c>.
    ///
    /// Steps:
    /// - Compile every shader as tools/ShaderGen does, and write the generated file's text.
    ///
    /// Expected:
    /// - The text equals the repository's file. The message names the shader whose bytes differ, and the compiler's version.
    /// </remarks>
    [Fact]
    public void Bytecode_InTheRepository_IsWhatTheCompilerMakes()
    {
        string root = ShaderOutput.FindRoot(AppContext.BaseDirectory);
        string source = File.ReadAllText(Path.Combine(root, ShaderOutput.SourcePath));
        string kept = File.ReadAllText(Path.Combine(root, ShaderOutput.OutputPath)).ReplaceLineEndings("\n");
        byte[][] bytecode = [.. ShaderOutput.Shaders.Select(shader => Compiler.Compile(source, shader))];

        var differing = new StringBuilder();
        for (int i = 0; i < bytecode.Length; i++)
        {
            Shader shader = ShaderOutput.Shaders[i];
            if (!kept.Contains(ShaderOutput.Member(shader, bytecode[i]), StringComparison.Ordinal))
            {
                _ = differing.Append(' ').Append(shader.Name);
            }
        }

        Assert.True(differing.Length == 0, $"d3dcompiler_47.dll {Compiler.Version} makes other bytes for:{differing}. Run tools/ShaderGen.");
        Assert.True(ShaderOutput.Write(source, bytecode) == kept, "The generated file differs outside the bytecode. Run tools/ShaderGen.");
    }

    /// <summary>
    /// The shader source reads a state's rows with the length the renderer writes them with.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The repository's <c>QuadShaders.hlsl</c>.
    ///
    /// Steps:
    /// - Read the source.
    ///
    /// Expected:
    /// - Its <c>StateRows</c> is <c>QuadShaders.StateRows</c>.
    /// </remarks>
    [Fact]
    public void Source_StateRows_AreTheRenderers() =>
        Assert.Contains(
            $"static const uint StateRows = {QuadShaders.StateRows};",
            File.ReadAllText(Path.Combine(ShaderOutput.FindRoot(AppContext.BaseDirectory), ShaderOutput.SourcePath)),
            StringComparison.Ordinal
        );
}
