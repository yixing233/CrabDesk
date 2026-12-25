import { useCallback, useState } from "react";
import { Alert, Button, Spin } from "antd";
import { SelectRow, SettingsSection, ToggleRow } from "../components/SettingsControls";
import type { WidgetSummary, WidgetUpdatePatch } from "../ipc/types";
import { useSettings } from "../state/SettingsProvider";
import { useWorkspacePage, type WorkspacePageProps } from "../state/useWorkspacePage";

export function FileShelfPage(props: WorkspacePageProps) {
  const { api } = useSettings();
  // Undefined while loading. A missing instance is created only on first enable.
  const [shelf, setShelf] = useState<WidgetSummary | null>();
  const load = useCallback(async () => {
    const items = await api.listWidgets();
    setShelf(items.find(item => item.kind === "fileShelf")?.instance ?? null);
  }, [api]);
  const { busy, run, error } = useWorkspacePage(load, props);
  const update = (fileShelf: NonNullable<WidgetUpdatePatch["fileShelf"]>) =>
    void run("save", async () => {
      if (shelf) {
        setShelf(await api.updateWidget(shelf.id, { fileShelf }));
      } else if (fileShelf.floatingEnabled) {
        setShelf(await api.addWidget("fileShelf"));
      }
    });

  const settings = shelf?.fileShelf;
  return (
    <div className="page">
      {error && (
        <Alert type="error" showIcon message={error}
          action={<Button size="small" onClick={() => void run("load", load)}>重新加载</Button>} />
      )}
      {shelf === undefined ? (
        !error && <div className="list-placeholder"><Spin /></div>
      ) : (
        <>
          <SettingsSection title="文件中转站">
            <ToggleRow
              title="显示全局悬浮窗"
              description={settings?.itemCount
                ? `已暂存 ${settings.itemCount} 个文件，关闭悬浮窗会保留列表`
                : "将文件拖入悬浮窗暂存，关闭悬浮窗会保留列表"}
              checked={settings?.floatingEnabled ?? false}
              disabled={!!busy}
              onChange={floatingEnabled => update({ floatingEnabled })}
            />
            {settings?.floatingEnabled && (
              <ToggleRow
                title="贴边自动收起"
                description="将悬浮窗拖到屏幕边缘，移开鼠标后自动收起"
                checked={settings.autoHide}
                disabled={!!busy}
                onChange={autoHide => update({ autoHide })}
              />
            )}
          </SettingsSection>
          {settings?.floatingEnabled && (
            <SettingsSection title="文件收集">
              <SelectRow
                title="新文件的收集方式"
                description={settings.mode === "reference"
                  ? "引用原文件。移动或删除原文件后，引用可能失效。"
                  : "保留独立副本，会占用额外磁盘空间。"}
                value={settings.mode}
                options={[
                  { value: "reference", label: "引用原文件" },
                  { value: "copy", label: "复制到中转站" },
                ]}
                disabled={!!busy}
                onChange={mode => update({ mode })}
              />
            </SettingsSection>
          )}
        </>
      )}
    </div>
  );
}
