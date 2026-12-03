#!/usr/bin/env python3
"""Run production C#4 DTO, super-door validation/baking and native comparison with Unity doubles."""
from pathlib import Path
import os
import runpy
import subprocess
import tempfile
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[4]
EDITOR = ROOT / 'Assets/Editor/LayoutEditor'
extract = runpy.run_path(str(ROOT / 'layout-editor/scripts/check-level-create-transaction.py'))['extract']
models = (EDITOR / 'LayoutEditorModels.cs').read_text()
dtos = models[models.rfind('[Serializable]', 0, models.index('public class LevelModeRecipePhaseDto')):models.rfind('[Serializable]', 0, models.index('public class AudioConfigDto'))]
store = (EDITOR / 'LayoutEditorLevelModeStore.cs').read_text()
method_names = ('NewLevelDefaults', 'NativeMatches', 'PlayerConfigs', 'ParseJson', 'ParseAuthoringJson', 'ParseUncompiledJson',
                'ToJson', 'ToAuthoringJson', 'IsEmptySmartConfigJson', 'FindSuperJsonValue', 'FindJsonValue', 'HasDoorQueues', 'CompileDoorQueues',
                'ValidateDoorQueues', 'GetQueueEnemyGuids', 'ExpandDoorQueues', 'ValidateHordeWaveOpeners',
                'Validate', 'ValidId', 'ValidateRecipes', 'FiniteNonnegative', 'SyncSaved', 'LoadModeChangeSidecar')
methods = '\n'.join(extract(store, n) for n in method_names)
methods += '\n' + extract(store, 'Load').replace('LevelModeConfigDto Load(', 'LevelModeConfigDto ReadStoredMode(', 1)
smart_source = (EDITOR / 'LayoutEditorHordeSmartConfig.cs').read_text()
smart_validation = '\n'.join(extract(smart_source, n) for n in ('ValidateSettings', 'ValidTiming', 'ValidId', 'ValidHash'))
save_body = extract(store, 'Save')
assert save_body.index('ValidateHordeWaveOpeners(saved)') < save_body.index('new RecipeDataSnapshot'), 'opener validation must reject before any asset writes'
assert 'ValidateHordeWaveOpeners' not in extract(store, 'Load'), 'historical mode GET must remain readable'

HARNESS = r'''
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using LevelEditorStub;
using UnityEditor;
public class IngredientEntryDto { public string id; }
__DTOS__
namespace UnityEngine {
 public class Object { public string name,path; }
 public class Component:Object {
  public GameObject gameObject;
  public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
  public T[] GetComponents<T>() where T:class {return gameObject.GetComponents<T>();}
 }
 public class Transform:Component {
  public new string name {get{return gameObject.name;}}
  public Transform parent;public List<Transform> children=new List<Transform>();
  public int childCount {get{return children.Count;}}
  public Transform GetChild(int i){return children[i];}
  public void SetParent(Transform p,bool world){if(parent!=null)parent.children.Remove(this);else gameObject.scene.roots.Remove(gameObject);parent=p;p.children.Add(this);}
 }
 public class GameObject:Object {
  public Scene scene;public GameObject prefab;public Transform transform;public List<Component> components=new List<Component>();
  public GameObject(string n){name=n;transform=new Transform{gameObject=this};components.Add(transform);}
  public T GetComponent<T>() where T:class{foreach(var c in components)if(c is T)return c as T;return null;}
  public T[] GetComponents<T>() where T:class{var r=new List<T>();foreach(var c in components)if(c is T)r.Add(c as T);return r.ToArray();}
  public T[] GetComponentsInChildren<T>(bool inactive) where T:class{var r=new List<T>(GetComponents<T>());foreach(var c in transform.children)r.AddRange(c.gameObject.GetComponentsInChildren<T>(inactive));return r.ToArray();}
 }
 public static class JsonUtility {
  static System.Text.Json.JsonSerializerOptions Options=new System.Text.Json.JsonSerializerOptions{IncludeFields=true};
  public static bool MaterializeNull,MaterializeInPlace,ThrowAfterMaterializing;
  public static string ToJson<T>(T v,bool pretty=false){var mode=v as LevelModeConfigDto;if(MaterializeInPlace&&mode!=null){if(mode.hordeSuper==null)mode.hordeSuper=new HordeSuperConfigDto();if(mode.hordeSmartConfig==null)mode.hordeSmartConfig=new HordeSmartConfigDto{players=new HordeSmartPlayerDto[0]};}if(ThrowAfterMaterializing)throw new InvalidOperationException("injected serializer failure");var json=System.Text.Json.JsonSerializer.Serialize(v,Options);return MaterializeNull?json.Replace("\"hordeSuper\":null","\"hordeSuper\":{} ").Replace("\"hordeSmartConfig\":null","\"hordeSmartConfig\":{} "):json;}
  public static T FromJson<T>(string v){var value=System.Text.Json.JsonSerializer.Deserialize<T>(v,Options);if(MaterializeNull){var mode=value as LevelModeConfigDto;if(mode!=null){if(mode.hordeSuper==null)mode.hordeSuper=new HordeSuperConfigDto();if(mode.hordeSmartConfig==null)mode.hordeSmartConfig=new HordeSmartConfigDto();}}return value;}
 }
}
namespace UnityEngine.SceneManagement {
 public class Scene {public string path;public bool isLoaded=true,dirty;public List<GameObject> roots=new List<GameObject>();public bool IsValid(){return path!=null;}public GameObject[] GetRootGameObjects(){return roots.ToArray();}}
 public static class SceneManager {
  public static Dictionary<string,Scene> scenes=new Dictionary<string,Scene>();
  public static Scene GetSceneByPath(string p){Scene s;return scenes.TryGetValue(p,out s)?s:new Scene{isLoaded=false};}
  public static void MoveGameObjectToScene(GameObject go,Scene s){if(go.scene!=null)go.scene.roots.Remove(go);go.scene=s;s.roots.Add(go);}
 }
}
namespace LevelEditorStub {
 public class SpecificPseudoPrefabTag:Component{public string prefabTag;}
 public class PseudoPrefabSO:UnityEngine.Object{public string prefabName,assetPath;}
 public class PseudoPrefabStub:Component{public PseudoPrefabSO pseudoPrefabSO;}
 public class PseudoPrefabServingStationHordeStub:PseudoPrefabStub{}
 public class PseudoPrefabManagerStub:Component{public LevelInfoSO levelInfo;}
 public class LevelInfoSO:UnityEngine.Object{public enum LevelType{Campaign,Dynamic,Horde}public LevelType levelType=LevelType.Horde;public string sceneName;public int minOrderCount=1,maxOrderCount=3;public RecipeListSO[] recipeListSOs;public int[] roundTimes;public LevelConfigSetupPerPlayerCountSO config_1p,config_2p,config_3p,config_4p;}
 public class RecipeListSO:UnityEngine.Object{}
 public class HordeWaveDataSO:UnityEngine.Object{public RecipeListSO recipeListSO=new RecipeListSO();}
 public class HordeLevelConfigSO:UnityEngine.Object{public HordeWaveDataSO[] hordeWaveDataSOs=new[]{new HordeWaveDataSO()};}
 public class LevelConfigSetupPerPlayerCountSO:UnityEngine.Object{public HordeLevelConfigSO hordeLevelConfig=new HordeLevelConfigSO();}
}
namespace UnityEditor {
 public static class AssetDatabase{public static void SaveAssets(){}public static string GetAssetPath(UnityEngine.Object o){return o.path??"";}public static string AssetPathToGUID(string p){return p.EndsWith("unbread_c.asset")?"apple":p.EndsWith("unbread_a.asset")?"single":p.EndsWith("horde_puddin_c.asset")?"pudding":"wrong";}}
 public static class PrefabUtility{public static UnityEngine.Object GetPrefabParent(GameObject g){return g.prefab;}}
 public static class EditorUtility{public static void SetDirty(UnityEngine.Object o){}}
 public static class Undo {
  public static void RegisterCreatedObjectUndo(GameObject o,string s){}public static void RecordObject(UnityEngine.Object o,string s){}
  public static T AddComponent<T>(GameObject g) where T:Component,new(){var c=new T{gameObject=g};g.components.Add(c);return c;}
  public static void DestroyObjectImmediate(Component c){c.gameObject.components.Remove(c);}
 }
}
namespace UnityEditor.SceneManagement {public static class EditorSceneManager{public static void MarkSceneDirty(Scene s){s.dirty=true;}}}
public static class LayoutEditorHordeSmartConfig {
 public const int Version=1;const int MaxSeconds=86400;
__SMART_VALIDATION__
}
public static class LayoutEditorLevelModeStore {
 public const int MaxRecipesPerMenu=256,MaxEnemiesPerWave=256,MaxWavesPerPlayer=128,MaxJsonBytes=2097152,MaxPhases=64;const int MaxSeconds=86400,MaxTotalEntries=32768;const string HordeEnemyCatalogRoot="enemies";
 static readonly string[] EnemyNames=new string[6];
 public static LevelModeConfigDto Native,Saved;
 public static int LoadCalls,SaveCalls;public static string SavedJson;
 static string GetStorePath(string path){return path;}
 static string HordeSidecarPath(string path){return path+".horde";}
 public static LevelModeConfigDto Load(string p,LevelInfoSO i){LoadCalls++;return Saved;}
 public static string Save(string p,LevelInfoSO i,LevelModeConfigDto dto){SaveCalls++;var error=Validate(dto);if(error!=null)return error;SavedJson=ToJson(dto,true);return null;}
 static string ValidateLevelPath(string p,LevelInfoSO i){return null;}
 static string GetMode(LevelInfoSO i){return i.levelType.ToString();}
 static void SyncRecipeData(LevelInfoSO info){}
 sealed class RecipeDataSnapshot:IDisposable{public RecipeDataSnapshot(LevelInfoSO info){}public void Commit(){}public string Rollback(){return null;}public void Dispose(){}}
 public static LevelModeConfigDto LoadFromAssets(string p,LevelInfoSO i){return JsonUtility.FromJson<LevelModeConfigDto>(JsonUtility.ToJson(Native));}
 static PseudoPrefabSO ResolveEnemy(string s){return s=="apple"||s=="single"?new PseudoPrefabSO():null;}
 static object ResolveRecipe(string s){return string.IsNullOrEmpty(s)?null:new object();}
 static bool IsOwned(string p,UnityEngine.Object o,HashSet<UnityEngine.Object> s){return true;}
 public static LevelModeConfigDto Defaults(string p,LevelInfoSO i){return NewLevelDefaults(p,i);}
 public static bool Matches(string p,LevelInfoSO i,LevelModeConfigDto d){return NativeMatches(p,i,d);}
__METHODS__
}
static class Checks {
 static int count;
 static void Check(bool ok,string m){count++;if(!ok)throw new Exception(m);}
 static LevelModeConfigDto Mode(){var m=new LevelModeConfigDto{assetPath="Assets/LevelSets/test/data/a/info.asset",gameMode="Horde",hordeSuper=new HordeSuperConfigDto(),hordeConfigs=new HordePlayerConfigDto[4]};for(int p=0;p<4;p++){m.hordeConfigs[p]=new HordePlayerConfigDto{waves=new[]{new HordeWaveDto{id="w1",enemyGuids=new[]{"a","b","c"},spawnTimes=new[]{10,0,10},recipeGuids=new[]{"r1","r2"}}}};}return m;}
 static HordeSuperDoorRuleDto Rule(string p,int n){return new HordeSuperDoorRuleDto{doorPath=p,firstWave=2,everyNWaves=3,count=n,intervalSeconds=5};}
 static HordeSmartConfigDto Smart(){var s=new HordeSmartConfigDto{waveCount=3,players=new HordeSmartPlayerDto[4]};for(int p=0;p<4;p++)s.players[p]=new HordeSmartPlayerDto{difficulty=new[]{70,80,90,100}[p],waves=new[]{new HordeSmartWaveOverrideDto{waveId="w1",difficultyOffset=-5,authoringHash=new string('a',64),sourceHash=new string('b',64)}}};return s;}
 static void SmartJsonChecks(){
  foreach(var json in new[]{"{\"gameMode\":\"Horde\"}","{\"gameMode\":\"Horde\",\"hordeSmartConfig\":null}"}){
   JsonUtility.MaterializeNull=true;var legacy=LayoutEditorLevelModeStore.ParseJson(json);var serialized=LayoutEditorLevelModeStore.ToJson(legacy);JsonUtility.MaterializeNull=false;
   Check(legacy.hordeSmartConfig==null&&serialized.Contains("\"hordeSmartConfig\":null"),"old/explicit-null smart authoring remains absent despite Unity inline materialization");
  }
  foreach(var raw in new[]{"false","0","[]","\"x\""}){var rejected=false;try{LayoutEditorLevelModeStore.ParseJson("{\"hordeSmartConfig\":"+raw+"}");}catch(InvalidDataException){rejected=true;}Check(rejected,"smart authoring rejects nonobject raw JSON "+raw);}
  var mode=Mode();mode.hordeSmartConfig=Smart();var copy=LayoutEditorLevelModeStore.ParseJson(LayoutEditorLevelModeStore.ToJson(mode));
  Check(copy.hordeSmartConfig.players.Length==4&&copy.hordeSmartConfig.players[2].difficulty==90&&copy.hordeSmartConfig.players[0].waves[0].difficultyOffset==-5,"all player and per-wave smart parameters survive sidecar/archive cloning");
  Check(copy.hordeSmartConfig.players[0].waves[0].authoringHash==new string('a',64)&&copy.hordeSmartConfig.players[0].waves[0].sourceHash==new string('b',64),"smart provenance remains exact across JSON roundtrip");
  Check(copy.hordeConfigs[0].waves[0].spawnAfterIntro==false,"legacy timing remains false without explicit opt-in");
  mode.hordeConfigs[0].waves[0].spawnAfterIntro=true;LevelModeConfigDto compiled;
  Check(LayoutEditorLevelModeStore.CompileDoorQueues(mode,out compiled)!=null&&compiled==null,"post-intro timing cannot be saved without exclusive queues");
  var draft=Mode();draft.hordeConfigs[0].waves[0].doorQueues=new[]{new HordeDoorQueueDto{doorPath="Z",normalCount=1,startTimeSeconds=9},new HordeDoorQueueDto{doorPath="A",normalCount=1,startTimeSeconds=7}};
  draft.hordeConfigs[0].waves[0].enemyGuids=new[]{"stale"};draft.hordeConfigs[0].waves[0].spawnTimes=new[]{77};
  draft.hordeConfigs[1].waves[0].doorQueues=new HordeDoorQueueDto[0];
  var authoringJson=JsonUtility.ToJson(draft);var preserved=LayoutEditorLevelModeStore.ParseAuthoringJson(authoringJson);
  Check(preserved.hordeConfigs[0].waves[0].doorQueues[0].doorPath=="Z"&&preserved.hordeConfigs[0].waves[0].doorQueues[1].doorPath=="A","authoring parse preserves unselected door order");
  Check(preserved.hordeConfigs[0].waves[0].enemyGuids.Length==1&&preserved.hordeConfigs[0].waves[0].enemyGuids[0]=="stale"&&preserved.hordeConfigs[0].waves[0].spawnTimes[0]==77,"authoring parse does not rebuild unrelated stale native arrays");
  Check(preserved.hordeConfigs[1].waves[0].doorQueues!=null&&preserved.hordeConfigs[1].waves[0].doorQueues.Length==0,"authoring parse distinguishes explicit empty queue arrays from null");
  Check(preserved.hordeSmartConfig==null&&preserved.hordeConfigs[2].waves[0].doorQueues==null,"authoring parse still preserves explicit null opt-outs");
  var canonical=LayoutEditorLevelModeStore.ParseJson(authoringJson);
  Check(canonical.hordeConfigs[0].waves[0].doorQueues[0].doorPath=="A"&&canonical.hordeConfigs[0].waves[0].enemyGuids.Length==2&&canonical.hordeConfigs[0].waves[0].enemyGuids[0]=="single"&&canonical.hordeConfigs[0].waves[0].spawnTimes[0]==7,"normal save parse still sorts doors and rebuilds stale native arrays");
  Check(canonical.hordeConfigs[1].waves[0].doorQueues==null,"normal save parse still canonicalizes empty queues to legacy null");
  Check(JsonUtility.ToJson(draft)==authoringJson,"both preview and save parsers leave original authoring DTO untouched");
 }
 static LevelModeConfigDto ValidLegacy(){var mode=Mode();mode.targetHealth=100;mode.kitchenHealth=200;mode.minOrderCount=1;mode.maxOrderCount=3;mode.hordeSuper=null;foreach(var player in mode.hordeConfigs){player.waves[0].enemyGuids=new[]{"single"};player.waves[0].spawnTimes=new[]{0};}return mode;}
 static void InPlaceSerializationChecks(){
  var unsafeMode=ValidLegacy();JsonUtility.MaterializeInPlace=true;var leaked=JsonUtility.ToJson(unsafeMode);JsonUtility.MaterializeInPlace=false;
  Check(unsafeMode.hordeSmartConfig!=null&&unsafeMode.hordeSmartConfig.players.Length==0&&leaked.Contains("\"players\":[]"),"test serializer reproduces Unity mutation of the original null smart reference, not just JSON text");
  var legacy=ValidLegacy();JsonUtility.MaterializeInPlace=true;
  var safe=LayoutEditorLevelModeStore.ToAuthoringJson(legacy);
  Check(safe.Contains("\"hordeSmartConfig\":null")&&safe.Contains("\"hordeSuper\":null"),"authoring serializer uses captured opt-out state even after Unity mutates original inline fields");
  Check(legacy.hordeSmartConfig==null&&legacy.hordeSuper==null,"authoring serializer restores original optional references after in-place mutation");
  var saved=LayoutEditorLevelModeStore.ToJson(legacy,true);
  Check(saved.Contains("\"hordeSmartConfig\":null")&&legacy.hordeSmartConfig==null&&legacy.hordeSuper==null,"canonical mode serializer preserves opt-out JSON and original references");
  JsonUtility.ThrowAfterMaterializing=true;var threw=false;
  try{LayoutEditorLevelModeStore.ToAuthoringJson(legacy);}catch(InvalidOperationException){threw=true;}finally{JsonUtility.ThrowAfterMaterializing=false;}
  Check(threw&&legacy.hordeSmartConfig==null&&legacy.hordeSuper==null,"serializer exception still restores optional source references through finally");
  Check(LayoutEditorLevelModeStore.Validate(legacy,true)==null&&legacy.hordeSmartConfig==null&&legacy.hordeSuper==null,"GET validation byte-limit serialization cannot manufacture smart authoring or super settings");
  LayoutEditorLevelModeStore.Saved=legacy;var info=new LevelInfoSO{path=legacy.assetPath};
  Check(LayoutEditorLevelModeStore.SyncSaved(legacy.assetPath,info)==null,"legacy GET then validation then SyncSaved remains saveable");
  Check(LayoutEditorLevelModeStore.SavedJson.Contains("\"hordeSmartConfig\":null")&&legacy.hordeSmartConfig==null&&legacy.hordeSuper==null,"syncing a legacy DTO does not persist a serializer-created default profile");
  legacy.hordeSmartConfig=Smart();var originalProfile=legacy.hordeSmartConfig;var originalRecords=originalProfile.players[0].waves;
  var full=LayoutEditorLevelModeStore.ToAuthoringJson(legacy);
  Check(ReferenceEquals(legacy.hordeSmartConfig,originalProfile)&&ReferenceEquals(originalProfile.players[0].waves,originalRecords)&&full.Contains(new string('a',64))&&full.Contains(new string('b',64)),"valid profile objects and provenance hashes survive protected serialization unchanged");
  var clone=LayoutEditorLevelModeStore.ParseAuthoringJson(full);
  Check(clone.hordeSmartConfig.players[2].difficulty==90&&clone.hordeSmartConfig.players[0].waves[0].authoringHash==new string('a',64),"full profile with fingerprints roundtrips under in-place serialization behavior");
  JsonUtility.MaterializeInPlace=false;
  const string shell="{\"version\":1,\"waveCount\":9,\"firstSpawnDelaySeconds\":5,\"staggerMinSeconds\":2,\"staggerMaxSeconds\":5,\"players\":[]}";
  foreach(var profile in new[]{"{}",shell,shell.Replace(",\"players\":[]",""),shell.Replace("\"players\":[]","\"players\":null")})foreach(var parseAuthoring in new[]{false,true}){var text="{\"gameMode\":\"Horde\",\"hordeSmartConfig\":"+profile+"}";var repaired=parseAuthoring?LayoutEditorLevelModeStore.ParseAuthoringJson(text):LayoutEditorLevelModeStore.ParseJson(text);Check(repaired.hordeSmartConfig==null,"empty object or all five exact default scalar values with absent/null/empty players normalize to legacy absence");}
  foreach(var profile in new[]{"{\"players\":[]}","{\"version\":1}",shell.Replace("\"staggerMaxSeconds\":5,",""),shell.Replace("\"version\":1","\"version\":2"),shell.Replace("\"waveCount\":9","\"waveCount\":3"),shell.Replace("\"firstSpawnDelaySeconds\":5","\"firstSpawnDelaySeconds\":6"),shell.Replace("\"staggerMinSeconds\":2","\"staggerMinSeconds\":1"),shell.Replace("\"players\":[]","\"players\":[null]"),shell.Replace("}",",\"unknownFutureField\":true}"),shell.Replace("\"waveCount\"","\"wave Count\"")}){
   var retained=LayoutEditorLevelModeStore.ParseAuthoringJson("{\"gameMode\":\"Horde\",\"hordeSmartConfig\":"+profile+"}");
   Check(retained.hordeSmartConfig!=null,"partial, future-version, invalid or nondefault authoring is never silently swallowed: "+profile);
  }
 }
 static GameObject Root(Scene s,string n){var g=new GameObject(n);SceneManager.MoveGameObjectToScene(g,s);return g;}
 static Scene Scene(LevelInfoSO info,string suffix){var s=new Scene{path="Assets/LevelSets/test/scenes/"+suffix+".unity"};SceneManager.scenes[s.path]=s;Undo.AddComponent<PseudoPrefabManagerStub>(Root(s,"Manager")).levelInfo=info;return s;}
 static void OpeningChecks(){
  var mode=Mode();var wave=mode.hordeConfigs[0].waves[0];
  wave.enemyGuids=new[]{"apple","a"};wave.spawnTimes=new[]{10,0};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)!=null,"native list first can win after UI intro or a slow frame");
  wave.enemyGuids=new[]{"a","apple"};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)!=null,"later prefix-time minimum can open the wave");
  wave.spawnTimes=new[]{0,0};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"equal-time second event cannot precede list first");
  wave.enemyGuids=new[]{"pudding","a"};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)!=null,"pudding native two-dish enemy also rejected");
  wave.enemyGuids=new[]{"a","apple"};wave.spawnTimes=new[]{0,10};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"later two-dish enemies allowed");
  mode.hordeConfigs[3].waves[0].enemyGuids=new[]{"apple"};mode.hordeConfigs[3].waves[0].spawnTimes=new[]{0};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode).StartsWith("4P 第 1 波"),"all player variants checked with actionable label");
  mode.hordeConfigs[3].waves[0].enemyGuids=new[]{"a"};
  wave.enemyGuids=new[]{"apple","apple"};wave.spawnTimes=new[]{0,0};
  var rule=new HordeSuperDoorRuleDto{doorPath="Doors/S",firstWave=1,everyNWaves=1,count=2,intervalSeconds=0};
  mode.hordeConfigs[0].superDoorRules=new[]{rule};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"default five-dish replacements use actual tier rather than original GUID");
  mode.hordeSuper.recipeCount=2;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode).Contains("超级首怪"),"two-dish super replacement rejected with specific guidance");
  mode.hordeSuper.recipeCount=5;wave.superEnemyCount=-1;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)!=null,"disabled periodic rule restores original native double opener");
  wave.superEnemyCount=0;rule.count=1;wave.spawnTimes=new[]{10,0};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)!=null,"unreserved earlier native event remains possible opener");
  rule.count=2;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"second replacement blocked by first same-door monster despite earlier timestamp");
  mode.hordeConfigs[0].superDoorRules=null;
  wave.doorQueues=new[]{new HordeDoorQueueDto{doorPath="Doors/A",level2Count=1,startTimeSeconds=0},
   new HordeDoorQueueDto{doorPath="Doors/B",normalCount=1,startTimeSeconds=0}};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)!=null,"ordinal first tied door cannot open with level two");
  wave.doorQueues[0].startTimeSeconds=1;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)!=null,"ordinal first door with later start can win after UI intro");
  wave.doorQueues[0].doorPath="Doors/Z";
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"ordinal later door with later start cannot be wave opener");
  wave.doorQueues[0].startTimeSeconds=0;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"ordinal later equal-time door cannot precede first door");
  wave.doorQueues[0].startTimeSeconds=0;wave.doorQueues[1].startTimeSeconds=2;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)!=null,"ordinal later prefix-time low can open before earlier path is due");
  wave.doorQueues[0].doorPath="Doors/A";wave.doorQueues[1].startTimeSeconds=0;
  wave.doorQueues[0].startTimeSeconds=0;wave.doorQueues[0].normalCount=1;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"same-time normal then level two on same door uses predecessor ordering");
  wave.doorQueues[0].normalCount=0;wave.doorQueues[0].level2Count=0;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"empty earlier door row ignored");
  wave.doorQueues[0].superCount=1;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"five-dish super-only opener accepted");
  mode.hordeSuper.recipeCount=2;
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode).Contains("超级首怪"),"configured two-dish super-only earliest door rejected");
  mode.gameMode="Dynamic";
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"dynamic unchanged");
 }
 static void Main(){
  SmartJsonChecks();
  InPlaceSerializationChecks();
  OpeningChecks();
  var m=Mode();var settings=m.hordeSuper;
  var legacy=LayoutEditorLevelModeStore.ParseJson("{\"gameMode\":\"Horde\",\"phases\":[{\"id\":\"hordeSuper\"}]}");
  Check(legacy.hordeSuper==null,"missing field remains opt-out");
  legacy=LayoutEditorLevelModeStore.ParseJson("{\"gameMode\":\"Horde\",\"hordeSuper\":null}");
  Check(legacy.hordeSuper==null,"explicit null remains opt-out");
  JsonUtility.MaterializeNull=true;var legacyJson=LayoutEditorLevelModeStore.ToJson(legacy);JsonUtility.MaterializeNull=false;
  Check(legacyJson.Contains("\"hordeSuper\":null"),"serialization overrides Unity inline null materialization");
  Check(LayoutEditorLevelModeStore.ParseJson(legacyJson).hordeSuper==null,"null survives save/reload");
  Check(LayoutEditorLevelModeStore.ParseJson(LayoutEditorLevelModeStore.ToJson(m)).hordeSuper.targetHealth==300,"explicit super object survives");
  Check(LayoutEditorLevelModeStore.ParseJson("{\"gameMode\":\"hordeSuper\",\"hordeSuper\":{\"targetHealth\":400}}").hordeSuper.targetHealth==400,"field-name text in scalar cannot hide opt-in");
  foreach(var raw in new[]{"false","0","[]","\"x\""}){var rejected=false;try{LayoutEditorLevelModeStore.ParseJson("{\"hordeSuper\":"+raw+"}");}catch(InvalidDataException){rejected=true;}Check(rejected,"reject nonobject settings");}
  Check(settings.targetHealth==300&&settings.repairCost==450&&settings.recipeCount==5&&settings.scale==2&&settings.targetDamage==90&&settings.kitchenDamage==14,"DTO defaults");
  Check(LayoutEditorHordeSuperBake.ValidateConfig(m)==null,"unbound enhancement valid");
  var rule=Rule("Doors/B",2);var wave=m.hordeConfigs[0].waves[0];
  Check(LayoutEditorHordeSuperBake.ReplacementCount(rule,wave,1)==0,"before first wave");
  Check(LayoutEditorHordeSuperBake.ReplacementCount(rule,wave,2)==2,"first wave");
  Check(LayoutEditorHordeSuperBake.ReplacementCount(rule,wave,5)==2,"periodic hit");
  Check(LayoutEditorHordeSuperBake.ReplacementCount(rule,wave,4)==0,"periodic miss");
  wave.superEnemyCount=-1;Check(LayoutEditorHordeSuperBake.ReplacementCount(rule,wave,2)==0,"disable");
  wave.superEnemyCount=3;Check(LayoutEditorHordeSuperBake.ReplacementCount(rule,wave,1)==3,"override non-periodic");
  m.hordeConfigs[0].superDoorRules=new[]{rule,Rule("Doors/A",2)};
  Check(LayoutEditorHordeSuperBake.ValidateConfig(m)!=null,"override per door rejects insufficient events");
  wave.superEnemyCount=1;Check(LayoutEditorHordeSuperBake.ValidateConfig(m)==null,"each door consumes one");
  var original=JsonUtility.ToJson(m);var tag=LayoutEditorHordeSuperBake.BuildTag(m);
  var decoded=JsonUtility.FromJson<LevelModeConfigDto>(Uri.UnescapeDataString(tag.Substring(LayoutEditorHordeSuperBake.TagPrefix.Length)));
  Check(decoded.hordeConfigs[0].superDoorRules[0].doorPath=="Doors/A","ordinal rules");
  Check(JsonUtility.ToJson(m)==original,"tag builder leaves input untouched");
  Check(string.Join(",",decoded.hordeConfigs[0].waves[0].enemyGuids)=="a,b,c"&&string.Join(",",decoded.hordeConfigs[0].waves[0].spawnTimes)=="10,0,10","list/count/times unchanged");
  foreach(var path in new[]{"/a","a/","a//b","a/../b","a\\b","a/ b","a/\nb"}){rule.doorPath=path;Check(LayoutEditorHordeSuperBake.ValidateConfig(m)!=null,"reject malformed "+path);}
  rule.doorPath="Doors/A";Check(LayoutEditorHordeSuperBake.ValidateConfig(m)!=null,"duplicate binding");rule.doorPath="Doors/B";
  rule.everyNWaves=0;Check(LayoutEditorHordeSuperBake.ValidateConfig(m)!=null,"zero period");rule.everyNWaves=3;
  settings.scale=float.NaN;Check(LayoutEditorHordeSuperBake.ValidateConfig(m)!=null,"NaN scale");settings.scale=2;
  settings.targetDamage=float.PositiveInfinity;Check(LayoutEditorHordeSuperBake.ValidateConfig(m)!=null,"infinite damage");settings.targetDamage=90;
  m.hordeSuper=null;Check(LayoutEditorHordeSuperBake.ValidateConfig(m)==null,"null preserves legacy schedule");m.hordeSuper=settings;
  LayoutEditorLevelModeStore.Native=Mode();var info=new LevelInfoSO{path=m.assetPath,sceneName="a",config_1p=new LevelConfigSetupPerPlayerCountSO(),config_2p=new LevelConfigSetupPerPlayerCountSO(),config_3p=new LevelConfigSetupPerPlayerCountSO(),config_4p=new LevelConfigSetupPerPlayerCountSO()};
  var defaults=LayoutEditorLevelModeStore.Defaults(info.path,info);
  Check(defaults.kitchenHealth==200&&defaults.hordeSuper!=null,"new defaults castle + explicit super");
  foreach(var p in defaults.hordeConfigs){Check(string.Join(",",p.waves[0].enemyGuids)=="single,single,apple","all potential native openers single-dish and remaining events apple");Check(string.Join(",",p.waves[0].spawnTimes)=="10,0,10","default timing retained");}
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(defaults)==null,"new Horde defaults pass save-time opener rule");
  Check(LayoutEditorLevelModeStore.Native.kitchenHealth==0&&LayoutEditorLevelModeStore.Native.hordeConfigs[0].waves[0].enemyGuids[0]=="a","old native not migrated");
  Check(LayoutEditorLevelModeStore.Matches(info.path,info,m),"super fields do not rebuild native graph");
  wave.enemyGuids[0]="changed";Check(!LayoutEditorLevelModeStore.Matches(info.path,info,m),"native changes rebuild graph");wave.enemyGuids[0]="a";
  LayoutEditorLevelModeStore.Saved=JsonUtility.FromJson<LevelModeConfigDto>(JsonUtility.ToJson(m));
  Check(LayoutEditorHordeSuperBake.ValidateForSave(info.path,info,m)==null,"unchanged closed-scene binding export preflight");
  rule.count=4;Check(LayoutEditorHordeSuperBake.ValidateForSave(info.path,info,m)!=null,"changed closed binding denied");rule.count=2;
  m.hordeConfigs[0].superDoorRules=null;var a=Scene(info,"a");var otherInfo=new LevelInfoSO{path="Assets/LevelSets/test/data/b/info.asset",sceneName="b"};var b=Scene(otherInfo,"b");
  Check(LayoutEditorHordeSuperBake.BakeScene(a,info,m)==null,"bake without rules");
  Check(a.roots.Count==2&&b.roots.Count==1&&!b.dirty,"helper scoped to target scene");
  var helpers=a.roots[1].GetComponentsInChildren<SpecificPseudoPrefabTag>(true);
  Check(helpers.Length==1&&helpers[0].prefabTag.StartsWith("HordeSuper|"),"real existing tag carrier");
  a.dirty=false;Check(LayoutEditorHordeSuperBake.BakeScene(a,info,m)==null&&!a.dirty,"idempotent bake");
  Check(LayoutEditorHordeSuperBake.BakeScene(b,info,m)!=null,"wrong scene rejected");
  LayoutEditorLevelModeStore.Saved=JsonUtility.FromJson<LevelModeConfigDto>(JsonUtility.ToJson(m));
  var originalScenePath=a.path;a.path=originalScenePath.ToLowerInvariant().Replace('/','\\');
  Check(LayoutEditorHordeSuperBake.BakeSavedScene(a)==null,"export accepts equivalent Unity path casing and separators");a.path=originalScenePath;
  var invalid=LayoutEditorHordeSuperBake.BakeSavedScene(new Scene{isLoaded=false});
  Check(invalid!=null,"unloaded export scene rejected");
  Check(LayoutEditorHordeSuperBake.BakeSavedScene(new Scene{path="Assets/LevelSets/test/scenes/empty.unity"})!=null,"export still rejects missing Manager");
  var duplicateManager=Undo.AddComponent<PseudoPrefabManagerStub>(Root(a,"Duplicate Manager"));duplicateManager.levelInfo=info;
  Check(LayoutEditorHordeSuperBake.BakeSavedScene(a)!=null,"export still rejects duplicate Manager");a.roots.Remove(duplicateManager.gameObject);
  var manager=a.roots[0].GetComponent<PseudoPrefabManagerStub>();manager.levelInfo=otherInfo;
  var mismatch=LayoutEditorHordeSuperBake.BakeSavedScene(a);
  Check(mismatch!=null&&mismatch.Contains(a.path)&&mismatch.Contains(b.path),"real Horde mismatch reports actual and expected paths");
  foreach(var unrelated in new[]{LevelInfoSO.LevelType.Campaign,LevelInfoSO.LevelType.Dynamic}){
   otherInfo.levelType=unrelated;var loads=LayoutEditorLevelModeStore.LoadCalls;
   var own=Undo.AddComponent<SpecificPseudoPrefabTag>(Root(a,"stale super helper"));own.prefabTag="HordeSuper|stale";
   var foreign=Undo.AddComponent<SpecificPseudoPrefabTag>(own.gameObject);foreign.prefabTag="OtherFeature|keep";a.dirty=false;
   Check(LayoutEditorHordeSuperBake.BakeSavedScene(a)==null&&LayoutEditorLevelModeStore.LoadCalls==loads,"unrelated mode does not load Horde config or enforce Horde path");
   Check(own.gameObject.GetComponents<SpecificPseudoPrefabTag>().Length==1&&own.gameObject.GetComponent<SpecificPseudoPrefabTag>()==foreign&&a.dirty,"export cleans only own super carrier in passed scene");
   a.dirty=false;Check(LayoutEditorHordeSuperBake.BakeSavedScene(a)==null&&!a.dirty&&!b.dirty,"unrelated export cleanup is idempotent and scene scoped");
  }
  otherInfo.levelType=LevelInfoSO.LevelType.Horde;manager.levelInfo=info;
  Check(LayoutEditorHordeSuperBake.BakeSavedScene(a)==null,"Horde export restores configured carrier");
  helpers=a.roots[1].GetComponentsInChildren<SpecificPseudoPrefabTag>(true);
  var door=Root(a,"Service_Window_Super");Check(LayoutEditorHordeSuperBake.IsSuperDoor(door),"name marker");
  var renamed=Root(a,"Custom name");Undo.AddComponent<PseudoPrefabStub>(renamed).pseudoPrefabSO=new PseudoPrefabSO{prefabName="Service_Window_Super"};Check(LayoutEditorHordeSuperBake.IsSuperDoor(renamed),"SO marker");
  var instance=Root(a,"renamed wrapper");instance.prefab=new GameObject("Service_Window_Super");Check(LayoutEditorHordeSuperBake.IsSuperDoor(instance),"prefab wrapper marker");
  m.hordeConfigs[0].superDoorRules=new[]{Rule("Service_Window_Super",1)};
  Check(LayoutEditorHordeSuperBake.ValidateScene(a,info,m)==null,"target binding valid");
  Root(a,"Service_Window_Super");Check(LayoutEditorHordeSuperBake.ValidateScene(a,info,m)!=null,"duplicate root path rejected");a.roots.RemoveAt(a.roots.Count-1);
  rule=m.hordeConfigs[0].superDoorRules[0];rule.doorPath="Manager";Check(LayoutEditorHordeSuperBake.ValidateScene(a,info,m)!=null,"ordinary target rejected");
  rule.doorPath="missing";Check(LayoutEditorHordeSuperBake.ValidateScene(a,info,m)!=null,"stale binding rejected");
  m.hordeConfigs[0].superDoorRules=null;m.hordeSuper=null;Check(LayoutEditorHordeSuperBake.BakeScene(a,info,m)==null&&helpers[0].gameObject.GetComponents<SpecificPseudoPrefabTag>().Length==0,"disable removes carrier");
  var legacyTag=Undo.AddComponent<SpecificPseudoPrefabTag>(Root(a,"old helper"));legacyTag.prefabTag="HordeSuper|old";
  var foreignTag=Undo.AddComponent<SpecificPseudoPrefabTag>(Root(a,"other helper"));foreignTag.prefabTag="OtherFeature|keep";
  Check(LayoutEditorHordeSuperBake.BakeScene(a,info,m)==null&&legacyTag.gameObject.GetComponents<SpecificPseudoPrefabTag>().Length==0&&foreignTag.gameObject.GetComponents<SpecificPseudoPrefabTag>().Length==1,"null cleans only own stale carrier");
  m.gameMode="Campaign";Check(LayoutEditorHordeSuperBake.BakeScene(a,info,m)==null,"mode-exit cleanup supports Campaign DTO");
  m=Mode();m.hordeConfigs[0].waves[0].superEnemyCount=257;Check(LayoutEditorHordeSuperBake.ValidateConfig(m)!=null,"unbound wave override upper limit");
  m.hordeConfigs[0].waves[0].superEnemyCount=-2;Check(LayoutEditorHordeSuperBake.ValidateConfig(m)!=null,"unbound wave override lower limit");
  m=Mode();m.hordeConfigs[0].waves[0].id=new string('x',65000)+"\ud83d\ude00中文";
  var longTag=LayoutEditorHordeSuperBake.BuildTag(m);
  var round=JsonUtility.FromJson<LevelModeConfigDto>(Uri.UnescapeDataString(longTag.Substring(11)));
  Check(round.hordeConfigs[0].waves[0].id==m.hordeConfigs[0].waves[0].id,"large JSON escaping lossless");
  CheckDoorQueues(info,a);
  Console.WriteLine("PASS "+count+" production C#4 checks (Unity scene/asset persistence doubled)");
 }
 static HordeDoorQueueDto Queue(string path,int normal,int level2,int super,int start,int interval){return new HordeDoorQueueDto{doorPath=path,normalCount=normal,level2Count=level2,superCount=super,startTimeSeconds=start,intervalSeconds=interval};}
 static void CheckStoredQueueFormat(){
  var mode=ValidLegacy();mode.hordeSuper=new HordeSuperConfigDto();
  var wave=mode.hordeConfigs[0].waves[0];wave.doorQueues=new[]{Queue("A",2,1,0,2,3)};
  wave.enemyGuids=new[]{"apple","apple","apple"};wave.spawnTimes=new[]{2,5,8};
  var path=System.IO.Path.GetTempFileName();var info=new LevelInfoSO{path=path};
  try{
   var old=LayoutEditorLevelModeStore.ToJson(mode);
   File.WriteAllText(path,old);
   var read=LayoutEditorLevelModeStore.ReadStoredMode(path,info);
   Check(string.Join(",",read.hordeConfigs[0].waves[0].enemyGuids)=="apple,apple,apple"&&File.ReadAllText(path)==old,"GET preserves legacy all-apple mirror without writes");
   var tag=LayoutEditorHordeSuperBake.BuildTag(read);
   var baked=LayoutEditorLevelModeStore.ParseAuthoringJson(Uri.UnescapeDataString(tag.Substring(LayoutEditorHordeSuperBake.TagPrefix.Length)));
   Check(string.Join(",",baked.hordeConfigs[0].waves[0].enemyGuids)=="apple,apple,apple","bake preserves legacy mirror to match the existing native graph");
   var restored=LayoutEditorLevelModeStore.LoadModeChangeSidecar(path,info,"Horde");
   Check(string.Join(",",restored.hordeConfigs[0].waves[0].enemyGuids)=="single,single,apple"&&File.ReadAllText(path)==old,"mode conversion prepares canonical data after validating readable legacy arrays");
   var canonical=LayoutEditorLevelModeStore.ParseJson(old);
   File.WriteAllText(path,LayoutEditorLevelModeStore.ToJson(canonical));
   read=LayoutEditorLevelModeStore.ReadStoredMode(path,info);
   Check(string.Join(",",read.hordeConfigs[0].waves[0].enemyGuids)=="single,single,apple","GET preserves canonical tier mirror");
   wave.enemyGuids[0]="single";File.WriteAllText(path,LayoutEditorLevelModeStore.ToJson(mode));
   var rejected=false;try{LayoutEditorLevelModeStore.ReadStoredMode(path,info);}catch(InvalidDataException){rejected=true;}
   Check(rejected,"GET rejects half-migrated mirror without recompiling it");
  }finally{File.Delete(path);}
 }
 static void CheckDoorQueues(LevelInfoSO info,Scene scene){
  var source=Mode();var wave=source.hordeConfigs[0].waves[0];
  wave.doorQueues=new[]{Queue("Z",0,1,1,5,7),Queue("A",2,1,0,10,3)};
  var before=LayoutEditorLevelModeStore.ToJson(source);LevelModeConfigDto compiled;
  Check(LayoutEditorLevelModeStore.ValidateDoorQueues(source)!=null,"strict validation rejects stale native arrays");
  Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)==null,"queue compiler accepts valid exclusive queues");
  Check(LayoutEditorLevelModeStore.ToJson(source)==before,"compile does not mutate source");
  var native=compiled.hordeConfigs[0].waves[0];
  Check(native.doorQueues[0].doorPath=="A"&&native.doorQueues[1].doorPath=="Z","queue doors compile ordinally");
  Check(string.Join(",",native.enemyGuids)=="single,single,apple,apple,apple","canonical tier prefabs and exact event count");
  Check(string.Join(",",native.spawnTimes)=="10,13,16,5,12","per-door index spans normal/level2/super and retains door ordering");
  Check(native.doorQueues[0].normalCount==2&&native.doorQueues[0].level2Count==1&&native.doorQueues[1].superCount==1,"tier metadata retained");
  Check(LayoutEditorHordeSuperBake.ValidateConfig(compiled)==null,"canonical arrays validate");
  Check(compiled.hordeConfigs[1].waves[0].enemyGuids[0]=="a","unconfigured player unchanged");
  native.spawnTimes[0]++;Check(LayoutEditorLevelModeStore.ValidateDoorQueues(compiled)!=null,"strict times match required");native.spawnTimes[0]--;
  native.enemyGuids[0]="notApple";Check(LayoutEditorLevelModeStore.ValidateDoorQueues(compiled)!=null,"strict enemy match required");native.enemyGuids[0]="single";
  CheckStoredQueueFormat();
  source.hordeConfigs[0].superDoorRules=new[]{new HordeSuperDoorRuleDto{doorPath="missing",count=9999}};
  Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)==null&&LayoutEditorHordeSuperBake.ValidateConfig(compiled)==null,"queue-only player ignores periodic rules");
  Check(LayoutEditorHordeSuperBake.ReplacementCount(Rule("missing",99),compiled.hordeConfigs[0].waves[0],2)==0,"exclusive wave consumes no periodic replacements");
  source.hordeConfigs[0].waves=new[]{wave,new HordeWaveDto{id="legacy",enemyGuids=new[]{"a"},spawnTimes=new[]{0},recipeGuids=new[]{"r"}}};
  Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)==null&&LayoutEditorHordeSuperBake.ValidateConfig(compiled)!=null,"periodic rules still validated for other waves");
  source.hordeConfigs[0].superDoorRules=new[]{new HordeSuperDoorRuleDto{doorPath="missing",firstWave=2,everyNWaves=1,count=2}};
  Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)==null&&LayoutEditorHordeSuperBake.ValidateConfig(compiled)!=null,"nonqueue wave still rejects periodic event shortage");
  source.hordeConfigs[0].waves=new[]{wave};
  wave.superEnemyCount=1;Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null&&compiled==null,"queue override conflict rejected");wave.superEnemyCount=-1;
  Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"queue disable conflict rejected");wave.superEnemyCount=0;
  source.hordeSuper=null;Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"queue requires runtime opt-in");source.hordeSuper=new HordeSuperConfigDto();
  source.gameMode="Dynamic";Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"queue Horde mode only");source.gameMode="Horde";
  wave.doorQueues=new[]{Queue("Door4",1,1,0,0,3),Queue("Door2",1,1,0,0,3),Queue("Super",0,0,1,5,2),Queue("Door1",1,1,0,0,3),Queue("Door3",1,1,0,0,3)};
  Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)==null&&compiled.hordeConfigs[0].waves[0].enemyGuids.Length==9,"four ordinary doors plus one super door compile");
  Check(string.Join(",",compiled.hordeConfigs[0].waves[0].spawnTimes)=="0,3,0,3,0,3,0,3,5","five-door canonical event order matches frontend contract");
  wave.doorQueues=new[]{Queue("A",0,0,0,0,0)};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"zero total rejected");
  var invalidBefore=LayoutEditorLevelModeStore.ToJson(source);LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled);
  Check(invalidBefore==LayoutEditorLevelModeStore.ToJson(source)&&compiled==null,"failed compile leaves caller untouched");
  wave.doorQueues=new HordeDoorQueueDto[]{null};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"null row rejected");
  wave.doorQueues=new[]{Queue("A//B",1,0,0,0,0)};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"malformed queue path rejected");
  wave.doorQueues=new[]{Queue("A",1,0,0,0,0),Queue("A",1,0,0,0,0)};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"duplicate queue door rejected");
  wave.doorQueues=new[]{Queue("A",256,1,0,0,0)};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"over 256 total rejected");
  wave.doorQueues=new[]{Queue("A",int.MaxValue,int.MaxValue,0,0,0)};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"count overflow rejected before addition");
  wave.doorQueues=new[]{Queue("A",-1,2,0,0,0)};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"negative tier rejected");
  wave.doorQueues=new[]{Queue("A",2,0,0,86400,1)};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"last time over cap rejected");
  wave.doorQueues[0].startTimeSeconds=-1;Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"negative start rejected");
  wave.doorQueues[0].startTimeSeconds=0;wave.doorQueues[0].intervalSeconds=86401;Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)!=null,"interval over cap rejected");
  wave.doorQueues=new[]{Queue("A",256,0,0,86400,0),Queue("Zero",0,0,0,86400,86400)};
  Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)==null&&compiled.hordeConfigs[0].waves[0].enemyGuids.Length==256,"256 boundary and zero row accepted");
  wave.doorQueues=new[]{Queue("A",2,0,0,0,86400)};Check(LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled)==null,"last time exactly cap accepted");
  wave.doorQueues=null;var legacyJson=LayoutEditorLevelModeStore.ToJson(source);
  Check(LayoutEditorLevelModeStore.ParseJson(legacyJson).hordeConfigs[0].waves[0].doorQueues==null,"null optional roundtrip");
  wave.doorQueues=new HordeDoorQueueDto[0];var emptyJson=LayoutEditorLevelModeStore.ToJson(source);
  Check(emptyJson==legacyJson,"empty optional normalized like null");
  Check(LayoutEditorLevelModeStore.ParseJson(legacyJson.Replace("\"doorQueues\":null","\"doorQueues\":[]")).hordeConfigs[0].waves[0].doorQueues==null,"Unity materialized empty array parsed as absent");
  foreach(var raw in new[]{"false","0","{}","\"x\""}){var rejected=false;try{LayoutEditorLevelModeStore.ParseJson("{\"doorQueues\":"+raw+"}");}catch(InvalidDataException){rejected=true;}Check(rejected,"nonarray queue JSON rejected");}
  wave.doorQueues=new[]{Queue("A",1,1,0,1,2)};
  var canonical=LayoutEditorLevelModeStore.ParseJson(LayoutEditorLevelModeStore.ToJson(source));
  Check(string.Join(",",canonical.hordeConfigs[0].waves[0].spawnTimes)=="1,3","ParseJson compiles queue arrays");
  var payload=LayoutEditorLevelModeStore.ParseJson(Uri.UnescapeDataString(LayoutEditorHordeSuperBake.BuildTag(canonical).Substring(11)));
  Check(payload.hordeConfigs[0].waves[0].doorQueues[0].level2Count==1,"carrier retains queues");
  var cloneJson=LayoutEditorLevelModeStore.ToJson(canonical,true);
  Check(LayoutEditorLevelModeStore.ToJson(LayoutEditorLevelModeStore.ParseJson(cloneJson),true)==cloneJson,"sidecar/archive parse-serialize preserves full queues");
  LayoutEditorLevelModeStore.Native=LayoutEditorLevelModeStore.ParseJson(LayoutEditorLevelModeStore.ToJson(canonical));
  LayoutEditorLevelModeStore.Native.hordeConfigs[0].waves[0].doorQueues=null;
  Check(LayoutEditorLevelModeStore.Matches(info.path,info,canonical),"NativeMatches ignores queue metadata");
  LayoutEditorLevelModeStore.Native.hordeConfigs[0].waves[0].enemyGuids[0]="apple";
  Check(!LayoutEditorLevelModeStore.Matches(info.path,info,canonical),"Save detects a legacy native graph that requires tier migration");
  LayoutEditorLevelModeStore.Native.hordeConfigs[0].waves[0].enemyGuids[0]="single";
  canonical.hordeSmartConfig=Smart();canonical.hordeConfigs[0].waves[0].spawnAfterIntro=true;
  var authoredBefore=LayoutEditorLevelModeStore.ToJson(canonical);
  Check(LayoutEditorLevelModeStore.Matches(info.path,info,canonical),"only smart parameters and timing semantics do not require native SO graph rebuilding");
  Check(LayoutEditorLevelModeStore.ToJson(canonical)==authoredBefore,"native comparison leaves smart authoring object and timing opt-in untouched");
  var smartPayload=LayoutEditorLevelModeStore.ParseJson(Uri.UnescapeDataString(LayoutEditorHordeSuperBake.BuildTag(canonical).Substring(11)));
  Check(smartPayload.hordeSmartConfig==null&&smartPayload.hordeConfigs[0].waves[0].spawnAfterIntro,"baked runtime carrier strips authoring parameters but retains explicit runtime time mode");
  Check(LayoutEditorLevelModeStore.ToJson(canonical)==authoredBefore,"carrier stripping happens on a clone rather than deleting saved authoring metadata");
  canonical.hordeConfigs[0].waves[0].doorQueues[0].startTimeSeconds=2;
  Check(!LayoutEditorLevelModeStore.Matches(info.path,info,canonical),"NativeMatches compares newly compiled times");
  var ordinary=Root(scene,"OrdinaryHordeDoor");Undo.AddComponent<PseudoPrefabServingStationHordeStub>(ordinary);
  var super=Root(scene,"QueueSuper");Undo.AddComponent<PseudoPrefabServingStationHordeStub>(super);Undo.AddComponent<SpecificPseudoPrefabTag>(super).prefabTag="HordeSuperDoor|";
  wave.doorQueues=new[]{Queue("OrdinaryHordeDoor",1,1,0,0,1),Queue("QueueSuper",0,0,1,0,1)};
  LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled);
  Check(LayoutEditorHordeSuperBake.ValidateScene(scene,info,compiled)==null,"ordinary and super real Horde doors supported");
  compiled.hordeConfigs[0].waves[0].doorQueues[0].superCount=1;
  LayoutEditorLevelModeStore.CompileDoorQueues(compiled,out canonical);
  Check(LayoutEditorHordeSuperBake.ValidateScene(scene,info,canonical)!=null,"super count on ordinary door rejected");
  wave.doorQueues=new[]{Queue("Custom name",1,0,0,0,0)};LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled);
  Check(LayoutEditorHordeSuperBake.ValidateScene(scene,info,compiled)!=null,"marker-only non-Horde object rejected for queue");
  wave.doorQueues=new[]{Queue("OrdinaryHordeDoor",1,0,0,0,0)};LayoutEditorLevelModeStore.CompileDoorQueues(source,out compiled);
  var scenePath=scene.path;SceneManager.scenes.Remove(scenePath);
  LayoutEditorLevelModeStore.Saved=LayoutEditorLevelModeStore.ParseJson(LayoutEditorLevelModeStore.ToJson(compiled));
  Check(LayoutEditorHordeSuperBake.ValidateForSave(info.path,info,compiled)==null,"unchanged closed queue binding saved");
  compiled.hordeConfigs[0].waves[0].doorQueues[0].intervalSeconds=5;
  Check(LayoutEditorHordeSuperBake.ValidateForSave(info.path,info,compiled)==null,"closed queue timing edit retains binding");
  compiled.hordeConfigs[0].waves[0].doorQueues[0].superCount=1;LayoutEditorLevelModeStore.CompileDoorQueues(compiled,out canonical);
  Check(LayoutEditorHordeSuperBake.ValidateForSave(info.path,info,canonical)!=null,"closed queue super promotion requires live door check");
  compiled.hordeConfigs[0].waves[0].doorQueues[0].doorPath="new door";
  Check(LayoutEditorHordeSuperBake.ValidateForSave(info.path,info,compiled)!=null,"closed queue rebind rejected");
  compiled.hordeConfigs[0].waves[0].doorQueues=null;
  Check(LayoutEditorHordeSuperBake.ValidateForSave(info.path,info,compiled)!=null,"closed queue binding deletion rejected");
  SceneManager.scenes[scenePath]=scene;
 }
}
'''

with tempfile.TemporaryDirectory(prefix='horde-super-') as folder:
    out = Path(folder)
    (out / 'Program.cs').write_text(HARNESS.replace('__DTOS__', dtos).replace('__METHODS__', methods).replace('__SMART_VALIDATION__', smart_validation))
    (out / 'Checks.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup><Compile Include="' + str(EDITOR / 'LayoutEditorHordeSuperBake.cs') + '" /></ItemGroup></Project>')
    (out / 'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>')
    subprocess.run(['dotnet', 'run', '--project', str(out / 'Checks.csproj')], cwd=out, check=True, timeout=120,
                   env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT='1'))

# Check the new production baker against the actual Unity 2017 APIs/net35 profile;
# this deliberately does not rebuild the game host or the full backend.
unity = Path('/Applications/Unity/Hub/Editor/2017.4.8f1/Unity.app/Contents/Managed')
if not unity.is_dir():
    unity = ROOT / 'layout-editor/offline-check/bin/standalone'
engine = unity / 'UnityEngine' if (unity / 'UnityEngine').is_dir() else unity
refs = sorted(engine.glob('UnityEngine*.dll')) + [unity / 'UnityEditor.dll']
refs += [ROOT / 'Library/ScriptAssemblies/LevelEditorStub.dll']
frameworks = sorted((Path.home() / '.nuget/packages').glob('microsoft.netframework.referenceassemblies.net35/*/build/.NETFramework/v3.5'))
assert frameworks and all(p.is_file() for p in refs), 'Unity 2017/net35 references required'
with tempfile.TemporaryDirectory(prefix='horde-super-unity-') as folder:
    out = Path(folder)
    queue_methods = '\n'.join(extract(store, name) for name in method_names if name not in ('NewLevelDefaults', 'NativeMatches', 'PlayerConfigs', 'Validate', 'ValidId', 'ValidateRecipes', 'FiniteNonnegative', 'SyncSaved', 'LoadModeChangeSidecar'))
    (out / 'StoreDeclaration.cs').write_text('using System;using System.IO;using System.Text;using System.Collections.Generic;'
        'using UnityEditor;using UnityEngine;using LevelEditorStub;public static class LayoutEditorLevelModeStore {'
        'public const int MaxRecipesPerMenu=256,MaxEnemiesPerWave=256,MaxWavesPerPlayer=128,MaxJsonBytes=2097152;'
        'private const int MaxSeconds=86400;private const string HordeEnemyCatalogRoot="enemies";'
        'public static LevelModeConfigDto Load(string path,LevelInfoSO info){return null;}'
        'private static PseudoPrefabSO ResolveEnemy(string guid){return null;}' + queue_methods + '}')
    sources = [EDITOR / 'LayoutEditorModels.cs', EDITOR / 'LayoutEditorHordeSuperBake.cs', out / 'StoreDeclaration.cs']
    (out / 'Checks.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
        '<TargetFramework>net35</TargetFramework><LangVersion>4</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems>'
        '<AutomaticallyUseReferenceAssemblyPackages>false</AutomaticallyUseReferenceAssemblyPackages><FrameworkPathOverride>'
        + escape(str(frameworks[-1])) + '</FrameworkPathOverride><GenerateAssemblyInfo>false</GenerateAssemblyInfo>'
        '<NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup>'
        + ''.join('<Compile Include="' + escape(str(p)) + '" />' for p in sources)
        + ''.join('<Reference Include="' + escape(str(p)) + '" />' for p in refs)
        + '</ItemGroup></Project>')
    (out / 'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>')
    subprocess.run(['dotnet', 'build', str(out / 'Checks.csproj'), '--nologo', '-v:q'], cwd=out, check=True, timeout=120)
    print('PASS production models + baker + queue compiler/JSON: C#4/net35, real Unity 2017 APIs; asset loading doubled')
