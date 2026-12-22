import { useCallback, useEffect, useMemo, useState } from "react";
import {
  Alert,
  Button,
  Empty,
  Input,
  Modal,
  Segmented,
  Select,
  Spin,
  Switch,
} from "antd";
import {
  IconAlertCircle,
  IconArrowLeft,
  IconBrush,
  IconCheck,
  IconChevronDown,
  IconFiles,
  IconLayoutDashboard,
  IconPencil,
  IconPlus,
  IconRefresh,
  IconSearch,
  IconTrash,
} from "@tabler/icons-react";
import {
  ColorRow,
  SettingRow,
  SettingsSection,
  SliderRow,
  ToggleRow,
  UnitNumberField,
} from "../components/SettingsControls";
import { WidgetPreview } from "../components/WidgetPreview";
import { useSettings } from "../state/SettingsProvider";
import { useWorkspacePage, type WorkspacePageProps } from "../state/useWorkspacePage";
import type {
  MonitorOption,
  NetworkDisplayMode,
  ThemeMode,
  WidgetBackgroundMaterial,
  WidgetCatalogItem,
  WidgetColorTheme,
  WidgetKind,
  WidgetPlacement,
  WidgetSize,
  WidgetSummary,
  WidgetUpdatePatch,
} from "../ipc/types";

type View = "overview" | "editor" | "appearance";
type GalleryFilter = "all" | "added" | "missing";

const SIZE_OPTIONS: Record<WidgetKind, ReadonlyArray<{ value: WidgetSize; label: string }>> = {
  clock: [size("medium", "中号"), size("landscape", "横向")],
  calendar: [size("medium", "中号"), size("large", "大号")],
  note: [size("medium", "中号"), size("large", "大号"), size("custom", "自定义")],
  todo: [size("medium", "中号"), size("large", "大号"), size("custom", "自定义")],
  translation: [size("large", "大号")],
  weather: [size("medium", "中号"), size("large", "大号")],
  performance: [size("medium", "中号"), size("large", "大号")],
  network: [size("large", "大号"), size("small", "仅速度"), size("wide", "宽条")],
  controlCenter: [size("panel", "面板")],
  lyrics: [size("large", "大号"), size("panel", "面板"), size("custom", "自定义")],
  fileShelf: [size("medium", "中号"), size("large", "大号")],
};

const MATERIAL_OPTIONS: ReadonlyArray<{ value: WidgetBackgroundMaterial; label: string }> = [
  { value: "solid", label: "实色" },
  { value: "acrylic", label: "亚克力" },
];

const THEME_OPTIONS: ReadonlyArray<{ value: WidgetColorTheme; label: string }> = [
  { value: "signature", label: "组件特色" },
  { value: "light", label: "浅色" },
  { value: "dark", label: "深色" },
];

const NETWORK_MODE_OPTIONS: ReadonlyArray<{ value: NetworkDisplayMode; label: string }> = [
  { value: "details", label: "完整信息" },
  { value: "speeds", label: "仅上下行速度" },
  { value: "curve", label: "速度与曲线" },
];

function size(value: WidgetSize, label: string) {
  return { value, label };
}

export function WidgetsPage(props: WorkspacePageProps) {
  const { snapshot, api, set } = useSettings();
  const [catalog, setCatalog] = useState<WidgetCatalogItem[] | null>(null);
  const [shelf, setShelf] = useState<WidgetSummary | null>(null);
  const [shelfExpanded, setShelfExpanded] = useState(false);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [view, setView] = useState<View>("overview");
  const [search, setSearch] = useState("");
  const [filter, setFilter] = useState<GalleryFilter>("all");
  const [monitors, setMonitors] = useState<MonitorOption[]>([]);
  const [pendingRemove, setPendingRemove] = useState<WidgetSummary | null>(null);

  const load = useCallback(async (preferredId?: string, fromHost = false) => {
    const [items, monitorList] = await Promise.all([api.listWidgets(), api.getMonitors()]);
    const cards = items.filter(item => item.kind !== "fileShelf");
    setCatalog(cards);
    setShelf(items.find(item => item.kind === "fileShelf")?.instance ?? null);
    setMonitors(monitorList);
    if (fromHost) {
      const requested = preferredId ? cards.find((item) => item.instance?.id === preferredId)?.instance : null;
      setSelectedId(requested?.id ?? null);
      setView(requested ? "editor" : "overview");
      setPendingRemove(null);
    }
  }, [api]);
  const { busy, run, error, setError } = useWorkspacePage(load, props);

  const selected = useMemo(
    () => catalog?.find((item) => item.instance?.id === selectedId)?.instance ?? null,
    [catalog, selectedId],
  );

  useEffect(() => {
    if (view === "editor" && catalog && !selected) setView("overview");
  }, [view, catalog, selected]);

  const visible = useMemo(() => {
    if (!catalog) {
      return [];
    }

    const query = search.trim().toLowerCase();
    return catalog.filter((item) => {
      const added = item.instance !== null;
      const matchesFilter =
        filter === "all" || (filter === "added" ? added : !added);
      const matchesQuery =
        query.length === 0 ||
        item.name.toLowerCase().includes(query) || item.instance?.title.toLowerCase().includes(query) ||
        item.description.toLowerCase().includes(query);
      return matchesFilter && matchesQuery;
    });
  }, [catalog, filter, search]);

  const replaceWidget = (widget: WidgetSummary) => {
    setCatalog((current) =>
      current?.map((item) =>
        item.instance?.id === widget.id ? { ...item, instance: widget } : item,
      ) ?? null,
    );
  };

  const update = (patch: WidgetUpdatePatch) => {
    if (!selected) {
      return;
    }

    const id = selected.id;
    void run("update", async () => replaceWidget(await api.updateWidget(id, patch)));
  };

  const updateShelf = (fileShelf: NonNullable<WidgetUpdatePatch["fileShelf"]>) =>
    void run("fileShelf", async () => {
      if (shelf) setShelf(await api.updateWidget(shelf.id, { fileShelf }));
      else if (fileShelf.floatingEnabled) setShelf(await api.addWidget("fileShelf"));
    });

  if (!snapshot) {
    return null;
  }

  return (
    <div className={view === "overview" ? "page page--wide widget-overview" : "page page--wide"}>
      {error ? (
        <Alert type="error" showIcon closable message={error} onClose={() => setError(null)} />
      ) : null}

      <div className="widget-header">
        <div className="widget-header-text">
          {view !== "overview" ? (
            <Button
              type="text"
              icon={<IconArrowLeft size={16} />}
              onClick={() => setView("overview")}
              aria-label="返回小组件"
            />
          ) : null}
          <div>
            <h2 className="widget-title">
              {view === "overview" ? "小组件" : view === "appearance" ? "组件外观" : selected?.title || kindName(selected?.kind)}
            </h2>
            <p className="widget-subtitle">
              {view === "overview"
                ? `已添加 ${catalog?.filter(item => item.instance).length ?? 0} 个组件`
                : view === "appearance"
                  ? "组件中心、圆角与亚克力统一设置"
                  : "更改自动保存"}
            </p>
          </div>
        </div>
        {view === "overview" ? (
          <Button
            icon={<IconBrush size={15} />}
            onClick={() => setView("appearance")}
          >
            外观设置
          </Button>
        ) : null}
      </div>

      {catalog === null ? (
        <div className="list-placeholder">
          <Spin />
        </div>
      ) : view === "overview" ? (
        <>
          <div className="widget-tools">
            <div className="widget-tool">
              <IconLayoutDashboard size={21} stroke={1.7} />
              <div>
                <strong>组件中心</strong>
                <div className="setting-row-description">单击托盘图标，集中查看组件</div>
              </div>
              <Switch checked={snapshot.widgetAppearance.centerEnabled}
                onChange={(centerEnabled) => void set("widgetAppearance", { centerEnabled })}
                aria-label="启用组件中心" />
            </div>
            <div className="widget-tool">
              <IconFiles size={21} stroke={1.7} />
              <div>
                <strong>文件中转站</strong>
                <div className="setting-row-description">
                  {shelf?.fileShelf.floatingEnabled
                    ? `全局悬浮 · 已暂存 ${shelf.fileShelf.itemCount} 个文件`
                    : "拖入文件暂存，关闭后保留列表"}
                </div>
              </div>
              {shelf?.fileShelf.floatingEnabled && (
                <Button type="text" size="small" icon={<IconChevronDown size={16} />}
                  aria-label="中转站设置" aria-expanded={shelfExpanded}
                  onClick={() => setShelfExpanded(value => !value)} />
              )}
              <Switch checked={shelf?.fileShelf.floatingEnabled ?? false}
                loading={busy === "fileShelf"} aria-label="文件中转站"
                onChange={(floatingEnabled) => {
                  if (floatingEnabled) setShelfExpanded(true);
                  updateShelf({ floatingEnabled });
                }} />
            </div>
            {shelf?.fileShelf.floatingEnabled && shelfExpanded && (
              <div className="widget-shelf-options">
                <ToggleRow title="贴边自动收起" checked={shelf.fileShelf.autoHide}
                  onChange={(autoHide) => updateShelf({ autoHide })} />
                <SettingRow title="新文件的收集方式">
                  <Select<"reference" | "copy">
                    value={shelf.fileShelf.mode}
                    options={[
                      { value: "reference", label: "引用原文件" },
                      { value: "copy", label: "复制到中转站" },
                    ]}
                    onChange={(mode) => updateShelf({ mode })}
                    aria-label="中转站收集方式"
                  />
                </SettingRow>
              </div>
            )}
          </div>

          <div className="gallery-toolbar">
            <Segmented
              value={filter}
              onChange={(value) => setFilter(value as GalleryFilter)}
              options={[
                { value: "all", label: "全部" },
                { value: "added", label: "已添加" },
                { value: "missing", label: "未添加" },
              ]}
            />
            <Input allowClear prefix={<IconSearch size={16} stroke={1.7} aria-hidden />}
              placeholder="搜索组件" value={search}
              onChange={(event) => setSearch(event.target.value)} aria-label="搜索组件" />
            <Button icon={<IconRefresh size={16} />} title="刷新" aria-label="刷新"
              loading={busy === "load"} onClick={() => void run("load", load)} />
          </div>

          {visible.length === 0 ? (
            <div className="list-placeholder">
              <Empty
                description={
                  search.trim()
                    ? "没有匹配的组件"
                    : filter === "added"
                      ? "还没有已添加的组件"
                      : "所有组件均已添加"
                }
                image={Empty.PRESENTED_IMAGE_SIMPLE}
              />
            </div>
          ) : (
            <ul className="widget-gallery">
              {visible.map((item) => (
                <li key={item.instance?.id ?? item.kind}>
                  <GalleryTile
                    item={item}
                    busy={busy === `add:${item.kind}`}
                    onOpen={() => {
                      if (item.instance) {
                        setSelectedId(item.instance.id);
                        setView("editor");
                      }
                    }}
                    onAdd={() =>
                      void run(`add:${item.kind}`, async () => {
                        const created = await api.addWidget(item.kind);
                        await load();
                        setSelectedId(created.id);
                        setView("editor");
                      })
                    }
                  />
                </li>
              ))}
            </ul>
          )}
        </>
      ) : view === "appearance" ? (
        <WidgetAppearanceView />
      ) : selected ? (
        <WidgetEditor
          key={selected.id}
          widget={selected}
          monitors={monitors}
          busy={busy}
          onUpdate={update}
          onRemove={() => setPendingRemove(selected)}
        />
      ) : (
        <div className="list-placeholder">选择一个组件开始编辑</div>
      )}

      <Modal
        open={pendingRemove !== null}
        title="移除组件"
        okText="移除"
        okButtonProps={{ danger: true }}
        cancelText="取消"
        confirmLoading={busy === "remove"}
        onCancel={() => setPendingRemove(null)}
        onOk={() =>
          void run("remove", async () => {
            const target = pendingRemove;
            setPendingRemove(null);
            if (target) {
              await api.removeWidget(target.id);
              await load();
              setView("overview");
            }
          })
        }
      >
        <p className="modal-text">
          移除“{pendingRemove?.title || kindName(pendingRemove?.kind)}”？
          组件内的便签或待办内容会一起删除。
        </p>
      </Modal>
    </div>
  );
}

function GalleryTile({
  item,
  busy,
  onOpen,
  onAdd,
}: {
  item: WidgetCatalogItem;
  busy: boolean;
  onOpen: () => void;
  onAdd: () => void;
}) {
  const added = item.instance !== null;
  const sample = item.instance ?? catalogSample(item.kind);

  return (
    <button type="button" className={added ? "widget-tile is-added" : "widget-tile"}
      disabled={busy} onClick={added ? onOpen : onAdd}
      aria-label={`${added ? "编辑" : "添加"}${item.instance?.title || item.name}`}>
      <WidgetPreview widget={sample} compact />
      <div className="widget-tile-footer">
        <div className="widget-tile-text">
          <strong>{item.instance?.title || item.name}</strong>
          <span>{added
            ? <><IconCheck size={13} stroke={2.3} />{item.instance?.placement === "center" ? "组件中心" : "已添加到桌面"}</>
            : item.description}</span>
        </div>
        <span className="widget-tile-action">
          {busy ? <Spin size="small" /> : added ? <IconPencil size={15} /> : <IconPlus size={16} />}
          {added ? "编辑" : "添加"}
        </span>
      </div>
    </button>
  );
}

function WidgetEditor({
  widget,
  monitors,
  busy,
  onUpdate,
  onRemove,
}: {
  widget: WidgetSummary;
  monitors: MonitorOption[];
  busy: string | null;
  onUpdate: (patch: WidgetUpdatePatch) => void;
  onRemove: () => void;
}) {
  const { snapshot } = useSettings();
  const sizeOptions = SIZE_OPTIONS[widget.kind].filter(({ value }) =>
    widget.kind !== "network" || (widget.network.displayMode === "speeds" ? value !== "large" : value === "large"),
  );
  const customSize = widget.size === "custom";

  return (
    <div className="widget-editor">
      <aside className="widget-editor-preview">
        <div className="widget-editor-preview-title">组件预览</div>
        <div className="widget-editor-preview-stage">
          <WidgetPreview widget={widget} />
        </div>
        <div className="widget-editor-preview-meta">
          <div className="widget-editor-preview-name">{widget.title || kindName(widget.kind)}</div>
          <div className="setting-row-description">
            {widget.placement === "center" ? "组件中心" : "桌面"} · {sizeOptions.find(option => option.value === widget.size)?.label ?? "自定义"}
          </div>
        </div>
      </aside>

      <div className="widget-editor-body">
        <SettingsSection title="位置与尺寸">
          <SettingRow title="组件位置" description="桌面摆放或收进组件中心">
            <Select<WidgetPlacement>
              className="control-select"
              value={widget.placement === "center" ? "center" : "desktop"}
              options={[
                { value: "desktop", label: "桌面" },
                { value: "center", label: "组件中心", disabled: !snapshot?.widgetAppearance.centerEnabled },
              ]}
              onChange={(placement) => onUpdate({ placement })}
              aria-label="组件位置"
            />
          </SettingRow>
          <SettingRow title="尺寸" description="组件在桌面上的占位规格">
            <Select<WidgetSize>
              className="control-select"
              value={widget.size}
              options={sizeOptions as { value: WidgetSize; label: string }[]}
              onChange={(value) => onUpdate({ size: value })}
              aria-label="组件尺寸"
            />
          </SettingRow>
          {customSize ? (
            <SettingRow title="自定义尺寸" description="也可直接拖动桌面组件边缘调整">
              <div className="inline-fields">
                <UnitNumberField
                  label="宽"
                  min={180}
                  value={widget.bounds.width}
                  onChange={(value) =>
                    onUpdate({ bounds: { width: value } })
                  }
                  ariaLabel="组件宽度"
                />
                <UnitNumberField
                  label="高"
                  min={120}
                  value={widget.bounds.height}
                  onChange={(value) =>
                    onUpdate({ bounds: { height: value } })
                  }
                  ariaLabel="组件高度"
                />
              </div>
            </SettingRow>
          ) : null}
          <SettingRow title="显示器" description={widget.monitorId || "未指定"}>
            <Select<string>
              className="control-select"
              value={widget.monitorId}
              disabled={widget.placement === "center"}
              options={monitors.map((monitor) => ({
                value: monitor.id,
                label: monitor.label,
              }))}
              onChange={(monitorId) => onUpdate({ monitorId })}
              aria-label="组件显示器"
            />
          </SettingRow>
          <ToggleRow
            title="锁定位置"
            description="锁定后禁止拖动和调整尺寸"
            checked={widget.isLocked}
            onChange={(isLocked) => onUpdate({ isLocked })}
          />
        </SettingsSection>

        <WidgetSpecificSettings
          widget={widget}
          busy={busy}
          onUpdate={onUpdate}
        />

        <SettingsSection title="外观风格">
          <SettingRow title="背景材质" description="亚克力保留系统模糊，实色使用纯色面板">
            <Select<WidgetBackgroundMaterial>
              className="control-select"
              value={widget.backgroundMaterial}
              disabled={widget.kind === "lyrics"}
              options={MATERIAL_OPTIONS as { value: WidgetBackgroundMaterial; label: string }[]}
              onChange={(backgroundMaterial) => onUpdate({ backgroundMaterial })}
              aria-label="组件背景材质"
            />
          </SettingRow>
          <SettingRow title="配色主题" description="内容区域的黑白与强调色">
            <Select<WidgetColorTheme>
              className="control-select"
              value={widget.colorTheme}
              options={THEME_OPTIONS as { value: WidgetColorTheme; label: string }[]}
              onChange={(colorTheme) => onUpdate({ colorTheme })}
              aria-label="组件配色主题"
            />
          </SettingRow>
        </SettingsSection>

        <SettingsSection title="字体设置">
          <SettingRow title="文字大小" description="相对组件默认字号的百分比">
            <div className="inline-fields">
              <UnitNumberField
                label="%"
                side="after"
                min={75}
                max={150}
                value={widget.typography.fontScale}
                onChange={(value) =>
                  onUpdate({ typography: { fontScale: value } })
                }
                ariaLabel="组件文字大小"
              />
            </div>
          </SettingRow>
          <ToggleRow
            title="斜体"
            checked={widget.typography.italic}
            onChange={(italic) => onUpdate({ typography: { italic } })}
          />
        </SettingsSection>

        <SettingsSection title="卡片设置">
          <SettingRow title="卡片名称" description="留空使用组件默认名称">
            <Input
              className="control-input"
              key={widget.title}
              defaultValue={widget.title}
              maxLength={80}
              placeholder={kindName(widget.kind)}
              onBlur={(event) => {
                const title = event.target.value.trim();
                if (title !== widget.title) onUpdate({ title });
              }}
              onPressEnter={(event) => event.currentTarget.blur()}
              aria-label="组件名称"
            />
          </SettingRow>
          <SettingRow title="移除组件" description="组件内的便签和待办内容会一起删除">
            <Button danger icon={<IconTrash size={15} />} onClick={onRemove}>
              移除
            </Button>
          </SettingRow>
        </SettingsSection>
      </div>
    </div>
  );
}

function WidgetSpecificSettings({
  widget,
  busy,
  onUpdate,
}: {
  widget: WidgetSummary;
  busy: string | null;
  onUpdate: (patch: WidgetUpdatePatch) => void;
}) {
  const { api } = useSettings();
  const [newKey, setNewKey] = useState("");
  const [lyricsDraft, setLyricsDraft] = useState<WidgetUpdatePatch["lyrics"]>();
  switch (widget.kind) {
    case "clock":
      return (
        <SettingsSection title="表盘显示">
          <ToggleRow
            title="24 小时制"
            checked={widget.clock.use24HourClock}
            onChange={(use24HourClock) => onUpdate({ clock: { use24HourClock } })}
          />
          <ToggleRow
            title="显示秒针"
            checked={widget.clock.showSeconds}
            onChange={(showSeconds) => onUpdate({ clock: { showSeconds } })}
          />
        </SettingsSection>
      );
    case "note":
      return (
        <SettingsSection title="便签内容">
          <Alert
            type="info"
            showIcon
            icon={<IconAlertCircle size={16} />}
            message="在桌面卡片内直接编辑"
            description="点击桌面便签正文即可编辑，内容自动保存；Enter 换行，点击其他区域结束编辑。"
          />
          <div className="note-preview-text">{widget.text || "（便签为空）"}</div>
        </SettingsSection>
      );
    case "todo":
      return (
        <TodoSettings widget={widget} busy={busy} onUpdate={onUpdate} />
      );
    case "translation":
      return (
        <SettingsSection title="AI 接口">
          <Alert
            type="info"
            showIcon
            message="接口与密钥在本机保存"
            description="支持 OpenAI 兼容接口。修改后自动保存，密钥不会从宿主导出。"
          />
          <SettingRow title="接口地址" description={widget.translation.baseUrl || "未配置"}>
            <Input
              className="control-input"
              defaultValue={widget.translation.baseUrl}
              placeholder="https://api.example.com/v1"
              onBlur={(event) =>
                onUpdate({ translation: { baseUrl: event.target.value.trim() } })
              }
              aria-label="翻译接口地址"
            />
          </SettingRow>
          <SettingRow
            title="API Key"
            description={widget.translation.hasApiKey ? "已配置（不会显示明文）" : "尚未配置，本地模型可留空"}
          >
            <Input.Password
              className="control-input"
              placeholder={widget.translation.hasApiKey ? "输入新密钥以替换" : "本地模型可留空"}
              autoComplete="new-password"
              value={newKey}
              onChange={(event) => setNewKey(event.target.value)}
              onBlur={() => {
                if (newKey.trim()) onUpdate({ translation: { apiKey: newKey.trim() } });
                setNewKey("");
              }}
              aria-label="翻译 API Key"
            />
          </SettingRow>
          <SettingRow title="模型" description={widget.translation.model || "未配置"}>
            <Input
              className="control-input"
              defaultValue={widget.translation.model}
              placeholder="输入模型名称"
              onBlur={(event) => onUpdate({ translation: { model: event.target.value.trim() } })}
              aria-label="翻译模型"
            />
          </SettingRow>
          <SettingRow title="目标语言" description={widget.translation.targetLanguage}>
            <Input
              className="control-input"
              defaultValue={widget.translation.targetLanguage}
              onBlur={(event) =>
                onUpdate({ translation: { targetLanguage: event.target.value.trim() } })
              }
              aria-label="翻译目标语言"
            />
          </SettingRow>
          <ToggleRow
            title="复用翻译会话"
            description="连续翻译时保留上下文，保持术语和表达一致"
            checked={widget.translation.reuseConversation}
            onChange={(reuseConversation) => onUpdate({ translation: { reuseConversation } })}
          />
          <SettingRow title="闲置后新建会话" description="达到闲置时间后，下次翻译将新建会话">
            <UnitNumberField
              label="分钟"
              side="after"
              min={1}
              max={1440}
              value={widget.translation.conversationIdleMinutes}
              onChange={(value) =>
                onUpdate({ translation: { conversationIdleMinutes: value } })
              }
              ariaLabel="翻译会话闲置分钟数"
            />
          </SettingRow>
        </SettingsSection>
      );
    case "network":
      return (
        <SettingsSection title="网络设置">
          <SettingRow title="显示样式" description="卡片呈现的信息密度">
            <Select<NetworkDisplayMode>
              className="control-select"
              value={widget.network.displayMode}
              options={NETWORK_MODE_OPTIONS as { value: NetworkDisplayMode; label: string }[]}
              onChange={(displayMode) => onUpdate({ network: { displayMode } })}
              aria-label="网络显示样式"
            />
          </SettingRow>
          <SettingRow title="进程排行" description="显示当前流量最高的三个进程">
            <Select<"download" | "upload">
              className="control-select"
              value={widget.network.processSort}
              options={[
                { value: "download", label: "按下载排序" },
                { value: "upload", label: "按上传排序" },
              ]}
              onChange={(processSort) => onUpdate({ network: { processSort } })}
              aria-label="网络进程排序"
            />
          </SettingRow>
          <SettingRow title="延迟测量目标" description="IP 或主机名；留空使用默认网关">
            <Input
              className="control-input"
              defaultValue={widget.network.latencyTarget}
              placeholder="1.1.1.1"
              onBlur={(event) =>
                onUpdate({ network: { latencyTarget: event.target.value.trim() } })
              }
              aria-label="延迟测量目标"
            />
          </SettingRow>
          <Alert
            type="info"
            showIcon
            message="进程统计需要管理员权限"
            description="统计全部网卡的 TCP/UDP 流量；未以管理员身份运行时进程排行显示为空。"
          />
        </SettingsSection>
      );
    case "lyrics": {
      const lyrics = { ...widget.lyrics, ...lyricsDraft };
      const ink: "auto" | "light" | "dark" =
        lyrics.lightText === true ? "light" : lyrics.lightText === false ? "dark" : "auto";

      return (
        <>
          <SettingsSection title="歌词显示">
            <SliderRow
              title="当前行字号"
              value={lyrics.fontSize}
              min={14}
              max={48}
              step={2}
              unit=" px"
              onChange={(fontSize) => setLyricsDraft({ fontSize })}
              onChangeComplete={(fontSize) => {
                setLyricsDraft(undefined);
                onUpdate({ lyrics: { fontSize } });
              }}
            />
            <SliderRow
              title="行间距"
              description="相对于当前行字号，显示行数随组件高度自动调整"
              value={lyrics.lineSpacing}
              min={1}
              max={3}
              step={0.05}
              unit=" 倍"
              decimals={2}
              onChange={(lineSpacing) => setLyricsDraft({ lineSpacing })}
              onChangeComplete={(lineSpacing) => {
                setLyricsDraft(undefined);
                onUpdate({ lyrics: { lineSpacing } });
              }}
            />
            <SettingRow title="文字颜色" description="自动依据背景亮度选择黑白">
              <Select<"auto" | "light" | "dark">
                className="control-select"
                value={ink}
                options={[
                  { value: "auto", label: "自动" },
                  { value: "light", label: "浅色" },
                  { value: "dark", label: "深色" },
                ]}
                onChange={(value) =>
                  onUpdate({
                    lyrics: { lightText: value === "auto" ? null : value === "light" },
                  })
                }
                aria-label="歌词文字颜色"
              />
            </SettingRow>
            <ToggleRow
              title="逐字覆盖动画"
              description="按歌词时间轴点亮每个字；仅有逐行时间轴时突出显示当前句"
              checked={lyrics.wordHighlight}
              onChange={(wordHighlight) => onUpdate({ lyrics: { wordHighlight } })}
            />
            <ToggleRow
              title="透明背景"
              description="关闭时使用组件亚克力背景"
              checked={lyrics.transparentBackground}
              onChange={(transparentBackground) =>
                onUpdate({ lyrics: { transparentBackground } })
              }
            />
          </SettingsSection>
          <SettingsSection title="歌词校准">
            <SliderRow
              title="时间偏移"
              description="延后为正、提前为负，单位秒"
              value={lyrics.offsetMilliseconds / 1000}
              min={-10}
              max={10}
              step={0.01}
              unit=" 秒"
              decimals={2}
              onChange={(seconds) => setLyricsDraft({ offsetMilliseconds: Math.round(seconds * 1000) })}
              onChangeComplete={(seconds) => {
                setLyricsDraft(undefined);
                onUpdate({ lyrics: { offsetMilliseconds: Math.round(seconds * 1000) } });
              }}
            />
            <SettingRow title="重置校准" description="回到 0.00 秒">
              <Button onClick={() => onUpdate({ lyrics: { offsetMilliseconds: 0 } })}>
                重置
              </Button>
            </SettingRow>
            <Alert
              type="info"
              showIcon
              message="重新匹配与导入歌词在桌面歌词卡片上操作"
              description="支持 LRC、QRC、YRC 和 TTML；本地歌词会记住对应歌曲。"
            />
          </SettingsSection>
        </>
      );
    }
    case "weather":
      return (
        <SettingsSection title="城市管理">
          {api.window ? (
            <SettingRow title="天气位置">
              <Button onClick={() => onUpdate({ weatherLocations: true })}>管理城市</Button>
            </SettingRow>
          ) : null}
          <Alert
            type="info"
            showIcon
            message="多城市与位置获取在桌面卡片中操作"
            description="每 30 分钟更新；刷新失败时保留已有天气数据。"
          />
        </SettingsSection>
      );
    case "performance":
      return (
        <SettingsSection title="系统性能">
          <Alert
            type="info"
            showIcon
            message="每秒更新整台电脑状态"
            description="首轮采样、设备不支持或暂时无法读取的指标显示 —；GPU 显示最繁忙引擎占用，磁盘显示物理磁盘活动比例。"
          />
        </SettingsSection>
      );
    case "controlCenter":
      return (
        <SettingsSection title="控制中心">
          <Alert
            type="info"
            showIcon
            message="开关、亮度、音量与媒体控制在桌面卡片中操作"
            description="快速操作可在卡片内编辑；常用项会按最近使用排序。"
          />
        </SettingsSection>
      );
    case "calendar":
      return (
        <SettingsSection title="月历">
          <Alert
            type="info"
            showIcon
            message="月份切换与日期详情在桌面卡片中操作"
            description="悬停日期可查看农历、节日和节气；大尺寸在右侧显示节日倒数。"
          />
        </SettingsSection>
      );
    default:
      return null;
  }
}

function TodoSettings({
  widget,
  busy,
  onUpdate,
}: {
  widget: WidgetSummary;
  busy: string | null;
  onUpdate: (patch: WidgetUpdatePatch) => void;
}) {
  const [draft, setDraft] = useState("");
  const { api } = useSettings();

  const add = () => {
    const text = draft.trim();
    if (text.length === 0) {
      return;
    }

    onUpdate({ task: { add: text } });
    setDraft("");
  };

  return (
    <SettingsSection title="待办清单">
      <div className="todo-add-row">
        <Input
          value={draft}
          maxLength={500}
          placeholder="添加一项待办，按 Enter 确认"
          onChange={(event) => setDraft(event.target.value)}
          onPressEnter={add}
          aria-label="新待办内容"
        />
        <Button onClick={add} loading={busy === "update"}>
          添加
        </Button>
      </div>
      {widget.tasks.length === 0 ? (
        <div className="list-placeholder">还没有待办</div>
      ) : (
        <ul className="todo-settings-list">
          {widget.tasks.map((task) => (
            <li key={task.id} className={task.isCompleted ? "is-done" : undefined}>
              <button
                type="button"
                className="todo-check"
                aria-label={task.isCompleted ? "标记为未完成" : "标记为已完成"}
                onClick={() =>
                  onUpdate({
                    task: { complete: { id: task.id, isCompleted: !task.isCompleted } },
                  })
                }
              >
                {task.isCompleted ? <IconCheck size={12} /> : null}
              </button>
              <span className="todo-text">{task.text}</span>
              {api.window ? (
                <Button size="small" onClick={() => onUpdate({ task: { dates: { id: task.id } } })}>
                  {task.dateRangeText || "设置日期"}
                </Button>
              ) : null}
              <Button
                size="small"
                type="text"
                danger
                icon={<IconTrash size={13} />}
                aria-label={`删除待办 ${task.text}`}
                onClick={() =>
                  onUpdate({ task: { remove: { id: task.id } } })
                }
              />
            </li>
          ))}
        </ul>
      )}
    </SettingsSection>
  );
}

function WidgetAppearanceView() {
  const { snapshot, set, applyLocal, commit, capabilities } = useSettings();
  if (!snapshot) {
    return null;
  }

  const appearance = snapshot.widgetAppearance;
  const acrylic = appearance.acrylic;
  const acrylicSupported = capabilities?.acrylicSupported ?? false;

  return (
    <div className="widget-appearance">
      <SettingsSection title="组件中心">
        <SettingRow title="组件中心主题" description="只影响悬浮面板，不改变各组件自身配色">
          <Select<ThemeMode>
            className="control-select"
            value={appearance.centerThemeMode}
            options={[
              { value: "system", label: "跟随系统" },
              { value: "light", label: "浅色" },
              { value: "dark", label: "深色" },
            ]}
            onChange={(centerThemeMode) => void set("widgetAppearance", { centerThemeMode })}
            aria-label="组件中心主题"
          />
        </SettingRow>
      </SettingsSection>

      <SettingsSection title="组件圆角">
        <SliderRow
          title="圆角半径"
          description="统一应用于实色和亚克力组件，0 为直角"
          value={appearance.cornerRadius}
          min={0}
          max={20}
          unit=" px"
          onChange={(cornerRadius) => applyLocal("widgetAppearance", { cornerRadius })}
          onChangeComplete={(cornerRadius) => void commit("widgetAppearance", { cornerRadius })}
        />
      </SettingsSection>

      <SettingsSection title="组件亚克力">
        <ToggleRow
          title="跟随盒子外观"
          description={
            acrylic.followBoxAppearance
              ? "亚克力组件使用盒子背景色与盒子模糊强度"
              : "亚克力组件使用下方统一设置"
          }
          checked={acrylic.followBoxAppearance}
          onChange={(followBoxAppearance) =>
            void set("widgetAppearance", { acrylic: { ...acrylic, followBoxAppearance } })
          }
        />
        <ColorRow
          title="背景颜色"
          description="统一应用于所有亚克力组件，包括歌词的亚克力背景"
          value={acrylic.background}
          disabled={acrylic.followBoxAppearance || !acrylicSupported}
          onChange={(background) =>
            void set("widgetAppearance", { acrylic: { ...acrylic, background } })
          }
        />
        <SliderRow
          title="背景不透明度"
          value={acrylic.backgroundOpacity}
          min={0}
          max={100}
          unit="%"
          disabled={acrylic.followBoxAppearance || !acrylicSupported}
          onChange={(backgroundOpacity) =>
            applyLocal("widgetAppearance", {
              acrylic: { ...acrylic, backgroundOpacity },
            })
          }
          onChangeComplete={(backgroundOpacity) =>
            void commit("widgetAppearance", {
              acrylic: { ...acrylic, backgroundOpacity },
            })
          }
        />
        <SliderRow
          title="模糊强度"
          value={acrylic.blurStrength}
          min={0}
          max={100}
          unit="%"
          disabled={acrylic.followBoxAppearance || !acrylicSupported}
          onChange={(blurStrength) =>
            applyLocal("widgetAppearance", { acrylic: { ...acrylic, blurStrength } })
          }
          onChangeComplete={(blurStrength) =>
            void commit("widgetAppearance", { acrylic: { ...acrylic, blurStrength } })
          }
        />
        {acrylicSupported ? null : (
          <SettingRow
            title="当前系统不支持"
            description="需要 Windows 11 并开启系统透明效果"
          />
        )}
      </SettingsSection>

      <p className="page-hint">
        亚克力组件保留各自的表盘、内容面板与功能配色。实色组件使用各自的黑白主题。
      </p>
    </div>
  );
}

function catalogSample(kind: WidgetKind): WidgetSummary {
  return {
    id: `catalog-${kind}`,
    kind,
    title: "",
    monitorId: "",
    placement: "desktop",
    size: kind === "lyrics" || kind === "controlCenter" ? "panel" : "medium",
    bounds: { x: 0, y: 0, width: 220, height: 200 },
    isLocked: false,
    backgroundMaterial: kind === "lyrics" ? "acrylic" : "solid",
    colorTheme: "signature",
    typography: {
      fontFamily: "Microsoft YaHei UI",
      fontScale: 100,
      fontWeight: 400,
      italic: false,
    },
    clock: { use24HourClock: true, showSeconds: false },
    lyrics: {
      fontFamily: "Microsoft YaHei UI",
      fontSize: 24,
      fontWeight: 600,
      italic: false,
      lineSpacing: 1.75,
      offsetMilliseconds: 0,
      wordHighlight: true,
      transparentBackground: false,
      lightText: null,
    },
    network: {
      displayMode: "details",
      processSort: "download",
      adapterId: "",
      latencyTarget: "1.1.1.1",
    },
    fileShelf: { floatingEnabled: false, autoHide: false, mode: "reference", itemCount: 0 },
    translation: {
      baseUrl: "",
      model: "",
      hasApiKey: false,
      reuseConversation: true,
      conversationIdleMinutes: 30,
      prompt: "",
      targetLanguage: "简体中文",
    },
    tasks: [
      { id: "a", text: "整理桌面", isCompleted: true },
      { id: "b", text: "记下今天的计划", isCompleted: false },
      { id: "c", text: "读完一本好书", isCompleted: false },
    ],
    text: "今天的灵感\n把重要的事记下来。\n留一点时间给自己。",
  };
}

export function kindName(kind: WidgetKind | undefined): string {
  switch (kind) {
    case "clock": return "时钟";
    case "calendar": return "月历";
    case "note": return "便签";
    case "todo": return "待办";
    case "translation": return "翻译";
    case "weather": return "天气";
    case "performance": return "性能监控";
    case "network": return "网络监控";
    case "controlCenter": return "控制中心";
    case "lyrics": return "桌面歌词";
    case "fileShelf": return "文件中转站";
    default: return "小组件";
  }
}
