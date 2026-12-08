# LumineDesk 概要设计

> 状态：草案 v3 · 2026-12-07
> 参考：Lumine2 client（`Lumine2/client`，Python，以下简称“原版”）、BetterGI `refactor-20260930` 分支（以下简称“BGI”）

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
| 5 | 新的遮罩窗口，显示 reasoning、延迟、context 等数据 | 6 |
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
│      ├─ Views/ ViewModels/   主窗口（左侧菜单 + 右侧页面）：开始、运行记录、性能统计、提示词、日志、设置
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

- **选择窗口**：列出可见的顶层窗口，显示图标、标题、进程名、客户区物理尺寸和所在显示器的 DPI，也可以用“拾取”按钮点击目标窗口。保存进程名和窗口类名，下次自动匹配，并据此选中对应的游戏配置。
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
- 遮罩显示“游戏失焦，剩余 n 秒”倒计时，失焦期间取消置顶。
- 每次失焦等待的开始、结束和时长作为事件写入 `<log>.events.jsonl`（原版只累计 `_focus_wait_seconds`），见第 7 节。
- continuity 的延长过程中检测到前台窗口变化时，按原版的 `focus_changed` 规则立即松键。

游戏窗口关闭时报错并结束会话，与原版一致。

人手接管（5.5）的暂停仍由协调线程按原版的 `mouse_guard.is_paused()` 分支处理，与失焦等待互相独立。

### 5.7 提示词与游戏配置

- **内置默认值**：`prompts/games/*.txt` 与 `prompts/modes/*.txt` 原样拷贝；原版 `config.json` 的语义（默认 instruction、`handoff_release_keys`、`action_profile`、`action_continuity`）转为 `GameProfile`。
- **用户覆盖**：编辑器打开时显示内置文本。用户修改后保存到 `User/prompts/games/<game>.txt`，可以随时“恢复默认”。也可以新建游戏，名称以 `_en` 结尾时使用英文的模式结尾，规则与原版相同。
- **拼接规则与原版一致**：游戏正文 + 服务端模式（reasoning / instant）对应的结尾；替换 `<instruction>`；服务端返回 `reasoning_history_rounds` 时替换 `<history_rounds>`。缺少 `<instruction>` 时禁止启动。界面提供“预览最终 system prompt”。
- **模型服务配置**：URL、Model Name、API Key、max_tokens、超时，在界面中设置。API Key 用 DPAPI 加密保存。

### 5.8 主程序（App）

- **便携部署**：所有数据放在程序目录下。`User/settings.json` 保存设置（API Key 用 DPAPI 加密），`User/prompts/games/` 保存提示词覆盖，`User/mouse_settings_backup.json` 是指针设置的备份，`log/` 是程序日志，`execution_data/` 是 JSONL 执行日志（相对路径以程序目录为根）。
- **打包**：win-x64 单文件 `LumineDesk.exe`，旁边是内置 `prompts\`。分两种包：自带 .NET 10 运行时（单文件压缩），以及依赖目标机器已装的 .NET 10 桌面运行时。目前没有需要随包分发的原生图像库（OpenCV 已去掉）；如有其他原生库，会打进单文件，首次运行解压到 `%TEMP%\.net\`。截图用的 WGC 需要目标框架带 Windows SDK 版本号，这会引用整个 WinRT 投影 `Microsoft.Windows.SDK.NET.dll`（约 25 MB），发布时只裁剪这一个程序集（剩约 0.1 MB），其他程序集原样复制；开启裁剪时 SDK 写入 runtimeconfig 的运行时开关全部去掉，运行时行为与不裁剪时相同。ILLink 只支持自带运行时的发布，所以 `publish.ps1` 先发布 self-contained 并导出裁剪后的投影，framework-dependent 包用它替换（裁剪结果只取决于引用投影的自有代码，与包的类型无关）。不带运行时的包约 10 MB，自带运行时的约 63 MB。不用 `IncludeAllContentForSelfExtract`，否则 `AppContext.BaseDirectory` 会指向解压目录，便携数据就不在 exe 旁边了。WPF 不支持裁剪，不开 trimming。
- **单实例**：两个实例会争用 ClipCursor 和指针设置备份，第二个实例启动时提示后退出。
- **设置**：界面线程直接修改当前设置，500 ms 防抖后原子写盘。开始运行时深拷贝一份快照交给会话，运行中修改设置不影响正在运行的会话。设置文件损坏时另存为 `.broken`，然后使用默认值。
- **兜底还原**：启动时按备份还原上次异常退出遗留的指针设置。进程退出或出现未处理异常时，解除 ClipCursor 并还原指针设置。关闭主窗口时先请求停止，最多等待 5 秒让会话收尾。
- **Ctrl+F12**：在程序整个生命周期内轮询（与原版相同），只在有会话运行时停止它。
- **主窗口**：WPF-UI 的 `FluentWindow` + `NavigationView`（与 BGI 相同的形式），默认 960×640（最小 800×540），左侧菜单，右侧显示页面；标题栏右侧常驻运行状态和运行时长。页面与 ViewModel 都是单例，由 `ServiceProviderPageProvider` 从容器中取出，切换页面后保留输入和滚动位置。各页面独立拉取快照（“开始”页 100 ms，其余 250 ms），互不依赖。

  | 菜单 | 页面 | 内容 |
  |---|---|---|
  | 开始 | `HomePage` / `RunViewModel` | 三步准备（游戏；窗口与截图方式；任务）、开始/停止。运行状态在标题栏，数字和思考在其他页面与遮罩 |
  | 运行记录 | `RecordsPage` / `DetailsViewModel` | 最近 2000 步的表格，见第 6 节末尾 |
  | 性能统计 | `PerformancePage` / `PerformanceViewModel` | 关键指标、全链路各阶段耗时表、暂停与动作交接统计 |
  | 提示词 | `PromptsPage` / `PromptsViewModel` | 编辑游戏提示词、预览最终 system prompt、新建游戏 |
  | 日志 | `LogPage` / `LogViewModel` | 程序日志（可只看警告和错误、自动滚动），打开程序日志和执行日志的文件夹 |
  | 设置（菜单底部） | `SettingsPage` / `SettingsViewModel` | 按 Windows 11 设置页的样式分组：常规（界面语言）、模型服务、运行、游戏内信息窗（遮罩，默认停靠客户区左下角）、开发者（调试模式） |

- **“开始”页**：窗口列表显示客户区物理尺寸、缩放比例和不可用的原因，所选窗口的检查结果显示在下拉框下方，不可用的窗口不能开始。选择游戏后带出该游戏的指令，并按进程名或上次的窗口自动选择窗口。开始时记住窗口和指令。截图方式放在第 2 步（窗口）中，界面只提供 WGC / BitBlt / DWM 共享表面；WGC-HDR 仍保留在 Platform 中，但不在界面上提供，旧设置中的 WGC-HDR 打开时改为 WGC。
- **界面语言**：支持简体中文和英文，设置页“常规”中切换，立即生效（不用重启）；默认跟随系统（中文系统用中文，其他用英文），保存在 `AppSettings.Language`（null 表示跟随系统）。
  - 语言包是 `Localization/Languages/<语言代码>.json`，作为嵌入资源打包；格式为 `{ "code", "name", "strings": { 嵌套对象 } }`，嵌套的键按点号展平（如 `home.step1.title`）。增加语言只需放入新的 JSON 文件。
  - `Translator`（单例，组合根创建后放入应用资源）按键取译文，当前语言没有时回退到中文，仍没有时显示键本身并记录到 `MissingKeys`（测试断言为空）。格式参数用 `string.Format`，按当前语言的区域性格式化。
  - XAML 用 `{l:Tr 键}`，绑定到 `Translator` 的索引器，切换语言时自动刷新；ViewModel 中由构造函数注入 `Translator`，订阅 `LanguageChanged` 重新生成文字。
  - 只翻译 App 层的界面文字；Core / Platform 产生的消息（窗口检查结果、异常信息等）、日志和 JSONL 记录保持原样。
- **提示词页**：有未保存的修改时不能切换游戏。可以预览拼接后的 system prompt：模式可选，`<history_rounds>` 用示例值代替。

### 5.9 调试模式（模拟服务与模拟游戏环境）

不连模型服务、不开游戏也能跑完整的会话，用于调试主界面、运行详情页和遮罩。设置页“调试”分组中的两个开关保存在 `AppSettings.Debug`，互相独立：

| 开关 | 替换 | 行为 |
|---|---|---|
| 使用模拟模型服务 | `IModelServerFactory.CreateMock` → `Infrastructure/ModelServer/MockModelServer` | 进程内生成符合动作协议的回复，不发 HTTP；`/health` 字段、usage、`server_timing`、`reasoning_context` 与真实服务同名；可选 reasoning / instant 模式；约 2% 返回可重试的 503，约 3% 返回无法解析的输出，约 5% 出现延迟尖峰，以便界面上的重试、无效动作和耗时异常都能出现 |
| 使用模拟游戏环境 | `GameEnvironmentRequest.Simulated` → `Platform/Simulation/SimulatedGameEnvironment` | 30 帧/秒生成 1920×1080 画面（随相对移动平移），走真实的帧缓冲池、编码器和高精度等待；输入只记录不发送；窗口始终视为在前台 |

- 是否跳过窗口校验和指针设置是会话层的决定：开启模拟游戏环境时，`SessionService` 不调用 `ValidateWindow`，不调用 `ISystemMouseSettings.Apply`；`SimulatedGameWindow.SetCursorClip` 不做任何事。
- 模拟游戏环境下“开始”页可以选任意窗口（只用于遮罩定位，不记为上次的游戏窗口），也可以不选。人手接管仍按设置检测。
- 只开模拟模型服务、选择真实游戏窗口时，随机动作会真实发送到游戏，设置页对此有提示。
- 两个开关只在启动会话时读取（配置快照），“开始”页显示“调试模式”提示。`AgentLoop`、`GameController` 等 Core 逻辑不感知模拟，与真实运行走同一条路径。

## 6. 遮罩窗口（OverlayWindow）

**窗口特性**：

- WPF 无边框窗口，带 `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`，鼠标点击穿透，永远不抢焦点。焦点判断依赖 `GetForegroundWindow() == 游戏窗口`，被遮罩抢走焦点就会误判。
- `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)`：遮罩不进入任何截图。
- 跟随游戏窗口的位置，可以停靠在客户区内的四个角（默认左下角），也可以停靠在窗口外右侧（放不下时退回客户区右上角）。跟随的窗口：有会话时为会话绑定的窗口，没有会话时为“开始”页选中的窗口，因此会话未启动或启动失败（例如连不上模型服务）时也能在游戏上看到状态和错误。只在该窗口位于前台时显示并置顶，其他时候隐藏（避免盖住别的程序）。Ctrl+F11 在“隐藏 / 简洁 / 详细”三档之间切换，与 Ctrl+F12 一样轮询按键状态，不拦截游戏的按键。
- 位置用 `SetWindowPos` 以物理像素设置（`SWP_NOACTIVATE`），只在位置变化时调用。

**刷新机制**：`TelemetryHub` 实现 `IAgentMonitor`，在每条记录、每批动作开始和状态变化时，在一把短锁内更新计数和滑动窗口（不保留记录的引用）。界面和遮罩用 `DispatcherTimer` 每 100 ms 调用一次 `Snapshot()`，得到不可变的 `TelemetrySnapshot`；版本号没变就跳过。热路径不碰 Dispatcher。

**展示内容**：

| 分区 | 内容 |
|---|---|
| 状态条 | 运行状态（运行 / 暂停：用户接管 / 游戏失焦，剩余 n 秒 / 重试退避 n 秒 / 上下文重置 / 已停止）、模式（Adaptive Thinking / Instant）、步数、运行时长、实际观察频率（目标 5 Hz） |
| Reasoning | 最新一条 thought（第几步、几秒前）、最近 N 条思考历史、距上次思考的步数，以及与 `force_thinking_steps` 相比的强制思考倒计时 |
| 动作 | 当前批次的 dx / dy / wheel、6 个切片的按键时间轴、当前按住的键、continuity 延长的原因和时长 |
| 延迟 | 本步端到端耗时（截图到动作开始）、推理 RTT、服务端 `server_total_ms` / `_gpu_wall_ms`、网络和序列化开销、编码耗时；近 60 步的 P50 / P95 / Max 和迷你折线图；超过 200 ms 预算的比例；`action_overrun_ms` |
| Context | `prompt_tokens / max_len` 进度条、`completion_tokens`、保留的思考轮数 / `reasoning_history_rounds`、`action_frames_before_current / action_window_frames`；`cold_start`、`n_evicted` 等事件（服务端返回时显示） |
| 健康 | 截图帧龄、连续无效动作计数、推理错误数、接管 / 失焦 / 退避 / 上下文重置的次数与累计时长、最近一条错误（截图 FPS、日志队列深度、指针精确度和 ClipCursor 的状态暂未接入） |

主窗口另有“运行记录”页：最近 2000 步的表格（状态、推理、端到端、服务端、帧龄、token、思考、动作），可按状态筛选、按文本搜索，选中行显示完整的思考、动作和错误。暂停和动作交接的统计在“性能统计”页。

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
[主界面] 选择窗口 → 选择游戏配置/提示词 → 填写 instruction → 开始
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
| 客户区不是 1920×1080 | 启动前拦截并报错；运行中尺寸变化也以错误结束 |

## 11. 分期

| 阶段 | 内容 | 验收 |
|---|---|---|
| P0 | 解决方案骨架与项目引用约束；Core（协议、AgentLoop、continuity、GameController、提示词）；Infrastructure（模型客户端、存储、JSONL）；自写测试 | Core 和 Infrastructure 的测试全部通过，协议解析与原版对拍一致 |
| P1 | Platform：窗口枚举、四种截图、扫描码输入、高精度计时器、指针精确度守护、ClipCursor、人手接管、停止热键、客户区尺寸校验；冒烟工具 `tools/LumineDesk.Smoke` | 单元测试通过；在交互式桌面上用冒烟工具验证截图、指针、相对移动和鼠标范围限制 |
| P2 | 端到端闭环 + 主界面（运行、提示词、设置三页）+ TelemetryHub + 全链路耗时表 | 与原版对同一个服务跑同一个游戏，日志字段兼容、行为一致 |
| P3 | 遮罩窗口 + 运行详情页 + 失焦/接管事件写入 `.events.jsonl` + 切片耗时偏差统计 | 遮罩数据正确，热路径无 Dispatcher 调用 |
| P4 | 人手接管、失焦等待的完整验证；崩溃后还原指针设置；打包（`build/publish.ps1` 与打包工作流已完成） | 第 10 节的事项全部实现 |
