using System;

namespace CustomStub
{
#pragma warning disable 0649 // Populated by HordeSuperJson from the baked carrier.
    // Mirrors the baked mode DTO, not editor types or sidecar file paths.
    [Serializable]
    internal sealed class HordeSuperMode
    {
        public string gameMode;
        public HordeSuperSettings hordeSuper;
        public HordeSuperPlayer[] hordeConfigs;
    }

    [Serializable]
    internal sealed class HordeSuperSettings
    {
        public int targetHealth = 300;
        public int repairCost = 450;
        public int recipeCount = 5;
        public float scale = 2f;
        public float targetDamage = 90f;
        public float kitchenDamage = 14f;
    }

    [Serializable]
    internal sealed class HordeSuperPlayer
    {
        public HordeSuperRule[] superDoorRules;
        public HordeSuperWave[] waves;
    }

    [Serializable]
    internal sealed class HordeSuperRule
    {
        public string doorPath;
        public int firstWave;
        public int everyNWaves;
        public int count;
        public int intervalSeconds;
    }

    [Serializable]
    internal sealed class HordeSuperWave
    {
        public string id;
        public string[] enemyGuids;
        public int[] spawnTimes;
        public int superEnemyCount;
        public HordeDoorQueue[] doorQueues;
        // Explicit opt-in: queue times start after the wave-number UI; legacy waves
        // retain the native wave clock, including time elapsed during that UI.
        public bool spawnAfterIntro;
    }

    [Serializable]
    internal sealed class HordeDoorQueue
    {
        public string doorPath;
        public int normalCount;
        public int level2Count;
        public int superCount;
        public int intervalSeconds;
        public int startTimeSeconds;
    }
#pragma warning restore 0649

    internal static class HordeSuperSchedule
    {
        internal sealed class Event
        {
            internal int sourceIndex;
            internal int door = -1;
            internal int previous = -1;
            internal int interval;
            internal int openingPrevious = -1;
            internal int openingInterval;
            internal int tier; // 0 legacy native; 1 bread; 2 apple; 3 super
            internal int time;
        }

        internal static int Count(HordeSuperRule rule, HordeSuperWave wave, int waveNumber)
        {
            if (wave.superEnemyCount < 0) return 0;
            if (wave.superEnemyCount > 0) return wave.superEnemyCount;
            return waveNumber >= rule.firstWave && (waveNumber - rule.firstWave) % rule.everyNWaves == 0
                ? rule.count : 0;
        }

        internal static Event[] Build(HordeSuperPlayer player, int waveIndex, string[] doorPaths)
        {
            var wave = player.waves[waveIndex];
            if (wave.spawnAfterIntro && !HasQueues(wave))
                throw new InvalidOperationException("Post-intro scheduling requires explicit door queues");
            if (HasQueues(wave))
            {
                var queues = (HordeDoorQueue[])wave.doorQueues.Clone();
                foreach (var queue in queues)
                    if (queue == null) throw new InvalidOperationException("Null door queue");
                Array.Sort(queues, delegate(HordeDoorQueue a, HordeDoorQueue b)
                    { return string.Compare(a.doorPath, b.doorPath, StringComparison.Ordinal); });
                if (wave.superEnemyCount != 0) throw new InvalidOperationException("Explicit queues require superEnemyCount=0");
                var events = new System.Collections.Generic.List<Event>();
                string previousPath = null;
                foreach (var queue in queues)
                {
                    if (string.IsNullOrEmpty(queue.doorPath) || queue.doorPath == previousPath
                        || queue.normalCount < 0 || queue.level2Count < 0 || queue.superCount < 0
                        || queue.intervalSeconds < 0 || queue.startTimeSeconds < 0)
                        throw new InvalidOperationException("Invalid/duplicate door queue");
                    previousPath = queue.doorPath;
                    var count = (long)queue.normalCount + queue.level2Count + queue.superCount;
                    if (count > 256 - events.Count) throw new InvalidOperationException("Door queues exceed 256 events");
                    var door = Array.IndexOf(doorPaths, queue.doorPath);
                    if (door < 0) throw new InvalidOperationException("Missing queue door: " + queue.doorPath);
                    var previous = -1;
                    for (int k = 0; k < count; k++)
                    {
                        var index = events.Count;
                        var time = (long)queue.startTimeSeconds + (long)k * queue.intervalSeconds;
                        if (time > int.MaxValue) throw new InvalidOperationException("Door queue spawn time overflow");
                        events.Add(new Event { sourceIndex = index, door = door, previous = previous,
                            interval = queue.intervalSeconds, time = (int)time,
                            tier = k < queue.normalCount ? 1 : (k < (long)queue.normalCount + queue.level2Count ? 2 : 3) });
                        previous = index;
                    }
                }
                if (events.Count == 0 || events.Count != wave.enemyGuids.Length || wave.spawnTimes == null || wave.spawnTimes.Length != events.Count)
                    throw new InvalidOperationException("Queue/native event count mismatch");
                foreach (var item in events)
                    if (wave.spawnTimes[item.sourceIndex] != item.time) throw new InvalidOperationException("Queue/native spawn time mismatch");
                if (wave.spawnAfterIntro)
                {
                    // Only door heads participate. A late frame must not collapse
                    // authored opening gaps into a burst, but a waiting head must
                    // not block later events on a door which has already opened.
                    var openings = events.FindAll(delegate(Event item) { return item.previous < 0; });
                    openings.Sort(delegate(Event a, Event b)
                    {
                        var timeOrder = a.time.CompareTo(b.time);
                        // Source indices follow canonical ordinal door order.
                        return timeOrder != 0 ? timeOrder : a.sourceIndex.CompareTo(b.sourceIndex);
                    });
                    for (int i = 1; i < openings.Count; i++)
                    {
                        openings[i].openingPrevious = openings[i - 1].sourceIndex;
                        openings[i].openingInterval = openings[i].time - openings[i - 1].time;
                    }
                }
                return events.ToArray();
            }
            var result = new Event[wave.enemyGuids.Length];
            for (int i = 0; i < result.Length; i++) result[i] = new Event { sourceIndex = i, time = wave.spawnTimes[i] };
            var rules = player.superDoorRules == null ? new HordeSuperRule[0]
                : (HordeSuperRule[])player.superDoorRules.Clone();
            Array.Sort(rules, delegate(HordeSuperRule a, HordeSuperRule b)
                { return string.Compare(a.doorPath, b.doorPath, StringComparison.Ordinal); });
            var cursor = 0;
            foreach (var rule in rules)
            {
                var door = Array.IndexOf(doorPaths, rule.doorPath);
                if (door < 0) throw new InvalidOperationException("Missing super door: " + rule.doorPath);
                var count = Count(rule, wave, waveIndex + 1);
                if (count > result.Length - cursor) throw new InvalidOperationException("Super replacements exceed native events");
                for (int k = 0; k < count; k++, cursor++)
                {
                    result[cursor].door = door;
                    result[cursor].previous = k == 0 ? -1 : cursor - 1;
                    result[cursor].interval = rule.intervalSeconds;
                    result[cursor].tier = 3;
                }
            }
            return result;
        }

        internal static bool HasQueues(HordeSuperWave wave)
        {
            return wave.doorQueues != null && wave.doorQueues.Length > 0;
        }

        // An event and a free door are chosen together. A blocked reserved event must
        // never hold an unrelated free door while waiting for its own door to clear.
        internal static bool Eligible(Event item, int[] times, bool[] done, double[] spawnedAt,
            double now, bool[] free)
        {
            if (done[item.sourceIndex] || times[item.sourceIndex] > now) return false;
            if (item.previous >= 0 && (!done[item.previous] || now < spawnedAt[item.previous] + item.interval)) return false;
            if (item.openingPrevious >= 0 && (!done[item.openingPrevious]
                || now < spawnedAt[item.openingPrevious] + item.openingInterval)) return false;
            if (item.door >= 0) return free[item.door];
            for (int i = 0; i < free.Length; i++) if (free[i]) return true;
            return false;
        }
    }
}
