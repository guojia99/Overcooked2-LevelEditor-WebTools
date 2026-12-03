#!/usr/bin/env python3
"""Execute production CreateLevel with injected Unity/asset-operation failures.

The template copier is tested unchanged in check-level-template-copy.py. Here its
double isolates CreateLevel's orchestration/rollback, including setup, backup,
partial folder/copy failures, binding-before-open, store and deletion failures.
Scene doubles also model dirty-scene autosave, global preview teardown/recovery,
and destroyed Unity asset handles.
"""
import os
from pathlib import Path
import re
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]


def extract(source, name):
    match = re.search(r'    (?:public|private|internal) static [^\n]+\b' + name + r'\(', source)
    assert match, name
    start = source.index('{', match.start())
    depth = 0
    for token in re.finditer(r'@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|//[^\n]*|/\*[\s\S]*?\*/|[{}]', source[start:]):
        if token.group() == '{':
            depth += 1
        elif token.group() == '}':
            depth -= 1
            if depth == 0:
                return source[match.start():start + token.end()]
    raise AssertionError(name)


HARNESS = r'''
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using LevelEditorStub;
using JsonUtility = UnityEngine.JsonUtility;
static class State {
    public static string failure;
    public static bool copied,saved,opened,cleaned,restored,sourceOpened,clearedLabels;
    public static bool previewVisible,previewRestored,refreshSet;
    public static LevelInfoSO oldInfo;
    public static LevelSetInfoSO savedSet;
    public static List<string> events=new List<string>();
    public static void Step(string s){events.Add(s);if(failure==s)throw new IOException("injected "+s);}
}
namespace UnityEngine {
    public class Object {
        public string name;
        bool destroyed;
        public static bool operator ==(Object a,Object b){
            if(ReferenceEquals(a,null))return ReferenceEquals(b,null)||b.destroyed;
            if(ReferenceEquals(b,null))return a.destroyed;
            return ReferenceEquals(a,b);
        }
        public static bool operator !=(Object a,Object b){return !(a==b);}
        public override bool Equals(object o){if(o!=null&&!(o is Object))return false;return this==o as Object;}
        public override int GetHashCode(){return base.GetHashCode();}
        public static T Instantiate<T>(T o) where T:Object {
            State.Step(o is LevelSetInfoSO?"backup":"preview");
            var set=o as LevelSetInfoSO;if(set!=null)return (T)(Object)new LevelSetInfoSO{levelInfos=set.levelInfos};
            return (T)(Object)((LevelInfoSO)(Object)o).Clone();
        }
        public static void DestroyImmediate(Object o){if(!ReferenceEquals(o,null))o.destroyed=true;}
    }
    public class ScriptableObject:Object { }
    public class Component:Object {
        public GameObject gameObject;
        public T GetComponent<T>() where T:class{return gameObject.GetComponent<T>();}
        public T[] GetComponents<T>() where T:class{return gameObject.GetComponents<T>();}
    }
    public class Transform:Component {
        public new string name{get{return gameObject.name;}}
        public Transform parent;public List<Transform> children=new List<Transform>();
        public int childCount{get{return children.Count;}}public Transform GetChild(int i){return children[i];}
        public void SetParent(Transform p,bool world){gameObject.scene.data.roots.Remove(gameObject);parent=p;p.children.Add(this);}
    }
    public class GameObject:Object {
        public UnityEngine.SceneManagement.Scene scene;public Transform transform;
        public List<Component> components=new List<Component>();
        public PseudoPrefabManagerStub[] managers;
        public GameObject():this("fixture"){}public GameObject(string n){name=n;transform=new Transform{gameObject=this};components.Add(transform);}
        public T GetComponent<T>() where T:class{foreach(var c in components)if(c is T)return c as T;return null;}
        public T[] GetComponents<T>() where T:class{var r=new List<T>();foreach(var c in components)if(c is T)r.Add(c as T);return r.ToArray();}
        public T[] GetComponentsInChildren<T>(bool inactive) where T:class{
            var r=new List<T>(GetComponents<T>());if(managers!=null)foreach(var m in managers)if(m is T)r.Add(m as T);
            foreach(var c in transform.children)r.AddRange(c.gameObject.GetComponentsInChildren<T>(inactive));return r.ToArray();
        }
    }
    public static class JsonUtility {
        static System.Text.Json.JsonSerializerOptions Options=new System.Text.Json.JsonSerializerOptions{IncludeFields=true};
        public static T FromJson<T>(string json){return System.Text.Json.JsonSerializer.Deserialize<T>(json,Options);}
        public static string ToJson<T>(T value,bool pretty=false){return System.Text.Json.JsonSerializer.Serialize(value,Options);}
    }
}
namespace LevelEditorStub {
    public class SpecificPseudoPrefabTag:UnityEngine.Component{public string prefabTag;}
    public class PseudoPrefabSO:UnityEngine.Object{public string prefabName,assetPath;}
    public class PseudoPrefabStub:UnityEngine.Component{public PseudoPrefabSO pseudoPrefabSO;}
    public class PseudoPrefabServingStationHordeStub:PseudoPrefabStub{ }
    public class LevelInfoSO:UnityEngine.ScriptableObject {
        public enum LevelType { Campaign,Dynamic,Horde }
        public LevelType levelType;
        public string levelName,levelNameZH,sceneName;
        public int[] recipes=new[]{7},roundTimes=new[]{15,15,15};
        public int maxOrderCount=8;
        public bool disableDynamicParenting,enableRespawnBounds=true;
        public LevelConfigSetupPerPlayerCountSO config_1p,config_2p,config_3p,config_4p;
        public LevelInfoSO Clone(){return (LevelInfoSO)MemberwiseClone();}
    }
    public class LevelSetInfoSO:UnityEngine.Object {public LevelInfoSO[] levelInfos;}
    public class LevelConfigSetupPerPlayerCountSO:UnityEngine.ScriptableObject {public int plateReturnTime=7;}
    public class PseudoPrefabManagerStub {public LevelInfoSO levelInfo;}
}
namespace UnityEngine.SceneManagement {
    public class SceneData {
        public bool dirty,valid=true,loaded=true,target;
        public string path;
        public List<UnityEngine.GameObject> roots;
    }
    public struct Scene {
        public SceneData data;
        public bool isDirty{get{return data.dirty;}}
        public bool isLoaded{get{return data!=null&&data.loaded;}}
        public string path{get{return data.path;}}
        public bool IsValid(){return data!=null&&data.valid;}
        public UnityEngine.GameObject[] GetRootGameObjects(){return data.roots.ToArray();}
    }
    public static class SceneManager {
        public static Scene[] scenes;
        public static int sceneCount{get{return scenes.Length;}}
        public static Scene GetSceneAt(int i){return scenes[i];}
        public static Scene GetSceneByPath(string p){foreach(var s in scenes)if(s.path==p)return s;return new Scene();}
        public static void MoveGameObjectToScene(UnityEngine.GameObject go,Scene s){go.scene=s;s.data.roots.Add(go);}
    }
}
namespace UnityEditor.SceneManagement {
    public class SceneSetup {public UnityEngine.SceneManagement.Scene scene;}
    public static class EditorSceneManager {
        public static void MarkSceneDirty(UnityEngine.SceneManagement.Scene s){s.data.dirty=true;}
        public static SceneSetup[] GetSceneManagerSetup(){
            State.Step("setup");return Array.ConvertAll(UnityEngine.SceneManagement.SceneManager.scenes,
                delegate(UnityEngine.SceneManagement.Scene s){return new SceneSetup{scene=s};});
        }
        public static UnityEngine.SceneManagement.Scene OpenScene(string path){
            State.sourceOpened=path.StartsWith("Assets/Template/");
            if(!State.copied||!State.saved||!State.clearedLabels)throw new Exception("opened before local bindings/settings/labels complete");
            State.Step("open");State.opened=true;
            State.oldInfo=AssetDatabase.info;
            AssetDatabase.info=State.oldInfo.Clone();UnityEngine.Object.DestroyImmediate(State.oldInfo);
            var binding=AssetDatabase.info;
            if(State.failure=="info_missing")File.Delete(AssetDatabase.infoPath);
            if(State.failure=="info_null")AssetDatabase.info=null;
            if(State.failure=="info_destroyed")UnityEngine.Object.DestroyImmediate(AssetDatabase.info);
            if(State.failure=="stub_unbound")binding=null;
            if(State.failure=="stub_destroyed"){binding=new LevelInfoSO();UnityEngine.Object.DestroyImmediate(binding);}
            if(State.failure=="stub_other")binding=new LevelInfoSO();
            var scene=Checks.Scene(path,false,true,new PseudoPrefabManagerStub{levelInfo=binding});
            UnityEngine.SceneManagement.SceneManager.scenes=new[]{scene};return scene;
        }
        public static void RestoreSceneManagerSetup(SceneSetup[] setup){
            State.Step("restore");UnityEngine.SceneManagement.SceneManager.scenes=Array.ConvertAll(setup,delegate(SceneSetup s){return s.scene;});State.restored=true;
        }
    }
}
namespace UnityEditor {
    public class AssetImporter {
        public string assetBundleName,assetBundleVariant="";
        public static AssetImporter GetAtPath(string p){return new AssetImporter{assetBundleName=p=="Assets/LevelSets/test"?"test/info_test":""};}
    }
    public static class AssetDatabase {
        public static LevelInfoSO info;
        public static string infoPath;
        public static string GetAssetPath(UnityEngine.Object o){return ReferenceEquals(o,info)||ReferenceEquals(o,State.oldInfo)?infoPath:"";}
        public static string AssetPathToGUID(string p){return p.EndsWith("unbread_c.asset")?"apple":p.EndsWith("unbread_a.asset")?"single":"";}
        public static string GetImplicitAssetBundleName(string p){throw new Exception("unsafe implicit bundle query");}
        public static bool IsValidFolder(string p){return Directory.Exists(p);}
        public static string CreateFolder(string p,string n){Directory.CreateDirectory(p+"/"+n);State.Step("folder");return "guid";}
        public static T LoadAssetAtPath<T>(string p) where T:UnityEngine.Object{
            State.Step(State.opened?"reloadinfo":"loadinfo");return p==infoPath&&File.Exists(p)?info as T:null;
        }
        public static void SaveAssets(){
            State.Step(State.copied?"saveassets":"autosaveassets");
            if(!State.copied&&State.refreshSet){
                var old=Admin.set;Admin.set=new LevelSetInfoSO{levelInfos=new[]{old.levelInfos[0],new LevelInfoSO()}};
                UnityEngine.Object.DestroyImmediate(old);State.savedSet=Admin.set;State.refreshSet=false;
            }
            if(State.copied)State.saved=true;
        }
        public static void Refresh(){State.Step("refresh");}
    }
    public static class EditorUtility {
        public static void SetDirty(UnityEngine.Object o){}
        public static void CopySerialized(UnityEngine.Object a,UnityEngine.Object b){if(a==null||b==null)throw new Exception("copy uses destroyed asset");((LevelSetInfoSO)b).levelInfos=((LevelSetInfoSO)a).levelInfos;}
    }
    public static class PrefabUtility {public static UnityEngine.Object GetPrefabParent(UnityEngine.GameObject o){return null;}}
    public static class Undo {
        public static void RecordObject(UnityEngine.Object o,string s){}
        public static void RegisterCreatedObjectUndo(UnityEngine.GameObject o,string s){}
        public static T AddComponent<T>(UnityEngine.GameObject go) where T:UnityEngine.Component,new(){var c=new T{gameObject=go};go.components.Add(c);return c;}
        public static void DestroyObjectImmediate(UnityEngine.Component c){c.gameObject.components.Remove(c);}
    }
}
public class LevelCreateDto {public string setName,levelId,levelName,levelNameZH,gameMode;}
public class IngredientEntryDto { }
__DTOS__
static class LayoutEditorSafety {public static string PlayModeWriteBlockReason(){return null;}}
static class LayoutEditorLog {public static void Log(string s){} public static void LogWarning(string s){} }
static class LayoutEditorNativeDependencies {public static void Clean(LevelInfoSO i){} }
static class LayoutEditorAllIngredientsFill {public static void AutoFillIngredientsFromSelectedRecipes(LevelInfoSO i){State.Step("ingredients");}}
static class LayoutEditorCatalogApi {public static void SyncCookingStepsFromSelectedRecipes(LevelInfoSO i){}}
static class LayoutEditorMatchlistMap {public static void EnsureRequiredMatchlists(LevelInfoSO i){}}
static class LayoutEditorLevelModeStore {
    public const int MaxRecipesPerMenu=256,MaxEnemiesPerWave=256,MaxWavesPerPlayer=128,MaxJsonBytes=2097152;
    const int MaxSeconds=86400;
    const string HordeEnemyCatalogRoot="enemies";
    static LevelModeConfigDto saved;
    public static LevelModeConfigDto LoadFromAssets(string p,LevelInfoSO i){
        State.Step("moderead");return new LevelModeConfigDto{gameMode=i.levelType.ToString(),hordeConfigs=new[]{new HordePlayerConfigDto{waves=new[]{new HordeWaveDto{enemyGuids=new[]{"old"},spawnTimes=new[]{0}}}}}};
    }
    static PseudoPrefabSO ResolveEnemy(string g){return g=="apple"||g=="single"?new PseudoPrefabSO():null;}
    public static LevelModeConfigDto Load(string p,LevelInfoSO i){State.Step("bakeread");return saved;}
    public static string Validate(LevelModeConfigDto d){return null;}
    public static string Save(string p,LevelInfoSO i,LevelModeConfigDto d,bool saveScene=false){State.Step("modestore");if(saveScene)throw new Exception("creation must not save unopened scene");saved=d;return State.failure=="store_error"?"injected store error":null;}
__DEFAULTS__
__QUEUE_METHODS__
}
static class LayoutEditorNativeModeValidation {
    public static string ValidateScene(UnityEngine.SceneManagement.Scene s,LevelInfoSO i){
        State.Step(s.data.target?"validate":"autosavevalidate");State.events.Add("validated:"+s.path);
        if(i==null)throw new Exception("validation uses null/destroyed info");
        if(s.data.target&&!ReferenceEquals(i,AssetDatabase.info))throw new Exception("validation uses stale info");
        return !s.data.target&&State.failure=="autosavevalidation_error"&&s.path.EndsWith("second.unity")?"injected native validation error":null;
    }
}
static class LayoutEditorPseudoReload {
    public static void SaveScenePrepared(UnityEngine.SceneManagement.Scene s,bool b){
        if(b)throw new Exception("scene save must be strict");
        // Model strict multi-scene rejection before any global preview teardown.
        if(!s.data.target&&UnityEngine.SceneManagement.SceneManager.sceneCount>1&&State.failure=="autosavescene")State.Step("autosavescene");
        State.Step("globaldeinit");
        State.previewVisible=false;State.Step(s.data.target?"savescene":"autosavescene");
        if(!s.data.target){State.events.Add("saved:"+s.path);s.data.dirty=false;}
    }
    public static void TryRestoreWritePreview(){State.Step("previewrestore");State.Step("globaldeinit");State.previewRestored=State.previewVisible=true;}
}
static class LayoutEditorLayoutMigrations {public static void MarkLevelCreated(string s){State.Step("migration");}}
class LayoutEditorLevelTemplate {
    public LevelInfoSO info;public LevelConfigSetupPerPlayerCountSO[] configs;
    string scene,infoPath;
    public static LayoutEditorLevelTemplate Read(string mode,string data,string scene,string infoPath){
        State.Step("preflight");var c=new LevelConfigSetupPerPlayerCountSO();
        return new LayoutEditorLevelTemplate{scene=scene,infoPath=infoPath,
            info=new LevelInfoSO{levelType=(LevelInfoSO.LevelType)Enum.Parse(typeof(LevelInfoSO.LevelType),mode)},configs=new[]{c,c,c,c}};
    }
    public void Copy(){
        File.WriteAllText(infoPath,"local info");File.WriteAllText(scene,"local scene");State.Step("copy");
        AssetDatabase.infoPath=infoPath;AssetDatabase.info=info.Clone();AssetDatabase.info.config_1p=configs[0];AssetDatabase.info.config_2p=configs[1];
        AssetDatabase.info.config_3p=configs[2];AssetDatabase.info.config_4p=configs[3];State.copied=true;
    }
    public static void NormalizeLabels(string d,string s,string set){State.Step("labels");State.clearedLabels=true;}
    public void RemoveSupersededModeAssets(){State.Step("superseded");}
    public static string[] Cleanup(string[] paths){
        State.cleaned=true;
        if(State.failure=="reload_delete")return new[]{"DeleteAsset 失败，残留："+paths[0]};
        foreach(var p in paths){if(File.Exists(p))File.Delete(p);if(Directory.Exists(p))Directory.Delete(p,true);}return new string[0];
    }
}
static class Admin {
    const string LevelSetsRoot="Assets/LevelSets";
    public static LevelSetInfoSO set;
    static bool IsLowerIdent(string s){return System.Text.RegularExpressions.Regex.IsMatch(s,"^[a-z0-9_]+$");}
    static string AbsPath(string s){return Path.GetFullPath(s);}
    static LevelSetInfoSO FindSetInfo(string s){State.events.Add("findset");return set;}
    static void ReloadPseudo(){State.Step("reload");if(State.failure=="reload_delete")throw new IOException("late failure");}
__METHODS__
}
static class Checks {
    static int count;
    static void Check(bool ok,string m){count++;if(!ok)throw new Exception(m);}
    public static UnityEngine.SceneManagement.Scene Scene(string path,bool dirty,bool target,params PseudoPrefabManagerStub[] managers){
        return new UnityEngine.SceneManagement.Scene{data=new UnityEngine.SceneManagement.SceneData{
            path=path,dirty=dirty,target=target,roots=new List<UnityEngine.GameObject>{new UnityEngine.GameObject{managers=managers}}}};
    }
    static string Create(){return Admin.CreateLevel(new LevelCreateDto{setName="test",levelId="new",gameMode="Horde"});}
    static void Cleanup(){LayoutEditorLevelTemplate.Cleanup(new[]{"Assets/LevelSets/test/scenes/new.unity","Assets/LevelSets/test/data/new"});}
    static void NoOutput(string label){
        Check(!File.Exists("Assets/LevelSets/test/scenes/new.unity")&&!Directory.Exists("Assets/LevelSets/test/data/new"),"no partial output "+label);
    }
    static void Before(string first,string second){
        Check(State.events.IndexOf(first)>=0&&State.events.IndexOf(second)>State.events.IndexOf(first),first+" before "+second);
    }
    static void Reset(){
        State.copied=State.saved=State.opened=State.cleaned=State.restored=State.sourceOpened=State.clearedLabels=false;
        State.previewVisible=true;State.previewRestored=State.refreshSet=false;State.failure=null;State.oldInfo=null;State.savedSet=null;
        State.events.Clear();AssetDatabase.info=null;AssetDatabase.infoPath=null;Admin.set=new LevelSetInfoSO{levelInfos=new[]{new LevelInfoSO()}};
        UnityEngine.SceneManagement.SceneManager.scenes=new[]{Scene("Assets/Existing/first.unity",false,false,new PseudoPrefabManagerStub{levelInfo=Admin.set.levelInfos[0]})};
    }
    static void Main(string[] args){
        Directory.SetCurrentDirectory(args[0]);Directory.CreateDirectory("Assets/LevelSets/test/data");Directory.CreateDirectory("Assets/LevelSets/test/scenes");
        foreach(var mode in new[]{"Campaign","Dynamic","Horde"}){
            Reset();State.failure=null;
            Check(Admin.CreateLevel(new LevelCreateDto{setName="test",levelId="new",gameMode=mode})==null,"create succeeds "+mode);
            Check(Admin.set.levelInfos.Length==2,"registered once");Check(!State.sourceOpened&&State.restored,"opens only target and restores setup");
            Check(AssetDatabase.info.recipes[0]==7,"template recipes retained");
            Check(AssetDatabase.info.roundTimes[0]==15&&AssetDatabase.info.maxOrderCount==8&&AssetDatabase.info.enableRespawnBounds,"native defaults retained");
            Check(AssetDatabase.info.config_1p.plateReturnTime==7,"selected config retained");
            Check(!ReferenceEquals(State.oldInfo,null)&&State.oldInfo==null&&null==State.oldInfo,"OpenScene destroys old handle with Unity null semantics");
            Check(AssetDatabase.info!=null&&!ReferenceEquals(State.oldInfo,AssetDatabase.info),"OpenScene replaces asset instance");
            Check(AssetDatabase.GetAssetPath(State.oldInfo)==AssetDatabase.GetAssetPath(AssetDatabase.info),"reloaded info has same asset path");
            Check(ReferenceEquals(Admin.set.levelInfos[1],AssetDatabase.info),"registers reloaded live instance");
            Before("open","reloadinfo");Before("reloadinfo","validate");
            if(mode=="Horde"){
                Before("validate","bakeread");Before("bakeread","savescene");
                var config=LayoutEditorLevelModeStore.Load(AssetDatabase.infoPath,AssetDatabase.info);
                Check(config.kitchenHealth==200&&config.hordeSuper!=null&&config.hordeConfigs[0].waves[0].enemyGuids[0]=="single","creation applies Horde single-dish opener defaults");
            }
            Check(!State.events.Contains("autosavescene")&&!State.events.Contains("autosavevalidate"),"clean scenes are not saved or validated");
            Check(!State.previewRestored,"successful create does not run failure preview recovery");
            if(mode!="Campaign")Check(State.events.IndexOf("modestore")<State.events.IndexOf("open"),"mode graph finalized before open");
            LayoutEditorLevelTemplate.Cleanup(new[]{"Assets/LevelSets/test/scenes/new.unity","Assets/LevelSets/test/data/new"});
        }
        foreach(var failure in new[]{"preflight","preview","moderead","setup","autosaveassets","backup","folder","copy","modestore","store_error","saveassets","labels","superseded","open","info_missing","info_null","info_destroyed","stub_unbound","stub_destroyed","stub_other","validate","bakeread","savescene","restore","migration","refresh","reload","reload_delete"}){
            Reset();State.failure=failure;
            string error=Admin.CreateLevel(new LevelCreateDto{setName="test",levelId="new",gameMode="Horde"});
            if(failure=="reload_delete"){
                Check(error!=null&&error.Contains("DeleteAsset")&&error.Contains("scenes/new.unity"),"deletion failure added to returned creation error");
                Check(Admin.set.levelInfos.Length==1,"registration restored despite deletion failure");
                State.failure=null;LayoutEditorLevelTemplate.Cleanup(new[]{"Assets/LevelSets/test/scenes/new.unity","Assets/LevelSets/test/data/new"});
            } else {
                Check(error!=null,"failure surfaced "+failure);
                Check(Admin.set.levelInfos.Length==1,"registration restored "+failure);
                Check(!File.Exists("Assets/LevelSets/test/scenes/new.unity")&&!Directory.Exists("Assets/LevelSets/test/data/new"),"no partial output "+failure);
                Check(!State.sourceOpened,"never opens source "+failure);
                if(failure=="restore")Check(error.Contains("恢复原场景失败"),"scene restoration failure reported alongside creation error");
            }
            Check(!State.previewRestored&&!State.events.Contains("previewrestore"),"clean-scene failure does not restore preview "+failure);
            if(!State.events.Contains("savescene"))
                Check(!State.events.Contains("globaldeinit")&&State.previewVisible,"clean/preflight failure leaves global preview untouched "+failure);
            if(failure.StartsWith("info_")||failure.StartsWith("stub_")){
                Check(!State.events.Contains("validate")&&!State.events.Contains("savescene"),"rejects missing asset/bad binding before validation/save "+failure);
                Check(State.restored,"restores scene after binding failure "+failure);
                Check(error.Contains(failure.StartsWith("info_")?"重新读取 LevelInfoSO":"绑定缺失或不一致"),"specific reload/binding error "+failure);
            } else if(failure!="store_error"&&failure!="reload_delete"){
                Check(State.events.Contains(failure)&&error.Contains("injected "+failure),"reaches intended fault without masking "+failure);
            }
        }
        foreach(var failure in new[]{"success","autosavevalidate","autosavevalidation_error","autosavescene","autosaveassets","unnamed","invalid","unloaded","backup","validate","savescene","reload"}){
            Reset();State.failure=failure;
            var first=UnityEngine.SceneManagement.SceneManager.GetSceneAt(0);first.data.dirty=true;
            var second=Scene("Assets/Existing/second.unity",true,false,new PseudoPrefabManagerStub{levelInfo=new LevelInfoSO()});
            var clean=Scene("Assets/Existing/clean.unity",false,false);
            if(failure=="unnamed")second.data.path="";
            if(failure=="invalid")second.data.valid=false;
            if(failure=="unloaded")second.data.loaded=false;
            UnityEngine.SceneManagement.SceneManager.scenes=new[]{first,second,clean};
            var error=Create();
            if(failure=="success"){
                Check(error==null,"dirty scenes auto-save and create succeeds: "+error);
                Before("validated:"+second.path,"saved:"+first.path);
                Before("saved:"+first.path,"saved:"+second.path);
                Before("saved:"+second.path,"autosaveassets");Before("autosaveassets","backup");
                Before("autosaveassets","copy");Before("copy","open");
                Check(!first.isDirty&&!second.isDirty,"both original dirty scenes saved");
                Check(!State.events.Contains("saved:"+clean.path),"clean additive scene not saved");
                Check(Admin.set.levelInfos.Length==2,"dirty-scene create registered once");Cleanup();
            } else {
                Check(error!=null,"autosave/preflight failure surfaced "+failure);
                NoOutput(failure);Check(Admin.set.levelInfos.Length==1,"autosave failure keeps registration "+failure);
                if(failure=="backup"||failure=="validate"||failure=="savescene"||failure=="reload"){
                    Check(error.Contains("injected "+failure)&&State.events.Contains(failure),"late multi-scene failure reached "+failure);
                    Check(!first.isDirty&&!second.isDirty,"late multi-scene failure retains autosaves "+failure);
                    Before("saved:"+second.path,failure);
                } else {
                    Check(!State.events.Contains("folder")&&!State.events.Contains("copy")&&!State.events.Contains("open"),"autosave failure aborts before creation "+failure);
                    if(failure!="autosaveassets")Check(first.isDirty&&second.isDirty,"preflight/save failure keeps unsaved scenes dirty "+failure);
                    if(failure=="autosavescene"){
                        Check(error.Contains("injected autosavescene"),"strict scene-save exception surfaced");
                        Check(!State.events.Contains("saved:"+first.path),"strict rejection occurs before first scene is saved");
                    } else if(failure!="autosaveassets"){
                        Check(!State.events.Contains("autosavescene"),"preflight all dirty scenes before any save "+failure);
                        Check(error.Contains(failure=="autosavevalidation_error"?"injected native validation error":failure=="autosavevalidate"?"injected autosavevalidate":"尚未指定文件路径"),"specific autosave/preflight error "+failure);
                    } else Check(error.Contains("injected autosaveassets")&&!first.isDirty&&!second.isDirty,"asset-save failure follows completed scene saves");
                    if(failure!="autosaveassets")Check(!State.events.Contains("globaldeinit")&&State.previewVisible,"multi-scene preflight/strict rejection leaves global preview untouched "+failure);
                }
            }
            Check(!State.previewRestored&&!State.events.Contains("previewrestore"),"multi-scene outcome never restores global preview "+failure);
            var scenes=UnityEngine.SceneManagement.SceneManager.scenes;
            Check(scenes.Length==3&&ReferenceEquals(scenes[0].data,first.data)&&ReferenceEquals(scenes[1].data,second.data)&&ReferenceEquals(scenes[2].data,clean.data),"original scene setup retained "+failure);
        }
        foreach(var failure in new[]{"success","autosavevalidate","unnamed","autosavescene","autosaveassets","backup","reload"}){
            Reset();State.failure=failure;
            var scene=UnityEngine.SceneManagement.SceneManager.GetSceneAt(0);scene.data.dirty=true;
            if(failure=="unnamed")scene.data.path="";
            var error=Create();
            Check(UnityEngine.SceneManagement.SceneManager.sceneCount==1&&ReferenceEquals(UnityEngine.SceneManagement.SceneManager.GetSceneAt(0).data,scene.data),"single-scene setup retained "+failure);
            if(failure=="success"){
                Check(error==null&&!scene.isDirty&&Admin.set.levelInfos.Length==2,"single dirty scene auto-save and creation succeed");
                Check(!State.previewRestored&&!State.events.Contains("previewrestore"),"completed dirty-scene create skips failure recovery");Cleanup();
            } else {
                Check(error!=null&&error.Contains(failure=="unnamed"?"尚未指定文件路径":"injected "+failure),"single-scene failure surfaced "+failure);
                NoOutput(failure);Check(Admin.set.levelInfos.Length==1,"single-scene registration rolled back "+failure);
                if(failure=="autosavevalidate"||failure=="unnamed"){
                    Check(scene.isDirty&&!State.events.Contains("autosavescene"),"single-scene preflight failure saves nothing "+failure);
                    Check(!State.previewRestored&&!State.events.Contains("previewrestore")&&!State.events.Contains("globaldeinit")&&State.previewVisible,"single-scene preflight leaves global preview untouched "+failure);
                } else {
                    Check(State.previewRestored&&State.previewVisible,"single-scene save/late failure restores preview "+failure);
                    Before("autosavescene","previewrestore");Before(failure,"previewrestore");
                    Check(State.events.FindAll(delegate(string e){return e=="previewrestore";}).Count==1,"single-scene preview restored once "+failure);
                    Check(scene.isDirty==(failure=="autosavescene"),"single-scene dirty state reflects completed autosave "+failure);
                    if(failure!="autosavescene")Before("saved:"+scene.path,failure);
                    else Check(!State.events.Contains("autosaveassets")&&!State.events.Contains("folder"),"single-scene save failure aborts creation");
                }
            }
        }
        foreach(var dirty in new[]{false,true})
        foreach(var failure in new[]{"success","reload"}){
            Reset();State.refreshSet=true;State.failure=failure;
            UnityEngine.SceneManagement.SceneManager.GetSceneAt(0).data.dirty=dirty;
            var oldSet=Admin.set;var error=Create();
            Check(oldSet==null&&!ReferenceEquals(Admin.set,oldSet),"autosave callbacks replace set handle");
            Check(ReferenceEquals(Admin.set,State.savedSet),"uses set re-found after autosave");
            Check(Admin.set.levelInfos.Length==(failure=="success"?3:2),"snapshot preserves post-autosave registration "+failure);
            Check(failure=="success"?error==null:error!=null&&error.Contains("injected reload"),"refreshed-set outcome "+failure);
            if(failure=="success")Cleanup();else{
                NoOutput(failure);Check(State.previewRestored==dirty&&State.events.Contains("previewrestore")==dirty,"refreshed-set rollback restores preview only after dirty-scene save");
            }
        }
        Console.WriteLine("PASS "+count+" production CreateLevel orchestration/failure checks; Unity APIs and store are doubles.");
    }
}
'''


def main():
    source = (ROOT / 'Assets/Editor/LayoutEditor/LayoutEditorLevelAdminApi.cs').read_text(encoding='utf-8-sig')
    methods = '\n'.join(extract(source, name) for name in ('CreateLevel', 'SaveOpenScenesBeforeCreate', 'NormalizeLevelMode'))
    editor = ROOT / 'Assets/Editor/LayoutEditor'
    models = (editor / 'LayoutEditorModels.cs').read_text()
    dtos = models[models.rfind('[Serializable]', 0, models.index('public class LevelModeRecipePhaseDto')):models.rfind('[Serializable]', 0, models.index('public class AudioConfigDto'))]
    store = (editor / 'LayoutEditorLevelModeStore.cs').read_text()
    defaults = extract(store, 'NewLevelDefaults')
    queue_methods = '\n'.join(extract(store, name) for name in (
        'CompileDoorQueues', 'ValidateDoorQueues', 'HasDoorQueues', 'GetQueueEnemyGuids', 'ExpandDoorQueues',
        'ParseJson', 'ParseAuthoringJson', 'ParseUncompiledJson', 'ToJson', 'ToAuthoringJson', 'IsEmptySmartConfigJson', 'FindSuperJsonValue', 'FindJsonValue'))
    with tempfile.TemporaryDirectory(prefix='oc2-create-transaction-') as temp:
        out = Path(temp)
        (out / 'Program.cs').write_text(HARNESS.replace('__METHODS__', methods).replace('__DTOS__', dtos).replace('__DEFAULTS__', defaults).replace('__QUEUE_METHODS__', queue_methods))
        (out / 'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>')
        (out / 'Checks.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
            '<TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo>'
            '<NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup><Compile Include="' + str(editor / 'LayoutEditorHordeSuperBake.cs') + '" /></ItemGroup></Project>')
        subprocess.run(['dotnet', 'run', '--project', str(out / 'Checks.csproj'), '--', temp], cwd=out,
                       env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT='1'), check=True, timeout=120)


if __name__ == '__main__':
    main()
