import { useCallback, useEffect, useRef, useState } from "react";
import { Switch, Tag } from "antd";
import { IconKeyboard } from "@tabler/icons-react";
import { SettingsSection } from "../components/SettingsControls";
import { useSettings } from "../state/SettingsProvider";
import type { HotkeyBinding, HotkeyModifier, HotkeyStatus } from "../ipc/types";

const MODIFIER_ORDER: HotkeyModifier[] = ["control", "alt", "shift", "windows"];

const MODIFIER_LABELS: Record<HotkeyModifier, string> = {
  control: "Ctrl",
  alt: "Alt",
  shift: "Shift",
  windows: "Win",
};

const STATUS_META: Record<HotkeyStatus, { text: string; color: string } | null> = {
  disabled: null,
  registered: { text: "已注册", color: "success" },
  conflict: { text: "与其他应用冲突", color: "error" },
  failed: { text: "注册失败", color: "error" },
};

/** A–Z and F1–F12 only, matching the keys the host can register. */
const FUNCTION_KEY = /^F([1-9]|1[0-2])$/;

function keyFromEvent(event: KeyboardEvent): string | null {
  const letter = /^Key([A-Z])$/.exec(event.code);
  if (letter?.[1]) {
    return letter[1];
  }

  return FUNCTION_KEY.test(event.code) ? event.code : null;
}

function modifiersFromEvent(event: KeyboardEvent): HotkeyModifier[] {
  const modifiers: HotkeyModifier[] = [];
  if (event.ctrlKey) {
    modifiers.push("control");
  }

  if (event.altKey) {
    modifiers.push("alt");
  }

  if (event.shiftKey) {
    modifiers.push("shift");
  }

  if (event.metaKey) {
    modifiers.push("windows");
  }

  return modifiers;
}

function describeShortcut(binding: HotkeyBinding): string {
  const modifiers = MODIFIER_ORDER.filter((item) => binding.modifiers.includes(item))
    .map((item) => MODIFIER_LABELS[item]);
  return [...modifiers, binding.key].join(" + ");
}

export function HotkeysPage() {
  const { snapshot, desktop, set } = useSettings();
  if (!snapshot || !desktop) {
    return null;
  }

  const { hotkeys } = snapshot;
  const widgetCenterAvailable = hotkeys.widgetCenterAvailable;
  const update = (patch: Partial<typeof hotkeys>) => void set("hotkeys", patch);

  return (
    <div className="page">
      <SettingsSection title="全局快捷键">
        <HotkeyBlock
          title="显示桌面"
          description="隐藏所有窗口，直接查看桌面盒子"
          binding={hotkeys.showDesktop}
          status={desktop.hotkeys.showDesktop}
          onChange={(binding) => update({ showDesktop: binding })}
        />
        <HotkeyBlock
          title="立即整理"
          description="按整理规则把桌面图标归入盒子"
          binding={hotkeys.organizeDesktop}
          status={desktop.hotkeys.organizeDesktop}
          onChange={(binding) => update({ organizeDesktop: binding })}
        />
        <HotkeyBlock
          title="组件中心"
          description={
            widgetCenterAvailable
              ? "显示或收起组件中心。"
              : "先在小组件页开启组件中心；关闭功能时保留快捷键配置。"
          }
          binding={hotkeys.widgetCenter}
          status={desktop.hotkeys.widgetCenter}
          disabled={!widgetCenterAvailable}
          onChange={(binding) => update({ widgetCenter: binding })}
        />
      </SettingsSection>

      <p className="page-hint">
        点击快捷键框后直接按下组合键即可录制，Esc 取消。需要至少一个 Ctrl / Alt / Shift / Win，主键支持 A–Z 与 F1–F12。
      </p>
    </div>
  );
}

function HotkeyBlock({
  title,
  description,
  binding,
  status,
  disabled,
  onChange,
}: {
  title: string;
  description: string;
  binding: HotkeyBinding;
  status: HotkeyStatus;
  disabled?: boolean;
  onChange: (binding: HotkeyBinding) => void;
}) {
  const meta = STATUS_META[status];
  const inactive = disabled || !binding.enabled;

  return (
    <div className="hotkey-block">
      <div className="hotkey-block-text">
        <div className="setting-row-title">{title}</div>
        <div className="setting-row-description">{description}</div>
        {meta ? (
          <Tag className="hotkey-status" color={meta.color}>
            {meta.text}
          </Tag>
        ) : null}
      </div>
      <div className="hotkey-block-controls">
        <HotkeyRecorder
          binding={binding}
          disabled={inactive}
          onChange={onChange}
        />
        <Switch
          checked={binding.enabled}
          disabled={disabled}
          onChange={(enabled) => onChange({ ...binding, enabled })}
          aria-label={`启用${title}`}
        />
      </div>
    </div>
  );
}

/**
 * Captures a shortcut by recording the next key press. Recording listens on
 * the window in the capture phase so browser and app shortcuts cannot swallow
 * the combination before it is read.
 */
function HotkeyRecorder({
  binding,
  disabled,
  onChange,
}: {
  binding: HotkeyBinding;
  disabled: boolean;
  onChange: (binding: HotkeyBinding) => void;
}) {
  const [recording, setRecording] = useState(false);
  const [hint, setHint] = useState<string | null>(null);
  const buttonRef = useRef<HTMLButtonElement>(null);

  const stop = useCallback(() => {
    setRecording(false);
    setHint(null);
  }, []);

  useEffect(() => {
    if (!recording) {
      return;
    }

    const handler = (event: KeyboardEvent) => {
      event.preventDefault();
      event.stopPropagation();

      if (event.key === "Escape") {
        stop();
        return;
      }

      const key = keyFromEvent(event);
      if (key === null) {
        // Still holding a modifier, or an unsupported key: keep recording.
        if (event.key !== "Control" && event.key !== "Alt" && event.key !== "Shift" && event.key !== "Meta") {
          setHint("仅支持 A–Z 与 F1–F12");
        }

        return;
      }

      const modifiers = modifiersFromEvent(event);
      if (modifiers.length === 0) {
        setHint("请同时按住 Ctrl / Alt / Shift / Win");
        return;
      }

      onChange({ ...binding, modifiers, key });
      stop();
    };

    window.addEventListener("keydown", handler, true);
    return () => window.removeEventListener("keydown", handler, true);
  }, [binding, onChange, recording, stop]);

  useEffect(() => {
    if (recording) {
      buttonRef.current?.focus();
    }
  }, [recording]);

  const label = describeShortcut(binding);

  return (
    <div className="hotkey-recorder">
      <button
        ref={buttonRef}
        type="button"
        className={
          recording
            ? "hotkey-recorder-button is-recording"
            : disabled
              ? "hotkey-recorder-button is-muted"
              : "hotkey-recorder-button"
        }
        disabled={disabled}
        aria-label={`录制快捷键，当前 ${label}`}
        aria-pressed={recording}
        onClick={() => {
          if (recording) {
            stop();
          } else {
            setHint(null);
            setRecording(true);
          }
        }}
        onBlur={() => {
          if (recording) {
            stop();
          }
        }}
      >
        <IconKeyboard size={14} aria-hidden="true" />
        <span className="hotkey-recorder-text">
          {recording ? "请按下组合键…" : label}
        </span>
      </button>
      {recording && hint ? <span className="hotkey-recorder-hint">{hint}</span> : null}
    </div>
  );
}
