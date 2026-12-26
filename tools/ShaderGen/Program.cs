// Compiles the shaders of the Direct3D 11 renderer (design §5.2, "シェーダーのコンパイル"): src/XylemUI.Rendering.D3D11/QuadShaders.hlsl,
// once for each shader of ShaderOutput.Shaders, into src/XylemUI.Rendering.D3D11/QuadShaderBytecode.g.cs. Run it on Windows after
// every change of the source or of the list of shaders:
//
//   dotnet run --project tools/ShaderGen -c Release
//
// The output is committed; neither the build nor the gate runs this tool. ShaderSourceTests (every OS) fails while the output was
// made from another source, and ShaderBytecodeTests (Windows) while it is not what the compiler makes of it.
using XylemUI.Tools.ShaderGen;

if (!OperatingSystem.IsWindows())
{
    await Console.Error.WriteLineAsync("ShaderGen: the HLSL compiler, d3dcompiler_47.dll, is a part of Windows.");
    return 1;
}

string root = ShaderOutput.FindRoot(AppContext.BaseDirectory);
string source = await File.ReadAllTextAsync(Path.Combine(root, ShaderOutput.SourcePath));
var bytecode = new List<byte[]>();
foreach (Shader shader in ShaderOutput.Shaders)
{
    byte[] code = Compiler.Compile(source, shader);
    bytecode.Add(code);
    Console.WriteLine($"{shader.Name}: {code.Length} bytes");
}

await File.WriteAllTextAsync(Path.Combine(root, ShaderOutput.OutputPath), ShaderOutput.Write(source, bytecode));
Console.WriteLine($"{bytecode.Count} shaders, {bytecode.Sum(static code => code.Length)} bytes, by d3dcompiler_47.dll {Compiler.Version}");
return 0;
