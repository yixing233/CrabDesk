import { useState } from "react";
import { Button, Modal, Popconfirm } from "antd";
import type { AppearanceGroup } from "../state/appearanceGroups";
import { IconArrowBackUp } from "@tabler/icons-react";
import { useSettings } from "../state/SettingsProvider";

export function ResetGroup({ group, title }: { group: AppearanceGroup; title: string }) {
  const { resetAppearance } = useSettings();
  const affectsAllBoxes = ["boxBackground", "titleLayout", "titleText", "boxView", "boxGrid", "boxLabels"].includes(group);
  return (
    <Popconfirm
      title={`恢复「${title}」默认值？`}
      description={affectsAllBoxes ? "将覆盖所有盒子在本组的设置，其他组保持不变。" : "只恢复本组设置。"}
      okText="恢复默认"
      cancelText="取消"
      onConfirm={() => resetAppearance(group)}
    >
      <Button type="text" size="small" className="reset-group"
        aria-label={`恢复「${title}」默认值`} icon={<IconArrowBackUp size={14} />}>
        恢复默认
      </Button>
    </Popconfirm>
  );
}

export function ResetAppearance() {
  const { resetAppearance } = useSettings();
  const [open, setOpen] = useState(false);
  const [resetting, setResetting] = useState(false);

  return (
    <div className="page-actions">
      <Button icon={<IconArrowBackUp size={15} />} onClick={() => setOpen(true)}>
        重置全部桌面外观
      </Button>
      <Modal
        title="重置全部桌面外观？"
        open={open}
        okText="全部重置"
        cancelText="取消"
        okButtonProps={{ danger: true }}
        confirmLoading={resetting}
        onCancel={() => !resetting && setOpen(false)}
        onOk={async () => {
          setResetting(true);
          try {
            await resetAppearance();
          } finally {
            setResetting(false);
            setOpen(false);
          }
        }}
      >
        将重置图标样式、界面动画、所有盒子的外观，以及小组件的圆角和亚克力设置。只想调整一组时，请使用对应标题旁的「恢复默认」。
      </Modal>
    </div>
  );
}
