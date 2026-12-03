#!/usr/bin/env python3
"""Compile the actual RecipeGuiRepair with C#4/net8 Unity doubles and run it.

Requires Python 3 and dotnet SDK 8. Repository assets are read only. All generated
sources, SDK state and build output live below the approved opencode temp root.
The real menu collector is extracted against minimal native mode field doubles.
Star fixtures read original YAML references; no recipe-repair algorithm is copied.
This checks data mutations, not Unity serialization, rendered GUI or player code.
"""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile


ROOT = Path(__file__).resolve().parents[2]
PRODUCTION = ROOT / "Assets/Editor/LayoutEditor/LayoutEditorRecipeGuiRepair.cs"
TEMP_ROOT = Path("/var/folders/p8/b3ryxj6s1bd4wgsspxzhfnw40000gn/T/opencode")
STAR = ROOT / "Assets/LevelSets/star"


def field(text, name):
    """Read one two-space Unity YAML field, including its sequence lines."""
    match = re.search(r"^  " + re.escape(name) + r":([^\n]*(?:\n  -[^\n]*)*)", text, re.M)
    if not match:
        raise AssertionError("Missing YAML field: " + name)
    return match.group(1).strip()


def refs(text, name):
    return re.findall(r"guid: ([0-9a-f]{32})", field(text, name))


def guid(path):
    text = Path(str(path) + ".meta").read_text(encoding="utf-8-sig")
    match = re.search(r"^guid: ([0-9a-f]{32})$", text, re.M)
    if not match:
        raise AssertionError("Missing asset GUID: " + str(path))
    return match.group(1)


def extract(source, declaration):
    matches = list(re.finditer(declaration, source))
    if len(matches) != 1:
        raise AssertionError("Expected one declaration: " + declaration)
    start = source.index("{", matches[0].start())
    depth = 0
    tokens = r'@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|//[^\n]*|/\*[\s\S]*?\*/|[{}]'
    for token in re.finditer(tokens, source[start:]):
        if token.group() == "{":
            depth += 1
        elif token.group() == "}":
            depth -= 1
            if depth == 0:
                return source[matches[0].start():start + token.end()]
    raise AssertionError("Unbalanced declaration: " + declaration)


def level_fixture(level, config_root):
    text = level.read_text(encoding="utf-8-sig")
    configs = []
    for player in range(1, 5):
        path = config_root / ("config_" + str(player) + "p.asset")
        if refs(text, "config_" + str(player) + "p") != [guid(path)]:
            raise AssertionError("Unexpected player config reference: " + str(level))
        config = path.read_text(encoding="utf-8-sig")
        if refs(config, "hordeLevelConfig"):
            raise AssertionError("Campaign YAML fixture unexpectedly uses Horde")
        configs.append(dict(path=path.relative_to(ROOT).as_posix(), scripted=refs(config, "scriptedRecipes")))
    return dict(levelPath=level.relative_to(ROOT).as_posix(), levelType=int(field(text, "levelType")),
                debugRecipeCount=int(field(text, "debugRecipeCount")),
                menus=refs(text, "recipes"), optional=refs(text, "optionalRecipeMatchListItems"), configs=configs)


def star_fixture():
    nodes = []
    for relative in ("star010/Beef_Patty.asset", "star011/BeefPatty1.asset",
                     "star010/StrawberryDonut.asset", "star006/Super_Donut.asset"):
        path = STAR / "custom_recipes" / relative
        text = path.read_text(encoding="utf-8-sig")
        node = dict(guid=guid(path), path=path.relative_to(ROOT).as_posix(),
                    name=field(text, "m_Name"), type=int(field(text, "type")),
                    uid=int(field(text, "uID")), score=int(field(text, "score")))
        for name in ("cookingStepSO", "cookingStepIconSO", "cookingStepIcon",
                     "mixingIconSO", "mixingIcon", "icon", "iconSO",
                     "compositionSOs", "optionalSOs"):
            node[name] = refs(text, name)
        nodes.append(node)
    level = STAR / "data/star_6/LevelInfo_star_6.asset"
    text = level.read_text(encoding="utf-8-sig")
    step = ROOT / "Assets/common01/food/CookingSteps/DeepFatFryer.asset"
    icon = ROOT / "Assets/common01/food/CookingSteps/DeepFatFryerIcon.asset"
    result = level_fixture(level, level.parent)
    result.update(nodes=nodes, stepGuid=guid(step),
                  stepName=field(step.read_text(encoding="utf-8-sig"), "prefabName"),
                  iconGuid=guid(icon), iconPath=icon.relative_to(ROOT).as_posix())
    star8 = level_fixture(STAR / "data/star_8/LevelInfo_star_8.asset", ROOT / "Assets/Template/campaign")
    cakes = []
    for name in ("Potato", "Corn", "Shrimp", "Fish"):
        path = ROOT / ("Assets/commonW2/custom_recipes/fry/FriedMixed" + name + "Cake.asset")
        yaml = path.read_text(encoding="utf-8-sig")
        cakes.append(dict(guid=guid(path), path=path.relative_to(ROOT).as_posix(), name=field(yaml, "m_Name"),
                          type=int(field(yaml, "type")), uid=int(field(yaml, "uID")), score=int(field(yaml, "score")),
                          cookingStepIconSO=refs(yaml, "cookingStepIconSO")))
    assembly = STAR / "data/star_8/BurgerOptional.asset"
    assembly_yaml = assembly.read_text(encoding="utf-8-sig")
    star8.update(cakes=cakes, assemblyGuid=guid(assembly), assemblyPath=assembly.relative_to(ROOT).as_posix(),
                 assemblyType=int(field(assembly_yaml, "type")), assemblyOptional=refs(assembly_yaml, "optionalSOs"))
    result["star8"] = star8
    return result


HARNESS = r'''
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine;
using UnityEditor;
using LevelEditorStub;

namespace UnityEngine
{
    public class Object { public string name; }
    public class ScriptableObject : Object { }
    public class Sprite : Object { }
}
namespace LevelEditorStub
{
    public class PseudoPrefabSO : ScriptableObject { public string prefabName; }
    public interface ICustomRecipeOptional { }
    public class CustomRecipeSO : ScriptableObject
    {
        public enum RecipeType { Null, Composite, Cooked, Mixed, Ingredient, Item }
        public RecipeType type;
        public int uID, score;
        public PseudoPrefabSO cookingStepSO, cookingStepIconSO, mixingIconSO, iconSO;
        public Sprite cookingStepIcon, mixingIcon, icon;
        public ScriptableObject[] compositionSOs, optionalSOs;
    }
    public class AssemblyRecipe : CustomRecipeSO, ICustomRecipeOptional { }
    public class LevelInfoSO : ScriptableObject
    {
        public enum LevelType { Campaign, Dynamic, Horde }
        public LevelType levelType;
        public int debugRecipeCount;
        public ScriptableObject[] recipes, optionalRecipeMatchListItems;
        public RecipeListSO[] recipeListSOs;
        public LevelConfigSetupPerPlayerCountSO config_1p, config_2p, config_3p, config_4p;
    }
    public class RecipeListSO : ScriptableObject { public ScriptableObject[] recipes; }
    public class LevelConfigSetupPerPlayerCountSO : ScriptableObject
    { public ScriptableObject[] scriptedRecipes; public HordeLevelConfigSO hordeLevelConfig; }
    public class HordeLevelConfigSO : ScriptableObject { public HordeWaveDataSO[] hordeWaveDataSOs; }
    public class HordeWaveDataSO : ScriptableObject { public RecipeListSO recipeListSO; }
}
namespace UnityEditor
{
    public static class AssetDatabase
    {
        public static readonly Dictionary<string, UnityEngine.Object> Assets = new Dictionary<string, UnityEngine.Object>();
        public static T LoadAssetAtPath<T>(string path) where T : class
        { UnityEngine.Object value; return Assets.TryGetValue(path, out value) ? value as T : null; }
        public static string GetAssetPath(UnityEngine.Object value)
        { foreach (var pair in Assets) if (object.ReferenceEquals(value, pair.Value)) return pair.Key; return ""; }
    }
    public static class Undo
    {
        public static readonly List<UnityEngine.Object> Recorded = new List<UnityEngine.Object>();
        public static void RecordObject(UnityEngine.Object value, string label) { Recorded.Add(value); }
    }
    public static class EditorUtility
    {
        public static readonly List<UnityEngine.Object> Dirty = new List<UnityEngine.Object>();
        public static void SetDirty(UnityEngine.Object value) { Dirty.Add(value); }
    }
}
static class LayoutEditorLevelModeStore
{
    public static int Calls;
    public static ScriptableObject[] CollectAllRecipes(LevelInfoSO info)
    {
        Calls++;
        return CollectProductionRecipes(info);
    }
__COLLECTOR__
}
class Tests
{
    const string Owned = "Assets/LevelSets/star/custom_recipes/";
    const string Primary = "Assets/common01/food/CookingSteps/";
    const string Fallback = "Assets/common02/food/CookingSteps/icons/";
    static int cases, assertions;
    static void Check(bool pass, string message)
    { assertions++; if (!pass) throw new Exception(message); }
    static T Register<T>(string path, T value) where T : UnityEngine.Object
    { AssetDatabase.Assets.Add(path, value); return value; }
    static PseudoPrefabSO Icon(string name, bool fallback)
    { return Register((fallback ? Fallback : Primary) + name + ".asset", new PseudoPrefabSO { name = name }); }
    static CustomRecipeSO Recipe(string step, bool mixed)
    {
        return new CustomRecipeSO { type = mixed ? CustomRecipeSO.RecipeType.Mixed : CustomRecipeSO.RecipeType.Cooked,
            cookingStepSO = step == null ? null : new PseudoPrefabSO { prefabName = step }, uID = 71, score = 100 };
    }
    static LevelInfoSO Info(params ScriptableObject[] menu)
    { return Register("Assets/LevelSets/star/data/LevelInfo.asset", new LevelInfoSO { recipes = menu }); }
    static void Players(LevelInfoSO info, params LevelConfigSetupPerPlayerCountSO[] players)
    {
        if (players.Length != 4) throw new Exception("Fixture needs four player slots");
        info.config_1p = players[0]; info.config_2p = players[1]; info.config_3p = players[2]; info.config_4p = players[3];
    }
    static LevelConfigSetupPerPlayerCountSO Scripted(params ScriptableObject[] menu)
    { return new LevelConfigSetupPerPlayerCountSO { scriptedRecipes = menu }; }
    static LevelConfigSetupPerPlayerCountSO Horde(params ScriptableObject[] menu)
    {
        return new LevelConfigSetupPerPlayerCountSO { hordeLevelConfig = new HordeLevelConfigSO {
            hordeWaveDataSOs = new[] { null, new HordeWaveDataSO(),
                new HordeWaveDataSO { recipeListSO = new RecipeListSO() },
                new HordeWaveDataSO { recipeListSO = new RecipeListSO { recipes = menu } } } } };
    }
    static void OptionalResult(LevelInfoSO info, params ScriptableObject[] expected)
    {
        Check(info.optionalRecipeMatchListItems.Length == expected.Length, "wrong optional count");
        for (int i = 0; i < expected.Length; i++) Check(info.optionalRecipeMatchListItems[i] == expected[i], "optional order/identity changed");
    }
    static void Case(string name, Action body)
    {
        cases++; AssetDatabase.Assets.Clear(); Undo.Recorded.Clear(); EditorUtility.Dirty.Clear();
        LayoutEditorLevelModeStore.Calls = 0;
        try { body(); } catch (Exception ex) { throw new Exception("FAIL " + name + ": " + ex.Message, ex); }
        Console.WriteLine("PASS " + name);
    }
    static void Writes(params UnityEngine.Object[] expected)
    {
        Check(Undo.Recorded.Count == expected.Length, "unexpected Undo count");
        Check(EditorUtility.Dirty.Count == expected.Length, "unexpected dirty count");
        foreach (var item in expected)
        {
            Check(Undo.Recorded.FindAll(delegate(UnityEngine.Object x) { return object.ReferenceEquals(x, item); }).Count == 1,
                "Undo must record each changed object once");
            Check(EditorUtility.Dirty.FindAll(delegate(UnityEngine.Object x) { return object.ReferenceEquals(x, item); }).Count == 1,
                "dirty must record each changed object once");
        }
    }
    // Snapshot all public fields, including array contents, to detect unrelated edits.
    static Action Snapshot(object value, params string[] allowed)
    {
        var fields = new Dictionary<FieldInfo, object>();
        foreach (var f in value.GetType().GetFields())
            if (Array.IndexOf(allowed, f.Name) < 0)
            { var v = f.GetValue(value); fields[f] = v is Array ? ((Array)v).Clone() : v; }
        return delegate {
            foreach (var pair in fields)
            {
                var current = pair.Key.GetValue(value); var before = pair.Value as Array;
                if (before == null) Check(object.Equals(pair.Value, current), "changed unrelated field: " + pair.Key.Name);
                else
                {
                    var after = current as Array;
                    Check(after != null && before.Length == after.Length, "changed array length: " + pair.Key.Name);
                    for (int i = 0; i < before.Length; i++) Check(object.Equals(before.GetValue(i), after.GetValue(i)), "changed array member");
                }
            }
        };
    }
    static void FillCases()
    {
        foreach (bool mixed in new[] { false, true })
            foreach (string configured in new[] { "sprite", "so", "both" })
                Case("preserve explicit icons mixed=" + mixed + " " + configured, delegate {
                    Icon(mixed ? "MixerIcon" : "DeepFatFryerIcon", false);
                    var recipe = Recipe(mixed ? null : "DeepFatFryer", mixed);
                    var sprite = configured == "so" ? null : new Sprite();
                    var so = configured == "sprite" ? null : new PseudoPrefabSO();
                    if (mixed) { recipe.mixingIcon = sprite; recipe.mixingIconSO = so; }
                    else { recipe.cookingStepIcon = sprite; recipe.cookingStepIconSO = so; }
                    var unchanged = Snapshot(recipe);
                    Check(!LayoutEditorRecipeGuiRepair.FillMissingIcons(recipe), "explicit icon overwritten");
                    unchanged(); Writes();
                });
        // Expected output examples, not an implementation of the production switch.
        foreach (var example in new[] {
            new[] { "DeepFatFryer", "DeepFatFryerIcon", "cooked" },
            new[] { null, "MixerIcon", "mixed" },
            new[] { "MixingBowl", "MixerIcon", "mixed" },
            new[] { "Blender", "BlenderIcon", "mixed" } })
            foreach (bool fallback in new[] { false, true })
                Case("fill " + example[1] + " fallback=" + fallback, delegate {
                    bool mixed = example[2] == "mixed";
                    var icon = Icon(example[1], fallback); var recipe = Recipe(example[0], mixed);
                    // A different GUI channel must not suppress or be overwritten by this repair.
                    recipe.icon = new Sprite(); recipe.iconSO = new PseudoPrefabSO();
                    if (mixed) recipe.cookingStepIconSO = new PseudoPrefabSO();
                    else recipe.mixingIconSO = new PseudoPrefabSO();
                    var unchanged = Snapshot(recipe, mixed ? "mixingIconSO" : "cookingStepIconSO");
                    Check(LayoutEditorRecipeGuiRepair.FillMissingIcons(recipe), "missing icon not repaired");
                    Check((mixed ? recipe.mixingIconSO : recipe.cookingStepIconSO) == icon, "wrong icon asset");
                    unchanged(); Writes(recipe);
                    Check(!LayoutEditorRecipeGuiRepair.FillMissingIcons(recipe), "second fill must return false");
                    unchanged(); Writes(recipe);
                });
        Case("primary icon wins over fallback", delegate {
            var primary = Icon("DeepFatFryerIcon", false); Icon("DeepFatFryerIcon", true);
            var r = Recipe("DeepFatFryer", false);
            Check(LayoutEditorRecipeGuiRepair.FillMissingIcons(r) && r.cookingStepIconSO == primary, "asset precedence"); Writes(r);
        });
        foreach (bool mixed in new[] { false, true })
            Case("unknown step is not guessed mixed=" + mixed, delegate {
                Icon("MixerIcon", false); Icon("DeepFatFryerIcon", false);
                var r = Recipe("UnknownFutureStep", mixed); var unchanged = Snapshot(r);
                Check(!LayoutEditorRecipeGuiRepair.FillMissingIcons(r), "unknown step guessed"); unchanged(); Writes();
            });
        Case("missing icon assets are read-only", delegate {
            foreach (var r in new[] { Recipe("DeepFatFryer", false), Recipe(null, true) })
            { var unchanged = Snapshot(r); Check(!LayoutEditorRecipeGuiRepair.FillMissingIcons(r), "missing asset reported repaired"); unchanged(); }
            Writes();
        });
        Case("null, assembly and non-cooking guards", delegate {
            Icon("DeepFatFryerIcon", false); Icon("MixerIcon", false);
            Check(!LayoutEditorRecipeGuiRepair.FillMissingIcons(null), "null recipe");
            foreach (var r in new[] { new AssemblyRecipe { type = CustomRecipeSO.RecipeType.Mixed },
                new CustomRecipeSO { type = CustomRecipeSO.RecipeType.Composite }, Recipe(null, false) })
            { var unchanged = Snapshot(r); Check(!LayoutEditorRecipeGuiRepair.FillMissingIcons(r), "guard failed"); unchanged(); }
            LayoutEditorRecipeGuiRepair.SyncLevel(null); Check(LayoutEditorLevelModeStore.Calls == 0, "null info collected"); Writes();
        });
    }
    static void SyncCases()
    {
        foreach (string source in new[] { "campaign", "dynamic", "scripted", "base+scripted", "horde" })
            Case("menu/optional identity cleanup via collector " + source, delegate {
                var dish = Recipe("Unknown", false); var intermediate = Recipe("Unknown", false);
                var assembly = new AssemblyRecipe(); var native = new PseudoPrefabSO();
                var sameUid = Recipe("Unknown", false); sameUid.uID = dish.uID;
                var info = Info();
                var menu = new ScriptableObject[] { dish, assembly, native, dish, null };
                if (source == "campaign") info.recipes = menu;
                if (source == "dynamic")
                {
                    info.levelType = LevelInfoSO.LevelType.Dynamic;
                    info.recipeListSOs = new[] { new RecipeListSO { recipes = menu }, null, new RecipeListSO() };
                }
                if (source == "scripted") Players(info, Scripted(menu), Scripted(menu), Scripted(menu), Scripted(menu));
                if (source == "base+scripted")
                {
                    info.recipes = new ScriptableObject[] { dish, native };
                    Players(info, Scripted(menu), Scripted(assembly), Scripted(assembly), Scripted(assembly));
                }
                if (source == "horde")
                {
                    info.levelType = LevelInfoSO.LevelType.Horde;
                    Players(info, Horde(menu), Horde(menu), Horde(menu), Horde(menu));
                }
                info.optionalRecipeMatchListItems = new ScriptableObject[] { dish, assembly, intermediate, null, native, dish, sameUid, assembly };
                var unchanged = Snapshot(info, "optionalRecipeMatchListItems");
                LayoutEditorRecipeGuiRepair.SyncLevel(info);
                var kept = info.optionalRecipeMatchListItems;
                OptionalResult(info, assembly, intermediate, null, native, sameUid, assembly);
                Check(LayoutEditorLevelModeStore.Calls == 1, "must consume CollectAllRecipes");
                unchanged(); Writes(info);
                LayoutEditorRecipeGuiRepair.SyncLevel(info);
                Check(object.ReferenceEquals(kept, info.optionalRecipeMatchListItems), "idempotent sync replaced optional array");
                unchanged(); Writes(info);
            });
        Case("recursive composition/optional graph, ownership, cycles and idempotency", delegate {
            var fryIcon = Icon("DeepFatFryerIcon", false); var mixer = Icon("MixerIcon", true);
            var root = Register(Owned + "nested/root.asset", new CustomRecipeSO { type = CustomRecipeSO.RecipeType.Composite });
            var child = Register(Owned + "nested/child.asset", Recipe("DeepFatFryer", false));
            var optionalChild = Register(Owned + "nested/optional.asset", Recipe(null, true));
            var optionalRoot = Register(Owned + "optional-root.asset", Recipe("DeepFatFryer", false));
            var shared = Register("Assets/commonW1/shared.asset", Recipe("DeepFatFryer", false));
            var foreign = Register("Assets/LevelSets/other/custom_recipes/foreign.asset", Recipe(null, true));
            var sibling = Register("Assets/LevelSets/star/custom_recipes_backup/no.asset", Recipe(null, true));
            var elsewhere = Register("Assets/LevelSets/star/data/no.asset", Recipe(null, true));
            var unreachable = Register(Owned + "unreachable.asset", Recipe(null, true));
            var assembly = Register(Owned + "assembly.asset", new AssemblyRecipe { type = CustomRecipeSO.RecipeType.Mixed });
            root.compositionSOs = new ScriptableObject[] { child, shared, foreign, sibling, elsewhere, null, child, assembly };
            child.optionalSOs = new ScriptableObject[] { root, optionalChild };
            optionalChild.compositionSOs = new ScriptableObject[] { child, optionalChild };
            var info = Info(root, root); info.optionalRecipeMatchListItems = new ScriptableObject[] { optionalRoot, assembly };
            var snapshots = new List<Action>();
            foreach (var r in new[] { root, shared, foreign, sibling, elsewhere, unreachable, assembly }) snapshots.Add(Snapshot(r));
            snapshots.Add(Snapshot(child, "cookingStepIconSO")); snapshots.Add(Snapshot(optionalChild, "mixingIconSO"));
            snapshots.Add(Snapshot(optionalRoot, "cookingStepIconSO")); snapshots.Add(Snapshot(info));
            var optionalBefore = info.optionalRecipeMatchListItems;
            LayoutEditorRecipeGuiRepair.SyncLevel(info);
            Check(child.cookingStepIconSO == fryIcon && optionalChild.mixingIconSO == mixer && optionalRoot.cookingStepIconSO == fryIcon,
                "nested or optional-root icons missed");
            foreach (var snapshot in snapshots) snapshot();
            Writes(child, optionalChild, optionalRoot);
            Check(object.ReferenceEquals(optionalBefore, info.optionalRecipeMatchListItems), "unmodified optional array replaced");
            LayoutEditorRecipeGuiRepair.SyncLevel(info);
            foreach (var snapshot in snapshots) snapshot(); Writes(child, optionalChild, optionalRoot);
        });
        foreach (string path in new[] { "", "Assets/shared/LevelInfo.asset", "Packages/LevelSets/star/info.asset" })
            Case("invalid level ownership is read-only: " + path, delegate {
                Icon("MixerIcon", false); var child = Register(Owned + "child.asset", Recipe(null, true));
                var info = new LevelInfoSO { recipes = new ScriptableObject[] { child } };
                if (path.Length > 0) Register(path, info);
                LayoutEditorRecipeGuiRepair.SyncLevel(info); Check(child.mixingIconSO == null, "invalid owner repaired child"); Writes();
            });
        Case("null menu and optional arrays", delegate {
            var info = Info(); info.recipes = null;
            LayoutEditorRecipeGuiRepair.SyncLevel(info); Check(info.optionalRecipeMatchListItems == null, "null optional replaced"); Writes();
        });
    }
    static void PlayerMenuCases()
    {
        // Exhaust every 1P-4P presence combination, including only-1P and missing-4P.
        // These explicit inputs test the production intersection, not a copied decision function.
        foreach (bool horde in new[] { false, true })
            for (int mask = 0; mask < 16; mask++)
                Case("shared optional player mask=" + mask + " mode=" + (horde ? "Horde" : "Campaign scripted"), delegate {
                    var dish = Recipe("Unknown", false); var intermediate = Recipe("Unknown", false);
                    var assembly = new AssemblyRecipe(); var info = Info();
                    info.levelType = horde ? LevelInfoSO.LevelType.Horde : LevelInfoSO.LevelType.Campaign;
                    var players = new LevelConfigSetupPerPlayerCountSO[4];
                    for (int p = 0; p < 4; p++)
                    {
                        var menu = (mask & (1 << p)) != 0 ? new ScriptableObject[] { dish, assembly } : new ScriptableObject[0];
                        players[p] = horde ? Horde(menu) : Scripted(menu);
                    }
                    Players(info, players);
                    info.optionalRecipeMatchListItems = new ScriptableObject[] { dish, assembly, intermediate, dish };
                    var before = info.optionalRecipeMatchListItems;
                    var unchanged = Snapshot(info, "optionalRecipeMatchListItems");
                    var collector = LayoutEditorLevelModeStore.CollectAllRecipes(info);
                    Check((Array.IndexOf(collector, dish) >= 0) == (mask != 0), "collector must union player menus");
                    LayoutEditorRecipeGuiRepair.SyncLevel(info);
                    if (mask == 15) { OptionalResult(info, assembly, intermediate); Writes(info); }
                    else { OptionalResult(info, dish, assembly, intermediate, dish); Check(object.ReferenceEquals(before, info.optionalRecipeMatchListItems), "partial-player optional array replaced"); Writes(); }
                    unchanged();
                    var after = info.optionalRecipeMatchListItems;
                    LayoutEditorRecipeGuiRepair.SyncLevel(info);
                    Check(object.ReferenceEquals(after, info.optionalRecipeMatchListItems), "repeat replaced optional array");
                    if (mask == 15) Writes(info); else Writes();
                    unchanged();
                });
        foreach (string missing in new[] { "player", "horde config", "waves", "wave menus" })
            Case("Horde missing 4P " + missing + " retains shared optional", delegate {
                var dish = Recipe("Unknown", false); var info = Info(); info.levelType = LevelInfoSO.LevelType.Horde;
                var fourth = missing == "player" ? null : new LevelConfigSetupPerPlayerCountSO();
                if (missing == "waves") fourth.hordeLevelConfig = new HordeLevelConfigSO();
                if (missing == "wave menus") fourth = Horde();
                Players(info, Horde(dish), Horde(dish), Horde(dish), fourth);
                info.optionalRecipeMatchListItems = new ScriptableObject[] { dish };
                var unchanged = Snapshot(info); LayoutEditorRecipeGuiRepair.SyncLevel(info);
                OptionalResult(info, dish); unchanged(); Writes();
            });
        Case("Campaign missing 4P config retains scripted-only optional", delegate {
            var dish = Recipe("Unknown", false); var info = Info();
            Players(info, Scripted(dish), Scripted(dish), Scripted(dish), null);
            info.optionalRecipeMatchListItems = new ScriptableObject[] { dish };
            var unchanged = Snapshot(info); LayoutEditorRecipeGuiRepair.SyncLevel(info);
            OptionalResult(info, dish); unchanged(); Writes();
        });
        foreach (int count in new[] { -1, 0, 1, 2, 20 })
            Case("Campaign debugRecipeCount=" + count, delegate {
                var first = Recipe("Unknown", false); var truncated = Recipe("Unknown", false);
                var info = Info(first, truncated); info.debugRecipeCount = count;
                info.optionalRecipeMatchListItems = new ScriptableObject[] { first, truncated };
                var unchanged = Snapshot(info, "optionalRecipeMatchListItems");
                LayoutEditorRecipeGuiRepair.SyncLevel(info);
                if (count < 0) { OptionalResult(info, first, truncated); Writes(); }
                else if (count == 1) { OptionalResult(info, truncated); Writes(info); }
                else { OptionalResult(info); Writes(info); }
                unchanged(); var after = info.optionalRecipeMatchListItems;
                LayoutEditorRecipeGuiRepair.SyncLevel(info);
                Check(object.ReferenceEquals(after, info.optionalRecipeMatchListItems), "debug repeat replaced array");
                if (count < 0) Writes(); else Writes(info);
            });
        foreach (bool allPlayers in new[] { false, true })
            Case("debug-truncated base dish restored by scripts allPlayers=" + allPlayers, delegate {
                var first = Recipe("Unknown", false); var dish = Recipe("Unknown", false);
                var info = Info(first, dish); info.debugRecipeCount = 1;
                Players(info, Scripted(dish), Scripted(allPlayers ? new[] { dish } : null),
                    Scripted(allPlayers ? new[] { dish } : null), Scripted(allPlayers ? new[] { dish } : null));
                info.optionalRecipeMatchListItems = new ScriptableObject[] { dish };
                LayoutEditorRecipeGuiRepair.SyncLevel(info);
                if (allPlayers) { OptionalResult(info); Writes(info); }
                else { OptionalResult(info, dish); Writes(); }
            });
        Case("Dynamic stages union across stages ignores stale base/scripts and debug count", delegate {
            var first = Recipe("Unknown", false); var later = Recipe("Unknown", false); var stale = Recipe("Unknown", false);
            var info = Info(stale); info.levelType = LevelInfoSO.LevelType.Dynamic; info.debugRecipeCount = -1;
            Players(info, Scripted(stale), Scripted(stale), Scripted(stale), Scripted(stale));
            info.recipeListSOs = new[] { null, new RecipeListSO(), new RecipeListSO { recipes = new ScriptableObject[] { first } },
                new RecipeListSO { recipes = new ScriptableObject[] { later, first, null } } };
            info.optionalRecipeMatchListItems = new ScriptableObject[] { first, stale, later };
            var unchanged = Snapshot(info, "optionalRecipeMatchListItems");
            LayoutEditorRecipeGuiRepair.SyncLevel(info); OptionalResult(info, stale); unchanged(); Writes(info);
            LayoutEditorRecipeGuiRepair.SyncLevel(info); OptionalResult(info, stale); Writes(info);
        });
        Case("Campaign inactive Dynamic/Horde menus cannot delete optional", delegate {
            var dish = Recipe("Unknown", false); var info = Info();
            info.recipeListSOs = new[] { new RecipeListSO { recipes = new ScriptableObject[] { dish } } };
            Players(info, Horde(dish), Horde(dish), Horde(dish), Horde(dish));
            info.optionalRecipeMatchListItems = new ScriptableObject[] { dish };
            LayoutEditorRecipeGuiRepair.SyncLevel(info); OptionalResult(info, dish); Writes();
        });
        Case("Horde inactive Campaign/Dynamic menus cannot delete optional", delegate {
            var dish = Recipe("Unknown", false); var info = Info(dish); info.levelType = LevelInfoSO.LevelType.Horde;
            info.recipeListSOs = new[] { new RecipeListSO { recipes = new ScriptableObject[] { dish } } };
            Players(info, Scripted(dish), Scripted(dish), Scripted(dish), Scripted(dish));
            info.optionalRecipeMatchListItems = new ScriptableObject[] { dish };
            LayoutEditorRecipeGuiRepair.SyncLevel(info); OptionalResult(info, dish); Writes();
        });
    }
    static LevelInfoSO YamlLevel(JsonElement data, Dictionary<string, ScriptableObject> objects)
    {
        var info = Register(data.GetProperty("levelPath").GetString(), new LevelInfoSO {
            levelType = (LevelInfoSO.LevelType)data.GetProperty("levelType").GetInt32(),
            debugRecipeCount = data.GetProperty("debugRecipeCount").GetInt32(),
            recipes = Resolve(data.GetProperty("menus"), objects),
            optionalRecipeMatchListItems = Resolve(data.GetProperty("optional"), objects) });
        var players = new List<LevelConfigSetupPerPlayerCountSO>();
        foreach (var config in data.GetProperty("configs").EnumerateArray())
            players.Add(Register(config.GetProperty("path").GetString(), Scripted(Resolve(config.GetProperty("scripted"), objects))));
        Players(info, players.ToArray());
        return info;
    }
    static void StarCase(string file)
    {
        Case("original Star YAML GUID graph before/after", delegate {
            using (var document = JsonDocument.Parse(File.ReadAllText(file)))
            {
                var data = document.RootElement;
                var objects = new Dictionary<string, ScriptableObject>();
                var sprites = new Dictionary<string, Sprite>();
                var recipes = new Dictionary<string, CustomRecipeSO>();
                foreach (var n in data.GetProperty("nodes").EnumerateArray())
                {
                    var r = Register(n.GetProperty("path").GetString(), new CustomRecipeSO {
                        name = n.GetProperty("name").GetString(), type = (CustomRecipeSO.RecipeType)n.GetProperty("type").GetInt32(),
                        uID = n.GetProperty("uid").GetInt32(), score = n.GetProperty("score").GetInt32() });
                    objects.Add(n.GetProperty("guid").GetString(), r); recipes.Add(r.name, r);
                }
                var step = new PseudoPrefabSO { prefabName = data.GetProperty("stepName").GetString() };
                objects.Add(data.GetProperty("stepGuid").GetString(), step);
                var icon = Register(data.GetProperty("iconPath").GetString(), new PseudoPrefabSO());
                objects.Add(data.GetProperty("iconGuid").GetString(), icon);
                var mixer = Icon("MixerIcon", true);
                foreach (var n in data.GetProperty("nodes").EnumerateArray())
                {
                    var r = recipes[n.GetProperty("name").GetString()];
                    foreach (string name in new[] { "cookingStepSO", "cookingStepIconSO", "mixingIconSO", "iconSO", "compositionSOs", "optionalSOs" })
                    {
                        var values = Resolve(n.GetProperty(name), objects);
                        var f = typeof(CustomRecipeSO).GetField(name);
                        if (f.FieldType.IsArray) f.SetValue(r, values);
                        else f.SetValue(r, values.Length == 0 ? null : values[0]);
                    }
                    foreach (string name in new[] { "cookingStepIcon", "mixingIcon", "icon" })
                        foreach (var id in n.GetProperty(name).EnumerateArray())
                        {
                            Sprite sprite; if (!sprites.TryGetValue(id.GetString(), out sprite))
                            { sprite = new Sprite { name = id.GetString() }; sprites.Add(id.GetString(), sprite); }
                            typeof(CustomRecipeSO).GetField(name).SetValue(r, sprite);
                        }
                }
                var info = YamlLevel(data, objects);
                var beef = recipes["Beef_Patty"]; var batter = recipes["BeefPatty1"];
                var donut = recipes["StrawberryDonut"]; var configured = recipes["Super_Donut"];
                Check(beef.cookingStepSO == step && beef.cookingStepIconSO == null && beef.cookingStepIcon == null, "Star beef before mismatch");
                Check(beef.compositionSOs.Length == 1 && beef.compositionSOs[0] == batter, "Star child GUID not mapped");
                Check(batter.type == CustomRecipeSO.RecipeType.Mixed && batter.cookingStepSO == null && batter.mixingIconSO == null, "Star batter before mismatch");
                Check(donut.cookingStepSO == step && donut.cookingStepIconSO == null, "Star donut before mismatch");
                Check(configured.cookingStepIconSO == icon, "Star configured icon GUID not mapped");
                Check(Array.IndexOf(info.recipes, beef) >= 0 && Array.IndexOf(info.recipes, donut) >= 0, "Star menu mapping");
                Check(Array.IndexOf(info.optionalRecipeMatchListItems, batter) >= 0 && Array.IndexOf(info.recipes, batter) < 0,
                    "Star intermediate must be optional but not on menu");
                var snapshots = new[] { Snapshot(beef, "cookingStepIconSO"), Snapshot(batter, "mixingIconSO"),
                    Snapshot(donut, "cookingStepIconSO"), Snapshot(configured), Snapshot(info) };
                var optional = info.optionalRecipeMatchListItems;
                LayoutEditorRecipeGuiRepair.SyncLevel(info);
                Check(beef.cookingStepIconSO == icon && donut.cookingStepIconSO == icon && batter.mixingIconSO == mixer, "Star icons after mismatch");
                Check(object.ReferenceEquals(optional, info.optionalRecipeMatchListItems), "Star intermediate optional removed");
                foreach (var snapshot in snapshots) snapshot(); Writes(beef, batter, donut);
                LayoutEditorRecipeGuiRepair.SyncLevel(info);
                foreach (var snapshot in snapshots) snapshot(); Writes(beef, batter, donut);
                Console.WriteLine("STAR before: Beef_Patty/StrawberryDonut cooking icons=null, BeefPatty1 mixing icon=null; after: DeepFatFryerIcon/MixerIcon; configured Super_Donut preserved.");
            }
        });
    }
    static void Star8Case(string file)
    {
        Case("original star_8 YAML four cake overlaps before/after", delegate {
            using (var document = JsonDocument.Parse(File.ReadAllText(file)))
            {
                var data = document.RootElement.GetProperty("star8");
                var objects = new Dictionary<string, ScriptableObject>();
                var cakes = new List<CustomRecipeSO>(); var snapshots = new List<Action>();
                foreach (var node in data.GetProperty("cakes").EnumerateArray())
                {
                    var cake = Register(node.GetProperty("path").GetString(), new CustomRecipeSO {
                        name = node.GetProperty("name").GetString(), type = (CustomRecipeSO.RecipeType)node.GetProperty("type").GetInt32(),
                        uID = node.GetProperty("uid").GetInt32(), score = node.GetProperty("score").GetInt32() });
                    var icons = Resolve(node.GetProperty("cookingStepIconSO"), objects);
                    Check(icons.Length == 1, "original shared cake icon missing"); cake.cookingStepIconSO = (PseudoPrefabSO)icons[0];
                    objects.Add(node.GetProperty("guid").GetString(), cake); cakes.Add(cake); snapshots.Add(Snapshot(cake));
                }
                Check(cakes.Count == 4, "fixture must map all four original cakes");
                var assembly = Register(data.GetProperty("assemblyPath").GetString(), new AssemblyRecipe {
                    type = (CustomRecipeSO.RecipeType)data.GetProperty("assemblyType").GetInt32(),
                    optionalSOs = Resolve(data.GetProperty("assemblyOptional"), objects) });
                objects.Add(data.GetProperty("assemblyGuid").GetString(), assembly); snapshots.Add(Snapshot(assembly));
                var info = YamlLevel(data, objects);
                Check(info.levelType == LevelInfoSO.LevelType.Campaign && info.debugRecipeCount == 0, "star_8 mode/debug mismatch");
                Check(info.config_1p != null && info.config_2p != null && info.config_3p != null && info.config_4p != null, "star_8 player references missing");
                var before = info.optionalRecipeMatchListItems;
                foreach (var cake in cakes)
                {
                    Check(Array.IndexOf(info.recipes, cake) >= 0 && Array.IndexOf(before, cake) >= 0, "original cake must overlap menu/optional");
                    Check(Array.IndexOf(assembly.optionalSOs, cake) >= 0, "assembly must retain original cake reference");
                }
                Check(Array.IndexOf(before, assembly) >= 0, "original BurgerOptional not mapped");
                var expected = new List<ScriptableObject>(before);
                foreach (var cake in cakes) expected.Remove(cake);
                Check(expected.Count == before.Length - 4, "expected precisely four overlaps");
                snapshots.Add(Snapshot(info, "optionalRecipeMatchListItems"));
                foreach (var player in new[] { info.config_1p, info.config_2p, info.config_3p, info.config_4p }) snapshots.Add(Snapshot(player));
                LayoutEditorRecipeGuiRepair.SyncLevel(info);
                OptionalResult(info, expected.ToArray());
                foreach (var cake in cakes) Check(Array.IndexOf(info.optionalRecipeMatchListItems, cake) < 0, "duplicate cake remains");
                Check(Array.IndexOf(info.optionalRecipeMatchListItems, assembly) >= 0, "BurgerOptional removed");
                foreach (var snapshot in snapshots) snapshot(); Writes(info);
                var after = info.optionalRecipeMatchListItems; LayoutEditorRecipeGuiRepair.SyncLevel(info);
                Check(object.ReferenceEquals(after, info.optionalRecipeMatchListItems), "star_8 repeat replaced optional array");
                foreach (var snapshot in snapshots) snapshot(); Writes(info);
                Console.WriteLine("STAR_8 before: 4 menu/optional cake overlaps; after: 0 overlaps, Optional " + before.Length + " -> " + after.Length
                    + "; BurgerOptional, assembly cake references and shared recipe assets preserved.");
            }
        });
    }
    static ScriptableObject[] Resolve(JsonElement ids, Dictionary<string, ScriptableObject> objects)
    {
        var values = new List<ScriptableObject>();
        foreach (var id in ids.EnumerateArray())
        {
            ScriptableObject value;
            if (!objects.TryGetValue(id.GetString(), out value))
            { value = new PseudoPrefabSO { name = id.GetString() }; objects.Add(id.GetString(), value); }
            values.Add(value);
        }
        return values.ToArray();
    }
    static void Main(string[] args)
    {
        FillCases(); SyncCases(); PlayerMenuCases(); StarCase(args[0]); Star8Case(args[0]);
        Console.WriteLine("RESULT: " + cases + " scenarios, " + assertions + " assertions; actual production RecipeGuiRepair, C#4/net8.");
    }
}
'''


def main():
    if not shutil.which("dotnet"):
        raise RuntimeError("dotnet SDK 8 is required")
    if not TEMP_ROOT.is_dir():
        raise RuntimeError("Approved temporary parent does not exist: " + str(TEMP_ROOT))
    source = PRODUCTION.read_bytes()
    fixture = star_fixture()
    store = (PRODUCTION.parent / "LayoutEditorLevelModeStore.cs").read_text(encoding="utf-8-sig")
    collector = extract(store, r"    public static ScriptableObject\[\] CollectAllRecipes\(LevelInfoSO info\)")
    collector = collector.replace("CollectAllRecipes(", "CollectProductionRecipes(", 1)
    for name in ("AddRecipes", "PlayerConfigs", "GetMode"):
        collector += "\n" + extract(store, r"    private static [^\n]+\b" + name + r"\(")
    with tempfile.TemporaryDirectory(prefix="recipe-gui-repair-", dir=TEMP_ROOT) as temp:
        directory = Path(temp)
        (directory / "NuGet.Config").write_text(
            '<configuration><packageSources><clear /></packageSources></configuration>', encoding="utf-8")
        (directory / "LayoutEditorRecipeGuiRepair.cs").write_bytes(source)
        (directory / "Program.cs").write_text(HARNESS.replace("__COLLECTOR__", collector), encoding="utf-8")
        (directory / "star.json").write_text(json.dumps(fixture), encoding="utf-8")
        project = directory / "Checks.csproj"
        project.write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
            '<TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion>'
            '<GenerateAssemblyInfo>false</GenerateAssemblyInfo><EnableNETAnalyzers>false</EnableNETAnalyzers>'
            '<NuGetAudit>false</NuGetAudit><UseSharedCompilation>false</UseSharedCompilation>'
            '</PropertyGroup></Project>', encoding="utf-8")
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
                   DOTNET_NOLOGO="1", DOTNET_CLI_HOME=str(directory / "sdk-home"),
                   NUGET_PACKAGES=str(directory / "packages"), NUGET_HTTP_CACHE_PATH=str(directory / "http-cache"),
                   NUGET_SCRATCH=str(directory / "nuget-scratch"), TMPDIR=str(directory),
                   TMP=str(directory), TEMP=str(directory), PYTHONDONTWRITEBYTECODE="1")
        print("Production SHA256: " + hashlib.sha256(source).hexdigest(), flush=True)
        print("Temporary build root: " + str(directory), flush=True)
        subprocess.run(["dotnet", "build", str(project), "--verbosity", "quiet"],
                       cwd=directory, env=env, check=True, timeout=120)
        subprocess.run(["dotnet", str(directory / "bin/Debug/net8.0/Checks.dll"), str(directory / "star.json")],
                       cwd=directory, env=env, check=True, timeout=30)
    if PRODUCTION.read_bytes() != source:
        raise AssertionError("Production source changed during the test run")
    print("LIMIT: minimal Unity/AssetDatabase/Undo and native mode field doubles, extracted production collector; no live Unity or player validation.", flush=True)


if __name__ == "__main__":
    main()
