import { describe, expect, it } from "vitest";
import { zoomAt } from "./BackupViewer";

describe("backup viewer", () => {
  it("keeps the desktop point under the pointer fixed while zooming", () => {
    const view = zoomAt({ scale: 1, x: 0, y: 0 }, 500, 300, 2, 180, 70);
    expect(view).toEqual({ scale: 2, x: -180, y: -70 });
    expect(zoomAt(view, 500, 300, 3, 180, 70)).toEqual({ scale: 3, x: -360, y: -140 });
  });

  it("clamps a pan to the image edges and resets to fit", () => {
    const view = zoomAt({ scale: 8, x: -6000, y: 10 }, 500, 300, 10, 0, 0);
    expect(view).toEqual({ scale: 8, x: -3500, y: 0 });
    expect(zoomAt(view, 500, 300, .5, 0, 0)).toEqual({ scale: 1, x: 0, y: 0 });
  });
});
