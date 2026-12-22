#!/usr/bin/env python3
"""Execute production Save, snapshot, sidecar writer and Burger mutations with C#4 doubles.

AssetDatabase/Undo are doubled; actual temporary disk files exercise rollback and
sidecar Move/Replace failure after BurgerApi's nested SaveAssets. No Unity writes.
"""
import os
from pathlib import Path
import re
import runpy
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
EDITOR = ROOT / 'Assets/Editor/LayoutEditor'
extract = runpy.run_path(str(Path(__file__).with_name('check-mode-recipe-consumers.py')))['extract']


HARNESS = r'''
using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
namespace UnityEngine {
    public class Object {
        public string name,path;
        public static int Copies,Destroyed;
        public static T Instantiate<T>(T value) where T:Object {
            Copies++;var copy=(T)value.MemberwiseClone();Fields(value,copy);return copy;
        }
        public static void Fields(Object source,Object target) {
            foreach(var field in source.GetType().GetFields()) {
                if(field.IsStatic)continue;
                var value=field.GetValue(source);var array=value as Array;
                field.SetValue(target,array==null?value:array.Clone());
            }
        }
        public static void DestroyImmediate(Object value) { Destroyed++; }
    }
    public class ScriptableObject:Object { public static T CreateInstance<T>() where T:ScriptableObject,new(){return new T();} }
    public class Component:Object {
        public GameObject gameObject;
        public T GetComponent<T>() where T:class{return gameObject.GetComponent<T>();}
        public T[] GetComponents<T>() where T:class{return gameObject.GetComponents<T>();}
    }
    public class Transform:Component {
        public new string name{get{return gameObject.name;}}public Transform parent;
        public List<Transform> children=new List<Transform>();public int childCount{get{return children.Count;}}
        public Transform GetChild(int i){return children[i];}
        public void SetParent(Transform p,bool world){gameObject.scene.roots.Remove(gameObject);parent=p;p.children.Add(this);}
    }
    public class GameObject:Object {
        public UnityEngine.SceneManagement.Scene scene;public Transform transform;
        public List<Component> components=new List<Component>();
        public GameObject(string n){name=n;transform=new Transform{gameObject=this};components.Add(transform);}
        public T GetComponent<T>() where T:class{foreach(var c in components)if(c is T)return c as T;return null;}
        public T[] GetComponents<T>() where T:class{var r=new List<T>();foreach(var c in components)if(c is T)r.Add(c as T);return r.ToArray();}
        public T[] GetComponentsInChildren<T>(bool inactive) where T:class{
            var r=new List<T>(GetComponents<T>());foreach(var c in transform.children)r.AddRange(c.gameObject.GetComponentsInChildren<T>(inactive));return r.ToArray();
        }
    }
    public static class JsonUtility {
        public static string ToJson<T>(T value,bool pretty=false) { return System.Text.Json.JsonSerializer.Serialize(value,new System.Text.Json.JsonSerializerOptions {IncludeFields=true}); }
        public static T FromJson<T>(string json) { return System.Text.Json.JsonSerializer.Deserialize<T>(json,new System.Text.Json.JsonSerializerOptions {IncludeFields=true}); }
    }
}
namespace UnityEngine.SceneManagement {
    public class Scene {
        public string path;public bool isLoaded,dirty;public List<GameObject> roots=new List<GameObject>();
        public bool IsValid() { return path!=null; }
        public GameObject[] GetRootGameObjects() { return roots.ToArray(); }
    }
    public static class SceneManager {
        public static int sceneCount { get { return 0; } }
        public static Scene GetSceneAt(int i) { return new Scene(); }
        public static Scene GetSceneByPath(string p) { return new Scene(); }
        public static void MoveGameObjectToScene(GameObject go,Scene s) { go.scene=s;s.roots.Add(go); }
    }
}
namespace LevelEditorStub { }
namespace UnityEditor { }
namespace UnityEditor.SceneManagement {
    public static class EditorSceneManager { public static void MarkSceneDirty(UnityEngine.SceneManagement.Scene s){s.dirty=true;} }
}
public class SpecificPseudoPrefabTag:Component { public string prefabTag; }
public class PseudoPrefabStub:Component { public PseudoPrefabSO pseudoPrefabSO; }
public class PseudoPrefabServingStationHordeStub:PseudoPrefabStub { }
class PseudoPrefabManagerStub:Component { public LevelInfoSO levelInfo; }
public class PseudoPrefabSO:ScriptableObject { public string prefabName,assetPath; }
class CustomRecipeSO:ScriptableObject {
    public ScriptableObject[] compositionSOs,optionalSOs;
    public ScriptableObject icon;
    public GameObject model;public PseudoPrefabSO modelSO;public string recipeName;
}
class CustomRecipeOptionalBurgerSO:CustomRecipeSO {
    public PseudoPrefabSO bunSO;public PseudoPrefabSO[] ingredientModelSOs;
    public GameObject[] ingredientModels;public int ingredientContainerCapacity,uID;
}
class CustomRecipeConfigSO:ScriptableObject { public int uidPrefix=12,nextSequence=5; }
public class RecipeListSO:ScriptableObject {public ScriptableObject[] recipes;}
public class HordeWaveDataSO:ScriptableObject {public RecipeListSO recipeListSO;public int intervalSeconds;public PseudoPrefabSO[] enemies;public int[] spawnTimes;}
public class HordeLevelConfigSO:ScriptableObject {public int targetRepairCostMax;public HordeWaveDataSO[] hordeWaveDataSOs;}
public class LevelConfigSetupPerPlayerCountSO:ScriptableObject { public ScriptableObject[] scriptedRecipes;public HordeLevelConfigSO hordeLevelConfig; }
public class LevelInfoSO:ScriptableObject {
    public enum LevelType { Campaign,Dynamic,Horde }
    public LevelType levelType=LevelType.Horde;
    public string sceneName;
    public string[] dependencies;public ScriptableObject[] recipes,optionalRecipeMatchListItems;
    public LevelConfigSetupPerPlayerCountSO config_1p,config_2p,config_3p,config_4p;
    public int revision;
    public RecipeListSO[] recipeListSOs;public int[] roundTimes;
}
public class IngredientEntryDto { }
__DTOS__
static class LayoutEditorSafety { public static string PlayModeWriteBlockReason() { return null; } }
static class LayoutEditorLog { public static void Log(string s) { } public static void LogWarning(string s) { } }
static class Undo {
    static int group;public static void RecordObject(object value,string label) { }
    public static void IncrementCurrentGroup() { group++; }public static int GetCurrentGroup() { return group; }
    public static void RegisterFullObjectHierarchyUndo(object value,string label) { }
    public static void RevertAllDownToGroup(int value) { }public static void CollapseUndoOperations(int value) { }
    public static void RegisterCreatedObjectUndo(GameObject go,string label) { }
    public static T AddComponent<T>(GameObject go) where T:Component,new(){var c=new T{gameObject=go};go.components.Add(c);return c;}
    public static void DestroyObjectImmediate(Component c){c.gameObject.components.Remove(c);}
}
static class PrefabUtility {public static UnityEngine.Object GetPrefabParent(GameObject go){return null;}}
static class LayoutEditorPseudoReload {
    public static void SaveScenePrepared(UnityEngine.SceneManagement.Scene scene,bool fallback){throw new Exception("closed scene must not be saved");}
}
static class EditorUtility {
    public static void SetDirty(object value) { }
    public static void CopySerialized(UnityEngine.Object source,UnityEngine.Object target) { UnityEngine.Object.Fields(source,target); }
}
// Forward real file operations, injecting only the final sidecar commit failure.
static class File {
    public static bool Fail;public static int SidecarAttempts;
    public static Action BeforeCommit;
    public static bool Exists(string path) { return System.IO.File.Exists(path); }
    public static byte[] ReadAllBytes(string path) { return System.IO.File.ReadAllBytes(path); }
    public static string ReadAllText(string path) { return System.IO.File.ReadAllText(path); }
    public static void WriteAllBytes(string path,byte[] bytes) { System.IO.File.WriteAllBytes(path,bytes); }
    public static void WriteAllText(string path,string text) { System.IO.File.WriteAllText(path,text); }
    public static void Delete(string path) { System.IO.File.Delete(path); }
    static void Commit() { SidecarAttempts++;if(BeforeCommit!=null)BeforeCommit();if(Fail)throw new IOException("sidecar commit injected failure"); }
    public static void Move(string source,string target) { Commit();System.IO.File.Move(source,target); }
    public static void Replace(string source,string target,string backup) { Commit();System.IO.File.Move(source,target,true); }
}
static class AssetDatabase {
    public static readonly Dictionary<string,UnityEngine.Object> Assets=new Dictionary<string,UnityEngine.Object>();
    public static int Saves;
    public static bool Editing;
    public static void StartAssetEditing(){if(Editing)throw new Exception("nested batch");Editing=true;}
    public static void StopAssetEditing(){if(!Editing)throw new Exception("unbalanced batch");Editing=false;}
    public static string GetAssetPath(UnityEngine.Object value) { return value==null?"":value.path; }
    public static string CreateFolder(string parent,string name){Directory.CreateDirectory(parent+"/"+name);File.WriteAllText(parent+"/"+name+".meta","new folder guid");return "guid";}
    public static void CreateAsset(UnityEngine.Object asset,string path){asset.path=path;Assets.Add(path,asset);File.WriteAllText(path,"new asset");File.WriteAllText(path+".meta","new asset guid");}
    public static string GetImplicitAssetBundleName(string path){return "fixture/info_fixture";}
    public static T LoadAssetAtPath<T>(string path) where T:UnityEngine.Object {
        UnityEngine.Object value;return Assets.TryGetValue(path,out value)?value as T:null;
    }
    public static UnityEngine.Object LoadMainAssetAtPath(string path) { return LoadAssetAtPath<UnityEngine.Object>(path); }
    public static string AssetPathToGUID(string path) { return path; }public static string GUIDToAssetPath(string path) { return path; }
    public static string[] FindAssets(string filter,string[] folders) {
        if(!filter.StartsWith("t:",StringComparison.Ordinal)||filter.Length==2||filter.IndexOf(' ')>=0)
            throw new NotSupportedException("FindAssets double supports only a type filter");
        var result=new List<string>();
        foreach(var pair in Assets) {
            bool inFolder=false;
            foreach(var folder in folders)
                if(pair.Key.StartsWith(folder.TrimEnd('/')+"/",StringComparison.OrdinalIgnoreCase)){inFolder=true;break;}
            if(!inFolder)continue;
            for(var type=pair.Value.GetType();type!=null;type=type.BaseType)
                if(string.Equals(type.Name,filter.Substring(2),StringComparison.OrdinalIgnoreCase)){result.Add(AssetPathToGUID(pair.Key));break;}
        }
        result.Sort(StringComparer.Ordinal);return result.ToArray();
    }
    public static bool IsValidFolder(string path) { return Directory.Exists(path); }
    public static string[] GetSubFolders(string path) { return Directory.GetDirectories(path); }
    public static bool DeleteAsset(string path) {
        var remove=new List<string>();foreach(var key in Assets.Keys)if(key==path||key.StartsWith(path+"/"))remove.Add(key);
        foreach(var key in remove)Assets.Remove(key);
        if(Directory.Exists(path))Directory.Delete(path,true);else if(File.Exists(path))File.Delete(path);
        if(File.Exists(path+".meta"))File.Delete(path+".meta");return true;
    }
    public static bool CopyAsset(string source,string target) {
        var copy=UnityEngine.Object.Instantiate(Assets[source]);copy.path=target;Assets.Add(target,copy);
        File.WriteAllText(target,"copied optional");File.WriteAllText(target+".meta","new-guid");return true;
    }
    public static string State(UnityEngine.Object value) {
        var result=new StringBuilder();
        foreach(var field in value.GetType().GetFields()) {
            if(field.IsStatic)continue;result.Append(field.Name+"=");var v=field.GetValue(value);var array=v as Array;
            if(array!=null)foreach(var item in array)result.Append(Ref(item)+",");else result.Append(Ref(v));
            result.Append(";");
        }
        return result.ToString();
    }
    static string Ref(object value) { var asset=value as UnityEngine.Object;return asset!=null?asset.path:value==null?"null":value.ToString(); }
    public static void SaveAssets() {
        Saves++;foreach(var pair in Assets)if(File.Exists(pair.Key))File.WriteAllText(pair.Key,State(pair.Value));
    }
}
class AssetImporter {
    public string assetBundleName;public static AssetImporter GetAtPath(string path){return new AssetImporter();}public void SaveAndReimport(){}
}
static class LayoutEditorLevelAdminApi {
    public const string LevelSetsRoot="Assets/LevelSets";
    public static bool AssetFolderExists(string path) { return Directory.Exists(path); }
    public static bool IsUidConflicting(int uid) { return false; }
    public static void GetOrCreateCustomRecipeConfig(string set) {
        var setPath=LevelSetsRoot+"/"+set;var root=setPath+"/custom_recipes";
        if(!Directory.Exists(root))AssetDatabase.CreateFolder(setPath,"custom_recipes");
        AssetDatabase.CreateAsset(new CustomRecipeConfigSO(),root+"/CustomRecipeConfig.asset");
        File.WriteAllText(root+"/names.json","initial names");
        File.WriteAllText(root+"/names.json.meta","names guid");
    }
    public static string CustomRecipeNamesPath(string set,string path) { return Path.GetDirectoryName(path)+"/names.json"; }
    public static void AddCustomRecipeName(string path,string id,string zh,string en) { File.WriteAllText(path,"allocated name"); }
}
static class LayoutEditorBurgerApi {
    const string LevelBurgerOptionalFileName="BurgerOptional";
    public static CustomRecipeOptionalBurgerSO Template;
    static CustomRecipeOptionalBurgerSO FindCommonW2BurgerModelAssembly() { return Template; }
    static bool IsFinishedBurgerRecipe(CustomRecipeSO recipe) { return true; }
    static bool IsBurgerBunId(string id) { return id=="bun"; }
    static void CollectCommonW2LayerModelBindings(out Dictionary<string,PseudoPrefabSO> a,out Dictionary<string,GameObject> b) {
        a=new Dictionary<string,PseudoPrefabSO>();b=new Dictionary<string,GameObject>();
    }
    static void ResolveLayerModel(ScriptableObject layer,Dictionary<string,PseudoPrefabSO> a,Dictionary<string,GameObject> b,
        Dictionary<string,PseudoPrefabSO> c,Dictionary<string,GameObject> d,out PseudoPrefabSO so,out GameObject go) { so=null;go=null; }
__BURGER__
}
static class LayoutEditorLevelModeStore {
    const string AssetFolder="mode_assets",StoreFolder="mode_config~";
    const string HordeEnemyCatalogRoot="enemies";const int MaxSeconds=86400;
    public const int MaxJsonBytes=2097152,MaxRecipesPerMenu=256,MaxEnemiesPerWave=256,MaxWavesPerPlayer=128;
    public static bool Rebuild,SyncFail;
    public static ScriptableObject[] NextMenu;
    public static ScriptableObject IconTarget;
    static string AbsPath(string path) { return Path.GetFullPath(path); }
    static string GetStorePath(string path) { return Path.Combine(Path.GetDirectoryName(path),"mode_config~/mode_config.json"); }
    static void ValidatePhysicalPath(string path) { }
    static string ValidateLevelPath(string path,LevelInfoSO info) { return info==null?"missing":null; }
    static string ValidateForSave(string path,LevelInfoSO info,LevelModeConfigDto dto) { return LayoutEditorHordeSuperBake.ValidateConfig(dto); }
    static PseudoPrefabSO ResolveEnemy(string guid){return AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(AssetDatabase.GUIDToAssetPath(guid));}
    static ScriptableObject ResolveRecipe(string guid){return AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));}
    static bool NativeMatches(string path,LevelInfoSO info,LevelModeConfigDto dto) { return !Rebuild; }
    static void SynchronizeAssets(string path,LevelInfoSO info,LevelModeConfigDto dto) {
        if(dto.gameMode=="Horde"){StageNativeAssets(path,info,dto);return;}
        var root=Path.GetDirectoryName(path)+"/mode_assets";Directory.CreateDirectory(root+"/r_new");
        File.WriteAllText(root+".meta","new root meta");File.WriteAllText(root+"/r_new.meta","new revision meta");
        File.WriteAllText(root+"/r_new/menu.asset","new menu");info.revision++;
        if(NextMenu!=null)info.recipes=NextMenu;
    }
    static void ApplySettings(LevelInfoSO info,LevelModeConfigDto dto) { info.dependencies=new[]{"bundle47"}; }
    static string GetMode(LevelInfoSO info) { return "Campaign"; }
    public static LevelModeConfigDto Load(string path,LevelInfoSO info) { return new LevelModeConfigDto(); }
    static void SyncRecipeData(LevelInfoSO info, bool mergeTrayIngredients = false) {
        if(IconTarget!=null)foreach(var item in info.recipes) {
            var recipe=item as CustomRecipeSO;if(recipe!=null&&recipe.icon==null)recipe.icon=IconTarget;
        }
        CustomRecipeOptionalBurgerSO optional;
        var error=LayoutEditorBurgerApi.FindOrCreateLevelBurgerOptional(info.path,"fixture",out optional);
        if(error!=null)throw new Exception(error);
        LayoutEditorBurgerApi.SyncLevelBurgerOptionalFromBurgers(optional,new[]{(CustomRecipeSO)info.recipes[0]});
        info.optionalRecipeMatchListItems=new ScriptableObject[]{optional};
        if(SyncFail)throw new IOException("consumer failure");
    }
__STORE__
}
class Checks {
    static int count;static void Check(bool ok,string label) { count++;if(!ok)throw new Exception(label); }
    static LevelModeConfigDto NineWaves(int extra) {
        var dto=new LevelModeConfigDto{gameMode="Horde",hordeSuper=new HordeSuperConfigDto(),hordeConfigs=new HordePlayerConfigDto[4]};
        for(int p=0;p<4;p++){
            var player=new HordePlayerConfigDto{targetRepairCostMax=100+p,waves=new HordeWaveDto[9]};dto.hordeConfigs[p]=player;
            for(int w=0;w<9;w++)player.waves[w]=new HordeWaveDto{
                id="p"+(p+1)+"_wave_"+(w+1),intervalSeconds=20+w,recipeGuids=new[]{"burger.asset","burger.asset"},
                enemyGuids=new[]{"stale"},spawnTimes=new[]{999},doorQueues=new[]{
                    new HordeDoorQueueDto{doorPath="Doors/Z",normalCount=1,superCount=1+extra,startTimeSeconds=3+w,intervalSeconds=5},
                    new HordeDoorQueueDto{doorPath="Doors/A",normalCount=1+p,level2Count=1+w%2,startTimeSeconds=10+w,intervalSeconds=2}}};
        }
        return dto;
    }
    static Dictionary<string,string> DiskState() {
        var files=new Dictionary<string,string>();
        foreach(var path in Directory.GetFiles("Assets","*",SearchOption.AllDirectories))files.Add(path,Convert.ToBase64String(File.ReadAllBytes(path)));
        return files;
    }
    static void SameDisk(Dictionary<string,string> before,string label) {
        var after=DiskState();Check(after.Count==before.Count,label+" file count");
        foreach(var pair in before){string value;Check(after.TryGetValue(pair.Key,out value)&&value==pair.Value,label+" exact bytes "+pair.Key);}
    }
    static void IconTransaction(bool saveScene) {
        var root="Assets/LevelSets/fixture/data/level";Directory.CreateDirectory(root);
        var recipesRoot="Assets/LevelSets/fixture/custom_recipes";Directory.CreateDirectory(recipesRoot+"/nested");
        AssetDatabase.Assets.Clear();
        var owned=new CustomRecipeSO{path=recipesRoot+"/owned.asset"};
        var incoming=new CustomRecipeOptionalBurgerSO{path=recipesRoot+"/nested/incoming.asset"};
        var shared=new CustomRecipeSO{path="Assets/commonW2/custom_recipes/shared.asset"};
        var sibling=new CustomRecipeSO{path=recipesRoot+"_other/sibling.asset"};
        var otherSet=new CustomRecipeSO{path="Assets/LevelSets/other/custom_recipes/other.asset"};
        var wrongType=new PseudoPrefabSO{path=recipesRoot+"/not_recipe.asset",name="unrelated"};
        var icon=new PseudoPrefabSO{path="Assets/commonW2/icon.asset"};
        var oldMenu=new ScriptableObject[]{owned,owned};
        var player=new LevelConfigSetupPerPlayerCountSO{path=root+"/player.asset",scriptedRecipes=oldMenu};
        var info=new LevelInfoSO{path=root+"/info.asset",sceneName="level",recipes=oldMenu,config_4p=player};
        var config=new CustomRecipeConfigSO{path=recipesRoot+"/CustomRecipeConfig.asset"};
        LayoutEditorBurgerApi.Template=new CustomRecipeOptionalBurgerSO{path=root+"/template.asset"};
        foreach(var asset in new UnityEngine.Object[]{owned,incoming,shared,sibling,otherSet,wrongType,icon,info,player,config,LayoutEditorBurgerApi.Template}) {
            Directory.CreateDirectory(Path.GetDirectoryName(asset.path));AssetDatabase.Assets.Add(asset.path,asset);
            File.WriteAllText(asset.path,AssetDatabase.State(asset));File.WriteAllText(asset.path+".meta","original guid "+asset.path);
        }
        File.WriteAllText(root+"/names.json","old names");
        var found=AssetDatabase.FindAssets("t:CustomRecipeSO",new[]{recipesRoot});
        Check(found.Length==2&&Array.IndexOf(found,owned.path)>=0&&Array.IndexOf(found,incoming.path)>=0,
            "FindAssets includes owned descendants/subclasses and excludes wrong type/shared/sibling/other set");
        Check(Array.IndexOf(info.recipes,incoming)<0&&Array.IndexOf(player.scriptedRecipes,incoming)<0,
            "incoming recipe exists in set library but not snapshot-time menus");
        var disk=DiskState();var ownedState=AssetDatabase.State(owned);var incomingState=AssetDatabase.State(incoming);
        int attempts=File.SidecarAttempts,saves=AssetDatabase.Saves,commits=0;
        LayoutEditorLevelModeStore.Rebuild=true;LayoutEditorLevelModeStore.SyncFail=false;
        LayoutEditorLevelModeStore.NextMenu=new ScriptableObject[]{owned,incoming};LayoutEditorLevelModeStore.IconTarget=icon;
        File.Fail=true;
        File.BeforeCommit=delegate {
            commits++;
            Check(AssetDatabase.Saves>saves&&ReferenceEquals(info.recipes[1],incoming),"sidecar failure follows SaveAssets with incoming menu installed");
            foreach(var recipe in new CustomRecipeSO[]{owned,incoming})
                Check(ReferenceEquals(recipe.icon,icon)&&File.ReadAllText(recipe.path)==AssetDatabase.State(recipe)
                    &&File.ReadAllText(recipe.path).Contains("icon="+icon.path+";"),"null icon repaired and persisted before sidecar failure "+recipe.path);
        };
        string error;
        try { error=LayoutEditorLevelModeStore.Save(info.path,info,new LevelModeConfigDto{gameMode="Dynamic"},saveScene); }
        finally { File.BeforeCommit=null;File.Fail=false;LayoutEditorLevelModeStore.NextMenu=null;LayoutEditorLevelModeStore.IconTarget=null; }
        Check(error!=null&&error.Contains("sidecar commit injected failure")&&commits==1&&File.SidecarAttempts==attempts+1,
            "icon rollback reached injected final sidecar failure: "+error);
        foreach(var recipe in new CustomRecipeSO[]{owned,incoming})
            Check(ReferenceEquals(AssetDatabase.LoadMainAssetAtPath(recipe.path),recipe)&&recipe.icon==null,
                "owned recipe original identity and null icon restored "+recipe.path);
        Check(AssetDatabase.State(owned)==ownedState&&AssetDatabase.State(incoming)==incomingState,"owned recipe complete memory restored");
        Check(info.recipes.Length==2&&ReferenceEquals(info.recipes[0],owned)&&ReferenceEquals(info.recipes[1],owned)
            &&ReferenceEquals(player.scriptedRecipes[0],owned),"old repeated menus restored after incoming icon repair");
        SameDisk(disk,"owned and incoming icon rollback");
        // Mutate excluded assets after snapshot creation to prove rollback does not own them.
        using(var snapshot=new LayoutEditorLevelModeStore.RecipeDataSnapshot(info)) {
            foreach(var recipe in new[]{shared,sibling,otherSet}){recipe.icon=icon;File.WriteAllText(recipe.path,"outside transaction");}
            wrongType.name="outside transaction";File.WriteAllText(wrongType.path,"outside transaction");
            owned.icon=icon;incoming.icon=icon;
            Check(snapshot.Rollback()==null,"directory/type boundary snapshot rolls back");
        }
        foreach(var recipe in new[]{shared,sibling,otherSet})
            Check(ReferenceEquals(AssetDatabase.LoadMainAssetAtPath(recipe.path),recipe)&&ReferenceEquals(recipe.icon,icon)
                &&File.ReadAllText(recipe.path)=="outside transaction","excluded recipe memory and bytes not captured "+recipe.path);
        Check(wrongType.name=="outside transaction"&&File.ReadAllText(wrongType.path)=="outside transaction","non-recipe in owned directory not captured");
        Check(owned.icon==null&&incoming.icon==null,"boundary snapshot still captures both owned recipes");
        Directory.Delete("Assets",true);
    }
    static void CheckNine(LevelModeConfigDto dto,LevelInfoSO info,int extra) {
        Check(dto.hordeConfigs.Length==4,"all four player sidecars retained");
        var players=new[]{info.config_1p,info.config_2p,info.config_3p,info.config_4p};
        var seen=new HashSet<UnityEngine.Object>();
        for(int p=0;p<4;p++){
            var native=players[p].hordeLevelConfig;
            Check(seen.Add(players[p])&&seen.Add(native),"private native player/config "+p);
            Check(native.targetRepairCostMax==100+p&&native.hordeWaveDataSOs.Length==9&&dto.hordeConfigs[p].waves.Length==9,"all nine waves per player "+p);
            for(int w=0;w<9;w++){
                var wave=dto.hordeConfigs[p].waves[w];var asset=native.hordeWaveDataSOs[w];
                var first=2+p+w%2;var total=first+2+extra;
                Check(wave.id=="p"+(p+1)+"_wave_"+(w+1)&&wave.intervalSeconds==20+w,"wave identity/interval "+p+"/"+w);
                Check(wave.doorQueues.Length==2&&wave.doorQueues[0].doorPath=="Doors/A"&&wave.doorQueues[1].doorPath=="Doors/Z","canonical door order");
                Check(wave.doorQueues[0].normalCount==1+p&&wave.doorQueues[0].level2Count==1+w%2&&wave.doorQueues[1].superCount==1+extra,"queue class counts retained");
                Check(wave.recipeGuids.Length==2&&wave.recipeGuids[0]=="burger.asset"&&wave.recipeGuids[1]=="burger.asset"&&wave.superEnemyCount==0,"duplicate recipe order and exclusive queue retained");
                Check(seen.Add(asset)&&seen.Add(asset.recipeListSO),"private wave/menu assets");
                Check(asset.intervalSeconds==20+w&&asset.recipeListSO.recipes.Length==2&&asset.recipeListSO.recipes[0]==info.recipes[0]&&asset.recipeListSO.recipes[1]==info.recipes[0],"native interval and duplicate menus");
                Check(wave.enemyGuids.Length==total&&wave.spawnTimes.Length==total&&asset.enemies.Length==total&&asset.spawnTimes.Length==total,"complete queue event counts");
                for(int i=0;i<total;i++){
                    int time=i<first?10+w+i*2:3+w+(i-first)*5;
                    var enemy=(i<1+p||i==first)?"enemies/unbread_a.asset":"enemies/unbread_c.asset";
                    Check(wave.enemyGuids[i]==enemy&&asset.enemies[i]==AssetDatabase.Assets[enemy]&&wave.spawnTimes[i]==time&&asset.spawnTimes[i]==time,"canonical tier/time pair "+p+"/"+w+"/"+i);
                }
            }
        }
        Check(LayoutEditorLevelModeStore.ValidateDoorQueues(dto)==null,"saved nine-wave queues are canonical");
    }
    static void NineWaveTransaction(bool saveScene) {
        var root="Assets/LevelSets/fixture/data/level";Directory.CreateDirectory(root);
        Directory.CreateDirectory("Assets/LevelSets/fixture/custom_recipes");AssetDatabase.Assets.Clear();
        var bun=new PseudoPrefabSO{path="bun.asset",name="bun"};var filling=new PseudoPrefabSO{path="filling.asset"};
        var burger=new CustomRecipeSO{path="burger.asset",compositionSOs=new ScriptableObject[]{bun,filling,filling}};
        var info=new LevelInfoSO{path=root+"/info.asset",sceneName="level",recipes=new ScriptableObject[]{burger,burger},dependencies=new[]{"bundle18"}};
        var config=new CustomRecipeConfigSO{path="Assets/LevelSets/fixture/custom_recipes/CustomRecipeConfig.asset"};
        var template=new CustomRecipeOptionalBurgerSO{path="template.asset"};LayoutEditorBurgerApi.Template=template;
        for(int p=0;p<4;p++){
            var player=new LevelConfigSetupPerPlayerCountSO{path=root+"/original_"+p+".asset",scriptedRecipes=new ScriptableObject[]{burger}};
            typeof(LevelInfoSO).GetField("config_"+(p+1)+"p").SetValue(info,player);AssetDatabase.Assets.Add(player.path,player);
        }
        foreach(var asset in new UnityEngine.Object[]{info,config,template})AssetDatabase.Assets.Add(asset.path,asset);
        AssetDatabase.Assets.Add(burger.path,burger);
        foreach(var enemy in new[]{"enemies/unbread_a.asset","enemies/unbread_c.asset"})AssetDatabase.Assets.Add(enemy,new PseudoPrefabSO{path=enemy});
        foreach(var asset in new UnityEngine.Object[]{info,config,info.config_1p,info.config_2p,info.config_3p,info.config_4p})File.WriteAllText(asset.path,"original "+asset.path);
        File.WriteAllText(root+"/names.json","old names");
        LayoutEditorLevelModeStore.Rebuild=true;LayoutEditorLevelModeStore.SyncFail=false;
        var input=NineWaves(0);var original=LayoutEditorLevelModeStore.ToJson(input);var disk=DiskState();
        Check(LayoutEditorLevelModeStore.ValidateDoorQueues(input)!=null,"stale caller arrays fail canonical validation before compilation");
        LevelModeConfigDto compiled;
        Check(LayoutEditorLevelModeStore.CompileDoorQueues(input,out compiled)==null&&!ReferenceEquals(compiled,input)&&LayoutEditorLevelModeStore.ValidateDoorQueues(compiled)==null,"real compiler returns independent canonical nine-wave DTO");
        Check(LayoutEditorLevelModeStore.ToJson(input)==original,"direct compiler preserves unsorted input");
        foreach(var rawQueues in new[]{"false","{}","0","\"queue\""}){
            bool rejected=false;try{LayoutEditorLevelModeStore.ParseJson("{\"gameMode\":\"Horde\",\"hordeConfigs\":[{\"waves\":[{\"doorQueues\":"+rawQueues+"}]}]}");}catch(InvalidDataException){rejected=true;}
            Check(rejected,"production raw JSON rejects invalid queue type "+rawQueues);
        }
        Check(LayoutEditorLevelModeStore.ParseJson("{\"gameMode\":\"Horde\",\"hordeConfigs\":[{\"waves\":[{\"id\":\"doorQueues\",\"doorQueues\":[]}]}]}").hordeConfigs[0].waves[0].doorQueues==null,"empty legacy queue normalizes to disabled despite field-name scalar");
        int attempts=File.SidecarAttempts,saves=AssetDatabase.Saves;
        File.Fail=true;var error=LayoutEditorLevelModeStore.Save(info.path,info,input,saveScene);
        Check(error!=null&&error.Contains("sidecar commit injected failure")&&File.SidecarAttempts==attempts+1&&AssetDatabase.Saves>saves,"initial nine-wave failure reaches final commit after nested saves");
        SameDisk(disk,"initial nine-wave rollback");
        Check(!Directory.Exists(root+"/mode_assets")&&info.config_1p.path==root+"/original_0.asset"&&config.nextSequence==5,"initial nine-wave staging and UID rolled back");
        Check(LayoutEditorLevelModeStore.ToJson(input)==original,"failed compiler/save preserves caller nine-wave DTO");
        File.Fail=false;Check(LayoutEditorLevelModeStore.Save(info.path,info,input,saveScene)==null,"complete nine-wave save succeeds");
        var sidecar=root+"/mode_config~/mode_config.json";
        var raw=File.ReadAllText(sidecar);CheckNine(JsonUtility.FromJson<LevelModeConfigDto>(raw),info,0);
        var saved=LayoutEditorLevelModeStore.ParseJson(raw);CheckNine(saved,info,0);
        Check(LayoutEditorLevelModeStore.ToJson(input)==original,"successful save preserves caller ordering and stale native arrays");
        var tag=LayoutEditorHordeSuperBake.BuildTag(saved);
        CheckNine(LayoutEditorLevelModeStore.ParseJson(Uri.UnescapeDataString(tag.Substring(LayoutEditorHordeSuperBake.TagPrefix.Length))),info,0);
        var objects=new Dictionary<string,UnityEngine.Object>(AssetDatabase.Assets);var states=new Dictionary<string,string>();
        foreach(var pair in objects)states.Add(pair.Key,AssetDatabase.State(pair.Value));
        disk=DiskState();var changed=NineWaves(1);var changedJson=LayoutEditorLevelModeStore.ToJson(changed);
        File.Fail=true;attempts=File.SidecarAttempts;saves=AssetDatabase.Saves;
        error=LayoutEditorLevelModeStore.Save(info.path,info,changed,saveScene);
        Check(error!=null&&error.Contains("sidecar commit injected failure")&&File.SidecarAttempts==attempts+1&&AssetDatabase.Saves>saves,"replacement nine-wave failure reaches final commit");
        SameDisk(disk,"existing nine-wave rollback");Check(AssetDatabase.Assets.Count==objects.Count,"rollback removes only new native revision assets");
        foreach(var pair in objects)Check(AssetDatabase.Assets.ContainsKey(pair.Key)&&ReferenceEquals(AssetDatabase.Assets[pair.Key],pair.Value)&&AssetDatabase.State(pair.Value)==states[pair.Key],"rollback preserves native asset identity/fields "+pair.Key);
        Check(File.ReadAllText(sidecar)==raw&&LayoutEditorLevelModeStore.ToJson(changed)==changedJson,"exact nine-wave sidecar and caller input restored");
        CheckNine(LayoutEditorLevelModeStore.ParseJson(File.ReadAllText(sidecar)),info,0);
        File.Fail=false;Check(LayoutEditorLevelModeStore.Save(info.path,info,changed,saveScene)==null,"nine-wave replacement succeeds after rollback");
        CheckNine(JsonUtility.FromJson<LevelModeConfigDto>(File.ReadAllText(sidecar)),info,1);
        CheckNine(LayoutEditorLevelModeStore.ParseJson(File.ReadAllText(sidecar)),info,1);
        var invalid=NineWaves(0);invalid.hordeConfigs[3].waves[8].doorQueues[1].normalCount=-1;
        var invalidJson=LayoutEditorLevelModeStore.ToJson(invalid);attempts=File.SidecarAttempts;saves=AssetDatabase.Saves;disk=DiskState();
        Check(LayoutEditorLevelModeStore.Save(info.path,info,invalid,saveScene)!=null&&AssetDatabase.Saves==saves&&File.SidecarAttempts==attempts,"invalid last player/ninth wave rejected before writes");
        Check(LayoutEditorLevelModeStore.ToJson(invalid)==invalidJson,"invalid compiler leaves input untouched");SameDisk(disk,"invalid queue preflight");
        Directory.Delete("Assets",true);
    }
    static void NewCookbookRollback() {
        const string root="Assets/LevelSets/fixture/data/level";
        const string recipesRoot="Assets/LevelSets/fixture/custom_recipes";
        AssetDatabase.Assets.Clear();
        Directory.CreateDirectory(root);
        var bun=new PseudoPrefabSO{path="bun.asset",name="bun"};
        var filling=new PseudoPrefabSO{path="filling.asset"};
        var burger=new CustomRecipeSO{path="burger.asset",compositionSOs=new ScriptableObject[]{bun,filling}};
        var info=new LevelInfoSO{sceneName="level",recipes=new ScriptableObject[]{burger}};
        AssetDatabase.CreateAsset(info,root+"/info.asset");
        LayoutEditorBurgerApi.Template=new CustomRecipeOptionalBurgerSO{path="template.asset",uID=58321052};
        AssetDatabase.Assets.Add("template.asset",LayoutEditorBurgerApi.Template);
        var before=DiskState();
        LayoutEditorLevelModeStore.Rebuild=true;
        File.Fail=true;
        string error;
        try { error=LayoutEditorLevelModeStore.Save(info.path,info,new LevelModeConfigDto{gameMode="Dynamic"},false); }
        finally { File.Fail=false; }
        Check(error!=null&&error.Contains("sidecar commit injected failure"),"first BurgerOptional reached sidecar failure");
        Check(!Directory.Exists(recipesRoot)&&AssetDatabase.LoadMainAssetAtPath(recipesRoot+"/CustomRecipeConfig.asset")==null,
            "rollback removes created config from disk and AssetDatabase");
        SameDisk(before,"first BurgerOptional config, names and folder rollback");
        Directory.Delete("Assets",true);
    }
    static void Main(string[] args) {
        Directory.SetCurrentDirectory(args[0]);
        foreach(bool existing in new[]{false,true})foreach(bool rebuild in new[]{false,true})foreach(bool oldRevision in new[]{false,true})foreach(bool saveScene in new[]{false,true}) {
            var root="Assets/LevelSets/fixture/data/level";Directory.CreateDirectory(root);
            var recipesRoot="Assets/LevelSets/fixture/custom_recipes";Directory.CreateDirectory(recipesRoot);
            AssetDatabase.Assets.Clear();
            var bun=new PseudoPrefabSO {path="bun.asset",name="bun"};
            var filling=new PseudoPrefabSO {path="filling.asset",name="filling"};
            var burger=new CustomRecipeSO {compositionSOs=new ScriptableObject[]{bun,filling,filling},path="burger.asset"};
            var oldMenu=new ScriptableObject[]{burger,burger};
            var player=new LevelConfigSetupPerPlayerCountSO {path=root+"/player.asset",scriptedRecipes=oldMenu};
            var info=new LevelInfoSO {path=root+"/info.asset",sceneName="level",recipes=oldMenu,config_4p=player,dependencies=new[]{"bundle18"}};
            var config=new CustomRecipeConfigSO {path=recipesRoot+"/CustomRecipeConfig.asset"};
            var template=new CustomRecipeOptionalBurgerSO {path="template.asset"};
            LayoutEditorBurgerApi.Template=template;
            foreach(var asset in new UnityEngine.Object[]{info,player,config,template}) {
                AssetDatabase.Assets.Add(asset.path,asset);File.WriteAllText(asset.path,"pre-request "+asset.path);
            }
            var optionalPath=root+"/BurgerOptional.asset";
            if(oldRevision) {
                Directory.CreateDirectory(root+"/mode_assets/r_old");
                File.WriteAllText(root+"/mode_assets/r_old/menu.asset","old menu");
                File.WriteAllText(root+"/mode_assets.meta","old mode root guid");
            }
            if(existing) {
                var optional=new CustomRecipeOptionalBurgerSO {path=optionalPath,bunSO=filling,optionalSOs=new ScriptableObject[]{bun},ingredientContainerCapacity=9};
                AssetDatabase.Assets.Add(optionalPath,optional);File.WriteAllText(optionalPath,"old optional disk");File.WriteAllText(optionalPath+".meta","old-guid");
            }
            var names=root+"/names.json";File.WriteAllText(names,"old names");
            var sidecar=root+"/mode_config~/mode_config.json";
            var hordeSidecar=root+"/mode_config~/horde_config.json";
            var oldSidecar=LayoutEditorLevelModeStore.ToJson(new LevelModeConfigDto{gameMode="Horde"});
            if(existing) {
                Directory.CreateDirectory(Path.GetDirectoryName(sidecar));File.WriteAllText(sidecar,oldSidecar);
                File.WriteAllText(hordeSidecar,"old Horde archive");
            }
            var bytes=File.ReadAllBytes(info.path);var oldState=AssetDatabase.State(info);
            var optionalBefore=AssetDatabase.LoadMainAssetAtPath(optionalPath);
            var optionalState=optionalBefore==null?null:AssetDatabase.State(optionalBefore);
            LayoutEditorLevelModeStore.Rebuild=rebuild;File.Fail=true;
            int copies=UnityEngine.Object.Copies,destroyed=UnityEngine.Object.Destroyed,saves=AssetDatabase.Saves,attempts=File.SidecarAttempts;
            var error=LayoutEditorLevelModeStore.Save(info.path,info,new LevelModeConfigDto {gameMode="Dynamic"},saveScene);
            Check(error!=null&&error.Contains("sidecar commit injected failure"),"actual final sidecar failure returned");
            Check(File.SidecarAttempts==attempts+1&&AssetDatabase.Saves>saves,"failure occurs after nested Burger SaveAssets");
            Check(AssetDatabase.State(info)==oldState&&info.recipes[0]==burger&&info.recipes[1]==burger,"old menu semantics/repetitions restored");
            Check(Convert.ToBase64String(File.ReadAllBytes(info.path))==Convert.ToBase64String(bytes),"exact LevelInfo disk restored");
            Check(config.nextSequence==5&&File.ReadAllText(config.path)=="pre-request "+config.path,"UID counter memory/disk restored");
            Check(File.ReadAllText(names)=="old names","names bytes restored");
            if(existing) {
                Check(AssetDatabase.LoadMainAssetAtPath(optionalPath)==optionalBefore&&AssetDatabase.State(optionalBefore)==optionalState,"existing Optional identity and fields restored");
                Check(File.ReadAllText(optionalPath)=="old optional disk"&&File.ReadAllText(optionalPath+".meta")=="old-guid","existing Optional disk and GUID restored");
                Check(File.ReadAllText(sidecar)==oldSidecar,"existing sidecar retained");
                Check(File.ReadAllText(hordeSidecar)=="old Horde archive","mode-specific Horde archive restored after failed commit");
            } else Check(!File.Exists(optionalPath)&&!File.Exists(optionalPath+".meta")&&AssetDatabase.LoadMainAssetAtPath(optionalPath)==null,"new Optional orphan and meta removed");
            if(!existing)Check(!File.Exists(hordeSidecar),"rollback leaves no new Horde archive");
            Check(!Directory.Exists(root+"/mode_assets/r_new"),"new mode revisions cleaned");
            if(oldRevision)Check(File.ReadAllText(root+"/mode_assets/r_old/menu.asset")=="old menu"
                &&File.ReadAllText(root+"/mode_assets.meta")=="old mode root guid","old revision and root metadata retained");
            else Check(!Directory.Exists(root+"/mode_assets")&&!File.Exists(root+"/mode_assets.meta"),"new mode parent/meta cleaned");
            Check(Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories).Length==0,"sidecar temporary file cleaned");
            Check(UnityEngine.Object.Copies-copies==UnityEngine.Object.Destroyed-destroyed+(existing?0:1),"snapshot copies disposed (new asset copy excluded)");
            File.Fail=false;
            LayoutEditorLevelModeStore.SyncFail=true;
            error=LayoutEditorLevelModeStore.SyncSaved(info.path,info);
            Check(error!=null&&error.Contains("consumer failure")&&AssetDatabase.State(info)==oldState,"Campaign full sync rolls back downstream failure");
            Check(config.nextSequence==5&&AssetDatabase.LoadMainAssetAtPath(optionalPath)==optionalBefore,"Campaign rollback restores UID/Optional ownership");
            LayoutEditorLevelModeStore.SyncFail=false;attempts=File.SidecarAttempts;
            Check(LayoutEditorLevelModeStore.SyncSaved(info.path,info)==null&&File.SidecarAttempts==attempts,"Campaign full sync succeeds without writing mode sidecar");
            Check(LayoutEditorLevelModeStore.Save(info.path,info,new LevelModeConfigDto {gameMode="Dynamic"},saveScene)==null,"subsequent successful save");
            var committed=AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalBurgerSO>(optionalPath);
            Check(committed.bunSO==bun&&committed.optionalSOs.Length==2&&committed.optionalSOs[0]==filling&&committed.optionalSOs[1]==filling,"success commits actual Burger layers");
            Check(File.ReadAllText(sidecar).Contains("Dynamic"),"success sidecar readback");
            if(existing)Check(File.ReadAllText(hordeSidecar)==oldSidecar,"successful mode change retains previous Horde sidecar");
            Directory.Delete("Assets",true);File.Delete("template.asset");
        }
        foreach(bool saveScene in new[]{false,true})NineWaveTransaction(saveScene);
        foreach(bool saveScene in new[]{false,true})IconTransaction(saveScene);
        NewCookbookRollback();
        Console.WriteLine("PASS "+count+" production Save/Burger/snapshot/sidecar failure checks including four-player nine-wave doorQueues and owned/incoming recipe icon rollback with directory/type boundaries (C#4; real temporary files, Unity doubles).");
    }
}
'''


def main():
    store = (EDITOR / 'LayoutEditorLevelModeStore.cs').read_text()
    burger = (EDITOR / 'LayoutEditorBurgerApi.cs').read_text()
    models = (EDITOR / 'LayoutEditorModels.cs').read_text()
    dtos = models[models.rfind('[Serializable]', 0, models.index('public class LevelModeRecipePhaseDto')):models.rfind('[Serializable]', 0, models.index('public class AudioConfigDto'))]
    # Extract the entire production nested helper, including constructors/instance methods.
    nested = re.search(r'    public sealed class RecipeDataSnapshot[\s\S]*?(?=\n    public static string ValidateForSave)', store)
    assert nested, 'snapshot helper'
    members = nested.group() + '\n' + '\n'.join(extract(store, name) for name in (
        'Save', 'SaveFile', 'PlayerConfigs', 'SyncSaved', 'ParseJson', 'ParseAuthoringJson', 'ParseUncompiledJson',
        'ToJson', 'ToAuthoringJson', 'IsEmptySmartConfigJson', 'FindSuperJsonValue', 'FindJsonValue', 'HordeSidecarPath',
        'CompileDoorQueues', 'ValidateDoorQueues', 'HasDoorQueues', 'GetQueueEnemyGuids', 'ExpandDoorQueues',
        'ValidateHordeWaveOpeners', 'CreateNativeModeAssets', 'CreateRecipeList', 'CreateAsset'))
    members += '\n' + extract(store, 'SynchronizeAssets').replace('void SynchronizeAssets(', 'void StageNativeAssets(', 1)
    methods = '\n'.join(extract(burger, name) for name in ('LevelBurgerOptionalAssetPath',
        'FindOrCreateLevelBurgerOptional', 'AssignLevelBurgerOptionalUid',
        'SyncLevelBurgerOptionalFromBurgers', 'SyncLevelBurgerOptionalFromLayers'))
    assert 'SyncRecipeData(info, mergeTrayIngredients)' in extract(store, 'SyncSaved')
    assert 'configs.Add(null)' in extract(store, 'SyncSavedForExport')
    for file, variable in [('SceneLayoutApplier.cs', 'steamerLevelInfo'), ('LayoutEditorSetExporter.cs', 'modeInfo')]:
        source = (EDITOR / file).read_text()
        call = source.index('LayoutEditorLevelModeStore.SyncSavedForScene(')
        assert 'LevelType.Campaign' not in source[max(0, call-180):call], file
    with tempfile.TemporaryDirectory(prefix='mode-recipe-transaction-') as temp:
        out = Path(temp)
        (out / 'Program.cs').write_text(HARNESS.replace('__STORE__', members).replace('__BURGER__', methods).replace('__DTOS__', dtos))
        (out / 'Checks.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            '<OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion>'
            '<GenerateAssemblyInfo>false</GenerateAssemblyInfo><EnableNETAnalyzers>false</EnableNETAnalyzers>'
            '<NoWarn>0649</NoWarn></PropertyGroup><ItemGroup><Compile Include="' + str(EDITOR / 'LayoutEditorHordeSuperBake.cs') + '" /></ItemGroup></Project>')
        work = out / 'files'
        work.mkdir()
        subprocess.run(['dotnet', 'run', '--project', str(out / 'Checks.csproj'), '--', str(work)],
            env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT='1'), check=True, timeout=120)


if __name__ == '__main__':
    main()
