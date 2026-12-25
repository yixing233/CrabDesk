import { describe, expect, it } from "vitest";
import type { SettingsSnapshot } from "../ipc/types";
import { mergeSection, shouldApplySnapshot } from "./sections";

function createSnapshot(revision = 3): SettingsSnapshot {
  return {
    revision,
    general: {
      themeMode: "system",
      windowBackdrop: "mica",
      startWithWindows: false,
      confirmDeleteBox: true,
      launchToTray: true,
      showSystemItems: true,
      showHiddenFiles: false,
      refreshAfterRename: true,
      animationEnabled: true,
    },
    appearance: {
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
        borderColor: "#FFFFFF",
        showResizeGrip: true,
        showBoxScrollBar: true,
        hoverFeedback: true,
      },
      titleBar: { height: 38, color: "#FFFFFF", fontFamily: "Microsoft YaHei UI", fontSize: 10, bold: true, compactCollapsed: true, showCollapsedDetails: true },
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
      desktopIconLabel: { customEnabled: true, fontFamily: "Microsoft YaHei UI", fontSize: 9 },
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
    },
    hotkeys: {
      showDesktop: { enabled: true, modifiers: ["control", "alt"], key: "D" },
      organizeDesktop: { enabled: true, modifiers: ["control", "alt"], key: "O" },
      widgetCenter: { enabled: false, modifiers: ["control", "alt"], key: "W" },
      widgetCenterAvailable: false,
    },
    backup: { dailyBackup: true, intervalHours: 24, retentionDays: 7, directory: "C:\\Backups" },
    updates: { checkOnStartup: true },
    widgetAppearance: {
      centerEnabled: true,
      centerThemeMode: "system",
      cornerRadius: 8,
      acrylic: {
        followBoxAppearance: true,
        background: "#20242C",
        backgroundOpacity: 45,
        blurStrength: 50,
      },
    },
  };
}

describe("mergeSection", () => {
  it("patches a general field without touching the rest", () => {
    const merged = mergeSection(createSnapshot(), "general", { launchToTray: false });

    expect(merged.general.launchToTray).toBe(false);
    expect(merged.general.themeMode).toBe("system");
    expect(merged.appearance.boxSurface.cornerRadius).toBe(8);
  });

  it("patches a nested appearance section and leaves siblings intact", () => {
    const merged = mergeSection(createSnapshot(), "iconSkin", { style: "gradient", enabled: true });

    expect(merged.appearance.iconSkin.style).toBe("gradient");
    expect(merged.appearance.iconSkin.enabled).toBe(true);
    expect(merged.appearance.iconSkin.appPlate).toBe("#FFFFFF");
    expect(merged.appearance.icons.iconSize).toBe(42);
  });

  it("does not mutate the snapshot it was given", () => {
    const original = createSnapshot();
    mergeSection(original, "boxSurface", { cornerRadius: 16 });

    expect(original.appearance.boxSurface.cornerRadius).toBe(8);
  });

  it("leaves the revision to the host", () => {
    const merged = mergeSection(createSnapshot(7), "titleBar", { height: 44 });

    expect(merged.revision).toBe(7);
  });
});

describe("shouldApplySnapshot", () => {
  it("accepts the first snapshot", () => {
    expect(shouldApplySnapshot(null, createSnapshot(1))).toBe(true);
  });

  it("ignores an older revision so a stale event cannot undo a newer edit", () => {
    expect(shouldApplySnapshot(createSnapshot(5), createSnapshot(4))).toBe(false);
  });

  it("accepts an equal revision so host normalization still lands", () => {
    expect(shouldApplySnapshot(createSnapshot(5), createSnapshot(5))).toBe(true);
  });
});
