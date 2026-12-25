import { useCallback, useEffect, useMemo, useState } from "react";
import { Alert, Button, Input, Modal, Select, Spin, Switch, Tag, Tooltip } from "antd";
import {
  IconBox,
  IconFolders,
  IconFolderSymlink,
  IconPlus,
  IconRefresh,
  IconTrash,
} from "@tabler/icons-react";
import {
  SettingRow,
  SettingsSection,
  UnitNumberField,
} from "../components/SettingsControls";
import { useSettings } from "../state/SettingsProvider";
import { useWorkspacePage, type WorkspacePageProps } from "../state/useWorkspacePage";
import type { BoxBounds, BoxSortMode, BoxSummary, BoxViewMode } from "../ipc/types";

const VIEW_MODE_OPTIONS: ReadonlyArray<{ value: BoxViewMode; label: string }> = [
  { value: "grid", label: "图标网格" },
  { value: "list", label: "紧凑列表" },
];

const SORT_MODE_OPTIONS: ReadonlyArray<{ value: BoxSortMode; label: string }> = [
  { value: "manual", label: "手动" },
  { value: "name", label: "名称" },
  { value: "type", label: "类型" },
  { value: "modified", label: "修改时间" },
];

export function BoxesPage(props: WorkspacePageProps) {
  const { snapshot, api } = useSettings();
  const [boxes, setBoxes] = useState<BoxSummary[] | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [titleDraft, setTitleDraft] = useState<string | null>(null);
  const [boundsDraft, setBoundsDraft] = useState<Partial<BoxBounds>>({});
  const [creating, setCreating] = useState(false);
  const [newTitle, setNewTitle] = useState("新盒子");
  const [pendingDelete, setPendingDelete] = useState<BoxSummary | null>(null);

  const selected = useMemo(
    () => boxes?.find((box) => box.id === selectedId) ?? null,
    [boxes, selectedId],
  );
  const showMonitors = boxes?.some(box => box.monitorId !== boxes[0].monitorId);

  const load = useCallback(async (preferredId?: string) => {
    const items = await api.listBoxes();
    setBoxes(items);
    setSelectedId((current) => {
      const wanted = preferredId ?? current;
      return items.some((box) => box.id === wanted) ? wanted : (items[0]?.id ?? null);
    });
  }, [api]);
  const { busy, run, error, setError } = useWorkspacePage(load, props);

  // A desktop refresh must not overwrite the field currently being edited.
  useEffect(() => {
    setTitleDraft(null);
    setBoundsDraft({});
  }, [selectedId]);

  const replaceBox = (box: BoxSummary) => {
    setBoxes((current) => current?.map((item) => (item.id === box.id ? box : item)) ?? null);
  };

  const commitTitle = () => {
    const next = titleDraft?.trim();
    setTitleDraft(null);
    if (!selected || !next || next === selected.title) return;
    void run("rename", async () => replaceBox(await api.renameBox(selected.id, next)));
  };

  const commitBounds = () => {
    if (!selected) return;
    const next = { ...selected.bounds, ...boundsDraft };
    setBoundsDraft({});
    if (sameBounds(next, selected.bounds)) return;
    void run("bounds", async () => replaceBox(await api.setBoxBounds(selected.id, boundsDraft)));
  };

  if (!snapshot) {
    return null;
  }

  return (
    <div className="page page--wide">
      {error ? (
        <Alert type="error" showIcon closable message={error} onClose={() => setError(null)} />
      ) : null}

      <div className="box-toolbar">
        <div className="box-toolbar-actions">
          <Button
            type="primary"
            icon={<IconPlus size={15} />}
            onClick={() => {
              setNewTitle("新盒子");
              setCreating(true);
            }}
          >
            创建盒子
          </Button>
          <Button
            icon={<IconFolderSymlink size={15} />}
            loading={busy === "mapped"}
            onClick={() =>
              void run("mapped", async () => {
                const path = await api.pickFolder();
                if (!path) {
                  return;
                }

                const box = await api.createMappedBox(path);
                await load(box.id);
              })
            }
          >
            映射文件夹
          </Button>
          <Tooltip title={selected ? undefined : "先选择一个盒子"}>
            <Button
              danger
              icon={<IconTrash size={15} />}
              disabled={!selected}
              onClick={() => {
                if (!selected) {
                  return;
                }

                if (snapshot.general.confirmDeleteBox) {
                  setPendingDelete(selected);
                  return;
                }

                void run("delete", async () => {
                  await api.deleteBox(selected.id);
                  await load();
                });
              }}
            >
              删除
            </Button>
          </Tooltip>
        </div>
        <Button icon={<IconRefresh size={15} />} onClick={() => void run("load", load)}>
          刷新
        </Button>
      </div>

      <div className="boxes-layout">
        <div className="box-list-panel">
          {boxes === null ? (
            <div className="list-placeholder">
              <Spin />
            </div>
          ) : boxes.length === 0 ? (
            <div className="list-placeholder">还没有盒子</div>
          ) : (
            <>
              <div className="box-list-header">
                <span>盒子名称</span>
                <span>项目数</span>
              </div>
              <ul className="box-list" aria-label="桌面盒子">
                {boxes.map((box) => (
                  <li key={box.id}>
                    <button
                      type="button"
                      className={box.id === selectedId ? "box-list-item is-active" : "box-list-item"}
                      onClick={() => setSelectedId(box.id)}
                      aria-current={box.id === selectedId ? "true" : undefined}
                    >
                      <span className="box-list-title" title={box.title}>{box.title}</span>
                      {box.isMappedFolder && <span className="box-list-kind" title={box.mappedFolderPath ?? undefined}>映射</span>}
                      {showMonitors && (
                        <span className="box-list-monitor" title={box.monitorId}>
                          {box.monitorLabel ?? box.monitorId}
                        </span>
                      )}
                      <span className="box-list-count" aria-label={box.itemCount == null ? "项目数未知" : `${box.itemCount} 个项目`}>
                        {box.itemCount ?? "—"}
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
            </>
          )}
        </div>

        <div className="box-detail-panel">
          {selected ? (
            <>
              <SettingsSection title="基本信息">
                <SettingRow title="名称" description="同时用于桌面盒子标题栏">
                  <Input
                    className="control-input"
                    value={titleDraft ?? selected.title}
                    maxLength={60}
                    onChange={(event) => setTitleDraft(event.target.value)}
                    onBlur={commitTitle}
                    onPressEnter={(event) => event.currentTarget.blur()}
                    aria-label="盒子名称"
                  />
                </SettingRow>
                <SettingRow title="类型" description="映射盒子跟随磁盘文件夹内容">
                  <Tag color={selected.isMappedFolder ? "blue" : "default"} icon={
                    selected.isMappedFolder ? <IconFolderSymlink size={12} /> : <IconFolders size={12} />
                  }>
                    {selected.isMappedFolder ? "映射文件夹" : "普通盒子"}
                  </Tag>
                </SettingRow>
                <SettingRow title="所在显示器">
                  <span title={selected.monitorId}>{selected.monitorLabel ?? selected.monitorId}</span>
                </SettingRow>
                <SettingRow title="位置" description="相对所在显示器工作区左上角的 DIP 坐标">
                  <div className="inline-fields">
                    <UnitNumberField
                      label="X"
                      value={boundsDraft.x ?? selected.bounds.x}
                      onChange={(value) =>
                        setBoundsDraft((current) => ({ ...current, x: value }))
                      }
                      onBlur={commitBounds}
                      ariaLabel="盒子位置 X"
                    />
                    <UnitNumberField
                      label="Y"
                      value={boundsDraft.y ?? selected.bounds.y}
                      onChange={(value) =>
                        setBoundsDraft((current) => ({ ...current, y: value }))
                      }
                      onBlur={commitBounds}
                      ariaLabel="盒子位置 Y"
                    />
                  </div>
                </SettingRow>
                <SettingRow title="尺寸" description="盒子在桌面上的宽高">
                  <div className="inline-fields">
                    <UnitNumberField
                      label="宽"
                      min={1}
                      value={boundsDraft.width ?? selected.bounds.width}
                      onChange={(value) =>
                        setBoundsDraft((current) => ({ ...current, width: value }))
                      }
                      onBlur={commitBounds}
                      ariaLabel="盒子宽度"
                    />
                    <UnitNumberField
                      label="高"
                      min={1}
                      value={boundsDraft.height ?? selected.bounds.height}
                      onChange={(value) =>
                        setBoundsDraft((current) => ({ ...current, height: value }))
                      }
                      onBlur={commitBounds}
                      ariaLabel="盒子高度"
                    />
                  </div>
                </SettingRow>
                <SettingRow title="视图模式" description="盒内项目以图标网格或紧凑列表展现">
                  <Select<BoxViewMode>
                    className="control-select"
                    value={selected.viewMode}
                    options={VIEW_MODE_OPTIONS as { value: BoxViewMode; label: string }[]}
                    onChange={(mode) =>
                      void run("view", async () =>
                        replaceBox(await api.setBoxViewMode(selected.id, mode)),
                      )
                    }
                    aria-label="盒子视图模式"
                  />
                </SettingRow>
                <SettingRow title="排序规则" description="盒内项目的排列方式">
                  <Select<BoxSortMode>
                    className="control-select"
                    value={selected.sortMode}
                    options={SORT_MODE_OPTIONS as { value: BoxSortMode; label: string }[]}
                    onChange={(mode) =>
                      void run("sort", async () =>
                        replaceBox(await api.setBoxSortMode(selected.id, mode)),
                      )
                    }
                    aria-label="盒子排序规则"
                  />
                </SettingRow>
              </SettingsSection>

              {selected.isMappedFolder ? (
                <SettingsSection title="映射文件夹">
                  <SettingRow title="文件夹路径" description={<span className="selectable">{selected.mappedFolderPath ?? "未设置"}</span>}>
                    <Button
                      icon={<IconFolders size={15} />}
                      loading={busy === "remap"}
                      onClick={() =>
                        void run("remap", async () => {
                          const path = await api.pickFolder();
                          if (path) {
                            replaceBox(await api.updateMappedFolder(selected.id, path));
                          }
                        })
                      }
                    >
                      更改文件夹
                    </Button>
                  </SettingRow>
                  <SettingRow title="类型标签" description="按图片、文档、压缩包等类型分页">
                    <Switch
                      checked={selected.mappedFolderCategoryTabs}
                      onChange={(checked) =>
                        void run("tabs", async () =>
                          replaceBox(
                            await api.setMappedCategoryTabs(selected.id, checked),
                          ),
                        )
                      }
                      aria-label="映射文件夹类型标签"
                    />
                  </SettingRow>
                  <SettingRow title="只读" description="禁止在盒内拖入、删除或重命名文件">
                    <Switch
                      checked={selected.mappedFolderReadOnly}
                      onChange={(checked) =>
                        void run("readonly", async () =>
                          replaceBox(await api.setMappedReadOnly(selected.id, checked)),
                        )
                      }
                      aria-label="映射文件夹只读"
                    />
                  </SettingRow>
                </SettingsSection>
              ) : null}
            </>
          ) : (
            <div className="box-detail-empty">
              <IconBox size={28} stroke={1.2} />
              <span>创建或选择一个盒子查看详情</span>
            </div>
          )}
        </div>
      </div>

      <Modal
        open={creating}
        title="创建盒子"
        okText="创建"
        cancelText="取消"
        confirmLoading={busy === "create"}
        okButtonProps={{ disabled: !newTitle.trim() }}
        onCancel={() => setCreating(false)}
        onOk={() =>
          void run("create", async () => {
            const box = await api.createBox(newTitle);
            setCreating(false);
            await load(box.id);
          })
        }
      >
        <Input
          value={newTitle}
          maxLength={60}
          onChange={(event) => setNewTitle(event.target.value)}
          placeholder="盒子名称"
          aria-label="新盒子名称"
        />
      </Modal>

      <Modal
        open={pendingDelete !== null}
        title="删除盒子"
        okText="删除"
        okButtonProps={{ danger: true }}
        cancelText="取消"
        confirmLoading={busy === "delete"}
        onCancel={() => setPendingDelete(null)}
        onOk={() =>
          void run("delete", async () => {
            const target = pendingDelete;
            setPendingDelete(null);
            if (target) {
              await api.deleteBox(target.id);
              await load();
            }
          })
        }
      >
        <p className="modal-text">
          删除“{pendingDelete?.title}”？盒子内的文件不会被删除，只会取消逻辑分组。
        </p>
      </Modal>
    </div>
  );
}

function sameBounds(left: BoxBounds, right: BoxBounds): boolean {
  return (
    left.x === right.x && left.y === right.y && left.width === right.width && left.height === right.height
  );
}
