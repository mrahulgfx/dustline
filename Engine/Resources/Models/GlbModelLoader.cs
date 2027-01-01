using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Dustline.Engine.Animation;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Textures;
using SharpGLTF.Schema2;
using SharpGLTF.Validation;

namespace Dustline.Engine.Resources.Models;

/// <summary>
/// Loads and validates glTF 2.0 binary (<c>.glb</c>) and JSON (<c>.gltf</c>) 3D models into
/// engine <see cref="LoadedModelAsset"/> instances with node hierarchy transforms, <c>_lod0..2</c>
/// grouping, negative-scale winding correction, tangent stabilization, and embedded mipmapped textures.
/// </summary>
public static class GlbModelLoader
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.Ordinal)
    {
        "KHR_materials_emissive_strength",
        "KHR_materials_specular",
        "KHR_materials_ior",
        "KHR_materials_unlit"
    };

    /// <summary>
    /// Loads a <c>.glb</c> or <c>.gltf</c> model from disk.
    /// </summary>
    /// <param name="filePath">Path to the <c>.glb</c> or <c>.gltf</c> file.</param>
    /// <param name="logicalAssetKey">Optional logical key used to namespace embedded texture cache keys.</param>
    /// <param name="resolveFinish">Optional material lookup for meshes without embedded base color.</param>
    /// <param name="keepsPixels">Never takes its textures packed from <see cref="PackedTextureStore"/>, because somebody will paint on them.</param>
    public static LoadedModelAsset LoadFromFile(
        string filePath,
        string? logicalAssetKey = null,
        Func<string, SurfaceMaterialDefinition?>? resolveFinish = null,
        bool keepsPixels = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"Model file not found: '{filePath}'.", filePath);
        }

        string assetKey = (logicalAssetKey ?? Path.GetFileNameWithoutExtension(filePath)).Replace('\\', '/');
        ValidateGlbHeaderAndRequiredExtensions(filePath);

        ModelRoot modelRoot;
        try
        {
            // Skip external schema exceptions on harmless Blender exporter quirks while catching structural errors.
            var readSettings = new ReadSettings { Validation = ValidationMode.TryFix };
            modelRoot = ModelRoot.Load(filePath, readSettings);
        }
        catch (AssetLoadException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new AssetLoadException(
                filePath,
                "$",
                "GlbParse",
                $"SharpGLTF failed to load model: {exception.Message}",
                exception);
        }

        return ExtractModel(modelRoot, filePath, assetKey, resolveFinish, keepsPixels);
    }

    private static LoadedModelAsset ExtractModel(
        ModelRoot modelRoot,
        string filePath,
        string assetKey,
        Func<string, SurfaceMaterialDefinition?>? resolveFinish,
        bool keepsPixels)
    {
        foreach (string requiredExt in modelRoot.ExtensionsRequired)
        {
            if (!SupportedExtensions.Contains(requiredExt))
            {
                throw new AssetLoadException(
                    filePath,
                    "$",
                    requiredExt,
                    $"Required glTF extension '{requiredExt}' is not supported by Dustline.");
            }
        }

        SharpGLTF.Schema2.Scene? scene = modelRoot.DefaultScene ?? modelRoot.LogicalScenes.FirstOrDefault();
        if (scene is null)
        {
            throw new AssetLoadException(filePath, "$", "Scene", "glTF model contains no scenes.");
        }

        string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? AppContext.BaseDirectory;
        var embeddedTextures = new Dictionary<string, DecodedTextureData>(StringComparer.OrdinalIgnoreCase);
        var resolvedMaterials = new Dictionary<int, SurfaceMaterialDefinition>();
        var lodBuckets = new SortedDictionary<int, List<ModelPrimitivePart>>();

        foreach (Node rootNode in scene.VisualChildren)
        {
            TraverseNode(
                rootNode,
                Matrix4x4.Identity,
                inheritedLod: null,
                filePath,
                assetKey,
                baseDirectory,
                resolveFinish,
                embeddedTextures,
                keepsPixels,
                resolvedMaterials,
                lodBuckets);
        }

        if (lodBuckets.Count == 0)
        {
            throw new AssetLoadException(filePath, "$", "Meshes", "glTF scene contains no renderable triangle primitives.");
        }

        var lodLevels = new List<ModelLodLevel>(lodBuckets.Count);
        foreach ((int lodIndex, List<ModelPrimitivePart> parts) in lodBuckets)
        {
            lodLevels.Add(new ModelLodLevel(lodIndex, parts));
        }

        AxisAlignedBox overallBounds = ComputeUnionBounds(lodLevels[0].Parts);
        return new LoadedModelAsset(assetKey, lodLevels, overallBounds, embeddedTextures)
        {
            Skeleton = ExtractSkeleton(scene, filePath)
        };
    }

    private static Skeleton ExtractSkeleton(SharpGLTF.Schema2.Scene scene, string filePath)
    {
        var names = new List<string>();
        var parents = new List<int>();
        var rest = new List<BoneTransform>();
        var indexOf = new Dictionary<Node, int>();
        Skin? skin = null;

        void Visit(Node node, int parent)
        {
            var local = node.LocalTransform.GetDecomposed();
            indexOf[node] = names.Count;
            names.Add(node.Name ?? string.Empty);
            parents.Add(parent);
            rest.Add(new BoneTransform(local.Translation, Quaternion.Normalize(local.Rotation), local.Scale.X));
            skin ??= node.Skin;
            int self = names.Count - 1;
            foreach (Node child in node.VisualChildren)
            {
                Visit(child, self);
            }
        }

        foreach (Node root in scene.VisualChildren)
        {
            Visit(root, -1);
        }

        if (skin is null)
        {
            return new Skeleton([.. names], [.. parents], [.. rest], [], []);
        }

        if (skin.Joints.Any(joint => !indexOf.ContainsKey(joint)))
        {
            throw new AssetLoadException(filePath, "$", "Skin", "A joint lies outside the scene.");
        }

        return new Skeleton([.. names], [.. parents], [.. rest],
            [.. skin.Joints.Select(joint => indexOf[joint])], [.. skin.InverseBindMatrices]);
    }

    private static SkinInfluence[] ReadInfluences(MeshPrimitive primitive, int vertexCount, string filePath, string primLabel)
    {
        IList<Vector4>? joints = primitive.GetVertexAccessor("JOINTS_0")?.AsVector4Array();
        IList<Vector4>? weights = primitive.GetVertexAccessor("WEIGHTS_0")?.AsVector4Array();
        if (joints?.Count != vertexCount || weights?.Count != vertexCount)
        {
            throw new AssetLoadException(filePath, primLabel, "JOINTS_0", "A skinned mesh needs joints and weights for every vertex.");
        }

        var influences = new SkinInfluence[vertexCount];
        for (int i = 0; i < vertexCount; i++)
        {
            Vector4 weight = weights[i];
            float sum = weight.X + weight.Y + weight.Z + weight.W;
            influences[i] = new SkinInfluence(
                (ushort)joints[i].X, (ushort)joints[i].Y, (ushort)joints[i].Z, (ushort)joints[i].W,
                sum > 1e-5f ? weight / sum : Vector4.UnitX);
        }

        return influences;
    }

    private static void TraverseNode(
        Node node,
        in Matrix4x4 parentTransform,
        int? inheritedLod,
        string filePath,
        string assetKey,
        string baseDirectory,
        Func<string, SurfaceMaterialDefinition?>? resolveFinish,
        Dictionary<string, DecodedTextureData> embeddedTextures,
        bool keepsPixels,
        Dictionary<int, SurfaceMaterialDefinition> resolvedMaterials,
        SortedDictionary<int, List<ModelPrimitivePart>> lodBuckets)
    {
        Matrix4x4 worldTransform = node.LocalMatrix * parentTransform;
        int? currentLod = inheritedLod ?? TryParseLodSuffix(node.Name);

        if (node.Mesh is Mesh mesh)
        {
            int targetLod = currentLod ?? (TryParseLodSuffix(mesh.Name) ?? 0);
            ExtractMeshPrimitives(
                mesh,
                // glTF places a skinned mesh by its joints alone and ignores the node that holds it.
                node.Skin is null ? worldTransform : Matrix4x4.Identity,
                node.Skin is not null,
                targetLod,
                filePath,
                assetKey,
                baseDirectory,
                resolveFinish,
                embeddedTextures,
                keepsPixels,
                resolvedMaterials,
                lodBuckets);
        }

        foreach (Node child in node.VisualChildren)
        {
            TraverseNode(
                child,
                worldTransform,
                currentLod,
                filePath,
                assetKey,
                baseDirectory,
                resolveFinish,
                embeddedTextures,
                keepsPixels,
                resolvedMaterials,
                lodBuckets);
        }
    }

    private static void ExtractMeshPrimitives(
        Mesh mesh,
        in Matrix4x4 nodeTransform,
        bool skinned,
        int lodIndex,
        string filePath,
        string assetKey,
        string baseDirectory,
        Func<string, SurfaceMaterialDefinition?>? resolveFinish,
        Dictionary<string, DecodedTextureData> embeddedTextures,
        bool keepsPixels,
        Dictionary<int, SurfaceMaterialDefinition> resolvedMaterials,
        SortedDictionary<int, List<ModelPrimitivePart>> lodBuckets)
    {
        bool reverseWinding = nodeTransform.GetDeterminant() < 0f;
        Matrix4x4 normalMatrix = ComputeNormalMatrix(nodeTransform);

        for (int primIndex = 0; primIndex < mesh.Primitives.Count; primIndex++)
        {
            MeshPrimitive primitive = mesh.Primitives[primIndex];
            string primLabel = $"{mesh.Name ?? $"Mesh{mesh.LogicalIndex}"}#Prim{primIndex}";

            if (primitive.DrawPrimitiveType != PrimitiveType.TRIANGLES)
            {
                throw new AssetLoadException(
                    filePath,
                    primLabel,
                    "PrimitiveType",
                    $"Unsupported glTF primitive topology '{primitive.DrawPrimitiveType}'; only TRIANGLES are supported.");
            }

            Accessor? posAccessor = primitive.GetVertexAccessor("POSITION");
            if (posAccessor is null || posAccessor.Count == 0)
            {
                throw new AssetLoadException(filePath, primLabel, "POSITION", "Mesh primitive is missing POSITION vertex attribute.");
            }

            IList<Vector3> positions = posAccessor.AsVector3Array();
            IList<Vector3>? normals = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
            IList<Vector4>? tangents = primitive.GetVertexAccessor("TANGENT")?.AsVector4Array();
            IList<Vector2>? texCoords = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
            IList<Vector4>? colors = ReadVertexColors(primitive);

            uint[] indices = ExtractTriangleIndices(primitive, positions.Count, reverseWinding, filePath, primLabel);
            if (indices.Length == 0)
            {
                continue;
            }

            var vertices = new TexturedVertex[positions.Count];
            Vector3 minBounds = new(float.PositiveInfinity);
            Vector3 maxBounds = new(float.NegativeInfinity);

            for (int v = 0; v < positions.Count; v++)
            {
                Vector3 rawPos = positions[v];
                if (!float.IsFinite(rawPos.X) || !float.IsFinite(rawPos.Y) || !float.IsFinite(rawPos.Z))
                {
                    throw new AssetLoadException(filePath, primLabel, "POSITION", $"Non-finite vertex position at index {v}.");
                }

                Vector3 transformedPos = Vector3.Transform(rawPos, nodeTransform);
                minBounds = Vector3.Min(minBounds, transformedPos);
                maxBounds = Vector3.Max(maxBounds, transformedPos);

                Vector3 normal = normals is not null
                    ? SafeNormalize(Vector3.TransformNormal(normals[v], normalMatrix), Vector3.UnitY)
                    : Vector3.Zero;

                Vector4 tangent = Vector4.Zero;
                if (tangents is not null)
                {
                    Vector4 rawTan = tangents[v];
                    Vector3 transformedTan = Vector3.TransformNormal(new Vector3(rawTan.X, rawTan.Y, rawTan.Z), nodeTransform);
                    float tanLen = transformedTan.Length();
                    if (tanLen > 1e-4f)
                    {
                        float handedness = rawTan.W >= 0f ? 1f : -1f;
                        if (reverseWinding)
                        {
                            handedness = -handedness;
                        }

                        tangent = new Vector4(transformedTan / tanLen, handedness);
                    }
                }

                Vector2 uv = texCoords is not null ? texCoords[v] : Vector2.Zero;
                Vector4 color = colors is not null ? colors[v] : Vector4.One;

                vertices[v] = new TexturedVertex(transformedPos, normal, tangent, uv, color);
            }

            if (normals is null)
            {
                PopulateGeometricNormals(vertices, indices);
            }

            // Guarantee valid orthonormal tangents even when Blender leaves zero tangents along UV seams.
            EnsureValidTangents(vertices);

            SurfaceMaterialDefinition material = ResolveMaterial(
                primitive.Material,
                filePath,
                assetKey,
                baseDirectory,
                resolveFinish,
                embeddedTextures,
                keepsPixels,
                resolvedMaterials);

            if (!lodBuckets.TryGetValue(lodIndex, out List<ModelPrimitivePart>? bucket))
            {
                bucket = [];
                lodBuckets.Add(lodIndex, bucket);
            }

            bucket.Add(new ModelPrimitivePart(primLabel, vertices, indices, skinned ? material with { MayShowSkin = true } : material, new AxisAlignedBox(minBounds, maxBounds))
            {
                Influences = skinned ? ReadInfluences(primitive, vertices.Length, filePath, primLabel) : []
            });
        }
    }

    private static SurfaceMaterialDefinition ResolveMaterial(
        Material? gltfMaterial,
        string filePath,
        string assetKey,
        string baseDirectory,
        Func<string, SurfaceMaterialDefinition?>? resolveFinish,
        Dictionary<string, DecodedTextureData> embeddedTextures,
        bool keepsPixels,
        Dictionary<int, SurfaceMaterialDefinition> resolvedMaterials)
    {
        if (gltfMaterial is null)
        {
            return SurfaceMaterialDefinition.CreateDefault();
        }

        if (resolvedMaterials.TryGetValue(gltfMaterial.LogicalIndex, out SurfaceMaterialDefinition? cached))
        {
            return cached;
        }

        string matName = string.IsNullOrWhiteSpace(gltfMaterial.Name)
            ? $"Material_{gltfMaterial.LogicalIndex}"
            : gltfMaterial.Name;

        MaterialChannel? baseColorChannel = gltfMaterial.FindChannel("BaseColor");
        Texture? baseColorTex = baseColorChannel?.Texture;

        // Level meshes (outpost.glb, camp.glb) carry named materials without embedded textures;
        // bind them to Dustline's shared environment PBR textures.
        if (resolveFinish is not null && baseColorTex is null)
        {
            SurfaceMaterialDefinition? sharedFinish = resolveFinish(matName);
            if (sharedFinish is not null)
            {
                resolvedMaterials[gltfMaterial.LogicalIndex] = sharedFinish;
                return sharedFinish;
            }
        }

        Vector4 baseColorFactor = baseColorChannel?.Color ?? Vector4.One;
        string? baseColorKey = ExtractTexture(baseColorTex, SemanticTextureSlot.BaseColor, filePath, assetKey, baseDirectory, embeddedTextures, keepsPixels);

        MaterialChannel? normalChannel = gltfMaterial.FindChannel("Normal");
        float normalScale = GetChannelParameter(normalChannel, "NormalScale", 1.0f);
        string? normalKey = ExtractTexture(normalChannel?.Texture, SemanticTextureSlot.Normal, filePath, assetKey, baseDirectory, embeddedTextures, keepsPixels);

        MaterialChannel? mrChannel = gltfMaterial.FindChannel("MetallicRoughness");
        float metallic = GetChannelParameter(mrChannel, "MetallicFactor", 0.0f);
        float roughness = GetChannelParameter(mrChannel, "RoughnessFactor", 0.85f);
        Texture? mrTex = mrChannel?.Texture;

        MaterialChannel? occChannel = gltfMaterial.FindChannel("Occlusion");
        float occStrength = GetChannelParameter(occChannel, "OcclusionStrength", 1.0f);
        Texture? occTex = occChannel?.Texture;

        string? ormKey = null;
        bool hasOcclusionInOrm = false;

        if (mrTex is not null)
        {
            ormKey = ExtractTexture(mrTex, SemanticTextureSlot.MetallicRoughnessOrm, filePath, assetKey, baseDirectory, embeddedTextures, keepsPixels);
            // In glTF 2.0, packed ORM textures share the same image between MetallicRoughness and Occlusion.
            hasOcclusionInOrm = occTex?.PrimaryImage is not null
                && mrTex.PrimaryImage is not null
                && occTex.PrimaryImage.LogicalIndex == mrTex.PrimaryImage.LogicalIndex;
        }
        else if (occTex is not null)
        {
            ormKey = ExtractStandaloneOcclusionAsOrm(occTex, filePath, assetKey, baseDirectory, embeddedTextures);
            hasOcclusionInOrm = ormKey is not null;
        }

        MaterialChannel? emissiveChannel = gltfMaterial.FindChannel("Emissive");
        Vector4 emissiveRgba = emissiveChannel?.Color ?? Vector4.Zero;
        float emissiveStrength = GetChannelParameter(emissiveChannel, "EmissiveStrength", 1.0f);
        // Clamp HDR emissive strengths to a tasteful range before Phase 4 bloom/HDR arrives.
        Vector3 emissiveFactor = Vector3.Clamp(
            new Vector3(emissiveRgba.X, emissiveRgba.Y, emissiveRgba.Z) * MathF.Min(emissiveStrength, 2.5f),
            Vector3.Zero,
            new Vector3(2.5f));
        string? emissiveKey = ExtractTexture(emissiveChannel?.Texture, SemanticTextureSlot.Emissive, filePath, assetKey, baseDirectory, embeddedTextures, keepsPixels);

        AlphaRenderMode alphaMode = gltfMaterial.Alpha switch
        {
            AlphaMode.MASK => AlphaRenderMode.Mask,
            AlphaMode.BLEND => AlphaRenderMode.Blend,
            _ => AlphaRenderMode.Opaque
        };

        var definition = new SurfaceMaterialDefinition
        {
            Name = matName,
            BaseColorFactor = baseColorFactor,
            MetallicFactor = Math.Clamp(metallic, 0f, 1f),
            RoughnessFactor = Math.Clamp(roughness, 0.04f, 1f),
            NormalScale = Math.Clamp(normalScale, 0f, 2f),
            OcclusionStrength = Math.Clamp(occStrength, 0f, 1f),
            EmissiveFactor = emissiveFactor,
            AlphaMode = alphaMode,
            AlphaCutoff = Math.Clamp(gltfMaterial.AlphaCutoff, 0.01f, 0.99f),
            DoubleSided = gltfMaterial.DoubleSided,
            HasOcclusionInOrm = hasOcclusionInOrm,
            BaseColorTextureKey = baseColorKey,
            NormalTextureKey = normalKey,
            OrmTextureKey = ormKey,
            EmissiveTextureKey = emissiveKey
        };

        resolvedMaterials[gltfMaterial.LogicalIndex] = definition;
        return definition;
    }

    private static string? ExtractTexture(
        Texture? texture,
        SemanticTextureSlot slot,
        string filePath,
        string assetKey,
        string baseDirectory,
        Dictionary<string, DecodedTextureData> embeddedTextures,
        bool keepsPixels)
    {
        SharpGLTF.Schema2.Image? image = texture?.PrimaryImage;
        if (image is null)
        {
            return null;
        }

        TextureColorSpace colorSpace = SemanticTextureColorSpace.GetColorSpace(slot);

        // External URI image reference when SourceUri is a relative file path.
        if (!string.IsNullOrWhiteSpace(image.Content.SourcePath))
        {
            string fullExternalPath = Path.GetFullPath(Path.Combine(baseDirectory, image.Content.SourcePath));
            if (!File.Exists(fullExternalPath))
            {
                throw new AssetLoadException(filePath, $"Image_{image.LogicalIndex}", "ExternalTexture", $"Referenced external texture not found: '{fullExternalPath}'.");
            }

            string extKey = $"{fullExternalPath}#{colorSpace}";
            if (!embeddedTextures.ContainsKey(extKey))
            {
                embeddedTextures[extKey] = ImageTextureDecoder.DecodeFromFile(fullExternalPath, slot, extKey);
            }

            return extKey;
        }

        // Named after what is in it, so that models with the same picture, such as the arms of every gun, share one texture.
        ReadOnlyMemory<byte> imageBytes = image.Content.Content;
        string embeddedKey = $"embedded#{Convert.ToHexStringLower(SHA256.HashData(imageBytes.Span))}_{slot}";
        if (!embeddedTextures.ContainsKey(embeddedKey))
        {
            DecodedTextureData Decode() => ImageTextureDecoder.DecodeFromMemory(imageBytes.Span, embeddedKey, filePath, slot);
            embeddedTextures[embeddedKey] = keepsPixels ? Decode() : PackedTextureStore.Take(embeddedKey, slot, Decode);
        }

        return embeddedKey;
    }

    private static string? ExtractStandaloneOcclusionAsOrm(
        Texture texture,
        string filePath,
        string assetKey,
        string baseDirectory,
        Dictionary<string, DecodedTextureData> embeddedTextures)
    {
        SharpGLTF.Schema2.Image? image = texture.PrimaryImage;
        if (image is null)
        {
            return null;
        }

        string ormKey = $"{assetKey}#img{image.LogicalIndex}_StandaloneAoOrm";
        if (!embeddedTextures.ContainsKey(ormKey))
        {
            ReadOnlySpan<byte> bytes = !string.IsNullOrWhiteSpace(image.Content.SourcePath)
                ? File.ReadAllBytes(Path.GetFullPath(Path.Combine(baseDirectory, image.Content.SourcePath)))
                : image.Content.Content.Span;
            embeddedTextures[ormKey] = ImageTextureDecoder.DecodeStandaloneOcclusionAsOrm(bytes, ormKey, filePath);
        }

        return ormKey;
    }

    private static float GetChannelParameter(MaterialChannel? channel, string parameterName, float defaultValue)
    {
        if (channel is null)
        {
            return defaultValue;
        }

        foreach (IMaterialParameter param in channel.Value.Parameters)
        {
            if (string.Equals(param.Name, parameterName, StringComparison.OrdinalIgnoreCase) && param.Value is float f)
            {
                return f;
            }
        }

        return defaultValue;
    }

    private static IList<Vector4>? ReadVertexColors(MeshPrimitive primitive)
    {
        Accessor? colorAccessor = primitive.GetVertexAccessor("COLOR_0");
        if (colorAccessor is null)
        {
            return null;
        }

        return colorAccessor.Dimensions == DimensionType.VEC3
            ? colorAccessor.AsVector3Array().Select(static c => new Vector4(c, 1f)).ToArray()
            : colorAccessor.AsColorArray();
    }

    private static uint[] ExtractTriangleIndices(
        MeshPrimitive primitive,
        int vertexCount,
        bool reverseWinding,
        string filePath,
        string primLabel)
    {
        IList<uint>? rawIndices = primitive.IndexAccessor?.AsIndicesArray();
        int count = rawIndices?.Count ?? vertexCount;
        if (count % 3 != 0)
        {
            throw new AssetLoadException(filePath, primLabel, "Indices", $"Triangle index count {count} is not a multiple of 3.");
        }

        var result = new uint[count];
        for (int i = 0; i < count; i += 3)
        {
            uint i0 = rawIndices is not null ? rawIndices[i] : (uint)i;
            uint i1 = rawIndices is not null ? rawIndices[i + 1] : (uint)(i + 1);
            uint i2 = rawIndices is not null ? rawIndices[i + 2] : (uint)(i + 2);

            if (i0 >= vertexCount || i1 >= vertexCount || i2 >= vertexCount)
            {
                throw new AssetLoadException(filePath, primLabel, "Indices", $"Triangle index exceeds vertex count {vertexCount}.");
            }

            result[i] = i0;
            result[i + 1] = reverseWinding ? i2 : i1;
            result[i + 2] = reverseWinding ? i1 : i2;
        }

        return result;
    }

    private static void PopulateGeometricNormals(TexturedVertex[] vertices, uint[] indices)
    {
        var accumulated = new Vector3[vertices.Length];
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = (int)indices[i];
            int b = (int)indices[i + 1];
            int c = (int)indices[i + 2];
            Vector3 faceNormal = Vector3.Cross(vertices[b].Position - vertices[a].Position, vertices[c].Position - vertices[a].Position);
            accumulated[a] += faceNormal;
            accumulated[b] += faceNormal;
            accumulated[c] += faceNormal;
        }

        for (int v = 0; v < vertices.Length; v++)
        {
            TexturedVertex cur = vertices[v];
            vertices[v] = cur with { Normal = SafeNormalize(accumulated[v], Vector3.UnitY) };
        }
    }

    private static void EnsureValidTangents(TexturedVertex[] vertices)
    {
        for (int v = 0; v < vertices.Length; v++)
        {
            TexturedVertex cur = vertices[v];
            Vector3 t = new(cur.Tangent.X, cur.Tangent.Y, cur.Tangent.Z);
            // Orthonormalize against normal; generate a deterministic perpendicular tangent if missing/degenerate.
            t -= cur.Normal * Vector3.Dot(t, cur.Normal);
            if (t.LengthSquared() < 1e-6f || MathF.Abs(cur.Tangent.W) < 0.5f)
            {
                Vector3 axis = MathF.Abs(cur.Normal.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX;
                t = Vector3.Normalize(Vector3.Cross(axis, cur.Normal));
                vertices[v] = cur with { Tangent = new Vector4(t, 1f) };
            }
            else
            {
                vertices[v] = cur with { Tangent = new Vector4(Vector3.Normalize(t), cur.Tangent.W >= 0f ? 1f : -1f) };
            }
        }
    }

    private static Matrix4x4 ComputeNormalMatrix(in Matrix4x4 transform)
    {
        if (Matrix4x4.Invert(transform, out Matrix4x4 inverted))
        {
            return Matrix4x4.Transpose(inverted);
        }

        return transform;
    }

    private static Vector3 SafeNormalize(Vector3 value, Vector3 fallback)
    {
        float lenSq = value.LengthSquared();
        return lenSq > 1e-8f ? value / MathF.Sqrt(lenSq) : fallback;
    }

    private static int? TryParseLodSuffix(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        int idx = name.LastIndexOf("_lod", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0 && idx + 4 < name.Length && char.IsAsciiDigit(name[idx + 4]))
        {
            return name[idx + 4] - '0';
        }

        return null;
    }

    private static AxisAlignedBox ComputeUnionBounds(IReadOnlyList<ModelPrimitivePart> parts)
    {
        Vector3 min = parts[0].LocalBounds.Min;
        Vector3 max = parts[0].LocalBounds.Max;
        for (int i = 1; i < parts.Count; i++)
        {
            min = Vector3.Min(min, parts[i].LocalBounds.Min);
            max = Vector3.Max(max, parts[i].LocalBounds.Max);
        }

        return new AxisAlignedBox(min, max);
    }

    private static void ValidateGlbHeaderAndRequiredExtensions(string filePath)
    {
        if (!filePath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using FileStream stream = File.OpenRead(filePath);
        if (stream.Length < 20)
        {
            throw new AssetLoadException(filePath, "$", "GlbHeader", "File is smaller than the 20-byte GLB header.");
        }

        Span<byte> header = stackalloc byte[20];
        stream.ReadExactly(header);

        uint magic = BitConverter.ToUInt32(header[..4]);
        uint version = BitConverter.ToUInt32(header.Slice(4, 4));
        uint jsonLength = BitConverter.ToUInt32(header.Slice(12, 4));
        uint chunkType = BitConverter.ToUInt32(header.Slice(16, 4));

        if (magic != 0x46546C67u) // "glTF"
        {
            throw new AssetLoadException(filePath, "$", "GlbHeader", $"Invalid GLB magic header 0x{magic:X8}.");
        }

        if (version != 2)
        {
            throw new AssetLoadException(filePath, "$", "GlbVersion", $"Unsupported glTF binary version {version}; expected 2.");
        }

        if (chunkType != 0x4E4F534Au || jsonLength == 0 || 20L + jsonLength > stream.Length) // "JSON"
        {
            throw new AssetLoadException(filePath, "$", "GlbJsonChunk", "Missing or truncated GLB JSON chunk.");
        }

        byte[] jsonBytes = new byte[jsonLength];
        stream.ReadExactly(jsonBytes);

        using JsonDocument doc = JsonDocument.Parse(jsonBytes);
        if (doc.RootElement.TryGetProperty("extensionsRequired", out JsonElement reqElement)
            && reqElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in reqElement.EnumerateArray())
            {
                string? ext = item.GetString();
                if (!string.IsNullOrWhiteSpace(ext) && !SupportedExtensions.Contains(ext))
                {
                    throw new AssetLoadException(
                        filePath,
                        "$",
                        ext,
                        $"Required glTF extension '{ext}' is not supported.");
                }
            }
        }
    }
}
