import { fetchLevelDetail, fetchLevelModeConfig, fetchLevelRecipes } from "./api";
import type { LevelGameMode } from "./types";

export interface LevelRecipeUsage {
  levelInfoAssetPath: string;
  gameMode: LevelGameMode;
  recipeGuids: string[];
  /** Campaign-only legacy catalog fallback. Native mode menus must never inherit dormant raw recipe IDs. */
  recipeIds?: string[];
}

function record(value: unknown, label: string): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) throw new Error(`${label}缺失或格式无效。`);
  return value as Record<string, unknown>;
}

function array(value: unknown, label: string): unknown[] {
  if (!Array.isArray(value)) throw new Error(`${label}不是有效数组。`);
  return value;
}

function strings(value: unknown, label: string): string[] {
  const values = array(value, label);
  if (values.some(entry => typeof entry !== "string" || !entry.trim())) throw new Error(`${label}含缺失或无效菜谱引用。`);
  return values as string[];
}

/** Read saved dependency demand across every native player/wave/phase; never flatten it back into authored menus. */
export async function fetchLevelRecipeUsage(assetPath: string): Promise<LevelRecipeUsage> {
  try {
    if (typeof assetPath !== "string" || !assetPath.trim()) throw new Error("缺少目标场景或关卡资产路径。");
    const raw = record(await fetchLevelRecipes(assetPath), "关卡菜谱响应");
    const infoPath = raw.levelInfoAssetPath;
    if (typeof infoPath !== "string" || !infoPath.trim()) throw new Error("未返回 LevelInfo 资产路径。");
    if (assetPath.endsWith(".asset") && infoPath !== assetPath) throw new Error("菜谱响应的关卡资产与请求目标不一致。");
    const mode = record(await fetchLevelModeConfig(infoPath), "关卡模式响应");
    if (mode.assetPath !== infoPath) throw new Error("模式配置的资产路径与目标 LevelInfo 不一致。");
    const gameMode = mode.gameMode;
    if (gameMode !== "Campaign" && gameMode !== "Dynamic" && gameMode !== "Horde") throw new Error("关卡模式未知，无法确定实际菜谱来源。");
    const selected = new Set<string>();
    const add = (value: unknown, label: string): void => { for (const guid of strings(value, label)) selected.add(guid); };
    const result: LevelRecipeUsage = { levelInfoAssetPath: infoPath, gameMode, recipeGuids: [] };
    if (gameMode === "Horde") {
      const players = array(mode.hordeConfigs, "Horde 人数配置");
      if (players.length !== 4) throw new Error("Horde 模式必须返回完整的 1P–4P 四份人数配置。");
      players.forEach((value, p) => {
        const player = record(value, `${p + 1}P Horde 配置`);
        array(player.waves, `${p + 1}P 波次`).forEach((value, w) => {
          const wave = record(value, `${p + 1}P 第 ${w + 1} 波`);
          add(wave.recipeGuids, `${p + 1}P 第 ${w + 1} 波菜单`);
        });
      });
    } else if (gameMode === "Dynamic") {
      array(mode.phases, "Dynamic 阶段配置").forEach((value, i) => {
        add(record(value, `Dynamic 第 ${i + 1} 阶段`).recipeGuids, `Dynamic 第 ${i + 1} 阶段菜单`);
      });
    } else {
      const detail = record(await fetchLevelDetail(infoPath), "Campaign 关卡详情");
      if (detail.levelInfoAssetPath !== infoPath || detail.gameMode !== gameMode) throw new Error("关卡详情的资产或模式与目标不一致，请重新加载后重试。");
      // Match CollectAllRecipes: Campaign dependency demand retains raw recipes plus every player's native sequence.
      add(raw.recipeGuids, "Campaign 普通菜单");
      array(detail.configs, "Campaign 人数配置").forEach((value, p) => {
        if (value == null) return; // Missing native player config contributes no scripted menu.
        const player = record(value, `${p + 1}P Campaign 配置`);
        if (player.exists === false || player.scriptedRecipes == null) return;
        add(player.scriptedRecipes, `${p + 1}P 原生订单菜谱`);
      });
      if (raw.recipeIds != null) result.recipeIds = [...new Set(strings(raw.recipeIds, "Campaign 普通菜单 ID"))];
    }
    result.recipeGuids = [...selected];
    return result;
  } catch (error) {
    throw new Error(`读取模式菜谱失败：${error instanceof Error ? error.message : String(error)}`);
  }
}
