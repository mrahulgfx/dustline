using Dustline.Engine.Graphics.DirectX12.Presentation;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Dustline.Engine.Graphics.DirectX12.Pipeline;

/// <summary>
/// Owns the root signature and graphics pipeline state object (PSO) for solid lit 3D geometry
/// matching <c>Shaders/Geometry/SolidGeometry.hlsl</c> and <c>GeometryVertex</c>.
/// </summary>
public sealed class SolidGeometryPipeline : IDisposable
{
    /// <summary>Swap-chain backbuffer color format expected by this PSO.</summary>
    public const Format RenderTargetFormat = Format.R8G8B8A8_UNorm;

    private readonly ID3D12RootSignature _rootSignature;
    private readonly ID3D12PipelineState _pipelineState;
    private bool _disposed;

    /// <summary>Compiles the solid geometry shaders and constructs the root signature and PSO.</summary>
    public SolidGeometryPipeline(ID3D12Device device, string shaderFilePath, bool textured = false)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderFilePath);

        ReadOnlyMemory<byte> vertexBytecode = ShaderCompiler.CompileFromFile(shaderFilePath, "VSMain", "vs_5_0");
        ReadOnlyMemory<byte> pixelBytecode = ShaderCompiler.CompileFromFile(shaderFilePath, "PSMain", "ps_5_0");

        // Bind cbuffer FrameConstants : register(b0) directly as a root CBV to avoid descriptor-table
        // indirection overhead for a single per-frame constant buffer.
        var rootParameters = new[]
        {
            new RootParameter1(
                RootParameterType.ConstantBufferView,
                new RootDescriptor1(shaderRegister: 0, registerSpace: 0, RootDescriptorFlags.DataStaticWhileSetAtExecute),
                ShaderVisibility.All)
        };

        StaticSamplerDescription[] samplers = [];
        if (textured)
        {
            // b0 frame, b1 material, b2 first instance, b3 lamps, t0..4 and t7 textures, t6 transforms or joints,
            // t5 static and t8 moving sun depth, b4 moving sun projection.
            rootParameters = [
                rootParameters[0],
                new(RootParameterType.ConstantBufferView, new RootDescriptor1(1, 0), ShaderVisibility.All),
                new(new RootConstants(2, 0, 1), ShaderVisibility.Vertex),
                new(new RootDescriptorTable1(
                    new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 5, 0),
                    new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 7)), ShaderVisibility.Pixel),
                new(RootParameterType.ShaderResourceView, new RootDescriptor1(6, 0), ShaderVisibility.Vertex),
                new(new RootDescriptorTable1(
                    new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 5),
                    new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 8)), ShaderVisibility.Pixel),
                new(RootParameterType.ConstantBufferView, new RootDescriptor1(3, 0), ShaderVisibility.Pixel),
                new(RootParameterType.ConstantBufferView, new RootDescriptor1(4, 0), ShaderVisibility.Pixel)
            ];
            samplers = [new StaticSamplerDescription(ShaderVisibility.Pixel, 0, 0)
            {
                Filter = Filter.Anisotropic, MaxAnisotropy = 8,
                AddressU = TextureAddressMode.Wrap, AddressV = TextureAddressMode.Wrap,
                AddressW = TextureAddressMode.Wrap, MaxLOD = float.MaxValue
            }, new StaticSamplerDescription(ShaderVisibility.Pixel, 1, 0)
            {
                Filter = Filter.ComparisonMinMagLinearMipPoint,
                ComparisonFunction = ComparisonFunction.LessEqual,
                AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp,
                AddressW = TextureAddressMode.Clamp
            }];
        }
        var rootSignatureDesc = new VersionedRootSignatureDescription(
            new RootSignatureDescription1(
                RootSignatureFlags.AllowInputAssemblerInputLayout,
                rootParameters, samplers));

        _rootSignature = device.CreateRootSignature(rootSignatureDesc);

        try
        {
            // Layout matches Dustline.Engine.Graphics.Resources.GeometryVertex (48 bytes).
            var inputElements = new[]
            {
                new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0),
                new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
                new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 24, 0),
                new InputElementDescription("COLOR", 0, Format.R32G32B32A32_Float, 32, 0)
            };

            // MeshBuilder emits right-handed counter-clockwise front faces, so set FrontCounterClockwise = true.
            if (textured)
            {
                inputElements = [
                    inputElements[0], inputElements[1],
                    new("TANGENT", 0, Format.R32G32B32A32_Float, 24, 0),
                    new("TEXCOORD", 0, Format.R32G32_Float, 40, 0),
                    new("COLOR", 0, Format.R32G32B32A32_Float, 48, 0)
                ];
            }
            var rasterizerState = new RasterizerDescription(textured ? CullMode.None : CullMode.Back, FillMode.Solid)
            {
                FrontCounterClockwise = true
            };

            // The scene has several samples per pixel. Leaves and grass turn their alpha into covered samples.
            var scene = new SampleDescription(MultisampledTarget.SampleCount, 0);
            BlendDescription solid = BlendDescription.Opaque;
            solid.AlphaToCoverageEnable = textured;
            var psoDesc = new GraphicsPipelineStateDescription
            {
                RootSignature = _rootSignature,
                VertexShader = vertexBytecode,
                PixelShader = pixelBytecode,
                InputLayout = new InputLayoutDescription(inputElements),
                BlendState = solid,
                RasterizerState = rasterizerState,
                DepthStencilState = DepthStencilDescription.Default,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = [RenderTargetFormat],
                DepthStencilFormat = DepthStencilBuffer.DepthFormat,
                SampleDescription = scene
            };

            _pipelineState = device.CreateGraphicsPipelineState(psoDesc);
            if (textured)
            {
                // The same vertex layout and alpha masks must cast the silhouettes seen by the camera.
                psoDesc.PixelShader = ShaderCompiler.CompileFromFile(shaderFilePath, "PSShadow", "ps_5_0");
                psoDesc.RenderTargetFormats = [];
                psoDesc.SampleDescription = SampleDescription.Default;
                psoDesc.BlendState = BlendDescription.Opaque;
                ShadowState = device.CreateGraphicsPipelineState(psoDesc);

                // Skinned models read their joints from a second vertex stream.
                psoDesc.InputLayout = new InputLayoutDescription([.. inputElements,
                    new InputElementDescription("BLENDINDICES", 0, Format.R16G16B16A16_UInt, 0, 1),
                    new InputElementDescription("BLENDWEIGHT", 0, Format.R32G32B32A32_Float, 8, 1)]);
                psoDesc.VertexShader = ShaderCompiler.CompileFromFile(shaderFilePath, "VSSkinned", "vs_5_0");
                SkinnedShadowState = device.CreateGraphicsPipelineState(psoDesc);
                psoDesc.PixelShader = pixelBytecode;
                psoDesc.RenderTargetFormats = [RenderTargetFormat];
                psoDesc.SampleDescription = scene;
                psoDesc.BlendState = solid;
                SkinnedState = device.CreateGraphicsPipelineState(psoDesc);

                // The sky lies exactly on the far plane, so it only fills what the scene left open.
                psoDesc.VertexShader = ShaderCompiler.CompileFromFile(shaderFilePath, "VSSky", "vs_5_0");
                psoDesc.PixelShader = ShaderCompiler.CompileFromFile(shaderFilePath, "PSSky", "ps_5_0");
                psoDesc.InputLayout = new InputLayoutDescription();
                psoDesc.BlendState = BlendDescription.Opaque;
                psoDesc.DepthStencilState = new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual);
                SkyState = device.CreateGraphicsPipelineState(psoDesc);

                // Sprites carry premultiplied colour, so smoke that covers and light that adds share one state.
                psoDesc.VertexShader = ShaderCompiler.CompileFromFile(shaderFilePath, "VSSprite", "vs_5_0");
                psoDesc.PixelShader = ShaderCompiler.CompileFromFile(shaderFilePath, "PSSprite", "ps_5_0");
                psoDesc.BlendState = new BlendDescription(Blend.One, Blend.InverseSourceAlpha);
                SpriteState = device.CreateGraphicsPipelineState(psoDesc);
            }
        }
        catch
        {
            SkyState?.Dispose();
            SkinnedState?.Dispose();
            SkinnedShadowState?.Dispose();
            ShadowState?.Dispose();
            _pipelineState?.Dispose();
            _rootSignature.Dispose();
            throw;
        }
    }

    internal ID3D12PipelineState? ShadowState { get; }

    internal ID3D12PipelineState? SkinnedState { get; }

    internal ID3D12PipelineState? SkinnedShadowState { get; }

    internal ID3D12PipelineState? SkyState { get; }

    internal ID3D12PipelineState? SpriteState { get; }

    /// <summary>Root signature binding <c>FrameConstants</c> at slot 0 (<c>register(b0)</c>).</summary>
    public ID3D12RootSignature RootSignature => _rootSignature;

    /// <summary>Compiled DirectX 12 graphics pipeline state.</summary>
    public ID3D12PipelineState PipelineState => _pipelineState;

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SpriteState?.Dispose();
        SkyState?.Dispose();
        SkinnedState?.Dispose();
        SkinnedShadowState?.Dispose();
        ShadowState?.Dispose();
        _pipelineState.Dispose();
        _rootSignature.Dispose();
    }
}
