import type { SettingsApi, SettingsSnapshot } from "../ipc/types";
import { mergeSection, shouldApplySnapshot, type Section, type SectionPatch } from "./sections";

type Edit = { section: Section; patch: SectionPatch<Section> };
type Operation = Edit | "reset";

/** Keep slider drafts and queued edits visible until the host acknowledges them. */
export class SettingsEdits {
  private confirmed: SettingsSnapshot | null = null;
  private readonly drafts = new Map<Section, SectionPatch<Section>>();
  private readonly queue: Operation[] = [];
  private running?: Promise<void>;

  constructor(
    private readonly api: SettingsApi,
    private readonly render: (snapshot: SettingsSnapshot) => void,
    private readonly report: (error: unknown) => void,
  ) {}

  receive = (incoming: SettingsSnapshot) => {
    if (!shouldApplySnapshot(this.confirmed, incoming)) return;
    if (this.confirmed && this.confirmed.sessionId !== incoming.sessionId) {
      this.queue.length = 0;
      this.drafts.clear();
    }
    this.confirmed = incoming;
    this.refresh();
  };

  private refresh() {
    if (!this.confirmed) return;
    let next = this.confirmed;
    for (const edit of this.queue) {
      if (edit !== "reset") next = mergeSection(next, edit.section, edit.patch);
    }
    for (const [section, patch] of this.drafts) {
      next = mergeSection(next, section, patch);
    }
    this.render(next);
  }

  applyLocal = <K extends Section>(section: K, patch: SectionPatch<K>) => {
    this.drafts.set(section, { ...this.drafts.get(section), ...patch });
    this.refresh();
  };

  commit = <K extends Section>(section: K, patch: SectionPatch<K>) => {
    const draft = this.drafts.get(section);
    if (draft) {
      for (const key of Object.keys(patch)) Reflect.deleteProperty(draft, key);
      if (Object.keys(draft).length === 0) this.drafts.delete(section);
    }

    // The first entry is already in flight. Only combine unsent changes.
    const tail = this.queue.at(-1);
    if (this.queue.length > 1 && tail && tail !== "reset" && tail.section === section
        && section !== "desktopIconLabel") {
      tail.patch = { ...tail.patch, ...patch };
    } else {
      this.queue.push({ section, patch });
    }
    this.refresh();
    return this.start();
  };

  resetAppearance = () => {
    this.queue.push("reset");
    return this.start();
  };

  private start() {
    this.running ??= this.flush();
    return this.running;
  }

  private async flush() {
    while (this.queue.length) {
      const edit = this.queue[0];
      const revision = this.confirmed?.revision;
      try {
        const response = edit === "reset"
          ? await this.api.resetAppearance(revision)
          : await sendPatch(this.api, edit.section, edit.patch, revision);
        if (this.queue[0] !== edit) continue;
        this.queue.shift();
        if (shouldApplySnapshot(this.confirmed, response)) this.receive(response);
        else this.refresh();
        this.report(null);
      } catch (error) {
        if (this.queue[0] !== edit) continue;
        this.queue.length = 0;
        this.refresh();
        this.report(error);
        try {
          this.receive(await this.api.getSettings());
        } catch {
          // Keep the last confirmed state and the original failure message.
        }
      }
    }
    this.running = undefined;
  }
}

function sendPatch<K extends Section>(
  api: SettingsApi,
  section: K,
  patch: SectionPatch<K>,
  expectedRevision?: number,
): Promise<SettingsSnapshot> {
  switch (section) {
    case "general":
      return api.setGeneral(patch as SectionPatch<"general">, expectedRevision);
    case "boxSurface":
      return api.setBoxSurface(patch as SectionPatch<"boxSurface">, expectedRevision);
    case "titleBar":
      return api.setTitleBar(patch as SectionPatch<"titleBar">, expectedRevision);
    case "icons":
      return api.setIcons(patch as SectionPatch<"icons">, expectedRevision);
    case "desktopIconLabel":
      return api.setDesktopIconLabel(patch as SectionPatch<"desktopIconLabel">, expectedRevision);
    case "iconSkin":
      return api.setIconSkin(patch as SectionPatch<"iconSkin">, expectedRevision);
    case "hotkeys":
      return api.setHotkeys(patch as SectionPatch<"hotkeys">, expectedRevision);
    case "backup":
      return api.setBackup(patch as SectionPatch<"backup">, expectedRevision);
    case "updates":
      return api.setUpdates(patch as SectionPatch<"updates">, expectedRevision);
    case "widgetAppearance":
      return api.setWidgetAppearance(patch as SectionPatch<"widgetAppearance">, expectedRevision);
    default:
      return Promise.reject(new Error(`未知设置分区：${String(section)}`));
  }
}
