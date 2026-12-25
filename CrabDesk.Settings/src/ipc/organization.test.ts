import { describe, expect, it, vi } from "vitest";
import { createTauriSettingsApi } from "./tauri";
import { createMockSettingsApi } from "./mock";
import { buildPreview, describeDestination } from "../pages/organizationDestinations";
import type { OrganizationDecision, OrganizationDestination } from "./types";

function setup() {
  const invoke = vi.fn();
  return { api: createTauriSettingsApi(invoke, vi.fn()), invoke };
}

describe("organization commands", () => {
  it("keeps the original binding and strips display fields for both draft lookup and save", async () => {
    const { api, invoke } = setup();
    const target = { boxId: "parent", boxTitle: "组合盒子", tabId: "tab", tabTitle: "图片" };
    const rule = { id: "r", title: "图片", action: "assignToBox" as const, enabled: true,
      namePattern: "*", extensions: [], itemKinds: [], priority: 1, targetBoxId: null };
    const displayRule = { ...rule, resolvedTarget: target };
    invoke.mockResolvedValue(displayRule);
    expect(await api.resolveOrganizationRule(displayRule)).toEqual(target);
    await api.saveOrganizationRule(displayRule);
    expect(invoke.mock.calls.map((call) => call[1])).toEqual([
      { method: "organization.resolve", params: { rule } },
      { method: "organization.save", params: { rule } },
    ]);
  });

  it("shows only the final name and keeps identically named destinations separate", () => {
    const photo = { boxId: "a", boxTitle: "组合盒子", tabId: "photo", tabTitle: "图片" };
    const decision = (itemKey: string, resolvedTarget: OrganizationDestination): OrganizationDecision => ({
      itemKey, itemName: "同名文件", ruleId: itemKey, ruleTitle: "分类", action: "assignToBox",
      targetBoxId: resolvedTarget.boxId, targetTabId: resolvedTarget.tabId, resolvedTarget,
    });
    const { sections } = buildPreview("id", [
      decision("1", photo), decision("2", photo),
      decision("3", { ...photo, tabId: "zip", tabTitle: "压缩" }),
      decision("4", { ...photo, boxId: "b", boxTitle: "资料" }),
      decision("5", { boxId: "a", boxTitle: "组合盒子" }),
    ]);
    expect(describeDestination("assignToBox", "分类", photo)).toBe("放入「图片」");
    expect(sections.map((group) => group.title)).toEqual([
      "放入「图片」", "放入「压缩」", "放入「图片」", "放入「组合盒子」",
    ]);
    expect(sections[0]?.items.map((item) => item.itemKey)).toEqual(["1", "2"]);
  });

  it("distinguishes new boxes from desktop and ignored items", () => {
    const base: OrganizationDecision = { itemKey: "a", ruleId: "a", ruleTitle: "文档",
      itemName: "item", action: "assignToBox", targetBoxId: null };
    const { sections } = buildPreview("id", [base, { ...base, itemKey: "b", ruleTitle: "图片" },
      { ...base, itemKey: "c", action: "keepUnassigned" }, { ...base, itemKey: "d", action: "ignore" }]);
    expect(sections.map((group) => group.title)).toEqual([
      "整理时创建「文档」", "整理时创建「图片」", "保留在桌面", "忽略，不整理",
    ]);
  });

  it("confirms a specific rule preview without replaying a failed apply", async () => {
    const { api, invoke } = setup();
    invoke.mockResolvedValueOnce({ previewId: "one", decisions: [] }).mockRejectedValueOnce(new Error("stale"));
    const { previewId } = await api.previewOrganization();
    await expect(api.applyOrganization(previewId)).rejects.toThrow("stale");
    expect(invoke).toHaveBeenCalledTimes(2);
    expect(invoke).toHaveBeenLastCalledWith("settings_workspace", {
      method: "organization.apply", params: { previewId: "one" },
    });
  });

  it("sends a revision when classifying and only the reviewed keys when applying", async () => {
    const { api, invoke } = setup();
    await api.runAiClassification(["one", "two"], 3);
    await api.setAiItemLabel("two", "Work", "initial");
    await api.applyAiWorkbench(["two"], "reviewed");
    expect(invoke.mock.calls.map((call) => call[1])).toEqual([
      { method: "ai.run", params: { itemKeys: ["one", "two"], workspaceRevision: 3 } },
      { method: "ai.label", params: { itemKey: "two", label: "Work", previewId: "initial" } },
      { method: "ai.apply", params: { itemKeys: ["two"], previewId: "reviewed" } },
    ]);
  });

  it("updates only the live message and reads the final state after completion", async () => {
    const { api, invoke } = setup();
    const state = await createMockSettingsApi().getAiWorkbench();
    const message = { ...state.messages.at(-1)!, text: "running" };
    invoke.mockResolvedValueOnce({ running: true, status: "running", message })
      .mockResolvedValueOnce({ running: false }).mockResolvedValueOnce(state);
    const running = await api.pollAiWorkbench!(state);
    expect(running.items).toBe(state.items);
    expect(running.messages.at(-1)).toEqual(message);
    expect(await api.pollAiWorkbench!(running)).toBe(state);
    expect(invoke.mock.calls.map((call) => call[1].method)).toEqual(["ai.progress", "ai.progress", "ai.state"]);
  });
});
