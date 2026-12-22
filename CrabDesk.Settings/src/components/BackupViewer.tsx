import { useEffect, useRef, useState } from "react";
import { Button } from "antd";
import { IconMinus, IconPlus } from "@tabler/icons-react";
import type { BackupEntry } from "../ipc/types";
import { BackupSnapshotPreview } from "./BackupSnapshotPreview";

const fit = { scale: 1, x: 0, y: 0 };

export function zoomAt(view: typeof fit, width: number, height: number, target: number, x: number, y: number) {
  const scale = Math.min(8, Math.max(1, target));
  const clamp = (size: number, origin: number, pointer: number) =>
    Math.max(size * (1 - scale), Math.min(0, pointer - (pointer - origin) * scale / view.scale));
  return { scale, x: clamp(width, view.x, x), y: clamp(height, view.y, y) };
}

export function BackupViewer({ entry }: { entry: BackupEntry }) {
  const [failed, setFailed] = useState(false);
  const [view, setView] = useState(fit);
  const frame = useRef<HTMLDivElement>(null);
  const drag = useRef<{ x: number; y: number }>();

  useEffect(() => {
    const element = frame.current!;
    const wheel = (event: WheelEvent) => {
      if (!event.deltaY) return;
      event.preventDefault();
      event.stopPropagation();
      const rect = element.getBoundingClientRect();
      setView(v => zoomAt(v, rect.width, rect.height, v.scale * (event.deltaY < 0 ? 1.2 : 1 / 1.2),
        event.clientX - rect.left, event.clientY - rect.top));
    };
    element.addEventListener("wheel", wheel, { passive: false });
    const resize = new ResizeObserver(() => setView(v =>
      zoomAt(v, element.clientWidth, element.clientHeight, v.scale, 0, 0)));
    resize.observe(element);
    return () => {
      element.removeEventListener("wheel", wheel);
      resize.disconnect();
    };
  }, []);

  function zoom(scale: number) {
    const { width, height } = frame.current!.getBoundingClientRect();
    setView(v => zoomAt(v, width, height, scale, width / 2, height / 2));
  }

  return (
    <div className="backup-viewer">
      <div ref={frame} className="backup-viewport" data-zoomed={view.scale > 1}
        onDoubleClick={() => zoom(view.scale > 1 ? 1 : 2)}
        onPointerDown={event => {
          if (event.button !== 0 || view.scale === 1) return;
          event.currentTarget.setPointerCapture(event.pointerId);
          drag.current = { x: event.clientX - view.x, y: event.clientY - view.y };
        }}
        onLostPointerCapture={() => { drag.current = undefined; }}
        onPointerMove={event => {
          if (!drag.current || !event.currentTarget.hasPointerCapture(event.pointerId)) return;
          const { clientWidth, clientHeight } = event.currentTarget;
          const moved = { ...view, x: event.clientX - drag.current.x, y: event.clientY - drag.current.y };
          setView(zoomAt(moved, clientWidth, clientHeight, view.scale, 0, 0));
        }}>
        <div style={{ transformOrigin: "top left", transform: `translate(${view.x}px, ${view.y}px) scale(${view.scale})` }}>
          <BackupSnapshotPreview entry={entry} onImageError={setFailed} />
        </div>
      </div>
      <div className="backup-zoom">
        <Button size="small" aria-label="缩小快照" disabled={view.scale <= 1}
          icon={<IconMinus size={14} />} onClick={() => zoom(view.scale / 1.25)} />
        <Button size="small" type="text" title="恢复原始大小" onClick={() => setView(fit)}>
          {Math.round(view.scale * 100)}%
        </Button>
        <Button size="small" aria-label="放大快照" disabled={view.scale >= 8}
          icon={<IconPlus size={14} />} onClick={() => zoom(view.scale * 1.25)} />
      </div>
      {failed && <span role="status">无法加载桌面图片，已切换到布局预览。</span>}
    </div>
  );
}
