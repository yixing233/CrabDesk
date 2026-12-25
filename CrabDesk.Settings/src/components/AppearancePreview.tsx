import { useEffect, useRef, useState, type CSSProperties } from "react";
import {
  IconArrowUpRight, IconPencil, IconFileText, IconFolderFilled,
  IconMoon, IconNotes, IconSun, IconCircleCheck, IconCircle,
} from "@tabler/icons-react";
import type { AppearanceSettings, IconSkinSettings, SettingsApi, WidgetAppearanceSettings } from "../ipc/types";
import { useSettings } from "../state/SettingsProvider";
import logo from "../assets/crabdesk-icon.png";
import "./AppearancePreview.css";

type Mode = "desktop" | "box" | "widgets";
const names = ["记事本", "CrabDesk", "文件夹", "配置文件"];
const tint = (color: string, percent: number) => `color-mix(in srgb, ${color} ${percent}%, transparent)`;

function contrast(color: string) {
  const rgb = parseInt(color.slice(-6), 16);
  const light = (rgb >> 16) * .299 + ((rgb >> 8) & 255) * .587 + (rgb & 255) * .114;
  return light > 155 ? "#172036" : "#fff";
}

type Samples = (string | null)[];
const lastPreview = new WeakMap<SettingsApi, { key: string; images: Samples }>();

// Keep one native request in flight. A burst of slider events replaces the
// pending sample instead of queuing a bitmap render for every pointer move.
function useSamples(api: SettingsApi, skin: IconSkinSettings) {
  const key = JSON.stringify(skin);
  const [samples, setSamples] = useState<Samples | null>(() => {
    const cached = lastPreview.get(api);
    return cached?.key === key ? cached.images : api.previewIcons ? null : [];
  });
  const pending = useRef<string>();
  const refresh = useRef<() => void>();
  useEffect(() => {
    const render = api.previewIcons;
    if (!render) return;
    let disposed = false;
    let busy = false;
    let timer: number | undefined;
    const paint = async () => {
      const next = pending.current;
      if (!next || disposed) return;
      pending.current = undefined;
      const cached = lastPreview.get(api);
      if (cached?.key === next) {
        setSamples(cached.images);
        return;
      }
      busy = true;
      try {
        const images = await render(JSON.parse(next) as IconSkinSettings);
        if (!disposed) {
          lastPreview.set(api, { key: next, images });
          setSamples(images);
        }
      } catch {
        // The browser preview and an unavailable shell use the local glyphs.
        if (!disposed) setSamples([]);
      } finally {
        busy = false;
        if (!disposed && pending.current) refresh.current?.();
      }
    };
    refresh.current = () => {
      if (!busy && timer === undefined) timer = window.setTimeout(() => {
        timer = undefined;
        void paint();
      }, lastPreview.has(api) ? 60 : 0);
    };
    return () => {
      disposed = true;
      window.clearTimeout(timer);
      refresh.current = undefined;
    };
  }, [api]);
  useEffect(() => {
    pending.current = key;
    refresh.current?.();
  }, [api, key]);
  return samples;
}

function SampleIcon({ index, image, skin }: { index: number; image?: string | null; skin: IconSkinSettings }) {
  if (image) return <img className="sample-image" src={image} alt="" draggable={false} />;
  const app = index < 2;
  const fill = app ? skin.appPlate : skin.folderPlate;
  const style: CSSProperties = skin.enabled ? {
    background: skin.style === "gradient" ? `linear-gradient(145deg, #fff9, #0001), ${fill}` : fill,
    borderRadius: app ? skin.appCornerPercent + "%" : "22%",
    transform: app ? `scale(${skin.appSizePercent / 100})` : undefined,
  } : {};
  return (
    <span className="sample-glyph" style={style}>
      {index === 0 && <IconNotes color="#2389d2" fill="#e0f4ff" />}
      {index === 1 && <img src={logo} alt="" />}
      {index === 2 && <IconFolderFilled color="#ffbd47" />}
      {index === 3 && <IconFileText color="#467ab0" fill="#f2faff" />}
      {index === 0 && skin.showShortcutArrow &&
        <IconArrowUpRight className="sample-arrow" style={{ background: skin.enabled ? skin.badgeColor : "white" }} />}
    </span>
  );
}

function IconSamples({ appearance, desktop }: { appearance: AppearanceSettings; desktop: boolean }) {
  const { api } = useSettings();
  const { iconSkin, icons, desktopIconLabel: label, boxSurface } = appearance;
  const samples = useSamples(api, iconSkin);
  const list = !desktop && icons.viewMode === "list";
  const size = desktop ? 54 : Math.min(icons.iconSize, list ? 33 : 70);
  const order = !desktop && icons.sortMode === "name" ? [1, 0, 3, 2] : [0, 1, 2, 3];
  const spacing = desktop ? 104 : Math.max(size + 10, icons.horizontalSpacing);
  return (
    <div className={list ? "sample-items sample-list" : "sample-items"} style={{
      gridTemplateColumns: list ? "repeat(2, 1fr)" : `repeat(4, minmax(0, ${spacing}px))`,
      rowGap: list ? Math.min(12, (icons.verticalSpacing - 56) / 5) : 0,
      fontFamily: desktop ? (label.customEnabled ? label.fontFamily : undefined) : icons.labelFontFamily,
      fontSize: (desktop ? (label.customEnabled ? label.fontSize : 9) : icons.labelFontSize) + "pt",
    }}>
      {order.map(index => (
        <div key={index} className="sample-item" style={{
          borderRadius: icons.highlightCornerRadius,
          paddingBlock: desktop || list ? 5 : Math.max(2, Math.min(10, (icons.verticalSpacing - 56) / 4)),
          ...(desktop && index === 1 && {
            background: tint(boxSurface.selectionColor, 52),
            boxShadow: `inset 0 0 0 1px ${tint(boxSurface.selectionColor, 95)}`,
          }),
        }}>
          <div className="sample-art" style={{ width: size, height: size }}>
            {samples && <SampleIcon index={index} image={samples[index]} skin={iconSkin} />}
          </div>
          {(desktop || icons.showItemLabels) && <span className="sample-name">{names[index]}</span>}
        </div>
      ))}
    </div>
  );
}

function BoxSample({ appearance, tab }: { appearance: AppearanceSettings; tab?: string }) {
  const { boxSurface: box, titleBar: title } = appearance;
  const auto = contrast(box.background);
  const border = box.borderColor === "auto" ? auto : box.borderColor;
  const style: CSSProperties = {
    background: tint(box.background, box.backgroundOpacity),
    color: auto,
    backdropFilter: box.useAcrylic ? `blur(${box.acrylicBlurStrength / 5}px)` : undefined,
    borderRadius: box.cornerRadius,
    boxShadow: box.showBorder ? `inset 0 0 0 ${box.borderWidth}px ${tint(border, box.borderOpacity)}` : undefined,
  };
  const titleStyle: CSSProperties = {
    height: title.height, color: title.color === "auto" ? auto : title.color,
    fontFamily: title.fontFamily, fontSize: title.fontSize + "pt", fontWeight: title.bold ? 600 : 400,
  };
  const details = title.compactCollapsed && title.showCollapsedDetails;
  if (tab === "title") return (
    <div className="sample-titles">
      <div style={style}>
        <div className="sample-box-title" style={titleStyle}>常用工具</div>
      </div>
      <div style={{
        ...style,
        ...(title.compactCollapsed && {
          width: Math.max(details ? 124 : 88, (details ? 88 : 40) + 2 * title.fontSize * 4 / 3),
          borderRadius: Math.min(11, box.cornerRadius),
        }),
      }}>
        <div className="sample-box-title" style={titleStyle}>
          {details && <IconPencil size={16} />}
          办公
          {details && <small>4</small>}
        </div>
      </div>
    </div>
  );
  return (
    <div className="sample-box" style={style} data-highlight={box.hoverFeedback}>
      <div className="sample-box-title" style={titleStyle}>常用工具</div>
      <IconSamples desktop={false} appearance={appearance} />
      {tab === "interaction" && box.showBoxScrollBar && <i className="sample-scrollbar" />}
      {box.showResizeGrip && <i className="sample-grip" />}
    </div>
  );
}

function WidgetSamples({ settings, box }: {
  settings: WidgetAppearanceSettings;
  box: AppearanceSettings["boxSurface"];
}) {
  const { acrylic, cornerRadius, centerThemeMode } = settings;
  const surface = acrylic.followBoxAppearance ? box : acrylic;
  const blur = acrylic.followBoxAppearance ? box.acrylicBlurStrength : acrylic.blurStrength;
  return (
    <div className="sample-widgets">
      <div className="sample-clock" style={{
        borderRadius: cornerRadius, background: tint(surface.background, surface.backgroundOpacity),
        color: contrast(surface.background), backdropFilter: `blur(${blur / 5}px)`,
      }}>
        <span>周二 · 12 月 22 日</span>
        <strong>10:08</strong>
      </div>
      <div className="sample-tasks" data-theme={centerThemeMode} style={{ borderRadius: cornerRadius }}>
        <b>待办</b>
        <span><IconCircleCheck size={15} color="#2ab593" />整理桌面</span>
        <span><IconCircle size={15} />查看文档</span>
      </div>
    </div>
  );
}

export function AppearancePreview({ mode, tab }: { mode: Mode; tab?: string }) {
  const { snapshot } = useSettings();
  const [light, setLight] = useState(false);
  if (!snapshot) return null;
  return (
    <div className="sample-sticky">
      <div className="sample-landscape" data-mode={mode} data-light={light}>
        <div className="sample-caption">效果预览</div>
        <button className="sample-contrast" type="button" aria-label="浅色预览背景"
          title={light ? "切换至深色背景" : "切换至浅色背景"} aria-pressed={light}
          onClick={() => setLight(value => !value)}>
          {light ? <IconMoon size={16} /> : <IconSun size={16} />}
        </button>
        <div className="sample-scene" aria-hidden="true">
          {mode === "desktop" && <IconSamples desktop appearance={snapshot.appearance} />}
          {mode === "box" && <BoxSample appearance={snapshot.appearance} tab={tab} />}
          {mode === "widgets" && <WidgetSamples settings={snapshot.widgetAppearance} box={snapshot.appearance.boxSurface} />}
        </div>
      </div>
    </div>
  );
}
