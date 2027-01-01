using System.Collections.Concurrent;
using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.Direct3D;

namespace Dustline.Engine.Graphics.DirectX12.Pipeline;

/// <summary>
/// Compiles HLSL shader source files into DirectX bytecode (DXBC) with local <c>#include</c>
/// resolution and strict warning diagnostics.
/// </summary>
public static class ShaderCompiler
{
    /// <summary>
    /// Compiles <paramref name="entryPoint"/> from <paramref name="shaderFilePath"/> targeting <paramref name="profile"/>
    /// (for example <c>vs_5_0</c> or <c>ps_5_0</c>).
    /// </summary>
    public static ReadOnlyMemory<byte> CompileFromFile(string shaderFilePath, string entryPoint, string profile) =>
        Compiled.GetOrAdd((shaderFilePath, entryPoint, profile), static shader => Compile(shader.Path, shader.Entry, shader.Profile));

    // Every mission builds its scene with the same shaders. A changed file counts after a new start, as live.ps1 does it.
    private static readonly ConcurrentDictionary<(string Path, string Entry, string Profile), byte[]> Compiled = new();

    private static byte[] Compile(string shaderFilePath, string entryPoint, string profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile);

        string fullPath = Path.GetFullPath(shaderFilePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"HLSL shader file not found: '{fullPath}'.", fullPath);
        }

        string baseDirectory = Path.GetDirectoryName(fullPath) ?? AppContext.BaseDirectory;
        ShaderFlags flags = ShaderFlags.EnableStrictness | ShaderFlags.WarningsAreErrors | ShaderFlags.OptimizationLevel3;

        using var includeHandler = new LocalFileIncludeHandler(baseDirectory);

        Result result = Compiler.CompileFromFile(
            fullPath,
            null,
            includeHandler,
            entryPoint,
            profile,
            flags,
            EffectFlags.None,
            out Blob? codeBlob,
            out Blob? errorBlob);

        using (codeBlob)
        using (errorBlob)
        {
            if (result.Failure || codeBlob is null)
            {
                string compilerMessage = errorBlob is not null ? errorBlob.AsString() : result.ToString();
                throw new InvalidOperationException(
                    $"Failed to compile HLSL '{fullPath}' ({entryPoint} / {profile}): {compilerMessage}");
            }

            return codeBlob.AsBytes().ToArray();
        }
    }

    private sealed class LocalFileIncludeHandler(string rootDirectory) : CallbackBase, Include
    {
        public Stream Open(IncludeType type, string fileName, Stream? parentStream)
        {
            string resolvedPath = Path.GetFullPath(Path.Combine(rootDirectory, fileName));
            return File.OpenRead(resolvedPath);
        }

        public void Close(Stream stream) => stream.Dispose();
    }
}
