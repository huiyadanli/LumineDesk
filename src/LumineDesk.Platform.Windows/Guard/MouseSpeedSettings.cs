namespace LumineDesk.Platform.Windows.Guard;

/// <summary>
/// 指针相关的系统设置：SPI_GETMOUSE 的三个值（两个阈值和加速度，加速度非 0 即“提高指针精确度”开启）与指针速度（1~20）。
/// </summary>
/// <param name="Threshold1">第一阈值。</param>
/// <param name="Threshold2">第二阈值。</param>
/// <param name="Acceleration">加速度。</param>
/// <param name="Speed">指针速度。</param>
public sealed record MouseSpeedSettings(int Threshold1, int Threshold2, int Acceleration, int Speed)
{
    /// <summary>运行时使用的值：关闭提高指针精确度、速度 10，此时相对移动 1 单位等于 1 物理像素。</summary>
    public static MouseSpeedSettings Linear { get; } = new(0, 0, 0, 10);
}
