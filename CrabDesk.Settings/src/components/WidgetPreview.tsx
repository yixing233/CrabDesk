import {
  IconArrowDown, IconArrowUp, IconBluetooth, IconCheck, IconCloudFilled,
  IconDeviceDesktop, IconLanguage, IconMapPin, IconMoon, IconMusic,
  IconNotes, IconSun, IconSunFilled, IconVolume, IconWifi,
} from "@tabler/icons-react";
import type { WidgetSummary } from "../ipc/types";
import "./WidgetPreview.css";

const WEEKDAYS = ["一", "二", "三", "四", "五", "六", "日"];
const darkKinds = new Set(["clock", "weather", "performance", "network", "controlCenter", "lyrics"]);

// Use a fixed sample date so previews need no timer or live desktop data.
export function WidgetPreview({ widget, compact = false }: { widget: WidgetSummary; compact?: boolean }) {
  const { kind, colorTheme } = widget;
  const dark = colorTheme === "dark" || (colorTheme === "signature" && darkKinds.has(kind));
  return (
    <div className={`widget-preview kind-${kind}${compact ? " is-compact" : ""}`}
      data-tone={dark ? "dark" : "light"} aria-hidden="true">
      {kind === "clock" && <ClockPreview clock={widget.clock} wide={compact || widget.size === "landscape"} />}
      {kind === "calendar" && <CalendarPreview />}
      {kind === "note" && <NotePreview text={widget.text} />}
      {kind === "todo" && <TodoPreview tasks={widget.tasks} />}
      {kind === "translation" && <TranslationPreview />}
      {kind === "weather" && <WeatherPreview />}
      {kind === "performance" && <PerformancePreview />}
      {kind === "network" && <NetworkPreview widget={widget} />}
      {kind === "controlCenter" && <ControlCenterPreview />}
      {kind === "lyrics" && <LyricsPreview />}
    </div>
  );
}

function ClockPreview({ clock, wide }: { clock: WidgetSummary["clock"]; wide: boolean }) {
  return <>
    <svg className={wide ? "wp-dial" : "wp-dial is-round"} viewBox="0 0 100 100" fill="none" stroke="currentColor" strokeLinecap="round">
      <circle cx="50" cy="50" r="48" fill="var(--wp-wash)" stroke="var(--wp-line)" />
      {Array.from({ length: 12 }, (_, i) => (
        <path key={i} d="M50 7v4" opacity={i % 3 ? .4 : .9} strokeWidth="1.8" transform={`rotate(${30 * i} 50 50)`} />
      ))}
      <path d="M50 50L31 37" strokeWidth="4" />
      <path d="M50 50L76 27" strokeWidth="2.6" />
      {clock.showSeconds && <path d="M54 43L33 81" strokeWidth="1.4" stroke="var(--wp-accent)" />}
      <circle cx="50" cy="50" r="3" fill="var(--wp-accent)" stroke="none" />
    </svg>
    {wide && <div>
      <b className="wp-time">10:08</b>
      <div className="wp-muted">{clock.use24HourClock ? "" : "上午 · "}周五</div>
    </div>}
  </>;
}

function CalendarPreview() {
  return <>
    <div className="wp-heading">4 月 <span className="wp-muted">2026</span></div>
    <div className="wp-calendar">
      {WEEKDAYS.map(day => <span key={day} className="wp-muted">{day}</span>)}
      {Array.from({ length: 30 }, (_, i) =>
        <span key={i} className={i === 16 ? "is-today" : undefined}>{i + 1}</span>)}
    </div>
  </>;
}

function NotePreview({ text }: { text: string }) {
  const lines = text.split("\n").filter(line => line.trim()).slice(0, 3);
  return <>
    <div className="wp-heading"><IconNotes size={17} />便签</div>
    <div className="wp-note">
      {(lines.length ? lines : ["周末计划", "去公园散步，带上相机。"]).map((line, i) => <p key={i}>{line}</p>)}
    </div>
  </>;
}

function TodoPreview({ tasks }: { tasks: WidgetSummary["tasks"] }) {
  const items = tasks.length ? tasks : [
    { id: "a", text: "整理桌面", isCompleted: true },
    { id: "b", text: "确认会议时间", isCompleted: false },
    { id: "c", text: "晚间散步", isCompleted: false },
  ];
  return <>
    <div className="wp-heading">待办 <span className="wp-muted">{items.filter(t => !t.isCompleted).length}</span></div>
    {items.slice(0, 3).map(task =>
      <div className={task.isCompleted ? "wp-task is-done" : "wp-task"} key={task.id}>
        <i>{task.isCompleted && <IconCheck size={12} stroke={3} />}</i><span>{task.text}</span>
      </div>)}
  </>;
}

function TranslationPreview() {
  return <>
    <div className="wp-heading"><IconLanguage size={17} />简体中文 → 英语</div>
    <div className="wp-translation">今天阳光很好。<strong>It's sunny today.</strong></div>
  </>;
}

function WeatherPreview() {
  return <>
    <div className="wp-heading"><IconMapPin size={16} />北京</div>
    <div className="wp-weather">
      <strong>22°</strong>
      <span><IconSunFilled size={38} /><IconCloudFilled size={53} /></span>
    </div>
    <div className="wp-between">多云 <span>16° / 25°</span></div>
  </>;
}

function PerformancePreview() {
  return <div className="wp-metrics">
    {["CPU", "GPU", "内存", "磁盘"].map((label, i) => {
      const value = [24, 12, 57, 8][i];
      return <div key={label}><span>{label}</span><i><b style={{ width: `${value}%` }} /></i><strong>{value}%</strong></div>;
    })}
  </div>;
}

function NetworkPreview({ widget }: { widget: WidgetSummary }) {
  const mode = widget.network.displayMode;
  return <>
    <div className="wp-between wp-speeds">
      <span><IconArrowDown size={15} />2.4 MB/s</span><span><IconArrowUp size={15} />384 KB/s</span>
    </div>
    {mode === "curve" && <svg className="wp-chart" viewBox="0 0 180 42" preserveAspectRatio="none">
      <path d="M0 35L16 32 24 36 40 17 48 28 68 25 80 32 99 8 110 18 130 12 146 23 161 15 180 18" />
      <path d="M0 39L26 37 46 39 63 33 88 38 104 32 125 35 148 29 168 34 180 32" />
    </svg>}
    {mode === "details" && <div className="wp-connection">
      <div className="wp-between">以太网 <span>18 ms</span></div>
      <div className="wp-between">OneDrive <span>640 KB/s</span></div>
    </div>}
  </>;
}

function ControlCenterPreview() {
  return <>
    <div className="wp-quick">
      {[IconWifi, IconBluetooth, IconMoon, IconDeviceDesktop].map((Icon, i) => <i key={i}><Icon size={19} /></i>)}
    </div>
    <div className="wp-slider"><IconVolume size={16} /><i><b /></i></div>
    <div className="wp-slider"><IconSun size={16} /><i><b /></i></div>
  </>;
}

function LyricsPreview() {
  return <>
    <IconMusic size={18} />
    <span className="wp-muted">把未完成的事</span>
    <strong>留给明天的风</strong>
    <span className="wp-muted">慢慢变成答案</span>
  </>;
}
