import type { OrganizationDecision, OrganizationDestination, OrganizationRuleAction } from "../ipc/types";

export function describeDestination(
  action: OrganizationRuleAction,
  title: string,
  target?: OrganizationDestination | null,
): string {
  if (action === "keepUnassigned") return "保留在桌面";
  if (action === "ignore") return "忽略，不整理";
  if (!target) return `整理时创建「${title.trim()}」`;
  return `放入「${target.tabTitle ?? target.boxTitle}」`;
}

interface PreviewSection {
  key: string;
  title: string;
  items: OrganizationDecision[];
}

export function buildPreview(previewId: string, decisions: OrganizationDecision[]) {
  const groups = new Map<string, PreviewSection>();
  for (const item of decisions) {
    const target = item.resolvedTarget;
    const key = item.action !== "assignToBox" ? item.action
      : target ? `box:${target.boxId}:${target.tabId ?? ""}` : `create:${item.ruleTitle.trim()}`;
    let group = groups.get(key);
    if (!group) {
      group = { key, title: describeDestination(item.action, item.ruleTitle, target), items: [] };
      groups.set(key, group);
    }
    group.items.push(item);
  }

  return {
    previewId,
    summary: `共 ${decisions.length} 项将被处理`,
    sections: Array.from(groups.values()),
  };
}
