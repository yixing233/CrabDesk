import { useCallback, useEffect, useState } from "react";
import { Alert, Button, Modal, Tag, Tooltip } from "antd";
import {
  IconBrandGithub,
  IconClipboard,
  IconDownload,
  IconFolder,
  IconRefresh,
  IconRotateClockwise2,
  IconTrash,
} from "@tabler/icons-react";
import { SettingRow, SettingsSection, ToggleRow } from "../components/SettingsControls";
import { DiagnosticsSection } from "../components/DiagnosticsSection";
import { useSettings } from "../state/SettingsProvider";
import crabDeskIcon from "../assets/crabdesk-icon.png";
import type { AboutInfo, UpdateCheckStatus } from "../ipc/types";
import { OperationCancelled } from "../ipc/operations";

const UPDATE_TAGS: Record<UpdateCheckStatus, { text: string; color: string }> = {
  notChecked: { text: "尚未检查更新", color: "default" },
  notConfigured: { text: "尚未配置更新仓库", color: "default" },
  upToDate: { text: "已是最新版本", color: "success" },
  updateAvailable: { text: "发现新版本", color: "warning" },
  offline: { text: "当前网络不可用", color: "error" },
  rateLimited: { text: "GitHub 请求频率已达上限", color: "error" },
  failed: { text: "检查更新失败", color: "error" },
};

type Notice = { kind: "success" | "error" | "info"; text: string };

export function AboutPage() {
  const { snapshot, api, set } = useSettings();
  const [modal, dialogs] = Modal.useModal();
  const [info, setInfo] = useState<AboutInfo | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [notice, setNotice] = useState<Notice | null>(null);

  const load = useCallback(async () => {
    try {
      setInfo(await api.getAboutInfo());
    } catch (cause) {
      setNotice({ kind: "error", text: describe(cause) });
    }
  }, [api]);

  useEffect(() => {
    void load();
  }, [load]);

  if (!snapshot) {
    return null;
  }

  const run = async (key: string, action: () => Promise<void>) => {
    if (busy) {
      return;
    }

    setBusy(key);
    setNotice(null);
    try {
      await action();
    } catch (cause) {
      setNotice({ kind: cause instanceof OperationCancelled ? "info" : "error", text: describe(cause) });
    } finally {
      setBusy(null);
    }
  };

  const update = info?.update ?? null;
  const tag = update ? UPDATE_TAGS[update.status] : null;

  return (
    <div className="page">
      {dialogs}
      {notice ? (
        <Alert
          type={notice.kind}
          showIcon
          closable
          message={notice.text}
          onClose={() => setNotice(null)}
        />
      ) : null}

      <section className="about-hero">
        <img className="about-hero-icon" src={crabDeskIcon} alt="" aria-hidden="true" />
        <div className="about-hero-text">
          <h1 className="about-hero-title">CrabDesk</h1>
          <p className="about-hero-tagline">把杂乱的桌面装进盒子</p>
          <div className="about-hero-meta">
            <span>版本 {info?.version ?? "—"}</span>
            <span className="about-hero-dot" aria-hidden="true" />
            <span>GPL-3.0</span>
            <span className="about-hero-dot" aria-hidden="true" />
            <span>Windows 10 / 11 · 64 位</span>
          </div>
        </div>
        <div className="about-hero-actions">
          <Button
            type="primary"
            icon={<IconRefresh size={15} />}
            loading={busy === "check"}
            onClick={() =>
              void run("check", async () => {
                const state = await api.checkForUpdates();
                setInfo((current) => (current ? { ...current, update: state } : current));
              })
            }
          >
            检查更新
          </Button>
          <Button
            icon={<IconBrandGithub size={15} />}
            disabled={!update?.releasePageUrl}
            onClick={() => void run("release", api.openReleasePage)}
          >
            发布页
          </Button>
        </div>
      </section>

      <SettingsSection title="版本与更新">
        <SettingRow
          title="更新状态"
          description={update?.message ?? "从 GitHub Releases 检查稳定版或测试版更新"}
        >
          {tag ? <Tag color={tag.color}>{tag.text}</Tag> : null}
        </SettingRow>
        {update?.canDownload ? (
          <SettingRow
            title={`下载并安装 ${update.latestVersion ?? ""}`.trim()}
            description="校验 SHA-256 与数字签名后启动安装程序，CrabDesk 会先正常退出"
          >
            <Button
              type="primary"
              icon={<IconDownload size={15} />}
              loading={busy === "install"}
              onClick={() =>
                void run("install", async () => {
                  if (!update.latestVersion || !await modal.confirm({
                    title: `安装 ${update.latestVersion}？`,
                    content: "下载和校验完成后，CrabDesk 将退出并启动安装程序。",
                    okText: "下载并安装", cancelText: "取消",
                  })) return;
                  const result = await api.downloadAndInstallUpdate(update.latestVersion, async () =>
                    await modal.confirm({
                      title: "预览版签名不受信任",
                      content: "无法通过数字签名确认发布者身份。仅在你信任此安装包来源时继续。",
                      okText: "仍然安装", okButtonProps: { danger: true }, cancelText: "取消",
                    }),
                  );
                  if (!result) return;
                  setNotice({
                    kind: result.success ? "success" : "error",
                    text: result.message,
                  });
                })
              }
            >
              下载并安装
            </Button>
          </SettingRow>
        ) : null}
        <ToggleRow
          title="启动时检查更新"
          description="登录后后台静默检查，不阻塞启动"
          checked={snapshot.updates.checkOnStartup}
          onChange={(value) => void set("updates", { checkOnStartup: value })}
        />
      </SettingsSection>

      <SettingsSection title="本地数据">
        <SettingRow title="配置目录" description={<span className="selectable">{info?.configDirectory ?? "正在读取…"}</span>}>
          <Button icon={<IconFolder size={15} />} onClick={() => void run("config", api.openConfigDirectory)}>
            打开
          </Button>
        </SettingRow>
        <SettingRow
          title="备份目录"
          description={<span className="selectable">{info?.backupDirectory ?? "正在读取…"}</span>}
        />
        <SettingRow title="清理缩略图缓存" description="删除本机缓存的图标缩略图，不影响布局">
          <Button
            icon={<IconTrash size={15} />}
            loading={busy === "cache"}
            onClick={() =>
              void run("cache", async () => {
                const count = await api.clearThumbnailCache();
                setNotice({ kind: "success", text: `已清理 ${count} 项缓存` });
              })
            }
          >
            清理
          </Button>
        </SettingRow>
        <SettingRow title="复制环境摘要" description="桌面宿主、显示器与 DPI 摘要，便于反馈问题">
          <Button
            icon={<IconClipboard size={15} />}
            loading={busy === "copy"}
            onClick={() =>
              void run("copy", async () => {
                const text = await api.getDiagnosticsText();
                await copyText(text);
                setNotice({ kind: "success", text: "环境摘要已复制" });
              })
            }
          >
            复制
          </Button>
        </SettingRow>
      </SettingsSection>

      <DiagnosticsSection />

      <SettingsSection title="维护">
        <SettingRow
          title="重置桌面布局"
          description="重建默认盒子；重置前会自动备份当前布局"
        >
          <Tooltip title="当前布局会被先备份，然后恢复为默认盒子">
            <Button
              danger
              icon={<IconRotateClockwise2 size={15} />}
              loading={busy === "reset"}
              onClick={() =>
                void run("reset", async () => {
                  if (!await modal.confirm({
                    title: "重置桌面布局？",
                    content: "将先备份当前布局，再重建默认盒子并停用相关整理规则。",
                    okText: "重置布局", okButtonProps: { danger: true }, cancelText: "取消",
                  })) return;
                  const result = await api.resetLayout();
                  setNotice({
                    kind: "success",
                    text: `布局已重置，已停用 ${result.disabledRuleCount} 条规则。备份文件为 ${result.backupFileName}`,
                  });
                })
              }
            >
              重置布局
            </Button>
          </Tooltip>
        </SettingRow>
      </SettingsSection>

      <dl className="about-facts">
        <div>
          <dt>许可证</dt>
          <dd>GPL-3.0 · 自由使用与修改，衍生作品需同样开源</dd>
        </div>
        <div>
          <dt>隐私</dt>
          <dd>不收集使用数据；所有配置仅保存在本机</dd>
        </div>
        <div>
          <dt>第三方组件</dt>
          <dd>Tabler Icons、Newtonsoft.Json、SharpZipLib、TraceEvent 等，详见应用目录 THIRD-PARTY-NOTICES.md</dd>
        </div>
      </dl>
    </div>
  );
}

async function copyText(text: string): Promise<void> {
  if (navigator.clipboard?.writeText) {
    await navigator.clipboard.writeText(text);
    return;
  }

  const area = document.createElement("textarea");
  area.value = text;
  area.style.position = "fixed";
  area.style.opacity = "0";
  document.body.appendChild(area);
  area.select();
  document.execCommand("copy");
  area.remove();
}

function describe(cause: unknown): string {
  if (cause && typeof cause === "object" && "message" in cause) {
    const text = (cause as { message?: unknown }).message;
    if (typeof text === "string" && text.length > 0) {
      return text;
    }
  }

  return "操作失败，请稍后重试。";
}
