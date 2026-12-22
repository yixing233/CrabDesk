# 发布指引（RELEASING）

本文档描述 CrabDesk 的日常推送约定和 release 发布流程。发布自动化由
[`.github/workflows/release.yml`](../.github/workflows/release.yml) 和
[`.github/workflows/publish-prerelease-recovery.yml`](../.github/workflows/publish-prerelease-recovery.yml)
承担，构建脚本统一放在 `build/` 目录。

---

## 1. 日常推送

- 日常开发在 `main` 或 `codex/<主题>` 分支上进行；每个 push 和 PR 都会触发 `ci.yml`
  （restore + test），push 前最好本地先跑一遍：

  ```powershell
  dotnet test CrabDesk.sln -c Release
  ```

- 提交信息使用约定式前缀：`feat:` / `fix:` / `docs:` / `perf:` / `release:` 等。
- 发布相关改动（版本号、CHANGELOG、发布说明）单独作为一个 `release: vX...` 提交，
  不和功能改动混在一起。

---

## 2. 版本号规则

| 格式 | 类型 | 标记 |
|---|---|---|
| `YYYYMMDD.NN`（如 `20260913.01`） | 日常快速发布 | GitHub Release 标记为 **prerelease** |
| `X.Y.Z`（如 `1.0.0`，可带 `-预发布后缀`） | 稳定版 | 标记为正式 release |

- 同一天发多版递增 `.NN`（`20260913.01` → `20260913.02`）。
- **签名是可选的**：项目当前没有代码签名证书，安装包以未签名状态发布；应用内
  更新链依赖 HTTPS + `SHA256SUMS.txt` 校验完整性，签名只作提示不拦截。若未来
  配置了 `SIGNING_CERTIFICATE_BASE64` / `SIGNING_CERTIFICATE_PASSWORD` secret，
  workflow 会自动签名并做完整签名校验。
- 正式版发布提交需同步以下版本号：
  - `CrabDesk.Host/CrabDesk.Host.csproj` 的 `<Version>`
  - `CrabDesk.Bootstrapper/CrabDesk.Bootstrapper.csproj` 的 `<Version>`
  - `CrabDesk.Settings/package.json` 和 `package-lock.json` 的应用版本
  - `CrabDesk.Settings/src-tauri/` 下 `Cargo.toml`、`Cargo.lock` 的应用版本和 `tauri.conf.json` 的 `version`
- 只维护 Tauri 设置界面。旧 WinUI 项目保留作历史参考，不更新版本号，也不参与发布。
- tag 格式为 `v` + 版本号（如 `v20260913.01`），只有匹配 `v*.*` 的 tag 才会触发发布。

---

## 3. 发布步骤（标准流程）

### 第 1 步：准备发布提交

1. 同步宿主和安装器版本，正式版同时更新 Tauri 设置版本（见上）。
2. 在 `CHANGELOG.md` 顶部追加新版本章节，注明对比基准（线上最新版本号 + commit）。
3. 新建 `docs/releases/v<版本号>.md` 发布说明。规则：
   - 内容与 CHANGELOG 对应章节一致，语言为中文；
   - 末尾「验证」小节写明测试结果（如「Release 全量测试：N 项通过」）；
   - 末尾注明发布资产清单（见第 5 步，当前为三个资产）。
4. 提交为 `release: v<版本号>` 并推送到 `main`。

### 第 2 步：打 tag 触发发布

```bash
git tag v20260913.01
git push origin v20260913.01
```

`release.yml` 会依次执行：

1. 校验 tag 格式与发布配置
2. 用锁文件构建并测试 React 与 Tauri，运行 Core、Bootstrapper 和无需桌面的宿主回归测试。
3. `build/publish.ps1` 发布 win-x64 宿主和 `settings\CrabDesk.Settings.exe`，检查依赖与残留的 PRI、XBF。
4. 配置签名证书后同时签名宿主和设置程序。
5. `build/build-installer.ps1`（Inno Setup）生成 `CrabDesk-Payload-x64.exe` 并签名
6. `build/publish-bootstrapper.ps1` 生成 `CrabDesk-Setup-x64.exe` 并签名
7. 仅当配置了证书：校验 Authenticode 签名、时间戳、证书一致性
8. 生成覆盖两个安装程序的 `SHA256SUMS.txt`，创建 GitHub Release，上传 **Setup + Payload + SHA256SUMS**，
   发布说明取 `docs/releases/v<版本>.md`（不存在则自动生成）

### 第 3 步：发布后校验

```bash
gh run watch                                    # 盯 workflow
gh release view v20260913.01                    # 确认资产齐全
```

确认自动上传的三个资产齐全：`CrabDesk-Setup-x64.exe`、`CrabDesk-Payload-x64.exe`、
`SHA256SUMS.txt`，下载后分别核对两个 exe 的 SHA-256。

- Setup 是推荐安装入口：内嵌应用负载，并按需下载缺少的运行依赖。
- Payload 为应用安装负载：供已安装所需运行依赖的环境使用，不负责补装依赖。
- 附件校验值必须来自同一次发布构建，不混用其他本地构建的安装负载。

---

## 4. 已知问题与绕行方案

### 桌面回归测试

CI 只运行 `CrabDesk.Runtime.Tests` 中的命令、工作区、快捷方式刷新和动画数学测试。发布前在独立的 Windows 交互会话运行 `build/verify-all.ps1`。部分测试会操作真实桌面，请先阅读 [开发注意事项](DEVELOPMENT_NOTES.md)。单独构建应用时先运行 `build/build-settings.ps1 -Test`，再构建解决方案。

在线安装器校验 [依赖清单](../installer/setup-dependencies.json) 中的 SHA-256。更新 WebView2 引导程序时，使用 [Microsoft 的分发说明](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution) 获取安装包，核对 Microsoft 签名并固定最终下载地址与散列。引导程序版本与已安装的 WebView2 Runtime 版本独立。

### 应用内更新的签名策略

发布包当前未签名。应用内更新器对安装包的 Authenticode 校验是**提示性**的：
签名可信时展示发布者并校验发布者一致性；不可信或未签名时仅提示，不拦截启动
（`CrabDeskRuntime.cs` 中 `DownloadUpdateAsync` / `LaunchUpdateInstaller`）。
拦截发生在 `SHA-256` 与 `SHA256SUMS.txt` 不匹配或下载后文件被改动时。

> 注意过渡期：`v20260913.02` 及更早版本的应用内更新器仍保留旧行为——对
> **非 prerelease** 的 release 强制验签。因此在存量用户升级到 `v20260913.03`
> （首个带宽松校验的版本）之前，发布仍应使用日期格式（自动标为 prerelease）；
> 之后如需发正式版（`X.Y.Z` 或修改 `release.yml` 的 prerelease 判定），存量
> 用户的应用内更新才不会因强制验签失败。

### ⚠ `Directory.Build.props` 里的 AssemblyVersion 未随版本更新

`AssemblyVersion` / `FileVersion` 固定为旧值且优先级高于 `-p:Version` 传入值，
编译产物的文件版本会与 `InformationalVersion` 不一致。发布提交暂不需要处理它，
但对外报版本号时以 `InformationalVersion`（csproj 的 `<Version>`）为准。

---

## 5. 稳定版（X.Y.Z）补充说明

- 稳定版的发布说明固定文件名 `docs/releases/vX.Y.Z.md`（`v1.0.0` 有特殊约定）。
- 配置了签名证书时，稳定版会走完整签名校验闭环；未配置时与 prerelease 相同，
  依赖 `SHA256SUMS.txt` 校验。

## 6. 发布失败的恢复

- workflow 在任意构建步骤失败：修正后**重新打 tag**（删除远端 tag 重建）或改用
  recovery workflow。
- release 资产损坏 / 需要替换：直接重跑 recovery workflow，它会删除旧资产后
  重新上传并取消 draft 状态。
- 回滚线上版本：不做删 release 处理，而是发布一个更高版本号的新 release 修复问题。
