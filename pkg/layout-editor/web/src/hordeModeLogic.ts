import type { HordeDoorQueue, HordePlayerConfig, HordeSuperConfig, HordeWave, LayoutItem, LevelModeConfig } from "./types";

export const HORDE_SUPER_DEFAULTS: HordeSuperConfig = {
  targetHealth: 300, repairCost: 450, recipeCount: 5, scale: 2, targetDamage: 90, kitchenDamage: 14,
};

/** Unity can materialize an absent inline authoring object with only its defaults.
 * Recognize that exact shell, never discard a partly authored or future profile. */
export function inspectHordeSmartProfile(value: unknown): { kind: "absent" | "empty" | "valid" | "invalid" | "future"; error?: string } {
  if (value == null) return { kind: "absent" };
  const object = (v: unknown): v is Record<string, unknown> => Boolean(v) && typeof v === "object" && !Array.isArray(v);
  const invalid = (error: string): { kind: "invalid"; error: string } => ({ kind: "invalid", error });
  if (!object(value)) return invalid("智能配置必须是对象或 null；原始参数已保留。");
  if (typeof value.version === "number" && value.version > 1) return { kind: "future", error: `不支持智能配置版本 ${value.version}，请更新编辑器；原始参数和波次已保留。` };
  const defaults: Record<string, number> = { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5 };
  const fields = [...Object.keys(defaults), "players"];
  if (Object.keys(value).some(key => !fields.includes(key))) return invalid("智能配置包含当前版本不认识的字段；原始参数已保留，未自动重置。");
  const emptyPlayers = value.players == null || Array.isArray(value.players) && value.players.length === 0;
  if (Object.keys(value).length === 0 || emptyPlayers
    && Object.keys(defaults).every(key => Object.hasOwn(value, key) && value[key] === defaults[key])) return { kind: "empty" };
  if (value.version !== 1) return invalid("智能配置缺少有效版本号；原始参数已保留，未自动补齐。");
  if (![3, 6, 9].includes(value.waveCount as number)) return invalid("智能配置波数须为 3、6 或 9；原始参数已保留。");
  const integer = (n: unknown, min: number, max: number): n is number => typeof n === "number" && Number.isInteger(n) && n >= min && n <= max;
  const timing = (profile: Record<string, unknown>, min = 1): boolean => integer(profile.firstSpawnDelaySeconds, 0, 86400)
    && integer(profile.staggerMinSeconds, min, 86400) && integer(profile.staggerMaxSeconds, min, 86400)
    && (min === 0 || profile.staggerMinSeconds <= profile.staggerMaxSeconds);
  if (!timing(value)) return invalid("智能配置首怪时间或错峰范围不完整／无效；原始参数已保留。");
  if (!Array.isArray(value.players) || value.players.length !== 4) return invalid("智能配置必须包含独立的 1P–4P 四份难度；已有的部分参数已保留，未用默认值覆盖。");
  for (let p = 0; p < value.players.length; p++) {
    const player = value.players[p];
    if (!object(player) || !integer(player.difficulty, 0, 100) || !Array.isArray(player.waves)) return invalid(`${p + 1}P 智能配置的难度或波次记录不完整；原始参数已保留。`);
    if (Object.keys(player).some(key => !["difficulty", "waves"].includes(key))) return invalid(`${p + 1}P 智能配置包含当前版本不认识的字段；原始参数已保留。`);
    if (player.waves.length > 128) return invalid(`${p + 1}P 智能波次记录超过 128 条；原始参数已保留。`);
    const ids = new Set<string>();
    for (const wave of player.waves) {
      if (!object(wave) || typeof wave.waveId !== "string" || !wave.waveId.trim() || ids.has(wave.waveId)
        || !integer(wave.difficultyOffset, -25, 25) || typeof wave.overrideTiming !== "boolean" || !timing(wave, wave.overrideTiming ? 1 : 0)) {
        return invalid(`${p + 1}P 智能波次记录不完整或无效；原始参数已保留，未自动补齐。`);
      }
      if (Object.keys(wave).some(key => !["waveId", "difficultyOffset", "overrideTiming", "firstSpawnDelaySeconds", "staggerMinSeconds", "staggerMaxSeconds", "authoringHash", "sourceHash"].includes(key))) {
        return invalid(`${p + 1}P 智能波次记录包含当前版本不认识的字段；原始参数已保留。`);
      }
      ids.add(wave.waveId);
    }
  }
  return { kind: "valid" };
}

/** Native dishes per enemy, before any super-door replacement. */
export function hordeEnemyDishCount(id: string | undefined): number | null {
  if (id && /^(?:horde_biscuit_a|horde_candy_b|unbread_a|unbread_b)$/.test(id)) return 1;
  if (id && /^(?:horde_puddin_c|unbread_c)$/.test(id)) return 2;
  return null;
}

export function sceneSuperDoors(items: Pick<LayoutItem, "prefabAssetPath" | "hierarchyPath" | "displayName">[]): string[] {
  const marker = /^Service_Window_Super(?:$| ?\(|_)/;
  return [...new Set(items.filter(item => marker.test(item.prefabAssetPath?.split("/").pop()?.replace(/\.[^.]+$/, "") ?? "")
    || marker.test(item.hierarchyPath?.split("/").pop() ?? "") || marker.test(item.displayName ?? ""))
    .map(item => item.hierarchyPath).filter(Boolean))].sort();
}

export interface HordeSceneDoor { doorPath: string; isSuper: boolean }

export interface HordeQueueEnemyGuids { breadGuid?: string; appleGuid?: string }

export function hordeQueueEnemyGuids(enemies: readonly { id: string; guid: string }[]): HordeQueueEnemyGuids {
  return { breadGuid: enemies.find(enemy => enemy.id === "unbread_a")?.guid,
    appleGuid: enemies.find(enemy => enemy.id === "unbread_c")?.guid };
}

export function sceneHordeDoors(items: Pick<LayoutItem, "prefabAssetPath" | "hierarchyPath" | "displayName">[]): HordeSceneDoor[] {
  const supers = new Set(sceneSuperDoors(items));
  const normal = /^Service_Window(?:$| ?\(|_)/;
  return [...new Set(items.filter(item => supers.has(item.hierarchyPath)
    || [item.prefabAssetPath?.split("/").pop()?.replace(/\.[^.]+$/, ""), item.hierarchyPath?.split("/").pop(), item.displayName]
      .some(value => normal.test(value ?? ""))).map(item => item.hierarchyPath).filter(Boolean))]
    .sort().map(doorPath => ({ doorPath, isSuper: supers.has(doorPath) }));
}

const ordinalQueues = (queues: readonly HordeDoorQueue[]): HordeDoorQueue[] => [...queues]
  .sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);

function validDoorPath(path: string): boolean {
  return Boolean(path) && path.length <= 2048 && !/[\\\x00-\x1f\x7f-\x9f]/.test(path)
    && path.split("/").every(part => part && part !== "." && part !== ".." && part === part.trim());
}

/** Canonical native arrays: ordinal doors, then normal -> level2 -> super within each door. */
export function compileHordeDoorQueues(wave: HordeWave, { breadGuid, appleGuid }: HordeQueueEnemyGuids,
  sceneDoors: readonly HordeSceneDoor[] | null, recipeCount = 5) {
  if (!breadGuid) throw new Error("逐门队列需要目录中的面包敌人 unbread_a GUID。");
  if (!appleGuid) throw new Error("逐门队列需要目录中的苹果敌人 unbread_c GUID。");
  if ((wave.superEnemyCount ?? 0) !== 0) throw new Error("逐门队列的 superEnemyCount 必须为 0；不叠加周期或本波覆盖。");
  const queues = ordinalQueues(wave.doorQueues ?? []);
  if (!queues.length || queues.length > 256) throw new Error("逐门队列须包含 1–256 行门配置。");
  const integer = (n: number, max: number) => Number.isInteger(n) && n >= 0 && n <= max;
  const paths = new Set<string>();
  let normalCount = 0, level2Count = 0, superCount = 0;
  const enemyGuids: string[] = [], spawnTimes: number[] = [];
  for (const queue of queues) {
    if (!validDoorPath(queue.doorPath) || paths.has(queue.doorPath)) throw new Error("逐门队列须使用唯一、无空段的完整层级路径。");
    paths.add(queue.doorPath);
    const door = sceneDoors?.find(door => door.doorPath === queue.doorPath);
    if (sceneDoors && !door) throw new Error(`逐门队列：场景中未找到 Horde 门 ${queue.doorPath}。`);
    if (![queue.normalCount, queue.level2Count, queue.superCount].every(n => integer(n, 256))) throw new Error("逐门队列各级数量须为 0–256 的整数。");
    if (queue.superCount && !door?.isSuper) throw new Error(`逐门队列：超级苹果只能绑定真实超级门 ${queue.doorPath}；请刷新场景门列表。`);
    if (!integer(queue.startTimeSeconds, 86400) || !integer(queue.intervalSeconds, 86400)) throw new Error("逐门队列起始时间和间隔须为 0–86400 秒的整数。");
    const count = queue.normalCount + queue.level2Count + queue.superCount;
    if (enemyGuids.length + count > 256) throw new Error("逐门队列每波总敌人数不能超过 256。");
    if (count && queue.startTimeSeconds + (count - 1) * queue.intervalSeconds > 86400) throw new Error("逐门队列最后生成时间不能超过 86400 秒。");
    normalCount += queue.normalCount; level2Count += queue.level2Count; superCount += queue.superCount;
    for (let i = 0; i < count; i++) {
      enemyGuids.push(i < queue.normalCount ? breadGuid : appleGuid);
      spawnTimes.push(queue.startTimeSeconds + i * queue.intervalSeconds);
    }
  }
  if (!enemyGuids.length) throw new Error("逐门队列每波至少需要 1 个敌人。");
  return { doorQueues: queues.map(queue => ({ ...queue })), enemyGuids, spawnTimes,
    normalCount, level2Count, superCount, totalCount: enemyGuids.length,
    totalDeliveries: normalCount + 2 * level2Count + recipeCount * superCount };
}

export function copyHordeWave(wave: HordeWave, id = wave.id): HordeWave {
  return { ...wave, id, recipeGuids: [...wave.recipeGuids], enemyGuids: [...wave.enemyGuids], spawnTimes: [...wave.spawnTimes],
    ...(wave.doorQueues == null ? {} : { doorQueues: wave.doorQueues.map(queue => ({ ...queue })) }) };
}

export function nineWaveHordePreset(ordinaryPaths: string[], superPath: string, recipeGuids: string[], enemyGuids: HordeQueueEnemyGuids,
  sceneDoors: readonly HordeSceneDoor[] | null, intervals: number[] = []): HordeWave[] {
  if (!sceneDoors || ordinaryPaths.length !== 4 || new Set([...ordinaryPaths, superPath]).size !== 5
    || ordinaryPaths.some(path => !sceneDoors.some(door => door.doorPath === path && !door.isSuper))
    || !sceneDoors.some(door => door.doorPath === superPath && door.isSuper)) {
    throw new Error("九波预设须选择 4 个不同的真实普通门和 1 个真实超级门；门不足请先在场景摆放并保存，不会自动修改场景。");
  }
  const ordinary = [[3, 0], [3, 1], [4, 1], [5, 1], [5, 2], [6, 2], [8, 3], [10, 4], [1, 14]];
  const superTiers = [[3, 2, 0], [3, 3, 0], [4, 4, 1], [4, 3, 0], [3, 4, 0], [4, 5, 2], [4, 4, 2], [3, 5, 3], [0, 0, 5]];
  const normalIntervals = [10, 9, 8, 8, 7, 8, 8, 6, 5], superIntervals = [10, 9, 8, 8, 7, 7, 6, 8, 10];
  return ordinary.map(([normalCount, level2Count], i) => {
    const wave: HordeWave = { id: `wave_${i + 1}`, intervalSeconds: intervals[i] ?? 5, recipeGuids: [...recipeGuids],
      enemyGuids: [], spawnTimes: [], superEnemyCount: 0, doorQueues: [
        ...ordinaryPaths.map(doorPath => ({ doorPath, normalCount, level2Count, superCount: 0,
          intervalSeconds: normalIntervals[i], startTimeSeconds: 0 })),
        { doorPath: superPath, normalCount: superTiers[i][0], level2Count: superTiers[i][1], superCount: superTiers[i][2],
          intervalSeconds: superIntervals[i], startTimeSeconds: 0 },
      ] };
    const compiled = compileHordeDoorQueues(wave, enemyGuids, sceneDoors);
    wave.doorQueues = compiled.doorQueues; wave.enemyGuids = compiled.enemyGuids; wave.spawnTimes = compiled.spawnTimes;
    return wave;
  });
}

/** Three durations share a gentle opening and a final challenge, rather than truncating nine waves. */
export function autoHordePreset(waveCount: 3 | 6 | 9, playerCount: 1 | 2 | 3 | 4, recipeGuids: string[],
  enemyGuids: HordeQueueEnemyGuids, sceneDoors: readonly HordeSceneDoor[] | null): HordeWave[] {
  if (![3, 6, 9].includes(waveCount) || ![1, 2, 3, 4].includes(playerCount)) {
    throw new Error("自动适配仅支持 3、6、9 轮和 1P–4P。");
  }
  if (!sceneDoors?.length) throw new Error("自动适配需要至少一个已保存的真实 Horde 窗口，请刷新场景窗口列表。");
  if (sceneDoors.length > 256 || new Set(sceneDoors.map(door => door.doorPath)).size !== sceneDoors.length
    || sceneDoors.some(door => !validDoorPath(door.doorPath))) {
    throw new Error("自动适配需要 1–256 个路径唯一且有效的真实 Horde 窗口。");
  }
  const doors = [...sceneDoors].sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
  const stages = waveCount === 9 ? [0, 1, 2, 3, 4, 5, 6, 7, 8] : waveCount === 6 ? [0, 2, 3, 5, 6, 8] : [0, 4, 8];
  // Budgets are for the entire kitchen, so adding windows never multiplies the workload.
  const budgets = [
    [3, 4, 5, 5, 6, 7, 7, 8, 9],
    [7, 8, 10, 11, 13, 14, 15, 17, 19],
    [12, 14, 17, 19, 22, 25, 28, 31, 35],
    [17, 20, 24, 27, 31, 35, 39, 44, 49],
  ][playerCount - 1];
  const level2Ratios = playerCount === 1 ? [0, 0, .1, .1, .15, .2, .25, .25, .3]
    : playerCount === 2 ? [0, .1, .15, .2, .2, .25, .3, .3, .35]
      : [0, .15, .2, .2, .25, .3, .3, .35, .4];
  const intervals = playerCount === 1 ? [30, 30, 28, 28, 26, 26, 24, 24, 22]
    : playerCount === 2 ? [22, 22, 20, 20, 18, 18, 16, 16, 14]
      : [16, 16, 14, 14, 12, 12, 10, 10, 8];
  const stagger = [14, 8, 5, 4][playerCount - 1];
  const rest = playerCount === 1 ? [35, 35, 33, 40, 31, 29, 36, 27, 25]
    : playerCount === 2 ? [25, 25, 24, 29, 22, 21, 26, 19, 18]
      : [18, 18, 17, 21, 16, 15, 18, 13, 12];
  return stages.map((stage, waveIndex) => {
    const total = budgets[stage];
    const activeCount = Math.min(doors.length, playerCount + (stage >= 4 ? 1 : 0));
    const active = Array.from({ length: activeCount }, (_, d) => doors[(waveIndex + d) % doors.length]);
    const desiredSuper = playerCount === 1 ? Number(stage === 8)
      : playerCount === 2 ? stage >= 5 ? stage === 8 ? 2 : 1 : 0
        : stage >= 2 ? Math.max(1, Math.floor(total * (stage >= 5 ? .1 : .06))) : 0;
    const superDoor = doors.find(door => door.isSuper);
    if (desiredSuper && superDoor && !active.some(door => door.isSuper)) active[active.length - 1] = superDoor;
    const superCount = superDoor ? Math.min(desiredSuper, total - activeCount) : 0;
    const level2Count = Math.min(Math.floor(total * level2Ratios[stage]), total - activeCount - superCount);
    const queues: HordeDoorQueue[] = active.map((door, d) => ({ doorPath: door.doorPath,
      normalCount: 1, level2Count: 0, superCount: 0, startTimeSeconds: d * stagger, intervalSeconds: intervals[stage] }));
    // Every participating door begins with a one-dish bread, including all-super-door scenes.
    for (let n = 0; n < total - activeCount - level2Count - superCount; n++) queues[n % queues.length].normalCount++;
    for (let n = 0; n < level2Count; n++) queues[n % queues.length].level2Count++;
    const superQueues = queues.filter(queue => doors.find(door => door.doorPath === queue.doorPath)!.isSuper);
    for (let n = 0; n < superCount; n++) superQueues[n % superQueues.length].superCount++;
    const wave: HordeWave = { id: `wave_${waveIndex + 1}`, intervalSeconds: rest[stage], recipeGuids: [...recipeGuids],
      enemyGuids: [], spawnTimes: [], superEnemyCount: 0, doorQueues: queues };
    const compiled = compileHordeDoorQueues(wave, enemyGuids, doors);
    wave.doorQueues = compiled.doorQueues; wave.enemyGuids = compiled.enemyGuids; wave.spawnTimes = compiled.spawnTimes;
    return wave;
  });
}

/** Dishes to deliver, distinct from the number of recipes available in a wave's random menu. */
export function hordeWaveDishCount(wave: HordeWave, waveNumber: number, player: HordePlayerConfig,
  settings: HordeSuperConfig | null | undefined, enemies: ReadonlyMap<string, { id: string }>): number | null {
  if (!wave.doorQueues?.length) return previewHordeWave(wave, waveNumber, player, settings, enemies).totalDeliveries;
  let total = 0;
  for (const queue of wave.doorQueues) {
    if (![queue.normalCount, queue.level2Count, queue.superCount].every(count => Number.isInteger(count) && count >= 0 && count <= 256)) return null;
    total += queue.normalCount + 2 * queue.level2Count + (settings?.recipeCount ?? HORDE_SUPER_DEFAULTS.recipeCount) * queue.superCount;
  }
  return total;
}

/** Return queue/event indices that could open the wave with a two-dish enemy. Does not mutate authored data. */
export function hordeOpeningIssues(wave: HordeWave, enemies: ReadonlyMap<string, { id: string }>,
  player?: HordePlayerConfig, settings?: HordeSuperConfig | null): number[] {
  const issues: number[] = [];
  if (wave.doorQueues?.length) {
    const active = wave.doorQueues.map((queue, index) => ({ queue, index }))
      .filter(({ queue }) => queue.normalCount + queue.level2Count + queue.superCount > 0)
      .sort((a, b) => a.queue.doorPath < b.queue.doorPath ? -1 : a.queue.doorPath > b.queue.doorPath ? 1 : 0);
    // Runtime scans ordinal doors after its intro timer. A late first frame can make an earlier list entry due
    // before the globally earliest timestamp; only per-door strict prefix minima can win that first scan.
    let earliest = Infinity;
    for (const { queue, index } of active) {
      if (queue.startTimeSeconds >= earliest) continue;
      earliest = queue.startTimeSeconds;
      const doubleFirst = queue.level2Count > 0 || queue.superCount > 0 && (settings?.recipeCount ?? HORDE_SUPER_DEFAULTS.recipeCount) === 2;
      if (queue.normalCount === 0 && doubleFirst) issues.push(index);
    }
    return issues;
  }
  const replacements = new Map<number, boolean>();
  if (player && settings) {
    const waveNumber = Math.max(0, player.waves.indexOf(wave)) + 1;
    for (const door of previewHordeWave(wave, waveNumber, player, settings, enemies).doors) {
      door.eventIndices.forEach((index, k) => replacements.set(index, k === 0));
    }
  }
  // The loop scans list order each frame. Later strict prefix minima can win on a smaller timer tick.
  // Queued super replacements after the first per door depend on a previous spawn and cannot open the wave.
  let earliest = Infinity;
  let candidateSeen = false;
  wave.enemyGuids.forEach((guid, i) => {
    if (replacements.get(i) === false) return;
    const time = wave.spawnTimes[i];
    if (!candidateSeen || time < earliest) {
      const id = enemies.get(guid)?.id;
      const double = replacements.has(i) ? settings?.recipeCount === 2 : id === "unbread_c" || id === "horde_puddin_c";
      if (double) issues.push(i);
    }
    candidateSeen = true;
    earliest = Math.min(earliest, time);
  });
  return issues;
}

export function hordeWaveSignature(wave: HordeWave): string {
  return JSON.stringify([wave.intervalSeconds, wave.recipeGuids, wave.enemyGuids, wave.spawnTimes, wave.superEnemyCount ?? 0,
    ordinalQueues(wave.doorQueues ?? []), wave.spawnAfterIntro ?? false]);
}

/** Native list order chooses replacements, never chronological spawn order. */
export function previewHordeWave(wave: HordeWave, waveNumber: number, player: HordePlayerConfig,
  settings: HordeSuperConfig | null | undefined, enemies: ReadonlyMap<string, { id: string }>) {
  let consumed = 0;
  const doors = [...(player.superDoorRules ?? [])].sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0)
    .map(rule => {
      const periodicHit = waveNumber >= rule.firstWave && (waveNumber - rule.firstWave) % rule.everyNWaves === 0;
      const override = wave.superEnemyCount ?? 0;
      const requested = !settings || override < 0 ? 0 : override > 0 ? override : periodicHit ? rule.count : 0;
      // Inputs may be temporarily empty/out of range while typing; validation rejects them on save.
      const count = Number.isFinite(requested) ? Math.max(0, Math.min(256, Math.floor(requested))) : 0;
      const eventIndices: number[] = [];
      const earliestTimes: number[] = [];
      for (let i = 0; i < count; i++) {
        const index = consumed + i;
        eventIndices.push(index);
        earliestTimes.push(Math.max(wave.spawnTimes[index] ?? NaN,
          i ? earliestTimes[i - 1] + rule.intervalSeconds : 0));
      }
      consumed += count;
      return { doorPath: rule.doorPath, periodicHit, count, eventIndices, earliestTimes };
    });
  const shortage = Math.max(0, consumed - wave.enemyGuids.length);
  let ordinaryDeliveries: number | null = shortage ? null : 0;
  for (const guid of wave.enemyGuids.slice(consumed)) {
    const count = hordeEnemyDishCount(enemies.get(guid)?.id);
    ordinaryDeliveries = count === null || ordinaryDeliveries === null ? null : ordinaryDeliveries + count;
  }
  const superDeliveries = consumed * (settings?.recipeCount ?? 0);
  return { doors, superCount: consumed, ordinaryCount: Math.max(0, wave.enemyGuids.length - consumed), shortage,
    ordinaryDeliveries, superDeliveries, totalDeliveries: ordinaryDeliveries === null ? null : ordinaryDeliveries + superDeliveries };
}

export function validateHordeSuper(config: LevelModeConfig, sceneDoors: readonly string[] | null): void {
  const integer = (value: number, min: number, max: number) => Number.isInteger(value) && value >= min && value <= max;
  // Match C# float bounds, including a reloaded 0.01f (slightly below JS 0.01).
  const finite = (value: number, min: number, max: number) => Number.isFinite(value)
    && Math.fround(value) >= Math.fround(min) && Math.fround(value) <= Math.fround(max);
  const settings = config.hordeSuper;
  if (settings) {
    if (!integer(settings.targetHealth, 1, 1000000) || !integer(settings.repairCost, 0, 1000000)
      || !integer(settings.recipeCount, 1, 256) || !finite(settings.scale, 0.01, 100)
      || !finite(settings.targetDamage, 0, 1000000) || !finite(settings.kitchenDamage, 0, 1000000)) {
      throw new Error("超级参数：血量须为 1–1000000、费用 0–1000000、菜数 1–256 的整数；体型 0.01–100，伤害 0–1000000 且为有限数。");
    }
  }
  config.hordeConfigs.forEach((player, p) => {
    const rules = player.superDoorRules ?? [];
    if (rules.length > 256) throw new Error(`${p + 1}P：最多绑定 256 个超级门。`);
    const seen = new Set<string>();
    rules.forEach((rule, r) => {
      const label = `${p + 1}P 超级门规则 ${r + 1}`;
      if (!validDoorPath(rule.doorPath) || seen.has(rule.doorPath)) throw new Error(`${label}：须填写唯一、无空段的完整场景层级路径。`);
      seen.add(rule.doorPath);
      if (!integer(rule.firstWave, 1, 128) || !integer(rule.everyNWaves, 1, 128) || !integer(rule.count, 1, 256)
        || !integer(rule.intervalSeconds, 0, 86400)) throw new Error(`${label}：首波/周期须为 1–128、数量 1–256、间隔 0–86400 的整数。`);
      if (settings && sceneDoors && !sceneDoors.includes(rule.doorPath)) throw new Error(`${label}：场景中未找到超级门 ${rule.doorPath}，请刷新场景门列表并重新选择。`);
    });
    player.waves.forEach((wave, w) => {
      if (wave.spawnAfterIntro && !wave.doorQueues?.length) throw new Error(`${p + 1}P 第 ${w + 1} 波：动画后计时仅支持逐门队列。`);
      if (wave.doorQueues?.length) {
        if ((wave.superEnemyCount ?? 0) !== 0) throw new Error(`${p + 1}P 第 ${w + 1} 波：逐门队列的 superEnemyCount 必须为 0。`);
        return; // Queues replace periodic rules completely and have their own validation.
      }
      if (!integer(wave.superEnemyCount ?? 0, -1, 256)) throw new Error(`${p + 1}P 第 ${w + 1} 波：超级数量须为 -1（禁用）、0（继承）或 1–256（每门指定）。`);
      const preview = previewHordeWave(wave, w + 1, player, settings, new Map());
      if (preview.shortage) throw new Error(`${p + 1}P 第 ${w + 1} 波：多门共需替换 ${preview.superCount} 条普通事件，只有 ${wave.enemyGuids.length} 条，缺 ${preview.shortage} 条；不会增加或截断总量。`);
    });
  });
}

/** Unity adds optional defaults, sorts bindings and emits float32 with ~7 significant digits. */
export function sameModeReadback(actual: unknown, expected: unknown, key = ""): boolean {
  if (["targetRepairSpeed", "targetRepairThreshold", "scale", "targetDamage", "kitchenDamage"].includes(key)) {
    if (typeof actual !== "number" || typeof expected !== "number" || !Number.isFinite(actual) || !Number.isFinite(expected)) return false;
    const value = Math.fround(expected);
    return Math.abs(actual - value) <= Math.max(2 ** -149, Math.abs(value) * 1e-6);
  }
  if (key === "hordeSuper" && actual == null && expected == null) return true;
  if (key === "hordeSmartConfig") {
    const missing = (value: unknown): boolean => ["absent", "empty"].includes(inspectHordeSmartProfile(value).kind);
    if (missing(actual) && missing(expected)) return true;
  }
  if (key === "spawnAfterIntro") return (actual ?? false) === (expected ?? false);
  if (key === "superEnemyCount") return (actual ?? 0) === (expected ?? 0);
  if (key === "superDoorRules" || key === "doorQueues") {
    const sorted = (value: unknown) => Array.isArray(value) ? [...value].sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0) : value == null ? [] : value;
    return sameModeReadback(sorted(actual), sorted(expected));
  }
  if (Array.isArray(actual) || Array.isArray(expected)) return Array.isArray(actual) && Array.isArray(expected)
    && actual.length === expected.length && actual.every((value, i) => sameModeReadback(value, expected[i]));
  if (actual && expected && typeof actual === "object" && typeof expected === "object") {
    const a = actual as Record<string, unknown>, e = expected as Record<string, unknown>;
    return [...new Set([...Object.keys(a), ...Object.keys(e)])].every(name => sameModeReadback(a[name], e[name], name));
  }
  return actual === expected;
}
