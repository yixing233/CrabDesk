import { describe, expect, it } from "vitest";
import { boxTabFromHash, isWorkspaceRoute, navigationGroups, routeFromHash, settingsRoutes } from "./navigation";

describe("settings navigation", () => {
  it("exposes each primary page once and keeps the AI editor nested", () => {
    const ids = navigationGroups.flatMap(group => group.items.map(item => item.id));
    expect(ids).toEqual([
      "general", "hotkeys", "desktop-icons", "appearance", "widgets",
      "boxes", "organization", "file-shelf", "backup", "about",
    ]);
    expect(settingsRoutes).toEqual([...ids, "ai"]);
    for (const id of settingsRoutes) expect(routeFromHash("#/" + id)).toBe(id);
  });

  it("preserves the box appearance link and legacy bookmarks", () => {
    expect(routeFromHash("#appearance")).toBe("appearance");
    expect(routeFromHash("#diagnostics")).toBe("about");
    expect(routeFromHash("#smart-organization")).toBe("organization");
    expect(routeFromHash("#unknown")).toBe("general");
  });

  it("waits for the shelf inventory before acknowledging navigation", () => {
    expect(settingsRoutes.filter(isWorkspaceRoute)).toEqual(["widgets", "boxes", "file-shelf"]);
  });

  it("opens the requested box tab without adding a host route", () => {
    for (const tab of ["content", "title", "interaction"]) {
      expect(routeFromHash("#appearance/" + tab)).toBe("appearance");
      expect(boxTabFromHash("#appearance/" + tab)).toBe(tab);
    }
    expect(boxTabFromHash("#appearance")).toBe("box");
    expect(routeFromHash("#appearance/unknown")).toBe("general");
  });
});
