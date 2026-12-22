import { useEffect, useState } from "react";
import { Button, Segmented, Tooltip } from "antd";
import { IconArrowBackUp } from "@tabler/icons-react";
import {
  ColorRow,
  FontRow,
  SelectRow,
  SettingsSection,
  SliderRow,
  ToggleRow,
} from "../components/SettingsControls";
import { useSettings } from "../state/SettingsProvider";
import type {
  BoxSortMode,
  BoxViewMode,
  IconSkinStyle,
  SettingsCapabilities,
  SettingsSnapshot,
} from "../ipc/types";

// Group by what the setting affects: the box itself, what lives inside it,
// and the Explorer desktop. Mixing those three surfaces is what made the old
// flat tab list hard to navigate.
type AspectTab = "box" | "content" | "desktop";

const VIEW_MODE_OPTIONS: ReadonlyArray<{ value: BoxViewMode; label: string }> = [
  { value: "grid", label: "图标" },
  { value: "list", label: "列表" },
];

const SORT_MODE_OPTIONS: ReadonlyArray<{ value: BoxSortMode; label: string }> = [
  { value: "manual", label: "手动" },
  { value: "name", label: "名称" },
  { value: "type", label: "类型" },
  { value: "modified", label: "修改时间" },
];

const ICON_SKIN_OPTIONS: ReadonlyArray<{ value: IconSkinStyle; label: string }> = [
  { value: "flat", label: "macOS 扁平" },
  { value: "gradient", label: "柔光渐变" },
];

/** Keeps the last manual color so an "自动" toggle round-trip restores it. */
function useManualColor(current: string, fallback = "#FFFFFF") {
  const isAuto = current.trim().toLowerCase() === "auto";
  const [manual, setManual] = useState(isAuto ? fallback : current);

  useEffect(() => {
    if (!isAuto && current !== manual) {
      setManual(current);
    }
  }, [current, isAuto, manual]);

  return { isAuto, manual, setManual };
}

export function AppearancePage() {
  const { snapshot, capabilities } = useSettings();
  if (!snapshot || !capabilities) {
    return null;
  }

  return <AppearanceContent snapshot={snapshot} capabilities={capabilities} />;
}

function AppearanceContent({
  snapshot,
  capabilities,
}: {
  snapshot: SettingsSnapshot;
  capabilities: SettingsCapabilities;
}) {
  const { applyLocal, commit, set, resetAppearance } = useSettings();
  const [tab, setTab] = useState<AspectTab>("box");
  const [resetting, setResetting] = useState(false);

  const { boxSurface, titleBar, icons, desktopIconLabel, iconSkin } = snapshot.appearance;
  const fonts = capabilities.fontFamilies;
  const acrylicSupported = capabilities.acrylicSupported;
  const borderColor = useManualColor(boxSurface.borderColor);
  const titleColor = useManualColor(titleBar.color);

  return (
    <div className="page page--appearance">
      <Segmented
        className="aspect-segmented"
        value={tab}
        onChange={(value) => setTab(value as AspectTab)}
        options={[
          { value: "box", label: "盒子外观" },
          { value: "content", label: "盒内内容" },
          { value: "desktop", label: "桌面图标" },
        ]}
      />

      {tab === "box" ? (
        <>
          <SettingsSection title="材质与色彩">
            <ColorRow
              title="背景颜色"
              description="盒子及“跟随盒子”组件的基础底色"
              value={boxSurface.background}
              onChange={(value) => void set("boxSurface", { background: value })}
            />
            <ColorRow
              title="选中高亮颜色"
              description="盒子内框选与选中项目时的高亮主题色"
              value={boxSurface.selectionColor}
              onChange={(value) => void set("boxSurface", { selectionColor: value })}
            />
            <SliderRow
              title="背景不透明度"
              description="0% 透出背景，100% 显示纯底色；文字与图标保持清晰"
              value={boxSurface.backgroundOpacity}
              min={0}
              max={100}
              unit="%"
              onChange={(value) => applyLocal("boxSurface", { backgroundOpacity: value })}
              onChangeComplete={(value) => void commit("boxSurface", { backgroundOpacity: value })}
            />
            <Tooltip
              title={acrylicSupported ? undefined : "需要 Windows 11 并开启系统透明效果"}
              placement="topRight"
            >
              <div>
                <ToggleRow
                  title="盒子亚克力背景"
                  description="用于盒子及“跟随盒子”的组件；组件亚克力在组件页统一调节"
                  checked={boxSurface.useAcrylic}
                  disabled={!acrylicSupported}
                  onChange={(value) => void set("boxSurface", { useAcrylic: value })}
                />
              </div>
            </Tooltip>
            <SliderRow
              title="模糊强度"
              description="从清晰透视到柔和磨砂"
              value={boxSurface.acrylicBlurStrength}
              min={0}
              max={100}
              unit="%"
              disabled={!boxSurface.useAcrylic}
              onChange={(value) => applyLocal("boxSurface", { acrylicBlurStrength: value })}
              onChangeComplete={(value) => void commit("boxSurface", { acrylicBlurStrength: value })}
            />
          </SettingsSection>

          <SettingsSection title="轮廓与形态">
            <SliderRow
              title="盒子圆角"
              description="调整盒子四个拐角的圆润弧度"
              value={boxSurface.cornerRadius}
              min={0}
              max={20}
              unit=" px"
              onChange={(value) => applyLocal("boxSurface", { cornerRadius: value })}
              onChangeComplete={(value) => void commit("boxSurface", { cornerRadius: value })}
            />
            <ToggleRow
              title="显示外边框"
              description="在盒子四周绘制精致的微轮廓描边"
              checked={boxSurface.showBorder}
              onChange={(value) => void set("boxSurface", { showBorder: value })}
            />
            <SliderRow
              title="边框粗细"
              description="描边的线条宽度，数值越大轮廓越明显"
              value={boxSurface.borderWidth}
              min={1}
              max={6}
              unit=" px"
              disabled={!boxSurface.showBorder}
              onChange={(value) => applyLocal("boxSurface", { borderWidth: value })}
              onChangeComplete={(value) => void commit("boxSurface", { borderWidth: value })}
            />
            <SliderRow
              title="边框不透明度"
              description="描边的浓淡程度，数值越低轮廓越含蓄"
              value={boxSurface.borderOpacity}
              min={0}
              max={100}
              unit="%"
              disabled={!boxSurface.showBorder}
              onChange={(value) => applyLocal("boxSurface", { borderOpacity: value })}
              onChangeComplete={(value) => void commit("boxSurface", { borderOpacity: value })}
            />
            <ToggleRow
              title="自动匹配边框颜色"
              description="根据盒子背景亮度自动推导描边颜色，深色盒子偏亮、浅色盒子偏暗"
              checked={borderColor.isAuto}
              disabled={!boxSurface.showBorder}
              onChange={(value) =>
                void set("boxSurface", { borderColor: value ? "auto" : borderColor.manual })
              }
            />
            <ColorRow
              title="自定义边框颜色"
              description="在未启用自动颜色匹配时使用的自选描边颜色"
              value={borderColor.manual}
              disabled={borderColor.isAuto || !boxSurface.showBorder}
              onChange={(value) => {
                borderColor.setManual(value);
                if (!borderColor.isAuto) {
                  void set("boxSurface", { borderColor: value });
                }
              }}
            />
            <ToggleRow
              title="鼠标悬停反馈"
              description="当鼠标划过盒子时提供微妙的亮度增强反馈"
              checked={boxSurface.hoverFeedback}
              onChange={(value) => void set("boxSurface", { hoverFeedback: value })}
            />
          </SettingsSection>

        </>
      ) : null}

      {tab === "box" ? (
        <>
          <h3 className="group-heading">标题栏</h3>
          <SettingsSection title="尺寸与排版">
            <SliderRow
              title="标题栏高度"
              description="盒子顶部标题栏的垂直占用高度"
              value={titleBar.height}
              min={32}
              max={56}
              unit=" px"
              onChange={(value) => applyLocal("titleBar", { height: value })}
              onChangeComplete={(value) => void commit("titleBar", { height: value })}
            />
            <FontRow
              title="标题字体"
              description="盒子标题文字所使用的字体系列"
              value={titleBar.fontFamily}
              fonts={fonts}
              onChange={(value) => void set("titleBar", { fontFamily: value })}
            />
            <SliderRow
              title="标题字号"
              description="标题文字在标题栏内的显示大小"
              value={titleBar.fontSize}
              min={8}
              max={20}
              step={0.5}
              unit=" px"
              onChange={(value) => applyLocal("titleBar", { fontSize: value })}
              onChangeComplete={(value) => void commit("titleBar", { fontSize: value })}
            />
            <ToggleRow
              title="加粗标题文字"
              description="以半粗体强化标题可读性"
              checked={titleBar.bold}
              onChange={(value) => void set("titleBar", { bold: value })}
            />
          </SettingsSection>

          <SettingsSection title="标题色彩">
            <ToggleRow
              title="自动匹配标题颜色"
              description="根据盒子背景亮度自动选择高对比度的黑白配色"
              checked={titleColor.isAuto}
              onChange={(value) =>
                void set("titleBar", { color: value ? "auto" : titleColor.manual })
              }
            />
            <ColorRow
              title="自定义标题颜色"
              description="在未启用自动颜色匹配时使用的自选标题颜色"
              value={titleColor.manual}
              disabled={titleColor.isAuto}
              onChange={(value) => {
                titleColor.setManual(value);
                if (!titleColor.isAuto) {
                  void set("titleBar", { color: value });
                }
              }}
            />
          </SettingsSection>

          <h3 className="group-heading">交互</h3>
          <SettingsSection title="尺寸与滚动">
            <ToggleRow
              title="允许调整盒子大小"
              description="在盒子边缘与右下角允许拖拽自由拉伸尺寸"
              checked={boxSurface.showResizeGrip}
              onChange={(value) => void set("boxSurface", { showResizeGrip: value })}
            />
            <ToggleRow
              title="超出时显示滚动条"
              description="当盒内项目超出可视区域时提供平滑滚动条"
              checked={boxSurface.showBoxScrollBar}
              onChange={(value) => void set("boxSurface", { showBoxScrollBar: value })}
            />
          </SettingsSection>
        </>
      ) : null}

      {tab === "content" ? (
        <>
          <SettingsSection title="图标规格与网格间距">
            <SliderRow
              title="图标尺寸"
              description="盒内应用与文件图标的基础渲染大小"
              value={icons.iconSize}
              min={24}
              max={96}
              unit=" px"
              onChange={(value) => applyLocal("icons", { iconSize: value })}
              onChangeComplete={(value) => void commit("icons", { iconSize: value })}
            />
            <SliderRow
              title="图标高亮圆角"
              description="统一调整桌面和盒内图标悬停、选中高亮的圆角，0 为直角"
              value={icons.highlightCornerRadius}
              min={0}
              max={20}
              unit=" px"
              onChange={(value) => applyLocal("icons", { highlightCornerRadius: value })}
              onChangeComplete={(value) => void commit("icons", { highlightCornerRadius: value })}
            />
            <SliderRow
              title="网格水平间距"
              description="同一行相邻图标单元格的横向留白间距"
              value={icons.horizontalSpacing}
              min={56}
              max={160}
              unit=" px"
              onChange={(value) => applyLocal("icons", { horizontalSpacing: value })}
              onChangeComplete={(value) => void commit("icons", { horizontalSpacing: value })}
            />
            <SliderRow
              title="网格垂直间距"
              description="上下相邻行图标单元格的纵向留白间距"
              value={icons.verticalSpacing}
              min={56}
              max={180}
              unit=" px"
              onChange={(value) => applyLocal("icons", { verticalSpacing: value })}
              onChangeComplete={(value) => void commit("icons", { verticalSpacing: value })}
            />
            <SelectRow
              title="默认视图模式"
              description="盒子内项目默认以图标网格或紧凑列表展现"
              value={icons.viewMode}
              options={VIEW_MODE_OPTIONS}
              onChange={(value) => void set("icons", { viewMode: value })}
            />
            <SelectRow
              title="项目排序规则"
              description="盒内项目的排列方式"
              value={icons.sortMode}
              options={SORT_MODE_OPTIONS}
              onChange={(value) => void set("icons", { sortMode: value })}
            />
          </SettingsSection>

          <SettingsSection title="标签">
            <ToggleRow
              title="显示项目名称"
              description="在图标下方显示文件与文件夹名称"
              checked={icons.showItemLabels}
              onChange={(value) => void set("icons", { showItemLabels: value })}
            />
            <FontRow
              title="标签字体"
              description="盒内项目名称所使用的字体系列"
              value={icons.labelFontFamily}
              fonts={fonts}
              disabled={!icons.showItemLabels}
              onChange={(value) => void set("icons", { labelFontFamily: value })}
            />
            <SliderRow
              title="标签字号"
              description="项目名称在图下方显示的大小"
              value={icons.labelFontSize}
              min={8}
              max={16}
              step={0.5}
              unit=" px"
              disabled={!icons.showItemLabels}
              onChange={(value) => applyLocal("icons", { labelFontSize: value })}
              onChangeComplete={(value) => void commit("icons", { labelFontSize: value })}
            />
          </SettingsSection>
        </>
      ) : null}

      {tab === "desktop" ? (
        <SettingsSection title="桌面图标名称">
          <ToggleRow
            title="启用自定义桌面字体"
            description="覆盖 Windows 原生桌面图标文字样式，应用自定义字体与字级"
            checked={desktopIconLabel.customEnabled}
            onChange={(value) => void set("desktopIconLabel", { customEnabled: value })}
          />
          <FontRow
            title="桌面图标字体"
            description="Windows 桌面原生图标文字所使用的字体"
            value={desktopIconLabel.fontFamily}
            fonts={fonts}
            disabled={!desktopIconLabel.customEnabled}
            onChange={(value) => void set("desktopIconLabel", { fontFamily: value })}
          />
          <SliderRow
            title="桌面图标字号"
            description="Windows 桌面原生图标文字的显示大小"
            value={desktopIconLabel.fontSize}
            min={6}
            max={20}
            step={0.5}
            unit=" px"
            disabled={!desktopIconLabel.customEnabled}
            onChange={(value) => applyLocal("desktopIconLabel", { fontSize: value })}
            onChangeComplete={(value) => void commit("desktopIconLabel", { fontSize: value })}
          />
        </SettingsSection>
      ) : null}

      {tab === "desktop" ? (
        <SettingsSection title="桌面图标外观">
          <ToggleRow
            title="启用图标套皮"
            description="为桌面与盒内图标统一添加底板和快捷方式角标"
            checked={iconSkin.enabled}
            onChange={(value) => void set("iconSkin", { enabled: value })}
          />
          <SelectRow
            title="图标风格"
            description="扁平底板或多层柔光渐变"
            value={iconSkin.style}
            options={ICON_SKIN_OPTIONS}
            disabled={!iconSkin.enabled}
            onChange={(value) => void set("iconSkin", { style: value })}
          />
          <ColorRow
            title="应用图标底板"
            value={iconSkin.appPlate}
            disabled={!iconSkin.enabled}
            onChange={(value) => void set("iconSkin", { appPlate: value })}
          />
          <ColorRow
            title="文件夹与文件底板"
            value={iconSkin.folderPlate}
            disabled={!iconSkin.enabled}
            onChange={(value) => void set("iconSkin", { folderPlate: value })}
          />
          <ToggleRow
            title="显示快捷方式箭头"
            checked={iconSkin.showShortcutArrow}
            onChange={(value) => void set("iconSkin", { showShortcutArrow: value })}
          />
          <ColorRow
            title="快捷方式角标底色"
            value={iconSkin.badgeColor}
            disabled={!(iconSkin.enabled && iconSkin.showShortcutArrow)}
            onChange={(value) => void set("iconSkin", { badgeColor: value })}
          />
        </SettingsSection>
      ) : null}

      <div className="page-actions">
        <Button
          icon={<IconArrowBackUp size={15} />}
          loading={resetting}
          onClick={() => {
            setResetting(true);
            void resetAppearance().finally(() => setResetting(false));
          }}
        >
          恢复默认外观
        </Button>
      </div>
    </div>
  );
}
