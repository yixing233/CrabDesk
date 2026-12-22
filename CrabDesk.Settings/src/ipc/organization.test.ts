import { describe, expect, it, vi } from "vitest";
import { createTauriSettingsApi } from "./tauri";
import { createMockSettingsApi } from "./mock";

function setup() {
  const invoke = vi.fn();
  return { api: createTauriSettingsApi(invoke, vi.fn()), invoke };
}

describe("organization commands", () => {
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
