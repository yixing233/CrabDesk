import type {
  BackupSettings,
  BoxSurfaceSettings,
  DesktopIconLabelSettings,
  GeneralSettings,
  HotkeysSettings,
  IconSettings,
  IconSkinSettings,
  SettingsSnapshot,
  TitleBarSettings,
  UpdateSettings,
  WidgetAppearanceSettings,
} from "../ipc/types";

/** Sections the settings window can patch, keyed by their command name. */
export interface SectionMap {
  general: GeneralSettings;
  hotkeys: HotkeysSettings;
  backup: BackupSettings;
  updates: UpdateSettings;
  widgetAppearance: WidgetAppearanceSettings;
  boxSurface: BoxSurfaceSettings;
  titleBar: TitleBarSettings;
  icons: IconSettings;
  desktopIconLabel: DesktopIconLabelSettings;
  iconSkin: IconSkinSettings;
}

export type Section = keyof SectionMap;
export type SectionPatch<K extends Section> = Partial<SectionMap[K]>;

const APPEARANCE_SECTIONS: ReadonlySet<Section> = new Set<Section>([
  "boxSurface",
  "titleBar",
  "icons",
  "desktopIconLabel",
  "iconSkin",
]);

/**
 * Applies a patch to the local copy so the UI reacts immediately, before the
 * host confirms. The revision is left untouched: only the host decides it.
 */
export function mergeSection<K extends Section>(
  snapshot: SettingsSnapshot,
  section: K,
  patch: SectionPatch<K>,
): SettingsSnapshot {
  if (section === "general") {
    return { ...snapshot, general: { ...snapshot.general, ...patch } };
  }

  if (APPEARANCE_SECTIONS.has(section)) {
    const key = section as keyof SettingsSnapshot["appearance"];
    return {
      ...snapshot,
      appearance: {
        ...snapshot.appearance,
        [key]: { ...snapshot.appearance[key], ...patch },
      },
    } as SettingsSnapshot;
  }

  const topLevel = section as "hotkeys" | "backup" | "updates" | "widgetAppearance";
  return {
    ...snapshot,
    [topLevel]: { ...snapshot[topLevel], ...patch },
  } as SettingsSnapshot;
}

/**
 * A snapshot older than the one already shown must not overwrite newer local
 * edits; equal revisions are still applied because they may carry host-side
 * normalization of the value just sent.
 */
export function shouldApplySnapshot(
  current: SettingsSnapshot | null,
  incoming: SettingsSnapshot,
): boolean {
  return current === null || incoming.sessionId !== current.sessionId || incoming.revision >= current.revision;
}
