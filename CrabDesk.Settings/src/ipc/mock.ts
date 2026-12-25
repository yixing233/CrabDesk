import { settingsRoutes } from "../app/navigation";
import { groupFields } from "../state/appearanceGroups";
import type {
  AppearanceSettings,
  BackupEntry,
  BackupSettings,
  AiClassificationSettings,
  AiWorkbenchState,
  AiWorkspaceItem,
  AiWorkspaceLabel,
  BackupBoxSnapshot,
  BackupSnapshot,
  BoxSummary,
  BoxSurfaceSettings,
  DesktopIconLabelSettings,
  DesktopStatus,
  GeneralSettings,
  HelloResult,
  HotkeysSettings,
  IconSettings,
  IconSkinSettings,
  OrganizationDecision,
  OrganizationRule,
  OrganizationSettings,
  OrganizationWorkspace,
  SettingsApi,
  SettingsSnapshot,
  StallReport,
  TitleBarSettings,
  UpdateSettings,
  WidgetAppearanceSettings,
  WidgetKind,
  WidgetSummary,
  WidgetUpdatePatch,
  WebSearchProviderInfo,
} from "./types";
import { buildWidgetCatalog, WIDGET_META } from "./widgetCatalog";

/**
 * Browser-only stand-in for the host pipe, so the pages can be developed and
 * reviewed without launching the desktop app. Values mirror the C# defaults.
 */
export function createMockSettingsApi(): SettingsApi {
  const fontFamilies = [
    "Microsoft YaHei UI",
    "Microsoft YaHei",
    "Segoe UI",
    "Segoe UI Variable Text",
    "SimSun",
    "SimHei",
    "KaiTi",
    "DengXian",
    "Consolas",
  ];

  let snapshot: SettingsSnapshot = {
    revision: 1,
    general: structuredClone(DEFAULT_GENERAL),
    appearance: structuredClone(DEFAULT_APPEARANCE),
    widgetAppearance: structuredClone(DEFAULT_WIDGET_APPEARANCE),
    hotkeys: structuredClone(DEFAULT_HOTKEYS),
    backup: structuredClone(DEFAULT_BACKUP),
    updates: structuredClone(DEFAULT_UPDATES),
  };
  let desktop: DesktopStatus = {
    connected: true,
    paused: false,
    hotkeys: { showDesktop: "registered", organizeDesktop: "registered", widgetCenter: "disabled" },
  };
  const settingsListeners = new Set<(value: SettingsSnapshot) => void>();
  const desktopListeners = new Set<(value: DesktopStatus) => void>();
  let backups: BackupEntry[] = createMockBackups();
  let boxes: BoxSummary[] = createMockBoxes();
  let widgets: WidgetSummary[] = createMockWidgets();
  let organization: OrganizationSettings = { ...DEFAULT_ORGANIZATION };
  let rules: OrganizationRule[] = createMockRules();
  const mockTarget = (rule: OrganizationRule) => {
    if (rule.action !== "assignToBox") return null;
    const box = boxes.find((item) => !item.isMappedFolder && !item.isSystemBox &&
      (rule.targetBoxId ? item.id === rule.targetBoxId : item.title === rule.title.trim()));
    return box ? { boxId: box.id, boxTitle: box.title, tabId: null, tabTitle: null } : null;
  };
  let aiSettings: AiClassificationSettings = { ...DEFAULT_AI_SETTINGS };
  const aiWebSearchKeys: Record<string, string> = {};
  let aiWorkbench: AiWorkbenchState = createInitialAiWorkbench();
  const aiListeners = new Set<(state: AiWorkbenchState) => void>();
  let aiRunToken = 0;
  const emitAi = () => {
    const snapshot = structuredClone(aiWorkbench);
    aiListeners.forEach((listener) => listener(snapshot));
  };

  function publish(revisioned: boolean) {
    if (revisioned) {
      snapshot = { ...snapshot, revision: snapshot.revision + 1 };
      const copy = structuredClone(snapshot);
      settingsListeners.forEach((listener) => listener(copy));
    }

    const status = { ...desktop };
    desktopListeners.forEach((listener) => listener(status));
  }

  const apply = (
    mutate: () => void,
    expectedRevision?: number,
  ): SettingsSnapshot => {
    if (expectedRevision !== undefined && expectedRevision !== snapshot.revision) {
      throw Object.assign(new Error("设置已更新，请重新读取后再修改。"), {
        code: "revisionConflict",
        revision: snapshot.revision,
      });
    }

    mutate();
    publish(true);
    return structuredClone(snapshot);
  };

  const mutateBox = async (id: string, mutate: (box: BoxSummary) => void): Promise<BoxSummary> => {
    await delay(120);
    const box = boxes.find((item) => item.id === id);
    if (!box) {
      throw new Error("盒子已不存在，请刷新列表。");
    }

    mutate(box);
    boxes = [...boxes];
    return structuredClone(box);
  };

  return {
    async hello(): Promise<HelloResult> {
      return {
        protocolVersion: 1,
        sessionId: "mock-session",
        routes: settingsRoutes,
        capabilities: { acrylicSupported: true, fontFamilies, webSearchProviders: WEB_SEARCH_PROVIDERS },
      };
    },
    async getSettings() {
      return structuredClone(snapshot);
    },
    async getDesktopStatus() {
      return { ...desktop };
    },
    async setGeneral(patch: Partial<GeneralSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.general = { ...snapshot.general, ...patch };
      }, expectedRevision);
    },
    async setBoxSurface(patch: Partial<BoxSurfaceSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.appearance.boxSurface = { ...snapshot.appearance.boxSurface, ...patch };
      }, expectedRevision);
    },
    async setTitleBar(patch: Partial<TitleBarSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.appearance.titleBar = { ...snapshot.appearance.titleBar, ...patch };
      }, expectedRevision);
    },
    async setIcons(patch: Partial<IconSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.appearance.icons = { ...snapshot.appearance.icons, ...patch };
      }, expectedRevision);
    },
    async setDesktopIconLabel(
      patch: Partial<DesktopIconLabelSettings>,
      expectedRevision?: number,
    ) {
      return apply(() => {
        snapshot.appearance.desktopIconLabel = {
          ...snapshot.appearance.desktopIconLabel,
          ...patch,
        };
      }, expectedRevision);
    },
    async setIconSkin(patch: Partial<IconSkinSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.appearance.iconSkin = { ...snapshot.appearance.iconSkin, ...patch };
      }, expectedRevision);
    },
    async setHotkeys(patch: Partial<HotkeysSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.hotkeys = { ...snapshot.hotkeys, ...patch };
      }, expectedRevision);
    },
    async setBackup(patch: Partial<BackupSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.backup = { ...snapshot.backup, ...patch };
      }, expectedRevision);
    },
    async setUpdates(patch: Partial<UpdateSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.updates = { ...snapshot.updates, ...patch };
      }, expectedRevision);
    },
    async setWidgetAppearance(patch: Partial<WidgetAppearanceSettings>, expectedRevision?: number) {
      return apply(() => {
        snapshot.widgetAppearance = {
          ...snapshot.widgetAppearance,
          ...patch,
          acrylic: { ...snapshot.widgetAppearance.acrylic, ...(patch.acrylic ?? {}) },
        };
      }, expectedRevision);
    },
    async resetAppearance(expectedRevision, group) {
      return apply(() => {
        if (group !== undefined) {
          const defaults = { ...DEFAULT_APPEARANCE, general: DEFAULT_GENERAL, widgetAppearance: DEFAULT_WIDGET_APPEARANCE };
          const current = { ...snapshot, ...snapshot.appearance };
          for (const [section, fields] of groupFields(group)) {
            if (!(section in defaults)) throw new Error("未知的外观设置");
            const source = defaults[section as keyof typeof defaults];
            for (const key of fields) Reflect.set(current[section], key, structuredClone(Reflect.get(source, key)));
          }
          if (group === "widgetCorners") snapshot.widgetAppearance.cornerRadius = snapshot.appearance.boxSurface.cornerRadius;
          return;
        }
        snapshot.appearance = structuredClone(DEFAULT_APPEARANCE);
        snapshot.general.animationEnabled = DEFAULT_GENERAL.animationEnabled;
        snapshot.widgetAppearance.cornerRadius = DEFAULT_WIDGET_APPEARANCE.cornerRadius;
        snapshot.widgetAppearance.acrylic = structuredClone(DEFAULT_WIDGET_APPEARANCE.acrylic);
      }, expectedRevision);
    },
    async reconnectDesktop() {
      desktop = { ...desktop, connected: true };
      publish(false);
      return { ...desktop };
    },
    async setPaused(paused: boolean) {
      desktop = { ...desktop, paused };
      publish(false);
      return { ...desktop };
    },
    async getBackups() {
      await delay(120);
      return structuredClone(backups);
    },
    async createBackup() {
      await delay(400);
      const now = new Date();
      const captured = createMockSnapshot(0);
      const entry: BackupEntry = {
        path: `${snapshot.backup.directory}\\CrabDesk-layout-${stamp(now)}.json`,
        fileName: `CrabDesk-layout-${stamp(now)}.json`,
        createdAt: now.toISOString(),
        sizeBytes: 27_412,
        schemaVersion: 25,
        boxCount: captured.boxes.length,
        ruleCount: 5,
        monitorCount: 2,
        iconCount: captured.iconPositions.length,
        snapshot: captured,
      };
      backups = [entry, ...backups];
      return structuredClone(entry);
    },
    async deleteBackup(path: string) {
      await delay(200);
      backups = backups.filter((item) => item.path !== path);
    },
    async restoreBackup() {
      await delay(600);
    },
    async exportBackup() {
      await delay(400);
      return true;
    },
    async importBackup() {
      await delay(500);
      return true;
    },
    async pickBackupDirectory() {
      await delay(150);
      return "C:\\Users\\Administrator\\Documents\\CrabDesk Backups";
    },
    async migrateFromCoodesker() {
      await delay(900);
      return { success: true, message: "（预览模式）已迁移 3 个盒子、42 个图标" };
    },
    async getAboutInfo() {
      await delay(80);
      return {
        version: "1.3.0",
        configDirectory: "C:\\Users\\Administrator\\AppData\\Local\\CrabDesk",
        backupDirectory: snapshot.backup.directory,
        update: {
          status: "upToDate",
          message: null,
          currentVersion: "1.3.0",
          latestVersion: "1.3.0",
          releasePageUrl: "https://github.com/yixing233/CrabDesk/releases",
          canDownload: false,
        },
      };
    },
    async checkForUpdates() {
      await delay(700);
      return {
        status: "upToDate",
        message: null,
        currentVersion: "1.3.0",
        latestVersion: "1.3.0",
        releasePageUrl: "https://github.com/yixing233/CrabDesk/releases",
        canDownload: false,
      };
    },
    async downloadAndInstallUpdate() {
      await delay(1500);
      return { success: true, message: "（预览模式）已校验 SHA-256 与数字签名，将打开安装程序。" };
    },
    async resetLayout() {
      await delay(600);
      return { backupFileName: `CrabDesk-layout-${stamp(new Date())}.json`, disabledRuleCount: 2 };
    },
    async openReleasePage() {
      await delay(50);
    },
    async openConfigDirectory() {
      await delay(50);
    },
    async clearThumbnailCache() {
      await delay(200);
      return 128;
    },
    async getDiagnosticsText() {
      await delay(80);
      return [
        "CrabDesk 桌面宿主诊断",
        "采集时间: " + new Date().toISOString(),
        "桌面已连接: 是",
        "显示器数量: 2",
        "（预览模式数据）",
      ].join("\n");
    },
    async runDesktopDiagnostics() {
      await delay(2200);
      return MOCK_STALL_REPORT;
    },
    async listBoxes() {
      await delay(80);
      return structuredClone(boxes);
    },
    async createBox(title: string) {
      await delay(220);
      const index = boxes.length + 1;
      const box: BoxSummary = {
        id: crypto.randomUUID(),
        title: title.trim() || `新盒子 ${index}`,
        monitorId: "DISPLAY1",
        monitorLabel: "显示器 1（主显示器）",
        itemCount: 0,
        isMappedFolder: false,
        isSystemBox: false,
        mappedFolderPath: null,
        mappedFolderReadOnly: false,
        mappedFolderCategoryTabs: true,
        bounds: { x: 64, y: 64 + index * 24, width: 244, height: 288 },
        viewMode: "grid",
        sortMode: "name",
      };
      boxes = [...boxes, box];
      return structuredClone(box);
    },
    async createMappedBox(path: string) {
      await delay(320);
      const box: BoxSummary = {
        id: crypto.randomUUID(),
        title: folderName(path),
        monitorId: "DISPLAY1",
        monitorLabel: "显示器 1（主显示器）",
        itemCount: null,
        isMappedFolder: true,
        isSystemBox: false,
        mappedFolderPath: path,
        mappedFolderReadOnly: false,
        mappedFolderCategoryTabs: true,
        bounds: { x: 96, y: 96, width: 280, height: 320 },
        viewMode: "grid",
        sortMode: "name",
      };
      boxes = [...boxes, box];
      return structuredClone(box);
    },
    async pickFolder() {
      await delay(150);
      return "C:\\Users\\Administrator\\Documents\\Projects";
    },
    async renameBox(id: string, title: string) {
      return mutateBox(id, (box) => {
        box.title = title.trim() || box.title;
      });
    },
    async setBoxBounds(id: string, bounds) {
      return mutateBox(id, (box) => {
        box.bounds = { ...box.bounds, ...bounds };
      });
    },
    async deleteBox(id: string) {
      await delay(200);
      boxes = boxes.filter((box) => box.id !== id);
    },
    async updateMappedFolder(id: string, path: string) {
      return mutateBox(id, (box) => {
        box.mappedFolderPath = path;
        box.title = folderName(path);
      });
    },
    async setMappedReadOnly(id: string, value: boolean) {
      return mutateBox(id, (box) => {
        box.mappedFolderReadOnly = value;
      });
    },
    async setMappedCategoryTabs(id: string, value: boolean) {
      return mutateBox(id, (box) => {
        box.mappedFolderCategoryTabs = value;
      });
    },
    async setBoxViewMode(id: string, mode) {
      return mutateBox(id, (box) => {
        box.viewMode = mode;
      });
    },
    async setBoxSortMode(id: string, mode) {
      return mutateBox(id, (box) => {
        box.sortMode = mode;
      });
    },
    async listWidgets() {
      await delay(80);
      return buildWidgetCatalog(structuredClone(widgets));
    },
    async addWidget(kind) {
      await delay(240);
      const created = createWidgetInstance(kind, widgets.length);
      widgets = [...widgets, created];
      return structuredClone(created);
    },
    async updateWidget(id: string, patch: WidgetUpdatePatch) {
      await delay(80);
      const widget = widgets.find((item) => item.id === id);
      if (!widget) {
        throw new Error("组件已不存在，请刷新列表。");
      }

      mergeWidget(widget, patch);
      widgets = [...widgets];
      return structuredClone(widget);
    },
    async removeWidget(id: string) {
      await delay(180);
      widgets = widgets.filter((item) => item.id !== id);
    },
    async getMonitors() {
      await delay(50);
      return [
        { id: "DISPLAY1", label: "DISPLAY1 · 主显示器", isPrimary: true },
        { id: "DISPLAY2", label: "DISPLAY2 · 副显示器", isPrimary: false },
      ];
    },
    async getOrganization(): Promise<OrganizationWorkspace> {
      await delay(80);
      return {
        settings: { ...organization },
        rules: structuredClone(rules.map((rule) => ({ ...rule, resolvedTarget: mockTarget(rule) }))),
        conflicts: findConflicts(rules),
        canUndo: true,
        boxes: boxes
          .filter((box) => !box.isMappedFolder && !box.isSystemBox)
          .map((box) => ({ id: box.id, title: box.title })),
      };
    },
    async setOrganization(patch: Partial<OrganizationSettings>) {
      await delay(60);
      organization = { ...organization, ...patch };
      return { ...organization };
    },
    async resolveOrganizationRule(rule) {
      return mockTarget(rule);
    },
    async saveOrganizationRule({ resolvedTarget: _, ...rule }) {
      await delay(80);
      const existing = rules.find((item) => item.id === rule.id);
      if (existing) {
        rules = rules.map((item) => (item.id === rule.id ? structuredClone(rule) : item));
      } else {
        rules = [...rules, { ...structuredClone(rule), priority: rules.length }];
      }
      return structuredClone(rules.find((item) => item.id === rule.id)!);
    },
    async deleteOrganizationRules(ids: string[]) {
      await delay(80);
      const removing = new Set(ids);
      rules = rules
        .filter((item) => !removing.has(item.id))
        .map((item, index) => ({ ...item, priority: index }));
    },
    async reorderOrganizationRules(orderedIds: string[]) {
      await delay(50);
      const byId = new Map(rules.map((rule) => [rule.id, rule]));
      const ordered = orderedIds
        .map((id) => byId.get(id))
        .filter((rule): rule is OrganizationRule => rule !== undefined);
      // Anything the caller omitted keeps its relative order at the end.
      const rest = rules.filter((rule) => !orderedIds.includes(rule.id));
      rules = [...ordered, ...rest].map((rule, index) => ({ ...rule, priority: index }));
    },
    async duplicateOrganizationRule(id: string) {
      await delay(70);
      const source = rules.find((item) => item.id === id);
      if (!source) {
        throw new Error("规则已不存在。");
      }

      const copy: OrganizationRule = {
        ...structuredClone(source),
        id: globalThis.crypto.randomUUID(),
        title: `${source.title} 副本`,
        priority: rules.length,
      };
      rules = [...rules, copy];
      return structuredClone(copy);
    },
    async installDefaultOrganizationRules() {
      await delay(120);
      rules = createMockRules();
      return structuredClone(rules);
    },
    async previewOrganization() {
      await delay(200);
      const decisions = MOCK_DECISIONS.flatMap((item) => {
        const rule = rules.find((candidate) => candidate.id === item.ruleId);
        if (!rule?.enabled) return [];
        const resolvedTarget = mockTarget(rule);
        return [{ ...item, ruleTitle: rule.title, action: rule.action,
          targetBoxId: resolvedTarget?.boxId ?? null, resolvedTarget }];
      });
      return { previewId: "preview", decisions };
    },
    async applyOrganization() {
      await delay(320);
      return { assigned: 12, unassigned: 3, ignored: 2, invalidTargets: 0 };
    },
    async undoOrganization() {
      await delay(180);
    },
    async getAiClassification() {
      await delay(60);
      return {
        ...aiSettings,
        webSearchHasApiKey: Boolean(aiWebSearchKeys[aiSettings.webSearchProvider]),
      };
    },
    async setAiClassification(patch: Partial<AiClassificationSettings>) {
      await delay(60);
      const { apiKey, webSearchApiKey, ...rest } = patch;
      if (apiKey !== undefined) aiSettings.hasApiKey = Boolean(apiKey);
      aiSettings = { ...aiSettings, ...rest };
      if (webSearchApiKey !== undefined) {
        aiWebSearchKeys[aiSettings.webSearchProvider] = webSearchApiKey;
      }
      return {
        ...aiSettings,
        webSearchHasApiKey: Boolean(aiWebSearchKeys[aiSettings.webSearchProvider]),
      };
    },
    async testAiConnection() {
      await delay(700);
      return { ok: true, message: "连接成功，模型可用。" };
    },
    async getAiWorkbench() {
      await delay(80);
      return structuredClone(aiWorkbench);
    },
    async refreshAiDesktop() {
      await delay(240);
      aiWorkbench = {
        ...createInitialAiWorkbench(),
        messages: aiWorkbench.messages.slice(-6),
        status: "已刷新桌面图标",
      };
      emitAi();
      return structuredClone(aiWorkbench);
    },
    async runAiClassification(itemKeys: string[]) {
      const token = ++aiRunToken;
      const targets = aiWorkbench.items.filter((item) => itemKeys.includes(item.itemKey));
      if (targets.length === 0) {
        aiWorkbench = { ...aiWorkbench, status: "请先选择要整理的桌面图标。" };
        emitAi();
        return structuredClone(aiWorkbench);
      }

      const assistantId = `ai-${token}`;
      aiWorkbench = {
        ...aiWorkbench,
        running: true,
        hasPreview: false,
        status: "正在准备 AI 分类…",
        progress: {
          completedItems: 0,
          totalItems: targets.length,
          indeterminate: true,
          message: "正在准备 AI 分类…",
        },
        messages: [
          ...aiWorkbench.messages,
          {
            id: `user-${token}`,
            role: "user",
            text: `开始 AI 分类（${targets.length} 项）`,
            timeText: clockNow(),
            activities: [],
            resultGroups: [],
            metricsText: "",
            resultJsonText: "",
            isRunning: false,
            isError: false,
          },
          {
            id: assistantId,
            role: "assistant",
            text: "正在准备 AI 分类…",
            timeText: clockNow(),
            activities: [],
            resultGroups: [],
            metricsText: "",
            resultJsonText: "",
            isRunning: true,
            isError: false,
          },
        ],
      };
      emitAi();

      const labels: AiWorkspaceLabel[] = [];
      const activities: Array<{
        itemKey: string;
        itemName: string;
        state: "running" | "classified" | "uncertain" | "stopped";
      }> = [];
      for (let index = 0; index < targets.length; index++) {
        await delay(220);
        if (token !== aiRunToken) {
          return structuredClone(aiWorkbench);
        }

        const target = targets[index]!;
        const suggestion = AI_SUGGESTIONS[target.itemKey] ?? { label: "", uncertain: true };
        const state = suggestion.uncertain
          ? "uncertain"
          : suggestion.label
            ? "classified"
            : "stopped";
        activities.push({
          itemKey: target.itemKey,
          itemName: target.displayName,
          state: state as "running" | "classified" | "uncertain" | "stopped",
        });
        labels.push({
          itemKey: target.itemKey,
          label: suggestion.label,
          source: suggestion.uncertain ? "uncertain" : "ai",
        });
        aiWorkbench = {
          ...aiWorkbench,
          labels: mergeLabels(aiWorkbench.labels, labels.slice()),
          progress: {
            completedItems: index + 1,
            totalItems: targets.length,
            indeterminate: false,
            message: `正在分析 ${index + 1}/${targets.length} · ${target.displayName}`,
          },
          status: `正在分析 ${index + 1}/${targets.length}`,
          messages: aiWorkbench.messages.map((message) =>
            message.id === assistantId
              ? { ...message, text: "正在分类桌面图标…", activities: activities.slice() }
              : message,
          ),
        };
        emitAi();
      }

      const groups = buildAiGroups(labels, aiWorkbench.items);
      const uncertain = labels.filter((label) => label.source === "uncertain").length;
      const assigned = labels.filter((label) => label.source === "ai" && label.label).length;
      const resultJson = JSON.stringify(
        labels.map((label) => ({
          item: aiWorkbench.items.find((item) => item.itemKey === label.itemKey)?.displayName,
          label: label.label || null,
        })),
        null,
        2,
      );
      const outcome =
        `完成：建议归类 ${assigned} 项` +
        (uncertain > 0 ? `，${uncertain} 项待确认` : "") +
        "。确认后才会把图标放进盒子。";
      aiWorkbench = {
        ...aiWorkbench,
        running: false,
        hasPreview: true,
        progress: null,
        status: outcome,
        messages: aiWorkbench.messages.map((message) =>
          message.id === assistantId
            ? {
                ...message,
                text: outcome,
                activities: activities.slice(),
                resultGroups: groups,
                metricsText: `用时 ${(targets.length * 0.22).toFixed(1)} 秒 · ${targets.length} 项 · 1 次请求`,
                resultJsonText: resultJson,
                isRunning: false,
              }
            : message,
        ),
      };
      emitAi();
      return structuredClone(aiWorkbench);
    },
    async cancelAiClassification() {
      aiRunToken++;
      aiWorkbench = {
        ...aiWorkbench,
        running: false,
        progress: null,
        status: "已终止本次 AI 分类",
        messages: [
          ...aiWorkbench.messages.map((message) =>
            message.isRunning ? { ...message, isRunning: false, text: "已终止。" } : message,
          ),
          {
            id: `sys-${Date.now()}`,
            role: "system",
            text: "已请求终止 AI 整理",
            timeText: clockNow(),
            activities: [],
            resultGroups: [],
            metricsText: "",
            resultJsonText: "",
            isRunning: false,
            isError: false,
          },
        ],
      };
      emitAi();
    },
    async setAiItemLabel(itemKey: string, label: string) {
      aiWorkbench = {
        ...aiWorkbench,
        labels: mergeLabels(aiWorkbench.labels, [
          { itemKey, label, source: label ? "manual" : "excluded" },
        ]),
      };
      emitAi();
      return structuredClone(aiWorkbench);
    },
    async applyAiWorkbench(itemKeys) {
      await delay(320);
      const included = aiWorkbench.labels.filter((label) => itemKeys.includes(label.itemKey) && label.label);
      const applied = included.length;
      const created = new Set(included.map((label) => label.label)).size;
      aiWorkbench = {
        ...aiWorkbench,
        hasPreview: false,
        status: `已应用 ${applied} 项，创建 ${created} 个盒子`,
        messages: [
          ...aiWorkbench.messages,
          {
            id: `sys-${Date.now()}`,
            role: "system",
            text: `已应用 ${applied} 项，创建 ${created} 个盒子`,
            timeText: clockNow(),
            activities: [],
            resultGroups: [],
            metricsText: "",
            resultJsonText: "",
            isRunning: false,
            isError: false,
          },
        ],
      };
      emitAi();
      return {
        requested: aiWorkbench.labels.length,
        classified: aiWorkbench.labels.length,
        applied,
        createdBoxes: created,
        unmatched: 0,
      };
    },
    onAiWorkbenchChanged(listener) {
      aiListeners.add(listener);
      return () => aiListeners.delete(listener);
    },
    async onSettingsChanged(listener) {
      settingsListeners.add(listener);
      return () => settingsListeners.delete(listener);
    },
    async onDesktopChanged(listener) {
      desktopListeners.add(listener);
      return () => desktopListeners.delete(listener);
    },
  };
}

const DEFAULT_GENERAL: GeneralSettings = {
  themeMode: "system",
  windowBackdrop: "mica",
  startWithWindows: false,
  confirmDeleteBox: true,
  launchToTray: false,
  showSystemItems: true,
  showHiddenFiles: false,
  refreshAfterRename: true,
  animationEnabled: true,
};

const DEFAULT_HOTKEYS: HotkeysSettings = {
  showDesktop: { enabled: true, modifiers: ["control", "alt"], key: "D" },
  organizeDesktop: { enabled: true, modifiers: ["control", "alt"], key: "O" },
  widgetCenter: { enabled: false, modifiers: ["control", "alt"], key: "W" },
  widgetCenterAvailable: false,
};

const DEFAULT_BACKUP: BackupSettings = {
  dailyBackup: true,
  intervalHours: 24,
  retentionDays: 7,
  directory: "C:\\Users\\Administrator\\Documents\\CrabDesk Backups",
};

const DEFAULT_UPDATES: UpdateSettings = {
  checkOnStartup: true,
};

const DEFAULT_WIDGET_APPEARANCE: WidgetAppearanceSettings = {
  centerEnabled: true,
  centerThemeMode: "system",
  cornerRadius: 8,
  acrylic: {
    followBoxAppearance: true,
    background: "#20242C",
    backgroundOpacity: 45,
    blurStrength: 50,
  },
};

const DEFAULT_ORGANIZATION: OrganizationSettings = {
  enabled: true,
  runOnStartup: true,
  runOnDesktopChanges: false,
  reassignExistingItems: false,
};

const DEFAULT_AI_SETTINGS: AiClassificationSettings = {
  baseUrl: "",
  model: "",
  hasApiKey: false,
  categoryLabels: "工作, 设计, 学习, 娱乐",
  customPrompt: "请仅根据桌面图标的名称判断用途，并将每个图标归入最合适的分类标签。",
  reassignExistingItems: false,
  webSearchEnabled: false,
  webSearchProvider: "tavily",
  webSearchEndpoint: "",
  webSearchHasApiKey: false,
};

const WEB_SEARCH_PROVIDERS: WebSearchProviderInfo[] = [
  {
    id: "tavily",
    displayName: "Tavily",
    requiresApiKey: true,
    requiresEndpoint: false,
    defaultEndpoint: "https://api.tavily.com/search",
    consoleUrl: "https://app.tavily.com",
    hint: "面向 AI 的搜索接口，直接返回摘要文本。",
  },
  {
    id: "brave",
    displayName: "Brave Search",
    requiresApiKey: true,
    requiresEndpoint: false,
    defaultEndpoint: "https://api.search.brave.com/res/v1/web/search",
    consoleUrl: "https://api.search.brave.com/app/keys",
    hint: "独立索引，返回标题与描述。",
  },
  {
    id: "serper",
    displayName: "Serper",
    requiresApiKey: true,
    requiresEndpoint: false,
    defaultEndpoint: "https://google.serper.dev/search",
    consoleUrl: "https://serper.dev/api-key",
    hint: "Google 结果转接，返回自然搜索结果。",
  },
  {
    id: "bing",
    displayName: "Bing Web Search",
    requiresApiKey: true,
    requiresEndpoint: false,
    defaultEndpoint: "https://api.bing.microsoft.com/v7.0/search",
    consoleUrl: "https://portal.azure.com",
    hint: "Azure 资源，返回 Web 页面摘要。",
  },
  {
    id: "exa",
    displayName: "Exa",
    requiresApiKey: true,
    requiresEndpoint: false,
    defaultEndpoint: "https://api.exa.ai/search",
    consoleUrl: "https://dashboard.exa.ai",
    hint: "面向研究内容的语义搜索，可返回正文片段。",
  },
  {
    id: "searxng",
    displayName: "SearXNG（自建）",
    requiresApiKey: false,
    requiresEndpoint: true,
    defaultEndpoint: "",
    consoleUrl: "https://docs.searxng.org",
    hint: "自建元搜索实例，需要开启 JSON 输出，无需密钥。",
  },
];

function createMockRules(): OrganizationRule[] {
  return [
    {
      id: "r-1",
      title: "图片",
      enabled: true,
      priority: 0,
      itemKinds: [],
      namePattern: "*",
      extensions: ["png", "jpg", "jpeg", "gif", "webp"],
      action: "assignToBox",
      targetBoxId: null,
    },
    {
      id: "r-2",
      title: "文档",
      enabled: true,
      priority: 1,
      itemKinds: [],
      namePattern: "*",
      extensions: ["doc", "docx", "pdf", "xlsx", "pptx", "txt"],
      action: "assignToBox",
      targetBoxId: null,
    },
    {
      id: "r-3",
      title: "文件夹",
      enabled: true,
      priority: 2,
      itemKinds: ["folder"],
      namePattern: "*",
      extensions: [],
      action: "assignToBox",
      targetBoxId: "3f7c1a52-8f0e-4a19-9b0d-6f2a1e9c4d01",
    },
    {
      id: "r-4",
      title: "忽略临时文件",
      enabled: true,
      priority: 3,
      itemKinds: [],
      namePattern: "~$*",
      extensions: [],
      action: "ignore",
      targetBoxId: null,
    },
    {
      id: "r-5",
      title: "其余项目",
      enabled: true,
      priority: 4,
      itemKinds: [],
      namePattern: "*",
      extensions: [],
      action: "keepUnassigned",
      targetBoxId: null,
    },
  ];
}

function findConflicts(rules: OrganizationRule[]) {
  const conflicts: Array<{
    firstRuleId: string;
    firstRuleTitle: string;
    secondRuleId: string;
    secondRuleTitle: string;
  }> = [];
  const enabled = rules.filter((rule) => rule.enabled);
  for (let a = 0; a < enabled.length; a++) {
    for (let b = a + 1; b < enabled.length; b++) {
      const first = enabled[a]!;
      const second = enabled[b]!;
      if (
        first.namePattern === second.namePattern &&
        first.extensions.join(",") === second.extensions.join(",") &&
        first.itemKinds.join(",") === second.itemKinds.join(",")
      ) {
        conflicts.push({
          firstRuleId: first.id,
          firstRuleTitle: first.title,
          secondRuleId: second.id,
          secondRuleTitle: second.title,
        });
      }
    }
  }
  return conflicts;
}

const MOCK_DECISIONS: OrganizationDecision[] = [
  { itemKey: "path:a.png", itemName: "截图.png", ruleId: "r-1", ruleTitle: "图片", action: "assignToBox", targetBoxId: null },
  { itemKey: "path:b.jpg", itemName: "封面.jpg", ruleId: "r-1", ruleTitle: "图片", action: "assignToBox", targetBoxId: null },
  { itemKey: "path:c.pdf", itemName: "合同.pdf", ruleId: "r-2", ruleTitle: "文档", action: "assignToBox", targetBoxId: null },
  { itemKey: "path:d.xlsx", itemName: "报表.xlsx", ruleId: "r-2", ruleTitle: "文档", action: "assignToBox", targetBoxId: null },
  { itemKey: "path:e", itemName: "Projects", ruleId: "r-3", ruleTitle: "文件夹", action: "assignToBox", targetBoxId: "3f7c1a52-8f0e-4a19-9b0d-6f2a1e9c4d01" },
  { itemKey: "path:f", itemName: "~$临时.docx", ruleId: "r-4", ruleTitle: "忽略临时文件", action: "ignore", targetBoxId: null },
  { itemKey: "path:g", itemName: "随手记.txt", ruleId: "r-5", ruleTitle: "其余项目", action: "keepUnassigned", targetBoxId: null },
];

const AI_ITEMS: AiWorkspaceItem[] = [
  { itemKey: "path:报表.xlsx", displayName: "报表.xlsx", kind: "file", iconDataUrl: null },
  { itemKey: "path:合同.pdf", displayName: "合同.pdf", kind: "file", iconDataUrl: null },
  { itemKey: "path:会议纪要.docx", displayName: "会议纪要.docx", kind: "file", iconDataUrl: null },
  { itemKey: "path:设计稿.fig", displayName: "设计稿.fig", kind: "file", iconDataUrl: null },
  { itemKey: "path:配色方案.sketch", displayName: "配色方案.sketch", kind: "file", iconDataUrl: null },
  { itemKey: "path:图标资源.zip", displayName: "图标资源.zip", kind: "file", iconDataUrl: null },
  { itemKey: "path:高数笔记.pdf", displayName: "高数笔记.pdf", kind: "file", iconDataUrl: null },
  { itemKey: "path:英语单词.txt", displayName: "英语单词.txt", kind: "file", iconDataUrl: null },
  { itemKey: "path:论文草稿.docx", displayName: "论文草稿.docx", kind: "file", iconDataUrl: null },
  { itemKey: "path:项目计划.md", displayName: "项目计划.md", kind: "file", iconDataUrl: null },
  { itemKey: "path:截图 2026-11-17.png", displayName: "截图 2026-11-17.png", kind: "file", iconDataUrl: null },
  { itemKey: "path:Projects", displayName: "Projects", kind: "folder", iconDataUrl: null },
];

const AI_SUGGESTIONS: Record<string, { label: string; uncertain: boolean }> = {
  "path:报表.xlsx": { label: "工作", uncertain: false },
  "path:合同.pdf": { label: "工作", uncertain: false },
  "path:会议纪要.docx": { label: "工作", uncertain: false },
  "path:设计稿.fig": { label: "设计", uncertain: false },
  "path:配色方案.sketch": { label: "设计", uncertain: false },
  "path:图标资源.zip": { label: "设计", uncertain: false },
  "path:高数笔记.pdf": { label: "学习", uncertain: false },
  "path:英语单词.txt": { label: "学习", uncertain: false },
  "path:论文草稿.docx": { label: "学习", uncertain: false },
  "path:项目计划.md": { label: "工作", uncertain: false },
  "path:截图 2026-11-17.png": { label: "", uncertain: true },
  "path:Projects": { label: "", uncertain: true },
};

function createInitialAiWorkbench(): AiWorkbenchState {
  return {
    workspaceRevision: 1,
    previewId: "preview",
    items: AI_ITEMS.map((item) => ({ ...item })),
    labels: [],
    messages: [
      {
        id: "welcome",
        role: "assistant",
        text:
          "我可以按图标名称把桌面整理进盒子。先从左侧选择要整理的图标，再点下方「开始 AI 分类」。\n我只读取图标名称，不会上传文件内容或图片。",
        timeText: clockNow(),
        activities: [],
        resultGroups: [],
        metricsText: "",
        resultJsonText: "",
        isRunning: false,
        isError: false,
      },
    ],
    running: false,
    progress: null,
    hasPreview: false,
    status: "尚未开始",
  };
}

function clockNow(): string {
  const now = new Date();
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${pad(now.getHours())}:${pad(now.getMinutes())}:${pad(now.getSeconds())}`;
}

function mergeLabels(
  current: AiWorkspaceLabel[],
  updates: AiWorkspaceLabel[],
): AiWorkspaceLabel[] {
  const map = new Map(current.map((label) => [label.itemKey, label]));
  for (const update of updates) {
    map.set(update.itemKey, update);
  }
  return Array.from(map.values());
}

function buildAiGroups(
  labels: AiWorkspaceLabel[],
  items: AiWorkspaceItem[],
): Array<{ categoryName: string; itemNames: string[]; uncertain: boolean }> {
  const groups = new Map<string, { categoryName: string; itemNames: string[]; uncertain: boolean }>();
  for (const label of labels) {
    const name = items.find((item) => item.itemKey === label.itemKey)?.displayName ?? label.itemKey;
    const key = label.source === "uncertain" ? "待确认" : label.label || "不归类";
    const group = groups.get(key) ?? {
      categoryName: key,
      itemNames: [],
      uncertain: label.source === "uncertain",
    };
    group.itemNames.push(name);
    groups.set(key, group);
  }
  return Array.from(groups.values());
}

const MOCK_STALL_REPORT: StallReport = {
  capturedAt: new Date().toISOString(),
  verdict: "thirdPartyShellExtensions",
  idleBaselineMs: 4,
  ordinaryFolderMs: 11,
  desktopFolderMs: 612,
  crabDeskSurfaceMs: 9,
  extensions: [
    {
      name: "CloudSyncOverlay",
      kind: "iconOverlay",
      product: "CloudSync",
      path: "C:\\Program Files\\CloudSync\\CloudSyncShell.dll",
    },
    {
      name: "ArchiveThumbProvider",
      kind: "loadedModule",
      product: "Archive Tools",
      path: "C:\\Program Files\\Archive Tools\\ShellExt64.dll",
    },
  ],
  notes: [
    "桌面文件夹响应明显慢于普通文件夹，CrabDesk 自身表面正常。",
    "差异集中在 Explorer 桌面线程的第三方 Shell 扩展。",
  ],
};

function createMockBackups(): BackupEntry[] {
  const now = Date.now();
  return [0, 1, 2].map((offset) => {
    const createdAt = new Date(now - offset * 86_400_000);
    const name = `CrabDesk-layout-${stamp(createdAt)}.json`;
    const snapshot = createMockSnapshot(offset);
    return {
      path: `C:\\Users\\Administrator\\Documents\\CrabDesk Backups\\${name}`,
      fileName: name,
      createdAt: createdAt.toISOString(),
      sizeBytes: 24_000 + offset * 1_300,
      schemaVersion: 25,
      boxCount: snapshot.boxes.length,
      ruleCount: 5 - offset,
      monitorCount: offset === 2 ? 1 : 2,
      iconCount: snapshot.iconPositions.length,
      snapshot,
    };
  });
}

function createMockSnapshot(variant: number): BackupSnapshot {
  const boxes: BackupBoxSnapshot[] = [
    { title: "工作项目", bounds: { x: 32, y: 32, width: 320, height: 300 }, background: "#2A2D32", accent: "#4EA1D3", isCollapsed: false },
    { title: "临时文件", bounds: { x: 384, y: 32, width: 244, height: 288 }, background: "#33373D", accent: "#D9A05B", isCollapsed: false },
    { title: "设计素材", bounds: { x: 32, y: 360, width: 280, height: 260 }, background: "#24272B", accent: "#C96F6F", isCollapsed: variant === 2 },
  ].slice(0, 3 - Math.min(variant, 1));
  const names = ["报表.xlsx", "合同.pdf", "会议纪要.docx", "设计稿.fig", "配色方案.sketch", "高数笔记.pdf", "英语单词.txt", "截图.png", "Projects", "Steam.lnk"];
  const iconPositions = names
    .slice(0, 10 - variant)
    .map((displayName, index) => ({
      displayName,
      x: 40 + (index % 5) * 120,
      y: 660 + Math.floor(index / 5) * 110,
    }));

  return {
    desktopBounds: { x: 0, y: 0, width: 1920, height: 1080 },
    boxes,
    iconPositions,
    wallpaperPath: variant === 2 ? "" : "C:\\Windows\\Web\\Wallpaper\\Windows\\img0.jpg",
    hasPreviewImage: variant !== 2,
    previewIncludesBoxes: false,
  };
}

function stamp(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${date.getFullYear()}${pad(date.getMonth() + 1)}${pad(date.getDate())}-${pad(date.getHours())}${pad(date.getMinutes())}${pad(date.getSeconds())}`;
}

function folderName(path: string): string {
  const trimmed = path.replace(/[\\/]+$/, "");
  const index = Math.max(trimmed.lastIndexOf("\\"), trimmed.lastIndexOf("/"));
  return index >= 0 ? trimmed.slice(index + 1) : trimmed;
}

function createMockBoxes(): BoxSummary[] {
  return [
    {
      id: "3f7c1a52-8f0e-4a19-9b0d-6f2a1e9c4d01",
      title: "工作项目",
      monitorId: "DISPLAY1",
      monitorLabel: "显示器 1（主显示器）",
      itemCount: 12,
      isMappedFolder: false,
      isSystemBox: false,
      mappedFolderPath: null,
      mappedFolderReadOnly: false,
      mappedFolderCategoryTabs: true,
      bounds: { x: 32, y: 32, width: 320, height: 300 },
      viewMode: "grid",
      sortMode: "name",
    },
    {
      id: "b81d4c93-2a67-4f38-8f52-1c0e6d9a7b02",
      title: "临时文件",
      monitorId: "DISPLAY1",
      monitorLabel: "显示器 1（主显示器）",
      itemCount: 0,
      isMappedFolder: false,
      isSystemBox: false,
      mappedFolderPath: null,
      mappedFolderReadOnly: false,
      mappedFolderCategoryTabs: true,
      bounds: { x: 384, y: 32, width: 244, height: 288 },
      viewMode: "list",
      sortMode: "modified",
    },
    {
      id: "d2e5a7c1-5b48-4c9e-a7f3-8b6d4a2e9c03",
      title: "Projects",
      monitorId: "DISPLAY2",
      monitorLabel: "显示器 2",
      itemCount: 7,
      isMappedFolder: true,
      isSystemBox: false,
      mappedFolderPath: "C:\\Users\\Administrator\\Documents\\Projects",
      mappedFolderReadOnly: true,
      mappedFolderCategoryTabs: true,
      bounds: { x: 40, y: 40, width: 280, height: 340 },
      viewMode: "grid",
      sortMode: "name",
    },
  ];
}

function createWidgetInstance(kind: WidgetKind, index: number): WidgetSummary {
  const meta = WIDGET_META.find((item) => item.kind === kind) ?? WIDGET_META[0]!;
  const size = meta.defaultSize;
  const bounds =
    size === "large"
      ? { x: 48, y: 48, width: 340, height: 260 }
      : size === "panel"
        ? { x: 48, y: 48, width: 320, height: 420 }
        : { x: 48 + index * 12, y: 48 + index * 12, width: 220, height: 200 };

  return {
    id: globalThis.crypto.randomUUID(),
    kind,
    title: "",
    monitorId: "DISPLAY1",
    placement: kind === "fileShelf" ? "floating" : "desktop",
    size,
    bounds,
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
    fileShelf: {
      floatingEnabled: kind === "fileShelf",
      autoHide: kind === "fileShelf",
      mode: "reference",
      itemCount: 0,
    },
    translation: {
      baseUrl: "",
      model: "",
      hasApiKey: false,
      reuseConversation: true,
      conversationIdleMinutes: 30,
      prompt: "",
      targetLanguage: "简体中文",
    },
    tasks: [],
    text: "",
  };
}

function createMockWidgets(): WidgetSummary[] {
  const clock = createWidgetInstance("clock", 0);
  clock.monitorId = "DISPLAY1";
  clock.bounds = { x: 32, y: 32, width: 200, height: 200 };
  clock.clock.showSeconds = true;

  const note = createWidgetInstance("note", 1);
  note.size = "large";
  note.bounds = { x: 264, y: 32, width: 320, height: 240 };
  note.text = "今天的灵感\n把重要的事记下来。\n留一点时间给自己。";

  const todo = createWidgetInstance("todo", 2);
  todo.size = "large";
  todo.bounds = { x: 608, y: 32, width: 320, height: 260 };
  todo.tasks = [
    { id: globalThis.crypto.randomUUID(), text: "整理桌面", isCompleted: true },
    { id: globalThis.crypto.randomUUID(), text: "记下今天的计划", isCompleted: false },
    { id: globalThis.crypto.randomUUID(), text: "读完一本好书", isCompleted: false },
  ];

  const weather = createWidgetInstance("weather", 3);
  weather.monitorId = "DISPLAY2";
  weather.bounds = { x: 40, y: 40, width: 220, height: 200 };

  const network = createWidgetInstance("network", 4);
  network.placement = "center";
  network.size = "large";

  const lyrics = createWidgetInstance("lyrics", 5);
  lyrics.bounds = { x: 32, y: 720, width: 560, height: 160 };
  lyrics.size = "custom";

  return [clock, note, todo, weather, network, lyrics];
}

function mergeWidget(widget: WidgetSummary, patch: WidgetUpdatePatch): void {
  const { bounds, typography, clock, lyrics, network, fileShelf, translation, task, ...rest } = patch;
  Object.assign(widget, rest);
  if (bounds) widget.bounds = { ...widget.bounds, ...bounds };
  if (typography) widget.typography = { ...widget.typography, ...typography };
  if (clock) widget.clock = { ...widget.clock, ...clock };
  if (lyrics) widget.lyrics = { ...widget.lyrics, ...lyrics };
  if (network) widget.network = { ...widget.network, ...network };
  if (fileShelf) widget.fileShelf = { ...widget.fileShelf, ...fileShelf };
  if (translation) {
    const { apiKey, ...settings } = translation;
    widget.translation = { ...widget.translation, ...settings };
    if (apiKey !== undefined) widget.translation.hasApiKey = Boolean(apiKey);
  }
  if (task && "add" in task) {
    widget.tasks.push({ id: globalThis.crypto.randomUUID(), text: task.add, isCompleted: false });
  } else if (task && "complete" in task) {
    const item = widget.tasks.find((item) => item.id === task.complete.id);
    if (item) item.isCompleted = task.complete.isCompleted;
  } else if (task && "remove" in task) {
    widget.tasks = widget.tasks.filter((item) => item.id !== task.remove.id);
  }
}

function delay(milliseconds: number): Promise<void> {
  return new Promise((resolve) => globalThis.setTimeout(resolve, milliseconds));
}

const DEFAULT_APPEARANCE: AppearanceSettings = {
  boxSurface: {
    background: "#2A2D32",
    accent: "#4EA1D3",
    selectionColor: "#4A5BB1",
    backgroundOpacity: 100,
    useAcrylic: false,
    acrylicBlurStrength: 50,
    cornerRadius: 8,
    showBorder: true,
    borderWidth: 1,
    borderOpacity: 40,
    borderColor: "auto",
    showResizeGrip: true,
    showBoxScrollBar: true,
    hoverFeedback: true,
  },
  titleBar: {
    compactCollapsed: true,
    showCollapsedDetails: true,
    height: 38,
    color: "auto",
    fontFamily: "Microsoft YaHei UI",
    fontSize: 10,
    bold: true,
  },
  icons: {
    iconSize: 42,
    labelFontFamily: "Microsoft YaHei UI",
    labelFontSize: 8.5,
    showItemLabels: true,
    highlightCornerRadius: 1,
    horizontalSpacing: 76,
    verticalSpacing: 80,
    viewMode: "grid",
    sortMode: "name",
  },
  desktopIconLabel: {
    customEnabled: true,
    fontFamily: "Microsoft YaHei UI",
    fontSize: 9,
  },
  iconSkin: {
    enabled: false,
    style: "flat",
    appSizePercent: 96,
    appCornerPercent: 27,
    showShortcutArrow: true,
    appPlate: "#FFFFFF",
    folderPlate: "#DDE6F2",
    badgeColor: "#FFFFFF",
  },
};
