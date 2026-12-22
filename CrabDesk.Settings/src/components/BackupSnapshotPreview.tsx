import { useEffect, useRef, useState } from "react";
import type { BackupEntry } from "../ipc/types";
import { useSettings } from "../state/SettingsProvider";
import { acquireBackupImage } from "./backupImage";

/**
 * Cards and the zoom viewer share one PNG. Older captures may still need a
 * box overlay, and backups without an image use the recorded geometry.
 */
export function BackupSnapshotPreview({
  entry,
  compact = false,
  onImageError,
}: {
  entry: BackupEntry;
  compact?: boolean;
  onImageError?: (failed: boolean) => void;
}) {
  const { api } = useSettings();
  const { snapshot } = entry;
  const frame = useRef<HTMLDivElement>(null);
  const [visible, setVisible] = useState(!compact);
  const [result, setResult] = useState<{ entry: BackupEntry; url?: string }>();
  const load = snapshot.hasPreviewImage ? api.getBackupPreview : undefined;
  const image = result?.entry === entry ? result.url : undefined;
  const failed = result?.entry === entry && !result.url;
  const fallback = !load || failed;

  useEffect(() => {
    if (!compact || !load || !frame.current) return;
    const observer = new IntersectionObserver(([item]) => setVisible(item.isIntersecting),
      { rootMargin: "120px" });
    observer.observe(frame.current);
    return () => observer.disconnect();
  }, [compact, load]);

  useEffect(() => {
    if (!visible || !load) {
      setResult(undefined);
      return;
    }
    const resource = acquireBackupImage(entry, load);
    let active = true;
    resource.ready.then(
      url => { if (active) setResult({ entry, url }); },
      () => { if (active) setResult({ entry }); },
    );
    return () => {
      active = false;
      resource.release();
    };
  }, [entry, visible, load]);

  useEffect(() => {
    onImageError?.(failed);
  }, [failed, onImageError]);

  if (snapshot.previewOmitted && fallback) return <span>快照过大，已省略预览</span>;
  const width = snapshot.desktopBounds.width || 1920;
  const height = snapshot.desktopBounds.height || 1080;
  const originX = snapshot.desktopBounds.x;
  const originY = snapshot.desktopBounds.y;

  const ratio = (value: number, total: number) => `${(value / total) * 100}%`;

  return (
    <div
      ref={frame}
      className={compact ? "snap-preview is-compact" : "snap-preview"}
      style={{ aspectRatio: `${width} / ${height}` }}
      aria-hidden="true"
    >
      <div className="snap-wallpaper" />
      {visible && image && <img className="snap-image" draggable={false} alt="" src={image}
        onError={() => setResult({ entry })} />}
      {(fallback || !snapshot.previewIncludesBoxes) && snapshot.boxes.map((box, index) => (
        <div
          key={`${box.title}-${index}`}
          className={box.isCollapsed ? "snap-box is-collapsed" : "snap-box"}
          style={{
            left: ratio(box.bounds.x - originX, width),
            top: ratio(box.bounds.y - originY, height),
            width: ratio(box.bounds.width, width),
            height: ratio(
              box.isCollapsed ? Math.min(box.bounds.height, 40) : box.bounds.height,
              height,
            ),
            background: box.background,
            borderColor: box.accent,
          }}
        >
          <span className="snap-box-title">{box.title}</span>
        </div>
      ))}
      {fallback && snapshot.iconPositions.slice(0, 60).map((icon, index) => (
        <span
          key={`${icon.displayName}-${index}`}
          className="snap-icon"
          style={{
            left: ratio(icon.x - originX, width),
            top: ratio(icon.y - originY, height),
            background: iconColor(icon.displayName),
          }}
        />
      ))}
    </div>
  );
}

function iconColor(name: string): string {
  let hash = 0;
  for (let index = 0; index < name.length; index++) {
    hash = (hash * 31 + name.charCodeAt(index)) | 0;
  }

  const hue = Math.abs(hash) % 360;
  return `hsl(${hue} 46% 62%)`;
}
