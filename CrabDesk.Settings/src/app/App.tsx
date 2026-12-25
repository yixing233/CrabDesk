import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore } from "react";
import { Alert, Button, ConfigProvider, Spin, theme as antdTheme } from "antd";
import zhCN from "antd/locale/zh_CN";
import {
  IconApps,
  IconArchive,
  IconBox,
  IconDeviceDesktop,
  IconFiles,
  IconInfoCircle,
  IconKeyboard,
  IconPalette,
  IconSettings,
  IconWand,
  type IconProps,
} from "@tabler/icons-react";
import type { ComponentType } from "react";
import { navigationGroups, routeFromHash, settingsRoutes, isWorkspaceRoute, type NavigationId } from "./navigation";
import { FileShelfPage } from "../pages/FileShelfPage";
import { DesktopIconsPage } from "../pages/DesktopIconsPage";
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

const pages: Record<NavigationId, {
  icon: ComponentType<IconProps>;
  component: ComponentType<WorkspacePageProps>;
}> = {
  general: { icon: IconSettings, component: GeneralPage },
  hotkeys: { icon: IconKeyboard, component: HotkeysPage },
  "desktop-icons": { icon: IconDeviceDesktop, component: DesktopIconsPage },
  appearance: { icon: IconPalette, component: AppearancePage },
  widgets: { icon: IconApps, component: WidgetsPage },
  boxes: { icon: IconBox, component: BoxesPage },
  organization: { icon: IconWand, component: OrganizationPage },
  "file-shelf": { icon: IconFiles, component: FileShelfPage },
  backup: { icon: IconArchive, component: BackupPage },
  about: { icon: IconInfoCircle, component: AboutPage },
};

function useRailSelection(activeId: string, motion: boolean) {
  const item = useRef<HTMLButtonElement>(null);
  const highlight = useRef<HTMLDivElement>(null);

  useLayoutEffect(() => {
    const target = item.current;
    const marker = highlight.current;
    if (!target || !marker) return;

    // Both elements share the scrolling view as their offset parent.
    // Only route changes slide. Layout changes snap to the resized row.
    const align = (animate: boolean) => {
      const transform = `translateY(${target.offsetTop}px)`;
      const height = `${target.offsetHeight}px`;
      if (marker.style.transform === transform && marker.style.height === height) return;
      marker.dataset.slide = String(animate && !!marker.style.transform);
      marker.style.height = height;
      marker.style.transform = transform;
    };
    align(motion);
    const observer = new ResizeObserver(() => align(false));
    observer.observe(target);
    if (marker.parentElement) observer.observe(marker.parentElement);
    return () => observer.disconnect();
  }, [activeId, motion]);

  return { item, highlight };
}

export function App() {
  const { api, snapshot, loading, error, dismissError, routes, navigation, openLegacy } = useSettings();
  const [requestedRoute, setRoute] = useState(() => routeFromHash(window.location.hash));
  const route = routes && !routes.includes(requestedRoute) ? "general" : requestedRoute;
  const presented = useRef<number>();
  const [workspaceReady, setWorkspaceReady] = useState<number>();
  const workspaceTarget = isWorkspaceRoute(route) && navigation?.page === route &&
    navigation.requestId !== workspaceReady ? navigation : undefined;
  const themeMode: ThemeMode = snapshot?.general.themeMode ?? "system";
  const isDark = useResolvedDark(themeMode);
  const activeId = route === "ai" ? "organization" : route;
  const rail = useRailSelection(activeId, !loading && !!snapshot?.general.animationEnabled);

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
    const handle = () => setRoute(routeFromHash(window.location.hash));

    window.addEventListener("hashchange", handle);
    return () => window.removeEventListener("hashchange", handle);
  }, []);

  useEffect(() => {
    if (loading || !routes || routes.includes(requestedRoute)) return;
    window.history.replaceState(null, "", "#general");
    setRoute("general");
    if (settingsRoutes.includes(requestedRoute)) {
      void openLegacy(requestedRoute);
    }
  }, [loading, routes, requestedRoute, openLegacy]);

  const Page = pages[route as NavigationId]?.component ?? GeneralPage;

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
            <div ref={rail.highlight} className="rail-selection" aria-hidden="true" />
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
            {navigationGroups.map(group => (
              <div key={group.title} className="rail-group">
                <h2 className="rail-heading">{group.title}</h2>
                <ul className="rail-nav" aria-label={group.title}>
                  {group.items.map(({ id, label }) => {
                    const Icon = pages[id].icon;
                    const active = activeId === id;
                    const legacy = routes !== null && !routes.includes(id);
                    return (
                      <li key={id}>
                        <button
                          ref={active ? rail.item : undefined}
                          type="button"
                          className={active ? "rail-item is-active" : "rail-item"}
                          disabled={loading}
                          title={legacy ? "在原设置窗口中打开" : undefined}
                          aria-current={active ? "page" : undefined}
                          onClick={() => {
                            if (legacy) {
                              void openLegacy(id);
                              return;
                            }
                            setRoute(id);
                            window.location.hash = id;
                          }}
                        >
                          <Icon size={17} stroke={1.6} aria-hidden="true" />
                          <span>{label}</span>
                        </button>
                      </li>
                    );
                  })}
                </ul>
              </div>
            ))}
          </OverlayScrollArea>
        </nav>
        <main className="content-shell">
          {api.operations && <OperationBanner operations={api.operations} />}
          <OverlayScrollArea key={route} className="content" viewClassName="content-view" ariaLabel="设置内容">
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
