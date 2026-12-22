import { S } from "./state";
import { catalogItemById } from "./catalog";
import { prefabIdFromPath } from "./coords";
import { CONDIMENT_MACHINE_IDS, DRINK_MACHINE_IDS, SODA_MACHINE_IDS } from "../../../scripts/lib/ingredient-audit.mjs";

export const DRINK_BUTTON = "p_dlc08_button_drinks";
export const CONDIMENT_BUTTON = "p_dlc08_button_condiments";

function buttonForTarget(id: string): string {
  if (CONDIMENT_MACHINE_IDS.includes(id)) return CONDIMENT_BUTTON;
  if (DRINK_MACHINE_IDS.includes(id) || SODA_MACHINE_IDS.includes(id)) return DRINK_BUTTON;
  return "Switch";
}

/** 颜色只能表示一台机器的输出。载入、接线和断线在原操作内一并更新，不另记撤销。 */
export function syncMachineButtons(): void {
  const targets = new Map<string, string>();
  const shared = new Set<string>();
  const controlled = new Set<string>();
  const indirect = new Set<string>();
  for (const { switchId, targetId } of S.switchLinks) {
    if (targets.has(switchId)) indirect.add(switchId);
    targets.set(switchId, targetId);
    if (controlled.has(targetId)) shared.add(targetId);
    controlled.add(targetId);
  }
  for (const l of S.buttonLinks) {
    indirect.add(l.sourceId);
    for (const id of l.sharedSourceIds ?? []) indirect.add(id);
  }
  for (const l of S.buttonEvents) if (l.groups.some(g => g.events.length)) indirect.add(l.sourceId);
  for (const l of S.coaxialLinks) {
    for (const id of l.sourceIds) indirect.add(id);
    for (const id of l.targetIds) shared.add(id);
  }
  for (const l of S.randomTriggers) {
    for (const id of l.sourceIds ?? []) indirect.add(id);
    for (const entry of l.entries) if (entry.targetRef) shared.add(entry.targetRef);
  }
  const ids = new Map(S.items.map(it => [it.instanceId,
    S.catalogByGuid.get(it.prefabGuid)?.id || prefabIdFromPath(it.prefabAssetPath)]));
  for (const sw of S.items) {
    const old = ids.get(sw.instanceId);
    if (old !== "Switch" && old !== DRINK_BUTTON && old !== CONDIMENT_BUTTON) continue;
    const target = targets.get(sw.instanceId);
    const id = target && !shared.has(target) && !indirect.has(sw.instanceId)
      ? buttonForTarget(ids.get(target) ?? "") : "Switch";
    if (id === old && id === "Switch") continue;
    if (id !== old) {
      const cat = catalogItemById(id);
      if (!cat) continue;
      if (sw.displayName === old) sw.displayName = id;
      sw.prefabGuid = cat.guid;
      sw.prefabAssetPath = cat.assetPath;
      sw.footprint = cat.footprint;
      // 外观 SO 优先级高于 prefab。不能让普通按钮的外观和材质盖回专用按钮。
      delete sw.pseudoPrefabGuid;
      delete sw.resetAppearance;
      sw.switchStub = { startEnabled: sw.switchStub?.startEnabled !== false };
    }
    sw.stubKind = "Switch";
    sw.switchStub ??= { startEnabled: true };
  }
}
