import type { Section, SectionMap } from "./sections";

type Fields = { [K in Section]?: readonly (keyof SectionMap[K])[] };

// Shared by the draft queue and browser mock. The host restores its own model defaults.
export const appearanceGroups = {
  iconStyle: { iconSkin: ["enabled", "style", "appSizePercent", "appCornerPercent", "appPlate", "folderPlate"] },
  shortcutArrow: { iconSkin: ["showShortcutArrow", "badgeColor"] },
  highlight: { icons: ["highlightCornerRadius"], boxSurface: ["selectionColor"] },
  desktopLabels: { desktopIconLabel: ["customEnabled", "fontFamily", "fontSize"] },
  boxBackground: { boxSurface: ["background", "backgroundOpacity", "useAcrylic", "acrylicBlurStrength"] },
  boxBorder: { boxSurface: ["cornerRadius", "showBorder", "borderWidth", "borderOpacity", "borderColor"] },
  titleLayout: { titleBar: ["height", "compactCollapsed", "showCollapsedDetails"] },
  titleText: { titleBar: ["fontFamily", "fontSize", "bold", "color"] },
  boxView: { icons: ["viewMode", "sortMode"] },
  boxGrid: { icons: ["iconSize", "horizontalSpacing", "verticalSpacing"] },
  boxLabels: { icons: ["showItemLabels", "labelFontFamily", "labelFontSize"] },
  boxInteraction: { boxSurface: ["hoverFeedback", "showResizeGrip", "showBoxScrollBar"] },
  boxConfirmation: { general: ["confirmDeleteBox"] },
  widgetTheme: { widgetAppearance: ["centerThemeMode"] },
  widgetCorners: { widgetAppearance: ["cornerRadius"] },
  widgetAcrylic: { widgetAppearance: ["acrylic"] },
} as const satisfies Record<string, Fields>;

export type AppearanceGroup = keyof typeof appearanceGroups;

export function groupFields(group: AppearanceGroup) {
  return Object.entries(appearanceGroups[group]) as [Section, readonly string[]][];
}
