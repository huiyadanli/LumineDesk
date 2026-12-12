using System.Text.Json.Nodes;

namespace LumineDesk.Core.Ports;

/// <summary>
/// 执行日志（Infrastructure 实现，原版 <c>StepLogger</c>）。在后台线程写盘，调用方不做文件 IO。
/// </summary>
public interface IRunLog
{
    /// <summary>
    /// 提交一条步骤记录。提交后调用方不再修改该对象。
    /// </summary>
    /// <param name="record">记录内容。</param>
    /// <param name="step">步号（观察序号 + 1）。</param>
    /// <param name="actionObservationIndex">本记录执行过动作时为观察序号，否则为 null。</param>
    /// <exception cref="InvalidOperationException">写入线程已失败或队列已满。</exception>
    void Submit(JsonObject record, int step, int? actionObservationIndex);

    /// <summary>写入线程失败时抛出异常。</summary>
    void Check();

    /// <summary>
    /// 提交一条运行事件（失焦、接管、退避等），由写入线程追加到 <c>&lt;log&gt;.events.jsonl</c>。
    /// 主日志每行仍只有步骤记录，与原版的读取工具兼容。不阻塞；队列已满时丢弃事件并记录警告。
    /// </summary>
    void WriteEvent(JsonObject record);

    /// <summary>写入服务端配置记录（原版 <c>&lt;log&gt;.server.jsonl</c>）。</summary>
    void WriteServerConfig(JsonObject record);

    /// <summary>等待队列写完并关闭。</summary>
    void Close();
}
