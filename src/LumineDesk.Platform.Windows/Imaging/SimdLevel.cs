using System.Runtime.Intrinsics.X86;

namespace LumineDesk.Platform.Windows.Imaging;

/// <summary>
/// 图像处理（JPEG 编码、缩放、签名）使用的 SIMD 档位。各档输出完全相同，只是速度不同。
/// </summary>
internal enum SimdLevel
{
    /// <summary>纯标量，逐行对照原版 C 代码。只给连 SSE4.1 都不支持的 CPU 用。</summary>
    None,

    /// <summary>
    /// 128 位（SSE4.1，含 SSSE3）。Intel 2008 年、AMD 2011 年以后的 x64 CPU 都支持，
    /// 用于不支持 AVX2 的 CPU（Haswell 以前的酷睿、2020 年前后以前的奔腾 / 赛扬、Atom 架构的低功耗型号、锐龙以前的 AMD）。
    /// </summary>
    Sse41,

    /// <summary>256 位（AVX2）。</summary>
    Avx2,
}

/// <summary>检测当前 CPU 支持的 SIMD 档位。</summary>
internal static class SimdSupport
{
    /// <summary>当前 CPU 支持的最高档位。</summary>
    public static SimdLevel Best { get; } =
        Avx2.IsSupported ? SimdLevel.Avx2 : Sse41.IsSupported ? SimdLevel.Sse41 : SimdLevel.None;

    /// <summary>把请求的档位限制在 CPU 支持的范围内。</summary>
    public static SimdLevel Clamp(SimdLevel requested) => requested <= Best ? requested : Best;
}
