import { ColorPicker, InputNumber, Select, Slider, Switch } from "antd";
import type { ReactNode } from "react";
import { ResetGroup } from "./ResetAppearance";
import type { AppearanceGroup } from "../state/appearanceGroups";

export function SettingsSection({
  title,
  resetGroup,
  children,
}: {
  title?: string;
  resetGroup?: AppearanceGroup;
  children: ReactNode;
}) {
  return (
    <section className="settings-section">
      {title && resetGroup ? (
        <div className="settings-section-heading">
          <h2 className="settings-section-title">{title}</h2>
          <ResetGroup group={resetGroup} title={title} />
        </div>
      ) : title ? <h2 className="settings-section-title">{title}</h2> : null}
      <div className="settings-card">{children}</div>
    </section>
  );
}

export function SettingRow({
  title,
  description,
  disabled,
  children,
}: {
  title: ReactNode;
  description?: ReactNode;
  disabled?: boolean;
  children?: ReactNode;
}) {
  return (
    <div className={disabled ? "setting-row is-disabled" : "setting-row"}>
      <div className="setting-row-text">
        <div className="setting-row-title">{title}</div>
        {description ? <div className="setting-row-description">{description}</div> : null}
      </div>
      {children === undefined ? null : <div className="setting-row-control">{children}</div>}
    </div>
  );
}

export function ToggleRow(props: {
  title: string;
  description?: string;
  checked: boolean;
  disabled?: boolean;
  onChange: (value: boolean) => void;
}) {
  const { title, description, checked, disabled, onChange } = props;
  return (
    <SettingRow title={title} description={description} disabled={disabled}>
      <Switch
        checked={checked}
        disabled={disabled}
        onChange={onChange}
        aria-label={title}
      />
    </SettingRow>
  );
}

export function SelectRow<T extends string>(props: {
  title: string;
  description?: string;
  value: T;
  options: ReadonlyArray<{ value: T; label: string }>;
  disabled?: boolean;
  onChange: (value: T) => void;
}) {
  const { title, description, value, options, disabled, onChange } = props;
  return (
    <SettingRow title={title} description={description} disabled={disabled}>
      <Select<T>
        className="control-select"
        value={value}
        disabled={disabled}
        options={options as { value: T; label: string }[]}
        onChange={onChange}
        aria-label={title}
      />
    </SettingRow>
  );
}

export function SliderRow(props: {
  title: string;
  description?: string;
  value: number;
  min: number;
  max: number;
  step?: number;
  unit?: string;
  disabled?: boolean;
  decimals?: number;
  onChange: (value: number) => void;
  onChangeComplete: (value: number) => void;
}) {
  const {
    title,
    description,
    value,
    min,
    max,
    step = 1,
    unit = "",
    disabled,
    decimals,
    onChange,
    onChangeComplete,
  } = props;
  const digits = decimals ?? (Number.isInteger(step) ? 0 : 1);

  return (
    <SettingRow title={title} description={description} disabled={disabled}>
      <div className="slider-row">
        <Slider
          className="slider-row-input"
          min={min}
          max={max}
          step={step}
          value={value}
          disabled={disabled}
          tooltip={{ open: false }}
          onChange={onChange}
          onChangeComplete={onChangeComplete}
          aria-label={title}
        />
        <span className="slider-row-value">
          {value.toFixed(digits)}
          {unit}
        </span>
      </div>
    </SettingRow>
  );
}

export function ColorRow(props: {
  title: string;
  description?: string;
  value: string;
  disabled?: boolean;
  onChange: (value: string) => void;
  onPreview?: (value: string) => void;
}) {
  const { title, description, value, disabled, onChange } = props;
  return (
    <SettingRow title={title} description={description} disabled={disabled}>
      <ColorPicker
        value={value}
        disabled={disabled}
        disabledAlpha
        showText
        format="hex"
        onChange={props.onPreview ? color => props.onPreview?.(color.toHexString().toUpperCase()) : undefined}
        onChangeComplete={(color) => onChange(color.toHexString().toUpperCase())}
        aria-label={title}
      />
    </SettingRow>
  );
}

export function FontRow(props: {
  title: string;
  description?: string;
  value: string;
  fonts: string[];
  disabled?: boolean;
  onChange: (value: string) => void;
}) {
  const { title, description, value, fonts, disabled, onChange } = props;
  return (
    <SettingRow title={title} description={description} disabled={disabled}>
      <Select<string>
        className="control-select font-select"
        value={value}
        disabled={disabled}
        showSearch
        optionFilterProp="label"
        popupMatchSelectWidth={280}
        options={fonts.map((font) => ({ value: font, label: font }))}
        onChange={onChange}
        aria-label={title}
      />
    </SettingRow>
  );
}

export function PageSectionSkeleton() {
  return (
    <div className="page">
      <div className="skeleton-block" />
      <div className="skeleton-block skeleton-block--tall" />
      <div className="skeleton-block" />
    </div>
  );
}

/**
 * Number field with a flat label cell baked into the same box, so the label and
 * the input never render as two stacked rounded rectangles.
 */
export function UnitNumberField(props: {
  label: string;
  side?: "before" | "after";
  value: number;
  min?: number;
  max?: number;
  step?: number;
  disabled?: boolean;
  width?: number;
  ariaLabel: string;
  onChange: (value: number) => void;
  onBlur?: () => void;
}) {
  const {
    label,
    side = "before",
    value,
    min,
    max,
    step,
    disabled,
    width,
    ariaLabel,
    onChange,
    onBlur,
  } = props;
  const suffix = side === "after";
  const labelNode = (
    <span className="unit-field-label" aria-hidden="true">
      {label}
    </span>
  );

  return (
    <div
      className={[
        "unit-field",
        suffix ? "is-suffix" : "",
        disabled ? "is-disabled" : "",
      ]
        .filter(Boolean)
        .join(" ")}
      style={width === undefined ? undefined : { width }}
    >
      {suffix ? null : labelNode}
      <InputNumber
        className="unit-field-input"
        variant="borderless"
        controls={false}
        value={value}
        min={min}
        max={max}
        step={step}
        disabled={disabled}
        onChange={(next) => {
          if (typeof next === "number") {
            onChange(next);
          }
        }}
        onBlur={onBlur}
        aria-label={ariaLabel}
      />
      {suffix ? labelNode : null}
    </div>
  );
}
