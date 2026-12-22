import { useState } from "react";
import { Alert, Button, Tag } from "antd";
import { IconClipboard, IconPlayerPlay, IconStethoscope } from "@tabler/icons-react";
import { SettingRow, SettingsSection } from "./SettingsControls";
import { useSettings } from "../state/SettingsProvider";
import type { StallReport, StallVerdict } from "../ipc/types";
import { OperationCancelled } from "../ipc/operations";

const VERDICTS: Record<StallVerdict, { type: "success" | "warning" | "error" | "info"; title: string }> = {
  noStall: { type: "success", title: "桌面响应正常，未检测到卡顿" },
  thirdPartyShellExtensions: {
    type: "warning",
    title: "桌面卡顿由第三方 Shell 扩展引起",
  },
  crabDeskBlocked: { type: "error", title: "CrabDesk 与 Explorer 同时阻塞" },
  inconclusive: { type: "info", title: "无法得出结论" },
};

const NOT_MEASURED = -1;

/**
 * Desktop stall diagnostics. Lives inside the About page so environment
 * reporting and "why is my desktop slow" sit in one place.
 */
export function DiagnosticsSection() {
  const { api } = useSettings();
  const [report, setReport] = useState<StallReport | null>(null);
  const [running, setRunning] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = async () => {
    if (running) {
      return;
    }

    setRunning(true);
    setError(null);
    try {
      setReport(await api.runDesktopDiagnostics());
    } catch (cause) {
      if (!(cause instanceof OperationCancelled)) setError(describe(cause));
    } finally {
      setRunning(false);
    }
  };

  const verdict = report ? VERDICTS[report.verdict] : null;

  return (
    <>
      {error ? (
        <Alert
          type="error"
          showIcon
          closable
          message={error}
          onClose={() => setError(null)}
        />
      ) : null}

      <SettingsSection title="桌面响应诊断">
        <SettingRow
          title="测量桌面线程响应"
          description="分别测量空闲、普通文件夹、桌面文件夹与 CrabDesk 表面的响应时间，用于定位卡顿来源。测量期间会短暂创建一个临时文件。"
        >
          <Button
            type="primary"
            icon={<IconPlayerPlay size={15} />}
            loading={running}
            onClick={() => void run()}
          >
            {report ? "重新测量" : "开始测量"}
          </Button>
        </SettingRow>
        <SettingRow
          title="复制测量报告"
          description={report ? "纯文本摘要，便于反馈问题" : "完成一次测量后可复制"}
        >
          <Button
            icon={<IconClipboard size={15} />}
            disabled={!report}
            onClick={() => {
              if (report) {
                void copyText(formatReport(report));
              }
            }}
          >
            复制
          </Button>
        </SettingRow>
      </SettingsSection>

      {running ? (
        <Alert
          type="info"
          showIcon
          icon={<IconStethoscope size={16} />}
          message="正在测量桌面线程响应…"
          description="会短暂创建一个临时文件用于触发 Explorer 刷新。"
        />
      ) : null}

      {report && verdict ? (
        <>
          <Alert
            type={verdict.type}
            showIcon
            message={verdict.title}
            description={report.notes.join(" ")}
          />

          <SettingsSection title="测量结果">
            <div className="metric-grid">
              <Metric label="空闲基线" value={formatMs(report.idleBaselineMs)} />
              <Metric label="普通文件夹" value={formatMs(report.ordinaryFolderMs)} />
              <Metric label="桌面文件夹" value={formatMs(report.desktopFolderMs)} />
              <Metric label="CrabDesk 表面" value={formatMs(report.crabDeskSurfaceMs)} />
            </div>
          </SettingsSection>

          <SettingsSection title="第三方 Shell 扩展">
            {report.extensions.length === 0 ? (
              <div className="list-placeholder">未读取到第三方 Shell 扩展</div>
            ) : (
              <ul className="extension-list">
                {report.extensions.map((item) => (
                  <li key={`${item.name}:${item.path}`} className="extension-item">
                    <div className="backup-item-text">
                      <div className="backup-item-title">{item.product}</div>
                      <div className="backup-item-detail">{item.path}</div>
                    </div>
                    <Tag color={item.kind === "iconOverlay" ? "blue" : "default"}>
                      {item.kind === "iconOverlay" ? "图标叠加" : "已加载模块"}
                    </Tag>
                  </li>
                ))}
              </ul>
            )}
          </SettingsSection>
        </>
      ) : null}
    </>
  );
}

function Metric({ label, value }: { label: string; value: string }) {
  return (
    <div className="metric">
      <div className="metric-label">{label}</div>
      <div className="metric-value">{value}</div>
    </div>
  );
}

function formatMs(value: number): string {
  return value === NOT_MEASURED ? "未测量" : `${value} ms`;
}

function formatReport(report: StallReport): string {
  return [
    "CrabDesk 桌面卡顿诊断",
    `采集时间: ${report.capturedAt}`,
    `结论: ${VERDICTS[report.verdict].title}`,
    `空闲基线: ${formatMs(report.idleBaselineMs)}`,
    `普通文件夹: ${formatMs(report.ordinaryFolderMs)}`,
    `桌面文件夹: ${formatMs(report.desktopFolderMs)}`,
    `CrabDesk 表面: ${formatMs(report.crabDeskSurfaceMs)}`,
    ...report.extensions.map((item) => `扩展: ${item.product} (${item.path})`),
    ...report.notes.map((note) => `说明: ${note}`),
  ].join("\n");
}

async function copyText(text: string): Promise<void> {
  if (navigator.clipboard?.writeText) {
    await navigator.clipboard.writeText(text);
  }
}

function describe(cause: unknown): string {
  if (cause && typeof cause === "object" && "message" in cause) {
    const text = (cause as { message?: unknown }).message;
    if (typeof text === "string" && text.length > 0) {
      return text;
    }
  }

  return "诊断失败，请稍后重试。";
}
