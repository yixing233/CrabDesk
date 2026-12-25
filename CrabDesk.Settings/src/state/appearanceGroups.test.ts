import { afterEach, describe, expect, it, vi } from "vitest";
import { createSettingsApi } from "../ipc/factory";
import { createMockSettingsApi } from "../ipc/mock";
import { SettingsEdits } from "./SettingsEdits";
import { appearanceGroups, groupFields, type AppearanceGroup } from "./appearanceGroups";

afterEach(() => vi.unstubAllGlobals());

describe("appearance group reset", () => {
  it("assigns each editable field to a single group", () => {
    const fields = Object.keys(appearanceGroups).flatMap(group =>
      groupFields(group as AppearanceGroup).flatMap(([section, keys]) => keys.map(key => section + "." + key)));
    expect(fields.length).toBe(new Set(fields).size);
    expect(fields).not.toContain("general.animationEnabled");
    expect(fields).not.toContain("widgetAppearance.centerEnabled");
  });

  it("queues a scoped reset behind an active write, preserving sibling edits and drafts", async () => {
    const api = createMockSettingsApi();
    let visible = await api.getSettings();
    const edits = new SettingsEdits(api, s => { visible = s; }, vi.fn());
    edits.receive(visible);
    const reset = vi.spyOn(api, "resetAppearance");
    void edits.commit("iconSkin", { enabled: true, appSizePercent: 78 });
    void edits.commit("iconSkin", { showShortcutArrow: false });
    edits.applyLocal("iconSkin", { badgeColor: "#213445", appSizePercent: 77 });
    await edits.resetAppearance("iconStyle");
    expect(reset).toHaveBeenCalledWith(3, "iconStyle");
    expect(visible.appearance.iconSkin).toMatchObject({
      enabled: false, appSizePercent: 96, showShortcutArrow: false, badgeColor: "#213445",
    });
    expect((await api.getSettings()).appearance.iconSkin.badgeColor).toBe("#FFFFFF");
  });

  it("restores a group spanning multiple sections with one revision check", async () => {
    const api = createMockSettingsApi();
    const before = await api.getSettings();
    await api.setBoxSurface({ selectionColor: "#002233", borderWidth: 5 });
    const previous = await api.setIcons({ highlightCornerRadius: 18, iconSize: 52 });
    await expect(api.resetAppearance(1, "highlight")).rejects.toMatchObject({ code: "revisionConflict" });
    const next = await api.resetAppearance(previous.revision, "highlight");
    expect(next.revision).toBe(previous.revision + 1);
    expect(next.appearance.boxSurface.selectionColor).toBe(before.appearance.boxSurface.selectionColor);
    expect(next.appearance.icons.highlightCornerRadius).toBe(before.appearance.icons.highlightCornerRadius);
    expect(next.appearance.icons.iconSize).toBe(52);
    expect(next.appearance.boxSurface.borderWidth).toBe(5);
  });

  it("uses separate Tauri commands for group resets, full resets and read-only previews", async () => {
    const invoke = vi.fn(async () => ({}));
    vi.stubGlobal("__TAURI__", { core: { invoke }, event: { listen: vi.fn() } });
    const api = createSettingsApi();
    await api.resetAppearance(8, "titleText");
    expect(invoke).toHaveBeenLastCalledWith("settings_reset_appearance_group",
      { patch: { group: "titleText" }, expectedRevision: 8 });
    await api.resetAppearance(9);
    expect(invoke).toHaveBeenLastCalledWith("settings_reset_appearance", { expectedRevision: 9 });
    const { appearance } = await createMockSettingsApi().getSettings();
    await api.previewIcons?.(appearance.iconSkin);
    expect(invoke).toHaveBeenLastCalledWith("settings_workspace",
      { method: "boxes.previewIcons", params: appearance.iconSkin });
  });
});
