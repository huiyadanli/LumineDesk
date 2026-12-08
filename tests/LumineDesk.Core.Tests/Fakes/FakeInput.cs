using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Tests.Fakes;

/// <summary>记录所有输入事件的假输入。</summary>
public sealed class FakeInput : IInputSink
{
    /// <summary>事件列表，如 "down:w"、"up:w"、"move:3,4"、"wheel:1"。</summary>
    private readonly List<string> _events = [];

    /// <summary>CapsLock 是否打开。</summary>
    public bool CapsLock { get; set; }

    /// <summary>对这些键的松开操作返回失败。</summary>
    public HashSet<string> FailRelease { get; } = [];

    /// <summary>每个事件发生时调用，用于在事件之间注入状态变化。</summary>
    public Action<string>? OnEvent { get; set; }

    /// <summary>事件快照。</summary>
    public IReadOnlyList<string> Events
    {
        get
        {
            lock (_events)
            {
                return _events.ToList();
            }
        }
    }

    /// <inheritdoc />
    public bool SetKey(string key, bool pressed)
    {
        if (!pressed && FailRelease.Contains(key))
        {
            return false;
        }

        if (key == "capslock" && pressed)
        {
            CapsLock = !CapsLock;
        }

        Record($"{(pressed ? "down" : "up")}:{key}");
        return true;
    }

    /// <inheritdoc />
    public bool MoveRelative(int dx, int dy)
    {
        Record($"move:{dx},{dy}");
        return true;
    }

    /// <inheritdoc />
    public bool Scroll(int clicks)
    {
        Record($"wheel:{clicks}");
        return true;
    }

    /// <inheritdoc />
    public bool IsCapsLockOn() => CapsLock;

    /// <summary>清空事件。</summary>
    public void Clear()
    {
        lock (_events)
        {
            _events.Clear();
        }
    }

    /// <summary>记录事件。</summary>
    private void Record(string text)
    {
        lock (_events)
        {
            _events.Add(text);
        }

        OnEvent?.Invoke(text);
    }
}
