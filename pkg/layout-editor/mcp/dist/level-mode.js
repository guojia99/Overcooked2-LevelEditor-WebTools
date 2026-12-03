import { readFileSync } from "node:fs";
import { isDeepStrictEqual } from "node:util";
import { BridgeError } from "./bridge-client.js";
const schema = JSON.parse(readFileSync(new URL("../schemas/level-mode.schema.json", import.meta.url), "utf8"));
const assetPathSchema = schema.$defs.assetPath;
const gameModeSchema = schema.$defs.gameMode;
const queueBreadGuid = "c9d50a79716f8c84f990d6c36c8ca5cf"; // unbread_a
const queueAppleGuid = "665f525a4078ed6419ad063d67556adc"; // unbread_c
export const modeToolDefinitions = [
    {
        name: "oc2_preview_horde_smart_config",
        description: "只读生成Horde智能候选，Web和MCP共用后端算法。完整未保存config、settings和scope(all/player/wave/inspect)；局部传playerIndex(0..3)、单波传waveId。目标场景须已打开，不切场景不保存。返回config、stats、warnings、sourceHash；可安全重试。拖动参数后显式重新预览，确认后用save工具confirm=true一次保存并GET核对。",
        inputSchema: { type: "object", $defs: schema.$defs, properties: {
                config: { $ref: "#/$defs/modeConfig" }, settings: { allOf: [{ $ref: "#/$defs/hordeSmartConfig" }, { type: "object" }] },
                scope: { enum: ["all", "player", "wave", "inspect"] }, playerIndex: { type: "integer", minimum: 0, maximum: 3 },
                waveId: { type: "string", minLength: 1, maxLength: 128 }, recipeGuids: { type: ["array", "null"], maxItems: 256, items: { type: "string", pattern: "^[0-9a-fA-F]{32}$" } },
                expectedSourceHash: { type: ["string", "null"], pattern: "^(?:[0-9a-f]{64})?$" },
            }, required: ["config", "settings", "scope"], additionalProperties: false },
    },
    {
        name: "oc2_get_level_mode_config",
        description: "读取 LevelModeConfigDto、Dynamic 原生阶段、Horde 1P-4P 波次、doorQueues、hordeSuper/superDoorRules/superEnemyCount 及 common04 六种敌人目录；检查队列与编译数组一致，兼容旧全苹果数组。assetPath 是 LevelInfoSO 路径；Web partLevel 独立。只读，不给旧图补默认值。每波 recipeGuids 是所有门共用的随机菜单；送菜总数需按队列三档实际菜数计算。",
        inputSchema: { type: "object", properties: { assetPath: assetPathSchema }, required: ["assetPath"], additionalProperties: false },
    },
    {
        name: "oc2_save_level_mode_config",
        description: "保存完整 Dynamic/Horde mode-config，2 MiB，不切模式；全部1P-4P展开waves，移除enemies。非空doorQueues独占本波，要求hordeSuper启用及superEnemyCount=0，忽略周期；clone后按path ordinal、每门normal/level2/super三档编译单菜面包unbread_a、双菜苹果unbread_c、超级苹果unbread_c与start+idx*interval，覆盖旧arrays（可省略/空/旧数组）。允许单门零行并保留，整波仍1..256；仅非零行计算最后time<=86400。全部队列时闲置规则仅检查结构/int32，不校验路径与周期语义。superCount>0须后端确认超级门。缺省/null/[]走旧周期替换不追加，旧图缺hordeSuper不启用。新改绑定先打开场景。智能候选用oc2_preview_horde_smart_config只读生成，hordeSmartConfig保存参数，spawnAfterIntro保持动画后计时；统一菜单写入全部波recipeGuids，保持重复权重，所有门共用并随机点菜。保存拒绝可能首出的双菜怪（逐门按ordinal非零门首项的前缀新低时间候选，随机按原数组候选并考虑周期前驱）；GET旧图不拒绝。confirm=true；GET核对全部字段与float32，失败不重试。Dynamic需N-1原生转场。",
        inputSchema: { type: "object", $defs: schema.$defs, properties: { config: { allOf: [{ $ref: "#/$defs/modeConfig" }, { properties: { gameMode: { enum: ["Dynamic", "Horde"] } } }] }, confirm: { type: "boolean", const: true } }, required: ["config", "confirm"], additionalProperties: false },
    },
    {
        name: "oc2_change_level_mode",
        description: "切换 Campaign/Dynamic/Horde 原生控制器。需场景打开激活、所有场景干净、唯一有效 Manager。convertHordeObjects 可选布尔默认 false；用户明确同意 true 才在事务内双向转换受支持普通 ServingStation/Horde Service_Window wrapper，保留原 GO/位置/名称/回收绑定，改变外观和组件；不可自动开启。Horde 交付门布置由作者控制，进入/保存/写回/导出不按门数量、激活状态、普通口混入、门原生 SO 或 PlateStation/Interactable 等组件识别阻断，不保证运行时可玩。切出仍拒绝残留 Horde 原生专属对象；窗可获授权转换或先删除保存（含最后一窗），金币 gate 不转换，切出前先删除。Dynamic 需 N-1 原生有效转场；partLevel.enabled 拒切 Dynamic/Horde。confirm=true，自动读回详情及配置；禁止自动重试。",
        inputSchema: { type: "object", properties: { assetPath: assetPathSchema, gameMode: gameModeSchema, convertHordeObjects: schema.$defs.convertHordeObjects, confirm: { type: "boolean", const: true } }, required: ["assetPath", "gameMode", "confirm"], additionalProperties: false },
    },
    {
        name: "oc2_create_level",
        description: "按原生模式模板新建关卡，gameMode 缺省 Campaign，可选 Dynamic/Horde。仅新建 Horde 的可能首怪用单菜面包 unbread_a，其余默认苹果 unbread_c；城堡 kitchenHealth=200 及显式 hordeSuper 默认设置，不迁移旧图。创建前自动严格保存已打开且有文件路径的修改场景及资源；无路径场景或保存失败会中止。confirm=true；自动从列表发现真实资产路径并 GET 读回核对。失败先查列表，不可盲重试。",
        inputSchema: { type: "object", properties: { setName: { type: "string", pattern: "^[a-z0-9_]+$" }, levelId: { type: "string", pattern: "^[a-z0-9_]+$" }, levelName: { type: "string" }, levelNameZH: { type: "string" }, gameMode: { ...gameModeSchema, default: "Campaign" }, confirm: { type: "boolean", const: true } }, required: ["setName", "levelId", "confirm"], additionalProperties: false },
    },
];
export class ModeToolError extends Error {
    code;
    writeOutcome;
    status;
    constructor(message, code, writeOutcome = "not_started", status = 0) {
        super(message);
        this.code = code;
        this.writeOutcome = writeOutcome;
        this.status = status;
    }
}
function requireValue(condition, message) {
    if (!condition)
        throw new ModeToolError(message, "INVALID_ARGUMENT");
}
function gameMode(value) {
    requireValue(value === "Campaign" || value === "Dynamic" || value === "Horde", "gameMode 必须为 Campaign/Dynamic/Horde");
    return value;
}
function assetPath(value) {
    requireValue(typeof value === "string" && value.length <= 1024 && /^Assets\/LevelSets\/[^/\\]+\/data\/[^/\\]+\/[^/\\]+\.asset$/.test(value), "assetPath 必须为后端返回的本关 LevelInfoSO 路径");
    return value;
}
// Recover only Unity's serialization shell. Never erase partial or future authoring data.
function emptySmartProfile(value) {
    if (!value || typeof value !== "object" || Array.isArray(value))
        return false;
    const profile = value;
    const defaults = { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5 };
    const keys = Object.keys(profile);
    if (keys.length === 0)
        return true;
    return keys.every(key => key === "players" || Object.hasOwn(defaults, key))
        && Object.keys(defaults).every(key => Object.hasOwn(profile, key) && profile[key] === defaults[key])
        && (profile.players == null || Array.isArray(profile.players) && profile.players.length === 0);
}
function validateConfig(value, compileQueues = false, authoringRead = false) {
    requireValue(value && typeof value === "object" && !Array.isArray(value), "config 必须为完整 LevelModeConfigDto");
    const config = structuredClone(value);
    if (emptySmartProfile(config.hordeSmartConfig))
        config.hordeSmartConfig = null;
    const allowed = Object.keys(schema.$defs.modeConfig.properties);
    requireValue(Object.keys(config).every((key) => allowed.includes(key)), "config 包含未知字段（partLevel 不属于原生模式配置）");
    assetPath(config.assetPath);
    gameMode(config.gameMode);
    requireValue(config.gameMode !== "Campaign", "Campaign 菜谱使用原有菜谱 API，不能保存模式 sidecar");
    const number = (v, min, max, integer = true) => typeof v === "number" && Number.isFinite(v) && v >= min && v <= max && (!integer || Number.isInteger(v));
    const object = (v) => v !== null && typeof v === "object" && !Array.isArray(v);
    if (config.hordeSuper != null) {
        const settings = config.hordeSuper;
        requireValue(config.gameMode === "Horde" && object(settings) && Object.keys(settings).every((key) => Object.hasOwn(schema.$defs.hordeSuper.properties, key)), "hordeSuper 仅允许 Horde 超级门设置对象或 null，不能包含未知字段");
        requireValue(number(settings.targetHealth, 1, 1000000) && number(settings.repairCost, 0, 1000000) && number(settings.recipeCount, 1, 256)
            && number(settings.scale, 0.01, 100, false) && number(settings.targetDamage, 0, 1000000, false) && number(settings.kitchenDamage, 0, 1000000, false), "hordeSuper 须完整提供生命1..1000000、费用0..1000000、菜数1..256、倍率0.01..100、伤害0..1000000；浮点须有限");
    }
    requireValue(number(config.targetHealth, 1, 1000000) && number(config.kitchenHealth, 1, 1000000), "生命值须为 1 到 1000000 的整数");
    requireValue(number(config.targetRepairSpeed, 0, 1000000, false) && number(config.targetRepairThreshold, 0, 1000000, false), "修复参数须为 0 到 1000000 的有限数");
    requireValue(number(config.minOrderCount, 1, 10) && number(config.maxOrderCount, config.minOrderCount, 10), "订单数须满足 1 <= minOrderCount <= maxOrderCount <= 10");
    let total = 0;
    const guids = (values) => Array.isArray(values) && values.length >= 1 && values.length <= 256 && values.every((v) => typeof v === "string" && /^[0-9a-fA-F]{32}$/.test(v));
    const ids = (entries) => entries.every((v) => v && typeof v.id === "string" && v.id.trim() && v.id.length <= 128 && !/[\p{Cc}]/u.test(v.id)) && new Set(entries.map((v) => v.id)).size === entries.length;
    if (config.gameMode === "Dynamic") {
        requireValue(config.hordeConfigs == null || (Array.isArray(config.hordeConfigs) && config.hordeConfigs.length === 0), "Dynamic 不能包含 Horde 配置");
        requireValue(Array.isArray(config.phases) && config.phases.length >= 2 && config.phases.length <= 64 && ids(config.phases), "Dynamic 需 2 到 64 个唯一非空阶段 ID");
        for (const phase of config.phases) {
            requireValue(Object.keys(phase).every((key) => ["id", "durationSeconds", "recipeGuids"].includes(key)) && number(phase.durationSeconds, 1, 86400) && guids(phase.recipeGuids), "阶段时长须为 1 到 86400 秒，每份菜单需 1 到 256 个菜谱 GUID");
            total += phase.recipeGuids.length;
        }
    }
    else {
        requireValue(config.phases == null || (Array.isArray(config.phases) && config.phases.length === 0), "Horde 不能包含 Dynamic 阶段");
        requireValue(Array.isArray(config.hordeConfigs) && config.hordeConfigs.length === 4, "Horde 必须按 1P 到 4P 提供四份配置");
        for (const player of config.hordeConfigs) {
            requireValue(object(player) && Object.keys(player).every((key) => ["targetRepairCostMax", "waves", "superDoorRules"].includes(key)) && number(player.targetRepairCostMax, 0, 1000000) && Array.isArray(player.waves) && player.waves.length >= 1 && player.waves.length <= 128 && ids(player.waves), "每个人数配置需有效修复费用、1 到 128 个唯一波次 ID");
            const rules = player.superDoorRules ?? [];
            requireValue(Array.isArray(rules) && rules.length <= 256, "superDoorRules 须为至多 256 个规则的数组或 null");
            const periodic = player.waves.some((wave) => !Array.isArray(wave.doorQueues) || wave.doorQueues.length === 0);
            const paths = new Set();
            for (const rule of rules) {
                requireValue(object(rule) && Object.keys(rule).every((key) => Object.hasOwn(schema.$defs.superDoorRule.properties, key)), "超级门规则必须为对象且不能包含未知字段");
                if (!periodic) {
                    requireValue(typeof rule.doorPath === "string" && [rule.firstWave, rule.everyNWaves, rule.count, rule.intervalSeconds].every((v) => number(v, -2147483648, 2147483647)), "闲置周期规则仍须保留字符串路径及整数参数");
                    continue; // All waves own complete queues; dormant paths/ranges do not affect this plan.
                }
                requireValue(typeof rule.doorPath === "string" && rule.doorPath.length <= 2048 && !/[\\\p{Cc}]/u.test(rule.doorPath)
                    && rule.doorPath.split("/").every((part) => part.length > 0 && part !== "." && part !== ".." && part.trim() === part) && !paths.has(rule.doorPath), "超级门 doorPath 须为唯一、无空段的完整层级路径");
                paths.add(rule.doorPath);
                requireValue(number(rule.firstWave, 1, 128) && number(rule.everyNWaves, 1, 128) && number(rule.count, 1, 256) && number(rule.intervalSeconds, 0, 86400), "超级门首波/周期须为1..128、数量1..256、间隔0..86400的整数");
            }
            for (const [index, wave] of player.waves.entries()) {
                requireValue(Object.keys(wave).every((key) => ["id", "intervalSeconds", "recipeGuids", "enemyGuids", "spawnTimes", "superEnemyCount", "doorQueues", "spawnAfterIntro"].includes(key)) && number(wave.intervalSeconds, 0, 86400) && guids(wave.recipeGuids), "每波需有效间隔与菜谱 GUID（1 到 256 个），不能包含未知字段");
                requireValue(wave.spawnAfterIntro === undefined || typeof wave.spawnAfterIntro === "boolean", "spawnAfterIntro 须为布尔值");
                requireValue(!wave.spawnAfterIntro || Boolean(wave.doorQueues?.length && config.hordeSuper), "spawnAfterIntro 仅支持启用hordeSuper的非空逐门队列");
                requireValue(wave.superEnemyCount === undefined || number(wave.superEnemyCount, -1, 256), "superEnemyCount 须为 -1（禁用）、0（继承）或1..256（每门覆盖数量）的整数");
                requireValue(wave.doorQueues == null || (Array.isArray(wave.doorQueues) && wave.doorQueues.length <= 256), "doorQueues 须为至多256行的数组或null");
                if (wave.doorQueues?.length) {
                    requireValue(config.hordeSuper != null && (wave.superEnemyCount ?? 0) === 0, "doorQueues 独占本波，必须启用 hordeSuper 且 superEnemyCount=0");
                    const seen = new Set();
                    const enemies = [], times = [];
                    for (const row of wave.doorQueues) {
                        requireValue(object(row) && Object.keys(row).every((key) => Object.hasOwn(schema.$defs.doorQueue.properties, key)), "doorQueues 行必须为完整对象且不能包含未知字段");
                        requireValue(typeof row.doorPath === "string" && row.doorPath.length <= 2048 && !/[\\\p{Cc}]/u.test(row.doorPath)
                            && row.doorPath.split("/").every((part) => part.length > 0 && part !== "." && part !== ".." && part.trim() === part) && !seen.has(row.doorPath), "doorQueues 路径必须有效且每波唯一");
                        seen.add(row.doorPath);
                        requireValue([row.normalCount, row.level2Count, row.superCount].every((v) => number(v, 0, 256)), "doorQueues 三档数量须为0..256整数");
                        const count = row.normalCount + row.level2Count + row.superCount;
                        requireValue(number(row.startTimeSeconds, 0, 86400) && number(row.intervalSeconds, 0, 86400)
                            && (count === 0 || row.startTimeSeconds + (count - 1) * row.intervalSeconds <= 86400), "doorQueues 起始/间隔须为0..86400整数，非零行最后生成时间不能超过86400");
                    }
                    wave.doorQueues.sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
                    for (const row of wave.doorQueues) {
                        const count = row.normalCount + row.level2Count + row.superCount;
                        requireValue(enemies.length + count <= 256, "doorQueues 每波总事件数必须为1..256");
                        for (let i = 0; i < count; i++) {
                            enemies.push(i < row.normalCount ? queueBreadGuid : queueAppleGuid);
                            times.push(row.startTimeSeconds + i * row.intervalSeconds);
                        }
                    }
                    requireValue(enemies.length > 0, "doorQueues 整波总事件数必须为1..256，不能全部为零");
                    if (compileQueues) {
                        // Explicit queues own the entire plan; legacy arrays may be stale or empty.
                        requireValue(wave.enemyGuids === undefined || (Array.isArray(wave.enemyGuids) && wave.enemyGuids.length <= 256 && wave.enemyGuids.every((v) => typeof v === "string" && /^[0-9a-fA-F]{32}$/.test(v))), "队列波 enemyGuids 可省略/空/旧GUID数组，将按队列重编译；不接受其他类型");
                        requireValue(wave.spawnTimes === undefined || (Array.isArray(wave.spawnTimes) && wave.spawnTimes.length <= 256 && wave.spawnTimes.every((v) => number(v, 0, 86400))), "队列波 spawnTimes 可省略/空/旧整数数组，将按队列重编译；不接受其他类型");
                        wave.enemyGuids = enemies;
                        wave.spawnTimes = times;
                    }
                    else {
                        const legacyApples = Array.isArray(wave.enemyGuids) && wave.enemyGuids.length === enemies.length
                            && wave.enemyGuids.every(guid => guid === queueAppleGuid);
                        requireValue((isDeepStrictEqual(wave.enemyGuids, enemies) || legacyApples) && isDeepStrictEqual(wave.spawnTimes, times), "队列波读回 enemyGuids/spawnTimes 与规范编译结果不一致");
                    }
                }
                requireValue(guids(wave.enemyGuids), "每波需1到256个敌人GUID；非空doorQueues可自动编译");
                requireValue(Array.isArray(wave.spawnTimes) && wave.spawnTimes.length === wave.enemyGuids.length && wave.spawnTimes.every((v) => number(v, 0, 86400)), "spawnTimes 必须与 enemyGuids 等长且为 0 到 86400 的整数；保留重复敌人和同时生成");
                if (config.hordeSuper != null && !wave.doorQueues?.length) {
                    const override = wave.superEnemyCount ?? 0;
                    const needed = rules.reduce((sum, rule) => sum + (override < 0 ? 0 : override > 0 ? override : index + 1 >= rule.firstWave && (index + 1 - rule.firstWave) % rule.everyNWaves === 0 ? rule.count : 0), 0);
                    requireValue(needed <= wave.enemyGuids.length, `第${index + 1}波超级敌人需要替换${needed}个原事件，但只有${wave.enemyGuids.length}个；不能追加或截断`);
                }
                total += wave.recipeGuids.length + wave.enemyGuids.length;
            }
        }
    }
    if (config.hordeSmartConfig != null) {
        requireValue(config.gameMode === "Horde", "智能作者参数仅支持Horde");
        if (!authoringRead || config.hordeSmartConfig.version === 1)
            validateSmartSettings(config.hordeSmartConfig);
    }
    requireValue(total <= 32768, "菜谱与敌人总条目数不能超过 32768");
    return config;
}
function validateSmartSettings(value) {
    const object = (v) => !!v && typeof v === "object" && !Array.isArray(v);
    const integer = (v, min, max) => typeof v === "number" && Number.isInteger(v) && v >= min && v <= max;
    requireValue(object(value) && Object.keys(value).every(k => Object.hasOwn(schema.$defs.hordeSmartConfig.properties, k)), "智能参数必须为对象且不能有未知字段");
    requireValue(value.version === 1 && [3, 6, 9].includes(value.waveCount), "智能参数版本须为1，波数须为3/6/9");
    const timing = (v) => integer(v.firstSpawnDelaySeconds, 0, 86400) && integer(v.staggerMinSeconds, 1, 86400) && integer(v.staggerMaxSeconds, v.staggerMinSeconds, 86400);
    requireValue(timing(value), "首怪延迟须0..86400秒，错峰须1..86400且最小值不大于最大值");
    requireValue(Array.isArray(value.players) && value.players.length === 4, "智能参数需要四份人数设置");
    const allowed = ["waveId", "difficultyOffset", "overrideTiming", "firstSpawnDelaySeconds", "staggerMinSeconds", "staggerMaxSeconds", "authoringHash", "sourceHash"];
    for (const player of value.players) {
        requireValue(object(player) && Object.keys(player).every(k => ["difficulty", "waves"].includes(k)) && integer(player.difficulty, 0, 100) && Array.isArray(player.waves) && player.waves.length <= 128, "人数难度须0..100，单波覆盖最多128条");
        const ids = new Set();
        for (const wave of player.waves) {
            requireValue(object(wave) && Object.keys(wave).every(k => allowed.includes(k)) && typeof wave.waveId === "string" && wave.waveId.trim().length > 0 && wave.waveId.length <= 128 && !/[\p{Cc}]/u.test(wave.waveId) && !ids.has(wave.waveId), "单波覆盖须使用唯一波次ID且不能有未知字段");
            ids.add(wave.waveId);
            requireValue(wave.difficultyOffset === undefined || integer(wave.difficultyOffset, -25, 25), "单波难度微调须-25..25");
            requireValue(wave.overrideTiming === undefined || typeof wave.overrideTiming === "boolean", "overrideTiming须布尔值");
            for (const key of ["firstSpawnDelaySeconds", "staggerMinSeconds", "staggerMaxSeconds"])
                requireValue(wave[key] === undefined || integer(wave[key], 0, 86400), "单波时间须为0..86400整数");
            requireValue(!wave.overrideTiming || timing(wave), "单波时间覆盖无效");
            for (const key of ["authoringHash", "sourceHash"])
                requireValue(wave[key] == null || typeof wave[key] === "string" && /^(?:[0-9a-f]{64})?$/.test(wave[key]), "生成指纹须为空或64位小写hex");
        }
    }
}
/** Save-only guard: reading an older double-dish opening must remain possible. */
function validateHordeOpening(config) {
    if (config.gameMode !== "Horde")
        return;
    const doubleDishGuids = new Set(["665f525a4078ed6419ad063d67556adc", "46ad22c225801e14c8ca372c9671ef19"]);
    for (const [p, player] of (config.hordeConfigs ?? []).entries()) {
        for (const [w, wave] of player.waves.entries()) {
            const reject = () => requireValue(false, `${p + 1}P 第 ${w + 1} 波：首只怪不能是需要两道菜的怪；请改为单菜普通怪开场或在 Horde 编辑器修正首怪。`);
            const queues = wave.doorQueues?.filter((row) => row.normalCount + row.level2Count + row.superCount > 0)
                .sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
            if (queues?.length) {
                // The first tick follows the wave-number UI delay. Runtime scans ordinal
                // event order, so each nonzero door's strict prefix-low start can open.
                let earliest = Infinity;
                for (const row of queues) {
                    if (row.startTimeSeconds >= earliest)
                        continue;
                    earliest = row.startTimeSeconds;
                    const dishes = row.normalCount > 0 ? 1 : row.level2Count > 0 ? 2 : config.hordeSuper.recipeCount;
                    if (dishes === 2)
                        reject();
                }
                continue;
            }
            // RunWaves chooses the first eligible array entry. A delayed first tick can
            // make any strict prefix-low time the first spawn; do not inspect only min().
            const replacements = new Map();
            const blocked = new Set();
            let consumed = 0;
            if (config.hordeSuper) {
                const rules = [...(player.superDoorRules ?? [])].sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
                for (const rule of rules) {
                    const override = wave.superEnemyCount ?? 0;
                    const count = override < 0 ? 0 : override > 0 ? override
                        : w + 1 >= rule.firstWave && (w + 1 - rule.firstWave) % rule.everyNWaves === 0 ? rule.count : 0;
                    for (let i = 0; i < count; i++) {
                        if (i)
                            blocked.add(consumed + i);
                        else
                            replacements.set(consumed, config.hordeSuper.recipeCount);
                    }
                    consumed += count;
                }
            }
            let earliest = Infinity;
            for (let i = 0; i < wave.enemyGuids.length; i++) {
                if (blocked.has(i) || wave.spawnTimes[i] >= earliest)
                    continue;
                earliest = wave.spawnTimes[i];
                const dishes = replacements.get(i) ?? (doubleDishGuids.has(wave.enemyGuids[i].toLowerCase()) ? 2 : 1);
                if (dishes === 2)
                    reject();
            }
        }
    }
}
function writableConfig(config) {
    const { enemies: _enemies, ...saved } = config;
    const copy = structuredClone(saved);
    copy.phases = config.gameMode === "Dynamic" ? copy.phases : null;
    copy.hordeConfigs = config.gameMode === "Horde" ? copy.hordeConfigs : null;
    // Canonicalize legacy defaults and backend ordinal sorting without enabling super mode.
    copy.hordeSuper ??= null;
    for (const player of copy.hordeSmartConfig?.players ?? [])
        for (const wave of player.waves) {
            wave.difficultyOffset ??= 0;
            wave.overrideTiming ??= false;
            wave.firstSpawnDelaySeconds ??= 0;
            wave.staggerMinSeconds ??= 0;
            wave.staggerMaxSeconds ??= 0;
            wave.authoringHash ??= "";
            wave.sourceHash ??= "";
        }
    for (const player of copy.hordeConfigs ?? []) {
        player.superDoorRules = (player.superDoorRules ?? []).sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
        for (const wave of player.waves) {
            wave.superEnemyCount ??= 0;
            wave.doorQueues = (wave.doorQueues ?? []).sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
        }
    }
    return copy;
}
async function readConfig(bridge, path) {
    const config = await bridge.get(`/api/level/mode-config?assetPath=${encodeURIComponent(path)}`, 30000);
    if (!config || config.assetPath !== path || !["Campaign", "Dynamic", "Horde"].includes(config.gameMode))
        throw new Error("模式 GET 未返回匹配的 LevelModeConfigDto");
    if (config.gameMode !== "Campaign")
        validateConfig(config, false, true);
    return config;
}
export async function handleModeTool(name, input, bridge) {
    const definition = modeToolDefinitions.find((tool) => tool.name === name);
    requireValue(definition && input && typeof input === "object" && !Array.isArray(input), "未知工具或无效参数对象");
    requireValue(Object.keys(input).every((key) => Object.hasOwn(definition.inputSchema.properties, key)), "包含未知参数");
    if (name === "oc2_get_level_mode_config")
        return await readConfig(bridge, assetPath(input.assetPath));
    if (name === "oc2_preview_horde_smart_config") {
        validateConfig(input.config, true, input.scope === "inspect");
        const config = structuredClone(input.config);
        if (emptySmartProfile(config.hordeSmartConfig))
            config.hordeSmartConfig = null;
        requireValue(config.gameMode === "Horde", "智能生成仅支持Horde");
        validateSmartSettings(input.settings);
        requireValue(["all", "player", "wave", "inspect"].includes(String(input.scope)), "scope须为all/player/wave/inspect");
        requireValue((input.scope === "all" || input.scope === "inspect") || typeof input.playerIndex === "number" && Number.isInteger(input.playerIndex) && input.playerIndex >= 0 && input.playerIndex < 4, "局部生成需要playerIndex(0..3)");
        requireValue(input.scope !== "wave" || typeof input.waveId === "string" && input.waveId.length > 0 && input.waveId.length <= 128, "单波生成需要waveId");
        requireValue(input.recipeGuids == null || Array.isArray(input.recipeGuids) && input.recipeGuids.length <= 256 && input.recipeGuids.every(v => typeof v === "string" && /^[0-9a-fA-F]{32}$/.test(v)), "recipeGuids须有效GUID数组");
        requireValue(input.expectedSourceHash == null || typeof input.expectedSourceHash === "string" && /^(?:[0-9a-f]{64})?$/.test(input.expectedSourceHash), "expectedSourceHash无效");
        const body = { ...structuredClone(input), config };
        requireValue(Buffer.byteLength(JSON.stringify(body), "utf8") <= 2097152, "智能预览JSON超过2MiB");
        const preview = await bridge.post("/api/level/horde-smart-preview", body, 30000);
        requireValue(preview && preview.generatorVersion === 1 && typeof preview.sourceHash === "string" && /^[0-9a-f]{64}$/.test(preview.sourceHash) && Array.isArray(preview.stats) && Array.isArray(preview.warnings), "智能预览响应无效");
        validateConfig(preview.config, true, input.scope === "inspect");
        return preview;
    }
    requireValue(input.confirm === true, "模式写操作必须传 confirm=true");
    let endpoint;
    let body;
    let path;
    let wanted;
    let mode;
    if (name === "oc2_save_level_mode_config") {
        wanted = validateConfig(input.config, true);
        validateHordeOpening(wanted);
        path = wanted.assetPath;
        mode = wanted.gameMode;
        body = writableConfig(wanted);
        requireValue(Buffer.byteLength(JSON.stringify(body), "utf8") <= 2097152, "模式 POST JSON 超过 2 MiB 上限");
        endpoint = "/api/level/mode-config";
    }
    else if (name === "oc2_change_level_mode") {
        path = assetPath(input.assetPath);
        mode = gameMode(input.gameMode);
        requireValue(input.convertHordeObjects === undefined || typeof input.convertHordeObjects === "boolean", "convertHordeObjects 必须为布尔值；仅用户明确同意后才能设为 true");
        body = { assetPath: path, gameMode: mode, convertHordeObjects: input.convertHordeObjects === true };
        endpoint = "/api/level/mode";
    }
    else {
        requireValue(name === "oc2_create_level", "未知模式工具");
        requireValue(typeof input.setName === "string" && /^[a-z0-9_]+$/.test(input.setName) && typeof input.levelId === "string" && /^[a-z0-9_]+$/.test(input.levelId), "setName/levelId 只允许小写字母、数字和下划线");
        mode = input.gameMode === undefined ? "Campaign" : gameMode(input.gameMode);
        body = { setName: input.setName, levelId: input.levelId, gameMode: mode };
        for (const key of ["levelName", "levelNameZH"]) {
            requireValue(input[key] === undefined || typeof input[key] === "string", `${key} 必须为字符串`);
            if (input[key] !== undefined)
                body[key] = input[key];
        }
        endpoint = "/api/level/create";
    }
    // No retries: a lost response can follow a successful Unity save.
    let saved;
    try {
        saved = await bridge.post(endpoint, body, name === "oc2_save_level_mode_config" ? 120000 : 60000);
        if (!saved || typeof saved !== "object" || saved.ok !== true)
            throw new Error("写响应未确认 ok=true");
    }
    catch (error) {
        throw new ModeToolError(`写操作失败或结果未确认；先 GET 模式/详情（创建先查关卡列表），不要自动重试。${error instanceof Error ? error.message : String(error)}`, "WRITE_UNCONFIRMED", "unknown", error instanceof BridgeError ? error.status : 0);
    }
    try {
        if (!path) {
            const levels = await bridge.get(`/api/sets/${encodeURIComponent(String(input.setName))}/levels`, 30000);
            const found = levels.levels?.filter((level) => level.sceneName === input.levelId);
            if (found?.length !== 1)
                throw new Error("创建后未能从列表唯一解析新关卡");
            path = assetPath(found[0].assetPath);
        }
        const readback = await readConfig(bridge, path);
        if (readback.gameMode !== mode)
            throw new Error("模式读回与写入目标不一致");
        if (wanted) {
            const expected = writableConfig(wanted);
            const actual = writableConfig(readback);
            // Missing legacy opt-ins and explicit disabled/null serialize equivalently in Unity.
            expected.hordeSmartConfig ??= null;
            actual.hordeSmartConfig ??= null;
            for (const value of [expected, actual])
                for (const player of value.hordeConfigs ?? [])
                    for (const wave of player.waves)
                        wave.spawnAfterIntro ??= false;
            // Unity's float JSON formatting may retain only seven significant digits.
            for (const key of ["targetRepairSpeed", "targetRepairThreshold"]) {
                const expectedFloat = Math.fround(wanted[key]);
                if (Math.abs(readback[key] - expectedFloat) > Math.max(2 ** -149, Math.abs(expectedFloat) * 1e-6))
                    throw new Error(`${key} 读回不一致`);
                actual[key] = expected[key];
            }
            if (expected.hordeSuper && actual.hordeSuper) {
                for (const key of ["scale", "targetDamage", "kitchenDamage"]) {
                    const expectedFloat = Math.fround(expected.hordeSuper[key]);
                    if (Math.abs(actual.hordeSuper[key] - expectedFloat) > Math.max(2 ** -149, Math.abs(expectedFloat) * 1e-6))
                        throw new Error(`hordeSuper.${key} 读回不一致`);
                    actual.hordeSuper[key] = expected.hordeSuper[key];
                }
            }
            if (!isDeepStrictEqual(actual, expected))
                throw new Error("模式配置读回与写入不一致");
            return { saved, readback, verified: true };
        }
        const detail = await bridge.get(`/api/level?assetPath=${encodeURIComponent(path)}`, 30000);
        if (!detail || detail.levelInfoAssetPath !== path || detail.gameMode !== mode)
            throw new Error("详情读回路径或原生模式不一致");
        return { saved, readback, detail, verified: true };
    }
    catch (error) {
        throw new ModeToolError(`写入已获确认，但读回验证失败；先 GET 模式/详情（创建先查列表），不要再次 POST。${error instanceof Error ? error.message : String(error)}`, "READBACK_FAILED", "acknowledged", error instanceof BridgeError ? error.status : 0);
    }
}
