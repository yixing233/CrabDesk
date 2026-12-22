import { useCallback, useEffect, useRef, useState } from "react";
import { Alert, Button, Empty, Modal, Spin, Tooltip } from "antd";
import {
  IconArchive,
  IconCloudDownload,
  IconDownload,
  IconEye,
  IconFolder,
  IconRefresh,
  IconRestore,
  IconTrash,
  IconUpload,
} from "@tabler/icons-react";
import {
  SettingRow,
  SettingsSection,
  ToggleRow,
  UnitNumberField,
} from "../components/SettingsControls";
import { BackupSnapshotPreview } from "../components/BackupSnapshotPreview";
import { BackupViewer } from "../components/BackupViewer";
import { OverlayScrollArea } from "../components/OverlayScrollArea";
import { useSettings } from "../state/SettingsProvider";
import type { BackupEntry } from "../ipc/types";
import { OperationCancelled } from "../ipc/operations";

type Notice = { kind: "success" | "error" | "info"; text: string };

export function BackupPage() {
  const { snapshot, api, set } = useSettings();
  const [modal, dialogs] = Modal.useModal();
  const [interval, setIntervalDraft] = useState<number>();
  const [retention, setRetention] = useState<number>();
  const generation = useRef(0);
  const [entries, setEntries] = useState<BackupEntry[] | null>(null);
  const [preview, setPreview] = useState<BackupEntry | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [notice, setNotice] = useState<Notice | null>(null);

  const refresh = useCallback(async () => {
    const id = ++generation.current;
    try {
      const next = await api.getBackups();
      if (id !== generation.current) return;
      setEntries(next);
      setPreview((current) =>
        current ? (next.find((entry) => entry.path === current.path) ?? null) : null,
      );
    } catch (cause) {
      if (id !== generation.current) return;
      setEntries([]);
      setPreview(null);
      setNotice({ kind: "error", text: describe(cause) });
    }
  }, [api]);

  useEffect(() => {
    setEntries(null);
    setPreview(null);
    void refresh();
    return () => { generation.current++; };
  }, [refresh, snapshot?.backup.directory, snapshot?.backup.retentionDays]);

  if (!snapshot) {
    return null;
  }

  const { backup } = snapshot;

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
      if (key.startsWith("restore:") || ["import", "file", "migrate"].includes(key)) await refresh();
    } finally {
      setBusy(null);
    }
  };

  const confirmOverwrite = (title: string) => modal.confirm({
    title,
    content: "将先备份当前布局，再用导入的数据覆盖桌面布局。",
    okText: "继续", okButtonProps: { danger: true }, cancelText: "取消",
  });

  const restore = (entry: BackupEntry) => void run(`restore:${entry.path}`, async () => {
    if (!await confirmOverwrite(`恢复 ${formatDate(entry.createdAt)} 的备份？`)) return;
    setPreview(null);
    await api.restoreBackup(entry.path);
    setNotice({ kind: "success", text: "布局已恢复" });
    await refresh();
  });

  const migrate = (fromFile: boolean) => void run(fromFile ? "file" : "migrate", async () => {
    if (!await confirmOverwrite(fromFile ? "导入酷呆桌面备份？" : "从本机酷呆桌面迁移？")) return;
    const result = await api.migrateFromCoodesker(fromFile);
    if (!result) return;
    setNotice({ kind: result.success ? "success" : "error", text: result.message });
    await refresh();
  });

  const saveRetention = async () => {
    setRetention(undefined);
    if (retention === undefined || retention === backup.retentionDays) return;
    if (retention < backup.retentionDays && !await modal.confirm({
      title: `将保留期缩短为 ${retention} 天？`,
      content: "保存后会立即清理超出保留期的备份。",
      okText: "保存并清理", okButtonProps: { danger: true }, cancelText: "取消",
    })) return;
    await set("backup", { retentionDays: retention });
  };

  return (
    <div className="page page--wide">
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

      <SettingsSection title="自动备份">
        <ToggleRow
          title="每日自动备份布局"
          description="按设定间隔在后台保存一份可恢复的布局快照"
          checked={backup.dailyBackup}
          onChange={(value) => void set("backup", { dailyBackup: value })}
        />
        <SettingRow title="备份间隔" description="两次自动备份之间的最短时间" disabled={!backup.dailyBackup}>
          <UnitNumberField
            label="小时" side="after" min={1} max={8760} ariaLabel="备份间隔"
            value={interval ?? backup.intervalHours} disabled={!backup.dailyBackup}
            onChange={setIntervalDraft}
            onBlur={() => {
              setIntervalDraft(undefined);
              if (interval !== undefined && interval !== backup.intervalHours)
                void set("backup", { intervalHours: interval });
            }}
          />
        </SettingRow>
        <SettingRow
          title="保留天数"
          description="超过保留期的自动备份会被清理"
          disabled={!backup.dailyBackup}
        >
          <UnitNumberField
            label="天"
            side="after"
            min={1}
            max={365}
            value={retention ?? backup.retentionDays}
            disabled={!backup.dailyBackup}
            onChange={setRetention}
            onBlur={() => void saveRetention()}
            ariaLabel="保留天数"
          />
        </SettingRow>
        <SettingRow title="备份位置" description={<span className="selectable">{backup.directory}</span>}>
          <Button
            icon={<IconFolder size={15} />}
            loading={busy === "directory"}
            onClick={() =>
              void run("directory", async () => {
                const path = await api.pickBackupDirectory();
                if (path) {
                  await set("backup", { directory: path });
                }
              })
            }
          >
            更改位置
          </Button>
        </SettingRow>
      </SettingsSection>

      <SettingsSection title="备份记录">
        <div className="list-toolbar">
          <span className="list-count">
            {entries === null ? "正在读取…" : `共 ${entries.length} 份备份`}
          </span>
          <div className="list-toolbar-actions">
            <Button icon={<IconRefresh size={15} />} onClick={() => void refresh()}>
              刷新
            </Button>
            <Button
              type="primary"
              icon={<IconArchive size={15} />}
              loading={busy === "create"}
              onClick={() =>
                void run("create", async () => {
                  const entry = await api.createBackup();
                  await refresh();
                  setNotice({ kind: "success", text: `已创建备份：${entry.fileName}` });
                })
              }
            >
              立即备份
            </Button>
          </div>
        </div>

        {entries === null ? (
          <div className="list-placeholder">
            <Spin />
          </div>
        ) : entries.length === 0 ? (
          <div className="list-placeholder">
            <Empty description="还没有备份" image={Empty.PRESENTED_IMAGE_SIMPLE} />
          </div>
        ) : (
          <ul className="backup-grid">
            {entries.map((entry) => (
              <li key={entry.path} className="backup-card">
                <button
                  type="button"
                  className="backup-card-thumb"
                  onClick={() => setPreview(entry)}
                  aria-label={`查看 ${formatDate(entry.createdAt)} 的备份快照`}
                  title="查看快照详情"
                >
                  <BackupSnapshotPreview entry={entry} compact />
                </button>

                <div className="backup-card-body">
                  <div className="backup-card-time">{formatDate(entry.createdAt)}</div>
                  <div className="backup-card-meta">
                    {entry.boxCount} 个盒子 · {entry.iconCount} 个图标
                  </div>
                  <div className="backup-card-meta">
                    {entry.ruleCount} 条规则 · {formatSize(entry.sizeBytes)}
                  </div>
                </div>

                <div className="backup-card-actions">
                  <Button
                    size="small"
                    icon={<IconEye size={14} />}
                    onClick={() => setPreview(entry)}
                  >
                    详情
                  </Button>
                  <Button
                    size="small"
                    type="primary"
                    ghost
                    icon={<IconRestore size={14} />}
                    loading={busy === `restore:${entry.path}`}
                    onClick={() => restore(entry)}
                  >
                    恢复
                  </Button>
                  <Tooltip title="永久删除这份备份">
                    <Button
                      size="small"
                      danger
                      icon={<IconTrash size={14} />}
                      loading={busy === `delete:${entry.path}`}
                      onClick={() =>
                        void run(`delete:${entry.path}`, async () => {
                          if (!await modal.confirm({
                            title: "永久删除这份备份？", content: entry.fileName,
                            okText: "删除", okButtonProps: { danger: true }, cancelText: "取消",
                          })) return;
                          await api.deleteBackup(entry.path);
                          setPreview(null);
                          await refresh();
                          setNotice({ kind: "success", text: "备份已删除" });
                        })
                      }
                    />
                  </Tooltip>
                </div>
              </li>
            ))}
          </ul>
        )}
      </SettingsSection>

      <SettingsSection title="导入与导出">
        <SettingRow
          title="导出当前布局"
          description="保存为 JSON 文件，可用于另一台电脑或手动归档"
        >
          <Button
            icon={<IconDownload size={15} />}
            loading={busy === "export"}
            onClick={() =>
              void run("export", async () => {
                const saved = await api.exportBackup();
                if (saved) {
                  setNotice({ kind: "success", text: "布局已导出" });
                }
              })
            }
          >
            导出
          </Button>
        </SettingRow>
        <SettingRow
          title="导入布局"
          description="用所选文件替换当前盒子布局，导入前会自动备份"
        >
          <Button
            icon={<IconUpload size={15} />}
            loading={busy === "import"}
            onClick={() =>
              void run("import", async () => {
                if (!await confirmOverwrite("导入布局文件？")) return;
                const imported = await api.importBackup();
                if (imported) {
                  await refresh();
                  setNotice({ kind: "success", text: "布局已导入" });
                }
              })
            }
          >
            导入
          </Button>
        </SettingRow>
      </SettingsSection>

      <SettingsSection title="从酷呆桌面迁移">
        <SettingRow
          title="一键覆盖迁移"
          description="读取本机酷呆桌面的盒子和图标布局，覆盖当前 CrabDesk 布局；迁移前自动备份"
        >
          <Button
            icon={<IconCloudDownload size={15} />}
            loading={busy === "migrate"}
            onClick={() => migrate(false)}
          >
            开始迁移
          </Button>
        </SettingRow>
        <SettingRow title="导入酷呆桌面备份" description="从备份文件恢复盒子和图标布局">
          <Button icon={<IconUpload size={15} />} loading={busy === "file"} onClick={() => migrate(true)}>
            选择文件
          </Button>
        </SettingRow>
      </SettingsSection>

      <BackupSnapshotDialog
        entry={preview}
        busy={busy}
        onClose={() => setPreview(null)}
        onRestore={restore}
      />
    </div>
  );
}

/** Small dialog with the complete snapshot for one backup. */
function BackupSnapshotDialog({
  entry,
  busy,
  onClose,
  onRestore,
}: {
  entry: BackupEntry | null;
  busy: string | null;
  onClose: () => void;
  onRestore: (entry: BackupEntry) => void;
}) {
  if (!entry) {
    return null;
  }

  const { snapshot } = entry;

  return (
    <Modal
      open
      width={620}
      centered
      title={`快照 · ${formatDate(entry.createdAt)}`}
      onCancel={onClose}
      className="backup-dialog"
      styles={{ body: { padding: 0 } }}
      footer={
        <div className="backup-modal-footer">
          <Button onClick={onClose}>关闭</Button>
          <Button
            type="primary"
            icon={<IconRestore size={14} />}
            loading={busy === `restore:${entry.path}`}
            onClick={() => onRestore(entry)}
          >
            恢复这份备份
          </Button>
        </div>
      }
    >
      <OverlayScrollArea
        className="backup-dialog-scroll"
        viewClassName="backup-dialog-view"
        ariaLabel="备份快照详情"
      >
        <div className="backup-detail">
          <BackupViewer key={entry.path + entry.createdAt} entry={entry} />

          <dl className="backup-facts">
            <Fact label="Schema" value={`v${entry.schemaVersion}`} />
            <Fact label="盒子" value={`${entry.boxCount} 个`} />
            <Fact label="图标" value={`${entry.iconCount} 个`} />
            <Fact label="规则" value={`${entry.ruleCount} 条`} />
            <Fact label="显示器" value={`${entry.monitorCount} 台`} />
            <Fact
              label="壁纸"
              value={snapshot.wallpaperPath ? shortPath(snapshot.wallpaperPath) : "未记录"}
            />
            <Fact
              label="桌面预览"
              value={snapshot.hasPreviewImage ? "已保存 PNG" : "仅布局数据"}
            />
            <Fact label="文件大小" value={formatSize(entry.sizeBytes)} />
          </dl>

          <details className="backup-snapshot-boxes" open hidden={snapshot.previewOmitted}>
            <summary>盒子快照 · {snapshot.boxes.length} 个</summary>
            <ul>
              {snapshot.boxes.map((box, index) => (
                <li key={`${box.title}-${index}`}>
                  <span className="snap-dot" style={{ background: box.accent }} />
                  <span className="backup-box-title">{box.title}</span>
                  <span className="backup-box-bounds">
                    {Math.round(box.bounds.x)}, {Math.round(box.bounds.y)} ·{" "}
                    {Math.round(box.bounds.width)}×{Math.round(box.bounds.height)}
                  </span>
                  {box.isCollapsed ? <span className="snap-tag">折叠</span> : null}
                </li>
              ))}
            </ul>
          </details>

          <details className="backup-snapshot-icons" hidden={snapshot.previewOmitted}>
            <summary>图标位置 · {snapshot.iconPositions.length} 个</summary>
            <ul>
              {snapshot.iconPositions.map((icon, index) => (
                <li key={`${icon.displayName}-${index}`}>
                  <span className="backup-icon-name">{icon.displayName}</span>
                  <span className="backup-box-bounds">
                    {Math.round(icon.x)}, {Math.round(icon.y)}
                  </span>
                </li>
              ))}
            </ul>
          </details>
        </div>
      </OverlayScrollArea>
    </Modal>
  );
}

function Fact({ label, value }: { label: string; value: string }) {
  return (
    <>
      <dt>{label}</dt>
      <dd>{value}</dd>
    </>
  );
}

function shortPath(path: string): string {
  const parts = path.split(/[\\/]/).filter(Boolean);
  return parts.length <= 2 ? path : `…\\${parts.slice(-2).join("\\")}`;
}

/** Backup identity includes seconds, so two runs in one minute stay distinct. */
function formatDate(iso: string): string {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return iso;
  }

  const pad = (value: number) => String(value).padStart(2, "0");
  return (
    `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ` +
    `${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`
  );
}

function formatSize(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} B`;
  }

  if (bytes < 1024 * 1024) {
    return `${(bytes / 1024).toFixed(1)} KB`;
  }

  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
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
