using Vortice.D3DCompiler;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 用 compute shader 把 HDR（R16G16B16A16 浮点，线性）画面转为 SDR（BGRA8，sRGB），算法沿用 BGI 的 WGC-HDR 模式。
/// </summary>
internal sealed class HdrToSdrConverter : IDisposable
{
    /// <summary>
    /// HLSL：曝光 0.25 后截断到 [0,1]，再近似转换到 sRGB。
    /// </summary>
    private const string ShaderSource = """
        Texture2D<half4> hdrTexture : register(t0);
        RWTexture2D<unorm float4> sdrTexture : register(u0);

        // http://chilliant.blogspot.com/2012/08/srgb-approximations-for-hlsl.html
        float3 LinearToSRGB(float3 RGB)
        {
            float3 S1 = sqrt(RGB);
            float3 S2 = sqrt(S1);
            float3 S3 = sqrt(S2);
            return 0.662002687f * S1 + 0.684122060f * S2 - 0.323583601f * S3 - 0.0225411470f * RGB;
        }

        [numthreads(16, 16, 1)]
        void CS_HDRtoSDR(uint3 id : SV_DispatchThreadID)
        {
            half4 hdrColor = hdrTexture[id.xy];
            float4 exposedColor = saturate(float4(hdrColor.rgb * 0.25, hdrColor.a));
            float4 srgbColor = float4(LinearToSRGB(exposedColor.rgb), exposedColor.a);
            sdrTexture[id.xy] = (unorm float4)saturate(srgbColor);
        }
        """;

    /// <summary>设备。</summary>
    private readonly ID3D11Device _device;

    /// <summary>编译好的着色器。</summary>
    private readonly ID3D11ComputeShader _shader;

    /// <summary>输出纹理。</summary>
    private ID3D11Texture2D? _output;

    /// <summary>输出纹理的 UAV。</summary>
    private ID3D11UnorderedAccessView? _outputView;

    /// <summary>编译着色器。</summary>
    public HdrToSdrConverter(ID3D11Device device)
    {
        _device = device;
        var bytecode = Compiler.Compile(ShaderSource, "CS_HDRtoSDR", "HdrToSdr.hlsl", "cs_5_0");
        _shader = device.CreateComputeShader(bytecode.Span);
    }

    /// <summary>转换一帧，返回的纹理归转换器所有，下一次转换前有效。</summary>
    public ID3D11Texture2D Convert(ID3D11Texture2D hdr)
    {
        var description = hdr.Description;
        EnsureOutput(description.Width, description.Height);
        var context = _device.ImmediateContext;
        using var input = _device.CreateShaderResourceView(hdr);
        context.CSSetShader(_shader);
        context.CSSetShaderResource(0, input);
        context.CSSetUnorderedAccessView(0, _outputView!);
        context.Dispatch((description.Width + 15) / 16, (description.Height + 15) / 16, 1);
        context.CSSetUnorderedAccessView(0, null);
        context.CSSetShaderResource(0, null);
        return _output!;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _outputView?.Dispose();
        _output?.Dispose();
        _shader.Dispose();
    }

    /// <summary>准备与输入同尺寸的输出纹理。</summary>
    private void EnsureOutput(uint width, uint height)
    {
        if (_output is not null && _output.Description.Width == width && _output.Description.Height == height)
        {
            return;
        }

        _outputView?.Dispose();
        _output?.Dispose();
        _output = _device.CreateTexture2D(new Texture2DDescription
        {
            Width = width,
            Height = height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.UnorderedAccess | BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.None,
            MiscFlags = ResourceOptionFlags.None,
        });
        _outputView = _device.CreateUnorderedAccessView(_output);
    }
}
