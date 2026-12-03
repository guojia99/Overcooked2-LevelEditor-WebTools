using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;

internal static class NativeContracts
{
    internal static int Run(string root)
    {
        var count = 0;
        using (var assembly = AssemblyDefinition.ReadAssembly(Path.Combine(root, "Library/ScriptAssemblies/Assembly-CSharp.dll")))
        {
            var module = assembly.MainModule;
            var score = module.GetType("GameModes.Horde.TeamScoreStats");
            if (score == null || !score.IsValueType || !score.IsPublic) throw new Exception("Missing public native score struct");
            foreach (var name in new[] { "TotalHealth", "TotalMoneyEarned", "TotalMoneySpent", "TotalEnemiesDefeated" })
            {
                var found = false;
                foreach (var field in score.Fields)
                    if (field.Name == name && field.IsPublic && !field.IsStatic && !field.IsInitOnly
                        && field.FieldType.FullName == "System.Int32") found = true;
                if (!found) throw new Exception("Missing native score int field " + name);
                count++;
            }
            var scoreMethods = 0;
            foreach (var method in score.Methods)
                if (method.Name == "Serialise" || method.Name == "Deserialise")
                {
                    var writing = method.Name == "Serialise";
                    var streamName = "BitStream.BitStream" + (writing ? "Writer" : "Reader");
                    if (!method.IsPublic || method.IsStatic || method.Parameters.Count != 1
                        || method.Parameters[0].ParameterType.FullName != streamName
                        || method.ReturnType.FullName != (writing ? "System.Void" : "System.Boolean"))
                        throw new Exception("Native score signature changed: " + method.FullName);
                    var streamCalls = 0;
                    foreach (var instruction in method.Body.Instructions)
                    {
                        var called = instruction.Operand as MethodReference;
                        if (called == null) continue;
                        if (called.DeclaringType.FullName != streamName || called.Name != (writing ? "Write" : "ReadUInt32")
                            || called.ReturnType.FullName != (writing ? "System.Void" : "System.UInt32")
                            || !called.HasThis || called.Parameters.Count != (writing ? 2 : 1)
                            || called.Parameters[writing ? 1 : 0].ParameterType.FullName != "System.Int32"
                            || (writing && called.Parameters[0].ParameterType.FullName != "System.UInt32"))
                            throw new Exception("Native score stream API changed: " + called.FullName);
                        streamCalls++;
                    }
                    if (streamCalls != 4) throw new Exception("Expected four native score stream calls");
                    scoreMethods++;
                    count++;
                }
            if (scoreMethods != 2) throw new Exception("Missing/ambiguous native score methods");
            var methods = new[] {
                "MultiplayerController|ScanEntities|1", "GameUtils|GetLevelConfig|0", "GameUtils|GetGameSession|0",
                "NetworkUtils|RegisterSpawnablePrefab|2", "NetworkUtils|ServerSpawnPrefab|4", "CoroutineUtils|TimerRoutine|2",
                "GameModes.Horde.ServerHordeTarget|StartSynchronising|1", "GameModes.Horde.ClientHordeTarget|StartSynchronising|1",
                "GameModes.Horde.ServerHordeTarget|GenerateSpawnPosition|1", "GameModes.Horde.ServerHordeEnemy|Setup|2",
                "GameModes.Horde.ServerHordeFlowController|StartSynchronising|1", "GameModes.Horde.ClientHordeFlowController|StartSynchronising|1",
                "GameModes.Horde.ServerHordeFlowController|RunWaves|2", "GameModes.Horde.ServerHordeFlowController|AnyAlive|0",
                "GameModes.Horde.ServerHordeFlowController|RemoveDead|0", "Team17.Online.Multiplayer.Messaging.ServerSynchroniserBase|SendServerEvent|1",
                "GameModes.Horde.HordeFlowMessage|BeginWave|3", "GameModes.Horde.HordeFlowMessage|EndWave|3",
                "GameModes.Horde.HordeFlowMessage|Spawn|3", "GameModes.Horde.HordeFlowMessage|EntryAdded|3",
                "GameModes.Horde.ServerHordeTarget|CanInteract|0", "GameModes.Horde.ClientHordeTarget|CanInteract|0",
                "GameModes.Horde.ServerHordeTarget|OnBeginInteract|2", "GameModes.Horde.ServerHordeTarget|OnEndInteract|1",
                "GameModes.Horde.ServerHordeTarget|UpdateSynchronising|0", "GameModes.Horde.HordeTargetMessage|Health|2",
                "ServerInteractable|SetInteractionSuppressed|1" };
            foreach (var spec in methods)
            {
                var parts = spec.Split('|');
                var type = module.GetType(parts[0]);
                var hits = 0;
                if (type != null) foreach (var method in type.Methods)
                    if (method.Name == parts[1] && method.Parameters.Count == int.Parse(parts[2])) hits++;
                if (hits != 1) throw new Exception("Native method missing/ambiguous: " + spec);
                count++;
            }
            var fields = new Dictionary<string, string[]> {
                { "GameModes.Horde.ServerHordeFlowController", new[] { "m_targets", "m_enemies", "m_entries", "m_waveTime", "m_waveIndex", "m_score", "m_message", "m_flowLayerId" } },
                { "GameModes.Horde.HordeWavesData", new[] { "m_waves" } },
                { "GameModes.Horde.HordeWaveData", new[] { "m_spawns", "m_recipes", "m_intervalSeconds" } },
                { "GameModes.Horde.HordeSpawnData", new[] { "m_prefab", "m_spawnTimeSeconds" } },
                { "GameModes.Horde.HordeEnemy", new[] { "m_recipeCount", "m_targetDamage", "m_kitchenDamage", "m_attackTargetFrequencySeconds", "m_attackKitchenFrequencySeconds" } },
                { "GameModes.Horde.HordeTarget", new[] { "m_targetRadius", "m_spawnRadius" } },
                { "GameModes.Horde.HordeLevelConfig", new[] { "m_targetHealth", "m_targetRepairCostMax", "m_waves", "m_targetRepairSpeed", "m_targetRepairThreshold" } },
                { "GameModes.Horde.ServerHordeTarget", new[] { "m_levelConfig", "m_interactors", "m_repairAmount", "m_interactable", "m_message" } },
                { "GameModes.Horde.ClientHordeTarget", new[] { "m_levelConfig" } },
                { "Team17.Online.Multiplayer.Messaging.SpawnableEntityCollection", new[] { "m_spawnables", "m_callbacks" } },
                { "RecipeList", new[] { "m_recipes" } },
                { "GameSession/GameLevelSettings", new[] { "SceneDirectoryVarientEntry" } },
                { "SceneDirectoryData/PerPlayerCountDirectoryEntry", new[] { "PlayerCount" } }
            };
            foreach (var pair in fields)
            {
                var type = module.GetType(pair.Key);
                if (type == null) throw new Exception("Missing native type " + pair.Key);
                foreach (var name in pair.Value)
                {
                    var found = false;
                    foreach (var field in type.Fields) if (field.Name == name) found = true;
                    if (!found) throw new Exception("Missing native field " + pair.Key + "." + name);
                    count++;
                }
            }
            foreach (var name in new[] { "GameModes.Horde.ServerHordeTarget", "GameModes.Horde.ClientHordeTarget" })
            {
                var found = false;
                foreach (var prop in module.GetType(name).Properties)
                    if (prop.Name == "Health" && prop.SetMethod != null && prop.PropertyType.FullName == "System.Single") found = true;
                if (!found) throw new Exception("Missing float Health setter " + name);
                count++;
            }
            var spawnMessage = module.GetType("Team17.Online.Multiplayer.Messaging.SpawnEntityMessage");
            var fourBits = false;
            foreach (var field in spawnMessage.Fields) if (field.Name == "kBitsPerSpawnableID" && Convert.ToInt32(field.Constant) == 4) fourBits = true;
            if (!fourBits) throw new Exception("Native prefab ID width changed");
            count++;
            var deltaTime = false;
            foreach (var method in module.GetType("TimeManager").Methods)
                if (method.Name == "GetDeltaTime" && method.IsStatic && method.Parameters.Count == 1
                    && method.Parameters[0].ParameterType.FullName == "UnityEngine.GameObject"
                    && method.ReturnType.FullName == "System.Single") deltaTime = true;
            if (!deltaTime) throw new Exception("Missing exact TimeManager.GetDeltaTime(GameObject) overload");
            count++;
        }
        Console.WriteLine("PASS Native host metadata: " + count + " signatures/fields/4-bit capacity checked against Library DLL; no Unity execution.");
        return count;
    }
}
