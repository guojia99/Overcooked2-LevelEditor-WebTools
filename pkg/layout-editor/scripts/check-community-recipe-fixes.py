#!/usr/bin/env python3
"""Run native meal-deal Optional and mixed-batter stove regressions with C#4 doubles."""
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
EDITOR = ROOT / "Assets/Editor/LayoutEditor"


def method(source, name):
    match = re.search(r"^    (?:internal|private|public) static [^\n]+\b" + name + r"\(", source, re.M)
    assert match, name
    start = source.index("{", match.start())
    depth = 1
    end = start + 1
    while depth:
        depth += (source[end] == "{") - (source[end] == "}")
        end += 1
    return source[match.start():end]


HARNESS = r'''
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using LevelEditorStub;
using Object=UnityEngine.Object;
namespace UnityEngine {
    public class Object { public string name, path; public static Object manager; public static T FindObjectOfType<T>() where T:Object { return manager as T; } }
    public class ScriptableObject:Object {}
}
namespace LevelEditorStub {
    public class PseudoPrefabSO:ScriptableObject { public string assetPath; }
    public class PseudoPrefabSORecipe:PseudoPrefabSO {}
    public class CustomRecipeSO:ScriptableObject {
        public enum RecipeType { Null,Composite,Cooked,Mixed }
        public RecipeType type; public int uID,score; public ScriptableObject[] compositionSOs,optionalSOs;
    }
    public class CustomRecipeOptionalBurgerSO:CustomRecipeSO {}
    public class PseudoPrefabManagerStub:Object { public LevelInfoSO levelInfo; }
    public class RecipeListSO:ScriptableObject { public ScriptableObject[] recipes; }
    public class HordeWaveDataSO:ScriptableObject { public RecipeListSO recipeListSO; }
    public class HordeLevelConfigSO:ScriptableObject { public HordeWaveDataSO[] hordeWaveDataSOs; }
    public class LevelConfigSetupPerPlayerCountSO:ScriptableObject { public ScriptableObject[] scriptedRecipes; public HordeLevelConfigSO hordeLevelConfig; }
    public class LevelInfoSO:ScriptableObject {
        public ScriptableObject[] recipes,optionalRecipeMatchListItems; public RecipeListSO[] recipeListSOs;
        public LevelConfigSetupPerPlayerCountSO config_1p,config_2p,config_3p,config_4p;
    }
}
namespace UnityEditor { public static class AssetDatabase { public static string GetAssetPath(Object asset) { return asset==null?null:asset.path; } } }
static class LayoutEditorLog { public static void LogWarning(string text) {} }
static class LayoutEditorLevelAdminApi {
    public static Dictionary<string,ScriptableObject> assets=new Dictionary<string,ScriptableObject>();
    public static ScriptableObject FindPseudoPrefabOrCustomRecipe(string id) { ScriptableObject value;return assets.TryGetValue(id,out value)?value:null; }
}
static class LayoutEditorRecipeKnowledge {
    public static Dictionary<string,string[]> entries=new Dictionary<string,string[]>();
    public static bool TryGetOriginalEntry(string id,out string step,out string[] ingredients,out string[] composition,out string plating,out bool orderable) {
        step="";ingredients=new string[0];plating="Plate";orderable=true;return entries.TryGetValue(id,out composition);
    }
}
static class LayoutEditorBurgerApi { __BUN__ __FINISHED__ }
static class LayoutEditorLevelModeStore {
    public static ScriptableObject[] CollectAllRecipes(LevelInfoSO info) { return info.recipes; }
}
static class LayoutEditorUnifiedHotdog { public static bool IsAssembly(Object so) { return so!=null && so.path=="Assets/commonW6/recipe_support/Web_UnifiedHotdogAssembly.asset"; } }
static class LayoutEditorCatalogApi { __WRAP_PATH__ __LAYERS__ __MANAGED__ __USES_BATTER__ __CONTAINS_BATTER__ }
public class AssembledDefinitionNode {
    public static AssembledDefinitionNode NullNode=new AssembledDefinitionNode();
    public virtual AssembledDefinitionNode Simpilfy() { return this; }
}
public class CompositeAssembledNode:AssembledDefinitionNode { public AssembledDefinitionNode[] m_composition=new AssembledDefinitionNode[0]; }
public class MixedCompositeOrderNode {
    public enum MixingProgress { Unmixed,Mixed,OverMixed }
}
public class MixedCompositeAssembledNode:CompositeAssembledNode {
    public MixedCompositeOrderNode.MixingProgress m_progress=MixedCompositeOrderNode.MixingProgress.Mixed;
    public int id=3;
    public override bool Equals(object value) { var other=value as MixedCompositeAssembledNode;return other!=null&&other.id==id&&other.m_progress==m_progress; }
    public override int GetHashCode() { return id; }
}
public class CookingStepData { public int m_uID; }
public class CookedCompositeOrderNode {
    public enum CookingProgress { Raw,Cooked,Burnt }
    public int m_uID; public CookingStepData m_cookingStep; public CookingProgress m_progress=CookingProgress.Cooked;
    public OrderDefinitionNode[] m_composition;
}
public class OrderDefinitionNode {
    public AssembledDefinitionNode value;
    public virtual AssembledDefinitionNode Convert() { return value; }
}
public class CookedCompositeAssembledNode:CompositeAssembledNode {
    public CookingStepData m_cookingStep; public CookedCompositeOrderNode.CookingProgress m_progress=CookedCompositeOrderNode.CookingProgress.Raw;
    public override AssembledDefinitionNode Simpilfy() {
        return m_progress==CookedCompositeOrderNode.CookingProgress.Raw&&m_composition.Length==1?m_composition[0]:this;
    }
}
public class ServerFlammable { public bool burning; public bool OnFire() { return burning; } }
public class Pot { public CookingStepData AccessCookingType { get;set; } }
public static class GameUtils { public static bool IsValidRecipe(AssembledDefinitionNode node) { return false; } }
public class ServerCookingStation {
    private ServerFlammable m_flammable=new ServerFlammable(); private Pot m_itemPot;
    public ServerCookingStation(Pot pot) { m_itemPot=pot; }
    public void Fire(bool active) { m_flammable.burning=active; }
    public bool Check(AssembledDefinitionNode node,bool patched) {
        bool result=CanCook(node);
        if(patched) { var args=new object[]{this,node,result};HarmonyLib.Harmony.postfix.Invoke(null,args);result=(bool)args[2]; }
        return result;
    }
__CANCOOK__
}
namespace HarmonyLib {
    public class HarmonyMethod { public MethodInfo method;public HarmonyMethod(MethodInfo value){method=value;} }
    public class Harmony { public static MethodInfo postfix;public Harmony(string id){} public void Patch(MethodInfo method,HarmonyMethod prefix,HarmonyMethod post) { postfix=post.method; } }
}
namespace CustomStub {
    static class StubLog { public static void LogWarn(string text) { throw new Exception(text); } }
    static class GameApi {
        public static Type Find(string name) { return typeof(Checks).Assembly.GetType(name); }
        public static Type CookedCompositeAssembledNodeType=typeof(CookedCompositeAssembledNode);
        public static FieldInfo CookedCompositeStepField=typeof(CookedCompositeAssembledNode).GetField("m_cookingStep");
        public static FieldInfo CompositeCompositionField=typeof(CompositeAssembledNode).GetField("m_composition");
        public static FieldInfo NodeUidField=typeof(CookedCompositeOrderNode).GetField("m_uID");
        public static MethodInfo NodeConvertMethod=typeof(OrderDefinitionNode).GetMethod("Convert");
        public static object[] nodes=new object[0];public static object[] GetAllOrderNodes() { return nodes; }
    }
}
class Checks {
    static int checks;
    static void Check(bool value,string label) { checks++;if(!value)throw new Exception(label); }
    static void Burger(string id,string[] parts) {
        LayoutEditorRecipeKnowledge.entries[id]=parts;
        var recipe=new PseudoPrefabSORecipe{path="Assets/common03/food/Recipes/dlc08/"+id+".asset"};
        var layers=LayoutEditorCatalogApi.BurgerLayersFromSelectedRecipe(recipe);
        Check(layers!=null&&layers.Length==2,id+" resolves two burger layers");
        Check(layers[0].name=="DLC08_ChoppedBun"&&layers[1].name==(id.Contains("_c_burger_")?"DLC08_friedchickenburger":"FriedMeat"),id+" excludes meal sides and drinks");
    }
    static void Main() {
        foreach(var id in new[]{"DLC08_ChoppedBun","FriedMeat","DLC08_friedchickenburger"})
            LayoutEditorLevelAdminApi.assets[id]=new PseudoPrefabSO{name=id,path="Assets/"+id+".asset"};
__BURGER_CASES__
        var bun=LayoutEditorLevelAdminApi.assets["DLC08_ChoppedBun"];
        var custom=new CustomRecipeSO{type=CustomRecipeSO.RecipeType.Composite,compositionSOs=new[]{bun,new ScriptableObject()}};
        Check(Object.ReferenceEquals(LayoutEditorCatalogApi.BurgerLayersFromSelectedRecipe(custom),custom.compositionSOs),"custom burger preserves existing layers");
        Check(LayoutEditorCatalogApi.BurgerLayersFromSelectedRecipe(new PseudoPrefabSORecipe{path="Assets/DLC08_MD_hotdog_fries.asset"})==null,"other meals ignored");
        foreach(var id in new[]{"Web_UnifiedPrep_FriedMeat", "Web_UnifiedPrep_FriedChickenBurger"}) {
            var patty=new CustomRecipeSO{path="Assets/commonW6/custom_recipes/mealdeal/"+id+".asset"};
            custom.path="Assets/commonW6/custom_recipes/mealdeal/Web_Unified_DLC08_MD_burger_fries.asset";
            custom.compositionSOs=new ScriptableObject[]{bun, patty, new ScriptableObject{path="Assets/Fries.asset"}};
            var layers=LayoutEditorCatalogApi.BurgerLayersFromSelectedRecipe(custom);
            Check(layers!=null && layers.Length==2 && layers[0]==bun && layers[1]==patty,"unified meal excludes sides");
        }
        LayoutEditorLevelAdminApi.assets.Remove("FriedMeat");
        Check(LayoutEditorCatalogApi.BurgerLayersFromSelectedRecipe(new PseudoPrefabSORecipe{path="Assets/DLC08_MD_burger_fries.asset"})==null,"missing patty rejects partial registration");
        Check(LayoutEditorCatalogApi.IsAutoManagedBurgerOptionalItem(new CustomRecipeOptionalBurgerSO()),"burger assembly is replaced");
        Check(!LayoutEditorCatalogApi.IsAutoManagedBurgerOptionalItem(new CustomRecipeOptionalBurgerSO{path="Assets/commonW6/recipe_support/Web_UnifiedBurritoAssembly.asset"}),"burger save keeps tortilla assembly");
        var fish = new CustomRecipeSO{type=CustomRecipeSO.RecipeType.Cooked,path="Assets/Web_Seafood_Pasta_FishNode.asset"};
        var mixed = new CustomRecipeSO{type=CustomRecipeSO.RecipeType.Mixed,path="Assets/EggFlourBatter.asset"};
        Check(!LayoutEditorCatalogApi.IsAutoManagedBurgerOptionalItem(fish),"burger save preserves zero-score pasta topping");
        Check(!LayoutEditorCatalogApi.IsAutoManagedBurgerOptionalItem(mixed),"burger save preserves zero-score mixed batter");
        var step=new CookingStepData{m_uID=20295};var pot=new Pot{AccessCookingType=step};var station=new ServerCookingStation(pot);
        var batter=new MixedCompositeAssembledNode();
        var contents=new CookedCompositeAssembledNode{m_cookingStep=step,m_composition=new AssembledDefinitionNode[]{batter}};
        var expected=new CookedCompositeOrderNode{m_uID=90001,m_cookingStep=new CookingStepData{m_uID=20295},m_composition=new[]{new OrderDefinitionNode{value=new MixedCompositeAssembledNode()},new OrderDefinitionNode{value=new AssembledDefinitionNode()}}};
        CustomStub.GameApi.nodes=new object[]{expected};
        var selected=new CustomRecipeSO{type=CustomRecipeSO.RecipeType.Cooked,uID=90001,compositionSOs=new ScriptableObject[]{mixed}};
        var info=new LevelInfoSO{recipes=new ScriptableObject[]{selected}};
        Check(LayoutEditorCatalogApi.UsesCookedMixedBatter(info),"selected cooked batter enables export even without commonW references");
        selected.compositionSOs = new ScriptableObject[]{new PseudoPrefabSORecipe{assetPath=@"Assets\data\orderdefinitions\MixedIngredients\MixedFlourEgg.asset"}};
        Check(LayoutEditorCatalogApi.UsesCookedMixedBatter(info),"original mixed batter wrapper enables export");
        selected.compositionSOs = new ScriptableObject[]{mixed};
        Check(!LayoutEditorCatalogApi.UsesCookedMixedBatter(new LevelInfoSO{recipes=new ScriptableObject[]{fish,mixed}}),"separate mixing and cooking do not enable feature");
        var nested=new CustomRecipeSO{type=CustomRecipeSO.RecipeType.Composite,optionalSOs=new ScriptableObject[]{selected}};
        nested.compositionSOs=new ScriptableObject[]{nested};
        Check(LayoutEditorCatalogApi.UsesCookedMixedBatter(new LevelInfoSO{optionalRecipeMatchListItems=new ScriptableObject[]{nested}}),"export traverses nested optional recipes with cycle protection");
        Object.manager=new PseudoPrefabManagerStub{levelInfo=info};
        CustomStub.MixedBatterCooking.SetSceneActive(true);
        Check(HarmonyLib.Harmony.postfix!=null,"stove postfix installed");
        Check(!station.Check(contents,false),"native single-batter gate reproduces missing progress");
        Check(station.Check(contents,true),"selected multi-step batter starts cooking before sides");
        Check(!station.Check(batter,false)&&station.Check(batter,true),"root mixed batter also receives cooking step from pot");
        station.Fire(true);Check(!station.Check(contents,true),"fire gate retained");station.Fire(false);
        foreach(var state in new[]{MixedCompositeOrderNode.MixingProgress.Unmixed,MixedCompositeOrderNode.MixingProgress.OverMixed}) {
            batter.m_progress=state;Check(!station.Check(contents,true),"incomplete or overmixed batter rejected");
        }
        batter.m_progress=MixedCompositeOrderNode.MixingProgress.Mixed;
        batter.id=4;Check(!station.Check(contents,true),"unselected batter rejected");batter.id=3;
        expected.m_cookingStep.m_uID=20294;Check(!station.Check(contents,true),"different cooking step rejected");expected.m_cookingStep.m_uID=20295;
        expected.m_uID=90002;Check(!station.Check(contents,true),"inherited matchlist recipe alone grants no custom cooking");expected.m_uID=90001;
        expected.m_progress=CookedCompositeOrderNode.CookingProgress.Raw;Check(!station.Check(contents,true),"raw target ignored");expected.m_progress=CookedCompositeOrderNode.CookingProgress.Cooked;
        CustomStub.MixedBatterCooking.SetSceneActive(false);Check(!station.Check(contents,true),"inactive scene retains native gate");
        info.recipes=new ScriptableObject[0];CustomStub.MixedBatterCooking.SetSceneActive(true);Check(!station.Check(contents,true),"native-only menu retains native gate");
        info.config_4p=new LevelConfigSetupPerPlayerCountSO{hordeLevelConfig=new HordeLevelConfigSO{hordeWaveDataSOs=new[]{new HordeWaveDataSO{recipeListSO=new RecipeListSO{recipes=new ScriptableObject[]{selected}}}}}};
        CustomStub.MixedBatterCooking.SetSceneActive(true);Check(station.Check(contents,true),"four-player Horde wave recipes included");
        var multi=new CookedCompositeAssembledNode{m_cookingStep=step,m_composition=new AssembledDefinitionNode[]{batter,new AssembledDefinitionNode()}};
        Check(station.Check(multi,false)&&station.Check(multi,true),"native multi-ingredient success retained");
        Object.manager=null;CustomStub.MixedBatterCooking.SetSceneActive(true);Check(!station.Check(contents,true),"missing manager disables override");
        Console.WriteLine("PASS community recipe regressions: "+checks+" assertions, all 16 DLC08 burger meals and native stove gate");
    }
}
'''


def main():
    catalog = (EDITOR / "LayoutEditorCatalogApi.cs").read_text(encoding="utf-8-sig")
    burger = (EDITOR / "LayoutEditorBurgerApi.cs").read_text(encoding="utf-8-sig")
    station = (ROOT / "Assets/Scripts/Assembly-CSharp/ServerCookingStation.cs").read_text()
    # Both normal save and the Optional one-click endpoint use the same collector.
    assert "BurgerLayersFromSelectedRecipe(recipes[i])" in method(catalog, "SyncBurgerOptionalsForSavedRecipes")
    assert "BurgerLayersFromSelectedRecipe(so)" in method(catalog, "ComputeBurgerOptionalFillGuids")
    exporter = (EDITOR / "LayoutEditorSetExporter.cs").read_text(encoding="utf-8-sig")
    assert 'UsesCookedMixedBatter(levelInfo)) feats.Add("mixedbatter")' in method(exporter, "CollectActiveSceneStubFeatures")
    entry = (ROOT / "Assets/WebCustomStubRuntime/core/EntryPoint.cs").read_text(encoding="utf-8-sig")
    assert 'MixedBatterCooking.SetSceneActive(HasFeature("mixedbatter")' in entry
    entries = json.loads((ROOT / "layout-editor/web/public/recipes/dlc08.json").read_text())
    if isinstance(entries, dict):
        entries = entries["recipes"]
    meals = [item for item in entries if item["id"].startswith("DLC08_MD_") and "_burger_" in item["id"]]
    assert len(meals) == 16
    cases = "\n".join("        Burger(" + json.dumps(item["id"]) + ",new[]{" + ",".join(map(json.dumps, item["compositionIds"])) + "});" for item in meals)
    source = HARNESS.replace("__BURGER_CASES__", cases)
    source = source.replace("__WRAP_PATH__", next(line for line in catalog.splitlines() if "const string BurritoAssemblyPath" in line))
    for marker, text, name in [("__BUN__", burger, "IsBurgerBunId"), ("__FINISHED__", burger, "IsFinishedBurgerRecipe"),
                                ("__LAYERS__", catalog, "BurgerLayersFromSelectedRecipe"),
                                ("__MANAGED__", catalog, "IsAutoManagedBurgerOptionalItem"),
                                ("__USES_BATTER__", catalog, "UsesCookedMixedBatter"),
                                ("__CONTAINS_BATTER__", catalog, "ContainsCookedMixedBatter")]:
        source = source.replace(marker, method(text, name))
    # CanCook is an instance method. Its body is copied exactly from the host.
    start = station.index("private bool CanCook(")
    end = station.index("\n\tprivate void OnOrderCompositionChanged", start)
    source = source.replace("__CANCOOK__", station[start:end])
    with tempfile.TemporaryDirectory(prefix="community-recipe-fixes-") as temp:
        folder = Path(temp)
        (folder / "Program.cs").write_text(source)
        (folder / "NuGet.Config").write_text("<configuration><packageSources><clear /></packageSources></configuration>")
        runtime = ROOT / "Assets/WebCustomStubRuntime/Container/MixedBatterCooking.cs"
        (folder / "Checks.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup><Compile Include="' + str(runtime) + '" /></ItemGroup></Project>')
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", DOTNET_CLI_HOME=str(folder / "sdk-home"))
        subprocess.run(["dotnet", "run", "--project", str(folder / "Checks.csproj")], cwd=folder, env=env, check=True, timeout=90)
    print("LIMIT: Unity objects and Harmony dispatch are doubled. No Unity serialization or gameplay run.")


if __name__ == "__main__":
    main()
