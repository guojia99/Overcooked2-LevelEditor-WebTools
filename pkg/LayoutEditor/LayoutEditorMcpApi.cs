using System;
using System.Text;

/// <summary>
/// HTTP MCP contract exposed by the Unity Bridge. This keeps static web builds
/// usable without requiring Node.js or a separate stdio MCP process.
/// </summary>
public static class LayoutEditorMcpApi
{
    public const string ProtocolVersion = "2025-06-18";
    public const string ServerName = "oc2-level-editor-http";
    public const string ServerVersion = "0.2.0";

    public static string ManifestJson()
    {
        var sb = new StringBuilder();
        sb.Append("{\"protocolVersion\":\"").Append(ProtocolVersion).Append("\",");
        sb.Append("\"server\":{\"name\":\"").Append(ServerName).Append("\",\"version\":\"").Append(ServerVersion).Append("\",\"transport\":\"http\"},");
        sb.Append("\"endpoints\":{\"mcp\":\"/api/mcp\",\"manifest\":\"/api/mcp/manifest\",\"tools\":\"/api/mcp/tools\"},");
        sb.Append("\"bridge\":{\"baseUrl\":\"/\",\"health\":\"/api/health\"},");
        sb.Append("\"tools\":").Append(ToolsJson());
        sb.Append('}');
        return sb.ToString();
    }

    public static string ToolsJson()
    {
        var sb = new StringBuilder();
        sb.Append('[');
        AppendTool(sb, "oc2_editor_health", "检查 Unity Bridge 是否在线。", "read", "{}", true, 1000, 30000, false);
        AppendTool(sb, "oc2_list_level_sets", "列出关卡集。", "read", "{}", true, 5000, 30000, false);
        AppendTool(sb, "oc2_list_levels", "列出指定关卡集中的关卡。", "read", "{\"type\":\"object\",\"properties\":{\"setName\":{\"type\":\"string\"}},\"required\":[\"setName\"]}", true, 5000, 30000, false);
        AppendTool(sb, "oc2_get_level_detail", "读取关卡详情；自动清理并保存历史非法 dependencies。", "read", StringSchema("assetPath"), true, 5000, 30000, false);
        AppendTool(sb, "oc2_save_level_respawn_bounds", "先读详情合并基础标量，保存重生边界并独立读回核对。confirm=true；失败禁止自动重试。", "write_asset", SettingsSchema(true), false, 30000, 180000, true);
        AppendTool(sb, "oc2_save_native_scripted_recipes", "保存 Campaign 指定人数原生序列，GUID 保序保重复，[] 清空；先读详情合并该人数全部标量，仅保存该人数，再读回逐项核对。confirm=true；不自动清除 Web 序列，不自动重试。", "write_asset", SettingsSchema(false), false, 30000, 180000, true);
        AppendTool(sb, "oc2_preview_horde_smart_config", "只读智能生成 Horde 候选；输入完整未保存 config、settings、scope(all/player/wave/inspect)，局部生成给playerIndex(0..3)及waveId；目标场景须已打开，不切场景不保存。返回候选、统计、warnings、sourceHash；可重试。确认应用后仍用save工具confirm=true一次保存并GET核对。", "read", HordeSmartPreviewSchema(), true, 5000, 30000, false);
        AppendTool(sb, "oc2_get_level_mode_config", "读取原生模式配置、Dynamic阶段、Horde 1P-4P波次、doorQueues、hordeSuper/superDoorRules/superEnemyCount和只读敌人目录；检查队列编译一致，兼容旧全苹果数组；每波recipeGuids为所有门共享的随机菜单。旧图可读，不补启用设置或自动修正首怪。", "read", StringSchema("assetPath"), true, 5000, 30000, false);
        AppendTool(sb, "oc2_save_level_mode_config", "保存全部四人数完整Dynamic/Horde config，不切模式；非空doorQueues独占本波、忽略周期，hordeSuper启用且superEnemyCount=0。clone后自动编译单菜面包unbread_a、双菜苹果unbread_c、超级苹果unbread_c与时间，旧enemyGuids/spawnTimes可省略/空/旧数组并被替代。path ordinal、每门normal/level2/super三档菜数1/2/超级参数（默认5），单门允许零且保留，整波1..256，仅非零行计算最后time<=86400；super仅真实超级门。全队列时闲置周期规则仅检查结构/int32，不检查路径或周期语义。空/null/缺省队列保留旧周期不追加；旧图不自动启用。新改绑定先打开场景。智能候选由oc2_preview_horde_smart_config只读生成，保存hordeSmartConfig作者参数及spawnAfterIntro时间语义；全部四人数waves展开；统一菜单写全部波recipeGuids并保留重复权重，各门随机点菜。保存前拒绝可能首出的双菜怪，包含ordinal门首项前缀最低时间候选和周期实际菜数；GET旧图不迁移。移除enemies，2MiB，完整读回与float32。confirm=true；失败禁止自动重试。", "write_asset", ModeConfigSchema(), false, 30000, 180000, true);
        AppendTool(sb, "oc2_change_level_mode", "切换原生模式。convertHordeObjects 默认 false；仅用户明确授权 true 才转换受支持普通/Horde 交付窗，保留位置名称和回收绑定，改变外观组件，不转换金币门，不得自动开启。Horde 交付门布置由作者控制，进入/保存/写回/导出不按门数量、激活状态、普通口混入、门原生 SO 或 PlateStation/Interactable 等组件识别阻断，不保证运行时可玩。切出仍拒绝残留 Horde 原生专属对象；窗可获授权转换或先删除保存（含最后一窗），金币门切出前先删除。其他原生结构、Dynamic 转场和 partLevel 约束保留。confirm=true，读回核对，禁止自动重试。", "write_scene", "{\"type\":\"object\",\"properties\":{\"assetPath\":{\"type\":\"string\"},\"gameMode\":{\"enum\":[\"Campaign\",\"Dynamic\",\"Horde\"]},\"convertHordeObjects\":{\"type\":\"boolean\",\"default\":false},\"confirm\":{\"type\":\"boolean\",\"const\":true}},\"required\":[\"assetPath\",\"gameMode\",\"confirm\"],\"additionalProperties\":false}", false, 30000, 180000, true);
        AppendTool(sb, "oc2_create_level", "按原生模板创建关卡，gameMode 缺省 Campaign。仅新建Horde使用单菜面包unbread_a作为可能首怪，其余默认苹果unbread_c，城堡200并显式启用超级参数；旧图不迁移。创建前自动严格保存已打开且有路径的修改场景及资源；无路径或保存失败中止。confirm=true；从列表发现真实路径，读回模式与详情核对；失败先查列表，禁止自动重试。", "write_scene", "{\"type\":\"object\",\"properties\":{\"setName\":{\"type\":\"string\",\"pattern\":\"^[a-z0-9_]+$\"},\"levelId\":{\"type\":\"string\",\"pattern\":\"^[a-z0-9_]+$\"},\"levelName\":{\"type\":\"string\"},\"levelNameZH\":{\"type\":\"string\"},\"gameMode\":{\"enum\":[\"Campaign\",\"Dynamic\",\"Horde\"],\"default\":\"Campaign\"},\"confirm\":{\"type\":\"boolean\",\"const\":true}},\"required\":[\"setName\",\"levelId\",\"confirm\"],\"additionalProperties\":false}", false, 30000, 180000, true);
        AppendTool(sb, "oc2_get_scene_layout", "读取场景布局。", "read", StringSchema("assetPath"), true, 10000, 60000, false);
        AppendTool(sb, "oc2_repair_scene_camera", "用模板替换当前关卡的游戏相机并保存，覆盖现有相机设置。目标场景须在 Unity 编辑模式打开、激活并保存。confirm=true。断线或超时后先读场景核对结果。", "write_scene", "{\"type\":\"object\",\"properties\":{\"assetPath\":{\"type\":\"string\",\"minLength\":1},\"confirm\":{\"type\":\"boolean\",\"const\":true}},\"required\":[\"assetPath\",\"confirm\"],\"additionalProperties\":false}", false, 10000, 120000, true);
        AppendTool(sb, "oc2_get_grid", "读取当前场景网格。", "read", "{}", true, 2000, 30000, false);
        AppendTool(sb, "oc2_get_level_recipe_context", "读取原始平面关卡菜谱和目录，levelRecipes 不隐式汇总模式菜单；Horde/Dynamic 设备需求另读 oc2_get_level_mode_config，分别汇总全部四人数波次/全部阶段。Campaign 需求为平面菜单与四人数 scriptedRecipes 并集；需求聚合不得写回平面菜单。目录保留原有和 commonW6 新菜谱，Web 的统一、原生等范围只过滤展示。保存用实际 GUID，保留范围外已选项。saladSubgroups 的 non_dlc11_official 独占剧情食材沙拉及其酱扩展，其余按互斥酱料组加可交叉的 official 来源组，按菜谱 id 去重计数。HTTP/Web 保存菜单及按已选汉堡填充 Optional 支持 DLC08 牛肉/鸡肉汉堡套餐，BurgerOptional 仅登记面包和熟肉饼；GET levelRecipes.optionalItems 可读回。", "read", "{\"type\":\"object\",\"properties\":{\"assetPath\":{\"type\":\"string\"},\"levelSet\":{\"type\":\"string\"}},\"required\":[\"assetPath\"]}", true, 10000, 60000, false);
        AppendTool(sb, "oc2_analyze_level_dependencies", "分析原生 ^bundle[0-9]+$ 依赖；自动清理历史非法 dependencies，不过滤共享包分发清单。", "compute", StringSchema("assetPath"), true, 10000, 60000, false);
        AppendTool(sb, "oc2_validate_scene", "读取并验证场景，不写入。", "compute", StringSchema("assetPath"), true, 10000, 60000, false);
        AppendTool(sb, "oc2_commit_scene", "将完整 LayoutDocument 写回 Unity 场景，必须 confirm=true。Horde交付窗自动烘焙逐门菜单屏内定位标记，需新版WebRuntime；写后GET核对门身份和UI偏移。Play 模式下整次拒绝，不改场景。", "write_scene", "{\"type\":\"object\",\"properties\":{\"confirm\":{\"const\":true},\"snap\":{\"type\":\"number\"},\"syncWalkable\":{\"type\":\"boolean\"},\"only\":{\"type\":\"string\"},\"document\":{\"type\":\"object\"}},\"required\":[\"confirm\",\"document\"]}", false, 30000, 120000, true);
        AppendTool(sb, "oc2_start_export", "启动增量导出；自动预检可选空包，能确认资产的旧custom引用自动转直接引用，缺失/歧义仍失败，归属异常报告文件或配置项；非Horde仅清超级门残留。Horde交付窗烘焙屏内菜单标记与hordeui清单，需配套新版运行时。返回 starting/preflight/orphan-clean/dual-stub-clean 等实际阶段。levels 仅交付关卡且不 staging 运行时；轮询至恢复结束。", "build", "{\"type\":\"object\",\"properties\":{\"setNames\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}},\"setName\":{\"type\":\"string\"},\"mode\":{\"enum\":[\"all\",\"levels\",\"deps\"]},\"selectedLevels\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}},\"depsVersion\":{\"type\":\"string\"},\"confirm\":{\"const\":true}},\"required\":[\"confirm\"]}", false, 300000, 1800000, true);
        AppendTool(sb, "oc2_get_export_status", "后台读取导出状态及 exportId，建议每 2 秒轮询并核对任务 ID；compile 重载继续，其他阶段中断后恢复并报 error。", "read", "{}", true, 1000, 30000, false);
        AppendTool(sb, "oc2_salad_sauce_bundles", "仅构建 commonw3/runtime Windows bundle，不保存场景或发布；build 需 confirm=true，status 读回。HTTP 超时先读 Library/SaladSauceBundleBuild/result.json，勿重复 build。", "build", "{\"type\":\"object\",\"properties\":{\"operation\":{\"enum\":[\"build\",\"status\"]},\"confirm\":{\"type\":\"boolean\"}},\"required\":[\"operation\"]}", false, 300000, 1800000, true);
        sb.Append(']');
        return sb.ToString();
    }

    private static string StringSchema(string property)
    {
        return "{\"type\":\"object\",\"properties\":{\"" + property + "\":{\"type\":\"string\"}},\"required\":[\"" + property + "\"]}";
    }

    private static string ModeConfigSchema()
    {
        var guids = "{\"type\":\"array\",\"minItems\":1,\"maxItems\":256,\"items\":{\"type\":\"string\",\"pattern\":\"^[0-9a-fA-F]{32}$\"}}";
        var id = "{\"type\":\"string\",\"minLength\":1,\"maxLength\":128}";
        var phase = "{\"type\":\"object\",\"properties\":{\"id\":" + id + ",\"durationSeconds\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":86400},\"recipeGuids\":" + guids + "},\"required\":[\"id\",\"durationSeconds\",\"recipeGuids\"],\"additionalProperties\":false}";
        var queuePath = "{\"type\":\"string\",\"minLength\":1,\"maxLength\":2048,\"pattern\":\"^(?!.*[\\\\\\\\\\u0000-\\u001f\\u007f-\\u009f])(?!(?:[^/]+/)*\\\\.{1,2}(?:/|$))(?!\\\\s)(?!.*(?:\\\\s/|/\\\\s))(?!.*\\\\s$)[^/]+(?:/[^/]+)*$\"}";
        var queueCount = "{\"type\":\"integer\",\"minimum\":0,\"maximum\":256}";
        var queueTime = "{\"type\":\"integer\",\"minimum\":0,\"maximum\":86400}";
        var queue = "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"doorPath\",\"normalCount\",\"level2Count\",\"superCount\",\"intervalSeconds\",\"startTimeSeconds\"],\"properties\":{\"doorPath\":" + queuePath + ",\"normalCount\":" + queueCount + ",\"level2Count\":" + queueCount + ",\"superCount\":" + queueCount + ",\"intervalSeconds\":" + queueTime + ",\"startTimeSeconds\":" + queueTime + "}}";
        var wave = "{\"type\":\"object\",\"description\":\"Save rejects possible two-dish openers before writing; GET preserves legacy plans. recipeGuids is the random menu shared by all doors. intervalSeconds is rest after clearing this wave. Expand 9/6/3 adaptation into all four player configs; no preset field.\",\"properties\":{\"id\":" + id + ",\"intervalSeconds\":" + queueTime + ",\"recipeGuids\":" + guids + ",\"enemyGuids\":{\"type\":\"array\",\"maxItems\":256,\"items\":{\"type\":\"string\",\"pattern\":\"^[0-9a-fA-F]{32}$\"}},\"spawnTimes\":{\"type\":\"array\",\"maxItems\":256,\"items\":" + queueTime + "},\"superEnemyCount\":{\"type\":\"integer\",\"minimum\":-1,\"maximum\":256,\"default\":0},\"spawnAfterIntro\":{\"type\":\"boolean\",\"default\":false},\"doorQueues\":{\"type\":[\"array\",\"null\"],\"maxItems\":256,\"items\":" + queue + "}},\"required\":[\"id\",\"intervalSeconds\",\"recipeGuids\"],\"additionalProperties\":false,\"allOf\":[{\"if\":{\"required\":[\"spawnAfterIntro\"],\"properties\":{\"spawnAfterIntro\":{\"const\":true}}},\"then\":{\"required\":[\"doorQueues\"],\"properties\":{\"doorQueues\":{\"type\":\"array\",\"minItems\":1}}}},{\"if\":{\"required\":[\"doorQueues\"],\"properties\":{\"doorQueues\":{\"type\":\"array\",\"minItems\":1}}},\"then\":{\"properties\":{\"superEnemyCount\":{\"const\":0}}},\"else\":{\"required\":[\"enemyGuids\",\"spawnTimes\"],\"properties\":{\"enemyGuids\":{\"minItems\":1},\"spawnTimes\":{\"minItems\":1}}}}]}";
        var door = "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"doorPath\",\"firstWave\",\"everyNWaves\",\"count\",\"intervalSeconds\"],\"properties\":{\"doorPath\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":2048,\"pattern\":\"^(?!.*[\\\\\\\\\\u0000-\\u001f\\u007f-\\u009f])(?!(?:[^/]+/)*\\\\.{1,2}(?:/|$))(?!\\\\s)(?!.*(?:\\\\s/|/\\\\s))(?!.*\\\\s$)[^/]+(?:/[^/]+)*$\"},\"firstWave\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":128},\"everyNWaves\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":128},\"count\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":256},\"intervalSeconds\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":86400}}}";
        var idleNumber = "{\"type\":\"integer\",\"minimum\":-2147483648,\"maximum\":2147483647}";
        var idleDoor = "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"doorPath\",\"firstWave\",\"everyNWaves\",\"count\",\"intervalSeconds\"],\"properties\":{\"doorPath\":{\"type\":\"string\"},\"firstWave\":" + idleNumber + ",\"everyNWaves\":" + idleNumber + ",\"count\":" + idleNumber + ",\"intervalSeconds\":" + idleNumber + "}}";
        var player = "{\"type\":\"object\",\"properties\":{\"targetRepairCostMax\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":1000000},\"waves\":{\"type\":\"array\",\"minItems\":1,\"maxItems\":128,\"items\":" + wave + "},\"superDoorRules\":{\"type\":[\"array\",\"null\"],\"maxItems\":256}},\"required\":[\"targetRepairCostMax\",\"waves\"],\"additionalProperties\":false,\"allOf\":[{\"if\":{\"required\":[\"waves\"],\"properties\":{\"waves\":{\"type\":\"array\",\"minItems\":1,\"items\":{\"required\":[\"doorQueues\"],\"properties\":{\"doorQueues\":{\"type\":\"array\",\"minItems\":1}}}}}},\"then\":{\"properties\":{\"superDoorRules\":{\"items\":" + idleDoor + "}}},\"else\":{\"properties\":{\"superDoorRules\":{\"items\":" + door + "}}}}]}";
        var health = "{\"type\":\"integer\",\"minimum\":1,\"maximum\":1000000}";
        var repair = "{\"type\":\"number\",\"minimum\":0,\"maximum\":1000000}";
        var orders = "{\"type\":\"integer\",\"minimum\":1,\"maximum\":10}";
        var settings = "{\"type\":[\"object\",\"null\"],\"additionalProperties\":false,\"description\":\"Missing/null preserves legacy levels; explicit Horde opt-in only.\",\"required\":[\"targetHealth\",\"repairCost\",\"recipeCount\",\"scale\",\"targetDamage\",\"kitchenDamage\"],\"properties\":{\"targetHealth\":" + health + ",\"repairCost\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":1000000},\"recipeCount\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":256},\"scale\":{\"type\":\"number\",\"minimum\":0.01,\"maximum\":100},\"targetDamage\":" + repair + ",\"kitchenDamage\":" + repair + "}}";
        var queueRequirement = "{\"if\":{\"required\":[\"hordeConfigs\"],\"properties\":{\"hordeConfigs\":{\"type\":\"array\",\"contains\":{\"required\":[\"waves\"],\"properties\":{\"waves\":{\"type\":\"array\",\"contains\":{\"required\":[\"doorQueues\"],\"properties\":{\"doorQueues\":{\"type\":\"array\",\"minItems\":1}}}}}}}}},\"then\":{\"required\":[\"hordeSuper\"],\"properties\":{\"hordeSuper\":{\"type\":\"object\"}}}}";
        return "{\"type\":\"object\",\"properties\":{\"config\":{\"type\":\"object\",\"properties\":{\"assetPath\":{\"type\":\"string\",\"maxLength\":1024},\"gameMode\":{\"enum\":[\"Dynamic\",\"Horde\"]},\"phases\":{\"type\":[\"array\",\"null\"],\"maxItems\":64,\"items\":" + phase + "},\"hordeConfigs\":{\"type\":[\"array\",\"null\"],\"maxItems\":4,\"items\":" + player + "},\"hordeSmartConfig\":{\"anyOf\":[" + HordeSmartSettingsSchema() + "," + HordeSmartLegacyShellSchema() + "]},\"hordeSuper\":" + settings + ",\"targetHealth\":" + health + ",\"targetRepairSpeed\":" + repair + ",\"targetRepairThreshold\":" + repair + ",\"kitchenHealth\":" + health + ",\"minOrderCount\":" + orders + ",\"maxOrderCount\":" + orders + ",\"enemies\":{\"type\":[\"array\",\"null\"],\"maxItems\":6,\"readOnly\":true}},\"required\":[\"assetPath\",\"gameMode\",\"targetHealth\",\"targetRepairSpeed\",\"targetRepairThreshold\",\"kitchenHealth\",\"minOrderCount\",\"maxOrderCount\"],\"additionalProperties\":false,\"allOf\":[" + queueRequirement + ",{\"if\":{\"properties\":{\"gameMode\":{\"const\":\"Dynamic\"}}},\"then\":{\"required\":[\"phases\"],\"properties\":{\"phases\":{\"type\":\"array\",\"minItems\":2},\"hordeConfigs\":{\"maxItems\":0},\"hordeSuper\":{\"type\":\"null\"}}}},{\"if\":{\"properties\":{\"gameMode\":{\"const\":\"Horde\"}}},\"then\":{\"required\":[\"hordeConfigs\"],\"properties\":{\"hordeConfigs\":{\"type\":\"array\",\"minItems\":4},\"phases\":{\"maxItems\":0}}}}]},\"confirm\":{\"type\":\"boolean\",\"const\":true}},\"required\":[\"config\",\"confirm\"],\"additionalProperties\":false}";
    }

    private static string HordeSmartSettingsSchema()
    {
        return "{\"type\":[\"object\",\"null\"],\"additionalProperties\":false,\"properties\":{\"version\":{\"type\":\"integer\",\"const\":1},\"waveCount\":{\"type\":\"integer\",\"enum\":[3,6,9]},\"firstSpawnDelaySeconds\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":86400},\"staggerMinSeconds\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":86400},\"staggerMaxSeconds\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":86400},\"players\":{\"type\":\"array\",\"minItems\":4,\"maxItems\":4,\"items\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{\"difficulty\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":100},\"waves\":{\"type\":\"array\",\"maxItems\":128,\"items\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{\"waveId\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":128},\"difficultyOffset\":{\"type\":\"integer\",\"minimum\":-25,\"maximum\":25},\"overrideTiming\":{\"type\":\"boolean\"},\"firstSpawnDelaySeconds\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":86400},\"staggerMinSeconds\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":86400},\"staggerMaxSeconds\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":86400},\"authoringHash\":{\"type\":[\"string\",\"null\"],\"pattern\":\"^(?:[0-9a-f]{64})?$\"},\"sourceHash\":{\"type\":[\"string\",\"null\"],\"pattern\":\"^(?:[0-9a-f]{64})?$\"}},\"required\":[\"waveId\"],\"allOf\":[{\"if\":{\"required\":[\"overrideTiming\"],\"properties\":{\"overrideTiming\":{\"const\":true}}},\"then\":{\"required\":[\"firstSpawnDelaySeconds\",\"staggerMinSeconds\",\"staggerMaxSeconds\"],\"properties\":{\"staggerMinSeconds\":{\"minimum\":1},\"staggerMaxSeconds\":{\"minimum\":1}}}}]}}},\"required\":[\"difficulty\",\"waves\"]}}},\"required\":[\"version\",\"waveCount\",\"firstSpawnDelaySeconds\",\"staggerMinSeconds\",\"staggerMaxSeconds\",\"players\"]}";
    }

    private static string HordeSmartLegacyShellSchema()
    {
        return "{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{\"version\":{\"const\":1},\"waveCount\":{\"const\":9},\"firstSpawnDelaySeconds\":{\"const\":5},\"staggerMinSeconds\":{\"const\":2},\"staggerMaxSeconds\":{\"const\":5},\"players\":{\"type\":[\"array\",\"null\"],\"maxItems\":0}},\"anyOf\":[{\"maxProperties\":0},{\"required\":[\"version\",\"waveCount\",\"firstSpawnDelaySeconds\",\"staggerMinSeconds\",\"staggerMaxSeconds\"]}]}";
    }

    private static string HordeSmartPreviewSchema()
    {
        var extra = ",\"settings\":" + "{\"allOf\":[" + HordeSmartSettingsSchema() + ",{\"type\":\"object\"}]}"
            + ",\"scope\":{\"enum\":[\"all\",\"player\",\"wave\",\"inspect\"]},\"playerIndex\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":3},\"waveId\":{\"type\":\"string\",\"maxLength\":128},\"recipeGuids\":{\"type\":[\"array\",\"null\"],\"maxItems\":256,\"items\":{\"type\":\"string\",\"pattern\":\"^[0-9a-fA-F]{32}$\"}},\"expectedSourceHash\":{\"type\":[\"string\",\"null\"],\"pattern\":\"^(?:[0-9a-f]{64})?$\"}}";
        return ModeConfigSchema().Replace(",\"confirm\":{\"type\":\"boolean\",\"const\":true}}", extra)
            .Replace("\"required\":[\"config\",\"confirm\"]", "\"required\":[\"config\",\"settings\",\"scope\"]");
    }

    private static string SettingsSchema(bool respawn)
    {
        var fields = respawn ? "\"enableRespawnBounds\":{\"type\":\"boolean\"}"
            : "\"playerCount\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":4},\"scriptedRecipes\":{\"type\":\"array\",\"items\":{\"type\":\"string\",\"pattern\":\"^[0-9a-fA-F]{32}$\"}}";
        var required = respawn ? "\"enableRespawnBounds\"" : "\"playerCount\",\"scriptedRecipes\"";
        return "{\"type\":\"object\",\"properties\":{\"assetPath\":{\"type\":\"string\",\"maxLength\":1024,\"pattern\":\"^Assets/LevelSets/[^/\\\\\\\\]+/data/[^/\\\\\\\\]+/[^/\\\\\\\\]+\\\\.asset$\"},"
            + fields + ",\"confirm\":{\"type\":\"boolean\",\"const\":true}},\"required\":[\"assetPath\"," + required + ",\"confirm\"],\"additionalProperties\":false}";
    }

    private static void AppendTool(StringBuilder sb, string name, string description, string sideEffect,
        string schema, bool safeToRetry, int estimatedMs, int deadlineMs, bool requiresConfirmation)
    {
        if (sb[sb.Length - 1] != '[')
            sb.Append(',');
        sb.Append("{\"name\":\"").Append(name).Append("\",\"description\":\"")
            .Append(Escape(description)).Append("\",\"sideEffect\":\"").Append(sideEffect)
            .Append("\",\"safeToRetry\":").Append(safeToRetry ? "true" : "false")
            .Append(",\"estimatedMs\":").Append(estimatedMs)
            .Append(",\"deadlineMs\":").Append(deadlineMs)
            .Append(",\"pollAfterMs\":").Append(sideEffect == "build" ? "2000" : "null")
            .Append(",\"requiresConfirmation\":").Append(requiresConfirmation ? "true" : "false")
            .Append(",\"inputSchema\":").Append(schema).Append('}');
    }

    private static string Escape(string value)
    {
        if (value == null)
            return "";
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
    }
}
