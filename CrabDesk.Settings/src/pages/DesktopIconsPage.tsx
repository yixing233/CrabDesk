import { AppearancePreview } from "../components/AppearancePreview";
import { ColorRow, FontRow, SelectRow, SettingsSection, SliderRow, ToggleRow } from "../components/SettingsControls";
import { ResetAppearance } from "../components/ResetAppearance";
import type { IconSkinStyle } from "../ipc/types";
import { useSettings } from "../state/SettingsProvider";

const ICON_SKIN_OPTIONS: ReadonlyArray<{ value: IconSkinStyle; label: string }> = [
  { value: "flat", label: "macOS 扁平" },
  { value: "gradient", label: "柔光渐变" },
];

export function DesktopIconsPage() {
  const { snapshot, capabilities, applyLocal, commit, set } = useSettings();
  if (!snapshot || !capabilities) return null;
  const { iconSkin, boxSurface, icons, desktopIconLabel } = snapshot.appearance;
  const fonts = capabilities.fontFamilies;

  return (
    <div className="page">
      <AppearancePreview mode="desktop" />
      <SettingsSection title="图标样式" resetGroup="iconStyle">
        <ToggleRow
          title="启用图标底板"
          description="为桌面和盒内图标统一添加底板"
          checked={iconSkin.enabled}
          onChange={(value) => void set("iconSkin", { enabled: value })}
        />
        {iconSkin.enabled && (
          <>
            <SelectRow
              title="底板风格"
              value={iconSkin.style}
              options={ICON_SKIN_OPTIONS}
              onChange={(value) => void set("iconSkin", { style: value })}
            />
            <SliderRow
              title="应用图标缩放"
              description="只缩放应用和快捷方式，保留原有网格间距"
              value={iconSkin.appSizePercent}
              min={72}
              max={100}
              unit="%"
              onChange={(value) => applyLocal("iconSkin", { appSizePercent: value })}
              onChangeComplete={(value) => void commit("iconSkin", { appSizePercent: value })}
            />
            <SliderRow
              title="应用底板圆角"
              description="按底板边长计算，0% 为直角"
              value={iconSkin.appCornerPercent}
              min={0}
              max={32}
              unit="%"
              onChange={(value) => applyLocal("iconSkin", { appCornerPercent: value })}
              onChangeComplete={(value) => void commit("iconSkin", { appCornerPercent: value })}
            />
            <ColorRow
              title="应用底板颜色"
              value={iconSkin.appPlate}
              onPreview={(value) => applyLocal("iconSkin", { appPlate: value })}
              onChange={(value) => void set("iconSkin", { appPlate: value })}
            />
            <ColorRow
              title="文件与文件夹底板颜色"
              value={iconSkin.folderPlate}
              onPreview={(value) => applyLocal("iconSkin", { folderPlate: value })}
              onChange={(value) => void set("iconSkin", { folderPlate: value })}
            />
          </>
        )}
      </SettingsSection>

      <SettingsSection title="快捷方式箭头" resetGroup="shortcutArrow">
        <ToggleRow
          title="显示快捷方式箭头"
          checked={iconSkin.showShortcutArrow}
          onChange={(value) => void set("iconSkin", { showShortcutArrow: value })}
        />
        {iconSkin.enabled && iconSkin.showShortcutArrow && (
          <ColorRow
            title="箭头底色"
            value={iconSkin.badgeColor}
            onPreview={(value) => applyLocal("iconSkin", { badgeColor: value })}
            onChange={(value) => void set("iconSkin", { badgeColor: value })}
          />
        )}
      </SettingsSection>

      <SettingsSection title="悬停与选中" resetGroup="highlight">
        <ColorRow
          title="选中高亮颜色"
          description="框选区域和选中项目的颜色"
          value={boxSurface.selectionColor}
          onPreview={(value) => applyLocal("boxSurface", { selectionColor: value })}
          onChange={(value) => void set("boxSurface", { selectionColor: value })}
        />
        <SliderRow
          title="高亮区域圆角"
          description="调整鼠标悬停和选中时的背景形状"
          value={icons.highlightCornerRadius}
          min={0}
          max={20}
          unit=" px"
          onChange={(value) => applyLocal("icons", { highlightCornerRadius: value })}
          onChangeComplete={(value) => void commit("icons", { highlightCornerRadius: value })}
        />
      </SettingsSection>
      <p className="page-hint">以上设置由桌面与盒子共用。盒内图标尺寸和间距可在<a href="#appearance/content">盒子外观 → 内容布局</a>中调整。</p>

      <SettingsSection title="桌面图标名称" resetGroup="desktopLabels">
        <ToggleRow
          title="自定义桌面图标文字"
          description="仅影响桌面图标下方的名称，关闭后跟随系统"
          checked={desktopIconLabel.customEnabled}
          onChange={(value) => void set("desktopIconLabel", { customEnabled: value })}
        />
        {desktopIconLabel.customEnabled && (
          <>
            <FontRow
              title="字体"
              value={desktopIconLabel.fontFamily}
              fonts={fonts}
              onChange={(value) => void set("desktopIconLabel", { fontFamily: value })}
            />
            <SliderRow
              title="字号"
              value={desktopIconLabel.fontSize}
              min={6}
              max={20}
              step={0.5}
              unit=" px"
              onChange={(value) => applyLocal("desktopIconLabel", { fontSize: value })}
              onChangeComplete={(value) => void commit("desktopIconLabel", { fontSize: value })}
            />
          </>
        )}
      </SettingsSection>
      <ResetAppearance />
    </div>
  );
}
