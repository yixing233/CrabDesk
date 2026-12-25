import { AppearancePreview } from "../components/AppearancePreview";
import { useEffect, useState } from "react";
import { Segmented, Tooltip } from "antd";
import { boxTabFromHash } from "../app/navigation";
import { ResetAppearance } from "../components/ResetAppearance";
import {
  ColorRow,
  FontRow,
  SelectRow,
  SettingRow,
  SettingsSection,
  SliderRow,
  ToggleRow,
} from "../components/SettingsControls";
import { useSettings } from "../state/SettingsProvider";
import type {
  BoxSortMode,
  BoxViewMode,
  SettingsCapabilities,
  SettingsSnapshot,
} from "../ipc/types";

type AspectTab = "box" | "title" | "content" | "interaction";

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
  const { applyLocal, commit, set } = useSettings();
  const [tab, setTab] = useState<AspectTab>(() => boxTabFromHash(window.location.hash));

  useEffect(() => {
    const syncTab = () => setTab(boxTabFromHash(window.location.hash));
    window.addEventListener("hashchange", syncTab);
    return () => window.removeEventListener("hashchange", syncTab);
  }, []);

  const { boxSurface, titleBar, icons } = snapshot.appearance;
  const fonts = capabilities.fontFamilies;
  const acrylicSupported = capabilities.acrylicSupported;
  const borderColor = useManualColor(boxSurface.borderColor);
  const titleColor = useManualColor(titleBar.color);

  return (
    <div className="page page--appearance">
      <AppearancePreview mode="box" tab={tab} />
      <Segmented
        className="aspect-segmented"
        value={tab}
        onChange={(value) => {
          setTab(value as AspectTab);
          window.history.replaceState(null, "", value === "box" ? "#appearance" : `#appearance/${value}`);
        }}
        options={[
          { value: "box", label: "外观" },
          { value: "title", label: "标题栏" },
          { value: "content", label: "内容布局" },
          { value: "interaction", label: "交互" },
        ]}
      />

      {tab === "box" && (
        <>
          <SettingsSection title="背景与材质" resetGroup="boxBackground">
            <ColorRow
              title="背景颜色"
              description="同时用于跟随盒子外观的小组件"
              value={boxSurface.background}
              onPreview={(value) => applyLocal("boxSurface", { background: value })}
              onChange={(value) => void set("boxSurface", { background: value })}
            />
            <SliderRow
              title="背景不透明度"
              description="只调整底色，文字与图标保持清晰"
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
                  title="亚克力背景"
                  checked={boxSurface.useAcrylic}
                  disabled={!acrylicSupported}
                  onChange={(value) => void set("boxSurface", { useAcrylic: value })}
                />
              </div>
            </Tooltip>
            {boxSurface.useAcrylic && acrylicSupported && (
              <SliderRow
                title="模糊强度"
                value={boxSurface.acrylicBlurStrength}
                min={0}
                max={100}
                unit="%"
                onChange={(value) => applyLocal("boxSurface", { acrylicBlurStrength: value })}
                onChangeComplete={(value) => void commit("boxSurface", { acrylicBlurStrength: value })}
              />
            )}
          </SettingsSection>

          <SettingsSection title="圆角与边框" resetGroup="boxBorder">
            <SliderRow
              title="盒子圆角"
              value={boxSurface.cornerRadius}
              min={0}
              max={20}
              unit=" px"
              onChange={(value) => applyLocal("boxSurface", { cornerRadius: value })}
              onChangeComplete={(value) => void commit("boxSurface", { cornerRadius: value })}
            />
            <ToggleRow
              title="显示外边框"
              checked={boxSurface.showBorder}
              onChange={(value) => void set("boxSurface", { showBorder: value })}
            />
            {boxSurface.showBorder && (
              <>
                <SliderRow
                  title="边框粗细"
                  value={boxSurface.borderWidth}
                  min={1}
                  max={6}
                  unit=" px"
                  onChange={(value) => applyLocal("boxSurface", { borderWidth: value })}
                  onChangeComplete={(value) => void commit("boxSurface", { borderWidth: value })}
                />
                <SliderRow
                  title="边框不透明度"
                  value={boxSurface.borderOpacity}
                  min={0}
                  max={100}
                  unit="%"
                  onChange={(value) => applyLocal("boxSurface", { borderOpacity: value })}
                  onChangeComplete={(value) => void commit("boxSurface", { borderOpacity: value })}
                />
                <ToggleRow
                  title="自动匹配边框颜色"
                  description="根据背景明暗选择边框颜色"
                  checked={borderColor.isAuto}
                  onChange={(value) =>
                    void set("boxSurface", { borderColor: value ? "auto" : borderColor.manual })
                  }
                />
                {!borderColor.isAuto && (
                  <ColorRow
                    title="自定义边框颜色"
                    value={borderColor.manual}
                    onPreview={(value) => applyLocal("boxSurface", { borderColor: value })}
                    onChange={(value) => {
                      borderColor.setManual(value);
                      if (!borderColor.isAuto) {
                        void set("boxSurface", { borderColor: value });
                      }
                    }}
                  />
                )}
              </>
            )}
          </SettingsSection>
        </>
      )}

      {tab === "title" && (
        <>
          <SettingsSection title="标题栏与收起样式" resetGroup="titleLayout">
            <SliderRow
              title="标题栏高度"
              value={titleBar.height}
              min={32}
              max={56}
              unit=" px"
              onChange={(value) => applyLocal("titleBar", { height: value })}
              onChangeComplete={(value) => void commit("titleBar", { height: value })}
            />
            <SettingRow title="收起样式" description="应用到所有收起的盒子">
              <Segmented
                aria-label="收起样式"
                value={!titleBar.compactCollapsed ? "full" : titleBar.showCollapsedDetails ? "details" : "title"}
                options={[
                  { value: "details", label: "图标与数量" },
                  { value: "title", label: "仅标题" },
                  { value: "full", label: "保持原宽" },
                ]}
                onChange={(style) => void set("titleBar", {
                  compactCollapsed: style !== "full",
                  showCollapsedDetails: style !== "title",
                })}
              />
            </SettingRow>
          </SettingsSection>

          <SettingsSection title="标题文字" resetGroup="titleText">
            <FontRow
              title="标题字体"
              value={titleBar.fontFamily}
              fonts={fonts}
              onChange={(value) => void set("titleBar", { fontFamily: value })}
            />
            <SliderRow
              title="标题字号"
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
              checked={titleBar.bold}
              onChange={(value) => void set("titleBar", { bold: value })}
            />
            <ToggleRow
              title="自动匹配标题颜色"
              description="根据背景明暗选择黑色或白色"
              checked={titleColor.isAuto}
              onChange={(value) =>
                void set("titleBar", { color: value ? "auto" : titleColor.manual })
              }
            />
            {!titleColor.isAuto && (
              <ColorRow
                title="自定义标题颜色"
                value={titleColor.manual}
                onPreview={(value) => applyLocal("titleBar", { color: value })}
                onChange={(value) => {
                  titleColor.setManual(value);
                  if (!titleColor.isAuto) {
                    void set("titleBar", { color: value });
                  }
                }}
              />
            )}
          </SettingsSection>
        </>
      )}

      {tab === "content" && (
        <>
          <SettingsSection title="视图与排序" resetGroup="boxView">
            <SelectRow
              title="视图模式"
              description="更改后应用到所有盒子"
              value={icons.viewMode}
              options={VIEW_MODE_OPTIONS}
              onChange={(value) => void set("icons", { viewMode: value })}
            />
            <SelectRow
              title="排序方式"
              description="更改后应用到所有盒子"
              value={icons.sortMode}
              options={SORT_MODE_OPTIONS}
              onChange={(value) => void set("icons", { sortMode: value })}
            />
          </SettingsSection>

          <SettingsSection title="盒内图标与网格" resetGroup="boxGrid">
            <SliderRow
              title="盒内图标尺寸"
              description="设置盒内应用和文件的基础尺寸"
              value={icons.iconSize}
              min={24}
              max={96}
              unit=" px"
              onChange={(value) => applyLocal("icons", { iconSize: value })}
              onChangeComplete={(value) => void commit("icons", { iconSize: value })}
            />
            <SliderRow
              title="水平间距"
              value={icons.horizontalSpacing}
              min={56}
              max={160}
              unit=" px"
              onChange={(value) => applyLocal("icons", { horizontalSpacing: value })}
              onChangeComplete={(value) => void commit("icons", { horizontalSpacing: value })}
            />
            <SliderRow
              title="垂直间距"
              value={icons.verticalSpacing}
              min={56}
              max={180}
              unit=" px"
              onChange={(value) => applyLocal("icons", { verticalSpacing: value })}
              onChangeComplete={(value) => void commit("icons", { verticalSpacing: value })}
            />
          </SettingsSection>

          <SettingsSection title="项目名称" resetGroup="boxLabels">
            <ToggleRow
              title="显示项目名称"
              checked={icons.showItemLabels}
              onChange={(value) => void set("icons", { showItemLabels: value })}
            />
            {icons.showItemLabels && (
              <>
                <FontRow
                  title="名称字体"
                  value={icons.labelFontFamily}
                  fonts={fonts}
                  onChange={(value) => void set("icons", { labelFontFamily: value })}
                />
                <SliderRow
                  title="名称字号"
                  value={icons.labelFontSize}
                  min={8}
                  max={16}
                  step={0.5}
                  unit=" px"
                  onChange={(value) => applyLocal("icons", { labelFontSize: value })}
                  onChangeComplete={(value) => void commit("icons", { labelFontSize: value })}
                />
              </>
            )}
          </SettingsSection>
        </>
      )}

      {tab === "interaction" && (
        <>
          <SettingsSection title="鼠标与滚动" resetGroup="boxInteraction">
            <ToggleRow
              title="悬停时提亮盒子"
              checked={boxSurface.hoverFeedback}
              onChange={(value) => void set("boxSurface", { hoverFeedback: value })}
            />
            <ToggleRow
              title="允许拖动调整大小"
              description="拖动盒子边缘或右下角调整尺寸"
              checked={boxSurface.showResizeGrip}
              onChange={(value) => void set("boxSurface", { showResizeGrip: value })}
            />
            <ToggleRow
              title="内容超出时显示滚动条"
              checked={boxSurface.showBoxScrollBar}
              onChange={(value) => void set("boxSurface", { showBoxScrollBar: value })}
            />
          </SettingsSection>
          <SettingsSection title="操作确认" resetGroup="boxConfirmation">
            <ToggleRow
              title="删除盒子前确认"
              checked={snapshot.general.confirmDeleteBox}
              onChange={(value) => void set("general", { confirmDeleteBox: value })}
            />
          </SettingsSection>
          <p className="page-hint">盒子展开和收起动画由<a href="#general">常规设置</a>中的「界面动画」统一控制。</p>
        </>
      )}

      <ResetAppearance />
    </div>
  );
}
