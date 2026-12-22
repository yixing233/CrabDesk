# CrabDesk 设置窗口迁移方案

2026-11-17 · 设计与实施计划

**目标**　分批将 Windows 版 CrabDesk 的设置窗口迁移到 Tauri 2、React + TypeScript、Ant Design 和 Tabler Icons，随后替换 WinUI 应用宿主及其余窗口，最终从应用和安装链中彻底移除 WinUI / Windows App SDK 运行依赖。保留桌面盒子与组件的模糊效果、现有桌面行为、即时生效和配置持久化。

**架构**　现有 C# 宿主管理桌面、托盘、系统集成和配置。Tauri 作为按需启动的独立设置窗口，通过本地命名管道读取设置、调用运行时方法、接收状态更新。先打通常规和外观，再逐页切换入口。

**当前阶段**　里程碑 D 和 E 已完成代码切换。`CrabDesk.Host` 生成 `CrabDesk.exe`，Tauri 提供八个设置页和 AI 工作台。旧 WinUI 项目已移出解决方案，仅供开发对照。其余验收项需独立 Windows 桌面和干净安装环境。

## 1. 现状与迁移边界

| 当前职责 | 现有代码 | 迁移安排 |
| --- | --- | --- |
| 主应用启动、单实例和托盘命令 | [HostCommand.cs](../../../CrabDesk.Host/HostCommand.cs) 使用 `Local\CrabDesk.SingleInstance` 与命名事件 | C# 宿主继续接收托盘、桌面菜单、启动项和命令行请求，新加设置窗口的路由与进程管理 |
| 设置窗口和导航 | [App.tsx](../../../CrabDesk.Settings/src/app/App.tsx) | 使用 Tauri 管理设置导航和 AI 工作台，备份预览保留在备份详情内 |
| 读写设置和触发刷新 | [ICrabDeskService.cs](../../../CrabDesk.WinUI/Services/ICrabDeskService.cs)、[CrabDeskService.cs](../../../CrabDesk.WinUI/Services/CrabDeskService.cs)、[CrabDeskRuntime.cs](../../../CrabDesk.Runtime/CrabDeskRuntime.cs) | 复用运行时方法。按页面定义可序列化的数据和命令，代替对 ViewModel 或 `CrabDeskState` 的进程内引用 |
| 小组件设置 | [WidgetsPage.xaml.cs](../../../CrabDesk.WinUI/Views/WidgetsPage.xaml.cs)、[CrabDeskRuntime.Widgets.cs](../../../CrabDesk.Runtime/CrabDeskRuntime.Widgets.cs) | 把编辑、预览和测试连接拆成独立命令。桌面卡片、组件中心及卡片内编辑保留原生实现 |
| Explorer 接管、盒子渲染、图标、全局热键、文件操作 | [CrabDesk.Runtime](../../../CrabDesk.Runtime)、[CrabDesk.Native](../../../CrabDesk.Native) | 继续由 C# 运行时执行。新设置页使用相同的操作结果和状态 |
| 原生独立窗口、桌面确认、亚克力工厂 | [FloatingFileShelves.cs](../../../CrabDesk.Runtime/FloatingFileShelves.cs)、[TodoDatesPopup.cs](../../../CrabDesk.Runtime/TodoDatesPopup.cs)、[WeatherDetailsPopup.cs](../../../CrabDesk.Runtime/WeatherDetailsPopup.cs) | 运行时管理浮动中转站、桌面确认框、待办日期、天气详情和位置管理，并使用 Native 模块的模糊工厂。 |
| 配置、备份和凭据 | [JsonLayoutStore.cs](../../../CrabDesk.Core/JsonLayoutStore.cs)、[JsonBackupService.cs](../../../CrabDesk.Core/JsonBackupService.cs)、[AiApiKeyStore.cs](../../../CrabDesk.Runtime/AiApiKeyStore.cs) | 继续使用现有目录、格式、迁移和 DPAPI。设置窗口通过调用运行时修改数据 |

首个端到端切片覆盖「常规」和「外观」，其中图标样式切换作为验收项。待办日期、天气详情、浮动中转站和桌面文件确认已在里程碑 D 中迁入运行时。彻底移除 WinUI 还须通过里程碑 E 的依赖和安装验证。

### 最终边界

- `CrabDesk.Core`、`CrabDesk.Native` 和现有桌面运行时继续承担业务、Windows 系统集成、桌面渲染与数据持久化；不重写 Explorer 接管或文件操作。
- `.NET Desktop Runtime`、WinForms、现有 WPF 文本输入和 Windows 自带的 `Windows.UI.Composition` 不属于本次删除目标。`Windows.UI.Composition` 与 `Microsoft.UI.*` / Windows App SDK 必须区分，不能仅凭命名移除桌面合成能力。
- 现有 `CrabDeskRuntime` 接收 `Action<Action>` 和模糊工厂委托，未来宿主沿用这些接入边界。桌面合成已直接使用系统 `Windows.UI.Composition`，`CrabDesk.Runtime` 不含任何 Windows App SDK 包引用。
- `Microsoft.Graphics.Win2D 1.4.0` 依赖 `Microsoft.WindowsAppSDK.WinUI`。产品现由 [AcrylicBlurFactory.cs](../../../CrabDesk.Native/AcrylicBlurFactory.cs) 直接向系统合成器提供 Direct2D 高斯模糊描述。强度 0–50 通过系统 `HostBackdropBrush` 过渡，超过 50 时按 DPI 增加模糊半径。Win2D 仅用于[可选对照工具](../../../tools/AcrylicSmokeTest/README.md)。
- 桌面盒子、桌面组件及组件中心现有的 Acrylic / 背景模糊是迁移的硬性保留能力。以当前已支持的系统和同一份配置为基准，保留实际背景模糊、圆角裁切与前景清晰度，以及盒子模糊强度、组件独立模糊强度、背景色、不透明度和“跟随盒子外观”的设置语义。
- 效果工厂或宿主替换前后，使用同一背景与配置比较渲染结果；模糊效果验证通过是切换实现和移除原依赖的前置条件。
- 暂时保留的 WinUI 回退仅用于迁移阶段，最终发行包不携带 WinUI 回退程序或资源。
- 最终安装和升级不检测、不下载、不要求 Windows App Runtime，也不卸载用户机器上供其他应用使用的该运行库。

## 2. 进程与代码结构

```mermaid
flowchart LR
    Entry["托盘 / 桌面菜单 / 命令行"] --> Host["现有 C# 宿主"]
    Host --> Router["设置窗口路由与进程管理"]
    Router --> Web["Tauri 设置窗口"]
    Web --> React["React · Ant Design · Tabler Icons"]
    React <-->|"invoke / 事件"| Rust["Tauri Rust 命令"]
    Rust <-->|"Windows 本地命名管道"| Bridge["C# 设置命令服务"]
    Bridge --> Runtime["CrabDeskRuntime · UI Dispatcher"]
    Runtime --> Desktop["桌面、盒子、组件中心"]
    Runtime --> Store["配置、备份、DPAPI"]
```

建议把前端放在新的 `CrabDesk.Settings/`，保持现有项目及安装位置。新增部分按以下职责划分。

| 路径 | 职责 |
| --- | --- |
| `CrabDesk.Settings/src/app/` | 设置窗口布局、路由、主题、应用级状态提示 |
| `CrabDesk.Settings/src/pages/` | 按常规、外观、小组件等功能组织页面及局部状态 |
| `CrabDesk.Settings/src/ipc/tauri.ts` | 类型化的 Tauri 调用和事件订阅 |
| `CrabDesk.Settings/src-tauri/src/pipe.rs`、`main.rs` | 管道连接、帧读写、响应匹配，将 C# 事件转发给前端 |
| `CrabDesk.Settings/src-tauri/capabilities/default.json` | 设置窗口使用的权限声明 |
| `CrabDesk.Core/SettingsProtocol/SettingsPipeServer.cs` | 管道服务、连接取消与请求校验 |
| `CrabDesk.Core/SettingsProtocol/SettingsCommandHandler.cs` | 与 UI 无关的命令校验、设置快照和修订号，通过注入委托接入运行时 |
| `CrabDesk.Runtime/SettingsHost/SettingsRuntimeBridge.cs` | 将协议调用调度到 UI 线程，提供运行时读写委托，接入 `Changed` 和连接订阅 |
| `CrabDesk.Runtime/SettingsHost/SettingsWindowLauncher.cs` | 路由、子进程启动、显示与激活、失败通知 |
| `CrabDesk.Runtime/SettingsHost/SettingsMaintenance.cs`、`SettingsOperation.cs` | 备份列表、恢复与迁移、更新、诊断和操作生命周期 |
| `CrabDesk.Runtime/SettingsHost/SettingsOrganization*.cs` | 规则编辑和预览校验、AI 设置、分类与人工复核、应用和撤销 |
| `CrabDesk.Settings/contract/v1/` | 共享 JSON 协议样例，包括正常响应、错误、状态更新和非法输入 |

宿主适配先放在当前 WinUI 项目里，复用已有的 Dispatcher 和设置服务。帧解码、字段校验、DTO 和命令处理放进 `CrabDesk.Core/SettingsProtocol/`，由 `CrabDesk.Tests` 覆盖；进程激活、窗口句柄和 Dispatcher 集成由 WinUI 测试及实机验证覆盖。后续换宿主时只迁移调度和生命周期适配，不重写协议。

## 3. 打开、关闭与回退

1. C# 在初始化运行时后建立管道。继续通过 `ShowSettingsRequested` 和既有命名事件接收托盘、菜单、`--show-settings`、`--show-widgets` 和重复启动请求。第一次启动时，进入设置的路径也走同一个路由分流点。
2. 宿主根据 `SettingsCommandHandler.Routes` 选择前端。`general`、`appearance`、`widgets`、`boxes`、`hotkeys`、`organization`、`backup`、`about` 和 `ai` 走 Tauri。`diagnostics` 映射到 `about`，`--ai-organize` 打开 `ai`。旧入口中的页签和小组件 ID 映射为明确的路由参数，不能解析时回到该功能首页。
3. 首次打开已迁移页面时，宿主启动一个设置进程并等待握手。握手完成后发送 `navigate`，由 Rust 显示窗口、申请激活并把目标路由转给 React。重复打开时复用存活的窗口和进程，启动期间的多次路由请求保留最后一次。以 Windows 实际前台策略验证从托盘打开、重复打开和最小化恢复。
4. 用户关闭设置窗口时，只结束设置进程，由宿主释放连接。托盘、桌面和配置保存继续工作。宿主退出或更新前通知设置进程退出并等待短时间回收，升级程序按原有流程替换文件。
5. 设置进程缺失、启动失败、握手超时或协议不匹配时，宿主记录简短原因并提示重试。新宿主将 `--legacy-settings` 作为打开 Tauri 设置的兼容参数。对照旧界面需另行构建旧宿主并使用隔离配置。

路由加入统一映射表后，托盘单击开启组件中心的现有行为仍由运行时决定，托盘里的「设置」以及桌面菜单的「外观」「小组件」再按映射打开对应设置页。

## 4. IPC 与状态同步

只使用本机命名管道。每次宿主启动生成新的管道名，通过子进程环境变量 `CRABDESK_SETTINGS_PIPE` 传递。服务端使用 `PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly`。Windows 下该选项同时校验用户和提升权限级别，因此安装结束后启动宿主和设置窗口应使用同一普通用户令牌。宿主将窗口就绪和显示回执中的 PID 与启动的设置进程匹配。 [Microsoft 命名管道选项](https://learn.microsoft.com/dotnet/api/system.io.pipes.pipeoptions)

v1 使用 UTF-8 JSON，每帧为 4 字节小端长度加正文，单帧限制 1 MiB。先校验长度再分配缓冲区。返回值带原请求 ID，事件独立发送。管道读写在线程池执行，读取运行时状态、校验后执行同步设置修改、构造修订号及快照由同一 Dispatcher 串行完成。长操作可通过进度事件更新页面，文件列表或日志量较大时分页。

| 消息 | 方向 | 约定 |
| --- | --- | --- |
| `hello` | 设置 → 宿主 | 协商协议版本，返回 `sessionId` 和可用路由；版本不兼容时结束连接并触发回退 |
| `settings.get` | 设置 → 宿主 | 返回当前设置快照和 `revision`，状态订阅由独立事件管道建立 |
| `window.ready`、`window.presented` | 设置 → 宿主 | 初始订阅和快照就绪后请求导航，窗口可见且已恢复后按 `requestId` 和页面回执 |
| `window.openLegacy` | 设置 → 宿主 | 打开指定的未迁移页面 |
| `appearance.setIconSkinStyle` | 设置 → 宿主 | 验证风格值及 `expectedRevision`，调用 `SetIconSkinStyle`，返回权威值和修订号 |
| `settings.changed` | 宿主 → 设置 | 发送可订阅设置的最新快照。设置快照真正变化时才增加 `revision` |
| `navigate`、`shutdown` | 宿主 → 设置 | 路由跳转、显示或关闭窗口 |

第一批消息示例。字段采用 camelCase，外部枚举值使用显式字符串；C# 使用 DTO 和转换器映射到内部模型。

```jsonl
{"type":"request","id":"1","method":"hello","params":{"protocolVersions":[1]}}
{"type":"response","id":"1","result":{"protocolVersion":1,"sessionId":"session-example","routes":["general","appearance"]}}
{"type":"request","id":"2","method":"settings.get","params":{}}
{"type":"response","id":"2","result":{"revision":14,"general":{"themeMode":"system","launchToTray":true},"appearance":{"iconSkinEnabled":true,"iconSkinStyle":"flat","showShortcutArrow":true}}}
{"type":"request","id":"3","method":"appearance.setIconSkinStyle","params":{"style":"gradient","expectedRevision":14}}
{"type":"response","id":"3","result":{"revision":15,"iconSkinStyle":"gradient"}}
{"type":"event","event":"settings.changed","data":{"revision":15,"general":{"themeMode":"system","launchToTray":true},"appearance":{"iconSkinEnabled":true,"iconSkinStyle":"gradient","showShortcutArrow":true}}}
{"type":"response","id":"4","error":{"code":"revisionConflict","message":"设置已更新，请重新读取后再修改。","revision":15}}
```

- 前端先安装事件监听，再请求快照，在同一会话内忽略低于已应用修订号的数据。宿主重启生成新的 `sessionId`，前端丢弃旧会话缓存。
- 拖动滑块或输入文字时保留本地草稿，在提交或短暂防抖结束后发送更新。选择主题、图标风格等离散操作直接提交。请求在途时按控件合并最后一次值，旧响应不覆盖较新的草稿。
- 运行时使用现有保存调度。命令成功表示设置已在内存中应用并开始刷新，文件写入完成与否依现有持久化流程。退出时沿用正常保存；验收中覆盖改完即退出、重启后读回的场景。
- 断连时暂停提交，重新握手和获取快照。配置发生冲突时刷新并让用户确认当前值。整理、恢复备份和文件操作等有副作用的请求超时后，先查任务状态，避免自动重放。
- Rust 暴露命名明确的 Tauri 命令和数据结构，前端调用 `get_settings`、`set_icon_skin_style` 等命令。Capability 仅绑定设置窗口和实际使用的权限，生产构建加载随包分发的静态文件。通过既有 C# 服务打开外链、目录和安装器。 [Tauri 命令](https://v2.tauri.app/develop/calling-rust/) · [Tauri Capabilities](https://v2.tauri.app/security/capabilities/)
- AI 密钥只在用户提交替换值时传入。API 只返回凭据是否已配置等状态，保留 C# 的 DPAPI 存储。连接诊断记录请求类别和结果，避免把请求参数、磁盘路径列表、任务正文或密钥写到日志。

## 5. 页面与交互

设置窗口使用 Ant Design 的导航、表单、表格、分组、状态和确认控件。按系统、浅色、深色三种模式配置 `ConfigProvider`，中文日期和组件文案随应用语言配置。Tabler Icons 使用具名导入，导航、工具按钮和空状态沿用现有图标语义。图标按钮提供无障碍名称；开关和表单支持 Tab、Space、Enter，模态对话框关闭后焦点返回原入口。 [Ant Design 主题](https://ant.design/docs/react/customize-theme/) · [Tabler React](https://docs.tabler.io/icons/libraries/react)

| 功能 | 迁移内容 | 首要验收 |
| --- | --- | --- |
| 常规与外观 | 启动、隐藏文件和系统图标、动画、主题、盒子外观、图标套皮和箭头 | 从托盘打开新页，切换「柔光渐变」后桌面和盒子立即更新，重启后仍选中该风格 |
| 小组件 | 搜索和筛选、添加、尺寸与材质、显示器、桌面/组件中心迁移、组件特有设置 | 保留便签和待办内容，拖拽顺序和现有日期设置随原生组件继续工作。托盘或桌面菜单能跳到指定组件 |
| 桌面盒子与映射文件夹 | 创建、重命名、外观与视图、映射目录、只读和排序 | 文件夹由适当的原生文件选择器选择，错误路径有明确反馈，文件操作结果由运行时返回 |
| 快捷键 | 绑定、禁用、冲突反馈 | UI 显示实际注册结果，冲突时保留可恢复状态，重复录入未导致双重绑定 |
| 规则与智能整理 | 规则排序、预览、确认应用和撤销，AI 配置、测试连接、进度与取消 | 使用项目 ID 和预览版本提交；过期预览会重新生成，操作结果与桌面变化一致 |
| 备份和关于 | 计划备份、导入导出、迁移、版本和更新、桌面响应诊断 | 备份可用当前版本恢复；导入、重置、更新仍由原有操作入口校验并执行；诊断分区已并入关于页，旧 `#diagnostics` 链接重定向到 `#about` |

布局以左侧功能导航、右侧设置内容为主。采用 Windows 原生标题栏完成第一批迁移，窄窗口收起导航，并支持正常的键盘与窗口控制。以 100%、125%、150% 和双屏混合 DPI 检查字号、控件裁切、弹层定位和标题栏点击区。图标与设置预览优先复用运行时实际输出，保证 Steam 快捷方式及两套图标风格的页面预览与桌面结果一致。

「常规 · 应用外观」中的**窗口材质（云母／亚克力）已从新界面移除**：Tauri 窗口不再由 Windows App SDK 提供 Fluent 背景，`tauri::WindowEffectsConfig` 的 Mica 只在 Windows 11 22H2（22621+）生效，Windows 10 上会被静默忽略，Acrylic 还需要窗口透明并调用未文档化的 `SetWindowCompositionAttribute`。因此该项在没有平台检测和 Rust 侧实现之前不给用户可见开关。若后续恢复，按 `DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE)` + `SetWindowCompositionAttribute` 在 Rust 侧实现，并在能力查询里回传结果后按平台显示，配置字段 `general.windowBackdrop` 暂时保留不消费。

## 6. 实施顺序

### 里程碑 A0 · 独立协议基础

这批先固定 C# 与新设置程序之间的契约，不改变当前应用入口、不启动新设置进程、不修改用户配置。协议与命令处理不引用 WinUI 的 ViewModel、XAML 类型或 DispatcherQueue；宿主在下一批负责将调用调度到现有 UI 线程。

| 文件 | 本批职责 |
| --- | --- |
| `CrabDesk.Core/SettingsProtocol/SettingsMessages.cs` | 请求、响应、错误、握手及首个设置快照 DTO，显式 camelCase JSON 字段 |
| `CrabDesk.Core/SettingsProtocol/SettingsFrameCodec.cs` | Stream 上的 4 字节小端长度帧，1 MiB 上限，取消和截断处理 |
| `CrabDesk.Core/SettingsProtocol/SettingsCommandHandler.cs` | `hello`、`settings.get`、`appearance.setIconSkinStyle` 的参数校验、快照与修订号；通过注入委托读取设置和调用现有 setter |
| `CrabDesk.Tests/SettingsProtocolTests.cs` | JSON 契约、握手、非法输入、修订冲突、重复设值、旧入口修改后的快照更新 |
| `CrabDesk.Tests/SettingsFrameCodecTests.cs` | 分段读取、连续帧、长度边界、干净断连、截断、取消 |

- [x] 先写协议和帧测试，运行筛选测试确认因缺少实现失败。
- [x] 实现帧编解码；零长度和超限帧在分配正文缓冲区前拒绝，帧间 EOF 与半帧 EOF 使用不同结果。
- [x] 实现首个命令处理切片；非法枚举、缺少字段和过期修订号不调用 setter，成功响应回传当前权威值。
- [x] 设置修订号只随首批快照字段变化增加；无关运行时变化和重复设置同一风格不增加修订号。替换整个配置对象后仍读取最新设置，不持有旧 `AppSettings` 引用。
- [x] 测试通过后构建解决方案并运行 `CrabDesk.Tests`；命令处理器的线程约定写清楚，由宿主串行调用。

本批验收命令：

```powershell
dotnet test CrabDesk.Tests/CrabDesk.Tests.csproj -c Release --filter "FullyQualifiedName~SettingsProtocolTests|FullyQualifiedName~SettingsFrameCodecTests"
.\build\build-settings.ps1 -Test
dotnet build CrabDesk.sln -c Release
dotnet test CrabDesk.Tests/CrabDesk.Tests.csproj -c Release --no-build
```

进入 A 的门槛：上述测试与构建通过，协议代码无需加载 WinUI 即可运行，原设置页、桌面和安装流程保持原样。真实桌面测试沿用开发注意事项，不能在日常实例运行时执行。

### 里程碑 A · 管道和常规/外观切片

- [x] 建立 `CrabDesk.Settings/` 前端工程（Vite + React + TypeScript + Ant Design + Tabler Icons），八页界面全部完成：常规、外观、小组件、桌面盒子、快捷键、整理规则（含预览、应用、撤销与 AI 分类配置）、备份与恢复、关于（含桌面响应诊断分区）；含中文主题、hash 路由、浮层滚动条，以及可在浏览器直接预览的类型化命令层与 mock。`npm run typecheck`、`npm test`、`npm run build` 通过。
- [ ] 补齐 React 页面交互测试。已有 24 项前端测试，覆盖状态合并、事件订阅、连续提交、冲突回读和会话切换。
- [x] AI 整理按原版逻辑做成独立工作台（`#ai`）：左侧桌面图标网格（选择/搜索/分类角标/手动改标签），右侧对话式智能体轨迹（过程轨迹、结果分组、指标、JSON），底部运行/终止/确认应用。整理规则页保留入口卡片。
- [x] 联网辅助改为多供应商：内置 Tavily、Brave Search、Serper、Bing Web Search、Exa、SearXNG（自建），各供应商独立保存密钥；SearXNG 使用自填 https 实例地址。AI 设置面板提供开关、供应商选择、密钥与提示链接。
- [x] 补齐 `src-tauri` 外壳与 `Cargo.lock`，实现命名管道客户端（帧读写、请求匹配、事件转发）。Tauri 2.12 工程位于 `CrabDesk.Settings/src-tauri`。宿主默认随机生成管道名，独立调试时可为双方指定相同的 `CRABDESK_SETTINGS_PIPE`。
- [x] 宿主侧管道服务由 `CrabDesk.Core/SettingsProtocol/SettingsPipeServer.cs` 提供。请求和事件使用独立的当前用户管道，事件连接建立后发送初始快照，空闲时也能检测断开。
- [x] 扩展常规和外观五个分区的快照与补丁，接入字体、亚克力支持、桌面连接状态、暂停、恢复、重连及外观重置。保留初版图标样式命令和快照字段。
- [x] `CrabDesk.Runtime/SettingsHost/SettingsRuntimeBridge.cs` 将请求调度到 UI 线程，合并运行时变更通知。`CrabDesk.Runtime/SettingsRuntime.cs` 复用现有 setter。React 先订阅再取快照，连续修改按序提交，冲突时回读宿主。
- [x] 隔离验证 Rust 客户端与 C# 管道服务、运行时和 `JsonLayoutStore` 的交互。六个分区的写入与推送、过期修订号拒绝、退出后配置读回通过。验证使用临时配置和独立管道，桌面接管与窗口入口另行验收。
- [x] 删除 `src/ipc/factory.ts` 中混合宿主与本地预览数据的逻辑。仅浏览器使用 mock，Tauri 根据 `hello.routes` 将待迁移页交给 WinUI。
- [x] 启动、二次启动、托盘和桌面菜单统一通过 `SettingsWindowLauncher` 按页分流。支持 `--show-settings appearance` 和 `--legacy-settings`。使用独立管道和真实设置进程验证窗口复用、最小化恢复、关闭重开、宿主退出、断线、握手拒绝和显示超时回退。构建顺序与测试命令见 [设置窗口说明](../../../CrabDesk.Settings/README.md)。
- [ ] 在独立 Windows 桌面实测首次启动、已有实例转发、托盘与桌面菜单的目标页、前台焦点和失败重试。
- [ ] 补齐两页其余开关、主题、颜色和数值。拿一份旧配置验证启用图标套皮、设置快捷方式箭头、切换图标样式以及重启后的读回。检查现有桌面接管、日期弹层和窗口焦点。

### 里程碑 B · 常用管理页

- [x] 小组件与桌面盒子接入 `SettingsWorkspace`。按 ID 调用运行时方法，增量更新位置、尺寸和单条待办。组件中心及亚克力外观接入修订号校验。指定组件导航、待办日期和天气城市管理接入原生入口。
- [x] 隔离测试覆盖新建与改名、映射切换、只读与分类页签、删除后保留文件、模拟不同 DPI 的显示器、组件中心迁移、并发待办和日期持久化。真实 Tauri 窗口在独立管道中加载两页并复用同一进程。
- [ ] 在独立桌面验收混合 DPI、系统目录选择器、原生日期与天气弹层、卡片实时效果及各组件专属编辑项。检查组件预览和桌面渲染的一致性。
- [x] 迁移快捷键、备份与恢复、关于和桌面响应诊断。更新下载、恢复、迁移和诊断支持操作 ID、进度、取消和完成状态。应用布局前创建安全备份，开始应用后停止接受取消。
- [x] 隔离测试覆盖快捷键绑定与模拟注册结果、备份文件保存和读回、过期文件拒绝删除、取消边界、预览版安装确认和校验失败。真实 Tauri 窗口在独立管道中切换七页并请求备份列表及关于信息。
- [ ] 在独立 Windows 桌面验证真实快捷键冲突、文件选择、导入导出、备份恢复与迁移、重置、诊断和更新安装启动。核对取消后桌面和配置是否保持一致。

### 里程碑 C · 整理与正式切换

- [x] 规则与 AI 整理接入宿主。确认规则时检查预览 ID、工作区版本、规则和匹配结果。AI 预览由宿主持有，手动改标签会更新预览 ID，应用时再次检查勾选范围。撤销复用运行时记录。
- [x] 在隔离配置和模拟模型中验证规则排序、过期预览、分类取消、失败后重试、会话内历史保留、手动调整、最终勾选范围、应用及撤销。独立管道测试覆盖真实 Tauri 工作台的导航和同进程复用。
- [ ] 在独立 Windows 环境验收真实模型连接、联网辅助、图标加载及桌面应用和撤销结果。旧宿主源码保留作对照。
- [ ] 在独立环境验证安装、升级、托盘、混合 DPI 和降级。确认各入口和独立原生窗口的行为。

### 里程碑 D · 宿主、渲染工厂与独立窗口

此阶段按下列顺序分别交付可运行的批次，不同时重写桌面表面和应用入口。

- [x] 将模糊工厂移入 `CrabDesk.Native`，保留注入方式和参数，移除产品的 Win2D 依赖。在同一合成背景下，盒子、便签、组件中心的 12 组新旧截图逐像素一致。待办和歌词弹层的模糊开关对比通过。已模拟 100% 和 150% 两屏之间的往返移动、缩放、圆角和画刷复用。真实桌面拖动、异构显示器和重启验收仍列入最终验证。
- [x] 桌面确认请求改用 [DesktopConfirmationDialog](../../../CrabDesk.Runtime/DesktopConfirmationDialog.cs)。运行时预热并复用窗口，WinUI 项目排除旧 `DesktopConfirmWindow` 的 XAML 与代码。独立窗口测试覆盖取消焦点、Enter / Escape、确认、关闭重开、请求替换、所属窗口销毁和退出清理。工作区居中按 125% 和 150% DPI 测算，真实 Explorer 子窗口仍待验证。
- [x] 用运行时的 [TodoDatesPopup](../../../CrabDesk.Runtime/TodoDatesPopup.cs) 替换 `TodoDatesWindow`。桌面和组件中心按可见按钮定位，设置入口按组件所在显示器定位。保存时沿用 `SetWidgetTaskDates`，保留独立可空的起止日期。隔离窗口测试覆盖草稿、无效日期、清除、焦点、Escape、置顶和销毁，另有负坐标及缩放测试。真实跨屏和 Explorer 桌面仍待验收。
- [x] 用 [WeatherDetailsPopup](../../../CrabDesk.Runtime/WeatherDetailsPopup.cs) 和 [WeatherLocationsPopup](../../../CrabDesk.Runtime/WeatherLocationsPopup.cs) 替换 WinUI 天气窗口。详情页和设置入口共用位置管理，沿用天气服务、分城市缓存与定位授权流程。隔离测试使用模拟天气响应和坐标，覆盖图表滚动、预警展开、城市切换、焦点、Escape 和取消请求。真实系统授权、联网和混合 DPI 屏幕仍待验收。
- [x] 将 [FileShelfWindow](../../../CrabDesk.Runtime/FileShelfWindow.cs) 和 [浮窗管理](../../../CrabDesk.Runtime/FloatingFileShelves.cs) 迁入运行时。桌面卡片与浮窗共用复制拖出逻辑，保留引用和副本模式。隔离窗口测试覆盖 OLE 拖入回调、多选拖出数据、删除确认、键盘焦点、模拟 150% DPI 定位、贴边收展、关闭重开和退出清理。真实 Explorer 双向拖放与混合 DPI 跨屏移动仍待验收。
- [x] [AI 工作台](../../../CrabDesk.Settings/src/pages/AiOrganizationPage.tsx) 与 [备份快照](../../../CrabDesk.Settings/src/components/BackupViewer.tsx) 由 Tauri 提供。快照支持真实 PNG、布局回退、缩放和拖动，生产宿主不再构造旧窗口。
- [x] [新宿主](../../../CrabDesk.Host/Program.cs) 使用 STA 消息循环调度运行时。单实例、启动参数、退出命令与子进程复用已在隔离事件和真实设置窗口中验证。
- [ ] 在新宿主下验证托盘、桌面菜单、启动参数、重复启动、Explorer 恢复、组件中心与所有独立窗口；关闭设置程序不影响宿主。正常退出保存配置并还原桌面，继续禁止强杀接管桌面的进程。
- [x] 将运行时测试与 WinUI 展示测试分离，给运行时测试直接引用 `CrabDesk.Runtime` 的入口；同步 `InternalsVisibleTo`，避免运行时回归测试继续依赖 WinUI 测试宿主。

进入 E 的门槛：新宿主可在不启动任何 WinUI 程序的情况下完成上述工作流，设置与桌面仍使用现有配置格式，旧宿主只作为开发阶段对照。

### 里程碑 E · 依赖、发布和安装闭环

- [x] 从解决方案和生产依赖图移除 WinUI 项目、`Microsoft.WindowsAppSDK.*`、依赖该运行库的 Win2D 版本及旧 XAML/PRI 产物。保留已经证明无需 Windows App SDK 的系统 API；核对直接依赖和传递依赖。
- [x] 更新 [publish.ps1](../../../build/publish.ps1)、[publish-bootstrapper.ps1](../../../build/publish-bootstrapper.ps1) 和安装脚本，切换主程序及资源路径；替换对 `.pri`、Windows App Runtime 包版本和旧程序输出的强制断言。
- [x] 更新 [setup-dependencies.json](../../../installer/setup-dependencies.json)、Bootstrapper 的依赖列表、检测逻辑与对应测试，移除 Windows App Runtime 安装步骤；保留 `.NET Desktop Runtime` 和仍实际需要的组件，纳入设置程序需要的 WebView2 检测。
- [x] 同步 CI、签名、升级启动、快捷方式及 `build/verify-*` 的程序路径和验证对象。升级时清理旧应用目录中残留的 WinUI 私有产物，不影响用户配置和其他应用的共享运行库。
- [ ] 在没有 Windows App Runtime 的干净 Windows 10 / 11 环境安装最终发行包；验证桌面、托盘、设置、毛玻璃、独立窗口、备份恢复、升级和正常卸载。

最终验收必须同时满足：

1. 生产主程序、设置程序及其传递依赖无需 `Microsoft.UI.Xaml` 或 Windows App SDK 运行库，发行包不携带旧 WinUI 程序、XBF 或应用 PRI 资源。
2. 安装器不检测、不下载 Windows App Runtime；未安装该运行库的机器能够运行全部已交付功能。
3. 现有用户配置、备份和凭据可继续使用，设置即时更新桌面且重启后保留。
4. 桌面接管与恢复、单实例、后台启动、托盘、独立窗口和更新安装通过验证。
5. 在当前已支持模糊的环境中，桌面盒子与组件保持现有 Acrylic / 背景模糊效果；模糊强度、不透明度及组件跟随/独立配置即时生效，重启后保持，移动、缩放和跨屏时圆角与前景渲染正确。

## 7. 构建、安装与回退验证

沿用现有 [发布流程](../../RELEASING.md)、[publish.ps1](../../../build/publish.ps1)、[Inno Setup](../../../installer/CrabDesk.iss) 和 [在线安装器](../../../CrabDesk.Bootstrapper)。把 Tauri 产物作为同一个 win-x64 负载中的设置程序安装，例如 `{app}\settings\CrabDesk.Settings.exe`。安装快捷方式、开机启动和更新入口继续指向现有主程序，设置进程由宿主按需启动。

安装器检测 .NET Desktop Runtime、VC++ 和 WebView2，在线补齐缺失依赖。缺少 WebView2 且离线时需先手动安装 [WebView2 Runtime](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)。发布时同时检查主程序、设置程序、Payload 和 Setup 的签名。

现有 C# 构建与测试可直接执行。桌面窗口相关的测试在登录的 Windows 会话内运行，保留当前 CI 对无桌面环境的分工。

```powershell
dotnet build CrabDesk.sln -c Release
dotnet test CrabDesk.Tests -c Release --no-build
dotnet test CrabDesk.Bootstrapper.Tests -c Release --no-build
dotnet test CrabDesk.Runtime.Tests -c Release --no-build -v minimal
```

单独验证设置程序时，在 `CrabDesk.Settings` 目录内执行以下命令。

```powershell
npm ci
npm run typecheck
npm test
npm run build
cargo build --manifest-path src-tauri/Cargo.toml --release --locked
```

| 验证 | 可观察结果 |
| --- | --- |
| 协议和权限 | 正确版本成功连接；错误版本、长度超限、无效风格和其他用户连接得到明确结果；错误请求不修改设置 |
| 激活和恢复 | 托盘、命令行、桌面菜单打开目标页；重复点击只显示一个设置窗口；关闭窗口后托盘和桌面继续响应；断开连接时可回到旧页 |
| 即时刷新和持久化 | 修改主题、图标风格和箭头开关立即更新桌面与盒子；快速切换后最终状态正确；正常退出重启后读取到最后设置 |
| 模糊效果保留 | 在相同背景和配置下对比桌面盒子、桌面组件及组件中心；检查模糊强度 0 / 50 / 100、背景不透明度、组件跟随与独立设置，以及移动、缩放、混合 DPI 和重启后的效果 |
| 升级和回退 | 使用隔离测试配置从现行版本升级，核对组件、盒子、规则、备份及密钥状态；降级到旧宿主后核对隔离配置的可读性 |
| 视觉和输入 | 浅色与深色、窄窗口、混合 DPI、键盘导航、焦点返回及中文输入通过；控件不会被设置窗口或组件中心遮挡 |

图标切换验收使用包含桌面图标和盒子内快捷方式的测试布局。打开「启用图标套皮」，依次切换「macOS 扁平 → 柔光渐变 → macOS 扁平 → 柔光渐变」，检查两处都停在最后一次选择并保留 Steam 图标原图。退出和重开 CrabDesk，核对设置页下拉选项、渲染结果和旧配置中的其他外观字段。随后在单独构建的旧宿主中切回扁平，重新打开 Tauri 页面，确认读到同一份设置。

同一轮验证中分别模拟设置进程被关闭、管道握手失败和 WebView2 不可用。记录失败重试是否生效、宿主是否仍只有一个运行实例，以及再次打开设置后能否读到最新快照。设置页涉及删除盒子、恢复备份和整理应用的批次，需要通过其独立验收后才切换该路由。

开发和验证用隔离配置目录，避免覆盖日常桌面布局。现有 `CRABDESK_DATA_DIR` 可用于指定目录；验证时先退出同一登录会话内的 CrabDesk 实例，因为该变量与单实例互斥量相互独立。回退验证使用单独构建的旧宿主和隔离的配置副本。
