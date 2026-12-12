namespace LumineDesk.Core.Protocol;

/// <summary>
/// 与所有提示词共享的时序约定（原版 <c>OBS_FPS</c> / <c>ACTION_FPS</c> / <c>NUM_CHUNK</c>）。
/// 模型每 1/ObsFps 秒（200 ms）看到一帧，回复 NumChunk 个 1/ActionFps 秒（33 ms）的动作切片。
/// 修改这些值时必须同时修改提示词。
/// </summary>
public static class ActionTiming
{
    /// <summary>观察频率（Hz）。</summary>
    public const int ObsFps = 5;

    /// <summary>动作频率（Hz）。</summary>
    public const int ActionFps = 30;

    /// <summary>每批动作的切片数。</summary>
    public const int NumChunk = ActionFps / ObsFps;

    /// <summary>单个切片的时长（秒）。</summary>
    public const double SliceSeconds = 1.0 / ActionFps;
}
