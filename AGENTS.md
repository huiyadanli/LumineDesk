# 项目约定

- 使用简体中文沟通。C# 文件使用 UTF-8 无 BOM 编码。
- 设计以 [Docs/design/overview.md](Docs/design/overview.md) 为准；改动分层、线程模型或与原版 Lumine2 client 的一致性时，先更新设计文档。

## 分层

| 项目 | 可引用 | 不允许 |
|---|---|---|
| `LumineDesk.Core`（net10.0） | BCL、`Microsoft.Extensions.Logging.Abstractions` | 引用其他项目、Win32、WPF、文件和网络 IO |
| `LumineDesk.Infrastructure`（net10.0） | Core | 引用 Platform、App；调用 Win32 |
| `LumineDesk.Platform.Windows` | Core、原生库 | 引用 Infrastructure、App；包含业务决策 |
| `LumineDesk.App` | 以上全部 | 在 ViewModel 中直接调用 Win32 或 HTTP |

- 外部能力在 `Core/Ports` 中定义接口，由 Infrastructure 或 Platform 实现，只在 App 的组合根注册。
- 不使用静态的“当前环境”单例；运行期对象由 `AgentSession` 创建并通过构造函数传递。
- 热路径（截图、推理、动作执行）不调用 Dispatcher；界面拉取不可变快照。

## 与原版一致性

- `Core/Protocol`、`Core/Agent` 是原版 `action_protocol.py`、`run.py`、`action_continuity.py`、`game_env.py` 的逐段移植。修改时对照原版源码，保留注释中标注的原版行为。
- JSONL 字段名与原版保持兼容。

## 代码规范

- 新增类、属性、字段和方法必须有注释；核心逻辑和执行步骤需要说明。
- 一个文件原则上只放一个类；枚举或用途单一的小类型可以合并存放。
- 可为 null 的类型使用 `?` 标注。私有字段 `_camelCase`，公共成员 `PascalCase`。
- JSON 只用 System.Text.Json。

## 编译与测试

Linux 下没有 .NET SDK，编译和测试都通过 winhost 在 Windows 上执行：

```powershell
ssh winhost 'cd E:\HuiPrograming\game-agent-open\LumineDesk; dotnet test LumineDesk.slnx -nologo -tl:off'
```
