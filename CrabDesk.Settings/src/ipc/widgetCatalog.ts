import type { WidgetCatalogItem, WidgetKind, WidgetSize, WidgetSummary } from "./types";

export const WIDGET_META: ReadonlyArray<{
  kind: WidgetKind;
  name: string;
  description: string;
  supportsFreeResize: boolean;
  defaultSize: WidgetSize;
}> = [
  { kind: "clock", name: "时钟", description: "模拟表盘与可选秒针", supportsFreeResize: false, defaultSize: "medium" },
  { kind: "calendar", name: "月历", description: "浏览月份，标记今天", supportsFreeResize: false, defaultSize: "medium" },
  { kind: "note", name: "便签", description: "随手记下灵感", supportsFreeResize: true, defaultSize: "large" },
  { kind: "todo", name: "待办", description: "记录并完成每一件事", supportsFreeResize: true, defaultSize: "medium" },
  { kind: "translation", name: "翻译", description: "随时翻译一段文字", supportsFreeResize: false, defaultSize: "large" },
  { kind: "weather", name: "天气", description: "关心城市的阴晴冷暖", supportsFreeResize: false, defaultSize: "medium" },
  { kind: "performance", name: "性能监控", description: "实时查看 CPU、GPU、内存与磁盘", supportsFreeResize: false, defaultSize: "medium" },
  { kind: "network", name: "网络监控", description: "进程流量排行、实时网速与曲线", supportsFreeResize: false, defaultSize: "large" },
  { kind: "controlCenter", name: "控制中心", description: "开关、音量、亮度与媒体控制", supportsFreeResize: false, defaultSize: "panel" },
  { kind: "lyrics", name: "桌面歌词", description: "随音乐滚动，逐字点亮歌词", supportsFreeResize: true, defaultSize: "panel" },
  { kind: "fileShelf", name: "文件中转站", description: "通过引用或独立副本收集文件", supportsFreeResize: false, defaultSize: "large" },
];

export function buildWidgetCatalog(widgets: WidgetSummary[]): WidgetCatalogItem[] {
  return WIDGET_META.flatMap((meta) => {
    const instances = widgets.filter((item) => item.kind === meta.kind);
    return (instances.length ? instances : [null]).map((instance) => ({ ...meta, instance }));
  });
}
