# CrabDesk.Settings

CrabDesk 的新设置窗口：Tauri 2 + React + TypeScript + Ant Design + Tabler Icons。

## 当前状态

启动、二次启动、托盘和桌面菜单通过 C# 宿主打开设置。十个设置页和 AI 整理工作台已接入 Tauri。`CrabDesk.Host` 使用 WinForms 消息循环管理桌面运行时。浏览器中可预览全部 React 页面。

- 「桌面图标」(`desktop-icons`) 管理桌面与盒子共用的底板、箭头和高亮，以及桌面专用的名称字体。
- 「盒子外观」沿用 `appearance` 入口，分为外观、标题栏、内容布局和交互。对单个盒子的调整仍在「桌面盒子」中进行。
- 「文件中转站」(`file-shelf`) 通过现有的 `widgets.*` 接口管理全局悬浮窗，只有首次开启时才创建实例。

原「诊断」页已并入 **关于**：桌面响应测量、结论、指标与第三方 Shell 扩展列表都在「关于 → 桌面响应诊断」分区里，旧链接 `#diagnostics` 会重定向到 `#about`。

另有独立工作台 **AI 整理**（`#ai`），从「整理规则 → AI 整理 → 打开 AI 整理」进入：
左侧为桌面图标网格（选择 / 搜索 / 分类角标），右侧为 AI 对话轨迹与结果分组。

宿主命令行支持 `--show-settings [page]`。省略页面时打开常规，页面可选 `general`、`hotkeys`、`desktop-icons`、`appearance`、`widgets`、`boxes`、`organization`、`file-shelf`、`backup`、`about` 和 `ai`。`diagnostics` 指向关于，`--show-widgets` 打开小组件，`--ai-organize` 打开 AI 工作台。已有宿主会接收同一组命令。新宿主兼容 `--legacy-settings` 参数并转到 Tauri。设置程序缺失、启动失败、协议不兼容或超时会提示重试。旧 WinUI 宿主仅供源码对照。

| 模式 | 行为 |
| --- | --- |
| 浏览器（`npm run dev`） | 使用 `src/ipc/mock.ts` 的内存实现，页面和交互可完整预览 |
| Tauri 窗口（`src-tauri`） | 设置快照、桌面状态、快捷键注册结果与管理操作均来自 C# 宿主。导航按 `hello.routes` 分流 |

## 宿主管道

- 宿主每次启动生成请求管道短名 `CrabDesk.Settings.v1.<guid>`，事件管道追加 `.events`。两者均使用 4 字节小端长度加 UTF-8 JSON。
- 宿主为子进程设置 `CRABDESK_SETTINGS_PIPE` 和 `CRABDESK_SETTINGS_MANAGED=1`。前端订阅事件、读完初始状态后发送 `window.ready`。宿主通过 `navigate` 发送最新目标页，窗口完成渲染和恢复后发送 `window.presented`。首次等待 10 秒，复用时等待 3 秒。
- 关闭窗口后下次打开会重新启动设置进程。收到 `shutdown` 或事件管道断开时，受宿主管理的窗口自行退出。
- `CrabDesk.Runtime/SettingsHost/SettingsRuntimeBridge.cs` 将请求调度到 UI 线程，在订阅建立时发送初始状态，再按运行时变化推送。两条管道均使用 `CurrentUserOnly`。
- `CrabDesk.Core/SettingsProtocol/SettingsPatch.cs` 校验分区补丁，`CrabDesk.Runtime/SettingsRuntime.cs` 调用已有运行时方法。常规、外观、组件外观、快捷键、备份计划和启动更新偏好共用快照修订号，旧版 `appearance.setIconSkinStyle` 仍可用。
- `CrabDesk.Runtime/SettingsHost/SettingsMaintenance.cs` 处理备份、诊断、更新与重置。备份列表按 1 MiB 帧上限分页，预览按需分块读取同目录下的配套 PNG，无法读取时显示布局。恢复或删除列表记录前，宿主会重新核对目录和文件修改时间。
- 恢复、迁移、下载和诊断返回操作 ID。`src/ipc/operations.ts` 用 `operation.status` 读取进度，用 `operation.cancel` 请求取消。开始应用布局后停止接受取消。安装更新仅接受已验证的下载任务 ID，签名不受信任的预览版需要额外确认。
- `CrabDesk.Runtime/SettingsWorkspace*.cs` 处理 `widgets.*` 和 `boxes.*` 请求。页面收到 `workspace.changed` 后合并刷新。待办按 ID 修改，日期选择和天气城市管理使用原生窗口。桌面菜单的 `widgetId` 随导航请求传递。
- `CrabDesk.Runtime/SettingsHost/SettingsOrganization*.cs` 处理规则与 AI 整理。规则确认时复核预览 ID、工作区版本、规则和匹配结果。AI 分类时传入工作区版本和所选项目 ID，手动调整标签会更新预览 ID。应用时宿主只处理预览范围内最终勾选且有标签的项目。两种整理共用运行时的撤销入口。
- AI 设置在保存或测试连接时提交。密钥由宿主按供应商保存，读取配置只返回是否已设置密钥。更换模型地址时需重新提供已配置的模型密钥。分类期间按需读取进度，近期对话留在窗口会话中，关闭窗口会请求取消并清空对话。图标按可见范围在本机分批读取。

## 构建与验证

在仓库根目录按顺序构建。宿主项目会将已有的同配置 Rust 产物复制到输出和发布目录下的 `settings\CrabDesk.Settings.exe`。构建 Debug 时去掉 Cargo 的 `--release`，并将 .NET 配置改成 `Debug`。

```powershell
npm --prefix CrabDesk.Settings ci
npm --prefix CrabDesk.Settings run build
cargo build --manifest-path CrabDesk.Settings/src-tauri/Cargo.toml --release --locked
dotnet build CrabDesk.sln -c Release
dotnet test CrabDesk.Runtime.Tests -c Release --no-build --filter "FullyQualifiedName~SettingsWindowLauncherTests|FullyQualifiedName~SettingsWorkspaceTests"
```

窗口集成测试在交互式 Windows 会话中使用独立管道、内存配置和真实设置程序。单独用 `cargo run` 调试时，在启动宿主和 Rust 客户端前为两者设置相同的 `CRABDESK_SETTINGS_PIPE` 短名，宿主使用 `--background` 启动，保持管道空闲。启动真实宿主前请先阅读 [开发注意事项](../docs/DEVELOPMENT_NOTES.md)。

## 开发

```powershell
npm install
npm run dev        # http://localhost:5173，使用 mock 数据
npm run typecheck
npm test
npm run build
```

直接打开指定页面：`http://localhost:5173/#appearance`。宿主的 `navigate` 命令也使用同一套 hash 路由。

## 结构

| 路径 | 职责 |
| --- | --- |
| `src/app/` | 窗口骨架、导航、主题解析、hash 路由 |
| `src/pages/` | 八个设置页及 AI 整理工作台 |
| `src/components/` | 分区卡片、设置行、滑块 / 颜色 / 字体控件 |
| `src/ipc/` | 与 C# 共享的线协议类型、Tauri 客户端、浏览器 mock |
| `src/state/` | 设置快照与修订号合并逻辑、React Provider |

## 约定

- 枚举一律以显式小写字符串传输（`system`、`flat`、`gradient`），字段名统一 camelCase。C# 侧见 `CrabDesk.Core/SettingsProtocol/`。
- 修订号只由宿主维护。前端在拖动滑块时只更新本地快照，松手才提交；请求带上 `expectedRevision`，冲突时重新读取。
- 旧快照（修订号更小）不得覆盖新状态，见 `src/state/sections.ts`。
