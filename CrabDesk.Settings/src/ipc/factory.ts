import { createMockSettingsApi } from "./mock";
import { createTauriSettingsApi } from "./tauri";
import type { SettingsApi } from "./types";

type TauriGlobals = {
  core: { invoke: (command: string, args?: Record<string, unknown>) => Promise<unknown> };
  event: {
    listen: (
      event: string,
      handler: (event: { payload: unknown }) => void,
    ) => Promise<() => void>;
  };
};

function getTauri(): TauriGlobals | null {
  const candidate = (globalThis as { __TAURI__?: TauriGlobals }).__TAURI__;
  if (!candidate?.core?.invoke || !candidate.event?.listen) {
    return null;
  }

  return candidate;
}

/**
 * Uses the real host pipe inside Tauri and an in-memory stand-in in a plain
 * browser, so `npm run dev` renders the same pages without the desktop app.
 */
export function createSettingsApi(): SettingsApi {
  const tauri = getTauri();
  if (!tauri) {
    return createMockSettingsApi();
  }

  return createTauriSettingsApi(
    <T>(command: string, args?: Record<string, unknown>) =>
      tauri.core.invoke(command, args) as Promise<T>,
    <T>(event: string, handler: (payload: T) => void) =>
      tauri.event.listen(event, (incoming) => handler(incoming.payload as T)),
  );
}
