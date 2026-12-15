import { S, EditorItem } from "./state";
import type { CatalogItem } from "../types";
import { uuid, prefabIdFromPath, escHtml, newEditorKey } from "./coords";
import { tidyCatalogNameZh } from "../displayLabels";
import { stubKindOf, STUB_KIND_BY_PREFAB_ID } from "./stubControls";
import { remapAllInstanceRefs } from "./stubRefs";
import { pushHistory } from "./historyOps";
import { draw } from "./render";
import { setStatus } from "./status";
import { setSelection } from "./selection";
import { hideContextMenu } from "./ui/overlay";
import { variantBaseId } from "./itemVariants";

function dlcOrder(id: string): number {
  const m = /^dlc(\d+)_/.exec(id ?? "");
  return m ? parseInt(m[1], 10) || 0 : 0;
}

/** 家族成员（基础版在前，其余按 DLC 序号升序）：以当前 catalog 为准，
 *  common03 条目可能被内容更新移除，缺谁少谁都能工作。 */
export function variantFamilyItems(id: string): CatalogItem[] {
  const base = variantBaseId(id);
  const members: CatalogItem[] = [];
  const baseCat = S.catalogById.get(base);
  if (baseCat) members.push(baseCat);
  for (const it of S.catalogById.values()) {
    if (it.id !== base && variantBaseId(it.id) === base) members.push(it);
  }
  members.sort((a, b) => {
    if (a.id === base) return -1;
    if (b.id === base) return 1;
    return dlcOrder(a.id) - dlcOrder(b.id) || a.id.localeCompare(b.id);
  });
  return members;
}

/** 右键菜单的「皮肤变体」区块（家族只有 1 个成员时返回空）。 */
export function itemVariantHtml(item: EditorItem): string {
  const pid = prefabIdFromPath(item.prefabAssetPath);
  if (!pid) return "";
  const fam = variantFamilyItems(pid);
  if (fam.length <= 1) return "";
  const base = variantBaseId(pid);
  const opts = fam
    .map((c) => {
      const isDefault = c.id === base;
      return `<option value="${escHtml(c.guid)}" ${c.guid === item.prefabGuid ? "selected" : ""}>${escHtml(tidyCatalogNameZh(c.nameZh, c.id))} · ${escHtml(c.id)}${isDefault ? "（默认）" : ""}</option>`;
    })
    .join("");
  return `<div class="ctx-stub"><div class="ctx-stub-title">皮肤变体（同功能换肤）</div>
    <label class="ctx-stub-row">皮肤 <select id="ctx-variant" class="ctx-input">${opts}</select></label>
    <div class="ctx-stub-row" style="font-size:11px;color:#8a909a">切换后原物品被同位置替换（参数保留），写回后生效</div></div>`;
}

export function wireItemVariant(item: EditorItem): void {
  const sel = document.getElementById("ctx-variant") as HTMLSelectElement | null;
  if (!sel) return;
  sel.addEventListener("change", () => {
    if (sel.value === item.prefabGuid) return;
    const cat = S.catalogByGuid.get(sel.value);
    if (!cat) return;
    switchItemVariant(item, cat);
  });
}

/** 切换皮肤：删旧建新（同位置/旋转/缩放），迁移兼容 stub 参数，
 *  重映射所有 instanceId 引用（开关/按钮/事件组/动画组/传送门/回收台绑定）。
 *  写回时旧场景实例不在文档中会被 RemoveUnmatchedSceneItems 删除，新实例走 CreateInstance。 */
export function switchItemVariant(item: EditorItem, cat: CatalogItem): void {
  const idx = S.items.indexOf(item);
  if (idx < 0) return;
  pushHistory();
  const oldId = item.instanceId;
  const wasSelected = S.selectedKeys.has(item._editorKey);
  const kind = stubKindOf(item);
  const newId = `new:${cat.guid}:${uuid()}`;
  const next: EditorItem = {
    instanceId: newId,
    _editorKey: newEditorKey(),
    hierarchyPath: newId,
    prefabGuid: cat.guid,
    prefabAssetPath: cat.assetPath,
    parentPath: cat.defaultParent,
    displayName: cat.id,
    localPosition: { ...item.localPosition },
    localRotationX: item.localRotationX,
    localRotationY: item.localRotationY,
    localRotationZ: item.localRotationZ,
    colliderCenter: item.colliderCenter ? { ...item.colliderCenter } : undefined,
    localScale: item.localScale ? { ...item.localScale } : undefined,
    footprint: cat.footprint,
    walkable: item.walkable,
    _wx: item._wx,
    _wz: item._wz,
    _parentWx: item._parentWx,
    _parentWz: item._parentWz,
  };
  if (item.stubKind) next.stubKind = item.stubKind;
  // 同族 stubKind 一致，参数迁移；指向旧皮肤 SO 的覆盖字段不迁移。
  // 锅具参数只在目标皮肤仍是锅具容器时迁移（否则真实 prefab 无 IngredientContainer，
  // 宿主 PseudoPrefabCookingUtensil.Setup 会 NRE）。
  if (kind === "CookingUtensil" && item.cookingUtensil && STUB_KIND_BY_PREFAB_ID[cat.id] === "CookingUtensil") {
    next.cookingUtensil = { ...item.cookingUtensil };
  } else if (kind === "CleanPlateStack" && item.cleanPlateStack) {
    next.cleanPlateStack = { plateCount: item.cleanPlateStack.plateCount };
  } else if ((kind === "PlateReturn" || kind === "GlassReturn") && item.plateReturn) {
    next.plateReturn = { ...item.plateReturn };
  }

  S.items[idx] = next;
  remapInstanceRefs(oldId, next.instanceId);
  S.paramLabels.delete(oldId);
  S.paramColors.delete(oldId);
  if (S.expandedMemberId === oldId) S.expandedMemberId = null;
  S.dirty = true;
  if (wasSelected) setSelection([next._editorKey]);
  hideContextMenu();
  draw();
  setStatus(`已切换皮肤为 ${tidyCatalogNameZh(cat.nameZh, cat.id)}（写回后生效）`);
}

/** 把所有文档级/物品级引用中的旧 instanceId 改写为新 id。
 *  统一委托 remapAllInstanceRefs（stubRefs.ts，含加热炉热源等全量引用种类）。 */
function remapInstanceRefs(oldId: string, newId: string): void {
  remapAllInstanceRefs(new Map([[oldId, newId]]));
}
