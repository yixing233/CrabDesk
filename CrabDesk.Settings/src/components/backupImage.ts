import type { BackupEntry, SettingsApi } from "../ipc/types";

type LoadPreview = NonNullable<SettingsApi["getBackupPreview"]>;
type Resource = {
  controller: AbortController;
  ready: Promise<string>;
  users: number;
  url?: string;
};

// A list refresh creates new entries, even when a backup reuses the same path.
const images = new WeakMap<BackupEntry, Resource>();

function loadImage(entry: BackupEntry, load: LoadPreview): Resource {
  const controller = new AbortController();
  const ready = load(entry.path, controller.signal).then(blob => {
    controller.signal.throwIfAborted();
    resource.url = URL.createObjectURL(blob);
    return resource.url;
  });
  const resource: Resource = { controller, ready, users: 0 };
  return resource;
}

export function acquireBackupImage(entry: BackupEntry, load: LoadPreview) {
  const resource = images.get(entry) ?? loadImage(entry, load);
  images.set(entry, resource);
  resource.users++;

  return {
    ready: resource.ready,
    release() {
      if (--resource.users > 0) return;
      images.delete(entry);
      resource.controller.abort();
      if (resource.url) URL.revokeObjectURL(resource.url);
    },
  };
}
