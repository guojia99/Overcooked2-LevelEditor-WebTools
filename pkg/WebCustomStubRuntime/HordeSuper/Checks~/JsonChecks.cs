using System;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Threading;
using CustomStub;

internal static class JsonChecks
{
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private static int s_checks;

    private static void Check(bool condition, string message)
    {
        s_checks++;
        if (!condition) throw new Exception(message);
    }

    private static void Reject(string json, string path)
    {
        try { HordeSuperJson.Parse(json); }
        catch (InvalidOperationException ex)
        {
            Check(ex.Message.IndexOf(path, StringComparison.Ordinal) >= 0, "JSON rejection identifies " + path);
            return;
        }
        throw new Exception("JSON accepted invalid value at " + path);
    }

    private static void DefaultsAndValues()
    {
        Check(HordeSuperJson.Parse("{}").hordeSuper == null, "missing enhancement remains absent");
        Check(HordeSuperJson.Parse("{\"hordeSuper\":null}").hordeSuper == null, "explicit null enhancement remains absent");
        var defaults = HordeSuperJson.Parse("{\"hordeSuper\":{}}").hordeSuper;
        Check(defaults.targetHealth == 300 && defaults.repairCost == 450 && defaults.recipeCount == 5
            && defaults.scale == 2f && defaults.targetDamage == 90f && defaults.kitchenDamage == 14f,
            "present settings preserve all field-initializer defaults");
        var mode = HordeSuperJson.Parse("{\"gameMode\":\"Horde\",\"editorOnly\":{\"ignored\":[1,null,{\"x\":true}]},"
            + "\"hordeSuper\":{\"targetHealth\":123,\"repairCost\":0,\"recipeCount\":7,\"scale\":2.0,\"targetDamage\":9.25,\"kitchenDamage\":3e1},"
            + "\"hordeConfigs\":[{\"superDoorRules\":[{\"doorPath\":\"门/\\\"A\\\"\\\\B\\n\\u732b\",\"firstWave\":2.0,\"everyNWaves\":3,\"count\":4,\"intervalSeconds\":5}],"
            + "\"waves\":[{\"id\":\"wave\",\"enemyGuids\":[\"id\",null],\"spawnTimes\":[-2147483648,2147483647],\"superEnemyCount\":-1,"
            + "\"spawnAfterIntro\":true,\"doorQueues\":[{\"doorPath\":\"door\",\"normalCount\":1,\"level2Count\":2,\"superCount\":3,\"intervalSeconds\":4,\"startTimeSeconds\":5}]}]},null]}");
        Check(mode.gameMode == "Horde" && mode.hordeConfigs.Length == 2 && mode.hordeConfigs[1] == null,
            "root fields, nested arrays and null object elements decode");
        var settings = mode.hordeSuper;
        Check(settings.targetHealth == 123 && settings.repairCost == 0 && settings.recipeCount == 7
            && settings.scale == 2f && settings.targetDamage == 9.25f && settings.kitchenDamage == 30f,
            "integer, decimal and exponent settings decode through the host JSON tree");
        var rule = mode.hordeConfigs[0].superDoorRules[0];
        Check(rule.doorPath == "门/\"A\"\\B\n猫" && rule.firstWave == 2 && rule.everyNWaves == 3
            && rule.count == 4 && rule.intervalSeconds == 5, "rule values and escaped Unicode paths decode");
        var wave = mode.hordeConfigs[0].waves[0];
        Check(wave.id == "wave" && wave.enemyGuids.Length == 2 && wave.enemyGuids[1] == null
            && wave.spawnTimes[0] == int.MinValue && wave.spawnTimes[1] == int.MaxValue
            && wave.superEnemyCount == -1 && wave.spawnAfterIntro, "wave fields and exact integer boundaries decode");
        var queue = wave.doorQueues[0];
        Check(queue.doorPath == "door" && queue.normalCount == 1 && queue.level2Count == 2
            && queue.superCount == 3 && queue.intervalSeconds == 4 && queue.startTimeSeconds == 5,
            "all queue fields decode");
        var legacy = HordeSuperJson.Parse("{\"hordeConfigs\":[{\"superDoorRules\":null,\"waves\":[{\"doorQueues\":null},{}]}]}");
        Check(legacy.hordeConfigs[0].superDoorRules == null && !legacy.hordeConfigs[0].waves[0].spawnAfterIntro
            && legacy.hordeConfigs[0].waves[0].doorQueues == null && !legacy.hordeConfigs[0].waves[1].spawnAfterIntro,
            "legacy absent timing fields and null queues preserve opt-in semantics");
    }

    private static void InvalidValues()
    {
        Reject("null", "Invalid HordeSuper JSON");
        Reject("[]", "$");
        Reject("{\"hordeSuper\":[]}", "$.hordeSuper");
        Reject("{\"hordeSuper\":{\"scale\":\"2\"}}", "$.hordeSuper.scale");
        Reject("{\"hordeSuper\":{\"scale\":1e100}}", "$.hordeSuper.scale");
        Reject("{\"hordeSuper\":{\"targetHealth\":1.5}}", "$.hordeSuper.targetHealth");
        Reject("{\"hordeSuper\":{\"targetHealth\":2147483648}}", "$.hordeSuper.targetHealth");
        Reject("{\"hordeSuper\":{\"targetHealth\":-2147483649}}", "$.hordeSuper.targetHealth");
        Reject("{\"hordeSuper\":{\"targetHealth\":null}}", "$.hordeSuper.targetHealth");
        Reject("{\"gameMode\":true}", "$.gameMode");
        Reject("{\"hordeConfigs\":{}}", "$.hordeConfigs");
        Reject("{\"hordeConfigs\":[{\"waves\":[{\"spawnTimes\":[1,null]}]}]}", "$.hordeConfigs[0].waves[0].spawnTimes[1]");
        Reject("{\"hordeConfigs\":[{\"waves\":[{\"spawnAfterIntro\":1}]}]}", "$.hordeConfigs[0].waves[0].spawnAfterIntro");
        Reject("{\"hordeConfigs\":[{\"waves\":[{\"enemyGuids\":[7]}]}]}", "$.hordeConfigs[0].waves[0].enemyGuids[0]");
        Reject("{", "Invalid HordeSuper JSON");
    }

    private static void NumberCulture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        var comma = new CultureInfo("de-DE");
        try
        {
            Thread.CurrentThread.CurrentCulture = comma;
            var mode = HordeSuperJson.Parse("{\"hordeSuper\":{\"scale\":2.0,\"targetDamage\":9.25}}");
            Check(mode.hordeSuper.scale == 2f && mode.hordeSuper.targetDamage == 9.25f,
                "JSON numbers use invariant formatting under a comma-decimal locale");
            Check(Thread.CurrentThread.CurrentCulture == comma, "successful parsing restores caller culture");
            Reject("{", "Invalid HordeSuper JSON");
            Check(Thread.CurrentThread.CurrentCulture == comma, "failed parsing restores caller culture");
        }
        finally { Thread.CurrentThread.CurrentCulture = previous; }
    }

    private static string ScenePayload(string root)
    {
        var scene = File.ReadAllText(Path.Combine(root, "Assets/LevelSets/web_tester2/scenes/webtest_horde1.unity"));
        const string prefix = "prefabTag: HordeSuper|";
        var start = scene.IndexOf(prefix, StringComparison.Ordinal);
        Check(start >= 0, "current failing scene has a baked HordeSuper carrier");
        start += prefix.Length;
        var end = scene.IndexOf('\n', start);
        var payload = scene.Substring(start, (end < 0 ? scene.Length : end) - start).TrimEnd('\r');
        return (string)typeof(HordeSuperRuntime).GetMethod("DecodePayload", PrivateStatic)
            .Invoke(null, new object[] { payload });
    }

    private static void CurrentScene(string json)
    {
        var mode = HordeSuperJson.Parse(json);
        Check(mode.gameMode == "Horde" && mode.hordeSuper != null && mode.hordeSuper.scale == 2f
            && mode.hordeSuper.targetHealth == 300 && mode.hordeSuper.repairCost == 450
            && mode.hordeSuper.recipeCount == 5 && mode.hordeSuper.targetDamage == 90f
            && mode.hordeSuper.kitchenDamage == 14f, "actual exported scene retains complete super settings");
        Check(mode.hordeConfigs.Length == 4, "actual exported scene retains all player variants");
        var paths = new[] { "Design/Counters/Service_Window", "Design/Counters/Service_Window (1)",
            "Design/Counters/Service_Window (2)", "Design/Counters/Service_Window (3)", "Design/Counters/Service_Window_Super" };
        foreach (var player in mode.hordeConfigs)
        {
            Check(player.waves.Length == 9, "actual exported scene retains nine waves per variant");
            for (int i = 0; i < player.waves.Length; i++)
            {
                var wave = player.waves[i];
                Check(wave.spawnAfterIntro && wave.doorQueues.Length == 5
                    && HordeSuperSchedule.Build(player, i, paths).Length == wave.enemyGuids.Length,
                    "actual exported wave retains executable queue/timing fields");
            }
        }
        typeof(HordeSuperRuntime).GetMethod("Validate", PrivateStatic).Invoke(null, new object[] { mode });
        Check(true, "actual exported scene passes production validation");
    }

    private static void LoadedAssembly(string json)
    {
        var current = typeof(HordeSuperJson).Assembly;
        var loaded = Assembly.Load(File.ReadAllBytes(current.Location));
        var parser = loaded.GetType("CustomStub.HordeSuperJson", true);
        var mode = parser.GetMethod("Parse", PrivateStatic).Invoke(null, new object[] { json });
        Check(mode != null && mode.GetType().Assembly == loaded && loaded != current,
            "byte-loaded runtime creates DTOs owned by the loaded assembly");
        var settings = mode.GetType().GetField("hordeSuper").GetValue(mode);
        Check(settings != null && (float)settings.GetType().GetField("scale").GetValue(settings) == 2f,
            "byte-loaded runtime decodes actual exported super settings");
        var players = (Array)mode.GetType().GetField("hordeConfigs").GetValue(mode);
        var player = players.GetValue(0);
        var waves = (Array)player.GetType().GetField("waves").GetValue(player);
        var wave = waves.GetValue(0);
        Check(players.Length == 4 && waves.Length == 9
            && (bool)wave.GetType().GetField("spawnAfterIntro").GetValue(wave),
            "byte-loaded runtime retains nested variants, waves and timing opt-in");
    }

    internal static void Run(string root)
    {
        DefaultsAndValues();
        InvalidValues();
        NumberCulture();
        var json = ScenePayload(root);
        CurrentScene(json);
        LoadedAssembly(json);
        Console.WriteLine("PASS HordeSuperJson: " + s_checks + " assertions using host LitJson source, current baked scene and Assembly.Load(bytes).");
    }
}
