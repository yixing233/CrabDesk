type Workspace = <T>(method: string, params?: Record<string, unknown>) => Promise<T>;

export class OperationCancelled extends Error {
  constructor() { super("操作已取消。"); }
}

interface Operation<T> {
  id: string;
  stage: string;
  percentage?: number | null;
  status: "running" | "completed" | "failed" | "cancelled";
  canCancel: boolean;
  result: T;
  error?: string;
}

export function createOperations(workspace: Workspace) {
  let current: Operation<unknown> | null = null;
  let busy = false;
  const listeners = new Set<() => void>();
  function publish(value: Operation<unknown> | null) {
    current = value;
    listeners.forEach((listener) => listener());
  }

  return {
    subscribe(listener: () => void) {
      listeners.add(listener);
      return () => { listeners.delete(listener); };
    },
    getSnapshot: () => current,
    async cancel() {
      const pending = current;
      if (!pending?.canCancel) return;
      const next = await workspace<Operation<unknown>>("operation.cancel", { id: pending.id });
      if (current?.id === pending.id) publish(next);
    },
    async run<T>(method: string, params?: Record<string, unknown>) {
      if (busy) throw new Error("请等待当前操作完成。");
      busy = true;
      try {
        let task = await workspace<Operation<T> | null>(method, params);
        if (!task) return null; // File picker dismissed.
        const id = task.id;
        while (task.status === "running") {
          publish(task);
          await new Promise((resolve) => setTimeout(resolve, 250));
          task = await workspace<Operation<T>>("operation.status", { id });
          if (task.id !== id) throw new Error("操作已过期。");
        }
        if (task.status === "cancelled") throw new OperationCancelled();
        if (task.status !== "completed") throw new Error(task.error || "操作失败。");
        return task;
      } finally {
        busy = false;
        publish(null);
      }
    },
  };
}

export type OperationMonitor = Pick<ReturnType<typeof createOperations>, "subscribe" | "getSnapshot" | "cancel">;
