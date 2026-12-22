import { useCallback, useEffect, useRef, useState } from "react";
import { useSettings } from "./SettingsProvider";
import type { SettingsNavigation } from "../ipc/types";

export interface WorkspacePageProps {
  target?: SettingsNavigation;
  onLoaded?: (requestId: number) => void;
}

// Keep desktop notifications, user edits and the initial page read in order.
export function useWorkspacePage(
  load: (preferredId?: string, fromHost?: boolean) => Promise<void>,
  { target, onLoaded }: WorkspacePageProps,
) {
  const { api } = useSettings();
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const queue = useRef(Promise.resolve());
  const initialized = useRef(false);
  const run = useCallback((key: string, action: () => Promise<void>) => {
    queue.current = queue.current.then(async () => {
      if (key !== "refresh") {
        setBusy(key);
        setError(null);
      }
      try {
        await action();
      } catch (cause) {
        const message = cause && typeof cause === "object" && "message" in cause ? cause.message : null;
        setError(typeof message === "string" ? message : "操作失败，请稍后重试。");
      } finally {
        setBusy(null);
      }
    });
    return queue.current;
  }, []);

  useEffect(() => {
    if (initialized.current && !target) return;
    initialized.current = true;
    void run("load", async () => {
      await load(target?.widgetId, Boolean(target));
      if (target) onLoaded?.(target.requestId);
    });
  }, [load, target, onLoaded, run]);

  useEffect(() => {
    if (!api.window) return;
    let disposed = false;
    let timer: number | undefined;
    const subscription = api.window.onWorkspaceChanged(() => {
      if (disposed || timer !== undefined) return;
      timer = window.setTimeout(() => {
        timer = undefined;
        void run("refresh", load);
      }, 150);
    });
    return () => {
      disposed = true;
      window.clearTimeout(timer);
      void subscription.then((unsubscribe) => unsubscribe());
    };
  }, [api, load, run]);

  return { run, busy, error, setError };
}
