import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Alert, Button, Input, Modal, Progress, Select, Spin, Switch, Tooltip } from "antd";
import {
  IconArrowLeft,
  IconBan,
  IconCheck,
  IconChecks,
  IconCircleCheck,
  IconAlertCircle,
  IconFolder,
  IconRefresh,
  IconSearch,
  IconSettings,
  IconSparkles,
  IconSquare,
  IconSquareDashed,
  IconFile,
} from "@tabler/icons-react";
import { OverlayScrollArea } from "../components/OverlayScrollArea";
import { SettingRow } from "../components/SettingsControls";
import { useSettings } from "../state/SettingsProvider";
import crabDeskIcon from "../assets/crabdesk-icon.png";
import type {
  AiClassificationSettings,
  AiConversationMessage,
  AiLabelSource,
  AiWorkbenchState,
} from "../ipc/types";

const LABEL_STYLES: Record<AiLabelSource, { className: string; icon: React.ReactNode }> = {
  none: { className: "is-none", icon: null },
  ai: { className: "is-ai", icon: <IconCheck size={11} /> },
  manual: { className: "is-manual", icon: <IconSparkles size={11} /> },
  excluded: { className: "is-excluded", icon: <IconBan size={11} /> },
  uncertain: { className: "is-uncertain", icon: <IconAlertCircle size={11} /> },
};

export function AiOrganizationPage({ onBack }: { onBack: () => void }) {
  const { api } = useSettings();
  const [state, setState] = useState<AiWorkbenchState | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [filter, setFilter] = useState("");
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const conversationRef = useRef<HTMLDivElement>(null);
  const grid = useRef<HTMLUListElement>(null);
  const [icons, setIcons] = useState<Record<string, string>>({});

  const load = useCallback(async () => {
    try {
      const next = await api.getAiWorkbench();
      setState(next);
      setSelected((current) => new Set(next.items.map((item) => item.itemKey)
        .filter((key) => current.size === 0 || current.has(key))));
    } catch (cause) {
      setError(describe(cause));
    }
  }, [api]);

  useEffect(() => {
    void load();
    return api.onAiWorkbenchChanged?.((next) => setState(next));
  }, [api, load]);

  // Only poll while the host is classifying. Never replay a submission.
  useEffect(() => {
    if (!state?.running || !api.pollAiWorkbench) return;
    const poll = api.pollAiWorkbench;
    let active = true;
    const timer = setTimeout(() => {
      void poll(state).then((next) => {
        if (active) setState(next);
      }).catch((cause) => {
        if (active) setError(describe(cause));
      });
    }, 400);
    return () => { active = false; clearTimeout(timer); };
  }, [api, state]);

  useEffect(() => {
    const node = conversationRef.current;
    if (node) {
      node.scrollTop = node.scrollHeight;
    }
  }, [state?.messages.length, state?.running]);

  const labelMap = useMemo(() => {
    const map = new Map<string, { label: string; source: AiLabelSource }>();
    for (const item of state?.labels ?? []) {
      map.set(item.itemKey, { label: item.label, source: item.source });
    }
    return map;
  }, [state?.labels]);

  const visibleItems = useMemo(() => {
    const query = filter.trim().toLowerCase();
    return (state?.items ?? []).filter((item) => {
      if (query.length === 0) {
        return true;
      }

      const label = labelMap.get(item.itemKey)?.label ?? "";
      return (
        item.displayName.toLowerCase().includes(query) ||
        label.toLowerCase().includes(query)
      );
    });
  }, [filter, labelMap, state?.items]);

  // Polling updates progress without changing the grid. Only ask the host for
  // icons that scroll into view, one bounded batch at a time.
  const visibleKeys = visibleItems.map((item) => item.itemKey).join("\0");
  useEffect(() => {
    const read = api.getAiIcons;
    if (!grid.current || !read) return;
    let disposed = false;
    let running = false;
    const pending = new Set<string>();
    const flush = async () => {
      if (running) return;
      running = true;
      while (pending.size && !disposed) {
        const keys = Array.from(pending).slice(0, 8);
        keys.forEach((key) => pending.delete(key));
        try {
          const batch = await read(keys);
          if (!disposed) setIcons((current) => ({ ...current, ...batch }));
        } catch {
          // Keep the file glyph if Explorer cannot resolve an icon.
        }
      }
      running = false;
    };
    const observer = new IntersectionObserver((entries) => {
      for (const entry of entries) {
        const key = (entry.target as HTMLElement).dataset.itemKey;
        if (!key) continue;
        if (!entry.isIntersecting) pending.delete(key);
        else {
          observer.unobserve(entry.target);
          pending.add(key);
        }
      }
      void flush();
    });
    grid.current.querySelectorAll("[data-item-key]").forEach((node) => observer.observe(node));
    return () => { disposed = true; observer.disconnect(); };
  }, [api, visibleKeys, state?.workspaceRevision]);

  const run = async (key: string, action: () => Promise<void>) => {
    if (busy) {
      return;
    }

    setBusy(key);
    setError(null);
    try {
      await action();
    } catch (cause) {
      await load();
      setError(describe(cause));
    } finally {
      setBusy(null);
    }
  };

  if (!state) {
    return (
      <div className="page">
        <div className="list-placeholder">
          {error ? <Alert type="error" message={error} action={<Button onClick={() => void load()}>重试</Button>} /> : <Spin />}
        </div>
      </div>
    );
  }

  const selectedKeys = state.items
    .filter((item) => selected.has(item.itemKey))
    .map((item) => item.itemKey);
  const reviewed = selectedKeys.filter((key) => labelMap.has(key));
  const labeledCount = reviewed.filter((key) => labelMap.get(key)?.label).length;
  const categories = categoryOptions(state);
  const summary = filter.trim()
    ? `已选择 ${selected.size} 项 · 匹配 ${visibleItems.length}/${state.items.length} 项`
    : `已选择 ${selected.size} / ${state.items.length} 项`;

  const toggle = (itemKey: string) => {
    setSelected((current) => {
      const next = new Set(current);
      if (next.has(itemKey)) {
        next.delete(itemKey);
      } else {
        next.add(itemKey);
      }
      return next;
    });
  };

  return (
    <div className="page ai-page">
      <div className="ai-header">
        <Button type="text" icon={<IconArrowLeft size={16} />} onClick={onBack} aria-label="返回整理规则" />
        <div>
          <h2 className="widget-title">AI 整理</h2>
          <p className="widget-subtitle">选择桌面图标，让 AI 按名称建议分类</p>
        </div>
      </div>

      {error ? (
        <Alert type="error" showIcon closable message={error} onClose={() => setError(null)}
          action={<Button onClick={() => { setError(null); void load(); }}>刷新状态</Button>} />
      ) : null}

      <div className="ai-layout">
        <section className="ai-panel ai-workspace">
          <header className="ai-workspace-head">
            <div>
              <div className="setting-row-title">桌面图标</div>
              <div className="setting-row-description">{summary}</div>
            </div>
            <div className="inline-actions">
              <Tooltip title="刷新桌面图标">
                <Button
                  size="small"
                  icon={<IconRefresh size={14} />}
                  loading={busy === "refresh"}
                  disabled={state.running}
                  onClick={() =>
                    void run("refresh", async () => {
                      const next = await api.refreshAiDesktop();
                      setState(next);
                      setSelected(new Set(next.items.map((item) => item.itemKey)));
                    })
                  }
                  aria-label="刷新桌面图标"
                />
              </Tooltip>
              <Tooltip title="选择全部桌面图标">
                <Button
                  size="small"
                  icon={<IconChecks size={14} />}
                  onClick={() =>
                    setSelected(new Set(state.items.map((item) => item.itemKey)))
                  }
                  aria-label="全选"
                />
              </Tooltip>
              <Tooltip title="清除全部选择">
                <Button
                  size="small"
                  icon={<IconSquareDashed size={14} />}
                  onClick={() => setSelected(new Set())}
                  aria-label="清除选择"
                />
              </Tooltip>
            </div>
          </header>

          <Input
            allowClear
            prefix={<IconSearch size={14} className="gallery-search-icon" />}
            placeholder="搜索图标名称或分类"
            value={filter}
            onChange={(event) => setFilter(event.target.value)}
            aria-label="搜索桌面图标"
          />

          <OverlayScrollArea className="ai-workspace-scroll" viewClassName="ai-workspace-view">
            {state.items.length === 0 ? (
              <div className="list-placeholder">
                <IconFolder size={28} stroke={1.2} />
                <span>当前没有位于桌面的可整理图标</span>
              </div>
            ) : visibleItems.length === 0 ? (
              <div className="list-placeholder">
                <IconSearch size={28} stroke={1.2} />
                <span>没有匹配「{filter.trim()}」的图标</span>
              </div>
            ) : (
              <ul className="ai-icon-grid" ref={grid}>
                {visibleItems.map((item) => {
                  const isSelected = selected.has(item.itemKey);
                  const label = labelMap.get(item.itemKey);
                  const icon = item.iconDataUrl ?? icons[item.itemKey];
                  return (
                    <li key={item.itemKey} data-item-key={icon ? undefined : item.itemKey}>
                      <div className={isSelected ? "ai-icon-card" : "ai-icon-card is-unselected"}>
                        <button
                          type="button"
                          className="ai-icon-target"
                          onClick={() => toggle(item.itemKey)}
                          aria-pressed={isSelected}
                          aria-label={`切换选择 ${item.displayName}`}
                        >
                          {icon ? (
                            <img src={icon} alt="" width={48} height={48} />
                          ) : (
                            <IconFile size={34} stroke={1.3} />
                          )}
                        </button>
                        <span className="ai-icon-name" title={item.displayName}>
                          {item.displayName}
                        </span>
                        <LabelChip
                          label={label?.label ?? ""}
                          source={label?.source ?? "none"}
                          disabled={!isSelected || state.running || !state.hasPreview || !label}
                          options={categories}
                          onChange={(value) =>
                            void run("label", async () => {
                              const next = await api.setAiItemLabel(item.itemKey, value, state.previewId);
                              setState(next);
                            })
                          }
                          itemName={item.displayName}
                        />
                      </div>
                    </li>
                  );
                })}
              </ul>
            )}
          </OverlayScrollArea>
        </section>

        <section className="ai-panel ai-conversation-panel">
          <header className="ai-conversation-head">
            <div className="ai-identity">
              <span className="ai-avatar" aria-hidden="true">
                <img src={crabDeskIcon} alt="" />
                <IconSparkles className="ai-avatar-badge" size={10} />
              </span>
              <div>
                <div className="ai-identity-name">CrabDesk AI</div>
                <div className="setting-row-description">桌面分类助手</div>
              </div>
            </div>
            <Button
              type="text"
              icon={<IconSettings size={16} />}
              disabled={state.running || !!busy}
              onClick={() => setSettingsOpen(true)}
              aria-label="打开 AI 设置"
            >
              设置
            </Button>
          </header>

          <OverlayScrollArea
            className="ai-conversation-scroll"
            viewClassName="ai-conversation"
            role="log"
            ariaLabel="AI 会话记录"
            viewRef={conversationRef}
          >
            {state.messages.map((message) => (
              <MessageBubble key={message.id} message={message} />
            ))}
          </OverlayScrollArea>

          <footer className="ai-composer">
            {state.progress ? (
              <Progress
                percent={
                  state.progress.indeterminate
                    ? 0
                    : (state.progress.completedItems / Math.max(1, state.progress.totalItems)) * 100
                }
                status={state.progress.indeterminate ? "active" : "normal"}
                size="small"
                showInfo={false}
              />
            ) : null}
            <div className="ai-status">{state.status}</div>
            <div className="ai-composer-actions">
              <Button
                type={state.hasPreview ? "default" : "primary"}
                icon={<IconSparkles size={15} />}
                loading={state.running && busy === "run"}
                disabled={state.running || selectedKeys.length === 0}
                onClick={() =>
                  void run("run", async () => {
                    const next = await api.runAiClassification(selectedKeys, state.workspaceRevision);
                    setState(next);
                  })
                }
              >
                {state.hasPreview ? "重新分类" : "开始 AI 分类"}
              </Button>
              <Button
                type={state.hasPreview ? "primary" : "default"}
                icon={<IconCheck size={15} />}
                disabled={!state.hasPreview || state.running || !labeledCount}
                loading={busy === "apply"}
                onClick={() =>
                  void run("apply", async () => {
                    const result = await api.applyAiWorkbench(reviewed, state.previewId);
                    const next = await api.getAiWorkbench();
                    setState(next);
                    setSelected(new Set(next.items.map((item) => item.itemKey)));
                    setError(null);
                    if (result.applied === 0) {
                      setError("没有可应用的分类结果。");
                    }
                  })
                }
              >
                确认应用
              </Button>
              {state.running ? (
                <Tooltip title="终止本次 AI 分类">
                  <Button
                    icon={<IconSquare size={14} />}
                    onClick={() => void run("cancel", async () => { await api.cancelAiClassification(); await load(); })}
                    aria-label="终止 AI 分类"
                  />
                </Tooltip>
              ) : null}
            </div>
            <div className="ai-composer-hint">
              {state.hasPreview
                ? `确认后将归入盒子 ${labeledCount} 项；未勾选与“不归类”的图标保留在桌面。`
                : "只发送图标名称，不上传文件内容或图片。分类完成后再确认应用。"}
            </div>
          </footer>
        </section>
      </div>

      <AiSettingsModal
        open={settingsOpen}
        onClose={() => { setSettingsOpen(false); void load(); }}
        api={api}
      />
    </div>
  );
}

function categoryOptions(state: AiWorkbenchState): string[] {
  if (state.categories) return state.categories;
  const set = new Set<string>();
  for (const label of state.labels) {
    if (label.label) {
      set.add(label.label);
    }
  }
  if (set.size === 0) {
    ["工作", "设计", "学习", "娱乐"].forEach((value) => set.add(value));
  }
  return Array.from(set);
}

function LabelChip({
  label,
  source,
  disabled,
  options,
  itemName,
  onChange,
}: {
  label: string;
  source: AiLabelSource;
  disabled: boolean;
  options: string[];
  itemName: string;
  onChange: (value: string) => void;
}) {
  const [open, setOpen] = useState(false);
  const style = LABEL_STYLES[source];
  const text = source === "uncertain" ? "待确认" : label || (source === "excluded" ? "不归类" : "");

  return (
    <div className="ai-chip-wrap">
      <button
        type="button"
        className={`ai-chip ${style.className}`}
        disabled={disabled}
        onClick={() => setOpen(true)}
        aria-label={`更改 ${itemName} 的分类`}
        title={text || "未分类"}
      >
        {style.icon}
        <span>{text || "—"}</span>
      </button>
      <Modal
        open={open}
        title={`${itemName} · 分类`}
        footer={null}
        onCancel={() => setOpen(false)}
        width={360}
      >
        <div className="ai-chip-options">
          {options.map((option) => (
            <Button
              key={option}
              block
              onClick={() => {
                onChange(option);
                setOpen(false);
              }}
            >
              {option}
            </Button>
          ))}
          <Button
            block
            danger
            onClick={() => {
              onChange("");
              setOpen(false);
            }}
          >
            不归类
          </Button>
        </div>
      </Modal>
    </div>
  );
}

function MessageBubble({ message }: { message: AiConversationMessage }) {
  if (message.role === "system") {
    return (
      <div className="ai-message is-system">
        <span>{message.text}</span>
        <span className="ai-message-time">{message.timeText}</span>
      </div>
    );
  }

  if (message.role === "user") {
    return (
      <div className="ai-message is-user">
        <div className="ai-user-bubble">{message.text}</div>
      </div>
    );
  }

  return (
    <div className={message.isError ? "ai-message is-assistant is-error" : "ai-message is-assistant"}>
      <div className="ai-message-identity">
        <span className="ai-avatar ai-avatar--small" aria-hidden="true">
          <img src={crabDeskIcon} alt="" />
          <IconSparkles className="ai-avatar-badge" size={8} />
        </span>
        <span className="ai-message-author">CrabDesk AI</span>
        <span className="ai-message-time">{message.timeText}</span>
        {message.isRunning ? <Spin size="small" /> : null}
      </div>

      <div className="ai-message-text">{message.text}</div>

      {message.activities.length > 0 ? (
        <details className="ai-activity" open={message.isRunning}>
          <summary>
            过程轨迹 · 已处理 {message.activities.filter((item) => item.state !== "running").length}/
            {message.activities.length} 项
          </summary>
          <ul>
            {message.activities.map((activity) => (
              <li key={activity.itemKey} className={`is-${activity.state}`}>
                <ActivityIcon state={activity.state} />
                <span className="ai-activity-name">{activity.itemName}</span>
              </li>
            ))}
          </ul>
        </details>
      ) : null}

      {message.resultGroups.length > 0 ? (
        <div className="ai-groups">
          {message.resultGroups.map((group) => (
            <div key={group.categoryName} className="ai-group">
              <div className="ai-group-head">
                {group.uncertain ? <IconAlertCircle size={12} /> : <IconFolder size={12} />}
                <span>{group.categoryName}</span>
                <span className="ai-group-count">{group.itemNames.length} 项</span>
              </div>
              <div className="ai-group-items">
                {group.itemNames.map((name) => (
                  <span key={name} className="ai-group-chip">
                    {name}
                  </span>
                ))}
              </div>
            </div>
          ))}
        </div>
      ) : null}

      {!message.isRunning && message.resultGroups.length > 0 && !message.isError ? (
        <div className="ai-success">
          <IconCircleCheck size={13} />
          <span>分类完成</span>
        </div>
      ) : null}

      {message.metricsText ? <div className="ai-meta">{message.metricsText}</div> : null}

      {message.resultJsonText ? (
        <details className="ai-json">
          <summary>分类结果 JSON</summary>
          <pre>{message.resultJsonText}</pre>
        </details>
      ) : null}
    </div>
  );
}

function ActivityIcon({ state }: { state: string }) {
  if (state === "running") {
    return <Spin size="small" />;
  }

  if (state === "classified") {
    return <IconCheck size={12} className="ai-activity-ok" />;
  }

  if (state === "uncertain") {
    return <IconAlertCircle size={12} className="ai-activity-warn" />;
  }

  return <IconSquare size={10} className="ai-activity-stop" />;
}

function AiSettingsModal({
  open,
  onClose,
  api,
}: {
  open: boolean;
  onClose: () => void;
  api: ReturnType<typeof useSettings>["api"];
}) {
  const { capabilities } = useSettings();
  const [settings, setSettings] = useState<AiClassificationSettings | null>(null);
  const [status, setStatus] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  const providers = capabilities?.webSearchProviders ?? [];
  const activeProvider =
    providers.find((provider) => provider.id === settings?.webSearchProvider) ??
    providers[0];

  useEffect(() => {
    if (!open) {
      return;
    }

    setSettings(null);
    setStatus(null);
    void api
      .getAiClassification()
      .then(setSettings)
      .catch((cause) => setStatus(describe(cause)));
  }, [api, open]);

  const patch = (values: Partial<AiClassificationSettings>) => {
    setSettings((current) => (current ? { ...current, ...values } : current));
  };

  const save = async () => {
    if (!settings) return;
    const { hasApiKey, webSearchHasApiKey, configuredProviders, ...values } = settings;
    const next = await api.setAiClassification(values);
    setSettings(next);
  };

  return (
    <Modal
      open={open}
      title="AI 整理设置"
      destroyOnClose
      onCancel={() => { if (!busy) { setSettings(null); onClose(); } }}
      cancelText="取消"
      okText="保存"
      okButtonProps={{ disabled: !settings || !!busy }}
      confirmLoading={busy === "save"}
      onOk={async () => {
        setBusy("save");
        try {
          await save();
          setSettings(null);
          onClose();
        } catch (cause) {
          setStatus(describe(cause));
        } finally {
          setBusy(null);
        }
      }}
      width={520}
    >
      {settings ? (
        <div className="ai-settings">
          <label className="field">
            <span className="field-label">接口地址</span>
            <Input
              value={settings.baseUrl}
              placeholder="OpenAI 兼容接口地址"
              onChange={(event) => patch({ baseUrl: event.target.value })}
            />
          </label>
          <label className="field">
            <span className="field-label">
              API Key（{settings.hasApiKey ? "已保存，输入新密钥可替换" : "尚未配置"}）
            </span>
            <Input.Password
              placeholder={settings.hasApiKey ? "输入新密钥以替换" : "输入 API Key"}
              autoComplete="new-password"
              value={settings.apiKey ?? ""}
              onChange={(event) => patch({ apiKey: event.target.value || undefined })}
            />
          </label>
          <label className="field">
            <span className="field-label">模型</span>
            <Input
              value={settings.model}
              placeholder="输入模型名称"
              onChange={(event) => patch({ model: event.target.value })}
            />
          </label>
          <label className="field">
            <span className="field-label">分类标签（逗号分隔）</span>
            <Input
              value={settings.categoryLabels}
              onChange={(event) => patch({ categoryLabels: event.target.value })}
            />
          </label>
          <label className="field">
            <span className="field-label">自定义提示词</span>
            <Input.TextArea
              value={settings.customPrompt}
              autoSize={{ minRows: 2, maxRows: 4 }}
              onChange={(event) => patch({ customPrompt: event.target.value })}
            />
          </label>

          <div className="ai-settings-divider" />
          <label className="field field--row">
            <span>
              <span className="field-label">联网辅助识别</span>
              <span className="field-hint">
                待确认的图标会先用搜索补充公开信息，再交给模型判断
              </span>
            </span>
            <Switch
              checked={settings.webSearchEnabled}
              onChange={(webSearchEnabled) => patch({ webSearchEnabled })}
              aria-label="联网辅助识别"
            />
          </label>

          {settings.webSearchEnabled ? (
            <>
              <label className="field">
                <span className="field-label">搜索供应商</span>
                <Select<string>
                  value={settings.webSearchProvider}
                  options={providers.map((provider) => ({
                    value: provider.id,
                    label: provider.displayName,
                  }))}
                  onChange={(webSearchProvider) => patch({
                    webSearchProvider, webSearchApiKey: undefined,
                    webSearchHasApiKey: settings.configuredProviders?.includes(webSearchProvider) ?? false,
                  })}
                />
                {activeProvider ? (
                  <span className="field-hint">
                    {activeProvider.hint}{" "}
                    <a href={activeProvider.consoleUrl} target="_blank" rel="noreferrer">
                      获取密钥
                    </a>
                  </span>
                ) : null}
              </label>

              {activeProvider?.requiresEndpoint ? (
                <label className="field">
                  <span className="field-label">搜索实例地址</span>
                  <Input
                    value={settings.webSearchEndpoint}
                    placeholder="https://searxng.example.com"
                    onChange={(event) => patch({ webSearchEndpoint: event.target.value })}
                  />
                  <span className="field-hint">需要实例允许 JSON 输出；仅接受 https 地址。</span>
                </label>
              ) : null}

              {activeProvider?.requiresApiKey !== false ? (
                <label className="field">
                  <span className="field-label">
                    {activeProvider?.displayName ?? "搜索服务"} API Key
                    {settings.webSearchHasApiKey ? "（已保存，输入新密钥可替换）" : "（尚未配置）"}
                  </span>
                  <Input.Password
                    placeholder={
                      settings.webSearchHasApiKey ? "输入新密钥以替换" : "输入搜索服务 API Key"
                    }
                    autoComplete="new-password"
                    value={settings.webSearchApiKey ?? ""}
                    onChange={(event) => patch({ webSearchApiKey: event.target.value || undefined })}
                  />
                  <span className="field-hint">
                    每个供应商的密钥分别保存，切换供应商不会覆盖其他密钥。
                  </span>
                </label>
              ) : null}
            </>
          ) : null}

          <SettingRow title="连接测试" description="先保存当前配置，再验证模型连接">
            <Button
              loading={busy === "test"}
              onClick={async () => {
                setBusy("test");
                try {
                  await save();
                  const result = await api.testAiConnection();
                  setStatus(result.message);
                } catch (cause) {
                  setStatus(describe(cause));
                } finally {
                  setBusy(null);
                }
              }}
            >
              测试连接
            </Button>
          </SettingRow>
          {status ? <Alert type="info" showIcon message={status} /> : null}
        </div>
      ) : (
        status ? <Alert type="error" message={status} /> : <Spin />
      )}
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
