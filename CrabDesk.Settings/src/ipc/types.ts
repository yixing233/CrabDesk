/**
 * Wire contract shared with the C# host. Field names are camelCase and every
 * enum travels as an explicit lowercase string, so a C# rename cannot silently
 * change the protocol.
 */

export type ThemeMode = "system" | "light" | "dark";
export type BackdropKind = "mica" | "micaAlt" | "acrylic";
export type IconSkinStyle = "flat" | "gradient";
export type BoxViewMode = "grid" | "list";
export type BoxSortMode = "manual" | "name" | "type" | "modified";

export interface GeneralSettings {
  themeMode: ThemeMode;
  windowBackdrop: BackdropKind;
  startWithWindows: boolean;
  confirmDeleteBox: boolean;
  launchToTray: boolean;
  showSystemItems: boolean;
  showHiddenFiles: boolean;
  refreshAfterRename: boolean;
  animationEnabled: boolean;
}

/** Opacity and blur values travel as 0–100 percentages, matching the UI. */
export interface BoxSurfaceSettings {
  background: string;
  accent: string;
  selectionColor: string;
  backgroundOpacity: number;
  useAcrylic: boolean;
  acrylicBlurStrength: number;
  cornerRadius: number;
  showBorder: boolean;
  borderWidth: number;
  borderOpacity: number;
  borderColor: string;
  showResizeGrip: boolean;
  showBoxScrollBar: boolean;
  hoverFeedback: boolean;
}

export interface TitleBarSettings {
  compactCollapsed: boolean;
  showCollapsedDetails: boolean;
  height: number;
  color: string;
  fontFamily: string;
  fontSize: number;
  bold: boolean;
}

export interface IconSettings {
  iconSize: number;
  labelFontFamily: string;
  labelFontSize: number;
  showItemLabels: boolean;
  highlightCornerRadius: number;
  horizontalSpacing: number;
  verticalSpacing: number;
  viewMode: BoxViewMode;
  sortMode: BoxSortMode;
}

export interface DesktopIconLabelSettings {
  customEnabled: boolean;
  fontFamily: string;
  fontSize: number;
}

export interface IconSkinSettings {
  enabled: boolean;
  style: IconSkinStyle;
  appSizePercent: number;
  appCornerPercent: number;
  showShortcutArrow: boolean;
  appPlate: string;
  folderPlate: string;
  badgeColor: string;
}

export interface AppearanceSettings {
  boxSurface: BoxSurfaceSettings;
  titleBar: TitleBarSettings;
  icons: IconSettings;
  desktopIconLabel: DesktopIconLabelSettings;
  iconSkin: IconSkinSettings;
}

export interface SettingsSnapshot {
  sessionId?: string;
  /** Increases when an exported setting changes in the current host session. */
  revision: number;
  general: GeneralSettings;
  appearance: AppearanceSettings;
  widgetAppearance: WidgetAppearanceSettings;
  hotkeys: HotkeysSettings;
  backup: BackupSettings;
  updates: UpdateSettings;
}

export interface DesktopStatus {
  connected: boolean;
  paused: boolean;
  hotkeys: HotkeysStatus;
}

export type HotkeyModifier = "control" | "alt" | "shift" | "windows";
export type HotkeyStatus = "disabled" | "registered" | "conflict" | "failed";

export interface HotkeyBinding {
  enabled: boolean;
  modifiers: HotkeyModifier[];
  /** "A".."Z" or "F1".."F12". */
  key: string;
}

export interface HotkeysSettings {
  showDesktop: HotkeyBinding;
  organizeDesktop: HotkeyBinding;
  widgetCenter: HotkeyBinding;
  /** Read-only: whether the widget center feature is enabled at all. */
  widgetCenterAvailable: boolean;
}

export interface HotkeysStatus {
  showDesktop: HotkeyStatus;
  organizeDesktop: HotkeyStatus;
  widgetCenter: HotkeyStatus;
}

export interface BackupSettings {
  dailyBackup: boolean;
  intervalHours: number;
  retentionDays: number;
  directory: string;
}

export interface UpdateSettings {
  checkOnStartup: boolean;
}

export interface BackupEntry {
  path: string;
  fileName: string;
  /** ISO 8601. */
  createdAt: string;
  sizeBytes: number;
  schemaVersion: number;
  boxCount: number;
  ruleCount: number;
  monitorCount: number;
  iconCount: number;
  snapshot: BackupSnapshot;
}

export interface BackupBoxSnapshot {
  title: string;
  bounds: BoxBounds;
  background: string;
  accent: string;
  isCollapsed: boolean;
}

export interface BackupIconPosition {
  displayName: string;
  x: number;
  y: number;
}

/** The geometric state stored alongside the full application state. */
export interface BackupSnapshot {
  previewOmitted?: boolean;
  desktopBounds: BoxBounds;
  boxes: BackupBoxSnapshot[];
  iconPositions: BackupIconPosition[];
  wallpaperPath: string;
  /** True when the backup also stored a rendered desktop PNG. */
  hasPreviewImage: boolean;
  previewIncludesBoxes: boolean;
}

export interface ShellExtensionEntry {
  name: string;
  kind: "iconOverlay" | "loadedModule";
  product: string;
  path: string;
}

export type StallVerdict =
  | "noStall"
  | "thirdPartyShellExtensions"
  | "crabDeskBlocked"
  | "inconclusive";

/** A latency of -1 means that step could not be measured. */
export interface StallReport {
  capturedAt: string;
  verdict: StallVerdict;
  idleBaselineMs: number;
  ordinaryFolderMs: number;
  desktopFolderMs: number;
  crabDeskSurfaceMs: number;
  extensions: ShellExtensionEntry[];
  notes: string[];
}

export type UpdateCheckStatus =
  | "notChecked"
  | "notConfigured"
  | "upToDate"
  | "updateAvailable"
  | "offline"
  | "rateLimited"
  | "failed";

export interface UpdateState {
  status: UpdateCheckStatus;
  message: string | null;
  currentVersion: string;
  latestVersion: string | null;
  releasePageUrl: string | null;
  canDownload: boolean;
}

export interface AboutInfo {
  version: string;
  configDirectory: string;
  backupDirectory: string;
  update: UpdateState;
}

export interface BoxBounds {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface BoxSummary {
  id: string;
  title: string;
  monitorId: string;
  monitorLabel?: string | null;
  itemCount?: number | null;
  isMappedFolder: boolean;
  isSystemBox: boolean;
  mappedFolderPath: string | null;
  mappedFolderReadOnly: boolean;
  mappedFolderCategoryTabs: boolean;
  bounds: BoxBounds;
  viewMode: BoxViewMode;
  sortMode: BoxSortMode;
}

export type WidgetKind =
  | "clock"
  | "calendar"
  | "note"
  | "todo"
  | "translation"
  | "weather"
  | "performance"
  | "network"
  | "controlCenter"
  | "lyrics"
  | "fileShelf";

export type WidgetPlacement = "desktop" | "center";

export type WidgetSize =
  | "small"
  | "medium"
  | "wide"
  | "large"
  | "compact"
  | "landscape"
  | "custom"
  | "panel";

export type WidgetBackgroundMaterial = "solid" | "acrylic" | "transparent";
export type WidgetColorTheme = "signature" | "light" | "dark";
export type NetworkDisplayMode = "details" | "speeds" | "curve";
export type NetworkProcessSort = "download" | "upload";

export interface WidgetTodoItem {
  id: string;
  text: string;
  isCompleted: boolean;
  dateRangeText?: string;
}

export interface WidgetTypographySettings {
  fontFamily: string;
  /** Percent, 75–150. */
  fontScale: number;
  fontWeight: number;
  italic: boolean;
}

export interface ClockWidgetSettings {
  use24HourClock: boolean;
  showSeconds: boolean;
}

export interface LyricsWidgetSettings {
  fontFamily: string;
  fontSize: number;
  fontWeight: number;
  italic: boolean;
  lineSpacing: number;
  offsetMilliseconds: number;
  wordHighlight: boolean;
  transparentBackground: boolean;
  lightText: boolean | null;
}

export interface NetworkWidgetSettings {
  displayMode: NetworkDisplayMode;
  processSort: NetworkProcessSort;
  adapterId: string;
  latencyTarget: string;
}

export interface FileShelfWidgetSettings {
  floatingEnabled: boolean;
  autoHide: boolean;
  /** "reference" keeps the original file; "copy" collects an independent copy. */
  mode: "reference" | "copy";
  itemCount: number;
}

export interface TranslationWidgetSettings {
  baseUrl: string;
  model: string;
  /** Never the secret itself: the host only reports whether a key exists. */
  hasApiKey: boolean;
  reuseConversation: boolean;
  conversationIdleMinutes: number;
  prompt: string;
  targetLanguage: string;
}

export interface WidgetSummary {
  id: string;
  kind: WidgetKind;
  title: string;
  monitorId: string;
  placement: WidgetPlacement | "floating";
  size: WidgetSize;
  bounds: BoxBounds;
  isLocked: boolean;
  backgroundMaterial: WidgetBackgroundMaterial;
  colorTheme: WidgetColorTheme;
  typography: WidgetTypographySettings;
  clock: ClockWidgetSettings;
  lyrics: LyricsWidgetSettings;
  network: NetworkWidgetSettings;
  fileShelf: FileShelfWidgetSettings;
  translation: TranslationWidgetSettings;
  tasks: WidgetTodoItem[];
  text: string;
}

/** Gallery card: catalog entry when `instance` is null, otherwise a live widget. */
export interface WidgetCatalogItem {
  kind: WidgetKind;
  name: string;
  description: string;
  supportsFreeResize: boolean;
  instance: WidgetSummary | null;
}

export interface WidgetCenterSettings {
  enabled: boolean;
  themeMode: ThemeMode;
}

export interface WidgetAcrylicSettings {
  followBoxAppearance: boolean;
  background: string;
  /** Percent, 0–100. */
  backgroundOpacity: number;
  blurStrength: number;
}

/** Widget-center and shared widget surface settings, saved with the app settings. */
export interface WidgetAppearanceSettings {
  centerEnabled: boolean;
  centerThemeMode: ThemeMode;
  cornerRadius: number;
  acrylic: WidgetAcrylicSettings;
}

/** Patch accepted by `widgets.update`; unset fields are left untouched. */
export interface WidgetUpdatePatch {
  title?: string;
  placement?: WidgetPlacement;
  size?: WidgetSize;
  monitorId?: string;
  bounds?: Partial<Pick<BoxBounds, "width" | "height">>;
  isLocked?: boolean;
  backgroundMaterial?: WidgetBackgroundMaterial;
  colorTheme?: WidgetColorTheme;
  typography?: Partial<Pick<WidgetTypographySettings, "fontScale" | "italic">>;
  clock?: Partial<ClockWidgetSettings>;
  lyrics?: Partial<Omit<LyricsWidgetSettings, "fontFamily" | "fontWeight" | "italic">>;
  network?: Partial<Omit<NetworkWidgetSettings, "adapterId">>;
  fileShelf?: Partial<Omit<FileShelfWidgetSettings, "itemCount">>;
  translation?: Partial<Omit<TranslationWidgetSettings, "hasApiKey" | "prompt">> & { apiKey?: string };
  task?: { add: string } | { complete: { id: string; isCompleted: boolean } } |
    { remove: { id: string } } | { dates: { id: string } };
  weatherLocations?: true;
}

export interface MonitorOption {
  id: string;
  label: string;
  isPrimary: boolean;
}

export type DesktopItemKind = "file" | "folder" | "shortcut" | "shell";
export type OrganizationRuleAction = "assignToBox" | "keepUnassigned" | "ignore";

export interface OrganizationSettings {
  enabled: boolean;
  runOnStartup: boolean;
  runOnDesktopChanges: boolean;
  reassignExistingItems: boolean;
}

/** Display-only destination resolved by the host. The saved binding can be different. */
export interface OrganizationDestination {
  boxId: string;
  boxTitle: string;
  tabId?: string | null;
  tabTitle?: string | null;
}

export interface OrganizationRule {
  id: string;
  title: string;
  enabled: boolean;
  priority: number;
  itemKinds: DesktopItemKind[];
  namePattern: string;
  extensions: string[];
  action: OrganizationRuleAction;
  targetBoxId: string | null;
  resolvedTarget?: OrganizationDestination | null;
}

export interface OrganizationDecision {
  itemKey: string;
  itemName: string;
  ruleId: string;
  ruleTitle: string;
  action: OrganizationRuleAction;
  targetBoxId: string | null;
  targetTabId?: string | null;
  resolvedTarget?: OrganizationDestination | null;
}

export interface OrganizationApplyResult {
  assigned: number;
  unassigned: number;
  ignored: number;
  invalidTargets: number;
}

export interface OrganizationConflict {
  firstRuleId: string;
  firstRuleTitle: string;
  secondRuleId: string;
  secondRuleTitle: string;
}

/** Read-only view of the rules page. */
export interface OrganizationWorkspace {
  settings: OrganizationSettings;
  rules: OrganizationRule[];
  conflicts: OrganizationConflict[];
  canUndo: boolean;
  /** Boxes that rules can target; mapped folders are excluded. */
  boxes: Array<{ id: string; title: string }>;
}

export interface AiClassificationSettings {
  baseUrl: string;
  model: string;
  /** The host reports whether a key exists; it never returns the secret. */
  hasApiKey: boolean;
  categoryLabels: string;
  customPrompt: string;
  reassignExistingItems: boolean;
  webSearchEnabled: boolean;
  /** Wire id: tavily | brave | serper | bing | exa | searxng. */
  webSearchProvider: string;
  /** Required only for self-hosted providers such as SearXNG. */
  webSearchEndpoint: string;
  webSearchHasApiKey: boolean;
  configuredProviders?: string[];
  apiKey?: string;
  /** Write-only: the key to store for the selected provider. Never returned. */
  webSearchApiKey?: string;
}

export interface WebSearchProviderInfo {
  id: string;
  displayName: string;
  requiresApiKey: boolean;
  requiresEndpoint: boolean;
  defaultEndpoint: string;
  consoleUrl: string;
  hint: string;
}

export interface AiClassificationApplyResult {
  requested: number;
  classified: number;
  applied: number;
  createdBoxes: number;
  unmatched: number;
}

export interface OrganizationPreviewSection {
  title: string;
  items: Array<{ itemName: string; ruleTitle: string }>;
}

export type AiLabelSource = "none" | "ai" | "manual" | "excluded" | "uncertain";

/** One desktop icon shown in the AI workbench grid. */
export interface AiWorkspaceItem {
  itemKey: string;
  displayName: string;
  kind: DesktopItemKind;
  /** Host-provided PNG data URL for the real shell icon; null falls back to a glyph. */
  iconDataUrl?: string | null;
}

/** The label currently attached to one icon, with how it was produced. */
export interface AiWorkspaceLabel {
  itemKey: string;
  label: string;
  source: AiLabelSource;
}

export type AiActivityState = "running" | "classified" | "uncertain" | "stopped";

export interface AiConversationActivity {
  itemKey: string;
  itemName: string;
  state: AiActivityState;
}

export interface AiConversationGroup {
  categoryName: string;
  itemNames: string[];
  uncertain: boolean;
}

export interface AiConversationMessage {
  id: string;
  role: "system" | "user" | "assistant";
  text: string;
  timeText: string;
  activities: AiConversationActivity[];
  resultGroups: AiConversationGroup[];
  /** Transport / token / duration summary; empty when unavailable. */
  metricsText: string;
  resultJsonText: string;
  isRunning: boolean;
  isError: boolean;
}

export interface AiRunProgress {
  completedItems: number;
  totalItems: number;
  indeterminate: boolean;
  message: string;
}

export interface AiWorkbenchState {
  previewId: string;
  categories?: string[];
  workspaceRevision: number;
  items: AiWorkspaceItem[];
  labels: AiWorkspaceLabel[];
  messages: AiConversationMessage[];
  running: boolean;
  progress: AiRunProgress | null;
  hasPreview: boolean;
  status: string;
}

export interface SettingsCapabilities {
  acrylicSupported: boolean;
  fontFamilies: string[];
  webSearchProviders: WebSearchProviderInfo[];
}

export interface HelloResult {
  protocolVersion: number;
  sessionId: string;
  routes: string[];
  capabilities: SettingsCapabilities;
}

export interface SettingsNavigation {
  page: string;
  requestId: number;
  widgetId?: string;
}

export interface SettingsWindowApi {
  onWorkspaceChanged(listener: () => void): Promise<() => void>;
  onNavigate(listener: (navigation: SettingsNavigation) => void): Promise<() => void>;
  ready(protocolVersion: number): Promise<void>;
  present(requestId: number, page: string): Promise<void>;
  openLegacy(page: string): Promise<void>;
}

export interface SettingsApi {
  window?: SettingsWindowApi;
  operations?: import("./operations").OperationMonitor;
  hello(): Promise<HelloResult>;
  getSettings(): Promise<SettingsSnapshot>;
  getDesktopStatus(): Promise<DesktopStatus>;
  setGeneral(patch: Partial<GeneralSettings>, expectedRevision?: number): Promise<SettingsSnapshot>;
  setBoxSurface(patch: Partial<BoxSurfaceSettings>, expectedRevision?: number): Promise<SettingsSnapshot>;
  setTitleBar(patch: Partial<TitleBarSettings>, expectedRevision?: number): Promise<SettingsSnapshot>;
  setIcons(patch: Partial<IconSettings>, expectedRevision?: number): Promise<SettingsSnapshot>;
  setDesktopIconLabel(
    patch: Partial<DesktopIconLabelSettings>,
    expectedRevision?: number,
  ): Promise<SettingsSnapshot>;
  setIconSkin(patch: Partial<IconSkinSettings>, expectedRevision?: number): Promise<SettingsSnapshot>;
  resetAppearance(expectedRevision?: number, group?: import("../state/appearanceGroups").AppearanceGroup): Promise<SettingsSnapshot>;
  previewIcons?(skin: IconSkinSettings): Promise<(string | null)[]>;
  setHotkeys(patch: Partial<HotkeysSettings>, expectedRevision?: number): Promise<SettingsSnapshot>;
  setBackup(patch: Partial<BackupSettings>, expectedRevision?: number): Promise<SettingsSnapshot>;
  setUpdates(patch: Partial<UpdateSettings>, expectedRevision?: number): Promise<SettingsSnapshot>;
  setWidgetAppearance(
    patch: Partial<WidgetAppearanceSettings>,
    expectedRevision?: number,
  ): Promise<SettingsSnapshot>;
  getOrganization(): Promise<OrganizationWorkspace>;
  resolveOrganizationRule(rule: OrganizationRule): Promise<OrganizationDestination | null>;
  setOrganization(patch: Partial<OrganizationSettings>): Promise<OrganizationSettings>;
  saveOrganizationRule(rule: OrganizationRule): Promise<OrganizationRule>;
  deleteOrganizationRules(ids: string[]): Promise<void>;
  /** Persists the full rule order; the host maps list position to priority. */
  reorderOrganizationRules(orderedIds: string[]): Promise<void>;
  duplicateOrganizationRule(id: string): Promise<OrganizationRule>;
  installDefaultOrganizationRules(): Promise<OrganizationRule[]>;
  previewOrganization(): Promise<{ previewId: string; decisions: OrganizationDecision[] }>;
  applyOrganization(previewId: string): Promise<OrganizationApplyResult>;
  undoOrganization(): Promise<void>;
  getAiClassification(): Promise<AiClassificationSettings>;
  setAiClassification(patch: Partial<AiClassificationSettings>): Promise<AiClassificationSettings>;
  testAiConnection(): Promise<{ ok: boolean; message: string }>;
  getAiWorkbench(): Promise<AiWorkbenchState>;
  pollAiWorkbench?(previous: AiWorkbenchState): Promise<AiWorkbenchState>;
  getAiIcons?(itemKeys: string[]): Promise<Record<string, string>>;
  refreshAiDesktop(): Promise<AiWorkbenchState>;
  runAiClassification(itemKeys: string[], workspaceRevision: number): Promise<AiWorkbenchState>;
  cancelAiClassification(): Promise<void>;
  setAiItemLabel(itemKey: string, label: string, previewId: string): Promise<AiWorkbenchState>;
  applyAiWorkbench(itemKeys: string[], previewId: string): Promise<AiClassificationApplyResult>;
  onAiWorkbenchChanged?(listener: (state: AiWorkbenchState) => void): () => void;
  reconnectDesktop(): Promise<DesktopStatus>;
  setPaused(paused: boolean): Promise<DesktopStatus>;
  getBackups(): Promise<BackupEntry[]>;
  getBackupPreview?(path: string, signal: AbortSignal): Promise<Blob>;
  createBackup(): Promise<Pick<BackupEntry, "fileName">>;
  deleteBackup(path: string): Promise<void>;
  restoreBackup(path: string): Promise<void>;
  /** Host opens its own save dialog and writes the file. */
  exportBackup(): Promise<boolean>;
  /** Host opens its own open dialog and restores the chosen file. */
  importBackup(): Promise<boolean>;
  pickBackupDirectory(): Promise<string | null>;
  migrateFromCoodesker(fromFile?: boolean): Promise<{ success: boolean; message: string } | null>;
  getAboutInfo(): Promise<AboutInfo>;
  checkForUpdates(): Promise<UpdateState>;
  /** Downloads, verifies and launches the installer; the host exits afterwards. */
  downloadAndInstallUpdate(version: string, confirmPreview: () => Promise<boolean>): Promise<{ success: boolean; message: string } | null>;
  openReleasePage(): Promise<void>;
  openConfigDirectory(): Promise<void>;
  clearThumbnailCache(): Promise<number>;
  /** Rebuilds the default boxes after backing up the current layout. */
  resetLayout(): Promise<{ backupFileName: string; disabledRuleCount: number }>;
  getDiagnosticsText(): Promise<string>;
  runDesktopDiagnostics(): Promise<StallReport>;
  listBoxes(): Promise<BoxSummary[]>;
  createBox(title: string): Promise<BoxSummary>;
  createMappedBox(path: string): Promise<BoxSummary>;
  pickFolder(): Promise<string | null>;
  renameBox(id: string, title: string): Promise<BoxSummary>;
  setBoxBounds(id: string, bounds: Partial<BoxBounds>): Promise<BoxSummary>;
  deleteBox(id: string): Promise<void>;
  updateMappedFolder(id: string, path: string): Promise<BoxSummary>;
  setMappedReadOnly(id: string, value: boolean): Promise<BoxSummary>;
  setMappedCategoryTabs(id: string, value: boolean): Promise<BoxSummary>;
  setBoxViewMode(id: string, mode: BoxViewMode): Promise<BoxSummary>;
  setBoxSortMode(id: string, mode: BoxSortMode): Promise<BoxSummary>;
  listWidgets(): Promise<WidgetCatalogItem[]>;
  addWidget(kind: WidgetKind): Promise<WidgetSummary>;
  updateWidget(id: string, patch: WidgetUpdatePatch): Promise<WidgetSummary>;
  removeWidget(id: string): Promise<void>;
  getMonitors(): Promise<MonitorOption[]>;
  onSettingsChanged(listener: (snapshot: SettingsSnapshot) => void): Promise<() => void>;
  onDesktopChanged(listener: (status: DesktopStatus) => void): Promise<() => void>;
}

export interface ProtocolError {
  code: string;
  message: string;
  revision?: number;
}
