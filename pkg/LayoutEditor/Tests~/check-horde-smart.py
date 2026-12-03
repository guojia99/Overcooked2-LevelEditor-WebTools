#!/usr/bin/env python3
"""Exercise the production smart generator without scene/asset writes, then compile C#4/net35."""
from pathlib import Path
import os
import runpy
import subprocess
import tempfile
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[4]
EDITOR = ROOT / 'Assets/Editor/LayoutEditor'
source = EDITOR / 'LayoutEditorHordeSmartConfig.cs'
extract = runpy.run_path(str(ROOT / 'layout-editor/scripts/check-level-create-transaction.py'))['extract']
store = (EDITOR / 'LayoutEditorLevelModeStore.cs').read_text()
opener_validation = '\n'.join(extract(store, name) for name in ('HasDoorQueues', 'GetQueueEnemyGuids', 'ValidateHordeWaveOpeners'))
replacement_count = extract((EDITOR / 'LayoutEditorHordeSuperBake.cs').read_text(), 'ReplacementCount')
models = (EDITOR / 'LayoutEditorModels.cs').read_text()
dtos = models[models.rfind('[Serializable]', 0, models.index('public class LevelModeRecipePhaseDto')):models.rfind('[Serializable]', 0, models.index('public class AudioConfigDto'))]

DOUBLES = r'''
using System;using System.IO;using System.Collections.Generic;using System.Text.Json;using UnityEditor;
public class IngredientEntryDto {public string id,guid;}
public class RecipeEntryDto {public string guid,id,cookingStep;public string[] ingredients;public int ingredientCount,cookingStepCount;public bool intermediate;}
public class RecipeCatalogDto {public RecipeEntryDto[] recipes;}
namespace UnityEngine {
 public class Object {public string name;}
 public class Component:Object {public GameObject gameObject;public Transform transform; public T GetComponent<T>() where T:class{return gameObject==null?null:gameObject.GetComponent<T>();}}
 public class GameObject:Object {
  public bool activeInHierarchy=true;public Transform transform;public List<Component> components=new List<Component>();
  public GameObject(){} public GameObject(string n){name=n;transform=new Transform();transform.name=n;transform.gameObject=this;transform.transform=transform;components.Add(transform);}
  public T GetComponent<T>() where T:class {foreach(var c in components)if(c is T)return c as T;return null;}
  public T[] GetComponents<T>() where T:class {var list=new List<T>();foreach(var c in components)if(c is T)list.Add(c as T);return list.ToArray();}
  public T[] GetComponentsInChildren<T>(bool b) where T:class{return GetComponents<T>();}
 }
 public class Transform:Component {public Transform parent;public Vector3 position;}
 public struct Vector3 {public float x,y,z;}
 public static class JsonUtility {
  static JsonSerializerOptions options=new JsonSerializerOptions{IncludeFields=true};
  public static bool MaterializeNull;
  public static int MaterializedModes;
  public static int PreviewWrapperSerializations;
  static void MaterializeMode(LevelModeConfigDto mode){if(mode==null)return;MaterializedModes++;if(mode.hordeSuper==null)mode.hordeSuper=new HordeSuperConfigDto();if(mode.hordeSmartConfig==null)mode.hordeSmartConfig=new HordeSmartConfigDto{players=new HordeSmartPlayerDto[0]};}
  public static string ToJson<T>(T v,bool pretty=false){if(MaterializeNull){MaterializeMode(v as LevelModeConfigDto);var response=v as HordeSmartPreviewResponseDto;if(response!=null){PreviewWrapperSerializations++;MaterializeMode(response.config);}}return JsonSerializer.Serialize(v,options);}
  public static T FromJson<T>(string s){var value=JsonSerializer.Deserialize<T>(s,options);if(MaterializeNull){var mode=value as LevelModeConfigDto;if(mode!=null){if(mode.hordeSuper==null)mode.hordeSuper=new HordeSuperConfigDto();if(mode.hordeSmartConfig==null)mode.hordeSmartConfig=new HordeSmartConfigDto{players=new HordeSmartPlayerDto[0]};}}return value;}
 }
}
namespace UnityEngine.SceneManagement {
 public struct Scene {public string path;public bool isLoaded,isDirty;public UnityEngine.GameObject[] roots; public bool IsValid(){return path!=null;} public UnityEngine.GameObject[] GetRootGameObjects(){return roots??new UnityEngine.GameObject[0];}}
 public static class SceneManager {public static Scene Active;public static Scene GetSceneByPath(string p){return Active.path==p?Active:new Scene();} public static Scene GetActiveScene(){return Active;}}
}
namespace UnityEditor {public static class AssetDatabase {
 public static LevelEditorStub.LevelInfoSO LoadedInfo;public static string InfoPath;
 public static Dictionary<string,object> Assets=new Dictionary<string,object>();
 public static T LoadAssetAtPath<T>(string s) where T:class {if(typeof(T)==typeof(LevelEditorStub.LevelInfoSO)&&s==InfoPath)return LoadedInfo as T;object v;return Assets.TryGetValue(s,out v)?v as T:null;}
 public static string AssetPathToGUID(string s){return s.EndsWith("unbread_c.asset")?"665f525a4078ed6419ad063d67556adc":s.EndsWith("unbread_a.asset")?"c9d50a79716f8c84f990d6c36c8ca5cf":null;}
 public static string GUIDToAssetPath(string guid){if(guid==AssetPathToGUID("unbread_c.asset"))return "enemies/unbread_c.asset";if(guid==AssetPathToGUID("unbread_a.asset"))return "enemies/unbread_a.asset";return "";}
}}
namespace LevelEditorStub {
 public class LevelInfoSO {public enum LevelType{Horde,Campaign}public LevelType levelType;public string sceneName;}
 public class PseudoPrefabSO {public string prefabName;}
 public class PseudoPrefabStub:UnityEngine.Component {public PseudoPrefabSO pseudoPrefabSO;}
 public class PseudoPrefabServingStationHordeStub:PseudoPrefabStub{}
 public class PseudoPrefabCookingUtensilStub:PseudoPrefabStub{public int capacity;}
 public class SpecificPseudoPrefabTag:UnityEngine.Component{public string prefabTag;}
}
public static class LayoutEditorLevelModeStore {
 public const string HordeEnemyCatalogRoot="enemies";public const int MaxJsonBytes=2097152;
 // Adapter models the Store contract; the separate Store harness tests its production scanner.
 public static string ToAuthoringJson(LevelModeConfigDto c,bool pretty=false){var smart=c.hordeSmartConfig;var super=c.hordeSuper;try{UnityEngine.JsonUtility.ToJson(c,pretty);}finally{c.hordeSmartConfig=smart;c.hordeSuper=super;}return JsonSerializer.Serialize(c,new JsonSerializerOptions{IncludeFields=true});}
 public static LevelModeConfigDto ParseAuthoringJson(string json){var result=UnityEngine.JsonUtility.FromJson<LevelModeConfigDto>(json);using(var document=JsonDocument.Parse(json)){JsonElement field;if(!document.RootElement.TryGetProperty("hordeSmartConfig",out field)||field.ValueKind==JsonValueKind.Null)result.hordeSmartConfig=null;if(!document.RootElement.TryGetProperty("hordeSuper",out field)||field.ValueKind==JsonValueKind.Null)result.hordeSuper=null;}return result;}
 public static string ToJson(LevelModeConfigDto c){return ToAuthoringJson(c);}
 static LevelEditorStub.PseudoPrefabSO ResolveEnemy(string guid){return AssetDatabase.LoadAssetAtPath<LevelEditorStub.PseudoPrefabSO>(AssetDatabase.GUIDToAssetPath(guid));}
__OPENER_VALIDATION__
}
public static class LayoutEditorHordeSuperBake {
__REPLACEMENT_COUNT__
 public static string ScenePath(string path,LevelEditorStub.LevelInfoSO info){return path;}
 public static bool IsSuperDoor(UnityEngine.GameObject go){return false;}
 public static bool ValidDoorPath(string s){if(string.IsNullOrEmpty(s)||s.Length>2048||s.IndexOf('\\')>=0)return false;foreach(var p in s.Split('/')){if(p.Length==0||p=="."||p==".."||p.Trim()!=p)return false;foreach(var c in p)if(char.IsControl(c))return false;}return true;}
}
public static class LayoutEditorCatalogApi {public static RecipeCatalogDto Catalog=new RecipeCatalogDto{recipes=new RecipeEntryDto[0]};public static RecipeCatalogDto ScanRecipes(string s){return Catalog;}}
'''

TESTS = r'''
public static class Program {
 static int checks;const string Apple="665f525a4078ed6419ad063d67556adc",Normal="c9d50a79716f8c84f990d6c36c8ca5cf",R="11111111111111111111111111111111",S="22222222222222222222222222222222";
 static void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
 static void Reject(Action run,string why){bool failed=false;try{run();}catch(ArgumentException){failed=true;}catch(InvalidOperationException){failed=true;}Check(failed,why);}
 static string Json<T>(T value){return UnityEngine.JsonUtility.ToJson(value);}
 static T Clone<T>(T value){return UnityEngine.JsonUtility.FromJson<T>(Json(value));}
 static RecipeEntryDto[] Recipes(){return new[]{new RecipeEntryDto{guid=R,ingredientCount=1},new RecipeEntryDto{guid=S,ingredientCount=4,cookingStepCount=2}};}
 static HordeSmartDoorDto[] Doors(int count,bool super){var a=new HordeSmartDoorDto[count];for(int d=0;d<count;d++)a[d]=new HordeSmartDoorDto{doorPath="Doors/"+d.ToString("D3"),isSuper=super&&d==count-1};return a;}
 static LevelModeConfigDto Mode(){var m=new LevelModeConfigDto{gameMode="Horde",assetPath="Assets/LevelSets/test/data/test/LevelInfo.asset",hordeConfigs=new HordePlayerConfigDto[4]};for(int p=0;p<4;p++)m.hordeConfigs[p]=new HordePlayerConfigDto{targetRepairCostMax=100,waves=new[]{new HordeWaveDto{id="original",intervalSeconds=5,recipeGuids=new[]{R,R,S},enemyGuids=new[]{Apple},spawnTimes=new[]{0}}}};return m;}
 static HordeSmartPreviewRequestDto Request(){return new HordeSmartPreviewRequestDto{config=Mode(),settings=LayoutEditorHordeSmartConfig.Defaults(),recipeGuids=new[]{R,R,S},scope="all"};}
 static HordeSmartPreviewResponseDto Generate(HordeSmartPreviewRequestDto r,HordeSmartDoorDto[] doors){return LayoutEditorHordeSmartConfig.Generate(r,doors,Recipes(),Normal,Apple);}
 static void CheckOpeners(HordeWaveDto wave,int superRecipes){
  var mode=new LevelModeConfigDto{gameMode="Horde",hordeSuper=new HordeSuperConfigDto{recipeCount=superRecipes},hordeConfigs=new[]{new HordePlayerConfigDto{waves=new[]{wave}}}};
  Check(LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(mode)==null,"generated wave passes production Store opener validation");
 }
 static void DoorOrderAndSuperRecipes(){
  foreach(int doorCount in new[]{1,2,5,255,256})foreach(int superRecipes in new[]{2,5}){
   var allDoors=new int[doorCount];
   for(int d=0;d<doorCount;d++)allDoors[d]=d;
   var placements=new[]{new[]{0},new[]{doorCount/2},new[]{doorCount-1},new[]{0,doorCount-1},
    new[]{2%doorCount},new[]{0,2%doorCount},new[]{2%doorCount,doorCount-1},allDoors};
   foreach(var superIndices in placements){
    var doors=Doors(doorCount,false);
    foreach(int index in superIndices)doors[index].isSuper=true;
    // Caller order must not change ordinal-prefix opening semantics.
    Array.Reverse(doors);
    var before=Json(doors);
    var r=Request();
    r.config.hordeSuper=new HordeSuperConfigDto{recipeCount=superRecipes};
    var onlySuperOpens=false;
    if(doorCount==256&&superRecipes==2){
     for(int w=2;w<9;w+=3){
      var allSuperDoorsOpen=true;
      foreach(int index in superIndices)if(index!=0&&index!=w)allSuperDoorsOpen=false;
      onlySuperOpens|=allSuperDoorsOpen;
     }
    }
    if(onlySuperOpens){
     Reject(delegate{Generate(r,doors);},"256 active doors plus a required two-dish super opener genuinely exceed the event cap");
     continue;
    }
    var result=Generate(r,doors);
    Check(Json(doors)==before,"reverse-order door input is unchanged");
    foreach(var player in result.config.hordeConfigs)for(int w=0;w<player.waves.Length;w++){
     var wave=player.waves[w];
     var total=0;
     var supers=0;
     var level2=0;
     foreach(var queue in wave.doorQueues){
      var n=queue.normalCount+queue.level2Count+queue.superCount;
      Check(n>0,"all reordered/multiple-super doors participate");
      total+=n;
      supers+=queue.superCount;
      level2+=queue.level2Count;
     }
     Check(total==wave.enemyGuids.Length&&total<=256,"opener-safe allocation respects the canonical event cap");
     if(w>=1)Check(level2>0,"capacity fallback retains level-2 progression");
     if((w+1)%3==0)Check(supers>0,"capacity fallback retains every-third-wave super");
     CheckOpeners(wave,superRecipes);
     if(doorCount==256&&superRecipes==5&&superIndices.Length==1&&superIndices[0]==0&&(w+1)%3==0){
      Check(wave.doorQueues[0].superCount>0&&wave.doorQueues[0].normalCount==0&&wave.doorQueues[0].level2Count==0,
       "five-dish super can directly open ordinal-first door within 256 events");
     }
    }
   }
  }
 }
 static void Matrix(){
  foreach(int count in new[]{3,6,9})foreach(int d in new[]{0,25,50,70,85,100})foreach(int doorCount in new[]{1,5,256})foreach(bool super in new[]{false,true}){
   var r=Request();r.settings.waveCount=count;foreach(var p in r.settings.players)p.difficulty=d;
   var before=Json(r);var doors=Doors(doorCount,super);var doorBefore=Json(doors);var result=Generate(r,doors);
   Check(Json(r)==before,"generation must not mutate request");Check(Json(doors)==doorBefore,"generation must not sort caller doors");
   Check(result.config.hordeSuper!=null,"queue runtime explicitly enabled on candidate");Check(result.config.hordeSmartConfig!=null,"candidate carries authoring config");
   Check(result.sourceHash.Length==64,"compact source SHA256");
   Check(result.sourceHash==Generate(r,doors).sourceHash,"source deterministic");
   for(int p=0;p<4;p++){
    Check(result.config.hordeConfigs[p].waves.Length==count,"requested wave count");int last=0,lastMonsters=0,lastRest=int.MaxValue;
    for(int w=0;w<count;w++){
     var wave=result.config.hordeConfigs[p].waves[w];Check(wave.spawnAfterIntro,"new origin explicit");Check(wave.doorQueues.Length==doorCount,"all doors each wave");
     var times=new List<int>();int monsters=0,dishes=0,index=0,normal=0,level2=0,supers=0,activeDoors=0;
     foreach(var q in wave.doorQueues){int n=q.normalCount+q.level2Count+q.superCount;Check(n>=0,"queue counts are nonnegative");Check(q.superCount==0||super&&q.doorPath==doors[doorCount-1].doorPath,"only real super doors");if(n>0)activeDoors++;normal+=q.normalCount;level2+=q.level2Count;supers+=q.superCount;times.Add(q.startTimeSeconds);monsters+=n;dishes+=q.normalCount+2*q.level2Count+5*q.superCount;for(int k=0;k<n;k++){Check(wave.spawnTimes[index]==q.startTimeSeconds+k*q.intervalSeconds,"canonical time arrays");Check(wave.enemyGuids[index++]==(k<q.normalCount?Normal:Apple),"canonical tier arrays");}}
     times.Sort();Check(times[0]==5,"first delay five after intro");for(int t=1;t<times.Count;t++)Check(times[t]-times[t-1]>=2&&times[t]-times[t-1]<=5,"stable head gaps within range");
     Check(monsters>=doorCount&&monsters<=256,"every door receives a monster within the wave cap");Check(activeDoors==doorCount,"all enabled doors participate every wave");
     foreach(var q in wave.doorQueues)Check(q.normalCount+q.level2Count+q.superCount>=1,"no enabled door queue is empty");
     if(doorCount<256){Check(dishes>last,"generated dish difficulty strictly increases each wave");Check(monsters>lastMonsters,"generated monster count strictly increases each wave");}
     else Check(monsters>=lastMonsters,"event-cap fallback keeps monster count nondecreasing");
     if(w>=1)Check(level2>0,"second-stage waves mix in level-2 enemies");
     if(super&&(w+1)%3==0)Check(supers>0,"every third wave includes a super enemy");
     if(!super)Check(supers==0,"no super enemy without a super door");
     if(count==9&&w==8&&d==100)Check(normal>0&&level2>0,"high-difficulty ninth wave keeps normal and level-2 enemies");
     CheckOpeners(wave,5);
     var minRest=new[]{10,8,6,5}[p];var maxRest=new[]{25,22,20,18}[p];
     Check(wave.intervalSeconds>=minRest&&wave.intervalSeconds<=maxRest,"player-specific wave-rest bounds");
     Check(wave.intervalSeconds<=lastRest,"default wave-rest schedule never grows");
     last=dishes;lastMonsters=monsters;lastRest=wave.intervalSeconds;
     var stat=result.stats[p*count+w];Check(stat.totalDeliveries==dishes&&stat.totalCount==monsters,"stats exact actual workload");Check(!stat.manualAdjusted&&!stat.sourceChanged,"new records match generated fields");
     Check(stat.difficulty==Math.Min(100,d+w*5),"wave difficulty rises with the wave index");
     Check(wave.recipeGuids.Length==3&&wave.recipeGuids[0]==R&&wave.recipeGuids[1]==R,"menu duplicate weight preserved");
    }
   }
  }
 }
 static void Scopes(){
  var initial=Generate(Request(),Doors(5,true));var r=new HordeSmartPreviewRequestDto{config=initial.config,settings=Clone(initial.config.hordeSmartConfig),scope="wave",playerIndex=1,waveId="wave_3"};
  var record=r.settings.players[1].waves[2];record.difficultyOffset=20;record.overrideTiming=true;record.firstSpawnDelaySeconds=11;record.staggerMinSeconds=4;record.staggerMaxSeconds=4;
  var old=Json(r.config);var result=Generate(r,Doors(5,true));Check(Json(r.config)==old,"local request untouched");
  for(int p=0;p<4;p++)for(int w=0;w<9;w++)if(p!=1||w!=2)Check(Json(initial.config.hordeConfigs[p].waves[w])==Json(result.config.hordeConfigs[p].waves[w]),"single wave leaves every other wave exactly alone");
  for(int p=0;p<4;p++)if(p!=1)Check(Json(initial.config.hordeSmartConfig.players[p])==Json(result.config.hordeSmartConfig.players[p]),"other player metadata untouched");
  Check(result.config.hordeConfigs[1].waves[2].id=="wave_3","local stable id");Check(result.stats[11].firstSpawnSeconds==11,"per-wave timing override");
  var playerRequest=new HordeSmartPreviewRequestDto{config=result.config,settings=Clone(result.config.hordeSmartConfig),scope="player",playerIndex=2};playerRequest.settings.players[2].difficulty=100;
  var playerResult=Generate(playerRequest,Doors(5,true));for(int p=0;p<4;p++)if(p!=2){Check(Json(playerResult.config.hordeConfigs[p])==Json(playerRequest.config.hordeConfigs[p]),"one player leaves other waves alone");Check(Json(playerResult.config.hordeSmartConfig.players[p])==Json(playerRequest.config.hordeSmartConfig.players[p]),"one player leaves other metadata alone");}
  var wave=playerResult.config.hordeConfigs[0].waves[0];var hash=LayoutEditorHordeSmartConfig.WaveHash(wave);Array.Reverse(wave.doorQueues);Check(LayoutEditorHordeSmartConfig.WaveHash(wave)==hash,"queue ordinal normalization");wave.spawnTimes[0]++;Check(LayoutEditorHordeSmartConfig.WaveHash(wave)==hash,"derived arrays excluded");wave.doorQueues[0].normalCount++;Check(LayoutEditorHordeSmartConfig.WaveHash(wave)!=hash,"real hand edit marked");wave.doorQueues[0].normalCount--;Check(LayoutEditorHordeSmartConfig.WaveHash(wave)==hash,"undo hand edit clears mark");
  var oldWave=Clone(wave);for(int i=0;i<oldWave.enemyGuids.Length;i++)oldWave.enemyGuids[i]=Apple;Check(LayoutEditorHordeSmartConfig.WaveHash(oldWave)==hash,"legacy all-apple mirrors retain the same smart authoring hash");
  var inspect=new HordeSmartPreviewRequestDto{config=playerResult.config,settings=Clone(playerResult.config.hordeSmartConfig),scope="wave",playerIndex=3,waveId="wave_2"};
  playerResult.config.hordeConfigs[0].waves[0].intervalSeconds++;var inspected=Generate(inspect,Doors(5,true));Check(inspected.stats[0].manualAdjusted,"untouched hand edits recognized without snapshot");
  var source=r.settings.players[1].waves[2].sourceHash;var same=Generate(r,Doors(5,true));r.expectedSourceHash=same.sourceHash;Check(Generate(r,Doors(5,true)).sourceHash==same.sourceHash,"same context accepted");Reject(delegate{Generate(r,Doors(6,true));},"changed context rejected on apply");
  r.config.hordeConfigs[0].waves[0].recipeGuids=new[]{S};Reject(delegate{Generate(r,Doors(5,true));},"non-target menu change invalidates whole returned candidate");r.config.hordeConfigs[0].waves[0].recipeGuids=new[]{R,R,S};
  r.expectedSourceHash=null;var kitchen=new HordeSmartKitchenDto{coreItemCount=1,cookerCount=1,fingerprint="a"};var kitchenBefore=LayoutEditorHordeSmartConfig.Generate(r,Doors(5,true),Recipes(),Normal,Apple,kitchen);r.expectedSourceHash=kitchenBefore.sourceHash;kitchen.fingerprint="b";Reject(delegate{LayoutEditorHordeSmartConfig.Generate(r,Doors(5,true),Recipes(),Normal,Apple,kitchen);},"kitchen change invalidates local preview whole-candidate ticket");
  r.expectedSourceHash=null;r.settings.waveCount=6;Reject(delegate{Generate(r,Doors(5,true));},"common changes need all scope");
  r.scope="all";var rebuilt=Generate(r,Doors(5,true));Check(rebuilt.config.hordeConfigs[0].waves.Length==6,"whole rebuild new wave count");foreach(var p in rebuilt.config.hordeSmartConfig.players)foreach(var x in p.waves)Check(x.difficultyOffset==0&&!x.overrideTiming,"count change resets per-wave overrides");
  var legacy=Clone(initial.config);legacy.hordeConfigs[0].superDoorRules=new[]{new HordeSuperDoorRuleDto{doorPath="Doors/004",firstWave=1,everyNWaves=1,count=1,intervalSeconds=0}};
  legacy.hordeConfigs[0].waves[1].doorQueues=null;legacy.hordeConfigs[0].waves[1].enemyGuids=new[]{Apple,Apple};legacy.hordeConfigs[0].waves[1].spawnTimes=new[]{0,1};
  var legacyRequest=new HordeSmartPreviewRequestDto{config=legacy,settings=Clone(legacy.hordeSmartConfig),scope="wave",playerIndex=0,waveId="wave_3"};
  var legacyResult=Generate(legacyRequest,Doors(5,true));Check(legacyResult.stats[2].totalDeliveries>7,"single-wave progression counts legacy double-dish and periodic-super enemies");
 }
 static void CostsAndBounds(){
  var defaults=LayoutEditorHordeSmartConfig.Defaults();for(int p=0;p<4;p++)Check(defaults.players[p].difficulty==new[]{70,80,90,100}[p],"new smart profile defaults scale 1P–4P difficulty");
  foreach(int recipes in new[]{1,2,5,7,20,256}){var r=Request();r.config.hordeSuper=new HordeSuperConfigDto{recipeCount=recipes};var result=Generate(r,Doors(5,true));foreach(var s in result.stats)Check(s.totalDeliveries==s.normalCount+2*s.level2Count+recipes*s.superCount,"actual super recipes cost");foreach(var player in result.config.hordeConfigs)foreach(var wave in player.waves)CheckOpeners(wave,recipes);}
  var easy=Request();var hard=Request();foreach(var p in easy.settings.players)p.difficulty=0;foreach(var p in hard.settings.players)p.difficulty=100;var e=Generate(easy,Doors(5,true));var h=Generate(hard,Doors(5,true));for(int i=0;i<e.stats.Length;i++){Check(h.stats[i].totalDeliveries>=e.stats[i].totalDeliveries,"higher difficulty never less total dishes");Check(h.stats[i].minSpawnIntervalSeconds<=e.stats[i].minSpawnIntervalSeconds,"higher difficulty faster");}
  var varied=Request();for(int p=0;p<4;p++){var records=new HordeSmartWaveOverrideDto[9];for(int w=0;w<9;w++)records[w]=new HordeSmartWaveOverrideDto{waveId="wave_"+(w+1),difficultyOffset=w%2==0?25:-25,overrideTiming=false,firstSpawnDelaySeconds=5,staggerMinSeconds=2,staggerMaxSeconds=5};varied.settings.players[p].waves=records;}var ramped=Generate(varied,Doors(5,true));for(int p=0;p<4;p++)for(int w=1;w<9;w++){Check(ramped.stats[p*9+w].difficulty>=ramped.stats[p*9+w-1].difficulty,"manual offsets cannot reverse effective wave difficulty");Check(ramped.stats[p*9+w].totalCount>ramped.stats[p*9+w-1].totalCount,"manual offsets cannot reverse generated monster progression");}
  var r0=Request();var x=Generate(r0,Doors(5,true));var richer=Recipes();richer[0].ingredientCount=8;var complex=LayoutEditorHordeSmartConfig.Generate(r0,Doors(5,true),richer,Normal,Apple);Check(complex.sourceHash!=x.sourceHash,"menu complexity invalidates source");Check(complex.stats[0].minSpawnIntervalSeconds>x.stats[0].minSpawnIntervalSeconds,"complex menu allows more time");
  Reject(delegate{Generate(Request(),new HordeSmartDoorDto[0]);},"zero doors rejected");Reject(delegate{Generate(Request(),Doors(257,true));},"over cap doors rejected");var duplicate=Doors(2,false);duplicate[1].doorPath=duplicate[0].doorPath;Reject(delegate{Generate(Request(),duplicate);},"duplicate door rejected");
  var invalid=Request();invalid.settings.staggerMinSeconds=0;Reject(delegate{Generate(invalid,Doors(5,true));},"zero stagger rejected");invalid=Request();invalid.settings.firstSpawnDelaySeconds=86400;Reject(delegate{Generate(invalid,Doors(5,true));},"overflowing last head rejected");invalid=Request();invalid.settings.players[3].difficulty=101;Reject(delegate{Generate(invalid,Doors(5,true));},"hidden player bounds");
  invalid=Request();invalid.settings.players[0].waves=new[]{new HordeSmartWaveOverrideDto{waveId="original",difficultyOffset=26}};Reject(delegate{Generate(invalid,Doors(5,true));},"offset bounds");
  invalid=Request();invalid.settings.players[0].waves=new[]{new HordeSmartWaveOverrideDto{waveId="original",firstSpawnDelaySeconds=-1}};Reject(delegate{Generate(invalid,Doors(5,true));},"unused timing bounds still enforced");
  invalid=Request();invalid.settings.players[0].waves=new[]{new HordeSmartWaveOverrideDto{waveId="original",authoringHash=new string('A',64)}};Reject(delegate{Generate(invalid,Doors(5,true));},"fingerprints require canonical lowercase");
  invalid=Request();invalid.settings.players[0].waves=null;Reject(delegate{Generate(invalid,Doors(5,true));},"record array must be explicit");
  invalid=Request();invalid.config.hordeConfigs[0].waves[0].recipeGuids=new[]{"unknown"};Reject(delegate{Generate(invalid,Doors(5,true));},"unknown menu rejected");
  invalid=Request();invalid.settings.version=2;Reject(delegate{Generate(invalid,Doors(5,true));},"unsupported generator protected");
 }
 static void PreviewSceneAllowsDirty()
 {
  var request=Request();request.scope="all";var infoPath=request.config.assetPath;
  UnityEditor.AssetDatabase.InfoPath=infoPath;
  UnityEditor.AssetDatabase.LoadedInfo=new LevelEditorStub.LevelInfoSO{levelType=LevelEditorStub.LevelInfoSO.LevelType.Horde,sceneName="test"};
  UnityEditor.AssetDatabase.Assets["enemies/unbread_c.asset"]=new LevelEditorStub.PseudoPrefabSO();
  UnityEditor.AssetDatabase.Assets["enemies/unbread_a.asset"]=new LevelEditorStub.PseudoPrefabSO();
  LayoutEditorCatalogApi.Catalog=new RecipeCatalogDto{recipes=Recipes()};
  request.recipeGuids=new[]{R,R,S};
  var root=new UnityEngine.GameObject("Door");
  root.components.Add(new LevelEditorStub.PseudoPrefabServingStationHordeStub{gameObject=root,transform=root.transform});
  var scene=new UnityEngine.SceneManagement.Scene{path=infoPath,isLoaded=true,isDirty=true,roots=new[]{root}};
  UnityEngine.SceneManagement.SceneManager.Active=scene;
  var before=Json(request);var result=LayoutEditorHordeSmartConfig.Preview(request);
  Check(Json(request)==before,"dirty scene preview does not mutate request");
  Check(result.stats.Length==36&&result.config.hordeSmartConfig.players.Length==4,"all-player generation succeeds against dirty scene");
  Check(result.config.hordeConfigs[0].waves.Length==9&&result.config.hordeConfigs[0].waves[0].spawnAfterIntro,"dirty scene produces requested wave plan");
  Check(UnityEngine.SceneManagement.SceneManager.Active.isDirty,"preview did not save/clear dirty scene state");
 }
 static void Inspect(){
  var r=Request();r.scope="inspect";r.settings.players[0].difficulty=7;r.settings.firstSpawnDelaySeconds=13;
  r.config.hordeConfigs[0].waves[0].doorQueues=new HordeDoorQueueDto[0];
  var before=Json(r);var inspected=LayoutEditorHordeSmartConfig.Generate(r,Doors(5,true),Recipes(),null,null);
  Check(Json(r)==before,"inspect never mutates request or parameters");Check(Json(inspected.config)==Json(r.config),"legacy inspect is exact deep clone, including empty queues");
  Check(!object.ReferenceEquals(inspected.config,r.config),"inspect config cloned");Check(!object.ReferenceEquals(inspected.config.hordeConfigs[0],r.config.hordeConfigs[0]),"inspect nested config cloned");
  Check(inspected.config.hordeSmartConfig==null&&inspected.config.hordeSuper==null,"legacy inspect never opts into metadata or runtime");Check(inspected.config.hordeConfigs[0].waves.Length==1,"inspect never creates waves");
  Check(inspected.stats[0].difficulty==7,"inspect uses valid proposed settings without requiring equality with saved defaults");Check(inspected.stats[0].level2Count==1&&inspected.stats[0].totalDeliveries==2,"legacy native apple is two deliveries");
  r.expectedSourceHash=inspected.sourceHash;Check(Generate(r,Doors(5,true)).sourceHash==inspected.sourceHash,"inspect expected source unchanged accepted");r.config.hordeConfigs[3].waves[0].recipeGuids=new[]{S};Reject(delegate{Generate(r,Doors(5,true));},"inspect non-target input changes invalidate whole ticket");
  var initial=Generate(Request(),Doors(5,true));var config=initial.config;config.hordeConfigs[1].waves[2].doorQueues[0].normalCount++;
  var settings=Clone(config.hordeSmartConfig);settings.players[1].waves[2].difficultyOffset=4;
  r=new HordeSmartPreviewRequestDto{config=config,settings=settings,scope="inspect"};before=Json(config);inspected=Generate(r,Doors(5,true));Check(Json(config)==before&&Json(inspected.config)==before,"inspect preserves stored profile and hand-edited waves byte for byte");
  Check(inspected.stats[11].manualAdjusted,"inspect reveals hand edit before any generation");Check(inspected.stats[11].sourceChanged,"inspect reveals changed effective parameters before generation");
  Check(!inspected.stats[0].manualAdjusted&&!inspected.stats[0].sourceChanged,"unchanged inspected provenance remains matching");
  var native=Mode();native.hordeSuper=new HordeSuperConfigDto();native.hordeConfigs[0].superDoorRules=new[]{new HordeSuperDoorRuleDto{doorPath="Doors/004",firstWave=1,everyNWaves=1,count=1,intervalSeconds=3}};
  r=new HordeSmartPreviewRequestDto{config=native,settings=LayoutEditorHordeSmartConfig.Defaults(),scope="inspect"};var nativeStats=Generate(r,Doors(5,true)).stats[0];Check(nativeStats.superCount==1&&nativeStats.totalDeliveries==5,"inspect accounts for native periodic super replacement");
 }
 static void HostileInlineSerializer(){
  var raw=Mode();UnityEngine.JsonUtility.MaterializeNull=true;UnityEngine.JsonUtility.ToJson(raw);UnityEngine.JsonUtility.MaterializeNull=false;
  Check(raw.hordeSmartConfig!=null&&raw.hordeSmartConfig.players.Length==0&&raw.hordeSuper!=null,"hostile serializer genuinely mutates original inline references");
  var r=Request();r.config.hordeConfigs[0].waves[0].doorQueues=new HordeDoorQueueDto[0];var before=Json(r);int calls=UnityEngine.JsonUtility.MaterializedModes;
  UnityEngine.JsonUtility.MaterializeNull=true;HordeSmartPreviewResponseDto generated;try{generated=Generate(r,Doors(5,true));}finally{UnityEngine.JsonUtility.MaterializeNull=false;}
  Check(UnityEngine.JsonUtility.MaterializedModes>calls,"production clone passed through hostile ToJson mode");Check(Json(r)==before&&r.config.hordeSmartConfig==null&&r.config.hordeSuper==null,"Generate cannot materialize authoring/runtime on caller even with hostile Unity serializer");Check(generated.config.hordeSmartConfig.players.Length==4,"explicit generated candidate retains valid authoring");
  r.scope="inspect";before=Json(r);UnityEngine.JsonUtility.MaterializeNull=true;HordeSmartPreviewResponseDto inspected;try{inspected=Generate(r,Doors(5,true));}finally{UnityEngine.JsonUtility.MaterializeNull=false;}
  Check(Json(r)==before,"inspect leaves entire original unchanged during hostile serialization");Check(Json(inspected.config)==Json(r.config)&&inspected.config.hordeSmartConfig==null&&inspected.config.hordeSuper==null,"inspect cloned null stays null and empty queue stays array");
  var saved=generated.config;var profile=saved.hordeSmartConfig;saved.hordeSmartConfig.players[2].difficulty=73;saved.hordeSmartConfig.players[2].waves[2].difficultyOffset=-7;before=Json(saved);
  r=new HordeSmartPreviewRequestDto{config=saved,settings=Clone(saved.hordeSmartConfig),scope="inspect"};UnityEngine.JsonUtility.MaterializeNull=true;try{inspected=Generate(r,Doors(5,true));}finally{UnityEngine.JsonUtility.MaterializeNull=false;}
  Check(object.ReferenceEquals(saved.hordeSmartConfig,profile)&&Json(saved)==before,"valid four-player authoring object remains intact on input");Check(Json(inspected.config)==before&&inspected.config.hordeSmartConfig.players[2].waves[2].difficultyOffset==-7,"valid four-player profile and provenance survive clone");
  var partial=Mode();partial.hordeSmartConfig=new HordeSmartConfigDto{firstSpawnDelaySeconds=8,players=new[]{new HordeSmartPlayerDto{difficulty=42,waves=new HordeSmartWaveOverrideDto[0]}}};before=Json(partial);
  r=new HordeSmartPreviewRequestDto{config=partial,settings=LayoutEditorHordeSmartConfig.Defaults(),scope="inspect"};UnityEngine.JsonUtility.MaterializeNull=true;try{inspected=Generate(r,Doors(5,true));}finally{UnityEngine.JsonUtility.MaterializeNull=false;}
  Check(Json(partial)==before&&Json(inspected.config)==before,"non-default partial metadata is preserved, never silently swallowed as legacy");r.settings=Clone(partial.hordeSmartConfig);Reject(delegate{Generate(r,Doors(5,true));},"partial metadata used as generator settings is rejected");
  partial.hordeSmartConfig.version=2;before=Json(partial);r.settings=LayoutEditorHordeSmartConfig.Defaults();UnityEngine.JsonUtility.MaterializeNull=true;try{inspected=Generate(r,Doors(5,true));}finally{UnityEngine.JsonUtility.MaterializeNull=false;}
  Check(Json(inspected.config)==before,"future metadata is preserved by inspect clone");
 }
 static void PreviewSerialization(){
  var control=new HordeSmartPreviewResponseDto{config=Mode()};UnityEngine.JsonUtility.MaterializeNull=true;try{UnityEngine.JsonUtility.ToJson(control);}finally{UnityEngine.JsonUtility.MaterializeNull=false;}
  Check(control.config.hordeSmartConfig!=null&&control.config.hordeSuper!=null,"hostile serializer recursively materializes response.config inline fields");
  var response=new HordeSmartPreviewResponseDto{config=Mode(),stats=new[]{new HordeSmartWaveStatsDto{playerIndex=2,waveId="original",totalDeliveries=7}},warnings=new[]{"保留引号\"与换行\n"},sourceHash=new string('a',64)};
  response.config.hordeConfigs[0].waves[0].doorQueues=new HordeDoorQueueDto[0];var before=Json(response);int wrappers=UnityEngine.JsonUtility.PreviewWrapperSerializations;string json;
  UnityEngine.JsonUtility.MaterializeNull=true;try{json=LayoutEditorHordeSmartConfig.ToPreviewJson(response);}finally{UnityEngine.JsonUtility.MaterializeNull=false;}
  Check(UnityEngine.JsonUtility.PreviewWrapperSerializations==wrappers,"safe response serialization never passes original wrapper to JsonUtility");Check(Json(response)==before&&response.config.hordeSmartConfig==null&&response.config.hordeSuper==null,"response serialization preserves null graph on original config");
  using(var document=JsonDocument.Parse(json)){var node=document.RootElement;Check(node.GetProperty("config").GetProperty("hordeSmartConfig").ValueKind==JsonValueKind.Null&&node.GetProperty("config").GetProperty("hordeSuper").ValueKind==JsonValueKind.Null,"nested opt-out values stay explicit JSON null");Check(node.GetProperty("config").GetProperty("hordeConfigs")[0].GetProperty("waves")[0].GetProperty("doorQueues").ValueKind==JsonValueKind.Array,"response preserves empty queue representation");Check(node.GetProperty("stats")[0].GetProperty("totalDeliveries").GetInt32()==7&&node.GetProperty("warnings")[0].GetString()==response.warnings[0]&&node.GetProperty("sourceHash").GetString()==response.sourceHash&&node.GetProperty("generatorVersion").GetInt32()==1,"response envelope fields and escaped content survive assembly");}
  response=Generate(Request(),Doors(5,true));response.config.hordeSmartConfig.players[3].difficulty=88;before=Json(response.config);wrappers=UnityEngine.JsonUtility.PreviewWrapperSerializations;
  UnityEngine.JsonUtility.MaterializeNull=true;try{json=LayoutEditorHordeSmartConfig.ToPreviewJson(response);}finally{UnityEngine.JsonUtility.MaterializeNull=false;}
  Check(Json(response.config)==before&&UnityEngine.JsonUtility.PreviewWrapperSerializations==wrappers,"valid smart response remains unchanged without wrapper serialization");using(var document=JsonDocument.Parse(json)){var profile=document.RootElement.GetProperty("config").GetProperty("hordeSmartConfig");Check(profile.GetProperty("players").GetArrayLength()==4&&profile.GetProperty("players")[3].GetProperty("difficulty").GetInt32()==88&&profile.GetProperty("players")[0].GetProperty("waves")[0].GetProperty("authoringHash").GetString()==response.config.hordeSmartConfig.players[0].waves[0].authoringHash,"response preserves all genuine player settings and provenance");}
  Check(LayoutEditorHordeSmartConfig.ToPreviewJson(null)=="null","null response remains null");
 }
 public static void Main(){Check(LayoutEditorHordeSmartConfig.ValidateSettings(LayoutEditorHordeSmartConfig.Defaults())==null,"default settings valid");Matrix();DoorOrderAndSuperRecipes();Scopes();CostsAndBounds();Inspect();PreviewSceneAllowsDirty();HostileInlineSerializer();PreviewSerialization();Console.WriteLine("PASS production smart generator: "+checks+" assertions; inputs/preview are read-only");}
}
'''

with tempfile.TemporaryDirectory(prefix='horde-smart-') as folder:
    out = Path(folder)
    (out / 'Program.cs').write_text(DOUBLES.replace('__OPENER_VALIDATION__', opener_validation).replace('__REPLACEMENT_COUNT__', replacement_count) + dtos + TESTS)
    (out / 'Checks.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup><Compile Include="'+escape(str(source))+'" /></ItemGroup></Project>')
    (out / 'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>')
    subprocess.run(['dotnet', 'run', '--project', str(out / 'Checks.csproj')], cwd=out, check=True, timeout=120, env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT='1'))

# The complete production generator and DTOs must compile against real Unity 2017 / net35,
# not just the modern test doubles above.
unity = Path('/Applications/Unity/Hub/Editor/2017.4.8f1/Unity.app/Contents/Managed')
if not unity.is_dir():
    unity = ROOT / 'layout-editor/offline-check/bin/standalone'
engine = unity / 'UnityEngine' if (unity / 'UnityEngine').is_dir() else unity
refs = sorted(engine.glob('UnityEngine*.dll')) + [unity / 'UnityEditor.dll', ROOT / 'Library/ScriptAssemblies/LevelEditorStub.dll']
frameworks = sorted((Path.home() / '.nuget/packages').glob('microsoft.netframework.referenceassemblies.net35/*/build/.NETFramework/v3.5'))
assert frameworks and all(p.is_file() for p in refs), 'Unity 2017/net35 references required'
with tempfile.TemporaryDirectory(prefix='horde-smart-net35-') as folder:
    out = Path(folder)
    (out / 'Adapters.cs').write_text('using System;using UnityEngine;using UnityEngine.SceneManagement;using LevelEditorStub;'
        'public static class LayoutEditorLevelModeStore{public const int MaxJsonBytes=2097152;public static string GetQueueEnemyGuids(out string normal,out string apple){normal=apple=null;return null;}public static string ToJson(LevelModeConfigDto c){return JsonUtility.ToJson(c);}public static string ToAuthoringJson(LevelModeConfigDto c,bool pretty=false){return JsonUtility.ToJson(c,pretty);}public static LevelModeConfigDto ParseAuthoringJson(string s){return JsonUtility.FromJson<LevelModeConfigDto>(s);}}'
        'public static class LayoutEditorHordeSuperBake{public static string ScenePath(string p,LevelInfoSO i){return p;}public static bool IsSuperDoor(GameObject g){return false;}public static bool ValidDoorPath(string p){return true;}}'
        'public static class LayoutEditorCatalogApi{public static RecipeCatalogDto ScanRecipes(string s){return null;}}')
    sources = [EDITOR / 'LayoutEditorModels.cs', source, out / 'Adapters.cs']
    (out / 'Checks.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net35</TargetFramework><LangVersion>4</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems><AutomaticallyUseReferenceAssemblyPackages>false</AutomaticallyUseReferenceAssemblyPackages><FrameworkPathOverride>'+escape(str(frameworks[-1]))+'</FrameworkPathOverride><GenerateAssemblyInfo>false</GenerateAssemblyInfo><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup>'+''.join('<Compile Include="'+escape(str(p))+'" />' for p in sources)+''.join('<Reference Include="'+escape(str(p))+'" />' for p in refs)+'</ItemGroup></Project>')
    (out / 'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>')
    subprocess.run(['dotnet', 'build', str(out / 'Checks.csproj'), '--nologo', '-v:q'], cwd=out, check=True, timeout=120)
    print('PASS complete production smart generator + models: C#4/net35, real Unity 2017 references')
