import { afterEach, describe, expect, it, vi } from "vitest";
import { createSettingsApi } from "../ipc/factory";
import { createMockSettingsApi } from "../ipc/mock";
import type { SettingsSnapshot } from "../ipc/types";
import { SettingsEdits } from "./SettingsEdits";

afterEach(() => vi.unstubAllGlobals());

describe("settings edits", () => {
  async function setup() {
    const api = createMockSettingsApi();
    const report = vi.fn();
    let visible = await api.getSettings();
    const edits = new SettingsEdits(api, (value) => { visible = value; }, report);
    edits.receive(visible);
    await api.onSettingsChanged(edits.receive);
    return { api, edits, report, visible: () => visible };
  }

  it("serializes writes and coalesces unsent selections without losing sibling fields", async () => {
    const { api, edits, visible } = await setup();
    const write = vi.spyOn(api, "setIconSkin");
    const pending = edits.commit("iconSkin", { enabled: true });
    void edits.commit("iconSkin", { style: "flat" });
    void edits.commit("iconSkin", { showShortcutArrow: false });
    void edits.commit("iconSkin", { style: "gradient" });
    expect(visible().appearance.iconSkin.style).toBe("gradient");
    await pending;
    expect(write).toHaveBeenCalledTimes(2);
    expect(write).toHaveBeenLastCalledWith({ style: "gradient", showShortcutArrow: false }, 2);
    expect(visible()).toEqual(await api.getSettings());
  });

  it("keeps a slider draft while receiving a change from the legacy window", async () => {
    const { api, edits, visible } = await setup();
    edits.applyLocal("boxSurface", { backgroundOpacity: 37 });
    await api.setGeneral({ themeMode: "dark" });
    expect(visible().general.themeMode).toBe("dark");
    expect(visible().appearance.boxSurface.backgroundOpacity).toBe(37);
    await edits.commit("boxSurface", { backgroundOpacity: 37 });
    expect(visible()).toEqual(await api.getSettings());
  });

  it("rolls back a rejected write, re-reads the host and drops stale queued edits", async () => {
    const { api, edits, visible, report } = await setup();
    const read = vi.spyOn(api, "getSettings");
    const write = vi.spyOn(api, "setGeneral").mockRejectedValueOnce({ code: "revisionConflict" });
    const pending = edits.commit("general", { themeMode: "dark" });
    void edits.commit("general", { launchToTray: true });
    await pending;
    expect(read).toHaveBeenCalledTimes(1);
    expect(write).toHaveBeenCalledTimes(1);
    expect(report).toHaveBeenCalledWith({ code: "revisionConflict" });
    expect(visible()).toEqual(await api.getSettings());
  });

  it("accepts a restarted host with a lower revision", async () => {
    const { edits, visible } = await setup();
    edits.receive({ ...visible(), sessionId: "a", revision: 9 });
    edits.receive({ ...visible(), sessionId: "b", revision: 1 });
    expect(visible().revision).toBe(1);
  });

  it("removes the optimistic value when an external change beats the write response", async () => {
    const { api, edits, visible } = await setup();
    const before = visible();
    vi.spyOn(api, "setGeneral").mockResolvedValueOnce({ ...before, revision: 2 });
    const pending = edits.commit("general", { themeMode: "dark" });
    edits.receive({ ...before, revision: 3 });
    await pending;
    expect(visible().revision).toBe(3);
    expect(visible().general.themeMode).toBe(before.general.themeMode);
  });
});

describe("Tauri settings", () => {
  it("routes workspace edits to the host and keeps multiple saved widgets of one kind", async () => {
    const invoke = vi.fn(async (command: string, args: { method: string }) => {
      if (command === "settings_workspace" && args.method === "widgets.list") {
        return [{ kind: "note", id: "one" }, { kind: "note", id: "two" }];
      }
      return {};
    });
    vi.stubGlobal("__TAURI__", { core: { invoke }, event: { listen: vi.fn() } });
    const api = createSettingsApi();
    const catalog = await api.listWidgets();
    expect(catalog.filter((item) => item.instance).map((item) => item.instance?.id)).toEqual(["one", "two"]);
    await api.updateWidget("two", { title: "Second" });
    expect(invoke).toHaveBeenLastCalledWith("settings_workspace", {
      method: "widgets.update", params: { id: "two", patch: { title: "Second" } },
    });
    await api.setBoxBounds("box", { width: 420 });
    expect(invoke).toHaveBeenLastCalledWith("settings_workspace", {
      method: "boxes.setBounds", params: { id: "box", bounds: { width: 420 } },
    });
  });

  it("uses host revisions and events for all settings sections", async () => {
    const source = createMockSettingsApi();
    const hello = await source.hello();
    const snapshot = await source.getSettings();
    const { general, appearance, widgetAppearance } = snapshot;
    const host = { ...snapshot, revision: 14, sessionId: "live", general: { ...general, themeMode: "dark" }, appearance,
      widgetAppearance: { ...widgetAppearance, cornerRadius: 17 } };
    const invoke = vi.fn(async (command: string) => command === "settings_hello" ? hello : host);
    const listen = vi.fn(async (_event: string, _callback: (event: { payload: unknown }) => void) => vi.fn());
    vi.stubGlobal("__TAURI__", { core: { invoke }, event: { listen } });
    const api = createSettingsApi();
    expect(await api.hello()).toEqual(hello);
    expect(invoke).toHaveBeenCalledTimes(1);
    const changed = vi.fn<(value: SettingsSnapshot) => void>();
    await api.onSettingsChanged(changed);
    expect(listen.mock.calls[0][0]).toBe("settings://changed");
    const updated = await api.setBackup({ intervalHours: 12 }, 14);
    expect(invoke).toHaveBeenLastCalledWith("settings_set_backup", {
      patch: { intervalHours: 12 }, expectedRevision: 14,
    });
    await api.setHotkeys({ showDesktop: host.hotkeys.showDesktop }, 15);
    expect(invoke).toHaveBeenLastCalledWith("settings_set_hotkeys", {
      patch: { showDesktop: host.hotkeys.showDesktop }, expectedRevision: 15,
    });
    await api.setUpdates({ checkOnStartup: false }, 16);
    expect(invoke).toHaveBeenLastCalledWith("settings_set_updates", {
      patch: { checkOnStartup: false }, expectedRevision: 16,
    });
    expect(updated.revision).toBe(14);
    expect(updated.general.themeMode).toBe("dark");
    expect(updated.widgetAppearance.cornerRadius).toBe(17);
    listen.mock.calls[0][1]({ payload: { ...host, revision: 15, backup: { ...host.backup, intervalHours: 12 } } });
    expect(changed).toHaveBeenCalledWith(expect.objectContaining({
      revision: 15, backup: expect.objectContaining({ intervalHours: 12 }),
    }));
    await api.setIconSkin({ showShortcutArrow: false }, 15);
    expect(invoke).toHaveBeenLastCalledWith("settings_set_icon_skin", {
      patch: { showShortcutArrow: false }, expectedRevision: 15,
    });
    await api.setIconSkin({ appSizePercent: 92, appCornerPercent: 24 }, 16);
    expect(invoke).toHaveBeenLastCalledWith("settings_set_icon_skin", {
      patch: { appSizePercent: 92, appCornerPercent: 24 }, expectedRevision: 16,
    });
  });
});
