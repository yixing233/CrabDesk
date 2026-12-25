import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { createSettingsApi } from "../ipc/factory";
import type {
  DesktopStatus,
  HelloResult,
  SettingsApi,
  SettingsCapabilities,
  SettingsNavigation,
  SettingsSnapshot,
} from "../ipc/types";
import { SettingsEdits } from "./SettingsEdits";
import type { Section, SectionPatch } from "./sections";

interface SettingsContextValue {
  api: SettingsApi;
  snapshot: SettingsSnapshot | null;
  desktop: DesktopStatus | null;
  capabilities: SettingsCapabilities | null;
  routes: readonly string[] | null;
  navigation: SettingsNavigation | null;
  openLegacy: (page: string) => Promise<void>;
  loading: boolean;
  error: string | null;
  /** Local-only edit, used for live slider feedback before commit. */
  applyLocal: <K extends Section>(section: K, patch: SectionPatch<K>) => void;
  /** Sends an already-applied patch and reconciles with the host snapshot. */
  commit: <K extends Section>(section: K, patch: SectionPatch<K>) => Promise<void>;
  /** Applies locally and commits in one step, for toggles and selects. */
  set: <K extends Section>(section: K, patch: SectionPatch<K>) => Promise<void>;
  resetAppearance: SettingsEdits["resetAppearance"];
  reconnectDesktop: () => Promise<void>;
  togglePaused: () => Promise<void>;
  dismissError: () => void;
}

const SettingsContext = createContext<SettingsContextValue | null>(null);

export function SettingsProvider({ children }: { children: ReactNode }) {
  const api = useMemo(() => createSettingsApi(), []);
  const [snapshot, setSnapshot] = useState<SettingsSnapshot | null>(null);
  const [desktop, setDesktop] = useState<DesktopStatus | null>(null);
  const [hello, setHello] = useState<HelloResult | null>(null);
  const [navigation, setNavigation] = useState<SettingsNavigation | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const edits = useMemo(
    () => new SettingsEdits(api, setSnapshot, (cause) => setError(cause ? describe(cause) : null)),
    [api],
  );
  const { applyLocal, commit, resetAppearance } = edits;

  useEffect(() => {
    let cancelled = false;
    const subscriptions: Array<() => void> = [];
    const dispose = () => subscriptions.splice(0).forEach((unsubscribe) => unsubscribe());

    void (async () => {
      try {
        const handshake = await api.hello();
        if (cancelled) return;
        if (api.window) {
          subscriptions.push(await api.window.onNavigate((target) => {
            if (!cancelled && handshake.routes.includes(target.page)) setNavigation(target);
          }));
          if (cancelled) return;
        }
        subscriptions.push(await api.onSettingsChanged((incoming) => {
          if (!cancelled) edits.receive(incoming);
        }));
        if (cancelled) return;
        let receivedStatus = false;
        subscriptions.push(await api.onDesktopChanged((status) => {
          receivedStatus = true;
          if (!cancelled) setDesktop(status);
        }));
        if (cancelled) return;
        const [initial, status] = await Promise.all([api.getSettings(), api.getDesktopStatus()]);
        if (cancelled) return;

        setHello(handshake);
        edits.receive(initial);
        if (!receivedStatus) setDesktop(status);
        await api.window?.ready(handshake.protocolVersion);
      } catch (cause) {
        dispose();
        if (!cancelled) setError(describe(cause));
      } finally {
        if (cancelled) dispose();
        else setLoading(false);
      }
    })();

    return () => {
      cancelled = true;
      dispose();
    };
  }, [api, edits]);

  const openLegacy = useCallback(async (page: string) => {
    try {
      await api.window?.openLegacy(page);
    } catch (cause) {
      setError(describe(cause));
    }
  }, [api]);

  const reconnectDesktop = useCallback(async () => {
    try {
      setDesktop(await api.reconnectDesktop());
    } catch (cause) {
      setError(describe(cause));
    }
  }, [api]);

  const togglePaused = useCallback(async () => {
    if (!desktop) {
      return;
    }

    try {
      setDesktop(await api.setPaused(!desktop.paused));
    } catch (cause) {
      setError(describe(cause));
    }
  }, [api, desktop]);

  const value = useMemo<SettingsContextValue>(
    () => ({
      api,
      snapshot,
      desktop,
      capabilities: hello?.capabilities ?? null,
      routes: api.window ? hello?.routes ?? [] : null,
      navigation,
      openLegacy,
      loading,
      error,
      applyLocal,
      commit,
      set: commit,
      resetAppearance,
      reconnectDesktop,
      togglePaused,
      dismissError: () => setError(null),
    }),
    [
      api,
      snapshot,
      desktop,
      hello,
      navigation,
      openLegacy,
      loading,
      error,
      applyLocal,
      commit,
      resetAppearance,
      reconnectDesktop,
      togglePaused,
    ],
  );

  return <SettingsContext.Provider value={value}>{children}</SettingsContext.Provider>;
}

export function useSettings(): SettingsContextValue {
  const value = useContext(SettingsContext);
  if (!value) {
    throw new Error("useSettings 必须在 SettingsProvider 内使用。");
  }

  return value;
}

function describe(cause: unknown): string {
  if (cause && typeof cause === "object" && "message" in cause) {
    const message = (cause as { message?: unknown }).message;
    if (typeof message === "string" && message.length > 0) {
      return message;
    }
  }

  return "设置操作失败，请稍后重试。";
}
