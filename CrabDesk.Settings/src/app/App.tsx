import { useEffect, useMemo, useRef, useState, useSyncExternalStore } from "react";
import { Alert, Button, ConfigProvider, Spin, theme as antdTheme } from "antd";
import zhCN from "antd/locale/zh_CN";
import {
  IconApps,
  IconArchive,
  IconBox,
  IconInfoCircle,
  IconKeyboard,
  IconPalette,
  IconSettings,
  IconWand,
  type IconProps,
} from "@tabler/icons-react";
import type { ComponentType } from "react";
import { AppearancePage } from "../pages/AppearancePage";
import { AboutPage } from "../pages/AboutPage";
import { BackupPage } from "../pages/BackupPage";
import { BoxesPage } from "../pages/BoxesPage";
import { GeneralPage } from "../pages/GeneralPage";
import { HotkeysPage } from "../pages/HotkeysPage";
import { OrganizationPage } from "../pages/OrganizationPage";
import { WidgetsPage } from "../pages/WidgetsPage";
import { AiOrganizationPage } from "../pages/AiOrganizationPage";
import crabDeskIcon from "../assets/crabdesk-icon.png";
import { OverlayScrollArea } from "../components/OverlayScrollArea";
import { useSettings } from "../state/SettingsProvider";
import type { WorkspacePageProps } from "../state/useWorkspacePage";
import type { OperationMonitor } from "../ipc/operations";
import type { ThemeMode } from "../ipc/types";

interface RouteDefinition {
  id: string;
  label: string;
  icon: ComponentType<IconProps>;
  migrated: boolean;
}

const ROUTES: RouteDefinition[] = [
  { id: "general", label: "常规", icon: IconSettings, migrated: true },
  { id: "appearance", label: "外观", icon: IconPalette, migrated: true },
  { id: "widgets", label: "小组件", icon: IconApps, migrated: true },
  { id: "boxes", label: "桌面盒子", icon: IconBox, migrated: true },
  { id: "hotkeys", label: "快捷键", icon: IconKeyboard, migrated: true },
  { id: "organization", label: "整理规则", icon: IconWand, migrated: true },
  { id: "backup", label: "备份与恢复", icon: IconArchive, migrated: true },
  { id: "about", label: "关于", icon: IconInfoCircle, migrated: true },
];

const ROUTE_COMPONENTS: Record<string, (props: WorkspacePageProps) => JSX.Element | null> = {
  general: GeneralPage,
  appearance: AppearancePage,
  widgets: WidgetsPage,
  boxes: BoxesPage,
  hotkeys: HotkeysPage,
  organization: OrganizationPage,
  backup: BackupPage,
  about: AboutPage,
};

/** Pages reachable by hash but not listed in the navigation rail. */
const SECONDARY_ROUTES = new Set(["ai"]);

/** Hashes kept working for links saved before pages were merged. */
const LEGACY_HASH_ALIASES: Record<string, string> = {
  diagnostics: "about",
};

export function App() {
  const { api, snapshot, loading, error, dismissError, routes, navigation, openLegacy } = useSettings();
  const [requestedRoute, setRoute] = useState(() => readRouteFromHash() ?? "general");
  const route = routes && !routes.includes(requestedRoute) ? "general" : requestedRoute;
  const presented = useRef<number>();
  const [workspaceReady, setWorkspaceReady] = useState<number>();
  const workspaceTarget = (route === "widgets" || route === "boxes") && navigation?.page === route &&
    navigation.requestId !== workspaceReady ? navigation : undefined;
  const themeMode: ThemeMode = snapshot?.general.themeMode ?? "system";
  const isDark = useResolvedDark(themeMode);

  useEffect(() => {
    document.documentElement.dataset.theme = isDark ? "dark" : "light";
  }, [isDark]);

  useEffect(() => {
    if (!navigation) return;
    window.history.replaceState(null, "", `#${navigation.page}`);
    setRoute(navigation.page);
  }, [navigation]);

  useEffect(() => {
    if (loading || workspaceTarget || !navigation || !api.window || navigation.page !== route ||
        navigation.requestId === presented.current) return;
    // Acknowledge only once the requested page has rendered, including a
    // repeat request for the current page while the window is minimized.
    presented.current = navigation.requestId;
    void api.window.present(navigation.requestId, route).catch(() => {
      // The host handles a missing presentation acknowledgement and offers a retry.
    });
  }, [api, navigation, route, loading, workspaceTarget]);

  useEffect(() => {
    const handle = () => {
      const requested = readRouteFromHash();
      if (requested) {
        setRoute(requested);
      }
    };

    window.addEventListener("hashchange", handle);
    return () => window.removeEventListener("hashchange", handle);
  }, []);

  useEffect(() => {
    if (loading || !routes || routes.includes(requestedRoute)) return;
    window.history.replaceState(null, "", "#general");
    setRoute("general");
    if (ROUTES.some((item) => item.id === requestedRoute) || SECONDARY_ROUTES.has(requestedRoute)) {
      void openLegacy(requestedRoute);
    }
  }, [loading, routes, requestedRoute, openLegacy]);

  const Page = useMemo(() => ROUTE_COMPONENTS[route] ?? GeneralPage, [route]);

  return (
    <ConfigProvider
      locale={zhCN}
      theme={{
        algorithm: isDark ? antdTheme.darkAlgorithm : antdTheme.defaultAlgorithm,
        token: {
          colorPrimary: "#4EA1D3",
          borderRadius: 6,
          fontSize: 13,
          controlHeight: 30,
        },
      }}
    >
      <div className="app">
        <nav className="rail" aria-label="设置导航">
          <OverlayScrollArea className="rail-scroll" viewClassName="rail-view">
            <div className="rail-brand">
              <img
                className="rail-brand-mark"
                src={crabDeskIcon}
                width={26}
                height={26}
                alt=""
                aria-hidden="true"
              />
              <div>
                <div className="rail-brand-title">CrabDesk</div>
                <div className="rail-brand-subtitle">设置</div>
              </div>
            </div>
            <ul className="rail-nav">
              {ROUTES.map((item) => {
                const Icon = item.icon;
                const legacy = routes !== null && !routes.includes(item.id);
                return (
                  <li key={item.id}>
                    <button
                      type="button"
                      className={
                        item.id === route && item.migrated ? "rail-item is-active" : "rail-item"
                      }
                      disabled={loading || !item.migrated}
                      title={legacy ? "在原设置窗口中打开" : undefined}
                      aria-current={item.id === route && item.migrated ? "page" : undefined}
                      onClick={() => {
                        if (legacy) {
                          void openLegacy(item.id);
                          return;
                        }

                        setRoute(item.id);
                        window.location.hash = item.id;
                      }}
                    >
                      <Icon size={17} stroke={1.6} aria-hidden="true" />
                      <span>{item.label}</span>
                    </button>
                  </li>
                );
              })}
            </ul>
          </OverlayScrollArea>
        </nav>
        <main className="content-shell">
          {api.operations && <OperationBanner operations={api.operations} />}
          <OverlayScrollArea className="content" viewClassName="content-view" ariaLabel="设置内容">
            {error ? (
              <Alert
                className="content-alert"
                type="error"
                showIcon
                closable
                message={error}
                onClose={dismissError}
              />
            ) : null}
            {loading ? (
              <div className="content-loading">
                <Spin />
              </div>
            ) : route === "ai" ? (
              <AiOrganizationPage
                onBack={() => {
                  setRoute("organization");
                  window.location.hash = "organization";
                }}
              />
            ) : (
              <Page target={workspaceTarget} onLoaded={setWorkspaceReady} />
            )}
          </OverlayScrollArea>
        </main>
      </div>
    </ConfigProvider>
  );
}

function OperationBanner({ operations }: { operations: OperationMonitor }) {
  const task = useSyncExternalStore(operations.subscribe, operations.getSnapshot);
  const [failure, setFailure] = useState<string>();
  useEffect(() => setFailure(undefined), [task?.id]);
  if (!task || task.status !== "running") return null;
  const percent = task.percentage == null ? "" : ` ${Math.round(task.percentage)}%`;
  return (
    <Alert
      type="info"
      message={task.stage + percent}
      description={failure}
      action={task.canCancel && (
        <Button size="small" onClick={() =>
          void operations.cancel().catch(() => setFailure("取消请求失败，请重试。"))
        }>取消</Button>
      )}
    />
  );
}

function readRouteFromHash(): string | null {
  const value = window.location.hash.replace(/^#\/?/, "").trim();
  if (value.length === 0) {
    return null;
  }

  return LEGACY_HASH_ALIASES[value] ?? value;
}

function useResolvedDark(mode: ThemeMode): boolean {
  const [systemDark, setSystemDark] = useState(
    () => window.matchMedia("(prefers-color-scheme: dark)").matches,
  );

  useEffect(() => {
    const query = window.matchMedia("(prefers-color-scheme: dark)");
    const handle = (event: MediaQueryListEvent) => setSystemDark(event.matches);
    query.addEventListener("change", handle);
    return () => query.removeEventListener("change", handle);
  }, []);

  if (mode === "light") {
    return false;
  }

  if (mode === "dark") {
    return true;
  }

  return systemDark;
}
