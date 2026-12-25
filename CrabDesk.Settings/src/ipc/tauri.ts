import { createOperations } from "./operations";
import type {
  AboutInfo,
  BackupEntry,
  BackupSettings,
  BoxBounds,
  BoxSummary,
  BoxSurfaceSettings,
  DesktopIconLabelSettings,
  DesktopStatus,
  GeneralSettings,
  HelloResult,
  HotkeysSettings,
  IconSettings,
  IconSkinSettings,
  SettingsApi,
  SettingsSnapshot,
  StallReport,
  TitleBarSettings,
  UpdateSettings,
  UpdateState,
  WidgetAppearanceSettings,
  WidgetKind,
  WidgetSummary,
  WidgetUpdatePatch,
  AiClassificationApplyResult,
  AiClassificationSettings,
  AiWorkbenchState,
  OrganizationApplyResult,
  OrganizationDecision,
  OrganizationDestination,
  OrganizationRule,
  OrganizationSettings,
  OrganizationWorkspace,
} from "./types";
import { buildWidgetCatalog } from "./widgetCatalog";

type Invoke = <T>(command: string, args?: Record<string, unknown>) => Promise<T>;
type Listen = <T>(event: string, handler: (payload: T) => void) => Promise<() => void>;

/**
 * Thin wrapper over the Rust commands. The Rust side owns the named pipe, so
 * the UI only ever sees typed results and events.
 */
export function createTauriSettingsApi(invoke: Invoke, listen: Listen): SettingsApi {
  const workspace = <T>(method: string, params: Record<string, unknown> = {}) =>
    invoke<T>("settings_workspace", { method, params });

  const operations = createOperations(workspace);

  return {
    operations,
    window: {
      onWorkspaceChanged: (listener) => listen("settings://workspace", listener),
      onNavigate: (listener) => listen("settings://navigate", listener),
      ready: (protocolVersion) => invoke<void>("settings_window_ready", { protocolVersion }),
      present: (requestId, page) => invoke<void>("settings_window_present", { requestId, page }),
      openLegacy: (page) => invoke<void>("settings_open_legacy", { page }),
    },
    hello: () => invoke<HelloResult>("settings_hello"),
    getSettings: () => invoke<SettingsSnapshot>("settings_get"),
    getDesktopStatus: () => invoke<DesktopStatus>("desktop_get_status"),
    setGeneral: (patch: Partial<GeneralSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_general", { patch, expectedRevision }),
    setBoxSurface: (patch: Partial<BoxSurfaceSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_box_surface", { patch, expectedRevision }),
    setTitleBar: (patch: Partial<TitleBarSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_title_bar", { patch, expectedRevision }),
    setIcons: (patch: Partial<IconSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_icons", { patch, expectedRevision }),
    setDesktopIconLabel: (
      patch: Partial<DesktopIconLabelSettings>,
      expectedRevision?: number,
    ) => invoke<SettingsSnapshot>("settings_set_desktop_icon_label", { patch, expectedRevision }),
    setIconSkin: (patch: Partial<IconSkinSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_icon_skin", { patch, expectedRevision }),
    resetAppearance: (expectedRevision, group) => group === undefined
      ? invoke<SettingsSnapshot>("settings_reset_appearance", { expectedRevision })
      : invoke<SettingsSnapshot>("settings_reset_appearance_group", { patch: { group }, expectedRevision }),
    previewIcons: skin => workspace("boxes.previewIcons", { ...skin }),
    setHotkeys: (patch: Partial<HotkeysSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_hotkeys", { patch, expectedRevision }),
    setBackup: (patch: Partial<BackupSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_backup", { patch, expectedRevision }),
    setUpdates: (patch: Partial<UpdateSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_updates", { patch, expectedRevision }),
    setWidgetAppearance: (patch: Partial<WidgetAppearanceSettings>, expectedRevision?: number) =>
      invoke<SettingsSnapshot>("settings_set_widget_appearance", { patch, expectedRevision }),
    reconnectDesktop: () => invoke<DesktopStatus>("desktop_reconnect"),
    setPaused: (paused: boolean) => invoke<DesktopStatus>("desktop_set_paused", { paused }),
    async getBackups() {
      type Page = { id: string; entries: BackupEntry[]; hasMore: boolean };
      let page = await workspace<Page>("backup.list");
      const entries = [...page.entries];
      for (let index = 1; page.hasMore; index++) {
        page = await workspace<Page>("backup.more", { id: page.id, index });
        entries.push(...page.entries);
      }
      return entries;
    },
    async getBackupPreview(path, signal) {
      const chunks: BlobPart[] = [];
      let offset = 0;
      let total: number | undefined;
      do {
        signal.throwIfAborted();
        const page = await workspace<{ data: string; next: number; total: number }>("backup.preview", { path, offset });
        signal.throwIfAborted();
        total ??= page.total;
        const bytes = Uint8Array.from(atob(page.data.replace(/-/g, "+").replace(/_/g, "/")), c => c.charCodeAt(0));
        if (page.total !== total || total > 64 * 1024 * 1024 || !bytes.length ||
            page.next !== offset + bytes.length || page.next > total) throw new Error("快照数据不完整");
        chunks.push(bytes);
        offset = page.next;
      } while (offset < total);
      return new Blob(chunks, { type: "image/png" });
    },
    createBackup: () => workspace<Pick<BackupEntry, "fileName">>("backup.create"),
    deleteBackup: (path) => workspace<void>("backup.delete", { path }),
    restoreBackup: async (path) => { await operations.run<boolean>("backup.restore", { path }); },
    exportBackup: () => workspace<boolean>("backup.export"),
    importBackup: async () => (await operations.run<boolean>("backup.import"))?.result ?? false,
    pickBackupDirectory: () => workspace<string | null>("backup.directory"),
    migrateFromCoodesker: async (fromFile) => {
      const task = await operations.run<{ success: boolean; message: string }>(
        fromFile ? "backup.importCoodesker" : "backup.migrate",
      );
      return task?.result ?? null;
    },
    getAboutInfo: () => workspace<AboutInfo>("about.get"),
    checkForUpdates: () => workspace<UpdateState>("about.check"),
    async downloadAndInstallUpdate(version, confirmPreview) {
      const download = await operations.run<{ confirmPreview: boolean; message: string }>(
        "about.download", { version },
      );
      if (!download || (download.result.confirmPreview && !await confirmPreview())) return null;
      await workspace("about.install", { id: download.id, confirmPreview: download.result.confirmPreview });
      return { success: true, message: download.result.message };
    },
    openReleasePage: () => workspace<void>("about.openRelease"),
    openConfigDirectory: () => workspace<void>("about.openConfig"),
    clearThumbnailCache: () => workspace<number>("about.clearCache"),
    resetLayout: () =>
      workspace<{ backupFileName: string; disabledRuleCount: number }>("about.reset"),
    getDiagnosticsText: () => workspace<string>("diagnostics.hostText"),
    async runDesktopDiagnostics() {
      const task = await operations.run<StallReport>("diagnostics.run");
      if (!task) throw new Error("未收到诊断报告。");
      return task.result;
    },
    listBoxes: () => workspace<BoxSummary[]>("boxes.list"),
    createBox: (title: string) => workspace<BoxSummary>("boxes.create", { title }),
    createMappedBox: (path: string) => workspace<BoxSummary>("boxes.createMapped", { path }),
    pickFolder: () => workspace<string | null>("boxes.pickFolder"),
    renameBox: (id: string, title: string) => workspace<BoxSummary>("boxes.rename", { id, title }),
    setBoxBounds: (id: string, bounds: Partial<BoxBounds>) =>
      workspace<BoxSummary>("boxes.setBounds", { id, bounds }),
    deleteBox: (id: string) => workspace<void>("boxes.delete", { id }),
    updateMappedFolder: (id: string, path: string) =>
      workspace<BoxSummary>("boxes.updateMapped", { id, path }),
    setMappedReadOnly: (id: string, value: boolean) =>
      workspace<BoxSummary>("boxes.setMappedReadOnly", { id, value }),
    setMappedCategoryTabs: (id: string, value: boolean) =>
      workspace<BoxSummary>("boxes.setMappedCategoryTabs", { id, value }),
    setBoxViewMode: (id: string, mode) => workspace<BoxSummary>("boxes.setViewMode", { id, mode }),
    setBoxSortMode: (id: string, mode) => workspace<BoxSummary>("boxes.setSortMode", { id, mode }),
    listWidgets: async () => buildWidgetCatalog(await workspace<WidgetSummary[]>("widgets.list")),
    addWidget: (kind: WidgetKind) => workspace<WidgetSummary>("widgets.add", { kind }),
    updateWidget: (id: string, patch: WidgetUpdatePatch) =>
      workspace<WidgetSummary>("widgets.update", { id, patch }),
    removeWidget: (id: string) => workspace<void>("widgets.remove", { id }),
    getMonitors: () =>
      workspace<Array<{ id: string; label: string; isPrimary: boolean }>>("widgets.monitors"),
    getOrganization: () => workspace<OrganizationWorkspace>("organization.get"),
    setOrganization: (patch: Partial<OrganizationSettings>) =>
      workspace<OrganizationSettings>("organization.set", { patch }),
    resolveOrganizationRule: async ({ resolvedTarget: _, ...rule }) => {
      const result = await workspace<{ resolvedTarget?: OrganizationDestination | null }>("organization.resolve", { rule });
      return result.resolvedTarget ?? null;
    },
    saveOrganizationRule: ({ resolvedTarget: _, ...rule }) =>
      workspace<OrganizationRule>("organization.save", { rule }),
    deleteOrganizationRules: (ids) => workspace<void>("organization.delete", { ids }),
    reorderOrganizationRules: (orderedIds) => workspace<void>("organization.reorder", { orderedIds }),
    duplicateOrganizationRule: (id) => workspace<OrganizationRule>("organization.duplicate", { id }),
    installDefaultOrganizationRules: () => workspace<OrganizationRule[]>("organization.defaults"),
    previewOrganization: () =>
      workspace<{ previewId: string; decisions: OrganizationDecision[] }>("organization.preview"),
    applyOrganization: (previewId) => workspace<OrganizationApplyResult>("organization.apply", { previewId }),
    undoOrganization: () => workspace<void>("organization.undo"),
    getAiClassification: () => workspace<AiClassificationSettings>("ai.get"),
    setAiClassification: (patch) => workspace<AiClassificationSettings>("ai.set", { patch }),
    testAiConnection: () => workspace<{ ok: boolean; message: string }>("ai.test"),
    getAiWorkbench: () => workspace<AiWorkbenchState>("ai.state"),
    async pollAiWorkbench(previous) {
      const update = await workspace<Pick<AiWorkbenchState, "running" | "status" | "progress"> &
        { message?: AiWorkbenchState["messages"][number] }>("ai.progress");
      if (!update.running || !update.message || update.message.id !== previous.messages.at(-1)?.id)
        return workspace<AiWorkbenchState>("ai.state");
      return {
        ...previous, status: update.status, progress: update.progress ?? null,
        messages: [...previous.messages.slice(0, -1), update.message],
      };
    },
    getAiIcons: (itemKeys) => workspace<Record<string, string>>("ai.icons", { itemKeys }),
    refreshAiDesktop: () => workspace<AiWorkbenchState>("ai.refresh"),
    runAiClassification: (itemKeys, workspaceRevision) =>
      workspace<AiWorkbenchState>("ai.run", { itemKeys, workspaceRevision }),
    cancelAiClassification: () => workspace<void>("ai.cancel"),
    setAiItemLabel: (itemKey, label, previewId) =>
      workspace<AiWorkbenchState>("ai.label", { itemKey, label, previewId }),
    applyAiWorkbench: (itemKeys, previewId) =>
      workspace<AiClassificationApplyResult>("ai.apply", { itemKeys, previewId }),
    onSettingsChanged: (listener) => listen("settings://changed", listener),
    onDesktopChanged: (listener) => listen("settings://desktop", listener),
  };
}
