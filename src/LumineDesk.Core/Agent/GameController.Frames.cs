using System.Globalization;
using LumineDesk.Core.Ports;
using Microsoft.Extensions.Logging;
using LumineDesk.Core.Application;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 取帧部分：读取最新帧、复位、带焦点检查的观察，以及 continuity 用的画面快照。
/// </summary>
public sealed partial class GameController
{
    /// <summary>序号不大于该值的帧视为已丢弃（原版复位时把 <c>frame_buffer</c> 置空）。</summary>
    private long _discardFramesUpTo;

    /// <summary>画面签名缓存：同一帧只计算一次。</summary>
    private readonly object _signatureLock = new();

    /// <summary>签名缓存对应的帧序号。</summary>
    private long _signatureFrameId = -1;

    /// <summary>签名缓存。</summary>
    private int[] _signature = [];

    /// <summary>
    /// 复位（原版 <c>reset</c>）：松开输入、聚焦游戏、关闭 CapsLock、松开 Shift 和 Alt，
    /// 丢弃聚焦之前截到的帧，并等待一帧新画面。
    /// </summary>
    public void Reset()
    {
        CheckStop();
        ExecuteNoOp();
        RefocusGameWindow();

        if (_input.IsCapsLockOn())
        {
            AddActiveKey("capslock");
            try
            {
                SetKey("capslock", true);
            }
            finally
            {
                ReleaseKeys(["capslock"]);
            }
        }

        SetKey("shift", false);
        SetKey("alt", false);

        // 丢弃聚焦游戏之前截到的帧（可能是本程序或其他窗口的画面）。
        _discardFramesUpTo = _frames.LatestFrameId;
        using var _ = ReadObservation().Frame;
    }

    /// <summary>
    /// 返回最新的健康游戏帧及其元数据（原版 <c>observe</c>）。
    /// 发生过焦点切换时只采用切换之后截到的帧；取帧后若又失焦，则重新取帧。
    /// </summary>
    public (IFrameLease Frame, ObservationMetadata Metadata) Observe()
    {
        CheckStop();
        var focusChanged = RefocusGameWindow();
        while (true)
        {
            focusChanged = AssertGameFocus() || focusChanged;
            long? afterFrameId = null;
            double? capturedAfter = null;
            if (focusChanged)
            {
                capturedAfter = _clock.Now;
                afterFrameId = _frames.LatestFrameId;
            }

            var observation = ReadObservation(afterFrameId: afterFrameId, capturedAfter: capturedAfter, onStale: ExecuteNoOp);
            bool lostAgain;
            try
            {
                lostAgain = AssertGameFocus();
            }
            catch
            {
                observation.Frame.Dispose();
                throw;
            }

            if (!lostAgain)
            {
                return observation;
            }

            // 切回之前截到的帧可能是其他程序的画面。
            observation.Frame.Dispose();
            focusChanged = true;
        }
    }

    /// <summary>
    /// 读取满足条件的最新帧（原版 <c>_read_observation</c>）。
    /// </summary>
    /// <param name="checkAge">是否拒绝陈旧帧。</param>
    /// <param name="afterFrameId">只接受序号大于该值的帧；为 null 时等待上限 10 秒，否则 2 秒。</param>
    /// <param name="capturedAfter">只接受在该时刻之后采集的帧。</param>
    /// <param name="onStale">首次发现帧陈旧时调用。</param>
    /// <exception cref="InvalidOperationException">截图失败、关闭或超时。</exception>
    public (IFrameLease Frame, ObservationMetadata Metadata) ReadObservation(bool checkAge = true,
        long? afterFrameId = null, double? capturedAfter = null, Action? onStale = null)
    {
        CheckStop();
        var timeout = afterFrameId is null ? _options.FirstFrameTimeoutSeconds : _options.MaxFrameAgeSeconds;
        var deadline = _clock.Now + timeout;
        var staleReported = false;
        while (true)
        {
            CheckStop();
            if (_frames.Error is { } error)
            {
                throw new SessionFailureException(SessionFailureKind.Capture, $"Screen capture failed: {error.Message}", error);
            }

            if (_frames.IsClosed)
            {
                throw new SessionFailureException(SessionFailureKind.Capture, "Screen capture closed");
            }

            double? staleAge = null;
            var lease = _frames.TryAcquireLatest();
            if (lease is not null)
            {
                var usable = lease.FrameId > _discardFramesUpTo
                             && (afterFrameId is null || lease.FrameId > afterFrameId)
                             && (capturedAfter is null || lease.CapturedAt >= capturedAfter);
                if (usable)
                {
                    var observedAt = _clock.Now;
                    var age = Math.Max(0, observedAt - lease.CapturedAt);
                    if (checkAge && age > _options.MaxFrameAgeSeconds)
                    {
                        staleAge = age;
                    }
                    else
                    {
                        // 原版的陈旧帧判断仍使用发布时刻；源帧龄另行记录，包含回调排队与回读。
                        var captureTiming = lease.CaptureTiming;
                        double? sourceAgeMs = captureTiming?.SourceFrameAt is { } sourceAt
                            ? Math.Max(0, (observedAt - sourceAt) * 1000)
                            : null;
                        return (lease, new ObservationMetadata(lease.CapturedAtUnix, lease.FrameId, age * 1000,
                            captureTiming, sourceAgeMs));
                    }
                }

                lease.Dispose();
            }

            if (staleAge is not null && !staleReported)
            {
                staleReported = true;
                onStale?.Invoke();
                _logger.LogWarning("Screen capture frame is stale ({Age:F3}s old); waiting up to {Timeout}s for a fresh frame",
                    staleAge, FormatSeconds(timeout));
            }

            if (_clock.Now >= deadline)
            {
                throw new SessionFailureException(SessionFailureKind.Capture, $"No fresh screenshot received within {FormatSeconds(timeout)} seconds");
            }

            Wait(0.01);
        }
    }

    /// <summary>
    /// 读取最新帧的不可变快照，不聚焦、不等待（原版 <c>continuity_observation</c>）。
    /// </summary>
    /// <param name="visualFeedback">是否计算画面签名。</param>
    public ContinuityObservation? ContinuityObservation(bool visualFeedback)
    {
        if (_frames.IsClosed || _frames.Error is not null)
        {
            return null;
        }

        using var lease = _frames.TryAcquireLatest();
        if (lease is null)
        {
            return null;
        }

        var signature = visualFeedback ? GetSignature(lease) : [];
        return new ContinuityObservation(lease.FrameId, lease.CapturedAt, signature, lease.Height, lease.Width);
    }

    /// <summary>取画面签名，同一帧只计算一次。</summary>
    private int[] GetSignature(IFrameLease lease)
    {
        lock (_signatureLock)
        {
            if (_signatureFrameId != lease.FrameId)
            {
                _signature = _encoder.ComputeSignature(lease);
                _signatureFrameId = lease.FrameId;
            }

            return _signature;
        }
    }

    /// <summary>按 Python <c>{:g}</c> 的风格格式化秒数（10 → "10"，0.5 → "0.5"）。</summary>
    private static string FormatSeconds(double seconds) => seconds.ToString("0.###", CultureInfo.InvariantCulture);
}
