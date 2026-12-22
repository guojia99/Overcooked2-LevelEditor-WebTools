using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CustomStub
{
    /// <summary>
    /// Web 寿司（commonW5/custom_recipes/sushi）含虾组合的装盘视觉补全。
    ///
    /// 原版寿司装盘：盘内组合先被 OptionalSushi 通配（optional=[海苔,米饭,青瓜,
    /// 生虾片]）接住 → 实例化 CompositeSushi 载体（ComboCosmeticDecisions +
    /// SushiCosmeticPrefabs 组合查找表）：[海苔+米饭]=寿司卷、[海苔+米饭+鱼]=
    /// m_recipe_sushi_01、[海苔+米饭+青瓜]=m_recipe_sushi_03、
    /// [海苔+米饭+青瓜+鱼]=m_recipe_sushi_04；查不到的组合落到
    /// Plated_Sushi_Wrong_01（"错误组合"兜底，视觉上是未完成的卷）。
    ///
    /// 两类缺口：
    ///  1) 含虾组合在原版查找表里没有条目 → 完成后仍显示 Wrong 兜底（卷）。
    ///  2) 含「鱼+虾」的组合跨原版两张通配表、无节点可匹配 → 黑块；由
    ///     Web_Sushi_OptionalCombo（optional 五材通配，保存菜谱时编辑器自动
    ///     注册进 optionalRecipeMatchListItems）把任意中间组合接到本载体。
    ///
    /// 本关菜谱就绪后预热，最迟于首个 ComboCosmeticDecisions.Start 前克隆查找表
    /// 并追加条目（条目内容复用表内原版节点，uID 语义一致，匹配/收容限制都走
    /// 原版机制）：
    ///   成品：[海苔+米饭+虾]→m_recipe_sushi_01（鲜虾寿司占位：鱼寿司模型）、
    ///         [海苔+米饭+虾+青瓜]→m_recipe_sushi_03（虾什锦占位：黄瓜寿司）、
    ///         [海苔+米饭+鱼+虾+青瓜]→m_recipe_sushi_04（大满贯：什锦寿司）；
    ///   中间态（含「鱼+虾」、未集齐五材）：
    ///         无海苔 → 鱼虾拼盘（单鱼盘 + 虾片并排组合模板；+青瓜=拼盘+散黄瓜片）；
    ///         有海苔 → 寿司卷（复用原版 [海苔+米饭] 条目的 Plated_Seaweed_Rice）。
    /// 克隆时一次性 CacheAssembledOrderNodes（含新条目），Start 复用缓存。
    /// 拼盘模板放在本关共享的隐藏父物体下，复制到盘中时子物体立即可见。
    /// 仅处理名字含 "Sushi" 的组合查找表（SushiCosmeticPrefabs）；bundle47
    /// 不可达或缺节点时静默跳过，保持原版行为。
    /// </summary>
    public static class SushiPrawnCombos
    {
        const string BundleName = "bundle47";

        // 原版 orderdefinition 节点 uID（data/orderdefinitions/**，bundle18）。
        const int UidSeaweed = 29396;
        const int UidBoiledSushiRice = 18724;
        const int UidSushiFish = 23600;
        const int UidSushiPrawn = 21875;
        const int UidCucumber = 37422;

        static bool s_patched;
        static bool s_active;
        static bool s_warned;
        static FieldInfo s_lookupField;
        static FieldInfo s_recipeList;
        static readonly Dictionary<UnityEngine.Object, UnityEngine.Object> s_lookups =
            new Dictionary<UnityEngine.Object, UnityEngine.Object>();
        static GameObject s_templates;
        static Scene s_scene;
        static bool s_hasScene;

        internal static void OnSceneChanged(Scene scene)
        {
            if (s_hasScene && s_scene == scene) return;
            s_hasScene = true;
            s_scene = scene;
            s_active = false;
            s_warned = false;
            foreach (var clone in s_lookups.Values)
                if (clone != null) UnityEngine.Object.Destroy(clone);
            s_lookups.Clear();
            if (s_templates != null) UnityEngine.Object.Destroy(s_templates);
            s_templates = null;
        }

        internal static void SetSceneActive(bool active) { s_active = active; }

        static void WarnOnce(Exception ex)
        {
            if (s_warned) return;
            s_warned = true;
            StubLog.LogWarn("[Sushi] 保留原版装盘模型: " + ex.Message);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        internal static void Install()
        {
            if (s_patched) return;
            Type combo = GameApi.Find("ComboCosmeticDecisions");
            if (combo == null) return;
            MethodInfo start = combo.GetMethod("Start",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            s_lookupField = FindField(combo, "m_comboPrefabLookup");
            if (start == null || s_lookupField == null) return;
            Harmony harmony = new Harmony("oc2.sushi.prawn-combos");
            harmony.Patch(start, new HarmonyMethod(typeof(SushiPrawnCombos).GetMethod(
                "BeforeCarrierStart", BindingFlags.Static | BindingFlags.NonPublic)));
            s_patched = true;

            // 客户端装好本关菜谱后再预热，避免在靠近食材时才首次装载模型。
            // 老宿主没有这个入口时，仍可在第一个载体 Start 时延迟准备。
            Type flow = GameApi.Find("ClientKitchenFlowControllerBase");
            s_recipeList = FindField(flow, "m_cachedRecipeList");
            if (s_recipeList == null) return;
            MethodInfo cache = flow.GetMethod("CacheRecipeListData",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (cache != null)
                harmony.Patch(cache, null, new HarmonyMethod(typeof(SushiPrawnCombos).GetMethod(
                    "AfterRecipeCache", BindingFlags.Static | BindingFlags.NonPublic)));
        }

        static void AfterRecipeCache(object __instance)
        {
            if (!s_active) return;
            try
            {
                object[] orders = s_recipeList.GetValue(__instance) as object[];
                if (orders == null) return;
                foreach (object order in orders)
                {
                    if (ReadUid(order) != 58323027) continue;
                    var field = FindField(order.GetType(), "m_platingPrefab");
                    GameObject prefab = field == null ? null : field.GetValue(order) as GameObject;
                    if (prefab == null) continue;
                    var carrier = prefab.GetComponent(s_lookupField.DeclaringType);
                    if (carrier != null) Prepare(s_lookupField.GetValue(carrier) as UnityEngine.Object, orders);
                    break;
                }
            }
            catch (Exception ex) { WarnOnce(ex); }
        }

        // 只改实例指针。相同原表的所有盘子共用一份克隆和拼盘，不随首盘销毁。
        static void BeforeCarrierStart(MonoBehaviour __instance)
        {
            if (!s_active || __instance == null) return;
            try
            {
                var src = s_lookupField.GetValue(__instance) as UnityEngine.Object;
                var clone = Prepare(src, null);
                if (clone != null) s_lookupField.SetValue(__instance, clone);
            }
            catch (Exception ex) { WarnOnce(ex); }
        }

        static UnityEngine.Object Prepare(UnityEngine.Object src, object[] orders)
        {
            if (src == null) return null;
            UnityEngine.Object clone;
            if (s_lookups.TryGetValue(src, out clone)) return clone;
            if (src.name.IndexOf("Sushi", StringComparison.OrdinalIgnoreCase) < 0 || s_lookups.ContainsValue(src))
                return null;
            if (orders == null)
            {
                orders = GameApi.GetAllOrderNodes();
                // 菜谱尚未就绪时不缓存缺少统一虾/青瓜的半张表。
                if (s_recipeList != null && (orders == null || orders.Length == 0)) return null;
                // 预热失败可在首盘再试；实际装盘仍失败则不再逐盘加载。
                s_lookups.Add(src, null);
            }
            clone = BuildLookup(src, orders);
            if (clone != null) s_lookups[src] = clone;
            return clone;
        }

        static UnityEngine.Object BuildLookup(UnityEngine.Object src, object[] orders)
        {
            FieldInfo arrField = FindField(src.GetType(), "m_lookupArray");
            if (arrField == null) return null;
            Array arr = arrField.GetValue(src) as Array;
            if (arr == null || arr.Length == 0) return null;

            UnityEngine.Object seaweed = null;
            UnityEngine.Object rice = null;
            UnityEngine.Object fish = null;
            UnityEngine.Object prawn = null;
            UnityEngine.Object cucumber = null;
            CollectNodes(arr, ref seaweed, ref rice, ref fish, ref prawn, ref cucumber);
            if (seaweed == null || rice == null || fish == null || prawn == null || cucumber == null)
                return null;

            GameObject fishSushi = LoadMealModel(arr, "m_recipe_sushi_01");
            GameObject cucumberSushi = LoadMealModel(arr, "m_recipe_sushi_03");
            GameObject assortedSushi = LoadMealModel(arr, "m_recipe_sushi_04");
            if (fishSushi == null || cucumberSushi == null || assortedSushi == null)
                return null;

            // 中间态素材：卷 = 原版 [海苔+米饭] 条目的 Plated_Seaweed_Rice；
            // 鱼虾拼盘 = 原版单鱼盘 + 虾片（+青瓜=拼盘+散黄瓜片）组合模板。
            GameObject rollPrefab = FindRollPrefab(arr);
            GameObject fishSingle = FindSinglePrefab(arr, UidSushiFish);
            GameObject prawnSingle = FindSinglePrefab(arr, UidSushiPrawn);
            GameObject cucumberSingle = FindSinglePrefab(arr, UidCucumber);
            if (s_templates == null)
            {
                s_templates = new GameObject("SushiTemplates");
                s_templates.SetActive(false);
            }
            GameObject platterFP = null;
            GameObject platterFPC = null;
            if (fishSingle != null && prawnSingle != null)
            {
                platterFP = BuildPlatterTemplate(s_templates.transform, "web_sushi_platter_fp",
                    new GameObject[] { fishSingle, prawnSingle },
                    new Vector3[] { new Vector3(-0.22f, 0f, 0.05f), new Vector3(0.22f, 0f, -0.05f) });
                if (cucumberSingle != null)
                    platterFPC = BuildPlatterTemplate(s_templates.transform, "web_sushi_platter_fpc",
                        new GameObject[] { fishSingle, prawnSingle, cucumberSingle },
                        new Vector3[] { new Vector3(-0.22f, 0f, 0.08f), new Vector3(0.22f, 0f, -0.02f), new Vector3(0f, 0f, 0.18f) });
            }

            var entries = new List<object>(arr.Length + 16);
            foreach (object entry in arr) entries.Add(entry);
            AppendEntry(entries, new UnityEngine.Object[] { seaweed, rice, prawn }, fishSushi);
            AppendEntry(entries, new UnityEngine.Object[] { seaweed, rice, prawn, cucumber }, cucumberSushi);
            AppendEntry(entries, new UnityEngine.Object[] { seaweed, rice, fish, prawn, cucumber }, assortedSushi);
            // 中间态：无海苔 → 鱼虾拼盘（+青瓜 → 拼盘+散黄瓜片）；
            //          有海苔 → 寿司卷（卷制中）。
            if (platterFP != null)
            {
                AppendEntry(entries, new UnityEngine.Object[] { fish, prawn }, platterFP);
                AppendEntry(entries, new UnityEngine.Object[] { rice, fish, prawn }, platterFP);
            }
            if (platterFPC != null)
            {
                AppendEntry(entries, new UnityEngine.Object[] { cucumber, fish, prawn }, platterFPC);
                AppendEntry(entries, new UnityEngine.Object[] { rice, cucumber, fish, prawn }, platterFPC);
            }
            if (rollPrefab != null)
            {
                AppendEntry(entries, new UnityEngine.Object[] { seaweed, fish, prawn }, rollPrefab);
                AppendEntry(entries, new UnityEngine.Object[] { seaweed, rice, fish, prawn }, rollPrefab);
                AppendEntry(entries, new UnityEngine.Object[] { seaweed, cucumber, fish, prawn }, rollPrefab);
            }
            AddUnifiedEntries(entries, orders);
            // Unity 克隆后原表条目的非序列化缓存也应各自独立。只复制新条目，一次扩容。
            var clone = UnityEngine.Object.Instantiate(src);
            try
            {
                var original = (Array)arrField.GetValue(clone);
                Array all = Array.CreateInstance(arr.GetType().GetElementType(), entries.Count);
                Array.Copy(original, all, original.Length);
                for (int i = original.Length; i < entries.Count; i++) all.SetValue(entries[i], i);
                arrField.SetValue(clone, all);
                var cached = FindField(clone.GetType(), "m_cachedAssembledOrderNodes");
                if (cached != null) cached.SetValue(clone, false);
                MethodInfo cache = clone.GetType().GetMethod("CacheAssembledOrderNodes", Type.EmptyTypes);
                if (cache != null) cache.Invoke(clone, null);
                return clone;
            }
            catch
            {
                UnityEngine.Object.Destroy(clone);
                throw;
            }
        }

        // The unified menu uses ordinary prawn and DLC11 cucumber. Use the actual
        // optional's nodes, never rewrite the native definitions or shared lookup.
        static void AddUnifiedEntries(List<object> entries, object[] orders)
        {
            if (orders == null) return;
            UnityEngine.Object prawn = null, cucumber = null;
            foreach (object order in orders)
            {
                if (ReadUid(order) != 58323027) continue; // Web_Sushi_OptionalCombo
                FieldInfo optional = FindField(order.GetType(), "m_optional");
                Array parts = optional == null ? null : optional.GetValue(order) as Array;
                if (parts == null) return;
                foreach (UnityEngine.Object part in parts)
                {
                    if (ReadUid(part) == 21874) prawn = part;
                    if (ReadUid(part) == 151714) cucumber = part;
                }
                break;
            }
            if (prawn == null && cucumber == null) return;

            // The optional is checked before scored recipes. For the five-item
            // combination keep its own model instead of a second, competing entry.
            GameObject grandSlam = null;
            foreach (object order in orders)
            {
                if (ReadUid(order) != 58323026) continue; // Web_Sushi_GrandSlam
                FieldInfo model = FindField(order.GetType(), "m_platingPrefab");
                if (model != null) grandSlam = model.GetValue(order) as GameObject;
                break;
            }
            FieldInfo contentField = FindField(entries[0].GetType(), "m_content");
            FieldInfo prefabField = FindField(entries[0].GetType(), "m_prefab");
            int originalCount = entries.Count;
            for (int index = 0; index < originalCount; index++)
            {
                object entry = entries[index];
                var parts = contentField.GetValue(entry) as UnityEngine.Object[];
                var prefab = prefabField.GetValue(entry) as GameObject;
                if (parts == null || prefab == null) continue;
                var mapped = new UnityEngine.Object[parts.Length];
                bool changed = false;
                for (int i = 0; i < parts.Length; i++)
                {
                    int id = ReadUid(parts[i]);
                    mapped[i] = id == UidSushiPrawn && prawn != null ? prawn :
                        id == UidCucumber && cucumber != null ? cucumber : parts[i];
                    if (mapped[i] != parts[i]) changed = true;
                }
                if (changed) AppendEntry(entries, mapped, mapped.Length == 5 && grandSlam != null ? grandSlam : prefab);
            }
        }

        // 模板自身保持激活，隐藏父物体不会被复制到盘中。
        const float PlatterPartScale = 0.7f;

        static GameObject BuildPlatterTemplate(Transform parent, string name, GameObject[] parts, Vector3[] offsets)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            for (int i = 0; i < parts.Length; i++)
            {
                GameObject part = UnityEngine.Object.Instantiate(
                    parts[i], root.transform, false) as GameObject;
                if (part == null) continue;
                part.transform.localPosition = offsets[i] * PlatterPartScale;
                part.transform.localScale *= PlatterPartScale;
            }
            return root;
        }

        /// <summary>原版 [海苔+米饭]（寿司卷）条目的成品 prefab（Plated_Seaweed_Rice）。</summary>
        static GameObject FindRollPrefab(Array arr)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                object entry = arr.GetValue(i);
                if (entry == null) continue;
                FieldInfo contentField = FindField(entry.GetType(), "m_content");
                FieldInfo prefabField = FindField(entry.GetType(), "m_prefab");
                if (contentField == null || prefabField == null) continue;
                System.Collections.IList contents = contentField.GetValue(entry) as System.Collections.IList;
                if (contents == null || contents.Count != 2) continue;
                int uidA = ReadUid(contents[0]);
                int uidB = ReadUid(contents[1]);
                bool pair = (uidA == UidSeaweed && uidB == UidBoiledSushiRice)
                    || (uidA == UidBoiledSushiRice && uidB == UidSeaweed);
                if (!pair) continue;
                GameObject prefab = prefabField.GetValue(entry) as GameObject;
                if (prefab != null)
                    return prefab;
            }
            return null;
        }

        /// <summary>单节点条目（如 [鱼]→单鱼盘、[虾]→虾片、[青瓜]→黄瓜片）的 prefab。</summary>
        static GameObject FindSinglePrefab(Array arr, int uid)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                object entry = arr.GetValue(i);
                if (entry == null) continue;
                FieldInfo contentField = FindField(entry.GetType(), "m_content");
                FieldInfo prefabField = FindField(entry.GetType(), "m_prefab");
                if (contentField == null || prefabField == null) continue;
                System.Collections.IList contents = contentField.GetValue(entry) as System.Collections.IList;
                if (contents == null || contents.Count != 1) continue;
                if (ReadUid(contents[0]) != uid) continue;
                GameObject prefab = prefabField.GetValue(entry) as GameObject;
                if (prefab != null)
                    return prefab;
            }
            return null;
        }

        /// <summary>从现有条目里按 uID 收集五个原版节点（条目内容即节点直引）。</summary>
        static void CollectNodes(
            Array arr,
            ref UnityEngine.Object seaweed,
            ref UnityEngine.Object rice,
            ref UnityEngine.Object fish,
            ref UnityEngine.Object prawn,
            ref UnityEngine.Object cucumber)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                object entry = arr.GetValue(i);
                if (entry == null) continue;
                FieldInfo contentField = FindField(entry.GetType(), "m_content");
                if (contentField == null) continue;
                System.Collections.IList contents = contentField.GetValue(entry) as System.Collections.IList;
                if (contents == null) continue;
                for (int j = 0; j < contents.Count; j++)
                {
                    UnityEngine.Object node = contents[j] as UnityEngine.Object;
                    if (node == null) continue;
                    int uid = ReadUid(node);
                    if (uid == UidSeaweed) seaweed = node;
                    else if (uid == UidBoiledSushiRice) rice = node;
                    else if (uid == UidSushiFish) fish = node;
                    else if (uid == UidSushiPrawn) prawn = node;
                    else if (uid == UidCucumber) cucumber = node;
                }
            }
        }

        static void AppendEntry(List<object> entries, UnityEngine.Object[] contents, GameObject prefab)
        {
            Type entryType = entries[0].GetType();
            FieldInfo contentField = FindField(entryType, "m_content");
            FieldInfo prefabField = FindField(entryType, "m_prefab");
            object entry = Activator.CreateInstance(entryType);
            Type elemType = contentField.FieldType.GetElementType();
            Array contentArr = Array.CreateInstance(elemType, contents.Length);
            for (int i = 0; i < contents.Length; i++)
                contentArr.SetValue(contents[i], i);
            contentField.SetValue(entry, contentArr);
            prefabField.SetValue(entry, prefab);

            entries.Add(entry);
        }

        static int ReadUid(object node)
        {
            if (node == null) return 0;
            FieldInfo f = FindField(node.GetType(), "m_uID");
            if (f == null) return 0;
            object v = f.GetValue(node);
            if (v is int) return (int)v;
            return 0;
        }

        // 优先复用原表直引。仅在缺项时从已加载的 bundle47 取，不依赖编辑器宿主。
        static GameObject LoadMealModel(Array entries, string name)
        {
            var field = FindField(entries.GetValue(0).GetType(), "m_prefab");
            if (field != null)
                foreach (object entry in entries)
                {
                    GameObject model = entry == null ? null : field.GetValue(entry) as GameObject;
                    if (model != null && string.Equals(model.name, name, StringComparison.OrdinalIgnoreCase))
                        return model;
                }
            var bundle = GameApi.GetAssetBundle(BundleName);
            return bundle == null ? null : bundle.LoadAsset<GameObject>("assets/prefabs/meals/" + name + ".prefab");
        }

        /// <summary>实例字段在基类上时，GetField 不会往上找。</summary>
        static FieldInfo FindField(Type type, string name)
        {
            while (type != null)
            {
                FieldInfo f = type.GetField(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) return f;
                type = type.BaseType;
            }
            return null;
        }
    }
}
