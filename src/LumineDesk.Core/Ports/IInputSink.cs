namespace LumineDesk.Core.Ports;

/// <summary>
/// 系统级键鼠输入（Platform 实现，原版 <c>windows_input.py</c>）。返回值表示系统是否接受了该事件。
/// </summary>
public interface IInputSink
{
    /// <summary>按下或松开一个键；规范按键名，鼠标键为 LMB / MMB / RMB。</summary>
    bool SetKey(string key, bool pressed);

    /// <summary>鼠标相对移动。参数为模型在 100% 显示缩放下的位移，真实窗口的 DPI 换算由平台负责。</summary>
    bool MoveRelative(int dx, int dy);

    /// <summary>滚轮，单位为格（每格 120）。</summary>
    bool Scroll(int clicks);

    /// <summary>CapsLock 当前是否处于打开状态。</summary>
    bool IsCapsLockOn();
}
