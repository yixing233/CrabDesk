import { describe, expect, it, vi } from "vitest";
import type { BackupEntry } from "../ipc/types";
import { acquireBackupImage } from "./backupImage";

describe("backup images", () => {
  it("shares the thumbnail with details until the last consumer closes", async () => {
    const entry = { path: "sample" } as BackupEntry;
    const load = vi.fn(async (_: string, signal: AbortSignal) => {
      signal.throwIfAborted();
      return new Blob(["PNG"]);
    });
    const card = acquireBackupImage(entry, load);
    const viewer = acquireBackupImage(entry, load);
    expect(load).toHaveBeenCalledTimes(1);
    const url = await card.ready;
    expect(await viewer.ready).toBe(url);
    card.release();
    expect(load.mock.calls[0][1].aborted).toBe(false);
    viewer.release();
    expect(load.mock.calls[0][1].aborted).toBe(true);
    await expect(fetch(url)).rejects.toThrow();
  });

  it("cancels offscreen work and invalidates an entry replaced at the same path", async () => {
    const entry = { path: "sample" } as BackupEntry;
    const load = vi.fn(async () => new Blob(["PNG"]));
    const previous = acquireBackupImage(entry, load);
    const next = acquireBackupImage({ ...entry }, load);
    previous.release();
    await expect(previous.ready).rejects.toThrow();
    expect(await next.ready).toMatch(/^blob:/);
    expect(load).toHaveBeenCalledTimes(2);
    next.release();
  });
});
