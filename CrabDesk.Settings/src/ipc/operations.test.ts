import { describe, expect, it, vi } from "vitest";
import { createTauriSettingsApi } from "./tauri";

function setup() {
  const invoke = vi.fn();
  return { api: createTauriSettingsApi(invoke, vi.fn()), invoke };
}

describe("maintenance operations", () => {
  it("joins PNG chunks and stops reading when the viewer closes", async () => {
    const { api, invoke } = setup();
    invoke.mockResolvedValueOnce({ data: "-___", next: 3, total: 4 })
      .mockResolvedValueOnce({ data: "AA==", next: 4, total: 4 });
    const controller = new AbortController();
    const image = await api.getBackupPreview!("backup", controller.signal);
    expect([...new Uint8Array(await image.arrayBuffer())]).toEqual([251, 255, 255, 0]);
    expect(invoke).toHaveBeenLastCalledWith("settings_workspace", {
      method: "backup.preview", params: { path: "backup", offset: 3 },
    });
    controller.abort();
    await expect(api.getBackupPreview!("backup", controller.signal)).rejects.toThrow();
    expect(invoke).toHaveBeenCalledTimes(2);
  });

  it("reads every page and treats a dismissed picker as cancellation", async () => {
    const { api, invoke } = setup();
    invoke.mockResolvedValueOnce({ id: "list", entries: [1], hasMore: true })
      .mockResolvedValueOnce({ id: "list", entries: [2], hasMore: false })
      .mockResolvedValueOnce(null);
    expect(await api.getBackups()).toEqual([1, 2]);
    expect(invoke).toHaveBeenLastCalledWith("settings_workspace", {
      method: "backup.more", params: { id: "list", index: 1 },
    });
    expect(await api.importBackup()).toBe(false);
  });

  it("cancels the running task by ID without starting another one", async () => {
    const { api, invoke } = setup();
    const running = { id: "one", status: "running", canCancel: true };
    invoke.mockResolvedValueOnce(running)
      .mockResolvedValueOnce({ ...running, canCancel: false })
      .mockResolvedValueOnce({ id: "one", status: "cancelled" });
    const pending = api.restoreBackup("test");
    await Promise.resolve();
    expect(api.operations?.getSnapshot()).toEqual(running);
    await expect(api.runDesktopDiagnostics()).rejects.toThrow("请等待");
    await api.operations?.cancel();
    expect(invoke).toHaveBeenLastCalledWith("settings_workspace", {
      method: "operation.cancel", params: { id: "one" },
    });
    await expect(pending).rejects.toThrow("已取消");
    expect(api.operations?.getSnapshot()).toBeNull();
  });

  it("requires confirmation for untrusted previews and only sends the verified ID", async () => {
    const { api, invoke } = setup();
    const download = { id: "two", status: "completed", result: { confirmPreview: true, message: "ok" } };
    invoke.mockResolvedValue(download);
    expect(await api.downloadAndInstallUpdate("v2", async () => false)).toBeNull();
    expect(invoke).toHaveBeenCalledTimes(1);
    expect(invoke).toHaveBeenCalledWith("settings_workspace", {
      method: "about.download", params: { version: "v2" },
    });
    await api.downloadAndInstallUpdate("v2", async () => true);
    expect(invoke).toHaveBeenLastCalledWith("settings_workspace", {
      method: "about.install", params: { id: "two", confirmPreview: true },
    });
  });

  it("does not install after a failed verification", async () => {
    const { api, invoke } = setup();
    invoke.mockResolvedValue({ id: "three", status: "failed", error: "校验失败" });
    await expect(api.downloadAndInstallUpdate("v2", async () => true)).rejects.toThrow("校验失败");
    expect(invoke).toHaveBeenCalledTimes(1);
  });
});
