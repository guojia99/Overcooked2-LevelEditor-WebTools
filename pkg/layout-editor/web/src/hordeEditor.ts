import { fetchLevelDetail } from "./api";
import { mountLevelModeEditor } from "./levelModeEditor";
import { closeModal, openModal } from "./modals";
import { cancelBtnHtml } from "./ui/views/button";
import type { LevelDetail } from "./types";

export async function openHordeEditorDialog(
  detail: LevelDetail, setName: string, onSaved?: () => void
): Promise<void> {
  if (detail.gameMode !== "Horde") throw new Error("当前关卡不是 Horde 模式，请先在关卡配置中切换模式。");
  let host: HTMLElement | undefined;
  const root = openModal("Horde 编辑器", '<div data-horde-editor></div>', cancelBtnHtml("关闭"), {
    panelClass: "wide horde-editor-modal", closeOnBackdrop: false,
    beforeClose: () => {
      if (host?.dataset.saving === "1") return false;
      return host?.dataset.dirty !== "1" || confirm("Horde 配置有未保存修改，关闭并放弃这些修改？");
    },
  });
  root.querySelector(".modal-title")!.textContent = `Horde 编辑器 · ${detail.levelNameZH || detail.levelName}`;
  root.querySelector("[data-cancel]")!.addEventListener("click", closeModal);
  host = root.querySelector<HTMLElement>("[data-horde-editor]")!;
  await mountLevelModeEditor(host, setName, detail.levelInfoAssetPath, detail, async () => {
    const latest = await fetchLevelDetail(detail.levelInfoAssetPath);
    host!.dataset.dirty = "0";
    closeModal();
    await openHordeEditorDialog(latest, setName, onSaved);
  }, { standaloneHorde: true, onSaved });
}
