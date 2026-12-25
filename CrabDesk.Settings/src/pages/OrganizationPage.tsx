import { useCallback, useEffect, useState } from "react";
import {
  Alert,
  Button,
  Checkbox,
  Empty,
  Input,
  Modal,
  Select,
  Spin,
  Switch,
  Tag,
  Tooltip,
} from "antd";
import {
  IconBan,
  IconCopy,
  IconEye,
  IconFolder,
  IconGripVertical,
  IconLayoutGrid,
  IconPencil,
  IconPlus,
  IconSparkles,
  IconTrash,
  IconWand,
  IconX,
} from "@tabler/icons-react";
import { SettingRow, SettingsSection, ToggleRow } from "../components/SettingsControls";
import { useSettings } from "../state/SettingsProvider";
import { buildPreview, describeDestination } from "./organizationDestinations";
import type {
  DesktopItemKind,
  OrganizationDestination,
  OrganizationRule,
  OrganizationRuleAction,
  OrganizationSettings,
  OrganizationWorkspace,
} from "../ipc/types";

const ACTION_OPTIONS: ReadonlyArray<{ value: OrganizationRuleAction; label: string }> = [
  { value: "assignToBox", label: "放入盒子" },
  { value: "keepUnassigned", label: "保留在桌面" },
  { value: "ignore", label: "忽略，不整理" },
];

const KIND_OPTIONS: ReadonlyArray<{ value: DesktopItemKind; label: string }> = [
  { value: "file", label: "文件" },
  { value: "folder", label: "文件夹" },
  { value: "shortcut", label: "快捷方式" },
  { value: "shell", label: "系统项目" },
];

interface Notice {
  kind: "success" | "error" | "info";
  text: string;
}

type OrganizationPreviewState = ReturnType<typeof buildPreview>;

export function OrganizationPage() {
  const { api } = useSettings();
  const [modal, dialogs] = Modal.useModal();
  const [workspace, setWorkspace] = useState<OrganizationWorkspace | null>(null);
  const [selected, setSelected] = useState<string[]>([]);
  const [preview, setPreview] = useState<OrganizationPreviewState | null>(null);
  const [editing, setEditing] = useState<OrganizationRule | null>(null);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [armedId, setArmedId] = useState<string | null>(null);
  const [dragId, setDragId] = useState<string | null>(null);
  const [dropAt, setDropAt] = useState<number | null>(null);

  const load = useCallback(async () => {
    try {
      const next = await api.getOrganization();
      setWorkspace(next);
      setSelected((current) => current.filter((id) => next.rules.some((rule) => rule.id === id)));
    } catch (cause) {
      setNotice({ kind: "error", text: describe(cause) });
    }
  }, [api]);

  useEffect(() => {
    void load();
  }, [load]);

  const run = async (key: string, action: () => Promise<void>) => {
    if (busy) {
      return;
    }

    setBusy(key);
    if (key !== "preview") setPreview(null);
    setNotice(null);
    try {
      await action();
    } catch (cause) {
      setPreview(null);
      await load();
      setNotice({ kind: "error", text: describe(cause) });
    } finally {
      setBusy(null);
    }
  };

  if (!workspace) {
    return (
      <div className="page">
        <div className="list-placeholder">
          {notice ? <Alert type="error" message={notice.text} action={<Button onClick={() => void load()}>重试</Button>} /> : <Spin />}
        </div>
      </div>
    );
  }

  const { settings, rules, conflicts, canUndo, boxes } = workspace;
  const sorted = [...rules].sort((a, b) => a.priority - b.priority);
  const singleSelection = selected.length === 1 ? selected[0]! : null;

  const commitOrder = (orderedIds: string[]) => {
    if (busy) return;
    const byId = new Map(sorted.map((rule) => [rule.id, rule]));
    const reordered = orderedIds
      .map((id) => byId.get(id))
      .filter((rule): rule is OrganizationRule => rule !== undefined)
      .map((rule, index) => ({ ...rule, priority: index }));

    // Optimistic: the drop should land immediately, then the host confirms.
    setWorkspace((current) => (current ? { ...current, rules: reordered } : current));
    void run("reorder", async () => {
      await api.reorderOrganizationRules(orderedIds);
      await load();
    });
  };

  /** Moves one rule to a new position and persists the resulting order. */
  const moveRule = (id: string, targetIndex: number) => {
    const ids = sorted.map((rule) => rule.id);
    const from = ids.indexOf(id);
    if (from < 0) {
      return;
    }

    const clamped = Math.max(0, Math.min(ids.length - 1, targetIndex));
    if (clamped === from) {
      return;
    }

    ids.splice(from, 1);
    ids.splice(clamped, 0, id);
    void commitOrder(ids);
  };

  const setSetting = (patch: Partial<OrganizationSettings>) => {
    if (busy) return;
    setWorkspace((current) =>
      current ? { ...current, settings: { ...current.settings, ...patch } } : current,
    );
    void run("settings", async () => {
      const next = await api.setOrganization(patch);
      setWorkspace((current) => (current ? { ...current, settings: next } : current));
    });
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

      <SettingsSection>
        <ToggleRow
          title="启用自动整理"
          description="按下方规则把桌面图标归入盒子"
          checked={settings.enabled}
          onChange={(enabled) => setSetting({ enabled })}
        />
        <SettingRow title="运行时机" description="启动时与桌面变化时按需执行规则">
          <div className="switch-row">
            <label className="switch-field">
              <span>启动时运行</span>
              <Switch
                checked={settings.runOnStartup}
                onChange={(runOnStartup) => setSetting({ runOnStartup })}
                aria-label="启动时运行"
              />
            </label>
            <label className="switch-field">
              <span>桌面变化时运行</span>
              <Switch
                checked={settings.runOnDesktopChanges}
                onChange={(runOnDesktopChanges) => setSetting({ runOnDesktopChanges })}
                aria-label="桌面变化时运行"
              />
            </label>
            <label className="switch-field">
              <span>重新分配已有项目</span>
              <Switch
                checked={settings.reassignExistingItems}
                onChange={(reassignExistingItems) =>
                  setSetting({ reassignExistingItems })
                }
                aria-label="重新分配已有项目"
              />
            </label>
          </div>
        </SettingRow>
        <SettingRow
          title="规则冲突"
          description={
            conflicts.length === 0
              ? "未发现规则冲突"
              : conflicts
                  .map((item) => `「${item.firstRuleTitle}」与「${item.secondRuleTitle}」`)
                  .join("；")
          }
        >
          <Tag color={conflicts.length === 0 ? "success" : "warning"}>
            {conflicts.length === 0 ? "无冲突" : `${conflicts.length} 组`}
          </Tag>
        </SettingRow>
      </SettingsSection>

      <SettingsSection>
        <div className="ai-entry-card">
          <div className="ai-entry-text">
            <div className="setting-row-title">AI 整理</div>
            <div className="setting-row-description">
              在独立工作台中选择桌面图标、查看 AI 分类过程与建议，再确认应用。
            </div>
          </div>
          <Button
            type="primary"
            icon={<IconSparkles size={15} />}
            onClick={() => {
              window.location.hash = "ai";
            }}
          >
            打开 AI 整理
          </Button>
        </div>
      </SettingsSection>

      <div className="rule-toolbar">
        <div className="rule-toolbar-group">
          <Button
            type="primary"
            icon={<IconPlus size={15} />}
            onClick={() => setEditing(newRule(rules.length))}
          >
            新建规则
          </Button>

          <div className="rule-icon-group">
            <Tooltip title="编辑规则">
              <Button
                type="text"
                icon={<IconPencil size={15} />}
                disabled={!singleSelection}
                onClick={() => {
                  const rule = sorted.find((item) => item.id === singleSelection);
                  if (rule) {
                    setEditing(structuredClone(rule));
                  }
                }}
                aria-label="编辑规则"
              />
            </Tooltip>
            <Tooltip title="复制规则">
              <Button
                type="text"
                icon={<IconCopy size={15} />}
                disabled={!singleSelection}
                onClick={() =>
                  singleSelection &&
                  void run("duplicate", async () => {
                    await api.duplicateOrganizationRule(singleSelection);
                    await load();
                  })
                }
                aria-label="复制规则"
              />
            </Tooltip>
            <span className="rule-icon-divider" aria-hidden="true" />
            <Tooltip title="删除选中的规则">
              <Button
                type="text"
                danger
                icon={<IconTrash size={15} />}
                disabled={selected.length === 0}
                onClick={() =>
                  void run("delete", async () => {
                    if (!await modal.confirm({
                      title: `删除选中的 ${selected.length} 条规则？`,
                      content: "已整理的桌面项目会保留原位。",
                      okButtonProps: { danger: true }, okText: "删除", cancelText: "取消",
                    })) return;
                    await api.deleteOrganizationRules(selected);
                    setSelected([]);
                    await load();
                  })
                }
                aria-label="删除规则"
              />
            </Tooltip>
          </div>

          <Button
            icon={<IconEye size={15} />}
            loading={busy === "preview"}
            onClick={() =>
              void run("preview", async () => {
                const { decisions, previewId } = await api.previewOrganization();
                if (decisions.length === 0) {
                  setPreview(null);
                  setNotice({ kind: "info", text: "没有匹配到需要整理的项目。" });
                  return;
                }

                setPreview(buildPreview(previewId, decisions));
              })
            }
          >
            预览
          </Button>
          {canUndo ? (
            <Button
              loading={busy === "undo"}
              onClick={() =>
                void run("undo", async () => {
                  await api.undoOrganization();
                  setNotice({ kind: "success", text: "已撤销上次整理" });
                  await load();
                })
              }
            >
              撤销上次整理
            </Button>
          ) : null}
        </div>
        <Button
          type="text"
          icon={<IconWand size={15} />}
          loading={busy === "defaults"}
          onClick={() =>
            void run("defaults", async () => {
              await api.installDefaultOrganizationRules();
              await load();
              setNotice({ kind: "success", text: "已安装默认规则" });
            })
          }
        >
          安装默认规则
        </Button>
      </div>

      {sorted.length === 0 ? (
        <div className="list-placeholder">
          <Empty description="还没有整理规则" image={Empty.PRESENTED_IMAGE_SIMPLE} />
        </div>
      ) : (
        <ul className="rule-list">
          {sorted.map((rule, index) => {
            const checked = selected.includes(rule.id);
            return (
              <li
                key={rule.id}
                draggable={armedId === rule.id}
                className={[
                  "rule-row",
                  checked ? "is-selected" : "",
                  rule.enabled ? "" : "is-off",
                  dragId === rule.id ? "is-dragging" : "",
                  dropAt === index ? "is-drop-before" : "",
                  dropAt === index + 1 && index === sorted.length - 1 ? "is-drop-after" : "",
                ]
                  .filter(Boolean)
                  .join(" ")}
                onDragStart={(event) => {
                  setDragId(rule.id);
                  event.dataTransfer.effectAllowed = "move";
                  event.dataTransfer.setData("text/plain", rule.id);
                }}
                onDragOver={(event) => {
                  // Rely on the payload, not React state: drag events can fire
                  // before the dragstart render commits.
                  if (!event.dataTransfer.types.includes("text/plain")) {
                    return;
                  }

                  event.preventDefault();
                  event.dataTransfer.dropEffect = "move";
                  const bounds = event.currentTarget.getBoundingClientRect();
                  const after = event.clientY > bounds.top + bounds.height / 2;
                  setDropAt(index + (after ? 1 : 0));
                }}
                onDrop={(event) => {
                  event.preventDefault();
                  const moving =
                    event.dataTransfer.getData("text/plain") || dragId;
                  const bounds = event.currentTarget.getBoundingClientRect();
                  const after = event.clientY > bounds.top + bounds.height / 2;
                  const target = dropAt ?? index + (after ? 1 : 0);
                  setDragId(null);
                  setDropAt(null);
                  setArmedId(null);
                  if (moving && target !== null) {
                    const ids = sorted.map((item) => item.id);
                    const from = ids.indexOf(moving);
                    if (from >= 0) {
                      ids.splice(from, 1);
                      ids.splice(target > from ? target - 1 : target, 0, moving);
                      commitOrder(ids);
                    }
                  }
                }}
                onDragEnd={() => {
                  setDragId(null);
                  setDropAt(null);
                  setArmedId(null);
                }}
              >
                <span
                  className="rule-grip"
                  role="button"
                  tabIndex={0}
                  aria-label={`拖动排序：${rule.title}，也可用上下方向键移动`}
                  title="拖动排序，或用上下方向键移动"
                  onPointerDown={() => setArmedId(rule.id)}
                  onKeyDown={(event) => {
                    if (event.key === "ArrowUp") {
                      event.preventDefault();
                      moveRule(rule.id, index - 1);
                    } else if (event.key === "ArrowDown") {
                      event.preventDefault();
                      moveRule(rule.id, index + 1);
                    }
                  }}
                >
                  <IconGripVertical size={14} aria-hidden="true" />
                </span>
                <Checkbox
                  checked={checked}
                  onChange={(event) =>
                    setSelected((current) =>
                      event.target.checked
                        ? [...current, rule.id]
                        : current.filter((id) => id !== rule.id),
                    )
                  }
                  aria-label="选择规则"
                />
                <span className="rule-index" aria-hidden="true">
                  {index + 1}
                </span>
                <Switch
                  className="rule-toggle"
                  checked={rule.enabled}
                  onChange={(enabled) =>
                    void run("toggle", async () => {
                      await api.saveOrganizationRule({ ...rule, enabled });
                      await load();
                    })
                  }
                  aria-label={`启用规则 ${rule.title}`}
                />
                <button
                  type="button"
                  className="rule-main"
                  onClick={() =>
                    setSelected((current) =>
                      current.includes(rule.id)
                        ? current.filter((id) => id !== rule.id)
                        : [...current, rule.id],
                    )
                  }
                >
                  <span className="rule-title">
                    {rule.title}
                    {rule.enabled ? null : <span className="rule-off-badge">已停用</span>}
                  </span>
                  <span className="rule-criteria">{describeCriteria(rule)}</span>
                </button>
                <span
                  className={`rule-destination is-${rule.action}`}
                  title={describeDestination(rule.action, rule.title, rule.resolvedTarget)}
                >
                  <DestinationIcon action={rule.action} />
                  <span className="rule-destination-text">
                    {describeDestination(rule.action, rule.title, rule.resolvedTarget)}
                  </span>
                </span>
              </li>
            );
          })}
        </ul>
      )}

      {preview ? (
        <SettingsSection title="整理预览">
          <div className="preview-toolbar">
            <span className="setting-row-description">{preview.summary}</span>
            <div className="inline-actions">
              <Button icon={<IconX size={14} />} onClick={() => setPreview(null)}>
                关闭
              </Button>
              <Button
                type="primary"
                loading={busy === "apply"}
                onClick={() =>
                  void run("apply", async () => {
                    const result = await api.applyOrganization(preview.previewId);
                    setPreview(null);
                    setNotice({
                      kind: "success",
                      text: `已分配 ${result.assigned} 项，保留 ${result.unassigned} 项，忽略 ${result.ignored} 项，无效目标 ${result.invalidTargets} 项`,
                    });
                    await load();
                  })
                }
              >
                确认整理
              </Button>
            </div>
          </div>
          {preview.sections.map((section) => (
            <div key={section.key} className="preview-section">
              <div className="preview-section-title">{section.title}</div>
              <ul className="preview-items">
                {section.items.map((item) => (
                  <li key={item.itemKey}>
                    <span>{item.itemName}</span>
                    <span className="preview-rule">由「{item.ruleTitle}」匹配</span>
                  </li>
                ))}
              </ul>
            </div>
          ))}
        </SettingsSection>
      ) : null}

      <RuleEditor
        rule={editing}
        boxes={boxes}
        busy={busy === "save"}
        onCancel={() => setEditing(null)}
        onSave={(rule) =>
          void run("save", async () => {
            await api.saveOrganizationRule(rule);
            setEditing(null);
            await load();
          })
        }
      />
    </div>
  );
}

function describeCriteria(rule: OrganizationRule): string {
  const parts: string[] = [];
  const pattern = rule.namePattern.trim();
  if (pattern.length > 0 && pattern !== "*") {
    parts.push(`名称 ${pattern}`);
  }

  if (rule.extensions.length > 0) {
    parts.push(`扩展名 ${rule.extensions.join(" · ")}`);
  } else if (rule.itemKinds.length === 1) {
    const kind = rule.itemKinds[0]!;
    parts.push(
      kind === "file"
        ? "所有文件"
        : kind === "folder"
          ? "所有文件夹"
          : kind === "shortcut"
            ? "所有快捷方式"
            : "所有系统项目",
    );
  } else if (rule.itemKinds.length > 1) {
    parts.push(
      rule.itemKinds
        .map((kind) => KIND_OPTIONS.find((option) => option.value === kind)?.label ?? kind)
        .join("、"),
    );
  }

  return parts.length === 0 ? "所有项目" : parts.join("；");
}

/** Mirrors the three destinations: a box, the desktop, or skipped entirely. */
function DestinationIcon({ action }: { action: OrganizationRuleAction }) {
  if (action === "keepUnassigned") {
    return <IconLayoutGrid size={12} aria-hidden="true" />;
  }

  if (action === "ignore") {
    return <IconBan size={12} aria-hidden="true" />;
  }

  return <IconFolder size={12} aria-hidden="true" />;
}

function newRule(index: number): OrganizationRule {
  return {
    id: globalThis.crypto.randomUUID(),
    title: "新规则",
    enabled: true,
    priority: index,
    itemKinds: [],
    namePattern: "*",
    extensions: [],
    action: "assignToBox",
    targetBoxId: null,
  };
}

function RuleEditor({
  rule,
  boxes,
  busy,
  onCancel,
  onSave,
}: {
  rule: OrganizationRule | null;
  boxes: Array<{ id: string; title: string }>;
  busy: boolean;
  onCancel: () => void;
  onSave: (rule: OrganizationRule) => void;
}) {
  const { api } = useSettings();
  const [resolved, setResolved] = useState<OrganizationDestination | null>();
  const [resolutionFailed, setResolutionFailed] = useState(false);
  const [draft, setDraft] = useState<OrganizationRule | null>(rule);
  const [extensions, setExtensions] = useState("");

  useEffect(() => {
    setDraft(rule ? structuredClone(rule) : null);
    setExtensions(rule ? rule.extensions.join(", ") : "");
  }, [rule]);

  const title = draft?.title.trim();
  const binding = draft?.targetBoxId ?? null;
  const action = draft?.action;
  useEffect(() => {
    setResolutionFailed(false);
    setResolved(undefined);
    if (!rule || !title || action !== "assignToBox") return;
    if (rule.action === action && rule.title === title && (rule.targetBoxId ?? null) === binding &&
        rule.resolvedTarget !== undefined) {
      setResolved(rule.resolvedTarget);
      return;
    }

    let active = true;
    const timer = setTimeout(() => {
      void api.resolveOrganizationRule({ ...rule, title, action, targetBoxId: binding })
        .then((target) => { if (active) setResolved(target); })
        .catch(() => { if (active) setResolutionFailed(true); });
    }, 160);
    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [api, rule, title, binding, action]);

  if (!draft) {
    return null;
  }

  const patch = (values: Partial<OrganizationRule>) =>
    setDraft((current) => (current ? { ...current, ...values } : current));

  return (
    <Modal
      open
      title={rule?.title ? `编辑规则 · ${rule.title}` : "新建规则"}
      okText="保存"
      cancelText="取消"
      confirmLoading={busy}
      onCancel={onCancel}
      onOk={() =>
        onSave({
          ...draft,
          extensions: extensions
            .split(/[,，\s]+/)
            .map((value) => value.trim().replace(/^\./, "").toLowerCase())
            .filter((value) => value.length > 0),
        })
      }
      width={560}
    >
      <div className="rule-editor">
        <label className="field">
          <span className="field-label">规则名称</span>
          <Input
            value={draft.title}
            maxLength={60}
            onChange={(event) => patch({ title: event.target.value })}
          />
        </label>
        <label className="field">
          <span className="field-label">名称匹配</span>
          <Input
            value={draft.namePattern}
            placeholder="例如 *.psd 或 项目*；* 表示全部"
            onChange={(event) => patch({ namePattern: event.target.value })}
          />
        </label>
        <label className="field">
          <span className="field-label">扩展名（逗号分隔，留空表示不限）</span>
          <Input
            value={extensions}
            placeholder="png, jpg, pdf"
            onChange={(event) => setExtensions(event.target.value)}
          />
        </label>
        <label className="field">
          <span className="field-label">项目类型（留空表示不限）</span>
          <Select<DesktopItemKind[]>
            mode="multiple"
            value={draft.itemKinds}
            options={KIND_OPTIONS as { value: DesktopItemKind; label: string }[]}
            onChange={(itemKinds) => patch({ itemKinds })}
            placeholder="所有类型"
          />
        </label>
        <label className="field">
          <span className="field-label">处理方式</span>
          <Select<OrganizationRuleAction>
            value={draft.action}
            options={ACTION_OPTIONS as { value: OrganizationRuleAction; label: string }[]}
            onChange={(action) => patch({ action })}
          />
        </label>
        {draft.action === "assignToBox" ? (
          <label className="field">
            <span className="field-label">目标盒子</span>
            <Select<string>
              value={draft.targetBoxId ?? ""}
              options={[
                { value: "", label: "按规则名称自动匹配" },
                ...boxes.map((box) => ({
                  value: box.id,
                  label: box.id === binding && resolved?.boxId === box.id
                    ? resolved.tabTitle ?? box.title : box.title,
                })),
              ]}
              onChange={(targetBoxId) => patch({ targetBoxId: targetBoxId || null })}
            />
            {(!binding || resolved?.boxId !== binding) && (
              <span className="setting-row-description" role="status">
                {!title ? "请输入规则名称" : resolutionFailed ? "无法确认去向，请重新选择目标盒子"
                  : resolved === undefined ? "正在确认去向…"
                  : describeDestination(draft.action, title, resolved)}
              </span>
            )}
          </label>
        ) : null}
      </div>
    </Modal>
  );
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
