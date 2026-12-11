# LumineDesk 概要设计

> 状态：草案 v4 · 2026-12-11
> 参考：Lumine2 client（`Lumine2/client`，Python，以下简称“原版”）、BetterGI `refactor-20260930` 分支（以下简称“BGI”）

v4 变更：

- 删除原有界面设计，重写第 6 节“界面与交互”：主窗口改为“连接服务 → 选择窗口 → 开始”三步；设置只保留普通用户会改的项，性能与一致性参数移入独立的“高级参数”窗口；运行记录、性能、日志合并为“诊断”窗口；遮罩改为半透明 HUD，突出最近思考、实时延迟和当前动作，异常用横幅表示。
- 新增失败类别 `SessionFailureKind`，界面按类别给出说明和建议（6.7）。

v3 变更：

- 游戏窗口客户区不是 1920×1080 时直接拦截并报错（第 5.3 节）。
- 失焦处理改回与原版一致：自动尝试聚焦，等待 10 秒，超时报错（第 5.6 节）。取消 v2 的统一暂停机制 `PauseGate`，暂停只剩人手接管一种来源。

v2 变更：

- 重新划分层次与项目（第 3 节）。
- 测试不移植原版，自行编写（第 5.1 节）。
- 人手接管只保留“暂停，空闲 750 ms 后恢复”和“不影响模拟操作”两个选项（第 5.5 节）。
- 新增“游戏失焦自动暂停”，与人手接管合并为统一的暂停机制（第 5.6 节）。
- 安全过滤与原版一致，不提供选项；默认截图方式为 WGC；第 10 节改为已确认事项。

## 1. 目标

用 C#/WPF 重写 Lumine2 的 Windows 客户端，**与模型服务交互的核心逻辑与原版完全一致**，在此基础上提供：

| # | 需求 | 本设计的落点 |
|---|---|---|
| 1 | 任意选择游戏窗口，支持 BitBlt / DwmSharedSurface / WGC（默认）/ WGC-HDR 四种截图方式 | 5.2 |
| 2 | 自定义提示词，默认带出原版提示词 | 5.7 |
| 3 | 不改显示器分辨率，直接对 1080p 窗口截图和操作；考虑 DPI；鼠标不能移出游戏窗口 | 5.3 |
| 4 | 自动修改“提高指针精确度”，退出时还原 | 5.4 |
| 5 | 新的遮罩窗口：半透明展示最近思考、实时延迟和当前动作 | 6.6 |
| 11 | 普通用户三步上手：连接服务 → 选择游戏窗口 → 开始 | 6.3 |
| 6 | 检测到人手操作鼠标时暂停模拟 | 5.5 |
| 7 | 全链路耗时检测 | 7 |
| 8 | 替换完整版 OpenCV，内存拷贝不多于原版 | 8 |
| 9 | 游戏不在焦点时暂停模拟，与原版一致（10 秒超时报错） | 5.6 |
| 10 | 分层清晰，结构明了 | 3 |

非目标：模型服务端（`Lumine2/server`）不做修改；不支持多实例、云游戏或网页版；不做脚本或任务编排。

## 2. 技术栈

沿用 BGI 的技术栈，只替换已经不推荐使用的依赖。

| 类别 | 选型 | 与 BGI 的差异 |
|---|---|---|
| 运行时 | .NET 10，`net10.0-windows10.0.22621.0`，x64 | 相同 |
| UI | WPF + WPF-UI 4.x + CommunityToolkit.Mvvm + Microsoft.Xaml.Behaviors | 相同 |
| 宿主/DI | Microsoft.Extensions.Hosting | 相同 |
| 日志 | Serilog（文件 + 界面） | 相同 |
| Win32 | Vanara.PInvoke（User32 / Gdi32 / DwmApi / SHCore） | 相同 |
| D3D11 | **Vortice.Windows** | BGI 用的 SharpDX 已于 2019 年停止维护，这里替换 |
| 图像 | 纯 C# 实现缩放、签名和 JPEG 编码，与 cv2 逐字节一致（见第 8 节）；OpenCvSharp 只在测试和基准中作对照 | BGI 用的是完整的 `OpenCvSharp4.Windows` |
| JSON | **只用 System.Text.Json**，热路径用 `Utf8JsonWriter` | BGI 混用 Newtonsoft 和 STJ |
| HTTP | `HttpClient` + `SocketsHttpHandler` | — |
| 测试 | xUnit | — |

程序需要以管理员权限运行（`requireAdministrator`），否则在 UIPI 下 SendInput 无法作用于以管理员权限运行的游戏。清单中声明 `PerMonitorV2`，整个进程统一使用物理像素。

## 3. 分层与项目结构

### 3.1 分层

```text
┌──────────────────────────────────────────────────────────────┐
│ 表现层 Presentation      LumineDesk.App                      │
│   主界面 / 遮罩 / ViewModel；组合根（唯一做 DI 注册的地方）  │
├──────────────────────────────────────────────────────────────┤
│ 应用层 Application       LumineDesk.Core/Application         │
│   SessionService：一次运行的创建、启动、停止、收尾           │
├──────────────────────────────────────────────────────────────┤
│ 领域层 Domain            LumineDesk.Core/{Protocol,Agent,…}  │
│   动作协议、AgentLoop、continuity、焦点与接管、提示词、遥测  │
│   通过 Ports（接口）使用外部能力，自身不做任何 IO            │
├───────────────────────────────┬──────────────────────────────┤
│ 基础设施 LumineDesk.Infrastructure │ 平台 LumineDesk.Platform.Windows │
│   模型服务 HTTP 客户端          │   截图 / 输入 / 窗口 / 守护    │
│   配置、提示词、JSONL 的读写    │   图像处理（纯 C#）            │
└───────────────────────────────┴──────────────────────────────┘
```

| 项目 | 目标框架 | 可引用 | 不允许 |
|---|---|---|---|
| `LumineDesk.Core` | `net10.0` | BCL、`Microsoft.Extensions.Logging.Abstractions` | 引用其他项目、Win32、WPF、文件和网络 IO |
| `LumineDesk.Infrastructure` | `net10.0` | Core | 引用 Platform、App；调用 Win32 |
| `LumineDesk.Platform.Windows` | `net10.0-windows10.0.22621.0` | Core、原生库 | 引用 Infrastructure、App；包含业务决策 |
| `LumineDesk.App` | `net10.0-windows` | 以上全部 | 在 ViewModel 中直接调用 Win32 或 HTTP |

规则：

1. **依赖只向下**。Infrastructure 与 Platform 平级，互不引用，各自实现 Core 中定义的 Port。
2. **业务决策只在 Core**。Platform 只回答“发生了什么”（帧到达、焦点变化、物理鼠标输入），不决定“该怎么办”。比如是否暂停、等待多久、放弃哪个请求，都由 `AgentLoop` 和 `GameController` 决定。
3. **生命周期显式**。`AgentSession` 拥有一次运行的全部对象（窗口、截图器、输入器、守护项），随会话创建和释放。不存在静态的“当前环境”，ViewModel 通过 `SessionService` 查询。
4. **线程所有权明确**。每个可变状态只属于一个线程（见 5.1），跨线程只传递不可变对象或通过 `Task` / 有界 Channel。
5. **UI 只拉取**。热路径不碰 Dispatcher，界面读取 `TelemetrySnapshot`（第 6 节）。

### 3.2 目录

```text
LumineDesk.slnx
├─ src/
│  ├─ LumineDesk.Core
│  │   ├─ Ports/            窗口、截图、输入、编码、模型服务、日志、提示词等接口（见第 4 节）
│  │   ├─ Protocol/         ActionProtocol、ActionSlice、KeyNames、ActionTiming
│  │   ├─ Configuration/    AppSettings、GameConfigResolver、FrameSize、ActionProfile 等设置
│  │   ├─ Agent/            AgentLoop、GameController（Frames / Focus / Input）、InferenceStep、
│  │   │                    ActionContinuity、LatencyEstimate、RetryBackoff、ErrorDetails
│  │   ├─ Prompts/          SystemPromptBuilder
│  │   ├─ Telemetry/        AgentStatus、IAgentMonitor、TelemetryHub、TelemetrySnapshot、MetricWindow
│  │   └─ Application/      SessionService、SessionRequest、SessionOutcome
│  ├─ LumineDesk.Infrastructure
│  │   ├─ ModelServer/      LumineModelClient、ModelEndpoint、ModelServerFactory、MockModelServer（调试）
│  │   ├─ Storage/          SettingsStore（原子写）、PromptRepository、AtomicFile
│  │   └─ Logging/          JsonlRunLog、RecordFormatter、RunLogFactory
│  ├─ LumineDesk.Platform.Windows
│  │   ├─ Native/           按 DLL 分组的 LibraryImport 声明（不引入 Vanara）
│  │   ├─ Window/           WindowCatalog、Win32GameWindow（含 ClipCursor）、WindowGeometry
│  │   ├─ Capture/          Wgc（含 HDR）、BitBlt、DwmSharedSurface、FrameBufferPool、CursorOverlay、TextureReader
│  │   ├─ Input/            ScanCodeInput
│  │   ├─ Guard/            UserMouseGuard、StopHotkey、MousePrecisionGuard
│  │   ├─ Imaging/          FrameEncoder（IFrameEncoder 实现）；Jpeg/（JPEG 编码器）；Scaling/（双线性、区域插值）
│  │   ├─ Timing/           HighResolutionWaiter
│  │   ├─ Simulation/       模拟游戏环境（调试）：生成画面的截图器、只记录的输入、始终在前台的窗口
│  │   ├─ Security/         DpapiSecretProtector
│  │   └─ Win32GameEnvironment
│  └─ LumineDesk.App
│      ├─ Views/ ViewModels/   主窗口（三步 + 运行面板）、设置、高级参数、提示词、诊断，见第 6 节
│      ├─ Localization/        Translator、LanguagePack、TrExtension；Languages/*.json 语言包（嵌入资源）
│      ├─ Overlay/             OverlayWindow、OverlayViewModel、OverlayController、OverlayPlacement
│      ├─ Services/            SettingsService、SessionController、ProcessSafety
│      ├─ Logging/             UiLogBuffer、UiLogSink（Serilog → 界面）
│      └─ Composition/         AppPaths、组合根（DI 注册）
├─ tests/
│  ├─ LumineDesk.Core.Tests            自行编写，用假的 Port 做确定性测试
│  ├─ LumineDesk.Infrastructure.Tests  模型客户端（本地假服务）、存储
│  ├─ LumineDesk.Platform.Windows.Tests 图像处理（与 cv2 逐字节对比）、帧缓冲、计时、输入映射
│  └─ LumineDesk.App.Tests             XAML 加载、组合根解析、ViewModel 流程
├─ tools/
│  ├─ LumineDesk.Bench                 图像处理基准：C# 实现与 OpenCV 的单线程耗时对比（先校验输出一致）
│  └─ LumineDesk.Smoke                 在交互式桌面上手动运行的平台冒烟测试
├─ prompts/                            从原版拷贝的 games/*.txt、modes/*.txt，作为内置默认值
├─ build/publish.ps1                    发布单文件包（自带运行时 / 依赖运行时），CI 和本地共用
├─ .github/workflows/package.yml       手动触发的打包工作流，可指定分支
└─ Docs/design/
```

Core 和 Infrastructure 都是 `net10.0`，测试可以不依赖 Windows 运行。

### 3.3 不从 BGI 引入的写法

| BGI 的问题 | LumineDesk 的做法 |
|---|---|
| `TaskContext.Instance()`、静态 `Simulation`、`SystemControl` 等全局单例 | `AgentSession` 显式拥有运行期对象，经构造函数传递 |
| `MaskWindow.Instance()`，每次绘制都 `Dispatcher.Invoke`，热路径被 UI 拖慢，甚至可能死锁 | 遮罩拉取不可变快照，10 Hz 刷新 |
| 配置在任意属性变更时同步全量保存，覆盖写入非原子 | 防抖保存 + 临时文件 `File.Replace`；运行时使用启动时固定的配置快照 |
| `Capture()` 每次 new Mat，截图链路拷贝多 | 帧缓冲池 + 引用计数租借，GPU 上裁剪客户区 |
| 一个大 WPF 项目包含全部代码 | 4 个项目，依赖方向由项目引用强制保证 |
| 宽泛 `catch` 吞掉异常 | 沿用原版的错误分类（`retryable` / `error_phase`），不可恢复的错误直接结束会话 |

## 4. 关键 Port（Core 定义，外层实现）

接口都在 `Core/Ports`，以下为签名摘要（完整定义以代码为准）。

| Port | 实现方 | 职责 |
|---|---|---|
| `IGameWindow` | Platform | `Validate()`（关闭、尺寸非 1920×1080 时返回错误）、`GetForegroundWindow`、`IsMinimized`、`Restore`、`RequestForeground`（不等待）、`SetCursorClip` |
| `IFrameSource` | Platform | 四种截图方式；`TryAcquireLatest()` 返回带引用计数的 `IFrameLease`（帧号、采集时刻、宽高），`LatestFrameId`、`Error`、`IsClosed` |
| `IInputSink` | Platform | 扫描码 `SetKey`、`MoveRelative`、`Scroll`、`IsCapsLockOn` |
| `IFrameEncoder` | Platform | 缩放 + JPEG（`EncodedFrame` 带缩放和编码耗时），`ComputeSignature`（240 个 int 的画面签名） |
| `IPreciseWaiter` | Platform | 高精度等待，只在动作线程上用 |
| `IUserTakeoverSignal` | Platform | 人手接管（`IsPaused`、`PauseSeconds`） |
| `IWindowCatalog` | Platform | 列出可选窗口（客户区物理尺寸、DPI、是否不感知 DPI、不可用的原因），按进程名和类名查找 |
| `IGameEnvironmentFactory` | Platform | `ValidateWindow(handle)`、`Create(GameEnvironmentRequest)` 组装上面几个 Port 为 `IGameEnvironment` |
| `ISystemMouseSettings` | Platform | 修改指针精确度和速度，`Apply()` 返回的 `IDisposable` 负责还原 |
| `ISecretProtector` | Platform | DPAPI 加密 API Key |
| `IModelServer` / `IModelServerFactory` | Infrastructure | `/health` 校验、`/reset`、chat 请求，`LastRequestTiming` |
| `IRunLog` / `IRunLogFactory` | Infrastructure | JSONL 后台写入，`<log>.server.jsonl` |
| `IPromptRepository` | Infrastructure | 内置提示词 + 用户覆盖 |
| `IClock` | Core（`SystemClock`） | 单调时间与 Unix 时间，测试时可替换 |

## 5. 核心模块

### 5.1 原版逻辑的对应关系（一致性要求）

| 原版（Python） | LumineDesk | 说明 |
|---|---|---|
| `model/action_protocol.py` | `Core/Protocol/ActionProtocol` | 正则、上下限（±10000 / ±120）、6 个切片、余数分配规则全部照搬 |
| `model/client.py` | `Infrastructure/ModelServer/LumineModelClient` | `/health` 字段校验、`/reset`、`action_only` 与 `include_reasoning_context`、`X-Evaluation-Request-Id`、禁止重定向、endpoint 归一化 |
| `model/inference.py` | `Core/Agent/InferenceStep` + `Core/Agent/ErrorDetails` + `Platform/Imaging` | 错误分类规则（408/429/5xx/409 slot busy 可重试；parse 阶段的 ValueError 可重试）一致 |
| `run.py` 的 `run_loop` | `Core/Agent/AgentLoop` | pending / queued / executing 三槽状态机、早到回复等当前批次、晚到回复立即采样、连续 5 次无效动作后重置上下文、退避 0.25→2s、100 ms 交接宽限 |
| `env/action_continuity.py` | `Core/Agent/ActionContinuity` | default / adaptive 两种模式、`max_extension_ms`、运动阈值 0.006 / 0.23、帧龄 200 ms |
| `env/game_env.py` 的动作部分 | `Core/Agent/GameController`（Input） | 每片 33 ms 的独立 deadline、开始时复位 CapsLock 并松开 Shift 和 Alt、释放按键重试 3 次、**按住 Ctrl 时屏蔽 F12（安全过滤与原版完全一致，不加选项）** |
| `env/game_env.py` 的焦点部分 | `Core/Agent/GameController`（Focus） | 取帧前自动聚焦、动作中失焦等待、10 s 超时报错，见 5.6 |
| `env/game_env.py` 的环境部分 | `Core/Agent/GameController`（Frames）+ `Platform/Win32GameEnvironment` | 帧龄超过 2 s 视为陈旧、焦点切换后只采用之后截取的帧 |
| `env/windows_input.py` | `Platform/Input/ScanCodeInput` | 扫描码表、扩展键标志、逐个事件调用 SendInput（不合并批量发送，保持事件顺序） |
| `ActionTimer` | `Platform/Timing/HighResolutionWaiter` | `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`，与停止信号一起 `WaitAny`（不再像原版那样每 10 ms 轮询，语义相同） |
| `env/stop_hotkey.py` | `Platform/Guard/StopHotkey` | Ctrl+F12 |
| `env/mouse_guard.py` | `Platform/Guard/UserMouseGuard` | 见 5.5 |
| `step_log.py` | `Infrastructure/Logging/JsonlRunLog` + `RecordFormatter` | 后台有界队列，队列满时停止运行；**JSONL 字段名与原版兼容** |

**线程模型**（取代 Python 的 ThreadPoolExecutor + Future）：

| 线程 | 拥有的状态 |
|---|---|
| 协调线程（专用） | `AgentLoop` 的全部状态：三个槽位、重试、恢复、记录队列 |
| 推理 worker | 同一时刻最多一个请求，用 `Task` 表示 pending |
| 动作线程（专用，`AboveNormal`） | 按键状态 `ActiveKeys`；执行期间是输入的唯一拥有者 |
| 截图回调线程 | 帧缓冲池 |
| 钩子线程（自带消息循环） | 鼠标钩子 |
| 日志写线程 | JSONL 文件 |

停止时用 `CancellationToken` 取消进行中的 HTTP 请求。原版做法是放弃等待，服务端随后可能返回 409，这一行为保持不变。

**测试**：不移植原版的 tests，自行编写。用例依据上表列出的行为，通过假的 `IGameEnvironment` / `IModelServer` / `IClock` 驱动 `AgentLoop`，覆盖状态机的各条分支。`ActionProtocol` 另用一组模型输出语料，以原版 `parse_output` 生成期望结果，逐条比对。

### 5.2 游戏窗口与截图

- **选择窗口**：枚举可见的顶层窗口，提供图标、标题、进程名、客户区物理尺寸和所在显示器的 DPI。保存进程名和窗口类名，下次自动匹配，并据此选中对应的游戏配置。界面见 6.3。
- **四种模式**：BitBlt、DwmGetDxSharedSurface、**WGC（默认）**、WGC-HDR（HDR 转 SDR 的 compute shader 沿用 BGI 的做法）。界面只提供前三种，WGC-HDR 保留实现但不在界面上提供。
- **只截客户区**：WGC 和 DWM 用 `CopySubresourceRegion` 在 GPU 上裁出客户区，BitBlt 直接以客户区为源。不再像原版那样截整个显示器再裁剪。
- **画面中必须带鼠标指针（一致性关键点）**：原版以 `cursor_capture=True` 截取显示器，模型训练时看到的画面带有指针。WGC 打开 `IsCursorCaptureEnabled`；BitBlt 和 DWM 模式在 CPU 上用 `GetCursorInfo` + `DrawIconEx` 把指针画到帧上，指针隐藏时不画。BGI 默认关闭指针，这里不能沿用。

### 5.2.1 截图实现要点

- 4 种方式共用一个池化的 BGRA 帧缓冲（带引用计数）：截图器持有最新一帧，读取方租借同一个缓冲，不复制。全尺寸帧只有从 GPU 或 DIB 回读的那 1 次 CPU 拷贝。
- **WGC**：用 `CreateFreeThreaded` 创建帧池，帧在系统线程上到达，最多处理约 60 帧/秒。HDR 模式用 compute shader 转成 SDR，算法沿用 BGI。客户区位置按 `DWMWA_EXTENDED_FRAME_BOUNDS` 计算。
- **DWM**：每秒轮询 60 次。共享表面可能覆盖整个窗口矩形，也可能只覆盖可见部分，两种情况都按尺寸识别。
- **BitBlt**：每秒轮询 30 次（开销较大）。
- 轮询式截图连续失败超过 2 秒时报错，与 Core 判定帧陈旧的时长相同。
- **画面中的指针**：BitBlt 和 DWM 模式把指针所在的小块区域复制到 32 位 DIB，用 `DrawIconEx` 画上指针再复制回去，透明指针和单色反色指针都由 GDI 处理。

### 5.3 1080p 窗口、DPI 与鼠标范围

- **不改显示器分辨率**：要求游戏窗口的**客户区物理尺寸严格为 1920×1080**。
  - 开始前检查，不符合时**拦截并报错**（显示实际尺寸和所在显示器的 DPI），不允许启动。窗口列表中不符合的窗口同样带有标记。
  - 运行中如果客户区尺寸变化，松开所有输入并以错误结束会话。`IGameWindow.Validate()` 在每个切片的焦点检查中都会调用（读取客户区只需几微秒），不需要 WinEventHook。
  - 截到的画面按原版规则缩放到 `frame_size`（默认 1280×720）后发送。
- **DPI**：
  - 进程使用 PerMonitorV2，窗口矩形、`ClientToScreen`、`ClipCursor` 一律使用物理像素。
  - 关闭“提高指针精确度”且指针速度为 10 时，相对移动的 1 个单位对应 1 个物理像素，与缩放比例无关，模型输出的 dx/dy 直接使用。
  - 游戏本身不感知 DPI、被 DWM 拉伸显示时（用 `GetWindowDpiAwarenessContext` 检测），相对移动会失准，此时给出警告。
  - 遮罩窗口（WPF，使用 DIP）按目标显示器的 DPI 换算位置。
- **鼠标不能移出游戏窗口**：
  - 运行中用 `ClipCursor` 把指针限制在客户区内，只在游戏处于前台时生效。每次 `Validate()` 都比较当前限制与客户区，不一致（窗口移动、被游戏或系统覆盖）时重新设置。
  - **人手接管暂停、失焦等待（5.6）、停止和退出时都调用 `ClipCursor(NULL)`**，确保用户切到其他程序后鼠标不被锁住。

### 5.4 指针精确度守护（MousePrecisionGuard）

- 会话开始时用 `SystemParametersInfo(SPI_GETMOUSE / SPI_GETMOUSESPEED)` 读取当前值，然后关闭“提高指针精确度”，并把指针速度设为 10。
- **不写注册表**（只用 `SPIF_SENDCHANGE`）：即使进程崩溃，注销或重启后系统也会恢复原值。
- 原始值同时写入 `Data/mouse-backup.json`。会话结束、程序退出和 `ProcessExit` 时还原并删除该文件；下次启动时如果发现文件还在，先还原一次。

### 5.5 人手接管（UserMouseGuard）

- 在专用线程上安装 `WH_MOUSE_LL` 并运行消息循环，不放在 UI 线程上，避免 UI 卡顿导致钩子超时后被系统移除。
- 判定规则与原版一致：鼠标移动、左中右键按下、滚轮这几类事件中，不带 `LLMHF_INJECTED` / `LLMHF_LOWER_IL_INJECTED` 标志的视为人手操作。
- 只有两个选项：

| 选项 | 行为 |
|---|---|
| **暂停，空闲后恢复**（默认） | 与原版 `--user-mouse-pause-ms 750` 相同：触发后暂停，最后一次人手操作之后空闲 750 ms 自动恢复（时长可调） |
| **不影响模拟操作** | 不安装钩子，人手操作与模拟操作并存（相当于原版的默认值 0） |

### 5.6 游戏失焦（与原版一致）

失焦处理完全照搬原版 `game_env.py`，分两个检查点。

**取帧前（协调线程，对应 `observe` / `refocus_game_window`）**：

1. 游戏不在前台时，先还原最小化，再调用 `SetForegroundWindow`，最多等待 2 秒。
2. 仍然失败时，在遮罩和日志中提示“请在 10 秒内切回游戏”，再等待 10 秒。
3. 超时后报错，结束会话。
4. 发生过焦点切换时，只采用切回之后截取的帧（`captured_after` 规则）；取帧完成后再检查一次焦点，若又失焦则重复上述过程。

**动作执行中（动作线程，对应 `_assert_game_focus`）**：

1. 在每个切片边界和每次按键、移动之前检查焦点（与原版的检查点相同）。
2. 失焦时记下当前按住的键，然后全部松开，等待最多 10 秒。
3. 切回后逐个重新按下这些键（每按一个都再检查一次焦点），这一片的 deadline 顺延等待的时长，然后继续执行这一批。
4. 10 秒内没有切回则报错“Game focus was lost for 10 seconds”，结束会话。

**本项目额外做的事**（不改变上述逻辑）：

- 失焦等待期间释放 `ClipCursor`，切回后重新设置。
- 主窗口运行面板显示“游戏不在前台，n 秒内切回将继续”倒计时和“切回游戏”按钮；遮罩随游戏窗口一起隐藏（6.4、6.6）。
- 每次失焦等待的开始、结束和时长作为事件写入 `<log>.events.jsonl`（原版只累计 `_focus_wait_seconds`），见第 7 节。
- continuity 的延长过程中检测到前台窗口变化时，按原版的 `focus_changed` 规则立即松键。

游戏窗口关闭时报错并结束会话，与原版一致。

人手接管（5.5）的暂停仍由协调线程按原版的 `mouse_guard.is_paused()` 分支处理，与失焦等待互相独立。

### 5.7 提示词与游戏配置

- **内置默认值**：`prompts/games/*.txt` 与 `prompts/modes/*.txt` 原样拷贝；原版 `config.json` 的语义（默认 instruction、`handoff_release_keys`、`action_profile`、`action_continuity`）转为 `GameProfile`。
- **用户覆盖**：用户修改后保存到 `User/prompts/games/<game>.txt`，可以随时“恢复默认”。也可以新建游戏，名称以 `_en` 结尾时使用英文的模式结尾，规则与原版相同。
- **拼接规则与原版一致**：游戏正文 + 服务端模式（reasoning / instant）对应的结尾；替换 `<instruction>`；服务端返回 `reasoning_history_rounds` 时替换 `<history_rounds>`。缺少 `<instruction>` 时禁止启动。提示词窗口见 6.5。
- **模型服务配置**：URL、Model Name、API Key、max_tokens、超时，在界面中设置。API Key 用 DPAPI 加密保存。

### 5.8 主程序（App）

- **便携部署**：所有数据放在程序目录下。`User/settings.json` 保存设置（API Key 用 DPAPI 加密），`User/prompts/games/` 保存提示词覆盖，`User/mouse_settings_backup.json` 是指针设置的备份，`log/` 是程序日志，`execution_data/` 是 JSONL 执行日志（相对路径以程序目录为根）。
- **打包**：win-x64 单文件 `LumineDesk.exe`，旁边是内置 `prompts\`。分两种包：自带 .NET 10 运行时（单文件压缩），以及依赖目标机器已装的 .NET 10 桌面运行时。目前没有需要随包分发的原生图像库（OpenCV 已去掉）；如有其他原生库，会打进单文件，首次运行解压到 `%TEMP%\.net\`。截图用的 WGC 需要目标框架带 Windows SDK 版本号，这会引用整个 WinRT 投影 `Microsoft.Windows.SDK.NET.dll`（约 25 MB），发布时只裁剪这一个程序集（剩约 0.1 MB），其他程序集原样复制；开启裁剪时 SDK 写入 runtimeconfig 的运行时开关全部去掉，运行时行为与不裁剪时相同。ILLink 只支持自带运行时的发布，所以 `publish.ps1` 先发布 self-contained 并导出裁剪后的投影，framework-dependent 包用它替换（裁剪结果只取决于引用投影的自有代码，与包的类型无关）。不带运行时的包约 10 MB，自带运行时的约 63 MB。不用 `IncludeAllContentForSelfExtract`，否则 `AppContext.BaseDirectory` 会指向解压目录，便携数据就不在 exe 旁边了。WPF 不支持裁剪，不开 trimming。
- **单实例**：两个实例会争用 ClipCursor 和指针设置备份，第二个实例启动时提示后退出。
- **设置**：界面线程直接修改当前设置，500 ms 防抖后原子写盘。开始运行时深拷贝一份快照交给会话，运行中修改设置不影响正在运行的会话。设置文件损坏时另存为 `.broken`，然后使用默认值。
- **兜底还原**：启动时按备份还原上次异常退出遗留的指针设置。进程退出或出现未处理异常时，解除 ClipCursor 并还原指针设置。关闭主窗口时先请求停止，最多等待 5 秒让会话收尾。
- **Ctrl+F12**：在程序整个生命周期内轮询（与原版相同），只在有会话运行时停止它。
- **界面语言**：支持简体中文和英文，在设置窗口中切换，立即生效（不用重启）；默认跟随系统（中文系统用中文，其他用英文），保存在 `AppSettings.Language`（null 表示跟随系统）。
  - 语言包是 `Localization/Languages/<语言代码>.json`，作为嵌入资源打包；格式为 `{ "code", "name", "strings": { 嵌套对象 } }`，嵌套的键按点号展平（如 `home.step1.title`）。增加语言只需放入新的 JSON 文件。
  - `Translator`（单例，组合根创建后放入应用资源）按键取译文，当前语言没有时回退到中文，仍没有时显示键本身并记录到 `MissingKeys`（测试断言为空）。格式参数用 `string.Format`，按当前语言的区域性格式化。
  - XAML 用 `{l:Tr 键}`，绑定到 `Translator` 的索引器，切换语言时自动刷新；ViewModel 中由构造函数注入 `Translator`，订阅 `LanguageChanged` 重新生成文字。
  - 只翻译 App 层的界面文字；Core / Platform 产生的消息（窗口检查结果、异常信息等）、日志和 JSONL 记录保持原样。

### 5.9 调试模式（模拟服务与模拟游戏环境）

不连模型服务、不开游戏也能跑完整的会话，用于调试主窗口、诊断窗口和遮罩。高级参数窗口“开发者”分组中的开关位于 `AppSettings.Debug`，互相独立。全部默认关闭，并且只在本次运行有效：`SettingsStore` 不写入也不读取它们，每次启动都是关闭的，避免忘记关闭后把随机动作发到游戏。

| 开关 | 替换 | 行为 |
|---|---|---|
| 使用模拟模型服务 | `IModelServerFactory.CreateMock` → `Infrastructure/ModelServer/MockModelServer` | 进程内生成符合动作协议的回复，不发 HTTP；`/health` 字段、usage、`server_timing`、`reasoning_context` 与真实服务同名；可选 reasoning / instant 模式；约 2% 返回可重试的 503，约 3% 返回无法解析的输出，约 5% 出现延迟尖峰，以便界面上的重试、无效动作和耗时异常都能出现 |
| 使用模拟游戏环境 | `GameEnvironmentRequest.Simulated` → `Platform/Simulation/SimulatedGameEnvironment` | 30 帧/秒生成 1920×1080 画面（随相对移动平移），走真实的帧缓冲池、编码器和高精度等待；输入只记录不发送；窗口始终视为在前台 |

- 是否跳过窗口校验和指针设置是会话层的决定：开启模拟游戏环境时，`SessionService` 不调用 `ValidateWindow`，不调用 `ISystemMouseSettings.Apply`；`SimulatedGameWindow.SetCursorClip` 不做任何事。
- 模拟游戏环境下主窗口第 2 步可以选任意窗口（只用于遮罩定位，不记为上次的游戏窗口），也可以选“模拟游戏（无需窗口）”。人手接管仍按设置检测。
- 只开模拟模型服务、选择真实游戏窗口时，随机动作会真实发送到游戏，主窗口的调试细条对此有提示（6.5）。
- 两个开关只在启动会话时读取（配置快照），主窗口显示“调试模式”细条。`AgentLoop`、`GameController` 等 Core 逻辑不感知模拟，与真实运行走同一条路径。

## 6. 界面与交互

> v4 重新设计，取代此前所有界面设计。可视化原型见 `Docs/design/ui-mockup.html`。

### 6.1 原则

- **一条主线**：普通用户只做三件事——连接模型服务、选择游戏窗口、开始。主窗口只承载这条主线，其他内容不出现在主窗口。
- **常用的放外面，专业的藏起来**。入口分三层：

  | 层 | 入口 | 内容 |
  |---|---|---|
  | 主线 | 主窗口 | 服务地址、游戏窗口、任务、开始/停止 |
  | 设置 | 主窗口右上角 `⋯` → 设置 | 普通用户可能会改的：语言、遮罩、动鼠标时暂停、API 密钥 |
  | 专业 | 设置窗口底部“高级参数…”；`⋯` → 诊断 | 影响与原版一致性的参数、开发者选项；运行记录、性能统计、日志 |

- **说人话**：主窗口、设置和遮罩的标准档不出现 continuity、frame_size、observation、E2E、P95、slot 等术语；专业量只出现在高级参数、诊断和遮罩详细档，且带一句说明。用语对照见 6.8。
- **报错要给出路**：错误写“发生了什么 + 怎么办”，原始异常折叠在“详细信息”里（见 6.7）。
- **遮罩只回答三个问题**：AI 在想什么（最近几次思考）、反应快不快（实时延迟）、正在做什么（当前动作）。健康类数据平时不显示，出异常时用横幅代替。

### 6.2 窗口一览

| 窗口 | 打开方式 | 类 / ViewModel | 尺寸（DIP） |
|---|---|---|---|
| 主窗口 | 启动 | `MainWindow` / `LauncherViewModel`（组合 `ConnectStepViewModel`、`WindowStepViewModel`、`RunPanelViewModel`；开始与启动进度由它自己负责） | 480×600，最小 440×540 |
| 设置 | `⋯` → 设置 | `SettingsWindow` / `SettingsViewModel` | 440×560 |
| 高级参数 | 设置窗口底部链接 | `AdvancedSettingsWindow` / `AdvancedSettingsViewModel` | 560×640 |
| 提示词 | `⋯` → 提示词；主窗口任务行的“编辑提示词…” | `PromptsWindow` / `PromptsViewModel` | 沿用现状 |
| 诊断 | `⋯` → 诊断；运行面板“详情” | `DiagnosticsWindow`：运行记录 / 性能 / 日志三个页签（沿用 `DetailsViewModel`、`PerformanceViewModel`、`LogViewModel`） | 860×560 |
| 遮罩 | 跟随游戏窗口 | `OverlayWindow` / `OverlayViewModel` | 见 6.6 |

- 除主窗口外都是非模态单例窗口：再次打开时激活已有窗口；关闭即隐藏，保留输入与滚动位置。关闭它们不影响会话；关闭主窗口时按 5.8 统一收尾。
- `⋯` 菜单项：设置、提示词、诊断、打开数据文件夹、关于。主窗口标题栏不放其他按钮。
- 窗口统一使用 WPF-UI `FluentWindow` + Mica，跟随系统深浅色。现有的 `ToolsWindow`、`HomePage`、`SettingsPage` 及 `ServiceProviderPageProvider` 导航删除。
- 各窗口独立用 `DispatcherTimer` 拉取 `TelemetrySnapshot`（主窗口与遮罩 100 ms，其余 250 ms），热路径不调用 Dispatcher。

### 6.3 主窗口：三步

```text
┌ LumineDesk ─────────────────────────────── ⋯ ┐
│ ✓ 1 模型服务   localhost:8000 · 思考模式 · 38 ms   更改 │  已完成：折叠成一行
│                                              │
│ ● 2 游戏窗口                                   │  当前：展开
│   ┌────────────────────────────────────────┐ │
│   │ ▣ 原神         YuanShen.exe     ✓ 1920×1080 │ │  ← 已选中
│   │ ▣ 赛博朋克 2077  Cyberpunk2077.exe ⚠ 2560×1440 │ │
│   │   请在游戏设置中改为 1920×1080 窗口模式       │ │
│   └────────────────────────────────────────┘ │
│   其他窗口（12） ▸                              │
│   游戏  原神 · 中文 ▾                           │
│   任务  推进游戏主线剧情，逐步探索和解锁地图   ✎    │
├──────────────────────────────────────────────┤
│        [ ▶  开始并切换到游戏 ]                   │  3 开始：固定在底部
│        Ctrl+F12 随时停止                        │
└──────────────────────────────────────────────┘
```

步骤自上而下排列，同一时刻只展开当前步骤：已完成的步骤折叠为一行摘要，点“更改”重新展开；尚未到达的步骤显示灰色标题。第 3 步“开始”是底部固定区域，不折叠。

**第 1 步 · 连接模型服务**

- 一个地址输入框 + “连接”按钮。连接即 `GET /health`（字段校验与原版相同），同时计时得到往返耗时。不调用 `/reset`、不发推理请求，不占用服务端 slot。
- 结果就地显示在输入框下方：
  - 检查中：小进度环 +“正在连接…”。
  - 成功：绿色对勾和摘要“思考模式 · 上下文 32K · 38 ms”（模式、`max_len`、往返耗时），随后自动折叠并展开第 2 步。
  - 失败：红色说明 + 建议（6.7），按钮变为“重试”。
- 输入框下方有“需要 API 密钥？”链接，点开才显示密钥输入框；已保存密钥时显示“已设置密钥 · 更改”。
- 启动程序时，若保存的地址非空，自动在后台连接一次；成功则第 1 步直接显示为已完成，老用户打开程序后只需按“开始”。
- 地址、密钥或模拟服务开关变化后，取消进行中的检查并作废旧结果，第 1 步回到未完成（避免误报已连接）。
- 模型名、`max_tokens`、超时不在这里，移到高级参数。

**第 2 步 · 选择游戏窗口**

- 用列表（不用下拉框）显示可见的顶层窗口，每行：首字母图标（底色按进程名区分）、窗口标题、进程名、检查结果。
  - 匹配到游戏配置的窗口排在最前；其余收进“其他窗口（n）”，默认折叠。
  - 检查结果：可用时 `✓ 1920×1080`；不可用时 `⚠ 实际尺寸` + 一行修复建议（“请在游戏设置中改为 1920×1080 窗口模式”“窗口已最小化，请先还原”“显示缩放 150%，客户区为 …”等，来自 5.3 的检查）。不可用的窗口也能选中，但开始按钮会禁用并说明原因。
- 第 2 步展开期间每 2 秒刷新列表，刷新不打断当前选择；保留手动刷新按钮。
- 默认选中上次使用的窗口；没有时，若只有一个匹配游戏配置且可用的窗口则自动选中。若第 1 步已完成且自动选中了可用窗口，第 2 步直接折叠，焦点落在“开始”上。
- 选中窗口后在列表下方显示两行：
  - **游戏**：自动匹配的配置，用可读名称（“原神 · 中文”），下拉可改；匹配不到时提示“未识别的游戏，请选择最接近的配置”。
  - **任务**：一行显示当前任务指令，点 ✎ 就地展开为多行编辑，旁边有“恢复默认”和“编辑提示词…”（打开提示词窗口）。
- 折叠后的摘要：“原神 · YuanShen.exe · 推进游戏主线剧情…”。
- 开启模拟游戏环境时，列表顶部多一项“模拟游戏（无需窗口）”，并且不显示尺寸要求（见 5.9）。

**第 3 步 · 开始（底部固定区域）**

- 主按钮“开始并切换到游戏”。前两步未完成时禁用，按钮上方一行说明缺什么（“先连接模型服务”“所选窗口不是 1920×1080”“提示词缺少 `<instruction>`”）。
- 点击后按钮区域变为启动进度，逐项打勾：`检查服务 → 重置上下文 → 准备截图和输入 → 切换到游戏`（对应第 9 节的 1~3）。任一项失败时停在该项，显示 6.7 的说明，恢复为可开始状态。
- 成功后激活游戏窗口。主窗口不最小化，此后也不主动抢焦点；信息由遮罩展示。
- 开始时记住所选窗口、游戏配置和任务指令。

### 6.4 运行中

会话运行期间，主窗口的三步区域换成运行面板（服务和窗口不可修改）：

```text
● 运行中 · 思考模式                     12:34 · 第 482 步
  前方有宝箱，先靠近再按 F 打开，然后沿小路向北…
  延迟 186 ms                               详情 ›
──────────────────────────────────────────────
  遮罩 [隐藏|标准|详细]     [切回游戏]     [■ 停止]
  Ctrl+F12 停止 · Ctrl+F11 切换遮罩
```

- 状态与遮罩一致，用完整句子：“运行中”“已暂停：你在操作鼠标，停手后自动继续”“游戏不在前台，8 秒内切回将继续”“服务繁忙，2 秒后重试”“正在重置上下文”。
- 游戏失焦等待时，遮罩随游戏一起被挡住，倒计时主要靠主窗口展示，“切回游戏”按钮在此时高亮。
- 遮罩档位分段按钮与 Ctrl+F11 双向同步。“详情”打开诊断窗口的运行记录页。
- 会话结束：
  - 正常结束（Ctrl+F12、停止按钮、达到最大步数）：面板显示总结（时长、步数、平均延迟、思考次数），下方“再次开始”，点击回到三步界面（前两步保持已完成）。
  - 出错结束：显示 6.7 的错误说明和“再次开始”；任务栏按钮闪烁（`FlashWindowEx`），不抢焦点。

### 6.5 设置、高级参数、提示词、诊断

**设置**：单页、自动保存（500 ms 防抖，沿用 5.8），不用导航栏。

| 分组 | 项 | 说明 |
|---|---|---|
| 常规 | 界面语言 | 跟随系统 / 简体中文 / English |
| 操作 | 我动鼠标时暂停 AI | 开关，默认开；对应 5.5 的两种模式。空闲多久后恢复在高级参数中调 |
| 遮罩 | 默认显示 | 隐藏 / 标准 / 详细 |
| | 位置 | 左上 / 右上 / 左下 / 右下 / 窗口右侧外，旁边一个小示意图 |
| | 背景不透明度 | 滑块 40%~95%，只影响背景，不影响文字 |
| 服务 | API 密钥 | 与主窗口第 1 步同一个值 |
| 数据 | 打开执行记录文件夹、打开程序日志文件夹 | 按钮 |

底部左侧一个次要样式的链接“高级参数…”。

**高级参数**：分组单页，顶部常驻提示“这些参数会影响 AI 的表现。与原版默认值不同时效果可能变差，不清楚用途请不要修改。”

| 分组 | 项（界面名 / 参数名） | 默认 |
|---|---|---|
| 模型请求 | 模型名称 `model`、最大生成长度 `max_tokens`、请求超时 | Lumine2 / 512 / 60 s |
| 画面 | 截图方式（WGC / BitBlt / DWM 共享表面）、发送画面尺寸 `frame_size` | WGC / 1280×720 |
| 动作 | 动作衔接 `action_continuity`（default / adaptive）、最长延长 `max_extension_ms`、画面反馈 | default / 180 ms / 开 |
| 人手接管 | 停手后恢复等待 `user_mouse_pause_ms` | 750 ms |
| 会话 | 最大步数 `max_steps`（0 表示不限） | 0 |
| 记录 | 执行记录目录 | `execution_data` |
| 开发者 | 模拟模型服务（及是否模拟思考）、模拟游戏环境 | 关 |

- 每项下方小字显示参数原名，便于对照原版；与默认值不同的项标“已修改”并带单项“恢复默认”，底部有“全部恢复默认”。
- WGC-HDR 不在界面提供；旧设置中的 WGC-HDR 打开时改为 WGC。
- 开启任一开发者选项后，主窗口顶部出现黄色细条“调试模式：模拟服务 / 模拟游戏 · 关闭”，遮罩状态行显示“调试”标记；只开模拟服务而选了真实窗口时，细条提示“随机动作会发送到游戏”。

**提示词**：独立窗口，功能沿用现状——编辑游戏提示词（打开时显示内置文本）、恢复默认、新建游戏、预览最终 system prompt（模式可选，`<history_rounds>` 用示例值代替）；有未保存的修改时不能切换游戏。

**诊断**：现有运行记录、性能统计、日志三个页面合并为一个窗口的三个页签，内容沿用现状（运行记录：最近 2000 步的表格，可按状态筛选、按文本搜索，选中行显示完整的思考、动作和错误；性能：全链路各阶段 P50 / P95 / Max、切片偏差、暂停与动作交接统计；日志：可只看警告和错误、自动滚动）。专业数据只在这里完整出现。

### 6.6 遮罩（OverlayWindow）

**窗口特性**：

- WPF 无边框窗口（`AllowsTransparency`），带 `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`，鼠标点击穿透，永远不抢焦点。焦点判断依赖 `GetForegroundWindow() == 游戏窗口`，被遮罩抢走焦点就会误判。
- `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)`：遮罩不进入任何截图，模型看不到遮罩。
- 停靠在客户区内的四个角（默认左下角），或窗口外右侧（放不下时退回客户区右上角）。跟随的窗口：有会话时为会话绑定的窗口，没有会话时为主窗口第 2 步选中的窗口。只在该窗口位于前台时显示并置顶，其他时候隐藏。
- 位置用 `SetWindowPos` 以物理像素设置（`SWP_NOACTIVATE`），只在位置变化时调用；按目标显示器的 DPI 换算尺寸。
- Ctrl+F11 在“隐藏 / 标准 / 详细”三档之间切换，与 Ctrl+F12 一样轮询按键状态，不拦截游戏按键。`OverlayMode.Compact` 在界面上叫“标准”，枚举名不变以兼容旧设置。

**视觉**：

- 半透明深色卡片：背景 `#0E1116`，不透明度默认 72%（设置可调，只作用于背景），圆角 12，1 px 白色 10% 描边，外阴影。分层窗口用不了系统 Acrylic 模糊，因此不做模糊，靠深色底和文字的轻微阴影保证在明亮场景上可读。
- 文字分三级：主文字 `#F2F5F8`；次要 70%；辅助 45%。数字使用等宽数字（`Typography.NumeralAlignment="Tabular"`），刷新时不跳动。
- 语义色只用于状态和延迟：绿 `#4ADE80`、琥珀 `#FBBF24`、红 `#F87171`；思考标题用青色 `#5BD1FF`。
- 尺寸固定：标准 360×360，详细 420×500（DIP），高度不超过客户区的 45%（最低 240）。尺寸只随档位和游戏客户区高度变化，内容多少不影响窗口大小，窗口位置因此不会跳动。
- 内容放不下时省略，不撑大窗口：状态、延迟在上，动作、计数和热键提示固定在底部，思考占用中间剩余空间；较早的思考放不下时整条隐藏，最新思考按行数截断；每个动作切片格最多显示 2 个按键，多出的用“…”表示；其余单行文字以省略号截断。
- 启动中、错误、总结这些较小的卡片在固定大小的窗口内靠停靠的一角显示（左下停靠就靠左下），位置同样不动。
- 动效：新思考淡入并下推旧条目（150 ms）；其他数值直接刷新，不做动画，避免分散注意力。

**标准档（默认）**：从上到下按重要性排四块。

```text
╭────────────────────────────────────────────╮
│ ● 运行中  思考模式                 12:34 · #482 │ ① 状态行
│ ▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔▔                         │    上下文占用细条（2 px）
│ 延迟                                         │ ② 延迟
│ 186 ms   ▂▃▂▅▃▂▂▃▂▃▅▂▂▃▂  ┄┄┄ 200 ms        │    大数字 + 近 60 步柱状图 + 预算线
│ 推理 142 ms                                  │
│ 思考 · 3 秒前                                 │ ③ 最近 3 条思考
│ 前方有宝箱，先靠近再按 F 打开，然后沿          │    最新：主文字，最多 4 行
│ 小路向北走到传送锚点。                         │
│ 12 秒前  向左转，寻找传送锚点                   │    较早：次要色，各 1 行
│ 25 秒前  对话结束，继续跟随任务指引             │
│ 动作                                          │ ④ 当前一批动作
│ [W][W][W ⇧][W ⇧][W][F]    鼠标 ↗ +24, −6      │    6 个切片 + 本批鼠标合计
╰────────────────────────────────────────────╯
```

1. **状态行**：状态点 + 状态文字 + 模式标签；右侧运行时长和步数（辅助色）。下方 2 px 细条表示上下文占用（`ContextUsage.Fill`，青色，超过 85% 变琥珀），不显示数字。
2. **延迟**：大号数字为最近一步的端到端延迟（画面采集到动作开始，`TelemetryMetric.EndToEnd`），按 200 ms 预算着色：≤ 200 绿，≤ 400 琥珀，> 400 红。右侧是近 60 步的迷你柱状图（每根柱同样按预算着色），虚线为预算线。下一行小字“推理 142 ms”（`Inference`）。
3. **思考**：最近 3 条 `ThoughtEntry`。最新一条用主文字、最多 4 行，标题带“n 秒前”；较早两条用次要色，每条 1 行，前面是相对时间。即时模式（没有思考）时整块隐藏。
4. **动作**：当前正在执行的一批（`CurrentSlices`），画成 6 个等宽切片格（每格 33 ms）：格内是按键简写（W、⇧、Ctrl、Space、F、左键 等），有鼠标位移的格在角上加一个小方向箭头；右侧显示这一批的鼠标位移合计（方向箭头 + dx, dy）和滚轮。没有动作时显示“等待模型回复…”。不显示原始动作文本。

**详细档**：在标准档基础上增加：

- 延迟：大数字下方加一条分段条，按本步各阶段耗时比例显示“帧龄 · 编码 · 网络 · 服务端 · 等待执行”，下一行“近 60 步 中位 182 · P95 240 · 超预算 12%”。
- 上下文：状态行细条旁显示 `12.3K / 32K`，以及思考历史 `3/5 轮`、动作历史帧数。
- 思考：增加到 5 条；显示“已 n 步未思考”和强制思考倒计时（`force_thinking_steps` 不为 0 时）。
- 动作：当前按住的键、动作衔接（延长 n ms 及原因）。
- 底部一行计数：重试 n · 推理出错 n · 接管 n 次 · 失焦 n 次 · 上下文重置 n 次。

**异常横幅**：状态不是“运行中”时，在状态行下方插入一条通栏横幅，其余内容保持但降低到 60% 不透明度：

| 状态 | 颜色 | 横幅文字 |
|---|---|---|
| 人手接管 | 琥珀 | 你在操作鼠标，已暂停 · 停手后自动继续 |
| 游戏失焦（切回的瞬间可见） | 琥珀 | 游戏刚才不在前台，已恢复 |
| 重试退避 | 琥珀 | 服务暂时不可用，n 秒后重试（第 k 次） |
| 连续无效动作 ≥ 2 | 琥珀 | 模型输出无法识别（3/5），连续 5 次将重置上下文 |
| 上下文重置 | 琥珀 | 正在重置上下文 |
| 失败 | 红 | 6.7 的标题 + 建议 |

**会话前后**：

- 空闲（没有会话）：不显示。
- 启动中：只显示一枚胶囊“LumineDesk 正在启动…”。
- 启动失败或出错结束：显示错误卡片（6.7）10 秒，然后淡出。
- 正常结束：总结卡片（时长、步数、平均延迟、思考次数）5 秒后淡出。
- 热键提示“Ctrl+F11 切换显示 · Ctrl+F12 停止”只在会话开始后的前 10 秒显示在卡片底部。

**刷新机制**：`TelemetryHub` 实现 `IAgentMonitor`，在每条记录、每批动作开始和状态变化时，在一把短锁内更新计数和滑动窗口（不保留记录的引用）。遮罩用 `DispatcherTimer` 每 100 ms 调用一次 `Snapshot()`，得到不可变的 `TelemetrySnapshot`；版本号没变就跳过。热路径不碰 Dispatcher。

### 6.7 错误说明

App 层把失败原因映射为“标题 + 建议”，原始信息折叠在“详细信息”中（可选中复制）。为此 `SessionOutcome` 增加失败类别 `SessionFailureKind`（Core/Application），由 Core 在抛出处分类；App 只按类别取文案，不解析异常文本。连接检查（第 1 步）用同一套类别。

| 类别 | 标题 | 建议 |
|---|---|---|
| 服务连不上（连接拒绝、DNS、超时）`ServerUnreachable` | 连不上模型服务 | 检查地址和端口，确认服务已经启动 |
| 401 / 403 `ServerUnauthorized` | 服务拒绝访问 | 检查 API 密钥 |
| `/health` 字段不符、其他 4xx `ServerIncompatible` | 服务不兼容 | 地址指向的不是 Lumine2 服务，或版本不匹配 |
| 409 slot busy 重试耗尽 `ServerBusy` | 服务正被其他客户端使用 | 关闭其他客户端后重试 |
| 客户区不是 1920×1080、窗口最小化 `WindowInvalid` | 游戏窗口不可用 | 在游戏设置中改为 1920×1080 窗口模式，并确认窗口没有最小化（原始检查信息在“详细信息”中） |
| 运行中窗口关闭或尺寸变化 `WindowLost` | 游戏窗口已关闭或尺寸变了 | 运行时不要关闭或调整游戏窗口 |
| 失焦超过 10 秒 `FocusTimeout` | 游戏离开前台太久 | 运行时请保持游戏在前台；要用其他程序时先按 Ctrl+F12 停止 |
| 截图失败或帧陈旧 `Capture` | 截不到游戏画面 | 在高级参数中换一种截图方式 |
| 提示词缺少 `<instruction>` `Prompt` | 提示词不完整 | 在提示词窗口恢复默认或补上 `<instruction>` |
| 日志队列满 `LogWriter` | 记录写入跟不上 | 检查磁盘空间和执行记录目录 |
| 5xx `ServerError` | 模型服务出错 | 查看服务端日志，稍后重试 |
| 其他 `Unknown` | 运行出错 | 打开诊断 → 日志查看详情 |

### 6.8 用语对照

| 内部名 | 界面用语 |
|---|---|
| reasoning / instant | 思考模式 / 即时模式 |
| observation、step | 步 |
| end-to-end latency | 延迟 |
| inference latency | 推理 |
| thought | 思考 |
| action continuity | 动作衔接 |
| frame_size | 发送画面尺寸 |
| user takeover | 你在操作鼠标 / 动鼠标时暂停 |
| context reset | 重置上下文 |
| overlay | 遮罩 |

## 7. 全链路耗时

每个 observation 对应一个 `StepTrace`，所有时间点用 `Stopwatch.GetTimestamp()` 记录，并在开始和结束时附上 Unix 时间，便于与服务端日志对齐。

```text
帧到达 ─ 帧龄 ─ 取帧 ─ 缩放 ─ JPEG 编码 ─ Base64+JSON 序列化 ─ HTTP 发送
  ─ [服务端：X-Evaluation-Timing 全部字段] ─ 收到响应 ─ JSON 解析 ─ parse_output
  ─ 在 queued 中等待 ─ 动作开始 ─ 6 个切片（各自实际耗时）─ 交接/延长 ─ 动作结束
```

- 原版已有的字段（`request_json_encode_ms`、`inference_latency_ms`、`action_slices_duration_ms`、`action_overrun_ms`、`action_input_grace_ms` 等）保持原名，新增的阶段耗时统一用 `*_ms` 命名，写入同一条 JSONL 记录。
- `X-Evaluation-Timing`、`usage`、`_latency_ms`、`_gpu_wall_ms` 原样记录。
- 人手接管、切回游戏、游戏失焦、重试退避、上下文重置作为事件写入旁路文件 `<log>.events.jsonl`（与原版的 `<log>.server.jsonl` 同样的命名方式），字段为 `event`、`started_at_unix`、`ended_at_unix`、`duration_ms`、`message`、`ended_by`（下一个状态，或会话结束方式）和 `error`。主 JSONL 每行仍只有步骤记录，原版的读取工具不受影响。事件由 `RunEventRecorder` 根据状态变化生成，由日志写入线程写盘。
- 每个切片执行完后通过 `IAgentMonitor.OnSliceExecuted` 上报实际耗时（含失焦等待的切片不上报），统计为“切片偏差”（实际 − 33.3 ms），不写入记录。
- `TelemetryHub` 维护滑动窗口统计（切片偏差保留最近 600 个，其他阶段 200 个）。会话结束时把各阶段的 P50 / P95 / Max 和各类暂停的次数、时长写入程序日志。

## 8. 图像处理与内存拷贝

**原版实际用到的 OpenCV 功能只有四项**：`resize(INTER_LINEAR)`、`imencode(".jpg")`（默认质量 95，4:2:0）、`resize(20×12, INTER_AREA)` + 通道均值（continuity 的画面签名）、BGRA→BGR。

**选型**：

- 纯 C# 实现（`Platform.Windows/Imaging/FrameEncoder`），按 OpenCV 4.14 与 libjpeg-turbo 3.1.3 的源码逐段移植，过程见 8.1。最初用的是 OpenCvSharp 精简运行时，因为原生库太大（53.5 MB）而替换。
- 已验证：对同一张 1920×1080 测试画面，4 种目标尺寸下缩放后的像素、画面签名，以及 JPEG 字节，都与 Python cv2 按原版流程（整帧 BGRA→BGR 后缩放）的输出完全相同；并与 OpenCvSharp 在大量尺寸和画面上逐字节对比（`tests/LumineDesk.Platform.Windows.Tests/Imaging`）。
- 理由：缩放插值和 JPEG 编码与 cv2 逐像素一致，模型输入不会因为换库而出现偏差。
- 实现封装在 `IFrameEncoder` 后面。原来的 OpenCV 实现 `OpenCvFrameEncoder` 移到了测试项目，作为对照（基准工具链接同一个文件）。

**拷贝对比（以 1080p 客户区为例）**：

| 步骤 | 原版 | LumineDesk |
|---|---|---|
| 截图 → CPU | windows_capture 拷贝整个显示器 + `convert_to_bgr`（拷贝并转换） | GPU 上裁剪客户区 → staging → **拷贝 1 次**到池化的 BGRA 缓冲 |
| 保存最新帧 | `frame.copy()` | 无拷贝（引用计数租借） |
| 取帧 | `frame_buffer.copy()` | 无拷贝（租借） |
| 裁剪 | `frame[y1:y2, x1:x2].copy()` | 无（客户区已在 GPU 上裁好） |
| 缩放 | 1 次（输出 1280×720） | 1 次，从 BGRA 直接缩放到池化的小图 |
| BGR 转换 | 在截图时对全尺寸图做 | 不做（缩放和 JPEG 编码直接处理 BGRA） |
| JPEG | `imencode` | C# 编码器，与 `imencode` 逐字节相同 |
| Base64 + JSON | `b64encode` → str → orjson 再次拷贝 | `Utf8JsonWriter.WriteBase64StringValue` 直接写入池化的请求缓冲 |

全尺寸帧的 CPU 拷贝从原版的约 4~5 次减少到 1 次。continuity 签名按 `FrameId` 懒计算并缓存。

### 8.1 去掉 OpenCV 原生库（已完成）

OpenCvSharp 的精简运行时实际编进了约 40 个模块，`OpenCvSharpExtern.dll` 有 53.5 MB，而这里只用到其中 4 个函数。实测（winhost，单线程，1280×720，质量 95）：缩放约 0.17 ms（20 线程）、去掉 Alpha 约 0.02 ms、JPEG 编码约 1.9~2.0 ms、画面签名约 1.5 ms；关闭 IPP 后耗时和输出都不变，说明起作用的是 OpenCV 自己的 SIMD 代码和 libjpeg-turbo 3.1.3。

计划分三步，每一步都要求与 cv2 逐字节一致、且不慢于 OpenCV：

1. **缩放和画面签名改用 C#（已完成）**：`Platform.Windows/Imaging/Scaling/`，按 OpenCV 4.14 `resize.cpp` 逐段移植，`Imaging/FrameEncoder` 把缩放、签名和 JPEG 串起来，实现 `IFrameEncoder`。
   - 双线性（`LinearResizer`）：系数计算与 `hal::resize` 相同（double 比例，float 坐标，`saturate_cast<short>` 五取偶）；横向是精确的整数乘加，存 `H >> 4`；纵向是 OpenCV 对 8 位图像的近似公式 `((b0*H0)>>16) + ((b1*H1)>>16) + 2) >> 2`（它的 SIMD 和标量代码都用这个公式）。宽高恰好缩小一半时 OpenCV 改用 2×2 平均 `(a+b+c+d+2)>>2`（`HalfScaler`），这里同样处理。
   - 区域插值（`AreaResizer`，签名用）：整数倍时块内求和后 `cvRound(sum * (1f/面积))`；非整数倍时按 `computeResizeAreaTab` 的权重做 float 累加，运算顺序与原版相同（乘、加分开，不用 FMA）；任一方向放大时退化成双线性的变体。
   - 缩放和编码都直接处理 BGRA，不再做颜色转换。原版先转 BGR 再缩放，因为各通道独立计算，结果相同（金标数据验证）。
   - 验证：与 `cv::resize` 逐字节对比（双线性 20 组尺寸、签名 15 种源尺寸 × 噪声 / 极值画面 × 三个 SIMD 档位，源图带行填充），`FrameEncoder` 与 `OpenCvFrameEncoder` 对比 6 种窗口尺寸 × 4 种输入尺寸的 JPEG 字节和签名，以及 Python cv2 金标数据。
   - 耗时（`LumineDesk.Bench -- scaling`，C# 单线程，与 OpenCV 默认线程数即现状相比）：1920×1080 → 1280×720 缩放 0.49 ms 对 1.10 ms，恰好一半 0.19 ms 对 0.68 ms，签名 0.26 ms 对 1.48 ms（非整数倍 0.54 ms 对 1.78 ms）；整个帧编码（缩放 + JPEG）快 1.24~1.36 倍。模拟无 AVX2 时 SSE4.1 档的帧编码仍快 1.06~1.14 倍。
2. **C# JPEG 编码器（已完成）**：`Platform.Windows/Imaging/Jpeg/`，按 libjpeg-turbo 的流程逐段移植：颜色转换（jccolor）、4:2:0 下采样（jcsample h2v2，偏置 1、2 交替）、边缘复制与补齐空块（jcprepct、jccoefct）、ISLOW 整数 DCT（jfdctint）、倒数乘法量化（jcdctmgr）、标准 Huffman 表编码（jchuff），文件头顺序为 SOI、APP0、DQT×2、SOF0、DHT×4、SOS。
   - AVX2 实现：颜色转换用 vpmaddwd 成对乘加（与 jccolext-avx2 相同的系数拆分）；DCT 两遍各在 8 个 32 位通道上并行，乘法展开成输入的线性组合后用 vpmaddwd；量化压成 16 位后用两次无符号高位乘法；Huffman 用“（零游程, 值）→ 码字 + 数值位 + 长度”的组合表和 64 位写位缓冲。按 CPU 自动选三档（`SimdLevel`，缩放也用）：AVX2；SSE4.1（运算与 AVX2 相同，每次处理一半数据，给 Haswell 以前的酷睿、2020 年前后以前的奔腾 / 赛扬、Atom 架构低功耗型号、锐龙以前的 AMD 用）；逐行对照 C 代码的标量实现（约慢 5 倍，只给连 SSE4.1 都没有的 CPU）。没有 AVX2 的 CPU 也没有 BMI1，`TrailingZeroCount` 会编译成 bsf，而 bsf 依赖目标寄存器的旧值，使 Huffman 循环的每一轮都要等上一轮的查表，所以这时改用 de Bruijn 乘法查表求最低位。
   - 验证：与 OpenCV 对比 16 种尺寸（含奇数宽高、需要空块的尺寸）× 渐变 / 噪声 / 0 与 255 极值画面 × BGR / BGRA × 三个 SIMD 档位，质量 1~100，带行填充的 stride，以及金标数据中 Python cv2 的 4 组 JPEG 字节，全部逐字节相同。
   - 单线程耗时（`tools/LumineDesk.Bench`，与 OpenCV 现状“BGRA→BGR + imencode”相比）：常规画面 1280×720 为 1.79 ms 对 2.17 ms（快 1.22 倍），960×540 快 1.17 倍，640×360 快 1.18 倍；高细节画面快 1.19~1.32 倍。直接编码 BGRA，省掉去 Alpha 这一步。模拟不支持 AVX2 的 CPU（`DOTNET_EnableAVX2=0`，OpenCV 一侧 `JSIMD_FORCESSE2=1`、`OPENCV_CPU_DISABLE=AVX2,FP16,AVX`）时，SSE4.1 档比 OpenCV 的 SSE2 版本快 1.07~1.16 倍。基准默认把计时线程绑定到逻辑 CPU 0（`--cpu N` 可改），避免在大小核之间迁移。
3. 并行 JPEG（暂不做）：按条带并行做 DCT 与 Huffman，最后按位拼接，输出不变。前两步之后单线程已比原来的 OpenCV（多线程缩放）快，1280×720 的整帧编码约 3.5 ms，暂无必要。

第 1、2 步完成后已把 `IFrameEncoder` 的实现换成 `FrameEncoder`，Platform.Windows 不再引用 OpenCvSharp，发布包里不再有 `OpenCvSharpExtern.dll`。OpenCvSharp 只留在测试项目和基准工具中作为对照。

## 9. 运行流程

```text
[主窗口] 1 连接模型服务（GET /health）→ 2 选择游戏窗口（自动匹配配置和任务）→ 3 开始（界面见 6.3）
  0. 校验客户区为 1920×1080 物理像素，不符合则报错，不启动
  1. SessionService 检查服务：GET /health → 确定模式，拼出 system prompt → POST /reset
  2. 创建 AgentSession：截图器、输入器、守护项（指针精确度、ClipCursor、接管检测、焦点监视）、遮罩
  3. 激活一次游戏窗口（程序此时在前台，SetForegroundWindow 可以成功）
  4. AgentLoop 运行；人手接管时暂停，失焦时按 5.6 等待
     结束条件：Ctrl+F12 / 界面停止 / 达到 max_steps / 不可恢复的错误 / 游戏窗口关闭
               / 失焦超过 10 秒 / 客户区尺寸变化
  5. 收尾：松开所有输入 → 释放 ClipCursor → 还原指针设置 → 写完日志并输出汇总
```

## 10. 已确认事项

| 事项 | 结论 |
|---|---|
| 测试 | 不移植原版，自行编写 |
| 人手接管 | 只有两个选项：“暂停，空闲 750 ms 后恢复”（默认）和“不影响模拟操作” |
| 安全过滤 | 与原版一致（按住 Ctrl 时屏蔽 F12），不加选项 |
| 默认截图方式 | WGC |
| 游戏失焦 | 与原版一致：自动尝试聚焦，失焦时松键等待，10 秒超时报错 |
| 客户区不是 1920×1080、窗口最小化 `WindowInvalid` | 启动前拦截并报错；运行中尺寸变化也以错误结束 |

## 11. 分期

| 阶段 | 内容 | 验收 |
|---|---|---|
| P0 | 解决方案骨架与项目引用约束；Core（协议、AgentLoop、continuity、GameController、提示词）；Infrastructure（模型客户端、存储、JSONL）；自写测试 | Core 和 Infrastructure 的测试全部通过，协议解析与原版对拍一致 |
| P1 | Platform：窗口枚举、四种截图、扫描码输入、高精度计时器、指针精确度守护、ClipCursor、人手接管、停止热键、客户区尺寸校验；冒烟工具 `tools/LumineDesk.Smoke` | 单元测试通过；在交互式桌面上用冒烟工具验证截图、指针、相对移动和鼠标范围限制 |
| P2 | 端到端闭环 + 初版主界面 + TelemetryHub + 全链路耗时表 | 与原版对同一个服务跑同一个游戏，日志字段兼容、行为一致 |
| P3 | 初版遮罩 + 运行详情页 + 失焦/接管事件写入 `.events.jsonl` + 切片耗时偏差统计 | 遮罩数据正确，热路径无 Dispatcher 调用 |
| P5 | 按第 6 节重做界面：三步主窗口与运行面板、设置 / 高级参数 / 诊断窗口、半透明遮罩、`SessionFailureKind` 与错误说明 | 新用户不看文档能完成三步并开始；App.Tests 覆盖步骤状态流转与错误类别映射 |
| P4 | 人手接管、失焦等待的完整验证；崩溃后还原指针设置；打包（`build/publish.ps1` 与打包工作流已完成） | 第 10 节的事项全部实现 |
