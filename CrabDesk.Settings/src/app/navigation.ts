export const navigationGroups = [
  { title: "基础", items: [
    { id: "general", label: "常规" },
    { id: "hotkeys", label: "快捷键" },
  ] },
  { title: "个性化", items: [
    { id: "desktop-icons", label: "桌面图标" },
    { id: "appearance", label: "盒子外观" },
    { id: "widgets", label: "小组件" },
  ] },
  { title: "桌面管理", items: [
    { id: "boxes", label: "桌面盒子" },
    { id: "organization", label: "整理规则" },
    { id: "file-shelf", label: "文件中转站" },
  ] },
  { title: "系统", items: [
    { id: "backup", label: "备份与恢复" },
    { id: "about", label: "关于" },
  ] },
] as const;

export type NavigationId = typeof navigationGroups[number]["items"][number]["id"];
export const settingsRoutes: string[] = [
  ...navigationGroups.flatMap(group => group.items.map(item => item.id)),
  "ai",
];

export function boxTabFromHash(hash: string) {
  const tab = /^#\/?appearance\/(title|content|interaction)$/.exec(hash)?.[1];
  return tab === "title" || tab === "content" || tab === "interaction" ? tab : "box";
}

export function routeFromHash(hash: string) {
  const page = hash.replace(/^#\/?/, "").trim();
  if (boxTabFromHash(hash) !== "box") return "appearance";
  if (page === "diagnostics") return "about";
  if (page === "smart-organization") return "organization";
  return settingsRoutes.includes(page) ? page : "general";
}

export function isWorkspaceRoute(page: string) {
  return page === "widgets" || page === "boxes" || page === "file-shelf";
}
