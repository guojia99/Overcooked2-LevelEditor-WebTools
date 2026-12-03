using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public class HordeSmartPreviewRequestDto
{
    public LevelModeConfigDto config;
    public HordeSmartConfigDto settings;
    public string scope = "all";
    public int playerIndex;
    public string waveId;
    public string[] recipeGuids;
    public string expectedSourceHash;
}

[Serializable]
public class HordeSmartPreviewResponseDto
{
    public LevelModeConfigDto config;
    public HordeSmartWaveStatsDto[] stats;
    public string[] warnings;
    public string sourceHash;
    public int generatorVersion = 1;
}

// Deliberately excludes config: Unity must never walk an optional authoring graph
// while serializing a response wrapper and materialize legacy null opt-in objects.
[Serializable]
public class HordeSmartPreviewEnvelopeDto
{
    public HordeSmartWaveStatsDto[] stats;
    public string[] warnings;
    public string sourceHash;
    public int generatorVersion;
}

[Serializable]
public class HordeSmartWaveStatsDto
{
    public int playerIndex;
    public string waveId;
    public int waveNumber;
    public int difficulty;
    public int doorCount;
    public int normalCount;
    public int level2Count;
    public int superCount;
    public int totalCount;
    public int totalDeliveries;
    public int firstSpawnSeconds;
    public int lastSpawnSeconds;
    public int intervalSeconds;
    public int minSpawnIntervalSeconds;
    public int estimatedSeconds;
    public string authoringHash;
    public string sourceHash;
    public bool manualAdjusted;
    public bool sourceChanged;
}

[Serializable]
public class HordeSmartDoorDto
{
    public string doorPath;
    public bool isSuper;
}

// The scene adapter supplies only a compact, read-only kitchen snapshot to the pure generator.
[Serializable]
public class HordeSmartKitchenDto
{
    public int coreItemCount;
    public int chopCount;
    public int cookerCount;
    public int utensilCount;
    public int plateStackCount;
    public int sinkCount;
    public int plateReturnCount;
    public string fingerprint;
    public string[] warnings;
}

/// <summary>
/// One authoring algorithm for Web, stdio MCP and HTTP MCP. Preview/Generate never save,
/// open scenes, bake carriers, repair dependencies, or modify their input objects.
/// </summary>
public static class LayoutEditorHordeSmartConfig
{
    public const int Version = 1;
    private const int GeneratorRevision = 3;
    private const int MaxSeconds = 86400;
    private const int MaxWaveEnemies = 256;
    private const int DifficultyPerWave = 5;
    private static readonly int[][] DishBudgets = {
        new[] { 3, 4, 5, 5, 6, 8, 8, 10, 15 },
        new[] { 7, 8, 11, 13, 15, 21, 23, 26, 33 },
        new[] { 12, 16, 24, 26, 31, 40, 44, 53, 61 },
        new[] { 17, 23, 32, 36, 42, 57, 62, 75, 84 }
    };
    private static readonly int[][] MonsterBudgets = {
        new[] { 3, 4, 5, 5, 6, 7, 7, 8, 9 },
        new[] { 7, 8, 10, 11, 13, 14, 15, 17, 19 },
        new[] { 12, 14, 17, 19, 22, 25, 28, 31, 35 },
        new[] { 17, 20, 24, 27, 31, 35, 39, 44, 49 }
    };
    private static readonly int[][] SpawnIntervals = {
        new[] { 30, 30, 28, 28, 26, 26, 24, 24, 22 },
        new[] { 22, 22, 20, 20, 18, 18, 16, 16, 14 },
        new[] { 16, 16, 14, 14, 12, 12, 10, 10, 8 },
        new[] { 16, 16, 14, 14, 12, 12, 10, 10, 8 }
    };
    private static readonly int[] MinimumRestSeconds = { 10, 8, 6, 5 };
    private static readonly int[] MaximumRestSeconds = { 25, 22, 20, 18 };
    private static readonly double[][] Level2Ratios = {
        new[] { 0.0, 0, .1, .1, .15, .2, .25, .25, .3 },
        new[] { 0.0, .1, .15, .2, .2, .25, .3, .3, .35 },
        new[] { 0.0, .15, .2, .2, .25, .3, .3, .35, .4 },
        new[] { 0.0, .15, .2, .2, .25, .3, .3, .35, .4 }
    };
    private static readonly double[] PlayerEfficiency = { 1, 1.65, 2.3, 2.6 };

    public static string ToPreviewJson(HordeSmartPreviewResponseDto response)
    {
        if (response == null) return "null";
        var configJson = response.config != null ? LayoutEditorLevelModeStore.ToAuthoringJson(response.config) : "null";
        var envelope = new HordeSmartPreviewEnvelopeDto {
            stats = response.stats, warnings = response.warnings,
            sourceHash = response.sourceHash, generatorVersion = response.generatorVersion
        };
        var json = JsonUtility.ToJson(envelope);
        if (string.IsNullOrEmpty(json) || json.Length < 2 || json[0] != '{' || json[json.Length - 1] != '}')
            throw new InvalidDataException("智能预览响应序列化失败。");
        return "{\"config\":" + configJson + (json.Length == 2 ? "}" : "," + json.Substring(1));
    }

    public static HordeSmartConfigDto Defaults()
    {
        return new HordeSmartConfigDto {
            version = Version, waveCount = 9, firstSpawnDelaySeconds = 5,
            staggerMinSeconds = 2, staggerMaxSeconds = 5,
            players = new[] {
                new HordeSmartPlayerDto { difficulty = 70, waves = new HordeSmartWaveOverrideDto[0] },
                new HordeSmartPlayerDto { difficulty = 80, waves = new HordeSmartWaveOverrideDto[0] },
                new HordeSmartPlayerDto { difficulty = 90, waves = new HordeSmartWaveOverrideDto[0] },
                new HordeSmartPlayerDto { difficulty = 100, waves = new HordeSmartWaveOverrideDto[0] }
            }
        };
    }

    public static string ValidateSettings(HordeSmartConfigDto settings)
    {
        if (settings == null) return null;
        if (settings.version != Version) return "不支持此智能配置版本，请更新编辑器；实际波次仍须保留。";
        if (settings.waveCount != 3 && settings.waveCount != 6 && settings.waveCount != 9)
            return "智能配置仅支持 3、6、9 波。";
        if (!ValidTiming(settings.firstSpawnDelaySeconds, settings.staggerMinSeconds, settings.staggerMaxSeconds))
            return "首怪延迟须为 0–86400 秒，错峰须满足 1 ≤ 最小值 ≤ 最大值 ≤ 86400 秒。";
        if (settings.players == null || settings.players.Length != 4)
            return "智能配置必须包含独立的 1P–4P 四份难度。";
        foreach (var player in settings.players)
        {
            if (player == null || player.difficulty < 0 || player.difficulty > 100)
                return "人数整体难度须为 0–100。";
            if (player.waves == null) return "智能人数配置的 waves 必须为数组，可使用空数组。";
            if (player.waves.Length > 128) return "每个人数最多 128 条智能波次记录。";
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var wave in player.waves)
            {
                if (wave == null || !ValidId(wave.waveId) || !ids.Add(wave.waveId))
                    return "智能波次记录须使用唯一有效的波次 ID。";
                if (wave.difficultyOffset < -25 || wave.difficultyOffset > 25)
                    return "单波难度微调须为 −25～＋25。";
                if (wave.firstSpawnDelaySeconds < 0 || wave.firstSpawnDelaySeconds > MaxSeconds
                    || wave.staggerMinSeconds < 0 || wave.staggerMinSeconds > MaxSeconds
                    || wave.staggerMaxSeconds < 0 || wave.staggerMaxSeconds > MaxSeconds
                    || wave.overrideTiming && !ValidTiming(wave.firstSpawnDelaySeconds, wave.staggerMinSeconds, wave.staggerMaxSeconds))
                    return "单波覆盖的首怪延迟和错峰范围无效。";
                if (!ValidHash(wave.authoringHash) || !ValidHash(wave.sourceHash))
                    return "智能配置指纹须为空或 64 位十六进制 SHA256。";
            }
        }
        return null;
    }

    public static HordeSmartPreviewResponseDto Preview(HordeSmartPreviewRequestDto request)
    {
        if (request == null || request.config == null) throw new ArgumentException("缺少智能预览配置。");
        var path = request.config.assetPath;
        if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/LevelSets/", StringComparison.Ordinal)
            || path.IndexOf("..", StringComparison.Ordinal) >= 0 || path.IndexOf('\\') >= 0)
            throw new ArgumentException("智能预览需要有效 LevelInfoSO 路径。");
        var info = AssetDatabase.LoadAssetAtPath<LevelInfoSO>(path);
        if (info == null || info.levelType.ToString() != "Horde") throw new ArgumentException("目标关卡不是 Horde。");
        var scenePath = LayoutEditorHordeSuperBake.ScenePath(path, info);
        var scene = SceneManager.GetSceneByPath(scenePath);
        if (!scene.IsValid() || !scene.isLoaded || SceneManager.GetActiveScene().path != scenePath)
            throw new InvalidOperationException("请先打开并激活目标 Horde 场景；智能预览不会自动打开或保存场景。");
        var doors = new List<HordeSmartDoorDto>();
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in scene.GetRootGameObjects())
            foreach (var stub in root.GetComponentsInChildren<PseudoPrefabServingStationHordeStub>(true))
            {
                var doorPath = HierarchyPath(stub.transform);
                if (!paths.Add(doorPath)) throw new InvalidOperationException("场景门路径有重名歧义：" + doorPath);
                if (!stub.gameObject.activeInHierarchy)
                    throw new InvalidOperationException("敌群门处于禁用层级，请先启用或移除后保存布局：" + doorPath);
                doors.Add(new HordeSmartDoorDto { doorPath = doorPath, isSuper = LayoutEditorHordeSuperBake.IsSuperDoor(stub.gameObject) });
            }
        var parts = path.Split('/');
        if (parts.Length != 6 || parts[3] != "data") throw new ArgumentException("无效 LevelInfoSO 路径。");
        var catalog = LayoutEditorCatalogApi.ScanRecipes(parts[2]);
        string normalGuid = null, appleGuid = null;
        if (request.scope != "inspect")
        {
            var error = LayoutEditorLevelModeStore.GetQueueEnemyGuids(out normalGuid, out appleGuid);
            if (error != null) throw new InvalidOperationException(error);
        }
        return Generate(request, doors.ToArray(), catalog != null ? catalog.recipes : null, normalGuid, appleGuid, ReadKitchen(scene));
    }

    public static HordeSmartPreviewResponseDto Generate(HordeSmartPreviewRequestDto request,
        HordeSmartDoorDto[] sceneDoors, RecipeEntryDto[] recipes, string normalGuid, string appleGuid)
    {
        return Generate(request, sceneDoors, recipes, normalGuid, appleGuid, null);
    }

    public static HordeSmartPreviewResponseDto Generate(HordeSmartPreviewRequestDto request,
        HordeSmartDoorDto[] sceneDoors, RecipeEntryDto[] recipes, string normalGuid, string appleGuid, HordeSmartKitchenDto kitchen)
    {
        if (request == null || request.config == null || request.config.gameMode != "Horde"
            || request.config.hordeConfigs == null || request.config.hordeConfigs.Length != 4)
            throw new ArgumentException("智能预览需要 Horde 完整 1P–4P 配置。");
        var settings = CloneSettings(request.settings ?? request.config.hordeSmartConfig ?? Defaults());
        var validation = ValidateSettings(settings);
        if (validation != null) throw new ArgumentException(validation);
        var scope = string.IsNullOrEmpty(request.scope) ? "all" : request.scope;
        if (scope != "all" && scope != "player" && scope != "wave" && scope != "inspect") throw new ArgumentException("scope 须为 all、player、wave 或 inspect。");
        if ((scope == "player" || scope == "wave") && (request.playerIndex < 0 || request.playerIndex > 3)) throw new ArgumentException("playerIndex 须为 0–3。");
        if (scope != "inspect" && (!ValidGuid(normalGuid) || !ValidGuid(appleGuid)
            || string.Equals(normalGuid, appleGuid, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("逐门队列需要有效且不同的面包和苹果敌人 GUID。");
        var doors = CopyDoors(sceneDoors);
        var recipeMap = new Dictionary<string, RecipeEntryDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var recipe in recipes ?? new RecipeEntryDto[0])
            if (recipe != null && ValidGuid(recipe.guid) && !recipe.intermediate) recipeMap[recipe.guid] = recipe;
        var candidate = CloneMode(request.config);
        var previousSettings = request.config.hordeSmartConfig;
        var warnings = new List<string>();
        if (kitchen != null && kitchen.warnings != null) warnings.AddRange(kitchen.warnings);
        if (scope == "inspect")
        {
            var actualSuperRecipes = candidate.hordeSuper != null ? candidate.hordeSuper.recipeCount : 5;
            if (actualSuperRecipes < 1 || actualSuperRecipes > 256) throw new ArgumentException("超级怪菜数须为 1–256。");
            warnings.Add("当前显示已有波次；检查不会重新生成、启用运行支持或改动保存的智能参数。");
            return BuildResponse(candidate, settings, doors, recipeMap, kitchen, actualSuperRecipes, warnings, request.expectedSourceHash);
        }
        var authoring = CloneSettings(previousSettings ?? Defaults());
        if (previousSettings != null && previousSettings.version != Version)
            throw new InvalidOperationException("当前智能参数来自不支持的生成器版本，请保留实际波次并更新编辑器。");
        if (scope != "all" && (settings.waveCount != authoring.waveCount
            || settings.firstSpawnDelaySeconds != authoring.firstSpawnDelaySeconds
            || settings.staggerMinSeconds != authoring.staggerMinSeconds || settings.staggerMaxSeconds != authoring.staggerMaxSeconds))
            throw new ArgumentException("公共波数或时间设置发生变化，请使用全部人数范围重新生成。单波时间请使用逐波覆盖。");
        if (scope == "wave" && settings.players[request.playerIndex].difficulty != authoring.players[request.playerIndex].difficulty)
            throw new ArgumentException("人数整体难度变化请重新生成该人数；单波调整请使用难度微调。");
        if (scope == "all")
        {
            authoring = CloneSettings(settings);
            if (previousSettings != null && previousSettings.waveCount != settings.waveCount)
            {
                foreach (var player in authoring.players) player.waves = new HordeSmartWaveOverrideDto[0];
                warnings.Add("波数已改变，单波微调和时间覆盖已重置；本次将整体重建波次。");
            }
        }
        else if (scope == "player") authoring.players[request.playerIndex] = ClonePlayer(settings.players[request.playerIndex]);
        candidate.hordeSmartConfig = authoring;
        if (candidate.hordeSuper == null) candidate.hordeSuper = new HordeSuperConfigDto();
        var superRecipeCount = candidate.hordeSuper.recipeCount;
        if (superRecipeCount < 1 || superRecipeCount > 256) throw new ArgumentException("超级怪菜数须为 1–256。");
        for (var p = 0; p < 4; p++)
        {
            var player = candidate.hordeConfigs[p];
            if (player == null || player.waves == null || player.waves.Length == 0 || player.waves.Length > 128)
                throw new ArgumentException((p + 1) + "P 缺少有效波次。");
            if (scope != "all" && p != request.playerIndex) continue;
            var count = scope == "all" ? settings.waveCount : player.waves.Length;
            if (count != 3 && count != 6 && count != 9)
                throw new ArgumentException("局部生成只支持已有 3、6、9 波方案，请先整体生成。");
            var target = scope == "all" ? new HordeWaveDto[count] : player.waves;
            var found = scope != "wave";
            var previousGeneratedCount = 0;
            var previousGeneratedDeliveries = 0;
            var previousGeneratedDifficulty = -1;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var w = 0; w < count; w++)
            {
                var oldWave = w < player.waves.Length ? player.waves[w] : null;
                var id = oldWave != null && ValidId(oldWave.id) ? oldWave.id : "wave_" + (w + 1);
                if (!ids.Add(id)) throw new ArgumentException((p + 1) + "P 波次 ID 重复。");
                if (scope == "wave" && id != request.waveId) continue;
                found = true;
                var previousRecord = Find(previousSettings, p, id);
                if (oldWave != null && previousRecord != null && !string.IsNullOrEmpty(previousRecord.authoringHash)
                    && WaveHash(oldWave) != previousRecord.authoringHash)
                    warnings.Add((p + 1) + "P 第 " + (w + 1) + " 波已手动调整，本次候选将替换该波。");
                var record = Find(settings, p, id);
                if (scope == "all" && previousSettings != null && previousSettings.waveCount != settings.waveCount) record = null;
                var menus = oldWave != null && oldWave.recipeGuids != null && oldWave.recipeGuids.Length > 0
                    ? (string[])oldWave.recipeGuids.Clone() : request.recipeGuids != null ? (string[])request.recipeGuids.Clone() : null;
                var average = RecipeSeconds(menus, recipeMap, true);
                var difficulty = WaveDifficulty(settings.players[p].difficulty, record != null ? record.difficultyOffset : 0, w);
                var previousDifficulty = previousGeneratedDifficulty;
                if (scope == "wave")
                {
                    for (var priorIndex = 0; priorIndex < w; priorIndex++)
                    {
                        if (player.waves[priorIndex] == null) continue;
                        var priorRecord = Find(settings, p, player.waves[priorIndex].id);
                        var priorOffset = priorRecord != null ? priorRecord.difficultyOffset : 0;
                        previousDifficulty = Math.Max(previousDifficulty,
                            WaveDifficulty(settings.players[p].difficulty, priorOffset, priorIndex));
                    }
                }
                if (previousDifficulty >= 0) difficulty = Math.Max(difficulty, previousDifficulty);
                var delay = record != null && record.overrideTiming ? record.firstSpawnDelaySeconds : settings.firstSpawnDelaySeconds;
                var min = record != null && record.overrideTiming ? record.staggerMinSeconds : settings.staggerMinSeconds;
                var max = record != null && record.overrideTiming ? record.staggerMaxSeconds : settings.staggerMaxSeconds;
                var stage = Stage(count, w);
                var previousCount = previousGeneratedCount;
                var previousDeliveries = previousGeneratedDeliveries;
                if (scope == "wave" && w > 0 && player.waves[w - 1] != null && player.waves[w - 1].enemyGuids != null)
                {
                    previousCount = player.waves[w - 1].enemyGuids.Length;
                    previousDeliveries = WaveDeliveryCount(player.waves[w - 1], superRecipeCount, player, w,
                        candidate.hordeSuper != null, candidate.enemies);
                }
                var source = WaveSource(doors, menus, average, kitchen, superRecipeCount, p, w, count, difficulty,
                    delay, min, max, previousCount, previousDeliveries);
                var wave = BuildWave(id, menus, doors, normalGuid, appleGuid, p, stage, w, count, previousCount,
                    previousDeliveries, difficulty, delay, min, max, superRecipeCount, average, kitchen, warnings);
                if (scope == "wave" && w + 1 < player.waves.Length && player.waves[w + 1] != null
                    && player.waves[w + 1].enemyGuids != null && wave.enemyGuids.Length >= player.waves[w + 1].enemyGuids.Length)
                    throw new InvalidOperationException((p + 1) + "P 第 " + (w + 1) + " 波单独重生成会破坏后续波次递增，请改为重生成当前人数或全部人数。");
                target[w] = wave;
                previousGeneratedCount = wave.enemyGuids.Length;
                previousGeneratedDeliveries = WaveDeliveryCount(wave, superRecipeCount, player, w + 1,
                    candidate.hordeSuper != null, candidate.enemies);
                previousGeneratedDifficulty = difficulty;
                var savedRecord = record != null ? CloneRecord(record) : new HordeSmartWaveOverrideDto { waveId = id };
                savedRecord.authoringHash = WaveHash(wave);
                savedRecord.sourceHash = source;
                ReplaceRecord(authoring.players[p], savedRecord);
            }
            if (!found) throw new ArgumentException("未找到目标波次 ID：" + request.waveId);
            player.waves = target;
            if (scope == "all") RemoveOrphanRecords(authoring.players[p], target);
        }
        if (!HasSuper(doors)) warnings.Add("场景没有超级门；中后段将由普通怪与二级怪构成递进组合。");
        return BuildResponse(candidate, authoring, doors, recipeMap, kitchen, superRecipeCount, warnings, request.expectedSourceHash);
    }

    private static HordeSmartPreviewResponseDto BuildResponse(LevelModeConfigDto candidate, HordeSmartConfigDto authoring,
        HordeSmartDoorDto[] doors, Dictionary<string, RecipeEntryDto> recipeMap, HordeSmartKitchenDto kitchen,
        int superRecipeCount, List<string> warnings, string expectedSourceHash)
    {
        var stats = new List<HordeSmartWaveStatsDto>();
        var sources = new List<string>();
        var entries = 0;
        for (var p = 0; p < 4; p++)
        {
            if (candidate.hordeConfigs[p] == null || candidate.hordeConfigs[p].waves == null
                || candidate.hordeConfigs[p].waves.Length == 0 || candidate.hordeConfigs[p].waves.Length > 128)
                throw new ArgumentException((p + 1) + "P 缺少有效波次。");
            for (var w = 0; w < candidate.hordeConfigs[p].waves.Length; w++)
            {
                var wave = candidate.hordeConfigs[p].waves[w];
                if (wave == null) throw new ArgumentException("波次不能为空。");
                entries += (wave.recipeGuids != null ? wave.recipeGuids.Length : 0) + (wave.enemyGuids != null ? wave.enemyGuids.Length : 0);
                var stat = Statistics(wave, p, w, candidate.hordeConfigs[p].waves.Length, authoring, doors, recipeMap,
                    kitchen, superRecipeCount, candidate.hordeConfigs[p], candidate.hordeSuper != null, candidate.enemies);
                stats.Add(stat);
                sources.Add(p + ":" + wave.id + ":" + stat.sourceHash);
            }
        }
        // A local re-generation still returns the whole candidate. Its freshness ticket must
        // cover every wave's inputs, including waves generated in earlier preview operations.
        var sourceHash = Hash(string.Join("|", sources.ToArray()));
        if (!string.IsNullOrEmpty(expectedSourceHash) && sourceHash != expectedSourceHash)
            throw new InvalidOperationException("生成依据已变化，请重新生成候选后再应用。");
        if (entries > 32768) throw new ArgumentException("整份配置菜谱与敌人总条目超过 32768，请减少波数或菜单条目。");
        if (Encoding.UTF8.GetByteCount(LayoutEditorLevelModeStore.ToJson(candidate)) > LayoutEditorLevelModeStore.MaxJsonBytes)
            throw new ArgumentException("智能候选超过 2 MiB，请减少菜单条目或门数量。");
        return new HordeSmartPreviewResponseDto { config = candidate, stats = stats.ToArray(), warnings = Unique(warnings), sourceHash = sourceHash };
    }

    public static string WaveHash(HordeWaveDto wave)
    {
        if (wave == null) return Hash("null");
        var text = new StringBuilder();
        Append(text, wave.intervalSeconds); Append(text, wave.spawnAfterIntro ? 1 : 0); Append(text, wave.superEnemyCount);
        AppendStrings(text, wave.recipeGuids);
        if (wave.doorQueues != null && wave.doorQueues.Length > 0)
        {
            var rows = (HordeDoorQueueDto[])wave.doorQueues.Clone();
            Array.Sort(rows, delegate(HordeDoorQueueDto a, HordeDoorQueueDto b) { return string.Compare(a != null ? a.doorPath : null, b != null ? b.doorPath : null, StringComparison.Ordinal); });
            foreach (var row in rows)
            {
                if (row == null) { Append(text, "null"); continue; }
                Append(text, row.doorPath); Append(text, row.normalCount); Append(text, row.level2Count); Append(text, row.superCount);
                Append(text, row.startTimeSeconds); Append(text, row.intervalSeconds);
            }
        }
        else { AppendStrings(text, wave.enemyGuids); if (wave.spawnTimes != null) foreach (var time in wave.spawnTimes) Append(text, time); }
        return Hash(text.ToString());
    }

    private static HordeWaveDto BuildWave(string id, string[] menus, HordeSmartDoorDto[] doors, string normalGuid, string appleGuid,
        int p, int stage, int waveIndex, int waveCount, int previousWaveCount, int previousWaveDeliveries,
        int difficulty, int delay, int minGap, int maxGap, int superRecipes,
        double recipeSeconds, HordeSmartKitchenDto kitchen, List<string> warnings)
    {
        var quantity = .6 + .008 * difficulty;
        var speed = .7 + .006 * difficulty;
        var progressionStep = p + 1;
        var desiredDeliveries = (int)Math.Round(DishBudgets[p][stage] * quantity, MidpointRounding.AwayFromZero)
            + waveIndex * progressionStep;
        var desiredMonsters = (int)Math.Round(MonsterBudgets[p][stage] * quantity, MidpointRounding.AwayFromZero)
            + waveIndex * progressionStep;
        var complexity = Math.Max(.75, Math.Min(2.5, recipeSeconds / 30));
        var kitchenFactor = kitchen != null && kitchen.coreItemCount > 0 && kitchen.cookerCount > 0
            ? 1 + .12 * Math.Max(0, p + 1 - kitchen.cookerCount) / (p + 1) : 1;
        var interval = Math.Max(2, (int)Math.Ceiling(SpawnIntervals[p][stage] * complexity * kitchenFactor / speed));
        var restRange = MaximumRestSeconds[p] - MinimumRestSeconds[p];
        var restBase = MaximumRestSeconds[p] - (int)Math.Round(restRange * waveIndex / (double)Math.Max(1, waveCount - 1), MidpointRounding.AwayFromZero);
        var rest = Clamp((int)Math.Ceiling(restBase * complexity / speed), MinimumRestSeconds[p], MaximumRestSeconds[p]);
        var queues = new HordeDoorQueueDto[doors.Length];
        var start = (long)delay;
        for (var rank = 0; rank < doors.Length; rank++)
        {
            var index = (waveIndex + rank) % doors.Length;
            if (rank > 0) start += minGap + Stable("stagger:" + waveIndex + ":" + doors[index].doorPath) % ((long)maxGap - minGap + 1);
            if (start > MaxSeconds) throw new ArgumentException("门间错峰使最后一扇门首怪超过 86400 秒，请缩短延迟或错峰。");
            queues[index] = new HordeDoorQueueDto { doorPath = doors[index].doorPath, startTimeSeconds = (int)start, intervalSeconds = interval };
        }
        var quality = .5 + difficulty / 100.0;
        var superDoors = new List<int>();
        for (var d = 0; d < doors.Length; d++) if (doors[d].isSuper) superDoors.Add(d);
        var superDesired = 0;
        // Every third wave is a super milestone. Higher player counts get a small,
        // bounded increase, while the 1P finale gets one extra only at high difficulty.
        if (superDoors.Count > 0 && (waveIndex + 1) % 3 == 0)
        {
            superDesired = 1;
            if (p >= 2) superDesired++;
            if (p == 3 && stage >= 6) superDesired++;
            if (p == 0 && stage == 8 && difficulty >= 85) superDesired++;
        }
        var level2Desired = (int)Math.Round(MonsterBudgets[p][stage] * Level2Ratios[p][stage] * quality * quantity, MidpointRounding.AwayFromZero);
        if (stage >= 1) level2Desired = Math.Max(1, level2Desired);
        var specialCount = level2Desired + superDesired;
        // Budgets count completed dishes. A level-2 slot costs one extra dish and a
        // super slot costs recipeCount - 1 extra dishes beyond its enemy event.
        var specialDeliveryPremium = level2Desired + superDesired * (superRecipes - 1);
        var count = Math.Max(desiredMonsters, specialCount + 1);
        count = Math.Max(count, desiredDeliveries - specialDeliveryPremium);
        if (previousWaveCount > 0) count = Math.Max(count, previousWaveCount + 1);
        if (previousWaveDeliveries > 0) count = Math.Max(count, previousWaveDeliveries + 1 - specialDeliveryPremium);
        // Every detected door is an active spawn lane, including on early low-budget waves.
        var requestedMonsterCount = count;
        count = Math.Max(count, doors.Length);
        if (doors.Length > requestedMonsterCount)
            warnings.Add((p + 1) + "P 第 " + (waveIndex + 1) + " 波：为保证每扇门至少出 1 只怪，总怪数提高到 " + doors.Length + " 只。");
        count = Math.Min(MaxWaveEnemies, count);
        if (count < specialCount + 1)
        {
            level2Desired = Math.Min(level2Desired, Math.Max(0, count - superDesired - 1));
            superDesired = Math.Min(superDesired, Math.Max(0, count - level2Desired - 1));
        }
        var requiredLevel2ForProgression = previousWaveDeliveries + 1 - count - superDesired * (superRecipes - 1);
        if (previousWaveDeliveries > 0 && requiredLevel2ForProgression > level2Desired)
            level2Desired = Math.Min(Math.Max(0, count - superDesired - 1), requiredLevel2ForProgression);

        // Runtime scans ordinal paths on each frame. Every strict start-time
        // minimum can open the wave, including after a late frame.
        var openingMinimum = int.MaxValue;
        var canOpen = new bool[queues.Length];
        for (var d = 0; d < queues.Length; d++)
        {
            if (queues[d].startTimeSeconds >= openingMinimum) continue;
            openingMinimum = queues[d].startTimeSeconds;
            canOpen[d] = true;
        }
        var openingNormalCount = 0;
        var assignedSpecials = 0;
        var countForDoorCoverage = 0;
        var active = new List<int>();
        while (true)
        {
            foreach (var row in queues)
            {
                row.normalCount = 0;
                row.level2Count = 0;
                row.superCount = 0;
            }
            var superOffset = waveIndex % Math.Max(1, superDoors.Count);
            for (var n = 0; n < superDesired; n++)
            {
                var index = -1;
                var bestCost = int.MaxValue;
                for (var step = 0; step < superDoors.Count; step++)
                {
                    var candidate = superDoors[(superOffset + n + step) % superDoors.Count];
                    var row = queues[candidate];
                    var needsNormal = canOpen[candidate] && superRecipes == 2 && row.normalCount == 0;
                    var extraSlots = (row.normalCount + row.superCount > 0 ? 1 : 0) + (needsNormal ? 1 : 0);
                    // Non-two-dish supers can safely fill opener lanes, leaving
                    // non-opening empty lanes available to level-2 enemies.
                    var cost = extraSlots * 2 + (canOpen[candidate] && superRecipes != 2 ? 0 : 1);
                    if (cost >= bestCost) continue;
                    index = candidate;
                    bestCost = cost;
                }
                queues[index].superCount++;
                if (canOpen[index] && superRecipes == 2) queues[index].normalCount = 1;
            }
            for (var n = 0; n < level2Desired; n++)
            {
                var offset = (waveIndex + n) % queues.Length;
                var index = -1;
                var bestCost = int.MaxValue;
                for (var step = 0; step < queues.Length; step++)
                {
                    var candidate = (offset + step) % queues.Length;
                    var row = queues[candidate];
                    var needsNormal = canOpen[candidate] && row.normalCount == 0;
                    var cost = (row.normalCount + row.level2Count + row.superCount > 0 ? 1 : 0) + (needsNormal ? 1 : 0);
                    if (cost >= bestCost) continue;
                    index = candidate;
                    bestCost = cost;
                }
                queues[index].level2Count++;
                if (canOpen[index]) queues[index].normalCount = 1;
            }
            active.Clear();
            openingNormalCount = 0;
            for (var d = 0; d < queues.Length; d++)
            {
                openingNormalCount += queues[d].normalCount;
                if (queues[d].normalCount + queues[d].level2Count + queues[d].superCount > 0) active.Add(d);
            }
            assignedSpecials = level2Desired + superDesired;
            countForDoorCoverage = assignedSpecials + openingNormalCount + queues.Length - active.Count;
            if (countForDoorCoverage <= MaxWaveEnemies) break;
            var excess = countForDoorCoverage - MaxWaveEnemies;
            if (superDesired > 1)
            {
                superDesired -= Math.Min(excess, superDesired - 1);
                continue;
            }
            var minimumLevel2 = stage >= 1 ? 1 : 0;
            if (level2Desired > minimumLevel2)
            {
                level2Desired -= Math.Min(excess, level2Desired - minimumLevel2);
                continue;
            }
            throw new ArgumentException("当前门数与双菜超级首怪需要超过 256 只怪，无法同时覆盖全部窗口。请减少窗口数量，或将超级送菜次数改为非 2。");
        }
        count = Math.Min(MaxWaveEnemies, Math.Max(count, countForDoorCoverage));
        var normalRemaining = count - assignedSpecials - openingNormalCount;
        var targetActiveDoors = queues.Length;
        for (var step = 0; active.Count < targetActiveDoors; step++)
        {
            var index = (waveIndex + step) % queues.Length;
            if (queues[index].normalCount + queues[index].level2Count + queues[index].superCount > 0) continue;
            queues[index].normalCount++;
            normalRemaining--;
            active.Add(index);
        }
        for (var n = 0; n < normalRemaining; n++)
            queues[active[(waveIndex + n) % active.Count]].normalCount++;
        specialDeliveryPremium = level2Desired + superDesired * (superRecipes - 1);
        if (count == MaxWaveEnemies && (desiredMonsters > count || desiredDeliveries > count + specialDeliveryPremium))
            warnings.Add((p + 1) + "P 第 " + (waveIndex + 1) + " 波已达 256 只上限，本档菜量可能超过目标。");
        var guids = new string[count];
        var times = new int[count];
        var cursor = 0;
        foreach (var row in queues)
            for (var k = 0; k < row.normalCount + row.level2Count + row.superCount; k++)
            {
                var time = (long)row.startTimeSeconds + (long)k * row.intervalSeconds;
                if (time > MaxSeconds) throw new ArgumentException("逐门最后出怪时间超过 86400 秒，请缩短延迟或错峰。");
                guids[cursor] = k < row.normalCount ? normalGuid : appleGuid;
                times[cursor++] = (int)time;
            }
        return new HordeWaveDto { id = id, intervalSeconds = rest, recipeGuids = menus, enemyGuids = guids,
            spawnTimes = times, doorQueues = queues, superEnemyCount = 0, spawnAfterIntro = true };
    }

    private static HordeSmartWaveStatsDto Statistics(HordeWaveDto wave, int p, int w, int count,
        HordeSmartConfigDto settings, HordeSmartDoorDto[] doors, Dictionary<string, RecipeEntryDto> recipes,
        HordeSmartKitchenDto kitchen, int superRecipes, HordePlayerConfigDto player, bool superEnabled,
        IngredientEntryDto[] enemyCatalog)
    {
        var record = Find(settings, p, wave.id);
        var difficulty = WaveDifficulty(settings.players[p].difficulty, record != null ? record.difficultyOffset : 0, w);
        for (var priorIndex = 0; priorIndex < w && priorIndex < player.waves.Length; priorIndex++)
        {
            var priorWave = player.waves[priorIndex];
            if (priorWave == null) continue;
            var priorRecord = Find(settings, p, priorWave.id);
            var priorOffset = priorRecord != null ? priorRecord.difficultyOffset : 0;
            difficulty = Math.Max(difficulty, WaveDifficulty(settings.players[p].difficulty, priorOffset, priorIndex));
        }
        var delay = record != null && record.overrideTiming ? record.firstSpawnDelaySeconds : settings.firstSpawnDelaySeconds;
        var min = record != null && record.overrideTiming ? record.staggerMinSeconds : settings.staggerMinSeconds;
        var max = record != null && record.overrideTiming ? record.staggerMaxSeconds : settings.staggerMaxSeconds;
        var average = RecipeSeconds(wave.recipeGuids, recipes, false);
        var hash = WaveHash(wave);
        var previousCount = w > 0 && player.waves != null && w - 1 < player.waves.Length ? WaveCount(player.waves[w - 1]) : 0;
        var previousDeliveries = w > 0 && player.waves != null && w - 1 < player.waves.Length
            ? WaveDeliveryCount(player.waves[w - 1], superRecipes, player, w, superEnabled, enemyCatalog) : 0;
        var source = WaveSource(doors, wave.recipeGuids, average, kitchen, superRecipes, p, w, count, difficulty,
            delay, min, max, previousCount, previousDeliveries);
        var stats = new HordeSmartWaveStatsDto { playerIndex = p, waveId = wave.id, waveNumber = w + 1,
            difficulty = difficulty, intervalSeconds = wave.intervalSeconds, authoringHash = hash, sourceHash = source,
            manualAdjusted = record != null && !string.IsNullOrEmpty(record.authoringHash) && record.authoringHash != hash,
            sourceChanged = record != null && !string.IsNullOrEmpty(record.sourceHash) && record.sourceHash != source,
            firstSpawnSeconds = int.MaxValue, minSpawnIntervalSeconds = int.MaxValue };
        if (wave.doorQueues != null)
            foreach (var row in wave.doorQueues)
            {
                if (row == null) continue;
                var n = row.normalCount + row.level2Count + row.superCount;
                if (n <= 0) continue;
                stats.doorCount++; stats.normalCount += row.normalCount; stats.level2Count += row.level2Count; stats.superCount += row.superCount;
                stats.firstSpawnSeconds = Math.Min(stats.firstSpawnSeconds, row.startTimeSeconds);
                stats.lastSpawnSeconds = Math.Max(stats.lastSpawnSeconds, row.startTimeSeconds + (n - 1) * row.intervalSeconds);
                stats.minSpawnIntervalSeconds = Math.Min(stats.minSpawnIntervalSeconds, row.intervalSeconds);
            }
        if (stats.doorCount == 0)
        {
            stats.totalCount = wave.enemyGuids != null ? wave.enemyGuids.Length : 0;
            var reserved = 0;
            if (superEnabled && wave.superEnemyCount >= 0 && player.superDoorRules != null)
                foreach (var rule in player.superDoorRules)
                {
                    if (rule == null) continue;
                    var hit = rule.everyNWaves > 0 && w + 1 >= rule.firstWave && (w + 1 - rule.firstWave) % rule.everyNWaves == 0;
                    reserved += Math.Max(0, wave.superEnemyCount > 0 ? wave.superEnemyCount : hit ? rule.count : 0);
                }
            stats.superCount = Math.Min(stats.totalCount, reserved);
            for (var e = stats.superCount; e < stats.totalCount; e++)
                if (NativeDishes(wave.enemyGuids[e], enemyCatalog) == 2) stats.level2Count++;
                else stats.normalCount++;
            if (wave.spawnTimes != null) foreach (var time in wave.spawnTimes)
            { stats.firstSpawnSeconds = Math.Min(stats.firstSpawnSeconds, time); stats.lastSpawnSeconds = Math.Max(stats.lastSpawnSeconds, time); }
        }
        else stats.totalCount = stats.normalCount + stats.level2Count + stats.superCount;
        stats.totalDeliveries = stats.normalCount + stats.level2Count * 2 + stats.superCount * superRecipes;
        if (stats.firstSpawnSeconds == int.MaxValue) stats.firstSpawnSeconds = 0;
        if (stats.minSpawnIntervalSeconds == int.MaxValue) stats.minSpawnIntervalSeconds = 0;
        stats.estimatedSeconds = (int)Math.Ceiling(Math.Max(stats.lastSpawnSeconds,
            stats.firstSpawnSeconds + stats.totalDeliveries * average / PlayerEfficiency[p])) + Math.Max(0, wave.intervalSeconds);
        return stats;
    }

    private static int WaveCount(HordeWaveDto wave)
    {
        if (wave == null) return 0;
        if (wave.doorQueues != null && wave.doorQueues.Length > 0)
        {
            var count = 0;
            foreach (var row in wave.doorQueues)
                if (row != null) count += row.normalCount + row.level2Count + row.superCount;
            return count;
        }
        return wave.enemyGuids != null ? wave.enemyGuids.Length : 0;
    }

    private static int WaveDeliveryCount(HordeWaveDto wave, int superRecipes, HordePlayerConfigDto player,
        int waveNumber, bool superEnabled, IngredientEntryDto[] enemyCatalog)
    {
        if (wave == null) return 0;
        if (wave.doorQueues != null && wave.doorQueues.Length > 0)
        {
            var deliveries = 0;
            foreach (var row in wave.doorQueues)
                if (row != null) deliveries += row.normalCount + row.level2Count * 2 + row.superCount * superRecipes;
            return deliveries;
        }
        var enemyCount = wave.enemyGuids != null ? wave.enemyGuids.Length : 0;
        var reservedSupers = 0;
        if (superEnabled && wave.superEnemyCount >= 0 && player != null && player.superDoorRules != null)
            foreach (var rule in player.superDoorRules)
            {
                if (rule == null) continue;
                var hit = rule.everyNWaves > 0 && waveNumber >= rule.firstWave
                    && (waveNumber - rule.firstWave) % rule.everyNWaves == 0;
                reservedSupers += Math.Max(0, wave.superEnemyCount > 0 ? wave.superEnemyCount : hit ? rule.count : 0);
            }
        reservedSupers = Math.Min(enemyCount, reservedSupers);
        var totalDeliveries = reservedSupers * superRecipes;
        for (var i = reservedSupers; i < enemyCount; i++) totalDeliveries += NativeDishes(wave.enemyGuids[i], enemyCatalog);
        return totalDeliveries;
    }

    private static string WaveSource(HordeSmartDoorDto[] doors, string[] menus, double average,
        HordeSmartKitchenDto kitchen, int superRecipes, int p, int w, int count, int difficulty, int delay, int min, int max,
        int previousWaveCount, int previousWaveDeliveries)
    {
        var text = new StringBuilder();
        Append(text, Version); Append(text, GeneratorRevision); Append(text, p); Append(text, w); Append(text, count); Append(text, difficulty);
        Append(text, delay); Append(text, min); Append(text, max); Append(text, superRecipes);
        Append(text, previousWaveCount); Append(text, previousWaveDeliveries);
        Append(text, average.ToString("R", CultureInfo.InvariantCulture)); AppendStrings(text, menus);
        foreach (var door in doors) { Append(text, door.doorPath); Append(text, door.isSuper ? 1 : 0); }
        if (kitchen != null)
        {
            Append(text, kitchen.coreItemCount); Append(text, kitchen.chopCount); Append(text, kitchen.cookerCount);
            Append(text, kitchen.utensilCount); Append(text, kitchen.plateStackCount); Append(text, kitchen.sinkCount);
            Append(text, kitchen.plateReturnCount); Append(text, kitchen.fingerprint);
        }
        return Hash(text.ToString());
    }

    private static double RecipeSeconds(string[] menus, Dictionary<string, RecipeEntryDto> recipes, bool strict)
    {
        if (menus == null || menus.Length == 0 || menus.Length > 256)
        {
            if (strict) throw new ArgumentException("每波须选择 1–256 条有效菜谱，可先配置统一菜谱。");
            return 30;
        }
        var sum = 0.0;
        foreach (var guid in menus)
        {
            RecipeEntryDto recipe;
            if (!ValidGuid(guid) || !recipes.TryGetValue(guid, out recipe))
            {
                if (strict) throw new ArgumentException("菜谱目录中未找到菜单 GUID：" + guid);
                sum += 30; continue;
            }
            var ingredients = recipe.ingredientCount > 0 ? recipe.ingredientCount : recipe.ingredients != null && recipe.ingredients.Length > 0 ? recipe.ingredients.Length : 1;
            var steps = Math.Max(0, recipe.cookingStepCount);
            if (steps == 0 && !string.IsNullOrEmpty(recipe.cookingStep)) steps = 1;
            sum += ingredients * 9.2 + steps * 10.6 + 5.1;
        }
        return sum / menus.Length; // repeated GUIDs deliberately retain their random-selection weight
    }

    private static HordeSmartKitchenDto ReadKitchen(Scene scene)
    {
        var result = new HordeSmartKitchenDto();
        var facts = new List<string>();
        foreach (var root in scene.GetRootGameObjects())
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                if (!transform.gameObject.activeInHierarchy) continue;
                var stub = transform.GetComponent<PseudoPrefabStub>();
                var so = stub != null ? stub.pseudoPrefabSO : null;
                var name = so != null && !string.IsNullOrEmpty(so.prefabName) ? so.prefabName : transform.name;
                var lower = name.ToLowerInvariant();
                var relevant = false;
                if (lower.Contains("choppingcounter") || lower.Contains("guillotine")) { result.chopCount++; relevant = true; }
                if (lower == "cooker" || lower.Contains("oven") || lower.Contains("fryingstation") || lower.Contains("barbeque") || lower.Contains("campfire"))
                { result.cookerCount++; relevant = true; }
                if (lower.Contains("fryingpan") || lower.Contains("utensil") || lower.Contains("mixerbowl") || lower.Contains("steamer")
                    || lower.Contains("saucepan") || lower.Contains("pot") || lower.Contains("wok") || lower.Contains("griddle"))
                { result.utensilCount++; relevant = true; }
                if (lower.Contains("clean") && lower.Contains("stack")) { result.plateStackCount++; relevant = true; }
                if (lower.Contains("sink")) { result.sinkCount++; relevant = true; }
                if (lower.Contains("return")) { result.plateReturnCount++; relevant = true; }
                if (!relevant) continue;
                result.coreItemCount++;
                var pos = transform.position;
                facts.Add(HierarchyPath(transform) + ":" + name + ":" + pos.x.ToString("R", CultureInfo.InvariantCulture)
                    + ":" + pos.y.ToString("R", CultureInfo.InvariantCulture) + ":" + pos.z.ToString("R", CultureInfo.InvariantCulture)
                    + ":" + UtensilTimingFacts(transform.gameObject));
            }
        facts.Sort(StringComparer.Ordinal);
        result.fingerprint = Hash(string.Join("|", facts.ToArray()));
        var warnings = new List<string>();
        if (result.coreItemCount == 0) warnings.Add("厨房设备信息不足，当前按菜谱工序线性估时。");
        if (result.plateStackCount == 0 && (result.sinkCount == 0 || result.plateReturnCount == 0))
            warnings.Add("未识别到完整餐具循环，请检查干净餐具供给或回收台与水槽。");
        result.warnings = warnings.ToArray();
        return result;
    }

    private static string UtensilTimingFacts(GameObject go)
    {
        var facts = new List<string>();
        var utensil = go.GetComponent<PseudoPrefabCookingUtensilStub>();
        if (utensil != null) facts.Add("capacity=" + utensil.capacity.ToString(CultureInfo.InvariantCulture));
        foreach (var component in go.GetComponents<Component>())
        {
            if (component == null || component.GetType().Name != "UtensilTimingConfig") continue;
            foreach (var name in new[] { "m_cookTime", "m_burnTime", "m_mixTime", "m_overMixTime" })
            {
                var field = component.GetType().GetField(name, System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (field != null) facts.Add(name + "=" + Convert.ToString(field.GetValue(component), CultureInfo.InvariantCulture));
            }
        }
        foreach (var tag in go.GetComponents<SpecificPseudoPrefabTag>())
            if (!string.IsNullOrEmpty(tag.prefabTag) && tag.prefabTag.StartsWith("UtensilTiming|", StringComparison.Ordinal))
                facts.Add(tag.prefabTag);
        facts.Sort(StringComparer.Ordinal);
        return string.Join("|", facts.ToArray());
    }

    private static HordeSmartDoorDto[] CopyDoors(HordeSmartDoorDto[] sceneDoors)
    {
        if (sceneDoors == null || sceneDoors.Length == 0 || sceneDoors.Length > 256)
            throw new ArgumentException("智能配置需要 1–256 个已保存的真实 Horde 门。");
        var result = new HordeSmartDoorDto[sceneDoors.Length];
        var paths = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < result.Length; i++)
        {
            var door = sceneDoors[i];
            if (door == null || !LayoutEditorHordeSuperBake.ValidDoorPath(door.doorPath) || !paths.Add(door.doorPath))
                throw new ArgumentException("场景门路径须有效且唯一。");
            result[i] = new HordeSmartDoorDto { doorPath = door.doorPath, isSuper = door.isSuper };
        }
        Array.Sort(result, delegate(HordeSmartDoorDto a, HordeSmartDoorDto b) { return string.Compare(a.doorPath, b.doorPath, StringComparison.Ordinal); });
        return result;
    }

    private static LevelModeConfigDto CloneMode(LevelModeConfigDto mode)
    {
        // Unity's inline serializer can materialize null references on its input, not
        // just in the resulting JSON. Preserve opt-in state before either operation.
        return LayoutEditorLevelModeStore.ParseAuthoringJson(LayoutEditorLevelModeStore.ToAuthoringJson(mode));
    }

    private static HordeSmartConfigDto CloneSettings(HordeSmartConfigDto settings)
    { return JsonUtility.FromJson<HordeSmartConfigDto>(JsonUtility.ToJson(settings)); }
    private static HordeSmartPlayerDto ClonePlayer(HordeSmartPlayerDto player)
    { return JsonUtility.FromJson<HordeSmartPlayerDto>(JsonUtility.ToJson(player)); }
    private static HordeSmartWaveOverrideDto CloneRecord(HordeSmartWaveOverrideDto wave)
    { return JsonUtility.FromJson<HordeSmartWaveOverrideDto>(JsonUtility.ToJson(wave)); }

    private static HordeSmartWaveOverrideDto Find(HordeSmartConfigDto config, int p, string id)
    {
        if (config == null || config.players == null || p >= config.players.Length || config.players[p] == null || config.players[p].waves == null) return null;
        foreach (var record in config.players[p].waves) if (record != null && record.waveId == id) return record;
        return null;
    }

    private static void ReplaceRecord(HordeSmartPlayerDto player, HordeSmartWaveOverrideDto record)
    {
        var records = new List<HordeSmartWaveOverrideDto>(player.waves ?? new HordeSmartWaveOverrideDto[0]);
        for (var i = 0; i < records.Count; i++)
            if (records[i].waveId == record.waveId) { records[i] = record; player.waves = records.ToArray(); return; }
        records.Add(record); player.waves = records.ToArray();
    }

    private static void RemoveOrphanRecords(HordeSmartPlayerDto player, HordeWaveDto[] waves)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var wave in waves) ids.Add(wave.id);
        var records = new List<HordeSmartWaveOverrideDto>();
        foreach (var record in player.waves ?? new HordeSmartWaveOverrideDto[0]) if (record != null && ids.Contains(record.waveId)) records.Add(record);
        player.waves = records.ToArray();
    }

    private static int Stage(int count, int index)
    {
        if (count == 9) return index;
        if (count == 6) return new[] { 0, 2, 3, 5, 6, 8 }[index];
        if (count == 3) return new[] { 0, 4, 8 }[index];
        return Math.Min(8, (int)Math.Round(index * 8.0 / Math.Max(1, count - 1)));
    }

    private static bool ValidTiming(int delay, int min, int max)
    { return delay >= 0 && delay <= MaxSeconds && min >= 1 && max >= min && max <= MaxSeconds; }
    private static bool HasSuper(HordeSmartDoorDto[] doors)
    { foreach (var door in doors) if (door.isSuper) return true; return false; }
    private static int NativeDishes(string guid, IngredientEntryDto[] catalog)
    {
        foreach (var enemy in catalog ?? new IngredientEntryDto[0])
            if (enemy != null && string.Equals(enemy.guid, guid, StringComparison.OrdinalIgnoreCase))
                return enemy.id == "unbread_c" || enemy.id == "horde_puddin_c" ? 2 : 1;
        return string.Equals(guid, "665f525a4078ed6419ad063d67556adc", StringComparison.OrdinalIgnoreCase)
            || string.Equals(guid, "46ad22c225801e14c8ca372c9671ef19", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
    }
    private static int WaveDifficulty(int playerDifficulty, int offset, int waveIndex)
    { return Clamp(playerDifficulty + offset + waveIndex * DifficultyPerWave, 0, 100); }
    private static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
    private static bool ValidId(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 128 || value.Trim().Length == 0) return false;
        foreach (var c in value) if (char.IsControl(c)) return false;
        return true;
    }
    private static bool ValidGuid(string value)
    {
        if (value == null || value.Length != 32) return false;
        foreach (var c in value) if (!Uri.IsHexDigit(c)) return false;
        return true;
    }
    private static bool ValidHash(string value)
    {
        if (string.IsNullOrEmpty(value)) return true;
        if (value.Length != 64) return false;
        foreach (var c in value) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }
    private static string HierarchyPath(Transform transform)
    {
        var path = transform.name;
        while (transform.parent != null) { transform = transform.parent; path = transform.name + "/" + path; }
        return path;
    }
    private static string[] Unique(List<string> warnings)
    {
        var result = new List<string>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var warning in warnings) if (!string.IsNullOrEmpty(warning) && seen.Add(warning)) result.Add(warning);
        return result.ToArray();
    }
    private static void Append(StringBuilder text, int value) { Append(text, value.ToString(CultureInfo.InvariantCulture)); }
    private static void Append(StringBuilder text, string value)
    { value = value ?? ""; text.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('|'); }
    private static void AppendStrings(StringBuilder text, string[] values)
    { Append(text, values != null ? values.Length : -1); if (values != null) foreach (var value in values) Append(text, value); }
    private static long Stable(string text)
    {
        uint value = 2166136261;
        foreach (var c in text) { value ^= c; value = unchecked(value * 16777619); }
        return value;
    }
    private static string Hash(string text)
    {
        using (var hash = SHA256.Create())
        {
            var bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(text));
            var result = new StringBuilder(64);
            foreach (var b in bytes) result.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return result.ToString();
        }
    }
}
