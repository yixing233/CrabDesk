import { Button } from "antd";
import { IconRefresh, IconPlayerPause, IconPlayerPlay } from "@tabler/icons-react";
import {
  SelectRow,
  SettingsSection,
  ToggleRow,
} from "../components/SettingsControls";
import { useSettings } from "../state/SettingsProvider";
import type { ThemeMode } from "../ipc/types";

const THEME_OPTIONS: ReadonlyArray<{ value: ThemeMode; label: string }> = [
  { value: "system", label: "跟随系统" },
  { value: "light", label: "浅色" },
  { value: "dark", label: "深色" },
];

export function GeneralPage() {
  const { snapshot, desktop, set, reconnectDesktop, togglePaused } = useSettings();
  if (!snapshot || !desktop) {
    return null;
  }

  const general = snapshot.general;

  return (
    <div className="page">
      <SettingsSection title="桌面连接">
        <div className="connection-row">
          <div className="connection-state">
            <span
              className={
                desktop.connected ? "status-dot is-online" : "status-dot is-offline"
              }
              aria-hidden="true"
            />
            <span className="connection-status-text">
              {desktop.connected ? "桌面已连接" : "桌面未连接"}
            </span>
            {desktop.paused ? (
              <span className="connection-status-note">接管已暂停</span>
            ) : null}
          </div>
          <div className="connection-actions">
            <Button icon={<IconRefresh size={15} />} onClick={() => void reconnectDesktop()}>
              重新连接 Explorer 桌面
            </Button>
            <Button
              icon={desktop.paused ? <IconPlayerPlay size={15} /> : <IconPlayerPause size={15} />}
              onClick={() => void togglePaused()}
            >
              {desktop.paused ? "恢复接管" : "暂停接管"}
            </Button>
          </div>
        </div>
      </SettingsSection>

      <SettingsSection title="偏好">
        <ToggleRow
          title="登录 Windows 后启动"
          checked={general.startWithWindows}
          onChange={(value) => void set("general", { startWithWindows: value })}
        />
        <ToggleRow
          title="删除盒子前确认"
          checked={general.confirmDeleteBox}
          onChange={(value) => void set("general", { confirmDeleteBox: value })}
        />
        <ToggleRow
          title="启动后仅驻留托盘"
          checked={general.launchToTray}
          onChange={(value) => void set("general", { launchToTray: value })}
        />
        <ToggleRow
          title="显示系统桌面项目"
          checked={general.showSystemItems}
          onChange={(value) => void set("general", { showSystemItems: value })}
        />
        <ToggleRow
          title="显示隐藏、系统与 Office 临时文件"
          checked={general.showHiddenFiles}
          onChange={(value) => void set("general", { showHiddenFiles: value })}
        />
        <ToggleRow
          title="桌面变化后自动刷新"
          description="图标重命名、拖入或删除后重新读取桌面内容"
          checked={general.refreshAfterRename}
          onChange={(value) => void set("general", { refreshAfterRename: value })}
        />
        <ToggleRow
          title="界面动画"
          description="盒子展开、悬停与滚动条过渡使用动画"
          checked={general.animationEnabled}
          onChange={(value) => void set("general", { animationEnabled: value })}
        />
      </SettingsSection>

      <SettingsSection title="应用外观">
        <SelectRow
          title="主题"
          description="设置窗口与托盘菜单的深浅色，桌面盒子另有独立外观设置"
          value={general.themeMode}
          options={THEME_OPTIONS}
          onChange={(value) => void set("general", { themeMode: value })}
        />
      </SettingsSection>

    </div>
  );
}
