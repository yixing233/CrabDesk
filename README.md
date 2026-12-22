<p align="center">
  <img src="CrabDesk.Host/Assets/CrabDesk-256.png" width="96" alt="CrabDesk">
</p>

<h1 align="center">CrabDesk</h1>

<p align="center">
  把杂乱的桌面装进盒子 —— 面向 Windows 10/11 的桌面整理工具
</p>

<p align="center">
  <a href="https://github.com/yixing233/CrabDesk/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/yixing233/CrabDesk/ci.yml?branch=main&label=CI" alt="CI"></a>
  <a href="https://github.com/yixing233/CrabDesk/releases"><img src="https://img.shields.io/github/v/release/yixing233/CrabDesk?include_prereleases&label=Release" alt="Release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0-blue.svg" alt="GPL-3.0 License"></a>
</p>

CrabDesk 是一款开源的 Windows 桌面整理工具：在桌面上创建可自由排列的「盒子」，把文件、文件夹和快捷方式按自己的习惯收纳进去。**文件始终留在原地** —— 拖入盒子只改变逻辑分组，不复制、不移动，也不改变任何路径。

<p align="center">
  <img src="docs/images/desktop-overview.png" width="100%" alt="CrabDesk 桌面盒子总览">
</p>

从 1.4.0 起，设置界面只维护 Tauri 版本。桌面盒子、小组件和托盘由 C# 宿主运行。旧 WinUI 界面仅保留作源码参考，不参与构建和发布。

## ✨ 特性

### 📦 桌面盒子

- 盒子直接嵌入 Explorer 桌面层，不是悬浮置顶窗口，`Win+D` / `Win+M` 后依然可见
- 自由移动、缩放、折叠；标题栏内直接重命名
- 折叠的盒子在鼠标悬停时自动展开，移开后恢复
- 圆角抗锯齿渲染，透明边缘透出壁纸；可配置背景与强调色、35%–100% 不透明度、边框和缩放手柄
- 网格 / 列表两种视图，可调整图标尺寸与间距

<p align="center">
  <img src="docs/images/box-appearance.png" width="760" alt="CrabDesk 盒子外观设置">
</p>

### 🧩 桌面小组件

- 时钟、月历、便签、待办、翻译、天气、性能监控、网络监控，添加状态可见，同类组件防重复添加
- 紧凑卡片从 180 × 84 DIP 起步，支持移动、锁定、尺寸切换和多显示器放置
- 圆角、配色、描边与毛玻璃沿用桌面盒子外观；便签与待办自动保存
- 通过预览卡片添加组件，点击“我的组件”中的卡片进入编辑
- 翻译支持在桌面卡片中输入、翻译和复制，并可在组件设置中独立配置 AI 接口、密钥和模型；小米天气支持系统定位、多城市添加和切换，失败时保留各城市缓存
- 点击天气卡片展开详情，查看小时气温与 AQI、七天趋势、实况指标及天气预警
- 性能监控显示 CPU/GPU/内存/磁盘；网络监控支持仅上下行速度、60 秒曲线和完整信息三种样式，可查看延迟、网络类型、本机 IPv4/IPv6，并按需查询公网 IP
- 从设置侧栏“小组件”或桌面 CrabDesk 菜单进入；详见[组件使用说明](docs/desktop-widgets.md)

### 🔗 虚拟分组，文件不动

- 拖入盒子只更新逻辑分组，不复制文件、不改变路径
- 分组项的原生图标停放到桌面可视区域外，移出盒子时恢复原位置
- 未分组的项目继续由 Explorer 原生显示和交互，CrabDesk 不重绘代理图标，也不替换桌面右键菜单

### 🧠 自动整理与 AI 分类

- 按类型、扩展名、名称通配符配置整理规则，一键应用到桌面图标
- 规则用紧凑表格编辑，启用状态、匹配模式和目标盒子一目了然
- 可选接入 OpenAI 兼容接口做 AI 分类：自定义标签（自动创建同名盒子）和提示词；**只发送图标名称，不上传图标图片或文件内容**，API Key 保存在本机

<p align="center">
  <img src="docs/images/ai-organization.png" width="760" alt="CrabDesk 智能整理与 AI 分类">
</p>

### 📁 映射盒子

- 绑定任意文件夹并实时显示其内容
- 支持只读模式、离线重连状态提示

### 🖥️ 多显示器与桌面兼容

- 多显示器布局、盒子跨屏拖放、DPI 自适应
- 与 Wallpaper Engine 等动态壁纸层级兼容
- Explorer 重启后自动恢复布局和图标位置

### 🎨 主题与外观

- 设置窗口、托盘菜单、盒子均支持浅色 / 深色 / 跟随系统
- 设置窗口可选 Mica / Acrylic 等 Fluent 背景材质

### 💾 备份与恢复

- 手动与每日自动备份，可配置保留策略；导入、导出、一键恢复
- 恢复前自动回滚备份；重置布局前自动备份

<p align="center">
  <img src="docs/images/backup-restore.png" width="760" alt="CrabDesk 备份与恢复">
</p>

### ⚡ 效率与更新

- 全局快捷键：「显示桌面」「立即整理」，注册冲突实时提示
- 托盘图标、单实例、开机自启
- 通过 GitHub Releases 检查更新（稳定版 / 测试版通道），应用内下载，SHA-256 与 Authenticode 双重校验
- 「关于」页提供桌面宿主、显示器 / DPI 诊断信息，可一键复制

## 📥 安装

**系统要求**：Windows 10 / 11（64 位）

从 [GitHub Releases](https://github.com/yixing233/CrabDesk/releases) 下载：

| 安装包 | 说明 |
| --- | --- |
| `CrabDesk-Setup-x64.exe` | 唯一正式安装包：内嵌 framework-dependent CrabDesk，检测并仅下载缺失的 Microsoft 运行组件 |

Setup 采用 Native AOT，内嵌应用载荷。安装器会检查 .NET 8 Desktop Runtime、Microsoft Visual C++ x64 运行库和 Microsoft Edge WebView2 Runtime。缺少组件时需要联网安装。

每个 Release 都附带 `SHA256SUMS.txt` 校验文件，应用内更新也会在安装前自动校验。

<p align="center">
  <img src="docs/images/installer-upgrade.png" width="760" alt="CrabDesk 安装器依赖检测与覆盖升级">
</p>

## 🚀 快速开始

1. 启动 CrabDesk，从托盘菜单或设置页创建一个盒子
2. 把桌面上的文件、文件夹、快捷方式拖进盒子 —— 只是归类，不会移动文件
3. 在「整理规则」页配置规则或启用 AI 分类，一键把桌面整理干净
4. 把常用文件夹添加为映射盒子，随时查看内容

## 🔒 隐私与安全

- CrabDesk 不收集任何使用数据，所有配置仅保存在本机（`%LocalAppData%\CrabDesk`）
- AI 分类只向接口发送图标名称；API Key 本地保存，不上传
- 更新下载强制校验 SHA-256 和数字签名
- 详细说明见 [PRIVACY.md](PRIVACY.md)

## 🛠️ 开发

```powershell
# 构建与测试，需 .NET SDK、Node.js、Rust MSVC 工具链和 C++ 生成工具
.\build\build-settings.ps1 -Configuration Debug -Test
dotnet build CrabDesk.sln -c Debug
dotnet test CrabDesk.Tests\CrabDesk.Tests.csproj -c Debug

# 运行
dotnet run --project CrabDesk.Host\CrabDesk.Host.csproj -c Debug
```

`CrabDesk.Host` 生成 `CrabDesk.exe`，负责托盘、命令与桌面运行时。设置由 `settings\CrabDesk.Settings.exe` 按需打开，关闭设置后宿主继续运行。开发调试和测试前请阅读[桌面接管注意事项](docs/DEVELOPMENT_NOTES.md)。

完整验证脚本（桌面交互、主题、映射盒子、稳定性、安装包等）见 [build](build) 目录，统一入口：

```powershell
.\build\verify-all.ps1 -IncludeDesktop -StabilitySeconds 30
```

详细迭代规划见 [docs/DEVELOPMENT_PLAN.md](docs/DEVELOPMENT_PLAN.md)，发布门槛见 [docs/EXTERNAL_VALIDATION.md](docs/EXTERNAL_VALIDATION.md)，开发注意事项（接管桌面的进程不能强杀、不要在实例运行时跑桌面测试）见 [docs/DEVELOPMENT_NOTES.md](docs/DEVELOPMENT_NOTES.md)。

## 📄 许可证

[GPL-3.0](LICENSE) © CrabDesk contributors
