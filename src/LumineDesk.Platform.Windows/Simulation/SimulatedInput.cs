using System.Collections.Concurrent;
using LumineDesk.Core.Ports;

namespace LumineDesk.Platform.Windows.Simulation;

/// <summary>
/// 模拟输入：不调用 SendInput，只记录按键状态并把鼠标移动交给 <see cref="SimulatedCamera"/>。
/// </summary>
public sealed class SimulatedInput : IInputSink
{
    /// <summary>视角。</summary>
    private readonly SimulatedCamera _camera;

    /// <summary>当前按下的键。</summary>
    private readonly ConcurrentDictionary<string, bool> _pressed = new(StringComparer.Ordinal);

    /// <summary>创建模拟输入。</summary>
    public SimulatedInput(SimulatedCamera camera)
    {
        _camera = camera;
    }

    /// <summary>当前按下的键（调试用）。</summary>
    public IReadOnlyCollection<string> PressedKeys => _pressed.Keys.ToArray();

    /// <inheritdoc />
    public bool SetKey(string key, bool pressed)
    {
        if (pressed)
        {
            _pressed[key] = true;
        }
        else
        {
            _pressed.TryRemove(key, out _);
        }

        return true;
    }

    /// <inheritdoc />
    public bool MoveRelative(int dx, int dy)
    {
        _camera.Move(dx, dy);
        return true;
    }

    /// <inheritdoc />
    public bool Scroll(int clicks) => true;

    /// <inheritdoc />
    public bool IsCapsLockOn() => false;
}
