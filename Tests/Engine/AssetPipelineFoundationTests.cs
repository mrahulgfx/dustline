using Dustline.Game.World;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Resources;
using Dustline.Engine.Resources.Caching;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Scene;

namespace Dustline.Tests.Engine;

internal static class AssetPipelineFoundationTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("Phase3: TexturedVertex is 64 bytes and TexturedEnvironment.hlsl compiles cleanly", VertexAndShaderCompile);
        runner.Run("Phase3: Texture colour spaces and neutral ORM/normal fallbacks follow glTF rules", TextureColorSpacesAndFallbacks);
        runner.Run("Phase3: MipChainGenerator produces complete mip chains down to 1x1", MipChainGeneration);
        runner.Run("Textures: block compression keeps colours, alpha and normals close to the original", BlockCompression);
        runner.Run("Textures: a model packs its own, once for all parts that share them, and the renderer has nothing left to do", ModelsPackTheirTextures);
        runner.Run("Textures: packed ones are kept in a folder, come back the same, and a damaged file or folder does no harm", StoreKeepsPackedTextures);
        runner.Run("Textures: small and odd-sized pictures stay exact", CompressionExceptions);
        runner.Run("Phase3: AssetCache shares repeated lookups and disposes entries deterministically", AssetCacheReuseAndDisposal);
        runner.Run("Phase3: ViewFrustum culls off-screen boxes and retains visible boxes", ViewFrustumCulling);
        runner.Run("Phase3: LevelGeometryLoader parses all 899 Outpost 07 prop placements and 7 signs", PropAndSignPlacementParsing);
    }

    private static void VertexAndShaderCompile()
    {
        int stride = Unsafe.SizeOf<TexturedVertex>();
        TestRunner.AssertTrue(stride == TexturedVertex.SizeInBytes && stride == 64, $"Expected 64-byte TexturedVertex, got {stride}.");

        string shaderPath = Path.Combine(AppContext.BaseDirectory, "Shaders", "Materials", "TexturedEnvironment.hlsl");
        ReadOnlyMemory<byte> vs = ShaderCompiler.CompileFromFile(shaderPath, "VSMain", "vs_5_0");
        ReadOnlyMemory<byte> ps = ShaderCompiler.CompileFromFile(shaderPath, "PSMain", "ps_5_0");
        TestRunner.AssertTrue(vs.Length > 200 && ps.Length > 200, "Compiled TexturedEnvironment shaders must produce non-empty DXBC.");
    }

    private static void TextureColorSpacesAndFallbacks()
    {
        TestRunner.AssertTrue(SemanticTextureColorSpace.GetColorSpace(SemanticTextureSlot.BaseColor) == TextureColorSpace.Srgb, "BaseColor must be sRGB.");
        TestRunner.AssertTrue(SemanticTextureColorSpace.GetColorSpace(SemanticTextureSlot.Emissive) == TextureColorSpace.Srgb, "Emissive must be sRGB.");
        TestRunner.AssertTrue(SemanticTextureColorSpace.GetColorSpace(SemanticTextureSlot.Normal) == TextureColorSpace.Linear, "Normal must be Linear.");
        TestRunner.AssertTrue(SemanticTextureColorSpace.GetColorSpace(SemanticTextureSlot.MetallicRoughnessOrm) == TextureColorSpace.Linear, "ORM must be Linear.");
        TestRunner.AssertTrue(SemanticTextureColorSpace.GetColorSpace(SemanticTextureSlot.Occlusion) == TextureColorSpace.Linear, "Occlusion must be Linear.");

        DecodedTextureData orm = MipChainGenerator.CreateNeutralOrmFallback();
        byte[] ormPixel = orm.MipLevels[0].Bytes;
        TestRunner.AssertTrue(ormPixel[0] == 255, "Missing AO fallback in ORM red channel must be 255 (white = 1.0), never black.");

        DecodedTextureData normal = MipChainGenerator.CreateFlatNormalFallback();
        byte[] nPixel = normal.MipLevels[0].Bytes;
        TestRunner.AssertTrue(nPixel[0] == 128 && nPixel[1] == 128 && nPixel[2] == 255, "Flat normal fallback must encode (0, 0, +1).");

        TestRunner.AssertTrue(DustlineMaterialCatalog.TryResolveSharedFinish("concrete") is not null, "concrete finish must resolve.");
        TestRunner.AssertTrue(DustlineMaterialCatalog.TryResolveSharedFinish("metal") is not null, "metal finish must resolve.");
    }

    private static void MipChainGeneration()
    {
        byte[] mip0 = new byte[16 * 8 * 4];
        Array.Fill(mip0, (byte)200);
        DecodedTextureData tex = MipChainGenerator.BuildWithMips("test_16x8", 16, 8, mip0, TextureColorSpace.Srgb);

        // 16x8 -> 8x4 -> 4x2 -> 2x1 -> 1x1 = 5 levels
        TestRunner.AssertTrue(tex.MipLevels.Count == 5, $"Expected 5 mip levels for 16x8, got {tex.MipLevels.Count}.");
        TextureMipLevel last = tex.MipLevels[^1];
        TestRunner.AssertTrue(last.Width == 1 && last.Height == 1 && last.Bytes[0] == 200, "Final mip must be 1x1 preserving uniform value.");
    }

    private static void StoreKeepsPackedTextures()
    {
        string folder = Path.Combine(Path.GetTempPath(), "Dustline-StoreTests-" + Guid.NewGuid().ToString("N"));
        int decoded = 0;
        DecodedTextureData Decode()
        {
            decoded++;
            return MipChainGenerator.BuildWithMips("p", 256, 256, [.. Enumerable.Range(0, 256 * 256 * 4).Select(i => (byte)(i * 7 / 5))], TextureColorSpace.Srgb);
        }

        DecodedTextureData Take() => PackedTextureStore.Take("p", SemanticTextureSlot.BaseColor, Decode);
        void AssertSame(DecodedTextureData got, string when)
        {
            DecodedTextureData want = BlockCompressor.Compress(Decode(), SemanticTextureSlot.BaseColor);
            decoded--;
            TestRunner.AssertTrue(got.Encoding == want.Encoding && got.ColorSpace == want.ColorSpace && (got.Width, got.Height) == (want.Width, want.Height)
                && got.MipLevels.Count == want.MipLevels.Count && got.MipLevels.Zip(want.MipLevels).All(pair => pair.First.Width == pair.Second.Width
                    && pair.First.Height == pair.Second.Height && pair.First.Bytes.AsSpan().SequenceEqual(pair.Second.Bytes)), $"Another picture {when}.");
        }

        try
        {
            TestRunner.AssertTrue(Take().Encoding == TextureEncoding.Rgba8 && decoded == 1, "Without a folder nothing changes.");
            PackedTextureStore.Folder = folder;
            AssertSame(Take(), "when it is made");
            AssertSame(Take(), "from the folder");
            TestRunner.AssertTrue(decoded == 2, "The second time nothing is unpacked.");
            string file = Directory.GetFiles(folder).Single();
            byte[] whole = File.ReadAllBytes(file);
            File.WriteAllBytes(file, whole[..(whole.Length / 2)]);
            AssertSame(Take(), "after the file was cut short");
            TestRunner.AssertTrue(decoded == 3 && File.ReadAllBytes(file).AsSpan().SequenceEqual(whole), "A damaged file is made again.");
            // A file where the folder should be: nothing can be written there.
            PackedTextureStore.Folder = file;
            AssertSame(Take(), "without a place to keep it");
        }
        finally
        {
            PackedTextureStore.Folder = null;
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    private static void ModelsPackTheirTextures()
    {
        DecodedTextureData picture = MipChainGenerator.BuildWithMips("skin", 256, 256, new byte[256 * 256 * 4], TextureColorSpace.Srgb);
        DecodedTextureData bumps = MipChainGenerator.BuildWithMips("bumps", 256, 256, new byte[256 * 256 * 4], TextureColorSpace.Linear);
        var textures = new Dictionary<string, DecodedTextureData> { ["skin"] = picture, ["bumps"] = bumps };
        LoadedModelAsset Half() => new("half", [new ModelLodLevel(0, [new ModelPrimitivePart("p", new TexturedVertex[3], [0, 1, 2],
            new SurfaceMaterialDefinition { Name = "m", BaseColorTextureKey = "skin", NormalTextureKey = "bumps", OrmTextureKey = "elsewhere.jpg" }, default)])], default, textures);
        LoadedModelAsset one = Half();
        LoadedModelAsset other = Half();
        var packed = new Dictionary<DecodedTextureData, DecodedTextureData>();
        one.PackTextures(packed);
        other.PackTextures(packed);
        TestRunner.AssertTrue(one.EmbeddedTextures["skin"].Encoding == TextureEncoding.Bc3 && one.EmbeddedTextures["bumps"].Encoding == TextureEncoding.Bc5, "Each as its use asks for.");
        TestRunner.AssertTrue(packed.Count == 2 && ReferenceEquals(one.EmbeddedTextures["skin"], other.EmbeddedTextures["skin"]), "Shared ones are packed once.");
        TestRunner.AssertTrue(ReferenceEquals(BlockCompressor.Compress(one.EmbeddedTextures["skin"], SemanticTextureSlot.BaseColor), one.EmbeddedTextures["skin"]), "The renderer takes them as they are.");
    }

    private static void BlockCompression()
    {
        // Smooth gradients with a hard diagonal edge in alpha, like the outline of a leaf.
        const int size = 256;
        var rgba = new byte[size * size * 4];
        for (int i = 0; i < size * size; i++)
        {
            (int y, int x) = Math.DivRem(i, size);
            rgba[i * 4] = (byte)x;
            rgba[(i * 4) + 1] = (byte)((x + y) / 2);
            rgba[(i * 4) + 2] = (byte)(255 - x);
            rgba[(i * 4) + 3] = (byte)(x > y ? 255 : 0);
        }

        void Check(SemanticTextureSlot slot, bool withAlpha, TextureEncoding expected, int bytesPerBlock, int[] channels, int tolerance)
        {
            byte[] source = [.. rgba];
            for (int i = 3; !withAlpha && i < source.Length; i += 4)
            {
                source[i] = 255;
            }

            DecodedTextureData packed = BlockCompressor.Compress(
                MipChainGenerator.BuildWithMips("t", size, size, source, SemanticTextureColorSpace.GetColorSpace(slot)), slot);
            TestRunner.AssertTrue(packed.Encoding == expected && packed.MipLevels.Count == 9, $"{slot} became {packed.Encoding}.");
            // 64, 32, 16, 8, 4 and 2 blocks across, then three mipmaps of a single block.
            TestRunner.AssertTrue(packed.TotalSizeBytes == (4096 + 1024 + 256 + 64 + 16 + 4 + 1 + 1 + 1) * bytesPerBlock, $"Unexpected size {packed.TotalSizeBytes}.");
            byte[] restored = Unpack(packed.MipLevels[0], expected);
            for (int i = 0; i < restored.Length; i += 4)
            {
                foreach (int channel in channels)
                {
                    if (Math.Abs(restored[i + channel] - source[i + channel]) > tolerance)
                    {
                        throw new InvalidOperationException($"{expected} changed channel {channel} of pixel {i / 4} from {source[i + channel]} to {restored[i + channel]}.");
                    }
                }
            }
        }

        Check(SemanticTextureSlot.BaseColor, withAlpha: false, TextureEncoding.Bc1, 8, [0, 1, 2], 8);
        Check(SemanticTextureSlot.BaseColor, withAlpha: true, TextureEncoding.Bc3, 16, [0, 1, 2], 8);
        Check(SemanticTextureSlot.BaseColor, withAlpha: true, TextureEncoding.Bc3, 16, [3], 0);
        Check(SemanticTextureSlot.Normal, withAlpha: true, TextureEncoding.Bc5, 16, [0, 1], 1);
        // Shaders never read the alpha of these, so it must not double their size.
        Check(SemanticTextureSlot.MetallicRoughnessOrm, withAlpha: true, TextureEncoding.Bc1, 8, [0, 1, 2], 8);
    }

    private static void CompressionExceptions()
    {
        foreach (var (width, height) in new[] { (128, 128), (258, 256), (1, 1) })
        {
            var exact = new DecodedTextureData("t", width, height, TextureColorSpace.Srgb, [new TextureMipLevel(width, height, new byte[width * height * 4])]);
            TestRunner.AssertTrue(ReferenceEquals(BlockCompressor.Compress(exact, SemanticTextureSlot.BaseColor), exact), $"{width}x{height} must stay exact.");
        }
    }

    /// <summary>Reads blocks back by the Direct3D rules, independently of the compressor.</summary>
    private static byte[] Unpack(TextureMipLevel level, TextureEncoding encoding)
    {
        var rgba = new byte[level.Width * level.Height * 4];
        int blockBytes = encoding == TextureEncoding.Bc1 ? 8 : 16;
        for (int block = 0; block * blockBytes < level.Bytes.Length; block++)
        {
            ReadOnlySpan<byte> bytes = level.Bytes.AsSpan(block * blockBytes, blockBytes);
            (int down, int across) = Math.DivRem(block, level.Width / 4);
            for (int i = 0; i < 16; i++)
            {
                Span<byte> pixel = rgba.AsSpan(((((down * 4) + (i / 4)) * level.Width) + (across * 4) + (i % 4)) * 4, 4);
                if (encoding == TextureEncoding.Bc5)
                {
                    pixel[0] = Step(bytes, i);
                    pixel[1] = Step(bytes[8..], i);
                    continue;
                }

                pixel[3] = encoding == TextureEncoding.Bc3 ? Step(bytes, i) : (byte)255;
                ReadOnlySpan<byte> color = encoding == TextureEncoding.Bc3 ? bytes[8..] : bytes;
                int a = BitConverter.ToUInt16(color);
                int b = BitConverter.ToUInt16(color[2..]);
                TestRunner.AssertTrue(a >= b, "BC1 would fall into its three-step mode.");
                int index = (int)(BitConverter.ToUInt32(color[4..]) >> (2 * i)) & 3;
                float t = index switch { 0 => 0f, 1 => 1f, 2 => 1f / 3f, _ => 2f / 3f };
                pixel[0] = Mix((a >> 11) / 31f, (b >> 11) / 31f, t);
                pixel[1] = Mix(((a >> 5) & 63) / 63f, ((b >> 5) & 63) / 63f, t);
                pixel[2] = Mix((a & 31) / 31f, (b & 31) / 31f, t);
            }
        }

        return rgba;

        static byte Mix(float a, float b, float t) => (byte)MathF.Round((a + ((b - a) * t)) * 255f);

        static byte Step(ReadOnlySpan<byte> bytes, int pixel)
        {
            int index = (int)((BitConverter.ToUInt64(bytes) >> (16 + (3 * pixel))) & 7);
            float t = index switch { 0 => 0f, 1 => 1f, _ => (index - 1) / 7f };
            return Mix(bytes[0] / 255f, bytes[1] / 255f, t);
        }
    }

    private static void AssetCacheReuseAndDisposal()
    {
        int loads = 0;
        var cache = new AssetCache<DisposableProbe>();

        DisposableProbe first = cache.GetOrAdd("Models\\Props\\old_military_crate.glb", _ =>
        {
            loads++;
            return new DisposableProbe();
        });

        for (int i = 0; i < 99; i++)
        {
            DisposableProbe repeated = cache.GetOrAdd("models/props/old_military_crate.glb", _ =>
            {
                loads++;
                return new DisposableProbe();
            });
            TestRunner.AssertTrue(ReferenceEquals(first, repeated), "Repeated lookups must share the exact cached instance.");
        }

        TestRunner.AssertTrue(loads == 1 && cache.MissCount == 1 && cache.HitCount == 99, "Expected 1 load and 99 cache hits.");

        cache.Dispose();
        TestRunner.AssertTrue(first.Disposed, "Disposing AssetCache must deterministically dispose IDisposable entries.");
    }

    private static void ViewFrustumCulling()
    {
        var camera = new FirstPersonCamera(Vector2.Zero, 1.65f, 0f, nearPlaneMeters: 0.1f, farPlaneMeters: 100f);
        Matrix4x4 vp = camera.CreateViewMatrix() * camera.CreateProjectionMatrix(16f / 9f);
        ViewFrustum frustum = ViewFrustum.FromViewProjection(vp);

        var frontBox = new AxisAlignedBox(new Vector3(-1f, 0f, -15f), new Vector3(1f, 3f, -10f));
        var behindBox = new AxisAlignedBox(new Vector3(-1f, 0f, 5f), new Vector3(1f, 3f, 10f));
        var beyondFarBox = new AxisAlignedBox(new Vector3(-1f, 0f, -150f), new Vector3(1f, 3f, -130f));

        TestRunner.AssertTrue(frustum.Intersects(frontBox), "Box directly ahead must intersect frustum.");
        TestRunner.AssertTrue(!frustum.Intersects(behindBox), "Box behind camera must be culled.");
        TestRunner.AssertTrue(!frustum.Intersects(beyondFarBox), "Box beyond far plane must be culled.");
    }

    private static void PropAndSignPlacementParsing()
    {
        LevelData level = OutpostAssets.LoadLevel();

        TestRunner.AssertTrue(level.Props.Count == 899, $"Expected 899 props, got {level.Props.Count}.");
        TestRunner.AssertTrue(level.Signs.Count == 7, $"Expected 7 signs, got {level.Signs.Count}.");

        PropPlacement first = level.Props[0];
        TestRunner.AssertTrue(first.ModelId == "old_military_crate", $"Expected first prop old_military_crate, got {first.ModelId}.");
        Matrix4x4 world = first.CreateWorldMatrix();
        TestRunner.AssertNear(world.M41, -14.5f, 1e-4f, "First prop translation X");
        TestRunner.AssertNear(world.M43, 4.0f, 1e-4f, "First prop translation Z");
    }

    private sealed class DisposableProbe : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}
